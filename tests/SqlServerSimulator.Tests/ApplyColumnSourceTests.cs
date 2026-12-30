using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A column an <c>APPLY</c> computes from its left side reads the table it
/// names, whichever order the joins beside it run in and whichever of them is
/// left out. Every expectation was read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class ApplyColumnSourceTests
{
    private static string Rows(string query)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (p int primary key, q int, v int); insert a values (1, 10, 7), (2, 20, 8), (3, 30, null);
            create table b (p int, q int, w int); insert b values (1, 100, 5), (2, 200, 6), (2, 201, 6), (9, 900, 9); create index ix on b (w)
            """);
        _ = sim.ExecuteNonQuery("create view cv as select a.p, b.w, y.v, y.n from a join b on b.p = a.p cross apply (select a.q * 2 v, isnull(a.v, -1) n) y");
        using var reader = sim.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        return string.Join(", ", rows);
    }

    [TestMethod]
    [DataRow("select v, n from cv where w = 6 order by 1", "40 8, 40 8")]
    [DataRow("select sum(v) from cv where w = 6", "80")]
    [DataRow("select p, v from cv where p = 2 and w = 6 order by 1", "2 40, 2 40")]
    [DataRow("select x.v from (select y.v from a join b on b.p = a.p cross apply (select a.q v) y where b.w = 6) x order by 1", "20, 20")]
    [DataRow("select x.v, x.w from (select y.v, b.w from a join b on b.p = a.p cross apply (select a.q + b.q v) y where b.w = 6) x order by 1", "220 6, 221 6")]
    [DataRow("select x.v from (select y.v from a, b cross apply (select b.q v) y where b.p = a.p and b.w = 6) x order by 1", "200, 201")]
    [DataRow("select x.v from (select y.v from a join (select p, q, w, count(*) over () n from b) c on c.p = a.p cross apply (select a.q v) y where c.n > 0 and a.p = 2) x order by 1", "20, 20")]
    [DataRow("select x.v from (select z.v from a join b on b.p = a.p cross apply (select a.q u) y cross apply (select y.u + b.w v) z where b.w = 6) x order by 1", "26, 26")]
    [DataRow("select max(x.v), count(*) from (select y.v from a join b on b.p = a.p cross apply (select isnull(a.v, a.q) v) y where b.w in (5, 6)) x", "8 3")]
    [DataRow("select t.p, x.v from a t join (select a.p, y.v from a join b on b.p = a.p cross apply (select a.q - b.w v) y where b.w = 6) x on x.p = t.p order by 1, 2", "2 14, 2 14")]
    public void WhereTheJoinsAreReordered(string query, string expected) => AreEqual(expected, Rows(query));

    [TestMethod]
    [DataRow("select x.v from (select distinct y.v from a right join b on b.p = a.p cross apply (select b.q v) y) x order by 1", "100, 200, 201, 900")]
    [DataRow("select x.v from (select y.v from a left join b on b.p = a.p outer apply (select a.q v) y) x order by 1", "10, 20, 20, 30")]
    [DataRow("select x.v from (select y.v from a outer apply (select a.q v) y where a.p > 1) x order by 1", "20, 30")]
    public void WhereAJoinIsLeftOutOrSought(string query, string expected) => AreEqual(expected, Rows(query));
}
