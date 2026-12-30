using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>LOG10(value)</c>: base-10 log, always <see cref="SqlType.Float"/>.
/// Same Msg 3623 trigger on non-positive input as <see cref="Log"/>.
/// </summary>
internal sealed class Log10(ParserContext context) : MathFunction
{
    private readonly Expression source = Parse(context);

    protected override SqlValue Compute(RuntimeContext runtime, ref SqlType resultType)
    {
        var v = MathScalars.CoerceImplicit(this.source.Run(runtime));
        if (v.IsNull) return SqlValue.Null(SqlType.Float);
        var d = MathScalars.AsDouble(v);
        return d <= 0 ? throw SimulatedSqlException.InvalidFloatingPointOperation() : SqlValue.FromDouble(Math.Log10(d));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.source, SqlType.Float, batch, resolveColumnType);
        return SqlType.Float;
    }

    internal override string DebugDisplay() => $"LOG10({this.source.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.source);
}
