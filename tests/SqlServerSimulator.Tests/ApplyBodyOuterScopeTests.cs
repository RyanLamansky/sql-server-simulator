using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A subquery nested inside a FROM-less query body reads the enclosing scope.
/// A body carrying its own FROM installs the scope chain while parsing it, so
/// those shapes always worked; a body with no FROM installed nothing, and the
/// nested subquery's parse then chained through whatever the <em>enclosing</em>
/// parse had left behind — which is why <c>CROSS APPLY (SELECT c.x WHERE EXISTS
/// (… c.k …))</c> reported Msg 207 where live answers.
/// <para>
/// Every expectation below is the live SQL Server 2025 answer (probed
/// 2026-08-05).
/// </para>
/// </summary>
[TestClass]
public sealed class ApplyBodyOuterScopeTests
{
    /// <summary>Three keys, two of which have order rows (1 has two, 3 has one).</summary>
    private static Simulation WithKeys()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table c (k int not null primary key, x int not null);
            create table o (k int not null, v int not null);
            insert c values (1, 10), (2, 20), (3, 30);
            insert o values (1, 100), (1, 101), (3, 300);
            """);
        return sim;
    }

    /// <summary>The reported shape: EXISTS in a FROM-less APPLY body's WHERE.</summary>
    [TestMethod]
    public void ExistsInAFromlessApplyBody_ReadsTheApplyLeft()
        => AreEqual("1,3", WithKeys().ExecuteScalar("""
            select string_agg(convert(varchar(10), c.k), ',') within group (order by c.k)
            from c cross apply (select c.x as x where exists (select 1 from o where o.k = c.k)) a
            """));

    /// <summary>OUTER APPLY keeps the unmatched key, NULL-extended.</summary>
    [TestMethod]
    public void ExistsInAFromlessOuterApplyBody_KeepsTheUnmatchedLeftRow()
        => AreEqual(3, WithKeys().ExecuteScalar("""
            select count(*) from c outer apply (select c.x as x where exists (select 1 from o where o.k = c.k)) a
            """));

    /// <summary>A scalar subquery in the FROM-less body's select list.</summary>
    [TestMethod]
    public void ScalarSubqueryInAFromlessApplyBody_ReadsTheApplyLeft()
        => AreEqual("2,0,1", WithKeys().ExecuteScalar("""
            select string_agg(convert(varchar(10), a.n), ',') within group (order by c.k)
            from c cross apply (select (select count(*) from o where o.k = c.k) as n) a
            """));

    /// <summary>An <c>IN (SELECT …)</c> correlating to the APPLY's left side.</summary>
    [TestMethod]
    public void InSubqueryInAFromlessApplyBody_ReadsTheApplyLeft()
        => AreEqual("1,3", WithKeys().ExecuteScalar("""
            select string_agg(convert(varchar(10), c.k), ',') within group (order by c.k)
            from c cross apply (select c.x as x where c.k in (select o.k from o where o.v > c.k)) a
            """));

    /// <summary>The NOT EXISTS complement.</summary>
    [TestMethod]
    public void NotExistsInAFromlessApplyBody_ReadsTheApplyLeft()
        => AreEqual("2", WithKeys().ExecuteScalar("""
            select string_agg(convert(varchar(10), c.k), ',') within group (order by c.k)
            from c cross apply (select c.x as x where not exists (select 1 from o where o.k = c.k)) a
            """));

    /// <summary>APPLY inside APPLY: the innermost body reads the outermost source.</summary>
    [TestMethod]
    public void ApplyInsideApply_InnerBodySubqueryReadsTheOutermost()
        => AreEqual("2,0,1", WithKeys().ExecuteScalar("""
            select string_agg(convert(varchar(10), b.n), ',') within group (order by c.k)
            from c cross apply (select 1 as one) a
                   cross apply (select (select count(*) from o where o.k = c.k) as n) b
            """));

    /// <summary>A subquery inside an APPLY inside a subquery.</summary>
    [TestMethod]
    public void SubqueryInsideApplyInsideSubquery_ReadsThroughEveryLevel()
        => AreEqual("6,0,3", WithKeys().ExecuteScalar("""
            select string_agg(convert(varchar(10), t.v), ',') within group (order by t.k)
            from (select c.k as k,
                         (select sum(a.n) from c c2 cross apply (select (select count(*) from o where o.k = c.k) as n) a) as v
                  from c) t
            """));

    /// <summary>Two levels of EXISTS inside the body.</summary>
    [TestMethod]
    public void NestedExistsInAFromlessApplyBody_ReadsTheApplyLeft()
        => AreEqual("1,3", WithKeys().ExecuteScalar("""
            select string_agg(convert(varchar(10), c.k), ',') within group (order by c.k)
            from c cross apply (
                select c.x as x
                where exists (select 1 from o where exists (select 1 from o o2 where o2.k = c.k and o2.k = o.k))) a
            """));

    /// <summary>The quantified comparison form.</summary>
    [TestMethod]
    public void QuantifiedComparisonInAFromlessApplyBody_ReadsTheApplyLeft()
        => AreEqual("1,3", WithKeys().ExecuteScalar("""
            select string_agg(convert(varchar(10), c.k), ',') within group (order by c.k)
            from c cross apply (select c.x as x where c.k = any (select o.k from o)) a
            """));

    /// <summary>
    /// The shapes whose body carries its own FROM.
    /// </summary>
    [TestMethod]
    public void BodiesCarryingTheirOwnFrom_StillRead()
    {
        var sim = WithKeys();
        AreEqual(3, sim.ExecuteScalar("""
            select count(*) from c cross apply (
                select o2.v from o o2 where o2.k = c.k and exists (select 1 from o o3 where o3.k = c.k)) a
            """));
        AreEqual(3, sim.ExecuteScalar("""
            select count(*) from c cross apply (
                select o2.v from o o2 where exists (select 1 from o o3 where o3.k = o2.k and o3.k = c.k)) a
            """));
        AreEqual(2, sim.ExecuteScalar("""
            select count(*) from c cross apply (
                select d.x from (select c.x as x) d where exists (select 1 from o where o.k = c.k)) a
            """));
    }

    /// <summary>
    /// The same chain with no APPLY at all: a FROM-less scalar subquery wrapping
    /// a correlated one. It failed for the same reason and is fixed by the same
    /// change, so it pins the seam rather than the APPLY form.
    /// </summary>
    [TestMethod]
    public void FromlessSubqueryWrappingACorrelatedOne_ReadsTheEnclosingRow()
        => AreEqual("2,0,1", WithKeys().ExecuteScalar("""
            select string_agg(convert(varchar(10), n), ',') within group (order by k) from (
                select c.k as k, (select (select count(*) from o where o.k = c.k)) as n from c) t
            """));

    /// <summary>
    /// A window function in the body reads the enclosing row in its operand,
    /// its offset's default and a percentile's order, as an aggregate does
    /// (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select c.k, a.v from c cross apply (select first_value(c.x) over (order by o.v) v from o where o.k = c.k) a", "1|10;1|10;3|30")]
    [DataRow("select c.k, a.v from c cross apply (select last_value(c.x + o.v) over (order by o.v) v from o where o.k = c.k) a", "1|110;1|111;3|330")]
    [DataRow("select c.k, a.v from c outer apply (select lag(c.x, 1, c.k) over (order by o.v) v from o where o.k = c.k) a", "1|1;1|10;2|NULL;3|3")]
    [DataRow("select c.k, a.v from c cross apply (select top 1 lead(c.x + o.v) over (order by o.v) v from o where o.k = c.k order by o.v) a", "1|111;3|NULL")]
    [DataRow("select c.k, a.v from c cross apply (select percentile_disc(0.5) within group (order by c.x + o.v) over () v from o where o.k = c.k) a", "1|110;1|110;3|330")]
    [DataRow("select c.k from c where 30 in (select first_value(c.x) over (order by o.v) from o)", "3")]
    [DataRow("select c.k, (select top 1 first_value(c.x) over (order by o.v) from o order by o.v) v from c", "1|10;2|20;3|30")]
    public void WindowFunction_ReadsTheEnclosingRow(string sql, string expected) => AreEqual(expected, Render(sql));

    /// <summary>
    /// The columns a body carries for its reader to evaluate another by are no
    /// part of what it returns: a star over one inside a derived table, a view
    /// or an INSERT's source leaves them out, and none makes a name ambiguous
    /// (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select * from (select a.* from c cross apply (select o.v + 1 w from o where o.k = c.k) a) y", "101;102;301")]
    [DataRow("select * from (select c.k, a.* from c cross apply (select top 1 o.v + o.k v from o where o.k = c.k order by o.v desc) a) y", "1|102;3|303")]
    [DataRow("select y.w from (select a.w from c outer apply (select p.v + q.v w from o p join o q on p.v = q.v where p.k = c.k) a) y", "200;202;NULL;600")]
    [DataRow("select case when y.k = 3 then 0 else y.w end from (select c.k, a.w from c cross apply (select 10 / (o.k - 3) w from o where o.k = c.k) a) y", "-5;-5;0")]
    [DataRow("select case when c.k = 3 then 0 else a.w end from c cross apply (select 10 / (o.k - 3) w from o where o.k = c.k) a", "-5;-5;0")]
    [DataRow("declare @t table (v int); insert @t select * from (select a.* from c cross apply (select o.v + 1 w from o where o.k = c.k) a) y; select v from @t order by v", "101;102;301")]
    public void BodysCarriedColumns_AreNotItsReaders(string sql, string expected) => AreEqual(expected, Render(sql));

    /// <summary>
    /// Nor are they a branch's of a set operation, which a query in parentheses
    /// may turn out to be (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select * from ((select v + 1 x from o) union (select 5)) y order by x", "5;101;102;301")]
    [DataRow("select * from ((select v + 1 x from o) union all select k from c) y order by x", "1;2;3;101;102;301")]
    [DataRow("select x from (((select v + 1 x from o)) except (select 101)) y order by x", "102;301")]
    [DataRow("select * from ((select top 1 v + 1 v from o order by v) union (select 5)) y order by v", "5;101")]
    [DataRow("select c.k, y.x from c cross apply ((select c.x + o.v x from o where o.k = c.k) union (select 5)) y order by 1, 2", "1|5;1|110;1|111;2|5;3|5;3|330")]
    [DataRow("select * from ((select v + 1 x from o)) y order by x", "101;102;301")]
    public void ParenthesizedBranch_HasItsOwnColumnsAlone(string sql, string expected) => AreEqual(expected, Render(sql));

    /// <summary>
    /// An ORDER BY names a derived table's own column, whatever columns that
    /// one is computed from (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select z.v from (select top 2 isnull(v, 0) as v from o order by v) z", "100;101")]
    [DataRow("select z.v from (select top 2 -v as v from o order by v) z", "-300;-101")]
    [DataRow("select z.k from (select top 2 isnull(o.k, 0) as k from c join o on o.k = c.k order by k desc, o.v) z", "3;1")]
    [DataRow("select z.v from (select v - 1 as v from o order by v offset 1 rows) z", "100;299")]
    [DataRow("with z as (select top 1 v * -1 as v from o order by v) select v from z", "-300")]
    [DataRow("create table u (id int not null primary key, v int); insert u values (1, 5), (2, 4); select v + 1 as id from u order by id for browse", "5|2;6|1")]
    public void OrderBy_NamesTheDerivedTablesColumn(string sql, string expected) => AreEqual(expected, Render(sql));

    /// <summary>An ORDER BY's number is of a column the query itself has.</summary>
    [TestMethod]
    [DataRow("select c.k, x.* from c cross apply (select top 1 z.a from (select o.v + 0 as a from o where o.k <> c.k) z order by 2) x")]
    [DataRow("select x.a from (select top 1 z.a from (select v + 0 as a from o) z order by 2) x")]
    public void OrderByNumber_ReachesNoCarriedColumn(string sql) => WithKeys().AssertSqlError(sql, 108);

    private static string Render(string sql)
    {
        using var reader = WithKeys().ExecuteReader(sql);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "NULL" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        return string.Join(';', rows);
    }
}
