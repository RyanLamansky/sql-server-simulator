using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A transaction that deletes a key and inserts it again leaves the row at a
/// new address here, where real's index keeps the key in place. Every reader
/// and writer that meets the key while that transaction is open waits on it
/// and then reads or writes the row the key holds once the transaction
/// settles, as real does (probed 2026-10-03 against SQL Server 2025) — none of
/// them may pass the key by, read the deleted row, or leave the row it read
/// unlocked.
/// </summary>
[TestClass]
public sealed class KeyReinsertConcurrencyTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Simulation Accounts()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table acc (id int not null primary key, bal int not null); insert acc values (1, 10), (2, 20), (3, 30)");
        return sim;
    }

    /// <summary>However fast keys are deleted and put back, a read meets each once, at every level and in whatever order its index runs.</summary>
    [TestMethod]
    [DataRow("k", "select k from t")]
    [DataRow("k", "select k from t where k > 0")]
    [DataRow("k", "select k, p from t where v between 1 and 100")]
    [DataRow("k", "select k from t where v in (9, 7, 5, 3, 1, 2, 4, 6, 8, 10, 11, 12)")]
    [DataRow("k", "select k from t where v > 0 order by v")]
    [DataRow("k", "select a.k from t a join t b on b.k = a.k")]
    [DataRow("k desc", "select k from t")]
    [DataRow("k desc", "select k from t where k > 0")]
    [DataRow("k desc", "select k from t with (repeatableread)")]
    [DataRow("k desc", "select k from t with (updlock) where v > 0")]
    public void ReadBesideKeysPutBackWithoutPause_MeetsEachOnce(string key, string read)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (k int not null, v int not null, p int not null default 0, primary key ({key}), index iv (v)); insert t (k, v) select value, value from generate_series(1, 12)");
        var reading = 1;
        var restorers = Enumerable.Range(0, 3).Select(seed => new Thread(() =>
        {
            using var connection = sim.CreateOpenConnection();
            while (Volatile.Read(ref reading) == 1)
            {
                for (var k = seed + 1; k <= 12; k += 3)
                    _ = connection.CreateCommand($"begin tran; delete t where k = {k}; insert t (k, v) values ({k}, {k}); commit").ExecuteNonQuery();
            }
        })).ToArray();
        Array.ForEach(restorers, static thread => thread.Start());
        try
        {
            using var reader = sim.CreateOpenConnection();
            using var command = reader.CreateCommand(read);
            for (var pass = 0; pass < 100; pass++)
            {
                var keys = new List<int>();
                using var rows = command.ExecuteReader();
                while (rows.Read())
                    keys.Add(rows.GetInt32(0));
                AreEqual("1 2 3 4 5 6 7 8 9 10 11 12", string.Join(' ', keys.Order()));
            }
        }
        finally
        {
            Volatile.Write(ref reading, 0);
            Array.ForEach(restorers, static thread => thread.Join());
        }
    }

    /// <summary>
    /// A row given the key others have is met by a read come to the middle of
    /// them, though it lies ahead of them all and the writes since are too many
    /// to go by one at a time.
    /// </summary>
    [TestMethod]
    [DataRow("select id, p from t where a between 1 and 300")]
    [DataRow("select id, p from t where k = 1")]
    [DataRow("select id, p from t")]
    public void ReadBesideManyWrites_MeetsARowGivenTheOthersKey(string read)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (k int not null, id int not null, a int not null, b int not null default 0, p char(2000) not null default 'x');
            create clustered index cx on t (k);
            create index ia on t (a);
            insert t (k, id, a) values (2, 1, 1);
            insert t (k, id, a) select 1, value, value from generate_series(2, 1000);
            update t set k = 1 where id = 1
            """);
        using var reader = sim.CreateOpenConnection();
        using var command = reader.CreateCommand(read);
        using var rows = command.ExecuteReader();
        var ids = new List<int>();
        while (rows.Read())
        {
            ids.Add(rows.GetInt32(0));
            if (ids.Count == 30)
                _ = sim.ExecuteNonQuery("declare @i int = 0; while @i < 8 begin update t set b = b + 1 where id > 900; set @i += 1 end");
        }
        CollectionAssert.AreEqual(Enumerable.Range(1, read.Contains("300") ? 300 : 1000).ToArray(), ids.Order().ToArray());
    }

    /// <summary>
    /// A scan that waits for nothing reads on among the rows sharing a clustered
    /// key once another session has written the table, as one that waits does.
    /// </summary>
    [TestMethod]
    [DataRow("nolock", "delete t where id = 5")]
    [DataRow("nolock", "insert t values (999, 1, 'n')")]
    [DataRow("readpast", "delete t where id = 5")]
    [DataRow("readpast", "update t set k = 1 where id = 300")]
    [DataRow("holdlock", "select 1")]
    [DataRow("repeatableread", "insert t values (999, 1, 'n')")]
    public void ScanBesideAWrite_ReadsOnAmongTheRowsOfAKey(string hint, string write)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int not null, k int not null, p char(2000) not null); create clustered index cx on t (k); insert t select value, value / 200, 'x' from generate_series(1, 400)");
        using var reader = sim.CreateOpenConnection();
        using var command = reader.CreateCommand($"select id, p from t with ({hint})");
        using var rows = command.ExecuteReader();
        var ids = new List<int>();
        while (rows.Read())
        {
            ids.Add(rows.GetInt32(0));
            if (ids.Count == 100)
                _ = sim.ExecuteNonQuery(write);
        }
        AreEqual(string.Join(' ', Enumerable.Range(1, 400)), string.Join(' ', ids.Where(static id => id != 999).Order()));
    }

    /// <summary>
    /// Rows sharing a clustered key are each met once beside a transaction that
    /// gives some of them their key anew, or another, whatever it does in the
    /// end.
    /// </summary>
    [TestMethod]
    [DataRow("k = 2", "id = 3", "rollback")]
    [DataRow("k = k", "id = 3", "rollback")]
    [DataRow("k = k", "id = 1", "rollback")]
    [DataRow("k = k", "id = 3", "commit")]
    [DataRow("k = k", "id between 2 and 5", "commit")]
    public async Task ReadBesideAKeyBeingAssigned_MeetsEachRowOfItOnce(string set, string of, string end)
    {
        foreach (var read in new[] { "select id from t", "select id from t where k = 1", "select id from t with (repeatableread) where a > 0" })
        {
            var sim = new Simulation();
            _ = sim.ExecuteNonQuery("create table t (k int not null, id int not null, a int not null); create clustered index cx on t (k); create index ia on t (a); insert t select 1, value, value from generate_series(1, 6); update t set k = 1 where id = 2");
            using var writer = sim.CreateOpenConnection();
            using var reader = sim.CreateOpenConnection();
            _ = writer.CreateCommand($"begin tran; update t set {set} where {of}").ExecuteNonQuery();
            var blocked = await sim.StartBlocked(reader, read, TestContext.CancellationToken);
            _ = writer.CreateCommand(end).ExecuteNonQuery();
            AreEqual("1 2 3 4 5 6", string.Join(' ', (await blocked).Order()), read);
        }
    }

    /// <summary>
    /// A delete undone between a read's finding its rows and putting them in
    /// order leaves the row where it was: met once, there, and not again or not
    /// at all.
    /// </summary>
    [TestMethod]
    [DataRow("select k from t")]
    [DataRow("select k from t with (repeatableread) where v > 0")]
    public void ReadBesideDeletesRolledBackWithoutPause_MeetsEachOnce(string read)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, v int not null, p char(100) not null default 'x', index ix (v)); insert t (k, v) select value, value from generate_series(1, 40)");
        var reading = 1;
        var writers = Enumerable.Range(0, 2).Select(seed => new Thread(() =>
        {
            using var connection = sim.CreateOpenConnection();
            for (var k = seed; Volatile.Read(ref reading) == 1; k = (k + 7) % 40)
                _ = connection.CreateCommand($"begin tran; delete t where k = {k + 1}; insert t (k, v) values ({k + 1}, {k + 1}); rollback").ExecuteNonQuery();
        })).ToArray();
        Array.ForEach(writers, static thread => thread.Start());
        try
        {
            using var reader = sim.CreateOpenConnection();
            using var command = reader.CreateCommand(read);
            var whole = string.Join(' ', Enumerable.Range(1, 40));
            for (var pass = 0; pass < 2000; pass++)
            {
                var keys = new List<int>();
                using var rows = command.ExecuteReader();
                while (rows.Read())
                    keys.Add(rows.GetInt32(0));
                AreEqual(whole, string.Join(' ', keys));
            }
        }
        finally
        {
            Volatile.Write(ref reading, 0);
            Array.ForEach(writers, static thread => thread.Join());
        }
    }

    /// <summary>
    /// A read whose client is slow meets every row, though time after time a
    /// write of more rows than the seek journal keeps has it list them again,
    /// or none was kept before it, over a key that may repeat, and keys ahead of
    /// it are deleted and put back.
    /// </summary>
    [TestMethod]
    [DataRow("primary key (k)", "select k, p from t")]
    [DataRow("primary key (k)", "select k, p from t where k < 1000")]
    [DataRow("primary key (k)", "select k, p from t with (nolock) where k < 1000")]
    [DataRow("index ci clustered (k desc)", "select k, p from t")]
    public void ReadBesideMoreWritesThanTheJournalKeeps_MeetsEveryRow(string key, string read)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            $"create table t (k int not null, v int not null, p varchar(8000) not null, {key})",
            "insert t select value, 0, replicate('x', 8000) from generate_series(1, 200); insert t select value, 0, '' from generate_series(1001, 1600)");
        using var reader = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        using var command = reader.CreateCommand(read);
        using var rows = command.ExecuteReader();
        var keys = new List<int>();
        while (rows.Read())
        {
            if (rows.GetInt32(0) is not (var k and < 1000))
                continue;
            keys.Add(k);
            // Well past the row the reader stopped at, whose lock it keeps. A
            // delete that seeks would have the journal kept.
            var ahead = key.Contains("desc") ? k - 30 : k + 30;
            if (ahead is > 0 and <= 200)
                _ = writer.CreateCommand($"{(key.Contains("desc") ? "" : "update t set v = v + 1 where k > 1000;")} begin tran; delete t where k {(key.Contains("desc") ? "+ 0 " : "")}= {ahead}; insert t values ({ahead}, 1, replicate('y', 8000)); commit").ExecuteNonQuery();
        }
        CollectionAssert.AreEqual(Enumerable.Range(1, 200).ToArray(), keys.Order().ToArray());
    }

    /// <summary>A read that has fallen behind a writer that never pauses catches up with it, whichever way its writes end.</summary>
    [TestMethod]
    [DataRow("select count(*) from t", "commit")]
    [DataRow("select count(*) from t", "rollback")]
    [DataRow("select count(*) from t where k between 1 and 1000000", "commit")]
    [DataRow("select count(*) from t where k between 1 and 1000000", "rollback")]
    public async Task ReadBehindASteadyWriter_CatchesUp(string read, string end)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, v int not null); insert t select value, 0 from generate_series(1, 60000)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = v where k = 100").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, read, TestContext.CancellationToken);
        var writing = 1;
        var writer = new Thread(() =>
        {
            using var connection = sim.CreateOpenConnection();
            for (var from = 1000; Volatile.Read(ref writing) == 1; from = from == 50000 ? 1000 : from + 1000)
                _ = connection.CreateCommand($"begin tran; update t set v = v + 1 where k between {from} and {from + 1999}; {end}").ExecuteNonQuery();
        });
        writer.Start();
        try
        {
            await Task.Delay(50, TestContext.CancellationToken);
            _ = holder.CreateCommand("rollback").ExecuteNonQuery();
            AreEqual(60000, (await blocked.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken))[0]);
        }
        finally
        {
            Volatile.Write(ref writing, 0);
            writer.Join();
        }
    }

    /// <summary>A row moved behind the place a paused read has reached isn't read there, though enough is written since to have the rows listed again.</summary>
    [TestMethod]
    public async Task RowMovedBehindAPausedRead_IsPassedOver()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, p char(8000) not null); insert t select value * 10, 'x' from generate_series(1, 100)");
        using var reader = sim.CreateOpenConnection();
        using var command = reader.CreateCommand("select k, p from t where k between 1 and 5000");
        using var rows = command.ExecuteReader();
        var keys = new List<int>();
        while (rows.Read())
        {
            keys.Add(rows.GetInt32(0));
            if (keys.Count != 10)
                continue;
            // Past the time the read has the journal kept for it.
            await Task.Delay(300, TestContext.CancellationToken);
            _ = sim.ExecuteNonQuery("update t set k = 5 where k = 800; insert t select value * 10 + 20001, 'x' from generate_series(1, 600)");
        }
        CollectionAssert.AreEqual(Enumerable.Range(1, 100).Select(static n => n * 10).Where(static k => k != 800).ToArray(), keys);
    }

    /// <summary>A row moved behind the place a waiting read has reached isn't read there.</summary>
    [TestMethod]
    [DataRow(10)]
    [DataRow(700)]
    public async Task RowMovedBehindARead_IsPassedOver(int inserted)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, v int not null); insert t select value * 10, 0 from generate_series(1, 1000)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = v where k = 100").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "select k from t where k between 1 and 9000", TestContext.CancellationToken);
        _ = holder.CreateCommand($"update t set k = 5 where k = 5000; insert t select value * 10 + 20001, 0 from generate_series(1, {inserted}); commit").ExecuteNonQuery();
        CollectionAssert.AreEqual(Enumerable.Range(1, 900).Select(static n => n * 10).Where(static k => k != 5000).ToArray(), (await blocked).Cast<int>().ToArray());
    }

    /// <summary>What another request of its own transaction deletes, a scan reads as its statement found it, whatever shares the key.</summary>
    [TestMethod]
    [DataRow("k")]
    [DataRow("k desc")]
    public void ScanBesideItsOwnTransactionsDelete_ReadsTheRowsItFound(string key)
    {
        var sim = new Simulation();
        sim.ExecuteBatches($"create table t (id int not null, k int not null, p char(8000) not null, index cx clustered ({key}))", "insert t select value, value / 20, 'x' from generate_series(1, 150)");
        using var connection = sim.CreateOpenConnection();
        using var transaction = connection.BeginTransaction();
        using var read = connection.CreateCommand("select id, p from t");
        read.Transaction = transaction;
        var ids = new List<int>();
        using (var rows = read.ExecuteReader())
        {
            while (rows.Read())
            {
                ids.Add(rows.GetInt32(0));
                if (ids.Count != 40)
                    continue;
                using var delete = connection.CreateCommand("delete t where id % 7 = 0");
                delete.Transaction = transaction;
                _ = delete.ExecuteNonQuery();
            }
        }
        CollectionAssert.AreEqual(Enumerable.Range(1, 150).ToArray(), ids.Order().ToArray());
    }

    /// <summary>A range listed again is read to its end though it holds too much of the table by then for a seek to begin with.</summary>
    [TestMethod]
    [DataRow("k")]
    [DataRow("v")]
    public async Task RangeGrownWhileItsReadWaits_IsReadToItsEnd(string column)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, v int not null, w int not null default 0, index iv (v)); insert t (k, v) select value * 10, value * 10 from generate_series(1, 4000)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = v where k = 100").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, $"select k, w from t where {column} between 1 and 9000", TestContext.CancellationToken);
        _ = holder.CreateCommand("insert t (k, v) select value * 10 + 5, value * 10 + 5 from generate_series(1, 890); commit").ExecuteNonQuery();
        var read = (await blocked).Cast<int>().ToList();
        CollectionAssert.IsSubsetOf(Enumerable.Range(1, 900).Select(static n => n * 10).ToArray(), read);
        CollectionAssert.AllItemsAreUnique(read);
    }

    /// <summary>A read waits for a key in flight as it comes to it, and not for one its <c>TOP</c> stops short of (probed 2026-12-25 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select top (1) bal from acc where id between 1 and 3")]
    [DataRow("select top (1) bal from acc where id in (3, 2, 1)")]
    [DataRow("select top (1) bal from acc")]
    [DataRow("select top (1) bal from acc with (repeatableread)")]
    public void ReadStoppingShortOfTheKey_DoesntWait(string read)
    {
        var sim = Accounts();
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; delete acc where id = 2; insert acc values (2, 25)").ExecuteNonQuery();
        AreEqual(10, reader.CreateCommand($"set lock_timeout 0; {read}").ExecuteScalar());
    }

    /// <summary>A row a writer moved ahead is read in its new place (probed 2026-12-25 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("commit", "1 3 2 4")]
    [DataRow("rollback", "1 2 3 4")]
    public async Task SeekWaitingOnAMovedRow_ReadsItWhereItGoes(string settle, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, v int not null, index iv (v)); insert t values (1, 10), (2, 20), (3, 30), (4, 40)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = 35 where k = 2").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "select k from t where v between 10 and 40", TestContext.CancellationToken);
        _ = holder.CreateCommand(settle).ExecuteNonQuery();
        AreEqual(expected, string.Join(' ', await blocked));
    }

    [TestMethod]
    [DataRow("update t set bal = t.bal + d.delta from acc t join (values (2, 100)) d (id, delta) on t.id = d.id; select @@rowcount")]
    [DataRow("update t set bal = t.bal + d.delta from (values (2, 100)) d (id, delta) join acc t on t.id = d.id; select @@rowcount")]
    [DataRow("update t set bal = t.bal + d.delta from acc t join (values (2, 100)) d (id, delta) on t.id = d.id where t.id = 2; select @@rowcount")]
    [DataRow("update t set bal = t.bal + 100 from acc t join acc p on p.id = t.id where p.id = 2; select @@rowcount")]
    [DataRow("merge acc as t using (values (2, 100)) as d (id, delta) on t.id = d.id when matched then update set bal = t.bal + d.delta when not matched then insert values (d.id, d.delta); select @@rowcount")]
    [DataRow("update acc set bal = bal + 100 where id = 2; select @@rowcount")]
    [DataRow("begin tran; update acc set bal = bal + 100 where id = 2; select @@rowcount; commit")]
    public async Task WriterMeetingTheKey_WritesTheReinsertedRow(string write)
    {
        var sim = Accounts();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; delete acc where id = 2; insert acc values (2, 25)").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, write, TestContext.CancellationToken);
        _ = holder.CreateCommand("commit").ExecuteNonQuery();

        AreEqual(1, (await blocked).Single());
        AreEqual("1:10,2:125,3:30", sim.ExecuteScalar("select string_agg(concat(id, ':', bal), ',') within group (order by id) from acc"));
    }

    [TestMethod]
    [DataRow("select bal from acc with (updlock) where id = 2")]
    [DataRow("select bal from acc with (updlock, holdlock) where id = 2")]
    [DataRow("set transaction isolation level repeatable read; select bal from acc where id = 2")]
    [DataRow("set transaction isolation level serializable; select bal from acc where id = 2")]
    public async Task LockingSeekMeetingTheKey_ReadsTheReinsertedRow(string read)
    {
        var sim = Accounts();
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; delete acc where id = 2; insert acc values (2, 25)").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "begin tran; " + read, TestContext.CancellationToken);
        _ = holder.CreateCommand("commit").ExecuteNonQuery();

        AreEqual(25, (await blocked).Single());
        _ = reader.CreateCommand("commit; set transaction isolation level read committed").ExecuteNonQuery();
    }

    /// <summary>
    /// A SERIALIZABLE scan's key fence is taken over the keys the table holds
    /// as the scan starts, which a key deleted in flight is missing from: the
    /// scan still locks it as it reads the row put back under it, so a later
    /// write of the key waits for the reader.
    /// </summary>
    [TestMethod]
    [DataRow("serializable")]
    [DataRow("repeatable read")]
    public async Task LockingScanMeetingTheKey_ReadsAndHoldsTheReinsertedRow(string isolation)
    {
        var sim = Accounts();
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; delete acc where id = 3; insert acc values (3, 33)").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, $"set transaction isolation level {isolation}; begin tran; select sum(bal) from acc", TestContext.CancellationToken);
        _ = holder.CreateCommand("commit").ExecuteNonQuery();

        AreEqual(63, (await blocked).Single());
        _ = holder.CreateCommand("set lock_timeout 0").ExecuteNonQuery();
        AreEqual(1222, Throws<SimulatedSqlException>(() => holder.CreateCommand("update acc set bal = bal + 1 where id = 3").ExecuteNonQuery()).Number);
        _ = reader.CreateCommand("commit; set transaction isolation level read committed").ExecuteNonQuery();
    }

    /// <summary>
    /// A heap has no index order to keep a key's place, so a repeatable-read
    /// scan waiting on one row passes a key another transaction deletes and
    /// inserts again into a slot the scan has already read, and counts one row
    /// short; the next scan meets it. Real's heap scan does the same (probed
    /// 2026-10-07 against SQL Server 2025: 8 rows summing 45, then 9).
    /// </summary>
    [TestMethod]
    public async Task RepeatableReadHeapScan_PassesAKeyReinsertedBehindIt()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table hp (k int constraint uq_hp unique, v int); insert hp select value, value from generate_series(1, 10); delete hp where k = 2");
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = writer.CreateCommand("begin tran; update hp set v = v where k = 5").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "set transaction isolation level repeatable read; begin tran; select sum(v) from hp; select count(*) from hp", TestContext.CancellationToken);
        _ = writer.CreateCommand("delete hp where k = 8; insert hp values (8, 8); commit").ExecuteNonQuery();

        CollectionAssert.AreEqual(new object[] { 45, 9 }, await blocked);
        _ = reader.CreateCommand("commit; set transaction isolation level read committed").ExecuteNonQuery();
    }

    /// <summary>
    /// A range seek waiting on another transaction's uncommitted insert, while
    /// that transaction deletes a later key or moves it out of the range,
    /// reads the range as it stands once the wait ends: the inserted row, and
    /// not the key that left (probed 2026-10-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("delete acc where id = 3; commit")]
    [DataRow("update acc set id = 9 where id = 3; commit")]
    public async Task RangeSeekWaitingOnAnInsert_PassesAKeyThatLeftTheRange(string settle)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table acc (id int not null primary key, bal int not null); insert acc values (1, 10), (3, 30), (4, 40)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; insert acc values (2, 20)").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "select id from acc where id between 1 and 4", TestContext.CancellationToken);
        _ = holder.CreateCommand(settle).ExecuteNonQuery();

        CollectionAssert.AreEqual(new object[] { 1, 2, 4 }, await blocked);
    }

    [TestMethod]
    public async Task ScanMeetingADeleteThatRollsBack_ReadsTheRestoredRow()
    {
        var sim = Accounts();
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; delete acc where id = 2").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "select count(*) from acc with (updlock)", TestContext.CancellationToken);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();

        AreEqual(3, (await blocked).Single());
    }

    /// <summary>
    /// Transfers that each delete and reinsert one account and credit
    /// another, run from several sessions at once, keep the total: no
    /// session reads an account's balance off a row another has already
    /// replaced, and no credit misses the row its account moved to.
    /// </summary>
    [TestMethod]
    public void ConcurrentDeleteReinsertTransfers_ConserveTheTotal()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table acc (id int not null primary key, bal int not null); insert acc select value, 1000 from generate_series(1, 4)");
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var threads = Enumerable.Range(0, 4).Select(t => new Thread(() =>
        {
            using var conn = sim.CreateOpenConnection();
            var random = new Random(t);
            for (var i = 0; i < 60; i++)
            {
                var a = random.Next(1, 5);
                var b = (a % 4) + 1;
                try
                {
                    _ = conn.CreateCommand($"""
                        begin try begin tran;
                        declare @va int = (select bal from acc with (updlock, holdlock) where id = {a});
                        delete acc where id = {a};
                        insert acc values ({a}, @va - 7);
                        update acc set bal = bal + 7 where id = {b};
                        if @@rowcount <> 1 raiserror('credit missed', 16, 1);
                        commit;
                        end try begin catch if @@trancount > 0 rollback; throw; end catch
                        """).ExecuteNonQuery();
                }
                catch (SimulatedSqlException e) when (e.Number == 1205)
                {
                }
                catch (Exception e)
                {
                    failures.Enqueue(e);
                    return;
                }
            }
        })).ToArray();
        foreach (var thread in threads)
            thread.Start();
        foreach (var thread in threads)
            IsTrue(thread.Join(60_000));

        IsEmpty(failures);
        AreEqual("4:4000", sim.ExecuteScalar("select concat(count(*), ':', sum(bal)) from acc"));
    }

    /// <summary>
    /// A keyset cursor's fetch of a member another transaction is deleting
    /// and putting back waits on it, then reads the row the key holds — the
    /// reinserted one after a commit, the restored one after a rollback —
    /// whatever its concurrency (probed 2026-10-03 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("optimistic", "commit", 25)]
    [DataRow("optimistic", "rollback", 20)]
    [DataRow("scroll_locks", "commit", 25)]
    [DataRow("scroll_locks", "rollback", 20)]
    [DataRow("read_only", "commit", 25)]
    public async Task KeysetFetchOfAMovingMember_ReadsTheSettledRow(string concurrency, string settle, int expected)
    {
        var sim = Accounts();
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand($"begin tran; declare c cursor global keyset {concurrency} for select bal, id from acc where id in (1, 2) order by id; open c; fetch next from c").ExecuteScalar();

        _ = holder.CreateCommand("begin tran; delete acc where id = 2; insert acc values (2, 25)").ExecuteNonQuery();
        var fetch = await sim.StartBlocked(reader, "fetch next from c; select @@fetch_status", TestContext.CancellationToken);
        _ = holder.CreateCommand(settle).ExecuteNonQuery();

        CollectionAssert.AreEqual(new object?[] { expected, 0 }, await fetch);
        _ = reader.CreateCommand("close c; deallocate c; commit").ExecuteNonQuery();
    }

    /// <summary>
    /// An OPTIMISTIC cursor's positioned UPDATE of a row another transaction
    /// is deleting and putting back waits on it, then finds the row it
    /// fetched gone: the optimistic conflict (Msg 16934, then Msg 16947),
    /// where it once wrote nothing and reported success (probed 2026-10-03
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task OptimisticPositionedUpdate_OfAMovingRow_IsAConflict()
    {
        var sim = Accounts();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; declare c cursor global keyset optimistic for select id, bal from acc where id = 2 for update of bal; open c; fetch next from c").ExecuteScalar();

        _ = holder.CreateCommand("begin tran; delete acc where id = 2; insert acc values (2, 25)").ExecuteNonQuery();
        var update = await sim.StartBlocked(writer, "update acc set bal = bal + 1 where current of c", TestContext.CancellationToken);
        _ = holder.CreateCommand("commit").ExecuteNonQuery();

        AreEqual(16947, (await ThrowsAsync<SimulatedSqlException>(() => update)).Number);
        _ = writer.CreateCommand("rollback; deallocate c").ExecuteNonQuery();
        AreEqual(25, sim.ExecuteScalar("select bal from acc where id = 2"));
    }

    /// <summary>
    /// A SERIALIZABLE seek through a heap's unique nonclustered key locks the
    /// row it finds, which a key deleted and put back elsewhere moves: the
    /// row read after the wait is locked as it is read, so a later write of
    /// it waits for the reader.
    /// </summary>
    [TestMethod]
    public async Task SerializableSeekThroughAHeapsUniqueKey_HoldsTheReinsertedRow()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table acc (id int not null primary key nonclustered, bal int not null); insert acc values (1, 10), (2, 20), (3, 30)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();

        _ = holder.CreateCommand("begin tran; delete acc where id = 2; insert acc values (2, 25)").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "set transaction isolation level serializable; begin tran; select bal from acc where id = 2", TestContext.CancellationToken);
        _ = holder.CreateCommand("commit").ExecuteNonQuery();

        AreEqual(25, (await blocked).Single());
        _ = holder.CreateCommand("set lock_timeout 0").ExecuteNonQuery();
        AreEqual(1222, Throws<SimulatedSqlException>(() => holder.CreateCommand("update acc set bal = bal + 1 where id = 2").ExecuteNonQuery()).Number);
        _ = reader.CreateCommand("commit; set transaction isolation level read committed").ExecuteNonQuery();
    }

    /// <summary>A write that names its key's column in full seeks it as it does by the bare name, so it neither scans the table nor waits for another row's writer (probed 2026-12-29 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("update dbo.t set v = 1 where dbo.t.id = 5")]
    [DataRow("declare @i int = 5; update dbo.t set dbo.t.v = 1 where [dbo].[t].[id] = @i")]
    [DataRow("update t set v = 1 where simulated.dbo.t.k = 50")]
    [DataRow("delete dbo.t where dbo.t.id = 5")]
    [DataRow("set transaction isolation level serializable; update dbo.t set v = 1 where dbo.t.id = 5")]
    [DataRow("merge dbo.t using (select 5 id) s on s.id = dbo.t.id when matched then update set v = 1;")]
    [DataRow("update s set v = 1 where dbo.s.id = 5")]
    public void WriteNamingItsColumnInFull_Seeks(string write)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int not null primary key, k int not null unique, v int not null); insert t select value, value * 10, 0 from generate_series(1, 50); create synonym s for t");
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = 7 where id = 30; insert t values (900, 9000, 0)").ExecuteNonQuery();
        AreEqual(1, writer.CreateCommand($"set lock_timeout 0; {write}").ExecuteNonQuery());
    }
}
