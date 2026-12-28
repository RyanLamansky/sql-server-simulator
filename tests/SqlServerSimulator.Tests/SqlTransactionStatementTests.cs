using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// Tests for SQL-text transaction control: <c>BEGIN TRANSACTION</c>,
/// <c>COMMIT</c>, <c>ROLLBACK</c> (no savepoint), and <c>@@TRANCOUNT</c>.
/// EF Core never emits these — it uses SqlClient's API path — so this is
/// hand-written-SQL fidelity. Probe-confirmed against SQL Server 2025
/// (2026-05-08): nesting via TRANCOUNT (BEGIN increments; COMMIT decrements;
/// ROLLBACK without a savepoint name zeroes regardless of depth);
/// COMMIT / ROLLBACK without an active tx raise Msg 3902 / 3903 verbatim.
/// </summary>
[TestClass]
public sealed class SqlTransactionStatementTests
{
    private static DbConnection NewSeededConnection()
    {
        var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("create table t (id int primary key, val int)").ExecuteNonQuery();
        return conn;
    }

    [TestMethod]
    public void BeginCommit_PersistsWrites()
    {
        using var conn = NewSeededConnection();
        _ = conn.CreateCommand("""
            begin transaction;
            insert t values (1, 10);
            commit
            """).ExecuteNonQuery();
        AreEqual(1, CountRows(conn, "t"));
    }

    [TestMethod]
    public void BeginRollback_UndoesWrites()
    {
        using var conn = NewSeededConnection();
        _ = conn.CreateCommand("""
            begin transaction;
            insert t values (1, 10);
            rollback
            """).ExecuteNonQuery();
        AreEqual(0, CountRows(conn, "t"));
    }

    [TestMethod]
    public void TranCount_TracksNestingDepth()
    {
        using var conn = NewSeededConnection();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());

        _ = conn.CreateCommand("begin transaction").ExecuteNonQuery();
        AreEqual(1, conn.CreateCommand("select @@trancount").ExecuteScalar());

        _ = conn.CreateCommand("begin tran").ExecuteNonQuery();
        AreEqual(2, conn.CreateCommand("select @@trancount").ExecuteScalar());

        _ = conn.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(1, conn.CreateCommand("select @@trancount").ExecuteScalar());

        _ = conn.CreateCommand("commit transaction").ExecuteNonQuery();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    // Probe-confirmed: only the outermost COMMIT actually commits. Inner COMMITs
    // just decrement TRANCOUNT — the writes survive an outer ROLLBACK only if the
    // OUTER level commits too. Here we inner-COMMIT then outer-ROLLBACK; everything
    // must rollback.
    [TestMethod]
    public void NestedBeginCommit_InnerCommitDoesNotPersist()
    {
        using var conn = NewSeededConnection();
        _ = conn.CreateCommand("""
            begin transaction;
            insert t values (1, 10);
            begin transaction;
            insert t values (2, 20);
            commit
            """).ExecuteNonQuery();
        AreEqual(1, conn.CreateCommand("select @@trancount").ExecuteScalar());
        _ = conn.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(0, CountRows(conn, "t"));
    }

    [TestMethod]
    public void RollbackWithoutSavepoint_WipesAllNestingLevels()
    {
        using var conn = NewSeededConnection();
        _ = conn.CreateCommand("""
            begin transaction;
            insert t values (1, 10);
            begin transaction;
            insert t values (2, 20);
            rollback
            """).ExecuteNonQuery();

        AreEqual(0, CountRows(conn, "t"));
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    // BEGIN TRANSACTION my_tx — name is cosmetic; matches SQL Server.
    [TestMethod]
    public void BeginTransaction_AcceptsName()
    {
        using var conn = NewSeededConnection();
        _ = conn.CreateCommand("begin transaction my_tx").ExecuteNonQuery();
        AreEqual(1, conn.CreateCommand("select @@trancount").ExecuteScalar());
        _ = conn.CreateCommand("commit transaction my_tx").ExecuteNonQuery();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void CommitWork_RollbackWork_AcceptedAsAnsiVariants()
    {
        using var conn = NewSeededConnection();
        _ = conn.CreateCommand("""
            begin transaction;
            commit work
            """).ExecuteNonQuery();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());

        _ = conn.CreateCommand("""
            begin transaction;
            rollback work
            """).ExecuteNonQuery();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void Commit_WithoutActiveTx_RaisesMsg3902()
    {
        using var conn = NewSeededConnection();
        var ex = Throws<SimulatedSqlException>(() => _ = conn.CreateCommand("commit").ExecuteNonQuery());
        AreEqual(3902, ex.Number);
    }

    [TestMethod]
    public void Rollback_WithoutActiveTx_RaisesMsg3903()
    {
        using var conn = NewSeededConnection();
        var ex = Throws<SimulatedSqlException>(() => _ = conn.CreateCommand("rollback").ExecuteNonQuery());
        AreEqual(3903, ex.Number);
    }

    [TestMethod]
    public void SqlClientApi_AndSqlText_ShareTheSameTransaction()
    {
        // SqlClient API BeginTransaction → TRANCOUNT 1.
        // SQL BEGIN inside → TRANCOUNT 2.
        // SQL COMMIT → TRANCOUNT 1.
        // API tx.Commit() → TRANCOUNT 0, persists writes.
        using var conn = NewSeededConnection();
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        object? TranCount()
        {
            cmd.CommandText = "select @@trancount";
            return cmd.ExecuteScalar();
        }
        AreEqual(1, TranCount());

        cmd.CommandText = "begin transaction";
        _ = cmd.ExecuteNonQuery();
        AreEqual(2, TranCount());

        cmd.CommandText = "insert t values (1, 10)";
        _ = cmd.ExecuteNonQuery();

        cmd.CommandText = "commit";
        _ = cmd.ExecuteNonQuery();
        AreEqual(1, TranCount());

        tx.Commit();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
        AreEqual(1, CountRows(conn, "t"));
    }

    [TestMethod]
    public void BeginTran_SkippedBranch_DoesNotOpenTransaction()
    {
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("if 1=0 begin tran").ExecuteNonQuery();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void SaveTran_SkippedBranch_DoesNotRecordSavepoint()
    {
        // No active tx; the un-taken branch must short-circuit before the
        // active-tx lookup that would otherwise throw.
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("if 1=0 save tran my_sp").ExecuteNonQuery();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void RollbackTranNamed_SkippedBranch_DoesNotThrow()
    {
        // Without skip mode, ROLLBACK TRAN <name> with no active tx raises
        // Msg 3903; the un-taken branch short-circuits before that.
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("if 1=0 rollback tran my_sp").ExecuteNonQuery();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void RollbackTran_UnknownSavepoint_IsMsg6401()
    {
        // Probed against SQL Server 2025 (2026-08-05): Msg 6401 class 16 state
        // 1, the name echoed exactly as written, and the transaction survives.
        // With no transaction open at all it is Msg 3903 instead (below).
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("begin tran").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            conn.CreateCommand("rollback tran nosuch").ExecuteNonQuery());
        AreEqual(6401, ex.Number);
        AreEqual("Cannot roll back nosuch. No transaction or savepoint of that name was found.", ex.Message);
        AreEqual(16, ex.Class);
        AreEqual(1, ex.State);
        AreEqual(1, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void RollbackTranNamed_NoTransaction_IsMsg3903()
    {
        using var conn = new Simulation().CreateOpenConnection();
        var ex = Throws<SimulatedSqlException>(() =>
            conn.CreateCommand("rollback tran nosuch").ExecuteNonQuery());
        AreEqual(3903, ex.Number);
    }

    // --- WITH MARK: the mark itself has no home, its diagnostics do ---

    [TestMethod]
    public void WithMark_NamedTransaction_OpensTheTransaction()
    {
        using var conn = NewSeededConnection();
        AreEqual(1, conn.CreateCommand("begin tran t1 with mark 'a mark'; select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void WithMark_DescriptionIsOptional()
    {
        using var conn = NewSeededConnection();
        AreEqual(1, conn.CreateCommand("begin tran t1 with mark; select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void WithMark_TakesAVariableDescription()
    {
        using var conn = NewSeededConnection();
        AreEqual(1, conn.CreateCommand("declare @m varchar(32) = 'mk'; begin tran t1 with mark @m; select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void WithMark_TakesAVariableTransactionName()
    {
        using var conn = NewSeededConnection();
        AreEqual(1, conn.CreateCommand("declare @v varchar(32) = 'tx'; begin tran @v with mark 'm'; select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void WithMark_CommitsAndRollsBackLikeAnyOtherTransaction()
    {
        using var conn = NewSeededConnection();
        _ = conn.CreateCommand("begin tran t1 with mark 'm'; insert t values (1, 10); commit tran t1").ExecuteNonQuery();
        AreEqual(1, CountRows(conn, "t"));
        _ = conn.CreateCommand("begin tran t2 with mark 'm2'; insert t values (2, 20); rollback").ExecuteNonQuery();
        AreEqual(1, CountRows(conn, "t"));
    }

    [TestMethod]
    public void WithMark_UnnamedTransaction_ReportsMsg3901AndLeavesTrancountAlone()
    {
        using var conn = NewSeededConnection();
        var exception = Throws<SimulatedSqlException>(
            () => conn.CreateCommand("begin transaction with mark 'm'").ExecuteNonQuery());
        AreEqual(3901, exception.Number);
        AreEqual("The transaction name must be specified when it is used with the mark option.", exception.Message);
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void WithMark_SecondMarkedBegin_RaisesTheSeverity10Msg3920()
    {
        using var conn = NewSeededConnection();
        var messages = new List<string>();
        ((SimulatedDbConnection)conn).InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Message));
        AreEqual(2, conn.CreateCommand("begin tran t1 with mark 'm'; begin tran t2 with mark 'm2'; select @@trancount").ExecuteScalar());
        _ = conn.CreateCommand("rollback").ExecuteNonQuery();
        Contains("The WITH MARK option only applies to the first BEGIN TRAN WITH MARK statement. The option is ignored.", messages);
    }

    [TestMethod]
    public void WithMark_NestedUnderAnUnmarkedTransaction_IsSilent()
    {
        using var conn = NewSeededConnection();
        var messages = new List<string>();
        ((SimulatedDbConnection)conn).InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Message));
        AreEqual(2, conn.CreateCommand("begin tran t1; begin tran t2 with mark 'm2'; select @@trancount").ExecuteScalar());
        _ = conn.CreateCommand("rollback").ExecuteNonQuery();
        IsEmpty(messages);
    }

    [TestMethod]
    public void With_WithoutMark_IsASyntaxError()
    {
        using var conn = NewSeededConnection();
        AreEqual(102, Throws<SimulatedSqlException>(
            () => conn.CreateCommand("begin tran t1 with nothing").ExecuteNonQuery()).Number);
    }

    /// <summary>
    /// <c>BEGIN DISTRIBUTED TRAN[SACTION]</c> asks the coordinator for a
    /// transaction remote resources could enlist in. Nothing here is remote, so
    /// it opens the ordinary local transaction — which is what real does until
    /// something actually enlists: probe-confirmed (2026-08-08) that the two
    /// spellings match on <c>@@TRANCOUNT</c>, on nesting in either order, on
    /// <c>XACT_STATE</c>, and on <c>COMMIT</c> / <c>ROLLBACK</c>.
    /// </summary>
    [TestMethod]
    [DataRow("begin distributed tran")]
    [DataRow("begin distributed transaction")]
    [DataRow("begin distributed transaction mytx")]
    [DataRow("declare @n varchar(30) = 't1'; begin distributed transaction @n")]
    public void BeginDistributedTransaction_OpensALocalTransaction(string begin)
    {
        using var conn = NewSeededConnection();
        AreEqual(1, conn.CreateCommand($"{begin}; select @@trancount").ExecuteScalar());
        AreEqual((short)1, conn.CreateCommand("select xact_state()").ExecuteScalar());
        _ = conn.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(0, conn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void BeginDistributedTransaction_NestsWithTheLocalForm()
    {
        using var conn = NewSeededConnection();
        AreEqual(2, conn.CreateCommand("begin tran; begin distributed tran; select @@trancount").ExecuteScalar());
        _ = conn.CreateCommand("commit; commit").ExecuteNonQuery();
        AreEqual(2, conn.CreateCommand("begin distributed tran; begin tran; select @@trancount").ExecuteScalar());
        _ = conn.CreateCommand("commit; commit").ExecuteNonQuery();
    }

    [TestMethod]
    public void BeginDistributedTransaction_RollbackUndoesItsWrites()
    {
        using var conn = NewSeededConnection();
        _ = conn.CreateCommand("begin distributed transaction; insert t values (1, 10); rollback").ExecuteNonQuery();
        AreEqual(0, CountRows(conn, "t"));
    }

    /// <summary>The unnamed <c>WITH MARK</c> refusal follows too (Msg 3901).</summary>
    [TestMethod]
    public void BeginDistributedTransaction_WithUnnamedMark_RaisesMsg3901()
    {
        using var conn = NewSeededConnection();
        AreEqual(3901, Throws<SimulatedSqlException>(
            () => conn.CreateCommand("begin distributed transaction with mark 'x'").ExecuteNonQuery()).Number);
    }

    // A row that grows past its page is forwarded, and growing again moves the
    // forward; rolling the transaction back restores the original row through
    // both moves (probed 2026-09-25 against SQL Server 2025).
    [TestMethod]
    public void Rollback_RestoresARowForwardedTwice()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table fw (id int, v varchar(8000)); insert fw select value, replicate('a', 190) from generate_series(1, 40)");
        AreEqual("7500d", simulation.ExecuteScalar("""
            begin tran
            update fw set v = replicate('b', 3000) where id = 5
            update fw set v = replicate('c', 6000) where id = 5
            update fw set v = replicate('d', 7500) where id = 5
            select concat(len(v), left(v, 1)) from fw where id = 5
            rollback
            """));
        AreEqual("190a|40|7600", simulation.ExecuteScalar("select concat((select concat(len(v), left(v, 1)) from fw where id = 5), '|', count(*), '|', sum(len(v))) from fw"));
    }

    /// <summary>
    /// A statement writing a table reads @@TRANCOUNT one higher, counting the
    /// transaction real opens for it — auto-commit's included — while a table
    /// variable write and a plain read don't (probed 2026-09-26 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert x values (@@trancount); select n from x", 2)]
    [DataRow("insert x select @@trancount; select n from x", 2)]
    [DataRow("begin tran; insert x values (@@trancount); commit; select n from x", 2)]
    [DataRow("begin tran; begin tran; insert x values (@@trancount); commit; commit; select n from x", 3)]
    [DataRow("declare @t table (n int); insert @t values (@@trancount); select n from @t", 0)]
    [DataRow("insert x values (1); select top 1 @@trancount from x", 0)]
    public void TranCount_InsideAWrite_CountsItsTransaction(string sql, int expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"create table x (n int); {sql}"));

    [TestMethod]
    public void SaveTransactionWithoutOne_IsMsg628()
        => new Simulation().AssertSqlError("save tran x", 628, "Cannot issue SAVE TRANSACTION when there is no active transaction.");

    /// <summary>It ends its batch, and one that called it, where ROLLBACK's and COMMIT's own errors let the batch go on.</summary>
    [TestMethod]
    [DataRow("save tran x", 0)]
    [DataRow("exec('save tran x')", 0)]
    [DataRow("rollback", 1)]
    [DataRow("commit", 1)]
    public void WithoutATransaction_WhichErrorsEndTheBatch(string statement, int rows)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (i int)");
        _ = Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery($"{statement}; insert t values (1)"));
        AreEqual(rows, simulation.ExecuteScalar("select count(*) from t"));
    }
    // ---- probed 2026-10-02 against SQL Server 2025 ----

    [TestMethod]
    public void SavepointAndCommitNames_TakeAVariable()
        => AreEqual("1|0", new Simulation().ExecuteScalar("""
            declare @s varchar(40) = 'sv', @n varchar(10) = 'x';
            begin tran @n; save tran @s; rollback tran @s;
            declare @after int = @@trancount;
            commit tran @n;
            select concat(@after, '|', @@trancount)
            """));

    [TestMethod]
    public void TransactionNameOfANonStringVariable_Msg3914()
        => new Simulation().AssertSqlError("declare @n int = 5; begin tran @n", 3914,
            "The data type \"int\" is invalid for transaction names or savepoint names. Allowed data types are char, varchar, nchar, varchar(max), nvarchar, and nvarchar(max).");

    [TestMethod]
    [DataRow("begin tran; commit with (delayed_durability = on); select @@trancount")]
    [DataRow("begin tran; commit tran with (delayed_durability = off); select @@trancount")]
    public void CommitWithDelayedDurability_Commits(string commandText)
        => AreEqual(0, new Simulation().ExecuteScalar(commandText));

    [TestMethod]
    public void UnknownIsolationLevel_Msg102()
        => new Simulation().ValidateSyntaxError("set transaction isolation level bogus", "bogus");
}
