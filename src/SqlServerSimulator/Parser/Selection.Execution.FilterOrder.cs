using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// Puts the <c>&lt;&gt;</c> tests of a table real seeks where real
    /// evaluates them: it reads <c>y &lt;&gt; 5</c> as the ranges <c>y &lt; 5 OR
    /// y &gt; 5</c> there, which costs what an OR does and no longer comes ahead
    /// of a division. So <c>WHERE id = 7 AND y &lt;&gt; 0 AND x / y &gt; 1</c>
    /// raises Msg 8134 over a row whose <c>y</c> is 0, where the same tests
    /// answer without the <c>id</c>, and <c>y &gt; 0</c> guards the division in
    /// either (probed 2026-12-26 against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// Real settles its seeks while compiling, so this reads the filter rather
    /// than what the execution comes to seek (<see cref="SoughtSources"/>).
    /// </remarks>
    /// <param name="sources">The query's sources.</param>
    /// <param name="joins">The joins between them.</param>
    /// <param name="excluders">The query's filter, whose elements this replaces.</param>
    /// <param name="binding">Whether the query is being bound, so that its inner joins' ON is to be ordered too; a plan that runs shares them.</param>
    private static void OrderForSeeks(FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> excluders, bool binding)
    {
        if (!excluders.Exists(static excluder => excluder.SeekReorders) && !(binding && Array.Exists(joins, static join => join is { Kind: JoinKind.Inner, OnPredicate.SeekReorders: true })))
            return;
        if (SoughtSources(sources, joins, excluders) is not { } sought)
            return;
        for (var i = 0; i < excluders.Count; i++)
            excluders[i] = excluders[i].OrderedForSeek(ReadsSought);
        if (!binding)
            return;
        foreach (var join in joins)
        {
            if (join.Kind == JoinKind.Inner)
                join.OnPredicate = join.OnPredicate?.OrderedForSeek(ReadsSought);
        }

        bool ReadsSought(BooleanExpression test)
        {
            var reads = true;
            test.VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
            {
                var source = FindSourceColumnOfAnyKind(sources, name).SourceIndex;
                reads &= source < 0 || sought[source];
            }));
            return reads;
        }
    }

    /// <summary><see cref="OrderForSeeks"/> for the WHERE of a write of <paramref name="table"/> alone.</summary>
    internal static BooleanExpression OrderedForSeeks(BooleanExpression where, HeapTable table)
    {
        if (!where.SeekReorders)
            return where;
        var conjuncts = new List<BooleanExpression>();
        where.CollectConjuncts(conjuncts);
        return IsSought([BuildBaseTableSeekSource(table, table.Name)], 0, table, conjuncts, sought: null) ? where.OrderedForSeek(static _ => true) : where;
    }

    /// <summary>
    /// Which sources the filters pin to a part of an index real seeks, or null
    /// for none: the first column of the clustered index, or every column of a
    /// unique one, equated with a constant, a column of an enclosing query or
    /// one of a source itself sought; or the clustered index's first column kept
    /// between two constants.
    /// </summary>
    /// <remarks>
    /// A range open at one end doesn't count: real scans for it once it takes
    /// in nearly every row, which only the rows tell. Nor does an index that
    /// isn't unique, which real seeks where it covers the read or expects few
    /// rows of it.
    /// </remarks>
    private static bool[]? SoughtSources(FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> excluders)
    {
        var conjuncts = new List<BooleanExpression>();
        foreach (var join in joins)
        {
            if (join.Kind == JoinKind.Inner)
                join.OnPredicate?.CollectConjuncts(conjuncts);
        }
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);

        bool[]? sought = null;
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 0; i < sources.Length; i++)
            {
                if (sources[i] is { BackingTable: { } table, LateralPlan: null } && sought?[i] != true && IsSought(sources, i, table, conjuncts, sought))
                {
                    (sought ??= new bool[sources.Length])[i] = true;
                    changed = true;
                }
            }
        }
        return sought;
    }

    private static bool IsSought(FromSource[] sources, int index, HeapTable table, List<BooleanExpression> conjuncts, bool[]? sought)
    {
        HashSet<int> equated = [], from = [], to = [];
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetEqualityFamily(out var pairs))
            {
                // An IN list pins its column where each of its elements does.
                if (pairs.TrueForAll(pair => Pins(pair.Left, pair.Right, out _)) && Pins(pairs[0].Left, pairs[0].Right, out var listed))
                    _ = equated.Add(listed);
            }
            else if (conjunct.TryGetEqualityOperands(out var left, out var right))
            {
                if (Pins(left, right, out var column) || Pins(right, left, out column))
                    _ = equated.Add(column);
            }
            else if (conjunct.TryGetBetweenOperands(out var value, out var lower, out var upper))
            {
                if (Pins(value, lower, out var column) && Pins(value, upper, out _))
                    (_, _) = (from.Add(column), to.Add(column));
            }
            else if (conjunct.TryGetRangeOperands(out left, out var op, out right))
            {
                var isLower = op is RangeComparison.Greater or RangeComparison.GreaterOrEqual;
                if (Pins(left, right, out var column))
                    _ = (isLower ? from : to).Add(column);
                else if (Pins(right, left, out column))
                    _ = (isLower ? to : from).Add(column);
            }
        }

        foreach (var key in table.KeyConstraints)
        {
            if ((key.IsClustered && IsLed(key.StorageOrdinals)) || KeyColumnsCovered(key.StorageOrdinals, equated))
                return true;
        }
        foreach (var other in table.Indexes)
        {
            if ((other.IsClustered && IsLed(other.KeyStorageOrdinals))
                || (other.IsUnique && !other.IsDisabled && other.Filter is null && KeyColumnsCovered(other.KeyStorageOrdinals, equated)))
            {
                return true;
            }
        }
        return false;

        bool IsLed(int[] key) => key.Length != 0 && (equated.Contains(key[0]) || (from.Contains(key[0]) && to.Contains(key[0])));

        bool Pins(Expression column, Expression value, out int ordinal)
        {
            if (!TryIdentifyIndexableColumn(sources[index], column, out ordinal))
                return false;
            if (!value.ReadsAnyColumn())
                return true;
            if (value is not Reference reference)
                return false;
            var source = FindSourceColumnOfAnyKind(sources, reference.ReferencedName).SourceIndex;
            return source < 0 || (source != index && sought?[source] == true);
        }
    }
}
