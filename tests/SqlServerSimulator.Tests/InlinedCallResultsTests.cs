using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a statement keeps of an inlined function's results never shows: a
/// result stands for the arguments that gave it, within one statement, and
/// only where real inlines the call. Values probed 2026-12-31 against SQL
/// Server 2025.
/// </summary>
[TestClass]
public sealed class InlinedCallResultsTests
{
    private static Simulation WithLookup()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int primary key, g int, s varchar(10)); insert t select value, value % 5, iif(value % 2 = 0, 'x', 'X') from generate_series(1, 200)",
            "create function lk (@g int) returns int as begin return (select max(id) from t where g = @g) end",
            "create function echo (@s varchar(10)) returns varchar(10) as begin return (select max(@s) from t where id = 1) end",
            "create function dflt (@g int = 3) returns int as begin return (select max(id) from t where g = @g) end");
        return sim;
    }

    [TestMethod]
    [DataRow("select sum(dbo.lk(g)) from t", 39600)]
    [DataRow("select count(distinct dbo.lk(g)) from t", 5)]
    [DataRow("select sum(dbo.lk(nullif(g, 1))) from t", 31760)]
    [DataRow("select sum(dbo.dflt(default)) - sum(dbo.dflt(3)) from t", 0)]
    [DataRow("with c as (select dbo.lk(g) v from t) select max(v) - min(v) from c", 4)]
    [DataRow("select count(*) from t where dbo.lk(g) = 200", 40)]
    [DataRow("begin tran; update t set g = dbo.lk(g); select sum(g) from t", 39600)]
    [DataRow("declare @a int = dbo.lk(1); update t set g = 1 where id = 200; select dbo.lk(1) - @a", 4)]
    [DataRow("declare @i int = 0, @n int = 0; while @i < 3 begin update t set id = 1000 + @i where id = (select max(id) from t where g = 1); set @n += (select dbo.lk(1)); set @i += 1 end; select @n", 3003)]
    public void TheAnswersAreTheSame(string query, int expected) => AreEqual(expected, WithLookup().ExecuteScalar(query));

    /// <summary>Arguments equal under the collation alone are each their own.</summary>
    [TestMethod]
    public void AnArgumentDifferingInCaseHasItsOwnResult() => AreEqual(
        2, WithLookup().ExecuteScalar("select count(distinct dbo.echo(s) collate Latin1_General_BIN2) from t"));

    /// <summary>A constraint's call sees the rows written ahead of the one it judges, and a computed column's is worked out as it is read.</summary>
    [TestMethod]
    public void ATablesOwnDefinitionKeepsNothing()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table c (a int)",
            "create function cn () returns int as begin return (select count(*) from dbo.c) end",
            "alter table c add constraint ck check (dbo.cn() < 4); create table k (a int, b as dbo.cn() + a); insert k values (1), (1)");
        AreEqual(3, sim.ExecuteNonQuery("insert c values (1), (2), (3)"));
        _ = sim.AssertSqlError("insert c values (4), (5)", 547);
        _ = sim.AssertSqlError("delete c; insert c select value from generate_series(1, 6)", 547);
        AreEqual(0, sim.ExecuteScalar("select count(*) from c"));
        AreEqual(3, sim.ExecuteScalar("insert c values (1), (2); select max(b) from k"));
        AreEqual(4, sim.ExecuteScalar("insert c values (3); select max(b) from k"));
    }

    /// <summary>A function an inlined one calls may draw at random.</summary>
    [TestMethod]
    [DataRow("rand()")]
    [DataRow("checksum(newid())")]
    public void ADrawIsMadeForEachRow(string draw)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            $"create view v as select {draw} r",
            "create function inner_draw () returns float as begin return (select r from v) end",
            "create function outer_draw (@x int) returns float as begin return dbo.inner_draw() + @x end");
        AreEqual("0,1", string.Join(',', sim.ExecuteScalar("select string_agg(cast(is_inlineable as int), ',') within group (order by object_id) from sys.sql_modules where object_name(object_id) like '%draw'")));
        IsGreaterThan(90, (int)sim.ExecuteScalar("select count(distinct dbo.outer_draw(1)) from generate_series(1, 100)")!);
        IsGreaterThan(90, (int)sim.ExecuteScalar("select count(distinct dbo.inner_draw()) from generate_series(1, 100)")!);
    }

    /// <summary>A function called from a statement writing a table counts the transaction real opens for it, as <c>@@TRANCOUNT</c> in the statement itself does.</summary>
    [TestMethod]
    [DataRow("insert t (n) select dbo.ft()", 2)]
    [DataRow("insert t (n) values (dbo.ft())", 2)]
    [DataRow("insert t (n) select n from dbo.mt()", 2)]
    [DataRow("begin tran; insert t (n) select dbo.ft()", 2)]
    [DataRow("insert t (n) select c from dbo.it()", 2)]
    [DataRow("insert t (n) select c from vt", 2)]
    [DataRow("insert t (n) values ((select c from vt))", 2)]
    [DataRow("insert t (n) values (0); update t set n = c from dbo.it()", 2)]
    [DataRow("select c into #x from vt; insert t (n) select c from #x", 2)]
    [DataRow("declare @v table (n int); insert @v select c from vt; insert t (n) select n from @v", 0)]
    [DataRow("insert t (n) values (0); update t set n = dbo.ft2()", 2)]
    [DataRow("declare @n int = dbo.ft(); insert t (n) values (@n)", 0)]
    public void AFunctionCountsItsCallersTransaction(string statement, int expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (n int)",
            "create function ft () returns int as begin return @@trancount end",
            "create function ft2 () returns int with inline = off as begin return dbo.ft() end",
            "create function mt () returns @r table (n int) as begin insert @r select @@trancount return end",
            "create view vt as select @@trancount c", "create function it () returns table as return select c from vt");
        AreEqual(expected, sim.ExecuteScalar($"{statement}; select max(n) from t"));
    }

    /// <summary>A variable's assignment is the value <c>DISTINCT</c> looks an <c>ORDER BY</c> term up by.</summary>
    [TestMethod]
    [DataRow("select distinct top 1 @a = id from t order by id", 1)]
    [DataRow("select distinct top 1 @a = id + 1 from t order by id + 1 desc", 201)]
    [DataRow("select distinct top 1 @a = (g) from t order by g desc", 4)]
    public void DistinctOrdersAnAssignment(string select, int expected) =>
        AreEqual(expected, WithLookup().ExecuteScalar($"declare @a int; {select}; select @a"));

    [TestMethod]
    public void DistinctRefusesAnOrderOutsideTheAssignment() =>
        _ = WithLookup().AssertSqlError("declare @a int; select distinct @a = id from t order by g", 145);

    /// <summary>A body real runs as a call takes back the warning an aggregate ahead of it owes.</summary>
    [TestMethod]
    [DataRow("select sum(v), dbo.pw(1) from n", 0)]
    [DataRow("select sum(dbo.pw(v)) from n", 0)]
    [DataRow("select sum(v) from n cross apply dbo.pt(g) p", 0)]
    [DataRow("select sum(v), dbo.pi1(1) from n", 1)]
    [DataRow("select dbo.pw(1) union all select sum(v) from n", 1)]
    [DataRow("select sum(v) from n; select dbo.pw(1)", 1)]
    public void ACalledBodyTakesBackTheNullWarning(string query, int warnings)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table n (v int, g int); insert n values (1, 1), (null, 1), (3, 2)",
            "create function pw (@x int) returns int with inline = off as begin return @x end",
            "create function pi1 (@x int) returns int as begin return @x end",
            "create function pt (@x int) returns @r table (a int) as begin insert @r values (@x) return end");
        using var connection = sim.CreateDbConnection();
        connection.Open();
        var seen = 0;
        connection.InfoMessage += (_, e) => seen += e.Errors.Cast<SimulatedError>().Count(static error => error.Number == 8153);
        using var command = connection.CreateCommand(query);
        using (var reader = command.ExecuteReader())
        {
            do
            {
                while (reader.Read())
                {
                }
            }
            while (reader.NextResult());
        }
        AreEqual(warnings, seen);
    }
}
