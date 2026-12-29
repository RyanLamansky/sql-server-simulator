using System.Diagnostics;
using System.Runtime.CompilerServices;
using SqlServerSimulator.Schemas;

namespace SqlServerSimulator.Storage;

/// <summary>
/// Lock modes recognized by <see cref="LockManager"/>. Four orthogonal
/// families: schema-stability locks (Sch-S / Sch-M) protect against
/// concurrent DDL on an object; data locks (Shared / Update / Exclusive)
/// protect against concurrent DML reads / writes at the row level (and at
/// the table level when explicit TABLOCK / TABLOCKX is in play); intent
/// locks (IS / IX / SIX) sit at the table level to signal "some children
/// of this object are S- / U- / X-locked" so a TABLOCK / TABLOCKX
/// requester at the parent can quickly check for child conflicts without
/// scanning the row-lock dict; key-range locks (the four Range* modes)
/// sit on a <see cref="KeyLockGroup"/> anchor and fence the gap below it
/// against the inserts and key-changing updates a SERIALIZABLE reader must
/// not see. The compatibility matrix in
/// <see cref="LockManager.IsCompatible"/> spells out the relationships.
/// </summary>
internal enum LockMode
{
    /// <summary>Schema stability — multiple holders allowed; blocks Sch-M.</summary>
    SchemaStability,
    /// <summary>Schema modification — exclusive against every other mode.</summary>
    SchemaModification,
    /// <summary>Intent-shared (IS) — table-level signal that some row-S is held by this owner.</summary>
    IntentShared,
    /// <summary>Intent-exclusive (IX) — table-level signal that some row-X is held by this owner.</summary>
    IntentExclusive,
    /// <summary>
    /// Intent-update (IU) — what a row-U reader takes on the page its row is
    /// on: compatible with IS, IU, IX and S, not with a page's U, SIX or X.
    /// Taken only on a page another session locks whole (<c>PAGLOCK</c>).
    /// </summary>
    IntentUpdate,
    /// <summary>Shared-with-intent-exclusive (SIX) — full table read + intent to write some rows.</summary>
    SharedIntentExclusive,
    /// <summary>Data shared (S) — non-exclusive read. Multiple S holders allowed; coexists with U.</summary>
    Shared,
    /// <summary>Data update (U) — "I'm reading but plan to convert to X". One U at a time per resource; coexists with S and IS.</summary>
    Update,
    /// <summary>Data exclusive (X) — exclusive against every other data-family mode.</summary>
    Exclusive,

    /// <summary>
    /// Key-range shared (RangeS-S) — a SERIALIZABLE / HOLDLOCK reader's hold
    /// on a key and the gap below it. Coexists with another reader's RangeS-S
    /// and with RangeS-U; blocks a writer inserting into the gap below the key.
    /// </summary>
    RangeSharedShared,

    /// <summary>
    /// Key-range update (RangeS-U) — a SERIALIZABLE / HOLDLOCK reader's hold
    /// taken with intent to write, which is what <c>UPDLOCK</c> alongside
    /// either fences its keys in. Shares with RangeS-S, conflicts with a
    /// second RangeS-U.
    /// </summary>
    RangeSharedUpdate,

    /// <summary>
    /// Key-range exclusive (RangeX-X) — exclusive against every other range
    /// mode. What <c>XLOCK</c> under SERIALIZABLE / HOLDLOCK, and a
    /// SERIALIZABLE UPDATE / DELETE, fences its keys in.
    /// </summary>
    RangeExclusiveExclusive,

    /// <summary>
    /// Key-range insert (RangeI-N) — the instant-duration mode a writer takes
    /// on the next key above the one it inserts, testing whether the gap its
    /// row lands in is range-locked. Two writers probing the same gap don't
    /// block each other; a held RangeS-S / RangeS-U / RangeX-X does block
    /// them.
    /// </summary>
    RangeInsertNull,

    /// <summary>
    /// Shared with intent update (SIU) — the one lock real converts a page's S
    /// and the IU of a row lock under it into; reported by the lock DMVs
    /// (<see cref="LockDmvs"/>), never requested.
    /// </summary>
    SharedIntentUpdate,

    /// <summary>
    /// Update with intent exclusive (UIX) — the one lock real converts a page's
    /// U and the IX of a row lock under it into; reported by the lock DMVs,
    /// never requested.
    /// </summary>
    UpdateIntentExclusive,

    /// <summary>
    /// Bulk update (BU) — a bulk load under <c>TABLOCK</c> into a heap without
    /// an index: other such loads go on beside it, and nothing else that locks
    /// the table does.
    /// </summary>
    BulkUpdate,
}

/// <summary>
/// Passive per-object lock state. Holds the current set of acquisitions
/// (each a <see cref="Hold"/> entry with owner / mode / re-entrance
/// count). Every <see cref="SchemaObject"/> carries one via the inherited
/// <see cref="SchemaObject.SchemaLock"/>; row-level locks live in
/// <see cref="HeapTable.RowLocks"/>, lazily-interned per
/// <c>(pageIndex, slotIndex)</c>, and key locks in
/// <see cref="HeapTable.KeyLockGroups"/>, lazily-interned per anchor. All mutations to <see cref="Holders"/>
/// happen under <see cref="LockManager"/>'s gate; the class itself has no
/// logic.
/// </summary>
internal sealed class LockResource
{
    /// <summary>
    /// Current holders. One entry per distinct (owner, mode) combination;
    /// re-acquisition by the same owner / same mode bumps
    /// <see cref="Hold.Count"/> instead of appending a duplicate. Mutated
    /// only under <see cref="LockManager"/>'s gate.
    /// </summary>
    public readonly List<Hold> Holders = [];

    /// <summary>
    /// The requests waiting on this resource, oldest first, each named by
    /// its session and mode; null until someone waits. A new request waits
    /// behind any it conflicts with, so a waiting X or Sch-M isn't starved by
    /// the S, IS or Sch-S requests that keep arriving compatible with the
    /// holders, as real grants in arrival order (probed 2026-10-03 against
    /// SQL Server 2025: a TABLOCK read queues behind a TABLOCKX request that
    /// waits on another reader's S). Mutated only under
    /// <see cref="LockManager"/>'s gate.
    /// </summary>
    public List<(SessionToken Owner, LockMode Mode)>? Queue;

    /// <summary>
    /// The table this resource locks (a row lock or the
    /// <see cref="HeapTable.TableDataLock"/>), or <c>null</c> for resources
    /// not tied to a heap table (e.g. <see cref="SchemaObject.SchemaLock"/>).
    /// Set at interning time so <see cref="LockManager"/> can maintain the
    /// owning table's <see cref="HeapTable.ActiveDataWriters"/> and
    /// <see cref="HeapTable.ActiveKeyRangeLocks"/> counts without re-deriving
    /// the table on every grant / release.
    /// </summary>
    public HeapTable? OwningTable;

    /// <summary>
    /// The table whose page this resource locks, for a page lock
    /// (<see cref="HeapTable.GetOrCreatePageLock"/>), with <see cref="PageOrdinal"/>
    /// its page in the table's <see cref="RealPageLayout"/>; <c>null</c>
    /// otherwise. Kept apart from <see cref="OwningTable"/>, whose counts
    /// are of row and key locks.
    /// </summary>
    public HeapTable? PageOfTable;

    /// <inheritdoc cref="PageOfTable"/>
    public int PageOrdinal;

    /// <summary>
    /// The page a row-locking read reached without keeping a lock there, for a
    /// page visit's resource (<see cref="Storage.PageVisit"/>); <c>null</c> otherwise.
    /// </summary>
    public PageVisit? Visit;

    /// <summary>
    /// The row this resource locks, for a row lock; <c>null</c> otherwise.
    /// Lets the final release of a row X retire that row's entry in
    /// <see cref="HeapTable.SupersededKeyImages"/>.
    /// </summary>
    public (int PageIndex, int SlotIndex)? RowAddress;

    /// <summary>
    /// The session that inserted the row this row lock locks, while its X on
    /// the new row is held: the row entered every index, whose keys real
    /// locks too, which the lock DMVs report from here
    /// (<see cref="LockDmvs"/>). Cleared with that X's final release.
    /// </summary>
    public SessionToken? InsertedBy;

    /// <summary>
    /// The nonclustered index an <c>UPDLOCK</c> or <c>XLOCK</c> read came to
    /// this row lock's row by (<see cref="SessionToken.SeekThrough"/>), while
    /// it is held in U or X: real's holds the row's key there as long.
    /// </summary>
    public KeyLockGroup? CameBy;

    /// <summary>
    /// How many sessions hold this in X, and how many ever were granted it,
    /// changed under <see cref="LockManager"/>'s gate and read without it: a
    /// read of the row that finds nobody holding it and nobody granted it
    /// since it began read no write in flight
    /// (<c>BatchContext.SettleReadCommitted</c>).
    /// </summary>
    public int WriterHolds, WriterGrants;

    /// <summary>
    /// The key or index this resource is a key lock of, for a
    /// <see cref="KeyLockGroup"/> anchor; <c>null</c> otherwise. Lets
    /// <see cref="LockManager"/> keep <see cref="KeyLockGroup.Holds"/> and
    /// <see cref="HeapTable.ActiveKeyRangeLocks"/> without a lookup.
    /// </summary>
    public KeyLockGroup? KeyGroup;

    /// <summary>
    /// The key tuple a key lock anchors on; <c>null</c> for the infinity anchor
    /// and for every resource that isn't a key lock.
    /// </summary>
    public Parser.SqlValueKey? AnchorKey;

    /// <summary>
    /// The name this resource locks, for a <see cref="DefinitionLock"/>;
    /// <c>null</c> otherwise. Lets the final release take the name out of its
    /// schema's registry.
    /// </summary>
    public DefinitionLock? Definition;

    /// <summary>The key of an indexed view this resource locks, for an <see cref="IndexedViewKeyLock"/>, whose final release takes it out of its registry; <c>null</c> otherwise.</summary>
    public IndexedViewKeyLock? ViewKey;

    /// <summary>The principal, membership or permission this resource locks, for a <see cref="SecurityLock"/>, whose final release takes it out of its registry; <c>null</c> otherwise.</summary>
    public SecurityLock? Security;

    /// <summary>Whether this resource locks a key of an indexed view, or its every key (<see cref="LockManager.ReleaseAll"/>).</summary>
    public bool GuardsViewKeys;

    /// <summary>Set for an application lock (<c>sp_getapplock</c>), which the lock counters report apart.</summary>
    public bool IsApplicationLock;

    /// <summary>
    /// One owner's hold on this resource, with re-entrance count. Stored
    /// as a struct in <see cref="Holders"/>; same-owner / same-mode re-
    /// acquires bump <see cref="Count"/> instead of appending a second
    /// entry.
    /// </summary>
    public struct Hold(SessionToken owner, LockMode mode, int count, long since = 0)
    {
        public readonly SessionToken Owner = owner;
        public readonly LockMode Mode = mode;
        public int Count = count;

        /// <summary>When a <see cref="SecurityLock"/> was granted, by <see cref="LockManager"/>'s count of such grants; 0 for any other.</summary>
        public readonly long Since = since;
    }
}

/// <summary>
/// Terminal condition of a <see cref="LockManager.TryAcquire"/> call. The
/// throwing <see cref="LockManager.Acquire"/> maps <see cref="TimedOut"/> to
/// Msg 1222 and <see cref="Deadlocked"/> to Msg 1205; the application-lock
/// path maps all four to <c>sp_getapplock</c> return codes.
/// </summary>
internal enum LockAcquireOutcome
{
    /// <summary>Granted without blocking (includes same-owner re-entrance).</summary>
    Granted,

    /// <summary>Granted after at least one wait on the gate.</summary>
    GrantedAfterWait,

    /// <summary>The timeout elapsed while conflicting holders remained.</summary>
    TimedOut,

    /// <summary>The caller was chosen as the deadlock victim of a wait-for cycle.</summary>
    Deadlocked,

    /// <summary>
    /// The caller can never be granted: a conflicting holder runs on its own
    /// thread, which the wait would block — a deadlock the caller is the victim
    /// of.
    /// </summary>
    DeadlockedOnOwnThread,

    /// <summary>
    /// The command was cancelled while waiting — its <c>CommandTimeout</c>
    /// elapsed, a client sent an attention, or an in-process caller called
    /// <c>Cancel()</c>. Distinct from <see cref="TimedOut"/>, which is the
    /// session's own <c>SET LOCK_TIMEOUT</c> and reports Msg 1222; a
    /// cancellation reports whatever the command surface reports for an
    /// aborted execution.
    /// </summary>
    Cancelled,
}

/// <summary>
/// Per-<see cref="Simulation"/> lock coordinator. Owns the single gate
/// every Acquire / Release operation serializes through, plus the
/// cycle-detection walker. The single-gate model trades raw concurrency
/// for simplicity: centralizing the synchronization makes cross-resource
/// cycle detection straightforward (every connection's wait state is
/// readable consistently under the same lock). Because every grant /
/// release / probe funnels through one monitor, it does serialize under
/// heavy concurrent contention — so the hot read path stays off it: a
/// READ COMMITTED row read consults the lock-free
/// <see cref="HeapTable.ActiveDataWriters"/> count first and touches the
/// gate only when a data-X is actually held somewhere on the table
/// (snapshot / RCSI reads bypass it entirely via the version store).
/// </summary>
/// <remarks>
/// <para>
/// Compatibility matrix (the 8-mode SQL Server matrix plus the range family):
/// <list type="bullet">
/// <item>Schema family (Sch-S / Sch-M) is orthogonal to data + intent
/// families. Sch-S × anything-else compatible; Sch-M × anything =
/// conflict.</item>
/// <item>Intent family (IS / IX / SIX): IS × {IS, IX, SIX, S, U} OK; IX
/// × {IS, IX} OK; SIX × {IS} OK only.</item>
/// <item>Data family (S / U / X): S × {S, U, IS} OK; U × {S, IS} OK
/// (note: U × U conflicts — only one upgrader); X × nothing.</item>
/// <item>Cross-family (intent vs data, taken at different granularities
/// but on the same resource — happens when a TABLOCK requester sees row-
/// IX, etc.): S × IX conflict; S × SIX conflict; U × IX conflict; U × SIX
/// conflict; X × any-intent conflict.</item>
/// <item>Range family (RangeS-S / RangeS-U / RangeX-X / RangeI-N): lives on
/// key-lock anchors (<see cref="HeapTable.KeyLockGroups"/>), which can also
/// carry a plain S / U / X — a unique index's point lock, or the instant X a
/// writer tests an anchor it rewrites with — so the two families meet there.
/// Each range mode's key part behaves as the S / U / X it names and RangeI-N
/// tests only the gap: real's key-range compatibility matrix.</item>
/// <item>Same-owner re-entrance is always compatible — the conflict check
/// skips holders whose owner matches the requester. This handles
/// ALTER-with-Sch-S-then-Sch-M, table-IS-then-row-S coexisting on the
/// same owner, repeated row-touches in one statement, etc.</item>
/// </list>
/// </para>
/// <para>
/// Same-thread immediate-deadlock detection (Msg 1205): when an acquire
/// finds a conflict, the holder list is scanned for any holder whose
/// <see cref="SessionToken.CurrentExecutingThreadId"/> equals
/// the caller's managed thread id. If found, the wait is short-circuited
/// since that thread can't release the conflicting hold while it's also
/// the requester. The caller is the victim.
/// </para>
/// <para>
/// Cross-thread cycle detection: when an acquire would block, the
/// detector walks the wait-for graph starting at each conflicting
/// holder's <see cref="SessionToken.WaitingOnResource"/>. If any
/// walk reaches the caller's connection, a cycle exists, and the session in
/// it with the lowest <c>SET DEADLOCK_PRIORITY</c> becomes the victim, the
/// caller on a tie. The walker reads <c>WaitingOnResource</c> + resource
/// holders under the gate, so the snapshot is consistent.
/// </para>
/// </remarks>
internal sealed class LockManager
{
    /// <summary>
    /// The serialization gate. Every Acquire / Release / cycle-check
    /// reads and writes lock state inside <c>lock (this.gate)</c>.
    /// </summary>
    internal readonly object gate = new();

    /// <summary>
    /// How long a blocked waiter sleeps before re-checking its command's
    /// cancellation. Only an upper bound on noticing a cancel — a lock
    /// release Pulses the gate and wakes every waiter immediately — so it
    /// trades a little idle wake-up work for a bounded response to a
    /// CommandTimeout.
    /// </summary>
    private const int CancellationPollMillis = 25;

    /// <summary>
    /// The simulation this manager coordinates, assigned right after
    /// construction. Present so an acquisition can sweep the abandoned
    /// sessions before it decides whether it conflicts — a leaked session's
    /// locks are exactly what a live one would otherwise block on forever.
    /// </summary>
    internal Simulation? OwningSimulation;

    /// <summary>The lock traffic the performance counters report, counted under the gate.</summary>
    internal readonly LockCounters Counters = new();

    /// <summary>
    /// The hold entries, across every resource, in a mode that can keep a
    /// reader waiting (<see cref="CanBlockReaders"/>); each owner's own are in
    /// its <see cref="SessionToken.BlockingHolds"/>. Kept under the gate.
    /// Their difference tells a statement producing rows for its client
    /// whether another session could hold it up, which is when it produces
    /// on a thread of its own (see <see cref="ResultStream"/>).
    /// </summary>
    internal int BlockingHolds;

    /// <summary>Whether a hold in <paramref name="mode"/> can keep a reader waiting: anything but the shared and stability modes.</summary>
    private static bool CanBlockReaders(LockMode mode) =>
        mode is not (LockMode.SchemaStability or LockMode.IntentShared or LockMode.Shared or LockMode.RangeSharedShared);

    /// <summary>Counts a hold entry of <paramref name="owner"/>'s in <paramref name="mode"/> gained (+1) or gone (-1) in <see cref="BlockingHolds"/>.</summary>
    private void CountBlockingHold(SessionToken owner, LockMode mode, int delta)
    {
        if (!CanBlockReaders(mode))
            return;
        Volatile.Write(ref this.BlockingHolds, this.BlockingHolds + delta);
        Volatile.Write(ref owner.BlockingHolds, owner.BlockingHolds + delta);
    }

    /// <summary>
    /// Drains the simulation's abandoned-session queue, if there is anything
    /// in it, <em>before</em> the gate is taken. Gate-free on purpose: a
    /// teardown rolls a transaction back and releases that session's locks,
    /// which re-enters this manager, and running it under a caller's gate
    /// frame would nest that work inside an unrelated acquisition.
    /// </summary>
    private void SweepAbandonedSessions() => _ = this.OwningSimulation?.ReclaimAbandonedSessions();

    /// <summary>
    /// Sends the blocked-process reports <paramref name="owner"/>'s wait
    /// earned by its <paramref name="deadline"/> and hasn't sent, as it times
    /// out: a thread woken late keeps the ones real's lock monitor would have
    /// made while it slept. Called holding the gate, which they go out of.
    /// </summary>
    private void ReportOwedBlockedProcesses(SessionToken owner, LockResource resource, LockMode mode, long deadline)
    {
        if (this.OwningSimulation is not { } reporting)
            return;
        while (reporting.DueBlockedProcessReport(owner, deadline))
        {
            Monitor.Exit(this.gate);
            try
            {
                reporting.ReportBlockedProcess(owner, resource, mode);
            }
            finally
            {
                Monitor.Enter(this.gate);
            }
        }
    }

    /// <summary>
    /// Acquires <paramref name="mode"/> on <paramref name="resource"/>
    /// for <paramref name="owner"/>, blocking up to
    /// <paramref name="timeoutMillis"/> if the request conflicts with
    /// existing holders. Same-connection re-acquire of the same mode
    /// increments the existing hold's count; same-connection acquire of a
    /// different mode appends a separate hold (no upgrade — the two
    /// modes are tracked independently and release individually).
    /// <paramref name="sweepAbandoned"/> is false for a lock no abandoned
    /// session can hold — a just-inserted row's — taken under a heap's latch,
    /// where a teardown, which rolls back other tables, must not run.
    /// </summary>
    /// <exception cref="SimulatedSqlException">
    /// Msg 1205 (deadlock) on same-thread conflict or detected
    /// waiter-graph cycle; Msg 1222 (lock timeout) if the wait elapses.
    /// </exception>
    public void Acquire(LockResource resource, LockMode mode, SessionToken owner, int timeoutMillis, bool sweepAbandoned = true)
    {
        switch (this.TryAcquireMeasured(resource, mode, owner, timeoutMillis, sweepAbandoned, out var waitedMilliseconds))
        {
            case LockAcquireOutcome.TimedOut:
                if (this.OwningSimulation is { } simulation
                    && (ExtendedEvents.XeEvents.Takes(simulation, ExtendedEvents.XeEventKind.LockTimeout) || ExtendedEvents.XeEvents.Takes(simulation, ExtendedEvents.XeEventKind.LockTimeoutGreaterThan0))
                    && owner.TryResolveActing() is { } waiter)
                {
                    ExtendedEvents.XeLockEvents.Timeout(waiter, resource, mode, waitedMilliseconds, timeoutMillis);
                }
                throw SimulatedSqlException.LockRequestTimeOutExceeded(TimeoutState(resource, mode));
            case LockAcquireOutcome.Deadlocked:
                throw SimulatedSqlException.TransactionDeadlocked(owner.Acting.Spid, TimeoutState(resource, mode));
            case LockAcquireOutcome.DeadlockedOnOwnThread:
                throw SimulatedSqlException.TransactionDeadlocked(owner.Acting.Spid, TimeoutState(resource, mode), waitsOnOwnThread: true);
            case LockAcquireOutcome.Cancelled:
                // The same -2 / 0 split the command surface makes: a
                // CommandTimeout is Msg -2, a caller's Cancel() is Msg 0.
                throw owner.TryResolveActing()?.ExecutionTimedOut == true
                    ? SimulatedSqlException.ExecutionTimeoutExpired()
                    : SimulatedSqlException.CommandCancelled();
        }
    }

    /// <summary>
    /// Msg 1222's state, which names the kind of lock that timed out: 51 for
    /// a key lock — a row of a table with a clustered index is one — 45 for a
    /// heap's row, 56 for a table or schema lock (probed 2026-09-28 against
    /// SQL Server 2025), 48 for an insert's test of a fenced gap (probed
    /// 2026-10-03) and 52 for a page lock, 45 for a heap's (probed 2026-10-09
    /// and 2026-10-16). A uniqueness check's wait reports 47
    /// (<c>Simulation.AwaitUncommittedKeyWriters</c>).
    /// A name's lock is real's key lock on its catalog row, 51 (probed
    /// 2026-10-10), save where a definition statement waits on it
    /// (<c>BatchContext.LockDefinitionName</c>).
    /// </summary>
    private static byte TimeoutState(LockResource resource, LockMode mode) => resource switch
    {
        _ when mode == LockMode.RangeInsertNull => 48,
        { KeyGroup: not null } or { Definition: not null } => 51,
        { PageOfTable: { } paged } => paged.HasClusteredIndex() ? (byte)52 : (byte)45,
        { RowAddress: not null, OwningTable: { } table } => table.HasClusteredIndex() ? (byte)51 : (byte)45,
        _ => 56,
    };

    /// <summary>
    /// Waits for whoever holds the <see cref="SecurityLock"/>
    /// <paramref name="resource"/> in a mode against S as the call is made,
    /// and for nobody after: real reads the catalog's rows one by one, so a
    /// change made while a reader waits for another neither waits for the
    /// reader nor keeps it waiting.
    /// </summary>
    public void AwaitHolders(LockResource resource, SessionToken owner, int timeoutMillis)
    {
        lock (this.gate)
            owner.AwaitsHoldsSince = this.securityGrants;
        try
        {
            this.Acquire(resource, LockMode.Shared, owner, timeoutMillis);
            this.Release(resource, LockMode.Shared, owner);
        }
        finally
        {
            lock (this.gate)
                owner.AwaitsHoldsSince = long.MaxValue;
        }
    }

    // Counts the grants of security locks, which AwaitHolders tells apart.
    private long securityGrants;

    /// <summary>Takes a lock registered only while in use out of its registry once nothing holds or awaits it. Under the gate.</summary>
    private static void UnregisterUnused(LockResource resource)
    {
        if (resource.Holders.Count != 0 || resource.Queue is { Count: > 0 })
            return;
        resource.Definition?.Unregister();
        resource.ViewKey?.Unregister();
        resource.Security?.Unregister();
    }

    /// <summary>
    /// Non-throwing acquire core. Identical semantics to
    /// <see cref="Acquire"/>, but reports the terminal condition as a
    /// <see cref="LockAcquireOutcome"/> instead of raising Msg 1222 / 1205 —
    /// the application-lock path (<c>sp_getapplock</c>) maps outcomes to
    /// return codes (0 / 1 / -1 / -3) rather than exceptions, matching the
    /// probe-confirmed behavior that an app-lock timeout and even a
    /// deadlock-victim selection surface as return codes with no error.
    /// Distinguishes <see cref="LockAcquireOutcome.GrantedAfterWait"/> from
    /// an immediate grant for sp_getapplock's return-code 1.
    /// </summary>
    public LockAcquireOutcome TryAcquire(LockResource resource, LockMode mode, SessionToken owner, int timeoutMillis, bool sweepAbandoned = true) =>
        this.TryAcquireMeasured(resource, mode, owner, timeoutMillis, sweepAbandoned, out _);

    /// <summary>
    /// Takes <paramref name="mode"/>, which the session doesn't hold on
    /// <paramref name="resource"/>, when nothing stands in its way; false
    /// otherwise, having waited for nothing and looked for no deadlock.
    /// </summary>
    public bool TryAcquireAtOnce(LockResource resource, LockMode mode, SessionToken owner)
    {
        RaceSchedule.Point();
        lock (this.gate)
            return TryGrant(resource, mode, owner, queued: false);
    }

    /// <summary>
    /// <see cref="TryAcquire"/>, answering how long the request waited, -1
    /// when it didn't, which <see cref="Acquire"/>'s timeout reports.
    /// </summary>
    private LockAcquireOutcome TryAcquireMeasured(LockResource resource, LockMode mode, SessionToken owner, int timeoutMillis, bool sweepAbandoned, out long waitedMilliseconds)
    {
        RaceSchedule.Point();
        LockAcquireOutcome outcome;
        SimulatedDbConnection.EngineCalls.Loan? turn = null;
        try
        {
            outcome = this.TryAcquireCore(resource, mode, owner, timeoutMillis, sweepAbandoned, out waitedMilliseconds, ref turn);
        }
        finally
        {
            if (turn is not null)
            {
                owner.TurnLent = false;
                turn.Reclaim();
            }
        }
        RaceSchedule.Point();
        // A wait that ended reports itself to a session taking wait_info —
        // system_health does, keeping a lock wait past thirty seconds. One
        // shorter than the tick clock's granularity measures zero and is
        // reported all the same.
        if (waitedMilliseconds >= 0 && this.OwningSimulation is { } simulation
            && (ExtendedEvents.XeEvents.Takes(simulation, ExtendedEvents.XeEventKind.WaitInfo) || ExtendedEvents.XeEvents.Takes(simulation, ExtendedEvents.XeEventKind.WaitCompleted))
            && owner.TryResolveActing() is { } waiter)
        {
            ExtendedEvents.XeSessionEvents.WaitEnded(waiter, mode, waitedMilliseconds);
        }
        switch (outcome)
        {
            case LockAcquireOutcome.TimedOut:
                var kind = (int)LockCounters.Of(resource);
                _ = Interlocked.Increment(ref this.Counters.Timeouts[kind]);
                if (timeoutMillis > 0)
                    _ = Interlocked.Increment(ref this.Counters.TimeoutsAfterWaiting[kind]);
                break;
            case LockAcquireOutcome.Deadlocked or LockAcquireOutcome.DeadlockedOnOwnThread:
                _ = Interlocked.Increment(ref this.Counters.Deadlocks[(int)LockCounters.Of(resource)]);
                // The victim reports the cycle while it still holds its locks,
                // so every session in it stands as it was found.
                if (owner.DeadlockCycle is { } cycle)
                {
                    owner.DeadlockCycle = null;
                    this.OwningSimulation?.ReportDeadlock(cycle);
                }
                break;
        }
        return outcome;
    }

    // The milliseconds left until a Stopwatch timestamp, a part of one counting whole.
    private static int MillisecondsUntil(long timestamp) =>
        (int)Math.Ceiling(Math.Max(0, timestamp - Stopwatch.GetTimestamp()) * 1000d / Stopwatch.Frequency);

    // waitedMilliseconds is how long the request waited, or -1 when it didn't.
    [MethodImpl(Tiering.OptimizeFirstCall)]
    private LockAcquireOutcome TryAcquireCore(LockResource resource, LockMode mode, SessionToken owner, int timeoutMillis, bool sweepAbandoned, out long waitedMilliseconds, ref SimulatedDbConnection.EngineCalls.Loan? turn)
    {
        waitedMilliseconds = -1;
        if (sweepAbandoned)
            this.SweepAbandonedSessions();
        lock (this.gate)
        {
            var counted = (int)LockCounters.Of(resource);
            this.Counters.Requests[counted]++;
            // Same-owner / same-mode re-entrance: bump the existing hold's
            // count and return. Same-owner / different-mode falls through
            // to the compatibility check, where same-owner holders are
            // skipped (treated as trivially compatible).
            for (var i = 0; i < resource.Holders.Count; i++)
            {
                if (ReferenceEquals(resource.Holders[i].Owner, owner) && resource.Holders[i].Mode == mode)
                {
                    var hold = resource.Holders[i];
                    hold.Count++;
                    resource.Holders[i] = hold;
                    return LockAcquireOutcome.Granted;
                }
            }

            // When the wait runs out, as a Stopwatch timestamp set as it
            // begins. The tick count steps by up to 16 ms, and a wait it cut
            // short sends a client that measures its own round once more
            // (Hangfire's distributed lock does).
            var expiry = 0L;
            var waited = false;
            // The waiting session's own execution token — the one a
            // CommandTimeout, a TDS attention and an in-process Cancel() all
            // signal. Taken from the session rather than threaded through
            // every caller: a lock wait is the session's, so the session is
            // where the answer already lives.
            var cancellation = owner.TryResolveActing()?.ExecutionCancellationToken ?? CancellationToken.None;
            var periodicDue = Environment.TickCount64 + CancellationPollMillis;

            try
            {
                while (true)
                {
                    if (this.nextDeadlockSearch != 0 && Environment.TickCount64 >= this.nextDeadlockSearch)
                        this.SearchForDeadlocks();
                    // A requester elsewhere closed a cycle and chose this
                    // waiting session over itself.
                    if (owner.ChosenAsDeadlockVictim)
                        return LockAcquireOutcome.Deadlocked;

                    if (TryGrant(resource, mode, owner, queued: waited))
                        return waited ? LockAcquireOutcome.GrantedAfterWait : LockAcquireOutcome.Granted;

                    // Same-thread conflict → immediate Msg 1205. This thread
                    // is the executor for both the caller and a conflicting
                    // holder; no progress possible.
                    if (IsConflictingHolderOnSameThread(resource, mode, owner))
                        return LockAcquireOutcome.DeadlockedOnOwnThread;

                    // Cross-thread cycle detection. Walk the wait-for graph
                    // from each conflicting holder; if any walk reaches the
                    // caller, a cycle exists, and its victim is the caller
                    // unless a session in the cycle runs at a lower
                    // DEADLOCK_PRIORITY — then that one's wait ends in
                    // Msg 1205 and the caller waits on for its rollback.
                    if (!TimesOutFirst(timeoutMillis) && FindDeadlockVictim(resource, mode, owner, leavesTimeouts: true, out var cycle) is { } victim)
                    {
                        if (ReferenceEquals(victim, owner))
                        {
                            this.CaptureDeadlock(victim, cycle, resource, mode, waited);
                            return LockAcquireOutcome.Deadlocked;
                        }
                        if (!victim.ChosenAsDeadlockVictim)
                        {
                            this.EndAsVictim(victim, cycle, resource, mode, waited);
                        }
                    }

                    // Timeout==0 = fail-fast.
                    if (timeoutMillis == 0)
                        return LockAcquireOutcome.TimedOut;

                    var remaining = Timeout.Infinite;
                    if (timeoutMillis > 0)
                    {
                        if (expiry == 0)
                            expiry = Stopwatch.GetTimestamp() + (timeoutMillis * Stopwatch.Frequency / 1000);
                        remaining = MillisecondsUntil(expiry);
                        if (remaining == 0)
                        {
                            if (waited)
                                this.ReportOwedBlockedProcesses(owner, resource, mode, owner.WaitStartedTicks + timeoutMillis);
                            return LockAcquireOutcome.TimedOut;
                        }
                    }

                    // Mark the caller as waiting on this resource so other
                    // connections' cycle walks can see the edge. Written once
                    // and left set for the whole wait — a re-check between
                    // slices must not drop the edge, because the DMVs read it
                    // without the gate (see LockDmvs) and would report a
                    // blocked session as idle for as long as this thread stays
                    // descheduled mid-check. Cleared once on the way out, so
                    // an exception path (Msg 1222 / 1205) leaves no stale
                    // wait state either.
                    if (!waited)
                    {
                        owner.WaitStartedTicks = Environment.TickCount64;
                        owner.WaitTimeoutMillis = timeoutMillis;
                        owner.BlockedProcessReports = 0;
                        (resource.Queue ??= []).Add((owner, mode));
                        _ = this.waiting.Add(owner);
                        if (this.nextDeadlockSearch == 0 && TimesOutFirst(timeoutMillis))
                            this.nextDeadlockSearch = Environment.TickCount64 + DeadlockSearchMillis;
                        // A statement producing its rows in the background
                        // lets its client have the ones before this wait.
                        owner.TryResolveActing()?.BackgroundProduction?.NoteWaitBegins();
                    }
                    owner.WaitingOnResource = resource;
                    owner.WaitingForMode = mode;
                    waited = true;
                    // A reader of the waiting command's own session holds it,
                    // which another thread may be about to read on.
                    if (turn is null && IsHeldByOwnParkedRequest(resource, mode, owner))
                    {
                        turn = owner.TryResolveActing()?.LendTurn();
                        owner.TurnLent = turn is not null;
                    }
                    // The wait can't observe a token, so it is
                    // sliced: a blocked statement has to notice its own
                    // CommandTimeout, and SET LOCK_TIMEOUT's default of
                    // "wait forever" would otherwise make a block permanent.
                    // The slice only bounds how long cancellation goes
                    // unnoticed — a release that lets this request go still
                    // wakes it at once (WakeQueue), so this costs nothing on
                    // the granted path.
                    var slice = remaining == Timeout.Infinite
                        ? CancellationPollMillis
                        : Math.Min(remaining, CancellationPollMillis);
                    var quiet = !RaceSchedule.Waits(this.gate) && !this.AwaitWake(owner, slice);
                    // A wait woken more often than its slice still reads its
                    // cancellation on each wake, and its periodic work runs on
                    // the clock.
                    if (cancellation.IsCancellationRequested)
                        return LockAcquireOutcome.Cancelled;
                    if (quiet && timeoutMillis > 0 && MillisecondsUntil(expiry) == 0)
                    {
                        this.ReportOwedBlockedProcesses(owner, resource, mode, owner.WaitStartedTicks + timeoutMillis);
                        return LockAcquireOutcome.TimedOut;
                    }
                    if (quiet || Environment.TickCount64 >= periodicDue)
                    {
                        periodicDue = Environment.TickCount64 + CancellationPollMillis;
                        // A wait past each multiple of the blocked process
                        // threshold reports itself, as real's lock monitor
                        // does, outside the gate as the sweep runs.
                        if (this.OwningSimulation is { } reporting && reporting.DueBlockedProcessReport(owner, Environment.TickCount64))
                        {
                            Monitor.Exit(this.gate);
                            try
                            {
                                reporting.ReportBlockedProcess(owner, resource, mode);
                            }
                            finally
                            {
                                Monitor.Enter(this.gate);
                            }
                        }
                        // A session abandoned since the wait began may hold
                        // what it waits for: real's server resets a session
                        // once its client's finalizer closes the connection,
                        // and the waiter there goes on. The sweep runs outside
                        // the gate, since a teardown releases locks through it;
                        // the wait stays registered across it, as across a
                        // slice.
                        if (sweepAbandoned && this.OwningSimulation is { HasAbandonedSessions: true })
                        {
                            Monitor.Exit(this.gate);
                            try
                            {
                                this.SweepAbandonedSessions();
                            }
                            finally
                            {
                                Monitor.Enter(this.gate);
                            }
                        }
                    }
                }
            }
            finally
            {
                // Guarded so an uncontended acquire — the overwhelming
                // majority — doesn't write the session's wait fields at all.
                if (waited)
                {
                    // The tick count steps, and may be a step behind a timeout
                    // the finer clock saw run out.
                    waitedMilliseconds = Math.Max(Environment.TickCount64 - owner.WaitStartedTicks, expiry != 0 && MillisecondsUntil(expiry) == 0 ? timeoutMillis : 0);
                    owner.LockWaitedMilliseconds += waitedMilliseconds;
                    owner.LockWaits++;
                    this.Counters.Waits[counted]++;
                    this.Counters.WaitMilliseconds[counted] += waitedMilliseconds;
                    this.OwningSimulation?.RecordWait(owner.Acting, LockDmvs.WaitType(mode), waitedMilliseconds);
                    owner.WaitingOnResource = null;
                    owner.WaitingForMode = null;
                    owner.ChosenAsDeadlockVictim = false;
                    var queue = resource.Queue!;
                    _ = queue.Remove((owner, mode));
                    _ = this.waiting.Remove(owner);
                    // The holder may have let go while this request was queued.
                    UnregisterUnused(resource);
                    // Those queued behind this request may go now.
                    WakeQueue(resource);
                    RaceSchedule.LockReleased();
                }
            }
        }
    }

    /// <summary>
    /// A copy of <paramref name="resource"/>'s holders, taken under the gate,
    /// for a reader outside it — the lock DMVs and <c>sp_who</c>.
    /// </summary>
    public LockResource.Hold[] HoldersOf(LockResource resource)
    {
        lock (this.gate)
            return [.. resource.Holders];
    }

    /// <summary>
    /// A copy of the requests queued on <paramref name="resource"/> ahead of
    /// <paramref name="waiter"/>'s, oldest first, taken under the gate — every
    /// queued request when <paramref name="waiter"/> isn't queued.
    /// </summary>
    public List<(SessionToken Owner, LockMode Mode)> QueuedAheadOf(LockResource resource, SessionToken waiter)
    {
        var ahead = new List<(SessionToken Owner, LockMode Mode)>();
        lock (this.gate)
        {
            foreach (var (owner, mode) in resource.Queue ?? [])
            {
                if (ReferenceEquals(owner, waiter))
                    break;
                ahead.Add((owner, mode));
            }
        }
        return ahead;
    }

    /// <summary>
    /// Non-blocking compatibility probe: returns true if any holder other
    /// than <paramref name="excludingOwner"/> holds <paramref name="resource"/>
    /// in a mode incompatible with <paramref name="probedMode"/>. Used by the
    /// reader's row-conflict-check path: a SELECT under READ COMMITTED
    /// peeks for "is some other connection's tx-scoped row-X holding this
    /// row?" without actually acquiring — if no, the row reads through;
    /// if yes, the reader can either wait (the default) or skip
    /// (<c>READPAST</c>). <paramref name="counts"/>, when given, narrows the
    /// holders considered.
    /// </summary>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    public bool HasIncompatibleHolderOtherThan(LockResource resource, LockMode probedMode, SessionToken excludingOwner, Func<SessionToken, bool>? counts = null)
    {
        lock (this.gate)
        {
            foreach (var hold in resource.Holders)
            {
                if (ReferenceEquals(hold.Owner, excludingOwner) || SharesSessionScope(hold.Owner, excludingOwner) || (counts is not null && !counts(hold.Owner)))
                    continue;
                if (!IsCompatible(hold.Mode, probedMode))
                    return true;
            }
            return false;
        }
    }

    /// <summary>The session other than <paramref name="other"/> that holds <paramref name="row"/>'s lock in U or X, or null.</summary>
    public SessionToken? WriterOf(LockResource row, SessionToken other)
    {
        lock (this.gate)
        {
            foreach (var hold in row.Holders)
            {
                if (hold.Mode is LockMode.Update or LockMode.Exclusive && !ReferenceEquals(hold.Owner, other))
                    return hold.Owner;
            }
            return null;
        }
    }

    /// <summary>
    /// Releases each of <paramref name="held"/>, last to first, and empties it.
    /// The keys of indexed views go after everything else: whoever waits for one
    /// reads the rows its holder wrote, which count as committed once their own
    /// locks are gone.
    /// </summary>
    public void ReleaseAll(List<(LockResource Resource, LockMode Mode, SessionToken Owner)> held)
    {
        var viewKeys = false;
        for (var i = held.Count - 1; i >= 0; i--)
        {
            var (resource, mode, owner) = held[i];
            if (resource.GuardsViewKeys)
            {
                viewKeys = true;
                continue;
            }
            this.Release(resource, mode, owner);
            RaceSchedule.Point();
        }
        for (var i = held.Count - 1; viewKeys && i >= 0; i--)
        {
            var (resource, mode, owner) = held[i];
            if (!resource.GuardsViewKeys)
                continue;
            this.Release(resource, mode, owner);
            RaceSchedule.Point();
        }
        held.Clear();
    }

    /// <summary>
    /// Releases one acquisition of <paramref name="mode"/> by
    /// <paramref name="owner"/>. Re-entrant acquires must match release
    /// 1-for-1; the final release of a (owner, mode) pair removes the
    /// holder entry and wakes those of the resource's waiters that may go
    /// (<see cref="WakeQueue"/>).
    /// </summary>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    public void Release(LockResource resource, LockMode mode, SessionToken owner)
    {
        lock (this.gate)
        {
            for (var i = 0; i < resource.Holders.Count; i++)
            {
                if (ReferenceEquals(resource.Holders[i].Owner, owner) && resource.Holders[i].Mode == mode)
                {
                    var hold = resource.Holders[i];
                    hold.Count--;
                    if (hold.Count == 0)
                    {
                        resource.Holders.RemoveAt(i);
                        if (resource.CameBy is not null && !resource.Holders.Exists(static other => other.Mode is LockMode.Update or LockMode.Exclusive))
                            resource.CameBy = null;
                        this.CountBlockingHold(owner, mode, -1);
                        if (resource.PageOfTable is { } paged && mode is LockMode.Shared or LockMode.Update or LockMode.Exclusive)
                            _ = Interlocked.Decrement(ref paged.ActivePageLocks);
                        // A scan's run of rows let go of goes with its hold.
                        if (resource.Visit is { IsRowRun: true } run && resource.Holders.Count == 0)
                            _ = run.Table.RowVisits.TryRemove(resource, out _);
                        if (resource.OwningTable is { } table)
                        {
                            if (mode is LockMode.Exclusive or LockMode.RangeExclusiveExclusive)
                            {
                                _ = Interlocked.Decrement(ref table.ActiveDataWriters);
                                Volatile.Write(ref resource.WriterHolds, resource.WriterHolds - 1);
                                if (ReferenceEquals(resource.InsertedBy, owner))
                                    resource.InsertedBy = null;
                                if (resource.RowAddress is { } address)
                                {
                                    table.RetireSupersededKeyImage(owner, address);
                                    if (mode == LockMode.Exclusive && resource.Holders.Count == 0)
                                        table.RetireRowLock(address, resource);
                                }
                            }
                            else if (mode == LockMode.Update)
                            {
                                _ = Interlocked.Decrement(ref table.ActiveUpdateLocks);
                            }
                            if (resource.KeyGroup is { } group)
                            {
                                _ = Interlocked.Decrement(ref group.Holds);
                                _ = Interlocked.Decrement(ref table.ActiveKeyRangeLocks);
                            }
                        }
                        UnregisterUnused(resource);
                        WakeQueue(resource);
                        RaceSchedule.LockReleased();
                    }
                    else
                    {
                        resource.Holders[i] = hold;
                    }
                    return;
                }
            }
            throw new InvalidOperationException(
                $"LockManager.Release called without a matching Acquire (owner SPID {owner.Spid}, mode {mode}).");
        }
    }

    /// <summary>
    /// True when <paramref name="mode"/> is compatible with every current
    /// holder of <paramref name="resource"/> (same-owner holds skipped —
    /// re-entrance is handled in <see cref="Acquire"/>). Appends a new
    /// hold on success.
    /// </summary>
    /// <remarks>
    /// Past the holders, a request also waits behind an earlier waiter it
    /// conflicts with (<see cref="LockResource.Queue"/>) — every waiter, for a
    /// request not yet queued — unless its session already holds the
    /// resource, for its cursor included, a conversion, which real grants
    /// ahead of the queue (<see cref="Converts"/>).
    /// </remarks>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    private bool TryGrant(LockResource resource, LockMode mode, SessionToken owner, bool queued)
    {
        if (!CanGrant(resource, mode, owner, queued))
            return false;
        resource.Holders.Add(new LockResource.Hold(owner, mode, 1, resource.Security is null ? 0 : ++this.securityGrants));
        if (owner.SeekThrough is { } index && mode is LockMode.Update or LockMode.Exclusive && resource.RowAddress is not null)
            resource.CameBy = index;
        this.CountBlockingHold(owner, mode, +1);
        if (resource.PageOfTable is { } paged && mode is LockMode.Shared or LockMode.Update or LockMode.Exclusive)
            _ = Interlocked.Increment(ref paged.ActivePageLocks);
        if (resource.OwningTable is { } table)
        {
            if (mode is LockMode.Exclusive or LockMode.RangeExclusiveExclusive)
            {
                _ = Interlocked.Increment(ref table.ActiveDataWriters);
                resource.WriterGrants++;
                Volatile.Write(ref resource.WriterHolds, resource.WriterHolds + 1);
            }
            else if (mode == LockMode.Update)
            {
                _ = Interlocked.Increment(ref table.ActiveUpdateLocks);
            }
            if (resource.KeyGroup is { } group)
            {
                _ = Interlocked.Increment(ref group.Holds);
                _ = Interlocked.Increment(ref table.ActiveKeyRangeLocks);
                _ = Interlocked.Increment(ref table.KeyLocksGranted);
            }
        }
        return true;
    }

    // Sleeps, the gate let go meanwhile, till the session is woken, or for
    // `slice` milliseconds; whether it was woken. Under the gate.
    private bool AwaitWake(SessionToken owner, int slice)
    {
        owner.BeginWait();
        Monitor.Exit(this.gate);
        try
        {
            return owner.AwaitWake(slice);
        }
        finally
        {
            Monitor.Enter(this.gate);
        }
    }

    /// <summary>
    /// Wakes the requests waiting for <paramref name="resource"/> that nothing
    /// stands in the way of, and no other: each wakes to take the gate and
    /// look, so waking them all costs their number for every release. Under
    /// the gate.
    /// </summary>
    private static void WakeQueue(LockResource resource)
    {
        if (resource.Queue is not { Count: > 0 } queue)
            return;
        foreach (var (waiter, mode) in queue)
        {
            if (!waiter.Woken && CanGrant(resource, mode, waiter, queued: true))
                waiter.Wake();
        }
    }

    // Whether TryGrant would.
    private static bool CanGrant(LockResource resource, LockMode mode, SessionToken owner, bool queued)
    {
        var held = HeldBy.None;
        foreach (var hold in resource.Holders)
        {
            if (ReferenceEquals(hold.Owner, owner) || SharesSessionScope(hold.Owner, owner))
            {
                held |= hold.Mode == LockMode.SchemaStability ? HeldBy.SchemaStability : HeldBy.Other;
                continue;
            }
            if (!IsCompatible(hold.Mode, mode) && hold.Since <= owner.AwaitsHoldsSince)
                return false;
        }
        if ((held & HeldBy.Other) == 0 && owner.AwaitsHoldsSince == long.MaxValue && resource.Queue is { Count: > 0 } queue)
        {
            foreach (var (waiter, waiting) in queue)
            {
                if (ReferenceEquals(waiter, owner))
                {
                    if (queued)
                        break;
                    continue;
                }
                if (Converts(held, waiting))
                    break;
                if (!IsCompatible(waiting, mode) && waiter.AwaitsHoldsSince == long.MaxValue)
                    return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Moves one acquisition of each of <paramref name="locks"/> from
    /// <paramref name="from"/> to <paramref name="to"/>, as a transaction's
    /// locks pass to the owner the sessions bound to it share: nothing is
    /// released, so no waiter is woken, and the per-table counts follow the
    /// hold entries — one more where both owners now hold the mode, one fewer
    /// where the two merge.
    /// </summary>
    public void TransferHolds(List<(LockResource Resource, LockMode Mode, SessionToken Owner)> locks, SessionToken from, SessionToken to)
    {
        lock (this.gate)
        {
            foreach (var (resource, mode, owner) in locks)
            {
                if (!ReferenceEquals(owner, from))
                    continue;
                var source = resource.Holders.FindIndex(hold => ReferenceEquals(hold.Owner, from) && hold.Mode == mode);
                if (source < 0)
                    continue;
                var removed = false;
                var moved = resource.Holders[source];
                moved.Count--;
                if (moved.Count == 0)
                {
                    resource.Holders.RemoveAt(source);
                    this.CountBlockingHold(from, mode, -1);
                    removed = true;
                }
                else
                {
                    resource.Holders[source] = moved;
                }
                var target = resource.Holders.FindIndex(hold => ReferenceEquals(hold.Owner, to) && hold.Mode == mode);
                if (target >= 0)
                {
                    var merged = resource.Holders[target];
                    merged.Count++;
                    resource.Holders[target] = merged;
                    if (removed)
                        CountHoldEntry(resource, mode, -1);
                }
                else
                {
                    resource.Holders.Add(new LockResource.Hold(to, mode, 1));
                    this.CountBlockingHold(to, mode, +1);
                    if (!removed)
                        CountHoldEntry(resource, mode, +1);
                }
                if (ReferenceEquals(resource.InsertedBy, from))
                    resource.InsertedBy = to;
            }
        }
    }

    /// <summary>
    /// Keeps the per-table counts a hold entry of <paramref name="mode"/>
    /// contributes to (<see cref="TryGrant"/> and <see cref="Release"/>), for a
    /// <see cref="TransferHolds"/> that adds or merges an entry.
    /// </summary>
    private static void CountHoldEntry(LockResource resource, LockMode mode, int delta)
    {
        if (resource.PageOfTable is { } paged && mode is LockMode.Shared or LockMode.Update or LockMode.Exclusive)
            _ = Interlocked.Add(ref paged.ActivePageLocks, delta);
        if (resource.OwningTable is not { } table)
            return;
        if (mode is LockMode.Exclusive or LockMode.RangeExclusiveExclusive)
        {
            _ = Interlocked.Add(ref table.ActiveDataWriters, delta);
            Volatile.Write(ref resource.WriterHolds, resource.WriterHolds + delta);
        }
        else if (mode == LockMode.Update)
        {
            _ = Interlocked.Add(ref table.ActiveUpdateLocks, delta);
        }
        if (resource.KeyGroup is { } group)
        {
            _ = Interlocked.Add(ref group.Holds, delta);
            _ = Interlocked.Add(ref table.ActiveKeyRangeLocks, delta);
        }
    }

    /// <summary>Whether <paramref name="owner"/> holds <paramref name="resource"/> in any mode.</summary>
    public bool HoldsAny(LockResource resource, SessionToken owner)
    {
        lock (this.gate)
            return resource.Holders.Exists(hold => ReferenceEquals(hold.Owner, owner));
    }

    /// <summary>How many acquisitions of <paramref name="mode"/> by <paramref name="owner"/> on <paramref name="resource"/> are outstanding.</summary>
    public int HoldCount(LockResource resource, LockMode mode, SessionToken owner)
    {
        lock (this.gate)
        {
            foreach (var hold in resource.Holders)
            {
                if (ReferenceEquals(hold.Owner, owner) && hold.Mode == mode)
                    return hold.Count;
            }
            return 0;
        }
    }

    /// <summary>
    /// Whether <paramref name="owner"/> already holds <paramref name="mode"/>
    /// on <paramref name="resource"/> — lets a caller that re-covers the same
    /// keys once per outer row skip the re-entrant acquisition, which would
    /// otherwise pile up one held-lock entry per pass.
    /// </summary>
    public bool IsHeldBy(LockResource resource, LockMode mode, SessionToken owner)
    {
        lock (this.gate)
        {
            foreach (var hold in resource.Holders)
            {
                if (ReferenceEquals(hold.Owner, owner) && hold.Mode == mode)
                    return true;
            }
            return false;
        }
    }

    /// <summary>Whether <paramref name="owner"/> holds <paramref name="resource"/> in any mode.</summary>
    public bool IsHeldBy(LockResource resource, SessionToken owner)
    {
        lock (this.gate)
            return resource.Holders.Exists(hold => ReferenceEquals(hold.Owner, owner));
    }

    /// <summary>
    /// Whether <paramref name="owner"/> holds <paramref name="resource"/> in a
    /// key-range mode that fences the gap below it.
    /// </summary>
    public bool HoldsRangeMode(LockResource resource, SessionToken owner)
    {
        lock (this.gate)
        {
            foreach (var hold in resource.Holders)
            {
                if (ReferenceEquals(hold.Owner, owner) && hold.Mode is LockMode.RangeSharedShared or LockMode.RangeSharedUpdate or LockMode.RangeExclusiveExclusive)
                    return true;
            }
            return false;
        }
    }

    /// <summary><see cref="HoldsRangeMode"/> for any session.</summary>
    public bool HasRangeHolder(LockResource resource)
    {
        lock (this.gate)
            return resource.Holders.Exists(static hold => hold.Mode is LockMode.RangeSharedShared or LockMode.RangeSharedUpdate or LockMode.RangeExclusiveExclusive);
    }

    /// <summary>
    /// The plain mode a key-range mode's key part behaves as — the S, U or X
    /// another session's row lock on the anchored key is tested against.
    /// </summary>
    internal static LockMode KeyPartOf(LockMode rangeMode) => rangeMode switch
    {
        LockMode.RangeSharedShared => LockMode.Shared,
        LockMode.RangeSharedUpdate => LockMode.Update,
        LockMode.RangeExclusiveExclusive => LockMode.Exclusive,
        _ => rangeMode,
    };

    /// <summary>
    /// True if any conflicting holder's
    /// <see cref="SessionToken.CurrentExecutingThreadId"/>
    /// equals the caller's current managed thread id — those threads
    /// can't make progress while this one is the requester.
    /// </summary>
    private static bool IsConflictingHolderOnSameThread(LockResource resource, LockMode mode, SessionToken owner)
    {
        var myThread = Environment.CurrentManagedThreadId;
        foreach (var hold in resource.Holders)
        {
            if (ReferenceEquals(hold.Owner, owner) || SharesSessionScope(hold.Owner, owner))
                continue;
            if (IsCompatible(hold.Mode, mode))
                continue;
            // Another request of the caller's own session, parked while this
            // one runs, holds it, not the statement this thread runs: the wait
            // goes on until a timeout ends it, as real's mostly does — its
            // deadlock monitor ended 5 of 27 such waits with Msg 1205 ("lock
            // | generic waitable object") within five seconds, whatever the
            // lock (probed 2026-10-05 and 2026-10-08 against SQL Server 2025).
            if (hold.Owner.RequestParked)
                continue;
            if (hold.Owner.Acting.CurrentExecutingThreadId == myThread)
                return true;
        }
        return false;
    }

    /// <summary>Whether another request of the caller's own session, parked while this one runs, holds <paramref name="resource"/> against it.</summary>
    private static bool IsHeldByOwnParkedRequest(LockResource resource, LockMode mode, SessionToken owner)
    {
        foreach (var hold in resource.Holders)
        {
            if (hold.Owner.RequestParked && !ReferenceEquals(hold.Owner, owner) && !IsCompatible(hold.Mode, mode) && ReferenceEquals(hold.Owner.Acting, owner.Acting))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Walks the wait-for graph from each conflicting holder, looking for a
    /// path that leads back to <paramref name="caller"/> — a textbook deadlock
    /// cycle (caller → resource → conflicting holder → … → caller). Returns
    /// <see langword="null"/> when there is none, else the cycle's victim: the
    /// session in it with the lowest <c>SET DEADLOCK_PRIORITY</c>, of those the
    /// one whose transaction has written the least log, whoever closed the
    /// cycle (probed 2026-12-29 against SQL Server 2025, which ends either at
    /// random where they have written alike; here the caller). Reads
    /// <see cref="LockResource.Holders"/> and
    /// <see cref="SessionToken.WaitingOnResource"/> under the manager's gate —
    /// consistent snapshot. With <paramref name="leavesTimeouts"/> a cycle
    /// through a wait soon over (<see cref="TimesOutFirst"/>) counts as none.
    /// </summary>
    private static SessionToken? FindDeadlockVictim(LockResource resource, LockMode mode, SessionToken caller, bool leavesTimeouts, out List<SessionToken>? cycle)
    {
        cycle = null;
        var visited = new HashSet<SessionToken>(ReferenceEqualityComparer.Instance);
        var path = new List<SessionToken>();
        foreach (var blocker in Blockers(resource, mode, caller))
        {
            if (!WalkBack(blocker, caller, visited, path))
                continue;
            if (leavesTimeouts && path.Exists(static waiter => TimesOutFirst(waiter.WaitTimeoutMillis)))
            {
                path.Clear();
                continue;
            }
            var victim = caller;
            var lowest = (Priority: PriorityOf(caller), Written: WrittenBy(caller));
            foreach (var participant in path)
            {
                // A cycle already resolving through its chosen victim.
                if (participant.ChosenAsDeadlockVictim)
                    return participant;
                var candidate = (Priority: PriorityOf(participant), Written: WrittenBy(participant));
                if (candidate.CompareTo(lowest) < 0)
                    (victim, lowest) = (participant, candidate);
            }
            path.Insert(0, caller);
            cycle = path;
            return victim;
        }
        return null;
    }

    /// <summary>
    /// Captures the cycle <paramref name="waitFor"/> — the requester first,
    /// each session waiting on the next, the last on the requester — for its
    /// victim to report, when anything reports deadlocks: a trace flag or an
    /// event session (<c>Simulation.ReportsDeadlocks</c>). Caller holds the gate.
    /// </summary>
    private void CaptureDeadlock(SessionToken victim, List<SessionToken>? waitFor, LockResource resource, LockMode mode, bool requesterWaited)
    {
        if (waitFor is null || this.OwningSimulation is not { } simulation || !simulation.ReportsDeadlocks())
            return;
        var count = waitFor.Count;
        var at = waitFor.IndexOf(victim);
        var edges = new DeadlockCycle.Edge[count];
        for (var k = 0; k < count; k++)
        {
            var i = (((at - k) % count) + count) % count;
            var waiter = waitFor[i];
            var holder = waitFor[(i + 1) % count];
            var (waitsOn, waitMode) = i == 0 ? (resource, mode) : (waiter.WaitingOnResource!, waiter.WaitingForMode!.Value);
            var started = i == 0 && !requesterWaited ? Environment.TickCount64 : waiter.WaitStartedTicks;
            edges[k] = new DeadlockCycle.Edge(waiter, waitsOn, waitMode, holder, HeldMode(waitsOn, holder, waitMode), started);
        }
        victim.DeadlockCycle = new DeadlockCycle(edges, Interlocked.Increment(ref simulation.DeadlockCount));
    }

    /// <summary>The mode <paramref name="holder"/> blocks a <paramref name="waitMode"/> request on <paramref name="resource"/> in: its conflicting hold, else its request queued ahead.</summary>
    private static LockMode HeldMode(LockResource resource, SessionToken holder, LockMode waitMode)
    {
        LockMode? any = null;
        foreach (var hold in resource.Holders)
        {
            if (!ReferenceEquals(hold.Owner, holder) && !SharesSessionScope(hold.Owner, holder))
                continue;
            if (!IsCompatible(hold.Mode, waitMode))
                return hold.Mode;
            any ??= hold.Mode;
        }
        foreach (var (queued, queuedMode) in resource.Queue ?? [])
        {
            if (ReferenceEquals(queued, holder))
                return queuedMode;
        }
        return any ?? waitMode;
    }

    /// <summary>
    /// Whether a wait of <paramref name="timeoutMillis"/> mostly ends before real
    /// looks for the deadlock it is part of, which it does every five seconds,
    /// or sooner after it has found one, so the session times out instead: of
    /// four tries each, a wait of 64 ms always did, one of 1.5 s twice and one of
    /// 3 s or more never (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    private static bool TimesOutFirst(int timeoutMillis) => timeoutMillis is >= 0 and < 2000;

    // How often real looks for deadlocks.
    private const int DeadlockSearchMillis = 5000;

    // The sessions waiting on a lock, and when SearchForDeadlocks next runs, 0
    // while nobody has waited briefly since it last did.
    private readonly HashSet<SessionToken> waiting = new(ReferenceEqualityComparer.Instance);
    private long nextDeadlockSearch;

    /// <summary>
    /// Looks at every session waiting as real's periodic search does, brief
    /// waits included, which a request closing a cycle leaves to their timeouts:
    /// two sessions that each poll for the other's lock, a few milliseconds at a
    /// time, never end otherwise. Caller holds the gate.
    /// </summary>
    private void SearchForDeadlocks()
    {
        this.nextDeadlockSearch = 0;
        foreach (var waiter in this.waiting)
        {
            if (waiter is { WaitingOnResource: { } resource, WaitingForMode: { } mode, ChosenAsDeadlockVictim: false }
                && FindDeadlockVictim(resource, mode, waiter, leavesTimeouts: false, out var cycle) is { ChosenAsDeadlockVictim: false } victim)
            {
                this.EndAsVictim(victim, cycle, resource, mode, requesterWaited: true);
            }
        }
    }

    // Ends another session's wait as a deadlock's victim.
    private void EndAsVictim(SessionToken victim, List<SessionToken>? cycle, LockResource resource, LockMode mode, bool requesterWaited)
    {
        victim.ChosenAsDeadlockVictim = true;
        this.CaptureDeadlock(victim, cycle, resource, mode, requesterWaited);
        victim.Wake();
        RaceSchedule.LockReleased();
    }

    private static int PriorityOf(SessionToken session) => session.TryResolveActing()?.DeadlockPriority ?? 0;

    private static long WrittenBy(SessionToken session) => session.TryResolveActing()?.WrittenLogLength ?? 0;

    /// <summary>
    /// DFS step: is <paramref name="blocker"/> transitively waiting on a
    /// resource <paramref name="target"/> holds? Skips already-visited
    /// connections to break finite cycles in the walk (degenerate
    /// cycles within the holder set itself). On success
    /// <paramref name="path"/> holds the blockers the cycle runs through. A
    /// session holds its cursors' scroll locks under a token of their own, so
    /// a blocker is followed through whichever of its session's tokens waits.
    /// </summary>
    private static bool WalkBack(SessionToken blocker, SessionToken target, HashSet<SessionToken> visited, List<SessionToken> path)
    {
        if (blocker.WaitingOnResource is null && !blocker.RequestParked && blocker.TryResolveActing()?.WaitRecord is { } waiting)
            blocker = waiting;
        if (!visited.Add(blocker))
            return false;
        if (blocker.WaitingOnResource is not { } waitsOn || blocker.WaitingForMode is not { } waitsFor)
            return false;
        path.Add(blocker);
        foreach (var next in Blockers(waitsOn, waitsFor, blocker))
        {
            if (ReferenceEquals(next, target) || SharesSessionScope(next, target))
                return true;
            if (WalkBack(next, target, visited, path))
                return true;
        }
        path.RemoveAt(path.Count - 1);
        return false;
    }

    /// <summary>
    /// The sessions a request of <paramref name="mode"/> by
    /// <paramref name="requester"/> on <paramref name="resource"/> waits for:
    /// the holders whose modes it conflicts with, and — unless it converts a
    /// hold of its own — the waiters queued ahead of it it conflicts with
    /// (<see cref="TryGrant"/>). A holder whose mode the request is compatible
    /// with isn't one: counting every holder once reported a cycle through a
    /// session sharing the resource compatibly.
    /// </summary>
    private static List<SessionToken> Blockers(LockResource resource, LockMode mode, SessionToken requester)
    {
        var blockers = new List<SessionToken>();
        var held = HeldBy.None;
        foreach (var hold in resource.Holders)
        {
            if (ReferenceEquals(hold.Owner, requester) || SharesSessionScope(hold.Owner, requester))
                held |= hold.Mode == LockMode.SchemaStability ? HeldBy.SchemaStability : HeldBy.Other;
            else if (!IsCompatible(hold.Mode, mode) && hold.Since <= requester.AwaitsHoldsSince)
                blockers.Add(hold.Owner);
        }
        if ((held & HeldBy.Other) == 0 && requester.AwaitsHoldsSince == long.MaxValue && resource.Queue is { Count: > 0 } queue)
        {
            foreach (var (waiter, waiting) in queue)
            {
                if (ReferenceEquals(waiter, requester))
                    break;
                if (Converts(held, waiting))
                    break;
                if (!IsCompatible(waiting, mode) && waiter.AwaitsHoldsSince == long.MaxValue)
                    blockers.Add(waiter);
            }
        }
        return blockers;
    }

    /// <summary>
    /// Whether <paramref name="holder"/>'s locks are <paramref name="requester"/>'s
    /// own though the tokens differ: the holder is the session's cursor scope
    /// (<see cref="SessionToken.IsSessionScope"/>) and the requester one of its
    /// requests, or the requester a MARS request's token
    /// (<see cref="SessionToken.IsRequestOwner"/>) and the holder its session's
    /// own token while no request is parked on it, which then holds only what
    /// the session holds — its application locks — or the requester the cursor
    /// scope and the holder its session, whose transaction has the table or
    /// the row (probed 2026-12-25 against SQL Server 2025: a
    /// <c>SCROLL_LOCKS</c> cursor over a table its transaction holds in X).
    /// Neither of the last two while the requester waits with its turn lent
    /// (<see cref="SessionToken.TurnLent"/>): the reader it waits for runs then.
    /// </summary>
    private static bool SharesSessionScope(SessionToken holder, SessionToken requester) =>
        holder.IsSessionScope
            ? ReferenceEquals(holder.RunningMember, requester.Acting) && !requester.IsSessionScope
            : !requester.TurnLent && !holder.RequestParked
                && (requester.IsSessionScope ? ReferenceEquals(requester.RunningMember, holder.Acting) : requester.IsRequestOwner && ReferenceEquals(requester.RunningMember, holder));

    /// <summary>What a requester already holds on the resource it asks for.</summary>
    [Flags]
    private enum HeldBy
    {
        None = 0,

        /// <summary>Only Sch-S, a statement's own schema stability.</summary>
        SchemaStability = 1,

        /// <summary>A data, intent or Sch-M lock: real's conversion, granted ahead of every queued request.</summary>
        Other = 2,
    }

    /// <summary>
    /// Whether a requester holding <paramref name="held"/> goes ahead of a
    /// request queued in <paramref name="waiting"/>. A data or intent hold is
    /// real's conversion and goes ahead of all of them. A statement's Sch-S
    /// is the simulator's own, held through execution where real holds it only
    /// while compiling: it goes ahead only of a request that waits for that
    /// Sch-S itself — a Sch-M, which could never be granted first, so queueing
    /// behind it is a deadlock real doesn't meet — and keeps its turn behind
    /// any other, as real's execution-time request does (probed 2026-10-03
    /// against SQL Server 2025: a <c>TABLOCK</c> read waits behind a waiting
    /// <c>TABLOCKX</c>).
    /// </summary>
    private static bool Converts(HeldBy held, LockMode waiting) =>
        (held & HeldBy.Other) != 0 || ((held & HeldBy.SchemaStability) != 0 && !IsCompatible(LockMode.SchemaStability, waiting));

    /// <summary>
    /// Static compatibility matrix. Schema family (Sch-S / Sch-M),
    /// intent family (IS / IX / SIX), and data family (S / U / X) cover
    /// 8 modes. Most cross-family pairs are compatible (Sch-S coexists
    /// with everything; IS coexists with all data modes except X); a few
    /// fail (S × IX, U × IX, X × any-intent). The full table is below.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Matrix (held → requested):
    /// <code>
    ///         Sch-S Sch-M IS    IX    SIX   S     U     X
    /// Sch-S   ✓     ✗     ✓     ✓     ✓     ✓     ✓     ✓
    /// Sch-M   ✗     ✗     ✗     ✗     ✗     ✗     ✗     ✗
    /// IS      ✓     ✗     ✓     ✓     ✓     ✓     ✓     ✗
    /// IX      ✓     ✗     ✓     ✓     ✗     ✗     ✗     ✗
    /// SIX     ✓     ✗     ✓     ✗     ✗     ✗     ✗     ✗
    /// S       ✓     ✗     ✓     ✗     ✗     ✓     ✓     ✗
    /// U       ✓     ✗     ✓     ✗     ✗     ✓     ✗     ✗
    /// X       ✓     ✗     ✗     ✗     ✗     ✗     ✗     ✗
    /// </code>
    /// </para>
    /// </remarks>
    internal static bool IsCompatible(LockMode held, LockMode requested) =>
        (held, requested) switch
        {
            // Range family first, settled before its pairs can fall through
            // into the row / table arms below. A key-lock anchor also carries
            // plain S / U / X (a unique index's point lock, a writer's instant
            // X), so the mixed cells are real's key-range matrix: a range
            // mode's key part acts as the S / U / X it names, RangeI-N tests
            // only the gap and so passes every plain mode, and RangeX-X passes
            // nothing.
            (LockMode.RangeSharedShared, LockMode.RangeSharedShared) => true,
            (LockMode.RangeSharedShared, LockMode.RangeSharedUpdate) => true,
            (LockMode.RangeSharedUpdate, LockMode.RangeSharedShared) => true,
            (LockMode.RangeInsertNull, LockMode.RangeInsertNull) => true,
            (LockMode.RangeInsertNull, LockMode.Shared or LockMode.Update or LockMode.Exclusive) => true,
            (LockMode.Shared or LockMode.Update or LockMode.Exclusive, LockMode.RangeInsertNull) => true,
            (LockMode.RangeSharedShared, LockMode.Shared or LockMode.Update) => true,
            (LockMode.Shared or LockMode.Update, LockMode.RangeSharedShared) => true,
            (LockMode.RangeSharedUpdate, LockMode.Shared) => true,
            (LockMode.Shared, LockMode.RangeSharedUpdate) => true,
            (LockMode.RangeSharedShared or LockMode.RangeSharedUpdate or LockMode.RangeExclusiveExclusive or LockMode.RangeInsertNull, _) => false,
            (_, LockMode.RangeSharedShared or LockMode.RangeSharedUpdate or LockMode.RangeExclusiveExclusive or LockMode.RangeInsertNull) => false,
            // Sch-M conflicts with everything.
            (LockMode.SchemaModification, _) => false,
            (_, LockMode.SchemaModification) => false,
            // Sch-S is compatible with everything else.
            (LockMode.SchemaStability, _) => true,
            (_, LockMode.SchemaStability) => true,
            // BU passes only another load's.
            (LockMode.BulkUpdate, LockMode.BulkUpdate) => true,
            (LockMode.BulkUpdate, _) or (_, LockMode.BulkUpdate) => false,
            // IU passes the intents and S, not U, SIX or X.
            (LockMode.IntentUpdate, LockMode.IntentShared or LockMode.IntentUpdate or LockMode.IntentExclusive or LockMode.Shared) => true,
            (LockMode.IntentShared or LockMode.IntentUpdate or LockMode.IntentExclusive or LockMode.Shared, LockMode.IntentUpdate) => true,
            (LockMode.IntentUpdate, _) => false,
            (_, LockMode.IntentUpdate) => false,
            // X is exclusive against every other data/intent mode.
            (LockMode.Exclusive, _) => false,
            (_, LockMode.Exclusive) => false,
            // IS coexists with everything that isn't X (already excluded above).
            (LockMode.IntentShared, _) => true,
            (_, LockMode.IntentShared) => true,
            // IX coexists with IX (already-handled above with IS).
            (LockMode.IntentExclusive, LockMode.IntentExclusive) => true,
            // SIX × IX, SIX × SIX, SIX × S/U all conflict.
            (LockMode.SharedIntentExclusive, _) => false,
            (_, LockMode.SharedIntentExclusive) => false,
            // S / U cases. IX × S, IX × U all conflict (caught here).
            (LockMode.IntentExclusive, _) => false,
            (_, LockMode.IntentExclusive) => false,
            // Data family: S × S, S × U, U × S compatible; U × U conflict.
            (LockMode.Shared, LockMode.Shared) => true,
            (LockMode.Shared, LockMode.Update) => true,
            (LockMode.Update, LockMode.Shared) => true,
            _ => false,
        };
}
