using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The transaction an auto-commit statement has of its own, as a body it runs
/// sees it — a trigger's, or an <c>INSERT … EXEC</c>'s: <c>BEGIN
/// TRANSACTION</c> nests in it (probed 2026-12-27 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class StatementTransactionTests
{
    private static DbConnection WithTrigger(string body) => WithTrigger(body, out _);

    private static DbConnection WithTrigger(string body, out Simulation simulation)
    {
        simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int primary key); create table l (a int, n int); insert t values (1)", $"create trigger tr on t after insert as begin {body} end");
        return simulation.CreateOpenConnection();
    }

    private const string State = "select concat(@@trancount, ': t ', (select count(*) from t), ', l ', (select count(*) from l))";

    [TestMethod]
    public void TranCount_CountsTheStatement()
    {
        const string Body = "insert l values (1, @@trancount); begin tran; insert l values (2, @@trancount); declare @c int = @@trancount; commit; insert l values (3, @c), (4, 0); update l set n = @@trancount where a = 4";
        using var connection = WithTrigger(Body);
        const string Counts = "select string_agg(concat(a, '=', n), ' ') within group (order by a) from l; delete l";
        AreEqual("1=2 2=3 3=2 4=2", connection.CreateCommand("insert t values (2); " + Counts).ExecuteScalar());
        AreEqual("1=2 2=3 3=2 4=2", connection.CreateCommand("begin tran; insert t values (3); commit; " + Counts).ExecuteScalar());
        AreEqual("0: t 3, l 0", connection.CreateCommand(State).ExecuteScalar());
    }

    [TestMethod]
    [DataRow("begin tran; insert l values (1, 0); commit", "0: t 2, l 1", "0: t 2, l 1")]
    [DataRow("begin tran; insert l values (1, 0)", "1: t 2, l 1", "0: t 1, l 0")]
    [DataRow("begin tran; begin tran; insert l values (1, 0); commit", "1: t 2, l 1", "0: t 1, l 0")]
    [DataRow("save tran s; insert l values (1, 0); begin tran; insert l values (2, 0); rollback tran s; insert l values (3, 0); commit", "0: t 2, l 1", "0: t 2, l 1")]
    public void BeginTransaction_CoversTheFiringRow(string body, string after, string afterRollback)
    {
        using var connection = WithTrigger(body);
        _ = connection.CreateCommand("insert t values (2)").ExecuteNonQuery();
        AreEqual(after, connection.CreateCommand(State).ExecuteScalar());
        _ = connection.CreateCommand("if @@trancount > 0 rollback").ExecuteNonQuery();
        AreEqual(afterRollback, connection.CreateCommand(State).ExecuteScalar());
    }

    [TestMethod]
    [DataRow("begin tran; insert l values (1, 0); rollback; insert l values (2, 0)", 3609, "0: t 1, l 1")]
    [DataRow("begin tran; insert l values (1, 0); commit; commit; insert l values (2, 0)", 3609, "0: t 2, l 2")]
    [DataRow("begin tran; insert l values (1, 0); throw 50001, 'x', 1", 50001, "0: t 1, l 0")]
    [DataRow("begin tran; insert l values (1, 0); insert t values (1)", 2627, "0: t 1, l 0")]
    public void BeginTransaction_EndedInTheBody(string body, int number, string after)
    {
        using var connection = WithTrigger(body);
        AreEqual(number, Throws<SimulatedSqlException>(() => connection.CreateCommand("insert t values (2)").ExecuteNonQuery()).Number);
        AreEqual(after, connection.CreateCommand(State).ExecuteScalar());
    }

    [TestMethod]
    public void BeginTransaction_ErrorCaughtOutside_LeavesNothingOpen()
    {
        using var connection = WithTrigger("begin tran; insert l values (1, 0); throw 50001, 'x', 1");
        AreEqual("0 0", connection.CreateCommand("begin try insert t values (2) end try begin catch select cast(xact_state() as varchar(9)) + ' ' + cast(@@trancount as varchar(9)) end catch").ExecuteScalar());
        AreEqual("0: t 1, l 0", connection.CreateCommand(State).ExecuteScalar());
    }

    /// <summary>What a trigger's open transaction covers stays locked until it ends.</summary>
    [TestMethod]
    public void TransactionLeftOpen_HoldsTheFiringRow()
    {
        using var connection = WithTrigger("begin tran; insert l values (1, 0)", out var simulation);
        using var other = simulation.CreateOpenConnection();
        _ = connection.CreateCommand("insert t values (2)").ExecuteNonQuery();
        foreach (var table in new[] { "t", "l" })
            AreEqual(1222, Throws<SimulatedSqlException>(() => other.CreateCommand($"set lock_timeout 0; select count(*) from {table}").ExecuteScalar()).Number);
        _ = connection.CreateCommand("commit").ExecuteNonQuery();
        AreEqual("0: t 2, l 1", other.CreateCommand(State).ExecuteScalar());
    }

    [TestMethod]
    [DataRow("begin tran; insert l values (1, @@trancount); select @@trancount, 5; commit", "0: 1=3 2=5")]
    [DataRow("begin tran; insert l values (1, 0); select 7, 5", "1: 1=0 7=5")]
    [DataRow("begin tran; insert l values (1, 0); select 7, 5; begin tran; select 8, 5", "2: 1=0 7=5 8=5")]
    public void InsertExec_NestsItsBodysTransaction(string body, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table l (a int, n int)", $"create procedure p as begin {body} end");
        using var connection = simulation.CreateOpenConnection();
        // Msg 266 tells of the transaction left open, and the rows still go in.
        if (expected[0] == '0')
            _ = connection.CreateCommand("insert l exec p").ExecuteNonQuery();
        else
            AreEqual(266, Throws<SimulatedSqlException>(() => connection.CreateCommand("insert l exec p").ExecuteNonQuery()).Number);
        AreEqual(expected, connection.CreateCommand("select concat(@@trancount, ': ', string_agg(concat(a, '=', n), ' ') within group (order by a)) from l").ExecuteScalar());
    }

    /// <summary>
    /// An error that cuts an <c>INSERT … EXEC</c> short takes everything
    /// without a transaction of the caller's; in one it leaves what the called
    /// batch wrote elsewhere, and none of the insert's own rows.
    /// </summary>
    [TestMethod]
    [DataRow("insert l values (1, 0); select 5; throw 50001, 'x', 1", 50001, "1")]
    [DataRow("insert l values (1, 0); select 5; select 1 / 0", 8134, "1")]
    [DataRow("insert l values (1, 0); select 5; declare @i int = cast('x' as int)", 245, "-1")]
    [DataRow("insert l values (1, 0); select 'abc'", 8114, "-1")]
    [DataRow("begin tran; insert l values (1, 0); select 5; throw 50001, 'x', 1", 50001, "1")]
    public void InsertExec_CutShort(string body, int number, string state)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int); create table l (a int, n int)", $"create procedure p as begin {body} end");
        using var connection = simulation.CreateOpenConnection();
        const string Caught = "begin try insert t exec p end try begin catch select cast(error_number() as varchar(9)) + ' ' + cast(xact_state() as varchar(9)) end catch";
        AreEqual($"{number} 0", connection.CreateCommand(Caught).ExecuteScalar());
        AreEqual("0: t 0, l 0", connection.CreateCommand(State).ExecuteScalar());
        AreEqual($"{number} {state}", connection.CreateCommand($"begin tran; {Caught}; rollback").ExecuteScalar());
        AreEqual("0: t 0, l 0", connection.CreateCommand(State).ExecuteScalar());
        _ = connection.CreateCommand($"begin tran; {Caught}; while xact_state() = 1 commit; if xact_state() = -1 rollback").ExecuteNonQuery();
        AreEqual(state == "1" ? "0: t 0, l 1" : "0: t 0, l 0", connection.CreateCommand(State).ExecuteScalar());
    }

    /// <summary>A module or dynamic batch under a trigger isn't told that its transaction count changed.</summary>
    [TestMethod]
    [DataRow("exec('commit')", 3609, "1")]
    [DataRow("exec('rollback')", 3609, "0")]
    [DataRow("exec p", 3609, "0")]
    [DataRow("exec sp_executesql N'rollback'", 3609, "0")]
    [DataRow("exec('exec p')", 3609, "0")]
    [DataRow("exec('begin tran')", 0, "1")]
    public void CallUnderATrigger_ReportsNoTranCount(string call, int number, string rows)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int)", "create procedure p as rollback", $"create trigger tr on t after insert as {call}");
        using var connection = simulation.CreateOpenConnection();
        var insert = connection.CreateCommand("insert t values (2)");
        if (number == 0)
            _ = insert.ExecuteNonQuery();
        else
            AreEqual(number, Throws<SimulatedSqlException>(() => insert.ExecuteNonQuery()).Errors.Single().Number);
        AreEqual(rows, connection.CreateCommand("select cast(count(*) as varchar(9)) from t").ExecuteScalar());
    }

    /// <summary>An error is judged under the options of the body that raised it, whatever its callers' say.</summary>
    [TestMethod]
    [DataRow("set xact_abort off; ", "1 1")]
    [DataRow("", "-1 1")]
    public void NestedTriggersOption_DecidesForItsError(string option, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table u (a int)",
            "create trigger tt on t after insert as insert u values (1)",
            $"create trigger tu on u after insert as begin {option}throw 50001, 'x', 1 end");
        AreEqual(expected, simulation.ExecuteScalar("begin tran; begin try insert t values (1) end try begin catch select concat(xact_state(), ' ', (select count(*) from u)) end catch; rollback"));
    }

    [TestMethod]
    public void NestedTriggersError_CaughtByTheOuterBody_LeavesTheTransactionCommittable()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table u (a int)",
            "create trigger tt on t after insert as begin begin try insert u values (1) end try begin catch insert u values (error_number()) end catch end",
            "create trigger tu on u after insert as begin set xact_abort off; if exists (select * from inserted where a = 1) throw 50001, 'x', 1 end");
        AreEqual("1,50001", simulation.ExecuteScalar("insert t values (1); select string_agg(a, ',') within group (order by a) from u"));
        AreEqual("1 1 1,1,50001,50001", simulation.ExecuteScalar("begin tran; insert t values (1); declare @open varchar(9) = cast(@@trancount as varchar(9)) + ' ' + cast(xact_state() as varchar(9)); commit; select concat(@open, ' ', string_agg(a, ',') within group (order by a)) from u"));
    }
}
