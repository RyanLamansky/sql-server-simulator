using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>LTRIM(x)</c> / <c>LTRIM(x, chars)</c>: strips leading ASCII spaces
/// (U+0020) — or, in the SQL Server 2022+ two-argument form, any of the
/// characters in <c>chars</c> (a set) — from the start of the source value.
/// Other whitespace characters are preserved in the one-argument form,
/// matching SQL Server. A NULL <c>chars</c> yields NULL (probe-confirmed).
/// </summary>
/// <remarks>Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/ltrim-transact-sql</remarks>
internal sealed class LeftTrim : Expression
{
    private readonly Expression source;
    private readonly Expression? trimChars;

    public LeftTrim(ParserContext context)
    {
        this.source = Parse(context);
        if (context.Token is Tokens.Operator { Character: ',' })
        {
            context.MoveNextRequired();
            this.trimChars = Parse(context);
        }
    }

    internal override bool ParallelSafe => this.source.ParallelSafe && this.trimChars?.ParallelSafe != false;

    private SqlType? resultType;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var raw = source.Run(runtime);
        StringScalars.RejectLegacyLob(raw, "ltrim");
        if (raw.IsNull)
            return SqlValue.Null(this.resultType ?? StringScalars.ResolveRewrittenType(raw.Type, runtime.Batch));
        var value = StringScalars.CoerceToVarchar(raw, runtime.Batch, "ltrim");
        var chars = StringScalars.ResolveTrimCharacters(this.trimChars, runtime, "ltrim");
        if (chars is not { } set)
            return SqlValue.FromString(StringScalars.ResolveRewrittenType(value.Type, runtime.Batch), StringScalars.TrimSpaces(value.AsString, leading: true, trailing: false));
        if (set.IsNull)
            return SqlValue.Null(StringScalars.ResolveRewrittenType(value.Type, runtime.Batch, set.Type));
        // An empty explicit set removes nothing.
        var setString = set.AsString;
        var collation = StringScalars.CollationFor(runtime.Batch, value.Type, set.Type);
        var trimmed = setString.Length == 0
            ? value.AsString
            : StringScalars.TrimUnderCollation(
                value.AsString,
                StringScalars.TextUnder(set, collation),
                collation,
                leading: true,
                trailing: false);
        return SqlValue.FromString(StringScalars.ResolveRewrittenType(value.Type, runtime.Batch, set.Type), trimmed);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
        this.resultType = StringScalars.BindTrimmed(source, trimChars, batch, resolveColumnType, "ltrim");

    internal override string DebugDisplay() => $"LTRIM({source.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.source).Child(this.trimChars);
}
