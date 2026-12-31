using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The order a filter evaluates the tests its ANDs join in, which shows in
/// whether one that would raise is reached: every answer and error here is real's
/// (probed 2026-12-26 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class FilterOrderTests
{
    private static Simulation Rows()
    {
        var simulation = new Simulation();
        // Every x / o divides by zero and no v is a number; y is 5 in each row and n 7 or NULL.
        _ = simulation.ExecuteNonQuery("""
            create table t (x int not null, y int not null, z int not null, n int null, o int not null, v varchar(10) not null, dt datetime not null);
            insert t values (3, 5, 5, 7, 0, 'abc', '2020-01-01'), (4, 5, 6, null, 0, 'abd', '2020-01-02');
            create table p (id int not null primary key, k int not null);
            insert p values (3, 1), (4, 2);
            create table s (id int not null primary key, u int not null unique, x int not null, o int not null);
            insert s values (3, 3, 3, 0), (4, 4, 4, 0)
            """);
        return simulation;
    }

    private static void Answers(string expected, string query) => AreEqual(expected, $"{Rows().ExecuteScalar(query)}", query);

    private static void Raises(int number, string query) => AreEqual(number, Throws<SimulatedSqlException>(() => Rows().ExecuteScalar(query), query).Number, query);

    /// <summary>
    /// What a <c>CASE</c>'s condition costs, against a conversion inside a list
    /// of its own cost, which run as written (probed 2026-12-31 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("iif(isnumeric(w) = 1, 1, 0) = 1")]
    [DataRow("case when isnumeric(w) = 1 then 1 else 0 end = 1")]
    [DataRow("case isnumeric(w) when 1 then 1 else 0 end = 1")]
    public void AGuardOfAListsCost_GuardsItWrittenFirst(string guard)
    {
        const string Setup = "create table g (id int, w varchar(9), ok int); insert g values (1, '5', 1), (2, 'n/a', 0), (3, '6', 1); ";
        AreEqual(2, new Simulation().ExecuteScalar(Setup + $"select count(*) from g where {guard} and cast(w as int) in (5, 6)"));
        _ = new Simulation().AssertSqlError(Setup + $"select count(*) from g where cast(w as int) in (5, 6) and {guard}", 245);
        _ = new Simulation().AssertSqlError(Setup + $"select count(*) from g where {guard} and cast(w as int) > 1", 245);
    }

    /// <summary>One that compares a number with a literal comes before the list, wherever written (probed 2026-12-31 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("iif(ok = 1, 1, 0) = 1")]
    [DataRow("case when ok <> 0 then 1 end = 1")]
    [DataRow("case when ok > 0 then 1 end is not null")]
    [DataRow("case ok when 0 then 0 else 1 end = 1")]
    [DataRow("nullif(ok, 0) = 1")]
    public void AGuardComparingANumber_ComesBeforeAListOfItsCost(string guard)
    {
        const string Setup = "create table g (id int, w varchar(9), ok int); insert g values (1, '5', 1), (2, 'n/a', 0), (3, '6', 1); ";
        AreEqual(2, new Simulation().ExecuteScalar(Setup + $"select count(*) from g where {guard} and cast(w as int) in (5, 6)"));
        AreEqual(2, new Simulation().ExecuteScalar(Setup + $"select count(*) from g where cast(w as int) in (5, 6) and {guard}"));
        AreEqual(2, new Simulation().ExecuteScalar(Setup + $"select count(*) from g where (cast(w as int) = 5 or cast(w as int) = 6) and {guard}"));
    }

    // Each costs no more than the division, two operands' worth.
    [TestMethod]
    [DataRow("y = 99")]
    [DataRow("y <> 5")]
    [DataRow("y between 97 and 99")]
    [DataRow("y not in (5, 6)")]
    [DataRow("not (y = 5 or y = 6)")]
    [DataRow("y is null")]
    [DataRow("y = 99.5")]
    [DataRow("abs(y) = 99")]
    [DataRow("-y = 99")]
    [DataRow("cast(y as bigint) = 99")]
    [DataRow("y = 99e0")]
    [DataRow("v = N'q'")]
    [DataRow("len(v) = 99")]
    [DataRow("ltrim(v) = 'q'")]
    public void CheaperTest_ComesFirstWhereverWritten(string test)
    {
        Answers("0", $"select count(*) from t where {test} and x / o = 1");
        Answers("0", $"select count(*) from t where x / o = 1 and {test}");
    }

    [TestMethod]
    [DataRow("y + 1 = 99")]
    [DataRow("isnull(n, 0) = 99")]
    [DataRow("year(dt) = 1999")]
    [DataRow("right(v, 1) = 'q'")]
    public void EqualCosts_KeepTheWrittenOrder(string test)
    {
        Answers("0", $"select count(*) from t where {test} and x / o = 1");
        Raises(8134, $"select count(*) from t where x / o = 1 and {test}");
    }

    [TestMethod]
    [DataRow("v like 'q%'")]
    [DataRow("v not like 'a%'")]
    [DataRow("(y = 99 or v = 'q')")]
    [DataRow("y in (97, 98)")]
    [DataRow("y + 1 + 1 = 99")]
    [DataRow("y + 1.5 = 99")]
    [DataRow("round(y, 0) = 99")]
    [DataRow("substring(v, 1, 1) = 'q'")]
    [DataRow("coalesce(n, 0) = 99")]
    [DataRow("case when y = 5 then 1 else 2 end = 99")]
    [DataRow("concat(v, 'x') = 'q'")]
    [DataRow("exists (select 1 from p where p.id = t.y)")]
    [DataRow("x in (select k + 90 from p)")]
    public void DearerTest_ComesAfterWhereverWritten(string test)
    {
        Raises(8134, $"select count(*) from t where {test} and x / o = 1");
        Raises(8134, $"select count(*) from t where x / o = 1 and {test}");
    }

    [TestMethod]
    public void PatternNoGuardForAConversion()
    {
        Raises(245, "select count(*) from t where v like '[0-9]%' and cast(v as int) > 5");
        Raises(245, "select count(*) from t where v in ('1', '2') and cast(v as int) > 5");
        Answers("0", "select count(*) from t where v like '[0-9]%' and try_cast(v as int) > 5");
        Answers("0", "select count(*) from t where case when v like '[0-9]%' then cast(v as int) end > 5");
    }

    [TestMethod]
    [DataRow("select count(*) from t join p on p.id = t.x and t.x / t.o = 1 and t.y = 99")]
    [DataRow("select count(*) from t join p on p.id = t.x where t.x / t.o = 1 and t.y = 99")]
    [DataRow("select count(*) from t, p where t.x / t.o = 1 and p.id = t.x and t.y = 99")]
    [DataRow("select count(*) from (select x, y, o from t) d where x / o = 1 and abs(y) = 99")]
    [DataRow("select count(*) from (select x, y, o from t where abs(y) = 99) d where x / o = 1")]
    [DataRow("with d as (select distinct x, y, o from t) select count(*) from d where x / o = 1 and abs(y) = 99")]
    [DataRow("delete t where x / o = 1 and y = 99; select count(*) - 2 from t")]
    [DataRow("update t set z = 0 where x / o = 1 and y = 99; select count(*) from t where z = 0")]
    [DataRow("update t set z = 0 from t join p on p.id = t.x and t.x / t.o = 1 and t.y = 99; select count(*) from t where z = 0")]
    [DataRow("merge p using t on t.x / t.o = 1 and p.id = t.x and t.y = 99 when matched then update set k = 0; select count(*) from p where k = 0")]
    public void EveryFilter_IsOrdered(string query) => Answers("0", query);

    [TestMethod]
    [DataRow("select count(*) from t join p on p.id = t.x where t.v like 'q%' and t.x / t.o = 1")]
    [DataRow("select count(*) from t cross join p where t.v like 'q%' and t.x / t.o = 1")]
    [DataRow("select count(*) from (select x, y, o, v from t where v like 'q%') d where x / o = 1")]
    [DataRow("select count(*) from (select x, y, o, v from t) d where v like 'q%' and x / o = 1")]
    public void DearerTest_IsNoGuardAcrossAJoinOrABody(string query) => Raises(8134, query);

    // A test the enclosing query makes comes first of two that cost the same.
    [TestMethod]
    public void BodysTest_ComesAfterTheEnclosingQuerysOfItsCost()
    {
        Answers("0", "select count(*) from (select y, v from t where cast(v as int) = 1) d where abs(y) = 99");
        Raises(245, "select count(*) from (select y, v from t where abs(y) = 99) d where cast(v as int) = 1");
    }

    private const string Bodies = """
        create table g (x int not null, d int not null, v varchar(5) not null);
        insert g values (10, 2, '7'), (10, 0, 'a');
        create table k (k int not null, s varchar(5) null);
        insert k values (5, 'a'), (7, 'b'), (3, 'c');
        create table w (k int not null);
        insert w values (10), (7);

        """;

    // What a body computes a column by weighs in a test pushed onto the column.
    [TestMethod]
    [DataRow("select max(q) from (select x / d as q, count(*) c from g where d <> 0 group by x / d) b where q > 1", "5")]
    [DataRow("select max(q) from (select cast(v as int) as q, count(*) c from g where v <> 'a' group by cast(v as int)) b where q > 1", "7")]
    [DataRow("select max(k) from (select k from w union all select v from g where v <> 'a') b where k > 5", "10")]
    [DataRow("select max(b.c) from k join (select x / d as q, count(*) c from g where d <> 0 group by x / d) b on b.q = k.k", "1")]
    [DataRow("select max(b.c) from k join (select v, count(*) c from g where v like '[0-9]%' group by v) b on b.v = k.k", "1")]
    public void BodysGuard_ComesBeforeATestOfWhatItComputes(string query, string expected) => AreEqual(expected, $"{new Simulation().ExecuteScalar($"{Bodies}{query}")}");

    // A test that keeps rows from one that raises goes into the body with it, or keeps it out.
    [TestMethod]
    [DataRow("s is not null and k % 1000 <> 3")]
    [DataRow("k % 1000 <> 3 and s is not null")]
    [DataRow("not s = 'zz' and k - 3 <> 0")]
    [DataRow("s not like 'z%' and k - 3 <> 0")]
    [DataRow("s not in ('y', 'z') and k - 3 <> 0")]
    public void TestsMoveIntoABodyTogether(string where) =>
        AreEqual("5", $"{new Simulation().ExecuteScalar($"{Bodies}select max(x) from (select distinct k, s, 10 / (k - 3) as x from k) b where {where}")}");

    [TestMethod]
    public void TestLeftOutOfABody_KeepsOutTheOnesItGuards() =>
        Answers("0", "select count(*) from (select x, y + 0 as y, o from t) d where y = 99 and x / o = 1");

    // ROUND answers for a NULL third argument, so a NULL-extended row can pass a test of it.
    [TestMethod]
    public void RoundsThirdArgument_StaysAboveAnOuterJoin() =>
        AreEqual(1, new Simulation().ExecuteScalar("""
            create table a (k int); insert a values (1), (2);
            create table b (k int, n int); insert b values (1, 1), (2, 0);
            select count(*) from a left join (select k, n from b) d on d.k = a.k where round(5.5, 0, d.n) > 5
            """));

    // Real compares a union's column in the union's type, and reads its text in it, whatever its branch's is.
    [TestMethod]
    [DataRow("int", "7", "varchar(5)", "'7'", "k = '07'", 2)]
    [DataRow("int", "10", "varchar(5)", "'8'", "k in ('07', '08')", 1)]
    [DataRow("int", "7", "varchar(5)", "'8'", "k between '05' and '09'", 2)]
    [DataRow("int", "7", "varchar(5)", "'7'", "k % 1000 = '07'", 2)]
    [DataRow("int", "7", "decimal(9, 2)", "7", "k = '7.0'", 2)]
    [DataRow("char(2)", "'a'", "char(5)", "'b'", "k like 'a____'", 1)]
    [DataRow("char(2)", "'a'", "char(5)", "'b'", "replace(k, ' ', '_') = 'a____'", 1)]
    [DataRow("char(2)", "'a'", "char(5)", "'a'", "k = 'a'", 2)]
    [DataRow("decimal(9, 2)", "7", "decimal(9, 4)", "7", "k like '%.0000'", 2)]
    [DataRow("decimal(9, 2)", "7", "decimal(9, 4)", "7", "len(k) = 6", 2)]
    [DataRow("datetime2(0)", "'2024-01-01'", "datetime2(7)", "'2024-01-01'", "k like '%.0000000'", 2)]
    [DataRow("varchar(9)", "'co-op'", "nvarchar(9)", "N'coop'", "k > 'cooo'", 2)]
    public void UnionsBranchOfAnotherType_IsReadInTheUnions(string first, string value, string second, string other, string where, int rows)
    {
        foreach (var (a, x, b, y) in new[] { (first, value, second, other), (second, other, first, value) })
        {
            AreEqual(rows, new Simulation().ExecuteScalar($"""
                create table a (k {a} not null primary key); insert a values ({x});
                create table b (k {b} not null primary key); insert b values ({y});
                select count(*) from (select k from a union all select k from b) s where {where}
                """));
        }
    }

    // A LIKE escaped by a column's NULL is one without an escape, and so TRUE of a NULL-extended row.
    [TestMethod]
    public void LikeEscapedByAColumn_StaysAboveAnOuterJoin() =>
        AreEqual(1, new Simulation().ExecuteScalar("""
            create table a (k int); insert a values (1);
            create table b (k int, e char(1)); insert b values (1, '!');
            declare @s varchar(9) = 'a!b';
            select count(*) from a left join (select k, e from b) d on d.k = a.k and d.k = 2 where @s like @s escape d.e
            """));

    [TestMethod]
    public void ConditionsButFilters_EvaluateAsWritten()
    {
        Raises(8134, "select max(case when x / o = 1 and y = 99 then 1 else 0 end) from t");
        Answers("0", "select max(case when y = 99 and x / o = 1 then 1 else 0 end) from t");
        Answers("0", "select max(iif(v like 'q%' and x / o = 1, 1, 0)) from t");
        Raises(8134, "declare @o int = 0; if 1 / @o = 1 and @o = 1 select 1");
        Raises(8134, "create table c (o int, check (1 / o = 1 and o = 1)); insert c values (0)");
        Raises(8134, "select count(*) from t where (x / o = 1 or y = 5)");
        Answers("2", "select count(*) from t where (y = 5 or x / o = 1)");
    }

    // Neither an UNKNOWN test nor a FALSE one goes on to the next.
    [TestMethod]
    public void UnknownTest_EndsTheFilter()
    {
        Answers("0", "select count(*) from t where x = 4 and n = 1 and x / o = 1");
        Answers("0", "select max(case when x = 4 and n = 1 and x / o = 1 then 1 else 0 end) from t");
        Answers("0", "select max(case when x = 4 and n between 1 and x / o then 1 else 0 end) from t");
        Raises(8134, "select count(*) from t where x = 4 and (n = 1 or x / o = 1)");
    }

    // A NOT IN is a <> for each element, the last first of those that cost the same.
    [TestMethod]
    public void NotIn_IsATestForEachElement()
    {
        Answers("0", "select count(*) from t where - x not in (- x, x / o)");
        Answers("0", "select count(*) from t where - x not in (x / o, - x)");
        Raises(8134, "select count(*) from t where x + 1 not in (x + 1, x / o)");
        Answers("0", "select count(*) from t where x + 1 not in (x / o, x + 1)");
    }

    // Real reads a <> as the two ranges it leaves over a table it seeks, which cost more than the division.
    [TestMethod]
    [DataRow("select count(*) from s where id = 3 and o <> 0 and x / o = 1")]
    [DataRow("select count(*) from s where x / o = 1 and o <> 0 and id = 3")]
    [DataRow("select count(*) from s where id in (3, 4) and not (o = 0) and x / o = 1")]
    [DataRow("select count(*) from s where id = 3 and o not in (0, 5) and x / o = 1")]
    [DataRow("select count(*) from s where id between 4 and 9 and o <> 0 and x / o = 1")]
    [DataRow("declare @i int = 3; select count(*) from s where id = @i and o <> 0 and x / o = 1")]
    [DataRow("select count(*) from s where u = 3 and o <> 0 and x / o = 1")]
    [DataRow("select count(*) from (select * from s) d where id = 3 and o <> 0 and x / o = 1")]
    [DataRow("select count(*) from t join s on s.id = t.x join s z on z.id = s.id where z.id = 3 and s.o <> 0 and s.x / s.o = 1")]
    [DataRow("select count(*) from s z where z.id = 3 and exists (select 1 from s where s.id = z.id and s.o <> 0 and s.x / s.o = 1)")]
    [DataRow("update s set x = 0 where id = 3 and o <> 0 and x / o = 1")]
    [DataRow("delete s where id = 3 and o <> 0 and x / o = 1")]
    public void NotEqual_IsNoGuardOverASeek(string query)
    {
        Raises(8134, query);
        Answers("", $"{query.Replace("o <> 0", "o > 0").Replace("not (o = 0)", "o > 0").Replace("o not in (0, 5)", "o > 0").Replace("count(*)", "nullif(count(*), 0)")}");
    }

    [TestMethod]
    [DataRow("where o <> 0 and x / o = 1")]
    [DataRow("where x < 9 and o <> 0 and x / o = 1")]
    [DataRow("where abs(id) = 3 and o <> 0 and x / o = 1")]
    [DataRow("where id = 3 and o <> 0 and coalesce(x / o, 0) = 1")]
    public void NotEqual_IsAGuardOverAScanOrADearerTest(string where) => Answers("0", $"select count(*) from s {where}");

    [TestMethod]
    [DataRow("sum(x) / min(o) = 1", "sum(x) = 9")]
    [DataRow("1 / min(o) = 1", "max(y) in (8, 9)")]
    [DataRow("1 / min(o) = 1", "count(*) = 77")]
    public void Having_ComparesAPlainAggregateLast(string dividing, string plain)
    {
        Raises(8134, $"select y from t group by y having {dividing} and {plain}");
        Raises(8134, $"select y from t group by y having {plain} and {dividing}");
    }

    [TestMethod]
    public void Having_ComputesAsWrittenAfterItsGroupingColumns()
    {
        Answers("", "select y from t group by y having sum(x) + 1 = 9 and 1 / min(o) = 1");
        Raises(8134, "select y from t group by y having 1 / min(o) = 1 and sum(x) + 1 = 9");
        Answers("", "select y from t group by y having 1 / min(o) = 1 and y = 9");
        Answers("", "select y from t group by x, y, o having x / o = 1 and y = 9");
    }

    [TestMethod]
    public void FilterOverATop_ComparesAPlainColumnLast()
    {
        Raises(8134, "select count(*) from (select top 5 x, y, o from t) d where y = 99 and x / o = 1");
        Answers("0", "select count(*) from (select top 5 x, y, o from t) d where y + 1 = 99 and x / o = 1");
        Raises(8134, "select count(*) from (select top 5 x, y, o from t) d where x / o = 1 and y + 1 = 99");
    }

    // A function on its left side runs once a row, though each bound or element is a test.
    [TestMethod]
    [DataRow("dbo.f(x) between y - 5 and y")]
    [DataRow("dbo.f(x) not in (y, z)")]
    public void Function_RunsOncePerRow(string test)
    {
        var simulation = Rows();
        _ = simulation.ExecuteNonQuery("create function f (@x int) returns int as begin declare @r int; select @r = k from p where id = @x; return @r end");
        AreEqual(2, simulation.ExecuteScalar($"select count(*) from t where {test}"));
        AreEqual(2L, simulation.ExecuteScalar("select user_seeks + user_scans from sys.dm_db_index_usage_stats where object_id = object_id('p')"));
    }

    // The weighing walks a chain of any length without recursing.
    [TestMethod]
    public void LongChain_IsWeighed() =>
        Answers("0", $"select count(*) from t where {string.Concat(Enumerable.Repeat("x + ", 1000))} x = 1 and y = 99");

    // An outer join's NULLs answer a test its WHERE makes of them, whichever rows a filter ahead of the join drops.
    [TestMethod]
    public void NullExtendedRow_IsNotFilteredAheadOfItsJoin() =>
        Answers("2", "select count(*) from t left join p on p.id = t.x + 9 where isnull(p.k, 5) + 0 = 5 and t.v like 'a%'");
}
