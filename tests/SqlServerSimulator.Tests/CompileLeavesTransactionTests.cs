using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Compiling a batch or a body touches no transaction. A name it can't find is
/// left to the run — the temporary table the body itself creates, a table in a
/// branch not taken — and under <c>XACT_ABORT ON</c>, which every trigger body
/// starts with, that rolls nothing back; an error that does refuse the batch
/// rolls back as one its run raised would (probed 2026-12-27 against SQL Server
/// 2025 over 177 batches).
/// </summary>
[TestClass]
public sealed class CompileLeavesTransactionTests
{
    private const string FillsTemporaryTable = "create table #z (a int); insert #z values (1)";

    private static Simulation WithTables(params string[] definitions)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(["create table t (a int); create table u (a int)", .. definitions]);
        return simulation;
    }

    [TestMethod]
    [DataRow("begin create table #z (a int); insert #z values (1) end")]
    [DataRow("begin select * into #z from inserted; update #z set a = 5 end")]
    [DataRow("begin create table #z (a int); insert #z select a from inserted; delete #z end")]
    [DataRow("begin if 1 = 0 insert nosuch values (1) end")]
    [DataRow("exec p")]
    public void Trigger(string body)
    {
        var simulation = WithTables("create procedure p as " + FillsTemporaryTable, "create trigger tr on t after insert as " + body);
        // Its body compiles as it first fires.
        AreEqual("1 0", simulation.ExecuteScalar("begin tran; insert u values (1); insert t values (1); declare @open int = @@trancount; rollback; select concat(@open, ' ', (select count(*) from t) + (select count(*) from u))"));
        AreEqual("1 2", simulation.ExecuteScalar("begin tran; insert u values (1); insert t values (1); declare @open int = @@trancount; commit; select concat(@open, ' ', (select count(*) from t) + (select count(*) from u))"));
    }

    [TestMethod]
    [DataRow(FillsTemporaryTable)]
    [DataRow("select 1 a into #z; update #z set a = 2")]
    [DataRow("if 1 = 0 select * from nosuch")]
    [DataRow("exec p")]
    [DataRow("exec('create table #z (a int); insert #z values (1)')")]
    [DataRow("exec sp_executesql N'select 1 a into #z; insert #z values (2)'")]
    [DataRow("begin try create table #z (a int); insert #z values (1) end try begin catch end catch")]
    public void BatchUnderXactAbort(string batch)
    {
        using var connection = WithTables("create procedure p as " + FillsTemporaryTable).CreateOpenConnection();
        _ = connection.CreateCommand("set xact_abort on; begin tran; insert t values (1)").ExecuteNonQuery();
        _ = connection.CreateCommand(batch).ExecuteNonQuery();
        AreEqual("1 1 1", connection.CreateCommand("select concat(@@trancount, ' ', xact_state(), ' ', count(*)) from t").ExecuteScalar());
        AreEqual(0, connection.CreateCommand("rollback; select count(*) from t").ExecuteScalar());
    }

    [TestMethod]
    [DataRow("select nosuch from t", true)]
    [DataRow("begin try select nosuch from t end try begin catch end catch", true)]
    [DataRow("exec('select nosuch from t')", true)]
    [DataRow("select from", false)]
    public void RefusedBatchUnderXactAbort(string batch, bool rollsBack)
    {
        using var connection = WithTables().CreateOpenConnection();
        _ = connection.CreateCommand("set xact_abort on; begin tran; insert t values (1)").ExecuteNonQuery();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand(batch).ExecuteNonQuery());
        AreEqual(rollsBack ? "0 0" : "1 1", connection.CreateCommand("select concat(@@trancount, ' ', count(*)) from t").ExecuteScalar());
    }

    /// <summary>
    /// An error no <c>TRY</c> of its batch catches leaves <c>@@ERROR</c> its
    /// number, the block holding it completing nothing.
    /// </summary>
    [TestMethod]
    [DataRow("begin try create table #z (a int); insert #z values (1, 2) end try begin catch end catch", 213)]
    [DataRow("if 1 = 1 begin create table #z (a int); insert #z values (1, 2) end", 213)]
    [DataRow("set xact_abort on; if 1 = 1 begin select 1 / 0 end", 8134)]
    [DataRow("set xact_abort on; begin tran; begin try select 1 / 0 end try begin catch end catch", 3998)]
    public void ErrorEndingItsBatch_LeavesItsNumber(string batch, int number)
    {
        using var connection = WithTables().CreateOpenConnection();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand(batch).ExecuteNonQuery());
        AreEqual(number, connection.CreateCommand("select @@error").ExecuteScalar());
    }
}
