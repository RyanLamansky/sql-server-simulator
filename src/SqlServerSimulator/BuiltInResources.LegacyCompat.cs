using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

internal static partial class BuiltInResources
{
    // Fixed process-stable timestamp surfaced as the create/modify date of the
    // simulator's system objects (catalog views + system procedures) in
    // sys.system_objects. Real SQL Server reports the resource-database build
    // date here; the simulator has no such artifact, so a stable constant keeps
    // the projection deterministic across runs. Never read for a semantic
    // decision — SSMS's system-object probes gate on name/existence only.
    internal static readonly DateTime SystemObjectDate = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Canonical list of the system procedures the simulator dispatches — the
    /// single source of truth shared by <c>Simulation.ResolveSystemProcedureName</c>
    /// (which builds a per-collation lookup set from it) and the
    /// <c>sys.system_objects</c> projection (which surfaces each as a <c>P</c> /
    /// <c>X</c> row). Adding a newly modeled <c>sp_*</c> / <c>xp_*</c> here both
    /// makes <c>EXEC</c> resolve it and makes it visible to SSMS's system-object
    /// existence probes. Notably <strong>absent</strong>:
    /// <c>sp_db_vardecimal_storage_format</c> — see <see cref="RegisterLegacyCompat"/>.
    /// </summary>
    internal static readonly string[] SystemProcedureNames =
    [
        // Change data capture: InvokeCaptureProcedure.
        "sp_cdc_add_job",
        "sp_cdc_change_job",
        "sp_cdc_cleanup_change_table",
        "sp_cdc_disable_db",
        "sp_cdc_disable_table",
        "sp_cdc_drop_job",
        "sp_cdc_enable_db",
        "sp_cdc_enable_table",
        "sp_cdc_get_captured_columns",
        "sp_cdc_get_ddl_history",
        "sp_cdc_help_change_data_capture",
        "sp_cdc_help_jobs",
        "sp_cdc_scan",
        "sp_cdc_start_job",
        "sp_cdc_stop_job",
        // sp_executesql: dynamic-SQL proc with a special param-def / OUTPUT
        // writeback shape parsed by ParseSpExecuteSql.
        "sp_executesql",
        // Extended-property sprocs (add / update / drop) — argument parsing +
        // target resolution via InvokeSpExtendedProperty; emitted by the bacpac
        // loader for every <SqlExtendedProperty>.
        "sp_addextendedproperty",
        "sp_updateextendedproperty",
        "sp_dropextendedproperty",
        // Linked-server sprocs: the servers, their options and their login
        // mappings.
        "sp_addlinkedserver",
        "sp_dropserver",
        "sp_addlinkedsrvlogin",
        "sp_droplinkedsrvlogin",
        "sp_helplinkedsrvlogin",
        "sp_serveroption",
        // The linked-server catalog: the server list, a connection test, a
        // server's databases and its tables' and columns' schema rowsets.
        "sp_linkedservers",
        "sp_testlinkedserver",
        "sp_catalogs",
        "sp_tables_ex",
        "sp_columns_ex",
        "sp_primarykeys",
        "sp_foreignkeys",
        "sp_table_privileges_ex",
        "sp_column_privileges_ex",
        "sp_indexes",
        "sp_set_session_context",
        // Server-level trust of an assembly by its SHA2_512 hash, which
        // CREATE ASSEMBLY asks under clr strict security.
        "sp_add_trusted_assembly",
        "sp_drop_trusted_assembly",
        "sp_getapplock",
        "sp_releaseapplock",
        // The connection reset only a TDS reset flag or RPC runs; called from
        // T-SQL it is an error.
        "sp_reset_connection",
        // Reserves a range of a sequence's values through OUTPUT parameters.
        "sp_sequence_get_range",
        // The schema-rowset procedures SQL Server's OLE DB provider reads a
        // linked server's catalog through, and the schema-lock pair it
        // brackets a four-part statement with.
        "sp_catalogs_rowset",
        "sp_catalogs_rowset2",
        "sp_check_constbytable_rowset",
        "sp_check_constbytable_rowset2",
        "sp_column_privileges_rowset",
        "sp_column_privileges_rowset2",
        "sp_columns_100_rowset",
        "sp_columns_100_rowset2",
        "sp_columns_90_rowset",
        "sp_columns_90_rowset2",
        "sp_columns_rowset",
        "sp_columns_rowset2",
        "sp_foreign_keys_rowset",
        "sp_foreign_keys_rowset2",
        "sp_foreign_keys_rowset3",
        "sp_getschemalock",
        "sp_indexes_100_rowset",
        "sp_indexes_100_rowset2",
        "sp_indexes_90_rowset",
        "sp_indexes_90_rowset2",
        "sp_indexes_rowset",
        "sp_indexes_rowset2",
        "sp_primary_keys_rowset",
        "sp_primary_keys_rowset2",
        "sp_procedure_params_100_rowset",
        "sp_procedure_params_100_rowset2",
        "sp_procedure_params_90_rowset",
        "sp_procedure_params_90_rowset2",
        "sp_procedure_params_rowset",
        "sp_procedure_params_rowset2",
        "sp_procedures_rowset",
        "sp_procedures_rowset2",
        "sp_provider_types_100_rowset",
        "sp_provider_types_90_rowset",
        "sp_provider_types_rowset",
        "sp_releaseschemalock",
        "sp_table_privileges_rowset",
        "sp_table_privileges_rowset2",
        "sp_table_statistics2_rowset",
        "sp_table_type_columns_100_rowset",
        "sp_table_type_primary_keys_rowset",
        "sp_table_types_rowset",
        "sp_table_statistics_rowset",
        "sp_tables_info_90_rowset",
        "sp_tables_info_90_rowset2",
        "sp_tables_info_90_rowset2_64",
        "sp_tables_info_90_rowset_64",
        "sp_tables_info_rowset",
        "sp_tables_info_rowset2",
        "sp_tables_info_rowset2_64",
        "sp_tables_info_rowset_64",
        "sp_tables_rowset",
        "sp_tables_rowset2",
        // Application-role activation: sp_setapprole swaps the session's
        // database principal for the role's and pins the session to its
        // database; sp_unsetapprole takes it back with the issued cookie.
        // See docs/permissions.md.
        "sp_setapprole",
        "sp_unsetapprole",
        // sp_addrolemember / sp_droprolemember: the legacy spelling of ALTER
        // ROLE … ADD | DROP MEMBER, which older deployment scripts still use.
        "sp_addrolemember",
        "sp_droprolemember",
        // sp_configure: reads / stages server-configuration options, installed
        // by RECONFIGURE. 'nested triggers' is the one option with behavior
        // wired — see docs/triggers.md.
        "sp_configure",
        // sp_rename: object / column / index rename — schema-migration tools
        // (Alembic's rename_table / alter_column, SSMS) emit it. Mutates
        // catalog state and surfaces the sev-10 "Caution" info message.
        "sp_rename",
        // sp_describe_first_result_set: the result metadata tools and ORMs
        // read without running the query, described through SET FMTONLY.
        "sp_describe_first_result_set",
        // sp_cursor_list and the sp_describe_cursor family: a session's
        // cursors described through a cursor variable they allocate; see
        // docs/cursors.md.
        "sp_cursor_list",
        "sp_describe_cursor",
        "sp_describe_cursor_columns",
        "sp_describe_cursor_tables",
        // sp_describe_undeclared_parameters: the parameter types ODBC's
        // SQLDescribeParam and JDBC's parameter metadata ask for.
        "sp_describe_undeclared_parameters",
        // Always Encrypted: what a client asks of its parameters, and a
        // module's looked at again.
        "sp_describe_parameter_encryption",
        "sp_refresh_parameter_encryption",
        // sp_refreshview / sp_refreshsqlmodule: rebind a module (a SELECT *
        // view frozen at CREATE, above all) to its sources' current shape.
        "sp_refreshview",
        "sp_refreshsqlmodule",
        // sp_recompile: marks an object's plans for recompilation — answered
        // with its confirmation, there being nothing further to mark.
        "sp_recompile",
        // The Query Store procedures, acting on a database's captured queries,
        // plans and runtime statistics; see docs/database-options.md.
        "sp_query_store_clear_hints",
        "sp_query_store_clear_message_queues",
        "sp_query_store_consistency_check",
        "sp_query_store_flush_db",
        "sp_query_store_force_plan",
        "sp_query_store_remove_plan",
        "sp_query_store_remove_plan_feedback",
        "sp_query_store_remove_query",
        "sp_query_store_reset_exec_stats",
        "sp_query_store_set_hints",
        "sp_query_store_unforce_plan",
        // sp_settriggerorder: pins a trigger first / last among the AFTER
        // triggers an action runs; see docs/triggers.md.
        "sp_settriggerorder",
        // sp_bindefault / sp_bindrule and their unbind pair: attach a CREATE
        // DEFAULT / CREATE RULE object to a column or an alias type.
        "sp_bindefault",
        "sp_bindrule",
        "sp_unbindefault",
        "sp_unbindrule",
        // sp_changedbowner: the deprecated ALTER AUTHORIZATION ON DATABASE.
        "sp_changedbowner",
        // sp_addmessage / sp_altermessage / sp_dropmessage: the user-defined
        // message registry sys.messages projects and RAISERROR / FORMATMESSAGE
        // read; see docs/control-flow.md.
        "sp_addmessage",
        "sp_altermessage",
        "sp_dropmessage",
        // sp_addtype / sp_droptype: the pre-CREATE TYPE spelling of alias types,
        // which build and run the CREATE TYPE / DROP TYPE statement.
        "sp_addtype",
        "sp_droptype",
        // The full-text procedures: the deprecated sp_help_fulltext_* reports,
        // the database switch and the thesaurus reload.
        "sp_fulltext_database",
        "sp_fulltext_load_thesaurus_file",
        "sp_help_fulltext_catalogs",
        "sp_help_fulltext_columns",
        "sp_help_fulltext_system_components",
        "sp_help_fulltext_tables",
        // sp_tableoption / sp_indexoption: the pre-ALTER spellings of a table's
        // storage options and an index's locking options.
        "sp_tableoption",
        "sp_indexoption",
        // sp_updatestats / sp_autostats / sp_createstats: the statistics
        // maintenance procedures over the per-table freshness and no_recompute
        // state sys.stats reports.
        "sp_updatestats",
        "sp_autostats",
        "sp_createstats",
        // Legacy login management over the CREATE / ALTER / DROP LOGIN statements.
        "sp_addlogin",
        "sp_defaultdb",
        "sp_defaultlanguage",
        "sp_droplogin",
        "sp_password",
        // Legacy database and server security management over the statements.
        "sp_addrole",
        "sp_addsrvrolemember",
        "sp_adduser",
        "sp_change_users_login",
        "sp_dropsrvrolemember",
        "sp_dropuser",
        "sp_droprole",
        "sp_grantdbaccess",
        "sp_helprolemember",
        "sp_helplanguage",
        "sp_helpserver",
        "sp_helpsort",
        "sp_lock",
        "sp_monitor",
        "sp_MSforeach_worker",
        "sp_revokedbaccess",
        // xp_msver returns a version/host-info table (SSMS calls it on connect);
        // xp_qv is the AlwaysOn-availability probe; xp_instance_regread and
        // xp_regread read
        // the instance and machine registry values SMO asks for.
        "xp_msver",
        "xp_qv",
        "xp_instance_regread",
        "xp_regread",
        // ...and enumerate, over the registry real's Linux server presents.
        "xp_regenumvalues",
        "xp_instance_regenumvalues",
        "xp_regenumkeys",
        "xp_instance_regenumkeys",
        // xp_getnetname: SMO's fully-qualified server name read.
        "xp_getnetname",
        // The server's disk, as backup tooling reads and tidies it.
        "xp_create_subdir",
        "xp_delete_file",
        "xp_delete_files",
        "xp_dirtree",
        "xp_fileexist",
        // The legacy wrappers over ALTER DATABASE and the application-role DDL
        // old install scripts call.
        "sp_dbcmptlevel",
        // What every database script SSMS generates calls after its CREATE.
        "sp_db_vardecimal_storage_format",
        "sp_renamedb",
        // The logical backup devices BACKUP and RESTORE name in place of a path.
        "sp_addumpdevice",
        "sp_dropdevice",
        // The legacy ownership move and the startup-procedure flag.
        "sp_changeobjectowner",
        "sp_procoption",
        // The prepared-statement procedures written as EXEC text, over the
        // handles their TDS RPC form shares.
        "sp_prepare",
        "sp_execute",
        "sp_prepexec",
        "sp_unprepare",
        // The API server cursor procedures written as EXEC text, over the
        // handles their TDS RPC form shares.
        "sp_cursor",
        "sp_cursorclose",
        "sp_cursorexecute",
        "sp_cursorfetch",
        "sp_cursoropen",
        "sp_cursoroption",
        "sp_cursorprepare",
        "sp_cursorprepexec",
        "sp_cursorunprepare",
        // The health report the failover machinery reads.
        "sp_server_diagnostics",
        // The compression estimate, over the simulator's own page counts.
        "sp_estimate_data_compression_savings",
        // The plan guides and the forced-parameterization template they take.
        "sp_create_plan_guide",
        "sp_control_plan_guide",
        "sp_get_query_template",
        "sp_addapprole",
        "sp_dropapprole",
        "sp_approlepassword",
        // xp_cmdshell, the OLE Automation procedures and Database Mail's
        // extended procedures, refused as blocked components while their
        // configuration options are off.
        "sp_OACreate",
        "sp_OADestroy",
        "sp_OAGetErrorInfo",
        "sp_OAGetProperty",
        "sp_OAMethod",
        "sp_OASetProperty",
        "sp_OAStop",
        "xp_cmdshell",
        "xp_sysmail_activate",
        "xp_sysmail_attachment_load",
        "xp_sysmail_format_query",
        // The error log: its readers, its cycle and xp_logevent's writes.
        "sp_cycle_errorlog",
        "sp_enumerrorlogs",
        // The Agent alert settings and the orphaned Windows logins, which
        // sp_Blitz reads.
        "sp_MSgetalertinfo",
        "sp_validatelogins",
        // The SSMS-era helpers tools and old scripts still call.
        "sp_MStablespace",
        "sp_MSindexspace",
        "sp_MShelpindex",
        "sp_MShelptype",
        "sp_MShelpcolumns",
        "sp_MSdependencies",
        // The Windows principals the Linux server is installed with: what the
        // server knows of one, and the legacy grant / deny / revoke trio.
        "xp_logininfo",
        "sp_grantlogin",
        "sp_denylogin",
        "sp_revokelogin",
        "sp_readerrorlog",
        "xp_enumerrorlogs",
        "xp_logevent",
        "xp_readerrorlog",
        // SQL Trace's procedures.
        "sp_trace_create",
        "sp_trace_generateevent",
        "sp_trace_setevent",
        "sp_trace_setfilter",
        "sp_trace_setstatus",
        // SQL Server Audit's user-defined record.
        "sp_audit_write",
        // sp_tablecollations_100: SqlClient's SqlBulkCopy metadata batch calls
        // it (`exec ..sp_tablecollations_100 N'[schema].[table]'`) to read the
        // destination columns' TDS collation structures before streaming rows.
        "sp_tablecollations_100",
        "sp_tablecollations",
        "sp_tablecollations_90",
        // sp_datatype_info_100: the ODBC SQLGetTypeInfo backing proc — ODBC
        // Driver 18 / JDBC call it on connect to learn each type's
        // precision/scale, so temporal parameters bind at the right scale.
        "sp_datatype_info",
        "sp_datatype_info_100",
        "sp_datatype_info_90",
        "sp_datatype_info_170",
        // sp_tables / sp_columns_100: the ODBC SQLTables / SQLColumns backing
        // procs — JDBC's DatabaseMetaData.getTables / getColumns (Hibernate
        // schema validation, generic tooling) call them on connect to
        // enumerate the live catalog. Unlike sp_datatype_info_100's static
        // type table, these project the current database's schema objects.
        "sp_tables",
        "sp_columns",
        "sp_columns_90",
        "sp_columns_100",
        "sp_columns_170",
        // sp_pkeys / sp_statistics_100 / sp_stored_procedures: the ODBC
        // SQLPrimaryKeys / SQLStatistics / SQLProcedures backing procs — JDBC's
        // DatabaseMetaData.getPrimaryKeys / getIndexInfo / getProcedures call
        // them to enumerate the current database's keys, indexes, and stored
        // procedures.
        "sp_pkeys",
        // Detaching a database to its files and attaching it from them.
        "sp_attach_db",
        "sp_attach_single_file_db",
        "sp_detach_db",
        // The ODBC catalog procedures over user-defined table types.
        "sp_table_types",
        "sp_table_type_columns_100",
        "sp_table_type_pkeys",
        // sp_fkeys: SQLForeignKeys — JDBC's getImportedKeys / getExportedKeys.
        "sp_fkeys",
        "sp_statistics",
        "sp_statistics_100",
        // sp_server_info / sp_databases: ODBC's SQLGetInfo attribute list and
        // its catalog (database) list.
        "sp_server_info",
        "sp_databases",
        "sp_stored_procedures",
        // SQLProcedureColumns — a procedure's or function's return value and
        // parameters.
        "sp_sproc_columns",
        "sp_sproc_columns_100",
        "sp_sproc_columns_90",
        // SQLTablePrivileges / SQLColumnPrivileges.
        "sp_table_privileges",
        "sp_column_privileges",
        // SQLSpecialColumns.
        "sp_special_columns",
        "sp_special_columns_100",
        "sp_special_columns_90",
        // The sp_help family — the formatted-metadata procs interactive
        // sessions and SSMS's scripting fall back on. sp_help delegates to
        // sp_helpindex / sp_helpconstraint for its per-table detail sets;
        // sp_helptext reads the same stored module definition sys.sql_modules
        // and OBJECT_DEFINITION project. See docs/catalog-views.md.
        "sp_help",
        "sp_helpconstraint",
        "sp_helpindex",
        "sp_helptext",
        // sp_helpdb / sp_helpfile / sp_helpuser / sp_helptrigger: the same
        // formatted-metadata family one scope out — the database list, its file
        // allocation on its own, the database's users and roles, and a table's
        // or view's DML triggers.
        "sp_helpdb",
        "sp_helpfile",
        "sp_helptrigger",
        "sp_helpuser",
        // sp_helprotect / sp_helpstats: the permission report over
        // sys.database_permissions' object and statement rows, and a table's
        // or indexed view's statistics.
        "sp_helprotect",
        "sp_helpstats",
        // sp_helpsrvrole / sp_helpsrvrolemember: the fixed server roles and
        // their members, over sys.server_role_members.
        "sp_helpsrvrole",
        "sp_helpsrvrolemember",
        // The database-role, filegroup, device and Windows-group reports, and
        // the session-binding and name-validation procedures.
        "sp_helprole",
        "sp_helpdbfixedrole",
        "sp_dbfixedrolepermission",
        "sp_helpfilegroup",
        "sp_helpdevice",
        "sp_helpntgroup",
        // sp_helplogins / sp_helpextendedproc: the logins with the users they
        // map to, and the extended procedures.
        "sp_helplogins",
        "sp_helpextendedproc",
        "sp_getbindtoken",
        "sp_bindsession",
        "sp_validname",
        // sp_depends: the deprecated dependency report, over the same analysis
        // sys.sql_expression_dependencies and the dm_sql_referen*_entities pair
        // project. See docs/catalog-views.md.
        "sp_depends",
        // sp_spaceused: the size report for one object or the whole database,
        // computed from the same page counts sys.dm_db_partition_stats projects.
        "sp_spaceused",
        // sp_who / sp_who2: the session lists, projected over the live
        // connection registry with the lock manager supplying the blocking spid.
        "sp_who",
        "sp_who2",
        // sp_MSforeachdb / sp_MSforeachtable: run command templates once per
        // accessible database / per user table, with that name substituted for
        // each '?'.
        "sp_MSforeachdb",
        "sp_MSforeachtable",
        // sp_xml_preparedocument / sp_xml_removedocument: the session-scoped
        // document store OPENXML reads. See docs/xml.md.
        "sp_xml_preparedocument",
        "sp_xml_removedocument",
        // The metadata procedures SqlClient calls itself: DeriveParameters'
        // parameter list and GetSchema's column and index collections.
        "sp_procedure_params_100_managed",
        "sp_procedure_params_managed",
        "sp_columns_managed",
        "sp_indexes_managed",
        "sp_indexcolumns_managed",
        // The host and maintenance procedures DBA scripts call.
        "xp_fixeddrives",
        "xp_loginconfig",
        "xp_servicecontrol",
        "sp_srvrolepermission",
        "sp_sqlexec",
        "sp_flush_log",
        "sp_resetstatus",
        "sp_clean_db_free_space",
        "sp_clean_db_file_free_space",
    ];

    /// <summary>
    /// Registers the legacy SQL-Server-2000 compatibility views
    /// (<c>sysobjects</c> / <c>sysusers</c>) and <c>sys.system_objects</c>.
    /// <para>
    /// <c>sysobjects</c> / <c>sysusers</c> live in the <c>sys</c> schema but
    /// resolve <em>unqualified</em> (probe-confirmed against SQL Server 2025:
    /// bare <c>SELECT … FROM sysobjects</c> works, while bare <c>objects</c> /
    /// <c>tables</c> raise Msg 208). They are registered under both the bare
    /// leaf key (the 1-part resolution path in
    /// <see cref="Parser.BatchContext.TryResolveCatalogView"/>) and the
    /// <c>sys.&lt;name&gt;</c> key (the 2-part path). SSMS's aggregate-function
    /// enumeration joins them:
    /// <c>… FROM sysobjects so JOIN sysusers su ON so.uid = su.uid …</c>, so the
    /// mapping <c>sysobjects.id = object_id</c>, <c>sysobjects.uid = schema_id</c>,
    /// and <c>sysusers.uid = principal_id</c> is load-bearing (the fixed
    /// schema/principal ids coincide — dbo = 1, sys = 4, …).
    /// </para>
    /// <para>
    /// <c>sys.system_objects</c> is an <em>honest</em> projection of the
    /// simulator's actual system surface: the modeled catalog views (as
    /// <c>V</c> rows carrying <see cref="CatalogView.ObjectId"/>) plus the
    /// modeled system procedures (<see cref="SystemProcedureNames"/>). It
    /// deliberately does <strong>not</strong> list
    /// <c>sp_db_vardecimal_storage_format</c> — SSMS's Database-Properties
    /// vardecimal probe gates <c>insert #tmp exec sys.sp_db_vardecimal_storage_format</c>
    /// on <c>if exists (select … from sys.system_objects where name =
    /// N'sp_db_vardecimal_storage_format')</c>; the honest absence makes SSMS
    /// skip the (unmodeled) proc call and read vardecimal storage as OFF, which
    /// is the correct simulator answer.
    /// </para>
    /// </summary>
    private static void RegisterLegacyCompat(Dictionary<string, CatalogView> views)
    {
        RegisterSysobjects(views);
        RegisterSyscolumns(views);
        RegisterSysusers(views);
        RegisterSystemObjects(views);
        RegisterSptValues(views);
        RegisterSysconfigures(views);
        RegisterSyscomments(views);
    }

    /// <summary>
    /// Registers the legacy <c>syscomments</c> compatibility view: every SQL
    /// module's, rule's, default's and CHECK / DEFAULT constraint's definition,
    /// cut into 4000-character rows numbered by <c>colid</c>, with its UTF-16
    /// bytes in <c>ctext</c>. A procedure's rows are <c>number</c> 1 and a
    /// numbered procedure's its own number; everything else's 0. A module
    /// created <c>WITH ENCRYPTION</c> keeps one row with NULL text,
    /// <c>status</c> 1, <c>texttype</c> 6 and <c>encrypted</c> set (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    private static void RegisterSyscomments(Dictionary<string, CatalogView> views)
    {
        HeapColumn[] columns =
        [
            new("id", SqlType.Int32, null, false),
            new("number", SqlType.SmallInt, null, true),
            new("colid", SqlType.SmallInt, null, false),
            new("status", SqlType.SmallInt, null, false),
            new("ctext", SqlType.Varbinary, 8000, true),
            new("texttype", SqlType.SmallInt, null, true),
            new("language", SqlType.SmallInt, null, true),
            new("encrypted", SqlType.Bit, null, false),
            new("compressed", SqlType.Bit, null, false),
            new("text", SqlType.NVarchar, 4000, true),
        ];
        var view = new CatalogView("syscomments", columns, static (_, database) => EnumerateSyscomments(database));
        views["syscomments"] = view;
        views["sys.syscomments"] = view;
    }

    private static IEnumerable<SqlValue[]> EnumerateSyscomments(Database database)
    {
        var entries = new List<(int Id, short Number, string? Text)>();
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var obj in schema.SchemaObjects())
            {
                switch (obj)
                {
                    case Procedure procedure:
                        entries.Add((procedure.ObjectId, 1, procedure.DefinitionText));
                        foreach (var (number, member) in procedure.Numbered ?? [])
                            entries.Add((procedure.ObjectId, number, member.DefinitionText));
                        break;
                    case BindableObject:
                    case var module when SchemaObject.IsSqlModule(module):
                        entries.Add((obj.ObjectId, 0, obj.DefinitionText));
                        break;
                    case HeapTable table:
                        foreach (var check in table.CheckConstraints)
                            entries.Add((check.ObjectId, 0, check.Definition));
                        foreach (var column in table.Columns)
                        {
                            if (column.DefaultConstraint is { } defaultConstraint)
                                entries.Add((defaultConstraint.ObjectId, 0, defaultConstraint.Definition));
                        }
                        break;
                }
            }
        }
        foreach (var (_, ddlTrigger) in database.DdlTriggers)
            entries.Add((ddlTrigger.ObjectId, 0, ddlTrigger.DefinitionText));
        entries.Sort(static (a, b) => a.Id != b.Id ? a.Id.CompareTo(b.Id) : a.Number.CompareTo(b.Number));

        var falseBit = SqlValue.FromBoolean(false);
        var zero = SqlValue.FromInt16(0);
        foreach (var (id, number, text) in entries)
        {
            if (text is null)
            {
                yield return [
                    SqlValue.FromInt32(id), SqlValue.FromInt16(number), SqlValue.FromInt16(1), SqlValue.FromInt16(1),
                    SqlValue.Null(SqlType.Varbinary), SqlValue.FromInt16(6), zero, SqlValue.FromBoolean(true), falseBit,
                    SqlValue.Null(SqlType.NVarchar),
                ];
                continue;
            }
            var colid = (short)1;
            for (var start = 0; start < text.Length || colid == 1; start += 4000)
            {
                var chunk = text.Substring(start, Math.Min(4000, text.Length - start));
                yield return [
                    SqlValue.FromInt32(id), SqlValue.FromInt16(number), SqlValue.FromInt16(colid++), zero,
                    SqlValue.FromVarbinary(System.Text.Encoding.Unicode.GetBytes(chunk)), SqlValue.FromInt16(2), zero, falseBit, falseBit,
                    SqlValue.FromNVarchar(chunk),
                ];
            }
        }
    }

    /// <summary>
    /// Registers the legacy <c>sysconfigures</c> compatibility view — the
    /// SQL-Server-2000-shaped projection of the server configuration catalog
    /// that DacFx's bacpac-export preamble reads
    /// (<c>SELECT [c].[value] FROM [master].[dbo].[sysconfigures] AS [c] WITH
    /// (NOLOCK) WHERE [c].[config] = 1126</c>). Probe-confirmed against SQL
    /// Server 2025: it resolves from every database under the bare leaf
    /// (<c>sysconfigures</c>), the <c>sys.</c> qualifier, and the <c>dbo.</c>
    /// qualifier — the three-part <c>master.dbo.sysconfigures</c> form DacFx
    /// uses routes through the <c>dbo.</c> key. Not master-scoped (unlike
    /// <c>spt_values</c>): every database exposes it.
    /// <para>
    /// Four columns (<c>value int</c>, <c>config int</c>, <c>comment
    /// nvarchar</c>, <c>status smallint</c>) — narrower than
    /// <c>sys.configurations</c>, and with no <c>name</c> column
    /// (probe-confirmed: selecting <c>name</c> raises Msg 207). Rows mirror
    /// <see cref="ConfigurationData"/>: <c>value</c> = the configured value,
    /// <c>config</c> = configuration_id, <c>comment</c> = description, and
    /// <c>status</c> = <c>is_dynamic + 2 * is_advanced</c> (probe-confirmed
    /// mapping — config 1126 reports status 3 = dynamic + advanced, config 102
    /// reports 1 = dynamic only).
    /// </para>
    /// </summary>
    private static void RegisterSysconfigures(Dictionary<string, CatalogView> views)
    {
        HeapColumn[] columns =
        [
            new("value", SqlType.Int32, null, true),
            new("config", SqlType.Int32, null, false),
            new("comment", SqlType.NVarchar, 255, false),
            new("status", SqlType.SmallInt, null, true),
        ];
        // The stock rows are built here rather than in a static field because
        // they read ConfigurationData, which lives in a sibling partial whose
        // static initializers may not have run yet.
        var stockRows = BuildSysconfiguresRows();
        var view = new CatalogView("sysconfigures", columns, (batch, _) => SysconfiguresRowsFor(batch.Connection.Simulation, stockRows));
        views["sysconfigures"] = view;
        views["sys.sysconfigures"] = view;
        views["dbo.sysconfigures"] = view;
    }

    /// <summary>
    /// The stock <c>sysconfigures</c> rows, with the simulation's
    /// <c>sp_configure</c> writes layered over the <c>value</c> column so the
    /// legacy projection agrees with <c>sys.configurations</c>. The narrower
    /// legacy shape carries only the staged value, not the installed one.
    /// </summary>
    private static SqlValue[][] SysconfiguresRowsFor(Simulation simulation, SqlValue[][] stockRows)
    {
        if (simulation.ServerConfiguration.IsEmptyLockFree() && !simulation.EnableClr)
            return stockRows;

        var rows = (SqlValue[][])stockRows.Clone();
        for (var i = 0; i < rows.Length; i++)
        {
            var (configured, _) = EffectiveConfigurationValues(simulation, i);
            if (configured == ConfigurationData[i].Value)
                continue;

            var row = (SqlValue[])rows[i].Clone();
            row[0] = SqlValue.FromInt32(configured);
            rows[i] = row;
        }

        return rows;
    }

    private static SqlValue[][] BuildSysconfiguresRows()
    {
        var rows = new SqlValue[ConfigurationData.Length][];
        for (var i = 0; i < ConfigurationData.Length; i++)
        {
            var (id, _, value, _, _, _, description, isDynamic, isAdvanced) = ConfigurationData[i];
            var status = (short)((isDynamic ? 1 : 0) + (isAdvanced ? 2 : 0));
            rows[i] =
            [
                SqlValue.FromInt32(value),
                SqlValue.FromInt32(id),
                SqlValue.FromNVarchar(description),
                SqlValue.FromInt16(status),
            ];
        }

        return rows;
    }

    /// <summary>
    /// Registers <c>master.dbo.spt_values</c> — the static SQL-Server compatibility
    /// helper table (a <c>dbo</c>-schema table in <c>master</c>, not a catalog
    /// view). SMO's Table space math reads it for the page size:
    /// <c>select @PageSize = v.low / 1024.0 from master.dbo.spt_values v where
    /// v.number = 1 and v.type = 'E'</c> (the <c>WINDOWS/NT</c> row, <c>low</c> =
    /// 8192 → 8 KB). The table is registered under the <c>dbo.spt_values</c> key
    /// (serving the 3-part <c>master.dbo.spt_values</c> and 2-part
    /// <c>dbo.spt_values</c> forms) and the bare <c>spt_values</c> key (the
    /// unqualified 1-part form), both marked <see cref="CatalogView.MasterScoped"/>
    /// so they bind only when the reference lands in <c>master</c> —
    /// <see cref="Parser.BatchContext.TryResolveCatalogView"/> enforces it.
    /// <para>
    /// Only the two type codes SMO / SSMS actually reference are modeled: type
    /// <c>'E'</c> (the four environment rows, probe-confirmed — the load-bearing
    /// page-size source) and type <c>'P'</c> (the 2048-row power-of-2 helper,
    /// <c>number</c> 0..2047 with <c>low = number / 8 + 1</c>, <c>high =
    /// 1 &lt;&lt; (number % 8)</c>, <c>name</c> NULL — the commonly-referenced
    /// bitmask/numbers helper). The other ~27 type codes a live <c>master</c>
    /// carries (A/B/D/D2/DBR/…) are deliberately omitted; no modeled tooling reads
    /// them. Shape probe-confirmed (SQL Server 2025): <c>name nvarchar(35)</c>,
    /// <c>number int</c>, <c>type nchar(3)</c>, <c>low</c>/<c>high</c>/<c>status
    /// int</c>. Static data — the row generator ignores the database argument.
    /// </para>
    /// </summary>
    private static void RegisterSptValues(Dictionary<string, CatalogView> views)
    {
        var nameType = NVarcharSqlType.Get(35, Collation.Baseline, Coercibility.Implicit);
        var typeType = NCharSqlType.Get(3, Collation.Baseline, Coercibility.Implicit);
        HeapColumn[] columns =
        [
            new("name", nameType, 35, true),
            new("number", SqlType.Int32, null, false),
            new("type", typeType, 3, false),
            new("low", SqlType.Int32, null, true),
            new("high", SqlType.Int32, null, true),
            new("status", SqlType.Int32, null, true),
        ];
        var rows = BuildSptValuesRows(nameType, typeType);
        var view = new CatalogView("spt_values", columns, (_, _) => rows, masterScoped: true);
        views["dbo.spt_values"] = view;
        views["spt_values"] = view;
    }

    /// <summary>
    /// Materializes the <c>master.dbo.spt_values</c> rows once: the four
    /// type <c>'E'</c> environment rows (probe-confirmed values) followed by the
    /// 2048 type <c>'P'</c> power-of-2 rows (<c>number</c> 0..2047).
    /// </summary>
    private static SqlValue[][] BuildSptValuesRows(NVarcharSqlType nameType, NCharSqlType typeType)
    {
        var typeE = SqlValue.FromNChar(typeType, "E");
        var typeP = SqlValue.FromNChar(typeType, "P");
        var nullName = SqlValue.Null(nameType);
        var nullInt = SqlValue.Null(SqlType.Int32);
        var status0 = SqlValue.FromInt32(0);

        SqlValue[] ERow(int number, string name, int low) =>
        [
            SqlValue.FromNVarchar(nameType, name),
            SqlValue.FromInt32(number),
            typeE,
            SqlValue.FromInt32(low),
            nullInt,
            status0,
        ];

        var rows = new SqlValue[4 + 2048][];
        rows[0] = ERow(0, "SQLSERVER HOST TYPE", 0);
        rows[1] = ERow(1, "WINDOWS/NT", 8192);
        rows[2] = ERow(2, "int high bit", int.MinValue);
        rows[3] = ERow(3, "int4 high byte", 1);
        for (var number = 0; number < 2048; number++)
        {
            rows[4 + number] =
            [
                nullName,
                SqlValue.FromInt32(number),
                typeP,
                SqlValue.FromInt32((number / 8) + 1),
                SqlValue.FromInt32(1 << (number % 8)),
                status0,
            ];
        }
        return rows;
    }

    private static void RegisterSysobjects(Dictionary<string, CatalogView> views)
    {
        HeapColumn[] columns =
        [
            new("name", SqlType.SystemName, 128, false),
            new("id", SqlType.Int32, null, false),
            new("xtype", CharSqlType.Get(2, Collation.Baseline, Coercibility.Implicit), 2, false),
            new("uid", SqlType.SmallInt, null, true),
            new("info", SqlType.SmallInt, null, true),
            new("status", SqlType.Int32, null, true),
            new("base_schema_ver", SqlType.Int32, null, true),
            new("replinfo", SqlType.Int32, null, true),
            new("parent_obj", SqlType.Int32, null, false),
            new("crdate", SqlType.DateTime, null, false),
            new("ftcatid", SqlType.SmallInt, null, true),
            new("schema_ver", SqlType.Int32, null, true),
            new("stats_schema_ver", SqlType.Int32, null, true),
            new("type", CharSqlType.Get(2, Collation.Baseline, Coercibility.Implicit), 2, true),
            new("userstat", SqlType.SmallInt, null, true),
            new("sysstat", SqlType.SmallInt, null, true),
            new("indexdel", SqlType.SmallInt, null, true),
            new("refdate", SqlType.DateTime, null, false),
            new("version", SqlType.Int32, null, true),
            new("deltrig", SqlType.Int32, null, true),
            new("instrig", SqlType.Int32, null, true),
            new("updtrig", SqlType.Int32, null, true),
            new("seltrig", SqlType.Int32, null, true),
            new("category", SqlType.Int32, null, true),
            new("cache", SqlType.SmallInt, null, true),
        ];
        var view = new CatalogView("sysobjects", columns, EnumerateSysobjects);
        views["sysobjects"] = view;
        views["sys.sysobjects"] = view;
    }

    private static void RegisterSysusers(Dictionary<string, CatalogView> views)
    {
        HeapColumn[] columns =
        [
            new("uid", SqlType.SmallInt, null, true),
            new("status", SqlType.SmallInt, null, true),
            new("name", SqlType.SystemName, 128, false),
            new("sid", SqlType.Varbinary, 85, true),
            new("roles", SqlType.Varbinary, 2048, true),
            new("createdate", SqlType.DateTime, null, false),
            new("updatedate", SqlType.DateTime, null, false),
            new("altuid", SqlType.SmallInt, null, true),
            new("password", SqlType.Varbinary, 256, true),
            new("gid", SqlType.SmallInt, null, true),
            new("environ", SqlType.Varchar, 255, true),
            new("hasdbaccess", SqlType.Int32, null, true),
            new("islogin", SqlType.Int32, null, true),
            new("isntname", SqlType.Int32, null, true),
            new("isntgroup", SqlType.Int32, null, true),
            new("isntuser", SqlType.Int32, null, true),
            new("issqluser", SqlType.Int32, null, true),
            new("isaliased", SqlType.Int32, null, true),
            new("issqlrole", SqlType.Int32, null, true),
            new("isapprole", SqlType.Int32, null, true),
        ];
        var view = new CatalogView("sysusers", columns, EnumerateSysusers);
        views["sysusers"] = view;
        views["sys.sysusers"] = view;
    }

    private static void RegisterSystemObjects(Dictionary<string, CatalogView> views)
    {
        HeapColumn[] columns =
        [
            new("object_id", SqlType.Int32, null, false),
            new("name", SqlType.SystemName, 128, false),
            new("schema_id", SqlType.Int32, null, false),
            new("parent_object_id", SqlType.Int32, null, true),
            new("principal_id", SqlType.Int32, null, true),
            new("type", charTwo, 2, false),
            new("type_desc", nvarchar60Catalog, 60, true),
            new("create_date", SqlType.DateTime, null, false),
            new("modify_date", SqlType.DateTime, null, false),
            new("is_ms_shipped", SqlType.Bit, null, true),
        ];
        views["sys.system_objects"] = new CatalogView("system_objects", columns, EnumerateSystemObjects);
    }

    /// <summary>
    /// Projects one <c>sysobjects</c> row per schema object and one per
    /// constraint of a table, DEFAULTs included, as sys.objects lists them.
    /// <c>xtype</c> is that view's type; the older <c>type</c> calls a PRIMARY
    /// KEY or UNIQUE constraint <c>K</c>. <c>sysstat</c> is a code per type, a
    /// trigger's <c>deltrig</c> its parent, and a table's <c>deltrig</c>,
    /// <c>instrig</c> and <c>updtrig</c> its first trigger for the action, of
    /// either kind (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysobjects(Parser.BatchContext batch, Database database)
    {
        var zeroSmall = SqlValue.FromInt16(0);
        var zeroInt = SqlValue.FromInt32(0);
        var primaryKeyType = SqlValue.FromChar(charTwo, "PK");
        var uniqueType = SqlValue.FromChar(charTwo, "UQ");
        var keyType = SqlValue.FromChar(charTwo, "K ");
        var checkType = SqlValue.FromChar(charTwo, "C ");
        var defaultType = SqlValue.FromChar(charTwo, "D ");
        var fkType = SqlValue.FromChar(charTwo, "F ");

        SqlValue[] Row(
            string name, int id, SqlValue typeCode, int schemaId, int parentObj, DateTime crdate, DateTime refdate,
            short userstat = 0, short sysstat = 0, int category = 0, SqlValue? xtype = null, int deltrig = 0, int instrig = 0, int updtrig = 0) =>
        [
            SqlValue.FromSystemName(name),
            SqlValue.FromInt32(id),
            xtype ?? typeCode,
            SqlValue.FromInt16((short)schemaId),
            zeroSmall,
            zeroInt,
            zeroInt,
            zeroInt,
            SqlValue.FromInt32(parentObj),
            SqlValue.FromDateTime(crdate),
            zeroSmall,
            zeroInt,
            zeroInt,
            typeCode,
            SqlValue.FromInt16(userstat),
            SqlValue.FromInt16(sysstat),
            zeroSmall,
            SqlValue.FromDateTime(refdate),
            zeroInt,
            SqlValue.FromInt32(deltrig),
            SqlValue.FromInt32(instrig),
            SqlValue.FromInt32(updtrig),
            zeroInt,
            SqlValue.FromInt32(category),
            zeroSmall,
        ];

        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var obj in schema.SchemaObjects().Concat(TempCatalogTables(schema, batch)).OrderBy(o => o.ObjectId))
            {
                var typeCode = SqlValue.FromChar(charTwo, obj.ObjectTypeCode);
                if (obj is not HeapTable t)
                {
                    var parentObj = obj is Trigger trigger ? trigger.Parent.ObjectId : 0;
                    yield return Row(obj.Name, obj.ObjectId, typeCode, obj.SchemaId, parentObj, obj.CreateDate, obj.ModifyDate, sysstat: SysstatOf(obj.ObjectTypeCode), deltrig: parentObj);
                    continue;
                }

                var triggers = Simulation.TriggersAttachedTo(batch, t);
                int FirstFor(TriggerActions action) => triggers.Where(trigger => (trigger.Actions & action) != 0).Select(static trigger => trigger.ObjectId).DefaultIfEmpty().Min();
                yield return Row(
                    t.CatalogName, t.ObjectId, typeCode, t.SchemaId, 0, t.CreateDate, t.ModifyDate, userstat: 1, sysstat: SysstatOf(t.ObjectTypeCode),
                    deltrig: FirstFor(TriggerActions.Delete), instrig: FirstFor(TriggerActions.Insert), updtrig: FirstFor(TriggerActions.Update));
                foreach (var key in t.KeyConstraints)
                {
                    yield return Row(
                        key.Name, key.ObjectId, keyType, t.SchemaId, t.ObjectId, t.CreateDate, t.ModifyDate, sysstat: 9,
                        xtype: key.Kind == KeyConstraintKind.PrimaryKey ? primaryKeyType : uniqueType);
                }
                foreach (var chk in t.CheckConstraints)
                    yield return Row(chk.Name, chk.ObjectId, checkType, t.SchemaId, t.ObjectId, t.CreateDate, t.ModifyDate, sysstat: 10);
                foreach (var column in t.Columns)
                {
                    if (column.DefaultConstraint is { } df)
                        yield return Row(df.Name, df.ObjectId, defaultType, t.SchemaId, t.ObjectId, df.CreateDate, df.ModifyDate, sysstat: 6, category: 2048);
                }
                foreach (var fk in t.OutgoingForeignKeys)
                    yield return Row(fk.Name, fk.ObjectId, fkType, t.SchemaId, t.ObjectId, t.CreateDate, t.ModifyDate, sysstat: 11);
            }
        }
        // The system tables and shipped queues, category 2 and a system base
        // table's userstat / sysstat 1, refdate their creation (probed
        // 2026-10-16 against SQL Server 2025).
        foreach (var table in SystemTableObjects(database))
        {
            var created = table.CreateDate ?? SysDatabasesCreateDate;
            var stat = table.IsInternal ? (short)0 : (short)1;
            yield return Row(table.Name, table.ObjectId, SqlValue.FromChar(charTwo, table.TypeCode), Database.SysSchemaId, table.ParentObjectId, created, created, stat, stat, category: 2);
        }
        var queueType = SqlValue.FromChar(charTwo, "SQ");
        foreach (var queue in database.ServiceBroker.SystemQueues)
            yield return Row(queue.Name, queue.ObjectId, queueType, queue.SchemaId, 0, queue.CreateDate, queue.CreateDate, category: 2);
    }

    // sysobjects.sysstat for an object of the type.
    private static short SysstatOf(string typeCode) => typeCode.TrimEnd() switch
    {
        "D" => 6,
        "P" => 4,
        "R" => 7,
        "TR" => 8,
        "U" => 3,
        "V" => 2,
        _ => 0,
    };

    /// <summary>
    /// Projects <c>sysusers</c> over <see cref="Database.Principals"/> — the
    /// fixed principals (public = 0, dbo = 1, guest = 2, INFORMATION_SCHEMA = 3,
    /// sys = 4) plus any CREATE USER / CREATE ROLE principals. <c>uid =
    /// principal_id</c>, which coincides with <c>schema_id</c> for the fixed
    /// principals so the <c>sysobjects.uid = sysusers.uid</c> join lands.
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysusers(Parser.BatchContext batch, Database database)
    {
        _ = batch;
        var zeroSmall = SqlValue.FromInt16(0);
        var zeroInt = SqlValue.FromInt32(0);
        var oneInt = SqlValue.FromInt32(1);
        var nullSid = SqlValue.Null(SqlType.Varbinary);
        var nullVarchar = SqlValue.Null(SqlType.Varchar);
        foreach (var p in database.Principals.EnumerateValues().OrderBy(p => p.PrincipalId))
        {
            var isUser = Collation.Baseline.Equals(p.TypeCode, "S") || Collation.Baseline.Equals(p.TypeCode, "U") || Collation.Baseline.Equals(p.TypeCode, "G");
            var isRole = Collation.Baseline.Equals(p.TypeCode, "R");
            var isAppRole = Collation.Baseline.Equals(p.TypeCode, "A");
            var hasDbAccess = isUser && (Collation.Baseline.Equals(p.Name, "dbo") || p.PrincipalId > 4);
            var createDate = SqlValue.FromDateTime(p.CreateDate);
            yield return
            [
                SqlValue.FromInt16((short)p.PrincipalId),
                zeroSmall,
                SqlValue.FromSystemName(p.Name),
                nullSid,
                nullSid,
                createDate,
                createDate,
                zeroSmall,
                nullSid,
                zeroSmall,
                nullVarchar,
                hasDbAccess ? oneInt : zeroInt,
                isUser ? oneInt : zeroInt,
                zeroInt,
                zeroInt,
                zeroInt,
                isUser ? oneInt : zeroInt,
                zeroInt,
                isRole ? oneInt : zeroInt,
                isAppRole ? oneInt : zeroInt,
            ];
        }
    }

    /// <summary>
    /// Honest projection of the simulator's system surface for
    /// <c>sys.system_objects</c>: the <see cref="SystemObjects"/> rows.
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSystemObjects(Parser.BatchContext batch, Database database)
    {
        _ = database;
        _ = batch;
        var nullInt = SqlValue.Null(SqlType.Int32);
        var isMsShipped = SqlValue.FromBoolean(true);
        var createDate = SqlValue.FromDateTime(SystemObjectDate);
        foreach (var system in SystemObjects.Value)
        {
            yield return
            [
                SqlValue.FromInt32(system.ObjectId),
                SqlValue.FromSystemName(system.Name),
                SqlValue.FromInt32(system.SchemaId),
                nullInt,
                nullInt,
                SqlValue.FromChar(charTwo, system.Type),
                SqlValue.FromString(nvarchar60Catalog, system.TypeDesc),
                createDate,
                createDate,
                isMsShipped,
            ];
        }
    }

    /// <summary>
    /// One system object: a catalog view (type <c>V</c>, schema <c>sys</c> or
    /// <c>INFORMATION_SCHEMA</c>) — or the shipped table one stands for
    /// (<c>U</c>, <paramref name="table"/>) — or a modeled system procedure
    /// (<c>P</c>, or <c>X</c> for the extended ones).
    /// </summary>
    internal readonly struct SystemObject(int objectId, string name, int schemaId, string type, string typeDesc, CatalogView? table = null)
    {
        /// <summary>The catalog view reading a shipped table's rows, for a <c>U</c> object.</summary>
        public readonly CatalogView? Table = table;

        public readonly int ObjectId = objectId;
        public readonly string Name = name;
        public readonly int SchemaId = schemaId;
        public readonly string Type = type;
        public readonly string TypeDesc = typeDesc;

        /// <summary>
        /// Whether the object is a T-SQL module — every kind but an extended
        /// procedure and a table — and so has a <c>sys.system_sql_modules</c> row and
        /// answers the module-scoped OBJECTPROPERTY names.
        /// </summary>
        public readonly bool IsModule = type is not ("X " or "U ");

        /// <summary>
        /// Whether <c>ExecIsQuotedIdentOn</c> finds QUOTED_IDENTIFIER on, which
        /// it doesn't for the <c>INFORMATION_SCHEMA</c> views, the Query Store
        /// views and some others by name (probed 2026-12-31 against SQL Server
        /// 2025).
        /// </summary>
        public readonly bool UsesQuotedIdentifier = type != "X "
            && schemaId != Database.InformationSchemaId
            && !name.StartsWith("query_store_", StringComparison.OrdinalIgnoreCase)
            && !name.StartsWith("database_query_store_", StringComparison.OrdinalIgnoreCase)
            && !name.StartsWith("sp_MS", StringComparison.OrdinalIgnoreCase)
            && !name.StartsWith("fn_varbintohex", StringComparison.OrdinalIgnoreCase)
            && !name.EndsWith("_managed", StringComparison.OrdinalIgnoreCase)
            && name is not ("dm_broker_activated_tasks" or "dm_broker_queue_monitors" or "query_context_settings" or "sp_enumerrorlogs" or "sp_readerrorlog" or "spatial_reference_systems");

        /// <summary>Whether <c>ExecIsAnsiNullsOn</c> finds ANSI_NULLS on, as it does but for two functions.</summary>
        public readonly bool UsesAnsiNulls = type != "X " && !name.StartsWith("fn_varbintohex", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether a registered catalog view is one real implements as an inline
    /// table-valued function, read with arguments — <c>sys.fn_helpcollations()</c>.
    /// </summary>
    private static bool IsInlineFunction(CatalogView view) =>
        view.Name.StartsWith("fn_", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Every catalog view once, with the schema it lists under: the rows of
    /// <c>sys.system_views</c> and, through their columns, of
    /// <c>sys.system_columns</c> — the system halves of <c>sys.all_views</c> /
    /// <c>sys.all_columns</c> (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static readonly Lazy<(CatalogView View, int SchemaId)[]> SystemViews = new(() =>
    {
        var views = new List<(CatalogView, int)>();
        var seen = new HashSet<int>();
        foreach (var (key, view) in Simulation.CatalogViews)
        {
            if (!seen.Add(view.ObjectId))
                continue;
            var dot = key.IndexOf('.', StringComparison.Ordinal);
            var schemaId = dot >= 0 && key.AsSpan(0, dot).Equals("INFORMATION_SCHEMA", StringComparison.OrdinalIgnoreCase)
                ? Database.InformationSchemaId
                : Database.SysSchemaId;
            if (!view.MasterScoped && !IsInlineFunction(view))
                views.Add((view, schemaId));
        }
        return [.. views];
    });

    /// <summary>The system functions registered as catalog views: <c>fn_helpcollations</c> and <c>fn_validate_plan_guide</c>.</summary>
    internal static readonly Lazy<CatalogView[]> SystemViewFunctions = new(() =>
        [.. Simulation.CatalogViews.Values.Where(IsInlineFunction).DistinctBy(static view => view.ObjectId)]);

    /// <summary>
    /// The system functions the simulator models beside the catalog views —
    /// the dynamic-management and catalog table-valued functions a <c>FROM</c>
    /// clause reads and the two scalar <c>fn_varbinto…</c> ones — under real's
    /// object ids and types, inline (<c>IF</c>), multi-statement (<c>TF</c>)
    /// or scalar (<c>FN</c>), read from SQL Server 2025's
    /// <c>sys.system_objects</c> (2026-10-16), and how many arguments each
    /// takes. <see cref="SystemViewFunctions"/> list beside them.
    /// </summary>
    private static readonly (string Name, int ObjectId, string Type, int Arity)[] SystemFunctions =
    [
        ("dm_db_database_page_allocations", -466280530, "IF", 5),
        ("dm_db_incremental_stats_properties", -280166929, "IF", 2),
        ("dm_db_index_operational_stats", -500638940, "IF", 4),
        ("dm_db_index_physical_stats", -333557461, "IF", 5),
        ("dm_db_log_info", -526971907, "IF", 1),
        ("dm_db_log_stats", -914610379, "IF", 1),
        ("dm_db_missing_index_columns", -963369315, "IF", 1),
        ("dm_db_stats_histogram", -223773163, "IF", 2),
        ("dm_db_stats_properties", -644579219, "IF", 2),
        ("dm_exec_cursors", -838405656, "IF", 1),
        ("dm_exec_describe_first_result_set", -442122219, "IF", 3),
        ("dm_exec_describe_first_result_set_for_object", -725825450, "IF", 2),
        ("dm_exec_input_buffer", -757872378, "IF", 2),
        ("dm_exec_plan_attributes", -69842288, "IF", 1),
        ("dm_exec_query_plan", -430121581, "IF", 1),
        ("dm_exec_query_statistics_xml", -523604714, "IF", 1),
        ("dm_exec_sql_text", -245973352, "IF", 1),
        ("dm_exec_text_query_plan", -759672739, "IF", 3),
        ("dm_fts_index_keywords", -813060674, "IF", 2),
        ("dm_fts_index_keywords_by_document", -323699844, "IF", 2),
        ("dm_fts_index_keywords_by_property", -245696018, "IF", 2),
        ("dm_fts_index_keywords_position_by_document", -710724260, "IF", 2),
        ("dm_fts_parser", -970703799, "IF", 4),
        ("dm_io_virtual_file_stats", -806439612, "IF", 2),
        ("dm_os_file_exists", -898697527, "IF", 1),
        ("dm_os_volume_stats", -638989397, "IF", 2),
        ("dm_sql_referenced_entities", -481970182, "IF", 2),
        ("dm_sql_referencing_entities", -686951493, "IF", 2),
        ("fn_builtin_permissions", -413116802, "IF", 1),
        ("fn_cdc_check_parameters", -413025611, "FN", 5),
        ("fn_cdc_decrement_lsn", -239514011, "FS", 1),
        ("fn_cdc_get_column_ordinal", -1037876544, "FN", 2),
        ("fn_cdc_get_max_lsn", -467739826, "FN", 0),
        ("fn_cdc_get_min_lsn", -514363967, "FN", 1),
        ("fn_cdc_has_column_changed", -5287967, "FN", 3),
        ("fn_cdc_increment_lsn", -852292931, "FS", 1),
        ("fn_cdc_is_bit_set", -128175658, "FS", 2),
        ("fn_cdc_map_lsn_to_time", -220960013, "FN", 1),
        ("fn_cdc_map_time_to_lsn", -65585398, "FN", 2),
        ("fn_get_audit_file", -647968877, "IF", 3),
        ("fn_get_audit_file_v2", -744389705, "IF", 5),
        ("fn_listextendedproperty", -572068538, "TF", 7),
        ("fn_my_permissions", -462384620, "TF", 2),
        ("fn_trace_geteventinfo", -81646787, "TF", 1),
        ("fn_trace_getfilterinfo", -99011299, "TF", 1),
        ("fn_trace_getinfo", -905021835, "TF", 1),
        ("fn_trace_gettable", -718311503, "IF", 2),
        ("fn_varbintohexstr", -565035985, "FN", 1),
        ("fn_varbintohexsubstring", -403477184, "FN", 4),
        ("fn_virtualfilestats", -337551382, "TF", 2),
        ("fn_xe_file_target_read_file", -944605812, "IF", 4),
    ];

    /// <summary>
    /// Every system object in object-id listing order, built once: the
    /// <c>sys.system_objects</c> rows, the system half of <c>sys.all_objects</c>,
    /// and what <c>OBJECT_NAME</c> / <c>OBJECT_SCHEMA_NAME</c> read a negative
    /// id against. Deliberately omits <c>sp_db_vardecimal_storage_format</c> so
    /// SSMS reads vardecimal as OFF.
    /// </summary>
    internal static readonly Lazy<SystemObject[]> SystemObjects = new(() =>
    {
        var objects = new List<SystemObject>();
        var seen = new HashSet<int>();
        foreach (var (key, view) in Simulation.CatalogViews)
        {
            if (!seen.Add(view.ObjectId))
                continue;
            var dot = key.IndexOf('.', StringComparison.Ordinal);
            var schemaId = dot >= 0 && key.AsSpan(0, dot).Equals("INFORMATION_SCHEMA", StringComparison.OrdinalIgnoreCase)
                ? Database.InformationSchemaId
                : Database.SysSchemaId;
            // A master-only view (spt_values, real's dbo view in master) lists
            // nowhere else, and fn_helpcollations is an inline function to
            // real rather than a view (probed 2026-09-26 against SQL Server
            // 2025).
            if (view.MasterScoped)
                continue;
            objects.Add(IsInlineFunction(view) ? new SystemObject(view.ObjectId, view.Name, schemaId, "IF", "SQL_INLINE_TABLE_VALUED_FUNCTION")
                : view.IsTable ? new SystemObject(view.ObjectId, view.Name, schemaId, "U ", "USER_TABLE", view)
                : new SystemObject(view.ObjectId, view.Name, schemaId, "V ", "VIEW"));
        }
        foreach (var (name, objectId, type, _) in SystemFunctions)
        {
            objects.Add(new SystemObject(objectId, name, Database.SysSchemaId, type, type switch
            {
                "FN" => "SQL_SCALAR_FUNCTION",
                "IF" => "SQL_INLINE_TABLE_VALUED_FUNCTION",
                _ => "SQL_TABLE_VALUED_FUNCTION",
            }));
        }
        foreach (var proc in SystemProcedureNames)
        {
            var isExtended = IsExtendedProcedure(proc);
            objects.Add(new SystemObject(
                Schemas.CatalogViewObjectIds.ByProcedureName.TryGetValue(proc, out var realId) ? realId : SystemObjectId(proc), proc, Database.SysSchemaId,
                isExtended ? "X " : "P ", isExtended ? "EXTENDED_STORED_PROCEDURE" : "SQL_STORED_PROCEDURE"));
        }
        return [.. objects];
    });

    /// <summary>
    /// Whether real types a system procedure as an extended procedure — every
    /// <c>xp_</c> one but <c>xp_logininfo</c>, and some named <c>sp_</c>
    /// (probed 2026-09-24 and 2026-10-17).
    /// </summary>
    internal static bool IsExtendedProcedure(string proc) =>
        (proc.StartsWith("xp_", StringComparison.OrdinalIgnoreCase) && proc != "xp_logininfo")
        || proc.StartsWith("sp_query_store_", StringComparison.Ordinal)
        || proc.StartsWith("sp_OA", StringComparison.Ordinal)
        || proc.StartsWith("sp_trace_", StringComparison.Ordinal)
        || proc is "sp_add_trusted_assembly" or "sp_audit_write" or "sp_bindsession" or "sp_cursor" or "sp_cursorclose" or "sp_cursorexecute" or "sp_cursorfetch" or "sp_cursoropen" or "sp_cursoroption" or "sp_cursorprepare" or "sp_cursorprepexec" or "sp_cursorunprepare" or "sp_getschemalock" or "sp_releaseschemalock" or "sp_describe_first_result_set" or "sp_describe_parameter_encryption" or "sp_describe_undeclared_parameters" or "sp_drop_trusted_assembly" or "sp_execute" or "sp_executesql" or "sp_flush_log" or "sp_getbindtoken" or "sp_get_query_template" or "sp_prepare" or "sp_prepexec" or "sp_unprepare" or "sp_reset_connection" or "sp_server_diagnostics" or "sp_set_session_context" or "sp_testlinkedserver" or "sp_xml_preparedocument" or "sp_xml_removedocument";

    /// <summary>The system object with <paramref name="objectId"/>, if any.</summary>
    internal static bool TryResolveSystemObject(int objectId, out SystemObject system)
    {
        if (objectId < 0)
        {
            foreach (var candidate in SystemObjects.Value)
            {
                if (candidate.ObjectId == objectId)
                {
                    system = candidate;
                    return true;
                }
            }
        }
        system = default;
        return false;
    }

    /// <summary>
    /// Deterministic negative <c>object_id</c> for a system procedure, computed
    /// the same way <see cref="CatalogView.ObjectId"/> derives its id — a 32-bit
    /// FNV-1a hash of the name forced negative, stable across runs and disjoint
    /// from the positive ids user objects allocate.
    /// </summary>
    private static int SystemObjectId(string name)
    {
        var hash = Simulation.Fnv1a32.Initial;
        hash.Mix(name);
        return (int)(hash.Value | 0x8000_0000);
    }
}
