using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A name an <c>APPLY</c>'s body, a function's argument or a derived table reads
/// from outside itself is a column of what it can see, though a source beside it
/// or its own result has a column of that name. Every expectation was read off
/// SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class OuterNameReadTests
{
    [TestMethod]
    [DataRow("select t3.p from (select p, u from b) t0 cross apply (select p from (select v from a) z) t3 order by 1", "1, 1, 1, 2, 2, 2")]
    [DataRow("select t3.u from (select p, u from b) t0 cross apply (select u from (select v from a) z where v = p) t3 order by 1", "3")]
    [DataRow("select t3.p from (select p, u from b) t0 cross apply dbo.f(p) t3 order by 1", "1, 2")]
    [DataRow("select t3.p, t3.r from (select p, u from b) t0 cross apply dbo.f(p) t3 order by 1", "1 2, 2 3")]
    [DataRow("select t3.p from (select p, u from b) t0 cross apply dbo.m(p) t3 order by 1", "1, 2")]
    [DataRow("select t3.p from (select p, u from b) t0 cross apply (values (p)) t3(p) order by 1", "1, 2")]
    [DataRow("select t3.p from (select p, u from b) t0 cross apply (values (p), (u)) t3(p) order by 1", "1, 2, 3, 4")]
    [DataRow("select t3.p from (select p, u from b) t0 cross apply (select p) t3 order by 1", "1, 2")]
    [DataRow("select t3.p from (select p, u from b) t0 cross apply (select p union all select u) t3 order by 1", "1, 2, 3, 4")]
    [DataRow("select t3.value from (select p, concat(u, ',', u) value from b) t0 cross apply string_split(value, ',') t3 order by 1", "3, 3, 4, 4")]
    [DataRow("select t3.value from (select p, u value from b) t0 cross apply generate_series(value, value + 1) t3 order by 1", "3, 4, 4, 5")]
    [DataRow("select t3.value from (select p, concat('[', u, ']') value from b) t0 cross apply openjson(value) t3 order by 1", "3, 4")]
    [DataRow("select t0.p, (select max(d.x) from (select a.v + u x from a) d join c on c.k = d.x + 2) m from (select p, u from b) t0 order by 1", "1 8, 2 9")]
    [DataRow("select t0.p, (select max(d.x) from (select a.v + u x from a) d cross join c) m from (select p, u from b) t0 order by 1", "1 8, 2 9")]
    [DataRow("select t0.p from (select p, u from b) t0 where exists (select 1 from (select a.v + u x from a) d cross join c where d.x = 4) order by 1", "1")]
    [DataRow("select t4.u from (select p, u from b) t0 cross apply (select p + 1 g from (select 1 o) y) t1 cross apply (select u from (select v from a where v = g) z) t4 order by 1", "4")]
    [DataRow("select t4.g from (select p, u from b) t0 cross apply (select p + 1 g from (select 1 o) y) t1 outer apply (select g from (select v from a where v = 1) z) t4 order by 1", "2, 3")]
    [DataRow("select t3.p from bz t0 cross apply (select p from (select v from a) z) t3 order by 1", "1, 1, 1, 2, 2, 2")]
    [DataRow("with w as (select p, u from b) select t3.p from w t0 cross apply (select p from (select v from a) z) t3 order by 1", "1, 1, 1, 2, 2, 2")]
    [DataRow("select distinct t3.p from (select p, u from b) t0 cross apply (select p from (select v from a) z) t3 order by 1", "1, 2")]
    [DataRow("select t3.p, count(*) from (select p, u from b) t0 cross apply (select p from (select v from a) z) t3 group by t3.p order by 1", "1 3, 2 3")]
    [DataRow("select t0.p from b t0 where exists (select 1 from c cross join (select a.v + t0.u x from a) d where d.x = 4) order by 1", "1")]
    [DataRow("select t0.p, (select max(e.v) from c join (select a.v + t0.u x from a) d on d.x > 0 join a e on e.v = d.x) m from b t0 order by 1", "1 ~, 2 5")]
    [DataRow("select t0.p, (select count(*) from (select a.v + t0.u x from a) d join a e on e.v = d.x where d.x = 5) m from b t0 order by 1", "1 0, 2 1")]
    [DataRow("select t0.p, (select count(*) from a e join (select a.v + t0.u x from a) d on e.v = d.x) m from b t0 order by 1", "1 0, 2 1")]
    public void IsReadWhereItIsSeen(string query, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table a (p int, q int, v int); insert a values (1, 1, 1), (2, 1, 5), (3, 2, 3);
            create table b (p int, v int, u int); insert b values (1, 7, 3), (2, 8, 4);
            create table c (k int, u int); insert c values (10, 100), (11, 200)
            """,
            "create function f (@x int) returns table as return select @x p, @x + 1 r",
            "create function m (@x int) returns @t table (p int, r int) as begin insert @t values (@x, @x + 1); return end",
            "create view bz as select p, u from b");
        using var reader = sim.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        AreEqual(expected, string.Join(", ", rows));
    }

    /// <summary>A row limit sees none of the tables it limits, though one has a column of the name it reads.</summary>
    [TestMethod]
    [DataRow("select p.y from (select k + 0 as k from a) v cross apply (select top (k) y from b order by y) p order by 1", "20, 20, 30")]
    [DataRow("select v.k, p.y from (select k + 0 as k from a) v cross apply (select y from b order by y offset k rows fetch next k rows only) p order by 1, 2", "1 30, 2 40")]
    [DataRow("select v.n, (select max(y) from (select top (k) y from b order by y) q) m from (select k + 0 as k, n from a) v order by 1", "1 20, 2 30")]
    public void ARowLimit(string query, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table a (k int, n int); create table b (k int, y int); insert a values (1, 1), (2, 2); insert b values (9, 20), (9, 30), (2, 40)");
        using var reader = sim.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        AreEqual(expected, string.Join(", ", rows));
    }

    /// <summary>One alias at two levels: a body over the inner table's own row isn't asked ahead of it.</summary>
    [TestMethod]
    [DataRow("select t3.p from (select p, v from k) t0 cross apply (select p from (select v from k t0 where t0.p in (select t0.v)) z) t3 order by 1", "0, 1, 2")]
    [DataRow("select t3.p from (select p, v from k) t0 cross apply (select p from (select v from k t0 where t0.p >= (select t0.v)) z) t3 order by 1", "0, 0, 1, 1, 2, 2")]
    [DataRow("select t0.p, (select count(*) from k t0 where t0.p in (select t0.v)) n from (select p, v from k) t0 order by 1", "0 1, 1 1, 2 1")]
    public void OneAliasAtTwoLevels(string query, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table k (p int primary key, v int); insert k values (0, 5), (1, 1), (2, 0)");
        using var reader = sim.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        AreEqual(expected, string.Join(", ", rows));
    }

    /// <summary>
    /// A function's argument sees what is before its <c>APPLY</c>, then the
    /// enclosing queries, but not its own source or one after it, whose alias an
    /// enclosing query's may have.
    /// </summary>
    [TestMethod]
    [DataRow("select (select max(s.a) from u cross apply dbo.tf(s.a) s) from t s", "2, 3")]
    [DataRow("select (select max(s.a) from u cross apply dbo.tm(s.a) s) from t s", "2, 3")]
    [DataRow("select (select max(s.a) from u cross apply (select s.a + 10 a) s) from t s", "11, 12")]
    [DataRow("select (select max(s.a) from u cross apply (select s.a + 10 a from t z where z.a = s.b) s) from t s", "11, ~")]
    [DataRow("select (select max(s.value) from u cross apply string_split(cast(s.a as varchar(9)), ',') s) from t s", "1, 2")]
    [DataRow("select (select max(s.value) from u cross apply generate_series(s.a, s.a + 3) s) from t s", "4, 5")]
    [DataRow("select (select max(s.value) from u cross apply openjson(concat('[', s.a, ']')) s) from t s", "1, 2")]
    [DataRow("select (select max(s.a) from u cross apply (values (s.a), (s.b)) s(a)) from t s", "1, 5")]
    [DataRow("select (select max(s.a) from u outer apply dbo.tf(s.a) s join t v on v.a = 1) from t s", "2, 3")]
    [DataRow("select (select max(v.a) from u outer apply dbo.tf(v.a) s join t v on v.a = 1) from t v", "1, 1")]
    [DataRow("select (select max(z.a) from u cross apply dbo.tf(v.a) z cross join t v) from t v", "2, 3")]
    [DataRow("select (select max(z.a) from u cross apply dbo.tf(v.a) z cross apply dbo.tf(z.a) v) from t v", "2, 3")]
    [DataRow("select (select max(z.a) from u cross apply dbo.tf(v.b) z full join t v on 1 = 0) from t v", "2, 6")]
    [DataRow("select (select max(z.a) from u cross apply (select v.b a) z right join t v on v.a = z.a) from t v", "1, ~")]
    [DataRow("select (select max(s.a) from dbo.tf(s.a) s join dbo.tf(s.b) x on 1 = 1) from t s", "2, 3")]
    [DataRow("select (select max(x.a) from dbo.tf(s.a) x join t s on 1 = 1) from t s", "2, 3")]
    [DataRow("select (select max(x.a) from dbo.tf(c) x join t s on 1 = 1) from u", "10")]
    [DataRow("select (select max(x.a) from dbo.tf(a) x join t s on 1 = 1) from u", "8")]
    [DataRow("select (select max(x.a) from dbo.tf(s.c) x join t s on 1 = 1) from u s", "10")]
    [DataRow("select (select max(x.a) from (select s.c a) x join t s on 1 = 1) from u s", "9")]
    [DataRow("select (select max(s.a) from dbo.tf(s.a) s where s.b = 1) from t s", "2, ~")]
    [DataRow("select (select max(q.a) from (select s.a from dbo.tf(s.a) s) q) from t s", "2, 3")]
    [DataRow("select x.a from t s cross apply (select s.a from dbo.tf(s.b) s join dbo.tf(s.a) z on z.b = 2 or 1 = 1) x", "2, 6")]
    [DataRow("select (select count(*) from x.nodes('/a') s(n)) from (select cast('<a/><a/>' as xml) x) s", "2")]
    [DataRow("select (select count(*) from s.x.nodes('/a') s(n)) from (select cast('<a/><a/>' as xml) x) s", "2")]
    [DataRow("select (select max(z.a) from u cross apply dbo.tf(v.a) z join v on v.a = u.a where v.k = 1) from t v", "2, 3")]
    [DataRow("select (select max(z.a) from u cross apply dbo.tm(v.a) z join v on v.a = u.a where v.k = 1) from t v", "2, 3")]
    [DataRow("select (select max(z.a) from u cross apply (select v.a + 1 a from t w where w.a = v.a) z join v on v.a = u.a where v.k = 1) from t v", "2, 3")]
    [DataRow("select (select max(z.a) from t v, u cross apply dbo.tf(v.b) z) from t v", "2, 6")]
    [DataRow("select (select max(z.a) from t v, u cross apply dbo.tf(u.b) z) from t v", "9, 9")]
    [DataRow("select (select max(z.a) from v cross apply dbo.tf(v.b) z) from t v", "71, 71")]
    [DataRow("select (select max(x.a) from u cross apply dbo.tf(a) x) from t", "8, 8")]
    [DataRow("select (select max(x.a) from u cross apply dbo.tf(c) x) from t", "10, 10")]
    [DataRow("select (select max(x.a) from dbo.tf(a) x) from t", "2, 3")]
    [DataRow("select (select max(x.a) from dbo.tf(b) x, v) from t", "2, 6")]
    [DataRow("select z.a, (select count(*) from t s cross apply dbo.tf(s.a) z cross apply dbo.tf(z.a) y where y.b = z.a) from t z", "1 2, 2 2")]
    [DataRow("select z.a from t z where exists (select 1 from u outer apply (select * from dbo.tf(z.a) z where z.b = 1) q where q.a = 2)", "1")]
    [DataRow("select s.a, x.n from t s cross apply (select count(*) n from u left join (select s.a k) s on s.k = u.a - 6) x", "1 1, 2 1")]
    [DataRow("select s.a from t s where exists (select s.a from (values (s.a)) s(a) where s.a = 2)", "2")]
    [DataRow("select s.a from t s where exists (select s.a from u join (values (s.a)) s(a) on s.a = u.a - 6)", "1")]
    [DataRow("select (select max(s.a) from dbo.tf(s.a) s) from t s", "2, 3")]
    [DataRow("select (select max(s.a) from dbo.tm(s.a) s) from t s", "2, 3")]
    [DataRow("select (select max(s.a) from dbo.tm(b) s) from t s", "2, 6")]
    [DataRow("select s.a, x.* from t s cross apply (select s.a q from dbo.tf(s.b) s) x", "1 2, 2 6")]
    [DataRow("select s.a from t s where exists (select 1 from string_split(cast(s.a as varchar(9)), ',') s where s.value = '1')", "1")]
    [DataRow("select s.a from t s where 1 in (select s.a from (select s.b a) s)", "1")]
    [DataRow("select s.a, (select max(s.value) from openjson(concat('[', s.a, ',', s.b, ']')) s) from t s", "1 1, 2 5")]
    [DataRow("select s.a, (select max(s.value) from generate_series(s.a, s.b) s) from t s", "1 1, 2 5")]
    [DataRow("select (select max(s.a) from t u cross apply dbo.tf(s.a) s) from t s", "2, 3")]
    [DataRow("select (select max(s.a) from t s cross apply dbo.tf(s.a) x) from t s", "2, 2")]
    [DataRow("select (select count(*) from t u cross apply dbo.tf(u.a) s join dbo.tf(s.a) v on 1 = 1) from t s", "2, 2")]
    [DataRow("select s.a from t s where s.a in (select s.b from dbo.tf(s.a) s)", "1, 2")]
    public void AnAliasOfItsOwnSource(string query, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table t (a int, b int); insert t values (1, 1), (2, 5);
            create table u (a int, b int, c int); insert u values (7, 8, 9);
            create table v (a int primary key, k int, b int); insert v values (7, 1, 70), (1, 1, 10), (2, 2, 20)
            """,
            "create function tf (@x int) returns table as return select @x + 1 a, @x b",
            "create function tm (@x int) returns @r table (a int, b int) as begin insert @r values (@x + 1, @x) return end");
        using var reader = sim.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        AreEqual(expected, string.Join(", ", rows));
    }

    /// <summary>
    /// A qualified name is a column of the nearest source of that name or of
    /// none, though an enclosing query's source of the name has it (probed
    /// 2026-12-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select (select s.a from d s) from s")]
    [DataRow("select (select max(s.a) from d s) from s s")]
    [DataRow("select * from s where exists (select 1 from d s where s.a = 1)")]
    [DataRow("select * from s where 1 in (select s.a from d s)")]
    [DataRow("select * from s cross apply (select s.a r from d s) x")]
    [DataRow("select * from s cross apply (select w.r from (select s.a r from d s) w) x")]
    [DataRow("select * from s cross apply (select s.a r from (select b from d) s) x")]
    [DataRow("select (select s.a from vd s) from s")]
    [DataRow("select (select s.a from (values (1)) s(b)) from s")]
    [DataRow("select * from s where exists (select 1 from d s join d t on t.b = s.a)")]
    [DataRow("select * from s where exists (select 1 from d s group by s.a)")]
    [DataRow("select * from s where exists (select 1 from d s order by s.a offset 0 rows)")]
    [DataRow("select (select top 1 b from d s order by s.a) from s")]
    [DataRow("update s set b = (select max(s.a) from d s)")]
    [DataRow("delete s where exists (select 1 from d s where s.a = 1)")]
    [DataRow("merge s using d on 1 = 1 when matched then update set b = (select max(s.a) from d s);")]
    [DataRow("select * from s outer apply openjson((select max(s.a) from d s)) x")]
    [DataRow("select (select s.a from d as [S]) from s")]
    [DataRow("select (select (select s.a from d) from d s) from s")]
    [DataRow("select (select s.a from d s, s t) from s")]
    [DataRow("select s.a from s where s.b = (select count(*) from string_split('a', 'b') s where s.a = 1)")]
    [DataRow("select (select s.a from openjson('[1]') s) from s")]
    public void AQualifiedNameStopsAtItsNearestSource(string query)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table s (a int, b int); insert s values (1, 2); create table d (b int, c int); insert d values (5, 6)", "create view vd as select b, c from d");
        _ = sim.AssertSqlError(query, 207);
    }

    [TestMethod]
    [DataRow("select (select dbo.s.a from d s) from dbo.s", 1)]
    [DataRow("select (select x.a from d s) from s x", 1)]
    [DataRow("select (select a from d s) from s", 1)]
    public void ANameNoNearerSourceHasReadsTheEnclosingQuery(string query, int expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table s (a int, b int); insert s values (1, 2); create table d (b int, c int); insert d values (5, 6)");
        AreEqual(expected, sim.ExecuteScalar(query));
    }
}
