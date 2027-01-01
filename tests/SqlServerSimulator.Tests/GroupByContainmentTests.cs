using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The GROUP BY containment rule (Msg 8120 select-list / 8121 HAVING / 8127
/// ORDER BY): in an aggregate query, a column referenced outside an aggregate
/// must be a GROUP BY column. Every case here was probed against SQL Server 2025
/// — the simulator previously accepted all of them, an over-permissive gap that
/// let malformed aggregate queries "work" against the simulator but fail on real.
/// SQL Server is strict: no functional-dependency relaxation (grouping by a PK
/// does not license the table's other columns), and it binds the rule at parse
/// time before any row is read.
/// </summary>
[TestClass]
public sealed class GroupByContainmentTests
{
    // id is the PK — its presence probes (and rules out) any functional-dependency relaxation.
    private const string Setup =
        "create table t (id int primary key, a int, b int, name varchar(20)); " +
        "insert t values (1, 10, 100, 'x'), (2, 10, 200, 'y'), (3, 20, 300, 'z'); ";

    private static object? Run(string select) => new Simulation().ExecuteScalar(Setup + select);

    private static void Rejects(string select, int number, string quotedColumn)
    {
        var ex = new Simulation().AssertSqlError(Setup + select, number);
        Assert.Contains(quotedColumn, ex.Message);
    }

    [TestMethod]
    public void SelectList_UngroupedColumn_Msg8120()
        => Rejects("select a, b, count(*) from t group by a", 8120, "'t.b'");

    [TestMethod]
    public void SelectList_NoFunctionalDependency_GroupedPkDoesNotLicenseOtherColumns()
        => Rejects("select id, name, count(*) from t group by id", 8120, "'t.name'");

    [TestMethod]
    public void SelectList_TwoColumnsOneGrouped_Msg8120()
        => Rejects("select a, b from t group by a", 8120, "'t.b'");

    [TestMethod]
    public void SelectList_AggregateWithoutGroupBy_BareColumnInvalid_Msg8120()
        => Rejects("select a, count(*) from t", 8120, "'t.a'");

    [TestMethod]
    public void Having_UngroupedColumn_Msg8121()
        => Rejects("select a, count(*) from t group by a having b > 0", 8121, "'t.b'");

    [TestMethod]
    public void OrderBy_UngroupedColumn_Msg8127_DoubleQuoted()
        => Rejects("select a, count(*) from t group by a order by b", 8127, "\"t.b\"");

    [TestMethod]
    public void Join_UngroupedColumnFromOtherSource_Msg8120()
        // The message names the object the FROM clause wrote, not the alias, so a
        // self-join reports the table twice (probed 2026-08-05).
        => Rejects(
            "select t.a, u.b from t join t as u on t.id = u.id group by t.a",
            8120,
            "'t.b'");

    [TestMethod]
    public void AliasedSource_MessageNamesTheTable_NotTheAlias()
        => Rejects("select a, b from t as x group by a", 8120, "'t.b'");

    [TestMethod]
    public void DerivedTableSource_MessageNamesItsAlias()
        => Rejects("select z.a, z.b from (select a, b from t) z group by z.a", 8120, "'z.b'");

    [TestMethod]
    public void SchemaQualifiedSource_MessageKeepsTheSchema()
        => Rejects("select a, b from dbo.t group by a", 8120, "'dbo.t.b'");

    /// <summary>
    /// A view is named the same way a table is — as the FROM clause wrote it,
    /// with any alias ignored (probed 2026-08-08).
    /// </summary>
    [TestMethod]
    public void ViewSource_MessageNamesTheViewAsWritten()
    {
        // CREATE VIEW must open its own batch, so the shared setup can't carry it.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Setup);
        _ = sim.ExecuteNonQuery("create view dbo.v as select a, b from t");
        foreach (var select in new[] { "select a, b from dbo.v group by a", "select x.a, x.b from dbo.v as x group by x.a" })
            Assert.Contains("'dbo.v.b'", sim.AssertSqlError(select, 8120).Message);
    }

    /// <summary>
    /// A CTE has a name of its own, so it reports that rather than the alias
    /// the reference gave it — unlike a derived table, which has only the
    /// alias (probed 2026-08-08).
    /// </summary>
    [TestMethod]
    public void CteSource_MessageNamesTheCte_NotTheAlias()
    {
        Rejects("with c as (select a, b from t) select a, b from c group by a", 8120, "'c.b'");
        Rejects("with c as (select a, b from t) select q.a, q.b from c as q group by q.a", 8120, "'c.b'");
    }

    // --- Licensed shapes: must NOT be flagged (false-positive guards) ---

    [TestMethod]
    public void ExpressionOverGroupedColumn_Licensed()
        => AreEqual(11, Run("select a + 1 from t group by a order by a")); // 10 + 1

    [TestMethod]
    public void ExpressionMatchingGroupedExpression_Licensed()
        => AreEqual(110, Run("select a + b from t group by a + b order by a + b")); // 10 + 100

    // Spellings real's binder gives one tree (probed 2027-01-01 against SQL
    // Server 2025).
    [TestMethod]
    [DataRow("cast(a as bigint)", "convert(bigint, a)")]
    [DataRow("try_cast(name as int)", "try_convert(int, name)")]
    [DataRow("left(name, 2)", "substring(name, 1, 2)")]
    [DataRow("iif(a > 10, 1, 0)", "case when a > 10 then 1 else 0 end")]
    [DataRow("case a when 10 then 'x' else 'y' end", "case when a = 10 then 'x' else 'y' end")]
    [DataRow("coalesce(a, b, 0)", "case when a is not null then a when b is not null then b else 0 end")]
    [DataRow("nullif(a, 10)", "case when a = 10 then null else a end")]
    [DataRow("case when a = 10 then 1 else null end", "case when a = 10 then 1 end")]
    [DataRow("case when a between 1 and 10 then 1 end", "case when a >= 1 and a <= 10 then 1 end")]
    [DataRow("case when a not between 1 and 10 then 1 end", "case when a < 1 or a > 10 then 1 end")]
    [DataRow("case when a in (10) then 1 end", "case when a = 10 then 1 end")]
    [DataRow("case when not (a = 10 and b > 100) then 1 end", "case when a <> 10 or b <= 100 then 1 end")]
    [DataRow("case when not (a < 10 or not (b is null)) then 1 end", "case when a >= 10 and b is null then 1 end")]
    [DataRow("case when not (name like 'x%') then 1 end", "case when name not like 'x%' then 1 end")]
    public void OneExpressionWrittenTwoWays_Licensed(string one, string other)
    {
        foreach (var (selected, grouped) in new[] { (one, other), (other, one) })
        {
            IsGreaterThan(0, (int)Run($"select count(*) from (select {selected} as v from t group by {grouped}) as x")!);
            IsGreaterThan(0, (int)Run($"select count(*) from (select distinct top 9 {selected} as v from t order by {grouped}) as x")!);
        }
    }

    [TestMethod]
    [DataRow("coalesce(a, 0)", "isnull(a, 0)")]
    [DataRow("case when a in (1, 2) then 1 end", "case when a = 1 or a = 2 then 1 end")]
    [DataRow("case when a = 10 then 1 end", "case when 10 = a then 1 end")]
    [DataRow("choose(a, 'x', 'y')", "case a when 1 then 'x' when 2 then 'y' end")]
    [DataRow("convert(varchar(10), a, 1)", "cast(a as varchar(10))")]
    [DataRow("left(cast(a as varbinary(8)), 1)", "substring(cast(a as varbinary(8)), 1, 1)")]
    public void TwoExpressionsOfOneValue_Msg8120(string one, string other)
    {
        Rejects($"select {one} from t group by {other}", 8120, "'t.a'");
        Rejects($"select {other} from t group by {one}", 8120, "'t.a'");
    }

    [TestMethod]
    public void Constant_NeedsNoGrouping_Licensed()
        => AreEqual("k", Run("select 'k' from t group by a"));

    [TestMethod]
    public void GroupedColumnOnly_DistinctLike_Licensed()
        => AreEqual(10, Run("select a from t group by a order by a"));

    [TestMethod]
    public void ColumnInsideAggregateOnly_Licensed()
        => AreEqual(100, Run("select min(b) from t group by a order by a"));

    [TestMethod]
    public void AggregateOnly_NoBareColumns_Licensed()
        => AreEqual(3, Run("select count(*) from t"));

    [TestMethod]
    public void OrderBy_GroupedColumn_Licensed()
        => AreEqual(10, Run("select a from t group by a order by a"));

    [TestMethod]
    public void OrderBy_SelectAlias_Licensed()
        // ORDER BY c (a SELECT alias) is licensed; ExecuteScalar returns the first
        // column `a` of the top row — group a=10 has the higher count (2), so a=10.
        => AreEqual(10, Run("select a, count(*) as c from t group by a order by c desc, a"));

    [TestMethod]
    public void CorrelatedSubqueryOverGroupedColumn_Licensed()
        // The correlated t.a is grouped; the subquery's own u.b never resolves
        // against the outer sources, so neither trips the check.
        => AreEqual(10, Run(
            "select a, (select count(*) from t as u where u.b = t.a) from t group by a order by a"));

    [TestMethod]
    public void ParenthesizedGroupingKey_IsStillTheColumn_Licensed()
        => AreEqual(10, Run("select a from t group by (a) order by a"));

    [TestMethod]
    public void SubExpressionOfGroupedExpression_Licensed()
        // Real matches a grouping expression against any *sub*-expression of the
        // projection, so wrapping arithmetic around it stays licensed.
        => AreEqual(220, Run("select (a + b) * 2 from t group by a + b order by a + b"));

    [TestMethod]
    public void CompoundOverTwoGroupedExpressions_Licensed()
        => AreEqual(210, Run("select (a + b) + (a * 10) from t group by a + b, a * 10 order by a + b"));

    [TestMethod]
    public void GroupingExpressionQualifiedDifferently_Licensed()
        // The match is on the bound column, so the two clauses may spell the
        // qualifier differently (probed 2026-08-05).
        => AreEqual(110, Run("select a + b from t as x group by x.a + x.b order by x.a + x.b"));

    [TestMethod]
    public void ParenthesesAroundGroupingExpression_Licensed()
        => AreEqual(110, Run("select a + b from t group by (a + b) order by a + b"));

    [TestMethod]
    public void CastOverGroupedExpression_Licensed()
        => AreEqual(110L, Run("select cast(a + b as bigint) from t group by a + b order by a + b"));

    // --- The structural rule's rejections ---

    [TestMethod]
    public void BareComponentOfGroupedExpression_Msg8120()
        // Grouping by a + 1 licenses `select a + 1`, not a bare `select a`.
        => Rejects("select a from t group by a + 1", 8120, "'t.a'");

    [TestMethod]
    public void DifferentExpressionOverGroupedComponent_Msg8120()
        // Structural, not algebraic: a + 0 is not a + 1.
        => Rejects("select a + 0 from t group by a + 1", 8120, "'t.a'");

    [TestMethod]
    public void OperandOrderMatters_Msg8120()
        => Rejects("select 1 + a from t group by a + 1", 8120, "'t.a'");

    [TestMethod]
    public void LiteralTypeMatters_Msg8120()
        // a + 1.0 is a different expression from a + 1.
        => Rejects("select a + 1 from t group by a + 1.0", 8120, "'t.a'");

    [TestMethod]
    public void StringLiteralCaseMatters_Msg8120()
        // A string literal matches exactly even under a case-insensitive
        // collation (probed 2026-09-23).
        => Rejects("select name + 'X' from t group by name + 'x'", 8120, "'t.name'");

    [TestMethod]
    public void SameNameFromOtherJoinSide_Msg8120()
        // The match keys a column by what it resolves to, so y.a + 1 doesn't
        // cover x.a + 1 (probed 2026-09-23).
        => Rejects("select x.a + 1 from t as x join t as y on x.id = y.id group by y.a + 1", 8120, "'t.a'");

    [TestMethod]
    public void SameSideOfJoin_Licensed()
        => IsNull(Run("select x.a + 1 from t as x join t as y on x.id = y.id where 1 = 0 group by x.a + 1"));

    /// <summary>
    /// A column inside any expression kind is checked, not only inside the
    /// arithmetic and conversion nodes (probed 2026-09-23).
    /// </summary>
    [DataRow("coalesce(a, 0)")]
    [DataRow("case when a > 0 then 1 end")]
    [DataRow("iif(a > 0, 1, 0)")]
    [DataRow("abs(a)")]
    [DataRow("datepart(year, a)")]
    [TestMethod]
    public void ColumnInsideAnyExpressionKind_Msg8120(string projection)
        => Rejects($"select {projection} from t group by b", 8120, "'t.a'");

    /// <summary>
    /// Real reads a NULLIF whose first argument is a constant NULL carrying an
    /// aggregate as the NULL it folds to, so its second argument's columns go
    /// unchecked; without the aggregate the fold doesn't happen (probed
    /// 2026-09-23).
    /// </summary>
    [TestMethod]
    public void NullIfFoldedOverAggregate_Licensed()
        => AreEqual(DBNull.Value, Run("select nullif(case 23 when -38 then count(*) end, a), count(*) from t"));

    [TestMethod]
    public void NullIfOverConstantNullWithoutAggregate_Msg8120()
        => Rejects("select nullif(cast(null as int), a), count(*) from t", 8120, "'t.a'");

    [TestMethod]
    public void FunctionMatchingGroupedFunction_Licensed()
        => AreEqual(10, Run("select coalesce(a, 0) from t where id = 1 group by coalesce(a, 0)"));

    [TestMethod]
    public void FunctionArgumentMatters_Msg8120()
        => Rejects("select coalesce(a, 0) from t group by coalesce(a, 1)", 8120, "'t.a'");

    [TestMethod]
    public void BareComponentInHaving_Msg8121()
        => Rejects("select count(*) from t group by a + 1 having a > 0", 8121, "'t.a'");

    [TestMethod]
    public void BareComponentInOrderBy_Msg8127()
        => Rejects("select count(*) from t group by a + 1 order by a", 8127, "\"t.a\"");

    /// <summary>
    /// A grouped query — a <c>GROUP BY</c>, <c>GROUP BY ()</c> included, or a
    /// <c>HAVING</c> — checks the tree real folded, so a column only a
    /// constant-decided CASE-family arm reads is never checked (probed
    /// 2026-09-24).
    /// </summary>
    [TestMethod]
    [DataRow("select coalesce(a, 5, b) from t group by a")]
    [DataRow("select coalesce(5, b) from t group by a")]
    [DataRow("select coalesce(5, b), count(*) from t group by ()")]
    [DataRow("select coalesce(5, b) from t having count(*) > 0")]
    [DataRow("select case 16 when a then null when 67 then b end from t group by a")]
    [DataRow("select case when null = b then null else a end from t group by a")]
    [DataRow("select case when a is null then 1 when 71 is null then b end from t group by a")]
    [DataRow("select case when a = 1 then 5 when 1 = 1 then 6 else b end from t group by a")]
    [DataRow("select case a when cast(null as int) then b else 1 end from t group by a")]
    [DataRow("select case cast(null as int) when b then 1 end from t group by a")]
    [DataRow("select case b when cast(null as int) then 1 end from t group by a")]
    [DataRow("select iif(1 = 0, b, a) from t group by a")]
    [DataRow("select nullif(cast(null as int), b) from t group by a")]
    public void GroupedQuery_FoldedAwayArm_Licensed(string select)
        => _ = Run(select);

    /// <summary>
    /// What the fold keeps is still checked — a NULL or a raising constant
    /// decides nothing, <c>ISNULL</c> isn't in the CASE family, and a taken
    /// branch is read — and a bare scalar aggregate folds nothing first.
    /// </summary>
    [TestMethod]
    [DataRow("select coalesce(a, null, b) from t group by a")]
    [DataRow("select coalesce(a, 1/0, b) from t group by a")]
    [DataRow("select isnull(5, b) from t group by a")]
    [DataRow("select case 16 when a then null when 16 then b end from t group by a")]
    [DataRow("select coalesce(5, b), count(*) from t")]
    [DataRow("select case when 1 = 1 then 5 else b end, count(*) from t")]
    public void FoldKeepsTheColumn_Msg8120(string select)
        => Rejects(select, 8120, "'t.b'");

    /// <summary>
    /// A subquery's reference to the grouped query's own column is held to the
    /// same rule: in the subquery's select list, WHERE, ON or a derived table
    /// it is Msg 8120, from HAVING Msg 8121 and from ORDER BY Msg 8127 — the
    /// shape Django emits for an <c>Exists(OuterRef(...))</c> annotation next
    /// to an aggregate (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select a, (select count(*) from t u where u.b = t.b) from t group by a", 8120, "'t.b'")]
    [DataRow("select a, case when exists (select 1 from t u where u.b = t.b) then 1 else 0 end, count(*) from t group by a", 8120, "'t.b'")]
    [DataRow("select count(*), (select t.b) from t", 8120, "'t.b'")]
    [DataRow("select a, (select (select count(*) from t u where u.id = t.b)) from t group by a", 8120, "'t.b'")]
    [DataRow("select a, (select count(*) from t u join t w on w.id = t.b) from t group by a", 8120, "'t.b'")]
    [DataRow("select a, (select count(*) from (select t.b as x) d) from t group by a", 8120, "'t.b'")]
    [DataRow("select a, (select max(t.b) + t.b from t u) from t group by a", 8120, "'t.b'")]
    [DataRow("select a from t group by a having exists (select 1 from t u where u.id = t.b)", 8121, "'t.b'")]
    [DataRow("select a from t group by a order by (select max(u.id) from t u where u.id = t.b)", 8127, "\"t.b\"")]
    public void Subquery_OuterUngroupedColumn_Rejected(string select, int number, string quotedColumn)
        => Rejects(select, number, quotedColumn);

    /// <summary>
    /// A grouped column, an aggregate over the outer column alone (the outer
    /// query's own), a grouping expression's match, a WHERE subquery and a name
    /// the subquery's own source binds all pass (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select a, (select count(*) from t u where u.a = t.a) from t group by a")]
    [DataRow("select a, (select max(t.b) from t u where u.id = 1) from t group by a")]
    [DataRow("select b + 1, (select t.b + 1) from t group by b + 1")]
    [DataRow("select a from t where exists (select 1 from t u where u.id = t.b) group by a")]
    [DataRow("select a, (select count(*) from t u where b = 100) from t group by a")]
    public void Subquery_OuterReferenceLicensed(string select)
        => _ = Run(select);

    [TestMethod]
    public void Subquery_EveryOuterUngroupedColumnReported()
    {
        var ex = new Simulation().AssertSqlError(Setup + "select a, (select t.b + t.id) from t group by a", 8120);
        AreEqual(2, ex.Errors.Count);
        Assert.Contains("'t.id'", ex.Errors[1].Message);
    }
}
