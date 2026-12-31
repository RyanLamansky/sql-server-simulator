using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A statement over a table the batch creates, in a branch never taken, is
/// never bound, whatever is wrong with it (probed 2026-12-31 against SQL Server
/// 2025).
/// </summary>
[TestClass]
public sealed class UntakenBranchBindTests
{
    [TestMethod]
    [DataRow("select x.m from #q t cross apply (select max(t.a) m from sys.objects o) x")]
    [DataRow("select a from #q order by a offset -1 rows")]
    [DataRow("select a from #q order by a offset 1 rows fetch next 0 rows only")]
    [DataRow("select a from #q order by 3")]
    [DataRow("select a from #q order by @i")]
    [DataRow("select a from #q order by 'x'")]
    [DataRow("select distinct a from #q order by b")]
    [DataRow("select sum(max(a)) from #q")]
    [DataRow("select sum((select 1)) from #q")]
    [DataRow("select a from #q group by 1")]
    [DataRow("select a from #q group by (select 1)")]
    [DataRow("select a from #q group by max(a)")]
    [DataRow("select ntile(0) over (order by a) from #q")]
    [DataRow("select a from #q where rank() over (order by a) = 1")]
    [DataRow("select lag(a, -1) over (order by a) from #q")]
    [DataRow("select string_agg(a, b) from #q")]
    [DataRow("select convert(int, a, 'x') from #q")]
    [DataRow("select a from #q for xml path('a b')")]
    [DataRow("select a from #q for json auto, root('')")]
    [DataRow("select a from #q tablesample (200 percent)")]
    [DataRow("select * from #q pivot (max(a) for b in ([1], [1])) p")]
    [DataRow("select * from #q unpivot (v for k in (a, a)) u")]
    [DataRow("select a from #q where a in (select a, b from #q)")]
    [DataRow("select grouping(a) from #q")]
    [DataRow("select grouping(b) from #q group by a")]
    [DataRow("select a, count(*) from #q group by rollup(a) having grouping(b) = 1")]
    [DataRow("select percentile_cont(2) within group (order by a) over () from #q")]
    [DataRow("select a from #q where contains(a, 'x')")]
    [DataRow("update #q set a = 1, a = 2")]
    [DataRow("update #q set a = max(b)")]
    [DataRow("update #q set a = 1 where max(b) = 1")]
    [DataRow("insert #q (a, a) values (1, 2)")]
    [DataRow("insert #q (a) values (1, 2)")]
    [DataRow("insert #q (a, b) values (1, 2), (3)")]
    [DataRow("delete top (-1) #q")]
    [DataRow("select a from #q where (select 1, 2) = 1")]
    [DataRow("select case when a = 1 then null else null end from #q")]
    [DataRow("select coalesce(null, null) from #q")]
    [DataRow("select nullif(null, a) from #q")]
    [DataRow("select x.* from #q")]
    [DataRow("with c as (select a, 1 from #q) select * from c")]
    [DataRow("with c (x, y) as (select a from #q) select * from c")]
    [DataRow("with c as (select a from #q union all select a from c) select * from c")]
    [DataRow("select * from (select a, a from #q) x")]
    [DataRow("select * from (select a, 1 from #q) x")]
    [DataRow("declare cur cursor for select a, max(b) from #q")]
    public void IsNeverBound(string statement) => AreEqual("ok", new Simulation().ExecuteScalar(
        $"declare @i int; create table #q (a int, b int); insert #q values (1, 2); if @i = 1 begin {statement} end else select 'ok'"));

    /// <summary>
    /// A batch with no semicolon after its <c>ALTER TABLE</c> or
    /// <c>CREATE INDEX</c> over its own #temp table is still read to its end
    /// before any of it runs, an untaken branch over other tables included.
    /// </summary>
    [TestMethod]
    [DataRow("if 1 = 0 select @nope", 137)]
    [DataRow("if 1 = 0 select top (-1) v from t", 127)]
    [DataRow("if 1 = 0 insert t (id, v) values (1)", 109)]
    [DataRow("if 1 = 0 select v from t where (v)", 4145)]
    [DataRow("if 1 = 0 select id from t group by id order by v", 8127)]
    [DataRow("declare @i int while @i < 0 begin select @nope end", 137)]
    [DataRow("insert t values (1, 1) if 1 = 0 insert t values (1)", 213)]
    public void IsBoundPastATemporaryTablesChange(string rest, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int, v int)");
        foreach (var change in new[] { "alter table #x add b int", "alter table #x add constraint df default 1 for a", "alter table #x drop column if exists c", "alter table #x alter column a bigint", "create index ix on #x (a)", "create unique clustered index ix on #x (a) with (fillfactor = 80)" })
        {
            foreach (var separator in new[] { " ", "; " })
            {
                var text = $"create table #x (a int){separator}{change}{separator}{rest} select 'after'";
                _ = sim.AssertSqlError(text, number);
                _ = sim.AssertSqlError($"exec sp_executesql N'{text.Replace("'", "''", StringComparison.Ordinal)}'", number);
            }
        }
        AreEqual(0, sim.ExecuteScalar("select count(*) from t"));
    }

    /// <summary>A word an <c>ALTER TABLE</c> or <c>CREATE INDEX</c> holds itself doesn't end it.</summary>
    [TestMethod]
    [DataRow("alter table #x add b int references t (id) on delete set null")]
    [DataRow("alter table #x add b int constraint fk foreign key references t (id) on update set default on delete cascade")]
    [DataRow("alter table #x alter column g add rowguidcol alter table #x alter column g drop rowguidcol")]
    [DataRow("alter table #x drop constraint if exists k, column if exists c")]
    [DataRow("alter table #x add b int default (case when 1 = 1 then 2 else 3 end)")]
    [DataRow("alter table #x add b date default getdate() with values")]
    [DataRow("alter table #x set (lock_escalation = disable)")]
    [DataRow("create index ix on #x (a) include (g) where a > 0 with (online = off, drop_existing = off)")]
    public void AChangeWithoutASemicolonRuns(string change)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key)");
        AreEqual("ok", sim.ExecuteScalar($"create table #x (a int, g uniqueidentifier) {change} if 1 = 1 begin {(change.StartsWith("create", StringComparison.Ordinal) ? "print 'x'" : "alter table #x add z int")} end select 'ok'"));
    }

    [TestMethod]
    [DataRow("select x.m from #q t cross apply (select max(t.a) m from sys.objects o) x", 4101)]
    [DataRow("select a from #q group by (select 1)", 144)]
    [DataRow("select nosuch from #q", 207)]
    public void IsBoundOnceTaken(string statement, int number) => _ = new Simulation().AssertSqlError(
        $"declare @i int = 1; create table #q (a int, b int); insert #q values (1, 2); if @i = 1 begin {statement} end else select 'ok'", number);
}
