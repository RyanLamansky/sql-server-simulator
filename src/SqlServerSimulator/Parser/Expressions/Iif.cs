using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>IIF(condition, true_value, false_value)</c>: shorthand for the
/// equivalent searched <c>CASE WHEN condition THEN true_value ELSE false_value END</c>.
/// Result type is the joint promotion of the two value arms (matching
/// CASE's branch-type-unification rule); UNKNOWN condition routes to the
/// false arm (probe-confirmed against SQL Server 2025). EF Core 10 emits
/// <c>IIF</c> for ternary <c>?:</c> in projection expressions.
/// </summary>
internal sealed class Iif : Expression
{
    // Assigned in ParseBody (invoked from the ctor inside the CASE-depth
    // try/finally), so these can't be readonly.
    private BooleanExpression condition = null!;
    private Expression trueValue = null!;
    private Expression falseValue = null!;
    private SqlType? cachedResultType;

    /// <summary>The arm a condition real folds selects while compiling, else null (see <see cref="Expression.SettledArmType"/>).</summary>
    internal Expression? SettledArm;

    public Iif(ParserContext context)
    {
        // IIF desugars to a searched CASE and shares its ten-level nesting cap
        // (Msg 125), but reports State 2 rather than CASE's State 4 — the state
        // identifies the construct being entered at the eleventh level
        // (probe-confirmed 2026-07-18). The counter is shared with CASE via
        // ParserContext.CaseDepth, so mixed CASE/IIF nesting accumulates.
        if (++context.CaseDepth > ParserContext.MaxCaseNestingDepth)
            throw SimulatedSqlException.CaseExpressionsNestedTooDeeply(2);
        try
        {
            ParseBody(context);
        }
        finally
        {
            context.CaseDepth--;
        }
    }

    private void ParseBody(ParserContext context)
    {
        // A condition that isn't a predicate is reported near IIF's own
        // opening parenthesis, whatever follows it (probed 2026-09-26 against
        // SQL Server 2025) — save a stray `(` ending the value, which is the
        // syntax error at it, as inside any parentheses (`IIF([abs](1) = 1, …)`,
        // probed 2026-10-01).
        // An empty argument list is a missing condition (probed 2026-10-15).
        if (context.Token is Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.NonBooleanInConditionContext("(");
        try
        {
            this.condition = BooleanExpression.Parse(context);
        }
        catch (SimulatedSqlException error) when (error.Number == 4145)
        {
            throw context.Token is Tokens.Operator { Character: '(' }
                ? SimulatedSqlException.SyntaxErrorNear(context)
                : SimulatedSqlException.NonBooleanInConditionContext("(");
        }
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.trueValue = Parse(context.MoveNextRequiredReturnSelf());
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.falseValue = Parse(context.MoveNextRequiredReturnSelf());

        // IIF desugars to a searched CASE in SQL Server, so Msg 8133 fires
        // when both value arms are bare NULL literals — probe-confirmed
        // against SQL Server 2025 (verbatim CASE wording, not an IIF-specific
        // message). A single typed NULL (`CAST(NULL AS int)`) on either arm
        // satisfies the rule.
        if (IsBareNullLiteral(this.trueValue) && IsBareNullLiteral(this.falseValue))
            throw SimulatedSqlException.AllResultsInCaseAreNull();

        // An UNKNOWN condition takes the false arm, as at run time.
        if (ConstantFolding.TryFoldPredicate(this.condition, context, out var folded))
            this.SettledArm = folded == true ? this.trueValue : this.falseValue;
        this.condition = BooleanExpression.AsWrittenCondition(this.condition);
    }

    internal override bool ParallelSafe => this.condition.ParallelSafe && this.trueValue.ParallelSafe && this.falseValue.ParallelSafe;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var picked = this.condition.Run(runtime) == true
            ? this.trueValue.Run(runtime)
            : this.falseValue.Run(runtime);
        return this.cachedResultType is not { } target || picked.Type == target ? picked
            : picked.IsNull ? SqlValue.Null(target)
            : Cast.CoerceArm(picked, target, runtime.Batch);
    }

    // Shares CASE's branch-type unification: an untyped-NULL arm yields to the
    // typed arm (`IIF(c, NULL, 'x')` → varchar) and an integer-literal arm
    // sizes by digit count against a decimal sibling — via PromoteValueArms.
    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        this.condition.Bind(batch, resolveColumnType);
        Expression[] arms = [this.trueValue, this.falseValue];
        var unified = PromoteValueArms(arms, batch, resolveColumnType, out var armTypes);
        this.cachedResultType = SettledArmType(this.SettledArm, unified, arms, armTypes);
        this.namingArm = FirstDecimalArm(arms, armTypes);
        return this.cachedResultType;
    }

    // A CASE its constant fold settles on one arm is that arm, when the arm
    // needs no conversion to the CASE's type.
    internal override Expression DescribedOperand(NullabilityContext context) =>
        this.SettledArm?.DescribedOperand(context) is Reference column && SameDescribedType(context.TypeOf(column), context.TypeOf(this)) ? column : this;

    // IIF desugars to a searched CASE, so it inherits CASE's metadata rule: the
    // result is NOT NULL only when both value arms are non-null (probe-confirmed
    // against SQL Server 2025; exposed by go-mssqldb / tedious COLMETADATA
    // fNullable) — unless the condition is one real folds, which leaves only
    // the arm it selects (`IIF(1 = 1, 5, NULL)` is NOT NULL, `IIF(1 = 2, 5, NULL)`
    // nullable).
    // A surviving arm also answers for the conversion the arm unification put
    // on it (Expression.ArmConversionIsNullable).
    internal override bool ResultIsNullable(NullabilityContext context)
    {
        var promoted = context.TypeOf(this);
        if (FoldsIntoMaxConstant(this.SettledArm, this.ValueArms, promoted, context))
            return true;
        if (context.TryFoldCondition(this.condition, out var branchTaken))
        {
            var taken = branchTaken ? this.trueValue : this.falseValue;
            return taken.ResultIsNullable(context) || ArmConversionIsNullable(taken, promoted, context);
        }

        return this.trueValue.ResultIsNullable(context)
            || this.falseValue.ResultIsNullable(context)
            || ArmConversionIsNullable(this.trueValue, promoted, context)
            || ArmConversionIsNullable(this.falseValue, promoted, context);
    }

    internal override void AddFoldedAwayOperands(NullabilityContext context, HashSet<ExpressionNode> foldedAway)
    {
        if (context.TryFoldCondition(this.condition, out var branchTaken))
            _ = foldedAway.Add(branchTaken ? this.falseValue : this.trueValue);
    }

    private Expression? namingArm;

    internal override bool ResultReportsNumeric => this.namingArm?.ResultReportsNumeric ?? false;

    internal override Schemas.AliasType? ResultAliasType => SharedAliasType(this.trueValue, this.falseValue);

    internal override XmlTyping ResultXmlTyping => SharedXmlTyping(this.trueValue, this.falseValue);

    internal override string DebugDisplay() => $"IIF(..., {this.trueValue.DebugDisplay()}, {this.falseValue.DebugDisplay()})";

    /// <summary>The two value arms, which a masked column reaches the result through.</summary>
    internal Expression?[] ValueArms => [this.trueValue, this.falseValue];

    internal override ExpressionNode? WrittenFor => CaseExpression.Searched([this.condition], [this.trueValue], this.falseValue);

    internal override void Describe(NodeShape shape) => shape.Child(this.condition).Child(this.trueValue).Child(this.falseValue);
}
