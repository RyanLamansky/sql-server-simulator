using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Change data capture: what each kind of write leaves in a change table, the
/// functions that read it, the procedures that switch it, what its tables
/// refuse, and the changes of a source's columns. Every expectation was probed
/// against SQL Server 2025 on 2027-01-01.
/// </summary>
[TestClass]
public sealed class ChangeDataCaptureTests
{
    private const string Captured = """
        create table t (id int not null constraint pk primary key, a int null, b varchar(20) null);
        exec sys.sp_cdc_enable_db;
        exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null;
        """;

    /// <summary>
    /// A change table's rows in order, each as its transaction, the place of
    /// its sequence number there, its operation, its mask and its values.
    /// </summary>
    private static string Changes(string columns = "id, a, b", string instance = "dbo_t") => $"""
        select string_agg(cast(r as varchar(max)), ' ') within group (order by n) from (
            select concat(dense_rank() over (order by __$start_lsn), '.', dense_rank() over (partition by __$start_lsn order by __$seqval), ':', __$operation, ':', convert(varchar(10), __$update_mask, 2), '(', concat_ws(',', {columns}), ')') r,
                row_number() over (order by __$start_lsn, __$command_id, __$seqval, __$operation) n from cdc.[{instance}_CT]) x
        """;

    private static Simulation Capturing(string seed = "")
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Captured);
        if (seed.Length != 0)
            _ = simulation.ExecuteNonQuery(seed);
        return simulation;
    }

    private static string? Scalar(Simulation simulation, string sql) => simulation.ExecuteScalar(sql) is string s ? s : null;

    [TestMethod]
    [DataRow("insert t values (3, 3, 'c'), (4, 4, 'd');", "2.1:2:07(3,3,c) 2.2:2:07(4,4,d)")]
    [DataRow("update t set a = 9 where id = 1;", "2.1:3:02(1,1,a) 2.1:4:02(1,9,a)")]
    [DataRow("update t set a = 1 where id = 1;", "")]
    [DataRow("update t set b = 'A', a = a where id = 1;", "2.1:3:04(1,1,a) 2.1:4:04(1,1,A)")]
    [DataRow("delete t where id = 2;", "2.1:1:07(2,2,b)")]
    [DataRow("update t set id = 5 where id = 1;", "2.1:1:07(1,1,a) 2.1:2:07(5,1,a)")]
    [DataRow("update t set id = case id when 1 then 9 else id end;", "2.1:1:07(1,1,a) 2.2:1:07(2,2,b) 2.2:2:07(2,2,b) 2.3:2:07(9,1,a)")]
    [DataRow("update t set id = id + 1;", "2.1:1:07(1,1,a) 2.2:1:07(2,2,b) 2.2:2:07(2,1,a) 2.3:2:07(3,2,b)")]
    [DataRow("truncate table t;", null)]
    [DataRow("begin tran; insert t values (3, 3, 'c'); update t set a = 4 where id = 3; commit;", "2.1:2:07(3,3,c) 2.2:3:02(3,3,c) 2.2:4:02(3,4,c)")]
    [DataRow("begin tran; insert t values (3, 3, 'c'); rollback;", "")]
    [DataRow("begin tran; insert t values (3, 3, 'c'); save tran s; delete t; rollback tran s; commit;", "2.1:2:07(3,3,c)")]
    [DataRow("merge t using (values (1, 8)) v (id, a) on t.id = v.id when matched then update set a = v.a;", "2.1:3:02(1,1,a) 2.1:4:02(1,8,a)")]
    [DataRow("select * into #x from t; insert t select id + 10, a, b from #x where id = 1;", "2.1:2:07(11,1,a)")]
    [DataRow("exec('create view v as select id, a from t'); update v set a = 7 where id = 2;", "2.1:3:02(2,2,b) 2.1:4:02(2,7,b)")]
    [DataRow("declare @o table (id int); delete t output deleted.id into @o where id = 1;", "2.1:1:07(1,1,a)")]
    public void EachWrite_LeavesItsRows(string write, string? expected)
    {
        var simulation = Capturing("insert t values (1, 1, 'a'), (2, 2, 'b')");
        if (expected is null)
        {
            _ = simulation.AssertSqlError(write, 4711);
            return;
        }
        _ = simulation.ExecuteNonQuery(write);
        AreEqual($"1.1:2:07(1,1,a) 1.2:2:07(2,2,b) {expected}".TrimEnd(), Scalar(simulation, Changes()));
    }

    [TestMethod]
    public void Trigger_CapturesBothTables()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, a int, b varchar(20)); create table log_t (id int identity primary key, what int);
            exec sys.sp_cdc_enable_db; exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'log_t', @role_name = null;
            """);
        _ = simulation.ExecuteNonQuery("create trigger tr on t after insert as begin insert log_t select id from inserted; update t set b = 'by' where id in (select id from inserted); end");
        _ = simulation.ExecuteNonQuery("insert t values (1, 1, 'a')");
        AreEqual("1.1:2:07(1,1,a) 1.2:3:04(1,1,a) 1.2:4:04(1,1,by)", Scalar(simulation, Changes()));
        AreEqual("1.1:2:03(1,1)", Scalar(simulation, Changes("id, what", "dbo_log_t")));
        AreEqual(1, simulation.ExecuteScalar("select count(distinct x) from (select __$start_lsn x from cdc.dbo_t_CT union all select __$start_lsn from cdc.dbo_log_t_CT) y"));
    }

    [TestMethod]
    [DataRow("cascade", "update t set id = 9 where id = 1", "1.1:3:02(1,1) 1.1:4:02(1,9)")]
    [DataRow("set null", "update t set id = 9 where id = 1", "1.1:3:02(1,1) 1.1:4:02(1)")]
    [DataRow("cascade", "update t set id = id + 10", "1.1:3:02(1,1) 1.1:4:02(1,11) 1.2:3:02(2,2) 1.2:4:02(2,12)")]
    [DataRow("cascade", "delete t where id = 2", "1.1:1:03(2,2)")]
    public void Cascade_Captured(string action, string write, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery($"""
            create table t (id int primary key); create table k (id int primary key, p int references t (id) on update {action} on delete cascade);
            insert t values (1), (2); insert k values (1, 1), (2, 2);
            exec sys.sp_cdc_enable_db; exec sys.sp_cdc_enable_table 'dbo', 'k', @role_name = null;
            """);
        _ = simulation.ExecuteNonQuery(write);
        AreEqual(expected, Scalar(simulation, Changes("id, p", "dbo_k")));
    }

    [TestMethod]
    public void DroppedTable_TakesItsInstancesAlong()
    {
        var simulation = Capturing("insert t values (1, 1, 'a')");
        _ = simulation.ExecuteNonQuery("begin tran; drop table t; rollback; insert t values (2, 2, 'b')");
        AreEqual("1.1:2:07(1,1,a) 2.1:2:07(2,2,b)", Scalar(simulation, Changes()));
        _ = simulation.ExecuteNonQuery("drop table t");
        AreEqual("0,0", simulation.ExecuteScalar("select concat((select count(*) from cdc.change_tables), ',', (select count(*) from sys.objects where name like '%dbo[_]t%'))"));
        _ = simulation.ExecuteNonQuery("create table t (id int primary key); exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null; insert t values (5)");
        AreEqual(1, simulation.ExecuteScalar("select count(*) from cdc.dbo_t_CT"));
    }

    [TestMethod]
    [DataRow("create table u (id int primary key nonclustered, a int, b varchar(20))", "1.1:1:07(1,1,x) 1.2:1:07(2,2,y) 1.1:2:07(2,1,x) 1.2:2:07(3,2,y)", "update u set id = id + 1")]
    [DataRow("create table u (id int primary key, a int unique, b varchar(20))", "1.1:3:02(1,1,x) 1.1:4:02(1,9,x)", "update u set a = 9 where id = 1")]
    [DataRow("create table u (id int primary key, a int unique, b varchar(20))", "1.1:1:07(1,1,x) 1.2:1:07(2,2,y) 1.1:2:07(1,2,x) 1.2:2:07(2,3,y)", "update u set a = a + 1")]
    [DataRow("create table u (id int, a int, b varchar(20)); create unique clustered index c on u (a)", "1.1:1:07(1,1,x) 1.3:1:07(2,10,y) 1.2:2:07(1,2,x) 1.4:2:07(2,11,y)", "update u set a = a + 1", "update u set a = 10 where a = 2")]
    public void ChangedKey_IsDeleteAndInsert(string create, string expected, string update, string? prepare = null)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery($"{create}; insert u values (1, 1, 'x'), (2, 2, 'y'); {prepare}");
        _ = simulation.ExecuteNonQuery("exec sys.sp_cdc_enable_db; exec sys.sp_cdc_enable_table 'dbo', 'u', @role_name = null, @supports_net_changes = 0");
        _ = simulation.ExecuteNonQuery(update);
        AreEqual(expected, Scalar(simulation, Changes(instance: "dbo_u")));
    }

    [TestMethod]
    public void LargeValues_AreWrittenWhereTheyChanged()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table g (id int primary key, a int, m varchar(max), x ntext, r rowversion);
            exec sys.sp_cdc_enable_db; exec sys.sp_cdc_enable_table 'dbo', 'g', @role_name = null;
            """);
        foreach (var write in (string[])["insert g (id, a, m, x) values (1, 1, 'm', N'x')", "update g set a = 2", "update g set m = 'n'", "delete g"])
            _ = simulation.ExecuteNonQuery(write);
        AreEqual("2:1,m,x 3:1,~,~ 4:2,m,x 3:2,m,~ 4:2,n,x 1:2,n,~", simulation.ExecuteScalar("""
            select string_agg(concat(__$operation, ':', a, ',', isnull(m, '~'), ',', isnull(cast(x as nvarchar(9)), '~')), ' ') within group (order by __$start_lsn, __$operation) from cdc.dbo_g_CT
            """));
        AreEqual("binary8", simulation.ExecuteScalar("select concat(type_name(system_type_id), max_length) from sys.columns where object_id = object_id('cdc.dbo_g_CT') and name = 'r'"));
    }

    [TestMethod]
    public void LargeValue_OverTheServersLimitIsRefused()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table g (id int primary key, a int, m nvarchar(max), other varchar(max)); insert g (id, m) values (1, replicate(cast(N'x' as nvarchar(max)), 40000));
            exec sys.sp_cdc_enable_db; exec sys.sp_cdc_enable_table 'dbo', 'g', @role_name = null, @captured_column_list = 'id, a, m';
            """);
        _ = simulation.ExecuteNonQuery("insert g (id, m) values (2, replicate(cast(N'x' as nvarchar(max)), 32768)); update g set a = 2; insert g (id, other) values (3, replicate(cast('x' as varchar(max)), 70000))");
        foreach (var refused in (string[])["insert g (id, m) values (4, replicate(cast(N'x' as nvarchar(max)), 32769))", "update g set m = m + N'y' where id = 2", "update g set m.write(N'y', null, 0) where id = 1"])
            StartsWith("Length of LOB data (", simulation.AssertSqlError(refused, 7139).Message);
        _ = simulation.ExecuteNonQuery("exec sp_configure 'max text repl size', -1; reconfigure; insert g (id, m) values (4, replicate(cast(N'x' as nvarchar(max)), 32769))");
        AreEqual(4, simulation.ExecuteScalar("select count(*) from g"));
    }

    private const string Range = "declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn();";

    [TestMethod]
    [DataRow("all_changes", "all", "2:1,1,a 2:2,2,b 4:1,5,a 1:2,2,b 2:3,3,c 1:3,3,c 2:4,4,d 1:4,4,d 2:4,8,e")]
    [DataRow("all_changes", "all update old", "2:1,1,a 2:2,2,b 3:1,1,a 4:1,5,a 1:2,2,b 2:3,3,c 1:3,3,c 2:4,4,d 1:4,4,d 2:4,8,e")]
    [DataRow("net_changes", "all", "2:1,5,a 2:4,8,e")]
    [DataRow("net_changes", "all with mask", "2:1,5,a 2:4,8,e")]
    [DataRow("net_changes", " ALL WITH MERGE", "5:1,5,a 5:4,8,e")]
    public void Functions_ReadARange(string function, string option, string expected)
    {
        var simulation = Capturing();
        foreach (var write in (string[])["insert t values (1, 1, 'a'), (2, 2, 'b')", "update t set a = 5 where id = 1", "delete t where id = 2", "insert t values (3, 3, 'c')", "delete t where id = 3",
            "insert t values (4, 4, 'd')", "delete t where id = 4", "insert t values (4, 8, 'e')"])
        {
            _ = simulation.ExecuteNonQuery(write);
        }
        AreEqual(expected, simulation.ExecuteScalar($"{Range} select string_agg(concat(__$operation, ':', id, ',', a, ',', b), ' ') within group (order by __$start_lsn, {(function == "all_changes" ? "__$seqval, " : "")}__$operation) from cdc.fn_cdc_get_{function}_dbo_t(@f, @t, N'{option}')"));
    }

    [TestMethod]
    public void NetChanges_MaskWhatTheRangeChanged()
    {
        var simulation = Capturing();
        foreach (var write in (string[])["insert t values (1, 1, 'a'), (2, 2, 'b')", "update t set a = 5", "update t set b = 'z' where id = 2"])
            _ = simulation.ExecuteNonQuery(write);
        AreEqual("4:02:1 4:06:2", simulation.ExecuteScalar("""
            declare @f binary(10) = (select max(start_lsn) from cdc.lsn_time_mapping where start_lsn < (select min(__$start_lsn) from cdc.dbo_t_CT where __$operation = 4)), @t binary(10) = sys.fn_cdc_get_max_lsn();
            set @f = sys.fn_cdc_increment_lsn(@f);
            select string_agg(concat(__$operation, ':', convert(varchar(4), __$update_mask, 2), ':', id), ' ') within group (order by id) from cdc.fn_cdc_get_net_changes_dbo_t(@f, @t, 'all with mask')
            """));
    }

    [TestMethod]
    [DataRow("all", "null, @t", "all")]
    [DataRow("all", "0x00, @t", "all")]
    [DataRow("all", "@f, 0xffffffffffffffffffff", "all")]
    [DataRow("all", "@f, @t", "nonsense")]
    [DataRow("net", "@f, null", "all")]
    [DataRow("net", "@f, @t", "all update old")]
    public void Functions_RefuseABadRangeOrOption(string kind, string range, string option)
    {
        var error = Capturing("insert t values (1, 1, 'a')").AssertSqlError($"{Range} select * from cdc.fn_cdc_get_{kind}_changes_dbo_t({range}, N'{option}')", 313);
        AreEqual((byte)3, error.State);
        StartsWith($"An insufficient number of arguments were supplied for the procedure or function cdc.fn_cdc_get_{kind}_changes_ ... ", error.Message);
    }

    [TestMethod]
    [DataRow("sys.fn_cdc_increment_lsn(0x0000079100000458ffff)", "00000791000004590000")]
    [DataRow("sys.fn_cdc_decrement_lsn(0x00000791000004580000)", "0000079100000457FFFF")]
    [DataRow("sys.fn_cdc_get_min_lsn('nosuch')", "00000000000000000000")]
    public void Functions_StepAnLsn(string expression, string expected)
        => AreEqual(expected, Capturing().ExecuteScalar($"select convert(varchar(20), {expression}, 2)"));

    [TestMethod]
    public void Functions_TellWhatAMaskHolds()
        => AreEqual("3,1,0,1,0", Capturing().ExecuteScalar("""
            select concat_ws(',', sys.fn_cdc_get_column_ordinal('dbo_t', 'b'), sys.fn_cdc_is_bit_set(3, 0x04), sys.fn_cdc_is_bit_set(1, 0x04), cast(sys.fn_cdc_has_column_changed('dbo_t', 'b', 0x04) as int), cast(sys.fn_cdc_has_column_changed('dbo_t', 'a', 0x04) as int))
            """));

    [TestMethod]
    public void Functions_MapTimes()
        => AreEqual("1,1,1", Capturing("insert t values (1, 1, 'a')").ExecuteScalar("""
            select concat_ws(',', case when sys.fn_cdc_map_time_to_lsn('largest less than or equal', dateadd(hour, 1, getdate())) = sys.fn_cdc_get_max_lsn() then 1 end,
                case when sys.fn_cdc_map_lsn_to_time(sys.fn_cdc_get_max_lsn()) > dateadd(hour, -1, getdate()) then 1 end, case when sys.fn_cdc_map_time_to_lsn('largest less than', '20200101') is null then 1 end)
            """));

    [TestMethod]
    [DataRow("exec sys.sp_cdc_enable_table 'dbo', 'nosuch', @role_name = null", 22931)]
    [DataRow("exec sys.sp_cdc_enable_table 'dbo', 't'", 201)]
    [DataRow("exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null", 22926)]
    [DataRow("exec sys.sp_cdc_enable_table 'dbo', 'n', @role_name = null, @supports_net_changes = 1", 22939)]
    [DataRow("create unique index ux on t (a); exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @capture_instance = 'x', @index_name = 'ux'", 22838)]
    [DataRow("exec sys.sp_cdc_enable_table 'dbo', 'gr', @role_name = null", 13927)]
    [DataRow("exec sys.sp_cdc_enable_table 'dbo', 'cs', @role_name = null", 35353)]
    [DataRow("exec sys.sp_cdc_disable_table 'dbo', 't', 'nosuch'", 22960)]
    [DataRow("declare @p varbinary(16) = (select textptr(x) from tx); writetext tx.x @p 'new'", 7138)]
    [DataRow("declare @p varbinary(16) = (select textptr(x) from tx); updatetext tx.x @p 0 1 'new'", 7137)]
    [DataRow("alter table tv set (system_versioning = on (history_table = dbo.h))", 13521)]
    [DataRow("drop table cdc.dbo_t_CT", 3764)]
    [DataRow("alter table cdc.dbo_t_CT add x int", 3764)]
    [DataRow("exec sp_rename 'cdc.dbo_t_CT', 'x'", 15001)]
    [DataRow("drop schema cdc", 3729)]
    [DataRow("truncate table t", 4711)]
    [DataRow("alter table t drop constraint pk", 22979)]
    [DataRow("exec sp_rename 't.a', 'z', 'column'", 4928)]
    public void Refused(string statement, int number)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery($"""
            create table n (a int); create table gr (a int) as node; create table cs (id int, index c clustered columnstore); create table tx (id int primary key, x text); insert tx values (1, 'x');
            create table tv (id int primary key, f datetime2 generated always as row start, u datetime2 generated always as row end, period for system_time (f, u)); create table h (id int not null, f datetime2 not null, u datetime2 not null);
            {Captured} exec sys.sp_cdc_enable_table 'dbo', 'tx', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'h', @role_name = null;
            """);
        _ = simulation.AssertSqlError(statement, number);
    }

    [TestMethod]
    public void NotEnabled_IsRefused()
    {
        _ = new Simulation().AssertSqlError("create table t (id int primary key); exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null", 22901);
        AreEqual(0, new Simulation().ExecuteScalar("declare @r int; exec @r = sys.sp_cdc_disable_db; select @r"));
    }

    [TestMethod]
    public void Alterations_AreKept()
    {
        var simulation = Capturing();
        foreach (var statement in (string[])["alter table t alter column a bigint", "alter table t add c int null", "create index i on t (a)", "alter table t add constraint ck check (a > 0)", "insert t values (1, 5000000000, 'x', 1)",
            "alter table t drop column b", "insert t values (2, 2, 2)"])
        {
            _ = simulation.ExecuteNonQuery(statement);
        }
        AreEqual("alter table t alter column a bigint=1;alter table t add c int null=0;alter table t drop column b=0", simulation.ExecuteScalar("select string_agg(concat(ddl_command, '=', required_column_update), ';') within group (order by ddl_lsn) from cdc.ddl_history"));
        AreEqual("1.1:2:07(1,5000000000,x) 2.1:2:07(2,2)", Scalar(simulation, Changes()));
        AreEqual("bigint", simulation.ExecuteScalar("select column_type from cdc.captured_columns where column_name = 'a'"));
    }

    [TestMethod]
    public void AnotherDatabasesStatements_ReachTheTablesOwnCapture()
    {
        var simulation = Capturing();
        _ = simulation.ExecuteNonQuery("create database other");
        _ = simulation.ExecuteNonQuery("use other; insert simulated.dbo.t values (1, 1, 'a')");
        _ = simulation.ExecuteNonQuery("use other; alter table simulated.dbo.t alter column a bigint");
        _ = simulation.ExecuteNonQuery("use other; update simulated.dbo.t set a = 5000000000");
        AreEqual("1.1:2:07(1,1,a) 2.1:3:02(1,1,a) 2.1:4:02(1,5000000000,a)", Scalar(simulation, Changes()));
        AreEqual("alter table simulated.dbo.t alter column a bigint", simulation.ExecuteScalar("select ddl_command from cdc.ddl_history"));
        _ = simulation.AssertSqlError("use other; drop table simulated.cdc.dbo_t_CT", 3764);
        _ = simulation.AssertSqlError("use other; alter table simulated.cdc.dbo_t_CT add x int", 3764);
        _ = simulation.AssertSqlError("use other; alter table simulated.dbo.t drop constraint pk", 22979);
    }

    [TestMethod]
    public void TwoInstances_CaptureTheirOwnColumns()
    {
        var simulation = Capturing();
        _ = simulation.ExecuteNonQuery("exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @capture_instance = 'two', @captured_column_list = '[id], b'");
        _ = simulation.AssertSqlError("exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @capture_instance = 'three'", 22962);
        _ = simulation.ExecuteNonQuery("insert t values (1, 1, 'a')");
        _ = simulation.ExecuteNonQuery("update t set a = 2");
        AreEqual("1.1:2:03(1,a)", Scalar(simulation, Changes("id, b", "two")));
        _ = simulation.ExecuteNonQuery("exec sys.sp_cdc_disable_table 'dbo', 't', 'dbo_t'; insert t values (2, 2, 'b')");
        AreEqual("1.1:2:03(1,a) 2.1:2:03(2,b)", Scalar(simulation, Changes("id, b", "two")));
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('cdc.dbo_t_CT')"));
    }

    [TestMethod]
    public void Disabling_LeavesNothing()
    {
        var simulation = Capturing("insert t values (1, 1, 'a')");
        _ = simulation.ExecuteNonQuery("begin tran; exec sys.sp_cdc_disable_db; rollback");
        _ = simulation.ExecuteNonQuery("insert t values (2, 2, 'b')");
        AreEqual("1.1:2:07(1,1,a) 2.1:2:07(2,2,b)", Scalar(simulation, Changes()));
        _ = simulation.ExecuteNonQuery("exec sys.sp_cdc_disable_db");
        AreEqual("0,0,0,0,0", simulation.ExecuteScalar("""
            select concat_ws(',', (select count(*) from sys.objects where type in ('U', 'IF') and name <> 't'), (select count(*) from sys.schemas where name = 'cdc'), (select count(*) from sys.database_principals where name = 'cdc'),
                (select cast(is_cdc_enabled as int) from sys.databases where name = db_name()), (select count(*) from msdb.dbo.sysjobs))
            """));
        _ = simulation.ExecuteNonQuery("truncate table t; insert t values (3, 3, 'c')");
    }

    [TestMethod]
    public void Cleanup_MovesTheLowWaterMark()
    {
        var simulation = Capturing();
        for (var i = 1; i <= 3; i++)
            _ = simulation.ExecuteNonQuery($"insert t values ({i}, {i}, 'a'); waitfor delay '00:00:00.010'");
        AreEqual("2,1", simulation.ExecuteScalar("""
            declare @m binary(10) = (select __$start_lsn from cdc.dbo_t_CT where id = 2);
            exec sys.sp_cdc_cleanup_change_table 'dbo_t', @m;
            select concat((select min(id) from cdc.dbo_t_CT), ',', case when sys.fn_cdc_get_min_lsn('dbo_t') = @m then 1 end)
            """));
        _ = simulation.AssertSqlError("exec sys.sp_cdc_cleanup_change_table 'dbo_t', 0x01", 22964);
    }

    [TestMethod]
    public void Jobs_ComeWithTheFirstTableAndGoWithTheDatabase()
    {
        var simulation = Capturing();
        AreEqual("capture 10000 10 1 5 0 0;cleanup 0 0 0 0 4320 4999", simulation.ExecuteScalar("select string_agg(concat_ws(' ', job_type, maxtrans, maxscans, continuous, pollinginterval, retention, threshold), ';') within group (order by job_type) from msdb.dbo.cdc_jobs"));
        _ = simulation.ExecuteNonQuery("exec sys.sp_cdc_change_job 'cleanup', @retention = 100; exec sys.sp_cdc_change_job @maxtrans = 5");
        AreEqual("5,100", simulation.ExecuteScalar("select concat(sum(maxtrans), ',', sum(retention)) from msdb.dbo.cdc_jobs"));
        _ = simulation.AssertSqlError("exec sys.sp_cdc_change_job 'cleanup', @maxtrans = 5", 22996);
        _ = simulation.AssertSqlError("exec sys.sp_cdc_change_job 'nonsense'", 22992);
        _ = simulation.ExecuteNonQuery("exec sys.sp_cdc_drop_job 'cleanup'");
        AreEqual("cdc.simulated_capture", simulation.ExecuteScalar("select name from msdb.dbo.sysjobs"));
        _ = simulation.ExecuteNonQuery("use master; drop database simulated");
        AreEqual(0, simulation.ExecuteScalar("use master; select count(*) from msdb.dbo.sysjobs"));
    }

    [TestMethod]
    public void Role_GatesTheFunctions()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, a int); exec sys.sp_cdc_enable_db; exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = 'gate';
            create user w without login; create user r without login; grant insert, select on t to w; grant select on t to r; alter role gate add member r;
            """);
        _ = simulation.ExecuteNonQuery("execute as user = 'w'; insert t values (1, 1); revert");
        const string Read = $"{Range} select count(*) from cdc.fn_cdc_get_all_changes_dbo_t(@f, @t, 'all'); revert";
        AreEqual(1, simulation.ExecuteScalar($"execute as user = 'r'; {Read}"));
        _ = simulation.AssertSqlError($"execute as user = 'w'; {Read}", 229);
        _ = simulation.AssertSqlError("execute as user = 'w'; select * from cdc.dbo_t_CT", 229);
        _ = simulation.AssertSqlError("execute as user = 'w'; exec sys.sp_cdc_disable_db", 22902);
        AreEqual("dbo", simulation.ExecuteScalar("execute as user = 'r'; exec sys.sp_cdc_help_change_data_capture"));
        IsNull(simulation.ExecuteScalar("execute as user = 'w'; exec sys.sp_cdc_help_change_data_capture"));
    }

    [TestMethod]
    [DataRow("commit")]
    [DataRow("rollback")]
    [DataRow(null)]
    public void HeldChangeTable_HasItsRowsOnceLetGo(string? ending)
    {
        var simulation = Capturing();
        var holder = simulation.CreateOpenConnection();
        using var writer = simulation.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; select count(*) from cdc.dbo_t_CT with (tablockx, holdlock)").ExecuteNonQuery();
        _ = writer.CreateCommand("insert t values (1, 1, 'a')").ExecuteNonQuery();
        _ = writer.CreateCommand("insert t values (2, 2, 'b')").ExecuteNonQuery();
        AreEqual(0, holder.CreateCommand("select count(*) from cdc.dbo_t_CT").ExecuteScalar());
        if (ending is not null)
            _ = holder.CreateCommand(ending).ExecuteNonQuery();
        holder.Dispose();
        AreEqual("1.1:2:07(1,1,a) 2.1:2:07(2,2,b)", writer.CreateCommand(Changes()).ExecuteScalar());
    }

    [TestMethod]
    public void Sessions_CaptureEachWriteOnceInCommitOrder()
    {
        var simulation = Capturing("insert t values (0, 0, 'n')");
        const int Sessions = 4, Writes = 40;
        _ = Parallel.For(0, Sessions, session =>
        {
            using var connection = simulation.CreateOpenConnection();
            for (var i = 0; i < Writes; i++)
                _ = connection.CreateCommand($"begin tran; update t set a = a + 1 where id = 0; insert t values ({(session * 1000) + i + 1}, 0, 'x'); commit").ExecuteNonQuery();
        });
        _ = simulation.ExecuteNonQuery("exec sys.sp_cdc_scan");
        AreEqual((Sessions * Writes) + 1, simulation.ExecuteScalar("select count(*) from cdc.dbo_t_CT where __$operation = 2"));
        // The counter's values in log order are the order its updates committed in.
        AreEqual(0, simulation.ExecuteScalar("select count(*) from (select a, row_number() over (order by __$start_lsn) n from cdc.dbo_t_CT where __$operation = 4) x where a <> n"));
    }
}
