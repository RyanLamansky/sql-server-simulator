using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Per-batch ceiling on cascading FK actions. Real SQL Server enforces a
    /// limit of 32; the simulator matches. Apps that construct deeper cascade
    /// chains hit a <see cref="NotSupportedException"/> rather than recurse
    /// indefinitely.
    /// </summary>
    private const int MaxCascadeDepth = 32;

    /// <summary>
    /// Validates every outgoing <see cref="ForeignKey"/> on the child side
    /// once an INSERT / UPDATE / MERGE has written rows of <paramref name="childTable"/>.
    /// A row is written before its parent is looked up, as real's is, and a
    /// parent goes before its children are (probed 2026-12-25 against SQL
    /// Server 2025): of two sessions doing one each, either the child's check
    /// waits for the parent's delete or the delete finds the child. Checked
    /// ahead of the write, a child held up by a lock landed after its parent
    /// had gone.
    /// For each row in <paramref name="newRows"/>, every FK column tuple
    /// (full ordinals) is read; NULL in any FK column skips the check for that
    /// FK (probe-confirmed semantics). A non-NULL tuple that doesn't match any
    /// row of <see cref="ForeignKey.ReferencedTable"/> on the FK's referenced
    /// columns raises Msg 547 with the constraint name.
    /// <paramref name="selfReferencing"/> is null to check every key, false for
    /// only the keys referencing another table, true for only those referencing
    /// <paramref name="childTable"/> itself, which an INSERT checks once all its
    /// rows are written so a row may reference a later one (probed
    /// 2026-10-01 against SQL Server 2025).
    /// </summary>
    private static void EnforceOutgoingForeignKeys(HeapTable childTable, IReadOnlyList<SqlValue[]> newRows, ParserContext context, string verb, bool? selfReferencing = null, IReadOnlyList<int>? updatedOrdinals = null)
    {
        if (childTable.OutgoingForeignKeys.IsEmpty)
            return;
        foreach (var fk in childTable.OutgoingForeignKeys)
        {
            if (fk.IsDisabled || (selfReferencing is { } self && self != ReferenceEquals(fk.ReferencedTable, childTable)))
                continue;
            // An update leaving the key's columns alone checks nothing, so a
            // row an untrusted key let through stays writable (probed
            // 2026-10-16 against SQL Server 2025: no seek of the referenced
            // key is counted) — unless a key column is computed, and so may
            // move with what the update sets.
            if (updatedOrdinals is not null && !Array.Exists(fk.ChildColumnOrdinals, updatedOrdinals.Contains)
                && !Array.Exists(fk.ChildColumnOrdinals, ordinal => childTable.Columns[ordinal].Computed is not null))
            {
                continue;
            }
            var checkedRows = 0;
            foreach (var newRow in newRows)
            {
                if (!FkTupleHasNull(fk.ChildColumnOrdinals, newRow))
                    checkedRows++;
            }
            if (checkedRows > 0)
                IndexUsageAccounting.NoteKeyCheck(context.Batch, fk.ReferencedTable, fk.ReferencedColumnOrdinals, checkedRows);
            foreach (var newRow in newRows)
            {
                if (FkTupleHasNull(fk.ChildColumnOrdinals, newRow))
                    continue;
                if (!ReferencedRowExists(fk, newRow, context.Batch))
                    throw BuildChildSideViolation(fk, context, verb);
            }
        }
    }

    /// <summary>
    /// Walks every incoming <see cref="ForeignKey"/> after a DELETE removed
    /// rows of <paramref name="parentTable"/>. Each affected parent row
    /// triggers a scan of the FK's child table; the FK's delete action drives
    /// the response (NO ACTION → Msg 547, CASCADE → recursive DELETE,
    /// SET NULL → null the child's FK columns, SET DEFAULT → replace with
    /// column DEFAULT).
    /// </summary>
    /// <param name="parentTable">The parent (referenced) table whose rows were deleted.</param>
    /// <param name="affectedOldValues">Values of each affected parent row, in full-ordinal order.</param>
    /// <param name="context">Outer parser context; the cascading recursion uses the same connection / batch / undo log.</param>
    /// <param name="verb">The triggering DML verb for Msg 547 wording.</param>
    /// <param name="depth">Current cascade recursion depth — caps at <see cref="MaxCascadeDepth"/>.</param>
    /// <remarks>
    /// UPDATE on the parent goes through <see cref="EnforceIncomingFkOnUpdate"/>
    /// instead, which threads the parent's pre- and post-values together so
    /// ON UPDATE CASCADE can write the new key into each child row.
    /// <para>
    /// A NO ACTION key is checked once every cascade the statement sets off has
    /// run, so a child row another path of the same cascade deletes doesn't
    /// count against it (probed 2026-10-02 against SQL Server 2025: deleting a
    /// country cascades to both an eagle and a kiwi referencing that eagle
    /// with NO ACTION, and succeeds whichever table the cascade reaches first).
    /// </para>
    /// </remarks>
    private static void EnforceIncomingForeignKeysOnDelete(
        HeapTable parentTable,
        List<SqlValue[]> affectedOldValues,
        ParserContext context,
        string verb,
        int depth)
    {
        if (parentTable.IncomingForeignKeys.IsEmpty)
            return;
        var noActionChecks = new List<(ForeignKey Key, List<SqlValue[]> ParentRows, string Verb)>();
        ApplyIncomingDeleteActions(parentTable, affectedOldValues, context, verb, depth, noActionChecks);
        foreach (var (fk, parentRows, checkVerb) in noActionChecks)
        {
            if (AnyChildNames(fk, checkVerb == "DELETE" ? parentRows : NoLongerHeld(fk, parentRows), context.Batch))
                throw BuildParentSideViolation(fk, context, checkVerb);
        }
    }

    private static void ApplyIncomingDeleteActions(
        HeapTable parentTable,
        List<SqlValue[]> affectedOldValues,
        ParserContext context,
        string verb,
        int depth,
        List<(ForeignKey Key, List<SqlValue[]> ParentRows, string Verb)> noActionChecks)
    {
        if (parentTable.IncomingForeignKeys.IsEmpty)
            return;
        if (depth > MaxCascadeDepth)
            throw new NotSupportedException($"FOREIGN KEY cascade depth exceeded the simulator's limit of {MaxCascadeDepth}.");

        foreach (var fk in parentTable.IncomingForeignKeys)
        {
            // Disabled FK skips both NO-ACTION reject and cascade actions —
            // probe-confirmed: DELETE on parent leaves children orphaned even
            // when the FK declared ON DELETE CASCADE.
            if (fk.IsDisabled)
                continue;
            if (affectedOldValues.Count == 0)
                continue;
            if (fk.DeleteAction == ReferentialAction.NoAction)
            {
                noActionChecks.Add((fk, affectedOldValues, verb));
                continue;
            }
            ApplyFkActionForKeySet(fk, affectedOldValues, fk.DeleteAction, context, verb, depth, noActionChecks);
        }
    }

    private static void ApplyFkActionForKeySet(
        ForeignKey fk,
        List<SqlValue[]> affectedParentOldRows,
        ReferentialAction action,
        ParserContext context,
        string verb,
        int depth,
        List<(ForeignKey Key, List<SqlValue[]> ParentRows, string Verb)> noActionChecks)
    {
        // Find every child row whose FK columns match one of the parent's
        // affected keys, seeking the child's FK columns per parent key when they
        // are stored (else one full scan). Materialized before any cascade
        // mutation touches the heap.
        var matchingChildRows = new List<(int PageIndex, int SlotIndex, SqlValue[] FullValues)>();
        foreach (var (pageIndex, slotIndex, childFull, _) in HoldChildRowsOfParents(fk, affectedParentOldRows, context.Batch, action == ReferentialAction.Cascade ? RowLockPurpose.Delete : RowLockPurpose.UpdatePreImage))
            matchingChildRows.Add((pageIndex, slotIndex, childFull));
        if (matchingChildRows.Count == 0)
            return;

        switch (action)
        {
            case ReferentialAction.NoAction:
                throw BuildParentSideViolation(fk, context, verb);
            case ReferentialAction.Cascade:
                CascadeDeleteChildRows(fk, matchingChildRows, context, depth, noActionChecks);
                break;
            case ReferentialAction.SetNull:
                RewriteChildFkColumns(fk, WithoutParentValues(matchingChildRows), context, depth, CascadeWriteMode.SetNull, verb);
                break;
            case ReferentialAction.SetDefault:
                RewriteChildFkColumns(fk, WithoutParentValues(matchingChildRows), context, depth, CascadeWriteMode.SetDefault, verb);
                break;
        }
    }

    private static bool FkTupleHasNull(int[] ordinals, SqlValue[] row)
    {
        foreach (var ord in ordinals)
        {
            if (row[ord].IsNull)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Probes the parent table for a row whose referenced-column tuple equals
    /// the child row's FK-column tuple. Seeks the parent's per-<see cref="Heap"/>
    /// cache on the referenced columns — always a PK/UNIQUE key, so the entry is
    /// the parent's own index — verifying each candidate against live bytes.
    /// Both of the seek's preconditions hold for every declarable foreign key,
    /// so it is the only path: a non-persisted computed column is the sole
    /// unstored kind and is refused as an FK column at declaration, and the
    /// caller has already skipped a child tuple holding a NULL. Another
    /// transaction's uncommitted write to the parent key is waited out first,
    /// as real waits on that key's lock (probed 2026-09-26 against SQL Server
    /// 2025) — a parent inserted and then rolled back would otherwise leave
    /// the child orphaned.
    /// </summary>
    private static bool ReferencedRowExists(ForeignKey fk, SqlValue[] childFull, BatchContext batch)
    {
        if (!TryMapFkColumnsToStorage(fk.ReferencedTable, fk.ReferencedColumnOrdinals, out var refStorageOrdinals, out var commons)
            || !TryBuildSeekProbe(childFull, fk.ChildColumnOrdinals, commons, out var probe))
        {
            throw new InvalidOperationException($"FOREIGN KEY '{fk.Name}' has no seekable referenced-column tuple.");
        }

        batch.AcquireCheckedTableIntent(fk.ReferencedTable);
        var exists = FindCarrier(batch, fk.ReferencedTable, refStorageOrdinals, commons, probe, LockMode.Shared) is not null;
        if (SnapshotKeyCheck.For(batch, fk.ReferencedTable, refStorageOrdinals, commons) is { } snapshot)
        {
            var parent = fk.ReferencedTable;
            foreach (var (page, slot, bytes) in HeapSeekCache.For(parent.Heap).MatchingRows(parent.Heap, parent.StoredColumns, refStorageOrdinals, commons, probe))
                snapshot.Meet((page, slot), bytes);
            if (!exists)
                snapshot.MeetDeparted(probe);
        }
        // A lookup of the referenced key: no scan, and the page of the row it found.
        if (batch.Connection.StatementIo?.Touch(fk.ReferencedTable) is { } io && exists)
            io.LogicalReads++;
        return exists;
    }

    /// <summary>
    /// A foreign key's check in a <c>SNAPSHOT</c> transaction. It meets the rows
    /// as they stand, and one that another transaction wrote since the snapshot
    /// is an update conflict rather than an answer, Msg 3960 naming the table
    /// that holds it (probed 2026-12-25 against SQL Server 2025): a row that
    /// came to the key or left it since, and one there all along whose entry in
    /// the index the check reads has changed, any column counting where the
    /// check reads the row itself.
    /// </summary>
    internal sealed class SnapshotKeyCheck
    {
        private readonly BatchContext batch;
        private readonly HeapTable table;
        private readonly int[] storageOrdinals;
        private readonly SqlType[] commons;
        private readonly long snapshotXid;
        private readonly KeyLockGroup? index;

        // How a row's image carries the key, null for one outside a filtered
        // index, where that is more than reading its stored columns.
        private readonly Func<byte[], BatchContext, SqlValueKey?>? readKey;

        // The keys rows changed since the snapshot carried before they did, as
        // of the table's VersionsSuperseded they were gathered at.
        private Dictionary<SqlValueKey, List<(int Page, int Slot)>>? left;
        private long gatheredAt = -1;

        private SnapshotKeyCheck(BatchContext batch, HeapTable table, int[] storageOrdinals, SqlType[] commons, long snapshotXid, Func<byte[], BatchContext, SqlValueKey?>? readKey)
        {
            this.readKey = readKey;
            this.batch = batch;
            this.table = table;
            this.storageOrdinals = storageOrdinals;
            this.commons = commons;
            this.snapshotXid = snapshotXid;
            this.index = readKey is null ? IndexLeadingWith(table, storageOrdinals) : null;
        }

        /// <summary>Null when the statement's transaction reads no snapshot of <paramref name="table"/>.</summary>
        public static SnapshotKeyCheck? For(BatchContext batch, HeapTable table, int[] storageOrdinals, SqlType[] commons, Func<byte[], BatchContext, SqlValueKey?>? readKey = null) =>
            table.IsMemoryOptimized || VersionStore.WriterSnapshotXid(batch, table) is not { } snapshotXid || Volatile.Read(ref table.DefinitionXid) > snapshotXid
                ? null
                : new(batch, table, storageOrdinals, commons, snapshotXid, readKey);

        /// <summary>Judges a row carrying the key now, read as <paramref name="live"/>.</summary>
        public void Meet((int Page, int Slot) address, byte[] live)
        {
            if (this.table.Heap.RowVersions.TryGetValue(address, out var chain)
                && (this.index is not { } read || VersionStore.VersionAt(chain, this.snapshotXid) is not { } then || read.RowChanges(then, live)))
            {
                VersionStore.CheckSnapshotUpdateConflict(this.batch, this.table, address);
            }
        }

        /// <summary>Judges the rows that carried <paramref name="probe"/> since the snapshot and no longer do.</summary>
        public void MeetDeparted(SqlValueKey probe) => this.MeetDeparted(probe, this.batch, takesKey: false);

        /// <summary>As the above for a statement of <paramref name="batch"/>, whose row would carry the key in turn where it <paramref name="takesKey"/>.</summary>
        public void MeetDeparted(SqlValueKey probe, BatchContext batch, bool takesKey)
        {
            var heap = this.table.Heap;
            if (heap.RowVersions.IsEmptyLockFree())
                return;
            // Read ahead of the versions, so one stamped meanwhile has them gathered again.
            var superseded = Volatile.Read(ref this.table.VersionsSuperseded);
            if (this.left is null || this.gatheredAt != superseded)
                (this.left, this.gatheredAt) = (this.Departures(batch), superseded);
            if (!this.left.TryGetValue(probe, out var addresses))
                return;
            foreach (var address in addresses)
            {
                if (heap.ReadLiveRow(address.Page, address.Slot) is not { } live
                    || this.KeyOf(live, batch) is not { } key
                    || !key.Equals(probe))
                {
                    VersionStore.CheckSnapshotUpdateConflict(batch, this.table, address, takesKey: takesKey);
                }
            }
        }

        private SqlValueKey? KeyOf(byte[] image, BatchContext batch) =>
            this.readKey is { } read ? read(image, batch)
            : HeapSeekCache.TryComputeKey(image, this.storageOrdinals, this.commons, this.table.StoredColumns, this.table.Heap, out var key) ? key
            : null;

        private Dictionary<SqlValueKey, List<(int Page, int Slot)>> Departures(BatchContext batch)
        {
            var heap = this.table.Heap;
            var departures = new Dictionary<SqlValueKey, List<(int Page, int Slot)>>();
            foreach (var (address, chain) in heap.RowVersions)
            {
                for (var version = chain.Head; version is not null && version.Xmax > this.snapshotXid; version = version.Next)
                {
                    if (this.KeyOf(version.Payload, batch) is not { } key)
                        continue;
                    if (!departures.TryGetValue(key, out var addresses))
                        departures[key] = addresses = [];
                    addresses.Add(address);
                }
            }
            return departures;
        }

        // The index a check of the columns reads, a nonclustered one first, or
        // null where it can only read the rows.
        private static KeyLockGroup? IndexLeadingWith(HeapTable table, int[] storageOrdinals)
        {
            KeyLockGroup? clustered = null;
            foreach (var key in table.KeyConstraints)
            {
                if (!key.IsDisabled && LeadsWith(key.StorageOrdinals))
                {
                    if (!key.IsClustered)
                        return KeyLockGroup.For(table, key);
                    clustered = KeyLockGroup.For(table, key);
                }
            }
            foreach (var index in table.Indexes)
            {
                if (index is { IsDisabled: false, IsColumnstore: false, Filter: null } && LeadsWith(index.KeyStorageOrdinals))
                {
                    if (!index.IsClustered)
                        return KeyLockGroup.For(table, index);
                    clustered = KeyLockGroup.For(table, index);
                }
            }
            return clustered;

            bool LeadsWith(int[] key) =>
                key.Length >= storageOrdinals.Length && Array.TrueForAll(storageOrdinals, ordinal => Array.IndexOf(key, ordinal, 0, storageOrdinals.Length) >= 0);
        }
    }

    // Maps a foreign key's full column ordinals to the heap's storage ordinals
    // and resolves the per-column key type (the stored column's type) the seek
    // cache indexes by. Returns false when any FK column isn't physically stored
    // (a computed key column) — the caller then falls back to a scan.
    private static bool TryMapFkColumnsToStorage(HeapTable table, int[] fullOrdinals, out int[] storageOrdinals, out SqlType[] commons)
    {
        storageOrdinals = new int[fullOrdinals.Length];
        commons = new SqlType[fullOrdinals.Length];
        for (var i = 0; i < fullOrdinals.Length; i++)
        {
            var storage = table.StorageOrdinals[fullOrdinals[i]];
            if (storage < 0)
            {
                (storageOrdinals, commons) = ([], []);
                return false;
            }

            storageOrdinals[i] = storage;
            commons[i] = table.StoredColumns[storage].Type;
        }

        return true;
    }

    // Builds a seek probe key from one side's row values at the paired ordinals,
    // coerced to the seeked side's key types. Returns false when any value is
    // NULL — no row matches a NULL key under FK equality semantics.
    /// <summary>
    /// Builds the seek-cache probe key for <paramref name="sourceOrdinals"/>'
    /// slots of <paramref name="sourceFull"/>, coercing each component to the
    /// entry's promoted type. Returns <see langword="false"/> when any component
    /// is NULL: a NULL component never joins a seek bucket
    /// (<c>HeapSeekCache</c> drops NULL keys at build time), so the caller has
    /// to decide what a NULL means for it — no parent match for a foreign key,
    /// a fall-back to the full scan for key-uniqueness enforcement, whose
    /// NULLs-collide rule the buckets can't express.
    /// </summary>
    private static bool TryBuildSeekProbe(SqlValue[] sourceFull, int[] sourceOrdinals, SqlType[] commons, out SqlValueKey probe)
    {
        var components = new SqlValue[sourceOrdinals.Length];
        for (var i = 0; i < sourceOrdinals.Length; i++)
        {
            var value = sourceFull[sourceOrdinals[i]];
            if (value.IsNull)
            {
                probe = default;
                return false;
            }

            components[i] = value.CoerceTo(commons[i]);
        }

        probe = new SqlValueKey(components);
        return true;
    }

    /// <summary>
    /// The rows <paramref name="carries"/> says yes to that a read of
    /// <paramref name="table"/> begun at <paramref name="since"/>
    /// (<see cref="Heap.JournaledGeneration"/>) may have passed over: those
    /// another session has deleted or rewritten and not committed, and those
    /// put back since, each with its image as it carried what was looked for.
    /// With what the read met they are every row that may turn out to stand,
    /// which holding each tells, where reading again until nothing had changed
    /// never ended beside a session deleting and rolling back over and over.
    /// Null when the journal no longer holds every write since, and the table
    /// is to be read again.
    /// </summary>
    private static List<((int Page, int Slot) Address, byte[] Image)>? RowsPassedOver(BatchContext batch, HeapTable table, long since, Func<byte[], bool> carries)
    {
        var rows = new List<((int Page, int Slot) Address, byte[] Image)>();
        // Ahead of the journal, which then has every one settled by now.
        if (table.HoldsSupersededRows)
        {
            foreach (var (owner, images) in table.SupersededKeyImages)
            {
                if (ReferenceEquals(owner, batch.Connection.LockOwner))
                    continue;
                foreach (var (address, superseded) in images)
                {
                    foreach (var image in superseded)
                    {
                        if (!carries(image))
                            continue;
                        rows.Add((address, image));
                        break;
                    }
                }
            }
        }
        if (Volatile.Read(ref table.Heap.MutationGeneration) == since)
            return rows;
        if (table.Heap.SnapshotSeekJournalSince(since, out _) is not { } writes)
            return null;
        foreach (var write in writes)
        {
            if (write.NewImage is { } image && carries(image))
                rows.Add(((write.Page, write.Slot), image));
        }
        return rows;
    }

    // Matches child rows against a set of parent key tuples, pairing each match
    // with the index of the parent key it matched, for a caller that holds each
    // and then sees whether it stands: `ReadLive` is false for one another
    // session had taken away as the rows were read. Seeks the child's per-Heap
    // cache on the FK columns per parent key, verifying each candidate against
    // live bytes and de-duplicating by address; the child seek is index-gated by
    // nothing more than "are the columns stored," so it amortizes across
    // repeated cascades. Every FK column is stored — only a non-persisted
    // computed column isn't, and one is refused as an FK column at declaration
    // the way real refuses it (Msg 1764 from the table-level and ALTER forms,
    // Msg 8183 from the inline one; a PERSISTED computed column is allowed and
    // does have a slot). A parent key holding a NULL has no children to match,
    // which a referenced UNIQUE column reaches.
    private static List<(int PageIndex, int SlotIndex, SqlValue[] ChildFull, int ParentIndex, bool ReadLive)> MatchChildRowsToParents(
        ForeignKey fk, List<SqlValue[]> parentKeyRows, BatchContext batch)
    {
        var child = fk.ChildTable;
        IndexUsageAccounting.NoteKeyCheck(batch, child, fk.ChildColumnOrdinals, parentKeyRows.Count);
        if (!TryMapFkColumnsToStorage(child, fk.ChildColumnOrdinals, out var childStorageOrdinals, out var commons))
            throw new InvalidOperationException($"FOREIGN KEY '{fk.Name}' has a child column that is not physically stored.");

        batch.AcquireCheckedTableIntent(child, writes: true);
        var cache = HeapSeekCache.For(child.Heap);
        var snapshot = SnapshotKeyCheck.For(batch, child, childStorageOrdinals, commons);
        var seen = new HashSet<(int, int)>();
        var matches = new List<(int PageIndex, int SlotIndex, SqlValue[] ChildFull, int ParentIndex, bool ReadLive)>();
        for (var p = 0; p < parentKeyRows.Count; p++)
        {
            if (!TryBuildSeekProbe(parentKeyRows[p], fk.ReferencedColumnOrdinals, commons, out var probe))
                continue;
            // A child another transaction is writing decides whether the
            // parent key is still referenced only once that write settles.
            AwaitUncommittedKeyWriters(batch, child, childStorageOrdinals, commons, probe, LockMode.Shared);
            for (var reads = 1; ; reads++)
            {
                var since = IsLockableTable(child) ? child.Heap.JournaledGeneration() : Volatile.Read(ref child.Heap.MutationGeneration);
                foreach (var (page, slot, bytes) in cache.MatchingRows(child.Heap, child.StoredColumns, childStorageOrdinals, commons, probe))
                {
                    if (!seen.Add((page, slot)))
                        continue;
                    snapshot?.Meet((page, slot), bytes);
                    Match((page, slot), bytes, p, readLive: true);
                }
                if (!IsLockableTable(child))
                    break;
                if (RowsPassedOver(batch, child, since, image => HeapSeekCache.TryComputeKey(image, childStorageOrdinals, commons, child.StoredColumns, child.Heap, out var key) && key.Equals(probe)) is { } passed)
                {
                    foreach (var (address, image) in passed)
                    {
                        if (seen.Add(address))
                            Match(address, image, p, readLive: false);
                    }
                    break;
                }
                if (reads == MaxTargetWalks)
                    break;
            }
            snapshot?.MeetDeparted(probe);
        }
        return matches;

        // Computed columns are evaluated here rather than left as the decoder's
        // NULL stand-ins: this snapshot is both the base of the rewritten row
        // and the `deleted` / `inserted` image a cascade-fired trigger reads.
        void Match((int Page, int Slot) address, byte[] image, int parent, bool readLive)
        {
            var childFull = DecodeFullRow(child, image);
            EvaluateComputedColumns(child, childFull, batch);
            matches.Add((address.Page, address.Slot, childFull, parent, readLive));
        }
    }

    /// <summary>
    /// Those of the keys <paramref name="oldRows"/> carried that no row of the
    /// parent does once the statement has written all of them: one it moved a
    /// key off may have taken it to another, by a shift or a swap of keys, or a
    /// <c>MERGE</c> have inserted again what it deleted, and a child naming the
    /// key then still has its parent (probed 2026-12-26 against SQL Server 2025).
    /// </summary>
    private static List<SqlValue[]> NoLongerHeld(ForeignKey fk, List<SqlValue[]> oldRows)
    {
        var parent = fk.ReferencedTable;
        if (!TryMapFkColumnsToStorage(parent, fk.ReferencedColumnOrdinals, out var ordinals, out var commons))
            return oldRows;
        var cache = HeapSeekCache.For(parent.Heap);
        return oldRows.FindAll(row => !TryBuildSeekProbe(row, fk.ReferencedColumnOrdinals, commons, out var probe)
            || !cache.AnyRowMatches(parent.Heap, parent.StoredColumns, ordinals, commons, probe));
    }

    /// <summary>Whether a committed child row names one of the parents, read no further than the first that does.</summary>
    private static bool AnyChildNames(ForeignKey fk, List<SqlValue[]> parentKeyRows, BatchContext batch)
    {
        IndexUsageAccounting.NoteKeyCheck(batch, fk.ChildTable, fk.ChildColumnOrdinals, parentKeyRows.Count);
        if (!TryMapFkColumnsToStorage(fk.ChildTable, fk.ChildColumnOrdinals, out var childStorageOrdinals, out var commons))
            throw new InvalidOperationException($"FOREIGN KEY '{fk.Name}' has a child column that is not physically stored.");

        batch.AcquireCheckedTableIntent(fk.ChildTable);
        var snapshot = SnapshotKeyCheck.For(batch, fk.ChildTable, childStorageOrdinals, commons);
        foreach (var parentKey in parentKeyRows)
        {
            if (!TryBuildSeekProbe(parentKey, fk.ReferencedColumnOrdinals, commons, out var probe))
                continue;
            if (FindCarrier(batch, fk.ChildTable, childStorageOrdinals, commons, probe, LockMode.Shared) is var (address, bytes))
            {
                snapshot?.Meet(address, bytes);
                return true;
            }
            snapshot?.MeetDeparted(probe);
        }
        return false;
    }

    /// <summary>
    /// The child rows a referential action writes
    /// (<see cref="MatchChildRowsToParents"/>), each held in X and as it stands
    /// once it is: the session its lock was waited for may have deleted the row,
    /// or pointed it at another parent, and it is then no longer the action's to
    /// write. All are held before the first is written.
    /// </summary>
    private static List<(int PageIndex, int SlotIndex, SqlValue[] ChildFull, int ParentIndex)> HoldChildRowsOfParents(
        ForeignKey fk, List<SqlValue[]> parentKeyRows, BatchContext batch, RowLockPurpose purpose)
    {
        var child = fk.ChildTable;
        var held = new List<(int PageIndex, int SlotIndex, SqlValue[] ChildFull, int ParentIndex)>();
        // Read ahead of the rows: with the heap at the same generation once a
        // row is held, nothing has written it since it was matched.
        var generation = Volatile.Read(ref child.Heap.MutationGeneration);
        foreach (var (pageIndex, slotIndex, matched, parentIndex, readLive) in MatchChildRowsToParents(fk, parentKeyRows, batch))
        {
            HoldCascadedRow(batch, child, pageIndex, slotIndex, purpose);
            if (readLive && Volatile.Read(ref child.Heap.MutationGeneration) == generation)
            {
                held.Add((pageIndex, slotIndex, matched, parentIndex));
                continue;
            }
            var full = child.Heap.ReadLiveRow(pageIndex, slotIndex) is { } bytes ? DecodeFullRow(child, bytes) : null;
            if (full is not null)
                EvaluateComputedColumns(child, full, batch);
            if (full is null || Array.Exists(fk.ChildColumnOrdinals, ordinal => !full[ordinal].Equals(matched[ordinal])))
                batch.ReleaseRowLockAcquisition(child, pageIndex, slotIndex, LockMode.Exclusive);
            else
                held.Add((pageIndex, slotIndex, full, parentIndex));
        }
        return held;
    }

    /// <summary>
    /// Takes X on a row a cascade is about to write. In a <c>SNAPSHOT</c>
    /// transaction one another transaction changed since its snapshot is an update conflict like
    /// any write of that row: Msg 3960 naming the child table (probed 2026-10-01
    /// against SQL Server 2025).
    /// </summary>
    private static void HoldCascadedRow(BatchContext batch, HeapTable table, int pageIndex, int slotIndex, RowLockPurpose purpose)
    {
        if (IsLockableTable(table))
            batch.AcquireRowLockTxScoped(table, pageIndex, slotIndex, LockMode.Exclusive, purpose);
        VersionStore.CheckSnapshotUpdateConflict(batch, table, (pageIndex, slotIndex));
    }

    private static SimulatedSqlException BuildChildSideViolation(ForeignKey fk, ParserContext context, string verb)
    {
        var refSchema = ResolveSchemaName(context.CurrentDatabase, fk.ReferencedTable.SchemaId);
        var refColumn = fk.ReferencedColumnOrdinals.Length == 1
            ? fk.ReferencedTable.Columns[fk.ReferencedColumnOrdinals[0]].Name
            : null;
        return SimulatedSqlException.ForeignKeyConflictOnChild(
            verb, fk.Name, DatabaseNameFor(fk.ReferencedTable), refSchema, fk.ReferencedTable.Name, refColumn, fk.IsSelfReferencing);
    }

    private static SimulatedSqlException BuildParentSideViolation(ForeignKey fk, ParserContext context, string verb)
    {
        var childSchema = ResolveSchemaName(context.CurrentDatabase, fk.ChildTable.SchemaId);
        var childColumn = fk.ChildColumnOrdinals.Length == 1
            ? fk.ChildTable.Columns[fk.ChildColumnOrdinals[0]].Name
            : null;
        return SimulatedSqlException.ForeignKeyConflictOnParent(
            verb, fk.Name, DatabaseNameFor(fk.ChildTable), childSchema, fk.ChildTable.Name, childColumn, fk.IsSelfReferencing);
    }

    private static string ResolveSchemaName(Database database, int schemaId)
    {
        foreach (var entry in database.Schemas)
        {
            if (entry.Value.SchemaId == schemaId)
                return entry.Key;
        }
        return Database.DefaultSchemaName;
    }

    private static void CascadeDeleteChildRows(
        ForeignKey fk,
        List<(int PageIndex, int SlotIndex, SqlValue[] FullValues)> matchingChildRows,
        ParserContext context,
        int depth,
        List<(ForeignKey Key, List<SqlValue[]> ParentRows, string Verb)> noActionChecks)
    {
        var childTable = fk.ChildTable;
        var undoLog = childTable.IsTableVariable ? context.Batch.CurrentTableVarUndoLog : context.Batch.CurrentUndoLog;
        foreach (var (pageIndex, slotIndex, full) in matchingChildRows)
        {
            // A system-versioned child keeps the deleted row in its history,
            // as a DELETE of it does (probed 2026-10-01 against SQL Server 2025).
            if (childTable.SystemVersioning is { } history && childTable.PeriodColumns is { } period)
                WriteHistoryRow(childTable, history, period, full, context, undoLog);
            DeleteRowAt(context, childTable, pageIndex, slotIndex, full, undoLog, rowLocked: true);
        }
        // Recurse: the just-deleted child rows may themselves be parents of
        // further FKs pointing at this child table.
        var oldRows = new List<SqlValue[]>(matchingChildRows.Count);
        foreach (var (_, _, full) in matchingChildRows)
            oldRows.Add(full);
        NoteCascade(childTable, TriggerActions.Delete, insertedRows: null, deletedRows: oldRows, updatedColumnOrdinals: null, context);
        ApplyIncomingDeleteActions(childTable, oldRows, context, "DELETE", depth + 1, noActionChecks);
    }

    /// <summary>
    /// Puts the child table's AFTER triggers for a referential action off until
    /// the statement's every cascade and check is done
    /// (<see cref="FireCascadeTriggers"/>), noted before the cascade goes on
    /// from the child.
    /// </summary>
    private static void NoteCascade(
        HeapTable childTable,
        TriggerActions action,
        List<SqlValue[]>? insertedRows,
        List<SqlValue[]> deletedRows,
        int[]? updatedColumnOrdinals,
        ParserContext context)
    {
        if (HasAfterTrigger(context.Batch, childTable, action))
            (context.Batch.CurrentStatement.Cascades ??= []).Add(new(childTable, action, insertedRows, deletedRows, updatedColumnOrdinals));
    }

    /// <summary>
    /// Fires the triggers of the tables the statement's cascades reached, once
    /// all of them and the checks after them are done and ahead of the written
    /// table's own: the last table reached first, a table's cascades reached
    /// after it, so each sees every table as the statement leaves it (probed
    /// 2026-12-29 against SQL Server 2025). Real treats a
    /// cascade as part of the firing statement rather than as nested
    /// work, so the trigger runs at the statement's own nesting level
    /// (<c>TRIGGER_NESTLEVEL()</c> reads 1 under a top-level DELETE, not 2) and
    /// sees <c>@@ROWCOUNT</c> equal to the number of <em>child</em> rows the
    /// cascade touched — while the client's own <c>@@ROWCOUNT</c> for the
    /// statement stays the parent's, which is why the caller's value is put
    /// back afterwards. All of the cascade's rows for one table arrive in a
    /// single invocation, as an ordinary multi-row DML would deliver them.
    /// Probe-confirmed against SQL Server 2025.
    /// </summary>
    private static void FireCascadeTriggers(ParserContext context)
    {
        if (context.Batch.CurrentStatement.Cascades is not { } cascades)
            return;
        context.Batch.CurrentStatement.Cascades = null;

        var callerRowCount = context.Connection.LastStatementRowCount;
        try
        {
            for (var i = cascades.Count - 1; i >= 0; i--)
            {
                // A MERGE that both deletes and updates parents reaches a child
                // twice: each action's triggers fire once, over all its rows.
                var table = cascades[i].Table;
                if (cascades.FindIndex(cascade => ReferenceEquals(cascade.Table, table)) != i)
                    continue;
                var ofTable = cascades.FindAll(cascade => ReferenceEquals(cascade.Table, table));
                var affected = ofTable.Sum(static cascade => cascade.DeletedRows.Count);
                foreach (var action in (ReadOnlySpan<TriggerActions>)[TriggerActions.Update, TriggerActions.Delete])
                {
                    if (ofTable.FindAll(cascade => cascade.Action == action) is not { Count: > 0 } writes)
                        continue;
                    context.Connection.LastStatementRowCount = affected;
                    context.Batch.Connection.Simulation.FireTriggers(
                        context.Batch,
                        table,
                        action,
                        action == TriggerActions.Update ? [.. writes.SelectMany(static cascade => cascade.InsertedRows!)] : null,
                        [.. writes.SelectMany(static cascade => cascade.DeletedRows)],
                        affected,
                        action == TriggerActions.Update ? [.. writes.SelectMany(static cascade => cascade.UpdatedColumns!).Distinct()] : null,
                        cascaded: true);
                }
            }
        }
        finally
        {
            context.Connection.LastStatementRowCount = callerRowCount;
        }
    }

    /// <summary>
    /// Forgets the cascades' triggers, which real fires none of for a statement
    /// whose <c>OUTPUT</c> goes to the client (probed 2026-12-29 against SQL
    /// Server 2025), where a trigger on the table it writes refuses it, Msg 334.
    /// One an INSERT reads keeps them.
    /// </summary>
    private static void DropCascadeTriggers(ParserContext context)
    {
        if (!context.Batch.CurrentStatement.RunsNestedWrite)
            context.Batch.CurrentStatement.Cascades = null;
    }

    /// <summary>What a referential action wrote of one table, for the table's triggers.</summary>
    internal readonly struct CascadedWrite(HeapTable table, TriggerActions action, List<SqlValue[]>? insertedRows, List<SqlValue[]> deletedRows, int[]? updatedColumns)
    {
        public readonly HeapTable Table = table;
        public readonly TriggerActions Action = action;
        public readonly List<SqlValue[]>? InsertedRows = insertedRows;
        public readonly List<SqlValue[]> DeletedRows = deletedRows;
        public readonly int[]? UpdatedColumns = updatedColumns;
    }

    /// <summary>
    /// Specialized incoming-FK enforcement for UPDATE on the parent. Threads
    /// the parent's pre/post row values together so ON UPDATE CASCADE can
    /// rewrite each child row's FK columns with the parent's new value.
    /// </summary>
    private static void EnforceIncomingFkOnUpdate(
        HeapTable parentTable,
        List<(SqlValue[] OldFull, SqlValue[] NewFull)> affectedPairs,
        ParserContext context,
        int depth,
        string verb = "UPDATE")
    {
        if (parentTable.IncomingForeignKeys.IsEmpty)
            return;
        if (depth > MaxCascadeDepth)
            throw new NotSupportedException($"FOREIGN KEY cascade depth exceeded the simulator's limit of {MaxCascadeDepth}.");

        foreach (var fk in parentTable.IncomingForeignKeys)
        {
            if (fk.IsDisabled)
                continue;
            // Only consider parent rows whose referenced columns actually
            // changed. Identity-PK + non-PK column UPDATEs become a no-op here.
            var changedPairs = new List<(SqlValue[] Old, SqlValue[] New)>(affectedPairs.Count);
            foreach (var (oldFull, newFull) in affectedPairs)
            {
                for (var i = 0; i < fk.ReferencedColumnOrdinals.Length; i++)
                {
                    var ord = fk.ReferencedColumnOrdinals[i];
                    if (!oldFull[ord].Equals(newFull[ord]))
                    {
                        changedPairs.Add((oldFull, newFull));
                        break;
                    }
                }
            }
            if (changedPairs.Count == 0)
                continue;

            // Find matching child rows for the OLD parent keys (seek per key when
            // the FK columns are stored), pairing each with the matched key's NEW
            // parent values so the cascade can rewrite the child FK.
            var oldKeys = new List<SqlValue[]>(changedPairs.Count);
            foreach (var (oldFull, _) in changedPairs)
                oldKeys.Add(oldFull);
            if (fk.UpdateAction == ReferentialAction.NoAction)
            {
                if (AnyChildNames(fk, NoLongerHeld(fk, oldKeys), context.Batch))
                    throw BuildParentSideViolation(fk, context, verb);
                continue;
            }
            var matching = new List<(int PageIndex, int SlotIndex, SqlValue[] Full, SqlValue[]? ParentNew)>();
            foreach (var (pageIndex, slotIndex, childFull, parentIndex) in HoldChildRowsOfParents(fk, oldKeys, context.Batch, RowLockPurpose.UpdatePreImage))
            {
                matching.Add((pageIndex, slotIndex, childFull, changedPairs[parentIndex].New));
            }
            if (matching.Count == 0)
                continue;

            switch (fk.UpdateAction)
            {
                case ReferentialAction.Cascade:
                    RewriteChildFkColumns(fk, matching, context, depth, CascadeWriteMode.MatchParentNew, verb);
                    break;
                case ReferentialAction.SetNull:
                    RewriteChildFkColumns(fk, matching, context, depth, CascadeWriteMode.SetNull, verb);
                    break;
                case ReferentialAction.SetDefault:
                    RewriteChildFkColumns(fk, matching, context, depth, CascadeWriteMode.SetDefault, verb);
                    break;
            }
        }
    }

    private enum CascadeWriteMode { MatchParentNew, SetNull, SetDefault }

    /// <summary>
    /// A DELETE's matched child rows in the shape <see cref="RewriteChildFkColumns"/>
    /// takes, for the SET NULL and SET DEFAULT actions, which read no parent value.
    /// </summary>
    private static List<(int PageIndex, int SlotIndex, SqlValue[] Full, SqlValue[]? ParentNew)> WithoutParentValues(
        List<(int PageIndex, int SlotIndex, SqlValue[] FullValues)> matchingChildRows) =>
        matchingChildRows.ConvertAll(row => (row.PageIndex, row.SlotIndex, row.FullValues, (SqlValue[]?)null));

    /// <summary>
    /// Rewrites the FK columns of the child rows a referential action reaches
    /// — to the parent's new key for CASCADE, to NULL or the column default —
    /// as an UPDATE of the child would: the rewritten rows take their
    /// rowversion, ROW START and computed columns, and are judged against the
    /// child's CHECK constraints, keys and indexed views as one set before any
    /// of them lands, Msg 547 naming the parent's statement (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    private static void RewriteChildFkColumns(
        ForeignKey fk,
        List<(int PageIndex, int SlotIndex, SqlValue[] Full, SqlValue[]? ParentNew)> matching,
        ParserContext context,
        int depth,
        CascadeWriteMode mode,
        string verb)
    {
        var childTable = fk.ChildTable;
        var undoLog = childTable.IsTableVariable ? context.Batch.CurrentTableVarUndoLog : context.Batch.CurrentUndoLog;
        // A cascade's rewrite records against the FK columns it set.
        var tracking = childTable.ChangeTracking;
        var keyOrdinals = tracking is null ? [] : TableChangeTracking.KeyOrdinals(childTable);
        var trackedColumns = tracking?.UpdatedColumns(childTable, keyOrdinals, fk.ChildColumnOrdinals);
        var setsKey = tracking is not null && TableChangeTracking.SetsKey(keyOrdinals, fk.ChildColumnOrdinals);
        List<(SqlValue[] OldKey, SqlValue[] NewKey)>? keyMoves = null;
        List<(SqlValue[] Before, SqlValue[] After)>? capturedMoves = null;
        var rewrites = new List<(int PageIndex, int SlotIndex, SqlValue[] FullNew, SqlValue[]? FullOld)>(matching.Count);
        foreach (var (pageIndex, slotIndex, full, parentNew) in matching)
        {
            var newRow = (SqlValue[])full.Clone();
            for (var i = 0; i < fk.ChildColumnOrdinals.Length; i++)
            {
                var ord = fk.ChildColumnOrdinals[i];
                newRow[ord] = mode switch
                {
                    CascadeWriteMode.MatchParentNew => parentNew![fk.ReferencedColumnOrdinals[i]],
                    CascadeWriteMode.SetNull => SqlValue.Null(childTable.Columns[ord].Type),
                    CascadeWriteMode.SetDefault => EvaluateColumnDefault(childTable.Columns[ord], context),
                    _ => throw new InvalidOperationException(),
                };
            }
            // The FK columns just moved, so anything computed from them has to
            // move with them — a PERSISTED computed column otherwise keeps the
            // pre-cascade value on disk (probe-confirmed: real recomputes).
            StampUpdatedRow(childTable, newRow, context.Batch);
            EnforceCheckConstraints(childTable, newRow, context.Batch, "UPDATE", reportedVerb: verb, deferFunctionChecks: true, assigned: new(fk.ChildColumnOrdinals));
            rewrites.Add((pageIndex, slotIndex, newRow, (SqlValue[])full.Clone()));
        }
        EnforceKeysForUpdate(childTable, rewrites, context.Batch);

        var newPairs = new List<(SqlValue[] OldFull, SqlValue[] NewFull)>(rewrites.Count);
        foreach (var (pageIndex, slotIndex, newRow, fullOld) in rewrites)
        {
            var oldRow = fullOld!;
            // A system-versioned child keeps the old row in its history, as an
            // UPDATE of it does.
            if (childTable.SystemVersioning is { } history && childTable.PeriodColumns is { } period)
                WriteHistoryRow(childTable, history, period, oldRow, context, undoLog);
            var rewritten = RowEncoder.EncodeRow(childTable.StoredColumns, ProjectStoredValues(childTable, newRow), childTable.Heap);
            tracking?.RecordUpdate(context.Batch, childTable, keyOrdinals, oldRow, newRow, trackedColumns, setsKey, ref keyMoves);
            ChangeDataCapture.Update(context.Batch, childTable, oldRow, newRow, several: matching.Count > 1, ref capturedMoves);
            RewriteRowAt(context, childTable, pageIndex, slotIndex, rewritten, undoLog, rowLocked: true);
            IndexUsageAccounting.NoteWrite(context.Batch, childTable, WriteKind.Update, 1, fk.ChildColumnOrdinals);
            ClusteredScan.NoteKeyAssignment(childTable, fk.ChildColumnOrdinals, (pageIndex, slotIndex), undoLog);
            EnforceLandedRowChecks(childTable, newRow, context.Batch, verb, new(fk.ChildColumnOrdinals));
            newPairs.Add((oldRow, newRow));
        }
        if (mode == CascadeWriteMode.SetDefault)
            RequireDefaultedParents(fk, newPairs, context, verb);
        tracking?.RecordKeyMoves(context.Batch, childTable, keyMoves);
        ChangeDataCapture.Updated(context.Batch, childTable, capturedMoves);
        NoteColumnsAssigned(context.Batch, childTable, fk.ChildColumnOrdinals, newPairs.Count);
        // Recurse: the child rows just got their FK columns rewritten — if
        // those columns are themselves a key referenced by another FK, that
        // FK's UPDATE action fires. Under a parent's DELETE too, the change to
        // the child is an UPDATE.
        NoteCascadeUpdate(childTable, fk.ChildColumnOrdinals, newPairs, context);
        EnforceIncomingFkOnUpdate(childTable, newPairs, context, depth + 1);
    }

    /// <summary>
    /// <see cref="NoteCascade"/> for a cascade's update: <c>deleted</c> carries the
    /// pre-cascade images and <c>inserted</c> the rewritten ones, with
    /// <c>COLUMNS_UPDATED()</c> naming the FK columns the action moved.
    /// </summary>
    private static void NoteCascadeUpdate(
        HeapTable childTable,
        int[] changedOrdinals,
        List<(SqlValue[] OldFull, SqlValue[] NewFull)> pairs,
        ParserContext context)
    {
        if (!HasAfterTrigger(context.Batch, childTable, TriggerActions.Update))
            return;
        var oldRows = new List<SqlValue[]>(pairs.Count);
        var newRows = new List<SqlValue[]>(pairs.Count);
        foreach (var (oldFull, newFull) in pairs)
        {
            oldRows.Add(oldFull);
            newRows.Add(newFull);
        }

        NoteCascade(childTable, TriggerActions.Update, newRows, oldRows, changedOrdinals, context);
    }

    /// <summary>
    /// A <c>SET DEFAULT</c> action's rewritten child rows must still find a
    /// parent: a default no parent row carries fails the parent's statement
    /// with the child-side Msg 547 (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    private static void RequireDefaultedParents(ForeignKey fk, List<(SqlValue[] OldFull, SqlValue[] NewFull)> rewritten, ParserContext context, string verb)
    {
        foreach (var (_, newRow) in rewritten)
        {
            if (!FkTupleHasNull(fk.ChildColumnOrdinals, newRow) && !ReferencedRowExists(fk, newRow, context.Batch))
                throw BuildChildSideViolation(fk, context, verb);
        }
    }

    private static SqlValue EvaluateColumnDefault(HeapColumn column, ParserContext context)
    {
        if (column.Default is null)
            return SqlValue.Null(column.Type);
        var runtime = new RuntimeContext(name => throw SimulatedSqlException.InvalidColumnName(name), context.Batch);
        return CoerceForInsert(column.Default.Run(runtime), column);
    }
}
