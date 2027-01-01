using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// The capture of change data capture: what real's capture job reads from the
// log every few seconds is written here as each transaction commits. Every
// rule of what a change table holds was probed 2027-01-01 against SQL Server
// 2025.
partial class Simulation
{
    /// <summary>Committed transactions no change table has yet, over every database: zero for a server capturing nothing, the one check its commits pay.</summary>
    internal int CapturesQueued;

    /// <summary>The system session id the capture works under, real's being a job's.</summary>
    private const int CaptureSessionId = 30;

    /// <summary>
    /// Writes the change tables what committed transactions left queued, in
    /// transactions of the capture's own. It waits for no lock: a change table
    /// another session holds leaves its rows, and those behind them, for the
    /// next call, and so does any other error, which is none of the commit
    /// that calls this.
    /// </summary>
    internal void CaptureQueued()
    {
        if (Volatile.Read(ref this.CapturesQueued) == 0)
            return;
        foreach (var (_, database) in this.Databases)
        {
            if (database.ChangeDataCapture is { } capture && capture.Peek() is not null)
                this.CaptureQueued(database, capture);
        }
    }

    private void CaptureQueued(Database database, ChangeDataCapture capture)
    {
        // The capture's own transactions end here too.
        if (capture.Gate.IsHeldByCurrentThread)
            return;
        lock (capture.Gate)
        {
            if (capture.Peek() is null || !database.Schemas.TryGetValue(CaptureSchemaName, out var schema)
                || !schema.HeapTables.TryGetValue("lsn_time_mapping", out var mapping))
            {
                return;
            }
            using var session = new SimulatedDbConnection(this, CaptureSessionId) { LockTimeoutMillis = 0 };
            session.CurrentDatabase = database;
            using var command = new SimulatedDbCommand(this, session) { CommandText = " " };
            var batch = new BatchContext(command);
            while (capture.Peek() is { } transaction)
            {
                batch.CurrentStatement.UtcNow = transaction.EndedAt;
                try
                {
                    _ = RunMutation(batch.Parser, _ =>
                    {
                        WriteCaptured(batch, mapping, transaction);
                        return new SimulatedNonQuery(0);
                    });
                }
                catch (SimulatedSqlException)
                {
                    return;
                }
                finally
                {
                    batch.ReleaseStatementSchemaLocks();
                }
                capture.Dequeue();
            }
        }
    }

    /// <summary>
    /// One transaction's rows: for each write and each instance of its table a
    /// row, or for an update the row before and the row after, numbered
    /// through the transaction by <c>__$command_id</c>. An update that left
    /// every captured column as it was adds none, though the transaction has
    /// its <c>cdc.lsn_time_mapping</c> row all the same.
    /// </summary>
    private static void WriteCaptured(BatchContext batch, HeapTable mapping, CapturedTransaction transaction)
    {
        var commit = ChangeDataCapture.ToLsn(transaction.Commit);
        var command = 0;
        var places = new Dictionary<CapturedWrite, int>();
        for (var w = 0; w < transaction.Writes.Count; w++)
            places[transaction.Writes[w]] = w;
        for (var w = 0; w < transaction.Writes.Count; w++)
        {
            var write = transaction.Writes[w];
            var sequence = ChangeDataCapture.ToLsn(ChangeDataCapture.Following(transaction.FirstWrite, write.NumberedAs is { } place ? places[place] : w));
            foreach (var instance in write.Table.CaptureInstances)
            {
                var ordinals = Array.ConvertAll(instance.ColumnIds, id => Array.FindIndex(write.Columns, column => column.ColumnId == id));
                var changed = new bool[ordinals.Length];
                for (var c = 0; c < ordinals.Length; c++)
                {
                    changed[c] = write.Before is null || write.After is null || write.Moved
                        || (ordinals[c] is >= 0 and var at && write.Columns[at].Computed is null && !ChangeDataCapture.SameImage(write.Before[at], write.After[at]));
                }
                if (!Array.Exists(changed, static one => one))
                    continue;
                command++;
                var mask = UpdateMask(changed);
                if (write.Before is { } before)
                    WriteChange(write.After is null || write.Moved ? 1 : 3, before, large: write.After is null ? null : changed);
                if (write.Moved)
                    command++;
                if (write.After is { } after)
                    WriteChange(write.Before is null || write.Moved ? 2 : 4, after, large: null);

                void WriteChange(int operation, SqlValue[] row, bool[]? large)
                {
                    var target = instance.ChangeTable;
                    var values = new SqlValue[target.Columns.Length];
                    values[0] = commit;
                    values[1] = SqlValue.Null(target.Columns[1].Type);
                    values[2] = sequence;
                    values[3] = SqlValue.FromInt32(operation);
                    values[4] = mask;
                    for (var c = 0; c < ordinals.Length; c++)
                    {
                        var type = target.Columns[c + 5].Type;
                        var missing = ordinals[c] < 0 || write.Columns[ordinals[c]].Computed is not null
                            // A large value an update left alone isn't in the
                            // row before, and no deleted or replaced text,
                            // ntext or image value is.
                            || (operation is 1 or 3 && type.IsLegacyLob)
                            || (operation == 3 && !large![c] && (type.IsLob || SqlType.IsMaxLength(type)));
                        values[c + 5] = missing ? SqlValue.Null(type) : AsCaptured(row[ordinals[c]], type);
                    }
                    values[^1] = SqlValue.FromInt32(command);
                    InsertCaptured(batch, target, values);
                }
            }
        }
        InsertCaptured(batch, mapping,
        [
            commit,
            SqlValue.FromDateTime(transaction.BegunAt),
            SqlValue.FromDateTime(transaction.EndedAt),
            SqlValue.FromVarbinary((VarbinarySqlType)mapping.Columns[3].Type, [0, 0, (byte)(transaction.Id >> 24), (byte)(transaction.Id >> 16), (byte)(transaction.Id >> 8), (byte)transaction.Id]),
            ChangeDataCapture.ToLsn(transaction.Begin),
        ]);
    }

    // A value its change table's column can't hold, its type having been
    // changed since, is no error of the transaction that wrote it.
    private static SqlValue AsCaptured(SqlValue value, SqlType type)
    {
        if (value.IsNull || value.Type == type)
            return value.IsNull ? SqlValue.Null(type) : value;
        try
        {
            return value.CoerceTo(type);
        }
        catch (Exception unfit) when (unfit is SimulatedSqlException or OverflowException)
        {
            return SqlValue.Null(type);
        }
    }

    /// <summary>
    /// What an <c>ALTER TABLE</c> that made, changed or dropped columns of a
    /// captured table does for its instances: a row of <c>cdc.ddl_history</c>
    /// for each, and a change table's column takes the type of one it
    /// captures.
    /// </summary>
    private void NoteCapturedAlteration(BatchContext batch, HeapTable table, HeapColumn[] before)
    {
        if (table.CaptureInstances.Length == 0 || table.OwningDatabase is not { ChangeDataCapture: { } capture } database || before.AsSpan().SequenceEqual(table.Columns))
            return;
        var lsn = Hex(ChangeDataCapture.ToLsn(capture.NextLsn()));
        var text = batch.Parser.Command.SentText;
        var start = Math.Min(batch.CurrentStatement.StartIndex, text.Length);
        var command = text[start..Math.Max(start, Math.Min(batch.Parser.Token?.StartIndex ?? text.Length, text.Length))];
        command = command[..EndOfLastToken(command)].TrimEnd(';').TrimEnd();
        var statements = new System.Text.StringBuilder();
        foreach (var instance in table.CaptureInstances)
        {
            var followed = false;
            for (var c = 0; c < instance.ColumnIds.Length; c++)
            {
                var column = Array.Find(table.Columns, candidate => candidate.ColumnId == instance.ColumnIds[c]);
                var earlier = Array.Find(before, candidate => candidate.ColumnId == instance.ColumnIds[c]);
                if (column is null || earlier is null || column.Type == earlier.Type)
                    continue;
                followed = true;
                _ = statements.Append("alter table cdc.").Append(QuoteIdentifier(instance.ChangeTable.Name)).Append(" alter column ")
                    .Append(QuoteIdentifier(instance.ChangeTable.Columns[c + 5].Name)).Append(' ').Append(CapturedTypeOf(column)).Append(" null; ")
                    .Append(System.Globalization.CultureInfo.InvariantCulture, $"update cdc.captured_columns set column_type = {QuotedText(BaseTypeName(column))} where object_id = {instance.ChangeTable.ObjectId} and column_ordinal = {c + 1}; ");
            }
            _ = statements.Append(System.Globalization.CultureInfo.InvariantCulture,
                $"insert cdc.ddl_history values ({table.ObjectId}, {instance.ChangeTable.ObjectId}, {(followed ? 1 : 0)}, {QuotedText(command)}, {lsn}, '{batch.CurrentStatement.UtcNow:yyyy-MM-ddTHH:mm:ss.fff}'); ");
        }
        this.RunCaptureStatements(batch, statements.ToString(), database);
    }

    private static void InsertCaptured(BatchContext batch, HeapTable table, SqlValue[] values)
    {
        batch.AcquireBulkLoadLock(table, whole: false);
        _ = InsertRow(batch, table, RowEncoder.EncodeRow(table.StoredColumns, values, table.Heap), batch.CurrentUndoLog);
    }

    /// <summary>An update mask: a bit for each captured column, the first the lowest of the last byte.</summary>
    private static SqlValue UpdateMask(bool[] changed)
    {
        var mask = new byte[(changed.Length + 7) / 8];
        for (var c = 0; c < changed.Length; c++)
        {
            if (changed[c])
                mask[^((c / 8) + 1)] |= (byte)(1 << (c % 8));
        }
        return SqlValue.FromVarbinary(mask);
    }
}
