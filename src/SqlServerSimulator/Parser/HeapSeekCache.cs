using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Incrementally-maintained leading-prefix seek index for one <see cref="Heap"/>:
/// maps a promoted key tuple to the row addresses carrying it. Keyed by the
/// leading key-column ordinal; each entry remembers the full prefix (ordinals +
/// promoted types) it was built for. The first seek builds an entry from a full
/// scan and activates the heap's seek journal (<see cref="Heap.ActivateSeekJournal"/>);
/// thereafter, when the heap's <see cref="Heap.MutationGeneration"/> has moved, the
/// entry applies the journal delta (<see cref="Heap.SnapshotSeekJournalSince"/>)
/// rather than rebuilding — the "no warm-up" path. A full rebuild happens only when
/// the requested prefix differs, the journal can't cover the delta (a large bulk
/// mutation trimmed it, or a TRUNCATE invalidated it), or the heap was never
/// journaled. A rolled-back write journals its reversal, so it replays too.
/// <para>
/// Attached per-<see cref="Heap"/> through a <see cref="ConditionalWeakTable{TKey,TValue}"/>
/// keyed on the heap, so it costs nothing until first seeked and is collected with
/// the heap; <see cref="For"/> is the single accessor. Two consumers share it: the
/// query planner (<see cref="Selection"/>'s equality / range / ORDER BY / keyset
/// seeks) and constraint enforcement (<see cref="Simulation"/>'s foreign-key
/// existence + cascade lookups).
/// </para>
/// <para>
/// Buckets hold row addresses, not row bytes, so the cache costs a few words per row
/// rather than a copy of the table. A stale bucket membership is only ever a
/// false-positive — the maintenance never drops a live candidate (inserts and
/// update-new-keys recompute from live row bytes). The query path discards stale
/// entries via the residual WHERE it always keeps; the foreign-key path has no
/// residual filter, so <see cref="AnyRowMatches"/> / <see cref="MatchingRows"/>
/// re-verify each candidate against its live bytes.
/// </para>
/// </summary>
internal sealed class HeapSeekCache
{
    private static readonly ConditionalWeakTable<Heap, HeapSeekCache> caches = [];

    /// <summary>The seek cache attached to <paramref name="heap"/>, created on first use.</summary>
    public static HeapSeekCache For(Heap heap) => caches.GetValue(heap, static _ => new HeapSeekCache());

    private static readonly ConditionalWeakTable<Heap, HeapSeekCache> continuations = [];

    /// <summary>
    /// A second seek cache for <paramref name="heap"/>, whose entries continue
    /// a heap's non-unique index with a unique key (<c>(CustomerId, Id)</c>
    /// for an index on <c>CustomerId</c> beside a nonclustered primary key on
    /// <c>Id</c>), so a read pinning the index's key and ordered by that
    /// unique key (<c>WHERE CustomerId = @c ORDER BY Id</c>) reads its group
    /// in order rather than sorting it. They are kept apart from
    /// <see cref="For"/>'s, where an entry sharing the index's lead column
    /// would widen to the same columns and then list every seek of the index
    /// by them, where real's lists them by row address.
    /// </summary>
    public static HeapSeekCache ContinuationsFor(Heap heap) => continuations.GetValue(heap, static _ => new HeapSeekCache());

    private readonly Dictionary<int, CacheEntry> byLeadOrdinal = [];

    // Build / replay / read are serialized: the per-Heap cache is shared
    // across connections, so two readers can seek the same heap at once. What
    // a read hands back outlives the lock, so it is a copy, or a list or array
    // a write replaces rather than changes; a key's own addresses are changed
    // in place, so they are only ever copied out.
    private readonly Lock gate = new();

    /// <summary>Whether the calling thread is reading <paramref name="heap"/> under the lock of a cache of its (see <see cref="RaceSchedule"/>).</summary>
    internal static bool IsHeld(Heap heap) =>
        (caches.TryGetValue(heap, out var cache) && cache.gate.IsHeldByCurrentThread) || (continuations.TryGetValue(heap, out var continuation) && continuation.gate.IsHeldByCurrentThread);

    // Appends the rows whose key equals `probeKey` to `into`, in the order an
    // index seek reads them, and returns how many it appended. `widenTo` names
    // the full key of the index the seek reads, whose order the candidates
    // follow (see ResolveEntry).
    public int Seek(
        Heap heap,
        HeapColumn[] schema,
        Heap? lobStore,
        int[] ordinals,
        SqlType[] commons,
        SqlValueKey probeKey,
        List<(int Page, int Slot)> into,
        int[]? widenTo = null)
    {
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, lobStore, ordinals, commons, widenTo: widenTo);
            var before = into.Count;
            entry.AppendEqualityCandidates(probeKey, into);
            return into.Count - before;
        }
    }

    // Single-column range scan: resolves the [ordinal] entry (build / replay,
    // same as an equality seek on that one column), then unions the row
    // addresses whose key falls within the bounds. An absent lower/upper means
    // unbounded on that side. Returns a freshly-built list, so the caller can
    // enumerate it after the lock is released — or null once the in-range rid
    // count passes <paramref name="candidateCap"/>, which is the caller's
    // "this range is too wide to be worth seeking" signal and stops the walk
    // there rather than building a list it will throw away.
    public List<(int Page, int Slot)>? RangeScan(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int ordinal, SqlType common,
        bool hasLower, SqlValue lower, bool lowerInclusive, bool hasUpper, SqlValue upper, bool upperInclusive,
        int candidateCap, int[]? widenTo = null)
    {
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, lobStore, [ordinal], [common], widenTo: widenTo);
            return entry.RangeCandidates(hasLower, lower, lowerInclusive, hasUpper, upper, upperInclusive, candidateCap);
        }
    }

    // Below this many rids in the equality-prefix group, a range continuation
    // returns the whole group (the residual WHERE filters it) instead of
    // slicing the ordered view: enumerating a SortedSet view pays per-node
    // comparer calls, which for string keys costs about as much as the
    // residual's per-row filter — measured ~1.3× SLOWER than the plain group
    // seek on a 211-rid nvarchar group with a 144-key slice. The ordered slice
    // wins when the group dwarfs that per-key overhead (a 5 000-rid group with
    // a small date slice measured ~5.6× faster), so small groups skip it.
    private const int RangeSliceMinGroupRids = 256;

    // Equality-prefix + range-continuation seek: the group of rows matching
    // the (shorter-than-entry) prefixKey, narrowed to the composite ordered
    // slice between the bounds when the group is large enough for the slice
    // to pay (see RangeSliceMinGroupRids). Both shapes over-approximate the
    // true match set at worst (the caller's residual WHERE filters), so the
    // threshold is pure cost policy, never correctness.
    public List<(int Page, int Slot)> PrefixRangeSeek(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons,
        SqlValueKey prefixKey, SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int[]? widenTo = null)
    {
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, lobStore, ordinals, commons, widenTo: widenTo);
            if (entry.EqualityCount(prefixKey) <= RangeSliceMinGroupRids)
            {
                IndexSeekDiagnostics.Sink?.Add("PrefixRangeGroup");
                List<(int Page, int Slot)> group = [];
                entry.AppendEqualityCandidates(prefixKey, group);
                return group;
            }

            IndexSeekDiagnostics.Sink?.Add("PrefixRangeSlice");
            return entry.OrderedCandidates(lower, lowerInclusive, upper, upperInclusive);
        }
    }

    // Ordered scan for ORDER BY elimination over the composite prefix
    // <paramref name="ordinals"/>. The optional composite bound keys carve out
    // a contiguous slice of the ordered view: an equality-pinned prefix sets
    // lower == upper to the pinned tuple; a same-column range continues that
    // prefix with one more bounded component; a keyset cursor passes a
    // lexicographic lower (or, for a descending order, upper) tuple. Rows come
    // out in ascending key order, or — for an all-DESC order — reversed (the
    // descending caller passes its cursor as the upper bound, so reversing the
    // ascending in-range list yields the descending page). Reuses the same
    // ordered view the equality / range seeks build, inheriting the
    // incremental no-warm-up maintenance; within-key tie order is arbitrary
    // either way, matching ORDER BY's unspecified tie-break. The addresses
    // always come back ascending — a descending caller reads them from the
    // end — and an unbounded walk is the entry's memoized key order, shared
    // with every reader until the next write, so the caller must not change
    // it. A read that waits, and so has to follow the writes landing while it
    // runs, takes its rows from RowsPast instead.
    public ArraySegment<(int Page, int Slot)> OrderedSeek(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons,
        SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive)
    {
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, lobStore, ordinals, commons);
            return lower is null && upper is null
                ? entry.KeyOrder()
                : entry.OrderedSlice(lower, lowerInclusive, upper, upperInclusive);
        }
    }

    /// <summary>
    /// The rows an ordered scan pinned on a leading run of
    /// <paramref name="ordinals"/> and bounded nowhere else reads
    /// (<c>WHERE a = @x ORDER BY b</c> over <c>(a, b)</c>): the
    /// <paramref name="prefixKey"/> group of the entry, which lists its keys in
    /// key order and each key's addresses ascending — the sequence
    /// <see cref="OrderedSeek"/> walks between two bounds equal to the prefix,
    /// read from the group the equality seek memoizes rather than walked over
    /// the sorted keys on every probe, which is what a correlated
    /// <c>TOP (1) … ORDER BY</c> pays once per outer row.
    /// </summary>
    public ArraySegment<(int Page, int Slot)> OrderedGroup(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, SqlValueKey prefixKey)
    {
        lock (this.gate)
            return this.ResolveEntry(heap, schema, lobStore, ordinals, commons).EqualityCandidateArray(prefixKey);
    }

    /// <summary>
    /// The next rows of an ordered read of <paramref name="ordinals"/> between
    /// the bounds (<see cref="OrderedSeek"/>'s) that lie past
    /// <paramref name="after"/>, the row it passed last, null as it begins:
    /// <paramref name="limit"/> of them, or all that are left where the
    /// key order is at hand and costs nothing more.
    /// <paramref name="pinned"/> says the two bounds are one leading run of the
    /// key, <paramref name="from"/> is the run read before this one, and
    /// <paramref name="unique"/> that no two rows share a key, so that one
    /// carrying the passed row's is another that took it since, and stands
    /// where the read has been.
    /// </summary>
    public KeyRun RowsPast(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons,
        SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, bool pinned, bool descending,
        KeyPosition? after, bool unique, KeyRun? from, int limit)
    {
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, lobStore, ordinals, commons);
            if (from is not null && !from.Entry.Ordinals.AsSpan().SequenceEqual(entry.Ordinals))
                entry = BroughtUpToDate(from.Entry, heap, schema, lobStore, traced: false);
            var passed = after is { } position && unique && position.Key.ComponentCount > ordinals.Length
                ? new KeyPosition(position.Key.Prefix(ordinals.Length), position.Address)
                : after;
            return pinned
                ? entry.GroupRowsPast(lower!.Value, descending, passed, unique, limit)
                : entry.RowsPast(lower, lowerInclusive, upper, upperInclusive, descending, passed, unique, limit);
        }
    }

    /// <summary>
    /// The live row addresses in ascending key order for a scan that has to
    /// follow the key (see <c>ClusteredScan</c>), or <see langword="null"/>
    /// when ascending heap addresses already read the rows in that order — the
    /// common case, a key assigned in insertion order, where the caller's
    /// plain heap walk is the cheaper way to the same sequence. Declines too
    /// (null) when the entry serving the key has widened past it onto a
    /// nullable column, whose NULL-keyed rows no bucket holds.
    /// </summary>
    /// <remarks>
    /// <paramref name="keys"/> receives each address's key at the same index: a
    /// scan reaching an address deleted since the order was taken finds by it
    /// the row a reinsert of the key put elsewhere. With <paramref name="keyed"/>
    /// the order comes back even when the heap's own order is the key's, for a
    /// scan that needs those keys. Both lists are the entry's own, shared with
    /// every scan until the next write, so a caller copies what it changes.
    /// </remarks>
    public List<(int Page, int Slot)>? KeyOrderUnlessHeapOrdered(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, out List<SqlValueKey>? keys, bool keyed = false)
    {
        keys = null;
        lock (this.gate)
        {
            if (!keyed && !this.ResolvesWithoutRebuild(heap, ordinals, commons) && this.ReadsInKeyOrder(heap, schema, lobStore, ordinals, commons))
                return null;
            var entry = this.ResolveEntry(heap, schema, lobStore, ordinals, commons, traced: false);
            if (entry.HeapOrdered && !keyed)
                return null;
            foreach (var ordinal in entry.Ordinals)
            {
                if (schema[ordinal].Nullable)
                    return null;
            }
            var (order, orderKeys) = entry.KeyedOrder();
            if (entry.NoteKeyOrderWalk(CollectionsMarshal.AsSpan(order)) && !keyed)
                return null;
            keys = orderKeys;
            return order;
        }
    }

    /// <summary>
    /// Whether ascending heap addresses read the rows in ascending order of the
    /// key <paramref name="ordinals"/>, erring toward false as the entry's
    /// tracking does (a restored or reused address clears it until an ordered
    /// walk finds the heap in order again). Without <paramref name="build"/>,
    /// false where answering would build or rebuild the key's entry, until the
    /// <paramref name="candidates"/> callers sort on that answer come to the
    /// heap's row count.
    /// </summary>
    public bool HeapInKeyOrder(Heap heap, HeapColumn[] schema, int[] ordinals, SqlType[] commons, int candidates, bool build)
    {
        lock (this.gate)
        {
            if (!build && !this.ResolvesWithoutRebuild(heap, ordinals, commons))
            {
                this.sortedForWantOfEntry += candidates;
                if (this.sortedForWantOfEntry < heap.RowCount)
                    return false;
            }
            this.sortedForWantOfEntry = 0;
            return this.ResolveEntry(heap, schema, heap, ordinals, commons, traced: false).HeapOrdered;
        }
    }

    // The candidates HeapInKeyOrder has left its callers to sort since it last
    // read the key's entry. Sorting a row costs about what building the entry
    // costs per row, so once these come to the heap's rows the seeks have paid
    // for the build, and every sort past it would be the dearer choice.
    private long sortedForWantOfEntry;

    /// <summary>
    /// The keys a SERIALIZABLE read of the interval between the (possibly
    /// shorter-than-the-key) bounds locks, in ascending order with each key's
    /// row addresses: every key inside it, then the first key past its upper
    /// bound — real's next-key lock — with a null key standing for the
    /// infinity position when no key follows. Returns null once more than
    /// <paramref name="cap"/> keys are in hand, the caller's signal that the
    /// read would escalate. A null bound leaves that side open.
    /// </summary>
    public List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)>? KeyLockAnchors(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons,
        SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int cap)
    {
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, lobStore, ordinals, commons, traced: false);
            return entry.Anchors(ordinals.Length, lower, lowerInclusive, upper, upperInclusive, cap);
        }
    }

    /// <summary>
    /// The first key strictly above <paramref name="probe"/>, or null when none
    /// is — the anchor whose range an insert of <paramref name="probe"/> lands
    /// in, real's next-key test.
    /// </summary>
    public SqlValueKey? NextKeyAbove(Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, SqlValueKey probe)
    {
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, lobStore, ordinals, commons, traced: false);
            return entry.NextAbove(ordinals.Length, probe, inclusive: true);
        }
    }

    /// <summary>
    /// The last key below <paramref name="bound"/> — below every key sharing
    /// its components when <paramref name="inclusive"/> says the bound itself
    /// was inside the read, at or below it otherwise — or null when none is:
    /// where a descending read of an interval stops.
    /// </summary>
    public SqlValueKey? PreviousKeyBelow(Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, SqlValueKey bound, bool inclusive)
    {
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, lobStore, ordinals, commons, traced: false);
            return entry.PreviousBelow(ordinals.Length, bound, inclusive);
        }
    }

    /// <summary>
    /// True when some live row's <paramref name="ordinals"/> tuple equals
    /// <paramref name="probeKey"/>. The foreign-key parent-existence check: seek
    /// narrows the candidates, then each is verified against its live bytes so a
    /// stale bucket entry can't produce a phantom match.
    /// </summary>
    public bool AnyRowMatches(Heap heap, HeapColumn[] schema, int[] ordinals, SqlType[] commons, SqlValueKey probeKey)
    {
        foreach (var (_, _, _) in this.MatchingRows(heap, schema, ordinals, commons, probeKey))
            return true;
        return false;
    }

    /// <summary>
    /// The live rows whose <paramref name="ordinals"/> tuple equals
    /// <paramref name="probeKey"/>, each verified against its live bytes
    /// (tombstoned slots skipped, addresses de-duplicated). The seek narrows the
    /// candidate set; the verify makes it exact — the foreign-key child-lookup /
    /// cascade path, which has no residual WHERE to discard stale candidates.
    /// </summary>
    public IEnumerable<(int Page, int Slot, byte[] Bytes)> MatchingRows(
        Heap heap, HeapColumn[] schema, int[] ordinals, SqlType[] commons, SqlValueKey probeKey)
    {
        (int Page, int Slot)[] candidates;
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, heap, ordinals, commons);
            candidates = entry.EqualityCandidateArray(probeKey);
        }

        // A uniqueness probe of a fresh key — every row an insert checks —
        // finds no candidate, and a unique key one: only two can repeat.
        var seen = candidates.Length > 1 ? new HashSet<(int, int)>() : null;
        foreach (var (page, slot) in candidates)
        {
            if (seen is not null && !seen.Add((page, slot)))
                continue;
            if (heap.ReadLiveRow(page, slot) is { } bytes
                && TryComputeKey(bytes, ordinals, commons, schema, heap, out var liveKey)
                && liveKey.Equals(probeKey))
            {
                yield return (page, slot, bytes);
            }
        }
    }

    // Resolves the cache entry for a prefix: reuses it when its prefix covers the
    // request (replaying the journal delta when the heap moved on), or rebuilds
    // from a scan when the request isn't covered or the delta can't be replayed.
    // A journal-fail rebuild keeps the entry's own (possibly wider) prefix, so a
    // widened entry never narrows back and starts thrashing. Caller holds the gate.
    // `traced` is false for the clustered-scan order check, which reads the
    // cache without being a seek, so the seek diagnostics stay the seeks'.
    //
    // `widenTo`, a key the requested ordinals lead, asks for an entry that wide:
    // its buckets then list a shorter probe's rows by the rest of that key, the
    // order the index it names reads them in, where a narrower entry lists them
    // by address. An entry already reaching past the request along some other
    // key is left as it is, so two indexes sharing a leading column never take
    // turns rebuilding it; widening along the key's own path only grows it, so
    // whatever the narrower entry served the wider one serves too.
    [MethodImpl(Tiering.OptimizeFirstCall)]
    private CacheEntry ResolveEntry(Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, bool traced = true, int[]? widenTo = null)
    {
        var lead = ordinals[0];
        if (widenTo is not null && widenTo.Length > ordinals.Length && LeadsKey(ordinals, widenTo))
        {
            var existing = this.byLeadOrdinal.TryGetValue(lead, out var current) && current.Covers(ordinals, commons) ? current : null;
            if (existing is null || (existing.Ordinals.Length < widenTo.Length && LeadsKey(existing.Ordinals, widenTo)))
            {
                var basis = existing?.Commons ?? commons;
                var widened = new SqlType[widenTo.Length];
                basis.CopyTo(widened, 0);
                for (var i = basis.Length; i < widened.Length; i++)
                    widened[i] = schema[widenTo[i]].Type;
                (ordinals, commons) = (widenTo, widened);
            }
        }

        if (this.byLeadOrdinal.TryGetValue(lead, out var entry) && entry.Covers(ordinals, commons))
        {
            var current = BroughtUpToDate(entry, heap, schema, lobStore, traced);
            if (!ReferenceEquals(current, entry))
                this.byLeadOrdinal[lead] = current;
            return current;
        }

        return this.byLeadOrdinal[lead] = RebuildAsOfNow(heap, schema, lobStore, ordinals, commons, traced);
    }

    // The entry with the writes since its Generation replayed, or one rebuilt
    // over its own ordinals when the journal no longer has them all. Caller
    // holds the gate.
    private static CacheEntry BroughtUpToDate(CacheEntry entry, Heap heap, HeapColumn[] schema, Heap? lobStore, bool traced)
    {
        if (entry.Generation == heap.MutationGeneration)
            return entry;
        if (heap.SnapshotSeekJournalSince(entry.Generation, out var currentGen) is not { } events)
            return RebuildAsOfNow(heap, schema, lobStore, entry.Ordinals, entry.Commons, traced);
        if (traced)
            IndexSeekDiagnostics.Sink?.Add("CacheReplay");
        entry.Apply(events, schema, lobStore, currentGen);
        return entry;
    }

    // A rebuilt entry brought up to the writes that landed during its scan,
    // some of which the scan saw and some not: replaying one the scan did see
    // leaves the row where the last of them put it. Writers that outran the
    // journal meanwhile are held off for a second scan, or a read rebuilding
    // for each row it reads would never end beside them.
    private static CacheEntry RebuildAsOfNow(Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, bool traced)
    {
        var entry = Rebuild(heap, schema, lobStore, ordinals, commons, traced);
        if (entry.Generation == Volatile.Read(ref heap.MutationGeneration))
            return entry;
        if (heap.SnapshotSeekJournalSince(entry.Generation, out var currentGen) is { } events)
        {
            entry.Apply(events, schema, lobStore, currentGen);
            return entry;
        }
        using var held = heap.HoldWriters();
        return Rebuild(heap, schema, lobStore, ordinals, commons, traced);
    }

    // Whether ResolveEntry finds an entry for the request it can bring up to
    // date without a scan: one covering it, current or replayable from the
    // journal. Caller holds the gate.
    private bool ResolvesWithoutRebuild(Heap heap, int[] ordinals, SqlType[] commons) =>
        this.byLeadOrdinal.TryGetValue(ordinals[0], out var entry) && entry.Covers(ordinals, commons)
        && (entry.Generation == Volatile.Read(ref heap.MutationGeneration) || heap.CanReplaySeekJournalSince(entry.Generation));

    // The heap's verdict from ReadsInKeyOrder and the generation and key it
    // was read at.
    private (long Generation, int[] Ordinals, bool InOrder)? keyOrderVerdict;

    // Whether ascending addresses read the heap's live rows in ascending order
    // of the key, from one pass over the keys, kept until the next write. A
    // scan following a clustered key asks only this of the entry, so where the
    // entry would have to be rebuilt — after a write the journal couldn't
    // keep, a bulk DELETE or a rollback of one — the pass answers it without
    // the buckets a rebuild lists every key into, which a statement deleting
    // a table's rows and rolling back paid every time. A key out of order
    // ends the pass, and the caller builds the entry for the order it needs.
    // Caller holds the gate.
    private bool ReadsInKeyOrder(Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons)
    {
        // Read ahead of the pass, so a write landing during it leaves the
        // verdict a generation behind and the next scan reads again.
        var generation = Volatile.Read(ref heap.MutationGeneration);
        if (this.keyOrderVerdict is var (read, readOrdinals, inOrder) && read == generation && readOrdinals.AsSpan().SequenceEqual(ordinals))
            return inOrder;
        var ordered = true;
        SqlValueKey? previous = null;
        foreach (var (_, _, bytes) in heap.EnumerateRowsWithAddress())
        {
            if (!TryComputeEntryKey(bytes, ordinals, commons, schema, lobStore, out var key)
                || (previous is { } last && KeyTupleComparer.Instance.Compare(key, last) < 0))
            {
                ordered = false;
                break;
            }
            previous = key;
        }
        this.keyOrderVerdict = (generation, ordinals, ordered);
        return ordered;
    }

    private static bool LeadsKey(int[] ordinals, int[] key) =>
        ordinals.Length <= key.Length && key.AsSpan(0, ordinals.Length).SequenceEqual(ordinals);

    [MethodImpl(Tiering.OptimizeFirstCall)]
    private static CacheEntry Rebuild(Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, bool traced)
    {
        // Activate journaling and capture the build generation BEFORE scanning,
        // so any mutation that lands during the scan is journaled at a later
        // generation and replayed on the next seek — never silently missed.
        // (A write the scan happened to also see just replays as a harmless
        // re-add; the residual WHERE and the materializer's dedup absorb it.)
        if (traced)
            IndexSeekDiagnostics.Sink?.Add("CacheBuild");
        var buildGen = heap.ActivateSeekJournal();
        var buckets = new Dictionary<SqlValueKey, RidBucket>();
        var heapOrdered = true;
        SqlValueKey? maxKey = null;
        (int Page, int Slot) lastRid = (-1, -1);
        foreach (var (page, slot, bytes) in heap.EnumerateRowsWithAddress())
        {
            if (TryComputeEntryKey(bytes, ordinals, commons, schema, lobStore, out var key))
            {
                AddRid(buckets, key, (page, slot));
                if (maxKey is { } max && KeyTupleComparer.Instance.Compare(key, max) < 0)
                    heapOrdered = false;
                else
                    maxKey = key;
            }
            else
            {
                heapOrdered = false;
            }
            lastRid = (page, slot);
        }

        var entry = new CacheEntry(buildGen, (int[])ordinals.Clone(), (SqlType[])commons.Clone(), buckets);
        entry.StartHeapOrder(heapOrdered, lastRid, maxKey);
        return entry;
    }

    // Decodes a key tuple from a row image, coercing each component to the
    // entry's promoted type. Returns false when any component is NULL — a NULL
    // key can never equal a (non-NULL by construction) probe.
    internal static bool TryComputeKey(
        ReadOnlySpan<byte> image, int[] ordinals, SqlType[] commons, HeapColumn[] schema, Heap? lobStore, out SqlValueKey key) =>
        TryComputeKey(image, ordinals, commons, schema, lobStore, nullAfterLead: false, out key);

    // The key a row files under in an entry's buckets: NULL only in the lead
    // column keeps it out. A later NULL component still files the row, since a
    // shorter probe — `WHERE r = 1` against an entry widened to (r, d) by a
    // uniqueness check — matches on the prefix alone and must reach the rows
    // whose d is NULL; a full-arity probe never contains NULL, so such a key
    // never equals one.
    internal static bool TryComputeEntryKey(
        ReadOnlySpan<byte> image, int[] ordinals, SqlType[] commons, HeapColumn[] schema, Heap? lobStore, out SqlValueKey key) =>
        TryComputeKey(image, ordinals, commons, schema, lobStore, nullAfterLead: true, out key);

    // The key tuple of a row image whatever is NULL in it, in the order an
    // index holds it.
    internal static SqlValueKey ComputeKey(ReadOnlySpan<byte> image, int[] ordinals, SqlType[] commons, HeapColumn[] schema, Heap? lobStore)
    {
        var components = new SqlValue[ordinals.Length];
        for (var i = 0; i < ordinals.Length; i++)
        {
            var value = RowDecoder.DecodeColumn(schema, image, ordinals[i], lobStore);
            components[i] = value.IsNull ? SqlValue.Null(commons[i]) : value.CoerceTo(commons[i]);
        }
        return new SqlValueKey(components);
    }

    private static bool TryComputeKey(
        ReadOnlySpan<byte> image, int[] ordinals, SqlType[] commons, HeapColumn[] schema, Heap? lobStore, bool nullAfterLead, out SqlValueKey key)
    {
        var components = new SqlValue[ordinals.Length];
        for (var i = 0; i < ordinals.Length; i++)
        {
            var value = RowDecoder.DecodeColumn(schema, image, ordinals[i], lobStore);
            if (value.IsNull)
            {
                if (i == 0 || !nullAfterLead)
                {
                    key = default;
                    return false;
                }

                components[i] = SqlValue.Null(commons[i]);
                continue;
            }

            components[i] = value.CoerceTo(commons[i]);
        }

        key = new SqlValueKey(components);
        return true;
    }

    [MethodImpl(Tiering.OptimizeFirstCall)]
    private static void AddRid(Dictionary<SqlValueKey, RidBucket> buckets, SqlValueKey key, (int Page, int Slot) rid)
    {
        ref var bucket = ref CollectionsMarshal.GetValueRefOrAddDefault(buckets, key, out var exists);
        if (exists)
            _ = bucket.Add(rid);
        else
            bucket = new(rid);
    }

    // One key's row addresses, ascending and never empty: the address itself
    // while the key has one, as every key of a unique index does, and a list
    // once it has more, since a list of its own cost such a key 88 bytes
    // beyond the address. It lives in its dictionary's entry, which a write
    // changes in place, so a reader copies the addresses out under the gate.
    internal struct RidBucket((int Page, int Slot) only)
    {
        private (int Page, int Slot) single = only;

        // Two addresses or more when set, single unused then.
        private List<(int Page, int Slot)>? many;

        public readonly int Count => this.many?.Count ?? 1;

        public readonly void CopyTo(List<(int Page, int Slot)> destination)
        {
            if (this.many is { } list)
                destination.AddRange(list);
            else
                destination.Add(this.single);
        }

        public readonly (int Page, int Slot)[] ToArray() => this.many is { } list ? [.. list] : [this.single];

        // Appends up to `limit` of the addresses past `after`, all being so
        // without one, ascending or `descending`; whether that is all of them.
        public readonly bool CopyPast((int Page, int Slot)? after, bool descending, int limit, List<(int Page, int Slot)> destination)
        {
            if (this.many is not { } list)
            {
                if (after is not { } passed || (descending ? this.single.CompareTo(passed) < 0 : this.single.CompareTo(passed) > 0))
                    destination.Add(this.single);
                return true;
            }

            var at = after is { } from ? list.BinarySearch(from) : descending ? ~list.Count : ~0;
            if (descending)
            {
                var end = at < 0 ? ~at : at;
                for (var i = end - 1; i >= Math.Max(0, end - limit); i--)
                    destination.Add(list[i]);
                return end <= limit;
            }
            var start = at < 0 ? ~at : at + 1;
            var taken = Math.Min(limit, list.Count - start);
            destination.AddRange(CollectionsMarshal.AsSpan(list).Slice(start, taken));
            return start + taken == list.Count;
        }

        // Puts `rid` in its place, or returns false when it is already listed.
        public bool Add((int Page, int Slot) rid)
        {
            if (this.many is not { } list)
            {
                var compared = this.single.CompareTo(rid);
                if (compared == 0)
                    return false;
                this.many = compared < 0 ? [this.single, rid] : [rid, this.single];
                return true;
            }

            if (list[^1].CompareTo(rid) < 0)
            {
                list.Add(rid);
                return true;
            }
            var at = list.BinarySearch(rid);
            if (at >= 0)
                return false;
            list.Insert(~at, rid);
            return true;
        }

        // Takes `rid` out when listed, returning whether that leaves no address.
        public bool Remove((int Page, int Slot) rid)
        {
            if (this.many is not { } list)
                return this.single == rid;
            var at = list.BinarySearch(rid);
            if (at >= 0)
                list.RemoveAt(at);
            if (list.Count == 1)
                (this.single, this.many) = (list[0], null);
            return false;
        }
    }

    // Orders key tuples component-by-component, comparing only as far as the
    // shorter of the two (so a shorter prefix-probe key sorts equal to every
    // full key sharing that prefix — the basis of the equality-prefix ordered
    // seek's GetViewBetween(prefix, prefix)). Within one entry every key has
    // the same arity and every component is coerced to the entry's promoted
    // type, so over the set's own elements this is a total order — exactly
    // what SortedSet needs; the ragged-arity case only ever arises for the
    // synthetic bound keys passed to GetViewBetween, never set members.
    /// <summary>Orders two key tuples as the ordered view orders them.</summary>
    internal static int CompareKeys(SqlValueKey x, SqlValueKey y) => KeyTupleComparer.Instance.Compare(x, y);

    private sealed class KeyTupleComparer : IComparer<SqlValueKey>
    {
        public static readonly KeyTupleComparer Instance = new();

        public int Compare(SqlValueKey x, SqlValueKey y)
        {
            var n = Math.Min(x.ComponentCount, y.ComponentCount);
            for (var i = 0; i < n; i++)
            {
                // A NULL component sorts first, as an index orders it; a key
                // in an entry never leads with one (see TryComputeEntryKey).
                var a = x.ComponentAt(i);
                var b = y.ComponentAt(i);
                if (a.IsNull || b.IsNull)
                {
                    if (a.IsNull != b.IsNull)
                        return a.IsNull ? -1 : 1;
                    continue;
                }
                var c = a.CompareTo(b);
                if (c != 0)
                    return c;
            }

            return 0;
        }
    }

    internal sealed class CacheEntry(
        long generation, int[] ordinals, SqlType[] commons, Dictionary<SqlValueKey, RidBucket> buckets)
    {
        public long Generation = generation;
        public readonly Dictionary<SqlValueKey, RidBucket> Buckets = buckets;
        public readonly int[] Ordinals = ordinals;
        public readonly SqlType[] Commons = commons;

        // Ordered view of the bucket keys, built lazily on the first range scan
        // and then maintained in lockstep with Buckets (a key joins / leaves it
        // exactly when its bucket appears / empties). Null until a range scan
        // needs it, so equality-only workloads never pay for it.
        private SortedSet<SqlValueKey>? sortedKeys;

        // Every address in ascending key order, as the unbounded ordered walk
        // lists them, kept until a write changes a bucket (AddRid / RemoveRid
        // drop it) — save a removal of its first or last address, which only
        // narrows the run between keyOrderStart and keyOrderEnd, so a loop
        // taking a table's first row and deleting it reads one row per step
        // rather than walking every key to build the list again. A paged
        // ordered read — the same ORDER BY over an unchanged table, page after
        // page — likewise indexes straight to its OFFSET.
        private (int Page, int Slot)[]? keyOrder;
        private int keyOrderStart, keyOrderEnd;

        public ArraySegment<(int Page, int Slot)> KeyOrder()
        {
            if (this.keyOrder is null)
            {
                IndexSeekDiagnostics.Sink?.Add("KeyOrderBuild");
                this.keyOrder = [.. this.OrderedCandidates(null, false, null, false)];
                (this.keyOrderStart, this.keyOrderEnd) = (0, this.keyOrder.Length);
            }
            return new(this.keyOrder, this.keyOrderStart, this.keyOrderEnd - this.keyOrderStart);
        }

        // The keyed order's addresses as an array, which a slice of it reads.
        private (int Page, int Slot)[]? keyedAddresses;

        // The unbounded ordered walk again with each address's key at the same
        // index, which a scan following the clustered key reads: building it
        // walks the ordered view and every bucket, which over a table written
        // out of key order is most of a small query, so every scan until the
        // next write shares one walk (AddRid / RemoveRid drop it).
        private (List<(int Page, int Slot)> Order, List<SqlValueKey> Keys)? keyedOrder;

        // The keys the bounded walks of CappedCandidates visited since the last
        // write. Once they add up to the entry's own key count they have cost
        // what the keyed order costs to build, so the next bounded walk builds
        // it, and every one after it until a write slices it by binary search
        // instead: a walk compares and hashes each key it passes under the
        // cache's gate, which a read-mostly table's repeated range reads — a
        // LIKE prefix under an ORDER BY — held across every session seeking it.
        private int walkedKeys;

        public (List<(int Page, int Slot)> Order, List<SqlValueKey> Keys) KeyedOrder()
        {
            if (this.keyedOrder is not { } built)
            {
                List<SqlValueKey> keys = [];
                this.keyedOrder = built = (this.CappedCandidates(null, false, null, false, int.MaxValue, keys)!, keys);
            }
            return built;
        }

        // Hash views for shorter-arity equality probes against this (widened)
        // entry, keyed by probe arity, each mapping a leading-prefix key to the
        // full keys under it. Built lazily on the first probe of an arity and
        // then maintained in lockstep with Buckets by AddRid / RemoveRid.
        // Restores the O(1) hash hit a narrow probe had before the entry
        // widened (walking the ordered view instead measured ~2× on a 500-row
        // group lookup). Null until a narrow probe occurs, so exact-arity
        // workloads never pay for it.
        private Dictionary<int, Dictionary<SqlValueKey, NarrowGroup>>? narrowViews;

        // One leading prefix's share of a widened entry: its full keys in
        // ascending order, and their addresses in the order an index seek on
        // the prefix reads them — by the rest of the key, then by address as
        // each bucket lists them. The address list is a cache, dropped by a
        // write that lands anywhere but its end and rebuilt by the next probe,
        // so a reader still holding the old list keeps an intact one.
        private sealed class NarrowGroup
        {
            public readonly List<SqlValueKey> Keys = [];
            public List<(int Page, int Slot)>? Rids;
        }

        // Reuse is sound when the cached prefix COVERS the request: the request's
        // column sequence and promoted types are a leading prefix of the entry's.
        // A shorter-arity probe is then served from the ordered view (every key
        // sharing the probe's leading components sorts equal to it under the
        // ragged-arity comparer), so an entry widened by an equality+range or
        // multi-column seek keeps serving the narrower seeks that built it —
        // alternating `a = @x` / `a = @x AND b > @y` shapes reuse one entry
        // instead of rebuilding per query.
        public bool Covers(int[] requestedOrdinals, SqlType[] requestedCommons)
        {
            if (this.Ordinals.Length < requestedOrdinals.Length)
                return false;
            for (var i = 0; i < requestedOrdinals.Length; i++)
            {
                if (this.Ordinals[i] != requestedOrdinals[i] || !ReferenceEquals(this.Commons[i], requestedCommons[i]))
                    return false;
            }

            return true;
        }

        // Equality candidates for a probe of this entry's full arity (one hash
        // bucket) or a shorter leading prefix (one group of the lazily-built
        // narrow view for that arity) — both O(1) per probe. Either comes back
        // in the order an index seek reads equal keys, by row locator, which
        // is address order here (a bucket keeps its addresses ascending).
        public void AppendEqualityCandidates(SqlValueKey probeKey, List<(int Page, int Slot)> into)
        {
            if (probeKey.ComponentCount == this.Ordinals.Length)
            {
                if (this.Buckets.TryGetValue(probeKey, out var bucket))
                    bucket.CopyTo(into);
            }
            else if (this.EnsureNarrowView(probeKey.ComponentCount).TryGetValue(probeKey, out var group))
            {
                into.AddRange(this.GroupRids(group));
            }
        }

        // The candidates above in an array of their own.
        public (int Page, int Slot)[] EqualityCandidateArray(SqlValueKey probeKey)
        {
            if (probeKey.ComponentCount == this.Ordinals.Length)
                return this.Buckets.TryGetValue(probeKey, out var bucket) ? bucket.ToArray() : [];
            return this.EnsureNarrowView(probeKey.ComponentCount).TryGetValue(probeKey, out var group)
                ? [.. this.GroupRids(group)]
                : [];
        }

        // How many candidates the above would give.
        public int EqualityCount(SqlValueKey probeKey)
        {
            if (probeKey.ComponentCount == this.Ordinals.Length)
                return this.Buckets.TryGetValue(probeKey, out var bucket) ? bucket.Count : 0;
            return this.EnsureNarrowView(probeKey.ComponentCount).TryGetValue(probeKey, out var group)
                ? this.GroupRids(group).Count
                : 0;
        }

        private Dictionary<SqlValueKey, NarrowGroup> EnsureNarrowView(int arity)
        {
            this.narrowViews ??= [];
            if (!this.narrowViews.TryGetValue(arity, out var view))
            {
                this.narrowViews[arity] = view = [];
                foreach (var (key, _) in this.Buckets)
                {
                    var prefix = key.Prefix(arity);
                    if (!view.TryGetValue(prefix, out var group))
                        view[prefix] = group = new();
                    group.Keys.Add(key);
                }
                foreach (var (_, group) in view)
                {
                    if (group.Keys.Count > 1)
                        group.Keys.Sort(KeyTupleComparer.Instance);
                }
            }

            return view;
        }

        private List<(int Page, int Slot)> GroupRids(NarrowGroup group)
        {
            if (group.Rids is { } rids)
                return rids;
            rids = [];
            foreach (var key in group.Keys)
            {
                if (this.Buckets.TryGetValue(key, out var bucket))
                    bucket.CopyTo(rids);
            }
            return group.Rids = rids;
        }

        // Applies the journal delta to this entry's buckets. Insert adds the
        // new key's address; Delete removes the old key's; Update does both.
        // A key recomputed from a superseded (Delete / Update-old) image whose
        // off-row chain was already reclaimed may be wrong, which can only
        // leave a stale address in a bucket — a false-positive the residual
        // WHERE and the materializer's tombstone-skip discard. The add side
        // (Insert / Update-new) decodes a live image, so it never goes wrong.
        public void Apply(Heap.SeekJournalEvent[] events, HeapColumn[] schema, Heap? lobStore, long currentGen)
        {
            foreach (var e in events)
            {
                switch (e.Kind)
                {
                    case Heap.SeekJournalKind.Insert:
                        if (TryComputeEntryKey(e.NewImage, this.Ordinals, this.Commons, schema, lobStore, out var insertKey))
                        {
                            this.AddRid(insertKey, (e.Page, e.Slot));
                            this.NoteInsert(insertKey, (e.Page, e.Slot));
                        }
                        else
                        {
                            this.HeapOrdered = false;
                        }
                        break;
                    case Heap.SeekJournalKind.Delete:
                        if (TryComputeEntryKey(e.OldImage, this.Ordinals, this.Commons, schema, lobStore, out var deleteKey))
                            this.RemoveRid(deleteKey, (e.Page, e.Slot));
                        break;
                    case Heap.SeekJournalKind.Update:
                        var hadOldKey = TryComputeEntryKey(e.OldImage, this.Ordinals, this.Commons, schema, lobStore, out var oldKey);
                        var hasNewKey = TryComputeEntryKey(e.NewImage, this.Ordinals, this.Commons, schema, lobStore, out var newKey);
                        // A row keeps its address across an UPDATE, so one
                        // leaving the key alone leaves the entry as it was —
                        // its key order included, which a loop updating each
                        // row it reads by that order would otherwise rebuild
                        // at every step — and only a changed key can put the
                        // heap out of order.
                        if (hadOldKey && hasNewKey && KeyTupleComparer.Instance.Compare(oldKey, newKey) == 0)
                            break;
                        if (hadOldKey)
                            this.RemoveRid(oldKey, (e.Page, e.Slot));
                        if (hasNewKey)
                            this.AddRid(newKey, (e.Page, e.Slot));
                        this.HeapOrdered = false;
                        break;
                }
            }

            this.Generation = currentGen;
        }

        // Whether ascending heap addresses read this entry's rows in ascending
        // key order (ties aside), with the last live address and the highest
        // key it has seen — the two bounds a new row has to clear to keep it
        // so. A delete leaves both where they were, which can only make a
        // later insert look out of order when it isn't: the flag errs toward
        // false, costing the scan its fast path but never its order.
        // NoteKeyOrderWalk restores it once an ordered walk finds the heap in
        // order again.
        public bool HeapOrdered;
        private (int Page, int Slot) lastRid;
        private SqlValueKey? maxKey;

        public void StartHeapOrder(bool heapOrdered, (int Page, int Slot) lastRid, SqlValueKey? maxKey)
        {
            this.HeapOrdered = heapOrdered;
            this.lastRid = lastRid;
            this.maxKey = maxKey;
        }

        private void NoteInsert(SqlValueKey key, (int Page, int Slot) rid)
        {
            if (!this.HeapOrdered)
                return;
            if (rid.CompareTo(this.lastRid) <= 0 || (this.maxKey is { } max && KeyTupleComparer.Instance.Compare(key, max) < 0))
            {
                this.HeapOrdered = false;
                return;
            }
            this.lastRid = rid;
            this.maxKey = key;
        }

        // Called with a full ascending-key walk: when its addresses ascend too,
        // the heap is back in key order and the flag comes back on.
        public bool NoteKeyOrderWalk(ReadOnlySpan<(int Page, int Slot)> ordered)
        {
            for (var i = 1; i < ordered.Length; i++)
            {
                if (ordered[i].CompareTo(ordered[i - 1]) <= 0)
                    return false;
            }
            this.StartHeapOrder(true, ordered.Length > 0 ? ordered[^1] : (-1, -1), this.sortedKeys is { Count: > 0 } sorted ? sorted.Max : null);
            return true;
        }

        // Instance add that keeps the lazily-built sorted and narrow views in
        // sync — a key joins sortedKeys exactly when its bucket is first created.
        // A bucket keeps its addresses ascending, the row-locator order an index
        // reads equal keys in (probed 2026-10-10 against SQL Server 2025): an
        // address below the bucket's last — a rolled-back delete's row back at
        // its address, a row an UPDATE moves to this key — goes in at its
        // place rather than at the end. An address already listed (a write the
        // building scan saw, replayed) is left alone.
        private void AddRid(SqlValueKey key, (int Page, int Slot) rid)
        {
            this.keyOrder = null;
            this.keyedOrder = null;
            this.keyedAddresses = null;
            this.walkedKeys = 0;
            ref var bucket = ref CollectionsMarshal.GetValueRefOrAddDefault(this.Buckets, key, out var exists);
            var added = !exists;
            if (added)
            {
                bucket = new(rid);
                _ = this.sortedKeys?.Add(key);
            }
            else if (!bucket.Add(rid))
            {
                return;
            }

            if (this.narrowViews is not { } views)
                return;
            foreach (var (arity, view) in views)
            {
                var prefix = key.Prefix(arity);
                if (!view.TryGetValue(prefix, out var group))
                    view[prefix] = group = new();
                var last = group.Keys.Count == 0 || KeyTupleComparer.Instance.Compare(group.Keys[^1], key) <= 0;
                if (added)
                {
                    if (last)
                        group.Keys.Add(key);
                    else
                        group.Keys.Insert(~group.Keys.BinarySearch(key, KeyTupleComparer.Instance), key);
                }
                // The group's addresses stay in order on an append to its last
                // key, or of a new last key; anything else rebuilds them on the
                // next probe.
                if (group.Rids is { } rids && (!last || (!added && rids.Count != 0 && rids[^1].CompareTo(rid) > 0)))
                    group.Rids = null;
                else
                    group.Rids?.Add(rid);
            }
        }

        private void RemoveRid(SqlValueKey key, (int Page, int Slot) rid)
        {
            var order = this.keyOrder;
            if (order is not null && this.keyOrderEnd > this.keyOrderStart && order[this.keyOrderStart] == rid)
                this.keyOrderStart++;
            else if (order is not null && this.keyOrderEnd > this.keyOrderStart && order[this.keyOrderEnd - 1] == rid)
                this.keyOrderEnd--;
            else
                this.keyOrder = null;
            this.keyedOrder = null;
            this.keyedAddresses = null;
            this.walkedKeys = 0;
            ref var bucket = ref CollectionsMarshal.GetValueRefOrNullRef(this.Buckets, key);
            if (Unsafe.IsNullRef(ref bucket))
                return;
            var emptied = bucket.Remove(rid);
            if (emptied)
            {
                _ = this.Buckets.Remove(key);
                _ = this.sortedKeys?.Remove(key);
            }

            if (this.narrowViews is not { } views)
                return;
            foreach (var (arity, view) in views)
            {
                var prefix = key.Prefix(arity);
                if (!view.TryGetValue(prefix, out var group))
                    continue;
                if (emptied)
                {
                    var keyAt = group.Keys.BinarySearch(key, KeyTupleComparer.Instance);
                    if (keyAt >= 0)
                        group.Keys.RemoveAt(keyAt);
                    if (group.Keys.Count == 0)
                    {
                        _ = view.Remove(prefix);
                        continue;
                    }
                }
                if (group.Rids is { } rids && rids.IndexOf(rid) is >= 0 and var listedAt)
                    group.Rids = Without(rids, listedAt);
            }
        }

        // `list` less its element at `at`: the same list when that is its last
        // element, which removes without shifting anything, else a copy.
        private static List<(int Page, int Slot)> Without(List<(int Page, int Slot)> list, int at)
        {
            if (at == list.Count - 1)
            {
                list.RemoveAt(at);
                return list;
            }
            var listed = CollectionsMarshal.AsSpan(list);
            var kept = new List<(int Page, int Slot)>(list.Count - 1);
            kept.AddRange(listed[..at]);
            kept.AddRange(listed[(at + 1)..]);
            return kept;
        }

        private SortedSet<SqlValueKey> EnsureSorted()
        {
            if (this.sortedKeys is null)
            {
                this.sortedKeys = new SortedSet<SqlValueKey>(KeyTupleComparer.Instance);
                foreach (var key in this.Buckets.Keys)
                    _ = this.sortedKeys.Add(key);
            }

            return this.sortedKeys;
        }

        // See HeapSeekCache.KeyLockAnchors. An entry widened past the requested
        // arity holds longer tuples; each is cut back to the anchor's width,
        // and the ascending walk puts the pieces of one anchor side by side, so
        // they merge as they come.
        public List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)>? Anchors(
            int arity, SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int cap)
        {
            var sorted = this.EnsureSorted();
            var result = new List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)>();
            if (sorted.Count != 0)
            {
                var lowerKey = lower ?? sorted.Min;
                var upperKey = upper ?? sorted.Max;
                if (KeyTupleComparer.Instance.Compare(lowerKey, upperKey) <= 0)
                {
                    SqlValueKey? pending = null;
                    List<(int Page, int Slot)> pendingRids = [];
                    foreach (var key in sorted.GetViewBetween(lowerKey, upperKey))
                    {
                        if (lower is { } lk && !lowerInclusive && KeyTupleComparer.Instance.Compare(key, lk) == 0)
                            continue;
                        if (upper is { } uk && !upperInclusive && KeyTupleComparer.Instance.Compare(key, uk) == 0)
                            continue;
                        var anchor = key.ComponentCount > arity ? key.Prefix(arity) : key;
                        if (pending is not { } open || !open.Equals(anchor))
                        {
                            if (pending is { } done)
                                result.Add((done, [.. pendingRids]));
                            if (result.Count >= cap)
                                return null;
                            pending = anchor;
                            pendingRids.Clear();
                        }
                        if (this.Buckets.TryGetValue(key, out var bucket))
                            bucket.CopyTo(pendingRids);
                    }
                    if (pending is { } last)
                        result.Add((last, [.. pendingRids]));
                }
            }

            var next = upper is { } bound ? this.NextAbove(arity, bound, upperInclusive) : null;
            result.Add((next, next is { } nextKey ? this.RidsOf(nextKey) : []));
            return result;
        }

        // The first key above `bound` under the ragged-arity comparer, cut to
        // `arity` — past every key sharing its components when `inclusive`
        // says the bound itself was inside the read, at or past it otherwise —
        // or null when none is.
        public SqlValueKey? NextAbove(int arity, SqlValueKey bound, bool inclusive)
        {
            var sorted = this.EnsureSorted();
            if (sorted.Count == 0 || KeyTupleComparer.Instance.Compare(bound, sorted.Max) > 0)
                return null;
            foreach (var key in sorted.GetViewBetween(bound, sorted.Max))
            {
                var c = KeyTupleComparer.Instance.Compare(key, bound);
                if (c > 0 || (c == 0 && !inclusive))
                    return key.ComponentCount > arity ? key.Prefix(arity) : key;
            }
            return null;
        }

        // The mirror of NextAbove: the last key below `bound`, cut to `arity`.
        public SqlValueKey? PreviousBelow(int arity, SqlValueKey bound, bool inclusive)
        {
            var sorted = this.EnsureSorted();
            if (sorted.Count == 0 || KeyTupleComparer.Instance.Compare(bound, sorted.Min) < 0)
                return null;
            foreach (var key in sorted.GetViewBetween(sorted.Min, bound).Reverse())
            {
                var c = KeyTupleComparer.Instance.Compare(key, bound);
                if (c < 0 || (c == 0 && !inclusive))
                    return key.ComponentCount > arity ? key.Prefix(arity) : key;
            }
            return null;
        }

        // Every row address whose key starts with `prefix`.
        private (int Page, int Slot)[] RidsOf(SqlValueKey prefix)
        {
            if (prefix.ComponentCount == this.Ordinals.Length)
                return this.Buckets.TryGetValue(prefix, out var bucket) ? bucket.ToArray() : [];
            List<(int Page, int Slot)> rids = [];
            foreach (var key in this.EnsureSorted().GetViewBetween(prefix, prefix))
            {
                if (this.Buckets.TryGetValue(key, out var bucket))
                    bucket.CopyTo(rids);
            }
            return [.. rids];
        }

        // Single-column range seek: the in-range keys of a one-column entry,
        // in ascending order, or null once the walk passes candidateCap. Thin
        // wrapper that builds arity-1 composite bounds.
        public List<(int Page, int Slot)>? RangeCandidates(
            bool hasLower, SqlValue lower, bool lowerInclusive, bool hasUpper, SqlValue upper, bool upperInclusive,
            int candidateCap) =>
            this.CappedCandidates(
                hasLower ? new SqlValueKey([lower]) : null, lowerInclusive,
                hasUpper ? new SqlValueKey([upper]) : null, upperInclusive, candidateCap);

        // Unions, in ascending key order, the row addresses whose key lies
        // within the optional composite bounds. Each bound is a (possibly
        // shorter-than-the-key) tuple compared under the ragged-arity comparer,
        // so it constrains a leading run of components and an exclusive bound
        // drops every key sharing that leading run. This one shape serves them
        // all: a null/null pair is the whole entry in order (pure multi-column
        // ORDER BY); lower == upper == a pinned tuple is the contiguous equality
        // run ordered by the trailing key columns (WHERE a = @x ORDER BY b); a
        // pinned tuple extended by one bounded component is a same-column range
        // (WHERE a = @x AND b > 5 ORDER BY b); a single exclusive lexicographic
        // bound is a keyset cursor (WHERE a > @x OR (a = @x AND b > @y)).
        // SortedSet.GetViewBetween gives the in-range keys in O(log n + matches).
        public List<(int Page, int Slot)> OrderedCandidates(
            SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive) =>
            this.CappedCandidates(lower, lowerInclusive, upper, upperInclusive, int.MaxValue)!;

        // OrderedCandidates as a slice of the key order once the bounded walks
        // have paid for the keyed order (see walkedKeys): found by binary search
        // over its keys and copied nowhere, where copying the in-range addresses
        // cost a correlated ordered TOP the whole rest of the range per outer
        // row. The key order is replaced, never changed, by a write, so a
        // reader still walking a slice keeps an intact one.
        public ArraySegment<(int Page, int Slot)> OrderedSlice(
            SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive)
        {
            if (this.walkedKeys < this.Buckets.Count)
                return new([.. this.OrderedCandidates(lower, lowerInclusive, upper, upperInclusive)]);
            IndexSeekDiagnostics.Sink?.Add("CacheSlice");
            var (order, keyList) = this.KeyedOrder();
            var addresses = this.keyedAddresses ??= [.. order];
            var keys = CollectionsMarshal.AsSpan(keyList);
            var start = lower is { } lk ? FirstPast(keys, lk, strictly: !lowerInclusive) : 0;
            var end = upper is { } uk ? FirstPast(keys, uk, strictly: upperInclusive) : keys.Length;
            return end <= start ? ArraySegment<(int Page, int Slot)>.Empty : new(addresses, start, end - start);
        }

        // See HeapSeekCache.RowsPast: a walk of the sorted keys, or once such
        // walks have paid for it (see walkedKeys) a slice of the keyed order,
        // which a write replaces and never changes.
        public KeyRun RowsPast(
            SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, bool descending, KeyPosition? after, bool unique, int limit)
        {
            if (this.keyedOrder is not null || this.walkedKeys >= this.Buckets.Count)
                return this.KeyedRowsPast(lower, lowerInclusive, upper, upperInclusive, descending, after, unique);

            var walk = new RunWalk(this, descending, after, unique, limit);
            var sorted = this.EnsureSorted();
            if (sorted.Count == 0)
                return walk.Run(last: true);
            // The whole order from its start needs no view, whose bounds cost more
            // than the few rows a TOP reads of it.
            var view = sorted;
            if (after is not null || lower is not null || upper is not null)
            {
                var first = (descending ? null : after?.Key) ?? lower ?? sorted.Min;
                var final = (descending ? after?.Key : null) ?? upper ?? sorted.Max;
                if (KeyTupleComparer.Instance.Compare(first, final) > 0)
                    return walk.Run(last: true);
                view = sorted.GetViewBetween(first, final);
            }
            foreach (var key in descending ? view.Reverse() : view)
            {
                this.walkedKeys++;
                if ((lower is { } lk && !lowerInclusive && KeyTupleComparer.Instance.Compare(key, lk) == 0)
                    || (upper is { } uk && !upperInclusive && KeyTupleComparer.Instance.Compare(key, uk) == 0))
                {
                    continue;
                }
                if (!walk.Take(key))
                    return walk.Run(last: false);
            }
            return walk.Run(last: true);
        }

        // The same of a read pinned on a leading run of the key and bounded
        // nowhere else, from that run's group, found by hashing it: what a
        // correlated TOP (1) … ORDER BY pays once per outer row.
        public KeyRun GroupRowsPast(SqlValueKey prefix, bool descending, KeyPosition? after, bool unique, int limit)
        {
            if (!this.EnsureNarrowView(prefix.ComponentCount).TryGetValue(prefix, out var group))
                return new(this, [], [], 0, 0, fromEnd: false, last: true);
            var keys = group.Keys;
            // The first rows of a group whose keys have one row each, as a unique
            // key's do: its two lists run side by side, so the run is a piece of
            // both, no key looked up.
            if (after is null && this.GroupRids(group) is var rids && rids.Count == keys.Count)
            {
                var count = Math.Min(limit, keys.Count);
                var from = descending ? keys.Count - count : 0;
                return new(this, rids.GetRange(from, count), keys.GetRange(from, count), 0, count, fromEnd: descending, last: count == keys.Count);
            }
            var walk = new RunWalk(this, descending, after, unique, limit);
            var step = descending ? -1 : 1;
            var i = after is { } passed ? keys.BinarySearch(passed.Key, KeyTupleComparer.Instance) : descending ? keys.Count - 1 : 0;
            if (i < 0)
                i = descending ? ~i - 1 : ~i;
            for (; i >= 0 && i < keys.Count; i += step)
            {
                if (!walk.Take(keys[i]))
                    return walk.Run(last: false);
            }
            return walk.Run(last: true);
        }

        private KeyRun KeyedRowsPast(
            SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, bool descending, KeyPosition? after, bool unique)
        {
            IndexSeekDiagnostics.Sink?.Add("CacheSlice");
            var (order, keyList) = this.KeyedOrder();
            var keys = CollectionsMarshal.AsSpan(keyList);
            var start = lower is { } lk ? FirstPast(keys, lk, strictly: !lowerInclusive) : 0;
            var end = upper is { } uk ? FirstPast(keys, uk, strictly: upperInclusive) : keys.Length;
            if (after is { } passed)
            {
                // The passed key's run, and the passed row's place in it.
                var (from, to) = (FirstPast(keys, passed.Key, strictly: false), FirstPast(keys, passed.Key, strictly: true));
                if (!unique)
                {
                    var at = order.BinarySearch(from, to - from, passed.Address, null);
                    (from, to) = at < 0 ? (~at, ~at) : (at, at + 1);
                }
                if (descending)
                    end = Math.Min(end, from);
                else
                    start = Math.Max(start, to);
            }
            return new(this, order, keyList, start, Math.Max(start, end), fromEnd: descending, last: true);
        }

        // Collects a run key by key, in the order the read meets them.
        private readonly struct RunWalk(CacheEntry entry, bool descending, KeyPosition? after, bool unique, int limit)
        {
            private readonly List<(int Page, int Slot)> addresses = [];
            private readonly List<SqlValueKey> keys = [];

            // Adds the rows of `key`; false once the run is full.
            public bool Take(SqlValueKey key)
            {
                var at = after is { } passed && KeyTupleComparer.Instance.Compare(key, passed.Key) == 0 ? passed.Address : ((int Page, int Slot)?)null;
                if (at is not null && unique)
                    return true;
                if (this.addresses.Count >= limit)
                    return false;
                if (!entry.Buckets.TryGetValue(key, out var bucket))
                    return true;
                var whole = bucket.CopyPast(at, descending, limit - this.addresses.Count, this.addresses);
                while (this.keys.Count < this.addresses.Count)
                    this.keys.Add(key);
                return whole;
            }

            public KeyRun Run(bool last) => new(entry, this.addresses, this.keys, 0, this.addresses.Count, fromEnd: false, last);
        }

        // The walk above with an abort: returns null the moment the collected rid
        // count passes <paramref name="candidateCap"/>. A caller that knows the
        // range stops paying for itself past some share of the table passes that
        // share here, so a whole-table range stops after a quarter of the walk
        // instead of building a list it discards. int.MaxValue is uncapped.
        public List<(int Page, int Slot)>? CappedCandidates(
            SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int candidateCap, List<SqlValueKey>? keys = null)
        {
            var bounded = keys is null && (lower is not null || upper is not null);
            if (bounded && this.walkedKeys >= this.Buckets.Count)
            {
                IndexSeekDiagnostics.Sink?.Add("CacheSlice");
                return SliceKeyedOrder(this.KeyedOrder(), lower, lowerInclusive, upper, upperInclusive, candidateCap);
            }

            var sorted = this.EnsureSorted();
            var result = new List<(int Page, int Slot)>();
            if (sorted.Count == 0)
                return result;

            var lowerKey = lower ?? sorted.Min;
            var upperKey = upper ?? sorted.Max;
            if (KeyTupleComparer.Instance.Compare(lowerKey, upperKey) > 0)
                return result;

            foreach (var key in sorted.GetViewBetween(lowerKey, upperKey))
            {
                if (bounded)
                    this.walkedKeys++;
                if (lower is { } lk && !lowerInclusive && KeyTupleComparer.Instance.Compare(key, lk) == 0)
                    continue;
                if (upper is { } uk && !upperInclusive && KeyTupleComparer.Instance.Compare(key, uk) == 0)
                    continue;
                if (this.Buckets.TryGetValue(key, out var bucket))
                {
                    if (result.Count + bucket.Count > candidateCap)
                        return null;
                    bucket.CopyTo(result);
                    for (var i = 0; keys is not null && i < bucket.Count; i++)
                        keys.Add(key);
                }
            }

            return result;
        }

        // The bounded walk above, read off the keyed order: its keys run in the
        // walk's order under the walk's comparer, so the addresses whose keys
        // lie within the bounds are one run of it, found by binary search with
        // the same ragged-arity bound semantics.
        private static List<(int Page, int Slot)>? SliceKeyedOrder(
            (List<(int Page, int Slot)> Order, List<SqlValueKey> Keys) keyed,
            SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int candidateCap)
        {
            var keys = CollectionsMarshal.AsSpan(keyed.Keys);
            var start = lower is { } lk ? FirstPast(keys, lk, strictly: !lowerInclusive) : 0;
            var end = upper is { } uk ? FirstPast(keys, uk, strictly: upperInclusive) : keys.Length;
            if (end <= start)
                return [];
            if (end - start > candidateCap)
                return null;
            var run = new List<(int Page, int Slot)>(end - start);
            run.AddRange(CollectionsMarshal.AsSpan(keyed.Order)[start..end]);
            return run;
        }

        // The first index whose key sorts at or past bound, or strictly past it.
        private static int FirstPast(ReadOnlySpan<SqlValueKey> keys, SqlValueKey bound, bool strictly)
        {
            var low = 0;
            var high = keys.Length;
            while (low < high)
            {
                var middle = (int)((uint)(low + high) >> 1);
                var compared = KeyTupleComparer.Instance.Compare(keys[middle], bound);
                if (compared > 0 || (compared == 0 && !strictly))
                    high = middle;
                else
                    low = middle + 1;
            }
            return low;
        }
    }
}
