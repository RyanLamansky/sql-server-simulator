using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>SQRT(numeric)</c>: returns the square root of the input,
/// always typed <see cref="SqlType.Float"/> regardless of the input
/// (probe-confirmed against SQL Server 2025, 2026-05-09:
/// <c>SQRT(int) → float</c>, <c>SQRT(decimal) → float</c>). Negative input
/// raises Msg 3623.
/// </summary>
internal sealed class Sqrt(ParserContext context) : MathFunction
{
    private readonly Expression source = Parse(context);

    protected override SqlValue Compute(RuntimeContext runtime, ref SqlType resultType)
    {
        var v = MathScalars.CoerceImplicit(this.source.Run(runtime));
        if (v.IsNull) return SqlValue.Null(SqlType.Float);
        var d = MathScalars.AsDouble(v);
        return d < 0 ? throw SimulatedSqlException.InvalidFloatingPointOperation() : SqlValue.FromDouble(Math.Sqrt(d));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.source, SqlType.Float, batch, resolveColumnType);
        return SqlType.Float;
    }

    internal override string DebugDisplay() => $"SQRT({this.source.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.source);
}
