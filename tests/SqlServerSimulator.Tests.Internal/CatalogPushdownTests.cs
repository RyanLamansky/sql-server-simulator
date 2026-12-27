using SqlServerSimulator.Parser;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Guards the catalog-view predicate pushdown (<c>Selection.BuildSqlProjection</c>
/// → <c>Selection.ForCatalogView</c>): a pushdown-aware catalog view
/// (<c>sys.columns</c> and peers) with a top-level <c>&lt;key&gt; = &lt;value fixed
/// for the execution&gt;</c> conjunct must hand the key into the row generator so
/// it enumerates only the matching object (the <c>Seek(view.column)</c> trace).
/// The conjunct may come from WHERE or from an inner join's ON, the view need
/// not be leftmost, the comparand may name an enclosing query's column (the
/// correlated case, which real also plans as a seek), and an equality chained
/// through an inner join carries the comparand to the far side. A NULL
/// comparand must short-circuit to no rows (<c>SeekEmpty</c>), an <c>IN</c> list
/// or OR of equalities on one column seeks each value, a LEFT join's own ON
/// narrows its right side, and shapes that can't push — a WHERE conjunct on an
/// outer join's null-supplying side, a comparand naming a source of this same
/// query, no eligible conjunct — must read the whole view. The pushdown is
/// result-transparent — the full WHERE re-applies as a residual filter — so the
/// correctness suite passes either way; these read the opt-in
/// <see cref="CatalogPushdownDiagnostics"/> trace to assert the path directly and
/// confirm the rows stay correct under it.
/// </summary>
[TestClass]
public sealed class CatalogPushdownTests
{
    public TestContext TestContext { get; set; } = null!;

    // Runs `setup` then `query` on one connection, capturing the pushdown trace
    // and each result row's first column.
    private static (List<string> Trace, List<object?> Rows) Run(string query, string? setup = null)
    {
        var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using (var s = connection.CreateCommand())
        {
            s.CommandText = setup ?? """
                create table t1 (a int not null primary key, b nvarchar(20) null);
                create table t2 (c int not null primary key, d date null, e money null);
                create table t3 (f bigint not null primary key);
                """;
            _ = s.ExecuteNonQuery();
        }

        CatalogPushdownDiagnostics.Sink = [];
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = query;
            using var reader = command.ExecuteReader();
            var rows = new List<object?>();
            while (reader.Read())
                rows.Add(reader.IsDBNull(0) ? null : reader.GetValue(0));
            return (CatalogPushdownDiagnostics.Sink, rows);
        }
        finally
        {
            CatalogPushdownDiagnostics.Sink = null;
        }
    }

    /// <summary>An unqualified name seeks the source that has it, beside other sources and as an enclosing query's column.</summary>
    [TestMethod]
    [DataRow("declare @o int = object_id('dbo.t2'); select c.name from sys.columns c cross apply (select c.column_id + 1 as after) x where object_id = @o order by column_id")]
    [DataRow("select c.name from sys.columns c join sys.types y on y.user_type_id = c.user_type_id where object_id = object_id('dbo.t2') order by column_id")]
    [DataRow("select x.name from (select object_id('dbo.t2') as wanted) o cross apply (select name, column_id from sys.columns where object_id = wanted) x order by column_id")]
    public void UnqualifiedColumn_Seeks(string query)
    {
        var (trace, rows) = Run(query);
        Contains("Seek(columns.object_id)", trace);
        DoesNotContain("Scan(columns)", trace);
        AreEqual("c d e", string.Join(' ', rows));
    }

    [TestMethod]
    public void ColumnsByObjectIdFunction_Seeks()
    {
        var (trace, rows) = Run("select name from sys.columns c where c.object_id = object_id('dbo.t2') order by column_id");
        Contains("Seek(columns.object_id)", trace);
        DoesNotContain("Scan(columns)", trace);
        HasCount(3, rows);
        AreEqual("c", rows[0]);
        AreEqual("d", rows[1]);
        AreEqual("e", rows[2]);
    }

    [TestMethod]
    public void AllColumnsByObjectId_Seeks()
    {
        var (trace, rows) = Run("select name from sys.all_columns where object_id = object_id('dbo.t2') order by column_id");
        Contains("Seek(all_columns.object_id)", trace);
        HasCount(3, rows);
    }

    [TestMethod]
    public void ColumnsByLiteralObjectId_Seeks()
    {
        var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using (var s = connection.CreateCommand())
        {
            s.CommandText = "create table t2 (c int not null primary key, d date null, e money null)";
            _ = s.ExecuteNonQuery();
        }
        int id;
        using (var idc = connection.CreateCommand())
        {
            idc.CommandText = "select object_id('dbo.t2')";
            id = (int)idc.ExecuteScalar()!;
        }

        CatalogPushdownDiagnostics.Sink = [];
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"select count(*) from sys.columns where object_id = {id}";
            using var reader = command.ExecuteReader();
            _ = reader.Read();
            AreEqual(3, reader.GetInt32(0));
            Contains("Seek(columns.object_id)", CatalogPushdownDiagnostics.Sink!);
        }
        finally
        {
            CatalogPushdownDiagnostics.Sink = null;
        }
    }

    [TestMethod]
    public void ColumnsByVariable_Seeks()
    {
        var (trace, rows) = Run("""
            declare @id int = object_id('dbo.t3');
            select name from sys.columns where object_id = @id order by column_id
            """);
        Contains("Seek(columns.object_id)", trace);
        HasCount(1, rows);
        AreEqual("f", rows[0]);
    }

    [TestMethod]
    public void ColumnsPredicateAndedWithOther_Seeks()
    {
        var (trace, rows) = Run("select name from sys.columns c where c.object_id = object_id('dbo.t2') and c.is_nullable = 1 order by column_id");
        Contains("Seek(columns.object_id)", trace);
        // Residual WHERE still drops the non-nullable key column.
        HasCount(2, rows);
        AreEqual("d", rows[0]);
        AreEqual("e", rows[1]);
    }

    [TestMethod]
    public void ColumnsOrPredicate_SeeksEachValue()
    {
        var (trace, rows) = Run("select name from sys.columns c where c.object_id = object_id('dbo.t2') or c.object_id = object_id('dbo.t3') order by object_id, column_id");
        Contains("Seek(columns.object_id)", trace);
        // Union of t2 (c, d, e) and t3 (f) columns.
        HasCount(4, rows);
    }

    [TestMethod]
    public void MixedColumnOrPredicate_DoesNotPush()
    {
        var (trace, rows) = Run("select name from sys.columns c where c.object_id = object_id('dbo.t2') or c.name = 'f' order by object_id, column_id");
        DoesNotContain("Seek(columns.object_id)", trace);
        DoesNotContain("Seek(columns.name)", trace);
        HasCount(4, rows);
    }

    [TestMethod]
    public void CatalogViewNotLeftmost_StillSeeks()
    {
        // The leftmost source is the base table t2 and sys.columns is the
        // join's right side. An inner join's ON is interchangeable with WHERE,
        // so the equality narrows the generator exactly as safely there — and
        // it has to, or a catalog view reached through a join stays a full
        // regeneration per execution, which is what made the correlated case
        // quadratic.
        var (trace, rows) = Run("""
            select c.name from t2 join sys.columns c on c.object_id = object_id('dbo.t2')
            where t2.c is not null order by c.column_id
            """);
        Contains("Seek(columns.object_id)", trace);
        // t2 has no rows, so the inner join yields nothing regardless.
        IsEmpty(rows);
    }

    [TestMethod]
    public void CatalogViewOnOuterJoinNullSupplyingSide_WhereDoesNotPush()
    {
        // A WHERE equality may NOT narrow a LEFT JOIN's right side: dropping
        // rows there turns matched rows into null-extended ones, and the
        // residual predicate that makes every other narrowing safe cannot put
        // them back.
        var (trace, rows) = Run("""
            insert t2 values (1, null, null);
            select c.name from t2 left join sys.columns c on c.object_id = t2.c
            where c.object_id = object_id('dbo.t2')
            """);
        DoesNotContain("Seek(columns.object_id)", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void CatalogViewOnOuterJoinNullSupplyingSide_OwnOnSeeks()
    {
        // The LEFT join's own ON conjunct reading only its right side narrows
        // that side exactly: a right row failing it matches no left row, and
        // the join re-checks the whole ON regardless — so a left row still
        // null-extends when nothing matches.
        var (trace, rows) = Run("""
            insert t2 values (1, null, null), (2, null, null);
            select c.name from t2 left join sys.columns c on c.object_id = object_id('dbo.t3') and t2.c = 1
            order by t2.c
            """);
        Contains("Seek(columns.object_id)", trace);
        CollectionAssert.AreEqual(new object?[] { "f", null }, rows);
    }

    [TestMethod]
    public void CorrelatedComparand_Seeks()
    {
        // The comparand names an enclosing query's column. A correlated body
        // re-executes once per outer row, so the value is fixed for each
        // execution — which is the pushdown's whole requirement, and is how
        // real plans it (an index seek carrying OUTER REFERENCES). Without
        // this the body regenerates the entire view per outer row.
        var (trace, rows) = Run("""
            select (select count(*) from sys.columns c where c.object_id = o.object_id)
            from sys.objects o where o.name = 't2'
            """);
        Contains("Seek(columns.object_id)", trace);
        DoesNotContain("Scan(columns)", trace);
        HasCount(1, rows);
        AreEqual(3, rows[0]);
    }

    [TestMethod]
    public void CorrelatedComparandAcrossInnerJoin_SeeksBothSides()
    {
        // `ic.object_id = o.object_id` in WHERE and `ic.object_id =
        // c.object_id` in the ON together fix c.object_id too. Real derives
        // the same transitive seek; without it the joined side stays a full
        // scan and dominates whatever the direct seek saved.
        var (trace, rows) = Run("""
            select (select count(*)
                    from sys.index_columns ic
                        inner join sys.columns c
                            on ic.object_id = c.object_id and ic.column_id = c.column_id
                    where ic.object_id = o.object_id)
            from sys.objects o where o.name = 't2'
            """);
        Contains("Seek(index_columns.object_id)", trace);
        Contains("Seek(columns.object_id)", trace);
        DoesNotContain("Scan(columns)", trace);
        HasCount(1, rows);
        // t2's primary key indexes its single key column.
        AreEqual(1, rows[0]);
    }

    [TestMethod]
    public void ComparandNamingALocalSource_DoesNotPush()
    {
        // A self-join's comparand names a source of this same query, so it
        // varies per row: fixing one value would seek the wrong rows, and the
        // residual could not add back what the generator never produced.
        var (trace, _) = Run("""
            select a.name from sys.columns a
                inner join sys.columns b on a.object_id = b.object_id and a.column_id = b.column_id + 1
            """);
        DoesNotContain("Seek(columns.object_id)", trace);
        Contains("IndexJoin(columns)", trace);
    }

    [TestMethod]
    public void UnknownObject_SeeksEmpty()
    {
        var (trace, rows) = Run("select name from sys.columns where object_id = object_id('dbo.does_not_exist')");
        Contains("SeekEmpty(columns.object_id)", trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void ExplicitNullComparand_SeeksEmpty()
    {
        // `= NULL` is never TRUE, which settles while compiling, so the
        // catalog view isn't generated at all.
        var (trace, rows) = Run("select name from sys.columns where object_id = null");
        IsEmpty(trace);
        IsEmpty(rows);
    }

    [TestMethod]
    public void IndexesByObjectId_Seeks()
    {
        var (trace, rows) = Run("select name from sys.indexes where object_id = object_id('dbo.t1')");
        Contains("Seek(indexes.object_id)", trace);
        // t1's clustered PK index.
        HasCount(1, rows);
    }

    [TestMethod]
    public void IndexColumnsByObjectId_Seeks()
    {
        var (trace, rows) = Run("select index_id from sys.index_columns where object_id = object_id('dbo.t1')");
        Contains("Seek(index_columns.object_id)", trace);
        HasCount(1, rows);
    }

    [TestMethod]
    public void ParametersByObjectId_Seeks()
    {
        var (trace, rows) = Run(
            "select name from sys.parameters where object_id = object_id('dbo.p') order by parameter_id",
            setup: "create procedure p @x int, @y nvarchar(10) as select 1");
        Contains("Seek(parameters.object_id)", trace);
        HasCount(2, rows);
        AreEqual("@x", rows[0]);
        AreEqual("@y", rows[1]);
    }

    [TestMethod]
    public void ExtendedPropertiesByMajorId_Seeks()
    {
        var (trace, rows) = Run(
            "select cast(value as nvarchar(100)) from sys.extended_properties where major_id = object_id('dbo.t1')",
            setup: """
                create table t1 (a int);
                create table t2 (b int);
                exec sp_addextendedproperty @name = N'MS_Description', @value = N'one', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N't1';
                exec sp_addextendedproperty @name = N'MS_Description', @value = N'two', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N't2';
                """);
        Contains("Seek(extended_properties.major_id)", trace);
        HasCount(1, rows);
        AreEqual("one", rows[0]);
    }

    [TestMethod]
    public void NameEquality_Seeks()
    {
        var (trace, rows) = Run("select name from sys.columns where name = 'A'");
        Contains("Seek(columns.name)", trace);
        CollectionAssert.AreEqual(new object?[] { "a" }, rows);
    }

    [TestMethod]
    public void NoEligibleConjunct_ReadsTheWholeView()
    {
        var (trace, rows) = Run("select name from sys.columns where is_nullable = 1 and objectproperty(object_id, 'IsMSShipped') = 0 order by name");
        DoesNotContain("Seek(", string.Join(",", trace));
        CollectionAssert.AreEqual(new object?[] { "b", "d", "e" }, rows);
    }
}
