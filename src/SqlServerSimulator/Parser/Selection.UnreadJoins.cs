using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// The joins real's optimizer leaves out of a plan: one that can neither add a
// row nor take one away, whose columns nothing reads, so its table isn't read
// and none of its locks is asked for.
partial class Selection
{
    /// <summary>Whether this query answers exactly one row whatever it reads: a scalar aggregate, or a FROM-less row of constants.</summary>
    internal bool YieldsOneRow;

    /// <summary>
    /// Whether this query answers at most one row for each enclosing row:
    /// <see cref="YieldsOneRow"/>, a literal <c>TOP 1</c>, or a table's unique
    /// key pinned by constants and an enclosing row's columns.
    /// </summary>
    internal bool YieldsOneRowAtMost;

    /// <summary>
    /// Per join, the source it could go without when no other part of the
    /// query reads that source, or -1; null when no join could: a <c>LEFT
    /// JOIN</c> whose <c>ON</c> pins a unique key of its right side, an
    /// <c>OUTER APPLY</c> of at most one row, a <c>CROSS JOIN</c> or
    /// <c>CROSS APPLY</c> of exactly one, or any <c>LEFT JOIN</c> or <c>OUTER
    /// APPLY</c> at all where the query tells no duplicate row from another
    /// (without <paramref name="duplicatesMatter"/>) — a <c>DISTINCT</c>, a
    /// grouping with no aggregate but <c>MIN</c> and <c>MAX</c>, a joined
    /// write. A <c>TABLOCK</c> or <c>TABLOCKX</c> hint keeps its table in,
    /// no other hint does (each probed 2026-12-30 against SQL Server 2025, by
    /// what a query waits for beside a writer).
    /// </summary>
    private static int[]? DroppableSources(FromSource[] sources, JoinSpec[] joins, bool duplicatesMatter, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (joins.Length == 0 || sources.Length != joins.Length + 1 || ContainsJoinGroup(joins))
            return null;
        int[]? droppable = null;
        for (var j = 0; j < joins.Length; j++)
        {
            // A RIGHT JOIN is the mirrored LEFT where one source is all its left side holds.
            var target = joins[j].Kind == JoinKind.Right && j == 0 ? 0 : j + 1;
            var source = sources[target];
            var goes = CanGoUnread(source) && joins[j].Kind switch
            {
                JoinKind.Left => !duplicatesMatter || source.LateralPlan?.YieldsOneRowAtMost == true || PinsSourceKey(joins[j].OnPredicate, source, batch, resolveColumnType),
                JoinKind.Right when j == 0 => !duplicatesMatter || PinsSourceKey(joins[j].OnPredicate, source, batch, resolveColumnType),
                JoinKind.OuterApply => !duplicatesMatter || source.LateralPlan?.YieldsOneRowAtMost == true,
                JoinKind.Cross or JoinKind.CrossApply => source.LateralPlan?.YieldsOneRow == true,
                _ => false,
            };
            if (!goes)
                continue;
            if (droppable is null)
                Array.Fill(droppable = new int[joins.Length], -1);
            droppable[j] = target;
        }
        return droppable;
    }

    /// <summary>
    /// Whether <paramref name="source"/> is one whose reading nothing but its
    /// rows would show: a table read as it stands, a view, a CTE or a derived
    /// table — not a table's history, a function's rows or a catalog view.
    /// </summary>
    private static bool CanGoUnread(FromSource source) =>
        source is { IsPlaceholder: false, ForPath: false, BackingCatalogView: null, CalledFunction: null, RemoteTable: null, WrittenHints: not { TabLock: true }, OptionHints: not { TabLock: true }, ReferenceLockHints.TabLock: false }
        && (source.LateralPlan is not null || source is { BackingTable: not null, HeapPlan: not null });

    /// <summary>
    /// Whether <paramref name="on"/> equates each column of a unique key of
    /// <paramref name="source"/> with a value read elsewhere, as the key is
    /// indexed (<see cref="ComparesAsKeyed"/>), so a row meets one of it at
    /// most.
    /// </summary>
    private static bool PinsSourceKey(BooleanExpression? on, FromSource source, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (on is null)
            return false;
        var conjuncts = new List<BooleanExpression>();
        on.CollectConjuncts(conjuncts);
        FromSource[] only = [source];
        var pinned = new HashSet<int>();
        foreach (var conjunct in conjuncts)
        {
            if (!conjunct.TryGetEqualityOperands(out var left, out var right))
                continue;
            if (ColumnOf(only, left) is (0, var leftColumn and >= 0) && !Reads(right) && ComparesAsKeyed(source.Columns[leftColumn].Type, right, batch, resolveColumnType))
                _ = pinned.Add(leftColumn);
            else if (ColumnOf(only, right) is (0, var rightColumn and >= 0) && !Reads(left) && ComparesAsKeyed(source.Columns[rightColumn].Type, left, batch, resolveColumnType))
                _ = pinned.Add(rightColumn);
        }
        if (pinned.Count == 0)
            return false;
        foreach (var key in SourceKeys(source))
        {
            if (Array.TrueForAll(key, pinned.Contains))
                return true;
        }
        return false;

        bool Reads(Expression expression)
        {
            var reads = false;
            expression.Walk((node, shape) =>
            {
                reads |= shape.Column is { } name && FindSourceColumnOfAnyKind(only, name) is not (-1, -1);
                foreach (var local in shape.Locals)
                    reads |= local is Selection;
                return !reads;
            });
            return reads;
        }
    }

    /// <summary>
    /// <paramref name="sources"/> and <paramref name="joins"/> without the ones
    /// nothing reads (<see cref="JoinSpec.IsUnread"/>), as every run of a plan
    /// reads them. A cursor keeps its tables (<paramref name="keepsTables"/>),
    /// which a <c>WHERE CURRENT OF</c> may write, and goes without the bodies,
    /// whose columns the plan leaves uncomputed.
    /// </summary>
    private static (FromSource[] Sources, JoinSpec[] Joins) WithoutUnreadJoins(FromSource[] sources, JoinSpec[] joins, bool keepsTables = false)
    {
        if (!Array.Exists(joins, static join => join.IsUnread))
            return (sources, joins);
        var keptSources = new List<FromSource>(sources.Length) { sources[0] };
        var keptJoins = new List<JoinSpec>(joins.Length);
        for (var j = 0; j < joins.Length; j++)
        {
            if (!joins[j].IsUnread || (keepsTables && sources[joins[j].Kind == JoinKind.Right ? 0 : j + 1].LateralPlan is null))
            {
                keptSources.Add(sources[j + 1]);
                keptJoins.Add(joins[j]);
            }
            else if (joins[j].Kind == JoinKind.Right)
            {
                keptSources[0] = sources[1];
            }
        }
        return ([.. keptSources], [.. keptJoins]);
    }
}
