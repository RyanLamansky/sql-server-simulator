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
}
