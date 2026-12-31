using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;

namespace PerfRunner;

/// <summary>
/// Times queries of the shapes EF Core sends against one build of the
/// simulator, or two of them in turn, each in processes of its own.
/// </summary>
internal static class Program
{
    private const string Usage = "usage: perf <SqlServerSimulator.dll> [<another>] [--only <regex>] [--workers 1,8] [--seconds 0.5] [--rounds 3] | perf --list";

    private static int Main(string[] args)
    {
        // What the dll prints goes to a pipe or a file as readily as to a
        // terminal, and its numbers read the same everywhere.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args is ["--child", ..])
            return Child(Path.GetFullPath(args[1]), args[2].Split(','), [.. args[3].Split(',').Select(int.Parse)], double.Parse(args[4]));
        if (args is ["--list"])
        {
            foreach (var one in Cases.All)
                Console.WriteLine($"{one.Name,-12} {one.What}");
            return 0;
        }

        var dlls = new List<string>();
        var (only, workers, seconds, rounds) = (new Regex(""), "1,8", 0.5, 3);
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--only" when i + 1 < args.Length: only = new Regex(args[++i]); break;
                case "--workers" when i + 1 < args.Length: workers = args[++i]; break;
                case "--seconds" when i + 1 < args.Length: seconds = double.Parse(args[++i]); break;
                case "--rounds" when i + 1 < args.Length: rounds = int.Parse(args[++i]); break;
                case var path when File.Exists(path) && path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase): dlls.Add(Path.GetFullPath(path)); break;
                default: Console.Error.WriteLine($"{args[i]}?\n{Usage}"); return 2;
            }
        }
        var names = Cases.All.Select(static one => one.Name).Where(name => only.IsMatch(name)).ToList();
        if (dlls.Count is not (1 or 2) || names.Count == 0)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        // The builds take turns, so that a change in what else the machine is
        // doing falls on both, and the best round of each counts.
        var best = new Dictionary<(int Build, string Case, int Workers), Result>();
        for (var round = 0; round < rounds; round++)
        {
            for (var build = 0; build < dlls.Count; build++)
            {
                if (!Measure(dlls[build], build, names, workers, seconds, best))
                    return 1;
            }
        }
        Report(best, names, workers, dlls);
        return 0;
    }

    private readonly record struct Result(double Micros, double Kilobytes);

    private static bool Measure(string dll, int build, List<string> names, string workers, double seconds, Dictionary<(int, string, int), Result> best)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(start.FileName) is "dotnet")
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach (var argument in (ReadOnlySpan<string>)["--child", dll, string.Join(',', names), workers, seconds.ToString()])
            start.ArgumentList.Add(argument);
        using var child = Process.Start(start)!;
        while (child.StandardOutput.ReadLine() is { } line)
        {
            var part = line.Split('\t');
            var key = (build, part[0], int.Parse(part[1]));
            var result = new Result(double.Parse(part[2]), double.Parse(part[3]));
            if (!best.TryGetValue(key, out var earlier) || result.Micros < earlier.Micros)
                best[key] = result;
        }
        child.WaitForExit();
        if (child.ExitCode != 0)
            Console.Error.WriteLine($"{dll} stopped with exit code {child.ExitCode}");
        return child.ExitCode == 0;
    }

    private static void Report(Dictionary<(int Build, string Case, int Workers), Result> best, List<string> names, string workers, List<string> dlls)
    {
        for (var build = 0; build < dlls.Count; build++)
            Console.WriteLine($"{(char)('A' + build)} = {dlls[build]}");
        Console.WriteLine();
        Console.WriteLine(dlls.Count == 1
            ? $"{"",-12} {"workers",7} {"µs",9} {"KB",8}   per statement of each worker"
            : $"{"",-12} {"workers",7} {"A µs",9} {"B µs",9} {"B/A",6} {"A KB",8} {"B KB",8} {"B/A",6}   per statement of each worker");
        foreach (var name in names)
        {
            foreach (var count in workers.Split(',').Select(int.Parse))
            {
                var a = best[(0, name, count)];
                Console.WriteLine(dlls.Count == 1
                    ? $"{name,-12} {count,7} {a.Micros,9:F1} {a.Kilobytes,8:F1}"
                    : best[(1, name, count)] is var b
                        ? $"{name,-12} {count,7} {a.Micros,9:F1} {b.Micros,9:F1} {b.Micros / a.Micros,6:F2} {a.Kilobytes,8:F1} {b.Kilobytes,8:F1} {b.Kilobytes / a.Kilobytes,6:F2}"
                        : "");
            }
        }
    }

    /// <summary>Runs the cases against <paramref name="dll"/>, a line for each and each number of workers.</summary>
    private static int Child(string dll, string[] names, int[] workerCounts, double seconds)
    {
        var simulation = AssemblyLoadContext.Default.LoadFromAssemblyPath(dll).GetType("SqlServerSimulator.Simulation")!;
        var connect = simulation.GetMethod("CreateDbConnection", [])!;
        Func<DbConnection> Fresh()
        {
            var one = Activator.CreateInstance(simulation)!;
            return () => (DbConnection)connect.Invoke(one, null)!;
        }

        var shared = Fresh();
        Cases.Fill(shared);
        var cases = Cases.All.Where(one => names.Contains(one.Name)).ToList();
        foreach (var one in cases)
            _ = Run(one, new Session(shared, Fresh, 0), Stopwatch.GetTimestamp() + Stopwatch.Frequency);
        foreach (var one in cases)
        {
            foreach (var workers in workerCounts)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                var allocated = GC.GetTotalAllocatedBytes(precise: true);
                var began = Stopwatch.GetTimestamp();
                var deadline = began + (long)(seconds * Stopwatch.Frequency);
                var statements = new long[workers];
                // The first works on this thread, the one a sampler watches.
                var threads = Enumerable.Range(1, workers - 1).Select(worker => new Thread(() => statements[worker] = Run(one, new Session(shared, Fresh, worker + 1), deadline))).ToList();
                threads.ForEach(static thread => thread.Start());
                statements[0] = Run(one, new Session(shared, Fresh, 1), deadline);
                threads.ForEach(static thread => thread.Join());
                var micros = Stopwatch.GetElapsedTime(began).TotalMicroseconds * workers;
                allocated = GC.GetTotalAllocatedBytes(precise: true) - allocated;
                Console.WriteLine($"{one.Name}\t{workers}\t{micros / statements.Sum()}\t{allocated / 1024.0 / statements.Sum()}");
            }
        }
        return 0;
    }

    private static long Run(Case one, Session session, long deadline)
    {
        var statements = 0L;
        while (Stopwatch.GetTimestamp() < deadline)
            statements += one.Play(session);
        return statements;
    }
}
