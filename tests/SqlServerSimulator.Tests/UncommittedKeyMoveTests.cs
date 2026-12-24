using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A key an open transaction deletes, or moves its row off, stays in real's
/// index as a ghost under that transaction's X, however many times the
/// transaction moves the row on: whatever reaches the key waits there, and
/// finds the row back under it when the transaction rolls back (probed
/// 2026-12-24 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class UncommittedKeyMoveTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Simulation Rows()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, v int not null, w int not null, index ix (w)); insert t values (1, 1, 1), (5, 5, 5), (9, 9, 9), (12, 12, 12)");
        return sim;
    }

    private const string List = "select string_agg(concat(k, ':', v), ',') within group (order by k) from t";

    [TestMethod]
    [DataRow("update t set k = 50 where k = 1; update t set k = 60 where k = 50", "update t set v = 100 where k = 1; select @@rowcount")]
    [DataRow("update t set k = 50 where k = 1; update t set k = 60 where k = 50", "update t set v = 100 from t join (values (1)) s (k) on s.k = t.k; select @@rowcount")]
    [DataRow("update t set k = 50 where k = 1; delete t where k = 50", "update t set v = 100 where k = 1; select @@rowcount")]
    [DataRow("update t set w = 50 where k = 1; update t set w = 60 where k = 1", "update t set v = 100 where w = 1; select @@rowcount")]
    [DataRow("update t set w = 50 where k = 1; update t set w = 60 where k = 1", "merge t using (values (1)) s (w) on t.w = s.w when matched then update set v = 100; select @@rowcount")]
    [DataRow("update t set v = 50 where k = 1; update t set v = 60 where k = 1", "update t set v = 100 from t join (values (1)) s (k) on s.k = t.k where t.v = 1; select @@rowcount")]
    [DataRow("update t set v = 50 where k = 1; delete t where k = 1", "update t set v = 100 where v = 1; select @@rowcount")]
    public async Task WriteOfARowWrittenTwice_WaitsAndLands(string twice, string write)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; " + twice).ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, write, TestContext.CancellationToken);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(1, (await blocked).Single());
        AreEqual("1:100,5:5,9:9,12:12", sim.ExecuteScalar(List));
    }

    /// <summary>The insert let through here left two rows with one primary key once the move rolled back.</summary>
    [TestMethod]
    [DataRow("update t set k = 50 where k = 1; update t set k = 60 where k = 50", "rollback", 1)]
    [DataRow("update t set k = 50 where k = 1; delete t where k = 50", "rollback", 1)]
    [DataRow("update t set k = 50 where k = 1; save tran s; update t set k = 60 where k = 50", "rollback tran s; commit", 50)]
    public async Task InsertOfAKeyMovedTwice_WaitsAndFindsItTaken(string twice, string end, int key)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; " + twice).ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, $"insert t values ({key}, 0, 0)", TestContext.CancellationToken);
        _ = holder.CreateCommand(end).ExecuteNonQuery();
        AreEqual(2627, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        AreEqual(4, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public async Task ReferenceToAKeyMovedTwice_WaitsForIt()
    {
        var sim = Rows();
        _ = sim.ExecuteNonQuery("create table c (k int not null references t (k))");
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set k = 50 where k = 1; update t set k = 60 where k = 50").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, "insert c values (1); select @@rowcount", TestContext.CancellationToken);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(1, (await blocked).Single());
    }

    /// <summary>
    /// A key over a computed column that isn't stored stands in no image of the
    /// row, and a rollback of its row's writes undoes them all the same.
    /// </summary>
    [TestMethod]
    [DataRow("create index ic on t (c)")]
    [DataRow("alter table t add constraint uc unique (c)")]
    public void RollbackUnderAKeyOnAnUnstoredColumn_UndoesEveryWrite(string key)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (k int not null primary key, a int not null, c as (a * 2)); insert t values (1, 1), (2, 2), (3, 3)", key);
        AreEqual("1:1,2:2,3:3 0", sim.ExecuteScalar("begin tran; update t set a = a + 100; update t set a = a + 100 where k = 1; delete t where k = 2; rollback; select concat(string_agg(concat(k, ':', a), ',') within group (order by k), ' ', @@trancount) from t"));
        AreEqual("1:5,2:2,3:3", sim.ExecuteScalar("begin tran; update t set a = 5 where k = 1; save tran s; update t set a = 6 where k = 1; rollback tran s; commit; select string_agg(concat(k, ':', a), ',') within group (order by k) from t"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE'"));
    }

    /// <summary>
    /// A rollback to a savepoint brings back the row as an earlier write of the
    /// same transaction left it, which a write judging that value waits for.
    /// </summary>
    [TestMethod]
    [DataRow("delete t where v = 7; select @@rowcount", "5:5,9:9,12:12")]
    [DataRow("update t set v = 70 where v = 7; select @@rowcount", "1:70,5:5,9:9,12:12")]
    public async Task WriteOfAValueASavepointRestores_WaitsForIt(string write, string expected)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = 7 where k = 1; save tran s; delete t where k = 1").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, write, TestContext.CancellationToken);
        _ = holder.CreateCommand("rollback tran s; commit").ExecuteNonQuery();
        AreEqual(1, (await blocked).Single());
        AreEqual(expected, sim.ExecuteScalar(List));
    }

    /// <summary>
    /// A read in key order waits at the key's place in the order, and returns
    /// its rows sorted whichever way the write ends.
    /// </summary>
    [TestMethod]
    [DataRow("delete t where k = 1", "k", "rollback", "1,5,9,12")]
    [DataRow("delete t where k = 1", "k", "commit", "5,9,12")]
    [DataRow("delete t where k = 12", "k", "rollback", "1,5,9,12")]
    [DataRow("delete t where k = 5", "k desc", "rollback", "12,9,5,1")]
    [DataRow("delete t where k = 5", "w", "rollback", "1,5,9,12")]
    [DataRow("delete t where k = 5; insert t values (5, 50, 5)", "k", "rollback", "1,5,9,12")]
    [DataRow("delete t where k = 5; insert t values (5, 50, 5)", "k", "commit", "1,5,9,12")]
    [DataRow("update t set k = 6 where k = 1", "k", "rollback", "1,5,9,12")]
    [DataRow("update t set k = 6 where k = 1", "k", "commit", "5,6,9,12")]
    [DataRow("update t set k = 6 where k = 1", "k", "update t set k = 20 where k = 6; commit", "5,9,12,20")]
    [DataRow("update t set k = 2 where k = 9", "k", "rollback", "1,5,9,12")]
    [DataRow("update t set k = 90 where k = 5", "k desc", "rollback", "12,9,5,1")]
    [DataRow("update t set w = 2 where k = 9", "w", "rollback", "1,5,9,12")]
    public async Task OrderedRead_WaitsAtTheKeyAndStaysSorted(string write, string orderBy, string end, string expected)
    {
        foreach (var isolation in (string[])["read committed", "repeatable read", "serializable"])
        {
            var sim = Rows();
            using var holder = sim.CreateOpenConnection();
            using var reader = sim.CreateOpenConnection();
            _ = holder.CreateCommand("begin tran; " + write).ExecuteNonQuery();
            var blocked = await sim.StartBlocked(reader, $"set transaction isolation level {isolation}; select k from t order by {orderBy}", TestContext.CancellationToken);
            _ = holder.CreateCommand(end).ExecuteNonQuery();
            AreEqual(expected, string.Join(',', await blocked), isolation);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" with (updlock)")]
    [DataRow(" with (repeatableread)")]
    public void OrderedTop_PassesADeleteItNeverReaches(string hint)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; delete t where k = 9").ExecuteNonQuery();
        AreEqual("1,5", sim.ExecuteScalar($"set lock_timeout 0; select string_agg(k, ',') from (select top 2 k from t{hint} order by k) x"));
    }

    /// <summary>
    /// Writers that only roll back leave every read the whole table to return,
    /// and every key taken, at whatever moment it looks: a scan of the heap or
    /// in key order, a seek, a write's own read of its target, a uniqueness
    /// check.
    /// </summary>
    [TestMethod]
    public void RolledBackWrites_NeverShow()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, v int not null, n int not null, p char(1500) not null default 'x', index ix (v)); insert t (k, v, n) select value * 10, value * 10, 0 from generate_series(1, 20)");
        string[] writes =
        [
            "delete t where k = {0}", "delete t where k <= 60", "update t set k = k + 5 where k = {0}; update t set k = k + 26 where k = {0} + 5",
            "update t set v = v + 5 where k = {0}; update t set v = v - 95 where k = {0}", "delete t where k = {0}; insert t (k, v, n) values ({0}, {0}, 0)",
            "update t set k = 1 where k = {0}; delete t where k = 1",
        ];
        string[] reads =
        [
            "select k from t", "select k from t order by k", "select v from t order by v", "select k from t where v > 0 order by k", "select k from t with (updlock) where v % 10 = 0",
            "select k from t with (repeatableread) order by k", "set transaction isolation level serializable; select k from t where k > 0 order by k",
        ];
        string[] increments =
        [
            "update t set n = n + 1 where k = {0}", "update t set n = n + 1 where v = {0}", "merge t using (values ({0})) s (v) on t.v = s.v when matched then update set n = n + 1;",
        ];
        const string whole = "10,20,30,40,50,60,70,80,90,100,110,120,130,140,150,160,170,180,190,200";
        var (writing, landed) = (2, 0);
        var wrong = new System.Collections.Concurrent.ConcurrentQueue<string>();

        void Run(int seed, Action<System.Data.Common.DbConnection, Random> step, Func<bool> more)
        {
            var random = new Random(seed);
            using var connection = sim.CreateOpenConnection();
            while (more() && wrong.IsEmpty)
            {
                try
                {
                    step(connection, random);
                }
                catch (SimulatedSqlException deadlock) when (deadlock.Number == 1205)
                {
                }
            }
        }

        Action Writer(int seed) => () =>
        {
            var left = 250;
            try
            {
                Run(seed, (connection, random) => connection.CreateCommand($"begin tran; {string.Format(System.Globalization.CultureInfo.InvariantCulture, writes[random.Next(writes.Length)], random.Next(1, 21) * 10)}; rollback").ExecuteNonQuery(), () => left-- > 0);
            }
            finally
            {
                _ = Interlocked.Decrement(ref writing);
            }
        };
        Action Reader(int seed) => () => Run(seed, (connection, random) =>
        {
            var read = reads[random.Next(reads.Length)];
            var keys = new List<int>();
            using (var reader = connection.CreateCommand(read).ExecuteReader())
            {
                while (reader.Read())
                    keys.Add(reader.GetInt32(0));
            }
            if (!read.Contains("order by", StringComparison.Ordinal))
                keys.Sort();
            if (string.Join(',', keys) is var got && got != whole)
                wrong.Enqueue($"{read}: {got}");
        }, () => Volatile.Read(ref writing) != 0);

        Parallel.Invoke(
            new ParallelOptions { CancellationToken = TestContext.CancellationToken, MaxDegreeOfParallelism = 6 },
            Writer(1), Writer(2), Reader(3), Reader(4),
            () => Run(5, (connection, random) =>
            {
                _ = connection.CreateCommand(string.Format(System.Globalization.CultureInfo.InvariantCulture, increments[random.Next(increments.Length)], random.Next(1, 21) * 10)).ExecuteNonQuery();
                landed++;
            }, () => Volatile.Read(ref writing) != 0),
            () => Run(6, (connection, random) =>
            {
                try
                {
                    _ = connection.CreateCommand($"insert t (k, v, n) values ({random.Next(1, 21) * 10}, 0, 0)").ExecuteNonQuery();
                    wrong.Enqueue("a taken key was inserted");
                }
                catch (SimulatedSqlException taken) when (taken.Number == 2627)
                {
                }
            }, () => Volatile.Read(ref writing) != 0));

        IsEmpty(wrong);
        AreEqual($"{whole} {landed}", sim.ExecuteScalar("select concat(string_agg(k, ',') within group (order by k), ' ', sum(n)) from t"));
    }

    /// <summary>
    /// An ordered read takes its order once, where real walks the index as it
    /// goes: a row whose key other sessions move and commit meanwhile is still
    /// returned in its place, and only once.
    /// </summary>
    [TestMethod]
    [DataRow("select k from t order by k")]
    [DataRow("select k from t order by k desc")]
    [DataRow("select k from t with (repeatableread) order by k")]
    [DataRow("select v from t order by v")]
    [DataRow("select top 30 v from t order by v desc")]
    public void CommittedMoves_LeaveOrderedReadsSorted(string read)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, id int not null, v int not null, index ix (v)); insert t select value * 10, value, value * 10 from generate_series(1, 100)");
        var moving = 2;
        var unsorted = new System.Collections.Concurrent.ConcurrentQueue<string>();

        Action Mover(int seed) => () =>
        {
            var random = new Random(seed);
            using var connection = sim.CreateOpenConnection();
            for (var move = 0; move < 200; move++)
            {
                // Two movers never pick one key: each ends its own in its own digit.
                var to = (random.Next(1, 101) * 10) + (seed * 4) + (move % 4);
                try
                {
                    _ = connection.CreateCommand($"update t set k = {to}, v = {to} where id = {random.Next(1, 101)}").ExecuteNonQuery();
                }
                catch (SimulatedSqlException refused) when (refused.Number is 1205 or 2627)
                {
                }
            }
            _ = Interlocked.Decrement(ref moving);
        };

        Parallel.Invoke(
            new ParallelOptions { CancellationToken = TestContext.CancellationToken, MaxDegreeOfParallelism = 3 },
            Mover(1),
            Mover(2),
            () =>
            {
                using var connection = sim.CreateOpenConnection();
                while (Volatile.Read(ref moving) != 0)
                {
                    try
                    {
                        var values = Extensions.FirstColumn(connection, read).ConvertAll(static value => (int)value!);
                        var sorted = read.EndsWith("desc", StringComparison.Ordinal) ? values.OrderDescending() : values.Order();
                        if (!values.SequenceEqual(sorted))
                            unsorted.Enqueue(string.Join(',', values));
                    }
                    catch (SimulatedSqlException deadlock) when (deadlock.Number == 1205)
                    {
                    }
                }
            });

        IsEmpty(unsorted);
        AreEqual(100, sim.ExecuteScalar("select count(*) from t"));
    }
}
