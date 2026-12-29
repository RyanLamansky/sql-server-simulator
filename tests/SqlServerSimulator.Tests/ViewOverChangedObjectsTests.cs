using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A write through a view reaches what the view reads as it stands at the
/// write, as a read of it does, whatever has been altered, dropped or made
/// again beneath it since its CREATE (probed 2026-12-28 against SQL Server
/// 2025).
/// </summary>
[TestClass]
public sealed class ViewOverChangedObjectsTests
{
    private static Simulation Seeded()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int primary key, v int, u int); insert t values (1, 10, 100), (2, 20, 200), (5, 50, 500)",
            "create table x (id int primary key, v int, u int); insert x values (1, 11, 101)",
            "create view i as select id, v from t where id < 3",
            "create view o as select id, v from i",
            "create view c as select id, v from i with check option",
            "create synonym s for t",
            "create view y as select id, v from s");
        return sim;
    }

    private static string Rows(Simulation sim, string table) =>
        (string)sim.ExecuteScalar($"select isnull(string_agg(concat(id, ':', v, ':', u), ' ') within group (order by id), '') from {table}")!;

    [TestMethod]
    [DataRow("alter view i as select id, v from t where id > 3", "update o set v = 9", "t", "1:10:100 2:20:200 5:9:500")]
    [DataRow("alter view i as select id, v from t where id > 3", "delete o", "t", "1:10:100 2:20:200")]
    [DataRow("alter view i as select id, v from t where id > 3", "merge o using (values (1), (5)) k (id) on o.id = k.id when matched then update set v = 9;", "t", "1:10:100 2:20:200 5:9:500")]
    [DataRow("alter view i as select id, v from t where id > 3", "with q as (select * from o) update q set v = 9", "t", "1:10:100 2:20:200 5:9:500")]
    [DataRow("alter view i as select id, v from t where id > 3", "update a set v = 9 from o a join t b on b.id = a.id", "t", "1:10:100 2:20:200 5:9:500")]
    [DataRow("alter view i as select id, v from x", "update o set v = 9", "x", "1:9:101")]
    [DataRow("alter view i as select id, v from x", "insert o values (8, 8)", "x", "1:11:101 8:8:")]
    [DataRow("alter view i as select id, u as v from t", "update o set v = 9 where id = 1", "t", "1:10:9 2:20:200 5:50:500")]
    [DataRow("alter view i as select id, v from t where id < 30", "insert c values (8, 8)", "t", "1:10:100 2:20:200 5:50:500 8:8:")]
    [DataRow("drop view i; exec('create view i as select id, v from x')", "update o set v = 9", "x", "1:9:101")]
    [DataRow("drop synonym s; create synonym s for x", "update y set v = 9 where id = 1", "x", "1:9:101")]
    [DataRow("drop table t; create table t (id int primary key, v int, u int); insert t values (1, 1, 1), (2, 2, 2)", "update i set v = 9", "t", "1:9:1 2:9:2")]
    [DataRow("drop table t; create table t (id int primary key, v int, u int); insert t values (1, 1, 1)", "insert i values (2, 2)", "t", "1:1:1 2:2:")]
    [DataRow("drop table t; create table t (id int primary key, v int, u int); insert t values (1, 1, 1), (2, 2, 2)", "delete o where id = 2", "t", "1:1:1")]
    [DataRow("drop table t; create table t (u int, v int, id int primary key); insert t values (1, 1, 1)", "update i set v = 9 where id = 1", "t", "1:9:1")]
    [DataRow("alter table t drop column v; alter table t add v int", "update i set v = 9 where id = 1", "t", "1:9:100 2::200 5::500")]
    public void Write_ReachesWhatTheViewReadsNow(string change, string write, string table, string expected)
    {
        var sim = Seeded();
        // Written through before the change too, so nothing kept from then serves after it.
        _ = sim.ExecuteNonQuery("update o set v = v; update i set v = v; update y set v = v");
        _ = sim.ExecuteNonQuery(change.StartsWith("alter view", StringComparison.Ordinal) ? $"exec('{change}')" : change);
        _ = sim.ExecuteNonQuery(write);
        AreEqual(expected, Rows(sim, table));
    }

    /// <summary>A lock hint on a reference on the way down changes nothing about it.</summary>
    [TestMethod]
    [DataRow("nolock")]
    [DataRow("updlock")]
    [DataRow("readcommitted")]
    public void Write_ThroughAHintedReference(string hint)
    {
        foreach (var write in new[] { "update h set v = 9", "with q as (select * from i with (HINT)) update q set v = 9", "update d set v = 9 from (select * from h) d" })
        {
            var sim = Seeded();
            sim.ExecuteBatches(
                $"create view h as select id, v from i with ({hint})",
                "update h set v = v",
                "drop table t; create table t (id int primary key, v int, u int); insert t values (1, 1, 1), (4, 4, 4)",
                write.Replace("HINT", hint));
            AreEqual("1:9:1 4:4:4", Rows(sim, "t"), write);
        }
    }

    /// <summary>
    /// The table beneath is held as it is from the view's binding to the
    /// statement's end: a column another session added or dropped between left
    /// it rows of the old shape, or unreadable.
    /// </summary>
    [TestMethod]
    public void InsertsBesideAColumnComingAndGoing_LeaveTheTableWhole()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (id int primary key, v int)", "create view i as select id, v from t");
        var stop = false;
        var altering = Task.Run(() =>
        {
            using var session = sim.CreateOpenConnection();
            while (!Volatile.Read(ref stop))
            {
                _ = session.CreateCommand("alter table t add w int null").ExecuteNonQuery();
                _ = session.CreateCommand("alter table t drop column w").ExecuteNonQuery();
            }
        }, TestContext.CancellationToken);
        var inserting = Enumerable.Range(0, 3).Select(n => Task.Run(() =>
        {
            using var session = sim.CreateOpenConnection();
            for (var i = 0; i < 300; i++)
                _ = session.CreateCommand($"insert i values ({(i * 3) + n}, 1)").ExecuteNonQuery();
        }, TestContext.CancellationToken)).ToArray();
        Task.WaitAll(inserting, TestContext.CancellationToken);
        Volatile.Write(ref stop, true);
        altering.Wait(TestContext.CancellationToken);
        AreEqual(900, sim.ExecuteScalar("select sum(v) from t"));
    }

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void ViewNoLongerUpdatable_RefusesTheWrite()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("exec('alter view i as select distinct id, v from t')");
        _ = sim.AssertSqlError("update o set v = 9", 4403);
        AreEqual("1:10:100 2:20:200 5:50:500", Rows(sim, "t"));
    }

    [TestMethod]
    public void TableGone_RefusesTheWrite()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("drop table t");
        foreach (var write in new[] { "update i set v = 9", "delete o", "insert i values (1, 1)" })
            AreEqual("208|4413", string.Join('|', sim.AssertSqlError(write, 208).Errors.Select(static error => error.Number)), write);
    }

    /// <summary>What a transaction changed beneath the view is gone with its rollback.</summary>
    [TestMethod]
    public void ChangeRolledBack_LeavesTheViewAsItWas()
    {
        var sim = Seeded();
        using var session = sim.CreateOpenConnection();
        _ = session.CreateCommand("begin tran; exec('alter view i as select id, v from x'); update o set v = 8; rollback; update o set v = 9").ExecuteNonQuery();
        AreEqual("1:9:100 2:9:200 5:50:500", Rows(sim, "t"));
        AreEqual("1:11:101", Rows(sim, "x"));
    }

    [TestMethod]
    public void JoinAndPartitionedViews_ReachTheTablesMadeAgain()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table p (id int primary key, a int); insert p values (1, 1), (2, 2); create table q (id int primary key, b int); insert q values (1, 10), (2, 20)",
            "create view j as select p.id, p.a, q.b from p join q on q.id = p.id",
            "create table m1 (id int not null primary key check (id < 10), v int); create table m2 (id int not null primary key check (id >= 10), v int)",
            "create view m as select id, v from m1 union all select id, v from m2",
            "drop table q; create table q (b int, id int primary key); insert q values (30, 1), (40, 2)",
            "drop table m2; create table m2 (id int not null primary key check (id >= 10), v int)",
            "update j set b = 9 where id = 1",
            "insert m values (1, 1), (11, 11)");
        AreEqual("1:9 2:40", sim.ExecuteScalar("select string_agg(concat(id, ':', b), ' ') within group (order by id) from q"));
        AreEqual(11, sim.ExecuteScalar("select v from m2"));
    }

    /// <summary>
    /// An uncommitted INSERT holds its table as it is, whatever it names the
    /// table through (probed 2026-12-28 against SQL Server 2025,
    /// <c>tools/concurrency</c>, <c>view-inserts</c>).
    /// </summary>
    [TestMethod]
    [DataRow("insert i values (0, 0)")]
    [DataRow("insert o values (0, 0)")]
    [DataRow("with q as (select id, v from i) insert q values (0, 0)")]
    [DataRow("insert dbo.f() values (0, 0)")]
    [DataRow("insert m values (0, 0, null)")]
    public void UncommittedInsert_KeepsTheTableFromChanging(string insert)
    {
        var sim = Seeded();
        sim.ExecuteBatches(
            "create function f() returns table as return select id, v from t",
            "alter table t add constraint low check (id < 100)",
            "create table high (id int primary key check (id >= 100), v int, u int)",
            "create view m as select id, v, u from t union all select id, v, u from high");
        using var session = sim.CreateOpenConnection();
        _ = session.CreateCommand($"begin tran; {insert}").ExecuteNonQuery();
        foreach (var change in new[] { "truncate table t", "drop table t", "alter table t add z int null", "create index ix on t (v)" })
            _ = sim.AssertSqlError($"set lock_timeout 0; {change}", 1222);
        _ = session.CreateCommand("commit").ExecuteNonQuery();
        AreEqual("0:0: 1:10:100 2:20:200 5:50:500", Rows(sim, "t"));
    }

    /// <summary>
    /// Compiling a write through a view or function waits for no table, so the
    /// LOCK_TIMEOUT its own batch sets holds, and one no branch comes to runs
    /// beside another session's lock (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert f() values (9, 9)")]
    [DataRow("update f() set v = 9")]
    [DataRow("delete f()")]
    [DataRow("insert j values (9, 9)")]
    [DataRow("update j set v = 9")]
    [DataRow("insert m values (9, 9)")]
    [DataRow("update m set v = 9")]
    [DataRow("insert high output inserted.id, inserted.v into log values (200, 9)")]
    [DataRow("merge j using (values (9)) x (k) on j.id = x.k when not matched then insert values (x.k, 1);")]
    public void CompilingAWrite_WaitsForNoTable(string write)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table h (id int primary key check (id < 100), v int); create table high (id int primary key check (id >= 100), v int); create table log (id int, v int)",
            "create view w as select id, v from h",
            "create function f() returns table as return select id, v from h",
            "create view j as select h.id, h.v from h left join high on high.id = h.id",
            "create view m as select id, v from h union all select id, v from high");
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; select count(*) from h with (tablockx); select count(*) from log with (tablockx)").ExecuteNonQuery();
        AreEqual(1, sim.ExecuteScalar($"if 1 = 0 begin {write} end select 1"));
        _ = sim.AssertSqlError($"set lock_timeout 0; {write}", 1222);
    }
}
