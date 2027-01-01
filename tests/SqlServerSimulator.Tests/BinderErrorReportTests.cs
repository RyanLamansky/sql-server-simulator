using System.Text.RegularExpressions;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A statement reports every binder error it carries, as real does: each
/// unbindable reference once per occurrence, in the binder's clause order, at
/// its own line — with real's stopping rules for the clauses a failure ends
/// and the checks an earlier error suppresses. Each expectation is real's
/// report for the same text (probed 2026-09-27 against SQL Server 2025),
/// rendered as <c>number:line:name</c> per error.
/// </summary>
[TestClass]
public sealed partial class BinderErrorReportTests
{
    private const string Setup = "create table t (a int, b int, c varchar(10)); create table u (a int, d int);";

    /// <summary>Runs <paramref name="statement"/> as a batch of its own after the setup and renders every error it reports.</summary>
    private static string Report(string statement)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Setup);
        var ex = Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery(statement));
        return Render(ex);
    }

    private static string Render(SimulatedSqlException ex) =>
        string.Join(" ", ex.Errors.Where(error => error.Class > 10).Select(error => $"{error.Number}:{error.LineNumber}:{NameIn(error.Message)}"));

    /// <summary>The first quoted name in <paramref name="message"/>, or empty.</summary>
    private static string NameIn(string message) =>
        QuotedName().Match(message) is { Success: true } name ? name.Groups[1].Value + name.Groups[2].Value : "";

    [GeneratedRegex("'([^']*)'|\"([^\"]*)\"")]
    private static partial Regex QuotedName();

    [TestMethod]
    [DataRow("select x1, x2 from t", "207:1:x1 207:1:x2")]
    [DataRow("select x1, x1 from t where x1 = 1", "207:1:x1 207:1:x1 207:1:x1")]
    [DataRow("select zz.a, x1, t.x2, zz.b from t", "4104:1:zz.a 207:1:x1 207:1:x2 4104:1:zz.b")]
    [DataRow("select zz.a, qq.c from t group by zz.a", "4104:1:zz.a 4104:1:zz.a 4104:1:qq.c")]
    [DataRow("select a, d, x1\nfrom t join u on t.a = u.a\nwhere a = 1", "209:3:a 209:1:a 207:1:x1")]
    [DataRow("select a, a, x1 from t, u", "209:1:a 209:1:a 207:1:x1")]
    [DataRow("select a from t t1 join u on t.a = u.a", "4104:1:t.a 209:1:a")]
    [DataRow("select *, x1 from t where x2 = 1", "207:1:x2 207:1:x1")]
    [DataRow("select x1 from t where x2 in (select x3 from u)", "207:1:x2 207:1:x3 207:1:x1")]
    [DataRow("select (select x1 from u where u.a = t.x2) from t", "207:1:x2 207:1:x1")]
    [DataRow("select x1 from t\nunion all\nselect x2 from u\nunion all\nselect x3 from t", "207:1:x1 207:3:x2 207:5:x3")]
    [DataRow("select " + "y0, y1, y2, y3, y4, y5, y6, y7, y8, y9, y10, y11, y12, y13, y14, y15, y16, y17, y18, y19, y20, y21, y22, y23, y24, y25, y26, y27, y28, y29, y30, y31, y32, y33, y34, y35, y36, y37, y38, y39, y40 from t",
        "207:1:y0 207:1:y1 207:1:y2 207:1:y3 207:1:y4 207:1:y5 207:1:y6 207:1:y7 207:1:y8 207:1:y9 207:1:y10 207:1:y11 207:1:y12 207:1:y13 207:1:y14 207:1:y15 207:1:y16 207:1:y17 207:1:y18 207:1:y19 207:1:y20 207:1:y21 207:1:y22 207:1:y23 207:1:y24 207:1:y25 207:1:y26 207:1:y27 207:1:y28 207:1:y29 207:1:y30 207:1:y31 207:1:y32 207:1:y33 207:1:y34 207:1:y35 207:1:y36 207:1:y37 207:1:y38 207:1:y39 207:1:y40")]
    public void EveryUnbindableReference_ReportsOncePerOccurrence(string statement, string expected)
        => AreEqual(expected, Report(statement));

    /// <summary>FROM (its ON predicates and derived tables), WHERE, GROUP BY, HAVING, the select list, ORDER BY, TOP — each error at its own line.</summary>
    [TestMethod]
    [DataRow("select x1\nfrom t\nwhere x2 = 1\ngroup by x3\nhaving x4 > 1\norder by x5", "207:3:x2 207:4:x3 207:5:x4 207:1:x1 207:6:x5")]
    [DataRow("select x1\nfrom t join u on x2 = u.a\njoin u u2 on x3 = 1\nwhere x4 = 1", "207:2:x2 207:3:x3 207:4:x4 207:1:x1")]
    [DataRow("select x1,\n (select x2 from u)\nfrom t\nwhere exists (select x3 from u where x4 = 1)", "207:4:x4 207:4:x3 207:1:x1 207:2:x2")]
    [DataRow("select x2\nfrom (select x1 from t) d\nwhere x3 = 1", "207:2:x1 207:3:x3 207:1:x2")]
    [DataRow("select x1 from t cross apply (select x2 from u where u.a = t.x3) ca", "207:1:x3 207:1:x2 207:1:x1")]
    [DataRow("select top (select x1) x2 from t where x3 = 1", "207:1:x3 207:1:x2 207:1:x1")]
    [DataRow("select a from t order by x1, x2", "207:1:x1 207:1:x2")]
    [DataRow("select x1 from t where x2=1 union select x3 from u where x4 = 1 order by x5", "207:1:x2 207:1:x1 207:1:x4 207:1:x3 207:1:x5 104:1:")]
    [DataRow("select a,\nx1\nfrom t", "207:2:x1")]
    [DataRow("select a\nfrom t\norder by\nx1,\nx2", "207:4:x1 207:5:x2")]
    [DataRow("select x1 from t join u on x2 = 1 join u on x3 = 1 where x4 = 1", "207:1:x2 1013:1:u")]
    [DataRow("select x1 from t, t where x2 = 1", "1013:1:t")]
    [DataRow("select a from t d1 join t d1 on d1.a = d1.a", "1011:1:d1")]
    [DataRow("select x1 from t d1 join u d1 on d1.a = 1 where x2 = 1", "1011:1:d1")]
    public void Report_FollowsTheBindersClauseOrder(string statement, string expected)
        => AreEqual(expected, Report(statement));

    /// <summary>
    /// A statement real compiles through simple parameterization — one table,
    /// a literal in the WHERE, none of the constructs that disqualify it —
    /// reports every error at its first line.
    /// </summary>
    [TestMethod]
    [DataRow("select a\nfrom t\nwhere\nx1 = 1\nand x2 = 2", "207:1:x1 207:1:x2")]
    [DataRow("select a,\nx9\nfrom t\nwhere\nx1 = 1", "207:1:x1 207:1:x9")]
    [DataRow("select a\nfrom t\nwhere\nx1 = b", "207:4:x1")]
    [DataRow("select a\nfrom t\nwhere\nx1 in (1, 3)", "207:4:x1 207:4:x1")]
    [DataRow("select a\nfrom t\nwhere\nx1 = 1\ngroup by a", "207:4:x1")]
    [DataRow("select a\nfrom u, t\nwhere\nx1 = 1", "207:4:x1 209:1:a")]
    [DataRow("declare @v int = 1;\nselect @v\nfrom t\nwhere\nx1 = 1", "207:5:x1")]
    [DataRow("update t\nset x1 = 1", "207:1:x1")]
    [DataRow("update t\nset\na = x1", "207:3:x1")]
    [DataRow("select a\nfrom t\nwhere\nabs(x1) = 1", "207:1:x1")]
    [DataRow("select a\nfrom t\nwhere\nupper(x1) = 'a'", "207:4:x1")]
    [DataRow("select a\nfrom t\nwhere\nleft(c, 1) = 'a' and x1 = 1", "207:4:x1")]
    [DataRow("select a\nfrom t\nwhere\nc = 'a' and x1 = @@rowcount", "207:4:x1")]
    [DataRow("select a\nfrom t\nwhere\nc = 'a' and x1 = @@spid", "207:1:x1")]
    [DataRow("select a\nfrom t\nwhere\na << 1 = 2 and x1 = 1", "207:4:x1")]
    [DataRow("delete t\nwhere\njson_value(c, '$.a') = '1' and x1 = 1", "207:3:x1")]
    [DataRow("insert t (c, a) values (upper('x'),\nx1)", "207:2:x1")]
    public void SimplyParameterizedStatement_ReportsItsFirstLine(string statement, string expected)
        => AreEqual(expected, Report(statement));

    /// <summary>
    /// A GROUP BY violation reports after its expression's own name errors,
    /// and only when nothing ahead of the expression failed; an aggregate
    /// nesting (Msg 130) or WHERE (Msg 147) refusal likewise yields to an
    /// earlier name error.
    /// </summary>
    [TestMethod]
    [DataRow("select a, x1 from t group by b", "8120:1:t.a 207:1:x1")]
    [DataRow("select x1, a from t group by c", "207:1:x1")]
    [DataRow("select a, b from t group by c", "8120:1:t.a")]
    [DataRow("select a + x1 from t group by b", "207:1:x1 8120:1:t.a")]
    [DataRow("select x1 + a from t group by b", "207:1:x1")]
    [DataRow("select a + c from t group by b", "8120:1:t.a 8120:1:t.c")]
    [DataRow("select count(*) from t group by a having b > 1 and x1 = 1 and c = 'x'", "207:1:x1 8121:1:t.b 8121:1:t.c")]
    [DataRow("select a, count(*) from t group by b having x1 > 1 and c = 'x'", "207:1:x1")]
    [DataRow("select a from t group by b having c = 1", "8121:1:t.c")]
    [DataRow("select b from t group by a order by c, x1", "8120:1:t.b 207:1:x1")]
    [DataRow("select\na\nfrom t\ngroup by b", "8120:2:t.a")]
    [DataRow("select x1 from t where count(*) > 1 and x2 = 1", "147:1: 207:1:x2 207:1:x1")]
    [DataRow("select a from t where count(x1) > 1", "207:1:x1")]
    [DataRow("select sum(count(*)), x1 from t", "130:1: 207:1:x1")]
    [DataRow("select sum(sum(x1)), x2 from t", "207:1:x1 207:1:x2")]
    [DataRow("select x1 from (select 1) d", "8155:1:d 207:1:x1")]
    public void GroupingAndAggregateChecks_YieldToEarlierErrors(string statement, string expected)
        => AreEqual(expected, Report(statement));

    /// <summary>
    /// An illegal conversion real meets before any other error is reported
    /// alone, at the statement's line; one it meets after an error is skipped,
    /// as is any type check over an unbindable operand.
    /// </summary>
    [TestMethod]
    [DataRow("select x1, cast(cast(1 as date) as int), x2 from t", "207:1:x1 207:1:x2")]
    [DataRow("select x1 from t where cast(1 as date) = 1 and x2 = 1", "529:1:")]
    [DataRow("select a + cast(1 as date), x1 from t where x2 = 1", "207:1:x2 207:1:x1")]
    [DataRow("select x1 + cast('2020-01-01' as date), x2 from t", "207:1:x1 207:1:x2")]
    [DataRow("select b,\n cast(cast(1 as date) as int)\nfrom t", "529:1:")]
    public void TypeChecks_ReportAloneOrNotAtAll(string statement, string expected)
        => AreEqual(expected, Report(statement));

    /// <summary>
    /// The shapes real binds by expansion report an operand once per copy, and
    /// the ones it reorders report in its order: a CASE's conditions before its
    /// results, a window's OVER clause before its arguments, an IN list last
    /// element first.
    /// </summary>
    [TestMethod]
    [DataRow("select coalesce(x1, x2, x3) from t", "207:1:x1 207:1:x2 207:1:x1 207:1:x2 207:1:x3")]
    [DataRow("select nullif(x1, 1) + x2 from t", "207:1:x1 207:1:x1 207:1:x2")]
    [DataRow("select a from t where x1 between x2 and x3", "207:1:x1 207:1:x2 207:1:x1 207:1:x3")]
    [DataRow("select a from t where x1 in (x2, x3)", "207:1:x1 207:1:x3 207:1:x1 207:1:x2")]
    [DataRow("select a from t where a in (x1, x2, x3, x4)", "207:1:x4 207:1:x3 207:1:x2 207:1:x1")]
    [DataRow("select case x1 when x2 then x3 when x4 then x5 else x6 end from t", "207:1:x1 207:1:x2 207:1:x1 207:1:x4 207:1:x3 207:1:x5 207:1:x6")]
    [DataRow("select case when x1 = 1 then x2 when x3 = 1 then x4 else x5 end from t", "207:1:x1 207:1:x3 207:1:x2 207:1:x4 207:1:x5")]
    [DataRow("select sum(x1 + x2) over (order by x3) from t", "207:1:x3 207:1:x1 207:1:x2")]
    [DataRow("select lag(x1, 1, x2) over (order by x3) from t", "207:1:x3 207:1:x1 207:1:x2")]
    [DataRow("select string_agg(x1, ',') within group (order by x2), x3 from t", "207:1:x1 207:1:x2 207:1:x3")]
    public void ExpandedShapes_ReportInTheBindersOrder(string statement, string expected)
        => AreEqual(expected, Report(statement));

    /// <summary>
    /// A CTE that fails ends the statement's report; so do an UPDATE's FROM /
    /// WHERE (before its SET targets) and its SET targets (before its values),
    /// and a MERGE's ON. An INSERT binds its source before its column list,
    /// and its SELECT-list arity refusal preempts everything; a VALUES row
    /// the arity refuses checks no value against its column (probed
    /// 2026-10-26).
    /// </summary>
    [TestMethod]
    [DataRow("with c1 as (select x1 from t) select x2 from c1", "207:1:x1")]
    [DataRow("with c1 as (select x1 from t), c2 as (select x2 from t) select a from c1", "207:1:x1 207:1:x2")]
    [DataRow("with c1 as (select a from t) select x1, x2 from c1", "207:1:x1 207:1:x2")]
    [DataRow("update t set x1 = x2 where x3 = 1", "207:1:x3")]
    [DataRow("update t set x1 = x2, b = x3", "207:1:x1")]
    [DataRow("update t set x1 = 1, x2 = 2", "207:1:x1 207:1:x2")]
    [DataRow("update t set a = x1 where x2 = 1 and x3 = 1", "207:1:x2 207:1:x3")]
    [DataRow("update t set a = x1, x2 = 1 from t join u on t.a = u.a where u.d = 1", "207:1:x2")]
    [DataRow("update t set a = x2, x5 = 1\nfrom t join u on x3 = 1\nwhere x4 = 1", "207:2:x3 207:3:x4")]
    [DataRow("update t set a = x2 output inserted.x1, deleted.x3", "207:1:x2 207:1:x1 207:1:x3")]
    [DataRow("with c as (select a from t) update c set x1 = 1 where x2 = 1", "207:1:x2")]
    [DataRow("delete t from t join u on x1 = u.a where x2 = 1", "207:1:x1 207:1:x2")]
    [DataRow("delete t output deleted.x1, x2 where x3 = 1", "207:1:x3 207:1:x1 207:1:x2")]
    [DataRow("insert t (a, x1) select x2, x3 from u", "207:1:x2 207:1:x3 207:1:x1")]
    [DataRow("insert t (a, x1, x2) values (1, 2, x3)", "207:1:x3 207:1:x1 207:1:x2")]
    [DataRow("insert t (a) output inserted.x1, x3 select x2 from u", "207:1:x2 207:1:x1 207:1:x3")]
    [DataRow("insert t (a, x1) select a from u", "120:1:")]
    [DataRow("insert t (a, x1) values (1, 2, 3)", "207:1:x1 110:1:")]
    [DataRow("insert t (a, b) values (x1, 2, 3)", "207:1:x1 110:1:")]
    [DataRow("insert t values (x1, 2, 3, 4)", "207:1:x1 213:1:")]
    [DataRow("insert t (a) values (x1), (x2, 3)", "207:1:x1 207:1:x2 10709:1:")]
    [DataRow("insert t (a, b) values (cast('2020-01-01' as date), 2, 3)", "110:1:")]
    [DataRow("insert t values (cast('2020-01-01' as date), 2)", "213:1:")]
    [DataRow("insert t (a) values (cast('2020-01-01' as date)), (1, 2)", "10709:1:")]
    [DataRow("merge t using u on x1 = u.a\nwhen matched then update set x2 = x3\nwhen not matched then insert (a, x4) values (x5, 1);", "207:1:x1")]
    [DataRow("merge t using u on t.a = u.a\nwhen matched then update set x1 = x2\nwhen not matched then insert (a, x4) values (x5, 1);", "207:3:x4 207:2:x1 207:2:x2 207:3:x5")]
    [DataRow("merge t using (select x1 from u where x2 = 1) s on t.a = s.a when matched then delete;", "207:1:x2 207:1:x1 207:1:a")]
    public void StatementShapes_StopWhereTheBinderStops(string statement, string expected)
        => AreEqual(expected, Report(statement));

    /// <summary>
    /// A MERGE's clause-order refusal (Msg 5324) and the columns a statement
    /// assigns twice (Msg 264) report after its names: a MERGE reports its
    /// families' refusals last written first, each at the family's first
    /// clause, binding neither the out-of-order clause's condition nor its
    /// OUTPUT past an error, and an action assigning a column twice binds none
    /// of its values; an UPDATE reports Msg 264 after its OUTPUT, and an INSERT
    /// only when its source bound. A repeated action (Msg 10714) preempts them
    /// all (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("merge t using u on t.a = u.a when matched then delete when matched and u.d = 1 then update set a = 1 when matched then update set b = 1;", "10714:1:WHEN MATCHED")]
    [DataRow("merge t using u on t.a = u.a when matched then update set a = 1 when matched then delete;", "5324:1:WHEN MATCHED")]
    [DataRow("merge t using u on t.a = u.a when matched then delete when matched and u.d = 1 then update set x1 = 2;", "207:1:x1 5324:1:WHEN MATCHED")]
    [DataRow("merge t using u on t.a = u.a when matched then delete when matched and u.x1 = 1 then update set a = 2;", "5324:1:WHEN MATCHED")]
    [DataRow("merge t using u on t.a = u.a when matched then delete when matched and u.d = 1 then update set a = 2 output x1;", "5324:1:WHEN MATCHED")]
    [DataRow("merge t using u on t.a = u.a when matched then delete when matched and u.d = 1 then update set a = 2 when not matched by source and t.x1 = 1 then delete;", "207:1:x1 5324:1:WHEN MATCHED")]
    [DataRow("merge t using u on t.a = u.a\nwhen matched then delete\nwhen matched and u.d = 1 then update set a = 1, a = 2\nwhen not matched by source then delete\nwhen not matched by source and t.b = 1 then update set b = 2;", "5324:4:WHEN NOT MATCHED BY SOURCE 5324:2:WHEN MATCHED 264:1:a")]
    [DataRow("merge t using u on t.a = u.a when matched then update set a = u.x1, a = 3;", "264:1:a")]
    [DataRow("merge t using u on t.a = u.a when matched then update set a = u.x1 output x2;", "207:1:x1")]
    [DataRow("merge t using u on t.a = u.a when matched then update set a = 1, a = 2 when not matched then insert (a, a) values (1, u.x1);", "207:1:x1 264:1:a 264:1:a")]
    [DataRow("merge t using u on t.a = u.a when matched then update set a = 1, a = 2, a = 3, b = 1, b = 2;", "264:1:a 264:1:a 264:1:b")]
    [DataRow("merge t using u on t.a = u.a when matched then update set x1 = 1, a = 2, a = 3;", "207:1:x1 264:1:a")]
    [DataRow("merge t using u on t.a = u.a when matched then update set t.a = 1, x.b = 2, a = 3;", "4104:1:x.b")]
    [DataRow("merge t using u on t.a = u.a when matched then update set a = 1, a = 2, x.b = 3;", "4104:1:x.b 264:1:a")]
    [DataRow("merge t using u on t.a = u.a when matched then update set x.b = 1, a = 2, a = 3 when not matched then insert (a, a) values (1, 2);", "4104:1:x.b")]
    [DataRow("merge t using u on t.a = u.a when matched then delete when matched and u.d = 1 then update set a = 2 when not matched then insert (a) values (1, 1);", "110:1: 5324:1:WHEN MATCHED")]
    [DataRow("merge t using u on t.a = u.a\nwhen matched then delete\nwhen matched and u.d = 1 then update set x1 = 2\nwhen not matched then insert values (1);", "213:1: 5324:2:WHEN MATCHED")]
    [DataRow("update t set a = 1, a = x1", "207:1:x1 264:1:a")]
    [DataRow("update t set a = 1, a = 3 where x1 = 1", "207:1:x1")]
    [DataRow("update t set a = 1, a = 3 output x1", "207:1:x1 264:1:a")]
    [DataRow("update t set a = 1, x2 = 2, a = x1", "207:1:x2")]
    [DataRow("insert t (a, a) values (x1, 1)", "207:1:x1")]
    [DataRow("select x1 from t; merge t using u on t.a = u.a when matched then delete when matched and u.d = 1 then update set a = 1;", "207:1:x1 5324:1:WHEN MATCHED")]
    [DataRow("merge t using u on t.a = u.a when matched then delete when matched and u.d = 1 then update set a = 1; select x1 from t;", "5324:1:WHEN MATCHED")]
    public void ClauseOrderAndRepeatedColumns_ReportAfterTheNames(string statement, string expected)
        => AreEqual(expected, Report(statement));

    /// <summary>
    /// A CHECK reports every name its table can't answer, once per occurrence
    /// and across all of a CREATE TABLE's checks, a foreign qualifier as Msg
    /// 4104 (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter table t add constraint ck check (x1 > 0 and a > 0 and x2 < 1)", "207:1:x1 207:1:x2")]
    [DataRow("alter table t add constraint ck check (x1 + x1 > 0)", "207:1:x1 207:1:x1")]
    [DataRow("alter table t add constraint ck check (t.x1 > 0 and zz.a > 0)", "207:1:x1 4104:1:zz.a")]
    [DataRow("create table w (p int check (x1 > 0), q int, constraint c2 check (x2 > q))", "207:1:x1 207:1:x2")]
    public void CheckConstraint_ReportsEveryName(string statement, string expected)
        => AreEqual(expected, Report(statement));

    /// <summary>An explicit value for a rowversion column reports with a ragged VALUES list's refusal.</summary>
    [TestMethod]
    public void ExplicitTimestamp_ReportsWithRaggedValues()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table r (a int, ts rowversion)");
        AreEqual("273:1: 10709:1:", Render(Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery("insert r (a, ts) values (1, 2), (3)"))));
    }

    /// <summary>A module body reports its statements' whole reports, attributed to the module.</summary>
    [TestMethod]
    [DataRow("create proc p as\nselect x1,\nx2 from t\nwhere x3 = 1", "207:4:x3 207:2:x1 207:3:x2", "p")]
    [DataRow("create view v as select x1, x2 from t where x3 = 1", "207:1:x3 207:1:x1 207:1:x2", "v")]
    [DataRow("create function f() returns int as begin return (select x1 from t where x2 = 1) end", "207:1:x2 207:1:x1", "f")]
    [DataRow("create function f2() returns table as return select x1, x2 from t where x3 = 1", "207:1:x3 207:1:x1 207:1:x2", "f2")]
    public void ModuleBody_ReportsEveryBinderError(string statement, string expected, string module)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Setup);
        var ex = Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery(statement));
        AreEqual(expected, Render(ex));
        IsTrue(ex.Errors.All(error => error.Procedure == module));
    }

    /// <summary>An IF condition reports its own errors, then its branches theirs.</summary>
    [TestMethod]
    public void IfCondition_ReportsBeforeItsBranches()
        => AreEqual("207:1:x1 207:2:x2 207:4:x3", Report("if exists (select x1 from t)\nselect x2 from t\nelse\nselect x3 from t"));

    /// <summary>Every statement of a batch reports, the statements' reports in order.</summary>
    [TestMethod]
    public void EveryStatement_OfTheBatchReports()
        => AreEqual("207:1:x1 207:2:x2 207:2:x3", Report("select x1 from t where b = 1\nselect x2, x3 from u"));

    /// <summary>
    /// A statement that binds only when it runs — its table is created by the
    /// same batch — reports its whole report then, and ends the batch.
    /// </summary>
    [TestMethod]
    public void DeferredStatement_ReportsWhenItRuns()
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        var printed = new List<string>();
        ((SimulatedDbConnection)connection).InfoMessage += (_, e) => printed.AddRange(e.Errors.Select(static error => error.Message));
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("create table t2 (a int);\nselect x1, x2\nfrom t2\nwhere x3 = 1;\nprint 'after'").ExecuteNonQuery());
        AreEqual("207:2:x3 207:2:x1 207:2:x2", Render(ex));
        IsEmpty(printed);
    }

    /// <summary>
    /// A CATCH around a dynamic batch that fails to compile reads the report's
    /// first error, where an error raised as several at run time shows its last.
    /// </summary>
    [TestMethod]
    [DataRow("select x1 from t where x2 = 1", "207 Invalid column name 'x2'.")]
    [DataRow("select zz.a, x1 from t", "4104 The multi-part identifier \"zz.a\" could not be bound.")]
    [DataRow("select x1 from t; select x2 from t", "207 Invalid column name 'x1'.")]
    [DataRow("select a from t group by b order by x1", "8120 Column 't.a' is invalid in the select list because it is not contained in either an aggregate function or the GROUP BY clause.")]
    public void TryCatch_ReadsTheReportsFirstError(string dynamicBatch, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"""
            {Setup}
            begin try exec('{dynamicBatch}') end try
            begin catch select cast(error_number() as varchar) + ' ' + error_message() end catch
            """));

    [TestMethod]
    public void DynamicBatch_ReportsEveryError()
        => AreEqual("207:1:x2 207:1:x1", Report("exec('select x1 from t where x2 = 1')"));

    private const string TypedSetup = """
        create table tt (a int, s varchar(10), d date, tx text, g uniqueidentifier, b varbinary(10),
            cs varchar(10) collate Latin1_General_CS_AS, ci varchar(10) collate Latin1_General_CI_AS);
        create table uu (c int, e int);
        """;

    /// <summary><see cref="Report"/> over the typed tables, whose columns meet every type check.</summary>
    private static string TypedReport(string statement)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(TypedSetup);
        return Render(Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery(statement)));
    }

    /// <summary>
    /// A type check other than an illegal explicit conversion reports where it
    /// sits and binding goes on past it, but only while nothing ahead of it has
    /// failed — so a statement reports at most one, and none behind a name
    /// error (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select a + d, x1 from tt", "206:1: 207:1:x1")]
    [DataRow("select x1, a + d from tt", "207:1:x1")]
    [DataRow("select a + d, a + d from tt", "206:1:")]
    [DataRow("select x1 from tt where a = d", "206:1: 207:1:x1")]
    [DataRow("select a from tt where a = d and x2 = 1", "206:1: 207:1:x2")]
    [DataRow("select a from tt where x2 = 1 and a = d", "207:1:x2")]
    [DataRow("select x1 from tt where x2 = d", "207:1:x2 207:1:x1")]
    [DataRow("select x1, (select a + d from tt t2) from tt", "207:1:x1")]
    [DataRow("select case when tx = s then 1 end, x1 from tt", "402:1: 207:1:x1")]
    [DataRow("select case when cs = ci then 1 end, x1 from tt", "468:1:Latin1_General_CI_AS 207:1:x1")]
    [DataRow("select sum(s), x1 from tt", "8117:1: 207:1:x1")]
    [DataRow("select x1 from tt where sum(s) is null", "8117:1: 207:1:x1")]
    [DataRow("select substring(g, 1, 1), x1 from tt", "8116:1: 207:1:x1")]
    [DataRow("select a + d, s from tt group by a", "206:1: 8120:1:tt.d")]
    [DataRow("select x1 from tt group by a + d", "206:1: 207:1:x1")]
    [DataRow("select a from tt group by a having a = max(d) and x1 = 1", "206:1: 207:1:x1")]
    [DataRow("select a from tt order by a + d, x1", "206:1: 207:1:x1")]
    [DataRow("select x1 from tt join uu on tt.a = tt.d and uu.zz = 1", "206:1: 207:1:zz 207:1:x1")]
    [DataRow("select a + d, cast(d as int), x1 from tt", "206:1: 207:1:x1")]
    [DataRow("select cast(d as int), a + d, x1 from tt", "529:1:")]
    [DataRow("delete tt where a = d and x1 = 1", "206:1: 207:1:x1")]
    [DataRow("insert uu (c, e) select a + d, x1 from tt", "206:1: 207:1:x1")]
    public void TypeCheck_ReportsWhereItSitsAndBindingGoesOn(string statement, string expected)
        => AreEqual(expected, TypedReport(statement));

    /// <summary>
    /// Whether a written value suits its target is checked once every value has
    /// bound, and only when nothing failed (probed 2026-09-28).
    /// </summary>
    [TestMethod]
    [DataRow("update tt set a = d, s = x1", "207:1:x1")]
    [DataRow("update tt set b = d, s = x1", "207:1:x1")]
    [DataRow("insert uu (c, e) select d, x1 from tt", "207:1:x1")]
    [DataRow("insert uu (c, e) values (cast(getdate() as date), x1)", "207:1:x1")]
    [DataRow("update tt set a = d", "206:1:")]
    public void AssignmentCheck_FollowsEveryValue(string statement, string expected)
        => AreEqual(expected, TypedReport(statement));

    /// <summary>
    /// An aggregate standing where real refuses one reports among the names,
    /// unless a name error sorts ahead of it (probed 2026-09-28).
    /// </summary>
    [TestMethod]
    [DataRow("update tt set a = max(a), s = x1", "157:1: 207:1:x1")]
    [DataRow("update tt set s = x1, a = max(a)", "207:1:x1")]
    [DataRow("update tt set a = max(a) where count(*) > 0 and x1 = 1", "147:1: 207:1:x1")]
    [DataRow("select x1 from tt join uu on count(*) = 1", "1015:1: 207:1:x1")]
    [DataRow("select a from tt join uu on count(*) = 1 and uu.zz = 1", "1015:1: 207:1:zz")]
    [DataRow("select (select max(tt.a + uu.c) from uu), x1 from tt", "8124:1: 207:1:x1")]
    [DataRow("select x1, (select max(tt.a + uu.c) from uu) from tt", "207:1:x1")]
    [DataRow("select x.m, x1 from tt cross apply (select max(tt.a) m from uu) x", "4101:1: 207:1:x1")]
    [DataRow("insert uu values (max(1), x1)", "5310:1: 207:1:x1")]
    public void AggregatePlacement_ReportsAmongTheNames(string statement, string expected)
        => AreEqual(expected, TypedReport(statement));

    /// <summary>
    /// A NOT MATCHED clause's condition reads only its own side of a MERGE, and
    /// its action misses there with the ordinary binder errors; real binds the
    /// MATCHED conditions, then the NOT MATCHED, then the NOT MATCHED BY SOURCE
    /// ones, whatever order they are written in (probed 2026-09-28).
    /// </summary>
    [TestMethod]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source and tt.a = 1 then delete;", "5334:1:tt.a")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source and s = 'x' then delete;", "5334:1:s")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source and tt.a = 1 and x9 = 1 then delete;", "5334:1:tt.a 5334:1:x9")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source and uu.zz = 1 then delete;", "207:1:zz")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source and exists (select 1 where tt.a = 1) then delete;", "5334:1:tt.a")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source then update set e = tt.a;", "4104:1:tt.a")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source then update set e = a;", "207:1:a")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched and uu.e = 1 then insert values (tt.a, 0);", "5333:1:uu.e")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched and e = 1 then insert values (tt.a, 0);", "5333:1:e")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched then insert values (uu.e, 0);", "4104:1:uu.e")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source and tt.a = 1 then delete when not matched and uu.e = 1 then insert values (tt.a, 0);", "5333:1:uu.e 5334:1:tt.a")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source and x8 = 1 then delete when matched and x9 = 1 then delete;", "207:1:x9 5334:1:x8")]
    [DataRow("merge uu using tt on uu.c = tt.a when not matched by source then update set e = x8 when matched and x9 = 1 then delete;", "207:1:x9 207:1:x8")]
    public void MergeClauseScope_BindsEachSideAlone(string statement, string expected)
        => AreEqual(expected, TypedReport(statement));

    /// <summary>
    /// A PIVOT binds its aggregate's operand, then its FOR column, then its
    /// grouping columns' comparability; an UNPIVOT every listed column. Past a
    /// miss, nothing more binds against the rotated source (probed 2026-09-28).
    /// </summary>
    [TestMethod]
    [DataRow("select * from tt pivot (sum(x1) for x2 in ([1])) p", "207:1:x1 207:1:x2 488:1:tx")]
    [DataRow("select x3 from tt pivot (sum(x1) for x2 in ([1])) p", "207:1:x1 207:1:x2 488:1:tx")]
    [DataRow("select * from tt pivot (sum(a) for x2 in ([1])) p", "207:1:x2 488:1:tx")]
    [DataRow("select * from tt unpivot (v for k in (x1, x2)) p", "207:1:x1 207:1:x2")]
    public void Rotation_ReportsEveryName(string statement, string expected)
        => AreEqual(expected, TypedReport(statement));

    /// <summary>
    /// A write through a view real can't write through refuses the view only
    /// once the statement's names have bound: a DELETE after its FROM and
    /// WHERE names, an UPDATE never beside them, an INSERT after its source's
    /// and column list's — and an INSERT whose source failed through any view,
    /// not a CTE, is Msg 4406. Neither reads its OUTPUT clause (probed
    /// 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("delete va where x1 = 1 and x2 = 2", "207:1:x1 207:1:x2 4403:1:va")]
    [DataRow("delete va output deleted.x3 where x1 = 1", "207:1:x1 4403:1:va")]
    [DataRow("delete va\nfrom va join t on x1 = 1\nwhere x2 = 1", "207:2:x1 207:3:x2 4403:1:va")]
    [DataRow("delete v from va v where x1 = 1", "207:1:x1 4403:1:v")]
    [DataRow("delete vj where x1 = 1", "207:1:x1 4405:1:vj")]
    [DataRow("delete va where a = 1", "4403:1:va")]
    [DataRow("update va set a = 1 where x1 = 1", "207:1:x1")]
    [DataRow("update va set x1 = 1 where x2 = 1", "207:1:x2")]
    [DataRow("update va set n = x1", "4406:1:va")]
    [DataRow("update va set a = 1 output inserted.x5 where x1 = 1", "207:1:x1")]
    [DataRow("update v set a = 1 from va v where x1 = 1", "207:1:x1")]
    [DataRow("update va set a = 1 where a = 1", "4403:1:va")]
    [DataRow("insert va (a) select x3 from t where x4 = 1", "207:1:x4 207:1:x3 4406:1:va")]
    [DataRow("insert va (x9) values (1)", "207:1:x9 4403:1:va")]
    [DataRow("insert va (x9) select x3 from t", "207:1:x3 207:1:x9 4406:1:va")]
    [DataRow("insert va (x1, x2) select x3 from t", "120:1:")]
    [DataRow("insert va (a) output inserted.x5 values (x6)", "207:1:x6 4406:1:va")]
    [DataRow("insert va (a) values (1, 2)", "4403:1:va")]
    [DataRow("insert vs (a) values (x1)", "207:1:x1 4406:1:vs")]
    [DataRow("insert vs (a) values (x1, 2)", "207:1:x1 4406:1:vs")]
    [DataRow("insert vs (a) select a from t where x1 = 1", "207:1:x1 4406:1:vs")]
    [DataRow("insert vs (a, a) values (x1, 1)", "207:1:x1 4406:1:vs")]
    [DataRow("insert vs (c) values (x1)", "207:1:x1 4406:1:vs")]
    [DataRow("insert vj (a, d) values (x1, 1)", "207:1:x1 4406:1:vj")]
    [DataRow("insert vj (a) values (x1)", "207:1:x1 4406:1:vj")]
    [DataRow("insert vj (a, d) values (1, 1)", "4405:1:vj")]
    [DataRow("with c as (select a from t) insert c (a) values (x1)", "207:1:x1")]
    [DataRow("with c as (select a, count(*) n from t group by a) insert c (a) values (x1)", "207:1:x1")]
    [DataRow("with c as (select a, count(*) n from t group by a) delete c where x1 = 1", "207:1:x1 4403:1:c")]
    public void ViewWriteRefusal_FollowsTheNames(string statement, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Setup);
        _ = simulation.ExecuteNonQuery("create view va as select a, count(*) n from t group by a");
        _ = simulation.ExecuteNonQuery("create view vj as select t.a, u.d from t join u on t.a = u.d");
        _ = simulation.ExecuteNonQuery("create view vs as select a, b + 1 c from t");
        AreEqual(expected, Render(Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery(statement))));
    }

    /// <summary>
    /// A write through a partitioned view, or a UNION ALL view failing the
    /// partitioning rules, reports the statement's names and none of the
    /// view's refusals — save TOP and OUTPUT, which follow the names, and the
    /// Msg 4406 of an INSERT whose source failed (probed 2026-10-19 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("delete pv from pv join t1 on x1 = 1", "207:1:x1")]
    [DataRow("delete pv from pv join t1 on t1.id = pv.id", "4439:1:zz.dbo.pv")]
    [DataRow("update pv set v = 1 from pv join t2 on x1 = 1", "207:1:x1")]
    [DataRow("update vu set a = x1", "207:1:x1")]
    [DataRow("update vu set a = 1", "4442:1:zz.dbo.vu")]
    [DataRow("delete top (1) pv where x1 = 1", "207:1:x1 417:1:")]
    [DataRow("delete pv output deleted.x2 where x1 = 1", "207:1:x1 489:1:pv")]
    [DataRow("insert pv (id, v) values (x1, 1)", "207:1:x1 4406:1:pv")]
    [DataRow("insert pv (id) values (x1)", "207:1:x1 4406:1:pv")]
    [DataRow("insert pv (id) values (1)", "4448:1:zz.dbo.pv")]
    [DataRow("insert pv (id, x9) values (1, 1)", "207:1:x9")]
    [DataRow("insert pv (id, v) output inserted.x3 values (x1, 1)", "207:1:x1 4406:1:pv")]
    [DataRow("insert vu (a) values (x1)", "207:1:x1 4406:1:vu")]
    public void PartitionedViewWrite_ReportsTheNames(string statement, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create database zz");
        _ = simulation.ExecuteNonQuery("use zz; create table t (a int, b int); create table t1 (id int primary key check (id < 10), v int); create table t2 (id int primary key check (id >= 10), v int);");
        _ = simulation.ExecuteNonQuery("use zz; exec ('create view pv as select id, v from t1 union all select id, v from t2'); exec ('create view vu as select a from t union all select b from t');");
        AreEqual(expected, Render(Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery("use zz; " + statement))));
    }
    [TestMethod]
    [DataRow("create table x1 (x xml(nosuch1)); create table x2 (x xml(nosuch2)); select x1 from t", "6314:1:nosuch1")]
    [DataRow("select x1 from t; create table x3 (x xml(nosuch1)); select x2 from t", "207:1:x1 6314:1:nosuch1")]
    [DataRow("create table x1 (a int primary key (nocol)); create table x2 (a int, b as nocol2)", "1911:1:nocol 1750:1:")]
    [DataRow("create table x1 (x xml(nosuch1)); declare @b xml(nosuch2)", "6314:1:nosuch2")]
    public void CreateTableErrorEndsTheReport(string statement, string expected) => AreEqual(expected, Report(statement));

    [TestMethod]
    public void ModuleBodyCreateTableBindsWhenTheModuleRuns()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Setup);
        AreEqual("207:1:x2", Render(Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery(
            "create procedure p0 as create table x1 (a int, b as x1); create table x2 (x xml(nosuch)); select x2 from t"))));
        _ = simulation.ExecuteNonQuery("create procedure p as print 'ran'; create table x1 (a int, b as nocol); create table x2 (x xml(nosuch)); create table x3 (a int, b as nocol2)");
        AreEqual("caught 207", simulation.ExecuteScalar("""
            begin try exec p end try begin catch select 'caught ' + ltrim(error_number()) end catch
            """));
        AreEqual("207:1:nocol 6314:1:nosuch", Render(Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery("exec p"))));
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.tables where name like 'x_'"));
        AreEqual("448:1:nosuchcoll", Render(Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery(
            "create procedure p2 as create table x4 (a varchar(10) collate nosuchcoll)"))));
    }
    [TestMethod]
    [DataRow("declare @x xml = '<a/>'; select x1 from t; select @x.value('/a', 'int'); select x2 from t", "207:1:x1 2389:1:value()")]
    [DataRow("declare @x xml = '<a/>'; select @x.value('/a', 'int'); select @x.value('/b', 'int')", "2389:1:value()")]
    [DataRow("declare @x xml = '<r/>'; set @x.modify('replace value of (/r)[1] with 2'); set @x.modify('replace value of /r/text() with 2')", "2356:1:replace value of")]
    public void XQueryCompileErrorEndsTheReport(string statement, string expected) => AreEqual(expected, Report(statement));

    /// <summary>An OUTPUT to the client of a triggered target ends the report (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    public void OutputOfATriggeredTargetEndsTheReport()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table w (id int, v int)", "create trigger tw on w after insert as return");
        AreEqual("334:1:w", Render(Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery("insert w output inserted.id values (1, 1); insert w output inserted.id values (2, 1); select nosuch from w"))));
    }
}
