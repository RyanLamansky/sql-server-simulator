using SqlServerSimulator.Parser;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Perf-regression guard for the adaptive semi / anti-join switch
/// (<c>Parser/SemiJoinIndex.cs</c> + <c>Selection.SemiJoin.cs</c>): an
/// equi-correlated <c>EXISTS</c> / <c>[NOT] IN</c> whose outer side outgrows
/// <see cref="SemiJoinProbe.PerRowEvaluationsBeforeBuild"/> rows must stop
/// executing its inner plan per row and answer from the key set its
/// decorrelated plan built once, while every shape the transform can't preserve
/// must keep executing per row. Both halves are invisible to the correctness
/// suite — the answers are identical either way — so this reads the opt-in
/// <see cref="SemiJoinDiagnostics"/> trace and the
/// <see cref="SimulatedDbConnection.SubqueryPlanExecutions"/> counter, which
/// counts exactly the per-outer-row inner executions the switch removes.
/// </summary>
[TestClass]
public sealed class SemiJoinStrategyTests
{
    /// <summary>How many keys the outer rows correlate on, each of which a body no hash answers for runs once for.</summary>
    private const long DistinctKeys = 40;

    /// <summary>
    /// <paramref name="outerRows"/> outer rows against a 40-row inner, with the
    /// correlation key indexed on both sides — the shape whose per-row path is a
    /// seek, so the switch has to earn its build.
    /// </summary>
    private static SimulatedDbConnection OpenWithRows(int outerRows)
    {
        var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var setup = connection.CreateCommand();
        setup.CommandText = $"""
            create table outer_rows (id int not null primary key, k int not null, v int null);
            create table inner_rows (k int not null, v int null, tag int not null);
            create index ix_inner_k on inner_rows (k);
            declare @i int = 1;
            while @i <= {outerRows} begin
                insert outer_rows values (@i, @i % 40, @i % 7);
                set @i += 1;
            end;
            set @i = 0;
            while @i < 40 begin
                insert inner_rows values (@i, @i % 7, @i);
                set @i += 1;
            end
            """;
        _ = setup.ExecuteNonQuery();
        return connection;
    }

    /// <summary>
    /// Runs <paramref name="sql"/> to completion, reporting the switch's own
    /// decisions plus how many times a subquery's inner plan ran per outer row.
    /// </summary>
    private static (List<string> Trace, long PerRowExecutions, int Rows) Run(SimulatedDbConnection connection, string sql)
    {
        var before = connection.SubqueryPlanExecutions;
        SemiJoinDiagnostics.Sink = [];
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            var rows = 0;
            using (var reader = command.ExecuteReader())
            {
                do
                {
                    while (reader.Read())
                        rows++;
                }
                while (reader.NextResult());
            }

            return (SemiJoinDiagnostics.Sink, connection.SubqueryPlanExecutions - before, rows);
        }
        finally
        {
            SemiJoinDiagnostics.Sink = null;
        }
    }

    // ---- the switch engages ----

    [TestMethod]
    public void CorrelatedExists_OuterPastThreshold_BuildsOnceThenProbes()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, rows) = Run(connection,
            "select id from outer_rows o where exists (select 1 from inner_rows i where i.k = o.k)");
        Contains("SemiJoin:Build(keys=1,groups=40)", trace);
        AreEqual(SemiJoinProbe.PerRowEvaluationsBeforeBuild, executions);
        AreEqual(400, rows);
    }

    [TestMethod]
    public void CorrelatedExists_ProjectingSeveralColumns_BuildsKeysAlone()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, rows) = Run(connection,
            "select id from outer_rows o where exists (select i.v, i.tag from inner_rows i where i.k = o.k and i.tag < 20)");
        Contains("SemiJoin:Build(keys=1,groups=20)", trace);
        AreEqual(SemiJoinProbe.PerRowEvaluationsBeforeBuild, executions);
        AreEqual(200, rows);
    }

    [TestMethod]
    public void CorrelatedNotExists_OuterPastThreshold_Builds()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where not exists (select 1 from inner_rows i where i.k = o.k and i.tag > 900)");
        Contains("SemiJoin:Build(keys=1,groups=0)", trace);
        AreEqual(SemiJoinProbe.PerRowEvaluationsBeforeBuild, executions);
    }

    [TestMethod]
    public void CorrelatedIn_OuterPastThreshold_Builds()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where o.v in (select i.v from inner_rows i where i.k = o.k)");
        Contains("SemiJoin:Build(keys=1,groups=40)", trace);
        AreEqual(SemiJoinProbe.PerRowEvaluationsBeforeBuild, executions);
    }

    [TestMethod]
    public void CorrelatedExists_TwoCorrelationColumns_BuildsCompositeKey()
    {
        using var connection = OpenWithRows(400);
        var (trace, _, _) = Run(connection,
            "select id from outer_rows o where exists (select 1 from inner_rows i where i.k = o.k and i.v = o.v)");
        Contains("SemiJoin:Build(keys=2,groups=40)", trace);
    }

    [TestMethod]
    public void CorrelatedExists_InDeleteWhere_Builds()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "delete from outer_rows where exists (select 1 from inner_rows i where i.k = outer_rows.k and i.tag < 5)");
        Contains("SemiJoin:Build(keys=1,groups=5)", trace);
        AreEqual(SemiJoinProbe.PerRowEvaluationsBeforeBuild, executions);
    }

    [TestMethod]
    public void CorrelatedExists_InUpdateWhere_Builds()
    {
        using var connection = OpenWithRows(400);
        var (trace, _, _) = Run(connection,
            "update outer_rows set v = 0 where exists (select 1 from inner_rows i where i.k = outer_rows.k and i.tag < 5)");
        Contains("SemiJoin:Build(keys=1,groups=5)", trace);
    }

    // ---- the NULL-matching correlation EF Core writes for nullable columns ----

    /// <summary>
    /// <paramref name="outerRows"/> outer rows and a 40-row inner whose
    /// correlation key is nullable on both sides: every seventh outer key and
    /// every ninth inner key is NULL.
    /// </summary>
    private static SimulatedDbConnection OpenNullable(int outerRows)
    {
        var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var setup = connection.CreateCommand();
        setup.CommandText = $"""
            create table outer_rows (id int not null primary key, k int null, v int null);
            create table inner_rows (k bigint null, v int null, tag int not null);
            declare @i int = 1;
            while @i <= {outerRows} begin
                insert outer_rows values (@i, case when @i % 7 = 0 then null else @i % 50 end, case when @i % 13 = 0 then null else @i % 5 end);
                set @i += 1;
            end;
            set @i = 0;
            while @i < 40 begin
                insert inner_rows values (case when @i % 9 = 0 then null else @i end, case when @i % 8 = 0 then null else @i % 4 end, @i);
                set @i += 1;
            end
            """;
        _ = setup.ExecuteNonQuery();
        return connection;
    }

    private static readonly string[] NullMatchingPredicates =
    [
        "exists (select 1 from inner_rows i where i.k = o.k or (i.k is null and o.k is null){0})",
        "exists (select 1 from inner_rows i where (o.k is null and i.k is null) or o.k = i.k{0})",
        "not exists (select 1 from inner_rows i where i.k = o.k or (i.k is null and o.k is null){0})",
        "o.v in (select i.v from inner_rows i where (i.k = o.k or (i.k is null and o.k is null)){0})",
        "o.v not in (select i.v from inner_rows i where (i.k = o.k or (i.k is null and o.k is null)){0})",
    ];

    [TestMethod]
    public void NullMatchingCorrelation_Builds()
    {
        using var connection = OpenNullable(400);
        foreach (var predicate in NullMatchingPredicates)
        {
            var (trace, executions, _) = Run(connection, $"select id from outer_rows o where {string.Format(System.Globalization.CultureInfo.InvariantCulture, predicate, "")}");
            IsTrue(trace.Exists(static entry => entry.StartsWith("SemiJoin:Build(keys=1,", StringComparison.Ordinal)), predicate);
            IsLessThanOrEqualTo(SemiJoinProbe.PerRowEvaluationsBeforeBuild, executions, predicate);
        }
    }

    /// <summary>
    /// The built key set answers every row as the per-row execution does — a
    /// NULL outer key matching exactly the NULL inner keys, a NULL on one side
    /// only matching nothing — checked against the same predicate made to stay
    /// per row by a residual that reads the outer row.
    /// </summary>
    [TestMethod]
    public void NullMatchingCorrelation_AnswersAsPerRow()
    {
        using var connection = OpenNullable(400);
        foreach (var predicate in NullMatchingPredicates)
        {
            var built = Ids(connection, string.Format(System.Globalization.CultureInfo.InvariantCulture, predicate, ""));
            var perRow = Ids(connection, string.Format(System.Globalization.CultureInfo.InvariantCulture, predicate, " and o.id = o.id"));
            AreEqual(perRow, built, predicate);
        }

        static string Ids(SimulatedDbConnection connection, string predicate)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"select string_agg(cast(id as varchar(max)), ',') within group (order by id) from outer_rows o where {predicate}";
            return command.ExecuteScalar() as string ?? "";
        }
    }

    [TestMethod]
    public void NullTestOnAnotherColumn_StaysPerRow()
    {
        // `o.id is null` doesn't pair with the equality's `o.k`, so the OR isn't
        // the NULL-matching form and the conjunct reads the outer row as a residual.
        using var connection = OpenNullable(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where exists (select 1 from inner_rows i where i.k = o.k or (i.k is null and o.id is null))");
        IsEmpty(trace);
        AreEqual(400L, executions);
    }

    // ---- the switch stays out of the way ----

    [TestMethod]
    public void CorrelatedExists_SmallOuter_StaysPerRow()
    {
        using var connection = OpenWithRows(100);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where exists (select 1 from inner_rows i where i.k = o.k)");
        IsEmpty(trace);
        AreEqual(100L, executions);
    }

    [TestMethod]
    public void CorrelatedExists_ThresholdRowExactly_StaysPerRow()
    {
        using var connection = OpenWithRows(SemiJoinProbe.PerRowEvaluationsBeforeBuild);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where exists (select 1 from inner_rows i where i.k = o.k)");
        IsEmpty(trace);
        AreEqual(SemiJoinProbe.PerRowEvaluationsBeforeBuild, executions);
    }

    [TestMethod]
    public void ResidualConjunctReadsOuter_StaysPerRow()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where exists (select 1 from inner_rows i where i.k = o.k and i.tag < o.id)");
        IsEmpty(trace);
        AreEqual(400L, executions);
    }

    [TestMethod]
    public void ProjectionReadsOuter_StaysPerRow()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where o.v in (select o.id from inner_rows i where i.k = o.k)");
        IsEmpty(trace);
        AreEqual(400L, executions);
    }

    /// <summary>
    /// A correlation the key plan can't lose — a function's argument, a nested
    /// subquery's — declines the build, after which the rows left run once per
    /// key.
    /// </summary>
    [TestMethod]
    [DataRow("select id from outer_rows o where exists (select 1 from inner_rows i where i.k = o.k and i.tag in (select x.tag from inner_rows x where x.v <> o.k))")]
    [DataRow("select id from outer_rows o where o.k in (select i.k from inner_rows i where i.k = o.k and i.tag in (select x.tag from inner_rows x where x.v <> o.k))")]
    public void ADeclinedBuild_RunsPerKeyFromThere(string query)
    {
        using var connection = OpenWithRows(1600);
        var (_, executions, _) = Run(connection, query);
        IsLessThanOrEqualTo((2 * SemiJoinProbe.PerRowEvaluationsBeforeBuild) + (4 * DistinctKeys), executions);
    }

    /// <summary>A body no index seeks replays by what it read from the first row, not once a build was tried and declined.</summary>
    [TestMethod]
    [DataRow("select id from outer_rows o where exists (select 1 from inner_rows i where i.v = o.v and i.tag in (select x.tag from inner_rows x where x.v <> o.v))", 7)]
    [DataRow("select id from outer_rows o where o.v in (select i.v from inner_rows i where i.tag < o.v)", 7)]
    public void AnUnseekableBody_RunsPerKeyFromTheStart(string query, int keys)
    {
        using var connection = OpenWithRows(100);
        var (_, executions, _) = Run(connection, query);
        IsLessThanOrEqualTo(3 * keys, executions);
    }

    [TestMethod]
    public void AggregateBody_RunsPerKey()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where exists (select count(*) from inner_rows i where i.k = o.k having count(*) > 1)");
        IsEmpty(trace);
        AreEqual(DistinctKeys, executions);
    }

    [TestMethod]
    public void TopBody_RunsPerKey()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where exists (select top (1) 1 from inner_rows i where i.k = o.k)");
        IsEmpty(trace);
        AreEqual(DistinctKeys, executions);
    }

    [TestMethod]
    public void DistinctBody_RunsPerKey()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where o.v in (select distinct i.v from inner_rows i where i.k = o.k)");
        IsEmpty(trace);
        AreEqual(DistinctKeys, executions);
    }

    /// <summary>
    /// A body whose lock footprint is load-bearing keeps its correlated executions:
    /// one pass would <c>UPDLOCK</c> every row of the table for the rest of the
    /// transaction, where the correlated executions lock only what they matched.
    /// </summary>
    [TestMethod]
    public void LockHintedBody_RunsPerKey()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where exists (select 1 from inner_rows i with (updlock) where i.k = o.k)");
        IsEmpty(trace);
        AreEqual(DistinctKeys, executions);
    }

    /// <summary>The same for a session whose isolation level makes every read tx-scoped.</summary>
    [TestMethod]
    public void RepeatableReadSession_RunsPerKey()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            """
            set transaction isolation level repeatable read;
            select id from outer_rows o where exists (select 1 from inner_rows i where i.k = o.k)
            """);
        IsEmpty(trace);
        AreEqual(DistinctKeys, executions);
    }

    [TestMethod]
    public void NonEquiCorrelation_RunsPerKey()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            "select id from outer_rows o where exists (select 1 from inner_rows i where i.k < o.k)");
        IsEmpty(trace);
        AreEqual(DistinctKeys, executions);
    }

    /// <summary>
    /// A correlation hidden inside a nested subquery is invisible to the
    /// parse-time classification — the key plan's own execution latches the
    /// consult and declines the site for the rest of the statement, with the
    /// row that triggered the build falling back to its own per-row execution.
    /// </summary>
    [TestMethod]
    public void NestedSubqueryReadsOuter_DeclinesAtBuild()
    {
        using var connection = OpenWithRows(400);
        var (trace, executions, _) = Run(connection,
            """
            select id from outer_rows o
            where exists (select 1 from inner_rows i
                          where i.k = o.k and i.tag < (select max(x.id) from outer_rows x where x.id = o.id))
            """);
        Contains("SemiJoin:Decline(correlated)", trace);
        IsGreaterThan(400L, executions);
    }

    // ---- the drive-side transform for a small uncorrelated IN subquery ----

    private static (List<string> Trace, int Rows) RunSeek(SimulatedDbConnection connection, string sql)
    {
        IndexSeekDiagnostics.Sink = [];
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            var rows = 0;
            using var reader = command.ExecuteReader();
            while (reader.Read())
                rows++;
            return (IndexSeekDiagnostics.Sink, rows);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    [TestMethod]
    public void SmallUncorrelatedInSubquery_DrivesTheSeek()
    {
        using var connection = OpenWithRows(400);
        var (trace, rows) = RunSeek(connection,
            "select id from outer_rows o where o.id in (select i.tag from inner_rows i where i.tag < 3)");
        Contains("Seek(outer_rows)", trace);
        AreEqual(2, rows);
    }

    // An EXISTS drives as an IN does, in a read and in a write under an alias,
    // the keys its body names standing for the IN's values.
    [TestMethod]
    [DataRow("select id from outer_rows o where exists (select 1 from inner_rows i where i.tag = o.id and i.tag < 3)", 2)]
    [DataRow("select id from outer_rows where exists (select 1 from inner_rows i where i.tag = outer_rows.id and i.tag < 3) and v >= 0", 2)]
    [DataRow("select o.id from outer_rows o join inner_rows j on j.tag = o.k where exists (select 1 from inner_rows i where i.tag = o.id and i.tag < 3)", 2)]
    [DataRow("delete o output deleted.id from outer_rows o where exists (select 1 from inner_rows i where i.tag = o.id and i.tag < 3)", 2)]
    [DataRow("update o set v = 0 output inserted.id from outer_rows o where exists (select 1 from inner_rows i where i.tag = o.id and i.tag < 3)", 2)]
    [DataRow("delete outer_rows output deleted.id where exists (select 1 from inner_rows i where i.tag = outer_rows.id and i.tag < 3)", 2)]
    public void SmallCorrelatedExists_DrivesTheSeek(string statement, int expected)
    {
        using var connection = OpenWithRows(400);
        var (trace, rows) = RunSeek(connection, statement);
        DoesNotContain("Scan(outer_rows)", trace, string.Join(' ', trace));
        AreEqual(expected, rows);
    }

    // The keys are left for the scan to build where another predicate seeks, an
    // OR or a NOT keeps rows without one, too many come back, or the body's
    // table outweighs what a scan of the outer's rows costs.
    [TestMethod]
    [DataRow("select id from outer_rows o where o.id = 7 and exists (select 1 from inner_rows i where i.tag = o.id)", 1)]
    [DataRow("select id from outer_rows o where not exists (select 1 from inner_rows i where i.tag = o.id)", 361)]
    [DataRow("select id from outer_rows o where exists (select 1 from inner_rows i where i.tag = o.id) or v = 100", 39)]
    [DataRow("select id from outer_rows o where v = 1 and exists (select 1 from big b where b.k = o.id and b.k < 3)", 1)]
    [DataRow("select id from outer_rows o where exists (select 1 from big b where b.k = o.id and b.k < 3)", 2)]
    [DataRow("select id from outer_rows o where v < 100 and exists (select 1 from outer_rows b where b.id = o.id)", 400)]
    public void CorrelatedExists_WhereTheScanDoesBetter_BuildsNoKeysFirst(string query, int expected)
    {
        using var connection = OpenWithRows(400);
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "create table big (k int not null primary key); insert big select value from generate_series(1, 2000)";
            _ = setup.ExecuteNonQuery();
        }
        SemiJoinDiagnostics.Sink = [];
        try
        {
            var (_, rows) = RunSeek(connection, query);
            AreEqual(expected, rows);
            var perRow = connection.SubqueryPlanExecutions;
            IsGreaterThan(0L, perRow, string.Join(' ', SemiJoinDiagnostics.Sink));
        }
        finally
        {
            SemiJoinDiagnostics.Sink = null;
        }
    }

    // An IN whose body reads the outer row other than by an equality comes to
    // a list per row, which nothing reads again: the body is asked for the one
    // value instead, as real joins it by the value. The counts are real's.
    [TestMethod]
    [DataRow("a in (select u.a from u where u.id < t.id)", 187)]
    [DataRow("a = any (select u.a from u where u.id < t.id)", 187)]
    [DataRow("not a in (select u.a from u where u.id < t.id)", 21)]
    [DataRow("a not in (select u.a from u where u.id < t.id)", 21)]
    [DataRow("a <> all (select u.a from u where u.id < t.id)", 21)]
    [DataRow("a not in (select u.a from u where u.id < t.id and u.a is not null)", 28)]
    [DataRow("b in (select u.b from u where u.g <> t.g and u.id > t.id)", 174)]
    [DataRow("b not in (select u.b from u where u.g <> t.g and u.id > t.id)", 46)]
    [DataRow("case when a in (select u.a from u where u.id < t.id) then 1 when not a in (select u.a from u where u.id < t.id) then 2 else 3 end = 3", 12)]
    [DataRow("s in (select u.s from u where u.id between t.id - 40 and t.id + 40)", 201)]
    public void ARangeCorrelatedIn_AsksForItsValue(string predicate, int expected)
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText =
                "create table t (id int primary key, a int, b int not null, s varchar(10), g int); create table u (id int primary key, a int, b int not null, s varchar(10), g int); "
                + "insert t select value, nullif(value * 7 % 41, 5), value * 11 % 37, nullif(concat('k', value * 5 % 23), 'k3'), nullif(value % 6, 4) from generate_series(1, 220); "
                + "insert u select value, nullif(value * 13 % 43, 7), value * 17 % 41, nullif(concat('k', value * 3 % 29), 'k4'), nullif(value % 7, 3) from generate_series(1, 260)";
            _ = setup.ExecuteNonQuery();
        }
        var (_, perRow, rows) = Run(connection, $"select id from t where {predicate}");
        AreEqual(expected, rows);
        IsLessThan(100L, perRow);
    }

    // An IN reads its body for a row as far as the row's match, so a bad row
    // beyond it fails nothing, one a row comes to fails the statement, and so
    // does any in a body that is the same for many rows (probed 2026-12-31
    // against SQL Server 2025).
    [TestMethod]
    [DataRow("a in (select i.a from i where i.id > o.id - 5 and 10 / i.z > 0)", 8134)]
    [DataRow("id = 3 and a in (select i.a from i where 10 / i.z > 0)", 0)]
    [DataRow("id = 3 and a = any (select i.a from i where i.id > o.id and cast(i.s as int) > 0)", 0)]
    [DataRow("id = 3 and not a not in (select i.a from i where 10 / i.z > 0)", 0)]
    [DataRow("a in (select i.a from i where cast(i.s as int) > o.id - 1000)", 0)]
    [DataRow("a in (select i.a from i where 10 / i.z > 0)", 8134)]
    [DataRow("a not in (select i.a from i where cast(i.s as int) > 0)", 245)]
    [DataRow("a not in (select i.a from i where i.id < o.id and 10 / i.z > 0)", 8134)]
    [DataRow("id = 0 or exists (select 1 from i where i.a = o.a and 10 / i.z > 0)", 0)]
    [DataRow("exists (select 1 from k where k.a = o.a and k.z <> 0 and 10 / k.z > 0)", 0)]
    [DataRow("a in (select k.a from k where k.a = o.a and k.z <> 0 and 10 / k.z > 0)", 0)]
    public void ABodysOwnBadRow_FailsOnlyWhoComesToIt(string predicate, int number)
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "create table o (id int primary key, a int); insert o select value, value % 9 from generate_series(1, 200); "
            + "create table i (id int primary key, a int, z int, s varchar(9)); insert i select value, value % 9, iif(value = 100, 0, 1), iif(value = 100, 'x', cast(value as varchar)) from generate_series(1, 200); "
            + "create table k (id int, a int, z int); create clustered index kc on k (a); insert k select id, a, z from i";
        _ = command.ExecuteNonQuery();
        command.CommandText = $"delete o where {predicate}";
        if (number == 0)
        {
            IsGreaterThan(0, command.ExecuteNonQuery());
            return;
        }
        AreEqual(number, Throws<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        command.CommandText = "select count(*) from o";
        AreEqual(200, command.ExecuteScalar());
    }

    // Under SERIALIZABLE a NULL another session would add to what a NOT IN
    // lists waits, since it would change the answer.
    [TestMethod]
    [DataRow("v not in (select a from i)", true)]
    [DataRow("id = 2 and v not in (select a from i)", true)]
    [DataRow("v not in (select a from i where i.id <> o.id)", true)]
    [DataRow("v in (select a from i)", false)]
    public void ANotIn_KeepsNullsOut(string predicate, bool waits)
    {
        var simulation = new Simulation();
        using var reader = simulation.CreateDbConnection();
        reader.Open();
        using var read = reader.CreateCommand();
        read.CommandText = "create table o (id int primary key, v int); insert o values (1, 5), (2, 900), (3, null); create table i (id int primary key, a int null); create index ix on i (a); insert i select value, value from generate_series(1, 800)";
        _ = read.ExecuteNonQuery();
        read.CommandText = "set transaction isolation level serializable; begin tran";
        _ = read.ExecuteNonQuery();
        read.CommandText = $"select count(*) from o where {predicate}";
        _ = read.ExecuteScalar();
        using var writer = simulation.CreateDbConnection();
        writer.Open();
        using var write = writer.CreateCommand();
        write.CommandText = "set lock_timeout 0; insert i values (2001, null)";
        if (waits)
            AreEqual(1222, Throws<SimulatedSqlException>(() => write.ExecuteNonQuery()).Number);
        else
            AreEqual(1, write.ExecuteNonQuery());
    }

    [TestMethod]
    public void UncorrelatedInSubqueryPastTheCap_KeepsTheScan()
    {
        using var connection = OpenWithRows(400);
        // 40 inner rows would fit the cap; the cross join widens the value set
        // to 80, and the whole family then declines.
        var (trace, _) = RunSeek(connection,
            "select id from outer_rows o where o.id in (select i.tag + 40 * j.tag from inner_rows i cross join inner_rows j where j.tag < 2)");
        Contains("Scan(outer_rows)", trace);
    }

    [TestMethod]
    public void NotInSubquery_KeepsTheScan()
    {
        using var connection = OpenWithRows(400);
        var (trace, _) = RunSeek(connection,
            "select id from outer_rows o where o.id not in (select i.tag from inner_rows i where i.tag < 3)");
        Contains("Scan(outer_rows)", trace);
    }

    [TestMethod]
    public void CorrelatedInSubquery_KeepsTheScan()
    {
        using var connection = OpenWithRows(400);
        var (trace, _) = RunSeek(connection,
            "select id from outer_rows o where o.id in (select i.tag from inner_rows i where i.k = o.v)");
        Contains("Scan(outer_rows)", trace);
    }

    [TestMethod]
    public void UnindexedSubjectColumn_KeepsTheScan()
    {
        using var connection = OpenWithRows(400);
        var (trace, _) = RunSeek(connection,
            "select id from outer_rows o where o.v in (select i.tag from inner_rows i where i.tag < 3)");
        Contains("Scan(outer_rows)", trace);
    }
}
