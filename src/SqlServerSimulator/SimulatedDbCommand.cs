using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace SqlServerSimulator;

/// <summary>
/// <see cref="DbCommand"/> for the simulator's command pipeline. Adds
/// strongly-typed return-type shadows (<see cref="CreateParameter"/>,
/// <see cref="Parameters"/>, <see cref="Connection"/>,
/// <see cref="Transaction"/>, <see cref="ExecuteReader()"/>) so consumers
/// who downcast a base-typed <see cref="DbCommand"/> can stay in
/// <c>Simulated*</c> shapes — same pattern <c>SqlCommand</c> follows
/// against <c>DbCommand</c>. Instances are created via
/// <see cref="SimulatedDbConnection.CreateCommand"/>.
/// </summary>
public sealed class SimulatedDbCommand : DbCommand, ICloneable
{
    /// <summary>The simulation of the last connection the command was given.</summary>
    internal Simulation simulation;

    /// <summary>
    /// When set, local temp tables (<c>#foo</c>) created while this command's
    /// batch runs are dropped when it finishes — the module-scoped temp-table
    /// lifetime a dynamic-SQL scope has. Set by the TDS endpoint's RPC
    /// <c>sp_executesql</c> / <c>sp_execute</c> / <c>sp_prepexec</c> handler,
    /// which executes an ad-hoc statement that SQL Server runs in a nested
    /// scope; a normal session command leaves it false so its temp tables
    /// persist for the session.
    /// </summary>
    internal bool ScopeTempTablesToBatch;

    /// <summary>
    /// What the batch or procedure the command ran returned: a procedure's
    /// return code, and for a text <c>@@ERROR</c> as it ended, which
    /// <c>sp_executesql</c> returns, or the number of the error that kept it
    /// from compiling. Null while it runs, and for one an error, a cancel or a
    /// timeout ended, whose client gets neither this nor output parameters
    /// (captured 2026-12-27 from SQL Server 2025).
    /// </summary>
    internal int? ReturnCode;

    /// <summary>The value of the scalar function the command called by name, which the TDS endpoint returns in place of a return status.</summary>
    internal (Schemas.ScalarFunction Function, Storage.SqlValue Value)? FunctionResult;

    /// <summary>
    /// The parameter declaration string an RPC <c>sp_executesql</c> /
    /// <c>sp_execute</c> / <c>sp_prepexec</c> call carried, set by the TDS
    /// endpoint; null for an in-process command, whose declaration is the one
    /// SqlClient would build from <see cref="Parameters"/>. A declared
    /// parameter the call doesn't supply raises Msg 8178 quoting it.
    /// </summary>
    internal string? ParameterDeclaration;

    /// <summary>
    /// When set, a <c>DECLARE … CURSOR</c> in this command's batch opens an API
    /// server cursor rather than a T-SQL one. Set by the TDS endpoint's
    /// <c>sp_cursoropen</c> family, which synthesizes the DECLARE / OPEN pair;
    /// the two origins differ in one probed respect, so the flag rides along
    /// rather than the parser guessing from the cursor's name.
    /// </summary>
    internal bool ApiServerCursor;

    /// <summary>
    /// Set while <c>ExecuteReader</c> starts the command: its request stays
    /// outstanding until the reader has read past its end, where a command
    /// whose results are drained at once never is (see
    /// <see cref="SessionRequest.Consumed"/>).
    /// </summary>
    internal bool ReadByReader;

    /// <summary>Set by the TDS endpoint for a client's <c>INSERT BULK</c>, on the batch that announces the load and again on the one that runs it.</summary>
    internal BulkLoadRequest? BulkLoad;

    /// <summary>The cancellation scope the command's latest execution opened, which a reader of it that runs the batch on works under.</summary>
    internal ExecutionScope? ExecutionScope;

    /// <summary>The in-process request the command's latest execution opened, if any.</summary>
    internal SessionRequest? Request;

    /// <summary>
    /// Set by the TDS endpoint on a MARS request's batch: its outcome stream
    /// marks each boundary between the batch's statements
    /// (<see cref="SimulatedStatementBoundary"/>), where the endpoint lets the
    /// session's other requests run.
    /// </summary>
    internal bool YieldsBetweenStatements;

    /// <summary>
    /// Set by a consumer that reads a result set's rows as they come — the
    /// in-process data reader, the TDS endpoint outside MARS — while the
    /// command starts: its batch's statement-level <c>SELECT</c>s produce
    /// their rows as the consumer reads them (see <see cref="ResultStream"/>).
    /// </summary>
    internal bool StreamsResultRows;

    /// <summary>
    /// Set alongside <see cref="StreamsResultRows"/> by a consumer that reads
    /// no rows, <see cref="ExecuteNonQuery"/>: a <c>SELECT</c>'s rows are
    /// produced and discarded as they go rather than held whole, while a DML statement's <c>OUTPUT</c>
    /// rows and a trigger's are produced whole as before, since nothing reads
    /// them as they come.
    /// </summary>
    internal bool DiscardsResultRows;

    internal SimulatedDbCommand(Simulation simulation, SimulatedDbConnection? connection)
    {
        this.simulation = simulation;
        this.Connection = connection;
        this.CommandTimeout = simulation.DefaultCommandTimeout;
    }

    /// <inheritdoc/>
    [AllowNull]
    public override string CommandText
    {
        get;
        set => field = value ?? string.Empty;
    } = string.Empty;

    /// <summary>
    /// The text the running batch was sent with, which the client may change
    /// <see cref="CommandText"/> from while a reader is still reading it.
    /// </summary>
    [AllowNull]
    internal string SentText
    {
        get => field ?? this.CommandText;
        private set;
    }

    /// <summary>
    /// The text SqlClient sends for <paramref name="behavior"/>: a
    /// <see cref="CommandBehavior.KeyInfo"/> or
    /// <see cref="CommandBehavior.SchemaOnly"/> reader's is wrapped in the
    /// <c>SET</c> statements that ask for it, so the command's own first
    /// statement isn't its batch's, and a batch that fails before its end, or
    /// ends in a <c>--</c> comment, leaves the option on for the session. A
    /// command with parameters runs under <c>sp_executesql</c>, whose end takes
    /// its options back (probed 2026-12-29 with SqlClient 8.0.0).
    /// </summary>
    private string TextFor(CommandBehavior behavior)
    {
        var (keyInfo, schemaOnly) = (behavior.HasFlag(CommandBehavior.KeyInfo), behavior.HasFlag(CommandBehavior.SchemaOnly));
        if (this.CommandType != CommandType.Text || !(keyInfo || schemaOnly))
            return this.CommandText;
        var reset = this.Parameters.Count == 0;
        return " SET FMTONLY OFF;"
            + (keyInfo ? " SET NO_BROWSETABLE ON;" : null)
            + (schemaOnly ? " SET FMTONLY ON;" : null)
            + this.CommandText
            + (reset && schemaOnly ? " SET FMTONLY OFF;" : null)
            + (reset && keyInfo ? " SET NO_BROWSETABLE OFF;" : null);
    }

    /// <inheritdoc/>
    public override int CommandTimeout
    {
        get;
        set => field = value >= 0 ?
            value :
            throw new ArgumentException($"Invalid {nameof(CommandTimeout)} value {value}; the value must be >= 0.", nameof(CommandTimeout));
        // ArgumentOutOfRangeException would be more appropriate but the official SQL Client uses ArgumentException, so this is more consistent.
    }

    /// <inheritdoc/>
    public override CommandType CommandType
    {
        get;
        set => field = ClientEnumeration.Defined(value) != CommandType.TableDirect ? value : throw ClientEnumeration.NotSupported(value);
    } = CommandType.Text;

    /// <inheritdoc/>
    public override bool DesignTimeVisible { get; set; } = true;

    /// <inheritdoc/>
    public override UpdateRowSource UpdatedRowSource
    {
        get;
        set => field = ClientEnumeration.Defined(value);
    } = UpdateRowSource.Both;

    /// <inheritdoc/>
    protected override DbConnection? DbConnection
    {
        get;
        set
        {
            field = (SimulatedDbConnection?)value;
            if (field is SimulatedDbConnection connection)
                this.simulation = connection.Simulation;
        }
    }

    /// <inheritdoc/>
    protected override DbParameterCollection DbParameterCollection { get; } = new SimulatedDbParameterCollection();

    /// <inheritdoc/>
    protected override DbTransaction? DbTransaction
    {
        // One that has completed is no longer the command's.
        get => field = field is SimulatedDbTransaction { Connection: null } ? null : field;
        set => field = (SimulatedDbTransaction?)value;
    }

    /// <summary>
    /// Requests cancellation of the command currently executing on this
    /// command's connection, the in-process analogue of <c>SqlCommand.Cancel()</c>
    /// sending a server attention. Safe to call from another thread while an
    /// execute is in flight: the engine observes it at the next safe point
    /// (statement boundary, <c>WAITFOR</c> wait) and aborts the batch —
    /// remaining statements are discarded and, under <c>SET XACT_ABORT ON</c>,
    /// an open transaction rolls back. A result larger than what the server
    /// gets ahead of its client is produced as the reader reads it, so a
    /// <c>Cancel</c> while the reader is still reading one ends its statement
    /// as the next read resumes it, and that read raises the cancellation; a
    /// result that fit went out whole before <c>ExecuteReader</c> returned,
    /// leaving nothing in flight to interrupt: its rows are read as ever, and
    /// the call that reaches the end of the batch raises <c>Operation cancelled
    /// by user.</c>, as SqlClient's does. A <c>Cancel</c> with no live
    /// execution is a no-op.
    /// <para>A cancel that <em>did</em> abort an execution surfaces as a
    /// <see cref="SimulatedSqlException"/> out of the execute call, carrying
    /// the Msg 0 severe-error wording real SqlClient reports for a cancelled
    /// command rather than returning a truncated result as a successful
    /// one.</para>
    /// </summary>
    public override void Cancel()
    {
        if (this.WaitingTurn is { } waiting)
        {
            waiting.Cancel();
            return;
        }
        // A command that opened a request of its own cancels that request,
        // even while another command's runs between its statements.
        if (this.Request is { } request)
        {
            if (!request.Finished)
                request.Cancel();
            else if (!request.Consumed)
                request.CancelledBehindResponse = true;
            return;
        }
        this.ExecutionScope?.CancelByUser();
    }

    /// <summary>
    /// Drains the whole batch (all statements execute, all side effects
    /// persist), summing the rows-affected of each non-query statement, then
    /// throws if any statement raised a continued error — mirroring real
    /// SqlClient, which runs a batch to completion and surfaces every
    /// statement-terminating error through one aggregated
    /// <see cref="SimulatedSqlException.Errors"/> collection. Returns
    /// <c>-1</c> when no statement contributed a row count (row-returning
    /// SELECTs and DDL don't).
    /// </summary>
    public override int ExecuteNonQuery()
    {
        using var culture = CultureScope.Engine();
        this.Validate(nameof(ExecuteNonQuery));
        List<SimulatedSqlException>? errors = null;
        List<SimulatedError>? messages = null;
        var affected = 0;
        var counted = false;
        bool? cancelledByTimeout = null;
        var compileError = new CompileErrorCount();
        var call = this.Connection!.EnterEngine(NonQueryWhileClosed, command: this);
        this.SentText = this.CommandText;
        // A SELECT's rows are produced and discarded as they go, as SqlClient
        // reads past them, rather than held whole.
        this.StreamsResultRows = this.DiscardsResultRows = true;
        this.HoldOutputs();
        this.ExecutionScope = null;
        try
        {
            foreach (var outcome in simulation.CreateResultSetsForCommand(this))
            {
                PassOver(outcome);
                if (!compileError.Admits(outcome) && outcome is not SimulatedErrorOutcome)
                    continue;
                switch (outcome)
                {
                    case SimulatedErrorOutcome error:
                        (errors ??= []).Add(error.Exception);
                        break;
                    case SimulatedInfoOutcome info:
                        (messages ??= []).Add(info.Message);
                        break;
                    case { ClientRecordsAffected: >= 0 } counting:
                        affected += counting.ClientRecordsAffected;
                        counted = true;
                        break;
                }
            }
        }
        catch (Exception raised) when (this.KeepsOutputs(raised))
        {
            throw;
        }
        finally
        {
            // Asked before a Close on another thread, which waits for the
            // command, begins the connection's end.
            cancelledByTimeout = this.CancelledByTimeout();
            call.Dispose();
            this.StreamsResultRows = this.DiscardsResultRows = false;
            this.DeliverOutputs();
        }

        if (cancelledByTimeout is { } expired)
            throw CancellationException(expired, drains: true, answered: false);
        if (errors is not null)
            throw SimulatedSqlException.ForClient(errors, messages);
        if (messages is not null)
            this.Connection?.RaiseInfoMessages(messages);
        return counted ? affected : -1;
    }

    /// <summary>
    /// Returns the first column of the first row of the first result set, as
    /// SqlClient does from version 7 on: reading the rest of the batch, so an
    /// error in it throws instead of the value being returned. The messages
    /// fire as they come; an error ahead of the first result set carries every
    /// error and message after it, up to a sorted result set, as
    /// <c>ExecuteReader</c>'s does, and one behind it is thrown alone, whatever
    /// follows it going unseen (probed 2026-12-27 with SqlClient 8.0.0). An
    /// empty first result set yields <see langword="null"/> without consulting
    /// later result sets.
    /// </summary>
    public override object? ExecuteScalar()
    {
        using var culture = CultureScope.Engine();
        this.Validate(nameof(ExecuteScalar));
        List<SimulatedSqlException>? errors = null;
        List<SimulatedError>? messages = null;
        SimulatedSqlException? later = null;
        object? scalar = null;
        var haveScalar = false;
        var gathers = true;
        bool? cancelledByTimeout = null;
        var call = this.Connection!.EnterEngine(ScalarWhileClosed, command: this);
        this.SentText = this.CommandText;
        // The first row is read off the first window of a statement producing
        // its rows as they go, and the rest produced and discarded, as
        // SqlClient reads past them.
        this.StreamsResultRows = true;
        this.HoldOutputs();
        this.ExecutionScope = null;
        try
        {
            foreach (var outcome in simulation.CreateResultSetsForCommand(this))
            {
                switch (outcome)
                {
                    case SimulatedErrorOutcome error when haveScalar:
                        later ??= error.Exception;
                        break;
                    case SimulatedErrorOutcome error:
                        if (gathers)
                            (errors ??= []).Add(error.Exception);
                        break;
                    case SimulatedInfoOutcome info when errors is not null:
                        if (gathers)
                            (messages ??= []).Add(info.Message);
                        break;
                    case SimulatedQueryResult { OrderColumns: not null } when errors is not null:
                        gathers = false;
                        break;
                    case SimulatedInfoOutcome info when later is null:
                        this.Connection.RaiseInfoMessages([info.Message]);
                        break;
                    case SimulatedQueryResult query when !haveScalar && errors is null:
                        using (var cursor = query.CreateClientCursor())
                        {
                            if (cursor.MoveNext())
                            {
                                var value = cursor[0];
                                // A present-but-NULL first column surfaces as
                                // DBNull.Value (matching SqlClient and the reader's
                                // GetValue); only an empty first result set leaves
                                // the C# null that signals "no value".
                                scalar = value.IsNull ? DBNull.Value : value.Type is Storage.XmlSqlType ? SimulatedDbDataReader.ClientString(value) : value.ToObject();
                            }
                        }

                        haveScalar = true;
                        break;
                }
                PassOver(outcome);
            }
        }
        catch (Exception raised) when (this.KeepsOutputs(raised))
        {
            throw;
        }
        finally
        {
            cancelledByTimeout = this.CancelledByTimeout();
            call.Dispose();
            this.StreamsResultRows = false;
            this.DeliverOutputs();
        }

        if (cancelledByTimeout is { } expired)
            throw CancellationException(expired, drains: false, answered: haveScalar);
        return errors is not null ? throw SimulatedSqlException.ForClient(errors, messages)
            : later is not null ? throw SimulatedSqlException.ForClient([later], messages: null)
            : scalar;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Runs as <see cref="ExecuteNonQuery"/> does, on its caller's thread, once
    /// it has read what the parameters' streams and text readers give without
    /// blocking.
    /// </remarks>
    public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken) =>
        ParameterBinding.ReadsAsynchronously(this.Parameters)
            ? this.AfterReadingAsync(this.RunNonQueryAsync, cancellationToken)
            : this.RunNonQueryAsync(cancellationToken);

    private Task<int> RunNonQueryAsync(CancellationToken cancellationToken)
    {
        this.runsAsynchronously = true;
        try
        {
            return base.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            this.runsAsynchronously = false;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Runs as <see cref="ExecuteScalar"/> does, on its caller's thread, once
    /// it has read what the parameters' streams and text readers give without
    /// blocking.
    /// </remarks>
    public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken) =>
        ParameterBinding.ReadsAsynchronously(this.Parameters)
            ? this.AfterReadingAsync(base.ExecuteScalarAsync, cancellationToken)
            : base.ExecuteScalarAsync(cancellationToken);

    /// <inheritdoc/>
    protected override Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken) =>
        ParameterBinding.ReadsAsynchronously(this.Parameters)
            ? this.AfterReadingAsync(token => base.ExecuteDbDataReaderAsync(behavior, token), cancellationToken)
            : base.ExecuteDbDataReaderAsync(behavior, cancellationToken);

    private async Task<T> AfterReadingAsync<T>(Func<CancellationToken, Task<T>> execute, CancellationToken cancellationToken)
    {
        try
        {
            await ParameterBinding.ReadAsync(this.Parameters, cancellationToken).ConfigureAwait(false);
            return await execute(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // An execution that failed before it bound them leaves nothing for
            // the next to send in another value's place.
            for (var i = 0; i < this.Parameters.Count; i++)
                this.Parameters[i].ReadValue = null;
        }
    }

    /// <summary>
    /// Leaves the rest of a result set's rows, which a statement still
    /// produces as they are read, to be produced and discarded.
    /// </summary>
    private static void PassOver(SimulatedStatementOutcome outcome)
    {
        if (outcome is SimulatedSqlResultSet { Stream: { } passed })
            passed.Draining = true;
    }

    /// <summary>
    /// Refuses what SqlClient can't prepare: a text command with a parameter
    /// whose type, or whose size or precision where its type takes one, was
    /// left to its value. Preparing has no effect otherwise: the simulator
    /// keeps the plans of a repeated text either way.
    /// </summary>
    public override void Prepare()
    {
        if (this.CommandType == CommandType.StoredProcedure || this.Parameters.Count == 0)
            return;
        this.Validate(nameof(this.Prepare));
        foreach (var parameter in this.Parameters.AsSpan())
        {
            if (!parameter.HasDbType)
                throw new InvalidOperationException("SqlCommand.Prepare method requires all parameters to have an explicitly set type.");
            if (parameter.DeclaredSize == 0 && parameter.DbType is DbType.AnsiString or DbType.AnsiStringFixedLength or DbType.Binary or DbType.String or DbType.StringFixedLength)
                throw new InvalidOperationException("SqlCommand.Prepare method requires all variable length parameters to have an explicitly set non-zero Size.");
            if (parameter is { DbType: DbType.Decimal, Precision: 0, Scale: 0 })
                throw new InvalidOperationException("SqlCommand.Prepare method requires parameters of type 'Decimal' have an explicitly set Precision and Scale.");
        }
    }

    /// <summary>A command like this one, its parameters copied and its connection and transaction the same.</summary>
    object ICloneable.Clone()
    {
#pragma warning disable CA2100 // The text is this command's own.
        var clone = new SimulatedDbCommand(this.simulation, this.Connection)
        {
            CommandText = this.CommandText,
            CommandTimeout = this.CommandTimeout,
            CommandType = this.CommandType,
            DesignTimeVisible = this.DesignTimeVisible,
            Transaction = this.Transaction,
            UpdatedRowSource = this.UpdatedRowSource,
        };
#pragma warning restore CA2100
        foreach (var parameter in this.Parameters.AsSpan())
            _ = clone.Parameters.Add(parameter.Clone());
        return clone;
    }

    /// <inheritdoc/>
    protected override DbParameter CreateDbParameter() => new SimulatedDbParameter();

    /// <inheritdoc/>
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior = default)
    {
        using var culture = CultureScope.Engine();
        // The reader's constructor drains outcomes up to the first result set,
        // so a cancellation that aborted the batch is already observable here —
        // the check costs no extra eagerness. Real SqlClient throws out of
        // ExecuteReader rather than handing back an empty reader, so a caller
        // can't mistake a cancelled batch for a zero-row answer.
        this.Validate(nameof(ExecuteReader));
        bool? cancelledByTimeout = null;
        var call = this.Connection!.EnterEngine(ReaderWhileClosed, command: this);
        this.SentText = this.TextFor(behavior);
        // A procedure's call is no text to wrap: SqlClient sends the options
        // it runs under ahead of it, and takes them back once it is read.
        var connection = this.Connection!;
        var calls = this.CommandType == CommandType.StoredProcedure;
        var browse = calls && behavior.HasFlag(CommandBehavior.KeyInfo) && !connection.NoBrowseTable;
        if (browse)
            connection.NoBrowseTable = true;
        var schemaOnly = calls && behavior.HasFlag(CommandBehavior.SchemaOnly) && !connection.FmtOnly;
        if (schemaOnly)
            connection.FmtOnly = true;
        void EndBehavior()
        {
            if (browse)
                connection.NoBrowseTable = false;
            if (schemaOnly)
                connection.FmtOnly = false;
            if (behavior.HasFlag(CommandBehavior.CloseConnection))
                connection.Close();
        }
        SimulatedDbDataReader? reader = null;
        this.Request = null;
        this.ReadByReader = true;
        this.StreamsResultRows = true;
        try
        {
            this.HoldOutputs();
            this.ExecutionScope = null;
            reader = new SimulatedDbDataReader(this.simulation.CreateResultSetsForCommand(this), connection, this, behavior);
            foreach (var parameter in this.Parameters.AsSpan())
                parameter.EmptyOutput();
        }
        catch (Exception raised) when (this.KeepsOutputs(raised))
        {
            throw;
        }
        finally
        {
            // As in ExecuteNonQuery: asked before a Close waiting for the
            // command goes on.
            cancelledByTimeout = this.CancelledByTimeout();
            call.Dispose();
            // A failure is undone here rather than in a catch that rethrows
            // the error, which would dispatch the client's every error twice.
            if (reader is null)
            {
                // The batch was read whole for the error it raised.
                if (this.Request is { } failed)
                    connection.ConsumeRequest(failed);
                this.DeliverOutputs();
                EndBehavior();
            }
            this.ReadByReader = false;
            this.StreamsResultRows = false;
        }
        if (browse || schemaOnly || behavior.HasFlag(CommandBehavior.CloseConnection))
            reader.AfterClose = EndBehavior;
        if (cancelledByTimeout is { } expired)
        {
            var cancelled = CancellationException(expired, drains: false, answered: false);
            reader.Dispose();
            throw cancelled;
        }
        return reader;
    }

    /// <summary>
    /// True when the execution that just ran on this command's connection was
    /// cancelled (an <c>ExecuteReaderAsync</c> caller's token — the ADO.NET
    /// base class registers it to call <see cref="Cancel"/> — or a direct
    /// <see cref="Cancel"/> from another thread). The engine aborts at its next
    /// safe point and simply stops producing outcomes, so without this check
    /// the surface would report a truncated batch as a successful one. The
    /// command's own scope says so, whichever the connection has gone on to;
    /// closing the connection ends the command without cancelling that.
    /// </summary>
    private bool? CancelledByTimeout() =>
        this.ExecutionScope is { IsCancellationRequested: true } scope
            ? !scope.CancelledByUser && this.Request is not { CancelledByUser: true } && this.Connection is not { ClosedOverCommands: true }
            : this.Connection is { EndsCommands: true } ? false : null;

    // Leaves the parameters as they are where what was raised is no error of
    // the server's: a value that fits no type was refused before it was sent.
    // Never catches.
    private bool KeepsOutputs(Exception raised)
    {
        if (raised is not DbException)
        {
            foreach (var parameter in this.Parameters.AsSpan())
                parameter.KeepOutput();
        }
        return false;
    }

    private void HoldOutputs()
    {
        foreach (var parameter in this.Parameters.AsSpan())
            parameter.HoldOutput();
    }

    /// <summary>
    /// Gives the output parameters what the batch left in them, which a reader
    /// holds back until it has gone past the last result or closed, as
    /// SqlClient reads them last.
    /// </summary>
    internal void DeliverOutputs()
    {
        foreach (var parameter in this.Parameters.AsSpan())
            parameter.DeliverOutput();
    }

    /// <summary>
    /// Picks the surface for an aborted execution: <b>Msg -2</b> when the
    /// command's <see cref="CommandTimeout"/> expired, <b>Msg 0</b> when a
    /// caller cancelled — the same split real SqlClient makes.
    /// </summary>
    /// <remarks>
    /// SqlClient adds that the operation was cancelled by the user once it
    /// reads the server's acknowledgment: always for a cancel, unless a result
    /// had begun to arrive (<paramref name="answered"/>), and for a timeout
    /// only where it reads the response whole (<paramref name="drains"/>) on
    /// the caller's thread. A write that ended so carries the Msg 3621 real
    /// sends ahead of its acknowledgment, among the errors where the response
    /// is read whole and as a message otherwise — unless a transaction began
    /// during the batch, when the transaction ENVCHANGEs sharing that response
    /// leave it out (probed 2026-09-30 and 2026-12-27 against SQL Server 2025
    /// through SqlClient 7.0.2 and 8.0.0).
    /// </remarks>
    private SimulatedSqlException CancellationException(bool timedOut, bool drains, bool answered)
    {
        var connection = this.Connection;
        if (connection is { Killed: true })
            return SimulatedSqlException.SessionKilled();
        List<SimulatedSqlException> errors = [timedOut ? SimulatedSqlException.ExecutionTimeoutExpired() : SimulatedSqlException.CommandCancelled()];
        if (timedOut ? drains && !this.runsAsynchronously : !answered)
            errors.Add(SimulatedSqlException.OperationCancelled());
        if (connection is not null)
            ExtendedEvents.XeSessionEvents.Attention(connection);
        if (connection is not { AttentionEndedWrite: true })
            return SimulatedSqlException.Aggregate(errors);
        connection.AttentionEndedWrite = false;
        if (connection.TransactionBegunInExecution || (timedOut && (!drains || this.runsAsynchronously)))
            return SimulatedSqlException.Aggregate(errors);
        var terminated = SimulatedSqlException.AttentionStatementTerminatedMessage(connection);
        if (drains)
            return SimulatedSqlException.Aggregate(errors, [terminated]);
        connection.RaiseInfoMessages([terminated]);
        return SimulatedSqlException.Aggregate(errors);
    }

    /// <summary>What a reader of the command raises where a cancel or its <c>CommandTimeout</c> ended the batch as it read on, or null.</summary>
    internal SimulatedSqlException? CancellationWhileReading(bool answered) =>
        this.CancelledByTimeout() is { } expired ? this.CancellationException(expired, drains: false, answered) : null;

    /// <summary>The command's place among the threads waiting for their turn on the connection, while it waits.</summary>
    internal volatile SimulatedDbConnection.EngineCalls.Waiter? WaitingTurn;

    /// <summary>How long the command waited for its turn on the connection, which its <see cref="CommandTimeout"/> covers too.</summary>
    internal TimeSpan WaitedForTurn;

    /// <summary>The <see cref="CommandTimeout"/> left once the command has its turn, null for none.</summary>
    internal TimeSpan? TimeoutLeft =>
        this.CommandTimeout <= 0 ? null : TimeSpan.FromSeconds(this.CommandTimeout) - this.WaitedForTurn is var left && left > TimeSpan.FromMilliseconds(1) ? left : TimeSpan.FromMilliseconds(1);

    // Set while ExecuteNonQueryAsync runs the command.
    private bool runsAsynchronously;

    // Handed over with every command, so not worded for each.
    private static readonly string NonQueryWhileClosed = ClosedRefusal(nameof(ExecuteNonQuery), "closed");
    private static readonly string ScalarWhileClosed = ClosedRefusal(nameof(ExecuteScalar), "closed");
    private static readonly string ReaderWhileClosed = ClosedRefusal(nameof(ExecuteReader), "closed");

    private static string ClosedRefusal(string method, string state) =>
        $"{method} requires an open and available Connection. The connection's current state is {state}.";

    /// <summary>
    /// SqlClient's refusal to run a command without an open connection — one
    /// the caller never opened, closed, or lost to an error that ended its
    /// session — without the transaction its connection is in, or without a
    /// text, as the <see cref="InvalidOperationException"/> it throws, worded
    /// as it words it.
    /// </summary>
    private void Validate(string method)
    {
        if (this.Connection is not { } connection)
            throw new InvalidOperationException($"{method}: Connection property has not been initialized.");
        connection.RecoverKilledSession();
        if (connection.State != ConnectionState.Open)
        {
            var state = connection.State switch
            {
                ConnectionState.Broken => "broken",
                ConnectionState.Connecting => "connecting",
                _ => "closed",
            };
            throw new InvalidOperationException(ClosedRefusal(method, state));
        }
        connection.RefuseBesideOpenReader(this);
        // SqlClient's own client-side rule: while a transaction BeginTransaction
        // began or nested is pending, a command must carry it.
        var transaction = this.Transaction;
        if (transaction is null && connection.CurrentTransaction is { HoldsApiTransaction: true })
            throw new InvalidOperationException($"{method} requires the command to have a transaction when the connection assigned to the command is in a pending local transaction.  The Transaction property of the command has not been initialized.");
        if (transaction is not null && !ReferenceEquals(transaction.Connection, connection))
            throw new InvalidOperationException("The transaction is either not associated with the current connection or has been completed.");
        if (this.CommandText.Length == 0)
            throw new InvalidOperationException($"{method}: CommandText property has not been initialized");
    }

    /// <summary>Strongly-typed shadow over <see cref="DbCommand.CreateParameter"/>.</summary>
    public new SimulatedDbParameter CreateParameter() => (SimulatedDbParameter)base.CreateParameter();

    /// <summary>Strongly-typed shadow over <see cref="DbCommand.Parameters"/>.</summary>
    public new SimulatedDbParameterCollection Parameters => (SimulatedDbParameterCollection)base.Parameters;

    /// <summary>Strongly-typed shadow over <see cref="DbCommand.Connection"/>.</summary>
    public new SimulatedDbConnection? Connection
    {
        get => (SimulatedDbConnection?)base.Connection;
        set => base.Connection = value;
    }

    /// <summary>Strongly-typed shadow over <see cref="DbCommand.Transaction"/>.</summary>
    public new SimulatedDbTransaction? Transaction
    {
        get => (SimulatedDbTransaction?)base.Transaction;
        set => base.Transaction = value;
    }

    /// <summary>Strongly-typed shadow over <see cref="DbCommand.ExecuteReader()"/>.</summary>
    public new SimulatedDbDataReader ExecuteReader() => (SimulatedDbDataReader)base.ExecuteReader();

    /// <summary>Strongly-typed shadow over <see cref="DbCommand.ExecuteReader(CommandBehavior)"/>.</summary>
    public new SimulatedDbDataReader ExecuteReader(CommandBehavior behavior) => (SimulatedDbDataReader)base.ExecuteReader(behavior);
}
