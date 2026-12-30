using System.Collections.Concurrent;
using System.Collections.Frozen;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;
using System.Data;
using System.Data.Common;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

namespace SqlServerSimulator;

/// <summary>
/// Simulates a SQL Server instance.
/// </summary>
/// <remarks>
/// Implementation is split across <c>Simulation.*.cs</c> partial-class files
/// by statement family (<c>Create</c>, <c>Insert</c>, <c>Output</c>,
/// <c>Merge</c>, <c>Set</c>, <c>Alter</c>, <c>Dbcc</c>, plus <c>Coerce</c>
/// for the value-coercion helpers shared between INSERT and MERGE). This file
/// holds the public surface (<see cref="CreateDbConnection"/>), the
/// simulation-wide state, and the top-level statement dispatcher.
/// </remarks>
public sealed partial class Simulation
{
    /// <summary>
    /// Creates a new simulated SQL Server instance with no tables or data.
    /// </summary>
    public Simulation()
    {
        using var culture = CultureScope.Engine();
        this.LobReclamation = new(this);
        this.ErrorLog = new(this.SeedDate);
        // The lock manager sweeps abandoned sessions before every acquisition,
        // which is what unblocks a live session waiting on a leaked one's lock.
        this.LockManager.OwningSimulation = this;
        this.SeedWindowsLogins();
        // Every instance ships with the four SQL Server system databases
        // (master = 1, tempdb = 2, model = 3, msdb = 4), present from
        // construction so `USE master`, `master.sys.*` three-part reads,
        // `master.dbo.<proc>` calls, and SSMS's connect-time `has_dbaccess`
        // / msdb catalog probes all resolve without an explicit import.
        // Seeded here under the ctor-time collation (baseline); the
        // ServerCollationName object-initializer setter runs afterward and
        // re-points each system database's collation to the chosen server
        // collation.
        foreach (var (name, id) in SystemDatabaseIds)
            this.Databases[name] = new Database(name, this.ServerCollation) { Id = id };
        // Real ships master / tempdb / msdb with cross-database chaining on and
        // msdb trustworthy; model and every user database start with both off
        // (probe-confirmed against SQL Server 2025). A new database never
        // inherits either flag from model — real resets both at CREATE.
        this.Databases[MasterDatabaseName].CrossDatabaseChaining = true;
        this.Databases[TempdbDatabaseName].CrossDatabaseChaining = true;
        var msdb = this.Databases[MsdbDatabaseName];
        msdb.CrossDatabaseChaining = true;
        msdb.Trustworthy = true;
        // Recovery models real ships: master / tempdb / msdb SIMPLE, model FULL
        // (probe-confirmed). A new user database inherits model's, which is the
        // Database field's own default.
        this.Databases[MasterDatabaseName].RecoveryModel = RecoveryModel.Simple;
        this.Databases[TempdbDatabaseName].RecoveryModel = RecoveryModel.Simple;
        msdb.RecoveryModel = RecoveryModel.Simple;
        // master and msdb ship with snapshot isolation allowed, master with a
        // target recovery time of 0, and master and model with Service Broker
        // off (probed 2026-09-30 against SQL Server 2025).
        var master = this.Databases[MasterDatabaseName];
        master.AllowSnapshotIsolation = true;
        msdb.AllowSnapshotIsolation = true;
        master.TargetRecoveryTimeSeconds = 0;
        master.BrokerEnabled = false;
        this.Databases[ModelDatabaseName].BrokerEnabled = false;
        master.ServiceBrokerGuid = Guid.Empty;
        this.Databases[ModelDatabaseName].ServiceBrokerGuid = Guid.Empty;
        master.Switches |= DatabaseSwitches.MixedPageAllocation;
        this.Databases[ModelDatabaseName].Switches |= DatabaseSwitches.MixedPageAllocation;
        msdb.Switches |= DatabaseSwitches.MixedPageAllocation;
        // Query Store: model ships on, which is why a fresh user database does
        // too (the QueryStoreOptions field default). master / tempdb refuse the
        // option outright and msdb ships off (probe-confirmed against SQL
        // Server 2025, 2026-08-08).
        this.Databases[MasterDatabaseName].QueryStore.DesiredState = QueryStoreState.Off;
        this.Databases[TempdbDatabaseName].QueryStore.DesiredState = QueryStoreState.Off;
        msdb.QueryStore.DesiredState = QueryStoreState.Off;
        // msdb's shipped content — the policy views, history and Agent / Mail
        // tables and objects — is seeded on first use rather than here, so a
        // consumer that never touches msdb (the fast parallel-test path) pays
        // none of it (see Database.EnsureSeeded).
        msdb.SeedLazily(() =>
        {
            SeedMsdbPolicyHealthView(msdb);
            SeedMsdbPolicyConfigurationView(msdb);
            SeedMsdbPolicyAutomationFunction(msdb);
            SeedMsdbTables(msdb);
            SeedMsdbHistoryAndAgentTables(msdb);
            this.SeedMsdbAgentObjects(msdb);
            this.SeedMsdbMailObjects(msdb);
        });
    }

    /// <summary>
    /// Seeds the msdb tables health checks read beside the backup history
    /// (<see cref="MsdbTables"/>) — suspect pages, jobs, steps, schedules,
    /// history, alerts, operators, maintenance subplans and SSIS packages —
    /// empty and in SQL Server 2025's column shapes (probed 2026-10-16); the
    /// Agent procedures fill the job, schedule, alert and operator tables, and
    /// <see cref="SeedMsdbAgentObjects"/> the data collector's schedules. Real
    /// ships eight SSIS packages, which aren't seeded.
    /// </summary>
    private static void SeedMsdbHistoryAndAgentTables(Database msdb)
    {
        var collation = msdb.Collation;
        SeedMsdbTable(msdb, "suspect_pages",
        [
            new("database_id", SqlType.Int32, maxLength: null, nullable: false),
            new("file_id", SqlType.Int32, maxLength: null, nullable: false),
            new("page_id", SqlType.BigInt, maxLength: null, nullable: false),
            new("event_type", SqlType.Int32, maxLength: null, nullable: false),
            new("error_count", SqlType.Int32, maxLength: null, nullable: false),
            new("last_update_date", SqlType.DateTime, maxLength: null, nullable: false),
        ]);
        SeedMsdbTable(msdb, "sysalerts",
        [
            new("id", SqlType.Int32, maxLength: null, nullable: false, new IdentityState(1, 1)),
            new("name", NVarcharSqlType.Get(128, collation, Coercibility.Implicit), maxLength: 128, nullable: false),
            new("event_source", NVarcharSqlType.Get(100, collation, Coercibility.Implicit), maxLength: 100, nullable: false),
            new("event_category_id", SqlType.Int32, maxLength: null, nullable: true),
            new("event_id", SqlType.Int32, maxLength: null, nullable: true),
            new("message_id", SqlType.Int32, maxLength: null, nullable: false),
            new("severity", SqlType.Int32, maxLength: null, nullable: false),
            new("enabled", SqlType.TinyInt, maxLength: null, nullable: false),
            new("delay_between_responses", SqlType.Int32, maxLength: null, nullable: false),
            new("last_occurrence_date", SqlType.Int32, maxLength: null, nullable: false),
            new("last_occurrence_time", SqlType.Int32, maxLength: null, nullable: false),
            new("last_response_date", SqlType.Int32, maxLength: null, nullable: false),
            new("last_response_time", SqlType.Int32, maxLength: null, nullable: false),
            new("notification_message", NVarcharSqlType.Get(512, collation, Coercibility.Implicit), maxLength: 512, nullable: true),
            new("include_event_description", SqlType.TinyInt, maxLength: null, nullable: false),
            new("database_name", NVarcharSqlType.Get(512, collation, Coercibility.Implicit), maxLength: 512, nullable: true),
            new("event_description_keyword", NVarcharSqlType.Get(100, collation, Coercibility.Implicit), maxLength: 100, nullable: true),
            new("occurrence_count", SqlType.Int32, maxLength: null, nullable: false),
            new("count_reset_date", SqlType.Int32, maxLength: null, nullable: false),
            new("count_reset_time", SqlType.Int32, maxLength: null, nullable: false),
            new("job_id", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("has_notification", SqlType.Int32, maxLength: null, nullable: false),
            new("flags", SqlType.Int32, maxLength: null, nullable: false),
            new("performance_condition", NVarcharSqlType.Get(512, collation, Coercibility.Implicit), maxLength: 512, nullable: true),
            new("category_id", SqlType.Int32, maxLength: null, nullable: false),
        ]);
        SeedMsdbTable(msdb, "sysjobactivity",
        [
            new("session_id", SqlType.Int32, maxLength: null, nullable: false),
            new("job_id", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("run_requested_date", SqlType.DateTime, maxLength: null, nullable: true),
            new("run_requested_source", NVarcharSqlType.Get(128, collation, Coercibility.Implicit), maxLength: 128, nullable: true),
            new("queued_date", SqlType.DateTime, maxLength: null, nullable: true),
            new("start_execution_date", SqlType.DateTime, maxLength: null, nullable: true),
            new("last_executed_step_id", SqlType.Int32, maxLength: null, nullable: true),
            new("last_executed_step_date", SqlType.DateTime, maxLength: null, nullable: true),
            new("stop_execution_date", SqlType.DateTime, maxLength: null, nullable: true),
            new("job_history_id", SqlType.Int32, maxLength: null, nullable: true),
            new("next_scheduled_run_date", SqlType.DateTime, maxLength: null, nullable: true),
        ]);
        SeedMsdbTable(msdb, "sysjobhistory",
        [
            new("instance_id", SqlType.Int32, maxLength: null, nullable: false, new IdentityState(1, 1)),
            new("job_id", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("step_id", SqlType.Int32, maxLength: null, nullable: false),
            new("step_name", NVarcharSqlType.Get(128, collation, Coercibility.Implicit), maxLength: 128, nullable: false),
            new("sql_message_id", SqlType.Int32, maxLength: null, nullable: false),
            new("sql_severity", SqlType.Int32, maxLength: null, nullable: false),
            new("message", NVarcharSqlType.Get(4000, collation, Coercibility.Implicit), maxLength: 4000, nullable: true),
            new("run_status", SqlType.Int32, maxLength: null, nullable: false),
            new("run_date", SqlType.Int32, maxLength: null, nullable: false),
            new("run_time", SqlType.Int32, maxLength: null, nullable: false),
            new("run_duration", SqlType.Int32, maxLength: null, nullable: false),
            new("operator_id_emailed", SqlType.Int32, maxLength: null, nullable: false),
            new("operator_id_netsent", SqlType.Int32, maxLength: null, nullable: false),
            new("operator_id_paged", SqlType.Int32, maxLength: null, nullable: false),
            new("retries_attempted", SqlType.Int32, maxLength: null, nullable: false),
            new("server", NVarcharSqlType.Get(128, collation, Coercibility.Implicit), maxLength: 128, nullable: false),
        ]);
        SeedMsdbTable(msdb, "sysjobs",
        [
            new("job_id", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("originating_server_id", SqlType.Int32, maxLength: null, nullable: false),
            new("name", SqlType.SystemName, maxLength: 128, nullable: false),
            new("enabled", SqlType.TinyInt, maxLength: null, nullable: false),
            new("description", NVarcharSqlType.Get(512, collation, Coercibility.Implicit), maxLength: 512, nullable: true),
            new("start_step_id", SqlType.Int32, maxLength: null, nullable: false),
            new("category_id", SqlType.Int32, maxLength: null, nullable: false),
            new("owner_sid", VarbinarySqlType.Get(85), maxLength: 85, nullable: false),
            new("notify_level_eventlog", SqlType.Int32, maxLength: null, nullable: false),
            new("notify_level_email", SqlType.Int32, maxLength: null, nullable: false),
            new("notify_level_netsend", SqlType.Int32, maxLength: null, nullable: false),
            new("notify_level_page", SqlType.Int32, maxLength: null, nullable: false),
            new("notify_email_operator_id", SqlType.Int32, maxLength: null, nullable: false),
            new("notify_netsend_operator_id", SqlType.Int32, maxLength: null, nullable: false),
            new("notify_page_operator_id", SqlType.Int32, maxLength: null, nullable: false),
            new("delete_level", SqlType.Int32, maxLength: null, nullable: false),
            new("date_created", SqlType.DateTime, maxLength: null, nullable: false),
            new("date_modified", SqlType.DateTime, maxLength: null, nullable: false),
            new("version_number", SqlType.Int32, maxLength: null, nullable: false),
        ]);
        SeedMsdbTable(msdb, "sysjobschedules",
        [
            new("schedule_id", SqlType.Int32, maxLength: null, nullable: true),
            new("job_id", SqlType.UniqueIdentifier, maxLength: null, nullable: true),
            new("next_run_date", SqlType.Int32, maxLength: null, nullable: false),
            new("next_run_time", SqlType.Int32, maxLength: null, nullable: false),
        ]);
        SeedMsdbTable(msdb, "sysjobsteps",
        [
            new("job_id", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("step_id", SqlType.Int32, maxLength: null, nullable: false),
            new("step_name", SqlType.SystemName, maxLength: 128, nullable: false),
            new("subsystem", NVarcharSqlType.Get(40, collation, Coercibility.Implicit), maxLength: 40, nullable: false),
            new("command", NVarcharSqlType.Get(SqlType.MaxLengthSentinel, collation, Coercibility.Implicit), maxLength: null, nullable: true),
            new("flags", SqlType.Int32, maxLength: null, nullable: false),
            new("additional_parameters", NVarcharSqlType.Get(SqlType.MaxLengthSentinel, collation, Coercibility.Implicit), maxLength: null, nullable: true),
            new("cmdexec_success_code", SqlType.Int32, maxLength: null, nullable: false),
            new("on_success_action", SqlType.TinyInt, maxLength: null, nullable: false),
            new("on_success_step_id", SqlType.Int32, maxLength: null, nullable: false),
            new("on_fail_action", SqlType.TinyInt, maxLength: null, nullable: false),
            new("on_fail_step_id", SqlType.Int32, maxLength: null, nullable: false),
            new("server", SqlType.SystemName, maxLength: 128, nullable: true),
            new("database_name", SqlType.SystemName, maxLength: 128, nullable: true),
            new("database_user_name", SqlType.SystemName, maxLength: 128, nullable: true),
            new("retry_attempts", SqlType.Int32, maxLength: null, nullable: false),
            new("retry_interval", SqlType.Int32, maxLength: null, nullable: false),
            new("os_run_priority", SqlType.Int32, maxLength: null, nullable: false),
            new("output_file_name", NVarcharSqlType.Get(200, collation, Coercibility.Implicit), maxLength: 200, nullable: true),
            new("last_run_outcome", SqlType.Int32, maxLength: null, nullable: false),
            new("last_run_duration", SqlType.Int32, maxLength: null, nullable: false),
            new("last_run_retries", SqlType.Int32, maxLength: null, nullable: false),
            new("last_run_date", SqlType.Int32, maxLength: null, nullable: false),
            new("last_run_time", SqlType.Int32, maxLength: null, nullable: false),
            new("proxy_id", SqlType.Int32, maxLength: null, nullable: true),
            new("step_uid", SqlType.UniqueIdentifier, maxLength: null, nullable: true),
        ]);
        SeedMsdbTable(msdb, "sysmaintplan_subplans",
        [
            new("subplan_id", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("subplan_name", NVarcharSqlType.Get(128, collation, Coercibility.Implicit), maxLength: 128, nullable: false),
            new("subplan_description", NVarcharSqlType.Get(512, collation, Coercibility.Implicit), maxLength: 512, nullable: true),
            new("plan_id", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("job_id", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("msx_job_id", SqlType.UniqueIdentifier, maxLength: null, nullable: true),
            new("schedule_id", SqlType.Int32, maxLength: null, nullable: true),
            new("msx_plan", SqlType.Bit, maxLength: null, nullable: false),
        ]);
        SeedMsdbTable(msdb, "sysoperators",
        [
            new("id", SqlType.Int32, maxLength: null, nullable: false, new IdentityState(1, 1)),
            new("name", NVarcharSqlType.Get(128, collation, Coercibility.Implicit), maxLength: 128, nullable: false),
            new("enabled", SqlType.TinyInt, maxLength: null, nullable: false),
            new("email_address", NVarcharSqlType.Get(100, collation, Coercibility.Implicit), maxLength: 100, nullable: true),
            new("last_email_date", SqlType.Int32, maxLength: null, nullable: false),
            new("last_email_time", SqlType.Int32, maxLength: null, nullable: false),
            new("pager_address", NVarcharSqlType.Get(100, collation, Coercibility.Implicit), maxLength: 100, nullable: true),
            new("last_pager_date", SqlType.Int32, maxLength: null, nullable: false),
            new("last_pager_time", SqlType.Int32, maxLength: null, nullable: false),
            new("weekday_pager_start_time", SqlType.Int32, maxLength: null, nullable: false),
            new("weekday_pager_end_time", SqlType.Int32, maxLength: null, nullable: false),
            new("saturday_pager_start_time", SqlType.Int32, maxLength: null, nullable: false),
            new("saturday_pager_end_time", SqlType.Int32, maxLength: null, nullable: false),
            new("sunday_pager_start_time", SqlType.Int32, maxLength: null, nullable: false),
            new("sunday_pager_end_time", SqlType.Int32, maxLength: null, nullable: false),
            new("pager_days", SqlType.TinyInt, maxLength: null, nullable: false),
            new("netsend_address", NVarcharSqlType.Get(100, collation, Coercibility.Implicit), maxLength: 100, nullable: true),
            new("last_netsend_date", SqlType.Int32, maxLength: null, nullable: false),
            new("last_netsend_time", SqlType.Int32, maxLength: null, nullable: false),
            new("category_id", SqlType.Int32, maxLength: null, nullable: false),
        ]);
        SeedMsdbTable(msdb, "sysschedules",
        [
            new("schedule_id", SqlType.Int32, maxLength: null, nullable: false, new IdentityState(1, 1)),
            new("schedule_uid", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("originating_server_id", SqlType.Int32, maxLength: null, nullable: false),
            new("name", NVarcharSqlType.Get(128, collation, Coercibility.Implicit), maxLength: 128, nullable: false),
            new("owner_sid", VarbinarySqlType.Get(85), maxLength: 85, nullable: false),
            new("enabled", SqlType.Int32, maxLength: null, nullable: false),
            new("freq_type", SqlType.Int32, maxLength: null, nullable: false),
            new("freq_interval", SqlType.Int32, maxLength: null, nullable: false),
            new("freq_subday_type", SqlType.Int32, maxLength: null, nullable: false),
            new("freq_subday_interval", SqlType.Int32, maxLength: null, nullable: false),
            new("freq_relative_interval", SqlType.Int32, maxLength: null, nullable: false),
            new("freq_recurrence_factor", SqlType.Int32, maxLength: null, nullable: false),
            new("active_start_date", SqlType.Int32, maxLength: null, nullable: false),
            new("active_end_date", SqlType.Int32, maxLength: null, nullable: false),
            new("active_start_time", SqlType.Int32, maxLength: null, nullable: false),
            new("active_end_time", SqlType.Int32, maxLength: null, nullable: false),
            new("date_created", SqlType.DateTime, maxLength: null, nullable: false),
            new("date_modified", SqlType.DateTime, maxLength: null, nullable: false),
            new("version_number", SqlType.Int32, maxLength: null, nullable: false),
        ]);
        SeedMsdbTable(msdb, "sysssispackages",
        [
            new("name", NVarcharSqlType.Get(128, collation, Coercibility.Implicit), maxLength: 128, nullable: false),
            new("id", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("description", NVarcharSqlType.Get(1024, collation, Coercibility.Implicit), maxLength: 1024, nullable: true),
            new("createdate", SqlType.DateTime, maxLength: null, nullable: false),
            new("folderid", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("ownersid", VarbinarySqlType.Get(85), maxLength: 85, nullable: false),
            new("packagedata", SqlType.Image, maxLength: null, nullable: false),
            new("packageformat", SqlType.Int32, maxLength: null, nullable: false),
            new("packagetype", SqlType.Int32, maxLength: null, nullable: false),
            new("vermajor", SqlType.Int32, maxLength: null, nullable: false),
            new("verminor", SqlType.Int32, maxLength: null, nullable: false),
            new("verbuild", SqlType.Int32, maxLength: null, nullable: false),
            new("vercomments", NVarcharSqlType.Get(1024, collation, Coercibility.Implicit), maxLength: 1024, nullable: true),
            new("verid", SqlType.UniqueIdentifier, maxLength: null, nullable: false),
            new("isencrypted", SqlType.Bit, maxLength: null, nullable: false),
            new("readrolesid", VarbinarySqlType.Get(85), maxLength: 85, nullable: true),
            new("writerolesid", VarbinarySqlType.Get(85), maxLength: 85, nullable: true),
        ]);
    }

    private static void SeedMsdbTable(Database msdb, string name, HeapColumn[] columns)
    {
        var table = new HeapTable(name, columns, msdb.AllocateObjectId()) { OwningDatabase = msdb, IsMsShipped = true };
        msdb.Schemas[Database.DefaultSchemaName].HeapTables[table.Name] = table;
    }

    /// <summary>
    /// Test-only seam: when set, the TDS network session invokes it just before
    /// executing a SQLBatch, letting a wire test force an exception the session's
    /// typed catch list does not anticipate through the terminal crash boundary
    /// (verifying the client receives a severity-20 <c>SqlException</c> rather
    /// than a bare transport reset). Never set outside tests; per-instance, so
    /// parallel test simulations stay isolated.
    /// </summary>
    internal Action? NetworkBatchCrashHookForTesting;

    /// <summary>
    /// The <c>CommandTimeout</c>, in seconds, a new command starts with:
    /// SqlClient's 30. Per instance so a test can shorten it to prove a path
    /// doesn't inherit it — the TDS endpoint's commands, whose deadline is the
    /// client's to enforce, without waiting out 30 seconds. Never changed
    /// outside tests.
    /// </summary>
    internal int DefaultCommandTimeout = 30;

    /// <summary>
    /// Creates a simulated database connection.
    /// </summary>
    /// <returns>A new simulated database connection instance.</returns>
    public SimulatedDbConnection CreateDbConnection()
    {
        using var culture = CultureScope.Engine();
        return new(this);
    }

    /// <summary>
    /// Seeds <c>msdb.dbo.syspolicy_system_health_state</c> as an empty view so
    /// SSMS's server-level Policy Health feature — which calls
    /// <c>has_dbaccess('msdb')</c> at connect and then
    /// <c>select … from msdb.dbo.syspolicy_system_health_state</c> — renders
    /// cleanly instead of raising a permission error. On the real server this
    /// is a view over the policy-store internals; the simulator ships the same
    /// six-column shape (probe-confirmed 2026-07-14) with a body that yields no
    /// rows. Constructing the <see cref="View"/> directly (rather than running
    /// <c>CREATE VIEW</c> DDL) avoids materializing a connection during
    /// construction — the body re-parses through the querying connection at
    /// read time, and a FROM-less <c>WHERE 1 = 0</c> guarantees zero rows.
    /// </summary>
    private static void SeedMsdbPolicyHealthView(Database msdb)
    {
        var schema = msdb.Schemas[Database.DefaultSchemaName];
        var withIdType = NVarcharSqlType.Get(400, msdb.Collation, Coercibility.Implicit);
        var expressionType = NVarcharSqlType.Get(SqlType.MaxLengthSentinel, msdb.Collation, Coercibility.Implicit);
        HeapColumn[] outputColumns =
        [
            new("health_state_id", SqlType.BigInt, maxLength: null, nullable: false),
            new("policy_id", SqlType.Int32, maxLength: null, nullable: false),
            new("last_run_date", SqlType.DateTime, maxLength: null, nullable: false),
            new("target_query_expression_with_id", withIdType, maxLength: 400, nullable: false),
            new("target_query_expression", expressionType, maxLength: SqlType.MaxLengthSentinel, nullable: false),
            new("result", SqlType.Bit, maxLength: null, nullable: false),
        ];
        // Wrap the typed projection in a derived table so the outer
        // WHERE 1 = 0 is a standard filtered SELECT (a FROM-less SELECT whose
        // final projection ends in an alias doesn't route a trailing WHERE
        // through the parser's alias-continue path — only ORDER BY does). The
        // schema surfaced to callers comes from the view's OutputColumns; the
        // body only has to parse and yield zero rows.
        const string bodyText =
            "select health_state_id, policy_id, last_run_date, target_query_expression_with_id, " +
            "target_query_expression, result from (select cast(null as bigint) as health_state_id, " +
            "cast(null as int) as policy_id, cast(null as datetime) as last_run_date, " +
            "cast(null as nvarchar(400)) as target_query_expression_with_id, " +
            "cast(null as nvarchar(max)) as target_query_expression, cast(null as bit) as result) v " +
            "where 1 = 0";
        var view = new View(
            schema,
            "syspolicy_system_health_state",
            msdb.AllocateObjectId(),
            outputColumns,
            bodyText,
            withCheckOption: false,
            isSchemaBound: false,
            createDate: DateTime.UtcNow,
            baseTable: null,
            baseColumnOrdinals: [],
            rejectionReason: ViewUpdatabilityRejection.UnsupportedShape,
            visibilityCheck: null,
            checkOptionCheck: null,
            isJoinUpdatable: false)
        {
            DefinitionText = $"CREATE VIEW dbo.syspolicy_system_health_state AS {bodyText}",
            IsMsShipped = true,
        };
        schema.Views[view.Name] = view;
    }

    /// <summary>
    /// Seeds <c>msdb.dbo.syspolicy_configuration</c> as a four-row view.
    /// SSMS's Object-Explorer PolicyStore setup reads
    /// <c>(SELECT current_value FROM msdb.dbo.syspolicy_configuration WHERE
    /// name = '…')</c> for <c>Enabled</c> / <c>HistoryRetentionInDays</c> /
    /// <c>LogOnSuccess</c> and casts each to <c>bit</c> / <c>int</c>. On the
    /// real server this is a view whose <c>current_value</c> column is
    /// <c>sql_variant</c> (probe-confirmed 2026-07-14: the three named rows
    /// carry <c>int</c> bases, <c>PurgeHistoryJobGuid</c> a <c>binary</c>
    /// GUID). Here it is <c>nvarchar</c>, settled in <c>docs/backlog.md</c>:
    /// the integer rows stay CAST-compatible
    /// with the <c>bit</c> / <c>int</c> targets SSMS applies (the GUID row is
    /// never cast). Values copied verbatim from the reference. Constructed as
    /// a <see cref="View"/> directly (like the health-state seed) so no
    /// connection is materialized at construction; the body re-parses through
    /// the querying connection at read time.
    /// </summary>
    private static void SeedMsdbPolicyConfigurationView(Database msdb)
    {
        var schema = msdb.Schemas[Database.DefaultSchemaName];
        var textType = NVarcharSqlType.Get(128, msdb.Collation, Coercibility.Implicit);
        HeapColumn[] outputColumns =
        [
            new("name", textType, maxLength: 128, nullable: false),
            new("current_value", textType, maxLength: 128, nullable: true),
        ];
        const string bodyText =
            "select name, current_value from (values " +
            "(cast(N'Enabled' as nvarchar(128)), cast(N'1' as nvarchar(128))), " +
            "(cast(N'HistoryRetentionInDays' as nvarchar(128)), cast(N'0' as nvarchar(128))), " +
            "(cast(N'LogOnSuccess' as nvarchar(128)), cast(N'0' as nvarchar(128))), " +
            "(cast(N'PurgeHistoryJobGuid' as nvarchar(128)), cast(N'0x46762DA67B564E42A23C1376789E8D8E' as nvarchar(128)))" +
            ") v(name, current_value)";
        var view = new View(
            schema,
            "syspolicy_configuration",
            msdb.AllocateObjectId(),
            outputColumns,
            bodyText,
            withCheckOption: false,
            isSchemaBound: false,
            createDate: DateTime.UtcNow,
            baseTable: null,
            baseColumnOrdinals: [],
            rejectionReason: ViewUpdatabilityRejection.UnsupportedShape,
            visibilityCheck: null,
            checkOptionCheck: null,
            isJoinUpdatable: false)
        {
            DefinitionText = $"CREATE VIEW dbo.syspolicy_configuration AS {bodyText}",
            IsMsShipped = true,
        };
        schema.Views[view.Name] = view;
    }

    /// <summary>
    /// Seeds <c>msdb.dbo.fn_syspolicy_is_automation_enabled()</c> as a scalar
    /// function returning <c>bit</c> 1. SSMS's Object-Explorer PolicyHealth
    /// query is
    /// <c>case when 1 = msdb.dbo.fn_syspolicy_is_automation_enabled() and
    /// exists (select * from msdb.dbo.syspolicy_system_health_state where …)
    /// then 1 else 0 end</c>; the function must resolve without error (the
    /// three-part call routes to msdb.dbo from any current database). The
    /// return value mirrors the reference (probe-confirmed 2026-07-14: returns
    /// <c>1</c>, consistent with <c>syspolicy_configuration</c>'s
    /// <c>Enabled = 1</c> row). Constructed directly (like the health-state
    /// and configuration seeds) rather than run through <c>CREATE FUNCTION</c>
    /// so no connection is materialized at construction; the body re-parses
    /// per call.
    /// </summary>
    private static void SeedMsdbPolicyAutomationFunction(Database msdb)
    {
        var schema = msdb.Schemas[Database.DefaultSchemaName];
        const string bodyText = "return cast(1 as bit)";
        var function = new ScalarFunction(
            schema,
            "fn_syspolicy_is_automation_enabled",
            msdb.AllocateObjectId(),
            parameters: [],
            returnType: SqlType.Bit,
            returnsNullOnNullInput: false,
            bodyText,
            createDate: DateTime.UtcNow)
        {
            DefinitionText = $"CREATE FUNCTION dbo.fn_syspolicy_is_automation_enabled() RETURNS bit AS BEGIN {bodyText} END",
            IsMsShipped = true,
        };
        schema.Functions[function.Name] = function;
    }

    /// <summary>
    /// Binds <paramref name="target"/> under <paramref name="name"/> so the
    /// <c>sp_addlinkedserver @server = '<paramref name="name"/>'</c>
    /// procedure can activate it as a linked server on this simulation.
    /// Two-step model: this call only establishes the in-process object-
    /// graph link; <c>sp_addlinkedserver</c> is what makes four-part-name
    /// references (<c>linkedserver.db.schema.t</c>) resolve. Re-registering
    /// the same name overwrites the prior binding; an active linked server
    /// continues to point at its original target until
    /// <c>sp_addlinkedserver</c> is called again.
    /// </summary>
    /// <param name="name">Linked-server name. Matched case-insensitively to
    /// <c>@server</c> on the <c>sp_addlinkedserver</c> call and to the
    /// leading segment of a four-part name at FROM resolution.</param>
    /// <param name="target">The remote <see cref="Simulation"/>. May be any
    /// other instance; a simulation may register itself for round-trip
    /// testing.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public void AddRemoteSimulation(string name, Simulation target)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(target);
        this.AvailableRemotes[name] = target;
        // Changing or replacing a remote binding can alter what an active
        // linked-server name resolves to at the next sp_addlinkedserver
        // call; invalidate any cached plan that may have captured the prior
        // resolution.
        BumpSchemaVersion();
    }

    /// <summary>
    /// Bindings established via
    /// <see cref="AddRemoteSimulation(string, Simulation)"/>: name → remote
    /// <see cref="Simulation"/>. A bare binding has no SQL-visible effect;
    /// <c>sp_addlinkedserver</c> reads from this dict to pick which
    /// <see cref="Simulation"/> backs the linked-server activation.
    /// Case-insensitive keys (<see cref="BuiltInToken"/>).
    /// </summary>
    internal readonly ConcurrentDictionary<string, Simulation> AvailableRemotes = new(concurrencyLevel: 1, capacity: 0, BuiltInToken.Comparer);

    /// <summary>
    /// Active linked servers: name → <see cref="LinkedServer"/>. Populated
    /// by <c>sp_addlinkedserver</c>; cleared by <c>sp_dropserver</c>.
    /// Four-part-name FROM resolution consults this dict; <c>sys.servers</c>
    /// projects one row per entry plus the local-server row. Case-
    /// insensitive keys (<see cref="BuiltInToken"/>).
    /// </summary>
    internal readonly ConcurrentDictionary<string, LinkedServer> ActiveLinkedServers = new(concurrencyLevel: 1, capacity: 0, BuiltInToken.Comparer);

    /// <summary>
    /// The database name woven into error messages that include a fully
    /// qualified table reference (e.g. Msg 515's <c>"&lt;db&gt;.dbo.&lt;t&gt;"</c>,
    /// Msg 547's <c>database "&lt;db&gt;"</c> wording). Also the key of the
    /// single <see cref="Database"/> entry in <see cref="Databases"/> that
    /// every freshly-constructed <see cref="Simulation"/> ships with.
    /// </summary>
    internal const string DefaultDatabaseName = "simulated";

    /// <summary>
    /// The <c>master</c> system database's name. Every <see cref="Simulation"/>
    /// seeds one at construction (<c>database_id</c> 1), so <c>USE master</c>,
    /// three-part <c>master.sys.*</c> reads, and <c>master.dbo.&lt;proc&gt;</c>
    /// calls resolve without an explicit import. Excluded from the
    /// initial-database fallback so a fresh connection still lands on
    /// <see cref="DefaultDatabaseName"/> rather than master.
    /// </summary>
    internal const string MasterDatabaseName = "master";

    /// <summary>The <c>tempdb</c> system database's name (<c>database_id</c> 2).</summary>
    internal const string TempdbDatabaseName = "tempdb";

    /// <summary>The <c>model</c> system database's name (<c>database_id</c> 3).</summary>
    internal const string ModelDatabaseName = "model";

    /// <summary>The <c>msdb</c> system database's name (<c>database_id</c> 4).</summary>
    internal const string MsdbDatabaseName = "msdb";

    /// <summary>
    /// The four SQL Server system databases and their fixed <c>database_id</c>s,
    /// in id order: <c>master</c> = 1, <c>tempdb</c> = 2, <c>model</c> = 3,
    /// <c>msdb</c> = 4. Every <see cref="Simulation"/> seeds all four at
    /// construction. This is the single source of truth for the reserved-id
    /// block; user databases take the smallest free id from 5 at registration
    /// time (see <see cref="RegisterUserDatabase"/> / <c>DatabasesWithIds</c>).
    /// </summary>
    internal static readonly (string Name, short Id)[] SystemDatabaseIds =
    [
        (MasterDatabaseName, 1),
        (TempdbDatabaseName, 2),
        (ModelDatabaseName, 3),
        (MsdbDatabaseName, 4),
    ];

    /// <summary>
    /// Case-insensitive set of the four system-database names. Consulted by
    /// the initial-database fallback (a fresh connection never lands on a
    /// system database) and the user-database id allocation
    /// (<see cref="RegisterUserDatabase"/> keeps ids 1–4 reserved so user
    /// databases number from 5). Keyed by <see cref="BuiltInToken.Comparer"/>.
    /// </summary>
    internal static readonly FrozenSet<string> SystemDatabaseNames =
        new[] { MasterDatabaseName, TempdbDatabaseName, ModelDatabaseName, MsdbDatabaseName }
            .ToFrozenSet(BuiltInToken.Comparer);

    /// <summary>
    /// Whether this instance may register and run CLR assemblies
    /// (<c>CREATE ASSEMBLY</c> plus the <c>EXTERNAL NAME</c> routines bound to
    /// them). Defaults to <see langword="false"/>; set it in an object
    /// initializer (<c>new Simulation { EnableClr = true }</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>Enabling this permits arbitrary code execution inside the host
    /// process.</strong> <c>CREATE ASSEMBLY</c> takes a .NET assembly as raw
    /// bytes and runs its code in-process. Real SQL Server confines a
    /// <c>SAFE</c> assembly with Code Access Security; .NET removed CAS
    /// entirely and offers no in-process replacement, so a registered assembly
    /// here runs with the host process's full trust no matter which
    /// <c>PERMISSION_SET</c> the DDL names. The simulator screens candidates
    /// statically at registration — rejecting non-managed images, P/Invoke
    /// declarations, mutable statics, and references outside the framework and
    /// into a denied API surface — but a metadata screen is defense in depth,
    /// not a sandbox.
    /// </para>
    /// <para>
    /// What registers is what SQL Server on Linux registers: a <c>SAFE</c>
    /// assembly built for the .NET Framework (one built for .NET or .NET
    /// Standard is Msg 6503), and — since <c>clr strict security</c> is on as
    /// SQL Server installs it — only once that option is turned off with
    /// <c>sp_configure</c> and <c>RECONFIGURE</c>, the assembly's hash is
    /// trusted with <c>sp_add_trusted_assembly</c>, or the database is
    /// <c>TRUSTWORTHY</c> (Msg 10343 otherwise).
    /// </para>
    /// <para>
    /// The server option <c>clr enabled</c> starts at 1 when this is
    /// <see langword="true"/>, and 0 otherwise; while <c>sp_configure</c> and
    /// <c>RECONFIGURE</c> have it at 0, registered code stays registered but
    /// running it raises SQL Server's error 6263, as on SQL Server.
    /// </para>
    /// <para>
    /// Leave it off unless the assembly bytes come from a source you trust as
    /// much as your own application code. It matters most when a
    /// <c>Simulation</c> is exposed over the network endpoint, where any client
    /// that can issue DDL could otherwise supply an assembly.
    /// </para>
    /// </remarks>
    public bool EnableClr { get; init; }

    /// <summary>
    /// Server-wide default collation name. Used as the seed for every
    /// database created on this simulation — both the lazy
    /// <c>"simulated"</c> seed picked up on first
    /// <see cref="CreateDbConnection"/> and bacpac imports that don't carry
    /// their own collation declaration. Defaults to
    /// <c>SQL_Latin1_General_CP1_CI_AS</c>.
    /// </summary>
    /// <remarks>
    /// Mirrors SQL Server's <c>model.collation</c>: install-time choice,
    /// immutable thereafter (the only way to change it on a real instance
    /// is the <c>sqlservr -m -q</c> rebuild-master dance, and it's blocked
    /// outright on Azure SQL). Hence <see langword="init"/>-only on this
    /// API — set it in an object initializer
    /// (<c>new Simulation { ServerCollationName = "…" }</c>) before the
    /// first <see cref="CreateDbConnection"/> /
    /// <see cref="ImportBacpac(Stream, out BacpacImportResult, BacpacImportOptions?)"/>.
    /// Per-database divergence after construction goes through
    /// <c>ALTER DATABASE COLLATE</c>, which only affects the targeted
    /// database. An unrecognized collation name raises
    /// <see cref="ArgumentException"/>.
    /// </remarks>
    public string ServerCollationName
    {
        get => this.ServerCollation.Name;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            using var culture = CultureScope.Engine();
            this.ServerCollation = Collation.TryGet(value)
                ?? throw new ArgumentException($"Collation '{value}' is not recognized by the simulator.", nameof(value));
            // The ctor seeded the system databases under the baseline collation
            // before this object-initializer setter ran; re-point each so its
            // collation mirrors the chosen server collation (as real SQL
            // Server's system-database collations track the install-time server
            // collation). The construction-time schema dict comparers don't
            // rebuild — matching the documented ALTER DATABASE COLLATE quirk.
            foreach (var (name, _) in SystemDatabaseIds)
            {
                if (this.Databases.TryGetValue(name, out var systemDatabase))
                {
                    systemDatabase.Collation = this.ServerCollation;
                    systemDatabase.CollationName = this.ServerCollation.Name;
                }
            }
        }
    }

    /// <summary>
    /// Resolved <see cref="Collation"/> backing <see cref="ServerCollationName"/>.
    /// Internal accessor used by <see cref="Database"/> seeding paths
    /// (<c>SimulatedDbConnection.ResolveInitialDatabase</c>,
    /// <see cref="ImportBacpac(Stream, out BacpacImportResult, BacpacImportOptions?)"/>);
    /// public callers go through the string-typed property to keep
    /// <see cref="Collation"/> off the public API surface.
    /// </summary>
    internal Collation ServerCollation { get; private set; } = Collation.Baseline;

    /// <summary>
    /// Per-database state hosted by this server instance, keyed by name.
    /// Seeded at construction with the four system databases
    /// (<see cref="SystemDatabaseIds"/>: master / tempdb / model / msdb);
    /// <see cref="SimulatedDbConnection"/>'s constructor lazily seeds
    /// <see cref="DefaultDatabaseName"/> on first connection to a Simulation
    /// that has no user database (so the all-T-SQL use case keeps working
    /// without an explicit import / CREATE DATABASE).
    /// <see cref="ImportBacpac(Stream, out BacpacImportResult, BacpacImportOptions?)"/>
    /// adds further entries; <c>USE &lt;db&gt;</c> switches a session's
    /// <see cref="SimulatedDbConnection.CurrentDatabase"/> across entries
    /// (Msg 911 on miss). Fresh connections pick the lazy seed when present,
    /// else the alphabetically-first entry (see
    /// <see cref="SimulatedDbConnection"/>'s ResolveInitialDatabase).
    /// Every session reads it while another may create, drop or rename a
    /// database, so it is concurrent; a writer still takes its lock, which
    /// serializes the read-modify-writes (id allocation, the rename's re-key,
    /// the name checks) the dictionary alone can't make atomic.
    /// </summary>
    internal readonly ConcurrentDictionary<string, Database> Databases = new(concurrencyLevel: 1, capacity: 8, BuiltInToken.Comparer);

    /// <summary>
    /// Assigns <paramref name="db"/> the smallest free <c>database_id</c> ≥ 5
    /// (the reserved block 1–4 is the four system databases) and adds it to
    /// <see cref="Databases"/> under its name. Locks <see cref="Databases"/>
    /// for the read-modify-write so concurrent <c>CREATE DATABASE</c> /
    /// <c>ImportBacpac</c> calls can't collide on an id or the dictionary.
    /// Callers already holding the <see cref="Databases"/> lock use
    /// <see cref="RegisterUserDatabaseLocked"/> instead.
    /// </summary>
    internal void RegisterUserDatabase(Database db)
    {
        lock (this.Databases)
            RegisterUserDatabaseLocked(db);
    }

    /// <summary>
    /// The id-allocation + insert body of <see cref="RegisterUserDatabase"/>,
    /// assuming the caller already holds the <see cref="Databases"/> lock (the
    /// lazy default-database seed in <c>SimulatedDbConnection</c> runs inside
    /// that lock). Picks the smallest <see cref="short"/> ≥ 5 not currently
    /// held by any database; a freed id (from a dropped database) is naturally
    /// the smallest gap, so it's reused first — matching real SQL Server. The
    /// database starts from <c>model</c>'s scoped configuration, as real's
    /// does (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    internal void RegisterUserDatabaseLocked(Database db)
    {
        if (this.Databases.TryGetValue(ModelDatabaseName, out var model))
            db.ScopedConfiguration.CopyFrom(model.ScopedConfiguration);
        var used = new HashSet<short>();
        foreach (var (_, existing) in this.Databases)
            _ = used.Add(existing.Id);
        short id = 5;
        while (used.Contains(id))
            id++;
        db.Id = id;
        if (!this.Databases.TryAdd(db.Name, db))
            throw new ArgumentException($"A database named '{db.Name}' is already registered.", nameof(db));
    }

    /// <summary>
    /// Server logins, keyed by name: the installed Windows logins
    /// (<see cref="InstalledWindowsLogins"/>) and the SQL-authentication ones
    /// <c>CREATE LOGIN</c> adds. While it holds no SQL login
    /// (<see cref="HasNoSqlLogins"/>) the TDS endpoint
    /// (<see cref="ListenLocalAsync(int, CancellationToken)"/>) accepts any credentials; once one
    /// exists, the endpoint enforces LOGIN7 credentials against this
    /// registry (mismatch → Msg 18456 and disconnect). In-process
    /// <see cref="CreateDbConnection"/> sessions never authenticate — that's
    /// how logins are seeded. <c>ALTER LOGIN … WITH PASSWORD</c> replaces the
    /// (immutable) entry wholesale so concurrent endpoint reads see a
    /// consistent hash.
    /// </summary>
    internal readonly ConcurrentDictionary<string, ServerLogin> Logins = new(concurrencyLevel: 1, capacity: 16, ServerNameComparer.Instance);

    /// <summary>
    /// Per-Simulation monotonic counter for user server-principal ids (created
    /// logins + custom server roles). Seeded past the installed Windows logins
    /// (259–261) so the first allocation returns 262 — ids 1 / 2 are the
    /// synthetic <c>sa</c> / <c>public</c> rows, 3–20 are the fixed server roles
    /// (<see cref="FixedServerRoles"/>), and real SQL Server allocates user server
    /// principals past the principals its install creates, never reusing one.
    /// </summary>
    private int nextPrincipalId = SystemPrincipalId;

    /// <summary>
    /// Allocates the next server-principal id for a freshly-created
    /// <see cref="ServerLogin"/> or custom server role. <c>ALTER LOGIN</c>
    /// preserves the existing id rather than allocating a new one.
    /// </summary>
    internal int AllocatePrincipalId() => Interlocked.Increment(ref this.nextPrincipalId);

    /// <summary>
    /// Stable install-time timestamp used as the <c>create_date</c> /
    /// <c>modify_date</c> of the synthetic fixed <c>sys.server_principals</c>
    /// rows (<c>sa</c> / <c>public</c>) and as <c>sys.dm_os_sys_info</c>'s
    /// <c>sqlserver_start_time</c>. Captured once at construction, exactly
    /// as each <see cref="Database"/> seeds its fixed database principals' dates
    /// from a single <c>DateTime.UtcNow</c>.
    /// </summary>
    internal readonly DateTime SeedDate = DateTime.UtcNow;

    /// <summary><c>Environment.TickCount64</c> at construction, <c>sys.dm_os_sys_info</c>'s <c>sqlserver_start_time_ms_ticks</c>.</summary>
    internal readonly long StartTicks = Environment.TickCount64;

    /// <summary>The waits the server's sessions have finished, <c>sys.dm_os_wait_stats</c>' rows.</summary>
    internal readonly WaitStatistics WaitStats = new();

    /// <summary>
    /// Counts a finished wait of <paramref name="milliseconds"/> on
    /// <paramref name="waitType"/> for the server and for
    /// <paramref name="session"/>, whose <c>sys.dm_exec_session_wait_stats</c>
    /// rows it feeds.
    /// </summary>
    internal void RecordWait(SessionToken session, string waitType, long milliseconds)
    {
        this.WaitStats.Record(waitType, milliseconds);
        if (session.Waits is not { } waits)
        {
            var created = new WaitStatistics();
            waits = Interlocked.CompareExchange(ref session.Waits, created, null) ?? created;
        }
        waits.Record(waitType, milliseconds);
    }

    /// <summary>
    /// Global temp tables (<c>##foo</c>) — instance-wide, visible to every
    /// connection on this <see cref="Simulation"/>. Created by any session via
    /// <c>CREATE TABLE ##foo</c>; the creating connection is stamped on
    /// <see cref="HeapTable.OwnerSession"/> and used by
    /// <see cref="SimulatedDbConnection.Dispose"/> to auto-drop the entry at
    /// session close. Any session can DROP / TRUNCATE / SELECT / DML a
    /// <c>##foo</c> regardless of ownership — probe-confirmed against SQL
    /// Server 2025 (any session can drop another's global temp).
    /// </summary>
    /// <remarks>
    /// Probe-confirmed against SQL Server 2025 (pooling disabled) that the
    /// auto-drop fires unconditionally on owner-disconnect — Microsoft Learn's
    /// "dropped when all tasks have stopped referencing" wording is misleading.
    /// A non-owner session mid-statement at the moment of owner-disconnect
    /// observes Msg 208 on its next reference to the table. No reference
    /// counting needed.
    /// </remarks>
    internal readonly ConcurrentDictionary<string, HeapTable> GlobalTempTables = new(concurrencyLevel: 1, capacity: 0, BuiltInToken.Comparer);

    /// <summary>
    /// Virtual <c>sys.&lt;view&gt;</c> catalog views (<c>sys.schemas</c>,
    /// <c>sys.tables</c>, <c>sys.objects</c>), keyed by leaf name. Each
    /// projects live <see cref="Database"/> / <see cref="Schema"/> /
    /// <see cref="HeapTable"/> metadata on every read; rows aren't cached.
    /// Materialized once per process via <see cref="BuiltInResources"/>.
    /// </summary>
    internal static FrozenDictionary<string, CatalogView> CatalogViews => BuiltInResources.CatalogViews.Value;

    private long transactionCommitCounter;

    /// <summary>
    /// Serializes committing transactions' version-store stamping: the
    /// committer draws <see cref="NextTransactionCommitId"/>, stamps every row
    /// it wrote, and only then publishes the id with
    /// <see cref="PublishTransactionCommitId"/>, all under this lock. A
    /// snapshot taken while the stamps land still reads the old counter, so it
    /// sees none of the transaction's rows; one taken after sees them all.
    /// Publishing first would let a snapshot read a stamp whose rows are still
    /// marked in flight, see them hidden, and see them appear on its next read.
    /// Ordered before the tables' version gates and nothing else.
    /// </summary>
    internal readonly Lock CommitGate = new();

    /// <summary>
    /// The commit id the next committing transaction stamps its rows with,
    /// read under <see cref="CommitGate"/>. Monotonic, <b>instance-scoped</b>,
    /// never reused — one sequence for every database, mirroring real SQL
    /// Server's server-wide transaction sequence number (its version store
    /// lives in <c>tempdb</c>, not per database). Instance scope is what makes
    /// a snapshot stamp comparable across databases: a SNAPSHOT transaction
    /// fixes one stamp at its first data-access statement and reads <em>every</em>
    /// database as of that instant (probe-confirmed against SQL Server 2025 —
    /// a transaction whose first read was in one database still sees the
    /// pre-update state of another it reads later). Each committing transaction
    /// takes one stamp however many databases it wrote to. The counter starts
    /// at zero so the implicit "Xmin = 0" for rows that pre-date the first
    /// SI / RCSI read is visible to any snapshot.
    /// </summary>
    internal long NextTransactionCommitId => this.transactionCommitCounter + 1;

    /// <summary>Makes <paramref name="commitId"/>, whose rows are stamped, the current stamp; under <see cref="CommitGate"/>.</summary>
    internal void PublishTransactionCommitId(long commitId) => Interlocked.Exchange(ref this.transactionCommitCounter, commitId);

    private long transactionIdCounter;

    /// <summary>
    /// Draws the next id from the server-wide counter <c>CURRENT_TRANSACTION_ID()</c>
    /// and the transaction DMVs report: one per user transaction at its BEGIN,
    /// and one per autocommit statement that asks.
    /// </summary>
    internal long AllocateTransactionId() => Interlocked.Increment(ref this.transactionIdCounter);

    /// <summary>
    /// The last transaction id allocated server-wide; a transaction whose id
    /// exceeds a value read here began after the read.
    /// </summary>
    internal long LastAllocatedTransactionId => Volatile.Read(ref this.transactionIdCounter);

    private long tempTableCounter;

    /// <summary>
    /// The name a local <c>#temp</c> table carries inside <c>tempdb</c>, which
    /// the messages naming the table (Msg 515, Msg 2628) spell out: the written
    /// name padded with underscores to 116 characters, then twelve hex digits
    /// of a server-wide counter that every local temp table's creation
    /// advances, 128 characters in all (probed 2026-09-28 against SQL Server
    /// 2025). Real's counter carries the instance's history, so the digits
    /// match its shape, not its value.
    /// </summary>
    internal string AllocateTempTableInternalName(string name) =>
        $"{name.PadRight(116, '_')}{Interlocked.Increment(ref this.tempTableCounter):X12}";

    private int temporaryObjectSuffixCounter;

    /// <summary>The next session's share of the server-wide counter its local temporary procedures' names end in (<see cref="SimulatedDbConnection.TemporaryProcedureName"/>).</summary>
    internal int AllocateTemporaryObjectSuffix() => Interlocked.Increment(ref this.temporaryObjectSuffixCounter);

    /// <summary><c>tempdb</c>'s <c>dbo</c> schema, where the temporary procedures live.</summary>
    internal Schema TempdbDbo => this.Databases[TempdbDatabaseName].Schemas[Database.DefaultSchemaName];

    private long tableVariableCounter;

    /// <summary>
    /// The name a table variable carries inside <c>tempdb</c>, which Msg 2628
    /// and its system-named constraints spell out: <c>#</c> and the eight hex
    /// digits of its negative object id (<c>#B9CBEB0A</c>), a fresh one for
    /// each declaration (probed 2026-09-28 against SQL Server 2025). Real
    /// draws the id from <c>tempdb</c>'s allocator, whose values carry the
    /// instance's history, so the digits match its shape, not its value. The
    /// id is the table variable's object id, which <c>tempdb</c>'s catalog
    /// lists it under, and which no user database's allocator spends.
    /// </summary>
    internal (int ObjectId, string InternalName) AllocateTableVariableIdentity()
    {
        var sequence = (uint)Interlocked.Increment(ref this.tableVariableCounter);
        var objectId = 0x8000_0000u | ((0x2100_0000u + (sequence * 999_983u)) & 0x7FFF_FFFFu);
        return (unchecked((int)objectId), $"#{objectId:X8}");
    }

    /// <summary>
    /// Reads the current value of the commit-id counter without advancing it.
    /// Used to stamp a snapshot at first read under SNAPSHOT isolation and at
    /// each statement's first read under READ_COMMITTED_SNAPSHOT. Returning the
    /// latest committed stamp guarantees readers see every transaction that
    /// committed before the snapshot was taken.
    /// </summary>
    internal long CurrentTransactionCommitId => Interlocked.Read(ref this.transactionCommitCounter);

    /// <summary>
    /// Active SNAPSHOT-isolation transactions whose snapshot Xid is still
    /// load-bearing — every entry's <see cref="SimulatedDbTransaction.SnapshotXid"/>
    /// is non-null and the tx hasn't reached Commit / Rollback / Dispose yet.
    /// Populated by <see cref="Parser.BatchContext.ResolveSnapshotXidForRead"/>
    /// on first user-table read of an SI tx; drained by the corresponding
    /// finalization path. Read by the version-store GC to compute the oldest
    /// active snapshot Xid (HVs whose <c>Xmax &lt;= oldest_active</c> are safe
    /// to drop), and by <c>sys.dm_tran_active_snapshot_database_transactions</c>
    /// to enumerate per-session SI state. Instance-scoped alongside the commit
    /// counter: one stamp reaches every database, so a snapshot open anywhere
    /// pins history everywhere.
    /// </summary>
    /// <remarks>
    /// Keyed by <see cref="SessionToken"/> and valued by a copy of the three
    /// facts its readers need, rather than by the transaction: a transaction
    /// holds its connection (ADO.NET requires it to), so a simulation-wide
    /// dictionary of transactions would pin every session that ever opened a
    /// snapshot. One entry per session is exact — a session has at most one
    /// current transaction.
    /// </remarks>
    internal readonly ConcurrentDictionary<SessionToken, ActiveSnapshotRegistration> ActiveSnapshotTxs = new();

    /// <summary>
    /// Every token <c>sp_getbindtoken</c> has handed out, for
    /// <c>sp_bindsession</c> to find its transaction by — weakly, so a
    /// transaction an abandoned session left open is no more pinned than its
    /// session (see <see cref="SessionToken"/>).
    /// </summary>
    internal readonly ConcurrentDictionary<string, BindTokenIssue> BindTokens = new(concurrencyLevel: 1, capacity: 0, StringComparer.Ordinal);

    /// <summary>
    /// <paramref name="transaction"/>'s bind token, drawn the first time a
    /// session asks for it: 32 characters from real's alphabet, <c>-</c>
    /// through <c>l</c>, in real's shape — 22 drawn, <c>5---</c>, 4 drawn,
    /// <c>--</c> (probed 2026-10-07 against SQL Server 2025).
    /// </summary>
    internal string IssueBindToken(SimulatedDbTransaction transaction)
    {
        if (transaction.BindToken is { } issued)
            return issued;
        Span<char> token = stackalloc char[32];
        for (var i = 0; i < token.Length; i++)
            token[i] = (char)RandomNumberGenerator.GetInt32('-', 'm');
        "5---".AsSpan().CopyTo(token[22..]);
        "--".AsSpan().CopyTo(token[30..]);
        var text = new string(token);
        this.BindTokens[text] = new BindTokenIssue(new WeakReference<SimulatedDbTransaction>(transaction));
        return transaction.BindToken = text;
    }

    /// <summary>
    /// Random 12-byte tail (raw bytes [4..15] of the produced GUID) for
    /// <see cref="GenerateNewSequentialId"/>. Filled once at construction —
    /// stands in for SQL Server's "MAC address + boot timestamp" anchor that
    /// distinguishes one server's sequence from another's, a value no secret
    /// rests on, so it is drawn from the process's shared generator rather
    /// than the cryptographic one, which every new simulation's construction
    /// paid for.
    /// </summary>
    private readonly byte[] newSequentialIdAnchor = DrawSequentialIdAnchor();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The anchor tells one simulation's sequence from another's; it is no secret.")]
    private static byte[] DrawSequentialIdAnchor()
    {
        var anchor = new byte[12];
        Random.Shared.NextBytes(anchor);
        return anchor;
    }

    /// <summary>
    /// Per-Simulation monotonic counter for session ids. Each
    /// <see cref="SimulatedDbConnection"/> claims a fresh SPID on construction
    /// via <see cref="AllocateSpid"/>. Real SQL Server reserves SPIDs 1-50
    /// for system / internal use and starts user sessions at 51; the counter
    /// here is seeded so the first allocation also returns 51, matching
    /// the deadlock-victim message convention.
    /// </summary>
    private int nextSpid = 50;

    /// <summary>
    /// Live session registry — one <see cref="SessionToken"/> per
    /// <see cref="SimulatedDbConnection"/>, added at construction and removed
    /// when the connection is disposed or its session reclaimed. The
    /// <c>sys.dm_tran_locks</c> / <c>sys.dm_os_waiting_tasks</c> DMVs and the
    /// <c>sp_who</c> family enumerate it to surface waiter rows (a waiter's
    /// state lives on its token's <see cref="SessionToken.WaitingOnResource"/>,
    /// not on the resource).
    /// </summary>
    /// <remarks>
    /// Tokens, not connections: holding the connection here would keep every
    /// abandoned one alive forever, which is the whole reason the state it
    /// leaked behind could never be reclaimed. A token weighs a handful of
    /// fields and reaches its connection only weakly.
    /// </remarks>
    internal readonly HashSet<SessionToken> Sessions = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The session ids a pooled connection's reset is moving onto a fresh
    /// connection, guarded by <see cref="Sessions"/>. Real's session outlives
    /// <c>sp_reset_connection</c>, so a <c>KILL</c> meeting one mid-reset
    /// waits for its successor rather than finding no session (Msg 6106) or
    /// one whose transport isn't yet attached.
    /// </summary>
    internal readonly HashSet<int> ResettingSpids = [];

    /// <summary>Marks <paramref name="spid"/> as mid-reset, until <see cref="EndSessionReset"/>.</summary>
    internal void BeginSessionReset(int spid)
    {
        lock (this.Sessions)
            _ = this.ResettingSpids.Add(spid);
    }

    /// <summary>Ends <see cref="BeginSessionReset"/>'s mark.</summary>
    internal void EndSessionReset(int spid)
    {
        lock (this.Sessions)
            _ = this.ResettingSpids.Remove(spid);
    }

    /// <summary>Whether a pooled connection's reset is moving <paramref name="spid"/> onto a fresh connection.</summary>
    internal bool IsResettingSession(int spid)
    {
        lock (this.Sessions)
            return this.ResettingSpids.Contains(spid);
    }

    /// <summary>When a LOB chain a write gave up may go to another row (see <see cref="Storage.LobReclamation"/>).</summary>
    internal readonly LobReclamation LobReclamation;

    /// <summary>Registers a connection's session at construction time.</summary>
    internal void RegisterConnection(SimulatedDbConnection connection)
    {
        lock (this.Sessions)
            _ = this.Sessions.Add(connection.Session);
    }

    /// <summary>Unregisters a session at dispose / reclaim time.</summary>
    internal void UnregisterConnection(SimulatedDbConnection connection)
    {
        lock (this.Sessions)
            _ = this.Sessions.Remove(connection.Session);
        // A session that logged in logs out once, a pooled reset's replaced
        // one excepted, since its successor carries the login on.
        if (Interlocked.Exchange(ref connection.Session.LoggedIn, 0) == 1 && !connection.ReplacedByReset)
        {
            _ = Interlocked.Increment(ref this.LogoutCount);
            ExtendedEvents.XeSessionEvents.Logout(connection);
            Audit.AuditSites.Logout(connection);
            this.NoteTraceLogout(connection);
        }
    }

    /// <summary>
    /// The server's cumulative activity the <c>sys.dm_os_performance_counters</c>
    /// rate counters report: logins and logouts (a pooled reset counted
    /// apart), and the batches its sessions sent.
    /// </summary>
    internal long LoginCount, LogoutCount, ConnectionResetCount, BatchRequestCount;

    /// <summary>
    /// Snapshot of the sessions whose connection is still resolvable. The
    /// caller iterates the snapshot rather than the live set so concurrent
    /// open / dispose during enumeration is safe. A session whose connection
    /// has been collected but whose teardown hasn't been drained yet still
    /// resolves (its token's weak reference tracks resurrection), so a
    /// leaked session keeps reporting through <c>sp_who</c> for exactly as
    /// long as it keeps holding locks.
    /// </summary>
    internal SimulatedDbConnection[] SnapshotConnections()
    {
        SessionToken[] tokens;
        lock (this.Sessions)
            tokens = [.. this.Sessions];
        var live = new List<SimulatedDbConnection>(tokens.Length);
        foreach (var token in tokens)
        {
            if (token.TryResolveOwner() is { } connection)
                live.Add(connection);
        }
        return [.. live];
    }

    /// <summary>
    /// Sessions whose connection was finalized without a <c>Dispose</c>,
    /// waiting for a normal worker thread to tear them down. The connection's
    /// finalizer resurrects it into this queue rather than doing the work
    /// there: a teardown rolls a transaction back, releases locks and pulses
    /// the lock manager's gate, none of which belongs on the finalizer thread.
    /// </summary>
    private readonly ConcurrentQueue<SimulatedDbConnection> abandonedSessions = new();

    /// <summary>
    /// Called from <see cref="SimulatedDbConnection.Dispose(bool)"/>'s
    /// finalizer arm. Enqueuing <c>this</c> from a finalizer resurrects the
    /// object, which is the point — the teardown needs the session state the
    /// connection still holds (its open transaction, its session application
    /// locks, its <c>##temp</c> ownership).
    /// </summary>
    internal void EnqueueAbandonedSession(SimulatedDbConnection connection) =>
        this.abandonedSessions.Enqueue(connection);

    /// <summary>Whether a finalized session waits in the abandoned-session queue, read lock-free.</summary>
    internal bool HasAbandonedSessions => !this.abandonedSessions.IsEmpty;

    /// <summary>
    /// Test-observable: how many sessions this simulation has reclaimed.
    /// </summary>
    internal int SessionsReclaimed;

    /// <summary>
    /// Tears down every session whose connection was abandoned without a
    /// <c>Dispose</c>, and returns how many this call reclaimed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Reclamation runs the connection's own <c>Dispose</c> path, so an open
    /// transaction rolls back through the transaction's own machinery
    /// (releasing its locks, discarding its version-store entries, unpinning
    /// the snapshot), session application locks release through the same bulk
    /// release <c>Close</c> uses, <c>##global</c> temp tables the session owned
    /// drop under the same ownership rule, cursors deallocate, and the SPID
    /// retires from <see cref="Sessions"/>. Nothing here is a parallel
    /// implementation of any of that.
    /// </para>
    /// <para>
    /// A session that is mid-statement is skipped and re-queued. In practice
    /// the case can't arise — the executing thread's stack holds the
    /// connection, so it isn't collectable — but the check is what makes that
    /// an assertion rather than an assumption, and it costs one field read.
    /// It reads the session thread's own marker, which a parallel-aggregate
    /// worker never writes.
    /// </para>
    /// <para>
    /// Timing is nondeterministic, as real's is: real SqlClient's finalizer
    /// closes the socket at some GC's discretion and the server resets the
    /// session then. Here the trigger is the same GC plus the next call to
    /// this method — from a new connection, from a lock acquisition, or from
    /// the version-store collector.
    /// </para>
    /// </remarks>
    internal int ReclaimAbandonedSessions()
    {
        if (this.abandonedSessions.IsEmpty)
            return 0;
        // One sweep at a time. A teardown rolls its transaction back, which
        // runs the version-store collector, which sweeps — so without this the
        // drain would re-enter itself once per queued session and recurse as
        // deep as the queue is long. A concurrent caller declining is right
        // too: the sweep is opportunistic, and whoever is already in it will
        // reach the same entries.
        if (Interlocked.CompareExchange(ref this.reclaimInProgress, 1, 0) != 0)
            return 0;
        try
        {
            return this.DrainAbandonedSessions();
        }
        finally
        {
            Volatile.Write(ref this.reclaimInProgress, 0);
        }
    }

    private int reclaimInProgress;

    /// <summary>Body of <see cref="ReclaimAbandonedSessions"/>, run by the
    /// single sweeper that won the gate above.</summary>
    private int DrainAbandonedSessions()
    {
        var reclaimed = 0;
        // Bounded by the queue length observed on entry so a teardown that
        // re-queues a mid-statement session can't spin here.
        for (var remaining = this.abandonedSessions.Count; remaining > 0; remaining--)
        {
            // Two paths deliberately leave a dequeued connection undisposed:
            // one whose session is already torn down, and one that is
            // mid-statement and gets re-queued. Disposing on either would be
            // the bug.
            if (!this.abandonedSessions.TryDequeue(out var connection))
                break;
            if (connection.Session.Reclaimed)
                continue;
            if (connection.Session.CurrentExecutingThreadId is not null)
            {
                this.abandonedSessions.Enqueue(connection);
                continue;
            }
            // The session's own Close + Dispose, not a cleanup routine of its
            // own: an abandoned session has to end exactly the way a closed one
            // does, and the moment the two paths diverge one of them starts
            // leaking what the other releases. Its readers alone end
            // differently: no client reads them again, so the rest of their
            // batches never runs, where a Close runs it to its end.
            connection.AbandonOpenReaders();
            using (connection)
                connection.Close();
            reclaimed++;
        }
        _ = Interlocked.Add(ref this.SessionsReclaimed, reclaimed);
        return reclaimed;
    }

    /// <summary>
    /// Per-Simulation lock coordinator — single gate every
    /// <see cref="LockResource"/> acquisition / release serializes through,
    /// plus the cycle-detection walker. One instance per simulation.
    /// </summary>
    internal readonly LockManager LockManager = new();

    /// <summary>
    /// Monotonic counter bumped by every successful CREATE / DROP / ALTER
    /// statement, plus <c>ImportBacpac</c>. Reads via <c>Volatile.Read</c>
    /// for cache-version comparisons; writes via
    /// <see cref="Interlocked.Increment(ref long)"/>. The
    /// <see cref="planCache"/> stamps each stored <see cref="Selection"/>
    /// with the version it was parsed under, and a lookup whose live version
    /// differs treats the entry as stale and re-parses.
    /// </summary>
    internal long SchemaVersion;

    /// <summary>
    /// Monotonic count of <c>ALTER XML SCHEMA COLLECTION … ADD</c>s, written
    /// via <see cref="Interlocked.Increment(ref long)"/>: each collection
    /// records the count its last one reached, and each batch the count as it
    /// began, which together tell a variable typed by a collection altered
    /// mid-batch (Msg 6323).
    /// </summary>
    internal long XmlSchemaCollectionAlterations;

    /// <summary>
    /// The cacheable catalog views' rows, kept across statements and indexed
    /// on demand; every <see cref="BumpSchemaVersion"/> invalidates it, as does
    /// each non-DDL statement that changes what one of those views projects.
    /// </summary>
    internal readonly CatalogRowCache CatalogRows = new();

    /// <summary>
    /// Set once any column in the simulation is declared or altered
    /// <c>MASKED</c>, and never cleared: until then a query's compile skips the
    /// Dynamic Data Masking walk over its projection outright
    /// (<see cref="Parser.DataMask.OfProjection"/>).
    /// </summary>
    internal volatile bool DeclaresDataMasks;

    /// <summary>Set once any column is given a sensitivity classification, and never cleared.</summary>
    internal volatile bool DeclaresSensitivity;

    /// <summary>Whether a query's compile follows the columns its own read, for a mask or a classification one may carry.</summary>
    internal bool TracksColumnReads => this.DeclaresDataMasks || this.DeclaresSensitivity;

    /// <summary>
    /// Set once any security policy in the simulation is created, and never
    /// cleared: until then no read or write asks whether a table carries
    /// row-level security (<see cref="Parser.RowSecurity.For"/>).
    /// </summary>
    internal volatile bool DeclaresSecurityPolicies;

    /// <summary>
    /// The trace flags <c>DBCC TRACEON( …, -1)</c> turned on server-wide, which
    /// every session sees beside its own <see cref="SimulatedDbConnection.TraceFlags"/>.
    /// Guarded by locking the set itself.
    /// </summary>
    internal readonly HashSet<int> GlobalTraceFlags = [];

    /// <summary>Whether <paramref name="flag"/> is on server-wide.</summary>
    internal bool IsGlobalTraceFlagOn(int flag)
    {
        lock (this.GlobalTraceFlags)
            return this.GlobalTraceFlags.Contains(flag);
    }

    /// <summary>
    /// Whether some database is single-user, restricted or held in transition,
    /// whose admission checks (Msg 924, 952) run as a statement's names
    /// resolve. While it holds, the plan cache neither records nor replays (see
    /// <see cref="PlanCacheKeyFor"/>), so every statement parses where the
    /// checks run rather than replaying a plan that skips them.
    /// </summary>
    internal volatile bool DatabaseAdmissionRestricted;

    /// <summary>
    /// Recomputes <see cref="DatabaseAdmissionRestricted"/> after a database's
    /// access mode or transition changed, retiring the plans cached under the
    /// old admission.
    /// </summary>
    internal void NoteDatabaseAdmissionChanged()
    {
        var restricted = false;
        foreach (var (_, database) in this.Databases)
        {
            if (database.UserAccess != 0 || database.TransitionConnection is not null)
            {
                restricted = true;
                break;
            }
        }
        this.DatabaseAdmissionRestricted = restricted;
        this.BumpSchemaVersion();
    }

    /// <summary>
    /// Increments <see cref="SchemaVersion"/>, signaling that any cached
    /// <see cref="Selection"/> parsed under the prior version is potentially
    /// stale, and invalidates <see cref="CatalogRows"/>. Called by the
    /// Create / Drop / Alter dispatch arm — except for a temp table's own
    /// <c>CREATE</c> and <c>DROP</c>, which nothing cached depends on — and by
    /// <c>ImportBacpac</c>.
    /// </summary>
    internal void BumpSchemaVersion()
    {
        _ = Interlocked.Increment(ref this.SchemaVersion);
        this.CatalogRows.Invalidate();
        // A logging database whose definitions moved records the change, which no row replay crosses.
        foreach (var (_, database) in this.Databases)
        {
            if (database.KeepsLog)
                database.LogDefinitionChange();
        }
    }

    /// <summary>
    /// Allocates the next session id (SPID) for a freshly-constructed
    /// <see cref="SimulatedDbConnection"/>. Used to fill the <c>Process ID
    /// &lt;N&gt;</c> slot in Msg 1205 (deadlock victim) and to identify
    /// lock holders / waiters in any future <c>sys.dm_tran_locks</c> /
    /// <c>sys.dm_exec_sessions</c> projection.
    /// </summary>
    internal int AllocateSpid() => Interlocked.Increment(ref this.nextSpid);

    /// <summary>
    /// Backs <c>@@CONNECTIONS</c>: the count of sessions allocated since the
    /// <see cref="Simulation"/> was constructed. Derived from the SPID
    /// allocator's distance past its seed (50), so it advances on every
    /// <see cref="SimulatedDbConnection"/> without a separate counter. Real
    /// SQL Server reports cumulative login attempts since server start; the
    /// session-allocation count is the closest cheap in-process proxy.
    /// </summary>
    internal int ConnectionsAllocated => Volatile.Read(ref this.nextSpid) - 50;

    /// <summary>
    /// Monotonic counter for <see cref="GenerateNewSequentialId"/>; each call
    /// reserves the next value via <see cref="Interlocked.Increment(ref long)"/>
    /// and packs it into raw bytes [0..3] of the produced GUID.
    /// </summary>
    private long newSequentialIdCounter;

    /// <summary>
    /// Produces the next <c>NEWSEQUENTIALID()</c> value: a
    /// <see cref="Guid"/> whose comparison under SQL Server's
    /// <c>uniqueidentifier</c> ordering rules is strictly greater than
    /// every value previously returned for this <see cref="Simulation"/>.
    /// </summary>
    /// <remarks>
    /// SQL Server's <c>uniqueidentifier</c> compares group-by-group from
    /// most significant to least: bytes <c>[10..15]</c>, then <c>[8..9]</c>,
    /// then <c>[6..7]</c>, then <c>[4..5]</c>, then <c>[0..3]</c>; within
    /// each group the lower-indexed byte is more significant. To get
    /// strict monotonicity the simulator fixes bytes <c>[4..15]</c> for the
    /// lifetime of the simulation and packs an incrementing 64-bit counter
    /// into bytes <c>[0..3]</c> big-endian (raw byte 0 = MSB, raw byte 3 =
    /// LSB). Each increment lands in the comparison-LSB position
    /// (raw byte 3) and carries propagate left toward higher comparison
    /// significance — matching real SQL Server's per-call delta.
    /// Monotonicity holds for the first 2^32 calls; beyond that the counter
    /// wraps and the cycle restarts. The GUID is constructed via
    /// <see cref="Guid(ReadOnlySpan{byte}, bool)"/> with <c>bigEndian</c>
    /// true, so its display order matches the raw byte order assembled here.
    /// </remarks>
    internal Guid GenerateNewSequentialId()
    {
        var counter = (uint)Interlocked.Increment(ref this.newSequentialIdCounter);
        Span<byte> bytes = stackalloc byte[16];
        bytes[0] = (byte)(counter >> 24);
        bytes[1] = (byte)(counter >> 16);
        bytes[2] = (byte)(counter >> 8);
        bytes[3] = (byte)counter;
        this.newSequentialIdAnchor.CopyTo(bytes[4..]);
        return new Guid(bytes, bigEndian: true);
    }

    /// <summary>
    /// Top-level statement dispatch. Iterates through the command's tokens,
    /// dispatching each statement to its dedicated parser by leading keyword.
    /// Yields outcomes for data-producing statements (SELECT, INSERT) and runs
    /// schema/control statements for side-effect only (CREATE, SET, ALTER,
    /// DBCC). The shape mirrors <c>Expression.ResolveBuiltIn</c>: a single
    /// switch with one case per keyword, each delegating to a focused method.
    /// </summary>
    /// <remarks>
    /// Statement separators (<c>;</c>) are <i>optional</i> between most
    /// statements, mirroring real SQL Server's relaxed batch grammar. Two
    /// exceptions: a CTE (<c>WITH</c>) directly following another statement
    /// raises Msg 319, and a <c>MERGE</c> not terminated by <c>;</c> raises
    /// Msg 10713. The loop drains explicit separators at the top of each
    /// iteration; statement parsers are expected to leave <see cref="ParserContext.Token"/>
    /// at their first un-consumed token (the lookahead-position contract on
    /// <see cref="ParserContext"/>). For parsers that historically left
    /// <c>Token</c> on the last token they consumed (DBCC's closing <c>)</c>,
    /// SET-session-state's <c>ON</c>/<c>OFF</c>, etc.) the bottom of the loop
    /// normalizes by advancing one token when <c>Token</c> isn't already at a
    /// recognizable statement boundary.
    /// </remarks>
    /// <param name="command">The command whose <see cref="DbCommand.CommandText"/> is dispatched.</param>
    /// <param name="continueOnError">
    /// Marks a top-level batch. When <see langword="true"/> (the default —
    /// both the in-process ADO surface and the TDS wire pass it), a
    /// statement-terminating error outside any TRY frame is emitted as a
    /// <see cref="SimulatedErrorOutcome"/> and the batch continues to the next
    /// statement (real SQL Server's default severity model), so both front
    /// doors render one shared outcome stream. Child batches (proc / trigger /
    /// UDF / dynamic-SQL bodies) construct their own <see cref="BatchContext"/>
    /// and leave this <see langword="false"/>, so their errors throw and
    /// surface at the invoking statement. Batch-aborting errors (deadlock
    /// class 13, class ≥ 17, an uncaught THROW, a bind-class name-resolution
    /// miss) end the batch regardless.
    /// </param>
    internal IEnumerable<SimulatedStatementOutcome> CreateResultSetsForCommand(SimulatedDbCommand command, bool continueOnError = true)
    {
        // Counted for the whole enumeration, which is what makes it a measure
        // of load rather than of arrival: a reader held open is a statement
        // still in flight. Child batches (proc / UDF / dynamic-SQL bodies)
        // don't re-enter here, so one execution counts once.
        _ = Interlocked.Increment(ref this.statementsInFlight);
        _ = Interlocked.Increment(ref this.BatchRequestCount);
        SessionRequest? request = null;
        SimulatedDbTransaction? carriedOnDoomed = null;
        if (command.Connection is { } requester)
        {
            requester.JoinBackgroundProduction();
            requester.BeginCommand();
            // An in-process command is a request of its own from here until
            // its reader passes the batch's end, and runs only between the
            // outcomes of the others a reader holds open: the MARS rules real
            // applies to the requests of one session apply to it. A TDS
            // session counts its requests itself, and a command run inside a
            // request is part of it.
            if (requester is { FramesEveryStatement: false, ExecutingRequest: null })
            {
                request = requester.BeginSessionRequest(inProcess: true, consumed: !command.ReadByReader);
                command.Request = request;
            }
        }
        try
        {
            if (request is not null)
                command.Connection!.ResumeRequest(request);
            // What sys.dm_exec_requests reports, the running request's own once
            // it has taken the connection from any other.
            if (command.Connection is { } running)
            {
                var session = running.Session;
                session.RequestStartUtc = DateTime.UtcNow;
                session.RunningPlan = null;
                session.BatchText = command.SentText;
                if (running.ExecutingRequest is { InProcess: false } overWire)
                    running.Transport.OfRequest(overWire.RequestId).BatchText = command.SentText;
                session.StatementStartIndex = 0;
            }
            if (request is not null)
            {
                SimulatedSqlException? timedOut = null;
                try
                {
                    command.Connection!.AwaitSession(request, command.TimeoutLeft);
                }
                catch (SimulatedSqlException timeout)
                {
                    timedOut = timeout;
                }
                if ((timedOut ?? command.Connection!.RefuseNewRequest()) is { } refused)
                {
                    refused.ResolveDiagnostics(1, 0, "");
                    command.Connection!.ExecutingRequest = null;
                    yield return new SimulatedErrorOutcome(refused);
                    yield break;
                }
            }
            // A transaction this session shared that another session ended
            // since its last batch is reported ahead of anything this one does
            // (probed 2026-10-07 against SQL Server 2025).
            if (command.Connection is { EndedUnderBinding: not null } notified)
            {
                notified.EndedUnderBinding = null;
                yield return new SimulatedInfoOutcome(SimulatedSqlException.TransactionEndedByAnotherSessionMessage(notified));
            }
            // What the client sends is settled before its request starts, a
            // stream among its parameters read.
            try
            {
                ParameterBinding.BindAll(command);
            }
            catch (SimulatedSqlException refused) when (command.Connection is { } refusing)
            {
                NoteRefusedRequest(refusing, refused);
                throw;
            }
            // The request's starting event fires once it has the session, its
            // completed event once its outcomes are through.
            var xeStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            if (command.Connection is { } xeConnection)
            {
                xeConnection.Session.XeSqlText = ExtendedEvents.XeEvents.IsRpc(command, out _) ? null : command.SentText;
                xeConnection.Session.RequestEndedByError = false;
                xeConnection.Session.Activity = null;
                (xeConnection.XeCallRows, xeConnection.XeModuleRows) = (-1, 0);
                ExtendedEvents.XeEvents.RequestStarting(xeConnection, command);
            }
            // A batch a WRITETEXT BULK suspended takes this request as its
            // data's, the request's own text going unread (probed 2026-10-07
            // against SQL Server 2025).
            IEnumerator<SimulatedStatementOutcome> outcomes;
            if (command.Connection is { ParkedBulkText: { } parked } resuming)
            {
                resuming.ParkedBulkText = null;
                command.ExecutionScope = resuming.BeginExecutionScope(command.TimeoutLeft, command.Request);
                outcomes = parked.Batch!;
            }
            else
            {
                outcomes = this.CreateResultSetsForCommandCore(command, continueOnError).GetEnumerator();
            }
            var parking = false;
            // The DML statement whose OUTPUT rows hold the session while they go out.
            ResultStream? heldBy = null;
            try
            {
                while (MoveNextAsMember(command.Connection, outcomes))
                {
                    var outcome = outcomes.Current;
                    // The response ends here as though the batch had, which
                    // waits on the connection for its data.
                    if (outcome is SimulatedBulkTextRequest waiting && command.Connection is { } waitingOn)
                    {
                        waiting.Batch = outcomes;
                        waiting.CommandText = command.SentText;
                        waitingOn.ParkedBulkText = waiting;
                        parking = true;
                        break;
                    }
                    // A DML statement's OUTPUT rows hold the session until the
                    // reader moves off them, unless they all fit in what real
                    // gets ahead of its client — through the windows they go
                    // out in (SimulatedRowsProduced).
                    if (request is not null)
                    {
                        if (outcome is not SimulatedRowsProduced)
                        {
                            request.HoldsSession = outcome is SimulatedQueryResult { CountsRowsReturned: false } output
                                && output.ClientBytes(SessionRequest.BytesAheadOfClient) > SessionRequest.BytesAheadOfClient;
                            heldBy = request.HoldsSession && outcome is SimulatedSqlResultSet { Stream: { } writing } ? writing : null;
                        }
                        command.Connection!.ExecutingRequest = null;
                    }
                    yield return outcome;
                    if (request is not null)
                    {
                        // Rows going out as the reader reads them hold it until
                        // their statement has ended.
                        if (heldBy is not { Complete: false })
                        {
                            request.HoldsSession = false;
                            heldBy = null;
                        }
                        // Other commands may have run while the consumer held
                        // the outcome, each on its own copy of the session's
                        // state.
                        command.Connection!.ResumeRequest(request);
                    }
                    // Another request ended the transaction this one works on:
                    // real carries on in it doomed, where reads run, a write
                    // is Msg 3930 and the batch's end rolls back with
                    // Msg 3998 (probed 2026-10-06 against SQL Server 2025). A
                    // TDS request learns of it as it resumes between
                    // statements.
                    if ((request ?? command.Connection?.ExecutingRequest) is { TransactionEndedUnder: true }
                        && carriedOnDoomed is null && command.Connection!.CurrentTransaction is null)
                    {
                        carriedOnDoomed = command.Connection.StartUnannouncedTransaction();
                        carriedOnDoomed.Doomed = true;
                    }
                }
            }
            finally
            {
                if (!parking)
                {
                    // A consumer that stops part way through leaves the
                    // statement producing its rows, whose thread and this one
                    // would unwind the batch at once.
                    command.Connection?.EndBackgroundProduction();
                    outcomes.Dispose();
                }
            }
            if (parking)
                yield break;
            if (command.Connection is { } xeCompleted)
            {
                var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(xeStarted);
                ExtendedEvents.XeEvents.RequestCompleted(xeCompleted, command, (long)elapsed.TotalMicroseconds, xeCompleted.Session.RequestEndedByError);
            }
            // Another request ended the transaction this one works on, and the
            // batch's end hasn't already rolled back what it carried on in.
            SimulatedErrorOutcome? abandoned = null;
            var stillDoomed = carriedOnDoomed is not null && ReferenceEquals(command.Connection!.CurrentTransaction, carriedOnDoomed);
            if (stillDoomed)
                carriedOnDoomed!.EndRollback();
            if (request is { TransactionEndedUnder: true } && (carriedOnDoomed is null || stillDoomed))
            {
                var uncommittable = SimulatedSqlException.UncommittableTransactionAtEndOfBatch();
                uncommittable.ResolveDiagnostics(1, 0, "");
                command.Connection!.LastErrorNumber = uncommittable.Number;
                abandoned = new SimulatedErrorOutcome(uncommittable);
            }
            // A MARS batch's transaction ends with it — in process, when the
            // batch overlapped another request.
            var stillActive = command.Connection is { CurrentTransaction: not null } ending
                && (ending.ScopesTransactionsToBatch || (request is not null && ending.OtherRequestsOutstanding()))
                    ? EndBatchScopedTransaction(command, ending)
                    : null;
            // The request is over once these go out, as a wire request is once
            // its response's last packet has.
            if (request is not null)
            {
                command.Connection!.ExecutingRequest = null;
                command.Connection.EndSessionRequest(request);
            }
            if (stillActive is not null)
                yield return stillActive;
            if (abandoned is not null)
                yield return abandoned;
        }
        finally
        {
            // A consumer disposing the stream mid-batch runs what follows on
            // this request's own state.
            if (request is { Finished: false })
                command.Connection!.ResumeRequest(request);
            // A cancelled execution has unwound by here, whichever safe point
            // saw the cancellation; what it leaves behind is the same for
            // every front door.
            if (command.Connection is { ExecutionCancellationRequested: true } cancelled)
                cancelled.SettleCancelledExecution();
            if (request is not null)
            {
                command.Connection!.ExecutingRequest = null;
                command.Connection.EndSessionRequest(request);
            }
            _ = Interlocked.Decrement(ref this.statementsInFlight);
            if (command.Connection is { } finished)
            {
                finished.Session.RequestEndUtc = DateTime.UtcNow;
                finished.EndCommand();
            }
            // An error that ends the session closes the connection once the
            // command has delivered it.
            if (command.Connection is { SessionEnding: true } ended)
            {
                ended.SessionEnding = false;
                ended.Close();
            }
        }
    }

    private int statementsInFlight;

    /// <summary>
    /// Whether a DML statement of <paramref name="batch"/> sends its
    /// <c>OUTPUT</c> rows as its client reads them (see <see cref="ResultStream"/>):
    /// one whose outcomes reach a consumer reading that way as they are
    /// produced, as <see cref="StreamsRows"/> judges a <c>SELECT</c>'s.
    /// </summary>
    private static bool StreamsWrittenRows(BatchContext batch) =>
        batch is { StreamsResultRows: true, DiscardsResultRows: false }
        && batch.StreamingFrames == batch.FramedStatementDepth - 1
        && !batch.IsSkipping
        && batch.BindErrors is null
        && !batch.CreateTimeBinding
        && batch.TriggerFrame is null
        && batch.Connection.InsertExecTarget is null;

    /// <summary>
    /// Whether a DML statement of <paramref name="batch"/> writes its rows as
    /// its client <c>OUTPUT</c> sends them, as real's pipeline does (probed
    /// 2026-10-09 against SQL Server 2025: an <c>UPDATE … OUTPUT</c> of 2,000
    /// rows of 2,010 bytes a reader is two rows into holds the X of 20, a
    /// <c>NOLOCK</c> reader counts 20 changed, another session's write to a
    /// row ahead goes in and is read, and a row's error goes out after the
    /// rows before it): one with a client clause whose rows reach a consumer
    /// reading them as they are produced (<see cref="StreamsWrittenRows"/>).
    /// Its executor returns them unwritten, marked
    /// <see cref="SimulatedSqlResultSet.WritesAsItSends"/>, and
    /// <see cref="RunMutation"/> sends them.
    /// </summary>
    private static bool WritesAsItSends(BatchContext batch, OutputProjection? output, HeapTable table) =>
        output is { HasTarget: false }
        && table.DependentIndexedViews.IsEmpty
        && !output.LogsUnderIndexedView(batch)
        && !batch.CurrentStatement.RunsNestedWrite
        && StreamsWrittenRows(batch)
        && batch.CurrentStatement.RemoteWrite is null;

    /// <summary>Takes the error that cut a DML statement's written rows short (<see cref="StatementContext.CutShortWrite"/>), once.</summary>
    private static SimulatedSqlException? TakeCutShortWrite(BatchContext batch)
    {
        var cutShort = batch.CurrentStatement.CutShortWrite;
        batch.CurrentStatement.CutShortWrite = null;
        return cutShort;
    }

    /// <summary>
    /// Runs one stretch of <paramref name="connection"/>'s execution — up to
    /// its next outcome — counted in
    /// <see cref="SessionToken.ExecutingStretches"/>, and in a
    /// transaction other sessions share, as its running member (see
    /// <see cref="SimulatedDbTransaction.EnterExecution"/>).
    /// </summary>
    private static bool MoveNextAsMember(SimulatedDbConnection? connection, IEnumerator<SimulatedStatementOutcome> outcomes)
    {
        if (connection is null)
            return outcomes.MoveNext();
        connection.JoinBackgroundProduction();
        _ = Interlocked.Increment(ref connection.Session.ExecutingStretches);
        var shared = connection.CurrentTransaction?.WhenShared;
        SimulatedDbConnection? previous = null;
        try
        {
            connection.PublishDateTextSettings();
            previous = shared?.EnterExecution(connection);
            return outcomes.MoveNext();
        }
        finally
        {
            _ = Interlocked.Decrement(ref connection.Session.ExecutingStretches);
            // A session sp_bindsession bound during the stretch leaves it too.
            (shared ?? connection.CurrentTransaction?.WhenShared)?.LeaveExecution(connection, previous);
        }
    }

    /// <summary>
    /// Rolls back a transaction a MARS batch began by SQL text and left open —
    /// in process, a batch that ended while another reader was outstanding —
    /// answering Msg 3997 after a SQL batch; an RPC's — <c>sp_executesql</c>
    /// or a procedure call — goes silently, its Msg 266 having already said
    /// so (probed 2026-09-30 against SQL Server 2025). A transaction begun
    /// before the batch, through the API or by an earlier batch, is not the
    /// batch's to end, and nor is one a cancel left.
    /// </summary>
    private static SimulatedErrorOutcome? EndBatchScopedTransaction(SimulatedDbCommand command, SimulatedDbConnection connection)
    {
        if (connection.CurrentTransaction is not { } open
            || open.TransactionId <= connection.TransactionIdAtExecutionStart
            || connection.ExecutionCancellationRequested)
        {
            return null;
        }
        open.EndRollback();
        if (command.CommandType == CommandType.StoredProcedure || command.ScopeTempTablesToBatch)
            return null;
        var stillActive = SimulatedSqlException.MarsBatchTransactionStillActive();
        stillActive.ResolveDiagnostics(1, 0, "");
        connection.LastErrorNumber = stillActive.Number;
        return new SimulatedErrorOutcome(stillActive);
    }

    /// <summary>
    /// How many command executions are currently in flight across every
    /// session of this simulation. Read by the parallel grouped accumulation
    /// (<c>Selection.Execution.AggregateParallel.cs</c>) to size — or refuse —
    /// its fan-out: intra-query parallelism is the right trade for an engine
    /// with idle cores and the wrong one for a saturated engine, where the
    /// workers only take cores the other sessions were using. Measured both
    /// ways on the concurrent workload drivers.
    /// </summary>
    internal int StatementsInFlight => Volatile.Read(ref this.statementsInFlight);

    private IEnumerable<SimulatedStatementOutcome> CreateResultSetsForCommandCore(SimulatedDbCommand command, bool continueOnError)
    {
        // Fresh cancellation scope per top-level execution, so a Cancel() /
        // attention that fired against a previous command on this connection
        // doesn't bleed into this one. Child batches (proc / UDF / dynamic-SQL
        // bodies) don't re-enter here — they share this scope through the
        // connection, so an attention aborts them too.
        // CommandTimeout is seconds, 0 meaning infinite (the SqlClient
        // convention). The deadline is enforced at the engine's safe points,
        // so a batch aborts between statements / loop iterations / during a
        // WAITFOR, and inside a statement at each row a join level reads from
        // its left (Selection.ThrowIfExecutionCancelled).
        command.ExecutionScope = command.Connection?.BeginExecutionScope(
            command.TimeoutLeft, command.Request);
        if (command.Connection is { } requestConnection)
        {
            requestConnection.NestedTriggersThisRequest = this.NestedTriggersEnabled;
            requestConnection.TwoDigitYearCutoffThisRequest = this.TwoDigitYearCutoffInUse;
            // A plan replayed runs outside the statements that publish them.
            requestConnection.PublishDateTextSettings();
        }

        // CommandType.StoredProcedure: CommandText is the procedure name and
        // Parameters maps by name to the proc's declared parameters. Bypass
        // the SQL-text parser and route directly to InvokeProcedure with the
        // parameter collection translated into ProcArguments. The procedure-
        // call entrypoint that hand-rolled SqlClient code uses.
        if (command.CommandType == CommandType.StoredProcedure)
        {
            foreach (var outcome in InvokeFromCommandTypeStoredProcedure(command, continueOnError))
                yield return outcome;
            yield break;
        }

        // A declared parameter without a value is the batch's whole response,
        // raised before anything compiles.
        if ((command.ParameterDeclaration is { } declaration ? DeclareParameters(command, declaration) : UnsuppliedParameter(command)) is { } unsupplied)
        {
            if (command.Connection is { } unsuppliedConnection)
                unsuppliedConnection.LastErrorNumber = unsupplied.Number;
            yield return new SimulatedErrorOutcome(unsupplied);
            yield break;
        }

        // Plan-cache fast path: a single-SELECT batch parsed once under the
        // current schema version replays without tokenizing or re-parsing.
        // Eligibility is gated by TryBuildPlanCacheKey (non-empty text, live
        // connection) and the entry's recorded schema version must match the
        // current one — a stale entry falls through to the standard dispatch
        // and overwrites itself on the way out (RunSelectStatement does the
        // inline promotion).
        var cacheKey = TryBuildPlanCacheKey(command);
        var schemaVersionAtStart = Volatile.Read(ref this.SchemaVersion);
        if (cacheKey is { } key
            && this.planCache.TryGetValue(key, out var entry)
            && entry.SchemaVersionAtParse == schemaVersionAtStart
            // The replay runs its statements outside the lifecycle the
            // statement events fire from.
            && !ExtendedEvents.XeStatementEvents.AnyTaken(this))
        {
            _ = Interlocked.Increment(ref this.PlanCacheHits);
            var stale = new System.Runtime.CompilerServices.StrongBox<bool>();
            foreach (var outcome in ReplayCachedSelections(command, entry, stale))
                yield return outcome;
            if (!stale.Value)
                yield break;
        }
        if (cacheKey is not null)
            _ = Interlocked.Increment(ref this.PlanCacheMisses);

        var batch = new BatchContext(command)
        {
            ContinueOnError = continueOnError,
            ForceTempTableScope = command.ScopeTempTablesToBatch || command.Parameters.Count > 0,
            FollowsParameters = command.Parameters.Count > 0,
            ApiServerCursor = command.ApiServerCursor,
            YieldsBetweenStatements = command.YieldsBetweenStatements,
            CachedPlanOrigin = CachedPlanOrigin.ClientBatch,
            CachedPlanDatabase = command.Connection?.CurrentDatabase,
            ShowplanStatements = command.Connection?.Showplan is null or ShowplanMode.None ? null : [],
        };
        // Stash the prepared cache-key components on the batch so the SELECT
        // arm can promote inline (the iterator's post-foreach code is
        // unreachable when the consumer disposes the reader without draining
        // — the common path for a one-result-set ExecuteReader call).
        if (cacheKey is { } prepared)
        {
            batch.PlanCacheCommandText = prepared.CommandText;
            batch.PlanCacheDatabaseName = prepared.DatabaseName;
            batch.PlanCacheParameterSignature = prepared.ParameterSignature;
            batch.PlanCacheSchemaVersion = schemaVersionAtStart;
            batch.PlanCacheKey = prepared;
            batch.StatementPlans = this.statementPlanSets.TryGetValue(prepared, out var statementPlans) ? statementPlans : null;
            // The batch resolves unqualified names through the default schema
            // its key was taken under, rather than reading the principal as it
            // parses.
            batch.SeedDefaultSchemaName(prepared.DefaultSchemaName);
        }

        // A command carrying parameters is an ad-hoc scope, not a plain batch:
        // SqlClient sends one as an sp_executesql RPC, and SQL Server reverts
        // the SET options it changed when that scope returns (probe-confirmed —
        // `SET NOCOUNT ON` in a parameterized command doesn't reach the next
        // command, while the same text with no parameters does). EF Core's
        // modification batches open with `SET NOCOUNT ON` and rely on it.
        var adHocScope = command.ScopeTempTablesToBatch || command.Parameters.Count > 0;
        var enteredNoCount = batch.Connection.NoCount;
        var enteredOptions = new SimulatedDbConnection.SessionOptionScope(batch.Connection);
        // What the text sets of these it sets as it parses.
        var enteredQuotedIdentifiers = batch.Connection.QuotedIdentifiers;
        var enteredParseOnly = batch.Connection.ParseOnly;
        var enteredTranCount = batch.Connection.OpenTranCount;
        IdentityScope? identityScope = adHocScope ? IdentityScope.Enter(batch.Connection) : null;
        var enteredCallerLevels = batch.Connection.ExecutesqlCallerLevels;
        batch.Connection.ExecutesqlCallerLevels = adHocScope ? 2 : 0;
        try
        {
            // Under SET PARSEONLY ON the batch is checked for syntax alone and
            // nothing runs.
            if (ScanParseTimeOptions(command, batch))
            {
                if (this.CompileBatch(CompileContextFor(batch, command), key: null, out _) is { Class: 15 } syntaxError)
                {
                    batch.Connection.LastErrorNumber = syntaxError.Number;
                    yield return new SimulatedErrorOutcome(syntaxError);
                }
                yield break;
            }

            // Nothing runs when the batch doesn't compile; the error is the
            // batch's whole response, raised at ExecuteReader like real's.
            // A text compiled before under this schema skips the walk, and so
            // its context.
            if (this.EncryptVariables(batch, command) is { } plain)
            {
                var refusal = SimulatedSqlException.IncorrectEncryptionMetadata(plain).PinLine(0);
                batch.Connection.LastErrorNumber = refusal.Number;
                yield return new SimulatedErrorOutcome(refusal);
                yield break;
            }
            StatementClock? compileClock = batch.Connection.StatisticsTime ? StatementClock.Start(batch.Connection) : null;
            BatchContext? compileContext = null;
            List<SimulatedSqlException>? inliningFailures = null;
            if (!this.CompiledBefore(cacheKey, Volatile.Read(ref this.SchemaVersion)))
            {
                compileContext = CompileContextFor(batch, command);
                var compileError = this.CompileBatch(compileContext, cacheKey, out inliningFailures);
                ExtendedEvents.XeEvents.BatchWalked(batch.Connection);
                if (compileError is not null)
                {
                    if (compileError.EndsCompileSilently)
                    {
                        if (EndedSilently(batch.Connection) is { } underXactAbort)
                            yield return underXactAbort;
                        yield break;
                    }
                    ApplyXactAbortPromotion(batch.Connection, compileError);
                    batch.Connection.LastErrorNumber = compileError.Number;
                    // What FIPS_FLAGGER flagged as the walk read goes out first.
                    foreach (var message in DrainPendingMessages(batch.Connection))
                        yield return message;
                    yield return new SimulatedErrorOutcome(compileError);
                    ReturnUncompiled(batch, compileError);
                    yield break;
                }
                batch.StatementsCompiledOnRun = compileContext.StatementsCompiledOnRun;
                batch.JoinOrderWarnedStatements = compileContext.JoinOrderWarnedStatements;
            }
            foreach (var failure in CompileFailuresSent(batch, inliningFailures))
                yield return failure;
            if (compileClock is not null)
                yield return new SimulatedInfoOutcome(CompileTime(batch, compileClock, compileContext?.LastTopLevelStatementLine ?? 0, BatchCreatedModuleName(command) ?? batch.ErrorProcedureName));

            var context = batch.Parser;
            context.MoveNextOptional();
            SimulatedSqlException? endedBy = null;
            var endedSilently = false;
            var raised = false;
            using (var statements = DispatchStatementsUntil(batch, endKeyword: null).GetEnumerator())
            {
                while (true)
                {
                    // A module body binding as its CREATE runs ends the batch
                    // silently as the batch's own compile does, real binding
                    // the body with the batch.
                    try
                    {
                        if (!statements.MoveNext())
                            break;
                    }
                    catch (SimulatedSqlException silent) when (silent.EndsCompileSilently)
                    {
                        endedSilently = true;
                        break;
                    }
                    if (statements.Current is SimulatedErrorOutcome { Exception: var ended } && EndsBatch(ended))
                        endedBy = ended;
                    raised |= statements.Current is SimulatedErrorOutcome;
                    yield return statements.Current;
                }
            }
            if (endedSilently)
            {
                if (EndedSilently(batch.Connection) is { } underXactAbort)
                    yield return underXactAbort;
                yield break;
            }
            // A batch walked under SHOWPLAN answers its plans, unless compiling
            // it raised.
            if (batch.ShowplanStatements is { Count: > 0 } planned && !raised)
            {
                foreach (var plan in this.ShowplanResults(batch, planned))
                    yield return plan;
            }
            // A transaction an XACT_ABORT-caught error doomed can survive to
            // here: the CATCH ran, the batch carried on, and nothing rolled it
            // back. Real ends such a batch by rolling back and reporting
            // Msg 3998 after the batch's own results (probe-confirmed).
            foreach (var message in DrainPendingMessages(batch.Connection))
                yield return message;
            // An sp_executesql scope, like a procedure's, that ends with
            // @@TRANCOUNT other than it began with answers Msg 266 after its
            // results (probed 2026-09-30 against SQL Server 2025); a plain
            // batch is judged by nothing, a batch an error aborted (Msg 3609
            // from a trigger's rollback) says no more, and
            // IMPLICIT_TRANSACTIONS exempts, as does a transaction another
            // request ended, which the scope reports with Msg 3998 instead.
            if (adHocScope
                && endedBy is null
                && !batch.Connection.ImplicitTransactions
                && batch.Connection.ExecutingRequest is not { TransactionEndedUnder: true }
                && !batch.Connection.ExecutionCancellationRequested
                && batch.Connection.OpenTranCount is var exitTranCount
                && exitTranCount != enteredTranCount)
            {
                var mismatch = SimulatedSqlException.TransactionCountMismatch(enteredTranCount, exitTranCount, "");
                batch.Connection.LastErrorNumber = mismatch.Number;
                yield return new SimulatedErrorOutcome(mismatch);
            }
            if (batch.Connection.CurrentTransaction is { Doomed: true } doomed)
            {
                doomed.EndRollback();
                var endOfBatch = SimulatedSqlException.UncommittableTransactionAtEndOfBatch();
                endOfBatch.ResolveDiagnostics(1, batch.LineOffset, batch.ErrorProcedureName);
                batch.Connection.LastErrorNumber = endOfBatch.Number;
                yield return new SimulatedErrorOutcome(endOfBatch);
            }
            WriteBackOutputParameters(batch, endedBy);
        }
        finally
        {
            EndCachedPlanBatch(batch);
            if (adHocScope)
            {
                batch.Connection.NoCount = enteredNoCount;
                enteredOptions.Restore(batch.Connection);
                batch.Connection.QuotedIdentifiers = enteredQuotedIdentifiers;
                batch.Connection.ParseOnly = enteredParseOnly;
            }
            batch.Connection.ExecutesqlCallerLevels = enteredCallerLevels;
            identityScope?.Exit(IdentityScopeKind.Procedure);
            // Whatever a consumer that stopped early left unread goes with it.
            batch.Connection.PendingMessages.Clear();
            // An RPC ad-hoc statement (sp_executesql / sp_execute / sp_prepexec)
            // runs in a nested scope, so temp tables it created are dropped when
            // it finishes — the tedious `execSql` re-run-without-Msg-2714 case.
            batch.DropScopedTempTables();
            // LOCAL cursors + cursor variables are frame-scoped: implicitly
            // deallocated when the batch ends (GLOBAL cursors persist on the
            // connection). Releases any SCROLL_LOCKS locks the deallocated
            // cursors held.
            TeardownFrameCursors(batch);
        }
    }

    /// <summary>
    /// Settles the two options a top-level batch applies while it parses, and
    /// so for the whole batch whatever the order its statements run in: the
    /// last <c>SET PARSEONLY</c> the batch holds decides whether any of it
    /// runs — statements ahead of it included — and becomes the session's,
    /// and the last <c>SET QUOTED_IDENTIFIER</c> (or <c>ANSI_DEFAULTS</c>) is
    /// what the batch's <c>@@OPTIONS</c> reads, statements ahead of it included
    /// (probed 2026-09-28 against SQL Server 2025). A batch creating a module
    /// holds no batch-level SET — its body's are the module's. The scan runs
    /// only for a batch whose text names one of the options.
    /// </summary>
    /// <returns>Whether <c>SET PARSEONLY</c> leaves the batch unrun.</returns>
    private static bool ScanParseTimeOptions(SimulatedDbCommand command, BatchContext batch)
    {
        var connection = command.Connection!;
        var text = command.SentText;
        if (!text.Contains("PARSEONLY", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("QUOTED_IDENTIFIER", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("ANSI_DEFAULTS", StringComparison.OrdinalIgnoreCase))
        {
            return connection.ParseOnly;
        }

        // A bare context: the batch's own seeds its parameters, table-valued
        // ones included, which a scan mustn't consume.
        var scan = new BatchContext(command, new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer)).Parser;
        List<string> names = [];
        var quotedIdentifiers = connection.QuotedIdentifiers;
        try
        {
            if (!scan.MoveNext() || scan.Token is ReservedKeyword { Keyword: Keyword.Create or Keyword.Alter })
                return connection.ParseOnly;
            do
            {
                if (scan.Token is not ReservedKeyword { Keyword: Keyword.Set })
                    continue;
                names.Clear();
                while (scan.MoveNext() && scan.Token is UnquotedString { Value: var name })
                {
                    names.Add(name);
                    if (!scan.MoveNext() || scan.Token is not Operator { Character: ',' })
                        break;
                }
                if (scan.Token is not ReservedKeyword { Keyword: Keyword.On or Keyword.Off } value)
                    continue;
                foreach (var name in names)
                {
                    if (name.Equals("PARSEONLY", StringComparison.OrdinalIgnoreCase))
                        connection.ParseOnly = value.Keyword == Keyword.On;
                    else if (IsQuotedIdentifierOption(name))
                        quotedIdentifiers = value.Keyword == Keyword.On;
                }
            }
            while (scan.MoveNext());
        }
        catch (SimulatedSqlException)
        {
            // A text that doesn't tokenize reports that from the compile.
        }
        batch.QuotedIdentifiersAfterParse = quotedIdentifiers;
        return connection.ParseOnly;
    }

    /// <summary>
    /// Parses a SELECT statement's query for the client, as a browse statement
    /// under <c>SET NO_BROWSETABLE ON</c>. What ends the statement can change
    /// what it projects, and so has it read again from <paramref name="start"/>:
    /// a <c>FOR BROWSE</c> makes it a browse statement whatever the option
    /// (probed 2026-09-26 against SQL Server 2025), and <c>FOR XML</c> and
    /// <c>FOR JSON</c> serialize the columns written, without browse mode's
    /// hidden ones (probed 2026-12-28).
    /// </summary>
    private static Selection ParseClientQuery(ParserContext context, ParserContext.Checkpoint start)
    {
        var browses = context.Connection.NoBrowseTable;
        context.ForBrowseSeen = false;
        Selection selection;
        try
        {
            selection = ParseSelectStatement(context, browses);
        }
        catch (SimulatedSqlException explicitMode) when (browses && explicitMode.Number == 6802)
        {
            // FOR XML EXPLICIT reads the columns' names, which the hidden ones
            // don't have.
            context.RestoreCheckpoint(start);
            return ParseSelectStatement(context, browse: false);
        }
        if (context.ForBrowseSeen && selection.Browse is null)
        {
            context.RestoreCheckpoint(start);
            context.ForBrowseSeen = true;
            return ParseSelectStatement(context, browse: true);
        }
        if (!browses)
            return selection;
        if (selection.CountsForClauseSourceRows || selection.IsForXmlTyped)
        {
            context.RestoreCheckpoint(start);
            selection = ParseSelectStatement(context, browse: false);
            if (selection.IsForXmlTyped)
                selection.Browse = Selection.TablelessBrowseInfo(1);
        }
        else if (selection.IsSetOperationResult)
        {
            selection.Browse = Selection.TablelessBrowseInfo(selection.Schema.Length);
        }
        return selection;
    }

    // Parses a SELECT statement's query, as a browse statement when asked.
    private static Selection ParseSelectStatement(ParserContext context, bool browse)
    {
        using var browseStatement = ParserScope.Enter(ref context.BrowseStatement, browse);
        using var blocked = ParserScope.Enter(ref context.SimpleParameterizationBlocked, false);
        using var separatorRefusal = ParserScope.Enter(ref context.ParameterizedSeparatorRefusal, null);
        var subqueriesBefore = context.SubqueriesParsed;
        var selection = Selection.Parse(context, QueryScope.Statement);
        // Simple parameterization turns a literal a STRING_AGG separator casts
        // into a parameter, which is no longer the literal the separator has
        // to be: real's Msg 8733 for a statement it parameterizes, which is an
        // ad hoc one, never a module's.
        if (context.ParameterizedSeparatorRefusal is { } refusal
            && selection.SimplyParameterizable && !context.SimpleParameterizationBlocked && context.SubqueriesParsed == subqueriesBefore
            && RunsAdHoc(context.Batch))
        {
            throw refusal;
        }
        return selection.AsStatementResult();
    }

    /// <summary>
    /// Whether <paramref name="batch"/> is an ad hoc batch — a client's or
    /// dynamic SQL's — rather than a module body, whose statements real never
    /// parameterizes.
    /// </summary>
    private static bool RunsAdHoc(BatchContext batch) =>
        string.IsNullOrEmpty(batch.ErrorProcedureName) && batch.UdfFrame is null && batch.TriggerFrame is null && !batch.CalledFunctionBody
        && batch.ProcFrame is not { IsDynamicSql: false };

    /// <summary>
    /// Procedure-call entrypoint for <see cref="CommandType.StoredProcedure"/>:
    /// resolves <see cref="DbCommand.CommandText"/> as a procedure name,
    /// binds each <see cref="DbCommand.Parameters"/> entry to a declared
    /// parameter by name (or by direction for
    /// <see cref="ParameterDirection.ReturnValue"/>), and invokes
    /// the procedure. Output / InputOutput parameter values write back to
    /// <c>DbParameter.Value</c> at exit (mirroring SqlClient); the ReturnValue
    /// parameter captures the procedure's <c>RETURN</c> code (default 0).
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeFromCommandTypeStoredProcedure(SimulatedDbCommand command, bool continueOnError)
    {
        // Build a transient outer batch to host the call. This batch's
        // variable dict isn't used for parameter binding (procs read from
        // their child batch's own variable dict, seeded from boundValues);
        // but it's the home for the temporary writeback slots. The body runs
        // on past a statement-terminating error as one a batch's EXEC calls
        // does (probed 2026-09-28 against SQL Server 2025 over RPC).
        var batch = new BatchContext(command) { ContinueOnError = continueOnError, InRpcProcedure = true };
        // The Sch-S its name took holds the procedure for the call, and those
        // of its tables' types them, and this batch, which no dispatch loop
        // ends, gives them back as the call ends or is refused.
        try
        {
            foreach (var outcome in InvokeFromCommandTypeStoredProcedure(command, batch))
                yield return outcome;
        }
        finally
        {
            batch.ReleaseStatementSchemaLocks();
        }
    }

    private IEnumerable<SimulatedStatementOutcome> InvokeFromCommandTypeStoredProcedure(SimulatedDbCommand command, BatchContext batch)
    {
        var context = batch.Parser;
        context.MoveNextOptional();
        if (context.Token is not Name)
            throw SimulatedSqlException.CouldNotFindStoredProcedure(command.SentText);
        var procName = BatchContext.ParseObjectName(context);

        // System procedures (xp_msver, sp_getapplock, …) aren't in the user
        // procedure namespace TryResolveProcedure searches — their dispatch
        // lives in ParseExec's system-proc switch, which consumes arguments by
        // parsing EXEC text. DacFx invokes xp_msver by name over TDS RPC, so
        // route a name-form system-proc call through a synthesized top-level
        // EXEC whose arguments are the RPC parameters literalized positionally.
        // Positional (not named) synthesis is required because RPC callers may
        // repeat a parameter name — DacFx passes five @optname parameters to
        // xp_msver — which named-argument synthesis would reject as duplicates.
        if (ResolveSystemProcedureName(batch.CurrentDatabase.Collation, procName.Leaf) is { } systemProcName)
        {
            foreach (var outcome in InvokeSystemProcedureFromRpc(batch.Connection, systemProcName, procName, command.Parameters))
                yield return outcome;
            yield break;
        }

        // Synonym targets expand to their base name here for the same reason
        // the EXEC-statement path does — see ParseExec, including carrying the
        // synonym through as the EXECUTE check's securable.
        var rpcSynonym = batch.TryResolveSynonym(procName, out var resolvedSynonym) ? resolvedSynonym : null;
        var writtenName = procName.ToString();
        procName = batch.ExpandSynonym(procName);
        if (!batch.TryResolveProcedure(procName, out var procedure))
        {
            // Called by RPC, the miss is attributed to the name at line 1
            // (probed 2026-09-28 against SQL Server 2025).
            var missing = SimulatedSqlException.CouldNotFindStoredProcedure(procName.ToString());
            missing.PreserveDiagnostics(1, procName.ToString());
            throw missing;
        }

        // Translate each non-ReturnValue parameter into a ProcArgument. The
        // ReturnValue-direction parameter (at most one) gets pulled out and
        // its writeback happens after the call completes.
        var arguments = new List<ProcArgument>();
        var returnValueWriteback = (SimulatedDbParameter?)null;
        for (var argumentIndex = 0; argumentIndex < command.Parameters.Count; argumentIndex++)
        {
            var parameter = command.Parameters[argumentIndex];
            if (parameter.Direction is ParameterDirection.ReturnValue)
            {
                returnValueWriteback = parameter;
                continue;
            }

            var pname = parameter.ParameterName.StartsWith('@') ? parameter.ParameterName[1..] : parameter.ParameterName;

            // Native DB-Lib RPC (pymssql / FreeTDS and other DB-Library
            // clients) sends procedure arguments positionally with empty
            // names; an empty name binds by position (null ProcArgument name),
            // a supplied name binds by name — the same positional/named split
            // EXEC's arguments take. The output-slot dictionary key falls back
            // to the ordinal when the name is empty so writeback stays unique.
            var argumentName = pname.Length == 0 ? null : pname;

            if (TableValuedParameterBinding.CarriesTable(parameter))
            {
                var declared = argumentName is null
                    ? arguments.Count < procedure.Parameters.Length ? procedure.Parameters[arguments.Count] : null
                    : Array.Find(procedure.Parameters, declared => batch.CurrentDatabase.Collation.Equals(declared.Name, argumentName));
                var table = TableValuedParameterBinding.ForProcedure(batch, parameter, procedure, declared);
                arguments.Add(new ProcArgument(argumentName, isDefault: false, value: SqlValue.Null(SqlType.Int32), outputSlot: null, tableValue: table));
                continue;
            }

            var bound = parameter.Bound ?? ParameterBinding.Bind(parameter, batch.CurrentDatabase);

            // For OUTPUT-direction parameters we need a live VariableSlot in
            // the outer batch so InvokeProcedure can write back through it.
            // The slot's DeclaredType drives the coercion on writeback.
            VariableSlot? outputSlot = null;
            if (parameter.Direction is ParameterDirection.Output or ParameterDirection.InputOutput)
            {
                outputSlot = new VariableSlot(bound.Type, bound.MaxLength, bound.Value, parameter);
                batch.Variables[OutputSlotKey(argumentIndex, pname)] = outputSlot;
            }
            // A C# null (not DBNull) input is a parameter SqlClient sends with
            // its default flag and no value, which binds as an omitted
            // argument: the procedure's declared default, or Msg 201.
            var omitted = parameter.Value is null && parameter.Direction is not ParameterDirection.Output;
            arguments.Add(new ProcArgument(argumentName, isDefault: omitted, bound.Value, outputSlot));
        }

        // ReturnValue slot: lives in the outer batch's Variables under an
        // internal name so the InvokeProcedure writeback path can target it.
        // The dot prefix means user @-variables can't collide.
        string? returnCodeVarName = null;
        if (returnValueWriteback is not null)
        {
            returnCodeVarName = ".rc";
            batch.Variables[returnCodeVarName] = new VariableSlot(SqlType.Int32, declaredMaxLength: null, SqlValue.FromInt32(0), returnValueWriteback);
        }

        var attributionName = rpcSynonym is null ? writtenName : $"{procedure.Schema.Name}.{procedure.Name}";
        foreach (var outcome in InvokeProcedure(batch, procedure, arguments, returnCodeVarName, attributionName, rpcSynonym, streams: batch.SendsAsStatementsEnd))
            yield return outcome;

        // Output param writeback: the per-argument OutputSlot.Value was
        // updated by InvokeProcedure. Copy back to each DbParameter.Value. The
        // slot key must match the binding side — position-derived for the
        // empty-named positional (DB-Lib) params, name-derived otherwise.
        for (var argumentIndex = 0; argumentIndex < command.Parameters.Count; argumentIndex++)
        {
            var parameter = command.Parameters[argumentIndex];
            if (parameter.Direction is ParameterDirection.Output or ParameterDirection.InputOutput)
            {
                var pname = parameter.ParameterName.StartsWith('@') ? parameter.ParameterName[1..] : parameter.ParameterName;
                if (batch.Variables.TryGetValue(OutputSlotKey(argumentIndex, pname), out var slot))
                {
                    var value = TextSizeCursor.Apply(slot.Value, slot.DeclaredType, batch.Connection.TextSize);
                    ParameterBinding.WriteBack(parameter, value);
                }
            }
        }

        // ReturnValue writeback: the .rc slot was written by InvokeProcedure.
        if (returnValueWriteback is not null && batch.Variables.TryGetValue(".rc", out var rcSlot))
        {
            command.ReturnCode = rcSlot.Value.AsInt32;
            ParameterBinding.WriteBack(returnValueWriteback, rcSlot.Value);
        }

        // Output-slot key: the declared name for a named argument, else an
        // ordinal-derived sentinel (positional DB-Lib params share the empty
        // name, so keying by name alone would collide). Leading-dot sentinels
        // can't collide with a real @-variable name.
        static string OutputSlotKey(int argumentIndex, string parameterName) =>
            parameterName.Length == 0 ? ".pos" + argumentIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) : parameterName;
    }

    /// <summary>
    /// Dispatches a name-form RPC call to a modeled system procedure by
    /// synthesizing an equivalent top-level <c>EXEC &lt;name&gt; &lt;args&gt;</c>
    /// batch, then running it through the standard statement dispatch so the
    /// call reuses <see cref="ParseExec"/>'s system-proc switch. The database
    /// part of the name the call used carries over, so the procedure runs in
    /// that database as an <c>EXEC</c> naming it does. Each
    /// non-<see cref="ParameterDirection.ReturnValue"/> parameter is passed
    /// by its name when it has one and the procedure isn't an extended one
    /// (as SqlClient's <c>DeriveParameters</c> names <c>@procedure_name</c>
    /// and <c>@procedure_schema</c> alone), positionally otherwise, as a
    /// variable of the batch, which the call writes an output one back
    /// through, as it does the return value. An input without a value is one
    /// SqlClient leaves to its default. Result sets stream back through the
    /// yielded outcomes.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeSystemProcedureFromRpc(
        SimulatedDbConnection connection,
        string canonicalName,
        MultiPartName calledName,
        SimulatedDbParameterCollection parameters)
    {
        var sql = new System.Text.StringBuilder("EXEC ");
        var slots = new List<(string Name, SimulatedDbParameter Parameter, VariableSlot Slot)>();
        foreach (SimulatedDbParameter parameter in parameters)
        {
            if (parameter.Direction is ParameterDirection.ReturnValue)
            {
                slots.Add(("__rpc_rc", parameter, new VariableSlot(SqlType.Int32, declaredMaxLength: null, SqlValue.FromInt32(0), parameter)));
                _ = sql.Append("@__rpc_rc = ");
                break;
            }
        }
        if (calledName.Count >= 3)
        {
            var schema = calledName[calledName.Count - 2];
            _ = sql.Append(QuoteName(calledName[calledName.Count - 3])).Append('.').Append(schema.Length == 0 ? "" : QuoteName(schema)).Append('.');
        }
        _ = sql.Append(canonicalName);
        var first = true;
        var bindsByName = !BuiltInResources.IsExtendedProcedure(canonicalName);
        foreach (SimulatedDbParameter parameter in parameters)
        {
            if (parameter.Direction is ParameterDirection.ReturnValue)
                continue;
            var parameterName = bindsByName ? parameter.ParameterName : "";
            var isOutput = parameter.Direction is ParameterDirection.Output or ParameterDirection.InputOutput;
            if (parameter.Value is null && !isOutput && parameterName.Length != 0)
                continue;
            _ = sql.Append(first ? " " : ", ");
            first = false;
            if (parameterName.Length != 0)
                _ = sql.Append(parameterName[0] == '@' ? "" : "@").Append(parameterName).Append(" = ");
            var bound = parameter.Bound ?? ParameterBinding.Bind(parameter, connection.CurrentDatabase);
            var name = "__rpc_" + slots.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            slots.Add((name, parameter, new VariableSlot(bound.Type, bound.MaxLength, bound.Value, parameter)));
            _ = sql.Append('@').Append(name).Append(isOutput ? " OUTPUT" : "");
        }

        using var childCommand = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // synthesized from a modeled system-proc name + literalized parameters, not free-form input
        childCommand.CommandText = sql.ToString();
#pragma warning restore CA2100
        var childBatch = new BatchContext(childCommand) { StandsForRpc = true };
        foreach (var (name, _, slot) in slots)
            childBatch.Variables[name] = slot;
        var parser = childBatch.Parser;
        parser.MoveNextOptional();
        // The RPC is the procedure's scope, so the scope markers the
        // synthesized EXEC puts around it drop out.
        var depth = 0;
        foreach (var outcome in DispatchStatementsUntil(childBatch, endKeyword: null))
        {
            if (outcome is SimulatedProcScopeBoundary boundary)
            {
                depth += boundary.IsEnter ? 1 : -1;
                if (depth == (boundary.IsEnter ? 1 : 0))
                    continue;
            }
            yield return outcome;
        }

        // The procedure wrote its outputs and return code through the
        // variables, which go back to the parameters the call bound.
        foreach (var (_, parameter, slot) in slots)
        {
            if (parameter.Direction != ParameterDirection.Input)
                ParameterBinding.WriteBack(parameter, slot.Value);
        }
    }

    internal static string QuoteName(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    /// <summary>
    /// Whether the <c>UPDATE</c> under the cursor opens <c>UPDATE STATISTICS</c>;
    /// on true the cursor has moved onto <c>STATISTICS</c>, otherwise it stays.
    /// </summary>
    private static bool IsUpdateStatistics(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        if (context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Statistics })
            return true;
        context.RestoreCheckpoint(checkpoint);
        return false;
    }

    /// <summary>
    /// Whether the <c>UPDATE</c> under the cursor opens <c>UPDATE STATISTICS</c>,
    /// leaving the cursor where it was either way.
    /// </summary>
    private static bool OpensUpdateStatistics(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        var opens = context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Statistics };
        context.RestoreCheckpoint(checkpoint);
        return opens;
    }

    /// <summary>
    /// Drives the per-statement dispatch loop until either end-of-batch
    /// (when <paramref name="endKeyword"/> is null — top-level call from
    /// <see cref="CreateResultSetsForCommand"/>) or the matching keyword
    /// (when <paramref name="endKeyword"/> is <c>END</c> — block-scoped
    /// call from <see cref="ParseBeginBlock"/>). Handles statement-separator
    /// (<c>;</c>) draining and the rule that a CTE or a THROW must follow a
    /// <c>;</c> rather than another statement, a label aside
    /// (<c>afterUnterminatedStatement</c>); the body of each statement is
    /// dispatched by <see cref="DispatchOneStatement"/>.
    /// </summary>
    internal IEnumerable<SimulatedStatementOutcome> DispatchStatementsUntil(BatchContext batch, Keyword? endKeyword)
    {
        var context = batch.Parser;
        var afterUnterminatedStatement = false;
        // A bare object name is an implicit EXECUTE only as the literal first
        // statement of a batch (probe-confirmed against SQL Server 2025:
        // `sp_who` works, `SELECT 1; sp_who` and even a leading `;sp_who` raise
        // Msg 102). Only top-level batches (endKeyword is null) qualify — never
        // a BEGIN…END block's first statement; a leading `;` or any dispatched
        // statement clears it. A module body isn't a batch of its own: its
        // CREATE is the batch's first statement, so a bare name opening the
        // body is Msg 102 too (probed 2026-09-25 for a procedure and a
        // trigger, 2026-10-21 for a multi-statement function, whose body binds
        // at CREATE with its shape but no frame). A dynamic-SQL string is a batch of its own, so
        // `EXEC (N'sp_who')` and `sp_executesql N'sp_who'` qualify (probed
        // 2026-09-25).
        var atBatchStart = endKeyword is null && batch.ProcFrame is not { IsDynamicSql: false } && batch.TriggerFrame is null && batch.UdfFrame is null && batch.FunctionBodyShape is null or { ContextConnection: true };
        // BEGIN...END block dispatch (endKeyword=End) bumps BlockDepth so the
        // must-be-first-statement check on CREATE/ALTER
        // PROCEDURE / FUNCTION / VIEW / TRIGGER / SCHEMA rejects them inside
        // the block. Top-level (endKeyword=null) doesn't bump — that's the
        // case where the first statement may legitimately be CREATE PROC.
        var nestedBlock = endKeyword is not null;
        if (nestedBlock)
        {
            batch.BlockDepth++;
            batch.DispatchLoopDepth++;
        }
        else
        {
            ScanBatchLabels(batch);
            // A declaration's type binds as the batch compiles, before any
            // EXECUTE AS in it has run; a module body binds its types through
            // the module's schema instead.
            if (batch.ModuleSchema is null)
                batch.CompiledDefaultSchemaName ??= batch.DefaultSchemaName;
        }

        try
        {
            // A GOTO that is the batch's last statement still jumps.
            while (context.Token is not null || batch.PendingGotoLabel is not null)
            {
                // A GOTO is serviced by the innermost dispatch loop the label
                // is inside — the one whose BEGIN…END nesting it shares or
                // sits below. Every loop deeper than that unwinds first, the
                // way they unwind for RETURN, so a jump out of a block or a
                // loop body works and a jump to a label in the same body
                // doesn't leave the body.
                if (batch.PendingGotoLabel is { } gotoTarget)
                {
                    var label = batch.Labels[gotoTarget];
                    if (nestedBlock && label.BlockDepth < batch.DispatchLoopDepth)
                        yield break;
                    context.RestoreCheckpoint(label.Checkpoint);
                    // Jumping *into* blocks means their opening BEGIN never
                    // ran; their closing ENDs still have to be stepped over.
                    batch.PendingBlockEnds = label.BlockDepth - batch.DispatchLoopDepth;
                    batch.PendingGotoLabel = null;
                    continue;
                }

                if (batch.PendingBlockEnds > 0 && context.Token is ReservedKeyword { Keyword: Keyword.End })
                {
                    batch.PendingBlockEnds--;
                    context.MoveNextOptional();
                    continue;
                }

                // Early-exit on RETURN: stop dispatching once the batch has been
                // signaled to exit. Any remaining statements (including the END
                // terminator of an enclosing block) are abandoned — the caller
                // handles cursor state. Checked here at the top of every iteration
                // so RETURN inside a block exits the block dispatcher promptly
                // (the block's "expect END" check has a matching short-circuit).
                if (batch.ReturnSignaled)
                    yield break;

                // A batch-aborting name-resolution error (Msg 208 and kin)
                // emitted under continueOnError stops the whole batch — real
                // SQL Server does not run the statements after it. Breaking
                // here rather than resuming at the next token is what kills the
                // abandoned-mid-parse Msg 319 / 102 cascade.
                if (batch.BatchAborted)
                    yield break;

                // Client attention (TDS cancel / CommandTimeout) or an
                // in-process Cancel() aborts the batch at the statement
                // boundary: remaining statements are abandoned. Real SQL
                // Server aborts a cancelled batch at the next safe point;
                // between statements is one. The transaction is left intact
                // here (XACT_ABORT ON rollback is applied by the caller once
                // the batch has unwound).
                if (batch.CancelledAtStatementBoundary())
                    yield break;

                if (endKeyword is Keyword end && context.Token is ReservedKeyword rk && rk.Keyword == end && !IsBrokerBeginOrEnd(context))
                    yield break;

                if (context.Token is Operator { Character: ';' })
                {
                    afterUnterminatedStatement = false;
                    atBatchStart = false;
                    context.MoveNextOptional();
                    continue;
                }

                if (context.Token is not { } statementToken)
                    yield break;
                var statementStartIndex = statementToken.StartIndex;
                if (!nestedBlock && batch.Connection.StatisticsTime)
                    batch.LastTopLevelStatementLine = IsBeginTry(context) ? -1 : context.LineOf(statementToken);
                if (!nestedBlock && batch.YieldsBetweenStatements && batch.HasDispatchedStatement && !batch.IsSkipping)
                {
                    yield return new SimulatedStatementBoundary();
                    // The request may have been cancelled while it waited on
                    // its client there.
                    if (batch.CancelledAtStatementBoundary())
                        yield break;
                }
                // A label leaves the rule as it found it (probed 2026-10-21
                // against SQL Server 2025: `l: WITH …` and `PRINT 1 l: THROW …`
                // both run).
                var labelStatement = IsLabelDeclaration(context);
                foreach (var outcome in DispatchOneStatement(batch, afterUnterminatedStatement, atBatchStart))
                    yield return outcome;
                afterUnterminatedStatement = !labelStatement;
                atBatchStart = false;
                batch.HasDispatchedStatement = true;
                if (!batch.CurrentStatement.DeclaresOnly)
                    batch.ShowplanRefusalLine = 0;
                if (!nestedBlock)
                    batch.TopLevelStatementsDispatched++;

                // Non-progress guard: a statement dispatch that consumed zero
                // tokens would re-dispatch the same position forever. Normal
                // parses always consume at least the leading token, but the
                // error-recovery scans stop at the next statement boundary —
                // and when the failing token itself IS a boundary keyword
                // (e.g. an orphaned ELSE after deferred-name recovery
                // abandoned its IF mid-parse), the scan advances nothing.
                // Discovered via SSMS's Query Store probe batch, where the
                // wire path's continue-on-error turned this into an infinite
                // error stream that exhausted host memory.
                if (context.Token is { } afterDispatch && afterDispatch.StartIndex == statementStartIndex)
                    context.MoveNextOptional();
            }
        }
        finally
        {
            if (nestedBlock)
            {
                batch.BlockDepth--;
                batch.DispatchLoopDepth--;
            }
        }
    }

    /// <summary>
    /// Dispatches a single statement at <see cref="ParserContext.Token"/>'s
    /// current position. Handles the optional CTE prefix (<c>WITH</c>),
    /// runs the per-statement frame setup (<see cref="StatementContext.UtcNow"/>),
    /// then routes by leading keyword to the matching parser. Yields zero
    /// or more outcomes (a SELECT produces a result set; an INSERT with
    /// <c>OUTPUT</c> produces one; DML without OUTPUT and DDL produce a
    /// <see cref="SimulatedNonQuery"/>; IF / BEGIN…END recursively yield
    /// their body's outcomes; SET / DECLARE / transaction statements yield
    /// nothing). When <see cref="BatchContext.IsSkipping"/> is true, every
    /// branch suppresses its outcome yield (the body's parser still ran
    /// for cursor-advance + name resolution, but no result reaches the
    /// client) and the <c>LastStatementRowCount</c> update is skipped.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> DispatchOneStatement(BatchContext batch, bool afterUnterminatedStatement, bool atBatchStart) =>
        batch.BindErrors is { } report
            ? DetachedFrom(batch, report, this.DispatchFramedStatement(batch, afterUnterminatedStatement, atBatchStart))
            : this.DispatchFramedStatement(batch, afterUnterminatedStatement, atBatchStart);

    /// <summary>
    /// Runs a statement nested in one being read for its whole bind error
    /// report — an <c>IF</c> or <c>WHILE</c> body — with the report set aside:
    /// the nested statement reports for itself.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> DetachedFrom(BatchContext batch, BindErrorReport report, IEnumerable<SimulatedStatementOutcome> nested)
    {
        batch.BindErrors = null;
        try
        {
            foreach (var outcome in nested)
                yield return outcome;
        }
        finally
        {
            batch.BindErrors = report;
        }
    }

    /// <summary>Whether the parser sits on a plain <c>BEGIN … END</c> block,
    /// which real doesn't count as a statement it ran.</summary>
    private static bool AtBareBeginBlock(ParserContext context)
    {
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Begin })
            return false;
        var checkpoint = context.SaveCheckpoint();
        var next = context.GetNextOptional();
        context.RestoreCheckpoint(checkpoint);
        return next is not (ReservedKeyword { Keyword: Keyword.Tran or Keyword.Transaction or Keyword.Distributed }
            or UnquotedString { ContextualKeyword: ContextualKeyword.Try or ContextualKeyword.Catch or ContextualKeyword.Atomic });
    }

    /// <summary>
    /// The body of <see cref="DispatchOneStatement"/>: drives the statement
    /// through its <see cref="StatementLifecycle"/>, then sends what its
    /// <see cref="StatementEnding"/> owes.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> DispatchFramedStatement(BatchContext batch, bool afterUnterminatedStatement, bool atBatchStart)
    {
        // Whatever nests statements — a block, a module body, a dynamic batch —
        // reaches here once per level, so the thread's stack is probed here.
        Expression.EnsureParseStack();

        // A statement inside a block, a TRY, an IF or a WHILE is a point a
        // MARS request steps aside at, as one at a batch's own level is —
        // what the statements before it queued going out first.
        if (batch.FramedStatementDepth > 0 && batch.YieldsBetweenStatements && !batch.IsSkipping && batch.SendsAsStatementsEnd)
        {
            foreach (var message in DrainPendingMessages(batch.Connection))
                yield return message;
            yield return new SimulatedStatementBoundary();
            if (batch.CancelledAtStatementBoundary())
                yield break;
        }

        var lifecycle = new StatementLifecycle(batch, atBatchStart);
        lifecycle.Enter(batch);
        List<SimulatedStatementOutcome> outcomes = [];
        batch.FramedStatementDepth++;
        if (lifecycle.Streams)
        {
            // A compound statement or a call sends what its statements produce
            // as each produces it, which is what lets the request pause
            // between them.
            IEnumerator<SimulatedStatementOutcome>? body = null;
            try
            {
                body = lifecycle.StartStreaming(this, batch, afterUnterminatedStatement, atBatchStart);
                while (lifecycle.StreamNext(this, batch, body, afterUnterminatedStatement, atBatchStart))
                {
                    // What the body queued goes out ahead of what it sends
                    // next, as a statement's queued messages precede its
                    // outcomes.
                    foreach (var message in DrainPendingMessages(batch.Connection))
                        yield return message;
                    var streamed = body.Current;
                    lifecycle.NoteStreamed(batch, streamed);
                    yield return streamed;
                }
            }
            finally
            {
                body?.Dispose();
                lifecycle.EndStream(batch);
                batch.FramedStatementDepth--;
            }
        }
        else if (RunsOnItsOwnThread(batch))
        {
            // What a trigger the statement fires sends goes out as the trigger
            // produces it, the statement waiting mid-way on its client. The
            // lifecycle runs on the statement's thread in a box, copied back
            // as the statement ends, so no closure is made for a statement
            // that doesn't take this way.
            var box = new StatementLifecycleBox(lifecycle);
            var coroutine = new StatementCoroutine(batch.Connection);
            batch.StatementCoroutine = coroutine;
            _ = Interlocked.Increment(ref this.StatementThreadRuns);
            try
            {
                foreach (var sent in coroutine.Run(this.RunBoxed(box, batch, outcomes, afterUnterminatedStatement, atBatchStart)))
                    yield return sent;
            }
            finally
            {
                lifecycle = box.Lifecycle;
                batch.StatementCoroutine = null;
                batch.FramedStatementDepth--;
            }
        }
        else
        {
            try
            {
                lifecycle.Run(this, batch, outcomes, afterUnterminatedStatement, atBatchStart);
            }
            finally
            {
                batch.FramedStatementDepth--;
            }
        }
        // A statement compiling as it runs sends its inlining failures ahead of
        // everything it sends, unless the compile itself failed — a binder
        // error stops real before any call inlines.
        if (lifecycle.CompiledOnRun is { } compiledOnRun
            && !(lifecycle.Error is { RaisedRunningFunctionBody: false } compileError && IsDeferredCompileError(compileError))
            && lifecycle.Error is not { EndedLockWait: true }
            && this.InliningFailuresOfRun(batch, compiledOnRun) is { } failures)
        {
            outcomes.InsertRange(0, failures.Select(failure => new SimulatedErrorOutcome(failure.Failure, raisedWhileCompiling: true)));
        }

        // A SELECT whose rows go out as its client reads them is still running
        // (see ResultStream), its capture ending with its last row.
        var stream = batch.CurrentStatement.StreamingResult;
        batch.CurrentStatement.StreamingResult = null;
        if (stream is null && lifecycle.QueryStore is { } capture && lifecycle.Ending is not (StatementEnding.Deferred or StatementEnding.GatheredBindError))
            EndFramedQueryStoreCapture(batch, capture, lifecycle.QueryStoreIo, lifecycle.Error, lifecycle.StatementStart);

        switch (lifecycle.Ending)
        {
            case StatementEnding.Propagated:
                foreach (var outcome in lifecycle.EndPropagated(batch, outcomes))
                    yield return outcome;
                ExceptionDispatchInfo.Throw(lifecycle.Error!);
                yield break;
            case StatementEnding.Deferred:
            case StatementEnding.GatheredBindError:
                foreach (var outcome in lifecycle.EndSkipped(batch, outcomes))
                    yield return outcome;
                yield break;
            case StatementEnding.Continued:
                foreach (var outcome in lifecycle.EndContinued(batch, outcomes))
                    yield return outcome;
                yield break;
            case StatementEnding.Caught:
                foreach (var outcome in lifecycle.EndCaught(batch, outcomes))
                    yield return outcome;
                yield break;
        }

        // A completed statement's ending is sent here rather than through an
        // iterator of its own, which every statement would allocate.
        var connection = batch.Connection;
        lifecycle.Complete(batch, outcomes);
        if (batch.CurrentStatement.ErrorsAhead is not null || batch.CurrentStatement.ErrorsBehind is not null)
            SendErrorsAroundRows(batch, outcomes);

        // A statement calling a user function compiles it as it runs, and a
        // simply parameterized one compiles its parameterized form, which
        // STATISTICS TIME reports ahead of the statement's output (probed
        // 2026-09-28 against SQL Server 2025).
        if (lifecycle.TimedKind is not null && connection.StatisticsTime && (batch.CurrentStatement.CallsUserFunction || CompilesParameterized(batch, lifecycle.StatementStart)))
            yield return new SimulatedInfoOutcome(CompileTime(batch, clock: null, batch.CurrentStatement.StartLine + batch.LineOffset, batch.ErrorProcedureName));
        // ProducedOutcomes, written out: an iterator of its own would be one
        // more allocation for every statement.
        foreach (var message in DrainPendingMessages(connection))
            yield return message;
        if (batch.PendingTriggerOutcomes is { Count: > 0 } triggerOutcomes)
        {
            batch.PendingTriggerOutcomes = null;
            foreach (var outcome in triggerOutcomes)
                yield return outcome;
        }
        if (stream is null)
        {
            foreach (var outcome in outcomes)
                yield return outcome;
        }
        else
        {
            // The client reads the rows already sent; each time it runs out,
            // the statement produces the next window, holding its position in
            // between. A client that goes away abandons the rest.
            var settled = false;
            try
            {
                stream.Suspend(batch);
                foreach (var outcome in outcomes)
                    yield return outcome;
                while (true)
                {
                    stream.Resume(batch);
                    stream.Produce();
                    if (stream.Complete)
                        break;
                    stream.Suspend(batch);
                    yield return ResultStream.Marker;
                }
                // The rows before a failing one went out ahead of its error.
                if (stream.Error is { } cutShort && stream.Result is { } cutShortRows)
                {
                    cutShortRows.EndedByError = true;
                    cutShortRows.ErrorCaught = CaughtByTryFrame(batch, cutShort);
                }
                settled = true;
                lifecycle.SettleStream(this, batch, stream, afterUnterminatedStatement, atBatchStart);
            }
            finally
            {
                if (!settled)
                {
                    stream.Resume(batch);
                    // A cancel ending a DML statement's OUTPUT rows ends its
                    // write, which its acknowledgment reports.
                    if (stream.PendingWrite is not null && batch.Connection is { ExecutionCancellationRequested: true } cancelled)
                        cancelled.AttentionEndedWrite = !batch.IsSkipping && batch.TriggerFrame is null && !cancelled.XactAbort;
                    stream.Abandon();
                    lifecycle.LeaveAbandonedStream(batch);
                }
            }
            if (lifecycle.QueryStore is { } streamedCapture)
                EndFramedQueryStoreCapture(batch, streamedCapture, lifecycle.QueryStoreIo, lifecycle.Error, lifecycle.StatementStart);
            // The consumer's advance that ran the statement to its end returns
            // here, before anything its ending sends.
            yield return ResultStream.Marker;
            switch (lifecycle.Ending)
            {
                case StatementEnding.Propagated:
                    foreach (var outcome in lifecycle.EndPropagated(batch, []))
                        yield return outcome;
                    ExceptionDispatchInfo.Throw(lifecycle.Error!);
                    yield break;
                case StatementEnding.Continued:
                    foreach (var outcome in lifecycle.EndContinued(batch, []))
                        yield return outcome;
                    yield break;
                case StatementEnding.Caught:
                    foreach (var outcome in lifecycle.EndCaught(batch, []))
                        yield return outcome;
                    yield break;
            }
        }

        // Msg 8153 follows the rows of the statement whose aggregate dropped a
        // NULL. Cleared once sent, since an enclosing IF / BEGIN…END shares
        // this statement frame and would otherwise send it again.
        if (batch.CurrentStatement.NullEliminated)
        {
            batch.CurrentStatement.NullEliminated = false;
            if (connection.AnsiWarnings)
                yield return NullEliminatedWarning(batch);
        }
        if (batch.CurrentStatement.OwesArithmeticNotice)
        {
            foreach (var notice in ArithmeticNotices(batch))
                yield return notice;
        }
        // A statement that turns STATISTICS TIME on or off reports no time,
        // having started or ended without it.
        var timed = (lifecycle.TimedCall || (lifecycle.TimedKind is not null && batch.CurrentStatement.DoneKind != StatementDoneKind.NoDone)) && connection.StatisticsTime;
        if (timed || lifecycle.StatementIo is { IsEmpty: false })
        {
            foreach (var notice in StatisticsReport(batch, lifecycle.StatementIo, outcomes, lifecycle.StreamedOwnOutcome, lifecycle.StreamedQuery, timed, lifecycle.Clock, lifecycle.TimedCall, lifecycle.CreatedModule))
                yield return notice;
        }

        // A WRITETEXT BULK has its data once the batch resumes, and runs again
        // from its first token to write it, as a statement of its own.
        if (outcomes is [.., SimulatedBulkTextRequest resumed])
        {
            batch.Parser.RestoreCheckpoint(lifecycle.StatementStart);
            batch.BulkTextReply = resumed;
            foreach (var outcome in this.DispatchFramedStatement(batch, afterUnterminatedStatement, atBatchStart))
                yield return outcome;
        }
    }

    /// <summary>
    /// Puts the errors a statement sends without failing
    /// (<see cref="StatementContext.ErrorsAhead"/>,
    /// <see cref="StatementContext.ErrorsBehind"/>) among its outcomes: ahead of
    /// all of them, and behind its rows or, where it returns none, ahead of its
    /// count.
    /// </summary>
    private static void SendErrorsAroundRows(BatchContext batch, List<SimulatedStatementOutcome> outcomes)
    {
        var statement = batch.CurrentStatement;
        var ahead = (statement.ErrorsAhead ?? []).ConvertAll(static SimulatedStatementOutcome (error) => new SimulatedErrorOutcome(error, raisedWhileCompiling: true));
        var behind = statement.ErrorsBehind ?? [];
        if (outcomes is [.., SimulatedSqlResultSet rows])
        {
            rows.EndedByError = behind.Count != 0;
            foreach (var error in behind)
                outcomes.Add(new SimulatedErrorOutcome(error) { DoneKind = statement.DoneKind });
        }
        else
        {
            foreach (var error in behind)
                ahead.Add(new SimulatedErrorOutcome(error, raisedWhileCompiling: true));
        }
        outcomes.InsertRange(0, ahead);
        statement.ErrorsAhead = statement.ErrorsBehind = null;
    }

    /// <summary>
    /// The Msg 3606, 3607 and 3622 an absorbed arithmetic fault owes the statement
    /// (<see cref="BatchContext.AbsorbsArithmeticFault"/>), in the order they
    /// occurred, after its rows. Cleared once sent, as Msg 8153 is.
    /// </summary>
    internal static IEnumerable<SimulatedInfoOutcome> ArithmeticNotices(BatchContext batch)
    {
        var statement = batch.CurrentStatement;
        var overflow = statement.OwesOverflowNotice;
        var divideByZero = statement.OwesDivideByZeroNotice;
        var invalid = statement.OwesInvalidOperationNotice;
        statement.OwesOverflowNotice = statement.OwesDivideByZeroNotice = statement.OwesInvalidOperationNotice = false;
        if (overflow)
            yield return new SimulatedInfoOutcome(SimulatedSqlException.ArithmeticOverflowOccurredMessage(batch), followsRows: true);
        if (divideByZero)
            yield return new SimulatedInfoOutcome(SimulatedSqlException.DivisionByZeroOccurredMessage(batch), followsRows: true);
        if (invalid)
            yield return new SimulatedInfoOutcome(SimulatedSqlException.InvalidOperationOccurredMessage(batch), followsRows: true);
    }

    /// <summary>
    /// What a statement produced, in the order real sends it: the messages it
    /// queued while it ran, what any trigger it fired sent, in the order the
    /// bodies ran (buffered on the batch because the DML executor has only one
    /// outcome to return), then its own outcomes. A statement that fails sends
    /// the same ahead of its error.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> ProducedOutcomes(BatchContext batch, List<SimulatedStatementOutcome> outcomes)
    {
        foreach (var message in DrainPendingMessages(batch.Connection))
            yield return message;
        if (batch.PendingTriggerOutcomes is { Count: > 0 } triggerOutcomes)
        {
            batch.PendingTriggerOutcomes = null;
            foreach (var outcome in triggerOutcomes)
                yield return outcome;
        }
        foreach (var outcome in outcomes)
            yield return outcome;
    }

    /// <summary>
    /// The count a row-writing statement reports when its error is caught by a
    /// <c>TRY</c> frame: 0, sent ahead of the <c>CATCH</c> block's own output
    /// and suppressed by <c>NOCOUNT</c> like any other, where an uncaught error
    /// ends the statement with no count at all (probed 2026-09-28 against SQL
    /// Server 2025). Each failing write on the way out reports its own, so an
    /// <c>INSERT</c> whose trigger's <c>UPDATE</c> failed reports two.
    /// A statement whose <c>OUTPUT</c> clause returns rows reports through the
    /// empty result set instead. Null for any other statement, a
    /// <c>WRITETEXT</c>, <c>UPDATETEXT</c>, an <c>ALTER COLUMN</c>'s rewrite
    /// or a conversation statement among them, which count nothing.
    /// </summary>
    private static SimulatedStatementOutcome? CaughtWriteCount(BatchContext batch)
    {
        var statement = batch.CurrentStatement;
        if (!statement.WritesRows || statement.WritesText || statement.CountsNoRows || statement.SentWrittenRows)
            return null;
        SimulatedStatementOutcome count = statement.ClientOutputShape is var (schema, names)
            ? new SimulatedSqlResultSet(schema, names, Array.Empty<byte[]>(), 0) { EndedByError = true, ErrorCaught = true }
            : new SimulatedNonQuery(0);
        count.CountSuppressed = batch.Connection.NoCount;
        return count;
    }

    /// <summary>
    /// The empty result set of a write whose <c>OUTPUT</c> clause returns rows
    /// and that <paramref name="error"/> ended as it ran, before any went out:
    /// real sends its columns as the statement starts, so the client meets the
    /// error reading rows rather than opening the reader (probed 2026-12-29
    /// against SQL Server 2025). Null for any other statement or error.
    /// </summary>
    private static SimulatedSqlResultSet? OutputCutShort(BatchContext batch, SimulatedSqlException error) =>
        !batch.IsSkipping && !batch.CreateTimeBinding && IsStatementTerminating(error) && !IsDeferredCompileError(error)
            && batch.CurrentStatement is { WritesRows: true, SentWrittenRows: false, ClientOutputShape: var (schema, names) }
            ? new SimulatedSqlResultSet(schema, names, Array.Empty<byte[]>()) { EndedByError = true }
            : null;

    /// <summary>Real's Msg 8153, closing the statement whose aggregate skipped a NULL.</summary>
    private static SimulatedInfoOutcome NullEliminatedWarning(BatchContext batch) =>
        new(SimulatedSqlException.NullEliminatedMessage(batch), followsRows: true);

    /// <summary>
    /// The messages the engine has queued so far, in order, as outcomes to
    /// yield. See <see cref="SimulatedDbConnection.PendingMessages"/>.
    /// </summary>
    private static SimulatedInfoOutcome[] DrainPendingMessages(SimulatedDbConnection connection)
    {
        var queue = connection.PendingMessages;
        if (queue.Count == 0)
            return [];
        var drained = new SimulatedInfoOutcome[queue.Count];
        for (var i = 0; i < drained.Length; i++)
            drained[i] = new SimulatedInfoOutcome(queue.Dequeue());
        return drained;
    }

    /// <summary>
    /// Whether real follows <paramref name="error"/> with Msg 3621 ("The
    /// statement has been terminated."): it does when an execution error ends a
    /// statement that writes rows — a constraint, key or <c>CHECK OPTION</c>
    /// violation, a NULL into a NOT NULL column, a truncation, an arithmetic
    /// overflow or a divide by zero, a positioned update that found no row —
    /// from <c>INSERT</c>, <c>UPDATE</c>, <c>DELETE</c>, <c>MERGE</c>,
    /// <c>SELECT … INTO</c> or <c>ALTER TABLE … ALTER COLUMN</c> — and not for
    /// an error the statement's compilation raises (Msg 206, 213, 544), a
    /// <c>SELECT</c>'s own error, or one that ends the batch (probed
    /// 2026-09-23 against SQL Server 2025). Two exceptions to the last rule,
    /// probed 2026-09-24: an error that escaped a trigger body ends the firing
    /// statement first, so it says so even when the batch ends with it, and a
    /// unique index that finds duplicate keys (Msg 1505) earns it whether
    /// <c>CREATE INDEX</c> or a constraint built it, though it ends the batch,
    /// and a negative <c>TOP</c>'s Msg 127, which ends the batch as every
    /// run-time severity-15 error does, still ends a writing statement first
    /// (probed 2026-09-26). A CLR routine's throw (Msg 6522) earns it too,
    /// a CLR trigger's or a CLR type's <c>Parse</c> converting a written value,
    /// as does a CLR trigger's context connection ending the firing
    /// statement's transaction (Msg 6549, 3991, 3992; probed 2026-09-28), and so
    /// does a scalar subquery answering more than one row (Msg 512) inside a
    /// writing statement (probed 2026-09-28), and so does a positioned update
    /// or delete through a read-only cursor (Msg 16929; probed 2026-09-29) or
    /// naming a table the cursor doesn't update (Msg 16933; probed 2026-10-01),
    /// and so do the out-of-range conversions of a written value (Msg 242,
    /// 244, 248) and a date arithmetic overflow (Msg 517; probed 2026-10-01),
    /// and a lock timeout on a row or key (Msg 1222 at any state but the object
    /// lock's 56; probed 2026-10-03), and a trigger body's write refused in the
    /// unit a caught error doomed (Msg 3930; probed 2026-10-04), and a block
    /// predicate refusing a row (Msg 33504; probed 2026-10-04).
    /// An <c>INSERT</c>, <c>UPDATE</c>, <c>DELETE</c> or <c>MERGE</c> an
    /// emergency-mode database refuses (Msg 3908) earns it though the error
    /// ends the batch, where a <c>SELECT … INTO</c> or <c>TRUNCATE</c> earns
    /// none (probed 2026-10-10).
    /// A <c>WRITETEXT</c> or <c>UPDATETEXT</c> its pointer's value, offset or
    /// bulk data failed earns it though the error ends the batch, at line 1
    /// (probed 2026-10-07; see <see cref="StatementContext.WritesText"/>).
    /// Inside a trigger body, or a procedure it calls, a statement writing
    /// nothing earns it too, all of it running within the firing statement,
    /// while a function's Msg 208 ending the body earns none (probed
    /// 2026-10-06).
    /// A <c>RECEIVE … WHERE</c> naming a missing or no conversation (Msg 8418,
    /// 8420 or 8426 at state 20) earns it where those numbers elsewhere earn
    /// none (probed 2026-10-20). An error a bare <c>THROW</c> raises again
    /// earns none, a trigger's included (probed 2026-12-29).
    /// </summary>
    private static bool IsStatementTerminationNoticed(BatchContext batch, SimulatedSqlException error) => !error.Reraised &&
        (error.Number is 1505 or 4457
        || (error.Number is 8418 or 8420 or 8426 && error.State == 20)
        || (error.Number == 3908 && batch.CurrentStatement.WritesRows)
        || ((batch.CurrentStatement.WritesText || error.EndedTextWrite) && error.Number is 518 or 3960 or 4002 or 4022 or 7116 or 7123 or 7125 or 7133 or 7135)
        || error.EndedColumnRewrite
        || ((!batch.BatchAborted || error.EndedTriggerBody || error.Number == 127) && !error.RefusedRecompilingDeferred
            && (batch.CurrentStatement.WritesRows || error.EndedFunctionWrite || batch.Connection.FiringTriggers.Count > 0)
            && ((error.Number == 1222 && error.State != 56) || error.Number is 127 or 220 or 232 or 242 or 244 or 248 or 512 or 513 or 515 or 517 or 547 or 550 or 2601 or 2627 or 2628 or 3991 or 3992 or 6263 or 6522 or 6549 or 8115 or 8134 or 4457 or 8152 or 8705 or 13921 or 16929 or 16931 or 16932 or 16933 or 16947 or 33504
                || (error.Number == 208 && error.RaisedRunningFunctionBody && !error.EndedTriggerBody)
                || (error.Number == 3930 && error.EndedTriggerBody))));

    /// <summary>
    /// True for the parse-time error real SQL Server defers to bind time —
    /// Msg 208 (invalid object name) — when it surfaces from a statement
    /// dispatched in skip mode (un-taken IF / WHILE branch, or a block skipped
    /// after BREAK / CONTINUE / RETURN). Real SQL Server binds object names
    /// lazily, so a skipped statement referencing a missing table / sequence /
    /// XML collection compiles cleanly and is discarded; this swallow drops it
    /// rather than surfacing an error.
    /// </summary>
    /// <remarks>
    /// The common orphan-prone shapes — a missing table in a FROM clause (incl.
    /// an <c>EXISTS</c> / scalar subquery inside an <c>IF</c> condition) and a
    /// missing schema-qualified function call — no longer reach here: the FROM
    /// parser and the function-call parser substitute placeholder metadata in
    /// skip mode (<see cref="FromSource.IsPlaceholder"/>, <c>Expression</c>'s
    /// deferred-call fallback), so those statements parse to completion and are
    /// discarded whole. This swallow remains for the residual object-name sites
    /// that still resolve inline (DML target tables, <c>NEXT VALUE FOR</c>
    /// sequences, XML schema collections), and for Msg 4902, an
    /// <c>ALTER TABLE … ADD</c> whose table doesn't exist yet: real defers that
    /// statement whole, so its column definitions' own compile errors (a
    /// precision past 38) wait behind the missing table (probed 2026-09-25).
    /// Msg 207 (invalid column on a resolvable table) is deliberately excluded
    /// — probe-confirmed that real SQL Server errors on it at compile time even
    /// in an un-taken branch, so it falls through to the batch-aborting path
    /// (<see cref="IsBatchAbortingNameResolution"/>).
    /// </remarks>
    private static bool IsDeferrableNameResolutionError(SimulatedSqlException ex)
        => ex.Number is 208 or 4902 && !ex.BindsWithBatch;

    /// <summary>
    /// Whether <paramref name="ex"/>, raised as a statement parses without
    /// running, waits for the statement to run: a missing object, or any
    /// error real's binder raises in a statement that reads an object that
    /// doesn't exist yet, which real binds only once it runs. Real's binder
    /// raises a few severity-15 errors too — Msg 107, 130, 145, 147, 164 and
    /// 4108 wait with their statement, where a parse-phase one such as Msg 174
    /// or 321 doesn't (probed 2026-10-01 against SQL Server 2025), as do the
    /// refusals of a member its receiver's type lacks, Msg 227, 258 and 8173,
    /// and a window's — a nested windowed function, NTILE's count, an undefined
    /// or cyclic named window, an element both a refinement and its window
    /// carry, Msg 4109, 4116, 5362, 5365 and 4123 (probed 2026-10-26) — and so
    /// does an <c>INSERT … SELECT *</c>'s count against its column list, Msg
    /// 120 / 121, over a table the batch creates (probed 2026-10-09).
    /// </summary>
    private static bool DefersWithItsStatement(BatchContext batch, SimulatedSqlException ex)
        => IsDeferrableNameResolutionError(ex)
            || (batch.CurrentStatement.BindsDeferredSource
                && (IsBinderError(ex) || ex.Number is 107 or 120 or 121 or 130 or 145 or 147 or 157 or 164 or 227 or 258 or 4108 or 4109 or 4116 or 4123 or 5362 or 5365 or 8173));

    /// <summary>
    /// True when <paramref name="ex"/> is a statement-terminating error that
    /// ends the current statement but lets the batch continue to the next one
    /// (SQL Server's default severity model). Severity (<see cref="SimulatedSqlException.Class"/>)
    /// 11..16 are statement-terminating; severity ≤ 10 are informational (not
    /// raised as errors) and ≥ 17 are batch/connection-terminating — save a
    /// <c>RAISERROR</c> through 19, after which the batch carries on (probed
    /// 2026-09-28 against SQL Server 2025). Deadlock
    /// (Msg 1205, class 13) is the one in-range exception — it aborts the batch
    /// — so it is excluded. Consulted on every top-level batch
    /// (<see cref="BatchContext.ContinueOnError"/>).
    /// A syntax or bind error rarely reaches this: the batch compiles before it
    /// runs (<see cref="CompileBatch"/>), so only a statement that compile
    /// deferred raises one mid-batch.
    /// </summary>
    private static bool IsStatementTerminating(SimulatedSqlException ex)
        => (ex.Class is >= 11 and <= 16 || (ex.RaisedByRaiserror && ex.Class <= 19)) && ex.Number != 1205;

    /// <summary>
    /// What a request refused for a value it brings leaves its session: no
    /// transaction, whatever <c>XACT_ABORT</c> says (probed 2026-12-27 against
    /// SQL Server 2025).
    /// </summary>
    internal static void NoteRefusedRequest(SimulatedDbConnection connection, SimulatedSqlException refused)
    {
        connection.CurrentTransaction?.EndRollback();
        connection.LastErrorNumber = refused.Number;
    }

    /// <summary>
    /// Applies <c>SET XACT_ABORT ON</c>'s error promotion to
    /// <paramref name="ex"/> once, at the innermost dispatch frame that sees
    /// it. Probed against SQL Server 2025 across Msg 245 / 515 / 547 / 1222 /
    /// 2627 / 2628 / 8115 / 8134 and an uncaught <c>THROW</c>:
    /// <list type="bullet">
    /// <item>With no <c>TRY</c> frame open anywhere on the session, the whole
    /// transaction stack rolls back (<c>@@TRANCOUNT</c> 2 reads 0 afterwards,
    /// not 1) and the batch ends where the error was raised — including when
    /// the error came from inside a procedure body.</item>
    /// <item>With a <c>TRY</c> frame open, the <c>CATCH</c> runs and the batch
    /// carries on past it, but the transaction is left doomed: the same
    /// <c>@@TRANCOUNT</c>, <c>XACT_STATE()</c> reading <c>-1</c>, and Msg 3930
    /// on the next statement that would write.</item>
    /// <item><c>RAISERROR</c> is the exemption. Uncaught under the option it
    /// neither ends the batch nor touches the transaction; caught, it dooms the
    /// transaction like anything else, which is what
    /// <see cref="SimulatedSqlException.RaisedByRaiserror"/> encodes.</item>
    /// </list>
    /// An error of real's parse phase never reaches a transaction
    /// (<see cref="SimulatedSqlException.RaisedParsing"/>), and the two unconditional classes (deadlock victim, and the
    /// transaction-aborting errors) already rolled back above. An error
    /// marked <see cref="SimulatedSqlException.AbortsAsUnderXactAbort"/> takes
    /// this path with the option off too. An error raised inside a natively
    /// compiled module's atomic block ends the batch alone.
    /// </summary>
    private static void ApplyXactAbortPromotion(SimulatedDbConnection connection, SimulatedSqlException ex, bool changesTableStructure = false, int framesThatCannotCatch = 0)
    {
        if (ex.RaisedUnderXactAbort is not null)
            return;
        // Outside a transaction a DROP that times out on another session's
        // change ends alone, with XACT_ABORT on too (probed 2026-12-30 against
        // SQL Server 2025).
        if (ex is { Number: 1222, EndsDefinitionTransaction: true } && connection is { CurrentTransaction: null, TriggerNestLevel: 0 })
            return;
        // An error out of a DDL trigger's body is caught under the option of
        // the statement it fired for.
        var catches = connection.OpenTryFrames - framesThatCannotCatch;
        var xactAbort = catches > 0 && connection.DdlTriggerCaller is { } caller && catches <= caller.TryFrames ? caller.XactAbort : connection.XactAbort;
        ex.RaisedUnderXactAbort = xactAbort;
        // A structure-changing statement's own failure takes the same path,
        // save the two it raises while compiling (Msg 4902 / 2705), which end
        // the batch alone (probed 2026-09-26 against SQL Server 2025), its
        // refusal in a transaction already doomed (Msg 3930), and a
        // DROP TABLE a foreign key refuses (Msg 3726) outside a transaction,
        // after which the batch goes on (probed 2026-10-01), as it does past
        // one a schema-bound object or a security policy refuses (Msg 3729)
        // or that names another kind of object (Msg 3705; probed 2026-10-04).
        // ALTER INDEX's missing index (Msg 2727) takes the path too, though its
        // class is 11, where UPDATE STATISTICS' does only for a TRY to catch
        // (probed 2026-12-29).
        var structuralFailure = changesTableStructure && (ex.Class == 16 || ex.Number == 2727) && ex.Number is not (4902 or 2705 or 3930)
            && !(ex.Number is 3726 or 3729 or 3705 && connection.CurrentTransaction is null) && !ex.RaisedBuildingStatistics;
        // A divide by zero or an arithmetic overflow under ARITHABORT ON with
        // ANSI_WARNINGS OFF ends the batch and rolls the transaction back as
        // under XACT_ABORT, dooming it when caught, from a procedure body too
        // (probed 2026-09-28 against SQL Server 2025).
        var arithmeticAbort = ex.AbortsByArithmetic = connection.Arithabort && !connection.AnsiWarnings && ex.Number is 220 or 232 or 8115 or 8134 && !ex.IsIdentityOverflow;
        var definitionAbort = ex.EndsDefinitionTransaction && connection.CurrentTransaction is not null;
        // An error inside a natively compiled module's atomic block rolls the
        // block back — its own transaction, or its savepoint in the caller's
        // (ParseBeginAtomicBlock) — and, uncaught, ends the batch, leaving the
        // caller's transaction committable (probed 2026-10-02 against SQL
        // Server 2025).
        if (connection.AtomicBlockDepth > 0 && !(connection.XactAbort || ex.AbortsAsUnderXactAbort || structuralFailure || arithmeticAbort)
            && !ex.XactAbortPromoted && !ex.AbortsTransaction && ex.Class is (>= 11 and <= 14) or 16 && ex.Number != 1205)
        {
            if (connection.OpenTryFrames - framesThatCannotCatch == 0 && !ex.RaisedByRaiserror)
                ex.XactAbortPromoted = true;
            return;
        }
        if (!(xactAbort || ex.AbortsAsUnderXactAbort || structuralFailure || arithmeticAbort || definitionAbort)
            || ex.XactAbortPromoted
            || ex.AbortsTransaction
            || ex.Class is not (>= 11 and <= 16)
            || ex.RaisedParsing
            || ex.Number == 1205)
        {
            return;
        }

        // Inside a SQLCLR routine the transaction held on entry is left ended
        // rather than rolled back — @@TRANCOUNT holds until the routine
        // returns, which settles it (probed 2026-09-28 against SQL Server
        // 2025).
        if (connection.ClrContext is { HasEntryTransaction: true } clrLevel && !ex.RaisedByRaiserror)
        {
            clrLevel.EntryTransactionEnded = true;
            if (connection.CurrentTransaction is { } ended)
                ended.Doomed = true;
            ex.XactAbortPromoted = true;
            return;
        }

        // A TRY in the scope a deferred compile error is raised in doesn't
        // catch it, so it rolls back unless a caller's TRY will (probed
        // 2026-10-02 against SQL Server 2025).
        if (catches > 0)
        {
            // A definition statement's lock timeout leaves a caught
            // transaction committable, as does a DROP TABLE refused for what
            // the table is or what refers to it (probed 2026-12-28 against SQL
            // Server 2025).
            if (!(xactAbort || ex.AbortsAsUnderXactAbort || (structuralFailure && ex.Number is not (3726 or 3729 or 3705)) || arithmeticAbort))
                return;
            if (connection.CurrentTransaction is { } doomed)
                doomed.Doomed = true;
            else if (connection.TriggerStatementUndoLog is not null)
                connection.TriggerUnitDoomed = true;
            return;
        }

        // Uncaught, a severity-11 error — a DROP of a missing object's Msg
        // 3701 — leaves the batch and the transaction standing as RAISERROR
        // does, unless it is a structural one (probed 2026-10-02 against SQL
        // Server 2025) or a THROW's; caught, it dooms the transaction like any
        // other. So does a called batch that leaves the transaction count
        // changed (Msg 266).
        if (ex.RaisedByRaiserror || (!ex.Reraised && (ex.Number == 266 || (ex.Class == 11 && !structuralFailure && !definitionAbort && !ex.AbortsAsUnderXactAbort))))
            return;
        ex.XactAbortPromoted = true;
        if (ex.DoomsWhenUncaught && connection.CurrentTransaction is { } doomedAtEnd)
        {
            doomedAtEnd.Doomed = true;
            return;
        }
        connection.CurrentTransaction?.EndRollback();
    }

    /// <summary>
    /// Raises Msg 3930 when the session's transaction has been doomed by an
    /// error caught under <c>SET XACT_ABORT ON</c>. Consulted where a statement
    /// would write to the log — every DML statement (through
    /// <see cref="RunMutation"/>, which covers the DDL that routes through it),
    /// the object DDL keyed on its leading keyword, <c>COMMIT</c> and
    /// <c>SAVE TRANSACTION</c>, plus the catalog writers whose leading token is
    /// neither: the <c>GRANT</c> / <c>REVOKE</c> / <c>DENY</c> family,
    /// <c>sp_rename</c> and the extended-property procedures. Reads pass
    /// through: a <c>SELECT</c> inside a doomed transaction answers normally
    /// (probe-confirmed), and so does a <c>DECLARE</c> or a <c>SET</c>.
    /// </summary>
    /// <remarks>
    /// The refusal comes <em>before</em> the statement's own name resolution —
    /// a <c>GRANT</c> on a missing object, an <c>sp_rename</c> of a missing one
    /// and an <c>sp_addextendedproperty</c> naming a missing table all report
    /// Msg 3930 rather than their own not-found error, which is the opposite of
    /// where the read-only gate sits for the latter two — and before that gate
    /// too: a doomed transaction in a read-only database reports 3930, not
    /// Msg 3906 (all probe-confirmed against SQL Server 2025, 2026-08-08).
    /// </remarks>
    private static void RejectWriteInDoomedTransaction(SimulatedDbConnection connection)
    {
        if (connection.CurrentTransaction is { Doomed: true } || (connection.CurrentTransaction is null && connection.TriggerStatementUndoLog is not null && connection.TriggerUnitDoomed))
            throw SimulatedSqlException.UncommittableTransactionCannotWrite();
    }

    /// <summary>
    /// True for an error real's binder raises and reports alongside the rest of
    /// a batch's binder errors: severity 16, and the severity-15 Msg 1087, which
    /// real gathers with them rather than letting it preempt the report the way
    /// a syntax error or an undeclared scalar variable does (probed 2026-09-24
    /// against SQL Server 2025), as it does an INSERT's Msg 109 and 110 (probed
    /// 2026-12-29). The severity-16 Msg 1710 preempts the report as a syntax
    /// error does (probed 2026-09-26).
    /// </summary>
    private static bool IsBinderError(SimulatedSqlException ex)
        => (ex.Class == 16 && ex.Number != 1710) || ex.Number is 109 or 110 or 1087;

    /// <summary>
    /// A bulk load's refusal of its permission or files — Msg 4834, 4860,
    /// 4861 — which, like a name-resolution miss, ends only the procedure's
    /// or dynamic batch it is raised in (probed 2026-09-29 against SQL Server
    /// 2025).
    /// </summary>
    private static bool IsBulkRefusal(SimulatedSqlException ex) => ex.Number is 4834 or 4860 or 4861;

    /// <summary>
    /// True for the bind-class name-resolution failures that abort the whole
    /// batch on real SQL Server rather than merely terminating their statement.
    /// Probe-confirmed against SQL Server 2025 (2026-07-16): with a
    /// <c>SELECT 1; &lt;failing&gt;; SELECT 2</c> batch, the statements before
    /// the failure stream their results and the single error surfaces, but the
    /// statements after it never execute — for Msg 208 (invalid object),
    /// Msg 207 (invalid column), Msg 209 (ambiguous column), Msg 4104 (multi-
    /// part identifier could not be bound), Msg 4121 (cannot find the
    /// column / function), and the view-write refusals Msg 4403 / 4405 / 4406,
    /// which a write through a CTE over a table the batch creates meets only
    /// when it runs (probed 2026-09-25). Contrast the statement-terminating errors that DO
    /// let the batch continue: Msg 3701 (drop missing), Msg 8134 (divide by
    /// zero), Msg 2812 (EXEC missing proc), a severity-16 RAISERROR. Consulted
    /// on every top-level batch (<see cref="BatchContext.ContinueOnError"/>);
    /// both front doors surface the abort (the wire stops writing tokens, the
    /// in-process reader throws the emitted error).
    /// Against objects that exist when the batch compiles, these fail the
    /// compile (<see cref="CompileBatch"/>) and nothing runs; what reaches
    /// here is a statement the compile deferred.
    /// </summary>
    private static bool IsBatchAbortingNameResolution(SimulatedSqlException ex)
        => ex.Number is 195 or 207 or 208 or 209 or 4104 or 4121 or 4403 or 4405 or 4406;

    /// <summary>
    /// Whether <paramref name="ex"/> is one real raises compiling a statement —
    /// a name-resolution miss, or a binder or type-check refusal — which,
    /// raised where the batch's compile deferred the statement, ends the batch
    /// uncatchable by the same scope's TRY as a name-resolution miss does
    /// (probed 2026-09-26 against SQL Server 2025, each after a CREATE TABLE
    /// deferred its statement; Msg 8124 2026-09-28, Msg 10709 2026-10-01). The bulk loads' refusals
    /// of their permission and files — Msg 4834, 4860, 4861 — end the batch
    /// the same way wherever they are raised (probed 2026-09-29), as does a
    /// refusal real settles compiling a statement it deferred — a DML
    /// <c>TOP</c>'s written constant, a nested <c>NEXT VALUE FOR</c> (probed
    /// 2026-10-06), and an <c>INSERT … SELECT *</c>'s count against its column
    /// list, Msg 120 / 121 (probed 2026-10-09), and a write naming an identity,
    /// rowversion or computed column, Msg 8102 / 271 / 272 / 273, and an added
    /// constraint real refuses from the table's definition alone — a second
    /// primary key, a second default, a key over a nullable column, Msg 1779 /
    /// 1781 / 8111 with their Msg 1750, and a query over a table whose
    /// clustered index the batch disabled, Msg 8655 (probed 2026-10-19). An
    /// error not listed keeps a
    /// run-time error's handling, and so does a listed one a procedure call
    /// raised binding its arguments (<see cref="SimulatedSqlException.RaisedBindingArguments"/>).
    /// </summary>
    internal static bool IsDeferredCompileError(SimulatedSqlException ex)
        // The width INSERT … EXEC refuses (Msg 213 state 7) is the run's.
        => !ex.RaisedBindingArguments && !ex.Reraised && ex is not { Number: 213, State: 7 } && (IsBatchAbortingNameResolution(ex) || IsBulkRefusal(ex) || ex.RefusedRecompilingDeferred || ex.Number is 4902 or 2705
            || ex.Number is 107 or 108 or 120 or 121 or 130 or 145 or 147 or 157 or 164 or 174 or 205 or 206 or 213 or 243 or 264 or 271 or 272 or 273 or 321 or 330 or 331 or 332 or 333 or 425 or 426 or 447 or 448 or 529
                or 8158 or 1011 or 1012 or 1013 or 11739 or 3032 or 4108 or 4115 or 4187 or 5318 or 5324 or 1779 or 1781 or 8102 or 8111 or 8117 or 8120 or 8121 or 8124 or 8155 or 8622 or 8655 or 10709
            // A table hint's index and granularity refusals (probed 2026-10-16
            // against SQL Server 2025).
            || ex.Number is 307 or 308 or 309 or 315 or 316 or 362 or 363 or 365 or 651
            || ex.CallsInAnExpression
            // A write's refusal under the SET options it compiles with, where
            // an XML method's is the run's (probed 2026-12-29 against SQL
            // Server 2025).
            || ex is { Number: 1934, RefusesWrite: true }
            // OPTION clause refusals (probed 2026-10-21 against SQL Server 2025).
            || ex.Number is 322 || ex is { Number: 2560, State: 151 }
            // A MATCH's binding refusals (probed 2026-10-11 against SQL Server 2025).
            || ex.Number is 13900 or 13901 or 13902 or 13903 or 13905 or 13906 or 13920 or 13940 or 13948 or 13949 or 13950 or 13952 or 13953 or 13954 or 13957 or 13961 or 13962 or 13964 or 13965
            // The binder's type checks beside Msg 206 and 8117 above, its
            // refusals of an operand it can't compare, sort or deduplicate, a
            // subquery's second select item (Msg 116), a derived table's
            // repeated column name (Msg 8156), a window's constant key and
            // invalid frame (Msg 4193, 4194, 4195, 5308, 5309), STRING_AGG's
            // separator (Msg 8733), an identity value without a column list
            // (Msg 8101) and a MERGE action its clause can't take (Msg 10710,
            // 10711, 10714) (probed 2026-10-26 against SQL Server 2025).
            || ex.Number is 116 or 257 or 305 or 402 or 421 or 468 or 4193 or 4194 or 4195 or 5308 or 5309 or 8101 or 8116 or 8156 or 8733 or 10710 or 10711 or 10714);

    /// <summary>
    /// Whether a TRY frame catches <paramref name="ex"/> where it is raised:
    /// any error but the transaction-aborting class, once the batch runs (one
    /// only described under <c>SET FMTONLY ON</c> catches none) — and but a
    /// name-resolution miss of the batch's own, which real meets
    /// recompiling a statement it deferred and which no TRY in the same scope
    /// catches, on its way out of an IF or a block there included; raised by a
    /// procedure or dynamic batch it called, the same error is catchable
    /// (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    private static bool CaughtByTryFrame(BatchContext batch, SimulatedSqlException ex) =>
        batch.TryFrameDepth > 0 && !ex.AbortsTransaction && !ex.IsAttention && !ex.RaisedByClient && !batch.CreateTimeBinding && !batch.Connection.FmtOnly
        && !(IsDeferredCompileError(ex) && (!ex.EndedCalledBatch || ReferenceEquals(ex.EndedCalledBatchIn, batch)));

    /// <summary>
    /// Refuses <c>CREATE</c> / <c>ALTER</c> / <c>DROP DATABASE</c> and
    /// <c>ALTER DATABASE SCOPED CONFIGURATION</c> inside a user transaction —
    /// Msg 226 (states 5, 6, 7) or Msg 574 for the drop — ahead of the rest of
    /// the statement; the error ends only its statement and leaves the
    /// transaction committable, save the scoped-configuration one, which acts
    /// as under <c>XACT_ABORT</c> (probed 2026-09-27 against SQL Server 2025).
    /// Peeks without moving the cursor; null for any other statement.
    /// </summary>
    private static SimulatedSqlException? DatabaseDdlInTransaction(ParserContext context)
    {
        if (context.Token is not ReservedKeyword { Keyword: var verb } || verb is not (Keyword.Alter or Keyword.Create or Keyword.Drop))
            return null;
        var checkpoint = context.SaveCheckpoint();
        try
        {
            if (!context.MoveNext() || context.Token is not ReservedKeyword { Keyword: Keyword.Database })
                return null;
            var scoped = context.MoveNext() && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Scoped };
            // A database scoped credential's DDL runs inside one (probed
            // 2026-10-21 against SQL Server 2025).
            if (scoped && context.MoveNext() && IsKeyWord(context.Token, "CREDENTIAL"))
                return null;
            return verb switch
            {
                Keyword.Alter when scoped => SimulatedSqlException.ScopedConfigurationInTransaction(),
                Keyword.Alter => SimulatedSqlException.DatabaseStatementInTransaction("ALTER DATABASE", 6),
                Keyword.Create => SimulatedSqlException.DatabaseStatementInTransaction("CREATE DATABASE", 5),
                _ => SimulatedSqlException.StatementInsideUserTransaction("DROP DATABASE"),
            };
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Whether the statement at <paramref name="parser"/>'s cursor changes a
    /// table's or index's structure (see
    /// <see cref="StatementContext.ChangesTableStructure"/>); peeks without
    /// moving the cursor.
    /// </summary>
    private static bool ChangesTableStructure(ParserContext parser)
    {
        if (parser.Token is not ReservedKeyword { Keyword: Keyword.Alter or Keyword.Create or Keyword.Drop or Keyword.Truncate or Keyword.Update } lead)
            return false;
        var checkpoint = parser.SaveCheckpoint();
        try
        {
            while (parser.MoveNext())
            {
                switch (parser.Token)
                {
                    case ReservedKeyword { Keyword: Keyword.Table } when lead.Keyword is Keyword.Alter or Keyword.Drop or Keyword.Truncate:
                    case ReservedKeyword { Keyword: Keyword.Index } when lead.Keyword is Keyword.Alter or Keyword.Create or Keyword.Drop:
                    case ReservedKeyword { Keyword: Keyword.Statistics } when lead.Keyword is Keyword.Create or Keyword.Drop or Keyword.Update:
                        return true;
                    // CREATE's index modifiers precede the INDEX keyword.
                    case ReservedKeyword { Keyword: Keyword.Unique or Keyword.Clustered or Keyword.NonClustered } when lead.Keyword == Keyword.Create:
                    case UnquotedString { Span: var modifier } when lead.Keyword == Keyword.Create && modifier.Equals("COLUMNSTORE", StringComparison.OrdinalIgnoreCase):
                        continue;
                }
                return false;
            }
            return false;
        }
        finally
        {
            parser.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Whether the DDL statement that began at <paramref name="start"/> changed
    /// temp tables alone — <c>CREATE TABLE #t …</c>, or <c>DROP TABLE [IF
    /// EXISTS]</c> over a list of <c>#</c> / <c>##</c> names. Reads the
    /// statement's leading tokens again and restores the cursor.
    /// </summary>
    private static bool ChangedOnlyTempTables(ParserContext parser, ParserContext.Checkpoint start)
    {
        var end = parser.SaveCheckpoint();
        parser.RestoreCheckpoint(start);
        try
        {
            if (parser.Token is not ReservedKeyword { Keyword: Keyword.Create or Keyword.Drop } lead
                || !parser.MoveNext() || parser.Token is not ReservedKeyword { Keyword: Keyword.Table }
                || !parser.MoveNext())
            {
                return false;
            }
            if (lead.Keyword == Keyword.Create)
                return IsTempName(parser.Token) && !(parser.MoveNext() && parser.Token is Operator { Character: '.' });
            if (parser.Token is ReservedKeyword { Keyword: Keyword.If }
                && (!parser.MoveNext() || parser.Token is not ReservedKeyword { Keyword: Keyword.Exists } || !parser.MoveNext()))
            {
                return false;
            }
            while (IsTempName(parser.Token))
            {
                if (!parser.MoveNext() || parser.Token is not Operator { Character: ',' or '.' } separator)
                    return true;
                if (separator.Character == '.' || !parser.MoveNext())
                    return false;
            }
            return false;
        }
        finally
        {
            parser.RestoreCheckpoint(end);
        }

        static bool IsTempName(Token? token) => token is Name { Span: ['#', ..] };
    }

    /// <summary>
    /// Whether the statement at <paramref name="parser"/>'s cursor is object
    /// DDL or a permission statement — <c>CREATE</c>, <c>ALTER</c>,
    /// <c>DROP</c>, <c>TRUNCATE</c>, <c>UPDATE STATISTICS</c>, <c>GRANT</c>,
    /// <c>DENY</c>, <c>REVOKE</c> — which opens an implicit transaction before
    /// it runs, a missing object's <c>DROP</c> included; the database-level
    /// forms open none (probed 2026-09-28 against SQL Server 2025). Peeks
    /// without moving the cursor.
    /// </summary>
    private static bool OpensImplicitTransactionAsDdl(ParserContext parser)
    {
        if (parser.Token is not ReservedKeyword { Keyword: var lead })
            return false;
        if (lead is Keyword.Grant or Keyword.Deny or Keyword.Revoke or Keyword.Truncate)
            return true;
        if (lead is not (Keyword.Create or Keyword.Alter or Keyword.Drop or Keyword.Update))
            return false;
        var checkpoint = parser.SaveCheckpoint();
        try
        {
            return parser.MoveNext() && (lead == Keyword.Update
                ? parser.Token is ReservedKeyword { Keyword: Keyword.Statistics }
                : parser.Token is not ReservedKeyword { Keyword: Keyword.Database });
        }
        finally
        {
            parser.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// True for an error that ends the whole batch rather than its statement:
    /// a compile error of a statement the batch's compile deferred
    /// (<see cref="IsDeferredCompileError"/>) or any severity-15 error — a
    /// syntax error the compile walk stopped short of, or a run-time one such
    /// as a negative TOP's Msg 127 — the procedure or dynamic SQL it ended
    /// hasn't already contained, an uncaught <c>THROW</c>, or an error
    /// <c>SET XACT_ABORT ON</c> promoted (probed 2026-09-26 against SQL Server
    /// 2025). After a syntax error none of the batch runs on, where resuming
    /// at the next boundary keyword would read the broken statement's tail as
    /// statements of its own.
    /// </summary>
    internal static bool EndsBatch(SimulatedSqlException ex)
        => ((IsDeferredCompileError(ex) || (ex.Class == 15 && !ex.RaisedByRaiserror)) && !ex.EndedCalledBatch) || ex.TerminatesBatch || ex.XactAbortPromoted || ex.IsAttention;

    /// <summary>
    /// Parses a statement's <c>WITH</c> prefix from its keyword, leaving the
    /// cursor on the statement it leads; a recording armed ahead of it
    /// (<see cref="PrepareCtePrefixPlan"/>) is let go if the prefix fails.
    /// </summary>
    private static void ParseCtePrefix(ParserContext context)
    {
        var batch = context.Batch;
        var withToken = context.Token!;
        var beforeCtes = context.SaveCheckpoint();
        try
        {
            ParseCteBindings(context);
            // A SELECT under SET NO_BROWSETABLE is a browse statement, which
            // reads its CTEs flattened: their bodies parse again knowing it.
            if (context.Connection.NoBrowseTable && context.Token is ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' })
            {
                context.RestoreCheckpoint(beforeCtes);
                using var flattenCtes = ParserScope.Enter(ref context.BrowseFlattenCtes, true);
                ParseCteBindings(context);
            }
        }
        catch (SimulatedSqlException)
        {
            DisarmCtePrefixPlan(context, TakeCtePrefixPlan(context));
            throw;
        }
        // No other statement takes one (probed 2026-12-29 against SQL Server 2025).
        switch (context.Token)
        {
            case ReservedKeyword { Keyword: Keyword.Select or Keyword.Insert or Keyword.Update or Keyword.Delete or Keyword.Merge } or Operator { Character: '(' } or null:
                break;
            case ReservedKeyword keyword:
                throw SimulatedSqlException.SyntaxErrorNearKeyword(keyword);
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        batch.BindErrors?.AddCtePrefix(withToken, context.Token);
        context.CtePrefixLeadsSelectStatement = context.Token is ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' };
    }

    private IEnumerable<SimulatedStatementOutcome> DispatchOneStatementCore(BatchContext batch, bool afterUnterminatedStatement, bool atBatchStart)
    {
        var context = batch.Parser;
        var connection = context.Connection;

        // CTE bindings and XMLNAMESPACES declarations live for exactly one
        // statement. Clear at the top of every iteration; a WITH prefix below
        // repopulates.
        context.CteBindings = null;
        context.CtePrefixLeadsSelectStatement = false;
        DisarmCtePrefixPlan(context, TakeCtePrefixPlan(context));
        context.XmlNamespaces = null;
        batch.CurrentStatement.BeginExecution();
        if (connection.PinnedUtcNow is { } pinned)
            batch.CurrentStatement.UtcNow = pinned;
        batch.LastCompiledLine = context.Token is ReservedKeyword { Keyword: Keyword.Goto } or UnquotedString { IsLabelDeclaration: true }
            ? -1
            : batch.CurrentStatement.StartLine;
        if (context.FlagsNonAnsi)
            FlagNonAnsiStatement(batch);

        // WITH prefix applies to the immediately-following SELECT / INSERT /
        // UPDATE / DELETE / MERGE. ParseCteBindings sets context.CteBindings
        // and advances the cursor to the dispatched statement's leading
        // keyword; the switch below runs unchanged.
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            if (afterUnterminatedStatement)
                throw SimulatedSqlException.CteRequiresPrecedingSemicolon();
            // A statement replaying its cached plan leaves its prefix unparsed,
            // the cursor already on the statement's keyword.
            if (this.PrepareCtePrefixPlan(context))
                ParseCtePrefix(context);
        }

        // Inside a module body a query or DML statement binds its unqualified
        // names through the module's schema, while DDL, EXEC and the
        // permission statements resolve as the caller does (probed 2026-10-04
        // against SQL Server 2025; see BatchContext.ModuleSchema).
        if (batch.ModuleSchema is not null)
        {
            batch.SuspendsModuleSchema = context.Token is ReservedKeyword
            {
                Keyword: Keyword.Create or Keyword.Alter or Keyword.Drop or Keyword.Truncate or Keyword.Exec or Keyword.Execute
                    or Keyword.Grant or Keyword.Deny or Keyword.Revoke or Keyword.Dbcc,
            } || (context.Token is ReservedKeyword { Keyword: Keyword.Update } && OpensUpdateStatistics(context));
        }

        // A doomed transaction refuses object DDL with Msg 3930 the way it
        // refuses DML (probe-confirmed for CREATE TABLE). DML takes the check
        // inside RunMutation, which is where it can see whether the statement
        // reached a write; DDL writes unconditionally, so the leading keyword
        // is enough. A module's body, the rest of its batch, goes with it, and
        // a DROP ends the batch and the transaction where the rest leave both
        // (probed 2026-12-29 against SQL Server 2025).
        if (!batch.IsSkipping
            && context.Token is ReservedKeyword { Keyword: (Keyword.Create or Keyword.Alter or Keyword.Drop or Keyword.Truncate) and var ddl })
        {
            try
            {
                RejectWriteInDoomedTransaction(connection);
            }
            catch (SimulatedSqlException refused)
            {
                refused.AbortsAsUnderXactAbort = ddl == Keyword.Drop;
                if (ddl is Keyword.Create or Keyword.Alter && PeekAfterLead(context) is ReservedKeyword { Keyword: Keyword.View or Keyword.Proc or Keyword.Procedure or Keyword.Function or Keyword.Trigger or Keyword.Or })
                {
                    while (context.Token is not null)
                        context.MoveNextOptional();
                }
                throw;
            }
        }

        if (connection.FmtOnly && !batch.IsSkipping)
        {
            var treatment = TreatmentUnderFmtOnly(context, atBatchStart);
            if (connection.DescribedPaths is { } paths)
            {
                treatment = FollowPaths(batch, paths, treatment);
                if (treatment == FmtOnlyTreatment.Describe)
                {
                    DescribeOnPaths(batch, paths);
                    yield break;
                }
                if (treatment == FmtOnlyTreatment.Walk && context.Token is Name or AtPrefixedString or ReservedKeyword { Keyword: Keyword.Exec or Keyword.Execute })
                {
                    foreach (var o in this.CallOnPaths(batch, paths, implicitExec: context.Token is not ReservedKeyword))
                        yield return o;
                    yield break;
                }
            }
            switch (treatment)
            {
                case FmtOnlyTreatment.Describe:
                    if (RunUnderFmtOnly(batch) is { } described)
                        yield return described;
                    yield break;
                case FmtOnlyTreatment.PassOver:
                    batch.SkipModeFlag = true;
                    try
                    {
                        foreach (var o in this.DispatchOneStatementCore(batch, afterUnterminatedStatement, atBatchStart))
                            yield return o;
                    }
                    finally
                    {
                        batch.SkipModeFlag = false;
                    }
                    yield break;
            }
        }

        // DBCC, BACKUP and RESTORE are audited as they start, whatever their
        // outcome (probed 2026-10-17 against SQL Server 2025: a DBCC CHECKIDENT
        // refused with Msg 7997 records succeeded = 1).
        if (this.RunningAudits is not null && !batch.IsSkipping && context.Token is ReservedKeyword { Keyword: Keyword.Dbcc or Keyword.Backup or Keyword.Restore })
            Audit.AuditSites.StatementStarting(context);

        SimulatedStatementOutcome? outcome;
        int? rowCount = null;
        var ddlStart = context.SaveCheckpoint();
        switch (context.Token)
        {
            // A query expression written in parentheses is a SELECT statement
            // too, `(SELECT 1) UNION (SELECT 2)` (probed 2026-09-26).
            case ReservedKeyword { Keyword: Keyword.Select }:
            case Operator { Character: '(' }:
                if (batch.StatementNesting + SelectStatementNestingCost > MaxStatementNesting)
                    throw SimulatedSqlException.StatementNestedTooDeeply();
                var selectStart = context.Token.StartIndex;
                outcome = this.RunSelectStatement(batch, out var cutShort);
                // A query run under a query notification request subscribes.
                if (connection.PendingQueryNotification is { } notification && !batch.IsSkipping && cutShort is null)
                    this.SubscribeQuery(batch, notification, context.Command.SentText[selectStart..(context.Token?.StartIndex ?? context.Command.SentText.Length)]);
                if (outcome is not null)
                    yield return outcome;
                if (cutShort is not null)
                    ExceptionDispatchInfo.Throw(cutShort);
                break;

            case ReservedKeyword { Keyword: Keyword.Insert } when context.Command.BulkLoad is { } bulkLoad:
                if (this.RunInsertBulkStatement(context, bulkLoad) is { } loaded)
                {
                    connection.LastStatementRowCount = loaded.RecordsAffected;
                    yield return loaded;
                }
                break;

            case ReservedKeyword { Keyword: Keyword.Insert }:
                outcome = this.RunDmlStatement(context, ParseInsert);
                if (!batch.IsSkipping)
                {
                    connection.LastStatementRowCount = outcome.RecordsAffected;
                    yield return outcome;
                    if (TakeCutShortWrite(batch) is { } cutShortWrite)
                        ExceptionDispatchInfo.Throw(cutShortWrite);
                }
                break;

            case ReservedKeyword { Keyword: Keyword.Merge }:
                outcome = this.RunDmlStatement(context, ParseMerge);
                if (!batch.IsSkipping)
                {
                    connection.LastStatementRowCount = outcome.RecordsAffected;
                    yield return outcome;
                    if (TakeCutShortWrite(batch) is { } cutShortWrite)
                        ExceptionDispatchInfo.Throw(cutShortWrite);
                }
                // Real SQL Server requires `;` after MERGE (Msg 10713) —
                // the only statement family with a mandatory terminator, and it
                // fires even when MERGE is the last statement in the batch
                // (probe-confirmed against SQL Server 2025: a bare MERGE with no
                // trailing `;` at end-of-batch still raises 10713). Check before
                // normalization so the cursor is still on the parser's lookahead
                // position. The check runs even in skip mode — the grammar
                // requirement is independent of execution.
                if (context.Token is not Operator { Character: ';' })
                    throw SimulatedSqlException.MergeMustBeTerminated();
                break;

            case ReservedKeyword { Keyword: Keyword.Update } when IsUpdateStatistics(context):
                _ = TryParseUpdateStatistics(context);
                rowCount = 0;
                // NORECOMPUTE surfaces in sys.stats.
                if (!batch.IsSkipping)
                    this.CatalogRows.Invalidate();
                break;

            case ReservedKeyword { Keyword: Keyword.Update }:
                outcome = this.RunDmlStatement(context, ParseUpdate);
                if (!batch.IsSkipping)
                {
                    connection.LastStatementRowCount = outcome.RecordsAffected;
                    yield return outcome;
                    if (TakeCutShortWrite(batch) is { } cutShortWrite)
                        ExceptionDispatchInfo.Throw(cutShortWrite);
                }
                break;

            case ReservedKeyword { Keyword: Keyword.Delete }:
                outcome = this.RunDmlStatement(context, ParseDelete);
                if (!batch.IsSkipping)
                {
                    connection.LastStatementRowCount = outcome.RecordsAffected;
                    yield return outcome;
                    if (TakeCutShortWrite(batch) is { } cutShortWrite)
                        ExceptionDispatchInfo.Throw(cutShortWrite);
                }
                break;

            case ReservedKeyword { Keyword: Keyword.If }:
                foreach (var o in ParseIfStatement(batch))
                    yield return o;
                // The branch leaves @@ERROR as its last statement set it, and
                // the condition of one that takes none at 0.
                batch.CurrentStatement.SuppressErrorReset = true;
                batch.LastCompiledLine = -1;
                break;

            case ReservedKeyword { Keyword: Keyword.While }:
                foreach (var o in ParseWhileStatement(batch))
                    yield return o;
                batch.CurrentStatement.SuppressErrorReset = true;
                batch.LastCompiledLine = -1;
                // FIPS_FLAGGER flags a WHILE once its body is read, at the line
                // the parser reads on at, naming line -1 (probed 2026-10-17
                // against SQL Server 2025).
                if (context.FlagsNonAnsi && (context.Token ?? context.LastToken) is { } past)
                    batch.FlagNonAnsi(context.PreviousTokenEnd * 2L, SimulatedSqlException.FipsNonAnsiWarning(batch, 1021, 1, "statement", "WHILE", past.LineNumber, textLine: -1));
                break;

            case ReservedKeyword { Keyword: Keyword.Break }:
                ParseBreakStatement(batch);
                break;

            case ReservedKeyword { Keyword: Keyword.Continue }:
                ParseContinueStatement(batch);
                break;

            case ReservedKeyword { Keyword: Keyword.Return }:
                {
                    // RETURN is a statement of its own for @@ROWCOUNT, counting
                    // one row when it carries a procedure's return status and
                    // none when bare, which is what the caller reads after
                    // the procedure (probed 2026-09-28 against SQL Server
                    // 2025); a function's body returns into its caller's
                    // statement instead. Read the skip state first: the RETURN
                    // itself starts skipping.
                    var returnRuns = !batch.IsSkipping;
                    var carriesStatus = ParseReturnStatement(batch);
                    // A procedure's RETURN of a value is a SELECT-kind
                    // statement counting one row (probed 2026-09-28 against
                    // SQL Server 2025).
                    if (carriesStatus)
                    {
                        batch.CurrentStatement.DoneKind = StatementDoneKind.Select;
                        batch.CurrentStatement.DoneCount = 1;
                    }
                    if (returnRuns && batch.UdfFrame is null && !batch.CalledFunctionBody)
                        connection.LastStatementRowCount = carriesStatus ? 1 : 0;
                }
                break;

            case ReservedKeyword { Keyword: Keyword.Exec or Keyword.Execute }:
                foreach (var o in ParseExec(batch))
                    yield return o;
                break;

            case ReservedKeyword { Keyword: Keyword.Reconfigure }:
                ParseReconfigureStatement(batch);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.Revert }:
                RevertStatement(batch);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.SetUser }:
                SetUserStatement(batch);
                rowCount = 0;
                break;

            // The conversation statements, ahead of the BEGIN / END / WAITFOR
            // arms and the implicit EXEC a leading word reads as.
            case UnquotedString or ReservedKeyword { Keyword: Keyword.Begin or Keyword.End or Keyword.WaitFor } when BrokerStatementAt(context) is not BrokerStatement.None and var brokerStatement:
                outcome = RunBrokerStatement(context, brokerStatement);
                if (!batch.IsSkipping)
                {
                    connection.LastStatementRowCount = outcome.RecordsAffected;
                    yield return outcome;
                }
                break;

            // THROW follows a `;`, opens its block or is an IF / ELSE / WHILE
            // body: after another statement it is Msg 102 at it (probed
            // 2026-10-21 against SQL Server 2025: `PRINT 1 THROW 50001, 'x', 1`
            // and `END THROW …` are near 'throw').
            case UnquotedString { ContextualKeyword: ContextualKeyword.Throw } when afterUnterminatedStatement:
                throw SimulatedSqlException.SyntaxErrorNear(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Throw }:
                ParseThrowStatement(batch);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.Goto }:
                ParseGotoStatement(batch);
                break;

            case UnquotedString when IsLabelDeclaration(context):
                ParseLabelDeclaration(context);
                break;

            case ReservedKeyword { Keyword: Keyword.Print }:
                ParsePrintStatement(batch);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.RaisError }:
                ParseRaiserrorStatement(batch);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.WaitFor }:
                ParseWaitForStatement(batch);
                rowCount = 0;
                break;

            // The text-pointer statements stop on their own last token.
            case ReservedKeyword { Keyword: Keyword.ReadText }:
                {
                    var readText = ParseReadTextStatement(batch);
                    context.MoveNextOptional();
                    if (readText is not null)
                    {
                        connection.LastStatementRowCount = 1;
                        yield return readText;
                    }
                }
                break;

            case ReservedKeyword { Keyword: Keyword.Bulk }:
                foreach (var bulkOutcome in this.RunBulkInsertStatement(batch))
                    yield return bulkOutcome;
                break;

            case ReservedKeyword { Keyword: Keyword.WriteText }:
                outcome = RunMutation(context, ParseWriteTextStatement);
                context.MoveNextOptional();
                if (outcome is SimulatedBulkTextRequest writeTextWaits)
                    yield return writeTextWaits;
                else
                    rowCount = outcome.RecordsAffected;
                break;

            case ReservedKeyword { Keyword: Keyword.UpdateText }:
                outcome = RunMutation(context, ParseUpdateTextStatement);
                context.MoveNextOptional();
                if (outcome is SimulatedBulkTextRequest updateTextWaits)
                    yield return updateTextWaits;
                else
                    rowCount = outcome.RecordsAffected;
                break;

            case ReservedKeyword { Keyword: Keyword.Truncate }:
                ParseTruncateStatement(batch);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.Use }:
                ParseUseStatement(batch);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.Begin }:
                // Peek the token after BEGIN to disambiguate transaction-start
                // (BEGIN TRAN / BEGIN TRANSACTION / BEGIN DISTRIBUTED TRAN) from
                // BEGIN TRY and BEGIN ATOMIC from a compound
                // statement block (BEGIN … END). The transaction case restores
                // and re-parses via TryParseBeginTransaction so its existing
                // BEGIN-consuming flow stays untouched.
                {
                    RefuseUnbuiltStatement(context, verb: null);
                    var checkpoint = context.SaveCheckpoint();
                    context.MoveNextRequired();
                    var afterBegin = context.Token;
                    context.RestoreCheckpoint(checkpoint);
                    switch (afterBegin)
                    {
                        case ReservedKeyword { Keyword: Keyword.Tran or Keyword.Transaction or Keyword.Distributed }:
                            if (TryParseBeginTransaction(context))
                                rowCount = 0;
                            break;
                        case UnquotedString { ContextualKeyword: ContextualKeyword.Try }:
                            foreach (var o in ParseTryCatch(batch))
                                yield return o;
                            batch.LastCompiledLine = -1;
                            break;
                        case UnquotedString { ContextualKeyword: ContextualKeyword.Catch }:
                            // A CATCH block opening where a statement belongs —
                            // at batch start, or inside a TRY body that never
                            // reached END TRY — is Msg 102 naming its BEGIN
                            // (probed 2026-09-25 against SQL Server 2025).
                            throw SimulatedSqlException.SyntaxErrorNear(context.Token);
                        case UnquotedString { ContextualKeyword: ContextualKeyword.Atomic }:
                            foreach (var o in ParseBeginAtomicBlock(batch))
                                yield return o;
                            rowCount = 0;
                            break;
                        default:
                            // A block leaves @@ROWCOUNT as its last statement
                            // set it (probed 2026-09-26 against SQL Server 2025),
                            // and @@ERROR likewise (probed 2026-10-04).
                            foreach (var o in ParseBeginBlock(batch))
                                yield return o;
                            batch.CurrentStatement.SuppressErrorReset = true;
                            break;
                    }
                    break;
                }

            case ReservedKeyword { Keyword: Keyword.Dbcc } when TryParseShrink(context, batch, out var shrinkOutcomes):
                // SHRINK* and SHOW_STATISTICS leave @@ROWCOUNT alone (probed
                // 2026-09-28 against SQL Server 2025).
                foreach (var o in shrinkOutcomes)
                    yield return o;
                break;

            case ReservedKeyword { Keyword: Keyword.Dbcc } when TryParseShowStatistics(context, batch, out var statisticsOutcomes):
                foreach (var o in statisticsOutcomes)
                    yield return o;
                break;

            case ReservedKeyword { Keyword: Keyword.Dbcc } when TryParseCheckIdent(context, batch, out _):
                break;

            case ReservedKeyword { Keyword: Keyword.Dbcc } when TryParseInputBuffer(context, batch, out outcome, out var completion):
                // The row, then Msg 2528 after it, as real sends them.
                if (!batch.IsSkipping)
                {
                    connection.LastStatementRowCount = 1;
                    List<SimulatedStatementOutcome> produced = [outcome!];
                    if (completion is not null)
                        AfterDbccRows(batch, produced, completion);
                    foreach (var o in produced)
                        yield return o;
                }
                break;

            case ReservedKeyword { Keyword: Keyword.Dbcc }:
                foreach (var dbccOutcome in ParseDbccCommand(context, batch))
                    yield return dbccOutcome;
                break;

            case ReservedKeyword { Keyword: Keyword.Checkpoint } when ParseCheckpoint(context, batch):
                break;

            case ReservedKeyword { Keyword: Keyword.Kill } when ParseKill(context, batch):
                break;

            case ReservedKeyword { Keyword: Keyword.Backup } when this.ParseBackup(context, batch):
                break;

            case ReservedKeyword { Keyword: Keyword.Restore } when this.TryParseRestoreInformation(context, batch, out var restoreOutcomes):
                foreach (var o in restoreOutcomes)
                    yield return o;
                break;

            case ReservedKeyword { Keyword: Keyword.Restore } when this.ParseRestore(context, batch):
                break;

            case ReservedKeyword { Keyword: Keyword.Shutdown } when ParseShutdown(context, batch):
                break;

            case ReservedKeyword { Keyword: Keyword.Create } when TryParseCreate(context):
            case ReservedKeyword { Keyword: Keyword.Drop } when TryParseDrop(context):
            case ReservedKeyword { Keyword: Keyword.Alter } when TryParseAlter(context):
                batch.WalkMetDdl |= batch.CompilingForRun;
                // DDL invalidates every cached plan parsed under the prior
                // schema version. Skip-mode statements don't actually execute
                // the DDL (their parse-only walk has no schema effect), so the
                // bump is gated on !IsSkipping.
                rowCount = 0;
                if (!batch.IsSkipping)
                {
                    // Creating or dropping a temp table moves nothing cached:
                    // no plan holds one (HasSessionScopedReference), no compile
                    // that named one is remembered (ResolvedTempTable), and no
                    // cached catalog rowset lists one, tempdb's views reading
                    // through their generators. Bumping for it would stale
                    // every session's plans whenever any session churns one.
                    if (!ChangedOnlyTempTables(context, ddlStart))
                        BumpSchemaVersion();
                    if (connection.CurrentTransaction is { } ddlTransaction)
                    {
                        lock (ddlTransaction.CatalogChanges)
                            _ = ddlTransaction.CatalogChanges.Add(connection.CurrentDatabase);
                    }
                }
                break;

            case ReservedKeyword { Keyword: Keyword.Commit } when TryParseCommit(context):
            case ReservedKeyword { Keyword: Keyword.Save } when TryParseSavepoint(context):
            case ReservedKeyword { Keyword: Keyword.Rollback } when TryParseRollbackTransaction(context):
            case ReservedKeyword { Keyword: Keyword.Grant } when TryParseGrantRevokeDeny(context, PermissionStatementKind.Grant):
            case ReservedKeyword { Keyword: Keyword.Revoke } when TryParseGrantRevokeDeny(context, PermissionStatementKind.Revoke):
            case ReservedKeyword { Keyword: Keyword.Deny } when TryParseGrantRevokeDeny(context, PermissionStatementKind.Deny):
                rowCount = 0;
                break;
            case UnquotedString { ContextualKeyword: ContextualKeyword.Disable } when PastLastToken(context, TryParseEnableOrDisableTrigger(context, disable: true)):
            case UnquotedString { ContextualKeyword: ContextualKeyword.Enable } when PastLastToken(context, TryParseEnableOrDisableTrigger(context, disable: false)):
                rowCount = 0;
                // A trigger's is_disabled surfaces in sys.triggers.
                if (!batch.IsSkipping)
                    this.CatalogRows.Invalidate();
                break;
            case ReservedKeyword { Keyword: Keyword.Set } when TryParseSet(context, out var assignsVariable):
                // SET @v = expr sets @@ROWCOUNT to 1; setting a session option
                // (NOCOUNT, ANSI_NULLS, LANGUAGE, ROWCOUNT, …) resets it to 0
                // (probed 2026-09-24 against SQL Server 2025).
                rowCount = assignsVariable ? 1 : 0;
                break;
            case ReservedKeyword { Keyword: Keyword.Declare }:
                {
                    // Cursor declaration (`DECLARE <name> CURSOR …`) is the
                    // only DECLARE form whose first token after the keyword
                    // isn't an `@`-prefixed variable name. Peek to route.
                    var declCheckpoint = context.SaveCheckpoint();
                    context.MoveNextRequired();
                    var isCursorDeclaration = context.Token is not AtPrefixedString;
                    context.RestoreCheckpoint(declCheckpoint);
                    if (isCursorDeclaration)
                    {
                        ParseDeclareCursor(batch);
                        rowCount = 0;
                    }
                    else
                    {
                        // No initializer → @@ROWCOUNT and @@ERROR both
                        // preserved (probe-confirmed; @@ERROR probed 2026-09-24).
                        if (TryParseDeclare(context) is int n)
                        {
                            rowCount = n;
                        }
                        else
                        {
                            batch.CurrentStatement.SuppressErrorReset = true;
                        }
                    }
                }
                break;

            case ReservedKeyword { Keyword: Keyword.Add } when FollowedByWords(context, "SENSITIVITY", "CLASSIFICATION"):
                ParseAddSensitivityClassification(context);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.Open }:
                RefuseUnbuiltStatement(context, verb: null);
                if (FollowedByWords(context, "MASTER", "KEY"))
                    ParseOpenMasterKey(context);
                else if (FollowedByWords(context, "SYMMETRIC", "KEY"))
                    ParseOpenSymmetricKey(context);
                else
                    ParseOpenCursor(batch);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.Fetch }:
                foreach (var o in ParseFetchCursor(batch))
                    yield return o;
                break;

            case ReservedKeyword { Keyword: Keyword.Close }:
                RefuseUnbuiltStatement(context, verb: null);
                if (FollowedByWords(context, "MASTER", "KEY"))
                    ParseCloseMasterKey(context);
                else if (FollowedByWords(context, "SYMMETRIC", "KEY") || FollowedByWords(context, "ALL", "SYMMETRIC"))
                    ParseCloseSymmetricKey(context);
                else
                    ParseCloseCursor(batch);
                rowCount = 0;
                break;

            case ReservedKeyword { Keyword: Keyword.Deallocate }:
                ParseDeallocateCursor(batch);
                rowCount = 0;
                break;

            // Bare object name at batch start → implicit EXECUTE (the form
            // mssql-jdbc's `getTypeInfo` sends: `sp_datatype_info_100 0, 3`
            // with no EXEC keyword). Routed through the same EXEC path so RPC
            // and text execution stay identical. Anywhere but the first
            // statement, a leading identifier stays Msg 102 (real's rule).
            // A variable naming the procedure takes the implicit form too, so
            // a batch opening `@p 1` runs `EXEC @p 1` and an undeclared one is
            // Msg 137 (probed 2026-09-25 against SQL Server 2025).
            case Name or AtPrefixedString when atBatchStart:
                RefuseUnbuiltStatement(context, verb: null);
                foreach (var o in ParseExec(batch, implicitExec: true))
                    yield return o;
                break;

            // A stray END is named as a plain token, where any other keyword
            // opening a statement is Msg 156 (probed 2026-09-24 against SQL
            // Server 2025).
            case ReservedKeyword { Keyword: Keyword.End } strayEnd:
                RefuseUnbuiltStatement(context, verb: null);
                throw SimulatedSqlException.SyntaxErrorNear(strayEnd);

            // The statements before a string or comment the batch ends inside
            // parsed whole, so the lexer's error is the report — unless a
            // BEGIN still waits for its END (probed 2026-10-15 against SQL
            // Server 2025: `begin select 1 'x` adds the Msg 102).
            case UnterminatedToken unterminated:
                throw batch.BlockDepth > 0 ? unterminated.WithSyntaxError : unterminated.Alone;

            default:
                RefuseUnbuiltStatement(context, verb: null);
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }

        // @@ROWCOUNT as the statement leaves it, for the arms that name it in
        // rowCount; an arm yielding its own outcome sets it ahead of that
        // yield, and a skipped statement leaves it alone.
        if (rowCount is { } count && !batch.IsSkipping)
            connection.LastStatementRowCount = count;

        // Every statement parser stops at its first unconsumed token, so a
        // token there that begins no statement is input the statement didn't
        // take: Msg 102 at it, as real reports it. A label begins the next
        // statement as a keyword does (probed 2026-09-28 against SQL Server
        // 2025: `DECLARE @i int = 0` and `GOTO l` each run on into a label on
        // the next line). A statement that ended the batch, jumped or
        // returned out of a block leaves the cursor wherever that happened.
        if (!EndsStatement(context.Token) && !IsLabelDeclaration(context)
            && !batch.BatchAborted && batch.PendingGotoLabel is null && !batch.ReturnSignaled)
        {
            throw Selection.IsBareTableHintWord(context.Token)
                ? SimulatedSqlException.TableHintNeedsWithKeyword(context.Token!.Source)
                : SimulatedSqlException.SyntaxErrorNear(context);
        }
    }

    /// <summary>
    /// Runs a <c>SELECT</c> statement: parses it, runs it and materializes its
    /// rows — or, past what real gets ahead of its client, their first window,
    /// leaving the rest to <see cref="StatementContext.StreamingResult"/> — and
    /// joins it to the batch's plan-cache candidates. Returns what the
    /// statement sends — null for none — and in <paramref name="cutShort"/>
    /// the error a row raised after the rows ahead of it, which the caller
    /// throws once it has sent them.
    /// </summary>
    private SimulatedStatementOutcome? RunSelectStatement(BatchContext batch, out SimulatedSqlException? cutShort)
    {
        var context = batch.Parser;
        var connection = batch.Connection;
        SimulatedStatementOutcome outcome;
        cutShort = null;
        var statementStart = context.SaveCheckpoint();
        context.ForBrowseSeen = false;
        // A statement plan replays where the parse would have run (see
        // StatementPlanEntry); otherwise the statement parses, recording its
        // plan when it may be cached and has none yet — under a WITH prefix,
        // filed where the prefix starts and recorded from there.
        var cachesPlan = MayCacheStatementPlan(context);
        var prefix = TakeCtePrefixPlan(context);
        if (!cachesPlan)
            DisarmCtePrefixPlan(context, prefix);
        var entry = !cachesPlan ? null : prefix is null ? this.CurrentStatementPlan(context, statementStart) : prefix.Entry;
        Selection selection;
        ReplayedLock[]? replayLocks;
        if (entry is { Query: { } cached } && this.ReplaysSelectParse(context, entry, statementStart))
        {
            selection = cached;
            replayLocks = entry.Locks;
        }
        else if (batch.IsSkipping && batch.CompilingForRun && prefix is null && this.TryParseQueryForRun(batch, statementStart) is { } forRun)
        {
            selection = forRun;
            replayLocks = null;
        }
        else
        {
            // A plan the prefix found that doesn't replay parses as a statement
            // the cache keeps nothing of.
            if (prefix is { Recording: null })
            {
                ParseSkippedCtePrefix(context, prefix);
                statementStart = context.SaveCheckpoint();
            }
            selection = this.ParseSelectStatementRecording(batch, statementStart, cachesPlan && entry is null, out replayLocks, cachesPlan ? prefix : null);
        }
        // A value literal or a name left dangling after a complete
        // SELECT is always unconsumed trailing input — real SQL
        // Server raises Msg 102 rather than silently ignoring it
        // (the non-T-SQL `SELECT id FROM t LIMIT 2` parses `LIMIT`
        // as the source's alias and leaves `2` dangling;
        // `FROM t a hash` leaves `hash`, probed 2026-09-24). A
        // well-formed SELECT never ends on one, nor on a comma
        // (`SELECT 1 WHERE 1 IN (NULL), 2` is near ',', probed
        // 2026-09-26), nor on an AS (`(SELECT 1) AS q` is near the
        // keyword 'as', probed 2026-09-30), nor on a closing paren
        // (`(SELECT 1))` and a CTE-led `… FROM c)` are near ')', probed
        // 2026-10-01); any other token is left to the dispatch loop's
        // trailing-token check.
        if (context.Token is (Numeric or Literal or Name or Operator { Character: ',' or ')' } or ReservedKeyword { Keyword: Keyword.As }) and not UnquotedString { IsLabelDeclaration: true })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (!batch.IsSkipping)
            PermissionEnforcement.CheckReadSources(batch, selection.ReferencedSecurables, selection.ReadColumnsByObject);
        batch.CurrentStatement.SendsRows = selection.IntoTarget is null && !selection.IsAssignmentOnly;
        // Inside a function body real splits the SELECT three ways:
        // an assignment-only SELECT is legal, SELECT … INTO is a
        // side-effecting operator of its own, and anything else
        // would send rows to the client.
        if (batch.FunctionBodyShape is not null)
        {
            // A temporary destination is Msg 2772 in place of the operator
            // (probed 2026-10-04 against SQL Server 2025).
            if (selection.IntoTarget is { } into && (BatchContext.IsLocalTempName(into.Leaf) || BatchContext.IsGlobalTempName(into.Leaf)))
                FunctionBodyShape.NoteRefusal(batch, SimulatedSqlException.TemporaryTableInFunction(), batch.CurrentStatement.StartLine);
            else if (selection.IntoTarget is not null)
                FunctionBodyShape.NoteSideEffect(batch, "SELECT INTO", FunctionBodyShape.StatementOperatorState);
            else if (!selection.IsAssignmentOnly)
                FunctionBodyShape.NoteClientSelect(batch);
        }
        if (selection.IntoTarget is not null)
        {
            // In skip mode it returns SimulatedNonQuery(0) without touching
            // the heap.
            // The statement's DONE names it as a SELECT INTO, the one a caught
            // failure closes it with too — counting 0 (probed 2026-10-06
            // against SQL Server 2025).
            batch.CurrentStatement.DoneKind = StatementDoneKind.SelectInto;
            outcome = RunSelectInto(context, selection);
            outcome.DoneKind = StatementDoneKind.SelectInto;
            if (!batch.IsSkipping)
            {
                connection.LastStatementRowCount = outcome.RecordsAffected;
                return outcome;
            }
            return null;
        }
        if (batch.IsSkipping)
        {
            // An assignment counts the rows it reads, which a walk under
            // NOEXEC frames as 0 (probed 2026-10-06 against SQL Server 2025).
            if (selection.IsAssignmentOnly)
                batch.CurrentStatement.DoneCount = 0;
            return null;
        }
        var insertExecTarget = !selection.IsAssignmentOnly && connection.InsertExecTarget is { TakesRows: true } taking ? taking : null;
        if (insertExecTarget is not null)
            RequireInsertExecAssignable(selection, insertExecTarget, batch);
        // Inside an EXECUTE … WITH RESULT SETS the statement sends its set
        // through the contract: a set it can't claim fails it before it sends
        // anything, and its rows convert as it produces them.
        var resultSetClaims = batch.ResultSetsSink is { } resultSetsSink && !selection.IsAssignmentOnly
            ? ClaimResultSet(resultSetsSink, selection.Schema)
            : null;
        // Materialize rows up-front so @@ROWCOUNT reflects the
        // statement's full row count for the next statement in
        // the same batch (real SQL Server runs server-side and
        // sets @@ROWCOUNT on completion; the simulator
        // materializes to mirror that). The rows are held in
        // whichever form the plan produced — a projecting SELECT's
        // SqlValue rows travel to the reader as they are.
        // SET ROWCOUNT caps what the statement returns, including
        // the rows a `SELECT @v = …` assignment walks
        // (probe-confirmed: the assignment keeps the value from the
        // last row inside the cap, and @@ROWCOUNT reads the cap).
        // A row that raises ends the statement, but real has sent
        // the column metadata and the rows before it by then, so
        // they go out ahead of the error (see EndedByError) — an
        // empty result set when the plan failed before its first.
        SimulatedSqlResultSet? executed = null;
        int rowCount;
        ResultStream? stream = null;
        try
        {
            executed = DataMasking.ForClient(selection.Execute(batch), selection.ColumnMasks, batch).WithRowCountLimit(connection.RowCountLimit);
            if (resultSetClaims is not null)
                executed = SendThroughResultSets(executed, resultSetClaims, batch.ResultSetsSink!);
            insertExecTarget?.Take(executed, connection);
            // A result larger than real gets ahead of its client goes out as the
            // client reads it, the statement holding its position meanwhile;
            // one that fits is produced whole, as it would be anyway.
            if (StreamsRows(batch, selection))
                stream = executed.BeginStreaming(batch.CurrentStatement, batch.Connection);
            rowCount = stream is not null ? 0 : selection.IsAssignmentOnly ? executed.DrainRows() : executed.MaterializeRows();
            if (selection.CountsForClauseSourceRows)
            {
                if (stream is null)
                    rowCount = executed.ReportedRowCount = batch.CurrentStatement.ForClauseSourceRows;
                else
                    stream.CountsForClauseSourceRows = true;
            }
        }
        catch (SimulatedSqlException error) when (!selection.IsAssignmentOnly)
        {
            cutShort = error;
            rowCount = 0;
            executed ??= new SimulatedSqlResultSet(selection.Schema, selection.ColumnNames, new List<byte[]>())
            {
                ColumnNullability = selection.ColumnNullability,
                ColumnReportsNumeric = selection.ColumnReportsNumeric,
                ColumnAliasTypes = selection.ColumnAliasTypes,
                ColumnIdentitySources = selection.ColumnIdentitySources,
                ColumnWireFlags = selection.ColumnWireFlags,
                HiddenColumnCount = selection.HiddenColumnCount,
                Browse = selection.Browse,
                OrderColumns = selection.OrderColumns,
                ColumnMasks = selection.ColumnMasks,
            };
            executed.EndedByError = true;
            executed.ErrorCaught = CaughtByTryFrame(batch, error);
        }
        // A streamed statement settles its count once its last row is out.
        if (stream is null)
            connection.LastStatementRowCount = rowCount;
        else
            batch.CurrentStatement.StreamingResult = stream;
        outcome = selection.IsAssignmentOnly
            ? new SimulatedNonQuery(rowCount, countsRowsReturned: true)
            : executed;

        // Plan-cache accumulation and promotion, inline before the
        // dispatch yields the outcome. Gates: top-level (BlockDepth == 0 → not inside
        // IF / WHILE / BEGIN…END / TRY/CATCH); shape (not
        // assignment-only — those yield NonQuery and aren't worth
        // caching); no session-scoped table reference.
        //
        // A qualifying SELECT joins the batch's candidate
        // sequence; the batch is promoted at the LAST statement,
        // which is the one that finds nothing but separators left.
        // Comparing the sequence's length against the count of
        // top-level statements dispatched is what proves no other
        // statement kind ran: the loop counts this statement only
        // after its dispatch returns, hence the +1.
        if (batch.BlockDepth == 0
            && !selection.IsAssignmentOnly
            && !batch.HasSessionScopedReference)
        {
            (batch.PlanCacheSequence ??= []).Add(selection);
            (batch.PlanCacheSequenceLocks ??= []).Add(replayLocks ?? []);
            (batch.PlanCacheSequenceSpans ??= []).Add((batch.CurrentStatement.StartIndex, context.PreviousTokenEnd, batch.CurrentStatement.StartLine));
            if (batch.PlanCacheSequence.Count == batch.TopLevelStatementsDispatched + 1
                && IsAtEndOfBatch(context))
            {
                TryPromoteSelectionsToPlanCache(batch);
            }
        }
        return outcome;
    }

    /// <summary>
    /// Whether <paramref name="selection"/>, a statement-level <c>SELECT</c>,
    /// sends its rows as its client reads them (see <see cref="ResultStream"/>):
    /// one of a command whose consumer reads that way, whose outcomes reach
    /// that consumer as they are produced — every statement enclosing it
    /// streams — and that sends rows to it rather than to a variable, a
    /// <c>FOR XML</c> / <c>FOR JSON</c> document or an <c>INSERT … EXEC</c>.
    /// Each of a session's MARS requests may hold one suspended, what it holds
    /// parked with the request while another runs
    /// (<see cref="SimulatedDbConnection.ResumeRequest"/>).
    /// </summary>
    private static bool StreamsRows(BatchContext batch, Selection selection) =>
        batch.StreamsResultRows
        && batch.StreamingFrames == batch.FramedStatementDepth - 1
        && !selection.IsAssignmentOnly
        && !batch.CurrentStatement.SendsWhole
        && batch.BindErrors is null
        && !batch.CreateTimeBinding
        && batch.Connection.InsertExecTarget is null;

    /// <summary>A statement's lifecycle as its own thread runs it (see <see cref="RunsOnItsOwnThread"/>).</summary>
    private sealed class StatementLifecycleBox(StatementLifecycle lifecycle)
    {
        public StatementLifecycle Lifecycle = lifecycle;
    }

    /// <summary>How many statements have run on a thread of their own (<see cref="RunsOnItsOwnThread"/>).</summary>
    internal long StatementThreadRuns;

    /// <summary>The run of a statement on its own thread, over its boxed lifecycle.</summary>
    private Action RunBoxed(StatementLifecycleBox box, BatchContext batch, List<SimulatedStatementOutcome> outcomes, bool afterUnterminatedStatement, bool atBatchStart) =>
        () => box.Lifecycle.Run(this, batch, outcomes, afterUnterminatedStatement, atBatchStart);

    /// <summary>
    /// Whether the statement at the cursor runs on a thread of its own
    /// (<see cref="StatementCoroutine"/>), so what a trigger it fires sends
    /// goes out as the trigger produces it, as real sends it: a DML statement
    /// of a batch whose consumer reads rows as they are produced, at a level
    /// whose outcomes reach that consumer (as <see cref="StreamsRows"/>
    /// judges a <c>SELECT</c>), in a database with a DML trigger, outside a
    /// trigger's own statements and without the <c>STATISTICS</c> reports a
    /// trigger body's compile would have to go ahead of — and only while some
    /// trigger may send rows (<see cref="SomeTriggerMaySendRows"/>), and then
    /// only for a statement that may reach one (<see cref="MayFireTrigger"/>):
    /// a trigger's counts and messages alone wait for the statement's end
    /// either way.
    /// </summary>
    private static bool RunsOnItsOwnThread(BatchContext batch) =>
        batch is { StreamsResultRows: true, DiscardsResultRows: false }
        && batch.StreamingFrames == batch.FramedStatementDepth - 1
        && batch.StatementCoroutine is null
        && !batch.IsSkipping
        && batch.BindErrors is null
        && !batch.CreateTimeBinding
        && batch.TriggerFrame is null
        && batch.CallerTriggerFrame is null
        && batch.Connection is { InsertExecTarget: null, StatisticsIo: false, StatisticsTime: false }
        && batch.Parser.Token is ReservedKeyword { Keyword: Keyword.Insert or Keyword.Update or Keyword.Delete or Keyword.Merge }
        && (HasDmlTrigger(batch.Connection.Simulation, batch.CurrentDatabase) || MayFireCrossDatabaseTrigger(batch))
        && SomeTriggerMaySendRows(batch.Connection.Simulation)
        && MayFireTrigger(batch);

    /// <summary>
    /// Whether some trigger of the simulation — a DML trigger of any database,
    /// or a DDL trigger of a database or the server, which a trigger body's
    /// definition change fires — may send rows
    /// (<see cref="TriggerBodyReach.SendsRows"/>), cached per
    /// <see cref="SchemaVersion"/> and server-trigger set — and none may while
    /// <see cref="DisallowsResultsFromTriggers"/>, under which a result set a
    /// trigger reaches is Msg 524. While none may, no
    /// statement's trigger, however it is reached — nested, cascaded, through
    /// a view or another database — has anything to send as its client reads.
    /// </summary>
    private static bool SomeTriggerMaySendRows(Simulation simulation)
    {
        if (simulation.DisallowsResultsFromTriggers)
            return false;
        var version = Volatile.Read(ref simulation.SchemaVersion);
        var serverTriggers = simulation.ServerTriggers.All;
        if (Volatile.Read(ref simulation.triggerRowsProbe) is { } probe && probe.SchemaVersion == version && ReferenceEquals(probe.ServerTriggers, serverTriggers))
            return probe.MaySend;
        var maySend = false;
        foreach (var trigger in serverTriggers)
            maySend |= (trigger.BodyReach() & TriggerBodyReach.SendsRows) != 0;
        foreach (var (_, database) in simulation.Databases)
        {
            if (maySend)
                break;
            foreach (var (_, trigger) in database.DdlTriggers)
                maySend |= (trigger.BodyReach() & TriggerBodyReach.SendsRows) != 0;
            // A database still waiting on its seed holds no DML trigger: msdb's
            // seed creates none, and creating one there seeds it first.
            if (!database.SeedComplete)
                continue;
            foreach (var (_, schema) in database.Schemas)
            {
                foreach (var (_, trigger) in schema.Triggers)
                    maySend |= (trigger.BodyReach() & TriggerBodyReach.SendsRows) != 0;
            }
        }
        Volatile.Write(ref simulation.triggerRowsProbe, new TriggerRowsProbe(version, serverTriggers, maySend));
        return maySend;
    }

    /// <summary>What <see cref="SomeTriggerMaySendRows"/> last answered, and as of what.</summary>
    private TriggerRowsProbe? triggerRowsProbe;

    /// <inheritdoc cref="triggerRowsProbe"/>
    private sealed class TriggerRowsProbe(long schemaVersion, DdlTrigger[] serverTriggers, bool maySend)
    {
        public readonly long SchemaVersion = schemaVersion;
        public readonly DdlTrigger[] ServerTriggers = serverTriggers;
        public readonly bool MaySend = maySend;
    }

    /// <summary>
    /// Whether the DML statement at the cursor, in a database with no DML
    /// trigger, writes through a three- or four-part name while another
    /// database holds one: its target's trigger then fires as one of its own
    /// database's would.
    /// </summary>
    private static bool MayFireCrossDatabaseTrigger(BatchContext batch)
    {
        var simulation = batch.Connection.Simulation;
        var version = Volatile.Read(ref simulation.SchemaVersion);
        if (Volatile.Read(ref simulation.dmlTriggerAnywhereVersion) != version)
        {
            var any = false;
            foreach (var (_, database) in simulation.Databases)
            {
                if (HasDmlTrigger(simulation, database))
                {
                    any = true;
                    break;
                }
            }
            simulation.dmlTriggerAnywhere = any;
            Volatile.Write(ref simulation.dmlTriggerAnywhereVersion, version);
        }
        return simulation.dmlTriggerAnywhere && WritesThroughLongName(batch);
    }

    /// <summary>
    /// Whether any database held a DML trigger as of
    /// <see cref="SchemaVersion"/> <see cref="dmlTriggerAnywhereVersion"/>,
    /// so a statement in a database without one asks after its target's
    /// database only when some database has one (<see cref="MayFireCrossDatabaseTrigger"/>).
    /// </summary>
    private bool dmlTriggerAnywhere;

    /// <inheritdoc cref="dmlTriggerAnywhere"/>
    private long dmlTriggerAnywhereVersion = -1;

    /// <summary>
    /// Whether the DML statement at the cursor names its target, as written
    /// after <c>INSERT [INTO]</c>, <c>UPDATE</c>, <c>DELETE [FROM]</c> or
    /// <c>MERGE [INTO]</c>, with three or four parts, or through a synonym.
    /// </summary>
    private static bool WritesThroughLongName(BatchContext batch)
    {
        var context = batch.Parser;
        var start = context.SaveCheckpoint();
        try
        {
            var verb = context.Token;
            context.MoveNextOptional();
            if ((context.Token is ReservedKeyword { Keyword: Keyword.Into } && verb is ReservedKeyword { Keyword: Keyword.Insert or Keyword.Merge })
                || (context.Token is ReservedKeyword { Keyword: Keyword.From } && verb is ReservedKeyword { Keyword: Keyword.Delete }))
            {
                context.MoveNextOptional();
            }
            if (context.Token is not (Name or UnquotedString { ContextualKeyword: ContextualKeyword.None }))
                return false;
            var name = BatchContext.ParseObjectName(context);
            // A synonym may name another database's table.
            return name.Count >= 3 || (batch.TryResolveSchema(name, out var schema) && schema.Synonyms.ContainsKey(name.Leaf));
        }
        catch (SimulatedSqlException)
        {
            return true;
        }
        finally
        {
            context.RestoreCheckpoint(start);
        }
    }

    /// <summary>
    /// Whether any schema of <paramref name="database"/> holds a DML trigger,
    /// cached per schema version; none while it waits on its seed, which
    /// creates none, and which creating one there runs first.
    /// </summary>
    private static bool HasDmlTrigger(Simulation simulation, Database database)
    {
        if (!database.SeedComplete)
            return false;
        var version = Volatile.Read(ref simulation.SchemaVersion);
        if (Volatile.Read(ref database.DmlTriggerProbeVersion) == version)
            return database.HasDmlTriggerProbe;
        var has = false;
        foreach (var (_, schema) in database.Schemas)
        {
            if (!schema.Triggers.IsEmptyLockFree())
            {
                has = true;
                break;
            }
        }
        database.HasDmlTriggerProbe = has;
        Volatile.Write(ref database.DmlTriggerProbeVersion, version);
        return has;
    }

    /// <summary>
    /// Whether the DML statement at the cursor may fire a trigger that sends
    /// rows: false only when the object it names as written — after
    /// <c>INSERT [INTO]</c>, <c>UPDATE</c>, <c>DELETE [FROM]</c> or
    /// <c>MERGE [INTO]</c> — is a table no trigger that may send or write is
    /// attached to, nor to a table its cascading foreign keys reach
    /// (<see cref="MayReachRowSendingTrigger"/>), or a table variable, which
    /// carries none, written from anything but an <c>EXEC</c>, whose body runs
    /// statements of its own; a view, whose write may pass to its base tables,
    /// and any shape the look-ahead doesn't read, a <c>TOP</c> or an alias
    /// among them, may.
    /// </summary>
    private static bool MayFireTrigger(BatchContext batch)
    {
        var context = batch.Parser;
        var start = context.SaveCheckpoint();
        try
        {
            var verb = context.Token;
            context.MoveNextOptional();
            if ((context.Token is ReservedKeyword { Keyword: Keyword.Into } && verb is ReservedKeyword { Keyword: Keyword.Insert or Keyword.Merge })
                || (context.Token is ReservedKeyword { Keyword: Keyword.From } && verb is ReservedKeyword { Keyword: Keyword.Delete }))
            {
                context.MoveNextOptional();
            }
            if (context.Token is AtPrefixedString)
                return verb is ReservedKeyword { Keyword: Keyword.Insert } && !InsertsFromValuesOrQuery(context);
            if (context.Token is not (Name or UnquotedString { ContextualKeyword: ContextualKeyword.None }))
                return true;
            var name = BatchContext.ParseObjectName(context);
            SchemaObject? target = batch.TryResolveTable(name, out var table) ? table
                : batch.TryResolveView(name, out var view) ? view
                : null;
            return target is not HeapTable heap || MayReachRowSendingTrigger(batch, heap, cascades: verb is not ReservedKeyword { Keyword: Keyword.Insert });
        }
        catch (SimulatedSqlException)
        {
            return true;
        }
        finally
        {
            context.RestoreCheckpoint(start);
        }
    }

    /// <summary>
    /// Whether a write to <paramref name="target"/> may fire a trigger that
    /// sends rows: one attached to it — or, when the write
    /// <paramref name="cascades"/>, to a table a cascading, <c>SET NULL</c> or
    /// <c>SET DEFAULT</c> foreign key reaches from it — that may send rows, or
    /// that may write, which can fire any other (probed 2026-10-17 against SQL
    /// Server 2025: a <c>DELETE</c> cascading into a table whose trigger
    /// selects 40,000 rows held its keys' X locks with a reader two rows in,
    /// the trigger's <c>PRINT</c> after its <c>SELECT</c> not yet sent).
    /// Enabled or not, as no trigger's state is read here.
    /// </summary>
    private static bool MayReachRowSendingTrigger(BatchContext batch, HeapTable target, bool cascades)
    {
        List<HeapTable> pending = [target];
        HashSet<HeapTable> visited = [target];
        while (pending.Count != 0)
        {
            var table = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            foreach (var trigger in TriggersAttachedTo(batch, table))
            {
                if (trigger.BodyReach() != TriggerBodyReach.None)
                    return true;
            }
            if (!cascades)
                continue;
            foreach (var foreignKey in table.IncomingForeignKeys)
            {
                if ((foreignKey.DeleteAction != ReferentialAction.NoAction || foreignKey.UpdateAction != ReferentialAction.NoAction) && visited.Add(foreignKey.ChildTable))
                    pending.Add(foreignKey.ChildTable);
            }
        }
        return false;
    }

    /// <summary>
    /// Whether the <c>INSERT</c> whose target name the cursor is on writes from
    /// a <c>VALUES</c> list, <c>DEFAULT VALUES</c> or a query — past an
    /// optional column list — rather than from an <c>EXEC</c> or a shape the
    /// look-ahead doesn't read. Leaves the cursor wherever it stops.
    /// </summary>
    private static bool InsertsFromValuesOrQuery(ParserContext context)
    {
        context.MoveNextOptional();
        if (context.Token is Operator { Character: '(' })
        {
            // A parenthesized query source, or the column list.
            if (!context.MoveNext())
                return false;
            if (context.Token is ReservedKeyword { Keyword: Keyword.Select or Keyword.With } or Operator { Character: '(' })
                return true;
            for (var depth = 1; depth > 0;)
            {
                depth += context.Token switch
                {
                    Operator { Character: '(' } => 1,
                    Operator { Character: ')' } => -1,
                    _ => 0,
                };
                if (!context.MoveNext())
                    return false;
            }
        }
        return context.Token is ReservedKeyword { Keyword: Keyword.Values or Keyword.Select or Keyword.Default } or Operator { Character: '(' };
    }

    /// <summary>
    /// Replays the parse of the <c>SELECT</c> statement at the cursor from
    /// <paramref name="entry"/>: the cursor jumps to where the parse left it,
    /// and the parse's locks and flags are taken again as this session. False,
    /// the cursor back at <paramref name="start"/>, when the cursor can't jump
    /// there or the schema locks the replay took waited out a definition
    /// change, so the statement parses as it would have.
    /// </summary>
    private bool ReplaysSelectParse(ParserContext context, StatementPlanEntry entry, ParserContext.Checkpoint start)
    {
        var batch = context.Batch;
        // The compile walk's parse of the statement serves its first run alone.
        var walked = batch.WalkPlans is { } walkPlans && walkPlans.Remove(start.MemoPosition, out var walkEntry) && ReferenceEquals(walkEntry, entry);
        if (!context.CanJumpTo(entry.End))
            return false;
        context.JumpTo(entry.End);
        if (!entry.ReplayParse(context))
        {
            context.RestoreCheckpoint(start);
            return false;
        }
        if (walked)
            this.AdoptWalkPlan(batch, start, entry);
        else
            _ = Interlocked.Increment(ref this.SelectPlanHits);
        return true;
    }

    /// <summary>
    /// Parses the <c>SELECT</c> statement at the cursor, answering in
    /// <paramref name="replayLocks"/> the locks its parse took when the batch
    /// may cache it. With <paramref name="records"/>, the parse is recorded as
    /// the statement's plan (see <see cref="RunSelectStatement"/>) unless its
    /// shape is one a replay can't reproduce — a <c>SELECT … INTO</c>, which
    /// creates its table as it runs, or one reading what belongs to the
    /// session. A statement under a <c>WITH</c> prefix carries on the
    /// recording <paramref name="prefix"/> armed ahead of it.
    /// </summary>
    private Selection ParseSelectStatementRecording(BatchContext batch, ParserContext.Checkpoint statementStart, bool records, out ReplayedLock[]? replayLocks, CtePrefixPlan? prefix)
    {
        var context = batch.Parser;
        var connection = batch.Connection;
        // The statement-scoped flag is judged for this statement alone; what
        // earlier statements set still stands for the batch afterwards.
        var enteredSessionScoped = batch.HasSessionScopedReference;
        StatementPlanRecording? recording = null;
        var schemaVersion = Volatile.Read(ref this.SchemaVersion);
        var database = context.CurrentDatabase;
        var planStart = statementStart;
        if (prefix is { Recording: { } armed })
        {
            (recording, enteredSessionScoped, schemaVersion, database, planStart) = (armed, prefix.EnteredSessionScoped, prefix.SchemaVersion, prefix.Database, prefix.Start);
        }
        else if (records)
        {
            recording = BeginStatementRecording(batch);
            batch.HasSessionScopedReference = false;
        }
        else
        {
            // A statement the SELECT sequence cache may store records the
            // locks its parse takes, which a replay takes again as its own
            // session.
            batch.ReplayLockLog = batch.PlanCacheCommandText is not null && batch.BlockDepth == 0 && !batch.IsSkipping ? [] : null;
        }
        recording?.Statement = statementStart;
#if DEBUG
        var principalWatch = recording is null && batch.ReplayLockLog is not null ? PlanCacheCaptureAudit.WatchPrincipalReads(connection.Security) : null;
#endif
        try
        {
            var selection = ParseClientQuery(context, statementStart);
            if (recording is not null)
            {
                // SELECT … INTO creates its table as it runs.
                if (recording.TakeParse(context, batch.ReplayLockLog, batch.CurrentStatement) && selection.IntoTarget is null)
                    recording.Query = selection;
                else
                    recording.Declined = true;
            }
            return selection;
        }
        finally
        {
            replayLocks = batch.ReplayLockLog is { } taken ? [.. taken] : null;
            batch.ReplayLockLog = null;
            batch.HasSessionScopedReference |= enteredSessionScoped;
            EndStatementTempTables(batch);
            if (recording is not null)
            {
                this.EndStatementRecording(batch, recording, planStart, schemaVersion, database);
#if DEBUG
                batch.PrincipalReadWhileParsing ??= recording.PrincipalRead;
#endif
            }
#if DEBUG
            if (principalWatch is not null)
                batch.PrincipalReadWhileParsing ??= PlanCacheCaptureAudit.EndPrincipalWatch(principalWatch);
#endif
        }
    }

    /// <summary>
    /// The refusal of an option word no statement takes, cursor on the word —
    /// unless a name follows it, which is the syntax error at that name, since
    /// real parses the list before it judges the words (probed 2026-10-21
    /// against SQL Server 2025: <c>DBCC CHECKTABLE ('t') WITH zzz NO_INFOMSGS</c>
    /// is near 'NO_INFOMSGS', <c>WITH zzz</c> alone Msg 195).
    /// </summary>
    private static SimulatedSqlException UnlessANameFollows(ParserContext context, SimulatedSqlException refusal)
    {
        var checkpoint = context.SaveCheckpoint();
        if (context.MoveNext() && context.Token is Name)
            return SimulatedSqlException.SyntaxErrorNear(context);
        context.RestoreCheckpoint(checkpoint);
        return refusal;
    }

    /// <summary>
    /// Steps past the token a parser that reads up to its own last token stops
    /// on, when it parsed, so the statement ends where the next one begins —
    /// for the statement families whose inner parsers share that discipline
    /// with clauses nested inside other statements.
    /// </summary>
    private static bool PastLastToken(ParserContext context, bool parsed)
    {
        if (parsed)
            context.MoveNextOptional();
        return parsed;
    }

    /// <summary>
    /// Returns true when <paramref name="token"/> is at a place the
    /// dispatch loop can resume from without advancing: a <c>;</c>, end of
    /// batch, a recognized statement-starting keyword, or the <c>END</c>
    /// terminator of a BEGIN…END block. Used to decide whether to re-normalize
    /// a parser's leftover cursor position.
    ///
    /// This is the single source of truth for "does this token begin a new
    /// top-level statement (or a hard boundary)?" — the dispatch loop, the
    /// EXEC-argument scanner, the principal-DDL parse-and-discard tail, and the
    /// SELECT projection-list terminator all route through it, so a new
    /// statement keyword is added in exactly one place. SQL Server accepts
    /// back-to-back statements without a separating <c>;</c>; every consumer
    /// mirrors that by treating the full keyword set uniformly as a boundary.
    /// </summary>
    internal static bool IsStatementBoundary(Token? token) =>
        token is null or UnterminatedToken
        or Operator { Character: ';' }
        or ReservedKeyword
        {
            Keyword: Keyword.Select or Keyword.Insert or Keyword.Update or Keyword.Delete
                or Keyword.Merge or Keyword.Begin or Keyword.Commit or Keyword.Rollback
                or Keyword.Save or Keyword.Create or Keyword.Drop or Keyword.Alter or Keyword.Dbcc
                or Keyword.Set or Keyword.Declare or Keyword.With or Keyword.If or Keyword.Else
                or Keyword.End or Keyword.While or Keyword.Break or Keyword.Continue
                or Keyword.Return or Keyword.Print or Keyword.RaisError or Keyword.WaitFor
                or Keyword.Truncate or Keyword.Use or Keyword.Grant or Keyword.Revoke or Keyword.Deny
                or Keyword.Open or Keyword.Fetch or Keyword.Close or Keyword.Deallocate
                or Keyword.Exec or Keyword.Execute or Keyword.Reconfigure or Keyword.Revert
                or Keyword.Checkpoint or Keyword.Goto or Keyword.Bulk or Keyword.Kill
                or Keyword.ReadText or Keyword.WriteText or Keyword.UpdateText
                or Keyword.Backup or Keyword.Restore or Keyword.SetUser or Keyword.Shutdown
        }
        // THROW is a contextual keyword in SQL Server's grammar — added with
        // the TRY/CATCH companion feature in 2012, not in the reserved list.
        // It surfaces as UnquotedString from the tokenizer; statement-boundary
        // detection routes through the cached ContextualKeyword classifier.
        or UnquotedString { ContextualKeyword: ContextualKeyword.Throw }
        // ADD opens one statement and is elsewhere a clause's.
        or ReservedKeyword { Keyword: Keyword.Add, OpensSensitivityStatement: true }
        // A GOTO label declaration starts the next statement too.
        or UnquotedString { IsLabelDeclaration: true };

    /// <summary>
    /// Whether <paramref name="token"/>, standing where a complete statement
    /// ends, lets it end: a <see cref="IsStatementBoundary">boundary</see>, or
    /// a <c>(</c>, which opens a parenthesized query statement — <c>SELECT 1
    /// (SELECT 2)</c> and <c>UPDATE t SET a = 1 (SELECT 2)</c> are two
    /// statements each, and <c>SET @x = 1 (-1)</c> is the syntax error at the
    /// <c>-</c> (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static bool EndsStatement(Token? token) =>
        IsStatementBoundary(token) || token is Operator { Character: '(' };

    /// <summary>
    /// At end-of-batch, copies the final values of every InputOutput /
    /// Output direction <see cref="DbParameter"/> from its variable slot
    /// back into <see cref="DbParameter.Value"/>. Mirrors SqlClient's
    /// behavior of round-tripping mutations made by SQL-text in the batch
    /// (probe-confirmed against SQL Server 2025: a parameter sent in as 5,
    /// mutated by `SET @x = 999`, reads 999 from the caller's
    /// <c>param.Value</c> after <c>ExecuteNonQuery</c>), and with them the
    /// batch's return code (<see cref="SimulatedDbCommand.ReturnCode"/>). A
    /// batch a cancellation, a timeout or a run-time error
    /// (<paramref name="endedBy"/>) ended delivers neither.
    /// </summary>
    private static void WriteBackOutputParameters(BatchContext batch, SimulatedSqlException? endedBy)
    {
        if (batch.Connection.ExecutionCancellationRequested)
            return;
        if (endedBy is not null)
        {
            if (IsDeferredCompileError(endedBy) || endedBy is { Class: 15, RaisedByRaiserror: false })
                ReturnUncompiled(batch, endedBy);
            return;
        }
        var command = batch.Parser.Command;
        var returnCode = batch.Connection.LastErrorNumber;
        command.ReturnCode = returnCode;
        foreach (var slot in batch.Variables.Values)
        {
            if (slot.Parameter is SimulatedDbParameter parameter
                && parameter.Direction is ParameterDirection.InputOutput or ParameterDirection.Output)
            {
                // Output parameters ride the same TEXTSIZE wire-egress clip
                // as result columns (probe-confirmed 2026-07-19: a
                // varchar(max) OUTPUT under SET TEXTSIZE 10 arrives at the
                // client 10 chars long); server-side state is untouched.
                var value = TextSizeCursor.Apply(slot.Value, slot.DeclaredType, batch.Connection.TextSize);
                ParameterBinding.WriteBack(parameter, value);
            }
        }
        foreach (SimulatedDbParameter parameter in command.Parameters)
        {
            if (parameter.Direction == ParameterDirection.ReturnValue)
                ParameterBinding.WriteBack(parameter, SqlValue.FromInt32(returnCode));
        }
    }

    /// <summary>
    /// What a text that <paramref name="error"/> kept from compiling, or a
    /// statement of it, returns: the error's number, and its output parameters
    /// as they were sent, an output-only one NULL. One <c>XACT_ABORT</c> ended
    /// the batch for returns nothing, as an error of the run does (probed
    /// 2026-12-29 against SQL Server 2025).
    /// </summary>
    private static void ReturnUncompiled(BatchContext batch, SimulatedSqlException error)
    {
        if (error.XactAbortPromoted)
            return;
        var command = batch.Parser.Command;
        command.ReturnCode = error.Number;
        foreach (SimulatedDbParameter parameter in command.Parameters)
        {
            if (parameter.Direction == ParameterDirection.ReturnValue)
                ParameterBinding.WriteBack(parameter, SqlValue.FromInt32(error.Number));
            else if (parameter is { Direction: ParameterDirection.Output, FromWire: false } && !TableValuedParameterBinding.CarriesTable(parameter))
                ParameterBinding.WriteBack(parameter, SqlValue.Null(SqlType.GetByDbType(parameter.DbType)));
        }
    }

    // Whether the word after a BEGIN, COMMIT or ROLLBACK TRANSACTION is its
    // name, which a label declared there isn't.
    private static bool NamesTransaction(Token? token) => token is AtPrefixedString or (Name and not UnquotedString { IsLabelDeclaration: true });

    /// <summary>
    /// The transaction or savepoint name under the cursor, refused past 32
    /// characters while compiling (Msg 103 state 2, probe-confirmed against
    /// SQL Server 2025 for every statement that takes one).
    /// </summary>
    private static string ParseTransactionName(ParserContext context)
    {
        var name = ((Name)context.Token!).Value;
        return name.Length > SimulatedDbTransaction.MaxNameLength
            ? throw SimulatedSqlException.TransactionNameTooLong(name)
            : name;
    }

    /// <summary>
    /// The transaction or savepoint name a variable holds, cut to the 32
    /// characters a written one is refused past; a variable of a type other
    /// than a string is Msg 3914 (probed 2026-10-02 against SQL Server 2025).
    /// </summary>
    private static string? TransactionNameFromVariable(BatchContext batch, string variable)
    {
        var slot = batch.GetVariableSlot(variable);
        if (slot.DeclaredType is not (VarcharSqlType or NVarcharSqlType or CharSqlType or NCharSqlType or SystemNameSqlType))
            throw SimulatedSqlException.TransactionNameTypeInvalid(SimulatedSqlException.FamilyRootName(slot.DeclaredType));
        if (slot.Value.IsNull)
            return null;
        var held = slot.Value.AsString;
        return held.Length > SimulatedDbTransaction.MaxNameLength ? held[..SimulatedDbTransaction.MaxNameLength] : held;
    }

    /// <summary>
    /// Refuses a token left after a <c>SAVE</c> or <c>ROLLBACK</c>, ahead of
    /// the transaction checks the statement makes as it runs (probed
    /// 2026-10-21 against SQL Server 2025: <c>SAVE TRAN s zz</c> and
    /// <c>ROLLBACK zz</c> are Msg 102 near 'zz', not Msg 628 / 3903).
    /// </summary>
    private static void RejectTokenAfterTransactionStatement(ParserContext context)
    {
        if (!EndsStatement(context.Token) && !IsLabelDeclaration(context))
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>
    /// Parses <c>SAVE TRAN[SACTION] &lt;name&gt;</c> and records the active
    /// transaction's current undo-log position against the name. EF Core 10
    /// emits this per SaveChanges call inside an active
    /// <c>Database.BeginTransaction</c> so a failed SaveChanges can roll
    /// back just that save's writes via <c>ROLLBACK TRANSACTION &lt;name&gt;</c>.
    /// Returns false if the next token isn't <c>TRAN</c> / <c>TRANSACTION</c>
    /// (the <c>case … when</c> dispatch falls through to a syntax error).
    /// </summary>
    private static bool TryParseSavepoint(ParserContext context)
    {
        if (!context.MoveNext() || context.Token is not ReservedKeyword { Keyword: Keyword.Tran or Keyword.Transaction })
            return false;
        string name;
        if (context.GetNextRequired() is AtPrefixedString variable)
        {
            context.MoveNextOptional();
            RejectTokenAfterTransactionStatement(context);
            if (context.Batch.IsSkipping)
                return true;
            name = TransactionNameFromVariable(context.Batch, variable.Value) ?? string.Empty;
        }
        else
        {
            if (context.Token is not Name)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            name = ParseTransactionName(context);
            context.MoveNextOptional();
        }
        RejectTokenAfterTransactionStatement(context);

        if (context.Batch.IsSkipping)
            return true;

        if (context.Connection.CurrentTransaction is null && context.Connection.TriggerStatementUndoLog is { } unit)
        {
            (context.Connection.TriggerUnitSavepoints ??= []).Add((name, unit.Position, context.Connection.TriggerStatementVersionEntries?.Count ?? 0));
            return true;
        }
        var tx = context.Connection.CurrentTransaction
            ?? throw SimulatedSqlException.SaveTransactionWithoutTransaction();
        // SAVE TRANSACTION writes a log record, so a doomed transaction
        // refuses it with Msg 3930 (probe-confirmed).
        RejectWriteInDoomedTransaction(context.Connection);
        context.Connection.RefuseTransactionOperationWithRequestsPending(tx, state: 2);
        tx.SetSavepoint(name);
        return true;
    }

    /// <summary>
    /// Parses <c>BEGIN [DISTRIBUTED] TRAN[SACTION] [name] [WITH MARK ['description']]</c>.
    /// Opens a fresh <see cref="SimulatedDbTransaction"/> on the connection
    /// when none is active (TRANCOUNT 0 → 1) or increments
    /// <see cref="SimulatedDbTransaction.TranCount"/> when one already is
    /// (nested-BEGIN TRANCOUNT bump, no real nesting). The optional name is
    /// cosmetic — SQL Server treats it as documentation only, and only the
    /// outermost COMMIT actually commits regardless of which name the COMMIT
    /// references.
    /// </summary>
    /// <remarks>
    /// The mark a <c>WITH MARK</c> places is a transaction-log artifact used by
    /// point-in-time restore, which nothing here has: the description is parsed
    /// and discarded. Its two observable consequences are modeled —
    /// <b>Msg 3901</b> when the transaction went unnamed (raised at run time, so
    /// <c>@@TRANCOUNT</c> stays where it was), and the severity-10
    /// <b>Msg 3920</b> when a mark is already on the transaction, which real
    /// emits only for the second <i>marked</i> BEGIN rather than for every
    /// nested one. Both probe-confirmed against SQL Server 2025, along with the
    /// description being optional and admitting a variable.
    /// </remarks>
    private static bool TryParseBeginTransaction(ParserContext context)
    {
        if (!context.MoveNext())
            return false;
        // DISTRIBUTED asks for a transaction the coordinator would enlist
        // remote resources in. The statement opens the ordinary local
        // transaction, which is what real does until something actually
        // enlists: probe-confirmed that BEGIN DISTRIBUTED TRANSACTION matches
        // BEGIN TRANSACTION on @@TRANCOUNT, nesting either way, XACT_STATE,
        // COMMIT / ROLLBACK and even the WITH MARK diagnostics. What differs is
        // a linked server's read inside it, which then enlists too
        // (SimulatedDbTransaction.IsDistributed).
        var distributed = context.Token is ReservedKeyword { Keyword: Keyword.Distributed };
        if (distributed && !context.MoveNext())
            return false;
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Tran or Keyword.Transaction })
            return false;
        // Optional name (BEGIN TRANSACTION my_tx, or @v holding one). Cosmetic;
        // consume and ignore — but whether one was written decides Msg 3901.
        var named = false;
        string? literalName = null;
        string? nameVariable = null;
        if (context.MoveNext() && NamesTransaction(context.Token))
        {
            named = true;
            if (context.Token is AtPrefixedString variable)
                nameVariable = variable.Value;
            else
                literalName = ParseTransactionName(context);
            context.MoveNextOptional();
        }

        var marked = false;
        string? markDescription = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            if (context.GetNextRequired() is not UnquotedString { ContextualKeyword: ContextualKeyword.Mark })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            marked = true;
            // The description is optional and may be a literal or a variable.
            if (context.MoveNext() && context.Token is Literal or AtPrefixedString)
            {
                markDescription = context.Token switch
                {
                    Literal { Value: { IsNull: false } value } => value.CoerceTo(SqlType.NVarchar).AsString,
                    AtPrefixedString variable when !context.Batch.IsSkipping && context.Batch.GetVariableSlot(variable.Value).Value is { IsNull: false } held => held.CoerceTo(SqlType.NVarchar).AsString,
                    _ => null,
                };
                context.MoveNextOptional();
            }
        }

        if (context.Batch.IsSkipping)
            return true;

        if (marked && !named)
            throw SimulatedSqlException.TransactionNameRequiredForMark();

        // A doomed transaction refuses to nest (probed 2026-10-02 against SQL
        // Server 2025).
        RejectWriteInDoomedTransaction(context.Connection);
        // Under SET IMPLICIT_TRANSACTIONS ON the statement opens the implicit
        // transaction first and then nests in it, @@TRANCOUNT reading 2
        // (probed 2026-09-28 against SQL Server 2025).
        context.Batch.BeginImplicitTransaction();
        if (context.Connection.CurrentTransaction is { } existing)
        {
            if (marked && existing.IsMarked)
            {
                context.Batch.AppendInfoError(
                    @class: 0,
                    state: 1,
                    number: 3920,
                    message: "The WITH MARK option only applies to the first BEGIN TRAN WITH MARK statement. The option is ignored.");
            }

            existing.TranCount++;
            if (marked && !existing.IsMarked)
            {
                existing.MarkName = nameVariable is null ? literalName : TransactionNameFromVariable(context.Batch, nameVariable);
                existing.MarkDescription = markDescription;
                existing.MarkUtc = context.Batch.CurrentStatement.UtcNow;
            }
            existing.IsMarked |= marked;
            existing.IsDistributed |= distributed;
        }
        else if (SimulatedDbTransaction.NestedInStatement(context.Connection) is { } nested)
        {
            nested.IsMarked = marked;
            nested.MarkName = marked ? nameVariable is null ? literalName : TransactionNameFromVariable(context.Batch, nameVariable) : null;
            nested.MarkDescription = markDescription;
            nested.MarkUtc = context.Batch.CurrentStatement.UtcNow;
            nested.IsDistributed = distributed;
            context.Connection.CurrentTransaction = nested;
        }
        else
        {
            // A name held in a variable is cut to the 32 characters a written
            // one is refused past (probe-confirmed).
            var name = nameVariable is null ? literalName : TransactionNameFromVariable(context.Batch, nameVariable);
            context.Connection.CurrentTransaction = new SimulatedDbTransaction(
                context.Simulation, context.Connection, System.Data.IsolationLevel.Unspecified)
            {
                IsMarked = marked,
                MarkName = marked ? name : null,
                MarkDescription = markDescription,
                MarkUtc = context.Batch.CurrentStatement.UtcNow,
                Name = name,
                IsDistributed = distributed,
            };
        }
        return true;
    }

    /// <summary>
    /// Parses <c>COMMIT [TRAN[SACTION]] [name] [WORK]</c>. Decrements
    /// <see cref="SimulatedDbTransaction.TranCount"/>; when it reaches 0
    /// the transaction actually commits (drops the undo log and clears
    /// <see cref="SimulatedDbConnection.CurrentTransaction"/>). Raises
    /// <see cref="SimulatedSqlException.NoCorrespondingBeginCommit"/>
    /// (Msg 3902) when no transaction is active — probe-confirmed wording.
    /// </summary>
    private static bool TryParseCommit(ParserContext context)
    {
        // COMMIT alone is the bare form; followed by TRAN/TRANSACTION/WORK
        // gives the qualified form, optionally followed by a name.
        if (context.MoveNext()
            && context.Token is ReservedKeyword { Keyword: Keyword.Tran or Keyword.Transaction })
        {
            // Optional name, which real ignores (any name commits) once it
            // passes the length rule.
            if (context.MoveNext() && NamesTransaction(context.Token))
            {
                if (context.Token is Name)
                    _ = ParseTransactionName(context);
                context.MoveNextOptional();
            }
        }
        // COMMIT WORK is an ANSI-equivalent. WORK isn't reserved in the
        // simulator's keyword list; accept it as an unquoted identifier
        // following COMMIT.
        else if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Work })
        {
            context.MoveNextOptional();
        }

        // WITH (DELAYED_DURABILITY = ON | OFF) asks to defer the log flush,
        // which nothing here has; accepted and discarded (probed 2026-10-02
        // against SQL Server 2025).
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            if (context.GetNextRequired() is not Operator { Character: '(' }
                || context.GetNextRequired() is not UnquotedString durability
                || !BuiltInToken.Equals(durability.Value, "DELAYED_DURABILITY")
                || context.GetNextRequired() is not Operator { Character: '=' }
                || context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.On or Keyword.Off }
                || context.GetNextRequired() is not Operator { Character: ')' })
            {
                throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            context.MoveNextOptional();
        }

        if (context.Batch.IsSkipping)
            return true;

        var connection = context.Connection;
        var tx = connection.CurrentTransaction;
        if (connection.InsertExecTarget is { } insertExec && (tx?.TranCount ?? 0) <= insertExec.EntryTranCount)
            throw SimulatedSqlException.InsertExecCommit();
        if (tx is null)
        {
            // In a trigger body fired by an auto-commit statement it commits
            // that statement's own unit — the firing statement's writes and the
            // body's so far — and the body runs on to Msg 3609 as after a
            // ROLLBACK; a logon trigger's login then stands whatever follows
            // (probed 2026-09-28 against SQL Server 2025).
            var triggerUnit = connection.TriggerStatementUndoLog
                ?? throw SimulatedSqlException.NoCorrespondingBeginCommit();
            if (connection.TriggerStatementVersionEntries is { } unitVersions)
                Storage.VersionStore.FinalizePendingEntries(unitVersions, connection.Simulation);
            triggerUnit.Commit();
            connection.TriggerStatementUndoLog = null;
            connection.TriggerTransactionEnded = true;
            connection.LogonUnitCommitted |= connection.RunningLogonTriggers;
            return true;
        }

        // A SQLCLR routine's context connection may commit only what it began
        // (probed 2026-09-28 against SQL Server 2025).
        if (context.Connection.ClrContext is { HasEntryTransaction: true } clrLevel && tx.TranCount <= clrLevel.EntryTranCount)
        {
            clrLevel.EntryTransactionEnded = true;
            throw SimulatedSqlException.ClrCommitRefused();
        }

        // A COMMIT is a log write, so a doomed transaction refuses it with
        // Msg 3930 exactly as a DML statement does (probe-confirmed) — real
        // names the message's own advice: roll back instead.
        RejectWriteInDoomedTransaction(connection);
        // A loopback server's call can't end the caller's transaction it runs
        // in: its outermost COMMIT is Msg 3981, which ends the call and dooms
        // that transaction (probed 2026-10-07 against SQL Server 2025).
        if (tx.TranCount == 1 && connection.Membership == TransactionMembership.Enlisted)
        {
            tx.EndRollback();
            throw SimulatedSqlException.TransactionOperationWithPendingRequests(state: 1).EndingBatch();
        }
        if (tx.TranCount == 1)
            connection.RefuseTransactionOperationWithRequestsPending(tx, state: 1);
        tx.TranCount--;
        if (tx.TranCount == 0)
        {
            // A trigger body ending the transaction its firing statement runs
            // in aborts the batch with Msg 3609 when it returns, as a ROLLBACK
            // does; one the body began over an auto-commit unit is its own.
            var endsFiringTransaction = connection.TriggerNestLevel > 0 && ReferenceEquals(connection.TriggerStatementUndoLog, tx.UndoLog);
            tx.EndCommit();
            if (endsFiringTransaction)
            {
                connection.TriggerStatementUndoLog = null;
                connection.TriggerTransactionEnded = true;
            }
        }
        return true;
    }

    /// <summary>
    /// Parses <c>ROLLBACK [TRAN[SACTION]] [name] [WORK]</c>. Two shapes:
    /// with a savepoint name → partial rollback to the saved position
    /// (EF Core 10's SaveChanges-failure recovery path); without a name →
    /// full transaction rollback regardless of TRANCOUNT depth (probe-
    /// confirmed). Bare <c>ROLLBACK</c> with no active transaction raises
    /// <see cref="SimulatedSqlException.NoCorrespondingBeginRollback"/>
    /// (Msg 3903).
    /// </summary>
    private static bool TryParseRollbackTransaction(ParserContext context)
    {
        // After ROLLBACK, accept TRAN/TRANSACTION/WORK or fall through to
        // bare-ROLLBACK with the cursor on the next un-consumed token.
        if (context.MoveNext())
        {
            if (context.Token is ReservedKeyword { Keyword: Keyword.Tran or Keyword.Transaction })
            {
                if (context.MoveNext() && NamesTransaction(context.Token))
                {
                    // Savepoint-name path: partial rollback to the saved
                    // position; the outermost BEGIN's own name rolls the whole
                    // transaction back. A variable holds the name.
                    var variable = context.Token as AtPrefixedString;
                    var name = variable is null ? ParseTransactionName(context) : string.Empty;
                    context.MoveNextOptional();
                    RejectTokenAfterTransactionStatement(context);

                    if (context.Batch.IsSkipping)
                        return true;
                    if (context.Connection.InsertExecTarget is not null)
                        throw SimulatedSqlException.InsertExecRollback();
                    if (variable is not null)
                        name = TransactionNameFromVariable(context.Batch, variable.Value) ?? string.Empty;

                    if (context.Connection.CurrentTransaction is null && TryRollbackTriggerUnitToSavepoint(context.Connection, name))
                        return true;
                    var tx = context.Connection.CurrentTransaction
                        ?? throw SimulatedSqlException.NoCorrespondingBeginRollback();
                    if (tx.TryRollbackToSavepoint(name))
                        return true;
                    if (!string.Equals(tx.Name, name, StringComparison.Ordinal))
                        throw SimulatedSqlException.CannotRollBackUnknownSavepoint(name);
                    if (context.Connection.ClrContext is { HasEntryTransaction: true } namedLevel)
                    {
                        namedLevel.EntryTransactionEnded = true;
                        throw SimulatedSqlException.ClrRollbackRefused();
                    }

                    tx.EndRollback(TransactionEvent.StatementRollback);
                    return true;
                }
            }
            else if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Work })
            {
                context.MoveNextOptional();
            }
        }
        RejectTokenAfterTransactionStatement(context);

        if (context.Batch.IsSkipping)
            return true;
        if (context.Connection.InsertExecTarget is not null)
            throw SimulatedSqlException.InsertExecRollback();

        // Bare ROLLBACK (or ROLLBACK TRAN / ROLLBACK WORK with no name) →
        // full rollback regardless of TRANCOUNT. In a trigger body fired by an
        // auto-commit statement it ends that statement's own transaction: the
        // firing statement's writes and the body's so far are undone, and what
        // the body writes afterwards commits on its own.
        var connection = context.Connection;
        // A SQLCLR routine's context connection may not roll back a
        // transaction held when the routine was entered (probed 2026-09-28
        // against SQL Server 2025).
        if (connection.ClrContext is { HasEntryTransaction: true } clrLevel)
        {
            clrLevel.EntryTransactionEnded = true;
            throw SimulatedSqlException.ClrRollbackRefused();
        }

        if (connection.CurrentTransaction is { } activeTx)
        {
            activeTx.EndRollback(TransactionEvent.StatementRollback);
            if (connection.TriggerNestLevel > 0)
            {
                connection.TriggerStatementUndoLog = null;
                connection.TriggerTransactionEnded = true;
            }
            return true;
        }
        var triggerUnit = connection.TriggerStatementUndoLog
            ?? throw SimulatedSqlException.NoCorrespondingBeginRollback();
        triggerUnit.Rollback();
        connection.TriggerStatementUndoLog = null;
        connection.TriggerTransactionEnded = true;
        return true;
    }

    /// <summary>
    /// Rolls a trigger body's auto-commit unit back to the newest savepoint
    /// <paramref name="name"/> names, consuming it and every later one, and
    /// keeps the unit open; false when the body set none of that name.
    /// </summary>
    private static bool TryRollbackTriggerUnitToSavepoint(SimulatedDbConnection connection, string name)
    {
        if (connection.TriggerStatementUndoLog is not { } unit || connection.TriggerUnitSavepoints is not { } savepoints)
            return false;
        var index = savepoints.FindLastIndex(savepoint => string.Equals(savepoint.Name, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            return false;
        var (_, undoPosition, versionEntryCount) = savepoints[index];
        savepoints.RemoveRange(index, savepoints.Count - index);
        unit.RollbackTo(undoPosition);
        if (connection.TriggerStatementVersionEntries is { } versions && versions.Count > versionEntryCount)
        {
            var undone = versions.GetRange(versionEntryCount, versions.Count - versionEntryCount);
            versions.RemoveRange(versionEntryCount, undone.Count);
            Storage.VersionStore.DiscardPendingEntries(undone, connection.Simulation, kept: versions);
        }
        return true;
    }

    /// <summary>
    /// Runs a write's parse-and-execute body, then — when its target is a
    /// linked server's table — replays what it did there. A value too long for
    /// a remote column is the provider's Msg 8152 at state 14 (probed
    /// 2026-09-28 against SQL Server 2025), where a local one is Msg 2628.
    /// </summary>
    private static SimulatedStatementOutcome RunMutationBody(ParserContext context, Func<ParserContext, SimulatedStatementOutcome> body)
    {
        SimulatedStatementOutcome outcome;
        try
        {
            outcome = body(context);
        }
        catch (SimulatedSqlException error) when (error.Number == 2628 && context.Batch.CurrentStatement.RemoteWrite is not null)
        {
            throw SimulatedSqlException.StringOrBinaryWouldBeTruncatedLegacy(14);
        }
        if (context.Batch.CurrentStatement.RemoteWrite is { } remoteWrite && !context.Batch.IsSkipping)
            remoteWrite.Replay(context.Batch);
        return outcome;
    }

    /// <summary>
    /// Whether the <c>INSERT</c> / <c>UPDATE</c> / <c>DELETE</c> / <c>MERGE</c>
    /// at the cursor names a table variable as its target — read past
    /// <c>TOP (…)</c>, <c>INTO</c> and <c>FROM</c>. Leaves the cursor where it
    /// found it.
    /// </summary>
    private static bool WritesTableVariable(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        try
        {
            var depth = 0;
            for (var read = 0; read < 16 && context.GetNextOptional() is { } token; read++)
            {
                switch (token)
                {
                    case Operator { Character: '(' }:
                        depth++;
                        continue;
                    case Operator { Character: ')' }:
                        depth--;
                        continue;
                    case ReservedKeyword { Keyword: Keyword.Top or Keyword.Into or Keyword.From or Keyword.Percent }:
                        continue;
                    case AtPrefixedString when depth == 0:
                        return true;
                    default:
                        if (depth > 0)
                            continue;
                        return false;
                }
            }
            return false;
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Whether the statement at the cursor is an <c>INSERT … EXEC</c>. Leaves
    /// the cursor where it found it.
    /// </summary>
    private static bool InsertsExecuted(ParserContext context)
    {
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Insert })
            return false;
        var checkpoint = context.SaveCheckpoint();
        try
        {
            var depth = 0;
            while (context.GetNextOptional() is { } token)
            {
                switch (token)
                {
                    case Operator { Character: '(' }:
                        depth++;
                        continue;
                    case Operator { Character: ')' }:
                        depth--;
                        continue;
                    case ReservedKeyword { Keyword: Keyword.Exec or Keyword.Execute }:
                        return depth == 0;
                    case Operator { Character: ';' } or ReservedKeyword { Keyword: not (Keyword.Into or Keyword.Top or Keyword.Percent or Keyword.With) } when depth == 0:
                        return false;
                }
            }
            return false;
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Ends the transaction a loopback server's call feeding an
    /// <c>INSERT … EXEC</c> began (<see cref="BatchContext.InsertExecTransaction"/>)
    /// with the statement: committed with it, or rolled back when it failed.
    /// </summary>
    private static void EndInsertExecTransaction(BatchContext batch, bool commit)
    {
        if (batch.InsertExecTransaction is not { } statementTransaction)
            return;
        batch.InsertExecTransaction = null;
        if (statementTransaction.Ended)
            return;
        if (commit)
            statementTransaction.EndCommit();
        else
            statementTransaction.EndRollback();
    }

    /// <summary>
    /// A mutation statement's atomic scope (<see cref="RunMutation"/>): what
    /// completes it on success and what rewinds it on failure — and, for a
    /// statement whose <c>OUTPUT</c> rows go out as its client reads them, its
    /// ending held until they have (<see cref="ResultStream.PendingWrite"/>).
    /// </summary>
    private readonly struct MutationScope(
        ParserContext context, List<PendingVersionEntry>? sharedVersionEntries, UndoLog log, int marker, UndoLog tableVarLog, int versionEntriesMarker, List<PendingVersionEntry>? statementVersionEntries)
    {
        private readonly ParserContext context = context;
        // Those of the transaction, or the firing statement, this one is part of.
        private readonly List<PendingVersionEntry>? sharedVersionEntries = sharedVersionEntries;
        private readonly UndoLog log = log;
        private readonly int marker = marker;
        private readonly UndoLog tableVarLog = tableVarLog;
        private readonly int versionEntriesMarker = versionEntriesMarker;
        private readonly List<PendingVersionEntry>? statementVersionEntries = statementVersionEntries;

        public void Rewind()
        {
            this.RewindStatement();
            EndInsertExecTransaction(this.context.Batch, commit: false);
        }

        /// <summary>
        /// For a statement its trigger's body ended with an error, committable
        /// or not: what it and the body's earlier statements wrote stays with
        /// the transaction, and what it wrote a table variable stays even
        /// without one (probed 2026-12-27 against SQL Server 2025).
        /// </summary>
        public void EndByTrigger()
        {
            if (this.statementVersionEntries is not null)
                this.RewindWrites();
            this.tableVarLog.Commit();
            EndInsertExecTransaction(this.context.Batch, commit: false);
        }

        /// <summary>The transaction a body of this statement's made of it, still open; null for a statement standing alone.</summary>
        private SimulatedDbTransaction? Nested => this.statementVersionEntries is not null && this.log.TakenOverBy is { Ended: false } nested ? nested : null;

        public void Complete()
        {
            if (this.Nested is { } nested)
            {
                nested.LeaveStatement(this.context.Batch.StatementSchemaLocks);
            }
            else if (this.statementVersionEntries is { } autoCommitEntries)
            {
                // FinalizePendingEntries clears the list, so capture whether
                // this statement versioned anything before the call.
                var versioned = autoCommitEntries.Count > 0 ? Storage.VersionStore.DatabasesOf(autoCommitEntries, this.context.CurrentDatabase) : null;
                Storage.VersionStore.FinalizePendingEntries(autoCommitEntries, this.context.Connection.Simulation);
                // Auto-commit statement: its writes are now permanent, so
                // commit the throwaway log — reclaiming chains superseded by
                // this statement's UPDATE/DELETEs (unversioned path). Under an
                // explicit tx (statementVersionEntries is null) the entries
                // stay on the tx's log until COMMIT instead.
                this.log.Commit();
                // When this statement versioned its superseded rows, those
                // images are pinned only by the HistoricalVersions just
                // created. With no snapshot open nothing needs them, so collect
                // now rather than leaving them until the next explicit-tx
                // commit (the version-store analog of the unversioned
                // log.Commit() above). An active snapshot legitimately needs the
                // versions, so defer — and skip the scan — until it closes.
                var autoCommitSimulation = this.context.Connection.Simulation;
                if (versioned is not null && autoCommitSimulation.ActiveSnapshotTxs.IsEmptyLockFree())
                {
                    foreach (var database in versioned)
                        Storage.VersionStore.RunGarbageCollection(autoCommitSimulation, database);
                }
            }
            // Table-variable writes are non-transactional and final on
            // statement success regardless of any enclosing tx, so their
            // throwaway log always commits here.
            this.tableVarLog.Commit();
            EndInsertExecTransaction(this.context.Batch, commit: true);
        }

        public void RewindStatement()
        {
            this.RewindWrites();
            this.tableVarLog.Rollback();
        }

        private void RewindWrites()
        {
            if (this.Nested is { } nested)
            {
                nested.EndRollback();
                return;
            }
            // The heap rewinds before the pending versions go, as a
            // transaction's rollback does.
            var (from, versionsFrom) = this.context.Batch.CalledBatchWrote ?? (this.marker, this.versionEntriesMarker);
            this.log.RollbackTo(from);
            if (this.statementVersionEntries is { } autoCommitEntries)
            {
                Storage.VersionStore.DiscardPendingEntries(autoCommitEntries, this.context.Connection.Simulation);
            }
            else if (this.sharedVersionEntries is { } shared && shared.Count > versionsFrom)
            {
                var added = shared.GetRange(versionsFrom, shared.Count - versionsFrom);
                shared.RemoveRange(versionsFrom, shared.Count - versionsFrom);
                Storage.VersionStore.DiscardPendingEntries(added, this.context.Connection.Simulation, kept: shared);
            }
        }
    }

    /// <summary>
    /// Sends the <c>OUTPUT</c> rows of a DML statement that writes them as it
    /// produces them (<see cref="WritesAsItSends"/>): its first window is
    /// written before the statement's result set goes out, and the rest as
    /// the client reads them (<see cref="ResultStream"/>), the statement's
    /// ending — its commit or rollback, its <c>@@ROWCOUNT</c> — held until its
    /// last row. A row's error ends the statement there, rolled back, with the
    /// rows before it sent ahead of the error, as real's are (probed
    /// 2026-10-09 against SQL Server 2025: <c>INSERT … OUTPUT … VALUES (2),
    /// (1), (3)</c> over an existing key 1 sends the 2 row, then Msg 2627).
    /// </summary>
    private static SimulatedSqlResultSet SendAsWritten(BatchContext batch, SimulatedSqlResultSet written, MutationScope scope)
    {
        written.ReplaceRows(WrittenInScope(written.RowBytes, batch));
        batch.CurrentStatement.SentWrittenRows = true;
        ResultStream? stream;
        try
        {
            stream = written.BeginStreaming(batch.CurrentStatement, batch.Connection);
        }
        catch (SimulatedSqlException error)
        {
            written.EndedByError = true;
            written.ErrorCaught = CaughtByTryFrame(batch, error);
            written.RecordsAffected = CutShortCount(written);
            scope.Rewind();
            batch.CurrentStatement.CutShortWrite = error;
            return written;
        }
        if (stream is null)
        {
            written.RecordsAffected = written.MaterializeRows();
            scope.Complete();
            return written;
        }
        stream.PendingWrite = new PendingStatementWrite(
            () =>
            {
                written.RecordsAffected = stream.RowCount;
                scope.Complete();
            },
            () =>
            {
                written.RecordsAffected = CutShortCount(written);
                scope.Rewind();
            });
        batch.CurrentStatement.StreamingResult = stream;
        return written;
    }

    /// <summary>
    /// The count a write's error cut short reports: none, or 0 when a TRY
    /// frame caught the error, as every caught write reports
    /// (<see cref="CaughtWriteCount"/>).
    /// </summary>
    private static int CutShortCount(SimulatedSqlResultSet written) => written.ErrorCaught ? 0 : -1;

    /// <summary>
    /// <paramref name="rows"/>, each produced inside the statement's atomic
    /// scope as <see cref="RunMutation"/> installed it — its undo logs and
    /// version entries — wherever the consumer asks for it from, and after a
    /// look at the statement's cancellation, which a cancel sent while the
    /// statement waited on its client meets before writing anything more.
    /// </summary>
    private static IEnumerable<byte[]> WrittenInScope(IEnumerable<byte[]> rows, BatchContext batch) =>
        WrittenInScope(rows, batch, batch.CurrentUndoLog, batch.CurrentTableVarUndoLog, batch.CurrentStatementVersionEntries);

    private static IEnumerable<byte[]> WrittenInScope(IEnumerable<byte[]> rows, BatchContext batch, UndoLog? log, UndoLog? tableVarLog, List<PendingVersionEntry>? versionEntries)
    {
        using var source = rows.GetEnumerator();
        while (true)
        {
            var savedLog = batch.CurrentUndoLog;
            var savedTableVarLog = batch.CurrentTableVarUndoLog;
            var savedVersionEntries = batch.CurrentStatementVersionEntries;
            batch.CurrentUndoLog = log;
            batch.CurrentTableVarUndoLog = tableVarLog;
            batch.CurrentStatementVersionEntries = versionEntries;
            byte[] row;
            try
            {
                batch.ThrowIfCancelled();
                if (!source.MoveNext())
                    yield break;
                row = source.Current;
            }
            finally
            {
                batch.CurrentUndoLog = savedLog;
                batch.CurrentTableVarUndoLog = savedTableVarLog;
                batch.CurrentStatementVersionEntries = savedVersionEntries;
            }
            yield return row;
        }
    }

    /// <summary>
    /// Wraps a mutation statement (INSERT / UPDATE / DELETE / MERGE) with
    /// statement-level atomicity. Routes mutations to the connection's
    /// active transaction's <see cref="UndoLog"/> when one exists (an
    /// explicit <c>BeginTransaction</c>); otherwise creates a fresh
    /// per-statement log (auto-commit). In both cases the
    /// statement captures a marker at entry; on exception only the entries
    /// appended this statement are unwound, which matches SQL Server's
    /// "failed statement leaves the surrounding transaction alive" behavior
    /// (probe-confirmed 2026-05-08). Identity / rowversion counters bypass
    /// the log entirely.
    /// </summary>
    private static SimulatedStatementOutcome RunMutation(ParserContext context, Func<ParserContext, SimulatedStatementOutcome> body)
    {

        context.Batch.CurrentStatement.WritesRows = true;
        // A table-variable target takes no transaction; its parser clears this.
        context.Batch.CurrentStatement.TransactedWrite = true;
        // A table variable stands outside the transaction, so a doomed one
        // lets it be written (probed 2026-10-02 against SQL Server 2025), and
        // an INSERT … EXEC runs what it executes before it's refused (probed
        // 2026-12-29).
        if (!context.Batch.IsSkipping
            && (context.Connection.CurrentTransaction is { Doomed: true } || context.Connection is { CurrentTransaction: null, TriggerStatementUndoLog: not null, TriggerUnitDoomed: true })
            && (context.Batch.CurrentStatement.StatementVerb == "SELECT" || (!WritesTableVariable(context) && !InsertsExecuted(context))))
        {
            RejectWriteInDoomedTransaction(context.Connection);
        }
        // A write opens an implicit transaction, a table variable's included.
        context.Batch.BeginImplicitTransaction();
        var tx = context.Connection.CurrentTransaction;
        // Inside a trigger, join the firing statement's scope instead of
        // opening one: the parent statement and everything its triggers wrote
        // roll back as a single unit. Under an explicit transaction the shared
        // tx.UndoLog already gives that, so this is the auto-commit path.
        var enclosingTriggerLog = tx is null ? context.Connection.TriggerStatementUndoLog : null;
        var log = tx?.UndoLog ?? enclosingTriggerLog ?? (context.Connection.StatementLog = new UndoLog(context.Connection.Simulation.LobReclamation) { JoinsTransaction = true });
        var marker = log.Position;
        // Table variables get a parallel per-statement undo log so multi-row
        // mutations roll back atomically on mid-statement failure (probe-
        // confirmed: real SQL Server rolls back partial @t writes on row-
        // level errors). The log is dropped on statement success, so
        // ROLLBACK TRAN never sees these entries — matches the non-
        // transactional invariant.
        var tableVarLog = new UndoLog(reclamation: null);
        // Auto-commit statements get a statement-scoped pending-version
        // list; explicit transactions route entries onto the tx's
        // accumulating list (finalized at COMMIT, discarded at ROLLBACK).
        // The marker captures the tx-list size on entry so a statement-
        // atomic mid-execution failure can discard only the entries this
        // statement added.
        var sharedVersionEntries = tx?.PendingVersionEntries ?? (enclosingTriggerLog is null ? null : context.Connection.TriggerStatementVersionEntries);
        var versionEntriesMarker = sharedVersionEntries?.Count ?? 0;
        // Null when this statement joined an enclosing scope — the success and
        // failure paths below both key on it, so a joined statement neither
        // commits the shared log nor finalizes its versions. The statement
        // that fired the trigger does both, once, for the whole unit.
        var statementVersionEntries = tx is null && enclosingTriggerLog is null ? new List<PendingVersionEntry>() : null;

        var savedLog = context.Batch.CurrentUndoLog;
        var savedTableVarLog = context.Batch.CurrentTableVarUndoLog;
        var savedStatementVersionEntries = context.Batch.CurrentStatementVersionEntries;
        context.Batch.CurrentUndoLog = log;
        context.Batch.CurrentTableVarUndoLog = tableVarLog;
        var savedViewWrites = context.Batch.IndexedViewWrites;
        context.Batch.IndexedViewWrites = null;
        context.Batch.CurrentStatementVersionEntries = enclosingTriggerLog is null
            ? statementVersionEntries
            : context.Connection.TriggerStatementVersionEntries;
        var scope = new MutationScope(context, sharedVersionEntries, log, marker, tableVarLog, versionEntriesMarker, statementVersionEntries);
        context.Batch.CalledBatchWrote = null;
        var settled = false;
        var endedByTrigger = false;
        try
        {
            var outcome = RunMutationBodyUntilSettled();
            EnforceNotedIndexedViews(context.Batch);
            if (outcome is SimulatedSqlResultSet { WritesAsItSends: true } writing)
            {
                var sent = SendAsWritten(context.Batch, writing, scope);
                settled = true;
                return sent;
            }
            // OUTPUT rows past what real gets ahead of its client go out as the
            // client reads them, the statement — its atomicity, its locks —
            // ending only after its last (see ResultStream).
            if (outcome is SimulatedSqlResultSet { CountsRowsReturned: false } output && StreamsWrittenRows(context.Batch)
                && output.BeginStreamingProduced(context.Batch) is { } stream)
            {
                stream.AffectedRows = output.RecordsAffected;
                stream.PendingWrite = new PendingStatementWrite(scope.Complete, scope.Rewind);
                context.Batch.CurrentStatement.StreamingResult = stream;
                settled = true;
                return outcome;
            }
            scope.Complete();
            settled = true;
            return outcome;
        }
        catch (SimulatedSqlException error) when (Note(ref endedByTrigger, error.EndedTriggerBody))
        {
            throw;
        }
        finally
        {
            // An error rewinds the statement here rather than in a catch that
            // rethrows it: a rethrow dispatches the exception a second time,
            // which a write to a table its batch creates pays on every compile
            // (its deferral is a Msg 208 thrown through here).
            if (!settled && endedByTrigger)
                scope.EndByTrigger();
            else if (!settled)
                scope.Rewind();
            context.Batch.CurrentUndoLog = savedLog;
            context.Batch.CurrentTableVarUndoLog = savedTableVarLog;
            context.Batch.IndexedViewWrites = savedViewWrites;
            context.Batch.CurrentStatementVersionEntries = savedStatementVersionEntries;
            context.Batch.CalledBatchWrote = null;
        }

        // A filter that never catches, so that the error is thrown once.
        static bool Note(ref bool noted, bool value)
        {
            noted = value;
            return false;
        }

        // A target row the statement waited on came back deleted while its
        // key stands again (BatchContext.TargetKeyReinserted): real's read
        // meets the key and reads the row it holds, where the walk here met
        // the old address, judged from a stale image or missed it. The
        // statement's writes are rewound and it runs again, its read now
        // finding the key settled. Not inside a trigger's statement, whose
        // versions the firing statement keeps.
        SimulatedStatementOutcome RunMutationBodyUntilSettled()
        {
            var start = context.SaveCheckpoint();
            for (var attempt = 1; ; attempt++)
            {
                context.Batch.TargetKeyReinserted = false;
                var mayRunAgain = context.Batch.TargetWalkMayRunAgain;
                context.Batch.TargetWalkMayRunAgain = attempt < MaxTargetWalks && enclosingTriggerLog is null && !context.Batch.IsSkipping;
                SimulatedStatementOutcome outcome;
                try
                {
                    outcome = RunMutationBody(context, body);
                }
                finally
                {
                    context.Batch.TargetWalkMayRunAgain = mayRunAgain;
                }
                if (!context.Batch.TargetKeyReinserted || attempt == MaxTargetWalks || enclosingTriggerLog is not null || context.Batch.IsSkipping)
                    return outcome;
                scope.RewindStatement();
                context.Batch.IndexedViewWrites = null;
                context.RestoreCheckpoint(start);
            }
        }
    }
}
