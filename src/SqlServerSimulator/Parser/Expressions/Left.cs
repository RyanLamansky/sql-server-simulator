using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>LEFT(x, n)</c>: returns the leftmost <c>n</c> characters of
/// <c>x</c>. Negative <c>n</c> raises an error matching SQL Server.
/// </summary>
/// <remarks>Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/left-transact-sql</remarks>
internal sealed class Left : Expression
{
    private readonly Expression source;

    // The source's bound type, which the negative-length state reads: a MAX
    // value doesn't carry its MAX-ness at runtime.
    private SqlType? boundSourceType;
    private readonly Expression count;

    // The count real folds while compiling, which sizes the result.
    private readonly int? constantCount;

    public Left(ParserContext context)
    {
        this.source = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.count = Parse(context.MoveNextRequiredReturnSelf());
        this.constantCount = StringScalars.FoldCount(this.count, context.Batch);
    }

    internal override bool ParallelSafe => this.source.ParallelSafe && this.count.ParallelSafe;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var rawSource = source.Run(runtime);
        var n = count.Run(runtime);
        StringScalars.RejectLegacyLob(rawSource, "left");
        if (rawSource.IsNull || n.IsNull)
            return SqlValue.Null(ResolveResultType(rawSource.Type, runtime.Batch));
        var s = StringScalars.CoerceToVarchar(rawSource, runtime.Batch, "left");
        var resultType = ResolveResultType(s.Type, runtime.Batch);

        var len = StringScalars.CoerceLengthArgument(n, s.Type);
        if (len < 0)
            throw SimulatedSqlException.NegativeLengthNotAllowedAtRuntime(isRight: false, this.boundSourceType ?? rawSource.Type);

        return SqlValue.FromString(resultType, SupplementaryCharacters.Of(s.Type).Left(s.AsString, len));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var sourceType = StringScalars.BindSource(source, batch, resolveColumnType, "left", coerced: false);
        this.boundSourceType = sourceType;
        _ = AssignmentRules.ArgumentType(this.count, SqlType.Int32, batch, resolveColumnType);
        return ResolveResultType(sourceType, batch);
    }

    /// <summary>
    /// LEFT preserves the input's string family; a constant count tightens the
    /// projected width to <c>min(inputWidth, count)</c> (probe-confirmed:
    /// <c>LEFT(varchar(10), 2)</c> → <c>varchar(2)</c>, <c>LEFT(varchar(10),
    /// 20)</c> → <c>varchar(10)</c>). A MAX / LOB input, a non-constant count,
    /// or an unspecified input width leaves the width at the input's.
    /// </summary>
    private SqlType ResolveResultType(SqlType sourceType, BatchContext batch)
    {
        if (StringScalars.IsConstantNegativeCount(count))
            throw SimulatedSqlException.NegativeLengthNotAllowed("left", 6);
        var stringType = StringScalars.ResolveResultType(sourceType, batch);
        if (StringScalars.IsMaxForm(stringType))
            return stringType;
        var inputWidth = StringScalars.DeclaredWidth(stringType);
        // A char's part is a varchar, whose length is the value's.
        return inputWidth > 0
            ? StringScalars.SizedResultType(stringType, this.constantCount is int n ? Math.Min(inputWidth, StringScalars.CharacterSpan(stringType, Math.Max(0, n))) : inputWidth, batch)
            : stringType;
    }

    internal override string DebugDisplay() => $"LEFT({source.DebugDisplay()}, {count.DebugDisplay()})";

    // Of a binary it is varchar, which SUBSTRING isn't.
    internal override ExpressionNode? WrittenFor => this.boundSourceType?.Category == SqlTypeCategory.String ? Substring.FromTheStart(this.source, this.count) : null;

    internal override void Describe(NodeShape shape) => shape.Child(this.source).Child(this.count);
}
