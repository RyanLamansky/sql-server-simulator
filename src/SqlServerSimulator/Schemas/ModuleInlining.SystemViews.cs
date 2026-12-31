using System.Collections.Frozen;

namespace SqlServerSimulator.Schemas;

// The system views that keep a function reading them from inlining.
internal static partial class ModuleInlining
{
    /// <summary>
    /// The <c>sys</c> views a function reading one isn't inlineable for: a
    /// function counting the rows of each system view in turn was created and
    /// its <c>is_inlineable</c> read (probed 2026-12-31 against SQL Server
    /// 2025). The others, <c>sys.columns</c> and most of the <c>dm_*</c> views
    /// among them, leave it inlineable.
    /// </summary>
    private static readonly FrozenSet<string> SystemViews = new[]
    {
        "all_columns", "all_parameters", "all_sql_modules", "availability_group_listener_ip_addresses",
        "availability_group_listeners", "availability_groups", "availability_read_only_routing_lists",
        "availability_replicas", "change_tracking_databases", "check_constraints", "configurations",
        "conversation_endpoints", "conversation_groups", "database_filestream_options", "database_mirroring",
        "database_recovery_status", "databases", "default_constraints", "dm_cache_stats", "dm_database_backup_lineage",
        "dm_database_backups", "dm_database_external_policy_principal_assigned_actions",
        "dm_db_fts_index_physical_stats", "dm_db_mirroring_auto_page_repair", "dm_db_partition_stats",
        "dm_db_script_level", "dm_db_tuning_recommendations", "dm_db_uncontained_entities",
        "dm_db_xtp_checkpoint_files", "dm_db_xtp_memory_consumers", "dm_db_xtp_table_memory_stats",
        "dm_external_data_processed", "dm_hadr_availability_group_states", "dm_hadr_availability_replica_states",
        "dm_hadr_database_replica_cluster_states", "dm_hadr_internal_availability_groups",
        "dm_hadr_internal_availability_replicas", "dm_os_memory_allocations_filtered", "dm_request_phases",
        "dm_server_external_policy_principal_assigned_actions", "dm_tran_top_version_generators",
        "dm_xtp_system_memory_consumers", "edge_constraints", "extended_procedures",
        "external_governance_classification_attributes", "external_stream_columns", "external_streaming_jobs",
        "external_streams", "external_table_columns", "external_tables", "filetables", "foreign_keys",
        "fulltext_document_types", "key_constraints", "master_files", "numbered_procedure_parameters", "objects",
        "parameters", "procedures", "query_store_plan", "query_store_plan_feedback", "query_store_query",
        "query_store_query_text", "query_store_query_variant", "query_store_runtime_stats",
        "query_store_runtime_stats_interval", "query_store_wait_stats", "security_policies", "sequences",
        "server_audits", "server_file_audits", "server_memory_optimized_hybrid_buffer_pool_configuration",
        "service_contracts", "service_message_types", "service_queues", "services", "sql_expression_dependencies",
        "stats", "stats_columns", "synonyms", "sysaltfiles", "syscacheobjects", "syscolumns", "syscomments",
        "sysconfigures", "sysconstraints", "sysdatabases", "sysdepends", "sysdevices", "sysfilegroups",
        "sysforeignkeys", "sysfulltextcatalogs", "sysindexkeys", "syslogins", "sysmembers", "sysmessages",
        "sysoledbusers", "sysperfinfo", "syspermissions", "sysprotects", "sysreferences", "sysremotelogins",
        "sysservers", "system_columns", "system_components_surface_area_configuration", "system_parameters",
        "system_sql_modules", "system_views", "systypes", "tables", "time_zone_info", "transmission_queue", "views",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The <c>INFORMATION_SCHEMA</c> views the same goes for.</summary>
    private static readonly FrozenSet<string> InformationSchemaViews = new[]
    {
        "CHECK_CONSTRAINTS", "COLUMNS", "COLUMN_DOMAIN_USAGE", "COLUMN_PRIVILEGES", "CONSTRAINT_COLUMN_USAGE",
        "CONSTRAINT_TABLE_USAGE", "DOMAIN_CONSTRAINTS", "KEY_COLUMN_USAGE", "PARAMETERS", "REFERENTIAL_CONSTRAINTS",
        "ROUTINES", "ROUTINE_COLUMNS", "SEQUENCES", "TABLES", "TABLE_CONSTRAINTS", "TABLE_PRIVILEGES", "VIEWS",
        "VIEW_COLUMN_USAGE", "VIEW_TABLE_USAGE",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
