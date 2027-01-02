using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A DDL trigger's <c>ROLLBACK</c> or unhandled error undoes the statement it
/// fired for, outside a transaction as within one (probed 2026-10-06 against
/// SQL Server 2025).
/// </summary>
[TestClass]
public sealed class DdlTriggerVetoTests
{
    [TestMethod]
    public void Rollback_UndoesTheCreateAndEndsTheBatch()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create trigger dt on database for create_table as rollback");
        _ = simulation.AssertSqlError("create table t (a int); select 'after'", 3609);
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('t')"));
        AreEqual(0, simulation.ExecuteScalar("select @@trancount"));
    }

    [TestMethod]
    public void BodyError_UndoesTheCreate()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create trigger dt on database for create_table as select 1/0");
        _ = simulation.AssertSqlError("create table t (a int)", 8134);
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('t')"));
    }

    [TestMethod]
    public void Rollback_RestoresADroppedTableWithItsRows()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int); insert t values (1), (2)", "create trigger dt on database for drop_table as rollback");
        _ = simulation.AssertSqlError("drop table t", 3609);
        AreEqual(2, simulation.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public void Rollback_UndoesAnAddedColumn()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int)", "create trigger dt on database for alter_table as rollback");
        _ = simulation.AssertSqlError("alter table t add b int", 3609);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t') and name = 'b'"));
    }

    [TestMethod]
    public void BodyThatPasses_LeavesTheDdl()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create trigger dt on database for create_table as print 'ok'", "create table t (a int)");
        IsNotNull(simulation.ExecuteScalar("select object_id('t')"));
    }

    [TestMethod]
    public void ServerTriggerRollback_UndoesTheLogin()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create trigger st on all server for create_login as rollback");
        _ = simulation.AssertSqlError("create login l1 with password = 'Xy!12345abcdEF'", 3609);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.server_principals where name = 'l1'"));
    }

    /// <summary>
    /// A trigger that rolls back or fails keeps the name an <c>sp_rename</c>
    /// changed, inside a transaction or not: the triggers fire before the
    /// procedure's own transaction ends, at an <c>@@TRANCOUNT</c> one higher
    /// for it (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec sp_rename 't', 'u'", "rollback", 3609)]
    [DataRow("exec sp_rename 't', 'u'", "throw 50001, 'no', 1", 50001)]
    [DataRow("exec sp_rename 't.a', 'b', 'column'", "rollback", 3609)]
    [DataRow("exec sp_rename 't.ix', 'iy', 'index'", "rollback", 3609)]
    [DataRow("exec sp_rename 'v', 'w'", "rollback", 3609)]
    [DataRow("begin tran; exec sp_rename 't', 'u'", "rollback", 3609)]
    public void RenameTheTriggerRefuses_KeepsTheName(string rename, string body, int number)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int, index ix (a)); create table seen (trancount int)", "create view v as select a from t", $"create trigger tr on database for rename as {body}");
        _ = sim.AssertSqlError(rename, number);
        AreEqual("t|a|ix|v|0", sim.ExecuteScalar("select concat((select name from sys.tables where name in ('t', 'u')), '|', col_name(object_id('t'), 1), '|', (select name from sys.indexes where object_id = object_id('t') and index_id > 0), '|', (select name from sys.views), '|', @@trancount)"));
    }

    /// <summary>
    /// An error out of the body that a TRY around the statement catches is
    /// judged by the statement's own XACT_ABORT, so its transaction stays
    /// committable and the change with it, and one the body catches by the
    /// body's, which is on (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("raiserror('no', 16, 1)", "", 1)]
    [DataRow("throw 50001, 'no', 1", "", 1)]
    [DataRow("select 1/0", "", 1)]
    [DataRow("select 1/0", "set xact_abort on; ", -1)]
    [DataRow("begin try select 1/0 end try begin catch throw end catch", "", -1)]
    public void BodyErrorTheCallerCatches(string body, string option, int state)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int)", $"create trigger tr on database for alter_table as {body}");
        using var session = sim.CreateOpenConnection();
        using var command = session.CreateCommand($"{option}declare @x int; begin tran; begin try alter table t add b int end try begin catch set @x = xact_state() end catch; if xact_state() = 1 commit; if @@trancount > 0 rollback; set xact_abort off; select @x");
        using (var reader = command.ExecuteReader())
        {
            while (reader.FieldCount == 0 || !reader.Read())
                IsTrue(reader.NextResult());
            AreEqual(state, reader.GetInt32(0));
        }
        command.CommandText = "select count(*) from sys.columns where object_id = object_id('t')";
        AreEqual(state == 1 ? 2 : 1, command.ExecuteScalar());
    }

    /// <summary>
    /// The statement's own option judges the error of a DML trigger the body
    /// fires as well, and where a DML trigger ran the statement, that is its
    /// body's, whatever the DDL trigger set for itself (probed 2026-12-28
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert u values (1)", "create table n (a int)", 1)]
    [DataRow("set xact_abort off; throw 50001, 'no', 1", "create table n (a int)", 1)]
    [DataRow("set xact_abort off; throw 50001, 'no', 1", "insert t values (1)", -1)]
    public void BodyErrorCaughtAcrossNestedTriggers(string body, string statement, int state)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (a int); create table u (a int)",
            "create trigger ut on u for insert as throw 50002, 'inner', 1",
            "create trigger tt on t for insert as begin begin try create table n (a int) end try begin catch declare @x int = xact_state(); raiserror('%d', 0, 1, @x) end catch end",
            $"create trigger tr on database for create_table as {body}");
        using var session = (SimulatedDbConnection)sim.CreateOpenConnection();
        var messages = new List<string>();
        session.InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Message));
        using var command = session.CreateCommand($"begin tran; begin try {statement} end try begin catch declare @y int = xact_state(); raiserror('%d', 0, 1, @y) end catch; if @@trancount > 0 rollback");
        _ = command.ExecuteNonQuery();
        AreEqual(state.ToString(System.Globalization.CultureInfo.InvariantCulture), messages[0]);
    }

    /// <summary>An error of one firing the caller caught leaves the session's next change alone.</summary>
    [TestMethod]
    public void BodyErrorCaught_LeavesTheNextChangeAlone()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int); create table log (a int)", "create trigger tr on database for alter_table as begin insert log values (1); if col_length('t', 'b') is not null throw 50001, 'no', 1 end");
        using var session = sim.CreateOpenConnection();
        AreEqual(50001, session.CreateCommand("begin try alter table t add b int end try begin catch select error_number() end catch").ExecuteScalar());
        _ = session.CreateCommand("alter table t add c int").ExecuteNonQuery();
        AreEqual(1, session.CreateCommand("select count(*) from log").ExecuteScalar());
    }

    [TestMethod]
    [DataRow("exec sp_rename 't', 'u'", 2)]
    [DataRow("begin tran; exec sp_rename 't', 'u'; commit", 3)]
    public void RenameTrigger_RunsInsideTheProceduresTransaction(string rename, int count)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int); create table seen (n int)", "create trigger tr on database for rename as insert seen values (@@trancount)");
        _ = sim.ExecuteNonQuery(rename);
        AreEqual(count, sim.ExecuteScalar("select n from seen"));
    }
}
