using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Phase 3 — SNAPSHOT isolation + READ_COMMITTED_SNAPSHOT (MVCC) tests.
/// Covers <c>ALTER DATABASE ... SET ALLOW_SNAPSHOT_ISOLATION/READ_COMMITTED_SNAPSHOT</c>
/// state flips, Msg 3952 rejection when SI is used before ALLOW_SNAPSHOT_ISOLATION
/// is turned on, the per-tx snapshot acquired at first user-table read,
/// reader visibility against committed prior versions, Msg 3960
/// update-conflict detection (with auto-rollback semantic), and RCSI's
/// per-statement snapshot for default-RC reads. Each probe-confirmed
/// wording assertion pins the verbatim text matched against the live
/// SQL Server 2025 reference (2026-05-14).
/// </summary>
[TestClass]
public sealed class SnapshotIsolationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void AlterDatabase_SetAllowSnapshotIsolationOn_AcceptsBareName()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            alter database simulated set allow_snapshot_isolation on;
            select 1
            """));

    [TestMethod]
    public void AlterDatabase_SetAllowSnapshotIsolationOn_AcceptsCurrent()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            alter database current set allow_snapshot_isolation on;
            select 1
            """));

    [TestMethod]
    public void AlterDatabase_SetReadCommittedSnapshotOn_AcceptsBareName()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            alter database simulated set read_committed_snapshot on;
            select 1
            """));

    [TestMethod]
    public void Msg3952_SnapshotIsoOnUserTable_WithAllowSnapshotIsolationOff_ThrowsVerbatim()
        => new Simulation().AssertSqlError("""
            create table t (id int not null primary key, v int);
            insert t values (1, 100);
            set transaction isolation level snapshot;
            begin tran;
            select v from t where id = 1;
            commit
            """,
            3952,
            "Snapshot isolation transaction failed accessing database 'simulated' because snapshot isolation is not allowed in this database. Use ALTER DATABASE to allow snapshot isolation.");

    [TestMethod]
    public void Msg3952_SnapshotIsoOnSystemCatalog_DoesNotFire()
    {
        // Reading sys.objects under an SI session with ASI=OFF must NOT
        // raise Msg 3952 — probe-confirmed real SQL Server only gates user-
        // table access by the flag, not system catalogs.
        var count = (int)new Simulation().ExecuteScalar("""
            set transaction isolation level snapshot;
            select count(*) from sys.objects
            """)!;
        Assert.IsGreaterThanOrEqualTo(0, count);
    }

    [TestMethod]
    public void SnapshotIso_AfterAsiOn_ReadsUserTableSuccessfully()
        => AreEqual(100, new Simulation().ExecuteScalar("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100);
            set transaction isolation level snapshot;
            begin tran;
            select v from t where id = 1
            """));

    [TestMethod]
    public void SnapshotReader_SeesPriorCommittedVersion_AfterConcurrentUpdate()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100)
            """);

        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();

        // RC concurrent update commits while the SI tx is open.
        using (var rcConn = sim.CreateOpenConnection())
            _ = rcConn.CreateCommand("update t set v = 200 where id = 1").ExecuteNonQuery();

        // SI tx still sees its snapshot's value (100), not the post-update 200.
        var siRead = siConn.CreateCommand("select v from t where id = 1").ExecuteScalar();
        AreEqual(100, siRead);

        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
    }

    [TestMethod]
    public void Msg3960_SnapshotWriter_OnConcurrentCommittedUpdate_ThrowsVerbatimAndAutoRollsBack()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100)
            """);

        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();

        using (var rcConn = sim.CreateOpenConnection())
            _ = rcConn.CreateCommand("update t set v = 200 where id = 1").ExecuteNonQuery();

        // SI writer tries to update the same row — the live version was
        // committed by another tx after our snapshot, so Msg 3960 fires.
        var ex = Throws<SimulatedSqlException>(() =>
            siConn.CreateCommand("update t set v = 300 where id = 1").ExecuteNonQuery());
        AreEqual(3960, ex.Number);
        AreEqual("Snapshot isolation transaction aborted due to update conflict. You cannot use snapshot isolation to access table 'dbo.t' directly or indirectly in database 'simulated' to update, delete, or insert the row that has been modified or deleted by another transaction. Retry the transaction or change the isolation level for the update/delete statement.", ex.Message);

        // Probe-confirmed auto-rollback: @@TRANCOUNT drops to 0.
        AreEqual(0, siConn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void Msg3960_SnapshotDelete_OnConcurrentCommittedUpdate_Throws()
    {
        // SI session does a DELETE on a row another tx updated since our
        // snapshot — Msg 3960 fires. The flip side (SI updating a row
        // another tx deleted) needs heap-iteration over tombstoned slots
        // to surface the SI row; deferred. See locking.md for the gap.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100)
            """);

        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();

        using (var rcConn = sim.CreateOpenConnection())
            _ = rcConn.CreateCommand("update t set v = 200 where id = 1").ExecuteNonQuery();

        var ex = Throws<SimulatedSqlException>(() =>
            siConn.CreateCommand("delete from t where id = 1").ExecuteNonQuery());
        AreEqual(3960, ex.Number);
    }

    /// <summary>A MERGE's update and delete actions judge the conflict as UPDATE and DELETE do.</summary>
    [TestMethod]
    [DataRow("merge t using (values (1)) s(id) on t.id = s.id when matched then update set v = 300;")]
    [DataRow("merge t using (values (1)) s(id) on t.id = s.id when matched then delete;")]
    public void Msg3960_SnapshotMerge_OnConcurrentCommittedUpdate_Throws(string merge)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100)
            """);

        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();

        using (var rcConn = sim.CreateOpenConnection())
            _ = rcConn.CreateCommand("update t set v = 200 where id = 1").ExecuteNonQuery();

        AreEqual(3960, Throws<SimulatedSqlException>(() => siConn.CreateCommand(merge).ExecuteNonQuery()).Number);
        AreEqual(200, sim.ExecuteScalar("select v from t where id = 1"));
    }

    [TestMethod]
    public void RcsiReader_SeesCommittedValue_NotBlockedByUncommittedWriter()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set read_committed_snapshot on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100)
            """);

        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set v = 999 where id = 1").ExecuteNonQuery();

        // Without RCSI, the reader would block. With RCSI on the reader sees
        // the committed pre-write value (100) without waiting.
        using var reader = sim.CreateOpenConnection();
        var seen = reader.CreateCommand("select v from t where id = 1").ExecuteScalar();
        AreEqual(100, seen);

        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public void Rcsi_PerStatementSnapshot_SeesUpdatedValueOnNextStatement()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set read_committed_snapshot on;
            create table t (id int not null primary key, v int);
            insert t values (1, 1)
            """);

        using var rcConn = sim.CreateOpenConnection();
        _ = rcConn.CreateCommand("begin tran").ExecuteNonQuery();
        var first = rcConn.CreateCommand("select v from t where id = 1").ExecuteScalar();
        AreEqual(1, first);

        using (var w = sim.CreateOpenConnection())
            _ = w.CreateCommand("update t set v = 2 where id = 1").ExecuteNonQuery();

        // Per-statement snapshot — the next read in the same tx sees the
        // new committed value (RCSI semantic, distinct from full SI which
        // would still return 1).
        var second = rcConn.CreateCommand("select v from t where id = 1").ExecuteScalar();
        AreEqual(2, second);

        _ = rcConn.CreateCommand("commit").ExecuteNonQuery();
    }

    [TestMethod]
    public void AlterDatabase_AllowSnapshotIsolation_OnThenOff_ReturnsToRejection()
        => new Simulation().AssertSqlError("""
            alter database current set allow_snapshot_isolation on;
            alter database current set allow_snapshot_isolation off;
            create table t (id int);
            insert t values (1);
            set transaction isolation level snapshot;
            select id from t
            """,
            3952);

    [TestMethod]
    public void SnapshotReader_BetweenCommitted_SeesCommittedOldValue_AfterMultipleUpdates()
    {
        // Sequential committed UPDATEs build a chain; SI reader takes its
        // snapshot at first read, before further writes; subsequent reads
        // continue to see the snapshot's value.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 10)
            """);

        using var siConn = sim.CreateOpenConnection();
        // First read takes the snapshot at v=10.
        var first = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();
        AreEqual(10, first);

        using (var w = sim.CreateOpenConnection())
            _ = w.CreateCommand("update t set v = 20 where id = 1").ExecuteNonQuery();
        using (var w = sim.CreateOpenConnection())
            _ = w.CreateCommand("update t set v = 30 where id = 1").ExecuteNonQuery();

        // SI snapshot still sees 10.
        var second = siConn.CreateCommand("select v from t where id = 1").ExecuteScalar();
        AreEqual(10, second);

        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
    }

    [TestMethod]
    public void SnapshotReader_SeesDeletedRow_AfterConcurrentCommittedDelete()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100), (2, 200), (3, 300)
            """);

        using var siConn = sim.CreateOpenConnection();
        // First read takes the snapshot at all 3 rows visible.
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from t").ExecuteScalar();

        using (var rc = sim.CreateOpenConnection())
            _ = rc.CreateCommand("delete from t where id = 2").ExecuteNonQuery();

        // SI snapshot still sees the deleted row's pre-delete payload.
        var v = siConn.CreateCommand("select v from t where id = 2").ExecuteScalar();
        AreEqual(200, v);
        var count = siConn.CreateCommand("select count(*) from t").ExecuteScalar();
        AreEqual(3, count);

        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
    }

    [TestMethod]
    public void Msg3960_SnapshotUpdate_OnRcDeletedRow_ThrowsWithAutoRollback()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100)
            """);

        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();

        using (var rc = sim.CreateOpenConnection())
            _ = rc.CreateCommand("delete from t where id = 1").ExecuteNonQuery();

        // SI snapshot still sees id=1; UPDATE on it must raise Msg 3960
        // (not silently succeed with 0 affected rows).
        var ex = Throws<SimulatedSqlException>(() =>
            siConn.CreateCommand("update t set v = 999 where id = 1").ExecuteNonQuery());
        AreEqual(3960, ex.Number);
        AreEqual(0, siConn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void Msg3960_SnapshotDelete_OnRcDeletedRow_Throws()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100)
            """);

        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();

        using (var rc = sim.CreateOpenConnection())
            _ = rc.CreateCommand("delete from t where id = 1").ExecuteNonQuery();

        var ex = Throws<SimulatedSqlException>(() =>
            siConn.CreateCommand("delete from t where id = 1").ExecuteNonQuery());
        AreEqual(3960, ex.Number);
    }

    [TestMethod]
    public void SnapshotReader_AfterCommit_SeesNewBaseline()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 1)
            """);

        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();

        using (var w = sim.CreateOpenConnection())
            _ = w.CreateCommand("update t set v = 2 where id = 1").ExecuteNonQuery();
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();

        // After committing the SI tx, a fresh SI tx takes a new snapshot
        // and sees v = 2.
        var fresh = siConn.CreateCommand("begin tran; select v from t where id = 1").ExecuteScalar();
        AreEqual(2, fresh);
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
    }

    // ---- one version per row per transaction (probed 2026-09-28 against SQL Server 2025) ----

    private static Simulation SnapshotFixture()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100), (2, 100)
            """);
        return sim;
    }

    [TestMethod]
    public void TwoUpdatesInOneTransaction_OlderSnapshotSeesThePreTransactionRow()
    {
        var sim = SnapshotFixture();
        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();
        using (var writer = sim.CreateOpenConnection())
            _ = writer.CreateCommand("begin tran; update t set v = 200 where id = 1; update t set v = 300 where id = 1; commit").ExecuteNonQuery();
        AreEqual(100, siConn.CreateCommand("select v from t where id = 1").ExecuteScalar());
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(300, sim.ExecuteScalar("select v from t where id = 1"));
    }

    [TestMethod]
    public void TwoUpdatesInFlight_ConcurrentSnapshotSeesThePreTransactionRow()
    {
        var sim = SnapshotFixture();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set v = 200 where id = 1; update t set v = 300 where id = 1").ExecuteNonQuery();
        using var siConn = sim.CreateOpenConnection();
        AreEqual(100, siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar());
        _ = writer.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(100, siConn.CreateCommand("select v from t where id = 1").ExecuteScalar());
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
    }

    [TestMethod]
    public void DeleteInFlight_ConcurrentSnapshotSeesTheRow()
    {
        var sim = SnapshotFixture();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; delete t where id = 1").ExecuteNonQuery();
        using var siConn = sim.CreateOpenConnection();
        AreEqual(2, siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from t").ExecuteScalar());
        AreEqual(100, siConn.CreateCommand("select v from t where id = 1").ExecuteScalar());
        _ = writer.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(2, siConn.CreateCommand("select count(*) from t").ExecuteScalar());
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(1, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public void MergeInFlight_ConcurrentSnapshotSeesThePreMergeRows()
    {
        const string rows = "select string_agg(concat(id, ':', v), ',') within group (order by id) from t";
        var sim = SnapshotFixture();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("""
            begin tran;
            merge t using (values (1, 300), (3, 300)) s (id, v) on t.id = s.id
            when matched then update set v = s.v
            when not matched then insert values (s.id, s.v)
            when not matched by source then delete;
            """).ExecuteNonQuery();
        using var siConn = sim.CreateOpenConnection();
        AreEqual("1:100,2:100", siConn.CreateCommand("set transaction isolation level snapshot; begin tran; " + rows).ExecuteScalar());
        _ = writer.CreateCommand("commit").ExecuteNonQuery();
        AreEqual("1:100,2:100", siConn.CreateCommand(rows).ExecuteScalar());
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
        AreEqual("1:300,3:300", sim.ExecuteScalar(rows));
    }

    [TestMethod]
    public void InsertThenUpdateInOneTransaction_OlderSnapshotSeesNoRow()
    {
        var sim = SnapshotFixture();
        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from t").ExecuteScalar();
        using (var writer = sim.CreateOpenConnection())
            _ = writer.CreateCommand("begin tran; insert t values (3, 1); update t set v = 2 where id = 3; commit").ExecuteNonQuery();
        AreEqual(2, siConn.CreateCommand("select count(*) from t").ExecuteScalar());
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
    }

    [TestMethod]
    public void TwoUpdatesInOneTransaction_KeepOneVersionPerRow()
    {
        var sim = SnapshotFixture();
        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();
        using (var writer = sim.CreateOpenConnection())
        {
            _ = writer.CreateCommand("""
                begin tran;
                update t set v = 200 where id = 1;
                update t set v = 300 where id = 1;
                update t set v = 400 where id = 1;
                update t set v = 500 where id = 2;
                commit
                """).ExecuteNonQuery();
        }
        AreEqual(2, sim.ExecuteScalar("select count(*) from sys.dm_tran_version_store"));
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
    }

    [TestMethod]
    public void FailedLaterUpdate_KeepsTheFirstUpdatesHistory()
    {
        var sim = SnapshotFixture();
        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();
        using (var writer = sim.CreateOpenConnection())
        {
            _ = writer.CreateCommand("begin tran; update t set v = 200 where id = 1").ExecuteNonQuery();
            _ = Throws<SimulatedSqlException>(() => writer.CreateCommand("update t set v = v / 0 where id = 1").ExecuteNonQuery());
            _ = writer.CreateCommand("commit").ExecuteNonQuery();
        }
        AreEqual(100, siConn.CreateCommand("select v from t where id = 1").ExecuteScalar());
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(200, sim.ExecuteScalar("select v from t where id = 1"));
    }

    [TestMethod]
    public void TwoUpdatesRolledBack_SnapshotAndLiveReadTheOriginal()
    {
        var sim = SnapshotFixture();
        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select v from t where id = 1").ExecuteScalar();
        using (var writer = sim.CreateOpenConnection())
            _ = writer.CreateCommand("begin tran; update t set v = 200 where id = 1; update t set v = 300 where id = 1; rollback").ExecuteNonQuery();
        AreEqual(100, siConn.CreateCommand("select v from t where id = 1").ExecuteScalar());
        _ = siConn.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(100, sim.ExecuteScalar("select v from t where id = 1"));
    }

    [TestMethod]
    [DataRow("update t set v = 300 where id = 1", "update t set id = 10 where id = 1", 2, DisplayName = "key moved")]
    [DataRow("delete t where v = 100", "update t set v = 5 where id = 1", 2, DisplayName = "row left the predicate")]
    public void Msg3960_WhenAnotherTransactionTookTheRowOutOfTheWhere(string snapshotWrite, string otherWrite, int state)
    {
        // The row the snapshot sees matches, though the live row no longer
        // does (probed 2026-09-28 against SQL Server 2025).
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, v int);
            insert t values (1, 100), (2, 200)
            """);
        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from t").ExecuteScalar();
        using (var rcConn = sim.CreateOpenConnection())
            _ = rcConn.CreateCommand(otherWrite).ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() => siConn.CreateCommand(snapshotWrite).ExecuteNonQuery());
        AreEqual((3960, (byte)state), (ex.Number, ex.State));
        AreEqual(0, siConn.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void Msg3960_OnAHeap_IsState6()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table h (id int, v int);
            insert h values (1, 100)
            """);
        using var siConn = sim.CreateOpenConnection();
        _ = siConn.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from h").ExecuteScalar();
        using (var rcConn = sim.CreateOpenConnection())
            _ = rcConn.CreateCommand("update h set v = 5 where id = 1").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() => siConn.CreateCommand("update h set v = 3 where id = 1").ExecuteNonQuery());
        AreEqual((3960, (byte)6), (ex.Number, ex.State));
    }

    private static Simulation TwoAccounts(string options = "")
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"alter database simulated set allow_snapshot_isolation on; {options} create table acc (id int primary key, bal int not null); insert acc values (1, 100), (2, 100);");
        return sim;
    }

    /// <summary>
    /// A locking hint makes a READ_COMMITTED_SNAPSHOT read a locking one: it
    /// waits out the writer and reads the row it committed, where the other
    /// hints leave it reading the version (probed 2026-10-03 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("updlock")]
    [DataRow("holdlock")]
    [DataRow("repeatableread")]
    [DataRow("readcommittedlock")]
    [DataRow("xlock")]
    public async Task Rcsi_LockingHintRead_WaitsForTheWriter(string hint)
    {
        var sim = TwoAccounts("alter database simulated set read_committed_snapshot on;");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; update acc set bal = bal + 1 where id = 1").ExecuteNonQuery();
        var read = await sim.StartBlocked(reader, $"select bal from acc with ({hint}) where id = 1", TestContext.CancellationToken);
        _ = writer.CreateCommand("commit").ExecuteNonQuery();

        AreEqual(101, (await read).Single());
    }

    [TestMethod]
    [DataRow("tablock")]
    [DataRow("readcommitted")]
    [DataRow("rowlock")]
    [DataRow("paglock")]
    [DataRow("readpast")]
    [DataRow("nowait")]
    public void Rcsi_NonLockingHintRead_ReadsTheVersion(string hint)
    {
        var sim = TwoAccounts("alter database simulated set read_committed_snapshot on;");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; update acc set bal = bal + 1 where id = 1").ExecuteNonQuery();

        AreEqual(100, reader.CreateCommand($"select bal from acc with ({hint}) where id = 1").ExecuteScalar());
        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// <c>READ UNCOMMITTED</c> reads dirty only where it takes no lock: an
    /// <c>UPDLOCK</c> read under it waits for the writer (probed 2026-10-03
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("updlock")]
    [DataRow("xlock")]
    public async Task ReadUncommitted_LockingHintRead_WaitsForTheWriter(string hint)
    {
        var sim = TwoAccounts();
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; update acc set bal = bal + 1 where id = 1").ExecuteNonQuery();
        var read = await sim.StartBlocked(reader, $"set transaction isolation level read uncommitted; select bal from acc with ({hint}) where id = 1", TestContext.CancellationToken);
        _ = writer.CreateCommand("commit").ExecuteNonQuery();

        AreEqual(101, (await read).Single());
    }

    /// <summary>
    /// Under SNAPSHOT, a read announcing an update — <c>UPDLOCK</c>,
    /// <c>XLOCK</c>, <c>TABLOCKX</c> — of a row another transaction changed
    /// since the snapshot meets the update conflict an update would (Msg
    /// 3960, ending the transaction), while a <c>SERIALIZABLE</c> one reads
    /// the latest committed row (probed 2026-10-03 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("updlock")]
    [DataRow("xlock")]
    [DataRow("tablockx")]
    public void Snapshot_UpdatingHintRead_OfARowChangedSinceTheSnapshot_IsAnUpdateConflict(string hint)
    {
        var sim = TwoAccounts();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from acc where id = 2").ExecuteScalar();
        _ = sim.ExecuteNonQuery("update acc set bal = bal + 1 where id = 1");

        AreEqual(3960, Throws<SimulatedSqlException>(() => reader.CreateCommand($"select bal from acc with ({hint}) where id = 1").ExecuteScalar()).Number);
        AreEqual(0, reader.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void Snapshot_SerializableHintRead_ReadsTheLatestCommittedRow()
    {
        var sim = TwoAccounts();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from acc where id = 2").ExecuteScalar();
        _ = sim.ExecuteNonQuery("update acc set bal = bal + 1 where id = 1");

        AreEqual(101, reader.CreateCommand("select bal from acc with (serializable) where id = 1").ExecuteScalar());
        _ = reader.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// A rollback to a savepoint keeps the transaction's earlier writes in
    /// flight: a snapshot reader still reads past them to the committed rows,
    /// where the rollback once cleared their marks with the savepoint's own.
    /// </summary>
    [TestMethod]
    [DataRow("update acc set bal = bal - 10 where id = 1; save tran s; update acc set bal = bal + 1000 where id = 1; rollback tran s")]
    [DataRow("update acc set bal = bal - 10 where id = 1; save tran s; delete acc where id = 1; rollback tran s")]
    [DataRow("insert acc values (3, 100); save tran s; update acc set bal = bal + 1000 where id = 3; rollback tran s")]
    public void SnapshotRead_AfterARollbackToASavepoint_StillReadsTheCommittedRows(string writes)
    {
        var sim = TwoAccounts();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; " + writes).ExecuteNonQuery();

        AreEqual("1:100,2:100", sim.ExecuteScalar("set transaction isolation level snapshot; begin tran; select string_agg(concat(id, ':', bal), ',') within group (order by id) from acc; commit"));
        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// An UPDATE whose WHERE reads a variable its SET list assigns meets the
    /// conflicts of the rows the variable named as it began, not of those it
    /// names once the rows are written.
    /// </summary>
    [TestMethod]
    [DataRow("declare @k int = 1; update acc set @k = @k + 1, bal = 0 output inserted.id where id between @k and @k + 1", true)]
    [DataRow("declare @k int = 2; update acc set @k = @k - 1, bal = 0 output inserted.id where id = @k", false)]
    [DataRow("declare @k int = 2; update acc set @k = @k - 1, bal = 0 where id = @k; select id from acc where bal = 0", false)]
    public void Snapshot_UpdateAssigningAVariableItsWhereReads(string update, bool conflicts)
    {
        var sim = TwoAccounts();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from acc").ExecuteScalar();
        _ = sim.ExecuteNonQuery("delete acc where id = 1");

        if (conflicts)
            AreEqual(3960, ThrowsExactly<SimulatedSqlException>(() => writer.CreateCommand(update).ExecuteScalar()).Number);
        else
            AreEqual(2, writer.CreateCommand(update).ExecuteScalar());
    }

    /// <summary>A <c>NOLOCK</c> read is dirty whatever versions its session reads, by a key as by a scan (probed 2026-12-25 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select v from t with (nolock) where id = 2")]
    [DataRow("select max(v) from t with (nolock) where id between 2 and 3")]
    [DataRow("select max(v) from t with (nolock)")]
    [DataRow("select max(b.v) from t a join t b with (nolock) on b.id = a.id where a.id > 1")]
    public void NoLockRead_ReadsNoVersion(string query)
    {
        foreach (var level in (string[])["read committed", "snapshot"])
        {
            var sim = new Simulation();
            sim.ExecuteBatches(
                "alter database simulated set read_committed_snapshot on; alter database simulated set allow_snapshot_isolation on",
                "create table t (id int not null primary key, v int not null); insert t values (1, 0), (2, 0), (3, 0)");
            using var writer = sim.CreateOpenConnection();
            _ = writer.CreateCommand("begin tran; update t set v = 5 where id = 2").ExecuteNonQuery();
            AreEqual(5, sim.ExecuteScalar($"set transaction isolation level {level}; {query}"), level);
            AreEqual(0, sim.ExecuteScalar($"set transaction isolation level {level}; {query.Replace("with (nolock)", "", StringComparison.Ordinal)}"), level);
        }
    }

    /// <summary>
    /// A joined write or MERGE in a SNAPSHOT transaction writes the rows its
    /// snapshot sees, a row put in since being none of them, and is refused only
    /// for one of those that another transaction has changed, moved or deleted
    /// since (probed 2026-12-26 against SQL Server 2025). It failed for any row
    /// put in that joined, as EF Core's ExecuteUpdate and ExecuteDelete can.
    /// </summary>
    [TestMethod]
    [DataRow("update t set v = t.v + 1 from t join s on s.id = t.id")]
    [DataRow("update t set v = t.v + 1 from s join t on t.g = s.id")]
    [DataRow("delete t from t join s on s.id = t.id where t.id < 9 or t.id > 0")]
    [DataRow("merge t using s on s.id = t.id when matched then update set v = t.v + 1;")]
    [DataRow("merge t using s on s.id = t.g when matched then delete;")]
    [DataRow("merge t using (values (99)) x (id) on x.id = t.id when not matched by source then update set v = t.v + 1;")]
    [DataRow("with c as (select * from t where v < 50) update c set v = c.v + 1 from c join s on s.id = c.id")]
    [DataRow("with j as (select t.id, t.v, s.id sid from t join s on s.id = t.id) update j set v = v + 1")]
    [DataRow("update t set v = t.v + 1 from t join (values (1), (2), (3), (9)) x (id) on x.id = t.id")]
    public void Snapshot_JoinedWriteAndMerge_WriteWhatTheSnapshotSees(string write)
    {
        foreach (var (since, conflicts) in ((string, bool)[])[("insert t values (9, 9, 1)", false), ("update t set v = v where id = 2", true), ("delete t where id = 2", true), ("update t set id = 50, g = 50 where id = 2", true)])
        {
            var sim = new Simulation();
            _ = sim.ExecuteNonQuery("alter database current set allow_snapshot_isolation on; create table t (id int not null primary key, g int not null, v int not null, index ig (g)); insert t values (1, 1, 10), (2, 2, 20), (3, 3, 30); create table s (id int not null primary key); insert s values (1), (2), (3), (9)");
            using var writer = sim.CreateOpenConnection();
            _ = writer.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from t").ExecuteScalar();
            _ = sim.ExecuteNonQuery(since);
            if (conflicts)
                AreEqual(3960, ThrowsExactly<SimulatedSqlException>(() => writer.CreateCommand(write).ExecuteNonQuery()).Number, since);
            else
                AreEqual(3, writer.CreateCommand(write).ExecuteNonQuery(), since);
        }
    }

    /// <summary>A joined write of one key by a constant meets a row gone from it since, too.</summary>
    [TestMethod]
    [DataRow("update t set v = t.v + 1 from t join (values (2)) x (id) on x.id = t.id")]
    [DataRow("delete t from t join (values (2)) x (id) on x.id = t.id")]
    public void Snapshot_JoinToOneConstantKey_MeetsARowGoneSince(string write)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("alter database current set allow_snapshot_isolation on; create table t (id int not null primary key, v int not null); insert t values (1, 10), (2, 20)");
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from t").ExecuteScalar();
        _ = sim.ExecuteNonQuery("delete t where id = 2");
        AreEqual(3960, ThrowsExactly<SimulatedSqlException>(() => writer.CreateCommand(write).ExecuteNonQuery()).Number);
    }

    /// <summary>A MERGE into a join view, or into the first rows of a table, matches what the snapshot sees too, a row gone since matched and in conflict rather than inserted again.</summary>
    [TestMethod]
    [DataRow("with j as (select t.v, t.id, s.id sid from t join s on s.id = t.id) merge j using s on s.id = j.id when matched then update set v = j.v + 1;")]
    [DataRow("with j as (select t.v, t.id, s.id sid from t join s on s.id = t.id) merge j using s on s.id = j.id and j.v < 50 when matched then update set v = j.v + 1;")]
    [DataRow("with c as (select top (3) * from t order by id) merge c using s on s.id = c.id when matched then update set v = c.v + 1 when not matched then insert values (s.id + 100, 7);")]
    public void Snapshot_MergeIntoAView_MatchesWhatTheSnapshotSees(string merge)
    {
        foreach (var since in (string[])["delete t where id = 2", "update t set v = 99 where id = 2"])
        {
            var sim = new Simulation();
            _ = sim.ExecuteNonQuery("alter database current set allow_snapshot_isolation on; create table t (id int not null primary key, v int not null); insert t values (1, 10), (2, 20), (3, 30); create table s (id int not null primary key); insert s values (1), (2), (3)");
            using var writer = sim.CreateOpenConnection();
            _ = writer.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from t").ExecuteScalar();
            _ = sim.ExecuteNonQuery(since);
            AreEqual(3960, ThrowsExactly<SimulatedSqlException>(() => writer.CreateCommand(merge).ExecuteNonQuery()).Number, since);
        }
    }

    /// <summary>A joined write by one constant key takes its transaction's snapshot when it is the first statement to read, as any other does.</summary>
    [TestMethod]
    public void Snapshot_JoinToOneConstantKey_TakesTheSnapshot()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("alter database current set allow_snapshot_isolation on; create table t (id int not null primary key, v int not null); insert t values (1, 10), (2, 20)");
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("set transaction isolation level snapshot; begin tran; update t set v = t.v + 1 from t join (values (1)) x (id) on x.id = t.id").ExecuteNonQuery();
        _ = sim.ExecuteNonQuery("update t set v = 99 where id = 2");
        AreEqual(3960, ThrowsExactly<SimulatedSqlException>(() => writer.CreateCommand("update t set v = v + 1 where id = 2").ExecuteNonQuery()).Number);
    }

    /// <summary>The rows a MERGE's TOP takes are the first by the clustered key, under SNAPSHOT as at any level.</summary>
    [TestMethod]
    [DataRow("read committed")]
    [DataRow("snapshot")]
    public void MergeTop_TakesTheFirstByTheClusteredKey(string level)
        => AreEqual("1:4 2:3", new Simulation().ExecuteScalar($"""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null, k int not null, index cx clustered (k));
            insert t values (1, 4), (2, 3), (3, 2), (4, 1);
            set transaction isolation level {level};
            merge top (2) t using (values (9)) s (id) on s.id = t.id when not matched by source then delete;
            select string_agg(concat(id, ':', k), ' ') within group (order by id) from t
            """));

    // A row another session had taken away as a seek listed the live ones, and put back by its rollback, is met all the same.
    [TestMethod]
    [DataRow("read committed", "delete t where id = 300", "id between 1 and 400")]
    [DataRow("read committed", "update t set id = 9000 where id = 300", "id between 1 and 400")]
    [DataRow("read committed", "update t set k = 2 where id = 300", "k = 1")]
    [DataRow("snapshot", "delete t where id = 300", "id between 1 and 400")]
    [DataRow("snapshot", "update t set k = 2 where id = 300", "k = 1")]
    public void RowPutBackByARollback_IsReadBySeeksBegunBefore(string level, string write, string where)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "alter database current set allow_snapshot_isolation on; alter database current set read_committed_snapshot on",
            "create table t (id int not null primary key, k int not null, s char(400) not null, index ik (k)); insert t select value, 1, 'x' from generate_series(1, 400)");
        using var writer = simulation.CreateOpenConnection();
        using var connection = simulation.CreateOpenConnection();
        _ = connection.CreateCommand($"set transaction isolation level {level}").ExecuteNonQuery();
        _ = writer.CreateCommand($"begin tran; {write}").ExecuteNonQuery();
        var ids = new HashSet<int>();
        using var reader = connection.CreateCommand($"select id, s from t where {where}").ExecuteReader();
        IsTrue(reader.Read());
        _ = ids.Add(reader.GetInt32(0));
        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
        while (reader.Read())
            IsTrue(ids.Add(reader.GetInt32(0)));
        HasCount(400, ids);
    }

    [TestMethod]
    [DataRow("delete t where id = 1; truncate table t; insert t values (5, 50)", "5")]
    [DataRow("update t set v = 0; truncate table t; insert t values (5, 50), (6, 60)", "5,6")]
    [DataRow("delete t; truncate table t; commit; begin tran; insert t values (7, 70), (8, 80)", "7,8")]
    public void RowsWrittenAfterATruncate_AreSeenByASnapshot(string batch, string ids)
    {
        foreach (var key in new[] { "id int not null primary key", "id int not null" })
        {
            var simulation = new Simulation();
            simulation.ExecuteBatches(
                "alter database current set allow_snapshot_isolation on; alter database current set read_committed_snapshot on",
                $"create table t ({key}, v int not null); insert t values (1, 10), (2, 20)",
                $"begin tran; {batch}; commit");
            AreEqual(ids, simulation.ExecuteScalar("select string_agg(id, ',') within group (order by id) from t"));
            AreEqual(ids, simulation.ExecuteScalar("set transaction isolation level snapshot; select string_agg(id, ',') within group (order by id) from t"));
        }
    }

    // Many rows into one snapshot's transaction ask of each key what has left it since: once, not once a row.
    [TestMethod]
    public void KeysTakenInASnapshot_AreJudgedByWhatLeftThem()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "alter database current set allow_snapshot_isolation on",
            "create table t (id int not null primary key, v int not null unique); insert t select value, value from generate_series(1, 5000)");
        using var connection = simulation.CreateOpenConnection();
        AreEqual(5000, connection.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from t").ExecuteScalar());
        simulation.ExecuteBatches("delete t where id > 1000");
        AreEqual(5000, connection.CreateCommand("insert t select value + 10000, value + 10000 from generate_series(1, 5000)").ExecuteNonQuery());
        AreEqual(1, connection.CreateCommand("delete t where id = 7; insert t values (7, 7); select 1").ExecuteScalar());
        var error = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert t values (0, 2000)").ExecuteNonQuery());
        AreEqual(3960, error.Number);
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void VersionsOfDeletedRows_AreCollected()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "alter database current set read_committed_snapshot on",
            "create table t (id int not null primary key, v int not null)",
            "insert t select value, 0 from generate_series(1, 2000); delete t",
            "insert t values (1, 1)");
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.dm_tran_version_store"));
        AreEqual(1, simulation.ExecuteScalar("select count(*) from t"));
    }
}
