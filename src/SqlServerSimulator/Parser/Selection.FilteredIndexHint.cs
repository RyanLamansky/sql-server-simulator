using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// Whether an <c>INDEX</c> hint on <paramref name="source"/> names a
    /// filtered index the query's predicates don't confine it to — a plan
    /// real can't build, Msg 8622 (probed 2026-10-06 and 2026-12-27 against
    /// SQL Server 2025), by the proof <see cref="FilterProof"/> describes. A
    /// hint naming several indexes is planned whatever their filters.
    /// </summary>
    private static bool HintsUnimpliedFilteredIndex(ParserContext context, FromSource source, int sourceIndex, FromSource[] sources, HeapTable table, List<BooleanExpression> conjuncts)
    {
        // Naming several indexes lets real intersect them, which it plans
        // whatever their filters (probed 2026-10-06).
        if (source.WrittenHints?.IndexArguments is not [var argument])
            return false;
        var batch = context.Batch;
        var index = table.Indexes.Find(candidate => argument.Name is { } name
            ? batch.CurrentDatabase.Collation.Equals(candidate.Name, name)
            : candidate.IndexId == argument.Id);
        return index?.Filter is { } filter
            && !new FilterProof(batch, sources, sourceIndex, table, index, conjuncts).Proves(
                filter, unreadable: true, variables: batch.CurrentStatement.Recompiles || context.CommandMentionsRecompile);
    }

    /// <summary>
    /// The proof that every row a query keeps of one source is one a filtered
    /// index of its table holds, made as real makes it (probed 2026-10-06 and
    /// 2026-12-27 against SQL Server 2025): from the query's top-level
    /// conjuncts, each arm of an <c>OR</c> among them proving it apart, over
    /// literals of a type the column's comparison converts to its own.
    /// <c>b &gt;= 6</c> and <c>b = 6</c> prove <c>b &gt; 5</c> over an integer
    /// column, and an <c>IN</c> list a filter listing all its values; a column
    /// equated to another is proven by that one's predicates; and a variable
    /// proves nothing but, as any comparison does,
    /// <c>IS NOT NULL</c> — of a column read through arithmetic, a conversion
    /// or a collation too, and of no function's argument. A comparison with
    /// another source's column or a subquery's rows proves that only of a bare
    /// column, and only where one of them is what the index is sought by
    /// (<see cref="SeeksByAnotherSource"/>): real makes such a join by reading
    /// the index once per row of the other source.
    /// </summary>
    private sealed class FilterProof(BatchContext batch, FromSource[] sources, int sourceIndex, HeapTable table, Storage.Index index, List<BooleanExpression> conjuncts)
    {
        /// <summary>How deep one <c>OR</c>'s arms are followed into another's.</summary>
        private const int MaxNesting = 3;

        /// <summary>How many sets of conjuncts are weighed before the walk gives up, which a query of many <c>OR</c>s would run for seconds.</summary>
        private const int MaxProofs = 256;

        private int proofs;

        /// <summary>The columns of the query equal to the one being proven, itself among them.</summary>
        private readonly List<(int Source, int Column)> equated = [];

        private readonly FromSource[] sources = sources;

        private readonly bool seeksByAnotherSource = SeeksByAnotherSource(batch, sources, sourceIndex, table, index, conjuncts);

        /// <summary>
        /// Whether the values a seek of <paramref name="index"/> would look for —
        /// its key columns in turn while the conjuncts equate each, and the next
        /// one bounded — include one of another source's.
        /// </summary>
        private static bool SeeksByAnotherSource(BatchContext batch, FromSource[] sources, int sourceIndex, HeapTable table, Storage.Index index, List<BooleanExpression> conjuncts)
        {
            foreach (var ordinal in index.KeyFullOrdinals)
            {
                var name = table.Columns[ordinal].Name;
                if (conjuncts.Exists(conjunct => conjunct.RejectsNull((operand, against) => IsKeyColumn(operand) && ReadsElsewhere(sources, sourceIndex, against), negate: false)))
                    return true;
                if (!conjuncts.Exists(conjunct => (conjunct.TryGetEqualityOperands(out var left, out var right) && (IsKeyColumn(left) || IsKeyColumn(right)))
                    || (conjunct.TryGetEqualityFamily(out var pairs) && pairs.TrueForAll(pair => IsKeyColumn(pair.Left) || IsKeyColumn(pair.Right)))))
                {
                    return false;
                }

                bool IsKeyColumn(Expression expression) =>
                    ColumnOf(sources, expression) is var (source, column) && source == sourceIndex && batch.CurrentDatabase.Collation.Equals(sources[source].Columns[column].Name, name);
            }
            return false;
        }

        // Whether what a column is compared with comes from another source of
        // the query, or, null, from a subquery's rows: what the query's own
        // outer row holds is as a variable's.
        private static bool ReadsElsewhere(FromSource[] sources, int sourceIndex, Expression? against)
        {
            if (against is null || HoldsSubquery(against))
                return true;
            var state = (Sources: sources, Own: sourceIndex, Elsewhere: false);
            against.VisitColumnReferences(ref state, static (name, ref state) =>
                state.Elsewhere |= TryResolveSourceColumn(state.Sources, name) is { } found && found.Source != state.Own);
            return state.Elsewhere;
        }

        /// <summary>
        /// Whether the conjuncts prove <paramref name="filter"/>. A condition
        /// the walk can't read counts as proven where <paramref name="unreadable"/>
        /// says so, and one on a column compared to a variable where
        /// <paramref name="variables"/> does, whose values
        /// <c>OPTION (RECOMPILE)</c> has real plan with.
        /// </summary>
        public bool Proves(BooleanExpression filter, bool unreadable, bool variables = false)
        {
            var required = new List<BooleanExpression>();
            filter.CollectConjuncts(required);
            foreach (var condition in required)
            {
                if (!ValueDomain.TryRead(condition, batch, this.FilterColumn, out var column, out var needed))
                {
                    if (unreadable)
                        continue;
                    return false;
                }
                this.Equate(column);
                this.proofs = 0;
                if (!this.Proves(column, needed, conjuncts, first: 0, nesting: 0) && !(variables && conjuncts.Exists(this.ComparesToVariable)) && !(unreadable && this.proofs > MaxProofs))
                    return false;
            }
            return true;
        }

        // The ORs ahead of the first have been followed already.
        private bool Proves(HeapColumn column, ValueDomain needed, List<BooleanExpression> from, int first, int nesting)
        {
            if (++this.proofs > MaxProofs)
                return false;
            var domain = new ValueDomain();
            if (!column.Nullable)
                domain.ExcludeNull();
            foreach (var conjunct in from)
            {
                if (ValueDomain.TryRead(conjunct, batch, expression => this.IsProven(expression) ? column : null, out _, out var offered))
                    domain.Intersect(offered, column.Type);
                if (conjunct.RejectsNull(this.IsNullWithProven, negate: false))
                    domain.ExcludeNull();
            }
            if (domain.Implies(needed, column.Type))
                return true;
            for (var i = first; nesting < MaxNesting && i < from.Count; i++)
            {
                var arms = new List<BooleanExpression>();
                from[i].CollectDisjuncts(arms);
                // An arm saying nothing of the column proves what the rest do.
                if (arms.Count < 2 || !arms.TrueForAll(this.ReadsProven))
                    continue;
                List<BooleanExpression> others = [.. from[..i], .. from[(i + 1)..]];
                if (arms.TrueForAll(arm =>
                {
                    var under = new List<BooleanExpression>(others);
                    arm.CollectConjuncts(under);
                    return this.Proves(column, needed, under, i, nesting + 1);
                }))
                {
                    return true;
                }
            }
            return false;
        }

        private HeapColumn? FilterColumn(Expression expression) =>
            expression is Reference reference && Array.FindIndex(table.Columns, c => batch.CurrentDatabase.Collation.Equals(c.Name, reference.ReferencedName.Leaf)) is >= 0 and var at
                ? table.Columns[at]
                : null;

        // The source column that is the table's, and those the conjuncts equate with it.
        private void Equate(HeapColumn column)
        {
            this.equated.Clear();
            var own = Array.FindIndex(this.sources[sourceIndex].Columns, c => ReferenceEquals(c, column) || batch.CurrentDatabase.Collation.Equals(c.Name, column.Name));
            if (own < 0)
                return;
            this.equated.Add((sourceIndex, own));
            for (var known = 0; known != this.equated.Count;)
            {
                known = this.equated.Count;
                foreach (var conjunct in conjuncts)
                {
                    if (!conjunct.IsPlainEquality || !conjunct.TryGetEqualityOperands(out var left, out var right)
                        || this.ColumnOf(left) is not { } one || this.ColumnOf(right) is not { } other)
                    {
                        continue;
                    }
                    var (hasOne, hasOther) = (this.equated.Contains(one), this.equated.Contains(other));
                    if (hasOne != hasOther)
                        this.equated.Add(hasOne ? other : one);
                }
            }
        }

        private (int Source, int Column)? ColumnOf(Expression expression) => ColumnOf(this.sources, expression);

        private static (int Source, int Column)? ColumnOf(FromSource[] sources, Expression expression)
        {
            while (expression is Parenthesized { Wrapped: var wrapped })
                expression = wrapped;
            return expression is Reference reference ? TryResolveSourceColumn(sources, reference.ReferencedName) : null;
        }

        private bool IsProven(Expression expression) => this.ColumnOf(expression) is { } column && this.equated.Contains(column);

        private bool IsNullWithProven(Expression expression, Expression? against) =>
            ReadsElsewhere(this.sources, sourceIndex, against) ? this.seeksByAnotherSource && this.IsOwnProven(expression) : this.IsNullWithProven(expression);

        private bool IsOwnProven(Expression expression) => this.ColumnOf(expression) is var (source, _) && source == sourceIndex && this.IsProven(expression);

        // Whether the expression is NULL wherever the column is, as real sees it.
        private bool IsNullWithProven(Expression expression) => expression switch
        {
            Reference => this.IsOwnProven(expression),
            CollateExpression collated => this.IsNullWithProven(collated.Inner),
            Negate negated => this.IsNullWithProven(negated.Operand),
            TwoSidedExpression computed => computed.AnyOperand(this.IsNullWithProven) && !this.IsText(computed),
            _ => expression.PureConversionOperand is { } converted && this.IsNullWithProven(converted),
        };

        // A string's + is no arithmetic: what it makes of a NULL is a session's setting.
        private bool IsText(TwoSidedExpression computed) =>
            computed is Add && computed.AnyOperand(operand => this.ColumnOf(operand) is var (source, column) && this.sources[source].Columns[column].Type.Category == SqlTypeCategory.String);

        private bool ReadsProven(BooleanExpression predicate)
        {
            var state = (Proof: this, Reads: false);
            predicate.VisitOperandExpressions(operand => operand.VisitColumnReferences(ref state, static (name, ref state) =>
                state.Reads |= TryResolveSourceColumn(state.Proof.sources, name) is { } column && state.Proof.equated.Contains(column)));
            return state.Reads;
        }

        private bool ComparesToVariable(BooleanExpression conjunct)
        {
            var (column, variable) = (false, false);
            conjunct.VisitOperandExpressions(operand =>
            {
                column |= this.IsProven(operand);
                variable |= operand is VariableReference;
            });
            return column && variable;
        }
    }

    /// <summary>
    /// The values one predicate admits for a column — a finite set, an
    /// interval, or only <c>NULL</c> — and their intersection across a
    /// query's conjuncts.
    /// </summary>
    private sealed class ValueDomain
    {
        private List<SqlValue>? set;
        private SqlValue? low;
        private bool lowInclusive;
        private SqlValue? high;
        private bool highInclusive;
        private SqlValue? excluded;
        private bool notNull;
        private bool onlyNull;

        /// <summary>
        /// Reads <paramref name="predicate"/> as a constraint on one column
        /// <paramref name="columnOf"/> recognizes, against constants.
        /// </summary>
        public static bool TryRead(BooleanExpression predicate, BatchContext batch, Func<Expression, HeapColumn?> columnOf, out HeapColumn column, out ValueDomain domain)
        {
            column = null!;
            domain = new ValueDomain();
            if (predicate.TryGetNullTest(out var subject, out var isNotNull))
            {
                if (columnOf(subject) is not { } tested)
                    return false;
                column = tested;
                _ = isNotNull ? domain.notNull = true : domain.onlyNull = true;
                return true;
            }
            if (predicate.TryGetEqualityOperands(out var left, out var right))
            {
                if (!ColumnAgainstConstant(left, right, out column, out var value) && !ColumnAgainstConstant(right, left, out column, out value))
                    return false;
                domain.set = [value];
                domain.notNull = true;
                return true;
            }
            if (predicate.TryGetEqualityFamily(out var pairs))
            {
                var values = new List<SqlValue>(pairs.Count);
                HeapColumn? shared = null;
                foreach (var (pairLeft, pairRight) in pairs)
                {
                    if (!ColumnAgainstConstant(pairLeft, pairRight, out var pairColumn, out var value) || (shared is not null && !ReferenceEquals(shared, pairColumn)))
                        return false;
                    shared = pairColumn;
                    values.Add(value);
                }
                if (shared is null)
                    return false;
                column = shared;
                domain.set = values;
                domain.notNull = true;
                return true;
            }
            if (TryGetRange(predicate, out left, out var op, out right))
            {
                var flipped = false;
                if (!ColumnAgainstConstant(left, right, out column, out var bound))
                {
                    if (!ColumnAgainstConstant(right, left, out column, out bound))
                        return false;
                    flipped = true;
                }
                var effective = !flipped ? op : op switch
                {
                    RangeComparison.Greater => RangeComparison.Less,
                    RangeComparison.GreaterOrEqual => RangeComparison.LessOrEqual,
                    RangeComparison.Less => RangeComparison.Greater,
                    _ => RangeComparison.GreaterOrEqual,
                };
                _ = effective is RangeComparison.Greater or RangeComparison.GreaterOrEqual
                    ? (domain.low, domain.lowInclusive) = (bound, effective == RangeComparison.GreaterOrEqual)
                    : (domain.high, domain.highInclusive) = (bound, effective == RangeComparison.LessOrEqual);
                domain.notNull = true;
                return true;
            }
            if (predicate.TryGetBetweenOperands(out var tested2, out var lower, out var upper))
            {
                if (columnOf(tested2) is not { } between || !Constant(lower, between, out var lowValue) || !Constant(upper, between, out var highValue))
                    return false;
                column = between;
                (domain.low, domain.lowInclusive, domain.high, domain.highInclusive, domain.notNull) = (lowValue, true, highValue, true, true);
                return true;
            }
            if (predicate.TryGetComplement(out var complement) && complement.TryGetEqualityOperands(out left, out right)
                && (ColumnAgainstConstant(left, right, out column, out var excludedValue) || ColumnAgainstConstant(right, left, out column, out excludedValue)))
            {
                domain.excluded = excludedValue;
                domain.notNull = true;
                return true;
            }
            return false;

            // NOT (b <= 5) reads as b > 5.
            static bool TryGetRange(BooleanExpression predicate, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Expression? left, out RangeComparison op, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Expression? right)
            {
                if (predicate.TryGetRangeOperands(out left, out op, out right))
                    return true;
                if (!predicate.TryGetComplement(out var negated) || !negated.TryGetRangeOperands(out left, out op, out right))
                    return false;
                op = op switch
                {
                    RangeComparison.Greater => RangeComparison.LessOrEqual,
                    RangeComparison.GreaterOrEqual => RangeComparison.Less,
                    RangeComparison.Less => RangeComparison.GreaterOrEqual,
                    _ => RangeComparison.Greater,
                };
                return true;
            }

            bool ColumnAgainstConstant(Expression columnSide, Expression valueSide, out HeapColumn found, out SqlValue value)
            {
                found = columnOf(columnSide)!;
                value = default;
                return found is not null && Constant(valueSide, found, out value);
            }

            bool Constant(Expression expression, HeapColumn target, out SqlValue value)
            {
                value = default;
                if (!expression.IsWrittenConstant)
                    return false;
                try
                {
                    var raw = expression.Run(new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), batch));
                    if (raw.IsNull || !ConvertsToColumn(raw.Type, target.Type))
                        return false;
                    value = raw.CoerceTo(target.Type);
                    return true;
                }
                catch (Exception error) when (error is SimulatedSqlException or OverflowException or InvalidCastException or NotSupportedException)
                {
                    return false;
                }
            }
        }

        // Whether comparing the two converts the literal to the column's type,
        // or both to one that orders the column's values as its own does.
        private static bool ConvertsToColumn(SqlType literal, SqlType column) =>
            literal.Category == column.Category || (IsNumeric(literal) && IsNumeric(column))
            || (column.Category is not (SqlTypeCategory.Other or SqlTypeCategory.String) && column.Precedence > literal.Precedence);

        private static bool IsNumeric(SqlType type) =>
            type.Category is SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money or SqlTypeCategory.Approximate;

        /// <summary>Notes that the column isn't NULL.</summary>
        public void ExcludeNull() => this.notNull = true;

        /// <summary>Narrows this domain by <paramref name="other"/>'s constraint.</summary>
        public void Intersect(ValueDomain other, SqlType type)
        {
            this.notNull |= other.notNull;
            this.onlyNull |= other.onlyNull;
            if (other.set is { } values)
                this.set = this.set is null ? [.. values] : this.set.FindAll(value => values.Exists(candidate => Compare(candidate, value, type) == 0));
            if (other.low is { } low && (this.low is not { } current || Compare(low, current, type) is > 0 || (Compare(low, current, type) == 0 && !other.lowInclusive)))
                (this.low, this.lowInclusive) = (low, other.lowInclusive);
            if (other.high is { } high && (this.high is not { } currentHigh || Compare(high, currentHigh, type) is < 0 || (Compare(high, currentHigh, type) == 0 && !other.highInclusive)))
                (this.high, this.highInclusive) = (high, other.highInclusive);
            this.excluded ??= other.excluded;
        }

        /// <summary>Whether every value this domain admits satisfies <paramref name="needed"/>.</summary>
        public bool Implies(ValueDomain needed, SqlType type)
        {
            if (needed.onlyNull)
                return this.onlyNull;
            if (needed.notNull && !this.notNull)
                return false;
            var admitted = this.set;
            if (admitted is null && this is { low: { } least, lowInclusive: true, high: { } most, highInclusive: true } && Compare(least, most, type) == 0)
                admitted = [least];
            if (admitted is { } values)
            {
                values = values.FindAll(this.WithinBounds);
                return values.TrueForAll(value => needed.Admits(value, type));
            }
            if (needed.set is not null)
                return false;
            if (needed.excluded is { } excludedValue)
                return (this.excluded is { } mine && Compare(mine, excludedValue, type) == 0) || !this.WithinBounds(excludedValue);
            if (needed.low is { } neededLow)
            {
                if (this.low is not { } low)
                    return false;
                var (bound, inclusive) = Inclusive(low, this.lowInclusive, up: true, type);
                var (neededBound, neededInclusive) = Inclusive(neededLow, needed.lowInclusive, up: true, type);
                var order = Compare(bound, neededBound, type);
                if (order < 0 || (order == 0 && inclusive && !neededInclusive))
                    return false;
            }
            if (needed.high is { } neededHigh)
            {
                if (this.high is not { } high)
                    return false;
                var (bound, inclusive) = Inclusive(high, this.highInclusive, up: false, type);
                var (neededBound, neededInclusive) = Inclusive(neededHigh, needed.highInclusive, up: false, type);
                var order = Compare(bound, neededBound, type);
                if (order > 0 || (order == 0 && inclusive && !neededInclusive))
                    return false;
            }
            return true;
        }

        private bool Admits(SqlValue value, SqlType type) =>
            (this.set is not { } values || values.Exists(candidate => Compare(candidate, value, type) == 0))
            && (this.excluded is not { } excludedValue || Compare(excludedValue, value, type) != 0)
            && this.WithinBounds(value);

        private bool WithinBounds(SqlValue value) =>
            (this.low is not { } low || (value.CompareTo(low) is var lowOrder && (lowOrder > 0 || (lowOrder == 0 && this.lowInclusive))))
            && (this.high is not { } high || (value.CompareTo(high) is var highOrder && (highOrder < 0 || (highOrder == 0 && this.highInclusive))));

        /// <summary>An integer bound written strictly, as the inclusive bound it means (<c>b &gt; 5</c> is <c>b &gt;= 6</c>).</summary>
        private static (SqlValue Bound, bool Inclusive) Inclusive(SqlValue bound, bool inclusive, bool up, SqlType type)
        {
            if (inclusive || type.Category != SqlTypeCategory.Integer)
                return (bound, inclusive);
            var stepped = bound.CoerceTo(SqlType.BigInt).AsInt64 + (up ? 1 : -1);
            try
            {
                return (SqlValue.FromInt64(stepped).CoerceTo(type), true);
            }
            catch (Exception error) when (error is OverflowException or SimulatedSqlException)
            {
                return (bound, inclusive);
            }
        }

        private static int Compare(SqlValue a, SqlValue b, SqlType type) => a.CoerceTo(type).CompareTo(b.CoerceTo(type));
    }
}
