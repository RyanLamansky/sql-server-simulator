using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// One of a table's indexes as a scan reads it: by its key's stored columns
    /// and then, among rows sharing one, by the clustered key's, each up or down
    /// as its index has it. A row of a heap is located by its address, which
    /// tells any rows left tied apart.
    /// </summary>
    private sealed class ScannedIndex(int[] key, int[] ordinals, SqlType[] commons, bool[] directions, int rowsPerPage)
    {
        /// <summary>The stored columns of the index's own key.</summary>
        public readonly int[] Key = key;
        public readonly int[] Ordinals = ordinals;
        public readonly SqlType[] Commons = commons;
        public readonly bool[] Directions = directions;

        /// <summary>How many rows a page of the index holds, or 0 where the scan looks each up in the table.</summary>
        public readonly int RowsPerPage = rowsPerPage;

        /// <summary>The index over <paramref name="key"/>, or null where a column of it has no stored value to go by.</summary>
        public static ScannedIndex? Of(HeapTable table, int[] key, Func<int, bool> isDescending, int rowsPerPage)
        {
            if (key.Length == 0 || Array.Exists(key, static ordinal => ordinal < 0))
                return null;
            var ordinals = new List<int>(key);
            var directions = new List<bool>(key.Length);
            for (var i = 0; i < key.Length; i++)
                directions.Add(isDescending(i));
            if (ClusteredScan.Key(table) is var (locator, down, _))
            {
                for (var i = 0; i < locator.Length; i++)
                {
                    if (!ordinals.Contains(locator[i]))
                    {
                        ordinals.Add(locator[i]);
                        directions.Add(down[i]);
                    }
                }
            }
            return new(key, [.. ordinals], [.. ordinals.Select(ordinal => table.StoredColumns[ordinal].Type)], [.. directions], rowsPerPage);
        }
    }

    /// <summary>
    /// The source a query that no seek narrows reads, in the order of the index
    /// real scans for it: the one its hint names, <paramref name="ordering"/>
    /// (read <paramref name="backward"/>) where real reads that for the order the query asks for, or else one that
    /// holds every column the query reads (<see cref="CoveringIndex"/>). The
    /// source itself where real scans the table, or where that has more than
    /// <see cref="RunSort.MaxRows"/> rows.
    /// </summary>
    /// <remarks>
    /// The order shows in what a <c>SELECT</c> without an ORDER BY returns, in
    /// the rows its <c>TOP</c> keeps and in how a sort of them leaves ties.
    /// </remarks>
    private static FromSource InScannedIndexOrder(FromSource source, List<BooleanExpression> excluders, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, ScannedIndex? ordering = null, bool backward = false)
    {
        if (!HasIndexToScan(source) || !MayScanIndex(source, batch, out var table, out var plan))
            return source;
        var conjuncts = ConjunctsOf(excluders);
        ScannedIndex? index;
        if (NamesIndex(source, out var hints))
            (index, backward) = (HintedIndex(table, hints, source.ReadColumns, batch), false);
        else
            index = ordering ?? CoveringIndex(source, table, conjuncts);
        return index is not null && TryScan(source, table, plan, index, backward, 0, conjuncts, batch, outerResolver, out var scanned, out _) ? scanned : source;
    }

    /// <summary>
    /// Reads the one source in the order of the index real reads for
    /// <paramref name="orderBy"/>, forward or backward, which leaves nothing to
    /// sort: false where real sorts, or seeks by the WHERE, and where a walk by
    /// the ORDER BY's own columns (<see cref="TryApplyOrderedScan"/>) gives the
    /// same.
    /// </summary>
    private static bool TryScanIndexInOrder(
        FromSource[] sources, JoinSpec[] joins, List<OrderBySpec> orderBy, List<BooleanExpression> excluders, int skip, long rowsWanted,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, out FromSource[] ordered, out int skipped)
    {
        ordered = sources;
        skipped = 0;
        if (sources is not [var source] || joins.Length != 0 || orderBy.Count == 0 || NamesIndex(source, out _)
            // A page of a table of any size, the rest of whose order real never reads.
            || !MayScanIndex(source, batch, out var table, out var plan, rowsWanted == long.MaxValue ? RunSort.MaxRows : int.MaxValue))
        {
            return false;
        }
        var columns = new int[orderBy.Count];
        for (var i = 0; i < columns.Length; i++)
        {
            if (orderBy[i] is not { IsOrdinal: false, Expr: { } key } || !TryIdentifyIndexableColumn(source, key, out columns[i]))
                return false;
        }
        if (HoldsUniqueKey(table, [.. columns]) && !Array.Exists(columns, ordinal => table.StoredColumns[ordinal].Nullable) && orderBy.TrueForAll(spec => spec.Descending == orderBy[0].Descending))
            return false;
        var conjuncts = ConjunctsOf(excluders);
        // Rows correlated by a column no index leads with are read apart by it,
        // once for every outer row.
        if ((outerResolver is not null && conjuncts.Count != 0) || conjuncts.Exists(conjunct => BoundsLeadingColumn(source, table, conjunct)))
            return false;
        var (index, direction) = IndexInOrder(table, source.ReadColumns, columns, orderBy.ConvertAll(static spec => spec.Descending), Math.Min(rowsWanted, table.Heap.RowCount));
        if (index is null || !TryScan(source, table, plan, index, direction < 0, excluders.Count == 0 ? skip : 0, conjuncts, batch, outerResolver, out var scanned, out skipped))
            return false;
        ordered = [scanned];
        return true;
    }

    // Whether a table hint names what the source is read by.
    private static bool NamesIndex(FromSource source, out TableHintInfo hints)
    {
        hints = source.ForcedAccessPath ?? source.OptionHints ?? source.WrittenHints ?? default;
        return hints.IndexArguments is { Count: > 0 };
    }

    // Whether anything but the table itself is there to scan, told without
    // allocating: most tables have a clustered key alone.
    private static bool HasIndexToScan(FromSource source)
    {
        if (source.BackingTable is not { } table)
            return false;
        foreach (var key in table.KeyConstraints)
        {
            if (!key.IsClustered)
                return true;
        }
        foreach (var index in table.Indexes)
        {
            if (!index.IsClustered)
                return true;
        }
        return false;
    }

    // Whether the source is a table read whole by a plain or a row-locking read
    // that an ordered walk of its keys can stand in for.
    private static bool MayScanIndex(FromSource source, BatchContext batch, [NotNullWhen(true)] out HeapTable? table, out DataLockPlan plan, int maxRows = RunSort.MaxRows)
    {
        plan = default;
        table = source.BackingTable;
        if (table is null || source is not { LateralPlan: null, HeapPlan: { } planned, ReadColumns: not null } || source.ForcedAccessPath is { ForceSeek: true } || table.Heap.RowCount < 2 || table.Heap.RowCount > maxRows)
            return false;
        plan = batch.PlanForRead(table, planned);
        return plan is { SerializableRangeMode: null, Pages: null, WriteTargetAddresses: null } && RowSecurity.For(batch, table) is not { Filter: not null };
    }

    private static bool TryScan(
        FromSource source, HeapTable table, DataLockPlan plan, ScannedIndex index, bool backward, int skip, List<BooleanExpression> conjuncts,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, out FromSource scanned, out int skipped)
    {
        (scanned, skipped) = (source, 0);
        // A snapshot read has the order only while no row has changed under
        // a version, which would have a place of its own, as TryApplyOrderedScan does.
        var snapshotXid = batch.ResolveSnapshotXidForRead(table, plan);
        var generation = Volatile.Read(ref table.Heap.MutationGeneration);
        if (snapshotXid is not null && (plan.RowTxScoped || Volatile.Read(ref table.Heap.VersionsChangedColumns) != 0))
            return false;
        // Kept apart from the entries seeks are served from.
        var cache = HeapSeekCache.ContinuationsFor(table.Heap);
        IEnumerable<byte[]> rows;
        if (snapshotXid is { } snapshot)
        {
            var order = cache.RowsPast(
                table.Heap, source.StoredSchema, source.LobStore, index.Ordinals, index.Commons, null, true, null, true, backward, directions: index.Directions);
            if (!SnapshotOrderHolds(table, generation))
                return false;
            skipped = skip;
            rows = MaterializeOrderedSnapshot(table, batch, snapshot, order, skipped, index.RowsPerPage);
        }
        else
        {
            var qualifier = plan.RowTxScoped ? RowLockQualifier.For(source, conjuncts, outerResolver, where: true) : null;
            skipped = plan.RowTxScoped ? 0 : skip;
            var scan = new KeyOrderScan(cache, table, source.StoredSchema, source.LobStore, index.Ordinals, index.Commons, null, true, null, true, backward, index.Directions);
            rows = ReadInKeyOrder(table, batch, plan, scan, skipped, qualifier, index.RowsPerPage);
        }
        IndexSeekDiagnostics.Sink?.Add($"OrderedScan({table.Name})");
        scanned = SeekedSource(source, rows, index.Key, seeks: false)[0];
        // What follows still asks which index this is.
        scanned.ReadColumns = source.ReadColumns;
        return true;
    }

    private static List<BooleanExpression> ConjunctsOf(List<BooleanExpression> excluders)
    {
        var conjuncts = new List<BooleanExpression>();
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        return conjuncts;
    }

    private static bool BoundsLeadingColumn(FromSource source, HeapTable table, BooleanExpression conjunct)
    {
        var bounds = false;
        conjunct.VisitOperandExpressions(operand => bounds |= TryIdentifyIndexableColumn(source, operand, out var column) && IsLeadingKeyColumn(table, column));
        return bounds;
    }

    // The index a table hint names: null for the table itself, for several, and
    // for one with no order to follow.
    private static ScannedIndex? HintedIndex(HeapTable table, TableHintInfo hints, bool[]? read, BatchContext batch)
    {
        if (hints.IndexArguments is not { Count: 1 })
            return null;
        var locator = LocatorOf(table);
        foreach (var entry in table.IndexIdentities())
        {
            if (entry.Type == 1)
                continue;
            if (entry.Constraint is { IsDisabled: false } key && NamedByIndexHint(batch, hints, key.Name, key.IndexId))
                return ScannedIndex.Of(table, key.StorageOrdinals, key.IsDescending, LeafCovers(table, key.FullOrdinals, [], locator, read) ? RowsPerPage(table, key.FullOrdinals, [], locator) : 0);
            if (entry.Index is { IsDisabled: false, Filter: null, IsColumnstore: false } index && NamedByIndexHint(batch, hints, index.Name, index.IndexId))
            {
                return ScannedIndex.Of(table, index.KeyStorageOrdinals, i => index.KeyColumns[i].IsDescending,
                    LeafCovers(table, index.KeyFullOrdinals, index.IncludedColumnOrdinals, locator, read) ? RowsPerPage(table, index.KeyFullOrdinals, index.IncludedColumnOrdinals, locator) : 0);
            }
        }
        return null;
    }

    /// <summary>
    /// The nonclustered index real scans in place of the table: one that holds
    /// every column the query reads, however wide, that a conjunct bounds the
    /// leading column of ahead of the rest, and of those the one of fewest
    /// pages, the one of the highest id where they tie (probed 2026-12-26
    /// against SQL Server 2025). Null where none does, or a conjunct bounds the
    /// clustered key's leading column, a range of which real seeks.
    /// </summary>
    private static ScannedIndex? CoveringIndex(FromSource source, HeapTable table, List<BooleanExpression> conjuncts)
    {
        var locator = LocatorOf(table);
        ScannedIndex? scanned = null;
        var (fewest, bounded) = (long.MaxValue, false);
        foreach (var entry in table.IndexIdentities())
        {
            int[] key, full, included;
            Func<int, bool> isDescending;
            if (entry.Constraint is { IsDisabled: false } constraint)
                (key, full, included, isDescending) = (constraint.StorageOrdinals, constraint.FullOrdinals, [], constraint.IsDescending);
            else if (entry.Index is { IsDisabled: false, Filter: null, IsColumnstore: false } index)
                (key, full, included, isDescending) = (index.KeyStorageOrdinals, index.KeyFullOrdinals, index.IncludedColumnOrdinals, i => index.KeyColumns[i].IsDescending);
            else
                continue;
            var bounds = key.Length != 0 && key[0] >= 0 && conjuncts.Exists(conjunct => BoundsColumn(source, conjunct, key[0]));
            if (entry.Type == 1)
            {
                if (bounds)
                    return null;
                continue;
            }
            if ((bounded && !bounds) || !LeafCovers(table, full, included, locator, source.ReadColumns))
                continue;
            var rowsPerPage = RowsPerPage(table, full, included, locator);
            var pages = (table.Heap.RowCount + rowsPerPage - 1) / rowsPerPage;
            if (bounds && !bounded)
                (fewest, bounded) = (long.MaxValue, true);
            // One this can't follow is still the one real reads.
            if (pages <= fewest)
                (scanned, fewest) = (ScannedIndex.Of(table, key, isDescending, rowsPerPage), pages);
        }
        return scanned;
    }

    // The columns that locate a row from a nonclustered index: the clustered key's.
    private static int[] LocatorOf(HeapTable table)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (key.IsClustered)
                return key.FullOrdinals;
        }
        foreach (var index in table.Indexes)
        {
            if (index.IsClustered)
                return index.KeyFullOrdinals;
        }
        return [];
    }

    // How many rows a page of an index of these columns holds: its rows' fixed
    // parts, and the longer ones at the length a few rows show.
    private static int RowsPerPage(HeapTable table, int[] key, int[] included, int[] locator)
    {
        var width = 5 + (locator.Length == 0 ? 8 : 0);
        var variable = 0;
        foreach (var column in key.Union(included).Union(locator))
        {
            var type = table.Columns[column].Type;
            if (type.IsFixedLength)
            {
                width += type.FixedLength;
                continue;
            }
            variable++;
            width += AverageWidth(table, column);
        }
        if (variable != 0)
            width += 2 + (2 * variable);
        return Math.Max(8096 / width, 1);
    }

    private static readonly ConditionalWeakTable<Heap, ConcurrentDictionary<int, (int Rows, int Width)>> averageWidths = [];

    // Read off a few rows once, and again as the table doubles or halves. One
    // of no fixed place in the row, or that may leave it, counts as short.
    private static int AverageWidth(HeapTable table, int column)
    {
        const int SampledRows = 64, Short = 16;
        var stored = table.StorageOrdinals is { } ordinals ? ordinals[column] : column;
        if (stored < 0 || table.Columns[column].Type is { IsLob: true } or { Category: not SqlTypeCategory.String })
            return Short;
        var widths = averageWidths.GetValue(table.Heap, static _ => []);
        var count = table.Heap.RowCount;
        if (widths.TryGetValue(column, out var known) && count <= known.Rows * 2 && known.Rows <= count * 2)
            return known.Width;
        var (sampled, bytes) = (0, 0);
        foreach (var row in table.Heap.EnumerateRows())
        {
            if (RowDecoder.DecodeColumn(table.StoredColumns, row, stored, table.Heap) is { IsNull: false } value)
                bytes += value.Type.PairClass == TypePairClass.UnicodeString ? 2 * value.AsString.Length : value.AsString.Length;
            if (++sampled == SampledRows)
                break;
        }
        var width = sampled == 0 ? 0 : bytes / sampled;
        widths[column] = (count, width);
        return width;
    }
}
