using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// <c>sp_refreshview @viewname</c> — rebinds a view to its sources' current
    /// shape, so a <c>SELECT *</c> view frozen at CREATE picks up an added
    /// column (and drops one that went away). Anything but a view is Msg 15165.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeSpRefreshView(BatchContext batch) =>
        this.InvokeRefreshModule(batch, "sp_refreshview", "viewname", viewsOnly: true);

    /// <summary>
    /// <c>sp_recompile @objname</c>: answers the class-0 Msg 15070 for an
    /// object in the schema namespace, Msg 15165 otherwise, each naming the
    /// argument as passed (probed 2026-09-25 against SQL Server 2025). A
    /// procedure or trigger named drops its compiled plan, and a table named
    /// takes a new <c>modify_date</c>, which every plan reading it sees as a
    /// change; a function named changes nothing a caller's plan depends on
    /// (probed 2026-10-01; see <see cref="ModulePlan"/>). The marking runs in
    /// a transaction of the procedure's own, committed ahead of Msg 15165 and
    /// of Msg 15070 (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpRecompile(BatchContext batch, string procedureName)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (objectName, _) = ParseHelpArgs(arguments, "sp_recompile", firstName: "objname");

        // An omitted name is the parameter missing; a NULL one is an object
        // no name finds, reported as '(null)' (probed 2026-10-17 against SQL
        // Server 2025).
        if (objectName is null && !arguments.Exists(static argument => !argument.IsDefault && (argument.Name is null || BuiltInToken.Equals(argument.Name, "objname"))))
            throw SimulatedSqlException.ProcedureExpectsParameter("sp_recompile", "objname");
        foreach (var outcome in InProcedureTransaction(batch, Marked(batch, objectName), ProcedureTransactionEnding.CommitFirst))
            yield return outcome;
        batch.Connection.PendingMessages.Enqueue(SimulatedSqlException.MarkedForRecompilationMessage(batch, procedureName, objectName!));
    }

    /// <summary><see cref="InvokeSpRecompile"/>'s work, once its transaction is open.</summary>
    private static IEnumerable<SimulatedStatementOutcome> Marked(BatchContext batch, string? objectName)
    {
        if (objectName is null
            || !Parser.Expressions.ObjectId.TryParseObjectName(objectName, out var name)
            || !batch.TryResolveSchema(name, out var schema)
            || !schema.TryFindInSharedNamespace(name.Leaf, out var marked))
        {
            // The procedure returns the error's number (probed 2026-10-06
            // against SQL Server 2025).
            var missing = SimulatedSqlException.CouldNotFindObjectOrNoPermission(objectName ?? "(null)");
            missing.SystemProcedureReturnCode = missing.Number;
            // A TRY catching it leaves the code unwritten (probed 2026-10-17).
            missing.CaughtBeforeReturn = batch.Connection.OpenTryFrames > 0;
            throw missing;
        }
        switch (marked)
        {
            case Procedure procedure:
                procedure.CompiledPlan = null;
                batch.Connection.Simulation.RemoveCachedPlansOf(procedure);
                break;
            case Trigger trigger:
                trigger.CompiledPlan = null;
                batch.Connection.Simulation.RemoveCachedPlansOf(trigger);
                break;
            case Storage.HeapTable table:
                table.ModifyDate = batch.CurrentStatement.UtcNow;
                Storage.VersionStore.NoteRedefined(batch, table);
                batch.Connection.Simulation.BumpSchemaVersion();
                break;
        }
        yield break;
    }

    /// <summary>
    /// <c>sp_refreshsqlmodule @name [, @namespace]</c> — the same rebinding for
    /// any module with a stored definition: a view, procedure, function or
    /// DML trigger, or the database's or server's DDL trigger that
    /// <c>@namespace</c> names as <c>DATABASE_DDL_TRIGGER</c> or
    /// <c>SERVER_DDL_TRIGGER</c>.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeSpRefreshSqlModule(BatchContext batch) =>
        this.InvokeRefreshModule(batch, "sp_refreshsqlmodule", "name", viewsOnly: false, namespaceParameter: "namespace");

    /// <summary>
    /// <c>sp_refresh_parameter_encryption @name</c> — which of a module's
    /// parameters its body makes ciphertext, settled again by the same
    /// rebinding (<see cref="EncryptionOf"/>).
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeSpRefreshParameterEncryption(BatchContext batch) =>
        this.InvokeRefreshModule(batch, "sp_refresh_parameter_encryption", "name", viewsOnly: false);

    /// <summary>
    /// Re-runs the module's stored <c>CREATE</c> text as an <c>ALTER</c>, under
    /// the <c>QUOTED_IDENTIFIER</c> / <c>ANSI_NULLS</c> it was created with —
    /// the ALTER path already keeps the object id, permissions and a view's
    /// INSTEAD OF triggers. A body that no longer binds reports its binder
    /// error, and a schema-bound module is left alone with the class-0
    /// Msg 2023 (all probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeRefreshModule(BatchContext batch, string procedureName, string parameterName, bool viewsOnly, string? namespaceParameter = null)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (objectName, objectNamespace) = ParseHelpArgs(arguments, procedureName, namespaceParameter, firstName: parameterName);
        if (objectName is null)
            throw SimulatedSqlException.ProcedureExpectsParameter(procedureName, parameterName);

        SchemaObject? module = null;
        if (arguments.Count > 1 && !BuiltInToken.EqualsAny(objectNamespace ?? "", "OBJECT"))
        {
            module = BuiltInToken.EqualsAny(objectNamespace ?? "", "DATABASE_DDL_TRIGGER") && batch.CurrentDatabase.DdlTriggers.TryGetValue(objectName.Trim('[', ']'), out var databaseTrigger) ? databaseTrigger
                : BuiltInToken.EqualsAny(objectNamespace ?? "", "SERVER_DDL_TRIGGER") && this.ServerTriggers.TryGetValue(objectName.Trim('[', ']'), out var serverTrigger) ? serverTrigger
                : null;
        }
        else if (Parser.Expressions.ObjectId.TryParseObjectName(objectName, out var name)
            && batch.TryResolveSchema(name, out var schema)
            && schema.TryFindInSharedNamespace(name.Leaf, out var found))
        {
            module = found switch
            {
                View => found,
                Procedure or UserDefinedFunction or Trigger when !viewsOnly => found,
                _ => null,
            };
        }
        if (module is null)
            throw SimulatedSqlException.CouldNotFindObjectOrNoPermission(objectName);

        if (module is View { IsSchemaBound: true } or UserDefinedFunction { IsSchemaBound: true })
        {
            // Named as the argument spelled it (probed 2026-09-25), from
            // line 47 of the internal procedure both front doors call (probed
            // 2026-10-04 against SQL Server 2025).
            batch.Connection.PendingMessages.Enqueue(SimulatedSqlException.SystemProcedureMessage(
                batch, "sys.sp_refreshsqlmodule_internal", 47, 2023, $"Metadata was not updated for the schema-bound object '{objectName}'."));
            yield break;
        }

        // An encrypted module keeps no text to rebind from.
        if (module.DefinitionText is not { } definition)
            yield break;

        // Real's statements around the rebinding, which runs inside a TRY in
        // a transaction of the procedure's own and sends nothing of its own
        // (captured 2026-10-17 against SQL Server 2025).
        foreach (var step in ProcedureSteps(batch, "SIISII"))
            yield return step;
        foreach (var outcome in ProcedureTransactionSteps(batch, Rebound(definition)))
            yield return outcome;
        foreach (var step in ProcedureSteps(batch, "SXS"))
            yield return step;

        IEnumerable<SimulatedStatementOutcome> Rebound(string definition)
        {
            yield return StatementDone(batch, StatementDoneKind.BeginTry);
            var connection = batch.Connection;
            var savedQuotedIdentifiers = connection.QuotedIdentifiers;
            var savedAnsiNulls = connection.AnsiNulls;
            var savedSuppression = connection.SuppressDdlTriggers;
            connection.QuotedIdentifiers = module.UsesQuotedIdentifier;
            connection.AnsiNulls = module.UsesAnsiNulls;
            // The rebinding is no ALTER to a DDL trigger (probed 2027-01-01
            // against SQL Server 2025).
            connection.SuppressDdlTriggers = true;
            connection.RefreshesModule = true;
            try
            {
                var verbStart = ModuleVerbStart(definition);
                var alter = definition[..verbStart] + "ALTER" + definition[(verbStart + "CREATE".Length)..];
                foreach (var outcome in this.ExecuteDynamicBatch(batch, alter, preDeclaredVariables: null))
                {
                    if (outcome is SimulatedErrorOutcome or SimulatedInfoOutcome or SimulatedQueryResult)
                        yield return outcome;
                }
            }
            finally
            {
                connection.QuotedIdentifiers = savedQuotedIdentifiers;
                connection.AnsiNulls = savedAnsiNulls;
                connection.SuppressDdlTriggers = savedSuppression;
                connection.RefreshesModule = false;
            }
            foreach (var step in ProcedureSteps(batch, "IIE"))
                yield return step;
        }
    }
}
