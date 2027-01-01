using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A batch compiles before any of it runs, so an error real raises while
/// compiling is the batch's whole response and nothing in the batch runs,
/// while a statement naming an object that doesn't exist yet defers to when it
/// runs. Every shape here was probed through SqlClient 7 against SQL Server
/// 2025 (2026-09-24).
/// </summary>
[TestClass]
public sealed class BatchCompilationTests
{
    private static (Simulation Simulation, SimulatedDbConnection Connection) Open(string setup = "create table t (a int)")
    {
        var simulation = new Simulation();
        var connection = simulation.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = setup;
        _ = command.ExecuteNonQuery();
        return (simulation, connection);
    }

    /// <summary>
    /// The batch's informational messages, which a failed
    /// <c>ExecuteNonQuery</c> carries after its errors.
    /// </summary>
    private static string[] Messages(SimulatedSqlException ex) =>
        [.. ex.Errors.Where(e => e.Class == 0).Select(e => e.Message)];

    private static SimulatedSqlException Fails(SimulatedDbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Throws<SimulatedSqlException>(() => command.ExecuteNonQuery());
    }

    private static object? Scalar(SimulatedDbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    [TestMethod]
    [DataRow("print 'first'; select nosuch from t", 207)]
    [DataRow("print 'first'; select top 0 1; select top (1.5) 1", 1060)]
    [DataRow("print 'first'; select a from t order by 5", 108)]
    [DataRow("print 'first'; insert t values (1, 2)", 213)]
    [DataRow("print 'first'; select @nope", 137)]
    [DataRow("print 'first'; declare @x int; declare @x int", 134)]
    [DataRow("print 'first'; select 1; create view v as select 1 a", 111)]
    [DataRow("print 'first'; if 1 = 0 select nosuch from t", 207)]
    [DataRow("print 'first'; while 1 = 0 begin select nosuch from t end", 207)]
    public void CompileError_RunsNothing(string sql, int number)
    {
        var (_, connection) = Open();
        var ex = Fails(connection, sql);
        AreEqual(number, ex.Number);
        IsEmpty(Messages(ex));
    }

    [TestMethod]
    public void CompileError_CreatesNothing()
    {
        var (_, connection) = Open();
        AreEqual(111, Fails(connection, "select 1; create view v as select 1 a").Number);
        AreEqual(0, Scalar(connection, "select count(*) from sys.views"));
    }

    /// <summary>
    /// Every statement's binder error is reported, in order, where the parse
    /// phase fails first on an undeclared variable, which it reports alone.
    /// </summary>
    [TestMethod]
    public void BinderErrorsAreGathered_ParsePhaseErrorsPreempt()
    {
        var (_, connection) = Open();
        CollectionAssert.AreEqual(
            new[] { "Invalid column name 'nosuch1'.", "Invalid column name 'nosuch2'." },
            Fails(connection, "select nosuch1 from t; select nosuch2 from t").Errors.Select(e => e.Message).ToArray());
        var preempted = Fails(connection, "select nosuch1 from t; insert t values (1, 2); select @nope");
        HasCount(1, preempted.Errors);
        AreEqual(137, preempted.Number);
    }

    /// <summary>
    /// A column the batch adds doesn't exist when the batch compiles, so a
    /// statement reading it fails the batch and the column is never added.
    /// </summary>
    [TestMethod]
    public void ColumnAddedInTheSameBatch_FailsTheBatch()
    {
        var (_, connection) = Open();
        AreEqual(207, Fails(connection, "alter table t add b int; select b from t").Number);
        AreEqual(1, Scalar(connection, "select count(*) from sys.columns where object_id = object_id('t')"));
    }

    [TestMethod]
    [DataRow("drop table t; create table t (b int); select b from t")]
    [DataRow("drop table #t; create table #t (b int); select b from #t")]
    public void TableRecreatedInTheSameBatch_BindsTheOldDefinition(string sql)
    {
        var (_, connection) = Open("create table t (a int); create table #t (a int)");
        AreEqual(207, Fails(connection, sql).Number);
        AreEqual(1, Scalar(connection, "select count(*) from sys.columns where object_id = object_id('t') and name = 'a'"));
    }

    /// <summary>
    /// The statements after a <c>USE</c> compile in the database it names,
    /// before any of the batch runs (probed 2026-09-28 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    public void UsedDatabase_IsWhereTheRestCompiles()
    {
        var (_, connection) = Open("create table t (a int); create database other");
        _ = Scalar(connection, "use other; create table t (b int); use simulated");
        var ex = Fails(connection, "print 'first'; use other; select a from t");
        AreEqual(207, ex.Number);
        IsEmpty(Messages(ex));
        AreEqual("simulated", Scalar(connection, "select db_name()"));
        AreEqual("other", Scalar(connection, "use other; select db_name() from t right join (values (1)) v (x) on b = x"));
    }

    /// <summary>
    /// A statement naming a table the batch creates compiles when it runs, so
    /// the statements before it have run by the time its error surfaces.
    /// </summary>
    [TestMethod]
    public void TableCreatedInTheBatch_DefersItsStatements()
    {
        var (_, connection) = Open();
        var ex = Fails(connection, "print 'first'; create table t2 (a int); select nosuch from t2");
        AreEqual(207, ex.Number);
        CollectionAssert.AreEqual(new[] { "first" }, Messages(ex));
        AreEqual(1, Scalar(connection, "select count(*) from sys.tables where name = 't2'"));
    }

    /// <summary>
    /// An <c>INSERT … SELECT *</c> over a table the batch creates counts its
    /// select list against the insert list only once it runs, when <c>*</c>
    /// expands to the table's real columns (probed 2026-10-09 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1 as a, 2 as b into #t; insert into dbo.c (a, b) select * from #t")]
    [DataRow("select 1 as a, 2 as b into #t; insert into dbo.c (a, b) select t.* from #t t")]
    [DataRow("create table #t (a int, b int); insert #t values (1, 2); insert into dbo.c (a, b) select * from #t")]
    public void InsertSelectStar_OverATableTheBatchCreates_CountsWhenItRuns(string batch)
    {
        var (_, connection) = Open();
        _ = Scalar(connection, "create table dbo.c (a int, b int)");
        _ = Scalar(connection, batch);
        AreEqual(1, Scalar(connection, "select count(*) from dbo.c where a = 1 and b = 2"));
    }

    /// <summary>
    /// A count that's wrong once <c>*</c> expands is real's Msg 120 / 121 as
    /// the statement runs, the statements before it having run and the batch
    /// ending uncaught; over a table that already exists it refuses the
    /// batch while it compiles (probed 2026-10-09 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1 as a into #t", 120)]
    [DataRow("select 1 as a, 2 as b, 3 as x into #t", 121)]
    public void InsertSelectStar_OverATableTheBatchCreates_WrongCountRaisesAsItRuns(string create, int number)
    {
        var (_, connection) = Open();
        _ = Scalar(connection, "create table dbo.c (a int, b int)");
        var ex = Fails(connection, $"print 'first'; begin try {create}; insert into dbo.c (a, b) select * from #t; end try begin catch print 'caught' end catch; print 'after'");
        AreEqual(number, ex.Number);
        CollectionAssert.AreEqual(new[] { "first" }, Messages(ex));

        var compiled = Fails(connection, "print 'first'; insert into dbo.c (a, b) select a from dbo.c");
        AreEqual(120, compiled.Number);
        IsEmpty(Messages(compiled));
    }

    [TestMethod]
    public void CompileError_IsNotCaught()
    {
        var (_, connection) = Open();
        var ex = Fails(connection, "begin try select nosuch from t end try begin catch print 'caught' end catch; print 'after'");
        AreEqual(207, ex.Number);
        IsEmpty(Messages(ex));
    }

    [TestMethod]
    public void CompileError_SetsAtAtError()
    {
        var (_, connection) = Open();
        _ = Fails(connection, "select nosuch from t");
        AreEqual(207, Scalar(connection, "select @@error"));
    }

    /// <summary>
    /// Dynamic SQL is a batch of its own: an error compiling it, or a missing
    /// object ending it, is the <c>EXEC</c>'s error, and the caller goes on.
    /// So does a procedure whose statement names a missing object.
    /// </summary>
    [TestMethod]
    [DataRow("exec ('print ''inner''; select nosuch from t')", 207)]
    [DataRow("exec sp_executesql N'select nosuch from t'", 207)]
    [DataRow("exec ('select * from nope')", 208)]
    [DataRow("exec p", 208)]
    public void CalledBatchError_LetsTheCallerContinue(string exec, int number)
    {
        var (simulation, connection) = Open();
        simulation.ExecuteBatches("create proc p as select * from nope");
        var ex = Fails(connection, $"print 'first'; {exec}; print 'after'");
        AreEqual(number, ex.Number);
        CollectionAssert.AreEqual(new[] { "first", "after" }, Messages(ex));
    }

    /// <summary>
    /// A dynamic batch's compile is remembered under its text, the database,
    /// the default schema, how it was called and its parameter definitions,
    /// and goes stale with the schema, so a call differing in any of them
    /// compiles again and its binder error still stops the dynamic batch
    /// before its first statement.
    /// </summary>
    [TestMethod]
    public void RepeatedDynamicBatch_CompilesAgainWhereItsInputsChange()
    {
        var (simulation, connection) = Open();
        simulation.ExecuteBatches(
            "create schema s",
            "create table s.t (z int)",
            "create database d2",
            "create user su without login with default_schema = s; grant select, execute to su",
            "use d2; exec ('create table t (z int)')");
        const string exec = "exec ('print ''ran''; select a from t')";
        const string executeSql = "exec sp_executesql N'print ''ran''; select @n + 1', N'@n {0}', @n = {1}";

        // The error the call ends with, and whether the dynamic batch ran.
        (int Number, bool Ran) Run(string sql)
        {
            try
            {
                _ = Scalar(connection, $"{sql}; print 'after'");
                return (0, true);
            }
            catch (SimulatedSqlException error)
            {
                var messages = Messages(error);
                AreEqual("after", messages[^1]);
                return (error.Number, messages.Contains("ran"));
            }
        }

        for (var run = 0; run < 2; run++)
        {
            AreEqual((0, true), Run(exec));
            AreEqual((0, true), Run(string.Format(CultureInfo.InvariantCulture, executeSql, "int", "1")));
        }
        AreEqual((207, false), Run("use d2; " + exec + "; use simulated"));
        AreEqual((207, false), Run("execute as user = 'su'; " + exec + "; revert"));
        AreEqual((206, false), Run(string.Format(CultureInfo.InvariantCulture, executeSql, "xml", "'<x/>'")));
        AreEqual((0, true), Run(exec));
        simulation.ExecuteBatches("drop table t; create table t (b int)");
        AreEqual((207, false), Run(exec));
    }

    [TestMethod]
    public void CalledBatchError_IsCaughtByTheCaller()
        => AreEqual(207, new Simulation().ExecuteScalar(
            "begin try exec ('select nosuch from sys.objects') end try begin catch select error_number() end catch"));

    /// <summary>
    /// A missing data type is reported and the variable declared anyway, so a
    /// later scalar reference binds, while a table use of it is Msg 1087.
    /// </summary>
    [TestMethod]
    public void MissingDeclaredType_DeclaresTheVariableAnyway()
    {
        var (_, connection) = Open();
        var scalar = Fails(connection, "create type dbo.Probe from int; declare @v dbo.Probe; set @v = 42; select @v");
        CollectionAssert.AreEqual(new[] { 2715, 2724 }, scalar.Errors.Select(e => e.Number).ToArray());
        var table = Fails(connection, "create type dbo.t1 as table (id int); declare @t t1; insert @t values (5); select id from @t");
        CollectionAssert.AreEqual(new[] { 2715, 1087, 1087, 2724 }, table.Errors.Select(e => e.Number).ToArray());
    }

    /// <summary>A parameter of a table type that doesn't exist is that, whatever its body reads of it (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("create procedure p @x dbo.nott readonly as select 1", "2715 2724")]
    [DataRow("create procedure p @x dbo.nott readonly, @y int as select * from @x", "2715 1087 2724")]
    [DataRow("create function f (@x dbo.nott readonly) returns int as begin return (select count(*) from @x) end", "2715 1087 2724")]
    public void MissingParameterTableType_IsReportedFirst(string sql, string numbers)
    {
        var (_, connection) = Open();
        AreEqual(numbers, string.Join(' ', Fails(connection, sql).Errors.Select(static error => error.Number)));
    }

    [TestMethod]
    public void ClusteredIndexOnAMissingColumn_IsMsg1911AheadOfMsg1902()
        => _ = new Simulation().AssertSqlError("create table k (a int primary key); create unique clustered index ix on k (nope)", 1911);

    /// <summary>
    /// The compile doesn't run anything, so session state the batch sets
    /// before a statement that depends on it is in place when that statement
    /// runs.
    /// </summary>
    [TestMethod]
    public void SessionStateSetInTheBatch_AppliesWhenItsStatementRuns()
    {
        var (_, connection) = Open("create table i (id int identity, v int); create sequence s");
        AreEqual(5, Scalar(connection, "set identity_insert i on; insert i (id, v) values (5, 1); set identity_insert i off; select id from i"));
        AreEqual(10L, Scalar(connection, "alter sequence s restart with 10; select next value for s"));
    }

    [TestMethod]
    public void UnterminatedMergeAtTheEndOfTheBatch_RaisesMsg10713()
    {
        var (_, connection) = Open("create table m (a int primary key)");
        AreEqual(10713, Fails(connection, "merge m as d using (select 1 as a) s on d.a = s.a when not matched then insert (a) values (s.a)").Number);
    }

    /// <summary>
    /// A batch that compiled is remembered under its text, and once the schema
    /// changes each statement binds again as it runs, those before the one that
    /// no longer can having run (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void RepeatedBatch_BindsEachStatementAgainAfterSchemaChange()
    {
        var (_, connection) = Open();
        const string Batch = "print 'first'; select a from t";
        using (var command = connection.CreateCommand())
        {
            command.CommandText = Batch;
            _ = command.ExecuteNonQuery();
        }
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "exec sp_rename 't.a', 'b', 'column'";
            _ = command.ExecuteNonQuery();
        }
        var ex = Fails(connection, Batch);
        AreEqual(207, ex.Number);
        AreEqual("first", string.Join(',', Messages(ex)));
        // Text not run before compiles whole.
        ex = Fails(connection, Batch + " ");
        AreEqual(207, ex.Number);
        IsEmpty(Messages(ex));
    }

    /// <summary>
    /// A module or a repeated batch whose table changed since it compiled
    /// raises nothing for a statement it doesn't reach, and the missing
    /// column's error where it does, what ran before it standing; compiled
    /// afresh it's refused whole (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec p 0", "exec p 2", "exec p 0 with recompile")]
    [DataRow("exec sp_executesql N'insert n values (1); if @a = 2 select e from u; insert n values (2)', N'@a int', 0", "exec sp_executesql N'insert n values (1); if @a = 2 select e from u; insert n values (2)', N'@a int', 2", "exec sp_executesql N'insert n values (1); if @a = 2 select e from u; insert n values (2);', N'@a int', 0")]
    [DataRow("declare @a int = 0; insert n values (1); if @a = 2 select e from u; insert n values (2)", null, "declare @a int = 0; insert n values (1); if @a = 2 select e from u; insert n values (2);")]
    [DataRow("insert v values (0)", null, null)]
    public void CompiledBefore_RaisesOnlyWhatItReaches(string untaken, string? taken, string? afresh)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table u (k int, e int); create table n (i int); create table v (k int)",
            "create proc p @a int as insert n values (1); if @a = 2 select e from u; insert n values (2)",
            "create trigger tr on v after insert as insert n values (1); if (select max(k) from inserted) = 2 select e from u; insert n values (2)",
            untaken,
            "delete n; alter table u drop column e");
        const string Ran = "select string_agg(i, ',') within group (order by i) from n; delete n";
        for (var call = 0; call < 2; call++)
        {
            _ = simulation.ExecuteNonQuery(untaken);
            AreEqual("1,2", simulation.ExecuteScalar(Ran));
        }
        if (taken is not null)
        {
            _ = simulation.AssertSqlError(taken, 207);
            AreEqual("1", simulation.ExecuteScalar(Ran));
        }
        if (afresh is not null)
        {
            _ = simulation.AssertSqlError(afresh, 207);
            AreEqual(DBNull.Value, simulation.ExecuteScalar(Ran));
        }
        _ = simulation.ExecuteNonQuery("alter table u add e int");
        _ = simulation.ExecuteNonQuery(taken ?? untaken);
        AreEqual("1,2", simulation.ExecuteScalar(Ran));
    }

    /// <summary>
    /// A trigger compiles whole again once its own table has changed (compared
    /// 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter table t add c int", 207)]
    [DataRow("create index ix on t (a)", 207)]
    [DataRow("alter table t add constraint ck check (a > 0)", 207)]
    [DataRow("create table other (a int)", 0)]
    public void TriggerOfAChangedTable_CompilesWhole(string change, int number)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table u (k int, e int)",
            "create trigger tr on t after insert as if 1 = 0 select e from u",
            "insert t values (1)",
            "alter table u drop column e",
            change);
        if (number == 0)
            _ = simulation.ExecuteNonQuery("insert t values (2)");
        else
            _ = simulation.AssertSqlError("insert t (a) values (2)", number);
        AreEqual(number == 0 ? 2 : 1, simulation.ExecuteScalar("select count(*) from t"));
    }

    /// <summary>
    /// A repeated batch a schema change broke runs what comes before its
    /// Msg 213 the first time alone, and before its Msg 207 every time
    /// (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert t values (1, 2)", "alter table t add c int", 213, 1)]
    [DataRow("insert t (a, b) values (1, 2)", "alter table t drop column b", 207, 3)]
    public void BrokenRepeatedBatch_RunsWhatComesFirst(string broken, string change, int number, int ran)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int, b int); create table n (i int)", $"insert n values (1); {broken}", change, "delete n");
        for (var run = 0; run < 3; run++)
            _ = simulation.AssertSqlError($"insert n values (1); {broken}", number);
        AreEqual(ran, simulation.ExecuteScalar("select count(*) from n"));
    }

    /// <summary>
    /// A syntax error in a statement writing a table the batch creates refuses
    /// the whole batch while compiling.
    /// </summary>
    [TestMethod]
    public void SyntaxErrorInADeferredWrite_RunsNothing()
    {
        var simulation = new Simulation();
        _ = simulation.AssertSqlError("create table t (a int); insert t (a) with (tablock) values (1); create table u (b int)", 156);
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('t')"));
    }

    /// <summary>
    /// Real parses the whole batch before running any of it and defers only
    /// the binding of a statement over an object that doesn't exist yet, so
    /// the compile walks on past a write to a table the batch creates: a later
    /// statement's syntax error — or its binder error, or one in the write's
    /// own <c>VALUES</c>, which read no column of the target — refuses the
    /// batch before anything runs, from inside an <c>IF</c> or a <c>TRY</c>
    /// too, while a binder error that reads the missing table waits for the
    /// run (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert t2 values (1); select [abs](-1), a from t2", 102)]
    [DataRow("insert t2 select 1; select 1 +", 102)]
    [DataRow("update t2 set a = 2 where a = 1; select 1 +", 102)]
    [DataRow("delete t2 where a = 1; select 1 +", 102)]
    [DataRow("merge t2 using (select 1 a) s on t2.a = s.a when not matched then insert values (s.a); select 1 +", 102)]
    [DataRow("insert t2 values (1); select nosuch from t", 207)]
    [DataRow("insert t2 values (nosuch)", 207)]
    [DataRow("insert t2 values (cast(1 as xml))", 529)]
    [DataRow("if 1 = 1 insert t2 values (1) else print 'x'; select 1 +", 102)]
    [DataRow("begin try insert t2 values (1); select 1 + end try begin catch print 'caught' end catch", 156)]
    [DataRow("select nosuch from t; insert t2 values (1); select [abs](-1)", 102)]
    [DataRow("insert t2 values (1); select @nope", 137)]
    public void CompilePastADeferredWrite_RunsNothing(string tail, int number)
    {
        var (_, connection) = Open();
        var ex = Fails(connection, "print 'first'; create table t2 (a int); " + tail);
        AreEqual(number, ex.Number);
        IsEmpty(Messages(ex));
        AreEqual(DBNull.Value, Scalar(connection, "select object_id('t2')"));
    }

    [TestMethod]
    public void CompilePastADeferredWrite_ReportsBinderErrorsOnBothSides()
    {
        var (_, connection) = Open();
        var ex = Fails(connection, "select nosuch1 from t; create table t2 (a int); insert t2 values (1); select nosuch2 from t");
        CollectionAssert.AreEqual(new[] { "Invalid column name 'nosuch1'.", "Invalid column name 'nosuch2'." }, ex.Errors.Select(e => e.Message).ToArray());
    }

    [TestMethod]
    public void BinderErrorReadingTheDeferredTable_WaitsForTheRun()
    {
        var (_, connection) = Open();
        var ex = Fails(connection, "print 'first'; create table t2 (a int); update t2 set a = 2 where nosuch = 1; print 'after'");
        AreEqual(207, ex.Number);
        CollectionAssert.AreEqual(new[] { "first" }, Messages(ex));
    }

    /// <summary>
    /// A procedure compiles again as its call first runs it, so a statement
    /// naming a table created after the procedure — and a body's untaken
    /// branch alike — reports every binder error before the body's first
    /// statement runs. The error is the <c>EXEC</c>'s own: the caller goes on,
    /// a <c>TRY</c> around it catches it, no return status or <c>OUTPUT</c>
    /// value comes back, and no plan is kept, so the next call reports again
    /// until the table changes (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ProcedureCompileAtFirstCall_ReportsTheBodysErrorsBeforeItRuns()
    {
        var (simulation, connection) = Open();
        simulation.ExecuteBatches(
            "create procedure p @o int = 0 output as begin print 'body'; set @o = 5; if @o = 0 select nosuch1 from t2; select a from t2 where nosuch2 = 1; return 7 end",
            "create table t2 (a int)");
        var ex = Fails(connection, "declare @r int = 1, @o int = 1; exec @r = p @o output; exec @r = p @o output; print concat(@r, ' ', @o)");
        CollectionAssert.AreEqual(
            new[] { "Invalid column name 'nosuch1'.", "Invalid column name 'nosuch2'.", "Invalid column name 'nosuch1'.", "Invalid column name 'nosuch2'.", "1 1" },
            ex.Errors.Select(e => e.Message).ToArray());
        AreEqual("p", ex.Errors[0].Procedure);
        AreEqual("207 p", Scalar(connection, "begin try exec p end try begin catch select concat(error_number(), ' ', error_procedure()) end catch"));
        _ = Scalar(connection, "alter table t2 add nosuch1 int, nosuch2 int");
        using var command = connection.CreateCommand();
        command.CommandText = "declare @r int; exec @r = p; select @r";
        using var reader = command.ExecuteReader();
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(7, reader.GetInt32(0));
    }

    /// <summary>
    /// A grouping or type error the compile meets is the call's own as well,
    /// where the body's run would have ended the caller's batch.
    /// </summary>
    [TestMethod]
    [DataRow("select a, count(*) from t2", 8120)]
    [DataRow("select a from t2 where a = cast(1 as xml)", 529)]
    public void ProcedureCompileAtFirstCall_LetsTheCallerContinue(string statement, int number)
    {
        var (simulation, connection) = Open();
        simulation.ExecuteBatches($"create procedure p as begin print 'body'; {statement} end", "create table t2 (a int)");
        var ex = Fails(connection, "exec p; print 'after'");
        AreEqual(number, ex.Number);
        CollectionAssert.AreEqual(new[] { "after" }, Messages(ex));
    }

    /// <summary>
    /// A DML trigger compiles as it first fires: an error compiling it ends
    /// the firing statement as one its body raised would — the batch ends and
    /// the write rolls back — and a <c>TRY</c> around the statement catches it,
    /// as it does a missing object the body names when it runs.
    /// </summary>
    [TestMethod]
    [DataRow("select nosuch from t2")]
    [DataRow("select * from nope")]
    public void TriggerError_EndsTheFiringBatchUnlessCaught(string statement)
    {
        var (simulation, connection) = Open();
        simulation.ExecuteBatches($"create trigger tr on t after insert as begin print 'body'; {statement} end", "create table t2 (a int)");
        var ex = Fails(connection, "insert t values (1); print 'after'");
        IsFalse(Messages(ex).Contains("after"));
        AreEqual(0, Scalar(connection, "select count(*) from t"));
        AreEqual("tr 0", Scalar(connection, "begin try insert t values (1) end try begin catch select concat(error_procedure(), ' ', @@trancount) end catch"));
    }

    /// <summary>
    /// A batch that creates one temp table twice is refused while compiling —
    /// Msg 2714 state 1, nothing run — whether by CREATE TABLE or SELECT INTO,
    /// from opposite IF branches or with a DROP between; a module body doing
    /// it is refused at CREATE, and a dynamic batch doing it fails only its
    /// EXEC (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table #t (a int); create table #t (a int)")]
    [DataRow("create table #t (a int); drop table #t; create table #t (b int)")]
    [DataRow("print 'x'; if 1 = 0 create table #t (a int) else create table #t (b int)")]
    [DataRow("select 1 a into #t; create table #t (a int)")]
    [DataRow("select 1 a into #t; select 1 a into #t")]
    [DataRow("create table ##g (a int); create table ##g (a int)")]
    public void TempTableCreatedTwice_FailsTheBatch(string sql)
    {
        var simulation = new Simulation();
        AreEqual((byte)1, simulation.AssertSqlError(sql, 2714).State);
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('tempdb..#t')"));
    }

    [TestMethod]
    public void TempTableCreatedTwice_InAProcedure_RefusesTheCreate()
    {
        var simulation = new Simulation();
        AreEqual((byte)1, simulation.AssertSqlError("create proc p as create table #t (a int); create table #t (a int)", 2714).State);
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('p')"));
    }

    [TestMethod]
    public void TempTableCreatedTwice_InDynamicSql_FailsOnlyTheExec()
    {
        var simulation = new Simulation();
        _ = simulation.AssertSqlError("exec ('create table #t (a int); create table #t (a int)'); create table u (a int)", 2714);
        AreNotEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('u')"));
    }

    /// <summary>
    /// Real's parser recovers from a syntax error and reports the ones after
    /// it, holding back any met before three tokens have parsed again (probed
    /// 2026-09-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1 +;\nselect 2 +;", "102@1 102@2")]
    [DataRow("select 1 frm t;\nselect * from where;", "102@1 156@2")]
    [DataRow("select iif(1, 1, 2) from t where 1 +", "4145@1")]
    [DataRow("select iif(1, 1, 2) from t;\nselect 3 +", "4145@1 102@2")]
    [DataRow("select (1 from t order by", "156@1")]
    [DataRow("select @a, row_number() over (order by 1) +", "137@1")]
    [DataRow("begin try end try begin catch select 1 end catch", "102@1 102@1")]
    [DataRow("begin try end try begin catch end catch", "102@1")]
    [DataRow("begin try\nend try\nbegin catch\nselect 1\nend catch", "102@2 102@5")]
    [DataRow("begin catch select 1 end catch", "102@1 102@1")]
    [DataRow("create table zz1 (c not for replication)", "102@1")]
    [DataRow("create table zz2 (c generated always as row start)", "102@1")]
    [DataRow("create table zz3 (c masked with (function = 'default()'))", "156@1 319@1")]
    [DataRow("select * from (select 1 a) d NATURAL JOIN (select 1 a) e;", "102@1 102@1")]
    [DataRow("select (1;\nselect 2;", "102@1")]
    [DataRow("select from t;\nselect 3;", "156@1")]
    [DataRow("select 1;\ninsert t (c) with (tablock) values (1);", "156@2 319@2")]
    [DataRow("select 1;\nmerge t as a with (holdlock) using (select 1 c) s on a.c = s.c when not matched then insert values (s.c);", "156@2 319@2 102@2")]
    [DataRow("select 1 with;", "319@1")]
    [DataRow("(select 1) as q", "156@1")]
    [DataRow("begin select 1 +; select 2 end", "102@1")]
    [DataRow("begin select 1 +; select 2 + end", "102@1 156@1")]
    [DataRow("begin try select 1 +; end try begin catch select 3 end catch", "102@1")]
    [DataRow("if 1=1 begin select 1 +; select 2 end select 3 +; select 4", "102@1 102@1")]
    [DataRow("begin select case when 1 +; select 2\nend\nend", "102@1 102@3")]
    [DataRow("begin tran; select 1 +; select 2 end", "102@1 102@1")]
    [DataRow("select * from where;\nselect case when 1 then 2 end", "156@1 4145@2")]
    [DataRow("select 1 +;\nif 1 select 2", "102@1 4145@2")]
    [DataRow("begin\n  if 1=1 begin select * from where; end\n  select case when 1 then\nend", "156@2 4145@3")]
    [DataRow("select case when 1 then 2 end;\nselect 1 +;", "4145@1 102@2")]
    [DataRow("select case when 1 then 2 end; select case when 2 then 3 end", "4145@1 4145@1")]
    [DataRow("select 1 where 1 and 2; select 1 +;", "4145@1 102@1")]
    [DataRow("select 1 where 1; select 2 +", "4145@1 102@1")]
    [DataRow("select 1 where 1\nselect 2 +", "4145@2 102@2")]
    [DataRow("select 2 +; select 1 where 1", "102@1 4145@1")]
    [DataRow("select 1 where 1; select nosuch from sys.objects", "4145@1")]
    [DataRow("select 1 where 1 select 2 + 3 +", "4145@1 102@1")]
    [DataRow("select 1 where 1; select 2 from", "4145@1 102@1")]
    [DataRow("select 1 where 1; select @nope", "4145@1 137@1")]
    [DataRow("select @nope; select 1 +;", "137@1 102@1")]
    [DataRow("select @nope; select @nope2; select 3", "137@1 137@1")]
    [DataRow("declare @a int = @b + @c", "137@1")]
    [DataRow("select @nope\nselect 2 +", "137@1 102@2")]
    [DataRow("select @n1 + @n2; select 3", "137@1")]
    [DataRow("select @nope; select 1 where 1", "137@1 4145@1")]
    [DataRow("set @x = 1; select 2 +;", "137@1 102@1")]
    [DataRow("set @x = 1 +", "102@1")]
    [DataRow("exec sp_executesql N'select @q; select 1 +'", "137@1 102@1")]
    [DataRow("create table #t (a int,\nb int", "102@2")]
    [DataRow("create table #t (a int, b)", "173@1")]
    [DataRow("create table #t (a int,\nb\n)", "173@2")]
    [DataRow("create table #t (a int, b", "173@1")]
    [DataRow("create table #t (a int, b not null)", "173@1")]
    [DataRow("create table #t (a int, b primary key)", "173@1")]
    [DataRow("create table #t (a int, b default 1)", "173@1")]
    [DataRow("create table #t (a int, b identity)", "173@1")]
    [DataRow("declare @t table (a int, b)", "173@1")]
    [DataRow("alter table t add b", "173@1")]
    [DataRow("if 1 = 0 create table #t (a int, b)", "173@1")]
    [DataRow("create table #t (b)\ncreate table #u (c)", "173@1 173@2")]
    [DataRow("create table #t (b, c)", "173@1")]
    [DataRow("create table #t (a int, b) select 1 +", "173@1 102@1")]
    [DataRow("select 1 +; create table #t (b)", "102@1 173@1")]
    [DataRow("create table #t (a int, b with (x = 1))", "173@1 319@1")]
    [DataRow("create table #t (a int, b) with x as (select 1 a) select a from x", "173@1 319@1")]
    [DataRow("select 1 + ) with x as (select 1 a) select a from x", "102@1 319@1")]
    [DataRow("select 1 + with x as (select 1 a) select a from x", "156@1 319@1")]
    [DataRow("select 1 +; with x as (select 1 a) select a from x", "102@1")]
    [DataRow("select row_number() over (order by 1) +", "102@1")]
    [DataRow("select row_number() over (order by 1)\nselect 1 +", "102@2")]
    [DataRow("select row_number() over (order by 'a')\nselect 1 +", "102@2")]
    [DataRow("select row_number() over (order by\n1", "102@2")]
    [DataRow("select @a 'x", "105@1 137@1")]
    [DataRow("select @a\n'x", "105@2 137@1")]
    [DataRow("select 1, @a 'x", "105@1 137@1")]
    [DataRow("select @a /* x", "113@1 137@1")]
    [DataRow("insert t select @a 'x", "105@1 137@1")]
    [DataRow("select 1 union select @a 'x", "105@1 137@1")]
    [DataRow("select (@a 'x", "137@1 105@1")]
    [DataRow("select x = @a 'x", "137@1 105@1")]
    [DataRow("select 1 from (select @a 'x", "137@1 105@1")]
    [DataRow("declare @t table (a int) select @t 'x", "105@1")]
    [DataRow("select @a = 1 +", "102@1")]
    [DataRow("select @a = 'x", "105@1 102@1")]
    [DataRow("select @a = 1\nselect 1 +", "137@1 102@2")]
    [DataRow("select @a = 1\nselect @b", "137@1 137@2")]
    [DataRow("select @a = 1, @b = 'x", "137@1 105@1")]
    [DataRow("set @a = 1\nselect 1 +", "137@1 102@2")]
    [DataRow("set @a = 1\nselect @b", "137@1 137@2")]
    [DataRow("select @a = 1 'x", "105@1 137@1")]
    [DataRow("select @@nope 'x", "105@1 137@1")]
    [DataRow("select @@nope /* x", "113@1 137@1")]
    [DataRow("select x = @@nope 'x", "137@1 105@1")]
    [DataRow("select @@nope = 1 'x", "105@1 137@1")]
    [DataRow("select @@nope; select @@nope2", "137@1 137@1")]
    [DataRow("select * from (select 1 a order by 1 union all select 2) d", "1033@1")]
    [DataRow("select * from (select 1 a order by 1 union all select 1 = 1) d", "1033@1")]
    [DataRow("select * from (select c from t order by c union select c from t) d", "1033@1 102@1")]
    [DataRow("select * from (select c from t order by c\nunion\nselect c from t) d", "1033@2 102@3")]
    [DataRow("select * from (select 1 a order by 1 union all select 2 union all select 3) d", "1033@1 102@1")]
    [DataRow("select * from (select 1 a order by 1 union all select 2 offset 0 rows) d", "1033@1 102@1")]
    [DataRow("select * from (select 1 a order by 1 union all select 2 from t) d, (select 3 b) e", "1033@1 102@1 102@1")]
    [DataRow("with x as (select c from t order by c union all select 2) select * from x", "1033@1")]
    [DataRow("with x as (select c from t order by c union all select c from t) select * from x", "1033@1 102@1")]
    [DataRow("select 1 where 1 in (select c from t order by c union select c from t)", "1033@1 102@1")]
    [DataRow("select * from (select c from t order by c intersect select c from t) d", "1033@1 102@1")]
    [DataRow("select * from (select top 1 c from t order by c union all select c from t order by c) d", "1033@1")]
    [DataRow("(select c from t order by c offset 0 rows fetch next 1 rows only) union all select 2", "156@1 153@1")]
    [DataRow("(select c from t order by c) union all select 2", "156@1")]
    public void SyntaxErrors_ReportThoseRecoveryReaches(string batch, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (c int)");
        var ex = sim.AssertSqlError(batch, int.Parse(expected[..expected.IndexOf('@')], System.Globalization.CultureInfo.InvariantCulture));
        AreEqual(expected, string.Join(" ", ex.Errors.Cast<SimulatedError>().Select(error => $"{error.Number}@{error.LineNumber}")));
    }

    /// <summary>A misplaced procedure's valued RETURN names the procedure, as its Msg 111 does (probed 2026-10-19 against SQL Server 2025).</summary>
    [TestMethod]
    public void MisplacedProcedure_ValuedReturn_NamesTheProcedure()
    {
        var ex = new Simulation().AssertSqlError("select 1; create procedure zzp as select 1; return 7", 111);
        AreEqual("111:zzp 178:zzp", string.Join(" ", ex.Errors.Cast<SimulatedError>().Select(error => $"{error.Number}:{error.Procedure}")));
    }

    /// <summary>
    /// An unterminated list ending the batch names its last token, at that
    /// token's line, whichever statement holds it (probed 2026-10-16 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table #t (a int,\nb int", "int", 2)]
    [DataRow("create table #t (a int, b int -- c", "int", 1)]
    [DataRow("create table #t (a int\n\n", "int", 1)]
    [DataRow("insert t (c) values (1,\n2", "2", 2)]
    [DataRow("select isnull(1,\n2", "2", 2)]
    [DataRow("select 1 where 1 in (1,\n2", "2", 2)]
    [DataRow("declare @t table (a int,\nb int", "int", 2)]
    public void UnterminatedList_EndingTheBatch_NamesItsLastToken(string batch, string near, int line)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (c int)");
        var ex = sim.AssertSqlError(batch, 102);
        AreEqual($"Incorrect syntax near '{near}'.", ex.Errors[0].Message);
        AreEqual(line, ex.Errors[0].LineNumber);
    }

    /// <summary>
    /// A column without a data type is Msg 173 state 13 naming it, and a
    /// SELECT assignment's undeclared target Msg 137 at SET's state 1, after
    /// its value's own undeclared variable (probed 2026-10-16 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    public void MissingTypeAndAssignmentTarget_ReportAsReal()
    {
        var sim = new Simulation();
        var missingType = sim.AssertSqlError("create table #t (a int, b)", 173);
        AreEqual("The definition for column 'b' must include a data type.", missingType.Errors[0].Message);
        AreEqual((byte)13, missingType.Errors[0].State);
        sim.AssertSqlError("create table #t (a int, c (20))", 173, "The definition for column 'c' must include a data type.");
        AreEqual((byte)1, sim.AssertSqlError("select @a = 1", 137).Errors[0].State);
        AreEqual((byte)1, sim.AssertSqlError("select @a += 1", 137).Errors[0].State);
        var value = sim.AssertSqlError("select @a = @b", 137);
        AreEqual("Must declare the scalar variable \"@b\".", value.Errors[0].Message);
        AreEqual(1, value.Errors.Count);
        AreEqual(1, sim.ExecuteScalar("create table #ts (timestamp, a int); select 1"));
    }

    /// <summary>
    /// Recovery runs inside a module body as it does in a batch, reading the
    /// rest of the body as statements with the body's own frame and the
    /// variables it declared, and an END closing a block the error left open
    /// as the block's end (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create procedure p as\nselect 1 +;\nselect 2 +;", "102@2 102@3")]
    [DataRow("create function f() returns int as begin declare @x int; set @x = 1 +; set @x = 2 +; return 1 end", "102@1 102@1")]
    [DataRow("create function f() returns table as return select 1 + from (select 1 a) q", "156@1 102@1")]
    [DataRow("create procedure p as if 1=1 begin select 1 +; end else select 2", "102@1")]
    [DataRow("create procedure p as begin try select 1 +; end try begin catch select 2 end catch", "102@1")]
    [DataRow("create function f() returns int as begin declare @x int; if 1=1 begin set @x = 1 +; end; return @x end", "102@1")]
    [DataRow("create trigger tr on dbo.t after insert as begin select 1 +; select 2 end", "102@1")]
    [DataRow("create procedure p as while 1=0 begin select 1 +; break; end", "102@1")]
    [DataRow("create procedure p as\nselect 1 + ;\ndeclare @y int;\nset @y = 2 +;\nselect @y", "102@2 102@4")]
    [DataRow("create function f() returns @r table (a int, b int) as begin insert @r select 1 +, 2; insert @r select 3 +, 4; return end", "102@1 102@1")]
    [DataRow("create procedure p as select * from dbo.t where c = ; select 1 from dbo.t where c = ;", "102@1 102@1")]
    [DataRow("create function f() returns int as begin return 1 +; end", "102@1")]
    [DataRow("create procedure p @a int as select @a +; select @a", "102@1")]
    [DataRow("create procedure p as begin select 1 +; select 2\nend\nselect 3\nend", "102@1 102@4")]
    [DataRow("create procedure p as\nbegin\n  if 1=1 begin select * from where; end\n  select case when 1 then\nend", "156@3 4145@4")]
    [DataRow("create procedure p as if 1 select 2\nselect 1 +", "4145@1 102@2")]
    [DataRow("create procedure p as select 1 where 1; select 2 +", "4145@1 102@1")]
    [DataRow("create procedure p as select 1 where 1\nselect 2 +", "4145@2 102@2")]
    [DataRow("create procedure p as select 1 where 1; select nosuch from sys.objects", "4145@1")]
    [DataRow("create function f() returns int as begin if 1 return 1; return 2 + end", "4145@1 156@1")]
    [DataRow("create function f() returns int as begin return 2 + end", "156@1")]
    [DataRow("create function f() returns int as begin\nreturn 2 +\nend", "156@3")]
    [DataRow("create function f() returns int as begin declare @x int; set @x = 1 +; return 2 + end", "102@1 156@1")]
    [DataRow("create function f() returns @r table (a int) as begin insert @r select 1 +; insert @r select 2 + end", "102@1 156@1")]
    [DataRow("create function f() returns int as begin declare @x int; select @x = 1 where 1; return 2 + END", "4145@1 156@1")]
    [DataRow("create procedure p as\nbegin\n  declare @c int = 1 +;\n  select @c;\n  set @c = ;\nend", "102@3 137@4 102@5")]
    [DataRow("create function f() returns int as begin declare @x int = 1 +; return @x end", "102@1 137@1")]
    public void SyntaxErrors_RecoveryInsideAModuleBody(string batch, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (c int)");
        var ex = sim.AssertSqlError(batch, int.Parse(expected[..expected.IndexOf('@')], System.Globalization.CultureInfo.InvariantCulture));
        AreEqual(expected, string.Join(" ", ex.Errors.Cast<SimulatedError>().Select(error => $"{error.Number}@{error.LineNumber}")));
        AreEqual(DBNull.Value, sim.ExecuteScalar("select object_id('p')"));
    }

    /// <summary>
    /// A <c>SET</c> to an undeclared variable is Msg 137 at state 1, checked
    /// once the statement has parsed — after a syntax error or an undeclared
    /// variable on its right-hand side (state 2) — where a read is state 2
    /// (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("set @x = 1", "137/1 @x")]
    [DataRow("set @x += 1", "137/1 @x")]
    [DataRow("set @x.modify('delete /a')", "137/1 @x")]
    [DataRow("set @x = @y", "137/2 @y")]
    [DataRow("set @x = (select 1 from nosuch)", "137/1 @x")]
    [DataRow("select @x", "137/2 @x")]
    public void SetTargetUndeclared_IsState1(string batch, string expected)
    {
        var error = new Simulation().AssertSqlError(batch, 137);
        AreEqual(expected, $"{error.Number}/{error.State} {error.Message[error.Message.IndexOf('@')..^2]}");
    }
}
