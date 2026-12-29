using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// A seek of the rows holding NULL in an index's column, <c>WHERE
    /// processed_at IS NULL</c>, after those its WHERE pins to one value each
    /// (<c>kind = 3 AND processed_at IS NULL</c> of an index on both). The
    /// entries other seeks are served from file no row whose leading column is
    /// NULL, so it reads the whole index as that stands, as an ordered page
    /// does (<see cref="TryScan"/>).
    /// </summary>
    private sealed class NullSeek(HeapTable table, ScannedIndex index, int width, SqlValueKey probe, bool covers, KeyLockGroup? alone)
    {
        /// <summary>The columns it seeks by, one value or NULL each.</summary>
        public readonly int[] Sought = index.Ordinals[..width];
        private readonly SqlType[] soughtTypes = index.Commons[..width];

        /// <summary>
        /// The seek of the index the conjuncts pin the most leading columns of,
        /// one at least by NULL, and more than <paramref name="equalities"/> pin
        /// of any; null where there is none.
        /// </summary>
        public static NullSeek? Find(
            FromSource source, HeapTable table, List<BooleanExpression> conjuncts, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, Expression[]> equalities)
        {
            HashSet<int>? nulls = null;
            foreach (var conjunct in conjuncts)
            {
                if (conjunct.TryGetNullTest(out var subject, out var negated) && !negated
                    && TryIdentifyIndexableColumn(source, subject, out var ordinal) && source.StoredSchema[ordinal].Nullable)
                {
                    _ = (nulls ??= []).Add(ordinal);
                }
            }
            if (nulls is null)
                return null;

            var locator = LocatorOf(table);
            var otherwise = 0;
            (int Width, int[] Key, Func<int, bool> IsDescending, int[] Full, int[] Included, object Owner)? best = null;
            foreach (var entry in table.IndexIdentities())
            {
                if (entry.Constraint is { IsDisabled: false } key)
                    Consider(key.StorageOrdinals, key.IsDescending, key.FullOrdinals, [], key);
                else if (entry.Index is { IsDisabled: false, Filter: null, IsColumnstore: false } index)
                    Consider(index.KeyStorageOrdinals, i => index.KeyColumns[i].IsDescending, index.KeyFullOrdinals, index.IncludedColumnOrdinals, index);
            }
            if (best is not var (width, columns, isDescending, full, included, owner) || width <= otherwise)
                return null;

            var components = new SqlValue[width];
            for (var i = 0; i < width; i++)
            {
                var type = table.StoredColumns[columns[i]].Type;
                if (nulls.Contains(columns[i]))
                {
                    components[i] = SqlValue.Null(type);
                    continue;
                }
                // A value of another type than the column's seeks it only where
                // it converts to that unchanged, which its own path settles.
                if (EvaluateProbeComponent(source, columns[i], equalities[columns[i]], batch, outerResolver, out var complete) is not { Probes: [var value] } component
                    || !complete || !component.Common.Equals(type))
                {
                    return null;
                }
                components[i] = value;
            }
            var covers = LeafCovers(table, full, included, locator, source.ReadColumns);
            var alone = covers && KeyLockGroup.For(table, owner) is { } group && AnsweredBy(source, table, batch, group) ? group : null;
            return ScannedIndex.Of(table, columns, isDescending, covers ? RowsPerPage(table, full, included, locator) : 0) is { } sought
                ? new(table, sought, width, new SqlValueKey(components), covers, alone)
                : null;

            void Consider(int[] key, Func<int, bool> isDescending, int[] full, int[] included, object owner)
            {
                var (width, byNull, equal) = (0, false, true);
                foreach (var ordinal in key)
                {
                    if (ordinal < 0)
                        break;
                    if (nulls.Contains(ordinal))
                        (byNull, equal) = (true, false);
                    else if (!equalities.TryGetValue(ordinal, out var values) || values.Length != 1)
                        break;
                    width++;
                    if (equal)
                        otherwise = Math.Max(otherwise, width);
                }
                if (byNull && (best is not { } held || width > held.Width))
                    best = (width, key, isDescending, full, included, owner);
            }
        }

        private KeyRun Run(int limit, bool backward = false) => HeapSeekCache.ContinuationsFor(table.Heap).RowsPast(
            table.Heap, table.StoredColumns, table.Heap, index.Ordinals, index.Commons, probe, true, probe, true, backward, limit: limit, directions: index.Directions);

        /// <summary>
        /// Whether real would read the table instead: so many rows are NULL there
        /// that looking each up costs more (<see cref="EqualitySpanGateNumerator"/>).
        /// </summary>
        public bool SpansTooMuch()
        {
            var most = (long)table.Heap.RowCount * EqualitySpanGateNumerator / EqualitySpanGateDenominator;
            return !covers && table.Heap.RowCount >= RangeSpanGateMinRows && this.Run((int)most + 1).Count > most;
        }

        /// <summary>How many rows it finds, or <paramref name="limit"/> where it finds more.</summary>
        public int Count(int limit) => this.Run(limit).Count;

        /// <summary>
        /// Whether its rows come in the order of <paramref name="columns"/>, all
        /// down where <paramref name="descending"/>: what the index goes on by
        /// after the columns sought, read <paramref name="backward"/> maybe.
        /// </summary>
        public bool GivesOrder(ReadOnlySpan<int> columns, bool descending, out bool backward)
        {
            backward = false;
            var place = width;
            foreach (var column in columns)
            {
                if (Array.IndexOf(this.Sought, column) >= 0)
                    continue;
                if (place == index.Ordinals.Length || index.Ordinals[place] != column || (place > width && index.Directions[place] != index.Directions[width]))
                    return false;
                backward = index.Directions[width] != descending;
                place++;
            }
            return true;
        }

        /// <summary>Whether <paramref name="conjunct"/> is an <c>IS NULL</c> it seeks by.</summary>
        public bool Asks(FromSource source, BooleanExpression conjunct) =>
            conjunct.TryGetNullTest(out var subject, out var negated) && !negated && TryIdentifyIndexableColumn(source, subject, out var ordinal) && Array.IndexOf(this.Sought, ordinal) >= 0;

        /// <summary>Where the rows it finds stand.</summary>
        public List<(int Page, int Slot)> Addresses()
        {
            var run = this.Run(int.MaxValue);
            var found = new List<(int Page, int Slot)>(run.Count);
            for (var i = 0; i < run.Count; i++)
                found.Add(run[i].Address);
            return found;
        }

        /// <summary>Where the rows a write judges stand, in the order it reads its target, with what lists them again once others write the table.</summary>
        public List<(int Page, int Slot)> ListForWrite(FromSource? source, out SeekListing listing)
        {
            var listedAt = Volatile.Read(ref table.Heap.MutationGeneration);
            var found = this.Addresses();
            listing = new(source, null, null, null, new([], thenClustered: true, ClusteredScan.OrderAsScanned(table, found)), listedAt, nulls: this);
            return found;
        }

        // Lists them only once they are read: the join may seek the target by its key instead.
        private IEnumerable<byte[]> ReadForWrite(BatchContext batch, DataLockPlan plan, RowLockQualifier? qualifier)
        {
            var listed = this.ListForWrite(source: null, out var listing);
            foreach (var row in ReadSeek(table, batch, plan, listed, qualifier, seeks: 1, listing))
                yield return row;
        }

        /// <summary>Whether it finds a row that <paramref name="image"/> is of.</summary>
        public bool Finds(byte[] image) =>
            HeapSeekCache.CompareKeys(HeapSeekCache.ComputeKey(image, this.Sought, this.soughtTypes, table.StoredColumns, table.Heap), probe) == 0;

        /// <summary>
        /// The rows a query reads through it, in the index's order or
        /// <paramref name="backward"/>; null for a snapshot read some of whose rows stand under other keys than it sees.
        /// </summary>
        public IEnumerable<byte[]>? Read(BatchContext batch, DataLockPlan plan, RowLockQualifier? qualifier, bool backward = false)
        {
            // A joined write's target, whose rows in flight settle as they are read.
            if (plan.WriteTargetAddresses is not null)
                return this.ReadForWrite(batch, plan, qualifier);
            var snapshotXid = batch.ResolveSnapshotXidForRead(table, plan);
            var generation = Volatile.Read(ref table.Heap.MutationGeneration);
            if (snapshotXid is { } snapshot)
            {
                if (plan.RowTxScoped || Volatile.Read(ref table.Heap.VersionsChangedColumns) != 0)
                    return null;
                var order = this.Run(int.MaxValue, backward);
                return SnapshotOrderHolds(table, generation) ? MaterializeOrderedSnapshot(table, batch, snapshot, order, 0, index.RowsPerPage) : null;
            }
            // What the index alone answers waits for no write of the row's other columns.
            if (alone is not null && plan is { RowMode: null, NoLockReader: false, Target: null, LockingRead: false })
                plan = plan.OfIndex(alone);
            var scan = new KeyOrderScan(
                HeapSeekCache.ContinuationsFor(table.Heap), table, table.StoredColumns, table.Heap, index.Ordinals, index.Commons, probe, true, probe, true, backward, index.Directions);
            return ReadInKeyOrder(table, batch, plan, scan, 0, qualifier, index.RowsPerPage);
        }
    }
}
