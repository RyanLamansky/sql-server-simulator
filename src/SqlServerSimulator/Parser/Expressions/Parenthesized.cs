namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// An expression that's wrapped in parentheses, potentially affecting the
/// order of operations. Constructed by <see cref="Expression.Parse"/>'s
/// grouped-expression dispatch after the inner body is parsed; that
/// dispatch also handles the alternative <c>(SELECT ...)</c> shape, which
/// produces a <see cref="ScalarSubqueryExpression"/> instead. One that isn't
/// <paramref name="written"/> stands around a call that may be a grouping
/// expression (<see cref="GroupingKey"/>).
/// </summary>
internal sealed class Parenthesized(Expression wrapped, bool written = true) : Expression
{
    /// <summary>The expression nested inside the parentheses. Exposed so callers (notably <see cref="Expression.IsBareNullLiteral"/>) can peer through paren wrappers.</summary>
    public readonly Expression Wrapped = wrapped;

    /// <summary>
    /// Where the query groups by what is wrapped, under a <c>ROLLUP</c>,
    /// <c>CUBE</c> or <c>GROUPING SETS</c>, one more than the expression's
    /// place among <c>FromClause.ReadGroupingKeys</c>: the node reads the
    /// group's key, NULL in a set that groups it away, as real does (<c>CASE
    /// WHEN ISNULL(s, '?') IS NULL THEN 'total' END … GROUP BY ROLLUP
    /// (ISNULL(s, '?'))</c>, probed 2026-12-29 against SQL Server 2025). Set
    /// once, while the query binds.
    /// </summary>
    public int GroupingKey;

    internal override int ChainDepth => written ? base.ChainDepth : this.Wrapped.ChainDepth;

    internal override bool IsNullWith(Predicate<Reference> isNull) => this.Wrapped.IsNullWith(isNull);

    internal override bool ParallelSafe => this.Wrapped.ParallelSafe;

    /// <summary>A parenthesized column keeps the column's name as its projection's (<c>SELECT (e)</c> names the result <c>e</c>, probed 2026-09-27 against SQL Server 2025); anything else stays unnamed.</summary>
    public override string Name => !written || this.Wrapped is Reference or Parenthesized ? this.Wrapped.Name : string.Empty;

    internal override Schemas.AliasType? ResultAliasType => this.Wrapped.ResultAliasType;

    internal override XmlTyping ResultXmlTyping => this.Wrapped.ResultXmlTyping;

    public override Storage.SqlValue Run(RuntimeContext runtime) =>
        this.GroupingKey != 0 && runtime.Batch.Grouping is { } group ? group.KeyValue(this.GroupingKey - 1) : this.Wrapped.Run(runtime);

    public override Storage.SqlType GetSqlType(BatchContext batch, Func<MultiPartName, Storage.SqlType> resolveColumnType) => this.Wrapped.GetSqlType(batch, resolveColumnType);

    internal override string DebugDisplay() => $"( {this.Wrapped.DebugDisplay()} )";

    internal override void Describe(NodeShape shape) => shape.Child(this.Wrapped);

    internal override Expression? PureConversionOperand => this.Wrapped;

    internal override bool IsRowIndependent => this.Wrapped.IsRowIndependent;

    private protected override bool IsStructuralConstant => this.Wrapped.IsWrittenConstant;

    internal override bool IsNonNullConstantComputation => this.Wrapped.IsNonNullConstantComputation;

    internal override bool ResultReportsNumeric => this.Wrapped.ResultReportsNumeric;

    internal override bool ResultIsNullable(NullabilityContext context) => this.GroupingKey != 0 || this.Wrapped.ResultIsNullable(context);

    internal override Expression DescribedOperand(NullabilityContext context) => this.Wrapped.DescribedOperand(context);
}
