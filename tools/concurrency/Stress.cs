using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using SqlServerSimulator;

namespace ConcurrencyRunner;

/// <summary>
/// The <c>stress</c> mode: sessions running random statements at once, in
/// process, each checked against a rule that holds whatever the interleaving.
/// The seed fixes what each session runs, not how the sessions interleave.
/// </summary>
internal static class Stress
{
    private const int Rows = 40;
    private const int MovedRows = 200;
    private const int StillRows = 200;
    private const int SharedRows = 300;

    private static readonly string[] IsolationLevels = ["read committed", "repeatable read", "serializable"];

    public static int Run(int seconds, int seed)
    {
        Console.WriteLine($"stress for {seconds} s, seed {seed}");
        // A third of the time goes to this rule by itself, its cursors left out:
        // beside everything else its sessions run too seldom at once to meet
        // between a read's steps.
        var alone = new StressRun(seconds / 3, seed);
        RolledBackWritesNeverShow(alone, withCursors: false);
        var failed = alone.Finish();
        var run = new StressRun(seconds - (seconds / 3), seed);
        RolledBackWritesNeverShow(run, withCursors: true);
        MovedRowsStaySorted(run);
        KeysPutBackAreMet(run);
        JobsAreHandedOutOnce(run);
        var increments = IncrementsAllLand(run);
        KeysStayUnique(run);
        SerializableReadsRepeat(run);
        var written = CascadesKeepUp(run);
        var letGo = SharedConnectionServesEach(run);
        failed += run.Finish(written, increments, letGo);
        Console.WriteLine(failed == 0 ? "every rule held" : $"{failed} failures");
        return failed == 0 ? 0 : 1;
    }

    // Writers here only ever roll back, so every read at READ COMMITTED or
    // above returns the whole table, in order where it asks for one.
    private static void RolledBackWritesNeverShow(StressRun run, bool withCursors)
    {
        string[] writes =
        [
            "delete {t} where k = {k}",
            "delete {t} where k <= 60",
            "delete {t} where k = {k}; insert {t} (k, v) values ({k}, {k})",
            "update {t} set k = k + 5 where k = {k}",
            "update {t} set k = k + 5 where k = {k}; update {t} set k = k + 26 where k = {k} + 5",
            "update {t} set k = k + 5 where k = {k}; delete {t} where k = {k} + 5",
            "update {t} set v = v + 5 where k = {k}; update {t} set v = v - 95 where k = {k}",
            "update {t} set v = v + 1 where k = {k}; delete {t} where k = {k}",
            "insert {t} (k, v) values ({k} + 3, {k} + 3)",
            "save tran s; update {t} set k = k + 4 where k = {k}; rollback tran s; delete {t} where k = {k}",
        ];
        string[] reads =
        [
            "select k from {t}",
            "select k from {t} where k > 0",
            "select k from {t} where v > 0",
            "select k from {t} with (updlock) where v % 10 = 0",
            "select k from {t} order by k",
            "select k from {t} order by k desc",
            "select v from {t} order by v",
            "select k from {t} where k > 0 order by k",
            "select top 40 k from {t} order by k",
        ];
        (string Kind, bool InOrder)[] cursors =
        [
            ("for select k from {t}", false),
            ("for select k from {t} where v > 0", false),
            ("for select k from {t} order by k", true),
            ("fast_forward for select k from {t}", false),
            ("scroll_locks for select k from {t}", false),
            ("static for select k from {t} order by k", true),
            ("keyset for select k from {t} where k > 0", false),
        ];
        string[] rekeys =
        [
            "update {t} set c = c where k = {k}",
            "update {t} set c = 2 where k = {k}",
            "update {t} set c = c where k = {k}; delete {t} where k = {k}",
            "save tran s; update {t} set c = c where k <= 60; rollback tran s; update {t} set c = 0 where k = {k}",
        ];
        // A narrow clustered table, one spread over pages a delete can empty,
        // a heap, and one whose rows share few clustered keys.
        (string Table, string Key, int Width)[] tables =
            [("narrow", "primary key", 100), ("wide", "primary key", 3000), ("heap", "", 100), ("shared", ", c int not null default 1, index cx clustered (c)", 1000)];
        foreach (var (table, key, width) in tables)
        {
            var changes = table == "shared" ? [.. writes, .. rekeys, .. rekeys] : writes;
            run.Setup($"create table {table} (k int not null {key}, v int not null, p char({width}) not null default 'x', index ix (v)); insert {table} (k, v) select value * 10, value * 10 from generate_series(1, {Rows})");
            for (var i = 0; i < 2; i++)
            {
                run.Start($"writer of {table}", (connection, random) =>
                    Execute(connection, $"begin tran; {Pick(changes, random).Replace("{t}", table).Replace("{k}", $"{random.Next(1, Rows + 1) * 10}")}; rollback"));
            }
            run.Start($"reader of {table}", (connection, random) =>
            {
                var read = Pick(reads, random).Replace("{t}", table);
                var level = Pick(IsolationLevels, random);
                var values = Query(connection, $"set transaction isolation level {level}; {read}");
                if (!read.Contains("order by", StringComparison.Ordinal))
                    values.Sort();
                var whole = Enumerable.Range(1, Rows).Select(static row => row * 10);
                run.Check(
                    values.SequenceEqual(read.EndsWith("desc", StringComparison.Ordinal) ? whole.Reverse() : whole),
                    () => $"[{level}] {read}: {values.Count} of {Rows} rows, {Unlike(values, [.. whole])}");
            });
            if (!withCursors)
                continue;
            // A cursor's fetches read as the reads do, one row after another.
            run.Start($"cursor over {table}", (connection, random) =>
            {
                var (kind, inOrder) = Pick(cursors, random);
                var level = Pick(IsolationLevels, random);
                var values = Query(connection, $"set transaction isolation level {level}; declare @k int, @n int = 0; declare @read table (n int, k int); declare c cursor local {kind.Replace("{t}", table)}; open c; fetch c into @k; while @@fetch_status <> -1 begin if @@fetch_status = 0 insert @read values (@n, @k); set @n += 1; fetch c into @k end; select k from @read order by n");
                if (!inOrder)
                    values.Sort();
                var whole = Enumerable.Range(1, Rows).Select(static row => row * 10);
                run.Check(values.SequenceEqual(whole), () => $"[{level}] {kind.Replace("{t}", table)}: {values.Count} of {Rows} rows, {Unlike(values, [.. whole])}");
            });
        }
    }

    // Rows whose keys move and commit, among as many that never do: a read may
    // miss one that moves behind it, and at READ COMMITTED may meet one again
    // that moves ahead, but returns what it returns in order and each row that
    // stays put once; at REPEATABLE READ no row comes twice, and at SERIALIZABLE
    // they are all there.
    private static void MovedRowsStaySorted(StressRun run)
    {
        string[] moves =
        [
            "update moved set k = {to} where id = {id}",
            "update moved set v = {to} where id = {id}",
            "begin tran; update moved set k = {to} where id = {id}; update moved set v = {to} where id = {id}; commit",
            "begin tran; update moved set v = 0 where id = {id}; update moved set v = {to} where id = {id}; commit",
            "begin tran; update moved set k = {to} where id = {id}; rollback",
            "set xact_abort on; begin tran; delete moved where id = {id}; if @@rowcount = 1 insert moved values ({to}, {id}, {to}); commit",
        ];
        string[] reads =
        [
            "select k from moved order by k",
            "select k from moved order by k desc",
            "select v from moved order by v",
            "select v from moved order by v desc",
            "select k from moved where k > 100 order by k",
            "select top 50 v from moved order by v",
        ];
        run.Setup($"create table moved (k int not null primary key, id int not null, v int not null, index ix (v)); insert moved select value * 10, value, value * 10 from generate_series(1, {MovedRows}); insert moved select value * 10 + 5, {MovedRows} + value, value * 10 + 5 from generate_series(1, {StillRows})");
        for (var i = 0; i < 2; i++)
        {
            run.Start("mover", (connection, random) =>
                Execute(connection, Pick(moves, random).Replace("{to}", $"{(random.Next(1, MovedRows + 1) * 10) + random.Next(5)}").Replace("{id}", $"{random.Next(1, MovedRows + 1)}")));
            run.Start("reader of moved", (connection, random) =>
            {
                var read = Pick(reads, random);
                var level = Pick(IsolationLevels, random);
                var values = Query(connection, $"set transaction isolation level {level}; {read}");
                run.Check(values.SequenceEqual(read.EndsWith("desc", StringComparison.Ordinal) ? values.OrderDescending() : values.Order()), () => $"[{level}] {read}: out of order");
                // The rows that stay put end in 5, and no other ever does.
                var still = values.FindAll(static value => value % 10 == 5);
                run.Check(still.Distinct().Count() == still.Count, () => $"[{level}] {read}: a row that stays put came twice");
                if (read.StartsWith("select k", StringComparison.Ordinal) && level != "read committed")
                    run.Check(values.Distinct().Count() == values.Count, () => $"[{level}] {read}: a row twice");
                if (read.Contains("top", StringComparison.Ordinal))
                    return;
                run.Check(still.Count == (read.Contains("where", StringComparison.Ordinal) ? StillRows - 9 : StillRows), () => $"[{level}] {read}: {still.Count} of the {StillRows} rows that stay put");
                if (level == "serializable" && !read.Contains("where", StringComparison.Ordinal))
                    run.Check(values.Count == MovedRows + StillRows, () => $"[{level}] {read}: {values.Count} of {MovedRows + StillRows} rows");
            });
        }
    }

    // Keys here are only ever deleted by a transaction that puts them back, so
    // each is there whenever a read comes to it, wherever its row is by then,
    // its place in either index the same: none misses one or meets it twice.
    private static void KeysPutBackAreMet(StressRun run)
    {
        string[] reads =
        [
            "select k from {t}",
            "select k from {t} where v >= 0",
            "select k from {t} order by k",
            "select k from {t} order by v",
            "select r.k from {t} r join {t} s on s.k = r.k",
            "select r.k from {t} r cross apply (select k from {t} where k = r.k) s",
            "select k from {t} where k between 1 and 100",
            "select k from {t} where v in (select value from generate_series(1, 40))",
            "select k from {t} where k > 0 order by v desc",
        ];
        string[] cursors = ["", "dynamic", "fast_forward", "keyset", "static", "scroll_locks", "keyset scroll_locks"];
        string[] tables = ["restored", "restoreddown"];
        run.Setup($"create table restored (k int not null primary key, v int not null, index ix (v)); insert restored select value, value from generate_series(1, {Rows})");
        run.Setup($"create table restoreddown (k int not null, v int not null, primary key (k desc), index ix (v desc)); insert restoreddown select value, value from generate_series(1, {Rows})");
        for (var i = 0; i < 3; i++)
        {
            run.Start("restorer", (connection, random) =>
            {
                var k = random.Next(1, Rows + 1);
                var table = Pick(tables, random);
                Execute(connection, $"set xact_abort on; begin tran; delete {table} where k = {k}; insert {table} values ({k}, {k}); commit");
            });
        }
        run.Start("reader of restored", (connection, random) =>
        {
            var read = Pick(reads, random).Replace("{t}", Pick(tables, random));
            var level = Pick(IsolationLevels, random);
            var values = Query(connection, $"set transaction isolation level {level}; {read}");
            values.Sort();
            var whole = Enumerable.Range(1, Rows);
            run.Check(values.SequenceEqual(whole), () => $"[{level}] {read}: {values.Count} of {Rows} keys, {Unlike(values, [.. whole])}");
        });
        for (var i = 0; i < 2; i++)
        {
            run.Start("cursor over restored", (connection, random) =>
            {
                var read = $"{Pick(cursors, random)} for {Pick(reads, random).Replace("{t}", Pick(tables, random))}";
                var values = Query(connection, $"declare @k int; declare @read table (n int identity, k int); declare c cursor local {read}; open c; fetch c into @k; while @@fetch_status <> -1 begin if @@fetch_status = 0 insert @read (k) values (@k); fetch c into @k end; close c; deallocate c; select k from @read order by n");
                values.Sort();
                var whole = Enumerable.Range(1, Rows);
                run.Check(values.SequenceEqual(whole), () => $"{read}: {values.Count} of {Rows} keys, {Unlike(values, [.. whole])}");
            });
        }
    }

    // Workers taking jobs off a queue by one kind of cursor, each deleting the
    // row it fetched: none gets a row that is no longer there, two never get
    // the same, and as they lock in one order none is a deadlock's victim.
    private static void JobsAreHandedOutOnce(StressRun run)
    {
        string[] cursors = ["dynamic scroll_locks for select id from {t}", "dynamic for select id from {t} with (updlock, rowlock)"];
        for (var t = 0; t < cursors.Length; t++)
        {
            var table = $"jobs{t}";
            var cursor = cursors[t].Replace("{t}", table);
            var done = new ConcurrentDictionary<int, bool>();
            run.Setup($"create table {table} (id int not null identity primary key, v int not null default 0); insert {table} (v) select value from generate_series(1, 50)");
            for (var i = 0; i < 8; i++)
            {
                run.Start($"worker by {cursor.Split(" for ")[0]}", (connection, random) =>
                {
                    List<int> job;
                    try
                    {
                        job = Query(connection, $"set nocount on; declare @i int, @n int = -1; begin tran; declare c cursor local {cursor}; open c; fetch next from c into @i; if @@fetch_status = 0 begin delete {table} where current of c; set @n = @@rowcount end; close c; deallocate c; commit; select @n union all select @i where @n = 1");
                    }
                    catch (SimulatedSqlException victim) when (victim.Number == 1205)
                    {
                        run.Check(false, () => $"{cursor}: two workers deadlocked");
                        throw;
                    }
                    run.Check(job[0] != 0, () => $"{cursor}: a worker got a row that is no longer there");
                    run.Check(job.Count == 1 || done.TryAdd(job[1], true), () => $"{cursor}: two workers got {job[1]}");
                    if (job.Count == 1 || random.Next(3) == 0)
                        Execute(connection, $"insert {table} (v) values (1), (2), (3)");
                });
            }
        }
    }

    // Every increment must find its row and stay, whatever a writer that rolls
    // back had taken away meanwhile. Returns the total that landed.
    private static Func<string?> IncrementsAllLand(StressRun run)
    {
        (string Sql, int Writes)[] increments =
        [
            ("update counters set n = n + 1", Rows),
            ("update counters set n = n + 1 where k = {k}", 1),
            ("update counters set n = n + 1 where g = {k}", 1),
            ("update counters set n = n + 1 where k in ({k}, 5, 7)", 1),
            ("update counters set n = n + 1 where k = {k} or g = {k}", 1),
            ("update top (3) counters set n = n + 1", 3),
            ("update counters set n = n + 1 from counters join (values ({k})) s (k) on s.k = counters.k", 1),
            ("merge counters using (values ({k})) s (g) on counters.g = s.g when matched then update set n = n + 1;", 1),
            ("with c as (select top (3) * from counters order by k) update c set n = n + 1", 3),
            ("with c as (select top (3) * from counters order by g desc) update c set n = n + 1", 3),
            ("with c as (select *, row_number() over (order by g) o from counters) update c set n = n + 1 where o <= 3", 3),
        ];
        string[] disturbances =
        [
            "delete counters where k = {k}",
            "update counters set g = g + 5 where k = {k}; update counters set g = g + 7 where k = {k}",
            "update counters set k = k + 5 where k = {k}; delete counters where k = {k} + 5",
            "update counters set k = k + 5 where k = {k}; update counters set k = k + 26 where k = {k} + 5",
        ];
        long landed = 0;
        run.Setup($"create table counters (k int not null primary key, g int not null, n int not null, index ig (g)); insert counters select value * 10, value * 10, 0 from generate_series(1, {Rows})");
        for (var i = 0; i < 2; i++)
        {
            run.Start("incrementer", (connection, random) =>
            {
                var (increment, writes) = Pick(increments, random);
                var wrote = Query(connection, $"{increment.Replace("{k}", $"{random.Next(1, Rows + 1) * 10}")}{(increment.EndsWith(';') ? "" : ";")} select @@rowcount")[0];
                _ = Interlocked.Add(ref landed, wrote);
                run.Check(wrote == writes, () => $"{increment}: wrote {wrote} rows");
            });
        }
        run.Start("disturber", (connection, random) =>
            Execute(connection, $"begin tran; {Pick(disturbances, random).Replace("{k}", $"{random.Next(1, Rows + 1) * 10}")}; rollback"));
        return () => run.Ask("select sum(n) from counters") is var total && total == landed ? null : $"counters: {landed} increments landed and {total} are there";
    }

    // A key a transaction moves its row off, twice, is taken until it ends.
    private static void KeysStayUnique(StressRun run)
    {
        run.Setup($"create table taken (k int not null primary key, w int not null unique); insert taken select value, value from generate_series(1, {Rows})");
        run.Start("mover of taken", (connection, random) =>
        {
            var key = random.Next(1, Rows + 1);
            Execute(connection, $"begin tran; update taken set k = k + 1000, w = w + 1000 where k = {key}; update taken set k = k + 1000, w = w + 1000 where k = {key + 1000}; rollback");
        });
        run.Start("inserter into taken", (connection, random) =>
        {
            var key = random.Next(1, Rows + 1);
            try
            {
                Execute(connection, random.Next(2) == 0 ? $"insert taken values ({key}, {key + 500000})" : $"insert taken values ({key + 500000}, {key})");
                run.Check(false, () => $"taken: key {key} was inserted twice");
            }
            catch (SimulatedSqlException refused) when (refused.Number == 2627)
            {
            }
        });
    }

    // What values has that it shouldn't, each with the rows around it, and lacks.
    private static string Unlike(List<int> values, HashSet<int> whole)
    {
        var met = new HashSet<int>();
        var extra = values.Select((value, at) => (value, at)).Where(row => !met.Add(row.value) || !whole.Contains(row.value))
            .Select(row => $"{row.value} at {string.Join(' ', values.Skip(row.at - 2).Take(5))}");
        return $"missing [{string.Join(' ', whole.Except(values))}], extra [{string.Join(", ", extra)}]{(values.Count == whole.Count ? " or out of order" : "")}";
    }

    private static T Pick<T>(T[] from, Random random) => from[random.Next(from.Length)];

    // Rows of a small table come, go and change key: a SERIALIZABLE transaction
    // that asks twice is answered alike, whether it seeks one key, there or
    // missing, or a range, and one that inserts a key it looked for and missed
    // finds it still missing. Any error but a deadlock's fails the run.
    private static void SerializableReadsRepeat(StressRun run)
    {
        string[] writes =
        [
            "insert few select {k}, {n}, 0 where not exists (select 1 from few where k = {k})",
            "delete few where k = {k}",
            "update few set v = {n} where k = {k}",
            "update few set k = {k} where k = {k} + 1 and not exists (select 1 from few where k = {k})",
            "begin tran; delete few where k = {k}; insert few values ({k}, {n}, 1); commit",
            "begin tran; delete few where k = {k}; rollback",
            "begin tran; insert few select {k}, {n}, 2 where not exists (select 1 from few where k = {k}); rollback",
        ];
        string[] reads =
        [
            "select concat(k, ':', v) from few where k = {k}",
            "select concat(k, ':', v) from few where u = {k}",
            "select concat(k, ':', v) from few where k between {k} and {k} + 3",
            "select concat(k, ':', v) from few where k > {k} order by k desc",
            "select concat(k, ':', v) from few where v = {n}",
            "select top 2 concat(k, ':', v) from few order by k",
        ];
        string[] upserts =
        [
            "begin tran; if exists (select 1 from few with (updlock, holdlock) where k = {k}) update few set v = v + 1 where k = {k} else insert few values ({k}, {n}, 3); commit",
            "begin tran; update few with (serializable) set v = v + 1 where k = {k}; if @@rowcount = 0 insert few values ({k}, {n}, 4); commit",
            "merge few with (holdlock) using (values ({k})) s (k) on few.k = s.k when matched then update set v = v + 1 when not matched then insert values (s.k, {n}, 5);",
        ];
        string Fill(string sql, Random random) => sql.Replace("{k}", $"{random.Next(12)}").Replace("{n}", $"{random.Next(20)}");
        run.Setup("create table few (k int not null primary key, v int not null, s int not null, u as k persisted not null, index iv (v), index iu unique (u)); insert few select value, value, 0 from generate_series(0, 11, 2)");
        for (var i = 0; i < 2; i++)
        {
            run.Start("writer of few", (connection, random) => Execute(connection, $"set xact_abort on; {Fill(Pick(writes, random), random)}"));
            run.Start("upserts of few", (connection, random) => Execute(connection, $"set xact_abort on; {Fill(Pick(upserts, random), random)}"));
        }
        run.Start("repeated reads of few", (connection, random) =>
        {
            var read = Fill(Pick(reads, random), random);
            Execute(connection, "set transaction isolation level serializable; set xact_abort on; begin tran");
            var first = Texts(connection, read);
            if (random.Next(2) == 0)
                Thread.Yield();
            var second = Texts(connection, read);
            Execute(connection, "commit");
            run.Check(first.SequenceEqual(second), () => $"[serializable] {read}: first [{string.Join(' ', first)}], then [{string.Join(' ', second)}]");
        });
    }

    // Children come, go, move between parents and count their own updates while
    // the parents are deleted, put back and renumbered under each cascading
    // action and none, beside a reader whose ranges hold up the children's
    // writes: no child is left pointing at a parent that isn't there, and none
    // loses an update to a cascade that read it before waiting for it.
    private static Func<string?> CascadesKeepUp(StressRun run)
    {
        string[] actions = ["on delete cascade on update cascade", "on delete set null on update cascade", "on delete set default on update set null", ""];
        string[] writes =
        [
            "insert child{t} (p) values ({k})",
            "delete parent{t} where k = {k}; insert parent{t} values ({k})",
            "delete child{t} where p = {k}",
            "delete child{t} where id = {i}",
            "update child{t} set p = {k} where id = {i}",
            "update child{t} set n = n + 1 where id = {i}; if @@rowcount = 1 insert counted{t} values ({i})",
            "update parent{t} set k = k + 100 where k = {k}; update parent{t} set k = k - 100 where k = {k} + 100",
            // Parents that come and go for good, so that an orphan stays one.
            "insert parent{t} values ({j})",
            "delete parent{t} where k = {j}",
            "insert child{t} (p) values ({j})",
            "update child{t} set p = {j} where id = {i}",
        ];
        var passing = 0;
        for (var t = 0; t < actions.Length; t++)
        {
            run.Setup($"""
                create table parent{t} (k int not null primary key); insert parent{t} select value from generate_series(1, 6);
                create table child{t} (id int not null identity primary key, p int null default 1 references parent{t} (k) {actions[t]}, n int not null default 0, index ip (p));
                create table counted{t} (id int not null)
                """);
        }
        for (var i = 0; i < 3; i++)
        {
            run.Start("family", (connection, random) =>
            {
                var write = Pick(writes, random).Replace("{t}", $"{random.Next(actions.Length)}").Replace("{k}", $"{random.Next(1, 7)}").Replace("{i}", $"{random.Next(1, 200)}")
                    .Replace("{j}", $"{1000 + (Interlocked.Increment(ref passing) / 60) + random.Next(2)}");
                Execute(connection, $"set xact_abort on; begin tran; {write}; {(random.Next(4) == 0 ? "rollback" : "commit")}");
            });
        }
        run.Start("reader of children", (connection, random) =>
        {
            Execute(connection, $"set transaction isolation level serializable; set xact_abort on; begin tran; select count(*) from child{random.Next(actions.Length)} where id > {random.Next(200)}");
            Thread.Sleep(random.Next(3));
            Execute(connection, "commit");
        });
        return () =>
        {
            for (var t = 0; t < actions.Length; t++)
            {
                var orphans = run.Ask($"select count(*) from child{t} where p is not null and not exists (select 1 from parent{t} where k = p)");
                var lost = run.Ask($"select count(*) from child{t} where n <> (select count(*) from counted{t} where counted{t}.id = child{t}.id)");
                if (orphans + lost != 0)
                    return $"cascades: [{actions[t]}]: {orphans} children without their parent, {lost} short of an update";
            }
            return null;
        };
    }

    // Each command of the threads that share a connection answers as it would
    // alone, beside sessions whose locks keep it waiting, and none leaves a
    // lock behind.
    private static Func<string?> SharedConnectionServesEach(StressRun run)
    {
        run.Setup($"create table common (k int not null primary key, v int not null, pad char(2000) not null default 'x'); insert common (k, v) select value, 0 from generate_series(1, {SharedRows})");
        var connection = run.Open();
        var session = Query(connection, "select cast(@@spid as int)")[0];
        for (var i = 0; i < 4; i++)
        {
            run.Start("sharer", (shared, random) =>
            {
                using var command = shared.CreateCommand();
                command.CommandTimeout = 2;
                switch (random.Next(6))
                {
                    case 0:
                        command.CommandText = "select k, pad from common order by k";
                        using (var reader = command.ExecuteReader())
                        {
                            var read = 0;
                            while (reader.Read())
                                run.Check(reader.GetInt32(0) == ++read, () => $"sharer: row {reader.GetInt32(0)} came as the {read}th");
                            run.Check(read == SharedRows, () => $"sharer: a read of {SharedRows} rows ended after {read}");
                        }
                        break;
                    case 1:
                        command.CommandText = "select k, pad from common; select 1";
                        using (var reader = command.ExecuteReader())
                        {
                            for (var some = random.Next(60); some > 0; some--)
                                _ = reader.Read();
                            if (random.Next(2) == 0)
                                command.Cancel();
                        }
                        break;
                    case 2:
                        command.CommandText = $"update common set v = v + 1 where k = {random.Next(1, SharedRows + 1)}";
                        run.Check(command.ExecuteNonQuery() == 1, () => "sharer: an update of a row found none");
                        break;
                    case 3:
                        command.CommandText = $"update common set v = v + 1 output inserted.k, inserted.pad where k <= {random.Next(1, 60)}";
                        using (var reader = command.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                            }
                        }
                        break;
                    case 4:
                        command.CommandText = "declare @t table (a int); insert @t select value from generate_series(1, 50); select count(*) from @t";
                        run.Check(command.ExecuteScalar() is 50, () => "sharer: a table variable lost rows");
                        break;
                    default:
                        var number = random.Next();
                        command.CommandText = $"select {number}";
                        run.Check(command.ExecuteScalar() is int answer && answer == number, () => "sharer: another command's answer");
                        break;
                }
            }, connection);
        }
        for (var i = 0; i < 2; i++)
        {
            run.Start("writer beside sharers", (writer, random) =>
            {
                Execute(writer, $"set xact_abort on; begin tran; update common set v = v + 1 where k = {random.Next(1, SharedRows + 1)}");
                Thread.Sleep(random.Next(8));
                Execute(writer, "commit");
            });
        }
        return () => run.Ask($"select cast(count(*) as int) from sys.dm_tran_locks where request_session_id = {session} and resource_type <> 'DATABASE'") is not 0 and var left
            ? $"sharers: {left} locks left behind"
            : null;
    }

    private static List<string> Texts(DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var texts = new List<string>();
        while (reader.Read())
            texts.Add(reader.GetString(0));
        return texts;
    }

    private static void Execute(DbConnection connection, string sql) => _ = Query(connection, sql);

    /// <summary>The first column of every row <paramref name="sql"/> returns.</summary>
    public static List<int> Query(DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 20;
        using var reader = command.ExecuteReader();
        var values = new List<int>();
        do
        {
            while (reader.Read())
                values.Add(reader.GetInt32(0));
        }
        while (reader.NextResult());
        return values;
    }
}

/// <summary>The sessions of one stress run, what they found wrong, and how they ended.</summary>
internal sealed class StressRun(int seconds, int seed)
{
    private const int Shown = 20;

    private readonly Simulation simulation = new();
    private readonly Stopwatch clock = new();
    private readonly List<(string Name, Thread Thread)> sessions = [];
    private readonly ConcurrentDictionary<string, long> statements = new();
    private readonly ConcurrentQueue<string> failures = new();
    private long deadlocks;

    public void Setup(string sql)
    {
        using var connection = this.Open();
        _ = Stress.Query(connection, sql);
    }

    /// <summary>The number <paramref name="sql"/> answers, on a session of its own.</summary>
    public long Ask(string sql)
    {
        using var connection = this.Open();
        return Stress.Query(connection, sql)[0];
    }

    public void Check(bool holds, Func<string> otherwise)
    {
        if (!holds)
            this.failures.Enqueue($"{this.clock.Elapsed.TotalSeconds,6:F2} s  {otherwise()}");
    }

    /// <summary>
    /// Adds a session repeating <paramref name="step"/> until the time is up.
    /// A deadlock's victim starts over; any other error is a failure. It runs
    /// on <paramref name="shared"/> where others do too, which is let time out,
    /// be cancelled or be refused beside another's half-read write.
    /// </summary>
    public void Start(string name, Action<DbConnection, Random> step, DbConnection? shared = null)
    {
        var random = new Random(HashCode.Combine(seed, this.sessions.Count));
        this.sessions.Add((name, new Thread(() =>
        {
            using var own = shared is null ? this.Open() : null;
            var connection = shared ?? own!;
            long ran = 0;
            for (; this.clock.Elapsed.TotalSeconds < seconds; ran++)
            {
                try
                {
                    step(connection, random);
                }
                catch (SimulatedSqlException victim) when (victim.Number == 1205)
                {
                    _ = Interlocked.Increment(ref this.deadlocks);
                }
                catch (SimulatedSqlException taken) when ((taken.Number is 2627 or 2601 && name is "mover" or "writer of few") || (taken.Number is 547 or 2627 && name == "family"))
                {
                    // Wrote a key another row has, or one without its parent,
                    // and rolled back here.
                    _ = Stress.Query(connection, "if @@trancount > 0 rollback");
                }
                catch (SimulatedSqlException ended) when (shared is not null && ended.Number is 0 or -2 or 3980)
                {
                }
                catch (Exception error)
                {
                    this.Check(false, () => $"{name}: {error.GetType().Name} {error.Message}");
                    _ = Stress.Query(connection, "if @@trancount > 0 rollback");
                }
            }
            _ = this.statements.AddOrUpdate(name, ran, (_, before) => before + ran);
        })));
    }

    /// <summary>Runs the sessions to the end and reports; how many failures there were.</summary>
    /// <param name="settled">What to look at once they have ended, each saying what is wrong.</param>
    public int Finish(params ReadOnlySpan<Func<string?>> settled)
    {
        this.clock.Start();
        foreach (var (_, thread) in this.sessions)
            thread.Start();
        foreach (var (name, thread) in this.sessions)
        {
            if (!thread.Join(TimeSpan.FromSeconds(seconds + 30)))
            {
                Console.WriteLine($"HANG: the {name} never came back");
                Environment.Exit(1);
            }
        }
        foreach (var look in settled)
        {
            var wrong = look();
            this.Check(wrong is null, () => wrong!);
        }
        foreach (var (name, ran) in this.statements.OrderBy(static entry => entry.Key))
            Console.WriteLine($"  {name,-24} {ran,9:N0}");
        Console.WriteLine($"  deadlock victims         {this.deadlocks,9:N0}");
        foreach (var failure in this.failures.Take(Shown))
            Console.WriteLine($"FAILED {failure}");
        return this.failures.Count;
    }

    public SimulatedDbConnection Open()
    {
        var connection = this.simulation.CreateDbConnection();
        connection.Open();
        return connection;
    }
}
