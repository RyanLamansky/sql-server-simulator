using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A page of a join sorted by one of its sources, which the join reads in that
/// order no further than the page: the rows it answers, against the same query
/// sorted by a term no index has, and the rows it locks.
/// </summary>
[TestClass]
public sealed class JoinedPageTests
{
    private static Simulation Seeded()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table c (id int primary key, n varchar(10), r int); insert c select value, concat('c', value), value % 3 from generate_series(1, 50)",
            "create table o (id int primary key, c int, s int, d int not null); insert o select value, value % 55 + 1, value % 7, 1000 - value from generate_series(1, 1000); create index od on o (d); create index oc on o (c)",
            "create table l (id int primary key, o int, q int, index lo (o)); insert l select value, value % 1000 + 1, value % 5 from generate_series(1, 3000)",
            "create table h (id int, n varchar(10)); insert h select id, n from c");
        return simulation;
    }

    [TestMethod]
    [DataRow("o.id, c.n from o join c on c.id = o.c", "o.id")]
    [DataRow("o.id, c.n from o join c on c.id = o.c where o.s = 3", "o.id")]
    [DataRow("o.id, c.n from o left join c on c.id = o.c where o.s = 3", "o.id desc")]
    [DataRow("o.id, c.n from o join c on c.id = o.c where c.r = 1", "o.id")]
    [DataRow("o.id, c.n from o join c on c.id = o.c where c.id = 7", "o.id")]
    [DataRow("o.id, c.n from o join h c on c.id = o.c", "o.id")]
    [DataRow("o.id, c.n from o join c on c.id = o.c where o.d < 500", "o.d")]
    [DataRow("o.id, c.n from o join c on c.id = o.c where o.s = 99", "o.id")]
    [DataRow("o.id, c.n from o join c on c.id = o.c + 40", "o.id")]
    [DataRow("o.id, c.n, x.q from o join c on c.id = o.c cross apply (select sum(q) q from l where l.o = o.id) x", "o.id")]
    [DataRow("o.id, c.n from o join c on c.id = o.c where exists (select 1 from l where l.o = o.id and l.q = 4)", "o.id")]
    [DataRow("o.id, c.n from c join o with (updlock) on c.id = o.c where c.r = 2", "o.id")]
    [DataRow("o.id, c.n from c join o with (updlock, readpast) on c.id = o.c where c.r = 2 and o.s <> 4", "o.d desc")]
    [DataRow("o.id, c.n from o with (updlock), c where c.id = o.c and o.s = 5", "o.id")]
    public void Page_AnswersAsTheSortDoes(string query, string order)
    {
        var simulation = Seeded();
        foreach (var page in (ReadOnlySpan<string>)["offset 0 rows fetch next 5 rows only", "offset 7 rows fetch next 3 rows only", "offset 0 rows fetch next 600 rows only"])
        {
            string Rows(string orderBy)
            {
                using var reader = simulation.ExecuteReader($"select {query} order by {orderBy} {page}");
                return string.Join(" ", reader.EnumerateRecords().Select(record => string.Join(",", Enumerable.Range(0, record.FieldCount).Select(i => record[i].ToInvariantString()))));
            }

            AreEqual(Rows($"{order.Replace(" desc", "")} + 0{(order.EndsWith("desc", StringComparison.Ordinal) ? " desc" : "")}"), Rows(order));
        }
    }

    /// <summary>An index's order goes on by the clustered key, and has NULLs first, in every column of it.</summary>
    [TestMethod]
    [DataRow("select top (5) id from q order by due, id", "4,8,12,16,20")]
    [DataRow("select top (5) id from q order by due desc, id desc", "19,15,11,7,3")]
    [DataRow("select top (4) id from q where st = 1 order by due", "4,16,1,13")]
    [DataRow("select top (4) id from q where st = 1 order by due desc, id desc", "19,7,10,13")]
    [DataRow("select top (4) id from q where st = 1 and due > 0 order by due, id", "1,13,10,7")]
    [DataRow("select top (4) q.id from q join r on r.id = q.st where q.st = 1 order by q.due, q.id", "4,16,1,13")]
    [DataRow("select id from q where st = 1 order by due, id offset 2 rows fetch next 3 rows only", "1,13,10")]
    public void NullableOrder_ReadsTheIndex(string query, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table r (id int primary key); insert r values (0), (1), (2)",
            "create table q (id int primary key, st int not null, due int null, index a (due), index b (st, due)); insert q select value, value % 3, nullif(value % 4, 0) from generate_series(1, 20)");
        AreEqual(expected, string.Join(",", Extensions.FirstColumn(simulation.CreateOpenConnection(), query)));
    }

    /// <summary>A filter of another table keeps the page's own, which would fail, from rows it turns away, and one keeping none leaves the page empty.</summary>
    [TestMethod]
    public void AnotherTablesFilter_StillGuards()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table a (id int primary key, v varchar(5)); insert a select value, iif(value % 2 = 1, 'x', cast(value as varchar(5))) from generate_series(1, 1000)",
            "create table b (id int primary key, f int); insert b select value, value % 2 from generate_series(1, 1000)");
        const string query = "select top (2) a.id from a join b on b.id = a.id where b.f = {0} and cast(a.v as int) > 0 order by a.id";
        CollectionAssert.AreEqual(new object[] { 2, 4 }, Extensions.FirstColumn(simulation.CreateOpenConnection(), query.Replace("{0}", "0")));
        IsEmpty(Extensions.FirstColumn(simulation.CreateOpenConnection(), query.Replace("{0}", "7")));
        _ = simulation.AssertSqlError(query.Replace("{0}", "1"), 245);
    }

    /// <summary>
    /// A worker claims the next job without locking those behind it, so the
    /// next worker finds one (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select top (1) j.id from job j with (updlock, readpast) join queue q on q.id = j.queue where j.state = 0 order by j.id")]
    [DataRow("select top (1) j.id from job j with (updlock, readpast) join queue q on q.id = j.queue where j.state = 0 and q.active = 1 order by j.due")]
    [DataRow("select top (1) j.id from queue q join job j with (updlock, readpast) on q.id = j.queue where j.state = 0 order by j.id")]
    [DataRow("with d as (select top (1) j.id, j.state from job j with (updlock, readpast) join queue q on q.id = j.queue where j.state = 0 order by j.id) update d set state = 1 output inserted.id")]
    [DataRow("with d as (select j.id, j.state, row_number() over (order by j.id) rn from job j with (updlock, readpast) join queue q on q.id = j.queue where j.state = 0) update d set state = 1 output inserted.id where rn = 1")]
    public void TwoWorkers_ClaimDifferentJobs(string claim)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table queue (id int primary key, active bit); insert queue values (1, 1), (2, 1)",
            "create table job (id int primary key, queue int, state int, due int not null, index due (due)); insert job values (1, 1, 0, 1), (2, 2, 0, 2), (3, 1, 0, 3)");
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        AreEqual(1, first.CreateCommand($"begin tran; {claim}").ExecuteScalar());
        AreEqual(2, second.CreateCommand($"begin tran; {claim}").ExecuteScalar());
        AreEqual(3, simulation.ExecuteScalar(claim));
    }
}
