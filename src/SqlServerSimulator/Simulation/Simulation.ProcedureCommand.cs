using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Runtime.ExceptionServices;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// A command of CommandType.StoredProcedure, and the TDS endpoint's RPC by name.
partial class Simulation
{
    /// <summary>
    /// Procedure-call entrypoint for <see cref="CommandType.StoredProcedure"/>:
    /// resolves <see cref="DbCommand.CommandText"/> as a procedure name,
    /// binds each <see cref="DbCommand.Parameters"/> entry to a declared
    /// parameter by name (or by direction for
    /// <see cref="ParameterDirection.ReturnValue"/>), and invokes
    /// the procedure. Output / InputOutput parameter values write back to
    /// <c>DbParameter.Value</c> at exit (mirroring SqlClient); the ReturnValue
    /// parameter captures the procedure's <c>RETURN</c> code (default 0).
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeFromCommandTypeStoredProcedure(SimulatedDbCommand command, bool continueOnError)
    {
        // Build a transient outer batch to host the call. This batch's
        // variable dict isn't used for parameter binding (procs read from
        // their child batch's own variable dict, seeded from boundValues);
        // but it's the home for the temporary writeback slots. The body runs
        // on past a statement-terminating error as one a batch's EXEC calls
        // does (probed 2026-09-28 against SQL Server 2025 over RPC).
        var batch = new BatchContext(command) { ContinueOnError = continueOnError, InRpcProcedure = true };
        // The Sch-S its name took holds the procedure for the call, and those
        // of its tables' types them, and this batch, which no dispatch loop
        // ends, gives them back as the call ends or is refused.
        try
        {
            SimulatedSqlException? ending = null;
            using (var outcomes = InvokeFromCommandTypeStoredProcedure(command, batch).GetEnumerator())
            {
                while (NextBodyOutcome(outcomes, ref ending))
                    yield return outcomes.Current;
            }
            // The call is the request's one statement, which XACT_ABORT judges
            // as it does a batch's (probed 2026-12-30 against SQL Server 2025).
            if (ending is not null)
            {
                ApplyXactAbortPromotion(batch.Connection, ending);
                // A refused table-valued argument raises two.
                batch.Connection.LastErrorNumber = ending.Errors.Last(static error => error.Class > 10).Number;
                ExceptionDispatchInfo.Throw(ending);
            }
        }
        finally
        {
            batch.ReleaseStatementSchemaLocks();
        }
    }

    private IEnumerable<SimulatedStatementOutcome> InvokeFromCommandTypeStoredProcedure(SimulatedDbCommand command, BatchContext batch)
    {
        command.FunctionResult = null;
        var procName = batch.WithoutLocalServer(ReadCalledName(command.SentText, out var groupNumber), called: true);
        try
        {
            RequireCalledDatabase(batch, procName);
        }
        catch (SimulatedSqlException missing)
        {
            missing.PreserveDiagnostics(1, "");
            throw;
        }

        // System procedures (xp_msver, sp_getapplock, …) aren't in the user
        // procedure namespace TryResolveProcedure searches — their dispatch
        // lives in ParseExec's system-proc switch, which consumes arguments by
        // parsing EXEC text. DacFx invokes xp_msver by name over TDS RPC, so
        // route a name-form system-proc call through a synthesized top-level
        // EXEC whose arguments are the RPC parameters literalized positionally.
        // Positional (not named) synthesis is required because RPC callers may
        // repeat a parameter name — DacFx passes five @optname parameters to
        // xp_msver — which named-argument synthesis would reject as duplicates.
        if (procName.Count < 4 && ResolveSystemProcedureName(batch.CurrentDatabase.Collation, procName.Leaf) is { } systemProcName)
        {
            foreach (var outcome in InvokeSystemProcedureFromRpc(batch.Connection, systemProcName, procName, command.Parameters))
                yield return outcome;
            yield break;
        }

        // Synonym targets expand to their base name here for the same reason
        // the EXEC-statement path does — see ParseExec, including carrying the
        // synonym through as the EXECUTE check's securable.
        var rpcSynonym = batch.TryResolveSynonym(procName, out var resolvedSynonym) ? resolvedSynonym : null;
        var writtenName = procName.ToString();
        procName = batch.ExpandSynonym(procName);

        // A linked server's procedure, called from there.
        Procedure? procedure = null;
        if (procName.Count < 4)
        {
            // Called by RPC, a miss is attributed to the name at line 1
            // (probed 2026-09-28 against SQL Server 2025).
            if (!batch.TryResolveProcedure(procName, out procedure) && !TryResolveFunctionToRun(batch, procName, out procedure))
            {
                var missing = NotAProcedure(batch, procName);
                missing.PreserveDiagnostics(1, procName.ToString());
                throw missing;
            }
            // A function takes any number (probed 2026-12-30 against SQL Server 2025).
            if (groupNumber != 1 && procedure.Function is null)
                procedure = procedure.Numbered?.GetValueOrDefault(groupNumber) ?? throw NoCalledProcedure(procName.ToString());
        }

        var arguments = ArgumentsOfCall(batch, procedure);
        // ReturnValue slot: lives in the outer batch's Variables under an
        // internal name so the InvokeProcedure writeback path can target it.
        // The dot prefix means user @-variables can't collide.
        string? returnCodeVarName = null;
        var returnValueWriteback = ReturnValueOf(command);
        if (returnValueWriteback is not null)
        {
            returnCodeVarName = ".rc";
            batch.Variables[returnCodeVarName] = procedure?.Function is { } returning
                ? new VariableSlot(returning.ReturnType, returning.ReturnMaxLength, SqlValue.Null(returning.ReturnType), returnValueWriteback)
                : new VariableSlot(SqlType.Int32, declaredMaxLength: null, SqlValue.FromInt32(0), returnValueWriteback);
        }

        // A call that ends in Msg 266 returned, and gives back what it returns.
        SimulatedSqlException? ending = null;
        var returned = false;
        var call = procedure is null
            ? InvokeRemoteProcedure(batch, procName, arguments, returnCodeVarName, insertExecSource: false)
            : InvokeProcedure(batch, procedure, arguments, returnCodeVarName, rpcSynonym is null ? writtenName : $"{procedure.Schema.Name}.{procedure.Name}", rpcSynonym, streams: batch.SendsAsStatementsEnd);
        using (var outcomes = call.GetEnumerator())
        {
            while (NextBodyOutcome(outcomes, ref ending))
            {
                returned |= outcomes.Current is SimulatedReturnStatus { InModule: false };
                yield return outcomes.Current;
            }
        }
        if (ending is not null && !returned)
            ExceptionDispatchInfo.Throw(ending);

        // Each OUTPUT argument's slot was written by the call.
        for (var argumentIndex = 0; argumentIndex < command.Parameters.Count; argumentIndex++)
        {
            var parameter = command.Parameters[argumentIndex];
            if (parameter.Direction is ParameterDirection.Output or ParameterDirection.InputOutput
                && batch.Variables.TryGetValue(OutputSlotKey(argumentIndex, UnprefixedName(parameter)), out var slot))
            {
                _ = ParameterBinding.WriteBack(parameter, TextSizeCursor.Apply(slot.Value, slot.DeclaredType, batch.Connection.TextSize));
            }
        }
        if (returnValueWriteback is not null && batch.Variables.TryGetValue(".rc", out var rcSlot))
        {
            if (procedure?.Function is { } function)
                command.FunctionResult = (function, rcSlot.Value);
            else if (!rcSlot.Value.IsNull)
                command.ReturnCode = rcSlot.Value.AsInt32;
            _ = ParameterBinding.WriteBack(returnValueWriteback, rcSlot.Value);
        }
        if (ending is not null)
        {
            batch.Connection.LastErrorNumber = ending.Number;
            yield return new SimulatedErrorOutcome(ending);
        }
    }

    /// <summary>The last parameter of direction <see cref="ParameterDirection.ReturnValue"/>, which receives what the call returns, or null for none.</summary>
    private static SimulatedDbParameter? ReturnValueOf(SimulatedDbCommand command)
    {
        SimulatedDbParameter? found = null;
        foreach (SimulatedDbParameter parameter in command.Parameters)
        {
            if (parameter.Direction is ParameterDirection.ReturnValue)
                found = parameter;
        }
        return found;
    }

    /// <summary>
    /// The command's parameters but its return value as the arguments of a call
    /// to <paramref name="procedure"/>, null for a linked server's, an
    /// <c>OUTPUT</c> one with a variable of <paramref name="batch"/> for the
    /// call to write.
    /// </summary>
    private static List<ProcArgument> ArgumentsOfCall(BatchContext batch, Procedure? procedure)
    {
        var parameters = batch.Parser.Command.Parameters;
        var arguments = new List<ProcArgument>(parameters.Count);
        for (var argumentIndex = 0; argumentIndex < parameters.Count; argumentIndex++)
        {
            var parameter = parameters[argumentIndex];
            if (parameter.Direction is ParameterDirection.ReturnValue)
                continue;

            // Native DB-Lib RPC (pymssql / FreeTDS and other DB-Library
            // clients) sends procedure arguments positionally with empty
            // names; an empty name binds by position (null ProcArgument name),
            // a supplied name binds by name — the same positional/named split
            // EXEC's arguments take. The output-slot dictionary key falls back
            // to the ordinal when the name is empty so writeback stays unique.
            var bareName = UnprefixedName(parameter);
            var argumentName = bareName.Length == 0 ? null : bareName;

            if (procedure is not null && TableValuedParameterBinding.CarriesTable(parameter))
            {
                var declared = argumentName is null
                    ? arguments.Count < procedure.Parameters.Length ? procedure.Parameters[arguments.Count] : null
                    : Array.Find(procedure.Parameters, declared => batch.CurrentDatabase.Collation.Equals(declared.Name, argumentName));
                var table = TableValuedParameterBinding.ForProcedure(batch, parameter, procedure, declared);
                arguments.Add(new ProcArgument(argumentName, isDefault: false, value: SqlValue.Null(SqlType.Int32), outputSlot: null, tableValue: table));
                continue;
            }

            var bound = parameter.Bound ?? ParameterBinding.Bind(parameter, batch.CurrentDatabase);

            // For OUTPUT-direction parameters we need a live VariableSlot in
            // the outer batch so InvokeProcedure can write back through it.
            // The slot's DeclaredType drives the coercion on writeback.
            VariableSlot? outputSlot = null;
            if (parameter.Direction is ParameterDirection.Output or ParameterDirection.InputOutput)
            {
                outputSlot = new VariableSlot(bound.Type, bound.MaxLength, bound.Value, parameter) { SpelledNumeric = bound.Type is DecimalSqlType };
                batch.Variables[OutputSlotKey(argumentIndex, bareName)] = outputSlot;
            }
            // A C# null (not DBNull) input is a parameter SqlClient sends with
            // its default flag and no value, which binds as an omitted
            // argument: the procedure's declared default, or Msg 201.
            var omitted = parameter.Value is null && parameter.Direction is not ParameterDirection.Output;
            arguments.Add(new ProcArgument(argumentName, isDefault: omitted, bound.Value, outputSlot, isNumericLiteral: bound.Type is DecimalSqlType));
        }
        return arguments;
    }

    private static string UnprefixedName(SimulatedDbParameter parameter) =>
        parameter.ParameterName.StartsWith('@') ? parameter.ParameterName[1..] : parameter.ParameterName;

    /// <summary>
    /// The variable an <c>OUTPUT</c> argument writes: the declared name for a
    /// named argument, else an ordinal-derived sentinel, since positional
    /// DB-Lib parameters share the empty name. Leading-dot sentinels can't
    /// collide with a real @-variable's name.
    /// </summary>
    private static string OutputSlotKey(int argumentIndex, string parameterName) =>
        parameterName.Length == 0 ? ".pos" + argumentIndex.ToString(CultureInfo.InvariantCulture) : parameterName;

    /// <summary>
    /// The name an RPC gives and the number behind its last <c>;</c>, 0 for
    /// one with no procedure. A name real can't read finds a procedure of an
    /// empty one (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static MultiPartName ReadCalledName(string text, out short groupNumber)
    {
        groupNumber = 1;
        var semicolon = text.LastIndexOf(';');
        if (semicolon >= 0 && !text.AsSpan(semicolon + 1).ContainsAnyExceptInRange('0', '9'))
        {
            _ = short.TryParse(text.AsSpan(semicolon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out groupNumber);
            text = text[..semicolon];
        }
        return Parser.Expressions.ObjectId.TryParseObjectName(text, out var name) ? name : throw NoCalledProcedure("");
    }

    /// <summary>Msg 2812 for the name an RPC called, at line 1 of the procedure of that name.</summary>
    private static SimulatedSqlException NoCalledProcedure(string name)
    {
        var missing = SimulatedSqlException.CouldNotFindStoredProcedure(name);
        missing.PreserveDiagnostics(1, name);
        return missing;
    }
}
