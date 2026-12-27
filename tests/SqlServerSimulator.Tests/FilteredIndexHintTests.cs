namespace SqlServerSimulator;

/// <summary>
/// An <c>INDEX</c> hint naming one filtered index is a plan real builds only
/// when the query's predicates confine the read to the filter — Msg 8622
/// otherwise. Every shape was probed 2026-10-06 or 2026-12-27 against SQL
/// Server 2025.
/// </summary>
[TestClass]
public sealed class FilteredIndexHintTests
{
    private const string Setup = """
        create table t (id int primary key, a int, b int, s varchar(5), d decimal(5, 1));
        create index ix on t (a) where b > 5;
        create index ixn on t (a) where b is not null;
        create index ixs on t (a) where s = 'x';
        create index ixi on t (a) where b in (1, 2);
        create index ixr on t (a) where b > 5 and b < 10;
        create index ixd on t (a) where d >= 1.5;
        create index ixe on t (a) where b <> 3;
        create index ixl on t (a) where b is null;
        create index ixm on t (a) where s is not null;
        create index ixk on t (a) where id is not null;
        create index ixb on t (b) where b is not null;
        create index ixab on t (a, b) where b is not null;
        insert t values (1, 1, 6, 'x', 2), (2, 2, 1, 'y', 1);
        """;

    [TestMethod]
    [DataRow("select a from t with (index(ix)) where b > 5")]
    [DataRow("select a from t with (index(ix)) where b >= 6")]
    [DataRow("select a from t with (index(ix)) where b = 6")]
    [DataRow("select a from t with (index(ix)) where 5 < b")]
    [DataRow("select a from t with (index(ix)) where 7 = b")]
    [DataRow("select a from t with (index(ix)) where b > 5 and a = 1")]
    [DataRow("select a from t with (index(ix)) where b > 6 and b < 100")]
    [DataRow("select a from t with (index(ix)) where b in (6, 7)")]
    [DataRow("select a from t with (index(ix)) where b between 6 and 8")]
    [DataRow("select a from t with (index(ix)) where not (b <= 5)")]
    [DataRow("select a from t with (index(2)) where b = 9")]
    [DataRow("select t.a from t with (index(ix)) join t u on u.id = t.id and t.b = 7")]
    [DataRow("select a from t with (index(ixn)) where b = 3")]
    [DataRow("select a from t with (index(ixn)) where b > 3")]
    [DataRow("select a from t with (index(ixs)) where s = 'x'")]
    [DataRow("select a from t with (index(ixi)) where b in (2, 1)")]
    [DataRow("select a from t with (index(ixr)) where b > 6 and b < 8")]
    [DataRow("select a from t with (index(ixd)) where d = 2")]
    [DataRow("select a from t with (index(ixe)) where b > 3")]
    [DataRow("select a from t with (index(ixl)) where b is null")]
    [DataRow("select a from t with (index(ix, ixd)) where b = 6")]
    [DataRow("declare @v int = 6; select a from t with (index(ixn)) where b = @v")]
    [DataRow("declare @v int = 1; select a from t with (index(ixn)) where b > @v")]
    [DataRow("declare @v int = 1; select a from t with (index(ixn)) where b <> @v")]
    [DataRow("declare @v int = 1; select a from t with (index(ixn)) where b between @v and 9")]
    [DataRow("declare @v int = 6; select a from t with (index(ixn)) where b in (@v, 3)")]
    [DataRow("declare @v int = 6; select a from t with (index(ixn)) where b not in (@v)")]
    [DataRow("declare @v int = 6; select a from t with (index(ixn)) where b = @v or b = 1")]
    [DataRow("declare @v int = 7; select a from t with (index(ixn)) where b + 1 = @v")]
    [DataRow("declare @v varchar(5) = '6'; select a from t with (index(ixn)) where cast(b as varchar(5)) = @v")]
    [DataRow("select a from t with (index(ixn)) where not (b is null or id = 3)")]
    [DataRow("select a from t with (index(ixn)) where b <> id")]
    [DataRow("select a from t with (index(ixn)) where b is not distinct from 6")]
    [DataRow("select a from t with (index(ixb)) where b in (select id from t)")]
    [DataRow("select a from t with (index(ixb)) where exists (select * from t u where u.id = t.b)")]
    [DataRow("select t.a from t with (index(ixb)) join t u on u.id = t.b")]
    [DataRow("select u.a, t.a from t u left join t with (index(ixb)) on u.id = t.b")]
    [DataRow("select t.a from t with (index(ixab)) join t u on u.id = t.b and u.a = t.a")]
    [DataRow("select t.a from t with (index(ixab)) join t u on u.id = t.b where t.a = 2")]
    [DataRow("select (select count(*) from t with (index(ixn)) where b = u.id) from t u")]
    [DataRow("select a from t with (index(ixm)) where s like '%x%'")]
    [DataRow("declare @v varchar(5) = 'x'; select a from t with (index(ixm)) where s like @v")]
    [DataRow("select a from t with (index(ixk))")]
    [DataRow("select a from t with (index(ix)) where b = '6'")]
    [DataRow("select a from t with (index(ix)) where b > '6'")]
    [DataRow("select a from t with (index(ix)) where b > 6 or b = 6")]
    [DataRow("select a from t with (index(ix)) where (b = 6 or b = 7) and a > 0")]
    [DataRow("select t.a from t with (index(ix)) join t u on t.b = u.id where u.id = 6")]
    [DataRow("select a from t with (index(ixr)) where b >= 7 and b <= 7")]
    [DataRow("declare @v int = 7; select a from t with (index(ix)) where b = @v option (recompile)")]
    public void APredicateConfiningTheRead_Plans(string query) =>
        HintedReads.AssertAnswersAsUnhinted(Seeded, query);

    private static Simulation Seeded()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Setup);
        return simulation;
    }

    [TestMethod]
    [DataRow("select a from t with (index(ix))")]
    [DataRow("select a from t with (index(ix)) where b > 4")]
    [DataRow("select a from t with (index(ix)) where a = 1 or b > 5")]
    [DataRow("select a from t with (index(ix)) where b in (5, 7)")]
    [DataRow("select a from t with (index(2)) where b = 1")]
    [DataRow("select t.a from t with (index(ix)) join t u on u.id = t.id where u.b = 7")]
    [DataRow("select a from t with (index(ixs)) where s = 'y'")]
    [DataRow("declare @v int = 7; select a from t with (index(ixr)) where b = @v")]
    [DataRow("select a from t with (index(ixd)) where d > 1.4")]
    [DataRow("select a from t with (index(ixe)) where b = 3")]
    [DataRow("select a from t with (index(ixl)) where b = 1")]
    [DataRow("declare @v int = 7; select a from t with (index(ix)) where b = @v")]
    [DataRow("select a from t with (index(ix)) where b = 6 or b = 4")]
    [DataRow("select a from t with (index(ix)) where b - 1 > 5")]
    [DataRow("declare @v int = 7; select a from t with (index(ixn)) where isnull(b, 0) = @v")]
    [DataRow("declare @v int = 7; select a from t with (index(ixn)) where abs(b) = @v")]
    [DataRow("declare @v int = 7; select a from t with (index(ixn)) where b = @v or id = 2")]
    [DataRow("declare @v int = 7; select a from t with (index(ixn)) where b is not distinct from @v")]
    [DataRow("declare @v int = 7; select a from t with (index(ixn)) where b is distinct from @v")]
    [DataRow("select a from t with (index(ixm)) where upper(s) = 'X'")]
    [DataRow("select a from t with (index(ixm)) where s + 'a' = 'xa'")]
    [DataRow("select a from t with (index(ixn)) where a not in (select b from t)")]
    [DataRow("select a from t with (index(ixn)) where b in (select id from t)")]
    [DataRow("select a from t with (index(ixn)) where b > any (select id from t)")]
    [DataRow("select a from t with (index(ixn)) where exists (select * from t u where u.id = t.b)")]
    [DataRow("select t.a from t with (index(ixn)) join t u on u.id = t.b")]
    [DataRow("select u.a, t.a from t u left join t with (index(ixn)) on u.id = t.b")]
    [DataRow("select t.a from t with (index(ixab)) join t u on u.id = t.b")]
    [DataRow("select t.a from t with (index(ixab)) join t u on u.id = t.b where t.a > 0")]
    public void APredicateLeavingRowsOutsideTheFilter_IsMsg8622(string query) =>
        _ = new Simulation().AssertSqlError(Setup + query, 8622);

    /// <summary>
    /// What reads a view, an inline function, a derived table or a CTE puts its
    /// own predicate to the table inside, so that a hint there stands, and is
    /// no matter as the module is created (probed 2026-12-27 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("index(ix)")]
    [DataRow("forceseek")]
    public void AHintInsideABody_TakesItsReadersPredicate(string hint)
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("create index ib on t (b)");
        _ = sim.ExecuteNonQuery($"create view v as select * from t with ({hint})");
        _ = sim.ExecuteNonQuery($"create function f () returns table as return select * from t with ({hint})");
        Assert.AreEqual(1, sim.ExecuteScalar("select a from v where b = 6"));
        Assert.AreEqual(1, sim.ExecuteScalar("select a from f() where b = 6"));
        Assert.AreEqual(1, sim.ExecuteScalar($"select a from (select * from t with ({hint})) q where q.b = 6"));
        Assert.AreEqual(1, sim.ExecuteScalar($"with c as (select * from t with ({hint})) select a from c where b = 6"));
    }

    /// <summary>A WHERE of many ORs is read once each for what it proves, and refused as fast as any.</summary>
    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public void ManyOrs_AreWeighedOnce() =>
        _ = new Simulation().AssertSqlError(Setup + "select a from t with (index(ix)) where " + string.Join(" and ", Enumerable.Range(1, 150).Select(static n => $"(a = {n} or a = {n} + 1)")), 8622);
}
