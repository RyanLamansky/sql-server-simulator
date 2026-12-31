using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// When a variable-assigning SELECT assigns, against its DISTINCT and ORDER BY.
partial class Selection
{
    /// <summary>
    /// Settles which of a variable-assigning query's assignments are computed
    /// for every row with the variables as the statement found them and
    /// assigned once every row is in (<see cref="AssignedAtEnd"/>), where the
    /// last row's values stand; the rest run row by row in the query's order,
    /// each reading what the row before left. The terms of
    /// <paramref name="orderBy"/> that name an item by its place become the
    /// item's own expression, so that no row's order is read from what it
    /// assigned.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Real computes a sort's terms ahead of the sort, and with them, over one
    /// source, everything the query computes: <c>SELECT @s = @s + name FROM t
    /// ORDER BY LEN(name)</c> leaves the last row's name alone, where
    /// <c>ORDER BY name</c> joins every row's. A row limit has only a term's
    /// own expression computed ahead, <c>SELECT TOP 3 @s = @s + name … ORDER BY
    /// LEN(name)</c> joining three (probed 2026-12-31 against SQL Server 2025,
    /// some 500 queries).
    /// </para>
    /// <para>
    /// A term is computed unless it is a column, an aggregate, a window
    /// function or a subquery, the same for every row, or increases with one of
    /// those by constants alone, <c>x + 1</c> or <c>x * 2</c>, which real sorts
    /// by the column (<see cref="IsComputedTerm"/>). A ranking function has the
    /// query computed ahead of any sort but its own, and an aggregate assigned
    /// ahead of a sort by another. Terms behind columns that
    /// tell every row apart order nothing, so aren't computed.
    /// </para>
    /// <para>
    /// With a filter just beneath the sort real weighs what it would carry
    /// through it, and leaves values wider than what they are made of to the
    /// rows sorted (<see cref="WidensRows"/>): <c>… WHERE id > 0 ORDER BY
    /// LEN(name)</c> joins every name again. The same weighing has a narrow
    /// one computed ahead of a sort by plain columns, <c>SELECT @n = @n + v …
    /// WHERE v > 0 ORDER BY name</c>, where there is one
    /// (<see cref="AssigningSort"/>). It never leaves them where a term reads
    /// a variable or draws a <c>NEWID()</c>.
    /// </para>
    /// </remarks>
    private static AssignmentExpression?[]? SettleAssignments(
        BatchContext batch, FromSource[] sources, JoinSpec[] joins, FromClause fromClause, List<Expression> expressions,
        List<OrderBySpec> orderBy, bool aggregates, List<WindowExpression> windows, bool limited, Func<MultiPartName, SqlType> resolveColumnType, ref bool distinct, out AssigningSort? sortDecides)
    {
        sortDecides = null;
        var assignments = expressions.ConvertAll(static expression => (AssignmentExpression)expression);
        if (distinct)
        {
            var values = assignments.ConvertAll(static assignment => assignment.Source);
            if (DeriveOutputKeys(sources, joins, fromClause, values, distinct: false, aggregates, batch, resolveColumnType) is null)
                return AtEnd(assignments, static _ => true);
            // Real drops a DISTINCT over rows that are distinct already.
            distinct = false;
        }

        var written = orderBy.ToArray();
        for (var i = 0; i < written.Length; i++)
        {
            if (written[i].IsOrdinal)
                orderBy[i] = OrderBySpec.FromExpression(assignments[written[i].Ordinal - 1].Source, written[i].Descending);
        }

        var ahead = new HashSet<AssignmentExpression>(ReferenceEqualityComparer.Instance);
        var (hasComputedTerm, settlesFirst) = (false, false);
        var sorting = new List<OrderBySpec>();
        var grouped = aggregates || fromClause.GroupingSets.Count > 0;
        var ordered = new HashSet<(int Source, int Column)>();
        for (var i = 0; i < orderBy.Count && !TellsRowsApart(sources, fromClause, grouped, ordered); i++)
        {
            var term = orderBy[i].Expr!;
            if (Varies(term))
                sorting.Add(orderBy[i]);
            // A group is told apart by what increases with its key too.
            if ((grouped ? IncreasingPart(batch, term, resolveColumnType) : Peel(term)) is Reference reference
                && FindSourceColumnOfAnyKind(sources, reference.ReferencedName) is ( >= 0, >= 0) column)
            {
                _ = ordered.Add(column);
            }
            if (!IsComputedTerm(batch, sources, term, resolveColumnType))
                continue;
            hasComputedTerm = true;
            term.Walk(ref settlesFirst, static (node, _, ref reads) => !(reads |= node is VariableReference or NewId or NewSequentialId));
            var key = GroupingKey(sources, Peel(term));
            foreach (var assignment in assignments)
            {
                if (key.Equals(GroupingKey(sources, Peel(assignment.Source))))
                    _ = ahead.Add(assignment);
            }
        }
        // A subquery over rows makes the query a join to real.
        var joined = sources is not [{ BackingCatalogView: null }] || expressions.Exists(ReadsRows) || orderBy.Exists(static term => ReadsRows(term.Expr!));
        var filters = FiltersBeneath(sources, fromClause, grouped);
        if (!hasComputedTerm)
        {
            if (limited || joined || sorting.Count == 0)
                return null;
            var ranks = windows.Exists(static window => window.Kind is WindowKind.RowNumber or WindowKind.Rank or WindowKind.DenseRank or WindowKind.NTile);
            var weighs = grouped
                ? (filters || assignments.Exists(static assignment => ReadsAggregate(assignment.Source)))
                    && sorting.Exists(term => IncreasingPart(batch, term.Expr!, resolveColumnType) is not Reference)
                : ranks ? !SortsAsAWindow(batch, sources, windows, sorting, resolveColumnType)
                : filters && windows.Count == 0;
            if (!weighs || WidensRows(batch, sources, assignments, sorting, resolveColumnType))
                return null;
            if (grouped || ranks)
                return AtEnd(assignments, static _ => true);
            // Whether there is anything to sort is known as the statement runs.
            sortDecides = new(sources[0], sorting.ConvertAll(term => (IncreasingPart(batch, term.Expr!, resolveColumnType), term.Descending)), fromClause.Excluders, [.. assignments]);
            return null;
        }
        var rowByRow = limited || joined || (!settlesFirst && filters && WidensRows(batch, sources, assignments, sorting, resolveColumnType));
        return AtEnd(assignments, rowByRow ? ahead.Contains : static _ => true);
    }

    /// <summary>
    /// A filtered assigning query sorted by plain columns, whose assignments
    /// are made from the last row alone if real sorts the rows, which how many
    /// there are and which index gives their order decide as it runs.
    /// </summary>
    internal sealed class AssigningSort
    {
        public readonly AssignmentExpression[] Assignments;

        // The table the sorted columns come from, null where no index can give
        // their order; the source that tells which columns are read, null
        // through a view; and the columns, less those an equality leaves one
        // value, which an index may lead with.
        private readonly HeapTable? table;
        private readonly FromSource? source;
        private readonly List<int> ordinals = [];
        private readonly List<bool> descending = [];
        private readonly List<int> pinned = [];

        public AssigningSort(FromSource source, List<(Expression Term, bool Descending)> terms, List<BooleanExpression> filters, AssignmentExpression[] assignments)
        {
            this.Assignments = assignments;
            var columns = terms.ConvertAll(static term => term.Term as Reference);
            var throughView = false;
            while (source.LateralPlan is { } plan)
            {
                if ((plan.SeekShape ?? source.BodySeekShape) is not { PassesRowsOn: true, Sources: [var beneath], Joins: [] } body)
                    return;
                throughView |= plan.SeekShape is null;
                for (var i = 0; i < columns.Count; i++)
                {
                    if (columns[i] is not { } outer || FindSourceColumnOfAnyKind([source], outer.ReferencedName) is not (0, >= 0 and var column)
                        || column >= body.Projections.Length || body.Projections[column] is not { } projected || Peel(projected) is not Reference read)
                    {
                        return;
                    }
                    columns[i] = read;
                }
                (source, filters) = (beneath, body.Filters);
            }
            if (source.BackingTable is null)
                return;
            var conjuncts = new List<BooleanExpression>();
            foreach (var filter in filters)
                filter.CollectConjuncts(conjuncts);
            this.pinned.AddRange(CollectSingleValuePins(source, conjuncts).Keys);
            for (var i = 0; i < columns.Count; i++)
            {
                if (columns[i] is not { } read || !TryIdentifyIndexableColumn(source, read, out var ordinal))
                    return;
                if (this.pinned.Contains(ordinal))
                    continue;
                this.ordinals.Add(ordinal);
                this.descending.Add(terms[i].Descending);
            }
            (this.table, this.source) = (source.BackingTable, throughView ? null : source);
        }

        /// <summary>
        /// Whether real sorts the rows and weighs what to sort: not over a heap
        /// without an index, and not where an index gives the order (probed
        /// 2026-12-31 against SQL Server 2025).
        /// </summary>
        public bool Sorts()
        {
            if (this.table is null)
                return true;
            if ((this.table.KeyConstraints.IsEmpty && this.table.Indexes.IsEmpty) || this.ordinals.Count == 0 || InOrder([], []))
                return false;
            foreach (var ordinal in this.pinned)
            {
                if (InOrder([ordinal], [false]) || InOrder([ordinal], [true]))
                    return false;
            }
            return true;

            bool InOrder(int[] leading, bool[] leadingDescending) =>
                IndexInOrder(this.table, this.source?.ReadColumns, [.. leading, .. this.ordinals], [.. leadingDescending, .. this.descending], this.table.Heap.RowCount).Direction != 0;
        }
    }

    /// <summary>The assignments <paramref name="batch"/>'s statement makes from the last row alone (<see cref="AssignedAtEnd"/>), once it is known whether the rows are sorted.</summary>
    internal AssignmentExpression?[]? AssignmentsAtEnd(BatchContext batch)
    {
        if (this.AssignedAtEnd is { } settled)
            return settled;
        if (this.SortDecidesAssignments is not { } sort || !sort.Sorts())
            return null;
        batch.CurrentStatement.AssignsAtEnd = true;
        return sort.Assignments;
    }

    /// <summary>Whether <paramref name="orderBy"/> sorts by a window function or by what one of <paramref name="windows"/> is ordered by, whose own sort then serves.</summary>
    private static bool SortsAsAWindow(BatchContext batch, FromSource[] sources, List<WindowExpression> windows, List<OrderBySpec> orderBy, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (Peel(orderBy[0].Expr!) is WindowExpression)
            return true;
        foreach (var window in windows)
        {
            if (window.PartitionBy.Length != 0 || window.OrderBy.Length < orderBy.Count)
                continue;
            var same = true;
            for (var i = 0; i < orderBy.Count && same; i++)
            {
                same = window.OrderBy[i] is { Expr: { } expression } own && own.Descending == orderBy[i].Descending
                    && GroupingKey(sources, Peel(expression)).Equals(GroupingKey(sources, IncreasingPart(batch, orderBy[i].Expr!, resolveColumnType)));
            }
            if (same)
                return true;
        }
        return false;
    }

    // Whether the columns ordered by so far hold a key of the rows sorted.
    private static bool TellsRowsApart(FromSource[] sources, FromClause fromClause, bool grouped, HashSet<(int Source, int Column)> ordered)
    {
        if (ordered.Count == 0)
            return false;
        if (grouped)
        {
            return fromClause is { GroupingSets: [{ Length: > 0 } groupingSet], GroupingSetsWritten: false, GroupByAll: false }
                && Array.TrueForAll(groupingSet, expression => Peel(expression) is Reference reference && ordered.Contains(FindSourceColumnOfAnyKind(sources, reference.ReferencedName)));
        }
        return sources is [var source] && SourceKeys(source).Any(key => Array.TrueForAll(key, column => ordered.Contains((0, column))));
    }

    /// <summary>
    /// Whether rows are filtered just beneath the sort: by a <c>HAVING</c> on an
    /// aggregate, by the <c>WHERE</c> of an ungrouped query, or by its one
    /// source's body or that body's row limit (<see cref="FiltersRows"/>). A
    /// condition real drops while compiling filters nothing.
    /// </summary>
    private static bool FiltersBeneath(FromSource[] sources, FromClause fromClause, bool grouped)
    {
        if (grouped)
        {
            var aggregated = false;
            fromClause.Having?.Walk(ref aggregated, static (node, _, ref found) => !(found |= node is AggregateExpression));
            return aggregated;
        }
        foreach (var predicate in fromClause.Excluders)
        {
            if (predicate is BooleanExpression.IsNullExpression { TestsNotNull: Reference tested }
                && FindSourceColumnOfAnyKind(sources, tested.ReferencedName) is ( >= 0 and var source, >= 0 and var column) && !sources[source].Columns[column].Nullable)
            {
                continue;
            }
            var reads = false;
            predicate.Walk(ref reads, static (node, shape, ref found) => !(found |= node is Reference or VariableReference || shape.Locals.Exists(static local => local is Selection)));
            if (reads)
                return true;
        }
        return sources is [{ LateralPlan.FiltersRows: true }];
    }

    /// <summary>
    /// Whether <paramref name="assignments"/> come to more bytes than what they
    /// are made of, which real then carries through the sort instead: each part
    /// that reads no assigned variable, at the width of its own type (so
    /// <c>LEFT(b, 2)</c> is 3 and <c>REPLACE(s, 'x', 'y')</c> 4,002, whatever
    /// column it reads), a number in the type the arithmetic beside it converts
    /// it to, and nothing for what <paramref name="sorting"/> carries anyway.
    /// Drawn from what some 400 queries assigned (probed 2026-12-31 against SQL
    /// Server 2025).
    /// </summary>
    private static bool WidensRows(
        BatchContext batch, FromSource[] sources, List<AssignmentExpression> assignments, List<OrderBySpec> sorting, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var assigned = 0;
        var parts = new SortedParts(batch, sources, assignments, sorting, resolveColumnType);
        foreach (var assignment in assignments)
        {
            assigned += SortedWidth(assignment.DeclaredType, assignment.DeclaredMaxLength);
            parts.Add(assignment.Source, convertedTo: null);
        }
        return assigned > parts.Width;
    }

    /// <summary>The parts of a query's assignments a sort would carry for them, each once (<see cref="WidensRows"/>).</summary>
    private sealed class SortedParts
    {
        private readonly BatchContext batch;
        private readonly FromSource[] sources;
        private readonly Func<MultiPartName, SqlType> resolveColumnType;
        private readonly HashSet<string> assigned = new(BatchContext.VariableNameComparer);
        private readonly HashSet<ShapeKey> carried = [];

        public int Width;

        public SortedParts(BatchContext batch, FromSource[] sources, List<AssignmentExpression> assignments, List<OrderBySpec> sorting, Func<MultiPartName, SqlType> resolveColumnType)
        {
            (this.batch, this.sources, this.resolveColumnType) = (batch, sources, resolveColumnType);
            foreach (var assignment in assignments)
                _ = this.assigned.Add(assignment.VariableName);
            foreach (var term in sorting)
                _ = this.carried.Add(GroupingKey(sources, Peel(term.Expr!)));
        }

        public void Add(ExpressionNode node, int? convertedTo)
        {
            if (node is Expression expression)
                node = Peel(expression);
            if (!Varies(node))
                return;
            var state = (Assigned: this.assigned, Reads: false);
            node.Walk(ref state, static (node, _, ref state) => !(state.Reads |= node is VariableReference variable && state.Assigned.Contains(variable.VariableName)));
            if (!state.Reads && node is Expression part)
            {
                if (!this.IsCarried(part) && this.carried.Add(GroupingKey(this.sources, part)))
                {
                    this.Width += convertedTo ?? SortedWidth(part.GetSqlType(this.batch, this.resolveColumnType),
                        part is Reference reference && FindSourceColumnOfAnyKind(this.sources, reference.ReferencedName) is ( >= 0 and var source, >= 0 and var column)
                            ? this.sources[source].Columns[column].MaxLength : null);
                }
                return;
            }
            var shape = new NodeShape();
            node.Describe(shape);
            var types = node is TwoSidedExpression or StringConcat
                ? shape.ChildNodes.ConvertAll(child => ((Expression)child!).GetSqlType(this.batch, this.resolveColumnType))
                : null;
            for (var i = 0; i < shape.ChildNodes.Count; i++)
            {
                if (shape.ChildNodes[i] is { } child)
                {
                    this.Add(child, node switch
                    {
                        TwoSidedExpression => ConvertedWidth(types![i], types[1 - i]),
                        // CONCAT to MAX makes each argument one.
                        StringConcat when types!.Exists(SqlType.IsMaxLength) => MaxWidth,
                        DateAdd when i == 0 => 8,
                        _ => null,
                    });
                }
            }
        }

        // Whether every column a part reads is one the sort carries anyway.
        private bool IsCarried(Expression part)
        {
            var state = (this.sources, this.carried, Apart: false);
            part.Walk(ref state, static (node, shape, ref state) =>
                !(state.Apart |= node is AggregateExpression or WindowExpression || shape.Locals.Exists(static local => local is Selection)
                    || (node is Reference reference && !state.carried.Contains(GroupingKey(state.sources, reference)))));
            return !state.Apart;
        }

        // What arithmetic makes of a number beside one of another type, null
        // where it takes it as it is.
        private static int? ConvertedWidth(SqlType type, SqlType other) => (type.Category, other.Category) switch
        {
            (SqlTypeCategory.Integer, SqlTypeCategory.Integer) when other.FixedLength > type.FixedLength => other.FixedLength,
            (SqlTypeCategory.Integer, SqlTypeCategory.Decimal) => type.FixedLength > 2 ? 9 : 5,
            (SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money, SqlTypeCategory.Approximate) => other.FixedLength,
            (SqlTypeCategory.Integer, SqlTypeCategory.Money) => other.FixedLength,
            (SqlTypeCategory.Money, SqlTypeCategory.Decimal) => 9,
            _ => null,
        };
    }

    // What real reckons a MAX value to take in a row it sorts.
    private const int MaxWidth = 4037;

    /// <summary>What a value of <paramref name="type"/> is reckoned to take in a row real sorts: one of variable length two bytes and half of what it may hold.</summary>
    private static int SortedWidth(SqlType type, int? maxLength)
    {
        if (type.IsFixedLength)
            return type.FixedLength;
        if (SqlType.IsMaxLength(type) || maxLength == SqlType.MaxLengthSentinel)
            return MaxWidth;
        var characters = Cast.DeclaredLength(type) ?? maxLength ?? 8000;
        return 2 + (Math.Min(SqlType.IsNationalStringCategory(type) ? characters * 2 : characters, 8000) / 2);
    }

    /// <summary>Whether <paramref name="expressions"/> assign row by row in the order <paramref name="orderBy"/> puts the rows, so they are to run once the rows are sorted.</summary>
    private static bool AssignsInOrder(List<Expression> expressions, List<OrderBySpec> orderBy) =>
        orderBy.Count > 0 && expressions.Exists(static expression => expression is AssignmentExpression { OnlyComputes: false });

    /// <summary><see cref="ComputedOutputs"/> of a nested query projecting <paramref name="expressions"/> from <paramref name="sources"/>.</summary>
    private static bool[]? ComputedOutputsOf(BatchContext batch, FromSource[] sources, List<Expression> expressions, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (sources is not [{ BackingCatalogView: null }])
            return null;
        bool[]? computed = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (IsComputedTerm(batch, sources, expressions[i], resolveColumnType))
                (computed ??= new bool[expressions.Count])[i] = true;
        }
        return computed;
    }

    private static AssignmentExpression?[]? AtEnd(List<AssignmentExpression> assignments, Predicate<AssignmentExpression> computedAhead)
    {
        var atEnd = new AssignmentExpression?[assignments.Count];
        var any = false;
        for (var i = 0; i < atEnd.Length; i++)
        {
            if (!computedAhead(assignments[i]))
                continue;
            assignments[i].OnlyComputes = any = true;
            atEnd[i] = assignments[i];
        }
        return any ? atEnd : null;
    }

    // What a term increases with, itself where it isn't arithmetic by constants.
    private static Expression IncreasingPart(BatchContext batch, Expression term, Func<MultiPartName, SqlType> resolveColumnType)
    {
        while (true)
        {
            term = Peel(term);
            if (((term as TwoSidedExpression)?.IncreasesWith() ?? (term as Cast)?.WidensInteger(batch, resolveColumnType)) is not { } operand)
                return term;
            term = operand;
        }
    }

    private static bool ReadsAggregate(Expression expression)
    {
        var found = false;
        expression.Walk(ref found, static (node, _, ref found) => !(found |= node is AggregateExpression));
        return found;
    }

    /// <summary>Whether <paramref name="term"/> may differ from row to row.</summary>
    private static bool Varies(ExpressionNode term)
    {
        var varies = false;
        term.Walk(ref varies, static (node, shape, ref varies) =>
            !(varies |= node is Reference or AggregateExpression or WindowExpression or NewId or NewSequentialId or CryptGenRandom or NextValueFor
                || shape.Locals.Exists(static local => local is Selection { BranchFromSources: not [] })));
        return varies;
    }

    private static bool ReadsRows(Expression expression)
    {
        var found = false;
        expression.Walk(ref found, static (_, shape, ref found) => !(found |= shape.Locals.Exists(static local => local is Selection { BranchFromSources: not [] })));
        return found;
    }

    /// <summary>Whether real computes <paramref name="term"/> ahead of the sort it orders (see <see cref="SettleAssignments"/>).</summary>
    private static bool IsComputedTerm(BatchContext batch, FromSource[] sources, Expression term, Func<MultiPartName, SqlType> resolveColumnType) =>
        IncreasingPart(batch, term, resolveColumnType) switch
        {
            // A column a view's or derived table's body computes is computed
            // here, the two being one query to real.
            Reference reference => sources is [{ LateralPlan.ComputedOutputs: { } computed }]
                && FindSourceColumnOfAnyKind(sources, reference.ReferencedName) is (0, >= 0 and var column) && column < computed.Length && computed[column],
            AggregateExpression or WindowExpression or ScalarSubqueryExpression => false,
            var computed => Varies(computed),
        };
}
