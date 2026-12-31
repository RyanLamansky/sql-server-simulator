using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// When a variable-assigning SELECT assigns, against its DISTINCT and ORDER BY.
partial class Selection
{
    /// <summary>
    /// Settles which of a variable-assigning query's assignments are computed
    /// for every row with the variables as the statement found them and
    /// assigned from the last row alone (<see cref="AssignedAtEnd"/>); the rest
    /// run row by row in the query's order, each reading what the row before
    /// left. The terms of <paramref name="orderBy"/> that name an item by its
    /// place become the item's own expression, so that no row's order is read
    /// from what it assigned.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Real computes a sort's terms ahead of the sort, and with them, over one
    /// source, everything the query computes: <c>SELECT @s = @s + name FROM t
    /// ORDER BY LEN(name)</c> leaves the last row's name alone, where
    /// <c>ORDER BY name</c> joins every row's. A row limit has only a term's
    /// own expression computed ahead, <c>SELECT TOP 3 @s = @s + name … ORDER BY
    /// LEN(name)</c> joining three (probed 2026-12-31 against SQL Server 2025,
    /// some 120 queries).
    /// </para>
    /// <para>
    /// A term is computed unless it is a column, an aggregate, a window
    /// function or a subquery, the same for every row, or increases with one of
    /// those by constants alone, <c>x + 1</c> or <c>x * 2</c>, which real sorts
    /// by the column (<see cref="IsComputedTerm"/>).
    /// </para>
    /// </remarks>
    private static AssignmentExpression?[]? SettleAssignments(
        BatchContext batch, FromSource[] sources, JoinSpec[] joins, FromClause fromClause, List<Expression> expressions,
        List<OrderBySpec> orderBy, bool aggregates, bool limited, Func<MultiPartName, SqlType> resolveColumnType, ref bool distinct)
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

        var ahead = new HashSet<AssignmentExpression>(ReferenceEqualityComparer.Instance);
        var computes = false;
        for (var i = 0; i < orderBy.Count; i++)
        {
            var named = orderBy[i].IsOrdinal ? assignments[orderBy[i].Ordinal - 1] : null;
            var term = named?.Source ?? orderBy[i].Expr!;
            if (named is not null)
                orderBy[i] = OrderBySpec.FromExpression(term, orderBy[i].Descending);
            if (!IsComputedTerm(batch, sources, term, resolveColumnType))
                continue;
            computes = true;
            var key = GroupingKey(sources, Peel(term));
            foreach (var assignment in assignments)
            {
                if (ReferenceEquals(assignment, named) || key.Equals(GroupingKey(sources, Peel(assignment.Source))))
                    _ = ahead.Add(assignment);
            }
        }
        return !computes ? null
            : AtEnd(assignments, limited || sources is not [{ BackingCatalogView: null }] ? ahead.Contains : static _ => true);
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

    /// <summary>Whether real computes <paramref name="term"/> ahead of the sort it orders (see <see cref="SettleAssignments"/>).</summary>
    private static bool IsComputedTerm(BatchContext batch, FromSource[] sources, Expression term, Func<MultiPartName, SqlType> resolveColumnType)
    {
        while (true)
        {
            term = Peel(term);
            switch (term)
            {
                // A column a view's or derived table's body computes is
                // computed here, the two being one query to real.
                case Reference reference:
                    return sources is [{ LateralPlan.ComputedOutputs: { } computed }]
                        && FindSourceColumnOfAnyKind(sources, reference.ReferencedName) is (0, >= 0 and var column) && column < computed.Length && computed[column];
                case AggregateExpression or WindowExpression or ScalarSubqueryExpression:
                    return false;
                case TwoSidedExpression arithmetic when arithmetic.IncreasesWith() is { } operand:
                    term = operand;
                    continue;
                case Cast cast when cast.WidensInteger(batch, resolveColumnType) is { } operand:
                    term = operand;
                    continue;
                default:
                    var varies = false;
                    term.Walk(ref varies, static (node, shape, ref varies) =>
                        !(varies |= node is Reference or AggregateExpression or WindowExpression or NewId or NewSequentialId or CryptGenRandom or NextValueFor
                            || shape.Locals.Exists(static local => local is Selection)));
                    return varies;
            }
        }
    }
}
