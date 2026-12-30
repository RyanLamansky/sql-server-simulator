using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>ISNULL(check, replacement)</c>: returns the first argument if it
/// isn't NULL, otherwise the second argument coerced to the first's type.
/// Distinct from 2-arg <c>COALESCE</c>: <c>COALESCE</c> picks a joint-promoted
/// result type across all operands, while <c>ISNULL</c> fixes the result
/// type (and length / precision) to the first argument's declared type —
/// the second is always coerced to match. Probe-confirmed against
/// SQL Server 2025: <c>ISNULL(varchar(5), 'longerstring')</c> truncates the
/// fallback to 5 characters; <c>ISNULL(int_null, '42')</c> parses the string
/// fallback through int's CAST path; <c>ISNULL(int_null, 'abc')</c> raises
/// Msg 245 at runtime when the parse fails, and an out-of-range fallback
/// raises CAST's own Msg 220. Wrong arity
/// (1 or 3+ arguments) raises Msg 174.
/// </summary>
internal sealed class IsNullExpression : Expression
{
    internal readonly Expression Check;
    internal readonly Expression Replacement;
    private SqlType? cachedResultType;

    public IsNullExpression(ParserContext context)
    {
        this.Check = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.FunctionRequiresNArguments("isnull", 2);
        this.Replacement = Parse(context.MoveNextRequiredReturnSelf());
        if (context.Token is not Tokens.Operator { Character: ',' })
            return;

        // Real reads the whole argument list before counting it, so a
        // malformed surplus argument is its syntax error rather than Msg 174.
        while (context.Token is Tokens.Operator { Character: ',' })
            _ = Parse(context.MoveNextRequiredReturnSelf());
        throw SimulatedSqlException.FunctionRequiresNArguments("isnull", 2);
    }

    internal override bool ParallelSafe => this.Check.ParallelSafe && this.Replacement.ParallelSafe;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var primary = this.Check.Run(runtime);
        if (!primary.IsNull)
            return primary;
        var fallback = this.Replacement.Run(runtime);
        // A FROM-less SELECT runs its projection before typing it, so the
        // cached type may not be set yet; the check's own NULL carries it.
        var target = this.cachedResultType ?? (IsUntypedNullLiteral(this.Check) ? null : primary.Type);
        return target is not null && fallback.Type != target ? Cast.CoerceToDeclared(fallback, target) : fallback;
    }

    // ISNULL fixes the result to the FIRST argument's type — but an untyped
    // NULL first argument yields to the replacement's type (`ISNULL(NULL, 'z')`
    // is varchar, matching real, not the int a bare NULL's placeholder would
    // force). ISNULL does not joint-promote, so no digit-count sizing applies
    // (`ISNULL(1, 2.5)` stays int).
    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (IsUntypedNullLiteral(this.Check))
            return this.cachedResultType = this.Replacement.GetSqlType(batch, resolveColumnType);
        var t = this.Check.GetSqlType(batch, resolveColumnType);
        // The replacement converts to the check's type the way an assignment
        // does, so it's the one-way assignment rule that refuses a pair rather
        // than the unification CASE and COALESCE apply (probed 2026-09-24:
        // ISNULL(<decimal>, <datetime>) is Msg 257 where COALESCE answers).
        var replacementType = this.Replacement.GetSqlType(batch, resolveColumnType);
        _ = UndeclaredParameterDeduction.NoteExact(this.Check, replacementType);
        AssignmentRules.RequireAssignable(this.Replacement, replacementType, t, this.Check);
        this.namingArm = FirstDecimalArm([this.Check, this.Replacement], [t, replacementType]);
        return this.cachedResultType = t;
    }

    internal override string DebugDisplay() => $"ISNULL({this.Check.DebugDisplay()}, {this.Replacement.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.Check).Child(this.Replacement);

    // ISNULL(x, y) is non-null iff EITHER operand is non-null: a non-null x
    // short-circuits, otherwise the result is the (possibly-non-null) y. Over
    // an xml or json check real reports the result nullable whatever the
    // replacement (probed 2026-10-02 against SQL Server 2025), and over a MAX
    // one where the replacement converts to it from another family:
    // ISNULL(v, 0) but not ISNULL(v, N'x') (probed 2026-12-30).
    internal override bool ResultIsNullable(NullabilityContext context) =>
        this.Check.ResultIsNullable(context)
        && (this.Replacement.ResultIsNullable(context) || context.TypeOf(this.Check) switch
        {
            XmlSqlType or JsonSqlType => true,
            var type when StringConcat.IsMaxForm(type) => IsBinary(context.TypeOf(this.Replacement)) != IsBinary(type)
                || SqlType.IsStringCategory(context.TypeOf(this.Replacement)) != SqlType.IsStringCategory(type),
            _ => false,
        });

    private static bool IsBinary(SqlType type) => type is VarbinarySqlType or BinarySqlType or ImageSqlType;

    private Expression? namingArm;

    // Named by the check when it is decimal-family, as the result type is.
    internal override bool ResultReportsNumeric => this.namingArm?.ResultReportsNumeric ?? this.Replacement.ResultReportsNumeric;

    // The result is the checked operand's type, alias and all.
    internal override Schemas.AliasType? ResultAliasType => this.Check.ResultAliasType;

    // ISNULL takes its first argument's typing, an untyped one included
    // (probed 2026-10-15 against SQL Server 2025).
    internal override XmlTyping ResultXmlTyping => this.Check.ResultXmlTyping;
}
