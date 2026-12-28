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
