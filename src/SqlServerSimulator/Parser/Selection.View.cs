using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// How this plan's per-call-varying projection columns reach a query that
    /// reads it as a derived table, CTE or <c>VALUES</c> source; null when no
    /// column draws per call, or for a plan whose body isn't known here (a
    /// set operation, a function).
    /// </summary>
    internal VolatileProjection? VolatileColumns;

    /// <summary>
    /// Wraps a view reference (<c>FROM schema.view</c>) as a
    /// <see cref="Selection"/> suitable for use as a
    /// <see cref="FromSource.LateralPlan"/>. Each execution re-parses the
    /// view's stored body in a fresh child <see cref="BatchContext"/> and
    /// yields its encoded rows. The schema reported through
    /// <see cref="Schema"/> / <see cref="ColumnNames"/> mirrors
    /// <see cref="View.OutputColumns"/> derived at CREATE-VIEW time, with
    /// the view's column-rename list (if any) already applied.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The view's body runs in a child batch isolated from the caller's
    /// parser cursor — same pattern inline TVFs use. Unlike TVFs, views
    /// have no parameters; only the body executes. The body's
    /// <see cref="Execute"/> call passes <c>outerResolver: null</c> — view
    /// bodies are isolated from caller column scope.
    /// </para>
    /// <para>
    /// Views participate in the shared 32-level recursion cap
    /// (<see cref="SimulatedDbConnection.NestingLevel"/>) — a view that
    /// references another view (or a scalar UDF / inline TVF) counts
    /// toward the depth, and exceeding 32 → Msg 217.
    /// </para>
    /// </remarks>
    /// <param name="view">The view this source reads.</param>
    /// <param name="columns">
    /// The columns the reference reads — <see cref="Simulation.BindViewColumns"/>'s
    /// positional re-bind — or null for the CREATE-time
    /// <see cref="View.OutputColumns"/>.
    /// </param>
    /// <param name="pushedPredicates">
    /// WHERE conjunct templates an enclosing statement pushed into this
    /// reference (see <c>Selection.Execution.PredicatePushdown.cs</c>), carried
    /// to the body parse — the earliest point a view's own projection is known.
    /// Null for an ordinary reference. Every template is already reduced to
    /// output-column slots and evaluated constants, which is what lets it cross
    /// into the body's child batch (holding none of the caller's variables) and
    /// what makes the wrapper safe to rebuild per push rather than per parse.
    /// </param>
    /// <param name="systemTime">
    /// The <c>FOR SYSTEM_TIME</c> the reference carries, applied to every
    /// system-versioned table the body reads, its bounds evaluated against the
    /// referencing batch each time the body runs; null for an ordinary
    /// reference.
    /// </param>
    /// <param name="browseFlatten">
    /// Whether a browse statement flattens the body, whose hidden browse
    /// columns then trail the view's own in <paramref name="columns"/>.
    /// </param>
    /// <param name="rowNumberBounds">
    /// The row-number windows an enclosing WHERE pins on this reference's
    /// columns (see <see cref="ViewRowNumberBoundPushdown"/>), offered to the
    /// body once it is parsed; null for an ordinary reference.
    /// </param>
    /// <param name="graphIdentity">
    /// Whether the body carries the node or edge table it reads through as
    /// hidden trailing columns, which then trail the view's own in
    /// <paramref name="columns"/> as a browse statement's do.
    /// </param>
    /// <param name="lockHints">The lock hints of the reference and of those it is itself read through, for the tables the body reads.</param>
    /// <param name="body">Where the reference keeps the body it parsed, when this plan is another of the same reference's.</param>
    /// <param name="recursion">The limit of the statement the reference stands in, for the recursive CTEs of the body.</param>
    /// <param name="limit">The rows the statement takes of the reference, offered to the body once it is parsed (see <see cref="LimitPushdown"/>).</param>
    internal static Selection ForView(
        View view,
        HeapColumn[]? columns = null,
        List<BooleanExpression>? pushedPredicates = null,
        ForSystemTimeClause? systemTime = null,
        bool browseFlatten = false,
        List<RowNumberBound>? rowNumberBounds = null,
        bool graphIdentity = false,
        TableHintInfo lockHints = default,
        InlinedBodyPlan? body = null,
        RecursionLimit? recursion = null,
        BodyLimit? limit = null)
    {
        body ??= new InlinedBodyPlan(recursion);
        columns ??= view.OutputColumns;
        // Hidden columns past the recorded ones, of neither kind above, are
        // the ones the body carries for its reader (see ParserContext.CarriesDeferredReads).
        var carriesDeferredReads = !browseFlatten && !graphIdentity && columns.Length > view.OutputColumns.Length;
        var schema = new SqlType[columns.Length];
        var columnNames = new string[columns.Length];
        for (var i = 0; i < columns.Length; i++)
        {
            schema[i] = columns[i].Type;
            columnNames[i] = columns[i].Name;
        }
        // The plan the closures below belong to, whose reader demand each run
        // and each rebuilt plan carries; assigned once the plan exists.
        Selection? self = null;
        self = new Selection(
            schema,
            columnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            rowSource: (outerBatch, _) => RowSecurity.FilterViewRows(
                view, columns, outerBatch.Connection.Simulation.InvokeView(outerBatch, view, columns.Length, body, pushedPredicates, InheritedFor(systemTime, outerBatch), browseFlatten, rowNumberBounds, graphIdentity, carriesDeferredReads, RowSecurity.ViewReaderDemand(view, self!.ReaderDemand, outerBatch), lockHints, RowSecurity.Filters(view, outerBatch) ? null : limit), outerBatch))
        {
            PredicatePushdown = templates => ForView(
                view, columns, pushedPredicates is null ? templates : [.. pushedPredicates, .. templates], systemTime, browseFlatten, rowNumberBounds, graphIdentity, lockHints, body).TakingReaderDemand(self!.ReaderDemand),
            LimitPushdown = limit is not null || rowNumberBounds is not null || view.RejectionReason is not (ViewUpdatabilityRejection.None or ViewUpdatabilityRejection.MultipleSources) ? null
                : taken => ForView(view, columns, pushedPredicates, systemTime, browseFlatten, rowNumberBounds: null, graphIdentity, lockHints, body, limit: taken).TakingReaderDemand(self!.ReaderDemand),
            ViewRowNumberBoundPushdown = bounds => ForView(view, columns, pushedPredicates, systemTime, browseFlatten, bounds, graphIdentity, lockHints, body).TakingReaderDemand(self!.ReaderDemand),
            // Whether the body groups can't be known here — it isn't parsed
            // until the reference executes — but CREATE VIEW already classified
            // it: the updatability rejection names the aggregate / GROUP BY
            // shapes, which is exactly the family a join's key set may reduce.
            // The two are reported together, so a body that aggregates without
            // grouping reaches the key collection and then declines the push.
            PushdownIsGrouped = view.RejectionReason
                is ViewUpdatabilityRejection.Aggregate or ViewUpdatabilityRejection.GroupBy,
            // The same classification names a body reading its rows whole.
            PushdownReadsWholeRows = view.RejectionReason
                is ViewUpdatabilityRejection.Distinct or ViewUpdatabilityRejection.Union or ViewUpdatabilityRejection.UnionAll or ViewUpdatabilityRejection.SetOperationOverUnion,
            projectsView = view.RejectionReason is ViewUpdatabilityRejection.None or ViewUpdatabilityRejection.MultipleSources,
            VolatileColumns = view.VolatileColumns,
        }.TakingReaderDemand(null);
        return self;
    }

    /// <summary>
    /// The clause a view reference applies to its body for one run, its bounds
    /// evaluated in <paramref name="batch"/>; null without a clause.
    /// </summary>
    private static InheritedSystemTime? InheritedFor(ForSystemTimeClause? clause, BatchContext batch)
    {
        if (clause is not { } systemTime)
            return null;
        var datetime2 = SqlType.GetDateTime2(7);
        SqlValue? Bound(Expression? expression) => expression is null ? null
            : TemporalRowSource.EvaluateBound(expression, batch) is { } instant ? SqlValue.FromDateTime2(datetime2, instant) : SqlValue.Null(datetime2);
        return new InheritedSystemTime(systemTime.Kind, Bound(systemTime.Lower), Bound(systemTime.Upper));
    }
}
