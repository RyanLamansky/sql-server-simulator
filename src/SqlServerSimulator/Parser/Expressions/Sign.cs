using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>SIGN(numeric)</c>: returns -1, 0, or 1 depending on the input's
/// sign. Result type matches the input (with tinyint / smallint widening
/// to int); decimal returns a same-type decimal where the value is one of
/// -1.0…, 0, or 1.0…; float returns float; bigint returns bigint.
/// </summary>
internal sealed class Sign(ParserContext context) : Expression
{
    private readonly Expression source = MathScalars.FloatForBareNull(Parse(context));

    internal override bool ParallelSafe => this.source.ParallelSafe;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var v = MathScalars.CoerceImplicit(this.source.Run(runtime));
        var resultType = ResultType(v.Type);
        return v.IsNull ? SqlValue.Null(resultType) : resultType.Category switch
        {
            SqlTypeCategory.Integer => MathScalars.PromoteInteger(resultType, Math.Sign(MathScalars.AsLong(v))),
            SqlTypeCategory.Decimal or SqlTypeCategory.Money => MathScalars.FromDecimal38OrMoney(resultType, Decimal38.FromInt32(MathScalars.AsDecimal38OrMoney(v).Sign)),
            SqlTypeCategory.Approximate => SqlValue.FromDouble(Math.Sign(MathScalars.AsDouble(v))),
            _ => throw new NotSupportedException($"SIGN doesn't support {v.Type}.")
        };
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
        => ResultType(AssignmentRules.ArgumentType(this.source, SqlType.Float, batch, resolveColumnType));

    // A decimal of digits past the point alone gets one ahead of it, for the 1
    // (probed 2026-12-30 against SQL Server 2025: SIGN(0.1) is numeric(2, 1)).
    private static SqlType ResultType(SqlType input) =>
        MathScalars.WidenForResult(input) is var widened && widened is DecimalSqlType d && d.precision == d.scale
            ? SqlType.GetDecimal(Math.Min(d.precision + 1, Decimal38.MaxPrecision), Math.Min((int)d.scale, Decimal38.MaxPrecision - 1))
            : widened;

    internal override bool ResultReportsNumeric => this.source.ResultReportsNumeric;

    internal override bool ResultIsNullable(NullabilityContext context) => this.source.ResultIsNullable(context);

    internal override string DebugDisplay() => $"SIGN({this.source.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.source);
}
