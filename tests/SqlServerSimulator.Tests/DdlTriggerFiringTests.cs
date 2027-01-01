using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Firing behavior for database-scope DDL triggers: which statements raise
/// which event, the <c>EVENTDATA()</c> document a body reads, and the
/// nesting / atomicity / disable rules around the fire.
/// Storage + catalog projection live in <see cref="DdlTriggerTests"/>.
/// Probed against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class DdlTriggerFiringTests
{
    /// <summary>
    /// Audit table + a trigger logging one row per event it sees. Callers append
    /// the DDL batches that should fire it.
    /// </summary>
    private static Simulation NewLoggingSimulation(string eventDeclaration = "ddl_database_level_events")
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table ddl_log (id int identity primary key, ev nvarchar(200), obj nvarchar(200), doc nvarchar(max))",
            $"""
            create trigger tg on database for {eventDeclaration} as
            begin
                declare @e xml = eventdata();
                insert ddl_log (ev, obj, doc) values (
                    @e.value('(/EVENT_INSTANCE/EventType)[1]', 'nvarchar(200)'),
                    @e.value('(/EVENT_INSTANCE/ObjectName)[1]', 'nvarchar(200)'),
                    cast(@e as nvarchar(max)));
            end
            """);
        return sim;
    }

    [TestMethod]
    public void CreateTable_FiresTrigger_WithCreateTableEvent()
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery("create table t1 (a int)");
        AreEqual("CREATE_TABLE", sim.ExecuteScalar("select ev from ddl_log"));
        AreEqual("t1", sim.ExecuteScalar("select obj from ddl_log"));
    }

    [TestMethod]
    public void EventData_CarriesRealsElementShape()
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery("create table dbo.t1 (a int)");
        var document = (string)sim.ExecuteScalar("select doc from ddl_log")!;
        Assert.Contains("<EVENT_INSTANCE><EventType>CREATE_TABLE</EventType>", document);
        Assert.Contains("<ServerName>SIMULATED</ServerName>", document);
        Assert.Contains("<LoginName>sa</LoginName><UserName>dbo</UserName>", document);
        Assert.Contains("<DatabaseName>simulated</DatabaseName>", document);
        Assert.Contains("<SchemaName>dbo</SchemaName><ObjectName>t1</ObjectName><ObjectType>TABLE</ObjectType>", document);
        Assert.Contains("<CommandText>create table dbo.t1 (a int)</CommandText>", document);
        Assert.Contains("QUOTED_IDENTIFIER=\"ON\"", document);
    }

    [TestMethod]
    public void EventData_EscapesMarkupInCommandText()
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery("create table t1 (a int, constraint ck check (a > 0))");
        Assert.Contains("a &gt; 0", (string)sim.ExecuteScalar("select doc from ddl_log")!);
    }

    [TestMethod]
    public void EventData_OutsideTrigger_IsNull()
        => IsTrue(new Simulation().ExecuteScalar("select eventdata()") is null or DBNull);

    [TestMethod]
    public void Body_SeesTheCompletedChange()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches(
            "create table seen (present int)",
            """
            create or alter trigger tg on database for create_table as
            begin
                declare @e xml = eventdata();
                declare @n nvarchar(200) = @e.value('(/EVENT_INSTANCE/ObjectName)[1]', 'nvarchar(200)');
                if @n <> 'seen' insert seen values (case when object_id(@n) is null then 0 else 1 end);
            end
            """,
            "create table t1 (a int)");
        AreEqual(1, sim.ExecuteScalar("select present from seen"));
    }

    [TestMethod]
    public void GroupDeclaration_ExpandsToItsLeafEvents()
    {
        var sim = NewLoggingSimulation("ddl_table_events");
        sim.ExecuteBatches(
            "create table t1 (a int)",
            "alter table t1 add b int",
            "create view v1 as select a from t1",
            "drop table t1");
        AreEqual("CREATE_TABLE,ALTER_TABLE,DROP_TABLE", sim.ExecuteScalar(
            "select string_agg(ev, ',') within group (order by id) from ddl_log"));
    }

    [TestMethod]
    public void IndividualEventDeclaration_IgnoresOtherEvents()
    {
        var sim = NewLoggingSimulation("create_table");
        sim.ExecuteBatches("create table t1 (a int)", "drop table t1");
        AreEqual(1, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    [TestMethod]
    public void IndexAndTriggerEvents_CarryTargetObject()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches(
            "create table t1 (a int)",
            "create index ix1 on t1 (a)",
            "create trigger tr1 on t1 after insert as select 1");
        AreEqual("CREATE_INDEX", sim.ExecuteScalar("select ev from ddl_log where obj = 'ix1'"));
        Assert.Contains(
            "<ObjectType>INDEX</ObjectType><TargetObjectName>t1</TargetObjectName><TargetObjectType>TABLE</TargetObjectType>",
            (string)sim.ExecuteScalar("select doc from ddl_log where obj = 'ix1'")!);
        AreEqual("CREATE_TRIGGER", sim.ExecuteScalar("select ev from ddl_log where obj = 'tr1'"));
    }

    [TestMethod]
    public void PrincipalEvents_OmitSchemaName()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches("create user u1 without login", "create role r1");
        AreEqual("CREATE_USER,CREATE_ROLE", sim.ExecuteScalar(
            "select string_agg(ev, ',') within group (order by id) from ddl_log"));
        Assert.DoesNotContain("SchemaName", (string)sim.ExecuteScalar("select doc from ddl_log where obj = 'u1'")!);
        Assert.Contains("<ObjectType>SQL USER</ObjectType>", (string)sim.ExecuteScalar("select doc from ddl_log where obj = 'u1'")!);
    }

    [TestMethod]
    public void SelectInto_RaisesCreateTable_TempTableDoesNot()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches(
            "create table src (a int)",
            "select a into copied from src",
            "create table #scratch (a int)");
        AreEqual("src,copied", sim.ExecuteScalar("select string_agg(obj, ',') within group (order by id) from ddl_log"));
    }

    [TestMethod]
    public void SpRename_RaisesRenameEvent()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches("create table t1 (a int)", "exec sp_rename 't1', 't2'");
        AreEqual("RENAME", sim.ExecuteScalar("select ev from ddl_log where obj = 't1' and ev = 'RENAME'"));
    }

    [TestMethod]
    public void DropList_RaisesOneEventPerName_EachCarryingTheWholeStatement()
    {
        var sim = NewLoggingSimulation("drop_table");
        sim.ExecuteBatches("create table d1 (a int)", "create table d2 (a int)", "drop table d1, d2");
        AreEqual("d1,d2", sim.ExecuteScalar("select string_agg(obj, ',') within group (order by id) from ddl_log"));
        AreEqual(2, sim.ExecuteScalar("select count(*) from ddl_log where doc like '%<CommandText>drop table d1, d2</CommandText>%'"));
    }

    [TestMethod]
    public void FailedDdl_RaisesNoEvent()
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery("create table t1 (a int)");
        _ = sim.AssertSqlError("create table t1 (a int)", 2714);
        AreEqual(1, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    [TestMethod]
    public void SkippedBranchDdl_RaisesNoEvent()
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery("if 1 = 0 create table t1 (a int)");
        AreEqual(0, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    [TestMethod]
    public void BodyThrow_PropagatesAndUndoesTheBodysOwnWrites()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table ddl_log (note nvarchar(50))",
            """
            create trigger tg on database for create_table as
            begin
                insert ddl_log values ('before');
                throw 51000, 'vetoed', 1;
            end
            """);
        var error = sim.AssertSqlError("create table t1 (a int)", 51000);
        AreEqual("tg", error.Procedure);
        AreEqual(0, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    [TestMethod]
    public void BodySwallowedError_StillAbortsWithMsg3616()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table ddl_log (note nvarchar(50))",
            """
            create trigger tg on database for create_table as
            begin
                begin try throw 51000, 'caught', 1; end try begin catch insert ddl_log values ('swallowed'); end catch
            end
            """);
        // The caught error doomed the unit, so the CATCH's write is Msg 3930
        // (probed 2026-10-04 against SQL Server 2025).
        _ = sim.AssertSqlError("create table t1 (a int)", 3930);
        AreEqual(0, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    [TestMethod]
    public void DisabledTrigger_DoesNotFire_AndReEnableRestores()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches(
            "disable trigger tg on database",
            "create table t1 (a int)");
        AreEqual(0, sim.ExecuteScalar("select count(*) from ddl_log"));
        IsTrue((bool)sim.ExecuteScalar("select is_disabled from sys.triggers where name = 'tg'")!);
        sim.ExecuteBatches("enable trigger tg on database", "create table t2 (a int)");
        AreEqual(1, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    [TestMethod]
    public void DisableTriggerAll_OnDatabase_SuppressesEveryDdlTrigger()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches("disable trigger all on database", "create table t1 (a int)");
        AreEqual(0, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    [TestMethod]
    public void NestedDdl_FiresAnotherTrigger_AtDepthTwo()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table ddl_log (id int identity primary key, note nvarchar(100))",
            """
            create trigger tg_table on database for create_table as
            begin
                declare @e xml = eventdata();
                if @e.value('(/EVENT_INSTANCE/ObjectName)[1]', 'nvarchar(200)') = 'seed'
                    exec ('create view nested_v as select 1 as c');
            end
            """,
            """
            create trigger tg_view on database for create_view as
            begin
                insert ddl_log (note) values ('view nest=' + cast(trigger_nestlevel() as varchar(10)));
            end
            """,
            "create table seed (a int)");
        AreEqual("view nest=2", sim.ExecuteScalar("select note from ddl_log"));
    }

    [TestMethod]
    public void SelfRecursion_IsSuppressed()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table ddl_log (id int identity primary key, note nvarchar(100))",
            """
            create trigger tg on database for create_table as
            begin
                declare @lvl int = trigger_nestlevel();
                insert ddl_log (note) values ('nest=' + cast(@lvl as varchar(10)));
                declare @sql nvarchar(200) = N'create table rr' + cast(@lvl as nvarchar(10)) + N' (z int)';
                if @lvl < 5 exec (@sql);
            end
            """,
            "create table seed (a int)");
        AreEqual(1, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    [TestMethod]
    public void SecondBodyThrow_RollsBackTheFirstBodysWrites()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table ddl_log (note nvarchar(50))",
            "create trigger tg_a on database for create_table as insert ddl_log values ('a')",
            "create trigger tg_b on database for create_table as throw 51000, 'veto', 1");
        _ = sim.AssertSqlError("create table t1 (a int)", 51000);
        AreEqual(0, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    [TestMethod]
    public void BodySelect_BecomesTheStatementsResultSet()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create trigger tg on database for create_table as select 42 as answer");
        using var connection = sim.CreateOpenConnection();
        using var command = connection.CreateCommand("create table t1 (a int)");
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(42, reader.GetInt32(0));
    }

    /// <summary>
    /// How much source <c>CommandText</c> carries depends on the statement's
    /// kind: a table, index or statistics statement its own tokens; a principal,
    /// permission, sequence, synonym, type or partition-scheme statement
    /// everything up to the next statement; a module the whole batch.
    /// </summary>
    [TestMethod]
    [DataRow("create table t1 (a int);\nselect 1;", "create table t1 (a int)")]
    [DataRow("create table t1 (a int);\ncreate statistics st on t1 (a) with fullscan;\n", "create statistics st on t1 (a) with fullscan")]
    [DataRow("create user u1 without login;   \n\n  select 1;", "create user u1 without login;   \n\n  ")]
    [DataRow("create user u1 without login; create role r1;\n", "create role r1;\n")]
    [DataRow("create user u1 without login\n", "create user u1 without login\n")]
    [DataRow("create user u1 without login;\ndrop user u1;\n", "drop user u1")]
    [DataRow("create sequence sq; drop sequence sq;", "drop sequence sq")]
    [DataRow("create type ty from int; drop type ty;", "drop type ty;")]
    [DataRow("create table t1 (a int); create synonym sy for t1 -- c\n;", "create synonym sy for t1 -- c\n;")]
    [DataRow("\n-- header\ncreate view v as select 1 a;\n", "\n-- header\ncreate view v as select 1 a;\n")]
    [DataRow("create or alter procedure p as select 1\n\n", "create or alter procedure p as select 1\n\n")]
    public void EventData_CommandTextExtent(string batch, string expected)
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery(batch);
        AreEqual(expected, sim.ExecuteScalar(
            "select top (1) cast(doc as xml).value('(/EVENT_INSTANCE/TSQLCommand/CommandText)[1]', 'nvarchar(max)') from ddl_log order by id desc"));
    }

    [TestMethod]
    [Description("A database trigger's CREATE / ALTER event carries an empty SchemaName and the database as its target.")]
    public void CreateTriggerOnDatabase_TargetsTheDatabase()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches("create trigger t2 on database for create_table as select 1");
        var document = (string)sim.ExecuteScalar("select doc from ddl_log where ev = 'CREATE_TRIGGER'")!;
        Assert.Contains("<SchemaName/><ObjectName>t2</ObjectName><ObjectType>TRIGGER</ObjectType><TargetObjectName/><TargetObjectType>Database</TargetObjectType>", document);
    }

    [TestMethod]
    [Description("UPDATE STATISTICS fires with the table as its target; a trailing comment stays out of CommandText.")]
    public void UpdateStatistics_TargetsTheTable()
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery("create table dbo.t1 (a int)");
        _ = sim.ExecuteNonQuery("update statistics dbo.t1 -- trailing");
        var document = (string)sim.ExecuteScalar("select doc from ddl_log where ev = 'UPDATE_STATISTICS'")!;
        Assert.Contains("<TargetObjectName>t1</TargetObjectName><TargetObjectType>TABLE</TargetObjectType>", document);
        Assert.Contains("<CommandText>update statistics dbo.t1</CommandText>", document);
    }

    [TestMethod]
    [Description("Renaming a column names its table as the target.")]
    public void RenameColumn_TargetsTheTable()
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery("create table dbo.t1 (a int)");
        _ = sim.ExecuteNonQuery("exec sp_rename 'dbo.t1.a', 'b', 'COLUMN'");
        var document = (string)sim.ExecuteScalar("select doc from ddl_log where ev = 'RENAME'")!;
        Assert.Contains("<TargetObjectName>t1</TargetObjectName><TargetObjectType>TABLE</TargetObjectType><NewObjectName>b</NewObjectName><Parameters><Param>dbo.t1.a</Param><Param>b</Param><Param>COLUMN</Param></Parameters>", document);
    }

    /// <summary>
    /// A rename's event carries the new name and the procedure's arguments
    /// after the target pair, an omitted <c>@objtype</c> as an empty element
    /// (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void RenameObject_CarriesNewNameAndParameters()
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery("create table dbo.t1 (a int)");
        _ = sim.ExecuteNonQuery("exec sp_rename @objname = 'dbo.t1', @newname = 't2'");
        var document = (string)sim.ExecuteScalar("select doc from ddl_log where ev = 'RENAME'")!;
        Assert.Contains("<TargetObjectName/><TargetObjectType/><NewObjectName>t2</NewObjectName><Parameters><Param>dbo.t1</Param><Param>t2</Param><Param/></Parameters><TSQLCommand>", document);
    }

    /// <summary>
    /// A schema's create and drop events name its owner after
    /// <c>ObjectType</c>, and a transfer reports the moved object's own kind
    /// (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void SchemaEvents_NameTheOwnerAndTheTransferredKind()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches(
            "create role r",
            "create schema s1",
            "create schema s2 authorization r",
            "create synonym dbo.syn for dbo.ddl_log",
            "alter schema s1 transfer dbo.syn",
            "create table dbo.t (a int)",
            "alter schema s1 transfer dbo.t",
            "drop schema s2");
        AreEqual("dbo|r|SYNONYM|TABLE|r", sim.ExecuteScalar("""
            select string_agg(iif(ev = 'ALTER_SCHEMA', x.value('(/EVENT_INSTANCE/ObjectType)[1]', 'sysname'), x.value('(/EVENT_INSTANCE/OwnerName)[1]', 'sysname')), '|') within group (order by id)
            from ddl_log cross apply (select cast(doc as xml) x) d where ev in ('CREATE_SCHEMA', 'ALTER_SCHEMA', 'DROP_SCHEMA')
            """));
    }

    /// <summary>
    /// A DDL trigger's body sends its rows between the firing statement's
    /// neighbors as a reader reads them (probed 2026-10-19 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    public void BodySelect_ReachesTheReaderBetweenItsNeighbors()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create trigger trg on database for create_table as select 'fired' f");
        using var reader = sim.ExecuteReader("select 'before' z; create table x (a int); select 'after' o");
        var read = new List<string>();
        do
        {
            while (reader.Read())
                read.Add(reader.GetString(0));
        }
        while (reader.NextResult());
        AreEqual("before|fired|after", string.Join("|", read));
    }

    /// <summary>
    /// An error a DDL trigger throws on CREATE SCHEMA, a ROLLBACK's Msg 3609
    /// included, takes the statement's Msg 2759 after it, which is what a TRY
    /// catches, while a RAISERROR the trigger goes on past adds none (probed
    /// 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void TriggerErrorOnCreateSchema_TakesMsg2759()
    {
        var raising = new Simulation();
        raising.ExecuteBatches("create trigger tr on database for create_schema as raiserror('no', 16, 1)");
        AreEqual(2759, raising.ExecuteScalar("begin try exec('create schema s') end try begin catch select error_number() end catch"));
        var rolling = new Simulation();
        rolling.ExecuteBatches("create trigger tr on database for create_schema as rollback");
        var ex = rolling.AssertSqlError("create schema s", 3609);
        AreEqual("3609|2759", string.Join("|", ex.Errors.Select(static e => e.Number)));
    }

    /// <summary>Each kind of index raises its own event, and ALL names none (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    public void IndexEvents_NameTheirKind()
    {
        var sim = NewLoggingSimulation();
        sim.ExecuteBatches(
            "create table t1 (id int not null constraint pk primary key, x xml, g geometry, j json, a int)",
            "create primary xml index px on t1 (x)",
            "create spatial index sg on t1 (g) with (bounding_box = (0, 0, 10, 10))",
            "create json index ji on t1 (j)",
            "alter index all on t1 rebuild",
            "drop index sg on t1");
        AreEqual("CREATE_TABLE:t1,CREATE_XML_INDEX:px,CREATE_SPATIAL_INDEX:sg,CREATE_JSON_INDEX:ji,ALTER_INDEX:,DROP_INDEX:sg", sim.ExecuteScalar(
            "select string_agg(concat(ev, ':', obj), ',') within group (order by id) from ddl_log"));
        Assert.Contains(
            "<ObjectType>SPATIAL INDEX</ObjectType><TargetObjectName>t1</TargetObjectName><TargetObjectType>TABLE</TargetObjectType>",
            (string)sim.ExecuteScalar("select doc from ddl_log where ev = 'CREATE_SPATIAL_INDEX'")!);
    }

    /// <summary>Nothing done to a temp table, local or global, raises an event (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    public void TempTables_RaiseNothing()
    {
        var sim = NewLoggingSimulation();
        _ = sim.ExecuteNonQuery("create table #t (a int, b int); create index ix on #t (a); alter index ix on #t rebuild; create statistics st on #t (b); update statistics #t; drop index ix on #t; alter table #t add c int; truncate table #t; drop table #t; create table ##t (a int); alter table ##t add b int; drop table ##t");
        AreEqual(0, sim.ExecuteScalar("select count(*) from ddl_log"));
    }

    /// <summary>
    /// A system procedure that changes a definition raises the event its
    /// statement would, its arguments after it, and one that only binds a
    /// module again raises none (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void SystemProcedureEvents()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t1 (a int, b varchar(max)); create statistics st on t1 (a)",
            "create type ty from int",
            "create trigger tr1 on t1 after insert as return",
            "create view v1 as select a from t1",
            "create table ddl_log (id int identity, ev varchar(50), doc nvarchar(max))",
            "create trigger logging on database for ddl_database_level_events as insert ddl_log select eventdata().value('(/EVENT_INSTANCE/EventType)[1]', 'varchar(50)'), cast(eventdata() as nvarchar(max))",
            "exec sp_rename 'ty', 'ty2', 'userdatatype'",
            "exec sp_rename 't1.st', 'st2', 'statistics'",
            "exec sp_settriggerorder 'tr1', 'First', 'INSERT'",
            "exec sp_settriggerorder 'logging', 'First', 'CREATE_TABLE', 'DATABASE'",
            "exec sp_tableoption 't1', 'large value types out of row', 1",
            "exec sp_refreshview 'v1'",
            "exec sp_refreshsqlmodule 'tr1'",
            "exec sp_refreshsqlmodule 'logging', 'DATABASE_DDL_TRIGGER'");
        AreEqual("RENAME,RENAME,ALTER_TRIGGER,ALTER_TRIGGER,ALTER_TABLE", sim.ExecuteScalar("select string_agg(ev, ',') within group (order by id) from ddl_log"));
        string Document(int id) => (string)sim.ExecuteScalar($"select doc from ddl_log where id = {id}")!;
        Assert.Contains("<ObjectName>ty</ObjectName><ObjectType>TYPE</ObjectType><TargetObjectName/><TargetObjectType/><NewObjectName>ty2</NewObjectName>", Document(1));
        Assert.Contains("<ObjectName>st2</ObjectName><ObjectType>STATISTICS</ObjectType><TargetObjectName>t1</TargetObjectName><TargetObjectType>TABLE</TargetObjectType><NewObjectName>st2</NewObjectName>", Document(2));
        Assert.Contains("<SchemaName>dbo</SchemaName><ObjectName>tr1</ObjectName><ObjectType>TRIGGER</ObjectType><TargetObjectName>t1</TargetObjectName><TargetObjectType>TABLE</TargetObjectType><Parameters><Param>tr1</Param><Param>first</Param><Param>insert</Param><Param/></Parameters>", Document(3));
        Assert.Contains("<SchemaName/><ObjectName>logging</ObjectName><ObjectType>TRIGGER</ObjectType><TargetObjectName/><TargetObjectType/><Parameters><Param>logging</Param><Param>first</Param><Param>create_table</Param><Param>DATABASE</Param></Parameters>", Document(4));
        Assert.Contains("<ObjectName>t1</ObjectName><ObjectType>TABLE</ObjectType><Parameters><Param>t1</Param><Param>large value types out of row</Param><Param>1</Param></Parameters>", Document(5));
        _ = sim.AssertSqlError("exec sp_refreshsqlmodule 'logging', 'OBJECT'", 15165);
    }

    /// <summary>A constraint renamed to its own name in another case is renamed, and the event of a trigger's order spells its order and statement in lowercase (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    public void SystemProcedureEventSpelling()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table log (e nvarchar(max)); create table t (a int constraint pk primary key)",
            "create trigger tr on t for insert as select 1",
            "create trigger ev on database for alter_trigger, rename as insert log select cast(eventdata().query('//Parameters') as nvarchar(max))",
            "exec sp_rename 'pk', 'PK'; exec sp_settriggerorder 'tr', 'First', 'INSERT'");
        Assert.AreEqual("PK", simulation.ExecuteScalar("select name from sys.key_constraints"));
        Assert.AreEqual(
            "<Parameters><Param>pk</Param><Param>PK</Param><Param/></Parameters>,<Parameters><Param>tr</Param><Param>first</Param><Param>insert</Param><Param/></Parameters>",
            simulation.ExecuteScalar("select string_agg(e, ',') from log"));
    }
}
