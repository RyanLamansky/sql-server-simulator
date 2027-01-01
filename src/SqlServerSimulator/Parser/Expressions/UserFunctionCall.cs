using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// Call site of a user-defined scalar function: <c>SELECT schema.fn(arg1, arg2)</c>.
/// Bound at parse time to a specific <see cref="UserDefinedFunction"/> (the
/// function is looked up in the resolved schema's
/// <see cref="Schema.Functions"/> dict), so rename / drop after binding still
/// runs the original body — matches real SQL Server's compile-snapshot semantics
/// since the simulator has no recompilation triggers.
/// </summary>
/// <remarks>
/// <para>
/// Per-row execution: <see cref="Run"/> evaluates each argument expression in
/// the caller's <see cref="RuntimeContext"/>, then routes through
/// <see cref="Simulation.InvokeScalarFunction"/> which creates a child
/// <see cref="BatchContext"/> with parameters as variables and dispatches the
/// stored body. Recursion is capped at <see cref="SimulatedDbConnection.MaxNestingLevel"/>
/// (probe-confirmed 32-level limit raises Msg 217).
/// </para>
/// <para>
/// <strong>DEFAULT keyword.</strong> At parse time, an arg position of
/// <c>DEFAULT</c> (the <see cref="Keyword.Default"/> reserved keyword) is
/// recorded as a slot in the parsed arg list. At call time the slot is
/// replaced by the corresponding parameter's stored default expression
/// evaluated in the per-call child batch — probe-confirmed that bare
/// omission (<c>fn()</c>) raises Msg 313 even when the parameter has a
/// declared default, so the <c>DEFAULT</c> keyword is the only legal omission
/// path.
/// </para>
/// </remarks>
internal sealed class UserFunctionCall(ScalarFunction function, Expression?[] arguments) : Expression
{
    /// <summary>The function called.</summary>
    internal readonly ScalarFunction Function = function;

    /// <summary>
    /// Whether the call stands in a statement that reads or writes rows,
    /// rather than in the definition of a table's, so that what an inlined
    /// function came to is kept for the statement (<see cref="InlinedCallResults"/>).
    /// </summary>
    private bool keepsResults;

    /// <summary>
    /// Whether the call stands where real may inline the body: not in an
    /// <c>ORDER BY</c> or <c>GROUP BY</c>, nor in a table's definition (see
    /// <see cref="InlinedScalarCalls"/>).
    /// </summary>
    private bool mayInline;

    /// <summary>Whether real runs the function's body as a call of its own for each row (see <c>Simulation.BodyRunsUninlined</c>).</summary>
    internal bool RunsUninlined => Simulation.BodyRunsUninlined(this.Function);

    // A return type written numeric names the call's value numeric.
    internal override bool ResultReportsNumeric => this.Function.ReturnSpelledNumeric;

    internal override Schemas.AliasType? ResultAliasType => this.Function.ReturnAliasType;

    internal override XmlTyping ResultXmlTyping => new(this.Function.ReturnXmlSchemaCollection, this.Function.ReturnXmlDocument);

    /// <summary>
    /// One per declared parameter. Each entry is either an explicit
    /// <see cref="Expression"/> argument supplied by the caller, or
    /// <see langword="null"/> meaning the caller wrote <c>DEFAULT</c> and the
    /// function's stored default expression for that slot should be evaluated
    /// in the child batch at call time. A non-null entry whose corresponding
    /// parameter has no declared default fires Msg 313 at parse time, so the
    /// only way to reach a null entry is via the <c>DEFAULT</c> keyword.
    /// </summary>
    private readonly Expression?[] arguments = arguments;

    /// <summary>The limit of the statement the call stands in, which is that of an inlined body's recursive CTEs too (probed 2026-12-31 against SQL Server 2025).</summary>
    private RecursionLimit? recursion;

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        // An argument takes its parameter's type as an assignment does
        // (probed 2026-09-24: a datetime passed to a decimal parameter is
        // Msg 257).
        for (var i = 0; i < this.arguments.Length && i < this.Function.Parameters.Length; i++)
        {
            if (this.arguments[i] is { } argument and not TableValuedArgument)
                AssignmentRules.RequireAssignable(argument, argument.GetSqlType(batch, resolveColumnType), batch.Connection.Simulation.ArgumentType(batch, this.Function, this.Function.Parameters[i]));
        }
        return this.Function.ReturnType;
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        // A skipped statement never calls the function: the body belongs to an
        // execution that doesn't happen. The gate is load-bearing rather than
        // an optimization because the FROM-less-SELECT fast path bakes its
        // projection values during the *parse*, so without it a dead branch's
        // `SELECT dbo.f()` — and every module body's, while it binds at CREATE
        // time — would dispatch the body and surface its runtime errors.
        if (runtime.Batch.IsSkipping)
            return SqlValue.Null(this.Function.ReturnType);

        // Materialize argument values in the caller's row scope. NULL inputs
        // short-circuit when the function declared WITH RETURNS NULL ON NULL
        // INPUT (probe-confirmed: body never runs).
        var argCount = this.arguments.Length;
        var values = new SqlValue[argCount];
        HeapTable?[]? tables = null;
        for (var i = 0; i < argCount; i++)
        {
            var argExpr = this.arguments[i];
            if (argExpr is TableValuedArgument tableArgument)
            {
                values[i] = SqlValue.Null(this.Function.Parameters[i].Type);
                (tables ??= new HeapTable?[argCount])[i] = tableArgument.Resolve(runtime);
                continue;
            }
            if (argExpr is null)
            {
                // DEFAULT slot — resolved inside InvokeScalarFunction since the
                // default expression runs in the child batch where its
                // variable references (typically constants) bind cleanly.
                values[i] = SqlValue.Null(this.Function.Parameters[i].Type);
                continue;
            }
            var raw = argExpr.Run(runtime);
            values[i] = raw.CoerceTo(runtime.Batch.Connection.Simulation.ArgumentType(runtime.Batch, this.Function, this.Function.Parameters[i]));
        }

        var kept = this.keepsResults ? InlinedCallResults.Of(runtime.Batch, this) : null;
        if (kept is not null && kept.TryGet(values, out var known))
            return known;

        // DEFAULT slots are signaled by a sentinel: marking the argument null
        // in the parsed-args array meant "DEFAULT keyword"; we need to tell
        // InvokeScalarFunction which slots to re-evaluate via the function's
        // stored default expression. Mirror the layout in a parallel bool[].
        var isDefault = new bool[argCount];
        for (var i = 0; i < argCount; i++)
            isDefault[i] = this.arguments[i] is null;

        try
        {
            var drawn = runtime.Batch.Connection.VolatileEvaluations;
            var result = runtime.Batch.Connection.Simulation.InvokeScalarFunction(
                runtime.Batch,
                this.Function,
                values,
                isDefault,
                tables,
                this.recursion,
                this.mayInline);
            if (kept is not null && runtime.Batch.Connection.VolatileEvaluations == drawn)
                kept.Keep(values, result);
            return result;
        }
        catch (SimulatedSqlException error)
        {
            error.RaisedInFunction = true;
            throw;
        }
    }

    internal override string DebugDisplay() =>
        $"{this.Function.Schema.Name}.{this.Function.Name}({string.Join(", ", this.arguments.Select(a => a?.DebugDisplay() ?? "DEFAULT"))})";

    internal override void Describe(NodeShape shape) => shape.Local(this.Function).Children(this.arguments);

    /// <summary>
    /// Parses the comma-separated argument list of a <c>schema.fn(...)</c>
    /// call. Cursor on entry: the token <em>after</em> the opening <c>(</c>.
    /// Cursor on exit: the closing <c>)</c>.
    /// </summary>
    /// <exception cref="SimulatedSqlException">
    /// Msg 313 when too few args are supplied, Msg 8144 when too many are.
    /// </exception>
    public static UserFunctionCall ParseCall(ScalarFunction function, ParserContext context)
    {
        // A scalar UDF invoked inside a query takes EXECUTE, checked once at
        // statement execution via the securable sink (never per row). Calls in
        // non-query contexts (SET / IF operands) have no active sink and stay
        // unchecked — a documented gap.
        context.SecurableSink?.Add(new ReferencedSecurable(function.Schema.Database, function, function.Schema.Name, "EXECUTE"));
        InlinedScalarCalls.Note(context, function);
        context.IndexedViewShapeCollector?.CalledFunctions.Add(function);
        var simulation = context.Batch.Connection.Simulation;
        return new(function, ParseFunctionArguments(function, context))
        {
            recursion = context.RecursionOfStatement(),
            mayInline = context.DeclaringTable == DeclaringTable.None && context.InliningClause is not (InliningClause.OrderBy or InliningClause.GroupBy),
            keepsResults = context.SecurableSink is not null || context.Batch.CurrentStatement.ReadsOrWritesRows,
            ReturnMask = simulation.TracksColumnReads ? simulation.ScalarFunctionReturnMask(context.Batch, function) : null,
        };
    }

    /// <summary>
    /// The masked columns the function's result reads, as its body's
    /// assignments and <c>RETURN</c>s carry them (see
    /// <see cref="Simulation.ScalarFunctionReturnMask"/>); null when none, or
    /// when the simulation has declared no mask.
    /// </summary>
    internal DataMask? ReturnMask;

    /// <summary>
    /// Parses the comma-separated argument list of a <c>schema.fn(...)</c>
    /// call against the function's parameter list, returning the per-parameter
    /// argument slots. Null entries are the <c>DEFAULT</c>-keyword marker (the
    /// caller materializes the stored default expression at execution time).
    /// Cursor on entry: the token <em>after</em> the opening <c>(</c>. Cursor
    /// on exit: the closing <c>)</c>.
    /// </summary>
    /// <exception cref="SimulatedSqlException">
    /// Msg 313 when too few args are supplied, Msg 8144 when too many are.
    /// </exception>
    public static Expression?[] ParseFunctionArguments(UserDefinedFunction function, ParserContext context, MultiPartName? writtenName = null)
    {
        var arguments = new List<Expression?>();
        var declaredName = $"{function.Schema.Name}.{function.Name}";

        // A table-valued function named in FROM reports its count mismatches
        // under the name as written, at state 3, and at line 12 when that name
        // is qualified (probed 2026-10-11 against SQL Server 2025).
        SimulatedSqlException TooMany() => (writtenName is { } written
            ? PinnedWhenQualified(SimulatedSqlException.TooManyArgumentsToFunction(written.ToString(), 3), written)
            : SimulatedSqlException.TooManyArgumentsToFunction(declaredName)).InAnExpression();

        if (context.Token is not Operator { Character: ')' })
        {
            while (true)
            {
                var slot = arguments.Count;
                var tableType = slot < function.Parameters.Length ? function.Parameters[slot].TableType : null;
                if (context.Token is ReservedKeyword { Keyword: Keyword.Default })
                {
                    if (slot >= function.Parameters.Length)
                        throw TooMany();
                    // A table-valued parameter's DEFAULT is an empty table, save
                    // in an inline function, whose plan has no table to stand in
                    // (probed 2026-10-04 against SQL Server 2025).
                    if (tableType is not null && function is InlineTableValuedFunction)
                        throw SimulatedSqlException.InvalidDefaultForParameter(slot + 1);
                    // DEFAULT for a parameter declaring none passes NULL
                    // (probed 2026-10-04 and 2026-12-27 against SQL Server
                    // 2025, a scalar and a table-valued function's).
                    arguments.Add(null); // DEFAULT marker
                    context.MoveNextRequired();
                }
                else
                {
                    arguments.Add(tableType is null ? Expression.Parse(context) : TableValuedArgument.Parse(context, tableType));
                }
                if (context.Token is Operator { Character: ')' })
                    break;
                if (context.Token is not Operator { Character: ',' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.MoveNextRequired();
            }
        }

        // Insufficient args: real SQL Server raises Msg 313 even when missing
        // parameters have declared defaults — probe-confirmed `fn_default()`
        // with `@x int = 99` raises Msg 313. The DEFAULT keyword is the only
        // legal omission.
        // A table-valued function's shortfall is state 3 at line 12, the
        // line real gives what its function binding raises (probed 2026-10-04
        // against SQL Server 2025).
        return arguments.Count > function.Parameters.Length
            ? throw TooMany()
            : arguments.Count < function.Parameters.Length
                ? throw (function is ScalarFunction
                    ? SimulatedSqlException.InsufficientArgumentsToFunction(declaredName)
                    : writtenName is { } shortWritten
                        ? PinnedWhenQualified(SimulatedSqlException.InsufficientArgumentsToFunction(shortWritten.ToString(), state: 3), shortWritten)
                        : SimulatedSqlException.InsufficientArgumentsToFunction(declaredName, state: 3).PinLine(12)).InAnExpression()
                : [.. arguments];
    }

    private static SimulatedSqlException PinnedWhenQualified(SimulatedSqlException exception, MultiPartName written) =>
        written.Count > 1 ? exception.PinLine(12) : exception;
}
