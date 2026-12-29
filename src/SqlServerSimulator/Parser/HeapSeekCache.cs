using System.Runtime.CompilerServices;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Incrementally-maintained leading-prefix seek index for one <see cref="Heap"/>:
/// maps a promoted key tuple to the row addresses carrying it. Each entry
/// remembers the full prefix (ordinals + promoted types) it was built for and
/// serves whatever leads it. The first seek builds an entry from a full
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
/// An entry holds its keys in order (<see cref="KeyIndex"/>) with their rows'
/// addresses, not row bytes, so the cache costs a few words per row
/// rather than a copy of the table. A stale entry is only ever a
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

    // No entry serves what another does: a wider one built takes the place of
    // those that lead it.
    private readonly List<CacheEntry> entries = [];

    // The most entries kept that share a leading column, one for each type it
    // is compared in or each index that goes on from it another way.
    private const int EntriesPerColumn = 4;

    // Counts the reads, so that the entry read longest ago can go.
    private long reads;

    // Build / replay / read are serialized: the per-Heap cache is shared
    // across connections, so two readers can seek the same heap at once. What
    // a read hands back outlives the lock, so it is a copy, or a list a write
    // replaces rather than changes. Reading an entry that is up to date
    // without the lock, and asking afterwards whether it changed, was tried and
    // got eight sessions seeking at once 2 to 5% more done (2026-12-26), a
    // search under it being so short.
    private readonly Lock gate = new();

    /// <summary>Whether the calling thread is reading <paramref name="heap"/> under the lock of a cache of its (see <see cref="RaceSchedule"/>).</summary>
    internal static bool IsHeld(Heap heap) =>
        (caches.TryGetValue(heap, out var cache) && cache.gate.IsHeldByCurrentThread) || (continuations.TryGetValue(heap, out var continuation) && continuation.gate.IsHeldByCurrentThread);

    // Appends the rows whose key equals `probeKey` to `into`, in the order an
    // index seek reads them, and returns how many it appended. `widenTo` names
    // the full key of the index the seek reads, whose order the candidates
    // follow (see ResolveEntry), and `keys`, when given, receives each row's.
    public int Seek(
        Heap heap,
        HeapColumn[] schema,
        Heap? lobStore,
        int[] ordinals,
        SqlType[] commons,
        SqlValueKey probeKey,
        List<(int Page, int Slot)> into,
        int[]? widenTo = null,
        List<SqlValueKey>? keys = null)
    {
        lock (this.gate)
        {
            var before = into.Count;
            this.ResolveEntry(heap, schema, lobStore, ordinals, commons, widenTo: widenTo).AppendEqualityCandidates(probeKey, into, keys);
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
    // there rather than building a list it will throw away. `keys`, when given,
    // receives each row's.
    public List<(int Page, int Slot)>? RangeScan(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int ordinal, SqlType common,
        bool hasLower, SqlValue lower, bool lowerInclusive, bool hasUpper, SqlValue upper, bool upperInclusive,
        int candidateCap, int[]? widenTo = null, List<SqlValueKey>? keys = null)
    {
        lock (this.gate)
        {
            return this.ResolveEntry(heap, schema, lobStore, [ordinal], [common], widenTo: widenTo).Between(
                hasLower ? new SqlValueKey([lower]) : null, lowerInclusive, hasUpper ? new SqlValueKey([upper]) : null, upperInclusive, candidateCap, keys);
        }
    }

    // Equality-prefix + range-continuation seek: the rows between two bounds
    // that both begin with the pinned prefix.
    public List<(int Page, int Slot)> PrefixRangeSeek(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons,
        SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int[]? widenTo = null, List<SqlValueKey>? keys = null)
    {
        lock (this.gate)
            return this.ResolveEntry(heap, schema, lobStore, ordinals, commons, widenTo: widenTo).Between(lower, lowerInclusive, upper, upperInclusive, keys: keys)!;
    }

    /// <summary>
    /// How many rows stand between two bounds, counted no further than one past
    /// <paramref name="cap"/>.
    /// </summary>
    public int Count(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons,
        SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int cap, int[]? widenTo = null)
    {
        lock (this.gate)
            return this.ResolveEntry(heap, schema, lobStore, ordinals, commons, widenTo: widenTo).CountBetween(lower, lowerInclusive, upper, upperInclusive, cap);
    }

    /// <summary>
    /// The next rows of a read in the order of <paramref name="ordinals"/>,
    /// ascending or <paramref name="descending"/>, past
    /// <paramref name="after"/>, the row it passed last, null as it begins, and
    /// <paramref name="limit"/> of them at most.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each bound is a tuple no longer than the key, bounding the leading
    /// columns it names, so the one shape serves every ordered read: without
    /// bounds the whole index, between two equal ones the rows of one leading
    /// run in the order of the rest (<c>WHERE a = @x ORDER BY b</c>), a run
    /// extended by a bounded column (<c>WHERE a = @x AND b &gt; 5 ORDER BY b</c>),
    /// and past a keyset cursor's row
    /// (<c>WHERE a &gt; @x OR (a = @x AND b &gt; @y)</c>).
    /// </para>
    /// <para>
    /// <paramref name="from"/> is the run read before this one, and
    /// <paramref name="unique"/> says that no two rows share a key, so that one
    /// carrying the passed row's is another that took it since, and stands
    /// where the read has been.
    /// </para>
    /// <para>
    /// With <paramref name="directions"/> the read is of a whole index as it
    /// stands on disk: of every row, one whose leading column is NULL among
    /// them, in an order that runs down the columns it says and up the others.
    /// </para>
    /// </remarks>
    public KeyRun RowsPast(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons,
        SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, bool descending,
        KeyPosition? after = null, bool unique = false, KeyRun? from = null, int limit = int.MaxValue, bool[]? directions = null)
    {
        var passed = after is { } position && unique && position.Key.ComponentCount > ordinals.Length
            ? new KeyPosition(position.Key.Prefix(ordinals.Length), position.Address)
            : after;
        lock (this.gate)
        {
            var entry = this.ResolveEntry(heap, schema, lobStore, ordinals, commons, directions: directions);
            // The keys passed are of the entry they were read from, which another
            // may have taken the place of, over other columns or other types.
            if (from is not null && !(from.Entry.Ordinals.AsSpan().SequenceEqual(entry.Ordinals) && from.Entry.Commons.AsSpan().SequenceEqual(entry.Commons)))
                entry = BroughtUpToDate(from.Entry, heap, schema, lobStore, traced: false);
            return entry.RowsPast(lower, lowerInclusive, upper, upperInclusive, descending, passed, unique, limit);
        }
    }

    /// <summary>
    /// The live row addresses in ascending key order for a scan that has to
    /// follow the key (see <c>ClusteredScan</c>), or <see langword="null"/>
    /// when ascending heap addresses already read the rows in that order — the
    /// common case, a key assigned in insertion order, where the caller's
    /// plain heap walk is the cheaper way to the same sequence. Declines too
    /// (null) when the entry serving the key has widened past it onto a
    /// nullable column, whose NULL-keyed rows it doesn't hold.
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
            if (entry.NoteKeyOrderWalk(order, orderKeys) && !keyed)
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
    /// The first keys between the bounds, or the last with
    /// <paramref name="descending"/>, in the order that reads them, each with
    /// its rows: <paramref name="limit"/> at most, <paramref name="more"/>
    /// saying whether others follow.
    /// </summary>
    public List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> KeysBetween(
        Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons,
        SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, bool descending, int limit, out bool more)
    {
        lock (this.gate)
        {
            return this.ResolveEntry(heap, schema, lobStore, ordinals, commons, traced: false)
                .KeysBetween(ordinals.Length, lower, lowerInclusive, upper, upperInclusive, descending, limit, out more);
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
    /// stale entry can't produce a phantom match.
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
            candidates = this.ResolveEntry(heap, schema, heap, ordinals, commons).EqualityCandidateArray(probeKey);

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

    // Resolves the cache entry for a prefix: reuses one whose prefix covers the
    // request (replaying the journal delta when the heap moved on), or builds
    // one from a scan when none does or the delta can't be replayed.
    // A journal-fail rebuild keeps the entry's own (possibly wider) prefix, so a
    // widened entry never narrows back and starts thrashing. Caller holds the gate.
    // `traced` is false for the clustered-scan order check, which reads the
    // cache without being a seek, so the seek diagnostics stay the seeks'.
    //
    // `widenTo`, a key the requested ordinals lead, asks for an entry that wide:
    // it then lists a shorter probe's rows by the rest of that key, the
    // order the index it names reads them in, where a narrower entry lists them
    // by address. An entry already reaching past the request along some other
    // key serves it all the same where none goes that key's way; widening
    // along the key's own path only grows it, so
    // whatever the narrower entry served the wider one serves too.
    [MethodImpl(Tiering.OptimizeFirstCall)]
    private CacheEntry ResolveEntry(Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, bool traced = true, int[]? widenTo = null, bool[]? directions = null)
    {
        var at = this.EntryFor(ordinals, commons, widenTo, directions);
        if (widenTo is not null && widenTo.Length > ordinals.Length && LeadsKey(ordinals, widenTo)
            && (at < 0 || (this.entries[at].Ordinals.Length < widenTo.Length && LeadsKey(this.entries[at].Ordinals, widenTo))))
        {
            var basis = at < 0 ? commons : this.entries[at].Commons;
            var widened = new SqlType[widenTo.Length];
            basis.CopyTo(widened, 0);
            for (var i = basis.Length; i < widened.Length; i++)
                widened[i] = schema[widenTo[i]].Type;
            (at, ordinals, commons) = (-1, widenTo, widened);
        }

        var entry = at < 0
            ? RebuildAsOfNow(heap, schema, lobStore, ordinals, commons, directions, traced)
            : BroughtUpToDate(this.entries[at], heap, schema, lobStore, traced);
        if (at < 0)
            this.Keep(entry, heap);
        else
            this.entries[at] = entry;
        entry.LastRead = ++this.reads;
        return entry;
    }

    // Where the entry stands that serves a request, or -1: one that goes the
    // way of the key it widens to before one that goes another.
    private int EntryFor(int[] ordinals, SqlType[] commons, int[]? widenTo = null, bool[]? directions = null)
    {
        var found = -1;
        for (var i = 0; i < this.entries.Count; i++)
        {
            var entry = this.entries[i];
            if (!entry.Covers(ordinals, commons, directions))
                continue;
            if (widenTo is null || LeadsKey(entry.Ordinals, widenTo) || LeadsKey(widenTo, entry.Ordinals))
                return i;
            if (found < 0)
                found = i;
        }
        return found;
    }

    // Adds an entry just built, dropping those it serves for, those the journal
    // has left behind, which reading them would build again, and past the most
    // kept of its leading column the one read longest ago.
    private void Keep(CacheEntry built, Heap heap)
    {
        _ = this.entries.RemoveAll(entry => built.Covers(entry.Ordinals, entry.Commons, entry.Directions)
            || (entry.Generation != Volatile.Read(ref heap.MutationGeneration) && !heap.CanReplaySeekJournalSince(entry.Generation)));
        CacheEntry? oldest = null;
        var sharing = 0;
        foreach (var entry in this.entries)
        {
            if (entry.Ordinals[0] != built.Ordinals[0])
                continue;
            sharing++;
            if (oldest is null || entry.LastRead < oldest.LastRead)
                oldest = entry;
        }
        if (sharing >= EntriesPerColumn)
            _ = this.entries.Remove(oldest!);
        this.entries.Add(built);
    }

    // The entry with the writes since its Generation replayed, or one rebuilt
    // over its own ordinals when the journal no longer has them all. Caller
    // holds the gate.
    private static CacheEntry BroughtUpToDate(CacheEntry entry, Heap heap, HeapColumn[] schema, Heap? lobStore, bool traced)
    {
        if (entry.Generation == heap.MutationGeneration)
            return entry;
        if (heap.SnapshotSeekJournalSince(entry.Generation, out var currentGen) is not { } events)
            return RebuildAsOfNow(heap, schema, lobStore, entry.Ordinals, entry.Commons, entry.Directions, traced);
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
    private static CacheEntry RebuildAsOfNow(Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, bool[]? directions, bool traced)
    {
        var entry = Rebuild(heap, schema, lobStore, ordinals, commons, directions, traced);
        if (entry.Generation == Volatile.Read(ref heap.MutationGeneration))
            return entry;
        if (heap.SnapshotSeekJournalSince(entry.Generation, out var currentGen) is { } events)
        {
            entry.Apply(events, schema, lobStore, currentGen);
            return entry;
        }
        using var held = heap.HoldWriters();
        return Rebuild(heap, schema, lobStore, ordinals, commons, directions, traced);
    }

    // Whether ResolveEntry finds an entry for the request it can bring up to
    // date without a scan: one covering it, current or replayable from the
    // journal. Caller holds the gate.
    private bool ResolvesWithoutRebuild(Heap heap, int[] ordinals, SqlType[] commons) =>
        this.EntryFor(ordinals, commons) is >= 0 and var at && this.entries[at] is var entry
        && (entry.Generation == Volatile.Read(ref heap.MutationGeneration) || heap.CanReplaySeekJournalSince(entry.Generation));

    // The heap's verdict from ReadsInKeyOrder and the generation and key it
    // was read at.
    private (long Generation, int[] Ordinals, bool InOrder)? keyOrderVerdict;

    // Whether ascending addresses read the heap's live rows in ascending order
    // of the key, from one pass over the keys, kept until the next write. A
    // scan following a clustered key asks only this of the entry, so where the
    // entry would have to be rebuilt — after a write the journal couldn't
    // keep, a bulk DELETE or a rollback of one — the pass answers it without
    // the index a rebuild puts every key into, which a statement deleting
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
                || (previous is { } last && CompareKeys(key, last) < 0))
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
    private static CacheEntry Rebuild(Heap heap, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons, bool[]? directions, bool traced)
    {
        // Activate journaling and capture the build generation BEFORE scanning,
        // so any mutation that lands during the scan is journaled at a later
        // generation and replayed on the next seek — never silently missed.
        // (A write the scan happened to also see just replays as a harmless
        // re-add; the residual WHERE and the materializer's dedup absorb it.)
        if (traced)
            IndexSeekDiagnostics.Sink?.Add("CacheBuild");
        var buildGen = heap.ActivateSeekJournal();
        var index = new KeyIndex(commons[0].Category == SqlTypeCategory.String ? commons[0].Collation : null, directions);
        var heapOrdered = true;
        SqlValueKey? maxKey = null;
        (int Page, int Slot) lastRid = (-1, -1);
        foreach (var (page, slot, bytes) in heap.EnumerateRowsWithAddress())
        {
            if (TryComputeEntryKey(bytes, ordinals, commons, directions, schema, lobStore, out var key))
            {
                index.Add(key, (page, slot));
                if (maxKey is { } max && CompareKeys(key, max, directions) < 0)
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

        var entry = new CacheEntry(buildGen, (int[])ordinals.Clone(), (SqlType[])commons.Clone(), directions, index);
        entry.StartHeapOrder(heapOrdered, lastRid, maxKey);
        return entry;
    }

    // Decodes a key tuple from a row image, coercing each component to the
    // entry's promoted type. Returns false when any component is NULL — a NULL
    // key can never equal a (non-NULL by construction) probe.
    internal static bool TryComputeKey(
        ReadOnlySpan<byte> image, int[] ordinals, SqlType[] commons, HeapColumn[] schema, Heap? lobStore, out SqlValueKey key) =>
        TryComputeKey(image, ordinals, commons, schema, lobStore, nullAfterLead: false, out key);

    // The key a row files under in an entry: NULL only in the lead
    // column keeps it out. A later NULL component still files the row, since a
    // shorter probe — `WHERE r = 1` against an entry widened to (r, d) by a
    // uniqueness check — matches on the prefix alone and must reach the rows
    // whose d is NULL; a full-arity probe never contains NULL, so such a key
    // never equals one.
    internal static bool TryComputeEntryKey(
        ReadOnlySpan<byte> image, int[] ordinals, SqlType[] commons, HeapColumn[] schema, Heap? lobStore, out SqlValueKey key) =>
        TryComputeKey(image, ordinals, commons, schema, lobStore, nullAfterLead: true, out key);

    // The key a row files under in an entry of these directions, which files
    // every row, a NULL leading column among them, where one without files none
    // of those.
    private static bool TryComputeEntryKey(
        ReadOnlySpan<byte> image, int[] ordinals, SqlType[] commons, bool[]? directions, HeapColumn[] schema, Heap? lobStore, out SqlValueKey key)
    {
        if (directions is null)
            return TryComputeEntryKey(image, ordinals, commons, schema, lobStore, out key);
        key = ComputeKey(image, ordinals, commons, schema, lobStore);
        return true;
    }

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

    /// <summary>
    /// How two keys compare as an entry orders them: component by component, as
    /// far as the shorter goes, so that a probe of the leading columns equals
    /// every key it begins. A NULL sorts first, as an index has it.
    /// </summary>
    internal static int CompareKeys(SqlValueKey x, SqlValueKey y) => CompareKeys(x, y, descending: null);

    /// <summary>As <see cref="CompareKeys(SqlValueKey, SqlValueKey)"/>, in an order that runs down the columns <paramref name="descending"/> says.</summary>
    internal static int CompareKeys(SqlValueKey x, SqlValueKey y, bool[]? descending)
    {
        var shared = Math.Min(x.ComponentCount, y.ComponentCount);
        for (var i = 0; i < shared; i++)
        {
            var a = x.ComponentAt(i);
            var b = y.ComponentAt(i);
            int compared;
            if (!a.IsNull && !b.IsNull)
                compared = a.CompareTo(b);
            else if (a.IsNull != b.IsNull)
                compared = a.IsNull ? -1 : 1;
            else
                continue;
            if (compared != 0)
                return descending is null || !descending[i] ? compared : compared < 0 ? 1 : -1;
        }
        return 0;
    }

    internal sealed class CacheEntry(long generation, int[] ordinals, SqlType[] commons, bool[]? directions, KeyIndex index)
    {
        public long Generation = generation;

        // Which of the cache's reads was this entry's last.
        public long LastRead;
        public readonly int[] Ordinals = ordinals;
        public readonly SqlType[] Commons = commons;

        // Which columns the entry's order runs down, for one that holds a whole
        // index, NULLs and all; null for one that seeks are served from.
        public readonly bool[]? Directions = directions;

        /// <summary>The key a row's image files under, false when it files under none.</summary>
        public bool TryReadKey(ReadOnlySpan<byte> image, HeapColumn[] schema, Heap? lobStore, out SqlValueKey key) =>
            TryComputeEntryKey(image, this.Ordinals, this.Commons, this.Directions, schema, lobStore, out key);

        // Every address and its key in ascending key order, for the reads that
        // take the whole of it, till a write changes it: replaced then, never
        // changed, so a reader still walking it keeps an intact one.
        private (List<(int Page, int Slot)> Addresses, List<SqlValueKey> Keys)? keyedOrder;

        // The rows such reads of a part of the order have copied since the last
        // write. Once they come to the entry's own the next has the whole order
        // built, which every one after it cuts its part from.
        private int copied;

        public (List<(int Page, int Slot)> Addresses, List<SqlValueKey> Keys) KeyedOrder()
        {
            if (this.keyedOrder is not { } built)
            {
                IndexSeekDiagnostics.Sink?.Add("KeyOrderBuild");
                built = (new(index.Count), new(index.Count));
                _ = index.Start.CopyTo(index.End, built.Addresses, built.Keys);
                this.keyedOrder = built;
            }
            return built;
        }

        // Reuse is sound when the cached prefix COVERS the request: the request's
        // column sequence and promoted types are a leading prefix of the entry's.
        // A shorter probe stands for every key it begins, so an entry widened by
        // an equality+range or multi-column seek keeps serving the narrower seeks
        // that built it — alternating `a = @x` / `a = @x AND b > @y` shapes reuse
        // one entry instead of rebuilding per query. An entry of a whole index
        // serves reads of that index alone.
        public bool Covers(int[] requestedOrdinals, SqlType[] requestedCommons, bool[]? requestedDirections = null)
        {
            if (this.Ordinals.Length < requestedOrdinals.Length)
                return false;
            if ((this.Directions is null) != (requestedDirections is null)
                || (this.Directions is { } own && (this.Ordinals.Length != requestedOrdinals.Length || !own.AsSpan().SequenceEqual(requestedDirections))))
            {
                return false;
            }
            for (var i = 0; i < requestedOrdinals.Length; i++)
            {
                if (this.Ordinals[i] != requestedOrdinals[i] || !ReferenceEquals(this.Commons[i], requestedCommons[i]))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Appends the addresses under a key, or a leading run of one, by the
        /// rest of the key and then ascending: the row-locator order an index
        /// reads equal keys in (probed 2026-10-10 against SQL Server 2025).
        /// </summary>
        public void AppendEqualityCandidates(SqlValueKey probeKey, List<(int Page, int Slot)> into, List<SqlValueKey>? keys = null)
        {
            if (this.TryFindEqual(probeKey, out var start, out var end))
                _ = start.CopyTo(end, into, keys);
        }

        // The candidates above in an array of their own.
        public (int Page, int Slot)[] EqualityCandidateArray(SqlValueKey probeKey)
        {
            if (!this.TryFindEqual(probeKey, out var start, out var end))
                return [];
            if (start.Next.Is(end))
                return [start.Address];
            List<(int Page, int Slot)> found = [];
            _ = start.CopyTo(end, found);
            return [.. found];
        }

        // The places the entries of a key stand between. Most have one, which
        // the entry after it tells without a second search.
        private bool TryFindEqual(SqlValueKey probeKey, out KeyIndex.Place start, out KeyIndex.Place end)
        {
            end = start = index.Find(probeKey, past: false);
            if (start.IsEnd || CompareKeys(start.Key, probeKey) != 0)
                return false;
            end = start.Next;
            if (!end.IsEnd && CompareKeys(end.Key, probeKey) == 0)
                end = index.Find(probeKey, past: true);
            return true;
        }

        // Applies the journal delta to the index. Insert adds the
        // new key's address; Delete removes the old key's; Update does both.
        // A key recomputed from a superseded (Delete / Update-old) image whose
        // off-row chain was already reclaimed may be wrong, which can only
        // leave a stale address behind — a false-positive the residual
        // WHERE and the materializer's tombstone-skip discard. The add side
        // (Insert / Update-new) decodes a live image, so it never goes wrong.
        public void Apply(Heap.SeekJournalEvent[] events, HeapColumn[] schema, Heap? lobStore, long currentGen)
        {
            foreach (var e in events)
            {
                switch (e.Kind)
                {
                    case Heap.SeekJournalKind.Insert:
                        if (this.TryReadKey(e.NewImage, schema, lobStore, out var insertKey))
                        {
                            this.Add(insertKey, (e.Page, e.Slot));
                            this.NoteInsert(insertKey, (e.Page, e.Slot));
                        }
                        else
                        {
                            this.HeapOrdered = false;
                        }
                        break;
                    case Heap.SeekJournalKind.Delete:
                        if (this.TryReadKey(e.OldImage, schema, lobStore, out var deleteKey))
                            this.Remove(deleteKey, (e.Page, e.Slot));
                        break;
                    case Heap.SeekJournalKind.Update:
                        var hadOldKey = this.TryReadKey(e.OldImage, schema, lobStore, out var oldKey);
                        var hasNewKey = this.TryReadKey(e.NewImage, schema, lobStore, out var newKey);
                        // A row keeps its address across an UPDATE, so one
                        // leaving the key alone leaves the entry as it was —
                        // its key order included, which a loop updating each
                        // row it reads by that order would otherwise rebuild
                        // at every step — and only a changed key can put the
                        // heap out of order.
                        if (hadOldKey && hasNewKey && CompareKeys(oldKey, newKey) == 0)
                            break;
                        if (hadOldKey)
                            this.Remove(oldKey, (e.Page, e.Slot));
                        if (hasNewKey)
                            this.Add(newKey, (e.Page, e.Slot));
                        this.HeapOrdered = false;
                        break;
                }
            }

            this.Generation = currentGen;
        }

        private void Add(SqlValueKey key, (int Page, int Slot) address)
        {
            (this.keyedOrder, this.copied) = (null, 0);
            index.Add(key, address);
        }

        private void Remove(SqlValueKey key, (int Page, int Slot) address)
        {
            (this.keyedOrder, this.copied) = (null, 0);
            index.Remove(key, address);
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
            if (rid.CompareTo(this.lastRid) <= 0 || (this.maxKey is { } max && CompareKeys(key, max, this.Directions) < 0))
            {
                this.HeapOrdered = false;
                return;
            }
            this.lastRid = rid;
            this.maxKey = key;
        }

        // Called with the whole keyed order: when its addresses ascend too,
        // the heap is back in key order and the flag comes back on.
        public bool NoteKeyOrderWalk(List<(int Page, int Slot)> ordered, List<SqlValueKey> keys)
        {
            for (var i = 1; i < ordered.Count; i++)
            {
                if (ordered[i].CompareTo(ordered[i - 1]) <= 0)
                    return false;
            }
            if (ordered.Count == 0)
                this.StartHeapOrder(true, (-1, -1), null);
            else
                this.StartHeapOrder(true, ordered[^1], keys[^1]);
            return true;
        }

        // The places the bounds leave the entry's rows between; false when that
        // is none of them. An exclusive bound of the leading columns leaves out
        // every key beginning with it.
        private bool TryBound(
            SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, out KeyIndex.Place start, out KeyIndex.Place end)
        {
            start = lower is { } from ? index.Find(from, past: !lowerInclusive) : index.Start;
            end = upper is { } to ? index.Find(to, past: upperInclusive) : index.End;
            return start.IsBefore(end, this.Directions);
        }

        /// <summary>The addresses between the bounds in ascending key order, their keys put in <paramref name="keys"/>, or null when they are more than <paramref name="cap"/>.</summary>
        public List<(int Page, int Slot)>? Between(SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int cap = int.MaxValue, List<SqlValueKey>? keys = null)
        {
            if (!this.TryBound(lower, lowerInclusive, upper, upperInclusive, out var start, out var end))
                return [];
            var count = start.CountTo(end, cap);
            if (count > cap)
                return null;
            var found = new List<(int Page, int Slot)>(count);
            _ = start.CopyTo(end, found, keys);
            return found;
        }

        // See HeapSeekCache.Count.
        public int CountBetween(SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int cap) =>
            this.TryBound(lower, lowerInclusive, upper, upperInclusive, out var start, out var end) ? start.CountTo(end, cap) : 0;

        // See HeapSeekCache.RowsPast.
        public KeyRun RowsPast(
            SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, bool descending, KeyPosition? after, bool unique, int limit)
        {
            var some = this.TryBound(lower, lowerInclusive, upper, upperInclusive, out var start, out var end);
            if (some && after is { } passed)
            {
                var place = index.Find(passed.Key, past: !descending, unique ? null : passed.Address);
                if (descending)
                    end = place;
                else
                    start = place;
                some = start.IsBefore(end, this.Directions);
            }
            if (!some)
                return new(this, [], [], 0, 0, fromEnd: false, last: true);
            if (limit == int.MaxValue && this.keyedOrder is null)
                this.copied += start.CountTo(end, index.Count);
            if (limit == int.MaxValue && (this.keyedOrder is not null || this.copied >= index.Count))
            {
                var (allAddresses, allKeys) = this.KeyedOrder();
                var from = lower is null && (descending || after is null) ? 0 : FirstAt(allAddresses, allKeys, start);
                var to = end.IsEnd ? allKeys.Count : FirstAt(allAddresses, allKeys, end);
                return new(this, allAddresses, allKeys, from, to, fromEnd: descending, last: true);
            }
            var room = Math.Min(limit, index.Count);
            var (addresses, keys) = (new List<(int Page, int Slot)>(room), new List<SqlValueKey>(room));
            var last = descending ? end.CopyBackTo(start, addresses, keys, limit) : start.CopyTo(end, addresses, keys, limit);
            return new(this, addresses, keys, 0, addresses.Count, fromEnd: false, last);

            // Where the keyed order has the entry a place is ahead of.
            int FirstAt(List<(int Page, int Slot)> addresses, List<SqlValueKey> keys, KeyIndex.Place place)
            {
                var (key, address) = (place.Key, place.Address);
                var (low, high) = (0, keys.Count);
                while (low < high)
                {
                    var middle = (low + high) >> 1;
                    var compared = CompareKeys(keys[middle], key, this.Directions);
                    if (compared > 0 || (compared == 0 && addresses[middle].CompareTo(address) >= 0))
                        high = middle;
                    else
                        low = middle + 1;
                }
                return low;
            }
        }

        // See HeapSeekCache.KeyLockAnchors. An entry widened past the requested
        // arity holds longer tuples; each is cut back to the anchor's width,
        // and the ascending walk puts the pieces of one anchor side by side, so
        // they merge as they come.
        public List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)>? Anchors(
            int arity, SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, int cap)
        {
            var result = new List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)>();
            if (this.TryBound(lower, lowerInclusive, upper, upperInclusive, out var at, out var end))
            {
                List<(int Page, int Slot)> rids = [];
                while (!at.Is(end))
                {
                    if (result.Count >= cap)
                        return null;
                    var anchor = CutTo(arity, at.Key);
                    rids.Clear();
                    for (; !at.Is(end) && CompareKeys(at.Key, anchor) == 0; at = at.Next)
                        rids.Add(at.Address);
                    result.Add((anchor, [.. rids]));
                }
            }

            var next = upper is { } bound ? this.NextAbove(arity, bound, upperInclusive) : null;
            result.Add((next, next is { } nextKey ? this.EqualityCandidateArray(nextKey) : []));
            return result;
        }

        // See HeapSeekCache.KeysBetween. A key's rows stand in address order
        // whichever way the keys are read.
        public List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> KeysBetween(
            int arity, SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, bool descending, int limit, out bool more)
        {
            var result = new List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)>();
            List<(int Page, int Slot)> rids = [];
            more = false;
            if (!descending)
            {
                if (!this.TryBound(lower, lowerInclusive, upper, upperInclusive, out var at, out var end))
                    return result;
                while (!at.Is(end))
                {
                    if (result.Count == limit)
                    {
                        more = true;
                        return result;
                    }
                    var key = CutTo(arity, at.Key);
                    rids.Clear();
                    for (; !at.Is(end) && CompareKeys(at.Key, key) == 0; at = at.Next)
                        rids.Add(at.Address);
                    result.Add((key, [.. rids]));
                }
                return result;
            }
            for (var rows = limit; ; rows = rows > int.MaxValue / 8 ? int.MaxValue : rows * 8)
            {
                var run = this.RowsPast(lower, lowerInclusive, upper, upperInclusive, descending: true, after: null, unique: false, rows);
                result.Clear();
                for (var i = 0; i < run.Count;)
                {
                    var key = CutTo(arity, run[i].Key);
                    rids.Clear();
                    for (; i < run.Count && CompareKeys(run[i].Key, key) == 0; i++)
                        rids.Add(run[i].Address);
                    rids.Reverse();
                    result.Add((key, [.. rids]));
                }
                if (run.Last)
                    return result;
                // The last key may have more rows than were read.
                if (result.Count > 1)
                {
                    result.RemoveAt(result.Count - 1);
                    more = true;
                    return result;
                }
            }
        }

        // The first key above `bound`, cut to
        // `arity` — past every key sharing its components when `inclusive`
        // says the bound itself was inside the read, at or past it otherwise —
        // or null when none is.
        public SqlValueKey? NextAbove(int arity, SqlValueKey bound, bool inclusive) =>
            index.Find(bound, past: inclusive) is { IsEnd: false } next ? CutTo(arity, next.Key) : null;

        // The mirror of NextAbove: the last key below `bound`, cut to `arity`.
        public SqlValueKey? PreviousBelow(int arity, SqlValueKey bound, bool inclusive) =>
            index.Find(bound, past: !inclusive).Previous is { } previous ? CutTo(arity, previous.Key) : null;

        private static SqlValueKey CutTo(int arity, SqlValueKey key) => key.ComponentCount > arity ? key.Prefix(arity) : key;
    }
}
