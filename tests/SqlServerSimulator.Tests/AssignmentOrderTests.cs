using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// When a <c>SELECT</c> that assigns variables assigns them, against its
/// <c>ORDER BY</c>, <c>DISTINCT</c> and row limit: row by row after the sort,
/// or, once a term is computed, from the last row alone with what the
/// variables held at the start. Every expected value was read off SQL Server
/// 2025 on 2026-12-31, as <c>@@ROWCOUNT,@a,@s</c> with <c>~</c> for NULL.
/// </summary>
[TestClass]
public sealed class AssignmentOrderTests
{
    private const string Report = "; select concat(@@rowcount, ',', isnull(cast(@a as varchar(20)), '~'), ',', isnull(@s, '~'))";

    private static object? Run(string setup, string declare, string query)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(setup.Split("; go; "));
        return sim.ExecuteScalar(declare + query + Report);
    }

    [TestMethod]
    [DataRow("select @s = @s + s, @a = id from t order by 2", "10,10,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s, @a = id from t order by 2 desc", "10,1,JIHGFEDCBA")]
    [DataRow("select @s = @s + s, @a = id * 2 from t order by 2 desc", "10,2,JIHGFEDCBA")]
    [DataRow("select @s = @s + s, @a = -id from t order by 2", "10,-1,A")]
    [DataRow("select @s = @s + s, @a = -id from t order by -id", "10,-1,A")]
    [DataRow("select @s = @s + s from t order by -id", "10,~,A")]
    [DataRow("select @s = @s + s from t order by 1", "10,~,J")]
    [DataRow("select @s = @s + s from t order by @s + s", "10,~,J")]
    [DataRow("select @s = @s + s from t order by @s + s desc", "10,~,A")]
    [DataRow("select @s = @s + s from t order by len(@s) + id desc", "10,~,A")]
    [DataRow("select @s = @s + s from t order by s + 'x' desc", "10,~,A")]
    [DataRow("select @s = @s + s, @a = isnull(@a, 0) + 1 from t order by 1 desc", "10,1,A")]
    [DataRow("select @s = @s + s, @a = isnull(@a, 0) + 1 from t order by 2, id desc", "10,10,JIHGFEDCBA")]
    [DataRow("select @s = @s + s, @a = isnull(@a, 0) + id from t order by 2 desc", "10,1,A")]
    [DataRow("select top 3 @s = @s + s from t order by 1 desc", "3,~,H")]
    [DataRow("select top 3 @s = @s + s, @a = g from t order by 2, id", "3,1,EJC")]
    [DataRow("select top 3 @s = @s + s, @a = g + 0 from t order by 2, id", "3,1,EJC")]
    [DataRow("select @s = s from t order by 1 desc", "10,~,A")]
    [DataRow("select top 1 @s = s, @a = id from t order by g, 2 desc", "1,10,J")]
    [DataRow("select @s = @s + s from t order by case when @s = '' then id else -id end", "10,~,J")]
    [DataRow("select @a = count(*), @s = @s + max(s) from t group by g order by 1, g", "5,2,JHFIG")]
    [DataRow("select @a = g, @s = @s + max(s) from t group by g order by 1 desc", "5,0,GIFHJ")]
    [DataRow("select @a = g, @s = @s + max(s) from t group by g order by g desc", "5,0,GIFHJ")]
    [DataRow("select @a = row_number() over (order by g, id), @s = @s + s from t order by 1", "10,10,EJCHAFDIBG")]
    [DataRow("select @a = row_number() over (order by g, id), @s = @s + s from t order by 1 desc", "10,1,GBIDFAHCJE")]
    [DataRow("select @s = (@s + s) from t order by 1", "10,~,J")]
    [DataRow("select @s += s from t order by 1", "10,~,J")]
    [DataRow("select @s += s from t order by id desc", "10,~,JIHGFEDCBA")]
    [DataRow("select @s = concat(@s, s) from t order by 1 desc", "10,~,A")]
    [DataRow("select @s = coalesce(@s + ',', '') + s, @a = id from t order by 2 desc", "10,1,,J,I,H,G,F,E,D,C,B,A")]
    [DataRow("select @a = id from t order by 1 offset 2 rows fetch next 3 rows only", "3,5,")]
    [DataRow("select @a = id from t order by g, 1", "10,7,")]
    [DataRow("select @s = @s + s from t order by s collate Latin1_General_BIN2 desc", "10,~,A")]
    [DataRow("select @s = @s + s from t order by cast(id as varchar(9)) desc", "10,~,A")]
    [DataRow("select @s = @s + s from t order by row_number() over (order by g, id)", "10,~,EJCHAFDIBG")]
    [DataRow("select @s = @s + s from t order by row_number() over (order by g, id) + 0", "10,~,EJCHAFDIBG")]
    [DataRow("select @s = @s + s from t order by row_number() over (order by g, id) * -1", "10,~,E")]
    [DataRow("select @s = @s + max(s) from t group by g order by count(*), g", "5,~,JHFIG")]
    [DataRow("select @s = @s + max(s) from t group by g order by count(*) * -1, g", "5,~,G")]
    [DataRow("select @s = @s + max(s) from t group by g order by max(s)", "5,~,FGHIJ")]
    [DataRow("select @s = @s + max(s) from t group by g order by g + 1", "5,~,JHFIG")]
    [DataRow("select @s = @s + s from t order by g, -id", "10,~,B")]
    [DataRow("select @s = @s + s from t order by id + 1", "10,~,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s from t order by (id)", "10,~,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s from t order by (select 1)", "10,~,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s from t order by (select max(u.id) from t u where u.g = t.g), id", "10,~,AFBGCHDIEJ")]
    [DataRow("select @s = @s + s from t order by @@spid, id desc", "10,~,JIHGFEDCBA")]
    [DataRow("select @s = @s + x.s from (select id, s, -id n from t) x order by x.n", "10,~,A")]
    [DataRow("select @s = @s + x.s from (select top 9 id, s, -id n from t order by id) x order by x.n", "9,~,IHGFEDCBA")]
    [DataRow("select @s = @s + s from t order by abs(id - 5), id", "10,~,J")]
    [DataRow("select top 3 @s = @s + s from t order by -id", "3,~,JIH")]
    [DataRow("select @s = s from t order by -id", "10,~,A")]
    [DataRow("select @s = @s + s, @a = isnull(@a, 0) + id from t order by -id", "10,1,A")]
    [DataRow("select @s = @s + s from t where id < 0 order by -id", "0,~,")]
    [DataRow("select @s = @s + s from t order by g % 2, id", "10,~,I")]
    [DataRow("select @s = @s + s from t order by isnull(g, 0), id", "10,~,G")]
    [DataRow("select @s = @s + s from t order by nullif(g, 0), id", "10,~,G")]
    [DataRow("select @s = @s + ',' + s from t order by len(s), s", "10,~,,J")]
    [DataRow("select @s = @s + s from t order by upper(s)", "10,~,J")]
    public void OverATable(string query, string expected) => AreEqual(expected, Run(
        "create table t (id int primary key, g int, s varchar(5)); insert t select value, (value * 7) % 5, char(64 + value) from generate_series(1, 10)",
        "declare @a int, @b int, @s varchar(max) = ''; ", query));

    private const string TwoTables = "create table h (id int, g int, s varchar(5), f float, dt datetime, dc decimal(9,2)); insert h select value, (value * 7) % 10, char(64 + value), value, dateadd(hour, value * 5, '2020-01-01'), value from generate_series(1, 10); create table t (id int primary key, g int, s varchar(5), dt datetime); insert t select id, g, s, dt from h; create index ix on t (g)";

    [TestMethod]
    [DataRow("select @s = @s + s from h order by g + 1", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from h order by g + 1 desc", "10,~,GDAHEBIFCJ")]
    [DataRow("select @s = @s + s from h order by g + 0", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from h order by g - 1", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from h order by g * 2", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from h order by 2 * g", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from h order by g * -2", "10,~,J")]
    [DataRow("select @s = @s + s from h order by 10 - g", "10,~,J")]
    [DataRow("select @s = @s + s from h order by g * 1", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from h order by g / 1", "10,~,G")]
    [DataRow("select @s = @s + s from h order by g / 2, id", "10,~,G")]
    [DataRow("select @s = @s + s from h order by cast(g as bigint)", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from h order by cast(g as int)", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from h order by convert(date, dt), id", "10,~,J")]
    [DataRow("select @s = @s + s from h order by g + @one", "10,~,G")]
    [DataRow("select @s = @s + s from h order by f + 1", "10,~,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s from h order by dc + 1", "10,~,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s from h order by dt + 1", "10,~,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s from h order by +g", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from h order by - - g", "10,~,G")]
    [DataRow("select @s = @s + s from h order by g + 1, id * 2", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from t order by id * 2", "10,~,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s from t order by id - 1 desc", "10,~,JIHGFEDCBA")]
    [DataRow("select @s = @s + s from t order by 2 * id", "10,~,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s from t order by g + 1", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from t with (index(ix)) order by g + 1", "10,~,JCFIBEHADG")]
    [DataRow("select @s = @s + s from t order by cast(id as bigint)", "10,~,ABCDEFGHIJ")]
    [DataRow("select @s = @s + s from t order by convert(date, dt)", "10,~,J")]
    [DataRow("select @s = @s + s from t order by id / 2", "10,~,J")]
    [DataRow("select @s = @s + s from t order by -id offset 0 rows", "10,~,JIHGFEDCBA")]
    [DataRow("select @s = @s + s from t order by -id offset 0 rows fetch next 3 rows only", "3,~,JIH")]
    [DataRow("select top 100 percent @s = @s + s from t order by -id", "10,~,A")]
    [DataRow("select top 50 percent @s = @s + s from t order by -id", "5,~,JIHGF")]
    [DataRow("select top 3 with ties @s = @s + s from t order by -id", "3,~,JIH")]
    [DataRow("select top (@n) @s = @s + s from t order by -id", "3,~,JIH")]
    [DataRow("select top 2000000000 @s = @s + s from t order by -id", "10,~,JIHGFEDCBA")]
    [DataRow("select top 3 @s = @s + s, @a = -id from t order by 2", "3,-8,JIH")]
    [DataRow("select top 3 @s = @s + s, @a = isnull(@a, 0) - id from t order by 2", "3,-8,JIH")]
    [DataRow("select top 3 @s = @s + s, @a = isnull(@a, 0) - id from t order by isnull(@a, 0) - id", "3,-8,JIH")]
    [DataRow("select top 3 @a = isnull(@a, 0) - id, @s = @s + s from t order by 2", "3,-6,C")]
    [DataRow("select @s = @s + s from t order by 1 offset 0 rows fetch next 3 rows only", "3,~,C")]
    [DataRow("select top 101 @s = @s + s from t order by -id", "10,~,JIHGFEDCBA")]
    [DataRow("select top 3 @s = @s + s from h order by upper(s)", "3,~,ABC")]
    public void TermsAndLimits(string query, string expected) => AreEqual(expected, Run(TwoTables, "declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; ", query));

    [TestMethod]
    [DataRow("select @s = @s + s from v order by n", "10,~,A")]
    [DataRow("select @s = @s + s from v order by id desc", "10,~,JIHGFEDCBA")]
    [DataRow("select @s = @s + s from vt order by n", "5,~,EDCBA")]
    [DataRow("select @s = @s + s from vd order by n", "10,~,JIHGFEDCBA")]
    [DataRow("select @s = @s + s from (select upper(s) u, s from t) x order by u", "10,~,J")]
    [DataRow("with c as (select -id n, s from t) select @s = @s + s from c order by n", "10,~,A")]
    [DataRow("select @s = @s + a.s from t a join v b on b.id = a.id order by b.n", "10,~,JIHGFEDCBA")]
    [DataRow("select @s = @s + s from (select -id n, s from t union all select 1, 'z') x order by n", "11,~,JIHGFEDCBAz")]
    [DataRow("select @s = @s + s from (select row_number() over (order by id desc) n, s from t) x order by n", "10,~,JIHGFEDCBA")]
    [DataRow("select @s = @s + s from vg order by n", "10,~,J")]
    [DataRow("select @s = @s + s from vv order by n", "10,~,A")]
    public void ThroughABody(string query, string expected) => AreEqual(expected, Run(
        TwoTables + "; go; create view v as select -id n, s, id from t; go; create view vt as select top 5 -id n, s, id from t order by id; go; create view vd as select distinct -id n, s from t; go; create view vg as select -g n, max(s) s from t group by g; go; create view vv as select n, s from v",
        "declare @a int, @s varchar(max) = ''; ", query));

    /// <summary>Reports <c>@n,@m,@k,@s</c>.</summary>
    [TestMethod]
    [DataRow("select @n = @n * 10 + row_number() over (order by id) from t order by s", "4,~,~,")]
    [DataRow("select @s = @s + s, @n = row_number() over (order by id) from t order by s", "4,~,~,abcd")]
    [DataRow("select @s = @s + s, @n = row_number() over (order by s) from t order by s", "4,~,~,abcd")]
    [DataRow("select @s = @s + s, @n = row_number() over (order by s) from t order by id", "4,~,~,cabd")]
    [DataRow("select @s = @s + s, @n = row_number() over (order by id) from t order by id", "4,~,~,cabd")]
    [DataRow("select @s = @s + s, @n = row_number() over (order by id) from t order by id desc", "1,~,~,dbac")]
    [DataRow("select @s = @s + s, @n = count(*) over () from t order by s", "4,~,~,abcd")]
    [DataRow("select @s = @s + s, @n = sum(v) over (partition by g) from t order by s", "50,~,~,abcd")]
    [DataRow("select @s = @s + s, @n = sum(v) over (partition by g) from t order by g, s", "50,~,~,bcad")]
    [DataRow("select @s = @s + s, @n = sum(v) over (partition by g) from t", "50,~,~,cbda")]
    [DataRow("select @s = @s + s, @n = row_number() over (order by s) from t", "4,~,~,abcd")]
    [DataRow("select @s = @s + s from t order by row_number() over (order by s)", "0,~,~,abcd")]
    [DataRow("select @s = @s + s from t order by row_number() over (order by s) desc", "0,~,~,dcba")]
    [DataRow("select @s = @s + s from t order by sum(v) over (partition by g), s", "0,~,~,abcd")]
    [DataRow("select @s = @s + s, @n = row_number() over (order by id) from t where id > 0 order by s", "4,~,~,abcd")]
    [DataRow("select @n = @n * 10 + row_number() over (order by id) from t where id > 0 order by s", "4,~,~,")]
    [DataRow("select @s = @s + s, @n = row_number() over (order by id) from t order by 2 desc", "1,~,~,dbac")]
    [DataRow("select top 3 @s = @s + s, @n = row_number() over (order by id) from t order by s", "1,~,~,abc")]
    [DataRow("select @s = @s + cast(row_number() over (order by id) as varchar(9)) from t order by s", "0,~,~,2314")]
    [DataRow("select @s = @s + s from t order by id, -v", "0,~,~,cabd")]
    [DataRow("select @s = @s + s from t order by u, -v", "0,~,~,dbac")]
    [DataRow("select @s = @s + s from t order by g, id, -v", "0,~,~,cbad")]
    [DataRow("select @s = @s + s from t order by g, -v", "0,~,~,a")]
    [DataRow("select @s = @s + s from t order by g, -v, id", "0,~,~,a")]
    [DataRow("select @s = @s + s from t order by u desc, len(s)", "0,~,~,cabd")]
    [DataRow("select @s = @s + s from t order by -v, id", "0,~,~,a")]
    [DataRow("select @s = @s + max(s) from t group by g order by g, -max(v)", "0,~,~,cd")]
    [DataRow("select @s = @s + s from (select id i, s, v from t) x order by i, -v", "0,~,~,cabd")]
    [DataRow("select @s = @s + s from t order by 1, id", "0,~,~,d")]
    [DataRow("select @n = id, @s = @s + s from t order by 1, -v", "4,~,~,cabd")]
    [DataRow("select @n = id, @m = @n from t order by -id", "1,1,~,")]
    [DataRow("select @m = @n, @n = id from t order by -id", "1,2,~,")]
    [DataRow("select @m = @n + 1, @n = id from t order by -id", "1,1,~,")]
    [DataRow("select @n = id, @m = @n + 1 from t order by -id", "1,1,~,")]
    [DataRow("select @m = @k, @k = @n, @n = id from t order by -id", "1,3,2,")]
    [DataRow("select @n = id, @m = (@n) from t order by -id", "1,1,~,")]
    [DataRow("select @n = id, @m = isnull(@n, 5) from t order by -id", "1,0,~,")]
    [DataRow("select @n = id, @m = cast(@n as bigint) from t order by -id", "1,0,~,")]
    [DataRow("select @n = id, @s = @n from t order by -id", "1,~,~,0")]
    [DataRow("select @n = v, @m = @n from t order by id", "40,40,~,")]
    [DataRow("select @m = @n, @n = v from t order by id", "40,20,~,")]
    [DataRow("select distinct @m = @n, @n = g from t", "2,1,~,")]
    [DataRow("select @n = id, @m = @n from t where id < 0 order by -id", "0,~,~,")]
    [DataRow("select @n = id, @m = 5 from t order by -id", "1,5,~,")]
    [DataRow("select @n = id, @m = @@rowcount from t order by -id", "1,1,~,")]
    public void WindowsKeysAndCopies(string query, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int, s varchar(10), g int, u int not null unique, w int); insert t values (1, 30, 'c', 1, 9, 1), (2, 10, 'a', 2, 8, 2), (3, 20, 'b', 1, 7, 1), (4, 40, 'd', 2, 6, 1)");
        AreEqual(expected, sim.ExecuteScalar($"declare @n int = 0, @m int, @k int, @s varchar(max) = ''; {query}; select concat(isnull(cast(@n as varchar(20)), '~'), ',', isnull(cast(@m as varchar(20)), '~'), ',', isnull(cast(@k as varchar(20)), '~'), ',', @s)"));
    }

    /// <summary>Reports <c>@n,@m,@s,@v</c>.</summary>
    [TestMethod]
    [DataRow("select @s += s, @n += id, @m = @n from t order by id * -1", "1,1,a,")]
    [DataRow("select @s += s, @n += id from t order by id * -1", "1,0,a,")]
    [DataRow("select @n += id, @m = @n from t order by id * -1", "1,1,,")]
    [DataRow("select @s += s, @m = @n from t order by id * -1", "0,0,a,")]
    [DataRow("select @s += s from t order by id * -1", "0,0,a,")]
    [DataRow("select @s = concat(@s, s, ';') from t where id > 2 order by -id", "0,0,cc;,")]
    [DataRow("select @s = concat(@s, s) from t where id > 2 order by -id", "0,0,cc,")]
    [DataRow("select @s = @s + s + ';' from t where id > 2 order by -id", "0,0,dddd;ggg;eeeee;ffffff;cc;,")]
    [DataRow("select @s = @s + s from vw where id > 2 order by -id", "0,0,ddddgggeeeeeffffffcc,")]
    [DataRow("select @v = concat(@v, s, ';') from t where id > 2 order by -id", "0,0,,dddd;ggg;eeeee;ffffff;cc;")]
    [DataRow("select @s = isnull(@s, '') + s from t where id > 2 order by -id", "0,0,ddddgggeeeeeffffffcc,")]
    [DataRow("select @s = @s + max(s) from t group by g order by max(id)", "0,0,ffffffgggeeeee,")]
    [DataRow("select @n = @n * 10 + id from t order by s", "1237546,0,,")]
    [DataRow("select @n = @n + count(*) over () from t order by s", "49,0,,")]
    [DataRow("select @n = @n * 10 + row_number() over (order by id) from t", "1234567,0,,")]
    [DataRow("select @n = @n * 10 + id, @m = (select 5) from t order by -id", "1,5,,")]
    public void FiltersGroupsAndSubqueries(string query, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t(id int primary key, v int, s varchar(10), g int); insert t values(3,30,'cc',1),(1,70,'a',2),(5,10,'eeeee',1),(2,50,'bbbbbbb',2),(7,NULL,'dddd',1),(4,20,'ffffff',NULL),(6,60,'ggg',2)",
            "create view vw as select id, v, s, g, v * 2 as dbl, id + 1 as nx from t",
            "create table u(g int primary key, w int); insert u values(1,100),(2,200)");
        AreEqual(expected, sim.ExecuteScalar($"declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; {query}; select concat(@n, ',', @m, ',', @s, ',', @v)"));
    }

    /// <summary>
    /// Whether every row's value is joined or added up, by where the rows come
    /// from (a heap, or a table with a key, an index or both), what filters
    /// them, what sorts them and whether the variable is wider than its column.
    /// </summary>
    [TestMethod]
    [DataRow("hp", "order by s", false, true)]
    [DataRow("hp", "order by s", true, true)]
    [DataRow("hp", "order by -id", false, false)]
    [DataRow("hp", "order by -id", true, false)]
    [DataRow("hp", "where v > 0 order by s", false, true)]
    [DataRow("hp", "where v > 0 order by s", true, true)]
    [DataRow("hp", "where v > 0 order by -id", false, false)]
    [DataRow("hp", "where v > 0 order by -id", true, true)]
    [DataRow("hp", "where 1 = 1 order by s", false, true)]
    [DataRow("hp", "where 1 = 1 order by s", true, true)]
    [DataRow("hp", "where 1 = 1 order by -id", false, false)]
    [DataRow("hp", "where 1 = 1 order by -id", true, false)]
    [DataRow("hp", "where v = v order by s", false, true)]
    [DataRow("hp", "where v = v order by s", true, true)]
    [DataRow("hp", "where v = v order by -id", false, false)]
    [DataRow("hp", "where v = v order by -id", true, true)]
    [DataRow("hp", "where g = 1 order by s", false, true)]
    [DataRow("hp", "where g = 1 order by s", true, true)]
    [DataRow("hp", "where g = 1 order by -id", false, false)]
    [DataRow("hp", "where g = 1 order by -id", true, true)]
    [DataRow("pk", "order by s", false, true)]
    [DataRow("pk", "order by s", true, true)]
    [DataRow("pk", "order by -id", false, false)]
    [DataRow("pk", "order by -id", true, false)]
    [DataRow("pk", "where v > 0 order by s", false, false)]
    [DataRow("pk", "where v > 0 order by s", true, true)]
    [DataRow("pk", "where v > 0 order by -id", false, false)]
    [DataRow("pk", "where v > 0 order by -id", true, true)]
    [DataRow("pk", "where 1 = 1 order by s", false, true)]
    [DataRow("pk", "where 1 = 1 order by s", true, true)]
    [DataRow("pk", "where 1 = 1 order by -id", false, false)]
    [DataRow("pk", "where 1 = 1 order by -id", true, false)]
    [DataRow("pk", "where v = v order by s", false, false)]
    [DataRow("pk", "where v = v order by s", true, true)]
    [DataRow("pk", "where v = v order by -id", false, false)]
    [DataRow("pk", "where v = v order by -id", true, true)]
    [DataRow("pk", "where g = 1 order by s", false, false)]
    [DataRow("pk", "where g = 1 order by s", true, true)]
    [DataRow("pk", "where g = 1 order by -id", false, false)]
    [DataRow("pk", "where g = 1 order by -id", true, true)]
    [DataRow("hi", "order by s", false, true)]
    [DataRow("hi", "order by s", true, true)]
    [DataRow("hi", "order by -id", false, false)]
    [DataRow("hi", "order by -id", true, false)]
    [DataRow("hi", "where v > 0 order by s", false, false)]
    [DataRow("hi", "where v > 0 order by s", true, true)]
    [DataRow("hi", "where v > 0 order by -id", false, false)]
    [DataRow("hi", "where v > 0 order by -id", true, true)]
    [DataRow("hi", "where 1 = 1 order by s", false, true)]
    [DataRow("hi", "where 1 = 1 order by s", true, true)]
    [DataRow("hi", "where 1 = 1 order by -id", false, false)]
    [DataRow("hi", "where 1 = 1 order by -id", true, false)]
    [DataRow("hi", "where v = v order by s", false, false)]
    [DataRow("hi", "where v = v order by s", true, true)]
    [DataRow("hi", "where v = v order by -id", false, false)]
    [DataRow("hi", "where v = v order by -id", true, true)]
    [DataRow("hi", "where g = 1 order by s", false, false)]
    [DataRow("hi", "where g = 1 order by s", true, true)]
    [DataRow("hi", "where g = 1 order by -id", false, false)]
    [DataRow("hi", "where g = 1 order by -id", true, true)]
    [DataRow("pi", "order by s", false, true)]
    [DataRow("pi", "order by s", true, true)]
    [DataRow("pi", "order by -id", false, false)]
    [DataRow("pi", "order by -id", true, false)]
    [DataRow("pi", "where v > 0 order by s", false, false)]
    [DataRow("pi", "where v > 0 order by s", true, true)]
    [DataRow("pi", "where v > 0 order by -id", false, false)]
    [DataRow("pi", "where v > 0 order by -id", true, true)]
    [DataRow("pi", "where 1 = 1 order by s", false, true)]
    [DataRow("pi", "where 1 = 1 order by s", true, true)]
    [DataRow("pi", "where 1 = 1 order by -id", false, false)]
    [DataRow("pi", "where 1 = 1 order by -id", true, false)]
    [DataRow("pi", "where v = v order by s", false, false)]
    [DataRow("pi", "where v = v order by s", true, true)]
    [DataRow("pi", "where v = v order by -id", false, false)]
    [DataRow("pi", "where v = v order by -id", true, true)]
    [DataRow("pi", "where g = 1 order by s", false, false)]
    [DataRow("pi", "where g = 1 order by s", true, true)]
    [DataRow("pi", "where g = 1 order by -id", false, false)]
    [DataRow("pi", "where g = 1 order by -id", true, true)]
    [DataRow("pc", "order by s", false, true)]
    [DataRow("pc", "order by s", true, true)]
    [DataRow("pc", "order by -id", false, false)]
    [DataRow("pc", "order by -id", true, false)]
    [DataRow("pc", "where v > 0 order by s", false, false)]
    [DataRow("pc", "where v > 0 order by s", true, true)]
    [DataRow("pc", "where v > 0 order by -id", false, false)]
    [DataRow("pc", "where v > 0 order by -id", true, true)]
    [DataRow("pc", "where 1 = 1 order by s", false, true)]
    [DataRow("pc", "where 1 = 1 order by s", true, true)]
    [DataRow("pc", "where 1 = 1 order by -id", false, false)]
    [DataRow("pc", "where 1 = 1 order by -id", true, false)]
    [DataRow("pc", "where v = v order by s", false, false)]
    [DataRow("pc", "where v = v order by s", true, true)]
    [DataRow("pc", "where v = v order by -id", false, false)]
    [DataRow("pc", "where v = v order by -id", true, true)]
    [DataRow("pc", "where g = 1 order by s", false, false)]
    [DataRow("pc", "where g = 1 order by s", true, true)]
    [DataRow("pc", "where g = 1 order by -id", false, false)]
    [DataRow("pc", "where g = 1 order by -id", true, true)]
    [DataRow("hn", "order by s", false, true)]
    [DataRow("hn", "order by s", true, true)]
    [DataRow("hn", "order by -id", false, false)]
    [DataRow("hn", "order by -id", true, false)]
    [DataRow("hn", "where v > 0 order by s", false, false)]
    [DataRow("hn", "where v > 0 order by s", true, true)]
    [DataRow("hn", "where v > 0 order by -id", false, false)]
    [DataRow("hn", "where v > 0 order by -id", true, true)]
    [DataRow("hn", "where 1 = 1 order by s", false, true)]
    [DataRow("hn", "where 1 = 1 order by s", true, true)]
    [DataRow("hn", "where 1 = 1 order by -id", false, false)]
    [DataRow("hn", "where 1 = 1 order by -id", true, false)]
    [DataRow("hn", "where v = v order by s", false, false)]
    [DataRow("hn", "where v = v order by s", true, true)]
    [DataRow("hn", "where v = v order by -id", false, false)]
    [DataRow("hn", "where v = v order by -id", true, true)]
    [DataRow("hn", "where g = 1 order by s", false, false)]
    [DataRow("hn", "where g = 1 order by s", true, true)]
    [DataRow("hn", "where g = 1 order by -id", false, false)]
    [DataRow("hn", "where g = 1 order by -id", true, true)]
    [DataRow("vp", "order by s", false, true)]
    [DataRow("vp", "order by s", true, true)]
    [DataRow("vp", "order by -id", false, false)]
    [DataRow("vp", "order by -id", true, false)]
    [DataRow("vp", "where v > 0 order by s", false, false)]
    [DataRow("vp", "where v > 0 order by s", true, true)]
    [DataRow("vp", "where v > 0 order by -id", false, false)]
    [DataRow("vp", "where v > 0 order by -id", true, true)]
    [DataRow("vp", "where 1 = 1 order by s", false, true)]
    [DataRow("vp", "where 1 = 1 order by s", true, true)]
    [DataRow("vp", "where 1 = 1 order by -id", false, false)]
    [DataRow("vp", "where 1 = 1 order by -id", true, false)]
    [DataRow("vp", "where v = v order by s", false, false)]
    [DataRow("vp", "where v = v order by s", true, true)]
    [DataRow("vp", "where v = v order by -id", false, false)]
    [DataRow("vp", "where v = v order by -id", true, true)]
    [DataRow("vp", "where g = 1 order by s", false, false)]
    [DataRow("vp", "where g = 1 order by s", true, true)]
    [DataRow("vp", "where g = 1 order by -id", false, false)]
    [DataRow("vp", "where g = 1 order by -id", true, true)]
    [DataRow("vw", "order by s", false, false)]
    [DataRow("vw", "order by s", true, true)]
    [DataRow("vw", "order by -id", false, false)]
    [DataRow("vw", "order by -id", true, true)]
    [DataRow("vw", "where v > 0 order by s", false, false)]
    [DataRow("vw", "where v > 0 order by s", true, true)]
    [DataRow("vw", "where v > 0 order by -id", false, false)]
    [DataRow("vw", "where v > 0 order by -id", true, true)]
    [DataRow("vw", "where 1 = 1 order by s", false, false)]
    [DataRow("vw", "where 1 = 1 order by s", true, true)]
    [DataRow("vw", "where 1 = 1 order by -id", false, false)]
    [DataRow("vw", "where 1 = 1 order by -id", true, true)]
    [DataRow("vw", "where v = v order by s", false, false)]
    [DataRow("vw", "where v = v order by s", true, true)]
    [DataRow("vw", "where v = v order by -id", false, false)]
    [DataRow("vw", "where v = v order by -id", true, true)]
    [DataRow("vw", "where g = 1 order by s", false, false)]
    [DataRow("vw", "where g = 1 order by s", true, true)]
    [DataRow("vw", "where g = 1 order by -id", false, false)]
    [DataRow("vw", "where g = 1 order by -id", true, true)]
    public void FilterSourceAndSort(string source, string rest, bool wide, bool everyRow)
    {
        const string Rows = "select value, value, char(96 + (value * 3) % 7), value % 3, 'q' from generate_series(1, 7)";
        var sim = new Simulation();
        sim.ExecuteBatches(
            $"create table hp (id int, v int, s varchar(10), g int, z varchar(10)); insert hp {Rows}",
            $"create table pk (id int primary key, v int, s varchar(10), g int, z varchar(10)); insert pk {Rows}",
            $"create table hi (id int, v int, s varchar(10), g int, z varchar(10), index ix (g)); insert hi {Rows}",
            $"create table pi (id int primary key, v int, s varchar(10), g int, z varchar(10), index ix (g)); insert pi {Rows}",
            $"create table pc (id int primary key, v int, s varchar(10), g int, z varchar(10), index ix (g) include (v, s, z)); insert pc {Rows}",
            $"create table hn (id int primary key nonclustered, v int, s varchar(10), g int, z varchar(10)); insert hn {Rows}",
            "create view vp as select * from pk", "create view vw as select * from pk where v > 0");
        AreEqual(everyRow, sim.ExecuteScalar(wide
            ? $"declare @s varchar(50) = ''; select @s = @s + z from {source} {rest}; select cast(iif(len(@s) > 1, 1, 0) as bit)"
            : $"declare @n int = 0; select @n = @n * 3 + v from {source} {rest}; select cast(iif(@n > 7, 1, 0) as bit)"));
    }

    /// <summary>Which numbers are wider than the column they add, the column converted to the type of the sum.</summary>
    [TestMethod]
    [DataRow("int", "@n + v", false)]
    [DataRow("int", "@n + x", false)]
    [DataRow("int", "@n + t1", false)]
    [DataRow("int", "@n + b", false)]
    [DataRow("int", "@n + f", false)]
    [DataRow("int", "@n + m", false)]
    [DataRow("int", "@n + dc", false)]
    [DataRow("bigint", "@n + v", false)]
    [DataRow("bigint", "@n + x", true)]
    [DataRow("bigint", "@n + t1", false)]
    [DataRow("bigint", "@n + b", false)]
    [DataRow("bigint", "@n + f", false)]
    [DataRow("bigint", "@n + m", false)]
    [DataRow("bigint", "@n + dc", false)]
    [DataRow("decimal(9,2)", "@n + v", false)]
    [DataRow("decimal(9,2)", "@n + x", false)]
    [DataRow("decimal(9,2)", "@n + t1", false)]
    [DataRow("decimal(9,2)", "@n + b", false)]
    [DataRow("decimal(9,2)", "@n + f", false)]
    [DataRow("decimal(9,2)", "@n + m", false)]
    [DataRow("decimal(9,2)", "@n + dc", false)]
    [DataRow("decimal(18,2)", "@n + v", false)]
    [DataRow("decimal(18,2)", "@n + x", true)]
    [DataRow("decimal(18,2)", "@n + t1", true)]
    [DataRow("decimal(18,2)", "@n + b", false)]
    [DataRow("decimal(18,2)", "@n + f", true)]
    [DataRow("decimal(18,2)", "@n + m", false)]
    [DataRow("decimal(18,2)", "@n + dc", false)]
    [DataRow("decimal(19,2)", "@n + v", false)]
    [DataRow("decimal(19,2)", "@n + x", true)]
    [DataRow("decimal(19,2)", "@n + t1", true)]
    [DataRow("decimal(19,2)", "@n + b", false)]
    [DataRow("decimal(19,2)", "@n + f", true)]
    [DataRow("decimal(19,2)", "@n + m", false)]
    [DataRow("decimal(19,2)", "@n + dc", false)]
    [DataRow("decimal(28,2)", "@n + v", true)]
    [DataRow("decimal(28,2)", "@n + x", true)]
    [DataRow("decimal(28,2)", "@n + t1", true)]
    [DataRow("decimal(28,2)", "@n + b", true)]
    [DataRow("decimal(28,2)", "@n + f", true)]
    [DataRow("decimal(28,2)", "@n + m", true)]
    [DataRow("decimal(28,2)", "@n + dc", true)]
    [DataRow("money", "@n + v", false)]
    [DataRow("money", "@n + x", true)]
    [DataRow("money", "@n + t1", false)]
    [DataRow("money", "@n + b", false)]
    [DataRow("money", "@n + f", false)]
    [DataRow("money", "@n + m", false)]
    [DataRow("money", "@n + dc", false)]
    [DataRow("float", "@n + v", false)]
    [DataRow("float", "@n + x", false)]
    [DataRow("float", "@n + t1", false)]
    [DataRow("float", "@n + b", false)]
    [DataRow("float", "@n + f", false)]
    [DataRow("float", "@n + m", false)]
    [DataRow("float", "@n + dc", false)]
    [DataRow("real", "@n + v", false)]
    [DataRow("real", "@n + x", false)]
    [DataRow("real", "@n + t1", false)]
    [DataRow("real", "@n + b", false)]
    [DataRow("real", "@n + f", false)]
    [DataRow("real", "@n + m", false)]
    [DataRow("real", "@n + dc", false)]
    [DataRow("smallint", "@n + v", false)]
    [DataRow("smallint", "@n + x", false)]
    [DataRow("smallint", "@n + t1", false)]
    [DataRow("smallint", "@n + b", false)]
    [DataRow("smallint", "@n + f", false)]
    [DataRow("smallint", "@n + m", false)]
    [DataRow("smallint", "@n + dc", false)]
    [DataRow("bigint", "iif(v > 1, @n + v, @n)", true)]
    [DataRow("bigint", "isnull(@n, 0) + v", false)]
    [DataRow("bigint", "@n * 1 + x * 2", false)]
    [DataRow("int", "@n + 1", true)]
    public void ANumbersWidth(string type, string value, bool everyRow)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int, x decimal(9,2), t1 tinyint, b bigint, f float, r real, m money, dc decimal(19,2)); insert t select value, 4 - value, 4 - value, 4 - value, 4 - value, 4 - value, 4 - value, 4 - value, 4 - value from generate_series(1, 3)");
        var last = value.Replace("@n", "0", StringComparison.Ordinal);
        AreEqual(everyRow, sim.ExecuteScalar($"declare @n {type} = 0, @z {type}; select @n = {value} from t where id > 0 order by id * -1; select @z = {last} from t where id = 1; select cast(iif(@n = @z, 0, 1) as bit)"));
    }

    /// <summary>With a filter, how wide the variable is against the column decides.</summary>
    [TestMethod]
    [DataRow("varchar(11)", "s", 1)]
    [DataRow("varchar(12)", "s", 3)]
    [DataRow("varchar(3)", "s2", 1)]
    [DataRow("varchar(4)", "s2", 3)]
    [DataRow("varchar(50)", "s50", 1)]
    [DataRow("varchar(60)", "s50", 3)]
    [DataRow("varchar(4)", "rtrim(c)", 1)]
    [DataRow("varchar(6)", "rtrim(c)", 3)]
    [DataRow("nvarchar(20)", "s", 3)]
    [DataRow("varchar(500)", "replace(s, 'x', 'y')", 1)]
    [DataRow("varchar(500)", "lower(s)", 3)]
    [DataRow("varchar(max)", "s", 3)]
    [DataRow("varchar(max)", "m", 1)]
    public void WithAFilterTheWidthDecides(string type, string value, int length)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, s varchar(10), s2 varchar(2), s50 varchar(50), c char(4), m varchar(max)); insert t values (1, 'c', 'c', 'c', 'c', 'c'), (2, 'a', 'a', 'a', 'a', 'a'), (3, 'b', 'b', 'b', 'b', 'b')");
        AreEqual(length, sim.ExecuteScalar($"declare @s {type} = ''; select @s = @s + {value} from t where id > 0 order by -id; select cast(len(@s) as int)"));
        AreEqual("c", sim.ExecuteScalar($"declare @s {type} = ''; select @s = @s + {value} from t order by -id; select @s"));
    }

    [TestMethod]
    [DataRow("select distinct @a = g from t", 4)]
    [DataRow("select distinct @a = g from t order by g desc", 0)]
    [DataRow("select distinct @a = g from t order by 1 desc", 0)]
    [DataRow("select distinct @a = isnull(@a, 0) + g from t", 4)]
    [DataRow("select distinct @a += g from t", null)]
    [DataRow("select distinct top 2 @a = g from t order by g", 1)]
    [DataRow("select distinct @a = g + 1 from t order by g + 1", 5)]
    [DataRow("select distinct top 1 @a = id from t order by id", 1)]
    [DataRow("select distinct @a = isnull(@a, 0) + id from t", 200)]
    [DataRow("select distinct @a = g from t where id < 0", null)]
    [DataRow("select distinct @a = g from t order by g offset 1 rows fetch next 2 rows only", 2)]
    public void Distinct(string query, int? expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, g int); insert t select value, value % 5 from generate_series(1, 200)");
        AreEqual(expected ?? (object)DBNull.Value, sim.ExecuteScalar($"declare @a int; {query}; select @a"));
    }

    /// <summary>The running total an <c>UPDATE</c> adds up in a variable follows the clustered key, a <c>FROM</c> clause or none.</summary>
    [TestMethod]
    [DataRow("update t set @r = tot = @r + amt")]
    [DataRow("update t set @r = tot = @r + amt from t")]
    [DataRow("update t set @r = tot = @r + amt from t with (index(1), tablockx) option (maxdop 1)")]
    [DataRow("update x set @r = x.tot = @r + x.amt from t x")]
    [DataRow("update x set @r = @r + amt, tot = @r from t x")]
    [DataRow("set transaction isolation level snapshot; begin tran; update x set @r = tot = @r + amt from t x; commit")]
    public void ARunningTotalFollowsTheClusteredKey(string update)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "alter database simulated set allow_snapshot_isolation on",
            "create table t (id int, acc int, amt int, tot int, primary key clustered (acc, id)); insert t (id, acc, amt) select value, value % 3, value * 10 from generate_series(6, 1, -1); create index ix on t (id)");
        AreEqual("0-3:30 0-6:90 1-1:100 1-4:140 2-2:160 2-5:210", sim.ExecuteScalar(
            $"declare @r int = 0; {update}; select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t"));
    }

    /// <summary>Only the rows a <c>TOP</c> updates add to a variable.</summary>
    [TestMethod]
    [DataRow("update top (2) t set @r += a", 140)]
    [DataRow("update top (2) t set @r = b = @r + a from t", 140)]
    [DataRow("update top (2) x set @r += x.a from t x join t y on y.id = x.id", 140)]
    [DataRow("update top (2) t set @r += a where id > 1", 89)]
    [DataRow("set rowcount 2; update t set @r += a from t", 140)]
    public void ALimitedUpdateAddsUpWhatItWrites(string update, int expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, a int, b int); insert t (id, a) values (1, 70), (2, 70), (3, 19), (4, 5)");
        AreEqual(expected, sim.ExecuteScalar($"declare @r int = 0; {update}; select @r"));
    }

    /// <summary>A plan kept for the text settles the same way each time it runs, whichever session runs it.</summary>
    [TestMethod]
    public void ACachedPlanSettlesTheSame()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, s varchar(5)); insert t values (1, 'a'), (2, 'b'), (3, 'c')");
        for (var i = 0; i < 3; i++)
        {
            AreEqual("a", sim.ExecuteScalar("declare @s varchar(max) = ''; select @s = @s + s from t order by -id; select @s"));
            AreEqual("cba", sim.ExecuteScalar("declare @s varchar(max) = ''; select @s = @s + s from t order by id desc; select @s"));
        }
    }
}
