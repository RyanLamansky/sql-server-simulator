using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for <c>CROSS APPLY</c> and <c>OUTER APPLY</c>: the right
/// side is a correlated derived table re-executed per left-side row, with
/// the outer row's columns visible inside the inner SELECT's WHERE /
/// projection. CROSS APPLY drops outer rows whose lateral plan yields zero
/// rows; OUTER APPLY null-fills the right side. The shape EF Core 10 emits
/// for <c>SelectMany</c> over a filtered correlated child collection.
/// </summary>
[TestClass]
public sealed class ApplyTests
{
    private static DbConnection SeededBlogsPosts()
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table blogs (id int, title varchar(20))").ExecuteNonQuery();
        _ = connection.CreateCommand("create table posts (id int, blog_id int, title varchar(20), score int)").ExecuteNonQuery();
        _ = connection.CreateCommand("insert blogs values (1, 'A'), (2, 'B'), (3, 'C')").ExecuteNonQuery();
        // Blog 1: 3 posts. Blog 2: 1 low-score post. Blog 3: no posts.
        _ = connection.CreateCommand(
            "insert posts values " +
            "(1, 1, 'P1', 10), (2, 1, 'P2', 20), (3, 1, 'P3', 30), " +
            "(4, 2, 'P4', 5)").ExecuteNonQuery();
        return connection;
    }

    // === CROSS APPLY ===

    [TestMethod]
    public void CrossApply_FilteredChild_EmitsMatchingPairs()
    {
        // The shape EF Core 10 emits for SelectMany of a filtered nav.
        using var connection = SeededBlogsPosts();
        using var reader = connection.CreateCommand(
            "select p0.bt, p0.pt from blogs as b " +
            "cross apply (select b.title as bt, p.title as pt from posts as p " +
            "             where b.id = p.blog_id and p.score > 10) as p0").ExecuteReader();
        var rows = new List<(string, string)>();
        while (reader.Read())
            rows.Add((reader.GetString(0), reader.GetString(1)));
        CollectionAssert.AreEquivalent(new[] { ("A", "P2"), ("A", "P3") }, rows);
    }

    [TestMethod]
    public void CrossApply_ZeroMatches_DropsOuterRow()
    {
        // Blog 3 has no posts; CROSS APPLY drops it (INNER-style).
        using var connection = SeededBlogsPosts();
        var ids = new List<int>();
        using var reader = connection.CreateCommand(
            "select b.id from blogs as b " +
            "cross apply (select 1 as marker from posts as p where p.blog_id = b.id) as p0").ExecuteReader();
        while (reader.Read()) ids.Add(reader.GetInt32(0));
        CollectionAssert.AreEquivalent(new[] { 1, 1, 1, 2 }, ids);
    }

    [TestMethod]
    public void CrossApply_ExpressionOverOuterColumn()
    {
        // Probe #9 shape: lateral WHERE references outer column in arithmetic.
        using var connection = SeededBlogsPosts();
        var rows = new List<(string, int)>();
        using var reader = connection.CreateCommand(
            "select b.title, p0.score from blogs as b " +
            "cross apply (select p.score from posts as p " +
            "             where b.id = p.blog_id and p.score >= b.id * 5) as p0").ExecuteReader();
        while (reader.Read())
            rows.Add((reader.GetString(0), reader.GetInt32(1)));
        // Blog 1 (id=1, threshold=5): 10, 20, 30. Blog 2 (id=2, threshold=10): 5 fails.
        CollectionAssert.AreEquivalent(new[] { ("A", 10), ("A", 20), ("A", 30) }, rows);
    }

    [TestMethod]
    public void CrossApply_TopN_PerOuterRow()
    {
        // Top-2 posts by score per blog.
        using var connection = SeededBlogsPosts();
        var rows = new List<(int, string)>();
        using var reader = connection.CreateCommand(
            "select b.id, p0.title from blogs as b " +
            "cross apply (select top(2) p.title, p.score from posts as p " +
            "             where p.blog_id = b.id order by p.score desc) as p0").ExecuteReader();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetString(1)));
        CollectionAssert.AreEquivalent(new[] { (1, "P3"), (1, "P2"), (2, "P4") }, rows);
    }

    [TestMethod]
    public void CrossApply_NoOnPredicateAccepted()
    {
        // APPLY explicitly forbids ON; the inner WHERE provides correlation.
        // This test just confirms that APPLY without ON parses and runs.
        using var connection = SeededBlogsPosts();
        using var reader = connection.CreateCommand(
            "select b.id, p0.score from blogs as b " +
            "cross apply (select p.score from posts as p where p.blog_id = b.id) as p0 " +
            "order by b.id, p0.score").ExecuteReader();
        var rows = new List<(int, int)>();
        while (reader.Read()) rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        CollectionAssert.AreEqual(new[] { (1, 10), (1, 20), (1, 30), (2, 5) }, rows);
    }

    // === OUTER APPLY ===

    [TestMethod]
    public void OuterApply_ZeroMatches_NullFillsRight()
    {
        // Blog 3 has no posts; OUTER APPLY emits one NULL row for it.
        using var connection = SeededBlogsPosts();
        var rows = new List<(int Id, int? Score)>();
        using var reader = connection.CreateCommand(
            "select b.id, p0.score from blogs as b " +
            "outer apply (select p.score from posts as p where p.blog_id = b.id) as p0 " +
            "order by b.id, p0.score").ExecuteReader();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt32(1)));
        var expected = new List<(int Id, int? Score)> { (1, 10), (1, 20), (1, 30), (2, 5), (3, null) };
        CollectionAssert.AreEqual(expected, rows);
    }

    [TestMethod]
    public void OuterApply_AllOuterRowsAppearAtLeastOnce()
    {
        using var connection = SeededBlogsPosts();
        var ids = new HashSet<int>();
        using var reader = connection.CreateCommand(
            "select b.id from blogs as b " +
            "outer apply (select p.id from posts as p where p.blog_id = b.id and p.score > 999) as p0").ExecuteReader();
        while (reader.Read()) _ = ids.Add(reader.GetInt32(0));
        CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, ids.ToArray());
    }

    // === Chained APPLY ===

    [TestMethod]
    public void CrossApply_MultipleChained_CorrelateLeftToRight()
    {
        // Two APPLYs in a row: the second references both b and p0.
        // Blog 1 (scores 10, 20, 30): p0=10 → p1∈{10,20,30}; p0=20 → p1∈{20,30}; p0=30 → p1∈{30}.
        // Blog 2 (score 5): p0=5 → p1∈{5}. Blog 3 has no posts → no rows.
        using var connection = SeededBlogsPosts();
        var triples = new List<(int, int, int)>();
        using var reader = connection.CreateCommand(
            "select b.id, p0.score, p1.score from blogs as b " +
            "cross apply (select p.score from posts as p where p.blog_id = b.id) as p0 " +
            "cross apply (select q.score from posts as q where q.blog_id = b.id and q.score >= p0.score) as p1").ExecuteReader();
        while (reader.Read())
            triples.Add((reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)));
        CollectionAssert.AreEquivalent(
            new[] { (1, 10, 10), (1, 10, 20), (1, 10, 30), (1, 20, 20), (1, 20, 30), (1, 30, 30), (2, 5, 5) },
            triples);
    }

    // === Parser rejections ===

    [TestMethod]
    public void Apply_RejectsOnClause()
    {
        // CROSS APPLY ... ON ... is not valid syntax (no ON for APPLY).
        using var connection = SeededBlogsPosts();
        _ = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand(
                "select 1 from blogs as b " +
                "cross apply (select 1 from posts as p where p.blog_id = b.id) as p0 " +
                "on b.id = p0.id").ExecuteScalar());
    }

    /// <summary>
    /// A table after APPLY is a join with nothing to correlate: CROSS APPLY
    /// pairs every row, OUTER APPLY the same (probed 2026-10-02 against SQL
    /// Server 2025; EF Core emits <c>OUTER APPLY [t] AS [x]</c> for a nested
    /// SelectMany).
    /// </summary>
    [TestMethod]
    [DataRow("select count(*) from blogs as b cross apply posts as p", 12)]
    [DataRow("select count(*) from blogs as b outer apply dbo.posts p where p.blog_id = b.id", 4)]
    [DataRow("select count(*) from blogs b outer apply (select p.id from posts p outer apply blogs b2 where b2.id = b.id) q", 12)]
    public void Apply_OverATable_JoinsEveryRow(string query, int expected)
    {
        using var connection = SeededBlogsPosts();
        AreEqual(expected, connection.CreateCommand(query).ExecuteScalar());
    }

    [TestMethod]
    public void OuterApply_AsLeadingKeyword_RequiresApply()
    {
        // OUTER alone (without LEFT/RIGHT/FULL preceding) only forms OUTER APPLY.
        using var connection = SeededBlogsPosts();
        _ = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand(
                "select 1 from blogs as b outer join posts as p on b.id = p.blog_id").ExecuteScalar());
    }

    /// <summary>
    /// A subquery in a rowset function's or TVF's argument list under APPLY
    /// correlates to the left side, as a bare column argument does (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select j.value from t cross apply openjson((select t.n for json path)) j", "{\"n\":\"x,y\"}")]
    [DataRow("select string_agg(s.value, '|') from t cross apply string_split((select n from t t2 where t2.id = t.id), ',') s", "x|y")]
    [DataRow("select g.value from t cross apply generate_series((select t.id), 1) g", "1")]
    public void ASubqueryArgument_CorrelatesToTheLeftSide(string query, string expected)
        => Assert.AreEqual(expected, Convert.ToString(new Simulation().ExecuteScalar("create table t (id int, n varchar(5)); insert t values (1, 'x,y'); " + query), System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// A CROSS APPLY body's NOT NULL column stays NOT NULL in the result, while
    /// OUTER APPLY's NULL-filling makes it nullable (probed 2026-10-01 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("cross", false)]
    [DataRow("outer", true)]
    public void Apply_BodyColumnNullability(string apply, bool expected)
        => AreEqual(expected, new Simulation().ColumnNullability($"""
            create table an (id int not null, k int null);
            insert an values (1, 1);
            select x.id from an {apply} apply (select id from an a2 where a2.k = an.k) x
            """)[0]);
    /// <summary>
    /// An <c>ORDER BY</c> reading only the outer source sorts that source under
    /// the <c>APPLY</c>, as real's plan does, so the rows of the outer rows
    /// ranked ahead of a body's per-row error reach the reader before it; one
    /// reading a body column sorts above it and sends nothing (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select h.k, x.v from h cross apply (select top (h.g) v from u order by v) x order by h.k", "1:10,2:10,2:20")]
    [DataRow("select h.k, x.v from h cross apply (select top (h.g) v from u order by v) x order by h.k desc", "4:10")]
    [DataRow("select h.k, x.v from h outer apply (select top (h.g) v from u order by v) x order by h.k", "1:10,2:10,2:20")]
    [DataRow("select h.k, x.v from h cross apply (select top (h.g) v from u order by v) x order by h.g", "")]
    [DataRow("select h.k, x.v from h cross apply (select top (h.g) v from u order by v) x order by x.v", "")]
    public void PerRowTopError_StreamsTheRowsRankedAheadOfIt(string query, string expectedBeforeError)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table h (k int, g int); insert h values (1, 1), (2, 2), (3, null), (4, 1);
            create table u (v int); insert u values (10), (20), (30);
            """).ExecuteNonQuery();
        using var command = connection.CreateCommand(query);
        var read = new List<string>();
        var error = Throws<SimulatedSqlException>(() =>
        {
            using var reader = command.ExecuteReader();
            while (reader.Read())
                read.Add($"{reader.GetInt32(0)}:{reader.GetInt32(1)}");
        });
        AreEqual(1014, error.Number);
        AreEqual(expectedBeforeError, string.Join(",", read));
    }

    /// <summary>
    /// A parenthesized join group as an <c>APPLY</c>'s right side sees the row
    /// it is applied to, in its <c>ON</c>s, bodies and functions' arguments
    /// (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("a cross apply (b join c on c.k = b.k)", "1:10:100 1:11:100 1:20:200 1:20:201 2:10:100 2:11:100 2:20:200 2:20:201 3:10:100 3:11:100 3:20:200 3:20:201")]
    [DataRow("a cross apply (b join c on c.k = b.k and b.k = a.k)", "1:10:100 1:11:100 2:20:200 2:20:201")]
    [DataRow("a outer apply (b join c on c.k = b.k and b.k = a.k)", "1:10:100 1:11:100 2:20:200 2:20:201 3::")]
    [DataRow("a cross apply (b left join c on c.k = a.k and b.k = a.k)", "1:10:100 1:11:100 1:20: 1:50: 2:10: 2:11: 2:20:200 2:20:201 2:50: 3:10: 3:11: 3:20: 3:50:")]
    [DataRow("a cross apply (b right join c on c.k = b.k and a.x = 1)", "1::600 1:10:100 1:11:100 1:20:200 1:20:201 2::100 2::200 2::201 2::600 3::100 3::200 3::201 3::600")]
    [DataRow("a cross apply (b join (select k, z from c where c.k = a.k) c on c.k = b.k)", "1:10:100 1:11:100 2:20:200 2:20:201")]
    [DataRow("a cross apply ((select k, y from b where b.k = a.k) b join c on c.k = b.k)", "1:10:100 1:11:100 2:20:200 2:20:201")]
    [DataRow("a cross apply (c cross apply (select y from b where b.k = c.k and b.k = a.k) b)", "1:10:100 1:11:100 2:20:200 2:20:201")]
    [DataRow("a cross apply (b join (c join a d on d.k = c.k and d.x = a.x) on c.k = b.k)", "1:10:100 1:11:100 2:20:200 2:20:201")]
    [DataRow("a cross apply (b join c on c.k = b.k and x = c.k)", "1:10:100 1:11:100 2:20:200 2:20:201")]
    [DataRow("a cross apply (b join c on c.k = b.k and b.k = a.k) left join a d on d.k = c.k and d.x = 2", "1:10:100 1:11:100 2:20:200 2:20:201")]
    [DataRow("a cross apply (generate_series(a.k, 2) s join c on c.k = s.value) join b on b.k = c.k and b.k = a.k", "1:10:100 1:11:100 2:20:200 2:20:201")]
    public void AGroup_IsAppliedToEachRow(string from, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (k int, x int); create table b (k int, y int); create table c (k int, z int);
            insert a values (1, 1), (2, 2), (3, null); insert b values (1, 10), (1, 11), (2, 20), (5, 50); insert c values (1, 100), (2, 200), (2, 201), (6, 600)
            """);
        AreEqual(expected, sim.ExecuteScalar($"select string_agg(concat(a.k, ':', b.y, ':', c.z), ' ') within group (order by a.k, b.y, c.z) from {from}"));
    }

    /// <summary>A group is kept for a later row reading the same values of its left side, through every one of its joins, and not where it draws a value per row.</summary>
    [TestMethod]
    [DataRow("count(*)", "b cross apply (select top 1 z from c where c.k = b.k and c.z > a.x order by z) c", 160)]
    [DataRow("count(*)", "b join c on c.k = b.k and b.k = a.x", 40)]
    [DataRow("count(*)", "b outer apply (c join a d on d.k = c.k and c.k = b.k) join a e on e.k = a.x and b.k = e.k", 40)]
    [DataRow("count(*)", "b full join (select k, z from c where c.k = a.x) c on c.k = b.k", 160)]
    [DataRow("sum(c.z)", "b join (select k, z + a.x z from c) c on c.k = b.k and b.k = a.x", 1100)]
    [DataRow("count(distinct i.n)", "b join c on c.k = b.k and b.k = a.x cross apply (select newid() n) i", 40)]
    public void AGroup_AppliedToManyRowsOfFewValues(string measured, string group, int expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table a (k int, x int); create table b (k int); create table c (k int, z int);
            insert a select value, value % 4 + 1 from generate_series(1, 40); insert b values (1), (2), (3), (4); insert c values (1, 10), (2, 20), (3, 30), (4, 40);
            select {measured} from a {(group.StartsWith("b cross", StringComparison.Ordinal) ? "cross" : "outer")} apply ({group})
            """));

    [TestMethod]
    public void AGroupApplied_StillBindsItsOwnSourcesFirst()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table a (k int); create table b (k int); create table c (k int, z int); insert a values (1), (2); insert b values (1); insert c values (1, 5), (2, 6)");
        _ = sim.AssertSqlError("select 1 from a cross apply (b join c on k = 1)", 209);
        _ = sim.AssertSqlError("select 1 from a cross apply (b)", 102);
        _ = sim.AssertSqlError("select 1 from a cross apply (b join c on c.k = b.k) x", 102);
        _ = sim.AssertSqlError("select 1 from a, b d cross apply (b join c on c.k = a.k)", 4104);
        AreEqual(1, sim.ExecuteScalar("delete a from a cross apply (b join c on c.k = b.k and b.k = a.k) where c.z = 5; select @@rowcount"));
    }
}
