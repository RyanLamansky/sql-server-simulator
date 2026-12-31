using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// CREATE-time binding of module bodies: the body of a procedure, scalar UDF,
/// multi-statement TVF or trigger is bound when the module is created, and a
/// binder error aborts the CREATE. Only missing-object resolution defers.
/// Every case is probe-confirmed against SQL Server 2025 (2026-08-01).
/// </summary>
[TestClass]
public sealed class ModuleBodyBindingTests
{
    /// <summary>
    /// Shared fixture: a table with a legacy-LOB column, a trigger parent, a
    /// table type, a one-parameter scalar UDF and a one-parameter procedure.
    /// </summary>
    private static Simulation WithFixture()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table dbo.bt (id int not null, nm nvarchar(50) null, nt ntext null);
            create table dbo.tg (id int not null, nm nvarchar(20) null)
            """,
            "create type dbo.tt as table (id int not null)",
            "create function dbo.one(@a int) returns int as begin return @a; end",
            "create procedure dbo.callee @a int as select @a");
        return sim;
    }

    private static int ObjectCount(Simulation sim, string name)
        => sim.ExecuteScalar<int>($"select count(*) from sys.objects where name = '{name}'");

    // === What binds: the CREATE fails and the module is not created ===

    [TestMethod]
    [DataRow("select nosuchcol from dbo.bt", 207)]
    [DataRow("select id from dbo.bt a join dbo.bt b on a.id = b.id", 209)]
    [DataRow("select id, nm from dbo.bt group by id", 8120)]
    [DataRow("select id from dbo.bt order by nt", 306)]
    [DataRow("select id from dbo.bt order by 5", 108)]
    [DataRow("select from dbo.bt", 156)]
    [DataRow("select @novar", 137)]
    [DataRow("declare @v int; declare @v int; select @v", 134)]
    [DataRow("break", 135)]
    [DataRow("select cast(1 as bit) + cast(0 as bit)", 402)]
    [DataRow("select dbo.one(1, 2)", 8144)]
    [DataRow("declare @t table (a int); select nosuchcol from @t", 207)]
    public void ProcedureBody_BinderError_FailsCreateAndLeavesNoProcedure(string body, int expectedNumber)
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError($"create procedure dbo.pbind as {body}", expectedNumber);
        AreEqual(0, ObjectCount(sim, "pbind"));
    }

    /// <summary>
    /// The bind reaches a never-taken branch: real binds the whole body, not
    /// just the reachable statements.
    /// </summary>
    [TestMethod]
    [DataRow("if 1 = 0 select nosuchcol from dbo.bt")]
    [DataRow("while 1 = 0 begin select nosuchcol from dbo.bt; end")]
    public void ProcedureBody_DeadBranch_StillBinds(string body)
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError($"create procedure dbo.pbind as {body}", 207);
        AreEqual(0, ObjectCount(sim, "pbind"));
    }

    /// <summary>
    /// A READONLY table-valued parameter the body writes to is real's Msg 10700
    /// at CREATE — the case the over-permissive register named.
    /// </summary>
    [TestMethod]
    public void ProcedureBody_WritesReadOnlyTvp_RaisesMsg10700AtCreate()
    {
        var sim = WithFixture();
        sim.AssertSqlError(
            "create procedure dbo.pbind @rows dbo.tt readonly as insert @rows values (1)",
            10700,
            "The table-valued parameter \"@rows\" is READONLY and cannot be modified.");
        AreEqual(0, ObjectCount(sim, "pbind"));
    }

    [TestMethod]
    public void ScalarFunctionBody_BinderError_FailsCreate()
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError(
            "create function dbo.fbind() returns int as begin return (select nosuchcol from dbo.bt); end", 207);
        AreEqual(0, ObjectCount(sim, "fbind"));
    }

    [TestMethod]
    public void MultiStatementTvfBody_BinderError_FailsCreate()
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError(
            "create function dbo.fbind() returns @r table (a int) as begin insert @r select nosuchcol from dbo.bt; return; end", 207);
        AreEqual(0, ObjectCount(sim, "fbind"));
    }

    [TestMethod]
    [DataRow("select nosuchcol from dbo.tg")]
    [DataRow("select nosuchcol from inserted")]
    [DataRow("select nosuchcol from deleted")]
    public void TriggerBody_BinderError_FailsCreate(string body)
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError($"create trigger dbo.trbind on dbo.tg after insert, update, delete as {body}", 207);
        AreEqual(0, ObjectCount(sim, "trbind"));
    }

    /// <summary>
    /// A DDL trigger's body binds the same way; <c>INSERTED</c> / <c>DELETED</c>
    /// don't exist there but a plain table reference still resolves.
    /// </summary>
    [TestMethod]
    public void DdlTriggerBody_BinderError_FailsCreate()
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError("create trigger trddl on database for create_table as select nosuchcol from dbo.tg", 207);
        AreEqual(0, sim.ExecuteScalar<int>("select count(*) from sys.triggers where name = 'trddl'"));
    }

    // === What defers: missing objects ===

    [TestMethod]
    [DataRow("select * from dbo.missing_xyz")]
    [DataRow("select nocol from dbo.missing_xyz where alsonone = 1")]
    [DataRow("select m.anycol from dbo.missing_xyz m")]
    [DataRow("select nosuchcol from dbo.bt b, dbo.missing_xyz m")]
    [DataRow("select b.nosuchcol, m.x from dbo.bt b join dbo.missing_xyz m on b.id = m.id")]
    [DataRow("select * from dbo.missing_tvf_xyz(1)")]
    [DataRow("select dbo.missing_fn_xyz(1)")]
    [DataRow("exec dbo.missing_proc_xyz")]
    [DataRow("insert into dbo.missing_xyz (a, b) values (1, 2)")]
    [DataRow("drop table dbo.missing_xyz")]
    [DataRow("select * from #no_such_temp")]
    [DataRow("select * from no_such_db_xyz.dbo.t")]
    [DataRow("create table #made (a int); select nosuchcol from #made")]
    [DataRow("create table dbo.made (a int); select nosuchcol from dbo.made")]
    [DataRow("select id into dbo.copied from dbo.bt; select nosuchcol from dbo.copied")]
    [DataRow("exec dbo.callee 1, 2, 3")]
    [DataRow("exec sp_executesql N'select nosuchcol from dbo.bt'")]
    [DataRow("exec('select nosuchcol from dbo.bt')")]
    public void ProcedureBody_MissingObject_Defers(string body)
    {
        var sim = WithFixture();
        sim.ExecuteBatches($"create procedure dbo.pdefer as {body}");
        AreEqual(1, ObjectCount(sim, "pdefer"));
    }

    /// <summary>
    /// A body that names itself has to defer for a recursive module to be
    /// creatable at all — real's deferred resolution is what makes it legal.
    /// </summary>
    [TestMethod]
    public void RecursiveScalarFunction_Creates()
    {
        var sim = WithFixture();
        sim.ExecuteBatches("create function dbo.fact(@n int) returns int as begin if @n <= 1 return 1; return @n * dbo.fact(@n - 1); end");
        AreEqual(120, sim.ExecuteScalar("select dbo.fact(5)"));
    }

    /// <summary>
    /// A parameter stands in as a typed NULL while the body binds, so a write
    /// of one into a NOT NULL column must not report Msg 515 from the CREATE.
    /// </summary>
    [TestMethod]
    public void ProcedureBody_InsertsParameterIntoNotNullColumn_Creates()
    {
        var sim = WithFixture();
        sim.ExecuteBatches("create procedure dbo.pins @id int as insert dbo.bt (id) values (@id)");
        _ = sim.ExecuteNonQuery("exec dbo.pins 7");
        AreEqual(1, sim.ExecuteScalar("select count(*) from dbo.bt where id = 7"));
    }

    /// <summary>
    /// Binding must not call a scalar UDF: the FROM-less-SELECT fast path bakes
    /// projection values during the parse, which would otherwise run the body.
    /// </summary>
    [TestMethod]
    public void ProcedureBody_CallingScalarUdf_DoesNotRunItAtCreate()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.nums (n int, d int); insert dbo.nums values (1, 0)",
            "create function dbo.boom() returns int as begin return (select n / d from dbo.nums); end",
            "create procedure dbo.pcall as select dbo.boom()");
        AreEqual(1, ObjectCount(sim, "pcall"));
        _ = sim.AssertSqlError("exec dbo.pcall", 8134);
    }

    // === Statement granularity and the mixed cases ===

    /// <summary>
    /// A statement naming a missing object defers as a whole — the bad column
    /// beside it isn't reported. A later statement over existing objects still
    /// binds, in either order.
    /// </summary>
    [TestMethod]
    [DataRow("select * from dbo.missing_xyz; select nosuchcol from dbo.bt")]
    [DataRow("select nosuchcol from dbo.bt; select * from dbo.missing_xyz")]
    public void ProcedureBody_MissingObjectInOneStatement_StillBindsTheOther(string body)
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError($"create procedure dbo.pbind as {body}", 207);
        AreEqual(0, ObjectCount(sim, "pbind"));
    }

    /// <summary>
    /// A write to a missing table defers only itself: the bind reads it to its
    /// end and binds the statements after it (probed 2026-10-01 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    public void ProcedureBody_MissingDmlTarget_BindsTheRestOfTheBody()
    {
        var sim = WithFixture();
        sim.AssertSqlError("create procedure dbo.pdefer as insert into dbo.missing_xyz values (1); select nosuchcol from dbo.bt", 207, "Invalid column name 'nosuchcol'.");
        AreEqual(0, ObjectCount(sim, "pdefer"));
    }

    /// <summary>
    /// A bare (no BEGIN / END) IF whose branch names a missing DML target keeps
    /// its ELSE — the shape that used to lose the ELSE to the recovery scan.
    /// </summary>
    [TestMethod]
    public void ProcedureBody_BareIfElseOverMissingTarget_Creates()
    {
        var sim = WithFixture();
        sim.ExecuteBatches("""
            create procedure dbo.pdefer @x int as
            if @x = 1
                insert into dbo.missing_xyz values (1)
            else
                select 'else-ran' as v
            """);
        AreEqual(1, ObjectCount(sim, "pdefer"));
        AreEqual("else-ran", sim.ExecuteScalar("exec dbo.pdefer 0"));
    }

    // === Replacement: the previous body survives a failed bind ===

    [TestMethod]
    [DataRow("alter")]
    [DataRow("create or alter")]
    public void FailedRebind_LeavesThePreviousBodyStanding(string verb)
    {
        var sim = WithFixture();
        sim.ExecuteBatches("create procedure dbo.psurvive as select 'original' as v");
        _ = sim.AssertSqlError($"{verb} procedure dbo.psurvive as select nosuchcol from dbo.bt", 207);
        AreEqual("original", sim.ExecuteScalar("exec dbo.psurvive"));
    }

    /// <summary>
    /// The body error beats the name-collision gates: probe-confirmed that real
    /// reports it rather than Msg 2714 for a plain CREATE over a taken name, or
    /// Msg 208 for a bare ALTER of a name nothing holds.
    /// </summary>
    [TestMethod]
    public void BinderError_PrecedesTheNameCollisionGates()
    {
        var sim = WithFixture();
        sim.ExecuteBatches("create procedure dbo.ptaken as select 1 as v");
        _ = sim.AssertSqlError("create procedure dbo.ptaken as select nosuchcol from dbo.bt", 207);
        _ = sim.AssertSqlError("alter procedure dbo.pabsent as select nosuchcol from dbo.bt", 207);
    }

    // === Error shape ===

    /// <summary>
    /// A bind error carries the body's CREATE-relative line and the module's
    /// <em>unqualified</em> name — the opposite of the schema-qualified
    /// attribution an invocation-time procedure-body error carries.
    /// </summary>
    [TestMethod]
    public void BindError_ReportsCreateRelativeLineAndUnqualifiedName()
    {
        var sim = WithFixture();
        var ex = sim.AssertSqlError("""
            create procedure dbo.pshape
            as
            begin
                select 1;
                select nosuchcol from dbo.bt;
            end
            """, 207);
        AreEqual(5, ex.LineNumber);
        AreEqual("pshape", ex.Procedure);
        AreEqual(16, ex.Class);
        AreEqual(1, ex.State);
    }

    // === Every binder error, not just the first ===

    /// <summary>
    /// Real reports every binder error the body contains, in source order, and
    /// a client sees them as one exception carrying an entry each — probed
    /// through SqlClient, whose <c>SqlException.Errors</c> holds both Msg 207s
    /// with their own lines and the module name on each.
    /// </summary>
    [TestMethod]
    public void ProcedureBody_TwoBinderErrors_ReportsBoth()
    {
        var sim = WithFixture();
        var ex = sim.AssertSqlError("""
            create procedure dbo.pboth
            as
            begin
                select nosuchone from dbo.bt;
                select nosuchtwo from dbo.bt;
            end
            """, 207);
        AreEqual(2, ex.Errors.Count);
        AreEqual("Invalid column name 'nosuchone'.", ex.Errors[0].Message);
        AreEqual(4, ex.Errors[0].LineNumber);
        AreEqual("Invalid column name 'nosuchtwo'.", ex.Errors[1].Message);
        AreEqual(5, ex.Errors[1].LineNumber);
        AreEqual("pboth", ex.Errors[1].Procedure);
        AreEqual(0, ObjectCount(sim, "pboth"));
    }

    /// <summary>The run isn't capped at two, and it keeps source order.</summary>
    [TestMethod]
    public void ProcedureBody_ThreeBinderErrors_ReportsAllInSourceOrder()
    {
        var sim = WithFixture();
        var ex = sim.AssertSqlError("""
            create procedure dbo.pthree as
            select nosuchone from dbo.bt;
            select nosuchtwo from dbo.bt;
            select nosuchthree from dbo.bt;
            """, 207);
        AreEqual(3, ex.Errors.Count);
        CollectionAssert.AreEqual(
            new[] { 2, 3, 4 },
            ex.Errors.Select(e => e.LineNumber).ToArray());
    }

    /// <summary>
    /// A <c>TRY</c> / <c>CATCH</c> in the body shields neither: binding happens
    /// before any of it would run, so real reports the errors from both blocks.
    /// </summary>
    [TestMethod]
    public void ProcedureBody_BinderErrorsInsideTryCatch_AreStillReported()
    {
        var sim = WithFixture();
        var ex = sim.AssertSqlError("""
            create procedure dbo.ptry as
            begin try
                select nosuchone from dbo.bt;
            end try
            begin catch
                select nosuchtwo from dbo.bt;
            end catch
            """, 207);
        AreEqual(2, ex.Errors.Count);
        AreEqual(0, ObjectCount(sim, "ptry"));
    }

    /// <summary>
    /// The other module kinds report their whole run the same way, and an
    /// <c>ALTER</c> reports it while leaving the previous body standing.
    /// </summary>
    [TestMethod]
    [DataRow("create function dbo.mbind() returns @r table (a int) as begin insert @r select nosuchone from dbo.bt; insert @r select nosuchtwo from dbo.bt; return; end")]
    [DataRow("create trigger dbo.mbind on dbo.tg after insert as begin select nosuchone from dbo.tg; select nosuchtwo from dbo.tg; end")]
    public void OtherModuleKinds_ReportEveryBinderError(string create)
    {
        var sim = WithFixture();
        var ex = sim.AssertSqlError(create, 207);
        AreEqual(2, ex.Errors.Count);
        AreEqual(0, ObjectCount(sim, "mbind"));
    }

    [TestMethod]
    [DataRow("alter")]
    [DataRow("create or alter")]
    public void FailedRebind_ReportsEveryBinderError(string verb)
    {
        var sim = WithFixture();
        sim.ExecuteBatches("create procedure dbo.psurvive as select 'original' as v");
        var ex = sim.AssertSqlError(
            $"{verb} procedure dbo.psurvive as select nosuchone from dbo.bt; select nosuchtwo from dbo.bt", 207);
        AreEqual(2, ex.Errors.Count);
        AreEqual("original", sim.ExecuteScalar("exec dbo.psurvive"));
    }

    /// <summary>
    /// The binder errors on both sides of a deferred write are reported
    /// together (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void BinderErrorsAroundADeferral_AreAllReported()
    {
        var sim = WithFixture();
        var ex = sim.AssertSqlError(
            "create procedure dbo.pdefer as select nosuchone from dbo.bt; insert into dbo.missing_xyz values (1); select nosuchtwo from dbo.bt", 207);
        AreEqual(2, ex.Errors.Count);
        AreEqual("Invalid column name 'nosuchone'.", ex.Errors[0].Message);
        AreEqual("Invalid column name 'nosuchtwo'.", ex.Errors[1].Message);
    }

    /// <summary>
    /// Real's parse phase preempts its binder's whole report: a severity-15
    /// error anywhere in the body is the only thing reported, even with a bad
    /// column on an earlier line (probe-confirmed for Msg 137 and Msg 195).
    /// </summary>
    [TestMethod]
    [DataRow("set @novar = 1", 137)]
    [DataRow("select nosuchfn(1)", 195)]
    public void ParsePhaseErrorAfterABinderError_ReportsOnlyItself(string body, int expectedNumber)
    {
        var sim = WithFixture();
        var ex = sim.AssertSqlError($"create procedure dbo.pparse as select nosuchone from dbo.bt; {body}", expectedNumber);
        AreEqual(1, ex.Errors.Count);
        AreEqual(0, ObjectCount(sim, "pparse"));
    }

    /// <summary>
    /// The error is an ordinary catchable one, so a CREATE issued through
    /// dynamic SQL inside TRY / CATCH lands in the CATCH with the module name
    /// on <c>ERROR_PROCEDURE()</c>.
    /// </summary>
    [TestMethod]
    public void BindError_IsCatchable()
    {
        var sim = WithFixture();
        using var connection = sim.CreateOpenConnection();
        using var command = connection.CreateCommand("""
            begin try
                exec('create procedure dbo.pcaught as select nosuchcol from dbo.bt');
            end try
            begin catch
                select error_number() as n, error_procedure() as p, error_line() as l;
            end catch
            """);
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(207, reader.GetInt32(0));
        AreEqual("pcaught", reader.GetString(1));
        AreEqual(1, reader.GetInt32(2));
    }

    // === Deferred errors still surface at invocation, unchanged ===

    [TestMethod]
    public void DeferredMissingObject_StillRaisesAtInvocationWithTheSameShape()
    {
        var sim = WithFixture();
        sim.ExecuteBatches("""
            create procedure dbo.pdefer as
            select 1;
            select * from dbo.missing_xyz;
            """);
        var ex = sim.AssertSqlError("exec dbo.pdefer", 208);
        AreEqual(3, ex.LineNumber);
        AreEqual("dbo.pdefer", ex.Procedure);
    }

    /// <summary>
    /// A deferred body works once the object it named exists — the whole point
    /// of deferring rather than rejecting.
    /// </summary>
    [TestMethod]
    public void DeferredBody_RunsOnceTheObjectExists()
    {
        var sim = WithFixture();
        sim.ExecuteBatches(
            "create procedure dbo.plater as select count(*) from dbo.made_later",
            "create table dbo.made_later (id int)",
            "insert dbo.made_later values (1), (2)");
        AreEqual(2, sim.ExecuteScalar("exec dbo.plater"));
    }

    /// <summary>
    /// An unmodeled feature in a body is a simulator gap rather than real's
    /// binder speaking, so it must not refuse a module real accepts — the
    /// <c>NotSupportedException</c> keeps surfacing at invocation.
    /// </summary>
    [TestMethod]
    public void UnmodeledFeatureInBody_DoesNotBlockTheCreate()
    {
        var sim = WithFixture();
        // DBCC PAGE is the unmodeled shape here; it binds cleanly and only the
        // execution finds the gap.
        sim.ExecuteBatches("create procedure dbo.punmodeled as dbcc page (0, 1, 0, 0) with tableresults");
        AreEqual(1, ObjectCount(sim, "punmodeled"));
        _ = Throws<NotSupportedException>(() => sim.ExecuteNonQuery("exec dbo.punmodeled"));
    }

    /// <summary>
    /// Binding is a parse, not an execution: nothing the body would write, and
    /// no identity or sequence value it would burn, moves.
    /// </summary>
    [TestMethod]
    public void Binding_DoesNotMutateAnything()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.ids (id int identity(1, 1) primary key, v int not null)",
            "create sequence dbo.seq as int start with 1 increment by 1",
            "create procedure dbo.pwrite as insert dbo.ids (v) values (next value for dbo.seq)");
        _ = sim.ExecuteNonQuery("exec dbo.pwrite");
        AreEqual(1, sim.ExecuteScalar("select id from dbo.ids"));
        AreEqual(1, sim.ExecuteScalar("select v from dbo.ids"));
    }

    /// <summary>
    /// The bind resolves a DML statement's target and columns without walking
    /// the rows, so a per-row runtime failure over the table's current contents
    /// can't refuse the CREATE.
    /// </summary>
    [TestMethod]
    [DataRow("delete dbo.zero where id / d = 1")]
    [DataRow("update dbo.zero set id = id / d")]
    [DataRow("merge dbo.zero as tgt using (select 1 as id) as src on tgt.id = src.id / 0 when matched then update set d = 1;")]
    public void DmlBodyOverRowsThatWouldFail_StillCreates(string body)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.zero (id int not null, d int not null); insert dbo.zero values (1, 0)",
            $"create procedure dbo.pdml as {body}");
        AreEqual(1, ObjectCount(sim, "pdml"));
        _ = sim.AssertSqlError("exec dbo.pdml", 8134);
    }

    /// <summary>
    /// The column references a DML statement resolves at parse — an UPDATE's
    /// SET target, an INSERT's column list, an INSERT…SELECT's projection —
    /// bind, so the walk-free bind isn't a bind-free one.
    /// </summary>
    [TestMethod]
    [DataRow("update dbo.bt set nosuchcol = 1")]
    [DataRow("insert dbo.bt (nosuchcol) values (1)")]
    [DataRow("insert dbo.bt (id) select nosuchcol from dbo.bt")]
    public void DmlBodyWithBadColumn_FailsCreate(string body)
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError($"create procedure dbo.pbind as {body}", 207);
        AreEqual(0, ObjectCount(sim, "pbind"));
    }

    /// <summary>
    /// The clauses whose column references used to resolve only per row —
    /// WHERE / HAVING / a MERGE's ON / the value side of a SET — bind through
    /// the static type path, so real's Msg 207 at CREATE arrives. The
    /// legacy-LOB argument gate rides the same walk (Msg 8116).
    /// </summary>
    [TestMethod]
    [DataRow("select id from dbo.bt where nosuchcol = 1", 207)]
    [DataRow("update dbo.bt set id = 1 where nosuchcol = 1", 207)]
    [DataRow("update dbo.bt set id = nosuchcol", 207)]
    [DataRow("delete dbo.bt where nosuchcol = 1", 207)]
    [DataRow("merge dbo.bt as tgt using (select 1 as id) as src on tgt.nosuchcol = src.id when matched then update set id = 1;", 207)]
    [DataRow("select len(nt) from dbo.bt", 8116)]
    [DataRow("select id from dbo.bt where len(nt) > 1", 8116)]
    public void PredicateAndSetValueReference_BindsAtCreate(string body, int expectedNumber)
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError($"create procedure dbo.pbind as {body}", expectedNumber);
        AreEqual(0, ObjectCount(sim, "pbind"));
    }

    /// <summary>
    /// An aggregate whose only column reference resolves in no scope at all is
    /// a bad column reference, not an aggregate over an enclosing query — real
    /// reports Msg 207 at CREATE, and the outer scope chain is what tells the
    /// two apart.
    /// </summary>
    [TestMethod]
    [DataRow("create procedure dbo.presidual as select id from dbo.bt group by id having max(nosuchcol) = 1")]
    [DataRow("create view dbo.presidual as select id from dbo.bt group by id having max(nosuchcol) = 1")]
    [DataRow("create function dbo.presidual() returns int as begin declare @v int; select @v = 1 from dbo.bt group by id having max(nosuchcol) = 1; return @v; end")]
    public void HavingAggregateOverUnknownColumn_FailsCreateWithMsg207(string create)
    {
        var sim = WithFixture();
        var ex = sim.AssertSqlError(create, 207);
        AreEqual("Invalid column name 'nosuchcol'.", ex.Message);
        AreEqual(1, ex.State);
        AreEqual(0, ObjectCount(sim, "presidual"));
    }

    /// <summary>
    /// The same shape outside a module: the statement is a compile error there
    /// too, rather than the unmodeled-feature refusal it used to raise.
    /// </summary>
    [TestMethod]
    public void HavingAggregateOverUnknownColumn_IsMsg207InAPlainStatement()
    {
        var sim = WithFixture();
        _ = sim.AssertSqlError("select id from dbo.bt group by id having max(nosuchcol) = 1", 207);
    }

    /// <summary>
    /// The genuinely-outer shape stays creatable — real binds the aggregate to
    /// the enclosing query and accepts the <c>CREATE</c>, so the
    /// resolves-nowhere rule above must not catch it. Running it then reports
    /// Msg 512 on both, because the aggregate collapses the outer query while
    /// the subquery still yields a row per row of its own source.
    /// </summary>
    [TestMethod]
    public void AggregateOverEnclosingQuery_StillCreatesAndMatchesRealAtRuntime()
    {
        var sim = WithFixture();
        sim.ExecuteBatches(
            "create table dbo.bu (b int)",
            "insert dbo.bt (id) values (5), (7)",
            "insert dbo.bu values (1), (2)",
            "create view dbo.vouter as select (select max(t.id) from dbo.bu) as m from dbo.bt t");
        AreEqual(1, ObjectCount(sim, "vouter"));
        _ = sim.AssertSqlError("select * from dbo.vouter", 512);
    }

    /// <summary>
    /// A missing FROM object defers the whole statement's binding, so an
    /// aggregate over a column that could only belong to it isn't a Msg 207.
    /// </summary>
    [TestMethod]
    public void HavingAggregateOverMissingTablesColumn_Defers()
    {
        var sim = WithFixture();
        sim.ExecuteBatches("create procedure dbo.pdefer as select x from dbo.missing_xyz group by x having max(nosuchcol) = 1");
        AreEqual(1, ObjectCount(sim, "pdefer"));
    }

    /// <summary>
    /// Binding a view or function definition, a missing schema-qualified object
    /// is reported at line 12 whatever the layout, and an unqualified one at
    /// its own line, counted from the batch (probed 2026-09-26 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create view v as select * from dbo.nope", 12)]
    [DataRow("create view v\nas\nselect *\nfrom nope", 4)]
    [DataRow("\n\ncreate view v as select * from nope", 3)]
    [DataRow("create view v with schemabinding as select a from dbo.nope", 12)]
    [DataRow("create function f() returns table as return select * from dbo.nope", 12)]
    [DataRow("create function f()\nreturns table\nas\nreturn\nselect *\nfrom nope", 6)]
    [DataRow("create function f() returns int with schemabinding as begin\nreturn (select count(*)\nfrom dbo.nope) end", 12)]
    public void AModuleDefinitionsMissingObject_ReportsRealsLine(string statement, int line)
        => AreEqual(line, new Simulation().AssertSqlError(statement, 208).Errors[0].LineNumber);

    /// <summary>
    /// A name no variable or table answers to, where a statement reads no
    /// table, is refused as the batch compiles, in a branch never taken and as
    /// a module is created too (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1; declare @a int; set @a = foo", 207)]
    [DataRow("if 1 = 0 begin declare @a int; set @a += foo + 1 end", 207)]
    [DataRow("if 1 = 0 begin declare @a int; set @a = x.y end", 4104)]
    [DataRow("if 1 = 0 begin declare @a int = isnull(foo, 1) end", 207)]
    [DataRow("create procedure p as return foo", 207)]
    [DataRow("create procedure p as declare @a int; set @a = foo", 207)]
    [DataRow("if 1 = 0 exec @r = sp_who", 137)]
    public void AValueNamingNothing_IsRefusedCompiling(string sql, int number)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand(sql);
        AreEqual(number, Throws<SimulatedSqlException>(command.ExecuteReader).Number);
    }

    /// <summary>
    /// A body's statements are wanted by triggers, functions and blocks, not by
    /// procedures and <c>CATCH</c>, though separators alone are no
    /// <c>CATCH</c>'s body (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create trigger tr on t for insert as", 102)]
    [DataRow("create trigger tr on t for insert as ;", 102)]
    [DataRow("create function f() returns int as begin end", 102)]
    [DataRow("create function f() returns @r table (a int) as begin ; end", 102)]
    [DataRow("create procedure p () as select 1", 102)]
    [DataRow("create function f() returns int as begin ;", 102)]
    [DataRow("create function f() returns @r table (a int) as begin", 102)]
    [DataRow("begin ;", 102)]
    [DataRow("begin try select 1 end try begin catch ;", 102)]
    [DataRow("begin try select 1 end try begin catch ; end catch", 102)]
    [DataRow("drop schema if exists dbo.s", 102)]
    [DataRow("create procedure p as", 0)]
    [DataRow("create procedure p as ;", 0)]
    [DataRow("begin try select 1 end try begin catch end catch", 0)]
    [DataRow("begin try select 1 end try begin catch ; select 2 end catch", 0)]
    public void EmptyBodies(string sql, int number)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int)");
        if (number == 0)
            _ = simulation.ExecuteNonQuery(sql);
        else
            _ = simulation.AssertSqlError(sql, number);
    }

    /// <summary>A function may read a table yet to be made, whatever it returns (probed 2026-12-31 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("uniqueidentifier", "newid()", 36)]
    [DataRow("varbinary(9)", "0x0102", 2)]
    [DataRow("date", "getdate()", 10)]
    public void AFunctionsReturn_OverAMissingTable(string type, string value, int length)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand($"create function f() returns {type} as begin return (select n from dbo.v) end").ExecuteNonQuery();
        _ = connection.CreateCommand($"create view v as select {value} n").ExecuteNonQuery();
        AreEqual(length, connection.CreateCommand("select len(dbo.f())").ExecuteScalar());
    }

    /// <summary>
    /// Without a semicolon before it, <c>THROW</c> behind an <c>EXEC</c> is an
    /// argument, and the error it was to raise again is lost (probed
    /// 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ThrowBehindAnExec_IsItsArgument()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create procedure p @x varchar(20) = 'none' as select @x");
        AreEqual("throw", simulation.ExecuteScalar("begin try declare @a int = 1/0 end try begin catch exec p throw end catch"));
        _ = simulation.AssertSqlError("begin try declare @a int = 1/0 end try begin catch exec p; throw end catch", 8134);
        _ = simulation.AssertSqlError("exec p 1 throw", 102);
    }
}
