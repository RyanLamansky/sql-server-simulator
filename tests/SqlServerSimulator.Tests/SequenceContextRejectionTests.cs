using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Where <c>NEXT VALUE FOR</c> is refused as a <b>nested query or stored
/// expression</b> — Msg 11719, real's own list: a derived table, a common table
/// expression, a subquery, an <c>APPLY</c> body, a view or user-defined-function
/// body. Real settles all of it while parsing, so the batch is rejected and the
/// sequence is left exactly where it stood; the positions that stay legal (a
/// bare projection, a <c>VALUES</c> tuple, a column <c>DEFAULT</c>, a stored
/// procedure's own statements, and a joined <c>UPDATE</c> / <c>DELETE</c>'s FROM
/// clause) are pinned here too.
/// <para>
/// Every case was probed against SQL Server 2025 on 2026-08-05.
/// </para>
/// </summary>
[TestClass]
public sealed class SequenceContextRejectionTests
{
    private static Simulation WithSequence()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table n (id int not null primary key, v int null);
            insert n (id) values (1), (2), (3);
            """);
        sim.ExecuteBatches("create sequence dbo.s as int start with 1 increment by 1");
        return sim;
    }

    /// <summary>Raises Msg 11719 at severity 15 <em>and</em> leaves the sequence unadvanced — the state leak is half of what the refusal prevents.</summary>
    private static void Msg11719(Simulation sim, string sql)
    {
        Contains("NEXT VALUE FOR function is not allowed in check constraints", sim.AssertSqlError(sql, 11719).Message);
        // `last_used_value` is NULL until something is emitted, which is the
        // only reading that distinguishes "never drawn" from "drew the start
        // value" (`current_value` reports 1 either way — see sequences.md).
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.sequences where name = 's' and last_used_value is null"));
    }

    // ---- the nested-query family (Msg 11719) ------------------------------

    /// <summary>A condition's subquery refuses the <c>CREATE</c> of the procedure it is in.</summary>
    [TestMethod]
    [DataRow("if exists (select next value for dbo.s v) print 'x'")]
    [DataRow("while (select next value for dbo.s) = 0 print 'x'")]
    public void AProceduresCondition_IsMsg11719(string body)
        => Msg11719(WithSequence(), $"create procedure p as {body}");

    [TestMethod]
    public void DerivedTable_IsMsg11719()
        => Msg11719(WithSequence(), "select * from (select next value for dbo.s as v) d");

    /// <summary>A derived table over a real FROM source.</summary>
    [TestMethod]
    public void DerivedTableOverASource_IsMsg11719()
        => Msg11719(WithSequence(), "select * from (select id, next value for dbo.s as v from n) d");

    [TestMethod]
    public void CommonTableExpression_IsMsg11719()
        => Msg11719(WithSequence(), "with c as (select next value for dbo.s as v) select * from c");

    /// <summary>A scalar subquery in the select list.</summary>
    [TestMethod]
    public void ScalarSubquery_IsMsg11719()
        => Msg11719(WithSequence(), "select (select next value for dbo.s) as v");

    /// <summary>A subquery in the WHERE, which real reports as the nested case rather than the clause one.</summary>
    [TestMethod]
    public void SubqueryInWhere_IsMsg11719()
        => Msg11719(WithSequence(), "select id from n where id = (select next value for dbo.s)");

    /// <summary>An EXISTS body.</summary>
    [TestMethod]
    public void ExistsSubquery_IsMsg11719()
        => Msg11719(WithSequence(), "select id from n where exists (select next value for dbo.s)");

    /// <summary>An APPLY body.</summary>
    [TestMethod]
    public void ApplyBody_IsMsg11719()
        => Msg11719(WithSequence(), "select t.id, x.v from n t cross apply (select next value for dbo.s as v) x");

    /// <summary>The derived table an INSERT … SELECT reads.</summary>
    [TestMethod]
    public void InsertSelectFromADerivedTable_IsMsg11719()
        => Msg11719(WithSequence(), "insert into n (id) select v from (select next value for dbo.s as v) d");

    /// <summary>A MERGE's USING source.</summary>
    [TestMethod]
    public void MergeUsingADerivedTable_IsMsg11719()
        => Msg11719(
            WithSequence(),
            "merge n as tgt using (select next value for dbo.s as v) src on tgt.id = src.v when matched then update set tgt.id = tgt.id;");

    /// <summary>A SELECT … INTO reading the same derived table.</summary>
    [TestMethod]
    public void SelectIntoFromADerivedTable_IsMsg11719()
        => Msg11719(WithSequence(), "select v into #w from (select next value for dbo.s as v) d");

    /// <summary>The <c>OVER</c> form inside a derived table refuses on the nesting, not the OVER.</summary>
    [TestMethod]
    public void OverFormInsideADerivedTable_IsMsg11719()
        => Msg11719(WithSequence(), "select * from (select next value for dbo.s over (order by id) as v from n) d");

    // ---- module bodies, refused at CREATE ---------------------------------

    /// <summary>A view body, refused at <c>CREATE</c> so no view is left behind.</summary>
    [TestMethod]
    public void ViewBody_IsMsg11719AtCreate()
    {
        var sim = WithSequence();
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteBatches("create view dbo.v as select next value for dbo.s as n"));
        AreEqual(11719, ex.Number);
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.views where name = 'v'"));
    }

    /// <summary>A scalar UDF body.</summary>
    [TestMethod]
    public void ScalarFunctionBody_IsMsg11719AtCreate()
    {
        var sim = WithSequence();
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteBatches("create function dbo.f () returns int as begin return next value for dbo.s; end"));
        AreEqual(11719, ex.Number);
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.objects where name = 'f'"));
    }

    /// <summary>An inline TVF body.</summary>
    [TestMethod]
    public void InlineTvfBody_IsMsg11719AtCreate()
    {
        var sim = WithSequence();
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteBatches("create function dbo.itvf () returns table as return (select next value for dbo.s as n)"));
        AreEqual(11719, ex.Number);
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.objects where name = 'itvf'"));
    }

    /// <summary>A multi-statement TVF body.</summary>
    [TestMethod]
    public void MultiStatementTvfBody_IsMsg11719AtCreate()
    {
        var sim = WithSequence();
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteBatches(
            "create function dbo.mtvf () returns @r table (n int) as begin insert into @r values (next value for dbo.s); return; end"));
        AreEqual(11719, ex.Number);
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.objects where name = 'mtvf'"));
    }

    /// <summary>A procedure body is legal, but a derived table <em>inside</em> one still isn't.</summary>
    [TestMethod]
    public void DerivedTableInsideAProcedureBody_IsMsg11719AtCreate()
    {
        var sim = WithSequence();
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteBatches("create procedure dbo.p as select * from (select next value for dbo.s as v) d"));
        AreEqual(11719, ex.Number);
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.objects where name = 'p'"));
    }

    // ---- what stays legal -------------------------------------------------

    /// <summary>A bare projection.</summary>
    [TestMethod]
    public void BareProjection_Answers()
        => AreEqual(1, WithSequence().ExecuteScalar("select next value for dbo.s"));

    /// <summary>A column DEFAULT.</summary>
    [TestMethod]
    public void ColumnDefault_Answers()
    {
        var sim = WithSequence();
        _ = sim.ExecuteNonQuery("create table d (a int default (next value for dbo.s), b int); insert d (b) values (1);");
        AreEqual(1, sim.ExecuteScalar("select a from d"));
    }

    /// <summary>A stored procedure's own statement, drawing a value per call.</summary>
    [TestMethod]
    public void ProcedureBody_Answers()
    {
        var sim = WithSequence();
        sim.ExecuteBatches("create procedure dbo.p as select next value for dbo.s as n");
        AreEqual(1, sim.ExecuteScalar("exec dbo.p"));
        AreEqual(2, sim.ExecuteScalar("exec dbo.p"));
    }

    /// <summary>
    /// Real exempts a joined <c>UPDATE</c>'s own FROM-clause derived
    /// table, where the identical derived table under a SELECT is refused.
    /// </summary>
    [TestMethod]
    public void JoinedUpdateFromClauseDerivedTable_Answers()
    {
        var sim = WithSequence();
        _ = sim.ExecuteNonQuery("update u set u.v = d.v from n u join (select next value for dbo.s as v) d on 1 = 1");
        AreEqual(1, sim.ExecuteScalar("select cast(last_used_value as int) from sys.sequences where name = 's'"));
        AreEqual(3, sim.ExecuteScalar("select count(*) from n where v = 1"));
    }

    /// <summary>And a joined DELETE's.</summary>
    [TestMethod]
    public void JoinedDeleteFromClauseDerivedTable_Answers()
    {
        var sim = WithSequence();
        _ = sim.ExecuteNonQuery("delete u from n u join (select next value for dbo.s as v) d on u.id = d.v");
        AreEqual(2, sim.ExecuteScalar("select count(*) from n"));
    }

    /// <summary>A CHECK refuses what stands after it in its statement, a DEFAULT of another column, and not what stands before it (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("create table x (b int check (b > 0), d int default (next value for dbo.s1))", 11719)]
    [DataRow("create table x (b int, check (b > 0), d int default (next value for dbo.s1))", 11719)]
    [DataRow("create table x (b int constraint ckb check (b > 0) default (next value for dbo.s1))", 11719)]
    [DataRow("create table x (b int default (next value for dbo.s1) check (b > 0))", 0)]
    [DataRow("create table x (d int default (next value for dbo.s1), b int check (b > 0))", 0)]
    [DataRow("create table x (b int, c as b + 1, d int default (next value for dbo.s1))", 0)]
    [DataRow("alter table h add b int check (b > 0), d int default (next value for dbo.s1)", 11719)]
    [DataRow("alter table h add constraint ck check (a > 0), constraint df default (next value for dbo.s1) for a", 11719)]
    [DataRow("alter table h add d int default (next value for dbo.s1), constraint ck check (a > 0)", 0)]
    public void ACheck_RefusesADefaultAfterIt(string statement, int error)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create sequence s1 start with 1", "create table h (a int)");
        if (error == 0)
            _ = simulation.ExecuteNonQuery($"{statement}; select next value for s1");
        else
            _ = simulation.AssertSqlError(statement, error);
    }
}
