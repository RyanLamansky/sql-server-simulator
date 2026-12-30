using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// The conversion a comparison or arithmetic makes of a literal's or
/// variable's value to its partner's type, which real computes once as the
/// plan starts. Never part of a parsed tree: it stands beside one, for what
/// <see cref="ConstantFolding.CollectStartupConstants"/> gathers.
/// </summary>
internal sealed class StartupConversion(Expression operand, SqlType target) : Expression
{
    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => target;

    public override SqlValue Run(RuntimeContext runtime) =>
        operand.Run(runtime) is { IsNull: false } value ? value.CoerceTo(target) : SqlValue.Null(target);

    internal override string DebugDisplay() => $"CONVERT_IMPLICIT({target}, {operand.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Local(target).Child(operand);
}
