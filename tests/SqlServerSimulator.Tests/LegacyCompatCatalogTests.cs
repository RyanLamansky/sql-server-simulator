using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Tests for the legacy SQL-Server-2000 compatibility views (<c>sysobjects</c>
/// / <c>sysusers</c>) and <c>sys.system_objects</c> — the surface SSMS's
/// Database-Properties dialog reaches. <c>sysobjects</c> / <c>sysusers</c>
/// resolve unqualified (probe-confirmed against SQL Server 2025: bare
/// <c>sysobjects</c> works, bare <c>objects</c> raises Msg 208) and track live
/// metadata (<c>id = object_id</c>, <c>uid = schema_id</c>, joining
/// <c>sysusers.uid = principal_id</c>). <c>sys.system_objects</c> is a
/// projection of what the simulator models.
/// </summary>
[TestClass]
public sealed class LegacyCompatCatalogTests
{
    [TestMethod]
    public void Sysobjects_ResolvesUnqualified_TracksCreatedTable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int not null primary key)");
        AreEqual(
            sim.ExecuteScalar<int>("select object_id('t')"),
            sim.ExecuteScalar<int>("select id from sysobjects where name = 't'"));
        AreEqual(1, sim.ExecuteScalar<int>("select cast(uid as int) from sysobjects where name = 't'"));
        AreEqual("U ", (string?)sim.ExecuteScalar("select type from sysobjects where name = 't'"));
    }

    [TestMethod]
    public void Sysobjects_TracksCreatedProcedure_WithProcTypeCode()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p1 as select 1");
        AreEqual("P ", (string?)sim.ExecuteScalar("select type from sysobjects where name = 'p1'"));
    }

    [TestMethod]
    public void Sysobjects_ProjectsPrimaryKeyConstraint_WithLegacyKCode()
        => AreEqual("K ", (string?)new Simulation().ExecuteScalar("""
            create table t (id int not null constraint pk_t primary key);
            select type from sysobjects where name = 'pk_t'
            """));

    [TestMethod]
    public void Sysusers_HasDbo_AtSchemaIdOne_AsSqlUser()
    {
        var sim = new Simulation();
        AreEqual(1, sim.ExecuteScalar<int>("select cast(uid as int) from sysusers where name = 'dbo'"));
        AreEqual(1, sim.ExecuteScalar<int>("select issqluser from sysusers where name = 'dbo'"));
    }

    [TestMethod]
    public void Sysobjects_JoinsSysusers_OnUid_ForCreatedTable()
        => AreEqual("dbo", (string?)new Simulation().ExecuteScalar("""
            create table t (id int not null primary key);
            select su.name from sysobjects so
            inner join sysusers su on so.uid = su.uid
            where so.name = 't' and so.type = 'U '
            """));

    /// <summary>
    /// SSMS's aggregate-function enumeration (harvested verbatim, minus the
    /// three-part db qualifiers): joins <c>sysobjects</c> → <c>sysusers</c> →
    /// <c>INFORMATION_SCHEMA.ROUTINES</c> on <c>SPECIFIC_NAME</c> and filters
    /// <c>type = N'AF'</c>. No CLR aggregates are modeled, so it must return
    /// zero rows cleanly — even with a scalar function present so the ROUTINES
    /// join is exercised.
    /// </summary>
    [TestMethod]
    public void AggregateFunctionEnumeration_ReturnsZeroRows()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function f1 (@x int) returns int as begin return @x end");
        using var reader = sim.ExecuteReader("""
            SELECT su.name, so.name, isr.DATA_TYPE
            FROM sysobjects so
            INNER JOIN sysusers su ON so.uid = su.uid
            INNER JOIN INFORMATION_SCHEMA.ROUTINES isr ON so.name = isr.SPECIFIC_NAME
            WHERE so.type = N'AF'
            """);
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void InformationSchemaRoutines_ExposesSpecificName_MatchingRoutineName()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p1 as select 1");
        AreEqual("p1", (string?)sim.ExecuteScalar(
            "select SPECIFIC_NAME from INFORMATION_SCHEMA.ROUTINES where ROUTINE_NAME = 'p1'"));
    }

    [TestMethod]
    public void SystemObjects_ListsCatalogViews()
        => IsGreaterThanOrEqualTo(1, new Simulation().ExecuteScalar<int>(
            "select count(*) from sys.system_objects where name = N'tables'"));

    [TestMethod]
    public void SystemObjects_ListsModeledSystemProcedures()
        => AreEqual(1, new Simulation().ExecuteScalar<int>(
            "select count(*) from sys.system_objects where name = N'sp_executesql'"));

    /// <summary>
    /// The Database-Properties vardecimal batch, which looks for
    /// <c>sp_db_vardecimal_storage_format</c> before it inserts what the
    /// procedure reports: every user database has it on.
    /// </summary>
    [TestMethod]
    public void VardecimalProbe_ReadsStorageAsOn()
        => AreEqual(1, new Simulation().ExecuteScalar<int>("""
            create table #tmp_vardec (dbname sysname null, vardecimal_enabled varchar(3) null)
            if exists (select o.object_id from sys.system_objects o where o.name = N'sp_db_vardecimal_storage_format')
            begin
              insert into #tmp_vardec exec sys.sp_db_vardecimal_storage_format
            end
            select cast(case when vardec.vardecimal_enabled = 'ON' then 1 else 0 end as int) as IsVarDecimalStorageFormatEnabled
            from master.sys.databases as dtb
            left outer join #tmp_vardec as vardec on dtb.database_id = db_id(vardec.dbname)
            where dtb.name = db_name()
            """));

    /// <summary>
    /// master.dbo.spt_values type 'E' number 1 (the WINDOWS/NT row) carries
    /// low = 8192 — SMO's Table space math reads it as the page size
    /// (<c>@PageSize = v.low / 1024.0</c> → 8 KB).
    /// </summary>
    [TestMethod]
    public void SptValues_TypeE_PageSizeRow()
        => AreEqual(8192, new Simulation().ExecuteScalar<int>(
            "select low from master.dbo.spt_values where type = 'E' and number = 1"));

    /// <summary>
    /// The type 'P' power-of-2 helper: 2048 rows (number 0..2047) with
    /// low = number / 8 + 1, high = 1 &lt;&lt; (number % 8), name NULL.
    /// </summary>
    [TestMethod]
    public void SptValues_TypeP_PowerOfTwoRows()
    {
        var sim = new Simulation();
        AreEqual(2048, sim.ExecuteScalar<int>("select count(*) from master.dbo.spt_values where type = 'P'"));
        // number 10 → low = 2, high = 4, name NULL.
        using var reader = sim.ExecuteReader(
            "select low, high, name from master.dbo.spt_values where type = 'P' and number = 10");
        IsTrue(reader.Read());
        AreEqual(2, reader.GetInt32(0));
        AreEqual(4, reader.GetInt32(1));
        IsTrue(reader.IsDBNull(2));
        // Formula holds across the whole range: no row violates low/high.
        AreEqual(0, sim.ExecuteScalar<int>("""
            select count(*) from master.dbo.spt_values
            where type = 'P' and (low <> number / 8 + 1 or high <> power(2, number % 8))
            """));
    }

    /// <summary>
    /// Only the two type codes SMO / SSMS actually reference are modeled: 'E'
    /// (4 rows) and 'P' (2048 rows), for 2052 total. The other ~27 codes a live
    /// master carries are deliberately omitted.
    /// </summary>
    [TestMethod]
    public void SptValues_ModelsOnlyReferencedTypeCodes()
    {
        var sim = new Simulation();
        AreEqual(2052, sim.ExecuteScalar<int>("select count(*) from master.dbo.spt_values"));
        AreEqual(2, sim.ExecuteScalar<int>("select count(distinct type) from master.dbo.spt_values"));
        AreEqual(4, sim.ExecuteScalar<int>("select count(*) from master.dbo.spt_values where type = 'E'"));
    }

    /// <summary>
    /// spt_values is a master.dbo compatibility table: the unqualified /
    /// <c>dbo.</c>-qualified forms bind only when master is the current database.
    /// From a user database the unqualified name raises Msg 208, while the
    /// 3-part <c>master.dbo.spt_values</c> resolves from anywhere.
    /// </summary>
    [TestMethod]
    public void SptValues_UnqualifiedResolvesOnlyInMaster()
    {
        // From the default user database, bare spt_values is invalid.
        _ = new Simulation().AssertSqlError("select count(*) from spt_values", 208);
        // Switching to master, the unqualified name resolves.
        AreEqual(2052, new Simulation().ExecuteScalar<int>("use master; select count(*) from spt_values"));
    }

    /// <summary>The check older scripts drop a temp table by, which found none in <c>tempdb..sysobjects</c> (probed 2026-12-29 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("tempdb..sysobjects where id = object_id('tempdb..#t')")]
    [DataRow("tempdb.dbo.sysobjects where id = object_id(N'tempdb..#t') and xtype = 'U'")]
    [DataRow("tempdb..sysobjects where name like '#t[_]%' and type = 'U'")]
    [DataRow("tempdb.sys.objects where object_id = object_id('tempdb..#t')")]
    public void TempTable_IsFoundAndDropped(string check)
    {
        using var connection = new Simulation().CreateOpenConnection();
        for (var run = 0; run < 2; run++)
        {
            _ = connection.CreateCommand($"if exists (select * from {check}) drop table #t").ExecuteNonQuery();
            _ = connection.CreateCommand("create table #t (a int not null primary key, b int default 1 check (b > 0), c int unique)").ExecuteNonQuery();
            AreEqual(1, connection.CreateCommand($"select count(*) from {check}").ExecuteScalar());
        }
    }

    /// <summary>A temp table's constraints are numbered in <c>tempdb</c> with it, where the session's database numbered them and one could have the table's id.</summary>
    [TestMethod]
    public void TempTableConstraints_HaveIdsOfTheirOwn()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table #t (a int not null primary key, b int default 1 check (b > 0), c int unique)").ExecuteNonQuery();
        _ = connection.CreateCommand("alter table #t add d int not null default 2 check (d > 0) unique; create table #u (a int not null)").ExecuteNonQuery();
        _ = connection.CreateCommand("alter table #u add constraint pu primary key (a); alter table #u add constraint cu check (a > 0); alter table #u add constraint du default 3 for a").ExecuteNonQuery();
        AreEqual(12, connection.CreateCommand("select count(distinct object_id) from tempdb.sys.objects where name like '#[tu]%' or parent_object_id in (object_id('tempdb..#t'), object_id('tempdb..#u'))").ExecuteScalar());
        AreEqual("C D PK UQ", connection.CreateCommand("select string_agg(rtrim(xtype), ' ') within group (order by xtype) from (select distinct xtype from tempdb..sysobjects where parent_obj = object_id('tempdb..#t')) x").ExecuteScalar());
    }

    /// <summary>A session sees its own temp tables in <c>tempdb</c> whoever it is, and the global ones, but no other session's.</summary>
    [TestMethod]
    public void TempTable_IsFoundByALoginWithNoRights()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create login app with password = 'S3cret!Pass'; create user app for login app");
        using var other = simulation.CreateOpenConnection();
        _ = other.CreateCommand("create table #theirs (a int); create table ##all (a int)").ExecuteNonQuery();
        using var connection = simulation.CreateDbConnection();
        connection.ConnectionString = "User ID=app;Password=S3cret!Pass";
        connection.Open();
        for (var run = 0; run < 2; run++)
            _ = connection.CreateCommand("if object_id('tempdb..#t') is not null drop table #t; create table #t (a int not null primary key, b int default 1)").ExecuteNonQuery();
        _ = connection.CreateCommand("if exists (select * from tempdb..sysobjects where id = object_id('tempdb..#t')) drop table #t; create table #t (a int not null primary key, b int default 1)").ExecuteNonQuery();
        AreEqual("##all #t DF PK", connection.CreateCommand("select string_agg(case when left(name, 2) in ('PK', 'DF', '#t') then left(name, 2) else name end, ' ') within group (order by name) from tempdb.sys.objects where create_date > '2000' and (name like '#%' or parent_object_id <> 0)").ExecuteScalar());
        AreEqual(2, connection.CreateCommand("select count(*) from tempdb.information_schema.columns where table_name like '#t%'").ExecuteScalar());
    }

    /// <summary>
    /// A temp table is no securable: whoever can name it may index it, gather
    /// its statistics and describe it, but not another session's.
    /// </summary>
    [TestMethod]
    [DataRow("create index ix on #t (b)")]
    [DataRow("create unique index ux on #t (a, b); alter index ux on #t rebuild; drop index ux on #t")]
    [DataRow("create statistics st on #t (b); update statistics #t; drop statistics #t.st")]
    [DataRow("alter index all on #t reorganize; alter table #t rebuild")]
    [DataRow("exec tempdb..sp_help '#t'; exec tempdb..sp_helpindex '#t'; exec tempdb..sp_helpconstraint '#t'; exec tempdb..sp_spaceused '#t'")]
    [DataRow("create index ig on ##all (a); create table ##mine (a int); create index im on ##mine (a); drop table ##mine")]
    [DataRow("exec ('create table #u (a int); create index iu on #u (a)')")]
    [DataRow("if object_name(object_id('tempdb..#t'), db_id('tempdb')) is null raiserror('no name', 16, 1)")]
    public void TempTable_IsItsMakersToChange(string statements)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create login app with password = 'S3cret!Pass'; create user app for login app");
        using var other = simulation.CreateOpenConnection();
        _ = other.CreateCommand("create table ##all (a int); create table #theirs (a int)").ExecuteNonQuery();
        using var connection = simulation.CreateDbConnection();
        connection.ConnectionString = "User ID=app;Password=S3cret!Pass";
        connection.Open();
        _ = connection.CreateCommand("create table #t (a int not null primary key, b int default 1); insert #t values (1, 1)").ExecuteNonQuery();
        _ = connection.CreateCommand(statements).ExecuteNonQuery();
        AreEqual(1088, Throws<SimulatedSqlException>(() => connection.CreateCommand("create index ix on #theirs (a)").ExecuteNonQuery()).Number);
    }

    /// <summary>A temp table's ids are nobody's in the session's database, and its constraints' names answer in <c>tempdb</c> (probed 2026-12-29 against SQL Server 2025).</summary>
    [TestMethod]
    public void TempTableIds_AreApartFromTheDatabases()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table first (id int primary key); create table #a (id int primary key, b int unique default 1 check (b > 0)); create table second (id int primary key)").ExecuteNonQuery();
        AreEqual(0, connection.CreateCommand("select count(object_name(object_id)) from tempdb.sys.objects where parent_object_id = object_id('tempdb..#a') or object_id = object_id('tempdb..#a')").ExecuteScalar());
        AreEqual(4, connection.CreateCommand("select count(*) from tempdb.sys.objects where parent_object_id = object_id('tempdb..#a') and object_name(object_id, db_id('tempdb')) = name").ExecuteScalar());
        AreEqual(0, connection.CreateCommand("select count(*) from tempdb.sys.objects t join sys.objects o on o.object_id = t.object_id where t.is_ms_shipped = 0").ExecuteScalar());
    }
}
