using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// One base table of a cursor's query as <c>DECLARE</c> bound it: what an
/// <c>OPEN</c> or a <c>FETCH</c> takes its locks by, each at the isolation
/// level the session runs at then (<see cref="Selection.CursorReads"/>).
/// </summary>
internal sealed class CursorReadSite(HeapTable table, Selection.TableHintInfo hints)
{
    public readonly HeapTable Table = table;

    public readonly Selection.TableHintInfo Hints = hints;
}

partial class Selection
{
    /// <summary>
    /// What one <c>OPEN</c> or <c>FETCH</c> reads its cursor's tables under.
    /// Real's fetch reads as a <c>SELECT</c> of the cursor's query would at
    /// that moment (probed 2026-12-25 against SQL Server 2025, every kind of
    /// cursor at every isolation level): the level the session is at, whatever
    /// it was at the <c>DECLARE</c>, the table's lock taken anew, a wait on
    /// each row another transaction is writing as the fetch reaches it and not
    /// on one further along, the versions a versioned read sees, and what a
    /// hint asks.
    /// </summary>
    /// <remarks>
    /// The rows a fetch chooses among are listed before any is locked. One read
    /// after a wait is taken as it then stands, and one gone from its place is
    /// followed by its key to where a delete and insert put it
    /// (<see cref="CursorTableRead.Follow"/>), so a fetch goes on from row to
    /// row whatever is written meanwhile. Only a query whose rows can't be read
    /// one by one, or no order is kept of, is listed again after a wait
    /// (<see cref="StartsOver"/>).
    /// </remarks>
    internal sealed class CursorReads : IDisposable
    {
        private readonly CursorReads? enclosing;
        private readonly Dictionary<CursorReadSite, DataLockPlan> plans = new(ReferenceEqualityComparer.Instance);
        private readonly bool limited;
        private long lockWaits;

        // How often the rows are listed before their tables are locked.
        private const int PatientListings = 16;

        public readonly BatchContext Batch;

        /// <summary>
        /// Whether the fetch locks the row it comes to for the cursor, and so
        /// reads the rows as they stand, waiting for whoever is writing one,
        /// even where <c>READ_COMMITTED_SNAPSHOT</c> gives other reads
        /// versions, a keyset's <c>OPEN</c> among them (probed 2026-12-25
        /// against SQL Server 2025).
        /// </summary>
        public readonly bool ScrollLocks;

        /// <summary>Set once something was waited for, which may have changed any row listed.</summary>
        public bool Waited;

        /// <summary>Set once a row read at its address turned out to be there no longer.</summary>
        public bool MetGone;

        /// <summary>Set where a dynamic cursor's order may lack the row its step comes to, which is to look on in a new one, past <see cref="Passed"/>.</summary>
        public bool LooksAgain;

        /// <summary>The place the step has passed, which it looks on from; null while it has passed none.</summary>
        public CursorRow? Passed;

        /// <summary>The row a SERIALIZABLE step has locked the range up to, once it has: none can come in ahead of it.</summary>
        public CursorRow? Fenced;

        /// <summary>Whether a SERIALIZABLE step has locked the range past its last row.</summary>
        public bool EndFenced;

        /// <summary>Each of the plan's base tables, as its <see cref="CursorSourcePlan.IdentityTables"/> lists them.</summary>
        public readonly CursorTableRead[] Tables;

        /// <summary>The rows listed since <see cref="Begin"/> that another transaction is writing.</summary>
        public readonly List<(CursorTableRead Table, (int Page, int Slot) Address)> InFlight = [];

        /// <summary>
        /// Begins the reads of <paramref name="cursorPlan"/>, null for a cursor
        /// that runs its query whole. <paramref name="stepped"/> says they
        /// read one row on from the last, so that a SERIALIZABLE read may lock
        /// each key as it reaches it, and <paramref name="fenced"/> that the
        /// transaction holds every key they reach already.
        /// </summary>
        public CursorReads(BatchContext batch, CursorSourcePlan? cursorPlan, bool scrollLocks = false, bool stepped = false, bool fenced = false)
        {
            this.Batch = batch;
            this.ScrollLocks = scrollLocks;
            this.enclosing = batch.CursorReads;
            this.limited = cursorPlan is { HasRowLimit: true };
            batch.CursorReads = this;
            this.Tables = new CursorTableRead[cursorPlan?.IdentityTables.Length ?? 0];
            try
            {
                if (cursorPlan is not null)
                    this.AddTables(cursorPlan, 0);
                foreach (var table in this.Tables)
                {
                    if (!fenced)
                        table.SettleFence(stepped && this.Tables.Length == 1 && cursorPlan!.OrderBy.Count == 0);
                }
            }
            catch
            {
                this.Dispose();
                throw;
            }
            this.Begin();
        }

        /// <summary>Whether the reads lock the rows they return, one by one.</summary>
        public bool LocksRows => Array.Exists(this.Tables, static table => table.LocksRows);

        /// <summary>Whether a table's whole key space is locked for the reads, which a transaction then holds to its end.</summary>
        public bool FencesWhole => Array.Exists(this.Tables, static table => table.FencesWhole);

        private void AddTables(CursorSourcePlan plan, int offset)
        {
            for (var i = 0; i < plan.Slots.Length; i++)
            {
                var at = offset + plan.SlotIdentityOffset[i];
                if (plan.Slots[i].Nested is { } nested)
                    this.AddTables(nested, at);
                else
                    this.Tables[at] = new CursorTableRead(this, plan, i);
            }
        }

        /// <summary>The lock plan of a read <c>DECLARE</c> bound at <paramref name="site"/>, its table's lock taken the first time.</summary>
        public DataLockPlan PlanOf(CursorReadSite site)
        {
            if (!this.plans.TryGetValue(site, out var plan))
                this.plans.Add(site, plan = this.Batch.AcquireDataLockIfApplicable(site.Table, site.Hints, isWrite: false));
            return plan;
        }

        /// <summary>
        /// Lists the rows again, for a query whose rows can only be, those
        /// locked since <see cref="Keep"/> let go. Beside writers that never
        /// pause nothing else says that ends, so <paramref name="listings"/>,
        /// how often it has been, locks the tables in the end. A listing that
        /// has to be had <paramref name="whole"/>, no row of it in flight, may
        /// never be otherwise, so it locks them even where the transaction
        /// writes the table, though two that did may deadlock.
        /// </summary>
        public void ListAgain(ref int listings, bool whole = false)
        {
            this.Reject();
            if (++listings >= PatientListings)
            {
                foreach (var table in this.Tables)
                    table.HoldWritersOff(whole);
            }
            this.Begin();
        }

        /// <summary>Begins listing the rows to choose among, anew after a wait.</summary>
        public void Begin()
        {
            this.InFlight.Clear();
            this.Waited = this.MetGone = this.LooksAgain = false;
            this.lockWaits = this.Batch.Connection.LockOwner.LockWaits;
            foreach (var table in this.Tables)
                table.Begin();
        }

        /// <summary>The keys each table is sought by, for a DYNAMIC cursor's order to list alone; null for a table whose rows it lists all of.</summary>
        public KeyFence?[] SoughtKeys() => Array.ConvertAll(this.Tables, static table => table.SoughtBy(null));

        /// <summary>Whether every table is read at a snapshot, which nothing written since the reads began shows in.</summary>
        public bool AreVersioned => Array.TrueForAll(this.Tables, static table => table.Snapshot is not null);

        /// <summary>Whether a read locks each key as it reaches it, and what no key can come before then.</summary>
        public bool FencesAsScanned => Array.Exists(this.Tables, static table => table.FencesAsScanned);

        /// <summary>Whether a wait since <see cref="Begin"/> may have changed what was listed.</summary>
        public bool StartsOver => this.Waited || this.Batch.Connection.LockOwner.LockWaits != this.lockWaits;

        /// <summary>
        /// Waits out the transactions writing the base rows of
        /// <paramref name="rows"/> in flight, or, under a row limit, which any
        /// row may fall to, all those <see cref="InFlight"/> holds; false when
        /// there were none. The rows' tables are the plan's from
        /// <paramref name="offset"/> on.
        /// </summary>
        public bool AwaitInFlight(List<CursorRow> rows, int offset = 0)
        {
            if (this.limited && offset == 0)
                return this.AwaitInFlight();
            var any = false;
            foreach (var row in rows)
            {
                if (!row.InFlight)
                    continue;
                this.AwaitRow(row, offset);
                any = true;
            }
            this.Waited |= any;
            return any;
        }

        /// <summary>Waits out the transactions writing the base rows of <paramref name="row"/>, whose tables are the plan's from <paramref name="offset"/> on.</summary>
        public void AwaitRow(CursorRow row, int offset = 0)
        {
            for (var i = 0; i < row.Rids.Length; i++)
            {
                if (row.Rids[i] is { } address)
                    this.Tables[offset + i].Await(address);
            }
        }

        /// <summary>Waits out the transactions writing the rows <see cref="InFlight"/> holds; false when there were none.</summary>
        public bool AwaitInFlight()
        {
            if (this.InFlight.Count == 0)
                return false;
            foreach (var (table, address) in this.InFlight)
                table.Await(address);
            this.Waited = true;
            return true;
        }

        /// <summary>Takes the locks reading <paramref name="row"/>, a listed row, keeps: false when it is no longer as it was listed.</summary>
        public bool LockAsListed(CursorRow row)
        {
            for (var i = 0; i < this.Tables.Length; i++)
            {
                if (row.Rids[i] is { } address && !this.Tables[i].LockListed(address))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Takes the locks reading <paramref name="row"/>, chosen among listed
        /// rows, keeps: false when a wait for one, or a write ahead of it, may
        /// have changed the row or the choice.
        /// </summary>
        public bool Lock(CursorRow row) => this.LockAsListed(row) && !this.StartsOver;

        /// <summary>
        /// Whether the row the reads came to is still as they read it, at
        /// <paramref name="addresses"/>, for a lock taken on it since.
        /// </summary>
        public bool StandsAsRead((int Page, int Slot)?[] addresses)
        {
            for (var i = 0; i < addresses.Length; i++)
            {
                if (addresses[i] is { } address && !this.Tables[i].StandsAsRead(address))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Whether <paramref name="row"/>, chosen among listed rows, is the
        /// read's: its locks are taken, or whoever is writing it is waited
        /// for and the rows are to be listed again.
        /// </summary>
        public bool Settles(CursorRow row)
        {
            if (!row.InFlight)
            {
                if (this.Lock(row))
                    return true;
                this.Waited = true;
                return false;
            }
            this.AwaitRow(row);
            this.Waited = true;
            return false;
        }

        /// <summary>Lets go of the row locks taken since <see cref="Keep"/>, of a row that doesn't qualify.</summary>
        public void Reject()
        {
            foreach (var table in this.Tables)
                table.Reject();
        }

        /// <summary>Keeps the row locks taken so far as the read's plan says.</summary>
        public void Keep()
        {
            foreach (var table in this.Tables)
                table.Keep();
        }

        /// <summary>Locks the end of the rows, reached: real's SERIALIZABLE scan holds the range past its last key.</summary>
        public void ReachEnd()
        {
            foreach (var table in this.Tables)
                table.LockEnd();
        }

        public void Dispose() => this.Batch.CursorReads = this.enclosing;
    }

    /// <summary>
    /// What <paramref name="excluders"/>, a cursor query's WHERE over
    /// <paramref name="sources"/>, gives a seek of source
    /// <paramref name="index"/>: the columns it equates with a value and those
    /// it bounds. <paramref name="correlated"/> takes a value an enclosing
    /// query's row supplies too.
    /// </summary>
    internal static (Dictionary<int, Expression[]> Equalities, Dictionary<int, RangeBoundExprs> Bounds) CollectCursorSeeks(FromSource[] sources, int index, BooleanExpression[] excluders, bool correlated)
    {
        List<BooleanExpression> conjuncts = [];
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        return (CollectColumnEqualities(sources[index], conjuncts, correlated, sources), CollectRangeBounds(sources[index], conjuncts, correlated, sources));
    }

    /// <summary>Whether <paramref name="projection"/> is a column of source <paramref name="index"/> as it stands, and the ordinal it is sought by.</summary>
    internal static bool PassesColumn(Expression projection, FromSource[] sources, int index, out int ordinal)
    {
        ordinal = -1;
        if (Unwrapped(projection) is not Reference reference || TryBindSourceColumn(sources, reference.ReferencedName) is not (var source, var column) || source != index)
            return false;
        ordinal = sources[index].StorageOrdinals is { } ordinals ? ordinals[column] : column;
        return ordinal >= 0;
    }

    /// <summary>
    /// One base table of a cursor's plan as an <c>OPEN</c> or a <c>FETCH</c>
    /// reads it (<see cref="CursorReads"/>).
    /// </summary>
    internal sealed class CursorTableRead
    {
        public readonly CursorReads Reads;
        private readonly BatchContext batch;
        private readonly HeapTable table;
        private readonly CursorSourcePlan owner;
        private readonly int slot;
        private readonly DataLockPlan plan;
        private readonly List<(int Page, int Slot)> taken = [];
        private LockResource? rejected;
        private (KeyFence? Fence, bool Settled) fence;
        private int listedAt;
        private ((int Page, int Slot) Address, byte[] Bytes)? lastRead;

        // Each row listed, as it was, for a read that locks the ones it keeps
        // once they are chosen; null for any other.
        private readonly Dictionary<(int Page, int Slot), byte[]>? listed;
        private bool atRest;

        /// <summary>The snapshot the read sees its rows at; null for a read of the rows as they stand.</summary>
        public readonly long? Snapshot;

        public CursorTableRead(CursorReads reads, CursorSourcePlan owner, int slot)
        {
            this.Reads = reads;
            this.batch = reads.Batch;
            this.owner = owner;
            this.slot = slot;
            this.table = owner.Slots[slot].Table!;
            this.plan = owner.Sources[slot].HeapPlan is { } declared ? this.batch.PlanForRead(this.table, declared) : DataLockPlan.Bypass;
            this.Snapshot = reads.ScrollLocks && !this.table.IsMemoryOptimized && this.batch.Connection.SessionIsolationLevel != System.Data.IsolationLevel.Snapshot
                ? null
                : this.batch.ResolveSnapshotXidForRead(this.table, this.plan);
            if (this.plan.RowMode is not null && this.Locks)
                this.listed = [];
        }

        /// <summary>Whether the read locks every key it may reach before it begins.</summary>
        public bool FencesWhole;

        /// <summary>Whether the read takes a lock on each row it returns, or its page, or its key.</summary>
        public bool LocksRows => this.Locks && (this.plan.RowMode is not null || this.plan.Pages is not null);

        /// <summary>Whether the read takes the rows as they stand, whoever is writing them.</summary>
        public bool IsDirty => this.plan.NoLockReader;

        /// <summary>Whether the table was written <c>WITH (NOLOCK)</c>.</summary>
        public bool ReadsDirtyByHint => this.owner.Sources[this.slot].HeapPlan is { Site.Hints.NoLock: true };

        // Whether another transaction's writes hold the read up, or its rows
        // pass it by: neither a dirty read nor a versioned one.
        private bool Locks => !this.plan.NoLockReader && this.Snapshot is null;

        /// <summary>Notes how the heap stands as its rows are listed.</summary>
        public void Begin()
        {
            // Read ahead of the count of writers: one that began since shows in either.
            this.listedAt = this.table.Heap.WriteSequence;
            this.atRest = !BatchContext.HasWriters(this.table);
            this.listed?.Clear();
        }

        /// <summary>
        /// Whether anything has written the table since <see cref="Begin"/>, so
        /// that the rows as they were listed may hold a key deleted and
        /// inserted again meanwhile in both its places.
        /// </summary>
        public bool Overtaken => this.table.Heap.WriteSequence != this.listedAt;

        /// <summary>
        /// Locks the table in S to the end of the statement, for a read that
        /// waits (<see cref="CursorReads.ListAgain"/>) and whose session, unless
        /// <paramref name="always"/>, writes nothing there: two that did would
        /// each wait on the other.
        /// </summary>
        public void HoldWritersOff(bool always)
        {
            var manager = this.batch.Connection.Simulation.LockManager;
            var table = this.table.TableDataLock;
            if (this.Locks && !this.plan.SkipBlockedRows
                && (always || (!manager.IsHeldBy(table, LockMode.IntentExclusive, this.batch.Connection.LockOwner) && !manager.IsHeldBy(table, LockMode.IntentExclusive, this.batch.Connection.SessionScope))))
            {
                this.batch.AcquireStatementLock(table, LockMode.Shared, this.owner.Sources[this.slot].HeapPlan is { Site.Hints.NoWait: true });
            }
        }

        /// <summary>
        /// Whether the row at <paramref name="address"/> is still what the
        /// read made of it, by what it last read there, else by nothing having
        /// written the table since <see cref="Begin"/>.
        /// </summary>
        public bool StandsAsRead((int Page, int Slot) address) =>
            this.IsDirty
            || (this.lastRead is var (read, bytes) && read == address
                ? this.table.Heap.ReadLiveRow(address.Page, address.Slot) is { } live && live.AsSpan().SequenceEqual(bytes)
                : !this.Overtaken);

        /// <summary>Whether the read locks each key as it reaches it, with the range below.</summary>
        public bool FencesAsScanned => this.plan.Fence is { LocksAsScanned: true };

        /// <summary>
        /// Settles what a SERIALIZABLE read locks beyond its rows: each key as
        /// the read reaches it where it is <paramref name="stepped"/> along
        /// the clustered key, else the keys its <c>WHERE</c> reaches, or all.
        /// </summary>
        public void SettleFence(bool stepped)
        {
            if (this.plan.SerializableRangeMode is null || this.Snapshot is not null)
                return;
            var fence = this.FenceOf(null);
            if (stepped && KeyLockGroup.RowGroupOf(this.table) is not null && ClusteredScan.ServesKeyedOrder(this.table) && fence is null or { Group.IsRowGroup: true })
            {
                this.batch.EnsureSerializableTableLock(this.table, this.plan, asScanned: true);
                return;
            }
            this.FencesWhole = true;
            if (fence is null)
                this.batch.EnsureSerializableTableLock(this.table, this.plan);
            else
                SettleSerializablePhantomFence(this.table, this.plan, this.batch, fence);
        }

        /// <summary>Locks the range past the last key of a read that locks each key as it reaches it.</summary>
        public void LockEnd()
        {
            if (this.plan.Fence is not { LocksAsScanned: true, FencedGroup: { } group })
                return;
            var (commons, intervals) = this.FenceOf(null) is { } sought ? (sought.Commons, sought.Intervals) : (group.Commons, [KeyFenceInterval.Everything]);
            this.batch.AcquireKeyFence(this.table, group, commons, intervals, this.plan.SerializableRangeMode!.Value, KeyFenceKind.Read, lookupRows: false);
        }

        /// <summary>
        /// The table's rows, for a read that chooses among them all: as the
        /// read's snapshot sees them, or as they stand, each another
        /// transaction is writing marked in flight, as it is now and as every
        /// write of it found it, since any of them may be what it is once that
        /// transaction ends. One the <c>WHERE</c> seeks past isn't marked,
        /// unless <paramref name="seeks"/> is false. <c>READPAST</c> leaves
        /// them out.
        /// </summary>
        public IEnumerable<(int Page, int Slot, byte[] Bytes, bool InFlight)> Rows(Func<MultiPartName, SqlValue>? outerResolver, bool seeks = true)
        {
            var sought = seeks ? this.SoughtBy(outerResolver) : null;
            var states = sought is null ? null : this.SoughtStates(sought, this.Locks);
            if (this.Snapshot is { } snapshot)
            {
                foreach (var (page, slot, bytes) in states is null ? BatchContext.SnapshotRows(this.table, this.batch, snapshot) : this.SoughtVersions(sought!, states, snapshot))
                    yield return (page, slot, bytes, false);
                yield break;
            }
            foreach (var (page, slot, bytes, inFlight, before) in states ?? this.States(this.Locks))
            {
                if (!inFlight)
                {
                    _ = this.listed?.TryAdd((page, slot), bytes!);
                    yield return (page, slot, bytes!, false);
                    continue;
                }
                if (this.plan.SkipBlockedRows)
                    continue;
                if (bytes is not null)
                {
                    var reached = !seeks || this.Reaches(outerResolver, bytes);
                    if (reached)
                        this.Reads.InFlight.Add((this, (page, slot)));
                    yield return (page, slot, bytes, reached);
                }
                foreach (var image in before)
                {
                    if (seeks && !this.Reaches(outerResolver, image))
                        continue;
                    this.Reads.InFlight.Add((this, (page, slot)));
                    yield return (page, slot, image, true);
                }
            }
        }

        /// <summary>
        /// Every row the table holds, in whatever state, for an order that
        /// outlives the read: those that stand, those a transaction in flight
        /// has written or taken away, as each of its writes found them, and
        /// those only the read's snapshot still sees; of those in
        /// <paramref name="sought"/> alone, where given.
        /// </summary>
        public IEnumerable<(int Page, int Slot, byte[] Bytes, bool InFlight)> Candidates(KeyFence? sought)
        {
            foreach (var (page, slot, bytes, _, before) in (sought is null ? null : this.SoughtStates(sought, notesFlight: true)) ?? this.States(notesFlight: true))
            {
                if (bytes is not null)
                    yield return (page, slot, bytes, false);
                // Marked in flight, so that nothing judges them.
                foreach (var image in before)
                    yield return (page, slot, image, true);
            }
            if (this.Snapshot is not { } snapshot)
                yield break;
            foreach (var ((page, slot), _) in this.table.Heap.RowVersions)
            {
                if (this.VersionAt((page, slot), snapshot) is { } version)
                    yield return (page, slot, version, false);
            }
        }

        /// <summary>
        /// <see cref="States"/> of the rows <paramref name="sought"/> holds or,
        /// with <paramref name="notesFlight"/>, held before a write in flight,
        /// found through its index; null where others keep writing the table as
        /// they are listed.
        /// </summary>
        private List<(int Page, int Slot, byte[]? Bytes, bool InFlight, byte[][] Before)>? SoughtStates(KeyFence sought, bool notesFlight)
        {
            var heap = this.table.Heap;
            // Much of the table is read sooner by a walk of it.
            var most = heap.RowCount / 4;
            var held = 0;
            foreach (var interval in sought.Intervals)
            {
                held += HeapSeekCache.For(heap).Count(
                    heap, this.table.StoredColumns, heap, sought.Group.Ordinals, sought.Commons, interval.Lower, interval.LowerInclusive, interval.Upper, interval.UpperInclusive, most);
                if (held > most && held > FewRows)
                    return null;
            }
            for (var looks = 0; looks < 4; looks++)
            {
                var generation = Volatile.Read(ref heap.MutationGeneration);
                var states = new List<(int Page, int Slot, byte[]? Bytes, bool InFlight, byte[][] Before)>();
                var met = new HashSet<(int Page, int Slot)>();
                foreach (var interval in sought.Intervals)
                {
                    var keys = HeapSeekCache.For(heap).KeyLockAnchors(
                        heap, this.table.StoredColumns, heap, sought.Group.Ordinals, sought.Commons, interval.Lower, interval.LowerInclusive, interval.Upper, interval.UpperInclusive, int.MaxValue)!;
                    // The last is the key past the interval.
                    for (var i = 0; i < keys.Count - 1; i++)
                    {
                        foreach (var address in keys[i].Rids)
                            Add(address);
                    }
                }
                if (notesFlight && !this.table.SupersededKeyImages.IsEmptyLockFree())
                {
                    foreach (var (_, images) in this.table.SupersededKeyImages)
                    {
                        foreach (var (address, superseded) in images)
                        {
                            foreach (var image in superseded)
                            {
                                if (sought.Holds(this.table, image))
                                    Add(address);
                            }
                        }
                    }
                }
                if (Volatile.Read(ref heap.MutationGeneration) == generation)
                {
                    IndexSeekDiagnostics.Sink?.Add($"CursorSeek({this.table.Name},{states.Count})");
                    return states;
                }

                void Add((int Page, int Slot) address)
                {
                    if (!met.Add(address))
                        return;
                    if (notesFlight)
                    {
                        if (this.StateAt(address) is { } state)
                            states.Add(state);
                    }
                    else if (heap.ReadLiveRow(address.Page, address.Slot) is { } live)
                    {
                        states.Add((address.Page, address.Slot, live, false, []));
                    }
                }
            }
            return null;
        }

        /// <summary>The most rows a cursor finds through an index whatever part of the table they are.</summary>
        private const int FewRows = 256;

        // The rows `sought` holds as the snapshot sees them: of those it holds
        // as they stand, and of every row that stood otherwise.
        private IEnumerable<(int Page, int Slot, byte[] Bytes)> SoughtVersions(KeyFence sought, List<(int Page, int Slot, byte[]? Bytes, bool InFlight, byte[][] Before)> states, long snapshot)
        {
            var addresses = new HashSet<(int Page, int Slot)>(states.Count);
            foreach (var (page, slot, _, _, _) in states)
                _ = addresses.Add((page, slot));
            foreach (var ((page, slot), _) in this.table.Heap.RowVersions)
                _ = addresses.Add((page, slot));
            foreach (var address in addresses)
            {
                if (this.VersionAt(address, snapshot) is { } version && sought.Holds(this.table, version))
                    yield return (address.Page, address.Slot, version);
            }
        }

        /// <summary>The keys the <c>WHERE</c> seeks the table by, null for none: a value of it that raises is for the rows it judges to raise.</summary>
        public KeyFence? SoughtBy(Func<MultiPartName, SqlValue>? outerResolver)
        {
            try
            {
                return this.FenceOf(outerResolver);
            }
            catch (SimulatedSqlException error) when (error.MayBeAskedAgain)
            {
                return null;
            }
        }

        /// <summary>
        /// The table's slots with a row in them, or, with
        /// <paramref name="notesFlight"/>, one that may come back: its bytes,
        /// null once deleted, whether another transaction is writing it and
        /// how each of its writes found it, all of one moment. Looked at apart,
        /// a delete rolled back between two of them left its row in none.
        /// </summary>
        private IEnumerable<(int Page, int Slot, byte[]? Bytes, bool InFlight, byte[][] Before)> States(bool notesFlight)
        {
            var heap = this.table.Heap;
            var reinserted = Volatile.Read(ref this.table.KeysReinserted);
            var reach = notesFlight ? new Heap.WalkReach() : null;
            foreach (var (page, slot, listed) in heap.EnumerateRowsAndDeletes(BatchContext.FirstPageToRead(this.table), reach))
            {
                if (!notesFlight || (this.atRest && heap.WriteSequence == this.listedAt))
                {
                    if (listed is not null)
                        yield return (page, slot, listed, false, []);
                    continue;
                }
                // The slots of rows long deleted, however many there are.
                if (listed is null && !this.batch.MayComeBack(this.table, (page, slot)))
                    continue;
                if (this.StateAt((page, slot)) is { } state)
                    yield return state;
            }
            // A key deleted ahead of the walk and inserted again behind it is
            // in a slot the walk didn't cover. A look or two finds them, each
            // at what was written during the last.
            for (var looks = 0; notesFlight && looks < 16 && Volatile.Read(ref this.table.KeysReinserted) != reinserted; looks++)
            {
                reinserted = Volatile.Read(ref this.table.KeysReinserted);
                foreach (var address in heap.EnumerateSlotsPast(BatchContext.FirstPageToRead(this.table), reach!))
                {
                    if (this.StateAt(address) is { } state)
                        yield return state;
                }
            }
        }

        // What a slot holds, all of one moment; null for a row gone for good.
        private (int Page, int Slot, byte[]? Bytes, bool InFlight, byte[][] Before)? StateAt((int Page, int Slot) address)
        {
            var heap = this.table.Heap;
            byte[]? bytes;
            int sequence;
            bool inFlight;
            byte[][] before;
            do
            {
                sequence = heap.WriteSequence;
                bytes = heap.ReadLiveRow(address.Page, address.Slot);
                before = this.batch.ImagesInFlight(this.table, address);
                inFlight = before.Length != 0 || (bytes is not null && this.batch.IsBeingWritten(this.table, address.Page, address.Slot));
            }
            while (heap.WriteSequence != sequence);
            return bytes is not null || inFlight ? (address.Page, address.Slot, bytes, inFlight, before) : null;
        }

        /// <summary>
        /// Whether <see cref="Follow"/> tells where a row of the table has
        /// gone: a read that waits, of a table whose rows the key an index
        /// finds them by is theirs alone.
        /// </summary>
        public bool Follows => this.Locks && !this.plan.SkipBlockedRows && BatchContext.RowIdentityKey(this.table) is var (ordinals, _)
            && this.owner.IdentityKeys[this.owner.SlotIdentityOffset[this.slot]] is { Uniquified: false, Ordinals: { } named } && named.AsSpan().SequenceEqual(ordinals);

        /// <summary>
        /// Where the row that stood at <paramref name="address"/> under
        /// <paramref name="key"/>, its table's own, stands now, and what it
        /// holds, its lock taken: a transaction that deleted it, whoever's, is
        /// waited for, and one that inserted the key again elsewhere followed
        /// there, as a <c>SELECT</c> follows it
        /// (<see cref="BatchContext.RowsOfDeletedKey"/>). Null once the key is
        /// gone, and for a read that waits for nobody or a table no such key
        /// names the rows of.
        /// </summary>
        public (byte[] Bytes, (int Page, int Slot) Address)? Follow((int Page, int Slot) address, SqlValue[]? key)
        {
            if (!this.Follows || key is null || BatchContext.RowIdentityKey(this.table) is not var (_, commons))
                return null;
            var values = new SqlValue[key.Length];
            for (var i = 0; i < values.Length; i++)
                values[i] = key[i].CoerceTo(commons[i]);
            while (this.batch.RowsOfDeletedKey(this.table, address.Page, address.Slot, this.plan, new SqlValueKey(values), null, out _) is { Count: > 0 } places)
            {
                foreach (var place in places)
                {
                    if (this.RowAt(place, null, byKey: true) is { } bytes)
                        return (bytes, place);
                }
                this.batch.ThrowIfCancelled();
            }
            return null;
        }

        /// <summary>
        /// The row at <paramref name="address"/> as the read sees it, its lock
        /// taken and whoever was writing it waited for, unless the
        /// <c>WHERE</c> seeks past it; null when there is none, or
        /// <c>READPAST</c> passes it. <paramref name="byKey"/> says the read
        /// comes for this very row, whatever the <c>WHERE</c> says. One whose
        /// slot is empty sets <see cref="CursorReads.MetGone"/>.
        /// </summary>
        public byte[]? RowAt((int Page, int Slot) address, Func<MultiPartName, SqlValue>? outerResolver, bool byKey = false)
        {
            var read = this.ReadAt(address, outerResolver, byKey);
            this.lastRead = read is null ? null : (address, read);
            return read;
        }

        private byte[]? ReadAt((int Page, int Slot) address, Func<MultiPartName, SqlValue>? outerResolver, bool byKey)
        {
            if (this.Snapshot is { } snapshot)
                return this.VersionAt(address, snapshot);
            var heap = this.table.Heap;
            while (true)
            {
                var sequence = heap.WriteSequence;
                var live = heap.ReadLiveRow(address.Page, address.Slot);
                if (this.plan.NoLockReader || (!byKey && !this.ReachesAt(outerResolver, address, live)))
                {
                    // Judged by the row and then by how each write in flight
                    // found it: one undone between the two is in neither.
                    if (!this.plan.NoLockReader && heap.WriteSequence != sequence)
                    {
                        this.batch.ThrowIfCancelled();
                        continue;
                    }
                    // An emptied slot doesn't say what the WHERE makes of its key.
                    this.Reads.MetGone |= this.Locks && live is null && !this.batch.MayComeBack(this.table, address);
                    return live;
                }
                if (live is not null)
                {
                    if (!this.Lock(address))
                        return null;
                    if (heap.WriteSequence == sequence)
                        return live;
                    if (heap.ReadLiveRow(address.Page, address.Slot) is { } read
                        && this.batch.SettleReadCommitted(this.table, address.Page, address.Slot, this.plan, read, sequence) is { } settled)
                    {
                        return settled;
                    }
                }
                // Gone, for as long as whoever deleted it may yet take that
                // back: waited for, and looked at again.
                if (this.plan.SkipBlockedRows || !this.batch.MayComeBack(this.table, address))
                {
                    this.Reads.MetGone = true;
                    return null;
                }
                this.batch.ThrowIfCancelled();
                this.Await(address);
                this.Reads.Waited = true;
            }
        }

        private byte[]? VersionAt((int Page, int Slot) address, long snapshot)
        {
            if (!this.table.Heap.TryReadSlot(address.Page, address.Slot, out var bytes, out var sequence))
                bytes = null;
            return VersionStore.ReadSnapshotSlot(this.table, address, bytes, sequence, snapshot, this.batch.Connection.LockOwner);
        }

        /// <summary>
        /// Takes the lock reading the row at <paramref name="address"/> takes,
        /// or waits as a read that keeps none does; false when
        /// <c>READPAST</c> passes it.
        /// </summary>
        public bool Lock((int Page, int Slot) address)
        {
            if (!this.Locks)
                return true;
            if (!this.batch.TouchRowForRead(this.table, address.Page, address.Slot, this.plan))
                return false;
            if (this.plan.RowMode is not null)
                this.taken.Add(address);
            return true;
        }

        /// <summary>
        /// Takes the lock kept on the row at <paramref name="address"/>, listed
        /// before it was locked; false when it may have changed since, or
        /// <c>READPAST</c> passes it.
        /// </summary>
        public bool LockListed((int Page, int Slot) address) =>
            this.listed is null
            || (this.Lock(address) && this.table.Heap.ReadLiveRow(address.Page, address.Slot) is { } held
                && this.listed.TryGetValue(address, out var image) && held.AsSpan().SequenceEqual(image));

        /// <summary>
        /// Waits for the transaction writing the row at
        /// <paramref name="address"/>, or that has deleted it, if it has yet to
        /// end, and notes that the row may be another by now.
        /// </summary>
        public void Await((int Page, int Slot) address)
        {
            if (!this.Locks || this.plan.SkipBlockedRows)
                return;
            var mode = this.plan.RowMode ?? LockMode.Shared;
            if (this.batch.AwaitRowRewriter(this.table, address, mode)
                || (this.table.RowLocks.TryGetValue(address, out var rowLock) && this.batch.AwaitRowWritersOf(this.table, rowLock, mode)))
            {
                this.Reads.Waited = true;
            }
        }

        /// <summary>
        /// Whether the table's rows may be, or have been, other than they
        /// stand: a transaction has some in flight, or the read sees them at a
        /// snapshot some have changed since.
        /// </summary>
        public bool HasOtherStates =>
            !this.table.SupersededKeyImages.IsEmptyLockFree() || (this.Snapshot is not null && !this.table.Heap.RowVersions.IsEmptyLockFree());

        public void Reject()
        {
            if (this.plan.SerializableRangeMode is null)
            {
                foreach (var (page, slot) in this.taken)
                    this.batch.ReleaseRejectedRow(this.table, page, slot, this.plan.RowMode!.Value, ref this.rejected);
            }
            this.taken.Clear();
        }

        public void Keep() => this.taken.Clear();

        private bool ReachesAt(Func<MultiPartName, SqlValue>? outerResolver, (int Page, int Slot) address, byte[]? live)
        {
            if (this.FenceOf(outerResolver) is null || (live is not null && this.Reaches(outerResolver, live)))
                return true;
            foreach (var image in this.batch.ImagesInFlight(this.table, address))
            {
                if (this.Reaches(outerResolver, image))
                    return true;
            }
            return false;
        }

        // Whether the read, seeking by what the WHERE gives an index, meets a
        // row in that state.
        private bool Reaches(Func<MultiPartName, SqlValue>? outerResolver, byte[] image)
        {
            if (this.FenceOf(outerResolver) is not { } sought)
                return true;
            var heap = this.table.Heap;
            return !HeapSeekCache.TryComputeKey(image, sought.Group.Ordinals, sought.Commons, this.table.StoredColumns, heap, out var key)
                || sought.Intervals.Exists(interval => Inside(interval, key));
        }

        // The keys the WHERE seeks, which only a row in flight or a
        // SERIALIZABLE read asks for; an APPLY body's vary by the row it is
        // applied to.
        private KeyFence? FenceOf(Func<MultiPartName, SqlValue>? outerResolver)
        {
            if (this.fence.Settled)
                return this.fence.Fence;
            var (equalities, bounds) = this.owner.SeeksOf(this.slot);
            var sought = ComputeKeyFence(this.owner.Sources[this.slot], this.table, this.batch, outerResolver, equalities, bounds);
            if (outerResolver is null)
                this.fence = (sought, true);
            return sought;
        }
    }
}
