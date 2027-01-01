using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL Server's <c>CASE</c> expression in both forms: searched
/// (<c>CASE WHEN cond THEN r ... [ELSE r] END</c>) and simple
/// (<c>CASE input WHEN val THEN r ... [ELSE r] END</c>). Branches are
/// evaluated in source order; the first true predicate wins. UNKNOWN is
/// treated as exclude (same as WHERE) — no match at all and no ELSE
/// produces NULL of the result type.
/// </summary>
/// <remarks>
/// <para>
/// The simple form's <c>WHEN</c> compares <see cref="input"/> against each
/// branch's compare value through <see cref="BooleanExpression.CompareValuesPromoted"/>
/// using <c>=</c> semantics — so a NULL input vs a NULL compare value
/// yields UNKNOWN, not a match (matching SQL Server: <c>CASE NULL WHEN NULL ...</c>
/// falls through to ELSE).
/// </para>
/// <para>
/// Branch values are coerced to a single common type computed by
/// <see cref="SqlType.Promote"/> across all THEN / ELSE branches — matching
/// SQL Server's "all CASE branches share one result type" rule. The common
/// type is cached on the first <see cref="GetSqlType"/> call (which the
/// projection planner always makes) and used by <see cref="Run"/> to coerce
/// each matched branch's runtime value, so the projection schema and the
/// per-row output stay consistent. When <see cref="GetSqlType"/> hasn't been
/// called (e.g. CASE used purely as a comparison operand in WHERE),
/// <see cref="Run"/> returns the matched branch's runtime value uncoerced —
/// the comparison's <c>Promote</c> path handles type alignment from there.
/// </para>
/// <para>
/// When no branch matches and no ELSE is present, returns NULL of the
/// cached result type (or <see cref="SqlType.Int32"/> when the type cache
/// is unset). <see cref="RowEncoder"/>'s schema check passes through NULL
/// values regardless of the column's declared type.
/// </para>
/// </remarks>
internal sealed class CaseExpression : Expression
{
    private readonly Expression? input;

    public bool IsSimple => this.input is not null;

    public int BranchCount => this.thens.Length;

    private readonly BooleanExpression[]? searchedWhens;
    private readonly Expression[]? compareValues;
    private readonly Expression[] thens;
    private readonly Expression? elseBranch;

    /// <summary>
    /// Whether the simple form carries a NULL constant on one side of <em>every</em>
    /// <c>WHEN</c> comparison it stands for — the input folds to NULL, or every
    /// compare value does — which makes all of them UNKNOWN and leaves no arm
    /// reachable, so real runs the ELSE alone and drops the rest of the CASE
    /// with the comparisons. Probe-confirmed in both directions
    /// (<c>CASE CAST(NULL AS int) WHEN 7 / 0 THEN …</c> and
    /// <c>CASE 7 / 0 WHEN CAST(NULL AS int) THEN … WHEN NULL THEN …</c> both
    /// answer where the dropped operand alone raises), and so are its fences: a
    /// single non-NULL compare value beside the NULL one leaves the input
    /// standing (<c>CASE 7 / 0 WHEN CAST(NULL AS int) THEN 1 WHEN 5 THEN 2 …</c>
    /// is Msg 8134).
    /// <para>
    /// Settled while parsing because that is when real settles it: a NULL the
    /// <em>row</em> supplies doesn't skip the arms — <c>CASE nullcol WHEN 7 /
    /// zerocol …</c> is Msg 8134 on real, where
    /// <c>CASE CAST(NULL AS int) WHEN 7 / zerocol …</c> answers the ELSE.
    /// </para>
    /// </summary>
    private readonly bool noArmReachable;

    /// <summary>Whether the simple form's comparisons take a NULL for a value, as they do parsed under <c>ANSI_NULLS OFF</c> (probed 2026-12-30 against SQL Server 2025).</summary>
    private bool nullsCompare;

    private SqlType? cachedResultType;

    /// <summary>Which <c>WHEN</c> values convert beside a NULL (<see cref="BooleanExpression.ConvertsBesideNull"/>), settled by the first row.</summary>
    private bool[]? whensConvert;

    /// <summary>
    /// The arm real settled on while compiling — a THEN whose condition folds
    /// TRUE behind conditions that fold to something else, or the ELSE once
    /// every condition folds to something else — or null; its type can stand
    /// for the unified one (<see cref="Expression.SettledArmType"/>).
    /// </summary>
    internal Expression? SettledArm;

    private CaseExpression(
        Expression? input,
        BooleanExpression[]? searchedWhens,
        Expression[]? compareValues,
        Expression[] thens,
        Expression? elseBranch,
        bool noArmReachable)
    {
        this.input = input;
        this.searchedWhens = searchedWhens;
        this.compareValues = compareValues;
        this.thens = thens;
        this.elseBranch = elseBranch;
        this.noArmReachable = noArmReachable;
    }

    /// <summary>
    /// Builds a simple-form CASE programmatically — <c>CASE input WHEN
    /// compareValues[i] THEN thens[i] ... [ELSE elseBranch] END</c> — bypassing
    /// the token parser. Used by PIVOT desugaring, where each pivot column is
    /// <c>&lt;agg&gt;(CASE forCol WHEN value THEN argCol END)</c>; the
    /// simple-form <c>=</c> comparison aligns the value's type to the FOR
    /// column's via <see cref="BooleanExpression.CompareValuesPromoted"/>.
    /// </summary>
    internal static CaseExpression CreateSimple(Expression input, Expression[] compareValues, Expression[] thens, Expression? elseBranch) =>
        new(input, searchedWhens: null, compareValues, thens, elseBranch, noArmReachable: false);

    internal override bool ParallelSafe =>
        this.input?.ParallelSafe != false
        && this.elseBranch?.ParallelSafe != false
        && AllParallelSafe(this.thens)
        && (this.compareValues is null || AllParallelSafe(this.compareValues))
        && (this.searchedWhens is null || AllParallelSafe(this.searchedWhens));

    public override SqlValue Run(RuntimeContext runtime)
    {
        var raw = this.input is null ? FindSearchedMatch(runtime) : FindSimpleMatch(runtime);
        return this.cachedResultType is { } target ? raw.IsNull ? SqlValue.Null(target) : Cast.CoerceArm(raw, target, runtime.Batch) : raw;
    }

    private SqlValue FindSearchedMatch(RuntimeContext runtime)
    {
        for (var i = 0; i < this.searchedWhens!.Length; i++)
        {
            if (this.searchedWhens[i].Run(runtime) == true)
                return this.thens[i].Run(runtime);
        }
        return this.elseBranch is null ? SqlValue.Null(this.cachedResultType ?? SqlType.Int32) : this.elseBranch.Run(runtime);
    }

    private SqlValue FindSimpleMatch(RuntimeContext runtime)
    {
        // Every comparison settled UNKNOWN while compiling, so real drops the
        // input and the compare values with them and goes straight to the ELSE.
        if (!this.noArmReachable)
        {
            var inputValue = this.input!.Run(runtime);
            var whensConvert = this.whensConvert ??= Array.ConvertAll(this.compareValues!, when => BooleanExpression.ConvertsBesideNull(this.input, when, runtime.Batch));
            for (var i = 0; i < this.compareValues!.Length; i++)
            {
                var compareValue = this.compareValues[i].Run(runtime);
                if (this.nullsCompare && (inputValue.IsNull || compareValue.IsNull))
                {
                    if (inputValue.IsNull && compareValue.IsNull)
                        return this.thens[i].Run(runtime);
                    continue;
                }
                if (BooleanExpression.CompareValuesPromoted(inputValue, compareValue, "equal to", static (l, r) => l.Equals(r), convertsBesideNull: whensConvert[i]) == true)
                    return this.thens[i].Run(runtime);
            }
        }
        return this.elseBranch is null ? SqlValue.Null(this.cachedResultType ?? SqlType.Int32) : this.elseBranch.Run(runtime);
    }

    // THEN / ELSE branches share one result type. An untyped NULL branch is
    // typeless in SQL Server's resolution — it yields to the typed branches
    // rather than forcing its placeholder int type onto the whole expression
    // (`CASE WHEN … THEN 'x' ELSE NULL END` is nvarchar, not int) — and an
    // integer-literal branch sizes by digit count against a decimal sibling
    // (`CASE … 1 … 2.5` → numeric(2, 1)). Both rules live in PromoteValueArms.
    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        // The WHEN side binds too: a searched CASE carries whole predicates and
        // a simple one an implicit `=` per compare value, and real reports a
        // cross-collation conflict (or a legacy-LOB argument, or an unknown
        // column) in either while compiling.
        if (this.searchedWhens is { } whens)
        {
            foreach (var when in whens)
                when.Bind(batch, resolveColumnType);
        }
        else
        {
            var inputType = this.input!.GetSqlType(batch, resolveColumnType);
            foreach (var compareValue in this.compareValues!)
                BooleanExpression.RequireComparable(this.input, inputType, compareValue, compareValue.GetSqlType(batch, resolveColumnType), batch, "equal to");
        }

        var arms = this.elseBranch is null ? this.thens : [.. this.thens, this.elseBranch];
        var unified = PromoteValueArms(arms, batch, resolveColumnType, out var armTypes);
        this.cachedResultType = SettledArmType(this.SettledArm, unified, arms, armTypes);
        this.namingArm = FirstDecimalArm(arms, armTypes);
        return this.cachedResultType;
    }

    internal override string DebugDisplay() => "CASE ...";

    /// <summary>The value arms — every THEN and the ELSE — which a masked column reaches the result through.</summary>
    internal Expression?[] ValueArms => [.. this.thens, this.elseBranch];

    internal override ExpressionNode?[]? MaskValueChildren => this.ValueArms;

    /// <summary>The searched <c>CASE</c> another expression stands for.</summary>
    internal static CaseExpression Searched(BooleanExpression[] whens, Expression[] thens, Expression? elseBranch) =>
        new(input: null, whens, compareValues: null, thens, elseBranch is not null && IsUntypedNullLiteral(elseBranch) ? null : elseBranch, noArmReachable: false);

    // A simple CASE is the searched one of its comparisons, and an ELSE NULL
    // is none.
    internal override ExpressionNode? WrittenFor =>
        this.input is { } tested ? this.nullsCompare ? null : Searched(Array.ConvertAll(this.compareValues!, value => BooleanExpression.Equal(tested, value)), this.thens, this.elseBranch)
            : this.elseBranch is { } otherwise && IsUntypedNullLiteral(otherwise) ? Searched(this.searchedWhens!, this.thens, null)
            : null;

    internal override void Describe(NodeShape shape)
    {
        _ = shape.Child(this.input).Local(this.thens.Length);
        for (var i = 0; i < this.thens.Length; i++)
            _ = shape.Child(this.searchedWhens is { } whens ? whens[i] : this.compareValues![i]).Child(this.thens[i]);
        _ = shape.Child(this.elseBranch);
    }

    // A CASE its constant fold settles on one arm is that arm, when the arm
    // needs no conversion to the CASE's type.
    internal override Expression DescribedOperand(NullabilityContext context) =>
        this.SettledArm?.DescribedOperand(context) is Reference column && SameDescribedType(context.TypeOf(column), context.TypeOf(this)) ? column : this;

    // Non-null iff every surviving THEN and the ELSE (or the implicit
    // ELSE NULL) is non-null — proving exhaustive WHEN coverage is
    // intractable, so real's projection rule is the OR over arms.
    // "Surviving" is the constant fold real runs first: a branch whose
    // condition folds to a constant either becomes the whole answer (TRUE) or
    // drops out (FALSE / UNKNOWN), which is what makes
    // `CASE WHEN 1 = 1 THEN <not null col> END` NOT NULL despite carrying no
    // ELSE, and `CASE WHEN 1 = 2 THEN 5 END` nullable despite carrying no
    // nullable arm.
    // A surviving arm also answers for the conversion the branch unification
    // put on it (Expression.ArmConversionIsNullable).
    internal override bool ResultIsNullable(NullabilityContext context)
    {
        var promoted = context.TypeOf(this);
        if (FoldsIntoMaxConstant(this.SettledArm, this.ValueArms, promoted, context))
            return true;
        for (var i = 0; i < this.thens.Length; i++)
        {
            if (TryFoldWhen(context, i, out var branchTaken))
            {
                if (branchTaken)
                    return this.thens[i].ResultIsNullable(context) || ArmConversionIsNullable(this.thens[i], promoted, context);
                continue;
            }

            if (this.thens[i].ResultIsNullable(context) || ArmConversionIsNullable(this.thens[i], promoted, context))
                return true;
        }
        // Missing ELSE = implicit NULL = nullable; explicit ELSE delegates.
        return this.elseBranch is null
            || this.elseBranch.ResultIsNullable(context)
            || ArmConversionIsNullable(this.elseBranch, promoted, context);
    }

    // A branch whose condition folds FALSE or UNKNOWN drops out, condition and
    // all; one that folds TRUE takes every branch after it, the ELSE included.
    // A simple CASE compares with `=`, so a constant NULL on either side is
    // UNKNOWN whatever the other holds, and once every branch has dropped out
    // the CASE is its ELSE and the input is unread too.
    internal override void AddFoldedAwayOperands(NullabilityContext context, HashSet<ExpressionNode> foldedAway)
    {
        var nullInput = this.input is not null && context.TryFold(this.input, out var inputValue) && inputValue.IsNull;
        var everyBranchDropped = true;
        for (var i = 0; i < this.thens.Length; i++)
        {
            if (nullInput || (this.compareValues is { } values && context.TryFold(values[i], out var compared) && compared.IsNull))
            {
                FoldAway(i);
                continue;
            }
            if (!TryFoldWhen(context, i, out var branchTaken))
            {
                everyBranchDropped = false;
                continue;
            }
            if (!branchTaken)
            {
                FoldAway(i);
                continue;
            }
            for (var j = i + 1; j < this.thens.Length; j++)
                FoldAway(j);
            if (this.elseBranch is not null)
                _ = foldedAway.Add(this.elseBranch);
            return;
        }

        if (everyBranchDropped && this.input is not null)
            _ = foldedAway.Add(this.input);

        void FoldAway(int branch)
        {
            _ = foldedAway.Add(this.searchedWhens is { } whens ? whens[branch] : this.compareValues![branch]);
            _ = foldedAway.Add(this.thens[branch]);
        }
    }

    /// <summary>
    /// Folds branch <paramref name="index"/>'s condition when real would have:
    /// a searched form's whole predicate, or a simple form's implicit
    /// <c>input = compareValues[index]</c> over two constants.
    /// </summary>
    private bool TryFoldWhen(NullabilityContext context, int index, out bool branchTaken)
    {
        if (this.searchedWhens is { } whens)
            return context.TryFoldCondition(whens[index], out branchTaken);

        branchTaken = false;
        if (!context.TryFold(this.input!, out var inputValue)
            || !context.TryFold(this.compareValues![index], out var compareValue))
        {
            return false;
        }

        try
        {
            branchTaken = this.nullsCompare
                ? BooleanExpression.EqualTreatingNullAsValue(inputValue, compareValue, "equal to")
                : BooleanExpression.CompareValuesPromoted(inputValue, compareValue, "equal to", static (l, r) => l.Equals(r)) == true;
            return true;
        }
        catch (Exception e) when (e is SimulatedSqlException or NotSupportedException)
        {
            // An incomparable pair leaves the branch unfolded; the statement's
            // own evaluation is what reports it.
            return false;
        }
    }

    // Named by the first decimal-family value arm (a THEN or the ELSE), which
    // binding settles; the WHEN conditions don't produce the result value.
    private Expression? namingArm;

    internal override bool ResultReportsNumeric => this.namingArm?.ResultReportsNumeric ?? false;

    internal override Schemas.AliasType? ResultAliasType => SharedAliasType([.. this.thens, this.elseBranch]);

    internal override XmlTyping ResultXmlTyping => SharedXmlTyping([.. this.thens, this.elseBranch]);

    /// <summary>
    /// Parses a CASE expression. Entered with
    /// <see cref="ParserContext.Token"/> on the <c>CASE</c> keyword;
    /// dispatches to searched form (when the token after <c>CASE</c> is
    /// <c>WHEN</c>) or simple form (otherwise — parses the input expression
    /// first). Both forms require at least one WHEN clause and a closing
    /// <c>END</c>; the cursor is left on <c>END</c> per the lookahead
    /// contract that <see cref="Expression.Parse"/>'s binary loop expects.
    /// </summary>
    public static CaseExpression ParseCase(ParserContext context)
    {
        // SQL Server caps CASE / IIF lexical nesting at ten levels (Msg 125,
        // State 4 for CASE). The count wraps the entire CASE parse so nesting
        // in a WHEN condition counts the same as in a THEN / ELSE result, and
        // it persists across a scalar-subquery boundary (both probe-confirmed).
        if (++context.CaseDepth > ParserContext.MaxCaseNestingDepth)
            throw SimulatedSqlException.CaseExpressionsNestedTooDeeply(4);

        // Real folds a CASE whose conditions and arms are all constant, so
        // `ORDER BY CASE WHEN 1 = 1 THEN 1 ELSE 2 END` is Msg 408 while any
        // column, variable or subquery inside it sorts (probe-confirmed).
        // IIF reaches the same treatment through the built-in dispatcher.
        using var foldable = ParserScope.Enter(ref context.FoldableArguments, true);
        using var caseLevel = EnterExpressionLevels(context, 1);
        try
        {
            var parsed = ParseCaseBody(context);
            if (context.FoldableArguments)
                parsed.FoldedOverConstantArguments = true;
            return parsed;
        }
        finally
        {
            context.CaseDepth--;
        }
    }

    /// <summary>
    /// Settles which arms real can see are unreachable while compiling, the
    /// step every rule below rides on. An arm is unreachable when its own
    /// condition folds to something other than TRUE, or when an earlier arm's
    /// folds to TRUE — and once any arm's does, every later arm and the ELSE go
    /// with it, whatever the arms before it did.
    /// <para>
    /// Returns whether the walk settled <em>every</em> condition it passed, so
    /// the caller can tell "the ELSE is the answer" (nothing decided TRUE, all
    /// decided) from "nothing decided yet". <paramref name="takenArm"/> is the
    /// arm real knows wins, or -1; <paramref name="elseDropped"/> is set once
    /// any arm decided TRUE.
    /// </para>
    /// </summary>
    private static bool DecideArms(
        Expression? input,
        List<BooleanExpression>? searchedWhens,
        List<Expression>? compareValues,
        ParserContext context,
        bool[] armDropped,
        out int takenArm,
        out bool elseDropped)
    {
        takenArm = -1;
        elseDropped = false;
        var inputIsConstant = false;
        SqlValue inputValue = default;
        if (input is not null)
            inputIsConstant = ConstantFolding.TryFold(input, context, out inputValue);

        var allDecided = true;
        for (var i = 0; i < armDropped.Length; i++)
        {
            if (elseDropped)
            {
                armDropped[i] = true;
                continue;
            }

            var condition = input is null
                ? ConstantFolding.TryFoldPredicate(searchedWhens![i], context, out var folded) ? folded == true : null
                : FoldSimpleCondition(inputIsConstant, inputValue, compareValues![i], context);
            if (condition is null)
            {
                allDecided = false;
            }
            else if (condition == true)
            {
                elseDropped = true;
                if (allDecided)
                    takenArm = i;
            }
            else
            {
                armDropped[i] = true;
            }
        }
        return allDecided;
    }

    /// <summary>
    /// Folds one simple-form <c>WHEN</c>'s implicit <c>input = compareValue</c>.
    /// A NULL constant on either side settles it UNKNOWN without the other side
    /// folding at all, which is how real settles
    /// <c>CASE &lt;bad&gt; WHEN CAST(NULL AS int) THEN … WHEN NULL THEN …</c>;
    /// one live compare value beside the NULL one leaves the input standing.
    /// </summary>
    private static bool? FoldSimpleCondition(bool inputIsConstant, SqlValue inputValue, Expression compareValue, ParserContext context)
    {
        var nullsCompare = !context.Connection.AnsiNulls;
        if (inputIsConstant && inputValue.IsNull && !nullsCompare)
            return false;
        if (!ConstantFolding.TryFold(compareValue, context, out var candidate))
            return null;
        if (candidate.IsNull && !nullsCompare)
            return false;
        if (!inputIsConstant)
            return null;
        try
        {
            return nullsCompare
                ? BooleanExpression.EqualTreatingNullAsValue(inputValue, candidate, "equal to")
                : BooleanExpression.CompareValuesPromoted(inputValue, candidate, "equal to", static (l, r) => l.Equals(r)) == true;
        }
        catch (Exception e) when (e is SimulatedSqlException or NotSupportedException)
        {
            // An incomparable pair leaves the arm standing; the statement's own
            // evaluation is what reports it.
            return null;
        }
    }

    /// <summary>
    /// Stops the aggregate pass evaluating an unreachable arm's aggregates.
    /// Real picks the arm while compiling and everything the arms it dropped
    /// carried goes with them — including an aggregate, which is otherwise
    /// evaluated per row whether or not the arm holding it can be reached
    /// (<c>SELECT CASE 23 WHEN -38 THEN COUNT(7 / 0) ELSE 2 END</c> answers 2
    /// on real, and does so even where the argument reads a column). The
    /// aggregate stays registered — see
    /// <see cref="AggregateExpression.OperandUnreachable"/> for why. The fence
    /// is that the arm's condition has to be settled while compiling: an arm
    /// real decides per row keeps its aggregates, so
    /// <c>CASE WHEN col = 1 THEN SUM(7 / 0) ELSE 2 END</c> raises there as it
    /// does here.
    /// </summary>
    /// <param name="collector">The enclosing query's aggregate list, or null outside one.</param>
    /// <param name="bounds">
    /// Collector counts sampled before each arm and before the ELSE, plus the
    /// count after the whole CASE — so entry <c>i</c> bounds arm <c>i</c>'s own
    /// registrations.
    /// </param>
    /// <param name="unreachable">Which of the <paramref name="bounds"/> intervals real settled as unreachable.</param>
    private static void MarkUnreachableAggregates(List<AggregateExpression>? collector, int[] bounds, bool[] unreachable)
    {
        if (collector is null)
            return;
        for (var i = 0; i < unreachable.Length; i++)
        {
            if (!unreachable[i])
                continue;
            for (var j = bounds[i]; j < bounds[i + 1]; j++)
                collector[j].OperandUnreachable = true;
        }
    }

    private static CaseExpression ParseCaseBody(ParserContext context)
    {
        context.MoveNextRequired();

        Expression? input = null;
        if (context.Token is not ReservedKeyword { Keyword: Keyword.When })
            input = Expression.Parse(context);

        if (context.Token is not ReservedKeyword { Keyword: Keyword.When })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // Real binds every condition before any result, and a simple CASE's
        // input once per WHEN it is compared in.
        var report = context.Batch.BindErrors;
        var inputSpan = input is null ? null : report?.SpanOf(input);
        List<(int Start, int End)>? resultSpans = report is null ? null : [];
        var thens = new List<Expression>();
        var searchedWhensList = input is null ? new List<BooleanExpression>() : null;
        var compareValuesList = input is not null ? new List<Expression>() : null;
        // Where each arm's — then the ELSE's — aggregate registrations start,
        // so the unreachable ones can be withdrawn once the arm walk settles.
        var aggregateBounds = new List<int>();

        while (context.Token is ReservedKeyword { Keyword: Keyword.When })
        {
            aggregateBounds.Add(context.AggregateCollector?.Count ?? 0);
            if (inputSpan is { } echoed && thens.Count > 0 && report!.Covers(context.Token))
                report.Echo(echoed.Start, echoed.End, context.Token.StartIndex);
            context.MoveNextRequired();

            if (input is null)
                searchedWhensList!.Add(BooleanExpression.Parse(context));
            else
                compareValuesList!.Add(Expression.Parse(context));

            if (context.Token is not ReservedKeyword { Keyword: Keyword.Then })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            var resultStart = context.Token.StartIndex;
            context.MoveNextRequired();

            thens.Add(Expression.Parse(context));
            resultSpans?.Add((resultStart, context.Token?.StartIndex ?? int.MaxValue));
        }
        if (resultSpans is not null && report!.Covers(context.Token))
        {
            foreach (var (start, end) in resultSpans)
                report.Defer(start, end, context.Token!.StartIndex);
        }

        aggregateBounds.Add(context.AggregateCollector?.Count ?? 0);
        Expression? elseBranch = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Else })
        {
            context.MoveNextRequired();
            elseBranch = Expression.Parse(context);
        }
        aggregateBounds.Add(context.AggregateCollector?.Count ?? 0);

        // Real SQL Server fires Msg 8133 at compile time when every result
        // expression — every THEN body, plus the explicit ELSE if present
        // (absent ELSE = implicit NULL) — is a bare NULL literal. A typed
        // NULL (e.g. `CAST(NULL AS int)`) satisfies the rule because its
        // type isn't ambiguous. Probe-confirmed against SQL Server 2025.
        var anyTypedBranch = elseBranch is not null && !IsBareNullLiteral(elseBranch);
        for (var i = 0; !anyTypedBranch && i < thens.Count; i++)
            anyTypedBranch = !IsBareNullLiteral(thens[i]);

        if (context.Token is not ReservedKeyword { Keyword: Keyword.End })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (!anyTypedBranch)
            throw SimulatedSqlException.AllResultsInCaseAreNull();

        var armDropped = new bool[thens.Count];
        var allDecided = DecideArms(input, searchedWhensList, compareValuesList, context, armDropped, out var takenArm, out var elseDropped);
        bool[] unreachable = [.. armDropped, elseDropped];
        MarkUnreachableAggregates(context.AggregateCollector, [.. aggregateBounds], unreachable);

        var parsed = new CaseExpression(
            input,
            input is null ? Array.ConvertAll([.. searchedWhensList!], BooleanExpression.AsWrittenCondition) : null,
            input is not null ? [.. compareValuesList!] : null,
            [.. thens],
            elseBranch,
            // Real drops the input and the compare values with the arms when it
            // can see none of them matches, and runs the ELSE alone.
            noArmReachable: input is not null && allDecided && takenArm < 0)
        {
            SettledArm = allDecided ? takenArm >= 0 ? thens[takenArm] : elseBranch : null,
            nullsCompare = !context.Connection.AnsiNulls,
        };
        // Real folds the whole CASE to a constant whenever the arm it settled
        // on is one — even where an arm it dropped reads a column or an
        // aggregate, which is what makes `ORDER BY CASE 1 WHEN 1 THEN 5 ELSE
        // col END` Msg 408 while `ORDER BY CASE 1 WHEN 1 THEN col ELSE 5 END`
        // sorts (both probe-confirmed).
        if (allDecided
            && (takenArm >= 0
                ? thens[takenArm].IsWrittenConstant
                : elseBranch is null || elseBranch.IsWrittenConstant))
        {
            parsed.FoldedOverConstantArguments = true;
        }
        return parsed;
    }
}
