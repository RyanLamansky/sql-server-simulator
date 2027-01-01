using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// An <c>OPEN</c> and each <c>FETCH</c> read as a <c>SELECT</c> of the cursor's
/// query would at that moment: what they wait for, which version they see and
/// what they keep locked (each probed 2026-12-25 against SQL Server 2025;
/// <c>tools/concurrency</c> holds the captured answers).
/// </summary>
[TestClass]
public sealed class CursorReadTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Simulation Rows()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int not null primary key, v int not null, index iv (v)); insert t values (1, 10), (2, 20), (3, 30), (4, 40), (5, 50)",
            "create table h (id int not null, v int not null); insert h values (1, 10), (2, 20), (3, 30), (4, 40), (5, 50)",
            "create view w as select id, v from t");
        return sim;
    }

    private static string Declare(string kind, string query = "select v from t") => $"declare c cursor global {kind} for {query}; open c";

    [TestMethod]
    [DataRow("", "select v from t")]
    [DataRow("dynamic", "select v from t")]
    [DataRow("dynamic", "select v from t order by id")]
    [DataRow("dynamic", "select v from w")]
    [DataRow("dynamic", "select v from h")]
    [DataRow("dynamic", "select t.v from t join h on h.id = t.id")]
    [DataRow("dynamic", "select t.v from t left join h on h.id = t.id")]
    [DataRow("dynamic", "select x.v from h cross apply (select v from t where t.id = h.id) x")]
    [DataRow("fast_forward", "select v from t")]
    [DataRow("keyset", "select v from t")]
    [DataRow("keyset", "select v from w")]
    [DataRow("scroll_locks", "select v from t")]
    public async Task Fetch_WaitsForTheRowBeingWritten(string kind, string query)
    {
        foreach (var write in (string[])["update t set v = 99 where id = 2; update h set v = 99 where id = 2", "delete t where id = 2; delete h where id = 2", "update t set id = 9 where id = 2; update h set v = 99 where id = 2"])
        {
            var sim = Rows();
            using var reader = sim.CreateOpenConnection();
            using var writer = sim.CreateOpenConnection();
            AreEqual(10, reader.CreateCommand($"{Declare(kind, query)}; fetch c").ExecuteScalar());
            _ = writer.CreateCommand($"begin tran; {write}").ExecuteNonQuery();
            var fetch = await sim.StartBlocked(reader, "fetch c", TestContext.CancellationToken);
            _ = writer.CreateCommand("rollback").ExecuteNonQuery();
            AreEqual(20, (await fetch)[0], write);
            AreEqual(30, reader.CreateCommand("fetch c").ExecuteScalar(), write);
        }
    }

    [TestMethod]
    [DataRow("dynamic", "select v from t where id > 2")]
    [DataRow("dynamic", "select v from w where id > 2")]
    [DataRow("keyset", "select v from t where id > 2")]
    [DataRow("dynamic", "select v from (select id, v from t) d where id between 3 and 4")]
    public void Fetch_PassesARowItsWhereSeeksPast(string kind, string query)
    {
        var sim = Rows();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set v = 99 where id = 2; delete t where id = 1").ExecuteNonQuery();
        AreEqual(30, sim.ExecuteScalar($"set lock_timeout 0; {Declare(kind, query)}; fetch c"));
    }

    [TestMethod]
    [DataRow("dynamic", "", "read uncommitted", 99)]
    [DataRow("dynamic", "with (nolock)", "read committed", 99)]
    [DataRow("dynamic", "with (readpast)", "read committed", 30)]
    [DataRow("keyset", "with (nolock)", "read committed", 99)]
    [DataRow("keyset", "with (readpast)", "read committed", 30)]
    [DataRow("static", "with (readpast)", "read committed", 30)]
    [DataRow("scroll_locks", "with (nolock)", "read committed", 99)]
    public void Fetch_ReadsAsItsHintSays(string kind, string hint, string level, int second)
    {
        var sim = Rows();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set v = 99 where id = 2").ExecuteNonQuery();
        AreEqual(second, sim.ExecuteScalar($"set lock_timeout 0; set transaction isolation level {level}; declare @v int; {Declare(kind, $"select v from t {hint}")}; fetch c into @v; fetch c into @v; select @v"));
    }

    /// <summary>A static cursor scans the index on <c>v</c>, where the row another session is writing stands at its new key.</summary>
    [TestMethod]
    public void StaticCursor_ReadsADirtyRowAtItsKey()
    {
        var sim = Rows();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set v = 99 where id = 2").ExecuteNonQuery();
        AreEqual("10,30,40,50,99", sim.ExecuteScalar($"declare @v int, @all varchar(50) = ''; {Declare("static", "select v from t with (nolock)")}; fetch c into @v; while @@fetch_status = 0 begin set @all = concat(@all, ',', @v); fetch c into @v; end; select stuff(@all, 1, 1, '')"));
    }

    [TestMethod]
    [DataRow("dynamic")]
    [DataRow("fast_forward")]
    [DataRow("keyset")]
    public void Fetch_SeesTheVersionItsLevelReads(string kind)
    {
        foreach (var (level, second) in ((string, int)[])[("read committed", 99), ("snapshot", 20)])
        {
            var sim = Rows();
            sim.ExecuteBatches("alter database simulated set read_committed_snapshot on; alter database simulated set allow_snapshot_isolation on");
            using var reader = sim.CreateOpenConnection();
            using var writer = sim.CreateOpenConnection();
            AreEqual(10, reader.CreateCommand($"set lock_timeout 0; set transaction isolation level {level}; begin tran; {Declare(kind)}; fetch c").ExecuteScalar());
            _ = writer.CreateCommand("update t set v = 99 where id = 2; begin tran; update t set v = 98 where id = 3; delete t where id = 4").ExecuteNonQuery();
            AreEqual(second, reader.CreateCommand("fetch c").ExecuteScalar(), level);
            AreEqual(30, reader.CreateCommand("fetch c").ExecuteScalar(), level);
            AreEqual(40, reader.CreateCommand("fetch c").ExecuteScalar(), level);
        }
    }

    /// <summary>The level at the <c>FETCH</c> decides, not the one at the <c>DECLARE</c>.</summary>
    [TestMethod]
    [DataRow("dynamic", "repeatable read", false)]
    [DataRow("dynamic", "serializable", true)]
    [DataRow("fast_forward", "serializable", true)]
    public void Fetch_KeepsTheRowsItRead(string kind, string level, bool gaps)
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        _ = sim.ExecuteNonQuery("delete t where id = 2");
        _ = reader.CreateCommand($"{Declare(kind)}; set transaction isolation level {level}; begin tran; fetch c; fetch c").ExecuteNonQuery();
        _ = sim.AssertSqlError("set lock_timeout 0; update t set v = 11 where id = 1", 1222);
        _ = sim.AssertSqlError("set lock_timeout 0; delete t where id = 3", 1222);
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; update t set v = 51 where id = 5"));
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (6, 60)"));
        if (gaps)
            _ = sim.AssertSqlError("set lock_timeout 0; insert t values (2, 20)", 1222);
        else
            AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (2, 20)"));
    }

    [TestMethod]
    public void KeysetOpen_KeepsEveryMember()
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand($"set transaction isolation level repeatable read; begin tran; {Declare("keyset", "select v from t where v < 45")}").ExecuteNonQuery();
        _ = sim.AssertSqlError("set lock_timeout 0; delete t where id = 4", 1222);
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; delete t where id = 5"));
    }

    [TestMethod]
    [DataRow("tablockx")]
    [DataRow("updlock")]
    [DataRow("holdlock")]
    public void ScrollLock_SharesTheRowsItsTransactionHolds(string hint)
    {
        var sim = Rows();
        AreEqual(21, sim.ExecuteScalar($"declare @v int; begin tran; update t set v = 21 where id = 2; {Declare("scroll_locks", $"select v from t with ({hint})")}; fetch c into @v; fetch c into @v; update t set v += 1 where current of c; rollback; select @v"));
    }

    [TestMethod]
    public void ScrollLock_UnderSnapshot_ConflictsWithALaterChange()
    {
        var sim = Rows();
        _ = sim.ExecuteNonQuery("alter database simulated set allow_snapshot_isolation on");
        using var reader = sim.CreateOpenConnection();
        AreEqual(10, reader.CreateCommand($"set transaction isolation level snapshot; begin tran; {Declare("scroll_locks")}; fetch c").ExecuteScalar());
        _ = sim.ExecuteNonQuery("update t set v = 99 where id = 2");
        AreEqual(3960, Throws<SimulatedSqlException>(() => reader.CreateCommand("fetch c").ExecuteScalar()).Number);
        AreEqual(99, reader.CreateCommand("fetch c").ExecuteScalar());
    }

    /// <summary>Under <c>READ_COMMITTED_SNAPSHOT</c> too the fetch waits for the row's U and reads the row then there.</summary>
    [TestMethod]
    [DataRow("dynamic", "update t set v = 99 where id = 2", 99)]
    [DataRow("dynamic", "delete t where id = 2", 30)]
    [DataRow("dynamic", "update t set id = 9 where id = 2", 30)]
    [DataRow("keyset", "update t set v = 99 where id = 2", 99)]
    public async Task ScrollLock_ReadsTheRowAsItStands_WhereOthersReadVersions(string kind, string write, int next)
    {
        var sim = Rows();
        _ = sim.ExecuteNonQuery("alter database current set read_committed_snapshot on");
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        AreEqual(10, reader.CreateCommand($"{Declare($"{kind} scroll_locks")}; fetch c").ExecuteScalar());
        _ = writer.CreateCommand($"begin tran; {write}").ExecuteNonQuery();
        var fetch = await sim.StartBlocked(reader, "fetch c", TestContext.CancellationToken);
        _ = writer.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(next, (await fetch)[0]);
    }

    /// <summary>Two sessions never fetch one row, nor one that is no longer there, and neither waits on the other's row in turn.</summary>
    [TestMethod]
    [DataRow("dynamic scroll_locks for select id from job")]
    [DataRow("dynamic for select id from job with (updlock, rowlock)")]
    public void WorkersDeletingTheRowTheyFetch_ShareNone(string cursor)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table job (id int not null primary key); insert job select value from generate_series(1, 200)");
        var taken = new System.Collections.Concurrent.ConcurrentBag<int>();
        Work(8, () =>
        {
            using var worker = sim.CreateOpenConnection();
            using var take = worker.CreateCommand($"""
                declare @i int, @n int = -1; begin tran;
                declare c cursor local {cursor}; open c; fetch c into @i;
                if @@fetch_status = 0 begin delete job where current of c; set @n = iif(@@rowcount = 1, @i, 0) end;
                close c; deallocate c; commit; select @n
                """);
            while (take.ExecuteScalar() is int job and not -1)
                taken.Add(job);
        });
        CollectionAssert.AreEqual(Enumerable.Range(1, 200).ToArray(), taken.Order().ToArray());
    }

    /// <summary>Keys deleted and put back by transactions that never pause are each met once, and a write of a row the cursor doesn't read holds none of its fetches up.</summary>
    [TestMethod]
    [DataRow("dynamic", "select id from t where id < 100")]
    [DataRow("dynamic", "select a.id from t a join t b on b.id = a.id where a.id < 100")]
    [DataRow("dynamic scroll_locks", "select id from t where v > 0 and id < 100")]
    [DataRow("keyset", "select id from t where id < 100")]
    [DataRow("keyset", "select a.id from t a join t b on b.id = a.id where a.id < 100")]
    public void KeysPutBackWithoutPause_AreEachMetOnce(string kind, string query)
    {
        var sim = Rows();
        _ = sim.ExecuteNonQuery("insert t values (1000, 1000)");
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = 1 where id = 1000").ExecuteNonQuery();
        var reading = 1;
        var restorers = Enumerable.Range(0, 2).Select(seed => new Thread(() =>
        {
            using var connection = sim.CreateOpenConnection();
            var random = new Random(seed);
            while (Volatile.Read(ref reading) == 1)
            {
                var id = random.Next(1, 6);
                _ = connection.CreateCommand($"begin tran; delete t where id = {id}; insert t values ({id}, {id * 10}); commit").ExecuteNonQuery();
            }
        })).ToArray();
        Array.ForEach(restorers, static thread => thread.Start());
        try
        {
            using var reader = sim.CreateOpenConnection();
            for (var pass = 0; pass < 15; pass++)
            {
                AreEqual("1 2 3 4 5", reader.CreateCommand($"""
                    set lock_timeout 5000; declare @i int, @met varchar(200) = '';
                    declare c cursor local {kind} for {query}; open c; fetch c into @i;
                    while @@fetch_status <> -1 begin set @met += concat(' ', iif(@@fetch_status = 0, @i, null)); fetch c into @i end;
                    close c; deallocate c; select ltrim(@met)
                    """).ExecuteScalar());
            }
        }
        finally
        {
            Volatile.Write(ref reading, 0);
            Array.ForEach(restorers, static thread => thread.Join());
        }
    }

    /// <summary>A keyset lists no key twice though its delete and insert are two transactions, and its <c>OPEN</c> ends even where its own transaction writes the table.</summary>
    [TestMethod]
    [DataRow("read committed", "select id from t")]
    [DataRow("repeatable read", "select id from t")]
    [DataRow("repeatable read", "select a.id from t a join t b on b.id = a.id")]
    [DataRow("read committed", "select a.id from t a left join t b on b.id = a.id")]
    public void KeysetOpen_BesideWritersWithoutPause_ListsEachKeyOnce(string level, string query)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (id int not null primary key, v int not null); insert t select value, 0 from generate_series(1, 200); insert t values (1000, 0)");
        var reading = 1;
        var writers = Enumerable.Range(0, 2).Select(seed => new Thread(() =>
        {
            using var connection = sim.CreateOpenConnection();
            var random = new Random(seed);
            while (Volatile.Read(ref reading) == 1)
            {
                var id = (random.Next(100) * 2) + seed + 1;
                _ = connection.CreateCommand($"delete t where id = {id}; insert t values ({id}, 1)").ExecuteNonQuery();
            }
        })).ToArray();
        Array.ForEach(writers, static thread => thread.Start());
        try
        {
            using var reader = sim.CreateOpenConnection();
            for (var pass = 0; pass < 10; pass++)
            {
                AreEqual(0, reader.CreateCommand($"""
                    set transaction isolation level {level}; set deadlock_priority high; begin tran; update t set v = 1 where id = 1000;
                    declare @i int; declare @met table (id int); declare c cursor local keyset for {query}; open c; fetch c into @i;
                    while @@fetch_status <> -1 begin if @@fetch_status = 0 insert @met values (@i); fetch c into @i end;
                    close c; deallocate c; rollback; select count(*) - count(distinct id) from @met
                    """).ExecuteScalar());
            }
        }
        finally
        {
            Volatile.Write(ref reading, 0);
            Array.ForEach(writers, static thread => thread.Join());
        }
    }

    private static void Work(int workers, Action work)
    {
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var threads = Enumerable.Range(0, workers).Select(_ => new Thread(() =>
        {
            try
            {
                work();
            }
            catch (Exception error)
            {
                failures.Enqueue(error);
            }
        })).ToArray();
        Array.ForEach(threads, static thread => thread.Start());
        Array.ForEach(threads, static thread => thread.Join());
        IsTrue(failures.IsEmpty, failures.FirstOrDefault()?.ToString());
    }

    /// <summary>A cursor's scroll lock and its fetch's wait are one session's, though two tokens hold them.</summary>
    [TestMethod]
    public async Task ScrollLock_InADeadlock_IsFound()
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = reader.CreateCommand($"{Declare("scroll_locks")}; fetch c").ExecuteNonQuery();
        _ = writer.CreateCommand("set deadlock_priority low; begin tran; update t set v = 99 where id = 2").ExecuteNonQuery();
        var fetch = await sim.StartBlocked(reader, "fetch c", TestContext.CancellationToken);
        AreEqual(1205, Throws<SimulatedSqlException>(() => writer.CreateCommand("update t set v = 99 where id = 1").ExecuteNonQuery()).Number);
        AreEqual(20, (await fetch)[0]);
    }

    [TestMethod]
    [DataRow("dynamic")]
    [DataRow("keyset")]
    public void Fetch_RefusedALock_StaysWhereItWas(string kind)
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        AreEqual(10, reader.CreateCommand($"set lock_timeout 0; {Declare(kind)}; fetch c").ExecuteScalar());
        _ = writer.CreateCommand("begin tran; update t set v = 99 where id = 2").ExecuteNonQuery();
        for (var i = 0; i < 2; i++)
            AreEqual("1222/-1", reader.CreateCommand("declare @v int; begin try fetch c into @v end try begin catch select concat(error_number(), '/', @@fetch_status) end catch").ExecuteScalar());
        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(20, reader.CreateCommand("fetch c").ExecuteScalar());
    }

    /// <summary>A step waits for whoever is writing the row the cursor stands on; <c>FIRST</c> and a keyset's step don't.</summary>
    [TestMethod]
    [DataRow("dynamic", "next", true)]
    [DataRow("dynamic", "prior", true)]
    [DataRow("dynamic", "relative 0", true)]
    [DataRow("dynamic", "first", false)]
    [DataRow("dynamic", "last", false)]
    [DataRow("keyset", "next", false)]
    public void Step_StartsFromTheRowItStandsOn(string kind, string direction, bool waits)
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = reader.CreateCommand($"set lock_timeout 0; {Declare($"{kind} scroll")}; fetch c; fetch c; fetch c").ExecuteNonQuery();
        _ = writer.CreateCommand("begin tran; delete t where id = 3").ExecuteNonQuery();
        var step = reader.CreateCommand($"fetch {direction} from c");
        if (waits)
            AreEqual(1222, Throws<SimulatedSqlException>(step.ExecuteScalar).Number);
        else
            IsNotNull(step.ExecuteScalar());
    }

    [TestMethod]
    public void EndOfTheRows_IsLockedUnderSerializable()
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand($"set transaction isolation level serializable; begin tran; {Declare("dynamic", "select v from t where id > 3")}; fetch c; fetch c; fetch c").ExecuteNonQuery();
        _ = sim.AssertSqlError("set lock_timeout 0; insert t values (9, 90)", 1222);
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; delete t where id = 2"));
    }

    /// <summary>A keyset's <c>OPEN</c> waits for each row being written in turn, and leaves none out however busy they are.</summary>
    [TestMethod]
    [DataRow("keyset")]
    [DataRow("keyset scroll_locks")]
    public async Task KeysetOpen_BesideBusyWriters_HasEveryRow(string kind)
    {
        var sim = Rows();
        await BesideWriters(sim, "update t set v += 1 where id = ", () =>
        {
            for (var i = 0; i < 10; i++)
                AreEqual(5, sim.ExecuteScalar($"{Declare(kind)}; declare @n int = @@cursor_rows; close c; deallocate c; select @n"));
        });
    }

    /// <summary>A fetch that waited for its scroll lock keeps it, rather than hand the row to the next writer in line.</summary>
    [TestMethod]
    public async Task ScrollLock_OnABusyRow_IsHadInTheEnd()
    {
        var sim = Rows();
        await BesideWriters(sim, "update t set v += 1 where id >= ", () =>
        {
            for (var i = 0; i < 5; i++)
                AreEqual(1, sim.ExecuteScalar($"declare @i int; {Declare("scroll_locks", "select id from t")}; fetch c into @i; close c; deallocate c; select @i"));
        });
    }

    // Runs read while three sessions each write a row, or every row from one
    // on, in a transaction that holds it a moment, over and over.
    private async Task BesideWriters(Simulation sim, string write, Action read)
    {
        var done = false;
        var writers = Enumerable.Range(1, 3).Select(i => Task.Run(
            () =>
            {
                using var writer = sim.CreateOpenConnection();
                while (!Volatile.Read(ref done))
                    _ = writer.CreateCommand($"begin tran; {write} {i}; waitfor delay '00:00:00.002'; commit").ExecuteNonQuery();
            }, TestContext.CancellationToken)).ToArray();
        try
        {
            read();
        }
        finally
        {
            Volatile.Write(ref done, true);
            await Task.WhenAll(writers);
        }
    }

    [TestMethod]
    [DataRow("insert t values (9, 99)", "fetch next from c; fetch relative 5 from c", 99, null)]
    [DataRow("insert t values (0, -1)", "fetch relative 2 from c", 20, 20)]
    [DataRow("delete t where id = 3", "fetch next from c; fetch relative 2 from c", 40, 30)]
    [DataRow("delete t where id = 3", "fetch last from c; fetch relative -2 from c", 20, 30)]
    public async Task Relative_WaitsForEachRowItStepsOver(string write, string fetch, int committed, int? rolledBack)
    {
        foreach (var (end, expected) in ((string, int?)[])[("commit", committed), ("rollback", rolledBack)])
        {
            var sim = Rows();
            using var reader = sim.CreateOpenConnection();
            using var writer = sim.CreateOpenConnection();
            _ = writer.CreateCommand($"begin tran; {write}").ExecuteNonQuery();
            var fetching = await sim.StartBlocked(reader, $"{Declare("dynamic scroll", "select v from t where v + 0 > 0")}; {fetch}", TestContext.CancellationToken);
            _ = writer.CreateCommand(end).ExecuteNonQuery();
            var rows = await fetching;
            AreEqual(expected, rows.Count == (fetch.Contains("; ", StringComparison.Ordinal) ? 2 : 1) ? rows[^1] : null, end);
        }
    }

    [TestMethod]
    [DataRow("dynamic")]
    [DataRow("keyset")]
    public void KeyDeletedAndPutBack_IsMetOnce(string kind)
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        AreEqual(20, reader.CreateCommand($"{Declare(kind)}; declare @v int; fetch c into @v; fetch c into @v; select @v").ExecuteScalar());
        _ = sim.ExecuteNonQuery("begin tran; delete t where id in (2, 3); insert t values (2, 22), (3, 33); commit");
        AreEqual(33, reader.CreateCommand("fetch c").ExecuteScalar());
        AreEqual(40, reader.CreateCommand("fetch c").ExecuteScalar());
    }

    /// <summary>A state no fetch comes to raises nothing: the row that was in it is one further on.</summary>
    [TestMethod]
    [DataRow("select t.id from t join h on h.id = t.id and 10 / t.v >= 0")]
    [DataRow("select id from t where 10 / v >= 0")]
    [DataRow("select t.id, d.x from t cross apply (select 10 / t.v x from h where h.id = t.id) d")]
    public void StateInFlight_FailsNoFetchAheadOfIt(string query)
    {
        var sim = Rows();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set v = 0 where id = 5; update t set v = 50 where id = 5").ExecuteNonQuery();
        AreEqual(1, sim.ExecuteScalar($"set lock_timeout 0; {Declare("dynamic", query)}; fetch c"));
    }

    /// <summary><c>sp_cursorfetch</c> lets go of what it read under as it returns.</summary>
    [TestMethod]
    [DataRow("read committed")]
    [DataRow("serializable")]
    public void ApiFetch_KeepsNoLock(string level)
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand($"set transaction isolation level {level}; declare @c int, @s int = 2, @cc int = 1, @n int; exec sp_cursoropen @c output, N'select id, v from t', @s output, @cc output, @n output; exec sp_cursorfetch @c, 2, 0, 3").ExecuteNonQuery();
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; update t set v = 11 where id = 1"));
        _ = sim.ExecuteNonQuery("set lock_timeout 0; alter table t add w int null");
    }

    /// <summary>
    /// A fast-forward cursor over a query of one row at most, or with nothing
    /// to sort or hash, computes it at its first fetch, and over any other it
    /// can't follow at OPEN (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("fast_forward", "select sum(v) from t", 155)]
    [DataRow("read_only", "select sum(v) from t", 155)]
    [DataRow("forward_only read_only", "select sum(x.v) from (select v from w) x", 155)]
    [DataRow("fast_forward", "select sum(v) from w", 155)]
    [DataRow("fast_forward", "select sum(x.v) from (select distinct v from t) x", 155)]
    [DataRow("fast_forward", "select @@trancount", 1)]
    [DataRow("fast_forward", "select top 1 v from t order by v desc", 51)]
    [DataRow("fast_forward", "select v from t order by v offset 0 rows fetch next 1 rows only", 11)]
    [DataRow("fast_forward", "select v from t where id = 2 order by v", 21)]
    [DataRow("fast_forward", "select v from t union all select 100", 11)]
    [DataRow("fast_forward", "select top 2 v from t order by v desc", 50)]
    [DataRow("fast_forward", "select sum(v) from t union all select 7", 150)]
    [DataRow("fast_forward", "select (select sum(v) from t) from (values (1), (2)) q(x)", 150)]
    [DataRow("fast_forward", "select x.v from (select distinct v from t) x", 10)]
    [DataRow("fast_forward", "select max(v) from t group by id % 2", 40)]
    [DataRow("static", "select sum(v) from t", 150)]
    [DataRow("forward_only static", "select sum(v) from t", 150)]
    [DataRow("forward_only", "select sum(v) from t", 150)]
    public void FastForward_ComputesAtItsFirstFetch(string kind, string query, int expected) =>
        AreEqual(expected, Rows().ExecuteScalar($"{Declare(kind, query)}; begin tran; update t set v = v + 1; fetch next from c; commit"));

    /// <summary>Such a cursor opens over a query that fails, fetches the rows ahead of the failing one, and fails at each fetch after them (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("fast_forward", "opened 1 8134 8134")]
    [DataRow("forward_only read_only", "opened 1 8134 8134")]
    [DataRow("static", "8134 opened 16917 16917 16917")]
    public void AFailingRow_FailsItsFetch(string kind, string expected)
    {
        using var connection = new Simulation().CreateOpenConnection();
        var said = "";
        foreach (var batch in (string[])[$"declare c cursor global {kind} for select 1 / (2 - x) from (values (1), (2), (3)) v(x)", "open c", "select 'opened'", "fetch next from c", "fetch next from c", "fetch next from c"])
        {
            try
            {
                if (connection.CreateCommand(batch).ExecuteScalar() is { } value)
                    said += $"{value} ";
            }
            catch (System.Data.Common.DbException failed)
            {
                said += $"{((SimulatedSqlException)failed).Number} ";
            }
        }
        AreEqual(expected, said.Trim());
    }

    /// <summary>
    /// What of a live cursor's query reads no row is evaluated as its plan
    /// starts, which is a T-SQL cursor's first fetch, whether it returns a row
    /// or not; a keyset's select list waits for the row (probed 2027-01-01
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("", "select 1 / 0 from t", 8134)]
    [DataRow("", "select 1 / 0 from t where v = 99", 8134)]
    [DataRow("fast_forward", "select 1 / 0 from t where v = 99", 8134)]
    [DataRow("", "select id from t where 1 / 0 = 1", 8134)]
    [DataRow("keyset", "select 1 / 0 from t where v = 99", 0)]
    [DataRow("", "select 1 / 0 from t where 1 = 0", 0)]
    public void ALiveCursorsConstants_StartWithItsFirstFetch(string kind, string query, int error)
    {
        using var connection = Rows().CreateOpenConnection();
        _ = connection.CreateCommand(Declare(kind, query)).ExecuteNonQuery();
        if (error == 0)
            IsNull(connection.CreateCommand("fetch next from c").ExecuteScalar());
        else
            AreEqual(error, ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand("fetch next from c").ExecuteScalar()).Number);
    }
}
