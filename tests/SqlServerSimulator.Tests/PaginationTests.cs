using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for SQL Server's <c>OFFSET ... ROWS [FETCH NEXT|FIRST n
/// ROWS|ROW ONLY]</c> pagination clause: syntactic synonyms, required-ORDER-BY,
/// negative/non-positive errors (Msg 10742 / 10744 with verbatim typos),
/// TOP/OFFSET mutual exclusion (Msg 10741), and integration with WHERE / GROUP BY /
/// derived tables / set-op chains.
/// </summary>
[TestClass]
public sealed class PaginationTests
{
    private static List<int> ReadInts(DbCommand command)
    {
        using var reader = command.ExecuteReader();
        var values = new List<int>();
        while (reader.Read())
            values.Add(reader.GetInt32(0));
        return values;
    }

    private static Simulation SeededFiveRows()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int);
            insert t values (1), (2), (3), (4), (5)
            """);
        return simulation;
    }

    [TestMethod]
    public void OffsetZero_ReturnsAllRows()
        => CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 },
            ReadInts(SeededFiveRows().CreateCommand("select id from t order by id offset 0 rows")));

    [TestMethod]
    public void OffsetTwo_SkipsFirstTwo()
        => CollectionAssert.AreEqual(new[] { 3, 4, 5 },
            ReadInts(SeededFiveRows().CreateCommand("select id from t order by id offset 2 rows")));

    [TestMethod]
    public void OffsetFetchNext_LimitsAfterSkip()
        => CollectionAssert.AreEqual(new[] { 2, 3 },
            ReadInts(SeededFiveRows().CreateCommand("select id from t order by id offset 1 rows fetch next 2 rows only")));

    [TestMethod]
    public void FetchFirst_IsSynonymForFetchNext()
        => CollectionAssert.AreEqual(new[] { 1, 2, 3 },
            ReadInts(SeededFiveRows().CreateCommand("select id from t order by id offset 0 rows fetch first 3 rows only")));

    [TestMethod]
    public void RowSingular_EquivalentToRowsPlural()
        => CollectionAssert.AreEqual(new[] { 2 },
            ReadInts(SeededFiveRows().CreateCommand("select id from t order by id offset 1 row fetch next 1 row only")));

    [TestMethod]
    public void OffsetLargerThanResult_ReturnsEmpty()
        => IsEmpty(ReadInts(SeededFiveRows().CreateCommand("select id from t order by id offset 99 rows")));

    [TestMethod]
    public void FetchLargerThanRemaining_ReturnsRemainder()
        => CollectionAssert.AreEqual(new[] { 4, 5 },
            ReadInts(SeededFiveRows().CreateCommand("select id from t order by id offset 3 rows fetch next 99 rows only")));

    [TestMethod]
    public void NegativeOffset_RaisesMsg10742()
        => SeededFiveRows().AssertSqlError("select id from t order by id offset -1 rows", 10742,
            "The offset specified in a OFFSET clause may not be negative.");

    [TestMethod]
    public void FetchZero_RaisesMsg10744()
        => SeededFiveRows().AssertSqlError("select id from t order by id offset 0 rows fetch next 0 rows only", 10744,
            "The number of rows provided for a FETCH clause must be greater then zero.");

    [TestMethod]
    public void NegativeFetch_RaisesMsg10744()
        => _ = SeededFiveRows().AssertSqlError("select id from t order by id offset 0 rows fetch next -1 rows only", 10744);

    /// <summary>
    /// What real refuses of the counts a query's variables hold, and in which
    /// order, which a literal's don't show (probed 2027-01-01 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("@zero", "@zero", 10744)]
    [DataRow("@one", "@zero", 10744)]
    [DataRow("1", "@negative", 10744)]
    [DataRow("@negative", "@zero", 10744)]
    [DataRow("@negative", "@one", 10742)]
    [DataRow("@negative", "@null", 1014)]
    [DataRow("@null", "@null", 1014)]
    [DataRow("@null", "@negative", 10743)]
    [DataRow("0", "@negative", 127)]
    [DataRow("0", "@null", 1014)]
    public void CountsReadRunning_AreJudgedInRealsOrder(string offset, string fetch, int number)
    {
        var error = SeededFiveRows().AssertSqlError($"declare @zero int = 0, @one int = 1, @negative int = -1, @null int;\nselect id\nfrom t\norder by id\noffset {offset} rows\nfetch next {fetch} rows only", number);
        AreEqual(2, error.LineNumber);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("1 - 1")]
    [DataRow("cast(0 as int)")]
    public void FetchOfAZeroVariable_BehindAWrittenZeroOffset_IsATopOfZero(string offset)
        => IsEmpty(ReadInts(SeededFiveRows().CreateCommand($"declare @n int = 0; select id from t order by id offset {offset} rows fetch next @n rows only")));

    /// <summary>
    /// A count is read as its query starts, so one no row reaches never is
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select (select top (@n) id from t) from e", 0)]
    [DataRow("select id from e where exists (select top (@n) id from t)", 0)]
    [DataRow("select id from t where id = 9 and id in (select top (@n) id from t)", 0)]
    [DataRow("select case when id > 9 then (select top (@n) id from t) end from t", 5)]
    [DataRow("select case when id > 9 then (select id from t order by id offset @n rows) end from t", 5)]
    [DataRow("select case when id > 9 then (select top (@n) 1) end from t", 5)]
    public void CountOfASubqueryNoRowReaches_IsNeverRead(string query, int rows)
    {
        var simulation = SeededFiveRows();
        _ = simulation.ExecuteNonQuery("create table e (id int)");
        using var reader = simulation.ExecuteReader($"declare @n int = -1; {query}");
        HasCount(rows, reader.EnumerateRecords().ToList());
    }

    /// <summary>
    /// Only a negative TOP leaves the transaction open; any other count
    /// refused as the query runs ends it, or dooms it when caught (probed
    /// 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select top (@negative) id from t", 127, false)]
    [DataRow("select top (@null) id from t", 1014, true)]
    [DataRow("select top (@negative) percent id from t", 1031, true)]
    [DataRow("update top (@null) t set id = 1", 1014, true)]
    [DataRow("select id from t order by id offset @negative rows", 10742, true)]
    [DataRow("select id from t order by id offset @null rows", 10743, true)]
    [DataRow("select id from t order by id offset @one rows fetch next @negative rows only", 10744, true)]
    public void CountRefusedRunning_EndsTheTransaction(string query, int number, bool ends)
    {
        const string declared = "declare @one int = 1, @negative int = -1, @null int; ";
        using var connection = SeededFiveRows().CreateOpenConnection();
        var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand($"{declared}begin tran; {query}").ExecuteNonQuery());
        AreEqual(number, error.Number);
        AreEqual(ends ? 0 : 1, connection.CreateCommand("select @@trancount").ExecuteScalar());
        _ = connection.CreateCommand("if @@trancount > 0 rollback").ExecuteNonQuery();
        using var reader = connection.CreateCommand($"{declared}declare @state int; begin tran; begin try {query} end try begin catch set @state = xact_state() end catch; rollback; select -99, @state").ExecuteReader();
        do
        {
            if (reader.Read())
            {
                AreEqual(-99, reader.GetInt32(0));
                AreEqual(ends ? -1 : 1, reader.GetInt32(1));
                return;
            }
        } while (reader.NextResult());
        Fail("No state was read.");
    }

    /// <summary>
    /// A negative TOP's error is followed by Msg 3621 where it ends a write, at
    /// line 1 and of no module, from a called procedure or batch too (probed
    /// 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec p -1", "127 p 3,3621  1")]
    [DataRow("exec ('declare @n int = -1;\ndelete top (@n) t')", "127  2,3621  1")]
    [DataRow("exec ('declare @n int = -1;\nselect top (@n) id from t')", "127  2")]
    [DataRow("insert u values (1)", "127 tr 2")]
    public void NegativeTopOfANestedWrite_IsFollowedByItsTermination(string batch, string expected)
    {
        var simulation = SeededFiveRows();
        simulation.ExecuteBatches("create procedure p @n int as\n\nupdate top (@n) t set id = 1", "create table u (id int)", "create trigger tr on u after insert as declare @n int = -1;\ndelete top (@n) t");
        AreEqual(expected, string.Join(",", simulation.AssertSqlError(batch, 127).Errors.Select(static error => $"{error.Number} {error.Procedure} {error.LineNumber}")));
    }

    [TestMethod]
    public void FetchWithoutOffset_RaisesMsg153()
        => SeededFiveRows().AssertSqlError("select id from t order by id fetch next 2 rows only", 153,
            "Invalid usage of the option next in the FETCH statement.");

    [TestMethod]
    public void TopWithOffset_RaisesMsg10741()
        => SeededFiveRows().AssertSqlError("select top 2 id from t order by id offset 1 rows fetch next 2 rows only", 10741,
            "A TOP can not be used in the same query or sub-query as a OFFSET.");

    [TestMethod]
    public void TopWithOffsetOnly_AlsoRaisesMsg10741()
        => _ = SeededFiveRows().AssertSqlError("select top 2 id from t order by id offset 1 rows", 10741);

    [TestMethod]
    public void OffsetFetch_AcceptsArithmeticExpression()
        => CollectionAssert.AreEqual(new[] { 3, 4 },
            ReadInts(SeededFiveRows().CreateCommand("select id from t order by id offset 1+1 rows fetch next 1+1 rows only")));

    [TestMethod]
    public void OffsetFetch_AcceptsParameters()
    {
        using var connection = SeededFiveRows().CreateOpenConnection();
        using var command = connection.CreateCommand("select id from t order by id offset @skip rows fetch next @take rows only");
        var skip = command.CreateParameter();
        skip.ParameterName = "@skip";
        skip.Value = 2;
        _ = command.Parameters.Add(skip);
        var take = command.CreateParameter();
        take.ParameterName = "@take";
        take.Value = 2;
        _ = command.Parameters.Add(take);

        var values = new List<int>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            values.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 3, 4 }, values);
    }

    [TestMethod]
    public void OffsetFetch_AppliesAfterOrderByDescending()
        => CollectionAssert.AreEqual(new[] { 4, 3 },
            ReadInts(SeededFiveRows().CreateCommand("select id from t order by id desc offset 1 rows fetch next 2 rows only")));

    [TestMethod]
    public void OffsetFetch_AppliesAfterWhere()
        => CollectionAssert.AreEqual(new[] { 3, 4 },
            ReadInts(SeededFiveRows().CreateCommand("select id from t where id >= 2 order by id offset 1 rows fetch next 2 rows only")));

    [TestMethod]
    public void TablelessSelect_OffsetZero_ReturnsRow()
        => CollectionAssert.AreEqual(new[] { 1 },
            ReadInts(new Simulation().CreateCommand("select 1 order by 1 offset 0 rows fetch next 1 rows only")));

    [TestMethod]
    public void TablelessSelect_OffsetOne_ReturnsEmpty()
        => IsEmpty(ReadInts(new Simulation().CreateCommand("select 1 order by 1 offset 1 rows")));

    [TestMethod]
    public void OffsetFetch_InsideDerivedTable()
        => CollectionAssert.AreEqual(new[] { 2, 3 },
            ReadInts(SeededFiveRows().CreateCommand(
                "select v.id from (select id from t order by id offset 1 rows fetch next 2 rows only) v")));

    [TestMethod]
    public void OffsetFetch_OverGroupedAggregate()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table g (k int, v int);
            insert g values (1, 10), (1, 20), (2, 30), (3, 40), (4, 50)
            """);

        CollectionAssert.AreEqual(new[] { 2, 3 },
            ReadInts(simulation.CreateCommand("select k from g group by k order by k offset 1 rows fetch next 2 rows only")));
    }

    // (1..5) UNION (3..6) deduped → {1..6}; ORDER BY v OFFSET 2 FETCH NEXT 2 → {3,4}.
    [TestMethod]
    public void TopLevelOffsetFetch_AppliesToSetOpResult()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table left_t (v int);
            create table right_t (v int);
            insert left_t values (1), (2), (3), (4), (5);
            insert right_t values (3), (4), (5), (6)
            """);

        using var connection = simulation.CreateOpenConnection();
        CollectionAssert.AreEqual(new[] { 3, 4 },
            ReadInts(connection.CreateCommand(
                "select v from left_t union select v from right_t order by v offset 2 rows fetch next 2 rows only")));
    }

    [TestMethod]
    public void PerBranchOffset_RejectedAsPerBranchOrderBy()
    {
        // OFFSET requires ORDER BY; per-branch ORDER BY before set-op already raises Msg 156.
        _ = new Simulation().AssertSqlError(
        "select 1 as v order by v offset 0 rows fetch next 1 rows only union select 2", 156);
    }

    private static Simulation SeededKeyed()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table k (id int not null primary key, v int not null); insert k select value, value from generate_series(1, 50)");
        return simulation;
    }

    /// <summary>
    /// The rows an OFFSET skips are never projected: real evaluates the select
    /// list above its Top, so an expression that would raise on a skipped row
    /// doesn't, where one on a returned row still does (probed 2026-09-30
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select id, 1 / (id - 5) from k order by id offset 10 rows fetch next 3 rows only", new[] { 11, 12, 13 })]
    [DataRow("select id, 1 / (v - 5) from k where v > 0 order by id offset 10 rows fetch next 3 rows only", new[] { 11, 12, 13 })]
    [DataRow("select id, 1 / (id - 45) from k order by id desc offset 10 rows fetch next 3 rows only", new[] { 40, 39, 38 })]
    public void OffsetOverAnIndexOrder_NeverProjectsTheSkippedRows(string query, int[] expected)
        => CollectionAssert.AreEqual(expected, ReadInts(SeededKeyed().CreateCommand(query)));

    [TestMethod]
    public void OffsetOverAnIndexOrder_ProjectsTheRowsItReturns()
        => SeededKeyed().AssertSqlError("select id, 1 / (id - 5) from k order by id desc offset 44 rows fetch next 3 rows only", 8134);

    /// <summary>
    /// A deep page over an index order passes the skipped rows over without
    /// reading them, off a key order kept between writes; each page must
    /// still see every write made since the last.
    /// </summary>
    [TestMethod]
    public void OffsetOverAnIndexOrder_FollowsWritesBetweenPages()
    {
        var simulation = SeededKeyed();
        const string page = "select id from k order by id offset 40 rows fetch next 3 rows only";
        CollectionAssert.AreEqual(new[] { 41, 42, 43 }, ReadInts(simulation.CreateCommand(page)));
        _ = simulation.ExecuteNonQuery("delete k where id in (2, 42)");
        CollectionAssert.AreEqual(new[] { 43, 44, 45 }, ReadInts(simulation.CreateCommand(page)));
        _ = simulation.ExecuteNonQuery("insert k values (0, 0), (-1, -1)");
        CollectionAssert.AreEqual(new[] { 40, 41, 43 }, ReadInts(simulation.CreateCommand(page)));
        _ = simulation.ExecuteNonQuery("update k set id = id + 100 where id = 1");
        CollectionAssert.AreEqual(new[] { 41, 43, 44 }, ReadInts(simulation.CreateCommand(page)));
        CollectionAssert.AreEqual(new[] { 101, 50 }, ReadInts(simulation.CreateCommand("select id from k order by id desc offset 0 rows fetch next 2 rows only")));
    }

    [TestMethod]
    public void OffsetOverAnIndexOrder_PastTheEnd_ReturnsNothing()
        => IsEmpty(ReadInts(SeededKeyed().CreateCommand("select id from k order by id offset 50 rows fetch next 3 rows only")));
}
