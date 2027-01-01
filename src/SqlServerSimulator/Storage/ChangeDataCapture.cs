using SqlServerSimulator.Parser;

namespace SqlServerSimulator.Storage;

/// <summary>
/// One capture instance of a table under change data capture: the change table
/// its rows go to and the source columns they hold.
/// </summary>
/// <param name="name">The instance's name.</param>
/// <param name="changeTable">Its change table.</param>
/// <param name="columnIds">The columns captured.</param>
/// <param name="roleName">The role whose members alone may read its changes, if any.</param>
internal sealed class CaptureInstance(string name, HeapTable changeTable, int[] columnIds, string? roleName)
{
    public readonly string Name = name;
    public readonly string? RoleName = roleName;

    /// <summary><c>cdc.&lt;name&gt;_CT</c>.</summary>
    public readonly HeapTable ChangeTable = changeTable;

    /// <summary>
    /// The captured columns' ids in the source table, in ordinal order: an
    /// update mask's bits, and the change table's columns behind its five of
    /// its own. One the source has dropped since reads NULL.
    /// </summary>
    public readonly int[] ColumnIds = columnIds;
}

/// <summary>
/// One row a statement wrote to a captured table, held in its transaction's
/// undo log until the commit hands it to <see cref="ChangeDataCapture"/>.
/// </summary>
/// <param name="table">The table written.</param>
/// <param name="columns">Its columns as they stood, which the rows are laid out by.</param>
/// <param name="before">The row an update or a delete found, full width; null for an insert.</param>
/// <param name="after">The row an insert or an update left, full width; null for a delete.</param>
/// <param name="moved">Whether an update's two rows are a delete and an insert.</param>
internal sealed class CapturedWrite(HeapTable table, HeapColumn[] columns, SqlValue[]? before, SqlValue[]? after, bool moved = false)
{
    public readonly bool Moved = moved;

    /// <summary>The write whose place among its transaction's gives this one its <c>__$seqval</c>; null is its own.</summary>
    public CapturedWrite? NumberedAs;

    public readonly HeapTable Table = table;
    public readonly HeapColumn[] Columns = columns;
    public readonly SqlValue[]? Before = before;
    public readonly SqlValue[]? After = after;
}

/// <summary>A committed transaction's writes to captured tables, under the log sequence numbers its commit drew.</summary>
internal sealed class CapturedTransaction(List<CapturedWrite> writes, ulong begin, ulong firstWrite, ulong commit, int id, DateTime begunAt, DateTime endedAt)
{
    public readonly List<CapturedWrite> Writes = writes;

    /// <summary><c>tran_begin_lsn</c>.</summary>
    public readonly ulong Begin = begin;

    /// <summary>The first write's <c>__$seqval</c>, each later one's following it.</summary>
    public readonly ulong FirstWrite = firstWrite;

    /// <summary><c>start_lsn</c>: every one of its changes carries it.</summary>
    public readonly ulong Commit = commit;

    public readonly int Id = id;
    public readonly DateTime BegunAt = begunAt;
    public readonly DateTime EndedAt = endedAt;
}

/// <summary>
/// A database's change data capture, from <c>sys.sp_cdc_enable_db</c> until
/// <c>sys.sp_cdc_disable_db</c>: the log its capture reads. Real's capture job
/// reads the transaction log every few seconds; here a commit queues its
/// writes and the change tables have them before it returns, unless another
/// session holds one of those, when the next commit or
/// <c>sys.sp_cdc_scan</c> takes up what is left.
/// </summary>
internal sealed class ChangeDataCapture(Simulation simulation)
{
    /// <summary>Held by the one session writing change tables.</summary>
    public readonly Lock Gate = new();

    private readonly Queue<CapturedTransaction> queued = new();

    /// <summary>
    /// A log sequence number without its first four bytes, which are always
    /// <see cref="Simulation.ActiveLogSequence"/>: a block and a slot of it.
    /// </summary>
    private ulong lastBlock = 0x100;

    private int lastTransactionId = 0x400;

    /// <summary>The writes one block numbers, so that a commit's slot is always past its writes'.</summary>
    private const int SlotsPerBlock = 0xFF00;

    /// <summary>A transaction committed: its writes are numbered ahead of any later one's, its locks being held still.</summary>
    public void Enqueue(List<CapturedWrite> writes, DateTime begunAt)
    {
        lock (this.queued)
        {
            var begin = NextBlock(1);
            var first = begin + 1;
            var commit = writes.Count < SlotsPerBlock ? first + (ulong)writes.Count : NextBlock((ulong)(writes.Count / SlotsPerBlock) + 1);
            this.queued.Enqueue(new(writes, begin, first, commit, ++this.lastTransactionId, begunAt, DateTime.UtcNow));
        }
        _ = Interlocked.Increment(ref simulation.CapturesQueued);
    }

    /// <summary>A log sequence number of its own: an instance's first.</summary>
    public ulong NextLsn()
    {
        lock (this.queued)
            return NextBlock(1);
    }

    private ulong NextBlock(ulong blocks)
    {
        this.lastBlock += 8 * blocks;
        return (this.lastBlock << 16) | 1;
    }

    /// <summary>The <paramref name="index"/>-th number from <paramref name="first"/>, passing over the slots a block doesn't have.</summary>
    public static ulong Following(ulong first, int index)
    {
        var slot = (int)(first & 0xFFFF) - 1 + index;
        return (((first >> 16) + (ulong)(slot / SlotsPerBlock * 8)) << 16) | (uint)((slot % SlotsPerBlock) + 1);
    }

    public CapturedTransaction? Peek()
    {
        lock (this.queued)
            return this.queued.TryPeek(out var next) ? next : null;
    }

    public void Dequeue()
    {
        lock (this.queued)
            _ = this.queued.Dequeue();
        _ = Interlocked.Decrement(ref simulation.CapturesQueued);
    }

    /// <summary>Writes where the numbering stands, for a backup: what is queued is in the change tables by the time one is taken.</summary>
    public void Write(BinaryWriter writer)
    {
        lock (this.queued)
        {
            writer.Write(this.lastBlock);
            writer.Write(this.lastTransactionId);
        }
    }

    /// <summary>Reads what <see cref="Write"/> wrote.</summary>
    public static ChangeDataCapture Read(BinaryReader reader, Simulation simulation) =>
        new(simulation) { lastBlock = reader.ReadUInt64(), lastTransactionId = reader.ReadInt32() };

    /// <summary>Drops what is queued, with the change tables it would go to.</summary>
    public void Forget()
    {
        while (this.Peek() is not null)
            this.Dequeue();
    }

    /// <summary>The <c>binary(10)</c> a number is written as.</summary>
    public static SqlValue ToLsn(ulong number)
    {
        var bytes = new byte[10];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes, Simulation.ActiveLogSequence);
        // The block's four bytes and the slot's two.
        for (var i = 0; i < 6; i++)
            bytes[9 - i] = (byte)(number >> (8 * i));
        return SqlValue.FromBinary(SqlType.GetBinary(10), bytes);
    }

    /// <summary>Records <paramref name="row"/>, a full-width row a statement inserted.</summary>
    public static void Insert(BatchContext batch, HeapTable table, SqlValue[] row)
    {
        if (table.CaptureInstances.Length == 0)
            return;
        CheckLargeValues(batch, table, null, row);
        Record(batch, table, null, row);
    }

    /// <summary>Records the delete of <paramref name="row"/>, a full-width row.</summary>
    public static void Delete(BatchContext batch, HeapTable table, SqlValue[] row)
    {
        if (table.CaptureInstances.Length != 0)
            Record(batch, table, row, null);
    }

    /// <summary>
    /// Records an update of one row. One that changed its primary key is a
    /// delete and an insert, as is every row of a statement that changed some
    /// unique key of one of its several rows. Of several rows each is handed
    /// back through <paramref name="held"/>, so that the statement records all
    /// its deletes ahead of its inserts (probed 2027-01-01 against SQL Server
    /// 2025).
    /// </summary>
    public static void Update(BatchContext batch, HeapTable table, SqlValue[] before, SqlValue[] after, bool several, ref List<(SqlValue[] Before, SqlValue[] After)>? held)
    {
        if (table.CaptureInstances.Length == 0)
            return;
        CheckLargeValues(batch, table, before, after);
        if (several || MovesKey(table, before, after, several))
            (held ??= []).Add(((SqlValue[])before.Clone(), (SqlValue[])after.Clone()));
        else
            Record(batch, table, before, after);
    }

    /// <summary>Records the rows <see cref="Update"/> held back.</summary>
    public static void Updated(BatchContext batch, HeapTable table, List<(SqlValue[] Before, SqlValue[] After)>? held)
    {
        if (held is null || batch.CurrentUndoLog is not { } log)
            return;
        if (held.Count > 1 && !held.Exists(row => MovesKey(table, row.Before, row.After, several: true)))
        {
            foreach (var (before, after) in held)
                log.RecordCapture(new(table, table.Columns, before, after));
            return;
        }
        if (held.Count == 1)
        {
            log.RecordCapture(new(table, table.Columns, held[0].Before, held[0].After, moved: MovesKey(table, held[0].Before, held[0].After, several: false)));
            return;
        }
        var writes = new CapturedWrite[held.Count * 2];
        for (var i = 0; i < held.Count; i++)
        {
            writes[i] = new(table, table.Columns, held[i].Before, null);
            writes[held.Count + i] = new(table, table.Columns, null, held[i].After) { NumberedAs = writes[i] };
        }
        NumberByClusteredKey(table, writes);
        foreach (var write in writes)
            log.RecordCapture(write);
    }

    /// <summary>
    /// Numbers the deletes and inserts of a moved clustered key in the key's
    /// order, a delete and an insert of one key sharing a number, so that
    /// reading them by number never meets a key twice; where the clustered key
    /// stayed, an insert keeps its delete's (probed 2027-01-01 against SQL
    /// Server 2025).
    /// </summary>
    private static void NumberByClusteredKey(HeapTable table, CapturedWrite[] writes)
    {
        int[] key = [];
        foreach (var constraint in table.KeyConstraints)
        {
            if (constraint.IsClustered)
                key = constraint.FullOrdinals;
        }
        foreach (var index in table.Indexes)
        {
            if (index is { IsClustered: true, IsColumnstore: false })
                key = index.KeyFullOrdinals;
        }
        var half = writes.Length / 2;
        if (!Enumerable.Range(0, half).Any(i => Array.Exists(key, ordinal => !SameImage(writes[i].Before![ordinal], writes[half + i].After![ordinal]))))
            return;
        var byKey = Array.ConvertAll(writes, write => (Write: write, Key: Array.ConvertAll(key, ordinal => (write.Before ?? write.After)![ordinal])));
        // Stable, so that a key's delete stays ahead of its insert.
        var ordered = byKey.OrderBy(static entry => entry.Key, Comparer<SqlValue[]>.Create(static (x, y) => Selection.CompareKeyTuples(x, y))).ToArray();
        // Each half goes by the key too.
        var (deletes, inserts) = (0, half);
        foreach (var (write, _) in ordered)
            writes[write.After is null ? deletes++ : inserts++] = write;
        var number = -1;
        for (var i = 0; i < ordered.Length; i++)
        {
            if (i == 0 || Selection.CompareKeyTuples(ordered[i - 1].Key, ordered[i].Key) != 0)
                number++;
            ordered[i].Write.NumberedAs = writes[number];
        }
    }

    /// <summary>Whether an instance of <paramref name="table"/> captures <paramref name="column"/>.</summary>
    public static bool Captures(HeapTable table, HeapColumn column) =>
        Array.Exists(table.CaptureInstances, instance => instance.ColumnIds.Contains(column.ColumnId));

    /// <summary>
    /// Refuses a large value longer than the server's <c>max text repl
    /// size</c> in a column some instance captures, where the write set it.
    /// </summary>
    private static void CheckLargeValues(BatchContext batch, HeapTable table, SqlValue[]? before, SqlValue[] after)
    {
        for (var c = 0; c < table.Columns.Length; c++)
        {
            var column = table.Columns[c];
            if (!column.IsLob || after[c].IsNull || !Captures(table, column))
                continue;
            var length = Parser.Expressions.DataLength.ByteCount(after[c]);
            if (batch.Connection.Simulation.MaxTextReplSize is >= 0 and var limit && length > limit && (before is null || !SameImage(before[c], after[c])))
                throw SimulatedSqlException.CdcLargeValueTooLong(length, limit);
        }
    }

    private static void Record(BatchContext batch, HeapTable table, SqlValue[]? before, SqlValue[]? after) =>
        batch.CurrentUndoLog?.RecordCapture(new(table, table.Columns, (SqlValue[]?)before?.Clone(), (SqlValue[]?)after?.Clone()));

    private static bool MovesKey(HeapTable table, SqlValue[] before, SqlValue[] after, bool several)
    {
        foreach (var constraint in table.KeyConstraints)
        {
            if ((several || constraint.Kind == KeyConstraintKind.PrimaryKey) && Differs(constraint.FullOrdinals))
                return true;
        }
        if (several)
        {
            foreach (var index in table.Indexes)
            {
                if (index.IsUnique && Differs(index.KeyFullOrdinals))
                    return true;
            }
        }
        return false;

        bool Differs(int[] key) => Array.Exists(key, ordinal => !SameImage(before[ordinal], after[ordinal]));
    }

    /// <summary>
    /// Whether two values of one column are stored alike, which is all an
    /// update has to do for its column to be no change: one of case alone is a
    /// change, whatever the collation.
    /// </summary>
    public static bool SameImage(SqlValue before, SqlValue after) =>
        before.IsNull || after.IsNull
            ? before.IsNull && after.IsNull
            : RowEncoder.EncodeRow([before.Type], [before]).AsSpan().SequenceEqual(RowEncoder.EncodeRow([before.Type], [after.Type == before.Type ? after : after.CoerceTo(before.Type)]));
}
