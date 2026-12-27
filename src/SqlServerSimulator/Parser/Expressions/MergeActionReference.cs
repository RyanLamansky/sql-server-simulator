using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// <c>$action</c> in a <c>MERGE</c>'s <c>OUTPUT</c> list: <c>INSERT</c>,
/// <c>UPDATE</c> or <c>DELETE</c>, whichever wrote the row, an
/// <c>nvarchar(10)</c> that is never NULL and reads anywhere in an expression
/// (probed 2026-12-27 against SQL Server 2025). The row it is read for hands it
/// out as a column named <see cref="Column"/>.
/// </summary>
internal sealed class MergeActionReference : Expression
{
    /// <summary>The name a row's resolver knows it by, which no written name equals: the parser reads the word itself.</summary>
    public static readonly MultiPartName Column = new("$action");

    public override string Name => Column.Leaf;

    public static SqlType TypeIn(BatchContext batch) => NVarcharSqlType.Get(10, batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault);

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => TypeIn(batch);

    public override SqlValue Run(RuntimeContext runtime) => runtime.ResolveColumn(Column);

    internal override bool ResultIsNullable(NullabilityContext context) => false;

    internal override string DebugDisplay() => Column.Leaf;

    internal override void Describe(NodeShape shape) { }
}
