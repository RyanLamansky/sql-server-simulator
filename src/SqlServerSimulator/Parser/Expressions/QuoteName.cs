using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>QUOTENAME(name [, delimiter])</c>: surrounds the input with a
/// delimiter pair and doubles the closing delimiter character inside the
/// body to escape it. Returns <c>nvarchar(258)</c> regardless of input
/// collation — probe-confirmed.
/// </summary>
/// <remarks>
/// Probe-confirmed quirks (SQL Server 2025):
/// <list type="bullet">
/// <item><description>Default delimiter is <c>[</c>; the body's <c>]</c> gets doubled.</description></item>
/// <item><description>Delimiter pairs: <c>[</c>↔<c>]</c>, <c>(</c>↔<c>)</c>, <c>&lt;</c>↔<c>&gt;</c>, <c>{</c>↔<c>}</c>. Either side of a pair selects the pair. The <em>closing</em> character is what gets doubled inside the body — e.g. <c>QUOTENAME('a)b', '(')</c> → <c>(a))b)</c>.</description></item>
/// <item><description>Single-character delimiters that double as their own close: <c>"</c>, <c>'</c>, backtick.</description></item>
/// <item><description>Multi-character delimiter argument: first character wins.</description></item>
/// <item><description>NULL input or NULL delimiter → NULL. Unsupported delimiter character → NULL.</description></item>
/// <item><description>Input length &gt; 128 chars → NULL.</description></item>
/// </list>
/// </remarks>
/// <remarks>Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/quotename-transact-sql</remarks>
internal sealed class QuoteName : Expression
{
    private const int MaxInputLength = 128;
    private readonly Expression name;
    private readonly Expression? delimiter;

    public QuoteName(ParserContext context)
    {
        this.name = Parse(context);
        if (context.Token is Tokens.Operator { Character: ',' })
            this.delimiter = Parse(context.MoveNextRequiredReturnSelf());
    }

    internal override bool ParallelSafe => this.name.ParallelSafe && this.delimiter?.ParallelSafe != false;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var nameValue = this.name.Run(runtime);
        // QUOTENAME quotes its argument as nvarchar, so `image` — the one type
        // with no implicit conversion to it — clashes rather than raising the
        // Msg 8116 the rest of the string family gives a legacy LOB
        // (probe-confirmed 2026-07-31: `text` / `ntext` / `varbinary` all
        // quote, only `image` clashes).
        if (nameValue.Type is ImageSqlType)
            throw SimulatedSqlException.OperandTypeClash(nameValue.Type, SqlType.NVarchar);
        // The result carries the input argument's collation and coercibility
        // (real SQL Server propagates the operand's collation through string
        // functions). Pinning to the neutral SqlType.NVarchar instead would
        // give a coercible-default Baseline value that collides with a
        // database-default-collation literal under Msg 468 when the two are
        // concatenated (SMO's Urn: 'text' + QUOTENAME(sys-catalog sysname)).
        var resultType = ResultType(nameValue.Type);
        if (nameValue.IsNull)
            return SqlValue.Null(resultType);

        char open, close;
        if (this.delimiter is null)
        {
            (open, close) = ('[', ']');
        }
        else
        {
            var delimValue = this.delimiter.Run(runtime);
            if (delimValue.IsNull)
                return SqlValue.Null(resultType);

            // Multi-char delimiter argument: SQL Server picks the first character
            // (probe-confirmed: '<<' selects '<' which pairs with '>').
            var delimString = SqlType.IsStringCategory(delimValue.Type)
                ? delimValue.AsString
                : delimValue.CoerceTo(SqlType.NVarchar).AsString;
            if (delimString.Length == 0)
                return SqlValue.Null(resultType);

            if (!TryResolveDelimiterPair(delimString[0], out open, out close))
                return SqlValue.Null(resultType);
        }

        // A non-string argument quotes its implicit nvarchar rendering, so
        // `QUOTENAME(123)` is `[123]` and a varbinary quotes the characters its
        // bytes spell (probe-confirmed 2026-07-31).
        var nameString = SqlType.IsStringCategory(nameValue.Type)
            ? nameValue.AsString
            : nameValue.CoerceTo(SqlType.NVarchar).AsString;
        // One holding a NUL is NULL (probed 2026-12-30 against SQL Server 2025).
        if (nameString.Length > MaxInputLength || nameString.Contains('\0', StringComparison.Ordinal))
            return SqlValue.Null(resultType);

        // Closing-character doubling: only matters when open != close; when
        // they're identical (e.g. " or '), the same character gets doubled
        // anyway, so the same code path is correct without branching.
        var doubled = nameString.Contains(close, StringComparison.Ordinal)
            ? nameString.Replace(close.ToString(), $"{close}{close}", StringComparison.Ordinal)
            : nameString;
        return SqlValue.FromNVarchar(resultType, $"{open}{doubled}{close}");
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var type = this.name.GetSqlType(batch, resolveColumnType);
        // The name converts to nvarchar, which an xml or sql_variant can't do
        // implicitly (Msg 257, probed 2026-09-25 against SQL Server 2025).
        if (type is XmlSqlType or SqlVariantSqlType)
            throw SimulatedSqlException.ImplicitConversionNotAllowed(type.SqlServerName, "nvarchar");
        if (type == SqlType.RowVersion)
            throw SimulatedSqlException.OperandTypeClash("timestamp", "nvarchar");
        // A delimiter whose collation disagrees with the name's leaves the
        // result's unresolved, which its consumer reports (probed 2026-10-02
        // against SQL Server 2025: Msg 451 naming quotename in a select list).
        return this.delimiter?.GetSqlType(batch, resolveColumnType) is { Category: SqlTypeCategory.String } delimiterType && type.Category == SqlTypeCategory.String
            ? UnresolvedCollation.Settle(ResultType(type), type, delimiterType, "quotename")
            : ResultType(type);
    }

    /// <summary>
    /// <c>nvarchar(258)</c> carrying the input argument's collation and
    /// coercibility (Baseline / coercible-default for non-string inputs).
    /// </summary>
    private static NVarcharSqlType ResultType(SqlType inputType) =>
        NVarcharSqlType.Get(ResultLength, inputType.Collation ?? Collation.Baseline, inputType.Coercibility);

    private const int ResultLength = 258;

    /// <summary>
    /// Maps the user-supplied delimiter character to the <c>(open, close)</c>
    /// pair used for wrapping. Returns false for unrecognized characters
    /// (caller surfaces NULL). The 7 supported delimiter chars are
    /// probe-confirmed against SQL Server 2025.
    /// </summary>
    private static bool TryResolveDelimiterPair(char c, out char open, out char close)
    {
        switch (c)
        {
            case '[' or ']': open = '['; close = ']'; return true;
            case '(' or ')': open = '('; close = ')'; return true;
            case '<' or '>': open = '<'; close = '>'; return true;
            case '{' or '}': open = '{'; close = '}'; return true;
            case '"': open = '"'; close = '"'; return true;
            case '\'': open = '\''; close = '\''; return true;
            case '`': open = '`'; close = '`'; return true;
            default: open = '\0'; close = '\0'; return false;
        }
    }

    internal override string DebugDisplay() => this.delimiter is null
        ? $"QUOTENAME({this.name.DebugDisplay()})"
        : $"QUOTENAME({this.name.DebugDisplay()}, {this.delimiter.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.name).Child(this.delimiter);
}
