using System.Text.Json;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>JSON_PATH_EXISTS(json, path)</c>: returns <c>1</c> when the path
/// resolves to an existing value in the JSON document, <c>0</c> otherwise.
/// NULL on either input returns NULL. It never raises: a document that isn't
/// JSON text is 0 rather than the Msg 13609 its siblings raise, and a
/// <c>strict</c> path that misses is 0 rather than Msg 13608. Result type is
/// <see cref="SqlType.Int32"/> — real types the answer <c>int</c>, not
/// <c>bit</c>, so a client reads <c>1</c> / <c>0</c> the way it does from the
/// sibling <c>ISJSON</c>.
/// </summary>
internal sealed class JsonPathExists : Expression
{
    private readonly Expression jsonInput;
    private readonly Expression pathInput;

    private JsonPath.ParsedPath? parsedPath;

    public JsonPathExists(ParserContext context)
    {
        this.jsonInput = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.pathInput = Parse(context.MoveNextRequiredReturnSelf());
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var jv = this.jsonInput.Run(runtime);
        var pv = JsonText.RequirePathValue(this.pathInput.Run(runtime), "JSON_PATH_EXISTS");
        if (jv.IsNull)
            return SqlValue.Null(SqlType.Int32);
        var path = JsonPath.Parse(pv.AsString, ref this.parsedPath);
        JsonText.RejectTextAccessors(path, jv.Type);

        // JSON_PATH_EXISTS is the one member of the family that never raises:
        // a document the scan objects to is 0, and so is a strict-mode miss
        // that would be Msg 13608 anywhere else. Like JSON_MODIFY it answers
        // for the whole document, so trailing text counts against it even when
        // the path itself would have resolved.
        var scan = JsonText.Scan(jv.AsString);
        if (scan.HasError)
            return scan.TooDeep ? throw scan.Error() : SqlValue.FromInt32(0);

        using var doc = JsonText.Parse(scan.Text!);
        if (!path.IsAdvanced)
            return SqlValue.FromInt32(path.Walk(doc.RootElement, scan, out _) == JsonWalkResult.Resolved ? 1 : 0);

        // An advanced path exists where it selects at all — over json a
        // wildcard on an empty array included, a range reaching past the end
        // not excluded — and a strict one over json only where it misses
        // nowhere (probed 2026-09-27, 2026-12-30 and 2026-12-31 against SQL
        // Server 2025).
        var isJson = jv.Type is JsonSqlType;
        var nodes = new List<JsonElement>();
        var found = path.Select(doc.RootElement, nodes, overText: !isJson, out var partial) && (nodes.Count != 0 || isJson);
        return SqlValue.FromInt32(found && !(isJson && partial && path.Mode == JsonPathMode.Strict) ? 1 : 0);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = JsonText.RequireDocumentAndPath(this.jsonInput, this.pathInput, batch, resolveColumnType, "json_path_exists");
        return SqlType.Int32;
    }

    internal override string DebugDisplay() => $"JSON_PATH_EXISTS({this.jsonInput.DebugDisplay()}, {this.pathInput.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.jsonInput).Child(this.pathInput);
}
