using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// Tests for local temp tables (<c>#foo</c>) and global temp tables (<c>##foo</c>).
/// Covers session-scoped storage for local temps, instance-wide visibility for
/// global temps, cross-batch persistence within a connection, cross-connection
/// isolation (local) / sharing (global), auto-drop at connection close, DROP
/// TABLE semantics (regular + temp, IF EXISTS, Msg 3701), three-part-name
/// acceptance in DROP, identity / SCOPE_IDENTITY across DML, transactional
/// CREATE / DROP undo. Behavior probed against SQL Server 2025 (2026-05-11).
/// </summary>
[TestClass]
public sealed class TempTableTests
{
    /// <summary>A name dropped in an open transaction is free once it commits (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("drop table #a")]
    [DataRow("alter table #a drop constraint zz")]
    public void NamedConstraint_DroppedInATransaction_IsWaitedFor(string drop)
    {
        var sim = new Simulation();
        using var first = sim.CreateOpenConnection();
        using var second = sim.CreateOpenConnection();
        _ = first.CreateCommand($"create table #a (id int constraint zz primary key, v int); begin tran; {drop}").ExecuteNonQuery();
        const string create = "set lock_timeout 20; create table #b (id int constraint zz primary key)";
        AreEqual(1222, Throws<SimulatedSqlException>(() => second.CreateCommand(create).ExecuteNonQuery()).Number);
        _ = first.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(2714, Throws<SimulatedSqlException>(() => second.CreateCommand(create).ExecuteNonQuery()).Number);
        _ = first.CreateCommand($"begin tran; {drop}; commit").ExecuteNonQuery();
        _ = second.CreateCommand(create).ExecuteNonQuery();
    }

    /// <summary>A named constraint of a temp table shares tempdb's namespace with every session's (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("create table #b (id int constraint zz primary key)")]
    [DataRow("create table #a (id int constraint ZZ check (id > 0))")]
    [DataRow("create table #b (id int not null); alter table #b add constraint zz primary key (id)")]
    [DataRow("create table #b (id int not null); alter table #b add v int constraint zz default 1")]
    [DataRow("create table ##b (id int constraint zz default 1)")]
    public void NamedConstraint_CollidesWithAnotherSessionsTempTable(string sql)
    {
        var sim = new Simulation();
        using var first = sim.CreateOpenConnection();
        using var second = sim.CreateOpenConnection();
        _ = first.CreateCommand("create table #a (id int constraint zz primary key)").ExecuteNonQuery();
        var error = Throws<SimulatedSqlException>(() => second.CreateCommand(sql).ExecuteNonQuery());
        AreEqual(2714, error.Number);
        _ = second.CreateCommand("drop table if exists #b; create table #c (id int primary key); create table t (id int constraint zz primary key)").ExecuteNonQuery();
        _ = first.CreateCommand("drop table #a").ExecuteNonQuery();
        _ = second.CreateCommand(sql).ExecuteNonQuery();
    }

    private static void Exec(DbConnection conn, string sql) =>
        _ = conn.CreateCommand(sql).ExecuteNonQuery();

    private static int ExecRows(DbConnection conn, string sql) =>
        conn.CreateCommand(sql).ExecuteNonQuery();

    private static void ExecInTx(DbConnection conn, DbTransaction tx, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        _ = cmd.ExecuteNonQuery();
    }

    [TestMethod]
    public void CreateInsertSelect_HappyPath()
    {
        using var conn = new Simulation().CreateOpenConnection();
        AreEqual(-1, ExecRows(conn, "create table #t (id int, name varchar(20))"));
        AreEqual(2, ExecRows(conn, "insert #t values (1, 'a'), (2, 'b')"));
        AreEqual(2, CountRows(conn, "#t"));
    }

    /// <summary>
    /// A temp table's CREATE moves no schema version, so a batch that named
    /// one compiles again rather than reusing the compile it passed while the
    /// table was missing: the second run's binder error stops it before its
    /// first statement, as on SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void ABatchNamingATempTable_CompilesAgainstTheOneThatExistsWhenItRuns()
    {
        using var conn = new Simulation().CreateOpenConnection();
        const string batch = "select 1 as ran; select a from #t";
        using (var reader = conn.CreateCommand(batch).ExecuteReader())
        {
            IsTrue(reader.Read());
            AreEqual(208, Throws<SimulatedSqlException>(() => reader.NextResult()).Number);
        }
        Exec(conn, "create table #t (b int)");
        AreEqual(207, Throws<SimulatedSqlException>(() => conn.CreateCommand(batch).ExecuteReader()).Number);
    }

    [TestMethod]
    public void PersistsAcrossBatchesInSameConnection()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (id int)");
        Exec(conn, "insert #t values (1)");
        Exec(conn, "insert #t values (2)");
        AreEqual(2, CountRows(conn, "#t"));
    }

    [TestMethod]
    public void AutoDroppedOnConnectionClose()
    {
        var sim = new Simulation();
        using (var conn = sim.CreateOpenConnection())
        {
            Exec(conn, "create table #t (id int)");
            Exec(conn, "insert #t values (1)");
        }
        using var conn2 = sim.CreateOpenConnection();
        var ex = Throws<SimulatedSqlException>(() => Exec(conn2, "select * from #t"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void CrossConnectionIsolation()
    {
        var sim = new Simulation();
        using var a = sim.CreateOpenConnection();
        using var b = sim.CreateOpenConnection();
        Exec(a, "create table #shared (id int)");
        Exec(a, "insert #shared values (10)");
        var ex = Throws<SimulatedSqlException>(() => Exec(b, "select * from #shared"));
        AreEqual(208, ex.Number);
        Exec(b, "create table #shared (id int)");
        Exec(b, "insert #shared values (20)");
        AreEqual(10, (int)a.CreateCommand("select id from #shared").ExecuteScalar()!);
        AreEqual(20, (int)b.CreateCommand("select id from #shared").ExecuteScalar()!);
    }

    [TestMethod]
    public void DropTable_TempTable_RemovesIt()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (id int)");
        AreEqual(-1, ExecRows(conn, "drop table #t"));
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "select * from #t"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void DropTable_RegularTable_RemovesIt()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table t (id int)");
        AreEqual(-1, ExecRows(conn, "drop table t"));
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "select * from t"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void DropTable_Missing_RaisesMsg3701()
    {
        using var conn = new Simulation().CreateOpenConnection();
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "drop table #missing"));
        AreEqual(3701, ex.Number);
        AreEqual("Cannot drop the table '#missing', because it does not exist or you do not have permission.", ex.Message);
    }

    [TestMethod]
    public void DropTable_MissingRegular_RaisesMsg3701()
    {
        // The regular (non-temp) missing-table path raises the same Msg 3701
        // St 5 as the temp path above — probe-confirmed verbatim wording
        // against SQL Server 2025.
        using var conn = new Simulation().CreateOpenConnection();
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "drop table missing_regular"));
        AreEqual(3701, ex.Number);
        AreEqual("Cannot drop the table 'missing_regular', because it does not exist or you do not have permission.", ex.Message);
    }

    [TestMethod]
    public void DropTable_IfExists_Missing_IsSilent()
    {
        using var conn = new Simulation().CreateOpenConnection();
        AreEqual(-1, ExecRows(conn, "drop table if exists #missing"));
        AreEqual(-1, ExecRows(conn, "drop table if exists missing_regular"));
    }

    [TestMethod]
    public void DropTable_Qualified_TempName_AcceptsAndIgnoresQualifier()
    {
        // Probe-confirmed: real SQL Server resolves `tempdb..#foo`,
        // `tempdb.dbo.#foo`, and even `claude..#foo` all to the session's
        // #foo. The simulator strips the qualifier on # names.
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (id int)");
        AreEqual(-1, ExecRows(conn, "drop table tempdb..#t"));
        Exec(conn, "create table #t2 (id int)");
        AreEqual(-1, ExecRows(conn, "drop table tempdb.dbo.#t2"));
    }

    [TestMethod]
    public void DropTable_CommaList()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #a (id int)");
        Exec(conn, "create table #b (id int)");
        AreEqual(-1, ExecRows(conn, "drop table #a, #b"));
        AreEqual(208, Throws<SimulatedSqlException>(() => Exec(conn, "select * from #a")).Number);
        AreEqual(208, Throws<SimulatedSqlException>(() => Exec(conn, "select * from #b")).Number);
    }

    [TestMethod]
    public void DuplicateCreate_RaisesMsg2714()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #dup (id int)");
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "create table #dup (id int)"));
        AreEqual(2714, ex.Number);
        AreEqual("There is already an object named '#dup' in the database.", ex.Message);
    }

    [TestMethod]
    public void IdentityAndScopeIdentity_WorkOnTempTable()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #id (id int identity primary key, name varchar(10))");
        Exec(conn, "insert #id (name) values ('a')");
        Exec(conn, "insert #id (name) values ('b')");
        AreEqual(2m, (decimal)conn.CreateCommand("select scope_identity()").ExecuteScalar()!);
        AreEqual(2, CountRows(conn, "#id"));
    }

    [TestMethod]
    public void DropAndRecreate_SameName_DifferentSchema()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (id int)");
        Exec(conn, "insert #t values (1)");
        Exec(conn, "drop table #t");
        Exec(conn, "create table #t (id int, name varchar(10))");
        Exec(conn, "insert #t values (2, 'b')");
        AreEqual(1, CountRows(conn, "#t"));
    }

    [TestMethod]
    public void JoinAcrossTwoTempTables()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #x (id int, v int)");
        Exec(conn, "create table #y (id int, w int)");
        Exec(conn, "insert #x values (1, 10), (2, 20)");
        Exec(conn, "insert #y values (1, 100), (2, 200)");
        AreEqual(220, (int)conn.CreateCommand("select x.v + y.w from #x x join #y y on x.id = y.id where x.id = 2").ExecuteScalar()!);
    }

    [TestMethod]
    public void BareHashIsValidTempTableName()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table # (id int)");
        Exec(conn, "insert # values (1), (2)");
        AreEqual(2, CountRows(conn, "#"));
    }

    [TestMethod]
    public void Transaction_RollbackUndoesInsertIntoTempTable()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (id int)");
        using (var tx = conn.BeginTransaction())
        {
            ExecInTx(conn, tx, "insert #t values (1), (2)");
            tx.Rollback();
        }
        AreEqual(0, CountRows(conn, "#t"));
    }

    [TestMethod]
    public void Transaction_RollbackUndoesCreateTableTemp()
    {
        // Probe-confirmed: CREATE TABLE #foo inside BEGIN TRAN + ROLLBACK
        // leaves #foo gone on real SQL Server.
        using var conn = new Simulation().CreateOpenConnection();
        using (var tx = conn.BeginTransaction())
        {
            ExecInTx(conn, tx, "create table #created_in_tx (id int)");
            tx.Rollback();
        }
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "select * from #created_in_tx"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void Transaction_RollbackRestoresDroppedTempTable()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (id int)");
        Exec(conn, "insert #t values (1), (2)");
        using (var tx = conn.BeginTransaction())
        {
            ExecInTx(conn, tx, "drop table #t");
            tx.Rollback();
        }
        AreEqual(2, CountRows(conn, "#t"));
    }

    [TestMethod]
    public void Transaction_CommitKeepsTempTableCreation()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using (var tx = conn.BeginTransaction())
        {
            ExecInTx(conn, tx, "create table #kept (id int)");
            tx.Commit();
        }
        Exec(conn, "insert #kept values (1)");
        AreEqual(1, CountRows(conn, "#kept"));
    }

    [TestMethod]
    public void GlobalTemp_CrossSession_Visible()
    {
        var sim = new Simulation();
        using var a = sim.CreateOpenConnection();
        using var b = sim.CreateOpenConnection();
        Exec(a, "create table ##g (id int)");
        Exec(a, "insert ##g values (10)");
        AreEqual(10, (int)b.CreateCommand("select id from ##g").ExecuteScalar()!);
        Exec(b, "insert ##g values (20)");
        AreEqual(2, CountRows(a, "##g"));
    }

    [TestMethod]
    public void GlobalTemp_DropFromNonOwnerSession_Works()
    {
        // Probe-confirmed: any session can drop another's ##foo.
        var sim = new Simulation();
        using var owner = sim.CreateOpenConnection();
        using var other = sim.CreateOpenConnection();
        Exec(owner, "create table ##g (id int)");
        Exec(other, "drop table ##g");
        var ex = Throws<SimulatedSqlException>(() => Exec(owner, "select * from ##g"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void GlobalTemp_AutoDroppedOnOwnerDisconnect()
    {
        // Probe-confirmed against SQL Server 2025 (pooling disabled): ##foo
        // dropped unconditionally when the creating session disconnects,
        // regardless of other sessions' references.
        var sim = new Simulation();
        using var witness = sim.CreateOpenConnection();
        using (var owner = sim.CreateOpenConnection())
        {
            Exec(owner, "create table ##g (id int)");
            Exec(owner, "insert ##g values (1)");
            AreEqual(1, CountRows(witness, "##g"));
        }
        var ex = Throws<SimulatedSqlException>(() => Exec(witness, "select * from ##g"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void GlobalTemp_DuplicateCreate_RaisesMsg2714()
    {
        var sim = new Simulation();
        using var a = sim.CreateOpenConnection();
        using var b = sim.CreateOpenConnection();
        Exec(a, "create table ##dup (id int)");
        var ex = Throws<SimulatedSqlException>(() => Exec(b, "create table ##dup (id int)"));
        AreEqual(2714, ex.Number);
        AreEqual("There is already an object named '##dup' in the database.", ex.Message);
    }

    [TestMethod]
    public void GlobalTemp_BareDoubleHash_IsValidName()
    {
        // Probe-confirmed: real SQL Server accepts ## (length 2) as a table name.
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table ## (id int)");
        Exec(conn, "insert ## values (1), (2)");
        AreEqual(2, CountRows(conn, "##"));
    }

    [TestMethod]
    public void GlobalTemp_QualifierIgnored()
    {
        // Probe-confirmed: `tempdb..##q` and `tempdb.dbo.##q` both resolve to
        // the same global temp regardless of qualifier shape.
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table ##q (id int)");
        Exec(conn, "insert ##q values (5)");
        AreEqual(5, (int)conn.CreateCommand("select id from tempdb..##q").ExecuteScalar()!);
        AreEqual(5, (int)conn.CreateCommand("select id from tempdb.dbo.##q").ExecuteScalar()!);
    }

    [TestMethod]
    public void GlobalTemp_RollbackUndoesCreate()
    {
        var sim = new Simulation();
        using var owner = sim.CreateOpenConnection();
        using var other = sim.CreateOpenConnection();
        using (var tx = owner.BeginTransaction())
        {
            ExecInTx(owner, tx, "create table ##rb (id int)");
            tx.Rollback();
        }
        // Visible to neither session after rollback.
        var ex = Throws<SimulatedSqlException>(() => Exec(owner, "select * from ##rb"));
        AreEqual(208, ex.Number);
        AreEqual(208, Throws<SimulatedSqlException>(() => Exec(other, "select * from ##rb")).Number);
    }

    [TestMethod]
    public void GlobalTemp_RollbackRestoresDropped()
    {
        var sim = new Simulation();
        using var owner = sim.CreateOpenConnection();
        Exec(owner, "create table ##rd (id int)");
        Exec(owner, "insert ##rd values (1), (2)");
        using (var tx = owner.BeginTransaction())
        {
            ExecInTx(owner, tx, "drop table ##rd");
            tx.Rollback();
        }
        AreEqual(2, CountRows(owner, "##rd"));
    }

    [TestMethod]
    public void GlobalTemp_Truncate_FromAnySession()
    {
        var sim = new Simulation();
        using var owner = sim.CreateOpenConnection();
        using var other = sim.CreateOpenConnection();
        Exec(owner, "create table ##t (id int)");
        Exec(owner, "insert ##t values (1), (2), (3)");
        Exec(other, "truncate table ##t");
        AreEqual(0, CountRows(owner, "##t"));
    }

    // Module-scoped temp-table lifetime: a local #temp created inside a
    // procedure / trigger / dynamic-SQL body is dropped when that module
    // exits, not left on the session. Probe-confirmed against SQL Server 2025
    // (2026-07-23) — a following statement sees Msg 208, and a re-entrant call
    // re-creates the name without a Msg 2714 collision. Visibility down the
    // call stack (a nested module sees an enclosing module's temp) is
    // preserved.

    [TestMethod]
    public void ProcCreatedTemp_NotVisibleAfterProcReturns()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create procedure dbo.p as begin create table #pt (a int); insert #pt values (1); end");
        Exec(conn, "exec dbo.p");
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "select * from #pt"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void ProcCreatingTemp_CalledTwice_NoCollision()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create procedure dbo.p as begin create table #pt (a int); insert #pt values (1); select count(*) from #pt; end");
        Exec(conn, "exec dbo.p");
        // Without module scoping the second call would raise Msg 2714 (the
        // first call's #pt lingering on the session).
        AreEqual(1, conn.CreateCommand("exec dbo.p").ExecuteScalar());
    }

    [TestMethod]
    public void ProcSelectIntoTemp_NotVisibleAfterProcReturns()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create procedure dbo.p as begin select 1 a into #si; end");
        Exec(conn, "exec dbo.p");
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "select * from #si"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void NestedProc_SeesEnclosingProcTemp_ThenBothDropAtExit()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create procedure dbo.inner_p as begin select count(*) from #outer; end");
        Exec(conn, "create procedure dbo.outer_p as begin create table #outer (a int); insert #outer values (1), (2); exec dbo.inner_p; end");
        // The nested proc sees the enclosing proc's temp during execution.
        AreEqual(2, conn.CreateCommand("exec dbo.outer_p").ExecuteScalar());
        // After the outer proc returns the session no longer sees it.
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "select * from #outer"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void DynamicSqlCreatedTemp_NotVisibleAfterExec()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "exec ('create table #e (a int); insert #e values (5)')");
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "select * from #e"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void TriggerCreatedTemp_NotVisibleAfterTriggerFires()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table dbo.t (id int)");
        Exec(conn, "create trigger dbo.tr on dbo.t after insert as begin create table #trg (a int); insert #trg values (1); end");
        Exec(conn, "insert dbo.t values (10)");
        var ex = Throws<SimulatedSqlException>(() => Exec(conn, "select * from #trg"));
        AreEqual(208, ex.Number);
    }

    [TestMethod]
    public void SessionCreatedTemp_PersistsAcrossStatements()
    {
        // The module-scoping change must not affect session-level temps.
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #s (a int)");
        Exec(conn, "insert #s values (1), (2)");
        AreEqual(2, CountRows(conn, "#s"));
    }

    // A nested scope may create a #temp its caller already has: its own hides
    // the caller's until it's dropped or the scope ends (probed 2026-09-24
    // against SQL Server 2025).

    [TestMethod]
    public void NestedScope_ShadowsCallersTemp_ThenCallersIsVisibleAgain()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (a int); insert #t values (1)");
        Exec(conn, "create procedure dbo.inner_p as select count(*) from #t");
        Exec(conn, "create procedure dbo.p as begin create table #t (a int); insert #t values (2), (3), (4); exec dbo.inner_p; end");

        // Real compiles the inner batch against the caller's #t, so a column
        // only the inner table has would be Msg 207 on both engines; counts
        // tell the tables apart instead.
        using var reader = conn.CreateCommand("exec ('create table #t (b int); insert #t values (8), (9); select count(*) from #t'); exec dbo.p; select count(*) from #t").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(2, reader.GetInt32(0));
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(3, reader.GetInt32(0));
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
    }

    [TestMethod]
    public void NestedScope_DroppingItsOwn_LeavesTheCallersVisibleAndIntact()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (a int); insert #t values (1)");
        AreEqual(1, conn.CreateCommand("exec ('create table #t (b int); drop table #t; select a from #t')").ExecuteScalar());
        AreEqual(1, CountRows(conn, "#t"));
    }

    [TestMethod]
    public void NestedScope_CanDropTheCallersTemp()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (a int)");
        Exec(conn, "exec ('drop table #t')");
        AreEqual(208, Throws<SimulatedSqlException>(() => Exec(conn, "select * from #t")).Number);
    }

    [TestMethod]
    public void NestedScope_SameNameTwice_RaisesMsg2714()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (a int)");
        AreEqual(2714, Throws<SimulatedSqlException>(() => Exec(conn, "exec ('create table #t (b int); create table #t (c int)')")).Number);
    }

    [TestMethod]
    public void Rollback_UndoesAShadowingCreateAndAShadowedDrop()
    {
        using var conn = new Simulation().CreateOpenConnection();
        Exec(conn, "create table #t (a int); insert #t values (1)");
        // The rollback brings back the inner, empty table rather than the caller's.
        AreEqual(0, conn.CreateCommand("exec ('create table #t (b int); begin tran; drop table #t; rollback; select count(*) from #t')").ExecuteScalar());
        Exec(conn, "begin tran; exec ('drop table #t'); rollback");
        AreEqual(1, CountRows(conn, "#t"));
    }

    // ---- tempdb's catalog (probed 2026-09-24; padded names 2026-10-06) ----

    [TestMethod]
    [DataRow("select count(*) from tempdb.sys.columns where object_id = object_id('tempdb..#t')", 2)]
    [DataRow("select count(*) from tempdb.sys.tables where name like '#t[_]%' and len(name) = 128 and object_id = object_id('tempdb..#t')", 1)]
    [DataRow("select count(*) from tempdb.sys.tables where name = '#t'", 0)]
    [DataRow("select count(*) from tempdb.information_schema.columns where table_name like '#t[_]%'", 2)]
    [DataRow("select count(*) from tempdb.sys.objects where parent_object_id = object_id('tempdb..#t') and type = 'PK'", 1)]
    [DataRow("select count(*) from tempdb.sys.objects where object_id = object_id('tempdb..#t') and type = 'U'", 1)]
    [DataRow("select count(*) from tempdb.sys.indexes where object_id = object_id('tempdb..#t') and is_primary_key = 1", 1)]
    [DataRow("select col_length('tempdb..#t', 'y')", 3)]
    [DataRow("select count(*) from sys.tables where name like '#t%'", 0)]
    public void TempdbCatalog_ListsTheSessionsTempTable(string query, int expected)
        => AreEqual(expected, Convert.ToInt32(new Simulation().ExecuteScalar($"create table #t (x int primary key, y varchar(3)); {query}"), System.Globalization.CultureInfo.InvariantCulture));

    [TestMethod]
    public void TempdbCatalog_NamesATempTableById()
        => AreEqual("#t_|128|dbo", new Simulation().ExecuteScalar("""
            create table #t (x int);
            select concat(left(object_name(object_id('tempdb..#t'), db_id('tempdb')), 3), '|', len(object_name(object_id('tempdb..#t'), db_id('tempdb'))), '|', object_schema_name(object_id('tempdb..#t'), db_id('tempdb')))
            """));

    /// <summary>
    /// A table variable is listed in <c>tempdb</c> under its <c>#</c>-and-hex
    /// name and object id (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void TempdbCatalog_ListsTheBatchsTableVariables()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            declare @t table (a int);
            select count(*) from tempdb.sys.tables
            where name like '#[0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]' and object_id < 0
            """));

    [TestMethod]
    public void TempdbCatalog_ListsGlobalTempTables()
        => AreEqual(1, new Simulation().ExecuteScalar("create table ##g (a int); select count(*) from tempdb.sys.tables where name = '##g'"));

    /// <summary>
    /// A local temp table's system-named constraint takes the first eight
    /// characters of its underscore-padded name (probed 2026-09-26 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    public void ASystemNamedConstraint_PadsTheTempTableName()
        => StartsWith("PK__#t______", (string)new Simulation().ExecuteScalar("create table #t (id int primary key); select name from tempdb.sys.key_constraints")!);

    /// <summary>A temp table's Msg 208 is at state 0 (probed 2026-10-01 against SQL Server 2025).</summary>
    [TestMethod]
    public void MissingTempTable_RaisesMsg208AtState0()
    {
        var ex = new Simulation().AssertSqlError("exec ('create table #d (a int)'); select * from #d", 208);
        AreEqual(0, ex.Errors[0].State);
    }

    /// <summary>A view's body can't read a temp table (Msg 4508), nor can a function's (Msg 2772) (probed 2026-10-01).</summary>
    [TestMethod]
    [DataRow("create view v as select a from #t", 4508)]
    [DataRow("create function f() returns int as begin return (select count(*) from #t) end", 2772)]
    [DataRow("create function f() returns table as return (select a from #t)", 2772)]
    public void ModuleOverTempTable_IsRefused(string module, int number)
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        _ = connection.CreateCommand("create table #t (a int)").ExecuteNonQuery();
        AreEqual(number, Throws<SimulatedSqlException>(() => connection.CreateCommand(module).ExecuteNonQuery()).Number);
    }

    [TestMethod]
    public void TruncateTable_OnAView_RaisesMsg4708()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int)", "create view v as select a from t");
        _ = simulation.AssertSqlError("truncate table v", 4708);
    }

    /// <summary>OBJECT_ID finds a temp table by its name inside tempdb (probed 2026-10-06 against SQL Server 2025).</summary>
    [TestMethod]
    public void ObjectId_FindsATempTableByItsInternalName()
        => AreEqual(0, new Simulation().ExecuteScalar("""
            create table #t (a int);
            select object_id('tempdb..' + (select name from tempdb.sys.tables where object_id = object_id('tempdb..#t'))) - object_id('tempdb..#t')
            """));

    /// <summary>tempdb's sp_columns lists the session's #temp table under its name inside tempdb (probed 2026-10-06 against SQL Server 2025).</summary>
    [TestMethod]
    public void TempdbSpColumns_ListsTheSessionsTempTable()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table #t (a int)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("exec tempdb..sp_columns '#t'").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(128, reader.GetString(2).Length);
        AreEqual("a", reader.GetString(3));
    }

    /// <summary>
    /// <c>sys.dm_tran_locks</c> lists a temp table's locks in tempdb: a
    /// global one's row, key and page locks as any table's, a local one's object
    /// lock, which a write holds in X to the transaction's end (probed
    /// 2026-10-09 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void TempTableLocks_ListedInTempdb()
    {
        var sim = new Simulation();
        using var writer = sim.CreateOpenConnection();
        using var observer = sim.CreateOpenConnection();
        Exec(writer, "create table ##g (k int primary key, v int); insert ##g values (1, 0), (2, 0); create table #l (k int primary key, v int); insert #l values (1, 0)");
        var spid = writer.CreateCommand("select @@spid").ExecuteScalar();
        Exec(writer, "begin tran; update ##g set v = 1 where k = 1; update #l set v = 1");
        CollectionAssert.AreEqual(
            new[] { "2 KEY X", "2 OBJECT IX", "2 OBJECT X", "2 PAGE IX" },
            observer.CreateCommand($"""
                select string_agg(concat(resource_database_id, ' ', resource_type, ' ', request_mode), '|') within group (order by resource_type, request_mode)
                from sys.dm_tran_locks where request_session_id = {spid} and resource_type <> 'DATABASE'
                """).ExecuteScalar()!.ToString()!.Split('|'));
        Exec(writer, "rollback");
    }

    /// <summary>
    /// Every statement naming a temporary table ignores a database part with
    /// the class-0 Msg 2701 at the line after the name, as a read does (probed
    /// 2026-10-16 against SQL Server 2025).
    /// </summary>
    /// <summary>
    /// A query or write naming, with a database part, a temporary table its
    /// batch creates is compiled again as it runs, which repeats its Msg 2701;
    /// a batch run again on its cached plan sends neither (probed 2026-10-17
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ReadOfATableItsBatchCreates_RepeatsMsg2701AsItRecompiles_OnceForTheText()
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        var notes = new List<int>();
        ((SimulatedDbConnection)connection).InfoMessage += (_, e) => notes.AddRange(e.Errors.Cast<SimulatedError>().Select(error => error.Number));
        const string batch = "create table #t (a int); insert master..#t values (1); select a from master..#t; drop table #t";
        AreEqual(1, connection.CreateCommand(batch).ExecuteScalar());
        AreEqual(4, notes.Count(number => number == 2701));
        notes.Clear();
        AreEqual(1, connection.CreateCommand(batch).ExecuteScalar());
        IsEmpty(notes);
    }

    [TestMethod]
    public void DefinitionAndMaintenanceStatements_IgnoreADatabasePart_WithMsg2701()
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        var notes = new List<string>();
        ((SimulatedDbConnection)connection).InfoMessage += (_, e) => notes.AddRange(e.Errors.Cast<SimulatedError>().Select(error => $"{error.Number}@{error.LineNumber}:{error.Message}"));
        foreach (var sql in (ReadOnlySpan<string>)[
            "create table nosuch.dbo.#t (a int identity, b int)",
            "select 1 a into master..#s",
            "alter table master..#t add c int",
            "create index ix on master..#t (b)",
            "create statistics st on master..#t (b)",
            "update statistics master..#t",
            "alter index all on master..#t rebuild",
            "set identity_insert master..#t on",
            "truncate table master..#t",
            "drop index ix on master..#t",
            "create index ix on #t (b); drop index master..#t.ix",
            "drop table master..#t",
            "drop table if exists master..#s",
        ])
        {
            notes.Clear();
            Exec(connection, sql);
            var database = sql.Contains("nosuch", StringComparison.Ordinal) ? "nosuch" : "master";
            CollectionAssert.AreEqual(new[] { $"2701@1:Database name '{database}' ignored, referencing object in tempdb." }, notes, sql);
        }

        notes.Clear();
        Exec(connection, "create table\nmaster..#m\n(a int)");
        CollectionAssert.AreEqual(new[] { "2701@3:Database name 'master' ignored, referencing object in tempdb." }, notes);
        AreEqual(0, connection.CreateCommand("select count(*) from tempdb..#m").ExecuteScalar());
    }

    /// <summary>
    /// A temporary table's name in a message is its leaf, whatever database or
    /// schema it was written with (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert master..#nope values (1)", "Invalid object name '#nope'.")]
    [DataRow("select * from dbo.#nope", "Invalid object name '#nope'.")]
    [DataRow("delete srv.master.dbo.#nope", "Invalid object name '#nope'.")]
    [DataRow("drop table master..#nope", "Cannot drop the table '#nope', because it does not exist or you do not have permission.")]
    [DataRow("alter table master..#nope add b int", "Cannot find the object \"#nope\" because it does not exist or you do not have permissions.")]
    [DataRow("create index ix on master..#nope (a)", "Cannot find the object \"#nope\" because it does not exist or you do not have permissions.")]
    [DataRow("set identity_insert master..#nope on", "Cannot find the object \"#nope\" because it does not exist or you do not have permissions.")]
    [DataRow("drop index ix on master..#nope", "Cannot drop the index '#nope.ix', because it does not exist or you do not have permission.")]
    public void QualifiedTemporaryName_IsNamedByItsLeaf(string sql, string message) =>
        AreEqual(message, Throws<SimulatedSqlException>(() => new Simulation().ExecuteNonQuery(sql)).Errors.First(static error => error.Class > 0).Message);

    /// <summary>
    /// A server part where a table is created, dropped, indexed or altered is
    /// Msg 117 as the batch compiles, temporary or not; an <c>ALTER TABLE</c>
    /// going on to a column adds Msg 102 near its name (probed 2026-10-16
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table srv.master.dbo.#t (a int)", "srv.master.dbo.#t", new[] { 117 })]
    [DataRow("create table srv.master.dbo.t (a int)", "srv.master.dbo.t", new[] { 117 })]
    [DataRow("select 1 a into srv.master.dbo.#y", "srv.master.dbo.#y", new[] { 117 })]
    [DataRow("drop table srv.master.dbo.t", "srv.master.dbo.t", new[] { 117 })]
    [DataRow("create index i on srv.master.dbo.#t (a)", "srv.master.dbo.#t", new[] { 117 })]
    [DataRow("alter table srv.master.dbo.t add constraint ck check (1 = 1)", "srv.master.dbo.t", new[] { 117 })]
    [DataRow("alter table srv.master.dbo.t add c int", "srv.master.dbo.t", new[] { 117, 102 })]
    [DataRow("alter table srv.master.dbo.#t drop column c", "srv.master.dbo.#t", new[] { 117, 102 })]
    public void ServerPart_OnATableDefinition_IsMsg117(string sql, string name, int[] numbers)
    {
        var simulation = new Simulation();
        var error = Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery($"{sql}\nselect 1/0"));
        CollectionAssert.AreEqual(numbers, Numbers(error));
        AreEqual($"The object name '{name}' contains more than the maximum number of prefixes. The maximum is 2.", error.Errors[0].Message);
        if (numbers.Length > 1)
            AreEqual("Incorrect syntax near 'c'.", error.Errors[1].Message);
    }

    /// <summary>
    /// <c>DBCC CHECKIDENT</c>'s string finds a temporary table through
    /// <c>tempdb</c> alone (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void CheckIdent_FindsATemporaryTableThroughTempdbAlone()
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        Exec(connection, "create table #c (a int identity)");
        Exec(connection, "dbcc checkident ('tempdb..#c')");
        var error = Throws<SimulatedSqlException>(() => Exec(connection, "dbcc checkident ('master..#c')"));
        AreEqual((2501, "Cannot find a table or object with the name \"master..#c\". Check the system catalog."), (error.Number, error.Message));
    }
}
