using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The order real leaves rows of equal ORDER BY keys in, which follows from the
/// keys and the order the rows arrive in; every answer here is real's
/// (probed 2026-12-26 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class TieOrderTests
{
    private static string Rows(string query)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table n (id int not null, k int not null, g int not null, s varchar(5) null);
            insert n select value, value % 10, value % 2, iif(value % 4 = 0, null, concat('s', value % 3)) from generate_series(1, 33);
            create table w (id int not null primary key, k int not null);
            insert w values (1, 5), (2, 5), (3, 5), (4, 5), (5, 3), (6, 3), (7, 1), (8, 3)
            """);
        using var reader = simulation.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => $"{reader.GetValue(i)}")));
        return string.Join(", ", rows);
    }

    [TestMethod]
    [DataRow("select id from n order by k", "10, 20, 30, 31, 21, 11, 1, 2, 12, 22, 32, 33, 23, 13, 3, 4, 14, 24, 25, 15, 5, 6, 16, 26, 27, 17, 7, 8, 18, 28, 29, 19, 9")]
    [DataRow("select id from n order by k desc", "9, 19, 29, 28, 18, 8, 7, 17, 27, 26, 6, 16, 15, 5, 25, 24, 4, 14, 13, 3, 23, 33, 22, 32, 2, 12, 11, 1, 31, 21, 20, 30, 10")]
    [DataRow("select id from n order by s", "4, 8, 12, 16, 20, 24, 28, 32, 33, 27, 30, 18, 21, 3, 15, 6, 9, 10, 1, 7, 13, 22, 19, 25, 31, 29, 26, 23, 14, 17, 2, 5, 11")]
    [DataRow("select g, id from n where id < 9 union all select g, id + 100 from n where id < 4 order by g", "0 2, 0 4, 0 6, 0 8, 0 102, 1 103, 1 1, 1 101, 1 7, 1 5, 1 3")]
    public void Sort(string query, string rows) => AreEqual(rows, Rows(query));

    // A TOP or an OFFSET and FETCH of few rows has a sort of its own where the plan knows their number.
    [TestMethod]
    [DataRow("select top 5 id from n where id < 9 order by g", "2, 4, 6, 8, 5")]
    [DataRow("declare @n int = 5; select top (@n) id from n where id < 9 order by g", "2, 4, 6, 8, 1")]
    [DataRow("declare @n int = 5; select top (@n) id from n where id < 9 order by g option (recompile)", "2, 4, 6, 8, 5")]
    [DataRow("select id from n where id < 9 order by g offset 3 rows fetch next 3 rows only", "8, 7, 5")]
    [DataRow("select top 101 id from n where id < 9 order by g", "2, 4, 6, 8, 1, 7, 5, 3")]
    [DataRow("select top (2) with ties id from w order by k", "7, 8, 5, 6")]
    public void Top(string query, string rows) => AreEqual(rows, Rows(query));

    [TestMethod]
    public void KeyOfOneValue_IsNotSorted() => AreEqual("1, 3, 5, 7, 9", Rows("select top 5 id from n where g = 1 order by g"));

    [TestMethod]
    [DataRow("select id from (select id, row_number() over (partition by g order by k) r from n) d where r = 1", "10, 21")]
    [DataRow("select id, row_number() over (order by g) r from n where id < 9", "2 1, 4 2, 6 3, 8 4, 1 5, 7 6, 5 7, 3 8")]
    [DataRow("select string_agg(id, ',') within group (order by g) from n where id < 12", "2,4,6,8,10,11,1,9,7,5,3")]
    [DataRow("select g, string_agg(id, ',') within group (order by k) from n where id < 25 group by g", "0 10,20,22,12,2,4,14,24,16,6,8,18, 1 21,1,11,13,3,23,5,15,17,7,9,19")]
    public void WindowsAndAggregates(string query, string rows) => AreEqual(rows, Rows(query));

    // The rows come to the sort in the order their groups or their DISTINCT left them, or in the ORDER BY's already.
    [TestMethod]
    [DataRow("select k, count(*) c from n group by k order by c desc", "1 4, 2 4, 3 4, 4 3, 5 3, 6 3, 7 3, 8 3, 9 3, 0 3")]
    [DataRow("select g, k, count(*) c from n where id < 7 group by g, k, id order by k", "1 1 1, 0 2 1, 1 3 1, 0 4 1, 1 5 1, 0 6 1")]
    [DataRow("select distinct g, id from n where id < 9 order by g", "0 2, 0 4, 0 6, 0 8, 1 1, 1 3, 1 5, 1 7")]
    [DataRow("select id from (select distinct s, g, id from n where id < 9) d order by g", "4, 8, 6, 2, 3, 1, 7, 5")]
    public void GroupsAndDistinctRows(string query, string rows) => AreEqual(rows, Rows(query));

    // An index in the wanted order is read rather than sorted, and its ties follow the table's order,
    // where it holds every column or the table is small enough for looking the others up.
    [TestMethod]
    [DataRow(8, "", "select id, row_number() over (order by k) r from i", "2 1, 4 2, 6 3, 8 4, 1 5, 7 6, 5 7, 3 8")]
    [DataRow(8, "create index ik on i (k)", "select id, row_number() over (order by k) r from i", "2 1, 4 2, 6 3, 8 4, 1 5, 3 6, 5 7, 7 8")]
    [DataRow(8, "create index ik on i (k)", "select id, row_number() over (order by k desc) r from i", "7 1, 5 2, 3 3, 1 4, 8 5, 6 6, 4 7, 2 8")]
    [DataRow(8, "create index ik on i (k)", "select id, row_number() over (order by k) r, p from i", "2 1 9, 4 2 9, 6 3 9, 8 4 9, 1 5 9, 3 6 9, 5 7 9, 7 8 9")]
    [DataRow(8, "create index ik on i (k)", "select id, p from i order by k", "2 9, 4 9, 6 9, 8 9, 1 9, 3 9, 5 9, 7 9")]
    [DataRow(70, "create index ik on i (k)", "select id, r from (select id, p, row_number() over (order by k) r from i) d where r % 10 = 9", "18 9, 38 19, 58 29, 7 39, 27 49, 47 59, 67 69")]
    [DataRow(70, "create index ik on i (k)", "select id, p, r from (select id, p, row_number() over (order by k) r from i) d where r % 10 = 9", "18 9 9, 38 9 19, 58 9 29, 65 9 39, 45 9 49, 25 9 59, 5 9 69")]
    [DataRow(70, "create index ik on i (k)", "select id, r from (select id, p, row_number() over (order by k) r from i) d where r between 34 and 38", "68 34, 70 35, 1 36, 3 37, 5 38")]
    [DataRow(70, "create index ik on i (k)", "select id, p, r from (select id, p, row_number() over (order by k) r from i) d where r between 34 and 38", "68 9 34, 70 9 35, 1 9 36, 69 9 37, 67 9 38")]
    [DataRow(70, "create index ik on i (k)", "select top 3 id, p from i order by k desc", "69 9, 67 9, 65 9")]
    public void Index(int count, string index, string query, string rows) =>
        AreEqual(rows, Rows($"create table i (id int not null primary key, k int not null, p int not null); insert i select value, value % 2, 9 from generate_series(1, {count}); {index}; {query}"));

    [TestMethod]
    public void Index_DrivesAJoin() => AreEqual("1 4, 2 4, 3 4", Rows("""
        create table j (id int not null primary key, k int not null, index ik (k)); insert j values (4, 1), (6, 1), (2, 5);
        select top 3 w.id, j.id from j cross join w order by j.k
        """));

    // A name means the select list's column before a source's, an index on that one's notwithstanding.
    [TestMethod]
    [DataRow("select a.id from a join b on a.id = b.id order by id", "1, 2, 3")]
    [DataRow("select a.x as x from a join b on a.id = b.id order by x desc", "2, 2, 1")]
    [DataRow("select top 2 a.id from a join a z on a.id = z.id order by id desc", "3, 2")]
    [DataRow("select a.id from a join b on a.id = b.id where a.id > 9 order by id", "")]
    [DataRow("select x as id from b order by id", "7, 8, 9")]
    [DataRow("select id as x from b order by x", "1, 2, 3")]
    [DataRow("select top 2 x as id from b order by id", "7, 8")]
    [DataRow("select x as id from b where id > 1 order by id", "7, 8")]
    [DataRow("select x as id, id as x from b order by id offset 1 rows fetch next 1 rows only", "8 2")]
    [DataRow("select id, x from b order by 2", "3 7, 2 8, 1 9")]
    [DataRow("select x as id from b order by b.id", "9, 8, 7")]
    public void Alias_ComesBeforeASourcesColumn(string query, string rows) =>
        AreEqual(rows, Rows($"""
            create table a (id int not null primary key, x int not null); insert a values (1, 1), (2, 2), (3, 2);
            create table b (id int not null primary key, x int not null, index bx (x)); insert b values (1, 9), (2, 8), (3, 7);
            {query}
            """));
}
