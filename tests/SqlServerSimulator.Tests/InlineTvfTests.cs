using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for inline table-valued functions: CREATE / DROP, FROM-
/// clause invocation, parameter binding (including DEFAULT keyword), the
/// always-lateral correlation pattern under CROSS APPLY / OUTER APPLY,
/// catalog-view surface (sys.objects with type 'IF', sys.columns for
/// output projection, sys.parameters with no return-row), and the error
/// paths probe-confirmed against SQL Server 2025 (Msg 487 / 4514 / 4506
/// / 208 / 4121 / 313 / 8144).
/// </summary>
[TestClass]
public sealed class InlineTvfTests
{
    private static DbConnection Open() => new Simulation().CreateOpenConnection();

    private static SimulatedSqlException AssertSqlError(DbConnection connection, string sql, int errorNumber)
    {
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(sql).ExecuteScalar());
        AreEqual(errorNumber, ex.Number, $"expected Msg {errorNumber}");
        return ex;
    }

    [TestMethod]
    public void Create_And_Call_BasicTvf_ReturnsRowFromParameter()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as a, @x * 2 as b)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select a, b from dbo.tvf(5)").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(5, reader.GetInt32(0));
        AreEqual(10, reader.GetInt32(1));
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void Body_WithoutParens_IsAccepted()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return select @x as v").ExecuteNonQuery();
        AreEqual(7, connection.CreateCommand("select v from dbo.tvf(7)").ExecuteScalar());
    }

    /// <summary>
    /// Without its parentheses the body still runs to the batch's end: the
    /// words of a <c>CASE</c>, a table's or a join's hint, <c>WITH TIES</c>,
    /// <c>ROLLUP</c> and an <c>OPENJSON</c>'s columns open no statement (probed 2026-12-27 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select case when @p = 1 then id else 0 end v from dbo.t", 6)]
    [DataRow("select case g when @p then case id when 1 then 10 else 20 end else 30 end v from dbo.t where case when id = 1 then 0 else 1 end = 1", 50)]
    [DataRow("select id v from dbo.t with (nolock) where id > @p", 5)]
    [DataRow("select top 1 with ties id v from dbo.t order by g", 3)]
    [DataRow("select sum(id) v from dbo.t group by g with rollup", 12)]
    [DataRow("select o.a v from dbo.t cross apply openjson(j) with (a int) o", 3)]
    [DataRow("with c as (select id from dbo.t with (nolock)) select case when c.id = 1 then 0 else c.id end v from c inner join dbo.t z with (readuncommitted) on z.id = c.id;", 5)]
    [DataRow("select id v from dbo.t where g = 1 union all select case when id = 3 then 30 else id end from dbo.t with (nolock)", 36)]
    [DataRow("select a.id v from dbo.t a inner merge join dbo.t b on a.id = b.id left outer hash join dbo.t c on c.id = a.id left merge join dbo.t d on d.id = a.id", 6)]
    public void Body_WithoutParens_KeepsItsCasesAndWiths(string body, int sum)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int primary key, g int, j nvarchar(100)); insert t values (1, 1, '{\"a\":1}'), (2, 1, '{\"a\":2}'), (3, 2, null)",
            "create function f(@p int) returns table as return " + body);
        AreEqual(sum, simulation.ExecuteScalar("select sum(v) from f(1)"));
    }

    [TestMethod]
    public void ZeroArg_Tvf_Works()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf() returns table as return (select 1 as a, 'hi' as b)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select * from dbo.tvf()").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        AreEqual("hi", reader.GetString(1));
    }

    [TestMethod]
    public void WithSchemabinding_ParsesAndIgnores()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table with schemabinding as return (select @x as v)").ExecuteNonQuery();
        AreEqual(11, connection.CreateCommand("select v from dbo.tvf(11)").ExecuteScalar());
    }

    [TestMethod]
    public void WithEncryption_ParsesAndIgnores()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table with encryption as return (select @x as v)").ExecuteNonQuery();
        AreEqual(13, connection.CreateCommand("select v from dbo.tvf(13)").ExecuteScalar());
    }

    [TestMethod]
    public void WithSchemabindingAndEncryption_Combined_ParsesAndIgnores()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table with encryption, schemabinding as return (select @x as v)").ExecuteNonQuery();
        AreEqual(17, connection.CreateCommand("select v from dbo.tvf(17)").ExecuteScalar());
    }

    [TestMethod]
    public void With_ReturnsNullOnNullInput_OnTvf_Raises_Msg487()
    {
        using var connection = Open();
        var ex = AssertSqlError(connection, "create function dbo.tvf(@x int) returns table with returns null on null input as return (select @x as v)", 487);
        Contains("CREATE/ALTER FUNCTION", ex.Message);
    }

    [TestMethod]
    public void DefaultParam_WithDefaultKeyword_Materializes()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int = 99) returns table as return (select @x as v)").ExecuteNonQuery();
        AreEqual(99, connection.CreateCommand("select v from dbo.tvf(default)").ExecuteScalar());
        AreEqual(5, connection.CreateCommand("select v from dbo.tvf(5)").ExecuteScalar());
    }

    [TestMethod]
    public void BareOmission_OfDefaultParam_Raises_Msg313()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int = 99) returns table as return (select @x as v)").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select v from dbo.tvf()", 313);
    }

    [TestMethod]
    public void Insufficient_Args_Raises_Msg313()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int, @y int) returns table as return (select @x + @y as v)").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select v from dbo.tvf(1)", 313);
    }

    [TestMethod]
    public void Too_Many_Args_Raises_Msg8144()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as v)").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select v from dbo.tvf(1, 2)", 8144);
    }

    [TestMethod]
    public void Unnamed_Projection_Column_Raises_Msg4514()
    {
        using var connection = Open();
        var ex = AssertSqlError(connection, "create function dbo.tvf(@x int) returns table as return (select @x + 1)", 4514);
        Contains("column 1", ex.Message);
    }

    [TestMethod]
    public void Duplicate_Column_Names_Raises_Msg4506()
    {
        using var connection = Open();
        var ex = AssertSqlError(connection, "create function dbo.tvf(@x int) returns table as return (select @x as a, @x as a)", 4506);
        Contains("'a'", ex.Message);
        Contains("'tvf'", ex.Message);
    }

    [TestMethod]
    public void Scalar_UDF_Called_In_FROM_Raises_Msg208()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.scalar_f(@x int) returns int as begin return @x * 10 end").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select * from dbo.scalar_f(5)", 208);
    }

    [TestMethod]
    public void Inline_TVF_Used_As_Scalar_Raises_Msg4121()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as v)").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select dbo.tvf(5)", 4121);
    }

    [TestMethod]
    public void Missing_TVF_In_FROM_Raises_Msg208()
    {
        using var connection = Open();
        _ = AssertSqlError(connection, "select * from dbo.does_not_exist(1)", 208);
    }

    [TestMethod]
    public void CrossApply_WithCorrelatedArg_BindsPerRow()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create table #nums(n int)").ExecuteNonQuery();
        _ = connection.CreateCommand("insert #nums values (1), (2), (3)").ExecuteNonQuery();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as a, @x * 10 as b)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select n.n, t.a, t.b from #nums n cross apply dbo.tvf(n.n) t order by n.n").ExecuteReader();
        var pairs = new List<(int n, int a, int b)>();
        while (reader.Read())
            pairs.Add((reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)));
        HasCount(3, pairs);
        AreEqual((1, 1, 10), pairs[0]);
        AreEqual((2, 2, 20), pairs[1]);
        AreEqual((3, 3, 30), pairs[2]);
    }

    [TestMethod]
    public void OuterApply_Empty_Tvf_NullFills()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create table #nums(n int)").ExecuteNonQuery();
        _ = connection.CreateCommand("insert #nums values (1), (2)").ExecuteNonQuery();
        // The body filters its rows on a parameter-dependent predicate so the
        // TVF returns zero rows for the test input — exercising OUTER APPLY's
        // null-fill path without depending on no-FROM WHERE support.
        // A function can't read a temp table (Msg 2772), so the source is a
        // permanent one.
        _ = connection.CreateCommand("create table src(v int)").ExecuteNonQuery();
        _ = connection.CreateCommand("insert src values (10), (20)").ExecuteNonQuery();
        _ = connection.CreateCommand("create function dbo.tvf_empty(@x int) returns table as return (select v from src where v = @x * 1000)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select n.n, t.v from #nums n outer apply dbo.tvf_empty(n.n) t order by n.n").ExecuteReader();
        var rows = new List<(int n, int? v)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt32(1)));
        HasCount(2, rows);
        AreEqual((1, null), rows[0]);
        AreEqual((2, null), rows[1]);
    }

    [TestMethod]
    public void DropFunction_Removes_Tvf()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as v)").ExecuteNonQuery();
        AreEqual(5, connection.CreateCommand("select v from dbo.tvf(5)").ExecuteScalar());
        _ = connection.CreateCommand("drop function dbo.tvf").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select v from dbo.tvf(5)", 208);
    }

    [TestMethod]
    public void DropFunction_IfExists_NoOps()
    {
        using var connection = Open();
        _ = connection.CreateCommand("drop function if exists dbo.does_not_exist").ExecuteNonQuery();
    }

    [TestMethod]
    public void Tvf_Body_References_Real_Table()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create table dbo.t(id int, label varchar(20))").ExecuteNonQuery();
        _ = connection.CreateCommand("insert dbo.t values (1, 'a'), (2, 'b'), (3, 'c')").ExecuteNonQuery();
        _ = connection.CreateCommand("create function dbo.tvf(@min int) returns table as return (select id, label from dbo.t where id >= @min)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select id, label from dbo.tvf(2) order by id").ExecuteReader();
        var rows = new List<(int id, string label)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetString(1)));
        HasCount(2, rows);
        AreEqual((2, "b"), rows[0]);
        AreEqual((3, "c"), rows[1]);
    }

    [TestMethod]
    public void SysObjects_HasInlineTvfRow_WithTypeIF()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as v)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select name, type, type_desc from sys.objects where name = 'tvf'").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("tvf", reader.GetString(0));
        AreEqual("IF", reader.GetString(1));
        AreEqual("SQL_INLINE_TABLE_VALUED_FUNCTION", reader.GetString(2));
    }

    [TestMethod]
    public void SysColumns_Emits_TvfOutputProjection()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as a, @x * 2 as b)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select name, column_id from sys.columns where object_id = object_id('dbo.tvf', 'IF') order by column_id").ExecuteReader();
        var cols = new List<(string name, int id)>();
        while (reader.Read())
            cols.Add((reader.GetString(0), reader.GetInt32(1)));
        HasCount(2, cols);
        AreEqual(("a", 1), cols[0]);
        AreEqual(("b", 2), cols[1]);
    }

    [TestMethod]
    public void SysParameters_TvfHasNoReturnRow()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as v)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select name, parameter_id, is_output from sys.parameters where object_id = object_id('dbo.tvf', 'IF') order by parameter_id").ExecuteReader();
        var rows = new List<(string name, int id, bool isOut)>();
        while (reader.Read())
            rows.Add((reader.GetString(0), reader.GetInt32(1), reader.GetBoolean(2)));
        // Only the declared parameter — no synthetic return row.
        HasCount(1, rows);
        AreEqual(("@x", 1, false), rows[0]);
    }

    [TestMethod]
    public void ObjectId_WithIFFilter_ResolvesInlineTvfOnly()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as v)").ExecuteNonQuery();
        _ = connection.CreateCommand("create function dbo.scalar_f(@x int) returns int as begin return @x end").ExecuteNonQuery();

        IsNotNull(connection.CreateCommand("select object_id('dbo.tvf', 'IF')").ExecuteScalar());
        AreEqual(DBNull.Value, connection.CreateCommand("select object_id('dbo.tvf', 'FN')").ExecuteScalar());
        AreEqual(DBNull.Value, connection.CreateCommand("select object_id('dbo.scalar_f', 'IF')").ExecuteScalar());
        IsNotNull(connection.CreateCommand("select object_id('dbo.scalar_f', 'FN')").ExecuteScalar());
    }

    [TestMethod]
    public void Tvf_WithAlias_RebindsColumnQualifier()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.tvf(@x int) returns table as return (select @x as a, @x * 2 as b)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select c.a, c.b from dbo.tvf(3) as c").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(3, reader.GetInt32(0));
        AreEqual(6, reader.GetInt32(1));
    }

    /// <summary>
    /// An inline function's body is inlined into the query that reads it the
    /// way a view's is, so a constant <c>TOP 100 PERCENT</c> drops its
    /// <c>ORDER BY</c> and the rows come back in scan order (probed 2026-09-23).
    /// </summary>
    [TestMethod]
    public void TopHundredPercent_DropsTheOrderBy()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create table t (a int); insert t values (3), (1), (2)").ExecuteNonQuery();
        _ = connection.CreateCommand("create function dbo.tf() returns table as return (select top 100 percent a from t order by a)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select a from dbo.tf()").ExecuteReader();
        var values = new List<int>();
        while (reader.Read())
            values.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 3, 1, 2 }, values);
    }

    /// <summary>
    /// A row limit read from a parameter creates — the body binds without the
    /// parameter's value, so the count is settled from its declared type — and
    /// applies the argument (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select top (@n) v from (values (1), (2), (3)) t (v) order by v", 2, "1,2")]
    [DataRow("select top (@n) percent v from (values (1), (2), (3), (4)) t (v) order by v", 50, "1,2")]
    [DataRow("select v from (values (1), (2), (3)) t (v) order by v offset @n rows", 1, "2,3")]
    public void RowLimitFromAParameter_Creates(string body, int argument, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches($"create function f (@n int) returns table as return ({body})");
        using var reader = simulation.ExecuteReader($"select v from dbo.f({argument})");
        var values = new List<int>();
        while (reader.Read())
            values.Add(reader.GetInt32(0));
        AreEqual(expected, string.Join(",", values));
    }

    /// <summary>
    /// A one-part name reaches a table-valued function in FROM and APPLY
    /// through the default schema (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create function f() returns table as return select 1 a", "select a from f()")]
    [DataRow("create function f() returns @r table (a int) as begin insert @r values (1); return end", "select a from f()")]
    [DataRow("create function f(@x int) returns table as return select @x a", "select x.a from (values (1)) v(n) cross apply f(v.n) x")]
    public void AOnePartName_ReachesATableValuedFunction(string function, string query)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(function);
        AreEqual(1, sim.ExecuteScalar(query));
    }

    /// <summary>
    /// An inline function whose body no longer binds reports the body's error,
    /// attributed to the function, then Msg 4413 naming the reference as
    /// written — at line 12 when it is schema-qualified (probed 2026-09-26
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select * from f()", "f", 1)]
    [DataRow("select * from dbo.f()", "dbo.f", 12)]
    public void AnInlineFunctionThatNoLongerBinds_IsFollowedByMsg4413(string query, string written, int trailerLine)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int)", "create function f() returns table as return select a from t", "drop table t");
        var errors = sim.AssertSqlError(query, 208).Errors;
        AreEqual("f", errors[0].Procedure);
        AreEqual($"Could not use view or function '{written}' because of binding errors.", errors[1].Message);
        AreEqual(trailerLine, errors[1].LineNumber);
    }

    /// <summary>
    /// A view's or inline function's body that no longer binds reports its
    /// error at the line of the batch that created the module — the header
    /// and any leading lines counted — and refuses the referencing batch as
    /// it compiles, so nothing ahead of it runs (probed 2026-10-19 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create view vw as\nselect t.id\nfrom t\njoin u on u.id = t.id", "select 'first'; select * from vw", 4)]
    [DataRow("\ncreate function f() returns table as\nreturn\nselect t.id\nfrom t\njoin u on u.id = t.id", "select 'first'; select * from f()", 6)]
    public void ABodyThatNoLongerBinds_ReportsTheCreatingBatchsLine(string module, string query, int line)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (id int); create table u (id int)", module, "drop table u");
        using var connection = sim.CreateOpenConnection();
        using var command = connection.CreateCommand(query);
        var error = Throws<SimulatedSqlException>(() =>
        {
            using var reader = command.ExecuteReader();
            IsFalse(reader.Read());
        });
        AreEqual(208, error.Number);
        AreEqual(line, error.Errors[0].LineNumber);
    }

    /// <summary>A call whose argument reads a column binds its body as the batch compiles too (probed 2026-10-19 against SQL Server 2025).</summary>
    [TestMethod]
    public void ACorrelatedCallsBodyThatNoLongerBinds_RefusesTheBatch()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (id int, v int); create table u (id int)", "create function f(@x int) returns table as return select t.id from t join u on u.id = t.id where t.v = @x", "drop table u");
        _ = sim.AssertSqlError("select 'first'; select * from t cross apply f(t.v) z", 208);
    }

    /// <summary>
    /// A bare <c>RETURN</c> body may be a set operation, its later branches
    /// not read as new statements (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ABareReturnBody_TakesASetOperation()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function f (@x int) returns table as return select @x * 2 d union all select @x * 3 except select 0");
        AreEqual(10, sim.ExecuteScalar("select sum(d) from dbo.f(2)"));
    }

    // === Writes through an inline TVF, and its binding refusals ===

    [TestMethod]
    [Description("An inline TVF over one table is updatable, its parameters bound per call.")]
    public void WritesThroughAnInlineFunction()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (id int primary key, v int)",
            "create function dbo.f(@lo int) returns table as return select id, v from dbo.t where id >= @lo");
        _ = sim.ExecuteNonQuery("insert dbo.f(0) values (1, 10), (2, 20)");
        _ = sim.ExecuteNonQuery("update dbo.f(2) set v = 0");
        _ = sim.ExecuteNonQuery("delete dbo.f(2)");
        AreEqual(10, sim.ExecuteScalar("select sum(v) from dbo.t"));
    }

    [TestMethod]
    [DataRow("create function dbo.g() returns table as return select * from dbo.t tablesample (10 percent)", 478)]
    [DataRow("create function dbo.g() returns table as return select id from dbo.t option (maxdop 1)", 156)]
    [DataRow("create function dbo.g() returns table as return select id from dbo.s()", 208)]
    [DataRow("create function dbo.g() returns table as return select dbo.f(1) x", 4121)]
    [DataRow("create function dbo.g() returns table as return select a from dbo.f() x(a, b)", 317)]
    [Description("Inline-body refusals at CREATE.")]
    public void InlineBodyRefusals(string create, int number)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (id int primary key)",
            "create function dbo.f() returns table as return select id from dbo.t",
            "create function dbo.s() returns int as begin return 1 end");
        _ = sim.AssertSqlError(create, number);
    }

    /// <summary>
    /// A rowset function's call takes no table hint: real reads a WITH right
    /// after it as a column schema, so a reserved hint word there is Msg 1018,
    /// any other hint a schema column missing its type, and a parenthesized
    /// list after it a column alias list (Msg 317).
    /// </summary>
    [TestMethod]
    [DataRow("select * from dbo.f() with (nolock)", 102, "Incorrect syntax near ')'.")]
    [DataRow("select * from dbo.f() with (nolock) x", 102, "Incorrect syntax near ')'.")]
    [DataRow("select * from dbo.f() with (nolock, index(ix_a))", 102, "Incorrect syntax near ','.")]
    [DataRow("select * from dbo.f() with (index(ix_a))", 1018, "Incorrect syntax near 'index'. If this is intended as a part of a table hint, A WITH keyword and parenthesis are now required. See SQL Server Books Online for proper syntax.")]
    [DataRow("select * from dbo.f() with (index = ix_a) x", 1018, null)]
    [DataRow("select * from dbo.f() with (holdlock)", 1018, "Incorrect syntax near 'holdlock'. If this is intended as a part of a table hint, A WITH keyword and parenthesis are now required. See SQL Server Books Online for proper syntax.")]
    [DataRow("select * from dbo.f() with (select)", 156, "Incorrect syntax near the keyword 'select'.")]
    [DataRow("select * from dbo.f() with x", 102, "Incorrect syntax near 'x'.")]
    [DataRow("select * from dbo.f() (nolock)", 317, "Table-valued function 'f' cannot have a column alias.")]
    [DataRow("select * from dbo.f() (index(ix_a))", 1018, null)]
    [DataRow("select * from dbo.f() x (index(ix_a))", 1018, null)]
    [DataRow("select * from dbo.f() x (nolock)", 317, null)]
    [DataRow("select * from dbo.f() x with (nolock)", 319, null)]
    [DataRow("select * from dbo.f() (1)", 102, "Incorrect syntax near '1'.")]
    [DataRow("select * from string_split('a,b', ',') with (index(ix_a))", 1018, null)]
    [DataRow("select * from openjson('[1]') with (index(ix_a))", 1018, null)]
    // After a built-in function the list is Msg 195 naming it as written, or
    // Msg 317 when qualified; after a keyword rowset a table hint is Msg 1018
    // and anything else Msg 102 (probed 2026-10-17 against SQL Server 2025).
    [DataRow("select * from STRING_Split('a,b', ',') (nolock)", 195, "'STRING_Split' is not a recognized function name.")]
    [DataRow("select * from string_split('a,b', ',') s (value)", 195, null)]
    [DataRow("select * from string_split('a,b', ',') (a, b)", 195, null)]
    [DataRow("select * from string_split('a,b', ',') (holdlock)", 1018, null)]
    [DataRow("select * from string_split('a,b', ',') (@x)", 102, "Incorrect syntax near '@x'.")]
    [DataRow("select * from generate_series(1, 3) g (x)", 195, "'generate_series' is not a recognized function name.")]
    [DataRow("select * from fn_helpcollations() as f (x)", 195, "'fn_helpcollations' is not a recognized function name.")]
    [DataRow("select * from fn_my_permissions(null, 'server') (nolock)", 195, null)]
    [DataRow("select * from SYS.FN_HELPCOLLATIONS() (x)", 317, "Table-valued function 'FN_HELPCOLLATIONS' cannot have a column alias.")]
    [DataRow("select * from sys.fn_builtin_permissions('') (nolock)", 317, "Table-valued function 'fn_builtin_permissions' cannot have a column alias.")]
    [DataRow("select * from sys.fn_helpcollations() (index(1))", 1018, null)]
    [DataRow("select * from sys.fn_helpcollations() (1)", 102, null)]
    [DataRow("select * from openjson('[1]') (nolock)", 1018, "Incorrect syntax near 'nolock'. If this is intended as a part of a table hint, A WITH keyword and parenthesis are now required. See SQL Server Books Online for proper syntax.")]
    [DataRow("select * from openjson('[1]') o (readpast)", 1018, null)]
    [DataRow("select * from openjson('[1]') o (x)", 102, "Incorrect syntax near 'x'.")]
    public void TableHintAfterTheCall_IsRefused(string query, int number, string? message)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function dbo.f() returns table as return select 1 a");
        var error = sim.AssertSqlError(query, number);
        if (message is not null)
            AreEqual(message, error.Message);
    }

    /// <summary>A column schema that parses after the call is refused as real's Msg 319 at state 2, at line 12 wherever it stands.</summary>
    [TestMethod]
    public void ColumnSchemaAfterTheCall_IsMsg319AtLine12()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function dbo.f() returns table as return select 1 a");
        var error = sim.AssertSqlError("print 'x'\nselect * from dbo.f() with (a int, b nosuchtype) x", 319);
        AreEqual((byte)2, error.State);
        AreEqual(12, error.LineNumber);
    }

    [TestMethod]
    [Description("Too few arguments is Msg 313 state 3.")]
    public void TooFewArguments_IsMsg313()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function dbo.f(@a int, @b int) returns table as return select @a a, @b b");
        AreEqual((byte)3, sim.AssertSqlError("select * from dbo.f(1)", 313).State);
    }

    /// <summary>
    /// A function named in FROM takes its parentheses, and every miss in its
    /// argument list reports the name as written, at line 12 when that name
    /// is qualified (probed 2026-10-11 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select * from f", 216, 1, 1, "Parameters were not supplied for the function 'f'.")]
    [DataRow("select * from dbo.f", 216, 1, 12, "Parameters were not supplied for the function 'dbo.f'.")]
    [DataRow("select * from dbo.f x", 216, 1, 12, "Parameters were not supplied for the function 'dbo.f'.")]
    [DataRow("select * from sys.databases d cross apply dbo.f", 216, 1, 12, "Parameters were not supplied for the function 'dbo.f'.")]
    [DataRow("select * from m", 216, 1, 1, "Parameters were not supplied for the function 'm'.")]
    [DataRow("select * from dbo.m", 216, 1, 12, "Parameters were not supplied for the function 'dbo.m'.")]
    [DataRow("select * from f(1)", 8144, 3, 1, "Procedure or function f has too many arguments specified.")]
    [DataRow("select * from dbo.f(1, 2)", 8144, 3, 12, "Procedure or function dbo.f has too many arguments specified.")]
    [DataRow("select * from dbo.m(1)", 8144, 3, 12, "Procedure or function dbo.m has too many arguments specified.")]
    [DataRow("select * from g()", 313, 3, 1, "An insufficient number of arguments were supplied for the procedure or function g.")]
    [DataRow("select * from dbo.g()", 313, 3, 12, "An insufficient number of arguments were supplied for the procedure or function dbo.g.")]
    public void ArgumentListMisses_ReportTheNameAsWritten(string query, int number, int state, int line, string message)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create function dbo.f() returns table as return select 1 a",
            "create function dbo.g(@a int) returns table as return select @a a",
            "create function dbo.m() returns @t table (a int) as begin insert @t values (1); return end");
        var error = sim.AssertSqlError(query, number);
        AreEqual(message, error.Errors[0].Message);
        AreEqual((byte)state, error.State);
        AreEqual(line, error.LineNumber);
    }
}
