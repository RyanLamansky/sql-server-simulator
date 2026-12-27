using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;
using StoredIndex = SqlServerSimulator.Storage.Index;

namespace SqlServerSimulator;

// The unique indexes of indexed views, judged by the keys a statement's rows
// give each view and take from it.
partial class Simulation
{
    // Past this many keys a statement locks a view's every key at once where
    // nobody holds one, as real escalates.
    private const int ViewKeysLockedApart = 5000;

    /// <summary>
    /// Notes a row of <paramref name="table"/> the running statement has
    /// written, as it stood <paramref name="before"/> and stands
    /// <paramref name="after"/>, null for a row inserted or deleted, where the
    /// table has indexed views (<see cref="BatchContext.IndexedViewWrites"/>).
    /// </summary>
    private static void NoteIndexedViewWrite(BatchContext batch, HeapTable table, (int Page, int Slot) address, SqlValue[]? before, SqlValue[]? after)
    {
        if (table.DependentIndexedViews.IsEmpty)
            return;
        var writes = batch.IndexedViewWrites ??= new(ReferenceEqualityComparer.Instance);
        if (!writes.TryGetValue(table, out var rows))
            writes[table] = rows = [];
        rows[address] = (rows.TryGetValue(address, out var noted) ? noted.Before : before, after);
    }

    /// <summary>
    /// Judges the unique indexes of every view over the rows the statement has
    /// noted so far: takes X on each key they give a view or take from it, to
    /// the transaction's end, waiting for whoever holds it, and raises
    /// <strong>Msg 2601</strong>, naming the view, its index and the key, for one
    /// given that another row of the view has. The error propagates, and
    /// <c>RunMutation</c>'s undo log rolls the statement back.
    /// </summary>
    internal static void EnforceNotedIndexedViews(BatchContext batch)
    {
        if (batch.IndexedViewWrites is not { } writes)
            return;
        batch.IndexedViewWrites = null;
        var judged = new HashSet<View>(ReferenceEqualityComparer.Instance);
        foreach (var (table, _) in writes)
        {
            foreach (var view in table.DependentIndexedViews.ToArray())
            {
                if (judged.Add(view))
                    batch.Connection.Simulation.JudgeIndexedView(batch, view, writes);
            }
        }
    }

    private void JudgeIndexedView(BatchContext batch, View view, Dictionary<HeapTable, Dictionary<(int Page, int Slot), (SqlValue[]? Before, SqlValue[]? After)>> writes)
    {
        var indexes = view.Indexes.FindAll(static index => index is { IsUnique: true, IsDisabled: false });
        if (indexes.Length == 0)
            return;
        List<HeapTable> written = [];
        foreach (var (table, _) in writes)
        {
            if (Array.IndexOf(view.ReferencedBaseTables, table) >= 0)
                written.Add(table);
        }

        // One table's rows show in the view as its body over them alone does,
        // but for a group's values, of which they are a part.
        SqlType[] schema;
        List<byte[]> given, taken;
        if (written is [var only])
        {
            (schema, given) = this.ViewRows(batch, view, only, writes[only], static row => row.After);
            (_, taken) = this.ViewRows(batch, view, only, writes[only], static row => row.Before);
        }
        else
        {
            // Each table's rows wait for those other sessions are writing in the
            // rest that they join to, which would come to the view uncounted.
            foreach (var table in written)
            {
                _ = this.ViewRows(batch, view, table, writes[table], static row => row.After);
                _ = this.ViewRows(batch, view, table, writes[table], static row => row.Before);
            }
            (schema, given, taken) = this.ViewAroundWrites(batch, view, writes);
        }
        CancelRowsInBoth(given, taken);
        if (given.Count + taken.Count == 0)
            return;

        var keyed = Array.FindAll(indexes, index => !HoldsGroupValue(view, index));
        LockViewKeys(batch, view, keyed, schema, [.. given, .. taken]);
        var valued = Array.FindAll(indexes, index => HoldsGroupValue(view, index));
        if (valued.Length != 0)
        {
            // Nobody else settles a change of these groups any more, so what
            // they came from and to is there to read.
            var (_, after, before) = this.ViewAroundWrites(batch, view, writes);
            var groups = new HashSet<SqlValueKey>();
            var clustered = view.Indexes.Find(static index => index.IsClustered)!;
            foreach (var row in given.Concat(taken))
                _ = groups.Add(new(ViewKeyOf(clustered, schema, row)));
            given = after.FindAll(row => groups.Contains(new(ViewKeyOf(clustered, schema, row))));
            taken = before.FindAll(row => groups.Contains(new(ViewKeyOf(clustered, schema, row))));
            CancelRowsInBoth(given, taken);
            LockViewKeys(batch, view, valued, schema, [.. given, .. taken]);
        }
        if (given.Count == 0)
            return;

        // The keys given are the statement's alone by now: whoever else is about
        // to give the view one, or take one away, waits to be judged.
        var (_, rows, _) = this.ViewAroundWrites(batch, view, undoing: null);
        foreach (var index in indexes)
        {
            var counts = new Dictionary<SqlValueKey, int>();
            foreach (var row in given)
                counts[new(ViewKeyOf(index, schema, row))] = 0;
            foreach (var row in rows)
            {
                var key = new SqlValueKey(ViewKeyOf(index, schema, row));
                if (counts.TryGetValue(key, out var count))
                    counts[key] = count + 1;
            }
            foreach (var row in given)
            {
                var key = ViewKeyOf(index, schema, row);
                if (counts[new(key)] > 1)
                    throw SimulatedSqlException.ViolationOfUniqueIndex(index.Name, $"{view.Schema.Name}.{view.Name}", FormatIndexKeyValues(key));
            }
        }
    }

    /// <summary>Whether <paramref name="index"/> is keyed by a value the view computes over a group's rows, and not by the group alone.</summary>
    private static bool HoldsGroupValue(View view, StoredIndex index) =>
        view.GroupsRows && !index.IsClustered && Array.Exists(index.KeyColumns, column => !ViewColumnPassesThrough(view, column.StorageOrdinal));

    // The view's rows over one image of the written rows of `table` alone.
    private (SqlType[] Schema, List<byte[]> Rows) ViewRows(
        BatchContext batch, View view, HeapTable table, Dictionary<(int Page, int Slot), (SqlValue[]? Before, SqlValue[]? After)> rows, Func<(SqlValue[]? Before, SqlValue[]? After), SqlValue[]?> image)
    {
        var images = new List<SqlValue[]>(rows.Count);
        foreach (var (_, row) in rows)
        {
            if (image(row) is { } values)
                images.Add(values);
        }
        var standIns = new Dictionary<HeapTable, HeapTable>(ReferenceEqualityComparer.Instance) { [table] = StandInFor(table, images) };
        return this.MaterializeViewForEnforcement(batch, view, new(standIns, dirty: false));
    }

    /// <summary>
    /// The view's rows over what is committed and the transaction's own, after
    /// the writes of <paramref name="undoing"/>, the statement's, and, given
    /// those, before them. A row another session is writing counts as it last was
    /// committed: read as it stands, one deleted but not judged yet left its key
    /// for the taking, and a rollback then brought it back beside the taker's.
    /// Both come of one reading of each table: a row another session committed
    /// between two, alike one the statement gives the view, would have cancelled
    /// it out of what is judged.
    /// </summary>
    private (SqlType[] Schema, List<byte[]> After, List<byte[]> Before) ViewAroundWrites(
        BatchContext batch, View view, Dictionary<HeapTable, Dictionary<(int Page, int Slot), (SqlValue[]? Before, SqlValue[]? After)>>? undoing)
    {
        // A table nobody else writes is read where it is, unless one has begun
        // to by the time it has been.
        for (var copied = false; ; copied = true)
        {
            var asItStands = new List<(HeapTable Table, long Generation)>();
            var after = new Dictionary<HeapTable, HeapTable>(ReferenceEqualityComparer.Instance);
            var before = new Dictionary<HeapTable, HeapTable>(ReferenceEqualityComparer.Instance);
            foreach (var table in view.ReferencedBaseTables)
            {
                batch.AcquireCheckedTableIntent(table);
                var undone = undoing?.GetValueOrDefault(table);
                var generation = Volatile.Read(ref table.Heap.MutationGeneration);
                if (!copied && undone is null && !IsWrittenByOthers(batch, table))
                {
                    asItStands.Add((table, generation));
                    continue;
                }
                var rows = CommittedRows(batch, table);
                before[table] = after[table] = StandInFor(table, [.. rows.Values]);
                if (undone is null)
                    continue;
                foreach (var (address, (old, _)) in undone)
                {
                    if (old is null)
                        _ = rows.Remove(address);
                    else
                        rows[address] = old;
                }
                before[table] = StandInFor(table, [.. rows.Values]);
            }
            var (schema, given) = this.MaterializeViewForEnforcement(batch, view, new(after, dirty: true));
            var taken = undoing is null ? [] : this.MaterializeViewForEnforcement(batch, view, new(before, dirty: true)).Rows;
            if (asItStands.TrueForAll(static read => Volatile.Read(ref read.Table.Heap.MutationGeneration) == read.Generation))
                return (schema, given, taken);
        }
    }

    private static bool IsWrittenByOthers(BatchContext batch, HeapTable table)
    {
        if (!BatchContext.HasWriters(table))
            return false;
        var session = batch.Connection.LockOwner;
        foreach (var (owner, _) in table.SupersededKeyImages)
        {
            if (!ReferenceEquals(owner, session))
                return true;
        }
        foreach (var (_, resource) in table.RowLocks)
        {
            if (resource.InsertedBy is { } inserter && !ReferenceEquals(inserter, session))
                return true;
        }
        return false;
    }

    // Taken in under the heap's latch, a write noting the row it changes ahead
    // of changing it there.
    private static Dictionary<(int Page, int Slot), SqlValue[]> CommittedRows(BatchContext batch, HeapTable table)
    {
        var session = batch.Connection.LockOwner;
        var images = new Dictionary<(int Page, int Slot), byte[]>();
        using (table.Heap.EnterLatch())
        {
            foreach (var (page, slot, bytes) in table.Heap.EnumerateRowsWithAddress())
            {
                if (!(table.RowLocks.TryGetValue((page, slot), out var resource) && resource.InsertedBy is { } inserter && !ReferenceEquals(inserter, session)))
                    images[(page, slot)] = bytes;
            }
            foreach (var (address, superseded) in table.SupersededRows(session))
                images[address] = superseded.Image;
        }
        var rows = new Dictionary<(int Page, int Slot), SqlValue[]>(images.Count);
        foreach (var (address, bytes) in images)
            rows[address] = DecodeFullRow(table, bytes);
        return rows;
    }

    private static HeapTable StandInFor(HeapTable table, List<SqlValue[]> rows)
    {
        var standIn = new HeapTable(table.Name, table.Columns, table.ObjectId, table.SchemaId, table.CreateDate, isTableVariable: true) { OwningDatabase = table.OwningDatabase };
        EncodePseudoRows(standIn, standIn.Heap, rows, reversed: false);
        return standIn;
    }

    // A row the statement took and gave back alike changes nothing in the view.
    private static void CancelRowsInBoth(List<byte[]> given, List<byte[]> taken)
    {
        if (given.Count == 0 || taken.Count == 0)
            return;
        var left = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in taken)
        {
            var bytes = Convert.ToBase64String(row);
            left[bytes] = left.GetValueOrDefault(bytes) + 1;
        }
        var both = new Dictionary<string, int>(StringComparer.Ordinal);
        _ = given.RemoveAll(row =>
        {
            var bytes = Convert.ToBase64String(row);
            if (left.GetValueOrDefault(bytes) == 0)
                return false;
            left[bytes]--;
            both[bytes] = both.GetValueOrDefault(bytes) + 1;
            return true;
        });
        _ = taken.RemoveAll(row => Convert.ToBase64String(row) is var bytes && both.GetValueOrDefault(bytes) != 0 && both[bytes]-- > 0);
    }

    private static void LockViewKeys(BatchContext batch, View view, StoredIndex[] indexes, SqlType[] schema, List<byte[]> rows)
    {
        foreach (var index in indexes)
        {
            var keys = new HashSet<SqlValueKey>();
            foreach (var row in rows)
                _ = keys.Add(new(ViewKeyOf(index, schema, row)));
            batch.LockIndexedViewKeys(view, index, keys, together: keys.Count > ViewKeysLockedApart);
        }
    }
}
