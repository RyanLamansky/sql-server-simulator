using System.Diagnostics.CodeAnalysis;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>How an inline function's body reads its rows, as far as conditions pushed into it go.</summary>
internal enum InlinedBodyKind : byte
{
    /// <summary>As a whole — a <c>DISTINCT</c>, a set operation, a window — or in a way no condition reaches into.</summary>
    ReadsWholeRows,

    /// <summary>One at a time, projecting and filtering them.</summary>
    Projects,

    /// <summary>Into groups.</summary>
    Groups,
}

/// <summary>The first <paramref name="rows"/> rows of a body in <paramref name="orderBy"/>'s order, whose terms are its columns' ordinals.</summary>
internal sealed class BodyLimit(List<OrderBySpec> orderBy, int rows)
{
    public readonly List<OrderBySpec> OrderBy = orderBy;
    public readonly int Rows = rows;

    /// <summary>Set once a body yields those rows alone, in that order; one parsed as it runs says so only then.</summary>
    public bool Taken;
}

partial class Selection
{
    /// <summary>
    /// Rebuilds this plan with extra WHERE conjuncts an enclosing statement
    /// pushed into it, or returns null when the plan's shape can't take them.
    /// Set only on the two plans a FROM source reads a <em>query body</em>
    /// through — the projection plan <see cref="BuildSqlProjection"/> builds for
    /// a derived table / CTE / view body, and the <see cref="ForView"/> wrapper
    /// that parses a view's body per execution — so every other
    /// <see cref="FromSource.LateralPlan"/> (a TVF, VALUES, OPENJSON, PIVOT, a
    /// catalog view, a linked-server query) declines by carrying no delegate at
    /// all.
    /// <para>
    /// The conjuncts arrive as <em>templates</em>: each column operand is a
    /// <see cref="ProjectionSlot"/> naming an output-column ordinal of this
    /// plan, and every other operand is already an evaluated constant. That is
    /// what lets one template cross into a view body the caller hasn't parsed
    /// yet (and into a child <see cref="BatchContext"/> holding none of the
    /// caller's variables). Rebinding replaces each slot with the body's own
    /// projection expression, so it declines a slot that projects anything but
    /// a plain column.
    /// </para>
    /// <para>
    /// Never mutates: a push returns a new <see cref="Selection"/> over the same
    /// parse-time tree, per the shared-plan contract in
    /// <c>docs/plan-cache.md</c>.
    /// </para>
    /// </summary>
    internal Func<List<BooleanExpression>, Selection?>? PredicatePushdown;

    /// <summary>
    /// True when <see cref="PredicatePushdown"/> belongs to a <b>GROUP BY</b>
    /// body — one whose eligible slots are plain projections of grouping
    /// columns. Such a body aggregates every row underneath it however few of
    /// its groups the enclosing statement keeps, which is what makes it worth
    /// reducing to a join's key set
    /// (<see cref="ReduceBodiesByJoinKeys"/>) whatever that set's size.
    /// </summary>
    internal bool PushdownIsGrouped;

    /// <summary>
    /// The sources of a plain project-filter body carrying
    /// <see cref="PredicatePushdown"/>, whose rows say whether it is worth
    /// reducing to a small join's key set; null for any other plan.
    /// </summary>
    private FromSource[]? projectedSources;

    /// <summary>
    /// Rebuilds this plan to answer no more than the first rows of an order on
    /// its own columns, or returns null where it can't: what a query's
    /// <c>TOP</c> or <c>FETCH</c> with an <c>ORDER BY</c> asks of the one body
    /// it reads once every test of its WHERE is the body's own
    /// (<see cref="FromSource.TakesEveryFilter"/>), so that a page of a view, a
    /// function or a derived table reads an index no further than the page, as
    /// a table's does. Set beside <see cref="PredicatePushdown"/> on a plain
    /// body, and left off one that took less than it was given.
    /// </summary>
    internal Func<BodyLimit, Selection?>? LimitPushdown;

    /// <summary>What a call of an inline function with this body can be told of it before it is parsed again.</summary>
    internal InlinedBodyKind BodyKind =>
        this.PredicatePushdown is null || this.PushdownReadsWholeRows ? InlinedBodyKind.ReadsWholeRows
        : this.PushdownIsGrouped ? InlinedBodyKind.Groups
        : InlinedBodyKind.Projects;

    /// <summary>Whether <see cref="PredicatePushdown"/> belongs to a view's or inline function's plain project-filter body, whose size isn't known until it is parsed.</summary>
    private bool projectsView;

    /// <summary>
    /// The fewest rows a plain body's tables hold for it to be reduced to a
    /// join's keys: under it, reading the body whole costs about what finding
    /// the keys does.
    /// </summary>
    private const int ReducibleBodyRows = 256;

    /// <summary>Whether this is a plain body reading enough rows to be worth reducing to a small join's key set.</summary>
    private bool ProjectsManyRows()
    {
        if (this.projectedSources is not { } sources)
            return this.projectsView;
        var rows = 0L;
        foreach (var source in sources)
        {
            if (source.LateralPlan is { } inner ? inner.ProjectsManyRows() : (rows += source.BackingTable?.Heap.RowCount ?? 0) >= ReducibleBodyRows)
                return true;
        }
        return false;
    }

    /// <summary>Whether this body is a <c>DISTINCT</c> its rows leave sorted, which real sorts once with the ORDER BY of a query over it: by that, then by the select list.</summary>
    internal bool SortsDistinct;

    /// <summary>
    /// True when <see cref="PredicatePushdown"/> belongs to a body that reads
    /// its rows as a whole — a <c>DISTINCT</c>, a set operation — which a
    /// query run once per enclosing row leaves unpushed past its leftmost
    /// source: there the body's rows, materialized once for the statement and
    /// narrowed or looked up per run
    /// (<see cref="MaterializeUncorrelatedDeferredSources"/>), cost less than
    /// running it again filtered for every run.
    /// </summary>
    internal bool PushdownReadsWholeRows;

    /// <summary>
    /// The one body a page reads, limited to the page (see
    /// <see cref="LimitPushdown"/>), or null where it isn't: the query sorts by
    /// more than the body's columns, keeps a test of its own, or writes what it
    /// reads.
    /// </summary>
    private static (FromSource Source, BodyLimit Limit)? LimitedToPage(FromSource source, List<OrderBySpec> sortedBy, List<BooleanExpression> excluders, long rowsWanted, BatchContext batch)
    {
        if (rowsWanted is < 1 or > int.MaxValue
            || source.LateralPlan?.LimitPushdown is not { } push
            || !(excluders.Count == 0 || source.TakesEveryFilter)
            || batch.RowAddressProbe is not null)
        {
            return null;
        }
        var order = new List<OrderBySpec>(sortedBy.Count);
        foreach (var term in sortedBy)
        {
            if (term.Expr is not Reference { ReferencedName: var name } || FindSourceColumn([source], name) is not (0, >= 0 and var column))
                return null;
            order.Add(OrderBySpec.FromOrdinal(column + 1, term.Descending));
        }
        var limit = new BodyLimit(order, (int)rowsWanted);
        return push(limit) is { } limited ? (source.WithPushedPlan(limited), limit) : null;
    }

    /// <summary>
    /// Pushes the enclosing statement's eligible WHERE conjuncts into every FROM
    /// source that reads through a query body — a view, a derived table or a CTE
    /// reference — so the filter reaches the base scan (where the index seek can
    /// use it) instead of running only after the body has produced every row.
    /// Returns <paramref name="sources"/> unchanged (no copy) when nothing
    /// pushes; otherwise a clone whose pushed slots read through a rebuilt plan.
    /// <para>
    /// <b>The pushed conjunct stays in the enclosing WHERE.</b> That is the same
    /// residual invariant the join-source narrowing rests on (see
    /// <see cref="NarrowJoinSources"/>), and it is what makes the push
    /// semantics-preserving for every join kind: the conjunct shapes that push
    /// are all NULL-rejecting, so a tuple an outer join NULL-extends because the
    /// pushed side lost its match reads UNKNOWN for the very conjunct that
    /// justified the push and is excluded — exactly as the matched-but-failing
    /// tuple was excluded before.
    /// </para>
    /// <para>
    /// Runs <em>before</em> <see cref="MaterializeUncorrelatedDeferredSources"/>,
    /// so a source that then materializes materializes the narrowed rowset.
    /// Recursion needs no loop: the rebuilt body runs this same pass over its own
    /// FROM, which is what carries a filter down a chain of views.
    /// </para>
    /// <para>
    /// <paramref name="nested"/> says the query runs once per enclosing row,
    /// which leaves a body reading its rows whole unpushed (see
    /// <see cref="PushdownReadsWholeRows"/>).
    /// </para>
    /// </summary>
    private static FromSource[] PushWhereIntoDeferredSources(
        FromSource[] sources, List<BooleanExpression> excluders, BatchContext batch, bool nested)
    {
        if (excluders.Count == 0)
            return sources;

        List<BooleanExpression>? conjuncts = null;
        FromSource[]? rewritten = null;
        for (var i = 0; i < sources.Length; i++)
        {
            if (sources[i].LateralPlan is not { } plan || plan.PredicatePushdown is not { } push || (nested && i > 0 && plan.PushdownReadsWholeRows))
                continue;
            if (conjuncts is null)
            {
                conjuncts = [];
                foreach (var excluder in excluders)
                    excluder.CollectConjuncts(conjuncts);
            }

            // A conjunct that may raise doesn't pass one that stays behind,
            // which keeps rows from it.
            List<BooleanExpression>? templates = null;
            var leavesOne = false;
            foreach (var conjunct in conjuncts)
            {
                if (leavesOne && conjunct.MayRaise)
                    continue;
                if (TryTemplateConjunct(conjunct, sources, i, batch) is { } template)
                    (templates ??= []).Add(template);
                else
                    leavesOne = true;
            }

            if (templates is null || push(templates) is not { } pushed)
                continue;
            rewritten ??= (FromSource[])sources.Clone();
            rewritten[i] = sources[i].WithPushedPlan(pushed);
            rewritten[i].TakesEveryFilter = templates.Count == conjuncts.Count;
        }

        return rewritten ?? sources;
    }

    /// <summary>
    /// Turns one top-level WHERE conjunct into a template the source at
    /// <paramref name="index"/> can carry into its body, or returns null when
    /// the conjunct doesn't qualify.
    /// <para>
    /// Every column operand has to resolve to <em>that</em> source — a sibling's
    /// column isn't in the body's scope, and an enclosing scope's column could
    /// silently rebind to a same-named body column — and it becomes a
    /// <see cref="ProjectionSlot"/> naming the source's column ordinal. Every
    /// other operand has to be row-independent (a literal, a variable, a
    /// parameter, or arithmetic over those), and is evaluated <b>here</b>, once:
    /// the value is fixed for the whole enumeration by construction, and a
    /// constant is the only operand a view body's own batch can read, since it
    /// holds none of the caller's variables. An operand that raises while
    /// evaluating declines the conjunct rather than reporting early.
    /// </para>
    /// <para>
    /// The shape whitelist lives in
    /// <see cref="BooleanExpression.TryRebindOperands"/> — the comparison
    /// family, <c>BETWEEN</c>, and the <c>IN</c> / OR-of-equalities family, all
    /// of them NULL-rejecting, which is what the residual invariant above needs.
    /// </para>
    /// </summary>
    private static BooleanExpression? TryTemplateConjunct(
        BooleanExpression conjunct, FromSource[] sources, int index, BatchContext batch)
    {
        var namesTheSource = false;
        var template = RebindTemplate(conjunct, operand =>
        {
            while (operand is Parenthesized parenthesized)
                operand = parenthesized.Wrapped;
            if (operand is Reference reference)
            {
                var (source, column) = FindSourceColumn(sources, reference.ReferencedName);
                if (source != index)
                    return null;
                namesTheSource = true;
                return new ProjectionSlot(column, sources[index].Columns[column].Type);
            }

            if (!operand.IsRowIndependent)
            {
                if (SlotExpression.Of(operand, sources, index, batch) is not { } slotted)
                    return null;
                namesTheSource = true;
                return slotted;
            }
            try
            {
                return Value.NonLiteral(operand.Run(new RuntimeContext(
                    static name => throw SimulatedSqlException.ColumnReferenceNotAllowed(name), batch)));
            }
            catch (Exception ex) when (ex is SimulatedSqlException or NotSupportedException)
            {
                return null;
            }
        });
        // A conjunct naming no column of this source filters nothing here.
        return namesTheSource ? template : null;
    }

    /// <summary>
    /// The top-level conjuncts of <paramref name="where"/> a write through a
    /// view taken by its <c>INSTEAD OF</c> trigger pushes into the view as it
    /// reads the rows the trigger's pseudo-tables are built from: each column
    /// one of <paramref name="columnNames"/>, named by its leaf, and every other
    /// operand row-independent, under <see cref="TryTemplateConjunct"/>'s rules;
    /// null when none qualifies. The statement still judges every row it reads
    /// by the whole <c>WHERE</c>.
    /// </summary>
    internal static List<BooleanExpression>? TemplatesOverViewColumns(BooleanExpression where, string[] columnNames, Collation collation, BatchContext batch)
    {
        var conjuncts = new List<BooleanExpression>();
        where.CollectConjuncts(conjuncts);
        List<BooleanExpression>? templates = null;
        foreach (var conjunct in conjuncts)
        {
            var namesAColumn = false;
            var template = RebindTemplate(conjunct, operand =>
            {
                while (operand is Parenthesized parenthesized)
                    operand = parenthesized.Wrapped;
                if (operand is Reference reference)
                {
                    var ordinal = Array.FindIndex(columnNames, name => collation.Equals(name, reference.ReferencedName.Leaf));
                    if (ordinal < 0)
                        return null;
                    namesAColumn = true;
                    return new ProjectionSlot(ordinal, type: null);
                }
                if (!operand.IsRowIndependent)
                    return null;
                try
                {
                    return Value.NonLiteral(operand.Run(new RuntimeContext(
                        static name => throw SimulatedSqlException.ColumnReferenceNotAllowed(name), batch)));
                }
                catch (Exception ex) when (ex is SimulatedSqlException or NotSupportedException)
                {
                    return null;
                }
            });
            if (namesAColumn && template is not null)
                (templates ??= []).Add(template);
        }
        return templates;
    }

    /// <summary>
    /// What a joined write asks of the rows of its target, the view, CTE or
    /// derived table at <paramref name="targetIndex"/>, for the target's body to
    /// read by (<see cref="NarrowedBy"/>): the conjuncts of its
    /// <paramref name="where"/> on the target's own columns, and the keys of
    /// each partner of few rows it is joined to, as
    /// <see cref="PushWhereIntoDeferredSources"/> and
    /// <see cref="ReduceBodiesByJoinKeys"/> have a query's body read by them.
    /// Null for nothing. The statement still judges every row it reads.
    /// </summary>
    /// <remarks>
    /// A partner so read stands in <paramref name="sources"/> as it was read. A
    /// deferred one is run for its keys, save a body the target's keys may yet
    /// narrow in its turn.
    /// </remarks>
    internal static List<BooleanExpression>? TargetTemplates(FromSource[] sources, JoinSpec[] joins, BooleanExpression? where, int targetIndex, BatchContext batch)
    {
        List<BooleanExpression>? templates = null;
        List<BooleanExpression> excluders = where is null ? [] : [where];
        List<BooleanExpression> conjuncts = [];
        where?.CollectConjuncts(conjuncts);
        var leavesOne = false;
        foreach (var conjunct in conjuncts)
        {
            if (leavesOne && conjunct.MayRaise)
                continue;
            if (TryTemplateConjunct(conjunct, sources, targetIndex, batch) is { } template)
                (templates ??= []).Add(template);
            else
                leavesOne = true;
        }
        if (sources.Length == 1 || !BodyIsReducible(joins, targetIndex))
            return templates;

        List<JoinEdge> edges = [];
        foreach (var conjunct in CollectJoinAndWhereConjuncts(joins, excluders))
        {
            if (TryExtractEquiEdge(conjunct, sources, out var edge) && (edge.LeftSource == targetIndex || edge.RightSource == targetIndex))
                edges.Add(edge);
        }
        if (edges.Count == 0)
            return templates;
        RunSmallPartners(sources, joins, targetIndex, batch);
        foreach (var edge in edges)
        {
            var (own, partner, partnerColumn) = edge.LeftSource == targetIndex
                ? (edge.LeftColumn, edge.RightSource, edge.RightColumn)
                : (edge.RightColumn, edge.LeftSource, edge.LeftColumn);
            if (partner == targetIndex || !TryPromoteEquiKeyTypes(sources, own, partnerColumn, out var common)
                || CollectPartnerKeys(sources, partner, partnerColumn, common, excluders, batch, outerResolver: null, SeekOuterRowCap, out var read) is not { } keys)
            {
                continue;
            }
            sources[partner] = read;
            var (_, ordinal) = FindSourceColumn(sources, own.ReferencedName);
            var membership = new KeySetMembership(new ProjectionSlot(ordinal, sources[targetIndex].Columns[ordinal].Type), common, keys);
            membership.WeighLast();
            (templates ??= []).Add(membership);
            JoinDiagnostics.Sink?.Add($"KeyReduction({sources[targetIndex].Qualifier},keys={keys.Length})");
        }
        return templates;
    }

    // Runs the deferred partners of a joined write's target that no key of the
    // target's would narrow, a VALUES list or a function among them.
    private static void RunSmallPartners(FromSource[] sources, JoinSpec[] joins, int targetIndex, BatchContext batch)
    {
        FromSource[]? others = null;
        for (var i = 0; i < sources.Length; i++)
        {
            if (i == targetIndex || sources[i].LateralPlan is not { } plan || (plan.PredicatePushdown is not null && (plan.PushdownIsGrouped || plan.ProjectsManyRows())))
                continue;
            if (i == 0)
            {
                sources[0] = sources[0].WithReplayedRows(new ReplayedRows(() => plan.Execute(batch, outerResolver: null).RowBytes));
                continue;
            }
            others ??= Array.ConvertAll(sources, static source => source.Emptied());
            others[i] = sources[i];
        }
        if (others is null)
            return;
        var run = MaterializeUncorrelatedDeferredSources(others, joins, batch, outerResolver: null);
        for (var i = 1; i < sources.Length; i++)
        {
            if (ReferenceEquals(others[i], sources[i]) && run[i].LateralPlan is null)
                sources[i] = run[i];
        }
    }

    /// <summary>The row numbers a write's <paramref name="where"/> asks of its target at <paramref name="targetIndex"/>, for a body that numbers its rows to stop at (<see cref="NarrowedBy"/>).</summary>
    internal static List<RowNumberBound> TargetRowNumbers(FromSource[] sources, BooleanExpression? where, int targetIndex, BatchContext batch)
    {
        List<BooleanExpression> conjuncts = [];
        where?.CollectConjuncts(conjuncts);
        return CollectRowNumberBounds(conjuncts, sources, targetIndex, batch);
    }

    /// <summary>
    /// This body reading by <paramref name="templates"/>, and no further than
    /// the rows <paramref name="rowNumbers"/> name, or as it is where its shape
    /// takes none.
    /// </summary>
    internal Selection NarrowedBy(List<BooleanExpression>? templates, List<RowNumberBound>? rowNumbers = null)
    {
        var narrowed = templates is null ? this : this.PredicatePushdown?.Invoke(templates) ?? this;
        foreach (var bound in rowNumbers ?? [])
        {
            if (narrowed.RowNumberBoundPushdown?.Invoke(bound) is { } bounded)
                return bounded;
        }
        return narrowed;
    }

    /// <summary>
    /// <paramref name="templates"/> over what <paramref name="column"/> answers
    /// for each column of the source they are of, those left out it answers
    /// null for; its rows are of <paramref name="columns"/>.
    /// </summary>
    internal static List<BooleanExpression> TemplatesOver(List<BooleanExpression> templates, HeapColumn[] columns, Func<int, Expression?> column) =>
        RebindTemplates(templates, column, Array.ConvertAll(columns, static column => column.Type)) ?? [];

    /// <summary>Whether a row of the source <paramref name="templates"/> are of, handed over as its values, passes them all.</summary>
    internal static Func<SqlValue[], bool> RowTest(List<BooleanExpression> templates, BatchContext batch)
    {
        var tested = new TestedRow();
        var runtime = new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), batch);
        List<BooleanExpression> bound = [];
        foreach (var template in templates)
        {
            if (RebindTemplate(template, operand => operand switch
                {
                    ProjectionSlot slot => new TestedColumn(tested, slot.Ordinal, slot.Type),
                    SlotExpression slotted => slotted.Bind((ordinal, type) => new TestedColumn(tested, ordinal, type)),
                    _ => operand,
                }) is { } test)
            {
                bound.Add(test);
            }
        }
        return row =>
        {
            tested.Values = row;
            return bound.TrueForAll(test => test.Run(runtime) == true);
        };
    }

    private sealed class TestedRow
    {
        public SqlValue[] Values = [];
    }

    // A column of the row a RowTest has in hand, as the type its reader takes it.
    private sealed class TestedColumn(TestedRow row, int ordinal, SqlType? type) : Expression
    {
        public override SqlValue Run(RuntimeContext runtime)
        {
            var value = row.Values[ordinal];
            return type is null || value.Type == type ? value : value.IsNull ? SqlValue.Null(type) : value.CoerceTo(type);
        }

        public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => type ?? row.Values[ordinal].Type;

        internal override string DebugDisplay() => $"<column {ordinal}>";

        internal override void Describe(NodeShape shape) => shape.Local(ordinal);
    }

    /// <summary>
    /// Records the pushdown shape of a plain SELECT-project-filter plan — no
    /// TOP / OFFSET / FETCH, no GROUP BY / HAVING / aggregate, no window, no
    /// ORDER BY — which is the one shape an enclosing WHERE conjunct can move
    /// into unchanged, since the body applies its projection and its own WHERE
    /// to every row and nothing else. A <c>DISTINCT</c> body qualifies, its
    /// duplicates all kept or all dropped by a filter on its columns, and so
    /// does a join body: the conjunct lands in the body's WHERE and the body's
    /// own narrowing passes take it from there.
    /// </summary>
    private sealed class ProjectionPushdown(
        SqlType[] schema,
        string[] columnNames,
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        List<OrderBySpec> orderBy,
        bool distinct)
    {
        public readonly SqlType[] Schema = schema;
        public readonly string[] ColumnNames = columnNames;
        public readonly FromSource[] Sources = sources;
        public readonly JoinSpec[] Joins = joins;
        public readonly List<Expression> Expressions = expressions;
        public readonly List<BooleanExpression> Excluders = excluders;

        /// <summary>Whether the plan is a <c>SELECT DISTINCT</c>, which the rebuilt row source dedupes as the original does.</summary>
        public readonly bool Distinct = distinct;

        /// <summary>The plan's own (empty, by the shape rule) ORDER BY, kept so the rebuilt row source calls <see cref="ProjectSqlRows"/> with the same argument the original does.</summary>
        public readonly List<OrderBySpec> OrderBy = orderBy;

        /// <summary>The same plan over every row.</summary>
        public ProjectionPushdown WithoutFilter() => new(this.Schema, this.ColumnNames, this.Sources, this.Joins, this.Expressions, [], this.OrderBy, this.Distinct);
    }

    /// <summary>
    /// The projection plan's <see cref="PredicatePushdown"/>: rebinds each
    /// template's <see cref="ProjectionSlot"/>s to the body's own projection
    /// expressions and returns a plan reading with them appended to the body's
    /// WHERE. Declines (null) when no template survives — a slot whose output
    /// column is an expression rather than a plain column projection can't be
    /// written as a filter over the body's row.
    /// </summary>
    private static Selection? BuildPushedProjection(ProjectionPushdown shape, List<BooleanExpression> templates)
    {
        var bound = RebindTemplates(templates, ordinal => BodyColumnReference(shape.Expressions, ordinal), shape.Schema);
        if (bound is null)
            return null;
        var pushed = BuildNarrowedProjection(shape, bound, more => BuildPushedProjection(shape, [.. templates, .. more]));
        if (bound.Count == templates.Count && !shape.Distinct)
            pushed.LimitPushdown = limit => BuildLimitedProjection(shape, bound, limit);
        return pushed;
    }

    /// <summary>
    /// The projection plan's <see cref="LimitPushdown"/>, declined for an order
    /// on anything but columns the body reads: one it computes may be left for
    /// its reader to compute (<see cref="FromSource.DeferredColumns"/>).
    /// </summary>
    private static Selection? BuildLimitedProjection(ProjectionPushdown shape, List<BooleanExpression> bound, BodyLimit limit)
    {
        limit.Taken = limit.OrderBy.TrueForAll(term => BodyColumnReference(shape.Expressions, term.Ordinal - 1) is not null);
        return limit.Taken ? BuildNarrowedProjection(shape, bound, pushdown: null, limit) : null;
    }

    // The plan of a plain body with `bound`, over its own FROM, added to its
    // WHERE, of which `limit` takes the first rows in its order.
    private static Selection BuildNarrowedProjection(ProjectionPushdown shape, List<BooleanExpression> bound, Func<List<BooleanExpression>, Selection?>? pushdown, BodyLimit? limit = null)
    {
        List<BooleanExpression> excluders = bound.Count == 0 ? [.. shape.Excluders] : [BooleanExpression.MergedFilter(shape.Excluders, bound)];
        var orderBy = limit?.OrderBy ?? shape.OrderBy;
        TopSpec top = limit is null ? default : new(limit.Rows, percent: null, withTies: false);
        OrderForSeeks(shape.Sources, shape.Joins, excluders, binding: false);
        var startupFilter = StartupFilter.Of(shape.Sources, excluders);
        // The plan the closure belongs to, for recognizing a row-address run
        // of it (see ExecuteWithRowAddresses); assigned once the plan exists.
        Selection? self = null;
        var pushed = new Selection(
            shape.Schema,
            shape.ColumnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            valueRowSource: (batch, outerResolver) =>
            {
                var (readSources, readJoins) = WithoutUnreadJoins(shape.Sources, shape.Joins);
                var (begun, read) = StartupFilter.Begin(startupFilter, readSources, excluders, batch, outerResolver);
                var execSources = PushWhereIntoDeferredSources(begun, read, batch, nested: outerResolver is not null);
                execSources = BoundRowNumberBodies(execSources, read, batch);
                execSources = ReduceBodiesByJoinKeys(execSources, readJoins, read, batch, outerResolver);
                (execSources, var execJoins) = MaterializeAndJoin(execSources, readJoins, read, batch, outerResolver);
                return ProjectSqlRows(
                    execSources, execJoins, ReferenceEquals(batch.RowAddressProbe, self) ? [.. shape.Expressions, AddressOfWritten(shape.Sources, batch)] : shape.Expressions, read, shape.ColumnNames, orderBy,
                    shape.Distinct, top, offsetCount: null, fetchCount: null, batch: batch, outerResolver: outerResolver);
            })
        {
            CarriesRowAddresses = shape.Sources.Length == 1,
            JoinedSources = shape.Sources.Length == 1 ? null : shape.Sources,
            PredicatePushdown = pushdown,
            PushdownReadsWholeRows = shape.Distinct,
            projectedSources = shape.Sources,
        };
        self = pushed;
        return pushed;
    }

    /// <summary>
    /// The column reference a body projects at <paramref name="ordinal"/>, or
    /// null when that output column is anything but a plain column projection
    /// (identity or rename) — an expression, a CAST, an aggregate. Reusing the
    /// body's own node is what makes the rebound conjunct resolve in the body's
    /// FROM scope exactly as its select list does; the node is parse-time
    /// immutable and read-only at runtime, so two trees may hold it.
    /// </summary>
    private static Reference? BodyColumnReference(List<Expression> expressions, int ordinal) =>
        ordinal >= 0 && ordinal < expressions.Count ? UnwrapDirectRef(expressions[ordinal]) : null;

    /// <summary>
    /// Rebinds every template that can be rebound, dropping the rest; null when
    /// none survives. <paramref name="slotColumn"/> answers what the body reads
    /// at an output ordinal — a column, or a grouped body's grouping expression
    /// — or null, which declines that template. One that may raise is dropped
    /// too once another before it is, which would have kept rows from it.
    /// </summary>
    /// <remarks>
    /// A template weighs what it does in the query it comes from, and as much
    /// more as what the body evaluates in place of its columns: with
    /// <c>x / d</c> for <c>q</c>, <c>q &gt; 1</c> comes after the body's own
    /// <c>d &lt;&gt; 0</c>, which it would raise ahead of.
    /// </remarks>
    private static List<BooleanExpression>? RebindTemplates(
        List<BooleanExpression> templates, Func<int, Expression?> slotColumn, SqlType[] schema)
    {
        List<BooleanExpression>? bound = null;
        var dropsOne = false;
        foreach (var template in templates)
        {
            var substituted = new List<Expression>();
            // A union's branch may have a column of another type than the union
            // gives it, which is the one the enclosing query compares and reads
            // the text of. Comparing it with constants of that type comes to the
            // same where nothing is lost on the way, and leaves an index to seek.
            var compared = ComparedSlot(template);
            var staysAsItIs = compared is { Type: { } to } && WidensExactly(schema[compared.Ordinal], to);
            Expression? Column(int ordinal, SqlType? type)
            {
                if (slotColumn(ordinal) is not { } column)
                    return null;
                if (type is not null && !staysAsItIs && !HoldsAlike(schema[ordinal], type))
                    column = new ConvertedColumn(column, type);
                if (column is not Reference)
                    substituted.Add(column);
                return column;
            }

            var rebound = dropsOne && template.MayRaise ? null : RebindTemplate(template, operand => operand switch
            {
                ProjectionSlot slot => Column(slot.Ordinal, slot.Type),
                SlotExpression slotted => slotted.Bind(Column),
                Value constant => staysAsItIs ? ComparedAs(constant, compared!.Type!) : constant,
                _ => null,
            });
            if (rebound is null)
            {
                dropsOne = true;
                continue;
            }
            rebound.WeighMore(substituted);
            (bound ??= []).Add(rebound);
        }

        return bound;
    }

    /// <summary>The one column a template compares with constants, itself and not its text, or null.</summary>
    private static ProjectionSlot? ComparedSlot(BooleanExpression template)
    {
        if (template.MatchesPattern)
            return null;
        ProjectionSlot? compared = null;
        var alone = true;
        _ = RebindTemplate(template, operand =>
        {
            if (operand is ProjectionSlot slot && (compared is null || compared.Ordinal == slot.Ordinal))
                compared = slot;
            else
                alone &= operand is Value;
            return operand;
        });
        return alone ? compared : null;
    }

    /// <summary>
    /// <paramref name="constant"/> in the type a column of
    /// <paramref name="type"/> compares with it in, or null where it can't be
    /// converted, which is for the enclosing query to report.
    /// </summary>
    private static Value? ComparedAs(Value constant, SqlType type)
    {
        var value = constant.Constant;
        if (value.IsNull || value.Type == type)
            return constant;
        try
        {
            return Value.NonLiteral(value.CoerceTo(BooleanExpression.ComparisonType(type, value.Type, rightIsConstant: true)));
        }
        catch (Exception e) when (e is SimulatedSqlException or NotSupportedException)
        {
            return null;
        }
    }

    // Whether the values of one type are those of another to whatever reads them.
    private static bool HoldsAlike(SqlType from, SqlType to) =>
        from == to
        || (from.Collation == to.Collation && ((from is VarcharSqlType && to is VarcharSqlType) || (from is NVarcharSqlType && to is NVarcharSqlType)));

    // Whether each value of one type converts to another without losing or
    // gaining anything a comparison would see.
    private static bool WidensExactly(SqlType from, SqlType to) =>
        HoldsAlike(from, to)
        || (from.PairClass, to.PairClass) switch
        {
            (TypePairClass.AnsiString, TypePairClass.AnsiString) or (TypePairClass.UnicodeString, TypePairClass.UnicodeString) => from.Collation == to.Collation,
            (TypePairClass.AnsiString, TypePairClass.UnicodeString) => from.Collation?.ForUnicodeStorage() == to.Collation,
            (TypePairClass.Integer, TypePairClass.Integer) or (TypePairClass.Approximate, TypePairClass.Approximate) => true,
            (TypePairClass.Integer, TypePairClass.ExactNumeric) => to.Category == SqlTypeCategory.Decimal,
            (TypePairClass.ExactNumeric, TypePairClass.ExactNumeric) => from is DecimalSqlType { scale: var scale } && to is DecimalSqlType { scale: var toScale } && scale <= toScale,
            (TypePairClass.Date, TypePairClass.LegacyDateTime) => to == SqlType.DateTime,
            (TypePairClass.Date, TypePairClass.DateTime2) => true,
            // A datetime converts to this what it does to the constant's type.
            (TypePairClass.LegacyDateTime, TypePairClass.DateTime2) => to is DateTime2SqlType { precision: 7 },
            _ => false,
        };

    /// <summary>A body's column in the type an enclosing set operation gives it.</summary>
    private sealed class ConvertedColumn(Expression column, SqlType type) : Expression
    {
        public override SqlValue Run(RuntimeContext runtime) => column.Run(runtime).CoerceTo(type);

        public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => type;

        internal override string DebugDisplay() => column.DebugDisplay();

        internal override void Describe(NodeShape shape) => shape.Local(type).Child(column);
    }

    /// <summary>
    /// <see cref="BooleanExpression.TryRebindOperands"/> plus the one predicate
    /// shape this file builds itself — the join-key <see cref="KeySetMembership"/>,
    /// whose value set isn't an operand list and so rebinds through its own
    /// method. Every rebinding site goes through here, which is what lets a
    /// reduced key set keep travelling down a chain of bodies exactly as a
    /// written conjunct does.
    /// </summary>
    private static BooleanExpression? RebindTemplate(
        BooleanExpression template, Func<Expression, Expression?> rebind) =>
        (template is KeySetMembership membership
            ? membership.TryRebind(rebind)
            : BooleanExpression.TryRebindOperands(template, rebind))?.WeighedAs(template);

    /// <summary>
    /// Records the pushdown shape of a <b>GROUP BY</b> body — a grouped
    /// SELECT with no DISTINCT, no row limit, no window and no ORDER BY — whose
    /// eligible output columns are the ones projecting a grouping column
    /// unchanged. A conjunct on such a column commutes with the grouping: it
    /// removes whole groups, and a group the enclosing statement was going to
    /// discard anyway contributes to no other group's aggregate (nor to any
    /// other group's HAVING, which is evaluated per group). A grouping
    /// <em>expression</em> projected as written — <c>SELECT MONTH(d) … GROUP BY
    /// MONTH(d)</c> — qualifies the same way, the conjunct then reading the
    /// expression over each row: its value is what puts the row in its group.
    /// </summary>
    private sealed class AggregatePushdown(
        SqlType[] schema,
        string[] columnNames,
        FromSource[] sources,
        JoinSpec[] joins,
        Func<MultiPartName, SqlType> resolveColumnType,
        List<Expression> expressions,
        FromClause fromClause,
        List<OrderBySpec> orderBy,
        List<AggregateExpression> aggregates,
        List<WindowExpression> windows,
        SqlType[] windowOperandTypes,
        SqlType[] windowResultTypes,
        Expression?[] groupingColumns)
    {
        public readonly SqlType[] Schema = schema;
        public readonly string[] ColumnNames = columnNames;
        public readonly FromSource[] Sources = sources;
        public readonly JoinSpec[] Joins = joins;
        public readonly Func<MultiPartName, SqlType> ResolveColumnType = resolveColumnType;
        public readonly List<Expression> Expressions = expressions;
        public readonly FromClause From = fromClause;

        /// <summary>The plan's own (empty, by the shape rule) ORDER BY / window state, kept so the rebuilt row source calls the aggregate projector with the same arguments the original does.</summary>
        public readonly List<OrderBySpec> OrderBy = orderBy;
        public readonly List<AggregateExpression> Aggregates = aggregates;
        public readonly List<WindowExpression> Windows = windows;
        public readonly SqlType[] WindowOperandTypes = windowOperandTypes;
        public readonly SqlType[] WindowResultTypes = windowResultTypes;

        /// <summary>
        /// Per output ordinal, what a pushed conjunct filters the body's rows on
        /// — non-null only where the projection is one of the body's grouping
        /// columns or grouping expressions (see <see cref="GroupingColumnProjections"/>).
        /// </summary>
        public readonly Expression?[] GroupingColumns = groupingColumns;
    }

    /// <summary>
    /// A GROUP BY body's <see cref="PredicatePushdown"/>: the projection
    /// counterpart above, restricted to the slots
    /// <see cref="AggregatePushdown.GroupingColumns"/> admits, with the bound
    /// conjuncts appended to the body's WHERE — <em>below</em> the grouping, so
    /// the aggregate never sees the rows of a group the filter removed.
    /// <para>
    /// The rebuilt plan carries the pushdown delegate on, so a second push (a
    /// written conjunct and then a join-key reduction, or a reduction reaching
    /// through a chain) lands on the same body rather than declining.
    /// </para>
    /// </summary>
    private static Selection? BuildPushedAggregate(AggregatePushdown shape, List<BooleanExpression> templates)
    {
        var bound = RebindTemplates(
            templates,
            ordinal => ordinal >= 0 && ordinal < shape.GroupingColumns.Length ? shape.GroupingColumns[ordinal] : null,
            shape.Schema);
        if (bound is null)
            return null;

        var from = shape.From.WithExtraExcluders(bound);
        OrderForSeeks(shape.Sources, shape.Joins, from.Excluders, binding: false);
        var startupFilter = StartupFilter.Of(shape.Sources, from.Excluders);
        return new Selection(
            shape.Schema,
            shape.ColumnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            valueRowSource: (batch, outerResolver) =>
            {
                var (readSources, readJoins) = WithoutUnreadJoins(shape.Sources, shape.Joins);
                var (begun, asked) = StartupFilter.Begin(startupFilter, readSources, from.Excluders, batch, outerResolver);
                var read = from.WithExcluders(asked);
                var execSources = PushWhereIntoDeferredSources(begun, read.Excluders, batch, nested: outerResolver is not null);
                execSources = BoundRowNumberBodies(execSources, read.Excluders, batch);
                execSources = ReduceBodiesByJoinKeys(execSources, readJoins, read.Excluders, batch, outerResolver);
                (execSources, var execJoins) = MaterializeAndJoin(execSources, readJoins, read.Excluders, batch, outerResolver);
                return BuildAggregateProjectionRows(
                    execSources, execJoins, shape.ResolveColumnType, shape.Expressions, read, shape.ColumnNames,
                    shape.OrderBy, shape.Aggregates, shape.Windows, shape.WindowOperandTypes, shape.WindowResultTypes,
                    top: default, offsetCount: null, fetchCount: null, distinct: false, batch: batch, outerResolver: outerResolver);
            })
        {
            PushdownIsGrouped = true,
            PredicatePushdown = more => BuildPushedAggregate(shape, [.. templates, .. more]),
        };
    }

    /// <summary>
    /// Records the pushdown shape of a query whose windows all partition by
    /// some column it projects: a conjunct on that column keeps or drops whole
    /// partitions, so that each window reads what it would have read, and
    /// <c>WHERE customer = 17 AND rn = 1</c> over a view numbering each
    /// customer's orders reads that customer's alone.
    /// </summary>
    private sealed class WindowPushdown(
        Selection body,
        SqlType[] schema,
        string[] columnNames,
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        List<WindowExpression> windows,
        SqlType[] operandTypes,
        SqlType[] resultTypes,
        Expression?[] partitioningColumns)
    {
        /// <summary>The plan pushed into, whose readers say which windows are computed.</summary>
        public readonly Selection Body = body;
        public readonly SqlType[] Schema = schema;
        public readonly string[] ColumnNames = columnNames;
        public readonly FromSource[] Sources = sources;
        public readonly JoinSpec[] Joins = joins;
        public readonly List<Expression> Expressions = expressions;
        public readonly List<BooleanExpression> Excluders = excluders;
        public readonly List<WindowExpression> Windows = windows;
        public readonly SqlType[] OperandTypes = operandTypes;
        public readonly SqlType[] ResultTypes = resultTypes;

        /// <summary>Per output ordinal, the column a conjunct on it filters by, where every window partitions by it.</summary>
        public readonly Expression?[] PartitioningColumns = partitioningColumns;
    }

    /// <summary>
    /// A windowed body's <see cref="PredicatePushdown"/>, restricted to the
    /// slots <see cref="WindowPushdown.PartitioningColumns"/> admits. Real moves
    /// a LIKE too, though it tells values apart that partition as one: over
    /// <c>'a'</c> and <c>'a '</c>, <c>LIKE 'a_'</c> leaves a count of the
    /// second alone (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    private static Selection? BuildPushedWindows(WindowPushdown shape, List<BooleanExpression> templates)
    {
        if (RebindTemplates(templates, ordinal => ordinal >= 0 && ordinal < shape.PartitioningColumns.Length ? shape.PartitioningColumns[ordinal] : null, shape.Schema) is not { } bound)
            return null;

        List<BooleanExpression> excluders = [BooleanExpression.MergedFilter(shape.Excluders, bound)];
        OrderForSeeks(shape.Sources, shape.Joins, excluders, binding: false);
        var startupFilter = StartupFilter.Of(shape.Sources, excluders);
        // As BuildPushedProjection's.
        Selection? self = null;
        var pushed = new Selection(
            shape.Schema,
            shape.ColumnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            valueRowSource: (batch, outerResolver) =>
            {
                var (readSources, readJoins) = WithoutUnreadJoins(shape.Sources, shape.Joins);
                var (begun, read) = StartupFilter.Begin(startupFilter, readSources, excluders, batch, outerResolver);
                var execSources = PushWhereIntoDeferredSources(begun, read, batch, nested: outerResolver is not null);
                execSources = BoundRowNumberBodies(execSources, read, batch);
                execSources = ReduceBodiesByJoinKeys(execSources, readJoins, read, batch, outerResolver);
                (execSources, var execJoins) = MaterializeAndJoin(execSources, readJoins, read, batch, outerResolver);
                var (windows, operandTypes, resultTypes) = shape.Body.ComputedWindows(shape.Windows, shape.OperandTypes, shape.ResultTypes);
                var projection = ReferenceEquals(batch.RowAddressProbe, self) ? [.. shape.Expressions, AddressOfWritten(shape.Sources, batch)] : shape.Expressions;
                return windows.Count > 0
                    ? ProjectWindowedRows(execSources, execJoins, projection, read, shape.ColumnNames, orderBy: [], distinct: false, top: default, offsetCount: null, fetchCount: null, windows, operandTypes, resultTypes, writesRows: false, batch, outerResolver)
                    : ProjectSqlRows(execSources, execJoins, projection, read, shape.ColumnNames, orderBy: [], distinct: false, top: default, offsetCount: null, fetchCount: null, batch, outerResolver);
            })
        {
            CarriesRowAddresses = shape.Body.CarriesRowAddresses,
            JoinedSources = shape.Body.JoinedSources,
            PredicatePushdown = more => BuildPushedWindows(shape, [.. templates, .. more]),
            PushdownReadsWholeRows = true,
        };
        self = pushed;
        if (shape.Windows is [{ Kind: WindowKind.RowNumber, Frame: null } numbering] && ProjectedWindowOrdinal(shape.Expressions, numbering) is >= 0 and var numbered)
        {
            var boundedShape = new RowNumberWindowShape(shape.Schema, shape.ColumnNames, shape.Sources, shape.Joins, shape.Expressions, excluders, numbering, numbered);
            pushed.RowNumberBoundPushdown = bounds => BuildBoundedRowNumberPlan(boundedShape, bounds);
        }
        return pushed;
    }

    // Per output ordinal, the plain column it projects where every window
    // partitions by that column bare; null when none qualifies.
    private static Expression?[]? PartitioningColumnProjections(List<Expression> expressions, FromSource[] sources, List<WindowExpression> windows)
    {
        Expression?[]? columns = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (UnwrapDirectRef(expressions[i]) is not { } projected || TryResolveSourceColumn(sources, projected.ReferencedName) is not { } column)
                continue;
            if (windows.TrueForAll(window => Array.Exists(window.PartitionBy, key => Peel(key) is Reference reference && TryResolveSourceColumn(sources, reference.ReferencedName) == column)))
                (columns ??= new Expression?[expressions.Count])[i] = projected;
        }
        return columns;
    }

    /// <summary>
    /// Per output ordinal, what an enclosing conjunct may filter a grouped body
    /// on: a plain column projection (identity or rename) of a column one of the
    /// body's grouping expressions reads bare, or a projection matching a
    /// grouping expression (<see cref="GroupingKey"/>) that reads a column and
    /// draws no per-call value — its value is fixed by the row, so a filter on
    /// it removes whole groups. Returns null when no ordinal qualifies.
    /// </summary>
    private static Expression?[]? GroupingColumnProjections(
        List<Expression> expressions, FromSource[] sources, FromClause fromClause)
    {
        Expression?[]? columns = null;
        HashSet<ShapeKey>? expressionKeys = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (UnwrapDirectRef(expressions[i]) is not { } projected)
            {
                var written = Peel(expressions[i]);
                if (written is not (Value or AggregateExpression or WindowExpression) && written.ReadsAnyColumn() && !VolatileProjection.DrawsPerCall(written))
                {
                    expressionKeys ??= GroupingExpressionKeys(sources, fromClause);
                    if (expressionKeys.Contains(GroupingKey(sources, written)))
                        (columns ??= new Expression?[expressions.Count])[i] = written;
                }
                continue;
            }
            var (source, column) = FindSourceColumn(sources, projected.ReferencedName);
            if (source < 0)
                continue;
            foreach (var grouping in fromClause.AllGroupingExpressions)
            {
                if (grouping is not Reference key || FindSourceColumn(sources, key.ReferencedName) != (source, column))
                    continue;
                columns ??= new Expression?[expressions.Count];
                columns[i] = projected;
                break;
            }
        }

        return columns;
    }

    /// <summary>The structural keys of a body's grouping expressions that aren't bare column references.</summary>
    private static HashSet<ShapeKey> GroupingExpressionKeys(FromSource[] sources, FromClause fromClause)
    {
        HashSet<ShapeKey> keys = [];
        foreach (var grouping in fromClause.AllGroupingExpressions)
        {
            if (Peel(grouping) is not (Reference or Value) and var expression)
                _ = keys.Add(GroupingKey(sources, expression));
        }
        return keys;
    }

    /// <summary>
    /// How many distinct partner keys a grouped body may be reduced to, and how
    /// many partner rows the reduction will read to find them. Past it the
    /// reduction declines silently and the body aggregates as before: a large
    /// key set neither narrows the body much nor stays cheap to carry, and the
    /// probe has to stay bounded because it reads the partner ahead of the join.
    /// </summary>
    private const int GroupedReductionKeyCap = 1024;

    /// <summary>
    /// Reduces a joined body to the join's own key set: for a
    /// still-deferred <b>GROUP BY</b> source equi-joined on one of its grouping columns,
    /// the partner side's distinct values of the joined column are collected and
    /// pushed below the body's grouping as a membership predicate. The body then
    /// aggregates the rows of the groups the join can actually use instead of
    /// every group in the table — real's semi-join reduction, which is why the
    /// WWI point join over a 663-group / 228k-row aggregate reads as a seek
    /// there and as a full aggregation here.
    /// A plain project-filter body is reduced likewise to the keys of a partner
    /// of at most <see cref="SeekOuterRowCap"/> rows, so that
    /// <c>FROM o LEFT JOIN (SELECT … FROM l WHERE tenant = 1) l ON l.o = o.id
    /// WHERE o.id = 5</c>, which is how EF Core writes an <c>Include</c> under
    /// a query filter, seeks one order's lines rather than read the tenant's.
    /// <para>
    /// <b>Legality.</b> The reduction is implied by the join rather than added
    /// to it: the equi-join <c>ON</c> stays exactly as written, and for every
    /// surviving tuple the body's key equals the partner's, so a body row whose
    /// key no partner row carries can match nothing. The partner may itself be
    /// narrowed here by the enclosing WHERE, which is sound for the same reason
    /// the narrowing pass is — those conjuncts stay residual over the whole
    /// result, so a partner row they exclude belongs to no surviving tuple.
    /// The body must not be <em>preserved</em> by an outer join
    /// (<see cref="BodyIsReducible"/>): dropping a row of a preserved side would
    /// drop a result row real returns, while dropping one from an inner or
    /// NULL-supplied side can only drop tuples the join or the WHERE discarded.
    /// </para>
    /// <para>
    /// Runs after <see cref="PushWhereIntoDeferredSources"/> (so a body already
    /// filtered on its own output takes the reduction on top of that) and before
    /// <see cref="MaterializeUncorrelatedDeferredSources"/> (so what materializes
    /// is the reduced body). Clones rather than mutates, per the shared-plan
    /// contract.
    /// </para>
    /// </summary>
    private static FromSource[] ReduceBodiesByJoinKeys(
        FromSource[] sources,
        JoinSpec[] joins,
        List<BooleanExpression> excluders,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        if (sources.Length < 2)
            return sources;

        List<BooleanExpression>? conjuncts = null;
        FromSource[]? rewritten = null;
        for (var i = 0; i < sources.Length; i++)
        {
            // A plain body a query run once per enclosing row reads is
            // materialized once for the statement, which costs less than
            // running it again for every run.
            if (sources[i].LateralPlan is not { PredicatePushdown: { } push } plan
                || !(plan.PushdownIsGrouped || (outerResolver is null && plan.ProjectsManyRows()))
                || !BodyIsReducible(joins, i))
            {
                continue;
            }

            conjuncts ??= CollectJoinAndWhereConjuncts(joins, excluders);
            foreach (var conjunct in conjuncts)
            {
                // Every equality to a partner read so reduces it, one after another.
                if (!TryExtractEquiEdge(conjunct, sources, out var edge)
                    || (edge.LeftSource != i && edge.RightSource != i))
                {
                    continue;
                }

                var bodyOnLeft = edge.LeftSource == i;
                var body = bodyOnLeft ? edge.LeftColumn : edge.RightColumn;
                var partner = bodyOnLeft ? edge.RightSource : edge.LeftSource;
                var partnerColumn = bodyOnLeft ? edge.RightColumn : edge.LeftColumn;
                if (!TryPromoteEquiKeyTypes(sources, body, partnerColumn, out var common)
                    || CollectPartnerKeys(rewritten ?? sources, partner, partnerColumn, common, excluders, batch, outerResolver, plan.PushdownIsGrouped ? GroupedReductionKeyCap : SeekOuterRowCap, out var read) is not { } keys)
                {
                    continue;
                }

                var (_, bodyOrdinal) = FindSourceColumn(sources, body.ReferencedName);
                var membership = new KeySetMembership(new ProjectionSlot(bodyOrdinal, sources[i].Columns[bodyOrdinal].Type), common, keys);
                // Real's join comes after the body's own filter.
                membership.WeighLast();
                if (push([membership]) is not { } reduced)
                    continue;
                rewritten ??= (FromSource[])sources.Clone();
                rewritten[i] = sources[i].WithPushedPlan(reduced);
                rewritten[partner] = read;
                JoinDiagnostics.Sink?.Add($"KeyReduction({sources[i].Qualifier},keys={keys.Length})");
                if (reduced.PredicatePushdown is not { } more)
                    break;
                push = more;
            }
        }

        return rewritten ?? sources;
    }

    /// <summary>
    /// Whether the source at <paramref name="index"/> may lose rows without the
    /// statement losing an output row it owes: true unless some outer join
    /// <em>preserves</em> that slot. A <c>LEFT</c> join preserves everything
    /// left of the source it attaches, a <c>RIGHT</c> join preserves the source
    /// it attaches, and <c>FULL</c> preserves both sides — a reduced body there
    /// would delete rows real returns. <c>APPLY</c> declines outright (its right
    /// side re-executes per outer row rather than reading a fixed rowset), as
    /// does a parenthesized join group, whose interior joins as a unit.
    /// </summary>
    private static bool BodyIsReducible(JoinSpec[] joins, int index)
    {
        for (var j = 0; j < joins.Length; j++)
        {
            if (joins[j].GroupCount != 1)
                return false;
            switch (joins[j].Kind)
            {
                case JoinKind.CrossApply or JoinKind.OuterApply or JoinKind.Full:
                    return false;
                case JoinKind.Left when index <= j:
                case JoinKind.Right when index == j + 1:
                    return false;
                default:
                    break;
            }
        }

        return true;
    }

    /// <summary>
    /// Every top-level conjunct that could pair two sources: the <c>ON</c>
    /// predicates plus the statement's own WHERE (which is where a comma-FROM
    /// writes its join predicate). An <c>ON</c> naming two sources sits at the
    /// join that attaches the later of them, so collecting them all is the same
    /// set the join graph offers, without the level bookkeeping.
    /// </summary>
    private static List<BooleanExpression> CollectJoinAndWhereConjuncts(
        JoinSpec[] joins, List<BooleanExpression> excluders)
    {
        List<BooleanExpression> conjuncts = [];
        foreach (var join in joins)
            join.OnPredicate?.CollectConjuncts(conjuncts);
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        return conjuncts;
    }

    /// <summary>
    /// The distinct non-NULL values a reduction's partner side carries in its
    /// joined column, coerced to the <c>=</c> operator's promotion target, or
    /// null when the partner isn't a cheap bounded read.
    /// <para>
    /// The partner is narrowed by the enclosing WHERE first (the same seek the
    /// narrowing pass would apply, and discarded afterwards — the pass runs on
    /// its own later), so a filtered partner offers the small key set that makes
    /// the reduction worth anything. It must be a re-enumerable rowset rather
    /// than another deferred body, must not carry <c>READPAST</c> (whose skip
    /// set is what the two reads would disagree about) or a lock plan whose
    /// footprint the extra read would change (a SERIALIZABLE fence, tx-scoped
    /// row locks), and must fit <paramref name="cap"/> rows. A
    /// NULL key is simply omitted: NULL never equi-joins, so no body row it
    /// would have kept can survive the join anyway.
    /// </para>
    /// <para>
    /// <paramref name="read"/> is the partner as it was read, for the join to
    /// take the very rows the keys are of: read again, one another session has
    /// since given another key would find the body without its matches.
    /// </para>
    /// </summary>
    private static SqlValue[]? CollectPartnerKeys(
        FromSource[] sources,
        int partnerIndex,
        Reference partnerColumn,
        SqlType common,
        List<BooleanExpression> excluders,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        int cap,
        out FromSource read)
    {
        var partner = read = sources[partnerIndex];
        if (partner.LateralPlan is not null || partner.IsPlaceholder)
            return null;
        if (partner is { BackingTable: { } locked, HeapPlan: { } planned }
            && batch.PlanForRead(locked, planned) is { SerializableRangeMode: not null } or { RowTxScoped: true } or { SkipBlockedRows: true })
        {
            return null;
        }

        var (_, ordinal) = FindSourceColumn(sources, partnerColumn.ReferencedName);
        if (ordinal < 0 || partner.Columns[ordinal] is { Computed: not null, IsPersisted: false } || partner.ReadsBeyondItsRow(ordinal))
            return null;
        if (partner.BackingTable is not null && excluders.Count > 0)
        {
            partner = MaybeApplyIndexSeek(
                [partner], NoJoins, excluders, batch, outerResolver, planSources: sources)[0];
        }

        var keys = new List<SqlValue>();
        var seen = new HashSet<SqlValue>();
        var rows = new List<byte[]>();
        foreach (var row in partner.UnchargedRowsFor(batch))
        {
            if (rows.Count == cap)
                return null;
            rows.Add(row);
            var value = DecodeOrCompute(partner, ordinal, row, batch);
            if (value.IsNull)
                continue;
            var coerced = value.CoerceTo(common);
            if (seen.Add(coerced))
                keys.Add(coerced);
        }

        // A write's target records its rows' addresses as the join reads them.
        if (sources[partnerIndex].HeapPlan is { WriteTargetAddresses: null })
        {
            read = SeekedSource(partner, rows, partner.SeekOrdinals, partner.Seeks, partner.SeekIsEquality)[0];
            read.ReadColumns = partner.ReadColumns;
            read.MaterializedRows = rows;
        }
        return [.. keys];
    }

    /// <summary>
    /// The column resolver a key-collecting decode never needs: a persisted or
    /// stored column decodes from its own bytes, and a non-persisted computed
    /// one — the only shape that would evaluate an expression over the row —
    /// declines the reduction before this can be reached.
    /// </summary>
    private static readonly Func<MultiPartName, SqlValue> ThrowOnColumnReference =
        static name => throw SimulatedSqlException.InvalidColumnName(name);

    /// <summary>
    /// A pushed <c>&lt;body column&gt; IN (&lt;the partner's keys&gt;)</c>: the
    /// join-key reduction's predicate. Written as a set rather than the
    /// equality family an <c>IN</c> list decomposes into so that a body the
    /// filter can't seek pays one hash lookup per row instead of one comparison
    /// per key per row — and it still <em>exposes</em> that family
    /// (<see cref="TryGetEqualityFamily"/>), which is what lets the index seek
    /// underneath the body probe once per key.
    /// <para>
    /// Membership is the <c>=</c> operator's own semantics: both sides are
    /// coerced to the key type, the promotion target
    /// <see cref="TryPromoteComparableKeyTypes"/> settled for the joined pair,
    /// and <see cref="SqlValue"/>'s equality is the collation-aware,
    /// trailing-space-folding comparison the operator performs — the same
    /// contract the equi-join hash buckets rest on. A NULL subject reads UNKNOWN
    /// (the set holds no NULL), so the predicate is NULL-rejecting like every
    /// other pushable shape.
    /// </para>
    /// </summary>
    private sealed class KeySetMembership(Expression subject, SqlType keyType, SqlValue[] keys) : BooleanExpression
    {
        private readonly HashSet<SqlValue> set = [.. keys];

        public override bool? Run(RuntimeContext runtime)
        {
            var value = subject.Run(runtime);
            return value.IsNull ? null : this.set.Contains(value.CoerceTo(keyType));
        }

        /// <summary>
        /// The same membership over a rebound subject — the counterpart of
        /// <see cref="BooleanExpression.TryRebindOperands"/> for a predicate
        /// whose values are already evaluated rather than operand expressions.
        /// </summary>
        internal KeySetMembership? TryRebind(Func<Expression, Expression?> rebind) =>
            rebind(subject) is { } rebound ? new KeySetMembership(rebound, keyType, keys) : null;

        internal override bool TryGetEqualityFamily([NotNullWhen(true)] out List<(Expression Left, Expression Right)>? pairs)
        {
            pairs = new List<(Expression Left, Expression Right)>(keys.Length);
            foreach (var key in keys)
                pairs.Add((subject, Value.NonLiteral(key)));
            return pairs.Count > 0;
        }

        internal override void VisitOperandExpressions(Action<Expression> visitor) => visitor(subject);

        internal override string DebugDisplay() => $"{subject.DebugDisplay()} IN (<{keys.Length} join keys>)";

        internal override void Describe(NodeShape shape)
        {
            _ = shape.Local(keyType).Local(keys.Length).Child(subject);
            foreach (var key in keys)
                _ = shape.Local(key);
        }
    }

    /// <summary>
    /// A template's stand-in for "the column this plan projects at
    /// <see cref="Ordinal"/>", carried from the query that wrote the conjunct to
    /// the body that will run it. Ordinals are the one thing the two agree on
    /// without sharing a name scope — which is what lets a template cross into a
    /// view body parsed later, and lets it keep crossing down a chain of them.
    /// Replaced by the body's own projection expression before the predicate is
    /// ever evaluated; reaching <see cref="Run"/> would mean a rebind escaped.
    /// </summary>
    private sealed class ProjectionSlot(int ordinal, SqlType? type) : Expression
    {
        public readonly int Ordinal = ordinal;

        /// <summary>The column's type in the query that wrote the conjunct, or null where the body's stands.</summary>
        public readonly SqlType? Type = type;

        public override SqlValue Run(RuntimeContext runtime) =>
            throw new NotSupportedException("A pushed-predicate projection slot must be rebound before it runs.");

        public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
            throw new NotSupportedException("A pushed-predicate projection slot must be rebound before it binds.");

        internal override string DebugDisplay() => $"<projection slot {this.Ordinal}>";

        internal override void Describe(NodeShape shape) => shape.Local(this.Ordinal);
    }

    /// <summary>
    /// Whether <paramref name="template"/> computes over a slot's column rather
    /// than comparing the column itself (see <see cref="SlotExpression"/>).
    /// </summary>
    private static bool ComputesOverSlots(BooleanExpression template)
    {
        var computes = false;
        template.Walk(ref computes, static (node, _, ref computes) =>
        {
            computes |= node is SlotExpression;
            return !computes;
        });
        return computes;
    }

    /// <summary>
    /// A template operand computing over the columns this plan projects — the
    /// <c>k % 1000</c> of <c>WHERE k % 1000 &lt;&gt; 3</c> — which real filters
    /// beneath a <c>DISTINCT</c>, a <c>UNION</c> or <c>UNION ALL</c> and a
    /// grouping as it does a plain column's conjunct, so <c>SELECT x FROM
    /// (SELECT DISTINCT k, 10 / (k % 1000 - 3) AS x FROM t) d WHERE k % 1000
    /// &lt;&gt; 3</c> answers there (probed 2026-10-17 against SQL Server 2025,
    /// alike under every plan, hint and index layout tried). The written
    /// expression runs over the body's row, each name it reads answered by the
    /// body's own expression for the column the name projects (<see cref="Bind"/>).
    /// </summary>
    /// <remarks>
    /// Only an expression that is NULL whenever a column it reads is NULL
    /// qualifies — columns, literals, arithmetic, unary minus, the conversions
    /// and the functions that answer NULL for a NULL argument — since the
    /// residual invariant rests on the rebuilt predicate reading UNKNOWN over a
    /// NULL-extended row, as the plain shapes do.
    /// </remarks>
    private sealed class SlotExpression : Expression
    {
        private readonly Expression written;
        private readonly MultiPartName[] names;
        private readonly int[] ordinals;
        private readonly SqlType[] columnTypes;
        private readonly SqlType type;

        /// <summary>The body's expressions each name reads, in <see cref="names"/>' order; null on a template.</summary>
        private readonly Expression[]? bound;

        private SlotExpression(Expression written, MultiPartName[] names, int[] ordinals, SqlType[] columnTypes, SqlType type, Expression[]? bound)
        {
            this.columnTypes = columnTypes;
            this.written = written;
            this.names = names;
            this.ordinals = ordinals;
            this.type = type;
            this.bound = bound;
        }

        /// <summary>
        /// The template of <paramref name="operand"/> for the source at
        /// <paramref name="index"/> of <paramref name="sources"/>: every name it
        /// reads one of that source's columns, every node one of the
        /// NULL-propagating kinds; null otherwise.
        /// </summary>
        public static SlotExpression? Of(Expression operand, FromSource[] sources, int index, BatchContext batch)
        {
            var state = (Sources: sources, Index: index, Names: new List<MultiPartName>(), Ordinals: new List<int>(), Qualifies: true);
            operand.Walk(ref state, static (node, shape, ref state) =>
            {
                switch (node)
                {
                    case Reference reference:
                        var (source, column) = FindSourceColumn(state.Sources, reference.ReferencedName);
                        if (source != state.Index)
                        {
                            state.Qualifies = false;
                        }
                        else if (IndexOfName(state.Names, reference.ReferencedName) < 0)
                        {
                            state.Names.Add(reference.ReferencedName);
                            state.Ordinals.Add(column);
                        }
                        return false;
                    case Value or Parenthesized or Expressions.Negate or Add or Subtract or Multiply or Divide or Modulus or Cast or ConvertExpression:
                    case AbsoluteValue or BitwiseNot or Ceiling or Floor or Sign or DateAdd or DateDiff or DatePart:
                    // ROUND(x, n, NULL) isn't NULL.
                    case Round when shape.ChildNodes is [_, _] or [_, _, null]:
                    case CharIndex or Left or LeftTrim or Length or Lower or Replace or Reverse or Right or RightTrim or Substring or Trim or Upper:
                        return state.Qualifies;
                    default:
                        state.Qualifies = false;
                        return false;
                }
            });
            if (!state.Qualifies || state.Names.Count == 0)
                return null;
            var columns = sources[index].Columns;
            var (names, ordinals) = (state.Names, state.Ordinals);
            SqlType type;
            try
            {
                type = operand.GetSqlType(batch, name => columns[ordinals[IndexOfName(names, name)]].Type);
            }
            catch (Exception e) when (e is SimulatedSqlException or NotSupportedException or ArgumentOutOfRangeException)
            {
                return null;
            }
            return new SlotExpression(operand, [.. names], [.. ordinals], [.. ordinals.Select(ordinal => columns[ordinal].Type)], type, bound: null);
        }

        private static int IndexOfName(List<MultiPartName> names, MultiPartName name)
        {
            for (var i = 0; i < names.Count; i++)
            {
                if (DeferredColumn.SameName(names[i], name))
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// This template over a body whose column at each ordinal
        /// <paramref name="slotColumn"/> answers; null when one of them doesn't.
        /// </summary>
        public SlotExpression? Bind(Func<int, SqlType?, Expression?> slotColumn)
        {
            var bound = new Expression[this.ordinals.Length];
            for (var i = 0; i < bound.Length; i++)
            {
                if (slotColumn(this.ordinals[i], this.columnTypes[i]) is not { } column)
                    return null;
                bound[i] = column;
            }
            return new SlotExpression(this.written, this.names, this.ordinals, this.columnTypes, this.type, bound);
        }

        public override SqlValue Run(RuntimeContext runtime)
        {
            if (this.bound is null)
                throw new NotSupportedException("A pushed-predicate projection slot must be rebound before it runs.");
            // Evaluated once per body row, so the resolver comes from a
            // per-thread pool of frames rather than a closure per call.
            var frame = idleFrames ?? new Frame();
            idleFrames = frame.NextIdle;
            (frame.Owner, frame.Runtime) = (this, runtime);
            try
            {
                return this.written.Run(new RuntimeContext(frame.Resolve, runtime.Batch));
            }
            finally
            {
                (frame.Owner, frame.Runtime) = (null, default);
                frame.NextIdle = idleFrames;
                idleFrames = frame;
            }
        }

        private SqlValue Read(MultiPartName name, RuntimeContext runtime)
        {
            for (var i = 0; i < this.names.Length; i++)
            {
                if (DeferredColumn.SameName(this.names[i], name))
                    return this.bound![i].Run(runtime);
            }
            throw new InvalidOperationException($"'{name}' in a pushed predicate has no binding.");
        }

        [ThreadStatic]
        private static Frame? idleFrames;

        /// <summary>One evaluation's state, read by its cached resolver.</summary>
        private sealed class Frame
        {
            public readonly Func<MultiPartName, SqlValue> Resolve;

            public SlotExpression? Owner;

            public RuntimeContext Runtime;

            public Frame? NextIdle;

            public Frame() => this.Resolve = name => this.Owner!.Read(name, this.Runtime);
        }

        public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => this.type;

        internal override string DebugDisplay() => $"<pushed {this.written.DebugDisplay()}>";

        // The written expression binds in the enclosing query's scope, so a
        // walk reaches only the body's expressions it reads through.
        internal override void Describe(NodeShape shape)
        {
            _ = shape.Local(this.written);
            foreach (var ordinal in this.ordinals)
                _ = shape.Local(ordinal);
            if (this.bound is { } columns)
                _ = shape.Children(columns);
        }
    }
}
