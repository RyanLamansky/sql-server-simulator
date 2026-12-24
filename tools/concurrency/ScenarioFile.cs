using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ConcurrencyRunner;

/// <summary>One scripted interleaving: its steps, and why it is known to differ from real when it is.</summary>
internal sealed record Scenario(string Name, IReadOnlyList<string> Steps, string? Known)
{
    /// <summary>Ties a captured answer to the steps it answers, so an edited scenario asks for a new one.</summary>
    public string Fingerprint { get; } =
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', Steps))))[..8].ToLowerInvariant();
}

/// <summary>
/// Reads a scenario file (README.md describes the format). A heading with
/// holes, <c>## {write} / {end}</c>, stands for one scenario per combination
/// of the options its holes name, each written <c>@write: name = text</c>.
/// </summary>
internal static partial class ScenarioFile
{
    public static List<Scenario> Read(string path)
    {
        var options = new Dictionary<string, List<(string Name, string Text)>>();
        var templates = new List<(string Name, List<string> Steps, string? Known)>();
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("--", StringComparison.Ordinal))
                continue;
            if (line.StartsWith("## ", StringComparison.Ordinal))
                templates.Add((line[3..], [], null));
            else if (OptionPattern.Match(line) is { Success: true } option)
                AddOption(option.Groups[1].Value, option.Groups[2].Value, option.Groups[3].Value);
            else if (line.StartsWith("known: ", StringComparison.Ordinal))
                templates[^1] = templates[^1] with { Known = line[7..] };
            else
                templates[^1].Steps.Add(line);
        }
        return [.. templates.SelectMany(template => Expand(template.Name, template.Steps, template.Known, options))];

        void AddOption(string hole, string name, string text)
        {
            if (!options.TryGetValue(hole, out var named))
                options[hole] = named = [];
            named.Add((name, text));
        }
    }

    private static IEnumerable<Scenario> Expand(string name, List<string> steps, string? known, Dictionary<string, List<(string Name, string Text)>> options)
    {
        if (HolePattern.Match(name) is not { Success: true } match)
            return [new Scenario(name, steps, known)];
        var hole = match.Value;
        return options[match.Groups[1].Value].SelectMany(option => Expand(
            name.Replace(hole, option.Name),
            steps.ConvertAll(step => step.Replace(hole, option.Text)),
            known,
            options));
    }

    [GeneratedRegex(@"^@(\w+): (.+?) =\s*(.*)$")]
    private static partial Regex OptionPattern { get; }

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex HolePattern { get; }
}
