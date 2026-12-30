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
}
