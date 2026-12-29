using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Key-range locking: what a SERIALIZABLE / <c>HOLDLOCK</c> reader fences when
/// its predicate is sargable on an indexed leading column, and what it falls
/// back to when it isn't. The payoff case is
/// <see cref="SerializableEquality_ConcurrentInsertOutsideRange_DoesNotBlock"/>
/// — two SERIALIZABLE transactions over disjoint key ranges of one table no
/// longer serialize on the whole key space.
/// </summary>
[TestClass]
// Same scheduling caveat as LockingTests: every blocking assertion here hands
// work to a threadpool thread and asserts on a deadline that it is seen
// waiting, so a test elsewhere that monopolizes the pool surfaces as failures
// here rather than at its own site.
public sealed class KeyRangeLockTests
{
    /// <summary>Window a "didn't block" assertion gives the background statement
    /// to actually finish before it is called a hang.</summary>
    private static readonly TimeSpan ProceedTimeout = TimeSpan.FromSeconds(5);

    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// Three-row table keyed on <c>k</c> by a clustered PRIMARY KEY, plus a
    /// non-key column so a non-sargable predicate has something to read.
    /// </summary>
    private static Simulation KeyedTable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (k int not null primary key, v int not null);
            insert t values (10, 1), (20, 2), (30, 3)
            """);
        return sim;
    }

    /// <summary>
    /// Table keyed on the composite <c>(a, b)</c>, so a predicate bounding a
    /// leading prefix has a tuple interval to fence.
    /// </summary>
    private static Simulation CompositeKeyedTable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table ck (a int not null, b int not null, v int not null, primary key (a, b));
            insert ck values (1, 2, 100), (1, 5, 101), (1, 9, 102), (2, 2, 103), (2, 7, 104), (3, 1, 105)
            """);
        return sim;
    }

    // Runs `writeSql` on `writer` from a threadpool thread, asserts it waits,
    // then releases the holder and drains the write. Returns once the write
    // has completed.
    private async Task AssertBlocksUntil(Simulation sim, DbConnection holder, DbConnection writer, string writeSql, string release)
    {
        var task = await sim.StartBlocked(writer, writeSql, TestContext.CancellationToken);
        _ = holder.CreateCommand(release).ExecuteNonQuery();
        _ = await task;
    }

    // Runs `sql` on `conn` from a threadpool thread and asserts it completes
    // promptly — the holder's range doesn't cover it.
    private async Task AssertProceeds(DbConnection conn, string sql) =>
        await Task.Run(
            () => conn.CreateCommand(sql).ExecuteNonQuery(),
            TestContext.CancellationToken)
            .WaitAsync(ProceedTimeout, TestContext.CancellationToken);

    [TestMethod]
    public async Task SerializableEquality_ConcurrentInsertOutsideRange_DoesNotBlock()
    {
        // The payoff: a SERIALIZABLE reader whose predicate is `k = 20` takes a
        // plain key lock on 20, not the table. A writer landing anywhere else in
        // the key space proceeds while that transaction is still open — under
        // a table S it would have waited for the commit.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select v from t where k = 20").ExecuteScalar();
        await AssertProceeds(writer, "insert t values (25, 9)");

        _ = reader.CreateCommand("commit tran").ExecuteNonQuery();
        AreEqual(4, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public async Task SerializableEquality_ConcurrentInsertOfTheFencedValue_Blocks()
    {
        // The mirror of the payoff case. `k = 40` matches nothing, so the
        // reader read no rows and holds no row lock — only the range fences
        // the value, and that is what makes the phantom impossible.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        AreEqual(0, reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k = 40").ExecuteScalar());
        await AssertBlocksUntil(sim, reader, writer, "insert t values (40, 9)", "commit tran");

        AreEqual(4, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public async Task SerializableBetween_InsertInsideTheRange_Blocks()
    {
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "insert t values (22, 9)", "rollback tran");
    }

    [TestMethod]
    public async Task SerializableBetween_InsertOutsideTheRange_DoesNotBlock()
    {
        // The read locks keys 20 and 30 — 30 as the key past the range — so it
        // fences (10, 30]; 35 lies past the last key it locked.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertProceeds(writer, "insert t values (35, 9)");

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task SerializableOpenEndedRange_InsertPastTheLastKey_Blocks()
    {
        // `k > 25` runs to positive infinity, so it fences the whole key space
        // past 25 — real names that the infinity range and blocks the same
        // insert.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k > 25").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "insert t values (5000, 9)", "rollback tran");
    }

    [TestMethod]
    public async Task SerializableOpenEndedRange_InsertBelowTheBound_DoesNotBlock()
    {
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k > 25").ExecuteScalar();
        await AssertProceeds(writer, "insert t values (1, 9)");

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task SerializableRange_UpdateOfARowInsideTheRange_Blocks()
    {
        // A range covers the rows it spans as well as the gaps: the writer's
        // row-X probes the range its pre-update image falls in.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "update t set v = 99 where k = 20", "rollback tran");
    }

    [TestMethod]
    public async Task SerializableRange_UpdateMovingARowIntoTheRange_Blocks()
    {
        // The row starts outside the fence, so its pre-update image clears the
        // probe; only the post-update image reveals the phantom.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "update t set k = 21 where k = 30", "rollback tran");
    }

    [TestMethod]
    public async Task SerializableRange_DeleteOfARowInsideTheRange_Blocks()
    {
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "delete t where k = 20", "rollback tran");
    }

    [TestMethod]
    public async Task SerializableRange_UpdateOutsideTheRange_DoesNotBlock()
    {
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertProceeds(writer, "update t set v = 99 where k = 10");

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task TwoSerializableReaders_OverlappingRanges_DoNotBlockEachOther()
    {
        // RangeS-S × RangeS-S is compatible — probed against real, where the
        // second SERIALIZABLE reader of an overlapping interval proceeds.
        var sim = KeyedTable();
        using var readerA = sim.CreateOpenConnection();
        using var readerB = sim.CreateOpenConnection();

        _ = readerA.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertProceeds(readerB, "set transaction isolation level serializable; begin tran; select count(*) from t where k between 20 and 30");

        _ = readerB.CreateCommand("rollback tran").ExecuteNonQuery();
        _ = readerA.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task SerializablePredicateOnUnindexedColumn_FencesTheWholeKeySpace()
    {
        // `v` leads no key or index, so the read locks every key and the
        // infinity anchor, as real's scan does. An insert anywhere waits.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where v = 2").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "insert t values (999, 9)", "rollback tran");
    }

    [TestMethod]
    public async Task SerializableCrossColumnOr_NarrowsTheReadButStillFencesTheWholeKeySpace()
    {
        // `a = 1 OR b = 2` narrows the read to a union of two seeks, one per
        // disjunct. The fence is settled from the top-level conjuncts before any
        // candidate is read, and a disjunction pins no interval on any one key —
        // so it locks every key, as real's scan of a small table does, and an
        // insert anywhere waits. Narrowing which rows a read touches must never
        // narrow what it fences.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table two (id int not null primary key, a int not null, b int not null);
            create index ix_two_a on two (a);
            create index ix_two_b on two (b);
            insert two values (1, 1, 9), (2, 9, 2), (3, 5, 5)
            """);
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        AreEqual(2, reader.CreateCommand(
            "set transaction isolation level serializable; begin tran; select count(*) from two where a = 1 or b = 2").ExecuteScalar());
        await AssertBlocksUntil(sim, reader, writer, "insert two values (999, 7, 7)", "rollback tran");
    }

    [TestMethod]
    public async Task SerializableWholeTableScan_FencesTheWholeKeySpace()
    {
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "insert t values (999, 9)", "rollback tran");
    }

    [TestMethod]
    public async Task RepeatableRead_OnTheSameIndexedTable_AllowsAnInsertIntoTheReadRange()
    {
        // The isolation-level boundary: REPEATABLE READ takes plain key locks
        // and no ranges, so a phantom is allowed in — probed against real,
        // where the same insert proceeds under RR and blocks under SER.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level repeatable read; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertProceeds(writer, "insert t values (22, 9)");

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
        AreEqual(4, sim.ExecuteScalar("select count(*) from t with (nolock)"));
    }

    [TestMethod]
    public async Task HoldLockHint_UnderReadCommitted_FencesTheSameRange()
    {
        // HOLDLOCK is SERIALIZABLE for the statement it sits on — probed: the
        // hint under a READ COMMITTED session takes the identical range.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("begin tran; select count(*) from t with (holdlock) where k between 15 and 25").ExecuteScalar();
        await AssertProceeds(writer, "insert t values (35, 9)");
        await AssertBlocksUntil(sim, reader, writer, "insert t values (22, 8)", "rollback tran");
    }

    [TestMethod]
    public async Task WriterUnderReadUncommitted_IsStillFencedByAHeldRange()
    {
        // A range locks writers whatever isolation level they run at — the
        // probe is on the write path, not the reader's.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "set transaction isolation level read uncommitted; insert t values (22, 9)", "rollback tran");
    }

    [TestMethod]
    public void DmTranLocks_ProjectsAHeldRange_AsAKeyResourceInRangeSSMode()
    {
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();

        // Real's shape: the key inside the range and the key past it.
        AreEqual(2, reader.CreateCommand("""
            select count(*) from sys.dm_tran_locks
            where resource_type = 'KEY' and request_mode = 'RangeS-S' and request_status = 'GRANT'
            """).ExecuteScalar());
        // Keys 20 and 30, described by real's hash of each (SQL Server 2025's own descriptions).
        AreEqual("(286fc18d83ea)|(8034b699f2c9)", reader.CreateCommand("""
            select string_agg(rtrim(resource_description), '|') within group (order by resource_description) from sys.dm_tran_locks where resource_type = 'KEY'
            """).ExecuteScalar());

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
        AreEqual(0, reader.CreateCommand("select count(*) from sys.dm_tran_locks where resource_type = 'KEY'").ExecuteScalar());
    }

    [TestMethod]
    public async Task CrossedKeyRanges_DeadlockOnTheExistingDetector_RaisesMsg1205()
    {
        // Each transaction fences one range and then writes into the other's —
        // the classic crossed-range deadlock, which real reports as Msg 1205.
        // Range waits enter the same wait-for graph every other lock does, so
        // the existing detector sees the cycle unchanged.
        var sim = KeyedTable();
        using var connA = sim.CreateOpenConnection();
        using var connB = sim.CreateOpenConnection();

        _ = connA.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 100 and 200").ExecuteScalar();
        _ = connB.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 300 and 400").ExecuteScalar();

        // A is seen waiting before B asks, so B is the one that closes the
        // cycle and, at equal deadlock priority, the victim.
        var taskA = await sim.StartBlocked(connA, "insert t values (350, 1)", TestContext.CancellationToken);
        AreEqual(1205, Throws<SimulatedSqlException>(() => connB.CreateCommand("insert t values (150, 1)").ExecuteNonQuery()).Number);
        _ = await taskA.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        _ = connA.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public void SerializableRange_LockTimeoutOnAFencedInsert_RaisesMsg1222()
    {
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        _ = writer.CreateCommand("set lock_timeout 0").ExecuteNonQuery();

        var ex = Throws<SimulatedSqlException>(() => writer.CreateCommand("insert t values (22, 9)").ExecuteNonQuery());
        AreEqual(1222, ex.Number);

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task SerializableTransaction_InsertsIntoItsOwnRange_IsNotSelfBlocked()
    {
        // Same-owner holds are skipped by the conflict check, so the reader's
        // own writes into the interval it fenced go through.
        var sim = KeyedTable();
        using var conn = sim.CreateOpenConnection();

        _ = conn.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        await AssertProceeds(conn, "insert t values (22, 9)");

        _ = conn.CreateCommand("commit tran").ExecuteNonQuery();
        AreEqual(4, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public async Task SerializableRange_AfterTheSameTextRanUnderReadCommitted_StillFences()
    {
        // The first run is a cacheable standalone SELECT, so its plan lands in
        // the per-Simulation cache. Replaying that plan would carry the first
        // session's (READ COMMITTED) lock decisions, leaving the SERIALIZABLE
        // run unfenced — which is why a non-default isolation level skips the
        // cache and re-parses.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("select count(*) from t where k between 15 and 25").ExecuteScalar();
        _ = reader.CreateCommand("set transaction isolation level serializable").ExecuteNonQuery();
        _ = reader.CreateCommand("begin tran").ExecuteNonQuery();
        _ = reader.CreateCommand("select count(*) from t where k between 15 and 25").ExecuteScalar();

        await AssertProceeds(writer, "insert t values (35, 9)");
        await AssertBlocksUntil(sim, reader, writer, "insert t values (22, 8)", "rollback tran");
    }

    [TestMethod]
    public async Task CompositePrefixAndRange_InsertInsideTheTupleInterval_Blocks()
    {
        // `a = 1 AND b between 2 and 5` fences the tuple interval
        // [(1,2), (1,5)] on the (a, b) key — probed against real, which range
        // locks the three keys the predicate spans.
        var sim = CompositeKeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from ck where a = 1 and b between 2 and 5").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "insert ck values (1, 3, 900)", "rollback tran");
    }

    [TestMethod]
    public async Task CompositePrefixAndRange_InsertUnderADifferentLeadingValue_DoesNotBlock()
    {
        // The payoff of the tuple fence: (2, 3) carries a `b` inside the
        // second column's interval but a different `a`, so it sits outside the
        // lexicographic interval entirely. Probed — real admits it too, while
        // it blocks (1, 3).
        var sim = CompositeKeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from ck where a = 1 and b between 2 and 5").ExecuteScalar();
        await AssertProceeds(writer, "insert ck values (2, 3, 901)");

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task CompositeFullTupleEquality_FencesTheGapTheMissingTupleSitsIn()
    {
        // `a = 1 AND b = 3` matches nothing, so the fence is the lock on the
        // next key, (1, 5), which covers the gap down to (1, 2) — the whole of
        // it, as on real, and not the rest of the `a = 1` group.
        var sim = CompositeKeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        AreEqual(0, reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from ck where a = 1 and b = 3").ExecuteScalar());
        await AssertProceeds(writer, "insert ck values (1, 6, 902)");
        await AssertBlocksUntil(sim, reader, writer, "insert ck values (1, 3, 903)", "rollback tran");
    }

    [TestMethod]
    public async Task CompositePrefixOnly_FencesTheWholeGroupAndNothingElse()
    {
        // `a = 1` pins only the leading column, so the interval leaves `b`
        // open: every row under `a = 1` is fenced and every other `a` is free.
        // Probed on both sides.
        var sim = CompositeKeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from ck where a = 1").ExecuteScalar();
        await AssertProceeds(writer, "insert ck values (2, 5, 904)");
        await AssertBlocksUntil(sim, reader, writer, "insert ck values (1, 100, 905)", "rollback tran");
    }

    [TestMethod]
    public async Task CompositePrefix_UpdateMovingARowIntoTheTupleInterval_Blocks()
    {
        // The post-update image is the only one that reveals the phantom, and
        // the tuple probe has to read both key columns to see it.
        var sim = CompositeKeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from ck where a = 1 and b between 2 and 5").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "update ck set a = 1, b = 4 where a = 3 and b = 1", "rollback tran");
    }

    [TestMethod]
    public async Task PredicateOnTheSecondKeyColumnOnly_FencesTheWholeKeySpace()
    {
        // No leading bound, so there is no prefix to fence — the read locks
        // every key plus infinity, as real's does.
        var sim = CompositeKeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from ck where b = 2").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "insert ck values (9, 9, 906)", "rollback tran");
    }

    [TestMethod]
    public void DmTranLocks_ProjectsACompositeRange_AsTheKeysItSpansAndTheNextKey()
    {
        var sim = CompositeKeyedTable();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from ck where a = 1 and b between 2 and 5").ExecuteScalar();

        // Keys (1, 2), (1, 5) and (1, 9), described by real's hash of each.
        AreEqual("(0207a0a08e23)|(3a229729e256)|(5310bc231a0c)", reader.CreateCommand("""
            select string_agg(rtrim(resource_description), '|') within group (order by resource_description) from sys.dm_tran_locks
            where resource_type = 'KEY' and request_mode = 'RangeS-S'
            """).ExecuteScalar());

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public void DmTranLocks_ProjectsAnUpdLockSerializableRead_AsRangeSU()
    {
        // Probed: SERIALIZABLE + UPDLOCK reports RangeS-U at the key and IX at
        // the object, where the same read without SERIALIZABLE reports a plain
        // key U.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select v from t with (updlock) where k between 15 and 25").ExecuteScalar();

        AreEqual(2, reader.CreateCommand("""
            select count(*) from sys.dm_tran_locks
            where resource_type = 'KEY' and request_mode = 'RangeS-U' and request_status = 'GRANT'
            """).ExecuteScalar());

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
        AreEqual(0, reader.CreateCommand("select count(*) from sys.dm_tran_locks where resource_type = 'KEY'").ExecuteScalar());
    }

    [TestMethod]
    public void DmTranLocks_ProjectsAnXLockSerializableRead_AsRangeXX()
    {
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select v from t with (xlock) where k between 15 and 25").ExecuteScalar();

        AreEqual(2, reader.CreateCommand("""
            select count(*) from sys.dm_tran_locks
            where resource_type = 'KEY' and request_mode = 'RangeX-X' and request_status = 'GRANT'
            """).ExecuteScalar());

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public void UpdLockUnderReadCommitted_TakesNoRange()
    {
        // The isolation level is what turns the hint's row mode into a range —
        // UPDLOCK on its own keeps the row-U plan and interns no range.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("begin tran; select v from t with (updlock) where k between 15 and 25").ExecuteScalar();

        AreEqual(0, reader.CreateCommand("select count(*) from sys.dm_tran_locks where request_mode like 'Range%'").ExecuteScalar());
        AreEqual("KEY U", reader.CreateCommand("select concat(resource_type, ' ', request_mode) from sys.dm_tran_locks where request_mode = 'U'").ExecuteScalar());

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public void HoldLockWithUpdLock_UnderReadCommitted_TakesRangeSU()
    {
        // HOLDLOCK is SERIALIZABLE for the statement it sits on, so it reaches
        // the same RangeS-U the session-level setting does.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("begin tran; select v from t with (updlock, holdlock) where k between 15 and 25").ExecuteScalar();

        AreEqual(2, reader.CreateCommand("""
            select count(*) from sys.dm_tran_locks where resource_type = 'KEY' and request_mode = 'RangeS-U'
            """).ExecuteScalar());

        _ = reader.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task RangeSU_FencesAConcurrentInsert_LikeRangeSS()
    {
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select v from t with (updlock) where k between 15 and 25").ExecuteScalar();
        await AssertProceeds(writer, "insert t values (35, 9)");
        await AssertBlocksUntil(sim, reader, writer, "insert t values (22, 8)", "rollback tran");
    }

    [TestMethod]
    public async Task TwoRangeSUReaders_OfTheSameInterval_BlockEachOther()
    {
        // RangeS-U × RangeS-U conflicts where RangeS-S × RangeS-S doesn't —
        // probed, where the second UPDLOCK reader of the same interval waits.
        var sim = KeyedTable();
        using var readerA = sim.CreateOpenConnection();
        using var readerB = sim.CreateOpenConnection();

        _ = readerA.CreateCommand("set transaction isolation level serializable; begin tran; select v from t with (updlock) where k between 15 and 25").ExecuteScalar();
        await AssertBlocksUntil(
            sim,
            readerA,
            readerB,
            "set transaction isolation level serializable; begin tran; select v from t with (updlock) where k between 15 and 25",
            "rollback tran");

        _ = readerB.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task RangeSU_AndRangeSS_OverTheSameInterval_Coexist()
    {
        var sim = KeyedTable();
        using var readerA = sim.CreateOpenConnection();
        using var readerB = sim.CreateOpenConnection();

        _ = readerA.CreateCommand("set transaction isolation level serializable; begin tran; select v from t with (updlock) where k between 15 and 25").ExecuteScalar();
        await AssertProceeds(readerB, "set transaction isolation level serializable; begin tran; select v from t where k between 15 and 25");

        _ = readerB.CreateCommand("rollback tran").ExecuteNonQuery();
        _ = readerA.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task RangeXX_BlocksAPlainSerializableReaderOfTheSameInterval()
    {
        // RangeX-X conflicts with every other range mode, RangeS-S included —
        // probed, where the plain SERIALIZABLE reader waits behind the XLOCK
        // holder.
        var sim = KeyedTable();
        using var readerA = sim.CreateOpenConnection();
        using var readerB = sim.CreateOpenConnection();

        _ = readerA.CreateCommand("set transaction isolation level serializable; begin tran; select v from t with (xlock) where k between 15 and 25").ExecuteScalar();
        await AssertBlocksUntil(
            sim,
            readerA,
            readerB,
            "set transaction isolation level serializable; begin tran; select v from t where k between 15 and 25",
            "rollback tran");

        _ = readerB.CreateCommand("rollback tran").ExecuteNonQuery();
    }

    [TestMethod]
    public async Task SerializableUpdLockOnAnUnindexedColumn_LocksEveryKey()
    {
        // No interval to narrow to, so the read locks the whole key space —
        // every key plus the infinity anchor, in RangeS-U, as real's scan does.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select k from t with (updlock) where v = 2").ExecuteScalar();
        AreEqual(4, reader.CreateCommand("select count(*) from sys.dm_tran_locks where resource_type = 'KEY' and request_mode = 'RangeS-U'").ExecuteScalar());
        await AssertBlocksUntil(sim, reader, writer, "insert t values (999, 9)", "rollback tran");
    }

    [TestMethod]
    public async Task SerializableRange_ReleasesOnRollback_UnblockingTheWriter()
    {
        // Ranges are transaction-scoped like every other SERIALIZABLE hold:
        // the statement ending doesn't release them, the transaction does.
        var sim = KeyedTable();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t where k between 15 and 25").ExecuteScalar();
        // A second, unrelated statement on the same transaction proves the
        // range survived the first statement's end.
        _ = reader.CreateCommand("select 1").ExecuteScalar();
        await AssertBlocksUntil(sim, reader, writer, "insert t values (22, 9)", "rollback tran");
    }

    /// <summary>
    /// A SERIALIZABLE UPDATE / DELETE locks the keys its WHERE reaches and the
    /// next one in <c>RangeX-X</c>, so an insert into that span — even where
    /// no row matched — waits while one past it goes through; the same
    /// statement under READ COMMITTED fences nothing. Probed 2026-09-26 and
    /// 2026-09-28 against SQL Server 2025.
    /// </summary>
    [TestMethod]
    [DataRow("update t set v = v where k between 15 and 25", 2)]
    [DataRow("update t set v = v where k = 22", 1)]
    [DataRow("delete t where k > 15 and k < 25", 2)]
    [DataRow("update a set v = a.v from t a join t b on a.k = b.k where a.k between 15 and 25", 2)]
    [DataRow("delete a from t a join t b on a.k = b.k where a.k > 15 and a.k < 25", 2)]
    public void SerializableWriter_FencesItsInterval(string write, int keysLocked)
    {
        var sim = KeyedTable();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = holder.CreateCommand("set transaction isolation level serializable; begin tran; " + write).ExecuteNonQuery();
        _ = writer.CreateCommand("set lock_timeout 0").ExecuteNonQuery();

        AreEqual(1222, Throws<SimulatedSqlException>(() => writer.CreateCommand("insert t values (22, 9)").ExecuteNonQuery()).Number);
        AreEqual(1, writer.CreateCommand("insert t values (40, 9)").ExecuteNonQuery());
        AreEqual(keysLocked, holder.CreateCommand(
            "select count(*) from sys.dm_tran_locks where request_session_id = @@spid and resource_type = 'KEY' and request_mode = 'RangeX-X'").ExecuteScalar());

        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    [DataRow("update t with (holdlock) set v = v where k between 15 and 25")]
    [DataRow("delete t with (serializable) where k > 15 and k < 25")]
    public void HoldlockHintedWriter_FencesItsIntervalUnderReadCommitted(string write)
    {
        var sim = KeyedTable();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; " + write).ExecuteNonQuery();
        _ = writer.CreateCommand("set lock_timeout 0").ExecuteNonQuery();

        AreEqual(1222, Throws<SimulatedSqlException>(() => writer.CreateCommand("insert t values (22, 9)").ExecuteNonQuery()).Number);
        AreEqual(1, writer.CreateCommand("insert t values (40, 9)").ExecuteNonQuery());

        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public void ReadCommittedWriter_FencesNothing()
    {
        var sim = KeyedTable();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; update t set v = v where k between 15 and 25").ExecuteNonQuery();
        _ = writer.CreateCommand("set lock_timeout 0").ExecuteNonQuery();

        AreEqual(1, writer.CreateCommand("insert t values (22, 9)").ExecuteNonQuery());

        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// With no interval to fence, a SERIALIZABLE writer over a keyed table
    /// refuses every other writer while readers pass (real's <c>RangeS-U</c>
    /// on every key), and over a keyless heap it takes the table X real does.
    /// </summary>
    [TestMethod]
    public void SerializableWriter_WithoutAnInterval_FencesTheTable()
    {
        var sim = KeyedTable();
        _ = sim.ExecuteNonQuery("create table h (k int, v int); insert h values (1, 1)");
        using var holder = sim.CreateOpenConnection();
        using var other = sim.CreateOpenConnection();

        _ = holder.CreateCommand("set transaction isolation level serializable; begin tran; update t set v = v where v = 2; delete h where k = 5").ExecuteNonQuery();
        _ = other.CreateCommand("set lock_timeout 0").ExecuteNonQuery();

        AreEqual(1222, Throws<SimulatedSqlException>(() => other.CreateCommand("insert t values (40, 9)").ExecuteNonQuery()).Number);
        AreEqual(1, other.CreateCommand("select count(*) from t where k = 10").ExecuteScalar());
        AreEqual(1222, Throws<SimulatedSqlException>(() => other.CreateCommand("select count(*) from h").ExecuteScalar()).Number);

        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// A <c>MERGE … WITH (HOLDLOCK)</c> — or any MERGE under SERIALIZABLE —
    /// fences the key its ON clause probes for each source row in
    /// <c>RangeS-U</c>, so a concurrent insert of that key waits while one
    /// elsewhere goes through; with <c>WHEN NOT MATCHED BY SOURCE</c> it
    /// fences the whole table, and over a keyless heap it takes the table X.
    /// Probed 2026-09-26 against SQL Server 2025.
    /// </summary>
    [TestMethod]
    [DataRow("begin tran; merge t with (holdlock) using (select 22 k) s on t.k = s.k when matched then update set v = 1;")]
    [DataRow("set transaction isolation level serializable; begin tran; merge t using (select 22 k) s on t.k = s.k when matched then update set v = 1;")]
    public void SerializableMerge_FencesTheProbedKey(string merge)
    {
        var sim = KeyedTable();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = holder.CreateCommand(merge).ExecuteNonQuery();
        _ = writer.CreateCommand("set lock_timeout 0").ExecuteNonQuery();

        AreEqual(1222, Throws<SimulatedSqlException>(() => writer.CreateCommand("insert t values (22, 9)").ExecuteNonQuery()).Number);
        AreEqual(1, writer.CreateCommand("insert t values (40, 9)").ExecuteNonQuery());
        AreEqual("RangeS-U", holder.CreateCommand(
            "select request_mode from sys.dm_tran_locks where request_session_id = @@spid and resource_type = 'KEY'").ExecuteScalar());

        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public void HoldlockMerge_VisitingEveryTarget_FencesTheTable()
    {
        var sim = KeyedTable();
        _ = sim.ExecuteNonQuery("create table h (k int, v int); insert h values (1, 1)");
        using var holder = sim.CreateOpenConnection();
        using var other = sim.CreateOpenConnection();

        _ = holder.CreateCommand("""
            begin tran;
            merge t with (holdlock) using (select 22 k) s on t.k = s.k when not matched by source and t.k = 10 then delete;
            merge h with (holdlock) using (select 22 k) s on h.k = s.k when matched then update set v = 1;
            """).ExecuteNonQuery();
        _ = other.CreateCommand("set lock_timeout 0").ExecuteNonQuery();

        AreEqual(1222, Throws<SimulatedSqlException>(() => other.CreateCommand("insert t values (40, 9)").ExecuteNonQuery()).Number);
        AreEqual(1222, Throws<SimulatedSqlException>(() => other.CreateCommand("select count(*) from h").ExecuteScalar()).Number);

        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    [TestMethod]
    public void UnhintedMerge_FencesNothing()
    {
        var sim = KeyedTable();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; merge t using (select 22 k) s on t.k = s.k when matched then update set v = 1;").ExecuteNonQuery();
        _ = writer.CreateCommand("set lock_timeout 0").ExecuteNonQuery();

        AreEqual(1, writer.CreateCommand("insert t values (22, 9)").ExecuteNonQuery());

        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// A SERIALIZABLE read of an interval of an index a read can't walk — one
    /// with a descending key column — still fences the interval's keys up
    /// front: an insert into it, or a row moved into it, waits, and one outside
    /// does not (probed 2026-10-11 against SQL Server 2025 over 3,000 rows).
    /// </summary>
    [TestMethod]
    [DataRow("insert t values (5000, 1005, 0)", true)]
    [DataRow("insert t values (5001, 2500, 0)", false)]
    [DataRow("update t set n = 1006 where k = 2500", true)]
    [DataRow("update t set n = 2501 where k = 2500", false)]
    public async Task SerializableIntervalOfADescendingIndex_FencesItsKeys(string write, bool waits)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int primary key, n int, v int); insert t select value, value, 0 from generate_series(1, 3000); create index ixd on t (n desc)");
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select count(*) from t with (index (ixd)) where n between 1000 and 1010").ExecuteScalar();
        if (waits)
            await AssertBlocksUntil(sim, reader, writer, write, "commit");
        else
            await AssertProceeds(writer, write);
    }

    /// <summary>
    /// A SERIALIZABLE statement keeps the rows its WHERE turned away locked,
    /// read through an index that lacks the column it turned them away by, and
    /// one at a lower level lets them go (probed 2026-12-26 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select k from t with (updlock) where g = 40 and k > 20", "serializable", true)]
    [DataRow("select k from t with (xlock) where g = 40 and k = 30", "serializable", true)]
    [DataRow("update t set w = 1 where g = 40 and k > 20", "serializable", true)]
    [DataRow("delete t where g = 40 and k > 20", "serializable", true)]
    [DataRow("select k from t with (updlock) where g = 40 and k > 20", "repeatable read", false)]
    [DataRow("update t set w = 1 where g = 40 and k > 20", "repeatable read", false)]
    public void RejectedRows_StayLockedUnderSerializable(string statement, string level, bool kept)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (v int not null primary key, k int not null, g int not null, w int not null default 0, index ik (k)); insert t (v, k, g) select value, value * 10, 20 from generate_series(1, 6)");
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand($"set transaction isolation level {level}; begin tran; {statement}").ExecuteScalar();
        const string Change = "set lock_timeout 0; update t set g = 40 where v = 3";
        if (kept)
            _ = sim.AssertSqlError(Change, 1222);
        else
            _ = sim.ExecuteNonQuery(Change);
    }

    /// <summary>
    /// A predicate naming a whole unique key is read by that key, whatever
    /// longer index its other columns lead (probed 2026-12-27 against SQL
    /// Server 2025): the row's key alone is locked where it is there, and
    /// other keys stay free to insert.
    /// </summary>
    [TestMethod]
    [DataRow("select id from t with (holdlock) where id = 34 and owner = 1 and addr = 'one'", "KEY S 1")]
    [DataRow("select id from t with (holdlock) where id = 35 and owner = 1 and addr = 'one'", "KEY RangeS-S 1")]
    [DataRow("select id from t with (holdlock) where code = 34 and owner = 1 and addr = 'one'", "KEY S 2")]
    [DataRow("select id from t with (holdlock) where id in (34, 36) and owner = 1 and addr = 'one'", "KEY S 2")]
    [DataRow("select id from t with (updlock, holdlock) where id = 34 and owner = 1 and addr = 'one'", "KEY U 1")]
    [DataRow("update t with (holdlock) set note = 'x' where id = 34 and owner = 1 and addr = 'one'", "KEY X 1")]
    [DataRow("delete t with (holdlock) where id = 34 and owner = 1 and addr = 'one'", "KEY X 3")]
    [DataRow("merge t with (holdlock) using (values (34)) s (i) on t.id = s.i and t.owner = 1 and t.addr = 'one' when matched then update set note = 'y';", "KEY X 1")]
    public void AWholeUniqueKey_IsReadByThatKey(string statement, string locks)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, owner int not null, addr varchar(50) not null, code int not null, note varchar(20) null, index i_owner (owner, addr), index u_code unique (code));
            insert t select value * 2, 1, 'one', value * 2, null from generate_series(1, 200)
            """);
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand($"begin tran; {statement}").ExecuteScalar();
        AreEqual(locks, reader.CreateCommand("select string_agg(concat(resource_type, ' ', request_mode, ' ', n), ', ') within group (order by request_mode) from (select resource_type, request_mode, count(*) n from sys.dm_tran_locks where request_session_id = @@spid and resource_type = 'KEY' group by resource_type, request_mode) l").ExecuteScalar());
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (1001, 1, 'one', 1001, null)"));
    }

    /// <summary>
    /// Of two indexes a HOLDLOCK read could go by, it locks the keys of the one
    /// leaving far fewer rows, as real's does by its statistics (probed
    /// 2026-12-27 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("orderid = 9 and tenant = 1 and deleted = 0")]
    [DataRow("created between 45 and 49 and tenant = 1 and deleted = 0")]
    public void AHoldlockRead_LocksTheIndexLeavingFewestRows(string where)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, tenant int not null, deleted bit not null, orderid int null, created int null, index i_t (tenant, deleted), index i_o (orderid), index i_c (created));
            insert t select value * 2, value % 2, 0, value / 5, value from generate_series(1, 5000)
            """);
        using var reader = sim.CreateOpenConnection();
        AreEqual(3, reader.CreateCommand($"begin tran; select count(*) from t with (holdlock) where {where}").ExecuteScalar());
        AreEqual("KEY RangeS-S 6, KEY S 5", reader.CreateCommand("select string_agg(concat(resource_type, ' ', request_mode, ' ', n), ', ') within group (order by request_mode) from (select resource_type, request_mode, count(*) n from sys.dm_tran_locks where request_session_id = @@spid and resource_type = 'KEY' group by resource_type, request_mode) l").ExecuteScalar());
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (20001, 1, 0, 20001, 20001)"));
        _ = sim.AssertSqlError("set lock_timeout 0; insert t values (20003, 1, 0, 9, 47)", 1222);
    }

    /// <summary>
    /// A SERIALIZABLE read by a nonclustered index in the order its remaining
    /// columns give fences the keys it reads, so that one queue's reader leaves
    /// the others alone, and a <c>TOP (1)</c> what comes after its row (probed
    /// 2026-12-29 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select top 1 id", 1, 1)]
    [DataRow("select top 3 id", 3, 1)]
    [DataRow("select min(id)", 1, 1)]
    [DataRow("select id", 51, 0)]
    public void AnOrderedReadOfOneIndexPrefix_FencesWhatItReads(string select, int keys, int past)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int not null primary key, queue int not null, index iq (queue)); insert t select value * 2, value % 4 from generate_series(1, 200)");
        using var reader = sim.CreateOpenConnection();
        AreEqual(4, reader.CreateCommand($"begin tran; {select} from t with (holdlock) where queue = 2{(select.Contains("min", StringComparison.Ordinal) ? "" : " order by id")}").ExecuteScalar());
        AreEqual(keys, reader.CreateCommand("select count(*) from sys.dm_tran_locks where request_session_id = @@spid and resource_type = 'KEY'").ExecuteScalar());
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (1001, 0)"));
        _ = sim.AssertSqlError("set lock_timeout 0; insert t values (1, 2)", 1222);
        AreEqual(past, sim.ExecuteScalar("set lock_timeout 0; begin try insert t values (1003, 2); select 1 end try begin catch select 0 end catch"));
    }

    /// <summary>
    /// A range read that locks the keys of one index and finds its rows by
    /// another keeps the rows it turned away from changing so that it would
    /// find them, whatever it locks in.
    /// </summary>
    [TestMethod]
    [DataRow("holdlock")]
    [DataRow("holdlock, updlock")]
    [DataRow("holdlock, xlock")]
    public void ARowOutsideTheReadsIndex_CannotMoveIntoIt(string hints)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int primary key, q int null, s varchar(10) null, d int not null);
            create index fq on t (q) where d > 0;
            create index isq on t (s, q);
            insert t values (1, 1, 'a', 1), (3, 3, 'e', 2), (4, 3, null, 1), (5, 5, 'g', 0)
            """);
        using var reader = sim.CreateOpenConnection();
        IsNull(reader.CreateCommand($"begin tran; select id from t with ({hints}) where s = N'b' and q = 3 order by d").ExecuteScalar());
        _ = sim.AssertSqlError("set lock_timeout 0; update t set s = 'b' where id = 4", 1222);
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; update t set s = 'b' where id = 5"));
    }

    /// <summary>
    /// The victim of a deadlock over ranges read by a value of another type
    /// than the column's hears it is one, and lets the other session go on.
    /// </summary>
    [TestMethod]
    public async Task Deadlock_OverADifferentlyTypedRange_NamesItsVictim()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key nonclustered, g int not null, index ig (g)); insert t values (10, 10), (20, 20)");
        using var first = sim.CreateOpenConnection();
        using var second = sim.CreateOpenConnection();
        _ = first.CreateCommand("set transaction isolation level serializable; begin tran; select k from t where g = 10.0").ExecuteScalar();
        _ = second.CreateCommand("set transaction isolation level serializable; begin tran; select k from t where g = cast(20 as bigint)").ExecuteScalar();
        IsGreaterThan(0, (int)sim.ExecuteScalar("select count(*) from sys.dm_tran_locks where resource_type = 'KEY'")!);
        var waiting = await sim.StartBlocked(first, "insert t values (25, 20)", TestContext.CancellationToken);
        AreEqual(1205, ThrowsExactly<SimulatedSqlException>(() => second.CreateCommand("insert t values (15, 10)").ExecuteNonQuery()).Number);
        _ = await waiting;
        AreEqual(1, first.CreateCommand("select @@trancount").ExecuteScalar());
    }
}
