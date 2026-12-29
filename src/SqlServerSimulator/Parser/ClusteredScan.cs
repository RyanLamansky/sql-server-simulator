using System.Runtime.CompilerServices;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// The order a scan of a table reads its rows in. Real stores a table with a
/// clustered index in that index's key order and scans it so, so a query with
/// no ORDER BY — and the rows a <c>TOP</c> without one keeps — follows the
/// clustered key rather than the order the rows were written in (probed
/// 2026-09-26 against SQL Server 2025). The heap here keeps write order, so a
/// scan of a clustered table walks the key's ordered view instead; a heap
/// (no clustered index) keeps its own order, as real's allocation-order scan
/// does.
/// </summary>
/// <remarks>
/// A key whose columns are all NOT NULL and ascending — every default PRIMARY
/// KEY — walks the seek cache's ordered view, which holds no NULL keys; any
/// other (a nullable or a descending column) sorts every row's key once per
/// heap generation, NULLs first under an ascending column and last under a
/// descending one, as real's key order puts them.
/// </remarks>
internal static class ClusteredScan
{
    /// <summary>The sorted order of a heap under a clustered key the ordered view can't serve, as of one generation.</summary>
    private sealed class SortedOrder
    {
        public long Generation = -1;
        public int[] Ordinals = [];
        public bool[] Descending = [];
        public List<(int Page, int Slot)>? Order;
    }

    private static readonly ConditionalWeakTable<Heap, SortedOrder> sortedOrders = [];

    /// <summary>Whether the calling thread is reading <paramref name="heap"/> under the lock of its sorted order (see <see cref="RaceSchedule"/>).</summary>
    internal static bool IsHeld(Heap heap) => sortedOrders.TryGetValue(heap, out var order) && Monitor.IsEntered(order);

    /// <summary>
    /// The live row addresses of <paramref name="table"/> in clustered-key
    /// order, or <see langword="null"/> when a scan keeps the heap's order —
    /// no clustered key to follow, or a heap already in its order (a key
    /// assigned in insertion order), which the seek cache tracks so the common
    /// case keeps the sequential scan. The list can name a tombstoned or
    /// repeated address, which the caller skips as
    /// <c>MaterializeWithLockChecks</c> does.
    /// </summary>
    /// <remarks>
    /// <paramref name="keys"/> receives the key of each address at the same
    /// index where the seek cache's ordered view serves the order, and null
    /// where the order is sorted here. With <paramref name="keyed"/> the order
    /// comes back from the ordered view even for a heap already in key order,
    /// for a locking scan that has to follow a key another session deletes and
    /// reinserts beside it. Both lists are shared with every scan of the
    /// table's generation, so a caller copies what it changes.
    /// </remarks>
    public static List<(int Page, int Slot)>? Order(HeapTable table, out List<SqlValueKey>? keys, bool keyed = false)
    {
        keys = null;
        if (ClusteredKey(table) is not var (ordinals, descending))
            return null;
        var schema = table.StoredColumns;
        var commons = new SqlType[ordinals.Length];
        for (var i = 0; i < ordinals.Length; i++)
        {
            if (schema[ordinals[i]].Nullable || descending[i])
                return SortedKeyOrder(table, ordinals, descending, keyed);
            commons[i] = schema[ordinals[i]].Type;
        }
        return HeapSeekCache.For(table.Heap).KeyOrderUnlessHeapOrdered(table.Heap, schema, table.Heap, ordinals, commons, out keys, keyed);
    }

    /// <summary>
    /// The addresses of <paramref name="table"/>'s rows in the order a scan
    /// reads them, in a list that may be shared and isn't to be changed.
    /// </summary>
    /// <remarks>
    /// A heap found in that order is walked for them, and may no longer be in it
    /// by then, so once anything has written it the order is had with the rows.
    /// </remarks>
    public static List<(int Page, int Slot)> Addresses(HeapTable table)
    {
        var heap = table.Heap;
        var generation = Volatile.Read(ref heap.MutationGeneration);
        if (Order(table, out _) is { } ordered)
            return ordered;
        var addresses = new List<(int Page, int Slot)>(heap.RowCount);
        foreach (var (page, slot, _) in heap.EnumerateRowsWithAddress())
            addresses.Add((page, slot));
        return Volatile.Read(ref heap.MutationGeneration) == generation ? addresses : Order(table, out _, keyed: true) ?? addresses;
    }

    private static List<(int Page, int Slot)>? SortedKeyOrder(HeapTable table, int[] ordinals, bool[] descending, bool always)
    {
        var heap = table.Heap;
        var cached = sortedOrders.GetOrCreateValue(heap);
        lock (cached)
        {
            // Read before the walk, so a write landing during it leaves the
            // entry a generation behind and the next scan sorts again.
            // The key is checked too: creating or dropping an index changes it
            // without touching a row.
            var generation = heap.MutationGeneration;
            if (cached.Generation == generation && cached.Ordinals.AsSpan().SequenceEqual(ordinals) && cached.Descending.AsSpan().SequenceEqual(descending) && !(always && cached.Order is null))
                return cached.Order;

            var schema = table.StoredColumns;
            var rows = new List<(SqlValue[] Key, int Page, int Slot)>();
            foreach (var (page, slot, bytes) in heap.EnumerateRowsWithAddress())
            {
                var key = new SqlValue[ordinals.Length];
                for (var i = 0; i < ordinals.Length; i++)
                    key[i] = RowDecoder.DecodeColumn(schema, bytes, ordinals[i], heap);
                rows.Add((key, page, slot));
            }

            // OrderBy is stable, so rows with equal keys keep their heap order.
            var sorted = rows.OrderBy(static row => row.Key, new KeyComparer(descending)).ToList();
            // Overtaken by writers, the walk may have met too few rows to say.
            var inHeapOrder = heap.MutationGeneration == generation;
            for (var i = 0; i < sorted.Count && inHeapOrder; i++)
                inHeapOrder = sorted[i].Page == rows[i].Page && sorted[i].Slot == rows[i].Slot;
            cached.Order = inHeapOrder && !always ? null : sorted.ConvertAll(static row => (row.Page, row.Slot));
            cached.Generation = generation;
            cached.Ordinals = ordinals;
            cached.Descending = descending;
            return cached.Order;
        }
    }

    // NULL sorts below every value, so it leads an ascending column and
    // trails a descending one.
    private sealed class KeyComparer(bool[] descending) : IComparer<SqlValue[]>
    {
        public int Compare(SqlValue[]? x, SqlValue[]? y)
        {
            for (var i = 0; i < x!.Length; i++)
            {
                var c = (x[i].IsNull, y![i].IsNull) switch
                {
                    (true, true) => 0,
                    (true, false) => -1,
                    (false, true) => 1,
                    _ => x[i].CompareTo(y[i]),
                };
                if (c != 0)
                    return descending[i] ? -c : c;
            }
            return 0;
        }
    }

    /// <summary>
    /// The place a seek of <paramref name="table"/> meets a row at: by the
    /// stored columns of <paramref name="indexOrdinals"/>, up to the first with
    /// no stored value, then, <paramref name="thenClustered"/>, by the
    /// clustered key.
    /// </summary>
    internal sealed class SeekPlaces(HeapTable table, int[] indexOrdinals, bool thenClustered)
    {
        private (int[] Ordinals, KeyComparer Comparer)? order;

        private (int[] Ordinals, KeyComparer Comparer) Order => this.order ??= this.Resolve();

        private (int[] Ordinals, KeyComparer Comparer) Resolve()
        {
            var leading = 0;
            while (leading < indexOrdinals.Length && indexOrdinals[leading] >= 0)
                leading++;
            var (clustered, descending) = thenClustered && ClusteredKey(table) is { } key ? key : ([], []);
            return ([.. indexOrdinals.AsSpan(0, leading), .. clustered], new([.. DirectionsOf(table, indexOrdinals).AsSpan(0, leading), .. descending]));
        }

        /// <summary>The columns of <paramref name="image"/> that place it.</summary>
        public SqlValue[] Of(byte[] image) =>
            Array.ConvertAll(this.Order.Ordinals, ordinal => RowDecoder.DecodeColumn(table.StoredColumns, image, ordinal, table.Heap));

        public int Compare(SqlValue[] x, SqlValue[] y) => this.Order.Comparer.Compare(x, y);

        /// <summary>Whether rows of one place stand by their addresses, as on a heap, rather than in the order they came to a clustered key.</summary>
        public readonly bool TiesByAddress = ClusteredKey(table) is null;

        /// <summary>The stored columns that place a row.</summary>
        public int[] Ordinals => this.Order.Ordinals;
    }

    /// <summary>The order a seek reads in, as <see cref="SeekPlaces"/> takes it: a value, since every seek has one and few ask it anything.</summary>
    /// <remarks>
    /// The last <paramref name="unplaced"/> rows of the list were gone when it was
    /// sorted, by a delete that may be undone since. A read that finds its rows by
    /// place leaves them out (<see cref="Placed"/>): the delete, undone or not, has
    /// moved the heap on since the listing, so it comes to them by the place they
    /// had (<c>Selection.SeekRest</c>). One of a snapshot reads the version it sees.
    /// </remarks>
    internal readonly struct SeekOrder(int[] indexOrdinals, bool thenClustered, int unplaced)
    {
        /// <summary>The stored columns of the index's key, or none for a scan's order.</summary>
        public readonly int[] IndexOrdinals = indexOrdinals;

        /// <summary><paramref name="listed"/>, the list sorted so, without the rows that had no place in it.</summary>
        public List<(int Page, int Slot)> Placed(List<(int Page, int Slot)> listed) => unplaced == 0 ? listed : listed[..^unplaced];

        public SeekPlaces PlacesIn(HeapTable table) => new(table, this.IndexOrdinals, thenClustered);

        /// <summary>The locks of the nonclustered index of <paramref name="table"/> whose order this is, or null for the clustered key's or a scan's.</summary>
        public KeyLockGroup? NonclusteredLocks(HeapTable table)
        {
            if (!thenClustered)
                return null;
            foreach (var key in table.KeyConstraints)
            {
                if (key.StorageOrdinals.AsSpan().SequenceEqual(this.IndexOrdinals))
                    return KeyLockGroup.For(table, key);
            }
            foreach (var index in table.Indexes)
            {
                if (index.KeyStorageOrdinals.AsSpan().SequenceEqual(this.IndexOrdinals))
                    return KeyLockGroup.For(table, index);
            }
            return null;
        }
    }

    /// <summary>
    /// Whether the key over <paramref name="indexOrdinals"/> runs down every
    /// column from <paramref name="pinned"/> on, so that a seek's rows are
    /// turned by runs of one key (<see cref="TurnDescending"/>), given their keys.
    /// </summary>
    public static bool TurnsByRuns(HeapTable table, int[] indexOrdinals, int pinned) =>
        pinned < indexOrdinals.Length && Array.IndexOf(indexOrdinals, -1) < 0 && Array.IndexOf(DirectionsOf(table, indexOrdinals), false, pinned) < 0;

    private static bool SharesKey(SqlValueKey x, SqlValueKey y, int columns)
    {
        for (var i = 0; i < columns; i++)
        {
            var (a, b) = (x.ComponentAt(i), y.ComponentAt(i));
            if (a.IsNull != b.IsNull || (!a.IsNull && a.CompareTo(b) != 0))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Which columns the key or index of <paramref name="table"/> over the
    /// stored columns of <paramref name="ordinals"/> runs down: the one whose
    /// own array that is, for one of several over the same columns.
    /// </summary>
    private static bool[] DirectionsOf(HeapTable table, int[] ordinals)
    {
        bool[]? alike = null;
        foreach (var key in table.KeyConstraints)
        {
            var own = ReferenceEquals(key.StorageOrdinals, ordinals);
            if (!own && (alike is not null || !key.StorageOrdinals.AsSpan().SequenceEqual(ordinals)))
                continue;
            alike = new bool[ordinals.Length];
            for (var i = 0; i < alike.Length; i++)
                alike[i] = key.IsDescending(i);
            if (own)
                return alike;
        }
        foreach (var index in table.Indexes)
        {
            var own = ReferenceEquals(index.KeyStorageOrdinals, ordinals);
            if (!own && (alike is not null || !index.KeyStorageOrdinals.AsSpan().SequenceEqual(ordinals)))
                continue;
            alike = new bool[ordinals.Length];
            for (var i = 0; i < alike.Length; i++)
                alike[i] = index.KeyColumns[i].IsDescending;
            if (own)
                return alike;
        }
        return alike ?? new bool[ordinals.Length];
    }

    /// <summary>
    /// Turns a seek's <paramref name="candidates"/>, listed up the key
    /// <paramref name="indexOrdinals"/>, where that runs down some column from
    /// <paramref name="pinned"/> on, the ones before it having one value: real's
    /// seek reads such a key its own way, so <c>DELETE TOP (3) … WHERE id &lt; 1269</c>
    /// over a clustered <c>(id DESC)</c> takes 1268, 1267 and 1266 (probed
    /// 2026-12-26 against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// Given their <paramref name="keys"/> (<see cref="TurnsByRuns"/>), the
    /// rows are taken backwards but for those sharing a key, which stay as
    /// they were; without, or where those stand by more than their addresses,
    /// they are sorted, which reads each. <paramref name="sorted"/> says they
    /// have been, for the clustered key they are located by.
    /// </remarks>
    /// <returns>The order they are in, <paramref name="order"/> where that stands.</returns>
    public static SeekOrder TurnDescending(
        HeapTable table, int[] indexOrdinals, bool thenClustered, int pinned, SeekOrder order, List<(int Page, int Slot)> candidates, List<SqlValueKey>? keys, bool sorted)
    {
        if (sorted || candidates.Count < 2 || pinned == indexOrdinals.Length || Array.IndexOf(DirectionsOf(table, indexOrdinals), true, pinned) < 0)
            return order;
        if (keys?.Count == candidates.Count && keys[0].ComponentCount >= indexOrdinals.Length && (thenClustered || table.Heap.Uniquifiers?.IsEmptyLockFree() != false))
        {
            candidates.Reverse();
            for (var end = keys.Count; end > 0;)
            {
                var start = end - 1;
                while (start > 0 && SharesKey(keys[start - 1], keys[start], indexOrdinals.Length))
                    start--;
                candidates.Reverse(candidates.Count - end, end - start);
                end = start;
            }
            return order;
        }
        return new(indexOrdinals, thenClustered, Sort(table, order, candidates));
    }

    /// <summary>
    /// Puts a seek's <paramref name="candidates"/> over <paramref name="table"/>
    /// in the order real's nonclustered index reads them: by the index's key
    /// <paramref name="indexOrdinals"/>, then by its row locator, which on a
    /// clustered table is the clustered key (probed 2026-10-10 against SQL
    /// Server 2025: <c>WHERE a = 1</c> over <c>ix(a)</c> reads ids 3, 5, 7, 9
    /// however the rows were inserted, and a non-unique clustered key's equal
    /// keys in insertion order).
    /// </summary>
    /// <remarks>
    /// The seek cache lists equal keys by address, which already is that order
    /// for a heap and wherever the heap's addresses follow the clustered key —
    /// the common case of a key assigned in insertion order, which costs one
    /// flag read here once the clustered key's entry is built — so the
    /// candidates are sorted only once the two have drifted apart, or when
    /// the flag would cost more than the sort (see <see cref="HeapFollowsKey"/>).
    /// A key column with no stored value (a non-persisted computed one) ends
    /// the comparison there.
    /// </remarks>
    /// <returns>How many rows, gone since the seek listed them, are left at the end.</returns>
    public static int OrderSeekCandidates(HeapTable table, int[] indexOrdinals, List<(int Page, int Slot)> candidates, out bool sorted)
    {
        sorted = candidates.Count >= 2 && ClusteredKey(table) is var (ordinals, descending) && !HeapFollowsKey(table, ordinals, descending, candidates.Count);
        return sorted ? SortSeekCandidates(table, new(table, indexOrdinals, thenClustered: true), candidates) : 0;
    }

    /// <summary>
    /// Puts a seek's <paramref name="candidates"/> over <paramref name="table"/>
    /// in the order a scan of the table reads them — by the clustered key, or
    /// by address on a heap — for a seek standing in for the scan real's plan
    /// takes instead.
    /// </summary>
    /// <returns>As <see cref="OrderSeekCandidates"/>'s.</returns>
    public static int OrderAsScanned(HeapTable table, List<(int Page, int Slot)> candidates)
    {
        if (candidates.Count < 2)
            return 0;
        if (ClusteredKey(table) is var (ordinals, descending) && !HeapFollowsKey(table, ordinals, descending, candidates.Count))
            return SortSeekCandidates(table, new(table, [], thenClustered: true), candidates);
        candidates.Sort();
        return 0;
    }

    /// <summary>
    /// Sorts a seek's <paramref name="candidates"/> by their places in
    /// <paramref name="order"/>, for a seek whose probes compare in a type that
    /// orders the column otherwise than the index does.
    /// </summary>
    /// <returns>As <see cref="OrderSeekCandidates"/>'s.</returns>
    public static int Sort(HeapTable table, SeekOrder order, List<(int Page, int Slot)> candidates) =>
        candidates.Count >= 2 ? SortSeekCandidates(table, order.PlacesIn(table), candidates) : 0;

    /// <summary>The addresses of the rows of <paramref name="table"/> that <paramref name="finds"/> admits, sorted by their <paramref name="places"/>.</summary>
    public static List<(int Page, int Slot)> InPlace(HeapTable table, SeekPlaces places, Func<byte[], bool> finds)
    {
        var found = new List<(int Page, int Slot)>();
        foreach (var (page, slot, bytes) in table.Heap.EnumerateRowsWithAddress())
        {
            if (finds(bytes))
                found.Add((page, slot));
        }
        var unplaced = SortSeekCandidates(table, places, found);
        found.RemoveRange(found.Count - unplaced, unplaced);
        return found;
    }

    // Below one row in this many, a seek's candidates are sorted by their own
    // keys rather than the clustered key's seek cache entry being built to say
    // whether they need it: the entry costs a pass over every row and is kept
    // for the simulation's life, which after an import or a restore, whose
    // rows no key check has seeked, made a seek of three rows build a
    // 1.2-million-row table's whole entry, about 240 MB. Seeks that keep
    // coming build it all the same, once they have sorted as many rows as the
    // table holds.
    private const int CandidateShareThatBuildsTheEntry = 16;

    // Whether the heap's addresses follow the clustered key, which the seek
    // cache tracks for a key its ordered view serves — every column NOT NULL
    // and ascending — and no other key is taken to. False, so that the caller
    // sorts, for a few candidates when the key's entry isn't built and the
    // sorts so far haven't paid for it.
    private static bool HeapFollowsKey(HeapTable table, int[] ordinals, bool[] descending, int candidates)
    {
        var schema = table.StoredColumns;
        var commons = new SqlType[ordinals.Length];
        for (var i = 0; i < ordinals.Length; i++)
        {
            if (schema[ordinals[i]].Nullable || descending[i])
                return false;
            commons[i] = schema[ordinals[i]].Type;
        }
        var build = candidates >= table.Heap.RowCount / CandidateShareThatBuildsTheEntry;
        return HeapSeekCache.For(table.Heap).HeapInKeyOrder(table.Heap, schema, ordinals, commons, candidates, build);
    }

    // The two seek orders' sort, apart so the comparison's closure is
    // allocated only by a seek whose candidates need it: it was allocated on
    // entry, once per seek of a heap already in key order.
    private static int SortSeekCandidates(HeapTable table, SeekPlaces places, List<(int Page, int Slot)> candidates)
    {
        var heap = table.Heap;
        var rows = new (SqlValue[]? Key, long Uniquifier, (int Page, int Slot) Address)[candidates.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            var address = candidates[i];
            rows[i] = (heap.ReadLiveRow(address.Page, address.Slot) is { } bytes ? places.Of(bytes) : null, heap.UniquifierOf(address), address);
        }

        // A row deleted since the seek listed it sorts last; the materializer
        // skips it. Equal keys fall back to the uniquifier, then the address.
        Array.Sort(rows, (x, y) =>
        {
            if (x.Key is null || y.Key is null)
                return (x.Key is null) == (y.Key is null) ? x.Address.CompareTo(y.Address) : x.Key is null ? 1 : -1;
            var c = places.Compare(x.Key, y.Key);
            if (c == 0)
                c = x.Uniquifier.CompareTo(y.Uniquifier);
            return c != 0 ? c : x.Address.CompareTo(y.Address);
        });
        var unplaced = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            candidates[i] = rows[i].Address;
            if (rows[i].Key is null)
                unplaced++;
        }
        return unplaced;
    }

    /// <summary>
    /// <paramref name="table"/>'s rows in scan order, for a read that takes no
    /// per-row lock (a <c>NOLOCK</c> read, a table variable). Lazy: the order
    /// is taken when an enumeration starts, since a parsed source is
    /// enumerated again by every execution of a cached plan.
    /// </summary>
    /// <remarks>
    /// <paramref name="io"/>, when the executing statement is gathering
    /// <c>STATISTICS IO</c>, counts the scan and the pages it enters, and
    /// <paramref name="addresses"/>, when it reads a row locator, records each
    /// row's address.
    /// <para>
    /// For a statement of <paramref name="batch"/>, when given, that can wait
    /// on its client mid-result: once it has waited while the table changed, a
    /// scan in key order reads on from the key it stopped at as the table
    /// stands then, as the locking scan does (<c>BatchContext.ScanInKeyOrder</c>),
    /// and a row another request of its transaction wrote since it began reads
    /// as the statement found it (probed 2026-10-09 against SQL Server 2025: a
    /// <c>NOLOCK</c> reader suspended mid-result read another session's
    /// update and insert ahead of it, and none of another request's writes in
    /// its own transaction).
    /// </para>
    /// </remarks>
    public static IEnumerable<byte[]> Rows(HeapTable table, IoStatistics? io = null, RowAddressMap? addresses = null, BatchContext? batch = null)
    {
        if (batch is null || !batch.StreamsResultRows)
            return RowsAsOrdered(table, io, addresses);
        return RowsAsTheyStand(table, io, addresses, batch);
    }

    private static IEnumerable<byte[]> RowsAsTheyStand(HeapTable table, IoStatistics? io, RowAddressMap? addresses, BatchContext batch)
    {
        var counts = io?.Touch(table);
        _ = counts?.ScanCount += 1;
        var lastPage = -1;
        var heap = table.Heap;
        var statement = batch.CurrentStatement;
        var suspensions = statement.Suspensions;
        var generation = Volatile.Read(ref heap.MutationGeneration);
        var rowGroup = KeyLockGroup.RowGroupOf(table);
        // Keys come with the order where the ordered view serves it, which a
        // read on from the last key needs.
        var order = Order(table, out var keys);
        if (rowGroup is null || order is null || keys?.Count != order.Count)
            keys = null;
        List<((int Page, int Slot) Address, byte[] Image)>? ownDeletes = null;
        var nextOwnDelete = 0;
        var lastAddress = (-1, -1);
        byte[]? lastRead = null;
        var seen = new HashSet<(int, int)>();
        var ownWrites = new BatchContext.OwnWriteView(batch, table);
        using var heapRows = order is null ? heap.EnumerateRowsWithAddress().GetEnumerator() : null;
        for (var position = 0; ; position++)
        {
            if (statement.Suspensions != suspensions)
            {
                suspensions = statement.Suspensions;
                if (Volatile.Read(ref heap.MutationGeneration) is var now && now != generation)
                {
                    generation = now;
                    if (rowGroup is not null && (order is null ? ServesKeyedOrder(table) : keys is not null))
                    {
                        // What the walk of the heap passed is behind the last
                        // address, and what the order gave is seen.
                        (order, keys) = BatchContext.KeysAhead(
                            table, rowGroup, lastRead is null ? null : rowGroup.ReadKey(lastRead), batch.OwnWritesOf(table),
                            address => address.CompareTo(lastAddress) <= 0 || seen.Contains(address));
                        position = 0;
                    }
                }
                if (order is null)
                {
                    ownDeletes = batch.OwnDeletesPast(table, lastAddress);
                    nextOwnDelete = 0;
                }
            }
            (int Page, int Slot) address;
            byte[]? bytes;
            if (order is not null)
            {
                if (position >= order.Count)
                    yield break;
                address = order[position];
                if (!seen.Add(address))
                    continue;
                bytes = ownWrites.TryRead(batch, table, address, out var found) ? found : heap.ReadLiveRow(address.Page, address.Slot);
            }
            else
            {
                var more = heapRows!.MoveNext();
                var (page, slot, live) = more ? heapRows.Current : (int.MaxValue, int.MaxValue, null!);
                if (ownDeletes is not null)
                {
                    for (; nextOwnDelete < ownDeletes.Count && ownDeletes[nextOwnDelete].Address.CompareTo((page, slot)) < 0; nextOwnDelete++)
                    {
                        var (deleted, image) = ownDeletes[nextOwnDelete];
                        counts?.Enter(deleted.Page, ref lastPage);
                        addresses?.Record(image, deleted.Page, deleted.Slot);
                        lastRead = image;
                        yield return image;
                    }
                }
                if (!more)
                    yield break;
                address = lastAddress = (page, slot);
                bytes = ownWrites.TryRead(batch, table, address, out var found) ? found : live;
            }
            if (bytes is null)
                continue;
            counts?.Enter(address.Page, ref lastPage);
            addresses?.Record(bytes, address.Page, address.Slot);
            lastRead = bytes;
            yield return bytes;
        }
    }

    private static IEnumerable<byte[]> RowsAsOrdered(HeapTable table, IoStatistics? io, RowAddressMap? addresses)
    {
        var counts = io?.Touch(table);
        _ = counts?.ScanCount += 1;
        var lastPage = -1;
        if (Order(table, out _) is not { } order)
        {
            if (counts is null && addresses is null)
            {
                foreach (var bytes in table.Rows)
                    yield return bytes;
                yield break;
            }
            foreach (var (page, slot, bytes) in table.Heap.EnumerateRowsWithAddress())
            {
                counts?.Enter(page, ref lastPage);
                addresses?.Record(bytes, page, slot);
                yield return bytes;
            }
            yield break;
        }
        var heap = table.Heap;
        var seen = new HashSet<(int, int)>();
        foreach (var address in order)
        {
            if (seen.Add(address) && heap.ReadLiveRow(address.Page, address.Slot) is { } bytes)
            {
                counts?.Enter(address.Page, ref lastPage);
                addresses?.Record(bytes, address.Page, address.Slot);
                yield return bytes;
            }
        }
    }

    /// <summary>
    /// <paramref name="table"/>'s rows with their addresses in scan order, for
    /// an UPDATE / DELETE target walk. Lazy, as <see cref="Rows"/> is.
    /// </summary>
    public static IEnumerable<(int PageIndex, int SlotIndex, byte[] Bytes)> RowsWithAddress(HeapTable table, IoStatistics? io = null)
    {
        var counts = io?.Touch(table);
        _ = counts?.ScanCount += 1;
        var lastPage = -1;
        if (Order(table, out _) is not { } order)
        {
            foreach (var row in table.Heap.EnumerateRowsWithAddress())
            {
                counts?.Enter(row.PageIndex, ref lastPage);
                yield return row;
            }
            yield break;
        }
        var heap = table.Heap;
        var seen = new HashSet<(int, int)>();
        foreach (var (page, slot) in order)
        {
            if (seen.Add((page, slot)) && heap.ReadLiveRow(page, slot) is { } bytes)
            {
                counts?.Enter(page, ref lastPage);
                yield return (page, slot, bytes);
            }
        }
    }

    /// <summary>
    /// The clustered key's storage ordinals and column directions, and whether
    /// it is unique, or null for a heap (or a disabled / filtered / columnstore
    /// clustered index, which leaves one). A non-unique key is the one real
    /// completes with a uniquifier.
    /// </summary>
    public static (int[] Ordinals, bool[] Descending, bool Unique)? Key(HeapTable table)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (key.IsClustered)
                return ClusteredKey(table) is var (ordinals, descending) ? (ordinals, descending, true) : null;
        }
        foreach (var index in table.Indexes)
        {
            if (index.IsClustered)
                return ClusteredKey(table) is var (ordinals, descending) ? (ordinals, descending, index.IsUnique) : null;
        }
        return null;
    }

    /// <summary>
    /// Redraws the <see cref="Heap.Uniquifiers"/> entry of the row an UPDATE
    /// rewrites at <paramref name="address"/> when the statement assigns a
    /// column of <paramref name="table"/>'s non-unique clustered key —
    /// <paramref name="assignedColumns"/> are column ordinals — however the
    /// value comes out; real moves such a row as a delete and re-insert.
    /// </summary>
    public static void NoteKeyAssignment(HeapTable table, IReadOnlyList<int> assignedColumns, (int Page, int Slot) address, UndoLog? undoLog)
    {
        if (Key(table) is not ({ } ordinals, _, false))
            return;
        foreach (var column in assignedColumns)
        {
            if (Array.IndexOf(ordinals, table.StorageOrdinals[column]) >= 0)
            {
                table.Heap.Reuniquify(address, undoLog);
                return;
            }
        }
    }

    // The clustered key's storage ordinals and column directions, or null for
    // a heap (or a disabled / filtered clustered index, which leaves one).
    /// <summary>The storage ordinals of <paramref name="table"/>'s clustered key, or null for a scan that keeps the heap's order.</summary>
    public static int[]? KeyOrdinals(HeapTable table) => ClusteredKey(table)?.Ordinals;

    /// <summary>
    /// Whether <paramref name="table"/>'s clustered key order comes from the
    /// seek cache's ordered view, its keys in hand (see <see cref="Order"/>):
    /// every key column NOT NULL and ascending.
    /// </summary>
    public static bool ServesKeyedOrder(HeapTable table)
    {
        if (ClusteredKey(table) is not var (ordinals, descending))
            return false;
        var schema = table.StoredColumns;
        for (var i = 0; i < ordinals.Length; i++)
        {
            if (schema[ordinals[i]].Nullable || descending[i])
                return false;
        }
        return true;
    }

    /// <summary>
    /// Whether a scan of <paramref name="table"/> in its clustered key's order
    /// is already ordered by <paramref name="ordinals"/> ascending: they lead
    /// the key, each of those key columns ascending.
    /// </summary>
    public static bool OrdersAscendingBy(HeapTable table, int[] ordinals)
    {
        if (ClusteredKey(table) is not var (keyOrdinals, descending) || ordinals.Length > keyOrdinals.Length)
            return false;
        for (var i = 0; i < ordinals.Length; i++)
        {
            if (keyOrdinals[i] != ordinals[i] || descending[i])
                return false;
        }
        return true;
    }

    private static (int[] Ordinals, bool[] Descending)? ClusteredKey(HeapTable table)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (!key.IsClustered)
                continue;
            if (key.IsDisabled)
                return null;
            // A non-persisted computed key column has no stored value to
            // order by, so such a scan keeps the heap's order.
            if (Array.IndexOf(key.StorageOrdinals, -1) >= 0)
                return null;
            var descending = new bool[key.StorageOrdinals.Length];
            for (var i = 0; i < descending.Length; i++)
                descending[i] = key.IsDescending(i);
            return (key.StorageOrdinals, descending);
        }
        foreach (var index in table.Indexes)
        {
            if (!index.IsClustered)
                continue;
            // A clustered columnstore index keeps no key order.
            if (index.IsDisabled || index.Filter is not null || index.IsColumnstore)
                return null;
            var ordinals = new int[index.KeyColumns.Length];
            var descending = new bool[ordinals.Length];
            for (var i = 0; i < ordinals.Length; i++)
            {
                ordinals[i] = index.KeyColumns[i].StorageOrdinal;
                descending[i] = index.KeyColumns[i].IsDescending;
                if (ordinals[i] < 0)
                    return null;
            }
            return (ordinals, descending);
        }
        return null;
    }
}
