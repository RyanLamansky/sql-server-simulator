using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// An <c>sp_executesql</c> scope — a command carrying parameters — that ends
/// with <c>@@TRANCOUNT</c> other than it began with answers Msg 266 after its
/// results, as a procedure does (probed 2026-09-30 against SQL Server 2025).
/// A plain batch is judged by nothing.
/// </summary>
[TestClass]
public sealed class AdHocScopeTransactionCountTests
{
    private static SimulatedSqlException Run(DbConnectionHolder holder, string text)
        => Throws<SimulatedSqlException>(() => holder.Execute(text, static command => command.ExecuteNonQuery()));

    private sealed class DbConnectionHolder(Simulation simulation) : IDisposable
    {
        private readonly System.Data.Common.DbConnection connection = simulation.CreateOpenConnection();

        public object? Execute(string text) => this.Execute(text, static command => command.ExecuteScalar());

        public object? Execute(string text, Func<System.Data.Common.DbCommand, object?> execute)
        {
            using var command = this.connection.CreateCommand(text);
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@zz";
            parameter.Value = 1;
            _ = command.Parameters.Add(parameter);
            return execute(command);
        }

        public object? Plain(string text) => this.connection.CreateCommand(text).ExecuteScalar();

        public void Dispose() => this.connection.Dispose();
    }

    [TestMethod]
    [DataRow("begin tran; select 1", 0, 1)]
    [DataRow("begin tran; begin tran; select 1", 0, 2)]
    [DataRow("begin tran; select 1/0; select 2", 0, 1)]
    public void AnOpenedTransaction_Is266_AfterTheResults(string body, int previous, int current)
    {
        using var holder = new DbConnectionHolder(new Simulation());
        var error = Run(holder, body);
        AreEqual(266, error.Errors[^1].Number);
        AreEqual($"Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. Previous count = {previous}, current count = {current}.", error.Errors[^1].Message);
    }

    [TestMethod]
    public void ACommitOrRollbackOfTheCallersTransaction_IsJudgedToo()
    {
        using var holder = new DbConnectionHolder(new Simulation());
        _ = holder.Plain("begin tran");
        AreEqual(1, holder.Execute("select @@trancount"));
        AreEqual(266, Run(holder, "rollback").Number);
        AreEqual(0, holder.Plain("select @@trancount"));
    }

    [TestMethod]
    public void BalancedRolledBackAndImplicit_RaiseNothing()
    {
        using var holder = new DbConnectionHolder(new Simulation());
        AreEqual(0, holder.Execute("begin tran; commit; select @@trancount"));
        AreEqual(0, holder.Execute("begin tran; begin tran; rollback; select @@trancount"));
        AreEqual(1, holder.Execute("set implicit_transactions on; create table #t (a int); insert #t values (1); select @@trancount"));
    }

    [TestMethod]
    public void APlainBatch_IsNotJudged()
    {
        using var holder = new DbConnectionHolder(new Simulation());
        AreEqual(1, holder.Plain("begin tran; select @@trancount"));
        AreEqual(1, holder.Plain("select @@trancount"));
    }

    /// <summary>
    /// A name resolved as it runs, which ends a called body, leaves the count
    /// to be told behind it, at its line, and in <c>@@ERROR</c> — but not where
    /// a <c>TRY</c> outside the body catches it or <c>XACT_ABORT</c> rolls back
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("begin tran; insert nope values (1)", "208:1 266:1", "266 1")]
    [DataRow("begin try begin tran;\ninsert nope values (1) end try begin catch select 1 end catch", "208:2 266:2", "266 1")]
    [DataRow("exec p", "208:3 266:3 266:0", "266 1")]
    [DataRow("exec p; exec p", "208:3 266:3 208:3 266:3 266:0", "266 2")]
    [DataRow("insert t exec p", "208:3 266:3 266:0", "266 1")]
    [DataRow("exec ('begin tran; insert nope values (1)')", "208:1 266:1 266:0", "266 1")]
    [DataRow("exec sp_executesql N'begin tran; insert nope values (1)'", "208:1 266:1 266:0", "266 1")]
    [DataRow("begin try exec p end try begin catch rollback end catch", "", "0 0")]
    [DataRow("set xact_abort on; begin tran; insert nope values (1)", "208:1", "208 0")]
    [DataRow("set implicit_transactions on; begin tran; insert nope values (1)", "208:1", "208 2")]
    public void ANameMissingAsItRuns_LeavesTheCountBehindIt(string body, string errors, string left)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int)", "create procedure p as\nbegin tran\ninsert nope values (1)");
        using var holder = new DbConnectionHolder(simulation);
        var sent = "";
        try
        {
            _ = holder.Execute(body, static command => command.ExecuteNonQuery());
        }
        catch (SimulatedSqlException error)
        {
            sent = string.Join(' ', error.Errors.Select(static entry => $"{entry.Number}:{entry.LineNumber}"));
        }
        AreEqual(left, holder.Plain("select concat(@@error, ' ', @@trancount)"));
        AreEqual(errors, sent);
    }

    [TestMethod]
    public void ATriggersRollback_EndsTheBatchWith3609_AndNo266()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int)");
        simulation.ExecuteBatches("create trigger tr on t after insert as begin raiserror('nope', 16, 1); rollback; end");
        using var holder = new DbConnectionHolder(simulation);
        _ = holder.Plain("begin tran");
        var error = Run(holder, "insert t values (1)");
        AreEqual(50000, error.Errors[0].Number);
        AreEqual(3609, error.Errors[1].Number);
        AreEqual(2, error.Errors.Count);
    }
}
