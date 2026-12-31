using System.Data;
using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;

namespace ParityRunner;

/// <summary>
/// The <c>transcripts</c> mode: each case, a script of batches, runs on the
/// simulator in a database of its own, and what each batch gives is compared
/// with what a real server gave, which <c>--capture</c> writes beside the
/// script. Exits 1 when a batch differs that isn't known to, or no longer does.
/// </summary>
internal static partial class Transcripts
{
    private const int Workers = 6;

    // An answer longer than this is kept as its beginning and a digest.
    private const int Kept = 400;

    /// <summary>What stands for an answer that two captures gave differently: a time, a new id, a random order.</summary>
    private const string Varies = "~";

    private sealed class Case(string name, List<string> batches)
    {
        public readonly string Name = name;
        public readonly List<string> Batches = batches;
        public readonly string Digest = Sha(string.Join('\n', batches));
    }

    public static int Run(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        var (capture, accept, show) = (args.Contains("--capture"), args.Contains("--accept"), args.Contains("--show"));
        var only = args.SkipWhile(static arg => arg != "--only").Skip(1).FirstOrDefault();
        var topics = args.TakeWhile(static arg => !arg.StartsWith("--", StringComparison.Ordinal)).ToHashSet();
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../transcripts"));
        var unexpected = 0;
        if (topics.FirstOrDefault(topic => !File.Exists(Path.Combine(folder, topic + ".sql"))) is { } missing)
        {
            Console.Error.WriteLine($"No topic {missing}: {string.Join(' ', Directory.GetFiles(folder, "*.sql").Select(Path.GetFileNameWithoutExtension).Order())}");
            return 2;
        }
        var chosen = 0;
        var repeated = args.Contains("--again") ? new List<Case>() : null;
        foreach (var file in Directory.GetFiles(folder, "*.sql").Order())
        {
            var topic = Path.GetFileNameWithoutExtension(file);
            if (topics.Count != 0 && !topics.Contains(topic))
                continue;
            var every = Read(file);
            var cases = every.FindAll(one => only is null || Regex.IsMatch(one.Name, only));
            chosen += cases.Count;
            repeated?.AddRange(cases);
            if (cases.Count == 0 || repeated is not null)
                continue;
            var answers = Answers.Load(Path.ChangeExtension(file, ".real"));
            var known = Answers.Load(Path.ChangeExtension(file, ".known"));
            if (capture)
            {
                Capture(cases, answers);
                answers.Save(every);
            }
            var played = Play(cases, simulated: true, workers: Workers);
            var (batches, same, expected, odd) = (0, 0, 0, 0);
            for (var i = 0; i < cases.Count; i++)
            {
                var (one, ours) = (cases[i], played[i]);
                if (answers.Get(one) is not { } real)
                {
                    Console.WriteLine($"{one.Name}: NOT CAPTURED");
                    unexpected++;
                    continue;
                }
                var agreed = known.Get(one) ?? [.. one.Batches.Select(static _ => "")];
                for (var b = 0; b < one.Batches.Count; b++)
                {
                    batches++;
                    var differs = real[b] != Varies && real[b] != ours[b];
                    var isKnown = agreed[b].Length != 0;
                    if (!differs)
                        same++;
                    if (differs && isKnown)
                        expected++;
                    if (accept)
                        agreed[b] = differs ? "differs" : "";
                    else if (differs != isKnown)
                        odd++;
                    if (show ? differs : !accept && differs != isKnown)
                        Console.WriteLine($"{one.Name}, batch {b + 1}: {(differs ? isKnown ? "known" : "DIFFERS" : "NOW AGREES, but is marked known")}\n{Indented(one.Batches[b])}\n  real:      {real[b]}\n  simulator: {ours[b]}");
                }
                if (accept)
                    known.Set(one, agreed.Exists(static mark => mark.Length != 0) ? agreed : null);
            }
            if (accept)
                known.Save(every);
            unexpected += odd;
            Console.WriteLine($"{topic}: {cases.Count} cases, {batches} batches, {same} the same, {(accept ? batches - same : expected)} known to differ{(accept ? "" : $", {odd} unexpected")}");
        }
        if (chosen == 0)
        {
            Console.Error.WriteLine($"No case is called {only}.");
            return 2;
        }
        if (repeated is not null)
            return PlayAgain(repeated);
        return unexpected == 0 ? 0 : 1;
    }

    // Twice, so that what doesn't hold from one run to the next is known for it,
    // and what an earlier capture of the same script saw move stays so.
    private static void Capture(List<Case> cases, Answers answers)
    {
        foreach (var one in cases)
        {
            if (one.Batches.Select(Reference.Forbidden).FirstOrDefault(static found => found is not null) is { } found)
                throw new InvalidOperationException($"{one.Name} holds '{found}', which isn't sent to a reference server.");
        }
        var (first, second) = (Play(cases, simulated: false, workers: 3), Play(cases, simulated: false, workers: 2));
        for (var i = 0; i < cases.Count; i++)
        {
            var before = answers.Get(cases[i]);
            answers.Set(cases[i], [.. first[i].Zip(second[i]).Select((pair, at) => pair.First == pair.Second && before?[at] != Varies ? pair.First : Varies)]);
        }
    }

    private static List<string>[] Play(List<Case> cases, bool simulated, int workers)
    {
        var transcripts = new List<string>[cases.Count];
        var next = -1;
        var threads = Enumerable.Range(0, workers).Select(worker => new Thread(() =>
        {
            var database = $"zz_parity_{worker}";
            var made = false;
            for (int at; (at = Interlocked.Increment(ref next)) < cases.Count;)
            {
                using var listener = simulated ? Listen(database) : null;
                var server = listener is null ? Reference.Server() : $"Server=127.0.0.1,{listener.Port};User ID=sa;Password=x;TrustServerCertificate=True;Encrypt=False;Pooling=False";
                // A database costs a real server some 16 MB of writing, so one
                // serves every case that leaves its options alone.
                if (!simulated && (!made || !Emptied($"{server};Database={database}")))
                    Do(server, $"{DropAll(database)}; create database {database}");
                transcripts[at] = PlayCase($"{server};Database={database}", database, cases[at]);
                if (!simulated && cases[at].Batches.Exists(static batch => batch.Contains(Own, StringComparison.Ordinal)))
                    Do(server, DropAll($"{database}_"));
                made = !cases[at].Batches.Exists(static batch => batch.Contains("alter database", StringComparison.OrdinalIgnoreCase));
            }
            if (!simulated)
                Do(Reference.Server(), DropAll(database));
        }, 16 << 20)).ToList();
        threads.ForEach(static thread => thread.Start());
        threads.ForEach(static thread => thread.Join());
        return transcripts;

        // A database and those named for it, which an earlier run cut short left.
        static string DropAll(string database) =>
            $"declare @drop nvarchar(max) = ''; select @drop += concat('alter database ', quotename(name), ' set single_user with rollback immediate; drop database ', quotename(name), ';') from sys.databases where name = '{database.TrimEnd('_')}' and '{database}' not like '%[_]' or name like '{database.Replace("_", "[_]")}{(database.EndsWith('_') ? "" : "[_]")}%'; exec (@drop)";

        static bool Emptied(string server)
        {
            try
            {
                Do(server, DropEverything);
                return true;
            }
            catch (SqlException)
            {
                return false;
            }
        }

        // The database is made in process, a closed connection keeping its port
        // for a minute; where thousands have left none free, one soon is.
        static SimulatedNetworkListener Listen(string database)
        {
            var simulation = new Simulation();
            using (var connection = simulation.CreateDbConnection())
            {
                connection.Open();
                using var create = connection.CreateCommand();
                create.CommandText = $"create database {database}";
                _ = create.ExecuteNonQuery();
            }
            for (var waited = 0; ; waited++)
            {
                try
                {
                    return simulation.ListenLocalAsync(0).GetAwaiter().GetResult();
                }
                catch (SocketException taken) when (taken.SocketErrorCode == SocketError.AddressAlreadyInUse && waited < 90)
                {
                    Thread.Sleep(1000);
                }
            }
        }
    }

    private static List<string> PlayCase(string server, string database, Case one)
    {
        var said = new List<string>();
        var transcript = new List<string>();
        SqlConnection? connection = null;
        foreach (var batch in one.Batches)
        {
            if (connection is null || batch.StartsWith(Reconnect, StringComparison.Ordinal))
            {
                connection?.Dispose();
                connection = new SqlConnection(server) { FireInfoMessageEventOnUserErrors = true };
                connection.InfoMessage += (_, e) =>
                {
                    foreach (SqlError message in e.Errors)
                        said.Add(Said(message));
                };
                connection.Open();
            }
            said.Clear();
            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = batch.Replace(Own, $"{database}_");
                command.CommandTimeout = 20;
                using var reader = command.ExecuteReader();
                do
                {
                    while (reader.FieldCount != 0 && reader.Read())
                        said.Add($"({string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(i => Text(reader, i)))})");
                } while (reader.NextResult());
            }
            catch (SqlException refused)
            {
                foreach (SqlError message in refused.Errors)
                    said.Add($"!{Said(message)}");
                if (connection.State != ConnectionState.Open)
                {
                    connection.Dispose();
                    connection = null;
                }
            }
            catch (Exception client) when (client is InvalidOperationException or InvalidCastException or OverflowException)
            {
                said.Add($"client {client.GetType().Name}");
            }
            var whole = string.Join(" ; ", said).Replace($"{database}_", Own).Replace(database, "zz_parity").Replace("\r", "\\r").Replace("\n", "\\n");
            whole = ConstraintDigits().Replace(whole, "__########");
            transcript.Add(whole.Length <= Kept ? whole : $"{whole[..200]} … {whole.Length} characters, {Sha(whole)}");
        }
        connection?.Dispose();
        return transcript;
    }

    // A generated constraint name's digits differ from run to run.
    private static string Said(SqlError message) =>
        $"{message.Number}/{message.Class}/{message.State} L{message.LineNumber}{(message.Procedure.Length == 0 ? "" : $" {GeneratedDigits().Replace(message.Procedure, "")}")}{(message.Number is 0 or 50000 ? $" {message.Message}" : "")}";

    // A CLR type's value is read as its bytes, whose class the client would want.
    private static string Text(SqlDataReader reader, int column) => reader.IsDBNull(column) ? "NULL"
        : reader.GetDataTypeName(column) is var type && type[(type.LastIndexOf('.') + 1)..] is "hierarchyid" or "geography" or "geometry" ? $"0x{Convert.ToHexString(reader.GetSqlBytes(column).Value)}"
        : reader.GetValue(column) switch
    {
        byte[] bytes => $"0x{Convert.ToHexString(bytes)}",
        DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF"),
        DateTimeOffset date => date.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF zzz"),
        double number => number.ToString("R"),
        float number => number.ToString("R"),
        var value => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    private static void Do(string server, string sql)
    {
        using var connection = new SqlConnection(server);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        _ = command.ExecuteNonQuery();
    }

    private const string Reconnect = "-- reconnect";

    /// <summary>Cases open with <c>-- ## name</c> and part their batches with <c>go</c>; a batch opening with <c>-- reconnect</c> has a connection of its own.</summary>
    private static List<Case> Read(string file)
    {
        var cases = new List<Case>();
        foreach (var text in CaseHeader().Split(File.ReadAllText(file)).Skip(1).Chunk(2))
            cases.Add(new(text[0].Trim(), [.. Separator().Split(text[1]).Select(static batch => batch.Trim('\n', '\r')).Where(static batch => batch.Trim().Length != 0)]));
        return cases;
    }

    private static string Indented(string batch) => $"    {batch.Replace("\n", "\n    ")}";

    private static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8].ToLowerInvariant();

    [GeneratedRegex(@"^-- ## (.*)$", RegexOptions.Multiline)]
    private static partial Regex CaseHeader();

    [GeneratedRegex(@"^go[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex Separator();

    // How a script names a database it makes, which each worker calls its own.
    private const string Own = "zz_own_";

    [GeneratedRegex("__[0-9A-F]{8}(?![0-9A-Za-z])")]
    private static partial Regex ConstraintDigits();

    [GeneratedRegex("_{5,}.*")]
    private static partial Regex GeneratedDigits();

    /// <summary>One line for each batch of each case, under the case's name and a digest of its script, so that a changed script asks to be captured again.</summary>
    private sealed class Answers
    {
        private readonly string path;
        private readonly Dictionary<string, List<string>> lines = [];

        private Answers(string path) => this.path = path;

        public static Answers Load(string path)
        {
            var answers = new Answers(path);
            List<string> current = [];
            foreach (var line in File.Exists(path) ? File.ReadLines(path) : [])
            {
                if (line.StartsWith("## ", StringComparison.Ordinal))
                    answers.lines[line[3..]] = current = [];
                else
                    current.Add(line);
            }
            return answers;
        }

        public List<string>? Get(Case one) => this.lines.TryGetValue(Key(one), out var found) && found.Count == one.Batches.Count ? found : null;

        public void Set(Case one, List<string>? answers)
        {
            if (answers is null)
                _ = this.lines.Remove(Key(one));
            else
                this.lines[Key(one)] = answers;
        }

        public void Save(List<Case> cases)
        {
            var text = new StringBuilder();
            foreach (var one in cases)
            {
                if (this.Get(one) is not { } answers)
                    continue;
                _ = text.Append("## ").Append(Key(one)).Append('\n');
                foreach (var answer in answers)
                    _ = text.Append(answer).Append('\n');
            }
            if (text.Length == 0)
                File.Delete(this.path);
            else
                File.WriteAllText(this.path, text.ToString());
        }

        private static string Key(Case one) => $"{one.Name} #{one.Digest}";
    }

    private const string DropEverything = """
        declare @sql nvarchar(max) = '';
        select @sql += concat('alter table ', quotename(object_schema_name(parent_object_id)), '.', quotename(object_name(parent_object_id)), ' drop constraint ', quotename(name), ';') from sys.foreign_keys;
        select @sql += concat('drop trigger ', quotename(name), ' on database;') from sys.triggers where parent_class = 0;
        select @sql += concat('alter table ', quotename(schema_name(schema_id)), '.', quotename(name), ' set (system_versioning = off);') from sys.tables where temporal_type = 2;
        select @sql += concat('drop ', case type when 'V' then 'view ' when 'P' then 'procedure ' when 'SN' then 'synonym ' when 'SO' then 'sequence ' when 'R' then 'rule ' when 'D' then 'default ' else 'function ' end, quotename(schema_name(schema_id)), '.', quotename(name), ';') from sys.objects where type in ('V', 'P', 'FN', 'IF', 'TF', 'SN', 'SO') order by iif(type = 'V', 0, 1), object_id desc;
        select @sql += isnull((select string_agg(cast(concat('drop table ', quotename(schema_name(schema_id)), '.', quotename(name)) as nvarchar(max)), ';') within group (order by is_edge desc) from sys.tables), '');
        select @sql += concat(';drop type ', quotename(schema_name(schema_id)), '.', quotename(name)) from sys.types where is_user_defined = 1;
        select @sql += concat(';drop xml schema collection ', quotename(schema_name(schema_id)), '.', quotename(name)) from sys.xml_schema_collections where xml_collection_id > 65535;
        select @sql += concat(';drop partition scheme ', quotename(name)) from sys.partition_schemes;
        select @sql += concat(';drop partition function ', quotename(name)) from sys.partition_functions;
        select @sql += concat(';drop schema ', quotename(name)) from sys.schemas where schema_id between 5 and 16383;
        exec (@sql);
        -- Else a case replays the plan of an earlier one written the same over other tables.
        alter database scoped configuration clear procedure_cache;
        """;
}
