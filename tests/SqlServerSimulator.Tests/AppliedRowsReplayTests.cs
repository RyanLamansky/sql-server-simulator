using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// An <c>APPLY</c>'s right side, an <c>EXISTS</c> and an <c>IN</c> whose rows are
/// kept for a left row reading the same values answer as if run for each, a
/// value drawn per call included. Every expectation was read off SQL Server 2025
/// on 2026-12-30.
/// </summary>
[TestClass]
public sealed class AppliedRowsReplayTests
{
    [TestMethod]
    [DataRow("select count(distinct x.a), count(*) from t cross apply (select newid() a) x", "30,30")]
    [DataRow("select count(distinct x.a) from t cross apply (select top 1 newid() a from t u where u.g = t.g) x", "30")]
    [DataRow("select count(distinct x.a) from t outer apply (values (newid())) x(a)", "30")]
    [DataRow("select t.id, x.a, x.b from t cross apply dbo.tm(t.g, t.s) x where t.id < 8 order by 1, 2", "1,~,~ 1,1,s11 1,4,s14 1,7,s17 2,2,s22 2,5,s25 2,8,s28 3,3,s03 3,6,s06 3,9,s09 4,~,~ 4,1,s11 4,4,s14 4,7,s17 5,2,s22 5,5,s25 5,8,s28 6,3,s03 6,6,s06 6,9,s09 7,~,~ 7,1,s11 7,4,s14 7,7,s17")]
    [DataRow("select t.id, x.a, x.b from t outer apply dbo.tm(nullif(t.g, 2), t.s) x where t.id < 8 order by 1, 2", "1,~,~ 1,1,s11 1,4,s14 1,7,s17 2,~,~ 3,3,s03 3,6,s06 3,9,s09 4,~,~ 4,1,s11 4,4,s14 4,7,s17 5,~,~ 6,3,s03 6,6,s06 6,9,s09 7,~,~ 7,1,s11 7,4,s14 7,7,s17")]
    [DataRow("select top 5 t.id, x.a from t cross apply dbo.ti(t.g) x order by t.id, x.a", "1,1 1,4 2,2 2,5 3,3")]
    [DataRow("select t.id, x.n from t cross apply (select count(*) n from t u where u.v > t.g) x order by 1", "1,21 2,16 3,26 4,21 5,16 6,26 7,21 8,16 9,26 10,21 11,16 12,26 13,21 14,16 15,26 16,21 17,16 18,26 19,21 20,16 21,26 22,21 23,16 24,26 25,21 26,16 27,26 28,21 29,16 30,26")]
    [DataRow("select t.id, x.c from t outer apply (select max(u.id) c from t u where u.s = t.s and u.v < t.v) x order by 1", "1,28 2,29 3,30 4,28 5,29 6,30 7,~ 8,14 9,21 10,28 11,29 12,30 13,28 14,~ 15,21 16,28 17,29 18,30 19,28 20,29 21,~ 22,28 23,29 24,30 25,28 26,29 27,30 28,~ 29,14 30,21")]
    [DataRow("select t.id, x.n, y.n from t cross apply (select count(*) n from t u where u.v > t.g) x cross apply (select count(*) n from t w where w.v > x.n - 20) y order by 1", "1,21,21 2,16,30 3,26,0 4,21,21 5,16,30 6,26,0 7,21,21 8,16,30 9,26,0 10,21,21 11,16,30 12,26,0 13,21,21 14,16,30 15,26,0 16,21,21 17,16,30 18,26,0 19,21,21 20,16,30 21,26,0 22,21,21 23,16,30 24,26,0 25,21,21 26,16,30 27,26,0 28,21,21 29,16,30 30,26,0")]
    [DataRow("select id from t where exists (select 1 from t u where u.v > t.g * 3) order by 1", "1 3 4 6 7 9 10 12 13 15 16 18 19 21 22 24 25 27 28 30")]
    [DataRow("select id from t where not exists (select 1 from t u where u.v > t.g * 3) order by 1", "2 5 8 11 14 17 20 23 26 29")]
    [DataRow("select id from t where v in (select u.v from t u where u.g < t.g) order by 1", "1 2 4 5 7 8 10 11 13 14 16 17 19 20 22 23 25 26 28 29")]
    [DataRow("select id from t where v not in (select u.v from t u where u.g < t.g) order by 1", "3 6 9 12 15 18 21 24 27 30")]
    [DataRow("select id from t where nullif(v, 3) not in (select nullif(u.v, 5) from t u where u.g < t.g) order by 1", "3 6 9 12 15 18 21 24 27 30")]
    [DataRow("select id, case when nullif(v, 3) in (select nullif(u.v, 5) from t u where u.g < t.g) then 1 when nullif(v, 3) not in (select nullif(u.v, 5) from t u where u.g < t.g) then 0 end from t order by 1", "1,1 2,1 3,0 4,1 5,~ 6,0 7,1 8,1 9,0 10,~ 11,1 12,0 13,1 14,1 15,0 16,1 17,~ 18,0 19,~ 20,1 21,0 22,1 23,1 24,0 25,1 26,~ 27,0 28,1 29,1 30,0")]
    [DataRow("select id from t where s in (select upper(u.s) from t u where u.g <= t.g) order by 1", "1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20 21 22 23 24 25 26 27 28 29 30")]
    [DataRow("with r as (select 1 n, 0 g union all select n + 1, (n + 1) % 3 from r where n < 9) select r.n, x.a from r cross apply dbo.ti(r.g) x order by 1, 2", "1,3 1,6 2,2 2,5 3,3 3,6 4,1 4,4 5,2 5,5 6,3 6,6 7,1 7,4 8,2 8,5 9,3 9,6")]
    [DataRow("with r as (select id, g, 1 l from t where id < 3 union all select x.a, x.b % 3, r.l + 1 from r cross apply dbo.ti(r.g) x where r.l < 4) select l, count(*), sum(id) from r group by l order by l", "1,2,3 2,4,12 3,8,24 4,16,48")]
    [DataRow("select t.id, x.value from t cross apply string_split(t.s, 's') x where t.id < 5 order by 1, 2", "1, 1,1 2, 2,2 3, 3,0 4, 4,1")]
    [DataRow("select t.id, x.g from t cross apply (select t.g union all select u.g from t u where u.id = t.g) x where t.id < 6 order by 1, 2", "1,1 1,1 2,2 2,2 3,0 4,1 4,1 5,2 5,2")]
    public void AnswersAsRunForEachRow(string query, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int primary key, g int, v int, s varchar(9)); insert t select value, value % 3, value % 7, concat('s', value % 3) from generate_series(1, 30)",
            "create function tm (@x int, @s varchar(9)) returns @r table (a int, b varchar(20)) as begin insert @r select id, concat(@s, id) from t where g = @x and id < 10; if @x = 1 insert @r values (null, null); return end",
            "create function ti (@x int) returns table as return select top 2 id a, v b from t where g = @x order by id");
        using var reader = sim.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        AreEqual(expected, string.Join(' ', rows));
    }
}
