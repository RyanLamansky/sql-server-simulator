using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Executes a scalar UDF body and returns the function's result. Allocates
    /// a child <see cref="BatchContext"/> via the UDF-body constructor, seeds
    /// the parameter variables from <paramref name="argValues"/> (with any
    /// <paramref name="isDefault"/> slots evaluated from the parameter's
    /// stored default expression), bumps the connection's
    /// <see cref="SimulatedDbConnection.NestingLevel"/>, and dispatches the
    /// body through the existing statement loop. The body's value-form
    /// <c>RETURN &lt;expr&gt;</c> lands its result in
    /// <see cref="BatchContext.UdfFrame"/>'s
    /// <see cref="UdfFrame.ReturnedValue"/>, which this method reads after
    /// dispatch completes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Probe-confirmed semantics:
    /// </para>
    /// <list type="bullet">
    /// <item><c>WITH RETURNS NULL ON NULL INPUT</c>: any NULL arg
    /// short-circuits before the body dispatches; returns typed NULL.</item>
    /// <item>Recursion cap: 32 levels. Msg 217 fires when entering the body
    /// would exceed it.</item>
    /// <item>A body whose last statement is no RETURN is refused at CREATE
    /// (Msg 455), so none falls through.</item>
    /// </list>
    /// </remarks>
    internal SqlValue InvokeScalarFunction(
        BatchContext outerBatch,
        ScalarFunction function,
        SqlValue[] argValues,
        bool[] isDefault,
        HeapTable?[]? tableArguments = null,
        RecursionLimit? recursion = null,
        bool mayInline = true)
    {
        var connection = outerBatch.Connection;
        // EXECUTE-permission check at the invocation seam: once per statement,
        // covering the non-query (SET / IF operand) contexts the read-source
        // sink doesn't reach. Query-context invocations were pre-memoized by
        // CheckReadSources so they aren't re-checked per row.
        PermissionEnforcement.CheckScalarFunctionExecute(outerBatch, function);
        if (connection.NestingLevel >= SimulatedDbConnection.MaxNestingLevel)
            throw SimulatedSqlException.MaximumNestingLevelExceeded();

        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        for (var i = 0; i < function.Parameters.Length; i++)
        {
            var param = function.Parameters[i];
            if (param.TableType is not null)
                continue;
            var type = this.ArgumentType(outerBatch, function, param);
            // A DEFAULT for a parameter declaring none passes NULL (probed
            // 2026-10-04 against SQL Server 2025).
            var value = !isDefault[i] ? argValues[i]
                : param.Default is { } defaultExpr
                    ? defaultExpr.Run(new RuntimeContext(_ => throw SimulatedSqlException.MustDeclareScalarVariable(""), outerBatch))
                        .CoerceTo(type)
                    : SqlValue.Null(type);
            // RETURNS NULL ON NULL INPUT answers NULL without running the
            // body for any NULL argument, a DEFAULT that comes to NULL
            // included (probed 2026-10-04 against SQL Server 2025).
            if (function.ReturnsNullOnNullInput && value.IsNull)
                return SqlValue.Null(function.ReturnType);
            // An argument past the parameter's width is cut to it, as a
            // variable assignment is (probed 2026-09-27 against SQL Server
            // 2025).
            value = Parser.Expressions.Cast.ApplyCoercion(value, type, param.DeclaredMaxLength);
            // A typed xml argument is validated as it binds, at the calling
            // statement (probed 2026-10-15 against SQL Server 2025).
            if (param.XmlSchemaCollection is not null)
                value = Parser.Expressions.Cast.ValidateTypedXml(value, param.XmlSchemaCollection, param.XmlDocument);
            variables[param.Name] = new VariableSlot(type, declaredMaxLength: param.DeclaredMaxLength, value, parameter: null) { SpelledNumeric = param.SpelledNumeric, XmlSchemaCollection = param.XmlSchemaCollection, XmlDocument = param.XmlDocument };
        }

        // The body's command: the connection is the caller's, so database and
        // transaction state is shared, and the text is the function's own
        // stored body.
        // Handed back to the session with ReturnBodyCommand, never disposed.
        var bodyCommand = connection.RentBodyCommand(function.BodyText);
        var udfFrame = new UdfFrame(function.ReturnType) { Function = function };
        // The body binds and runs in the function's own database.
        var moduleScope = ModuleDatabaseScope.Enter(connection, function.Schema.Database);
        // The body parses under the QUOTED_IDENTIFIER captured at CREATE, not
        // the caller's. Swapping the session flag (rather than seeding the
        // child parser) is what carries it to everything else that reads the
        // connection — dynamic SQL, the plan-cache key, the Msg 1934 gates.
        // Restored in the finally below; see docs/grammar.md.
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        connection.QuotedIdentifiers = function.UsesQuotedIdentifier;
        var savedAnsiNulls = connection.AnsiNulls;
        connection.AnsiNulls = function.UsesAnsiNulls;
        // Errors inside a scalar-UDF body attribute to the outer invoking
        // statement (probe-confirmed: real reports the SELECT's line, no
        // procedure) — so this frame leaves the exception unresolved.
        var functionOwner = Ownership.EffectiveOwnerId(function.Schema.Database, function);
        var runsUninlined = BodyRunsUninlined(function);
        var innerBatch = new BatchContext(bodyCommand, variables, udfFrame) { InheritedRecursion = runsUninlined ? null : RecursionLimit.For(outerBatch, recursion), SuppressDiagnosticsResolution = true, CalledFunctionBody = true, CalledWithinWrite = outerBatch.CurrentStatement.TransactedWrite || outerBatch.CalledWithinWrite, OwnershipChainOwnerId = functionOwner, ModuleObjectId = function.ObjectId, ModuleDefinitionText = function.DefinitionText, CapturesQueryStore = BodyStatementsCaptured(function), ModuleSchema = function.Schema, VariableEncryption = this.EncryptionOf(outerBatch, function) };
        // A body the optimizer doesn't inline runs under a cached plan of its own.
        var planCall = runsUninlined ? BeginCachedModuleCall(outerBatch, innerBatch, function, CachedPlanKind.Proc, compiledBody: null) : null;
        innerBatch.InheritCallerTriggerFrame(outerBatch);
        SeedTableValuedParameters(innerBatch, outerBatch, function.Parameters, tableArguments);
        connection.NestingLevel++;
        // Module WITH EXECUTE AS: push the impersonation frame around the body
        // (OWNER → the owner, SELF → the creator, CALLER → no-op, a named user →
        // that principal), so the body's identity scalars observe the
        // impersonated principal.
        var savedImpersonationDepth = connection.Security.ImpersonationDepth;
        var identityScope = IdentityScope.Enter(connection);
        // The caller's @@ROWCOUNT survives the call: the body's statements
        // count for the body alone (probed 2026-10-04 against SQL Server 2025).
        var savedRowCount = connection.LastStatementRowCount;
        var queuedAhead = connection.PendingMessages.SetAside();
        var skippedNull = false;
        try
        {
            PushModuleExecuteAsFrame(connection, function.ExecuteAsClause, function.ExecuteAsPrincipalId, function.Schema.Database, functionOwner);
            innerBatch.StatementPlanModule = function;
            var parser = innerBatch.Parser;
            parser.MoveNextOptional();
            foreach (var outcome in DispatchStatementsUntil(innerBatch, endKeyword: null))
            {
                // Drained: a function's body sends nothing, but that a query
                // takes on the warning of a body inlined into it.
                skippedNull |= outcome is SimulatedInfoOutcome { Message.Number: 8153 };
            }
        }
        finally
        {
            // Running a body takes back the Msg 8153 an aggregate ahead of the
            // call owes (probed 2026-12-31 against SQL Server 2025).
            outerBatch.CurrentStatement.NullEliminated &= !runsUninlined;
            // Inlined into a query or a body, never into a SET or DECLARE, a
            // SELECT that only assigns and reads no table, or a clause or
            // definition that inlines none.
            outerBatch.CurrentStatement.NullEliminated |= skippedNull && !runsUninlined && mayInline
                && (outerBatch.RunsBoundBody || outerBatch.CalledFunctionBody || outerBatch.CurrentStatement is { ReadsOrWritesRows: true, OnlyAssigns: false });
            EndCachedModuleCall(innerBatch, planCall);
            TeardownFrameCursors(innerBatch);
            connection.PendingMessages.PutBack(queuedAhead);
            connection.LastStatementRowCount = savedRowCount;
            connection.NestingLevel--;
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
            connection.Security.RevertTo(savedImpersonationDepth);
            identityScope.Exit(IdentityScopeKind.Function);
            moduleScope.Exit();
            connection.ReturnBodyCommand(bodyCommand);
        }

        // The returned value is cut to the declared width as an assignment
        // to a variable of the return type is, and a short binary(N) comes out
        // padded where that variable would keep it short (probed 2026-10-17
        // against SQL Server 2025).
        return Parser.Expressions.Cast.ApplyCoercion(udfFrame.ReturnedValue, function.ReturnType, function.ReturnMaxLength).PaddedToFixedLength();
    }

    /// <summary>
    /// Whether a Query Store in the function's database records its body's statements under the
    /// function: the optimizer doesn't inline the body (below compatibility level 150 none is, and
    /// above it <see cref="ModuleInlining"/> says which are), probed 2026-09-30 against SQL Server 2025.
    /// </summary>
    private static bool BodyStatementsCaptured(ScalarFunction function) =>
        function.Schema.Database is { QueryStore.DesiredState: QueryStoreState.ReadWrite } && BodyRunsUninlined(function);

    /// <summary>
    /// Whether the optimizer runs the function's body as a call of its own rather than
    /// inlining it into the calling statement: below compatibility level 150 always, and above
    /// it when <see cref="ModuleInlining"/> says the body doesn't inline.
    /// </summary>
    internal static bool BodyRunsUninlined(ScalarFunction function) =>
        function.Schema.Database.CompatibilityLevel < CompatibilityLevel.Sql150 || !ModuleInlining.Inlines(function);
}
