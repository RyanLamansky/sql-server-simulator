using System.Collections.Frozen;
using System.Data;
using System.Globalization;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Network;

internal sealed partial class TdsSession
{
    /// <summary>
    /// Handles an RPC request message: sp_executesql, the prepared-statement
    /// family, and direct stored-procedure invocation. A message may carry
    /// several requests separated by the batch flag.
    /// </summary>
    private async ValueTask ExecuteRpcMessageAsync(TdsMessage message, TdsTokenWriter writer, CancellationToken cancellationToken)
    {
        if (this.ResetRequested(message))
        {
            if (!this.TryResetConnection(writer))
                return;
            writer.WriteResetConnectionAck();
        }
        this.connection!.PendingQueryNotification = QueryNotificationRequest.FromAllHeaders(message.Payload);
        this.connection.Session.RequestActivity = ReadTraceActivity(message.Payload);

        List<TdsRpcRequest> requests;
        SimulatedSqlException? refused;
        try
        {
            requests = TdsRpcRequest.ParseMessage(message.Payload, this.connection!, out refused);
        }
        catch (NotSupportedException ex)
        {
            writer.WriteErrorOrInfo(Tds.TokenError, 50000, 1, 16, $"SqlServerSimulator: {ex.Message}", "SIMULATED", "", 1);
            writer.WriteDoneToken(Tds.TokenDoneProc, Tds.DoneError, 0, StatementDoneKind.Execute);
            return;
        }

        this.databaseAtMessageStart = this.connection!.Database;
        for (var i = 0; i < requests.Count; i++)
        {
            var moreRequests = i < requests.Count - 1 || refused is not null;
            try
            {
                await this.DispatchRpcAsync(requests[i], writer, moreRequests, cancellationToken).ConfigureAwait(true);
            }
            catch (SimulatedSqlException cancelled) when (this.connection.ExecutionCancellationRequested)
            {
                // A cursor call, which no command of its own settles; the
                // session loop acknowledges it, with the Msg 3621 of a
                // positioned write.
                this.connection.SettleCancelledExecution();
                this.connection.AttentionEndedWrite |= Array.Exists([.. cancelled.Errors], static error => error.Number == 3621);
                return;
            }
            catch (SimulatedSqlException ex)
            {
                _ = this.FlushInfoMessages(writer);
                this.connection.LastErrorNumber = ex.Number;
                WriteErrors(writer, ex);
                if (!moreRequests)
                    this.WriteSessionEnvChangesIfAny(writer);
                writer.WriteDoneToken(Tds.TokenDoneProc, (ushort)(Tds.DoneError | (moreRequests ? Tds.DoneMore : Tds.DoneFinal)), 0, StatementDoneKind.Execute);
            }
            catch (NotSupportedException ex)
            {
                _ = this.FlushInfoMessages(writer);
                writer.WriteErrorOrInfo(Tds.TokenError, 50000, 1, 16, $"SqlServerSimulator: {ex.Message}", "SIMULATED", "", 1);
                if (!moreRequests)
                    this.WriteSessionEnvChangesIfAny(writer);
                writer.WriteDoneToken(Tds.TokenDoneProc, (ushort)(Tds.DoneError | (moreRequests ? Tds.DoneMore : Tds.DoneFinal)), 0, StatementDoneKind.Execute);
            }
#pragma warning disable CA1031 // Deliberate: an unmodeled statement must not cost the whole session — see IsRecoverableStatementFault.
            catch (Exception ex) when (IsRecoverableStatementFault(ex, writer))
            {
                _ = this.FlushInfoMessages(writer);
                WriteUnexpectedStatementFault(writer, ex);
                if (!moreRequests)
                    this.WriteSessionEnvChangesIfAny(writer);
                writer.WriteDoneToken(Tds.TokenDoneProc, (ushort)(Tds.DoneError | (moreRequests ? Tds.DoneMore : Tds.DoneFinal)), 0, StatementDoneKind.Execute);
            }
#pragma warning restore CA1031
        }

        if (refused is null || this.connection.ExecutionCancellationRequested)
            return;
        // The transaction it ends is announced after it, or ODBC, whose
        // manual-commit mode counts on the notice, rolls back one there no
        // longer is (Msg 3903).
        Simulation.NoteRefusedRequest(this.connection, refused);
        WriteErrors(writer, refused);
        this.WriteTransactionEnvChanges(writer);
        writer.WriteDoneToken(Tds.TokenDone, Tds.DoneError, 0, StatementDoneKind.Batch);
    }

    private async ValueTask DispatchRpcAsync(TdsRpcRequest request, TdsTokenWriter writer, bool moreRequests, CancellationToken cancellationToken)
    {
        var procId = request.ProcId;
        if (procId == 0 && request.ProcName.Length != 0)
            procId = WellKnownProcId(request.ProcName);

        // SQL Server's OLE DB provider resets a pooled session by calling
        // sp_reset_connection by name, where SqlClient sets the message's
        // reset flag; either way the session starts over.
        if (procId == 0 && string.Equals(request.ProcName, "sp_reset_connection", StringComparison.OrdinalIgnoreCase))
        {
            if (!this.TryResetConnection(writer))
                return;
            writer.WriteReturnStatus(0);
            writer.WriteDoneToken(Tds.TokenDoneProc, moreRequests ? Tds.DoneMore : Tds.DoneFinal, 0, StatementDoneKind.Execute);
            return;
        }

        this.RequireArguments(procId, request.Parameters);
        switch (procId)
        {
            case 0:
                await this.ExecuteProcedureRpcAsync(request, writer, moreRequests, cancellationToken).ConfigureAwait(true);
                break;
            case Tds.ProcIdCursor:
            case Tds.ProcIdCursorOpen:
            case Tds.ProcIdCursorPrepare:
            case Tds.ProcIdCursorExecute:
            case Tds.ProcIdCursorPrepExec:
            case Tds.ProcIdCursorUnprepare:
            case Tds.ProcIdCursorFetch:
            case Tds.ProcIdCursorOption:
            case Tds.ProcIdCursorClose:
                this.DispatchCursorRpc(procId, request, writer, moreRequests);
                break;
            case Tds.ProcIdExecuteSql:
                {
                    var statement = ParameterText(request.Parameters, 0);
                    var declaration = request.Parameters.Count >= 2 ? DeclarationText(request.Parameters, 1) : null;
                    // Value params (index 2+) arrive positional/unnamed (name='')
                    // from native drivers like mssql-jdbc's PreparedStatement;
                    // name them from the declaration (index 1) so `@P0` binds, the
                    // same mapping sp_execute / sp_prepexec use. SqlClient names
                    // its own sp_executesql params, so they pass through unchanged.
                    var bound = request.Parameters.Count >= 2
                        ? NameUnnamedParameters(request.Parameters, 2, ParseDeclarationNames(declaration!))
                        : [.. request.Parameters.Skip(1)];
                    await this.ExecuteStatementRpcAsync(statement, declaration, bound, request.Parameters.Count - bound.Count, handleReturn: null, writer, moreRequests, cancellationToken).ConfigureAwait(true);
                    break;
                }

            case Tds.ProcIdPrepare:
                {
                    var handle = this.connection!.Prepare(ParameterText(request.Parameters, 2), DeclarationText(request.Parameters, 1));
                    // The RETURN_METADATA option (1) describes the statement's
                    // result as an empty result set ahead of the handle — what
                    // SQL Server's OLE DB provider reads an OPENQUERY's
                    // columns from.
                    if (request.Parameters.Count > 3 && request.Parameters[3].Value is not (null or DBNull)
                        && (Convert.ToInt32(request.Parameters[3].Value, CultureInfo.InvariantCulture) & 1) != 0
                        && this.connection.Simulation.IsOneQueryOrWrite(this.connection.PreparedStatements[handle].Statement, this.connection)
                        && await this.DescribePreparedStatementAsync(this.connection.PreparedStatements[handle], writer, cancellationToken).ConfigureAwait(true))
                    {
                        return;
                    }
                    TdsTypeCodec.WriteReturnValue(writer, 0, request.Parameters[0].Name, DbType.Int32, handle);
                    writer.WriteReturnStatus(0);
                    writer.WriteDoneToken(Tds.TokenDoneProc, moreRequests ? Tds.DoneMore : Tds.DoneFinal, 0, StatementDoneKind.Execute);
                    break;
                }

            case Tds.ProcIdExecute:
                {
                    var handle = Convert.ToInt32(request.Parameters[0].Value, CultureInfo.InvariantCulture);
                    if (!this.connection!.PreparedStatements.TryGetValue(handle, out var prepared))
                        throw AtLineOne(SimulatedSqlException.CouldNotFindPreparedStatement(handle, state: 1));

                    var bound = NameUnnamedParameters(request.Parameters, 1, prepared.ParameterNames);
                    await this.ExecuteStatementRpcAsync(prepared.Statement, prepared.Declaration, bound, request.Parameters.Count - bound.Count, handleReturn: null, writer, moreRequests, cancellationToken, byHandle: true).ConfigureAwait(true);
                    break;
                }

            case Tds.ProcIdPrepExec:
                {
                    var handleName = request.Parameters[0].Name;
                    var handle = this.connection!.Prepare(ParameterText(request.Parameters, 2), DeclarationText(request.Parameters, 1));
                    var prepared = this.connection.PreparedStatements[handle];
                    // The value params (index 3+) arrive positional/unnamed from
                    // native ODBC / OLE DB (name=''); name them from the prepared
                    // declaration so `@P1` binds, the same mapping sp_execute uses.
                    var bound = NameUnnamedParameters(request.Parameters, 3, prepared.ParameterNames);
                    await this.ExecuteStatementRpcAsync(prepared.Statement, prepared.Declaration, bound, request.Parameters.Count - bound.Count, (handleName, handle), writer, moreRequests, cancellationToken).ConfigureAwait(true);
                    break;
                }

            case Tds.ProcIdUnprepare:
                var released = AsInt(request.Parameters, 0);
                if (!Simulation.Unprepare(this.connection!, released))
                    throw AtLineOne(SimulatedSqlException.CouldNotFindPreparedStatement(released, state: 8));
                writer.WriteReturnStatus(0);
                writer.WriteDoneToken(Tds.TokenDoneProc, moreRequests ? Tds.DoneMore : Tds.DoneFinal, 0, StatementDoneKind.Execute);
                break;
            default:
                writer.WriteErrorOrInfo(
                    Tds.TokenError, 50000, 1, 16,
                    $"The SqlServerSimulator network listener does not support the well-known RPC procedure id {procId}.",
                    "SIMULATED", "", 1);
                writer.WriteDoneToken(Tds.TokenDoneProc, (ushort)(Tds.DoneError | (moreRequests ? Tds.DoneMore : Tds.DoneFinal)), 0, StatementDoneKind.Execute);
                break;
        }
    }

    /// <summary>
    /// Sends a prepared statement's result metadata: the statement run under
    /// <c>SET FMTONLY ON</c>, which answers each query with its columns and no
    /// rows and runs nothing. True when an attention cancelled it.
    /// </summary>
    private async ValueTask<bool> DescribePreparedStatementAsync(PreparedStatement prepared, TdsTokenWriter writer, CancellationToken cancellationToken)
    {
        using var command = CreateCommand(this.connection!);
#pragma warning disable CA2100 // This IS a SQL endpoint: the statement is the client's query by design.
        command.CommandText = prepared.Statement;
#pragma warning restore CA2100
        command.ScopeTempTablesToBatch = true;
        command.ParameterDeclaration = prepared.Declaration.Length == 0 ? null : prepared.Declaration;
        // Nothing runs, but each declared parameter is supplied — as NULL —
        // so the statement binds as an execution with values would.
        foreach (var name in prepared.ParameterNames)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.DbType = DbType.String;
            parameter.Value = DBNull.Value;
            _ = command.Parameters.Add(parameter);
        }
        command.YieldsBetweenStatements = this.multiplexer is not null;
        command.StreamsResultRows = true;
        var connection = this.connection!;
        var savedFmtOnly = connection.FmtOnly;
        connection.FmtOnly = true;
        try
        {
            return await this.StreamOutcomesAsync(command, writer, Tds.TokenDoneInProc, trailingTokensFollow: true, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            connection.FmtOnly = savedFmtOnly;
            this.rpcEndingError = null;
        }
    }

    /// <summary>
    /// Runs a statement with bound wire parameters (sp_executesql / sp_execute /
    /// sp_prepexec), which come after <paramref name="leading"/> arguments of
    /// the procedure's own: an output one is returned under its place among
    /// them all.
    /// </summary>
    private async ValueTask ExecuteStatementRpcAsync(
        string statement,
        string? declaration,
        List<TdsRpcParameter> boundParameters,
        int leading,
        (string Name, int Handle)? handleReturn,
        TdsTokenWriter writer,
        bool moreRequests,
        CancellationToken cancellationToken,
        bool byHandle = false)
    {
        using var command = CreateCommand(this.connection!);
#pragma warning disable CA2100 // This IS a SQL endpoint: the statement is the client's query by design.
        command.CommandText = statement;
#pragma warning restore CA2100
        // SQL Server runs an sp_executesql / sp_execute / sp_prepexec statement
        // in a nested scope, so a #temp it creates is dropped when it returns —
        // without this, tedious (whose execSql routes every statement through
        // sp_executesql) leaks temp tables across calls and a re-run
        // `create table #t` collides with Msg 2714.
        command.ScopeTempTablesToBatch = true;
        command.ParameterDeclaration = declaration;
        command.YieldsBetweenStatements = this.multiplexer is not null;
        command.StreamsResultRows = true;

        var outputs = new List<(int Ordinal, TdsRpcParameter Wire, SimulatedDbParameter Bound)>();
        for (var i = 0; i < boundParameters.Count; i++)
        {
            var bound = AddParameter(command, boundParameters[i]);
            if (boundParameters[i].IsOutput)
                outputs.Add((leading + i, boundParameters[i], bound));
        }

        // A cancelled RPC skips its trailing RETURNSTATUS / RETURNVALUE /
        // DONEPROC: the batch loop emits the single DONE_ATTN acknowledgment.
        if (await this.StreamOutcomesAsync(command, writer, Tds.TokenDoneInProc, trailingTokensFollow: true, cancellationToken).ConfigureAwait(true))
            return;

        // Statements an error ended close with a DONEPROC carrying it, after
        // the error's number as the return status and the output parameters as
        // they were sent when it was raised compiling one, and after nothing
        // when it was raised running one. A text that didn't compile wasn't
        // prepared either: sp_prepexec returns 8180 and no handle, with the
        // message too where no statement ran (probed 2026-12-30); and
        // sp_execute returns as a procedure does, -6 past an error (captured
        // 2026-09-28 and 2026-12-27 from SQL Server 2025).
        var ended = this.rpcEndingError is not null;
        this.rpcEndingError = null;
        if (command.ReturnCode is { } returnCode)
        {
            var unprepared = ended && handleReturn is not null;
            if (unprepared && this.rpcEndedAtOnce)
            {
                var notPrepared = AtLineOne(SimulatedSqlException.StatementsCouldNotBePrepared());
                this.connection!.LastErrorNumber = notPrepared.Number;
                WriteErrors(writer, notPrepared);
            }
            writer.WriteReturnStatus(unprepared ? 8180 : byHandle && !ended && returnCode != 0 ? -6 : returnCode);
            if (handleReturn is { } handleValue)
            {
                if (unprepared)
                    _ = this.connection!.PreparedStatements.Remove(handleValue.Handle);
                TdsTypeCodec.WriteReturnValue(writer, 0, handleValue.Name, DbType.Int32, unprepared ? null : handleValue.Handle);
            }
            WriteOutputReturnValues(writer, outputs, this.connection!.CurrentDatabase.Name);
        }

        if (!moreRequests)
            this.WriteSessionEnvChangesIfAny(writer);
        writer.WriteDoneToken(Tds.TokenDoneProc, (ushort)((ended ? Tds.DoneError : 0) | (moreRequests ? Tds.DoneMore : Tds.DoneFinal)), 0, StatementDoneKind.Execute);
    }

    /// <summary>Direct stored-procedure invocation by name.</summary>
    private async ValueTask ExecuteProcedureRpcAsync(TdsRpcRequest request, TdsTokenWriter writer, bool moreRequests, CancellationToken cancellationToken)
    {
        using var command = CreateCommand(this.connection!);
        command.CommandType = CommandType.StoredProcedure;
#pragma warning disable CA2100 // This IS a SQL endpoint: the procedure name is the client's request by design.
        command.CommandText = request.ProcName;
#pragma warning restore CA2100
        command.YieldsBetweenStatements = this.multiplexer is not null;
        command.StreamsResultRows = true;

        var returnParameter = command.CreateParameter();
        returnParameter.ParameterName = "@RETURN_VALUE";
        returnParameter.Direction = ParameterDirection.ReturnValue;
        returnParameter.DbType = DbType.Int32;
        _ = command.Parameters.Add(returnParameter);

        var outputs = new List<(int Ordinal, TdsRpcParameter Wire, SimulatedDbParameter Bound)>();
        for (var i = 0; i < request.Parameters.Count; i++)
        {
            var bound = AddParameter(command, request.Parameters[i]);
            if (request.Parameters[i].IsOutput)
                outputs.Add((i, request.Parameters[i], bound));
        }

        // A cancelled RPC skips its trailing RETURNSTATUS / RETURNVALUE /
        // DONEPROC: the batch loop emits the single DONE_ATTN acknowledgment.
        if (await this.StreamOutcomesAsync(command, writer, Tds.TokenDoneInProc, trailingTokensFollow: true, cancellationToken).ConfigureAwait(true))
            return;

        if (this.rpcEndingError is not null)
        {
            this.rpcEndingError = null;
            // Msg 266 ends a call that returned, its status sent ahead of the
            // error (captured 2026-12-30 from SQL Server 2025).
            if (command.ReturnCode is not null)
                WriteOutputReturnValues(writer, outputs, this.connection!.CurrentDatabase.Name);
            if (!moreRequests)
                this.WriteSessionEnvChangesIfAny(writer);
            writer.WriteDoneToken(Tds.TokenDoneProc, (ushort)(Tds.DoneError | (moreRequests ? Tds.DoneMore : Tds.DoneFinal)), 0, StatementDoneKind.Execute);
            return;
        }

        if (command.FunctionResult is { } result)
            TdsTypeCodec.WriteFunctionValue(writer, result.Function, result.Value, this.connection!.CurrentDatabase.Name);
        else
            writer.WriteReturnStatus(returnParameter.Value is int returnCode ? returnCode : 0);
        WriteOutputReturnValues(writer, outputs, this.connection!.CurrentDatabase.Name);

        if (!moreRequests)
            this.WriteSessionEnvChangesIfAny(writer);
        writer.WriteDoneToken(Tds.TokenDoneProc, moreRequests ? Tds.DoneMore : Tds.DoneFinal, 0, StatementDoneKind.Execute);
    }

    /// <summary>
    /// The well-known RPC procedures SqlClient (and legacy ODBC / OLE DB) may
    /// send by name rather than by numeric ProcID — <c>sp_executesql</c>, the
    /// prepared-statement family and the API-server-cursor family. Returns 0 for any other name (a genuine
    /// stored-procedure call routed to <see cref="ExecuteProcedureRpcAsync"/>).
    /// </summary>
    private static ushort WellKnownProcId(string procName) =>
        WellKnownProcIds.TryGetValue(procName, out var id) ? id : (ushort)0;

    private static readonly FrozenDictionary<string, ushort> WellKnownProcIds = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
    {
        ["sp_executesql"] = Tds.ProcIdExecuteSql,
        ["sp_cursor"] = Tds.ProcIdCursor,
        ["sp_cursoropen"] = Tds.ProcIdCursorOpen,
        ["sp_cursorprepare"] = Tds.ProcIdCursorPrepare,
        ["sp_cursorexecute"] = Tds.ProcIdCursorExecute,
        ["sp_cursorprepexec"] = Tds.ProcIdCursorPrepExec,
        ["sp_cursorunprepare"] = Tds.ProcIdCursorUnprepare,
        ["sp_cursorfetch"] = Tds.ProcIdCursorFetch,
        ["sp_cursoroption"] = Tds.ProcIdCursorOption,
        ["sp_cursorclose"] = Tds.ProcIdCursorClose,
        ["sp_prepare"] = Tds.ProcIdPrepare,
        ["sp_execute"] = Tds.ProcIdExecute,
        ["sp_prepexec"] = Tds.ProcIdPrepExec,
        ["sp_unprepare"] = Tds.ProcIdUnprepare,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// RETURNVALUE tokens for a request's output-direction parameters, each the
    /// engine's value in its declared type
    /// (<see cref="SimulatedDbParameter.OutputSqlValue"/>), or the one the
    /// client sent when the batch never reached its write-back.
    /// </summary>
    private static void WriteOutputReturnValues(TdsTokenWriter writer, List<(int Ordinal, TdsRpcParameter Wire, SimulatedDbParameter Bound)> outputs, string databaseName)
    {
        foreach (var (ordinal, wire, bound) in outputs)
        {
            if ((bound.OutputSqlValue ?? wire.Value as SqlValue?) is { } value)
            {
                // A return value has no form for a deprecated large object,
                // which a declaration may name where the client sends another.
                TdsTypeCodec.WriteReturnValue(
                    writer,
                    checked((ushort)ordinal),
                    wire.Name,
                    value.Type switch
                    {
                        ImageSqlType => value.CoerceTo(VarbinarySqlType.MaxForm),
                        NTextSqlType => value.CoerceTo(SqlType.NVarcharMax),
                        TextSqlType => value.CoerceTo(SqlType.VarcharMax),
                        _ => value,
                    },
                    databaseName);
            }
            else
            {
                TdsTypeCodec.WriteReturnValue(writer, checked((ushort)ordinal), wire.Name, wire.DbType, bound.Value);
            }
        }
    }

    private static SimulatedDbParameter AddParameter(SimulatedDbCommand command, TdsRpcParameter wire)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = wire.Name;

        // A table-valued parameter carries its decoded rows; setting the
        // TypeName + structured value routes it through the engine's
        // Structured-parameter binding (into TableVariables), the same path the
        // in-process ADO.NET Structured parameter takes.
        if (wire.Value is TableValuedParameterData tvp)
        {
            parameter.TypeName = tvp.TypeName;
            parameter.Value = tvp;
            parameter.Direction = ParameterDirection.Input;
            _ = command.Parameters.Add(parameter);
            return parameter;
        }

        parameter.DbType = wire.DbType;
        // A parameter left to its default carries C# null, which the engine
        // reads as not supplied, as SqlClient's own null Value means.
        parameter.Value = wire.IsDefault ? null : wire.Value ?? DBNull.Value;
        parameter.Direction = wire.IsOutput ? ParameterDirection.InputOutput : ParameterDirection.Input;
        parameter.FromWire = true;
        if (wire.Size != 0)
            parameter.Size = wire.Size;
        parameter.Precision = wire.Precision;
        parameter.Scale = wire.Scale;

        _ = command.Parameters.Add(parameter);
        return parameter;
    }

    /// <summary>
    /// Names each unnamed positional parameter from <paramref name="skip"/>
    /// onward using the prepared statement's declared parameter names, in
    /// order. Native ODBC / OLE DB drivers send prepared-statement value
    /// parameters positionally (name=''); SqlClient names its own, so this
    /// mapping is what lets both bind. Already-named parameters and any beyond
    /// the declared count pass through unchanged. Shared by sp_execute and
    /// sp_prepexec.
    /// </summary>
    internal static List<TdsRpcParameter> NameUnnamedParameters(List<TdsRpcParameter> parameters, int skip, List<string> names)
    {
        var bound = new List<TdsRpcParameter>(Math.Max(0, parameters.Count - skip));
        for (var i = skip; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            if (parameter.Name.Length == 0 && i - skip < names.Count)
                parameter = new TdsRpcParameter(names[i - skip], parameter.IsOutput, parameter.DbType, parameter.Value, parameter.Size, parameter.Precision, parameter.Scale) { IsDefault = parameter.IsDefault };

            bound.Add(parameter);
        }

        return bound;
    }

    // A NULL one is a batch of no statements.
    private static string ParameterText(List<TdsRpcParameter> parameters, int index) =>
        parameters[index].Value as string is { Length: > 0 } text ? text : " ";

    /// <summary>
    /// Refuses a call of one of the well-known procedures that lacks an argument
    /// it needs, or has one of another type (probed 2026-12-30 against SQL
    /// Server 2025).
    /// </summary>
    private void RequireArguments(ushort procId, List<TdsRpcParameter> parameters)
    {
        switch (procId)
        {
            case Tds.ProcIdExecuteSql:
                RequireSupplied("sp_executesql", 10, "statement");
                RequireUnicode(0, "@statement", 2);
                RequireUnicode(1, "@params", 3);
                break;
            case Tds.ProcIdPrepare or Tds.ProcIdPrepExec:
                RequireSupplied(procId == Tds.ProcIdPrepare ? "sp_prepare" : "sp_prepexec", 11, "handle", "params", "stmt");
                RequireInteger(0, "@handle", 2);
                RequireUnicode(1, "params", 3);
                RequireUnicode(2, "@statement", 2);
                if (procId == Tds.ProcIdPrepare)
                    RequireInteger(3, "@options", 3);
                if (!parameters[0].IsOutput)
                    throw EndingTheTransaction(SimulatedSqlException.FormalParameterNotOutput(procId == Tds.ProcIdPrepare ? "sp_prepare" : "sp_prepexec", "@handle", procId == Tds.ProcIdPrepare ? (byte)52 : (byte)53));
                break;
            case Tds.ProcIdUnprepare or Tds.ProcIdCursorUnprepare:
                RequireSupplied("sp_unprepare/sp_cursorunprepare", 13, "handle");
                if (parameters.Count > 1)
                    throw EndingTheTransaction(SimulatedSqlException.TooManyArgumentsToFunction("sp_unprepare", state: 5));
                RequireInteger(0, "@handle", 2);
                break;
            case Tds.ProcIdCursorOpen:
                RequireCount("sp_cursoropen", 2, 29);
                RequireStatement("sp_cursoropen", 1);
                break;
            case Tds.ProcIdCursorPrepare:
                RequireCount("sp_cursorprepare", 3, 5);
                RequireStatement("sp_cursorprepare", 2);
                break;
            case Tds.ProcIdCursorPrepExec:
                RequireCount("sp_cursorprepexec", 4, 29);
                RequireStatement("sp_cursorprepexec", 3);
                break;
            case Tds.ProcIdCursorExecute:
                RequireCount("sp_cursorexecute", 1, 5);
                RequireInputHandle("sp_cursorexecute", "prepared handle", 16);
                break;
            case Tds.ProcIdCursor:
                RequireCount("sp_cursor", 1, 1);
                RequireInputHandle("sp_cursor", "cursor", 1);
                break;
            case Tds.ProcIdCursorFetch:
                RequireCount("sp_cursorfetch", 1, 1);
                RequireInputHandle("sp_cursorfetch", "cursor", 1);
                break;
            case Tds.ProcIdCursorOption:
                RequireCount("sp_cursoroption", 1, 1);
                RequireInputHandle("sp_cursoroption", "cursor", 1);
                break;
            case Tds.ProcIdCursorClose:
                RequireCount("sp_cursorclose", 1, 1);
                RequireInputHandle("sp_cursorclose", "cursor", 1);
                break;
        }

        SimulatedSqlException EndingTheTransaction(SimulatedSqlException refused)
        {
            Simulation.NoteRefusedRequest(this.connection!, refused);
            return AtLineOne(refused);
        }

        void RequireInputHandle(string procedure, string name, byte state)
        {
            if (parameters[0].IsOutput)
                throw AtLineOne(SimulatedSqlException.ApiCursorParameterInvalid(procedure, name, state));
        }

        void RequireSupplied(string procedure, byte state, params ReadOnlySpan<string> names)
        {
            if (parameters.Count < names.Length)
                throw AtLineOne(SimulatedSqlException.ProcedureExpectsParameter(procedure, names[parameters.Count], state));
        }

        void RequireUnicode(int index, string name, byte state)
        {
            if (index < parameters.Count && parameters[index].DbType is not (DbType.String or DbType.StringFixedLength))
                throw AtLineOne(SimulatedSqlException.ProcedureExpectsParameterOfType(name, "ntext/nchar/nvarchar", state));
        }

        void RequireInteger(int index, string name, byte state)
        {
            if (index < parameters.Count && parameters[index].DbType is not (DbType.Int32 or DbType.Int64 or DbType.Int16 or DbType.Byte))
                throw AtLineOne(SimulatedSqlException.ProcedureExpectsParameterOfType(name, "int", state));
        }

        void RequireCount(string procedure, int count, byte state)
        {
            if (parameters.Count < count)
                throw AtLineOne(SimulatedSqlException.ApiCursorWrongParameterCount(procedure, state));
        }

        void RequireStatement(string procedure, int index)
        {
            if (parameters[index].Value is not string)
                throw AtLineOne(SimulatedSqlException.ApiCursorParameterInvalid(procedure, "stmt", 18));
        }
    }

    /// <summary>
    /// A parameter-declaration argument, which may be NULL for a statement
    /// taking no parameters — SQL Server's OLE DB provider prepares a linked
    /// server's statements so — and reads as an empty declaration then.
    /// </summary>
    private static string DeclarationText(List<TdsRpcParameter> parameters, int index) =>
        index < parameters.Count && parameters[index].Value is null or DBNull ? "" : ParameterText(parameters, index);

    /// <summary>
    /// Extracts the parameter names from a declaration string like
    /// <c>@a int, @b decimal(10,2) OUTPUT</c>.
    /// </summary>
    private static List<string> ParseDeclarationNames(string declaration) =>
        [.. Simulation.SplitParameterDeclaration(declaration).Select(declared => declared.Name)];
}
