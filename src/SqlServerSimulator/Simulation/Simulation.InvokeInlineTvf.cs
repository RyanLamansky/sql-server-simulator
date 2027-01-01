using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Executes an inline TVF body and yields its row bytes. Allocates a
    /// child <see cref="BatchContext"/> wrapping a synthesized
    /// <see cref="SimulatedDbCommand"/> whose <c>CommandText</c> is the
    /// function's stored body. Parameters are seeded as typed variables in
    /// the child batch from <paramref name="arguments"/> (evaluated in the
    /// outer scope via <paramref name="outerResolver"/>). <c>DEFAULT</c>
    /// arg slots (null <see cref="Expression"/> entries) materialize from
    /// the parameter's stored default expression — same path scalar UDFs
    /// take.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Counts toward <see cref="SimulatedDbConnection.NestingLevel"/>; a
    /// call that would exceed <see cref="SimulatedDbConnection.MaxNestingLevel"/>
    /// raises Msg 217 (same factory scalar UDFs use, since the cap is
    /// shared across "stored procedure, function, trigger, or view"
    /// recursion).
    /// </para>
    /// <para>
    /// The body is parsed by the first call and kept by the reference
    /// (<paramref name="plan"/>) for the later ones, each finding the
    /// parameters in its own batch. The outer resolver
    /// passed to the body's Execute is null — TVF bodies in real SQL Server
    /// can't reach back into the caller's column scope; only the
    /// parameters carry outer values in.
    /// </para>
    /// </remarks>
    internal IEnumerable<byte[]> InvokeInlineTvf(
        BatchContext outerBatch,
        Func<MultiPartName, SqlValue>? outerResolver,
        InlineTableValuedFunction function,
        Expression?[] arguments,
        MultiPartName writtenName,
        int columnCount,
        InlinedBodyPlan plan,
        bool[]? readerDemand = null,
        bool browseFlatten = false,
        Selection.TableHintInfo lockHints = default,
        List<BooleanExpression>? pushedPredicates = null,
        BodyLimit? limit = null)
    {
        var connection = outerBatch.Connection;
        if (connection.NestingLevel >= SimulatedDbConnection.MaxNestingLevel)
            throw SimulatedSqlException.MaximumNestingLevelExceeded();

        // Evaluate argument expressions in the caller's row scope. DEFAULT
        // slots stay flagged so the child batch evaluates the stored
        // default expression after seeding the rest of the parameters.
        var outerRuntime = new RuntimeContext(
            outerResolver ?? (name => throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString())),
            outerBatch);
        var (argValues, isDefault, tableArguments) = EvaluateFunctionArguments(function, arguments, outerRuntime);

        // The body binds and runs in the function's own database, one row at a
        // time, since the referencing statement consumes it lazily.
        var rows = InvokeInlineTvfCore(outerBatch, function, argValues, isDefault, tableArguments, writtenName, columnCount, plan, readerDemand, browseFlatten, lockHints, pushedPredicates, limit);
        return ReferenceEquals(function.Schema.Database, connection.CurrentDatabase)
            ? rows
            : ModuleDatabaseScope.Enumerate(connection, function.Schema.Database, rows);
    }

    /// <summary>
    /// Evaluates a table-valued function call's arguments in the caller's
    /// scope: each scalar argument coerced to its parameter's type, a
    /// <c>DEFAULT</c> slot flagged for the child batch to fill from the stored
    /// default, and a table-valued parameter's argument resolved to the table
    /// it passes (null when there are no table-valued parameters).
    /// </summary>
    private static (SqlValue[] Values, bool[] IsDefault, HeapTable?[]? Tables) EvaluateFunctionArguments(
        UserDefinedFunction function, Expression?[] arguments, RuntimeContext outerRuntime)
    {
        var argCount = function.Parameters.Length;
        var argValues = new SqlValue[argCount];
        var isDefault = new bool[argCount];
        HeapTable?[]? tables = null;
        for (var i = 0; i < argCount; i++)
        {
            var parameter = function.Parameters[i];
            var argExpr = arguments[i];
            if (argExpr is null)
            {
                isDefault[i] = true;
                argValues[i] = SqlValue.Null(parameter.Type);
            }
            else if (parameter.TableType is not null)
            {
                argValues[i] = SqlValue.Null(parameter.Type);
                (tables ??= new HeapTable?[argCount])[i] = ((Parser.Expressions.TableValuedArgument)argExpr).Resolve(outerRuntime);
            }
            else
            {
                argValues[i] = argExpr.Run(outerRuntime).CoerceTo(outerRuntime.Batch.Connection.Simulation.ArgumentType(outerRuntime.Batch, function, parameter));
            }
        }
        return (argValues, isDefault, tables);
    }

    private IEnumerable<byte[]> InvokeInlineTvfCore(
        BatchContext outerBatch,
        InlineTableValuedFunction function,
        SqlValue[] argValues,
        bool[] isDefault,
        HeapTable?[]? tableArguments,
        MultiPartName writtenName,
        int columnCount,
        InlinedBodyPlan plan,
        bool[]? readerDemand,
        bool browseFlatten,
        Selection.TableHintInfo lockHints,
        List<BooleanExpression>? pushedPredicates,
        BodyLimit? limit)
    {
        var connection = outerBatch.Connection;
        using var bodyCommand = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // function.BodyText is the function's pre-validated stored body, not external input
        bodyCommand.CommandText = function.BodyText;
#pragma warning restore CA2100

        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        for (var i = 0; i < function.Parameters.Length; i++)
        {
            var param = function.Parameters[i];
            if (param.TableType is not null)
                continue;
            var type = this.ArgumentType(outerBatch, function, param);
            var value = isDefault[i] && param.Default is { } defaultExpr
                ? defaultExpr.Run(new RuntimeContext(_ => throw SimulatedSqlException.MustDeclareScalarVariable(""), outerBatch))
                    .CoerceTo(type)
                : argValues[i];
            // An argument past the parameter's width is cut to it, as a
            // variable assignment is (probed 2026-09-27 against SQL Server
            // 2025).
            value = Parser.Expressions.Cast.ApplyCoercion(value, type, param.DeclaredMaxLength);
            variables[param.Name] = new VariableSlot(type, declaredMaxLength: param.DeclaredMaxLength, value, parameter: null) { SpelledNumeric = param.SpelledNumeric, XmlSchemaCollection = param.XmlSchemaCollection, XmlDocument = param.XmlDocument };
        }

        // The UdfFrame here is a placeholder — inline TVF bodies don't use
        // value-form RETURN (the body is a single SELECT, not a
        // statement block ending in RETURN <expr>). Sharing the
        // batch constructor with scalar UDF invocation keeps the per-call
        // setup uniform across kinds.
        var dummyFrame = new UdfFrame(SqlType.Int32);
        // The body parses under the QUOTED_IDENTIFIER captured at CREATE, not
        // the caller's. Swapping the session flag (rather than seeding the
        // child parser) is what carries it to everything else that reads the
        // connection — dynamic SQL, the plan-cache key, the Msg 1934 gates.
        // Restored in the finally below; see docs/grammar.md.
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        connection.QuotedIdentifiers = function.UsesQuotedIdentifier;
        var savedAnsiNulls = connection.AnsiNulls;
        connection.AnsiNulls = function.UsesAnsiNulls;
        // Body errors attribute to the outer invoking statement (probe-
        // confirmed: real reports the referencing SELECT's line, no procedure).
        var innerBatch = new BatchContext(bodyCommand, variables, dummyFrame) { SuppressDiagnosticsResolution = true, BindsModuleDefinition = true, RunsBoundBody = true, ModuleSchema = function.Schema, LineOffset = function.BodyLineOffset, InheritedLockHints = lockHints, InheritedRecursion = RecursionLimit.For(outerBatch, plan.Recursion) };
        SeedTableValuedParameters(innerBatch, outerBatch, function.Parameters, tableArguments);
        // Inlined into the referencing statement — same current-time freeze,
        // so a per-row APPLY reads one constant value (matching real).
        innerBatch.AdoptStatementFreezeFrom(outerBatch);
        innerBatch.InheritCallerTriggerFrame(outerBatch);
        connection.NestingLevel++;
        connection.InlinedBodyDepth++;
        try
        {
            var parser = innerBatch.Parser;
            parser.MoveNextRequired();
            parser.BrowseFlatten = browseFlatten;
            // The columns the reference's query never reads go uncomputed.
            var bodySelection = this.InlinedBody(innerBatch, plan, readerDemand, parser => ParseInlineTvfBody(parser, function, writtenName));
            // Inlined like a view body, so the same chain-breaks apply: reads
            // into another database, or of an object with another owner,
            // answer to the caller's rights.
            PermissionEnforcement.CheckModuleBodyReads(outerBatch, function, function.Schema.Database, bodySelection);
            var pushed = pushedPredicates is null ? null : bodySelection.PredicatePushdown?.Invoke(pushedPredicates);
            // The page is the body's only if the body took every test.
            if (limit is not null && (pushed is not null || pushedPredicates is null))
                pushed = (pushed ?? bodySelection).LimitPushdown?.Invoke(limit) ?? pushed;
            bodySelection = pushed ?? bodySelection;
            foreach (var rowBytes in LeadingColumns(bodySelection.Execute(innerBatch, outerResolver: null), columnCount))
                yield return rowBytes;
        }
        finally
        {
            connection.NestingLevel--;
            connection.InlinedBodyDepth--;
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
            // As in the view body: the Sch-S / IS the body took are recorded
            // against this inner batch, which the dispatch loop never sees.
            innerBatch.ReleaseStatementSchemaLocks();
            outerBatch.CurrentStatement.TakeNoticesOf(innerBatch.CurrentStatement);
        }
    }

    /// <summary>
    /// A write naming a table-valued function call as its target: an inline
    /// function is the unstored view its body is, with this call's arguments,
    /// so a write passes through it to the table it reads as through a view
    /// — its filter selecting the rows, a derived column Msg 4406, a join Msg
    /// 4405 to a <c>DELETE</c> — and a multi-statement one is Msg 270 (probed
    /// 2026-10-04 against SQL Server 2025). Entered on the name's last token;
    /// on success left on the argument list's <c>)</c>.
    /// </summary>
    private static bool TryResolveFunctionWriteTarget(ParserContext context, MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out View? view)
    {
        view = null;
        if (!context.Batch.TryResolveTableValuedFunction(name, out var function))
            return false;
        var checkpoint = context.SaveCheckpoint();
        if (context.GetNextOptional() is not Operator { Character: '(' })
        {
            context.RestoreCheckpoint(checkpoint);
            return false;
        }
        if (function is not InlineTableValuedFunction inline)
            throw SimulatedSqlException.ObjectCannotBeModified(name.ToString());
        context.MoveNextRequired();
        var arguments = Parser.Expressions.UserFunctionCall.ParseFunctionArguments(inline, context);
        view = FunctionDmlView(context.Batch, inline, arguments, name);
        return true;
    }

    /// <summary>
    /// The unstored view a write through a call of <paramref name="inline"/>
    /// passes through: its body parsed with <paramref name="arguments"/>
    /// evaluated as the parameters' values — for a statement naming the call
    /// as its target, or a joined one aliasing it in its <c>FROM</c> clause
    /// (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    internal static View FunctionDmlView(BatchContext batch, InlineTableValuedFunction inline, Expression?[] arguments, MultiPartName name)
    {
        var body = ParseInlineTvfCall(batch, inline, arguments, name, bindsOnly: false);
        return body.Schema.Length < inline.OutputColumns.Length
            ? throw SimulatedSqlException.ViewHasMoreColumnNamesThanColumns(name.ToString())
            : UnstoredDmlView(body, inline.Schema.Database, name.ToString(), Array.ConvertAll(inline.OutputColumns, static column => column.Name), isDerivedTable: false, calledFunction: inline);
    }

    /// <summary>
    /// The shape of an inline function's body as a call of it reads it, which
    /// a <c>FORCESEEK</c> on a view or CTE reading the call reaches (probed
    /// 2026-10-16 against SQL Server 2025); null for a call whose arguments
    /// or body can't be settled while compiling, which is left unjudged.
    /// </summary>
    internal static Selection.SeekBodyShape? InlineTvfSeekShape(BatchContext batch, InlineTableValuedFunction inline, Expression?[] arguments, MultiPartName name)
    {
        try
        {
            return ParseInlineTvfCall(batch, inline, arguments, name).SeekShape;
        }
        catch (Exception e) when (e is SimulatedSqlException { EndedLockWait: false } or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// The body a call of <paramref name="inline"/> offers its reader the
    /// deferred columns of (see <see cref="Selection.DeferringAs"/>), as a
    /// view's does: real merges the body into the query, so <c>SELECT x FROM
    /// f(1000) WHERE k % 1000 &lt;&gt; 3</c> answers over a body projecting
    /// <c>10 / (k % @m - 3)</c> (probed 2026-10-17 against SQL Server 2025).
    /// The body parses each parameter as its argument's value, so the offered
    /// columns read a constant; null for a call whose arguments aren't all
    /// written constants, which only a constant keeps for every run, or whose
    /// body doesn't parse here.
    /// </summary>
    internal static Selection? InlineTvfOfferBody(BatchContext batch, InlineTableValuedFunction inline, Expression?[] arguments, MultiPartName name)
    {
        if (batch.IsSkipping || !Array.TrueForAll(arguments, static argument => argument is null || (argument is not Parser.Expressions.TableValuedArgument && argument.IsWrittenConstant)))
            return null;
        try
        {
#if DEBUG
            // Only the columns the body offers are kept, which no principal
            // changes: a body failing to parse for one offers none, and its
            // run parses it again as the executing principal.
            using var principalIndependent = PlanCacheCaptureAudit.SuspendPrincipalWatch();
#endif
            return ParseInlineTvfCall(batch, inline, arguments, name, inlinesArguments: true);
        }
        catch (Exception e) when (e is SimulatedSqlException { EndedLockWait: false } or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Binds a call's body as the batch compiles: one that no longer binds — a
    /// missing object, column or qualifier — refuses the batch there, as a
    /// view's does, so nothing ahead of it runs (probed 2026-10-19 against SQL
    /// Server 2025). An argument that isn't a written constant binds as a typed
    /// NULL, its value being the run's; any other failure is left for the run.
    /// </summary>
    internal static void BindInlineTvfBody(BatchContext batch, InlineTableValuedFunction inline, Expression?[] arguments, MultiPartName name)
    {
        var bound = new Expression?[arguments.Length];
        for (var i = 0; i < arguments.Length; i++)
        {
            var argument = arguments[i];
            bound[i] = argument is null or Parser.Expressions.TableValuedArgument || argument.IsWrittenConstant || i >= inline.Parameters.Length
                ? argument
                : new Parser.Expressions.Value(SqlValue.Null(inline.Parameters[i].Type));
        }
        try
        {
#if DEBUG
            using var principalIndependent = PlanCacheCaptureAudit.SuspendPrincipalWatch();
#endif
            _ = ParseInlineTvfCall(batch, inline, bound, name, locksForOuter: true);
        }
        catch (SimulatedSqlException error) when (!error.BindsWithBatch && !error.EndedLockWait)
        {
        }
        catch (NotSupportedException)
        {
        }
    }

    /// <summary>
    /// The body of a call of <paramref name="inline"/> a browse statement
    /// flattens, as it does a view's (see <see cref="ParserContext.BrowseFlatten"/>):
    /// its columns describe down to the tables the body reads, which carry their
    /// keys as hidden columns (captured 2026-10-18 against SQL Server 2025:
    /// <c>SELECT v FROM f()</c> over <c>SELECT k, v FROM t</c> names <c>t</c>
    /// and carries <c>k</c>); null for a call whose arguments can't be settled
    /// while compiling or whose body doesn't parse here, which is described
    /// as the function's own columns.
    /// </summary>
    internal static Selection? InlineTvfBrowseBody(BatchContext batch, InlineTableValuedFunction inline, Expression?[] arguments, MultiPartName name)
    {
        if (batch.IsSkipping)
            return null;
        try
        {
            return ParseInlineTvfCall(batch, inline, arguments, name, browseFlatten: true);
        }
        catch (Exception e) when (e is SimulatedSqlException { EndedLockWait: false } or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// An inline function's body parsed with <paramref name="arguments"/>
    /// evaluated as its parameters' values, to bind it or, without
    /// <paramref name="bindsOnly"/>, for the caller to run. With
    /// <paramref name="locksForOuter"/> it is bound for a statement that reads
    /// it, which locks the tables it names (<see cref="BatchContext.BoundFor"/>).
    /// </summary>
    private static Selection ParseInlineTvfCall(BatchContext batch, InlineTableValuedFunction inline, Expression?[] arguments, MultiPartName name, bool inlinesArguments = false, bool browseFlatten = false, bool bindsOnly = true, bool locksForOuter = false)
    {
        var (argValues, isDefault, _) = EvaluateFunctionArguments(
            inline, arguments, new RuntimeContext(written => throw SimulatedSqlException.InvalidColumnName(written), batch));
        for (var i = 0; i < inline.Parameters.Length; i++)
        {
            if (isDefault[i] && inline.Parameters[i] is { TableType: null, Default: { } defaultExpr } param)
                argValues[i] = defaultExpr.Run(new RuntimeContext(_ => throw SimulatedSqlException.MustDeclareScalarVariable(""), batch)).CoerceTo(param.Type);
        }
        return ParseInlineTvfBound(batch, inline, argValues, name, inlinesArguments, browseFlatten, bindsOnly, locksForOuter);
    }

    /// <summary>
    /// The columns a call of <paramref name="function"/> reads: the names its
    /// CREATE recorded, over the columns its body binds to by position, as a
    /// view's are (probed 2026-12-25 against SQL Server 2025) — so a column
    /// its <c>SELECT *</c> table gained or lost since shifts those past it,
    /// and a mask one gained reaches the call. The recorded columns come back
    /// unchanged where the body no longer binds, whose error the call's own
    /// bind or run raises. Bound once per schema version, since a body bound
    /// for each call that names it would bind those it names in turn twice a
    /// level.
    /// </summary>
    internal static HeapColumn[] InlineTvfColumns(BatchContext batch, InlineTableValuedFunction function, MultiPartName writtenName)
    {
        var version = Volatile.Read(ref batch.Connection.Simulation.SchemaVersion);
        if (function.BoundColumns is var (boundUnder, bound) && boundUnder == version)
            return bound;
        Selection body;
        try
        {
#if DEBUG
            using var principalIndependent = PlanCacheCaptureAudit.SuspendPrincipalWatch();
#endif
            body = ParseInlineTvfBound(batch, function, Array.ConvertAll(function.Parameters, static param => param.TableType is null ? SqlValue.Null(param.Type) : default), writtenName, bindsOnly: true, unvalued: true);
        }
        catch (Exception error) when (error is SimulatedSqlException { Number: not 4502, EndedLockWait: false } or NotSupportedException)
        {
            // A name missing under this schema version is missing to every
            // call under it, and a chain of functions over one would look for
            // it again along every path.
            if (error is SimulatedSqlException { Number: 207 or 208 or 4104 or 4429 })
                function.BoundColumns = (version, function.OutputColumns);
            return function.OutputColumns;
        }
        var columns = ReboundColumns(function.OutputColumns, body, writtenName);
        function.BoundColumns = (version, columns);
        return columns;
    }

    /// <summary>
    /// <see cref="ParseInlineTvfCall"/> with the parameters' values settled,
    /// or with <paramref name="unvalued"/> their types alone, a table type's
    /// standing for a table with no rows.
    /// </summary>
    private static Selection ParseInlineTvfBound(BatchContext batch, InlineTableValuedFunction inline, SqlValue[] argValues, MultiPartName name, bool inlinesArguments = false, bool browseFlatten = false, bool bindsOnly = true, bool locksForOuter = false, bool unvalued = false)
    {
        var connection = batch.Connection;
        if (connection.BodiesBeingBound.Contains(inline))
            throw SimulatedSqlException.ViewReferencesItself(name.ToString());
        if (connection.NestingLevel >= SimulatedDbConnection.MaxNestingLevel)
            throw SimulatedSqlException.MaximumNestingLevelExceeded();
        using var bodyCommand = new SimulatedDbCommand(connection.Simulation, connection);
#pragma warning disable CA2100 // the function's pre-validated stored body, not external input
        bodyCommand.CommandText = inline.BodyText;
#pragma warning restore CA2100
        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        for (var i = 0; i < inline.Parameters.Length; i++)
        {
            var param = inline.Parameters[i];
            if (param.TableType is not null)
                continue;
            var type = connection.Simulation.ArgumentType(batch, inline, param);
            var value = Parser.Expressions.Cast.ApplyCoercion(argValues[i], type, param.DeclaredMaxLength);
            variables[param.Name] = new VariableSlot(type, declaredMaxLength: param.DeclaredMaxLength, value, parameter: null) { SpelledNumeric = param.SpelledNumeric, XmlSchemaCollection = param.XmlSchemaCollection, XmlDocument = param.XmlDocument };
        }
        // The body binds in the function's own database.
        var moduleScope = ModuleDatabaseScope.Enter(connection, inline.Schema.Database, bindsIdentity: false);
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        var savedAnsiNulls = connection.AnsiNulls;
        connection.QuotedIdentifiers = inline.UsesQuotedIdentifier;
        connection.AnsiNulls = inline.UsesAnsiNulls;
        // The body's parameter references bind to this call's slots rather
        // than by name, so the write evaluates them from its own batch — the
        // binding a cursor's declaration gives the variables it reads.
        var innerBatch = new BatchContext(bodyCommand, variables, new UdfFrame(SqlType.Int32))
        {
            SuppressDiagnosticsResolution = true,
            BindsModuleDefinition = true,
            BindsOnly = bindsOnly || batch.IsSkipping,
            // Without a value, a parameter in a TOP or OFFSET is settled from
            // its type, as at CREATE, rather than refused as a NULL count.
            CreateTimeBinding = unvalued,
            BoundFor = locksForOuter ? batch : null,
            InheritedLockHints = batch.InheritedLockHints,
            LineOffset = inline.BodyLineOffset,
            CursorDeclarationSnapshot = new Dictionary<string, VariableSlot>(variables, BatchContext.VariableNameComparer),
            InlinesVariableValues = inlinesArguments,
            ModuleSchema = inline.Schema,
        };
        if (unvalued)
            SeedTableValuedParameters(innerBatch, batch, inline.Parameters);
        innerBatch.AdoptStatementFreezeFrom(batch);
        innerBatch.InheritCallerTriggerFrame(batch);
        connection.NestingLevel++;
        connection.InlinedBodyDepth++;
        connection.BodiesBeingBound.Add(inline);
        try
        {
            var parser = innerBatch.Parser;
            parser.MoveNextRequired();
            parser.BrowseFlatten = browseFlatten;
            return ParseInlineTvfBody(parser, inline, name);
        }
        finally
        {
            connection.NestingLevel--;
            connection.InlinedBodyDepth--;
            connection.BodiesBeingBound.RemoveAt(connection.BodiesBeingBound.Count - 1);
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
            innerBatch.ReleaseStatementSchemaLocks();
            moduleScope.Exit();
        }
    }

    /// <summary>
    /// Parses an inline function's body where it is called. A body that no
    /// longer binds — a missing object, column or qualifier — is that binder
    /// error, attributed to the function, followed by Msg 4413, as a view's is
    /// (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    private static Selection ParseInlineTvfBody(ParserContext parser, InlineTableValuedFunction function, MultiPartName writtenName)
    {
        try
        {
            return ParseBodyQuery(parser, position: QueryPosition.Inlined);
        }
        catch (SimulatedSqlException error) when (error.Number is 207 or 208 or 4104 or 4429)
        {
            throw SimulatedSqlException.FollowedByViewBindingFailure(error, writtenName, function.Name);
        }
    }
}
