using System.Collections.Concurrent;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// READPAST on a write, the way a queue is taken off a table: rows other
/// sessions have locked are passed over and don't count toward TOP (probed
/// 2026-12-25 against SQL Server 2025; <c>tools/concurrency</c> holds the
/// captured answers).
/// </summary>
[TestClass]
public sealed class ReadPastWriteTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Simulation Queue(string key = "id int not null primary key")
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table q ({key}, state int not null, v int not null default 0); insert q (id, state) values (1, 0), (2, 0), (3, 0), (4, 1)");
        return sim;
    }

    [TestMethod]
    [DataRow("delete top (1) q with (rowlock, readpast) output deleted.id where state = 0")]
    [DataRow("delete top (1) from q with (readpast) output deleted.id where state = 0")]
    [DataRow("update top (1) q with (updlock, readpast, rowlock) set state = 1 output inserted.id where state = 0")]
    [DataRow("with n as (select top (1) * from q with (rowlock, readpast) where state = 0 order by id) delete n output deleted.id")]
    [DataRow("with n as (select top (1) * from q with (rowlock, readpast) where state = 0 order by id) update n set state = 1 output inserted.id from n join (values (0), (7)) s (state) on s.state = n.state")]
    [DataRow("delete n output deleted.id from (select top (1) * from q with (readpast) where state = 0 order by id) n")]
    [DataRow("update top (1) q set state = 1 output inserted.id from q with (readpast) join (values (0), (7)) s (state) on s.state = q.state")]
    [DataRow("delete top (1) q output deleted.id from q with (readpast) join (values (0), (7)) s (state) on s.state = q.state")]
    public void RowAnotherSessionHolds_IsPassedOver(string take)
    {
        foreach (var held in (string[])["update q set v = 9 where id = 1", "delete q where id = 1", "select id from q with (updlock) where id = 1", "select id from q with (xlock) where id = 1"])
        {
            foreach (var key in (string[])["id int not null primary key", "id int not null"])
            {
                var sim = Queue(key);
                using var holder = sim.CreateOpenConnection();
                using var taker = sim.CreateOpenConnection();
                _ = holder.CreateCommand($"begin tran; {held}").ExecuteNonQuery();
                AreEqual(2, taker.CreateCommand($"set lock_timeout 0; begin tran; {take}").ExecuteScalar(), held);
                // A third finds the next, and once all are held there is none:
                // the same text again, from a cached plan.
                using var next = sim.CreateOpenConnection();
                AreEqual(3, next.CreateCommand($"set lock_timeout 0; begin tran; {take}").ExecuteScalar(), held);
                IsNull(sim.ExecuteScalar($"set lock_timeout 0; {take}"), held);
                _ = holder.CreateCommand("rollback").ExecuteNonQuery();
                AreEqual(1, sim.ExecuteScalar($"set lock_timeout 0; {take}"), held);
            }
        }
    }

    /// <summary>The read that picks the rows locks them, so whatever else holds a row, and whichever versions the session reads, the next free one is found.</summary>
    [TestMethod]
    [DataRow("with n as (select top (1) * from q with (rowlock, readpast) where state = 0 order by id) update n set state = 1 output inserted.id")]
    [DataRow("delete n output deleted.id from (select top (1) * from q with (readpast) where state = 0 order by id) n")]
    [DataRow("with n as (select id, state, row_number() over (order by id) r from q with (readpast) where state = 0) update n set state = 1 output inserted.id where r = 1")]
    [DataRow("with n as (select top (1) * from q where state = 0 order by id) update n with (readpast) set state = 1 output inserted.id")]
    [DataRow("with n as (select * from first with (readpast)) delete n output deleted.id")]
    [DataRow("with n as (select top (1) * from q with (rowlock, readpast) where state = 0 order by id) merge n using (values (0)) s (state) on s.state = n.state when matched then update set state = 1 output inserted.id;")]
    public void TargetWithATopOfItsOwn_FindsTheNextFreeRow(string take)
    {
        foreach (var versions in (string[])["off", "on"])
        {
            foreach (var held in (string[])["update q set v = 9 where id = 1", "select id from q with (updlock, holdlock) where id = 0", "select id from q with (paglock, xlock) where id = 1"])
            {
                var sim = new Simulation();
                sim.ExecuteBatches(
                    $"alter database current set read_committed_snapshot {versions}",
                    "create table q (id int not null primary key, state int not null, v int not null default 0, pad char(5000) not null default ''); insert q (id, state) values (1, 0), (2, 0), (3, 0)",
                    "create view first as select top (1) * from q where state = 0 order by id");
                using var holder = sim.CreateOpenConnection();
                using var taker = sim.CreateOpenConnection();
                _ = holder.CreateCommand($"begin tran; {held}").ExecuteNonQuery();
                AreEqual(2, taker.CreateCommand($"set lock_timeout 0; begin tran; {take}").ExecuteScalar(), $"{versions}, {held}");
                AreEqual(3, sim.ExecuteScalar($"set lock_timeout 0; {take}"), $"{versions}, {held}");
            }
        }
    }

    [TestMethod]
    [DataRow("update q with (readpast) set v = 1 / (3 - id) where state = 0")]
    [DataRow("with n as (select top (3) * from q with (readpast) where state = 0 order by id) update n set v = 1 / (3 - id)")]
    [DataRow("merge top (1) q with (readpast) using (values (1), (2), (3)) s (id) on s.id = q.id when matched and q.id = 9 then delete;")]
    public void RowsNotWritten_AreFreeOnceTheStatementEnds(string take)
    {
        var sim = Queue();
        using var taker = sim.CreateOpenConnection();
        _ = taker.CreateCommand("begin tran").ExecuteNonQuery();
        try
        {
            _ = taker.CreateCommand(take).ExecuteNonQuery();
        }
        catch (SimulatedSqlException divided) when (divided.Number == 8134)
        {
        }
        AreEqual(1, taker.CreateCommand("select @@trancount").ExecuteScalar());
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.dm_tran_locks where request_mode = 'U'"));
    }

    /// <summary>REPEATABLE READ and UPDLOCK keep the rows a body reads, whether or not they are written.</summary>
    [TestMethod]
    [DataRow("repeatable read", "from q with (readpast)", "n")]
    [DataRow("read committed", "from q with (repeatableread, readpast)", "n")]
    [DataRow("read committed", "from q with (updlock, readpast)", "n")]
    [DataRow("read committed", "from q", "n with (updlock, readpast)")]
    public void RowsReadToBeKept_StayLocked(string level, string source, string target)
    {
        foreach (var read in (string[])[$"select top (1) * {source} order by v, id", $"select *, row_number() over (order by v, id) r {source}"])
        {
            var sim = Queue();
            using var taker = sim.CreateOpenConnection();
            var filter = read.Contains("row_number", StringComparison.Ordinal) ? " where r = 1" : "";
            AreEqual(1, taker.CreateCommand($"set transaction isolation level {level}; begin tran; with n as ({read}) update {target} set v = 1{filter}").ExecuteNonQuery());
            _ = sim.AssertSqlError("set lock_timeout 0; update q set v = 5 where id = 2", 1222);
            // Kept in U, they are still there to read.
            AreEqual(3, sim.ExecuteScalar("set lock_timeout 0; select count(*) from q with (readpast)"));
        }
    }

    [TestMethod]
    [DataRow("with n as (select top (1) * from q with (holdlock) order by id) update n with (readpast) set v = 1")]
    [DataRow("with n as (select top (1) * from q with (readpast) order by id) update n with (holdlock) set v = 1")]
    public void HoldlockSplitFromIt_IsRefused(string write) => _ = Queue().AssertSqlError(write, 650);

    [TestMethod]
    public void StatementOverALockedRow_RunsOnce()
    {
        var sim = Queue();
        sim.ExecuteBatches("create table log (n int identity, id int)", "create trigger logged on q after update as insert log select id from inserted", "create sequence s as int start with 1");
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update q set v = 9 where id = 1").ExecuteNonQuery();
        // The trigger's rows count too.
        AreEqual(2 + 2, sim.ExecuteNonQuery("set lock_timeout 0; update n set v = next value for s from (select * from q with (readpast) where state = 0) n"));
        AreEqual(3, sim.ExecuteScalar("select next value for s"));
        AreEqual(3, holder.CreateCommand("select max(n) from log").ExecuteScalar());
    }

    /// <summary>UPDLOCK keeps every row read, which over a heap is all of them, sorted for the ORDER BY.</summary>
    [TestMethod]
    [DataRow("id int not null primary key", 2)]
    [DataRow("id int not null", null)]
    public void RowsReadUnderUpdlock_AreKept(string key, int? next)
    {
        const string Take = "with n as (select top (1) * from q with (updlock, readpast) where state = 0 order by id) update n set state = 1 output inserted.id";
        var sim = Queue(key);
        using var first = sim.CreateOpenConnection();
        AreEqual(1, first.CreateCommand($"begin tran; {Take}").ExecuteScalar());
        AreEqual(next, sim.ExecuteScalar($"set lock_timeout 0; {Take}"));
    }

    [TestMethod]
    [DataRow("update q with (readpast) set v = 1 where state = 0", 3)]
    [DataRow("delete q with (readpast) where state = 0", 3)]
    [DataRow("delete top (25) percent q with (readpast)", 1)]
    [DataRow("update q set v = 1 from q with (readpast) join (values (0), (7)) s (state) on s.state = q.state", 3)]
    public void RowsTurnedAway_AreLeftToOthers(string take, int taken)
    {
        var sim = Queue();
        using var taker = sim.CreateOpenConnection();
        AreEqual(taken, taker.CreateCommand($"begin tran; {take}").ExecuteNonQuery());
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; update q set v = 5 where id = 4"));
        _ = sim.AssertSqlError("set lock_timeout 0; update q set v = 5 where id = 1", 1222);
    }

    [TestMethod]
    public void WriteThroughAReadPastView_PassesLockedRows()
    {
        var sim = Queue();
        sim.ExecuteBatches("create view waiting as select id, state from q with (readpast) where state = 0", "create view outermost as select id from waiting");
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update q set v = 9 where id = 2").ExecuteNonQuery();
        AreEqual(2, sim.ExecuteNonQuery("set lock_timeout 0; delete outermost"));
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual("2,4", sim.ExecuteScalar("select string_agg(id, ',') within group (order by id) from q"));
    }

    [TestMethod]
    [DataRow("when matched then update set v = 1", 1)]
    [DataRow("when not matched then insert (id, state) values (s.id, 0)", 1222)]
    public void Merge_TakesALockedRowForNone(string action, int outcome)
    {
        var sim = Queue();
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update q set v = 9 where id = 1").ExecuteNonQuery();
        var merge = $"set lock_timeout 0; merge q with (readpast) using (values (1), (2)) s (id) on s.id = q.id {action};";
        if (outcome == 1222)
            _ = sim.AssertSqlError(merge, outcome);
        else
            AreEqual(outcome, sim.ExecuteNonQuery(merge));
    }

    /// <summary>A write wholly through a seek of the clustered key has no read of its own to pass the row in.</summary>
    [TestMethod]
    [DataRow("update q with (readpast) set v = 1 where id = 1", false)]
    [DataRow("update q with (readpast) set v = 1 where id between 1 and 2", false)]
    [DataRow("delete q with (readpast) where id = 1", false)]
    [DataRow("update q with (readpast) set state = 1 where id = 1", true)]
    [DataRow("update q with (readpast) set v = 1 where id = 1 and state = 0", true)]
    [DataRow("update q with (readpast) set v = 1 where id in (1, 9)", true)]
    public void SeekOfTheClusteredKey_Waits(string write, bool passes)
    {
        var sim = Queue("id int not null primary key, index ix (state)");
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update q set v = 9 where id = 1").ExecuteNonQuery();
        if (passes)
            AreEqual(0, sim.ExecuteNonQuery($"set lock_timeout 0; {write}"));
        else
            _ = sim.AssertSqlError($"set lock_timeout 0; {write}", 1222);
    }

    [TestMethod]
    [DataRow("serializable")]
    [DataRow("snapshot")]
    public void LevelsKeepingOrVersioningTheirReads_RefuseIt(string level)
    {
        foreach (var write in (string[])["update q with (readpast) set v = 1", "delete q with (readpast)", "merge q with (readpast) using (values (1)) s (id) on s.id = q.id when matched then delete;"])
        {
            var sim = Queue();
            _ = sim.ExecuteNonQuery("alter database current set allow_snapshot_isolation on");
            _ = sim.AssertSqlError($"set transaction isolation level {level}; {write}", 650);
        }
    }

    [TestMethod]
    [DataRow("delete top (1) q with (rowlock, readpast) output deleted.id")]
    [DataRow("with n as (select top (2) * from q with (rowlock, readpast) order by id) delete n output deleted.id")]
    [DataRow("delete q output deleted.id from q with (readpast) join (select top (1) id from q with (updlock, readpast) order by id) n on n.id = q.id")]
    public async Task SeveralConsumers_HandOutEachRowOnce(string take)
    {
        const int Rows = 200;
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table q (id int not null primary key); insert q select value from generate_series(1, {Rows})");
        var taken = new ConcurrentBag<int>();
        var emptyHanded = 0;
        await Task.WhenAll(Enumerable.Range(0, 6).Select(consumer => Task.Run(() =>
        {
            using var connection = sim.CreateOpenConnection();
            for (var round = consumer; taken.Count < Rows; round++)
            {
                TestContext.CancellationToken.ThrowIfCancellationRequested();
                var ids = new List<int>();
                using (var reader = connection.CreateCommand($"begin tran; {take}").ExecuteReader())
                {
                    while (reader.Read())
                        ids.Add(reader.GetInt32(0));
                }
                // Six sessions hold twelve rows at most, or have taken them
                // and not said so yet.
                if (ids.Count == 0 && Rows - taken.Count > 24)
                    _ = Interlocked.Increment(ref emptyHanded);
                var keeps = round % 4 != 0;
                _ = connection.CreateCommand(keeps ? "commit" : "rollback").ExecuteNonQuery();
                if (keeps)
                    ids.ForEach(taken.Add);
            }
        }, TestContext.CancellationToken)));
        HasCount(Rows, taken);
        HasCount(Rows, taken.ToHashSet());
        AreEqual(0, emptyHanded);
        AreEqual(0, sim.ExecuteScalar("select count(*) from q"));
    }

    /// <summary>
    /// A TOP over a range of the clustered key passes the locked rows, reading
    /// ahead of its write, where one that limits nothing waits as the plain
    /// statement does (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("delete top (1) from q with (readpast) output deleted.id where id >= 2", 3)]
    [DataRow("delete top (1) from q with (rowlock, readpast) output deleted.id where id > 1", 3)]
    [DataRow("update top (1) q with (readpast) set v = 8 output inserted.id where id between 1 and 9", 3)]
    [DataRow("declare @n int = 1; delete top (@n) from q with (readpast) output deleted.id where id >= 2", 3)]
    [DataRow("delete top (5) from q with (readpast) output deleted.id where id = 2", null)]
    [DataRow("delete top (1) from q with (readpast) output deleted.id where id = 2", 1222)]
    [DataRow("delete top (100) percent from q with (readpast) output deleted.id where id >= 2", 1222)]
    [DataRow("delete q with (readpast) output deleted.id where id >= 2", 1222)]
    public void TopOverAKeyRange_PassesLockedRows(string statement, int? expected)
    {
        foreach (var versions in new[] { "off", "on" })
        {
            var sim = new Simulation();
            sim.ExecuteBatches($"alter database current set read_committed_snapshot {versions}", "create table q (id int not null primary key, v int not null); insert q values (1, 1), (2, 2), (3, 3), (4, 4)");
            using var holder = sim.CreateOpenConnection();
            _ = holder.CreateCommand("begin tran; update q set v = 9 where id in (1, 2)").ExecuteNonQuery();
            if (expected == 1222)
                _ = sim.AssertSqlError($"set lock_timeout 0; {statement}", 1222);
            else
                Assert.AreEqual(expected, sim.ExecuteScalar($"set lock_timeout 0; {statement}"), versions);
        }
    }
}
