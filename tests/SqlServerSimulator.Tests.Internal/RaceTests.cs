#if DEBUG
using System.Globalization;
using System.Text.RegularExpressions;
using SqlServerSimulator.Storage;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A few sessions over one small table, run one at a time in an order a seed
/// gives (<see cref="RaceSchedule"/>), against what holds whatever the order.
/// A failure names its seed, which finds it again:
/// <c>RACE_SEED=1234 dotnet test … --filter ThatTest</c>.
/// <c>RACE_RUNS=100000</c> looks further than a run of the suite does, and
/// <c>RACE_FROM</c> says from which seed.
/// </summary>
[TestClass]
public sealed class RaceTests
{
    private static readonly int? OneSeed = Setting("RACE_SEED");
    private static readonly int From = OneSeed ?? Setting("RACE_FROM") ?? 0;
    private static readonly int Runs = OneSeed is null ? Setting("RACE_RUNS") ?? 200 : 1;


    // The seeds looked at at once by all the rules together, a core's worth of
    // work each, their sessions taking turns.
    private static readonly SemaphoreSlim Slots = new(Environment.ProcessorCount);

    private static int? Setting(string name) => int.TryParse(Environment.GetEnvironmentVariable(name), CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// A seed's table and the sessions over it. How many rows there are, how
    /// they lie and how far a key moves all come of the seed: a bug may need a
    /// row at one place of a list and no other.
    /// </summary>
    private sealed class World : IDisposable
    {
        private static readonly string[] Shapes =
            ["primary key (k), index ig (g)", "primary key (k desc), index ig (g)", "primary key nonclustered (k), index cu unique clustered (g)", "index cx clustered (g), index ik (k)", "primary key nonclustered (k), index ig (g)",
                "primary key (k), index ig (g) include (v)", "primary key (g desc, k)", "index cc clustered (c), index ik (k)", "index cc clustered (c desc), index ig (g)",
                "primary key (k), index ig (g desc)", "primary key (k desc), index ig (g desc) include (v)"];

        private static readonly string[] Reads =
        [
            "select k from t", "select k from t where k > 0", "select k from t where g > 0", "select k from t with (repeatableread)", "select k from t with (repeatableread) where g > 0", "select k from t with (updlock) where g > 0",
            "select k from t where k in ({all})", "select k from t order by k desc", "select k from t where g >= 1 order by g", "select k from t with (serializable)", "select k from t where k <= 20 or g >= 30",
        ];

        private readonly SimulatedDbConnection[] sessions;
        private readonly Random random;
        private string[]? theme;

        /// <summary>The keys, ten apart, so that one moved can land between two others.</summary>
        private readonly int[] keys;

        /// <summary>Puts the rows of an empty table in, four at a time sharing a <c>c</c>, which some shapes cluster by.</summary>
        public string Fill => $"insert t (k, g, c) select value * 10, value * 10, value / 4 from generate_series(1, {this.keys.Length})";

        public string Shape { get; }

        /// <summary>Whether a row deleted and put in again stands where it did: not in a heap, nor by a <c>c</c>, which it is given anew.</summary>
        public bool KeepsPlaces => !this.Shape.Contains("clustered (c") && (!this.Shape.StartsWith("primary key nonclustered", StringComparison.Ordinal) || this.Shape.Contains(" clustered"));

        /// <summary>The read this seed is about.</summary>
        public readonly string Read;

        public long Landed;

        public World(int seed, int sessions, bool uniqueOnly, int? rows = null)
        {
            this.random = new Random(seed);
            this.keys = [.. Enumerable.Range(1, rows ?? (this.random.Next(4) == 0 ? this.random.Next(20, 41) : this.random.Next(3, 14))).Select(static i => i * 10)];
            this.Shape = Shapes[this.random.Next(uniqueOnly ? 3 : Shapes.Length)];
            this.Read = Reads[this.random.Next(Reads.Length)].Replace("{all}", string.Join(", ", this.keys.Reverse()));
            var simulation = new Simulation();
            this.sessions = [.. Enumerable.Range(0, sessions).Select(_ => simulation.CreateDbConnection())];
            foreach (var session in this.sessions)
                session.Open();
            _ = this.Ask(0, $"create table t (k int not null, g int not null, v int not null default 0, c int not null default 1, {this.Shape}); {this.Fill}");
            // Keys in flight are looked up in an index once there are hundreds, which these tables never have.
            this.sessions[0].CurrentDatabase.Schemas[Database.DefaultSchemaName].HeapTables["t"].SupersededKeys.BuildsAtOnce = seed % 2 == 0;
            // Now and then the rows lie otherwise than their keys.
            if (this.random.Next(3) == 0 && this.Key() is var key)
                _ = this.Ask(0, $"delete t where k = {key}; insert t (k, g) values ({key}, {key})");
        }

        /// <summary>
        /// <paramref name="count"/> of <paramref name="options"/>, their
        /// <c>{k}</c> and <c>{j}</c> keys of the table and <c>{by}</c> how far one
        /// moves: all of one kind for every other seed, since two sessions at the
        /// same thing meet in ways that seldom come up among many.
        /// </summary>
        public string[] Pick(int count, params string[] options)
        {
            this.theme ??= this.random.Next(2) == 0 ? [options[this.random.Next(options.Length)]] : options;
            return [.. Enumerable.Range(0, count).Select(_ => this.One(this.theme))];
        }

        /// <summary>One of <paramref name="options"/>, as it stands.</summary>
        public string Any(string[] options) => options[this.random.Next(options.Length)];

        /// <summary>One of <paramref name="options"/>, filled in as <see cref="Pick"/> does.</summary>
        public string One(params string[] options) =>
            options[this.random.Next(options.Length)].Replace("{k}", this.Key()).Replace("{j}", this.Key()).Replace("{by}", ((this.random.Next(-3, 9) * 10) + 5).ToString(CultureInfo.InvariantCulture));

        public HeapTable Table(string name) => this.sessions[0].CurrentDatabase.Schemas[Database.DefaultSchemaName].HeapTables[name];

        public bool Heads() => this.random.Next(2) == 0;

        private string Key() => this.keys[this.random.Next(this.keys.Length)].ToString(CultureInfo.InvariantCulture);

        /// <summary>What <paramref name="sql"/> answers <paramref name="session"/>: the first column of every row.</summary>
        public List<int> Ask(int session, string sql)
        {
            var values = new List<int>();
            using var command = this.sessions[session].CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            do
            {
                while (reader.Read())
                    values.Add(reader.GetInt32(0));
            }
            while (reader.NextResult());
            return values;
        }

        /// <summary>Sets the option, for which the other sessions leave the database.</summary>
        public void ReadCommittedSnapshot(bool on)
        {
            var name = this.sessions[0].CurrentDatabase.Name;
            for (var i = 1; i < this.sessions.Length; i++)
                _ = this.Ask(i, "use master");
            _ = this.Ask(0, $"alter database current set read_committed_snapshot {(on ? "on" : "off")}");
            for (var i = 1; i < this.sessions.Length; i++)
                _ = this.Ask(i, $"use {name}");
        }

        /// <summary><paramref name="scripts"/> one after another on <paramref name="session"/>, up to one a deadlock ends.</summary>
        public Action Script(int session, params string[] scripts) => () =>
        {
            foreach (var script in scripts)
            {
                try
                {
                    _ = this.Ask(session, script);
                }
                catch (SimulatedSqlException victim) when (victim.Number == 1205)
                {
                    return;
                }
                catch (SimulatedSqlException refused) when (refused.Number is 547 or 2601 or 2627)
                {
                    // A key moved onto another, or one a child still names.
                }
            }
        };

        /// <summary>The seed's read, or <paramref name="read"/>, three times over, its answers put in <paramref name="found"/>.</summary>
        public Action Reader(int session, List<List<int>> found, string? read = null) => () =>
        {
            for (var i = 0; i < 3; i++)
            {
                try
                {
                    found.Add(this.Ask(session, read ?? this.Read));
                }
                catch (SimulatedSqlException victim) when (victim.Number == 1205)
                {
                    return;
                }
            }
        };

        /// <summary><paramref name="write"/> three times over, the number each answers last put in <paramref name="counts"/>.</summary>
        public Action Reader(int session, List<int> counts, string write) => () =>
        {
            for (var i = 0; i < 3; i++)
            {
                try
                {
                    counts.Add(this.Ask(session, write)[^1]);
                }
                catch (SimulatedSqlException victim) when (victim.Number == 1205)
                {
                    return;
                }
            }
        };

        /// <summary>What is wrong with <paramref name="found"/> as reads of every row, each once; null for nothing.</summary>
        public string? Whole(List<List<int>> found, string[] beside, string? asked = null)
        {
            foreach (var read in found)
            {
                if (!read.Order().SequenceEqual(this.keys))
                    return $"{asked ?? this.Read} read [{string.Join(' ', read)}] of {this.keys.Length} rows over {this.Shape}, beside {string.Join(" | ", beside)}";
            }
            return null;
        }

        public void Dispose()
        {
            foreach (var session in this.sessions)
                session.Dispose();
        }
    }

    /// <summary>
    /// Runs <paramref name="round"/> over a world of every seed, which answers
    /// the sessions to race and what to look at once they have; several seeds at
    /// once, each by itself, the lowest that fails told. A seed runs
    /// <paramref name="rounds"/> races over its table, which costs more to make
    /// than a race over a few rows does to run.
    /// </summary>
    private static void Race(bool uniqueOnly, Func<World, (Action[] Sessions, Func<string?> Wrong)> round, int? rows = null, int rounds = 8, int sessions = 3)
    {
        var failures = new SortedDictionary<int, string>();
        var next = From - 1;
        var last = From + Runs;
        // On threads of their own, which spend their time waiting for a race's:
        // taken from the pool, those of every rule at once left none for the
        // asynchronous tests beside them.
        var threads = Enumerable.Range(0, Math.Min(Runs, Math.Max(Environment.ProcessorCount / 2, 1))).Select(_ => new Thread(Work) { IsBackground = true }).ToArray();
        foreach (var thread in threads)
            thread.Start();
        foreach (var thread in threads)
            thread.Join();
        if (failures.Count != 0)
            Fail($"RACE_SEED={failures.First().Key}: {failures.First().Value}");

        void Work()
        {
            for (int seed; (seed = Interlocked.Increment(ref next)) < Volatile.Read(ref last);)
            {
                Slots.Wait();
                try
                {
                    Look(seed);
                }
                finally
                {
                    _ = Slots.Release();
                }
            }
        }

        void Look(int seed)
        {
            string? wrong = null;
            try
            {
                using var world = new World(seed, sessions, uniqueOnly, rows);
                var length = 300;
                for (var i = 0; i < rounds && wrong is null; i++)
                {
                    var (scripts, look) = round(world);
                    var outcome = RaceSchedule.Run(unchecked((seed * 397) ^ (i * 7919)), length, scripts);
                    wrong = outcome.Stalled ? "every session waited for another" + string.Concat(outcome.Errors.Select(static error => "\n" + error)) : look();
                    length = outcome.Steps;
                }
            }
#pragma warning disable CA1031 // Whatever it is, it is the seed's failure.
            catch (Exception error)
#pragma warning restore CA1031
            {
                wrong = error.ToString();
            }
            if (wrong is null)
                return;
            lock (failures)
                failures[seed] = wrong;
            // The lowest is the one told, so those below it are still looked at.
            for (var seen = Volatile.Read(ref last); seed < seen; seen = Volatile.Read(ref last))
                _ = Interlocked.CompareExchange(ref last, seed, seen);
        }
    }

    /// <summary>Whatever a transaction does, rolled back it leaves every read all the rows, each once.</summary>
    [TestMethod]
    public void RolledBackWrites_NeverShow() => Race(uniqueOnly: false, static world =>
    {
        var writes = Array.ConvertAll(
            world.Pick(
                4,
                "delete t where k = {k}", "delete t", "delete t where k = {k}; insert t (k, g) values ({k}, {k})", "update t set k = k + {by} where k = {k}", "update t set g = g + {by} where k = {k}", "update t set g = g where k = {k}",
                "update t set g = -g where k = {k}", "insert t (k, g) values ({k} + 5, {k} + 5)", "save tran s; delete t where k = {k}; rollback tran s; update t set k = k + {by} where k = {j}", "declare @i int = {k}; update t set k = k + 5 where k = @i; update t set k = k + {by} where k = @i + 5"),
            static write => $"begin tran; {write}; rollback");
        var found = new List<List<int>>();
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Reader(2, found)], () => world.Whole(found, writes));
    });

    /// <summary>
    /// Nor to a read under row versioning, by statement or in a transaction's
    /// snapshot, which returns them in the clustered key's order besides.
    /// </summary>
    [TestMethod]
    public void RolledBackWrites_NeverShowToAVersionedRead() => Race(uniqueOnly: false, static world =>
    {
        if (world.Landed == 0)
        {
            world.Landed = 1;
            _ = world.Ask(0, "alter database current set allow_snapshot_isolation on");
            world.ReadCommittedSnapshot(on: true);
        }
        var writes = Array.ConvertAll(
            world.Pick(
                4,
                "delete t where k = {k}", "delete t", "delete t where k = {k}; insert t (k, g) values ({k}, {k})", "update t set k = k + {by} where k = {k}", "update t set g = g + {by} where k = {k}",
                "update t set g = -g where k = {k}", "insert t (k, g) values ({k} + 5, {k} + 5)", "save tran s; delete t where k = {k}; rollback tran s; update t set k = k + {by} where k = {j}"),
            static write => $"begin tran; {write}; rollback");
        var found = new List<List<int>>();
        var read = world.One("select k from t", "select k from t where k > 0", "select k from t where g > 0", "select k from t order by k desc", "select top 1000 k from t", "select k from t where v = 0");
        var snapshot = world.Heads();
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Reader(2, found, snapshot ? $"set transaction isolation level snapshot; {read}; set transaction isolation level read committed" : read)], () => world.Whole(found, writes, read));
    });

    /// <summary>
    /// A SNAPSHOT transaction finds the same rows by a key, another column or in
    /// an order as it does going through all of them, before and after others
    /// have moved, changed, deleted or put back rows, and with rows of its own.
    /// </summary>
    [TestMethod]
    public void Snapshots_FindWhatTheyHold() => Race(uniqueOnly: false, static world =>
    {
        if (world.Landed == 0)
        {
            world.Landed = 1;
            _ = world.Ask(0, "alter database current set allow_snapshot_isolation on");
        }
        _ = world.Ask(0, $"delete t; {world.Fill}");
        var writes = Array.ConvertAll(
            world.Pick(
                4,
                "delete t where k = {k}", "delete t where g >= {k}", "insert t (k, g) values ({k} + 5, {k} + 5)", "update t set k = k + {by} where k = {k}", "update t set g = g + {by} where k = {k}", "update t set v = 1 - v where k = {k}", "update t set v = 1 - v",
                "delete t where k = {k}; insert t (k, g) values ({k}, {k})", "insert t (k, g) values ({k} + 5, {k} + 5); update t set g = {j} + 7 where k = {k} + 5", "save tran s; update t set g = g + {by} where k = {k}; rollback tran s; update t set v = 1 - v where k = {j}"),
            write => $"set xact_abort on; begin tran; {write}; {(world.Heads() ? "commit" : "rollback")}");
        var sought = world.One(
            "where k = {k}", "where k in ({k}, {j})", "where k > {k}", "where g = {k}", "where g > {k}", "where g between {k} and {j}", "where g = {k} and v = 1", "where v = 1", "where k = {k} or g = {j}", "where k > {k} and g > {j}", "order by k", "order by g desc, k desc");
        var own = world.One("", "", "insert t (k, g, v) values ({k} + 3, {k} + 3, 1); ", "insert t (k, g) values ({k} + 3, {j} + 3); update t set g = {k} + 4 where k = {k} + 3; ");
        // The same question of columns no index has.
        const string All = "(select k + 0 as k, g + 0 as g, v + 0 as v from t) t";
        var found = new List<List<int>>();
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), Look], Differs);

        string? Differs()
        {
            if (found.Count == 0)
                return null;
            var whole = found[0].Order().ToList();
            var other = found.FindIndex(read => !read.Order().SequenceEqual(whole));
            return other < 0 ? null : $"{own}{sought} found [{string.Join(' ', whole)}] and then, at read {other}, [{string.Join(' ', found[other].Order())}] over {world.Shape}, beside {string.Join(" | ", writes)}";
        }

        void Look()
        {
            try
            {
                found.Add(world.Ask(2, $"set transaction isolation level snapshot; begin tran; {own}select k * 100000 + g * 10 + v from {All} {sought}"));
                for (var i = 0; i < 2; i++)
                {
                    found.Add(world.Ask(2, $"select k * 100000 + g * 10 + v from t {sought}"));
                    found.Add(world.Ask(2, $"select k * 100000 + g * 10 + v from {All} {sought}"));
                }
            }
            catch (SimulatedSqlException lost) when (lost.Number is 1205 or 3960)
            {
                found.Clear();
            }
            _ = world.Ask(2, "if @@trancount > 0 rollback; set transaction isolation level read committed");
        }
    });

    /// <summary>A STATIC cursor over a table another session truncates and fills again, committed or not, reads one of its fillings whole.</summary>
    [TestMethod]
    public void Cursors_MeetATruncatedTableWhole() => Race(uniqueOnly: false, static world =>
    {
        if (world.Landed == 0)
        {
            world.Landed = 1;
            _ = world.Ask(0, "alter database current set allow_snapshot_isolation on");
            if (world.Heads())
                world.ReadCommittedSnapshot(on: true);
        }
        var writes = new[] { world.One("rollback", "commit"), world.One("rollback", "commit") };
        var kind = world.One("static", "scroll static", "forward_only static");
        var found = new List<List<int>>();
        var read = $"set nocount on; declare @k int, @all varchar(max) = ''; declare c cursor local {kind} for select k from t; open c; fetch next from c into @k; while @@fetch_status = 0 begin set @all += concat(@k, ' '); fetch next from c into @k; end; close c; deallocate c; select convert(int, value) from string_split(@all, ' ') where value <> ''";
        return ([world.Script(0, Array.ConvertAll(writes, end => $"set xact_abort on; begin tran; truncate table t; {world.Fill}; {end}")), world.Reader(2, found, read)], () => world.Whole(found, writes, kind));
    });

    /// <summary>A unique index over a view stays one, whatever the isolation level its writers run at and however they end.</summary>
    [TestMethod]
    public void IndexedViews_StayUnique() => Race(uniqueOnly: false, static world =>
    {
        if (world.Ask(0, "select isnull(object_id('w'), 0)")[0] == 0)
        {
            _ = world.Ask(0, "alter database current set allow_snapshot_isolation on; create table w (id int identity primary key, k int not null, g int not null)");
            if (world.Heads())
                world.ReadCommittedSnapshot(on: true);
            _ = world.Ask(0, "create view wk with schemabinding as select id, k from dbo.w");
            _ = world.Ask(0, "create unique clustered index uk on wk (k)");
            _ = world.Ask(0, "create view wg with schemabinding as select g, count_big(*) as n from dbo.w group by g");
            _ = world.Ask(0, "create unique clustered index ug on wg (g)");
        }
        string Write() => world.One("begin tran; {w}; commit", "begin tran; {w}; rollback", "{w}", "begin tran; {w}; {w}; commit", "set transaction isolation level snapshot; begin try begin tran; {w}; commit end try begin catch if @@trancount > 0 rollback end catch; set transaction isolation level read committed")
            .Replace("{w}", world.One("insert w (k, g) values (1, 1)", "insert w (k, g) values (2, 1)", "insert w (k, g) values (3, 2)", "update w set k = 1 where k = 2", "update w set k = 5 - k, g = 3 - g", "delete w where k = 1", "delete w where g = 2"));
        string[] writes = [Write(), Write(), Write(), Write(), Write(), Write()];
        return ([world.Script(0, writes[..2]), world.Script(1, writes[2..4]), world.Script(2, writes[4..])], () =>
            world.Ask(0, "select count(*) - count(distinct k) from w")[0] is not 0 and var twice ? $"{twice} keys twice\n{string.Join('\n', writes)}" : null);
    });

    /// <summary>So does one over a join, a row of which may come of three sessions' writes, or of one's cascade beside another's.</summary>
    [TestMethod]
    public void JoinViews_StayUnique() => Race(uniqueOnly: false, static world =>
    {
        if (world.Ask(0, "select isnull(object_id('jp'), 0)")[0] == 0)
        {
            _ = world.Ask(0, "alter database current set allow_snapshot_isolation on; create table jp (id int primary key)");
            if (world.Heads())
                world.ReadCommittedSnapshot(on: true);
            var (child, other) = (world.One("cascade", "set null", "set default"), world.One("", "references jp (id) on update cascade on delete set default", "references jp (id) on update cascade on delete cascade"));
            _ = world.Ask(0, $"create table jc (id int identity primary key, pid int null default 1 references jp (id) on update cascade on delete {child}); create table jd (id int identity primary key, pid int null default 2 {other}, k int not null)");
            if (world.Heads())
                _ = world.Ask(0, "create index ic on jc (pid); create index id on jd (pid)");
            _ = world.Ask(0, world.Heads()
                ? "create view jv with schemabinding as select jc.id, jd.k from dbo.jp join dbo.jc on jc.pid = jp.id join dbo.jd on jd.pid = jp.id"
                : "create view jv with schemabinding as select jc.id, jd.k from dbo.jd join dbo.jc on jc.pid = jd.pid join dbo.jp on jp.id = jc.pid");
            _ = world.Ask(0, "create unique clustered index uk on jv (k)");
        }
        string Write() => world.One("begin tran; {w}; commit", "begin tran; {w}; rollback", "{w}", "begin tran; {w}; {w}; commit", "set transaction isolation level snapshot; begin try begin tran; {w}; commit end try begin catch if @@trancount > 0 rollback end catch; set transaction isolation level read committed")
            .Replace("{w}", world.One("insert jp values (1)", "insert jp values (2)", "insert jc (pid) values (1)", "insert jc (pid) values (2)", "insert jd (pid, k) values (1, 1)", "insert jd (pid, k) values (2, 1)", "insert jd (pid, k) values (3, 1)",
                "update jp set id = 3 where id = 1", "update jp set id = 1 where id = 3", "update jd set k = 1 where pid = 2", "update jd set pid = 2 where pid = 1", "delete jp where id = 2", "delete jp where id = 1", "delete jd where pid = 1",
                "merge jp using (values (1), (3)) s(i) on jp.id = s.i when matched then delete when not matched then insert values (s.i);"));
        string[] writes = [Write(), Write(), Write(), Write(), Write(), Write()];
        return ([world.Script(0, writes[..2]), world.Script(1, writes[2..4]), world.Script(2, writes[4..])], () =>
            world.Ask(0, "select count(*) - count(distinct jd.k) from jp join jc on jc.pid = jp.id join jd on jd.pid = jp.id")[0] is not 0 and var twice ? $"{twice} keys twice\n{string.Join('\n', writes)}" : null);
    });

    /// <summary>
    /// A cascade that gives a join view a row, in two of its tables at once,
    /// beside a commit of one just like it, which must not cancel the cascade's
    /// out of what is judged.
    /// </summary>
    [TestMethod]
    public void CascadeBesideItsLike_StaysUnique() => Race(uniqueOnly: false, static world =>
    {
        if (world.Ask(0, "select isnull(object_id('lp'), 0)")[0] == 0)
        {
            _ = world.Ask(0, "create table lp (id int primary key); create table lc (id int primary key, pid int not null references lp (id)); create table ld (id int identity primary key, pid int not null default 2 references lp (id) on delete set default, k int not null)");
            if (world.Heads())
                world.ReadCommittedSnapshot(on: true);
            if (world.Heads())
                _ = world.Ask(0, "create index ic on lc (pid); create index id on ld (pid)");
            _ = world.Ask(0, "create view lv with schemabinding as select lc.id, ld.k from dbo.lp join dbo.lc on lc.pid = lp.id join dbo.ld on ld.pid = lp.id");
            _ = world.Ask(0, "create unique clustered index uk on lv (k)");
        }
        _ = world.Ask(0, "delete ld; delete lc; delete lp; insert lp values (1), (2); insert lc values (1, 2); insert ld (pid, k) values (1, 1)");
        return ([world.Script(0, "delete lp where id = 1"), world.Script(1, "insert ld (pid, k) values (2, 1)")], () =>
            world.Ask(0, "select count(*) - count(distinct ld.k) from lp join lc on lc.pid = lp.id join ld on ld.pid = lp.id")[0] is not 0 ? "the key twice" : null);
    });

    /// <summary>
    /// A TRUNCATE as other sessions' commits let versions of its rows go, and
    /// the rows written after it, leave every row its own large value.
    /// </summary>
    [TestMethod]
    public void LargeValues_StayTheirRows() => Race(uniqueOnly: false, static world =>
    {
        const string Value = "replicate(cast(char(64 + {0}) as varchar(max)), 300)";
        var snapshot = world.Heads();
        if (world.Ask(0, "select isnull(object_id('l'), 0)")[0] == 0)
            world.ReadCommittedSnapshot(snapshot);
        _ = world.Ask(0, $"""
            if object_id('l') is null create table l (n int not null, v varchar(max) not null);
            delete l; insert l select value, {string.Format(CultureInfo.InvariantCulture, Value, "value")} from generate_series(1, 5)
            """);
        string Write(int n) => world.One(
            "truncate table l", "delete l where n = {n}", "update l set n = {n}, v = {v}", "begin tran; update l set n = {n}, v = {v}; update l set n = {m}, v = {w}; commit",
            "begin tran; update l set n = {n}, v = {v}; rollback", "begin tran; truncate table l; insert l values ({n}, {v}); rollback", "insert l select {n}, {v} from generate_series(1, 3)")
            .Replace("{n}", n.ToString(CultureInfo.InvariantCulture)).Replace("{v}", string.Format(CultureInfo.InvariantCulture, Value, n)).Replace("{m}", (n + 1).ToString(CultureInfo.InvariantCulture)).Replace("{w}", string.Format(CultureInfo.InvariantCulture, Value, n + 1));
        string[] writes = [Write(1), Write(3), Write(5), Write(7), Write(9), Write(11)];
        return ([world.Script(0, writes[..2]), world.Script(1, writes[2..4]), world.Script(2, writes[4..])], () =>
            world.Ask(0, "select count(*) from l where v <> " + string.Format(CultureInfo.InvariantCulture, Value, "n"))[0] is not 0 and var wrong ? $"{wrong} rows with another's value"
                : LobPageOwnershipTests.Fault(world.Table("l")) is { } fault ? $"{fault}\n{string.Join('\n', writes)}" : null);
    });

    /// <summary>
    /// A key that transactions only take away and put back is met once by every
    /// read of a clustered index that has it alone. A heap has no such place for
    /// it, and real's reads of one miss it too; among rows sharing a key it comes
    /// back last, and is read again there.
    /// </summary>
    [TestMethod]
    public void KeysPutBack_AreMetOnce() => Race(uniqueOnly: true, static world =>
    {
        var writes = Array.ConvertAll(
            world.Pick(
                4,
                "delete t where k = {k}; insert t (k, g) values ({k}, {k})", "delete t where k in ({k}, {j}); insert t (k, g) select distinct value, value from (values ({k}), ({j})) x (value)", "update t set k = k + {by} where k = {k}; update t set k = g where k <> g",
                "update t set g = g where k = {k}", "update t set v = v + 1 where g >= {k}", "delete t where k = {k}; save tran s; insert t (k, g) values ({k}, {k}); rollback tran s; insert t (k, g) values ({k}, {k})"),
            write => $"set xact_abort on; begin tran; {write}; {(world.Heads() ? "commit" : "rollback")}");
        var found = new List<List<int>>();
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Reader(2, found)], () => world.Whole(found, writes));
    });

    /// <summary>
    /// <see cref="KeysPutBack_AreMetOnce"/> with a key at a time moved elsewhere
    /// and back beside a read by several of three: a row looked at just as it
    /// moves, or as its move is undone, is one the read comes back to.
    /// </summary>
    [TestMethod]
    public void KeysMovedAndBack_AreMetOnce() => Race(uniqueOnly: true, static world =>
    {
        var writes = Array.ConvertAll(
            world.Pick(4, "update t set k = k + {by} where k = {k}; update t set k = g where k <> g", "update t set k = k + {by} where k = {k}"),
            write => $"set xact_abort on; begin tran; {write}; {(write.Contains(';') && world.Heads() ? "commit" : "rollback")}");
        var read = world.One("select k from t where k in (10, 20, 30)", "select k from t where k = 30 or k = 10 or k = 20", "select k from t where k > 0", "select k from t");
        var found = new List<List<int>>();
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Reader(2, found, read)], () => world.Whole(found, writes, read));
    }, rows: 3, rounds: 40);

    /// <summary>
    /// A row that changes only take away and put back is one every write of it
    /// finds, whichever way the write reaches it.
    /// </summary>
    [TestMethod]
    public void RowsPutBack_AreFoundByEveryWrite() => Race(uniqueOnly: false, static world =>
    {
        if (world.Ask(0, "select isnull(object_id('tv'), 0)")[0] == 0)
        {
            _ = world.Ask(0, "create table one (id int primary key); insert one values (1)");
            _ = world.Ask(0, "create view tv as select t.k, t.g, t.v, one.id from t join one on one.id <> t.k");
        }
        var writes = Array.ConvertAll(
            world.Pick(
                4,
                "delete t where k = {k}", "delete t", "delete t where k = {k}; insert t (k, g) values ({k}, {k})", "update t set k = k + {by} where k = {k}", "update t set g = g + {by} where k = {k}", "update t set g = -g where k = {k}",
                "update t set k = k + 5 where k = {k}; update t set k = k + {by} where k = {k} + 5", "update t set k = 1 where k = {k}; delete t where k = 1", "{back} update t set k = -k where k = {k}; update t set k = -k where k < 0",
                "{back} update t set g = -g where k = {k}; update t set g = -g where g < 0", "{back} delete t where k = {k}; insert t (k, g) values ({k}, {k})"),
            // A row put in again further back is one a scan passes by, as real's does.
            write => $"set xact_abort on; begin tran; {write.Replace("{back} ", "")}; {(write.StartsWith("{back}", StringComparison.Ordinal) && !(write.Contains("insert") && !world.KeepsPlaces) && world.Heads() ? "commit" : "rollback")}");
        var on = world.One("t.k = s.k", "t.g = s.k", "t.k = s.k and t.v >= 0");
        const string Join = "from t join (values ({k})) s (k) on ";
        var write = world.One(
            $"merge t using (values ({{k}})) s (k) on {on} when matched then update set v = v + 1", $"merge t using (values ({{k}}), (-1)) s (k) on {on} when matched then update set v = v + 1 when not matched and s.k > 0 then insert (k, g) values (0, 0)",
            $"merge t using (values ({{k}})) s (k) on {on} when matched then update set v = v + 1 output 0", $"merge t using (values ({{k}})) s (k) on {on} when matched then delete", $"merge t using (values ({{k}})) s (k) on {on} when matched then update set v = v + 1 when not matched by source and k < 0 then delete",
            $"update t set v = v + 1 {Join}{on}", $"delete t {Join}{on}", $"update t set v = v + 1 where exists (select * from (values ({{k}})) s (k) where {on})", "update tv set v = v + 1 where k = {k}", "update tv set v = v + 1 where g = {k}",
            "merge tv using (values ({k})) s (k) on tv.k = s.k when matched then update set v = v + 1", "update x set v = x.v + 1 from tv x join (values ({k})) s (k) on x.k = s.k", "with c as (select k, v from t where g > 0) delete c from c join (values ({k})) s (k) on c.k = s.k");
        // Counted and taken back, for the next to find its row.
        var counted = $"declare @n int; begin tran; {write}; set @n = @@rowcount; rollback; select @n";
        var counts = new List<int>();
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Reader(2, counts, counted)], () =>
            counts.Exists(static count => count != 1) ? $"{write} wrote {string.Join(", ", counts)} rows over {world.Shape}, beside {string.Join(" | ", writes)}" : null);
    }, rows: 3, rounds: 40);

    /// <summary>
    /// A row an open change has out of the range a read looks in, and its
    /// rollback puts back, is met there, though the read goes through its rows
    /// in another key's order, in which the row never moved.
    /// </summary>
    [TestMethod]
    public void RowsOutOfRangeAndBack_AreMetOnce() => Race(uniqueOnly: false, static world =>
    {
        var writes = Array.ConvertAll(
            world.Pick(4, "update t set g = -g where k = {k}", "update t set g = g + 1000 where k = {k}", "update t set v = -1 where k = {k}", "update t set g = g + 5 where k = {k}; update t set g = g - 95 where k = {k}"),
            static write => $"begin tran; {write}; rollback");
        var read = world.One("select k from t where g > 0 and g < 100", "select k from t where g > 0", "select k from t where g between 5 and 500 and v = 0", "select k from t with (repeatableread) where g > 0", "select k from t where g in (10, 20, 30)", "select k from t where g > 0 order by k");
        var found = new List<List<int>>();
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Reader(2, found, read)], () => world.Whole(found, writes, read));
    }, rows: 3, rounds: 40);

    /// <summary><see cref="RowsOutOfRangeAndBack_AreMetOnce"/> and <see cref="RolledBackWrites_NeverShow"/> for a cursor's fetches, one row after another.</summary>
    [TestMethod]
    public void Cursors_MeetRolledBackRowsOnce() => Race(uniqueOnly: false, static world =>
    {
        var writes = Array.ConvertAll(
            world.Pick(4, "update t set g = -g where k = {k}", "update t set g = g where k = {k}", "update t set g = g where k = {k}; delete t where k = {k}", "update t set g = g + 5 where k = {k}; update t set g = g - 95 where k = {k}", "update t set g = g + 1000 where k = {k}", "update t set v = v + 1 where k = {k}; update t set g = -g where k = {k}", "delete t where k = {k}", "update t set k = k + {by} where k = {k}", "delete t where k = {k}; insert t (k, g) values ({k}, {k})"),
            static write => $"begin tran; {write}; rollback");
        var cursor = $"{world.One("", "dynamic", "fast_forward", "keyset", "static", "scroll_locks", "dynamic scroll_locks")} for {world.One("select k from t where g > 0", "select k from t where g > 0 and g < 100", "select k from t", "select k from t where k > 0", "select k from t where g in (10, 20, 30)")}";
        var read = $"""
            set transaction isolation level {world.One("read committed", "repeatable read", "serializable")};
            declare @k int; declare @read table (k int); declare c cursor local {cursor}; open c; fetch c into @k;
            while @@fetch_status <> -1 begin if @@fetch_status = 0 insert @read values (@k); fetch c into @k end;
            select k from @read
            """;
        var found = new List<List<int>>();
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Reader(2, found, read)], () => world.Whole(found, writes, cursor));
    }, rows: 3, rounds: 20);

    /// <summary>Every row a committed increment says it wrote is one more, whichever way it found it.</summary>
    [TestMethod]
    public void Increments_AllLand() => Race(uniqueOnly: false, static world =>
    {
        var writes = world.Pick(
            3,
            "update t set v = v + 1", "update t set v = v + 1 where k = {k}", "update t set v = v + 1 where g >= {k}", "update t set v = v + 1 where k in ({k}, {j})", "update t set v = v + 1 where k = {k} or g = {j}", "update top (2) t set v = v + 1",
            "with c as (select top (2) * from t order by k) update c set v = v + 1", "with c as (select *, row_number() over (order by g desc) n from t) update c set v = v + 1 where n <= 2", "update t set v = t.v + 1 from t join (values ({k}), ({j})) s (k) on s.k = t.g",
            "merge t using (select {k} k) s on s.k = t.k when matched then update set v = t.v + 1;", "update t set v = v + 1 where v = (select min(v) from t)");
        var landed = new long[3];
        var sessions = Enumerable.Range(0, 3).Select(session =>
        {
            _ = world.Ask(session, "drop table if exists #n; create table #n (n int not null)");
            var commits = world.Heads() || world.Heads();
            var script = world.Script(session, $"declare @n int; begin tran; {writes[session].TrimEnd(';')}; set @n = @@rowcount; {(commits ? "commit" : "rollback")}; insert into #n values (@n)");
            return (Action)(() =>
            {
                script();
                landed[session] = commits ? world.Ask(session, "select isnull(max(n), 0) from #n")[0] : 0;
            });
        }).ToArray();
        return (sessions, Missing);

        string? Missing()
        {
            world.Landed += landed.Sum();
            var there = world.Ask(0, "select sum(v) from t")[0];
            return there == world.Landed ? null : $"{world.Landed} increments landed and {there} are there, after {string.Join(" | ", writes)}";
        }
    });

    /// <summary>
    /// A write of the whole table meets a row that moves ahead of it once,
    /// though it moves, and stays there, between the read of the row and the
    /// lock the write takes on it.
    /// </summary>
    [TestMethod]
    public void Writes_MeetAMovedRowOnce() => Race(uniqueOnly: false, static world =>
    {
        _ = world.Ask(0, "delete t; insert t (k, g) select value * 10, value * 10 from generate_series(1, 3)");
        var moves = world.Pick(2, "update t set g = g + {by} where k = {k}", "update t set g = g + 25 where k = {k}", "update t set g = -g where k = {k}", "update t set k = k + {by} where k = {k}");
        var write = world.One(
            "update t set v = v + 1", "update t set v = v + 1 where v >= 0", "update t set v = v + 1 output inserted.k into #k", "update top (9) t set v = v + 1",
            "delete t", "delete t where v >= 0", "delete t output deleted.k into #k", "delete top (9) t",
            "update t set v = t.v + 1 from t join (values (0)) s (z) on t.v >= s.z", "delete t from t join (values (0)) s (z) on t.v >= s.z", "with c as (select * from t) update c set v = c.v + 1 from c join (values (0)) s (z) on c.v >= s.z",
            "merge t using (values (0)) s (z) on t.v >= s.z when matched then update set v = t.v + 1;", "merge t using (values (0)) s (z) on t.v >= s.z when matched then delete;", "merge t using (values (-9)) s (z) on t.v = s.z when not matched by source then update set v = t.v + 1;");
        _ = world.Ask(2, "drop table if exists #k; create table #k (k int not null)");
        var written = 0;
        return ([UnlessRefused(() => world.Ask(0, $"{moves[0]}; select 0")), UnlessRefused(() => world.Ask(1, $"{moves[1]}; select 0")), UnlessRefused(() => written = world.Ask(2, $"{write.TrimEnd(';')}; select @@rowcount")[0])], Miscounted);

        string? Miscounted()
        {
            var there = world.Ask(0, "select 3 - count(*) + isnull(sum(v), 0) from t")[0];
            return there == written ? null : $"{written} rows written and {there} are over {world.Shape}, by {write}, beside {string.Join(" | ", moves)}";
        }

        // A deadlock's victim, or a move to a key taken, writes nothing.
        static Action UnlessRefused(Action act) => () =>
        {
            try
            {
                act();
            }
            catch (SimulatedSqlException refused) when (refused.Number is 1205 or 2601 or 2627)
            {
            }
        };
    }, rows: 3, rounds: 40);

    /// <summary>
    /// A write of a range of keys writes each of its rows once while others only
    /// move them further on inside it, past each other and past the one it waits
    /// for.
    /// </summary>
    [TestMethod]
    public void WritesOfARange_MeetEveryRowMovedOn() => Race(uniqueOnly: false, static world =>
    {
        _ = world.Ask(0, "delete t; insert t (k, g) select value * 10, value * 10 from generate_series(1, 4)");
        // Further on is down a descending key.
        var column = world.Shape.Contains("k desc") ? "g" : "k";
        var down = world.Shape.Contains($"{column} desc");
        string Fill(string sql) => (down ? sql.Replace("# + ", "# - ").Replace("# > 0", "# < 9000").Replace("between 1 and 9000", "between -9000 and 90") : sql).Replace("#", column);
        var moves = Array.ConvertAll(
            world.Pick(
                4,
                "update t set # = # + 100 where # = {k}", "update t set v = v where # = {k}; update t set # = # + 200 where # = {k}; update t set # = # + 100 where # = {j}", "update t set # = # + 13 where # = {k}",
                "update t set v = v where # = {j}; update t set # = # + 100 where # = {j}; update t set # = # + 107 where # = {k}", "update t set v = v where # = {k}"),
            move => $"set xact_abort on; begin tran; {Fill(move)}; commit");
        var write = Fill(world.One(
            "update t set v = t.v + 1 from t join (values (0)) s (z) on t.v >= s.z where t.# > 0", "update t set v = t.v + 1 from t join (values (0)) s (z) on t.v >= s.z where t.# between 1 and 9000", "delete t from t join (values (0)) s (z) on t.v >= s.z where t.# > 0",
            "update t set v = t.v + 1 from t cross apply (select t.v x) a where a.x >= 0 and t.# > 0", "with c as (select * from t where # > 0) update c set v = c.v + 1 from c join (values (0)) s (z) on c.v >= s.z",
            "update t set v = v + 1 where # > 0", "delete t where # > 0", "merge t using (values (0)) s (z) on t.v >= s.z and t.# > 0 when matched then update set v = t.v + 1;"));
        var counts = new List<int>();
        return ([world.Script(0, moves[0], moves[1]), world.Script(1, moves[2], moves[3]), world.Reader(2, counts, $"begin tran; {write.TrimEnd(';')}; declare @n int = @@rowcount; rollback; select @n")], () =>
            counts.Exists(static count => count != 4) ? $"{write} wrote {string.Join(", ", counts)} of 4 rows over {world.Shape}, beside {string.Join(" | ", moves)}" : null);
    }, rows: 4, rounds: 40);

    /// <summary>A SNAPSHOT increment lands or is refused for a conflict, and one that lands is there.</summary>
    [TestMethod]
    public void SnapshotIncrements_AllLand() => Race(uniqueOnly: false, static world =>
    {
        _ = world.Ask(0, "alter database current set allow_snapshot_isolation on");
        var writes = world.Pick(
            3,
            "update t set v = v + 1", "update t set v = v + 1 where k = {k}", "update t set v = v + 1 where g >= {k}", "update t set v = v + 1 where k between {k} and {j}", "update t set v = v + 1 output inserted.k into #k where k = {k}",
            "update t set v = v + 1 where k in ({k}, {j})", "update t set v = v + 1, g = g + {by} where g = {k}", "update top (2) t set v = v + 1", "with c as (select * from t) update c set v = v + 1 where k = {k}",
            "update t set v = v + 1 where v = (select min(v) from t)", "update t set v = t.v + 1 from t join (values ({k}), ({j})) s (k) on s.k = t.g", "update t set v = t.v + 1 from t join (values ({k})) s (k) on s.k = t.k",
            "with c as (select * from t where g > 0) update c set v = c.v + 1 from c join (values ({k}), ({j})) s (k) on s.k = c.k", "merge t using (values ({k}), ({j} + 1)) s (k) on s.k = t.k when matched then update set v = t.v + 1;",
            "merge t using (values ({k})) s (k) on s.k = t.g when matched then update set v = t.v + 1, g = t.g + {by};");
        var before = Total();
        var landed = new int[3];
        var sessions = Enumerable.Range(0, 3).Select(session =>
        {
            _ = world.Ask(session, $"drop table if exists #k; create table #k (k int not null); set transaction isolation level {(world.Heads() || world.Heads() ? "snapshot" : "read committed")}");
            var commits = world.Heads() || world.Heads();
            var looksFirst = world.Heads() ? "select @n = count(*) from t; " : "";
            return (Action)(() =>
            {
                try
                {
                    var written = world.Ask(session, $"declare @n int; begin tran; {looksFirst}{writes[session].TrimEnd(';')}; set @n = @@rowcount; {(commits ? "commit" : "rollback")}; select @n")[0];
                    landed[session] = commits ? written : 0;
                }
                catch (SimulatedSqlException refused) when (refused.Number is 1205 or 2601 or 3960)
                {
                    _ = world.Ask(session, "if @@trancount > 0 rollback");
                }
            });
        }).ToArray();
        return (sessions, () => Total() - before == landed.Sum() ? null : $"{landed.Sum()} increments landed and {Total() - before} are there over {world.Shape}, after {string.Join(" | ", writes)}");

        int Total() => world.Ask(0, "select sum(v) from t")[0];
    });

    /// <summary>Each row of a queue goes to one of the sessions that take from it, or stays.</summary>
    [TestMethod]
    public void QueuedRows_AreTakenOnce() => Race(uniqueOnly: false, static world =>
    {
        _ = world.Ask(0, "delete t; insert t (k, g) select value * 10, value * 10 from generate_series(1, 6)");
        var takes = world.Pick(
            3,
            "delete top (1) from t output deleted.k where v = 0", "delete top (2) from t with (readpast) output deleted.k where v = 0", "with c as (select top (1) * from t where v = 0 order by k) delete c output deleted.k",
            "with c as (select top (1) * from t with (rowlock, readpast) where v = 0 order by g) delete c output deleted.k", "with c as (select top (1) * from t with (updlock, readpast) where v = 0 order by k) update c set v = 1 output inserted.k",
            "with c as (select *, row_number() over (order by g) n from t where v = 0) update c set v = 1 output inserted.k where n = 1", "update top (1) t set v = 1 output inserted.k where v = 0", "delete top (1) from t output deleted.k where g > 0 and v = 0",
            "declare @k int; select top (1) @k = k from t with (updlock, holdlock) where v = 0 order by k; update t set v = 1 output inserted.k where k = @k", "update t set v = 1 output inserted.k where k = (select min(k) from t with (updlock, holdlock) where v = 0)");
        var taken = new List<int>[] { [], [], [] };
        var sessions = Enumerable.Range(0, 3).Select(session =>
        {
            var commits = world.Heads() || world.Heads();
            return (Action)(() =>
            {
                try
                {
                    List<int> took = [.. world.Ask(session, $"set xact_abort on; begin tran; {takes[session]}"), .. world.Ask(session, takes[session])];
                    _ = world.Ask(session, commits ? "commit" : "rollback");
                    if (commits)
                        taken[session] = took;
                }
                catch (SimulatedSqlException victim) when (victim.Number == 1205)
                {
                }
            });
        }).ToArray();
        return (sessions, Astray);

        string? Astray()
        {
            int[] all = [.. taken.SelectMany(static took => took), .. world.Ask(0, "select k from t where v = 0")];
            return all.Order().SequenceEqual([10, 20, 30, 40, 50, 60])
                ? null
                : $"taken {string.Join(" and ", taken.Select(static took => $"[{string.Join(' ', took)}]"))}, and with what is left [{string.Join(' ', all.Order())}] over {world.Shape}, by {string.Join(" | ", takes)}";
        }
    });

    /// <summary>
    /// Sessions that each take a queue's least key in one statement never
    /// deadlock, whatever their level, since each reads that key for update
    /// (<c>Selection.FindsByOwnKeyEnd</c>): 0 in some 1,200 at SERIALIZABLE on
    /// real (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void LeastKeys_AreTakenWithoutDeadlock() => Race(uniqueOnly: true, static world =>
    {
        // A queue run dry in between, as often as not.
        _ = world.Ask(0, $"delete t; {world.Fill}; delete t where k > {world.Any(["0", "10", "30", "1000"])}");
        var level = world.Any(["serializable", "repeatable read", "read committed"]);
        var take = world.Any(["delete t where k = (select min(k) from t)", "delete t output deleted.k where k = (select min(k) from t where v = 0)", "update t set v = 1 where k = (select min(k) from t where v = 0)", "merge t using (select min(k) mk from t) s on t.k = s.mk when matched then delete;", "delete t from t join (select min(k) mk from t) s on s.mk = t.k", "begin tran; declare @k int = (select min(k) from t with (updlock)); delete t where k = @k; commit", "update t set v = v + 1 where k = (select max(k) from t)", "update t set v = v + 1 where k = (select min(k) from t)", "merge t using (select max(k) mk from t) s on t.k = s.mk when matched then update set v = v + 1;",
            "with c as (select top (1) * from t order by k) delete c", "delete q from (select top (2) * from t order by k) q", "update q set v = v + 1 from (select top (2) * from t order by k) q", "with c as (select top (2) * from t where v = 0 order by k) update c set v = 1"]);
        if (world.Heads() && !take.StartsWith("begin", StringComparison.Ordinal))
            take = $"begin tran; {take}; commit";
        string? deadlock = null;
        var (added, below) = (900, 10);
        var (atEnd, looks) = (world.Heads(), world.Heads());
        string Adds(int key) => looks
            ? $"if not exists (select * from t with (updlock, holdlock) where k = {key}) insert t (k, g) values ({key}, {key})"
            : $"insert t (k, g) values ({key}, {key})";
        return ([.. Enumerable.Range(0, 5).Select(session => (Action)(() =>
        {
            for (var i = 0; i < 3; i++)
            {
                try
                {
                    // The last two add to the queue meanwhile, at one end of it.
                    _ = world.Ask(session, $"set transaction isolation level {level}; {(session < 3 ? take : Adds(atEnd ? ++added : --below))}");
                }
                catch (SimulatedSqlException victim) when (victim.Number == 1205)
                {
                    deadlock ??= $"a deadlock at {level} over {world.Shape}, of sessions that each {take}";
                }
            }
        }))], () => deadlock);
    }, sessions: 5);

    /// <summary>
    /// A SERIALIZABLE transaction that read the least or greatest key, and took
    /// it or left it, meets none past it afterwards: the range it locked stays
    /// with a key it deleted, as it does with real's ghost (probed 2026-12-29
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void SerializableEnds_Hold() => Race(uniqueOnly: true, static world =>
    {
        _ = world.Ask(0, $"delete t; {world.Fill}");
        var least = world.Heads();
        var end = least ? "min" : "max";
        var find = world.Any([$"select {end}(k) from t", $"select top (1) k from t order by k{(least ? "" : " desc")}", $"select {end}(k) from t where k > 1"]);
        var take = world.Any(
        [
            $"delete t output deleted.k where k = (select {end}(k) from t)", $"merge t using (select {end}(k) mk from t) s on t.k = s.mk when matched then delete output deleted.k;",
            $"declare @k int = (select {end}(k) from t); delete t output deleted.k where k = @k", $"{find}; select 0 where 1 = 0", $"update t set k = 5000 - k output deleted.k where k = (select {end}(k) from t)",
        ]);
        string? wrong = null;
        var (above, below) = (900, 10);
        return ([.. Enumerable.Range(0, 3).Select(session => (Action)(() =>
        {
            try
            {
                if (session != 0)
                {
                    for (var i = 0; i < 3; i++)
                        _ = world.Ask(session, $"insert t (k, g) values ({(least ? --below : ++above)}, {(least ? below : above)})");
                    return;
                }
                var taken = world.Ask(0, $"set transaction isolation level serializable; begin tran; {take}");
                var met = world.Ask(0, find);
                var again = world.Ask(0, $"{find}; commit; set transaction isolation level read committed");
                if (!met.SequenceEqual(again) || (taken is [var first, ..] && met is [var next] && (least ? next < first : next > first && next < 4000)))
                    wrong = $"{take} took {string.Join(", ", taken)}, then {find} found {string.Join(", ", met)} and {string.Join(", ", again)} over {world.Shape}";
            }
            catch (SimulatedSqlException victim) when (victim.Number == 1205)
            {
                if (session == 0)
                    _ = world.Ask(0, "if @@trancount > 0 rollback; set transaction isolation level read committed");
            }
        }))], () => wrong);
    });

    /// <summary>
    /// A range a SERIALIZABLE transaction read, either way, reads the same
    /// again though its bound was a key that others deleted, moved and inserted
    /// beside as it was being read.
    /// </summary>
    [TestMethod]
    public void SerializableBounds_Hold() => Race(uniqueOnly: false, static world =>
    {
        _ = world.Ask(0, $"delete t; {world.Fill}");
        var bound = int.Parse(world.One("{k}"), CultureInfo.InvariantCulture);
        var column = world.Any(["k", "g"]);
        var range = world.Any([$"between 5 and {bound}", $"<= {bound}", $"between {bound} and 45", $">= {bound}", $"< {bound}", $"> {bound}"]);
        var read = $"select k from t where {column} {range} order by {column}{(world.Heads() ? " desc" : "")}";
        string Write() => world.Any(
        [
            $"delete t where k = {bound}", $"delete t where g = {bound}", $"delete t where k = {bound}; insert t (k, g) values ({bound - 5}, {bound - 5})",
            $"insert t (k, g) values ({bound - 3}, {bound - 3})", $"insert t (k, g) values ({bound + 3}, {bound + 3})", $"insert t (k, g) values ({bound + 2}, {bound})", $"insert t (k, g) values ({bound - 2}, {bound})", $"update t set k = k + 1, g = g + 1 where k = {bound}", $"update t set k = k - 1, g = g - 1 where k = {bound}",
        ]);
        var writes = Enumerable.Range(0, 4).Select(_ => Write()).ToArray();
        List<int>? first = null, second = null;
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), ReadTwice], () =>
            first is not null && second is not null && !first.SequenceEqual(second) ? $"{read} read [{string.Join(' ', first)}] and then [{string.Join(' ', second)}] over {world.Shape}, beside {string.Join(" | ", writes)}" : null);

        void ReadTwice()
        {
            try
            {
                first = world.Ask(2, $"set transaction isolation level serializable; begin tran; {read}");
                second = world.Ask(2, read);
                _ = world.Ask(2, "commit");
            }
            catch (SimulatedSqlException victim) when (victim.Number == 1205)
            {
            }
        }
    });

    /// <summary>What a SERIALIZABLE transaction read it reads again, no row gone, changed or come in.</summary>
    [TestMethod]
    public void SerializableReads_Repeat() => Race(uniqueOnly: false, static world =>
    {
        _ = world.Ask(0, $"delete t; {world.Fill}");
        var writes = Array.ConvertAll(
            world.Pick(
                4,
                "delete t where k = {k}", "insert t (k, g) values ({k} + 5, {k} + 5)", "insert t (k, g) values ({k} - 5, {k} + 500)", "update t set k = k + {by} where k = {k}", "update t set g = g + {by} where k = {k}", "delete t where g >= {k}",
                "delete t where k = {k}; insert t (k, g) values ({k}, {k})", "insert t (k, g) select {k} + 1, {k} + 1 where not exists (select 1 from t where k = {k} + 1)", "update t set v = 1 - v where k = {k}", "update t set v = 1 - v where g >= {k}"),
            write => $"set xact_abort on; begin tran; {write}; {(world.Heads() ? "commit" : "rollback")}");
        // Some read by what the writes change alone, turning rows away that may come to pass.
        var where = world.One("g = {k}", "g > {k}", "g between {k} and {j}", "g in ({k}, {j})", "k > {k}", "k = {k}", "k > {k} and v = 1", "g > {k} and v = 1", "g > {k} and k <> {j}", "g = {k}.0", "g > {k}.5 and v = 0", "g = {k} or k = {j}");
        var read = world.One(
            "select k from t", "select k from t where k = {k} + 5", "select k from t order by k desc", "select top (2) k from t where k > {k} order by k", "select top (2) k from t order by g", "select count(*) from t where k in ({k}, {j})",
            "select isnull(max(k), 0) from t", "select isnull(min(g), 0) from t where k >= {k}", $"select k from t where {where}", $"select k from t where {where}", $"select k from t where {where} order by g desc, k desc", $"select k from t with (updlock) where {where}",
            $"select k from t with (xlock) where {where}", $"update t set v = v output inserted.k where {where}", $"update t set v = v output inserted.k where {where}");
        // What a write read, a SELECT reads again.
        var again = read.StartsWith("update", StringComparison.Ordinal) ? $"select k from t where {where}" : read;
        var found = new List<List<int>>();
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), ReadTwice], () =>
            found is [var first, var second] && !first.Order().SequenceEqual(second.Order()) ? $"{read} read [{string.Join(' ', first)}] and then [{string.Join(' ', second)}] over {world.Shape}, beside {string.Join(" | ", writes)}" : null);

        void ReadTwice()
        {
            try
            {
                found.Add(world.Ask(2, $"set transaction isolation level serializable; begin tran; {read}"));
                found.Add(world.Ask(2, again));
                _ = world.Ask(2, "commit");
            }
            catch (SimulatedSqlException victim) when (victim.Number == 1205)
            {
            }
        }
    });

    /// <summary>
    /// A SERIALIZABLE <c>TOP</c> that stops among rows sharing a key reads the
    /// same of them again, though others came to the key as it was being read.
    /// </summary>
    [TestMethod]
    public void SerializableTies_Repeat() => Race(uniqueOnly: false, static world =>
    {
        _ = world.Ask(0, $"delete t; {world.Fill}");
        var key = world.One("{k}");
        var writes = Enumerable.Range(0, 2).Select(_ => world.One($"update t set g = {key} where k = {{k}}", $"update t set g = {key} where k < {{k}}", $"update t set c = 1 where k = {{k}}")).ToArray();
        var column = world.Any(["g", "g", "c"]);
        var read = $"select top ({world.Any(["1", "2", "3"])}) k from t order by {column}{(world.Heads() ? " desc" : "")}";
        List<int>? first = null, second = null;
        return ([world.Script(0, writes[0]), world.Script(1, writes[1]), ReadTwice], () =>
            first is not null && second is not null && !first.SequenceEqual(second) ? $"{read} read [{string.Join(' ', first)}] and then [{string.Join(' ', second)}] over {world.Shape}, beside {string.Join(" | ", writes)}" : null);

        void ReadTwice()
        {
            try
            {
                first = world.Ask(2, $"set transaction isolation level serializable; begin tran; {read}");
                second = world.Ask(2, read);
                _ = world.Ask(2, "commit");
            }
            catch (SimulatedSqlException victim) when (victim.Number == 1205)
            {
            }
        }
    });

    /// <summary>Of sessions that each add to a key's row or insert it, none fails for another's having come first, and each counts.</summary>
    [TestMethod]
    public void Upserts_AllLand() => Race(uniqueOnly: true, static world =>
    {
        _ = world.Ask(0, "delete t where k % 20 = 0");
        var key = world.One("20", "{k}");
        var writes = world.Pick(
            3,
            "merge t with (holdlock) using (select {k} k) s on s.k = t.k when matched then update set v = t.v + 1 when not matched then insert (k, g, v) values (s.k, s.k, 1)",
            "if exists (select 1 from t with (updlock, holdlock) where k = {k}) update t set v = v + 1 where k = {k} else insert t (k, g, v) values ({k}, {k}, 1)",
            "update t with (serializable) set v = v + 1 where k = {k}; if @@rowcount = 0 insert t (k, g, v) values ({k}, {k}, 1)",
            "insert t (k, g, v) select {k}, {k}, 0 where not exists (select 1 from t with (updlock, serializable) where k = {k}); update t set v = v + 1 where k = {k}");
        // On one key each, and mostly the same.
        writes = Array.ConvertAll(writes, write => Regex.Replace(write, @"\b\d+0\b", world.Heads() || world.Heads() ? key : world.One("{k}")));
        var before = Total();
        var landed = new bool[3];
        var sessions = Enumerable.Range(0, 3).Select(session =>
        {
            var commits = world.Heads() || world.Heads();
            return (Action)(() =>
            {
                try
                {
                    _ = world.Ask(session, $"set xact_abort on; begin tran;\n{writes[session]};");
                    _ = world.Ask(session, commits ? "commit" : "rollback");
                    landed[session] = commits;
                }
                catch (SimulatedSqlException victim) when (victim.Number == 1205)
                {
                }
            });
        }).ToArray();
        return (sessions, () => Total() - before == landed.Count(static one => one) ? null : $"{landed.Count(static one => one)} landed and {Total() - before} are there over {world.Shape}, after {string.Join(" | ", writes)}");

        int Total() => world.Ask(0, "select isnull(sum(v), 0) from t")[0];
    });

    /// <summary>
    /// Sessions that each look a key up under a lock, insert it when it isn't
    /// there and delete it again never deadlock, as on real, whose
    /// locks they queue for in one order (Orleans' grain directory), with the
    /// key apart from the clustered one as with it the same, where they all go
    /// about it alike (72 mixes of shape, level, keys and idiom, probed
    /// 2026-12-29 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Registrations_NeverDeadlock() => Race(uniqueOnly: true, static world =>
    {
        string? deadlock = null;
        string[] idioms =
        [
            "begin tran; if not exists (select 1 from t with (updlock, holdlock) where k = {k}) insert t (k, g) values ({k}, {k}); commit",
            "begin tran; if exists (select 1 from t with (updlock, holdlock) where k = {k}) update t set v = v + 1 where k = {k} else insert t (k, g) values ({k}, {k}); commit",
            "merge t with (holdlock) using (select {k} k) s on s.k = t.k when matched then update set v = t.v + 1 when not matched then insert (k, g, v) values (s.k, s.k, 1)",
            "begin tran; update t with (updlock, serializable) set v = v + 1 where k = {k}; if @@rowcount = 0 insert t (k, g) values ({k}, {k}); commit",
            "begin tran; declare @v int = (select v from t with (updlock) where k = {k}); delete t where k = {k}; commit",
        ];
        var delete = "delete t where k = {k}";
        // Different ones do deadlock on real over a key apart from the clustered one.
        if (world.Shape.Contains("nonclustered"))
            idioms = [world.Any(idioms)];
        // All on one key, or each on its own.
        if (world.Heads())
        {
            var key = world.One("{k}");
            idioms = Array.ConvertAll(idioms, idiom => idiom.Replace("{k}", key));
            delete = delete.Replace("{k}", key);
        }
        var writes = world.Pick(10, idioms);
        for (var i = 0; i < writes.Length; i++)
        {
            if (world.Heads())
                writes[i] = world.One(delete);
        }
        var level = world.Heads() ? "serializable" : "read committed";
        return ([.. Enumerable.Range(0, 5).Select(session => (Action)(() =>
        {
            foreach (var write in writes.Where((_, i) => i % 5 == session))
            {
                try
                {
                    _ = world.Ask(session, $"set xact_abort on; set transaction isolation level {level}; {write};");
                }
                catch (SimulatedSqlException victim) when (victim.Number == 1205)
                {
                    deadlock ??= $"a deadlock at {level} over {world.Shape}, beside {string.Join(" | ", writes)}";
                }
            }
        }))], () => deadlock);
    }, sessions: 5);

    /// <summary>
    /// A SNAPSHOT transaction that looks a key up under a range lock, before
    /// it has read anything else, then sees the row it found: the lock is had
    /// once whoever wrote the row is done, and the snapshot fixed after it.
    /// </summary>
    [TestMethod]
    public void SnapshotUpserts_SeeWhatTheyFound() => Race(uniqueOnly: true, static world =>
    {
        _ = world.Ask(0, "alter database current set allow_snapshot_isolation on");
        var hint = world.Any(["xlock, holdlock", "updlock, holdlock", "holdlock", "updlock, serializable"]);
        var key = world.One("{k}");
        string? blind = null;
        var writes = Enumerable.Range(0, 9).Select(_ => world.Heads()
            ? $"if exists (select 1 from t with ({hint}) where k = {key}) begin update t set v = v + 1 where k = {key}; select @@rowcount end else begin insert t (k, g) values ({key}, {key}); select 1 end"
            : $"delete t where k = {key}; select 1").ToArray();
        return ([.. Enumerable.Range(0, 3).Select(session => (Action)(() =>
        {
            foreach (var write in writes.Where((_, i) => i % 3 == session))
            {
                try
                {
                    _ = world.Ask(session, "set transaction isolation level snapshot; begin tran");
                    if (world.Ask(session, $"{write}; commit") is [0])
                        blind ??= $"an upsert under {hint} found the key and updated nothing over {world.Shape}, beside {string.Join(" | ", writes)}";
                }
                catch (SimulatedSqlException refused) when (refused.Number is 1205 or 2601 or 2627 or 3960)
                {
                    _ = world.Ask(session, "if @@trancount > 0 rollback");
                }
            }
        }))], () => blind);
    });

    /// <summary>No two rows end with one key, whether an index finds it or it takes a scan, over a computed column or with a NULL in it.</summary>
    [TestMethod]
    public void Keys_StayUnique() => Race(uniqueOnly: true, static world =>
    {
        _ = world.Ask(0, $"""
            drop table if exists u;
            create table u (i int not null identity primary key, a int null, b as a + 1, c int not null default 0, {world.One("unique (b)", "index ub unique (b)", "index ub unique (b) where c = 0", "unique (a)", "unique (a, c)", "unique (c, b)")});
            insert u (a) select k from t
            """);
        var writes = Array.ConvertAll(
            world.Pick(
                5,
                "insert u (a) values ({k})", "delete u where a = {k}", "update u set a = {j} where a = {k}", "delete u where a = {k}; insert u (a) values ({k})", "insert u (a) values (null)", "update u set a = null where a = {k}", "delete u where a is null",
                "update u set a = {k} where a is null", "delete u; insert u (a) values ({k}), (null)"),
            write => $"set xact_abort on; begin tran; {write}; {(world.Heads() ? "commit" : "rollback")}");
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Script(2, writes[4])], () =>
            world.Ask(0, "select isnull(a, 0) from u group by a having count(*) > 1") is { Count: not 0 } twice ? $"two rows have [{string.Join(' ', twice)}] after {string.Join(" | ", writes)}" : null);
    }, rows: 3);

    /// <summary>No child is left naming a parent that isn't there, whichever was written first and whatever came of it.</summary>
    [TestMethod]
    public void Children_KeepTheirParents() => Race(uniqueOnly: true, static world =>
    {
        _ = world.Ask(0, $"""
            if object_id('p') is null
                create table p (k int not null primary key);
            drop table if exists c;
            create table c (i int not null identity primary key, p int null references p {world.One("", "on delete cascade on update cascade", "on delete set null on update set null")}, v int not null default 0, index ip (p));
            delete p;
            insert p select k from t;
            insert c (p) select k from t
            """);
        string[] ofChildren = ["delete c where p = {k}", "insert c (p) values ({k})", "update c set p = {k} where p = {j}", "update c set v = v + 1 where p = {k}", "delete c where p = {k}; insert c (p) values ({k})"];
        string[] ofParents = ["delete p where k = {k}", "update p set k = k + {by} where k = {k}", "delete p where k = {k}; insert p values ({k})", "insert p values ({k} + 5); insert c (p) values ({k} + 5)", "delete c where p = {k}; delete p where k = {k}"];
        var writes = Array.ConvertAll(
            [world.One(ofChildren), world.One(ofChildren), world.One(ofParents), world.One(ofParents), world.One([.. ofChildren, .. ofParents])],
            write => $"set xact_abort on; begin tran; {write}; {(world.Heads() ? "commit" : "rollback")}");
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Script(2, writes[4])], () =>
            world.Ask(0, "select p from c where p is not null and not exists (select 1 from p where p.k = c.p)") is { Count: not 0 } orphans ? $"children of [{string.Join(' ', orphans)}], which aren't there, after {string.Join(" | ", writes)}" : null);
    }, rows: 3);

    /// <summary><see cref="Children_KeepTheirParents"/> for the edges of a graph and their nodes.</summary>
    [TestMethod]
    public void Edges_KeepTheirNodes() => Race(uniqueOnly: true, static world =>
    {
        _ = world.Ask(0, $"""
            drop table if exists e;
            if object_id('n') is null
                create table n (k int not null primary key) as node;
            create table e (v int not null default 0, constraint ec connection (n to n) {world.One("", "on delete cascade")}) as edge;
            delete n;
            insert n (k) select k from t;
            insert e ($from_id, $to_id, v) select a.$node_id, b.$node_id, a.k from n a join n b on b.k = a.k % 30 + 10
            """);
        var writes = Array.ConvertAll(
            [world.One("delete e where v = {k}", "delete e"), world.One("delete e where v = {k}", "update e set v = v + 1 where v = {k}"), world.One("delete n where k = {k}", "delete n where k <> {k}"), world.One("delete n where k = {k}", "delete e where v = {k}; delete n where k = {k}"),
                world.One("delete e where v = {k}", "insert e ($from_id, $to_id) select a.$node_id, b.$node_id from n a, n b where a.k = {k} and b.k = {j}")],
            write => $"set xact_abort on; begin tran; {write}; {(world.Heads() ? "commit" : "rollback")}");
        return ([world.Script(0, writes[0], writes[1]), world.Script(1, writes[2], writes[3]), world.Script(2, writes[4])], () =>
            world.Ask(0, "select v from e where not exists (select 1 from n where n.$node_id = e.$from_id) or not exists (select 1 from n where n.$node_id = e.$to_id)") is { Count: not 0 } loose ? $"edges [{string.Join(' ', loose)}] of nodes that aren't there, after {string.Join(" | ", writes)}" : null);
    }, rows: 3);

    /// <summary>The same seed gives the same order, and so finds the same failure again.</summary>
    [TestMethod]
    public void ASeed_RunsTheSameEveryTime()
    {
        for (var seed = 0; seed < 40; seed++)
            AreEqual(Trace(seed), Trace(seed), $"seed {seed}");

        static (int, ulong) Trace(int seed)
        {
            using var world = new World(seed, 2, uniqueOnly: false);
            var outcome = RaceSchedule.Run(seed, 100, world.Script(0, "begin tran; delete t where k = 30; insert t (k, g) values (30, 30); commit"), world.Reader(1, []));
            return (outcome.Steps, outcome.Trace);
        }
    }
}
#endif
