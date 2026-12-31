using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A write whose expressions read its own target, through a function or a
/// subquery, reads it as the statement found it, not as its rows so far left
/// it. Every expectation was read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class OwnTargetReadTests
{
    private static string Run(Simulation sim, string batch)
    {
        using var reader = sim.ExecuteReader(batch);
        var rows = new List<string>();
        do
        {
            while (reader.Read())
                rows.Add(string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        } while (reader.NextResult());
        return string.Join(" / ", rows);
    }

    [TestMethod]
    [DataRow("update t set b = dbo.fi(a)", "1:10 2:10 3:10 4:10")]
    [DataRow("update t set b = dbo.fn(a)", "1:10 2:10 3:10 4:10")]
    [DataRow("update t set b = (select sum(b) from t)", "1:10 2:10 3:10 4:10")]
    [DataRow("update v set b = dbo.fn(a)", "1:10 2:10 3:10 4:10")]
    [DataRow("update t set b = x.s from t cross apply dbo.tf(t.a) x", "1:10 2:10 3:10 4:10")]
    [DataRow("update t set b = x.s from t cross apply dbo.tm(t.a) x", "1:10 2:10 3:10 4:10")]
    [DataRow("update t set b = 10 where dbo.fn(a) < 12", "1:10 2:10 3:10 4:10")]
    [DataRow("update t set b = 10 where dbo.fi(a) < 12", "1:10 2:10 3:10 4:10")]
    [DataRow("update t set b = 10 where (select sum(b) from t u where u.a <> t.a) < 12", "1:10 2:10 3:10 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = dbo.fi(t.a)", "1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = dbo.fn(t.a)", "1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select sum(b) from t)", "1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched and dbo.fn(t.a) < 12 then update set b = 10", "1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched and (select sum(b) from t) < 12 then update set b = 10", "1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select s from dbo.tm(1))", "1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select s from dbo.tf(1))", "1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (values (5), (6), (1)) s(a) on s.a = t.a when not matched then insert values (s.a, dbo.fn(1)) when matched then update set b = dbo.fn(1)", "1:10 2:2 3:3 4:4 5:10 6:10")]
    [DataRow("merge t using (values (5), (6)) s(a) on s.a = t.a when not matched then insert values (s.a, (select count(*) from t))", "1:1 2:2 3:3 4:4 5:4 6:4")]
    [DataRow("merge t using (values (5), (6)) s(a) on s.a = t.a when not matched and dbo.fd(0) < 5 then insert values (s.a, 0)", "1:1 2:2 3:3 4:4 5:0 6:0")]
    [DataRow("merge t using (values (1)) s(a) on s.a = t.a when not matched by source and dbo.fd(0) > 2 then delete", "1:1")]
    [DataRow("merge t using (values (1)) s(a) on s.a = t.a when not matched by source and (select count(*) from t) > 2 then delete", "1:1")]
    [DataRow("delete t where dbo.fd(0) > 2", "~")]
    [DataRow("delete t where (select count(*) from t) > 2", "~")]
    [DataRow("delete t from t cross apply dbo.tm(1) x where x.n > 2", "~")]
    [DataRow("insert t select a + 10, dbo.fn(a) from t", "1:1 2:2 3:3 4:4 11:10 12:10 13:10 14:10")]
    [DataRow("insert t select a + 10, dbo.fd(0) from t", "1:1 2:2 3:3 4:4 11:4 12:4 13:4 14:4")]
    [DataRow("insert t select a + 10, (select count(*) from t) from t", "1:1 2:2 3:3 4:4 11:4 12:4 13:4 14:4")]
    [DataRow("insert t select v.a, dbo.fd(0) from (values (11), (12)) v(a)", "1:1 2:2 3:3 4:4 11:4 12:4")]
    [DataRow("insert t values (11, (select count(*) from t)), (12, (select count(*) from t))", "1:1 2:2 3:3 4:4 11:4 12:4")]
    [DataRow("insert t select a + 10, x.n from t cross apply dbo.tm(a) x", "1:1 2:2 3:3 4:4 11:4 12:4 13:4 14:4")]
    [DataRow("declare @n int; update t set @n = dbo.fn(1), b = @n", "1:10 2:10 3:10 4:10")]
    [DataRow("update t set b = dbo.fn(a) output inserted.a, inserted.b", "1,10 / 2,10 / 3,10 / 4,10 / 1:10 2:10 3:10 4:10")]
    [DataRow("update t set b = 10 output inserted.a where dbo.fn(a) < 12", "1 / 2 / 3 / 4 / 1:10 2:10 3:10 4:10")]
    [DataRow("delete t output deleted.a where dbo.fd(0) > 2", "1 / 2 / 3 / 4 / ~")]
    [DataRow("insert t output inserted.a, inserted.b select a + 10, dbo.fd(0) from t", "11,4 / 12,4 / 13,4 / 14,4 / 1:1 2:2 3:3 4:4 11:4 12:4 13:4 14:4")]
    [DataRow("insert t output inserted.a, inserted.b select v.a, dbo.fd(0) from (values (11), (12)) v(a)", "11,4 / 12,4 / 1:1 2:2 3:3 4:4 11:4 12:4")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select sum(b) from t u where u.a <> t.a)", "1:9 2:8 3:3 4:6")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched and (select sum(b) from t u where u.a <> t.a) < 9 then update set b = 10", "1:1 2:10 3:3 4:10")]
    [DataRow("merge t using (values (5), (6)) s(a) on s.a = t.a when not matched then insert values (s.a, (select count(*) from t u where u.a <> s.a))", "1:1 2:2 3:3 4:4 5:4 6:4")]
    [DataRow("merge t using (values (5), (6)) s(a) on s.a = t.a when not matched and not exists (select 1 from t u where u.a = s.a - 1 and u.a > 4) then insert values (s.a, 0)", "1:1 2:2 3:3 4:4 5:0 6:0")]
    [DataRow("declare @n int; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set @n = dbo.fn(1), b = @n", "1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = dbo.fn(t.a) output inserted.a, inserted.b", "1,10 / 2,10 / 4,10 / 1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select sum(b) from v u where u.a <> t.a)", "1:9 2:8 3:3 4:6")]
    [DataRow("merge v using (select a from t where a in (1, 2, 4)) s on s.a = v.a when matched then update set b = dbo.fn(v.a)", "1:10 2:10 3:3 4:10")]
    [DataRow("merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select max(x.s) from dbo.tm(t.a) x)", "1:10 2:10 3:3 4:10")]
    [DataRow("update t set b = (select sum(b) from t u where u.a <> t.a) output inserted.a, inserted.b", "1,9 / 2,8 / 3,7 / 4,6 / 1:9 2:8 3:7 4:6")]
    [DataRow("update x set b = dbo.fn(x.a) output inserted.a, inserted.b from t x join v on v.a = x.a", "1,10 / 2,10 / 3,10 / 4,10 / 1:10 2:10 3:10 4:10")]
    [DataRow("delete x output deleted.a from t x join v on v.a = x.a where dbo.fd(0) > 2", "1 / 2 / 3 / 4 / ~")]
    [DataRow("insert t output inserted.a, inserted.b select u.a + 10, (select count(*) from t w where w.a <> u.a) from t u", "11,3 / 12,3 / 13,3 / 14,3 / 1:1 2:2 3:3 4:4 11:3 12:3 13:3 14:3")]
    [DataRow("merge t using (values (5), (6), (7)) s(a) on s.a = t.a when not matched then insert values (s.a, dbo.fd(s.a)) output inserted.a, inserted.b", "5,4 / 6,4 / 7,4 / 1:1 2:2 3:3 4:4 5:4 6:4 7:4")]
    public void ReadsItAsTheStatementFoundIt(string statement, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (a int primary key, b int); insert t values (1, 1), (2, 2), (3, 3), (4, 4)",
            "create function fi (@x int) returns int as begin return (select sum(b) from dbo.t) end",
            "create function fn (@x int) returns int with inline = off as begin return (select sum(b) from dbo.t) end",
            "create function fd (@x int) returns int with inline = off as begin declare @r int; select @r = count(*) from dbo.t where a <> @x; return @r end",
            "create function tf (@x int) returns table as return select sum(b) s, count(*) n from dbo.t",
            "create function tm (@x int) returns @r table (s int, n int) as begin insert @r select sum(b), count(*) from dbo.t; return end",
            "create view v as select a, b from t");
        AreEqual(expected, Run(sim, $"{statement}; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t"));
    }

    /// <summary>A default that asks a function for the next number, and that function called in a VALUES list.</summary>
    [TestMethod]
    [DataRow("insert t2 (s) values ('a')", "1,2,3")]
    [DataRow("insert t2 (s) values ('a'), ('b'), ('c')", "1,2,3,3,3")]
    [DataRow("insert t2 (s) select 'x' from generate_series(1, 4)", "1,2,3,3,3,3")]
    [DataRow("insert t2 (n, s) values (default, 'a'), (default, 'b')", "1,2,3,4")]
    [DataRow("insert t2 (n, s) values (default, 'a'), (100, 'b'), (default, 'c')", "1,2,3,100,101")]
    [DataRow("insert t2 default values; insert t2 default values", "1,2,3,4")]
    [DataRow("insert t2 (n, s) values (dbo.nx(), 'a'), (dbo.nx(), 'b')", "1,2,3,4")]
    [DataRow("insert t2 (n, s) values (dbo.ni(), 'a'), (dbo.ni(), 'b')", "1,2,3,3")]
    [DataRow("insert t2 (n, s) select dbo.nx(), 'x' from generate_series(1, 3)", "1,2,3,3,3")]
    [DataRow("insert t2 (n, s) values ((select max(n) + 1 from t2), 'a'), ((select max(n) + 1 from t2), 'b')", "1,2,3,3")]
    [DataRow("insert t2 (s) output inserted.n values ('a'), ('b')", "3 / 3 / 1,2,3,3")]
    [DataRow("declare @t table (n int); insert t2 (s) output inserted.n into @t values ('a'), ('b'); select string_agg(n, ',') from @t", "3,3 / 1,2,3,3")]
    public void ANextNumberFunction(string statement, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t2 (a int identity primary key, n int, s varchar(9)); insert t2 (n) values (1), (2)",
            "create function nx () returns int with inline = off as begin return (select max(n) + 1 from dbo.t2) end",
            "create function ni () returns int as begin return (select max(n) + 1 from dbo.t2) end",
            "alter table t2 add constraint dn default dbo.nx() for n");
        AreEqual(expected, Run(sim, $"{statement}; select string_agg(n, ',') within group (order by a) from t2"));
    }

    /// <summary>An OUTPUT clause takes only a function known to read no data.</summary>
    [TestMethod]
    [DataRow("update t set b = 2 output dbo.f1(1)", 345)]
    [DataRow("update t set b = 2 output dbo.f2(1)", 0)]
    [DataRow("update t set b = 2 output dbo.f3(1)", 345)]
    [DataRow("update t set b = 2 output dbo.f4(1)", 345)]
    [DataRow("update t set b = 2 output dbo.f5(1)", 0)]
    [DataRow("update t set b = 2 output dbo.f6(1)", 345)]
    [DataRow("update t set b = 2 output dbo.f7(1)", 0)]
    [DataRow("update t set b = 2 output dbo.f8(1)", 345)]
    [DataRow("delete t output dbo.f4(1)", 345)]
    [DataRow("delete t output deleted.a, dbo.f1(deleted.a)", 345)]
    [DataRow("insert t output dbo.f1(1) values (9, 9)", 345)]
    [DataRow("insert t output dbo.f2(inserted.a) values (9, 9)", 0)]
    [DataRow("merge t using (select 1 a) s on s.a = t.a when matched then delete output dbo.f1(1);", 345)]
    [DataRow("merge t using (select 1 a) s on s.a = t.a when matched then delete output dbo.f2(1);", 0)]
    [DataRow("update t set b = 2 output dbo.f1(1) into u", 345)]
    [DataRow("update t set b = 2 output dbo.f2(1) into u", 0)]
    [DataRow("update v set b = 2 output dbo.f1(1)", 345)]
    [DataRow("update t set b = 2 output upper(dbo.f1(1))", 345)]
    [DataRow("insert u select a from (update t set b = 2 output dbo.f1(inserted.a) a) x", 345)]
    [DataRow("update t set b = 2 output inserted.a where 1 = 0 and dbo.f1(1) = 2", 0)]
    [DataRow("declare @i int; if @i = 1 update t set b = 2 output dbo.f1(1)", 345)]
    public void AnOutputClausesFunction(string statement, int refusal)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (a int primary key, b int); insert t values (1, 1), (2, 2); create table u (a int)",
            "create function f1 (@x int) returns int as begin return @x + 1 end",
            "create function f2 (@x int) returns int with schemabinding as begin return @x + 1 end",
            "create function f3 (@x int) returns int with schemabinding as begin return (select count(*) from dbo.t) end",
            "create function f4 (@x int) returns int as begin return (select count(*) from dbo.t) end",
            "create function f5 (@x int) returns int with schemabinding as begin return dbo.f2(@x) end",
            "create function f6 (@x int) returns int with schemabinding as begin return dbo.f3(@x) end",
            "create function f7 (@x int) returns int with schemabinding as begin declare @t table (a int); insert @t values (1); return (select count(*) from @t) end",
            "create function f8 (@x int) returns int as begin return datediff(day, getdate(), getdate()) end",
            "create view v as select a, b from t");
        if (refusal == 0)
            _ = sim.ExecuteNonQuery(statement);
        else
            _ = sim.AssertSqlError(statement, refusal);
    }

    /// <summary>
    /// A VALUES list is computed whole where a subquery, or a function inlined
    /// as one, stands anywhere in it, and otherwise row by row as they go in.
    /// </summary>
    [TestMethod]
    [DataRow("insert t values (1, dbo.cnt() + dbo.cntw()), (2, dbo.cnt() + dbo.cntw()), (3, dbo.cnt() + dbo.cntw())", "1:0 2:0 3:0")]
    [DataRow("insert t values (1, dbo.cntw()), (2, dbo.cntw()), (3, dbo.cntw())", "1:0 2:1 3:2")]
    [DataRow("insert t values (1, dbo.cntw()), (2, dbo.cnt()), (3, dbo.cntw())", "1:0 2:0 3:0")]
    [DataRow("insert t values (dbo.cntw(), 1), (2, dbo.cnt()), (3, dbo.cntw())", "0:1 2:0 3:0")]
    [DataRow("insert t values (1, (select count(*) from t)), (2, dbo.cntw()), (3, dbo.cntw())", "1:0 2:0 3:0")]
    [DataRow("insert t values (1, (select 7)), (2, dbo.cntw()), (3, dbo.cntw())", "1:7 2:0 3:0")]
    [DataRow("insert t values (dbo.pl(1), dbo.cntw()), (2, dbo.cntw())", "2:0 2:1")]
    [DataRow("insert t values (dbo.bp(1), dbo.cntw()), (2, dbo.cntw())", "2:0 2:1")]
    [DataRow("insert t values (abs(-1), dbo.cntw()), (len('ab'), dbo.cntw())", "1:0 2:1")]
    [DataRow("insert t values (1, 0), (2, 100 / dbo.cntw())", "1:0 2:100")]
    [DataRow("insert t values (1, 0), (2, dbo.cntw() * 2), (3, isnull(dbo.cntw(), 0))", "1:0 2:2 3:2")]
    [DataRow("insert t (a) values (dbo.cntw()), (dbo.cntw())", "0: 1:")]
    [DataRow("insert t (a, b) values (1, default), (2, dbo.cntw())", "1: 2:1")]
    [DataRow("insert t output inserted.a, inserted.b values (1, dbo.cntw()), (2, dbo.cntw())", "1,0 / 2,1 / 1:0 2:1")]
    [DataRow("declare @o table (a int, b int); insert t output inserted.a, inserted.b into @o values (1, dbo.cntw()), (2, dbo.cntw()); select * from @o", "1,0 / 2,1 / 1:0 2:1")]
    [DataRow("insert top (2) t values (1, dbo.cntw()), (2, dbo.cntw()), (3, dbo.cntw())", "1:0 2:1")]
    [DataRow("insert t values (1, dbo.cntw()), (2, case when dbo.cntw() = 1 then 50 else 60 end)", "1:0 2:50")]
    [DataRow("declare @v int = 3; insert t values (@v, dbo.cntw()), (@v + 1, dbo.cntw())", "3:0 4:1")]
    [DataRow("insert t values (1, dbo.bp(dbo.cntw())), (2, dbo.bp(dbo.cntw()))", "1:1 2:2")]
    [DataRow("insert t values (1, dbo.cntw()), (5, dbo.cntw()), (6, dbo.pv(3))", "1:0 5:0 6:3")]
    [DataRow("insert t values (dbo.pv(1), dbo.cntw()), (5, dbo.cntw())", "1:0 5:0")]
    [DataRow("insert t values (1, dbo.pi(3)), (5, dbo.cntw()), (6, dbo.cntw())", "1:1 5:1 6:2")]
    public void AValuesList(string statement, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (a int, b int)",
            "create function cnt () returns int as begin return (select count(*) from dbo.t) end",
            "create function cntw () returns int with inline = off as begin return (select count(*) from dbo.t) end",
            "create function pl (@x int) returns int as begin return @x + 1 end",
            "create function pv (@x int) returns int as begin declare @r int = @x; return @r end",
            "create function pi (@x int) returns int as begin if @x > 1 return 1; return 0 end",
            "create function bp (@x int) returns int with schemabinding as begin return @x + 1 end");
        AreEqual(expected, Run(sim, $"{statement}; select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t"));
    }

    /// <summary>Whether a function reads is asked of its body, and of those it calls, as they stand.</summary>
    [TestMethod]
    public void AFunctionAlteredToReadIsAskedAgain()
    {
        var sim = new Simulation();
        const string Insert = "begin tran; insert t values (1, dbo.outerf()), (2, dbo.outerf()); select string_agg(b, ',') within group (order by a) from t; rollback";
        sim.ExecuteBatches(
            "create table t (a int, b int)",
            "create function innerf () returns int with inline = off as begin return 5 end",
            "create function outerf () returns int with inline = off as begin return dbo.innerf() end");
        AreEqual("5,5", Run(sim, Insert));
        _ = sim.ExecuteNonQuery("alter function innerf () returns int with inline = off as begin return (select count(*) from dbo.t) end");
        AreEqual("0,1", Run(sim, Insert));
        _ = sim.ExecuteNonQuery("alter function outerf () returns int with inline = off as begin return 7 end");
        AreEqual("7,7", Run(sim, Insert));
    }

    /// <summary>A cell left to its row's own write still takes the type its column's rows unify to.</summary>
    [TestMethod]
    [DataRow("insert m (v) values (cast(1 as bigint)), (dbo.ri()), (null); select string_agg(isnull(cast(sql_variant_property(v, 'BaseType') as varchar(20)), '-'), ' ') from m", "bigint bigint -")]
    [DataRow("insert m (s) values (1.5), (dbo.ri()); select string_agg(s, ' ') from m", "1.5 7.0")]
    [DataRow("insert m (s, v) values (default, dbo.ri()), (dbo.rs(), 1.25), (dbo.rs(), default); select string_agg(concat(s, ':', cast(v as varchar(20))), ' ') from m", ":7.00 zz:1.25 zz:")]
    public void ACellComputedInTurnTakesItsColumnsType(string statement, string expected) => AreEqual(expected, Run(WithReaders(), statement));

    [TestMethod]
    [DataRow("insert m (s) values (1), (dbo.rs())", 245)]
    [DataRow("insert m (v) values (cast('2020-01-01' as date)), (dbo.rs())", 241)]
    public void ACellComputedInTurnFailsToConvert(string statement, int number)
    {
        var sim = WithReaders();
        _ = sim.AssertSqlError(statement, number);
        AreEqual(0, sim.ExecuteScalar("select count(*) from m"));
    }

    private static Simulation WithReaders()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (a int); insert t values (1); create table m (s varchar(20), v sql_variant)",
            "create function ri () returns int with inline = off as begin return (select 7 from dbo.t) end",
            "create function rs () returns varchar(20) with inline = off as begin return (select 'zz' from dbo.t) end");
        return sim;
    }

    /// <summary>A read through a synonym, or another database's name for the function, is a read.</summary>
    [TestMethod]
    [DataRow("dbo.sn()")]
    [DataRow("simulated.dbo.mx()")]
    public void AFunctionReadingThroughAnotherName(string call)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (a int, b int); insert t values (1, 1), (2, 2), (3, 3)",
            "create function mx () returns int with inline = off as begin return (select max(b) from dbo.t) end",
            "create synonym sn for dbo.mx",
            $"create function via () returns int with inline = off as begin return {call} end");
        AreEqual("4,4,4", Run(sim, "begin tran; merge t using (values (1), (2), (3)) s (a) on s.a = t.a when matched then update set b = dbo.via() + 1; select string_agg(b, ',') from t; rollback"));
        AreEqual("4 / 4 / 4", Run(sim, "update t set b = dbo.via() + 1 output inserted.b"));
    }

    /// <summary>
    /// A clustered key ignoring duplicates leaves the list row by row, a
    /// nonclustered one has it computed first; the notice goes out though a
    /// later row's function runs statements of its own.
    /// </summary>
    [TestMethod]
    [DataRow("create table t (a int primary key with (ignore_dup_key = on), b int)", "1:0 2:1 3:2")]
    [DataRow("create table t (a int, b int); create unique index ix on t (a) with (ignore_dup_key = on)", "1:0 2:0 3:0")]
    [DataRow("create table t (a int primary key nonclustered with (ignore_dup_key = on), b int)", "1:0 2:0 3:0")]
    public void AListWithADuplicateIgnored(string table, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(table, "create function n () returns int with inline = off as begin declare @i int = 1; return (select count(*) from dbo.t) end");
        using var connection = sim.CreateDbConnection();
        connection.Open();
        var messages = new List<string>();
        connection.InfoMessage += (_, e) => messages.Add(e.Message);
        using var command = connection.CreateCommand("insert t values (1, dbo.n()), (1, dbo.n()), (2, dbo.n()), (3, dbo.n())");
        AreEqual(3, command.ExecuteNonQuery());
        AreEqual("Duplicate key was ignored.", string.Join('|', messages));
        AreEqual(expected, Run(sim, "select string_agg(concat(a, ':', b), ' ') within group (order by a) from t"));
    }

    /// <summary>A function's argument that is a subquery naming the written table, in a function's argument of its own or not.</summary>
    [TestMethod]
    [DataRow("update t set b = 9 where 2 in (select n.a from tf(b) n); select string_agg(concat(a, ':', b), ' ') from t", "1:9 2:5")]
    [DataRow("update t set b = 9 where 3 in (select n.a from tf((select max(s.a) from tf(b) s)) n); select string_agg(concat(a, ':', b), ' ') from t", "1:9 2:5")]
    [DataRow("delete t where 3 in (select n.a from tf((select max(s.a) from tf(t.b) s)) n); select string_agg(concat(a, ':', b), ' ') from t", "2:5")]
    [DataRow("select a from t where 3 in (select n.a from tf((select max(s.a) from tf(b) s)) n)", "1")]
    [DataRow("select a from t where 3 in (select n.a from tf((select max(s.a) from tm(b) s)) n)", "1")]
    [DataRow("update t set b = (select max(n.a) from tf((select b)) n); select string_agg(concat(a, ':', b), ' ') from t", "1:2 2:6")]
    [DataRow("update t set b = (select max(n.a) from tf((select max(s.b) from t s where s.a = t.a)) n); select string_agg(concat(a, ':', b), ' ') from t", "1:2 2:6")]
    [DataRow("declare @t table (a int, b int); insert @t values (1, 1); update @t set b = 9 where 3 in (select n.a from tf((select max(s.a) from tf(b) s)) n); select * from @t", "1,9")]
    [DataRow("declare @t table (a int, b int); insert @t values (1, 1); update @t set b = 9 where 2 in (select n.a from tf(b) n); select * from @t", "1,9")]
    [DataRow("merge t using (select 1 a) s on s.a = t.a when matched then update set b = (select max(n.a) from tf((select max(z.a) from tf(t.b) z)) n);; select string_agg(concat(a, ':', b), ' ') from t", "1:3 2:5")]
    [DataRow("select a from t cross apply (select n.a x from tf((select max(s.a) from tf(b) s)) n) y", "1 / 2")]
    [DataRow("select a, (select max(n.value) from generate_series(1, (select max(s.a) from tf(b) s)) n) from t", "1,2 / 2,6")]
    [DataRow("select a from t where exists (select 1 from string_split((select max(cast(s.a as varchar(9))) from tf(b) s), ',') n where n.value = '2')", "1")]
    [DataRow("update t set b = 9 where exists (select 1 from string_split((select max(cast(s.a as varchar(9))) from tf(b) s), ',') n where n.value = '2'); select string_agg(concat(a, ':', b), ' ') from t", "1:9 2:5")]
    public void AFunctionsSubqueryArgument(string statement, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (a int primary key, b int); insert t values (1, 1), (2, 5)",
            "create function tf (@x int) returns table as return select @x + 1 a, @x b",
            "create function tm (@x int) returns @r table (a int, b int) as begin insert @r values (@x + 1, @x) return end");
        AreEqual(expected, Run(sim, statement));
    }
}
