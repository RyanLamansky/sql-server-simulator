using SqlServerSimulator.Parser;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Guards the equality-seek narrowing (<c>Selection.Execution.IndexSeek.cs</c>):
/// a single-base-table scan with <c>indexedColumn = &lt;stable value&gt;</c> WHERE
/// conjuncts must take the index seek, keyed on the longest leading key-column
/// prefix those conjuncts cover (the <c>SeekWidth(table,n)</c> trace records the
/// prefix length); reads where the seek would be unsound (snapshot / RCSI once
/// the table carries a version chain, tx-scoped row locks, non-indexed or range
/// predicates, NULL probe) must keep the full scan. The seek is
/// result-transparent, so the correctness suite passes either way — these read
/// the opt-in <see cref="IndexSeekDiagnostics"/> trace (recorded at the single
/// decision point) to assert the path directly, and check the row results stay
/// correct under it. All three single-table projectors — non-aggregate,
/// aggregate, and window — narrow through the seek. IN-list and OR-of-equality
/// conjuncts decompose through the same path: each candidate becomes one probe
/// against the per-Heap cache (cartesian-producted across columns).
/// </summary>
[TestClass]
public sealed class IndexSeekTests
{
    // Runs setup then query on one connection, capturing the seek/scan trace and
    // the first column of every result row.
    private static (List<string> Trace, List<object?> Rows) Run(string setup, string query)
    {
        var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using (var s = connection.CreateCommand())
        {
            s.CommandText = setup;
            _ = s.ExecuteNonQuery();
        }

        IndexSeekDiagnostics.Sink = [];
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = query;
            using var reader = command.ExecuteReader();
            var rows = new List<object?>();
            while (reader.Read())
                rows.Add(reader.IsDBNull(0) ? null : reader.GetValue(0));
            return (IndexSeekDiagnostics.Sink, rows);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    private const string TableT = """
        create table t (id int not null primary key, val int not null);
        insert t values (1, 5), (2, 50), (3, 500)
        """;

    // ---- the seek fires and stays correct ----

    [TestMethod]
    public void PrimaryKeyPointLookup_Seeks()
    {
        var (trace, rows) = Run(TableT, "select val from t where id = 2");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void PointLookup_NoMatch_SeeksToEmptyBucket()
    {
        var (trace, rows) = Run(TableT, "select val from t where id = 99");
        Contains("Seek(t)", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void NegativeLiteralEquality_Seeks()
    {
        // `-1` parses as a `Negate` node wrapping the literal, not a folded
        // literal, so the stable-value test must recurse through the unary minus
        // to keep it sargable — otherwise a negative-key equality full-scans.
        var (trace, rows) = Run(
            "create table t (id int not null primary key, val int not null); insert t values (-1, 5), (2, 50), (3, 500)",
            "select val from t where id = -1");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(5, rows[0]);
    }

    [TestMethod]
    public void ConstantArithmeticEquality_Seeks()
    {
        // A deterministic arithmetic node over row-invariant operands is itself
        // a row-invariant probe value — `id = 1 + 1` seeks the same as `id = 2`.
        var (trace, rows) = Run(TableT, "select val from t where id = 1 + 1");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    private const string TableOfAHundred = """
        create table u (id int not null primary key, code varchar(10) not null, g int null);
        create index ix_u_code on u (code);
        insert u select value, concat('C', value), nullif(value % 10, 0) from generate_series(1, 100)
        """;

    // A call or a CASE over fixed values is a fixed value itself; one that
    // draws anew, or reads the row, is not.
    [TestMethod]
    [DataRow("id = abs(-5)", true, 1)]
    [DataRow("id = len('abcde')", true, 1)]
    [DataRow("code = upper(@c)", true, 1)]
    [DataRow("code = concat('C', @p)", true, 1)]
    [DataRow("id = coalesce(@none, 5)", true, 1)]
    [DataRow("id = isnull(@none, @p)", true, 1)]
    [DataRow("id = case when @p = 5 then 7 else 9 end", true, 1)]
    [DataRow("id between abs(-5) and len('abcdefg')", true, 3)]
    [DataRow("id in (abs(-5), len('abcdefg'))", true, 2)]
    [DataRow("id = coalesce(g, 5)", false, 9)]
    [DataRow("id = case when g = 3 then 3 else 5 end", false, 2)]
    [DataRow("id = abs(checksum(newid())) - abs(checksum(newid())) + 1000000000000", false, 0)]
    public void ComputedFixedValue_Seeks(string where, bool seeks, int expected)
    {
        var (trace, rows) = Run(TableOfAHundred, $"declare @c varchar(10) = 'c5', @p int = 5, @none int; select id from u where {where}");
        AreEqual(seeks, trace.Contains("Seek(u)") || trace.Contains("RangeSeek(u)"), string.Join(' ', trace));
        HasCount(expected, rows);
    }

    // A filter on what every window partitions by keeps or drops whole
    // partitions, so it is asked of the rows ahead of the windows.
    [TestMethod]
    [DataRow("row_number() over (partition by g order by id desc)", "g = 3 and w = 1", true, 1)]
    [DataRow("sum(id) over (partition by g order by id)", "g in (3, 4)", true, 20)]
    [DataRow("lag(id) over (partition by g, code order by id)", "g = 3", true, 10)]
    [DataRow("count(*) over (partition by g + 0)", "g = 3", false, 10)]
    [DataRow("count(*) over (partition by g) + count(*) over ()", "g = 3", false, 10)]
    [DataRow("row_number() over (order by id)", "g = 3", false, 10)]
    public void FilterOnThePartitioningColumn_SeeksBeneathTheWindows(string window, string where, bool seeks, int expected)
    {
        var (trace, rows) = Run($"{TableOfAHundred}; create index ix_u_g on u (g)", $"select w from (select id, g, {window} w from u) x where {where}");
        AreEqual(seeks, trace.Contains("Seek(u)"), string.Join(' ', trace));
        HasCount(expected, rows);
    }

    // Real's plan moves such a LIKE too, though it tells apart values that
    // partition as one, so that the window counts what is left of them.
    [TestMethod]
    public void LikeOnThePartitioningColumn_IsAskedAheadOfTheWindowAsOnReal()
    {
        var (_, rows) = Run("create table p (id int not null primary key, nm varchar(5) not null); insert p values (1, 'a'), (2, 'a '), (3, 'A')", "select n from (select nm, count(*) over (partition by nm) n from p) x where nm like 'a_'");
        HasCount(1, rows);
        AreEqual(1, rows[0]);
    }

    // A recompiled search is planned by the values its variables have, and so
    // seeks by the parameters it is given; any other's plan is for all values.
    [TestMethod]
    [DataRow("(@id is null or id = @id) and (@code is null or code = @code)", 1)]
    [DataRow("(@none is null or id = @none) and (@code is null or code = @code)", 1)]
    [DataRow("id = isnull(@id, id)", 1)]
    [DataRow("id = coalesce(@none, @id, id)", 1)]
    [DataRow("(@id is not null and id = @id) or (@id is null and g = 3)", 1)]
    [DataRow("(@id is null or id >= @id) and (@id is null or id < @id + 3)", 3)]
    public void RecompiledSearch_SeeksByWhatItIsGiven(string where, int expected)
    {
        const string Declared = "declare @id int = 5, @code varchar(10) = 'C5', @none int; ";
        var (trace, rows) = Run(TableOfAHundred, $"{Declared}select id from u where {where} option (recompile)");
        Contains("Seek(u)", trace, string.Join(' ', trace));
        HasCount(expected, rows);
        (trace, rows) = Run(TableOfAHundred, $"{Declared}select id from u where {where}");
        DoesNotContain("Seek(u)", trace, string.Join(' ', trace));
        HasCount(expected, rows);
    }

    // What the values leave nothing of reads no row, and what they leave whole
    // reads them all.
    [TestMethod]
    [DataRow("(@none = 1 and id = 1) or (@none = 2 and id = 2)", 0)]
    [DataRow("(@none is null or id = @none)", 100)]
    [DataRow("(@id = 5 or g = 3) and (@none is null or g = @none)", 100)]
    [DataRow("not (@id is not null and id <> @id)", 1)]
    public void RecompiledSearch_KeepsItsAnswer(string where, int expected)
    {
        foreach (var option in (string[])["", " option (recompile)"])
            HasCount(expected, Run(TableOfAHundred, $"declare @id int = 5, @none int; select id from u where {where}{option}").Rows);
    }

    private const string TableOfTimes = """
        create table m (id int not null primary key, st int not null, d datetime2(3) not null, dt datetime not null, o datetimeoffset(0) not null);
        create index ix_m_d on m (d);
        create index ix_m_dt on m (dt);
        create index ix_m_o on m (o);
        create index ix_m_st on m (st, d);
        insert m select value, value % 4, dateadd(hour, value, '2020-01-01'), dateadd(hour, value, '2020-01-01'), dateadd(hour, value, '2020-01-01') from generate_series(1, 2000)
        """;

    // The date of a column is compared as the range of times it admits, save
    // for a datetimeoffset, whose dates don't follow the order of its times.
    [TestMethod]
    [DataRow("cast(d as date) = '2020-01-05'", "RangeSeek(m)", 24)]
    [DataRow("@day = convert(date, d)", "RangeSeek(m)", 24)]
    [DataRow("cast(dt as date) = @day", "RangeSeek(m)", 24)]
    [DataRow("try_cast(d as date) between @day and dateadd(day, 1, @day)", "RangeSeek(m)", 48)]
    [DataRow("cast(d as date) < '2020-01-03'", "RangeSeek(m)", 47)]
    [DataRow("cast(d as date) in ('2020-01-05', '2020-01-07')", "Scan(m)", 48)]
    [DataRow("st = 1 and cast(d as date) = @day", "PrefixRangeSeek(m)", 6)]
    [DataRow("cast(o as date) = @day", "Scan(m)", 24)]
    [DataRow("cast(d as date) = '9999-12-31'", "Scan(m)", 0)]
    [DataRow("datediff(day, d, @day) = 0", "Scan(m)", 24)]
    public void DateOfAColumn_SeeksItsTimes(string where, string access, int expected)
    {
        var (trace, rows) = Run(TableOfTimes, $"declare @day date = '2020-01-05'; select id from m where {where}");
        Contains(access, trace, string.Join(' ', trace));
        HasCount(expected, rows);
    }

    // Real runs a function whose arguments are fixed once and seeks by its
    // value, inlined or not, rather than calling it for every row.
    [TestMethod]
    [DataRow("select id from u where id = dbo.f(5)", 1)]
    [DataRow("declare @p int = 5; select id from u where id between dbo.f(@p) and dbo.f(@p) + 2", 3)]
    [DataRow("select x.id from (values (4), (6)) v (n) join u x on x.id = dbo.f(v.n)", 2)]
    [DataRow("select v.n from (values (4), (6)) v (n) cross apply (select top (1) id from u where id = dbo.f(v.n)) x", 2)]
    public void FunctionOfFixedValues_Seeks(string query, int expected)
    {
        var connection = new Simulation().CreateDbConnection();
        connection.Open();
        foreach (var batch in (string[])[TableOfAHundred, "create function dbo.f (@i int) returns int as begin return (select id from dbo.u where g = 1 and id = 1) + @i - 1 end"])
        {
            using var setup = connection.CreateCommand();
            setup.CommandText = batch;
            _ = setup.ExecuteNonQuery();
        }
        IndexSeekDiagnostics.Sink = [];
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = query;
            using var reader = command.ExecuteReader();
            var rows = 0;
            while (reader.Read())
                rows++;
            AreEqual(expected, rows);
            DoesNotContain("Scan(u)", IndexSeekDiagnostics.Sink, string.Join(' ', IndexSeekDiagnostics.Sink));
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    // A subquery with one value for the statement gives the seek it, as real's
    // plan runs it first.
    [TestMethod]
    [DataRow("id = (select max(g) from u)", true, 1)]
    [DataRow("(select max(g) from u) = id", true, 1)]
    [DataRow("id = cast((select max(g) from u) as bigint)", true, 1)]
    [DataRow("id = (select g from u where id = 1000)", true, 0)]
    [DataRow("id = (select max(b.g) from u b where b.g < u.g + 1)", false, 9)]
    [DataRow("id = (select count(*) from u) * 0 + 5", true, 1)]
    [DataRow("id > (select max(id) from u) - 10", true, 10)]
    [DataRow("id between (select max(id) - 10 from u) and (select max(id) from u)", true, 11)]
    [DataRow("id = coalesce((select g from u where id = 1000), 5)", true, 1)]
    [DataRow("id > (select max(b.id) - 10 from u b where b.g = u.g)", false, 9)]
    public void ScalarSubqueryValue_Seeks(string where, bool seeks, int expected)
    {
        var (trace, rows) = Run(TableOfAHundred, $"select x.id from (select id from u where {where}) x");
        AreEqual(seeks, trace.Contains("Seek(u)") || trace.Contains("RangeSeek(u)"), string.Join(' ', trace));
        HasCount(expected, rows);
    }

    [TestMethod]
    public void NonUniqueIndexLeadingColumn_Seeks()
    {
        var (trace, rows) = Run("""
            create table c (id int not null, pid int not null);
            create index ix_c_pid on c (pid);
            insert c values (1, 10), (2, 10), (3, 10), (4, 20)
            """, "select id from c where pid = 10");
        Contains("Seek(c)", trace);
        HasCount(3, rows);
    }

    [TestMethod]
    public void CorrelatedExists_InnerSeeks()
    {
        var (trace, rows) = Run("""
            create table p (id int not null primary key);
            create table c (id int not null, pid int not null);
            create index ix_c_pid on c (pid);
            insert p values (1), (2), (3);
            insert c values (10, 1), (11, 1), (12, 3)
            """, "select id from p where exists (select 1 from c where c.pid = p.id)");
        Contains("Seek(c)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void CorrelatedScalarSubquery_InnerSeeks()
    {
        var (trace, rows) = Run("""
            create table p (id int not null primary key);
            create table c (pid int not null primary key, amount int not null);
            insert p values (1), (2);
            insert c values (1, 100), (2, 200)
            """, "select (select amount from c where c.pid = p.id) from p where id = 2");
        Contains("Seek(c)", trace);
        HasCount(1, rows);
        AreEqual(200, rows[0]);
    }

    [TestMethod]
    public void StringKey_CaseInsensitiveCollation_Seeks()
    {
        var (trace, rows) = Run("""
            create table t (code varchar(10) not null primary key);
            insert t values ('Abc'), ('Def')
            """, "select code from t where code = 'ABC'");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
    }

    [TestMethod]
    public void CharKey_TrailingSpaceInsensitive_Seeks()
    {
        var (trace, rows) = Run("""
            create table t (c char(5) not null primary key);
            insert t values ('ab')
            """, "select c from t where c = 'ab'");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
    }

    [TestMethod]
    public void TypeMismatchProbe_PromotesAndSeeks()
    {
        var (trace, rows) = Run("""
            create table t (id int not null primary key);
            insert t values (5)
            """, "declare @v bigint = 5; select id from t where id = @v");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
    }

    [TestMethod]
    public void OutOfDomainProbe_SeeksToEmptyBucket()
    {
        var (trace, rows) = Run("""
            create table t (id int not null primary key);
            insert t values (1), (2)
            """, "declare @v bigint = 9999999999; select id from t where id = @v");
        Contains("Seek(t)", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void SeekWithResidualPredicate_AppliesBoth()
    {
        var (trace, rows) = Run(TableT, "select id from t where id = 2 and val > 10");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
    }

    // ---- pure conversions on the value side are peeled and still seek ----

    [TestMethod]
    public void CastLiteralValueSide_Seeks()
    {
        var (trace, rows) = Run(TableT, "select val from t where id = cast(2 as bigint)");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void ConvertVariableValueSide_Seeks()
    {
        var (trace, rows) = Run(TableT, "declare @v bigint = 2; select val from t where id = convert(int, @v)");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void ParenthesizedValueSide_Seeks()
    {
        var (trace, rows) = Run(TableT, "select val from t where id = ((2))");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void CorrelatedCastOfOuterRef_InnerSeeks()
    {
        var (trace, rows) = Run("""
            create table p (id int not null primary key);
            create table c (id int not null, pid int not null);
            create index ix_c_pid on c (pid);
            insert p values (1), (2), (3);
            insert c values (10, 1), (11, 3)
            """, "select id from p where exists (select 1 from c where c.pid = cast(p.id as bigint))");
        Contains("Seek(c)", trace);
        HasCount(2, rows);
    }

    // Peeling a conversion that bottoms out in a column of THIS source must not
    // seek — the value isn't row-invariant.
    [TestMethod]
    public void CastOfSameTableColumn_Declines()
    {
        var (trace, rows) = Run(TableT, "select id from t where id = cast(val as bigint)");
        Contains("Scan(t)", trace);
        DoesNotContain("Seek(t)", trace);
        IsEmpty(rows);
    }

    // ---- composite (multi-column prefix) seeks ----

    private const string CompositeT = """
        create table t (a int not null, b int not null, v int not null, primary key (a, b));
        insert t values (1, 10, 100), (1, 20, 200), (1, 30, 300), (2, 10, 400)
        """;

    [TestMethod]
    public void CompositeKey_FullEquality_SeeksOnWholePrefix()
    {
        var (trace, rows) = Run(CompositeT, "select v from t where a = 1 and b = 20");
        Contains("Seek(t)", trace);
        Contains("SeekWidth(t,2)", trace);
        HasCount(1, rows);
        AreEqual(200, rows[0]);
    }

    // Conjunct order doesn't matter — columns map to the index prefix by ordinal.
    [TestMethod]
    public void CompositeKey_ReversedConjunctOrder_SeeksOnWholePrefix()
    {
        var (trace, rows) = Run(CompositeT, "select v from t where b = 20 and a = 1");
        Contains("SeekWidth(t,2)", trace);
        HasCount(1, rows);
        AreEqual(200, rows[0]);
    }

    // Only the leading column is constrained: seek narrows on it alone, the
    // second key column stays unfiltered.
    [TestMethod]
    public void CompositeKey_LeadingColumnOnly_SeeksWidthOne()
    {
        var (trace, rows) = Run(CompositeT, "select v from t where a = 1");
        Contains("SeekWidth(t,1)", trace);
        HasCount(3, rows);
    }

    // A non-selective leading column is exactly the case the prefix seek exists
    // for: the bit flag alone barely narrows, the full (flag, id) prefix is precise.
    [TestMethod]
    public void CompositeIndex_NonSelectiveLeadingFlag_SeeksOnWholePrefix()
    {
        var (trace, rows) = Run("""
            create table t (finalized bit not null, item int not null, v int not null);
            create index ix on t (finalized, item);
            insert t values (1, 5, 50), (1, 6, 60), (0, 5, 70), (1, 5, 80)
            """, "select v from t where finalized = 1 and item = 5");
        Contains("SeekWidth(t,2)", trace);
        HasCount(2, rows);
    }

    // index (a, b, c) with the middle column unconstrained: the prefix stops at
    // the first gap, so only the leading column anchors the seek.
    [TestMethod]
    public void CompositeIndex_GapInPrefix_SeeksUpToGap()
    {
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, c int not null, v int not null);
            create index ix on t (a, b, c);
            insert t values (1, 10, 100, 1), (1, 20, 100, 2), (2, 10, 100, 3)
            """, "select v from t where a = 1 and c = 100");
        Contains("SeekWidth(t,1)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void ThreeColumnKey_FullEquality_SeeksOnWholePrefix()
    {
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, c int not null, v int not null, primary key (a, b, c));
            insert t values (1, 10, 100, 1), (1, 10, 200, 2), (1, 20, 100, 3)
            """, "select v from t where a = 1 and b = 10 and c = 200");
        Contains("SeekWidth(t,3)", trace);
        HasCount(1, rows);
        AreEqual(2, rows[0]);
    }

    // A NULL on a non-leading key component can't anchor a seek, so the prefix
    // stops before it; the residual `b = @n` then excludes every candidate.
    [TestMethod]
    public void CompositeKey_NullSecondComponent_SeeksLeadingThenExcludes()
    {
        var (trace, rows) = Run(CompositeT, "declare @n int = null; select v from t where a = 1 and b = @n");
        Contains("SeekWidth(t,1)", trace);
        IsEmpty(rows);
    }

    // Correlated composite seek: the inner re-keys both prefix columns per outer
    // row off the shared per-heap cache.
    [TestMethod]
    public void CompositeKey_CorrelatedExists_InnerSeeksWholePrefix()
    {
        var (trace, rows) = Run("""
            create table p (a int not null, b int not null);
            create table c (a int not null, b int not null, primary key (a, b));
            insert p values (1, 10), (1, 99), (2, 10);
            insert c values (1, 10), (2, 10)
            """, "select b from p where exists (select 1 from c where c.a = p.a and c.b = p.b)");
        Contains("SeekWidth(c,2)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void NullProbe_SeeksToNothing()
    {
        var (trace, rows) = Run(TableT, "declare @v int = null; select id from t where id = @v");
        Contains("Seek(t)", trace);
        IsEmpty(rows);
    }

    // ---- the seek correctly declines (full scan) ----

    [TestMethod]
    public void NonIndexedColumn_Declines()
    {
        var (trace, rows) = Run(TableT, "select id from t where val = 50");
        Contains("Scan(t)", trace);
        DoesNotContain("Seek(t)", trace);
        HasCount(1, rows);
    }

    [TestMethod]
    public void AggregateProjection_EqualityFilter_Seeks()
    {
        // The aggregate projector narrows its buffered input through the same
        // seek as the row projector — SELECT agg(...) WHERE indexedcol = x seeks.
        var (trace, rows) = Run(TableT, "select count(*) from t where id = 2");
        Contains("Seek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        HasCount(1, rows);
        AreEqual(1, rows[0]);
    }

    [TestMethod]
    public void WindowProjection_EqualityFilter_Seeks()
    {
        // The window projector narrows its buffered input through the same
        // seek as the row / aggregate projectors. Without this, an OVER clause
        // silently defeats a perfectly sargable WHERE (the regression that
        // was making running-total-per-parent EF queries scan the table).
        var (trace, rows) = Run(TableT,
            "select val, sum(val) over (order by id) from t where id = 2");
        Contains("Seek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void InList_OnIndexedColumn_Seeks()
    {
        // `col IN (a, b, c)` is logically `col=a OR col=b OR col=c` — every
        // candidate is a stable value, so the seek fires one probe per
        // candidate and unions the buckets. EF Core's `Contains(...)` against
        // a small list emits exactly this shape.
        var (trace, rows) = Run(TableT, "select val from t where id in (1, 3)");
        Contains("Seek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        HasCount(2, rows);
        Contains(5, rows);
        Contains(500, rows);
    }

    [TestMethod]
    public void InList_NoMatches_SeeksEmpty()
    {
        // Non-matching IN-list probes still seek (every key misses its bucket);
        // the trace must show Seek (no Scan) and the result is empty.
        var (trace, rows) = Run(TableT, "select val from t where id in (99, 100)");
        Contains("Seek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void InList_SingleValue_Seeks()
    {
        // A one-element IN list is the same shape as a single equality — both
        // routes (the equality fast path AND the family fast path) should
        // land on the same single probe.
        var (trace, rows) = Run(TableT, "select val from t where id in (2)");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void InList_WithNull_SkipsNullKeepsRest()
    {
        // A NULL element in the IN list can never match (= against NULL is
        // UNKNOWN). It's silently dropped from the probe set; the non-NULL
        // candidates still anchor the seek.
        var (trace, rows) = Run(TableT, "select val from t where id in (1, null, 3)");
        Contains("Seek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void InList_AllNull_Declines()
    {
        // When every IN-list element is NULL the predicate can never be
        // TRUE, which settles while compiling: the statement reads nothing.
        var (trace, rows) = Run(TableT, "select val from t where id in (null, null)");
        IsEmpty(trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void NotIn_Declines()
    {
        // `col NOT IN (...)` is AND-of-inequalities, not a positive equality
        // family — the seek path can't narrow it without sorted-index
        // support, so it falls through to scan.
        var (trace, rows) = Run(TableT, "select val from t where id not in (1, 3)");
        Contains("Scan(t)", trace);
        DoesNotContain("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void OrEqualityChain_OnIndexedColumn_Seeks()
    {
        // `col = a OR col = b OR col = c` is equivalent to an IN list and
        // takes the same multi-probe seek; nested OR-trees flatten through
        // the recursive TryGetEqualityFamily walk.
        var (trace, rows) = Run(TableT, "select val from t where id = 1 or id = 3");
        Contains("Seek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void OrEqualityChain_ReversedSides_Seeks()
    {
        // Either side of each equality may carry the column; the family
        // walker accepts both `id = lit` and `lit = id` in the same chain.
        var (trace, rows) = Run(TableT, "select val from t where 1 = id or id = 3");
        Contains("Seek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void OrEqualityChain_MixedColumns_Declines()
    {
        // A single column must anchor the whole chain. `id = 1 OR val = 50`
        // can't seek (the rows behind `val = 50` aren't indexed by val), so
        // the family extractor rejects the chain and the path scans.
        var (trace, rows) = Run(TableT, "select id from t where id = 1 or val = 50");
        Contains("Scan(t)", trace);
        DoesNotContain("Seek(t)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void OrChain_WithNonEqualityLeaf_Declines()
    {
        // Non-equality leaves (range, IS NULL, etc.) abort the chain walk —
        // a single non-positive-equality breaks the family shape, so the
        // whole conjunct falls through to scan rather than narrowing.
        var (trace, rows) = Run(TableT, "select id from t where id = 1 or id > 2");
        Contains("Scan(t)", trace);
        DoesNotContain("Seek(t)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void InListCombinedWithEquality_CompositeKeySeeksWholePrefix()
    {
        // `a = x AND b IN (y, z)` expands to two probes against a composite
        // (a, b) key — the prefix width is still 2 (the IN-list is on the
        // trailing key column), each probe is one cartesian-product tuple.
        var setup = """
            create table c (a int not null, b int not null, payload int, constraint pk_c primary key (a, b));
            insert c values (1, 10, 100), (1, 20, 200), (1, 30, 300), (2, 10, 999)
            """;
        var (trace, rows) = Run(setup, "select payload from c where a = 1 and b in (10, 30) order by b");
        Contains("Seek(c)", trace);
        Contains("SeekWidth(c,2)", trace);
        DoesNotContain("Scan(c)", trace);
        HasCount(2, rows);
        AreEqual(100, rows[0]);
        AreEqual(300, rows[1]);
    }

    [TestMethod]
    public void InListOnBothCompositeColumns_SeeksCartesian()
    {
        // Two IN lists on a composite key drive a cartesian product of
        // probes: `a IN (1, 2) AND b IN (10, 20)` → four probes against
        // (a, b). Each probe hits at most one bucket so duplicates can't
        // appear in the candidate stream.
        var setup = """
            create table c (a int not null, b int not null, payload int, constraint pk_c primary key (a, b));
            insert c values (1, 10, 1), (1, 20, 2), (2, 10, 3), (2, 20, 4), (3, 30, 999)
            """;
        var (trace, rows) = Run(setup, "select payload from c where a in (1, 2) and b in (10, 20) order by payload");
        Contains("Seek(c)", trace);
        Contains("SeekWidth(c,2)", trace);
        DoesNotContain("Scan(c)", trace);
        HasCount(4, rows);
    }

    [TestMethod]
    public void RcsiRead_NoVersions_Seeks()
    {
        // With an empty version store every row is implicitly committed at
        // Xmin 0 (visible to every snapshot), so the live-heap index is sound
        // for an RCSI reader — the seek fires instead of forcing a full scan.
        var (trace, rows) = Run($"alter database simulated set read_committed_snapshot on; {TableT}",
            "select val from t where id = 2");
        Contains("Seek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void RcsiRead_WithLiveVersionChain_Seeks()
    {
        // An open writer leaves a version chain on the table. The RCSI reader
        // still seeks (it no longer declines table-wide on any version chain),
        // materializing each candidate through the version store: it sees the
        // pre-write committed value of the row the writer touched and the
        // unaffected value of another, both via the seek.
        var sim = new Simulation();
        using var reader = sim.CreateDbConnection();
        reader.Open();
        using (var setup = reader.CreateCommand())
        {
            setup.CommandText = $"alter database simulated set read_committed_snapshot on; {TableT}";
            _ = setup.ExecuteNonQuery();
        }

        using var writer = sim.CreateDbConnection();
        writer.Open();
        using var writeCmd = writer.CreateCommand();
        writeCmd.CommandText = "begin tran; update t set val = 999 where id = 1";
        _ = writeCmd.ExecuteNonQuery();

        IndexSeekDiagnostics.Sink = [];
        try
        {
            AreEqual(50, ReadVal(reader, "select val from t where id = 2"));
            Contains("Seek(t)", IndexSeekDiagnostics.Sink);
            DoesNotContain("Scan(t)", IndexSeekDiagnostics.Sink);

            // The touched row reads its last-committed value (5), not the
            // writer's uncommitted 999 — resolved through the version store on
            // the seek path.
            AreEqual(5, ReadVal(reader, "select val from t where id = 1"));
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    [TestMethod]
    public void SnapshotRead_AfterCommittedKeyChange_SeekStaysCorrect()
    {
        // The false-negative case the table-wide decline used to guard against:
        // a committed UPDATE moves a row's PRIMARY KEY (2 -> 99) after a SNAPSHOT
        // reader pins its snapshot. The reader must still find the row by its
        // old key (the live heap no longer has id = 2, so the bucket misses it —
        // the version-chain sweep is what recovers it) and must NOT see it under
        // the new key (the snapshot predates that commit). Both stay seeks.
        var sim = new Simulation();
        using var reader = sim.CreateDbConnection();
        reader.Open();
        using (var setup = reader.CreateCommand())
        {
            setup.CommandText =
                $"alter database simulated set allow_snapshot_isolation on; {TableT}";
            _ = setup.ExecuteNonQuery();
        }

        // Pin the snapshot before the writer commits.
        Exec(reader, "set transaction isolation level snapshot");
        Exec(reader, "begin tran");
        _ = ReadVal(reader, "select count(*) from t");

        using (var writer = sim.CreateDbConnection())
        {
            writer.Open();
            Exec(writer, "update t set id = 99 where id = 2");
        }

        IndexSeekDiagnostics.Sink = [];
        try
        {
            // Old key still resolves to the snapshot-visible row (val 50).
            AreEqual(50, ReadVal(reader, "select val from t where id = 2"));
            // New key is invisible to this snapshot — found in the live bucket
            // but the resolved version carries the old key, so the residual
            // WHERE drops it.
            IsNull(ReadVal(reader, "select val from t where id = 99"));
            Contains("Seek(t)", IndexSeekDiagnostics.Sink);
            DoesNotContain("Scan(t)", IndexSeekDiagnostics.Sink);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }

        Exec(reader, "commit");
    }

    private static void Exec(SimulatedDbConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        _ = cmd.ExecuteNonQuery();
    }

    private static object? ReadVal(SimulatedDbConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        return r.Read() ? (r.IsDBNull(0) ? null : r.GetValue(0)) : null;
    }

    [TestMethod]
    public void RepeatableReadHint_Seeks()
    {
        // A tx-scoped row lock seeks like any read: it keeps the lock on the
        // rows it reads that qualify, as real's does, so narrowing the read is
        // what matches real's footprint.
        var (trace, rows) = Run(TableT, "select val from t with (repeatableread) where id = 2");
        Contains("Seek(t)", trace);
        HasCount(1, rows);
    }

    // ---- a value side naming a column of a MULTI-source plan: classified as a
    // sibling of that plan's own FROM (declines — it isn't readable before the
    // join runs) or as an escape to the enclosing scope (seeks — the enclosing
    // row is fixed for one execution of this plan, exactly like a variable). ----

    /// <summary>
    /// Parent / child / grandchild, every join column indexed, so a filter on
    /// any of them can seek. <c>gc</c> holds ten rows per <c>ch</c> row so a
    /// per-outer seek and a whole-table hash build are far apart.
    /// </summary>
    private const string OuterScopeSetup = """
        create table p (id int not null primary key);
        create table ch (id int not null primary key, p_id int not null, amt int not null);
        create table gc (id int not null primary key, ch_id int not null, amt int not null);
        create index ix_ch_p on ch (p_id);
        create index ix_gc_ch on gc (ch_id);
        declare @i int = 1, @j int = 0;
        while @i <= 20 begin
          insert p values (@i);
          insert ch values (@i, @i, @i * 10);
          set @j = 0;
          while @j < 10 begin
            insert gc values (@i * 100 + @j, @i, @j);
            set @j += 1;
          end
          set @i += 1;
        end
        """;

    /// <summary>
    /// The cliff shape: a correlated SELECT-list subquery whose own FROM is a
    /// join. The subquery's <c>ch.p_id = p.id</c> conjunct names a column of
    /// the <em>enclosing</em> query, so it anchors a seek on <c>ch</c> — before
    /// this classification the multi-source pushdown refused every column value
    /// side and the join hash-built the whole child table once per outer row.
    /// </summary>
    [TestMethod]
    public void CorrelatedSubqueryOverAJoin_SeeksTheOuterValue()
    {
        var (trace, rows) = Run(OuterScopeSetup, """
            select (select sum(gc.amt) from ch join gc on gc.ch_id = ch.id where ch.p_id = p.id)
            from p where p.id = 3
            """);
        Contains("Seek(ch)", trace);
        HasCount(1, rows);
        AreEqual(45, rows[0]);
    }

    /// <summary>
    /// The same shape one level deeper: the innermost plan's value side names
    /// the outermost query's column, which reaches it through chained outer
    /// resolvers. The classification only asks "does this escape my own FROM",
    /// so depth doesn't enter into it.
    /// </summary>
    [TestMethod]
    public void DepthTwoCorrelation_SeeksTheOutermostValue()
    {
        var (trace, rows) = Run(OuterScopeSetup, """
            select (select (select sum(gc.amt) from ch join gc on gc.ch_id = ch.id where ch.p_id = p.id)
                    from p as mid where mid.id = p.id)
            from p where p.id = 4
            """);
        Contains("Seek(ch)", trace);
        HasCount(1, rows);
        AreEqual(45, rows[0]);
    }

    /// <summary>
    /// <c>EXISTS</c> over a joined inner narrows the same way, and the answer
    /// is unchanged from the scan it replaces.
    /// </summary>
    [TestMethod]
    public void CorrelatedExistsOverAJoin_SeeksTheOuterValue()
    {
        var (trace, rows) = Run(OuterScopeSetup, """
            select p.id from p
            where exists (select 1 from ch join gc on gc.ch_id = ch.id where ch.p_id = p.id and gc.amt = 7)
              and p.id <= 3
            """);
        Contains("Seek(ch)", trace);
        HasCount(3, rows);
    }

    /// <summary>
    /// …as does <c>IN (SELECT …)</c> over one.
    /// </summary>
    [TestMethod]
    public void CorrelatedInOverAJoin_SeeksTheOuterValue()
    {
        var (trace, rows) = Run(OuterScopeSetup, """
            select p.id from p
            where p.id in (select ch.p_id from ch join gc on gc.ch_id = ch.id where ch.p_id = p.id)
              and p.id <= 2
            """);
        Contains("Seek(ch)", trace);
        HasCount(2, rows);
    }

    /// <summary>
    /// Two sources whose <em>indexed</em> column each carries the WHERE
    /// equality, joined on an unindexed pair so the join itself can't seek —
    /// any <c>Seek</c> here could only come from the WHERE pushdown.
    /// </summary>
    private const string SiblingSetup = """
        create table s1 (id int not null primary key, k int not null, tag int not null);
        create table s2 (id int not null primary key, k int not null, tag int not null);
        create index ix_s1_k on s1 (k);
        create index ix_s2_k on s2 (k);
        insert s1 values (1, 7, 100), (2, 8, 200), (3, 4, 300);
        insert s2 values (1, 7, 100), (2, 9, 200), (3, 1, 300);
        create table drv (id int not null primary key);
        insert drv values (1), (2)
        """;

    /// <summary>
    /// A WHERE equating two sources of the SAME plan is a sibling reference on
    /// both sides, so neither source narrows — the value isn't readable before
    /// the join runs, and treating it as an enclosing-scope escape would seek
    /// on whatever the (absent) outer resolver returned, here dropping the one
    /// matching row.
    /// </summary>
    [TestMethod]
    public void SiblingSourceColumn_DeclinesBothSides()
    {
        var (trace, rows) = Run(SiblingSetup, "select s1.id from s1 join s2 on s1.tag = s2.tag where s1.k = s2.k");
        Contains("Scan(s1)", trace);
        DoesNotContain("Seek(s1)", trace);
        DoesNotContain("Seek(s2)", trace);
        HasCount(1, rows);
        AreEqual(1, rows[0]);
    }

    /// <summary>
    /// The same decline on the range path, where mistaking a sibling for an
    /// enclosing-scope value is visibly destructive even with no enclosing
    /// scope at all: the probe would read as NULL, and a NULL range bound seeks
    /// to <em>empty</em> (every comparison UNKNOWN) rather than declining, so
    /// the matching row would vanish.
    /// </summary>
    [TestMethod]
    public void SiblingSourceColumn_RangeBound_Declines()
    {
        var (trace, rows) = Run(SiblingSetup, "select s1.id from s1 join s2 on s1.tag = s2.tag where s1.k > s2.k");
        Contains("Scan(s1)", trace);
        DoesNotContain("Seek(s1)", trace);
        DoesNotContain("Seek(s2)", trace);
        HasCount(1, rows);
        AreEqual(3, rows[0]);
    }

    /// <summary>
    /// The sibling decline is decided against the plan's own FROM, not the name
    /// alone: the inner query's <c>s2</c> shadows an <c>s2</c> the enclosing
    /// query also reads, so <c>s1.k = s2.k</c> has to bind to the inner one and
    /// stay residual. Reading it as an enclosing-scope escape would seek
    /// <c>s1</c> on the <em>outer</em> row's <c>k</c> — a real value, so the
    /// wrong rows rather than a declined probe — and the query would answer
    /// nothing. The read narrows by the outer row's <c>tag</c> alone, through
    /// the statement's partition of <c>s1</c>'s unindexed column.
    /// </summary>
    /// <summary>A table variable's key seeks as a table's does.</summary>
    [TestMethod]
    public void TableVariableKey_Seeks()
    {
        var (trace, rows) = Run("select 1", "declare @t table (id int primary key, v int); insert @t select value, value * 10 from generate_series(1, 100); select v from @t where id = 5");
        Contains("Seek(@t)", trace);
        DoesNotContain("Scan(@t)", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void ShadowedSiblingColumn_BindsToTheInnerPlan()
    {
        var (trace, rows) = Run(SiblingSetup, """
            select drv.id from drv, s2
            where s2.id = 2
              and exists (select 1 from s1 join s2 on s1.tag = s2.tag
                          where s1.k = s2.k and s1.tag = drv.id * 100)
            """);
        Contains("PartitionLookup(s1)", trace);
        DoesNotContain("Seek(s1)", trace);
        HasCount(1, rows);
        AreEqual(1, rows[0]);
    }

    // ---- incremental maintenance (no warm-up): the per-Heap cache applies the
    // mutation journal delta instead of rebuilding on every write. CacheReplay /
    // CacheBuild trace which path a seek took; CacheBuild means a full scan
    // rebuild, CacheReplay means the incremental delta. ----

    private static List<object?> ReadRows(SimulatedDbConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var rows = new List<object?>();
        while (r.Read())
            rows.Add(r.IsDBNull(0) ? null : r.GetValue(0));
        return rows;
    }

    // Opens a connection, runs setup, warms the per-Heap seek cache (the warm
    // seek builds the entry and activates the journal — untraced, Sink is null),
    // runs `mutate`, then captures `probe`'s trace + first-column rows. The
    // captured read exercises the incrementally-maintained cache.
    private static (List<string> Trace, List<object?> Rows) WarmMutateProbe(string setup, string warm, string mutate, string probe)
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, setup);
        _ = ReadVal(c, warm);
        Exec(c, mutate);
        IndexSeekDiagnostics.Sink = [];
        try
        {
            return (IndexSeekDiagnostics.Sink, ReadRows(c, probe));
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    // An UPDATE leaving a row's key alone leaves the key order as the scans
    // before it listed it, so a loop updating a table it scans out of heap
    // order goes on reading by it; one changing the key has it listed again.
    [TestMethod]
    [DataRow("update t set v = 1 where id = 1", false, 1)]
    [DataRow("update t set id = 100 where id = 1", true, 2)]
    public void UpdateLeavingTheKeyAlone_KeepsTheKeyOrder(string update, bool listsAgain, int first)
    {
        var (trace, rows) = WarmMutateProbe(
            "create table t (id int not null primary key, v int not null); insert t select 51 - value, 0 from generate_series(1, 50)",
            "select max(v) from t",
            update,
            "select id from t");
        AreEqual(listsAgain, trace.Contains("KeyOrderBuild"));
        AreEqual(first, rows[0]);
    }

    // Every shape of bound on an ordered read answers as the scan of an
    // unindexed copy does, locking each row or under READ_COMMITTED_SNAPSHOT,
    // whose reads cut their rows from one listing of the whole order once they
    // have copied as many as it holds, till the next write.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void BoundedOrderedReads_AnswerAsTheScanDoes(bool rowVersions, bool nullable)
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        if (rowVersions)
            Exec(c, "alter database current set read_committed_snapshot on");
        var column = nullable ? "null" : "not null";
        Exec(c, $"""
            create table seeked (id int not null primary key, a int not null, b nvarchar(10) {column});
            create index ix on seeked (a, b);
            create table scanned (id int not null primary key, a int not null, b nvarchar(10) {column});
            """);
        string?[] names = ["", "a", "B", "b", "bb", "C", "x", .. nullable ? [null] : Array.Empty<string?>()];
        var id = 0;
        for (var a = 0; a < 6; a++)
        {
            foreach (var name in names)
            {
                var b = name is null ? "null" : $"N'{name}'";
                Exec(c, $"insert seeked values ({id}, {a}, {b}); insert scanned values ({id}, {a}, {b});");
                id++;
            }
        }

        string[] ranges =
        [
            "a = 2 and b > N'b'", "a = 2 and b >= N'b'", "a = 2 and b < N'b'", "a = 2 and b <= N'B'",
            "a = 2 and b between N'a' and N'bb'", "a > 2", "a >= 2", "a < 2", "a <= 2", "a between 1 and 3",
            "a > 1 and a < 4", "a = 5 and b > N''", "a > 5", "a < 0", "a = 3 and b like N'b%'",
        ];
        void Check(string phase)
        {
            foreach (var range in ranges)
            {
                var expected = ReadRows(c, $"select id from scanned where {range} order by a, b, id");
                CollectionAssert.AreEqual(expected, ReadRows(c, $"select id from seeked where {range} order by a, b, id"), $"{range} ({phase})");
                // By the index's own columns, rows sharing both going by the
                // clustered key, and backwards last first.
                CollectionAssert.AreEqual(expected, ReadRows(c, $"select id from seeked where {range} order by a, b"), $"{range} by the index ({phase})");
                // A column with NULLs is sorted, which leaves the tied as they come.
                if (nullable)
                    continue;
                expected.Reverse();
                CollectionAssert.AreEqual(expected, ReadRows(c, $"select id from seeked where {range} order by a desc, b desc"), $"{range} backwards ({phase})");
            }
        }

        for (var round = 0; round < 6; round++)
            Check("before the write");
        Exec(c, "insert seeked values (100, 2, N'bc'); insert scanned values (100, 2, N'bc');");
        for (var round = 0; round < 6; round++)
            Check("after the write");
    }

    // A key past the Latin1-General table's repertoire weighs within the
    // table's one order — an ideographic space or a fullwidth hyphen as the
    // character it's a wide form of, a combining mark as an accent, a Greek
    // letter after the table's letters — so the place a key is kept at
    // follows the comparison the bounds are judged by: every read answers as
    // the scan of an unindexed copy does, whichever spelling came first.
    [TestMethod]
    public void KeysPastTheTable_SeekAsTheScanReads()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table seeked (id int not null primary key, v nvarchar(20) collate Latin1_General_CI_AS not null);
            create index ix on seeked (v);
            create table scanned (id int not null primary key, v nvarchar(20) collate Latin1_General_CI_AS not null);
            """);
        string[] values =
        [
            "N'Customer' + nchar(160) + N'12'", "N'Customer' + nchar(12288) + N'12'", "N'Customer 12'", "N'Customer' + nchar(8239) + N'12'",
            "N'Customer' + nchar(65293) + N'12'", "N'Customer-12'", "N'Customer''12'", "N'Customer' + nchar(8217) + N'12'", "N'Customer 13'",
            "N'100'", "N'100%'", "N'112'", "nchar(185) + N'12'", "N'10/'", "N'101'", "nchar(12288) + N'12'", "nchar(8239) + N'12'",
            "N'1' + nchar(65293) + N'2'", "N'10' + nchar(769)", "N'-1' + nchar(8217) + N'2'", "N'''1' + nchar(8217) + N'2'", "nchar(945) + N'12'",
            "nchar(8203) + N'1' + nchar(8239) + N'0' + nchar(8239) + N'0'", "nchar(8203) + N'1' + nchar(8239) + N'0' + nchar(8239) + nchar(8320)",
        ];
        for (var id = 0; id < values.Length; id++)
            Exec(c, $"insert seeked values ({id}, {values[id]}); insert scanned values ({id}, {values[id]});");

        string[] predicates =
        [
            "v >= N'10/' and v < N'101'", "v like N'100%'", @"v like N'100\%%' escape '\'", "v >= N'Customer 12' and v < N'Customer 13'",
            "v = N'Customer 12'", "v = N'Customer-12'", "v like N'Customer 12%'", "v like N'Customer-1%'", "v > N'1'", "v < N'Customer'",
        ];
        foreach (var predicate in predicates)
        {
            CollectionAssert.AreEqual(
                ReadRows(c, $"select id from scanned where {predicate} order by v, id"),
                ReadRows(c, $"select id from seeked where {predicate} order by v, id"),
                predicate);
        }
    }

    // A search of an index's keys needs them in one total order. Each of these
    // holds a character past the
    // Latin1-General table — a figure, narrow or ideographic space, a
    // subscript or fullwidth digit, a combining mark — which the table's one
    // order places, so the seek reads every row the scan does.
    [TestMethod]
    public void BoundedReads_OverKeysPastTheTable_ReadTheRowsTheScanReads()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table seeked (id int not null primary key, v nvarchar(20) collate Latin1_General_CI_AS not null);
            create index ix on seeked (v);
            create table scanned (id int not null primary key, v nvarchar(20) collate Latin1_General_CI_AS not null);
            insert seeked values (1, nchar(8199) + N'1' + nchar(160) + N'0-%'), (2, N' 1' + nchar(8239) + N'0' + nchar(8239) + N'0'),
                (3, N'.1' + nchar(12288) + N'0''' + nchar(8320)), (4, N' 1 0' + nchar(769) + nchar(65296));
            insert scanned select * from seeked;
            """);
        CollectionAssert.AreEquivalent(
            ReadRows(c, "select id from scanned where v >= N''"),
            ReadRows(c, "select id from seeked where v >= N''"));
    }

    // A column sought in one type and then another, or through two indexes that
    // go on from it differently, keeps an entry for each, so that statements
    // taking turns don't have the table scanned for one every time.
    [TestMethod]
    [DataRow("id = 7", "id = cast(7 as bigint)")]
    [DataRow("id = 7", "id = 7.0")]
    [DataRow("v = 'v7'", "v = N'v7'")]
    [DataRow("v > 'v8' and v < 'v90'", "v > N'v8' and v < N'v90'")]
    [DataRow("a = 7 and b = 7", "a = 7 and d = 7")]
    [DataRow("a = 7 and b = 7", "a = 7")]
    public void SeeksTakingTurns_KeepAnEntryEach(string first, string second)
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table t (id int not null primary key, v varchar(10) not null, a int not null, b int not null, d int not null, index iv (v), index ab (a, b), index ad (a, d));
            insert t select value, concat('v', value), value % 10, value % 100, value % 1000 from generate_series(1, 200)
            """);
        var statements = new[] { $"select id from t where {first}", $"select id from t where {second}" };
        var expected = Array.ConvertAll(statements, sql => ReadRows(c, sql));
        IndexSeekDiagnostics.Sink = [];
        try
        {
            for (var round = 0; round < 3; round++)
            {
                Exec(c, $"insert t values ({1000 + round}, 'x', 0, 0, 0)");
                for (var i = 0; i < statements.Length; i++)
                    CollectionAssert.AreEqual(expected[i], ReadRows(c, statements[i]), statements[i]);
            }
            Contains("CacheReplay", IndexSeekDiagnostics.Sink);
            DoesNotContain("CacheBuild", IndexSeekDiagnostics.Sink);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    // An nvarchar value orders a varchar column of a SQL_ collation otherwise
    // than the index does. Its seeks take their rows from an entry in that
    // order, whatever the values' lengths, and a narrow range is sought and
    // sorted rather than the whole index walked.
    [TestMethod]
    [DataRow("v = @a", "")]
    [DataRow("v in (@a, @longer)", "")]
    [DataRow("v > @a and v < @longer", "RangeSeek(t)")]
    [DataRow("v > @a and v < @longer order by v", "RangeSeek(t)")]
    [DataRow("v between @a and @b order by v desc", "RangeSeek(t)")]
    public void VarcharColumn_ByNvarcharValues_Seeks(string where, string also)
    {
        var (trace, rows) = Run(
            "create table t (id int not null primary key, v varchar(8) not null, index i (v)); insert t select value, concat('v', value + 10000) from generate_series(1, 2000)",
            $"declare @a nvarchar(8) = N'v10010', @b nvarchar(8) = N'v10015', @longer nvarchar(12) = N'v10015'; select v from t where {where}");
        Contains("Seek(t)", trace);
        if (also.Length != 0)
            Contains(also, trace);
        DoesNotContain("Scan(t)", trace);
        IsNotEmpty(rows);
    }

    // Past the most entries a column keeps, the one read longest ago makes way,
    // and a seek that wants it again has it built.
    [TestMethod]
    public void SeeksInManyTypes_KeepTheEntriesReadLast()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create table t (s smallint not null, index ix (s)); insert t select value from generate_series(1, 200)");
        List<string> Seek(string type)
        {
            IndexSeekDiagnostics.Sink = [];
            try
            {
                HasCount(1, ReadRows(c, $"select s from t where s = cast(7 as {type})"));
                return IndexSeekDiagnostics.Sink;
            }
            finally
            {
                IndexSeekDiagnostics.Sink = null;
            }
        }

        string[] types = ["smallint", "int", "bigint", "decimal(9, 2)", "float"];
        foreach (var type in types)
            Contains("CacheBuild", Seek(type));
        foreach (var type in types[1..])
            DoesNotContain("CacheBuild", Seek(type));
        Contains("CacheBuild", Seek("smallint"));
    }

    [TestMethod]
    public void InsertAfterWarmup_ReplaysDelta_FindsNewRow()
    {
        var (trace, rows) = WarmMutateProbe(
            TableT, "select val from t where id = 1", "insert t values (4, 40)", "select val from t where id = 4");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        Contains("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(40, rows[0]);
    }

    [TestMethod]
    public void UpdateIndexedKeyAfterWarmup_RowLeavesOldBucket()
    {
        // In-place key change: the row must vanish from the old key's bucket and
        // appear under the new one, all via the Update journal event's
        // remove-old / add-new.
        var (trace, rows) = WarmMutateProbe(
            TableT, "select val from t where id = 1", "update t set id = 99 where id = 2", "select val from t where id = 2");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void UpdateIndexedKeyAfterWarmup_RowFoundUnderNewKey()
    {
        var (trace, rows) = WarmMutateProbe(
            TableT, "select val from t where id = 1", "update t set id = 99 where id = 2", "select val from t where id = 99");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        HasCount(1, rows);
        AreEqual(50, rows[0]);
    }

    [TestMethod]
    public void DeleteAfterWarmup_ReplaysDelta_RowGone()
    {
        var (trace, rows) = WarmMutateProbe(
            TableT, "select val from t where id = 1", "delete from t where id = 2", "select val from t where id = 2");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        IsEmpty(rows);
    }

    // ---- a rollback journals its reversal, so the next seek replays it rather
    // than rebuilding the cache from a scan. ----

    // Runs setup, warms the cache, runs each of `steps` as its own batch
    // (swallowing a batch's error, for statement-level rollback), then traces
    // `probe`. The steps' own seeks keep the cache current, so the probe's
    // trace shows what the last step's rollback left it.
    private static (List<string> Trace, List<object?> Rows) WarmStepsProbe(string setup, string warm, string[] steps, string probe)
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, setup);
        _ = ReadVal(c, warm);
        foreach (var step in steps)
        {
            try
            {
                Exec(c, step);
            }
            catch (SimulatedSqlException)
            {
            }
        }
        IndexSeekDiagnostics.Sink = [];
        try
        {
            return (IndexSeekDiagnostics.Sink, ReadRows(c, probe));
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    // A heap with a nonclustered index on k: an UPDATE growing pad forwards
    // the row, and growing it again retargets the forward.
    private const string ForwardingHeap = """
        create table h (id int not null, k int not null, pad varchar(8000) not null);
        create index ix_k on h (k);
        insert h values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
        """;

    [TestMethod]
    public void RolledBackInsert_ReplaysReversal_Excludes()
    {
        var (trace, rows) = WarmStepsProbe(
            TableT, "select val from t where id = 1", ["begin tran; insert t values (4, 40); rollback"], "select val from t where id = 4");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void RolledBackDelete_ReplaysReversal_RowBack()
    {
        var (trace, rows) = WarmStepsProbe(
            TableT, "select val from t where id = 1", ["begin tran; delete t where id = 2; rollback"], "select val from t where id = 2");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        AreEqual("50", string.Join(",", rows));
    }

    [TestMethod]
    public void RolledBackKeyUpdate_ReplaysReversal_RowUnderOldKeyOnly()
    {
        var (trace, rows) = WarmStepsProbe(
            TableT, "select val from t where id = 1",
            ["begin tran; update t set id = 99 where id = 2; rollback"],
            "select val from t where id in (2, 99)");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        AreEqual("50", string.Join(",", rows));
    }

    /// <summary>
    /// A key deleted and inserted again in one transaction lands at a new
    /// address; the rollback removes the new row and restores the old, so the
    /// key's bucket ends with exactly the original row.
    /// </summary>
    [TestMethod]
    public void RolledBackReinsertedKey_ReplaysReversal_OriginalRowOnly()
    {
        var (trace, rows) = WarmStepsProbe(
            TableT, "select val from t where id = 1",
            ["begin tran; delete t where id = 2; insert t values (2, 77); rollback"],
            "select val from t where id = 2");
        DoesNotContain("CacheBuild", trace);
        AreEqual("50", string.Join(",", rows));
    }

    [TestMethod]
    public void RolledBackSavepoint_ReplaysReversal_KeepsEarlierWrite()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, TableT);
        _ = ReadVal(c, "select val from t where id = 1");
        Exec(c, "begin tran; insert t values (4, 40); save tran s; delete t where id = 1; insert t values (5, 50); rollback tran s");
        IndexSeekDiagnostics.Sink = [];
        try
        {
            AreEqual("5,40", string.Join(",", ReadRows(c, "select val from t where id in (1, 4, 5) order by val")));
            DoesNotContain("CacheBuild", IndexSeekDiagnostics.Sink);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
        Exec(c, "rollback");
        AreEqual("5", string.Join(",", ReadRows(c, "select val from t where id in (1, 4, 5)")));
    }

    /// <summary>
    /// A multi-row INSERT failing on a duplicate key part way undoes the rows it
    /// already wrote (statement-level rollback), and the cache follows.
    /// </summary>
    [TestMethod]
    public void FailedStatement_ReplaysReversal_RowsItWroteGone()
    {
        var (trace, rows) = WarmStepsProbe(
            TableT, "select val from t where id = 1",
            ["insert t select value, value * 10 from generate_series(4, 8) union all select 1, 0"],
            "select count(*) from t where id in (4, 5, 6, 7, 8)");
        DoesNotContain("CacheBuild", trace);
        AreEqual("0", string.Join(",", rows));
    }

    [TestMethod]
    public void RolledBackForwardingUpdates_ReplayReversal_KeysAsBefore()
    {
        var (trace, rows) = WarmStepsProbe(
            ForwardingHeap, "select id from h where k = 10",
            [
                "begin tran; update h set k = 11, pad = replicate('x', 3000) where k = 10; update h set k = 12, pad = replicate('y', 6000) where k = 11; rollback",
                "begin tran; update h set pad = replicate('z', 3000) where k = 20; commit",
                "begin tran; update h set k = 21, pad = replicate('w', 5000) where k = 20; delete h where k = 21; rollback",
            ],
            "select id from h where k in (10, 11, 12, 20, 21) order by id");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        AreEqual("1,2", string.Join(",", rows));
    }

    [TestMethod]
    public void RolledBackDeleteOfForwardedRow_ReplaysReversal_RowBack()
    {
        var (trace, rows) = WarmStepsProbe(
            ForwardingHeap, "select id from h where k = 10",
            ["update h set pad = replicate('x', 3000) where k = 30", "begin tran; delete h where k = 30; rollback"],
            "select len(pad) from h where k = 30");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        AreEqual("3000", string.Join(",", rows));
    }

    /// <summary>
    /// The unique-key guard and the foreign-key check read the same cache: a
    /// rolled-back delete's key is a duplicate again, and a rolled-back
    /// parent is a parent again.
    /// </summary>
    [TestMethod]
    public void RolledBackDelete_KeyAndForeignKeyChecksSeeTheRowBack()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table p (id int not null primary key);
            create table ch (id int not null primary key, pid int not null references p (id));
            insert p values (1), (2)
            """);
        Exec(c, "insert ch values (1, 1)");
        Exec(c, "begin tran; delete p where id = 2; rollback");
        var duplicate = Throws<SimulatedSqlException>(() => Exec(c, "insert p values (2)"));
        AreEqual(2627, duplicate.Number);
        Exec(c, "insert ch values (2, 2)");
        Exec(c, "begin tran; insert p values (3); rollback");
        var orphan = Throws<SimulatedSqlException>(() => Exec(c, "insert ch values (3, 3)"));
        AreEqual(547, orphan.Number);
    }

    /// <summary>
    /// Random writes, savepoints, rollbacks and failing statements over a
    /// forwarding heap: after every step each seek answers what a scan of the
    /// same rows answers.
    /// </summary>
    [TestMethod]
    public void RandomRollbacks_SeekAgreesWithScan()
    {
        var random = new Random(20261007);
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table h (id int not null, k int not null, pad varchar(8000) not null);
            create index ix_k on h (k);
            create unique index ux_id on h (id);
            insert h select value, value % 7, 'p' from generate_series(1, 40)
            """);
        var nextId = 41;
        var depth = 0;
        for (var step = 0; step < 400; step++)
        {
            var k = random.Next(9);
            var sql = random.Next(12) switch
            {
                0 => $"insert h values ({nextId++}, {k}, 'n')",
                1 => $"delete h where k = {k} and id % 3 = {random.Next(3)}",
                2 => $"update h set k = {random.Next(9)} where k = {k} and id % 2 = 0",
                3 => $"update h set pad = replicate('g', {random.Next(1, 6000)}) where k = {k}",
                4 => $"insert h values ({nextId}, {k}, 'a'), ({random.Next(1, nextId)}, {k}, 'dup')",
                5 => $"delete h where k = {k}; insert h values ({nextId++}, {k}, 'r')",
                6 => depth == 0 ? "begin tran" : "save tran s",
                7 => depth == 0 ? "begin tran" : "rollback tran s",
                8 => depth == 0 ? "begin tran" : "rollback",
                9 => depth == 0 ? "begin tran" : "commit",
                _ => $"update h set k = k + 1 where k = {k}",
            };
            depth = sql switch
            {
                "begin tran" => 1,
                "rollback" or "commit" => 0,
                _ => depth,
            };
            if (sql == "rollback tran s")
                sql = "if @@trancount > 0 save tran s; rollback tran s";
            try
            {
                Exec(c, sql);
            }
            catch (SimulatedSqlException)
            {
            }
            for (var probe = 0; probe < 10; probe++)
            {
                AreEqual(
                    string.Join(",", ReadRows(c, $"select id from h where k + 0 = {probe} order by id")),
                    string.Join(",", ReadRows(c, $"select id from h where k = {probe} order by id")),
                    $"k = {probe} after step {step}: {sql}");
            }
        }
    }

    [TestMethod]
    public void TruncateAfterWarmup_InvalidatesJournal_Rebuilds()
    {
        var (trace, rows) = WarmMutateProbe(
            TableT, "select val from t where id = 1", "truncate table t", "select val from t where id = 2");
        Contains("CacheBuild", trace);
        DoesNotContain("CacheReplay", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void BulkInsertBeyondJournalCap_FallsBackToRebuild()
    {
        // The journal is bounded; a single insert that overruns the cap drops the
        // oldest events and advances the dropped-through generation past the warm
        // cache's, forcing a rebuild — which still returns the correct row.
        //
        // A non-unique index rather than TableT's PRIMARY KEY: key enforcement
        // seeks per inserted row, which replays the journal as the bulk runs and
        // leaves the cache current, so a keyed table never reaches the cap here.
        // The index still accelerates the probe, which is what this asserts on.
        var (trace, rows) = WarmMutateProbe(
            """
            create table t (id int not null, val int not null);
            create index ix_id on t (id);
            insert t values (1, 5), (2, 50), (3, 500)
            """,
            "select val from t where id = 1",
            "insert t (id, val) select value, value * 10 from generate_series(1000, 1800)",
            "select val from t where id = 1500");
        Contains("CacheBuild", trace);
        Contains("Seek(t)", trace);
        HasCount(1, rows);
        AreEqual(15000, rows[0]);
    }

    [TestMethod]
    public void KeyedBulkInsertPastJournalCap_ReplaysOnlyLaterEvents()
    {
        // Key enforcement replays the journal once per inserted row while the
        // journal trims itself past its cap, so every later replay starts part
        // way into a journal whose oldest events are gone and must apply exactly
        // the events past its own generation.
        var (trace, rows) = WarmMutateProbe(
            TableT,
            "select val from t where id = 1",
            "insert t (id, val) select value, value * 10 from generate_series(10, 1200)",
            "select val from t where id in (10, 700, 1200) order by val");
        DoesNotContain("CacheBuild", trace);
        AreEqual("100,7000,12000", string.Join(",", rows));
    }

    [TestMethod]
    public void InterleavedInsertSeekLoop_NeverStale()
    {
        // Each insert/seek cycle must see the row just inserted — the regression
        // an incrementally-maintained cache risks is a stale read after a write.
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create table t (id int not null primary key, val int not null)");
        for (var i = 1; i <= 50; i++)
        {
            Exec(c, $"insert t values ({i}, {i * 100})");
            AreEqual(i * 100, ReadVal(c, $"select val from t where id = {i}"));
        }
    }

    // ---- range seeks on a leading key column (>, >=, <, <=, BETWEEN). The bound
    // conjunct stays residual, so the seek only narrows; results match a scan. ----

    [TestMethod]
    public void GreaterThan_OnPrimaryKey_RangeSeeks()
    {
        var (trace, rows) = Run(TableT, "select id from t where id > 1");
        Contains("RangeSeek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        HasCount(2, rows);
        Contains(2, rows);
        Contains(3, rows);
    }

    /// <summary>
    /// A range whose comparison reads a <c>datetime</c> at its exact value —
    /// a <c>datetime</c> column bounded by a <c>datetime2</c>, or the reverse —
    /// seeks on the column's own values rather than scanning.
    /// </summary>
    [TestMethod]
    [DataRow("datetime", "datetime2(7)", "2024-01-01 00:00:00.0033333", ">", "2,3,4")]
    [DataRow("datetime", "datetime2(7)", "2024-01-01 00:00:00.0033334", "<=", "1,2")]
    [DataRow("datetime2(7)", "datetime", "2024-01-01 00:00:00.003", ">=", "2,3,4")]
    [DataRow("datetime2(7)", "datetime", "2024-01-01 00:00:00.003", "<", "1")]
    public void ExactDateTimeBound_RangeSeeks(string columnType, string boundType, string bound, string op, string expected)
    {
        var (trace, rows) = Run(
            $"create table t (id int primary key, d {columnType} index ix_d); insert t select id, cast(d as datetime2(7)) from (values (1, '2024-01-01 00:00:00.000'), (2, '2024-01-01 00:00:00.0033334'), (3, '2024-01-01 00:00:00.007'), (4, '2024-01-01 00:00:00.010')) v (id, d)",
            $"declare @x {boundType} = '{bound}'; select id from t where d {op} @x");
        Contains("RangeSeek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        AreEqual(expected, string.Join(",", rows));
    }

    /// <summary>
    /// A bound reading no row — the statement's clock, a DATEADD over it —
    /// anchors a seek as a variable does, as real's runtime constants do.
    /// </summary>
    [TestMethod]
    [DataRow("d > getdate()", "2")]
    [DataRow("d > dateadd(day, -3, sysdatetime())", "1,2")]
    [DataRow("d between dateadd(day, -3, getdate()) and getdate()", "1")]
    public void ClockBound_RangeSeeks(string predicate, string expected)
    {
        var (trace, rows) = Run(
            "create table t (id int primary key, d datetime2 index ix_d); insert t values (1, dateadd(day, -2, sysdatetime())), (2, dateadd(day, 2, sysdatetime())), (3, dateadd(day, -9, sysdatetime()))",
            $"select id from t where {predicate}");
        Contains("RangeSeek(t)", trace);
        AreEqual(expected, string.Join(",", rows));
    }

    [TestMethod]
    public void GreaterOrEqual_OnPrimaryKey_RangeSeeks()
    {
        var (trace, rows) = Run(TableT, "select id from t where id >= 2");
        Contains("RangeSeek(t)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void LessThan_OnPrimaryKey_RangeSeeks()
    {
        var (trace, rows) = Run(TableT, "select id from t where id < 3");
        Contains("RangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(1, rows);
        Contains(2, rows);
    }

    [TestMethod]
    public void LessOrEqual_OnPrimaryKey_RangeSeeks()
    {
        var (trace, rows) = Run(TableT, "select id from t where id <= 2");
        Contains("RangeSeek(t)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void Between_OnPrimaryKey_RangeSeeksInclusiveBothEnds()
    {
        var (trace, rows) = Run(TableT, "select id from t where id between 2 and 3");
        Contains("RangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(2, rows);
        Contains(3, rows);
    }

    [TestMethod]
    public void TwoSidedRange_OnPrimaryKey_RangeSeeks()
    {
        var (trace, rows) = Run(TableT, "select id from t where id > 1 and id < 3");
        Contains("RangeSeek(t)", trace);
        HasCount(1, rows);
        AreEqual(2, rows[0]);
    }

    [TestMethod]
    public void ReversedOperandOrder_RangeSeeks()
    {
        // `2 < id` is `id > 2` — the planner flips the operator when the column
        // is on the right.
        var (trace, rows) = Run(TableT, "select id from t where 2 < id");
        Contains("RangeSeek(t)", trace);
        HasCount(1, rows);
        AreEqual(3, rows[0]);
    }

    [TestMethod]
    public void RangeOnSecondaryIndexLeadingColumn_RangeSeeks()
    {
        var (trace, rows) = Run("""
            create table c (id int not null, pid int not null);
            create index ix_c_pid on c (pid);
            insert c values (1, 10), (2, 20), (3, 30), (4, 5)
            """, "select id from c where pid >= 20");
        Contains("RangeSeek(c)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void RangeOnNonIndexedColumn_Declines()
    {
        var (trace, rows) = Run(TableT, "select id from t where val > 100");
        Contains("Scan(t)", trace);
        DoesNotContain("RangeSeek(t)", trace);
        HasCount(1, rows);
        AreEqual(3, rows[0]);
    }

    [TestMethod]
    public void EqualityPrefixThenRange_ExtendsSeekPastPrefix()
    {
        // key (a, b): a = 1 AND b > 10 — the equality seek on a (width 1)
        // extends its seek predicate with the range on b, touching only the
        // in-range slice of a's group instead of leaving the range residual.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, v int not null, primary key (a, b));
            insert t values (1, 10, 100), (1, 20, 200), (1, 30, 300), (2, 10, 400)
            """, "select v from t where a = 1 and b > 10");
        Contains("SeekWidth(t,1)", trace);
        Contains("PrefixRangeSeek(t)", trace);
        DoesNotContain("Scan(t)", trace);
        HasCount(2, rows);
        Contains(200, rows);
        Contains(300, rows);
    }

    [TestMethod]
    public void NullBound_RangeSeeksToEmpty()
    {
        // `id > @null` is UNKNOWN for every row, so the range matches nothing — a
        // valid (empty) seek rather than a scan.
        var (trace, rows) = Run(TableT, "declare @v int = null; select id from t where id > @v");
        Contains("RangeSeek(t)", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void OutOfDomainUpperBound_PromotesUp_ReturnsAll()
    {
        // bigint bound wider than the int column: promotion is upward, so the
        // comparison is exact and every row qualifies.
        var (trace, rows) = Run(TableT, "select id from t where id < 9999999999");
        Contains("RangeSeek(t)", trace);
        HasCount(3, rows);
    }

    [TestMethod]
    public void EmptyRange_LowerAboveUpper_RangeSeeksToEmpty()
    {
        var (trace, rows) = Run(TableT, "select id from t where id > 5 and id < 2");
        Contains("RangeSeek(t)", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void StringRange_CaseInsensitiveCollation_RangeSeeks()
    {
        var (trace, rows) = Run("""
            create table t (code varchar(10) not null primary key);
            insert t values ('apple'), ('mango'), ('pear')
            """, "select code from t where code >= 'm'");
        Contains("RangeSeek(t)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void DateRange_HalfOpenInterval_RangeSeeks()
    {
        // The canonical clustered-key range: created >= @from AND created < @to.
        var (trace, rows) = Run("""
            create table e (created date not null primary key, label varchar(10) not null);
            insert e values ('2026-01-01', 'a'), ('2026-02-01', 'b'), ('2026-03-01', 'c')
            """, "select label from e where created >= '2026-01-15' and created < '2026-03-01'");
        Contains("RangeSeek(e)", trace);
        HasCount(1, rows);
        AreEqual("b", rows[0]);
    }

    [TestMethod]
    public void RangeAfterWarmup_ReplaysDelta()
    {
        // The key order must be maintained incrementally: a row
        // inserted after the range warm-up must appear in a later range scan via
        // the journal replay, not a rebuild.
        var (trace, rows) = WarmMutateProbe(
            TableT, "select id from t where id > 0", "insert t values (4, 40)", "select id from t where id >= 3");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        Contains("RangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(3, rows);
        Contains(4, rows);
    }

    // ---- a LIKE seeks the range its literal prefix confines its matches to
    // (LikeSeek): the LIKE stays residual, so the seek only narrows. ----

    private const string People = """
        create table p (id int not null primary key, last nvarchar(50) not null, first nvarchar(50) not null);
        create index ix_last on p (last, first);
        insert p values (1, N'Smith', N'Ann'), (2, N'Smythe', N'Bo'), (3, N'Slater', N'Cy'), (4, N'Snow', N'Di'),
            (5, N'Jones', N'Ed'), (6, N'smith', N'Al'), (7, N'Sm', N'Zed'), (8, N'Sz', N'Flo')
        """;

    [TestMethod]
    public void LikeOnALeadingKeyColumn_SeeksItsPrefix()
    {
        var (trace, rows) = Run(People, "select id from p where last like N'Sm%'");
        Contains("LikeSeek(p)", trace);
        DoesNotContain("Scan(p)", trace);
        CollectionAssert.AreEquivalent(new object[] { 1, 2, 6, 7 }, rows);
    }

    [TestMethod]
    public void TheEfStartsWithShape_SeeksItsPrefix()
    {
        var (trace, rows) = Run(People, """
            declare @p nvarchar(50) = N'Sm%', @n int = 2;
            select top (@n) id from p where last like @p escape N'\' order by first
            """);
        Contains("LikeSeek(p)", trace);
        CollectionAssert.AreEqual(new object[] { 6, 1 }, rows);
    }

    [TestMethod]
    [DataRow("%m%")]
    [DataRow("_m%")]
    [DataRow("[S]m%")]
    [DataRow("- %")]
    public void APatternWithNoLetterOrDigitAheadOfItsWildcards_Scans(string pattern)
    {
        var (trace, _) = Run(People, $"select id from p where last like N'{pattern}'");
        Contains("Scan(p)", trace);
        DoesNotContain("LikeSeek(p)", trace);
    }

    [TestMethod]
    [DataRow("-m%")]
    [DataRow("Smith, A%")]
    [DataRow("O''B%")]
    public void APrefixThroughSpacesAndPunctuation_Seeks(string pattern)
    {
        var (trace, _) = Run(People, $"select id from p where last like N'{pattern}'");
        Contains("LikeSeek(p)", trace);
        DoesNotContain("Scan(p)", trace);
    }

    // An ideographic space lies past the Latin1-General table and weighs as
    // the space it's a wide form of, which LIKE matches it to, so its key
    // lies in the range read through the pattern's space, beside the
    // space's own spelling; a no-break space weighs apart from a space and
    // matches nothing.
    [TestMethod]
    public void AKeyPastTheTable_LiesInThePunctuatedPrefixsRange()
    {
        const string Setup = """
            create table c (id int not null primary key, name nvarchar(30) collate Latin1_General_CI_AS not null);
            create index ix on c (name);
            insert c values (1, N'Customer 1'), (2, N'Customer 12'), (3, N'Customer 123'), (4, N'Customer 2'),
                (5, N'Customer' + nchar(160) + N'12'), (6, N'Customer' + nchar(12288) + N'12')
            """;
        var (trace, rows) = Run(Setup, "select id from c where name like N'Customer 12%'");
        Contains("LikeSeek(c)", trace);
        DoesNotContain("Scan(c)", trace);
        CollectionAssert.AreEquivalent(new object[] { 2, 3, 6 }, rows);
        (_, rows) = Run(Setup, "select top (5) id from c where name like N'Customer 12%' order by name, id");
        CollectionAssert.AreEqual(new object[] { 2, 6, 3 }, rows);
    }

    [TestMethod]
    public void NotLike_Scans()
    {
        var (trace, rows) = Run(People, "select id from p where last not like N'S%'");
        Contains("Scan(p)", trace);
        CollectionAssert.AreEqual(new object[] { 5 }, rows);
    }

    [TestMethod]
    public void UnderACultureOrderThatMayContract_TheLikeScans()
    {
        var (trace, rows) = Run("""
            create table d (id int not null primary key, name nvarchar(20) collate Danish_Norwegian_CI_AS not null);
            create index ix on d (name);
            insert d values (1, N'Aalborg'), (2, N'Abe')
            """, "select id from d where name like N'Aa%'");
        Contains("Scan(d)", trace);
        CollectionAssert.AreEqual(new object[] { 1 }, rows);
    }

    [TestMethod]
    public void AnOrderedReadByTheLikeColumn_WalksOnlyThePrefixRange()
    {
        var (trace, rows) = Run(People, "select top (3) id from p where last like N'Sm%' order by last, first");
        Contains("OrderedScan(p)", trace);
        CollectionAssert.AreEqual(new object[] { 7, 6, 1 }, rows);
    }

    // ---- equality-prefix + range continuation (PrefixRangeSeek): a stable
    // range bound on the key column immediately after the matched equality
    // prefix extends the seek predicate one column further — a real index
    // seek's shape (equality prefix, then at most one range column, everything
    // deeper residual). The bound conjuncts stay in the residual WHERE, so the
    // extension only narrows; results match a scan. ----

    private const string PrefixRangeT = """
        create table t (a int not null, b int not null, v int not null, primary key (a, b));
        insert t values (1, 10, 100), (1, 20, 200), (1, 30, 300), (1, 40, 400), (2, 10, 500), (2, 20, 600)
        """;

    [TestMethod]
    public void PrefixRange_Between_InclusiveBothEnds()
    {
        var (trace, rows) = Run(PrefixRangeT, "select v from t where a = 1 and b between 20 and 30");
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(200, rows);
        Contains(300, rows);
    }

    [TestMethod]
    public void PrefixRange_ExclusiveUpperBound()
    {
        var (trace, rows) = Run(PrefixRangeT, "select v from t where a = 1 and b < 30");
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(100, rows);
        Contains(200, rows);
    }

    [TestMethod]
    public void PrefixRange_TwoSidedExclusive()
    {
        var (trace, rows) = Run(PrefixRangeT, "select v from t where a = 1 and b > 10 and b < 40");
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(200, rows);
        Contains(300, rows);
    }

    [TestMethod]
    public void PrefixRange_NeverCrossesIntoSiblingGroup()
    {
        // The (a = 2) group also has b = 10..20 — the composite bound keys the
        // range under the pinned a, so no sibling-group row can leak in.
        var (trace, rows) = Run(PrefixRangeT, "select v from t where a = 2 and b >= 10");
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(500, rows);
        Contains(600, rows);
    }

    [TestMethod]
    public void PrefixRange_TwoEqualitiesThenRange_ExtendsAfterWidthTwo()
    {
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, c int not null, v int not null, primary key (a, b, c));
            insert t values (1, 1, 5, 100), (1, 1, 15, 200), (1, 1, 25, 300), (1, 2, 15, 400)
            """, "select v from t where a = 1 and b = 1 and c >= 15");
        Contains("SeekWidth(t,2)", trace);
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(200, rows);
        Contains(300, rows);
    }

    [TestMethod]
    public void RangeBeyondContinuationColumn_StaysResidual()
    {
        // key (a, b, c): the range sits on c but b has no equality, so the seek
        // predicate ends at a (width 1) and the c bound stays a residual filter
        // — matching a real seek predicate, which can't skip a key column.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, c int not null, v int not null, primary key (a, b, c));
            insert t values (1, 1, 5, 100), (1, 2, 15, 200), (1, 3, 25, 300), (2, 1, 15, 400)
            """, "select v from t where a = 1 and c >= 15");
        Contains("SeekWidth(t,1)", trace);
        DoesNotContain("PrefixRangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(200, rows);
        Contains(300, rows);
    }

    [TestMethod]
    public void PrefixRange_InListPrefix_SeeksPerProbe()
    {
        // The range continuation composes with an IN-list prefix: each probe
        // value fires its own composite-bounded slice.
        var (trace, rows) = Run(PrefixRangeT, "select v from t where a in (1, 2) and b >= 20");
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(4, rows);
        Contains(200, rows);
        Contains(300, rows);
        Contains(400, rows);
        Contains(600, rows);
    }

    [TestMethod]
    public void PrefixRange_NullBound_SeeksToEmpty()
    {
        // b > @null is UNKNOWN for every row — a valid empty seek, narrower
        // than probing a's whole group.
        var (trace, rows) = Run(PrefixRangeT, "declare @v int = null; select v from t where a = 1 and b > @v");
        Contains("PrefixRangeSeek(t)", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void PrefixRange_ResidualPredicateStillApplies()
    {
        // The non-seekable conjunct (v > 250) filters the seeked slice.
        var (trace, rows) = Run(PrefixRangeT, "select v from t where a = 1 and b >= 20 and v > 250");
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(300, rows);
        Contains(400, rows);
    }

    [TestMethod]
    public void PrefixRange_SecondaryIndex_Seeks()
    {
        var (trace, rows) = Run("""
            create table c (id int not null, pid int not null, seq int not null);
            create index ix_c on c (pid, seq);
            insert c values (1, 10, 1), (2, 10, 2), (3, 10, 3), (4, 20, 1)
            """, "select id from c where pid = 10 and seq >= 2");
        Contains("PrefixRangeSeek(c)", trace);
        HasCount(2, rows);
        Contains(2, rows);
        Contains(3, rows);
    }

    [TestMethod]
    public void PrefixRange_RangeContinuationBreaksTie_PicksExtendingIndex()
    {
        // Two indexes match the same-width equality prefix on a; only (a, b)
        // can extend with the range on b, so it wins the tie.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, c int not null, v int not null);
            create index ix_ac on t (a, c);
            create index ix_ab on t (a, b);
            insert t values (1, 10, 7, 100), (1, 20, 8, 200), (1, 30, 9, 300), (2, 10, 7, 400)
            """, "select v from t where a = 1 and b > 10");
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(2, rows);
        Contains(200, rows);
        Contains(300, rows);
    }

    [TestMethod]
    public void PrefixRange_CorrelatedBound_SeeksPerOuterRow()
    {
        // The range bound is a correlated outer reference — evaluated per outer
        // row against the shared per-Heap cache, like correlated equality probes.
        var (trace, rows) = Run("""
            create table p (id int not null primary key, threshold int not null);
            create table c (id int not null, pid int not null, num int not null);
            create index ix_c on c (pid, num);
            insert p values (1, 15), (2, 5);
            insert c values (10, 1, 10), (11, 1, 20), (12, 2, 10), (13, 3, 99)
            """, "select id from p where exists (select 1 from c where c.pid = p.id and c.num > p.threshold)");
        Contains("PrefixRangeSeek(c)", trace);
        HasCount(2, rows);
    }

    [TestMethod]
    public void PrefixRange_DateSlicePerCustomer_Seeks()
    {
        // The canonical OLTP shape: customer pin + date window on (cust, dt).
        var (trace, rows) = Run("""
            create table o (cust int not null, dt date not null, amt int not null, primary key (cust, dt));
            insert o values (1, '2026-01-05', 10), (1, '2026-02-05', 20), (1, '2026-03-05', 30), (2, '2026-02-05', 40)
            """, "select amt from o where cust = 1 and dt >= '2026-02-01' and dt < '2026-03-01'");
        Contains("PrefixRangeSeek(o)", trace);
        HasCount(1, rows);
        AreEqual(20, rows[0]);
    }

    [TestMethod]
    public void PrefixRange_AggregateProjection_Seeks()
    {
        var (trace, rows) = Run(PrefixRangeT, "select sum(v) from t where a = 1 and b >= 20");
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(1, rows);
        AreEqual(900, rows[0]);
    }

    [TestMethod]
    public void PrefixRange_WidenedEntryServesNarrowerSeek_NoRebuildThrash()
    {
        // Alternating `a = 1 AND b > 10` (composite (a, b) entry) and `a = 1`
        // (arity-1 probe) must share one widened cache entry: the narrow probe
        // reads the keys it begins instead of forcing a rebuild
        // back to the (a) prefix per query.
        var (trace, rows) = WarmMutateProbe(
            PrefixRangeT, "select v from t where a = 1 and b > 10", "insert t values (3, 1, 700)", "select v from t where a = 1");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        Contains("Seek(t)", trace);
        HasCount(4, rows);
    }

    [TestMethod]
    public void PrefixRange_StaysWithinItsGroup()
    {
        // The composite bounds keep the seek inside the pinned group.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, v int not null, primary key (a, b));
            insert t select 1, value, value * 10 from generate_series(1, 400);
            insert t values (2, 105, 9999)
            """, "select v from t where a = 1 and b between 100 and 110");
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(11, rows);
        Contains(1000, rows);
        Contains(1100, rows);
        DoesNotContain(9999, rows);
    }

    [TestMethod]
    public void PrefixRange_NarrowProbe_FindsRowsTheReplayAdds()
    {
        // Builds the widened (a, b) entry, probes it by a alone, then inserts
        // into the probed group: the journal replay's add side is the one
        // maintenance direction the residual WHERE can't repair (a missing
        // candidate is a lost row, not a filtered false-positive).
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, PrefixRangeT);
        _ = ReadVal(c, "select v from t where a = 1 and b > 10"); // widens the entry to (a, b)
        _ = ReadVal(c, "select v from t where a = 1");
        Exec(c, "insert t values (1, 50, 700)");
        IndexSeekDiagnostics.Sink = [];
        try
        {
            var rows = ReadRows(c, "select v from t where a = 1");
            Contains("CacheReplay", IndexSeekDiagnostics.Sink);
            DoesNotContain("CacheBuild", IndexSeekDiagnostics.Sink);
            HasCount(5, rows);
            Contains(700, rows);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    [TestMethod]
    public void PrefixRange_NarrowProbe_FollowsAKeyThatMoves()
    {
        // The remove direction: a key-moving UPDATE against the widened entry
        // must take the row from the one probe's rows to the other's via the replay.
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, PrefixRangeT);
        _ = ReadVal(c, "select v from t where a = 1 and b > 10");
        _ = ReadVal(c, "select v from t where a = 1");
        Exec(c, "update t set a = 3 where a = 1 and b = 40");
        HasCount(3, ReadRows(c, "select v from t where a = 1"));
        var moved = ReadRows(c, "select v from t where a = 3");
        HasCount(1, moved);
        AreEqual(400, moved[0]);
    }

    [TestMethod]
    public void PrefixRange_AfterWarmup_ReplaysDelta()
    {
        // A row inserted after warm-up lands in the slice.
        var (trace, rows) = WarmMutateProbe(
            PrefixRangeT, "select v from t where a = 1 and b > 10", "insert t values (1, 25, 250)", "select v from t where a = 1 and b > 10");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        Contains("PrefixRangeSeek(t)", trace);
        HasCount(4, rows);
        Contains(250, rows);
    }

    [TestMethod]
    public void PrefixRange_RcsiRead_MaterializesThroughVersionStore()
    {
        // The extended seek rides the same snapshot materializer as the pure
        // equality seek: an open writer's uncommitted update is invisible, the
        // pre-write committed values come back through the version store.
        var sim = new Simulation();
        using var reader = sim.CreateDbConnection();
        reader.Open();
        using (var setup = reader.CreateCommand())
        {
            setup.CommandText = $"alter database simulated set read_committed_snapshot on; {PrefixRangeT}";
            _ = setup.ExecuteNonQuery();
        }

        using var writer = sim.CreateDbConnection();
        writer.Open();
        using var writeCmd = writer.CreateCommand();
        writeCmd.CommandText = "begin tran; update t set v = 999 where a = 1 and b = 20";
        _ = writeCmd.ExecuteNonQuery();

        IndexSeekDiagnostics.Sink = [];
        try
        {
            var rows = ReadRows(reader, "select v from t where a = 1 and b >= 20");
            Contains("PrefixRangeSeek(t)", IndexSeekDiagnostics.Sink);
            DoesNotContain("Scan(t)", IndexSeekDiagnostics.Sink);
            HasCount(3, rows);
            Contains(200, rows);
            DoesNotContain(999, rows);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    // ---- under READ_COMMITTED_SNAPSHOT the ordered walk applies while the
    // table carries no version chain, resolving each row through the version
    // store; a chain sends the read back to the sort. ----

    [TestMethod]
    public void UnderRcsi_AnOrderedReadOfAChainlessTable_WalksTheIndex()
    {
        var simulation = new Simulation();
        using var reader = simulation.CreateDbConnection();
        reader.Open();
        Exec(reader, "create database d; alter database d set read_committed_snapshot on");
        reader.ChangeDatabase("d");
        Exec(reader, "create table t (id int primary key, name nvarchar(20) not null); create index ix on t (name); insert t values (1, N'b'), (2, N'a')");
        IndexSeekDiagnostics.Sink = [];
        try
        {
            AreEqual(2, ReadVal(reader, "select top (1) id from t order by name"));
            Contains("OrderedScan(t)", IndexSeekDiagnostics.Sink);

            using var writer = simulation.CreateDbConnection();
            writer.Open();
            writer.ChangeDatabase("d");
            Exec(writer, "begin tran; update t set name = N'c' where id = 2");
            IndexSeekDiagnostics.Sink = [];
            AreEqual(2, ReadVal(reader, "select top (1) id from t order by name"));
            DoesNotContain("OrderedScan(t)", IndexSeekDiagnostics.Sink);
            Exec(writer, "rollback");
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    // ---- ORDER BY elimination: a single NOT-NULL leading-key-column sort
    // streams in key order instead of buffering + sorting. Observable if wrong,
    // so these assert the exact output sequence, not just the trace. The setup
    // inserts in scrambled order so heap order != key order — a wrong elimination
    // would surface as heap-order output. ----

    private const string ScrambledT = """
        create table t (id int not null primary key, val int not null);
        insert t values (3, 30), (1, 10), (2, 20), (5, 50), (4, 40)
        """;

    private static string Seq(List<object?> rows) => string.Join(",", rows);

    [TestMethod]
    public void OrderByPrimaryKey_Eliminates_AscendingOrder()
    {
        var (trace, rows) = Run(ScrambledT, "select id from t order by id");
        Contains("OrderedScan(t)", trace);
        AreEqual("1,2,3,4,5", Seq(rows));
    }

    [TestMethod]
    public void OrderByPrimaryKeyDescending_Eliminates_DescendingOrder()
    {
        var (trace, rows) = Run(ScrambledT, "select id from t order by id desc");
        Contains("OrderedScan(t)", trace);
        AreEqual("5,4,3,2,1", Seq(rows));
    }

    [TestMethod]
    public void OrderByWithOffsetFetch_Eliminates_StreamsCorrectPage()
    {
        var (trace, rows) = Run(ScrambledT, "select id from t order by id offset 2 rows fetch next 2 rows only");
        Contains("OrderedScan(t)", trace);
        AreEqual("3,4", Seq(rows));
    }

    [TestMethod]
    public void OrderByWithTop_Eliminates_StreamsTopN()
    {
        var (trace, rows) = Run(ScrambledT, "select top 2 id from t order by id");
        Contains("OrderedScan(t)", trace);
        AreEqual("1,2", Seq(rows));
    }

    [TestMethod]
    public void OrderByDescWithTop_Eliminates_StreamsTopN()
    {
        var (trace, rows) = Run(ScrambledT, "select top 2 id from t order by id desc");
        Contains("OrderedScan(t)", trace);
        AreEqual("5,4", Seq(rows));
    }

    [TestMethod]
    public void RangeAndOrderBySameColumn_EliminatesAndNarrows()
    {
        var (trace, rows) = Run(ScrambledT, "select id from t where id >= 2 and id < 5 order by id");
        Contains("OrderedScan(t)", trace);
        AreEqual("2,3,4", Seq(rows));
    }

    [TestMethod]
    public void ResidualFilterOnOtherColumn_StillEliminatesOrder()
    {
        // val is not indexed, so it doesn't compete with the order column — the
        // ordered scan streams by id and filters val as a residual.
        var (trace, rows) = Run(ScrambledT, "select id from t where val >= 20 order by id");
        Contains("OrderedScan(t)", trace);
        AreEqual("2,3,4,5", Seq(rows));
    }

    [TestMethod]
    public void OrderByOnSecondaryIndexColumn_Eliminates()
    {
        var (trace, rows) = Run("""
            create table t (id int not null, pid int not null);
            create index ix on t (pid);
            insert t values (1, 30), (2, 10), (3, 20)
            """, "select pid from t order by pid");
        Contains("OrderedScan(t)", trace);
        AreEqual("10,20,30", Seq(rows));
    }

    [TestMethod]
    public void EqualityPrefixThenOrderBySuffix_Eliminates()
    {
        // WHERE a = 1 ORDER BY b on PK (a, b): the seek positions on a = 1 and
        // the trailing key column emerges already ordered — no buffered sort, and
        // only the a = 1 group is touched (a = 2 rows are interleaved in heap
        // order to prove the scan doesn't drag them in).
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (2, 5), (1, 30), (1, 10), (2, 1), (1, 20)
            """, "select b from t where a = 1 order by b");
        Contains("OrderedScan(t)", trace);
        AreEqual("10,20,30", Seq(rows));
    }

    [TestMethod]
    public void EqualityPrefixThenOrderBySuffixDescending_Eliminates()
    {
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (2, 5), (1, 30), (1, 10), (1, 20)
            """, "select b from t where a = 1 order by b desc");
        Contains("OrderedScan(t)", trace);
        AreEqual("30,20,10", Seq(rows));
    }

    [TestMethod]
    public void EqualityPrefixWithRedundantOrderColumn_Eliminates()
    {
        // ORDER BY a, b with a pinned to a constant ≡ ORDER BY b: a is stripped as
        // a constant, leaving b as the effective order column.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (1, 30), (1, 10), (2, 99), (1, 20)
            """, "select b from t where a = 1 order by a, b");
        Contains("OrderedScan(t)", trace);
        AreEqual("10,20,30", Seq(rows));
    }

    [TestMethod]
    public void EqualityPrefixAndRangeOnOrderColumn_EliminatesAndNarrows()
    {
        // WHERE a = 1 AND b >= 20 AND b < 40 ORDER BY b: the pinned a = 1 prefix
        // plus a folded range on b stream the matching slice already ordered.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (1, 10), (1, 20), (1, 30), (1, 40), (2, 25)
            """, "select b from t where a = 1 and b >= 20 and b < 40 order by b");
        Contains("OrderedScan(t)", trace);
        AreEqual("20,30", Seq(rows));
    }

    [TestMethod]
    public void MultiColumnOrderByDescending_Eliminates_Reversed()
    {
        // ORDER BY a DESC, b DESC reverses the ascending composite view.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (2, 1), (1, 2), (1, 1), (2, 2)
            """, "select 10 * a + b from t order by a desc, b desc");
        Contains("OrderedScan(t)", trace);
        AreEqual("22,21,12,11", Seq(rows));
    }

    [TestMethod]
    public void EqualityPrefixNullProbe_ReturnsEmpty()
    {
        // a = NULL matches nothing; the ordered seek resolves to an empty stream.
        // (a is a nullable leading index column, not a PK column.)
        var (_, rows) = Run("""
            create table t (a int null, b int not null);
            create index ix on t (a, b);
            insert t values (1, 10), (1, 20)
            """, "select b from t where a = null order by b");
        IsEmpty(rows);
    }

    [TestMethod]
    public void EqualityPrefixOrderedScanCorrectAfterMutations()
    {
        // The composite ordered view feeding an equality-prefix scan must stay
        // current under the incremental journal: warm, mutate, then a later
        // WHERE a = 1 ORDER BY b reflects the changes in order.
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create table t (a int not null, b int not null, primary key (a, b))");
        Exec(c, "insert t values (1, 30), (1, 10), (2, 5), (1, 20)");
        _ = ReadRows(c, "select b from t where a = 1 order by b");
        Exec(c, "insert t values (1, 5), (2, 1)");
        Exec(c, "delete from t where a = 1 and b = 20");
        Exec(c, "update t set b = 15 where a = 1 and b = 30");
        var rows = ReadRows(c, "select b from t where a = 1 order by b");
        AreEqual("5,10,15", Seq(rows));
    }

    /// <summary>
    /// A correlated <c>TOP (1) … ORDER BY</c> the clustered key, pinned on a
    /// nonclustered index's column, reads the pinned group of that index —
    /// ordered by the clustered key the index continues with — once per outer
    /// row, and keeps reading it in order after writes land in the middle of a
    /// group, move a row between groups and empty one.
    /// </summary>
    [TestMethod]
    public void CorrelatedTopOrderedByClusteredKey_ReadsTheIndexGroupInOrderAcrossWrites()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table cust (id int not null primary key);
            create table ord (id int not null primary key, cust int not null, total int not null);
            create index ix_cust on ord (cust);
            insert cust values (1), (2), (3);
            insert ord values (10, 1, 100), (20, 2, 200), (30, 1, 300), (40, 3, 400), (50, 2, 500)
            """);
        const string First = "select concat(c.id, ':', x.total) from cust c cross apply (select top (1) o.total from ord o where o.cust = c.id order by o.id) x order by c.id";
        const string Last = "select concat(c.id, ':', x.total) from cust c cross apply (select top (1) o.total from ord o where o.cust = c.id order by o.id desc) x order by c.id";
        AreEqual("1:100,2:200,3:400", Seq(ReadRows(c, First)));
        AreEqual("1:300,2:500,3:400", Seq(ReadRows(c, Last)));

        Exec(c, "insert ord values (5, 2, 50), (35, 1, 350), (25, 3, 250)");
        Exec(c, "delete ord where id = 10");
        Exec(c, "update ord set cust = 1 where id = 50");
        Exec(c, "delete ord where cust = 3");
        AreEqual("1:300,2:50", Seq(ReadRows(c, First)));
        AreEqual("1:500,2:200", Seq(ReadRows(c, Last)));

        var (trace, rows) = Run("""
            create table ord (id int not null primary key, cust int not null, total int not null);
            create index ix_cust on ord (cust);
            insert ord values (30, 1, 300), (10, 1, 100), (20, 2, 200), (5, 1, 50)
            """, "select total from ord where cust = 1 order by id");
        Contains("OrderedScan(ord)", trace);
        AreEqual("50,100,300", Seq(rows));
    }

    /// <summary>
    /// On a heap, an index's group is listed by row address, so a correlated
    /// <c>TOP (1) … ORDER BY</c> a nonclustered primary key, pinned on the
    /// index's column, reads the group in the key's order from a cache of its
    /// own, across writes; the index's own seek keeps listing its rows by
    /// address.
    /// </summary>
    [TestMethod]
    public void HeapIndexGroupOrderedByAUniqueKey_ReadsInOrderAcrossWritesAndLeavesTheSeekOrder()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table cust (id int not null primary key);
            create table ord (id int not null primary key nonclustered, cust int not null, total int not null);
            create index ix_cust on ord (cust);
            insert cust values (1), (2), (3);
            insert ord values (30, 1, 300), (20, 2, 200), (10, 1, 100), (40, 3, 400), (50, 2, 500)
            """);
        const string First = "select concat(c.id, ':', x.total) from cust c cross apply (select top (1) o.total from ord o where o.cust = c.id order by o.id) x order by c.id";
        const string Last = "select concat(c.id, ':', x.total) from cust c cross apply (select top (1) o.total from ord o where o.cust = c.id order by o.id desc) x order by c.id";
        AreEqual("1:100,2:200,3:400", Seq(ReadRows(c, First)));
        AreEqual("1:300,2:500,3:400", Seq(ReadRows(c, Last)));
        AreEqual("300,100", Seq(ReadRows(c, "select total from ord where cust = 1")));

        Exec(c, "insert ord values (5, 2, 50), (35, 1, 350), (25, 3, 250)");
        Exec(c, "delete ord where id = 10");
        Exec(c, "update ord set cust = 1 where id = 50");
        Exec(c, "delete ord where cust = 3");
        AreEqual("1:300,2:50", Seq(ReadRows(c, First)));
        AreEqual("1:500,2:200", Seq(ReadRows(c, Last)));
        AreEqual("300,500,350", Seq(ReadRows(c, "select total from ord where cust = 1")));

        var (trace, rows) = Run("""
            create table ord (id int not null primary key nonclustered, cust int not null, total int not null);
            create index ix_cust on ord (cust);
            insert ord values (30, 1, 300), (10, 1, 100), (20, 2, 200), (5, 1, 50)
            """, "select total from ord where cust = 1 order by id");
        Contains("OrderedScan(ord)", trace);
        AreEqual("50,100,300", Seq(rows));
    }

    [TestMethod]
    public void MultiColumnOrderByDifferential_MatchesIndependentSort()
    {
        // Cross-check an eliminated composite ORDER BY against a C# sort over a
        // no-WHERE read (which doesn't eliminate). 1000 * a + b fully encodes the
        // (a, b) order (b < 1000), so sorting the integer equals ORDER BY a, b.
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create table t (id int not null primary key, a int not null, b int not null)");
        Exec(c, "create index ix on t (a, b)");
        Exec(c, "insert t (id, a, b) select value, (value * 7919) % 17, (value * 104729) % 97 from generate_series(1, 300)");

        var expected = new List<int>();
        foreach (var o in ReadRows(c, "select 1000 * a + b from t"))
            expected.Add(Convert.ToInt32(o));
        expected.Sort();

        var actual = new List<int>();
        foreach (var o in ReadRows(c, "select 1000 * a + b from t order by a, b"))
            actual.Add(Convert.ToInt32(o));

        AreEqual(string.Join(",", expected), string.Join(",", actual));
    }

    // ---- keyset pagination: WHERE a > @x OR (a = @x AND b > @y) ORDER BY a, b
    // seeks past the cursor instead of scanning + sorting + skipping ----

    [TestMethod]
    public void KeysetForwardTwoColumn_SeeksPastCursor()
    {
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (1, 1), (1, 2), (1, 3), (2, 1), (2, 2), (3, 1)
            """, "select 10 * a + b from t where a > 1 or (a = 1 and b > 2) order by a, b");
        Contains("OrderedScan(t)", trace);
        Contains("KeysetSeek(t)", trace);
        AreEqual("13,21,22,31", Seq(rows));
    }

    [TestMethod]
    public void KeysetDescendingTwoColumn_SeeksPastCursor()
    {
        // a DESC, b DESC keyset uses the < staircase; the cursor is the exclusive
        // upper bound, and the ascending in-range list is reversed into the page.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (1, 1), (1, 2), (1, 3), (2, 1), (2, 2), (3, 1)
            """, "select 10 * a + b from t where a < 3 or (a = 3 and b < 1) order by a desc, b desc");
        Contains("OrderedScan(t)", trace);
        Contains("KeysetSeek(t)", trace);
        AreEqual("22,21,13,12,11", Seq(rows));
    }

    [TestMethod]
    public void KeysetThreeColumn_SeeksPastCursor()
    {
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, c int not null, primary key (a, b, c));
            insert t values (1, 2, 1), (1, 2, 2), (1, 2, 3), (1, 3, 1), (2, 1, 1)
            """, "select 100 * a + 10 * b + c from t where a > 1 or (a = 1 and b > 2) or (a = 1 and b = 2 and c > 2) order by a, b, c");
        Contains("KeysetSeek(t)", trace);
        // Rows (1,2,3),(1,3,1),(2,1,1) in key order → 100*a + 10*b + c.
        AreEqual("123,131,211", Seq(rows));
    }

    [TestMethod]
    public void KeysetOnNonClusteredCompositeIndex_SeeksPastCursor()
    {
        // The cursor seek rides a secondary CREATE INDEX, not just the PK —
        // acceleration is index-source-agnostic.
        var (trace, rows) = Run("""
            create table t (id int not null primary key, a int not null, b int not null);
            create index ix on t (a, b);
            insert t values (10, 1, 1), (20, 1, 2), (30, 2, 1), (40, 2, 2), (50, 3, 9)
            """, "select id from t where a > 2 or (a = 2 and b > 1) order by a, b");
        Contains("OrderedScan(t)", trace);
        Contains("KeysetSeek(t)", trace);
        AreEqual("40,50", Seq(rows));
    }

    [TestMethod]
    public void KeysetWithResidualFilter_SeeksAndFilters()
    {
        // The keyset OR is one conjunct; an unrelated AND filter stays residual.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, active int not null, primary key (a, b));
            insert t values (1, 1, 1), (1, 2, 0), (2, 1, 1), (2, 2, 1), (3, 1, 0)
            """, "select 10 * a + b from t where (a > 1 or (a = 1 and b > 1)) and active = 1 order by a, b");
        Contains("KeysetSeek(t)", trace);
        AreEqual("21,22", Seq(rows));
    }

    [TestMethod]
    public void KeysetParameterizedCursor_SeeksPastCursor()
    {
        // Variables are stable cursor values, the normal pagination shape. The
        // DECLAREs share the query's batch (Run runs setup separately).
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (1, 1), (1, 2), (2, 1), (2, 2), (3, 1)
            """, "declare @a int = 2; declare @b int = 1; select 10 * a + b from t where a > @a or (a = @a and b > @b) order by a, b");
        Contains("KeysetSeek(t)", trace);
        AreEqual("22,31", Seq(rows));
    }

    [TestMethod]
    public void KeysetDifferential_MatchesIndependentFilterAndSort()
    {
        // Cross-check the keyset seek against a C# (a, b) > (cursor) filter + sort
        // over a scrambled non-clustered composite index.
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create table t (id int not null primary key, a int not null, b int not null)");
        Exec(c, "create index ix on t (a, b)");
        Exec(c, "insert t (id, a, b) select value, (value * 7919) % 23, (value * 104729) % 89 from generate_series(1, 400)");

        var expected = new List<int>();
        foreach (var (a, b) in ReadPairs(c, "select a, b from t"))
        {
            if ((a > 11) || ((a == 11) && (b > 40)))
                expected.Add((1000 * a) + b);
        }
        expected.Sort();

        var actual = new List<int>();
        foreach (var o in ReadRows(c, "select 1000 * a + b from t where a > 11 or (a = 11 and b > 40) order by a, b"))
            actual.Add(Convert.ToInt32(o));

        AreEqual(string.Join(",", expected), string.Join(",", actual));
    }

    private static List<(int A, int B)> ReadPairs(SimulatedDbConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var pairs = new List<(int, int)>();
        while (r.Read())
            pairs.Add((Convert.ToInt32(r.GetValue(0)), Convert.ToInt32(r.GetValue(1))));
        return pairs;
    }

    [TestMethod]
    public void OrderByNullableColumn_Eliminates_NullsFirst()
    {
        // Read whole, an index has its NULL keys too, ahead of the rest.
        var (trace, rows) = Run("""
            create table t (id int not null, n int null);
            create index ix on t (n);
            insert t values (1, 30), (2, null), (3, 10)
            """, "select n from t order by n");
        Contains("OrderedScan(t)", trace);
        AreEqual(",10,30", Seq(rows));
    }

    // ---- declines (keeps the buffered sort), still correct order ----

    [TestMethod]
    public void OrderByExpression_Declines()
    {
        var (trace, rows) = Run(ScrambledT, "select id from t order by id + 0");
        DoesNotContain("OrderedScan(t)", trace);
        AreEqual("1,2,3,4,5", Seq(rows));
    }

    [TestMethod]
    public void MultiColumnOrderBy_OnCompositeKey_Eliminates()
    {
        // ORDER BY a, b matches the (a, b) PK leading prefix, both NOT NULL, so
        // the composite ordered view streams in key order — no buffered sort.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (2, 1), (1, 2), (1, 1)
            """, "select a from t order by a, b");
        Contains("OrderedScan(t)", trace);
        AreEqual("1,1,2", Seq(rows));
    }

    [TestMethod]
    public void DistinctOrderBy_Declines()
    {
        var (trace, rows) = Run(ScrambledT, "select distinct id from t order by id");
        DoesNotContain("OrderedScan(t)", trace);
        AreEqual("1,2,3,4,5", Seq(rows));
    }

    [TestMethod]
    public void MixedDirectionMultiColumnOrderBy_Declines()
    {
        // a ASC, b DESC can't be served by the single ascending-by-value
        // composite view (only all-ASC or all-DESC), so elimination declines.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (1, 2), (1, 1), (2, 1)
            """, "select 10 * a + b from t order by a asc, b desc");
        DoesNotContain("OrderedScan(t)", trace);
        AreEqual("12,11,21", Seq(rows));
    }

    [TestMethod]
    public void MultiColumnOrderByNullableSuffix_Declines()
    {
        // b is nullable, so its NULL-key rows aren't in the composite view —
        // elimination declines and the sort puts the NULL first.
        var (trace, rows) = Run("""
            create table t (a int not null, b int null);
            create index ix on t (a, b);
            insert t values (1, 30), (1, null), (1, 10)
            """, "select b from t where a = 1 order by b");
        DoesNotContain("OrderedScan(t)", trace);
        AreEqual(",10,30", Seq(rows));
    }

    [TestMethod]
    public void KeysetInconsistentCursorValues_DeclinesKeyset_StillCorrect()
    {
        // a > 1 OR (a = 0 AND b > 5) isn't a clean (a, b) > cursor staircase (the
        // a-value disagrees: 1 vs 0), so the keyset cursor declines — the ordered
        // scan still runs and the residual OR filters it to the right rows.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (0, 9), (1, 1), (1, 2), (2, 1)
            """, "select 10 * a + b from t where a > 1 or (a = 0 and b > 5) order by a, b");
        DoesNotContain("KeysetSeek(t)", trace);
        Contains("OrderedScan(t)", trace);
        AreEqual("9,21", Seq(rows));
    }

    [TestMethod]
    public void OrderByColumnsNotMatchingKeyOrder_Declines()
    {
        // ORDER BY b, a doesn't match the (a, b) key order, so no ordered view
        // serves it.
        var (trace, rows) = Run("""
            create table t (a int not null, b int not null, primary key (a, b));
            insert t values (1, 2), (2, 1), (1, 1)
            """, "select 10 * a + b from t order by b, a");
        DoesNotContain("OrderedScan(t)", trace);
        AreEqual("11,21,12", Seq(rows));
    }

    [TestMethod]
    public void EqualityOnNonUniqueIndex_SeeksInClusteredKeyOrder()
    {
        // A non-unique index over a clustered table is ordered by its key and
        // then the clustered key, so pinning status leaves the rows in id
        // order: real's ordered index seek, no sort (probed 2026-10-07 against
        // SQL Server 2025).
        var (trace, rows) = Run("""
            create table t (id int not null primary key, status int not null);
            create index ix on t (status);
            insert t values (3, 9), (1, 9), (2, 7)
            """, "select id from t where status = 9 order by id");
        Contains("OrderedScan(t)", trace);
        AreEqual("1,3", Seq(rows));
    }

    [TestMethod]
    public void EqualityOnNonUniqueIndexOfARestoredTable_OrdersItsFewRowsWithoutTheClusteredEntry()
    {
        // A restore loads rows with no key check, so nothing has built the
        // clustered key's entry, and the rows sit in descending id order. The
        // seek's two rows still come back in id order, sorted by their own
        // keys, and the clustered seek after it is the one to build the entry.
        using var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create database d");
        Exec(c, """
            use d;
            create table t (id int not null primary key clustered, k int not null);
            create index ix_k on t (k);
            insert t (id, k) select 101 - value, value % 50 from generate_series(1, 100);
            backup database d to disk = N'd.bak';
            restore database d2 from disk = N'd.bak' with move N'd' to N'/var/opt/mssql/data/d2.mdf', move N'd_log' to N'/var/opt/mssql/data/d2_log.ldf';
            """);
        Exec(c, "use d2");
        IndexSeekDiagnostics.Sink = [];
        try
        {
            AreEqual("44,94", Seq(ReadRows(c, "select id from t where k = 7")));
            Contains("Seek(t)", IndexSeekDiagnostics.Sink);
            IndexSeekDiagnostics.Sink.Clear();
            AreEqual("7", Seq(ReadRows(c, "select k from t where id = 44")));
            Contains("CacheBuild", IndexSeekDiagnostics.Sink);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    [TestMethod]
    public void EqualityOnNonUniqueIndexOfARestoredTable_BuildsTheClusteredEntryOnceItsSortsComeToTheTablesRows()
    {
        // Fifty seeks of two rows sort the hundred the table holds, so the
        // last of them builds the clustered key's entry and the clustered seek
        // after it finds it there. The rows sit in descending id order, which
        // the entry reports, so a seek past the build still sorts its two.
        using var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create database d");
        Exec(c, """
            use d;
            create table t (id int not null primary key clustered, k int not null);
            create index ix_k on t (k);
            insert t (id, k) select 101 - value, value % 50 from generate_series(1, 100);
            backup database d to disk = N'd.bak';
            restore database d2 from disk = N'd.bak' with move N'd' to N'/var/opt/mssql/data/d2.mdf', move N'd_log' to N'/var/opt/mssql/data/d2_log.ldf';
            """);
        Exec(c, "use d2");
        for (var k = 0; k < 50; k++)
            HasCount(2, ReadRows(c, $"select id from t where k = {k}"));

        IndexSeekDiagnostics.Sink = [];
        try
        {
            AreEqual("7", Seq(ReadRows(c, "select k from t where id = 44")));
            Contains("Seek(t)", IndexSeekDiagnostics.Sink);
            DoesNotContain("CacheBuild", IndexSeekDiagnostics.Sink);
            AreEqual("44,94", Seq(ReadRows(c, "select id from t where k = 7")));
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    [TestMethod]
    public void EqualityOnOtherIndexedColumnOfAHeap_ReadsTheGroupInTheUniqueKeysOrder()
    {
        // Without a clustered key the index's rows carry no order past status,
        // which real sorts; ordered by a unique key no two rows of the group
        // tie on, the group read in that key's order is the sort's answer, so
        // the pinned group is read that way rather than the whole table in
        // key order.
        var (trace, rows) = Run("""
            create table t (id int not null primary key nonclustered, status int not null);
            create index ix on t (status);
            insert t values (3, 9), (1, 9), (2, 7)
            """, "select id from t where status = 9 order by id");
        Contains("OrderedScan(t)", trace);
        AreEqual("1,3", Seq(rows));

        // Ordered by a column no unique key holds, the group still sorts.
        (trace, rows) = Run("""
            create table t (id int not null primary key nonclustered, status int not null, v int not null);
            create index ix on t (status);
            insert t values (3, 9, 2), (1, 9, 1), (2, 7, 0)
            """, "select id from t where status = 9 order by v");
        DoesNotContain("OrderedScan(t)", trace);
        Contains("Seek(t)", trace);
        AreEqual("1,3", Seq(rows));
    }

    // ---- ORDER BY elimination over a join whose sort reads only the leftmost
    // source's unique key: the fold emits each left row's tuples together, so
    // scanning the leftmost in key order streams the sorted result. ----

    private const string ScrambledJoin = """
        create table a (id int not null primary key, val int not null);
        create index ix_val on a (val);
        create table b (id int not null primary key, aid int not null);
        insert a values (3, 30), (1, 10), (2, 20);
        insert b values (12, 2), (11, 1), (13, 3), (14, 1)
        """;

    [TestMethod]
    public void OrderByLeftmostKey_OverCrossJoin_StreamsTop()
    {
        var (trace, rows) = Run(ScrambledJoin, "select top 2 a.id * 100 + b.id from a cross join b order by a.id");
        Contains("OrderedScan(a)", trace);
        AreEqual("111,112", Seq(rows));
    }

    [TestMethod]
    public void OrderByLeftmostKey_OverLeftJoin_KeepsEachLeftRowsMatchesTogether()
    {
        var (trace, rows) = Run(ScrambledJoin, "select a.id * 100 + isnull(b.id, 0) from a left join b on b.aid = a.id order by a.id desc");
        Contains("OrderedScan(a)", trace);
        AreEqual("313,212,111,114", Seq(rows));
    }

    [TestMethod]
    public void OrderByLeftmostNonUniqueColumn_OverJoin_SortsButForAPage()
    {
        var (trace, rows) = Run(ScrambledJoin, "select a.id * 100 + b.id from a join b on b.aid = a.id order by a.val");
        DoesNotContain("OrderedScan(a)", trace);
        AreEqual("111,114,212,313", Seq(rows));
        (trace, rows) = Run(ScrambledJoin, "select top 3 a.id * 100 + b.id from a join b on b.aid = a.id order by a.val");
        Contains("OrderedScan(a)", trace);
        AreEqual("111,114,212", Seq(rows));
    }

    [TestMethod]
    public void OrderByLeftmostKey_OverJoinWithWhere_Sorts()
    {
        var (trace, rows) = Run(ScrambledJoin, "select a.id * 100 + b.id from a join b on b.aid = a.id where b.id > 11 order by a.id");
        DoesNotContain("OrderedScan(a)", trace);
        AreEqual("114,212,313", Seq(rows));
    }

    [TestMethod]
    public void OrderBySiblingColumn_OverJoin_Sorts()
    {
        var (trace, rows) = Run(ScrambledJoin, "select top 1 a.id * 100 + b.id from a cross join b order by b.id, a.id");
        DoesNotContain("OrderedScan(a)", trace);
        AreEqual("111", Seq(rows));
    }

    // ---- an uncorrelated derived table inside a per-row body runs once per
    // statement: its rows are reused by every later enumeration of the body. ----

    [TestMethod]
    public void UncorrelatedDerivedTable_InCorrelatedExists_RunsOncePerStatement()
    {
        var (trace, rows) = Run(
            """
            create table o (id int not null primary key, k int not null);
            create table d (id int not null primary key, k int not null);
            insert o values (1, 1), (2, 2), (3, 3), (4, 4);
            insert d values (1, 1), (2, 2), (3, 3)
            """,
            """
            select o.id from o
            where exists (select 1 from d as d1 join (select id from d where id >= 1) as dt on dt.id = d1.id where d1.k = o.k)
            order by o.id
            """);
        _ = ContainsSingle(entry => entry == "RangeSeek(d)", trace);
        AreEqual("1,2,3", Seq(rows));
    }

    [TestMethod]
    public void OrderByEliminationCorrectAfterWarmupAndMutations()
    {
        // The ordered view feeding elimination must stay current under the
        // incremental journal: warm, then insert / delete / key-update, then a
        // later ORDER BY must reflect them in order.
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, ScrambledT);
        _ = ReadRows(c, "select id from t order by id");
        Exec(c, "insert t values (10, 100)");
        Exec(c, "delete from t where id = 3");
        Exec(c, "update t set id = 0 where id = 5");
        var rows = ReadRows(c, "select id from t order by id");
        AreEqual("0,1,2,4,10", Seq(rows));
    }

    [TestMethod]
    public void OrderByEliminationDifferential_MatchesIndependentSort()
    {
        // Cross-check eliminated ORDER BY against a C# sort of a no-WHERE read
        // (which doesn't eliminate) over a non-trivial scrambled dataset.
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create table t (id int not null primary key, val int not null)");
        Exec(c, "insert t (id, val) select (value * 7919) % 1000 + 1, value from generate_series(1, 400)");

        var expected = new List<int>();
        foreach (var o in ReadRows(c, "select id from t"))
            expected.Add(Convert.ToInt32(o));
        expected.Sort();

        var actual = new List<int>();
        foreach (var o in ReadRows(c, "select id from t order by id"))
            actual.Add(Convert.ToInt32(o));

        AreEqual(string.Join(",", expected), string.Join(",", actual));
    }

    [TestMethod]
    public void RangeCorrectUnderManyMutations_MatchesIndependentBaseline()
    {
        // Stress the incrementally-maintained sorted view: interleave inserts,
        // key-changing updates, and deletes, then confirm a range seek matches a
        // brute-force filter over a no-WHERE full read (which doesn't seek).
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create table t (id int not null primary key, val int not null)");
        Exec(c, "insert t (id, val) select value, value from generate_series(1, 40)");
        _ = ReadVal(c, "select id from t where id > 0");
        Exec(c, "delete from t where id between 10 and 20");
        Exec(c, "update t set id = id + 100 where id between 30 and 35");
        Exec(c, "insert t values (5000, 0)");

        var expected = new List<int>();
        foreach (var o in ReadRows(c, "select id from t"))
        {
            var x = Convert.ToInt32(o);
            if (x is > 25 and < 5001)
                expected.Add(x);
        }

        var actual = new List<int>();
        foreach (var o in ReadRows(c, "select id from t where id > 25 and id < 5001"))
            actual.Add(Convert.ToInt32(o));

        expected.Sort();
        actual.Sort();
        AreEqual(string.Join(",", expected), string.Join(",", actual));
    }

    // ---- foreign-key enforcement rides the same per-Heap seek cache (shared via
    // HeapSeekCache.For). An INSERT … VALUES does no query-path seek, so any
    // CacheBuild / CacheReplay during a child insert is the parent-existence
    // seek; a no-WHERE parent delete does no query-path seek either, isolating
    // the cascade's child-lookup seek. ----

    [TestMethod]
    public void ForeignKeyChildInsert_SeeksParentExistence()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table p (id int not null primary key);
            create table ch (id int not null primary key, pid int not null references p(id));
            insert p values (1), (2), (3)
            """);
        IndexSeekDiagnostics.Sink = [];
        try
        {
            Exec(c, "insert ch values (10, 2)");
            // INSERT VALUES has no SELECT/WHERE to seek, so this is the FK
            // parent-existence seek building the parent's id index.
            Contains("CacheBuild", IndexSeekDiagnostics.Sink);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    [TestMethod]
    public void ForeignKeyChildInsert_ReplaysParentDelta_NoWarmup()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table p (id int not null primary key);
            create table ch (id int not null primary key, pid int not null references p(id));
            insert p values (1), (2)
            """);
        Exec(c, "insert ch values (10, 1)"); // builds the parent seek cache
        IndexSeekDiagnostics.Sink = [];
        try
        {
            Exec(c, "insert p values (3)");      // moves the parent's mutation generation
            Exec(c, "insert ch values (11, 3)"); // parent-existence seek replays the delta
            Contains("CacheReplay", IndexSeekDiagnostics.Sink);
            DoesNotContain("CacheBuild", IndexSeekDiagnostics.Sink);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    [TestMethod]
    public void ForeignKeyCascadeDelete_SeeksChildren()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table p (id int not null primary key);
            create table ch (id int not null primary key, pid int not null references p(id) on delete cascade);
            insert p values (1), (2);
            insert ch values (10, 1), (11, 1), (12, 2)
            """);
        IndexSeekDiagnostics.Sink = [];
        try
        {
            // No WHERE → the parent delete itself doesn't seek, so the cache
            // activity is the cascade seeking children by their pid.
            Exec(c, "delete from p");
            Contains("CacheBuild", IndexSeekDiagnostics.Sink);
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
        AreEqual(0, Convert.ToInt32(ReadVal(c, "select count(*) from ch")));
    }

    [TestMethod]
    public void ForeignKeyCascadeDelete_SelectiveParent_CorrectChildrenRemain()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table p (id int not null primary key);
            create table ch (id int not null primary key, pid int not null references p(id) on delete cascade);
            insert p values (1), (2), (3);
            insert ch values (10, 1), (11, 1), (12, 2), (13, 3)
            """);
        Exec(c, "delete from p where id = 1");
        AreEqual("12,13", Seq(ReadRows(c, "select id from ch order by id")));
    }

    // ---- UPDATE / DELETE target scans ride the same per-Heap seek cache
    // (Selection.SeekMutationTarget). A single-table UPDATE / DELETE does no
    // query-path seek of its own, so any CacheBuild / CacheReplay during one is
    // the mutation target seek; a full scan touches the cache not at all. The
    // mutation loop re-runs the full WHERE per row, so the seek only narrows. ----

    /// <summary>
    /// Asserts the traced statement resolved the seek cache. Which way it
    /// resolved isn't the point and isn't stable: key-uniqueness enforcement
    /// seeks on every insert into a keyed table, so a setup INSERT has already
    /// built the entry and the mutation seek replays the journal rather than
    /// building. Touching the cache at all is the discriminator — a full scan
    /// doesn't. (The journal-invalidation tests above assert <c>CacheBuild</c>
    /// specifically, because a rebuild is exactly what they're about.)
    /// </summary>
    private static void AssertCacheResolved(List<string> trace) =>
        IsTrue(
            trace.Contains("CacheBuild") || trace.Contains("CacheReplay"),
            $"expected a cache build or replay; trace was [{string.Join(", ", trace)}]");

    private static List<string> ExecTraced(SimulatedDbConnection c, string sql)
    {
        IndexSeekDiagnostics.Sink = [];
        try
        {
            Exec(c, sql);
            return IndexSeekDiagnostics.Sink;
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
        }
    }

    private static SimulatedDbConnection FreshT()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, TableT);
        return c;
    }

    [TestMethod]
    public void UpdateByPrimaryKey_SeeksTarget()
    {
        var c = FreshT();
        AssertCacheResolved(ExecTraced(c, "update t set val = 999 where id = 2"));
        AreEqual(999, Convert.ToInt32(ReadVal(c, "select val from t where id = 2")));
        AreEqual("5,500", Seq(ReadRows(c, "select val from t where id <> 2 order by id")));
    }

    /// <summary>
    /// A write through a CTE or derived table seeks on its body's own WHERE,
    /// as the same write on the table does, where it scanned every row.
    /// </summary>
    [TestMethod]
    [DataRow("declare @id int = 2; with c as (select id, val from t where id = @id) update c set val = 999")]
    [DataRow("update d set val = 999 from (select id, val from t where id = 2) d")]
    public void WriteThroughAFilteredBody_SeeksTarget(string sql)
    {
        var c = FreshT();
        AssertCacheResolved(ExecTraced(c, sql));
        AreEqual(999, Convert.ToInt32(ReadVal(c, "select val from t where id = 2")));
        AreEqual("5,500", Seq(ReadRows(c, "select val from t where id <> 2 order by id")));
    }

    /// <summary>
    /// A write a view's INSTEAD OF trigger takes reads the rows its WHERE
    /// keeps through the view, seeking the table under it, where it read
    /// every row the view held.
    /// </summary>
    [TestMethod]
    public void InsteadOfViewWrite_SeeksThroughTheView()
    {
        var c = FreshT();
        Exec(c, "create view vt as select id, val from t");
        Exec(c, "create trigger tvt on vt instead of update as update t set val = i.val from t join inserted i on i.id = t.id");
        var trace = ExecTraced(c, "update vt set val = 999 where id = 2");
        Contains("Seek(t)", trace);
        AreEqual("5,999,500", Seq(ReadRows(c, "select val from t order by id")));
    }

    [TestMethod]
    public void DeleteByPrimaryKey_SeeksTarget()
    {
        var c = FreshT();
        AssertCacheResolved(ExecTraced(c, "delete from t where id = 2"));
        AreEqual("1,3", Seq(ReadRows(c, "select id from t order by id")));
    }

    [TestMethod]
    public void DeleteByRange_RangeSeeksTarget()
    {
        var c = FreshT();
        AssertCacheResolved(ExecTraced(c, "delete from t where id >= 2"));
        AreEqual("1", Seq(ReadRows(c, "select id from t order by id")));
    }

    [TestMethod]
    public void DeleteByInList_SeeksTarget()
    {
        var c = FreshT();
        AssertCacheResolved(ExecTraced(c, "delete from t where id in (1, 3)"));
        AreEqual("2", Seq(ReadRows(c, "select id from t order by id")));
    }

    [TestMethod]
    public void UpdateByPrefixRange_SeeksTarget()
    {
        // key (a, b): the mutation target seek extends the equality on a with
        // the range on b, rewriting only the in-range slice of a's group.
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, PrefixRangeT);
        AssertCacheResolved(ExecTraced(c, "update t set v = 0 where a = 1 and b >= 20"));
        AreEqual("100,0,0,0,500,600", Seq(ReadRows(c, "select v from t order by a, b")));
    }

    [TestMethod]
    public void DeleteByPrefixRange_SeeksTarget()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, PrefixRangeT);
        AssertCacheResolved(ExecTraced(c, "delete from t where a = 1 and b between 20 and 30"));
        AreEqual("100,400,500,600", Seq(ReadRows(c, "select v from t order by a, b")));
    }

    [TestMethod]
    public void UpdateOnUnindexedColumn_FullScans()
    {
        var c = FreshT();
        // val carries no key / index, so nothing seekable — the mutation keeps
        // its full scan and never touches the seek cache.
        DoesNotContain("CacheBuild", ExecTraced(c, "update t set val = 0 where val = 50"));
        AreEqual(0, Convert.ToInt32(ReadVal(c, "select val from t where id = 2")));
    }

    [TestMethod]
    public void UpdateSeek_ResidualWhereStillExcludes()
    {
        var c = FreshT();
        // id = 2 seeks the single row, but the residual val > 1000 conjunct
        // (re-checked in the mutation loop) excludes it: zero rows updated.
        Exec(c, "update t set val = 7 where id = 2 and val > 1000");
        AreEqual(50, Convert.ToInt32(ReadVal(c, "select val from t where id = 2")));
    }

    [TestMethod]
    public void UpdateSeek_ReplaysDelta_NoWarmup()
    {
        var c = FreshT();
        Exec(c, "update t set val = val where id = 1"); // warms the seek cache
        Exec(c, "insert t values (4, 40)");             // moves the mutation generation
        var trace = ExecTraced(c, "update t set val = 111 where id = 4");
        Contains("CacheReplay", trace);
        DoesNotContain("CacheBuild", trace);
        AreEqual(111, Convert.ToInt32(ReadVal(c, "select val from t where id = 4")));
    }

    [TestMethod]
    public void DeleteSeek_NoMatch_LeavesTableIntact()
    {
        var c = FreshT();
        Exec(c, "delete from t where id = 99");
        AreEqual("1,2,3", Seq(ReadRows(c, "select id from t order by id")));
    }

    // ---- MERGE inverts its target × source scan into a per-source-row target
    // seek (Selection.TryPrepareMergeTargetSeek) when the ON carries a seekable
    // target equality, no NOT MATCHED BY SOURCE clause forces every target to be
    // visited, and the target isn't a view. A MERGE does no query-path seek of
    // its own, so a CacheBuild during one is the inverted target seek; the
    // declined cases (NMBS clause, non-seekable ON) keep the full scan and never
    // touch the cache. ----

    private static SimulatedDbConnection FreshTarget()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table tgt (id int not null primary key, v int not null);
            insert tgt values (1, 10), (2, 20), (3, 30)
            """);
        return c;
    }

    [TestMethod]
    public void MergeOnPrimaryKey_SeeksTarget()
    {
        var c = FreshTarget();
        var trace = ExecTraced(c, """
            merge tgt as t
            using (values (2, 200), (4, 400)) as s(id, v) on t.id = s.id
            when matched then update set v = s.v
            when not matched then insert (id, v) values (s.id, s.v);
            """);
        AssertCacheResolved(trace);
        AreEqual(4, Convert.ToInt32(ReadVal(c, "select count(*) from tgt")));
        AreEqual(200, Convert.ToInt32(ReadVal(c, "select v from tgt where id = 2"))); // matched → updated
        AreEqual(400, Convert.ToInt32(ReadVal(c, "select v from tgt where id = 4"))); // not matched → inserted
        AreEqual(10, Convert.ToInt32(ReadVal(c, "select v from tgt where id = 1")));  // untouched
    }

    [TestMethod]
    public void MergeNotMatchedBySource_SeeksThenComplementScans()
    {
        var c = FreshTarget();
        // A NOT MATCHED BY SOURCE clause must visit every target to find the
        // unmatched ones, but the match phase still seeks: the seek builds
        // matchedByTarget, then one heap pass applies MATCHED to the hits and
        // BY-SOURCE DELETE to the rest — no per-target source loop.
        var trace = ExecTraced(c, """
            merge tgt as t
            using (values (2, 200)) as s(id, v) on t.id = s.id
            when matched then update set v = s.v
            when not matched by source then delete;
            """);
        AssertCacheResolved(trace);
        AreEqual("2", Seq(ReadRows(c, "select id from tgt order by id"))); // 1 and 3 deleted
        AreEqual(200, Convert.ToInt32(ReadVal(c, "select v from tgt where id = 2")));
    }

    [TestMethod]
    public void MergeNotMatchedBySource_ThreeWay_AllBranchesCorrect()
    {
        var c = FreshTarget(); // tgt = (1,10), (2,20), (3,30)
        // id=2 matched → update; id=4 not matched by target → insert; id=1,3 not
        // matched by source → delete. Exercises all three branches through the
        // seek + complement-scan path.
        Exec(c, """
            merge tgt as t
            using (values (2, 222), (4, 444)) as s(id, v) on t.id = s.id
            when matched then update set v = s.v
            when not matched then insert (id, v) values (s.id, s.v)
            when not matched by source then delete;
            """);
        AreEqual("2,4", Seq(ReadRows(c, "select id from tgt order by id")));
        AreEqual(222, Convert.ToInt32(ReadVal(c, "select v from tgt where id = 2")));
        AreEqual(444, Convert.ToInt32(ReadVal(c, "select v from tgt where id = 4")));
    }

    [TestMethod]
    public void MergeSeek_ResidualOnTerm_Filters()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, """
            create table tgt (id int not null primary key, active int not null, v int not null);
            insert tgt values (1, 1, 10), (2, 0, 20)
            """);
        // ON seeks id; the residual t.active = 1 (re-checked per candidate)
        // excludes id = 2, so its source row matches nothing and v stays 20.
        var trace = ExecTraced(c, """
            merge tgt as t
            using (values (1, 100), (2, 200)) as s(id, v) on t.id = s.id and t.active = 1
            when matched then update set v = s.v;
            """);
        AssertCacheResolved(trace);
        AreEqual(100, Convert.ToInt32(ReadVal(c, "select v from tgt where id = 1")));
        AreEqual(20, Convert.ToInt32(ReadVal(c, "select v from tgt where id = 2")));
    }

    [TestMethod]
    public void MergeNonSeekableOn_FullScans()
    {
        var c = FreshTarget();
        // ON on an unindexed expression (v, no key) — nothing seekable, so the
        // inversion declines and the scan stands.
        var trace = ExecTraced(c, """
            merge tgt as t
            using (values (20, 999)) as s(v, nv) on t.v = s.v
            when matched then update set v = s.nv;
            """);
        DoesNotContain("CacheBuild", trace);
        AreEqual(999, Convert.ToInt32(ReadVal(c, "select v from tgt where id = 2")));
    }

    // ---- union of seeks: one top-level conjunct that is an OR whose every
    // disjunct seeks on its own (`a = 1 OR b = 2`, where a same-column equality
    // family can't express the disjunction and the read otherwise full-scans
    // however well indexed both columns are). Each disjunct probes separately,
    // the candidates dedupe by row address, and the whole original WHERE stays
    // residual — so every row assertion below carries the values SQL Server
    // 2025 returned for the identical table. ----

    private const string UnionT = """
        create table t (id int not null primary key, a int null, b int null, c int null, v int not null);
        create index ix_a on t (a);
        create index ix_b on t (b);
        create index ix_c on t (c);
        insert t values
          (1, 1, 9, 3, 100), (2, 9, 2, 3, 200), (3, 1, 2, 3, 300), (4, null, 2, 3, 400),
          (5, 1, null, 3, 500), (6, null, null, 3, 600), (7, 2, 9, 9, 700), (8, 9, 9, 9, 800)
        """;

    // A union yields each disjunct's bucket in turn rather than heap order, and
    // the strategy tests deliberately carry no ORDER BY (which would engage the
    // ordered-scan path instead) — so the ids sort here.
    private static string SortedIds(List<object?> rows) => string.Join(",", rows.Select(Convert.ToInt32).Order());

    [TestMethod]
    public void CrossColumnOr_UnionSeeks()
    {
        // Both columns are indexed and neither disjunct alone bounds the other,
        // so the conjunction offers nothing to seek; the OR offers two probes.
        var (trace, rows) = Run(UnionT, "select id from t where a = 1 or b = 2");
        Contains("Seek(t)", trace);
        Contains("UnionSeek(t,2)", trace);
        Contains("UnionSeekCandidates(t,5)", trace);
        DoesNotContain("Scan(t)", trace);
        AreEqual("1,2,3,4,5", SortedIds(rows));
    }

    [TestMethod]
    public void CrossColumnOr_RowMatchedByBothDisjuncts_ReadOnce()
    {
        // Every a = 1 row also carries c = 3, so the two probe sets overlap
        // almost entirely: 3 candidates from `a` and 6 from `c`, 6 after the
        // union deduplicates them by row address. That count is what the join
        // reorder reads, and what a value-keyed union would get wrong.
        var (trace, rows) = Run(UnionT, "select id from t where a = 1 or c = 3");
        Contains("UnionSeek(t,2)", trace);
        Contains("UnionSeekCandidates(t,6)", trace);
        AreEqual("1,2,3,4,5,6", SortedIds(rows));
    }

    [TestMethod]
    public void MixedSameAndCrossColumnOr_UnionSeeks()
    {
        // Two disjuncts on one column plus a third on another: not a family the
        // IN path can record, and three probes for the union.
        var (trace, rows) = Run(UnionT, "select id from t where a = 1 or a = 2 or b = 2");
        Contains("UnionSeek(t,3)", trace);
        AreEqual("1,2,3,4,5,7", SortedIds(rows));
    }

    [TestMethod]
    public void SameColumnOr_StaysWithTheEqualityFamilySeek()
    {
        // The claim sites are exclusive: an OR that anchors on ONE column is the
        // IN list the equality path already records as a multi-value probe.
        var (trace, rows) = Run(UnionT, "select id from t where a = 1 or a = 9");
        Contains("Seek(t)", trace);
        DoesNotContain("UnionSeek(t,2)", trace);
        AreEqual("1,2,3,5,8", SortedIds(rows));
    }

    [TestMethod]
    public void SameColumnOr_BesideANullEquality_StaysWithTheEqualityFamily()
    {
        // `a = @n` claims the column first (first writer wins in the equality
        // map), and the OR beside it is that same column's IN list, which
        // belongs to the equality path. Re-claiming it would seek `a IN (1, 2)`
        // as two probes behind a residual that is UNKNOWN for every row.
        var (trace, rows) = Run(UnionT, "declare @n int = null; select id from t where a = @n and (a = 1 or a = 2)");
        Contains("Seek(t)", trace);
        DoesNotContain("UnionSeek(t,2)", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void OrBesideARangeBound_TakesTheUnionRatherThanTheRange()
    {
        // Equality probes are the narrower predicate, so the union is tried
        // ahead of the range seek and the bound stays residual.
        var (trace, rows) = Run(UnionT, "select id from t where id > 2 and (a = 1 or b = 2)");
        Contains("UnionSeek(t,2)", trace);
        DoesNotContain("RangeSeek(t)", trace);
        AreEqual("3,4,5", SortedIds(rows));
    }

    [TestMethod]
    public void InList_StaysWithTheEqualityFamilySeek()
    {
        var (trace, rows) = Run(UnionT, "select id from t where a in (1, 2)");
        Contains("Seek(t)", trace);
        DoesNotContain("UnionSeek(t,1)", trace);
        AreEqual("1,3,5,7", SortedIds(rows));
    }

    [TestMethod]
    public void AndGroupInsideOr_UnionSeeks()
    {
        // A disjunct that is itself an AND collects its conjuncts exactly as a
        // WHERE's are: it seeks on whatever prefix they cover (here b, or the
        // (b) index) and the rest of the group stays residual.
        var (trace, rows) = Run(UnionT, "select id from t where a = 2 or (b = 2 and c = 3)");
        Contains("UnionSeek(t,2)", trace);
        AreEqual("2,3,4,7", SortedIds(rows));
    }

    [TestMethod]
    public void ConjunctionAlreadySeeks_KeepsTheEqualityPath()
    {
        // `c = 3` seeks on its own, so the read keeps that single access path
        // and the OR stays purely residual — the ordering that makes the two
        // paths deterministic rather than value-dependent.
        var (trace, rows) = Run(UnionT, "select id from t where c = 3 and (a = 1 or b = 2)");
        Contains("Seek(t)", trace);
        DoesNotContain("UnionSeek(t,2)", trace);
        AreEqual("1,2,3,4,5", SortedIds(rows));
    }

    [TestMethod]
    public void UnionSeek_UnderRcsi_MaterializesThroughTheVersionStore()
    {
        var (trace, rows) = Run(
            $"alter database simulated set read_committed_snapshot on; {UnionT}",
            "select id from t where a = 1 or b = 2");
        Contains("UnionSeek(t,2)", trace);
        AreEqual("1,2,3,4,5", SortedIds(rows));
    }

    // ---- the union declines (full scan), values unchanged ----

    [TestMethod]
    public void OrWithUnindexedDisjunct_Scans()
    {
        var (trace, rows) = Run(UnionT, "select id from t where a = 1 or v = 700");
        Contains("Scan(t)", trace);
        DoesNotContain("UnionSeek(t,2)", trace);
        AreEqual("1,3,5,7", SortedIds(rows));
    }

    [TestMethod]
    public void OrWithRangeDisjunct_Scans()
    {
        // A bare range disjunct is not an equality probe; the union declines
        // whole rather than mixing access shapes.
        var (trace, rows) = Run(UnionT, "select id from t where a = 1 or b > 5");
        Contains("Scan(t)", trace);
        AreEqual("1,3,5,7,8", SortedIds(rows));
    }

    [TestMethod]
    public void OrWithIsNullDisjunct_Scans()
    {
        // The catch-all shape (`@p IS NULL OR col = @p`) reduces to this and
        // scans, as it does on real.
        var (trace, rows) = Run(UnionT, "select id from t where b is null or a = 2");
        Contains("Scan(t)", trace);
        AreEqual("5,6,7", SortedIds(rows));
    }

    [TestMethod]
    public void OrWithNegatedDisjunct_Scans()
    {
        var (trace, rows) = Run(UnionT, "select id from t where a = 1 or not (b = 2)");
        Contains("Scan(t)", trace);
        AreEqual("1,3,5,7,8", SortedIds(rows));
    }

    [TestMethod]
    public void OrWithExpressionWrappedColumn_Scans()
    {
        var (trace, rows) = Run(UnionT, "select id from t where a = 1 or abs(b) = 2");
        Contains("Scan(t)", trace);
        AreEqual("1,2,3,4,5", SortedIds(rows));
    }

    [TestMethod]
    public void NullProbeInOneDisjunct_AddsNothingToTheUnion()
    {
        // The disjunct matches no row, where one a collation declined might, and
        // hands the read back to the scan.
        var (trace, rows) = Run(UnionT, "declare @n int = null; select id from t where a = @n or b = 2");
        Contains("UnionSeek(t,2)", trace);
        AreEqual("2,3,4", SortedIds(rows));
    }

    [TestMethod]
    public void UnionSeek_AtTheProbeCap_Seeks()
    {
        // 32 probes per disjunct — the budget exactly, counted structurally
        // across the whole disjunction rather than per disjunct.
        var (trace, rows) = Run(UnionT, $"select id from t where a in ({InList(1, 101, 32)}) or b in ({InList(2, 201, 32)})");
        Contains("UnionSeek(t,2)", trace);
        AreEqual("1,2,3,4,5", SortedIds(rows));
    }

    [TestMethod]
    public void UnionSeek_OverTheProbeCap_Scans()
    {
        var (trace, rows) = Run(UnionT, $"select id from t where a in ({InList(1, 101, 33)}) or b in ({InList(2, 201, 33)})");
        Contains("Scan(t)", trace);
        DoesNotContain("UnionSeek(t,2)", trace);
        AreEqual("1,2,3,4,5", SortedIds(rows));
    }

    // `<anchor>, <fillerBase>, <fillerBase + 1>, …` — an IN list `count` values
    // wide whose filler values match no row, so widening it walks the union's
    // probe budget without moving the answer.
    private static string InList(int anchor, int fillerBase, int count) =>
        string.Join(", ", Enumerable.Range(0, count - 1).Select(i => fillerBase + i).Prepend(anchor));

    [TestMethod]
    public void RepeatableRead_DeclinesTheUnionSeek()
    {
        // Tx-scoped row locks keep the whole-table scan, which deliberately
        // locks every row it reads — the union is a seek like any other here.
        var (trace, rows) = Run(UnionT, "select id from t with (repeatableread) where a = 1 or b = 2");
        Contains("Scan(t)", trace);
        DoesNotContain("UnionSeek(t,2)", trace);
        AreEqual("1,2,3,4,5", SortedIds(rows));
    }

    [TestMethod]
    public void UpdlockHint_DeclinesTheUnionSeek()
    {
        var (trace, rows) = Run(UnionT, "select id from t with (updlock) where a = 1 or b = 2");
        Contains("Scan(t)", trace);
        DoesNotContain("UnionSeek(t,2)", trace);
        AreEqual("1,2,3,4,5", SortedIds(rows));
    }

    [TestMethod]
    public void Holdlock_UnionSeeksBehindItsPhantomFence()
    {
        // A HOLDLOCK / SERIALIZABLE reader owes a phantom fence but keeps no
        // tx-scoped ROW locks, so it seeks — exactly as it does for a lone
        // equality conjunct. The fence is settled from the top-level conjuncts
        // before any candidate address is read, and a cross-column OR pins no
        // key interval, so it falls back to the whole-table S (asserted through
        // sys.dm_tran_locks in the public KeyRangeLockTests).
        var (trace, rows) = Run(UnionT, "select id from t with (holdlock) where a = 1 or b = 2");
        Contains("UnionSeek(t,2)", trace);
        AreEqual("1,2,3,4,5", SortedIds(rows));
    }

    // ---- the union under a join: it narrows a non-leftmost source like any
    // other seek, so the reorder reads its candidate count the same way. ----

    private const string UnionJoinT = $"""
        {UnionT};
        create table j (jid int not null primary key, tid int not null);
        insert j values (10, 1), (11, 2), (12, 3), (13, 7), (14, 8)
        """;

    [TestMethod]
    public void UnionSeekOnANonLeftmostSource_DrivesTheReorder()
    {
        var (seeks, joins, rows) = RunJoined(
            UnionJoinT + "; insert j select value, value from generate_series(20, 60)", "select j.jid from j join t on t.id = j.tid where t.a = 1 or t.b = 2");
        Contains("UnionSeek(t,2)", seeks);
        Contains("Reorder(1,0)", joins);
        AreEqual("10,11,12", SortedIds(rows));
    }

    [TestMethod]
    public void OrNamingAnotherSource_Scans()
    {
        var (seeks, _, rows) = RunJoined(
            UnionJoinT, "select j.jid from j join t on t.id = j.tid where t.a = 1 or j.jid = 11");
        Contains("Scan(t)", seeks);
        DoesNotContain("UnionSeek(t,2)", seeks);
        AreEqual("10,11,12", SortedIds(rows));
    }

    [TestMethod]
    public void OrWithSiblingValueSide_Scans()
    {
        // `t.b = j.jid` reads a sibling of the same FROM — not readable before
        // the join runs, so it can't anchor a probe.
        var (seeks, _, rows) = RunJoined(
            UnionJoinT, "select j.jid from j join t on t.id = j.tid where t.a = 1 or t.b = j.jid");
        Contains("Scan(t)", seeks);
        DoesNotContain("UnionSeek(t,2)", seeks);
        AreEqual("10,12", SortedIds(rows));
    }

    // Runs a joined query capturing both the seek and the join-strategy traces
    // plus the first column of each row.
    private static (List<string> Seeks, List<string> Joins, List<object?> Rows) RunJoined(string setup, string query)
    {
        var connection = new Simulation().CreateDbConnection();
        connection.Open();
        Exec(connection, setup);

        IndexSeekDiagnostics.Sink = [];
        JoinDiagnostics.Sink = [];
        try
        {
            return (IndexSeekDiagnostics.Sink, JoinDiagnostics.Sink, ReadRows(connection, query));
        }
        finally
        {
            IndexSeekDiagnostics.Sink = null;
            JoinDiagnostics.Sink = null;
        }
    }

    // ---- the mutation path takes the same union (no lock wrapper: an UPDATE /
    // DELETE X-locks only what it commits, so narrowing its candidate set can't
    // change the footprint). ----

    [TestMethod]
    public void DeleteWithCrossColumnOr_SeeksItsTarget()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, UnionT);
        var trace = ExecTraced(c, "delete t where a = 1 or b = 2");
        AssertCacheResolved(trace);
        AreEqual("6,7,8", Seq(ReadRows(c, "select id from t order by id")));
    }

    [TestMethod]
    public void UpdateWithCrossColumnOr_SeeksItsTarget()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, UnionT);
        var trace = ExecTraced(c, "update t set v = v + 1 where a = 2 or c = 9");
        AssertCacheResolved(trace);
        AreEqual("100,200,300,400,500,600,701,801", Seq(ReadRows(c, "select v from t order by id")));
    }

    [TestMethod]
    public void DeleteWithNonSeekableOr_KeepsItsScan()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, UnionT);
        var trace = ExecTraced(c, "delete t where a = 1 or v = 700");
        DoesNotContain("CacheBuild", trace);
        DoesNotContain("CacheReplay", trace);
        AreEqual("2,4,6,8", Seq(ReadRows(c, "select id from t order by id")));
    }

    private const string Shared = """
        create table t (id int not null primary key, tenant int not null, deleted bit not null, orderid int null, created int null, index i_t (tenant, deleted), index i_o (orderid), index i_c (created));
        insert t select value, value % 2, 0, value / 5, value from generate_series(1, 4000);
        """;

    /// <summary>
    /// A seek goes by the index leaving far fewer rows than the longest prefix
    /// does, and by the longest prefix where the other leaves about as many or
    /// that leaves few enough.
    /// </summary>
    [TestMethod]
    [DataRow("select id from t where orderid = 9 and tenant = 1 and deleted = 0", "45,47,49", "SeekWidth(t,1)")]
    [DataRow("select id from t where orderid in (9, 10, null) and tenant = 1 and deleted = 0", "45,47,49,51,53", "SeekWidth(t,1)")]
    [DataRow("select id from t where orderid = 90000 and tenant = 1 and deleted = 0", "", "SeekWidth(t,1)")]
    [DataRow("select id from t where created between 11 and 14 and tenant = 1 and deleted = 0", "11,13", "RangeSeek(t)")]
    [DataRow("select id from t with (holdlock) where created between 11 and 14 and tenant = 1 and deleted = 0", "11,13", "Seek(t)")]
    [DataRow("select max(id) from t where created > 10 and tenant = 1 and deleted = 0", "3999", "SeekWidth(t,2)")]
    [DataRow("select id from t with (index(i_t)) where orderid = 9 and tenant = 1 and deleted = 0", "45,47,49", "SeekWidth(t,2)")]
    public void TheIndexLeavingFewestRows_IsSought(string query, string ids, string traced)
    {
        var (trace, rows) = Run(Shared, query);
        AreEqual(ids, string.Join(',', rows));
        Contains(traced, trace);
    }

    [TestMethod]
    public void ASmallBucketOfTheLongestPrefix_IsSoughtWithoutAskingTheOthers()
    {
        var (trace, rows) = Run("create table t (id int primary key, a int, b int, c int, index i_ab (a, b), index i_c (c)); insert t select value, value % 10, value % 5, value from generate_series(1, 300);", "select id from t where a = 3 and b = 3 and c = 13");
        AreEqual("13", string.Join(',', rows));
        Contains("SeekWidth(t,2)", trace);
        _ = ContainsSingle(static step => step.StartsWith("CacheBuild", StringComparison.Ordinal), trace);
    }

    /// <summary>A write finds its rows the same way.</summary>
    [TestMethod]
    [DataRow("update t set created = -1 where orderid = 9 and tenant = 1 and deleted = 0", "45,47,49")]
    [DataRow("update t set created = -1 where created between 11 and 14 and tenant = 1 and deleted = 0", "11,13")]
    public void AWriteSeeksTheIndexLeavingFewestRows(string write, string ids)
    {
        var (_, rows) = Run(Shared + write, "select id from t where created = -1 order by id");
        AreEqual(ids, string.Join(',', rows));
    }

    [TestMethod]
    public void RemovalReplayedIntoABucket_LeavesTheAddressesASeekCopiedIntact()
    {
        var c = new Simulation().CreateDbConnection();
        c.Open();
        Exec(c, "create table t (id int primary key, a int); create index ix on t(a); insert t values (1, 1), (2, 1), (3, 1), (4, 1)");
        var table = c.CurrentDatabase.Schemas["dbo"].HeapTables["t"];
        var heap = table.Heap;
        int[] ordinals = [Array.FindIndex(table.StoredColumns, column => column.Name == "a")];
        var probe = new SqlValueKey([Storage.SqlValue.FromInt32(1)]);
        var cache = HeapSeekCache.For(heap);

        List<(int Page, int Slot)> held = [];
        AreEqual(4, cache.Seek(heap, table.StoredColumns, heap, ordinals, [Storage.SqlType.Int32], probe, held));
        var before = held.ToArray();
        Exec(c, "delete t where id = 2");
        List<(int Page, int Slot)> after = [];
        AreEqual(3, cache.Seek(heap, table.StoredColumns, heap, ordinals, [Storage.SqlType.Int32], probe, after));

        // The bucket changes in place, so a seek copies its addresses out
        // while it holds the cache's gate; a reader handed the bucket itself
        // would see the removal shift a row past it.
        CollectionAssert.AreEqual(before, held.ToArray());
    }

    private const string NullableOrder = "create table t (id int primary key, v int null, g int not null, pad char(20) not null default 'x', index iv (v), index ig (g, id desc)); insert t (id, v, g) select value, nullif(value % 7000, 0), value % 100 from generate_series(1, 30000); ";

    /// <summary>
    /// An index on a nullable column gives a page of its order, NULLs among
    /// them unless the WHERE keeps none, with ties as the index has them
    /// (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select top (3) id from t where v is not null order by v", "1,7001,14001")]
    [DataRow("select top (3) id from t where v > 5000 order by v", "5001,12001,19001")]
    [DataRow("select top (3) id from t where not v is null order by v desc", "27999,20999,13999")]
    [DataRow("select top (6) id from t order by v", "7000,14000,21000,28000,1,7001")]
    [DataRow("select top (2) id from t order by v desc", "27999,20999")]
    [DataRow("select id from t order by v offset 4 rows fetch next 2 rows only", "1,7001")]
    [DataRow("select top (3) id from t order by g", "30000,29900,29800")]
    [DataRow("select top (3) id, pad from t order by g desc", "99,199,299")]
    public void PageInTheOrderOfAnIndexedColumn_ReadsTheIndex(string query, string ids)
    {
        var (trace, rows) = Run(NullableOrder, query);
        AreEqual(ids, string.Join(',', rows));
        Contains("OrderedScan(t)", trace);
    }

    /// <summary>A predicate that keeps rows holding a NULL leaves them in the answer.</summary>
    [TestMethod]
    [DataRow("select top (5) id from t where v is null or v = 1 order by v", "7000,14000,21000,28000,1")]
    [DataRow("select top (5) id from t where isnull(v, 0) < 2 order by v", "7000,14000,21000,28000,1")]
    [DataRow("select top (2) id from t where v is null order by v", "7000,14000")]
    public void PageOfAnIndexedColumn_KeepsItsNulls(string query, string ids) =>
        AreEqual(ids, string.Join(',', Run(NullableOrder, query).Rows));

    [TestMethod]
    public void PageOfAnIndexedColumn_KeepsANullEqualToAVariablesUnderAnsiNullsOff()
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        Exec(connection, NullableOrder);
        Exec(connection, "set ansi_nulls off");
        using var command = connection.CreateCommand();
        command.CommandText = "declare @v int; select top (1) id from t where v = @v order by v";
        AreEqual(7000, command.ExecuteScalar());
    }

    private const string Queue = "create table t (id int primary key, done datetime null, kind int not null, body char(100) not null default 'x', index idone (done), index ik (kind, done desc)); insert t (id, done, kind) select value, case when value % 250 = 0 then null else dateadd(minute, value, '20240101') end, value % 10 from generate_series(1, 2000); ";

    /// <summary>IS NULL seeks the index that has the column, after what the WHERE pins ahead of it (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select id from t where done is null", 1, "250,500,750,1000,1250,1500,1750,2000")]
    [DataRow("select id, body from t where done is null", 1, "250,500,750,1000,1250,1500,1750,2000")]
    [DataRow("select id from t where kind = 0 and done is null", 2, "250,500,750,1000,1250,1500,1750,2000")]
    [DataRow("select id from t where done is null and kind = 3", 2, "")]
    [DataRow("select top (3) id from t where done is null order by id", 1, "250,500,750")]
    [DataRow("select top (2) id from t where done is null order by id desc", 1, "2000,1750")]
    [DataRow("select id from t where done is null order by id offset 6 rows", 1, "1750,2000")]
    [DataRow("select id from t with (repeatableread) where done is null", 1, "250,500,750,1000,1250,1500,1750,2000")]
    [DataRow("select top (2) id from t with (updlock, readpast) where done is null order by id", 1, "250,500")]
    [DataRow("declare @k int = 0; select id from t where done is null and kind = @k and id > 1500", 2, "1750,2000")]
    public void IsNull_SeeksTheIndex(string query, int width, string ids)
    {
        var (trace, rows) = Run(Queue, query);
        AreEqual(ids, string.Join(',', rows));
        Contains($"NullSeek(t,{width})", trace);
    }

    /// <summary>
    /// A page in an index's order of rows another index finds many of is read by
    /// walking the order, few rows passed for each wanted, and of rows it finds
    /// few of by seeking and sorting them, as real chooses (probed 2026-12-29
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select top (1) id from t where fifth = 3 order by d desc", true, "4998")]
    [DataRow("select top (1) id from t where fifth = 3 and d < '20200102' order by d desc", true, "1438")]
    [DataRow("select top (30) id from t where fifth = 3 order by d desc", false, null)]
    [DataRow("select top (1) id from t where rare = 3 order by d desc", false, "4003")]
    [DataRow("select top (1) id from t where rare = 4000 order by d", false, "")]
    [DataRow("select top (1) id from t where fifth = 3 and note = 'x' order by d desc", false, "4998")]
    [DataRow("select id from t where fifth = 3 order by d desc", false, null)]
    public void APageOfManyRows_WalksItsOrder(string query, bool walks, string? expected)
    {
        var (trace, rows) = Run("create table t (id int not null primary key, fifth int not null, rare int not null, d datetime2 not null, note char(20) not null default 'x', index i5 (fifth), index ir (rare), index idd (d)); insert t (id, fifth, rare, d) select value, value % 5, value % 1000, dateadd(minute, value, '20200101') from generate_series(1, 5000)", query);
        AreEqual(walks, trace.Contains("OrderedScan(t)"), string.Join(' ', trace));
        if (expected is not null)
            AreEqual(expected, string.Join(',', rows));
    }

    /// <summary>
    /// An IN over a large table's column asks its index of each of a few rows,
    /// and lists the column for many, for one it lacks that holds a NULL, and where no
    /// index is sorted as the two compare.
    /// </summary>
    [TestMethod]
    [DataRow("select id from t where id in (5, 6, 1998) and id not in (select k from u)", 3, "5,1998")]
    [DataRow("select id from t where id = 6 and id in (select k from u)", 1, "6")]
    [DataRow("select id from t where id in (6, 12) and id not in (select k from u where v = 0)", 2, "6")]
    [DataRow("select case when 6 in (select k from u) then 1 else 0 end", 1, "1")]
    [DataRow("select id from t where id = 6 and cast(id as bigint) in (select k from u)", 1, "6")]
    [DataRow("select count(*) from t where id + 0 in (select k from u)", 128, "999")]
    [DataRow("select id from t where id = 6 and id not in (select n from u)", 1, "")]
    [DataRow("select id from t where id = 9 and id not in (select n from u)", 2, "")]
    [DataRow("select id from t where id = 9 and id in (select n from u)", 1, "")]
    [DataRow("select id from t where id = 6 and '6' in (select c from u)", 1, "6")]
    [DataRow("select id from t where id = 6 and 6 in (select c from u)", 0, "6")]
    public void AnInOverALargeTable_AsksEachRow(string query, int asked, string expected)
    {
        var (trace, rows) = Run(Queue + "create table u (k int not null, n int null, v int not null, c varchar(9) not null, index ik (k), index inn (n), index ic (c)); insert u select value * 2, nullif(value, 9), value % 6, cast(value * 2 as varchar(9)) from generate_series(1, 3000); delete u where k = 1998", query);
        AreEqual(expected, string.Join(',', rows));
        HasCount(asked, trace.FindAll(static step => step == "Seek(u)"), string.Join(' ', trace));
    }

    /// <summary>
    /// The rows a subquery names are sought beside a condition that names many,
    /// as one side of an OR, and where there are none, as in real's plans
    /// (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exists (select 1 from s where s.k = t.id) and id < 100000", "5,77")]
    [DataRow("exists (select 1 from s where s.k = t.id) and kind < 100", "5,77")]
    [DataRow("exists (select 1 from s where s.k = t.id and s.v = 9)", "")]
    [DataRow("id in (select k from s where v = 9)", "")]
    [DataRow("id = 900 or id in (select k from s)", "5,77,900")]
    [DataRow("id = 900 or id in (select k from s where v = 9)", "900")]
    [DataRow("id = 900 or exists (select 1 from s where s.k = t.id)", "5,77,900")]
    [DataRow("id in (select k + 1 from s) or id in (select k from s where v = 2)", "6,77,78")]
    [DataRow("(id = 900 and kind = 0) or (id in (select k from s) and kind = 7)", "77,900")]
    public void ASubquerysRows_AreSought(string where, string expected)
    {
        var (trace, rows) = Run(Queue + "create table s (k int not null, v int not null); insert s values (5, 1), (77, 2)", $"select id from t where {where}");
        AreEqual(expected, string.Join(',', rows));
        Contains("Seek(t)", trace, string.Join(' ', trace));
        DoesNotContain("Scan(t)", trace, string.Join(' ', trace));
    }

    /// <summary>
    /// A cursor lists the rows its WHERE seeks, once for as long as no other
    /// comes to them, whatever is written elsewhere in the table.
    /// </summary>
    [TestMethod]
    [DataRow("", "kind = 1 and id < 100", "set @n += 0", "CursorSeek(t,99)", 1)]
    [DataRow("fast_forward", "kind = 1 and id < 100", "update t set body = 'y' where id = @i", "CursorSeek(t,99)", 1)]
    [DataRow("", "id between 10 and 30", "update t set kind = 9 where current of c", "CursorSeek(t,21)", 1)]
    [DataRow("dynamic", "id between 10 and 30", "insert t (id, done, kind) values (5000 + @i, null, 1)", "CursorSeek(t,21)", 1)]
    [DataRow("", "id between 10 and 30", "delete t where id = @i + 1000", "CursorSeek(t,21)", 1)]
    [DataRow("keyset", "id between 10 and 30", "set @n += 0", "CursorSeek(t,21)", 1)]
    [DataRow("", "kind + 0 = 1", "set @n += 0", null, 0)]
    public void Cursor_ListsWhatItsWhereSeeks(string kind, string where, string body, string? seek, int times)
    {
        var loop = $"set nocount on; declare @i int, @n int = 0; declare c cursor local {kind} for select id from t where {where}; open c; fetch c into @i; while @@fetch_status = 0 begin {body}; set @n += 1; fetch c into @i end; select @n - (select count(*) from t where {where})";
        var (trace, rows) = Run(Queue, loop);
        AreEqual(0, rows[0]);
        var seeks = trace.FindAll(static step => step.StartsWith("CursorSeek", StringComparison.Ordinal));
        HasCount(times, seeks, string.Join(' ', trace));
        AreEqual(seek, seeks.FirstOrDefault());
    }

    /// <summary>Where the NULLs aren't the table's to seek, or are most of it, the read scans.</summary>
    [TestMethod]
    [DataRow("select count(*) from t a left join t b on b.id = a.id + 5000 where b.done is null", "2000")]
    [DataRow("select count(*) from t a left join t b on b.id = a.id and b.done is null where b.id is null", "1992")]
    [DataRow("select count(*) from t where done is null or id = 7", "9")]
    [DataRow("select count(*) from t where done is not null and kind = 0", "192")]
    [DataRow("select count(*) from t with (serializable) where done is null", "8")]
    [DataRow("select count(*) from t where not (done is null)", "1992")]
    [DataRow("update t set done = null where id > 100; select count(body) from t where done is null", "1900")]
    public void IsNull_ElsewhereThanTheIndex_IsAnsweredByAScan(string query, string expected)
    {
        var (trace, rows) = Run(Queue, query);
        AreEqual(expected, string.Join(',', rows));
        IsFalse(trace.Exists(static step => step.StartsWith("NullSeek", StringComparison.Ordinal)), string.Join(' ', trace));
    }

    /// <summary>A join's IS NULL seeks a source no outer join fills with NULLs, and a filled one is left to the join (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select a.id from t a join t b on b.id = a.id + 1 where a.done is null", true, "250,500,750,1000,1250,1500,1750")]
    [DataRow("select a.id from t a left join t b on b.id = a.id + 1 where a.done is null", true, "250,500,750,1000,1250,1500,1750,2000")]
    [DataRow("select a.id from t a cross apply (select b.id from t b where b.id = a.id + 1) x where a.done is null and a.id < 600", true, "250,500")]
    [DataRow("select a.id from t a where a.done is null and not exists (select * from t b where b.id = a.id + 1)", true, "2000")]
    [DataRow("select a.id from t a left join t b on b.id = a.id + 1990 where b.done is null and a.id between 8 and 12", false, "10,11,12")]
    [DataRow("select count(*) from t a right join t b on b.id = a.id + 1990 where a.done is null", false, "1990")]
    [DataRow("select count(*) from t a full join t b on b.id = a.id + 1990 where a.done is null", false, "1998")]
    [DataRow("select count(*) from t a outer apply (select b.done from t b where b.id = a.id + 1990) x where x.done is null", false, "1991")]
    public void IsNull_InAJoin(string query, bool seeks, string expected)
    {
        var (trace, rows) = Run(Queue, query);
        AreEqual(expected, string.Join(',', rows));
        AreEqual(seeks, trace.Exists(static step => step.StartsWith("NullSeek", StringComparison.Ordinal)), string.Join(' ', trace));
    }

    [TestMethod]
    [DataRow("update t set kind = 77 where done is null", 8)]
    [DataRow("update t set done = '20250101' where done is null and kind = 0", 8)]
    [DataRow("update top (3) t set done = '20250101' where done is null", 3)]
    [DataRow("delete t where done is null", 8)]
    [DataRow("update a set done = '20250101' from t a join t b on b.id = a.id - 1 where a.done is null", 8)]
    [DataRow("delete a from t a left join t b on b.id = a.id + 1 where a.done is null and b.id is null", 1)]
    [DataRow("delete t where done is null and id < 600", 2)]
    [DataRow("merge t using (values (0)) s (k) on t.kind = s.k and t.done is null when matched then update set done = '20250101';", 8)]
    public void IsNull_FindsAWritesRows(string write, int affected)
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        Exec(connection, Queue);
        using var command = connection.CreateCommand();
        command.CommandText = write;
        AreEqual(affected, command.ExecuteNonQuery());
        command.CommandText = write;
        AreEqual(write.StartsWith("update t set kind", StringComparison.Ordinal) ? 8 : write.Contains("top") ? 3 : 0, command.ExecuteNonQuery());
        command.CommandText = "select count(*) from t with (index(1)) where done is null";
        var left = command.ExecuteScalar();
        command.CommandText = "select count(*) from t where done is null";
        AreEqual(left, command.ExecuteScalar());
    }
}
