using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

/// <summary>
/// Tabular query result over one of two row representations: encoded
/// <c>byte[]</c> rows in the page-row format (the niche producers — set ops,
/// TVFs, OPENJSON, views, …), or already-projected <see cref="SqlValue"/>[]
/// rows (the FROM-bearing SELECT projection path). The <c>SqlValue[]</c> form
/// travels to the client as it is — <see cref="MaterializeRows"/> keeps the
/// producer's form at the statement boundary and <see cref="CreateCursor"/>
/// serves its cells directly — so a projecting SELECT stops encoding each row
/// into a page image the reader would decode straight back. The one thing the
/// page image did that the values don't is the encoder's lossy narrowing of
/// character data an ANSI code page can't carry, which
/// <c>RowEncoder.StorageForm</c> applies per cell for the columns that can
/// suffer it. <see cref="RowBytes"/> stays available for the byte-consuming
/// paths (INSERT…SELECT, set-op operands, subqueries, FOR XML / FOR JSON,
/// cursors); it encodes the <see cref="SqlValue"/>[] form lazily, so those
/// callers pay exactly what they did before.
/// </summary>
internal sealed class SimulatedSqlResultSet : SimulatedQueryResult
{
    private readonly SqlType[] schema;
    private readonly string[] columnNames;
    private IEnumerable<byte[]>? rowBytes;
    private IEnumerable<SqlValue[]>? rowValues;

    /// <summary>
    /// <paramref name="recordsAffected"/> is set only by a DML statement whose
    /// <c>OUTPUT</c> clause returns rows to the client: the statement reports
    /// what it changed as well as what it returned. Left at <c>-1</c>
    /// everywhere else, where the row count is a returned-row count.
    /// </summary>
    public SimulatedSqlResultSet(SqlType[] schema, string[] columnNames, IEnumerable<byte[]> rowBytes, int recordsAffected = -1)
        : base(recordsAffected)
    {
        this.schema = schema;
        this.columnNames = columnNames;
        this.rowBytes = rowBytes;
    }

    public SimulatedSqlResultSet(SqlType[] schema, string[] columnNames, IEnumerable<SqlValue[]> rowValues)
    {
        this.schema = schema;
        this.columnNames = columnNames;
        this.rowValues = rowValues;
    }

    public override string[] ColumnNames => this.columnNames;

    public override SqlType[] Schema => this.schema;

    public IEnumerable<byte[]> RowBytes => this.rowBytes
        ?? this.rowValues!.Select(values => RowEncoder.EncodeRow(this.schema, values));

    /// <summary>
    /// The mirror of <see cref="RowBytes"/> for the callers that want cells
    /// rather than a page image — <c>SELECT … INTO</c>, which re-encodes each
    /// row against the destination's own columns. Where the producer already
    /// projected <see cref="SqlValue"/>[] this hands those rows over untouched,
    /// so the statement stops paying an encode <em>and</em> a decode per row to
    /// arrive back at the values the projection computed; a byte-producing
    /// source decodes exactly as the caller used to.
    /// </summary>
    public IEnumerable<SqlValue[]> RowValues => this.rowValues
        ?? this.rowBytes!.Select(bytes => RowDecoder.DecodeRow(this.schema, bytes));

    /// <summary>
    /// Caps the row sequence at the session's <c>SET ROWCOUNT</c> value, doing
    /// nothing when the option is off (<c>0</c>). Applied to a statement's own
    /// result — the top-level SELECT, the source a <c>SELECT … INTO</c> or an
    /// <c>INSERT … SELECT</c> consumes, a <c>MERGE</c>'s USING source — rather
    /// than to the inner plans a join or subquery drives, matching real, where
    /// the cap is on what the statement returns or changes. The wrap is lazy,
    /// so a capped statement stops producing rows at the cap instead of
    /// producing them all and discarding the tail.
    /// </summary>
    public SimulatedSqlResultSet WithRowCountLimit(long limit)
    {
        if (limit <= 0)
            return this;
        var take = (int)Math.Min(limit, int.MaxValue);
        if (this.rowValues is { } values)
            this.rowValues = values.Take(take);
        else
            this.rowBytes = this.rowBytes!.Take(take);
        return this;
    }

    /// <summary>
    /// Replaces each masked column's values as the rows stream out (see
    /// <c>DataMasking</c>). The rows switch to the <see cref="SqlValue"/>[]
    /// form, since a masked fixed-length value is sent shorter than its type.
    /// </summary>
    internal SimulatedSqlResultSet WithMaskedColumns(MaskingFunction?[] functions)
    {
        var schema = this.schema;
        var rows = this.rowValues ?? this.rowBytes!.Select(bytes => RowDecoder.DecodeRow(schema, bytes));
        this.rowValues = rows.Select(row => Parser.DataMasking.MaskRow(row, functions, schema));
        this.rowBytes = null;
        return this;
    }

    /// <summary>Set once the rows are an <c>INSERT … EXEC</c>'s, of its target's width and types (<see cref="InsertExecTarget.Take"/>).</summary>
    internal bool TakenByInsertExec;

    /// <summary>
    /// Passes each row through <paramref name="convert"/> as the rows stream
    /// out, in the <see cref="SqlValue"/>[] form, whose values then answer to
    /// the types the conversion produces rather than <see cref="Schema"/>.
    /// </summary>
    internal SimulatedSqlResultSet WithConvertedRows(Func<SqlValue[], SqlValue[]> convert)
    {
        var schema = this.schema;
        var rows = this.rowValues ?? this.rowBytes!.Select(bytes => RowDecoder.DecodeRow(schema, bytes));
        this.rowValues = rows.Select(convert);
        this.rowBytes = null;
        return this;
    }

    /// <summary>
    /// Drains the row sequence into a list, keeping whichever form the producer
    /// yielded, and reports the row count. The dispatch loop calls this at the
    /// statement boundary — statement atomicity requires the rows be produced
    /// before the next statement runs, and <c>@@ROWCOUNT</c> requires the count
    /// — so a projecting SELECT holds <see cref="SqlValue"/> rows from here to
    /// the client instead of a page image it would decode straight back.
    /// </summary>
    /// <remarks>
    /// A row that raises leaves the rows before it in place, so a statement
    /// its own error cut short can still send them (see <see cref="EndedByError"/>).
    /// </remarks>
    public int MaterializeRows()
    {
        if (this.rowValues is { } values)
        {
            if (values is List<SqlValue[]> ready)
                return ready.Count;
            List<SqlValue[]> list = [];
            this.rowValues = list;
            foreach (var row in values)
                list.Add(row);
            return list.Count;
        }

        if (this.rowBytes is List<byte[]> readyBytes)
            return readyBytes.Count;
        List<byte[]> bytes = [];
        var source = this.rowBytes!;
        this.rowBytes = bytes;
        foreach (var row in source)
            bytes.Add(row);
        return bytes.Count;
    }

    /// <summary>
    /// Runs the row sequence to its end and gives each variable of
    /// <paramref name="assigned"/> the last row's value at its place, an
    /// earlier row's being assigned over; no row assigns nothing. One copying
    /// another variable (<see cref="Parser.Expressions.AssignmentExpression.Copies"/>)
    /// takes what that one holds as the row is assigned, so then every row's
    /// are made. Rows a sort finds are to be assigned one by one
    /// (<see cref="Parser.StatementContext.AssigningSort"/>) have been as they
    /// were run. Reports the row count.
    /// </summary>
    internal int AssignLastRow(Parser.Expressions.AssignmentExpression?[] assigned, Parser.BatchContext batch)
    {
        // One that converts what it copies is computed as any value is.
        var copies = Array.ConvertAll(assigned, assignment => assignment?.Copies is { } copied && batch.GetVariableSlot(copied) is var slot
            && slot.DeclaredType.Equals(assignment.DeclaredType) && slot.DeclaredMaxLength == assignment.DeclaredMaxLength ? copied : null);
        var everyRow = Array.Exists(copies, static copied => copied is not null);
        // Every row is computed before the first is assigned.
        var rows = everyRow ? new List<SqlValue[]>() : null;
        var count = 0;
        SqlValue[]? last = null;
        foreach (var row in this.RowValues)
        {
            last = row;
            rows?.Add(row);
            count++;
        }
        if (last is null || batch.CurrentStatement is { AssigningSort: not null, AssignsAtEnd: false })
            return count;
        if (rows is null)
            Assign(last);
        else
            rows.ForEach(Assign);
        return count;

        void Assign(SqlValue[] row)
        {
            for (var i = 0; i < assigned.Length; i++)
            {
                if (assigned[i] is not { } assignment)
                    continue;
                batch.GetVariableSlot(assignment.VariableName).Assign(copies[i] is { } copied ? batch.GetVariableSlot(copied).Value : row[i]);
            }
        }
    }

    /// <summary>
    /// Runs the row sequence to its end without keeping it, reporting the row
    /// count: a variable-assigning <c>SELECT</c>'s rows are its assignments
    /// run, and keeping them would keep every value its variables held on the
    /// way, which for <c>SELECT @v = @v + s FROM t</c> is every prefix of the
    /// string it builds.
    /// </summary>
    public int DrainRows()
    {
        var count = 0;
        if (this.rowValues is { } values)
        {
            foreach (var _ in values)
                count++;
        }
        else
        {
            foreach (var _ in this.rowBytes!)
                count++;
        }
        return count;
    }

    /// <summary>
    /// The innermost <c>WITH RESULT SETS</c> sink the statement producing
    /// these rows sent them through, converting them as it produced them, so
    /// the <c>EXECUTE</c> of that sink and of every sink enclosing it passes
    /// them on as they are; null for rows no statement sent that way.
    /// </summary>
    internal ResultSetsSink? SentThrough;

    /// <summary>
    /// The statement producing these rows as the client reads them, while it
    /// is (see <see cref="BeginStreaming"/>); null for rows produced whole.
    /// </summary>
    internal ResultStream? Stream;

    /// <summary>
    /// Produces the rows' first window — what real sends before its client
    /// reads anything — and, when the source ends inside it, keeps them as
    /// <see cref="MaterializeRows"/> would and answers null; otherwise the rows
    /// read on from the <see cref="ResultStream"/> answered, which the
    /// dispatch loop drives as the client reads. A row that raises leaves the
    /// rows before it in place and rethrows its error, as
    /// <see cref="MaterializeRows"/> does.
    /// </summary>
    internal ResultStream? BeginStreaming(Parser.StatementContext? statement, SimulatedDbConnection? connection)
    {
        if (this.rowValues is { } values)
        {
            if (values is List<SqlValue[]>)
                return null;
            List<SqlValue[]>? produced = null;
            // A row's error leaves the rows before it in a finally rather
            // than in a catch that rethrows the error, which would dispatch
            // it once more.
            var started = false;
            try
            {
                var stream = ResultStream<SqlValue[], ValueRowMeasure>.Start(values, this.columnNames, ValueRowMeasure.For(this.schema, this.ColumnNullability), statement, connection, out produced);
                started = true;
                if (stream is null)
                {
                    this.rowValues = produced;
                    return null;
                }
                this.rowValues = stream.Rows();
                stream.Result = this;
                return this.Stream = stream;
            }
            finally
            {
                if (!started)
                    this.rowValues = produced ?? [];
            }
        }

        if (this.rowBytes is List<byte[]>)
            return null;
        // A DML statement's OUTPUT rows measure as the wire carries them,
        // where a niche producer's measure by their page image.
        if (this.WritesAsItSends)
            return this.BeginStreaming(new EncodedValueRowMeasure(ValueRowMeasure.For(this.schema, this.ColumnNullability), this.schema), statement, connection);
        return this.BeginStreaming(default(EncodedRowMeasure), statement, connection);
    }

    private ResultStream? BeginStreaming<TMeasure>(TMeasure measure, Parser.StatementContext? statement, SimulatedDbConnection? connection)
        where TMeasure : IRowMeasure<byte[]>
    {
        List<byte[]>? producedBytes = null;
        var started = false;
        try
        {
            var byteStream = ResultStream<byte[], TMeasure>.Start(this.rowBytes!, this.columnNames, measure, statement, connection, out producedBytes);
            started = true;
            if (byteStream is null)
            {
                this.rowBytes = producedBytes;
                return null;
            }
            this.rowBytes = byteStream.Rows();
            byteStream.Result = this;
            return this.Stream = byteStream;
        }
        finally
        {
            if (!started)
                this.rowBytes = producedBytes ?? [];
        }
    }

    /// <summary>
    /// <see cref="BeginStreaming"/> for rows already produced — a DML
    /// statement's <c>OUTPUT</c> rows, which it wrote before sending — whose
    /// sending a cancel can still end (<see cref="ResultStream.PendingWrite"/>).
    /// </summary>
    internal ResultStream? BeginStreamingProduced(Parser.BatchContext batch)
    {
        if (this.rowBytes is not { } rows)
            return null;
        var stream = ResultStream<byte[], EncodedRowMeasure>.Start(WatchingCancellation(rows, batch), this.columnNames, default, statement: null, connection: null, out var first);
        if (stream is null)
        {
            this.rowBytes = first;
            return null;
        }
        this.rowBytes = stream.Rows();
        stream.Result = this;
        return this.Stream = stream;
    }

    private static IEnumerable<byte[]> WatchingCancellation(IEnumerable<byte[]> rows, Parser.BatchContext batch)
    {
        foreach (var row in rows)
        {
            batch.ThrowIfCancelled();
            yield return row;
        }
    }

    /// <summary>
    /// Set by a DML statement's executor whose <c>OUTPUT</c> rows write as
    /// they are produced: the rows are its pipeline, each one's write running
    /// as it is read, which <c>Simulation.RunMutation</c> sends.
    /// </summary>
    public bool WritesAsItSends;

    /// <summary>Puts <paramref name="rows"/>, in the page-row form, in place of the rows.</summary>
    internal void ReplaceRows(IEnumerable<byte[]> rows)
    {
        this.rowBytes = rows;
        this.rowValues = null;
    }

    /// <summary>
    /// Set when the statement's own error cut these rows short. Real sends a
    /// SELECT's column metadata and each row as it produces it, so the rows
    /// before the failing one reach the client and the error arrives before
    /// the result set ends: the client's <c>Read</c> after the last row
    /// throws it (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    public bool EndedByError;

    /// <summary>
    /// Set with <see cref="EndedByError"/> when a TRY frame caught that error,
    /// so it never reaches the client: the result set ends with a count of 0
    /// and whatever error comes next is a later statement's (probed 2026-09-26
    /// against SQL Server 2025).
    /// </summary>
    public bool ErrorCaught;

    /// <summary>
    /// The row count the statement reports when it isn't the rows returned —
    /// a streamed FOR JSON / FOR XML document counts the rows it serialized —
    /// else <c>-1</c>.
    /// </summary>
    public int ReportedRowCount = -1;

    /// <inheritdoc/>
    internal override long ClientBytes(long cap)
    {
        // Fixed-width rows bound the total by their count alone.
        long rowWidth = 0;
        foreach (var type in this.schema)
        {
            if (!type.IsFixedLength)
            {
                rowWidth = -1;
                break;
            }
            rowWidth += 1 + type.FixedLength;
        }
        long total = 0;
        switch (this.rowBytes, this.rowValues)
        {
            case (List<byte[]> bytes, _) when rowWidth >= 0:
                return bytes.Count * rowWidth;
            case (_, List<SqlValue[]> values) when rowWidth >= 0:
                return values.Count * rowWidth;
            case (List<byte[]> bytes, _):
                foreach (var row in bytes)
                {
                    if ((total += row.Length) > cap)
                        break;
                }
                break;
            case (_, List<SqlValue[]> values):
                foreach (var row in values)
                {
                    foreach (var value in row)
                        total += value.ClientSizeEstimate;
                    if (total > cap)
                        break;
                }
                break;
            default:
                return long.MaxValue;
        }
        return total;
    }

    public override RowCursor CreateCursor() => this.rowValues is { } values
        ? new ValueArrayCursor(this.schema, values.GetEnumerator())
        : new SqlValueCursor(this.schema, this.rowBytes!.GetEnumerator());

    /// <summary>
    /// Cursor over already-projected <see cref="SqlValue"/>[] rows — the
    /// indexer serves the stored value, no per-cell decode, past the one
    /// narrowing the storage form would have applied (see
    /// <c>RowEncoder.NarrowingColumns</c>: only a column whose ANSI code page
    /// can fold a character carries any per-cell work, and most schemas carry
    /// none at all). Shares the peek-and-buffer <see cref="HasRows"/> shape with
    /// <see cref="SqlValueCursor"/>.
    /// </summary>
    private sealed class ValueArrayCursor(SqlType[] schema, IEnumerator<SqlValue[]> source) : RowCursor
    {
        private readonly bool[]? narrowing = RowEncoder.NarrowingColumns(schema);
        private SqlValue[]? buffered;
        private SqlValue[]? current;
        private bool peeked;
        private bool sourceDone;
        private bool everHadRows;

        public override int FieldCount => schema.Length;

        public override bool HasRows
        {
            get
            {
                if (everHadRows)
                    return true;
                if (peeked || sourceDone)
                    return false;
                peeked = true;
                if (source.MoveNext())
                {
                    buffered = source.Current;
                    everHadRows = true;
                    return true;
                }
                sourceDone = true;
                return false;
            }
        }

        public override bool MoveNext()
        {
            if (buffered is not null)
            {
                current = buffered;
                buffered = null;
                return true;
            }
            if (sourceDone)
            {
                current = null;
                return false;
            }
            peeked = true;
            if (source.MoveNext())
            {
                current = source.Current;
                everHadRows = true;
                return true;
            }
            sourceDone = true;
            current = null;
            return false;
        }

        public override SqlValue this[int ordinal] => current is null
            ? throw SimulatedDbDataReader.NoCurrentRow()
            : narrowing is null || !narrowing[ordinal]
                ? current[ordinal]
                : RowEncoder.StorageForm(current[ordinal], schema[ordinal]);

        protected override void DisposeCore() => source.Dispose();
    }

    /// <summary>
    /// Cursor over a result-set's row bytes. Owns a single-row lookahead so
    /// <see cref="HasRows"/> can peek the source without disturbing the
    /// row stream the consumer reads via <see cref="MoveNext"/>.
    /// </summary>
    /// <remarks>
    /// State (after each public call): <c>peeked</c> records whether the
    /// source has been advanced once for HasRows; <c>buffered</c> holds
    /// that peeked row until MoveNext serves it; <c>current</c> holds the
    /// row last served to the consumer (decoded by the indexer);
    /// <c>everHadRows</c> is the sticky bit HasRows reads after consumption.
    /// SqlClient's HasRows uses a TDS-token peek; this cursor's source has
    /// no token discriminator, so peek-and-buffer is the natural analog.
    /// </remarks>
    private sealed class SqlValueCursor(SqlType[] schema, IEnumerator<byte[]> source) : RowCursor
    {
        private readonly HeapColumn[] columns = RowDecoder.ColumnsFor(schema);
        private byte[]? buffered;
        private byte[]? current;
        private bool peeked;
        private bool sourceDone;
        private bool everHadRows;

        public override int FieldCount => schema.Length;

        public override bool HasRows
        {
            get
            {
                if (everHadRows)
                    return true;
                if (peeked || sourceDone)
                    return false;
                peeked = true;
                if (source.MoveNext())
                {
                    buffered = source.Current;
                    everHadRows = true;
                    return true;
                }
                sourceDone = true;
                return false;
            }
        }

        public override bool MoveNext()
        {
            if (buffered is not null)
            {
                current = buffered;
                buffered = null;
                return true;
            }
            if (sourceDone)
            {
                current = null;
                return false;
            }
            peeked = true;
            if (source.MoveNext())
            {
                current = source.Current;
                everHadRows = true;
                return true;
            }
            sourceDone = true;
            current = null;
            return false;
        }

        public override SqlValue this[int ordinal] => current is null
            ? throw SimulatedDbDataReader.NoCurrentRow()
            : RowDecoder.DecodeColumn(columns, current, ordinal);

        protected override void DisposeCore() => source.Dispose();
    }
}
