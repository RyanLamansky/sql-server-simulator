using System.Data;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Public-EXEC tests for <c>sp_rename</c> (table / column / index rename).
/// Behavior + message wording / numbers / severity probe-confirmed against
/// SQL Server 2025 (2026-07-23): success buffers the sev-10 Msg 15477
/// "Caution" info message; a missing table → Msg 15225 (with <c>@itemtype</c>
/// rendered <c>(null)</c>); a missing column / index → Msg 15248; a colliding
/// new name → Msg 15335 (kind = COLUMN / INDEX / the ungrammatical
/// <c>object</c>). All raised errors are attributed to <c>sp_rename</c>.
/// </summary>
[TestClass]
public sealed class RenameProcTests
{
    [TestMethod]
    public void Column_Rename_NewNameQueryable_OldNameGone()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, oldcol int);
            insert t values (1, 42);
            exec sp_rename 'dbo.t.oldcol', 'newcol', 'COLUMN'
            """);
        AreEqual(42, sim.ExecuteScalar("select newcol from t"));
        // The old name no longer binds — Msg 207 invalid column name.
        _ = sim.AssertSqlError("select oldcol from t", 207);
        // sys.columns reflects the new name.
        AreEqual("newcol", sim.ExecuteScalar(
            "select name from sys.columns where object_id = object_id('dbo.t') and name = 'newcol'"));
    }

    [TestMethod]
    public void Column_Rename_TwoPartName_ResolvesSchemaToDbo()
        => AreEqual(7, new Simulation().ExecuteScalar("""
            create table t (a int);
            insert t values (7);
            exec sp_rename 't.a', 'b', 'COLUMN';
            select b from t
            """));

    [TestMethod]
    public void Rename_BareIdentifierNewName_TreatedAsString()
    {
        // Alembic / SSMS emit the new name as a bare (unquoted) identifier —
        // `exec sp_rename 'dbo.t.oldcol', newcol, 'COLUMN'` — which SQL Server
        // treats as a string constant of the identifier's verbatim text
        // (case preserved). The EXEC argument parser must accept it, not raise
        // Msg 102. Both the column-rename and table-rename forms use it.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, oldcol int);
            insert t values (1, 42);
            exec sp_rename 'dbo.t.oldcol', HeadLine, 'COLUMN';
            exec sp_rename 'dbo.t', tbl2
            """);
        // Verbatim case is preserved on the renamed column.
        AreEqual(42, sim.ExecuteScalar("select HeadLine from tbl2"));
        AreEqual("HeadLine", sim.ExecuteScalar(
            "select name from sys.columns where object_id = object_id('dbo.tbl2') and name = 'HeadLine'"));
    }

    [TestMethod]
    public void Column_Rename_ObjtypeIsCaseInsensitive()
        => AreEqual(3, new Simulation().ExecuteScalar("""
            create table t (a int);
            insert t values (3);
            exec sp_rename 'dbo.t.a', 'b', 'column';
            select b from t
            """));

    [TestMethod]
    public void Table_Rename_NewNameSelectable_OldNameGone()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table oldtab (a int);
            insert oldtab values (9);
            exec sp_rename 'dbo.oldtab', 'newtab'
            """);
        AreEqual(9, sim.ExecuteScalar("select a from newtab"));
        // Old name no longer resolves — Msg 208 invalid object name.
        _ = sim.AssertSqlError("select a from oldtab", 208);
        // OBJECT_ID / sys.tables reflect the new name.
        AreEqual("newtab", sim.ExecuteScalar("select name from sys.tables where name = 'newtab'"));
        AreEqual(1, sim.ExecuteScalar("select case when object_id('dbo.newtab') is not null then 1 else 0 end"));
    }

    [TestMethod]
    public void Table_Rename_NamedArguments()
        => AreEqual(5, new Simulation().ExecuteScalar("""
            create table t1 (a int);
            insert t1 values (5);
            exec sp_rename @objname = 'dbo.t1', @newname = 't2';
            select a from t2
            """));

    [TestMethod]
    public void Index_Rename_ReflectedInSysIndexes()
        => AreEqual("ix_new", new Simulation().ExecuteScalar("""
            create table t (a int, b int);
            create index ix_old on t (a);
            exec sp_rename 'dbo.t.ix_old', 'ix_new', 'INDEX';
            select name from sys.indexes where object_id = object_id('dbo.t') and name = 'ix_new'
            """));

    [TestMethod]
    public void Table_NotFound_Raises15225_NamingObjectDbAndItemtype()
    {
        var ex = new Simulation().AssertSqlError("exec sp_rename 'dbo.nosuch', 'x'", 15225);
        Assert.Contains("dbo.nosuch", ex.Message);
        Assert.Contains("(null)", ex.Message);
        Assert.Contains("could be found in the current database", ex.Message);
        AreEqual("sp_rename", ex.Procedure);
    }

    [TestMethod]
    public void Column_NotFound_Raises15248()
    {
        var ex = new Simulation().AssertSqlError("""
            create table t (a int);
            exec sp_rename 'dbo.t.nocol', 'x', 'COLUMN'
            """, 15248);
        Assert.Contains("@objtype (COLUMN) is wrong", ex.Message);
        AreEqual("sp_rename", ex.Procedure);
    }

    [TestMethod]
    public void Index_NotFound_Raises15248()
        => Assert.Contains("@objtype (INDEX) is wrong", new Simulation().AssertSqlError("""
            create table t (a int);
            exec sp_rename 'dbo.t.noix', 'x', 'INDEX'
            """, 15248).Message);

    [TestMethod]
    public void Column_NameCollision_Raises15335()
    {
        var ex = new Simulation().AssertSqlError("""
            create table t (a int, b int);
            exec sp_rename 'dbo.t.a', 'b', 'COLUMN'
            """, 15335);
        AreEqual("Error: The new name 'b' is already in use as a COLUMN name and would cause a duplicate that is not permitted.", ex.Message);
        AreEqual("sp_rename", ex.Procedure);
    }

    [TestMethod]
    public void Table_NameCollision_Raises15335_AsObject()
    {
        var ex = new Simulation().AssertSqlError("""
            create table t1 (a int);
            create table t2 (a int);
            exec sp_rename 'dbo.t1', 't2'
            """, 15335);
        // "a object" — the ungrammatical wording is matched verbatim against real.
        AreEqual("Error: The new name 't2' is already in use as a object name and would cause a duplicate that is not permitted.", ex.Message);
    }

    [TestMethod]
    public void Index_NameCollision_Raises15335()
        => Assert.Contains("already in use as a INDEX name", new Simulation().AssertSqlError("""
            create table t (a int, b int);
            create index ix1 on t (a);
            create index ix2 on t (b);
            exec sp_rename 'dbo.t.ix1', 'ix2', 'INDEX'
            """, 15335).Message);

    /// <summary>
    /// sp_rename's own argument checks, in real's order and at real's lines:
    /// the binder's refusals — more arguments than parameters, named or not,
    /// counting before a missing or unknown name (probed 2026-10-20) — then an
    /// unrecognized @objtype, a NULL @newname, a
    /// NULL @objname, an empty @newname (after sp_validname's own error) and an
    /// unparseable @objname (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec sp_rename 'dbo.t'", 201, 0, "Procedure or function 'sp_rename' expects parameter '@newname', which was not supplied.")]
    [DataRow("exec sp_rename 'dbo.t', 't9', 'OBJECT', 'x'", 8144, 0, "Procedure or function sp_rename has too many arguments specified.")]
    [DataRow("exec sp_rename @obj = 'dbo.t', @newname = 't9'", 201, 0, "Procedure or function 'sp_rename' expects parameter '@objname', which was not supplied.")]
    [DataRow("exec sp_rename @objname = 'dbo.t', @newname = 't9', @x = 1", 8145, 0, "@x is not a parameter for procedure sp_rename.")]
    [DataRow("exec sp_rename @objname = 'dbo.t', @newname = 't9', @objtype = null, @x = 1", 8144, 0, "Procedure or function sp_rename has too many arguments specified.")]
    [DataRow("exec sp_rename 'dbo.t', 't9', 'TABLE'", 15249, 90, "Error: Explicit @objtype 'TABLE' is unrecognized.")]
    [DataRow("exec sp_rename 'dbo.t', null", 15223, 96, "Error: The input parameter 'NewName' is not allowed to be null.")]
    [DataRow("exec sp_rename null, 'x'", 15223, 101, "Error: The input parameter 'OldName' is not allowed to be null.")]
    [DataRow("exec sp_rename 'a.b.c.d.e', 'x'", 15253, 120, "Syntax error parsing SQL identifier 'a.b.c.d.e'.")]
    [DataRow("exec sp_rename '[dbo.t', 'x'", 15253, 120, "Syntax error parsing SQL identifier '[dbo.t'.")]
    public void ArgumentRefusals(string call, int number, int line, string message)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        var ex = sim.AssertSqlError(call, number);
        AreEqual(message, ex.Errors[0].Message);
        AreEqual(line, ex.Errors[0].LineNumber);
        AreEqual("sp_rename", ex.Errors[0].Procedure);
    }

    [TestMethod]
    public void EmptyNewName_RefusedBySpValidnameFirst()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        var ex = sim.AssertSqlError("exec sp_rename 'dbo.t', ''", 15004);
        HasCount(2, ex.Errors);
        AreEqual(("sp_validname", 17, "Name cannot be NULL."), (ex.Errors[0].Procedure, ex.Errors[0].LineNumber, ex.Errors[0].Message));
        AreEqual((15224, (byte)15, 109), (ex.Errors[1].Number, ex.Errors[1].State, ex.Errors[1].LineNumber));
    }

    /// <summary>
    /// A new name is a <c>sysname</c> argument, cut to 128 characters, and the
    /// <c>varchar(13)</c> @objtype compares without its trailing spaces
    /// (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Arguments_TakeTheirParameterWidths()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (a int); exec sp_rename 'dbo.t', '{new string('x', 140)}'; exec sp_rename 'dbo.{new string('x', 128)}.a', 'b', 'COLUMN   '");
        AreEqual(128, sim.ExecuteScalar("select len(name) from sys.tables"));
        AreEqual("b", sim.ExecuteScalar("select name from sys.columns where object_id = object_id(N'dbo." + new string('x', 128) + "')"));
    }

    /// <summary>
    /// USERDATATYPE renames an alias or table type, which a NULL @objtype
    /// reaches too when no object answers the name; the columns declared with
    /// it report the new name (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void UserDataType_Renames()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create type dbo.ud from int", "create type dbo.tt as table (k int)", "create table dbo.w (z dbo.ud)");
        _ = sim.ExecuteNonQuery("exec sp_rename 'dbo.ud', 'ud2', 'USERDATATYPE'; exec sp_rename 'tt', 'tt2'");
        AreEqual("ud2", sim.ExecuteScalar("select type_name(user_type_id) from sys.columns where object_id = object_id('dbo.w')"));
        AreEqual(2, sim.ExecuteScalar("select count(*) from sys.types where name in ('ud2', 'tt2')"));
        AreEqual(1, sim.ExecuteScalar("exec sp_rename 'dbo.ud2', 'ud3', 'USERDATATYPE'; select @@rowcount"));
    }

    [TestMethod]
    [DataRow("exec sp_rename 'dbo.nosuch', 'x', 'USERDATATYPE'", 15248, 215)]
    [DataRow("exec sp_rename 'int', 'x', 'USERDATATYPE'", 4185, 205)]
    [DataRow("exec sp_rename 'dbo.ud', 'ud2', 'USERDATATYPE'", 15335, 824)]
    [DataRow("exec sp_rename 'dbo.t.nosuch', 'x', 'STATISTICS'", 15248, 481)]
    [DataRow("exec sp_rename 'st_b', 'x', 'STATISTICS'", 15248, 481)]
    [DataRow("exec sp_rename 'dbo.t.st_b', 'ix_a', 'STATISTICS'", 15335, 882)]
    [DataRow("exec sp_rename 'dbo.t.nosuch', 'x', 'INDEX'", 15248, 450)]
    [DataRow("exec sp_rename 'dbo.t.ix_a', 'pk_t', 'INDEX'", 15335, 738)]
    [DataRow("exec sp_rename 'dbo.t.ix_a', 'st_b', 'INDEX'", 15335, 738)]
    [DataRow("exec sp_rename 'dbo.nosuch', 'x', 'OBJECT'", 15248, 620)]
    public void KindRefusals_AtTheirLines(string call, int number, int line)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create type dbo.ud from int",
            "create type dbo.ud2 from int",
            "create table dbo.t (id int not null constraint pk_t primary key, a int, b int); create index ix_a on dbo.t (a); create statistics st_b on dbo.t (b)");
        var ex = sim.AssertSqlError(call, number);
        AreEqual(line, ex.Errors[0].LineNumber);
    }

    /// <summary>
    /// STATISTICS renames a statistic, or an index's, which renames the index;
    /// INDEX renames a key constraint's index together with the constraint,
    /// and an indexed view's index (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void StatisticsAndKeyIndexes_Rename()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (id int not null constraint pk_t primary key, a int, b int); create index ix_a on dbo.t (a); create statistics st_b on dbo.t (b)",
            "create view dbo.v with schemabinding as select id, a from dbo.t",
            "create unique clustered index cx on dbo.v (id)");
        _ = sim.ExecuteNonQuery("""
            exec sp_rename 'dbo.t.st_b', 'st2', 'STATISTICS';
            exec sp_rename 'dbo.t.ix_a', 'ix2', 'STATISTICS';
            exec sp_rename 'dbo.t.pk_t', 'pk2', 'INDEX';
            exec sp_rename 'dbo.v.cx', 'cx2', 'INDEX'
            """);
        AreEqual("pk2,ix2,st2", sim.ExecuteScalar("select string_agg(name, ',') within group (order by stats_id) from sys.stats where object_id = object_id('dbo.t')"));
        AreEqual("pk2", sim.ExecuteScalar("select name from sys.key_constraints"));
        AreEqual("cx2", sim.ExecuteScalar("select name from sys.indexes where object_id = object_id('dbo.v')"));
    }

    /// <summary>
    /// DATABASE is real's sys.sp_renamedb: Msg 5021 and no caution on success,
    /// Msg 15010 / 15032 under that procedure's name otherwise (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Database_Renames()
    {
        var sim = new Simulation();
        using var connection = sim.CreateDbConnection();
        connection.Open();
        var messages = new List<string>();
        connection.InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Message));
        using var command = connection.CreateCommand();
        command.CommandText = "create database d1; exec sp_rename 'd1', 'd2', 'DATABASE'; select name from sys.databases where name like 'd_'";
        AreEqual("d2", command.ExecuteScalar());
        CollectionAssert.AreEqual(new[] { "The database name 'd2' has been set." }, messages);
        var missing = sim.AssertSqlError("exec sp_rename 'nosuch', 'x', 'DATABASE'", 15010);
        AreEqual(("sys.sp_renamedb", 29), (missing.Errors[0].Procedure, missing.Errors[0].LineNumber));
        AreEqual(36, sim.AssertSqlError("exec sp_rename 'd2', 'master', 'DATABASE'", 15032).Errors[0].LineNumber);
    }

    /// <summary>
    /// A column or index rename needs ALTER on its table: without it a visible
    /// table is Msg 297 from line 242 and an invisible one isn't found; a
    /// <c>#temp</c> table is found only from tempdb (probed 2026-10-04 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Subobject_PermissionsAndTempTables()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table dbo.t (a int); create index ix on dbo.t (a); create user lo without login; create user hi without login; grant select on dbo.t to lo");
        AreEqual(242, sim.AssertSqlError("execute as user = 'lo'; exec sp_rename 'dbo.t.a', 'b', 'COLUMN'", 297).Errors[0].LineNumber);
        _ = sim.AssertSqlError("execute as user = 'lo'; exec sp_rename 'dbo.t.ix', 'ix2', 'INDEX'", 297);
        _ = sim.AssertSqlError("execute as user = 'hi'; exec sp_rename 'dbo.t.a', 'b', 'COLUMN'", 15248);
        _ = sim.AssertSqlError("create table #tt (q int); exec sp_rename '#tt.q', 'q2', 'COLUMN'", 15248);
    }

    /// <summary>
    /// The caution and errors name the procedure as the call did, a database
    /// part runs it in that database, and a name with a dot inside brackets
    /// parses (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void CalledName_DatabaseContext_AndBracketedDots()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.[d.e] (x int); create table dbo.u (k int)");
        AreEqual("sys.sp_rename", sim.AssertSqlError("exec sys.sp_rename 'dbo.nosuch', 'x'", 15225).Errors[0].Procedure);
        Contains("current database 'master'", sim.AssertSqlError("exec master..sp_rename 'dbo.u', 'u2'", 15225).Errors[0].Message);
        _ = sim.ExecuteNonQuery("exec sp_rename '[d.e]', 'de'");
        AreEqual("de,u", sim.ExecuteScalar("select string_agg(name, ',') within group (order by name) from sys.tables"));
        AreEqual(1, sim.ExecuteScalar("exec sp_rename 'dbo.u', 'u2'; select @@rowcount"));
    }

    [TestMethod]
    public void Rename_ViaStoredProcedureCommandType_MutatesCatalog()
    {
        // CommandType.StoredProcedure is the exact path the TDS RPC-by-name
        // dispatch (ExecuteProcedureRpcAsync) drives, so this covers the
        // non-EXEC entry point.
        var conn = new Simulation().CreateDbConnection();
        conn.Open();
        using (var setup = conn.CreateCommand())
        {
            setup.CommandText = "create table t (a int); insert t values (11)";
            _ = setup.ExecuteNonQuery();
        }
        using (var rename = conn.CreateCommand())
        {
            rename.CommandType = CommandType.StoredProcedure;
            rename.CommandText = "sp_rename";
            AddStringParam(rename, "@objname", "dbo.t.a");
            AddStringParam(rename, "@newname", "b");
            AddStringParam(rename, "@objtype", "COLUMN");
            _ = rename.ExecuteNonQuery();
        }
        using var query = conn.CreateCommand();
        query.CommandText = "select b from t";
        AreEqual(11, query.ExecuteScalar());
    }

    private static void AddStringParam(System.Data.Common.DbCommand command, string name, string value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = DbType.String;
        parameter.Value = value;
        _ = command.Parameters.Add(parameter);
    }

    [TestMethod]
    public void Success_SendsSev10CautionInfoMessage()
    {
        var conn = new Simulation().CreateDbConnection();
        conn.Open();
        var captured = new List<SimulatedInfoMessageEventArgs>();
        conn.InfoMessage += (_, e) => captured.Add(e);

        using (var setup = conn.CreateCommand())
        {
            setup.CommandText = "create table t (a int)";
            _ = setup.ExecuteNonQuery();
        }
        using (var rename = conn.CreateCommand())
        {
            rename.CommandText = "exec sp_rename 'dbo.t.a', 'b', 'COLUMN'";
            _ = rename.ExecuteNonQuery();
        }

        HasCount(1, captured);
        AreEqual("Caution: Changing any part of an object name could break scripts and stored procedures.", captured[0].Message);
        var error = captured[0].Errors[0];
        AreEqual(15477, error.Number);
        // Severity 10 arrives as class 0 (probed 2026-09-23).
        AreEqual<byte>(0, error.Class);
        AreEqual<byte>(1, error.State);
        // Raised from line 801 of sp_rename itself (probed 2026-09-26).
        AreEqual(801, error.LineNumber);
        AreEqual("sp_rename", error.Procedure);
    }

    /// <summary>
    /// The NULL and <c>OBJECT</c> types rename any object in the schema
    /// namespace and any constraint, leaving a module's stored definition as
    /// it was (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void AnyObjectOrConstraint_Renames()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int constraint pk_t primary key, v int constraint df_t default 0 constraint ck_t check (v >= 0))",
            "create sequence dbo.s",
            "create view dbo.v as select 1 as a",
            "create procedure dbo.p as select 7",
            "create function dbo.f() returns int as begin return 1 end",
            "create synonym dbo.syn for dbo.t",
            "create trigger dbo.tr on t after insert as print 'x'");
        foreach (var (from, to) in new[] { ("s", "s2"), ("v", "v2"), ("p", "p2"), ("f", "f2"), ("syn", "syn2"), ("tr", "tr2"), ("pk_t", "pk_t2"), ("df_t", "df_t2"), ("ck_t", "ck_t2") })
            _ = sim.ExecuteNonQuery($"exec sp_rename 'dbo.{from}', '{to}', 'OBJECT'");
        AreEqual(9, sim.ExecuteScalar("select count(*) from sys.objects where name in ('s2','v2','p2','f2','syn2','tr2','pk_t2','df_t2','ck_t2')"));
        AreEqual(7, sim.ExecuteScalar("exec p2"));
        AreEqual("create procedure dbo.p as select 7", sim.ExecuteScalar("select definition from sys.sql_modules where object_id = object_id('p2')"));
    }

    [TestMethod]
    public void ObjectType_NotFound_Raises15248()
        => new Simulation().AssertSqlError("exec sp_rename 'dbo.nosuch', 'x', 'OBJECT'", 15248, "Either the parameter @objname is ambiguous or the claimed @objtype (OBJECT) is wrong.");

    [TestMethod]
    public void Recompile_AnswersForAnObject()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        sim.AssertSqlError("exec sp_recompile 'dbo.nosuch'", 15165, "Could not find object 'dbo.nosuch' or you do not have permission.");
        using var connection = sim.CreateDbConnection();
        connection.Open();
        var messages = new List<string>();
        connection.InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Message));
        using var command = connection.CreateCommand();
        command.CommandText = "exec sp_recompile '[dbo].[t]'";
        _ = command.ExecuteNonQuery();
        CollectionAssert.AreEqual(new[] { "Object '[dbo].[t]' was successfully marked for recompilation." }, messages);
    }

    /// <summary>
    /// A new name differing from the old in case alone renames the column,
    /// index or table itself — Django's <c>RenameField</c> to a new casing
    /// (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void CaseOnlyRename_RenamesItself()
        => AreEqual("FiElD IX_CASE R", new Simulation().ExecuteScalar("""
            create table r (id int primary key, field int, v int);
            create index ix_Case on r (v);
            exec sp_rename 'r.field', 'FiElD', 'COLUMN';
            exec sp_rename 'r.ix_Case', 'IX_CASE', 'INDEX';
            exec sp_rename 'r', 'R';
            select concat(
                (select name from sys.columns where object_id = object_id('r') and column_id = 2), ' ',
                (select name from sys.indexes where object_id = object_id('r') and index_id = 2), ' ',
                (select name from sys.tables where object_id = object_id('r')))
            """));

    // Probed 2027-01-01 against SQL Server 2025.
    [TestMethod]
    public void NullObjtype_TableLeaf_RenamesAKeyConstraint()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table r (id int not null constraint pk_r primary key, a int constraint uq_r unique, b int constraint ck_r check (b > 0))");
        _ = simulation.ExecuteNonQuery("exec sp_rename 'simulated.dbo.r.pk_r', 'pk_r2'; exec sp_rename 'r.uq_r', 'uq_r2'");
        AreEqual("ck_r,pk_r2,uq_r2", simulation.ExecuteScalar("select string_agg(name, ',') within group (order by name) from sys.objects where parent_object_id = object_id('r')"));
        AreEqual("pk_r2,uq_r2", simulation.ExecuteScalar("select string_agg(name, ',') within group (order by name) from sys.indexes where object_id = object_id('r')"));
        _ = simulation.AssertSqlError("exec sp_rename 'r.ck_r', 'ck_r2'", 15225);
        _ = simulation.AssertSqlError("exec sp_rename 'r.pk_r2', 'r'", 15335);
        _ = simulation.AssertSqlError("exec sp_rename 'r.pk_r2', 'ck_r', 'index'", 15335);
    }

    [TestMethod]
    public void NullObjtype_ColumnAndIndexOfOneName_Raises15248()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table r (a int, index a (a))");
        _ = simulation.AssertSqlError("exec sp_rename 'r.a', 'b'", 15248);
        _ = simulation.ExecuteNonQuery("exec sp_rename 'r.a', 'b', 'index'; exec sp_rename 'r.a', 'c'");
        AreEqual("c", simulation.ExecuteScalar("select name from sys.columns where object_id = object_id('r')"));
    }

    /// <summary>
    /// A view's column is renamed apart from its definition, which an
    /// <c>ALTER VIEW</c> or a refresh goes back to (probed 2027-01-01 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ViewColumn_Renames()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int, b int); insert t values (1, 2)");
        _ = simulation.ExecuteNonQuery("create view v as select a, b from t");
        _ = simulation.ExecuteNonQuery("create view w as select a from v");
        _ = simulation.ExecuteNonQuery("exec sp_rename 'dbo.v.a', 'x', 'COLUMN'; exec sp_rename 'v.b', 'a'");
        AreEqual("1 2", simulation.ExecuteScalar("select concat(x, ' ', a) from v"));
        AreEqual("x,a", simulation.ExecuteScalar("select string_agg(name, ',') within group (order by column_id) from sys.columns where object_id = object_id('v')"));
        AreEqual(2, simulation.ExecuteScalar("select a from w"));
        _ = simulation.ExecuteNonQuery("update v set x = 5 where a = 2; insert v (x, a) values (7, 8)");
        AreEqual("5 2, 7 8", simulation.ExecuteScalar("select string_agg(concat(a, ' ', b), ', ') within group (order by a) from t"));
        _ = simulation.AssertSqlError("exec sp_rename 'v.x', 'A', 'column'", 15335);
        _ = simulation.AssertSqlError("exec sp_rename 'v.b', 'c', 'column'", 15248);
        _ = simulation.ExecuteNonQuery("backup database simulated to disk = 'v.bak'; restore database copied from disk = 'v.bak' with move 'simulated' to 'copied.mdf', move 'simulated_log' to 'copied.ldf'");
        AreEqual("x,a", simulation.ExecuteScalar("use copied; select string_agg(name, ',') within group (order by column_id) from sys.columns where object_id = object_id('v')"));
        _ = simulation.ExecuteNonQuery("begin tran; exec sp_rename 'v.x', 'y', 'column'; rollback");
        AreEqual(5, simulation.ExecuteScalar("select x from v where a = 2"));
        _ = simulation.ExecuteNonQuery("exec sp_refreshview 'v'");
        AreEqual("a,b", simulation.ExecuteScalar("select string_agg(name, ',') within group (order by column_id) from sys.columns where object_id = object_id('v')"));
    }

    [TestMethod]
    public void ViewColumn_InUse_Msg15336()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int, b int, c int)");
        _ = simulation.ExecuteNonQuery("create view v with schemabinding as select a, b, c from dbo.t");
        _ = simulation.ExecuteNonQuery("create view w with schemabinding as select a from dbo.v");
        _ = simulation.ExecuteNonQuery("create unique clustered index ix on v (b)");
        _ = simulation.AssertSqlError("exec sp_rename 'v.a', 'x', 'column'", 15336);
        _ = simulation.ExecuteNonQuery("exec sp_rename 'v.b', 'y', 'column'; exec sp_rename 'simulated..v.c', 'x', 'column'");
        AreEqual("y", simulation.ExecuteScalar("select c.name from sys.index_columns i join sys.columns c on c.object_id = i.object_id and c.column_id = i.column_id where i.object_id = object_id('v')"));
        AreEqual(0, simulation.ExecuteScalar("select count(x) from v"));
    }

    /// <summary>A trigger's inserted and deleted keep the definition's names, and UPDATE() goes by the new one (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    public void ViewColumn_RenamedUnderATrigger()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int, b int); insert t values (1, 2); create table log (x int, y int)");
        _ = simulation.ExecuteNonQuery("create view v as select a, b from t");
        _ = simulation.ExecuteNonQuery("create trigger tr on v instead of insert, update as insert log select a, b from inserted");
        _ = simulation.ExecuteNonQuery("exec sp_rename 'v.b', 'bb', 'column'");
        _ = simulation.ExecuteNonQuery("insert v (a, bb) values (3, 4); update v set bb = 9");
        AreEqual("3 4, 1 9", simulation.ExecuteScalar("select string_agg(concat(x, ' ', y), ', ') within group (order by y) from log"));
        _ = simulation.AssertSqlError("alter trigger tr on v instead of insert as select bb from inserted", 207);
        _ = simulation.ExecuteNonQuery("alter trigger tr on v instead of update as if update(bb) insert log select b, 0 from inserted");
        _ = simulation.ExecuteNonQuery("update v set bb = 11");
        AreEqual(11, simulation.ExecuteScalar("select x from log where y = 0"));
    }

    /// <summary>An object is looked for in the current database alone (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("other.dbo.o", null, 15225)]
    [DataRow("other.dbo.o", "object", 15248)]
    [DataRow("other.dbo.pk_o", null, 15225)]
    [DataRow("other.dbo.o.a", null, 15225)]
    [DataRow("other.dbo.o.a", "column", 15248)]
    [DataRow("other.dbo.o.pk_o", "index", 15248)]
    [DataRow("other.dbo.o.a", "object", 15225)]
    [DataRow("other.dbo.r.a", null, 15333)]
    [DataRow("other.dbo.r.a", "column", 15333)]
    [DataRow("nosuch.dbo.r.ix_r", "index", 15333)]
    [DataRow("nosuch.dbo.r.ix_r", "statistics", 15333)]
    public void AnotherDatabase_IsRefused(string name, string? type, int number)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create database other");
        _ = simulation.ExecuteNonQuery("create table other.dbo.o (a int constraint pk_o primary key); create table r (a int, index ix_r (a))");
        _ = simulation.AssertSqlError($"exec sp_rename '{name}', 'x'" + (type is null ? "" : $", '{type}'"), number);
        AreEqual("o,pk_o", simulation.ExecuteScalar("select string_agg(name, ',') within group (order by name) from other.sys.objects where name in ('o', 'pk_o', 'x')"));
    }

    /// <summary>
    /// Without <c>@objtype</c>, a table.leaf name renames the table's column,
    /// else its index, and the collision message names the inferred kind in
    /// lower case where a passed <c>@objtype</c> is echoed as written (probed
    /// 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void NullObjtype_TableLeaf_RenamesColumnOrIndex()
        => AreEqual("a2 i9", new Simulation().ExecuteScalar("""
            create table r (id int primary key, a int);
            create index i1 on r (a);
            exec sp_rename 'r.a', 'a2';
            exec sp_rename 'dbo.r.i1', 'i9';
            select concat(col_name(object_id('r'), 2), ' ', (select name from sys.indexes where object_id = object_id('r') and index_id = 2))
            """));

    [TestMethod]
    [DataRow("exec sp_rename 'r.a', 'b'", "column")]
    [DataRow("exec sp_rename 'r', 's', 'Object'", "Object")]
    public void Collision_NamesTheKindAsPassedOrInferred(string rename, string kind)
    {
        var ex = new Simulation().AssertSqlError("create table r (a int, b int); create table s (id int); " + rename, 15335);
        AreEqual($"Error: The new name '{(kind == "column" ? "b" : "s")}' is already in use as a {kind} name and would cause a duplicate that is not permitted.", ex.Errors[0].Message);
        AreEqual(738, ex.Errors[0].LineNumber);
    }

    /// <summary>
    /// A column a computed column or a CHECK constraint reads can't be renamed
    /// (Msg 15336 from line 774), while a DEFAULT, an index key and either end
    /// of a foreign key rename freely; a computed column itself is Msg 4928
    /// from line 905, after the caution (probed 2026-09-30 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("r.pink")]
    [DataRow("r.w")]
    [DataRow("r.c")]
    [DataRow("dbo.r.t")]
    public void Column_ReadByComputedOrCheck_Raises15336(string column)
    {
        var ex = new Simulation().AssertSqlError(RenameDependencySetup + $"exec sp_rename '{column}', 'renamed', 'COLUMN'", 15336);
        AreEqual($"Object '{column}' cannot be renamed because the object participates in enforced dependencies.", ex.Errors[0].Message);
        AreEqual<byte>(16, ex.Errors[0].Class);
        AreEqual(774, ex.Errors[0].LineNumber);
        AreEqual("sp_rename", ex.Errors[0].Procedure);
    }

    [TestMethod]
    public void Column_DefaultIndexOrForeignKey_Renames()
        => AreEqual("id2 d2 k2 fkc2", new Simulation().ExecuteScalar(RenameDependencySetup + """
            exec sp_rename 'r.d', 'd2', 'COLUMN';
            exec sp_rename 'r.k', 'k2', 'COLUMN';
            exec sp_rename 'r.fkc', 'fkc2', 'COLUMN';
            exec sp_rename 'r.id', 'id2', 'COLUMN';
            select concat(col_name(object_id('r'), 1), ' ', col_name(object_id('r'), 6), ' ', col_name(object_id('r'), 7), ' ', col_name(object_id('r'), 8))
            """));

    [TestMethod]
    public void ComputedColumn_Raises4928AfterCaution()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(RenameDependencySetup);
        var ex = sim.AssertSqlError("exec sp_rename 'r.g', 'g2', 'COLUMN'", 4928);
        AreEqual("Cannot alter column 'g' because it is 'COMPUTED'.", ex.Errors[0].Message);
        AreEqual(905, ex.Errors[0].LineNumber);
        AreEqual("g", sim.ExecuteScalar("select col_name(object_id('r'), 4)"));
    }

    private const string RenameDependencySetup = """
        create table r (id int primary key, field int, pink int, g as pink + 1, c int check (c > 0), d int default 1, k int,
            fkc int references r (id), t int, u int, constraint ck2 check (t > u), w int, gw as w * 2 persisted);
        create index ix_k on r (k);

        """;

    /// <summary>A function or sequence a constraint or computed column uses keeps its name and schema (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("f1", "a int default dbo.f1()")]
    [DataRow("f2", "a int check (dbo.f2(a) = 1)")]
    [DataRow("f2", "a int, c as dbo.f2(a)")]
    [DataRow("s1", "a int default next value for s1")]
    [DataRow("s1", "a int default (1 + next value for dbo.s1)")]
    public void AnObjectAConstraintUses_StaysAsItIs(string name, string columns)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create schema zs", "create function f1() returns int as begin return 1 end", "create function f2(@a int) returns int as begin return 1 end", "create sequence s1 start with 1", $"create table t ({columns})");
        _ = simulation.AssertSqlError($"exec sp_rename '{name}', 'other'", 15336);
        _ = simulation.AssertSqlError($"alter schema zs transfer dbo.{name}", 15348);
        _ = simulation.ExecuteNonQuery($"drop table t; exec sp_rename '{name}', 'other'; alter schema zs transfer dbo.other");
    }
}
