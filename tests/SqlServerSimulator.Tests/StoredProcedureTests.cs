using System.Data;
using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for stored procedures: CREATE / ALTER / DROP, EXEC
/// statement (positional / named / mixed / OUTPUT / DEFAULT), RETURN code
/// capture, multi-result-set forwarding, recursion limit, dynamic SQL
/// (EXEC (@sql), sp_executesql), the <see cref="CommandType.StoredProcedure"/>
/// entrypoint, and catalog-view surfaces. Probed against SQL Server 2025
/// (2026-05-12).
/// </summary>
[TestClass]
public sealed class StoredProcedureTests
{
    private static DbConnection Open() => new Simulation().CreateOpenConnection();

    private static SimulatedSqlException AssertSqlError(DbConnection connection, string sql, int errorNumber)
    {
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(sql).ExecuteScalar());
        AreEqual(errorNumber, ex.Number, $"expected Msg {errorNumber}");
        return ex;
    }

    /// <summary>A constant's sign goes with it, whatever its type, as an argument and as a default (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("-1.5, -1.5, -$1.5, -1.5", "-2147483648 -1.50 -1.5 -1.50")]
    [DataRow("@d = -7.25, @f = -1e3, @m = -2, @i = -2147483648", "-2147483648 -7.25 -1000 -2.00")]
    [DataRow("default", "-2147483648 -2.50 -0.0015 -3.25")]
    public void NegativeConstants_KeepTheirSign(string arguments, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create procedure p @d decimal(9, 2) = -2.5, @f float = -1.5e-3, @m money = -$3.25, @unused decimal(3, 1) = -1.5, @i int = -2147483648 as select concat(@i, ' ', @d, ' ', @f, ' ', @m)");
        AreEqual(expected, simulation.ExecuteScalar("exec p " + arguments));
    }

    [TestMethod]
    [DataRow("+1.5")]
    [DataRow("-'5'")]
    [DataRow("-0x10")]
    public void SignedConstants_NoGrammarTakes_Msg102(string argument)
        => _ = new Simulation().AssertSqlError($"exec sp_who {argument}", 102);

    [TestMethod]
    public void Create_With_BeginEnd_Body()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as begin select 1 as v end").ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand("exec dbo.p").ExecuteScalar());
    }

    [TestMethod]
    public void Create_Bare_Statement_Body_NoBeginEnd()
    {
        // Probe-confirmed: CREATE PROC p AS SELECT 1 works without BEGIN/END.
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as select 42 as v").ExecuteNonQuery();
        AreEqual(42, connection.CreateCommand("exec dbo.p").ExecuteScalar());
    }

    [TestMethod]
    public void Create_MultiStatement_Body_NoBeginEnd_YieldsMultipleResultSets()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @x int as select @x as first; select @x + 1 as second").ExecuteNonQuery();
        using var reader = connection.CreateCommand("exec dbo.p @x = 5").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(5, reader.GetInt32(0));
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(6, reader.GetInt32(0));
    }

    [TestMethod]
    public void Create_Empty_Body_Succeeds()
    {
        // Probe-confirmed: `CREATE PROC p AS` (nothing after AS) is legal.
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as").ExecuteNonQuery();
        AreEqual(-1, connection.CreateCommand("exec dbo.p").ExecuteNonQuery());
    }

    [TestMethod]
    public void Parens_Around_Parameter_List_Are_Optional()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p (@x int, @y int) as select @x + @y as s").ExecuteNonQuery();
        AreEqual(7, connection.CreateCommand("exec dbo.p 3, 4").ExecuteScalar());
    }

    [TestMethod]
    public void Exec_Positional_Args()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int, @b int as select @a + @b as s").ExecuteNonQuery();
        AreEqual(30, connection.CreateCommand("exec dbo.p 10, 20").ExecuteScalar());
    }

    [TestMethod]
    public void Exec_Named_Args()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int, @b int as select @a * 100 + @b as s").ExecuteNonQuery();
        AreEqual(305, connection.CreateCommand("exec dbo.p @a = 3, @b = 5").ExecuteScalar());
        AreEqual(305, connection.CreateCommand("exec dbo.p @b = 5, @a = 3").ExecuteScalar());
    }

    [TestMethod]
    public void Exec_Mixed_Positional_Then_Named()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int, @b int as select @a, @b").ExecuteNonQuery();
        using var reader = connection.CreateCommand("exec dbo.p 1, @b = 2").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        AreEqual(2, reader.GetInt32(1));
    }

    [TestMethod]
    public void Exec_Named_Then_Positional_Raises_Msg119()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int, @b int as select @a, @b").ExecuteNonQuery();
        _ = AssertSqlError(connection, "exec dbo.p @a = 1, 2", 119);
    }

    [TestMethod]
    public void Exec_Default_Keyword()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @x int = 99 as select @x as x").ExecuteNonQuery();
        AreEqual(99, connection.CreateCommand("exec dbo.p DEFAULT").ExecuteScalar());
        AreEqual(99, connection.CreateCommand("exec dbo.p").ExecuteScalar());
        AreEqual(7, connection.CreateCommand("exec dbo.p @x = 7").ExecuteScalar());
    }

    [TestMethod]
    public void Exec_Missing_Required_Param_Raises_Msg201()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int as select @a").ExecuteNonQuery();
        var ex = AssertSqlError(connection, "exec dbo.p", 201);
        StringEnding(ex.Message, "expects parameter '@a', which was not supplied.");
    }

    [TestMethod]
    public void Exec_Unknown_Named_Param_Raises_Msg201()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int as select @a").ExecuteNonQuery();
        _ = AssertSqlError(connection, "exec dbo.p @nope = 1", 201);
    }

    /// <summary>
    /// A named argument that names no parameter is Msg 8145 once every
    /// required parameter is supplied (probed 2026-09-23).
    /// </summary>
    [TestMethod]
    public void Exec_Unknown_Named_Param_WithEveryRequiredSupplied_Raises_Msg8145()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int = 1 as select @a").ExecuteNonQuery();
        AreEqual("@nope is not a parameter for procedure p.", AssertSqlError(connection, "exec dbo.p @nope = 1", 8145).Message);
    }

    /// <summary>
    /// The argument count is judged before any name: more arguments than
    /// parameters is Msg 8144 even when one names no parameter, and any
    /// argument to a procedure declaring none is Msg 8146 (probed 2026-09-25
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create procedure p @a int as select @a", "exec p @a = 1, @zz = 1", 8144, "Procedure or function p has too many arguments specified.")]
    [DataRow("create procedure p @a int = 0, @b int = 0 as select @a", "exec p @zz = 1, @a = 2, @b = 3", 8144, "Procedure or function p has too many arguments specified.")]
    [DataRow("create procedure p as select 1", "exec p @zz = 1", 8146, "Procedure p has no parameters and arguments were supplied.")]
    [DataRow("create procedure p as select 1", "exec p 1", 8146, "Procedure p has no parameters and arguments were supplied.")]
    public void Exec_ArgumentCount_IsJudgedBeforeNames(string create, string exec, int number, string message)
    {
        using var connection = Open();
        _ = connection.CreateCommand(create).ExecuteNonQuery();
        AreEqual(message, AssertSqlError(connection, exec, number).Message);
    }

    /// <summary>
    /// An argument-binding error reports line 0 and names the procedure as
    /// the EXEC spelled it (probed 2026-09-23).
    /// </summary>
    [TestMethod]
    [DataRow("select 1\nexec dbo.p", 201, "dbo.p")]
    [DataRow("exec P 1, 2", 8144, "P")]
    public void Exec_BindingErrors_ReportLineZeroAndTheCalledProcedure(string sql, int number, string procedure)
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int as select @a").ExecuteNonQuery();
        var ex = AssertSqlError(connection, sql, number);
        AreEqual(0, ex.LineNumber);
        AreEqual(procedure, ex.Procedure);
    }

    [TestMethod]
    public void Exec_Too_Many_Args_Raises_Msg8144()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int as select @a").ExecuteNonQuery();
        _ = AssertSqlError(connection, "exec dbo.p 1, 2, 3", 8144);
    }

    [TestMethod]
    public void Exec_Duplicate_Named_Arg_Raises_Msg8143()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int, @b int = 0 as select @a").ExecuteNonQuery();
        var ex = AssertSqlError(connection, "exec dbo.p @a = 1, @a = 2", 8143);
        AreEqual(0, ex.LineNumber);
        AreEqual("dbo.p", ex.Procedure);
        // A positional argument binds the parameter a later name repeats.
        _ = AssertSqlError(connection, "exec dbo.p 1, @a = 2", 8143);
    }

    /// <summary>
    /// Real counts the arguments before it looks at their names, so a repeated
    /// name to a one-parameter procedure is a surplus argument (probed
    /// 2026-10-06 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Exec_Duplicate_Named_Arg_Past_The_Parameter_Count_Raises_Msg8144()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int as select @a").ExecuteNonQuery();
        var ex = AssertSqlError(connection, "exec dbo.p @a = 1, @a = 2", 8144);
        AreEqual(0, ex.LineNumber);
        _ = connection.CreateCommand("create procedure dbo.q as select 1").ExecuteNonQuery();
        _ = AssertSqlError(connection, "exec dbo.q @a = 1, @a = 2", 8146);
        _ = AssertSqlError(connection, "exec dbo.nosuch @a = 1, @a = 2", 2812);
        // An untaken branch never binds the call.
        AreEqual(5, connection.CreateCommand("if 1 = 0 exec dbo.p @a = 1, @a = 2; select 5").ExecuteScalar());
    }

    /// <summary>
    /// After the count and Msg 201, each argument binds in the order written:
    /// a repeated name, an OUTPUT the parameter doesn't declare and a value
    /// that won't convert are reported as the walk meets them, while an
    /// unknown name waits for the end and stops the repeated-name check
    /// (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec dbo.p @b = 1, @b = 2", 201)]
    [DataRow("exec dbo.p @a = 1, @a = 'x'", 8143)]
    [DataRow("exec dbo.p @a = 'x', @a = 1", 8114)]
    [DataRow("exec dbo.p @a = 1, @z = 2, @z = 3", 8145)]
    [DataRow("exec dbo.p @z = 1, @a = 'x'", 8114)]
    [DataRow("exec dbo.p @z = 1, @a = 1, @a = 2", 8145)]
    [DataRow("exec dbo.p @a = 1, @a = 2, @z = 1", 8143)]
    [DataRow("declare @v int = 1; exec dbo.p @a = @v output, @b = 'x'", 8162)]
    [DataRow("declare @v int = 1; exec dbo.p @a = 'x', @b = @v output", 8114)]
    [DataRow("declare @v int = 1; exec dbo.p @z = 1, @a = @v output", 8162)]
    [DataRow("declare @d date = '2020-01-01'; exec dbo.p @a = 1, @b = @d, @b = 2", 206)]
    public void Exec_Argument_Errors_Follow_The_Written_Order(string call, int number)
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @a int, @b int = 0, @c int = 0 as select @a").ExecuteNonQuery();
        var ex = AssertSqlError(connection, call, number);
        AreEqual(0, ex.LineNumber, call);
        AreEqual("dbo.p", ex.Procedure, call);
    }

    /// <summary>
    /// <c>EXEC</c> of a scalar function finds a one-part name and reports a
    /// repeated name under the function (probed 2026-10-06 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    public void Exec_Scalar_Function_Duplicate_Named_Arg_Raises_Msg8143()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function f (@a int, @b int = 0) returns int as begin return @a + @b end");
        AreEqual(3, sim.ExecuteScalar("declare @r int; exec @r = f @a = 1, @b = 2; select @r"));
        var ex = sim.AssertSqlError("declare @r int; exec @r = f @a = 1, @a = 2; select @r", 8143);
        AreEqual(0, ex.LineNumber);
        AreEqual("f", ex.Procedure);
    }

    [TestMethod]
    public void Exec_Missing_Proc_Raises_Msg2812()
    {
        using var connection = Open();
        _ = AssertSqlError(connection, "exec dbo.nonexistent", 2812);
    }

    [TestMethod]
    public void Exec_Unqualified_Name_Resolves_To_Dbo()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as select 'found' as v").ExecuteNonQuery();
        AreEqual("found", connection.CreateCommand("exec p").ExecuteScalar());
    }

    [TestMethod]
    public void Return_Default_Is_Zero()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as select 1").ExecuteNonQuery();
        using var reader = connection.CreateCommand("declare @rc int = -1; exec @rc = dbo.p; select @rc as rc;").ExecuteReader();
        // First result set is from the proc body's SELECT 1
        IsTrue(reader.Read());
        // Second result set has rc
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(0, reader.GetInt32(0));
    }

    [TestMethod]
    public void Return_Value_Captured()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @x int as return @x * 10").ExecuteNonQuery();
        using var reader = connection.CreateCommand("declare @rc int; exec @rc = dbo.p 7; select @rc as rc;").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(70, reader.GetInt32(0));
    }

    [TestMethod]
    public void Return_Null_Coerces_To_Zero()
    {
        // Probe-confirmed: RETURN NULL → rc=0 (NOT NULL).
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as return null").ExecuteNonQuery();
        using var reader = connection.CreateCommand("declare @rc int = -1; exec @rc = dbo.p; select @rc as rc;").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(0, reader.GetInt32(0));
    }

    [TestMethod]
    public void Return_NonCoercible_String_Raises_Msg245()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as return 'abc'").ExecuteNonQuery();
        _ = AssertSqlError(connection, "declare @rc int; exec @rc = dbo.p; select @rc;", 245);
    }

    [TestMethod]
    public void Return_Exits_Early_NoSubsequentStatements()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as select 'a' as v; return; select 'b' as v;").ExecuteNonQuery();
        using var reader = connection.CreateCommand("exec dbo.p").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("a", reader.GetString(0));
        IsFalse(reader.NextResult());
    }

    [TestMethod]
    public void Output_Parameter_Writeback_Text_Form()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @inout int output as set @inout = @inout * 10").ExecuteNonQuery();
        using var reader = connection.CreateCommand("declare @a int = 5; exec dbo.p @a output; select @a as a;").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(50, reader.GetInt32(0));
    }

    [TestMethod]
    public void Output_Parameter_Missing_Output_Keyword_Does_Not_Writeback()
    {
        // Probe-confirmed: caller that forgets OUTPUT keeps the original value.
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @out int output as set @out = 99").ExecuteNonQuery();
        using var reader = connection.CreateCommand("declare @a int = 5; exec dbo.p @a; select @a as a;").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(5, reader.GetInt32(0));
    }

    [TestMethod]
    public void RecursionLimit_32_Raises_Msg217()
    {
        using var connection = Open();
        _ = connection.CreateCommand("""
            create procedure dbo.p_rec @n int, @acc int output as
            if @n > 0 begin
              set @acc = @acc + @n;
              declare @next int = @n - 1;
              exec dbo.p_rec @next, @acc output;
            end
        """).ExecuteNonQuery();
        // 50 levels — exceeds cap
        _ = AssertSqlError(connection, "declare @s int = 0; exec dbo.p_rec 50, @s output; select @s;", 217);
    }

    [TestMethod]
    public void Alter_Procedure_Preserves_ObjectId_And_Updates_Body()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as select 1 as v").ExecuteNonQuery();
        var idBefore = connection.CreateCommand("select object_id from sys.procedures where name = 'p'").ExecuteScalar();
        _ = connection.CreateCommand("alter procedure dbo.p as select 2 as v").ExecuteNonQuery();
        var idAfter = connection.CreateCommand("select object_id from sys.procedures where name = 'p'").ExecuteScalar();
        AreEqual(idBefore, idAfter);
        AreEqual(2, connection.CreateCommand("exec dbo.p").ExecuteScalar());
    }

    [TestMethod]
    public void Alter_Procedure_Missing_Raises_Msg208()
    {
        using var connection = Open();
        _ = AssertSqlError(connection, "alter procedure dbo.never_existed as select 1", 208);
    }

    [TestMethod]
    public void Create_Procedure_Duplicate_Raises_Msg2714()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as select 1").ExecuteNonQuery();
        _ = AssertSqlError(connection, "create procedure dbo.p as select 2", 2714);
    }

    [TestMethod]
    public void CreateOrAlter_Works_On_Missing_And_Existing()
    {
        using var connection = Open();
        // First call: creates
        _ = connection.CreateCommand("create or alter procedure dbo.p as select 1 as v").ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand("exec dbo.p").ExecuteScalar());
        // Second call: replaces
        _ = connection.CreateCommand("create or alter procedure dbo.p as select 2 as v").ExecuteNonQuery();
        AreEqual(2, connection.CreateCommand("exec dbo.p").ExecuteScalar());
    }

    [TestMethod]
    public void Drop_Procedure_Missing_Raises_Msg3701()
    {
        using var connection = Open();
        var ex = AssertSqlError(connection, "drop procedure dbo.never_existed", 3701);
        StringContains(ex.Message, "Cannot drop the procedure");
    }

    [TestMethod]
    public void Drop_Procedure_IfExists_Missing_Silent()
    {
        using var connection = Open();
        _ = connection.CreateCommand("drop procedure if exists dbo.never_existed").ExecuteNonQuery();
    }

    [TestMethod]
    public void With_RecompileAndEncryption_AreParsedAndIgnored()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p with recompile, encryption as select 1 as v").ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand("exec dbo.p").ExecuteScalar());
    }

    [TestMethod]
    public void With_ExecuteAsCaller_IsParsedAndIgnored()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p with execute as caller as select 1 as v").ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand("exec dbo.p").ExecuteScalar());
    }

    [TestMethod]
    public void CommandType_StoredProcedure_Input_Output_ReturnValue()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @x int, @out int output as set @out = @x * 10; return @x + 1").ExecuteNonQuery();

        using var cmd = connection.CreateCommand();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "dbo.p";
        var pIn = cmd.CreateParameter();
        pIn.ParameterName = "@x";
        pIn.DbType = DbType.Int32;
        pIn.Value = 7;
        _ = cmd.Parameters.Add(pIn);
        var pOut = cmd.CreateParameter();
        pOut.ParameterName = "@out";
        pOut.DbType = DbType.Int32;
        pOut.Direction = ParameterDirection.Output;
        _ = cmd.Parameters.Add(pOut);
        var pRc = cmd.CreateParameter();
        pRc.ParameterName = "@rc";
        pRc.DbType = DbType.Int32;
        pRc.Direction = ParameterDirection.ReturnValue;
        _ = cmd.Parameters.Add(pRc);

        _ = cmd.ExecuteNonQuery();
        AreEqual(70, pOut.Value);
        AreEqual(8, pRc.Value);
    }

    /// <summary>
    /// A collection names a parameter that has no name, so a procedure finds
    /// none of its own among them; what a DB-Library client sends unnamed binds
    /// by its place (the TDS endpoint's own parameters).
    /// </summary>
    [TestMethod]
    public void CommandType_StoredProcedure_UnnamedParameters_AreNamedByTheCollection()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p @x int as select @x").ExecuteNonQuery();
        using var cmd = connection.CreateCommand();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "dbo.p";
        for (var i = 0; i < 2; i++)
        {
            var parameter = cmd.CreateParameter();
            parameter.Value = 5;
            _ = cmd.Parameters.Add(parameter);
        }
        AreEqual("Parameter1 Parameter2", $"{cmd.Parameters[0].ParameterName} {cmd.Parameters[1].ParameterName}");
        cmd.Parameters.RemoveAt(1);
        AreEqual(201, Throws<SimulatedSqlException>(cmd.ExecuteScalar).Number);
    }

    [TestMethod]
    public void Dynamic_Sql_EXEC_StringLiteral()
    {
        using var connection = Open();
        AreEqual(7, connection.CreateCommand("exec ('select 7')").ExecuteScalar());
    }

    [TestMethod]
    public void Dynamic_Sql_EXEC_OuterVars_NotVisible()
    {
        // Probe-confirmed: outer @vars don't propagate; Msg 137 fires.
        using var connection = Open();
        _ = AssertSqlError(connection, "declare @x int = 99; exec ('select @x')", 137);
    }

    [TestMethod]
    public void SpExecuteSql_With_Params()
    {
        using var connection = Open();
        AreEqual(42, connection.CreateCommand("exec sp_executesql N'select @p * 2', N'@p int', @p = 21").ExecuteScalar());
    }

    [TestMethod]
    public void SpExecuteSql_Output_Param_Writeback()
    {
        using var connection = Open();
        using var reader = connection.CreateCommand("declare @result int; exec sp_executesql N'set @out = 123', N'@out int output', @out = @result output; select @result;").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(123, reader.GetInt32(0));
    }

    // === sp_executesql's first two arguments bind by POSITION ===
    //
    // Real accepts a `@name =` prefix on them and does not check the name:
    // `@stmt`, `@statement`, `@sql` and `@nonsense` all run the statement
    // (probe-confirmed against SQL Server 2025). Only the trailing value
    // arguments are matched against the declaration list. `@statement =` is
    // what the SSMS / DacFx "create the stub if it isn't there" idiom emits,
    // so this is the common spelling rather than an exotic one.

    [TestMethod]
    [DataRow("@stmt")]
    [DataRow("@statement")]
    [DataRow("@sql")]
    [DataRow("@nonsense")]      // real doesn't check the name, so neither do we
    [DataRow("@STATEMENT")]     // and the comparison is case-insensitive anyway
    public void SpExecuteSql_FirstArgumentByAnyName_Runs(string name)
    {
        using var connection = Open();
        AreEqual(7, connection.CreateCommand($"exec sp_executesql {name} = N'select 7'").ExecuteScalar());
    }

    [TestMethod]
    public void SpExecuteSql_SecondArgumentByName_Runs()
    {
        using var connection = Open();
        AreEqual(42, connection.CreateCommand(
            "exec sp_executesql @stmt = N'select @p * 2', @params = N'@p int', @p = 21").ExecuteScalar());
    }

    [TestMethod]
    public void SpExecuteSql_NamesDoNotReorderTheFirstTwoArguments()
    {
        // Naming the declarations first doesn't make them the declarations.
        // Msg 8178 quotes the query it assembled, so the message itself shows
        // which argument became which: the first one *written* is the
        // statement whatever it was called (probe-confirmed).
        using var connection = Open();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "exec sp_executesql @params = N'select 5 as v', @stmt = N'@x int'").ExecuteScalar());
        AreEqual(8178, ex.Number);
        StringContains(ex.Message, "'(@x int)select 5 as v'");
    }

    // The declarations parse as the parenthesized list Msg 8178 prints, so a
    // list that ends early is a syntax error near that closing parenthesis
    // (probed 2026-09-25 against SQL Server 2025).
    [TestMethod]
    [DataRow("@p int,", ")")]
    [DataRow("@p", ")")]
    [DataRow("@p int, @q", ")")]
    [DataRow("@p int x", "x")]
    public void SpExecuteSql_MalformedDeclarations_AreASyntaxError(string declarations, string near)
        => new Simulation().ValidateSyntaxError($"exec sp_executesql N'select 1', N'{declarations}'", near);

    // A declaration may carry a constant default, before OUTPUT, which an
    // unsupplied parameter takes (probed 2026-09-25 against SQL Server 2025).
    [TestMethod]
    [DataRow("N'@a int, @b int = 5', @a = 1", "1|5")]
    [DataRow("N'@a int = -5, @b varchar(5) = ''xy'''", "-5|xy")]
    [DataRow("N'@a int = null, @b int = default output'", "|")]
    [DataRow("N'@a int = 5 output, @b int = 6', @b = 7", "5|7")]
    public void SpExecuteSql_DeclarationDefaults_FillUnsuppliedParameters(string arguments, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"exec sp_executesql N'select concat(@a, ''|'', @b)', {arguments}"));

    [TestMethod]
    [DataRow("N'@b int output = 5'", 102)]
    [DataRow("N'@b int = 1+1'", 102)]
    [DataRow("N'@b int = @x'", 137)]
    public void SpExecuteSql_DeclarationDefault_IsAConstantBeforeOutput(string declarations, int number)
        => _ = new Simulation().AssertSqlError($"exec sp_executesql N'select @b', {declarations}", number);

    [TestMethod]
    public void SpExecuteSql_TextAfterTheDeclarationList_Raises4124()
        => new Simulation().AssertSqlError("exec sp_executesql N'select 1', N'@p int) select (1'", 4124, "The parameters supplied for the batch are not valid.");

    // A declaration string that is itself a query — the transposed-arguments
    // shape — reads as a complete parenthesized query, so the statement text
    // after it is Msg 4124; a query the parse can't finish is its own syntax
    // error, at line 1 (probed 2026-09-29 against SQL Server 2025).
    [TestMethod]
    [DataRow("select 2", 4124, "The parameters supplied for the batch are not valid.")]
    [DataRow("select 2 from nosuch", 4124, "The parameters supplied for the batch are not valid.")]
    [DataRow("select 1 union select 2", 4124, "The parameters supplied for the batch are not valid.")]
    [DataRow("(select 2)", 4124, "The parameters supplied for the batch are not valid.")]
    [DataRow("select", 102, "Incorrect syntax near ')'.")]
    [DataRow("(1)", 102, "Incorrect syntax near '1'.")]
    [DataRow("(@a int) x", 102, "Incorrect syntax near '@a'.")]
    [DataRow("select 2 order by 1", 156, "Incorrect syntax near the keyword 'order'.")]
    [DataRow("select 2 option (recompile)", 156, "Incorrect syntax near the keyword 'option'.")]
    [DataRow("select 2; select 3", 102, "Incorrect syntax near ';'.")]
    [DataRow("select 2) x (", 102, "Incorrect syntax near 'x'.")]
    public void SpExecuteSql_DeclarationsThatAreAQuery_ReadAsAParenthesizedQuery(string declarations, int number, string message)
    {
        var error = new Simulation().AssertSqlError($"select 1\nexec sp_executesql N'select 1', N'{declarations}'", number).Errors[0];
        AreEqual(message, error.Message);
        AreEqual(1, error.LineNumber);
    }

    [TestMethod]
    public void SpExecuteSql_DeclarationsThatAreAQuery_DrawNothingFromASequence()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create sequence s");
        _ = sim.AssertSqlError("exec sp_executesql N'select 1', N'select next value for s'", 4124);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.sequences where name = 's' and last_used_value is null"));
    }

    [TestMethod]
    public void SpExecuteSql_BlankDeclarations_DeclareNothing()
        => AreEqual(1, new Simulation().ExecuteScalar("exec sp_executesql N'select 1', N' '"));

    // === Every declared parameter has to be supplied ===

    [TestMethod]
    public void SpExecuteSql_DeclaredParameterNotSupplied_Raises8178()
    {
        using var connection = Open();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "exec sp_executesql N'select @x as v', N'@x int'").ExecuteScalar());
        AreEqual(8178, ex.Number);
        // The quoted text is the two argument strings verbatim.
        StringContains(ex.Message, "The parameterized query '(@x int)select @x as v' expects the parameter '@x', which was not supplied.");
    }

    [TestMethod]
    public void SpExecuteSql_ExplicitNullSatisfiesADeclaredParameter()
    {
        using var connection = Open();
        AreEqual(DBNull.Value, connection.CreateCommand(
            "exec sp_executesql N'select @x as v', N'@x int', @x = null").ExecuteScalar());
    }

    [TestMethod]
    public void SpExecuteSql_SeveralMissing_NamesTheFirstDeclared()
    {
        using var connection = Open();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "exec sp_executesql N'select @x + @y as v', N'@x int, @y int', @y = 2").ExecuteScalar());
        StringContains(ex.Message, "expects the parameter '@x'");
    }

    [TestMethod]
    public void SpExecuteSql_OutputParameterMustBeSuppliedToo()
    {
        using var connection = Open();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "declare @o int; exec sp_executesql N'set @o = 1', N'@o int output'").ExecuteScalar());
        AreEqual(8178, ex.Number);
    }

    /// <summary>
    /// <c>EXEC @v</c> invokes the procedure a character-string variable names,
    /// with the same argument and return-code grammar as a written name.
    /// </summary>
    [TestMethod]
    [DataRow("declare @n varchar(50) = '[dbo].[p]'; exec @n 7", 7)]
    [DataRow("declare @n sysname = 'p'; exec @n @a = 3", 3)]
    [DataRow("declare @n sysname = 'p'; exec @n", 5)]
    public void ExecVariable_InvokesTheNamedProcedure(string sql, int expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create proc p @a int = 5 as select @a");
        AreEqual(expected, simulation.ExecuteScalar(sql));
    }

    [TestMethod]
    [DataRow("declare @n sysname; exec @n", 2812, "Could not find stored procedure ''.")]
    [DataRow("declare @n nvarchar(50) = N'select 1'; exec @n", 2812, "Could not find stored procedure 'select 1'.")]
    [DataRow("declare @n nvarchar(50) = N'x[p]'; exec @n", 203, "The name 'x[p]' is not a valid identifier.")]
    [DataRow("declare @n nvarchar(50) = N''; exec @n", 203, "The name '' is not a valid identifier.")]
    [DataRow("declare @n int = 5; exec @n", 8199, "In EXECUTE <procname>, procname can only be a literal or variable of type char, varchar, nchar, or nvarchar.")]
    public void ExecVariable_Refusals(string sql, int number, string message)
        => new Simulation().AssertSqlError(sql, number, message);

    /// <summary>
    /// Binding converts each argument to its parameter's type, and any failure
    /// is Msg 8114 state 5 at line 0 — not the Msg 245 / 220 / 241 a CAST of
    /// the same value raises — while a malformed xml value keeps its own
    /// parse error at line 0.
    /// </summary>
    [TestMethod]
    [DataRow("exec sp_executesql N'select @i', N'@i int', @i = 'x'", 8114, "Error converting data type varchar to int.")]
    [DataRow("exec sp_executesql N'select @i', N'@i tinyint', @i = 300", 8114, "Error converting data type int to tinyint.")]
    [DataRow("exec sp_executesql N'select @d', N'@d date', @d = 'zzz'", 8114, "Error converting data type varchar to date.")]
    [DataRow("exec sp_executesql N'select @x', N'@x xml', @x = '<a>'", 9400, "XML parsing: line 1, character 3, unexpected end of input")]
    [DataRow("create proc p @i int as select @i;\nexec p @i = 'x'", 8114, "Error converting data type varchar to int.")]
    [DataRow("create proc p @i tinyint as select @i;\nexec p 300", 8114, "Error converting data type int to tinyint.")]
    [DataRow("create proc p @x xml as select @x;\nexec p @x = '<a>'", 9400, "XML parsing: line 1, character 3, unexpected end of input")]
    public void ArgumentConversionFailure_ReportsAtLineZero(string sql, int number, string message)
    {
        var simulation = new Simulation();
        var statements = sql.Split('\n');
        for (var i = 0; i < statements.Length - 1; i++)
            _ = simulation.ExecuteNonQuery(statements[i]);
        var ex = simulation.AssertSqlError(statements[^1], number);
        AreEqual(message, ex.Message);
        AreEqual(0, ex.LineNumber);
    }

    [TestMethod]
    public void SpExecuteSql_UndeclaredArgumentName_Raises8144()
    {
        using var connection = Open();
        // Real names an empty procedure here, so the message carries the
        // double space that leaves behind.
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "exec sp_executesql N'select 1 as v', N'@x int', @x = 1, @zz = 2").ExecuteScalar());
        AreEqual(8144, ex.Number);
        StringContains(ex.Message, "Procedure or function  has too many arguments specified.");
    }

    [TestMethod]
    public void SpExecuteSql_MissingDeclarationBeatsAnUnknownName()
    {
        // Both are wrong; real reports the missing declaration first.
        using var connection = Open();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "exec sp_executesql N'select @x as v', N'@x int', @zz = 1").ExecuteScalar());
        AreEqual(8178, ex.Number);
    }

    [TestMethod]
    public void SpExecuteSql_PositionalAfterNamed_Raises119()
    {
        // The rule spans the whole argument list, so naming the *first*
        // argument already obliges the second to be named.
        using var connection = Open();
        _ = AssertSqlError(connection,
            "exec sp_executesql @stmt = N'select @x as v', N'@x int', @x = 9", 119);
    }

    [TestMethod]
    public void SpExecuteSql_TrailingValueArgumentsBindByName()
    {
        // Supplied in the opposite order to the declarations: name-matched
        // gives x=1, positional would give x=2.
        using var connection = Open();
        using var reader = connection.CreateCommand(
            "exec sp_executesql N'select @x as x, @y as y', N'@x int, @y int', @y = 2, @x = 1").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        AreEqual(2, reader.GetInt32(1));
    }

    [TestMethod]
    public void SpExecuteSql_CreateStubIfAbsentIdiom_Creates()
    {
        // The reported shape, verbatim in structure: the guard, the two-part
        // procedure name, the named @statement, and a body that is just `AS`.
        using var connection = Open();
        _ = connection.CreateCommand("""
            IF NOT EXISTS (SELECT * FROM sys.objects
                           WHERE object_id = OBJECT_ID(N'[dbo].[xchk_stub]') AND type in (N'P', N'PC'))
            BEGIN
               EXEC dbo.sp_executesql @statement = N'CREATE PROCEDURE [dbo].[xchk_stub] AS'
            END
            """).ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand(
            "select count(*) from sys.objects where name = 'xchk_stub' and type = 'P'").ExecuteScalar());
    }

    [TestMethod]
    public void SpExecuteSql_CreateStubIfAbsentIdiom_IsIdempotent()
    {
        using var connection = Open();
        const string Idiom = """
            IF NOT EXISTS (SELECT * FROM sys.objects
                           WHERE object_id = OBJECT_ID(N'[dbo].[xchk_stub2]') AND type in (N'P', N'PC'))
            BEGIN
               EXEC dbo.sp_executesql @statement = N'CREATE PROCEDURE [dbo].[xchk_stub2] AS'
            END
            """;
        _ = connection.CreateCommand(Idiom).ExecuteNonQuery();
        // The guard has to see the procedure the first run created, or the
        // second run raises Msg 2714 on the duplicate name.
        _ = connection.CreateCommand(Idiom).ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand(
            "select count(*) from sys.objects where name = 'xchk_stub2' and type = 'P'").ExecuteScalar());
    }

    [TestMethod]
    public void Catalog_Sys_Procedures_Lists_Created_Procs()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p1 as select 1").ExecuteNonQuery();
        _ = connection.CreateCommand("create procedure dbo.p2 as select 2").ExecuteNonQuery();
        var names = new List<string>();
        using var reader = connection.CreateCommand("select name from sys.procedures order by name").ExecuteReader();
        while (reader.Read()) names.Add(reader.GetString(0));
        CollectionAssert.AreEqual(new[] { "p1", "p2" }, names);
    }

    [TestMethod]
    public void Catalog_Sys_Procedures_FullModeledColumnSet_Resolves()
    {
        // The SMO StoredProcedure property-bag reads is_auto_executed (projected
        // as [Startup]) alongside the rest; a missing column fails the whole bag
        // query Msg 207 and every StoredProcedure property errors. It is 0 until
        // sp_procoption marks the procedure for startup.
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as select 1").ExecuteNonQuery();
        using var reader = connection.CreateCommand("""
            select object_id, name, schema_id, type, type_desc, create_date,
                   modify_date, is_ms_shipped, is_auto_executed
            from sys.procedures where name = 'p'
            """).ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("p", reader.GetString(1));
        IsFalse(reader.GetBoolean(7));  // is_ms_shipped
        IsFalse(reader.GetBoolean(8));  // is_auto_executed
    }

    [TestMethod]
    public void Catalog_Sys_Objects_TypeP()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as select 1").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select type, type_desc from sys.objects where name = 'p' and type = 'P '").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("P ", reader.GetString(0));
        AreEqual("SQL_STORED_PROCEDURE", reader.GetString(1));
    }

    [TestMethod]
    public void ObjectId_With_Type_P_Resolves_Procedures()
    {
        using var connection = Open();
        _ = connection.CreateCommand("create procedure dbo.p as select 1").ExecuteNonQuery();
        var id = connection.CreateCommand("select object_id('dbo.p', 'P')").ExecuteScalar();
        IsGreaterThan(0, IsInstanceOfType<int>(id));
    }

    // -- WITH NATIVE_COMPILATION / SCHEMABINDING + BEGIN ATOMIC body --
    // Tests cover the natively-compiled procedure shape SqlPackage emits in
    // bacpacs (WWI-Full's Website.RecordColdRoomTemperatures is the canonical
    // example); the rules themselves are MemoryOptimizedTableTests'.

    private const string MemoryOptimizedContainer = """
        alter database current add filegroup fx contains memory_optimized_data;
        alter database current add file (name = 'c1', filename = '/data/c1') to filegroup fx
        """;

    [TestMethod]
    public void Create_With_NativeCompilation_Schemabinding_Parses()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create procedure dbo.p
            with native_compilation, schemabinding, execute as owner
            as
            begin atomic with (transaction isolation level = snapshot, language = N'English')
                select 1;
            end
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.procedures where name = 'p'"));
    }

    [TestMethod]
    public void BeginAtomic_Body_Runs()
    {
        // Verify the BEGIN ATOMIC body actually dispatches: a procedure with
        // a body that inserts into a table should land the row when EXEC'd.
        var sim = new Simulation();
        sim.ExecuteBatches(
            MemoryOptimizedContainer,
            "create table dbo.t (id int not null primary key nonclustered, v int) with (memory_optimized = on)",
            """
            create procedure dbo.add_row @id int, @v int
            with native_compilation, schemabinding, execute as owner
            as
            begin atomic with (transaction isolation level = snapshot, language = N'us_english')
                insert into dbo.t (id, v) values (@id, @v);
            end
            """,
            "exec dbo.add_row 1, 100",
            "exec dbo.add_row 2, 200");
        AreEqual(2, sim.ExecuteScalar("select count(*) from t"));
        AreEqual(200, sim.ExecuteScalar("select v from t where id = 2"));
    }

    [TestMethod]
    public void BeginAtomic_With_TryCatch_Body()
    {
        // Mirrors WWI-Full's Website.RecordColdRoomTemperatures shape:
        // BEGIN ATOMIC WITH (...) wrapping a BEGIN TRY / BEGIN CATCH block.
        var sim = new Simulation();
        sim.ExecuteBatches(
            MemoryOptimizedContainer,
            "create table dbo.failures (id int identity not null primary key nonclustered, msg nvarchar(200)) with (memory_optimized = on)",
            """
            create procedure dbo.try_or_log @raise bit
            with native_compilation, schemabinding, execute as owner
            as
            begin atomic with (transaction isolation level = snapshot, language = N'English')
                begin try
                    if @raise = 1
                        throw 51000, N'boom', 1;
                end try
                begin catch
                    insert into dbo.failures (msg) values (error_message());
                end catch
            end
            """,
            "exec dbo.try_or_log 0",
            "exec dbo.try_or_log 1");
        AreEqual(1, sim.ExecuteScalar("select count(*) from failures"));
        AreEqual("boom", sim.ExecuteScalar("select msg from failures"));
    }

    /// <summary>The atomic block's options are required (Msg 10784, probed 2026-10-02 against SQL Server 2025).</summary>
    [TestMethod]
    public void BeginAtomic_Without_With_Options_Block_IsMsg10784()
        => _ = new Simulation().AssertSqlError("""
            create procedure dbo.p
            with native_compilation, schemabinding
            as
            begin atomic
                select 42;
            end
            """, 10784);

    [TestMethod]
    public void BeginAtomic_Empty_Body_RaisesSyntax_At_Create()
    {
        // Empty atomic body should be rejected (matches the regular
        // BEGIN…END empty-body rule). The CREATE binds the body, so the
        // rejection lands there — real reports a body's syntax error at
        // CREATE too (probe-confirmed with the plain `select from t` shape).
        var ex = Throws<SimulatedSqlException>(() => new Simulation().ExecuteNonQuery("""
            create procedure dbo.p
            with native_compilation, schemabinding
            as
            begin atomic with (transaction isolation level = snapshot, language = N'English')
            end
            """));
        AreEqual(102, ex.Number);
    }

    [TestMethod]
    public void CommandType_StoredProcedure_UnknownProc_RaisesMsg2812()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "no_such_proc";
        var ex = Throws<SimulatedSqlException>(() => cmd.ExecuteNonQuery());
        AreEqual(2812, ex.Number);
    }

    [TestMethod]
    public void CommandType_StoredProcedure_NonNameCommandText_RaisesMsg2812()
    {
        // Leading non-identifier token in CommandText doesn't tokenize as a
        // Name — the dispatch's first guard rejects before name parsing.
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "123_not_a_name";
        var ex = Throws<SimulatedSqlException>(() => cmd.ExecuteNonQuery());
        AreEqual(2812, ex.Number);
    }

    private static void StringContains(string actual, string needle)
        => IsTrue(actual.Contains(needle, StringComparison.Ordinal), $"expected '{actual}' to contain '{needle}'");

    private static void StringEnding(string actual, string suffix)
        => IsTrue(actual.EndsWith(suffix, StringComparison.Ordinal), $"expected '{actual}' to end with '{suffix}'");

    // An argument is assigned to its parameter as SET assigns a variable, so a
    // value past the declared width is cut to it — for a procedure and for an
    // sp_executesql declaration alike (probed 2026-09-25 against SQL Server 2025).
    [TestMethod]
    public void Parameters_TruncateToTheirDeclaredWidth()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create proc p @a varbinary(2), @b char(3), @c decimal(5, 1), @d nvarchar(2) as select concat(convert(varchar(10), @a, 1), '|', @b, '|', @c, '|', @d)");
        AreEqual("0x0102|abc|1.3|xy", simulation.ExecuteScalar("exec p 0x010203, 'abcdef', 1.26, N'xyz'"));
        AreEqual("ab|4", simulation.ExecuteScalar("exec sp_executesql N'select concat(@a, ''|'', datalength(@a))', N'@a nvarchar(2)', N'abcd'"));
    }

    /// <summary>
    /// A procedure or dynamic batch returning with <c>@@TRANCOUNT</c> other
    /// than it entered with is Msg 266 against it at line 0, which the caller
    /// can catch and then carries on past (probed 2026-09-26 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create procedure p as begin tran", "exec p", "Previous count = 0, current count = 1.", "p")]
    [DataRow("create procedure p as commit", "begin tran; exec p", "Previous count = 1, current count = 0.", "p")]
    [DataRow("create procedure p as rollback", "begin tran; exec p", "Previous count = 1, current count = 0.", "p")]
    [DataRow("create procedure p as select 1", "exec('begin tran')", "Previous count = 0, current count = 1.", "")]
    public void AMismatchedTransactionCount_IsMsg266(string create, string call, string counts, string procedure)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(create);
        var error = sim.AssertSqlError(call, 266).Errors[0];
        AreEqual($"Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. {counts}", error.Message);
        AreEqual(0, error.LineNumber);
        AreEqual(procedure, error.Procedure);
    }

    [TestMethod]
    public void Msg266_IsCatchable()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p as begin tran");
        AreEqual("266:p:0:-1", sim.ExecuteScalar("""
            begin try exec p end try
            begin catch select concat(error_number(), ':', error_procedure(), ':', error_line(), ':', xact_state()) end catch
            rollback
            """));
    }

    /// <summary>
    /// A caught Msg 266 dooms the transaction, which the end of the batch
    /// then rolls back with Msg 3998 (probed 2026-10-02 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Msg266_Caught_DoomsTheTransaction()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p as begin tran");
        _ = sim.AssertSqlError("begin try exec p end try begin catch end catch", 3998);
    }

    /// <summary>
    /// After EXEC, <c>@@ROWCOUNT</c> reads what the body's last statement set:
    /// a block's closing leaves it, a DECLARE initializer sets 1 and RETURN
    /// sets 0 (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create procedure p as begin set nocount on; insert t values (1), (2); end", 2)]
    [DataRow("create procedure p as begin insert t values (1), (2); declare @x int = 5; end", 1)]
    [DataRow("create procedure p as begin insert t values (1), (2); return; end", 0)]
    public void RowCountAfterExec_IsTheBodysLast(string create, int expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int)", create);
        AreEqual(expected, sim.ExecuteScalar("exec p; select @@rowcount"));
    }

    /// <summary>A misplaced CREATE / ALTER PROCEDURE's Msg 111 names the procedure (probed 2026-09-26 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select 1; create procedure dbo.p2 as select 1", "p2")]
    [DataRow("select 1; alter procedure p3 as select 1", "p3")]
    public void AMisplacedProcedure_IsTheMessagesProcedure(string batch, string procedure)
        => AreEqual(procedure, new Simulation().AssertSqlError(batch, 111).Errors[0].Procedure);

    /// <summary>
    /// The batch's first misplaced module makes its body of the rest, so a
    /// procedure names every later Msg 111 and a view names none, a procedure
    /// after it included (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1\ncreate procedure p2 as select 1\ncreate view v2 as select 1 a", "p2|p2")]
    [DataRow("select 1\ncreate view v1 as select 1 a\ncreate procedure p1 as select 1", "|")]
    public void TheFirstMisplacedModule_NamesTheLaterMsg111s(string batch, string procedures)
    {
        var ex = new Simulation().AssertSqlError(batch, 111);
        AreEqual(procedures, string.Join("|", ex.Errors.Where(static e => e.Number == 111).Select(static e => e.Procedure)));
    }
    // ---- probed 2026-10-02 against SQL Server 2025 ----

    private static List<SimulatedError> InfoMessages(Simulation simulation, string commandText)
    {
        using var connection = (SimulatedDbConnection)simulation.CreateOpenConnection();
        var messages = new List<SimulatedError>();
        connection.InfoMessage += (_, e) => messages.AddRange(e.Errors.Cast<SimulatedError>());
        _ = connection.CreateCommand(commandText).ExecuteNonQuery();
        return messages;
    }

    [TestMethod]
    [DataRow("1 / 0", 8134)]
    [DataRow("2147483648", 8115)]
    [DataRow("cast(3000000000 as bigint)", 8115)]
    public void FailedReturnValue_ReturnsZeroWithMsg282(string value, int number)
    {
        var sim = new Simulation();
        sim.ExecuteBatches($"create proc pr as return {value}", "create table t (rc int, e int)");
        var ex = sim.AssertSqlError("declare @rc int = -9; exec @rc = pr; insert t select @rc, @@error", number);
        AreEqual(282, ex.Errors[1].Number);
        AreEqual("pr", ex.Errors[1].Procedure);
        AreEqual($"0|{number}", sim.ExecuteScalar("select concat(rc, '|', e) from t"));
    }

    [TestMethod]
    public void ReturnStatusTheVariableCantHold_Msg8114State3()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create proc pr as return 500");
        var ex = sim.AssertSqlError("declare @rc tinyint = 7; exec @rc = pr; select 1 / 0", 8114);
        AreEqual("Error converting data type int to tinyint.", ex.Errors[0].Message);
        AreEqual((byte)3, ex.Errors[0].State);
        AreEqual(0, ex.Errors[0].LineNumber);
        AreEqual("pr", ex.Errors[0].Procedure);
        AreEqual(8134, ex.Errors[1].Number);
    }

    [TestMethod]
    public void OutputValueTheVariableCantHold_EndsTheBatch()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create proc p @a int output as set @a = 300");
        var ex = sim.AssertSqlError("declare @x tinyint = 1; exec p @x output; select 1 / 0", 8114);
        AreEqual((byte)2, ex.Errors[0].State);
        AreEqual(1, ex.Errors.Count);
    }

    [TestMethod]
    public void OutputOnAParameterNotDeclaredOutput_Msg8162_TheProcedureDoesNotRun()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int)", "create proc p @a int as insert t values (@a)");
        var ex = sim.AssertSqlError("declare @x int = 1; exec p @x output", 8162);
        AreEqual("The formal parameter \"@a\" was not declared as an OUTPUT parameter, but the actual parameter passed in requested output.", ex.Errors[0].Message);
        AreEqual("p", ex.Errors[0].Procedure);
        AreEqual(0, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public void OutputOnAConstant_Msg179()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create proc p @a int output as set @a = 1");
        _ = sim.AssertSqlError("exec p 5 output", 179);
        _ = sim.AssertSqlError("declare @r int; exec sp_executesql N'set @o = 1', N'@o int output', @o = 5 output", 179);
    }

    [TestMethod]
    public void ParameterDefault_IsAConstantOrABareName()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create proc p @a varchar(10) = abc, @b int = -5, @c int = default, @d smallint = @@spid as select concat(@a, '|', @b, '|', isnull(@c, 0), '|', sign(@d))");
        AreEqual("abc|-5|0|1", sim.ExecuteScalar("exec p"));
        _ = sim.AssertSqlError("create proc q @a int = 1 + 1 as select @a", 102);
        _ = sim.AssertSqlError("create proc q @a datetime = getdate() as select @a", 102);
        _ = sim.AssertSqlError("create function f(@a int = 1 + 1) returns int as begin return @a end", 102);
    }

    /// <summary>A procedure an INSERT … EXEC calls gets no note (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    public void InsertExecOfAMissingProcedure_NotesNothing()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int)");
        AreEqual("The module 'p' depends on the missing object 'nosuch2'. The module will still be created; however, it cannot run successfully until the object exists.",
            string.Join("|", InfoMessages(sim, "create proc p as insert t exec nosuch1; exec nosuch2").Select(static note => note.Message)));
    }

    [TestMethod]
    public void CallingAMissingProcedure_NotesMsg2007_AndCountsForNothingInTheStatus()
    {
        var sim = new Simulation();
        var notes = InfoMessages(sim, "create proc p as\nselect 1\nexec nosuch1\nexec dbo.nosuch2\nif 1 = 0 exec deadone\nexec p\nexec #tmp");
        AreEqual(
            "2007 p 1 The module 'p' depends on the missing object 'nosuch1'. The module will still be created; however, it cannot run successfully until the object exists.|2007 p 1 The module 'p' depends on the missing object 'dbo.nosuch2'. The module will still be created; however, it cannot run successfully until the object exists.|2007 p 1 The module 'p' depends on the missing object 'deadone'. The module will still be created; however, it cannot run successfully until the object exists.",
            string.Join("|", notes.Select(note => $"{note.Number} {note.Procedure} {note.LineNumber} {note.Message}")));
        sim.ExecuteBatches("create proc p2 as exec nosuch3", "create table t (rc int)");
        _ = sim.AssertSqlError("declare @rc int = -1; exec @rc = p2; insert t values (@rc)", 2812);
        AreEqual(0, sim.ExecuteScalar("select rc from t"));
    }

    /// <summary>
    /// A query in parentheses after a procedure's name is the next statement,
    /// not an argument, so what was meant to be handed over is sent beside
    /// what the procedure does without it (probed 2027-01-01 against SQL Server
    /// 2025: Bitwarden's <c>OrganizationUser_UpdateMany</c> has one).
    /// </summary>
    [TestMethod]
    [DataRow("exec p (select 1)", "5|1")]
    [DataRow("exec dbo.p\n(\n  select id from t\n)", "5|2")]
    [DataRow("p (select 1)", "5|1")]
    [DataRow("declare @r int; exec @r = p ((select 1)) union all select 3", "5|1|3")]
    [DataRow("exec p with recompile (select 1) select 4", "5|1|4")]
    [DataRow("exec p 7 (select 1)", "7|1")]
    [DataRow("if 1 = 0 exec p (select 1)", "1")]
    public void ParenthesizedQueryAfterAProcedure_IsTheNextStatement(string batch, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (id int); insert t values (2)", "create procedure p @a int = 5 as select @a");
        using var reader = simulation.ExecuteReader(batch);
        List<int> values = [];
        do
        {
            while (reader.Read())
                values.Add(reader.GetInt32(0));
        } while (reader.NextResult());
        AreEqual(expected, string.Join("|", values));
        _ = simulation.AssertSqlError("exec p (1)", 102);
        _ = simulation.AssertSqlError("exec p ()", 102);
    }

    [TestMethod]
    public void QueryAfterAMissingProcedure_StillRuns()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int)");
        _ = simulation.AssertSqlError("exec nosuch (select 1); insert t values (1)", 2812);
        AreEqual(1, simulation.ExecuteScalar("select count(*) from t"));
    }

    /// <summary>
    /// A module that isn't there to alter is the one thing said of its ALTER,
    /// whatever its body calls (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter procedure nosuch as exec missing")]
    [DataRow("alter trigger nosuch on t after insert as exec missing")]
    public void AlteringAMissingModule_NotesNoMsg2007(string alter)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int)");
        using var connection = (SimulatedDbConnection)simulation.CreateOpenConnection();
        List<int> notes = [];
        connection.InfoMessage += (_, e) => notes.AddRange(e.Errors.Select(static error => error.Number));
        AreEqual(208, ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand(alter).ExecuteNonQuery()).Number);
        IsEmpty(notes);
    }

    [TestMethod]
    public void CallingAProcedureAVariableNames_NotesNoMsg2007()
        => IsEmpty(InfoMessages(new Simulation(), "create proc p as\ndeclare @proc nvarchar(300) = N'zz.sys.sp_executesql'\nexec @proc N'select 1'"));

    [TestMethod]
    public void SpExecuteSqlValue_TakesAConstantAnExecArgumentTakes()
    {
        var sim = new Simulation();
        AreEqual(0, sim.ExecuteScalar("exec sp_executesql N'select @a', N'@a int', @@TRANCOUNT"));
        AreEqual(0, sim.ExecuteScalar("exec sp_executesql N'select @a', N'@a int', @a = @@TRANCOUNT"));
        AreEqual(-1, sim.ExecuteScalar("exec sp_executesql N'select @a', N'@a int', -1"));
        AreEqual("abc", sim.ExecuteScalar("exec sp_executesql N'select @a', N'@a nvarchar(20)', abc"));
        _ = sim.AssertSqlError("exec sp_executesql N'select @a', N'@a int', @@TRANCOUNT output", 179);
        _ = sim.AssertSqlError("exec sp_executesql N'select @a', N'@a int', +5", 102);
        sim.ExecuteBatches("create proc p @a int output as select @a");
        _ = sim.AssertSqlError("exec p @@TRANCOUNT output", 179);
    }

    [TestMethod]
    public void NestingLimit_EndsTheBatchAndRollsBack()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int)", "create proc p as exec p");
        _ = sim.AssertSqlError("begin tran; insert t values (1); exec p; select 'not reached'", 217);
        AreEqual(0, sim.ExecuteScalar("select @@trancount + (select count(*) from t)"));
        AreEqual((short)-1, sim.ExecuteScalar("begin tran; begin try exec p end try begin catch select xact_state() end catch rollback"));
    }

    [TestMethod]
    public void NestLevel_CountsSpExecuteSqlAsAProcedure()
        => AreEqual("1|2|3", new Simulation().ExecuteBatchesScalar(
            "create table t (s varchar(20))",
            "create proc p as begin insert t select @@nestlevel; exec ('insert t select @@nestlevel'); exec sp_executesql N'insert t select @@nestlevel'; end",
            "exec p; select string_agg(s, '|') within group (order by s) from t"));

    [TestMethod]
    public void ExecuteAsMissingUser_Msg15151AtCreate()
    {
        var ex = new Simulation().AssertSqlError("create proc p with execute as 'nosuchuser' as select 1", 15151);
        AreEqual("Cannot execute as the user 'nosuchuser', because it does not exist or you do not have permission.", ex.Errors[0].Message);
    }

    [TestMethod]
    public void WithResultSetsConversionFailure_IsState2()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create proc p as select 'abc' a");
        var ex = sim.AssertSqlError("exec p with result sets ((x int))", 8114);
        AreEqual((byte)2, ex.Errors[0].State);
    }

    [TestMethod]
    public void AlterOfAMissingProcedure_Msg208State6()
        => AreEqual((byte)6, new Simulation().AssertSqlError("alter proc nosuch as select 1", 208).Errors[0].State);

    /// <summary>
    /// Msg 119 names the offending argument's place in the whole list, and a
    /// decimal literal's conversion error calls it numeric (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ArgumentErrors_NameWhatRealNames()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create proc dbo.p @a int, @b varchar(10) = 'x' as select @a");
        Assert.StartsWith("Must pass parameter number 4 ", sim.AssertSqlError("exec sp_executesql N'select @x, @y', N'@x int, @y int', @y = 2, 1", 119).Errors[0].Message);
        Assert.StartsWith("Must pass parameter number 2 ", sim.AssertSqlError("exec dbo.p @a = 1, 'x'", 119).Errors[0].Message);
        AreEqual("Error converting data type numeric to int.", sim.AssertSqlError("exec dbo.p 99999999999", 8114).Errors[0].Message);
        AreEqual("Error converting data type numeric to int.", sim.AssertSqlError("exec sp_lock 99999999999", 8114).Errors[0].Message);
        AreEqual(5, sim.AssertSqlError("exec sp_lock 'x'", 8114).Errors[0].State);
    }

    /// <summary>
    /// sp_executesql refuses a parameter declared twice (Msg 134) or NOT NULL
    /// (Msg 11555), probed 2026-10-04 against SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void SpExecuteSql_DeclarationRefusals()
    {
        var sim = new Simulation();
        _ = sim.AssertSqlError("exec sp_executesql N'select @x', N'@x int, @x int', 1, 2", 134);
        AreEqual("The parameter '@x' has been declared as NOT NULL. NOT NULL parameters are only supported with natively compiled modules, except for inline table-valued functions.",
            sim.AssertSqlError("exec sp_executesql N'select @x', N'@x int not null', 1", 11555).Errors[0].Message);
    }

    /// <summary>
    /// <c>VARYING</c> straight after a scalar parameter's type is Msg 102 near
    /// the word in lower case, a procedure's and a function's alike, while
    /// after a default it is the keyword (probed 2026-10-06 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create procedure p @a int VaRyInG output as select 1", "Incorrect syntax near 'varying'.")]
    [DataRow("create function dbo.f (@a int varying) returns int as begin return 1 end", "Incorrect syntax near 'varying'.")]
    [DataRow("create procedure p @a int = 1 VARYING output as select 1", "Incorrect syntax near the keyword 'VARYING'.")]
    public void Varying_On_A_Scalar_Parameter(string sql, string message)
        => new Simulation().AssertSqlError(sql, sql.Contains("= 1 VARYING", StringComparison.Ordinal) ? 156 : 102, message);

    /// <summary>
    /// A syntax error in <c>sp_executesql</c>'s declarations still compiles the
    /// statement against the parameters a comma completed before it, so its
    /// errors follow — the first one is what a <c>CATCH</c> reads and the last
    /// what <c>@@ERROR</c> and the return status do (probed 2026-10-06 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void SpExecuteSql_DeclarationSyntaxError_CompilesTheStatement()
    {
        var sim = new Simulation();
        var ex = sim.AssertSqlError("exec sp_executesql N'select @a', N'a int', 1", 102);
        CollectionAssert.AreEqual(new[] { 102, 137 }, TestHelpers.Numbers(ex));
        ex = sim.AssertSqlError("exec sp_executesql N'select @a, @b', N'@a int, b int', 1, 2", 102);
        CollectionAssert.AreEqual(new[] { 102, 137 }, TestHelpers.Numbers(ex));
        Contains("@b", ex.Errors[1].Message);
        ex = sim.AssertSqlError("exec sp_executesql N'select @a', N'@a int +', 1", 102);
        Contains("@a", ex.Errors[1].Message);
        ex = sim.AssertSqlError("exec sp_executesql N'select 1', N'a int'", 102);
        AreEqual(1, ex.Errors.Count);
        AreEqual("102|1", sim.ExecuteScalar(
            "begin try exec sp_executesql N'select @a', N'a int', 1 end try begin catch select cast(error_number() as varchar(10)) + '|' + cast(error_line() as varchar(10)) end catch"));
    }

    /// <summary>
    /// A declaration or argument error is the status <c>EXEC @rc =
    /// sp_executesql</c> returns (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void SpExecuteSql_DeclarationAndBindingErrors_AreTheReturnStatus()
    {
        var sim = new Simulation();
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand("create table #s (n int identity, r int, e int)").ExecuteNonQuery();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand("""
            declare @r int = 5;
            exec @r = sp_executesql N'select 1', N'@a int, @a int'; insert #s (r, e) select @r, @@error;
            exec @r = sp_executesql N'select 1', N'@a int, @b int', 1; insert #s (r, e) select @r, @@error;
            exec @r = sp_executesql N'select @a', N'a int', 1; insert #s (r, e) select @r, @@error
            """).ExecuteNonQuery());
        AreEqual("134/134,8178/8178,137/137", connection.CreateCommand(
            "select string_agg(concat(r, '/', e), ',') within group (order by n) from #s").ExecuteScalar());
    }

    /// <summary>An OUTPUT argument's variable must take the parameter's type implicitly, or the body never runs (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("declare @o int; exec dbo.p 1, @o output", 257)]
    [DataRow("declare @o varbinary(9); exec dbo.p 1, @o output", 257)]
    [DataRow("declare @o int; exec sp_executesql N'insert log values (1)', N'@b datetime output', @o output", 257)]
    [DataRow("declare @o varchar(30); exec dbo.p 1, @o output", 0)]
    [DataRow("declare @o int; exec dbo.p 1, @o", 0)]
    public void OutputArgument_IsCheckedOnItsWayBackToo(string call, int error)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table log (a int)", "create procedure dbo.p @a int, @b datetime = null output as insert log values (1); set @b = '2024-02-03'");
        if (error == 0)
            _ = sim.ExecuteNonQuery(call);
        else
            _ = sim.AssertSqlError(call, error);
        AreEqual(error == 0 ? 1 : 0, sim.ExecuteScalar("select count(*) from log"));
    }

    private static Simulation WithCallables()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create schema s9",
            "create procedure dbo.p as return 1",
            "create procedure [odd name] as return 2",
            "create procedure s9.p as return 3",
            "create procedure dbo.p;2 as return 4",
            "create synonym dbo.syn for s9.p",
            "create table dbo.lg (a int)",
            "create function dbo.fz() returns int as begin return 5 end",
            "create function dbo.f(@a int, @b int = 7) returns int as begin return @a * 10 + @b end",
            """
            create function dbo.g(@a int) returns int as
            begin
              declare @x int = 3;
              set @x = 1 / @a;
              return @x + 5
            end
            """,
            "create function dbo.v(@a varchar(9)) returns varchar(20) as begin return @a + '!' end",
            "create function dbo.t(@a int) returns table as return select @a a",
            "create procedure dbo.leaves @o int output as set @o = @o + 1; begin tran; return 3");
        return sim;
    }

    private static DbParameter Argument(DbCommand command, string name, object value, ParameterDirection direction)
    {
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Value, parameter.Direction) = (name, value, direction);
        _ = command.Parameters.Add(parameter);
        return parameter;
    }

    private static (object? Returned, SimulatedSqlException? Error) CallByName(DbConnection connection, string name, params (string Name, object Value)[] arguments)
    {
        using var command = connection.CreateCommand(name);
        command.CommandType = CommandType.StoredProcedure;
        var returned = Argument(command, "@returned", 0, ParameterDirection.ReturnValue);
        foreach (var (argument, value) in arguments)
            _ = Argument(command, argument, value, ParameterDirection.Input);
        try
        {
            _ = command.ExecuteNonQuery();
            return (returned.Value, null);
        }
        catch (SimulatedSqlException error)
        {
            return (returned.Value, error);
        }
    }

    /// <summary>A called name is read as it stands, not as T-SQL (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("odd name", 2)]
    [DataRow("dbo.odd name", 2)]
    [DataRow("\"odd name\"", 2)]
    [DataRow("[dbo].[odd name]", 2)]
    [DataRow("s9.p", 3)]
    [DataRow("p ", 1)]
    [DataRow(".p", 1)]
    [DataRow("..p", 1)]
    [DataRow("...p", 1)]
    [DataRow("simulated..p", 1)]
    [DataRow("SIMULATED.simulated.s9.p", 3)]
    [DataRow("SIMULATED..s9.p", 3)]
    [DataRow("SIMULATED...p", 1)]
    [DataRow("p;1", 1)]
    [DataRow("p;2", 4)]
    [DataRow("[p];2", 4)]
    [DataRow("syn", 3)]
    [DataRow("fz;2", 5)]
    public void CommandType_StoredProcedure_ReadsItsName(string name, int expected)
    {
        using var connection = WithCallables().CreateOpenConnection();
        AreEqual<(object?, SimulatedSqlException?)>((expected, null), CallByName(connection, name));
    }

    [TestMethod]
    [DataRow(" p", 2812, "Could not find stored procedure ' p'.", " p")]
    [DataRow("p 5", 2812, "Could not find stored procedure 'p 5'.", "p 5")]
    [DataRow("s9. p", 2812, "Could not find stored procedure 's9. p'.", "s9. p")]
    [DataRow("exec p", 2812, "Could not find stored procedure 'exec p'.", "exec p")]
    [DataRow("p--", 2812, "Could not find stored procedure 'p--'.", "p--")]
    [DataRow("p;3", 2812, "Could not find stored procedure 'p'.", "p")]
    [DataRow("p;x", 2812, "Could not find stored procedure 'p;x'.", "p;x")]
    [DataRow("p.", 2812, "Could not find stored procedure ''.", "")]
    [DataRow("x[p]", 2812, "Could not find stored procedure ''.", "")]
    [DataRow("[p", 2812, "Could not find stored procedure ''.", "")]
    [DataRow("lg", 2809, "The request for procedure 'lg' failed because 'lg' is a table object.", "lg")]
    [DataRow("t", 2809, "The request for procedure 't' failed because 't' is a table valued function object.", "t")]
    [DataRow("nodb..p", 911, "Database 'nodb' does not exist. Make sure that the name is entered correctly.", "")]
    [DataRow("nodb..sp_who", 911, "Database 'nodb' does not exist. Make sure that the name is entered correctly.", "")]
    public void CommandType_StoredProcedure_RefusesItsName(string name, int number, string message, string procedure)
    {
        using var connection = WithCallables().CreateOpenConnection();
        var error = CallByName(connection, name).Error!;
        AreEqual((number, message, procedure, 1), (error.Number, error.Message, error.Procedure, error.LineNumber));
    }

    /// <summary>A scalar function is called as a procedure, its value the return value whatever type was asked for (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    public void CommandType_StoredProcedure_CallsAScalarFunction()
    {
        using var connection = WithCallables().CreateOpenConnection();
        AreEqual<(object?, SimulatedSqlException?)>((51, null), CallByName(connection, "dbo.f", ("@a", 5), ("@b", 1)));
        AreEqual<(object?, SimulatedSqlException?)>((57, null), CallByName(connection, "f", ("@a", 5)));
        AreEqual<(object?, SimulatedSqlException?)>((DBNull.Value, null), CallByName(connection, "f", ("@a", DBNull.Value)));
        AreEqual<(object?, SimulatedSqlException?)>(("12!", null), CallByName(connection, "v", ("@a", "12")));

        var (returned, error) = CallByName(connection, "dbo.g", ("@a", 0));
        AreEqual((8, 8134, "dbo.g", 4), ((int)returned!, error!.Number, error.Procedure, error.LineNumber));
        foreach (var (arguments, number) in new[] { (Array.Empty<(string, object)>(), 201), ([("@z", 1)], 201), ([("@a", 1), ("@z", 1)], 8145), ([("@a", 1), ("@b", 1), ("@c", 1)], 8144), ([("@a", "x")], 8114) })
        {
            error = CallByName(connection, "f", arguments).Error!;
            AreEqual((number, "f", 0), (error.Number, error.Procedure, error.LineNumber));
        }
    }

    /// <summary>A call that leaves a transaction open is Msg 266 and returns all the same (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    public void CommandType_StoredProcedure_ReturnsBehindMsg266()
    {
        using var connection = WithCallables().CreateOpenConnection();
        using var command = connection.CreateCommand("leaves");
        command.CommandType = CommandType.StoredProcedure;
        var output = Argument(command, "@o", 1, ParameterDirection.InputOutput);
        var returned = Argument(command, "@r", 0, ParameterDirection.ReturnValue);
        AreEqual(266, Throws<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        AreEqual((2, 3), ((int)output.Value!, (int)returned.Value!));
    }

    /// <summary>
    /// <c>EXEC</c> runs a scalar function as a procedure: its arguments bind as
    /// one's, and its body runs on past an error, which it reports at its own
    /// line (compared 2026-12-30 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec @r = f 1", "17", "")]
    [DataRow("exec @r = f @b = 3, @a = 4", "43", "")]
    [DataRow("exec @r = dbo.g 0", "8", "8134 dbo.g 4")]
    [DataRow("exec @r = f", "", "201 f 0")]
    [DataRow("exec @r = f @c = 1", "", "201 f 0")]
    [DataRow("exec @r = f 1, @c = 1", "", "8145 f 0")]
    [DataRow("exec @r = f 1, 2, 3", "", "8144 f 0")]
    [DataRow("exec @r = dbo.f 'x'", "", "8114 dbo.f 0")]
    [DataRow("declare @x int = 1; exec @r = f @x output", "", "8162 f 0")]
    [DataRow("declare @u uniqueidentifier; exec @u = f 1", "", "206 f 0")]
    [DataRow("insert lg exec f 1", "", "")]
    public void Exec_RunsAScalarFunctionAsAProcedure(string call, string returned, string error)
    {
        using var connection = WithCallables().CreateOpenConnection();
        _ = connection.CreateCommand("create table #r (r varchar(9))").ExecuteNonQuery();
        var raised = "";
        try
        {
            _ = connection.CreateCommand($"declare @r int; {call}; insert #r values (concat(@r, ''))").ExecuteNonQuery();
        }
        catch (SimulatedSqlException refused)
        {
            raised = $"{refused.Number} {refused.Procedure} {refused.LineNumber}";
        }
        AreEqual((returned, error), ((string)connection.CreateCommand("select r from #r").ExecuteScalar()!, raised));
    }

    /// <summary>A database that doesn't exist ends the batch and its transaction (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("exec nodb.dbo.p")]
    [DataRow("exec nodb..sp_who")]
    [DataRow("declare @p sysname = 'nodb..p'; exec @p")]
    public void Exec_InAMissingDatabase_EndsTheBatch(string call)
    {
        using var connection = WithCallables().CreateOpenConnection();
        var error = Throws<SimulatedSqlException>(() => connection.CreateCommand($"begin tran; {call}; insert lg values (1)").ExecuteNonQuery());
        AreEqual((911, (byte)4, 0), (error.Number, error.State, (int)connection.CreateCommand("select @@trancount + count(*) from lg").ExecuteScalar()!));
        AreEqual(911, connection.CreateCommand($"begin try {call} end try begin catch select error_number() end catch").ExecuteScalar());
    }

    /// <summary>
    /// What a call refused for its arguments leaves goes by whether the module
    /// has a plan: with one <c>@@ROWCOUNT</c> is 0 and too many arguments end
    /// the batch and its transaction (compared 2026-12-30 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("dbo.q", "exec dbo.q 1, 2, 3", "8144/2", true)]
    [DataRow("dbo.q", "exec dbo.q", "201/4", false)]
    [DataRow("dbo.q", "exec dbo.q 'x'", "8114/1", false)]
    [DataRow("dbo.f", "exec dbo.f 1, 2, 3", "8144/2", true)]
    [DataRow("dbo.f", "exec dbo.f 'x'", "8114/1", false)]
    public void RefusedCall_ByWhetherItHasAPlan(string module, string call, string error, bool ends)
    {
        using var connection = WithCallables().CreateOpenConnection();
        _ = connection.CreateCommand("create procedure dbo.q @a int, @b int = 2 as return 0").ExecuteNonQuery();
        SimulatedSqlException Refused() =>
            Throws<SimulatedSqlException>(() => connection.CreateCommand($"begin tran; insert lg values (1), (2); {call}; insert lg values (@@rowcount)").ExecuteNonQuery());
        var first = Refused();
        AreEqual((first.Number == 8114 ? "8114/5" : error, 5), ($"{first.Number}/{first.State}", connection.CreateCommand("select sum(a) from lg").ExecuteScalar()));
        _ = connection.CreateCommand($"rollback; exec {module} 1").ExecuteNonQuery();
        var second = Refused();
        AreEqual((error, ends ? DBNull.Value : 3), ($"{second.Number}/{second.State}", connection.CreateCommand("select sum(a) from lg").ExecuteScalar()!));
        AreEqual(ends ? 0 : 1, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }

    /// <summary>A return value its variable can't hold is neither caught nor sent in a TRY, and stops nothing outside one (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    public void ReturnValueThatDoesntFit_IsNotCaught()
    {
        using var connection = WithCallables().CreateOpenConnection();
        _ = connection.CreateCommand("create procedure dbo.big as return 300").ExecuteNonQuery();
        AreEqual("3 0", connection.CreateCommand("declare @t tinyint = 3; begin try exec @t = dbo.big; select concat(@t, ' ', @@error) end try begin catch select 'caught' end catch").ExecuteScalar());
        AreEqual(8114, Throws<SimulatedSqlException>(() => connection.CreateCommand("set xact_abort on; begin tran; declare @t tinyint = 3; exec @t = dbo.big; insert lg values (@@error)").ExecuteNonQuery()).Number);
        AreEqual(8115, connection.CreateCommand("select a + @@trancount from lg").ExecuteScalar());
    }

    /// <summary>
    /// A function's body run by <c>EXEC</c> may run <c>sp_executesql</c>, and
    /// anything else but a function ends the batch; one an expression calls
    /// gives its call's errors to the calling statement, and
    /// <c>RETURNS NULL ON NULL INPUT</c> counts for that one alone (compared
    /// 2026-12-30 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void FunctionBody_RunByExecOrByAnExpression()
    {
        var sim = WithCallables();
        sim.ExecuteBatches(
            "create function dbo.calls(@a int) returns int as begin declare @x int; if @a = 1 exec @x = sp_executesql N'select 7'; if @a = 2 exec dbo.p; if @a = 3 exec @x = dbo.f; return 5 end",
            "create function dbo.nulls(@a int) returns int with returns null on null input as begin return isnull(@a, -1) end",
            "create function dbo.recurses(@a int, @b int = 2) returns int as begin if @a = 0 return @b; return dbo.recurses(@a - 1, default) end");
        AreEqual(7, sim.ExecuteScalar("exec dbo.calls 1"));
        AreEqual("557 -1", sim.ExecuteScalar("begin tran; begin try exec dbo.calls 2 end try begin catch select concat(error_number(), ' ', xact_state()) end catch; rollback"));
        AreEqual("557 1 -", sim.ExecuteScalar("begin try declare @i int = dbo.calls(1) end try begin catch select concat(error_number(), ' ', error_line(), ' ', isnull(error_procedure(), '-')) end catch"));
        AreEqual("201 2 -", sim.ExecuteScalar("begin try\ndeclare @i int = dbo.calls(3) end try begin catch select concat(error_number(), ' ', error_line(), ' ', isnull(error_procedure(), '-')) end catch"));
        AreEqual("-1 -", sim.ExecuteScalar("declare @r int; exec @r = dbo.nulls null; select concat(@r, ' ', isnull(cast(dbo.nulls(null) as varchar(9)), '-'))"));
        AreEqual(2, sim.ExecuteScalar("select dbo.recurses(3, 9)"));
    }

    /// <summary>A RETURN that fails under XACT_ABORT ends the batch (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("off", 1)]
    [DataRow("on", 0)]
    public void FailingReturn_UnderXactAbort(string option, int after)
    {
        using var connection = WithCallables().CreateOpenConnection();
        _ = connection.CreateCommand("create procedure dbo.fails as return 1 / 0").ExecuteNonQuery();
        AreEqual(8134, Throws<SimulatedSqlException>(() => connection.CreateCommand($"set xact_abort {option}; exec dbo.fails; insert lg values (1)").ExecuteNonQuery()).Number);
        AreEqual(after, connection.CreateCommand("select count(*) from lg").ExecuteScalar());
    }

    /// <summary>A refused call by name is judged by XACT_ABORT as a statement is (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("off", 1)]
    [DataRow("on", 0)]
    public void CommandType_StoredProcedure_RefusedUnderXactAbort(string option, int transactions)
    {
        using var connection = WithCallables().CreateOpenConnection();
        _ = connection.CreateCommand($"set xact_abort {option}; begin tran").ExecuteNonQuery();
        AreEqual(2812, CallByName(connection, "nosuch").Error!.Number);
        AreEqual($"2812 {transactions}", connection.CreateCommand("select concat(@@error, ' ', @@trancount)").ExecuteScalar());
    }

    /// <summary>The plan that counts is one the call would run: another session's SET options have their own, and a cleared cache none (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("set arithabort off; exec dbo.q 1; set arithabort on", 1)]
    [DataRow("exec sp_describe_first_result_set N'exec dbo.q 1'", 1)]
    [DataRow("exec dbo.q 1; dbcc freeproccache", 1)]
    [DataRow("exec dbo.q 1 with recompile", 1)]
    [DataRow("exec dbo.q 1; alter table lg add extra int null", 0)]
    public void RefusedCall_CountsThePlanItWouldRun(string before, int transactions)
    {
        using var connection = WithCallables().CreateOpenConnection();
        _ = connection.CreateCommand("create procedure dbo.q @a int as select @a a").ExecuteNonQuery();
        _ = connection.CreateCommand(before).ExecuteNonQuery();
        AreEqual(8144, Throws<SimulatedSqlException>(() => connection.CreateCommand("begin tran; exec dbo.q 1, 2").ExecuteNonQuery()).Number);
        AreEqual(transactions, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }
}
