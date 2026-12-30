using System.Data;
using System.Collections;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

/// <summary>
/// <see cref="DbDataReader"/> for the simulator's command pipeline. Public
/// so consumers who downcast a base-typed <see cref="DbDataReader"/> reach
/// the simulator's concrete shape — same role <c>SqlDataReader</c> plays
/// against <c>DbDataReader</c>. Instances are produced by
/// <see cref="SimulatedDbCommand.ExecuteReader()"/>.
/// </summary>
[SuppressMessage("Design", "CA1010:Generic interface should also be implemented", Justification = "Row enumeration is base-class-driven (DbDataReader → IEnumerable), not naturally generic — matches Microsoft.Data.SqlClient.SqlDataReader.")]
public sealed class SimulatedDbDataReader : DbDataReader, IDbColumnSchemaGenerator
{
    private readonly IEnumerator<SimulatedStatementOutcome> outcomes;
    private readonly SimulatedDbConnection? connection;

    /// <summary>
    /// An outcome the constructor read past while gathering the messages that
    /// follow an error, handed to the next advance instead of the stream's.
    /// </summary>
    private SimulatedStatementOutcome? pendingOutcome;
    private SimulatedQueryResult? currentResult;
    private RowCursor cursor = EmptyCursor.Instance;

    /// <summary>
    /// The value <see cref="GetChars"/> or <see cref="GetBytes"/> last read a
    /// part of, as the client is given it: read on in small parts, an
    /// <c>xml</c>, vector or spatial value was written out whole for each.
    /// Good while the reader stands on the row it is of.
    /// </summary>
    private (RowCursor Row, int Ordinal, string? Text, byte[]? Bytes)? inParts;
    private int recordsAffected;
    private bool anyRecordsAffected;
    private CompileErrorCount compileError;
    private bool closed;

    internal SimulatedDbDataReader(IEnumerable<SimulatedStatementOutcome> outcomes, SimulatedDbConnection? connection, SimulatedDbCommand? command = null, CommandBehavior behavior = default)
    {
        this.behavior = behavior;
        this.outcomes = outcomes.GetEnumerator();
        this.connection = connection;
        this.command = command;
        _ = this.AdvanceToNextResult(initial: true);
        this.opened = true;
        connection?.TrackReader(this, this.heldWeakly);
    }

    /// <summary>Set once the reader is made: a cancel or a timeout of the stretch before is its command's to raise.</summary>
    private readonly bool opened;

    /// <summary>What the command was run for: a <see cref="CommandBehavior.SingleRow"/> or <see cref="CommandBehavior.SingleResult"/> reader reads past the rest of its batch.</summary>
    private readonly CommandBehavior behavior;

    /// <summary>Set once a <see cref="CommandBehavior.SingleRow"/> reader has given its row.</summary>
    private bool gaveSingleRow;

    /// <summary>Whether the connection names the reader only weakly (<see cref="SimulatedDbConnection.HoldReaderWeakly"/>).</summary>
    private bool heldWeakly;

    /// <summary>The command whose request this reader keeps outstanding until it has read past its end.</summary>
    private readonly SimulatedDbCommand? command;

    /// <summary>Whether <paramref name="candidate"/> is the command the reader came from.</summary>
    internal bool IsOf(SimulatedDbCommand candidate) => ReferenceEquals(this.command, candidate);

    /// <summary>Whether the batch's outcome stream has ended.</summary>
    private bool streamEnded;

    /// <summary>
    /// Records that the reader has read past the end of its batch, after which
    /// its request no longer counts as outstanding (see
    /// <see cref="SessionRequest.Consumed"/>).
    /// </summary>
    private void Consume()
    {
        if (this.command?.Request is { Consumed: false } request)
            this.connection?.ConsumeRequest(request);
    }

    /// <summary>
    /// Raises, once, a cancel that came with the response already sent whole,
    /// now that it has been read to its end (probed 2026-12-30 with SqlClient
    /// 8.0.0).
    /// </summary>
    private void AcknowledgeCancel()
    {
        if (this.command?.Request is not { CancelledBehindResponse: true } request)
            return;
        request.CancelledBehindResponse = false;
        throw SimulatedSqlException.OperationCancelled();
    }

    /// <summary>
    /// The next outcome, whether one the constructor set aside or the
    /// stream's own.
    /// </summary>
    private bool MoveToNextOutcome(out SimulatedStatementOutcome outcome)
    {
        // A statement still producing the rows left behind runs the outcome
        // stream itself.
        this.connection?.JoinBackgroundProduction();
        if (this.pendingOutcome is { } pending)
        {
            this.pendingOutcome = null;
            outcome = pending;
            return true;
        }
        if (this.ranAhead is { Count: > 0 } ahead)
        {
            outcome = ahead.Dequeue();
            return true;
        }
        if (this.pendingFault is { } fault)
        {
            this.pendingFault = null;
            fault.Throw();
        }
        // The outcome stream runs the batch's statements as it advances, so
        // each advance is an entry into the engine; the rows a result set
        // serves were produced before it was yielded.
        using var culture = CultureScope.Engine();
        if (!this.streamEnded && this.AdvanceOutcomes())
        {
            outcome = this.outcomes.Current;
            this.Adopt(outcome);
            return true;
        }
        this.streamEnded = true;
        outcome = null!;
        return false;
    }

    /// <summary>
    /// Advances the outcome stream to the next thing the reader treats as a
    /// result set: a tabular <see cref="SimulatedQueryResult"/> or a
    /// <see cref="SimulatedErrorOutcome"/> (a failed statement, surfaced
    /// positionally — the error throws on the first <see cref="Read"/>). Pure
    /// <see cref="SimulatedNonQuery"/> outcomes (INSERT / UPDATE / DDL without
    /// a result set) are skipped, matching how SqlClient's reader only stops
    /// on result-set boundaries. Executing statements as the enumerator
    /// advances is what persists their side effects.
    /// </summary>
    /// <param name="initial">
    /// True for the advance <c>ExecuteReader</c> makes. SqlClient reads that
    /// stretch of the batch to the first result set before surfacing anything,
    /// so an error there carries the messages that follow it; a later advance
    /// throws the error alone and the messages after it fire as events on the
    /// advance after that (probed 2026-09-23).
    /// </param>
    private bool AdvanceToNextResult(bool initial = false)
    {
        while (this.MoveToNextOutcome(out var outcome))
        {
            this.Accumulate(outcome);
            switch (outcome)
            {
                case SimulatedInfoOutcome info:
                    this.connection?.RaiseInfoMessages([info.Message]);
                    continue;
                case SimulatedRowsProduced:
                    // A result set read past, whose statement ran on.
                    continue;
                case SimulatedQueryResult query:
                    this.currentResult = query;
                    this.gaveError = this.owesErrorDone = false;
                    this.cursor = query.CreateClientCursor();
                    // Rows that fit what a response gets ahead of its client
                    // have all gone out before it reads the first.
                    var unsent = query.ClientBytes(SessionRequest.BytesAheadOfClient);
                    if (unsent <= SessionRequest.BytesAheadOfClient)
                        this.RunAhead(SessionRequest.BytesAheadOfClient - unsent);
                    return true;
                case SimulatedErrorOutcome error:
                    // A statement that failed before sending a result-set
                    // envelope — any DML or DDL, and a SELECT refused before
                    // its first row (a missing table, a permission) — surfaces
                    // on the advance itself: ExecuteReader (the constructor's
                    // advance) or NextResult throws, not a later Read, as
                    // SqlClient does (probed 2026-09-25 against SQL Server
                    // 2025). A SELECT that failed on a row has already sent its
                    // metadata and arrives as a result set ending in the error
                    // instead (see SimulatedSqlResultSet.EndedByError). This is
                    // what lets EF Core's no-OUTPUT modification batches, which
                    // never call Read, still observe the failure.
                    if (initial)
                        throw this.GatherRestOfBatch(error.Exception);
                    // The reader stays on the result set before, past its rows
                    // and with none (probed 2026-12-29 with SqlClient 8.0.0).
                    this.cursor = new EndedCursor(this.cursor.FieldCount, hasRows: false);
                    this.gaveError = this.owesErrorDone = true;
                    this.RunAhead(SessionRequest.BytesAheadOfClient);
                    throw error.Exception;
            }
        }

        this.CountResult();
        if (this.command?.Request is { CancelledBehindResponse: true })
        {
            // The reader keeps the columns it had, as after any error.
            this.cursor = new EndedCursor(this.cursor.FieldCount, hasRows: false);
            this.Consume();
            this.command?.DeliverOutputs();
            this.AcknowledgeCancel();
        }
        this.currentResult = null;
        this.cursor = EmptyCursor.Instance;
        this.Consume();
        this.command?.DeliverOutputs();
        return false;
    }

    /// <summary>Set once the error that ended the current result set, or that a <see cref="NextResult"/> met behind it, has been thrown.</summary>
    private bool gaveError;

    private bool AdvanceOutcomes()
    {
        if (this.connection is not { } running)
            return this.outcomes.MoveNext();
        // ExecuteReader, which opens the reader, is inside already.
        using var call = this.opened ? running.EnterEngine("Invalid attempt to call Read when reader is closed.", this.command?.ExecutionScope, this.command, readsOn: true) : default;
        using var cancelling = this.token.UnsafeRegister(static command => ((SimulatedDbCommand?)command)?.Cancel(), this.command);
        var advanced = false;
        try
        {
            advanced = this.outcomes.MoveNext();
        }
        finally
        {
            this.streamEnded |= !advanced;
        }
        if (advanced)
        {
            this.toldCancelled |= this.outcomes.Current is SimulatedErrorOutcome { Exception: var failed } && IsCancellation(failed);
            return true;
        }
        // A cancel or a CommandTimeout met between two statements ends the
        // batch without a word, which would read as the end of its results.
        if (this.opened && !this.toldCancelled && this.command?.CancellationWhileReading(answered: !this.token.CanBeCanceled) is { } cancelled)
        {
            this.toldCancelled = true;
            throw cancelled;
        }
        return false;
    }

    /// <summary>Whether the client is told of the cancel or timeout that ended the batch, or is about to be.</summary>
    private bool toldCancelled;

    /// <summary>What the client gave the call reading on, which it can cancel it by; none outside <see cref="ReadAsync"/> and <see cref="NextResultAsync"/>.</summary>
    private CancellationToken token;

    /// <summary>Whether <paramref name="error"/> is the client's own of a cancel (0) or a <c>CommandTimeout</c> (-2).</summary>
    private static bool IsCancellation(SimulatedSqlException error) => error.Number is 0 or -2;

    /// <inheritdoc/>
    /// <remarks>
    /// Runs on its caller's thread. The token firing meanwhile, from another
    /// or its own timer, cancels the command and with it the call, as
    /// SqlClient's does; one that had fired before leaves the reader as it is.
    /// </remarks>
    public override Task<bool> ReadAsync(CancellationToken cancellationToken) => this.UnderToken(readsRow: true, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>As <see cref="ReadAsync"/>, but that a cancel is the command's own error here, as it is SqlClient's.</remarks>
    public override Task<bool> NextResultAsync(CancellationToken cancellationToken) => this.UnderToken(readsRow: false, cancellationToken);

    private Task<bool> UnderToken(bool readsRow, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<bool>(cancellationToken);
        this.token = cancellationToken;
        try
        {
#pragma warning disable CA1849 // What the asynchronous call is made of.
            return (readsRow ? this.Read() : this.NextResult()) ? TrueTask : FalseTask;
#pragma warning restore CA1849
        }
        catch (SimulatedSqlException cancelled) when (readsRow && cancelled.Number == 0 && cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<bool>(cancellationToken);
        }
#pragma warning disable CA1031 // The error is the task's, whatever it is.
        catch (Exception error)
#pragma warning restore CA1031
        {
            return Task.FromException<bool>(error);
        }
        finally
        {
            this.token = default;
        }
    }

    private static readonly Task<bool> TrueTask = Task.FromResult(true);
    private static readonly Task<bool> FalseTask = Task.FromResult(false);

    /// <summary>
    /// Has the statement the reader is positioned on produce its next window
    /// of rows (see <see cref="ResultStream"/>): one advance of the outcome
    /// stream, which returns at the statement's next marker.
    /// </summary>
    private void PullRows()
    {
        using var culture = CultureScope.Engine();
        if (this.streamEnded || !this.AdvanceOutcomes())
        {
            this.streamEnded = true;
            return;
        }
        var outcome = this.outcomes.Current;
        if (outcome is SimulatedRowsProduced)
            return;
        this.Adopt(outcome);
        (this.ranAhead ??= new()).Enqueue(outcome);
    }

    /// <summary>
    /// Takes on a result set its statement is still producing rows for, as the
    /// outcome stream hands it over: the reader is the one that runs the
    /// statement on (<see cref="PullRows"/>) or abandons it.
    /// </summary>
    private void Adopt(SimulatedStatementOutcome outcome)
    {
        if (outcome is SimulatedSqlResultSet { Stream: { Complete: false } stream })
        {
            if (stream.HoldsConsumerWeakly)
            {
                if (!this.heldWeakly)
                {
                    this.heldWeakly = true;
                    this.connection?.HoldReaderWeakly(this);
                }
                var reader = new WeakReference<SimulatedDbDataReader>(this);
                stream.Pull = () =>
                {
                    if (reader.TryGetTarget(out var pulling))
                        pulling.PullRows();
                };
                stream.AbandonByConsumer = () =>
                {
                    if (reader.TryGetTarget(out var abandoning))
                        abandoning.Abandon();
                };
                return;
            }
            stream.Pull = this.PullRows;
            stream.AbandonByConsumer = this.Abandon;
        }
    }

    /// <summary>
    /// Ends the reader when its session closes under it with a statement
    /// still producing rows, or is reclaimed abandoned: the outcome stream is
    /// disposed, which abandons the statement and gives back what it held,
    /// and nothing more runs.
    /// </summary>
    internal void Abandon()
    {
        if (this.closed)
            return;
        this.closed = true;
        this.abandoned = true;
        this.connection?.ForgetReader(this);
        this.cursor.Dispose();
        this.outcomes.Dispose();
        this.streamEnded = true;
        this.Consume();
    }

    /// <summary>Set once <see cref="Abandon"/> ended the reader under its client.</summary>
    private bool abandoned;

    /// <summary>
    /// Marks a result set the reader passes over without reading as one whose
    /// rows its statement produces and discards (see <see cref="ResultStream.Draining"/>).
    /// </summary>
    private static void PassOver(SimulatedStatementOutcome outcome)
    {
        if (outcome is SimulatedSqlResultSet { Stream: { } passed })
            passed.Draining = true;
    }

    /// <inheritdoc/>
    public override object this[int ordinal] => GetValue(ordinal);

    /// <inheritdoc/>
    public override object this[string name] => GetValue(GetOrdinal(name));

    /// <summary>
    /// Always 0. SqlClient's <c>SqlDataReader</c> documents this as the
    /// nesting level of the current row; SQL Server doesn't surface a
    /// non-zero value for in-band result sets, and the simulator follows.
    /// </summary>
    public override int Depth => this.closed ? throw ClosedReader("Depth") : 0;

    /// <inheritdoc/>
    public override int FieldCount => cursor.FieldCount;

    /// <summary>
    /// <see cref="FieldCount"/> less any hidden trailing columns, which only
    /// a T-SQL <c>FETCH</c> without <c>INTO</c> carries: its result set ends
    /// in a hidden <c>ROWSTAT</c> column, as SqlClient reports it.
    /// </summary>
    public override int VisibleFieldCount => this.closed ? throw ClosedReader("VisibleFieldCount") : cursor.FieldCount - (this.currentResult?.HiddenColumnCount ?? 0);

    /// <inheritdoc/>
    public override bool HasRows => cursor.HasRows;

    /// <inheritdoc/>
    public override bool IsClosed => closed;

    /// <summary>
    /// Rows the batch's statements have <em>affected</em> so far, summed —
    /// never the number of rows a SELECT returned, and <c>-1</c> until some
    /// statement has contributed a count. Real SqlClient accumulates this from
    /// the DONE tokens as they arrive, so the value grows as the reader is
    /// advanced and is final once the reader is closed: a statement ahead of
    /// the current result set has already contributed, one behind it has not
    /// yet, and closing the reader runs the rest of the batch and folds in
    /// what it counted. <c>SET NOCOUNT ON</c> suppresses a statement's
    /// contribution, matching real (probe-confirmed against SQL Server 2025:
    /// the final value equals what <c>ExecuteNonQuery</c> returns for the same
    /// batch, in every shape probed). A statement whose <c>OUTPUT</c> rows the
    /// reader is on counts once <see cref="Read"/> has said there are no more,
    /// along with the ones behind it that send nothing but a count (probed
    /// 2026-12-29 with SqlClient 8.0.0).
    /// </summary>
    public override int RecordsAffected => this.anyRecordsAffected ? this.recordsAffected : -1;

    /// <inheritdoc/>
    public override bool GetBoolean(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException() : v.Type is BitSqlType ? v.AsBoolean : (bool)ClientValue(v);
    }

    /// <inheritdoc/>
    public override byte GetByte(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException() : v.Type is TinyIntSqlType ? v.AsByte : (byte)ClientValue(v);
    }

    /// <summary>
    /// Materializes the column's bytes and copies the requested window into
    /// the caller's buffer. Real SqlClient streams from off-row pages;
    /// the simulator decodes the whole column once
    /// and slices, so behavior matches per-call but the streaming-memory
    /// guarantee doesn't. Honors SqlClient's <c>buffer == null</c> contract:
    /// returns the total length without copying so callers can size their
    /// own buffer. A <c>geography</c>, <c>geometry</c> or <c>hierarchyid</c>
    /// column reads as its UDT serialization, as SqlClient's does — the one
    /// accessor that reads a masked spatial value's <c>0x00</c> — and a
    /// <c>max</c> character column, <c>text</c>, <c>ntext</c> or <c>json</c> as
    /// the bytes its text travels in.
    /// </summary>
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length)
    {
        var v = cursor[ordinal];
        if (v.Type is not (SpatialSqlType or HierarchyIdSqlType or ClrUdtSqlType or BinarySqlType or VarbinarySqlType or EncryptedSqlType or ImageSqlType or RowVersionSqlType
            or VarcharSqlType { length: SqlType.MaxLengthSentinel } or NVarcharSqlType { length: SqlType.MaxLengthSentinel } or TextSqlType or NTextSqlType or JsonSqlType))
        {
            throw NotReadAs("GetBytes", ordinal, "Text, NText, or Image");
        }
        if (dataOffset < 0)
            throw new InvalidOperationException("Invalid value for argument 'dataIndex'. The value must be greater than or equal to 0.");
        if (dataOffset > int.MaxValue)
            throw InvalidDataIndex(0, dataOffset);
        if (v.IsNull)
            throw new SqlNullValueException();
        if (this.inParts is not (var row, var column, _, { } bytes) || !ReferenceEquals(row, this.cursor) || column != ordinal)
        {
            bytes = v.Type switch
            {
                SpatialSqlType => v.SpatialBytes,
                HierarchyIdSqlType => v.AsHierarchyIdBytes,
                ClrUdtSqlType or BinarySqlType or VarbinarySqlType or EncryptedSqlType or ImageSqlType or RowVersionSqlType => v.AsBytes,
                JsonSqlType => System.Text.Encoding.UTF8.GetBytes(v.AsString),
                _ => v.CoerceTo(SqlType.VarbinaryMax).AsBytes,
            };
            this.inParts = (this.cursor, ordinal, null, bytes);
        }
        return buffer is null ? bytes.Length : CopyPart(bytes, dataOffset, buffer, bufferOffset, length);
    }

    /// <summary>
    /// Copies the asked part of a value into the caller's buffer, refusing
    /// what doesn't fit as SqlClient does, which counts the whole value then
    /// (probed 2026-12-30 with SqlClient 8.0.0).
    /// </summary>
    private static int CopyPart<T>(ReadOnlySpan<T> value, long dataIndex, T[] buffer, int bufferIndex, int length)
    {
        if (dataIndex > int.MaxValue)
            throw InvalidDataIndex(value.Length, dataIndex);
        if (dataIndex < 0 || dataIndex >= value.Length)
            return 0;
        var count = Math.Min(length, value.Length - (int)dataIndex);
#pragma warning disable CA2201 // As SqlDataReader's own.
        if (length < 0)
            throw new IndexOutOfRangeException(string.Create(CultureInfo.InvariantCulture, $"Data length '{length}' is less than 0."));
        if (count > 0 && (bufferIndex < 0 || bufferIndex >= buffer.Length))
            throw new ArgumentOutOfRangeException(nameof(bufferIndex), string.Create(CultureInfo.InvariantCulture, $"Invalid destination buffer (size of {buffer.Length}) offset: {bufferIndex}"));
        if (count > buffer.Length - bufferIndex)
            throw new IndexOutOfRangeException(string.Create(CultureInfo.InvariantCulture, $"Buffer offset '{bufferIndex}' plus the bytes available '{value.Length}' is greater than the length of the passed in buffer."));
#pragma warning restore CA2201
        value.Slice((int)dataIndex, count).CopyTo(buffer.AsSpan(bufferIndex));
        return count;
    }

    private static ArgumentOutOfRangeException InvalidDataIndex(int size, long dataIndex) =>
        new(nameof(dataIndex), string.Create(CultureInfo.InvariantCulture, $"Invalid source buffer (size of {size}) offset: {dataIndex}"));

    /// <summary>Not supported, as SqlClient's isn't, whatever the column holds.</summary>
    public override char GetChar(int ordinal) => throw new NotSupportedException();

    /// <summary>
    /// String-column counterpart to <see cref="GetBytes"/>: materializes the
    /// column's value and copies the requested window into the caller's
    /// buffer. Length is in <see cref="char"/> units (UTF-16 code units),
    /// matching SqlClient. Honors the <c>buffer == null</c> length-only
    /// contract.
    /// </summary>
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length)
    {
        var v = cursor[ordinal];
        if (v.IsNull && IsText(v.Type))
            throw new SqlNullValueException();
        if (this.inParts is not (var row, var column, { } s, _) || !ReferenceEquals(row, this.cursor) || column != ordinal)
        {
            s = IsText(v.Type) ? ClientString(v) : ((SqlString)ProviderValue(v)).Value;
            this.inParts = (this.cursor, ordinal, s, null);
        }
        return buffer is null ? s.Length : CopyPart(s, dataOffset, buffer, bufferOffset, length);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// This is a <em>client</em> surface, so it answers what SqlClient answers
    /// rather than what the server declares, and SqlClient reports the name of
    /// the CLR-facing type its TDS token maps to. Two of the simulator's type
    /// names never reach a SqlClient consumer as written and are mapped here
    /// (probe-confirmed against SQL Server 2025 over SqlClient, 2026-08-05):
    /// </para>
    /// <list type="bullet">
    /// <item><c>numeric</c> reads <c>decimal</c>. The server genuinely
    /// distinguishes the two — <c>sys.dm_exec_describe_first_result_set</c>
    /// reports <c>numeric(2,1)</c> for <c>SELECT 1.0</c> and <c>decimal(9,2)</c>
    /// for <c>CAST(1.0 AS decimal(9,2))</c> — and the distinction still rides
    /// the wire, where mssql-jdbc's <c>getColumnTypeName</c> reads it off the
    /// NUMERICN / DECIMALN token. SqlClient collapses both to
    /// <see cref="System.Data.SqlDbType.Decimal"/>, so an in-process consumer
    /// must see the collapsed name (<c>SELECT 1.0</c>, <c>1.0 + 2.0</c>,
    /// <c>CAST(1.0 AS numeric(9,2))</c> and a <c>numeric</c>-declared column all
    /// report <c>decimal</c> there).</item>
    /// <item><c>sysname</c> reads <c>nvarchar</c>: it is an alias for
    /// <c>nvarchar(128)</c>, and TDS carries the base type, so every producer of
    /// one — the catalog views' <c>name</c> columns, <c>TYPE_NAME</c> /
    /// <c>SCHEMA_NAME</c> / <c>OBJECT_NAME</c> / <c>DB_NAME</c> /
    /// <c>USER_NAME</c> / <c>COL_NAME</c> and the rest of that family,
    /// <c>CURRENT_USER</c> and its siblings, <c>CAST(… AS sysname)</c>, a
    /// <c>sysname</c> variable and a <c>sysname</c> column — reports
    /// <c>nvarchar</c> on real.</item>
    /// </list>
    /// <para>
    /// <c>ColumnReportsNumeric</c> stays on the result for the TDS listener,
    /// which writes the token real writes.
    /// </para>
    /// </remarks>
    public override string GetDataTypeName(int ordinal) =>
        ClientType(this.Metadata.Schema[ordinal]) is var type && type is SystemNameSqlType ? "nvarchar"
        : ResultSchemaTable.ClrTypeName(type, this.connection?.CurrentDatabase.Name ?? string.Empty) ?? type.SqlServerName;

    /// <summary>
    /// Mirrors SqlClient's polymorphic <c>GetDateTime</c>: a <c>date</c> column
    /// surfaces as <see cref="DateTime"/> at midnight (<see cref="DateTimeKind.Unspecified"/>),
    /// while <c>datetime</c> / <c>smalldatetime</c> / <c>datetime2</c> return
    /// their stored value directly. Other column types raise
    /// <see cref="InvalidCastException"/>.
    /// </summary>
    public override DateTime GetDateTime(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException()
            : v.Type switch
            {
                var t when t == SqlType.Date => v.AsDate.ToDateTime(TimeOnly.MinValue),
                var t when t == SqlType.DateTime => DateTimeSqlType.RoundToClientMilliseconds(v.AsDateTime),
                var t when t == SqlType.SmallDateTime => v.AsSmallDateTime,
                DateTime2SqlType => v.AsDateTime2,
                _ => (DateTime)ClientValue(v),
            };
    }

    /// <summary>
    /// Mirrors SqlClient's polymorphic <c>GetDecimal</c>: <c>decimal</c> /
    /// <c>numeric</c> columns return their stored value, and <c>money</c> /
    /// <c>smallmoney</c> columns surface as scale-4 <see cref="decimal"/>.
    /// Other column types raise <see cref="InvalidCastException"/>.
    /// </summary>
    public override decimal GetDecimal(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException()
            : v.Type is DecimalSqlType ? v.AsDecimal
            : v.Type == SqlType.Money || v.Type == SqlType.SmallMoney ? v.AsMoney
            : (decimal)ClientValue(v);
    }

    /// <inheritdoc/>
    public override double GetDouble(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException() : v.Type is FloatSqlType ? v.AsDouble : (double)ClientValue(v);
    }

    /// <inheritdoc/>
    public override IEnumerator GetEnumerator() => new DbEnumerator(this, closeReader: false);

    /// <inheritdoc/>
    [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.PublicProperties)]
    [UnconditionalSuppressMessage("Trimming", "IL2073:Member return value does not satisfy 'DynamicallyAccessedMembersAttribute' requirements.", Justification = "The closed set of concrete SqlType subclasses returns BCL types whose public surface is not trimmed away in practice; the simulator never feeds linker-pruned types here.")]
    public override Type GetFieldType(int ordinal) => this.Metadata.Schema[ordinal].ClrType;

    /// <summary>
    /// Describes the current result set's columns in the table SqlClient's
    /// <c>SqlDataReader.GetSchemaTable</c> answers — the same 31 columns, the
    /// same per-type sizes, precisions and provider types, and, for a result
    /// read under <c>SET NO_BROWSETABLE ON</c>, the base table and column and
    /// the key / hidden / expression / alias flags — which is what
    /// <c>DataTable.Load</c> and <c>DataAdapter</c> read. <see langword="null"/>
    /// when no result set is current.
    /// </summary>
    public override DataTable? GetSchemaTable()
    {
        if (this.closed)
            throw ClosedReader("MetaData");
        if (this.currentResult is not { } result)
            return null;
        using var culture = CultureScope.Engine();
        return ResultSchemaTable.Build(result, this.connection?.CurrentDatabase.Name ?? string.Empty);
    }

    /// <summary>The current result set's columns, as <see cref="GetSchemaTable"/> describes them; none when no result set is current.</summary>
    System.Collections.ObjectModel.ReadOnlyCollection<DbColumn> IDbColumnSchemaGenerator.GetColumnSchema()
    {
        return this.GetSchemaTable() is not { } table ? new([]) : new([.. table.Rows.Cast<DataRow>().Select((row, i) => new SimulatedDbColumn(row, browse: this.currentResult!.Browse is not null, this.currentResult.Browse?.Columns[i].BaseName))]);
    }

    /// <inheritdoc/>
    public override float GetFloat(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException() : v.Type is RealSqlType ? v.AsSingle : (float)ClientValue(v);
    }

    /// <inheritdoc/>
    public override Guid GetGuid(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException() : v.Type is UniqueIdentifierSqlType ? v.AsGuid : (Guid)ClientValue(v);
    }

    /// <inheritdoc/>
    public override short GetInt16(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException() : v.Type is SmallIntSqlType ? v.AsInt16 : (short)ClientValue(v);
    }

    /// <inheritdoc/>
    public override int GetInt32(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException() : v.Type is Int32SqlType ? v.AsInt32 : (int)ClientValue(v);
    }

    /// <inheritdoc/>
    public override long GetInt64(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException() : v.Type is BigIntSqlType ? v.AsInt64 : (long)ClientValue(v);
    }

    /// <inheritdoc/>
    public override string GetName(int ordinal)
    {
        // Past the last is an IndexOutOfRangeException, as SqlDataReader's is.
        return this.Metadata.ColumnNames[ordinal];
    }

    /// <summary>The current result set as its columns are asked about, which needs one and an open reader.</summary>
    private SimulatedQueryResult Metadata => this.closed ? throw ClosedReader("MetaData") : this.currentResult ?? throw NoCurrentRow();

    /// <summary>The current result set's columns' types, for a table-valued parameter made of the reader.</summary>
    internal SqlType[] ColumnTypes => this.Metadata.Schema[..this.VisibleFieldCount];

    /// <summary>A column of the row the reader stands on, as the engine has it.</summary>
    internal SqlValue ValueAt(int ordinal) => this.cursor[ordinal];

    /// <summary>What a column of <paramref name="type"/> is to a client: Always Encrypted ciphertext is <c>varbinary</c>.</summary>
    private static SqlType ClientType(SqlType type) => type is EncryptedSqlType encrypted ? encrypted.Carrier : type;

    /// <summary>
    /// Two-pass linear scan of the current result set's column names:
    /// case-sensitive first, then case-insensitive — matching SqlClient's
    /// documented match precedence. Typical column counts are small enough
    /// that this is cheaper than building and caching a dictionary per
    /// result set.
    /// </summary>
    public override int GetOrdinal(string name)
    {
        ArgumentNullException.ThrowIfNull(name, "fieldName");
        var names = this.Metadata.ColumnNames;
        for (var i = 0; i < names.Length; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
                return i;
        }
        for (var i = 0; i < names.Length; i++)
        {
            if (string.Equals(names[i], name, StringComparison.OrdinalIgnoreCase))
                return i;
        }
#pragma warning disable CA2201 // SqlDataReader throws IndexOutOfRangeException for unknown column names.
        throw new IndexOutOfRangeException(name);
#pragma warning restore
    }

    /// <inheritdoc/>
    public override string GetString(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? throw new SqlNullValueException() : IsText(v.Type) ? ClientString(v) : (string)ClientValue(v);
    }

    /// <inheritdoc/>
    public override object GetValue(int ordinal)
    {
        var v = cursor[ordinal];
        return v.IsNull ? DBNull.Value : ClientValue(v);
    }

    internal static object ClientValue(SqlValue value) => value.Type is XmlSqlType ? ClientString(value) : value.ToObject()!;

    /// <inheritdoc/>
    /// <remarks>
    /// As SqlClient's, a value in its <see cref="System.Data.SqlTypes"/> form —
    /// a <c>decimal</c> at all its digits, a NULL as the type's own
    /// <c>Null</c> — where the type has one, and otherwise as
    /// <see cref="GetValue"/> has it: a <c>date</c> as a <see cref="DateTime"/>.
    /// A <c>json</c> value is a <see cref="SqlString"/>, SqlClient's own type
    /// for it being its alone.
    /// </remarks>
    public override object GetProviderSpecificValue(int ordinal) => ProviderValue(cursor[ordinal]);

    internal static object ProviderValue(SqlValue value) =>
        value.Type is SpatialSqlType or HierarchyIdSqlType ? value.IsNull ? DBNull.Value : ClientValue(value)
        : value.Type is XmlSqlType ? value.IsNull ? SqlXml.Null : new SqlXml(XmlFragment(value.AsString))
        : value.Type is SqlVariantSqlType && !value.IsNull ? ProviderValue(value.AsVariantInner)
        : value.Type is DecimalSqlType { precision: var precision } && !value.IsNull ? Clr.ClrTypeMarshaller.ToSqlDecimal(value.AsDecimal38, precision)
        : !value.IsNull && IsText(value.Type) ? InHostCulture(ClientString(value))
        : Clr.ClrTypeMarshaller.ToContextValue(value, value.Type.Collation ?? Collation.Baseline)!;

    // SqlClient's SqlString has the locale of the thread that asks for it
    // (probed 2026-12-30 with SqlClient 8.0.0), not of its column's collation.
    private static SqlString InHostCulture(string text)
    {
        using var host = CultureScope.Host();
        return new SqlString(text);
    }

    /// <inheritdoc/>
    public override int GetProviderSpecificValues(object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var count = Math.Min(values.Length, this.VisibleFieldCount);
        for (var i = 0; i < count; i++)
            values[i] = this.GetProviderSpecificValue(i);
        return count;
    }

    /// <inheritdoc/>
    [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.PublicProperties)]
    [UnconditionalSuppressMessage("Trimming", "IL2073:Member return value does not satisfy 'DynamicallyAccessedMembersAttribute' requirements.", Justification = "As GetFieldType: a closed set of BCL types whose public surface is not trimmed away in practice.")]
    [UnconditionalSuppressMessage("Trimming", "IL2078:Field value does not satisfy 'DynamicallyAccessedMembersAttribute' requirements.", Justification = "As GetFieldType: a closed set of BCL types whose public surface is not trimmed away in practice.")]
    public override Type GetProviderSpecificFieldType(int ordinal) => ClientType(this.Metadata.Schema[ordinal]) is var type && type is SpatialSqlType or HierarchyIdSqlType
        ? type.ClrType
        : Clr.ClrTypeMarshaller.ContextFieldTypes(type).ProviderType;

    /// <inheritdoc/>
    /// <remarks>Of a binary or CLR-typed column only, or a <c>sql_variant</c> holding bytes, and empty for a NULL; any other is SqlClient's <see cref="InvalidCastException"/>.</remarks>
    public override Stream GetStream(int ordinal) => cursor[ordinal] switch
    {
        { Type: BinarySqlType or VarbinarySqlType or EncryptedSqlType or ImageSqlType or SpatialSqlType or HierarchyIdSqlType or ClrUdtSqlType, IsNull: true } or { Type: SqlVariantSqlType, IsNull: true } => new MemoryStream([], writable: false),
        { Type: BinarySqlType or VarbinarySqlType or EncryptedSqlType or ImageSqlType } bytes => new MemoryStream(bytes.AsBytes, writable: false),
        { Type: SpatialSqlType } spatial => new MemoryStream(spatial.SpatialBytes, writable: false),
        { Type: HierarchyIdSqlType } path => new MemoryStream(path.AsHierarchyIdBytes, writable: false),
        { Type: ClrUdtSqlType } udt => new MemoryStream(udt.AsBytes, writable: false),
        { Type: SqlVariantSqlType } variant => new MemoryStream(((SqlBinary)ProviderValue(variant)).Value, writable: false),
        _ => throw NotReadAs("GetStream", ordinal, "Binary, Image, Udt or VarBinary"),
    };

    /// <inheritdoc/>
    /// <remarks>Of a character, <c>json</c> or <c>vector</c> column only, or a <c>sql_variant</c> holding text, and empty for a NULL; any other, <c>xml</c> among them, is SqlClient's <see cref="InvalidCastException"/>.</remarks>
    public override TextReader GetTextReader(int ordinal)
    {
        var v = cursor[ordinal];
        return v.Type is SqlVariantSqlType ? new StringReader(v.IsNull ? "" : ((SqlString)ProviderValue(v)).Value)
            : IsText(v.Type) && v.Type is not XmlSqlType ? new StringReader(v.IsNull ? "" : ClientString(v))
            : throw NotReadAs("GetTextReader", ordinal, "Char, NChar, NText, NVarChar, Text or VarChar");
    }

    // An xml column's reader, which SqlDataReader hands out by a GetXmlReader of its own.
    private System.Xml.XmlReader GetXmlReader(int ordinal) => cursor[ordinal] is { Type: XmlSqlType } v
        ? XmlFragment(v.IsNull ? "" : v.AsString)
        : throw NotReadAs("GetXmlReader", ordinal, "Xml");

    private static System.Xml.XmlReader XmlFragment(string text) =>
        System.Xml.XmlReader.Create(new StringReader(text), new System.Xml.XmlReaderSettings { ConformanceLevel = System.Xml.ConformanceLevel.Fragment });

    // GetBytes says it with a space more, as SqlClient's does.
    private InvalidCastException NotReadAs(string method, int ordinal, string types) =>
        new($"Invalid attempt to {method} on column '{this.GetName(ordinal)}'. {(method == "GetBytes" ? " " : "")}The {method} function can only be used on columns of type {types}.");

    private static bool IsText(SqlType type) => type.Category == SqlTypeCategory.String || type is XmlSqlType or JsonSqlType or VectorSqlType;

    /// <summary>
    /// A column's text as SqlClient hands it over: an <c>xml</c> value passes
    /// through <see cref="SqlXml.Value"/>'s reader-to-writer round trip, the
    /// way SqlClient's own accessors read it, so an empty element comes back
    /// as <c>&lt;a /&gt;</c> and attributes are single-spaced (confirmed
    /// 2026-09-25 against SqlClient 6.1 over SQL Server 2025). A vector reads
    /// as its text form, as a client without vector support reads it, and a
    /// spatial value as its WKT — or, unreadable, as SqlClient's FormatException.
    /// </summary>
    internal static string ClientString(SqlValue value)
    {
        if (value.Type is VectorSqlType)
            return VectorSqlType.Format(value.AsVectorBytes);
        if (value.Type is SpatialSqlType)
            return (string)value.ToObject()!;
        if (value.Type is not XmlSqlType)
            return value.AsString;
        using var reader = XmlFragment(value.AsString);
        return new SqlXml(reader).Value;
    }

    /// <summary>
    /// Adds the conversions real <c>SqlClient</c> performs for the CLR-only
    /// types EF Core asks about explicitly: <c>date</c> values are stored as
    /// <see cref="DateOnly"/> but EF requests <see cref="DateTime"/> via
    /// <see cref="GetDateTime"/>; <c>time</c> values are surfaced as
    /// <see cref="TimeSpan"/> via the untyped path but EF requests
    /// <see cref="TimeOnly"/> here. Anything else routes through
    /// <see cref="GetValue"/> + the unboxing cast that the base class would
    /// otherwise perform; the per-row decode happens once because the SqlValue
    /// is captured up front.
    /// </summary>
    public override T GetFieldValue<T>(int ordinal)
    {
        var v = cursor[ordinal];
        if (typeof(T) == typeof(SqlString) && v.Type is XmlSqlType)
            return (T)(object)(v.IsNull ? SqlString.Null : new SqlString(ClientString(v)));
        if (typeof(INullable).IsAssignableFrom(typeof(T)))
        {
            // Said here, since the runtime's own message can name the two the
            // other way about.
            var provider = ProviderValue(v);
            return provider is T held ? held : throw new InvalidCastException($"Unable to cast object of type '{provider.GetType()}' to type '{typeof(T)}'.");
        }
        // Asked for as an object or as what a NULL is, it's DBNull.
        if (v.IsNull && (typeof(T) == typeof(object) || typeof(T) == typeof(DBNull)))
            return (T)(object)DBNull.Value;
        if (typeof(T) == typeof(Stream))
            return (T)(object)this.GetStream(ordinal);
        if (typeof(T) == typeof(TextReader))
            return (T)(object)this.GetTextReader(ordinal);
        if (typeof(T) == typeof(System.Xml.XmlReader))
            return (T)(object)this.GetXmlReader(ordinal);
        if (v.IsNull)
            throw new SqlNullValueException();
        // A sql_variant's too.
        var inner = v.Type is SqlVariantSqlType ? v.AsVariantInner : v;
        return typeof(T) == typeof(DateOnly) && inner.Type == SqlType.Date ? (T)(object)inner.AsDate
            : typeof(T) == typeof(TimeOnly) && inner.Type is TimeSqlType ? (T)(object)TimeOnly.FromTimeSpan(inner.AsTime)
            : (T)ClientValue(v);
    }

    /// <inheritdoc/>
    public override int GetValues(object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        // SqlClient fills only the visible columns, leaving a hidden trailing
        // column's slot untouched however long the array.
        var count = Math.Min(values.Length, this.VisibleFieldCount);
        for (var i = 0; i < count; i++)
            values[i] = this.GetValue(i);
        return count;
    }

    /// <inheritdoc/>
    public override bool IsDBNull(int ordinal) => this.closed ? throw ClosedReader("IsDBNull") : cursor[ordinal].IsNull;

    /// <inheritdoc/>
    public override bool NextResult()
    {
        if (this.closed)
            throw ClosedReader("NextResult");
        if ((this.behavior & (CommandBehavior.SingleRow | CommandBehavior.SingleResult)) != 0)
        {
            var ended = this.ReadPastRest();
            this.cursor = EmptyCursor.Instance;
            this.command?.DeliverOutputs();
            return ended is null ? false : throw ended;
        }
        // The rest of a result the reader moves off are produced and passed
        // over, as SqlClient reads past them.
        if (this.currentResult is { } current)
            PassOver(current);
        this.cursor.Dispose();
        return this.AdvanceToNextResult();
    }

    /// <inheritdoc/>
    public override bool Read()
    {
        // The session ended under a statement still sending rows: a KILL
        // drops the connection, as the transport error SqlClient raises then
        // says, and a close ends the reader with it.
        if (this.abandoned)
        {
            throw this.connection is { Killed: true }
                ? SimulatedSqlException.ConnectionBroken()
                : new InvalidOperationException("Invalid attempt to call Read when reader is closed.");
        }
        this.inParts = null;
        if (this.gaveSingleRow && this.cursor is not EndedCursor)
        {
            // The rest of the row's own result set is read past, an error that
            // ends it still being thrown.
            if (this.currentResult is { } single)
                PassOver(single);
            this.cursor.Dispose();
            this.cursor = new EndedCursor(this.cursor.FieldCount, hasRows: true);
            this.connection?.JoinBackgroundProduction();
            while (!this.streamEnded && this.currentResult is SimulatedSqlResultSet { Stream.Complete: false })
                this.PullRows();
        }
        if (this.cursor.MoveNext())
        {
            this.gaveSingleRow = this.behavior.HasFlag(CommandBehavior.SingleRow);
            return true;
        }

        // A result set its own statement's error cut short: real sends that
        // error before the result set ends, so the Read after its last row
        // throws it rather than a later NextResult.
        if (!this.gaveError && this.currentResult is SimulatedSqlResultSet { EndedByError: true, ErrorCaught: false } && this.MoveToNextOutcome(out var next))
        {
            if (next is SimulatedErrorOutcome cutShort)
            {
                this.gaveError = this.owesErrorDone = true;
                throw cutShort.Exception;
            }
            this.pendingOutcome = next;
        }
        else
        {
            this.RunAhead(SessionRequest.BytesAheadOfClient);
            // What the statement said of its rows, ahead of its DONE, comes
            // with their end; a message after it, with the next advance.
            while (this.ranAhead is { Count: > 0 } ahead && ahead.Peek() is SimulatedInfoOutcome { FollowsRows: true } closing)
            {
                _ = ahead.Dequeue();
                this.connection?.RaiseInfoMessages([closing.Message]);
            }
            this.ReadPastTheEnd();
            // Past the last row of the batch's last result set, the client
            // has read the whole response, but for a procedure's or a
            // parameterized command's return status, which NextResult reads.
            if (this.streamEnded && this.ranAhead is not { Count: > 0 }
                && this.command is not { CommandType: CommandType.StoredProcedure } and not { Parameters.Count: > 0 })
            {
                this.Consume();
                this.AcknowledgeCancel();
            }
        }
        return false;
    }

    /// <summary>
    /// What a <see cref="Read"/> that finds no more rows takes of the response
    /// behind them, as SqlClient's does: every DONE up to a token of another
    /// kind, and until the first of them a message, which it raises, or an
    /// error, which it throws (probed 2026-12-30 with SqlClient 8.0.0). A
    /// result set's columns and a call's return status it leaves to
    /// <see cref="NextResult"/>.
    /// </summary>
    private void ReadPastTheEnd()
    {
        var readDone = this.uncounted is not null || this.owesErrorDone;
        this.owesErrorDone = false;
        this.CountResult();
        while (this.ranAhead is { Count: > 0 } behind)
        {
            switch (behind.Peek())
            {
                case SimulatedProcScopeBoundary { IsEnter: true }:
                    _ = behind.Dequeue();
                    continue;
                case SimulatedNonQuery or SimulatedProcScopeBoundary { ReturnStatus: null }:
                    this.Accumulate(behind.Dequeue());
                    readDone = true;
                    continue;
                case SimulatedInfoOutcome info when !readDone:
                    _ = behind.Dequeue();
                    this.connection?.RaiseInfoMessages([info.Message]);
                    readDone = true;
                    continue;
                case SimulatedErrorOutcome error when !readDone:
                    _ = behind.Dequeue();
                    this.gaveError = this.owesErrorDone = true;
                    throw error.Exception;
                default:
                    return;
            }
        }
    }

    /// <summary>Whether the DONE of an error thrown last is still to read.</summary>
    private bool owesErrorDone;

    /// <summary>
    /// Runs the batch on as real does while what it sends fits what a
    /// response gets ahead of its client — <paramref name="budget"/> bytes
    /// more — once the client has read the current result set's last row,
    /// the error ending a statement, or a result set small enough to have
    /// gone out whole: the statements after it run, and a batch whose output
    /// fits is finished, so it no longer counts against the session's other
    /// requests (see <see cref="SimulatedDbConnection.RefuseNewRequest"/>).
    /// What it ran is reported on the advances after, an error the batch
    /// raised included; a cancel or a timeout alone is raised at once, since
    /// the client is waiting for the end of what it reads (probed 2026-12-27
    /// with SqlClient 8.0.0). It stops at a <c>RAISERROR … WITH NOWAIT</c>'s message,
    /// which the client gets as it is sent.
    /// </summary>
    private void RunAhead(long budget)
    {
        if (this.pendingOutcome is not null || this.ranAhead is { Count: > 0 } || this.pendingFault is not null || this.closed)
            return;
        this.connection?.JoinBackgroundProduction();
        using var culture = CultureScope.Engine();
        try
        {
            while (budget >= 0 && !this.streamEnded)
            {
                if (!this.AdvanceOutcomes())
                {
                    this.streamEnded = true;
                    break;
                }
                var outcome = this.outcomes.Current;
                // Rows of a result the client hasn't read past after all, its
                // reader read by two threads at once: there is nothing ahead.
                if (outcome is SimulatedRowsProduced)
                    break;
                this.Adopt(outcome);
                (this.ranAhead ??= new()).Enqueue(outcome);
                // What NOWAIT sends on its way the client has, and runs on from.
                if (outcome is SimulatedInfoOutcome { Message.SendsNow: true })
                    break;
                if (outcome is SimulatedQueryResult query)
                    budget -= query.ClientBytes(budget + 1);
            }
        }
        catch (Exception ex) when (ex is NotSupportedException || (ex is SimulatedSqlException error && !(this.opened && IsCancellation(error))))
        {
            this.pendingFault = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex);
        }
    }

    /// <summary>The outcomes <see cref="RunAhead"/> ran, in order, which the advances after hand on.</summary>
    private Queue<SimulatedStatementOutcome>? ranAhead;

    /// <summary>An error <see cref="RunAhead"/> met, raised by the next advance.</summary>
    private System.Runtime.ExceptionServices.ExceptionDispatchInfo? pendingFault;

    /// <summary>
    /// Folds one pulled outcome into <see cref="RecordsAffected"/>. Called for
    /// every outcome the reader consumes — the ones it steps over while
    /// hunting for the next result set, the one it stops on, and the ones the
    /// closing drain runs — so the running total covers exactly the statements
    /// the batch has executed so far.
    /// </summary>
    private void Accumulate(SimulatedStatementOutcome outcome)
    {
        this.CountResult();
        if (!this.compileError.Admits(outcome))
            return;
        if (outcome is SimulatedQueryResult result)
            this.uncounted = result;
        else
            this.Count(outcome);
    }

    private void Count(SimulatedStatementOutcome outcome)
    {
        var contribution = outcome.ClientRecordsAffected;
        if (contribution < 0)
            return;

        this.recordsAffected += contribution;
        this.anyRecordsAffected = true;
    }

    /// <summary>
    /// The result set the reader is on, whose count joins
    /// <see cref="RecordsAffected"/> once the reader is past its rows, as
    /// SqlClient counts a statement once its DONE arrives.
    /// </summary>
    private SimulatedQueryResult? uncounted;

    /// <summary>Counts the result set whose rows the reader is past.</summary>
    private void CountResult()
    {
        if (this.uncounted is not { } ended)
            return;
        this.uncounted = null;
        this.Count(ended);
    }

    /// <summary>
    /// Closes the reader, which is the same work as disposing it — SqlClient's
    /// <c>Close</c> ends the reader rather than deferring to a later dispose,
    /// and callers that read <see cref="RecordsAffected"/> "after close" expect
    /// the drained total. <see cref="DbDataReader"/>'s base
    /// <see cref="DbDataReader.Close"/> is a no-op, so this override is what
    /// makes the two entry points agree.
    /// </summary>
    public override void Close()
    {
        if (this.CloseCore() is { Number: -2 } expired)
            throw expired;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        _ = this.CloseCore();
        base.Dispose(disposing);
    }

    /// <summary>
    /// Real SqlClient closes a reader by running the batch's remaining
    /// statements to completion (so their side effects persist) and discarding
    /// any results and errors, but that <c>Close</c>, not <c>Dispose</c>, raises
    /// a <c>CommandTimeout</c> running out on the way (probed 2026-12-27 with
    /// SqlClient 8.0.0), answered here with a cancel's. This drains the
    /// outcome stream at statement granularity: each remaining statement
    /// executes, its rows-affected folds into <see cref="RecordsAffected"/>
    /// (which is why the value is final once the reader is closed), and a
    /// continued error (already an outcome, not a throw) is simply enumerated
    /// past. Row-level pull inside the statement the reader was parked on stays
    /// abandoned — the documented non-draining-reader divergence is unchanged.
    /// Idempotent: the base <see cref="DbDataReader.Dispose(bool)"/> calls
    /// <see cref="Close"/> back, and a second close is a no-op.
    /// </summary>
    internal SimulatedSqlException? CloseCore()
    {
        if (this.closed)
            return null;

        // A production in the background ends first, which may have to wait
        // for another reader of the connection to let go of a lock.
        (this.currentResult as SimulatedSqlResultSet)?.Stream?.JoinBackground();
        // Refused where another thread closes the connection, which closes its
        // readers first.
        if (this.connection?.TryEnterEngine(readsOn: true) == false)
            return null;
        if (this.closed)
        {
            this.connection?.LeaveEngine();
            return null;
        }
        this.closed = true;
        this.connection?.ForgetReader(this);
        try
        {
            return this.ReadPastRest();
        }
        finally
        {
            // Whatever ended the reading, what the batch held goes back.
            this.outcomes.Dispose();
            this.Consume();
            this.cursor = ClosedCursor.Instance;
            this.command?.DeliverOutputs();
            this.connection?.LeaveEngine();
            this.AfterClose?.Invoke();
        }
    }

    // Runs what is left of the batch, its results, errors and messages
    // discarded, but for a cancel or a timeout met on the way, which is
    // returned.
    private SimulatedSqlException? ReadPastRest()
    {
        SimulatedSqlException? ended = null;
        using var culture = CultureScope.Engine();
        if (this.currentResult is { } current)
            PassOver(current);
        this.currentResult = null;
        this.cursor.Dispose();
        try
        {
            while (this.MoveToNextOutcome(out var outcome))
            {
                this.Accumulate(outcome);
                PassOver(outcome);
                if (outcome is SimulatedErrorOutcome { Exception: var failed } && IsCancellation(failed))
                    ended = failed;
            }
        }
        catch (SimulatedSqlException error)
        {
            // A batch-aborting error (e.g. deadlock) thrown out of the
            // stream during the drain — swallowed; closing never surfaces
            // batch errors.
            if (IsCancellation(error))
                ended = error;
        }
        catch (NotSupportedException)
        {
            // An unmodeled feature (e.g. BEGIN DISTRIBUTED TRANSACTION)
            // reached during the drain — likewise swallowed.
        }
        this.CountResult();
        this.cursor = EmptyCursor.Instance;
        return ended;
    }

    /// <summary>
    /// Runs once the batch has been drained on close: a
    /// <see cref="CommandBehavior.KeyInfo"/> or
    /// <see cref="CommandBehavior.SchemaOnly"/> reader turns its option back
    /// off then, as SqlClient's trailing <c>SET</c> does, and a
    /// <see cref="CommandBehavior.CloseConnection"/> one closes its connection.
    /// </summary>
    internal Action? AfterClose;

    /// <summary>
    /// Reads the rest of the batch after an error <c>ExecuteReader</c> met,
    /// gathering every error and message on the way into the one exception
    /// SqlClient raises: its errors first, then its messages. SqlClient hands
    /// out no reader then and drains the response, so the result sets that
    /// follow are read past, their statements' errors and messages joining the
    /// exception (probed 2026-09-30 against SQL Server 2025), up to a sorted
    /// one: the ORDER token after its columns ends what SqlClient gathers, and
    /// the rest of the batch runs unreported (probed 2026-12-29 with SqlClient
    /// 8.0.0).
    /// </summary>
    private SimulatedSqlException GatherRestOfBatch(SimulatedSqlException first)
    {
        List<SimulatedSqlException> errors = [first];
        List<SimulatedError> messages = [];
        var gathers = true;
        while (this.MoveToNextOutcome(out var outcome))
        {
            this.Accumulate(outcome);
            PassOver(outcome);
            switch (outcome)
            {
                case SimulatedQueryResult { OrderColumns: not null }:
                    gathers = false;
                    break;
                case SimulatedInfoOutcome info when gathers:
                    messages.Add(info.Message);
                    break;
                case SimulatedErrorOutcome error when gathers:
                    errors.Add(error.Exception);
                    break;
            }
        }
        return SimulatedSqlException.ForClient(errors, messages);
    }

    /// <summary>
    /// SqlClient's refusal of a member a closed reader can't answer, naming
    /// the member as its message does — <c>Read</c>, <c>NextResult</c>,
    /// <c>FieldCount</c>, <c>HasRows</c>, <c>Depth</c>, and for a value
    /// getter its <c>CheckDataIsReady</c>, for a column's metadata its
    /// <c>MetaData</c> (probed 2026-10-09 with SqlClient 7.0.2).
    /// </summary>
    private static InvalidOperationException ClosedReader(string member) =>
        new($"Invalid attempt to call {member} when reader is closed.");

    /// <summary>SqlClient's refusal of a value, a name or an ordinal while the reader stands on no row, or on no result.</summary>
    internal static InvalidOperationException NoCurrentRow() => new("Invalid attempt to read when no data is present.");

    /// <summary>The cursor of a closed reader, which answers nothing (<see cref="ClosedReader"/>).</summary>
    private sealed class ClosedCursor : RowCursor
    {
        public static readonly ClosedCursor Instance = new();

        public override int FieldCount => throw ClosedReader("FieldCount");

        public override bool HasRows => throw ClosedReader("HasRows");

        public override bool MoveNext() => throw ClosedReader("Read");

        public override SqlValue this[int ordinal] => throw ClosedReader("CheckDataIsReady");
    }

    /// <summary>The cursor of a result set whose rows are over but whose columns the reader still answers for.</summary>
    private sealed class EndedCursor(int fieldCount, bool hasRows) : RowCursor
    {
        public override int FieldCount => fieldCount;

        public override bool HasRows => hasRows;

        public override bool MoveNext() => false;

        public override SqlValue this[int ordinal] => throw NoCurrentRow();
    }

    /// <summary>Stand-in cursor used before any result-set is opened or after the last is exhausted.</summary>
    private sealed class EmptyCursor : RowCursor
    {
        public static readonly EmptyCursor Instance = new();

        public override int FieldCount => 0;

        public override bool HasRows => false;

        public override bool MoveNext() => false;

        public override SqlValue this[int ordinal] => throw NoCurrentRow();
    }
}
