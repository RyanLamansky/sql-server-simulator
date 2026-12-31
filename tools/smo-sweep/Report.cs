using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmoSweep;

// One row of the structured sweep report. Outcome kinds:
//   ok           - Property.Value read successfully (Value carries the truncated result)
//   engine_error - a Microsoft.Data.SqlClient.SqlException surfaced (the SQL surface the
//                  simulator is missing; the fix backlog)
//   smo_default  - a non-SQL SMO exception (property not retrievable / unknown); on the
//                  simulator side this is the "unmodeled-but-not-erroring" candidate set
//   script_error - IScriptable.Script() threw
sealed record Outcome(
    string ObjectType,
    string ObjectName,
    string Member,
    string OutcomeKind,
    string? Detail,
    string? Value);

static class Report
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void Write(string path, IReadOnlyList<Outcome> outcomes)
    {
        var sorted = outcomes
            .OrderBy(o => o.ObjectType, StringComparer.Ordinal)
            .ThenBy(o => o.ObjectName, StringComparer.Ordinal)
            .ThenBy(o => o.Member, StringComparer.Ordinal)
            .ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(sorted, Json));
    }

    public static List<Outcome> Read(string path) =>
        JsonSerializer.Deserialize<List<Outcome>>(File.ReadAllText(path), Json)
        ?? throw new InvalidOperationException($"empty report: {path}");

    // Truncate a stringified value / detail to a diff-friendly length.
    public static string? Trunc(string? s, int max = 200)
    {
        if (s is null) return null;
        s = s.Replace("\r", " ").Replace("\n", " ");
        return s.Length <= max ? s : s[..max] + "…";
    }
}
