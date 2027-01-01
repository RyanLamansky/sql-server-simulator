using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>CONVERT(type[(spec)], expr [, style])</c> and the
/// <c>TRY_CONVERT</c> variant. The shared CAST machinery does the heavy
/// lifting (<see cref="Cast.ParseTargetTypeSpec"/> resolves the type,
/// <see cref="Cast.ApplyCoercion"/> performs the coercion); this class
/// adds the type-first argument order, the optional style argument, and
/// — for <c>TRY_CONVERT</c> — the conversion-failure → NULL behavior.
/// </summary>
/// <remarks>
/// Style routing fans out to per-family handlers:
/// <list type="bullet">
/// <item>date-like → string and string → date-like — full Microsoft
/// published style table (0/1/2/3/4/5/6/7/8/9/10/11/12/13/14/20/21/22/23/24/25/100..114/120/121/126/127/130/131,
/// see <see cref="SqlValue.CoerceDateTimeToStringWithStyle"/>);</item>
/// <item>money / smallmoney → string — styles 0/1/2;</item>
/// <item>float / real → string — styles 0/1/2/3/126;</item>
/// <item>varbinary / binary / image ↔ string — styles 0/1/2 in both
/// directions.</item>
/// </list>
/// Styles passed on every other source-target pair are silently ignored
/// to mirror SQL Server. Style is evaluated at run time so a <c>NULL</c>
/// style propagates the entire result to <c>NULL</c>.
/// Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/cast-and-convert-transact-sql
/// </remarks>
internal sealed partial class ConvertExpression : Expression
{
    public readonly Expression Source;
    public readonly Expression? Style;
    private readonly SqlType targetType;
    public readonly int? TargetMaxLength;
    private readonly bool tryMode;
    private readonly bool targetReportsNumeric;

    /// <summary>The schema collection an <c>xml(collection)</c> target names, or null (see <see cref="Cast.TargetCollection"/>).</summary>
    public readonly Schemas.XmlSchemaCollection? TargetCollection;

    /// <summary>Whether the typed target wrote <c>DOCUMENT</c>.</summary>
    private readonly bool targetDocument;

    /// <summary>The call's first argument, which a whole-statement bind error report places an illegal conversion at.</summary>
    private readonly Token? openToken;

    internal override XmlTyping ResultXmlTyping => new(this.TargetCollection, this.targetDocument);

    public ConvertExpression(ParserContext context, bool tryMode)
    {
        this.tryMode = tryMode;
        this.openToken = context.Token;

        // ResolveBuiltIn delivers context.Token already past the opening
        // paren — sitting on the first argument (the type name).
        var typeName = TypeNameSynonyms.TryFoldMultiWordType(context)
            ?? context.Token as Name
            ?? throw SimulatedSqlException.SyntaxErrorNear(context);
        this.targetReportsNumeric = Cast.ReportsNumeric(typeName) || Simulation.IsNumericTypeWord(context);
        if (Simulation.TryParseXmlCastTarget(context, typeName) is var (collection, document))
            (this.targetType, this.TargetMaxLength, this.TargetCollection, this.targetDocument) = (SqlType.Xml, null, collection, document);
        else
            (this.targetType, this.TargetMaxLength) = Cast.ParseTargetTypeSpec(context, typeName);
        // A CLR type opens the statement's transaction (probed 2026-09-28
        // against SQL Server 2025).
        if (this.targetType is HierarchyIdSqlType or SpatialSqlType or ClrUdtSqlType)
            context.Batch.CurrentStatement.MarkOpensTransaction();

        if (context.Token is not Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        context.MoveNextRequired();
        this.Source = Parse(context);

        if (context.Token is Operator { Character: ',' })
        {
            context.MoveNextRequired();
            this.Style = Parse(context);
        }

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    internal override bool IsNullWith(Predicate<Reference> isNull) => this.Source.IsNullWith(isNull);

    internal override bool ParallelSafe => this.Source.ParallelSafe && this.Style?.ParallelSafe != false;

    /// <summary>
    /// The mask of the projection column this node computes part of, set by
    /// <see cref="DataMask.OfProjection"/>: a conversion error it raises for a
    /// principal who reads that column masked hides its value and types
    /// (<see cref="DataMasking.Redacted"/>).
    /// </summary>
    internal DataMask? ErrorMask;

    public override SqlValue Run(RuntimeContext runtime)
    {
        if (this.ErrorMask is null)
            return this.RunUnredacted(runtime);
        try
        {
            return this.RunUnredacted(runtime);
        }
        catch (SimulatedSqlException error) when (DataMasking.Redacted(error, runtime.Batch, this.ErrorMask) is { } redacted)
        {
            throw redacted;
        }
    }

    private SqlValue RunUnredacted(RuntimeContext runtime)
    {
        int? styleCode = null;
        var nullStyle = false;
        if (this.Style is { } styleExpr)
        {
            var styleValue = styleExpr.Run(runtime);
            // SQL Server admits only the four integer families in the style
            // slot and reports anything else — including a typed NULL, and
            // including the `numeric(digit_count, 0)` an integer literal past
            // int's range carries — as Msg 8116 before the NULL
            // short-circuit. An in-family value past int narrows through the
            // ordinary overflow surface instead (Msg 8115).
            ScalarArguments.RequireIntegerArgument(styleValue, styleExpr.ResultReportsNumeric, 3, this.tryMode ? "try_convert" : "convert");
            nullStyle = styleValue.IsNull;
            if (!nullStyle)
                styleCode = ScalarArguments.CoerceToInt(styleValue);
        }

        var sourceValue = this.Source.Run(runtime);
        if (nullStyle)
        {
            // To and from xml a NULL style is none (probed 2027-01-01 against
            // SQL Server 2025).
            if (this.targetType is not XmlSqlType && sourceValue.Type is not XmlSqlType)
                return SqlValue.Null(this.targetType);
            styleCode = 0;
        }
        var dbCollation = runtime.Batch.CurrentDatabase.Collation;
        if (sourceValue.Type is EncryptedSqlType encrypted)
            return sourceValue.CoerceTo(encrypted.ConvertedTo(this.targetType, dbCollation));
        if (sourceValue.IsNull)
            return Cast.RecollateStringResult(SqlValue.Null(this.targetType), this.targetType, sourceValue.Type, dbCollation);

        // A sql_variant converts as the value it holds, so the style applies
        // to that: CONVERT(varchar, variant-of-datetime, 121) renders the
        // ODBC form (probed 2026-10-15 against SQL Server 2025).
        if (styleCode is not null && sourceValue.Type is SqlVariantSqlType && this.targetType is not SqlVariantSqlType)
            sourceValue = sourceValue.AsVariantInner;
        var budgetCollation = Cast.ResultCollation(this.targetType, sourceValue.Type, dbCollation);
        // A styled string rendering goes into a char / nchar through its var
        // form, so it meets the length the way CAST's does rather than being
        // padded and cut first.
        var (renderTarget, renderLength) = styleCode is not null && Cast.VarFormOfFixedString(this.targetType) is var (varTarget, length)
            ? (varTarget, length)
            : (this.targetType, this.TargetMaxLength);
        SqlValue coerced;
        try
        {
            Cast.RejectRoundingUnderRoundAbort(sourceValue, this.targetType, runtime.Batch);
            if (this.tryMode && Cast.TryTruncationFails(sourceValue, this.targetType))
                return SqlValue.Null(this.targetType);
            // Style is meaningful only for the six (source-family, target-
            // family) pairs listed below; the default arm and the no-style
            // branch both fall through to the styleless coercion, matching
            // SQL Server's "silently ignore unused style" behavior.
            coerced = styleCode is int sc
                ? (sourceValue.Type, this.targetType) switch
                {
                    ({ Category: SqlTypeCategory.DateTime }, { Category: SqlTypeCategory.String })
                        => sourceValue.CoerceDateTimeToStringWithStyle(renderTarget, sc),
                    ({ Category: SqlTypeCategory.String }, { Category: SqlTypeCategory.DateTime })
                        => sourceValue.CoerceStringToDateLikeWithStyle(this.targetType, sc),
                    ({ Category: SqlTypeCategory.Money }, { Category: SqlTypeCategory.String })
                        => sourceValue.CoerceMoneyToStringWithStyle(renderTarget, sc),
                    ({ Category: SqlTypeCategory.Approximate }, { Category: SqlTypeCategory.String })
                        => sourceValue.CoerceFloatToStringWithStyle(renderTarget, sc),
                    // Style 128 drops a decimal's trailing fraction zeros, but
                    // only into a national string type (probed 2026-09-26
                    // against SQL Server 2025).
                    (DecimalSqlType, NVarcharSqlType or NCharSqlType) when sc == 128
                        => SqlValue.FromString(renderTarget, WithoutTrailingFractionZeros(sourceValue.CoerceTo(SqlType.NVarchar).AsString)),
                    (XmlSqlType, ({ Category: SqlTypeCategory.String } and not XmlSqlType) or VarbinarySqlType or BinarySqlType)
                        => Cast.ApplyExplicitCoercion(WithWhitespaceOfStyle(sourceValue, sc), this.targetType, this.TargetMaxLength, budgetCollation),
                    (not XmlSqlType, XmlSqlType) => CoerceToXmlWithStyle(sourceValue, sc),
                    (VarbinarySqlType or BinarySqlType or ImageSqlType, { Category: SqlTypeCategory.String })
                        => sourceValue.CoerceBinaryToStringWithStyle(renderTarget, sc),
                    ({ Category: SqlTypeCategory.String }, VarbinarySqlType or BinarySqlType)
                        => sourceValue.CoerceStringToBinaryWithStyle(this.targetType, sc),
                    _ => Cast.ApplyExplicitCoercion(sourceValue, this.targetType, this.TargetMaxLength, budgetCollation),
                }
                : Cast.ApplyExplicitCoercion(sourceValue, this.targetType, this.TargetMaxLength, budgetCollation);
            // A styled rendering meets the declared length as CAST's does —
            // truncated from a date, Msg 234 from money, into a char / nchar
            // as into the var form (probed 2026-09-25).
            if (styleCode is int style)
            {
                // Hex text is cut at a whole byte, the 0x prefix included:
                // CONVERT(varchar(3), 0x4142, 1) is 0x and varchar(1) empty.
                if (style is 1 or 2
                    && sourceValue.Type is VarbinarySqlType or BinarySqlType or ImageSqlType
                    && renderLength is int max and > 0
                    && !coerced.IsNull
                    && SqlType.IsStringCategory(renderTarget)
                    && coerced.AsString.Length > max)
                {
                    var prefix = style == 1 ? 2 : 0;
                    coerced = SqlValue.FromString(renderTarget, coerced.AsString[..(max < prefix ? 0 : prefix + ((max - prefix) / 2 * 2))]);
                }
                // The Hijri month's name isn't in most code pages, nor a
                // Russian one's (probed 2026-12-30 and 2027-01-01 against SQL
                // Server 2025: question marks).
                if (sourceValue.Type.Category == SqlTypeCategory.DateTime && renderTarget is VarcharSqlType && !coerced.IsNull && !System.Text.Ascii.IsValid(coerced.AsString))
                    coerced = RowEncoder.StorageForm(coerced, renderTarget.WithCollation(budgetCollation ?? dbCollation, Coercibility.CoercibleDefault));
                coerced = Cast.EnforceTargetMaxLength(coerced, renderTarget, renderLength, sourceValue, budgetCollation);
                if (renderTarget != this.targetType)
                    coerced = Cast.RightJustifiedMoney(coerced, sourceValue, renderLength ?? 0).CoerceTo(this.targetType);
            }
        }
        // A style the source type doesn't take is NULL too (Msg 281 / 6358 / 9809;
        // probed 2026-09-26 against SQL Server 2025).
        catch (SimulatedSqlException ex) when (this.tryMode && (Cast.TrySwallows(ex, sourceValue, this.targetType) || ex.Number is 281 or 6358 or 9809))
        {
            coerced = SqlValue.Null(this.targetType);
        }
        catch (SimulatedSqlException ex) when (runtime.Batch.AbsorbsArithmeticFault(ex))
        {
            coerced = Cast.AbsorbedOverflow(this.targetType);
        }

        return this.targetType is SqlVariantSqlType
            ? SqlValue.NameVariantBase(sourceValue, coerced, this.Source.ResultReportsNumeric)
            : this.TargetCollection is not null
                ? Cast.ValidateTypedXml(coerced, this.TargetCollection, this.targetDocument)
                : Cast.RecollateStringResult(coerced, this.targetType, sourceValue.Type, dbCollation);
    }

    /// <summary>
    /// An <c>xml</c> source as <paramref name="style"/> has it written: 1 and 3
    /// leave a text of whitespace alone as it is, where its last character is
    /// otherwise a reference, so that the text survives being parsed again;
    /// 2 is as 0, and any other is Msg 6358 (probed 2027-01-01 against SQL
    /// Server 2025).
    /// </summary>
    private static SqlValue WithWhitespaceOfStyle(SqlValue source, int style) => style switch
    {
        0 or 2 => source,
        1 or 3 => SqlValue.FromXml(LastOfWhitespaceText().Replace(source.AsString, static match => match.ValueSpan[4] switch
        {
            '0' when match.ValueSpan[3] == '2' => " ",
            '9' => "\t",
            _ => "\n",
        })),
        _ => throw SimulatedSqlException.XmlStyleInvalid(style),
    };

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<=>[ \t\n]*)&#x(?:20|09|0A);(?=<)", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex LastOfWhitespaceText();

    /// <summary>
    /// An <c>xml</c> target reads the style as whitespace and DTD handling
    /// rather than as a text layout, so a binary source isn't rendered as hex:
    /// styles 1 and 3 keep whitespace-only text, and 2 and 3 lift the Msg 6359
    /// a <c>DOCTYPE</c> otherwise raises with limited internal-subset support
    /// (<see cref="CoerceWithInternalSubset"/>).
    /// </summary>
    private static SqlValue CoerceToXmlWithStyle(SqlValue source, int style)
    {
        // Only those four styles exist for xml (probed 2026-10-02 against SQL
        // Server 2025).
        if (style is < 0 or > 3)
            throw SimulatedSqlException.XmlStyleInvalid(style);
        try
        {
            return source.CoerceToXml(preserveWhitespace: style is 1 or 3);
        }
        catch (SimulatedSqlException ex) when (style is 2 or 3 && ex.Number == 6359)
        {
            return CoerceWithInternalSubset(source, preserveWhitespace: style == 3);
        }
    }

    /// <summary>
    /// Style 2's limited internal-subset DTD support (probed 2026-10-20
    /// against SQL Server 2025): the subset's entities expand — in text and
    /// attribute values, nested, an entity holding markup parsed as markup —
    /// its attribute defaults apply, a tokenized attribute's value is
    /// whitespace-normalized, anything external is ignored (an external
    /// entity expands to nothing) and the <c>DOCTYPE</c> is dropped. A document
    /// that doesn't parse reports the error its markup would without the
    /// <c>DOCTYPE</c>, positioned in the original text, followed by the
    /// informational Msg 6338.
    /// </summary>
    private static SqlValue CoerceWithInternalSubset(SqlValue source, bool preserveWhitespace)
    {
        // A binary value is read as text the way any binary conversion to
        // xml reads it, its byte-order mark or declared encoding included.
        var (text, national) = source.Type.Category == SqlTypeCategory.String
            ? (source.AsString, SqlType.IsNationalStringCategory(source.Type))
            : SqlValue.DecodeXmlBytes(source.AsBytes);
        var settings = new System.Xml.XmlReaderSettings
        {
            DtdProcessing = System.Xml.DtdProcessing.Parse,
            XmlResolver = null,
            ConformanceLevel = System.Xml.ConformanceLevel.Document,
        };
        System.Xml.Linq.XDocument document;
        try
        {
            using var reader = System.Xml.XmlReader.Create(new StringReader(text), settings);
            document = System.Xml.Linq.XDocument.Load(reader, preserveWhitespace ? System.Xml.Linq.LoadOptions.PreserveWhitespace : System.Xml.Linq.LoadOptions.None);
        }
        catch (System.Xml.XmlException)
        {
            try
            {
                XmlWellFormedness.RejectWithEntities(WithoutDoctype(text), national, preserveWhitespace, InternalSubsetEntities(text));
            }
            catch (SimulatedSqlException parseError)
            {
                throw SimulatedSqlException.FollowedByDtdStripped(parseError);
            }
            throw new NotSupportedException("A DTD-specific XML parse failure under CONVERT style 2 isn't built.");
        }

        var markup = new System.Text.StringBuilder();
        foreach (var node in document.Nodes())
        {
            if (node is not System.Xml.Linq.XDocumentType)
                _ = markup.Append(node.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        }
        return SqlValue.FromString(SqlType.NVarcharMax, markup.ToString()).CoerceToXml(preserveWhitespace);
    }

    /// <summary>
    /// The general entities the <c>DOCTYPE</c>'s internal subset declares,
    /// name to replacement text: a literal's character references expanded
    /// and its entity references kept, an external entity's text empty, and
    /// the first declaration of a name the one that counts.
    /// </summary>
    private static Dictionary<string, string> InternalSubsetEntities(string text)
    {
        var entities = new Dictionary<string, string>();
        var at = text.IndexOf("<!DOCTYPE", StringComparison.Ordinal);
        while (at >= 0 && (at = text.IndexOf("<!ENTITY", at + 1, StringComparison.Ordinal)) >= 0)
        {
            var p = at + "<!ENTITY".Length;
            SkipSpace(text, ref p);
            if (p < text.Length && text[p] == '%')
                continue;
            var nameStart = p;
            while (p < text.Length && !char.IsWhiteSpace(text[p]) && text[p] is not ('"' or '\'' or '>'))
                p++;
            var name = text[nameStart..p];
            SkipSpace(text, ref p);
            var value = string.Empty;
            if (p < text.Length && text[p] is '"' or '\'')
            {
                var close = text.IndexOf(text[p], p + 1);
                if (close < 0)
                    break;
                value = ExpandCharacterReferences(text, p + 1, close);
                p = close + 1;
                SkipSpace(text, ref p);
                if (p < text.Length && text[p] != '>')
                    throw ParseErrorAt(text, XmlParseError.GreaterThanExpected, p);
            }
            _ = entities.TryAdd(name, value);
        }
        return entities;

        static void SkipSpace(string text, ref int p)
        {
            while (p < text.Length && char.IsWhiteSpace(text[p]))
                p++;
        }
    }

    /// <summary>
    /// The entity literal between <paramref name="start"/> and
    /// <paramref name="end"/> with its <c>&amp;#…;</c> references replaced by
    /// their characters; one naming no XML character is Msg 9420 at its
    /// <c>;</c>.
    /// </summary>
    private static string ExpandCharacterReferences(string text, int start, int end)
    {
        var builder = new System.Text.StringBuilder(end - start);
        for (var i = start; i < end; i++)
        {
            if (text[i] == '&' && i + 2 < end && text[i + 1] == '#' && text.IndexOf(';', i, end - i) is > 0 and var close)
            {
                var hex = text[i + 2] is 'x';
                var digits = text.AsSpan(i + (hex ? 3 : 2), close - i - (hex ? 3 : 2));
                if (int.TryParse(digits, hex ? System.Globalization.NumberStyles.AllowHexSpecifier : System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var code))
                {
                    if (code is not (0x9 or 0xA or 0xD or (>= 0x20 and <= 0xD7FF) or (>= 0xE000 and <= 0xFFFD) or (>= 0x10000 and <= 0x10FFFF)))
                        throw ParseErrorAt(text, XmlParseError.IllegalXmlCharacter, close);
                    _ = builder.Append(char.ConvertFromUtf32(code));
                    i = close;
                    continue;
                }
            }
            _ = builder.Append(text[i]);
        }
        return builder.ToString();
    }

    /// <summary>Msg <paramref name="error"/>'s exception at <paramref name="index"/>'s line and character, counted as the XML parse counts them.</summary>
    private static SimulatedSqlException ParseErrorAt(string text, XmlParseError error, int index)
    {
        var line = 1;
        var lineStart = 0;
        for (var i = 0; i < index; i++)
        {
            if (text[i] == '\n' || (text[i] == '\r' && (i + 1 >= text.Length || text[i + 1] != '\n')))
            {
                line++;
                lineStart = i + 1;
            }
        }
        var character = 0;
        for (var i = lineStart; i <= index && i < text.Length; i++)
        {
            if (!(char.IsLowSurrogate(text[i]) && i > lineStart && char.IsHighSurrogate(text[i - 1])))
                character++;
        }
        return SimulatedSqlException.XmlParsingFailed(error, line, character);
    }

    /// <summary><paramref name="text"/> with its <c>DOCTYPE</c> blanked to spaces, so every other character keeps its line and column.</summary>
    private static string WithoutDoctype(string text)
    {
        var start = text.IndexOf("<!DOCTYPE", StringComparison.Ordinal);
        if (start < 0)
            return text;
        var depth = 0;
        var quote = '\0';
        var end = start;
        for (; end < text.Length; end++)
        {
            var c = text[end];
            if (quote != '\0')
            {
                if (c == quote)
                    quote = '\0';
                continue;
            }
            if (c is '"' or '\'')
                quote = c;
            else if (c == '[')
                depth++;
            else if (c == ']')
                depth--;
            else if (c == '>' && depth == 0)
                break;
        }
        var blanked = text.ToCharArray();
        for (var i = start; i <= end && i < blanked.Length; i++)
        {
            if (blanked[i] is not ('\n' or '\r'))
                blanked[i] = ' ';
        }
        return new string(blanked);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
        batch.BindErrors is { } report
            ? Cast.TypeWhileReporting(report, this.Source, this.openToken, this.targetType, this.targetReportsNumeric, batch, resolveColumnType)
            : Cast.RejectIllegalConversion(this.Source, this.Source.GetSqlType(batch, resolveColumnType), this.targetType, this.targetReportsNumeric, batch);

    internal override bool ResultReportsNumeric => this.targetReportsNumeric;

    /// <summary>
    /// Forwards to the converted expression, mirroring <see cref="Cast"/>.
    /// A conversion doesn't hide what its operand reads, and without this an
    /// aggregate whose argument is wrapped in CONVERT looked reference-free to
    /// callers that walk references.
    /// </summary>
    internal override string DebugDisplay() =>
        this.Style is null
            ? $"{(this.tryMode ? "TRY_CONVERT" : "CONVERT")}({this.targetType}, {this.Source.DebugDisplay()})"
            : $"{(this.tryMode ? "TRY_CONVERT" : "CONVERT")}({this.targetType}, {this.Source.DebugDisplay()}, {this.Style.DebugDisplay()})";

    /// <summary>
    /// The bare column this conversion, written without a style, converts to
    /// the type <paramref name="typeOf"/> says it already has — a conversion
    /// that changes nothing — or null.
    /// </summary>
    internal Reference? ColumnKeptAsIs(Func<MultiPartName, SqlType?> typeOf) =>
        this.Style is null && this.Source is Reference column && typeOf(column.ReferencedName) == this.targetType && this.TargetMaxLength is null ? column : null;

    // A typed xml target's collection is no part of a CAST's shape.
    internal override ExpressionNode? WrittenFor => this.Style is null && this.TargetCollection is null
        ? Cast.For(this.Source, this.targetType, this.TargetMaxLength, this.targetReportsNumeric, this.tryMode)
        : null;

    internal override void Describe(NodeShape shape) => shape.Local(this.tryMode).Local(this.targetType).Local(this.TargetMaxLength).Local(this.targetReportsNumeric).Child(this.Source).Child(this.Style);

    // Stability is governed by the value operand; the optional style is a
    // constant / variable and never row-varying.
    internal override Expression? PureConversionOperand => this.Source;

    internal override SqlType? ConversionTarget => this.Style is null ? this.targetType : null;

    internal override Expression DescribedOperand(NullabilityContext context) =>
        this.Style is null && this.TargetCollection is null && NoOpConversionOperand(this.Source.DescribedOperand(context), context.TypeOf(this), context) is { } column ? column : this;

    private protected override bool IsStructuralConstant => this.Source.IsWrittenConstant;

    private static string WithoutTrailingFractionZeros(string text) =>
        text.Contains('.', StringComparison.Ordinal) ? text.TrimEnd('0').TrimEnd('.') : text;
}
