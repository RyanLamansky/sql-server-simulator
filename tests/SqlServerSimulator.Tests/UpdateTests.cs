using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for single-table <c>UPDATE table SET col = expr [, col = expr]*
/// [WHERE pred]</c>: row-count return, multi-column SET pre-update snapshot,
/// identity / computed column rejection, NOT NULL / CHECK / PK re-validation
/// with UPDATE-verbed messages, scalar-subquery RHS, oversize-row off-row push,
/// and the EF7+ multi-table-syntax form.
/// </summary>
[TestClass]
public sealed class UpdateTests
{
    private static List<int> ReadInts(DbCommand command)
    {
        using var reader = command.ExecuteReader();
        var values = new List<int>();
        while (reader.Read())
            values.Add(reader.GetInt32(0));
        return values;
    }

    private static List<string> ReadStrings(DbCommand command)
    {
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
            values.Add(reader.GetString(0));
        return values;
    }

    /// <summary>A missing target is what an UPDATE says of itself, ahead of its SET list's subqueries naming it.</summary>
    [TestMethod]
    [DataRow("update nob set a = (select max(v) from s where s.m = nob.m)")]
    [DataRow("update dbo.nob set a = case when (select top (1) v from s where s.m = dbo.nob.m) is null then 0 else 1 end where a = 1")]
    public void MissingTarget_IsTheOneError(string update)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table s (m int, v varchar(10))");
        HasCount(1, simulation.AssertSqlError(update, 208).Errors);
    }

    /// <summary>
    /// A write seeking its one row by key computes the key's value as it
    /// starts, so one that fails is an error over an empty table too, where the
    /// values it would have set stay uncomputed (probed 2027-01-01 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("update e set v = 1 where id = 'a'", 245)]
    [DataRow("declare @x nvarchar(50) = N'a'; delete e where id = @x", 245)]
    [DataRow("declare @x nvarchar(50) = N'a'; update e set v = 1 where v = 1 and id = @x", 245)]
    [DataRow("declare @z int = 0; delete e where id = 1 / @z", 8134)]
    [DataRow("with c as (select * from e) delete c where id = 'a'", 245)]
    [DataRow("declare @z int = 0; update e set v = 1 / @z where id = 9", 0)]
    [DataRow("declare @z int = 0; delete e where id = 9 and v = 1 / @z", 0)]
    public void WriteByKey_ComputesTheKeyOverNoRows(string write, int number)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table e (id int primary key, v int)");
        if (number == 0)
            _ = simulation.ExecuteNonQuery(write);
        else
            _ = simulation.AssertSqlError(write, number);
    }

    [TestMethod]
    public void Update_BasicWhere_OneRow()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10), (2, 20), (3, 30)
            """);

        AreEqual(1, simulation.ExecuteNonQuery("update t set v = 99 where id = 2"));
        CollectionAssert.AreEqual(new[] { 10, 99, 30 }, ReadInts(simulation.CreateCommand("select v from t order by id")));
    }

    [TestMethod]
    public void Update_NoWhere_TouchesAllRows()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10), (2, 20), (3, 30)
            """);

        AreEqual(3, simulation.ExecuteNonQuery("update t set v = v + 1"));
        CollectionAssert.AreEqual(new[] { 11, 21, 31 }, ReadInts(simulation.CreateCommand("select v from t order by id")));
    }

    [TestMethod]
    public void Update_WhereMatchesNothing_ZeroAffected()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10)
            """);

        AreEqual(0, simulation.ExecuteNonQuery("update t set v = 99 where id = 999"));
    }

    [TestMethod]
    public void Update_MultipleSetClauses()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, name varchar(20), age int);
            insert t values (1, 'alice', 30)
            """);

        AreEqual(1, simulation.ExecuteNonQuery("update t set name = 'ALICE', age = 31 where id = 1"));

        using var connection = simulation.CreateOpenConnection();
        using var reader = connection.CreateCommand("select name, age from t").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("ALICE", reader.GetString(0));
        AreEqual(31, reader.GetInt32(1));
    }

    // `set a = 100, b = a + 1` over (a=10, b=20) → (a=100, b=11) — b reads pre-update a.
    [TestMethod]
    public void Update_MultipleSet_RhsReadsPreUpdateSnapshot()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, a int, b int);
            insert t values (1, 10, 20)
            """);

        _ = simulation.ExecuteNonQuery("update t set a = 100, b = a + 1 where id = 1");

        using var connection = simulation.CreateOpenConnection();
        using var reader = connection.CreateCommand("select a, b from t").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(100, reader.GetInt32(0));
        AreEqual(11, reader.GetInt32(1));
    }

    // max(v) is computed pre-update: row 1 (v=10) becomes max(v)=20.
    [TestMethod]
    public void Update_ScalarSubqueryRhs_SeesPreUpdateState()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10), (2, 20)
            """);

        _ = simulation.ExecuteNonQuery("update t set v = (select max(v) from t) where id = 1");

        CollectionAssert.AreEqual(new[] { 20, 20 }, ReadInts(simulation.CreateCommand("select v from t order by id")));
    }

    [TestMethod]
    public void Update_IdentityColumn_RaisesMsg8102()
        => new Simulation().AssertSqlError("""
            create table t (id int identity(1,1), v int);
            insert t (v) values (10);
            update t set id = 99
            """, 8102, "Cannot update identity column 'id'.");

    [TestMethod]
    public void Update_ComputedColumn_RaisesMsg271()
        => _ = new Simulation().AssertSqlError("""
            create table t (a int, b as a + 1);
            insert t (a) values (10);
            update t set b = 99
            """, 271);

    [TestMethod]
    public void Update_NotNullViolation_RaisesMsg515WithUpdateVerb()
    {
        var ex = new Simulation().AssertSqlError("""
            create table t (id int, label varchar(20) not null);
            insert t values (1, 'a');
            update t set label = null where id = 1
            """, 515);
        Contains("UPDATE fails.", ex.Message);
    }

    [TestMethod]
    public void Update_CheckViolation_RaisesMsg547WithUpdateStatement()
    {
        var ex = new Simulation().AssertSqlError("""
            create table t (id int, age int, check (age >= 0));
            insert t values (1, 30);
            update t set age = -1 where id = 1
            """, 547);
        Contains("UPDATE statement", ex.Message);
    }

    [TestMethod]
    public void Update_PrimaryKeyDuplicate_RaisesMsg2627()
        => _ = new Simulation().AssertSqlError("""
            create table t (k int primary key, v int);
            insert t values (1, 10), (2, 20);
            update t set k = 2 where k = 1
            """, 2627);

    // Updating PK to its own value is no-op key-wise; affected-set exclusion in EnforceKeyConstraintsForUpdate.
    [TestMethod]
    public void Update_PrimaryKeyToSameValue_NoSelfCollision()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (k int primary key, v int);
            insert t values (1, 10), (2, 20)
            """);

        AreEqual(1, simulation.ExecuteNonQuery("update t set k = 1, v = 99 where k = 1"));
    }

    [TestMethod]
    public void Update_TypeCoercion_StringToInt()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10)
            """);

        _ = simulation.ExecuteNonQuery("update t set v = '99' where id = 1");

        CollectionAssert.AreEqual(new[] { 99 }, ReadInts(simulation.CreateCommand("select v from t")));
    }

    [TestMethod]
    public void Update_BadCoercion_RaisesMsg245()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            insert t values (1, 10);
            update t set v = 'abc' where id = 1
            """, 245);

    [TestMethod]
    public void Update_NonexistentTable_RaisesMsg208()
        => _ = new Simulation().AssertSqlError("update no_such set v = 1", 208);

    [TestMethod]
    public void Update_NonexistentColumn_RaisesMsg207()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int);
            update t set no_such = 1
            """, 207);

    [TestMethod]
    public void Update_ComputedColumnRecomputedAfterDependencyChange()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, a int, b as a + 100);
            insert t (id, a) values (1, 5);
            update t set a = 50 where id = 1
            """);

        using var connection = simulation.CreateOpenConnection();
        using var reader = connection.CreateCommand("select a, b from t").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(50, reader.GetInt32(0));
        AreEqual(150, reader.GetInt32(1));
    }

    // varchar(8000) starting at 'short' (5 bytes) grows to 8000 bytes — encoder pushes off-row when row > 8060.
    [TestMethod]
    public void Update_GrowingVarcharPastInline_ReencodesWithOffRowPush()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, big varchar(8000));
            insert t values (1, 'short')
            """);

        using var connection = simulation.CreateOpenConnection();
        using var update = connection.CreateCommand("update t set big = @big where id = 1");
        var bigParam = update.CreateParameter();
        bigParam.ParameterName = "@big";
        bigParam.Value = new string('x', 8000);
        _ = update.Parameters.Add(bigParam);
        _ = update.ExecuteNonQuery();

        using var reader = connection.CreateCommand("select big from t").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(8000, reader.GetString(0).Length);
    }

    // EF Core 8 emits `UPDATE ... OUTPUT 1 WHERE ...` as a rows-affected detector.
    [TestMethod]
    public void Update_OutputLiteralOne_YieldsOneRowPerAffected()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10), (2, 20), (3, 30)
            """);

        using var connection = simulation.CreateOpenConnection();
        using var reader = connection.CreateCommand("update t set v = v + 100 output 1 where id <= 2").ExecuteReader();
        var ones = new List<int>();
        while (reader.Read())
            ones.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 1, 1 }, ones);
    }

    [TestMethod]
    public void Update_OutputInsertedColumn_YieldsNewValue()
        => AreEqual(99, new Simulation().ExecuteScalar("""
            create table t (id int, v int);
            insert t values (1, 10);
            update t set v = 99 output inserted.v where id = 1
            """));

    [TestMethod]
    public void Update_OutputDeletedColumn_YieldsOldValue()
        => AreEqual(10, new Simulation().ExecuteScalar("""
            create table t (id int, v int);
            insert t values (1, 10);
            update t set v = 99 output deleted.v where id = 1
            """));

    [TestMethod]
    public void Update_OutputBothInsertedAndDeleted_YieldsBoth()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10)
            """);

        using var connection = simulation.CreateOpenConnection();
        using var reader = connection.CreateCommand("update t set v = v * 5 output deleted.v as old_v, inserted.v as new_v where id = 1").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(10, reader.GetInt32(0));
        AreEqual(50, reader.GetInt32(1));
    }

    [TestMethod]
    public void Update_OutputBareColumnRef_RaisesMsg207()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            insert t values (1, 10);
            update t set v = 99 output v where id = 1
            """, 207);

    [TestMethod]
    public void Update_OutputZeroAffected_EmptyResultSet()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 10)
            """);

        using var connection = simulation.CreateOpenConnection();
        using var reader = connection.CreateCommand("update t set v = 99 output 1 where id = 999").ExecuteReader();
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void Update_ThenSelect_SeesNewState()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, name varchar(30));
            insert t values (1, 'old')
            """);

        _ = simulation.ExecuteNonQuery("update t set name = 'new' where id = 1");
        CollectionAssert.AreEqual(new[] { "new" }, ReadStrings(simulation.CreateCommand("select name from t")));

        _ = simulation.ExecuteNonQuery("update t set name = 'newer' where id = 1");
        CollectionAssert.AreEqual(new[] { "newer" }, ReadStrings(simulation.CreateCommand("select name from t")));
    }

    [TestMethod]
    public void Update_MultiTableSyntax_AcceptsAliasFormWithFromClause()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, name varchar(30));
            insert t values (1, 'a'), (2, 'b'), (3, 'c')
            """);

        AreEqual(1, simulation.ExecuteNonQuery(
            "update [a] set [a].[name] = upper([a].[name]) from t as [a] where [a].[id] = 2"));

        CollectionAssert.AreEqual(new[] { "a", "B", "c" }, ReadStrings(simulation.CreateCommand("select name from t order by id")));
    }

    [TestMethod]
    public void Update_MultiTableSyntax_NoWhereClause_UpdatesAllRows()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, name varchar(30));
            insert t values (1, 'a'), (2, 'b')
            """);

        AreEqual(2, simulation.ExecuteNonQuery("update [a] set [a].[name] = 'X' from t as [a]"));

        CollectionAssert.AreEqual(new[] { "X", "X" }, ReadStrings(simulation.CreateCommand("select name from t order by id")));
    }

    [TestMethod]
    public void Update_MultiTableSyntax_AliasUnknownAndNoFromClause_RaisesInvalidObject()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int)");

        var ex = Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery("update [unknown] set [unknown].[id] = 1"));
        Contains("Invalid object name", ex.Message);
    }

    // Joined-source UPDATE: targets matching multiple join rows update exactly once (probe-confirmed).
    [TestMethod]
    public void Update_MultiTableSyntax_JoinedFromClause_UpdatesEachTargetOnce()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table customers (id int primary key, status varchar(20));
            create table orders (id int primary key, customerId int, total decimal(10, 2));
            insert customers values (1, 'New'), (2, 'New'), (3, 'New');
            insert orders values (10, 1, 50), (11, 1, 200), (12, 2, 150), (13, 2, 250)
            """);

        AreEqual(2, simulation.ExecuteNonQuery(
            "update c set c.status = 'Active' from customers c inner join orders o on o.customerId = c.id where o.total > 100"));

        CollectionAssert.AreEqual(new[] { "Active", "Active", "New" },
            ReadStrings(simulation.CreateCommand("select status from customers order by id")));
    }

    [TestMethod]
    public void Update_JoinedFromClause_AliasNotInFrom_RaisesMsg208()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int);
            create table u (id int)
            """);
        var ex = Throws<SimulatedSqlException>(() =>
            _ = simulation.ExecuteNonQuery("update [x] set [x].[id] = 1 from t as [a] inner join u as [b] on [a].[id] = [b].[id]"));
        Contains("Invalid object name", ex.Message);
    }

    // LEFT JOIN with no right match: target rows still update; SET RHS sees NULL for right-side columns.
    [TestMethod]
    public void Update_JoinedFromClause_LeftJoinNullRight_StillUpdatesTarget()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table customers (id int primary key, status varchar(20));
            create table orders (id int primary key, customerId int, total decimal(10, 2));
            insert customers values (1, 'New'), (2, 'New');
            insert orders values (10, 1, 50)
            """);

        AreEqual(2, simulation.ExecuteNonQuery(
            "update c set c.status = 'Touched' from customers c left join orders o on o.customerId = c.id and o.total > 1000"));

        CollectionAssert.AreEqual(new[] { "Touched", "Touched" },
            ReadStrings(simulation.CreateCommand("select status from customers order by id")));
    }

    // Multi-match SET RHS: target matching multiple rows uses FIRST match's value (heap-scan order).
    [TestMethod]
    public void Update_JoinedFromClause_SetRhsFromOtherSource_UsesFirstMatch()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table customers (id int primary key, status varchar(20));
            create table orders (id int primary key, customerId int, code varchar(10));
            insert customers values (1, 'New');
            insert orders values (10, 1, 'A'), (11, 1, 'B')
            """);

        AreEqual(1, simulation.ExecuteNonQuery(
            "update c set c.status = o.code from customers c inner join orders o on o.customerId = c.id"));

        CollectionAssert.AreEqual(new[] { "A" }, ReadStrings(simulation.CreateCommand("select status from customers")));
    }

    /// <summary>
    /// A subquery in a SET expression can reference the update target's
    /// columns — <c>SET alias = (SELECT MAX(v) FROM (VALUES (t.name),(t.goes_by)) x(v))</c>
    /// is what ORMs emit for GREATEST / LEAST. Runtime already threaded the
    /// per-row resolver; only parse-time type resolution was missing, so the
    /// whole shape raised Msg 207.
    /// </summary>
    [TestMethod]
    public void Update_SetExpression_SubqueryReferencesTargetColumns()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table au (id int identity primary key, name varchar(20), goes_by varchar(20), alias varchar(20))",
            "insert au (name, goes_by) values ('James Smith', 'Jim')");

        _ = sim.ExecuteNonQuery(
            "update au set alias = (select max(value) from (values (au.name), (au.goes_by)) as _g(value))");
        AreEqual("Jim", (string)sim.ExecuteScalar("select alias from au")!);

        // The plain correlated scalar form works too.
        _ = sim.ExecuteNonQuery("update au set alias = (select au.name)");
        AreEqual("James Smith", (string)sim.ExecuteScalar("select alias from au")!);
    }

    // ---- variables in the SET list (probed 2026-09-24 against SQL Server 2025) ----

    private const string VariableSeed = "create table u (id int, v int); insert u values (1, 10), (2, 20);";

    private static string UpdatedRows(string statement) =>
        (string)new Simulation().ExecuteScalar(
            $"{VariableSeed} {statement}; select concat(@x, ':', string_agg(concat(id, '/', v), ',') within group (order by id)) from u")!;

    [TestMethod]
    [DataRow("declare @x int = 0; update u set @x = v = v + @x", "30:1/10,2/30")]
    [DataRow("declare @x int = 0; update u set @x = v = 5, id = @x", "5:5/5,5/5")]
    [DataRow("declare @x int = 1; update u set @x = @x + 1, v = @x", "3:1/2,2/3")]
    [DataRow("declare @x int = 1; update u set v = @x, @x = @x + 1", "3:1/2,2/3")]
    [DataRow("declare @x int = 0; update u set v = 100, @x = v", "20:1/100,2/100")]
    [DataRow("declare @x int = 0; update u set id = @x, @x = v = id + 50", "52:51/51,52/52")]
    [DataRow("declare @x int; update u set @x = v += 1", "21:1/11,2/21")]
    [DataRow("declare @x int = 0; update u set @x += v", "30:1/10,2/20")]
    [DataRow("declare @x int = 0; update u set @x = u.v = 3", "3:1/3,2/3")]
    [DataRow("declare @x int = 0; update u set @x = v = 3 where 1 = 0", "0:1/10,2/20")]
    public void VariablesAssignFirst_ThenColumnsReadThem(string statement, string expected)
        => AreEqual(expected, UpdatedRows(statement));

    [TestMethod]
    public void VariableOnly_CountsTheRows()
        => AreEqual("2|2", new Simulation().ExecuteScalar($"{VariableSeed} declare @x int; update u set @x = id; select concat(@x, '|', @@rowcount)"));

    [TestMethod]
    public void VariableOfAnotherType_RaisesMsg425()
        => new Simulation().AssertSqlError($"{VariableSeed} declare @x bigint = 0; update u set @x = v = 1", 425,
            "Data type bigint of receiving variable is not equal to the data type int of column 'v'.");

    [TestMethod]
    [DataRow("declare @x int; update u set @x += v = 1")]
    [DataRow("declare @x int, @y int; update u set @x = @y = v")]
    public void ChainedForms_RaiseMsg102(string statement)
        => new Simulation().AssertSqlError($"{VariableSeed} {statement}", 102);

    /// <summary>
    /// <c>SET col.WRITE(expression, @Offset, @Length)</c> over a MAX column
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("varchar(max)", "'hello world'", "'HELLO', 0, 5", "HELLO world")]
    [DataRow("varchar(max)", "'abc'", "'xyz', null, 0", "abcxyz")]
    [DataRow("varchar(max)", "'abcdef'", "null, 2, null", "ab")]
    [DataRow("varchar(max)", "'abcdef'", "'X', 4, 100", "abcdX")]
    [DataRow("varchar(max)", "''", "'X', 0, 0", "X")]
    [DataRow("nvarchar(max)", "N'abcdef'", "N'ZZ', 1, 3", "aZZef")]
    [DataRow("varbinary(max)", "0x01020304", "0xFF, 1, 2", "0x01FF04")]
    [DataRow("varchar(max)", "'abcdef'", "'X', 1, 9223372036854775807", "aX")]
    [DataRow("nvarchar(max)", "N'hello'", "N'Z', 5, 9223372036854775807", "helloZ")]
    public void Update_WriteMutator(string type, string initial, string arguments, string expected)
    {
        var read = type == "varbinary(max)" ? "convert(varchar(20), a, 1)" : "a";
        AreEqual(expected, (string?)new Simulation().ExecuteScalar($"create table t (a {type}); insert t values ({initial}); update t set a.write({arguments}); select {read} from t"));
        AreEqual(expected, (string?)new Simulation().ExecuteScalar($"create table t (a {type}); insert t values ({initial}); merge t using (values (1)) s (n) on 1 = 1 when matched then update set a.write({arguments}); select {read} from t"));
    }

    [TestMethod]
    [DataRow("varchar(max)", "null", "'x', 0, 0", 5302)]
    [DataRow("varchar(max)", "'abc'", "'x', 10, 0", 582)]
    [DataRow("varchar(max)", "'abc'", "'x', -1, 0", 583)]
    [DataRow("varchar(10)", "'abc'", "'x', 0, 1", 258)]
    public void Update_WriteMutator_Refusals(string type, string initial, string arguments, int number)
    {
        _ = new Simulation().AssertSqlError($"create table t (a {type}); insert t values ({initial}); update t set a.write({arguments})", number);
        _ = new Simulation().AssertSqlError($"create table t (a {type}); insert t values ({initial}); merge t using (values (1)) s (n) on 1 = 1 when matched then update set a.write({arguments});", number);
    }

    /// <summary>A MERGE's <c>.WRITE</c> reads its source, beside other assignments; a qualified column takes none (probed 2026-12-26 against SQL Server 2025).</summary>
    [TestMethod]
    public void Merge_WriteMutator_ReadsTheSource()
    {
        var simulation = new Simulation();
        AreEqual("srcabc|9", simulation.ExecuteScalar("create table t (id int primary key, v varchar(max), n int); insert t values (1, 'abc', 0); merge t using (values (1, 'src')) s (id, x) on t.id = s.id when matched then update set v.write(s.x, 0, 0), n = 9; select concat(v, '|', n) from t"));
        _ = simulation.AssertSqlError("merge t using (values (1)) s (id) on t.id = s.id when matched then update set t.v.write('Z', 0, 0);", 102);
        _ = simulation.ExecuteNonQuery("create view w as select id, v as x from t");
        AreEqual("Xrcabc", simulation.ExecuteScalar("merge w using (values (1)) s (id) on w.id = s.id when matched then update set x.write('X', 0, 1); select v from t"));
        AreEqual("XrcabcQ", simulation.ExecuteScalar("with c as (select id, v from t) merge c using (values (1)) s (id) on c.id = s.id when matched then update set v.write('Q', null, null); select v from t"));
    }

    [TestMethod]
    public void Update_TargetTheFromClauseReadsTwice_RaisesMsg8154()
        => new Simulation().AssertSqlError("create table t (id int, v int); update t set v = 5 from t a join t b on a.id = b.id", 8154, "The table 't' is ambiguous.");

    /// <summary>
    /// <c>SET @v = col = expr</c>'s variable must hold every column value:
    /// Msg 426 for a shorter string, Msg 4187 for a narrower decimal (probed
    /// 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("varchar(5)", "varchar(2)", "'abcde'", "The length 2 of the receiving variable is less than the length 5 of the column 'a'.")]
    [DataRow("nvarchar(5)", "nvarchar(2)", "N'abcde'", "The length 4 of the receiving variable is less than the length 10 of the column 'a'.")]
    [DataRow("varchar(max)", "varchar(2)", "'abcde'", "The length 2 of the receiving variable is less than the length 8100 of the column 'a'.")]
    [DataRow("decimal(10, 2)", "decimal(5, 2)", "3", "Data type decimal of receiving variable cannot store all values of the data type decimal of column 'a' without data loss.")]
    public void Update_ReceivingVariableNarrowerThanTheColumn(string column, string variable, string value, string message)
        => AreEqual(message, Throws<SimulatedSqlException>(() => new Simulation().ExecuteNonQuery($"create table t (a {column}); declare @v {variable}; update t set @v = a = {value}")).Errors[0].Message);

    [TestMethod]
    public void Update_TableVariableQualifiedSetTarget_IsASyntaxError()
        => _ = new Simulation().AssertSqlError("declare @t table (a int); update @t set @t.a = 2", 102);

    /// <summary>A target the batch creates defers the SET list's refusals to the run (probed 2026-10-01).</summary>
    [TestMethod]
    [DataRow("update t set a = sum(a)", 157)]
    [DataRow("update t set a = row_number() over (order by a)", 4108)]
    public void Update_SetRefusalOverATableTheBatchCreates_WaitsForTheRun(string update, int number)
    {
        var simulation = new Simulation();
        _ = simulation.AssertSqlError($"create table t (a int); insert t values (1); {update}", number);
        AreEqual(1, simulation.ExecuteScalar<int>("select count(*) from t"));
    }

    [TestMethod]
    public void ASetSubquery_ReadsTheFromClausesAliasOfATargetNamedByItsTable()
        => AreEqual("5", new Simulation().ExecuteScalar("""
            create table r (id int, d varchar(10));
            insert r values (1, 'x');
            create table s (id int, v int);
            insert s values (1, 5);
            update r set d = cast((select max(v) from s where s.id = a.id) as varchar(10)) from r a;
            select d from r
            """));
}
