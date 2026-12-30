using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// The select-list columns a reading query never names, which a derived
// table's, view's, CTE's or inline function's body then leaves uncomputed.
partial class Selection
{
    /// <summary>
    /// The columns some reader of a view or inline function reference reads,
    /// handed to the body each time it is parsed for a run (see
    /// <see cref="AcceptDemand"/>); null when every column is read.
    /// </summary>
    internal bool[]? ReaderDemand;

    /// <summary>
    /// Whether this plan is a view or inline function reference, whose body
    /// takes <see cref="ReaderDemand"/> once it is parsed for a run.
    /// </summary>
    private bool takesReaderDemand;

    /// <summary>
    /// What a query built by <see cref="BuildSqlProjection"/> reads for each
    /// of its select-list columns, which <see cref="AcceptDemand"/> narrows to
    /// the columns its reader reads; null for every other plan.
    /// </summary>
    private ProjectionDemand? projectionDemand;

    /// <summary>
    /// The names this query reads that none of its own sources binds — an
    /// enclosing query's columns, among others — which an enclosing query
    /// counts as reads of its own sources; null when this plan's reach isn't
    /// known (<see cref="ReachOf"/>).
    /// </summary>
    private MultiPartName[]? freeNames;

    /// <summary>
    /// The deferred form of each select-list column of a plan whose body this
    /// partial records no demand for — a view reference's, taken from the body
    /// the reference bound (see <see cref="DeferringAs"/>), or a one-row
    /// <c>VALUES</c> list's (see <see cref="DeferringValues"/>); null for every
    /// other plan.
    /// </summary>
    private DeferredColumn?[]? offeredColumns;

    /// <summary>
    /// How many hidden columns trail this derived table's or view's body's
    /// own, each a column of one of its sources that a computed column reads
    /// and nothing projects (<see cref="AppendCarrierColumns"/>).
    /// </summary>
    internal int CarrierColumnCount;

    /// <summary>The name of a body's carried column <paramref name="index"/>, one no identifier can spell.</summary>
    internal static string CarrierName(int index) => CarrierNamePrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Whether <paramref name="name"/> names a carried column (see <see cref="CarrierName"/>).</summary>
    internal static bool IsCarrierName(string name) => name.StartsWith(CarrierNamePrefix, StringComparison.Ordinal);

    private const string CarrierNamePrefix = "\u0001carried";

    /// <summary>
    /// Appends to a derived table's or view's body's select list, as hidden
    /// trailing columns, the columns of its sources that a column its reader
    /// could evaluate itself reads without the body projecting them — the <c>s</c> of
    /// <c>CAST(s AS int) AS c</c> — so the reader evaluates the column where
    /// it reads it as real's merged projection does: <c>SELECT CASE WHEN k =
    /// 3 THEN 0 ELSE c END FROM (SELECT k, CAST(s AS int) AS c FROM t) d</c>
    /// answers over a row whose <c>s</c> isn't numeric (probed 2026-10-17
    /// against SQL Server 2025, alike under every plan, hint and index layout
    /// tried). Each stays uncomputed unless a reader evaluates such a column;
    /// returns how many it appended.
    /// </summary>
    private static int AppendCarrierColumns(FromSource[] sources, List<Expression> expressions)
    {
        var visible = expressions.Count;
        var projected = new List<(int Source, int Column)>(visible);
        foreach (var expression in expressions)
        {
            if (Unwrapped(expression) is Reference reference && TryBindSourceColumn(sources, reference.ReferencedName) is { Source: >= 0 } column)
                projected.Add(column);
        }
        void Carry((int Source, int Column) column)
        {
            if (projected.Contains(column) || sources[column.Source].Qualifier is not { } qualifier)
                return;
            projected.Add(column);
            expressions.Add(new Reference(qualifier, sources[column.Source].ColumnNames[column.Column]));
        }
        for (var i = 0; i < visible; i++)
        {
            var expression = DeferredColumn.Merged(Unwrapped(expressions[i]));
            // A source's column its reader evaluates reads what the source
            // carries, which this body carries on in turn.
            if (expression is Reference reference)
            {
                if (TryBindSourceColumn(sources, reference.ReferencedName) is { Source: >= 0 } plain
                    && sources[plain.Source] is { LateralPlan: not null, IsPlaceholder: false, ForPath: false, BrowseBody: null, MaterializeOnce: false } source
                    && ProjectionDemand.SourceTemplates(source) is { } offered && plain.Column < offered.Length && offered[plain.Column] is { } template)
                {
                    foreach (var dependency in template.Dependencies)
                        Carry((plain.Source, dependency));
                }
                continue;
            }
            if (!expression.ParallelSafe)
                continue;
            var names = new List<MultiPartName>();
            expression.VisitColumnReferences(names.Add);
            foreach (var name in names)
            {
                if (TryBindSourceColumn(sources, name) is { Source: >= 0 } column && !sources[column.Source].Columns[column.Column].IsHidden)
                    Carry(column);
            }
        }
        return expressions.Count - visible;
    }

    /// <summary>
    /// The one value a FROM-less, filterless single-column query yields as its
    /// one row — <c>(SELECT 10 / (t.k - 3))</c> — which real merges into the
    /// query holding it as a scalar subquery, so a column computing it is
    /// evaluated where its reader uses it as the expression itself is (probed
    /// 2026-10-17 against SQL Server 2025); null for every other plan.
    /// </summary>
    internal Expression? SingleRowValue;

    /// <summary>
    /// Per select-list column, the form a query reading this plan as a FROM
    /// source may evaluate the column in itself, where it reads it, rather than
    /// have this plan compute it per row (see <see cref="DeferredColumn"/>);
    /// null for a column this plan must compute, and null outright for a plan
    /// whose body isn't known here.
    /// </summary>
    internal DeferredColumn?[]? DeferrableColumns()
    {
        if (this.IsForClauseDocument)
            return null;
        if (this.projectionDemand is { } demand)
            return demand.Templates();
        if (this.UnionAllBranches is { } branches && !this.HasOrderBy && !this.HasTopOrOffsetOrFetch && this.offeredColumns is null)
            this.offeredColumns = this.UnionAllOffer(branches);
        return this.offeredColumns;
    }

    /// <summary>
    /// The columns a <c>UNION ALL</c> offers its reader: real pushes the
    /// reader's projection into every branch, so <c>SELECT CASE WHEN k = 3
    /// THEN 0 ELSE x END</c> over branches each projecting <c>10 / (k - 3) AS
    /// x</c> answers there (probed 2026-10-17 against SQL Server 2025, alike
    /// under every plan, hint and index layout tried). Each column is offered
    /// when every branch offers it alike (<see cref="DeferredColumn.SameAs"/>),
    /// the column and what it reads typed in every branch as the union types
    /// them, so one evaluation over any branch's row is that branch's own;
    /// a reader then hands every branch the same demand (see
    /// <see cref="AcceptDemand"/>). An empty array when none qualifies, which
    /// settles the question for the plan.
    /// </summary>
    private DeferredColumn?[] UnionAllOffer(Selection[] branches)
    {
        var offered = new DeferredColumn?[this.Schema.Length];
        var branchOffers = Array.ConvertAll(branches, static branch => branch.DeferrableColumns());
        for (var c = 0; c < offered.Length; c++)
        {
            if (branchOffers[0] is not { } firstOffer || c >= firstOffer.Length || firstOffer[c] is not { } first)
                continue;
            var alike = true;
            for (var b = 0; b < branches.Length && alike; b++)
            {
                alike = branches[b].Schema.Length == this.Schema.Length
                    && branchOffers[b] is { } offer && c < offer.Length && offer[c] is { } column && first.SameAs(column)
                    && branches[b].Schema[c] == this.Schema[c]
                    && Array.TrueForAll(first.Dependencies, dependency => branches[b].Schema[dependency] == this.Schema[dependency]);
            }
            if (alike)
                offered[c] = first;
        }
        return Array.Exists(offered, static column => column is not null) ? offered : [];
    }

    /// <summary>
    /// Leaves uncomputed each select-list column <paramref name="read"/> says
    /// no reader reads (null: every column is read), as real's optimizer never
    /// computes a column nothing above it reads: <c>SELECT COUNT(*) FROM
    /// (SELECT k, 10 / (k - 3) AS x FROM src) d</c> answers there (probed
    /// 2026-10-17 against SQL Server 2025). Answers whether the plan takes the
    /// demand at all; a plan that doesn't computes every column.
    /// </summary>
    internal bool AcceptDemand(bool[]? read)
    {
        // A chain of CTEs, each reading the last, hands its demand down the
        // whole chain.
        Expression.EnsureParseStack();
        if (this.projectionDemand is { } demand)
            return !this.IsForClauseDocument && demand.Apply(read);
        if (this.takesReaderDemand)
        {
            this.ReaderDemand = read;
            return read is not null;
        }
        // A UNION ALL hands each branch the demand, its own rows being theirs
        // unchanged; every other set operation compares whole rows.
        if (this.UnionAllBranches is { } branches && !this.HasOrderBy && !this.HasTopOrOffsetOrFetch)
        {
            var takes = false;
            foreach (var branch in branches)
                takes |= branch.AcceptDemand(read);
            return takes;
        }
        return false;
    }

    /// <summary>
    /// Has the query compute what its joins read though nothing reads what they
    /// add (<see cref="WithoutUnreadJoins"/>), for a reader that walks the
    /// joins itself: a cursor, whose keyset holds a row of each side and whose
    /// <c>WHERE CURRENT OF</c> may write it, and a write through a view.
    /// </summary>
    internal Selection KeepingJoins()
    {
        this.projectionDemand?.KeepJoins();
        return this;
    }

    /// <summary>
    /// Records what a FROM-less query reads — names only an enclosing or
    /// <c>APPLY</c>-left row can bind — and, when its select list is evaluated
    /// per run rather than settled while it parsed (<paramref name="prunable"/>),
    /// lets a reader leave the columns it never reads uncomputed:
    /// <c>CROSS APPLY (SELECT 10 / (t.k - 3) AS x) a</c> computes nothing when
    /// nothing reads <c>a.x</c> (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    private Selection NotingSynthesizedDemand(List<Expression> expressions, List<BooleanExpression> excluders, List<OrderBySpec> orderBy, bool prunable, bool yieldsOneRow)
    {
        if (yieldsOneRow && expressions is [var only])
            this.SingleRowValue = only is NamedExpression named ? named.Inner : only;
        var collector = new ProjectionDemand.Collector([], expressions.Count, [], []);
        for (var i = 0; i < expressions.Count; i++)
            collector.Walk(expressions[i], ProjectionDemand.Collector.ProjectionSlot(i));
        foreach (var excluder in excluders)
            collector.Walk(excluder, ProjectionDemand.Always);
        this.freeNames = collector.Unknown ? null : [.. collector.FreeNames];
        if (prunable)
        {
            var selfRead = new bool[expressions.Count];
            foreach (var term in orderBy)
            {
                if (term.IsOrdinal && term.Ordinal - 1 is >= 0 and var ordinal && ordinal < selfRead.Length)
                    selfRead[ordinal] = true;
            }
            this.projectionDemand = collector.Finish(this.Schema, this.ColumnNames, expressions, selfRead, readsWholeRow: orderBy.Exists(static term => !term.IsOrdinal), [], [], ownsStartupConstant: null, lateral: [], []);
        }
        return this;
    }

    /// <summary>
    /// Hands the sources of a joined <c>UPDATE</c> or <c>DELETE</c> what the
    /// statement reads of them — <paramref name="reads"/>, its ON predicates
    /// and whatever its sources reach — so a derived table, view or CTE it
    /// joins leaves the rest uncomputed, as the same body under a SELECT does.
    /// The target at <paramref name="targetIndex"/> is written through by
    /// position and computes everything. With <paramref name="dropsJoins"/> an
    /// outer join of a source nothing reads is left out, whatever its rows,
    /// since a row is written once however many of them it meets (probed
    /// 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal static void NoteMutationDemand(BatchContext batch, FromSource[] sources, JoinSpec[] joins, int targetIndex, List<ExpressionNode> reads, bool dropsJoins = false)
    {
        var droppable = dropsJoins ? DroppableSources(sources, joins, duplicatesMatter: false, batch, TypeResolverOver(sources, outerTypeResolver: null)) : null;
        for (var j = 0; j < droppable?.Length; j++)
        {
            if (droppable[j] == targetIndex)
                droppable[j] = -1;
        }
        var collector = new ProjectionDemand.Collector(sources, 0, [], [], droppable: droppable);
        if (targetIndex >= 0 && targetIndex < sources.Length)
            collector.Prunable[targetIndex] = false;
        foreach (var read in reads)
            collector.Walk(read, ProjectionDemand.Always);
        for (var j = 0; j < joins.Length; j++)
        {
            if (joins[j].OnPredicate is { } on)
                collector.Walk(on, collector.JoinSlot(j));
        }
        for (var s = 0; s < sources.Length; s++)
            collector.ReadReachOf(s, joins, droppable is not null && Array.IndexOf(droppable, s) is >= 0 and var adding ? collector.JoinSlot(adding) : ProjectionDemand.Always);
        _ = collector.Finish([], [], [], [], readsWholeRow: false, [], [], ownsStartupConstant: null, LateralSlots(sources, joins), joins).Apply(null);
    }

    /// <summary>
    /// Per column of the target at <paramref name="targetIndex"/> that a
    /// joined write reads its rows through (a view, CTE or derived table),
    /// whether the statement reads it — <paramref name="reads"/>, its ON
    /// predicates, what its other sources reach — so the body may leave the
    /// rest uncomputed; null when something reads what no walk sees.
    /// </summary>
    internal static bool[]? TargetColumnReads(FromSource[] sources, JoinSpec[] joins, int targetIndex, List<ExpressionNode> reads)
    {
        var state = (Sources: sources, Target: targetIndex, Read: new bool[sources[targetIndex].ColumnNames.Length], Known: true);
        static void Name(MultiPartName name, ref (FromSource[] Sources, int Target, bool[] Read, bool Known) state)
        {
            if (TryBindSourceColumn(state.Sources, name) is (var source, var column) && source == state.Target && column < state.Read.Length)
                state.Read[column] = true;
        }
        static void Reach(MultiPartName[]? names, ref (FromSource[] Sources, int Target, bool[] Read, bool Known) state)
        {
            if (names is null)
            {
                state.Known = false;
                return;
            }
            foreach (var name in names)
                Name(name, ref state);
        }
        var roots = new List<ExpressionNode>(reads);
        foreach (var join in joins)
        {
            if (join.OnPredicate is { } on)
                roots.Add(on);
        }
        for (var s = 0; s < sources.Length; s++)
        {
            if (s == targetIndex || sources[s] is not { LateralPlan: { } plan, IsPlaceholder: false, BackingView: null, BackingCatalogView: null } source)
                continue;
            if (source.InlineCall is var (_, arguments, _))
            {
                foreach (var argument in arguments)
                {
                    if (argument is not null)
                        roots.Add(argument);
                }
            }
            else
            {
                Reach(ReachOf(plan), ref state);
            }
        }
        foreach (var root in roots)
        {
            root.Walk(ref state, static (node, shape, ref state) =>
            {
                if (shape.Column is { } name)
                    Name(name, ref state);
                foreach (var local in shape.Locals)
                {
                    if (local is Selection subquery)
                        Reach(ReachOf(subquery), ref state);
                }
                return true;
            });
        }
        return state.Known ? state.Read : null;
    }

    /// <summary>
    /// Hands the sources of a <c>MERGE</c>'s joined <c>USING</c> clause the
    /// columns the statement reads of them — <paramref name="read"/>, over
    /// every source's columns in turn (null: all of them) — beside what its
    /// ON predicates and its sources reach.
    /// </summary>
    internal static void NoteMergeSourceDemand(FromSource[] sources, JoinSpec[] joins, bool[]? read)
    {
        var collector = new ProjectionDemand.Collector(sources, 0, [], []);
        var k = 0;
        for (var s = 0; s < sources.Length; s++)
        {
            for (var c = 0; c < sources[s].ColumnNames.Length; c++, k++)
            {
                if (collector.Prunable[s] && (read is null || read[k]))
                    collector.Reads.Add((ProjectionDemand.Always, s, c));
            }
        }
        foreach (var join in joins)
        {
            if (join.OnPredicate is { } on)
                collector.Walk(on, ProjectionDemand.Always);
        }
        for (var s = 0; s < sources.Length; s++)
            collector.ReadReachOf(s, joins, ProjectionDemand.Always);
        _ = collector.Finish([], [], [], [], readsWholeRow: false, [], [], ownsStartupConstant: null, LateralSlots(sources, joins), []).Apply(null);
    }

    /// <summary>
    /// The startup constants of the select-list columns this plan computes —
    /// <paramref name="constants"/> itself when it computes them all — each
    /// constant's column given by <paramref name="owners"/>.
    /// </summary>
    private List<Expression> ComputedColumnConstants(List<Expression> constants, List<int> owners)
    {
        if (constants.Count == 0 || this.projectionDemand is not { Narrowed: true } demand)
            return constants;
        var computed = new List<Expression>(constants.Count);
        for (var i = 0; i < constants.Count; i++)
        {
            if (!demand.IsUncomputed(owners[i]))
                computed.Add(constants[i]);
        }
        return computed;
    }

    /// <summary>
    /// The select list a cursor re-reads this plan's rows through:
    /// <paramref name="written"/>, the list as the query wrote it, unless a
    /// reader leaves some of its columns uncomputed.
    /// </summary>
    private Expression[] ComputedProjection(Expression[] written) =>
        this.projectionDemand is { Narrowed: true } demand ? demand.CurrentProjection : written;

    /// <summary>
    /// The windows this plan computes, with their operand and result types —
    /// the ones it was built with unless a reader leaves some unread.
    /// </summary>
    private (List<WindowExpression> Windows, SqlType[] OperandTypes, SqlType[] ResultTypes) ComputedWindows(List<WindowExpression> windows, SqlType[] operandTypes, SqlType[] resultTypes) =>
        this.projectionDemand?.LiveWindows ?? (windows, operandTypes, resultTypes);

    /// <summary>
    /// Marks this plan as a view or inline function reference, which carries
    /// <see cref="ReaderDemand"/> to each parse of its body.
    /// </summary>
    private Selection TakingReaderDemand(bool[]? demand)
    {
        this.takesReaderDemand = true;
        this.ReaderDemand = demand;
        return this;
    }

    /// <summary>
    /// Hands a view reference the deferred columns of <paramref name="body"/>,
    /// the view's body as the reference bound it — each run parses the same
    /// definition again, laying its columns out the same way.
    /// </summary>
    internal Selection DeferringAs(Selection? body)
    {
        if (body?.DeferrableColumns() is { } columns && columns.Length == this.Schema.Length)
            this.offeredColumns = columns;
        return this;
    }

    /// <summary>
    /// Offers a one-row <c>VALUES</c> list's cells to its reader, which merges
    /// the row into itself as it does a FROM-less <c>SELECT</c>: <c>CROSS
    /// APPLY (VALUES (t.k, 10 / (t.k - 3))) v(kk, x) WHERE kk &lt;&gt; 3</c>
    /// answers on real (probed 2026-10-17 against SQL Server 2025). A longer
    /// list is a constant scan computing every row, which offers none.
    /// </summary>
    private Selection DeferringValues(List<Expression[]> tuples)
    {
        if (tuples is not [var row])
            return this;
        DeferredColumn?[]? offered = null;
        for (var c = 0; c < row.Length && c < this.Schema.Length; c++)
        {
            if (DeferredColumn.Of(row[c], this.Schema[c], static _ => DeferredBinding.FreeName) is { } column)
                (offered ??= new DeferredColumn?[this.Schema.Length])[c] = column;
        }
        this.offeredColumns = offered;
        return this;
    }

    /// <summary>
    /// Per source, whether it is the right side of an <c>APPLY</c>, whose body
    /// reads the sources to its left.
    /// </summary>
    private static bool[] LateralSlots(FromSource[] sources, JoinSpec[] joins)
    {
        var lateral = new bool[sources.Length];
        for (var s = 1; s < sources.Length && s - 1 < joins.Length; s++)
            lateral[s] = joins[s - 1].Kind is JoinKind.CrossApply or JoinKind.OuterApply;
        return lateral;
    }

    /// <summary>
    /// <paramref name="name"/>'s column among <paramref name="sources"/>,
    /// whether or not its body computes it; null when none binds the name and
    /// <c>(-1, -1)</c> when it is ambiguous among them.
    /// </summary>
    internal static (int Source, int Column)? TryBindSourceColumn(FromSource[] sources, MultiPartName name)
    {
        try
        {
            var (source, column) = FindSourceColumn(sources, name, reads: false);
            return source < 0 ? null : (source, column);
        }
        catch (SimulatedSqlException)
        {
            return (-1, -1);
        }
    }

    /// <summary>
    /// The names <paramref name="plan"/> reads from outside its own sources,
    /// or null when its reach isn't known — a plan built by a path that
    /// records none (a rowset function, a multi-statement function), which
    /// may read anything an enclosing query has.
    /// </summary>
    internal static MultiPartName[]? ReachOf(Selection plan)
    {
        if (plan.freeNames is { } names)
            return names;
        if (plan.SetOperands is null)
            return null;
        // A set operation reaches what its branches do, read in order off a
        // stack of its own: a chain of thousands of UNION ALLs is a tree as
        // deep as it is long.
        List<MultiPartName> reach = [];
        Stack<Selection> pending = new([plan]);
        while (pending.TryPop(out var node))
        {
            if (node.freeNames is { } nodeNames)
            {
                reach.AddRange(nodeNames);
            }
            else if (node.SetOperands is var (left, right, _))
            {
                pending.Push(right);
                pending.Push(left);
            }
            else
            {
                return null;
            }
        }
        return [.. reach];
    }

    /// <summary>
    /// Records what each select-list column of the query just built reads, and
    /// hands its sources the columns the query reads of them — every select
    /// list column counted read until a reader of this query says otherwise.
    /// </summary>
    private static void NoteProjectionDemand(
        Selection selection,
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        FromClause fromClause,
        List<OrderBySpec> orderBy,
        List<AggregateExpression> aggregates,
        List<WindowExpression> windows,
        SqlType[] windowOperandTypes,
        SqlType[] windowResultTypes,
        bool distinct,
        Expression? topExpression,
        string[] outputColumnNames,
        List<int> startupConstantOwners,
        OneRowAggregate[]? oneRowAggregates,
        bool readsRowLocators,
        bool asksOnlyForARow,
        BatchContext batch,
        Func<MultiPartName, SqlType> resolveColumnType)
    {
        var grouped = aggregates.Count > 0 || fromClause.GroupingSets.Count > 0;
        asksOnlyForARow &= !selection.HasTopOrOffsetOrFetch && !grouped;
        var duplicatesMatter = !asksOnlyForARow && (windows.Count > 0 || !(grouped
            ? aggregates.TrueForAll(static aggregate => aggregate.Kind is AggregateKind.Min or AggregateKind.Max)
            : distinct));
        var droppable = readsRowLocators || fromClause.Match is not null ? null : DroppableSources(sources, joins, duplicatesMatter, batch, resolveColumnType);
        var collector = new ProjectionDemand.Collector(sources, expressions.Count, aggregates, windows, judgesCover: true, droppable);
        for (var i = 0; i < expressions.Count; i++)
            collector.Walk(expressions[i], ProjectionDemand.Collector.ProjectionSlot(i));
        foreach (var excluder in fromClause.Excluders)
            collector.Walk(excluder, ProjectionDemand.Always);
        for (var j = 0; j < joins.Length; j++)
        {
            if (joins[j].OnPredicate is { } on)
                collector.Walk(on, collector.JoinSlot(j));
        }
        foreach (var grouping in fromClause.AllGroupingExpressions)
            collector.Walk(grouping, ProjectionDemand.Always);
        foreach (var filter in fromClause.GroupByAllFilter ?? [])
            collector.Walk(filter, ProjectionDemand.Always);
        if (fromClause.Having is { } having)
            collector.Walk(having, ProjectionDemand.Always);
        foreach (var term in orderBy)
        {
            if (term.Expr is { } key)
                collector.Walk(key, ProjectionDemand.Always);
        }
        foreach (var limit in (ReadOnlySpan<Expression?>)[topExpression, fromClause.OffsetExpression, fromClause.FetchExpression])
        {
            if (limit is not null)
                collector.WalkFromOutside(limit);
        }
        // A MATCH reads its graph tables through hidden columns no walk names.
        if (fromClause.Match is not null)
            collector.ReadEverything(ProjectionDemand.Always);
        for (var s = 0; s < sources.Length; s++)
            collector.ReadReachOf(s, joins, droppable is not null && Array.IndexOf(droppable, s) is >= 0 and var adding ? collector.JoinSlot(adding) : ProjectionDemand.Always);
        collector.WalkUnreached();

        // The columns the query itself reads off its own select list: an
        // ORDER BY ordinal or alias, and every column a DISTINCT compares —
        // save one over a key, whose duplicates can't occur, so real drops it
        // and needs only the key. Under DISTINCT an ORDER BY term naming the
        // source column behind a projected one reads that projected column
        // too (ComputeOrderKeys), as an ORM aliasing every output positionally
        // writes it.
        var selfRead = new bool[expressions.Count];
        foreach (var term in orderBy)
        {
            if (term.IsOrdinal)
            {
                if (term.Ordinal - 1 is >= 0 and var ordinal && ordinal < selfRead.Length)
                    selfRead[ordinal] = true;
                continue;
            }
            term.Expr!.VisitColumnReferences(name =>
            {
                for (var j = 0; j < selfRead.Length; j++)
                {
                    if ((name.ImmediateQualifier is null && j < outputColumnNames.Length && name.LeafIs(outputColumnNames[j]))
                        || (distinct && (expressions[j] is NamedExpression named ? named.Inner : expressions[j]) is Reference projected
                            && SourceReferenceMatches(projected.ReferencedName, name)))
                    {
                        selfRead[j] = true;
                    }
                }
            });
        }
        var readsWholeRow = selection.Schema.Length != expressions.Count;
        if (distinct)
        {
            if (DeriveOutputKeys(sources, joins, fromClause, expressions, distinct: false, aggregates: false, batch, resolveColumnType) is [var key, ..])
            {
                foreach (var ordinal in key)
                    selfRead[ordinal] = true;
            }
            else
            {
                readsWholeRow = true;
            }
        }
        // A browse statement's or a graph identity's hidden trailing columns
        // are read by position, never by name; a carried one only by the
        // columns its reader evaluates.
        for (var i = Math.Max(0, expressions.Count - (selection.TrailingHiddenColumnCount - selection.CarrierColumnCount)); i < expressions.Count; i++)
            selfRead[i] = true;

        selection.freeNames = collector.Unknown ? null : [.. collector.FreeNames];
        // A column holding a constant real runs as its plan starts stays in
        // the body, where that constant runs whenever the column is computed.
        var ownsStartupConstant = new bool[expressions.Count];
        foreach (var owner in startupConstantOwners)
            ownsStartupConstant[owner] = true;
        selection.projectionDemand = collector.Finish(selection.Schema, outputColumnNames, expressions, selfRead, readsWholeRow, windowOperandTypes, windowResultTypes, ownsStartupConstant, LateralSlots(sources, joins), joins);
        selection.projectionDemand.GroupsBySets = fromClause.GroupingSetsWritten;
        selection.projectionDemand.OneRowAggregates = oneRowAggregates;
        selection.projectionDemand.FiltersNothing = fromClause.Excluders.Count == 0 && fromClause.Having is null
            && topExpression is null && fromClause.OffsetExpression is null && fromClause.FetchExpression is null
            && Array.TrueForAll(joins, static join => join.OnPredicate is null);
        // An EXISTS reads none of its select list, so a join only that reads goes.
        _ = selection.projectionDemand.Apply(asksOnlyForARow && droppable is not null ? new bool[expressions.Count] : null);
    }
}

/// <summary>
/// What each select-list column of one query reads of the query's sources,
/// aggregates and windows, so a reader that reads only some of the columns
/// lets the query leave the others — and whatever only they read — uncomputed.
/// </summary>
/// <remarks>
/// Reads are attributed to <em>slots</em>: <see cref="Always"/> for every
/// clause that runs whatever the select list holds (WHERE, ON, GROUP BY,
/// HAVING, ORDER BY), one per select-list column, one per window, one per
/// aggregate — a window or aggregate live while any slot holding it is — and
/// one per join the query may go without, live while its source is read. A
/// narrowed demand mutates the query's select list in place, a column no one
/// reads becoming a typed NULL; every path that runs the query — its own rows,
/// a pushed-down variant, a row-number bound — reads that same list, so all of
/// them leave it out.
/// </remarks>
internal sealed class ProjectionDemand
{
    public const int Always = 0;

    private readonly FromSource[] sources;
    private readonly bool[] prunable;
    private readonly bool[]? coverJudged;
    private readonly (int Slot, int Source, int Column)[] reads;
    private readonly List<Expression> projection;
    private readonly Expression[] written;
    private readonly Expression?[] uncomputed;
    private readonly SqlType[] schema;
    private readonly string[] columnNames;
    private readonly bool[] selfRead;
    private readonly bool readsWholeRow;
    private readonly List<AggregateExpression> aggregates;
    private readonly int[][] aggregateOwners;
    private readonly List<WindowExpression> windows;
    private readonly int[][] windowOwners;
    private readonly SqlType[] windowOperandTypes;
    private readonly SqlType[] windowResultTypes;
    private readonly bool[]? ownsStartupConstant;
    private readonly bool[] lateral;
    private readonly JoinSpec[] joins;
    private bool[]? nullFilled;
    private bool[]? lastRead;
    private bool keepsJoins;
    private readonly int[]? droppable;
    private DeferredColumn?[]? templates;

    /// <summary>
    /// Whether the query groups by a <c>ROLLUP</c>, <c>CUBE</c> or <c>GROUPING
    /// SETS</c>, whose reader takes each column as computed: one grouping
    /// column is NULL in a row where another it could be computed from isn't,
    /// or the reverse.
    /// </summary>
    public bool GroupsBySets;
    private bool templatesSettled;

    /// <summary>
    /// The query's aggregates when each of its groups holds one row, which a
    /// deferred column evaluates over its row (see <see cref="OneRowAggregate"/>);
    /// null otherwise.
    /// </summary>
    public OneRowAggregate[]? OneRowAggregates;

    /// <summary>
    /// Whether the query projects every row its sources produce — no
    /// <c>WHERE</c>, <c>ON</c>, <c>HAVING</c> or row limit — so a source
    /// column it reads only as a bare select-list column is evaluated for
    /// every row wherever it is evaluated.
    /// </summary>
    public bool FiltersNothing;

    /// <summary>
    /// The windows a reader reads, with their operand and result types, once
    /// <see cref="Apply"/> found some unread; null while every window is read.
    /// </summary>
    public (List<WindowExpression> Windows, SqlType[] OperandTypes, SqlType[] ResultTypes)? LiveWindows;

    /// <summary>Whether the last <see cref="Apply"/> left any column uncomputed.</summary>
    public bool Narrowed;

    private ProjectionDemand(Collector collector, SqlType[] schema, string[] columnNames, List<Expression> projection, bool[] selfRead, bool readsWholeRow, SqlType[] windowOperandTypes, SqlType[] windowResultTypes, bool[]? ownsStartupConstant, bool[] lateral, JoinSpec[] joins)
    {
        this.ownsStartupConstant = ownsStartupConstant;
        this.lateral = lateral;
        this.joins = joins;
        this.droppable = collector.Droppable;
        this.columnNames = columnNames;
        this.sources = collector.Sources;
        this.prunable = collector.Prunable;
        this.coverJudged = collector.CoverJudged;
        this.reads = [.. collector.Reads];
        this.projection = projection;
        this.written = [.. projection];
        this.uncomputed = new Expression?[projection.Count];
        this.schema = schema;
        this.selfRead = selfRead;
        this.readsWholeRow = readsWholeRow;
        this.aggregates = collector.Aggregates;
        this.aggregateOwners = Array.ConvertAll(collector.AggregateOwners, static owners => owners is { Count: > 0 } ? [.. owners] : new[] { Always });
        this.windows = collector.Windows;
        this.windowOwners = Array.ConvertAll(collector.WindowOwners, static owners => owners is { Count: > 0 } ? [.. owners] : new[] { Always });
        this.windowOperandTypes = windowOperandTypes;
        this.windowResultTypes = windowResultTypes;
    }

    /// <summary>The select list as the last <see cref="Apply"/> left it.</summary>
    public Expression[] CurrentProjection => [.. this.projection];

    /// <summary>Whether the select-list column at <paramref name="index"/> is left uncomputed.</summary>
    public bool IsUncomputed(int index) => !ReferenceEquals(this.projection[index], this.written[index]);

    /// <summary>Leaves out no join from here on, as <see cref="Selection.KeepingJoins"/> says.</summary>
    public void KeepJoins()
    {
        if (this.keepsJoins || this.droppable is null)
            return;
        this.keepsJoins = true;
        _ = this.Apply(this.lastRead);
    }

    /// <summary>
    /// Narrows the select list to the columns <paramref name="read"/> names
    /// (null: all of them) beside the ones the query reads itself, and hands
    /// each source what the live columns and clauses read of it. Answers
    /// whether any column is left uncomputed.
    /// </summary>
    public bool Apply(bool[]? read)
    {
        this.lastRead = read;
        var count = this.written.Length;
        var windowBase = 1 + count;
        var aggregateBase = windowBase + this.windows.Count;
        var joinBase = aggregateBase + this.aggregates.Count;
        var slotLive = new bool[joinBase + this.joins.Length];
        slotLive[Always] = true;
        var narrowed = false;
        for (var i = 0; i < count; i++)
        {
            var live = this.readsWholeRow || read is null || i >= read.Length || read[i] || this.selfRead[i];
            slotLive[1 + i] = live;
            narrowed |= !live;
            this.projection[i] = live ? this.written[i] : this.uncomputed[i] ??= new NamedExpression(new Value(SqlValue.Null(this.schema[i])), this.columnNames[i]);
        }
        var windowsUnread = false;
        for (var w = 0; w < this.windows.Count; w++)
        {
            slotLive[windowBase + w] = AnyLive(this.windowOwners[w], slotLive);
            windowsUnread |= !slotLive[windowBase + w];
        }
        this.LiveWindows = windowsUnread ? this.WindowsLiveIn(slotLive, windowBase) : null;
        for (var a = 0; a < this.aggregates.Count; a++)
        {
            var live = AnyLive(this.aggregateOwners[a], slotLive);
            slotLive[aggregateBase + a] = live;
            this.aggregates[a].ResultUnread = !live;
        }
        // From the last join to the first, since a later one's ON may be all
        // that reads an earlier one's source.
        Array.Fill(slotLive, true, joinBase, this.joins.Length);
        for (var j = this.joins.Length - 1; j >= 0 && this.droppable is { } sourceOf; j--)
        {
            if (sourceOf[j] < 0)
                continue;
            slotLive[joinBase + j] = this.keepsJoins || Array.Exists(this.reads, read => read.Source == sourceOf[j] && read.Slot != joinBase + j && slotLive[read.Slot]);
            this.joins[j].IsUnread = !slotLive[joinBase + j];
        }

        var masks = new bool[this.sources.Length][];
        for (var s = 0; s < this.sources.Length; s++)
        {
            if (this.coverJudged?[s] == true)
                masks[s] = new bool[this.sources[s].Columns.Length];
            if (!this.prunable[s])
                continue;
            var columns = this.sources[s].Columns;
            var mask = new bool[columns.Length];
            // A hidden column is read by position, save a carried one, which
            // only a deferred column reading it reads.
            for (var c = 0; c < columns.Length; c++)
                mask[c] = columns[c].IsHidden && !Selection.IsCarrierName(this.sources[s].ColumnNames[c]);
            masks[s] = mask;
        }
        foreach (var (slot, source, column) in this.reads)
        {
            if (!slotLive[slot] || masks[source] is not { } mask)
                continue;
            if (column < 0)
                Array.Fill(mask, true);
            else
                mask[column] = true;
        }
        for (var s = 0; s < this.sources.Length; s++)
        {
            if (masks[s] is not { } mask)
                continue;
            if (this.prunable[s])
                Hand(this.sources[s], mask, this.DeferredAt(s, mask, slotLive));
            else
                this.sources[s].ReadColumns = mask;
        }
        this.Narrowed = narrowed;
        return narrowed;
    }

    /// <summary>
    /// The columns of the source at <paramref name="slot"/> this query
    /// evaluates itself where it reads them (see <see cref="DeferredColumn"/>),
    /// moving each from <paramref name="mask"/> — the columns its body
    /// computes — to the columns it reads there instead; null when it defers
    /// none.
    /// </summary>
    private DeferredColumn?[]? DeferredAt(int slot, bool[] mask, bool[] slotLive)
    {
        if (SourceTemplates(this.sources[slot]) is not { } offered)
            return null;
        DeferredColumn?[]? deferred = null;
        for (var c = 0; c < mask.Length && c < offered.Length; c++)
        {
            if (mask[c] && offered[c] is { } template && !this.EvaluatesAlike(slot, c, template, slotLive)
                && template.BindAtReader(this.sources, slot, this.lateral.Length > slot && this.lateral[slot]) is { } bound)
            {
                (deferred ??= new DeferredColumn?[mask.Length])[c] = bound;
            }
        }
        DeferredColumn.ComputeDependenciesInstead(mask, deferred);
        if (deferred is not null && this.lateral.Length > slot && this.lateral[slot])
        {
            for (var s = 0; s < slot; s++)
                this.sources[s].WrittenPlace = s;
        }
        return deferred;
    }

    /// <summary>
    /// Whether evaluating column <paramref name="column"/> of the source at
    /// <paramref name="slot"/> here rather than in its body would change
    /// nothing but cost, where <paramref name="template"/> reads columns the
    /// body carries only for it: the query filters no row, and reads the
    /// column only as a bare select-list column, which every row computes. A
    /// column over the body's own columns is deferred regardless, since moving
    /// it costs nothing.
    /// </summary>
    private bool EvaluatesAlike(int slot, int column, DeferredColumn template, bool[] slotLive)
    {
        if (!this.FiltersNothing)
            return false;
        var names = this.sources[slot].ColumnNames;
        if (!Array.Exists(template.Dependencies, dependency => dependency < names.Length && Selection.IsCarrierName(names[dependency])))
            return false;
        foreach (var (readSlot, source, read) in this.reads)
        {
            if (source != slot || (read != column && read >= 0) || !slotLive[readSlot])
                continue;
            if (readSlot is Always || readSlot > this.written.Length || Unwrap(this.written[readSlot - 1]) is not Reference)
                return false;
        }
        return true;
    }

    /// <summary>The deferred columns the body behind <paramref name="source"/> offers.</summary>
    public static DeferredColumn?[]? SourceTemplates(FromSource source) =>
        source.Cte is { } binding ? binding.Plan?.DeferrableColumns() : source.LateralPlan?.DeferrableColumns();

    /// <summary>
    /// Per select-list column, the form a reader may evaluate it in itself
    /// (see <see cref="Selection.DeferrableColumns"/>): a column the query
    /// doesn't read itself, holding no constant real runs as its plan starts,
    /// whose expression reads only columns the query projects as they are —
    /// directly or through a source's own deferred column — or names from
    /// outside the query. Settled once, the first time a reader asks.
    /// </summary>
    public DeferredColumn?[]? Templates()
    {
        if (this.templatesSettled)
            return this.templates;
        var count = this.written.Length;
        DeferredColumn?[]? result = null;
        if (!this.readsWholeRow && !this.GroupsBySets)
        {
            var plain = new (int Source, int Column)?[count];
            for (var j = 0; j < count; j++)
            {
                if (Unwrap(this.written[j]) is Reference reference && Selection.TryBindSourceColumn(this.sources, reference.ReferencedName) is { Source: >= 0 } id)
                    plain[j] = id;
            }
            for (var i = 0; i < count; i++)
            {
                if (this.selfRead[i] || this.ownsStartupConstant?[i] == true)
                    continue;
                var template = plain[i] is var (source, column)
                    ? this.Lift(source, column, plain)
                    : DeferredColumn.Of(Unwrap(this.written[i]), this.schema[i], name => this.BindInBody(name, plain), this.OneRowAggregates);
                if (template is not null)
                    (result ??= new DeferredColumn?[count])[i] = template;
            }
        }
        this.templates = result;
        this.templatesSettled = true;
        return result;
    }

    private static Expression Unwrap(Expression expression) => expression is NamedExpression named ? named.Inner : expression;

    /// <summary>
    /// Where a deferred column of this query finds <paramref name="name"/>: a
    /// column of one of its sources, or — binding none of them — a name from
    /// outside the query, placed once a reader binds the column.
    /// </summary>
    private DeferredBinding? BindInBody(MultiPartName name, (int Source, int Column)?[] plain) =>
        Selection.TryBindSourceColumn(this.sources, name) switch
        {
            null => DeferredBinding.FreeName,
            (-1, _) => null,
            var (source, column) => this.BindSourceColumn(source, column, plain),
        };

    /// <summary>
    /// Where a deferred column of this query finds column
    /// <paramref name="column"/> of source <paramref name="source"/>: that
    /// source's own deferred column, lifted to this query's row, or the select
    /// list column projecting it as it is.
    /// </summary>
    private DeferredBinding? BindSourceColumn(int source, int column, (int Source, int Column)?[] plain)
    {
        if (this.prunable[source] && SourceTemplates(this.sources[source]) is { } offered && column < offered.Length && offered[column] is not null)
            return this.Lift(source, column, plain) is { } lifted ? DeferredBinding.NestedColumn(lifted) : null;
        for (var j = 0; j < plain.Length; j++)
        {
            if (plain[j] == (source, column))
                return DeferredBinding.OutputColumn(j);
        }
        return null;
    }

    /// <summary>
    /// Column <paramref name="column"/> of source <paramref name="source"/> as
    /// a deferred column of this query's own row; null when the source's body
    /// computes it, what it reads isn't projected here, or a join of this
    /// query's may fill the source with NULL, which the reader couldn't tell
    /// from a row of NULLs.
    /// </summary>
    private DeferredColumn? Lift(int source, int column, (int Source, int Column)?[] plain)
    {
        if (!this.prunable[source] || SourceTemplates(this.sources[source]) is not { } offered || column >= offered.Length || offered[column] is not { } template)
            return null;
        if ((this.nullFilled ??= Selection.NullFilledSources(this.sources, this.joins))[source] && !template.IsNullOfANullRow)
            return null;
        var lateral = this.lateral.Length > source && this.lateral[source];
        return template.Rebind((binding, name) => binding.Kind switch
        {
            DeferredBindingKind.Output => this.BindSourceColumn(source, binding.Column, plain),
            DeferredBindingKind.Free when lateral => Selection.TryBindSourceColumn(this.sources[..source], name) switch
            {
                null => DeferredBinding.FreeName,
                (-1, _) => null,
                var (left, leftColumn) => this.BindSourceColumn(left, leftColumn, plain),
            },
            DeferredBindingKind.Free => DeferredBinding.FreeName,
            _ => null,
        });
    }

    private (List<WindowExpression>, SqlType[], SqlType[]) WindowsLiveIn(bool[] slotLive, int windowBase)
    {
        var live = new List<WindowExpression>();
        var operands = new List<SqlType>();
        var results = new List<SqlType>();
        for (var w = 0; w < this.windows.Count; w++)
        {
            if (!slotLive[windowBase + w])
                continue;
            live.Add(this.windows[w]);
            operands.Add(this.windowOperandTypes[w]);
            results.Add(this.windowResultTypes[w]);
        }
        return (live, [.. operands], [.. results]);
    }

    private static bool AnyLive(int[] owners, bool[] slotLive)
    {
        foreach (var owner in owners)
        {
            if (slotLive[owner])
                return true;
        }
        return false;
    }

    /// <summary>
    /// Records on <paramref name="source"/> the columns its body computes for
    /// its reader and the ones the reader evaluates itself
    /// (<paramref name="deferred"/>), and hands its body the demand; a CTE's
    /// body is handed what every reference to it reads together (see
    /// <see cref="HandToCte"/>).
    /// </summary>
    private static void Hand(FromSource source, bool[] mask, DeferredColumn?[]? deferred)
    {
        source.ReadColumns = mask;
        source.DeferredColumns = deferred;
        var narrowed = Array.IndexOf(mask, false) >= 0;
        var takes = source.Cte is { } binding
            ? HandToCte(binding)
            : source.LateralPlan?.AcceptDemand(narrowed ? mask : null) == true;
        if (!(takes && narrowed))
        {
            source.UncomputedColumns = null;
            return;
        }
        // A deferred column is read, by its reader rather than the body.
        var uncomputed = new bool[mask.Length];
        for (var c = 0; c < mask.Length; c++)
            uncomputed[c] = !mask[c] && deferred?[c] is null;
        source.UncomputedColumns = uncomputed;
    }

    /// <summary>
    /// Hands a CTE's body the columns its references read together, once every
    /// one of them has said and only when nothing but those references reads
    /// it; answers whether the body took a narrowed demand.
    /// </summary>
    public static bool HandToCte(CteBinding binding)
    {
        if (!binding.TakesReaderDemand || binding.Plan is not { } plan)
            return false;
        bool[]? union = null;
        foreach (var reader in binding.Readers)
        {
            if (reader.ReadColumns is not { } readerColumns)
            {
                union = null;
                break;
            }
            union ??= new bool[readerColumns.Length];
            for (var c = 0; c < union.Length && c < readerColumns.Length; c++)
                union[c] |= readerColumns[c];
        }
        return plan.AcceptDemand(union) && union is not null;
    }

    /// <summary>The reads one query's clauses make, gathered as it finishes binding.</summary>
    internal sealed class Collector
    {
        public readonly FromSource[] Sources;

        public readonly bool[] Prunable;

        /// <summary>
        /// Per source, whether it is a base table a nonclustered index or key
        /// could seek, whose reads <see cref="Apply"/> hands it as
        /// <see cref="FromSource.ReadColumns"/> for a range seek to judge
        /// whether the index covers them; null when no source's are gathered.
        /// </summary>
        public readonly bool[]? CoverJudged;

        public readonly List<(int Slot, int Source, int Column)> Reads = [];

        public readonly List<MultiPartName> FreeNames = [];

        /// <summary>How many sources, from the first, the names being counted may be columns of; null for all.</summary>
        private int? visible;

        public readonly List<AggregateExpression> Aggregates;

        public readonly List<int>?[] AggregateOwners;

        public readonly List<WindowExpression> Windows;

        public readonly List<int>?[] WindowOwners;

        /// <summary>Whether the query reaches something whose reads can't be seen.</summary>
        public bool Unknown;

        /// <summary>Per join, the source the query may go without, or -1 (<see cref="Selection.DroppableSources"/>); null when none.</summary>
        public readonly int[]? Droppable;

        private readonly int projectionCount;

        public Collector(FromSource[] sources, int projectionCount, List<AggregateExpression> aggregates, List<WindowExpression> windows, bool judgesCover = false, int[]? droppable = null)
        {
            this.Droppable = droppable;
            this.Sources = sources;
            this.projectionCount = projectionCount;
            this.Aggregates = aggregates;
            this.AggregateOwners = new List<int>?[aggregates.Count];
            this.Windows = windows;
            this.WindowOwners = new List<int>?[windows.Count];
            this.Prunable = new bool[sources.Length];
            for (var s = 0; s < sources.Length; s++)
            {
                this.Prunable[s] = sources[s] is { LateralPlan: not null, IsPlaceholder: false, ForPath: false, BrowseBody: null, MaterializeOnce: false };
                if (judgesCover && sources[s] is { LateralPlan: null, BackingTable: { } table } && SeeksNonclustered(table))
                    (this.CoverJudged ??= new bool[sources.Length])[s] = true;
            }
        }

        private static bool SeeksNonclustered(HeapTable table)
        {
            foreach (var key in table.KeyConstraints)
            {
                if (!key.IsClustered)
                    return true;
            }
            foreach (var index in table.Indexes)
            {
                if (!index.IsClustered)
                    return true;
            }
            return false;
        }

        private bool Tracks(int source) => this.Prunable[source] || this.CoverJudged?[source] == true
            || (this.Droppable is { } droppable && Array.IndexOf(droppable, source) >= 0);

        /// <summary>The slot of join <paramref name="index"/>'s own reads: <see cref="Always"/>, unless the query may go without it.</summary>
        public int JoinSlot(int index) => this.Droppable is { } droppable && droppable[index] >= 0
            ? 1 + this.projectionCount + this.Windows.Count + this.Aggregates.Count + index
            : Always;

        public static int ProjectionSlot(int index) => 1 + index;

        private int WindowSlot(int index) => 1 + this.projectionCount + index;

        private int AggregateSlot(int index) => 1 + this.projectionCount + this.Windows.Count + index;

        public ProjectionDemand Finish(SqlType[] schema, string[] columnNames, List<Expression> projection, bool[] selfRead, bool readsWholeRow, SqlType[] windowOperandTypes, SqlType[] windowResultTypes, bool[]? ownsStartupConstant, bool[] lateral, JoinSpec[] joins) =>
            new(this, schema, columnNames, projection, selfRead, readsWholeRow, windowOperandTypes, windowResultTypes, ownsStartupConstant, lateral, joins);

        /// <summary>Counts every column of every source read by <paramref name="slot"/>.</summary>
        public void ReadEverything(int slot)
        {
            for (var s = 0; s < this.Sources.Length; s++)
            {
                if (this.Tracks(s))
                    this.Reads.Add((slot, s, -1));
            }
        }

        /// <summary>
        /// Counts <paramref name="name"/> as read by <paramref name="slot"/>:
        /// a column of one of the sources, or a name reaching past them.
        /// </summary>
        private void ReadName(MultiPartName name, int slot)
        {
            if (Selection.TryResolveSourceColumn(this.visible is { } seen ? this.Sources[..seen] : this.Sources, name) is not { } id)
            {
                this.FreeNames.Add(name);
                return;
            }
            if (this.Tracks(id.Source))
                this.Reads.Add((slot, id.Source, id.Column < this.Sources[id.Source].Columns.Length ? id.Column : -1));
        }

        /// <summary>
        /// Counts what a subquery, or a source's body, reads from outside
        /// itself as read by <paramref name="slot"/>; one whose reach isn't
        /// known reads everything.
        /// </summary>
        private void ReadReach(MultiPartName[]? names, int slot)
        {
            if (names is null)
            {
                this.Unknown = true;
                this.ReadEverything(slot);
                return;
            }
            foreach (var name in names)
                this.ReadName(name, slot);
        }

        /// <summary>
        /// Counts what the source at <paramref name="index"/> reads from outside
        /// itself — an <c>APPLY</c> body's correlation, a function's arguments,
        /// a derived table's reach into an enclosing query — as read whatever
        /// the select list holds, or while the join adding it stays
        /// (<paramref name="slot"/>). It sees the sources to its left as an
        /// <c>APPLY</c> alone, and never itself or one to its right: the
        /// <c>p</c> of <c>CROSS APPLY (VALUES (p)) v(p)</c> is a source's
        /// before it, though <c>v</c> has one too.
        /// </summary>
        public void ReadReachOf(int index, JoinSpec[] joins, int slot)
        {
            this.visible = index > 0 && index <= joins.Length && joins[index - 1].Kind is JoinKind.CrossApply or JoinKind.OuterApply ? index : 0;
            this.ReadReachOf(this.Sources[index], slot);
            this.visible = null;
        }

        /// <summary>Counts what a row limit reads, which sees no source of the query it limits.</summary>
        public void WalkFromOutside(Expression limit)
        {
            this.visible = 0;
            this.Walk(limit, Always);
            this.visible = null;
        }

        private void ReadReachOf(FromSource source, int slot)
        {
            if (source.LateralPlan is not { } plan || source.IsPlaceholder
                || source.BackingView is not null || source.BackingCatalogView is not null)
            {
                return;
            }
            if (source.InlineCall is var (_, arguments, _))
            {
                foreach (var argument in arguments)
                {
                    if (argument is not null)
                        this.Walk(argument, slot);
                }
                return;
            }
            this.ReadReach(Selection.ReachOf(plan), slot);
        }

        /// <summary>
        /// Counts as read whatever a window or aggregate no clause's walk
        /// reached reads — an aggregate a <c>PIVOT</c> builds for its spreading
        /// columns, or one written in a subquery that belongs to this query.
        /// </summary>
        public void WalkUnreached()
        {
            for (var w = 0; w < this.Windows.Count; w++)
            {
                if (this.WindowOwners[w] is null)
                    this.Walk(this.Windows[w], Always);
            }
            for (var a = 0; a < this.Aggregates.Count; a++)
            {
                if (this.AggregateOwners[a] is null)
                    this.Walk(this.Aggregates[a], Always);
            }
        }

        /// <summary>Counts every read in <paramref name="root"/> as <paramref name="slot"/>'s.</summary>
        public void Walk(ExpressionNode root, int slot)
        {
            var state = (Collector: this, Slot: slot);
            root.Walk(ref state, static (node, shape, ref state) =>
            {
                var collector = state.Collector;
                // A window or an aggregate is computed while any slot holding
                // it is live, so what it reads is its own slot's.
                var ownSlot = -1;
                switch (node)
                {
                    case WindowExpression window when IndexOf(collector.Windows, window) is >= 0 and var index:
                        (collector.WindowOwners[index] ??= []).Add(state.Slot);
                        ownSlot = collector.WindowSlot(index);
                        break;
                    case AggregateExpression aggregate when IndexOf(collector.Aggregates, aggregate) is >= 0 and var index:
                        (collector.AggregateOwners[index] ??= []).Add(state.Slot);
                        ownSlot = collector.AggregateSlot(index);
                        break;
                }
                if (ownSlot >= 0 && ownSlot != state.Slot)
                {
                    collector.WalkChildren(shape, ownSlot);
                    return false;
                }
                if (shape.Column is { } name)
                    collector.ReadName(name, state.Slot);
                foreach (var local in shape.Locals)
                {
                    if (local is Selection subquery)
                        collector.ReadReach(Selection.ReachOf(subquery), state.Slot);
                }
                return true;
            });
        }

        private static int IndexOf<T>(List<T> nodes, T node) where T : class
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                if (ReferenceEquals(nodes[i], node))
                    return i;
            }
            return -1;
        }

        private void WalkChildren(NodeShape shape, int slot)
        {
            if (shape.Column is { } name)
                this.ReadName(name, slot);
            foreach (var local in shape.Locals)
            {
                if (local is Selection subquery)
                    this.ReadReach(Selection.ReachOf(subquery), slot);
            }
            foreach (var child in shape.ChildNodes.ToArray())
            {
                if (child is not null)
                    this.Walk(child, slot);
            }
        }
    }
}
