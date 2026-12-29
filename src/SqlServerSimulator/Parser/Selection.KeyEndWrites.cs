using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// A write that finds its row by the least or greatest value of the column it
// compares: DELETE q WHERE k = (SELECT MIN(k) FROM q), a queue's drain. Real
// takes the row from that one read, so reads it for update, and sessions
// draining one queue wait for each other there; with anything else asked of
// the row, or anything computed from the value, it reads the end shared and
// the row again (probed 2026-12-29 against SQL Server 2025, 27 forms).
internal sealed partial class Selection
{
    /// <summary>
    /// Whether <paramref name="predicate"/>, all a write of
    /// <paramref name="target"/> is asked, equates one of its columns with the
    /// <c>MIN</c> or <c>MAX</c> of that column over the table itself, a scalar
    /// subquery's or the only column of the derived source
    /// <paramref name="beside"/> it.
    /// </summary>
    internal static bool FindsByOwnKeyEnd(HeapTable target, string? qualifier, BooleanExpression? predicate, FromSource? beside = null)
    {
        if (predicate is null || !predicate.TryGetEqualityOperands(out var left, out var right))
            return false;
        var source = BuildBaseTableSeekSource(target, qualifier);
        return IsEndOf(left, right) || IsEndOf(right, left);

        bool IsEndOf(Expression column, Expression value) =>
            TryIdentifyIndexableColumn(source, column, out var ordinal)
            && value switch
            {
                ScalarSubqueryExpression subquery => ReadsEnd(subquery.Inner, target, ordinal),
                Reference { ReferencedName: var name } => beside is { LateralPlan: { } body } && name.Count > 1 && beside.IsNamedBy(name)
                    && beside.ColumnNames.Length == 1 && beside.IsColumn(0, name.Leaf) && ReadsEnd(body, target, ordinal),
                _ => false,
            };
    }

    /// <summary><see cref="FindsByOwnKeyEnd"/> for a joined write, whose one other source is the derived one and whose join has the comparison.</summary>
    internal static bool JoinFindsByOwnKeyEnd(HeapTable target, FromSource[] sources, int targetIndex, JoinSpec[] joins, BooleanExpression? where) =>
        sources.Length == 2 && joins is [{ Kind: JoinKind.Inner or JoinKind.Cross } join] && (join.OnPredicate is null || where is null)
            && FindsByOwnKeyEnd(target, sources[targetIndex].Qualifier, join.OnPredicate ?? where, sources[1 - targetIndex]);

    private static bool ReadsEnd(Selection plan, HeapTable table, int ordinal) =>
        plan is { BranchFromSources: [{ LateralPlan: null } only], ProjectionExpressions: [var projection] }
        && (projection is NamedExpression named ? named.Inner : projection) is AggregateExpression { Kind: AggregateKind.Min or AggregateKind.Max, Operand: { } operand }
        && ReferenceEquals(only.BackingTable, table)
        && TryIdentifyIndexableColumn(only, operand, out var read) && read == ordinal
        && LeadsSomeKeyOrIndex(table, ordinal);
}
