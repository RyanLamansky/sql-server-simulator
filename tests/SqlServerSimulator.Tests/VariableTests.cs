using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

[TestClass]
public sealed class VariableTests
{
    [TestMethod]
    public void Declare_NoInit_VariableIsNull()
        => AreEqual(DBNull.Value, ExecuteScalar("declare @v int; select @v"));

    [TestMethod]
    public void Declare_WithInit_HoldsValue()
        => AreEqual(7, ExecuteScalar<int>("declare @v int = 7; select @v"));

    /// <summary>
    /// A bare identifier in an expression with no FROM clause to bind it
    /// against is Msg 207, the same error a SELECT's unresolved column takes —
    /// probed against SQL Server 2025 for the DECLARE initializer, the SET
    /// right-hand side and the IF / WHILE condition alike.
    /// </summary>
    [TestMethod]
    [DataRow("declare @v int = nosuch_name;")]
    [DataRow("declare @v int; set @v = nosuch_name;")]
    [DataRow("if nosuch_name = 1 print 'x';")]
    [DataRow("declare @v int; while nosuch_name = 1 set @v = 1;")]
    public void BareIdentifierWithNoFromClause_RaisesMsg207(string sql)
    {
        var ex = new Simulation().AssertSqlError(sql, 207);
        AreEqual("Invalid column name 'nosuch_name'.", ex.Message);
    }

    [TestMethod]
    public void Declare_AsKeywordOptional()
        => AreEqual(1, ExecuteScalar<int>("declare @v as int = 1; select @v"));

    [TestMethod]
    public void Declare_MultiVariable_AllReadable()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand("declare @v int = 7, @w varchar(5) = 'abc'; select @v, @w");
        using var reader = cmd.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(7, reader.GetInt32(0));
        AreEqual("abc", reader.GetString(1));
    }

    [TestMethod]
    public void Set_Assigns()
        => AreEqual(42, ExecuteScalar<int>("declare @v int; set @v = 42; select @v"));

    [TestMethod]
    public void Set_StringToInt_Coerces()
        => AreEqual(42, ExecuteScalar<int>("declare @v int; set @v = '42'; select @v"));

    [TestMethod]
    public void Set_BadStringToInt_RaisesMsg245()
        => AssertSqlError("declare @v int; set @v = 'abc'; select @v", 245,
            "Conversion failed when converting the varchar value 'abc' to data type int.");

    [TestMethod]
    public void Set_StringTruncatesToVarcharLength()
        => AreEqual("hel", ExecuteScalar("declare @v varchar(3); set @v = 'hello'; select @v"));

    [TestMethod]
    public void Set_DecimalToInt_Truncates()
        => AreEqual(3, ExecuteScalar<int>("declare @v int; set @v = 3.7; select @v"));

    [TestMethod]
    public void Set_ScalarSubquery_Assigns()
        => AreEqual(42, ExecuteScalar<int>("declare @v int; set @v = (select 42); select @v"));

    [TestMethod]
    public void Set_MultiRowSubquery_RaisesMsg512()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1),(2)");
        _ = sim.AssertSqlError("declare @v int; set @v = (select id from t); select @v", 512);
    }

    [TestMethod]
    public void Set_EmptySubquery_AssignsNull()
        => AreEqual(DBNull.Value, ExecuteScalar(
            "declare @v int = 99; set @v = (select 1 where 1 = 0); select @v"));

    [TestMethod]
    public void SelectAssign_Single()
        => AreEqual(42, ExecuteScalar<int>("declare @v int; select @v = 42; select @v"));

    [TestMethod]
    public void SelectAssign_LastRowWins()
    {
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("create table t (id int); insert t values (1),(2),(3)").ExecuteNonQuery();
        AreEqual(3, conn.CreateCommand(
            "declare @v int; select @v = id from t order by id; select @v").ExecuteScalar());
    }

    [TestMethod]
    [DataRow("declare @v int = 1; select @v = 2 where 1 = 0; select @v", 1)]
    [DataRow("declare @v int = 1; select @v = 2 where @v = 5; select @v + @@rowcount", 1)]
    [DataRow("declare @v int = 1; select @v = 2 where @v = 1; select @v", 2)]
    [DataRow("declare @v int = 1; select top 0 @v = 2; select @v", 1)]
    [DataRow("declare @v int = 1; select @v = 1/0 where 1 = 0; select @v", 1)]
    [DataRow("declare @v int = 5; select @v += 2 where @v = 0; select @v", 5)]
    [DataRow("declare @v int = 1, @i int = 0; while @i < 3 begin set @i += 1; select @v = @i * 10 where @i < 2; end; select @v", 10)]
    [DataRow("declare @v int = 1; if 1 = 1 select @v = 2 where 1 = 0; else select @v = 3; select @v", 1)]
    [DataRow("exec sp_executesql N'declare @v int = 1; select @v = 2 where @n = 1; select @v', N'@n int', 0", 1)]
    [DataRow("exec ('create function f (@n int) returns int as begin declare @v int = 1; select @v = 2 where @n = 1; return @v end'); select dbo.f(0) * 10 + dbo.f(1)", 12)]
    [DataRow("create sequence s start with 1; select next value for s where 1 = 0; select cast(next value for s as int)", 1)]
    public void SelectWithoutFrom_AssignsAndDrawsOnlyPastItsWhere(string sql, int expected)
    {
        var results = new List<object>();
        using var connection = new Simulation().CreateOpenConnection();
        using var reader = connection.CreateCommand(sql).ExecuteReader();
        do
        {
            while (reader.Read())
                results.Add(reader.GetValue(0));
        }
        while (reader.NextResult());
        AreEqual(expected, results.Single());
    }

    [TestMethod]
    public void SelectAssign_EmptyResult_KeepsPriorValue()
    {
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("create table t (id int); insert t values (1)").ExecuteNonQuery();
        AreEqual(99, conn.CreateCommand(
            "declare @v int = 99; select @v = id from t where id = 0; select @v").ExecuteScalar());
    }

    [TestMethod]
    public void SelectAssign_NullResult_AssignsNull()
        => AreEqual(DBNull.Value, ExecuteScalar(
            "declare @v int = 99; select @v = case when 1=0 then 1 else null end; select @v"));

    [TestMethod]
    public void SelectAssign_MultiVariable()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand(
            "declare @v int, @w varchar(10); select @v = 1, @w = 'x'; select @v, @w");
        using var reader = cmd.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        AreEqual("x", reader.GetString(1));
    }

    [TestMethod]
    public void SelectAssign_MultiVariableLastRowWins()
    {
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("create table t (a int, b int); insert t values (1, 2), (3, 4)").ExecuteNonQuery();
        using var cmd = conn.CreateCommand(
            "declare @v int, @w int; select @v = a, @w = b from t order by a; select @v, @w");
        using var reader = cmd.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(3, reader.GetInt32(0));
        AreEqual(4, reader.GetInt32(1));
    }

    [TestMethod]
    public void SelectAssign_MixedWithProjection_RaisesMsg141()
        => AssertSqlError("declare @v int; select @v = 1, 2", 141,
            "A SELECT statement that assigns a value to a variable must not be combined with data-retrieval operations.");

    [TestMethod]
    public void Reference_BeforeDeclare_RaisesMsg137()
        => AssertSqlError("select @x", 137, "Must declare the scalar variable \"@x\".");

    [TestMethod]
    public void Declare_Duplicate_RaisesMsg134()
        => AssertSqlError("declare @v int; declare @v int; select @v", 134,
            "The variable name '@v' has already been declared. Variable names must be unique within a query batch or stored procedure.");

    [TestMethod]
    public void Declare_NameCollidesWithParameter_RaisesMsg134()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand("declare @x int = 99; select @x", ("@x", 1));
        var ex = Throws<SimulatedSqlException>(cmd.ExecuteScalar);
        AreEqual(134, ex.Number);
    }

    [TestMethod]
    public void ReservedKeywordAsVariableName_Works()
        => AreEqual(1, ExecuteScalar<int>("declare @select int = 1; select @select"));

    [TestMethod]
    public void Declare_SelfReference_RaisesMsg137()
        => AssertSqlError("declare @v int = @v + 1; select @v", 137);

    [TestMethod]
    public void Declare_MultipleStatementsViaSemicolon()
        => AreEqual(3, ExecuteScalar<int>("declare @x int = 1; declare @y int = 2; select @x + @y"));

    [TestMethod]
    public void Variable_InWhereClause_FiltersRows()
        => IsNull(ExecuteScalar("declare @x int = 5; select 1 where 1 = @x"));

    [TestMethod]
    public void RowCount_AfterSelect()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand(
            "select 1 union select 2 union select 3; select @@rowcount as rc");
        using var reader = cmd.ExecuteReader();
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(3, reader.GetInt32(0));
    }

    [TestMethod]
    public void RowCount_AfterDeclareWithInit_IsOne()
        => AreEqual(1, ExecuteScalar<int>(
            "declare @v int = 99; select @@rowcount"));

    [TestMethod]
    public void RowCount_AfterBareDeclare_PreservedFromPriorStatement()
    {
        // INSERT sets @@ROWCOUNT to 3; bare DECLARE without init does NOT reset.
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("create table t (id int)").ExecuteNonQuery();
        using var cmd = conn.CreateCommand(
            "insert t values (1),(2),(3); declare @v int; select @@rowcount");
        AreEqual(3, cmd.ExecuteScalar());
    }

    [TestMethod]
    public void RowCount_AfterSet_IsOne()
        => AreEqual(1, ExecuteScalar<int>("declare @v int; set @v = 42; select @@rowcount"));

    [TestMethod]
    public void OutputParameter_WrittenBackAfterBatch()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand("set @x = 999");
        var p = cmd.CreateParameter();
        p.ParameterName = "@x";
        p.DbType = System.Data.DbType.Int32;
        p.Direction = System.Data.ParameterDirection.InputOutput;
        p.Value = 5;
        _ = cmd.Parameters.Add(p);
        _ = cmd.ExecuteNonQuery();
        AreEqual(999, p.Value);
    }

    [TestMethod]
    public void InputParameter_NotWrittenBack()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand("set @x = 999");
        var p = cmd.CreateParameter();
        p.ParameterName = "@x";
        p.DbType = System.Data.DbType.Int32;
        p.Direction = System.Data.ParameterDirection.Input;
        p.Value = 5;
        _ = cmd.Parameters.Add(p);
        _ = cmd.ExecuteNonQuery();
        AreEqual(5, p.Value);
    }

    /// <summary>
    /// An initializer whose subquery times out on a lock still declares the
    /// variable, NULL, for the statements after it — the subquery takes its
    /// locks as it parses, which once left the variable undeclared and every
    /// later reference Msg 137 (probed 2026-10-03 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void InitializerSubqueryLockTimeout_StillDeclaresTheVariable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v int); insert t values (1, 1)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t with (tablockx) set v = v").ExecuteNonQuery();

        var error = Throws<SimulatedSqlException>(() => reader.CreateCommand("set lock_timeout 0; declare @v int = (select v from t with (updlock) where id = 1); select isnull(@v, -1)").ExecuteNonQuery());

        AreEqual(1222, error.Number);
        AreEqual(1, error.Errors.Count);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
    }

    /// <summary>
    /// A column name where no table is in scope — a DECLARE initializer, a
    /// SET, an IF or a WHILE — is Msg 207 on the leaf, and Msg 4104 on the whole
    /// name when it carries a qualifier (probed 2026-10-11 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("declare @a int = x", 207, "Invalid column name 'x'.")]
    [DataRow("declare @a int; set @a = x", 207, "Invalid column name 'x'.")]
    [DataRow("if x = 1 print 'a'", 207, "Invalid column name 'x'.")]
    [DataRow("declare @a int = t.x", 4104, "The multi-part identifier \"t.x\" could not be bound.")]
    [DataRow("declare @a int; set @a = t.x", 4104, "The multi-part identifier \"t.x\" could not be bound.")]
    [DataRow("if t.x = 1 print 'a'", 4104, "The multi-part identifier \"t.x\" could not be bound.")]
    [DataRow("while dbo.t.x = 1 print 'a'", 4104, "The multi-part identifier \"dbo.t.x\" could not be bound.")]
    public void ColumnWithNoTableInScope_IsMsg207OrMsg4104(string statement, int number, string message)
        => new Simulation().AssertSqlError(statement, number, message);
}
