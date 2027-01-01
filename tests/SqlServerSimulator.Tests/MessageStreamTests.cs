using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Where informational messages land relative to a batch's results and
/// errors, and which of them real follows with Msg 3621 or Msg 8153. Every
/// shape here was probed through SqlClient 7 against SQL Server 2025
/// (2026-09-23): each message fires its own <c>InfoMessage</c> event as the
/// reader reaches it, while an error carries the messages its stretch of the
/// batch sent — the whole batch for <c>ExecuteNonQuery</c>, up to the next
/// result set for <c>ExecuteReader</c>, nothing for <c>NextResult</c>.
/// </summary>
[TestClass]
public sealed class MessageStreamTests
{
    private const string Terminated = "The statement has been terminated.";
    private const string NullEliminated = "Warning: Null value is eliminated by an aggregate or other SET operation.";

    private static (SimulatedDbConnection Connection, List<string> Log) Open(string setup = "create table t (a int primary key); insert t values (1)")
    {
        var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = setup;
            _ = command.ExecuteNonQuery();
        }
        var log = new List<string>();
        connection.InfoMessage += (_, e) => log.AddRange(e.Errors.Select(static error => $"event {error.Number}: {error.Message}"));
        return (connection, log);
    }

    private static SimulatedSqlException NonQueryError(SimulatedDbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Throws<SimulatedSqlException>(() => command.ExecuteNonQuery());
    }

    private static string[] Numbers(SimulatedSqlException ex) =>
        [.. ex.Errors.Select(e => $"{e.Number}: {e.Message}")];

    [TestMethod]
    public void Reader_FiresEachMessageWhereTheReaderReachesIt()
    {
        var (connection, log) = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "print 'a'; print 'b'; select 1; print 'c'; select 2; print 'd'";
        using (var reader = command.ExecuteReader())
        {
            log.Add("returned");
            while (reader.Read())
                log.Add("row");
            _ = reader.NextResult();
            log.Add("second");
            IsFalse(reader.NextResult());
        }
        CollectionAssert.AreEqual(
            new[] { "event 0: a", "event 0: b", "returned", "row", "event 0: c", "second", "event 0: d" },
            log);
    }

    [TestMethod]
    public void RowWritingError_IsFollowedByMsg3621()
    {
        var (connection, _) = Open();
        var ex = NonQueryError(connection, "insert t values (1)");
        AreEqual(2627, ex.Number);
        HasCount(2, ex.Errors);
        AreEqual(3621, ex.Errors[1].Number);
        AreEqual<byte>(0, ex.Errors[1].Class);
        AreEqual<byte>(0, ex.Errors[1].State);
        AreEqual(ex.Errors[0].Message + Environment.NewLine + Terminated, ex.Message);
    }

    /// <summary>
    /// Only an execution error of a statement that writes rows is followed by
    /// Msg 3621 — not a compilation error, a SELECT's error, an error that ends
    /// the batch, or one a TRY / CATCH handles.
    /// </summary>
    [TestMethod]
    [DataRow("insert t values (1/0)", true)]
    [DataRow("update t set a = a + 2147483647", true)]
    [DataRow("delete t where 1/0 = 1", true)]
    [DataRow("select * into u from t where 1/0 = 1", true)]
    [DataRow("create table n (a tinyint); insert n values (300)", true)]
    [DataRow("create table c (a int check (a > 5)); insert c values (1)", true)]
    [DataRow("create table d (a date); insert d values (1)", false)]
    [DataRow("select 1/0", false)]
    [DataRow("set xact_abort on; insert t values (1)", false)]
    [DataRow("insert t values ('x')", false)]
    public void Msg3621FollowsOnlyARowWritingExecutionError(string sql, bool terminated)
    {
        var (connection, _) = Open();
        var ex = NonQueryError(connection, sql);
        AreEqual(terminated, ex.Errors.Any(e => e.Number == 3621), string.Join(" | ", Numbers(ex)));
    }

    [TestMethod]
    public void CaughtError_SendsNoMsg3621()
    {
        var (connection, log) = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "begin try insert t values (1) end try begin catch print 'caught' end catch";
        _ = command.ExecuteNonQuery();
        CollectionAssert.AreEqual(new[] { "event 0: caught" }, log);
    }

    [TestMethod]
    public void AlterColumnDataError_IsFollowedByMsg3621()
    {
        var (connection, _) = Open("create table n (a int); insert n values (300)");
        var ex = NonQueryError(connection, "alter table n alter column a tinyint");
        CollectionAssert.AreEqual(new[] { 220, 3621 }, ex.Errors.Select(e => e.Number).ToArray());
    }

    /// <summary>
    /// <c>ExecuteNonQuery</c> reads the whole batch: every error comes first,
    /// then every message the batch sent, in order — the PRINT ahead of the
    /// first error included.
    /// </summary>
    [TestMethod]
    public void NonQuery_ErrorsThenMessages()
    {
        var (connection, log) = Open();
        var ex = NonQueryError(connection, "print 'p'; insert t values (1); print 'a'; insert t values (1); print 'b'");
        CollectionAssert.AreEqual(
            new[] { 2627, 2627, 0, 3621, 0, 3621, 0 },
            ex.Errors.Select(e => e.Number).ToArray());
        CollectionAssert.AreEqual(
            new[] { "p", Terminated, "a", Terminated, "b" },
            ex.Errors.Skip(2).Select(e => e.Message).ToArray());
        IsEmpty(log);
    }

    /// <summary>
    /// <c>ExecuteReader</c> reads to the first result set: messages ahead of
    /// its error fire as events, and the error carries the ones after it.
    /// </summary>
    [TestMethod]
    public void ExecuteReader_ErrorCarriesTheMessagesAfterIt()
    {
        var (connection, log) = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "print 'p'; insert t values (1); print 'after'";
        var ex = Throws<SimulatedSqlException>(command.ExecuteReader);
        CollectionAssert.AreEqual(new[] { 2627, 3621, 0 }, ex.Errors.Select(e => e.Number).ToArray());
        AreEqual("after", ex.Errors[2].Message);
        CollectionAssert.AreEqual(new[] { "event 0: p" }, log);
    }

    /// <summary>
    /// <c>NextResult</c> throws the error alone; the Msg 3621 after it, and any
    /// message that follows, fire as events on the next advance.
    /// </summary>
    [TestMethod]
    public void NextResult_ThrowsTheErrorAlone()
    {
        var (connection, log) = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "select 0; insert t values (1); print 'a'; select 1";
        using var reader = command.ExecuteReader();
        var ex = Throws<SimulatedSqlException>(() => reader.NextResult());
        HasCount(1, ex.Errors);
        AreEqual(2627, ex.Number);
        IsEmpty(log);
        IsTrue(reader.NextResult());
        CollectionAssert.AreEqual(new[] { "event 3621: " + Terminated, "event 0: a" }, log);
    }

    [TestMethod]
    [DataRow("use master; use master", 5701, "Changed database context to 'master'.")]
    [DataRow("set language british", 5703, "Changed language setting to British.")]
    [DataRow("set language english", 5703, "Changed language setting to us_english.")]
    public void SessionChanges_AreAnnounced(string sql, int number, string message)
    {
        var (connection, log) = Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        _ = command.ExecuteNonQuery();
        AreEqual($"event {number}: {message}", log[0]);
        IsTrue(log.All(entry => entry == log[0]));
    }

    /// <summary>
    /// A sequence whose cache — 50 values by default — is longer than the
    /// values it has left warns from the <c>CREATE</c> or <c>ALTER</c> that
    /// leaves it so, never from a draw; <c>NO CACHE</c> never warns (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create sequence s as tinyint start with 250", true)]
    [DataRow("create sequence s as int start with 1 increment by -1 minvalue -20", true)]
    [DataRow("create sequence s as tinyint start with 200", false)]
    [DataRow("create sequence s as int start with 1 maxvalue 100 cache 60", false)]
    [DataRow("create sequence s as tinyint start with 250 no cache", false)]
    [DataRow("create sequence s as tinyint start with 100 no cache; alter sequence s cache 200", true)]
    [DataRow("create sequence s as tinyint start with 100; alter sequence s restart with 250", true)]
    public void SequenceShortOfItsCache_WarnsFromItsDefinition(string create, bool warns)
    {
        var (connection, log) = Open("select 1");
        using var command = connection.CreateCommand();
        command.CommandText = create + "; select next value for s; select next value for s";
        using (var reader = command.ExecuteReader())
        {
            log.Add("returned");
            while (reader.NextResult())
            {
            }
        }
        var expected = warns
            ? new[] { "event 11729: The sequence object 's' cache size is greater than the number of available values.", "returned" }
            : ["returned"];
        CollectionAssert.AreEqual(expected, log);
    }

    /// <summary>
    /// An <c>IF</c> condition's warning comes ahead of the branch it chose.
    /// </summary>
    [TestMethod]
    public void NullEliminatedInAnIfCondition_WarnsBeforeTheBranch()
    {
        var (connection, log) = Open("create table g (x int, y int); insert g values (1, null)");
        using var command = connection.CreateCommand();
        command.CommandText = "if (select sum(y) from g) is null print 'n'";
        _ = command.ExecuteNonQuery();
        CollectionAssert.AreEqual(new[] { "event 8153: " + NullEliminated, "event 0: n" }, log);
    }

    [TestMethod]
    public void NullEliminatedByAnAggregate_WarnsAfterTheRows()
    {
        var (connection, log) = Open("create table g (x int, y int); insert g values (1, null), (2, 3)");
        using var command = connection.CreateCommand();
        command.CommandText = "select x, sum(y), max(y) from g group by x; print 'next'";
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
                log.Add("row");
            IsFalse(reader.NextResult());
        }
        CollectionAssert.AreEqual(new[] { "row", "row", "event 8153: " + NullEliminated, "event 0: next" }, log);
    }

    /// <summary>
    /// No warning where no aggregate skipped a NULL, where the aggregate
    /// doesn't warn (<c>COUNT(*)</c>, <c>STRING_AGG</c>), or with
    /// <c>ANSI_WARNINGS</c> off; a window aggregate and a scalar subquery's
    /// aggregate do warn.
    /// </summary>
    [TestMethod]
    [DataRow("select sum(y) from g where y is not null", false)]
    [DataRow("select count(*) from g", false)]
    [DataRow("select string_agg(cast(y as varchar(5)), ',') from g", false)]
    [DataRow("set ansi_warnings off; select sum(y) from g", false)]
    [DataRow("select count(y) from g", true)]
    [DataRow("select sum(y) over () from g", true)]
    [DataRow("select (select avg(y) from g)", true)]
    [DataRow("declare @s int; select @s = min(y) from g", true)]
    [DataRow("select 1 where exists (select sum(y) from g)", false)]
    [DataRow("select * from g pivot (sum(y) for x in ([1], [2], [3])) p", false)]
    public void NullEliminatedWarning(string sql, bool warns)
    {
        var (connection, log) = Open("create table g (x int, y int); insert g values (1, null), (2, 3)");
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        _ = command.ExecuteNonQuery();
        AreEqual(warns ? 1 : 0, log.Count(entry => entry.StartsWith("event 8153", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A view's or inline function's body is part of the query reading it, and
    /// so is an inlined scalar function's, so their aggregates warn too; a
    /// column nothing reads doesn't, nor a body run as a call of its own, nor a
    /// function an assignment calls (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select * from v", true)]
    [DataRow("select * from w where s > 0", true)]
    [DataRow("select * from f(1)", true)]
    [DataRow("declare @s int; select @s = s from v", true)]
    [DataRow("insert g select x, s from v", true)]
    [DataRow("exec p", true)]
    [DataRow("select dbo.s(1)", true)]
    [DataRow("select * from u", true)]
    [DataRow("select x from g where x = dbo.s(1)", true)]
    [DataRow("select * from f(1) where x = 2", false)]
    [DataRow("select x from g order by dbo.s(1), x", false)]
    [DataRow("insert k values (1)", false)]
    [DataRow("select * from k", false)]
    [DataRow("select x from v", false)]
    [DataRow("select count(*) from v", false)]
    [DataRow("select * from m(1)", false)]
    [DataRow("select dbo.c(1)", false)]
    [DataRow("declare @s int = dbo.s(1)", false)]
    [DataRow("declare @s int; set @s = dbo.s(1)", false)]
    [DataRow("declare @s int; select @s = dbo.s(1)", false)]
    [DataRow("set ansi_warnings off; select * from v", false)]
    public void NullEliminatedInABody_WarnsTheReader(string sql, bool warns)
    {
        var (connection, log) = Open("create table g (x int, y int); insert g values (1, null), (1, 2), (2, 3)");
        foreach (var module in (ReadOnlySpan<string>)[
            "create view v as select x, sum(y) s from g group by x",
            "create view w as select x, s from v",
            "create function f (@x int) returns table as return select x, sum(y) s from g where x >= @x group by x",
            "create function m (@x int) returns @r table (x int, s int) as begin insert @r select x, sum(y) from g group by x; return end",
            "create function s (@x int) returns int as begin return (select sum(y) from g where x >= @x) end",
            "create function c (@x int) returns int with inline = off as begin return (select sum(y) from g where x >= @x) end",
            "create view u as select x, dbo.s(x) s from g",
            "create table k (a int check (a < dbo.s(1)), b as dbo.s(1))",
            "create procedure p as select * from v"])
        {
            _ = connection.CreateCommand(module).ExecuteNonQuery();
        }
        // Again with the plan the first run left.
        for (var run = 0; run < 2; run++)
        {
            log.Clear();
            _ = connection.CreateCommand(sql).ExecuteNonQuery();
            AreEqual(warns ? 1 : 0, log.Count(entry => entry.StartsWith("event 8153", StringComparison.Ordinal)));
        }
    }

    /// <summary>An absorbed fault's notice comes out of a view's aggregate as it does the query's (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    public void DivideByZeroInAView_IsNoticedByTheReader()
    {
        var (connection, log) = Open("create table g (x int, y int); insert g values (1, 0), (2, 3)");
        _ = connection.CreateCommand("create view v as select x, sum(1 / y) s from g group by x").ExecuteNonQuery();
        log.Clear();
        _ = connection.CreateCommand("set ansi_warnings off; set arithabort off; select * from v").ExecuteNonQuery();
        CollectionAssert.AreEqual(new[] { "event 3607: Division by zero occurred." }, log);
    }

    /// <summary>
    /// Under <c>ARITHABORT OFF</c> with <c>ANSI_WARNINGS OFF</c> — a fresh
    /// session's ARITHABORT is off, so the second alone does it — a divide by
    /// zero or an overflow answers NULL, and the statement is followed once by
    /// Msg 3607 or 3606 after its rows (probed 2026-09-25 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1/0", "NULL", 3607)]
    [DataRow("select 1 % 0, 2/0", "NULL|NULL", 3607)]
    [DataRow("select 1.0/0", "NULL", 3607)]
    [DataRow("select isnull(1/0, 5)", "5", 3607)]
    [DataRow("select 2147483647 + 1", "NULL", 3606)]
    [DataRow("select cast(300 as tinyint)", "NULL", 3606)]
    [DataRow("set numeric_roundabort on; select cast(1.25 as decimal(2,1))", "NULL", 3606)]
    [DataRow("select sum(x), count(*) from (values (2147483647), (1)) v(x)", "NULL|2", 3606)]
    [DataRow("select avg(x) from (values (2147483647), (1)) v(x)", "NULL", 3606)]
    [DataRow("select sum(x) from (values (cast(9e37 as decimal(38,0))), (cast(9e37 as decimal(38,0)))) v(x)", "NULL", 3606)]
    [DataRow("select convert(smallint, 70000)", "NULL", 3606)]
    [DataRow("select cast(1e300 as real)", "0", 3606)]
    [DataRow("select sqrt(-1)", "NULL", 3622)]
    [DataRow("set arithignore on; select log(0), asin(2), power(-8, 0.5)", "NULL|NULL|NULL", 3622)]
    [DataRow("select abs(cast(-2147483648 as int)), exp(1000), square(1e200), power(2, 40), degrees(2147483647)", "NULL|NULL|NULL|NULL|NULL", 3606)]
    [DataRow("select round(cast(9.9 as decimal(2, 1)), 0), 1", "NULL|1", 3606)]
    [DataRow("select power(0, -1)", "NULL", 3607)]
    [DataRow("select stdev(x) from (values (1e200), (2)) v(x)", "NULL", 3606)]
    public void ArithmeticFault_UnderAnsiWarningsOff_AnswersNull(string sql, string expected, int notice)
    {
        var (connection, log) = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "set ansi_warnings off; " + sql;
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            AreEqual(expected, string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "NULL" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
            log.Add("row");
            IsFalse(reader.Read());
        }
        CollectionAssert.AreEqual(new[] { "row", $"event {notice}: " + notice switch { 3607 => "Division by zero occurred.", 3622 => "Warning: An invalid floating point operation occurred.", _ => "Arithmetic overflow occurred." } }, log);
    }

    /// <summary>A condition's fault answered with NULL is noticed ahead of the body it chose (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("if 1 / 0 > 0 print 'y' else print 'n'", "3607 n")]
    [DataRow("if sqrt(-1) > 0 print 'y' else print 'n'", "3622 n")]
    [DataRow("declare @i int = 2; while 1 / (@i - 1) >= 0 begin print 'y'; set @i -= 1 end; print 'n'", "y 3607 n")]
    public void ArithmeticFaultInACondition_IsNoticedAheadOfTheBody(string sql, string expected)
    {
        var (connection, log) = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "set ansi_warnings off; " + sql;
        _ = command.ExecuteNonQuery();
        AreEqual(expected, string.Join(' ', log.Select(line => line["event ".Length..].Split(": ") is var parts && parts[0] == "0" ? parts[1] : parts[0])));
    }

    [TestMethod]
    public void ArithmeticFaultsWhileWriting_StoreNullAndNoticeEachOnce()
    {
        var (connection, log) = Open("create table w (c varchar(3), t tinyint)");
        using var command = connection.CreateCommand();
        command.CommandText = "set ansi_warnings off; insert w values ('a', 300), ('b', 1/0), ('c', 256), ('d', 2/0); select count(*) from w where t is null";
        AreEqual(4, command.ExecuteScalar());
        CollectionAssert.AreEqual(new[] { "event 3606: Arithmetic overflow occurred.", "event 3607: Division by zero occurred." }, log);
    }

    /// <summary>
    /// <c>SET ARITHIGNORE ON</c> keeps the NULL answers and drops their Msg 3606 /
    /// 3607, including from a write, and changes nothing while either
    /// <c>ANSI_WARNINGS</c> or <c>ARITHABORT</c> is on (probed 2026-09-28
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("set ansi_warnings off; set arithignore on; select 1/0, cast(300 as tinyint), 2147483647 + 1", "NULL|NULL|NULL", "")]
    [DataRow("set ansi_warnings off; set arithignore on; insert t values (1/0)", "", "")]
    [DataRow("set ansi_warnings off; set arithignore on; select sum(v) from (values (2147483647), (1)) x(v)", "NULL", "")]
    [DataRow("set ansi_warnings off; set arithignore on; set arithignore off; select 1/0", "NULL", "event 3607: Division by zero occurred.")]
    [DataRow("set ansi_warnings off; set arithignore on; declare @x int = 1/0; select @x", "NULL", "")]
    public void ArithIgnore_DropsTheNotice(string sql, string expected, string notice)
    {
        var (connection, log) = Open("create table t (a int)");
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using (var reader = command.ExecuteReader())
        {
            var rows = new List<string>();
            do
            {
                while (reader.Read())
                    rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "NULL" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
            }
            while (reader.NextResult());
            AreEqual(expected, string.Join(' ', rows));
        }
        AreEqual(notice, string.Join(' ', log));
    }

    [TestMethod]
    [DataRow("set arithignore on; select 1/0")]
    [DataRow("set arithabort on; set arithignore on; set ansi_warnings off; select cast(300 as tinyint)")]
    public void ArithIgnore_LeavesTheErrorWhereAnOptionRaisesIt(string sql)
    {
        var (connection, _) = Open();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand(sql).ExecuteNonQuery());
    }

    /// <summary>
    /// Under <c>ARITHABORT ON</c> with <c>ANSI_WARNINGS OFF</c> a divide by zero
    /// or an overflow ends the batch and rolls the transaction back as under
    /// <c>XACT_ABORT</c>, from a procedure body too, and a <c>TRY</c> that
    /// catches it is left with a doomed transaction (probed 2026-09-28 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1/0")]
    [DataRow("select cast(300 as tinyint) + 0")]
    [DataRow("select 2147483647 + 1")]
    [DataRow("select cast(1e300 as real)")]
    [DataRow("insert t values (2 / 0)")]
    public void ArithabortWithoutAnsiWarnings_EndsTheBatchAndRollsBack(string failing)
    {
        var (connection, _) = Open();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand($"set ansi_warnings off; set arithabort on; begin tran; insert t values (5); {failing}; insert t values (6)").ExecuteNonQuery());
        AreEqual("0|1", connection.CreateCommand("select concat(@@trancount, '|', (select count(*) from t))").ExecuteScalar());
    }

    [TestMethod]
    public void ArithabortWithoutAnsiWarnings_CaughtDoomsTheTransaction()
    {
        using var command = Open().Connection.CreateCommand("""
            set ansi_warnings off; set arithabort on; begin tran;
            begin try select 1/0 end try begin catch select xact_state() end catch
            """);
        using var reader = command.ExecuteReader();
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual((short)-1, reader.GetValue(0));
        AreEqual(3998, Throws<SimulatedSqlException>(() => reader.NextResult()).Number);
    }

    [TestMethod]
    public void ArithabortWithoutAnsiWarnings_EndsTheCallersBatch()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create procedure p as begin set ansi_warnings off; set arithabort on; select 1/0; select 'in proc' end");
        using var connection = simulation.CreateOpenConnection();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("exec p; create table after_exec (a int)").ExecuteNonQuery());
        AreEqual(8134, ex.Number);
        AreEqual(DBNull.Value, connection.CreateCommand("select object_id('after_exec')").ExecuteScalar());
    }

    /// <summary>
    /// A statement that met both faults sends Msg 3606 ahead of 3607 whichever
    /// came first (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1/0, cast(300 as tinyint)")]
    [DataRow("select cast(300 as tinyint), 1/0")]
    [DataRow("select a/0, cast(a * 300 as tinyint) from (values (1)) v (a)")]
    public void BothArithmeticFaults_NoticeOverflowFirst(string sql)
    {
        var (connection, log) = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "set ansi_warnings off; " + sql;
        _ = command.ExecuteScalar();
        CollectionAssert.AreEqual(new[] { "event 3606: Arithmetic overflow occurred.", "event 3607: Division by zero occurred." }, log);
    }

    /// <summary>
    /// An overflowing SUM leaves only its own group NULL, and a sliding window
    /// frame answers again once the overflowing row has left it, where a
    /// frame pinned at the partition start stays NULL.
    /// </summary>
    [TestMethod]
    [DataRow("select g, sum(x) s from (values (1, 2147483647), (1, 1), (2, 5)) v(g, x) group by g", "1:N,2:5")]
    [DataRow("select g, sum(x) over (order by g rows between 1 preceding and current row) s from (values (1, 5), (2, 2147483647), (3, 1), (4, 7), (5, 8)) v(g, x)", "1:5,2:N,3:N,4:8,5:15")]
    [DataRow("select g, sum(x) over (order by g) s from (values (1, 5), (2, 2147483647), (3, -10), (4, 7)) v(g, x)", "1:5,2:N,3:N,4:N")]
    public void OverflowingSum_NullsOnlyItsOwnTotal(string query, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar(
            $"set ansi_warnings off; select string_agg(concat(g, ':', isnull(cast(s as varchar(20)), 'N')), ',') within group (order by g) from ({query}) d"));

    [TestMethod]
    [DataRow("set arithabort on; set ansi_warnings off; select 1/0", 8134)]
    [DataRow("set ansi_warnings on; select 1/0", 8134)]
    [DataRow("select sum(x) from (values (2147483647), (1)) v(x)", 8115)]
    [DataRow("set ansi_warnings off; select cast('abc' as int)", 245)]
    [DataRow("set ansi_warnings off; create table i (v tinyint identity(255, 1), x int); insert i (x) values (1), (2)", 8115)]
    public void ArithmeticFault_OtherwiseRaises(string sql, int number)
        => AreEqual(number, NonQueryError(Open().Connection, sql).Number);

    /// <summary>
    /// An error that ends its batch leaves <c>@@ROWCOUNT</c> 0, one compiling a
    /// statement what the one before it did (probed 2026-12-27 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("throw 50001, 'x', 1", 0)]
    [DataRow("declare @i int = cast('x' as int)", 0)]
    [DataRow("exec('select 1; throw 50001, ''x'', 1')", 0)]
    [DataRow("select * from nosuch", 2)]
    public void RowCount_AfterAnErrorThatEndsItsBatch(string failing, int expected)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand("select 1 a union all select 2; " + failing).ExecuteNonQuery());
        AreEqual(expected, connection.CreateCommand("select @@rowcount").ExecuteScalar());
    }
}
