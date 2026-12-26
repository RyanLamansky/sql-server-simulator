using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// An index says how a write finds its rows, never which it finds: random
/// writes do to a table with indexes what they do to the same rows in a heap
/// with none. A failure names its seed; <c>WRITE_RUNS=100000</c> looks further
/// than a run of the suite does, and <c>WRITE_FROM</c> says from which seed.
/// </summary>
[TestClass]
public sealed class WritesByIndexTests
{
    private static readonly string[] Shapes =
    [
        "primary key (k), index ig (g)", "index cg clustered (g)", "primary key (g, k)", "primary key nonclustered (k), index cu clustered (g, k desc)", "primary key (k), index ig (g) include (v)",
        "index ig (g) where g > 2", "unique (k), index iv (v), index ig (g desc)",
    ];

    private static int Setting(string name, int otherwise) => int.TryParse(Environment.GetEnvironmentVariable(name), CultureInfo.InvariantCulture, out var value) ? value : otherwise;

    /// <summary>What one seed picks its table, its rows and its statement by.</summary>
    private sealed class Dice(int seed)
    {
        private readonly Random random = new(seed);

        public int Next(int from, int to) => this.random.Next(from, to);

        public bool OneIn(int times) => this.random.Next(times) == 0;

        public string Of(params string[] options) => options[this.random.Next(options.Length)];

        public string Rows(int from, int count, int keys) => string.Join(", ", Enumerable.Range(from, count).Select(k => $"({(keys == 0 ? k : this.Next(1, keys))}, {this.Next(1, 6)}, {this.Next(0, 4)})").Distinct());
    }

    private static string Merge(Dice dice, string sourceRows)
    {
        var on = dice.Of("s.g = t.g", "s.g = t.g", "s.k = t.k", "s.g = t.g and s.k = t.k", "s.g = t.g and t.v > 0", "s.g = t.g and s.w = 1", "t.g = s.g and t.k > s.k", "s.w = t.v and s.g = t.g");
        var clauses = new List<string>();
        if (!dice.OneIn(4))
            clauses.Add($"when matched {dice.Of("", "", "and t.k > 3", "and s.w > 1", "and t.v <> s.w")} then {dice.Of("update set v = t.v + s.w", "update set v = s.w, g = t.g", "update set v = 9", "update set v = t.v + 1, g = t.g + 1", "delete")}");
        if (clauses.Count == 0 || dice.OneIn(2))
            clauses.Add($"when not matched {dice.Of("", "and s.w > 0")} then insert (k, g, v) values (s.k + 100, s.g, s.w)");
        if (dice.OneIn(5))
            clauses.Add($"when not matched by source {dice.Of("", "and t.k > 5")} then {dice.Of("delete", "update set v = -1")}");
        var source = dice.Of("s", "s", $"(values {sourceRows}) s (k, g, w)", "(select distinct k, g, w from s) s", "(select top (100) * from s order by w, k, g) s");
        return $"merge {dice.Of("", "", "top (100) ")}t using {source} on {on} {string.Join(' ', clauses)} {dice.Of("", "output $action, inserted.k, deleted.k, inserted.v", "output s.k, deleted.v")};";
    }

    private static string UpdateOrDelete(Dice dice)
    {
        int a = dice.Next(1, 7), b = dice.Next(1, 7), d = dice.Next(0, 4);
        string One() => dice.Of(
            $"t.g = {a}", $"t.g > {a}", $"t.g between {a} and {b}", $"t.g in ({a}, {b})", $"t.k = {a}", $"t.k <> {a}", $"t.v = {d}", $"t.g = {a} and t.k > {b}", $"(t.g = {a} or t.k = {b})", $"not t.g = {a}", $"t.g + 1 = {a}", $"t.g = '{a}'", $"t.g > {a}.5",
            "exists (select 1 from s where s.g = t.g)", $"not exists (select 1 from s where s.g = t.g and s.w > {d})", "t.g in (select g from s)", $"t.g not in (select g from s where w = {d})", "t.k = (select max(k) from t)", "t.v >= all (select w from s where s.g = t.g)");
        var where = dice.Next(0, 5) switch { 0 => "", 1 or 2 => " where " + One(), 3 => $" where {One()} and {One()}", _ => $" where {One()} or {One()}" };
        var set = dice.Of("v = t.v + 1", "g = t.g + 1", "k = t.k + 50", "g = t.v, v = t.g", "v = (select count(*) from s where s.g = t.g)", "v = (select sum(v) from t x where x.g = t.g)", "k = t.k + 50, g = t.g - 1");
        var verb = dice.Of($"update t set {set} {dice.Of("", "output deleted.k, inserted.g")}", $"delete t {dice.Of("", "output deleted.k, deleted.v")}");
        var source = dice.Of("s", "(select distinct g from s) s", "(select g, max(w) w from s group by g) s", "(values (1), (2), (5)) s (g)");
        return dice.Next(0, 5) switch
        {
            0 or 1 => $"{verb} from t{where}",
            2 => $"{verb} from t join {source} on s.g = t.g{where}",
            3 => $"{verb} from t left join (select distinct g from s) s on s.g = t.g where s.g is null and {One()}",
            _ => Through(dice.Of("select * from t", $"select * from t where g > {a}", "select *, row_number() over (partition by g order by k) n from t")),
        };

        string Through(string body) => $"with c as ({body}) {verb.Replace("update t ", "update c ", StringComparison.Ordinal).Replace("delete t ", "delete c ", StringComparison.Ordinal).Replace("t.", "c.", StringComparison.Ordinal)}{where.Replace("t.", "c.", StringComparison.Ordinal)}";
    }

    // Every row a statement answers, in no order, or the error it raised.
    private static string Answer(SimulatedDbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        var rows = new List<string>();
        try
        {
            using var reader = command.ExecuteReader();
            do
            {
                while (reader.Read())
                    rows.Add(string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(i => Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
            }
            while (reader.NextResult());
            return $"{string.Join(' ', rows.Order(StringComparer.Ordinal))} ({reader.RecordsAffected} written)";
        }
        catch (SimulatedSqlException refused)
        {
            return "Msg " + refused.Number.ToString(CultureInfo.InvariantCulture);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RandomWrites_DoWhatTheyDoToAHeap(bool merges)
    {
        var from = Setting("WRITE_FROM", 0);
        var failures = new SortedDictionary<int, string>();
        var tried = 0;
        _ = Parallel.For(from, from + Setting("WRITE_RUNS", 1000), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(Environment.ProcessorCount / 2, 1) }, seed =>
        {
            var dice = new Dice(seed);
            var rows = dice.Rows(1, dice.Next(0, 12), 0);
            var sourceRows = dice.Rows(1, dice.Next(1, 6), 14);
            var shape = dice.Of(Shapes);
            var write = merges ? Merge(dice, sourceRows) : UpdateOrDelete(dice);
            var (heap, indexed) = (Run(""), Run(", " + shape));
            // A key two rows would share stops the write only where it is one.
            if (indexed.StartsWith("Msg 2627", StringComparison.Ordinal))
                return;
            _ = Interlocked.Increment(ref tried);
            if (heap == indexed)
                return;
            lock (failures)
                failures[seed] = $"over ({shape}), rows {rows}, source {sourceRows}: {write} gave {indexed}, and over a heap {heap}";

            string Run(string keys)
            {
                using var connection = new Simulation().CreateDbConnection();
                connection.Open();
                _ = Answer(connection, $"create table t (k int not null, g int not null, v int not null{keys}); create table s (k int, g int, w int); insert s values {sourceRows}{(rows.Length == 0 ? "" : $"; insert t values {rows}")}");
                return $"{Answer(connection, write)}, leaving {Answer(connection, "select k, g, v from t")}";
            }
        });
        if (failures.Count != 0)
            Fail($"WRITE_FROM={failures.First().Key} WRITE_RUNS=1: {failures.First().Value}");
        IsGreaterThan(Setting("WRITE_RUNS", 1000) / 2, tried);
    }
}
