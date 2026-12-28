using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

[TestClass]
public sealed class OptionalSemicolonTests
{
    [TestMethod]
    public void DeclareThenSelect_NoSeparator_Works()
        => AreEqual(7, ExecuteScalar<int>("declare @v int = 7 select @v"));

    [TestMethod]
    public void SetThenSet_NoSeparator_Works()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand("declare @v int, @w int set @v = 1 set @w = 2 select @v + @w");
        AreEqual(3, cmd.ExecuteScalar());
    }

    [TestMethod]
    public void SelectThenSelect_NoSeparator_YieldsTwoResultSets()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand("select 1 as a select 2 as b");
        using var reader = cmd.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(2, reader.GetInt32(0));
    }

    [TestMethod]
    public void InsertThenSelect_NoSeparator_Works()
    {
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("create table t (id int)").ExecuteNonQuery();
        AreEqual(1, conn.CreateCommand("insert t values (1) select count(*) from t").ExecuteScalar());
    }

    [TestMethod]
    public void BeginTranThenRollback_NoSeparator_Works()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        _ = sim.ExecuteNonQuery("begin tran insert t values (1) rollback");
        AreEqual(0, sim.ExecuteScalar<int>("select count(*) from t"));
    }

    [TestMethod]
    public void CreateInsertSelect_NoSeparators_Works()
    {
        using var conn = new Simulation().CreateOpenConnection();
        AreEqual(1, conn.CreateCommand(
            "create table t (id int) insert t values (1) select count(*) from t").ExecuteScalar());
    }

    [TestMethod]
    public void NewlineBetweenStatements_NoSeparator_Works()
        => AreEqual(7, ExecuteScalar<int>("declare @v int = 7\nselect @v"));

    [TestMethod]
    public void DoubleSemicolon_Works()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand("select 1 as a;;select 2 as b");
        using var reader = cmd.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(2, reader.GetInt32(0));
    }

    [TestMethod]
    public void TrailingSemicolons_Works()
        => AreEqual(1, ExecuteScalar<int>("select 1;;;"));

    [TestMethod]
    public void LeadingSemicolons_Works()
        => AreEqual(1, ExecuteScalar<int>(";;select 1"));

    [TestMethod]
    public void EmptyBatchOfSemicolons_NoOp()
    {
        // SqlClient's ExecuteNonQuery returns -1 when no DML statement ran;
        // a batch of bare `;`s should produce that sentinel rather than
        // throwing.
        using var conn = new Simulation().CreateOpenConnection();
        AreEqual(-1, conn.CreateCommand(";;").ExecuteNonQuery());
    }

    /// <summary>A FROM of a later statement, <c>FETCH NEXT FROM c</c>, is none of a query's written without one.</summary>
    [TestMethod]
    [DataRow("create function f () returns int as begin declare @v int = 1 declare c cursor local for select 5 where 1 = 1 open c fetch next from c into @v return @v end", "select dbo.f()", 5)]
    [DataRow("create table t (a int)", "declare @r int = 4 select @r = 7 where 1 = 1 truncate table t select @r from (values (1)) q (a)", 7)]
    [DataRow("create table t (a int)", "declare @v int declare c cursor local for select 6 open c fetch next from c into @v close c deallocate c select @v", 6)]
    [DataRow("create table t (a int)", "declare @v int select @v = case when 1 = 1 then 8 else 9 end from (values (1)) q (a) select @v", 8)]
    public void SelectWithoutFrom_LeavesTheNextStatementsFromAlone(string setup, string sql, int expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(setup);
        AreEqual(expected, simulation.ExecuteScalar(sql));
    }

    [TestMethod]
    public void CteAtBatchStart_NoSemicolonNeeded()
        => AreEqual(1, ExecuteScalar<int>("with cte as (select 1 as x) select x from cte"));

    [TestMethod]
    public void CteAfterSemicolon_Works()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var cmd = conn.CreateCommand("select 0 as a;with cte as (select 1 as x) select x from cte");
        using var reader = cmd.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(0, reader.GetInt32(0));
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
    }

    [TestMethod]
    public void CteWithoutPrecedingSemicolon_RaisesMsg319()
        => AssertSqlError(
            "select 0 as a with cte as (select 1 as x) select x from cte",
            319,
            "Incorrect syntax near the keyword 'with'. If this statement is a common table expression, an xmlnamespaces clause or a change tracking context clause, the previous statement must be terminated with a semicolon.");

    [TestMethod]
    public void TwoCtesWithoutSemicolon_RaisesMsg336()
    {
        // Even when both statements are CTE-prefixed, the second WITH still
        // requires a `;` to separate it from the prior statement. Right after
        // a FROM source it is Msg 336 naming the CTE (probed 2026-09-24), and
        // the test drives iteration past the first result set, since
        // ExecuteScalar would short-circuit.
        using var conn = new Simulation().CreateOpenConnection();
        var ex = Throws<SimulatedSqlException>(() =>
            conn.CreateCommand(
                "with c1 as (select 1 as x) select x from c1 with c2 as (select 2 as y) select y from c2")
                .ExecuteNonQuery());
        AreEqual(336, ex.Number);
    }

    [TestMethod]
    public void MergeWithTrailingSemicolon_Works()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dst (id int)");
        _ = sim.ExecuteNonQuery("merge dst using (values (1)) v(x) on 1=0 when not matched then insert (id) values (v.x);");
        AreEqual(1, sim.ExecuteScalar<int>("select count(*) from dst"));
    }

    [TestMethod]
    public void MergeWithoutTrailingSemicolon_RaisesMsg10713()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dst (id int)");
        sim.AssertSqlError(
            "merge dst using (values (1)) v(x) on 1=0 when not matched then insert (id) values (v.x)",
            10713,
            "A MERGE statement must be terminated by a semi-colon (;).");
    }

    [TestMethod]
    public void MergeFollowedByAnotherStatementWithoutTerminator_RaisesMsg10713()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dst (id int)");
        _ = sim.AssertSqlError(
            "merge dst using (values (1)) v(x) on 1=0 when not matched then insert (id) values (v.x) select 1",
            10713);
    }

    [TestMethod]
    public void MergeThenSelectWithSemicolon_Works()
    {
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("create table dst (id int)").ExecuteNonQuery();
        AreEqual(
            1,
            conn.CreateCommand(
                "merge dst using (values (1)) v(x) on 1=0 when not matched then insert (id) values (v.x);select count(*) from dst")
            .ExecuteScalar());
    }

    [TestMethod]
    public void DbccFollowedBySelect_NoSeparator_Works()
    {
        // DBCC TRACEON's parser ends on the closing `)` (last consumed) rather
        // than the lookahead. The dispatch loop normalizes by advancing one
        // token when the cursor isn't already at a statement boundary; this
        // test exercises that path.
        AreEqual(1, ExecuteScalar<int>("dbcc traceon(460) select 1"));
    }

    [TestMethod]
    public void AlterDatabaseFollowedBySelect_NoSeparator_Works()
        => AreEqual(2, ExecuteScalar<int>(
            "alter database current set compatibility_level = 160 select 2"));

    [TestMethod]
    public void DeclareSetSelect_NoSeparators_Works()
    {
        using var conn = new Simulation().CreateOpenConnection();
        AreEqual(15, conn.CreateCommand(
            "declare @x int = 7 set @x = @x + 8 select @x").ExecuteScalar());
    }

    /// <summary>
    /// The statements that begin with a reserved word only a statement can
    /// start end the one before them without a separator (probed 2026-09-30
    /// against SQL Server 2025, each following an UPDATE's WHERE).
    /// </summary>
    [TestMethod]
    [DataRow("checkpoint", "select 'after'", "after")]
    [DataRow("goto skip\nselect 'skipped'\nskip:", "select 'after'", "after")]
    [DataRow("writetext t.c @p 'zz'", "select cast(c as varchar(10)) from t", "zz")]
    [DataRow("updatetext t.c @p 0 0 'q'", "select cast(c as varchar(10)) from t", "qb")]
    public void StatementOnlyKeyword_EndsThePriorStatement(string statement, string then, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, c text); insert t values (1, 'a')");
        AreEqual(expected, sim.ExecuteScalar($"""
            declare @p varbinary(16) = (select textptr(c) from t where id = 1)
            update t set c = 'b' where id = 1
            {statement}
            {then}
            """));
    }
}
