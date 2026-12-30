using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for scalar user-defined functions: CREATE / DROP /
/// invocation grammar, body dispatch (DECLARE / SET / IF / WHILE / RETURN),
/// recursion limit (Msg 217 at 32), argument coercion, DEFAULT keyword,
/// and the WITH RETURNS NULL ON NULL INPUT short-circuit.
/// </summary>
[TestClass]
public sealed class ScalarFunctionTests
{
    private static DbConnection Open() => new Simulation().CreateOpenConnection();

    private static SimulatedSqlException AssertSqlError(DbConnection connection, string sql, int errorNumber)
    {
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(sql).ExecuteScalar());
        AreEqual(errorNumber, ex.Number, $"expected Msg {errorNumber}");
        return ex;
    }

    [TestMethod]
    public void Create_And_Call_SingleStatementBody_ReturnsExpression()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int) returns int as begin return @x + 1 end").ExecuteNonQuery();
        AreEqual(6, connection.CreateCommand("select dbo.f(5)").ExecuteScalar());
    }

    [TestMethod]
    public void Create_And_Call_MultiStatementBody_WithDeclareAndIf()
    {
        using var connection = Open();
        _ = connection.CreateCommand("""
            create function dbo.f(@x int) returns int as begin
                declare @r int = @x * 2
                if @x < 0 set @r = 0
                return @r
            end
        """).ExecuteNonQuery();
        AreEqual(10, connection.CreateCommand("select dbo.f(5)").ExecuteScalar());
        AreEqual(0, connection.CreateCommand("select dbo.f(-3)").ExecuteScalar());
    }

    [TestMethod]
    [Description("A body's values and conditions, kept from one call's parse for the next, answer each call's own arguments, and an ALTER's body replaces them.")]
    public void BodyExpressions_AnswerEveryCall_AndAlterReplacesThem()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.n (v int); declare @i int = 1; while @i <= 300 begin insert dbo.n values (@i); set @i += 1 end",
            """
            create function dbo.f(@x int) returns int as begin
                declare @r int = @x * 2
                if @x % 2 = 0
                    set @r = @x / 2
                else
                    set @r = @x * 3 + 1
                while @r > 100
                    set @r -= 100
                return @r
            end
            """);
        using var connection = sim.CreateOpenConnection();
        var expected = 0L;
        for (var x = 1; x <= 300; x++)
        {
            var r = x % 2 == 0 ? x / 2 : (x * 3) + 1;
            while (r > 100)
                r -= 100;
            expected += r;
        }
        AreEqual(expected, Convert.ToInt64(connection.CreateCommand("select sum(cast(dbo.f(v) as bigint)) from dbo.n").ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture));
        _ = connection.CreateCommand("alter function dbo.f(@x int) returns int as begin return @x - 1 end").ExecuteNonQuery();
        AreEqual(4, connection.CreateCommand("select dbo.f(5)").ExecuteScalar());
    }

    [TestMethod]
    public void Body_WithWhileLoop_ExecutesIteration()
    {
        using var connection = Open();
        _ = connection.CreateCommand("""
            create function dbo.sum_to(@n int) returns int as begin
                declare @s int = 0
                declare @i int = 1
                while @i <= @n begin
                    set @s = @s + @i
                    set @i = @i + 1
                end
                return @s
            end
        """).ExecuteNonQuery();
        AreEqual(15, connection.CreateCommand("select dbo.sum_to(5)").ExecuteScalar());
        AreEqual(5050, connection.CreateCommand("select dbo.sum_to(100)").ExecuteScalar());
    }

    [TestMethod]
    public void BareName_Without_SchemaQualifier_Raises_Msg195()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int) returns int as begin return @x end").ExecuteNonQuery();
        var ex = AssertSqlError(connection, "select f(5)", 195);
        Contains("'f' is not a recognized built-in function name.", ex.Message);
    }

    [TestMethod]
    public void SchemaQualified_Missing_Raises_Msg4121()
    {
        using var connection = Open();
        _ = AssertSqlError(connection, "select dbo.does_not_exist(5)", 4121);
    }

    [TestMethod]
    public void TooFewArguments_Raises_Msg313()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int, @y int) returns int as begin return @x + @y end").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select dbo.f(5)", 313);
    }

    [TestMethod]
    public void TooManyArguments_Raises_Msg8144()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int) returns int as begin return @x end").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select dbo.f(1, 2)", 8144);
    }

    [TestMethod]
    public void Recursion_AtLimit_Succeeds_Beyond_Raises_Msg217()
    {
        using var connection = Open();
        _ = connection.CreateCommand("""
            create function dbo.depth(@n int) returns int as begin
                if @n <= 0 return 0
                return 1 + dbo.depth(@n - 1)
            end
        """).ExecuteNonQuery();
        AreEqual(31, connection.CreateCommand("select dbo.depth(31)").ExecuteScalar());
        _ = AssertSqlError(connection, "select dbo.depth(32)", 217);
    }

    [TestMethod]
    public void ReturnsNullOnNullInput_SkipsBody_OnNullArg()
    {
        using var connection = Open();
        _ = connection.CreateCommand("""
            create function dbo.f(@x int) returns int
            with returns null on null input
            as begin
                if @x is null return -1
                return @x * 10
            end
        """).ExecuteNonQuery();
        // Body would return -1 on NULL — short-circuit returns NULL instead.
        IsTrue(connection.CreateCommand("select dbo.f(null)").ExecuteScalar() is DBNull);
        AreEqual(50, connection.CreateCommand("select dbo.f(5)").ExecuteScalar());
    }

    [TestMethod]
    public void Without_Option_NullArg_RunsBody_Normally()
    {
        using var connection = Open();
        _ = connection.CreateCommand("""
            create function dbo.f(@x int) returns int as begin
                if @x is null return -1
                return @x * 10
            end
        """).ExecuteNonQuery();
        AreEqual(-1, connection.CreateCommand("select dbo.f(null)").ExecuteScalar());
        AreEqual(50, connection.CreateCommand("select dbo.f(5)").ExecuteScalar());
    }

    [TestMethod]
    public void Default_Keyword_Substitutes_Declared_Default()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int = 99) returns int as begin return @x + 1 end").ExecuteNonQuery();
        AreEqual(100, connection.CreateCommand("select dbo.f(default)").ExecuteScalar());
        AreEqual(8, connection.CreateCommand("select dbo.f(7)").ExecuteScalar());
    }

    [TestMethod]
    public void BareOmission_Even_With_DeclaredDefault_Raises_Msg313()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int = 99) returns int as begin return @x + 1 end").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select dbo.f()", 313);
    }

    [TestMethod]
    public void Drop_Function_RemovesEntry()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int) returns int as begin return @x end").ExecuteNonQuery();
        AreEqual(5, connection.CreateCommand("select dbo.f(5)").ExecuteScalar());
        _ = connection.CreateCommand("drop function dbo.f").ExecuteNonQuery();
        _ = AssertSqlError(connection, "select dbo.f(5)", 4121);
    }

    [TestMethod]
    public void Drop_Missing_Raises_Msg3701_With_Function_Wording()
    {
        using var connection = Open();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("drop function dbo.does_not_exist").ExecuteNonQuery());
        AreEqual(3701, ex.Number);
        Contains("Cannot drop the function 'dbo.does_not_exist'", ex.Message);
    }

    [TestMethod]
    public void Drop_If_Exists_Silently_Succeeds_OnMissing()
    {
        using var connection = Open();
        _ = connection.CreateCommand("drop function if exists dbo.does_not_exist").ExecuteNonQuery();
    }

    [TestMethod]
    public void Duplicate_Function_Name_Raises_Msg2714()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int) returns int as begin return @x end").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand("create function dbo.f(@x int) returns int as begin return @x end").ExecuteNonQuery());
        AreEqual(2714, ex.Number);
    }

    [TestMethod]
    public void FunctionCall_InProjection_Per_Row()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.inc(@x int) returns int as begin return @x + 1 end").ExecuteNonQuery();
        _ = connection.CreateCommand("create table t (id int)").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t values (1),(2),(3)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select id, dbo.inc(id) from t order by id").ExecuteReader();
        var rows = new List<(int, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        HasCount(3, rows);
        AreEqual((1, 2), rows[0]);
        AreEqual((2, 3), rows[1]);
        AreEqual((3, 4), rows[2]);
    }

    [TestMethod]
    public void Body_String_Return_Concatenation_Works()
    {
        using var connection = Open();
        _ = connection.CreateCommand("""
            create function dbo.label(@x int) returns varchar(20) as begin
                if @x is null return 'NULL'
                return 'val=' + cast(@x as varchar(10))
            end
        """).ExecuteNonQuery();
        AreEqual("val=5", connection.CreateCommand("select dbo.label(5)").ExecuteScalar());
        AreEqual("NULL", connection.CreateCommand("select dbo.label(null)").ExecuteScalar());
    }

    [TestMethod]
    public void ReturnWithValue_Outside_Udf_Still_Raises_Msg178()
    {
        using var connection = Open();
        _ = AssertSqlError(connection, "return 5", 178);
    }

    [TestMethod]
    public void Arg_Coercion_Widens_To_Parameter_Type()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x bigint) returns bigint as begin return @x * 2 end").ExecuteNonQuery();
        // tinyint argument coerces to bigint, multiplication stays in bigint range.
        AreEqual(10L, connection.CreateCommand("select dbo.f(cast(5 as tinyint))").ExecuteScalar());
    }

    [TestMethod]
    public void SysObjects_Surfaces_FN_Type_Rows()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int) returns int as begin return @x end").ExecuteNonQuery();
        using var reader = connection.CreateCommand(
            "select name, type, type_desc from sys.objects where type = 'FN' and is_ms_shipped = 0").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("f", reader.GetString(0));
        AreEqual("FN", reader.GetString(1));
        AreEqual("SQL_SCALAR_FUNCTION", reader.GetString(2));
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void SysParameters_Surfaces_ReturnType_AsParamId0()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int, @y bigint) returns int as begin return @x end").ExecuteNonQuery();
        using var reader = connection.CreateCommand("""
            select name, parameter_id, is_output, is_nullable
            from sys.parameters
            where object_id = object_id('dbo.f','FN')
            order by parameter_id
        """).ExecuteReader();
        var rows = new List<(string Name, int Id, bool IsOutput, bool IsNullable)>();
        while (reader.Read())
            rows.Add((reader.GetString(0), reader.GetInt32(1), reader.GetBoolean(2), reader.GetBoolean(3)));
        HasCount(3, rows);
        AreEqual(("", 0, true, true), rows[0]);   // return type row
        AreEqual(("@x", 1, false, true), rows[1]);
        AreEqual(("@y", 2, false, true), rows[2]);
    }

    [TestMethod]
    public void ObjectId_With_FN_Filter_Routes_To_Function()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int) returns int as begin return @x end").ExecuteNonQuery();
        var idAsFunction = connection.CreateCommand("select object_id('dbo.f','FN')").ExecuteScalar();
        _ = IsInstanceOfType<int>(idAsFunction);
        // 'U' filter on a UDF should return NULL.
        IsTrue(connection.CreateCommand("select object_id('dbo.f','U')").ExecuteScalar() is DBNull);
    }

    [TestMethod]
    public void ObjectId_Without_Type_Filter_Finds_Function()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create function dbo.f(@x int) returns int as begin return @x end").ExecuteNonQuery();
        var id = connection.CreateCommand("select object_id('dbo.f')").ExecuteScalar();
        _ = IsInstanceOfType<int>(id);
    }

    /// <summary>WITH SCHEMABINDING parse-and-discard — accepted, no runtime semantic effect.</summary>
    [TestMethod]
    public void CreateFunction_WithSchemabinding_Accepted()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create function dbo.lpad(@v int) returns varchar(8) with schemabinding as begin return right('0000000' + cast(@v as varchar(8)), 8) end");
        AreEqual("00000042", simulation.ExecuteScalar("select dbo.lpad(42)"));
    }

    /// <summary>WITH EXECUTE AS OWNER parse-and-discard — no principal model.</summary>
    [TestMethod]
    public void CreateFunction_WithExecuteAsOwner_Accepted()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create function dbo.double_it(@v int) returns int with execute as owner as begin return @v * 2 end");
        AreEqual(84, simulation.ExecuteScalar("select dbo.double_it(42)"));
    }

    /// <summary>WITH SCHEMABINDING, EXECUTE AS OWNER — comma-separated multi-option shape.</summary>
    [TestMethod]
    public void CreateFunction_WithMultipleOptions_Accepted()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create function dbo.tripled(@v int) returns int with schemabinding, execute as owner as begin return @v * 3 end");
        AreEqual(15, simulation.ExecuteScalar("select dbo.tripled(5)"));
    }

    /// <summary>WITH RETURNS NULL ON NULL INPUT + SCHEMABINDING — order-independent.</summary>
    [TestMethod]
    public void CreateFunction_ReturnsNullOnNullInput_PairsWithSchemabinding()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create function dbo.safe_add(@a int, @b int) returns int with returns null on null input, schemabinding as begin return @a + @b end");
        _ = IsInstanceOfType<DBNull>(simulation.ExecuteScalar("select dbo.safe_add(null, 5)"));
        AreEqual(7, simulation.ExecuteScalar("select dbo.safe_add(3, 4)"));
    }

    /// <summary>
    /// A natively compiled function's body is one BEGIN ATOMIC block (Msg
    /// 10783 otherwise), and one missing its SCHEMABINDING is real's Msg 10796.
    /// </summary>
    [TestMethod]
    public void CreateFunction_NativeCompilation()
    {
        _ = new Simulation().AssertSqlError("create function dbo.bad(@v int) returns int with native_compilation, schemabinding as begin return @v end", 10783);
        _ = new Simulation().AssertSqlError("create function dbo.bad(@v int) returns int with native_compilation as begin return @v end", 10796);
    }

    // --- The body-introducing AS is optional for every function kind ---

    /// <summary>
    /// SQL Server's <c>CREATE FUNCTION</c> grammar takes the body-introducing
    /// <c>AS</c> as optional for all three function kinds; <c>CREATE
    /// PROCEDURE</c> doesn't share the licence. Probe-confirmed against SQL
    /// Server 2025.
    /// </summary>
    [TestMethod]
    public void ScalarFunction_WithoutAs_Creates()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("""
            create function dbo.f (@s nvarchar(10))
            returns nvarchar(20)
            begin
                return @s + 'x'
            end
            """);
        AreEqual("hix", sim.ExecuteScalar("select dbo.f('hi')"));
    }

    [TestMethod]
    public void InlineTvf_WithoutAs_Creates()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("""
            create function dbo.f (@n int)
            returns table
            return (select @n as v)
            """);
        AreEqual(3, sim.ExecuteScalar("select v from dbo.f(3)"));
    }

    [TestMethod]
    public void MultiStatementTvf_WithoutAs_Creates()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("""
            create function dbo.f (@n int)
            returns @r table (v int)
            begin
                insert into @r values (@n)
                return
            end
            """);
        AreEqual(9, sim.ExecuteScalar("select v from dbo.f(9)"));
    }

    [TestMethod]
    public void Procedure_WithoutAs_RaisesMsg156()
        => AreEqual("Incorrect syntax near the keyword 'BEGIN'.", new Simulation().AssertSqlError("""
            create procedure dbo.p
            BEGIN
                select 1 as v
            end
            """, 156).Message);

    // === RETURN conversion, DEFAULT arguments, RETURNS NULL ON NULL INPUT, EXEC ===

    [TestMethod]
    [Description("A RETURN value the declared type can't hold is Msg 220, not a crash.")]
    public void ReturnOverflow_IsMsg220()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function dbo.f() returns tinyint as begin return 300 end");
        _ = sim.AssertSqlError("select dbo.f()", 220);
    }

    [TestMethod]
    [Description("DEFAULT for a parameter with no default passes NULL; RETURNS NULL ON NULL INPUT short-circuits it.")]
    public void DefaultArgumentAndReturnsNullOnNullInput()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create function dbo.f(@x int) returns int as begin return isnull(@x, -1) end",
            "create function dbo.g(@x int = 5) returns int with returns null on null input as begin return 7 end");
        AreEqual(-1, sim.ExecuteScalar("select dbo.f(default)"));
        AreEqual(7, sim.ExecuteScalar("select dbo.g(default)"));
        AreEqual(DBNull.Value, sim.ExecuteScalar("select dbo.g(null)"));
    }

    [TestMethod]
    [Description("Both NULL-input options together are Msg 1052.")]
    public void ConflictingNullInputOptions_IsMsg1052()
        => _ = new Simulation().AssertSqlError(
            "create function dbo.f(@x int) returns int with returns null on null input, called on null input as begin return 1 end", 1052);

    [TestMethod]
    [Description("EXEC runs a scalar function, assigning its value to a return-status variable.")]
    public void ExecOfAScalarFunction_AssignsTheValue()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function dbo.f(@x int) returns int as begin return @x * 2 end");
        AreEqual(42, sim.ExecuteScalar("declare @r int; exec @r = dbo.f 21; select @r"));
    }

    [TestMethod]
    [Description("A call leaves the caller's @@ROWCOUNT as it was.")]
    public void Call_PreservesRowCount()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (a int); insert dbo.t values (1), (2), (3)",
            "create function dbo.f() returns int as begin declare @t table (a int); insert @t values (1), (2), (3), (4); return 1 end");
        using var connection = sim.CreateOpenConnection();
        using var reader = connection.CreateCommand("update dbo.t set a = a; select dbo.f() f, @@rowcount rc").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(3, reader.GetInt32(1));
    }

    [TestMethod]
    [DataRow("create function dbo.f(@x int output) returns int as begin return 1 end", 181)]
    [DataRow("create function dbo.f() returns text as begin return '' end", 2733)]
    [DataRow("create function dbo.f() returns int with execute as 'nosuch' as begin return 1 end", 15151)]
    [DataRow("create function sys.f() returns int as begin return 1 end", 2760)]
    [Description("CREATE FUNCTION header refusals.")]
    public void HeaderRefusals(string create, int number)
        => _ = new Simulation().AssertSqlError(create, number);

    [TestMethod]
    [Description("Dropping a function a computed column calls is Msg 3729 naming the table.")]
    public void DropOfAFunctionAComputedColumnCalls_IsMsg3729()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create function dbo.f(@x int) returns int with schemabinding as begin return @x end",
            "create table dbo.t (a int, c as dbo.f(a))");
        sim.AssertSqlError("drop function dbo.f", 3729, "Cannot DROP FUNCTION 'dbo.f' because it is being referenced by object 't'.");
    }

    /// <summary>What random calls of the built-in functions found wrong (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("date_bucket(second, 3, cast('23:59:59.9999999' as time))", "23:59:57")]
    [DataRow("date_bucket(hour, 3, cast('00:00' as time), cast('10:00' as time))", "22:00:00")]
    [DataRow("date_bucket(hour, 100000, cast('09:59:59' as time), cast('10:00' as time))", "18:00:00")]
    [DataRow("bit_count(cast(null as int))", null)]
    [DataRow("bit_count(cast(null as varbinary(4)))", null)]
    [DataRow("get_bit(cast(null as int), 99)", null)]
    [DataRow("set_bit(5, 1, cast(null as bit))", null)]
    [DataRow("left_shift(1, cast(null as int))", null)]
    [DataRow("cast(null as int) >> 1", null)]
    [DataRow("log(0.0, null)", null)]
    [DataRow("soundex('ASHCRAFT')", "A261")]
    [DataRow("soundex('Ashcraft')", "A226")]
    [DataRow("soundex('BOWHF')", "B100")]
    [DataRow("soundex(N'日本')", "0000")]
    [DataRow("soundex(N'Šab')", "0000")]
    [DataRow("soundex('Éb')", "É100")]
    [DataRow("difference('b', 'nHkfHb')", "0")]
    [DataRow("binary_checksum(1, null)", "1")]
    [DataRow("quotename(N'a' + nchar(0))", null)]
    [DataRow("convert(varchar(40), cast('11:59:59' as time(0)), 130)", "11:59:59AM")]
    [DataRow("convert(varchar(40), cast('01:59:59' as time(0)), 22)", " 1:59:59 AM")]
    [DataRow("convert(varchar(40), cast(cast(43000.7 as real) as datetime), 121)", "2017-09-24 16:46:52.500")]
    [DataRow("concat(switchoffset(cast('10:00' as time(0)), 60), '')", "1900-01-01 11:00:00 +01:00")]
    [DataRow("concat('[', coalesce(cast('a' as char(2)), cast('b' as char(5))), ']')", "[a    ]")]
    [DataRow("concat('[', iif(1 = 1, cast('a' as char(5)), cast('b' as varchar(2))), ']')", "[a    ]")]
    [DataRow("format(1.7e40, 'N0')", "17,000,000,000,000,000,000,000,000,000,000,000,000,000")]
    [DataRow("format(-1.23456789012345678e39, 'F1')", "-1234567890123460000000000000000000000000.0")]
    [DataRow("convert(varchar(40), cast('2024-02-29' as datetime), 130)", "20 ????? 1445 12:00:00:000AM")]
    [DataRow("1.5 + cast(1 as bit)", "2.5")]
    [DataRow("0.1 + cast(0 as bit)", "0.1")]
    public void Call_Answers(string expression, string? expected)
    {
        var value = new Simulation().ExecuteScalar($"select {expression}");
        AreEqual(expected, value is DBNull ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>A part of a char value is a varchar, unpadded, however its length is given.</summary>
    [TestMethod]
    [DataRow("left(c, n)", "[ab ]")]
    [DataRow("right(c, n)", "[   ]")]
    [DataRow("substring(c, 1, n)", "[ab ]")]
    [DataRow("substring(c, 2, len(c))", "[b ]")]
    [DataRow("left(w, n - 1)", "[ab]")]
    public void PartOfAChar_IsAsLongAsAsked(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"create table t (c char(5), w nchar(5), n int); insert t values ('ab', N'ab', 3); select concat('[', {expression}, ']') from t"));

    /// <summary>A bucket starting before its type's range is Msg 9835, and a part its type hasn't is refused for a NULL too.</summary>
    [TestMethod]
    [DataRow("date_bucket(year, 7, cast('0001-01-01' as date))", 9835)]
    [DataRow("date_bucket(second, 100000, cast('1753-01-01' as datetime))", 9835)]
    [DataRow("date_bucket(hour, 5, cast(null as date))", 9810)]
    [DataRow("bit_count(null)", 8116)]
    [DataRow("0.1 + cast(1 as bit)", 8115)]
    [DataRow("cast(1 as bit) * cast(0.25 as decimal(4, 4))", 8115)]
    public void Call_IsRefused(string expression, int number) => _ = new Simulation().AssertSqlError($"select {expression}", number);
}
