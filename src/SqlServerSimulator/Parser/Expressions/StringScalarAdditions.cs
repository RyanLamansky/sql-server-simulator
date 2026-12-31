using System.Text;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>STRING_ESCAPE(text, 'json')</c>: returns the input with JSON
/// special characters escaped (<c>"</c> → <c>\"</c>, <c>\\</c>,
/// <c>/</c>, <c>\\b</c>, <c>\\f</c>, <c>\\n</c>, <c>\\r</c>, <c>\\t</c>,
/// and control characters as <c>\uHHHH</c>). Real SQL Server documents
/// only <c>'json'</c> as a valid escape mode. NULL input returns NULL.
/// Result type is <see cref="SqlType.NVarcharMax"/> (<c>nvarchar(max)</c>,
/// matching real SQL Server) — escaping can more than double the input, so
/// the result must stream as PLP rather than tripping the bounded wire prefix.
/// </summary>
internal sealed class StringEscape : Expression
{
    private readonly Expression textArg;
    private readonly Expression modeArg;

    public StringEscape(ParserContext context)
    {
        this.textArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.modeArg = Parse(context.MoveNextRequiredReturnSelf());
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var v = this.textArg.Run(runtime);
        StringScalars.RejectLegacyLob(v, "string_escape");
        if (v.IsNull)
            return SqlValue.Null(SqlType.NVarcharMax);
        // The type is 'json', the one real knows; anything else is Msg 13622
        // (probed 2026-09-26 against SQL Server 2025).
        var mode = this.modeArg.Run(runtime);
        if (mode.IsNull || !string.Equals(mode.CoerceTo(SqlType.NVarchar).AsString, "json", StringComparison.OrdinalIgnoreCase))
            throw SimulatedSqlException.InvalidValueForArgument(2);
        var input = v.CoerceTo(SqlType.NVarchar).AsString;
        var sb = new StringBuilder(input.Length + 8);
        foreach (var c in input)
        {
            _ = c switch
            {
                '"' => sb.Append("\\\""),
                '\\' => sb.Append("\\\\"),
                '/' => sb.Append("\\/"),
                '\b' => sb.Append("\\b"),
                '\f' => sb.Append("\\f"),
                '\n' => sb.Append("\\n"),
                '\r' => sb.Append("\\r"),
                '\t' => sb.Append("\\t"),
                _ => c < 0x20
                    ? sb.Append("\\u").Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture))
                    : sb.Append(c),
            };
        }
        return SqlValue.FromNVarchar(SqlType.NVarcharMax, sb.ToString());
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        // STRING_ESCAPE rewrites characters without comparing any, so an
        // unresolved collation rides through to the result (probe-confirmed).
        var textType = StringScalars.RequireStringArgument(this.textArg, StringScalars.BindArgument(this.textArg, batch, resolveColumnType, "string_escape", propagatesUnresolvedCollation: true), "string_escape", 1);
        if (IsUntypedNullLiteral(this.modeArg))
            throw SimulatedSqlException.InvalidArgumentDataType("NULL", 2, "string_escape");
        _ = StringScalars.RequireStringArgument(this.modeArg, this.modeArg.GetSqlType(batch, resolveColumnType), "string_escape", 2, acceptsLegacyLob: false);
        return UnresolvedCollation.On(textType) is { } conflict ? conflict.Mark(SqlType.NVarcharMax) : SqlType.NVarcharMax;
    }

    internal override string DebugDisplay() => $"STRING_ESCAPE({this.textArg.DebugDisplay()}, {this.modeArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.textArg).Child(this.modeArg);
}

/// <summary>
/// SQL <c>TRANSLATE(input, characters, translations)</c>: returns
/// <c>input</c> with each character in <c>characters</c> replaced by
/// the character at the same position in <c>translations</c>. The
/// second and third arguments must have the same length — Msg 9819
/// otherwise. NULL on any argument returns NULL. The input converts from any
/// type, where the other two must be strings.
/// <para>The per-character lookup runs under the collation the arguments
/// resolve to, so <c>TRANSLATE(N'café', N'e', N'Z')</c> is <c>cafZ</c> under an
/// <c>_AI</c> collation and unchanged under an <c>_AS</c> one. The input is
/// walked one code unit at a time — a combining mark is its own character, so
/// a decomposed <c>café</c> keeps its mark and only its base letter is
/// substituted (probe-confirmed).</para>
/// </summary>
internal sealed class Translate : Expression
{
    private readonly Expression inputArg;
    private readonly Expression charsArg;
    private readonly Expression translationsArg;

    public Translate(ParserContext context)
    {
        this.inputArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.charsArg = Parse(context.MoveNextRequiredReturnSelf());
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.translationsArg = Parse(context.MoveNextRequiredReturnSelf());
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var input = this.inputArg.Run(runtime);
        var chars = this.charsArg.Run(runtime);
        var translations = this.translationsArg.Run(runtime);
        StringScalars.RejectLegacyLob(input, "translate", argumentIndex: 1);
        StringScalars.RejectLegacyLob(chars, "translate", argumentIndex: 2);
        StringScalars.RejectLegacyLob(translations, "translate", argumentIndex: 3);
        var resultType = this.boundResultType ?? ResolveResultType(input.Type, chars.Type, translations.Type, runtime.Batch);
        if (input.IsNull || chars.IsNull || translations.IsNull)
            return SqlValue.Null(resultType);
        var national = SqlType.IsNationalStringCategory(resultType);
        var charsStr = StringScalars.CoerceToText(chars, national, runtime.Batch, "translate", argumentIndex: 2).AsString;
        var transStr = StringScalars.CoerceToText(translations, national, runtime.Batch, "translate", argumentIndex: 3).AsString;
        var inputStr = StringScalars.CoerceToText(input, national, runtime.Batch, "translate").AsString;
        var collation = StringScalars.CollationFor(runtime.Batch, input.Type, chars.Type, translations.Type);
        // A UTF-8 binary name counts characters in its own data alone.
        if (collation.IsSupplementaryCharacterAware && (!national || collation.ReadsWholeCharacters))
            return SqlValue.FromString(resultType, TranslateByCodePoint(inputStr, charsStr, transStr, collation, national));
        if (charsStr.Length != transStr.Length)
            throw SimulatedSqlException.TranslateUnequalChars(national);
        // Each input character is looked up in the character list under the
        // collation the three arguments resolve to, and the substitution is
        // taken from the *position* the lookup reports — probe-confirmed
        // against SQL Server 2025 that an explicit COLLATE on any of the three
        // decides the whole call, and that the fold is the collation's own
        // (case, accent, kanatype, width), not an ordinal match.
        var matcher = new Collation.ElementMatcher(collation, charsStr);
        var sb = new StringBuilder(inputStr.Length);
        for (var i = 0; i < inputStr.Length; i++)
        {
            var idx = matcher.IndexOf(inputStr.AsSpan(i, 1));
            _ = idx >= 0 ? sb.Append(transStr[idx]) : sb.Append(inputStr[i]);
        }
        return SqlValue.FromString(resultType, sb.ToString());
    }

    /// <summary>
    /// TRANSLATE under an <c>_SC</c> collation, where a surrogate pair is one
    /// character in all three arguments: it counts once toward the Msg 9828
    /// length check, maps to and from a whole character, and a lone half in the
    /// input matches only a lone half in the list, never a pair's (probed
    /// 2026-09-25 against SQL Server 2025).
    /// The first position a character appears at in the list wins, as it does
    /// by code unit.
    /// </summary>
    private static string TranslateByCodePoint(string input, string chars, string translations, Collation collation, bool national)
    {
        var charStarts = ElementStarts(chars);
        var translationStarts = ElementStarts(translations);
        if (charStarts.Count != translationStarts.Count)
            throw SimulatedSqlException.TranslateUnequalChars(national);
        translationStarts.Add(translations.Length);
        var matcher = new Collation.ElementMatcher(collation, chars);
        var sb = new StringBuilder(input.Length);
        for (var i = 0; i < input.Length;)
        {
            var element = input.AsSpan(i, ElementLength(input, i));
            var position = char.IsSurrogate(element[0]) ? IndexOfSurrogateElement(chars, charStarts, element) : charStarts.BinarySearch(matcher.IndexOf(element));
            _ = position >= 0
                ? sb.Append(translations.AsSpan(translationStarts[position], translationStarts[position + 1] - translationStarts[position]))
                : sb.Append(element);
            i += element.Length;
        }
        return sb.ToString();
    }

    /// <summary>The code-unit offset each character of <paramref name="text"/> starts at, a surrogate pair counting as one.</summary>
    private static List<int> ElementStarts(string text)
    {
        var starts = new List<int>(text.Length);
        for (var i = 0; i < text.Length; i += ElementLength(text, i))
            starts.Add(i);
        return starts;
    }

    private static int ElementLength(string text, int index)
        => index + 1 < text.Length && char.IsSurrogatePair(text[index], text[index + 1]) ? 2 : 1;

    /// <summary>
    /// The list position of a surrogate pair or lone half, compared ordinally
    /// and only against whole list characters, so a lone half never matches
    /// half of a pair.
    /// </summary>
    private static int IndexOfSurrogateElement(string chars, List<int> charStarts, ReadOnlySpan<char> element)
    {
        for (var position = 0; position < charStarts.Count; position++)
        {
            if (chars.AsSpan(charStarts[position], ElementLength(chars, charStarts[position])).SequenceEqual(element))
                return position;
        }
        return -1;
    }

    // The bound result type, which a MAX input's value doesn't carry at runtime.
    private SqlType? boundResultType;

    /// <summary>
    /// Compile-time mirror of the three <c>RejectLegacyLob</c> calls in
    /// <see cref="Run"/>, keeping the same argument numbering, plus the
    /// string-only rule for the character lists (Msg 8116, probed 2026-09-25
    /// against SQL Server 2025).
    /// </summary>
    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var inputType = StringScalars.BindArgument(this.inputArg, batch, resolveColumnType, "translate");
        var charsType = StringScalars.RequireStringArgument(this.charsArg, StringScalars.BindArgument(this.charsArg, batch, resolveColumnType, "translate", argumentIndex: 2), "translate", 2);
        var translationsType = StringScalars.RequireStringArgument(this.translationsArg, StringScalars.BindArgument(this.translationsArg, batch, resolveColumnType, "translate", argumentIndex: 3), "translate", 3);
        StringScalars.RequireResolvableCollations("translate", inputType, charsType, translationsType);
        return this.boundResultType = ResolveResultType(inputType, charsType, translationsType, batch);
    }

    /// <summary>
    /// TRANSLATE's result is a container-width <c>varchar</c> — <c>nvarchar</c>
    /// when any argument is Unicode — and MAX only when the input is:
    /// <c>TRANSLATE(&lt;varchar(10)&gt;, 'a', 'b')</c> is <c>varchar(8000)</c>
    /// and a MAX character list leaves it bounded (probed 2026-09-25 against
    /// SQL Server 2025).
    /// </summary>
    private static SqlType ResolveResultType(SqlType inputType, SqlType charsType, SqlType translationsType, BatchContext batch)
    {
        var collation = StringScalars.CollationFor(batch, inputType, charsType, translationsType);
        var isMax = inputType is VarcharSqlType { length: SqlType.MaxLengthSentinel } or NVarcharSqlType { length: SqlType.MaxLengthSentinel };
        return SqlType.IsNationalStringCategory(inputType) || SqlType.IsNationalStringCategory(charsType) || SqlType.IsNationalStringCategory(translationsType)
            ? NVarcharSqlType.Get(isMax ? SqlType.MaxLengthSentinel : 4000, collation, inputType.Coercibility)
            : VarcharSqlType.Get(isMax ? SqlType.MaxLengthSentinel : 8000, collation, inputType.Coercibility);
    }

    internal override string DebugDisplay() => $"TRANSLATE({this.inputArg.DebugDisplay()}, {this.charsArg.DebugDisplay()}, {this.translationsArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.inputArg).Child(this.charsArg).Child(this.translationsArg);
}
