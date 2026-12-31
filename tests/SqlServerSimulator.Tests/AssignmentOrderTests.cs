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
