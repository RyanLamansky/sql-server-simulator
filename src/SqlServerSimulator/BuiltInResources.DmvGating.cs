using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

internal static partial class BuiltInResources
{
    // DMVs a restricted session may read only with the matching VIEW …STATE
    // permission (probe-confirmed SQL Server 2025, 2026-07-21). Server-scope DMVs
    // raise Msg 300 (VIEW SERVER PERFORMANCE STATE, covered by VIEW SERVER STATE);
    // database-scope DMVs raise Msg 262 (VIEW DATABASE PERFORMANCE STATE, covered
    // by VIEW DATABASE STATE at db scope or a server VIEW …STATE cross-scope);
    // sys.dm_exec_sessions self-filters to the own session without VIEW SERVER
    // STATE. sys.dm_exec_connections needs the same permission as a server
    // DMV but refuses with Msg 371, naming the external policy action too.
    // sys.dm_os_host_info / sys.fn_helpcollations /
    // sys.dm_db_xtp_table_memory_stats are ungated (probe: readable by guest).
    private static readonly (string Key, DmvGateKind Kind)[] GatedDmvs =
    [
        ("sys.dm_db_file_space_usage", DmvGateKind.ServerState),
        ("sys.dm_db_partition_stats", DmvGateKind.DatabaseState),
        ("sys.dm_db_session_space_usage", DmvGateKind.ServerState),
        ("sys.dm_db_task_space_usage", DmvGateKind.ServerState),
        ("sys.dm_exec_cached_plans", DmvGateKind.ServerState),
        ("sys.dm_exec_connections", DmvGateKind.ServerStatePolicy),
        ("sys.dm_exec_function_stats", DmvGateKind.ServerState),
        ("sys.dm_exec_procedure_stats", DmvGateKind.ServerState),
        ("sys.dm_broker_activated_tasks", DmvGateKind.ServerState),
        ("sys.dm_broker_queue_monitors", DmvGateKind.ServerState),
        ("sys.dm_qn_subscriptions", DmvGateKind.ServerState),
        ("sys.dm_exec_query_memory_grants", DmvGateKind.ServerState),
        ("sys.dm_exec_query_resource_semaphores", DmvGateKind.ServerState),
        ("sys.dm_exec_query_optimizer_info", DmvGateKind.ServerState),
        ("sys.dm_exec_query_stats", DmvGateKind.ServerState),
        ("sys.dm_exec_requests", DmvGateKind.SessionSelfFilter),
        ("sys.dm_exec_sessions", DmvGateKind.SessionSelfFilter),
        ("sys.dm_exec_trigger_stats", DmvGateKind.ServerState),
        ("sys.dm_hadr_cluster", DmvGateKind.ServerState),
        ("sys.dm_hadr_database_replica_states", DmvGateKind.DatabaseState),
        ("sys.dm_database_encryption_keys", DmvGateKind.ServerSecurityState),
        ("sys.dm_os_process_memory", DmvGateKind.ServerState),
        ("sys.dm_os_performance_counters", DmvGateKind.ServerState),
        ("sys.dm_db_log_space_usage", DmvGateKind.ServerState),
        ("sys.dm_tran_database_transactions", DmvGateKind.ServerState),
        ("sys.dm_exec_query_profiles", DmvGateKind.ServerState),
        ("sys.dm_server_registry", DmvGateKind.ServerState),
        ("sys.dm_server_services", DmvGateKind.ServerServices),
        ("sys.dm_os_schedulers", DmvGateKind.ServerState),
        ("sys.dm_os_tasks", DmvGateKind.ServerState),
        ("sys.dm_os_workers", DmvGateKind.ServerState),
        ("sys.dm_os_threads", DmvGateKind.ServerState),
        ("sys.dm_os_nodes", DmvGateKind.ServerState),
        ("sys.dm_os_memory_nodes", DmvGateKind.ServerState),
        ("sys.dm_os_sys_memory", DmvGateKind.ServerState),
        ("sys.dm_os_memory_clerks", DmvGateKind.ServerState),
        ("sys.dm_os_ring_buffers", DmvGateKind.ServerState),
        ("sys.dm_os_buffer_descriptors", DmvGateKind.ServerState),
        ("sys.dm_os_wait_stats", DmvGateKind.ServerState),
        ("sys.dm_os_latch_stats", DmvGateKind.ServerState),
        ("sys.dm_exec_session_wait_stats", DmvGateKind.PerformanceSelfFilter),
        ("sys.dm_os_sys_info", DmvGateKind.ServerState),
        ("sys.dm_os_server_diagnostics_log_configurations", DmvGateKind.ServerState),
        ("sys.dm_os_waiting_tasks", DmvGateKind.ServerState),
        ("sys.dm_tran_active_snapshot_database_transactions", DmvGateKind.ServerState),
        ("sys.dm_tran_active_transactions", DmvGateKind.ServerState),
        ("sys.dm_tran_current_transaction", DmvGateKind.ServerState),
        ("sys.dm_tran_locks", DmvGateKind.ServerState),
        ("sys.dm_tran_persistent_version_store_stats", DmvGateKind.DatabaseState),
        ("sys.dm_tran_session_transactions", DmvGateKind.ServerState),
        ("sys.dm_tran_version_store", DmvGateKind.ServerState),
        ("sys.dm_tran_version_store_space_usage", DmvGateKind.ServerState),
        ("sys.dm_xe_map_values", DmvGateKind.ServerState),
        ("sys.dm_xe_object_columns", DmvGateKind.ServerState),
        ("sys.dm_xe_objects", DmvGateKind.ServerState),
        ("sys.dm_xe_packages", DmvGateKind.ServerState),
        ("sys.dm_xe_session_event_actions", DmvGateKind.ExtendedEventsState),
        ("sys.dm_xe_session_events", DmvGateKind.ExtendedEventsState),
        ("sys.dm_xe_session_object_columns", DmvGateKind.ExtendedEventsState),
        ("sys.dm_xe_session_targets", DmvGateKind.ExtendedEventsState),
        ("sys.dm_xe_sessions", DmvGateKind.ExtendedEventsState),
        // Real reads this one through a view that asks VIEW DATABASE
        // PERFORMANCE STATE, where its companions filter their rows away
        // (probed 2026-10-16 against SQL Server 2025).
        ("sys.server_event_session_events", DmvGateKind.DatabaseState),
        ("sys.sysaltfiles", DmvGateKind.ControlServer),
        ("sys.sysperfinfo", DmvGateKind.ServerState),
        ("sys.sysprocesses", DmvGateKind.SessionSelfFilter),
        ("sysaltfiles", DmvGateKind.ControlServer),
        ("sysperfinfo", DmvGateKind.ServerState),
        ("sysprocesses", DmvGateKind.SessionSelfFilter),
        ("sys.dm_db_persisted_sku_features", DmvGateKind.DatabaseState),
        ("sys.dm_hadr_availability_group_states", DmvGateKind.DatabaseState),
        ("sys.dm_hadr_availability_replica_states", DmvGateKind.DatabaseState),
        ("sys.dm_hadr_availability_replica_cluster_states", DmvGateKind.ServerState),
        ("sys.dm_os_buffer_pool_extension_configuration", DmvGateKind.ServerState),
        ("sys.dm_os_cluster_nodes", DmvGateKind.ServerState),
        ("sys.dm_os_job_object", DmvGateKind.ServerState),
        ("sys.dm_os_loaded_modules", DmvGateKind.ServerState),
        ("sys.dm_os_memory_cache_counters", DmvGateKind.ServerState),
        ("sys.dm_os_memory_cache_hash_tables", DmvGateKind.ServerState),
        ("sys.dm_os_memory_health_history", DmvGateKind.ServerState),
        ("sys.dm_xtp_transaction_stats", DmvGateKind.ServerState),
        ("sys.dm_server_audit_status", DmvGateKind.ServerSecurityState),
        ("sys.traces", DmvGateKind.AlterTrace),
    ];

    /// <summary>
    /// Stamps each gated DMV with its server-state gate kind. Called once at
    /// catalog-view build time; a view not listed keeps <c>DmvGate == null</c> and
    /// is readable by everyone.
    /// </summary>
    private static void ApplyDmvGating(Dictionary<string, CatalogView> views)
    {
        foreach (var (key, kind) in GatedDmvs)
        {
            if (views.TryGetValue(key, out var view))
                view.DmvGate = kind;
        }
    }

    /// <summary>
    /// Enforces a gated DMV's server-state permission for a restricted session.
    /// Returns <paramref name="rows"/> untouched — zero added cost — for a
    /// sysadmin session (the overwhelming common case) or an ungated view, and
    /// for a <c>dbo</c> one where the view is its database's. A server / database DMV throws Msg 300 / 262 eagerly on denial; a
    /// permitted read (or <c>sys.dm_exec_sessions</c> without VIEW SERVER STATE,
    /// self-filtered to the own session) returns the row sequence.
    /// </summary>
    internal static IEnumerable<SqlValue[]> ApplyDmvGate(CatalogView view, BatchContext batch, IEnumerable<SqlValue[]> rows)
    {
        if (view.DmvGate is not { } kind
            || batch.Connection.Simulation.SessionIsSysadmin(batch.Connection)
            || (kind == DmvGateKind.DatabaseState && batch.Connection.Security.EffectiveIsDbo))
        {
            return rows;
        }

        var databaseName = batch.CurrentDatabase.Name;
        switch (kind)
        {
            case DmvGateKind.ServerState:
                RejectUntrustedImpersonation(batch);
                if (!LoginHolds(batch, Permission.ViewServerPerformanceState))
                    throw ServerStateDenied("VIEW SERVER PERFORMANCE STATE");
                return rows;
            case DmvGateKind.ServerSecurityState:
                RejectUntrustedImpersonation(batch);
                if (!LoginHolds(batch, Permission.ViewServerSecurityState))
                    throw ServerStateDenied("VIEW SERVER SECURITY STATE");
                return rows;
            // Either permission opens the services; refused, real names each
            // in place of the database (probed 2026-10-16 against SQL Server
            // 2025).
            case DmvGateKind.ServerServices:
                RejectUntrustedImpersonation(batch);
                if (!LoginHolds(batch, Permission.ViewServerPerformanceState)
                    && !LoginHolds(batch, Permission.ViewServerSecurityState))
                {
                    throw SimulatedSqlException.Aggregate(
                    [
                        SimulatedSqlException.ServerStatePermissionDenied("server", "VIEW SERVER PERFORMANCE STATE"),
                        SimulatedSqlException.ServerStatePermissionDenied("server", "VIEW SERVER SECURITY STATE"),
                        SimulatedSqlException.UserLacksPermissionToPerformAction(),
                    ]);
                }
                return rows;
            case DmvGateKind.ServerStatePolicy:
                if (!LoginHolds(batch, Permission.ViewServerPerformanceState))
                    throw SimulatedSqlException.ServerStatePolicyDenied();
                return rows;
            case DmvGateKind.DatabaseState:
                if (!HoldsDatabaseState(batch))
                {
                    throw SimulatedSqlException.Aggregate(
                        [SimulatedSqlException.DatabasePermissionDenied("VIEW DATABASE PERFORMANCE STATE", databaseName, aborts: false), SimulatedSqlException.UserLacksPermissionToPerformAction()]);
                }
                return rows;
            // Real reads sysaltfiles through its resource database, where only
            // CONTROL SERVER holds SELECT (probed 2026-10-15 against SQL
            // Server 2025: VIEW SERVER STATE, VIEW ANY DEFINITION and ALTER
            // ANY DATABASE don't).
            case DmvGateKind.ControlServer:
                if (!LoginHolds(batch, Permission.ControlServer))
                    throw SimulatedSqlException.PermissionDenied("SELECT", view.Name, "mssqlsystemresource", "sys");
                return rows;
            // Real refuses the running-session Extended Events views with Msg
            // 297 alone (probed 2026-10-16 against SQL Server 2025).
            case DmvGateKind.ExtendedEventsState:
                if (!LoginHolds(batch, Permission.ViewServerPerformanceState))
                    throw SimulatedSqlException.UserLacksPermissionToPerformAction(13);
                return rows;
            case DmvGateKind.AlterTrace:
                if (!LoginHolds(batch, Permission.AlterTrace))
                    throw SimulatedSqlException.TracePermissionDenied("SYS.TRACES", state: 6);
                return rows;
            // VIEW SERVER PERFORMANCE STATE opens every session's rows
            // (probed 2026-10-16 against SQL Server 2025).
            case DmvGateKind.PerformanceSelfFilter:
                return LoginHolds(batch, Permission.ViewServerPerformanceState)
                    ? rows
                    : FilterToOwnSession(batch, rows);
            default: // SessionSelfFilter
                return LoginHolds(batch, Permission.ViewServerState)
                    ? rows
                    : FilterToOwnSession(batch, rows);
        }
    }

    /// <summary>
    /// The server-state gate for a system TVF, which has no catalog-view
    /// descriptor to hang it on: a restricted session without
    /// <c>VIEW SERVER PERFORMANCE STATE</c> raises Msg 371 when
    /// <paramref name="policyWording"/> is set and Msg 300 otherwise.
    /// </summary>
    internal static void DemandServerPerformanceState(BatchContext batch, bool policyWording)
    {
        if (batch.Connection.Simulation.SessionIsSysadmin(batch.Connection))
            return;
        if (!policyWording)
            RejectUntrustedImpersonation(batch);
        if (LoginHolds(batch, Permission.ViewServerPerformanceState))
            return;
        throw policyWording ? SimulatedSqlException.ServerStatePolicyDenied() : ServerStateDenied("VIEW SERVER PERFORMANCE STATE");
    }

    /// <summary>Msg 300, naming <c>master</c>, and the Msg 297 real sends after it.</summary>
    private static SimulatedSqlException ServerStateDenied(string permission) =>
        SimulatedSqlException.Aggregate([SimulatedSqlException.ServerStatePermissionDenied(permission, "master"), SimulatedSqlException.UserLacksPermissionToPerformAction()]);

    /// <summary>
    /// Msg 15562 for an <c>EXECUTE AS USER</c> context reading server state
    /// from a database that isn't <c>TRUSTWORTHY</c>, ahead of any permission
    /// check: real refuses before asking what the user's login holds (probed
    /// 2026-10-15 against SQL Server 2025). The policy-worded gates (Msg 371)
    /// ask the permission alone.
    /// </summary>
    private static void RejectUntrustedImpersonation(BatchContext batch)
    {
        if (batch.Connection.Security.Effective.IsDatabaseScoped && !TrustedByServer(batch))
            throw SimulatedSqlException.ModuleNotTrusted();
    }

    /// <summary>
    /// Whether the server takes an identity minted inside the session's
    /// database for its login's: the database is <c>TRUSTWORTHY</c> and its
    /// owner holds <c>AUTHENTICATE SERVER</c>, as Microsoft documents.
    /// </summary>
    private static bool TrustedByServer(BatchContext batch) =>
        batch.CurrentDatabase.Trustworthy && batch.Connection.Simulation.HoldsServerPermission(batch.CurrentDatabase.OwnerLoginName, Permission.AuthenticateServer);

    /// <summary>Whether the session's login holds <paramref name="permission"/>, which one minted inside a database the server doesn't trust never does.</summary>
    private static bool LoginHolds(BatchContext batch, Permission permission)
    {
        var effective = batch.Connection.Security.Effective;
        return (!effective.IsDatabaseScoped || TrustedByServer(batch)) && batch.Connection.Simulation.HoldsServerPermission(effective.LoginName, permission);
    }

    // A database VIEW DATABASE PERFORMANCE STATE requirement is met by that
    // permission (or VIEW DATABASE STATE, which covers it) at database scope, OR
    // by a covering server permission (VIEW SERVER PERFORMANCE STATE, itself
    // covered by VIEW SERVER STATE) — probe: a server VIEW SERVER STATE grant
    // opens sys.dm_db_partition_stats cross-scope.
    private static bool HoldsDatabaseState(BatchContext batch) =>
        PermissionChecker.IsGranted(batch.CurrentDatabase, batch.Connection.Security.Effective.DatabasePrincipalId,
            Permission.ViewDatabasePerformanceState, PermissionChecker.ClassDatabase, 0, 0)
        || LoginHolds(batch, Permission.ViewServerPerformanceState);

    // sys.dm_exec_sessions' and sys.dm_exec_requests' column 0 is session_id
    // (smallint); a restricted session without VIEW SERVER STATE sees only
    // its own SPID's row.
    private static IEnumerable<SqlValue[]> FilterToOwnSession(BatchContext batch, IEnumerable<SqlValue[]> rows)
    {
        var spid = (short)batch.Connection.Spid;
        foreach (var row in rows)
        {
            var idCell = row[0];
            if (!idCell.IsNull && idCell.AsInt16 == spid)
                yield return row;
        }
    }
}
