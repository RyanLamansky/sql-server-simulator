using System.Globalization;
using System.Text;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// Change data capture's system procedures. What they make are ordinary
// tables and functions in a cdc schema, as on real, so that its catalog
// views, permissions and queries need nothing of their own; probed 2027-01-01
// against SQL Server 2025 throughout.
partial class Simulation
{
    internal const string CaptureSchemaName = "cdc";

    /// <summary>The name of the database user and schema change data capture keeps its objects under, quoted for a statement.</summary>
    private const string CaptureTables = """
        create table cdc.change_tables (object_id int not null, version int null, source_object_id int null, capture_instance sysname not null, start_lsn binary(10) null, end_lsn binary(10) null,
            supports_net_changes bit null, has_drop_pending bit null, role_name sysname null, index_name sysname null, filegroup_name sysname null, create_date datetime null, partition_switch bit not null default 0,
            constraint change_tables_clustered_idx primary key clustered (object_id));
        create unique nonclustered index change_tables_unique_idx on cdc.change_tables (capture_instance);
        create nonclustered index source_object_id_idx on cdc.change_tables (source_object_id);
        create table cdc.ddl_history (source_object_id int null, object_id int not null, required_column_update bit null, ddl_command nvarchar(max) null, ddl_lsn binary(10) not null, ddl_time datetime null,
            constraint ddl_history_clustered_idx primary key clustered (object_id, ddl_lsn));
        create table cdc.lsn_time_mapping (start_lsn binary(10) not null, tran_begin_time datetime null, tran_end_time datetime null, tran_id varbinary(10) null, tran_begin_lsn binary(10) null,
            constraint lsn_time_mapping_clustered_idx primary key clustered (start_lsn));
        create nonclustered index lsn_time_mapping_nonunique_idx on cdc.lsn_time_mapping (tran_end_time);
        create table cdc.captured_columns (object_id int not null, column_name sysname not null, column_id int null, column_type sysname not null, column_ordinal int not null, is_computed bit null, masking_function nvarchar(4000) null,
            constraint captured_columns_clustered_idx primary key clustered (object_id, column_ordinal));
        create table cdc.index_columns (object_id int not null, column_name sysname not null, index_ordinal tinyint not null, column_id int not null,
            constraint index_columns_clustered_idx primary key clustered (object_id, index_ordinal, column_id));
        """;

    /// <summary>
    /// Runs one of the procedures, whose parameters
    /// <see cref="BuiltInResources.SystemProcedureParameters"/> lists.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome>? InvokeCaptureProcedure(BatchContext batch, string procedure, string calledAs, string? returnCodeVar)
    {
        Func<BatchContext, SqlValue[], List<ProcArgument>, IEnumerable<SimulatedStatementOutcome>>? body = procedure switch
        {
            "sp_cdc_add_job" => this.AddCaptureJob,
            "sp_cdc_change_job" => this.ChangeCaptureJob,
            "sp_cdc_cleanup_change_table" => this.CleanUpChangeTable,
            "sp_cdc_disable_db" => this.DisableCapture,
            "sp_cdc_disable_table" => this.DisableTableCapture,
            "sp_cdc_drop_job" => this.DropCaptureJob,
            "sp_cdc_enable_db" => this.EnableCapture,
            "sp_cdc_enable_table" => this.EnableTableCapture,
            "sp_cdc_get_captured_columns" => this.CapturedColumnsOf,
            "sp_cdc_get_ddl_history" => this.CaptureDdlHistoryOf,
            "sp_cdc_help_change_data_capture" => this.HelpChangeDataCapture,
            "sp_cdc_help_jobs" => this.HelpCaptureJobs,
            "sp_cdc_scan" => this.ScanForCapture,
            "sp_cdc_start_job" => this.StartCaptureJob,
            "sp_cdc_stop_job" => this.StopCaptureJob,
            _ => null,
        };
        return body is null ? null : Run();

        IEnumerable<SimulatedStatementOutcome> Run()
        {
            var arguments = ParseExecArguments(batch.Parser, batch);
            if (batch.IsSkipping)
                yield break;
            var parameters = BuiltInResources.SystemProcedureParameters.TryGetValue(procedure, out var declared)
                ? Array.ConvertAll(declared, parameter => CaptureParameter(procedure, parameter))
                : [];
            var values = BindSystemProcedureArguments(procedure, calledAs, arguments, parameters);
            foreach (var outcome in body(batch, values, arguments))
                yield return outcome;
            SetReturnCode(batch, returnCodeVar, 0);
        }
    }

    // Every parameter defaults to NULL but for those the procedures require.
    private static SystemProcedureParameter CaptureParameter(string procedure, BuiltInResources.SystemParameter parameter)
    {
        var name = parameter.Name[1..];
        var type = parameter.UserTypeId switch
        {
            52 => SqlType.SmallInt,
            56 => SqlType.Int32,
            104 => SqlType.Bit,
            127 => SqlType.BigInt,
            173 => SqlType.GetBinary(parameter.MaxLength),
            _ => SqlType.NVarchar,
        };
        var required = (procedure, name) is ("sp_cdc_enable_table", "source_schema" or "source_name" or "role_name") or ("sp_cdc_disable_table", "source_schema" or "source_name" or "capture_instance")
            or ("sp_cdc_cleanup_change_table", "capture_instance" or "low_water_mark") or ("sp_cdc_add_job" or "sp_cdc_drop_job", "job_type") or ("sp_cdc_get_captured_columns" or "sp_cdc_get_ddl_history", "capture_instance");
        var unset = (procedure, name) is ("sp_cdc_change_job" or "sp_cdc_start_job" or "sp_cdc_stop_job", "job_type") ? SqlValue.FromNVarchar("capture") : SqlValue.Null(type);
        return new(name, type, type == SqlType.NVarchar ? parameter.MaxLength > 0 ? parameter.MaxLength / 2 : int.MaxValue : 0, required ? null : unset);
    }

    private static string? TextOf(SqlValue value) => value.IsNull ? null : value.AsString.TrimEnd(' ');

    private static ChangeDataCapture RequireCapture(BatchContext batch, string procedure, int line) =>
        batch.CurrentDatabase.ChangeDataCapture ?? throw AtSystemProcedureLine("sys." + procedure, SimulatedSqlException.CdcNotEnabledOnDatabase(batch.CurrentDatabase.Name), line);

    private static void RequireCaptureOwner(BatchContext batch, string procedure, int line)
    {
        if (!PermissionEnforcement.IsOwner(batch, batch.CurrentDatabase))
            throw AtSystemProcedureLine("sys." + procedure, SimulatedSqlException.CdcNotOwner(), line);
    }

    /// <summary>
    /// Runs statements of the procedure's own as the database's owner would,
    /// firing no trigger: real's are signed.
    /// </summary>
    private void RunCaptureStatements(BatchContext batch, string text, Database? database = null)
    {
        var connection = batch.Connection;
        var (suppressed, security) = (connection.SuppressDdlTriggers, connection.Security);
        connection.SuppressDdlTriggers = true;
        connection.Security = SessionSecurityContext.CreateDefault();
        try
        {
            foreach (var outcome in this.ExecuteDynamicBatch(batch, text, null, viaSystemProcedure: true, runsIn: database ?? batch.CurrentDatabase))
            {
                if (outcome is SimulatedErrorOutcome failed)
                    throw failed.Exception;
            }
        }
        finally
        {
            connection.Security = security;
            connection.SuppressDdlTriggers = suppressed;
        }
    }

    private static string QuotedText(string? text) => text is null ? "null" : $"N'{text.Replace("'", "''", StringComparison.Ordinal)}'";

    private static string Hex(SqlValue lsn) => "0x" + Convert.ToHexString(lsn.AsBytes);

    /// <summary><c>sys.sp_cdc_enable_db</c>: the <c>cdc</c> user and schema and the tables that describe what is captured.</summary>
    private IEnumerable<SimulatedStatementOutcome> EnableCapture(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        var database = batch.CurrentDatabase;
        if (!IsSysadminSession(batch))
            throw AtSystemProcedureLine("sys.sp_cdc_enable_db", SimulatedSqlException.CdcNotSysadmin(), 32);
        if (SystemDatabaseNames.Contains(database.Name))
            throw AtSystemProcedureLine("sys.sp_cdc_enable_db", SimulatedSqlException.CdcSystemDatabase(database.Name), 26);
        if (database.ChangeDataCapture is not null)
        {
            yield return new SimulatedInfoOutcome(SimulatedSqlException.SystemProcedureMessage(batch, "sys.sp_cdc_enable_db_internal", 39, 22905, $"Database '{database.Name}' is already enabled for Change Data Capture. Ensure that the correct database context is set, and retry the operation. To report on the databases enabled for Change Data Capture, query the is_cdc_enabled column in the sys.databases catalog view."));
            yield break;
        }
        if (database.Schemas.ContainsKey(CaptureSchemaName) || database.Principals.ContainsKey(CaptureSchemaName))
            throw AtSystemProcedureLine("sys.sp_cdc_enable_db_internal", SimulatedSqlException.CdcNameTaken(database.Name), 79);

        foreach (var outcome in InProcedureTransaction(batch, Enable()))
            yield return outcome;

        IEnumerable<SimulatedStatementOutcome> Enable()
        {
            this.RunCaptureStatements(batch, "create user cdc without login with default_schema = cdc; alter role db_owner add member cdc;");
            this.RunCaptureStatements(batch, "create schema cdc authorization cdc");
            this.RunCaptureStatements(batch, CaptureTables);
            foreach (var (_, table) in database.Schemas[CaptureSchemaName].HeapTables)
                table.IsMsShipped = table.IsCaptureTable = true;
            database.ChangeDataCapture = new(this);
            RecordDdlUndo(batch, () => database.ChangeDataCapture = null);
            yield break;
        }
    }

    /// <summary><c>sys.sp_cdc_disable_db</c>: everything the <c>cdc</c> schema holds, the schema and its user go.</summary>
    private IEnumerable<SimulatedStatementOutcome> DisableCapture(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        var database = batch.CurrentDatabase;
        if (!IsSysadminSession(batch))
            throw AtSystemProcedureLine("sys.sp_cdc_disable_db", SimulatedSqlException.CdcNotSysadmin(), 27);
        if (database.ChangeDataCapture is not { } capture)
        {
            yield return new SimulatedInfoOutcome(SimulatedSqlException.SystemProcedureMessage(batch, "sys.sp_cdc_disable_db", 35, 22901, SimulatedSqlException.CdcNotEnabledOnDatabase(database.Name).Message));
            yield break;
        }
        foreach (var outcome in InProcedureTransaction(batch, Disable()))
            yield return outcome;

        IEnumerable<SimulatedStatementOutcome> Disable()
        {
            this.DropCapture(batch, database, capture);
            foreach (var outcome in this.RemoveCaptureJobs(batch, database.Id))
                yield return outcome;
        }
    }

    /// <summary>Drops what change data capture holds in <paramref name="database"/>, all but its jobs.</summary>
    private void DropCapture(BatchContext batch, Database database, ChangeDataCapture capture)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
                SetInstances(batch, table, []);
        }
        var drops = new StringBuilder();
        var held = database.Schemas[CaptureSchemaName];
        foreach (var (_, function) in held.Functions)
            _ = drops.Append("drop function cdc.").Append(QuoteIdentifier(function.Name)).Append("; ");
        foreach (var (_, table) in held.HeapTables)
        {
            table.IsCaptureTable = false;
            RecordDdlUndo(batch, () => table.IsCaptureTable = true);
            _ = drops.Append("drop table cdc.").Append(QuoteIdentifier(table.Name)).Append("; ");
        }
        database.ChangeDataCapture = null;
        RecordDdlUndo(batch, () => database.ChangeDataCapture = capture);
        this.RunCaptureStatements(batch, drops.ToString(), database);
        this.RunCaptureStatements(batch, "drop schema cdc; alter role db_owner drop member cdc; drop user cdc;", database);
        capture.Forget();
    }

    private static void SetInstances(BatchContext batch, HeapTable table, CaptureInstance[] instances)
    {
        var before = table.CaptureInstances;
        if (before.Length == 0 && instances.Length == 0)
            return;
        table.CaptureInstances = instances;
        RecordDdlUndo(batch, () => table.CaptureInstances = before);
    }

    private static HeapTable? FindSourceTable(Database database, string schemaName, string tableName) =>
        database.Schemas.TryGetValue(schemaName, out var schema) && schema.HeapTables.TryGetValue(tableName, out var table) ? table : null;

    /// <summary>
    /// <c>sys.sp_cdc_enable_table</c>: a change table, the function or two that
    /// read it, and the rows that describe them.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> EnableTableCapture(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        const string Internal = "sys.sp_cdc_enable_table_internal";
        var database = batch.CurrentDatabase;
        var capture = RequireCapture(batch, "sp_cdc_enable_table", 46);
        RequireCaptureOwner(batch, "sp_cdc_enable_table", 37);
        var (schemaName, tableName, instanceName, roleName) = (TextOf(values[0]), TextOf(values[1]), TextOf(values[2]), TextOf(values[4]));
        var (indexName, columnList, filegroup) = (TextOf(values[5]), TextOf(values[6]), TextOf(values[7]));
        if (string.IsNullOrEmpty(schemaName))
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcParameterMissing("@source_schema"), 80);
        if (database.Collation.Equals(schemaName, CaptureSchemaName))
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcSchemaNotCapturable(), 87);
        if (string.IsNullOrEmpty(tableName))
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcParameterMissing("@source_name"), 94);
        if (FindSourceTable(database, schemaName, tableName) is not { } source)
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcSourceTableNotFound(schemaName, tableName), 106);
        if (roleName?.Length == 0)
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcRoleNameEmpty(), 141);
        var sourceName = $"{QuoteIdentifier(schemaName)}.{QuoteIdentifier(tableName)}";
        if (source.IsHistoryTable)
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcOfHistoryTable(sourceName), 151);
        if (source.GraphKind != GraphTableKind.None)
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcOfGraphTable(sourceName), 158);
        if (source.IsMemoryOptimized)
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcOfMemoryOptimizedTable(), 165);
        foreach (var index in source.Indexes)
        {
            if (index is { IsClustered: true, IsColumnstore: true })
                throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcOfClusteredColumnstore(index.Name, tableName), 319);
        }
        instanceName ??= $"{schemaName}_{tableName}";
        if (instanceName.Length == 0)
            throw AtSystemProcedureLine("sys.sp_cdc_verify_capture_instance", SimulatedSqlException.CdcInstanceNameInvalid(instanceName), 36);
        if (instanceName.Length > 100)
            throw AtSystemProcedureLine("sys.sp_cdc_verify_capture_instance", SimulatedSqlException.CdcInstanceNameTooLong(instanceName), 24);
        if (source.CaptureInstances.Length == 2)
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcTwoInstances(schemaName, tableName), 219);
        if (database.Schemas[CaptureSchemaName].HeapTables.ContainsKey(instanceName + "_CT"))
            throw AtSystemProcedureLine("sys.sp_cdc_verify_capture_instance", SimulatedSqlException.CdcInstanceNameTaken(instanceName), 47);

        // Net changes go by the index named, or else the primary key, and are
        // supported unless there is neither or the call says not to.
        var (keyName, key) = CaptureKey(source, indexName, schemaName, tableName);
        var netChanges = values[3].IsNull ? keyName is not null : values[3].AsBoolean;
        if (netChanges && keyName is null)
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcNetChangesNeedKey(), 305);
        var ordinals = columnList is null ? [.. Enumerable.Range(0, source.Columns.Length)] : ParseCapturedColumns(source, columnList, schemaName, tableName);
        if (netChanges && Array.Exists(key, ordinal => !ordinals.Contains(ordinal)))
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcKeyNotCaptured(), 439);
        foreach (var ordinal in ordinals)
        {
            if (source.Columns[ordinal].Type is EncryptedSqlType)
                throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcOfEncryptedColumn(source.Columns[ordinal].Name), 440);
        }
        if (filegroup is not null && !database.Filegroups.ContainsKey(filegroup))
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcFilegroupNotFound(filegroup, database.Name), 450);

        foreach (var outcome in InProcedureTransaction(batch, Enable()))
            yield return outcome;

        IEnumerable<SimulatedStatementOutcome> Enable()
        {
            batch.AcquireTableRedefinitionLock(source);
            var changeTable = $"cdc.{QuoteIdentifier(instanceName + "_CT")}";
            var columns = Array.ConvertAll(ordinals, ordinal => source.Columns[ordinal]);
            var names = Array.ConvertAll(columns, column => QuoteIdentifier(column.Name));
            var make = new StringBuilder();
            if (roleName is not null && !database.Principals.ContainsKey(roleName))
                _ = make.Append("create role ").Append(QuoteIdentifier(roleName)).Append("; ");
            _ = make.Append("create table ").Append(changeTable)
                .Append(" ([__$start_lsn] binary(10) not null, [__$end_lsn] binary(10) null, [__$seqval] binary(10) not null, [__$operation] int not null, [__$update_mask] varbinary(128) null");
            foreach (var column in columns)
            {
                _ = make.Append(", ").Append(QuoteIdentifier(column.Name)).Append(' ').Append(CapturedTypeOf(column))
                    .Append(column.MaskingFunction is { } mask ? $" masked with (function = '{mask.Definition.Replace("'", "''", StringComparison.Ordinal)}')" : "").Append(column.IsSparse ? " sparse null" : " null");
            }
            _ = make.Append(", [__$command_id] int null)").Append(filegroup is null ? "" : $" on {QuoteIdentifier(filegroup)}")
                .Append("; create unique clustered index ").Append(QuoteIdentifier(instanceName + "_CT_clustered_idx")).Append(" on ").Append(changeTable)
                .Append(" ([__$start_lsn], [__$command_id], [__$seqval], [__$operation]); ");
            if (netChanges)
            {
                _ = make.Append("create unique nonclustered index ").Append(QuoteIdentifier(instanceName + "_CT_idx")).Append(" on ").Append(changeTable).Append(" ([__$update_mask], ")
                    .AppendJoin(", ", key.Select(ordinal => QuoteIdentifier(source.Columns[ordinal].Name))).Append(", [__$start_lsn], [__$command_id], [__$seqval], [__$operation]); ");
            }
            this.RunCaptureStatements(batch, make.ToString());

            var table = database.Schemas[CaptureSchemaName].HeapTables[instanceName + "_CT"];
            table.IsMsShipped = table.IsCaptureTable = true;
            var lsn = ChangeDataCapture.ToLsn(capture.NextLsn());
            var now = batch.CurrentStatement.UtcNow;
            var describe = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"declare @now datetime = '{now:yyyy-MM-ddTHH:mm:ss.fff}'; insert cdc.change_tables values ({table.ObjectId}, 0, {source.ObjectId}, {QuotedText(instanceName)}, {Hex(lsn)}, null, {(netChanges ? 1 : 0)}, null, {QuotedText(roleName)}, {QuotedText(keyName)}, {QuotedText(filegroup)}, @now, {(values[8].IsNull || values[8].AsBoolean ? 1 : 0)}); insert cdc.lsn_time_mapping values ({Hex(lsn)}, @now, @now, 0x00, 0x00000000000000000000); "));
            for (var c = 0; c < columns.Length; c++)
            {
                _ = describe.Append(CultureInfo.InvariantCulture,
                    $"insert cdc.captured_columns values ({table.ObjectId}, {QuotedText(columns[c].Name)}, {columns[c].ColumnId}, {QuotedText(BaseTypeName(columns[c]))}, {c + 1}, {(columns[c].Computed is null ? 0 : 1)}, {QuotedText(columns[c].MaskingFunction?.Definition)}); ");
            }
            for (var k = 0; k < key.Length; k++)
                _ = describe.Append(CultureInfo.InvariantCulture, $"insert cdc.index_columns values ({table.ObjectId}, {QuotedText(source.Columns[key[k]].Name)}, {k + 1}, {source.Columns[key[k]].ColumnId}); ");
            this.RunCaptureStatements(batch, describe.ToString());

            this.RunCaptureStatements(batch, AllChangesFunction(instanceName, names));
            if (netChanges)
                this.RunCaptureStatements(batch, NetChangesFunction(instanceName, names, Array.ConvertAll(key, ordinal => QuoteIdentifier(source.Columns[ordinal].Name)), columns.Length));
            var grantee = roleName is null ? "public" : QuoteIdentifier(roleName);
            this.RunCaptureStatements(batch, $"grant select on cdc.{QuoteIdentifier("fn_cdc_get_all_changes_" + instanceName)} to {grantee};"
                + (netChanges ? $" grant select on cdc.{QuoteIdentifier("fn_cdc_get_net_changes_" + instanceName)} to {grantee};" : ""));

            SetInstances(batch, source, [.. source.CaptureInstances, new(instanceName, table, Array.ConvertAll(columns, static column => column.ColumnId), roleName)]);
            this.BumpSchemaVersion();
            // The database's first table brings its jobs.
            if (!this.CaptureQueryFinds(batch, string.Create(CultureInfo.InvariantCulture, $"select 1 from cdc.change_tables where object_id <> {table.ObjectId}")))
            {
                var unset = Array.ConvertAll<SqlType, SqlValue>([SqlType.Int32, SqlType.Int32, SqlType.Bit, SqlType.BigInt, SqlType.BigInt, SqlType.BigInt], SqlValue.Null);
                foreach (var outcome in this.MakeCaptureJob(batch, "capture", starts: true, unset).Concat(this.MakeCaptureJob(batch, "cleanup", starts: true, unset)))
                    yield return outcome;
            }
        }
    }

    /// <summary>The index net changes go by and its columns' ordinals; neither for a table without a primary key and no index named.</summary>
    private static (string? Name, int[] Ordinals) CaptureKey(HeapTable source, string? indexName, string schemaName, string tableName)
    {
        foreach (var key in source.KeyConstraints)
        {
            if (indexName is null ? key.Kind == KeyConstraintKind.PrimaryKey : source.Names.Equals(key.Name, indexName))
                return (key.Name, key.FullOrdinals);
        }
        if (indexName is null)
            return (null, []);
        foreach (var index in source.Indexes)
        {
            if (!source.Names.Equals(index.Name, indexName))
                continue;
            return !index.IsUnique ? throw AtSystemProcedureLine("sys.sp_cdc_verify_index_name", SimulatedSqlException.CdcIndexNotUnique(indexName, schemaName, tableName), 45)
                : Array.Exists(index.KeyFullOrdinals, ordinal => source.Columns[ordinal].Nullable) ? throw AtSystemProcedureLine("sys.sp_cdc_verify_index_name", SimulatedSqlException.CdcIndexNullable(indexName, schemaName, tableName), 59)
                : (index.Name, index.KeyFullOrdinals);
        }
        throw AtSystemProcedureLine("sys.sp_cdc_verify_index_name", SimulatedSqlException.CdcIndexNotFound(indexName, schemaName, tableName), 26);
    }

    /// <summary>A captured column list's columns, in the table's order whatever the list's.</summary>
    private static int[] ParseCapturedColumns(HeapTable source, string list, string schemaName, string tableName)
    {
        var ordinals = new SortedSet<int>();
        for (var at = 0; at <= list.Length;)
        {
            while (at < list.Length && char.IsWhiteSpace(list[at]))
                at++;
            string name;
            if (at < list.Length && list[at] is '[' or '"' && at < list.Length)
            {
                var close = list[at] == '[' ? ']' : '"';
                var text = new StringBuilder();
                for (at++; at < list.Length && (list[at] != close || (at + 1 < list.Length && list[at + 1] == close)); at++)
                {
                    if (list[at] == close)
                        at++;
                    _ = text.Append(list[at]);
                }
                name = text.ToString();
                at = list.IndexOf(',', Math.Min(at, list.Length)) is >= 0 and var next ? next : list.Length;
            }
            else
            {
                var end = list.IndexOf(',', Math.Min(at, list.Length)) is >= 0 and var comma ? comma : list.Length;
                name = list[Math.Min(at, list.Length)..end].Trim();
                at = end;
            }
            at++;
            var ordinal = Array.FindIndex(source.Columns, column => source.Names.Equals(column.Name, name));
            if (ordinal < 0)
            {
                throw SimulatedSqlException.Aggregate([
                    AtSystemProcedureLine("sys.sp_cdc_parse_captured_column_list", SimulatedSqlException.CdcColumnNotFound(name, schemaName, tableName), 60),
                    AtSystemProcedureLine("sys.sp_cdc_enable_table_internal", SimulatedSqlException.CdcColumnListUnmapped(schemaName, tableName), 387)]);
            }
            _ = ordinals.Add(ordinal);
        }
        return [.. ordinals];
    }

    /// <summary>The type a change table holds a source column as: its own, an alias's base type, and a rowversion's bytes.</summary>
    private static string CapturedTypeOf(HeapColumn column) =>
        column.Type == SqlType.RowVersion ? "binary(8)"
        : DescribeTypeName(column.Type, column.SpelledNumeric) + (column.Type.Category == SqlTypeCategory.String && column.Type.Collation is { } collation ? " collate " + collation.Name : "");

    private static string BaseTypeName(HeapColumn column) => column.Type == SqlType.RowVersion ? "timestamp" : column.Type is VectorSqlType ? "varbinary" : DescribeTypeName(column.Type, column.SpelledNumeric).Split('(')[0];

    private static string AllChangesFunction(string instance, string[] columns) => $"""
        create function cdc.{QuoteIdentifier("fn_cdc_get_all_changes_" + instance)} (@from_lsn binary(10), @to_lsn binary(10), @row_filter_option nvarchar(30))
        returns table
        as return
            select t.[__$start_lsn], t.[__$seqval], t.[__$operation], t.[__$update_mask], {string.Join(", ", columns.Select(static column => "t." + column))}
            from (select 1 as valid where sys.fn_cdc_check_parameters({QuotedText(instance)}, @from_lsn, @to_lsn, lower(rtrim(ltrim(@row_filter_option))), 0) = 1) p
            left join cdc.{QuoteIdentifier(instance + "_CT")} t on t.[__$start_lsn] >= @from_lsn and t.[__$start_lsn] <= @to_lsn
                and (t.[__$operation] in (1, 2, 4) or (t.[__$operation] = 3 and lower(rtrim(ltrim(@row_filter_option))) = N'all update old'))
            where t.[__$start_lsn] is not null
        """;

    /// <summary>
    /// The function of net changes: each key's last row in range, unless its
    /// first there was an insert and its last a delete, as an insert where its
    /// first was one and an update otherwise, a delete then an insert among
    /// them; under <c>all with mask</c> an update carries every change's bits,
    /// and under <c>all with merge</c> both are operation 5.
    /// </summary>
    private static string NetChangesFunction(string instance, string[] columns, string[] key, int captured)
    {
        var bits = new StringBuilder();
        var length = (captured + 7) / 8;
        for (var b = 1; b <= length; b++)
        {
            _ = bits.Append(b == 1 ? "" : " + ").Append("cast(");
            for (var bit = 0; bit < 8; bit++)
                _ = bits.Append(bit == 0 ? "" : " + ").Append(CultureInfo.InvariantCulture, $"max(cast(substring(m.[__$update_mask], {b}, 1) as int) & {1 << bit})");
            _ = bits.Append(" as binary(1))");
        }
        var changeTable = $"cdc.{QuoteIdentifier(instance + "_CT")}";
        var partition = string.Join(", ", key.Select(static column => "c." + column));
        return $"""
            create function cdc.{QuoteIdentifier("fn_cdc_get_net_changes_" + instance)} (@from_lsn binary(10), @to_lsn binary(10), @row_filter_option nvarchar(30))
            returns table
            as return
                select t.[__$start_lsn],
                    case when t.[__$operation] is null then null when t.[__$operation] = 1 then 1 when lower(rtrim(ltrim(@row_filter_option))) = N'all with merge' then 5 when t.first_operation = 2 then 2 else 4 end as [__$operation],
                    case when t.[__$operation] <> 1 and t.first_operation <> 2 and lower(rtrim(ltrim(@row_filter_option))) = N'all with mask'
                        then (select cast({bits} as varbinary(128)) from {changeTable} m where m.[__$start_lsn] >= @from_lsn and m.[__$start_lsn] <= @to_lsn and m.[__$operation] <> 3 and {string.Join(" and ", key.Select(static column => $"m.{column} = t.{column}"))})
                        end as [__$update_mask],
                    {string.Join(", ", columns.Select(static column => "t." + column))}
                from (select 1 as valid where sys.fn_cdc_check_parameters({QuotedText(instance)}, @from_lsn, @to_lsn, lower(rtrim(ltrim(@row_filter_option))), 1) = 1) p
                left join (select c.*,
                        row_number() over (partition by {partition} order by c.[__$start_lsn] desc, c.[__$command_id] desc, c.[__$seqval] desc, c.[__$operation] desc) as from_last,
                        first_value(c.[__$operation]) over (partition by {partition} order by c.[__$start_lsn], c.[__$command_id], c.[__$seqval], c.[__$operation] rows unbounded preceding) as first_operation
                    from {changeTable} c
                    where c.[__$start_lsn] >= @from_lsn and c.[__$start_lsn] <= @to_lsn and c.[__$operation] <> 3) t on t.from_last = 1
                where t.from_last = 1 and not (t.first_operation = 2 and t.[__$operation] = 1)
            """;
    }

    /// <summary><c>sys.sp_cdc_disable_table</c>: an instance of the table, or <c>all</c> of them, and what it was made of.</summary>
    private IEnumerable<SimulatedStatementOutcome> DisableTableCapture(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        const string Internal = "sys.sp_cdc_disable_table_internal";
        _ = RequireCapture(batch, "sp_cdc_disable_table", 25);
        RequireCaptureOwner(batch, "sp_cdc_disable_table", 16);
        var database = batch.CurrentDatabase;
        var (schemaName, tableName, instanceName) = (TextOf(values[0]), TextOf(values[1]), TextOf(values[2]));
        if (string.IsNullOrEmpty(schemaName))
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcParameterMissing("@source_schema"), 34);
        if (string.IsNullOrEmpty(tableName))
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcParameterMissing("@source_name"), 42);
        if (FindSourceTable(database, schemaName, tableName) is not { } source)
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcSourceTableNotFound(schemaName, tableName), 58);
        var all = instanceName is not null && BuiltInToken.Equals(instanceName, "all");
        var dropped = Array.FindAll(source.CaptureInstances, instance => all || (instanceName is not null && database.Collation.Equals(instance.Name, instanceName)));
        if (dropped.Length == 0)
        {
            if (all)
                yield break;
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcInstanceNotOfTable(instanceName ?? "(null)", schemaName, tableName), 75);
        }
        foreach (var outcome in InProcedureTransaction(batch, Disable()))
            yield return outcome;

        IEnumerable<SimulatedStatementOutcome> Disable()
        {
            batch.AcquireTableRedefinitionLock(source);
            this.DropInstances(batch, source, dropped);
            yield break;
        }
    }

    /// <summary>
    /// Drops instances of <paramref name="source"/> with their change tables
    /// and functions, as asked or as the table itself goes, which real's
    /// capture finds at its next scan.
    /// </summary>
    private void DropInstances(BatchContext batch, HeapTable source, CaptureInstance[] dropped)
    {
        SetInstances(batch, source, Array.FindAll(source.CaptureInstances, instance => !dropped.Contains(instance)));
        foreach (var instance in dropped)
        {
            var table = instance.ChangeTable;
            table.IsCaptureTable = false;
            RecordDdlUndo(batch, () => table.IsCaptureTable = true);
            this.RunCaptureStatements(batch, string.Create(CultureInfo.InvariantCulture, $"""
                drop function if exists cdc.{QuoteIdentifier("fn_cdc_get_all_changes_" + instance.Name)}; drop function if exists cdc.{QuoteIdentifier("fn_cdc_get_net_changes_" + instance.Name)};
                drop table cdc.{QuoteIdentifier(table.Name)};
                delete cdc.captured_columns where object_id = {table.ObjectId}; delete cdc.index_columns where object_id = {table.ObjectId};
                delete cdc.ddl_history where object_id = {table.ObjectId}; delete cdc.change_tables where object_id = {table.ObjectId};
                """), source.OwningDatabase);
        }
        this.BumpSchemaVersion();
    }

    /// <summary><c>sys.sp_cdc_scan</c>: real's reading of the log on demand, when the capture is behind here.</summary>
    private IEnumerable<SimulatedStatementOutcome> ScanForCapture(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        _ = RequireCapture(batch, "sp_cdc_scan", 53);
        RequireCaptureOwner(batch, "sp_cdc_scan", 45);
        this.CaptureQueued();
        yield break;
    }

    /// <summary>
    /// <c>sys.sp_cdc_cleanup_change_table</c>: the rows of an instance ahead of
    /// the low water mark go, which becomes the instance's first, and so do
    /// the transactions no instance reaches back to.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> CleanUpChangeTable(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        const string Procedure = "sys.sp_cdc_cleanup_change_table";
        var database = batch.CurrentDatabase;
        if (database.ChangeDataCapture is null)
            throw AtSystemProcedureLine(Procedure, SimulatedSqlException.CdcCleanupNotEnabled(database.Name), 28);
        RequireCaptureOwner(batch, "sp_cdc_cleanup_change_table", 19);
        if (!values[2].IsNull && values[2].AsInt64 <= 0)
            throw AtSystemProcedureLine(Procedure, SimulatedSqlException.CdcThresholdInvalid(), 35);
        this.CaptureQueued();
        var schema = database.Schemas[CaptureSchemaName];
        if (!values[1].IsNull)
        {
            var mark = Hex(values[1]);
            if (!this.CaptureQueryFinds(batch, $"select 1 from cdc.lsn_time_mapping where start_lsn = {mark}"))
                throw AtSystemProcedureLine(Procedure, SimulatedSqlException.CdcLowWaterMarkUnknown(string.Concat("0X", mark.AsSpan(2))), 48);
            if (schema.HeapTables.TryGetValue(TextOf(values[0]) + "_CT", out var table))
            {
                this.RunCaptureStatements(batch, string.Create(CultureInfo.InvariantCulture, $"""
                    declare @first binary(10) = (select min(start_lsn) from cdc.lsn_time_mapping where tran_end_time = (select tran_end_time from cdc.lsn_time_mapping where start_lsn = {mark}));
                    delete cdc.{QuoteIdentifier(table.Name)} where [__$start_lsn] < @first;
                    update cdc.change_tables set start_lsn = {mark} where object_id = {table.ObjectId} and start_lsn < {mark};
                    delete cdc.lsn_time_mapping where start_lsn < (select min(start_lsn) from cdc.change_tables) and start_lsn < @first;
                    """));
            }
        }
        yield break;
    }

    /// <summary>Whether a capture instance of <paramref name="table"/> tells its rows apart by the key or index of that name.</summary>
    private bool CaptureGoesBy(BatchContext batch, HeapTable table, string keyName) =>
        this.CaptureQueryFinds(batch, string.Create(CultureInfo.InvariantCulture, $"select 1 from cdc.change_tables where source_object_id = {table.ObjectId} and index_name = {QuotedText(keyName)}"), table.OwningDatabase);

    private bool CaptureQueryFinds(BatchContext batch, string query, Database? database = null)
    {
        foreach (var outcome in this.ExecuteDynamicBatch(batch, query, null, viaSystemProcedure: true, runsIn: database ?? batch.CurrentDatabase))
        {
            if (outcome is SimulatedSqlResultSet rows)
                return rows.MaterializeRows() != 0;
        }
        return false;
    }

    /// <summary>
    /// Runs a query of a procedure's own as the database's owner would, over
    /// the instances the caller may know of: all, for an owner, and for
    /// another one those whose captured columns it may all select and whose
    /// role it is in.
    /// </summary>
    private List<SimulatedStatementOutcome> CaptureInstanceQuery(BatchContext batch, Func<string, string> query)
    {
        var database = batch.CurrentDatabase;
        var visible = "1 = 1";
        if (!PermissionEnforcement.IsOwner(batch, database))
        {
            var readable = new List<int>();
            foreach (var (_, schema) in database.Schemas)
            {
                foreach (var (_, table) in schema.HeapTables)
                {
                    foreach (var instance in table.CaptureInstances)
                    {
                        var name = QuotedText($"{QuoteIdentifier(schema.Name)}.{QuoteIdentifier(table.Name)}");
                        var columns = Array.FindAll(table.Columns, column => instance.ColumnIds.Contains(column.ColumnId));
                        if (this.CaptureQueryFinds(batch, $"select 1 where {(instance.RoleName is null ? "1 = 1" : $"is_rolemember({QuotedText(instance.RoleName)}) = 1")}{string.Concat(columns.Select(column => $" and has_perms_by_name({name}, 'OBJECT', 'SELECT', {QuotedText(column.Name)}, 'COLUMN') = 1"))}"))
                            readable.Add(instance.ChangeTable.ObjectId);
                    }
                }
            }
            visible = readable.Count == 0 ? "1 = 0" : string.Create(CultureInfo.InvariantCulture, $"t.object_id in ({string.Join(", ", readable)})");
        }
        var security = batch.Connection.Security;
        batch.Connection.Security = SessionSecurityContext.CreateDefault();
        try
        {
            var outcomes = new List<SimulatedStatementOutcome>();
            foreach (var outcome in this.ExecuteDynamicBatch(batch, query(visible), null, viaSystemProcedure: true, runsIn: database))
            {
                if (outcome is SimulatedSqlResultSet rows)
                    _ = rows.MaterializeRows();
                outcomes.Add(outcome);
            }
            return outcomes;
        }
        finally
        {
            batch.Connection.Security = security;
        }
    }

    private const string CaptureInstanceColumns = """
        s.name as source_schema, o.name as source_table, t.capture_instance, t.object_id, t.source_object_id, t.start_lsn, t.end_lsn, t.supports_net_changes, t.has_drop_pending, t.role_name, t.index_name, t.filegroup_name, t.create_date,
        (select string_agg(cast(quotename(i.column_name) as nvarchar(max)), N', ') within group (order by i.index_ordinal) from cdc.index_columns i where i.object_id = t.object_id) as index_column_list,
        (select string_agg(cast(quotename(c.column_name) as nvarchar(max)), N', ') within group (order by c.column_ordinal) from cdc.captured_columns c where c.object_id = t.object_id) as captured_column_list
        """;

    /// <summary><c>sys.sp_cdc_help_change_data_capture</c>: the instances of a table, or every one.</summary>
    private List<SimulatedStatementOutcome> HelpChangeDataCapture(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        _ = RequireCapture(batch, "sp_cdc_help_change_data_capture", 19);
        var (schemaName, tableName) = (TextOf(values[0]), TextOf(values[1]));
        var named = schemaName is not null || tableName is not null;
        if (named)
        {
            if (schemaName is null || tableName is null || FindSourceTable(batch.CurrentDatabase, schemaName, tableName) is not { } source)
                throw AtSystemProcedureLine("sys.sp_cdc_get_capture_instances", SimulatedSqlException.CdcAccessDenied(), 41);
            if (source.CaptureInstances.Length == 0)
                throw AtSystemProcedureLine("sys.sp_cdc_get_capture_instances", SimulatedSqlException.CdcTableNotCaptured(schemaName, tableName), 54);
        }
        return this.CaptureInstanceQuery(batch, visible =>
            $"select {CaptureInstanceColumns} from cdc.change_tables t join sys.tables o on o.object_id = t.source_object_id join sys.schemas s on s.schema_id = o.schema_id where {visible}{(named ? $" and s.name = {QuotedText(schemaName)} and o.name = {QuotedText(tableName)}" : "")} order by t.source_object_id, t.object_id");
    }

    /// <summary><c>sys.sp_cdc_get_captured_columns</c>: an instance's columns with the types they have now.</summary>
    private List<SimulatedStatementOutcome> CapturedColumnsOf(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        _ = RequireCapture(batch, "sp_cdc_get_captured_columns", 14);
        return this.CaptureInstanceQuery(batch, visible => $"""
            select s.name as source_schema, o.name as source_table, t.capture_instance, c.column_name, c.column_id, c.column_ordinal, c.column_type as data_type,
                case when c.column_type in (N'char', N'varchar', N'binary', N'varbinary', N'xml', N'geography', N'geometry', N'hierarchyid') then f.max_length when c.column_type in (N'nchar', N'nvarchar') then case f.max_length when -1 then -1 else f.max_length / 2 end when c.column_type in (N'text', N'image') then 2147483647 when c.column_type = N'ntext' then 1073741823 when c.column_type = N'sql_variant' then 0 end as character_maximum_length,
                cast(case when f.precision > 0 and c.column_type not in (N'date', N'time', N'datetime', N'datetime2', N'datetimeoffset', N'smalldatetime', N'bit') then f.precision end as tinyint) as numeric_precision,
                cast(case when c.column_type in (N'int', N'bigint', N'smallint', N'tinyint', N'decimal', N'numeric', N'money', N'smallmoney') then 10 when c.column_type in (N'float', N'real') then 2 end as smallint) as numeric_precision_radix,
                cast(case when c.column_type in (N'int', N'bigint', N'smallint', N'tinyint', N'decimal', N'numeric', N'money', N'smallmoney') then f.scale end as int) as numeric_scale,
                cast(case when c.column_type in (N'time', N'datetime2', N'datetimeoffset') then f.scale when c.column_type = N'datetime' then 3 when c.column_type in (N'date', N'smalldatetime') then 0 end as smallint) as datetime_precision
            from cdc.change_tables t join sys.tables o on o.object_id = t.source_object_id join sys.schemas s on s.schema_id = o.schema_id join cdc.captured_columns c on c.object_id = t.object_id
                join sys.columns f on f.object_id = t.object_id and f.name = c.column_name
            where t.capture_instance = {QuotedText(TextOf(values[0]))} and {visible} order by c.column_ordinal
            """);
    }

    /// <summary><c>sys.sp_cdc_get_ddl_history</c>: what <c>ALTER TABLE</c> did to an instance's source since.</summary>
    private List<SimulatedStatementOutcome> CaptureDdlHistoryOf(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        _ = RequireCapture(batch, "sp_cdc_get_ddl_history", 19);
        return this.CaptureInstanceQuery(batch, visible => $"""
            select s.name as source_schema, o.name as source_table, t.capture_instance, h.required_column_update, h.ddl_command, h.ddl_lsn, h.ddl_time
            from cdc.change_tables t join sys.tables o on o.object_id = t.source_object_id join sys.schemas s on s.schema_id = o.schema_id join cdc.ddl_history h on h.object_id = t.object_id
            where t.capture_instance = {QuotedText(TextOf(values[0]))} and {visible} order by h.ddl_lsn
            """);
    }
}
