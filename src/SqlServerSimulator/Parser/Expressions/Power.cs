using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>POWER(base, exponent)</c>: result type is the (post-widen) type
/// of <c>base</c> regardless of <c>exponent</c>'s type — probe-confirmed
/// against SQL Server 2025 (2026-05-09): <c>POWER(int, float) → int</c>
/// (with truncation toward zero). An exact-numeric base widens its precision
/// to 38 while keeping its scale so the exponentiated magnitude fits
/// (probe-confirmed 2026-07-22): <c>POWER(2.0, 10) → numeric(38, 1)</c> —
/// see <see cref="MathScalars.PowerResult"/>.
/// String operands on either side implicit-cast to <c>float</c> via
/// <see cref="MathScalars.CoerceImplicit"/> (probe-confirmed 2026-05-22:
/// <c>POWER('2', 3) → float</c>, <c>POWER(2, '3') → int</c> — the first
/// arg drives the result type via the same widen rule). Negative
/// <c>base</c> with fractional <c>exponent</c> raises Msg 3623;
/// <c>POWER(0, negative)</c> raises Msg 8134 (divide by zero); int-result
/// overflow raises Msg 232.
/// </summary>
internal sealed class Power : MathFunction
{
    private readonly Expression baseExpr;
    private readonly Expression exponent;

    public Power(ParserContext context)
    {
        this.baseExpr = MathScalars.FloatForBareNull(Parse(context));
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.exponent = Parse(context.MoveNextRequiredReturnSelf());
    }

    protected override SqlValue Compute(RuntimeContext runtime, ref SqlType resultType)
    {
        var b = MathScalars.CoerceImplicit(this.baseExpr.Run(runtime));
        resultType = MathScalars.PowerResult(b.Type);
        if (b.IsNull) return SqlValue.Null(resultType);
        var e = MathScalars.CoerceImplicit(this.exponent.Run(runtime));
        if (e.IsNull) return SqlValue.Null(resultType);

        var bd = MathScalars.AsDouble(b);
        var ed = MathScalars.AsDouble(e);

        if (bd == 0 && ed < 0)
            throw SimulatedSqlException.DivideByZero();
        if (bd < 0 && ed != Math.Truncate(ed))
            throw SimulatedSqlException.InvalidFloatingPointOperation();

        var raw = Math.Pow(bd, ed);
        // An infinite intermediate is reported against float, whatever the
        // declared result type — real gives Msg 8115 naming float for
        // POWER(2, 10000) even though the result type is int
        // (probe-confirmed 2026-07-31). A finite value out of the result
        // type's range is the type-specific Msg 232 below.
        return double.IsInfinity(raw)
            ? throw SimulatedSqlException.ArithmeticOverflow("float")
            : resultType.Category switch
            {
                SqlTypeCategory.Approximate => SqlValue.FromDouble(raw),
                SqlTypeCategory.Decimal or SqlTypeCategory.Money => MathScalars.FromDoubleAsDecimalOrMoney(resultType, raw, convertsFromFloat: true),
                _ => CoerceIntegerResult(raw, resultType),
            };
    }

    /// <summary>
    /// An out-of-range result reports differently per type, probe-confirmed
    /// 2026-07-31 and not obviously principled: a <c>bigint</c> result gives
    /// Msg 8115 naming the type, while an <c>int</c> result gives the
    /// value-bearing Msg 232. An infinite intermediate is handled before this
    /// and names <c>float</c> either way.
    /// </summary>
    private static SqlValue CoerceIntegerResult(double raw, SqlType resultType) => resultType == SqlType.BigInt
        // 2^63 is the first double past bigint's range: long.MaxValue reads as
        // it, so the bound is written out (POWER(CAST(2 AS bigint), 63) is
        // Msg 8115, probed 2026-10-01 against SQL Server 2025).
        ? raw is < -9223372036854775808.0 or >= 9223372036854775808.0
            ? throw SimulatedSqlException.ArithmeticOverflow("bigint")
            : SqlValue.FromInt64((long)raw)
        : raw is < int.MinValue or > int.MaxValue
            ? throw SimulatedSqlException.ArithmeticOverflowForType("int", raw, state: 3)
            : SqlValue.FromInt32((int)raw);

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.exponent, SqlType.Float, batch, resolveColumnType);
        return MathScalars.PowerResult(AssignmentRules.ArgumentType(this.baseExpr, SqlType.Float, batch, resolveColumnType));
    }

    // POWER's result takes the base's type, so it carries the base's name
    // (the exponent doesn't contribute): POWER(2.0, 10) → numeric.
    internal override bool ResultReportsNumeric => this.baseExpr.ResultReportsNumeric;

    internal override string DebugDisplay() => $"POWER({this.baseExpr.DebugDisplay()}, {this.exponent.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.baseExpr).Child(this.exponent);
}
