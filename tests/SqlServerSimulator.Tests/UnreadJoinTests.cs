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
        sim.ExecuteBatches("create view h as select id, v from t");
        AreEqual(4, sim.ExecuteScalar("select count(*) from a left join h for system_time all x on x.id = a.id"));
        AreEqual(4, sim.ExecuteScalar("select count(*) from a left join (select id from t for system_time all) x on x.id = a.id"));
        AreEqual(4, sim.ExecuteScalar("with x as (select id from t for system_time all) select count(*) from x right join a on x.id = a.id"));
        AreEqual(4, sim.ExecuteScalar("select count(*) from a outer apply (select id from h for system_time all where id = a.id) x"));
        AreEqual(3, sim.ExecuteScalar("select count(*) from a left join h x on x.id = a.id"));
    }

    /// <summary>The rows an outer join fills a key with NULL for stay apart, however few of a DISTINCT's columns are read.</summary>
    [TestMethod]
    [DataRow("select count(*) from (select distinct a.x, a.y, b.k from b right join a on a.id = b.v) q", 4)]
    [DataRow("select sum(q.y) from (select distinct a.x, a.y, b.k from a left join b on a.id = b.v) q", 29)]
    [DataRow("select count(*) from (select distinct a.x, a.y, b.k from b full join a on a.id = b.v) q", 4)]
    [DataRow("declare c cursor local fast_forward for select distinct b.k from b right join a on a.id = b.v; open c; declare @i int, @n int = 0; fetch next from c into @i; while @@fetch_status = 0 begin set @n += 1; fetch next from c into @i end; select @n", 3)]
    [DataRow("declare c cursor local fast_forward for select b.k from b right join a on a.id = b.v group by b.k; open c; declare @i int, @n int = 0; fetch next from c into @i; while @@fetch_status = 0 begin set @n += 1; fetch next from c into @i end; select @n", 3)]
    public void ANullFilledKey_IsNoKey(string sql, int expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (id int primary key, x int, y int);
            create table b (k int primary key, v int unique);
            insert a values (1, 1, 7), (2, 2, 7), (3, 3, 7), (4, 4, 8);
            insert b values (10, 1), (20, 2)
            """);
        AreEqual(expected, sim.ExecuteScalar(sql));
    }

    private static Simulation WithTypedKeys()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("""
            create table a (id int primary key, i int, f float, s varchar(9), n nvarchar(9), d date);
            create table t (k varchar(9) primary key);
            create table c (k varchar(9) collate Latin1_General_BIN2 primary key);
            create table i (k int primary key);
            create table n (k nvarchar(9) primary key);
            create table d (k datetime2 primary key);
            create table m (k decimal(38, 0) primary key);
            insert a values (1, 1, 1, 'x', N'1', '2020-01-01'), (2, 2, 2, '2', N'2', null);
            insert t values ('1'), ('01'), ('2');
            insert c values ('x'), ('X'), ('2');
            insert i values (1), (2);
            insert n values (N'1'), (N'2');
            insert d values ('2020-01-01'), ('2020-01-01 12:00');
            insert m values (1), (2)
            """);
        return sim;
    }

    /// <summary>A key compared after a conversion of its own column, or under another collation than its own, may meet several rows.</summary>
    [TestMethod]
    [DataRow("a left join t on t.k = a.i", 3)]
    [DataRow("a left join t on t.k = 1", 4)]
    [DataRow("a left join (select distinct k from t) x on x.k = a.i", 3)]
    [DataRow("t right join a on a.i = t.k", 3)]
    [DataRow("a outer apply (select k from t where t.k = a.i) x", 3)]
    [DataRow("a left join c on c.k = a.s collate SQL_Latin1_General_CP1_CI_AS", 3)]
    [DataRow("a left join c on c.k collate database_default = a.s", 3)]
    [DataRow("a left join (values ('1'), ('01')) x(k) on x.k = a.i", 3)]
    [DataRow("a left join (values ('é'), ('e')) x(k) on x.k collate Latin1_General_CI_AI = 'e'", 4)]
    public void AConvertedKey_MeetsSeveralRows(string from, int rows)
        => AreEqual(rows, WithTypedKeys().ExecuteScalar($"select count(*) from {from}"));

    /// <summary>What the other side is converted to doesn't matter, nor a conversion of the key within its kind.</summary>
    [TestMethod]
    [DataRow("a left join i x on x.k = a.s and a.id = 2", true)]
    [DataRow("a left join i x on x.k = 1.0", true)]
    [DataRow("a left join m x on x.k = a.i", true)]
    [DataRow("a left join n x on x.k = a.s", true)]
    [DataRow("a left join d x on x.k = a.d", true)]
    [DataRow("a left join t x on x.k = a.s", true)]
    [DataRow("a left join i x on x.k = a.f", false)]
    [DataRow("a left join t x on x.k = a.n", false)]
    [DataRow("a left join t x on x.k = 1", false)]
    [DataRow("a left join c x on x.k = a.s collate database_default", false)]
    public void AKeyComparedAsItIsIndexed_LetsItsJoinGo(string from, bool leftOut)
    {
        var sim = WithTypedKeys();
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update i set k = k; update m set k = k; update n set k = k; update d set k = k; update t set k = k; update c set k = k").ExecuteNonQuery();
        var command = reader.CreateCommand($"set lock_timeout 0; select a.id from {from}");
        if (leftOut)
            _ = command.ExecuteNonQuery();
        else
            AreEqual(1222, Throws<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
    }

    /// <summary>
    /// What is computed from an expression the query groups by, over a table
    /// standing behind the join left out, the grouping sets each telling which
    /// expressions they keep (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("group by a.n + 1", "2:20 3:30")]
    [DataRow("group by rollup (a.n + 1)", "null:null 2:20 3:30")]
    [DataRow("group by cube (a.n + 1)", "null:null 2:20 3:30")]
    [DataRow("group by grouping sets ((a.n + 1))", "2:20 3:30")]
    [DataRow("group by grouping sets ((a.n + 1), (a.id))", "null:null null:null 2:20 3:30")]
    public void AGroupedExpressionBehindALeftOutJoin_KeepsItsValue(string grouping, string expected)
    {
        using var reader = WithTables().ExecuteReader($"select a.n + 1 k, (a.n + 1) * 10 m from c left join b on b.id = c.id join a on a.id = c.id {grouping} order by k, m");
        var rows = new List<string>();
        while (reader.Read())
            rows.Add($"{(reader.IsDBNull(0) ? "null" : reader.GetInt32(0))}:{(reader.IsDBNull(1) ? "null" : reader.GetInt32(1))}");
        AreEqual(expected, string.Join(' ', rows));
    }
}
