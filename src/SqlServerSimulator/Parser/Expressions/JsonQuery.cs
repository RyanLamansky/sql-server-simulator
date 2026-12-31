using System.Text;
using System.Text.Json;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>JSON_QUERY(json, path)</c>: extracts an object or array subtree
/// from a JSON text by path. Returns <c>nvarchar(MAX)</c>; scalar matches
/// and missing-path cases yield SQL NULL under the default lax mode —
/// complement of <see cref="JsonValue"/> (which returns NULL for non-scalar
/// matches and the scalar text otherwise).
/// </summary>
/// <remarks>
/// The path argument is optional: <c>JSON_QUERY(json)</c> is shorthand for
/// <c>JSON_QUERY(json, '$')</c> and hands back the whole document (whitespace
/// shape preserved, outer padding dropped) when it parses as a JSON object or
/// array. DACFx-emitted computed columns (WWI's
/// <c>Application.People.OtherLanguages</c>, <c>Warehouse.StockItems.Tags</c>)
/// supply an explicit path. A third argument raises Msg 189.
/// </remarks>
internal sealed class JsonQuery : Expression
{
    private readonly Expression jsonInput;

    /// <summary>
    /// The path expression, or null for the 1-argument form — which behaves as
    /// the lax <c>'$'</c> path rather than allocating a literal for it.
    /// </summary>
    private readonly Expression? pathInput;

    private JsonPath.ParsedPath? parsedPath;

    /// <summary>
    /// Whether SQL Server 2025's <c>WITH ARRAY WRAPPER</c> closes the
    /// argument list, which gathers everything the path selects into one array.
    /// </summary>
    public readonly bool ArrayWrapper;

    /// <summary>The result type the statement bound, which the rows carry.</summary>
    private SqlType? resultType;

    public JsonQuery(ParserContext context)
    {
        this.jsonInput = Parse(context);
        if (context.Token is Operator { Character: ',' })
        {
            this.pathInput = Parse(context.MoveNextRequiredReturnSelf());
            if (context.Token is Operator { Character: ',' })
                throw SimulatedSqlException.FunctionArgumentCountRange("json_query", 1, 2);
        }
        this.ArrayWrapper = ParseArrayWrapper(context);
    }

    /// <summary>
    /// Reads <c>WITH ARRAY WRAPPER</c> (any case). Real takes no other
    /// wrapper form — <c>CONDITIONAL</c>, <c>UNCONDITIONAL</c> and
    /// <c>WITHOUT</c> are Msg 102 at the word, and a bare <c>WITH WRAPPER</c>
    /// at the token after it (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    private static bool ParseArrayWrapper(ParserContext context)
    {
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            return false;
        context.MoveNextRequired();
        if (IsWord(context, "WRAPPER"))
            throw SimulatedSqlException.SyntaxErrorNear(context.MoveNextRequiredReturnSelf());
        if (!IsWord(context, "ARRAY"))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (!IsWord(context, "WRAPPER"))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        return true;

        static bool IsWord(ParserContext context, string word) =>
            context.Token is StringToken { Value: var written } && Collation.Baseline.Equals(written, word);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var jsonValue = this.jsonInput.Run(runtime);
        var resultType = this.resultType ?? ResultType(jsonValue.Type, runtime.Batch);

        // A bounded document is read as the nvarchar(4000) the function
        // returns, so text past its 4000th character is gone before the reader
        // starts (probed 2026-10-02 against SQL Server 2025).
        if (resultType is NVarcharSqlType { length: BoundedChars } && !jsonValue.IsNull && jsonValue.AsString is { Length: > BoundedChars } text)
            jsonValue = SqlValue.FromString(resultType, text[..BoundedChars]);
        if (this.pathInput is null)
        {
            return jsonValue.IsNull ? SqlValue.Null(resultType)
                : this.ArrayWrapper ? Wrap(jsonValue, JsonPath.Root, resultType)
                : Extract(jsonValue, JsonPath.Root, resultType);
        }

        var pathValue = JsonText.RequirePathValue(this.pathInput.Run(runtime), "JSON_QUERY");
        if (jsonValue.IsNull)
            return SqlValue.Null(resultType);
        var path = JsonPath.Parse(pathValue.AsString, ref this.parsedPath);
        return this.ArrayWrapper ? Wrap(jsonValue, path, resultType)
            : path.IsAdvanced ? ExtractAdvanced(jsonValue, path, resultType)
            : Extract(jsonValue, path, resultType);
    }

    /// <summary>
    /// <c>WITH ARRAY WRAPPER</c>: every value the path selects, scalars
    /// included, as the elements of one array — <c>[]</c> for a wildcard over
    /// an empty array, NULL for a path that finds nothing, and under
    /// <c>strict</c> Msg 13608 for a path that misses anywhere, state 5 over
    /// <c>json</c> and 2 over text. Over text each container keeps its own
    /// spacing and each string is re-escaped the way the JSON builders write
    /// one (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    private static SqlValue Wrap(SqlValue jsonValue, in JsonPath path, SqlType resultType)
    {
        JsonText.RejectTextAccessors(path, jsonValue.Type);
        var isJson = jsonValue.Type is JsonSqlType;
        var strict = path.Mode == JsonPathMode.Strict;
        var nodes = new List<JsonElement>();
        using var doc = JsonText.SelectAdvanced(jsonValue.AsString, path, nodes, jsonValue.Type, out var found, out var partial);
        if (!found || (strict && partial))
            return strict ? throw SimulatedSqlException.JsonStrictPathNotFound(JsonText.StrictMissState(jsonValue.Type)) : SqlValue.Null(resultType);

        var sb = new StringBuilder("[");
        for (var i = 0; i < nodes.Count; i++)
        {
            if (i > 0)
                _ = sb.Append(',');
            if (!isJson && nodes[i].ValueKind == JsonValueKind.String)
                JsonValueRender.AppendJsonString(sb, JsonText.StringValue(nodes[i]), escapeSolidus: true);
            else
                _ = sb.Append(nodes[i].GetRawText());
        }
        var text = sb.Append(']').ToString();
        return isJson ? SqlValue.FromJson(text) : SqlValue.FromString(resultType, text);
    }

    /// <summary>
    /// A path with SQL Server 2025's advanced accessors and no wrapper: one
    /// selected value answers as a plain path's would; several are NULL, or
    /// Msg 13624 under <c>strict</c> (probed 2026-09-27 against SQL Server
    /// 2025). Over text, <c>last</c> and a list are refused outright. Over a
    /// <c>(max)</c> string, though, several are each one's text as the
    /// document wrote it — a string's between its quotes — joined by commas,
    /// NULL where one is a JSON null, and strict's refusal is state 4
    /// (probed 2026-10-20).
    /// </summary>
    private static SqlValue ExtractAdvanced(SqlValue jsonValue, in JsonPath path, SqlType resultType)
    {
        JsonText.RejectTextAccessors(path, jsonValue.Type);
        var isJson = jsonValue.Type is JsonSqlType;
        var strict = path.Mode == JsonPathMode.Strict;
        var nodes = new List<JsonElement>();
        using var doc = JsonText.SelectAdvanced(jsonValue.AsString, path, nodes, jsonValue.Type, out var found, out var partial);
        if (!found || nodes.Count == 0 || (strict && partial))
            return strict ? throw SimulatedSqlException.JsonStrictPathNotFound(JsonText.StrictMissState(jsonValue.Type)) : SqlValue.Null(resultType);
        var maxText = !isJson && SqlType.IsMaxLength(jsonValue.Type);
        if (nodes.Count > 1)
        {
            if (strict)
                throw SimulatedSqlException.JsonObjectOrArrayNotFound(maxText ? (byte)4 : (byte)2);
            if (!maxText || nodes.Exists(static node => node.ValueKind == JsonValueKind.Null))
                return SqlValue.Null(resultType);
            var joined = new StringBuilder();
            for (var i = 0; i < nodes.Count; i++)
            {
                if (i > 0)
                    _ = joined.Append(',');
                var raw = nodes[i].GetRawText();
                _ = nodes[i].ValueKind == JsonValueKind.String ? joined.Append(raw, 1, raw.Length - 2) : joined.Append(raw);
            }
            return SqlValue.FromString(resultType, joined.ToString());
        }
        var subtree = JsonSubtree.Extract(nodes[0], path.Mode, ScalarState(resultType));
        return subtree is null ? SqlValue.Null(resultType)
            : isJson ? SqlValue.FromJson(subtree)
            : SqlValue.FromString(resultType, subtree);
    }

    /// <summary>
    /// Walks <paramref name="path"/> over the parsed document and renders the
    /// matched object / array subtree.
    /// </summary>
    private static SqlValue Extract(SqlValue jsonValue, JsonPath path, SqlType resultType)
    {
        var scan = JsonText.Scan(jsonValue.AsString);
        var result = JsonWalkResult.Exhausted;
        if (scan.Text is not null)
        {
            using var doc = JsonText.Parse(scan.Text);
            result = path.Walk(doc.RootElement, scan, out var match);
            if (result == JsonWalkResult.Resolved)
            {
                var subtree = JsonSubtree.Extract(match, path.Mode, ScalarState(resultType));
                return subtree is null ? SqlValue.Null(resultType)
                    : jsonValue.Type is JsonSqlType ? SqlValue.FromJson(subtree)
                    : SqlValue.FromString(resultType, subtree);
            }
        }

        JsonText.RaiseUnresolved(scan, result, path.Mode, jsonValue.Type);
        return SqlValue.Null(resultType);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var (documentType, _) = JsonText.RequireDocumentAndPath(this.jsonInput, this.pathInput, batch, resolveColumnType, "json_query");
        return this.resultType = ResultType(documentType, batch);
    }

    /// <summary>
    /// <c>json</c> over a <c>json</c> document — the subtree of a canonical
    /// document is itself canonical — <c>nvarchar(max)</c> over a MAX string,
    /// and <c>nvarchar(4000)</c> over any other text, a literal included
    /// (probed 2026-09-26 and 2026-09-28 against SQL Server 2025); either
    /// string is JSON text in the document's collation.
    /// </summary>
    private static SqlType ResultType(SqlType documentType, BatchContext batch) => documentType switch
    {
        JsonSqlType => SqlType.Json,
        VarcharSqlType { length: SqlType.MaxLengthSentinel } or NVarcharSqlType { length: SqlType.MaxLengthSentinel } => JsonText.ResultIn(SqlType.JsonTextMax, documentType, batch),
        _ => JsonText.ResultIn(NVarcharSqlType.Get(BoundedChars, Collation.Baseline, Coercibility.CoercibleDefault, jsonText: true), documentType, batch),
    };

    /// <summary>The bounded result's length, <c>nvarchar(4000)</c>.</summary>
    private const int BoundedChars = 4000;

    /// <summary>
    /// The State of the strict-mode Msg 13624 for a scalar match: 1 over a
    /// MAX document, 2 over any other (probed 2026-10-02 against SQL Server
    /// 2025).
    /// </summary>
    private static byte ScalarState(SqlType resultType) => resultType is NVarcharSqlType { length: SqlType.MaxLengthSentinel } ? (byte)1 : (byte)2;

    internal override string DebugDisplay() => this.pathInput is null
        ? $"JSON_QUERY({this.jsonInput.DebugDisplay()}{(this.ArrayWrapper ? " WITH ARRAY WRAPPER" : "")})"
        : $"JSON_QUERY({this.jsonInput.DebugDisplay()}, {this.pathInput.DebugDisplay()}{(this.ArrayWrapper ? " WITH ARRAY WRAPPER" : "")})";

    internal override void Describe(NodeShape shape) => shape.Local(this.ArrayWrapper).Child(this.jsonInput).Child(this.pathInput);
}
