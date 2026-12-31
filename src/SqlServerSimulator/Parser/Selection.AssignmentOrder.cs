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
    /// With a filter just beneath the sort, or no computed term, real chooses what it sorts by cost, and leaves values
    /// wider than the columns they read to the rows sorted
    /// (<see cref="WidensRows"/>): <c>… WHERE id > 0 ORDER BY LEN(name)</c>
    /// joins every name again. It never does where a term reads a variable or
    /// draws a <c>NEWID()</c>.
    /// </para>
    /// </remarks>
    private static AssignmentExpression?[]? SettleAssignments(
        BatchContext batch, FromSource[] sources, JoinSpec[] joins, FromClause fromClause, List<Expression> expressions,
        List<OrderBySpec> orderBy, bool aggregates, List<WindowExpression> windows, bool limited, Func<MultiPartName, SqlType> resolveColumnType, ref bool distinct)
    {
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
            if (Peel(term) is Reference reference && FindSourceColumnOfAnyKind(sources, reference.ReferencedName) is ( >= 0, >= 0) column)
                _ = ordered.Add(column);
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
        // A ranking function, or an aggregate assigned, has the query computed
        // ahead of any sort but its own.
        if (!hasComputedTerm && !(grouped
            ? sorting.Exists(term => IncreasingPart(batch, term.Expr!, resolveColumnType) is not Reference) && assignments.Exists(static assignment => ReadsAggregate(assignment.Source))
            : sorting.Count > 0 && windows.Exists(static window => window.Kind is WindowKind.RowNumber or WindowKind.Rank or WindowKind.DenseRank or WindowKind.NTile)
                && !SortsAsAWindow(batch, sources, windows, sorting, resolveColumnType)))
        {
            return null;
        }
        // A subquery over rows makes the query a join to real.
        var joined = sources is not [{ BackingCatalogView: null }] || expressions.Exists(ReadsRows) || orderBy.Exists(static term => ReadsRows(term.Expr!));
        var rowByRow = limited || joined
            || (!settlesFirst && (!hasComputedTerm || FiltersBeneath(sources, fromClause, grouped)) && WidensRows(sources, assignments));
        return AtEnd(assignments, rowByRow ? ahead.Contains : static _ => true);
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
    /// Whether <paramref name="assignments"/> come to more than the columns they
    /// read, as real estimates a row it sorts: a string two bytes and half its
    /// declared length, <c>MAX</c> 4,000, any other type what it is stored in,
    /// but that an assigned number, date or <c>uniqueidentifier</c> counts only
    /// from the 13 bytes of a <c>decimal(20)</c>. A function returning very
    /// long text (<c>REPLACE</c>, <c>FORMAT</c>, <c>JSON_VALUE</c> …), or a cast
    /// or <c>CONCAT</c> to <c>MAX</c>, keeps the value ahead of the sort whatever its width.
    /// </summary>
    private static bool WidensRows(FromSource[] sources, List<AssignmentExpression> assignments)
    {
        var assigned = 0;
        var state = (Sources: sources, Columns: new HashSet<(int Source, int Column)>(), ToMax: false, ReturnsLongText: false);
        foreach (var assignment in assignments)
        {
            var width = SortedWidth(assignment.DeclaredType, assignment.DeclaredMaxLength);
            state.ToMax = assignment.DeclaredMaxLength == SqlType.MaxLengthSentinel || SqlType.IsMaxLength(assignment.DeclaredType);
            if (assignment.DeclaredType.Category == SqlTypeCategory.String || width >= 13)
                assigned += width;
            assignment.Source.Walk(ref state, static (node, shape, ref state) =>
            {
                if (node is Reference reference && FindSourceColumnOfAnyKind(state.Sources, reference.ReferencedName) is ( >= 0, >= 0) column)
                    _ = state.Columns.Add(column);
                state.ReturnsLongText |= node is Replace or QuoteName or Format or Translate or StringEscape or JsonValue or Cast { ToMaxLength: true }
                    || (state.ToMax && node is StringConcat);
                return !state.ReturnsLongText;
            });
        }
        var read = 0;
        foreach (var (source, column) in state.Columns)
            read += SortedWidth(sources[source].Columns[column].Type, sources[source].Columns[column].MaxLength);
        return !state.ReturnsLongText && assigned > read;
    }

    // A derived source's string column has no length to go by, and counts for
    // little.
    private static int SortedWidth(SqlType type, int? maxLength)
    {
        var bytes = SqlType.IsMaxLength(type) || maxLength == SqlType.MaxLengthSentinel ? 8000
            : type.IsFixedLength ? type.FixedLength
            : (maxLength ?? 1) * (SqlType.IsNationalStringCategory(type) ? 2 : 1);
        return type.IsFixedLength ? bytes : 2 + (bytes / 2);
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
    private static bool Varies(Expression term)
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
