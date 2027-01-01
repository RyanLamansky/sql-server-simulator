using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a backup carries of the features beside tables and modules: each
/// database is restored under another name and in place, and what its catalog
/// says and its queries answer compared with the original's.
/// </summary>
[TestClass]
public sealed class BackupFeatureTests
{
    /// <summary>
    /// Sets a database up, backs it up, restores it under another name and,
    /// its rows changed, over itself, asking <paramref name="questions"/> of
    /// each; two restores of one backup answer alike and as the original did.
    /// </summary>
    private static void RoundTrip(string[] setup, string change, params string[] questions)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(["create database src", "use src", .. setup]);
        _ = simulation.ExecuteNonQuery("backup database src to disk = N'src.bak'");
        var expected = Answers(simulation, "src", questions);
        _ = simulation.ExecuteNonQuery("restore database dst from disk = N'src.bak' with move N'src' to N'/dst.mdf', move N'src_log' to N'/dst_log.ldf'");
        AreEqual(expected, Answers(simulation, "dst", questions), "under another name");
        _ = simulation.ExecuteNonQuery("use src; " + change);
        _ = simulation.ExecuteNonQuery("use master; restore database src from disk = N'src.bak' with replace");
        AreEqual(expected, Answers(simulation, "src", questions), "over itself");
        // A statement that has to rebuild what the change altered.
        _ = simulation.ExecuteNonQuery("use src; create table extra (a int)");
        _ = simulation.ExecuteNonQuery("use master; restore database src from disk = N'src.bak' with replace");
        AreEqual(expected, Answers(simulation, "src", questions), "rebuilt");
    }

    private static string Answers(Simulation simulation, string database, string[] questions)
    {
        using var connection = simulation.CreateOpenConnection();
        connection.ChangeDatabase(database);
        var answers = new List<string>();
        foreach (var question in questions)
        {
            using var reader = connection.CreateCommand(question).ExecuteReader();
            do
            {
                while (reader.Read())
                    answers.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i) is byte[] bytes ? Convert.ToHexString(bytes) : reader.GetValue(i).ToInvariantString())));
                answers.Add("--");
            }
            while (reader.NextResult());
        }
        return string.Join('\n', answers);
    }

    [TestMethod]
    public void TemporalTable()
        => RoundTrip(
            [
                """
                create table t (id int primary key, a int, f datetime2 generated always as row start hidden not null, u datetime2 generated always as row end hidden not null, period for system_time (f, u))
                with (system_versioning = on (history_table = dbo.t_history, history_retention_period = 3 months));
                create table own_h (id int not null, a int, f datetime2 not null, u datetime2 not null); create clustered index cx on own_h (u, f);
                create table t2 (id int primary key, a int, f datetime2 generated always as row start not null, u datetime2 generated always as row end not null, period for system_time (f, u))
                with (system_versioning = on (history_table = dbo.own_h));
                create table bare (id int primary key, f datetime2 generated always as row start not null, u datetime2 generated always as row end not null, period for system_time (f, u))
                """,
                "insert t (id, a) values (1, 1), (2, 2); insert t2 (id, a) values (1, 1); insert bare (id) values (1)",
                "update t set a = 9 where id = 1; update t2 set a = 5",
            ],
            "delete t; update t2 set a = 6",
            "select id, a, f, u from t order by id; select id, a, f, u from t for system_time all order by id, f; select * from t_history; select id, a, f, u from t2 for system_time all order by f",
            "select name, temporal_type_desc, object_name(history_table_id), history_retention_period, history_retention_period_unit_desc from sys.tables order by name",
            "select object_name(object_id), name, generated_always_type_desc, is_hidden from sys.columns where generated_always_type <> 0 order by 1, 2; select object_name(object_id), name, start_column_id, end_column_id from sys.periods order by 1",
            "update t set a = 10 where id = 1; select count(*) from t_history");

    [TestMethod]
    public void ChangeTracking()
        => RoundTrip(
            [
                "alter database current set change_tracking = on (change_retention = 5 hours, auto_cleanup = off); create table t (id int, k varchar(5), a int, b int, primary key (id, k)); alter table t enable change_tracking with (track_columns_updated = on)",
                "insert t values (1, 'x', 1, 1), (2, 'y', 2, 2), (3, 'z', 3, 3)",
                "with change_tracking_context (0x0102) update t set a = 5 where id = 1",
                "delete t where id = 2",
            ],
            "update t set b = 9; insert t values (4, 'w', 4, 4)",
            "select change_tracking_current_version(), change_tracking_min_valid_version(object_id('t')); select retention_period, retention_period_units_desc, is_auto_cleanup_on from sys.change_tracking_databases where database_id = db_id()",
            "select c.* from changetable(changes t, 0) c order by id; select c.* from changetable(changes t, 1) c order by id",
            "select is_track_columns_updated_on, min_valid_version, begin_version from sys.change_tracking_tables",
            "update t set a = 7 where id = 3; select change_tracking_current_version(), (select count(*) from changetable(changes t, 3) c)");

    [TestMethod]
    public void FullTextIndex()
        => RoundTrip(
            [
                "create table t (id int not null constraint pk primary key, s nvarchar(200), g nvarchar(200)); create table g (k uniqueidentifier not null constraint pg primary key, s nvarchar(100)); insert t values (1, N'the quick foo fox', N'der Fuchs'), (2, N'lazy dogs', N'Hund'); insert g values (newid(), N'a fox')",
                "create fulltext catalog c1 with accent_sensitivity = off as default; create fulltext catalog c2",
                "create fulltext stoplist s1; alter fulltext stoplist s1 add 'foo' language 1033;",
                "create fulltext index on t (s language 1033, g language 1031) key index pk on c2 with stoplist = s1, change_tracking manual; create fulltext index on g (s) key index pg",
            ],
            "delete t where id = 1; insert t values (7, N'seven foxes', null)",
            "select fulltext_catalog_id, name, is_default, is_accent_sensitivity_on from sys.fulltext_catalogs order by 1; select stoplist_id, name from sys.fulltext_stoplists; select * from sys.fulltext_stopwords",
            "select object_name(object_id), unique_index_id, fulltext_catalog_id, is_enabled, change_tracking_state_desc, stoplist_id from sys.fulltext_indexes order by 1; select object_name(object_id), column_id, language_id from sys.fulltext_index_columns order by 1, 2",
            "select id from t where contains(s, N'fox'); select id from t where contains(s, N'foo'); select id from t where contains(g, N'Hund'); select count(*) from g where freetext(s, N'foxes')",
            "select name, type from sys.internal_tables where internal_type_desc like 'FULLTEXT%' order by name");

    [TestMethod]
    public void SpecialIndexes()
        => RoundTrip(
            [
                "create table t (id int not null constraint pk primary key clustered, x xml, g geometry, e geography, j json, a int, b int, v vector(3)); insert t (id, x, g, e, j, a, b, v) values (1, N'<a b=\"1\">t</a>', 'POINT (1 2)', 'POINT (1 2)', '{\"k\":1}', 5, 6, '[1,2,3]')",
                "create primary xml index px on t (x); create xml index sx on t (x) using xml index px for path; create xml index vx on t (x) using xml index px for value",
                "create spatial index sg on t (g) using geometry_grid with (bounding_box = (0, 0, 10, 20), grids = (level_1 = low, level_3 = high), cells_per_object = 8); create spatial index se on t (e)",
                "create json index ij on t (j) for ('$.k') with (fillfactor = 80)",
                "create nonclustered columnstore index nc on t (a, b) where a > 1 with (compression_delay = 10)",
                "create table cs (a int, b varchar(10)); create clustered columnstore index cc on cs order (a); insert cs values (1, 'x'), (2, 'y')",
            ],
            "delete t; insert cs values (3, 'z')",
            "select object_name(object_id), name, index_id, type_desc, is_disabled, fill_factor, has_filter, filter_definition, compression_delay from sys.indexes where object_id in (object_id('t'), object_id('cs')) order by 1, index_id",
            "select name, index_id, using_xml_index_id, secondary_type_desc, xml_index_type_description from sys.xml_indexes order by index_id; select name, spatial_index_type_desc, tessellation_scheme from sys.spatial_indexes order by name; select bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, cells_per_object from sys.spatial_index_tessellations order by object_id, index_id",
            "select name, internal_type_desc from sys.internal_tables order by name; select index_id, path from sys.json_index_paths",
            "select id, x.value('(/a/@b)[1]', 'int'), g.STX, j from t; select * from cs order by a; select object_name(object_id), index_id, column_id, key_ordinal, is_included_column, column_store_order_ordinal from sys.index_columns where object_id in (object_id('t'), object_id('cs')) order by 1, 2, index_column_id");

    [TestMethod]
    public void MaskedColumnsAndTriggerOrder()
        => RoundTrip(
            [
                "create table t (id int primary key, mail varchar(50) masked with (function = 'email()') not null, n int masked with (function = 'default()'), p varchar(20) masked with (function = 'partial(1,\"xx\",0)')); insert t values (1, 'a@b.c', 5, 'secret'); create user u without login; grant select on t to u",
                "create trigger one on database for create_table, drop_table as set nocount on",
                "create trigger two on database for create_table as set nocount on",
                "exec sp_settriggerorder 'two', 'first', 'create_table', 'database'; exec sp_settriggerorder 'one', 'last', 'create_table', 'database'",
            ],
            "update t set n = 7",
            "execute as user = 'u'; select * from t; revert",
            "select name, masking_function from sys.masked_columns order by name",
            "select t.name, e.type_desc, e.is_first, e.is_last from sys.triggers t join sys.trigger_events e on e.object_id = t.object_id order by 1, 2");

    [TestMethod]
    public void SecurityPolicies()
        => RoundTrip(
            [
                "create schema rls",
                "create table t (id int primary key, owner sysname, v int); create table o (id int primary key, owner sysname); insert t values (1, 'u', 1), (2, 'x', 2); insert o values (1, 'u')",
                "create function rls.f (@owner sysname) returns table with schemabinding as return select 1 as ok where @owner = user_name()",
                "create security policy rls.p add filter predicate rls.f(owner) on dbo.t, add block predicate rls.f(owner) on dbo.t after insert, add block predicate rls.f(owner) on dbo.o with (state = on); create security policy rls.q add filter predicate rls.f(owner) on dbo.o with (state = off, schemabinding = off) not for replication",
                "create user u without login; grant select, insert on t to u; grant select on o to u",
            ],
            "alter security policy rls.p with (state = off); insert t values (3, 'y', 3)",
            "select name, is_enabled, is_schema_bound, is_not_for_replication from sys.security_policies order by name; select predicate_type_desc, operation_desc, predicate_definition, object_name(target_object_id) from sys.security_predicates order by object_id, security_predicate_id",
            "execute as user = 'u'; select * from t; begin try insert t values (9, 'x', 9) end try begin catch select error_number() end catch; select count(*) from o; revert");

    [TestMethod]
    public void BoundDefaultsAndRules()
        => RoundTrip(
            [
                "create default d as 7",
                "create rule r as @x between 1 and 10",
                "create rule r2 as @v <> 3",
                "create type al from int",
                "exec sp_bindefault 'd', 'al'; exec sp_bindrule 'r', 'al'",
                "create table t (id int primary key, a al null, b int null, c int null); exec sp_bindrule 'r2', 't.b'; exec sp_bindefault 'd', 't.c'; insert t (id) values (1)",
            ],
            "exec sp_unbindrule 't.b'; insert t (id, b) values (2, 3)",
            "select name, object_name(default_object_id), object_name(rule_object_id) from sys.columns where object_id = object_id('t') order by column_id; select name, object_name(default_object_id), object_name(rule_object_id) from sys.types where name = 'al'",
            "insert t (id) values (5); select * from t order by id; begin try insert t (id, a) values (6, 11) end try begin catch select error_number() end catch; begin try insert t (id, b) values (7, 3) end try begin catch select error_number() end catch");

    [TestMethod]
    public void GraphTables()
        => RoundTrip(
            [
                "create table person (id int primary key, name varchar(20), index ix nonclustered (name)) as node; create table city (id int primary key) as node; create table likes (weight int default 3, constraint ec connection (person to person, person to city) on delete cascade) as edge; create table bare as edge",
                "insert person values (1, 'a'), (2, 'b'), (3, 'c'); insert city values (1); insert likes ($from_id, $to_id, weight) select p.$node_id, q.$node_id, 5 from person p, person q where q.id = p.id + 1; insert likes ($from_id, $to_id) select p.$node_id, c.$node_id from person p, city c where p.id = 3",
            ],
            "delete likes; insert person values (4, 'd')",
            "select p.id, l.weight, q.id from person p, likes l, person q where match(p-(l)->q) order by 1; select p.id, c.id from person p, likes l, city c where match(p-(l)->c)",
            "select object_name(object_id), name, graph_type_desc, column_id from sys.columns where graph_type is not null order by 1, column_id; select object_name(object_id), name, index_id, is_unique from sys.indexes where object_id in (select object_id from sys.tables) order by 1, index_id",
            "select name, delete_referential_action_desc, is_not_trusted, is_system_named from sys.edge_constraints; select object_name(from_object_id), object_name(to_object_id), clause_number from sys.edge_constraint_clauses order by clause_number",
            "insert person values (9, 'z'); select $node_id from person where id = 9");

    [TestMethod]
    public void MemoryOptimized()
        => RoundTrip(
            [
                "alter database current add filegroup mo contains memory_optimized_data; alter database current add file (name = m1, filename = '/data/m1') to filegroup mo",
                "create type mt as table (id int not null primary key nonclustered hash with (bucket_count = 16), v int, index iv nonclustered (v)) with (memory_optimized = on)",
                "create table m (id int not null primary key nonclustered hash with (bucket_count = 100), a int not null, b varchar(20) constraint uq unique nonclustered, index ia nonclustered (a desc), index ih hash (b) with (bucket_count = 8)) with (memory_optimized = on, durability = schema_and_data); insert m values (1, 5, 'x'), (2, 6, 'y')",
                "create table n (id int not null primary key nonclustered) with (memory_optimized = on, durability = schema_only)",
                "create procedure p @x int with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') select a from dbo.m where id = @x end",
            ],
            "delete m; insert n values (1)",
            "select * from m order by id; select count(*) from n; exec p 2; declare @t mt; insert @t values (1, 2); select * from @t",
            "select name, durability_desc, is_memory_optimized from sys.tables order by name; select object_name(object_id), name, type_desc, index_id from sys.indexes where object_id in (select object_id from sys.tables) order by 1, index_id; select name, bucket_count from sys.hash_indexes where object_id in (select object_id from sys.tables) order by name",
            "select name, is_memory_optimized from sys.table_types");

    [TestMethod]
    public void EncryptedAndNumberedModules()
        => RoundTrip(
            [
                "create table t (id int primary key); insert t values (1)",
                "create procedure e with encryption as select id from t",
                "create view ev with encryption as select id from t",
                "create function ef () returns int with encryption as begin return 5 end",
                "create trigger et on t with encryption after insert as select 'fired'",
                "create trigger ed on database with encryption for create_view as print 'x'",
                "create procedure n;1 as select 'one'",
                "create procedure n;2 @x int as select @x",
                "create index hy on t (id) with statistics_only = -1",
            ],
            "drop procedure e",
            "select name, object_definition(object_id) from sys.objects where name in ('e', 'ev', 'ef', 'et') order by name; exec e; select * from ev; select dbo.ef(); exec n; exec n;2 7; insert t values (2)",
            "select procedure_number, definition from sys.numbered_procedures; select name, is_hypothetical from sys.indexes where object_id = object_id('t') order by name");

    [TestMethod]
    public void ChangeDataCapture()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create database src",
            "use src; create table t (id int primary key, a int); exec sys.sp_cdc_enable_db; exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null",
            "insert t values (1, 1); update t set a = 2",
            "use master; backup database src to disk = N'src.bak'",
            "insert src.dbo.t values (2, 2)",
            "restore database src from disk = N'src.bak' with replace");
        const string Changes = "select string_agg(concat(__$operation, ':', id, ',', a), ' ') within group (order by __$start_lsn, __$command_id, __$operation) from cdc.dbo_t_CT";
        AreEqual("2:1,1 3:1,1 4:1,2", simulation.ExecuteScalar($"use src; {Changes}"));
        _ = simulation.ExecuteNonQuery("use src; insert t values (5, 5)");
        AreEqual("2:1,1 3:1,1 4:1,2 2:5,5", simulation.ExecuteScalar($"use src; {Changes}"));
        AreEqual(3, simulation.ExecuteScalar("use src; declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select count(*) from cdc.fn_cdc_get_all_changes_dbo_t(@f, @t, 'all')"));
        foreach (var (name, options, kept) in ((string, string, bool)[])[("plain", "", false), ("kept", ", keep_cdc", true)])
        {
            _ = simulation.ExecuteNonQuery($"use master; restore database {name} from disk = N'src.bak' with move N'src' to N'/{name}.mdf', move N'src_log' to N'/{name}.ldf'{options}");
            AreEqual(kept, simulation.ExecuteScalar($"select is_cdc_enabled from sys.databases where name = '{name}'"));
            AreEqual(kept ? 1 : 0, simulation.ExecuteScalar($"select count(*) from {name}.sys.schemas where name = 'cdc'"));
            _ = simulation.ExecuteNonQuery($"insert {name}.dbo.t values (8, 8)");
        }
    }

    /// <summary>An attach may list a memory-optimized filegroup's container, as <c>sys.master_files</c> does, or leave it out.</summary>
    [TestMethod]
    [DataRow(", (filename = '/data/m1')")]
    [DataRow("")]
    public void AttachedContainer(string listed)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create database src on (name = src, filename = '/data/src.mdf') log on (name = src_log, filename = '/data/src.ldf')",
            "use src; alter database current add filegroup mo contains memory_optimized_data; alter database current add file (name = m1, filename = '/data/m1') to filegroup mo; create table m (id int not null primary key nonclustered) with (memory_optimized = on); insert m values (1)",
            "use master; exec sp_detach_db 'src'",
            $"create database back on (filename = '/data/src.mdf'), (filename = '/data/src.ldf'){listed} for attach");
        AreEqual(1, simulation.ExecuteScalar("select count(*) from back.dbo.m"));
    }
}
