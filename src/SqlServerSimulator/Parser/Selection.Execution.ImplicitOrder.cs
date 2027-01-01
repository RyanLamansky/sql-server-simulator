using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// The row order a query without ORDER BY returns where real's plan sorts on its
// own: a window's Sequence Project, a sort-fed Stream Aggregate or Distinct Sort,
// and a set operation's dedup. See docs/query.md#row-order-without-order-by
// for the probes each rule rests on and where real's order stops being predictable.
partial class Selection
{
    /// <summary>
    /// The most groups, distinct rows or set-operation rows the implicit order
    /// sorts. Real hashes a large input, whose bucket order nothing reproduces,
    /// so past this count arrival order stands and costs nothing; below it the
    /// sort is cheap next to the read that produced the rows.
    /// </summary>
    private const int ImplicitOrderSortCap = 4096;

    /// <summary>
    /// The key positions, and each one's direction, a sort-based grouping or
    /// DISTINCT over <paramref name="keys"/> leaves its output in, or null where
    /// arrival order already is real's.
    /// <list type="bullet">
    /// <item><description>Over one base table whose keys are all its bare columns,
    /// a set of them that covers a unique key is not aggregated at all, so the
    /// scan's own order stands (null); and a set equal to an index's leading
    /// columns — the clustered one first — comes by that index's columns
    /// (<see cref="IndexOrderOver"/>).</description></item>
    /// <item><description>Otherwise real sorts in the written order, except that a
    /// GROUP BY of exactly two keys that computes an aggregate sorts them the
    /// other way round (probed 2026-09-29 against SQL Server 2025:
    /// <c>SELECT COUNT(*) … GROUP BY a, b</c> sorts by <c>b, a</c>, while three,
    /// four and five keys, a GROUP BY with no aggregate — which real runs as a
    /// DISTINCT — and every DISTINCT keep the written order).</description></item>
    /// </list>
    /// </summary>
    private static (int[] Positions, bool[] Descending)? ImplicitKeyOrder(FromSource[] sources, JoinSpec[] joins, Expression[] keys, bool aggregates)
    {
        var count = keys.Length;
        if (count == 0)
            return null;

        if (sources.Length == 1 && joins.Length == 0 && sources[0] is { BackingTable: { } table, LateralPlan: null } source)
        {
            var ordinals = new int[count];
            var allColumns = true;
            var set = new HashSet<int>();
            for (var i = 0; i < count; i++)
            {
                if (TryIdentifyIndexableColumn(source, Peel(keys[i]), out ordinals[i]))
                    _ = set.Add(ordinals[i]);
                else
                    allColumns = false;
            }

            // Whatever else is among the keys, a unique one tells the rows apart.
            if (CoversUniqueKey(table, set))
                return null;
            if (allColumns && IndexOrderOver(table, set, ordinals, source.ReadColumns) is { } indexOrder)
                return indexOrder;
        }

        var positions = new int[count];
        for (var i = 0; i < count; i++)
            positions[i] = aggregates && count == 2 ? count - 1 - i : i;
        return (positions, new bool[count]);
    }

    /// <summary>
    /// The order real sorts the groups of a query with an ORDER BY in: where
    /// that names only grouping keys, by them and then by the other keys as
    /// written, which leaves nothing for a sort to do
    /// (<paramref name="satisfies"/>); <see cref="ImplicitKeyOrder"/>'s
    /// otherwise, for the ORDER BY to sort (probed 2026-12-26 against SQL
    /// Server 2025).
    /// </summary>
    private static (int[] Positions, bool[] Descending)? GroupSortOrder(
        FromSource[] sources, JoinSpec[] joins, Expression[] grouping, List<OrderBySpec> orderBy, List<Expression> expressions, string[] outputColumnNames, bool aggregates, out bool satisfies)
    {
        satisfies = false;
        var implicitOrder = ImplicitKeyOrder(sources, joins, grouping, aggregates);
        if (orderBy.Count == 0 || grouping.Length == 0)
            return implicitOrder;

        var keys = Array.ConvertAll(grouping, key => GroupingKey(sources, Peel(key)));
        var projected = OrderKeyProjectionColumns(orderBy, outputColumnNames);
        var positions = new List<int>(grouping.Length);
        var descending = new List<bool>(grouping.Length);
        for (var i = 0; i < orderBy.Count; i++)
        {
            var term = projected[i] >= 0 ? expressions[projected[i]] : orderBy[i].Expr!;
            var position = Array.IndexOf(keys, GroupingKey(sources, Peel(term)));
            if (position < 0)
                return implicitOrder;
            if (!positions.Contains(position))
            {
                positions.Add(position);
                descending.Add(orderBy[i].Descending);
            }
        }
        for (var i = 0; i < grouping.Length; i++)
        {
            if (!positions.Contains(i))
            {
                positions.Add(i);
                descending.Add(false);
            }
        }
        satisfies = true;
        return ([.. positions], [.. descending]);
    }

    /// <summary>
    /// The index of <paramref name="source"/> real feeds an aggregate from that
    /// takes its rows by <paramref name="groups"/> of the
    /// <paramref name="grouping"/> and then <paramref name="within"/> each,
    /// forward (1) or backward (-1); 0 for a sort.
    /// </summary>
    private static (ScannedIndex? Index, int Direction) IndexInOrder(FromSource source, Expression[] grouping, (int[] Positions, bool[] Descending)? groups, IReadOnlyList<OrderBySpec>? within)
    {
        if (source is not { BackingTable: { } table, LateralPlan: null })
            return default;
        var columns = new List<int>();
        var descending = new List<bool>();
        if (groups is var (positions, directions))
        {
            for (var i = 0; i < positions.Length; i++)
            {
                if (!TryIdentifyIndexableColumn(source, Peel(grouping[positions[i]]), out var ordinal))
                    return default;
                columns.Add(ordinal);
                descending.Add(directions[i]);
            }
        }
        foreach (var spec in within ?? [])
        {
            if (spec.Expr is not { } term || !TryIdentifyIndexableColumn(source, Peel(term), out var ordinal))
                return default;
            columns.Add(ordinal);
            descending.Add(spec.Descending);
        }
        return columns.Count == 0 ? default : IndexInOrder(table, source.ReadColumns, [.. columns], descending, table.Heap.RowCount);
    }

    /// <summary>
    /// The index of <paramref name="source"/> real reads for
    /// <paramref name="sort"/>'s order, forward (1) or backward (-1), its rows of
    /// equal keys then as they stand in it or the reverse; 0 for a sort.
    /// </summary>
    private static (ScannedIndex? Index, int Direction) IndexInOrder(FromSource source, List<WindowExpression> windows, List<WindowSortEntry> sort)
    {
        if (source is not { BackingTable: { } table, LateralPlan: null })
            return default;
        var columns = new int[sort.Count];
        for (var i = 0; i < columns.Length; i++)
        {
            var window = windows[sort[i].Window];
            var term = sort[i].IsPartition ? window.PartitionBy[sort[i].Slot] : window.OrderBy[sort[i].Slot].Expr!;
            if (!TryIdentifyIndexableColumn(source, Peel(term), out columns[i]))
                return default;
        }
        return IndexInOrder(table, source.ReadColumns, columns, sort.ConvertAll(static entry => entry.Descending), table.Heap.RowCount);
    }

    /// <summary>
    /// Whether real reads an index leading with <paramref name="columns"/> in
    /// their order, forward (1) or backward (-1), for <paramref name="rows"/> of
    /// them, rather than sort the table (0): one that holds every column in
    /// <paramref name="read"/> always, and another where looking the rows up is
    /// the cheaper (<see cref="LooksUpRatherThanSorts"/>).
    /// </summary>
    private static int DirectionOfIndex(HeapTable table, bool[]? read, int[] columns, List<bool> descending, long rows) => IndexInOrder(table, read, columns, descending, rows).Direction;

    /// <summary>
    /// The index <see cref="DirectionOfIndex(HeapTable, bool[], int[], List{bool}, long)"/>
    /// speaks of, of those that hold every column the one of fewest pages, and
    /// its direction; no index where it has one with no stored key to go by.
    /// </summary>
    private static (ScannedIndex? Index, int Direction) IndexInOrder(HeapTable table, bool[]? read, int[] columns, List<bool> descending, long rows)
    {
        (ScannedIndex? Index, int Direction) found = default;
        var fewest = long.MaxValue;
        var locator = LocatorOf(table);
        // What a nonclustered index's rows of one key are ordered by, unless a
        // unique key leaves it none to order.
        var clustered = ClusteredScan.Key(table);
        bool? looksUp = null;
        foreach (var entry in table.IndexIdentities())
        {
            int[] key, full, included;
            Func<int, bool> isDescending;
            var continues = entry.Type != 1 && entry.Index is { IsUnique: false };
            if (entry.Constraint is { IsDisabled: false } constraint)
                (key, full, included, isDescending) = (constraint.StorageOrdinals, constraint.FullOrdinals, [], constraint.IsDescending);
            else if (entry.Index is { IsDisabled: false, Filter: null, IsColumnstore: false } index)
                (key, full, included, isDescending) = (index.KeyStorageOrdinals, index.KeyFullOrdinals, index.IncludedColumnOrdinals, i => index.KeyColumns[i].IsDescending);
            else
                continue;
            if (Direction(key, isDescending, continues) is not (not 0 and var direction))
                continue;
            if (entry.Type == 1 || LeafCovers(table, full, included, locator, read))
            {
                var rowsPerPage = entry.Type == 1 ? 1 : RowsPerPage(table, full, included, locator);
                if (table.Heap.RowCount / rowsPerPage is var pages && pages <= fewest)
                    (found, fewest) = ((ScannedIndex.Of(table, key, isDescending, entry.Type == 1 ? 0 : rowsPerPage), direction), pages);
            }
            else if (found.Direction == 0 && (looksUp ??= LooksUpRatherThanSorts(table, rows)))
            {
                found = (ScannedIndex.Of(table, key, isDescending, 0), direction);
            }
        }
        return found;

        int Direction(int[] key, Func<int, bool> isDescending, bool continues)
        {
            var direction = 0;
            var carried = 0;
            for (var i = 0; i < columns.Length; i++)
            {
                bool runsDown;
                if (i < key.Length)
                {
                    if (key[i] != columns[i])
                        return 0;
                    runsDown = isDescending(i);
                }
                else
                {
                    if (!continues || clustered is not var (ordinals, directions, _))
                        return 0;
                    while (carried < ordinals.Length && Array.IndexOf(key, ordinals[carried]) >= 0)
                        carried++;
                    if (carried >= ordinals.Length || ordinals[carried] != columns[i])
                        return 0;
                    runsDown = directions[carried++];
                }
                var step = descending[i] == runsDown ? 1 : -1;
                if (direction == -step)
                    return 0;
                direction = step;
            }
            return direction;
        }
    }

    /// <summary>
    /// Whether real expects less of looking up <paramref name="rows"/> rows of
    /// <paramref name="table"/> one by one than of reading it whole and sorting,
    /// by its costs of a page read out of order and in order, of a lookup and of
    /// a sort: up to 54 rows of a table of one page, 38 of one of two
    /// (measured 2026-12-26 against SQL Server 2025, over tables of 5 to 3,000
    /// rows).
    /// </summary>
    private static bool LooksUpRatherThanSorts(HeapTable table, long rows)
    {
        double count = table.Heap.RowCount;
        double pages = Math.Max(table.Heap.Pages.Count, 1);
        var pagesMet = pages * (1 - Math.Pow(1 - (1 / pages), rows));
        var lookups = (rows * 0.0001623) + (Math.Max(pagesMet, 1) * 0.003125);
        var sort = 0.0113613 + (count * Math.Log(count + 1) * 0.000001);
        return lookups < sort + 0.0000785 + (count * 0.0000011) + ((pages - 1) * 0.00074);
    }

    private static bool CoversUniqueKey(HeapTable table, HashSet<int> columns)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (columns.IsSupersetOf(key.StorageOrdinals))
                return true;
        }
        foreach (var index in table.Indexes)
        {
            if (index is { IsUnique: true, Filter: null, IsDisabled: false, IsColumnstore: false } && columns.IsSupersetOf(index.KeyStorageOrdinals))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Whether a <c>DISTINCT</c> has nothing to do, its select list naming a
    /// unique key of the one table it reads: real then drops it, and an ORDER BY
    /// sorts as it would without.
    /// </summary>
    private static bool IsDistinctAlready(FromSource[] sources, JoinSpec[] joins, List<Expression> expressions)
    {
        if (sources.Length != 1 || joins.Length != 0 || sources[0] is not { BackingTable: { } table, LateralPlan: null } source)
            return false;
        var columns = new HashSet<int>();
        foreach (var expression in expressions)
        {
            if (TryIdentifyIndexableColumn(source, Peel(expression), out var ordinal))
                _ = columns.Add(ordinal);
        }
        return CoversUniqueKey(table, columns);
    }

    /// <summary>
    /// The first index whose leading key columns are exactly <paramref name="set"/>
    /// — the clustered one, then those that hold every column of
    /// <paramref name="read"/> — as positions into <paramref name="ordinals"/> in
    /// that index's key order, each ascending: real reads one that runs down
    /// them backward, and sorts for one that runs both ways (probed 2026-12-26
    /// against SQL Server 2025). Null when no index leads with the set.
    /// </summary>
    private static (int[] Positions, bool[] Descending)? IndexOrderOver(HeapTable table, HashSet<int> set, int[] ordinals, bool[]? read)
    {
        (int[] Positions, bool[] Descending)? Match(int[] keyOrdinals, Func<int, bool> descending)
        {
            if (keyOrdinals.Length < set.Count)
                return null;
            var positions = new int[set.Count];
            for (var i = 0; i < set.Count; i++)
            {
                if (!set.Contains(keyOrdinals[i]) || descending(i) != descending(0))
                    return null;
                positions[i] = Array.IndexOf(ordinals, keyOrdinals[i]);
            }
            return (positions, new bool[set.Count]);
        }

        var locator = LocatorOf(table);
        for (var pass = 0; pass < 2; pass++)
        {
            var clustered = pass == 0;
            foreach (var key in table.KeyConstraints)
            {
                if (key.IsClustered == clustered && Match(key.StorageOrdinals, key.IsDescending) is { } found && (clustered || LeafCovers(table, key.FullOrdinals, [], locator, read)))
                    return found;
            }
            foreach (var index in table.Indexes)
            {
                if (index.IsClustered == clustered && index is { Filter: null, IsDisabled: false, IsColumnstore: false }
                    && Match(index.KeyStorageOrdinals, i => index.KeyColumns[i].IsDescending) is { } found && (clustered || LeafCovers(table, index.KeyFullOrdinals, index.IncludedColumnOrdinals, locator, read)))
                {
                    return found;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// The order real emits a query's groups in when it has several grouping
    /// sets — <c>ROLLUP</c>, <c>CUBE</c> or <c>GROUPING SETS</c> — as a
    /// concatenation of rollup chains, each a sort feeding one Stream Aggregate
    /// (probed 2026-10-06 against SQL Server 2025, every shape below stable
    /// across data distributions, a clustered key and 3,000 rows):
    /// <list type="bullet">
    /// <item><description>Each grouping column takes a bit by its first
    /// appearance across the sets, the first the lowest, so a set is a
    /// mask.</description></item>
    /// <item><description>The sets are taken by mask, highest first, and each
    /// joins the first chain whose smallest set strictly contains it, else
    /// starts a chain of its own — so a repeated set runs again in a chain of
    /// its own. The chains emit in the order they started.</description></item>
    /// <item><description>A chain of several sets sorts by its smallest set's
    /// columns and then each larger set's added ones, by bit within a step, and
    /// emits each subtotal after the groups it totals. A chain of one set sorts
    /// as a lone GROUP BY over those columns in bit order does (see
    /// <see cref="ImplicitKeyOrder"/>), so two keys under an aggregate sort the
    /// other way round and a set covering a unique key keeps the scan's
    /// order.</description></item>
    /// </list>
    /// So <c>CUBE(a, b)</c> emits <c>(a, b)</c> by <c>b, a</c> with each
    /// <c>(b)</c> subtotal and the grand total, then <c>(a)</c>; and
    /// <c>GROUPING SETS ((a), (b))</c> emits <c>(b)</c> first.
    /// </summary>
    private sealed class GroupingSetsOrder
    {
        /// <summary>Per grouping set, the chain it runs in.</summary>
        private readonly int[] chainOfSet;

        /// <summary>
        /// Per grouping set, per sort key of its chain, the set's own key
        /// position holding that key, or -1 where the set grouped it away.
        /// </summary>
        private readonly int[][] keyPositions;

        /// <summary>Per chain, each sort key's direction; null where the scan's order stands.</summary>
        private readonly bool[]?[] descending;

        private GroupingSetsOrder(int[] chainOfSet, int[][] keyPositions, bool[]?[] descending)
        {
            this.chainOfSet = chainOfSet;
            this.keyPositions = keyPositions;
            this.descending = descending;
        }

        /// <summary>
        /// The chains <paramref name="sets"/> run as, or null past the 64
        /// distinct grouping columns a mask holds.
        /// </summary>
        public static GroupingSetsOrder? Of(FromSource[] sources, JoinSpec[] joins, List<Expression[]> sets, bool aggregates)
        {
            var keys = new List<ShapeKey>();
            var firstSpelling = new List<Expression>();
            var setKeys = new int[sets.Count][];
            var masks = new ulong[sets.Count];
            for (var s = 0; s < sets.Count; s++)
            {
                setKeys[s] = new int[sets[s].Length];
                for (var i = 0; i < sets[s].Length; i++)
                {
                    var key = GroupingKey(sources, Peel(sets[s][i]));
                    var index = keys.IndexOf(key);
                    if (index < 0)
                    {
                        if (keys.Count == 64)
                            return null;
                        index = keys.Count;
                        keys.Add(key);
                        firstSpelling.Add(sets[s][i]);
                    }
                    setKeys[s][i] = index;
                    masks[s] |= 1UL << index;
                }
            }

            var byMask = new int[sets.Count];
            for (var s = 0; s < byMask.Length; s++)
                byMask[s] = s;
            Array.Sort(byMask, (x, y) => masks[x] != masks[y] ? masks[y].CompareTo(masks[x]) : x.CompareTo(y));

            var chains = new List<List<int>>();
            foreach (var s in byMask)
            {
                var chain = chains.Find(candidate => masks[candidate[^1]] != masks[s] && (masks[s] & ~masks[candidate[^1]]) == 0);
                if (chain is null)
                    chains.Add([s]);
                else
                    chain.Add(s);
            }

            var chainOfSet = new int[sets.Count];
            var chainKeys = new int[chains.Count][];
            var descending = new bool[]?[chains.Count];
            for (var c = 0; c < chains.Count; c++)
            {
                var chain = chains[c];
                foreach (var s in chain)
                    chainOfSet[s] = c;

                var order = new List<int>();
                for (var level = chain.Count - 1; level >= 0; level--)
                {
                    for (var bit = 0; bit < keys.Count; bit++)
                    {
                        if ((masks[chain[level]] & (1UL << bit)) != 0 && !order.Contains(bit))
                            order.Add(bit);
                    }
                }

                if (chain.Count > 1)
                {
                    chainKeys[c] = [.. order];
                    descending[c] = new bool[order.Count];
                }
                else if (ImplicitKeyOrder(sources, joins, [.. order.Select(bit => firstSpelling[bit])], aggregates) is var (positions, directions))
                {
                    chainKeys[c] = Array.ConvertAll(positions, position => order[position]);
                    descending[c] = directions;
                }
                else
                {
                    chainKeys[c] = [];
                }
            }

            var keyPositions = new int[sets.Count][];
            for (var s = 0; s < sets.Count; s++)
                keyPositions[s] = Array.ConvertAll(chainKeys[chainOfSet[s]], bit => Array.IndexOf(setKeys[s], bit));
            return new(chainOfSet, keyPositions, descending);
        }

        /// <summary>
        /// A group's sort entry: its set's index, its arrival, then its key tuple.
        /// </summary>
        public static SqlValue[] Entry(int set, int arrival, SqlValue[] keys) =>
            [SqlValue.FromInt32(set), SqlValue.FromInt32(arrival), .. keys];

        /// <summary>
        /// Compares two <see cref="Entry"/>s by their sets' chains, then within
        /// a chain by its sort keys — a group whose set grouped a key away after
        /// every group that kept it — and then by arrival.
        /// </summary>
        public int Compare(SqlValue[] x, SqlValue[] y)
        {
            var (setX, setY) = (x[0].AsInt32, y[0].AsInt32);
            var chain = chainOfSet[setX];
            var c = chain.CompareTo(chainOfSet[setY]);
            if (c != 0)
                return c;
            if (descending[chain] is { } directions)
            {
                var positionsX = keyPositions[setX];
                var positionsY = keyPositions[setY];
                for (var i = 0; i < directions.Length; i++)
                {
                    var (a, b) = (positionsX[i], positionsY[i]);
                    if (a >= 0 && b >= 0)
                    {
                        c = CompareSortValues(x[a + 2], y[b + 2]);
                        if (directions[i])
                            c = -c;
                    }
                    else
                    {
                        c = (a >= 0 ? 0 : 1) - (b >= 0 ? 0 : 1);
                    }
                    if (c != 0)
                        return c;
                }
            }
            return x[1].AsInt32.CompareTo(y[1].AsInt32);
        }
    }

    /// <summary>
    /// Compares two groups' key tuples at <paramref name="positions"/>. A tuple
    /// shorter than a position sorts after every tuple that kept it.
    /// </summary>
    private static int CompareGroupKeys(SqlValue[] a, SqlValue[] b, int[] positions, bool[] descending)
    {
        for (var i = 0; i < positions.Length; i++)
        {
            var p = positions[i];
            int c;
            if (p < a.Length && p < b.Length)
            {
                c = CompareSortValues(a[p], b[p]);
                if (descending[i])
                    c = -c;
            }
            else
            {
                c = (p < a.Length ? 0 : 1) - (p < b.Length ? 0 : 1);
            }
            if (c != 0)
                return c;
        }
        return 0;
    }

    /// <summary>
    /// Sorts distinct projected rows into the order real's Distinct Sort leaves
    /// them in, when they are few enough to be worth it (see
    /// <see cref="ImplicitOrderSortCap"/>) and arrival order isn't already
    /// real's.
    /// </summary>
    private static void SortDistinctRows<T>(List<T> rows, Func<T, SqlValue[]> projected, FromSource[] sources, JoinSpec[] joins, List<Expression> expressions)
    {
        if (rows.Count < 2 || rows.Count > ImplicitOrderSortCap
            || ImplicitKeyOrder(sources, joins, [.. expressions], aggregates: false) is not var (positions, descending))
        {
            return;
        }
        rows.Sort((a, b) => CompareGroupKeys(projected(a), projected(b), positions, descending));
    }

    /// <summary>
    /// Compares two distinct rows of a query with an ORDER BY, which real sorts
    /// once for both: by the ORDER BY's keys, then by the select list's columns
    /// in their order (probed 2026-12-26 against SQL Server 2025).
    /// </summary>
    private static int CompareDistinctRows(SqlValue[] a, SqlValue[] aKeys, SqlValue[] b, SqlValue[] bKeys, List<OrderBySpec> orderBy)
    {
        var c = SortOrderKeys(aKeys, bKeys, orderBy);
        for (var i = 0; c == 0 && i < a.Length; i++)
            c = CompareSortValues(a[i], b[i]);
        return c;
    }

    /// <summary>
    /// One sort a window evaluation pass puts its rows in: the partition keys
    /// (any order of them partitions alike) followed by the ordering keys.
    /// Each entry names where its per-row value lives in the window key buffer.
    /// </summary>
    private readonly struct WindowSortEntry(ShapeKey key, int window, int slot, bool isPartition, bool descending)
    {
        public readonly ShapeKey Key = key;
        public readonly int Window = window;
        public readonly int Slot = slot;
        public readonly bool IsPartition = isPartition;
        public readonly bool Descending = descending;
    }

    /// <summary>Compares two rows by a window sort's keys, and by a <c>Pref</c> collation's preference once they all tie.</summary>
    private readonly struct WindowSortOrder(List<WindowSortEntry> sort, List<(SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[]> perWindowKeys) : IComparer<int>
    {
        public int Compare(int x, int y)
        {
            foreach (var entry in sort)
            {
                var c = CompareSortValues(this.KeyOf(x, entry), this.KeyOf(y, entry));
                if (c != 0)
                    return entry.Descending ? -c : c;
            }
            foreach (var entry in sort)
            {
                var c = this.KeyOf(x, entry).PreferenceCompareTo(this.KeyOf(y, entry));
                if (c != 0)
                    return entry.Descending ? -c : c;
            }
            return 0;
        }

        private SqlValue KeyOf(int row, WindowSortEntry entry)
        {
            var (partitionKeys, orderKeys) = perWindowKeys[row][entry.Window];
            return entry.IsPartition ? partitionKeys[entry.Slot] : orderKeys[entry.Slot];
        }
    }

    /// <summary>
    /// The orders the sorts of a windowed query leave its rows in, each a
    /// permutation of the row indices, or null for the order they arrived in.
    /// </summary>
    private sealed class WindowOrders(int[]?[]? ofWindow, int[]? emitted)
    {
        /// <summary>The order each window reads its rows in, by its place in the query, or null where <see cref="RunSort.MaxRows"/> leaves it to the window.</summary>
        public readonly int[]?[]? OfWindow = ofWindow;

        /// <summary>The order the rows leave the last sort in.</summary>
        public readonly int[]? Emitted = emitted;
    }

    // Whether rows in `sort`'s order are in `requirement`'s: its partition
    // keys, in any order, lead, and its ordering keys follow.
    private static bool Satisfies(List<WindowSortEntry> sort, List<WindowSortEntry> requirement)
    {
        if (sort.Count < requirement.Count)
            return false;
        var partitionCount = requirement.FindIndex(static entry => !entry.IsPartition);
        if (partitionCount < 0)
            partitionCount = requirement.Count;
        for (var i = 0; i < requirement.Count; i++)
        {
            var entry = requirement[i];
            if (i < partitionCount)
            {
                var key = sort[i].Key;
                if (!requirement.Exists(candidate => candidate.IsPartition && candidate.Key.Equals(key)))
                    return false;
            }
            else if (!sort[i].Key.Equals(entry.Key) || sort[i].Descending != entry.Descending)
            {
                return false;
            }
        }
        return true;
    }

    // The sorts the windows take, each with the ones it serves, and which each
    // window goes by, -1 for none.
    private static (List<(List<WindowSortEntry> Sort, List<List<WindowSortEntry>> Served)> Sorts, int[] OfWindow) WindowSorts(FromSource[] sources, List<WindowExpression> windows)
    {
        var sorts = new List<(List<WindowSortEntry> Sort, List<List<WindowSortEntry>> Served)>();
        var sortOfWindow = new int[windows.Count];
        for (var w = 0; w < windows.Count; w++)
        {
            var window = windows[w];
            var own = new List<WindowSortEntry>(window.PartitionBy.Length + window.OrderBy.Length);
            for (var p = 0; p < window.PartitionBy.Length; p++)
            {
                var key = GroupingKey(sources, Peel(window.PartitionBy[p]));
                if (!own.Exists(entry => entry.Key.Equals(key)))
                    own.Add(new(key, w, p, isPartition: true, descending: false));
            }
            for (var o = 0; o < window.OrderBy.Length; o++)
            {
                if (window.OrderBy[o].Expr is { } expr)
                    own.Add(new(GroupingKey(sources, Peel(expr)), w, o, isPartition: false, window.OrderBy[o].Descending));
            }
            sortOfWindow[w] = -1;
            if (own.Count == 0)
                continue;

            var placed = false;
            for (var s = 0; s < sorts.Count && !placed; s++)
            {
                var (sort, served) = sorts[s];
                if (Satisfies(sort, own))
                {
                    served.Add(own);
                    placed = true;
                }
                else if (served.TrueForAll(requirement => Satisfies(own, requirement)))
                {
                    served.Add(own);
                    sorts[s] = (own, served);
                    placed = true;
                }
                if (placed)
                    sortOfWindow[w] = s;
            }
            if (!placed)
            {
                sortOfWindow[w] = sorts.Count;
                sorts.Add((own, [own]));
            }
        }
        return (sorts, sortOfWindow);
    }

    /// <summary>
    /// The one table the windows read whole, in the order of the index real
    /// reads for the first of their sorts, or else scans.
    /// </summary>
    private static FromSource InWindowedIndexOrder(FromSource[] sources, List<WindowExpression> windows, List<BooleanExpression> excluders, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver) =>
        InScannedIndexOrder(sources[0], excluders, batch, outerResolver,
            excluders.Count == 0 && WindowSorts(sources, windows).Sorts is [var (sort, _), ..] ? IndexInOrder(sources[0], windows, sort).Index : null);

    /// <summary>
    /// What the windows of a query sort its rows into, for the numbers they
    /// give and the order a query without ORDER BY emits.
    /// <para>
    /// Real evaluates windows in written order, one Sort + Segment per distinct
    /// requirement: a window whose partition-then-order keys an earlier sort
    /// already satisfies joins that sort, one whose own sort satisfies every
    /// window an earlier sort serves replaces it, and any other starts a new
    /// sort. An <c>OVER ()</c> sorts nothing. The rows leave in the last
    /// sort's order (probed 2026-09-29 against SQL Server 2025:
    /// <c>ROW_NUMBER() OVER (ORDER BY x), RANK() OVER (ORDER BY s DESC),
    /// SUM(x) OVER (ORDER BY x)</c> sorts by <c>x</c>, then by <c>s DESC</c>,
    /// and returns rows by <c>s DESC</c>).
    /// </para>
    /// <para>
    /// Each sort reads the rows as the one before left them, and orders the
    /// ones it ties as <see cref="RunSort"/> does; past
    /// <see cref="RunSort.MaxRows"/> rows ties fall back to the earlier sorts
    /// and then to arrival. The first sort is no sort where the query
    /// (<paramref name="readsTableWhole"/>) reads its one table through an index
    /// in that order: the ones it ties then follow the table's own order.
    /// </para>
    /// </summary>
    private static WindowOrders? SortForWindows(FromSource[] sources, List<WindowExpression> windows, List<(SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[]> perWindowKeys, int rowCount, bool readsTableWhole, bool emits)
    {
        // Past what a sort of real's takes whole only the order the rows leave in is left to find.
        if (rowCount < 2 || (rowCount > RunSort.MaxRows && !emits))
            return null;

        var (sorts, sortOfWindow) = WindowSorts(sources, windows);
        if (sorts.Count == 0)
            return null;

        if (rowCount <= RunSort.MaxRows)
        {
            var orders = new int[]?[sorts.Count];
            var order = new int[rowCount];
            for (var i = 0; i < rowCount; i++)
                order[i] = i;
            for (var s = 0; s < sorts.Count; s++)
            {
                var keyOrder = new WindowSortOrder(sorts[s].Sort, perWindowKeys);
                if (s == 0 && readsTableWhole && IndexInOrder(sources[0], windows, sorts[0].Sort).Direction is not 0 and var direction)
                    Array.Sort(order, (a, b) => keyOrder.Compare(a, b) is not 0 and var c ? c : direction * a.CompareTo(b));
                else
                    RunSort.Sort(order.AsSpan(), keyOrder);
                orders[s] = (int[])order.Clone();
            }
            return new(Array.ConvertAll(sortOfWindow, sort => sort < 0 ? null : orders[sort]), order);
        }

        // Each row's keys in the order the comparison reads them — the last
        // sort's first — laid out side by side in one array, so a comparison
        // reads two runs of it rather than walking the sorts and every row's
        // per-window buffers, which was most of a large sort's cost.
        var width = 0;
        foreach (var (sort, _) in sorts)
            width += sort.Count;
        var descendingAt = new bool[width];
        var keys = new SqlValue[rowCount * width];
        var column = 0;
        for (var s = sorts.Count - 1; s >= 0; s--)
        {
            foreach (var entry in sorts[s].Sort)
            {
                descendingAt[column] = entry.Descending;
                for (var row = 0; row < rowCount; row++)
                {
                    var (partitionKeys, orderKeys) = perWindowKeys[row][entry.Window];
                    keys[(row * width) + column] = entry.IsPartition ? partitionKeys[entry.Slot] : orderKeys[entry.Slot];
                }
                column++;
            }
        }

        int Compare(int a, int b)
        {
            var (left, right) = (a * width, b * width);
            for (var i = 0; i < width; i++)
            {
                var c = CompareSortValues(keys[left + i], keys[right + i]);
                if (c != 0)
                    return descendingAt[i] ? -c : c;
            }
            return a.CompareTo(b);
        }

        // An index or an earlier operator often hands the rows over already in
        // this order; checking costs one pass where the sort would cost log n.
        var ordered = true;
        for (var i = 1; i < rowCount && ordered; i++)
            ordered = Compare(i - 1, i) < 0;
        if (ordered)
            return null;

        var permutation = new int[rowCount];
        for (var i = 0; i < rowCount; i++)
            permutation[i] = i;
        Array.Sort(permutation, Compare);
        return new(null, permutation);
    }
}
