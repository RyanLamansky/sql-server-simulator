using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

internal abstract partial class BooleanExpression
{
    // What the tests of a filter cost, as real weighs them: an operator or a
    // function one for each operand, a conversion one, a column or a constant
    // nothing. Counted in eighths, an IN list over a bare column costing a half
    // beside whole ones, and two costs within an eighth taken for equal: a CASE
    // comparing a number costs what an expression of six operands does, and so
    // does an OR, but the CASE comes before the OR.
    private const int Unit = 8;

    private const int Tolerance = 1;

    // A comparison's own, which counts where one stands inside an OR or a CASE.
    private const int Comparison = 2 * Unit;

    // The functions real weighs above any expression written of the others.
    private const int HeavyFunction = 64 * Unit;

    // A subquery, evaluated after every test that has none.
    private const int Subquery = 1 << 24;

    private int filterCost;

    /// <summary>
    /// Whether evaluating this test, which <see cref="OrderedForFilter"/> has
    /// weighed, computes or converts something of the row and so may raise.
    /// Made ahead of its turn, such a test would answer for a row an earlier
    /// one drops.
    /// </summary>
    internal bool MayRaise;

    /// <summary>Whether this test, of those that <see cref="MayRaise"/>, does more than call functions that answer whatever they are given, as <c>ISNUMERIC</c> does.</summary>
    internal bool MayFail;

    /// <summary>
    /// <paramref name="predicate"/>, bound, as a filter evaluates it: the tests
    /// an <c>AND</c> joins from the cheapest on, those that cost the same as
    /// written, up to the first that isn't TRUE.
    /// </summary>
    /// <remarks>
    /// So a test that costs less keeps a row from one that would raise:
    /// <c>WHERE x / y &gt; 1 AND y &lt;&gt; 0</c> answers, and
    /// <c>WHERE v LIKE '[0-9]%' AND CAST(v AS int) &gt; 5</c> raises Msg 245 over
    /// a <c>v</c> of <c>'a'</c>, the conversion costing less than the LIKE. The
    /// order is real's for a WHERE, an inner join's ON and a MERGE's, over any
    /// table and in any statement; a CASE, an IF and a CHECK evaluate as written
    /// (probed 2026-12-26 against SQL Server 2025; <c>docs/query.md</c>).
    /// </remarks>
    internal static BooleanExpression OrderedForFilter(BooleanExpression predicate, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType, Predicate<BooleanExpression>? readsSeveral = null)
    {
        if (predicate is FilterNeverTruePredicate or ConstantFoldedPredicate || batch.BindErrors is not null || UndeclaredParameterDeduction.Current is not null)
            return predicate;
        var tests = new List<BooleanExpression>();
        predicate.SplitForFilter(tests, negated: false);
        foreach (var test in tests)
        {
            test.Weigh(batch, resolveColumnType);
            // Real makes a test of one table as it reads the table, before any
            // row is joined (probed 2026-12-30 against SQL Server 2025).
            if (test.filterCost < Subquery && readsSeveral?.Invoke(test) == true)
                test.filterCost += Subquery / 2;
        }
        return Filter(tests);
    }

    /// <summary>Weighs the tests an <c>AND</c> joins in <paramref name="predicate"/>, bound, which evaluates them as written: an outer join's <c>ON</c>.</summary>
    internal static void WeighTests(BooleanExpression predicate, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (predicate is FilterNeverTruePredicate or ConstantFoldedPredicate || batch.BindErrors is not null || UndeclaredParameterDeduction.Current is not null)
            return;
        var tests = new List<BooleanExpression>();
        predicate.CollectConjuncts(tests);
        foreach (var test in tests)
            test.Weigh(batch, resolveColumnType);
    }

    /// <summary>
    /// <paramref name="predicate"/> as a filter over rows no table holds
    /// evaluates it, a HAVING's groups or those a TOP kept: the tests that read
    /// no aggregate first in a <paramref name="having"/>, as
    /// <see cref="OrderedForFilter"/> orders them, being made before there is a
    /// group; then, as written, those that compute something; and one that only
    /// compares columns, aggregates and constants after them all, so that
    /// <c>HAVING SUM(x) = 9 AND SUM(x) / MIN(y) = 1</c> divides in every group
    /// (probed 2026-12-26 against SQL Server 2025).
    /// </summary>
    internal static BooleanExpression OrderedOverResult(BooleanExpression predicate, bool having, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (predicate is FilterNeverTruePredicate or ConstantFoldedPredicate || batch.BindErrors is not null || UndeclaredParameterDeduction.Current is not null)
            return predicate;
        var tests = new List<BooleanExpression>();
        predicate.SplitForFilter(tests, negated: false);
        if (tests.Count < 2)
            return predicate;
        foreach (var test in tests)
        {
            var (computes, aggregates) = test.Reads();
            if (having && !aggregates)
                test.Weigh(batch, resolveColumnType);
            else
                test.filterCost = computes ? Subquery + Unit : Subquery + (2 * Unit);
        }
        return Filter(tests);
    }

    /// <summary>
    /// The filter a query's own WHERE and the tests of an enclosing one, made
    /// over its columns, come to: real reads them as one, the enclosing query's
    /// first among those that cost the same.
    /// </summary>
    internal static BooleanExpression MergedFilter(List<BooleanExpression> own, List<BooleanExpression> enclosing)
    {
        var tests = new List<BooleanExpression>(enclosing);
        foreach (var filter in own)
            filter.CollectConjuncts(tests);
        return Filter(tests);
    }

    /// <summary>
    /// Whether this filter's order changes over rows an index seek finds
    /// (<see cref="OrderedForSeek"/>): one of its tests is a <c>&lt;&gt;</c> and
    /// another may raise.
    /// </summary>
    internal virtual bool SeekReorders => false;

    /// <summary>
    /// This filter over rows a seek finds, a <c>&lt;&gt;</c> test for which
    /// <paramref name="readsSought"/> answers true costing what the OR of the
    /// two ranges it leaves does, and a <c>NOT IN</c> what an <c>IN</c> does.
    /// </summary>
    internal BooleanExpression OrderedForSeek(Predicate<BooleanExpression> readsSought)
    {
        if (!this.SeekReorders || this is not AndExpression { Operands: var operands })
            return this;
        var tests = new List<BooleanExpression>(operands);
        var costs = new List<int>(operands.Length);
        foreach (var test in operands)
            costs.Add(ExcludedValues(test) is not 0 and var values && readsSought(test) ? CostOfRanges(test.filterCost, values) : test.filterCost);
        SortByCost(tests, costs);
        return new AndExpression([.. tests], filter: true);
    }

    // How many values a test names that it excludes; 0 for one of another kind.
    private static int ExcludedValues(BooleanExpression test) => test switch
    {
        InequalityExpression or NotExpression { Inner: EqualityExpression } => 1,
        InExpression { Negated: true, Candidates: var candidates } => candidates.Length,
        _ => 0,
    };

    // One value leaves two ranges, joined by an OR; more cost what an IN list of them does.
    private static int CostOfRanges(int comparison, int values) =>
        values == 1 ? (2 * comparison) + (2 * Unit) + Tolerance : (values * (comparison + Unit)) + (Unit / 2);

    /// <summary><paramref name="predicate"/> as a CASE evaluates its condition: as written, up to the first test an <c>AND</c> joins that isn't TRUE.</summary>
    internal static BooleanExpression AsWrittenCondition(BooleanExpression predicate)
    {
        if (predicate is not (AndExpression or BetweenExpression))
            return predicate;
        var tests = new List<BooleanExpression>();
        predicate.SplitForFilter(tests, negated: false);
        return tests.Count < 2 ? predicate : new AndExpression([.. tests], filter: true);
    }

    /// <summary>Gives this test, <paramref name="other"/> over another query's columns, what the other weighs.</summary>
    internal BooleanExpression WeighedAs(BooleanExpression other)
    {
        (this.filterCost, this.MayRaise) = (other.filterCost, other.MayRaise);
        return this;
    }

    /// <summary>Adds what the expressions another query computes this test's columns by cost to its weight.</summary>
    internal void WeighMore(List<Expression> columns)
    {
        foreach (var column in columns)
        {
            var state = new CostWalk(batch: null, resolveColumnType: null);
            column.Walk(ref state, static (node, shape, ref state) => state.Add(node, shape));
            this.filterCost += state.Cost;
            this.MayRaise |= state.MayRaise;
        }
    }

    /// <summary>Has this test come after every other of a filter it is merged into.</summary>
    internal void WeighLast() => (this.filterCost, this.MayRaise) = (2 * Subquery, true);

    /// <summary>Adds the tests this predicate, or its negation, joins by AND.</summary>
    private protected virtual void SplitForFilter(List<BooleanExpression> sink, bool negated) =>
        sink.Add(negated ? new NotExpression(this) : this);

    // Whether an operand is worth evaluating once for the tests that read it,
    // where splitting them would evaluate it for each.
    private static bool RunsABody(Expression operand)
    {
        var runs = false;
        operand.Walk(ref runs, static (node, _, ref runs) =>
        {
            runs |= node is ScalarSubqueryExpression or UserFunctionCall or ClrFunctionCall;
            return !runs;
        });
        return runs;
    }

    private static BooleanExpression Filter(List<BooleanExpression> tests)
    {
        if (tests.Count == 1)
            return tests[0];
        SortByCost(tests);
        return new AndExpression([.. tests], filter: true);
    }

    /// <summary>Puts <paramref name="tests"/>, weighed as they were bound, in the order <see cref="OrderedForFilter"/> gives a filter of them all.</summary>
    internal static void SortByCost(List<BooleanExpression> tests)
    {
        if (tests.Count > 1)
            SortByCost(tests, tests.ConvertAll(static test => test.filterCost));
    }

    private static void SortByCost(List<BooleanExpression> tests, List<int> costs)
    {
        // An insertion sort: stable, over a few tests that mostly stand in order.
        for (var i = 1; i < tests.Count; i++)
        {
            var (test, cost) = (tests[i], costs[i]);
            var at = i;
            for (; at > 0 && costs[at - 1] > cost + Tolerance; at--)
                (tests[at], costs[at]) = (tests[at - 1], costs[at - 1]);
            (tests[at], costs[at]) = (test, cost);
        }
    }

    private (bool Computes, bool Aggregates) Reads()
    {
        var reads = (Computes: false, Aggregates: false);
        this.Walk(ref reads, static (node, _, ref reads) =>
        {
            switch (node)
            {
                case AggregateExpression:
                    reads.Aggregates = true;
                    return false;
                case Expression expression when expression is Reference || IsRuntimeConstant(expression):
                    return false;
                case LikeExpression:
                case Expression and not Parenthesized:
                    reads.Computes = true;
                    return true;
            }
            return true;
        });
        return reads;
    }

    // Walked rather than recursed into, a chain of operators being as deep as it is long.
    private void Weigh(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var state = new CostWalk(batch, resolveColumnType);
        this.Walk(ref state, static (node, shape, ref state) => state.Add(node, shape));
        // A BETWEEN is two tests by itself, rather than an operator over them.
        this.filterCost = this is BetweenExpression { Negated: false } && state.Cost < HeavyFunction ? state.Cost - Comparison - (2 * Unit) : state.Cost;
        this.MayRaise = state.MayRaise;
        this.MayFail = state.MayFail;
    }

    // Without a batch to type expressions in, conversions nobody wrote go uncounted.
    private struct CostWalk(BatchContext? batch, Func<MultiPartName, SqlType>? resolveColumnType)
    {
        public int Cost;

        public bool MayRaise;

        public bool MayFail;

        /// <summary>Adds what <paramref name="node"/> costs itself, and answers whether its operands may cost more.</summary>
        public bool Add(ExpressionNode node, NodeShape shape)
        {
            // Past what any function costs only a subquery makes a difference,
            // and asking more of each node of a long chain takes the square of
            // its length.
            if (this.Cost >= HeavyFunction && node is Expression and not ScalarSubqueryExpression)
                return true;
            int own;
            switch (node)
            {
                case NewId:
                    own = HeavyFunction;
                    break;
                case Expression expression when expression is Reference || IsRuntimeConstant(expression):
                    return false;
                case Expression expression:
                    own = this.CostOf(expression, shape.ChildNodes);
                    this.MayRaise |= own != 0;
                    this.MayFail |= own != 0 && expression is not (CharIndex or DataLength or IsDate or IsJson or IsNumeric or Length or Lower or PatIndex or Reverse or Trim or Upper);
                    break;
                case BooleanExpression predicate:
                    own = this.CostOf(predicate);
                    break;
                default:
                    own = Subquery;
                    break;
            }
            if (own == Subquery)
            {
                this.Cost = Subquery;
                this.MayRaise = this.MayFail = true;
                return false;
            }
            this.Cost = Math.Min(this.Cost + own, Math.Max(this.Cost, HeavyFunction));
            return true;
        }

        private int CostOf(BooleanExpression predicate)
        {
            switch (predicate)
            {
                case NotExpression { Inner: LikeExpression }:
                    return Unit;
                case NotExpression:
                    return 0;
                case AndExpression and:
                    return and.Operands.Length * Unit;
                case OrExpression or:
                    return (or.Operands.Length * Unit) + Tolerance;
                case ExistsExpression or InSubqueryExpression or QuantifiedComparisonExpression:
                    return Subquery;
                case InExpression { Candidates: var candidates } list:
                    var cost = 0;
                    foreach (var candidate in candidates)
                        cost += this.CostOfComparison(list.Source, candidate);
                    // Ruled out by the first element that matches, a NOT IN
                    // costs as one comparison does.
                    if (list.Negated)
                        return cost / candidates.Length;
                    if (candidates.Length == 1)
                        return cost;
                    // Its left side costs what it does for each element.
                    if (list.Source is not Reference)
                    {
                        var source = new CostWalk(batch, resolveColumnType);
                        list.Source.Walk(ref source, static (node, shape, ref state) => state.Add(node, shape));
                        cost += (int)Math.Min((long)source.Cost * (candidates.Length - 1), HeavyFunction);
                    }
                    return cost + (candidates.Length * Unit) + (list.Source is Reference && Array.TrueForAll(candidates, IsRuntimeConstant) ? Unit / 2 : Tolerance);
                case BetweenExpression between:
                    return this.CostOfComparison(between.Subject, between.Lower) + this.CostOfComparison(between.Subject, between.Upper) + (2 * Unit);
                case LikeExpression like:
                    return Comparison + (like.Negated ? 5 * Unit : 4 * Unit);
                case CompareExpression comparison:
                    return this.CostOfComparison(comparison.Left, comparison.Right);
                case RegexpLikePredicate:
                    return Comparison + Unit;
            }
            return Comparison;
        }

        private int CostOfComparison(Expression left, Expression right)
        {
            if (batch is null || resolveColumnType is null || this.Cost >= HeavyFunction || Expression.IsNullConstant(left) || Expression.IsNullConstant(right))
                return Comparison;
            var leftType = left.GetSqlType(batch, resolveColumnType);
            var rightType = right.GetSqlType(batch, resolveColumnType);
            if (leftType == rightType)
                return Comparison;
            var (leftIsConstant, rightIsConstant) = (IsRuntimeConstant(left), IsRuntimeConstant(right));
            var common = ComparisonType(leftType, rightType, leftIsConstant, rightIsConstant);
            var conversions = (leftIsConstant || ComparesUnconverted(leftType, common) ? 0 : CostOfConversion(leftType, common))
                + (rightIsConstant || ComparesUnconverted(rightType, common) ? 0 : CostOfConversion(rightType, common));
            this.MayFail |= conversions != 0;
            this.MayRaise |= conversions != 0 && (leftType.Category != SqlTypeCategory.String || rightType.Category != SqlTypeCategory.String);
            return Comparison + conversions;

            // An exact number compares with one of another type as it is, and
            // so does a date.
            static bool ComparesUnconverted(SqlType type, SqlType common) =>
                type.PairClass is TypePairClass.Bit or TypePairClass.Integer or TypePairClass.ExactNumeric
                    or TypePairClass.LegacyDateTime or TypePairClass.Date or TypePairClass.Time or TypePairClass.DateTime2
                && common.PairClass != TypePairClass.Approximate;
        }

        private readonly int CostOf(Expression expression, List<ExpressionNode?> operands) => expression switch
        {
            Parenthesized => 0,
            ScalarSubqueryExpression => Subquery,
            TwoSidedExpression => (2 * Unit) + this.CostOfConversionsTo(expression, operands),
            Cast or ConvertExpression or CollateExpression => Unit,
            // Those real gives more operands than are written, a part of a date
            // or an optional argument among them.
            DatePart => 2 * Unit,
            CharIndex or EOMonth or JsonValue or Left or QuoteName or Round => 3 * Unit,
            JsonQuery or RegexpScalar => 4 * Unit,
            DateAdd => (3 * Unit) + this.CostOfConversion(operands, SqlType.BigInt),
            DateDiff => (3 * Unit) + (this.OperandsDiffer(operands) ? Unit : 0),
            // Those that read a float.
            Exp or Log10 or Sqrt or TrigFunction => Unit + this.CostOfConversion(operands, SqlType.Float),
            Atn2 or Log => (2 * Unit) + this.CostOfConversion(operands, SqlType.Float),
            Power or Str => (3 * Unit) + this.CostOfConversion(operands, SqlType.Float),
            UnicodeCodepoint => 2 * Unit,
            // CASE, and what real reads as one.
            CaseExpression { IsSimple: true } choice => (choice.BranchCount * ((4 * Unit) + Comparison)) - (operands is [Expression input, Expression first, ..] ? Uncounting(this.Uncounted(input, first), choice.BranchCount) : Tolerance),
            CaseExpression or Iif => this.CostOfBranches(operands),
            Choose => (Written(operands) - 1) * ((4 * Unit) + Comparison),
            Coalesce => (Written(operands) - 1) * 5 * Unit,
            NullIf => (4 * Unit) + Comparison - (operands is [Expression { } value, Expression other] ? Uncounting(this.Uncounted(value, other, calls: true), 1) : Tolerance),
            ClrFunctionCall or ClrTypeMemberCall or Compress or DataLength or DateName or Decompress or Format or HashBytes or IsDate or IsJson or JsonArray or JsonModify or JsonObject
                or JsonPathExists or ObjectId or ParseFunction or ParseName or StringConcat or StringEscape or UserFunctionCall or XmlMethodCall => HeavyFunction,
            _ => Written(operands) * Unit,
        };

        // How many operands a call was given; one left out is null.
        private static int Written(List<ExpressionNode?> operands)
        {
            var count = 0;
            foreach (var operand in operands)
            {
                if (operand is not null)
                    count++;
            }
            return count;
        }

        // A condition weighs a little otherwise in a CASE than in an OR.
        private readonly int CostOfBranches(List<ExpressionNode?> operands)
        {
            var (cost, counts) = (0, false);
            foreach (var operand in operands)
            {
                if (operand is BooleanExpression condition)
                {
                    cost += this.CostOfCondition(condition);
                    counts = counts || this.Counts(condition);
                }
            }
            return cost - (counts ? Tolerance : 0);
        }

        // What the comparisons of a CASE take off it: an eighth where they count.
        private static int Uncounting(int uncounted, int comparisons) => uncounted == 0 ? Tolerance : comparisons * uncounted;

        // Whether a comparison in the condition counts whole.
        private readonly bool Counts(BooleanExpression condition)
        {
            switch (condition)
            {
                case NotExpression { Inner: var inner }:
                    return this.Counts(inner);
                case LikeExpression:
                    return false;
                case CompareExpression comparison:
                    return this.Uncounted(comparison.Left, comparison.Right) == 0;
                case BetweenExpression between:
                    return this.Uncounted(between.Subject, between.Lower) == 0 || this.Uncounted(between.Subject, between.Upper) == 0;
                case InExpression { Candidates: [var first, ..] } list:
                    return this.Uncounted(list.Source, first) == 0;
                case AndExpression and:
                    foreach (var test in and.Operands)
                    {
                        if (this.Counts(test))
                            return true;
                    }
                    return false;
                case OrExpression or:
                    foreach (var test in or.Operands)
                    {
                        if (this.Counts(test))
                            return true;
                    }
                    return false;
            }
            return false;
        }

        // Beside what the walk counts of it.
        private readonly int CostOfCondition(BooleanExpression condition)
        {
            switch (condition)
            {
                case IsNullExpression or LikeExpression or OrExpression:
                    return 3 * Unit;
                case NotExpression { Inner: CompareExpression and not LikeExpression and var inner }:
                    return this.CostOfCondition(inner);
                case CompareExpression comparison:
                    return (4 * Unit) - this.Uncounted(comparison.Left, comparison.Right);
                case AndExpression and:
                    var cost = 5 * Unit;
                    foreach (var test in and.Operands)
                    {
                        cost -= test switch
                        {
                            LikeExpression => Comparison,
                            CompareExpression comparison => this.Uncounted(comparison.Left, comparison.Right),
                            IsNullExpression => Unit,
                            _ => 0,
                        };
                    }
                    return cost;
                case BetweenExpression { Negated: false } between:
                    return (5 * Unit) - this.Uncounted(between.Subject, between.Lower) - this.Uncounted(between.Subject, between.Upper);
                // An IN list is the OR it stands for, and a NOT IN no less.
                case InExpression { Candidates.Length: > 1 and var elements } list:
                    return (3 * Unit) + (list.Negated ? (elements * Unit) + ((elements - 1) * Comparison) : list.Source is Reference && Array.TrueForAll(list.Candidates, IsRuntimeConstant) ? -(Unit / 2) : -Tolerance);
            }
            return 4 * Unit;
        }

        // In a CASE a comparison counts whole only where it is of a number or a
        // date with a literal, and none of what a function that measures or
        // picks answers, unless calls count too; of two columns, a text, a bit
        // or a variable it counts half.
        private readonly int Uncounted(Expression left, Expression right, bool calls = false)
        {
            var (value, literal) = IsLiteral(right) ? (left, true) : (right, IsLiteral(left));
            while (value is Parenthesized { Wrapped: var inner })
                value = inner;
            if (!literal || (!calls && value is Length or IsNumeric or DatePart or CharIndex or PatIndex or Expressions.IsNullExpression or DateAdd))
                return Unit;
            if (batch is null || resolveColumnType is null || this.Cost >= HeavyFunction)
                return 0;
            var type = value.GetSqlType(batch, resolveColumnType);
            return type.PairClass == TypePairClass.Bit
                || (type.Category == SqlTypeCategory.String && (ReferenceEquals(value, left) ? right : left).GetSqlType(batch, resolveColumnType).Category == SqlTypeCategory.String) ? Unit : 0;

            static bool IsLiteral(Expression expression) => expression is not (VariableReference or CurrentTimeFunction) && IsRuntimeConstant(expression);
        }

        private readonly int CostOfConversionsTo(Expression operation, List<ExpressionNode?> operands)
        {
            if (batch is null || resolveColumnType is null || this.Cost >= HeavyFunction)
                return 0;
            var result = operation.GetSqlType(batch, resolveColumnType);
            var cost = 0;
            foreach (var operand in operands)
            {
                if (operand is Expression expression && !IsRuntimeConstant(expression))
                    cost += CostOfConversion(expression.GetSqlType(batch, resolveColumnType), result);
            }
            return cost;
        }

        // The first operand's.
        private readonly int CostOfConversion(List<ExpressionNode?> operands, SqlType to) =>
            batch is not null && resolveColumnType is not null && this.Cost < HeavyFunction && operands is [Expression operand, ..] && !IsRuntimeConstant(operand)
                ? CostOfConversion(operand.GetSqlType(batch, resolveColumnType), to)
                : 0;

        private static int CostOfConversion(SqlType from, SqlType to) =>
            from == to || (from.PairClass == to.PairClass && from.Category is SqlTypeCategory.String or SqlTypeCategory.Decimal) ? 0 : Unit;

        private readonly bool OperandsDiffer(List<ExpressionNode?> operands) =>
            batch is not null && resolveColumnType is not null && this.Cost < HeavyFunction && operands is [Expression left, Expression right]
            && left.GetSqlType(batch, resolveColumnType).PairClass != right.GetSqlType(batch, resolveColumnType).PairClass;
    }
}
