using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The <c>ON</c> of an outer join says nothing of the side it preserves, so a
/// key column it pins or equates there leaves a group its several rows; and a
/// row it finds no match for has NULL in every column of the other side,
/// computed ones included, however far out they are read. Every expectation was
/// read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class OuterJoinReadThroughTests
{
    private static string Rows(string query)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (id int primary key, x int); insert a values (1, 1), (2, null), (3, 3);
            create table c (p int, q int, primary key (p, q)); insert c values (1, 0), (1, 1), (1, 2), (2, 0), (2, 1), (2, 2)
            """);
        _ = sim.ExecuteNonQuery("create table b (p int primary key, v int, s varchar(9)); insert b values (0, 5, 'x'), (1, null, null), (7, 1, 'z')");
        _ = sim.ExecuteNonQuery("create view bv as select p, isnull(v, 3) c, v + 1 e, case when v is null then 'none' else 'some' end t, 7 k, concat(s, '!') u from b");
        _ = sim.ExecuteNonQuery("create view cv as select c.p, c.q, bv.c, bv.e, bv.t, bv.k, bv.u from c left join bv on bv.p = c.q + 5");
        using var reader = sim.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        return string.Join(", ", rows);
    }

    [TestMethod]
    [DataRow("select * from (select c.p, sum(c.p) s from a right join c on c.q = a.id and c.q = 1 group by c.p) x order by 1", "1 3, 2 6")]
    [DataRow("select * from (select c.p, sum(c.p) s from c left join a on a.id = c.q and c.q = 1 group by c.p) x order by 1", "1 3, 2 6")]
    [DataRow("select * from (select c.p, sum(c.q) s from c full join a on a.id = c.q and c.q = 1 where c.p > 0 group by c.p) x order by 1", "1 3, 2 3")]
    [DataRow("select * from (select a.id, sum(c.p) s from c left join a on a.id = c.p group by a.id) x order by 1", "1 3, 2 6")]
    [DataRow("select * from (select c.p, sum(c.p) s from c join a on a.id = c.q and c.q = 1 group by c.p) x order by 1", "1 1, 2 2")]
    [DataRow("select * from (select c.p, sum(c.p) s from c left join a on a.id = c.q where c.q = 1 group by c.p) x order by 1", "1 1, 2 2")]
    [DataRow("select * from (select c.p, c.q, sum(c.p) s from c left join a on a.id = c.q group by c.p, c.q) x where q = 1 order by 1", "1 1 1, 2 1 2")]
    [DataRow("select p, count(*) from (select distinct c.p, a.x from c left join a on a.id = c.q and c.q = 1) x group by p order by 1", "1 2, 2 2")]
    public void AGroup_HoldsEveryRowTheJoinPreserves(string query, string expected) => AreEqual(expected, Rows(query));

    [TestMethod]
    [DataRow("select a.id, cv.c, cv.e, cv.t, cv.k, cv.u from a left join cv on cv.p = a.id and cv.q = 0 order by 1", "1 ~ ~ ~ ~ ~, 2 ~ ~ ~ ~ ~, 3 ~ ~ ~ ~ ~")]
    [DataRow("select a.id, cv.c, cv.e, cv.t, cv.k, cv.u from a left join cv on cv.p = a.id and cv.q = 2 order by 1", "1 1 2 some 7 z!, 2 1 2 some 7 z!, 3 ~ ~ ~ ~ ~")]
    [DataRow("select p, q from cv where c is null order by 1, 2", "1 0, 1 1, 2 0, 2 1")]
    [DataRow("select p, q from cv where c = 3", "")]
    [DataRow("select count(c), count(t), count(k), count(*) from cv", "2 2 2 6")]
    [DataRow("select sum(c), max(t) from cv where q < 2", "~ ~")]
    [DataRow("select x.c + 1, x.k from (select p, q, c, k from cv) x where x.p = 1 and x.q = 1", "~ ~")]
    [DataRow("select c, count(*) from cv group by c order by 1", "~ 4, 1 2")]
    [DataRow("select x.p, x.n from (select c.p, c.q, y.n from c outer apply (select isnull(b.v, 3) n from b where b.p = c.q + 5) y) x where x.q > 0 order by x.p, x.q", "1 ~, 1 1, 2 ~, 2 1")]
    [DataRow("select x.p, x.n from (select c.p, c.q, y.n from c left join (select p, count(v) n from b group by p) y on y.p = c.q + 5) x where x.q > 0 order by x.p, x.q", "1 ~, 1 1, 2 ~, 2 1")]
    [DataRow("select x.p, x.n from (select c.p, c.q, isnull(bv.c, 8) n from c left join bv on bv.p = c.q + 5) x where x.q > 0 order by x.p, x.q", "1 8, 1 1, 2 8, 2 1")]
    public void AnUnmatchedRow_IsNullHoweverFarOutItIsRead(string query, string expected) => AreEqual(expected, Rows(query));
}
