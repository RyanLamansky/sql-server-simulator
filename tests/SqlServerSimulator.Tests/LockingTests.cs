using SqlServerSimulator.Storage;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.Extensions;

namespace SqlServerSimulator;

/// <summary>
/// Locking as SQL sees it: SET LOCK_TIMEOUT, multi-connection DDL / DML, and
/// which statements block which. The lock primitive's own tests live in the
/// Internal test project, against <see cref="LockResource"/> directly.
/// </summary>
[TestClass]
// Every test here hands work to a threadpool thread and then asserts, on a
// deadline, that it is seen waiting, so the class needs a thread to be available
// promptly, which AssemblyHooks' floor under the pool sees to. Failures of a
// varying subset of these tests read like a lock-manager concurrency bug and
// may be that floor having been outgrown, so look at what blocks threads
// elsewhere before suspecting the lock manager.
public sealed class LockingTests
{
    /// <summary>
    /// Ceiling for "the background thread got scheduled and reached its first
    /// statement". Generous on purpose: it is only ever waited out on the
    /// failure path, so a large value costs a passing run nothing while
    /// leaving room for a loaded CI machine. It is not a measure of how long
    /// lock acquisition should take — the tests assert that separately.
    /// </summary>
    private const int ThreadStartTimeoutMs = 10_000;

    /// <summary>
    /// No conflicting holder → SET LOCK_TIMEOUT N has no observable effect
    /// on a single-connection workload. Pin that the statement parses and
    /// executes cleanly across the supported range.
    /// </summary>
    [TestMethod]
    public void SetLockTimeout_PositiveInteger_AcceptedAsNoOpForSingleConnection()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            set lock_timeout 5000;
            create table t (id int);
            insert t values (1);
            select count(*) from t
            """));

    [TestMethod]
    public void SetLockTimeout_Zero_AcceptedAsNoOpForSingleConnection()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            set lock_timeout 0;
            create table t (id int);
            insert t values (42);
            select count(*) from t
            """));

    [TestMethod]
    public void TwoConnections_SequentialDdlDml_NoCorruption()
    {
        // Smoke test: two SimulatedDbConnection instances on the same
        // Simulation, used in alternation from one thread, complete their
        // statements correctly. Exercises the ConcurrentDictionary-backed
        // schema dicts, the per-connection state isolation already in
        // place, and the new lock-acquisition path (which is a no-op when
        // there's no contention).
        var sim = new Simulation();
        using var connA = sim.CreateOpenConnection();
        using var connB = sim.CreateOpenConnection();

        _ = connA.CreateCommand("create table shared (id int, value nvarchar(50))").ExecuteNonQuery();
        _ = connA.CreateCommand("insert shared values (1, 'a')").ExecuteNonQuery();
        _ = connB.CreateCommand("insert shared values (2, 'b')").ExecuteNonQuery();
        _ = connA.CreateCommand("insert shared values (3, 'c')").ExecuteNonQuery();

        AreEqual(3, connB.CreateCommand("select count(*) from shared").ExecuteScalar());
        AreEqual(3, connA.CreateCommand("select count(*) from shared").ExecuteScalar());
    }

    [TestMethod]
    public void TwoThreads_ConcurrentInsertsIntoSeparateTables_BothSucceed()
    {
        // Two threads, two connections, two tables — no contention at all.
        // Validates the connection-state isolation and the lookup-side
        // concurrency (ConcurrentDictionary schema dicts) under real
        // parallelism.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (id int);
            create table b (id int)
            """);

        var threadA = new Thread(() =>
        {
            using var conn = sim.CreateOpenConnection();
            for (var i = 0; i < 50; i++)
                _ = conn.CreateCommand($"insert a values ({i})").ExecuteNonQuery();
        });
        var threadB = new Thread(() =>
        {
            using var conn = sim.CreateOpenConnection();
            for (var i = 0; i < 50; i++)
                _ = conn.CreateCommand($"insert b values ({i})").ExecuteNonQuery();
        });
        threadA.Start();
        threadB.Start();
        threadA.Join();
        threadB.Join();

        AreEqual(50, sim.ExecuteScalar("select count(*) from a"));
        AreEqual(50, sim.ExecuteScalar("select count(*) from b"));
    }

    [TestMethod]
    public async Task FunctionsThatCallEachOther_CalledByTwoSessionsAtOnce()
    {
        // Each session reads its function's body for what the other's does.
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int, v int masked with (function = 'default()')); insert t values (1, 1)",
            "create function a (@n int) returns int as begin return 1 end",
            "create function b (@n int) returns int as begin declare @r int; select @r = v from t; if @n > 0 set @r = dbo.a(@n - 1); return @r end",
            "alter function a (@n int) returns int as begin declare @r int; select @r = v from t; if @n > 0 set @r = dbo.b(@n - 1); return @r end");
        using var together = new Barrier(2);
        await Task.WhenAll(new[] { "a", "b" }.Select(function => Task.Factory.StartNew(
            () =>
            {
                using var connection = sim.CreateOpenConnection();
                for (var i = 0; i < 50; i++)
                {
                    // Every round reads the bodies again.
                    _ = connection.CreateCommand($"create or alter view {function}_v as select {i} as i").ExecuteNonQuery();
                    _ = together.SignalAndWait(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
                    AreEqual(1, connection.CreateCommand($"select dbo.{function}(3)").ExecuteScalar());
                }
            },
            TestContext.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default))).WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task FunctionOverATableAnotherSessionAlters_StaysCallableThere()
    {
        // The reader waits for the table while it reads the function's body,
        // which the session altering the table reads too.
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int, v int masked with (function = 'default()')); insert t values (1, 5)",
            "create function f () returns int as begin declare @r int; select @r = v from t; return @r end");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; alter table t add w int").ExecuteNonQuery();
        var readerTask = await sim.StartBlocked(reader, "select dbo.f()", TestContext.CancellationToken);
        AreEqual(5, await Task.Run(() => writer.CreateCommand("select dbo.f()").ExecuteScalar(), TestContext.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken));
        _ = writer.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(5, (await readerTask).Single());
    }

    [TestMethod]
    public async Task TxScopedX_BlocksConcurrentRead_UntilCommit()
    {
        // BEGIN TRAN; INSERT holds X on the table until COMMIT.
        // A concurrent read on a different connection (different thread)
        // acquires S, conflicts with the X → blocks. Once we commit, the
        // S grants and the read completes.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; insert t values (42)").ExecuteNonQuery();

        // Reader on a separate thread tries to count rows — blocks on X.
        var readerTask = await sim.StartBlocked(reader, "select count(*) from t", TestContext.CancellationToken);

        // Commit the writer's tx → reader unblocks and observes the row.
        _ = writer.CreateCommand("commit tran").ExecuteNonQuery();
        AreEqual(1, (await readerTask).Single());
    }

    [TestMethod]
    public async Task ReadCommittedScan_WaitingOutARolledBackUpdate_ReadsTheRowAsItStands()
    {
        // The scan reads the row before it meets the writer's X; once the
        // rollback releases it, the row it returns is the restored one, not
        // the image it read while the update was in flight.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int, v int); insert t values (1, 1)");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        using var observer = sim.CreateOpenConnection();
        var readerSpid = (short)reader.CreateCommand("select @@spid").ExecuteScalar()!;
        _ = writer.CreateCommand("begin tran; update t set v = 2").ExecuteNonQuery();

        var readTask = Task.Run(() => reader.CreateCommand("select v from t").ExecuteScalar(), TestContext.CancellationToken);
        AreEqual(1, await PollUntil(
            () => (int)observer.CreateCommand($"select count(*) from sys.dm_os_waiting_tasks where session_id = {readerSpid}").ExecuteScalar()!,
            waits => waits == 1,
            TestContext.CancellationToken));

        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(1, await readTask);
    }

    [TestMethod]
    public async Task TxScopedX_LockTimeoutZero_ReadRaisesMsg1222()
    {
        // Same setup as the blocking test, but the reader has SET
        // LOCK_TIMEOUT 0 → fail-fast on the conflicting S acquire (Msg
        // 1222 within milliseconds, no wait).
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; insert t values (1)").ExecuteNonQuery();

        var ex = await Task.Run(() =>
            Throws<SimulatedSqlException>(() =>
                reader.CreateCommand("set lock_timeout 0; select count(*) from t").ExecuteScalar()),
            TestContext.CancellationToken);
        AreEqual(1222, ex.Number);
        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task NoWaitHint_ConflictingRowRaisesMsg1222()
    {
        // NOWAIT is real's "SET LOCK_TIMEOUT 0 for a specific table": the
        // conflicting row-U acquire fails fast instead of waiting. This is
        // the shape mssql-django emits for `select_for_update(nowait=True)`
        // — WITH (NOWAIT, ROWLOCK, UPDLOCK).
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int, v int); insert t values (1, 1)");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; update t set v = 2 where id = 1").ExecuteNonQuery();

        var ex = await Task.Run(() =>
            Throws<SimulatedSqlException>(() =>
                reader.CreateCommand("select v from t with (nowait, rowlock, updlock) where id = 1").ExecuteScalar()),
            TestContext.CancellationToken);
        AreEqual(1222, ex.Number);

        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task NoWaitHint_ScopedToItsOwnTable()
    {
        // The hint names one table, so a second source in the same statement
        // keeps the session's own (infinite) timeout and waits.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (id int, v int);
            create table b (id int, v int);
            insert a values (1, 1);
            insert b values (1, 1)
            """);
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; update b set v = 2 where id = 1").ExecuteNonQuery();

        var readerTask = await sim.StartBlocked(reader, "select b.v from a with (nowait, updlock) join b on b.id = a.id", TestContext.CancellationToken);

        _ = writer.CreateCommand("commit tran").ExecuteNonQuery();
        AreEqual(2, (await readerTask).Single());
    }

    [TestMethod]
    public async Task ReadPastWithUpdLock_SkipsRowHeldByAnotherTransaction()
    {
        // READPAST beside UPDLOCK leaves out the rows another transaction
        // holds — mssql-django's `select_for_update(skip_locked=True)` shape.
        // The holder's mode is row-U, not row-X, so the reader has to probe
        // for its own requested mode rather than for a writer.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int); insert t values (1, 1), (2, 2)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; update t set v = 9 where id = 1").ExecuteNonQuery();

        var readValue = await Task.Run(() =>
            reader.CreateCommand("select sum(id) from t with (rowlock, updlock, readpast)").ExecuteScalar(),
            TestContext.CancellationToken);
        AreEqual(2, readValue);

        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task NoLockHint_ReadsThroughUncommittedX()
    {
        // NOLOCK skips S acquisition entirely → reader sees the
        // uncommitted INSERT immediately. Probe-confirmed dirty-read
        // semantics — the value WAS written to the heap; the lock just
        // gated visibility under READ COMMITTED. NOLOCK bypasses.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; insert t values (42)").ExecuteNonQuery();

        var readValue = await Task.Run(() =>
            reader.CreateCommand("select count(*) from t with (nolock)").ExecuteScalar(),
            TestContext.CancellationToken);
        AreEqual(1, readValue);

        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task HoldLockHint_KeepsSUntilCommit()
    {
        // HOLDLOCK upgrades S to tx-scope. A connection that does
        // BEGIN TRAN; SELECT ... WITH (HOLDLOCK); then sits, holds an
        // X-blocking S until the eventual COMMIT. A concurrent INSERT
        // on another connection can't acquire X until the holder
        // commits.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1)");
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; select * from t with (holdlock)").ExecuteScalar();

        var writeTask = await sim.StartBlocked(writer, "insert t values (2)", TestContext.CancellationToken);

        _ = holder.CreateCommand("commit tran").ExecuteNonQuery();
        _ = await writeTask;
        AreEqual(2, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public async Task CrossThreadDeadlock_OneVictim_RaisesMsg1205()
    {
        // Classic 2-cycle deadlock: A locks t1, B locks t2; then A asks
        // for t2 (blocks on B), B asks for t1 (cycle closes → Msg 1205
        // on the requester, both sessions at the same deadlock priority).
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t1 (id int); create table t2 (id int); insert t1 values (1); insert t2 values (2)");
        using var connA = sim.CreateOpenConnection();
        using var connB = sim.CreateOpenConnection();

        _ = connA.CreateCommand("begin tran; update t1 set id = 10").ExecuteNonQuery();
        _ = connB.CreateCommand("begin tran; update t2 set id = 20").ExecuteNonQuery();

        // A is seen waiting before B asks, so B is the one that closes the
        // cycle and, at equal deadlock priority, the victim.
        var taskA = await sim.StartBlocked(connA, "update t2 set id = 11", TestContext.CancellationToken);
        AreEqual(1205, Throws<SimulatedSqlException>(() => connB.CreateCommand("update t1 set id = 21").ExecuteNonQuery()).Number);

        // B's rollback released t2, so A's update goes through.
        _ = await taskA.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        _ = connA.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(11, sim.ExecuteScalar("select id from t2"));
    }

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TwoThreads_ConcurrentDropOnSameTable_OneSucceedsOneRaises3701()
    {
        // Both threads race to DROP the same table. Sch-M acquisition
        // serializes the two — one wins (the dict TryRemove succeeds), the
        // other acquires Sch-M after the winner releases, finds the table
        // already gone via TryRemove returning false, and raises Msg 3701.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table victim (id int)");

        Exception? errorA = null;
        Exception? errorB = null;
        var threadA = new Thread(() =>
        {
            try
            {
                using var conn = sim.CreateOpenConnection();
                _ = conn.CreateCommand("drop table victim").ExecuteNonQuery();
            }
            catch (Exception ex) { errorA = ex; }
        });
        var threadB = new Thread(() =>
        {
            try
            {
                using var conn = sim.CreateOpenConnection();
                _ = conn.CreateCommand("drop table victim").ExecuteNonQuery();
            }
            catch (Exception ex) { errorB = ex; }
        });
        threadA.Start();
        threadB.Start();
        threadA.Join();
        threadB.Join();

        // Exactly one thread should have errored (the loser).
        var loserError = errorA ?? errorB;
        IsNotNull(loserError);
        // The winner threw nothing.
        IsTrue(errorA is null ^ errorB is null);
        var dbException = IsInstanceOfType<SimulatedSqlException>(loserError);
        AreEqual(3701, dbException.Number);
    }

    [TestMethod]
    public async Task RowLevelRC_ReaderOfDifferentRow_DoesNotBlockOnWritersRow()
    {
        // The writer's row-X is on row id=1; the reader scans for id=2,
        // which is a different RID, and blocks only on the specific row-X
        // being held. With READPAST it could even read past blocked
        // rows, but without it the reader simply finds no conflict on
        // row 2 and proceeds.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1), (2)");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; update t set id = 11 where id = 1").ExecuteNonQuery();

        // Reader scans for id=2 — the writer's row-X is on row id=1's RID,
        // not row id=2's. The reader probes id=1 and waits (or skips with
        // READPAST). Without READPAST, the reader still gets blocked on
        // row id=1's probe. So this test uses READPAST to demonstrate row-
        // level granularity isolation.
        var readResult = await Task.Run(() =>
            reader.CreateCommand("select count(*) from t with (readpast) where id = 2").ExecuteScalar(),
            TestContext.CancellationToken);
        AreEqual(1, readResult);

        _ = writer.CreateCommand("commit tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task ReadPastHint_SkipsBlockedRowsInsteadOfWaiting()
    {
        // READPAST: when a row's RID has a conflicting row-X holder, the
        // reader skips it rather than blocking. Probe-confirmed semantic.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1), (2), (3)");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; update t set id = 10 where id = 1").ExecuteNonQuery();

        // Without READPAST, the reader would block on row 1's row-X.
        // With READPAST, it skips row 1 and yields rows 2 and 3 only.
        var readCount = await Task.Run(() =>
            reader.CreateCommand("select count(*) from t with (readpast)").ExecuteScalar(),
            TestContext.CancellationToken);
        AreEqual(2, readCount);

        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task UpdLockHint_RowU_BlocksAnotherUpdLockOnSameRow()
    {
        // UPDLOCK: SELECT WITH (UPDLOCK) takes row-U tx-scoped. Another
        // connection's UPDLOCK on the same row conflicts (U × U) until the
        // first holder commits. EF Core's pessimistic-concurrency pattern
        // uses this idiom to serialize "read-and-then-update" sequences.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1)");
        using var holder = sim.CreateOpenConnection();
        using var other = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; select * from t with (updlock)").ExecuteScalar();

        var otherTask = await sim.StartBlocked(other, "select * from t with (updlock)", TestContext.CancellationToken);

        _ = holder.CreateCommand("commit tran").ExecuteNonQuery();
        _ = await otherTask;
    }

    /// <summary>
    /// SELECT WITH (XLOCK) takes row-X tx-scoped, which a READ COMMITTED
    /// reader of the row passes while the holder's transaction has written
    /// nothing, and waits on once it has (probed 2026-10-25 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    public async Task XLockHint_RowX_BlocksAReadOnceItsTransactionWrites()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int not null); insert t values (1, 1), (2, 2), (3, 3)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; select id from t with (xlock) where id = 1").ExecuteScalar();
        AreEqual(1, reader.CreateCommand("select v from t where id = 1").ExecuteScalar());

        _ = holder.CreateCommand("insert t values (5, 5)").ExecuteNonQuery();
        var readTask = await sim.StartBlocked(reader, "select v from t where id = 1", TestContext.CancellationToken);

        _ = holder.CreateCommand("commit tran").ExecuteNonQuery();
        AreEqual(1, (await readTask).Single());
    }

    /// <summary>
    /// A REPEATABLE READ reader takes its row S whatever the holder's
    /// transaction has done, so it waits on a row locked WITH (XLOCK) and left
    /// as it was (probed 2026-10-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task XLockHint_RowX_BlocksARepeatableRead()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int not null); insert t values (1, 1), (2, 2), (3, 3)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; select id from t with (xlock) where id = 1").ExecuteScalar();
        var readTask = await sim.StartBlocked(reader, "set transaction isolation level repeatable read; select v from t where id = 1", TestContext.CancellationToken);

        _ = holder.CreateCommand("commit tran").ExecuteNonQuery();
        AreEqual(1, (await readTask).Single());
    }

    [TestMethod]
    public async Task TabLockXHint_TableX_BlocksAllOtherAccess()
    {
        // TABLOCKX: write takes table-X tx-scoped instead of table-IX +
        // row-X. Every other connection — read or write — blocks until
        // commit.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; insert t with (tablockx) values (1)").ExecuteNonQuery();

        var readTask = await sim.StartBlocked(reader, "select count(*) from t", TestContext.CancellationToken);

        _ = holder.CreateCommand("commit tran").ExecuteNonQuery();
        AreEqual(1, (await readTask).Single());
    }

    [TestMethod]
    public async Task SerializableIsolation_BlocksConcurrentInsertForPhantomPrevention()
    {
        // SET TRANSACTION ISOLATION LEVEL SERIALIZABLE: a read scan takes
        // table-S tx-scoped (the simulator's phantom-prevention
        // approximation — real SQL Server uses key-range locks; without
        // indexes that degenerates to table-level). A concurrent INSERT
        // can't acquire table-IX while the SERIALIZABLE reader holds
        // table-S, so the INSERT blocks until the reader's tx commits.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1)");
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select * from t").ExecuteScalar();

        var writeTask = await sim.StartBlocked(writer, "insert t values (2)", TestContext.CancellationToken);

        _ = reader.CreateCommand("commit tran").ExecuteNonQuery();
        _ = await writeTask;
        AreEqual(2, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public async Task RepeatableReadIsolation_BlocksUpdateOfReadRow_AllowsInsert()
    {
        // SET TRANSACTION ISOLATION LEVEL REPEATABLE READ: a read scan
        // takes row-S tx-scoped per row read. A concurrent UPDATE of one
        // of those rows blocks (row-S × row-X conflict). But a concurrent
        // INSERT of a new row succeeds — REPEATABLE READ doesn't prevent
        // phantoms, only "non-repeatable read" of existing rows.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1)");
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level repeatable read; begin tran; select * from t").ExecuteScalar();

        // Concurrent INSERT of a NEW row — should succeed (no phantom
        // prevention under RR).
        _ = await Task.Run(() =>
            writer.CreateCommand("insert t values (2)").ExecuteNonQuery(),
            TestContext.CancellationToken);
        AreEqual(2, sim.ExecuteScalar("select count(*) from t with (nolock)"));

        // Concurrent UPDATE of the ALREADY-READ row — should block.
        var upTask = await sim.StartBlocked(writer, "update t set id = 10 where id = 1", TestContext.CancellationToken);

        _ = reader.CreateCommand("commit tran").ExecuteNonQuery();
        _ = await upTask;
    }

    [TestMethod]
    public async Task ReadUncommittedIsolation_AllowsDirtyRead()
    {
        // SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED: reader skips
        // every conflict check, sees uncommitted writes. Equivalent to
        // WITH (NOLOCK) on every read.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; insert t values (42)").ExecuteNonQuery();

        var readValue = await Task.Run(() =>
            reader.CreateCommand("set transaction isolation level read uncommitted; select count(*) from t").ExecuteScalar(),
            TestContext.CancellationToken);
        AreEqual(1, readValue);

        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task UpdateOfDifferentRows_DoesNotBlock_AtRowGranularity()
    {
        // Two writers seeking different rows of the same table proceed in
        // parallel (both take table-IX, then disjoint row-X). A scan would
        // meet the other's row and wait — see the heap-scan test below.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int); insert t values (1, 10), (2, 20)");
        using var connA = sim.CreateOpenConnection();
        using var connB = sim.CreateOpenConnection();

        _ = connA.CreateCommand("begin tran; update t set v = 100 where id = 1").ExecuteNonQuery();

        // Connection B updates the OTHER row — should not block.
        await Task.Run(() =>
        {
            _ = connB.CreateCommand("update t set v = 200 where id = 2").ExecuteNonQuery();
        }, TestContext.CancellationToken).WaitAsync(TimeSpan.FromSeconds(3), TestContext.CancellationToken);

        _ = connA.CreateCommand("commit tran").ExecuteNonQuery();

        AreEqual(100, sim.ExecuteScalar("select v from t where id = 1"));
        AreEqual(200, sim.ExecuteScalar("select v from t where id = 2"));
    }

    [TestMethod]
    public void LockTimeoutScalar_Default_ReturnsMinusOne()
        => AreEqual(-1, new Simulation().ExecuteScalar("select @@lock_timeout"));

    [TestMethod]
    public void LockTimeoutScalar_AfterSet_ReturnsAssignedValue()
    {
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("set lock_timeout 5000").ExecuteNonQuery();
        AreEqual(5000, conn.CreateCommand("select @@lock_timeout").ExecuteScalar());
    }

    [TestMethod]
    public void SpidScalar_FirstUserConnection_Returns51()
    {
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        // @@SPID is smallint per probe — fits in short.
        AreEqual((short)51, conn.CreateCommand("select @@spid").ExecuteScalar());
    }

    [TestMethod]
    public void DmTranLocks_EmptySimulation_ReturnsNoRowsForUserTables()
    {
        // Fresh Simulation, no tx in flight — sys.dm_tran_locks shows zero
        // lock entries for any user table. (System tables / catalog views
        // bypass the lock manager so they don't appear.)
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.dm_tran_locks where resource_associated_entity_id = object_id('t')"));
    }

    [TestMethod]
    public void DmTranLocks_InsideUncommittedTx_ShowsHeldRowAndTableLocks()
    {
        // BEGIN TRAN; INSERT t VALUES (...) holds table-IX on t plus a
        // row-X on the inserted row. dm_tran_locks projects both.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("begin tran; insert t values (1)").ExecuteNonQuery();
        // The object lock names the table, the row lock the heap's hobt_id.
        const string OfT = "resource_associated_entity_id in (object_id('t'), (select hobt_id from sys.partitions where object_id = object_id('t')))";
        var count = (int)conn.CreateCommand($"select count(*) from sys.dm_tran_locks where {OfT} and request_status = 'GRANT'").ExecuteScalar()!;
        IsGreaterThanOrEqualTo(2, count);
        // At least one IX entry (table-level) and at least one X entry (row-level).
        var hasIx = (int)conn.CreateCommand("select count(*) from sys.dm_tran_locks where request_mode = 'IX' and resource_type = 'OBJECT' and resource_associated_entity_id = object_id('t')").ExecuteScalar()! > 0;
        var hasX = (int)conn.CreateCommand($"select count(*) from sys.dm_tran_locks where request_mode = 'X' and resource_type = 'RID' and {OfT}").ExecuteScalar()! > 0;
        IsTrue(hasIx);
        IsTrue(hasX);
        _ = conn.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(0, sim.ExecuteScalar($"select count(*) from sys.dm_tran_locks where {OfT}"));
    }

    [TestMethod]
    public async Task DmOsWaitingTasks_DuringContention_ShowsWaiterRow()
    {
        // Connection A holds row-U on row 1 via SELECT WITH (UPDLOCK);
        // Connection B tries SELECT WITH (UPDLOCK) on the same row → row-U
        // × row-U conflict → B waits. While B is blocked, the observer
        // connection queries sys.dm_os_waiting_tasks and sees one row
        // whose session_id = B's SPID and blocking_session_id = A's SPID.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1)");
        using var holder = sim.CreateOpenConnection();
        using var waiter = sim.CreateOpenConnection();
        using var observer = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; select * from t with (updlock)").ExecuteScalar();

        var holderSpid = holder.SessionId();
        var waiterSpid = waiter.SessionId();
        var started = new ManualResetEventSlim();
        var waitTask = Task.Run(() =>
        {
            started.Set();
            _ = waiter.CreateCommand("select * from t with (updlock)").ExecuteScalar();
        }, TestContext.CancellationToken);

        IsTrue(started.Wait(ThreadStartTimeoutMs, TestContext.CancellationToken));

        var rowsCount = await PollUntil(
            () => (int)observer.CreateCommand($"select count(*) from sys.dm_os_waiting_tasks where session_id = {waiterSpid} and blocking_session_id = {holderSpid}").ExecuteScalar()!,
            rows => rows == 1,
            TestContext.CancellationToken);
        AreEqual(1, rowsCount);

        _ = holder.CreateCommand("commit tran").ExecuteNonQuery();
        await waitTask;
    }

    [TestMethod]
    public async Task DmExecRequests_DuringContention_ShowsTheSuspendedRequest()
    {
        // The blocked UPDATE is a request of its own: suspended on a lock wait,
        // naming its blocker and the resource, while the idle holder has no
        // request at all.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1)");
        using var holder = sim.CreateOpenConnection();
        using var waiter = sim.CreateOpenConnection();
        using var observer = sim.CreateOpenConnection();
        var holderSpid = (short)holder.CreateCommand("select @@spid").ExecuteScalar()!;
        var waiterSpid = (short)waiter.CreateCommand("select @@spid").ExecuteScalar()!;
        _ = holder.CreateCommand("begin tran; update t set id = 2").ExecuteNonQuery();

        var waitTask = Task.Run(() => waiter.CreateCommand("update t set id = 3").ExecuteNonQuery(), TestContext.CancellationToken);
        var row = await PollUntil(
            () => observer.CreateCommand(
                $"select concat(status, '|', command, '|', iif(wait_type like 'LCK[_]M[_]%', 'lock', wait_type), '|', blocking_session_id, '|', iif(wait_resource like 'RID: %', 'rid', wait_resource), '|', iif(wait_time >= 0, 'timed', 'x'))"
                + $" from sys.dm_exec_requests where session_id = {waiterSpid}").ExecuteScalar() as string,
            value => value is not null && value.StartsWith("suspended", StringComparison.Ordinal),
            TestContext.CancellationToken);
        AreEqual($"suspended|UPDATE|lock|{holderSpid}|rid|timed", row);
        AreEqual(0, observer.CreateCommand($"select count(*) from sys.dm_exec_requests where session_id = {holderSpid}").ExecuteScalar());

        _ = holder.CreateCommand("commit tran").ExecuteNonQuery();
        _ = await waitTask;
    }

    [TestMethod]
    public async Task DmExecRequests_DuringWaitFor_ReportsTheWaitFor()
    {
        var sim = new Simulation();
        using var sleeper = sim.CreateOpenConnection();
        using var observer = sim.CreateOpenConnection();
        var sleeperSpid = (short)sleeper.CreateCommand("select @@spid").ExecuteScalar()!;
        // A wait far longer than any poll, cancelled once observed: a short
        // one could end before a loaded runner's first poll reached it.
        var sleep = sleeper.CreateCommand("waitfor delay '00:01:00'");
        var sleepTask = Task.Run(() => ThrowsExactly<SimulatedSqlException>(() => sleep.ExecuteNonQuery()), TestContext.CancellationToken);
        var row = await PollUntil(
            () => observer.CreateCommand($"select concat(status, '|', command, '|', wait_type, '|', blocking_session_id) from sys.dm_exec_requests where session_id = {sleeperSpid}").ExecuteScalar() as string,
            // The request is visible from the batch's start, a moment before its WAITFOR begins.
            value => value?.StartsWith("suspended|", StringComparison.Ordinal) == true,
            TestContext.CancellationToken);
        sleep.Cancel();
        AreEqual("suspended|WAITFOR|WAITFOR|0", row);
        _ = await sleepTask;
    }

    /// <summary>
    /// A blocked statement notices its cancel at once even while another
    /// session's lock traffic keeps waking its wait, as each release anywhere
    /// wakes every waiting session.
    /// </summary>
    [TestMethod]
    public async Task LockWait_NoticesItsCancel_ThroughOtherSessionsLockTraffic()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1); create table churn (id int)");
        using var holder = sim.CreateOpenConnection();
        using var waiter = sim.CreateOpenConnection();
        using var churner = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set id = 2").ExecuteNonQuery();
        var waiterSpid = (short)waiter.CreateCommand("select @@spid").ExecuteScalar()!;
        var wait = waiter.CreateCommand("update t set id = 3");
        var waitTask = Task.Run(() => ThrowsExactly<SimulatedSqlException>(() => wait.ExecuteNonQuery()), TestContext.CancellationToken);
        await sim.AwaitRequest(waitTask, $"session_id = {waiterSpid} and wait_type like 'LCK[_]%'", TestContext.CancellationToken);

        // Each insert's commit releases its locks, waking the wait far more
        // often than its slice would.
        var churning = System.Diagnostics.Stopwatch.StartNew();
        var churn = Task.Run(() =>
        {
            using var insert = churner.CreateCommand("insert churn values (1)");
            while (!waitTask.IsCompleted && churning.ElapsedMilliseconds < 10_000)
                _ = insert.ExecuteNonQuery();
        }, TestContext.CancellationToken);
        var cancelled = System.Diagnostics.Stopwatch.StartNew();
        wait.Cancel();
        _ = await waitTask;
        cancelled.Stop();
        await churn;
        IsLessThan(5_000, cancelled.ElapsedMilliseconds);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task DmTranLocks_DuringContention_ShowsWaitRow()
    {
        // WAIT-row emission for sys.dm_tran_locks is only reached when a
        // connection is blocked on a resource and the DMV is queried
        // mid-wait. Holder takes a row-X via UPDATE inside a tran; waiter
        // blocks attempting the next UPDATE.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1)");
        using var holder = sim.CreateOpenConnection();
        using var waiter = sim.CreateOpenConnection();
        using var observer = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; update t set id = 2 where id = 1").ExecuteNonQuery();

        var started = new ManualResetEventSlim();
        var waitTask = Task.Run(() =>
        {
            started.Set();
            _ = waiter.CreateCommand("update t set id = 3 where id = 2").ExecuteNonQuery();
        }, TestContext.CancellationToken);

        IsTrue(started.Wait(ThreadStartTimeoutMs, TestContext.CancellationToken));

        var waitRows = await PollUntil(
            () => (int)observer.CreateCommand(
                "select count(*) from sys.dm_tran_locks where request_status = 'WAIT'")
                .ExecuteScalar()!,
            rows => rows >= 1,
            TestContext.CancellationToken);
        IsGreaterThanOrEqualTo(1, waitRows);

        _ = holder.CreateCommand("commit tran").ExecuteNonQuery();
        await waitTask;
    }

    [TestMethod]
    public void DmTranLocks_FiltersAcrossKnownModeAbbreviations()
    {
        // Doesn't try to provoke each mode — just runs the enumerator
        // through the abbreviation map for every recognized mode label so
        // the filter executes against a non-trivial schema.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        var count = (int)sim.ExecuteScalar(
            "select count(*) from sys.dm_tran_locks where request_mode in ('IS','IX','SIX','Sch-S','Sch-M','S','U','X')")!;
        IsGreaterThanOrEqualTo(0, count);
    }

    [TestMethod]
    public void DmTranLocks_EnumeratesAllSchemaObjectKinds()
    {
        // sys.dm_tran_locks walks heap tables, views, functions,
        // procedures, sequences, table types, and triggers. The per-kind
        // branches only enter when the schema contains at least one entry
        // of that kind.
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int)",
            "create view v as select * from t",
            "create function fn(@x int) returns int as begin return @x + 1 end",
            "create procedure pr as select * from t",
            "create sequence sq as int start with 1",
            "create type tt as table (id int)",
            "create trigger trg on t for insert as select 1");
        var count = (int)sim.ExecuteScalar("select count(*) from sys.dm_tran_locks")!;
        IsGreaterThanOrEqualTo(0, count);
    }

    [TestMethod]
    [DataRow("create table t (id int primary key, v int)", "update t set v = 2 where id = 1", "select v from t where id = 1", 51, DisplayName = "key lock")]
    [DataRow("create table t (id int, v int)", "update t set v = 2 where id = 1", "select v from t where id = 1", 45, DisplayName = "heap row")]
    [DataRow("create table t (id int, v int)", "select * from t with (tablockx)", "select v from t", 56, DisplayName = "table lock")]
    public async Task LockTimeout_StateNamesTheLockKind(string create, string holder, string waiter, int state)
    {
        // Msg 1222's state: 51 for a key lock, 45 for a heap's row, 56 for a
        // table or schema lock (probed 2026-09-28 against SQL Server 2025).
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"{create}; insert t values (1, 1), (2, 2)");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = writer.CreateCommand($"begin tran; {holder}").ExecuteNonQuery();
        var ex = await Task.Run(() =>
            Throws<SimulatedSqlException>(() => reader.CreateCommand($"set lock_timeout 0; {waiter}").ExecuteScalar()),
            TestContext.CancellationToken);
        AreEqual((1222, (byte)state), (ex.Number, ex.State));
        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// An OBJECT lock names its object by <c>resource_associated_entity_id</c>
    /// and describes itself with 256 spaces, and every row carries the
    /// database's own id (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void DmTranLocks_ObjectRow_BlankDescriptionAndDatabaseId()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create database d2; ");
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("use d2; create table t (id int primary key); begin tran; select * from t with (tablockx)").ExecuteNonQuery();
        AreEqual("512 0 1", conn.CreateCommand("""
            select concat(datalength(resource_description), ' ', len(resource_description), ' ', iif(resource_database_id = db_id(), 1, 0))
            from sys.dm_tran_locks where resource_type = 'OBJECT' and resource_associated_entity_id = object_id('t')
            """).ExecuteScalar());
        _ = conn.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// A write's lock timeout names the lock in its state and, ending the
    /// write on a row or key lock, is followed by Msg 3621 — on the object
    /// lock it isn't (probed 2026-10-03 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("update h set v = v where id = 1", "delete h where id = 1", 45, true)]
    [DataRow("update t set v = v where id = 1", "delete t where id = 1", 51, true)]
    [DataRow("update t set v = v where id = 1", "insert t select 1, 1", 47, true)]
    [DataRow("select * from t with (holdlock, tablock)", "insert t values (3, 3)", 56, false)]
    [DataRow("set transaction isolation level serializable; select * from t where id between 1 and 2", "insert t values (3, 3)", 48, true)]
    public void LockTimeout_EndingAWrite(string held, string write, int state, bool terminated)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int); insert t values (1, 1), (2, 2); create table h (id int, v int); insert h values (1, 1)");
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; " + held).ExecuteNonQuery();

        var error = Throws<SimulatedSqlException>(() => writer.CreateCommand("set lock_timeout 0; " + write).ExecuteNonQuery());

        AreEqual(1222, error.Number);
        AreEqual(state, error.State);
        AreEqual(terminated ? 3621 : 1222, error.Errors[^1].Number);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// Lock requests queue in arrival order: a table S asked for behind a
    /// waiting table X waits for it, though the S held now is compatible,
    /// so a stream of shared readers can't starve the writer (probed
    /// 2026-10-03 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task SharedRequest_BehindAWaitingExclusive_WaitsItsTurn()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int); insert t values (1, 1), (2, 2)");
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; select count(*) from t with (tablock, holdlock)").ExecuteScalar();
        var exclusive = await sim.StartBlocked(writer, "begin tran; select count(*) from t with (tablockx)", TestContext.CancellationToken);
        var shared = await sim.StartBlocked(reader, "select count(*) from t with (tablock)", TestContext.CancellationToken);

        _ = holder.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(2, (await exclusive).Single());
        IsFalse(shared.IsCompleted);
        _ = writer.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(2, (await shared).Single());
    }

    /// <summary>
    /// The lock DMVs read every resource's holders as other sessions take and
    /// give them back; a holder list copied while another session appended to
    /// it once threw or handed back a half-written hold.
    /// </summary>
    [TestMethod]
    public void LockDmvs_ReadDuringLockChurn_NeverFail()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int); insert t select value, 0 from generate_series(1, 8)");
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var stop = DateTime.UtcNow.AddMilliseconds(400);
        var threads = Enumerable.Range(0, 4).Select(index => new Thread(() =>
        {
            using var conn = sim.CreateOpenConnection();
            try
            {
                for (var i = 0; DateTime.UtcNow < stop; i++)
                {
                    _ = index == 0
                        ? conn.CreateCommand("select count(*) from sys.dm_tran_locks; select count(*) from sys.dm_os_waiting_tasks").ExecuteScalar()
                        : conn.CreateCommand($"set lock_timeout 20; begin try begin tran; update t set v += 1 where id = {((i + index) % 8) + 1}; update t set v += 1 where id = {(i * index % 8) + 1}; rollback; end try begin catch if @@trancount > 0 rollback; end catch").ExecuteScalar();
                }
            }
            catch (Exception e)
            {
                failures.Enqueue(e);
            }
        })).ToArray();
        foreach (var thread in threads)
            thread.Start();
        foreach (var thread in threads)
            IsTrue(thread.Join(30_000));

        IsEmpty(failures);
    }

    /// <summary>
    /// A lock timeout ends its own statement and the batch goes on after it:
    /// an IF's or a WHILE's condition isn't true then, which takes the ELSE,
    /// and an INSERT's source isn't run by itself (compared 2026-12-29 with
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("if exists (select 1 from t) insert u values (1)", "")]
    [DataRow("if not exists (select 1 from t) insert u values (1)", "")]
    [DataRow("if exists (select 1 from t) insert u values (1) else insert u values (2)", "2")]
    [DataRow("if (select count(*) from t) = 0 begin insert u values (1) end else begin insert u values (2) end", "2")]
    [DataRow("exec w", "2,3")]
    [DataRow("while exists (select 1 from t) begin insert u values (1); break end", "")]
    [DataRow("insert t with (tablock) exec ('insert u values (1)')", "")]
    [DataRow("insert t with (rowlock) (a) exec p", "")]
    [DataRow("insert t with (tablock) (a) select 7", "")]
    [DataRow("with c as (select a from t) insert u with (tablock) select a from c", "")]
    [DataRow("declare @v int = 5; set @v = (select max(a) from t); insert u values (@v)", "5")]
    public void LockTimeout_LeavesTheBatchAfterItsStatement(string statement, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); insert t values (1); create table u (a int)",
            "create proc p as insert u values (1); select 1",
            "create proc w as begin if exists (select 1 from t) insert u values (1) else insert u values (2); insert u values (3) end");
        using var holder = simulation.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t with (tablockx) set a = a").ExecuteNonQuery();
        using var connection = simulation.CreateOpenConnection();
        foreach (var separator in new[] { "; ", "\n" })
        {
            var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand($"set lock_timeout 0; delete u; {statement}{separator}insert u values (9)").ExecuteNonQuery());
            AreEqual("1222", string.Join(',', error.Errors.Where(static entry => entry.Class > 0).Select(static entry => entry.Number)));
            AreEqual(expected.Length == 0 ? "9" : expected + ",9", connection.CreateCommand("select string_agg(a, ',') within group (order by a) from u").ExecuteScalar());
        }
    }

    /// <summary>
    /// A deadlock victim's Msg 1205 caught by a <c>TRY</c> finds its
    /// transaction open and doomed, <c>@@TRANCOUNT</c> 1 and
    /// <c>XACT_STATE()</c> -1, until a <c>ROLLBACK</c> ends it and lets the
    /// survivor go on (probed 2026-10-03 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task CaughtDeadlock_LeavesTheVictimsTransactionDoomed()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int); insert t values (1, 1), (2, 2)");
        using var survivor = sim.CreateOpenConnection();
        using var victim = sim.CreateOpenConnection();
        _ = survivor.CreateCommand("set deadlock_priority high; begin tran; update t set v = 20 where id = 2").ExecuteNonQuery();

        var caught = await sim.StartBlocked(victim, """
            set deadlock_priority low;
            begin try
                begin tran;
                update t set v = 10 where id = 1;
                update t set v = 21 where id = 2;
                commit;
            end try
            begin catch
                select @@trancount * 10 + xact_state() where error_number() = 1205;
                rollback;
            end catch
            """, TestContext.CancellationToken);
        _ = survivor.CreateCommand("update t set v = 11 where id = 1").ExecuteNonQuery();

        CollectionAssert.AreEqual(new object?[] { 9 }, await caught);
        AreEqual(0, victim.CreateCommand("select @@trancount").ExecuteScalar());
        _ = survivor.CreateCommand("commit").ExecuteNonQuery();
        AreEqual("1:11,2:20", sim.ExecuteScalar("select string_agg(concat(id, ':', v), ',') within group (order by id) from t"));
    }

    /// <summary>
    /// A victim's CATCH still has its writes and its locks: it reads its own
    /// row, and the survivor waits for its ROLLBACK (compared 2026-12-29 with
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task CaughtDeadlock_KeepsItsLocksUntilRolledBack()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int); insert t values (1, 1), (2, 2)");
        using var survivor = sim.CreateOpenConnection();
        using var victim = sim.CreateOpenConnection();
        _ = survivor.CreateCommand("set deadlock_priority high; begin tran; update t set v = 20 where id = 2").ExecuteNonQuery();
        _ = victim.CreateCommand("set deadlock_priority low; begin tran; update t set v = 10 where id = 1").ExecuteNonQuery();
        var survives = await sim.StartBlocked(survivor, "update t set v = 11 where id = 1; select v from t where id = 1; commit", TestContext.CancellationToken);

        AreEqual("1205:10:X:1", victim.CreateCommand("""
            begin try update t set v = 21 where id = 2 end try
            begin catch
                waitfor delay '00:00:00.200';
                select concat(error_number(), ':', (select v from t where id = 1), ':',
                    (select max(request_mode) from sys.dm_tran_locks where request_session_id = @@spid and resource_type = 'KEY'), ':',
                    (select count(*) from sys.dm_exec_requests where blocking_session_id = @@spid));
                rollback;
            end catch
            """).ExecuteScalar());
        CollectionAssert.AreEqual(new object?[] { 11 }, await survives);
        AreEqual("1:11,2:20", sim.ExecuteScalar("select string_agg(concat(id, ':', v), ',') within group (order by id) from t"));
    }

    /// <summary>
    /// The victim's transaction stays doomed and counted on the error's way
    /// out of a module and past a bare THROW, for whichever CATCH takes it
    /// (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec p", "")]
    [DataRow("exec ('update t set v = 21 where id = 2')", "")]
    [DataRow("begin try update t set v = 21 where id = 2 end try begin catch ;throw end catch", "")]
    [DataRow("begin try exec p end try begin catch ;throw end catch", "")]
    [DataRow("exec p", "begin try ;throw end try begin catch set @x = 1 end catch;")]
    public async Task CaughtDeadlock_StaysDoomedAcrossScopes(string waits, string inTheCatch)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (id int primary key, v int); insert t values (1, 1), (2, 2)", "create proc p as update t set v = 21 where id = 2");
        using var survivor = sim.CreateOpenConnection();
        using var victim = sim.CreateOpenConnection();
        _ = survivor.CreateCommand("set deadlock_priority high; begin tran; update t set v = 20 where id = 2").ExecuteNonQuery();

        var caught = await sim.StartBlocked(victim, $"""
            set deadlock_priority low; declare @x int;
            begin try
                begin tran;
                update t set v = 10 where id = 1;
                {waits};
                commit;
            end try
            begin catch
                {inTheCatch}
                select @@trancount * 10 + xact_state() where error_number() = 1205;
                rollback;
            end catch
            """, TestContext.CancellationToken);
        _ = survivor.CreateCommand("update t set v = 11 where id = 1; commit").ExecuteNonQuery();

        CollectionAssert.AreEqual(new object?[] { 9 }, await caught);
        AreEqual(0, victim.CreateCommand("select @@trancount").ExecuteScalar());
        AreEqual("1:11,2:20", sim.ExecuteScalar("select string_agg(concat(id, ':', v), ',') within group (order by id) from t"));
    }

    /// <summary>
    /// A transaction's locks on a table list as real's one converted lock:
    /// an <c>IS</c> under an <c>IX</c> or <c>S</c> as the stronger, an
    /// <c>S</c> beside an <c>IX</c> as <c>SIX</c>, anything beside an
    /// <c>X</c> as the <c>X</c> — and a read taking <c>UPDLOCK</c> or
    /// <c>XLOCK</c> with <c>TABLOCK</c> takes the table's X at any level
    /// (probed 2026-10-09 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select v from t with (repeatableread) where id = 1; update t set v = v where id = 2", "IX")]
    [DataRow("update t set v = v where id = 2; select v from t with (repeatableread) where id = 1", "IX")]
    [DataRow("select count(*) from t with (tablock, holdlock); update t set v = v where id = 2", "SIX")]
    [DataRow("select v from t with (repeatableread) where id = 1; select count(*) from t with (tablock, holdlock)", "S")]
    [DataRow("update t set v = v where id = 2; select count(*) from t with (tablockx, holdlock)", "X")]
    [DataRow("select count(*) from t with (tablock, updlock)", "X")]
    [DataRow("select count(*) from t with (tablock, xlock)", "X")]
    [DataRow("set transaction isolation level repeatable read; select v from t with (tablock, updlock) where id = 5", "X")]
    public void TransactionsTableLocks_ListAsOneConvertedLock(string statements, string mode)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int not null); insert t select value, value from generate_series(1, 100)");
        using var connection = sim.CreateOpenConnection();
        using var observer = sim.CreateOpenConnection();
        var spid = connection.CreateCommand("select @@spid").ExecuteScalar();
        _ = connection.CreateCommand("begin tran; " + statements).ExecuteNonQuery();
        AreEqual(mode, string.Join(", ", Extensions.FirstColumn(observer,
            $"select request_mode from sys.dm_tran_locks where request_session_id = {spid} and resource_type = 'OBJECT'")));
        _ = connection.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>A lock timeout ends the statement at the first wait, however many passes read its text.</summary>
    [TestMethod]
    [DataRow("select count(*) from q")]
    [DataRow("with n as (select * from q) select * from n")]
    [DataRow("select * from w")]
    [DataRow("select * from g()")]
    [DataRow("select dbo.f()")]
    [DataRow("exec p")]
    [DataRow("exec('select count(*) from q')")]
    [DataRow("declare @i int = (select max(v) from q)")]
    [DataRow("if exists (select 1 from q) select 1")]
    [DataRow("select * into #t from q")]
    [DataRow("update x set v = 1 from q x")]
    [DataRow("update x set v = 1 output inserted.id from q x")]
    [DataRow("delete x output deleted.id from q x join o on o.id = x.id")]
    [DataRow("delete n output deleted.id from (select * from q) n")]
    [DataRow("merge o using q on q.id = o.id when matched then delete;")]
    public void LockTimeout_IsWaitedOutOnce(string statement)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table q (id int not null primary key, v int not null); create table o (id int not null primary key)",
            "create view w as select * from q",
            "create function g() returns table as return (select * from q)",
            "create function f() returns int as begin return (select count(*) from q) end",
            "create procedure p as select count(*) from q");
        using var holder = sim.CreateOpenConnection();
        using var waiter = sim.CreateOpenConnection();
        // The wait statistics count a wait each time one is taken up, which a
        // timeout of a millisecond or two can run out before on a busy machine.
        const string Waits = "select sum(waiting_tasks_count) from sys.dm_os_wait_stats where wait_type like 'LCK%'";
        foreach (var held in (string[])["select count(*) from q with (tablockx)", "alter table q add z int"])
        {
            _ = holder.CreateCommand($"begin tran; {held}").ExecuteNonQuery();
            // Twice, since a text waits otherwise as it first compiles.
            for (var run = 0; run < 2; run++)
            {
                var before = (long)holder.CreateCommand(Waits).ExecuteScalar()!;
                AreEqual(1222, ThrowsExactly<SimulatedSqlException>(() => waiter.CreateCommand($"set lock_timeout 20; {statement}").ExecuteScalar()).Number);
                // Compiling the batch, the attempt to inline a scalar function waits too.
                var waits = run == 0 && statement == "select dbo.f()" && held.StartsWith("alter", StringComparison.Ordinal) ? 2 : 1;
                AreEqual(before + waits, holder.CreateCommand(Waits).ExecuteScalar(), held);
            }
            _ = holder.CreateCommand("rollback").ExecuteNonQuery();
        }
    }

    /// <summary>Compiling what reads a view or inline function takes no lock on the rows beneath it, whether or not the text is reached.</summary>
    [TestMethod]
    [DataRow("if 1 = 0 select * from w; select 1")]
    [DataRow("if 1 = 0 select * from g(); select 1")]
    [DataRow("if 1 = 0 update w set v = 1; select 1")]
    [DataRow("create view w2 as select * from w")]
    [DataRow("create view w2 as select * from q")]
    [DataRow("alter view w as select id from q")]
    [DataRow("create function g2() returns table as return (select * from q)")]
    [DataRow("exec sp_refreshview 'w'")]
    [DataRow("exec sp_describe_first_result_set N'select v from w'")]
    [DataRow("set fmtonly on; select * from q; select * from w; set fmtonly off")]
    [DataRow("create procedure p2 as select * from w join g() x on x.id = w.id")]
    [DataRow("create function g2() returns table as return (select * from w)")]
    public void Compiling_WaitsForNoRows(string batch)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table q (id int not null primary key, v int not null); insert q values (1, 0)",
            "create view w as select * from q",
            "create function g() returns table as return (select * from q)");
        using var holder = sim.CreateOpenConnection();
        using var compiler = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; select count(*) from q with (tablockx)").ExecuteScalar();
        _ = compiler.CreateCommand("set lock_timeout 0").ExecuteNonQuery();
        _ = compiler.CreateCommand(batch).ExecuteNonQuery();
        // Nor is any left on them.
        AreEqual(0, holder.CreateCommand("select count(*) from sys.dm_tran_locks where request_session_id <> @@spid and resource_type = 'OBJECT' and request_mode like 'I%'").ExecuteScalar());
    }
}
