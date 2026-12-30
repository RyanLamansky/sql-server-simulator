using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// An equality between two tables joins them wherever it is written, in a later
/// inner join's <c>ON</c> or the <c>WHERE</c>, and changes no row of any join
/// beside it. Every expectation was read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class JoinEqualityPlacementTests
{
    [TestMethod]
    [DataRow("select a.id, b.id, c.id from a join b on b.w > 5 join c on a.k = b.k order by 1, 2, 3", "1 2 1, 1 2 2, 1 2 3, 4 2 1, 4 2 2, 4 2 3")]
    [DataRow("select a.id, b.id, c.id from a left join b on b.w > 5 join c on a.k = b.k order by 1, 2, 3", "1 2 1, 1 2 2, 1 2 3, 4 2 1, 4 2 2, 4 2 3")]
    [DataRow("select a.id, b.id, c.id from a right join b on b.w > 5 join c on a.k = b.k order by 1, 2, 3", "1 2 1, 1 2 2, 1 2 3, 4 2 1, 4 2 2, 4 2 3")]
    [DataRow("select a.id, b.id, c.id from a full join b on b.w > 5 join c on a.k = b.k order by 1, 2, 3", "1 2 1, 1 2 2, 1 2 3, 4 2 1, 4 2 2, 4 2 3")]
    [DataRow("select a.id, b.id, c.id from a join b on b.w > 5 left join c on a.k = b.k order by 1, 2, 3", "1 2 1, 1 2 2, 1 2 3, 1 3 ~, 1 4 ~, 2 2 ~, 2 3 ~, 2 4 ~, 3 2 ~, 3 3 ~, 3 4 ~, 4 2 1, 4 2 2, 4 2 3, 4 3 ~, 4 4 ~")]
    [DataRow("select a.id, b.id, c.id from a join b on b.w > 5 right join c on a.k = b.k order by 1, 2, 3", "1 2 1, 1 2 2, 1 2 3, 4 2 1, 4 2 2, 4 2 3")]
    [DataRow("select a.id, b.id, c.id from a join b on b.w > 5 full join c on a.k = b.k order by 1, 2, 3", "1 2 1, 1 2 2, 1 2 3, 1 3 ~, 1 4 ~, 2 2 ~, 2 3 ~, 2 4 ~, 3 2 ~, 3 3 ~, 3 4 ~, 4 2 1, 4 2 2, 4 2 3, 4 3 ~, 4 4 ~")]
    [DataRow("select a.id, b.id, c.id, d.id from a join b on b.w > 5 right join c on c.id = b.id join a d on a.k = b.k order by 1, 2, 3, 4", "1 2 2 1, 1 2 2 2, 1 2 2 3, 1 2 2 4, 4 2 2 1, 4 2 2 2, 4 2 2 3, 4 2 2 4")]
    [DataRow("select a.id, b.id, c.id, d.id from a join b on b.w > 5 left join c on c.id = b.id join a d on a.k = b.k order by 1, 2, 3, 4", "1 2 2 1, 1 2 2 2, 1 2 2 3, 1 2 2 4, 4 2 2 1, 4 2 2 2, 4 2 2 3, 4 2 2 4")]
    [DataRow("select a.id, b.id, c.id, d.id from a join b on b.w > 5 join c on c.w > 1 join a d on a.k = b.k and c.w = b.w order by 1, 2, 3, 4", "1 2 2 1, 1 2 2 2, 1 2 2 3, 1 2 2 4, 4 2 2 1, 4 2 2 2, 4 2 2 3, 4 2 2 4")]
    [DataRow("select a.id, b.id from a join b on b.w > 5 where a.k = b.k order by 1, 2", "1 2, 4 2")]
    [DataRow("select a.id, b.id from a left join b on b.w > 5 where a.k = b.k order by 1, 2", "1 2, 4 2")]
    [DataRow("select a.id, b.id from a join b on b.w > a.id where a.k = b.k and a.s = '1' order by 1, 2", "1 1, 1 2")]
    [DataRow("select a.id, b.id from a join b on b.w > 5 where a.s = b.k and isnumeric(a.s) = 1 order by 1, 2", "1 2")]
    [DataRow("select a.id, b.id, c.id from a join b on b.w > 5 join c on a.k = b.k where a.id = 1 order by b.id", "1 2 1, 1 2 2, 1 2 3")]
    [DataRow("update a set k = b.w from a join b on b.w > 5 where a.k = b.k and a.id = 1; select id, k from a order by id", "1 6, 2 ~, 3 3, 4 1")]
    [DataRow("select a.id, x.n from a join b on b.w > 5 cross apply (select count(*) n from c where c.w = b.w) x where a.k = b.k order by 1, 2", "1 1, 4 1")]
    [DataRow("select a.id, d.id from a join (select id, k, count(*) over () n from b) d on d.n > 1 where a.k = d.k order by 1, 2", "1 1, 1 2, 4 1, 4 2")]
    [DataRow("select a.id, c.id from a, b join c on c.id > 0 where c.w = a.k + 4 and c.id = a.id order by 1, 2", "1 1, 1 1, 1 1, 1 1")]
    [DataRow("select a.id, b.id, c.id from a, b join c on c.id > 0 where c.id = a.id and b.id < 3 order by 1, 2", "1 1 1, 1 2 1, 2 1 2, 2 2 2, 3 1 3, 3 2 3")]
    public void AnEqualityWrittenElsewhere_LeavesTheRows(string query, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (id int primary key, k int, s varchar(9)); insert a values (1, 1, '1'), (2, null, 'x'), (3, 3, '3'), (4, 1, null);
            create table b (id int primary key, k int, w int); insert b values (1, 1, 5), (2, 1, 6), (3, null, 7), (4, 9, 8);
            create table c (id int primary key, w int); insert c values (1, 5), (2, 6), (3, null)
            """);
        using var reader = sim.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        AreEqual(expected, string.Join(", ", rows));
    }

    /// <summary>Two tables of 30,000 rows, whose product would take minutes.</summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow("select count(*) from a join b on b.w > 0 join c on a.k = b.k")]
    [DataRow("select count(*) from a left join b on b.w > 0 join c on a.k = b.k")]
    [DataRow("select count(*) from a join b on b.w > 0 where a.k = b.k")]
    [DataRow("select count(*) from a right join b on b.w >= a.k where a.k = b.k")]
    public void AnEqualityWrittenElsewhere_SparesTheProduct(string query)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (k int); insert a select value from generate_series(1, 30000);
            create table b (k int, w int); insert b select value, value from generate_series(1, 30000);
            create table c (id int); insert c values (1)
            """);
        using var command = sim.CreateDbConnection().CreateCommand();
        command.Connection!.Open();
        command.CommandText = query;
        command.CommandTimeout = 30;
        AreEqual(30000, command.ExecuteScalar());
    }
}
