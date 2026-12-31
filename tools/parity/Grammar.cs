using System.Collections.Concurrent;
using System.Data;
using System.Text;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;

namespace ParityRunner;

/// <summary>
/// The <c>grammar</c> mode: every sequence of up to so many words of a
/// vocabulary, each compiled in a branch never taken, or as a module created
/// and rolled back, is accepted or refused by the simulator as a real server
/// did. Nearly all are refused, so <c>--capture</c> keeps the ones accepted.
/// Exits 1 when a sequence differs that isn't known to.
/// </summary>
internal static class Grammar
{
    private const string Setup = "create table t (a int, b int)";

    /// <summary>What a vocabulary file holds: how its sentences begin, how many words they have by default and the words.</summary>
    private sealed class Vocabulary(string path)
    {
        public readonly string Name = Path.GetFileNameWithoutExtension(path);
        public readonly string Accepted = Path.ChangeExtension(path, ".accepted");
        public readonly string Known = Path.ChangeExtension(path, ".known");
        private readonly string[] lines = File.ReadAllLines(path);

        public string Start => this.lines[0].Length > 6 ? this.lines[0]["begin ".Length..] : "";
        public int Length => int.Parse(this.lines[1]["words ".Length..]);

        /// <summary>Whether each sentence is a module's whole definition, which stands in no branch.</summary>
        public bool IsModule => this.lines[2] == "module";
        public string[] Words => [.. this.lines.Skip(3).Where(static line => line.Length != 0)];
    }

    public static int Run(string[] args)
    {
        var (capture, accept) = (args.Contains("--capture"), args.Contains("--accept"));
        var words = args.SkipWhile(static arg => arg != "--words").Skip(1).Select(int.Parse).FirstOrDefault();
        var chosen = args.TakeWhile(static arg => !arg.StartsWith("--", StringComparison.Ordinal)).ToHashSet();
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../grammar"));
        var unexpected = 0;
        if (chosen.FirstOrDefault(name => !File.Exists(Path.Combine(folder, name + ".words"))) is { } missing)
        {
            Console.Error.WriteLine($"No vocabulary {missing}: {string.Join(' ', Directory.GetFiles(folder, "*.words").Select(Path.GetFileNameWithoutExtension).Order())}");
            return 2;
        }
        foreach (var path in Directory.GetFiles(folder, "*.words").Order())
        {
            var vocabulary = new Vocabulary(path);
            if (chosen.Count != 0 && !chosen.Contains(vocabulary.Name))
                continue;
            var length = words == 0 ? vocabulary.Length : Math.Min(words, vocabulary.Length);
            var sentences = Sentences(vocabulary, length);
            if ((capture || accept) && words != 0)
                throw new InvalidOperationException("Capture and accept a vocabulary at its own length.");
            if (capture)
            {
                File.WriteAllLines(vocabulary.Accepted, Ask(sentences, vocabulary.IsModule, simulated: false).Order(StringComparer.Ordinal));
            }
            if (!File.Exists(vocabulary.Accepted))
            {
                Console.WriteLine($"{vocabulary.Name}: NOT CAPTURED");
                unexpected++;
                continue;
            }
            var real = File.ReadLines(vocabulary.Accepted).ToHashSet();
            var known = File.Exists(vocabulary.Known) ? File.ReadLines(vocabulary.Known).ToHashSet() : [];
            var ours = Ask(sentences, vocabulary.IsModule, simulated: true).ToHashSet();
            if (accept)
            {
                known = sentences.FindAll(sentence => real.Contains(sentence) != ours.Contains(sentence)).ToHashSet();
                if (known.Count == 0)
                    File.Delete(vocabulary.Known);
                else
                    File.WriteAllLines(vocabulary.Known, known.Order(StringComparer.Ordinal));
            }
            var (accepted, differing, asExpected) = (0, 0, 0);
            foreach (var sentence in sentences)
            {
                var isKnown = known.Contains(sentence);
                accepted += real.Contains(sentence) ? 1 : 0;
                if (real.Contains(sentence) != ours.Contains(sentence))
                {
                    asExpected += isKnown ? 1 : 0;
                    if (!isKnown && ++differing <= 20)
                        Console.WriteLine($"{vocabulary.Name}: {(ours.Contains(sentence) ? "accepted here alone" : "refused here alone")}: {sentence}");
                }
                else if (isKnown)
                {
                    differing++;
                    Console.WriteLine($"{vocabulary.Name}: NOW AGREES, but is marked known: {sentence}");
                }
            }
            unexpected += differing;
            Console.WriteLine($"{vocabulary.Name}: {sentences.Count} sentences of up to {length} words, {accepted} accepted by real, {asExpected} known to differ, {differing} unexpected");
        }
        return unexpected == 0 ? 0 : 1;
    }

    private static List<string> Sentences(Vocabulary vocabulary, int length)
    {
        List<string> sentences = [vocabulary.Start], last = [vocabulary.Start];
        for (var i = 0; i < length; i++)
        {
            last = [.. from start in last from word in vocabulary.Words select start.Length == 0 ? word : $"{start} {word}"];
            sentences.AddRange(last);
        }
        return sentences;
    }

    /// <summary>The <paramref name="sentences"/> a server takes.</summary>
    private static List<string> Ask(List<string> sentences, bool isModule, bool simulated)
    {
        foreach (var word in simulated ? [] : sentences)
        {
            if (Reference.Forbidden(word) is { } found)
                throw new InvalidOperationException($"'{word}' holds '{found}', which isn't sent to a reference server.");
        }
        var accepted = new ConcurrentBag<string>();
        var workers = simulated ? Math.Max(1, Environment.ProcessorCount / 2) : 3;
        var next = -1;
        const int Share = 500;
        var threads = Enumerable.Range(0, workers).Select(worker => new Thread(() =>
        {
            using IDbConnection connection = simulated ? new Simulation().CreateDbConnection() : new SqlConnection(Reference.Server());
            connection.Open();
            var database = $"zz_parity_g{worker}";
            Do("set nocount on");
            if (!simulated)
                Do($"if db_id('{database}') is not null drop database {database}; create database {database}");
            if (!simulated)
                connection.ChangeDatabase(database);
            Do(Setup);
            for (int from; (from = Interlocked.Increment(ref next) * Share) < sentences.Count;)
            {
                for (var i = from; i < Math.Min(from + Share, sentences.Count); i++)
                {
                    if (Takes(sentences[i]))
                        accepted.Add(sentences[i]);
                }
            }
            if (!simulated)
            {
                connection.ChangeDatabase("tempdb");
                Do($"drop database {database}");
            }

            bool Takes(string sentence)
            {
                try
                {
                    if (isModule)
                        Do("begin tran");
                    Do(isModule ? sentence : $"if 1 = 0 begin {sentence} end");
                    return true;
                }
                catch (Exception refused) when (refused is SqlException or SimulatedSqlException or NotSupportedException)
                {
                    return false;
                }
                finally
                {
                    if (isModule)
                        Do("if @@trancount > 0 rollback");
                }
            }

            void Do(string sql)
            {
                using var command = connection.CreateCommand();
                command.CommandText = sql;
                _ = command.ExecuteNonQuery();
            }
        }, 16 << 20)).ToList();
        threads.ForEach(static thread => thread.Start());
        threads.ForEach(static thread => thread.Join());
        return [.. accepted];
    }
}
