using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    // How many times the walk reads an interval's rows again after waiting out
    // another session's in-flight delete of a key there: the key can come back
    // elsewhere, and be deleted again, while it waits.
    private const int MaxKeyRereads = 64;

    // How many keys a walk lists at first, and at most as it goes on, twice as many each time.
    private const int FirstKeyRun = 16;
    private const int LongestKeyRun = 4096;

    /// <summary>
    /// A SERIALIZABLE read of intervals of the clustered key — a range or point
    /// seek, an <c>IN</c> list, a read in key order either way — producing its
    /// rows by walking the keys in <paramref name="intervals"/> and locking each
    /// in the plan's range mode as it reaches it, as real's seek does, so a
    /// reader suspended mid-result holds the ranges behind its position alone
    /// and a key inserted ahead of it goes in and is read (probed 2026-10-09
    /// against SQL Server 2025: twenty keys held two rows into a result of
    /// 2,007-byte rows, ascending or descending, through a range, an
    /// <c>IN</c> list, an equality prefix of a composite key and under
    /// <c>UPDLOCK</c> / <c>XLOCK</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Which anchors outside the rows real locks follows the direction. An
    /// ascending walk locks the key past each interval's upper bound — the
    /// infinity anchor when none is — once it has read the interval, even when
    /// the bound is a key it read. A descending walk locks that same anchor
    /// before its first row, unless the interval's top is a key equal to an
    /// inclusive upper bound — or once that key turns out to have gone before
    /// the walk had it — and at its end the last key below the interval,
    /// which has no infinity counterpart. A full key of a unique index
    /// (<see cref="KeyFenceInterval.UniquePoint"/>) takes the plain key lock on
    /// a hit and the next key's range on a miss, each as the walk reaches it.
    /// </para>
    /// <para>
    /// The keys come from the seek cache as the walk begins each interval;
    /// one inserted since into a gap the walk has fenced is read in its place —
    /// below the key just locked for an ascending walk, above the next one for
    /// a descending walk — once the heap has changed, which is what keeps the
    /// fence free of the phantoms it exists against. An ascending walk lets the
    /// key it just locked go before it turns back for one, to lock it again in
    /// its turn: kept meanwhile, it deadlocked with a walk that had the lower
    /// key already, where real, which has its place in the key's queue before
    /// the insert, only ever moves on.
    /// </para>
    /// <para>
    /// A row the read's WHERE rejects keeps its locks, unlike one a read at a
    /// lower level rejects: changed so that it passes, it would be a phantom
    /// (probed 2026-12-26 against SQL Server 2025).
    /// </para>
    /// <para>
    /// With <paramref name="keysAlone"/>, a nonclustered index that carries
    /// every column the query reads (<see cref="AnsweredBy"/>), the row under a
    /// key is neither locked nor waited for, so a session changing its other
    /// columns goes on beside the read, whichever came first
    /// (probed 2026-12-29 against SQL Server 2025).
    /// </para>
    /// </remarks>
    private static IEnumerable<byte[]> WalkKeyFence(
        HeapTable table, BatchContext batch, DataLockPlan plan, KeyLockGroup group, SqlType[] commons,
        List<KeyFenceInterval> intervals, bool descending, bool keysAlone = false)
    {
        var mode = plan.SerializableRangeMode!.Value;
        var heap = table.Heap;
        var schema = table.StoredColumns;
        var ordinals = group.Ordinals;
        var cache = HeapSeekCache.For(heap);
        var lookups = !group.IsRowGroup && mode == LockMode.RangeSharedShared;
        // The rows are read under the walk's own key locks: the per-row touch
        // takes the row lock a hint asks for and waits out a writer, nothing
        // more, and keeps no READ COMMITTED position.
        var walked = new DataLockPlan(plan.RowMode, plan.RowTxScoped, plan.SkipBlockedRows, plan.NoLockReader, plan.SerializableRangeMode,
            new PhantomFenceState { Settled = true }, plan.LockingRead, plan.SnapshotConflictCheck, plan.WriteTargetAddresses);
        var io = batch.Connection.StatementIo?.Touch(table);
        _ = io?.ScanCount += intervals.Count == 1 && intervals[0].UniquePoint ? 0 : intervals.Count;
        var lastPage = -1;
        var addresses = batch.CurrentStatement.RowAddresses;
        var seen = new HashSet<(int, int)>();
        var pending = new Stack<((int Page, int Slot) Address, SqlValueKey? Key)>();
        var ownWrites = new BatchContext.OwnWriteView(batch, table);
        List<KeyFenceInterval> ordered = [.. intervals];
        ordered.Sort(static (x, y) => CompareLower(x, y));
        if (descending)
            ordered.Reverse();

        foreach (var interval in ordered)
        {
            var point = interval.UniquePoint;
            // Its keys are listed a run at a time, a few at first, so that a
            // page costs what it reads and not its whole range.
            var limit = FirstKeyRun;
            var keys = KeysFrom(interval, interval, limit, waitsForAll: false, out var generation, out var more);
            // The page the seek lands on, which the key past the interval's
            // lock doesn't name.
            if (!descending && interval.Lower is { } landing)
                batch.NoteSeekLanding(table, group, landing, interval.LowerInclusive, mode);
            // Whether a descending walk has yet to fence the gap its first row
            // begins below: its top is the bound, whose own lock does.
            var topOpen = false;
            if (descending && !point)
            {
                // The key above the interval fences the gap below it, which the
                // read's top reaches into — save where that top is the bound.
                topOpen = interval.Upper is { } upper && interval.UpperInclusive && upper.ComponentCount == ordinals.Length
                    && keys.Count != 0 && keys[0].Key is { } top && HeapSeekCache.CompareKeys(top, upper) == 0;
                if (!topOpen)
                    FenceAbove(interval);
            }

            // Where the walk stands: the last key read, or the interval's bound
            // it starts from (`atBound`), which counts inside when inclusive.
            SqlValueKey? last = null;
            var atBound = true;
            SqlValueKey? runFrom = null;
            // The key whose rows were last asked for once it was locked.
            SqlValueKey? gathered = null;
            for (var position = 0; ; position++)
            {
                if (position < keys.Count)
                {
                    var (key, rids) = keys[position];
                    for (var r = rids.Length - 1; r >= 0; r--)
                        pending.Push((rids[r], key));
                }
                else if (point)
                {
                    break;
                }
                else if (more)
                {
                    // The next run of keys, from where the walk stands: a run
                    // that has moved it nowhere, its rows gone or read before,
                    // is read past by a longer one.
                    var moved = last is { } reached && (runFrom is not { } from || HeapSeekCache.CompareKeys(reached, from) != 0);
                    limit = moved ? Math.Min(limit * 2, LongestKeyRun) : limit > int.MaxValue / 8 ? int.MaxValue : limit * 8;
                    runFrom = last;
                    var rest = atBound ? interval
                        : descending ? new KeyFenceInterval(interval.Lower, interval.LowerInclusive, last, upperInclusive: false, uniquePoint: false)
                        : new KeyFenceInterval(last, lowerInclusive: false, interval.Upper, interval.UpperInclusive, uniquePoint: false);
                    keys = KeysFrom(interval, rest, limit, waitsForAll: !moved, out generation, out more);
                    position = -1;
                }
                else
                {
                    // The interval's end: an ascending walk locks the key past
                    // it, then reads what arrived in the gap the lock fences; a
                    // descending walk reads what arrived below its last key,
                    // then locks the key it stops at.
                    var beforeEnd = batch.WalkLockMark;
                    if (topOpen && atBound)
                    {
                        FenceAbove(interval);
                        topOpen = false;
                    }
                    if (!descending)
                    {
                        var (reached, inclusive) = atBound ? (interval.Lower, interval.LowerInclusive) : (last, false);
                        batch.LockFenceEnd(table, group, commons, reached, inclusive, interval.Upper, interval.UpperInclusive, mode);
                    }
                    var endHeld = batch.WalkLockMark;
                    if (PushArrivals(Arrivals(interval, last, atBound, below: null, descending ? null : beforeEnd)))
                    {
                        if (!descending)
                            batch.LetGoOfKeysSince(beforeEnd, group);
                    }
                    else if (batch.WalkLockMark >= endHeld)
                    {
                        if (descending && interval.Lower is { } lower
                            && cache.PreviousKeyBelow(heap, schema, heap, ordinals, commons, lower, interval.LowerInclusive) is { } stop)
                        {
                            batch.LockFenceAnchor(table, group, stop, mode);
                        }
                        break;
                    }
                }

                while (pending.TryPop(out var next))
                {
                    var ((page, slot), key) = next;
                    if (!seen.Add((page, slot)))
                        continue;
                    // The gap the walk is about to pass is fenced: below the key
                    // once it is locked for an ascending walk, above it already —
                    // under the key read last — for a descending one. A key
                    // inserted there since the walk read its keys is read first.
                    if (topOpen && atBound && key is { } under && HeapSeekCache.CompareKeys(under, interval.Upper!.Value) != 0)
                    {
                        FenceAbove(interval);
                        topOpen = false;
                    }
                    if (!point && descending && key is { } reaching && Volatile.Read(ref heap.MutationGeneration) != generation)
                    {
                        if (PushBefore(next, Arrivals(interval, last, atBound, below: reaching, letsGoSince: null)))
                            continue;
                    }
                    // A row another request of the statement's transaction
                    // wrote since the statement began reads as the statement
                    // found it.
                    var noted = ownWrites.TryRead(batch, table, (page, slot), out var image);
                    var prior = noted ? image : heap.ReadLiveRow(page, slot);
                    var beforeKey = batch.WalkLockMark;
                    if (prior is not null && !point)
                        batch.LockWalkedKey(table, group, key, page, slot, mode, generation);
                    if (!point && !descending && key is { } reached && Volatile.Read(ref heap.MutationGeneration) != generation)
                    {
                        var keyHeld = batch.WalkLockMark;
                        if (PushBefore(next, Arrivals(interval, last, atBound, below: reached, beforeKey)))
                        {
                            batch.LetGoOfKeysSince(beforeKey, group);
                            continue;
                        }
                        // Let go for a wait that left nothing ahead of it.
                        if (batch.WalkLockMark < keyHeld)
                        {
                            _ = seen.Remove((page, slot));
                            pending.Push(next);
                            continue;
                        }
                    }
                    byte[]? bytes = null;
                    if (prior is not null && keysAlone)
                    {
                        // Read again under the key's lock, which no write of what
                        // the index carries gets past.
                        batch.AwaitKeyInFlight(table, group, key, page, slot, mode);
                        bytes = noted ? prior : heap.ReadLiveRow(page, slot);
                    }
                    else if (prior is not null)
                    {
                        // Read through a nonclustered index, the row is looked
                        // up under the S real's lookup takes.
                        if (lookups)
                            batch.AcquireRowLockTxScoped(table, page, slot, LockMode.Shared);
                        var sequence = heap.WriteSequence;
                        if (!batch.TouchRowForRead(table, page, slot, walked))
                            continue;
                        if (noted)
                            bytes = prior;
                        else if (heap.ReadLiveRow(page, slot) is { } read)
                            bytes = batch.SettleReadCommitted(table, page, slot, walked, read, sequence);
                    }
                    if (bytes is null)
                    {
                        if (noted)
                            continue;
                        // The key the walk found the row by names the rows that
                        // carry it now, should a write since have moved it.
                        var known = key is { } found && group.IsRowGroup ? BatchContext.Normalize(group, found) : (SqlValueKey?)null;
                        if (batch.RowsOfDeletedKey(table, page, slot, walked, known, prior, out var movedKey) is { } moved)
                        {
                            _ = seen.Remove((page, slot));
                            for (var m = moved.Count - 1; m >= 0; m--)
                                pending.Push((moved[m], key ?? movedKey));
                        }
                        continue;
                    }
                    // The lock's wait can end with the row back under the key
                    // its writer had moved it off, which the walk reads in that
                    // key's place.
                    if (!noted && key is { } listed && Volatile.Read(ref heap.MutationGeneration) != generation
                        && HeapSeekCache.TryComputeEntryKey(bytes, ordinals, commons, schema, heap, out var carried) && HeapSeekCache.CompareKeys(carried, listed) != 0)
                    {
                        _ = seen.Remove((page, slot));
                        continue;
                    }
                    // The row stands under the key, so that is the key locked.
                    if (!point && key is { } locked && Volatile.Read(ref heap.MutationGeneration) != generation && gathered?.Equals(locked) != true)
                    {
                        gathered = locked;
                        var sharing = batch.RowsSharingLockedKey(table, group, commons, locked, mode);
                        var ahead = BatchContext.AnyAhead(sharing, (page, slot), seen);
                        if (ahead)
                            _ = seen.Remove((page, slot));
                        _ = PushArrivals(sharing);
                        if (ahead)
                            continue;
                    }
                    if (key is not null)
                    {
                        last = key;
                        atBound = false;
                    }
                    io?.Enter(page, ref lastPage);
                    addresses?.Record(bytes, page, slot);
                    yield return bytes;
                }
            }
        }

        // Locks the key above `interval`, whose range is the gap below it.
        void FenceAbove(KeyFenceInterval interval)
        {
            if (interval.Upper is { } bound)
                batch.LockFenceEnd(table, group, commons, bound, !interval.UpperInclusive, bound, interval.UpperInclusive, mode);
            else
                batch.LockFenceAnchor(table, group, null, mode);
        }

        // The next keys of `rest`, what is left of `interval`, in the order the
        // walk reads them, as they stood at `generation`, and whether there are
        // more. They stop short of one another session's delete in flight took
        // away, which is waited out once it is the next, as real's seek waits on
        // the deleted key's lock: the delete may put the key back. With
        // `waitsForAll` every such key of the run is waited out at once.
        List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> KeysFrom(KeyFenceInterval interval, KeyFenceInterval rest, int limit, bool waitsForAll, out long generation, out bool more)
        {
            for (var reads = 1; ; reads++)
            {
                // The one key a unique equality can find: its lock — or, on a
                // miss, the next key's range — is had before its row is listed,
                // and holds what is listed.
                if (interval.UniquePoint)
                    batch.AcquireKeyFence(table, group, commons, [interval], mode, KeyFenceKind.Read, lookupRows: false);
                var putBack = Volatile.Read(ref table.KeysPutBack);
                generation = Volatile.Read(ref heap.MutationGeneration);
                var keys = cache.KeysBetween(heap, schema, heap, ordinals, commons, rest.Lower, rest.LowerInclusive, rest.Upper, rest.UpperInclusive, descending, limit, out more);
                var run = more ? UpTo(keys[^1].Key) : rest;
                if (!interval.UniquePoint && reads != MaxKeyRereads)
                {
                    var ahead = 0;
                    if (DeletesInside(run) is { } deletes)
                    {
                        var nearest = deletes[0].Key;
                        while (!waitsForAll && ahead < keys.Count && Precedes(keys[ahead].Key!.Value, nearest))
                            ahead++;
                        if (ahead == 0)
                        {
                            foreach (var (key, resource) in deletes)
                            {
                                if (waitsForAll || HeapSeekCache.CompareKeys(key, nearest) == 0)
                                    _ = batch.AwaitRowWritersOf(table, resource, mode);
                            }
                            continue;
                        }
                    }
                    if (Volatile.Read(ref table.KeysPutBack) != putBack)
                        continue;
                    if (ahead != 0)
                    {
                        keys.RemoveRange(ahead, keys.Count - ahead);
                        run = UpTo(keys[^1].Key);
                        more = true;
                    }
                }
                // The rows another request of the statement's transaction wrote
                // since the statement began stand where the statement found them.
                if (batch.OwnWritesOf(table) is { } own)
                {
                    if (descending)
                        keys.Reverse();
                    keys = BatchContext.WithOwnWrites(table, own, ordinals, commons, keys, run.Lower, run.LowerInclusive, run.Upper, run.UpperInclusive);
                    if (descending)
                        keys.Reverse();
                }
                return keys;
            }

            KeyFenceInterval UpTo(SqlValueKey? key) => descending
                ? new(key, lowerInclusive: true, rest.Upper, rest.UpperInclusive, uniquePoint: false)
                : new(rest.Lower, rest.LowerInclusive, key, upperInclusive: true, uniquePoint: false);
        }

        // Whether the walk reads `key` before `other`.
        bool Precedes(SqlValueKey key, SqlValueKey other) => HeapSeekCache.CompareKeys(key, other) is var compared && (descending ? compared > 0 : compared < 0);

        // The keys inside `interval` other sessions' deletes in flight have
        // taken away, each with its row's lock, the first the walk reaches
        // ahead of the rest; null for none.
        List<(SqlValueKey Key, LockResource Lock)>? DeletesInside(KeyFenceInterval interval)
        {
            if (OtherSessionsDeletedRows(table, batch, new(ordinals, commons, interval.Lower, interval.LowerInclusive, interval.Upper, interval.UpperInclusive)) is not { } deleted)
                return null;
            List<(SqlValueKey Key, LockResource Lock)>? inside = null;
            foreach (var (image, resource) in deleted)
            {
                if (!HeapSeekCache.TryComputeEntryKey(image, ordinals, commons, schema, heap, out var key) || !Inside(interval, key))
                    continue;
                // The walk meets the row itself where only its other columns were written.
                if (resource.RowAddress is var (page, slot) && heap.ReadLiveRow(page, slot) is { } live
                    && HeapSeekCache.TryComputeEntryKey(live, ordinals, commons, schema, heap, out var stands) && HeapSeekCache.CompareKeys(stands, key) == 0)
                {
                    continue;
                }
                (inside ??= []).Add((key, resource));
                if (Precedes(key, inside[0].Key))
                    (inside[0], inside[^1]) = (inside[^1], inside[0]);
            }
            return inside;
        }

        // The keys inside `interval` between where the walk stands and
        // `below` (the interval's far end when null), exclusive of both, in
        // ascending order: those that arrived in a gap the walk has fenced,
        // one an open transaction has taken away again since waited out, the
        // keys locked since `letsGoSince` let go of first.
        List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> Arrivals(KeyFenceInterval interval, SqlValueKey? last, bool atBound, SqlValueKey? below, int? letsGoSince)
        {
            SqlValueKey? lower, upper;
            bool lowerInclusive, upperInclusive;
            if (descending)
            {
                (upper, upperInclusive) = atBound ? (interval.Upper, interval.UpperInclusive) : (last, false);
                (lower, lowerInclusive) = below is { } b ? (b, false) : (interval.Lower, interval.LowerInclusive);
            }
            else
            {
                (lower, lowerInclusive) = atBound ? (interval.Lower, interval.LowerInclusive) : (last, false);
                (upper, upperInclusive) = below is { } b ? (b, false) : (interval.Upper, interval.UpperInclusive);
            }
            var found = batch.SettledKeysBetween(table, group, commons, lower, lowerInclusive, upper, upperInclusive, mode, letsGoSince);
            return batch.WithoutOwnWrites(table, found);
        }

        // Pushes arrivals so the one the walk reaches first is on top.
        bool PushArrivals(List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> arrivals)
        {
            for (var a = 0; a < arrivals.Count; a++)
            {
                var (key, rids) = arrivals[descending ? a : arrivals.Count - 1 - a];
                for (var r = rids.Length - 1; r >= 0; r--)
                {
                    if (!seen.Contains(rids[r]))
                        pending.Push((rids[r], key));
                }
            }
            return arrivals.Count != 0 && pending.Count != 0;
        }

        // Puts `current` back under the arrivals read before it.
        bool PushBefore(((int Page, int Slot) Address, SqlValueKey? Key) current, List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> arrivals)
        {
            var depth = pending.Count;
            pending.Push(current);
            _ = seen.Remove(current.Address);
            if (PushArrivals(arrivals) && pending.Count > depth + 1)
                return true;
            _ = pending.Pop();
            _ = seen.Add(current.Address);
            return false;
        }
    }

    /// <summary>
    /// Whether <paramref name="group"/>'s index, a nonclustered one, carries
    /// every column the query reads of <paramref name="source"/>, so that
    /// real's plan reads it alone.
    /// </summary>
    private static bool AnsweredBy(FromSource source, HeapTable table, BatchContext batch, KeyLockGroup group)
    {
        if (group.IsRowGroup || source.ReadColumns is not { } read || RowSecurity.For(batch, table) is { Filter: not null })
            return false;
        var locator = KeyLockGroup.ClusteredOwner(table) switch
        {
            KeyConstraint key => key.FullOrdinals,
            Storage.Index index => index.KeyFullOrdinals,
            _ => [],
        };
        return group.Owner switch
        {
            KeyConstraint key => LeafCovers(table, key.FullOrdinals, [], locator, read),
            Storage.Index index => LeafCovers(table, index.KeyFullOrdinals, index.IncludedColumnOrdinals, locator, read),
            _ => false,
        };
    }

    // Whether `key` lies inside `interval`.
    private static bool Inside(KeyFenceInterval interval, SqlValueKey key)
    {
        if (interval.Lower is { } lower && HeapSeekCache.CompareKeys(key, lower) is var low && (low < 0 || (low == 0 && !interval.LowerInclusive)))
            return false;
        return interval.Upper is not { } upper || (HeapSeekCache.CompareKeys(key, upper) is var high && (high < 0 || (high == 0 && interval.UpperInclusive)));
    }

    // Orders intervals by their lower bound, an open one first.
    private static int CompareLower(KeyFenceInterval x, KeyFenceInterval y) => (x.Lower, y.Lower) switch
    {
        (null, null) => 0,
        (null, _) => -1,
        (_, null) => 1,
        ({ } a, { } b) => HeapSeekCache.CompareKeys(a, b),
    };
}
