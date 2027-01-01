using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// Wraps an inline TVF call (<c>FROM schema.fn(arg1, arg2)</c>) as a
    /// <see cref="Selection"/> suitable for use as a
    /// <see cref="FromSource.LateralPlan"/>. Each execution evaluates the
    /// argument expressions in the outer scope, then re-parses the function's
    /// stored body in a fresh child <see cref="BatchContext"/> with
    /// parameters seeded as typed variables, and yields the body's encoded
    /// rows. The schema reported through <see cref="Schema"/> /
    /// <see cref="ColumnNames"/> mirrors
    /// <see cref="InlineTableValuedFunction.OutputColumns"/> derived at
    /// CREATE-FUNCTION time.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Argument expressions evaluate against the outer
    /// <see cref="RuntimeContext"/> — for a correlated call like
    /// <c>CROSS APPLY dbo.fn(t.col)</c> the join driver feeds the
    /// per-outer-row resolver through <paramref name="arguments"/>'s
    /// closures via <see cref="Execute"/>'s <c>outerResolver</c> parameter.
    /// The body's own execution sees only its declared parameters; it
    /// doesn't reach back into the caller's column scope.
    /// </para>
    /// <para>
    /// <c>DEFAULT</c> argument slots (null entries) materialize from the
    /// parameter's stored default expression in the child batch — same path
    /// scalar UDF invocation uses, so the behavior stays uniform across
    /// kinds.
    /// </para>
    /// </remarks>
    /// <param name="function">The function called.</param>
    /// <param name="arguments">The call's arguments, null for a <c>DEFAULT</c>.</param>
    /// <param name="writtenName">The name the call was written with.</param>
    /// <param name="columns">The columns the call reads, those its body binds to now (<c>Simulation.InlineTvfColumns</c>); null for those its CREATE recorded.</param>
    /// <param name="browseFlatten">
    /// Whether a browse statement flattens the body, which then carries its
    /// base tables' hidden browse columns after the function's own (see
    /// <see cref="ParserContext.BrowseFlatten"/>), counted in <paramref name="columns"/>.
    /// </param>
    /// <param name="lockHints">The lock hints of the references the call is read through, for the tables its body reads.</param>
    /// <param name="recursion">The limit of the statement the call stands in, for the recursive CTEs of the body.</param>
    /// <param name="pushedPredicates">WHERE conjunct templates an enclosing statement pushed into this call, as into a view's reference (<see cref="ForView"/>).</param>
    /// <param name="limit">The rows the statement takes of the call, as of a view's reference.</param>
    /// <param name="body">Where the call keeps the body it parsed, when this plan is another of the same call's.</param>
    internal static Selection ForInlineTvf(InlineTableValuedFunction function, Expression?[] arguments, MultiPartName writtenName, HeapColumn[]? columns = null, bool browseFlatten = false, TableHintInfo lockHints = default, RecursionLimit? recursion = null, List<BooleanExpression>? pushedPredicates = null, InlinedBodyPlan? body = null, BodyLimit? limit = null)
    {
        columns ??= function.OutputColumns;
        var schema = new SqlType[columns.Length];
        var columnNames = new string[columns.Length];
        for (var i = 0; i < columns.Length; i++)
        {
            schema[i] = columns[i].Type;
            columnNames[i] = columns[i].Name;
        }
        // The plan the closure belongs to, whose reader demand each run hands
        // the body; assigned once the plan exists.
        Selection? self = null;
        body ??= new InlinedBodyPlan(recursion);
        self = new Selection(
            schema,
            columnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            rowSource: (outerBatch, outerResolver) =>
                outerBatch.Connection.Simulation.InvokeInlineTvf(outerBatch, outerResolver, function, arguments, writtenName, columns.Length, body, self!.ReaderDemand, browseFlatten, lockHints, pushedPredicates, limit))
        {
            PredicatePushdown = templates => ForInlineTvf(
                function, arguments, writtenName, columns, browseFlatten, lockHints, recursion, pushedPredicates is null ? templates : [.. pushedPredicates, .. templates], body).TakingReaderDemand(self!.ReaderDemand),
            LimitPushdown = limit is not null || function.BodyKind != InlinedBodyKind.Projects ? null
                : taken => ForInlineTvf(function, arguments, writtenName, columns, browseFlatten, lockHints, recursion, pushedPredicates, body, taken).TakingReaderDemand(self!.ReaderDemand),
            PushdownIsGrouped = function.BodyKind == InlinedBodyKind.Groups,
            PushdownReadsWholeRows = function.BodyKind == InlinedBodyKind.ReadsWholeRows,
            projectsView = function.BodyKind == InlinedBodyKind.Projects,
            // An identity column reads through the function as an ordinary
            // updatable one (probed 2026-09-26 against SQL Server 2025).
            ColumnWireFlags = function.OutputWireFlags is { } flags
                ? Array.ConvertAll(flags, flag => (flag & 0x10) != 0 ? (byte)((flag & ~0x10) | 0x08) : flag)
                : null,
        }.TakingReaderDemand(null);
        return self;
    }
}
