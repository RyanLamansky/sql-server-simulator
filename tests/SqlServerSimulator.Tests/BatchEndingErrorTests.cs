using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Errors that end the whole batch rather than their statement: those a trigger
/// body leaves unhandled, since the body starts under <c>XACT_ABORT ON</c>, and
/// the run-time errors that behave as under that option whatever it says
/// (probed 2026-09-24 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class BatchEndingErrorTests
{
    public TestContext TestContext { get; set; } = null!;

    private static DbConnection WithLog(params ReadOnlySpan<string> batches)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table log (step int)");
        simulation.ExecuteBatches(batches);
        return simulation.CreateOpenConnection();
    }

    /// <summary>Runs a batch whose statement errors are incidental; it has run as far as it goes by the time they surface.</summary>
    private static void RunPastErrors(DbConnection connection, string commandText)
    {
        try
        {
            _ = connection.CreateCommand(commandText).ExecuteNonQuery();
        }
        catch (SimulatedSqlException)
        {
        }
    }

    private static int[] Steps(DbConnection connection)
    {
        using var reader = connection.CreateCommand("select step from log order by step").ExecuteReader();
        return [.. reader.EnumerateRecords().Select(record => record.GetInt32(0))];
    }

    private const string FiringTable = "create table t (a int)";

    /// <summary>
    /// A function asked for its value ahead of any row, for a seek, raises what
    /// it does there, as on real, though no row the rest of the WHERE keeps
    /// would have asked: its error has ended the transaction by then, and the
    /// batch once ran on outside it (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select count(*) from t where v = 99 and id = dbo.f(0)")]
    [DataRow("select count(*) from t where v = 99 and id > dbo.f(0)")]
    [DataRow("select count(*) from t where v = 99 and id in (dbo.f(0), 2)")]
    [DataRow("select count(*) from t where v = 99 and id = (select dbo.f(0))")]
    [DataRow("declare @z int = 0; select count(*) from t where v = 99 and id = dbo.f(@z)")]
    [DataRow("select count(*) from t where v = 99 and 1 = dbo.f(0)")]
    [DataRow("update t set v = 1 where v = 99 and id = dbo.f(0)")]
    [DataRow("delete t where v = 99 and id = dbo.f(0)")]
    [DataRow("select count(*) from (values (0)) z (n) join t on t.id = dbo.f(z.n) and t.v = 99")]
    public void FunctionAskedAheadOfItsRow_RaisesItsError(string statement)
    {
        using var connection = WithLog(
            "create table t (id int not null primary key, v int not null); insert t select value, 0 from generate_series(1, 200)", "create function dbo.f (@n int) returns int as begin return 1 / @n end");
        var error = Throws<SimulatedSqlException>(() => connection.CreateCommand($"set xact_abort on; begin tran; insert log values (1); {statement}; insert log values (2); commit").ExecuteNonQuery());
        AreEqual(8134, error.Number);
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
        IsEmpty(Steps(connection));
    }

    /// <summary>A deadlock ends its victim wherever it waited, a function a seek asks for its value too, rather than leave it writing outside its transaction.</summary>
    [TestMethod]
    [DataRow("update t set v = 1 where id = dbo.keyof(1)")]
    [DataRow("select v from t where id > dbo.keyof(1)")]
    [DataRow("update t set v = 1 where id = (select dbo.keyof(1))")]
    [DataRow("delete t from t join (values (1)) s (n) on t.id = dbo.keyof(s.n)")]
    public async Task DeadlockInAFunctionASeekAsks_EndsItsVictim(string statement)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table log (step int); create table t (id int not null primary key, v int not null); insert t select value, 0 from generate_series(1, 200)",
            "create table held (id int not null primary key, k int not null); insert held values (1, 5); create table r (id int not null primary key, k int not null); insert r values (1, 0), (2, 0), (3, 0)",
            "create function dbo.keyof (@n int) returns int as begin return (select k from held where id = @n) end");
        using var winner = simulation.CreateOpenConnection();
        using var victim = simulation.CreateOpenConnection();
        _ = winner.CreateCommand("set deadlock_priority high; begin tran; update held set k = 5 where id = 1").ExecuteNonQuery();
        _ = victim.CreateCommand("begin tran; insert log values (1); update r set k = 1 where id = 1").ExecuteNonQuery();
        var waits = await simulation.StartBlocked(winner, "update r set k = 2 where id = 1", this.TestContext.CancellationToken);
        AreEqual(1205, Throws<SimulatedSqlException>(() => victim.CreateCommand(statement).ExecuteNonQuery()).Number);
        _ = await waits;
        _ = winner.CreateCommand("commit").ExecuteNonQuery();
        IsEmpty(Steps(victim));
        AreEqual(200, victim.CreateCommand("select count(*) from t where v = 0").ExecuteScalar());
    }

    [TestMethod]
    public void TriggerBody_StartsUnderXactAbort()
    {
        using var connection = WithLog(FiringTable, "create trigger tr on t after insert as insert log values (@@options & 16384)");
        _ = connection.CreateCommand("set xact_abort off; insert t values (1)").ExecuteNonQuery();
        CollectionAssert.AreEqual(new[] { 16384 }, Steps(connection));
    }

    [TestMethod]
    public void UnhandledTriggerError_EndsTheBatchAndRollsBack()
    {
        using var connection = WithLog(FiringTable, "create trigger tr on t after insert as select 1/0");
        RunPastErrors(connection, "begin tran; insert log values (1); insert t values (1); insert log values (2)");
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
        IsEmpty(Steps(connection));
    }

    [TestMethod]
    public void ErrorFromAProcedureTheTriggerCalls_EndsTheBatch()
    {
        using var connection = WithLog(
            FiringTable,
            "create procedure p as select 1/0; insert log values (1)",
            "create trigger tr on t after insert as exec p");
        RunPastErrors(connection, "insert t values (1); insert log values (2)");
        IsEmpty(Steps(connection));
    }

    [TestMethod]
    public void RaiserrorInATriggerBody_RunsOnAndKeepsTheRow()
    {
        using var connection = WithLog(FiringTable, "create trigger tr on t after insert as begin raiserror('r', 16, 1); insert log values (1) end");
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert t values (1); insert log values (2)").ExecuteNonQuery());
        AreEqual(50000, ex.Number);
        CollectionAssert.AreEqual(new[] { 1, 2 }, Steps(connection));
        AreEqual(1, connection.CreateCommand("select count(*) from t").ExecuteScalar());
    }

    [TestMethod]
    public void TriggerBodyTurningXactAbortOff_RunsOnPastItsError()
    {
        using var connection = WithLog(FiringTable, "create trigger tr on t after insert as begin set xact_abort off; select 1/0; insert log values (1) end");
        RunPastErrors(connection, "insert t values (1); insert log values (2)");
        CollectionAssert.AreEqual(new[] { 1, 2 }, Steps(connection));
    }

    [TestMethod]
    public void UnhandledTriggerError_IsFollowedByStatementTerminated()
    {
        using var connection = WithLog(FiringTable, "create trigger tr on t after insert as insert log values (1/0)");
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert t values (1)").ExecuteNonQuery());
        CollectionAssert.AreEqual(new[] { 8134, 3621 }, ex.Errors.Cast<SimulatedError>().Select(error => error.Number).ToArray());
    }

    [TestMethod]
    [DataRow("declare @s varchar(9) = 'a'; declare @m money = cast(@s as money)", 235)]
    [DataRow("declare @f float = -1; declare @r float = sqrt(@f)", 3623)]
    [DataRow("declare @f float = 0; declare @r float = log(@f)", 3623)]
    [DataRow("declare @d decimal(5, 1) = 0x05", 8114)]
    [DataRow("declare @v varbinary(9) = convert(varbinary(9), '0xz', 1)", 8114)]
    [DataRow("declare @s varchar(20) = convert(varchar(20), cast('2020-01-01' as date), 108)", 8114)]
    [DataRow("declare @i int = 13; declare @d date = datefromparts(2024, @i, 1)", 289)]
    [DataRow("declare @i int = 13; declare @d smalldatetime = smalldatetimefromparts(2024, @i, 1, 0, 0)", 289)]
    [DataRow("declare @p nvarchar(9) = N'x'; declare @v nvarchar(9) = json_value(N'{}', @p)", 13607)]
    [DataRow("declare @p nvarchar(20) = N'strict $.a'; declare @v nvarchar(9) = json_value(N'{}', @p)", 13608)]
    [DataRow("declare @j nvarchar(9) = N'x'; declare @v nvarchar(9) = json_value(@j, '$')", 13609)]
    [DataRow("declare @p nvarchar(20) = N'append strict $.a'; declare @v nvarchar(99) = json_modify(N'{\"a\":1}', @p, 1)", 13621)]
    [DataRow("declare @p nvarchar(20) = N'strict $.a'; declare @v nvarchar(99) = json_value(N'{\"a\":{}}', @p)", 13623)]
    [DataRow("declare @p nvarchar(20) = N'strict $.a'; declare @v nvarchar(99) = json_query(N'{\"a\":1}', @p)", 13624)]
    [DataRow("exec ('create table existing (a int)')", 2714)]
    [DataRow("select 1 as a into existing", 2714)]
    [DataRow("exec ('create type existing_type from int')", 219)]
    [DataRow("exec ('create unique index ix on duplicates (a)')", 1505)]
    public void RunTimeError_EndsTheBatchAndRollsBack_OrDoomsWhenCaught(string statement, int number)
    {
        using var connection = WithLog(
            "create table existing (a int)",
            "create type existing_type from int",
            "create table duplicates (a int); insert duplicates values (1), (1)");

        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            $"begin tran; insert log values (1); {statement}; insert log values (2)").ExecuteNonQuery());
        AreEqual(number, ex.Number);
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
        IsEmpty(Steps(connection));

        RunPastErrors(connection, $"""
            begin tran;
            begin try {statement} end try begin catch end catch;
            declare @state int = xact_state();
            rollback;
            insert log values (@state)
            """);
        CollectionAssert.AreEqual(new[] { -1 }, Steps(connection));
    }

    [TestMethod]
    public void DuplicateSynonym_EndsOnlyItsStatement()
    {
        using var connection = WithLog("create synonym s for log");
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "begin tran; insert log values (1); exec ('create synonym s for log'); insert log values (2); commit").ExecuteNonQuery());
        AreEqual(2714, ex.Number);
        CollectionAssert.AreEqual(new[] { 1, 2 }, Steps(connection));
    }

    /// <summary>
    /// A bare <c>THROW</c> of a <c>RAISERROR</c> rolls back under
    /// <c>XACT_ABORT</c> at every severity one raises, a transaction the CATCH
    /// began too, as a procedure logging the error before it passes it on does
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow(11, "")]
    [DataRow(16, "")]
    [DataRow(17, "")]
    [DataRow(18, "")]
    [DataRow(16, "rollback; begin tran; ")]
    [DataRow(18, "rollback; begin tran; ")]
    public void RethrownRaiserror_RollsBackUnderXactAbort(int severity, string logs)
    {
        using var connection = new Simulation().CreateOpenConnection();
        var error = Throws<SimulatedSqlException>(() => connection.CreateCommand($"set xact_abort on; begin tran; begin try raiserror('x', {severity}, 127) end try begin catch {logs}throw end catch").ExecuteNonQuery());
        AreEqual(50000, error.Number);
        AreEqual(1, error.Errors.Count);
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }
}
