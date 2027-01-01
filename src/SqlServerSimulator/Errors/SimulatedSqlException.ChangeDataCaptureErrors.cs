namespace SqlServerSimulator;

// Factories for change data capture's errors, their numbers, severities and
// wording probed 2027-01-01 against SQL Server 2025.
partial class SimulatedSqlException
{
    /// <summary>Msg 22901: a change data capture procedure in a database without it; at severity 0 from <c>sp_cdc_disable_db</c>.</summary>
    internal static SimulatedSqlException CdcNotEnabledOnDatabase(string database, byte severity = 16) =>
        new($"The database '{database}' is not enabled for Change Data Capture. Ensure that the correct database context is set and retry the operation. To report on the databases enabled for Change Data Capture, query the is_cdc_enabled column in the sys.databases catalog view.", 22901, severity, 1);

    /// <summary>Msg 22902: <c>sp_cdc_enable_db</c> and <c>sp_cdc_disable_db</c> by a login outside <c>sysadmin</c>.</summary>
    internal static SimulatedSqlException CdcNotSysadmin() =>
        new("Caller is not authorized to initiate the requested action. Sysadmin privileges are required.", 22902, 16, 1);

    /// <summary>Msg 22904: a change data capture procedure by a user outside <c>db_owner</c>.</summary>
    internal static SimulatedSqlException CdcNotOwner() =>
        new("Caller is not authorized to initiate the requested action. DBO privileges are required.", 22904, 16, 1);

    /// <summary>Msg 22906: <c>sp_cdc_enable_db</c> where a user or schema is called <c>cdc</c>.</summary>
    internal static SimulatedSqlException CdcNameTaken(string database) =>
        new($"The database '{database}' cannot be enabled for Change Data Capture because a database user named 'cdc' or a schema named 'cdc' already exists in the current database. These objects are required exclusively by Change Data Capture. Drop or rename the user or schema and retry the operation.", 22906, 16, 1);

    /// <summary>Msg 22907: an empty <c>@role_name</c>.</summary>
    internal static SimulatedSqlException CdcRoleNameEmpty() =>
        new("Parameter @role_name cannot be empty. Specify a value for @role_name and retry the operation. Supply null as the value if no role is to be used to gate access to captured change data.", 22907, 16, 1);

    /// <summary>Msg 22910: <c>sp_cdc_cleanup_change_table</c> in a database without change data capture.</summary>
    internal static SimulatedSqlException CdcCleanupNotEnabled(string database) =>
        new($"The cleanup request for database '{database}' failed.  The database is not enabled for Change Data Capture.", 22910, 16, 1);

    /// <summary>Msg 22926: a capture instance whose name another has.</summary>
    internal static SimulatedSqlException CdcInstanceNameTaken(string instance) =>
        new($"Could not create a capture instance because the capture instance name '{instance}' already exists in the current database. Specify an explicit unique name for the parameter @capture_instance.", 22926, 16, 1);

    /// <summary>Msg 22927: a capture instance name past 100 characters.</summary>
    internal static SimulatedSqlException CdcInstanceNameTooLong(string instance) =>
        new($"Capture instance name '{instance}' exceeds the length limit of 100 characters. Specify a name that satisfies the length constraint.", 22927, 16, 1);

    /// <summary>Msg 22928: an <c>@index_name</c> no index of the table has.</summary>
    internal static SimulatedSqlException CdcIndexNotFound(string index, string schema, string table) =>
        new($"Index name '{index}' is not an index for table '{schema}.{table}'. Specify a valid index name for the table.", 22928, 16, 1);

    /// <summary>Msg 22929: an <c>@index_name</c> of an index that isn't unique.</summary>
    internal static SimulatedSqlException CdcIndexNotUnique(string index, string schema, string table) =>
        new($"Index '{index}' must be either a primary key or a unique index for table '{schema}.{table}'. Specify an index that meets at least one of these requirements.", 22929, 16, 1);

    /// <summary>Msg 22930: a captured column the table lacks.</summary>
    internal static SimulatedSqlException CdcColumnNotFound(string column, string schema, string table) =>
        new($"Could not locate '{column}' as a column of source table '{schema}.{table}'. Specify a valid column name.", 22930, 16, 1);

    /// <summary>Msg 22931: a source table that isn't one.</summary>
    internal static SimulatedSqlException CdcSourceTableNotFound(string schema, string table) =>
        new($"Source table '{schema}.{table}' does not exist in the current database. Ensure that the correct database context is set. Specify a valid schema and table name for the database.", 22931, 16, 1);

    /// <summary>Msg 22932: an empty capture instance name.</summary>
    internal static SimulatedSqlException CdcInstanceNameInvalid(string instance) =>
        new($"Capture instance name '{instance}' is invalid. Specify a valid name. See the topic 'Identifiers' in SQL Server Books Online for object name rules.", 22932, 16, 1);

    /// <summary>Msg 22939: <c>@supports_net_changes</c> of 1 over a table without a key.</summary>
    internal static SimulatedSqlException CdcNetChangesNeedKey() =>
        new("The parameter @supports_net_changes is set to 1, but the source table does not have a primary key defined and no alternate unique index has been specified.", 22939, 16, 1);

    /// <summary>Msg 22942: a captured column list that names something else, behind the error that says what.</summary>
    internal static SimulatedSqlException CdcColumnListUnmapped(string schema, string table) =>
        new($"Columns specified in the captured column list could not be mapped to columns in source table '{schema}.{table}'. Verify that the columns specified in the parameter @captured_column_list are delimited properly and match columns in the source table.", 22942, 16, 1);

    /// <summary>Msg 22943: a captured column list leaving out the key net changes go by.</summary>
    internal static SimulatedSqlException CdcKeyNotCaptured() =>
        new("Columns used to uniquely identify a row for net change tracking must be included in the list of captured columns. Add either the primary key columns of the source table, or the columns defined for the index specified in the parameter @index_name to the list of captured columns and retry the operation.", 22943, 16, 1);

    /// <summary>Msg 22960: <c>sp_cdc_disable_table</c> naming an instance the table hasn't.</summary>
    internal static SimulatedSqlException CdcInstanceNotOfTable(string instance, string schema, string table) =>
        new($"Change data capture instance '{instance}' has not been enabled for the source table '{schema}.{table}'. Use sys.sp_cdc_help_change_data_capture to verify the capture instance name and retry the operation.", 22960, 16, 1);

    /// <summary>Msg 22962: a third capture instance of a table.</summary>
    internal static SimulatedSqlException CdcTwoInstances(string schema, string table) =>
        new($"Two capture instances already exist for source table '{schema}.{table}'. A table can have at most two capture instances. If the current tracking options are not appropriate, disable change tracking for the obsolete instance by using sys.sp_cdc_disable_table and retry the operation.", 22962, 16, 1);

    /// <summary>Msg 22963: a NULL or empty name.</summary>
    internal static SimulatedSqlException CdcParameterMissing(string parameter) =>
        new($"Parameter '{parameter}' cannot be null or empty. Specify a value for the named parameter and retry the operation.", 22963, 16, 1);

    /// <summary>Msg 22964: a low water mark that is no transaction's in <c>cdc.lsn_time_mapping</c>.</summary>
    internal static SimulatedSqlException CdcLowWaterMarkUnknown(string lsn) =>
        new($"LSN {lsn}, specified as the new low end point for change table cleanup must represent the start_lsn value of a current entry in the cdc.lsn_time_mapping table. Choose an LSN value that satisfies this requirement.", 22964, 16, 1);

    /// <summary>Msg 22973: a <c>@filegroup_name</c> the database lacks.</summary>
    internal static SimulatedSqlException CdcFilegroupNotFound(string filegroup, string database) =>
        new($"The specified filegroup '{filegroup}' is not a valid filegroup for database '{database}'. Specify a valid existing filegroup or create the named filegroup, and retry the operation.", 22973, 16, 1);

    /// <summary>Msg 22974: a source table in the <c>cdc</c> schema.</summary>
    internal static SimulatedSqlException CdcSchemaNotCapturable() =>
        new("Tables contained in the cdc schema cannot be enabled for Change Data Capture.", 22974, 16, 1);

    /// <summary>Msg 22979: dropping the key constraint a capture instance goes by, which ends the transaction as the trigger real raises it in does (Msg 3609 behind it).</summary>
    internal static SimulatedSqlException CdcKeyInUse(string index, string table) =>
        new($"The unique index '{index}' on table '{table}' is used by Change Data Capture. The constraint using this index cannot be dropped or disabled.", 22979, 16, 1);

    /// <summary>Msg 22981: asking after a table or instance that has none.</summary>
    internal static SimulatedSqlException CdcAccessDenied() =>
        new("Object does not exist or access is denied.", 22981, 16, 1);

    /// <summary>Msg 22989: <c>sp_cdc_enable_db</c> in a system database.</summary>
    internal static SimulatedSqlException CdcSystemDatabase(string database) =>
        new($"Could not enable Change Data Capture for database '{database}'. Change data capture is not supported on system databases, or on a distribution database.", 22989, 16, 1);

    /// <summary>Msg 22992: a job type other than <c>capture</c> and <c>cleanup</c>.</summary>
    internal static SimulatedSqlException CdcJobTypeInvalid(string jobType) =>
        new($"The specified @job_type, {jobType}, is not supported. The value specified for the parameter @job_type must be N'capture' to indicate a capture job, or N'cleanup' to indicate a cleanup job.", 22992, 16, 1);

    /// <summary>Msg 22850: a cleanup threshold below 1.</summary>
    internal static SimulatedSqlException CdcThresholdInvalid() =>
        new("The threshold value specified for the Change Data Capture cleanup process must be greater than 0. When creating or modifying the cleanup job, specify a positive threshold value. If this error is encountered when executing the sys.sp_cdc_cleanup_change_table stored procedure, reset the threshold value associated with the job to a non-negative value by using the sp_cdc_change_job stored procedure.", 22850, 16, 1);

    /// <summary>Msg 22895: <c>DROP USER cdc</c> while the database has change data capture.</summary>
    internal static SimulatedSqlException CdcUserInUse() =>
        new("Could not drop cdc user. CDC user is required for proper working of CDC.", 22895, 16, 1);

    /// <summary>Msg 3764: <c>DROP TABLE</c> of a table of the <c>cdc</c> schema.</summary>
    internal static SimulatedSqlException CdcTableInUse(string table, byte state = 1) =>
        new($"Cannot drop the table '{table}' because it is being used for Change Data Capture.", 3764, 16, state);

    /// <summary>Msg 4711: <c>TRUNCATE TABLE</c> of a table under change data capture.</summary>
    internal static SimulatedSqlException CannotTruncateCaptured(string table) =>
        new($"Cannot truncate table '{table}' because it is published for replication or enabled for Change Data Capture.", 4711, 16, 1);

    /// <summary>Msg 22985: asking after a table that has no capture instance.</summary>
    internal static SimulatedSqlException CdcTableNotCaptured(string schema, string table) =>
        new($"Change data capture has not been enabled for source table '{schema}.{table}'. Specify the name of a table enabled for Change Data Capture. To report on the tables enabled for Change Data Capture, query the is_tracked_by_cdc column in the sys.tables catalog view.", 22985, 16, 1);

    /// <summary>Msg 22997: a job the database hasn't got.</summary>
    internal static SimulatedSqlException CdcJobMissing(string jobType) =>
        new($"The Change Data Capture '{jobType}' job does not exist in the system table 'msdb.dbo.cdc_jobs'. Use the stored procedure 'sys.sp_cdc_add_job' to add the Change Data Capture job.", 22997, 16, 1);

    /// <summary>Msg 22996: a setting of the capture job given for the cleanup job.</summary>
    internal static SimulatedSqlException CdcCaptureSettingOfCleanupJob() =>
        new("When adding or modifying the CDC cleanup job, @pollinginterval, @maxtrans, @maxscans, and @continuous may not be assigned non-null values.", 22996, 16, 1);

    /// <summary>Msg 22995: a retention given for the capture job.</summary>
    internal static SimulatedSqlException CdcRetentionOfCaptureJob() =>
        new("A value for the parameter @retention cannot be specified when the job type is 'capture'. Specify NULL for the parameter, or omit the parameter from the statement.", 22995, 16, 1);

    /// <summary>Msg 22994: a retention out of range.</summary>
    internal static SimulatedSqlException CdcRetentionInvalid() =>
        new("The retention value specified for the Change Data Capture cleanup process must be greater than 0 and less than or equal to 52594800. When creating or modifying the cleanup job, specify a retention value (in minutes) that is within that range. If this error is encountered when executing the sys.sp_cdc_cleanup_change_table stored procedure, reset the retention value associated with the job to a non-negative value less than 52594800 by using the sp_cdc_change_job stored procedure.", 22994, 16, 1);

    /// <summary>Msg 22991: <c>@maxtrans</c> not above zero.</summary>
    internal static SimulatedSqlException CdcMaxtransInvalid() =>
        new("The value specified for the parameter @maxtrans must be greater than 0.", 22991, 16, 1);

    /// <summary>Msg 22970: <c>@maxscans</c> not above zero.</summary>
    internal static SimulatedSqlException CdcMaxscansInvalid() =>
        new("The value for parameter @maxscans specified for the Change Data Capture job must be greater than 0.", 22970, 16, 1);

    /// <summary>Msg 22990: a polling interval out of range.</summary>
    internal static SimulatedSqlException CdcPollingIntervalInvalid() =>
        new("The value specified for the parameter @pollinginterval must be greater than or equal to 0 and less than 24 hours(Max: 86399 seconds). Specify a polling interval (in seconds) that is less than 24 hours (86,400 seconds).", 22990, 16, 1);

    /// <summary>Msg 13571: capturing a system-versioned table's history.</summary>
    internal static SimulatedSqlException CdcOfHistoryTable(string table) =>
        new($"Enabling Change Data Capture for a temporal history table '{table}' is not allowed.", 13571, 16, 1);

    /// <summary>Msg 13927: capturing a node or edge table.</summary>
    internal static SimulatedSqlException CdcOfGraphTable(string table) =>
        new($"Change Data Capture is not supported for node or edge table '{table}'.", 13927, 16, 2);

    /// <summary>Msg 35353: capturing a table whose clustered index is a columnstore.</summary>
    internal static SimulatedSqlException CdcOfClusteredColumnstore(string index, string table) =>
        new($"Change Data Capture cannot be enabled on a table with a clustered columnstore index.  Consider dropping clustered columnstore index '{index}' on table '{table}'.", 35353, 16, 1);

    /// <summary>Msg 7139: a large value over <c>max text repl size</c> written to a captured column.</summary>
    internal static SimulatedSqlException CdcLargeValueTooLong(int length, int limit) =>
        new($"Length of LOB data ({length}) to be replicated exceeds configured maximum {limit}. Use the stored procedure sp_configure to increase the configured maximum value for max text repl size option, which defaults to 65536. A configured value of -1 indicates no limit, other that the limit imposed by the data type.", 7139, 16, 1);

    /// <summary>Msg 7138: <c>WRITETEXT</c> of a captured column.</summary>
    internal static SimulatedSqlException CdcColumnWriteText() =>
        new("The WRITETEXT statement is not allowed because the column is being replicated with Data Transformation Services (DTS) or tracked by Change Data Capture.", 7138, 16, 1);

    /// <summary>Msg 7137: <c>UPDATETEXT</c> of a captured column.</summary>
    internal static SimulatedSqlException CdcColumnUpdateText() =>
        new("UPDATETEXT is not allowed because the column is being processed by a concurrent snapshot or is being replicated to a non-SQL Server Subscriber or Published in a publication allowing Data Transformation Services (DTS) or tracked by Change Data Capture.", 7137, 16, 1);

    /// <summary>Msg 13521: a captured table taken as a system-versioned one's history.</summary>
    internal static SimulatedSqlException CdcOfHistoryTableToBe(string table) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because history table '{table}' is configured for change data capture. Consider dropping this configuration and trying again.", 13521, 16, 1);

    /// <summary>Msg 41385: capturing a memory-optimized table.</summary>
    internal static SimulatedSqlException CdcOfMemoryOptimizedTable() =>
        new("A memory-optimized table cannot be enabled for Change Data Capture (CDC).", 41385, 16, 1);

    /// <summary>Msg 11430: capturing an encrypted column.</summary>
    internal static SimulatedSqlException CdcOfEncryptedColumn(string column) =>
        new($"Cannot enable change data capture on column '{column}'. Change data capture is not supported for encrypted columns.", 11430, 16, 1);

    /// <summary>Msg 22838: net changes by a unique index over a nullable column.</summary>
    internal static SimulatedSqlException CdcIndexNullable(string index, string schema, string table) =>
        new($"All columns of a CDC unique index must be defined as NOT NULL. Index '{index}' selected as the CDC unique index for source table '{schema}.{table}' does not meet this requirement. Define all columns of the selected index as NOT NULL or select another unique index as the CDC index and resubmit the request.", 22838, 16, 1);
}
