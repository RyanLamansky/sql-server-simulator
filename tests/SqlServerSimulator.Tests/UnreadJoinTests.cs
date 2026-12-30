using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Which joins a query goes without, seen by whether it waits for a writer of
/// the joined table: one that changes no row and whose columns nothing reads.
/// Every expectation probed 2026-12-30 against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class UnreadJoinTests
{
    private static Simulation WithTables()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table a (id int primary key, bid int, n int);
            create table b (id int primary key, u int unique, ix int, v int, cid int);
            create table c (id int primary key, w int);
            insert a values (1, 1, 1), (2, 2, 2), (3, null, 3);
            insert b values (1, 1, 1, 10, 1), (2, 2, 2, 20, 2);
            insert c values (1, 100), (2, 200)
            """,
            "create view v as select a.id, b.v from a left join b on b.id = a.bid");
        return sim;
    }

    [TestMethod]
    [DataRow("select a.id from a left join b on b.id = a.bid")]
    [DataRow("select a.id from a left join b on b.u = a.bid and b.v > 5")]
    [DataRow("select a.id from a left join b on b.id = 1")]
    [DataRow("select a.id from b right join a on b.id = a.bid")]
    [DataRow("select a.id from a left join b on b.id = a.bid left join c on c.id = b.cid")]
    [DataRow("select a.id from a left join b with (updlock) on b.id = a.bid")]
    [DataRow("select count(*) from a left join b on b.id = a.bid")]
    [DataRow("select distinct a.id from a left join b on b.ix = a.bid")]
    [DataRow("select a.bid, max(a.n) from a left join b on b.ix = a.bid group by a.bid")]
    [DataRow("select a.id, row_number() over (order by a.id) from a left join b on b.id = a.bid")]
    [DataRow("select id from v")]
    [DataRow("select count(*) from v where id > 1")]
    [DataRow("select x.id from (select a.id, b.v from a left join b on b.id = a.bid) x")]
    [DataRow("with q as (select id, v from v) select id from q")]
    [DataRow("select a.id from a left join (select id, v from b where v > 0) d on d.id = a.bid")]
    [DataRow("select a.id from a left join (select ix, count(*) n from b group by ix) d on d.ix = a.bid")]
    [DataRow("select a.id from a left join (select b.id, c.w from b join c on c.id = b.cid) d on d.id = a.bid")]
    [DataRow("select a.id from a outer apply (select top 1 v from b where b.ix = a.bid order by v) d")]
    [DataRow("select a.id from a outer apply (select v from b where b.id = a.bid) d")]
    [DataRow("select a.id from a cross apply (select max(v) m from b where b.ix = a.bid) d")]
    [DataRow("select 1 where exists (select * from a left join b on b.ix = a.bid)")]
    [DataRow("select a.id from a left join b on b.id = a.bid union all select 5")]
    [DataRow("update a set n = 1 from a left join b on b.ix = a.bid")]
    [DataRow("delete a from a left join b on b.id = a.bid where a.id = 3")]
    [DataRow("declare @s varchar(9) = 'abc'; select a.id from a left join b on b.id = a.bid and b.v = @s")]
    public void AJoinNothingReads_IsLeftOut(string sql)
    {
        var sim = WithTables();
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update b set v = v, ix = ix; update c set w = w").ExecuteNonQuery();
        _ = reader.CreateCommand("set lock_timeout 0; " + sql).ExecuteNonQuery();
    }

    [TestMethod]
    [DataRow("select a.id, b.v from a left join b on b.id = a.bid")]
    [DataRow("select a.id from a left join b on b.ix = a.bid")]
    [DataRow("select a.id from a join b on b.id = a.bid")]
    [DataRow("select a.id from a left join b on b.id = a.bid where b.v is null")]
    [DataRow("select a.id from a left join b on b.id = a.bid order by b.v")]
    [DataRow("select a.id from a left join b with (tablock) on b.id = a.bid")]
    [DataRow("select a.id, c.w from a left join b on b.id = a.bid left join c on c.id = b.cid")]
    [DataRow("select a.bid, count(*) from a left join b on b.ix = a.bid group by a.bid")]
    [DataRow("select distinct a.id, count(*) over () from a left join b on b.ix = a.bid")]
    [DataRow("select a.id, (select b.v) from a left join b on b.id = a.bid")]
    [DataRow("select id, v from v")]
    [DataRow("select a.id from a outer apply (select top 2 v from b where b.ix = a.bid) d")]
    [DataRow("select a.id from a cross join (select top 1 v from b) d")]
    [DataRow("update a set n = b.v from a left join b on b.id = a.bid")]
    [DataRow("update a set n = 1 output b.v from a left join b on b.id = a.bid")]
    public void AJoinThatIsReadOrChangesRows_Stays(string sql)
    {
        var sim = WithTables();
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update b set v = v, ix = ix").ExecuteNonQuery();
        AreEqual(1222, Throws<SimulatedSqlException>(() => reader.CreateCommand("set lock_timeout 0; " + sql).ExecuteNonQuery()).Number);
    }

    /// <summary>What an <c>EXISTS</c>' hashed lookup and a predicate pushed into a view run over is what the plan kept.</summary>
    [TestMethod]
    [DataRow("select count(*) from a t where exists (select 1 from v e left join b f on f.id = e.v where e.id = t.bid)", 2)]
    [DataRow("select count(*) from a t where exists (select 1 from a e left join b f on f.id = e.bid left join c g on g.id = e.id where g.w = 100 * t.n)", 2)]
    [DataRow("select count(*) from a t outer apply (select e.id from a e left join b f on f.id = e.bid left join b g on g.id = e.id where g.v = 10 * t.n) x where x.id is not null", 2)]
    [DataRow("select sum(id) from v where id = 2", 2)]
    [DataRow("select sum(id) from v where v = 20", 2)]
    [DataRow("select max(id) from (select top 2 id, v from v order by id) q", 2)]
    public void WhatIsLeft_AnswersTheSame(string sql, int expected)
        => AreEqual(expected, WithTables().ExecuteScalar(sql));

    /// <summary>A temporal table's history holds a key more than once.</summary>
    [TestMethod]
    public void AHistoryRead_IsNotKeyed()
    {
        var sim = WithTables();
        sim.ExecuteBatches(
            "create table t (id int primary key, v int, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on)",
            "insert t (id, v) values (1, 1); waitfor delay '00:00:00.002'",
            "update t set v = 2; waitfor delay '00:00:00.002'");
        AreEqual(4, sim.ExecuteScalar("select count(*) from a left join t for system_time all x on x.id = a.id"));
    }
}
