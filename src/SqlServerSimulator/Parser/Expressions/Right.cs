using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>RIGHT(x, n)</c>: returns the rightmost <c>n</c> characters of
/// <c>x</c>. Negative <c>n</c> raises an error matching SQL Server.
/// </summary>
/// <remarks>Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/right-transact-sql</remarks>
internal sealed class Right : Expression
{
    private readonly Expression source;

    // The source's bound type, which the negative-length state reads: a MAX
    // value doesn't carry its MAX-ness at runtime.
    private SqlType? boundSourceType;
    private readonly Expression count;

    // The count real folds while compiling, which sizes the result.
    private readonly int? constantCount;

    public Right(ParserContext context)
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
        StringScalars.RejectLegacyLob(rawSource, "right");
        if (rawSource.IsNull || n.IsNull)
            return SqlValue.Null(ResolveResultType(rawSource.Type, runtime.Batch));
        var s = StringScalars.CoerceToVarchar(rawSource, runtime.Batch, "right");
        var resultType = ResolveResultType(s.Type, runtime.Batch);

        var len = StringScalars.CoerceLengthArgument(n, s.Type);
        if (len < 0)
            throw SimulatedSqlException.NegativeLengthNotAllowedAtRuntime(isRight: true, this.boundSourceType ?? rawSource.Type);

        var input = s.AsString;
        var result = s.Type.Collation?.IsSupplementaryCharacterAware == true
            ? SupplementaryCharacters.RightByCodepoints(input, len)
            : len >= input.Length ? input : input[(input.Length - len)..];
        return SqlValue.FromString(resultType, result);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var sourceType = StringScalars.BindSource(source, batch, resolveColumnType, "right", coerced: false);
        this.boundSourceType = sourceType;
        _ = AssignmentRules.ArgumentType(this.count, SqlType.Int32, batch, resolveColumnType);
        return ResolveResultType(sourceType, batch);
    }

    /// <summary>
    /// RIGHT preserves the input's string family; a constant count tightens the
    /// projected width to <c>min(inputWidth, count)</c> (probe-confirmed,
    /// mirroring <see cref="Left"/>). A MAX / LOB input, a non-constant count,
    /// or an unspecified input width leaves the width at the input's.
    /// </summary>
    private SqlType ResolveResultType(SqlType sourceType, BatchContext batch)
    {
        if (StringScalars.IsConstantNegativeCount(count))
            throw SimulatedSqlException.NegativeLengthNotAllowed("right", 6);
        var stringType = StringScalars.ResolveResultType(sourceType, batch);
        if (StringScalars.IsMaxForm(stringType))
            return stringType;
        var inputWidth = StringScalars.DeclaredWidth(stringType);
        // A char's part is a varchar, whose length is the value's.
        return inputWidth > 0
            ? StringScalars.SizedResultType(stringType, this.constantCount is int n ? Math.Min(inputWidth, StringScalars.CharacterSpan(stringType, Math.Max(0, n))) : inputWidth, batch)
            : stringType;
    }

    internal override string DebugDisplay() => $"RIGHT({source.DebugDisplay()}, {count.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.source).Child(this.count);
}
