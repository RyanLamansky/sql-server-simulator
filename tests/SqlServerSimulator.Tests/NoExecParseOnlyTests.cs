using System.Data.Common;
using System.Text.RegularExpressions;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>SET NOEXEC</c> compiles each statement without running it, and a
/// <c>SET SHOWPLAN_*</c> switch does too, answering the statements' plans;
/// <c>SET PARSEONLY</c> checks a batch's syntax and neither binds nor runs it.
/// Every expectation probed 2026-09-28 against SQL Server 2025, SHOWPLAN's
/// 2026-10-26.
/// </summary>
[TestClass]
public sealed class NoExecParseOnlyTests
{
    private static DbConnection Seeded()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int primary key); insert t values (1)");
        return sim.CreateOpenConnection();
    }

    private static List<object> Results(DbConnection connection, string batch)
    {
        using var reader = connection.CreateCommand(batch).ExecuteReader();
        var values = new List<object>();
        do
        {
            while (reader.Read())
                values.Add(reader.GetValue(0));
        }
        while (reader.NextResult());
        return values;
    }

    [TestMethod]
    public void NoExec_StatementsAfterItDontRun_UntilItsTurnedOff()
    {
        using var connection = Seeded();
        CollectionAssert.AreEqual(new object[] { 2, 1 }, Results(connection, "set noexec on; select 1; insert t values (2); print 'p'; set noexec off; select 2; select count(*) from t"));
    }

    [TestMethod]
    public void NoExec_AcrossBatches()
    {
        using var connection = Seeded();
        IsEmpty(Results(connection, "set noexec on"));
        IsEmpty(Results(connection, "declare @a int = 1 / 0; select @a; raiserror('r', 16, 1); create table t2 (a int); use master"));
        IsEmpty(Results(connection, "select * from missing"));
        CollectionAssert.AreEqual(new object[] { "simulated", null! }, Results(connection, "set noexec off; select db_name(); select object_id('t2')").Select(v => v is DBNull ? null! : v).ToArray());
    }

    [TestMethod]
    public void NoExec_StillReportsCompileErrors()
    {
        using var connection = Seeded();
        _ = Results(connection, "set noexec on");
        AreEqual(207, Throws<SimulatedSqlException>(() => Results(connection, "select nosuch from t")).Number);
    }

    [TestMethod]
    public void NoExec_InAnUntakenBranch_DoesNothing()
    {
        using var connection = Seeded();
        CollectionAssert.AreEqual(new object[] { 1 }, Results(connection, "if 1 = 0 set noexec on; select 1"));
    }

    [TestMethod]
    public void NoExec_SetInAProcedure_RevertsOnReturn()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p as begin set noexec on; select 1; end");
        using var connection = sim.CreateOpenConnection();
        CollectionAssert.AreEqual(new object[] { 2 }, Results(connection, "exec p; select 2"));
    }

    [TestMethod]
    public void ShowplanXml_AnswersOneDocument_AndRunsNothing()
    {
        using var connection = Seeded();
        IsEmpty(Results(connection, "set showplan_xml on"));
        var plan = Results(connection, "select a from t where a = 1; update t set a = 5; declare @x int = 1; declare @y int; if @x = 1 print 'p'; exec sp_who");
        var document = (string)plan.Single();
        StartsWith("<ShowPlanXML xmlns=\"http://schemas.microsoft.com/sqlserver/2004/07/showplan\"", document);
        CollectionAssert.AreEqual(
            new[] { "SELECT", "UPDATE", "ASSIGN", "PRINT", "EXECUTE PROC" },
            Regex.Matches(document, "StatementType=\"([^\"]+)\"").Select(match => match.Groups[1].Value).ToArray());
        CollectionAssert.AreEqual(new object[] { 1 }, Results(connection, "set showplan_xml off; select a from t"));
    }

    [TestMethod]
    public void ShowplanText_And_ShowplanAll_ListTheStatements()
    {
        using var connection = Seeded();
        _ = Results(connection, "set showplan_text on");
        CollectionAssert.AreEqual(
            new object[] { "select a from t", "delete t", "select 1", "set @z = 1" },
            Results(connection, "select a from t; delete t; select 1; declare @z int; set @z = 1"));
        _ = Results(connection, "set showplan_text off");
        _ = Results(connection, "set showplan_all on");
        using (var reader = connection.CreateCommand("select a from t; select 1; insert t values (2)").ExecuteReader())
        {
            AreEqual(18, reader.FieldCount);
            var types = new List<string>();
            while (reader.Read())
                types.Add(reader.GetString(reader.GetOrdinal("Type")));
            CollectionAssert.AreEqual(new[] { "SELECT", "SELECT WITHOUT QUERY", "INSERT" }, types);
        }
        CollectionAssert.AreEqual(new object[] { 1 }, Results(connection, "set showplan_all off; select count(*) from t"));
    }

    [TestMethod]
    public void Showplan_StillReportsCompileErrors()
    {
        using var connection = Seeded();
        _ = Results(connection, "set showplan_xml on");
        AreEqual(207, Throws<SimulatedSqlException>(() => Results(connection, "select nosuch from t")).Number);
    }

    [TestMethod]
    public void ParseOnly_GovernsItsWholeBatch_AndTheNextOnes()
    {
        using var connection = Seeded();
        IsEmpty(Results(connection, "select 1; set parseonly on; select 2"));
        IsEmpty(Results(connection, "select nosuch from missing; insert t values (5)"));
        AreEqual(156, Throws<SimulatedSqlException>(() => Results(connection, "select from")).Number);
        CollectionAssert.AreEqual(new object[] { 1, 5432 }, Results(connection, "set parseonly off; select count(*) from t; select @@options"));
    }

    /// <summary>A dynamic batch's own leaves the whole of it unrun, and its caller as it was (probed 2026-12-31 against SQL Server 2025).</summary>
    [TestMethod]
    public void ParseOnly_InADynamicBatch_GovernsThatBatchAlone()
    {
        using var connection = Seeded();
        CollectionAssert.AreEqual(new object[] { 7 }, Results(connection, "exec ('select 5; set parseonly on; select 6'); select 7"));
        CollectionAssert.AreEqual(new object[] { 7 }, Results(connection, "exec sp_executesql N'set parseonly on; insert t values (9)'; select 7"));
        CollectionAssert.AreEqual(new object[] { 1 }, Results(connection, "select count(*) from t"));
        AreEqual(156, Throws<SimulatedSqlException>(() => Results(connection, "exec ('set parseonly on; select from')")).Number);
    }

    [TestMethod]
    [DataRow("create procedure p as set parseonly on", "p")]
    [DataRow("-- lead\ncreate procedure p as\nselect 1\nset parseonly off", "p")]
    [DataRow("create function f() returns int as\nbegin\n  set parseonly on\n  return 1\nend", "f")]
    [Description("Real reports it at line 0 wherever the SET sits (probed 2026-09-28 against SQL Server 2025).")]
    public void ParseOnly_InAModule_RaisesMsg1059_AtLineZero(string sql, string procedure)
    {
        var error = new Simulation().AssertSqlError(sql, 1059);
        AreEqual(0, error.LineNumber);
        AreEqual(procedure, error.Procedure);
    }
}
