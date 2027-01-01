using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A page of a view, an inline function or a derived table: the rows it
/// answers, against the same query sorted by a term the body can't be asked
/// for, and how little of the table it reads.
/// </summary>
[TestClass]
public sealed class BodyPageTests
{
    private static Simulation Seeded(int rows = 1000)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            $"create table t (id int primary key, g int, v int, d int not null, s varchar(20), pad char(100) not null default '', index ig (g, id), index idd (d)); insert t (id, g, v, d, s) select value, value % 7, iif(value % 5 = 0, null, value % 11), 5000 - value, concat('s', value % 13) from generate_series(1, {rows})",
            "create table u (id int primary key, t int, w int, index ut (t)); insert u select value, value % 700 + 1, value % 4 from generate_series(1, 1500)",
            "create view plain as select id, g, v, d, s from t",
            "create view swapped as select d id, g, v, id d, s from t",
            "create view computed as select id, g + 0 g, v * 2 v, d, upper(s) s from t where g <> 3",
            "create view nested as select id, g, v, d, s from computed where d > 2000",
            "create view joined as select t.id, t.g, u.w v, t.d, t.s from t left join u on u.t = t.id and u.id % 2 = 0",
            "create view limited as select top (50) id, g, v, d, s from t order by d",
            "create view grouped as select g id, max(id) g, sum(v) v, min(d) d, min(s) s from t group by g",
            "create view numbered as select id, g, v, d, s, row_number() over (order by d desc) r from t",
            "create view united as select id, g, v, d, s from t where id < 150 union all select id, g, v, d, s from t where id >= 150",
            "create function f (@a int) returns table as return select id, g, v, d, s from t where g >= @a");
        return simulation;
    }

    private static string Rows(Simulation simulation, string query)
    {
        using var reader = simulation.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(reader.GetValue)));
        return string.Join(' ', rows);
    }

    [TestMethod]
    [DataRow("plain")]
    [DataRow("swapped")]
    [DataRow("computed")]
    [DataRow("nested")]
    [DataRow("joined")]
    [DataRow("limited")]
    [DataRow("grouped")]
    [DataRow("numbered")]
    [DataRow("united")]
    [DataRow("f(2)")]
    [DataRow("(select id, d g, v, g d, s from plain where g <> 1)")]
    public void Page_AnswersAsTheSortDoes(string body)
    {
        var simulation = Seeded();
        foreach (var filter in (ReadOnlySpan<string>)["", "where x.g = 2", "where x.id > 40 and x.g in (1, 4)", "where x.v is null", "where x.id % 3 = 0", "where x.g = 99"])
        {
            foreach (var (order, sorted) in (ReadOnlySpan<(string, string)>)[("x.id", "x.id + 0"), ("x.id desc", "x.id + 0 desc"), ("x.d", "x.d + 0"), ("x.g, x.id", "x.g + 0, x.id"), ("x.v desc, x.id", "x.v + 0 desc, x.id"), ("x.s, x.id", "concat(x.s, ''), x.id")])
            {
                // Rows alike in the sort's columns are alike in what is read.
                var columns = order.Contains("x.id", StringComparison.Ordinal) ? "x.id, x.g, x.d" : "x.d";
                foreach (var page in (ReadOnlySpan<string>)["offset 0 rows fetch next 5 rows only", "offset 7 rows fetch next 3 rows only"])
                    AreEqual(Rows(simulation, $"select {columns} from {body} x {filter} order by {sorted} {page}"), Rows(simulation, $"select {columns} from {body} x {filter} order by {order} {page}"), $"{filter} {order} {page}");
            }
        }
    }

    /// <summary>The page is read in the index's order no further than it goes, of the eighty pages and more the table takes.</summary>
    [TestMethod]
    [DataRow("select top (3) id from plain order by id desc")]
    [DataRow("select top (3) id from f(0) where id > 1000 order by id")]
    [DataRow("declare @n int = 3; select top (@n) id, v from computed where id > 1000 order by id")]
    [DataRow("select id from nested order by d offset 5 rows fetch next 3 rows only")]
    [DataRow("select top (1) x.id from (select id, d from plain) x order by x.d")]
    [DataRow("with c as (select id, s from plain) select top (2) s from c where id > 50 order by id")]
    [DataRow("select n from (select top (1) s n from f(1) where id = 1234) x")]
    [DataRow("select x.n from u join (select id, s n from f(1)) x on x.id = u.t where u.id = 77")]
    public void Page_ReadsNoFurther(string query)
    {
        using var connection = (SimulatedDbConnection)Seeded(5000).CreateOpenConnection();
        var reads = 0;
        connection.InfoMessage += (_, e) => reads += e.Errors.Where(static error => error.Number == 3615 && error.Message.StartsWith("Table 't'", StringComparison.Ordinal))
            .Sum(static error => int.Parse(error.Message.Split("logical reads ")[1].Split(',')[0], System.Globalization.CultureInfo.InvariantCulture));
        _ = connection.CreateCommand("set statistics io on").ExecuteNonQuery();
        _ = connection.CreateCommand(query).ExecuteNonQuery();
        IsInRange(1, 12, reads);
    }

    /// <summary>A filter predicate on the view takes its rows out before the page does.</summary>
    [TestMethod]
    public void PageOfAViewUnderAPolicy_IsOfTheRowsItLeaves()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "create view guarded with schemabinding as select id, d from dbo.t",
            "create function odd (@id int) returns table with schemabinding as return select 1 allowed where @id % 100 = 0",
            "create security policy p add filter predicate dbo.odd(id) on dbo.guarded");
        AreEqual("100 200 300", Rows(simulation, "select top (3) id from guarded order by id"));
    }

    /// <summary>A page beside a test of its own, or of a subquery's outer row, is of the rows that pass it.</summary>
    [TestMethod]
    public void PageBesideATestTheBodyDoesNotTake()
    {
        var simulation = Seeded();
        AreEqual("10 20", Rows(simulation, "select top (2) x.id from plain x where exists (select 1 from u where u.t = x.id and x.id % 10 = 0) order by x.id"));
        AreEqual("1,8 2,9 3,10", Rows(simulation, "select t.id, (select top (1) x.id from f(t.g) x where x.g = t.g and x.id > t.id order by x.id) from t where t.id <= 3 order by t.id"));
        AreEqual("7,4 6,2 5,0", Rows(simulation, "select top (3) id, (id - 5) * 2 q from plain where id < 8 order by id desc"));
    }
}
