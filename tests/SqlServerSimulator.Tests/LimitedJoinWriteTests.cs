using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Writes through a view, CTE or derived table over a join that limits or
/// numbers its rows, each writing the rows its body yields and no other, and
/// what <c>OUTPUT</c> reads of them (probed 2027-01-01 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class LimitedJoinWriteTests
{
    /// <summary>Four jobs of two queues, due in the order 3, 2, 1, 4.</summary>
    private static Simulation Seeded()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table queue (id int primary key, v int); insert queue values (1, 1), (2, 2)",
            "create table job (id int primary key, v int, queue int, due int); insert job values (1, 0, 1, 30), (2, 0, 1, 20), (3, 0, 2, 10), (4, 0, 2, 40)");
        return simulation;
    }

    private static string Rows(Simulation simulation, string query)
    {
        using var reader = simulation.ExecuteReader(query);
        return string.Join(" ", reader.EnumerateRecords().Select(record =>
            string.Join(",", Enumerable.Range(0, record.FieldCount).Select(i => record.IsDBNull(i) ? "-" : record.GetValue(i).ToInvariantString()))));
    }

    private const string Ordered = "select id, v from job order by id";

    [TestMethod]
    [DataRow("with d as (select top (1) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) update d set v = 9", "1,0 2,0 3,9 4,0")]
    [DataRow("declare @n int = 2; with d as (select top (@n) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) update d set v = 9", "1,0 2,9 3,9 4,0")]
    [DataRow("declare @n int = 0; with d as (select top (@n) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) update d set v = 9", "1,0 2,0 3,0 4,0")]
    [DataRow("with d as (select top (50) percent j.id, j.v from job j join queue q on q.id = j.queue order by j.due desc) update d set v = 9", "1,9 2,0 3,0 4,9")]
    [DataRow("with d as (select top (1) with ties j.id, j.v from job j join queue q on q.id = j.queue order by j.queue) update d set v = 9", "1,9 2,9 3,0 4,0")]
    [DataRow("with d as (select j.id, j.v from job j join queue q on q.id = j.queue order by j.due offset 1 rows fetch next 2 rows only) update d set v = 9", "1,9 2,9 3,0 4,0")]
    [DataRow("with d as (select j.id, j.v, q.v qv, row_number() over (order by j.due) rn from job j join queue q on q.id = j.queue) update d set v = rn * 10 + qv where rn > 2", "1,31 2,0 3,0 4,42")]
    [DataRow("with d as (select top (1) j.id, j.v from job j left join queue q on q.id = j.queue order by j.due desc) update d set v = 9", "1,0 2,0 3,0 4,9")]
    [DataRow("with d as (select top (3) j.id, j.v from job j cross join queue q order by j.id) update d set v = v + 1", "1,1 2,1 3,0 4,0")]
    [DataRow("with d as (select top (1) j.id, j.v from job j cross apply (select top (1) v from queue q where q.id = j.queue) q order by j.due) update d set v = 9", "1,0 2,0 3,9 4,0")]
    [DataRow("with d as (select top (2) a.id, b.v from job a join job b on b.id = a.id + 1 order by a.id) update d set v = 9", "1,0 2,9 3,9 4,0")]
    [DataRow("with c as (select j.id, j.v, j.due from job j join queue q on q.id = j.queue), d as (select top (1) id, v from c order by due) update d set v = 9", "1,0 2,0 3,9 4,0")]
    [DataRow("with c as (select top (2) j.id, j.v from job j join queue q on q.id = j.queue order by j.due), d as (select id, v from c where id > 2) update d set v = 9", "1,0 2,0 3,9 4,0")]
    [DataRow("with d as (select x.id, x.v from (select top (1) id, v, queue from job order by due) x join queue q on q.id = x.queue) update d set v = 9", "1,0 2,0 3,9 4,0")]
    [DataRow("with d as (select top (1) j.id, j.v from job j join queue q on q.id = j.queue where q.id = 1 order by j.due) update d set v = 9", "1,0 2,9 3,0 4,0")]
    [DataRow("with d as (select j.id, j.v, q.id q, row_number() over (partition by q.id order by j.due) rn from job j join queue q on q.id = j.queue) update d set v = 9 where q = 1 and rn = 1", "1,0 2,9 3,0 4,0")]
    [DataRow("update d set v = 9 from (select top (1) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) d", "1,0 2,0 3,9 4,0")]
    [DataRow("with d as (select top (2) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) update x set v = q.v from d x join queue q on q.id = x.id", "1,0 2,2 3,0 4,0")]
    [DataRow("with d as (select top (2) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) update d set v = 9 where id = 2", "1,0 2,9 3,0 4,0")]
    [DataRow("with d as (select top (2) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) update top (1) d set v = 9 where id = 2", "1,0 2,9 3,0 4,0")]
    [DataRow("with d as (select top (1) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) merge d using (values (1), (2), (3), (4)) s(id) on s.id = d.id when matched then update set v = -s.id;", "1,0 2,0 3,-3 4,0")]
    public void Update_WritesTheRowsTheBodyYields(string update, string expected)
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery(update);
        AreEqual(expected, Rows(simulation, Ordered));
    }

    [TestMethod]
    [DataRow("create view w as select top (1) j.id, j.v from job j join queue q on q.id = j.queue order by j.due", "1,0 2,0 3,9 4,0")]
    [DataRow("create view w as select top (1) * from base order by due desc", "1,0 2,0 3,0 4,9")]
    [DataRow("create view w as select f.id, f.v from first f join queue q on q.id = f.queue", "1,0 2,0 3,9 4,0")]
    public void StoredViews_WriteTheRowsTheyShow(string view, string expected)
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "create view base as select j.id, j.v, j.due from job j join queue q on q.id = j.queue",
            "create view first as select top (1) id, v, queue from job order by due",
            view);
        _ = simulation.ExecuteNonQuery("update w set v = 9");
        AreEqual(expected, Rows(simulation, Ordered));
        _ = simulation.ExecuteNonQuery("update x set v = 8 from w x");
        AreEqual(expected.Replace('9', '8'), Rows(simulation, Ordered));
    }

    [TestMethod]
    public void CheckOption_JudgesARowNumberedOverAJoin()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches("create view w as select j.id, j.v, row_number() over (order by j.due) rn from job j join queue q on q.id = j.queue where j.v < 100 with check option");
        _ = simulation.ExecuteNonQuery("update w set v = 50 where rn = 1");
        _ = simulation.AssertSqlError("update w set v = 500 where rn = 2", 550);
        AreEqual("1,0 2,0 3,50 4,0", Rows(simulation, Ordered));
    }

    /// <summary>The body's other columns are read off the row it yielded, and only a column the written row alone computes is there for INSERTED.</summary>
    [TestMethod]
    [DataRow("with d as (select top (1) j.id, j.v, q.v qv, j.v + q.v s from job j join queue q on q.id = j.queue order by j.due) update d set v = qv + 9 output inserted.id, inserted.v, deleted.v, deleted.qv, deleted.s", "3,11,0,2,2")]
    [DataRow("with d as (select top (1) j.id, j.v, q.v qv from job j join queue q on q.id = j.queue order by j.due) update d set v = 9 output deleted.*", "3,0,2")]
    [DataRow("with d as (select top (1) j.id, j.v, j.v * 2 dv, q.v * 2 dq from job j join queue q on q.id = j.queue order by j.due) update d set v = 9 output inserted.dv, deleted.dv, deleted.dq", "18,0,4")]
    [DataRow("with d as (select x.id, x.v, q.v qv from (select top (1) id, v, queue from job order by due) x join queue q on q.id = x.queue) update d set v = 5 output inserted.id, inserted.v, deleted.qv", "3,5,2")]
    public void Output_ReadsTheRowTheBodyYielded(string update, string expected)
        => AreEqual(expected, Rows(Seeded(), update));

    [TestMethod]
    [DataRow("with d as (select top (1) j.id, j.v, q.v qv from job j join queue q on q.id = j.queue order by j.due) update d set v = 9 output inserted.qv", 404)]
    [DataRow("with d as (select top (1) j.id, j.v, j.v + q.v s from job j join queue q on q.id = j.queue order by j.due) update d set v = 9 output inserted.s", 404)]
    [DataRow("with d as (select id, v, row_number() over (order by due) rn from job) update d set v = rn output inserted.rn", 404)]
    [DataRow("with d as (select top (1) j.id, j.v, q.v qv from job j join queue q on q.id = j.queue order by j.due) update d set v = 1, qv = 2", 4405)]
    [DataRow("with d as (select top (1) j.id, j.v, q.v + 1 qv from job j join queue q on q.id = j.queue order by j.due) update d set qv = 2", 4406)]
    [DataRow("with d as (select top (1) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) delete d", 4405)]
    public void WhatRealRefuses(string statement, int number)
    {
        var simulation = Seeded();
        _ = simulation.AssertSqlError(statement, number);
        AreEqual("1,0 2,0 3,0 4,0", Rows(simulation, Ordered));
    }

    /// <summary>
    /// A DELETE goes through a join reading one table alone, beside sources
    /// that build their rows, which is how a CTE computes what it finds
    /// duplicates by.
    /// </summary>
    [TestMethod]
    [DataRow("with d as (select j.id, x.k, row_number() over (partition by x.k order by j.id) rn from job j cross apply (values (j.queue % 2)) x(k)) delete d where rn > 1", "1,0 3,0")]
    [DataRow("with d as (select j.id, x.k, row_number() over (partition by x.k order by j.id) rn from job j cross apply (select j.queue % 2 k) x) delete d where rn > 1", "1,0 3,0")]
    [DataRow("with d as (select j.id from job j cross join (values (1), (2)) x(n)) delete d where id = 1", "2,0 3,0 4,0")]
    [DataRow("with d as (select top (1) j.id from job j cross join (values (1), (2)) x(n) order by j.due) delete d", "1,0 2,0 4,0")]
    [DataRow("with d as (select j.id, x.n from job j cross join (values (1), (2)) x(n)) delete y from d y join queue q on q.id = y.id where y.n = 1", "3,0 4,0")]
    public void Delete_ThroughTheOneTableOfAJoin(string delete, string expected)
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery(delete);
        AreEqual(expected, Rows(simulation, Ordered));
    }

    /// <summary>
    /// A stored view's join and WHERE decide the rows as a CTE's do, and its
    /// owner answers for the tables it reads.
    /// </summary>
    [TestMethod]
    [DataRow("create view w as select j.id from job j join (values (1)) s(k) on s.k = j.queue where j.due > 20", "delete w", "2,0 3,0 4,0")]
    [DataRow("create view w as select j.id from job j join (select 1 k) s on s.k = j.queue", "delete w", "3,0 4,0")]
    [DataRow("create view w as select j.id from job j, (select 1 k) s where s.k = j.queue", "delete x from w x", "3,0 4,0")]
    [DataRow("create view w as select j.id from job j cross apply (select 1 q where j.queue = 1) s", "with c as (select id from w) delete c where id > 1", "1,0 3,0 4,0")]
    [DataRow("create function w() returns table as return select j.id from job j cross join (values (1)) s(k) where j.id = 1", "delete w()", "2,0 3,0 4,0")]
    public void Delete_ThroughAStoredJoin_KeepsToItsRows(string module, string delete, string expected)
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(module);
        _ = simulation.ExecuteNonQuery(delete);
        AreEqual(expected, Rows(simulation, Ordered));
    }

    [TestMethod]
    public void OwnershipChain_CoversTheOtherTable()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "create view w as select top (1) j.id, j.v, q.v qv from job j join queue q on q.id = j.queue order by j.due",
            "create view x as select j.id from job j join (values (1)) s(k) on s.k = j.queue where j.due > 20",
            "create user u without login; grant select, update on w to u; grant delete on x to u");
        _ = simulation.ExecuteNonQuery("execute as user = 'u'; update w set v = v + qv");
        _ = simulation.ExecuteNonQuery("execute as user = 'u'; delete x");
        _ = simulation.AssertSqlError("execute as user = 'u'; update job set v = 1", 229);
        _ = simulation.AssertSqlError("execute as user = 'u'; with d as (select top (1) j.id, j.v from job j join queue q on q.id = j.queue order by j.due) update d set v = 1", 229);
        AreEqual("2,0 3,2 4,0", Rows(simulation, Ordered));
    }

    [TestMethod]
    [DataRow("update d set v = 9 output deleted.id, deleted.qv from (select top (2) j.id, j.v, q.v qv from job j join queue q on q.id = j.queue order by j.due) d", "2,1 3,2")]
    [DataRow("update x set v = 9 output deleted.id, deleted.qv from w x", "2,1 3,2")]
    [DataRow("declare @o table (id int, qv int); update x set v = 9 output deleted.id, deleted.qv into @o from w x join queue q on q.id = x.id; select * from @o", "2,1")]
    public void Output_OfAnAliasedTarget_ReadsTheOtherTable(string update, string expected)
    {
        var simulation = Seeded();
        simulation.ExecuteBatches("create view w as select top (2) j.id, j.v, q.v qv from job j join queue q on q.id = j.queue order by j.due");
        AreEqual(expected, string.Join(" ", Rows(simulation, update).Split(' ').Order(StringComparer.Ordinal)));
    }

    /// <summary>OUTPUT computes a window over the rows written, where the WHERE and SET read it over the body's.</summary>
    [TestMethod]
    [DataRow("with d as (select id, row_number() over (order by due) rn from job) delete d output deleted.id, deleted.rn where rn = 4", "4,1")]
    [DataRow("with d as (select id, row_number() over (order by due) rn from job) delete d output deleted.id, deleted.rn where rn in (2, 4)", "2,1 4,2")]
    [DataRow("with d as (select id, row_number() over (partition by queue order by due) rn from job) delete d output deleted.* where rn > 1", "1,1 4,1")]
    [DataRow("with d as (select id, v, due, count(*) over () n, sum(due) over (partition by queue) s from job) update d set v = n output deleted.id, deleted.n, deleted.s, inserted.v where id in (1, 2, 4)", "1,3,50,4 2,3,50,4 4,3,40,4")]
    [DataRow("with d as (select id, row_number() over (order by due) rn from job) delete x output deleted.id, deleted.rn from d x join queue q on q.id = x.id where rn = 2", "2,1")]
    [DataRow("with d as (select j.id, j.v, q.v qv, row_number() over (order by j.due) rn from job j join queue q on q.id = j.queue) update d set v = rn output inserted.id, inserted.v, deleted.rn, deleted.qv where rn in (2, 4)", "2,2,1,1 4,4,2,2")]
    [DataRow("with d as (select j.id, q.id q, q.v, row_number() over (order by q.id) rn, count(*) over () n from job j join queue q on q.id = j.queue) update d set v = 7 output inserted.q, deleted.rn, deleted.n", "1,1,2 2,2,2")]
    [DataRow("with d as (select id, v, row_number() over (order by due) rn from job) merge d using (values (2), (4)) s(n) on s.n = d.rn when matched then delete output deleted.id, deleted.rn;", "2,1 4,2")]
    public void Output_NumbersTheRowsWritten(string statement, string expected)
        => AreEqual(expected, string.Join(" ", Rows(Seeded(), statement).Split(' ').Order(StringComparer.Ordinal)));
}
