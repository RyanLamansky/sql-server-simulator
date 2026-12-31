using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SmoSweep;

sealed record DiffRow(
    string ObjectType,
    string ObjectName,
    string Member,
    string Class,            // value_match | value_diff | outcome_diff | only_in_sim | only_in_live
    string? SimOutcome,
    string? LiveOutcome,
    string? SimValue,
    string? LiveValue,
    string? SimDetail,
    string? LiveDetail);

static partial class Differ
{
    public static void Run(string simPath, string livePath, string outDir)
    {
        var sim = Report.Read(simPath);
        var live = Report.Read(livePath);

        static string Key(Outcome o) => $"{o.ObjectType}\u0001{o.ObjectName}\u0001{o.Member}";
        var simMap = sim.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        var liveMap = live.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());

        var rows = new List<DiffRow>();
        foreach (var key in simMap.Keys.Union(liveMap.Keys))
        {
            simMap.TryGetValue(key, out var s);
            liveMap.TryGetValue(key, out var l);
            var refO = s ?? l!;

            string cls;
            if (s is null) cls = "only_in_live";
            else if (l is null) cls = "only_in_sim";
            else if (s.OutcomeKind != l.OutcomeKind) cls = "outcome_diff";
            else if (s.OutcomeKind == "ok" && !string.Equals(s.Value, l.Value, StringComparison.Ordinal)) cls = "value_diff";
            else cls = "value_match";

            rows.Add(new DiffRow(
                refO.ObjectType, refO.ObjectName, refO.Member, cls,
                s?.OutcomeKind, l?.OutcomeKind, s?.Value, l?.Value, s?.Detail, l?.Detail));
        }

        rows = rows
            .OrderBy(r => r.ObjectType, StringComparer.Ordinal)
            .ThenBy(r => r.ObjectName, StringComparer.Ordinal)
            .ThenBy(r => r.Member, StringComparer.Ordinal)
            .ToList();

        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, "diff.json"),
            JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true }));

        WriteTriage(Path.Combine(outDir, "triage.md"), rows, sim);
        PrintSummary(rows, sim);
    }

    static void WriteTriage(string path, List<DiffRow> rows, List<Outcome> sim)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# SMO API sweep — triage");
        sb.AppendLine();
        sb.AppendLine($"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC. What SMO reads of the simulator beside what it reads of a real server.");
        sb.AppendLine();

        // Overall class counts.
        sb.AppendLine("## Diff class totals");
        sb.AppendLine();
        sb.AppendLine("| class | count |");
        sb.AppendLine("|---|---|");
        foreach (var g in rows.GroupBy(r => r.Class).OrderByDescending(g => g.Count()))
            sb.AppendLine($"| {g.Key} | {g.Count()} |");
        sb.AppendLine();

        // Per-objectType per-class matrix.
        sb.AppendLine("## Class counts per objectType");
        sb.AppendLine();
        sb.AppendLine("| objectType | match | value_diff | outcome_diff | only_sim | only_live |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (var g in rows.GroupBy(r => r.ObjectType).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            int C(string c) => g.Count(r => r.Class == c);
            sb.AppendLine($"| {g.Key} | {C("value_match")} | {C("value_diff")} | {C("outcome_diff")} | {C("only_in_sim")} | {C("only_in_live")} |");
        }
        sb.AppendLine();

        // Triage categories: (a) simulator bug, (b) unbuilt feature degrading
        // worse than real, (c) environmental, (d) documented divergence.
        sb.AppendLine("## Triage categories (non-matching rows)");
        sb.AppendLine();
        sb.AppendLine("| category | count |");
        sb.AppendLine("|---|---|");
        var categorized = rows.Where(r => r.Class != "value_match").Select(r => (Row: r, Category: Categorize(r))).ToList();
        foreach (var g in categorized.GroupBy(x => x.Category).OrderBy(g => g.Key, StringComparer.Ordinal))
            sb.AppendLine($"| {g.Key} | {g.Count()} |");
        sb.AppendLine();
        sb.AppendLine("| category | objectType | member / reason | count |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var g in categorized.Where(x => !x.Category.StartsWith("c", StringComparison.Ordinal))
            .GroupBy(x => (x.Category, x.Row.ObjectType, Reason: Reason(x.Row)))
            .OrderBy(g => g.Key.Category, StringComparer.Ordinal).ThenByDescending(g => g.Count()))
            sb.AppendLine($"| {g.Key.Category} | {g.Key.ObjectType} | {Escape(g.Key.Reason)} | {g.Count()} |");
        sb.AppendLine();

        // Top engine_error groups from the sim report (the fix backlog), deduped by
        // normalized SQL error text.
        sb.AppendLine("## Top engine_error groups (sim side — the fix queue)");
        sb.AppendLine();
        var groups = EngineErrorGroups(sim);
        if (groups.Count == 0)
            sb.AppendLine("_None._");
        else
        {
            sb.AppendLine("| count | normalized error | example member |");
            sb.AppendLine("|---|---|---|");
            foreach (var g in groups.Take(15))
                sb.AppendLine($"| {g.Count} | {Escape(g.Normalized)} | {Escape(g.Example)} |");
        }
        sb.AppendLine();

        // outcome_diff where live=ok, sim=engine_error/smo_default — the actionable set.
        sb.AppendLine("## Actionable outcome_diffs (live ok, sim not)");
        sb.AppendLine();
        var actionable = rows
            .Where(r => r.Class == "outcome_diff" && r.LiveOutcome == "ok" && r.SimOutcome != "ok")
            .GroupBy(r => r.SimOutcome)
            .OrderByDescending(g => g.Count());
        foreach (var g in actionable)
            sb.AppendLine($"- live ok vs sim **{g.Key}**: {g.Count()}");
        sb.AppendLine();

        File.WriteAllText(path, sb.ToString());
    }

    public static List<(int Count, string Normalized, string Example)> EngineErrorGroups(List<Outcome> report)
    {
        return report
            .Where(o => o.OutcomeKind == "engine_error")
            .GroupBy(o => Normalize(o.Detail ?? ""))
            .Select(g => (Count: g.Count(), Normalized: g.Key, Example: $"{g.First().ObjectType}:{g.First().Member}"))
            .OrderByDescending(x => x.Count)
            .ToList();
    }

    // Collapse quoted names and numbers so "Invalid object name 'sys.a'" and
    // "'sys.b'" cluster into one group.
    static string Normalize(string s)
    {
        s = QuotedRegex().Replace(s, "'?'");
        s = BracketRegex().Replace(s, "[?]");
        s = DigitRegex().Replace(s, "#");
        return s.Trim();
    }

    static string Escape(string s) => s.Replace("|", "\\|");

    static readonly HashSet<string> EnvironmentalMembers = new(StringComparer.Ordinal)
    {
        "CreateDate", "DateLastModified", "ID", "LastUpdated", "DatabaseGuid", "RecoveryForkGuid", "ServiceBrokerGuid",
        "FileName", "Size", "SpaceUsed", "DataSpaceUsage", "IndexSpaceUsage", "SpaceAvailable", "AvailableSpace", "UsedSpace",
        "BytesReadFromDisk", "BytesWrittenToDisk", "NumberOfDiskReads", "NumberOfDiskWrites", "VolumeFreeSpace", "NetName",
        "ComputerNamePhysicalNetBIOS", "FullyQualifiedNetName", "PhysicalMemoryUsageInKB", "ActiveConnections",
        "LastGoodCheckDbTime", "DataSpaceUsed", "IndexSpaceUsed", "HistoryTableID", "DateCreated", "DateModified",
        "LogReuseWaitStatus",
    };

    static bool IsShipped(string name) =>
        name.StartsWith("sys.", StringComparison.OrdinalIgnoreCase) || name.StartsWith("INFORMATION_SCHEMA.", StringComparison.OrdinalIgnoreCase);

    // What is known to differ, and why; anything else lands in (a), to be looked at.
    static string Categorize(DiffRow r)
    {
        if (r.Class == "only_in_live" && r.ObjectType is "StoredProcedure" or "View" or "UserDefinedFunction" && IsShipped(r.ObjectName))
            return "b: unmodeled system objects";
        if (r.Class is "only_in_live" or "only_in_sim")
            return "c: environment (other databases / logins / auto stats / file names)";
        if (r.ObjectType == "ServerConfiguration")
            return "c: environment (instance configuration)";
        if (EnvironmentalMembers.Contains(r.Member) && !(r.Class == "outcome_diff" && r.SimOutcome != "ok"))
            return "c: environment (ids, dates, sizes, names, counters)";
        if (r.Member == "Stream" && r.ObjectType == "Statistic")
            return "b: DBCC SHOW_STATISTICS WITH STATS_STREAM";
        if (r.Member is "DataSpaceUsage" or "IndexSpaceUsage" or "SpaceAvailable")
            return "b: no system base tables in sys.partitions";
        if (r.Member == "IsEncrypted" && IsShipped(r.ObjectName))
            return "d: shipped module text not carried";
        if (r.Member == "IsVarDecimalStorageFormatEnabled")
            return "d: vardecimal procedure deliberately absent";
        if (r.Member == "IsMailHost")
            return "b: Service Broker services";
        if (r.Member == "ProcessorUsage")
            return "c: environment (instance configuration)";
        return "a: unexplained";
    }

    static string Reason(DiffRow r) => r.Class == "outcome_diff"
        ? $"{r.Member} ({r.SimOutcome} vs {r.LiveOutcome})"
        : r.Class == "value_diff" ? r.Member : r.Class;

    static void PrintSummary(List<DiffRow> rows, List<Outcome> sim)
    {
        Console.WriteLine();
        Console.WriteLine("=== DIFF SUMMARY ===");
        foreach (var g in rows.GroupBy(r => r.Class).OrderByDescending(g => g.Count()))
            Console.WriteLine($"  {g.Key,-14} {g.Count()}");
        Console.WriteLine();
        Console.WriteLine("Top sim engine_error groups:");
        foreach (var g in EngineErrorGroups(sim).Take(10))
            Console.WriteLine($"  {g.Count,4}  {g.Normalized}");
    }

    [GeneratedRegex("'[^']*'")]
    private static partial Regex QuotedRegex();
    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex BracketRegex();
    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitRegex();
}
