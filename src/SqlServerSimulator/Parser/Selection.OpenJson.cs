using System.Globalization;
using System.Text.Json;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// <c>OPENJSON(json [, doc_path]) [WITH (col TYPE [path] [AS JSON], ...)]</c>
/// rowset-returning function support. Implemented as a <see cref="Selection"/>
/// factory so the rest of the FROM-source machinery (alias / qualifier /
/// lateral re-execution per outer row) reuses the existing derived-table
/// codepath.
/// </summary>
/// <remarks>
/// EF Core 10 emits OPENJSON for primitive collections (<c>List&lt;int&gt;</c>
/// / <c>List&lt;string&gt;</c> properties) and for owned-many-as-JSON
/// projections. Two shapes:
/// <list type="bullet">
/// <item><c>OPENJSON([c].[Tags]) WITH ([value] nvarchar(max) '$')</c> — primitive collection where '$' self-references each array element.</item>
/// <item><c>OPENJSON([c].[Scores]) AS [s]</c> (no WITH) — default schema <c>(key nvarchar(4000), value nvarchar(max), type int)</c>; used for <c>Count()</c>.</item>
/// </list>
/// </remarks>
internal sealed partial class Selection
{
    /// <summary>
    /// Default schema columns when OPENJSON is invoked without a WITH
    /// clause: <c>key nvarchar(4000)</c> in <c>Latin1_General_BIN2</c> and
    /// NOT NULL, <c>value nvarchar(max)</c>, <c>type tinyint</c> NOT NULL
    /// (probed 2026-09-28 against SQL Server 2025). Type code mapping matches
    /// SQL Server's documentation: 0=null, 1=string, 2=number, 3=true/false,
    /// 4=array, 5=object.
    /// </summary>
    private static readonly NVarcharSqlType OpenJsonKeyType = NVarcharSqlType.Get(4000, Collation.Get("Latin1_General_BIN2"), Coercibility.Implicit);
    private static readonly SqlType[] OpenJsonDefaultSchema = [OpenJsonKeyType, SqlType.NVarcharMax, SqlType.TinyInt];
    private static readonly bool[] OpenJsonDefaultNullability = [false, true, false];
    private static readonly string[] OpenJsonDefaultColumnNames = ["key", "value", "type"];

    /// <summary>
    /// The collation of text <c>OPENJSON</c> or <c>STRING_SPLIT</c> takes out
    /// of a string of <paramref name="source"/>'s type, and what standing it
    /// has beside another: the string's own as a column has it, unless that is
    /// the database's, which yields to any other as a literal's does, a column's
    /// string included (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static (Collation Collation, Coercibility Coercibility) GeneratedTextCollation(SqlType? source, Database database) =>
        source is VarcharSqlType or NVarcharSqlType or CharSqlType or NCharSqlType or SystemNameSqlType or TextSqlType or NTextSqlType
            && source.Collation is { } collation && collation.Name != database.Collation.Name
            ? (collation, Coercibility.Implicit)
            : (database.Collation, Coercibility.CoercibleDefault);

    /// <summary>
    /// Builds a Selection that, when executed, evaluates <paramref name="jsonInput"/>
    /// (and optionally <paramref name="docPath"/>) using the supplied outer
    /// resolver and yields one row per JSON array element / object property.
    /// </summary>
    /// <param name="jsonInput">The first argument — the JSON text expression. May correlate to outer columns.</param>
    /// <param name="docPath">The optional second argument — a path expression locating a sub-document; null when omitted.</param>
    /// <param name="withColumns">When non-null, the parsed WITH-clause columns; null selects the default <c>(key, value, type)</c> schema.</param>
    /// <param name="valueCollation">What the default schema's <c>value</c> column reads in (<see cref="GeneratedTextCollation"/>).</param>
    /// <param name="names">What the WITH-clause columns' names compare under where it tells case apart (<see cref="MultiPartName.Same"/>).</param>
    public static Selection FromOpenJson(Expression jsonInput, Expression? docPath, OpenJsonColumn[]? withColumns, (Collation Collation, Coercibility Coercibility)? valueCollation = null, Collation? names = null)
    {
        SqlType[] schema;
        string[] columnNames;
        if (withColumns is null)
        {
            // The value column reads in the document's collation (probed
            // 2026-10-02 against SQL Server 2025); the key keeps its binary one.
            schema = valueCollation is not var (collation, coercibility)
                ? OpenJsonDefaultSchema
                : [OpenJsonKeyType, SqlType.NVarcharMax.WithCollation(collation, coercibility), SqlType.TinyInt];
            columnNames = OpenJsonDefaultColumnNames;
        }
        else
        {
            schema = new SqlType[withColumns.Length];
            columnNames = new string[withColumns.Length];
            for (var i = 0; i < withColumns.Length; i++)
            {
                schema[i] = withColumns[i].Type;
                columnNames[i] = withColumns[i].Name;
                // A name written twice is legal here: the name reads the
                // first, and SELECT * returns both (probed 2026-10-06 against
                // SQL Server 2025). A later one goes under a name no reference
                // can spell, which the star expansion shows as written.
                for (var earlier = 0; earlier < i; earlier++)
                {
                    if (MultiPartName.Same(names, withColumns[earlier].Name, withColumns[i].Name))
                    {
                        columnNames[i] = ShadowedColumnName(withColumns[i].Name, i);
                        break;
                    }
                }
            }
        }

        return new Selection(schema, columnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            (batch, outerResolver) => EnumerateOpenJsonRows(jsonInput, docPath, withColumns, schema, batch, outerResolver))
        {
            ColumnNullability = withColumns is null ? OpenJsonDefaultNullability : null,
            ColumnReportsNumeric = withColumns is not null && Array.Exists(withColumns, static column => column.WrittenNumeric)
                ? Array.ConvertAll(withColumns, static column => column.WrittenNumeric)
                : null,
            // No OPENJSON column is updatable (probed 2026-09-28 against SQL Server 2025).
            ColumnWireFlags = DerivedColumns(schema.Length),
        };
    }

    /// <summary>
    /// The internal name of a column whose written name an earlier column of
    /// the same source already took; <see cref="ShadowedColumnDisplayName"/>
    /// recovers the written one.
    /// </summary>
    private static string ShadowedColumnName(string written, int ordinal) =>
        string.Create(CultureInfo.InvariantCulture, $"{written}{ShadowedNameSeparator}{ordinal}");

    private const char ShadowedNameSeparator = '\u0001';

    /// <summary>The written name of a column <see cref="ShadowedColumnName"/> renamed, else null.</summary>
    internal static string? ShadowedColumnDisplayName(string columnName) =>
        columnName.LastIndexOf(ShadowedNameSeparator) is var at and >= 0 ? columnName[..at] : null;

    private static IEnumerable<byte[]> EnumerateOpenJsonRows(
        Expression jsonInput,
        Expression? docPath,
        OpenJsonColumn[]? withColumns,
        SqlType[] schema,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var resolver = outerResolver ?? (n => throw SimulatedSqlException.InvalidColumnName(n));
        var runtime = new RuntimeContext(resolver, batch);
        var jsonValue = jsonInput.Run(runtime);
        if (jsonValue.IsNull)
            yield break;

        // Any other type is read as the nvarchar it converts to, so a number
        // is Msg 13609 at its first digit and a binary its bytes as UTF-16
        // (probed 2026-10-02 against SQL Server 2025).
        if (!SqlType.IsStringCategory(jsonValue.Type) && jsonValue.Type is not JsonSqlType)
            jsonValue = jsonValue.CoerceTo(SqlType.NVarcharMax);

        // OPENJSON's own Msg 13609 State byte: 4 when the reader was inside the
        // value it was after, 3 when it was still looking for it. Without a
        // document path the value is the root, so it is always 4; with one, a
        // scan that stopped partway through a value is the tell.
        var scan = JsonText.Scan(jsonValue.AsString);
        var searchState = (byte)(docPath is null || !scan.CleanCut ? 4 : 3);
        if (scan.Text is null)
            throw scan.Error(searchState);

        using var doc = JsonText.Parse(scan.Text);
        var root = doc.RootElement;

        // Whether unfolding the target means reading past the point the
        // document stopped making sense. Without a document path the target is
        // the root, so that's just whether the root closed.
        var targetTruncated = scan.OpenDepth > 0;
        if (docPath is not null)
        {
            var pathValue = docPath.Run(runtime);
            if (pathValue.IsNull)
                throw SimulatedSqlException.InvalidArgumentDataType("NULL", 2, "OPENJSON", state: 9);
            var path = JsonPath.Parse(pathValue.AsString);
            JsonElement match;
            JsonWalkResult result;
            if (path.IsAdvanced)
            {
                result = SelectAdvancedDocumentPath(root, path, jsonValue.Type, withColumns is not null, out match);
            }
            else
            {
                result = path.Walk(root, scan, out match);
            }
            if (result is JsonWalkResult.Exhausted && scan.HasError)
                throw scan.Error(searchState);
            // Lax mode opens nothing where a strict path raises: a miss is
            // Msg 13608 state 3 (7 over a json document, probed 2026-09-26),
            // and a value that isn't an object or array — JSON null included
            // — Msg 13611 (probed 2026-09-24 against SQL Server 2025).
            var strict = path.Mode == JsonPathMode.Strict;
            if (result is JsonWalkResult.Exhausted or JsonWalkResult.Abandoned)
            {
                if (strict)
                    throw SimulatedSqlException.JsonStrictPathNotFound(jsonValue.Type is JsonSqlType ? (byte)7 : (byte)3);
                yield break;
            }
            // An empty object or array is refused as the scalar is (probed
            // 2026-12-30 against SQL Server 2025).
            if (strict && result == JsonWalkResult.Resolved && !(match.ValueKind == JsonValueKind.Object ? match.EnumerateObject().MoveNext() : match.ValueKind == JsonValueKind.Array && match.GetArrayLength() != 0))
                throw SimulatedSqlException.JsonNotObjectOrArrayForOpenJson(jsonValue.Type is JsonSqlType ? (byte)3 : withColumns is null ? (byte)1 : (byte)2);
            root = match;
            targetTruncated = result == JsonWalkResult.Truncated;
        }

        // An explicit WITH schema evaluates its column paths relative to
        // the root document: an array root yields one row per element
        // (paths relative to the element), an object root yields a single
        // row (paths relative to the root). The default (key, value, type)
        // schema instead unfolds the root — one row per array element or
        // per object property. An empty object root yields no row, where an
        // empty object an array holds still yields its row (probed 2026-10-21
        // against SQL Server 2025: `{}` and `$.a` over `{"a":{}}` read no
        // row, `[{}]` reads one).
        if (root.ValueKind == JsonValueKind.Object && withColumns is not null)
        {
            if (root.EnumerateObject().MoveNext())
                yield return BuildOpenJsonRow(root, withColumns, schema, key: "", jsonValue.Type, isLoneObject: true);
        }
        else if (root.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var element in root.EnumerateArray())
            {
                yield return BuildOpenJsonRow(element, withColumns, schema, key: index.ToString(System.Globalization.CultureInfo.InvariantCulture), jsonValue.Type);
                index++;
            }
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in root.EnumerateObject())
                yield return BuildOpenJsonRow(property.Value, withColumns, schema, key: property.Name, jsonValue.Type);
        }

        // A target that stopped short is Msg 13609 only after the rows it did
        // carry — real streams them, then raises. Text past a complete target
        // is invisible: OPENJSON stops at its closing bracket.
        if (targetTruncated)
            throw scan.Error(4);
    }

    /// <summary>
    /// An <c>OPENJSON</c> document path with SQL Server 2025's advanced
    /// accessors (probed 2026-09-27 and 2026-12-30 against SQL Server 2025): a
    /// wildcard or a range of two different ends is Msg 13665 state 5 over
    /// <c>json</c> and Msg 13660 over text, which also refuses <c>last</c> and a list; otherwise the one value the
    /// path selects is opened, and a path selecting none or several opens
    /// nothing.
    /// </summary>
    private static JsonWalkResult SelectAdvancedDocumentPath(JsonElement root, in JsonPath path, SqlType documentType, bool explicitSchema, out JsonElement match)
    {
        if (documentType is JsonSqlType)
        {
            if (path.HasWildcard || path.HasWideRange)
                throw SimulatedSqlException.JsonOpenJsonComplexPath(5);
        }
        else
        {
            JsonText.RejectTextAccessors(path, documentType);
            if (path.HasWildcard || path.HasWideRange)
                throw SimulatedSqlException.JsonAdvancedAccessorNotSupported(explicitSchema ? "OpenJson with explicit schema" : "OpenJson with default schema", explicitSchema ? (byte)3 : (byte)2);
        }

        var nodes = new List<JsonElement>();
        if (path.Select(root, nodes, overText: false, out _) && nodes.Count == 1)
        {
            match = nodes[0];
            return JsonWalkResult.Resolved;
        }
        match = default;
        return JsonWalkResult.Abandoned;
    }

    /// <summary>
    /// A <c>WITH</c> column path with SQL Server 2025's advanced accessors
    /// reads the first value it selects (probed 2026-09-27 against SQL Server
    /// 2025). A wildcard is Msg 13665 state 3 over <c>json</c>; text refuses
    /// <c>last</c> and a list as every reader does.
    /// </summary>
    private static JsonElement? SelectAdvancedColumnPath(JsonElement element, in JsonPath path, SqlType documentType, byte strictNotFoundState)
    {
        if (documentType is JsonSqlType && path.HasWildcard)
            throw SimulatedSqlException.JsonOpenJsonComplexPath(3);
        JsonText.RejectTextAccessors(path, documentType);
        var nodes = new List<JsonElement>();
        return path.Select(element, nodes, overText: false, out var partial) && nodes.Count > 0 && !(partial && path.Mode == JsonPathMode.Strict && path.HasWildcard) ? nodes[0]
            : path.Mode == JsonPathMode.Strict ? throw SimulatedSqlException.JsonStrictPathNotFound(strictNotFoundState)
            : null;
    }

    private static byte[] BuildOpenJsonRow(JsonElement element, OpenJsonColumn[]? withColumns, SqlType[] schema, string key, SqlType documentType, bool isLoneObject = false)
    {
        if (withColumns is null)
        {
            // Default schema: (key, value, type).
            var typeCode = element.ValueKind switch
            {
                JsonValueKind.Null => 0,
                JsonValueKind.String => 1,
                JsonValueKind.Number => 2,
                JsonValueKind.True or JsonValueKind.False => 3,
                JsonValueKind.Array => 4,
                JsonValueKind.Object => 5,
                _ => 0,
            };
            var keyValue = SqlValue.FromNVarchar(OpenJsonKeyType, key.Length > OpenJsonKeyType.length ? key[..OpenJsonKeyType.length] : key);
            var valueType = schema[1];
            var valueText = element.ValueKind switch
            {
                JsonValueKind.Null => SqlValue.Null(valueType),
                JsonValueKind.String => SqlValue.FromString(valueType, JsonText.StringValue(element)),
                JsonValueKind.True => SqlValue.FromString(valueType, "true"),
                JsonValueKind.False => SqlValue.FromString(valueType, "false"),
                _ => SqlValue.FromString(valueType, element.GetRawText()),
            };
            return RowEncoder.EncodeRow(schema, [keyValue, valueText, SqlValue.FromByte((byte)typeCode)]);
        }

        var values = new SqlValue[withColumns.Length];
        for (var i = 0; i < withColumns.Length; i++)
        {
            var column = withColumns[i];
            // A column path's strict miss is state 6, or 8 over a json
            // document (probed 2026-09-26 against SQL Server 2025).
            var strictState = documentType is JsonSqlType ? (byte)8 : (byte)6;
            var matched = column.Path.IsAdvanced
                ? SelectAdvancedColumnPath(element, column.Path, documentType, strictState)
                : column.Path.Walk(element, strictNotFoundState: strictState);
            // A text document's lone object isn't its own subtree (probed
            // 2026-12-30 against SQL Server 2025: '$' AS JSON is NULL, or a
            // strict miss, where an array's element or a json document answers).
            if (isLoneObject && column.Path.Segments.Length == 0 && documentType is not JsonSqlType)
                matched = column.Path.Mode == JsonPathMode.Strict ? throw SimulatedSqlException.JsonStrictPathNotFound(strictState) : null;
            values[i] = matched is null
                ? SqlValue.Null(column.Type)
                : ExtractColumnValue(matched.Value, column, documentType);
        }
        return RowEncoder.EncodeRow(schema, values);
    }

    /// <summary>
    /// Coerces the matched JSON element to the WITH-clause column's
    /// declared SQL type. Strings parse via the existing CAST path; numbers
    /// parse via the standard numeric literal route. NULL JSON values
    /// surface as SQL NULL of the column's type.
    /// </summary>
    private static SqlValue ExtractColumnValue(JsonElement element, OpenJsonColumn column, SqlType documentType)
    {
        if (column.AsJson)
        {
            // AS JSON: return the matched object/array subtree as verbatim
            // text. A JSON null or (under lax) a non-null scalar yields NULL;
            // a non-null scalar under strict raised Msg 13624 inside Extract.
            var subtree = JsonSubtree.Extract(element, column.Path.Mode);
            return subtree is null ? SqlValue.Null(column.Type) : SqlValue.FromNVarchar(subtree).CoerceTo(column.Type);
        }

        // A json column without AS JSON reads nothing from a json document,
        // whatever the path finds; over text it converts the scalar's text
        // as any column does, so a number is Msg 13609 (probed 2026-09-26
        // against SQL Server 2025).
        if (column.Type is JsonSqlType && documentType is JsonSqlType)
            return SqlValue.Null(column.Type);

        if (element.ValueKind == JsonValueKind.Null)
            return SqlValue.Null(column.Type);

        // An object or an array is no scalar for the column to read: NULL, or
        // Msg 13624 under strict (probed 2026-10-02 against SQL Server 2025).
        if (element.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            return column.Path.Mode == JsonPathMode.Strict ? throw SimulatedSqlException.JsonObjectOrArrayNotFound(1) : SqlValue.Null(column.Type);

        // The scalar's text converts as a string would — `true` / `false` as
        // the words — except that a character target cuts it to length rather
        // than refusing it, and a binary one decodes it as base64.
        var asText = element.ValueKind == JsonValueKind.String ? JsonText.StringValue(element) : element.GetRawText();
        if (documentType is JsonSqlType && ExtractNativeScalar(element, asText, column) is { } native)
            return native;
        return column.Type switch
        {
            VarcharSqlType or NVarcharSqlType or CharSqlType or NCharSqlType => SqlValue.FromNVarchar(Truncate(asText, column.Type)).CoerceTo(column.Type),
            VarbinarySqlType or BinarySqlType or RowVersionSqlType => DecodeBase64(asText, column.Type),
            _ => SqlValue.FromNVarchar(SqlType.NVarcharMax, asText).OutgrowsScalar(column.Type) ? throw SimulatedSqlException.StringOrBinaryWouldBeTruncatedLegacy(state: 10)
                : CoerceNamingDecimal(SqlValue.FromNVarchar(asText), column),
        };
    }

    /// <summary>
    /// What a scalar of a <c>json</c> document reads as where its text's own
    /// conversion wouldn't say, null anywhere else. A number is a number to a
    /// string column, which is too short for it (Msg 8115) rather than cutting
    /// it. Under the path <c>'$'</c>, an array's own elements, it is one to an
    /// integer column too, which answers NULL for a fraction, and for a
    /// <c>true</c>, unless its whole part doesn't fit an <c>int</c>; and a binary
    /// column takes the text's bytes, where under any other path it refuses a
    /// number (Msg 13665). Probed 2026-12-30 against SQL Server 2025, 15 values
    /// into 17 types by five paths.
    /// </summary>
    private static SqlValue? ExtractNativeScalar(JsonElement element, string text, OpenJsonColumn column)
    {
        var isNumber = element.ValueKind == JsonValueKind.Number;
        var isElement = column.Path.Segments.Length == 0;
        switch (column.Type)
        {
            case VarcharSqlType or CharSqlType or NVarcharSqlType or NCharSqlType when isNumber:
                var length = Expressions.Cast.VarFormOfFixedString(column.Type)?.Length ?? column.Type switch
                {
                    VarcharSqlType { length: var characters } => characters,
                    NVarcharSqlType { length: var characters } => characters,
                    _ => SqlType.MaxLengthSentinel,
                };
                return length < 0 || text.Length <= length ? null : Expressions.Cast.ApplyCoercion(NumberOf(text), column.Type, length);
            case VarbinarySqlType or BinarySqlType when isElement:
                return SqlValue.FromVarbinary(System.Text.Encoding.UTF8.GetBytes(text)) is var bytes && column.Type is VarbinarySqlType { length: > 0 and var most } && bytes.AsBytes.Length > most
                    ? SqlValue.FromVarbinary(bytes.AsBytes[..most])
                    : bytes.CoerceTo(column.Type);
            case VarbinarySqlType or BinarySqlType when isNumber:
                throw SimulatedSqlException.JsonOpenJsonComplexPath(state: 5);
            case BitSqlType when isElement && isNumber && text.Contains('.', StringComparison.Ordinal):
                return SqlValue.Null(column.Type);
            case Int32SqlType or SmallIntSqlType or TinyIntSqlType when isElement && element.ValueKind != JsonValueKind.String:
                if (!isNumber)
                    return SqlValue.Null(column.Type);
                var number = NumberOf(text);
                if (number.Type is not DecimalSqlType)
                    return Expressions.Cast.ApplyCoercion(number, column.Type, null);
                return Decimal38.TryTruncate(number.AsDecimal38, Decimal38.MaxPrecision, 0, out var whole) && whole.Magnitude <= (whole.IsNegative ? 1u + int.MaxValue : int.MaxValue)
                    ? SqlValue.Null(column.Type)
                    : throw SimulatedSqlException.ArithmeticOverflow(column.Type.SqlServerName);
            default:
                return null;
        }

        // An integer of 30 bits or fewer is an int, and any other a bigint
        // (probed 2026-12-30: 536870911 is '*' to a varchar(3), 536870912
        // Msg 8115).
        static SqlValue NumberOf(string text) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var small) && small is >= -(1 << 29) and < 1 << 29 ? SqlValue.FromInt32(small)
            : long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var large) ? SqlValue.FromInt64(large)
            : SqlValue.FromNVarchar(text).CoerceTo(SqlType.GetDecimal(Decimal38.MaxPrecision, 10));
    }

    /// <summary>
    /// A conversion failure names the column's type as written: a column
    /// declared <c>decimal</c> reports <c>decimal</c> where a CAST reports
    /// <c>numeric</c> for either spelling (probed 2026-10-02 against SQL Server
    /// 2025).
    /// </summary>
    private static SqlValue CoerceNamingDecimal(SqlValue text, OpenJsonColumn column)
    {
        try
        {
            return text.CoerceTo(column.Type);
        }
        catch (SimulatedSqlException ex) when (ex.Number == 8114 && column.WrittenDecimal)
        {
            throw SimulatedSqlException.ConvertingDataTypeError(text.Type, "decimal").AbortingAsUnderXactAbort();
        }
    }

    private static string Truncate(string text, SqlType target)
    {
        var length = target switch
        {
            VarcharSqlType v => v.length,
            NVarcharSqlType nv => nv.length,
            CharSqlType c => c.length,
            NCharSqlType nc => nc.length,
            _ => 0,
        };
        return length > 0 && text.Length > length ? text[..length] : text;
    }

    /// <summary>
    /// A binary column reads its scalar as base64, passing over every character
    /// the alphabet lacks: Msg 13612 where the rest doesn't decode, and Msg
    /// 13613 where a bounded column can't hold it — state 1 for a text longer
    /// than any that fits, 5 for one only its bytes show to be, and 2 for a
    /// <c>rowversion</c>, which takes eight bytes alone (probed 2026-10-02 and
    /// 2027-01-01 against SQL Server 2025).
    /// </summary>
    private static SqlValue DecodeBase64(string text, SqlType target)
    {
        var length = target switch
        {
            VarbinarySqlType v => v.length,
            BinarySqlType b => b.length,
            _ => 8,
        };
        var rowVersion = target is RowVersionSqlType;
        if (length > 0 && text.Length > (length + 2) / 3 * 4)
            throw SimulatedSqlException.OpenJsonBase64Truncated(1);
        var digits = new char[text.Length];
        var count = 0;
        var passedOver = 0;
        foreach (var c in text)
        {
            var isDigit = char.IsAsciiLetterOrDigit(c) || c is '+' or '/' or '=';
            if (isDigit)
                digits[count++] = c;
            passedOver = isDigit ? 0 : passedOver + 1;
        }
        // Past a last whole group the decoder wants room for another while
        // the text has characters left, were it only to pass over them.
        if (passedOver > 0 && count > 0 && count % 4 == 0 && digits[count - 1] != '=' && length - (count / 4 * 3) is > 0 and < 3)
            throw passedOver < 4 ? SimulatedSqlException.OpenJsonNotBase64() : SimulatedSqlException.OpenJsonBase64Truncated(5);
        var bytes = new byte[(count * 3 / 4) + 3];
        return !Convert.TryFromBase64Chars(digits.AsSpan(0, count), bytes, out var written)
                ? throw (rowVersion ? SimulatedSqlException.OpenJsonBase64Truncated(2) : SimulatedSqlException.OpenJsonNotBase64())
            : length > 0 && written > length ? throw SimulatedSqlException.OpenJsonBase64Truncated(5)
            : rowVersion && written < 8 ? throw SimulatedSqlException.OpenJsonBase64Truncated(2)
            : SqlValue.FromVarbinary(bytes[..written]).CoerceTo(target);
    }

    /// <summary>
    /// Parses an <c>OPENJSON(...) [WITH (...)]</c> source from
    /// <paramref name="context"/>. Enters with <see cref="ParserContext.Token"/>
    /// on the <c>OPENJSON</c> name; on return <see cref="ParserContext.Token"/>
    /// sits on the first token after the closing <c>)</c> of OPENJSON
    /// (no WITH) or after the closing <c>)</c> of the WITH clause —
    /// already advanced one past the source's last token, ready for the
    /// caller's alias / comma / JOIN handling.
    /// </summary>
    public static Selection ParseOpenJson(ParserContext context, Func<MultiPartName, SqlType>? outerTypeResolver)
    {
        _ = context.IndexedViewShapeCollector?.UsesOpenJson = true;
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // First arg: the JSON-bearing expression (typically a column reference).
        context.MoveNextRequired();
        var jsonInput = Expression.Parse(context);

        Expression? docPath = null;
        if (context.Token is Operator { Character: ',' })
        {
            context.MoveNextRequired();
            docPath = Expression.Parse(context);
            if (Expression.IsUntypedNullLiteral(docPath))
                throw SimulatedSqlException.InvalidArgumentDataType("NULL", 2, "OPENJSON", state: 9);
        }

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        // Advance past the OPENJSON `)`.
        context.MoveNextOptional();

        BindRowsetArgument(context, docPath, outerTypeResolver);
        // A string document's collation is the one its text columns read in.
        var valueCollation = GeneratedTextCollation(
            jsonInput.GetSqlType(context.Batch, outerTypeResolver ?? (static name => throw SimulatedSqlException.UnboundColumnReference(name))), context.CurrentDatabase);

        OpenJsonColumn[]? withColumns = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            withColumns = ParseOpenJsonWithColumns(context, outerTypeResolver, valueCollation);
            // ParseOpenJsonWithColumns leaves Token on the WITH `)`; advance past.
            context.MoveNextOptional();
        }

        return OverArguments(context, FromOpenJson(jsonInput, docPath, withColumns, valueCollation, context.CurrentDatabase.Naming), jsonInput, docPath);
    }

    /// <summary>
    /// Parses the body of an OPENJSON <c>WITH (col TYPE [path] [AS JSON], ...)</c>
    /// clause. Enters with <see cref="ParserContext.Token"/> on the
    /// <c>WITH</c> keyword; on return Token sits on the closing <c>)</c>.
    /// <c>AS JSON</c> is accepted only on <c>nvarchar(max)</c> columns
    /// (Msg 13618 otherwise) and flags the column for subtree extraction.
    /// </summary>
    private static OpenJsonColumn[] ParseOpenJsonWithColumns(ParserContext context, Func<MultiPartName, SqlType>? outerTypeResolver, (Collation Collation, Coercibility Coercibility) valueCollation)
    {
        _ = outerTypeResolver;
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // Each column's path is read once the whole list has parsed, so a
        // syntax error anywhere in it is reported ahead of a malformed path,
        // as real's compile reports it (probed 2026-10-25 against SQL Server
        // 2025: `v int N'$.' + x` is Msg 102 near '+').
        var columns = new List<(string Name, SqlType Type, string Path, bool AsJson, bool WrittenDecimal, bool WrittenNumeric)>();
        while (true)
        {
            // A reserved table-hint word where a column name belongs is the
            // legacy hint form's Msg 1018 (probed 2026-10-08 against SQL
            // Server 2025: WITH (INDEX(ix)), WITH (HOLDLOCK int)).
            if (context.GetNextRequired() is not Name columnNameToken)
            {
                throw context.Token is ReservedKeyword { Keyword: Keyword.Index or Keyword.HoldLock } hint
                    ? SimulatedSqlException.TableHintNeedsWithKeyword(hint.Source)
                    : SimulatedSqlException.SyntaxErrorNear(context);
            }
            var columnName = columnNameToken.Value;

            context.MoveNextRequired();
            var (qualifiedTypeName, typeNameToken) = TypeNameSynonyms.ReadTypeName(context);
            context.MoveNextRequired();

            int? declaredMaxLength = null;
            int? declaredScale = null;
            if (context.Token is Operator { Character: '(' })
            {
                _ = context.GetNextRequired();
                declaredMaxLength = TypeNameSynonyms.ReadFirstTypeArgument(context, columnDefinition: true);

                switch (context.GetNextRequired())
                {
                    case Operator { Character: ',' }:
                        _ = context.GetNextRequired();
                        declaredScale = TypeNameSynonyms.ReadSecondTypeArgument(context, typeNameToken, columnDefinition: true);
                        if (context.GetNextRequired() is not Operator { Character: ')' })
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                        break;
                    case Operator { Character: ')' }:
                        break;
                    default:
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                }
                context.MoveNextRequired();
            }

            // A name after the type is the syntax error at it ahead of the
            // type's lookup (probed 2026-10-21 against SQL Server 2025:
            // `WITH (v nosuch int '$')` is Msg 102 near 'int').
            if (context.Token is Name)
                throw SimulatedSqlException.SyntaxErrorNear(context);

            var (resolvedType, _, _, aliasType) = Simulation.ResolveTypeReference(
                context.Batch, qualifiedTypeName, typeNameToken, declaredMaxLength, declaredScale,
                index: columns.Count + 1, TypeSpecSite.Column, columnName: columnName);

            // A character type written without a length is one character
            // long, as in a declaration (probed 2026-10-02 against SQL Server
            // 2025).
            if (declaredMaxLength is null)
            {
                resolvedType = resolvedType switch
                {
                    VarcharSqlType { length: 0 } v => VarcharSqlType.Get(1, v.Collation, v.Coercibility),
                    NVarcharSqlType { length: 0 } nv => NVarcharSqlType.Get(1, nv.Collation, nv.Coercibility),
                    _ => resolvedType,
                };
            }

            // Real refuses a type the reader has no conversion for while it
            // parses (probed 2026-10-02 against SQL Server 2025).
            if (resolvedType is TextSqlType or NTextSqlType or SqlVariantSqlType or ImageSqlType)
                throw SimulatedSqlException.OpenJsonUnsupportedLobType();
            if (resolvedType is HierarchyIdSqlType or SpatialSqlType or ClrUdtSqlType)
                throw SimulatedSqlException.OpenJsonUnsupportedClrType();

            if (resolvedType is VarcharSqlType or NVarcharSqlType or CharSqlType or NCharSqlType)
                resolvedType = resolvedType.WithCollation(valueCollation.Collation, valueCollation.Coercibility);
            if (context.Token is ReservedKeyword { Keyword: Keyword.Collate })
            {
                // Real's grammar takes COLLATE after a type of at most one
                // argument, and names a float(n) of 24 bits or fewer by the
                // word written rather than as real (probed 2026-10-06 against
                // SQL Server 2025).
                if (declaredScale is not null)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                var collationName = Expressions.CollateExpression.ResolvePseudoCollationName(context.GetNextRequired() switch
                {
                    UnquotedString us => us.Value,
                    Name n => n.Value,
                    _ => throw SimulatedSqlException.SyntaxErrorNear(context),
                }, context.Batch);
                // The name is judged first (probed 2026-10-06 against SQL
                // Server 2025).
                if (!Collation.IsRecognized(collationName))
                    throw SimulatedSqlException.InvalidCollation(collationName, state: 2);
                if (!SqlType.IsStringCategory(resolvedType) || resolvedType is XmlSqlType)
                {
                    throw SimulatedSqlException.OpenJsonColumnNotCollatable(
                        resolvedType == SqlType.Real && typeNameToken.Value.Equals("float", StringComparison.OrdinalIgnoreCase)
                            ? "float"
                            : resolvedType.SqlServerName);
                }
                resolvedType = resolvedType.WithCollation(Collation.Get(collationName), Coercibility.Implicit);
                context.MoveNextRequired();
            }

            // Optional per-column path literal; defaults to the column's own
            // name as a quoted member, escaped as STRING_ESCAPE does.
            string path;
            if (context.Token is Literal { Text: { } written })
            {
                path = written;
                context.MoveNextRequired();
            }
            else
            {
                var quoted = new System.Text.StringBuilder("$.");
                Expressions.JsonValueRender.AppendJsonString(quoted, columnName);
                path = quoted.Replace("/", "\\/").ToString();
            }

            // AS JSON modifier — real SQL Server accepts it only on
            // nvarchar(max) and json columns and raises Msg 13618 for any other type
            // (probe-confirmed). The matched object/array subtree is later
            // extracted as verbatim JSON text; see ExtractColumnValue.
            var asJson = false;
            if (context.Token is ReservedKeyword { Keyword: Keyword.As })
            {
                if (context.GetNextRequired() is not Name { Value: var modifier }
                    || !string.Equals(modifier, "JSON", StringComparison.OrdinalIgnoreCase))
                {
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                }
                if (resolvedType is not (NVarcharSqlType { length: SqlType.MaxLengthSentinel } or JsonSqlType))
                    throw SimulatedSqlException.OpenJsonAsJsonRequiresNVarcharMax();
                asJson = true;
                context.MoveNextRequired();
            }

            columns.Add((columnName, resolvedType, path, asJson,
                resolvedType is DecimalSqlType && typeNameToken.Value.Equals("decimal", StringComparison.OrdinalIgnoreCase),
                resolvedType is DecimalSqlType && (aliasType?.SpelledNumeric ?? typeNameToken.Value.Equals("numeric", StringComparison.OrdinalIgnoreCase))));

            if (context.Token is Operator { Character: ')' })
                break;
            if (context.Token is not Operator { Character: ',' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }

        return [.. columns.Select(static column => new OpenJsonColumn(column.Name, column.Type, JsonPath.Parse(column.Path), column.AsJson) { WrittenDecimal = column.WrittenDecimal, WrittenNumeric = column.WrittenNumeric })];
    }
}

/// <summary>
/// One column from an <c>OPENJSON … WITH (...)</c> clause. Per-column path
/// is parsed once at FROM-source-parse time (not per row) since the WITH
/// clause's path argument is always a string literal.
/// </summary>
internal sealed class OpenJsonColumn(string name, SqlType type, JsonPath path, bool asJson)
{
    public readonly string Name = name;
    public readonly SqlType Type = type;
    public readonly JsonPath Path = path;

    /// <summary>The <c>AS JSON</c> modifier was present: the column extracts
    /// the matched object/array subtree as verbatim JSON text rather than
    /// coercing a scalar leaf to <see cref="Type"/>.</summary>
    public readonly bool AsJson = asJson;

    /// <summary>Whether the column's type was written <c>decimal</c>, the name its conversion errors carry.</summary>
    public bool WrittenDecimal;

    /// <summary>Whether it was written <c>numeric</c>, or as an alias of one, which is how the column reads.</summary>
    public bool WrittenNumeric;
}
