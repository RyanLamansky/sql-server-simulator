using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>DEGREES(numeric)</c>: converts radians to degrees by multiplying
/// by <c>180/pi</c>. Result type is type-preserving with one tweak relative
/// to the shared math-scalar widening: <c>decimal(p, s)</c> widens to
/// <c>decimal(38, max(s, 18))</c> rather than preserving — probe-confirmed
/// against SQL Server 2025 (2026-05-10). All other categories follow
/// <see cref="MathScalars.WidenForResult"/>: tinyint / smallint / int → int,
/// bigint → bigint, real / bit → float, smallmoney → money, money / float
/// preserved.
/// </summary>
/// <remarks>
/// The integer arm truncates toward zero after the float multiplication
/// (<c>DEGREES(360)</c> → <c>20626</c> from <c>20626.48...</c>). Out-of-range
/// integer results raise Msg 8115 with the result type's family name —
/// e.g. <c>DEGREES(2147483646)</c> overflows the int target.
/// </remarks>
internal sealed class Degrees(ParserContext context) : MathFunction
{
    private readonly Expression source = ParseSingleArgument(context, "degrees");

    protected override SqlValue Compute(RuntimeContext runtime, ref SqlType resultType)
    {
        var v = MathScalars.CoerceImplicit(this.source.Run(runtime));
        resultType = ResolveResultType(v.Type);
        return v.IsNull ? SqlValue.Null(resultType) : resultType.Category switch
        {
            SqlTypeCategory.Integer => DegreesRadians.IntegerArm(MathScalars.AsLong(v), DegreesRadians.RadiansToDegreesDouble, resultType),
            SqlTypeCategory.Decimal or SqlTypeCategory.Money => DegreesRadians.ExactNumericArm(MathScalars.AsDecimal38OrMoney(v), DegreesRadians.RadiansToDegreesDouble, resultType),
            // A float past its range is Msg 8115 (probed 2026-09-26 against
            // SQL Server 2025).
            SqlTypeCategory.Approximate => SqlValue.FromDouble(MathScalars.AsDouble(v) * DegreesRadians.RadiansToDegreesDouble is var degrees && double.IsInfinity(degrees)
                ? throw SimulatedSqlException.ArithmeticOverflow("float")
                : degrees),
            _ => throw new NotSupportedException($"DEGREES doesn't support {v.Type}.")
        };
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
        => ResolveResultType(AssignmentRules.ArgumentType(this.source, SqlType.Float, batch, resolveColumnType));

    internal override bool ResultReportsNumeric => this.source.ResultReportsNumeric;

    private static SqlType ResolveResultType(SqlType input) =>
        input is DecimalSqlType d
            ? SqlType.GetDecimal(38, d.scale > 18 ? d.scale : 18)
            : MathScalars.WidenForResult(input);

    private static Expression ParseSingleArgument(ParserContext context, string lowerName)
    {
        if (context.Token is Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.FunctionRequiresNArguments(lowerName, 1);
        var arg = MathScalars.FloatForBareNull(Parse(context));
        return context.Token is Tokens.Operator { Character: ')' }
            ? arg
            : throw SimulatedSqlException.FunctionRequiresNArguments(lowerName, 1);
    }

    internal override string DebugDisplay() => $"DEGREES({this.source.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.source);
}
