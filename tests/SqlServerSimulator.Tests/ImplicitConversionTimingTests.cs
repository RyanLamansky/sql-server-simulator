using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// When a string that converts to what it is compared or computed with
/// raises: once as the plan starts for a literal or a variable, so over no row
/// at all, and beside a NULL for any value. Every expectation probed
/// 2026-12-30 against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class ImplicitConversionTimingTests
{
    private static Simulation WithTables()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table g (i int, s varchar(9), d date, n int not null);
            insert g values (null, 'abc', null, 1);
            create table e (i int, s varchar(9), d date, n int not null);
            create table k (i int primary key, v int);
            create table c (i int not null primary key, st int not null check (st in (1, 2)), u int not null check (u > 0 and u < 10));
            insert c values (1, 1, 1);
            create table ek (i int primary key, v int);
            insert k values (1, null), (2, 5)
            """);
        return sim;
    }

    [TestMethod]
    [DataRow("select 1 from e where i = 'x'", 245)]
    [DataRow("select 1 from e where 'x' = i", 245)]
    [DataRow("select 1 from e where n = 1 or i = 'x'", 245)]
    [DataRow("select 1 from e where i between 1 and 'x'", 245)]
    [DataRow("select 1 from e where i not in (1, 'x')", 245)]
    [DataRow("select 1 from e where d = '20201301'", 241)]
    [DataRow("select 1 from g where i = '5000000000'", 248)]
    [DataRow("select count(*) from e where i = 'x'", 245)]
    [DataRow("select i + 'x' from e", 245)]
    [DataRow("select 1 from g left join e on e.i = 'x'", 245)]
    [DataRow("select 1 from e order by i + 'x'", 245)]
    [DataRow("declare @s varchar(9) = 'x'; select 1 from e where i = @s", 245)]
    [DataRow("update e set n = 2 where i = 'x'", 245)]
    [DataRow("delete e where i = 'x'", 245)]
    [DataRow("insert e (n) select 1 from g where i = 'x'", 245)]
    [DataRow("select 1 from ek where i = 'x'", 245)]
    [DataRow("select v + 'x' from k where i > 9", 245)]
    [DataRow("declare @x int; set @x = (select count(*) from e where i = 'x')", 245)]
    [DataRow("select 1 from g where not exists (select 1 from e where i = 'x')", 245)]
    public void AConstant_ConvertsAsThePlanStarts(string sql, int number)
        => _ = WithTables().AssertSqlError(sql, number);

    [TestMethod]
    [DataRow("select 1 from g where i = s", 245)]
    [DataRow("select case when i = s then 1 else 0 end from g", 245)]
    [DataRow("select case when i = 'x' then 1 else 0 end from g", 245)]
    [DataRow("select 1 from g where i in (1, s)", 245)]
    [DataRow("select i + s from g", 245)]
    [DataRow("select nullif(i, 'x') from g", 245)]
    [DataRow("declare @i int; select 1 where @i = 'x'", 245)]
    [DataRow("select nullif(s, i) from g", 245)]
    [DataRow("select case s when null then 1 when i then 2 end from g", 245)]
    [DataRow("select 1 from g where s in (null, i)", 245)]
    [DataRow("select 1 from g where null = 1 or i = 'x'", 245)]
    [DataRow("select 1 from g where n > 5 and n < 6 and i = 'x'", 245)]
    [DataRow("declare @a int = 1, @b int = 2; select 1 from g where n = @a and n = @b and i = 'x'", 245)]
    [DataRow("select 1 from g left join e on e.n = g.n and e.i = 'x'", 245)]
    [DataRow("declare @i int = 1; select 1 from g where @i = 1 or i = 'x'", 245)]
    [DataRow("select case when g.s = x.c then 1 end from g cross join (select cast(null as int) c) x", 245)]
    [DataRow("create table h (i int check (i = 'x'), s varchar(5)); insert h (s) values ('a')", 245)]
    public void AValue_ConvertsBesideANull(string sql, int number)
        => _ = WithTables().AssertSqlError(sql, number);

    [TestMethod]
    [DataRow("select count(*) from (select 1 a from g where i = 'x' and 1 = 0) q", 0)]
    [DataRow("select count(*) from (select top 0 1 a from g where i = 'x') q", 0)]
    [DataRow("select count(*) from (select case when i = 'x' then 1 else 0 end a from e) q", 0)]
    [DataRow("select count(*) from (select 1 a from ek where i = 1 and v = 'x') q", 0)]
    [DataRow("select count(*) from (select 1 a from k where i = 9 and v = 'x') q", 0)]
    [DataRow("if exists (select 1 from e where i = 'x') select 1 else select 2", 2)]
    [DataRow("if exists (select 1 from e where i = 1 / 0) select 1 else select 2", 2)]
    [DataRow("select case when exists (select 1 from e where i = 'x') then 1 else 0 end", 0)]
    [DataRow("select coalesce((select n from e where i = 'x'), 5)", 5)]
    [DataRow("select isnull(n, 'x') from g", 1)]
    [DataRow("select count(*) from g where i = ''", 0)]
    [DataRow("declare @s varchar(9); select count(*) from g where i = @s", 0)]
    [DataRow("select count(*) from g where s = 'x' or i = '5'", 0)]
    [DataRow("select count(*) from g where 1 = 1 or i = 'x'", 1)]
    [DataRow("select count(*) from g where i = 'x' or 1 = 1", 1)]
    [DataRow("select count(*) from g where i = 1 / 0 or 'a' is not null", 1)]
    [DataRow("select count(*) from g where (1 = 0 and i = 'x') or n = 1", 1)]
    [DataRow("select count(*) from g where n = 1 and not (1 = 0 and i = 1 / 0)", 1)]
    [DataRow("select count(*) from g a join g b on 1 = 1 or a.i = 'x'", 1)]
    [DataRow("select count(*) from g where n is null and i = 'x'", 0)]
    [DataRow("declare @x char(1) = 'x'; select count(*) from g where n = 1 and n = 2 and i = @x", 0)]
    [DataRow("declare @x char(1) = 'x'; select count(*) from g where n > 5 and n < 3 and i = @x", 0)]
    [DataRow("declare @x char(1) = 'x'; select count(*) from g where n between 5 and 3 and i = @x", 0)]
    [DataRow("declare @x char(1) = 'x'; select count(*) from g where n in (1, 2) and n = 3 and i = @x", 0)]
    [DataRow("declare @x char(1) = 'x'; select count(*) from g where n = 1 and n <> 1 and i = @x", 0)]
    [DataRow("declare @x char(1) = 'x'; select count(*) from c where st = 5 and u = @x", 0)]
    [DataRow("declare @x char(1) = 'x'; select count(*) from c where u >= 10 and st = @x", 0)]
    [DataRow("select count(*) from g where not exists (select 1 from ek where ek.i = g.n and ek.v = 'x')", 1)]
    [DataRow("select count(*) from g left join ek on ek.i = g.n and ek.v = 'x'", 1)]
    [DataRow("select case s when null then 1 when 'abc' then 2 end from g", 2)]
    [DataRow("select count(*) from g where nullif(s, null) = 'abc'", 1)]
    [DataRow("select count(*) from g where nullif(s, cast(null as int)) = 'abc'", 1)]
    [DataRow("select count(*) from g where s = (select null)", 0)]
    [DataRow("select count(*) from g where s between null and i", 0)]
    [DataRow("select count(*) from g where s in (null, 'abc')", 1)]
    [DataRow("select count(*) from g where s + iif(i > 0, 'x', null) = 'abcx' or n = 1", 1)]
    [DataRow("select count(*) from g where s + case when i > 0 then 'x' else null end = 'abcx' or n = 1", 1)]
    [DataRow("select count(*) from g where s + (null + null) is null", 1)]
    [DataRow("select count(*) from g cross join (select null c) x where g.s = x.c or n = 1", 1)]
    [DataRow("select count(*) from g join (select null c) x on g.s = x.c", 0)]
    [DataRow("select count(*) from g left join (select null c union all select null) x on g.s = x.c", 1)]
    public void WhatRealNeverConverts_RaisesNothing(string sql, int expected)
        => AreEqual(expected, WithTables().ExecuteScalar(sql));

    [TestMethod]
    [DataRow("'a' + null")]
    [DataRow("null + 'a'")]
    [DataRow("null + null + 'a'")]
    public void ABareNull_ConcatenatesAsAString(string expression)
        => AreEqual(DBNull.Value, new Simulation().ExecuteScalar($"select {expression}"));
}
