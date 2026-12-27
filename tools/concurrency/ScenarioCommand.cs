using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;

namespace ConcurrencyRunner;

/// <summary>
/// The <c>scenarios</c> mode: every scenario runs on the simulator and is
/// compared with what a real server answered, which <c>--capture</c> writes
/// beside the scenario file. Exits 1 when some scenario differs that isn't
/// known to, or no longer does.
/// </summary>
internal static class ScenarioCommand
{
    private const int Workers = 6;

    public static async Task<int> Run(string[] args)
    {
        var capture = args.Contains("--capture");
        var showAll = args.Contains("--all");
        var only = args.SkipWhile(static arg => arg != "--only").Skip(1).FirstOrDefault();
        var files = args.Where(static arg => arg.EndsWith(".txt", StringComparison.Ordinal)).DefaultIfEmpty().SelectMany(static file => file is null
            ? Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "../../../scenarios"), "*.txt").Order()
            : (IEnumerable<string>)[file]).Select(Path.GetFullPath).ToList();
        var unexpected = 0;
        foreach (var file in files)
        {
            var scenarios = ScenarioFile.Read(file).Where(scenario => only is null || Regex.IsMatch(scenario.Name, only)).ToList();
            var answers = new Answers(Path.ChangeExtension(file, ".real"));
            if (capture)
            {
                var asked = await PlayAll(scenarios, ReferenceServer());
                foreach (var (scenario, transcript) in scenarios.Zip(asked))
                    answers.Set(scenario, transcript);
                answers.Save(ScenarioFile.Read(file));
                Console.WriteLine($"{Path.GetFileName(file)}: {scenarios.Count} answers captured");
            }
            await using var listener = await new Simulation { EnableClr = true }.ListenLocalAsync(0);
            var played = await PlayAll(scenarios, $"Server=127.0.0.1,{listener.Port};User ID=sa;Password=x;TrustServerCertificate=True;Pooling=False");
            var (same, known) = (0, 0);
            foreach (var (scenario, simulated) in scenarios.Zip(played))
            {
                var real = answers.Get(scenario);
                var agrees = real is not null && real.SequenceEqual(simulated);
                same += agrees ? 1 : 0;
                known += real is not null && !agrees && scenario.Known is not null ? 1 : 0;
                var verdict = (real, agrees, scenario.Known) switch
                {
                    (null, _, _) => "NOT CAPTURED",
                    (_, true, null) => null,
                    (_, true, _) => "NOW AGREES, but is marked known",
                    (_, false, null) => "DIFFERS",
                    _ => null,
                };
                unexpected += verdict is null ? 0 : 1;
                if (verdict is not null || showAll)
                    Show(scenario, verdict ?? (agrees ? "same" : $"known: {scenario.Known}"), simulated, real ?? []);
            }
            Console.WriteLine($"{Path.GetFileName(file)}: {scenarios.Count} scenarios, {same} the same, {known} known to differ, {scenarios.Count - same - known} unexpected");
        }
        return unexpected == 0 ? 0 : 1;
    }

    private static string ReferenceServer() => new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("SLT_SERVER")
        ?? throw new InvalidOperationException("Set SLT_SERVER to the reference server's connection string (see README.md)."))
    {
        Pooling = false,
        InitialCatalog = "",
    }.ConnectionString;

    // Each worker keeps one database for all its scenarios: a create and a
    // drop write some 16 MB on a real server.
    private static async Task<List<string>[]> PlayAll(List<Scenario> scenarios, string server)
    {
        var transcripts = new List<string>[scenarios.Count];
        var next = -1;
        await Task.WhenAll(Enumerable.Range(0, Workers).Select(async worker =>
        {
            for (int at; (at = Interlocked.Increment(ref next)) < scenarios.Count;)
            {
                await using var run = new ScenarioRun(server, $"zz_concurrency_{worker}");
                transcripts[at] = await run.Play(scenarios[at]);
            }
        }));
        return transcripts;
    }

    private static void Show(Scenario scenario, string verdict, List<string> simulated, List<string> real)
    {
        Console.WriteLine($"## {scenario.Name}: {verdict}");
        for (var i = 0; i < Math.Max(simulated.Count, real.Count); i++)
        {
            var (ours, theirs) = (simulated.ElementAtOrDefault(i), real.ElementAtOrDefault(i));
            if (ours == theirs)
                Console.WriteLine($"    {ours}");
            else
                Console.WriteLine($"  simulator {ours}\n  real      {theirs}");
        }
    }

    /// <summary>A file of captured transcripts, each under its scenario's name and fingerprint.</summary>
    private sealed class Answers
    {
        private readonly string path;
        private readonly Dictionary<string, List<string>> transcripts = [];

        public Answers(string path)
        {
            this.path = path;
            if (!File.Exists(path))
                return;
            List<string>? current = null;
            foreach (var line in File.ReadLines(path))
            {
                if (line.StartsWith("## ", StringComparison.Ordinal))
                    this.transcripts[line[3..]] = current = [];
                else if (line.Length != 0)
                    current!.Add(line);
            }
        }

        public List<string>? Get(Scenario scenario) => this.transcripts.GetValueOrDefault(Key(scenario));

        public void Set(Scenario scenario, List<string> transcript) => this.transcripts[Key(scenario)] = transcript;

        /// <summary>Writes the answers of <paramref name="scenarios"/>, in their order, dropping any other's.</summary>
        public void Save(List<Scenario> scenarios) => File.WriteAllText(this.path, string.Concat(
            scenarios.Where(scenario => this.Get(scenario) is not null).Select(scenario => $"## {Key(scenario)}\n{string.Join('\n', this.Get(scenario)!)}\n\n")));

        private static string Key(Scenario scenario) => $"{scenario.Name} #{scenario.Fingerprint}";
    }
}
