using System.Diagnostics.CodeAnalysis;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// Which plans real settles, or answers by a key, before their constants start.
internal sealed partial class Selection
{
    /// <summary>
    /// Whether the WHERE's literals leave no value one of its columns could
    /// hold, which real sees while compiling and answers without reading, or
    /// starting, anything: <c>id = 1 AND id = 2</c>, <c>id &gt; 5 AND id &lt;
    /// 3</c>, <c>id IS NULL</c> of a NOT NULL column, <c>st = 5</c> beside a
    /// trusted <c>CHECK (st IN (1, 2, 3))</c>. A variable's value decides
    /// nothing, and neither does a range that merely holds no whole number
    /// (probed 2026-12-30 against SQL Server 2025). Nor does a literal real
    /// makes a parameter of, as it does in a statement simple enough, which
    /// this doesn't tell apart.
    /// </summary>
    /// <remarks>
    /// This only keeps a constant from raising early, the rows being judged
    /// all the same, so it reads numbers alone and passes over any shape it
    /// can't.
    /// </remarks>
    private static bool ContradictsItself(FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> excluders)
    {
        var conjuncts = new List<BooleanExpression>();
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        var columns = new Dictionary<(int Source, int Column), ColumnBounds>();
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetNullTest(out var tested, out var negated) && tested is Reference column
                && FindSourceColumn(sources, column.ReferencedName, reads: false) is { SourceIndex: >= 0 } id)
            {
                var bounds = BoundsOf(id);
                bounds.IsNull |= !negated;
                bounds.RejectsNull |= negated;
                if (!negated && !sources[id.SourceIndex].Columns[id.ColumnIndex].Nullable && Array.TrueForAll(joins, static join => join.Kind is JoinKind.Inner))
                    return true;
                continue;
            }
            if (TryReadBounds(conjunct, out var bounded, out var narrowing)
                && FindSourceColumn(sources, bounded.ReferencedName, reads: false) is { SourceIndex: >= 0 } boundedId)
            {
                var bounds = BoundsOf(boundedId);
                bounds.RejectsNull = true;
                bounds.Narrow(narrowing);
            }
        }

        foreach (var (id, bounds) in columns)
        {
            if (bounds.RejectsNull && sources[id.Source].BackingTable is { } table)
            {
                var name = sources[id.Source].Columns[id.Column].Name;
                foreach (var check in table.CheckConstraints)
                {
                    var checkedBounds = new List<BooleanExpression>();
                    if (!check.IsDisabled && !check.IsNotTrusted)
                        check.Predicate.CollectConjuncts(checkedBounds);
                    foreach (var conjunct in checkedBounds)
                    {
                        if (TryReadBounds(conjunct, out var bounded, out var narrowing) && table.Names.Equals(bounded.ReferencedName.Leaf, name))
                            bounds.Narrow(narrowing);
                    }
                }
            }
            if (bounds.RejectsNull && (bounds.IsNull || bounds.IsEmpty))
                return true;
        }
        return false;

        ColumnBounds BoundsOf((int SourceIndex, int ColumnIndex) id)
        {
            if (!columns.TryGetValue((id.SourceIndex, id.ColumnIndex), out var bounds))
                columns.Add((id.SourceIndex, id.ColumnIndex), bounds = new ColumnBounds());
            return bounds;
        }
    }

    /// <summary>The number an operand writes, a literal's alone.</summary>
    private static bool TryReadNumber(Expression operand, out decimal number)
    {
        number = 0;
        if (operand is Negate negate && TryReadNumber(negate.Operand, out var negated))
        {
            number = -negated;
            return true;
        }
        if (operand is not Value { IsLiteral: true, Constant: { IsNull: false } constant }
            || !(SqlType.IsIntegerCategory(constant.Type) || constant.Type is DecimalSqlType))
        {
            return false;
        }
        try
        {
            number = constant.CoerceTo(SqlType.GetDecimal(28, 6)).AsDecimal;
            return true;
        }
        catch (Exception e) when (e is OverflowException or SimulatedSqlException)
        {
            return false;
        }
    }

    /// <summary>
    /// What <paramref name="conjunct"/> leaves <paramref name="column"/> to be
    /// when it compares that one column with literals.
    /// </summary>
    private static bool TryReadBounds(BooleanExpression conjunct, [NotNullWhen(true)] out Reference? column, [NotNullWhen(true)] out ColumnBounds? bounds)
    {
        column = null;
        bounds = null;
        if (conjunct.TryGetEqualityOperands(out var equalLeft, out var equalRight))
        {
            if (TryReadPair(equalLeft, equalRight, out column, out var value, out _))
                bounds = new ColumnBounds { Allowed = [value] };
        }
        else if (conjunct.TryGetEqualityFamily(out var pairs))
        {
            var values = new List<decimal>();
            foreach (var (left, right) in pairs)
            {
                if (!TryReadPair(left, right, out var named, out var value, out _) || (column is not null && !column.ReferencedName.Equals(named.ReferencedName)))
                    return false;
                column = named;
                values.Add(value);
            }
            bounds = new ColumnBounds { Allowed = values };
        }
        else if (conjunct.TryGetRangeOperands(out var left, out var comparison, out var right) && TryReadPair(left, right, out column, out var bound, out var swapped))
        {
            var above = (comparison is RangeComparison.Greater or RangeComparison.GreaterOrEqual) != swapped;
            var inclusive = comparison is RangeComparison.GreaterOrEqual or RangeComparison.LessOrEqual;
            bounds = above ? new ColumnBounds { Lower = (bound, inclusive) } : new ColumnBounds { Upper = (bound, inclusive) };
        }
        else if (conjunct.TryGetBetweenOperands(out var subject, out var lower, out var upper)
            && subject is Reference between && TryReadNumber(lower, out var from) && TryReadNumber(upper, out var to))
        {
            column = between;
            bounds = new ColumnBounds { Lower = (from, true), Upper = (to, true) };
        }
        else if (conjunct.TryGetComplement(out var positive) && positive.TryGetEqualityOperands(out var unequalLeft, out var unequalRight)
            && TryReadPair(unequalLeft, unequalRight, out column, out var excluded, out _))
        {
            bounds = new ColumnBounds { Excluded = [excluded] };
        }
        return column is not null && bounds is not null;

        static bool TryReadPair(Expression left, Expression right, [NotNullWhen(true)] out Reference? column, out decimal number, out bool swapped)
        {
            swapped = left is not Reference;
            column = (swapped ? right : left) as Reference;
            number = 0;
            return column is not null && TryReadNumber(swapped ? left : right, out number);
        }
    }

    /// <summary>The numbers a WHERE's literals leave one column (<see cref="ContradictsItself"/>).</summary>
    private sealed class ColumnBounds
    {
        public bool IsNull, RejectsNull;
        public List<decimal>? Allowed;
        public List<decimal> Excluded = [];
        public (decimal Value, bool Inclusive)? Lower, Upper;

        public void Narrow(ColumnBounds other)
        {
            if (other.Allowed is { } allowed)
                this.Allowed = this.Allowed is null ? allowed : this.Allowed.FindAll(allowed.Contains);
            this.Excluded.AddRange(other.Excluded);
            if (other.Lower is { } lower && (this.Lower is not { } low || lower.Value > low.Value || (lower.Value == low.Value && !lower.Inclusive)))
                this.Lower = lower;
            if (other.Upper is { } upper && (this.Upper is not { } high || upper.Value < high.Value || (upper.Value == high.Value && !upper.Inclusive)))
                this.Upper = upper;
        }

        public bool IsEmpty => this.Allowed is { } allowed
            ? !allowed.Exists(this.Holds)
            : this.Lower is { } lower && this.Upper is { } upper
                && (lower.Value > upper.Value || (lower.Value == upper.Value && !(lower.Inclusive && upper.Inclusive && !this.Excluded.Contains(lower.Value))));

        private bool Holds(decimal value) =>
            !this.Excluded.Contains(value)
            && (this.Lower is not { } lower || value > lower.Value || (value == lower.Value && lower.Inclusive))
            && (this.Upper is not { } upper || value < upper.Value || (value == upper.Value && upper.Inclusive));
    }

    /// <summary>
    /// Whether <paramref name="on"/>, a <c>LEFT JOIN</c>'s, finds one row at
    /// most in <paramref name="source"/> by a unique key it equates with what
    /// the other sources give, which real looks up per row, starting none of
    /// the <c>ON</c>'s constants (probed 2026-12-30 against SQL Server 2025:
    /// <c>e.id = h.id AND e.st = 'abc'</c> over an empty <c>e</c> answers where
    /// <c>id</c> is its key and is Msg 245 where it is merely indexed).
    /// </summary>
    private static bool JoinsByUniqueKey(BooleanExpression on, FromSource source)
    {
        if (source.BackingTable is not { } table)
            return false;
        var conjuncts = new List<BooleanExpression>();
        on.CollectConjuncts(conjuncts);
        var ordinals = new HashSet<int>();
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetEqualityOperands(out var left, out var right)
                && ((TryIdentifyIndexableColumn(source, left, out var ordinal) && !ReadsSource(right))
                    || (TryIdentifyIndexableColumn(source, right, out ordinal) && !ReadsSource(left))))
            {
                _ = ordinals.Add(ordinal);
            }
        }
        return ordinals.Count > 0
            && (table.KeyConstraints.Exists(key => KeyColumnsCovered(key.StorageOrdinals, ordinals))
                || table.Indexes.Exists(index => index.IsUnique && !index.IsDisabled && index.Filter is null && KeyColumnsCovered(index.KeyStorageOrdinals, ordinals)));

        bool ReadsSource(Expression expression)
        {
            var reads = false;
            expression.Walk((node, _) => !(reads |= node is Reference reference && FindSourceColumn([source], reference.ReferencedName, reads: false).SourceIndex >= 0));
            return reads;
        }
    }
}
