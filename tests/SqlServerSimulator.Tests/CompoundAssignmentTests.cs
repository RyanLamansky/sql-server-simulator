using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for compound assignment (<c>+=</c> / <c>-=</c> / <c>*=</c>
/// / <c>/=</c> / <c>%=</c> / <c>&amp;=</c> / <c>|=</c> / <c>^=</c>) at both
/// surfaces it appears in T-SQL: <c>SET @v op= expr</c> for variables and
/// <c>UPDATE t SET col op= expr</c> for table columns. Compound forms are
/// implemented as a parse-time desugar — <c>@v += rhs</c> is rewritten as
/// <c>FromCompoundOp('+', VariableReference(@v), rhs)</c> and the existing
/// arithmetic / string-concat dispatch handles the runtime semantics
/// (NULL propagation, string concat, decimal widening, divide-by-zero).
/// All assertions probe-confirmed against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class CompoundAssignmentTests
{
    [TestMethod]
    public void Variable_PlusEquals_Int()
        => AreEqual(15, ExecuteScalar<int>("declare @v int = 10; set @v += 5; select @v"));

    [TestMethod]
    public void Variable_MinusEquals_Int()
        => AreEqual(7, ExecuteScalar<int>("declare @v int = 10; set @v -= 3; select @v"));

    [TestMethod]
    public void Variable_StarEquals_Int()
        => AreEqual(20, ExecuteScalar<int>("declare @v int = 10; set @v *= 2; select @v"));

    [TestMethod]
    public void Variable_SlashEquals_IntTruncates()
        => AreEqual(3, ExecuteScalar<int>("declare @v int = 10; set @v /= 3; select @v"));

    [TestMethod]
    public void Variable_PercentEquals_Int()
        => AreEqual(1, ExecuteScalar<int>("declare @v int = 10; set @v %= 3; select @v"));

    [TestMethod]
    public void Variable_AndEquals_Int()
        => AreEqual(2, ExecuteScalar<int>("declare @v int = 10; set @v &= 6; select @v"));

    [TestMethod]
    public void Variable_OrEquals_Int()
        => AreEqual(15, ExecuteScalar<int>("declare @v int = 10; set @v |= 5; select @v"));

    [TestMethod]
    public void Variable_XorEquals_Int()
        => AreEqual(12, ExecuteScalar<int>("declare @v int = 10; set @v ^= 6; select @v"));

    /// <summary>
    /// NULL propagates through compound arithmetic — an uninitialized
    /// variable is NULL, and NULL <c>+</c> int → NULL.
    /// </summary>
    [TestMethod]
    public void Variable_NullPlusEquals_StaysNull()
        => AreEqual(DBNull.Value, ExecuteScalar("declare @v int; set @v += 5; select @v"));

    [TestMethod]
    public void Variable_StringPlusEquals_Concatenates()
        => AreEqual("hi there", ExecuteScalar("declare @s varchar(50) = 'hi'; set @s += ' there'; select @s"));

    [TestMethod]
    public void Variable_StringPlusEquals_NullRhs_Propagates()
        => AreEqual(DBNull.Value, ExecuteScalar("declare @s varchar(50) = 'hi'; set @s += cast(null as varchar(5)); select @s"));

    /// <summary>
    /// Decimal participation widens the same way it does for plain <c>*</c>:
    /// <c>decimal(10,2) * int</c> stays decimal with scale preserved.
    /// </summary>
    [TestMethod]
    public void Variable_DecimalStarEquals_PreservesScale()
        => AreEqual(7.00m, ExecuteScalar<decimal>("declare @v decimal(10,2) = 3.50; set @v *= 2; select @v"));

    /// <summary>
    /// Decimal compound divide-by-zero raises Msg 8134, matching the plain
    /// <c>cast(10 as decimal(10,2)) / 0</c> path.
    /// </summary>
    [TestMethod]
    public void Variable_Decimal_DivideByZero_RaisesMsg8134()
        => AssertSqlError("declare @v decimal(10,2) = 10; set @v /= 0; select @v", 8134,
            "Divide by zero error encountered.");

    /// <summary>
    /// Probe-confirmed: SQL Server tokenizes <c>+ =</c> with a space as two
    /// separate operators and raises Msg 102 near <c>'+'</c>. The simulator's
    /// adjacency check enforces no whitespace between the arith char and
    /// trailing <c>=</c>, and names <c>'='</c> as the "near" token instead.
    /// </summary>
    [TestMethod]
    public void Variable_PlusSpaceEquals_RaisesMsg102()
    {
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar("declare @v int = 10; set @v + = 5; select @v"));
        AreEqual(102, ex.Number);
    }

    [TestMethod]
    public void Variable_PlusEquals_ChainedAcrossStatements()
    {
        var simulation = new Simulation();
        AreEqual(6, simulation.ExecuteScalar<int>("declare @v int = 0; set @v += 1; set @v += 2; set @v += 3; select @v"));
    }

    [TestMethod]
    public void Update_PlusEquals_AllRows()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10), (2, 20)
            """);
        AreEqual(2, simulation.ExecuteNonQuery("update t set v += 5"));
        using var reader = simulation.CreateCommand("select v from t order by id").ExecuteReader();
        IsTrue(reader.Read()); AreEqual(15, reader.GetInt32(0));
        IsTrue(reader.Read()); AreEqual(25, reader.GetInt32(0));
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void Update_PlusEquals_WhereClause_OnlySelectedRows()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10), (2, 20), (3, 30)
            """);
        AreEqual(1, simulation.ExecuteNonQuery("update t set v += 100 where id = 2"));
        using var reader = simulation.CreateCommand("select v from t order by id").ExecuteReader();
        IsTrue(reader.Read()); AreEqual(10, reader.GetInt32(0));
        IsTrue(reader.Read()); AreEqual(120, reader.GetInt32(0));
        IsTrue(reader.Read()); AreEqual(30, reader.GetInt32(0));
    }

    /// <summary>
    /// Multi-column SET with mixed plain / compound. The pre-update snapshot
    /// is shared across all assignments in a single SET (matches existing
    /// multi-column UPDATE semantics), so <c>a *= 2, b = a</c> sees the
    /// original <c>a</c>, not the doubled one.
    /// </summary>
    [TestMethod]
    public void Update_MultiColumnSet_MixedPlainAndCompound()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, a int, b int);
            insert t values (1, 3, 0)
            """);
        AreEqual(1, simulation.ExecuteNonQuery("update t set a *= 2, b = a where id = 1"));
        using var reader = simulation.CreateCommand("select a, b from t").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(6, reader.GetInt32(0));
        AreEqual(3, reader.GetInt32(1));
    }

    [TestMethod]
    public void Update_QualifiedColumn_PlusEquals()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10)
            """);
        AreEqual(1, simulation.ExecuteNonQuery("update t set t.v += 5 where id = 1"));
        AreEqual(15, simulation.ExecuteScalar<int>("select v from t"));
    }

    [TestMethod]
    public void Update_StringPlusEquals_Concatenates()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, s varchar(20));
            insert t values (1, 'hi'), (2, 'there')
            """);
        AreEqual(1, simulation.ExecuteNonQuery("update t set s += '!' where id = 1"));
        using var reader = simulation.CreateCommand("select s from t order by id").ExecuteReader();
        IsTrue(reader.Read()); AreEqual("hi!", reader.GetString(0));
        IsTrue(reader.Read()); AreEqual("there", reader.GetString(0));
    }

    /// <summary>
    /// NULL column value + int → NULL: the compound operator participates in
    /// three-valued logic the same way plain <c>+</c> does.
    /// </summary>
    [TestMethod]
    public void Update_NullColumnPlusEquals_StaysNull()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int null);
            insert t values (1, null), (2, 5)
            """);
        AreEqual(2, simulation.ExecuteNonQuery("update t set v += 10"));
        using var reader = simulation.CreateCommand("select v from t order by id").ExecuteReader();
        IsTrue(reader.Read()); IsTrue(reader.IsDBNull(0));
        IsTrue(reader.Read()); AreEqual(15, reader.GetInt32(0));
    }

    [TestMethod]
    public void Update_FromJoinSyntax_CompoundWithAlias()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            create table u (id int, bonus int);
            insert t values (1, 10), (2, 20);
            insert u values (1, 5), (2, 50)
            """);
        AreEqual(2, simulation.ExecuteNonQuery("update t set v += u.bonus from t join u on t.id = u.id"));
        using var reader = simulation.CreateCommand("select v from t order by id").ExecuteReader();
        IsTrue(reader.Read()); AreEqual(15, reader.GetInt32(0));
        IsTrue(reader.Read()); AreEqual(70, reader.GetInt32(0));
    }

    // A compound operator on the variable of `@v = col = expr` is refused at
    // that operator (probed 2026-09-24 against SQL Server 2025).
    [TestMethod]
    public void UpdateSet_CompoundVariableInTheThreePartShape_IsMsg102AtTheOperator()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (v int)");
        simulation.ValidateSyntaxError("declare @x int; update t set @x += v = 1", "+=");
        AreEqual(3, simulation.ExecuteScalar("declare @x int = 0; insert t values (3); update t set @x += v; select @x"));
    }

    // A SELECT list assigns with the compound operators too, reading the
    // variable as each row assigns it (probed 2026-09-25 against SQL Server
    // 2025) — the dynamic-SQL-building idiom `SELECT @sql += … FROM sys.…`.
    [TestMethod]
    [DataRow("declare @s varchar(100) = ''; select @s += name from (values ('a'), ('b'), ('c')) v(name); select @s", "abc")]
    [DataRow("declare @n int = 1; select @n *= x from (values (2), (3)) v(x); select @n", 6)]
    [DataRow("declare @n int = 1; select @n += 1, @n *= 10; select @n", 20)]
    [DataRow("declare @n int = 5; select @n - 1 as r", 4)]
    public void SelectList_CompoundAssignment(string sql, object expected)
        => AreEqual(expected, new Simulation().ExecuteScalar(sql));

    /// <summary>A MERGE's SET list takes them in a batch that makes the table it writes too.</summary>
    [TestMethod]
    [DataRow("a += 1", "6")]
    [DataRow("a *= 2, a = a", null)]
    [DataRow("@v = a, a -= 1", "4")]
    public void Merge_OverATableItsBatchMakes(string set, string? expected)
    {
        var batch = $"declare @v int; create table #m (a int); insert #m values (5); merge #m t using (select 1 k) q on 1 = 1 when matched then update set {set}; select cast(a as varchar(9)) from #m";
        if (expected is null)
            _ = new Simulation().AssertSqlError(batch, 264);
        else
            AreEqual(expected, new Simulation().ExecuteScalar(batch));
    }

    /// <summary><c>||=</c> concatenates at each place the others assign, whatever CONCAT_NULL_YIELDS_NULL says (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("declare @v varchar(10) = 'a'; set @v ||= 'b'; select @v", "ab")]
    [DataRow("declare @v varchar(10) = 'a'; select @v ||= 'b', @v ||= 'c'; select @v", "abc")]
    [DataRow("declare @v varchar(3) = 'ab'; set @v ||= 'cdef'; select @v", "abc")]
    [DataRow("declare @v varchar(5) = '1', @i int = 2; set @v ||= @i; select @v", "12")]
    [DataRow("declare @v varchar(10) = 'a'; set @v ||= 'b' + 'c' || 'd'; select @v", "abcd")]
    [DataRow("declare @v varbinary(9) = 0x1a; set @v ||= 0x2b; select convert(varchar(9), @v, 1)", "0x1A2B")]
    [DataRow("set concat_null_yields_null off; declare @v varchar(9) = 'a'; set @v ||= null; select isnull(@v, 'null')", "null")]
    [DataRow("declare @v varchar(20) = ''; select @v ||= s + ',' from t where s is not null; select @v", "x,")]
    [DataRow("update t set s ||= 'y'; select string_agg(isnull(s, '~'), ',') within group (order by a) from t", "xy,~")]
    [DataRow("update t set t.s ||= 'y' from t where a = 1; select s from t where a = 1", "xy")]
    [DataRow("declare @v varchar(9) = 'a'; update t set @v ||= s where a = 1; select @v", "ax")]
    [DataRow("declare @v varchar(10); update t set @v = s ||= 'z' where a = 1; select @v", "xz")]
    [DataRow("merge t using (select 1 k) q on t.a = q.k when matched then update set s ||= '!'; select s from t where a = 1", "x!")]
    public void Concatenation(string statements, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar("create table t (a int, s varchar(10)); insert t values (1, 'x'), (2, null); " + statements));

    [TestMethod]
    [DataRow("declare @v int = 1; set @v ||= 2", 402)]
    [DataRow("declare @v varchar(9); set @v || = 'b'", 102)]
    [DataRow("declare @v varchar(9); set @v | |= 'b'", 102)]
    [DataRow("select 1 where 'a' ||= 'b'", 102)]
    public void Concatenation_Refused(string statement, int number)
        => _ = new Simulation().AssertSqlError(statement, number);
}
