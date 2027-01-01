using System.Collections.Frozen;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

internal static partial class BuiltInResources
{
    private static void RegisterCoreObjects(Dictionary<string, CatalogView> views)
    {
        void Sys(string name, HeapColumn[] columns, Func<Parser.BatchContext, Database, IEnumerable<SqlValue[]>> rows) =>
            views["sys." + name] = new CatalogView(name, columns, rows);
        // Pushdown-aware sys.<view>: `filtered` is the single source of truth —
        // the plain (unfiltered) generator just calls it with CatalogFilter.None,
        // so the full-scan and pushed-scan paths can't drift. `pushdownColumns`
        // lists the view columns a WHERE equality may push into `filtered`.
        void SysP(string name, HeapColumn[] columns, string[] pushdownColumns, Func<Parser.BatchContext, Database, CatalogFilter, IEnumerable<SqlValue[]>> filtered) =>
            views["sys." + name] = new CatalogView(name, columns, (batch, database) => filtered(batch, database, CatalogFilter.None), filteredRowGenerator: filtered, pushdownColumns: pushdownColumns);
        // sys.schemas: (name sysname, schema_id int, principal_id int null).
        // Real SQL Server ships thirteen fixed schemas in every database — dbo,
        // guest, INFORMATION_SCHEMA, sys, plus one per fixed database role
        // (db_owner … db_denydatawriter). The simulator only materializes dbo /
        // INFORMATION_SCHEMA / sys as object-hosting Schema instances; guest and
        // the nine role-named schemas exist purely for catalog fidelity, so they
        // are injected here rather than backing them with empty Schema objects.
        // principal_id matches real (probe-confirmed 2026-07-23): every fixed
        // schema is owned by the like-named/like-id principal, so
        // principal_id = schema_id for schema_id ≤ 4 or ≥ 16384; a user schema
        // (ids 5..16383) reports the owner it carries, dbo unless a
        // CREATE SCHEMA … AUTHORIZATION named another.
        Sys("schemas",
        [
            new("name", SqlType.SystemName, 128, false),
            new("schema_id", SqlType.Int32, null, false),
            new("principal_id", SqlType.Int32, null, true),
        ], (batch, database) =>
        {
            var rows = new List<SqlValue[]>();
            foreach (var (_, s) in database.Schemas)
                rows.Add(SchemaRow(s.Name, s.SchemaId, s.PrincipalId));
            foreach (var (name, id) in FixedCatalogOnlySchemas)
            {
                if (!database.Schemas.ContainsKey(name))
                    rows.Add(SchemaRow(name, id, Ownership.SchemaOwnerId(database, id)));
            }

            rows.Sort((a, b) => a[1].AsInt32.CompareTo(b[1].AsInt32));
            return rows;
        });

        // sys.tables: object_id / name / schema_id / type / type_desc /
        // create_date / modify_date / is_ms_shipped + temporal_type /
        // temporal_type_desc / history_table_id (temporal-table state).
        // Real SQL Server has many more columns; the shipped subset covers
        // the dominant query shapes. type is char(2) with trailing space
        // ('U ') — probe-confirmed.
        var tableType = SqlValue.FromChar(charTwo, "U ");
        var tableTypeDesc = SqlValue.FromNVarchar("USER_TABLE");
        // temporal_type: 0 = NON_TEMPORAL_TABLE, 1 = HISTORY_TABLE,
        // 2 = SYSTEM_VERSIONED_TEMPORAL_TABLE (probe-confirmed).
        var temporalTypeNone = SqlValue.FromByte(0);
        var temporalTypeHistory = SqlValue.FromByte(1);
        var temporalTypeBase = SqlValue.FromByte(2);
        var temporalDescNone = SqlValue.FromNVarchar("NON_TEMPORAL_TABLE");
        var temporalDescHistory = SqlValue.FromNVarchar("HISTORY_TABLE");
        var temporalDescBase = SqlValue.FromNVarchar("SYSTEM_VERSIONED_TEMPORAL_TABLE");
        var falseTableFlag = SqlValue.FromBoolean(false);
        var ledgerTypeNone = SqlValue.FromByte(0);
        SqlValue[] lockEscalationDesc =
        [
            SqlValue.FromString(nvarchar60Catalog, "TABLE"),
            SqlValue.FromString(nvarchar60Catalog, "DISABLE"),
            SqlValue.FromString(nvarchar60Catalog, "AUTO"),
        ];
        // history_retention_period_unit_desc's five spellings, preallocated so
        // the projection doesn't format one per row.
        var retentionInfinite = SqlValue.FromString(nvarchar60Catalog, "INFINITE");
        var retentionDay = SqlValue.FromString(nvarchar60Catalog, "DAY");
        var retentionWeek = SqlValue.FromString(nvarchar60Catalog, "WEEK");
        var retentionMonth = SqlValue.FromString(nvarchar60Catalog, "MONTH");
        var retentionYear = SqlValue.FromString(nvarchar60Catalog, "YEAR");
        SqlValue RetentionUnitDescription(HistoryRetentionUnit unit) => unit switch
        {
            HistoryRetentionUnit.Day => retentionDay,
            HistoryRetentionUnit.Week => retentionWeek,
            HistoryRetentionUnit.Month => retentionMonth,
            HistoryRetentionUnit.Year => retentionYear,
            _ => retentionInfinite,
        };
        var durabilityDescSchemaAndData = SqlValue.FromString(nvarchar60Catalog, "SCHEMA_AND_DATA");
        var durabilityDescSchemaOnly = SqlValue.FromString(nvarchar60Catalog, "SCHEMA_ONLY");
        Sys("tables",
        [
            new("object_id", SqlType.Int32, null, false),
            new("name", SqlType.SystemName, 128, false),
            new("schema_id", SqlType.Int32, null, false),
            // The explicit owner ALTER AUTHORIZATION set, NULL when ownership
            // follows the schema. SMO's CREATE-scripting table query reads it.
            new("principal_id", SqlType.Int32, null, true),
            new("type", charTwo, 2, true),
            new("type_desc", nvarchar60Catalog, 60, true),
            new("create_date", SqlType.DateTime, null, false),
            new("modify_date", SqlType.DateTime, null, false),
            new("is_ms_shipped", SqlType.Bit, null, false),
            new("temporal_type", SqlType.TinyInt, null, true),
            new("temporal_type_desc", nvarchar60Catalog, 60, true),
            new("history_table_id", SqlType.Int32, null, true),
            // Table-flavor flags SMO's Object-Explorer Tables node filters on.
            // is_node / is_edge report a graph table and is_memory_optimized a
            // memory-optimized one; the other kinds (filetable,
            // external/PolyBase, ledger) aren't modeled, so each ships as a
            // constant 0. ledger_type is tinyint (0 = NON_LEDGER_TABLE,
            // probe-confirmed non-null on SQL Server 2025). See docs/catalog-views.md.
            new("is_memory_optimized", SqlType.Bit, null, true),
            new("is_filetable", SqlType.Bit, null, true),
            new("is_external", SqlType.Bit, null, false),
            new("is_node", SqlType.Bit, null, true),
            new("is_edge", SqlType.Bit, null, true),
            // Only memory-optimized tables have a non-default durability, a
            // SCHEMA_ONLY one reporting 1. SMO's CREATE-scripting table query
            // reads it.
            new("durability", SqlType.TinyInt, null, true),
            new("durability_desc", nvarchar60Catalog, 60, true),
            new("ledger_type", SqlType.TinyInt, null, true),
            // Ledger isn't modeled, so ledger_view_id (the object_id of the
            // ledger view over an append-only / updatable ledger table) is
            // always NULL — SMO's CREATE-scripting table query selects
            // t.ledger_view_id to detect a ledger table.
            new("ledger_view_id", SqlType.Int32, null, true),
            // uses_ansi_nulls reflects the session SET ANSI_NULLS state
            // captured at CREATE TABLE (SchemaObject.UsesAnsiNulls) — a table
            // created under OFF reports 0, matching real. is_dropped_ledger_table
            // is 0 (ledger unmodeled); SMO's CREATE-scripting table query reads
            // both.
            new("uses_ansi_nulls", SqlType.Bit, null, true),
            new("is_dropped_ledger_table", SqlType.Bit, null, true),
            // Lock escalation reports what ALTER TABLE … SET (LOCK_ESCALATION)
            // recorded, TABLE by default. SMO's CREATE-scripting table query
            // reads lock_escalation to emit the option when it differs from
            // the default.
            new("lock_escalation", SqlType.TinyInt, null, true),
            new("lock_escalation_desc", nvarchar60Catalog, 60, true),
            // FILESTREAM isn't modeled, so filestream_data_space_id is always
            // NULL — SMO's index-scripting query LEFT JOINs sys.data_spaces on
            // it to detect a FILESTREAM filegroup / partition scheme.
            new("filestream_data_space_id", SqlType.Int32, null, true),
            // The simulator models a single implicit PRIMARY filegroup with no
            // separate LOB data space, so lob_data_space_id is a constant 0
            // (probe-confirmed non-null; 0 = no distinct LOB filegroup). SMO's
            // CREATE-scripting table query LEFT JOINs sys.data_spaces on it to
            // emit the TEXTIMAGE_ON clause; 0 suppresses it, matching the
            // single-filegroup model.
            new("lob_data_space_id", SqlType.Int32, null, false),
            // The high-water mark of column ids handed out for this table.
            // Equals the column count until a DROP COLUMN, after which it
            // stays put while the count falls — and the next added column
            // takes watermark + 1 rather than reusing the hole.
            new("max_column_id_used", SqlType.Int32, null, false),
            // Transactional / merge replication isn't modeled, so no table is an
            // article — is_replicated is a constant 0 (nullable in real SQL
            // Server). SMO's Table property-bag query projects tbl.is_replicated
            // AS [Replicated]; without the column the whole bag query fails
            // Msg 207 and every Table property errors.
            new("is_replicated", SqlType.Bit, null, true),
            // lock_on_bulk_load is what sp_tableoption set, 0 on a fresh
            // table (probe-confirmed bit non-null on SQL Server 2025). DacFx's
            // bacpac-export reverse-engineering reads
            // CAST([st].[lock_on_bulk_load] AS bit).
            new("lock_on_bulk_load", SqlType.Bit, null, false),
            // Replication isn't modeled, so the remaining publication flags
            // are constant 0 alongside is_replicated. DacFx's table
            // reverse-engineering reads all four in one ReplInfo CASE.
            new("is_merge_published", SqlType.Bit, null, true),
            new("is_schema_published", SqlType.Bit, null, false),
            new("is_published", SqlType.Bit, null, false),
            // Remaining columns DacFx's SqlTable reverse-engineering reads.
            // text-in-row and large-value placement are sp_tableoption's, CDC
            // and Stretch aren't modeled (constant 0 / false); the temporal history
            // retention triple carries the table's HISTORY_RETENTION_PERIOD on
            // a versioned table — -1 / -1 / INFINITE until one is set — and is
            // NULL on history and non-temporal tables (all probe-confirmed
            // against SQL Server 2025).
            new("text_in_row_limit", SqlType.Int32, null, true),
            new("large_value_types_out_of_row", SqlType.Bit, null, true),
            new("is_tracked_by_cdc", SqlType.Bit, null, true),
            new("is_remote_data_archive_enabled", SqlType.Bit, null, true),
            new("history_retention_period", SqlType.Int32, null, true),
            new("history_retention_period_unit", SqlType.Int32, null, true),
            new("history_retention_period_unit_desc", NVarcharSqlType.Get(10, Collation.Catalog, Coercibility.Implicit), 10, true),
        ], (batch, database) =>
            database.Schemas.EnumerateValues()
                .SelectMany(s => CatalogTables(s, batch))
                .OrderBy(t => t.ObjectId)
                .Select(t =>
                {
                    var (tt, ttd, htid) = (t.SystemVersioning, t.IsHistoryTable) switch
                    {
                        ({ } hist, _) => (temporalTypeBase, temporalDescBase, SqlValue.FromInt32(hist.ObjectId)),
                        (_, true) => (temporalTypeHistory, temporalDescHistory, SqlValue.Null(SqlType.Int32)),
                        _ => (temporalTypeNone, temporalDescNone, SqlValue.Null(SqlType.Int32)),
                    };
                    return new SqlValue[]
                    {
                        SqlValue.FromInt32(t.ObjectId),
                        SqlValue.FromSystemName(t.CatalogName),
                        SqlValue.FromInt32(t.SchemaId),
                        Ownership.PrincipalIdValue(t.OwnerPrincipalId),
                        tableType,
                        tableTypeDesc,
                        SqlValue.FromDateTime(t.CreateDate),
                        SqlValue.FromDateTime(t.ModifyDate),
                        t.IsMsShipped ? msShippedValue : notMsShipped,
                        tt,
                        ttd,
                        htid,
                        SqlValue.FromBoolean(t.IsMemoryOptimized),
                        falseTableFlag,
                        falseTableFlag,
                        SqlValue.FromBoolean(t.GraphKind == GraphTableKind.Node),
                        SqlValue.FromBoolean(t.GraphKind == GraphTableKind.Edge),
                        SqlValue.FromByte(t.Durability),
                        t.Durability == 1 ? durabilityDescSchemaOnly : durabilityDescSchemaAndData,
                        ledgerTypeNone,
                        SqlValue.Null(SqlType.Int32),
                        SqlValue.FromBoolean(t.UsesAnsiNulls),
                        falseTableFlag,
                        SqlValue.FromByte(t.LockEscalation),
                        lockEscalationDesc[t.LockEscalation],
                        SqlValue.Null(SqlType.Int32), // filestream_data_space_id
                        // lob_data_space_id names the filegroup holding the
                        // table's LOB allocation unit once any column is
                        // LOB-eligible — varchar/nvarchar/varbinary(MAX),
                        // text/ntext/image, xml, geography/geometry — and 0
                        // otherwise (probe-confirmed; hierarchyid and
                        // sql_variant leave it 0) — the partition scheme's id
                        // for a table on one (probed 2026-09-27 against SQL
                        // Server 2025).
                        // A memory-optimized table keeps no LOB allocation unit
                        // on a rows filegroup.
                        SqlValue.FromInt32(t.HasLobColumn() && !t.IsMemoryOptimized ? t.Partitioning?.Scheme.DataSpaceId ?? t.LobFilegroupId : 0),
                        SqlValue.FromInt32(t.MaxColumnIdUsed),
                        SqlValue.FromBoolean(t.CaptureInstances.Length != 0), // is_replicated
                        SqlValue.FromBoolean(t.LockOnBulkLoad), // lock_on_bulk_load
                        falseTableFlag, // is_merge_published
                        falseTableFlag, // is_schema_published
                        falseTableFlag, // is_published
                        SqlValue.FromInt32(t.TextInRowLimit), // text_in_row_limit
                        SqlValue.FromBoolean(t.LargeValueTypesOutOfRow), // large_value_types_out_of_row
                        SqlValue.FromBoolean(t.CaptureInstances.Length != 0), // is_tracked_by_cdc
                        falseTableFlag, // is_remote_data_archive_enabled
                        t.SystemVersioning is not null ? SqlValue.FromInt32(t.HistoryRetentionPeriod) : SqlValue.Null(SqlType.Int32),
                        t.SystemVersioning is not null ? SqlValue.FromInt32((int)t.HistoryRetentionUnit) : SqlValue.Null(SqlType.Int32),
                        t.SystemVersioning is not null ? RetentionUnitDescription(t.HistoryRetentionUnit) : SqlValue.Null(nvarchar60Catalog),
                    };
                }));

        // sys.objects: every <see cref="SchemaObject"/> emits one row, plus
        // one extra row per HeapTable PK / UQ / DEFAULT / CHECK / FOREIGN KEY
        // constraint linked via parent_object_id. type / type_desc come from
        // the SchemaObject's own ObjectTypeCode / ObjectTypeDescription
        // (probe-confirmed values: 'U ' / USER_TABLE, 'V ' / VIEW,
        // 'P ' / SQL_STORED_PROCEDURE, 'FN' / SQL_SCALAR_FUNCTION,
        // 'IF' / SQL_INLINE_TABLE_VALUED_FUNCTION, 'TR' / SQL_TRIGGER).
        // Constraint codes ('PK', 'UQ', 'D ', 'C ', 'F ') live outside the
        // SchemaObject contract since constraints aren't first-class schema
        // objects.
        var pkType = SqlValue.FromChar(charTwo, "PK");
        var pkTypeDesc = SqlValue.FromNVarchar("PRIMARY_KEY_CONSTRAINT");
        var uqType = SqlValue.FromChar(charTwo, "UQ");
        var uqTypeDesc = SqlValue.FromNVarchar("UNIQUE_CONSTRAINT");
        var checkType = SqlValue.FromChar(charTwo, "C ");
        var checkTypeDesc = SqlValue.FromNVarchar("CHECK_CONSTRAINT");
        var zeroParent = SqlValue.FromInt32(0);
        Sys("objects",
        [
            new("object_id", SqlType.Int32, null, false),
            new("name", SqlType.SystemName, 128, false),
            new("schema_id", SqlType.Int32, null, false),
            new("parent_object_id", SqlType.Int32, null, false),
            // The explicit owner ALTER AUTHORIZATION set, NULL when ownership
            // follows the schema (always for a trigger or constraint). SMO's
            // Object-Explorer function / procedure / sequence enumeration
            // reads ISNULL(o.principal_id, OBJECTPROPERTY(o.object_id,'OwnerId')).
            new("principal_id", SqlType.Int32, null, true),
            new("type", charTwo, 2, true),
            new("type_desc", nvarchar60Catalog, 60, true),
            new("create_date", SqlType.DateTime, null, false),
            new("modify_date", SqlType.DateTime, null, false),
            new("is_ms_shipped", SqlType.Bit, null, false),
            new("is_published", SqlType.Bit, null, false),
            new("is_schema_published", SqlType.Bit, null, false),
        ], (batch, database) =>
            EnumerateObjects(batch, database, charTwo, pkType, pkTypeDesc, uqType, uqTypeDesc, checkType, checkTypeDesc, zeroParent, notMsShipped));

        // sys.all_objects: sys.objects plus sys.system_objects, as real
        // lists it (probed 2026-09-24).
        Sys("all_objects",
        [
            new("object_id", SqlType.Int32, null, false),
            new("name", SqlType.SystemName, 128, false),
            new("schema_id", SqlType.Int32, null, false),
            new("parent_object_id", SqlType.Int32, null, false),
            new("principal_id", SqlType.Int32, null, true),
            new("type", charTwo, 2, true),
            new("type_desc", nvarchar60Catalog, 60, true),
            new("create_date", SqlType.DateTime, null, false),
            new("modify_date", SqlType.DateTime, null, false),
            new("is_ms_shipped", SqlType.Bit, null, true),
            new("is_published", SqlType.Bit, null, true),
            new("is_schema_published", SqlType.Bit, null, true),
        ], (batch, database) =>
            EnumerateObjects(batch, database, charTwo, pkType, pkTypeDesc, uqType, uqTypeDesc, checkType, checkTypeDesc, zeroParent, notMsShipped)
                .Concat(EnumerateSystemObjectsAsObjects(zeroParent)));

        // sys.synonyms: schema-scoped synonym catalog, one row per CREATE
        // SYNONYM. SSMS's "Edit Top 200 Rows" commit probes whether the edit
        // target is a synonym via a three-part `[db].sys.synonyms` read, so the
        // view must resolve through that form as well as the plain one. Column
        // shape probe-confirmed against SQL Server 2025 (name sysname,
        // base_object_name nvarchar(1035), type char(2), type_desc nvarchar(60));
        // a sample row confirms principal_id NULL, parent_object_id 0, and the
        // three is_* flags 0.
        Sys("synonyms",
        [
            new("name", SqlType.SystemName, 128, false),
            new("object_id", SqlType.Int32, null, false),
            new("principal_id", SqlType.Int32, null, true),
            new("schema_id", SqlType.Int32, null, false),
            new("parent_object_id", SqlType.Int32, null, false),
            new("type", charTwo, 2, true),
            new("type_desc", nvarchar60Catalog, 60, true),
            new("create_date", SqlType.DateTime, null, false),
            new("modify_date", SqlType.DateTime, null, false),
            new("is_ms_shipped", SqlType.Bit, null, false),
            new("is_published", SqlType.Bit, null, false),
            new("is_schema_published", SqlType.Bit, null, false),
            new("base_object_name", SqlType.NVarchar, 1035, true),
        ], (_, database) => EnumerateSynonyms(database, charTwo, zeroParent));

        // sys.columns: load-bearing subset of real SQL Server's column set.
        // Probe-confirmed (2026-05-11): max_length is byte-length (4 for int,
        // 100 for nvarchar(50), 5 for char(5), 16 for uniqueidentifier, 7 for
        // datetime2(3), 9 for decimal(10,2)); -1 for *(MAX); 16 (LOB pointer)
        // for text/ntext/image. precision/scale only meaningful for numeric
        // and date/time types; 0 for everything else. collation_name set only
        // for string types.
        var systemTypeId = SqlType.TinyInt;
        var nullCollation = SqlValue.Null(SqlType.SystemName);
        // sys.columns / sys.all_columns share one shape. is_sparse reports the
        // column's own marker, which is metadata here — the row encoder already
        // omits a NULL from the row, so there is no storage difference to make.
        // SMO's Object-Explorer HasSparseColumn probe reads it off
        // sys.all_columns, which adds the catalog views' columns to
        // sys.columns' (the system tables' among them). The two views over a
        // union of sys.columns' rows read their sysname columns as the
        // nvarchar(128) a union makes of them, and only sys.columns reads its
        // encryption algorithm as a sysname, in the metadata collation (probed
        // 2026-10-18 against SQL Server 2025).
        HeapColumn[] ColumnsShape(bool union = false, bool columnsView = false) =>
        [
            new("object_id", SqlType.Int32, null, false),
            new("name", union ? nvarchar128Baseline : SqlType.SystemName, 128, true),
            new("column_id", SqlType.Int32, null, false),
            new("system_type_id", systemTypeId, null, false),
            new("user_type_id", SqlType.Int32, null, false),
            new("max_length", SqlType.SmallInt, null, false),
            new("precision", systemTypeId, null, false),
            new("scale", systemTypeId, null, false),
            new("is_nullable", SqlType.Bit, null, true),
            new("is_identity", SqlType.Bit, null, false),
            new("is_computed", SqlType.Bit, null, true),
            new("collation_name", SqlType.SystemName, 128, true),
            new("is_sparse", SqlType.Bit, null, true),
            // Probe-confirmed constants (SQL Server 2025, 2026-07-15) that SMO's
            // SSMS Object-Explorer column / index / key sub-node queries read
            // off sys.all_columns: is_xml_document marks an xml(DOCUMENT …)
            // column, no dropped ledger columns are modeled so
            // is_dropped_ledger_column is 0; is_column_set marks a sparse column set; the vector_* columns describe a
            // vector column and are NULL for any other. xml_collection_id carries the bound schema
            // collection's id for a typed-xml column (0 when untyped / non-xml).
            new("is_xml_document", SqlType.Bit, null, false),
            new("xml_collection_id", SqlType.Int32, null, false),
            new("is_column_set", SqlType.Bit, null, true),
            new("is_dropped_ledger_column", SqlType.Bit, null, true),
            new("vector_dimensions", SqlType.Int32, null, true),
            new("vector_base_type_desc", NVarcharSqlType.Get(10, Collation.Catalog, Coercibility.Implicit), 10, true),
            // Ledger isn't modeled, so the ledger-view column-mapping pair is
            // always NULL — SMO's CREATE-scripting column query selects
            // ledger_view_column_type to detect a ledger-view column.
            new("ledger_view_column_type", SqlType.Int32, null, true),
            new("ledger_view_column_type_desc", nvarchar60Catalog, 60, true),
            // Probe-confirmed columns SMO's SSMS CREATE-scripting column query
            // reads off sys.all_columns. is_ansi_padded is derived from the
            // type; default_object_id points at the column's DEFAULT constraint
            // (0 when none); generated_always_type carries the temporal ROW
            // START / END marker; is_hidden reflects a HIDDEN period column.
            // FILESTREAM isn't modeled, so its columns are 0.
            new("is_ansi_padded", SqlType.Bit, null, false),
            new("column_encryption_key_id", SqlType.Int32, null, true),
            new("default_object_id", SqlType.Int32, null, false),
            new("encryption_algorithm_name", columnsView ? SystemNameSqlType.Get(Collation.Catalog, Coercibility.Implicit) : nvarchar128Catalog, 128, true),
            new("encryption_type", SqlType.Int32, null, true),
            new("generated_always_type", SqlType.TinyInt, null, true),
            new("graph_type", SqlType.Int32, null, true),
            new("is_filestream", SqlType.Bit, null, false),
            new("is_hidden", SqlType.Bit, null, true),
            new("is_masked", SqlType.Bit, null, false),
            new("is_rowguidcol", SqlType.Bit, null, false),
            new("rule_object_id", SqlType.Int32, null, false),
            // Replication / subscription flags — all 0 (replication isn't
            // modeled). SSMS's Table-Designer column query reads is_replicated;
            // the sibling three round out real's replication group. is_data_
            // deletion_filter_column (retention-policy filter) is likewise 0.
            new("is_replicated", SqlType.Bit, null, true),
            new("is_non_sql_subscribed", SqlType.Bit, null, true),
            new("is_merge_published", SqlType.Bit, null, true),
            new("is_dts_replicated", SqlType.Bit, null, true),
            // generated_always_type_desc: the enum text for the temporal ROW
            // START / END marker (NOT_APPLICABLE for ordinary columns).
            // encryption_type_desc / column_encryption_key_database_name are
            // Always-Encrypted metadata (unmodeled, NULL); graph_type_desc is
            // the graph node/edge column-kind text, NULL for another column;
            // vector_base_type the vector element type id (0 for float32).
            new("generated_always_type_desc", nvarchar60Catalog, 60, true),
            new("encryption_type_desc", NVarcharSqlType.Get(64, Collation.Catalog, Coercibility.Implicit), 64, true),
            new("column_encryption_key_database_name", union ? nvarchar128Baseline : SqlType.SystemName, 128, true),
            new("graph_type_desc", nvarchar60Catalog, 60, true),
            new("is_data_deletion_filter_column", SqlType.Bit, null, true),
            new("vector_base_type", SqlType.TinyInt, null, true),
        ];
        IEnumerable<SqlValue[]> ColumnRows(Parser.BatchContext batch, Database database, CatalogFilter filter) =>
            EnumerateColumns(batch, database, nullCollation, filter, userColumns: true, systemColumns: false);
        SysP("columns", ColumnsShape(columnsView: true), ["object_id"], ColumnRows);
        // sys.all_columns adds sys.system_columns: the catalog views' own
        // columns, each in its type's collation (probed 2026-09-26 against SQL
        // Server 2025).
        SysP("all_columns", ColumnsShape(union: true), ["object_id"], (batch, database, filter) =>
            EnumerateColumns(batch, database, nullCollation, filter, userColumns: true, systemColumns: true));
        // sys.system_columns declares its flag columns NOT NULL where
        // sys.columns doesn't (probed 2026-09-26 against SQL Server 2025).
        SysP("system_columns", NotNullable(ColumnsShape(union: true), "is_computed", "is_sparse", "is_column_set", "is_dropped_ledger_column", "is_hidden", "is_replicated", "is_non_sql_subscribed", "is_merge_published", "is_dts_replicated", "is_data_deletion_filter_column"), ["object_id"], (batch, database, filter) =>
            EnumerateColumns(batch, database, nullCollation, filter, userColumns: false, systemColumns: true));

        // sys.identity_columns / sys.computed_columns / sys.masked_columns:
        // sys.columns' row (the vector columns aside) for each column the view
        // lists, then the view's own columns (probed 2026-09-26 against SQL
        // Server 2025). The identity values are sql_variant carrying the
        // column's declared type; last_value is NULL before the first insert
        // and always for a table type, whose template is never inserted into.
        // A return table's computed column reads no definition. A masked
        // column lists with its function as sys.masked_columns reports it — a
        // table's or a table type's; a view's column is never masked itself
        // (probed 2026-09-27 against SQL Server 2025).
        var familyOrdinals = Enumerable.Range(0, ColumnsShape().Length)
            .Where(i => !ColumnsShape()[i].Name.StartsWith("vector_", StringComparison.Ordinal))
            .ToArray();
        HeapColumn[] FamilyShape(params HeapColumn[] own) => [.. familyOrdinals.Select(i => ColumnsShape()[i]), .. own];
        IEnumerable<(SqlValue[] Row, HeapColumn Column, ColumnHost Host)> UserColumnRows(Parser.BatchContext batch, Database database) =>
            EnumerateColumnRows(batch, database, nullCollation, CatalogFilter.None, userColumns: true, systemColumns: false);
        Sys("identity_columns", NotNullable(FamilyShape(
            new("seed_value", SqlType.SqlVariant, null, true),
            new("increment_value", SqlType.SqlVariant, null, true),
            new("last_value", SqlType.SqlVariant, null, true),
            new("is_not_for_replication", SqlType.Bit, null, true)), "is_computed", "is_sparse", "is_column_set", "is_hidden"),
            (batch, database) => UserColumnRows(batch, database)
                .Where(static entry => (entry.Host is ColumnHost.Table or ColumnHost.ReturnTable or ColumnHost.TableType or ColumnHost.SystemTable && entry.Column.Identity is not null)
                    || (entry.Host == ColumnHost.Projection && entry.Column.IdentitySource is not null))
                .Select(SqlValue[] (entry) =>
                {
                    // A projection passing an identity through has no seed,
                    // increment or last value of its own (probed 2026-09-26).
                    if (entry.Column.Identity is not { } identity)
                    {
                        var nullVariant = SqlValue.Null(SqlType.SqlVariant);
                        return [.. familyOrdinals.Select(i => entry.Row[i]), nullVariant, nullVariant, nullVariant, SqlValue.FromBoolean(false)];
                    }
                    return [
                        .. familyOrdinals.Select(i => entry.Row[i]),
                        IdentityVariant(identity.Seed, entry.Column.Type),
                        IdentityVariant(identity.Increment, entry.Column.Type),
                        entry.Host == ColumnHost.SystemTable
                            ? SystemIdentityLastValue(database, entry.Row[0].AsInt32, entry.Column.ColumnId) is { } systemLast ? IdentityVariant(systemLast, entry.Column.Type) : SqlValue.Null(SqlType.SqlVariant)
                            : entry.Host != ColumnHost.TableType && identity.Snapshot() is { } last ? IdentityVariant(last, entry.Column.Type) : SqlValue.Null(SqlType.SqlVariant),
                        SqlValue.FromBoolean(entry.Host != ColumnHost.TableType && identity.NotForReplication),
                    ];
                }));
        Sys("computed_columns", NotNullable(FamilyShape(
            new("definition", SqlType.NVarchar, SqlType.MaxLengthSentinel, true),
            new("uses_database_collation", SqlType.Bit, null, false),
            new("is_persisted", SqlType.Bit, null, false),
            new("is_index_column_expression", SqlType.Bit, null, true)), "is_sparse", "is_column_set"),
            (batch, database) => UserColumnRows(batch, database)
                .Where(static entry => entry.Host is ColumnHost.Table or ColumnHost.ReturnTable && entry.Column is { Computed: not null, GraphKind: GraphColumnKind.None, IsColumnSet: false })
                .Select(entry => (SqlValue[])[
                    .. familyOrdinals.Select(i => entry.Row[i]),
                    entry.Host == ColumnHost.Table && entry.Column.ComputedDefinition is { } definition ? SqlValue.FromNVarchar(definition) : SqlValue.Null(SqlType.NVarchar),
                    SqlValue.FromBoolean(true),
                    SqlValue.FromBoolean(entry.Column.IsPersisted),
                    SqlValue.FromBoolean(false),
                ]));
        Sys("masked_columns", Array.ConvertAll(NotNullable(FamilyShape(
            new("definition", SqlType.NVarchar, SqlType.MaxLengthSentinel, true),
            new("uses_database_collation", SqlType.Bit, null, false),
            new("is_persisted", SqlType.Bit, null, false),
            new("masking_function", NVarcharSqlType.Get(4000, Collation.Catalog, Coercibility.Implicit), 4000, true)), "is_computed", "is_sparse", "is_column_set", "is_hidden"),
                static column => column.Name == "is_masked" ? new HeapColumn(column.Name, column.Type, column.MaxLength, nullable: true) : column),
            (batch, database) => UserColumnRows(batch, database)
                .Where(static entry => entry.Host is ColumnHost.Table or ColumnHost.TableType && entry.Column.MaskingFunction is not null)
                .Select(entry => (SqlValue[])[
                    .. familyOrdinals.Select(i => entry.Row[i]),
                    SqlValue.Null(SqlType.NVarchar),
                    SqlValue.FromBoolean(false),
                    SqlValue.FromBoolean(false),
                    SqlValue.FromString(NVarcharSqlType.Get(4000, Collation.Catalog, Coercibility.Implicit), entry.Column.MaskingFunction!.Definition),
                ]));
    }

    /// <summary>
    /// The view columns real's catalog lists under another type than they
    /// read as: the union views' sysname columns, which read as
    /// <c>nvarchar(128)</c>, and <c>sys.server_event_sessions.name</c>, a
    /// <c>sysname</c> listed as <c>nvarchar(128)</c> (probed 2026-10-18
    /// against SQL Server 2025); and <c>fn_listextendedproperty</c>'s names
    /// (probed 2026-12-27).
    /// </summary>
    private static readonly FrozenSet<string> CatalogListedTypeFlips = FrozenSet.ToFrozenSet(
    [
        "all_columns.name", "all_columns.column_encryption_key_database_name", "all_columns.encryption_algorithm_name",
        "all_parameters.name", "all_parameters.column_encryption_key_database_name", "all_parameters.encryption_algorithm_name",
        "system_columns.name", "system_columns.column_encryption_key_database_name",
        "system_parameters.name", "system_parameters.column_encryption_key_database_name",
        "syscolumns.name", "server_event_sessions.name",
        "fn_listextendedproperty.objname", "fn_listextendedproperty.name",
    ], StringComparer.Ordinal);

    /// <summary>
    /// The system functions' columns real's catalog lists in
    /// <c>Latin1_General_CI_AI</c>, though they read in the database's
    /// collation (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    private static readonly FrozenSet<string> CatalogListedInCiAi = FrozenSet.ToFrozenSet(
    [
        "dm_db_database_page_allocations.clone_state_desc", "dm_exec_cursors.name", "dm_exec_cursors.properties", "dm_exec_input_buffer.event_info",
        "dm_fts_index_keywords.display_term", "dm_fts_index_keywords_by_document.display_term", "dm_fts_index_keywords_by_property.display_term",
        "dm_fts_index_keywords_position_by_document.display_term", "dm_fts_parser.display_term", "dm_fts_parser.special_term",
        "dm_sql_referenced_entities.referenced_server_name", "dm_sql_referenced_entities.referenced_database_name", "dm_sql_referenced_entities.referenced_schema_name",
        "dm_sql_referenced_entities.referenced_entity_name", "dm_sql_referenced_entities.referenced_minor_name",
        "dm_sql_referencing_entities.referencing_schema_name", "dm_sql_referencing_entities.referencing_entity_name",
    ], StringComparer.Ordinal);

    /// <summary><paramref name="column"/> of the catalog view <paramref name="viewName"/> as real's catalog lists it (<see cref="CatalogListedTypeFlips"/>).</summary>
    private static HeapColumn CatalogListedColumn(string viewName, HeapColumn column) =>
        !CatalogListedTypeFlips.Contains(viewName + "." + column.Name) || column.Type.Collation is not { } collation ? column
        : column.Type is SystemNameSqlType ? column.WithType(NVarcharSqlType.Get(128, collation, Coercibility.Implicit))
        : column.WithType(SystemNameSqlType.Get(collation, Coercibility.Implicit));

    /// <summary>
    /// <paramref name="shape"/> with the named columns declared NOT NULL — for
    /// a catalog view whose column list matches another's but for that.
    /// </summary>
    private static HeapColumn[] NotNullable(HeapColumn[] shape, params string[] names) =>
        Array.ConvertAll(shape, column => Array.IndexOf(names, column.Name) >= 0
            ? new HeapColumn(column.Name, column.Type, column.MaxLength, nullable: false)
            : column);

    /// <summary>What holds a column <see cref="EnumerateColumnRows"/> lists, which the column-family views filter on.</summary>
    private enum ColumnHost
    {
        Table,
        ReturnTable,
        TableType,
        Projection,
        System,
        SystemTable,
    }

    private static IEnumerable<SqlValue[]> EnumerateColumns(
        Parser.BatchContext batch,
        Database database,
        SqlValue nullCollation,
        CatalogFilter filter,
        bool userColumns,
        bool systemColumns) =>
        EnumerateColumnRows(batch, database, nullCollation, filter, userColumns, systemColumns).Select(static entry => entry.Row);

    private static IEnumerable<(SqlValue[] Row, HeapColumn Column, ColumnHost Host)> EnumerateColumnRows(
        Parser.BatchContext batch,
        Database database,
        SqlValue nullCollation,
        CatalogFilter filter,
        bool userColumns,
        bool systemColumns)
    {
        // object_id pushdown: skip every object whose id doesn't match, so a
        // per-table column query materializes one table's columns instead of
        // every table's (the dominant SMO per-column-bag cost). An all-NULL
        // comparand (`object_id = NULL`) is UNKNOWN for every row → no rows.
        var hasIdFilter = filter.TargetsInt("object_id", out var wantObjectId, out var idMatchesNothing);
        if (hasIdFilter && idMatchesNothing)
            yield break;
        var falseBit = SqlValue.FromBoolean(false);
        var trueBit = SqlValue.FromBoolean(true);
        var zeroInt = SqlValue.FromInt32(0);
        var nullInt = SqlValue.Null(SqlType.Int32);
        var nullSysName = SqlValue.Null(SqlType.SystemName);
        var nullVectorBaseType = SqlValue.Null(NVarcharSqlType.Get(20, Collation.Catalog, Coercibility.Implicit));
        var nullLedgerViewColumnTypeDesc = SqlValue.Null(NVarcharSqlType.Get(60, Collation.Catalog, Coercibility.Implicit));
        var nullEncryptionTypeDesc = SqlValue.Null(NVarcharSqlType.Get(64, Collation.Catalog, Coercibility.Implicit));
        var nullGraphTypeDesc = SqlValue.Null(nvarchar60Catalog);
        var nullVectorBaseTypeId = SqlValue.Null(SqlType.TinyInt);
        // A vector column's element type: float32, id 0 (probed 2026-09-26).
        var float32Desc = SqlValue.FromString(NVarcharSqlType.Get(10, Collation.Catalog, Coercibility.Implicit), "float32");
        var float32Id = SqlValue.FromByte(0);
        var float16Desc = SqlValue.FromString(NVarcharSqlType.Get(10, Collation.Catalog, Coercibility.Implicit), "float16");
        var float16Id = SqlValue.FromByte(1);
        // generated_always_type_desc mirrors generated_always_type's enum text;
        // ordinary (non-temporal) columns report NOT_APPLICABLE.
        SqlValue GeneratedAlwaysDescFor(HeapColumn c) =>
            SqlValue.FromString(nvarchar60Catalog, c.GeneratedAs switch
            {
                GeneratedAlwaysAsRow.Start => "AS_ROW_START",
                GeneratedAlwaysAsRow.End => "AS_ROW_END",
                GeneratedAlwaysAsRow.TransactionIdStart => "AS_TRANSACTION_ID_START",
                GeneratedAlwaysAsRow.TransactionIdEnd => "AS_TRANSACTION_ID_END",
                GeneratedAlwaysAsRow.SequenceNumberStart => "AS_SEQUENCE_NUMBER_START",
                GeneratedAlwaysAsRow.SequenceNumberEnd => "AS_SEQUENCE_NUMBER_END",
                _ => "NOT_APPLICABLE",
            });
        // is_ansi_padded is 1 for char / varchar / nchar / nvarchar / binary /
        // varbinary, the single-byte four only when created under
        // ANSI_PADDING ON; 0 for every other type, including the deprecated
        // LOB types text / ntext / image (probe-confirmed against SQL Server
        // 2025), and 1 for ciphertext of any. SMO's CREATE-scripting column query reads it as
        // [AnsiPaddingStatus].
        SqlValue AnsiPaddedFor(HeapColumn c) => c.Type is EncryptedSqlType ? trueBit : c.Type.SystemTypeId switch
        {
            165 or 167 or 173 or 175 => c.IsAnsiPaddingOff ? falseBit : trueBit,
            231 or 239 => trueBit,
            _ => falseBit,
        };
        // A column's default is its DEFAULT constraint or the CREATE DEFAULT
        // object bound to it; the two exclude each other.
        SqlValue DefaultObjectIdFor(HeapColumn c) =>
            c.DefaultConstraint is { } df ? SqlValue.FromInt32(df.ObjectId)
            : c.BoundDefault is { } bound ? SqlValue.FromInt32(bound.ObjectId)
            : zeroInt;
        // xml_collection_id is the id of the schema collection a typed-xml
        // column binds (0 for untyped xml and every non-xml column — real SQL
        // Server's non-nullable-int convention for this column). The binding
        // lives on HeapColumn.XmlSchemaCollection, set by the xml(collection)
        // column DDL, and a view's or inline TVF's output column carries the
        // typing its expression does (Expression.ResultXmlTyping).
        SqlValue XmlCollectionIdFor(HeapColumn c) =>
            c.XmlSchemaCollection is { } coll ? SqlValue.FromInt32(coll.Id) : zeroInt;
        // The database's own collation, which a column's declared one overrides.
        var dbDefaultCollation = SqlValue.FromSystemName(database.CollationName);
        // A computed column reports its expression's collation (probed
        // 2026-10-02 against SQL Server 2025: `AS 'x' COLLATE German_PhoneBook_CI_AS`).
        SqlValue CollationFor(HeapColumn c) =>
            !SqlType.IsCollatedString(c.PlainType) ? nullCollation
            : c.Collation is { } overrideName ? SqlValue.FromSystemName(overrideName)
            : c.Computed is not null && c.Type.Collation is { } computedCollation ? SqlValue.FromSystemName(computedCollation.Name)
            : dbDefaultCollation;
        // One sys.columns row. A table's column carries its stable id (DROP
        // COLUMN leaves a permanent hole in the sequence), identity, computed
        // and xml-collection binding, as does a table type's or a
        // multi-statement TVF's return-table column; a view's or inline TVF's
        // column is a SELECT projection numbered by position, never identity
        // or computed, typed xml as its expression is.
        SqlValue[] Row(SqlValue objectId, HeapColumn col, int columnId, bool declared)
        {
            var (maxLength, precision, scale) = GetSysColumnMetadata(col);
            return [
                objectId,
                SqlValue.FromSystemName(col.Name),
                SqlValue.FromInt32(columnId),
                SqlValue.FromByte(col.SystemTypeId),
                SqlValue.FromInt32(col.UserTypeId),
                SqlValue.FromInt16(maxLength),
                SqlValue.FromByte(precision),
                SqlValue.FromByte(scale),
                SqlValue.FromBoolean(col.Nullable),
                SqlValue.FromBoolean(declared ? col.Identity is not null : col.IdentitySource is not null),
                // A graph pseudo-column computes its value but reads as an
                // ordinary column here (probed 2026-09-27 against SQL Server 2025).
                // So does a sparse column set (probed 2026-10-06).
                declared ? SqlValue.FromBoolean(col.Computed is not null && col.GraphKind == GraphColumnKind.None && !col.IsColumnSet) : falseBit,
                CollationFor(col),
                SqlValue.FromBoolean(col.IsSparse),
                SqlValue.FromBoolean(col.XmlDocument),
                XmlCollectionIdFor(col),
                SqlValue.FromBoolean(declared && col.IsColumnSet),
                falseBit,
                col.Type is VectorSqlType dimensioned ? SqlValue.FromInt32(dimensioned.dimensions) : nullInt,
                col.Type is VectorSqlType { IsFloat16: true } ? float16Desc : col.Type is VectorSqlType ? float32Desc : nullVectorBaseType,
                nullInt,
                nullLedgerViewColumnTypeDesc,
                AnsiPaddedFor(col),
                col.Type is EncryptedSqlType { Key: var key } ? SqlValue.FromInt32(key.Id) : nullInt,
                DefaultObjectIdFor(col),
                col.Type is EncryptedSqlType ? SqlValue.FromSystemName(EncryptedSqlType.AlgorithmName) : nullSysName,
                col.Type is EncryptedSqlType { Randomized: var randomized } ? SqlValue.FromInt32(randomized ? 2 : 1) : nullInt,
                SqlValue.FromByte((byte)col.GeneratedAs),
                col.GraphKind == GraphColumnKind.None ? nullInt : SqlValue.FromInt32((int)col.GraphKind),
                falseBit,
                SqlValue.FromBoolean(col.IsHidden),
                SqlValue.FromBoolean(declared && col.MaskingFunction is not null),
                SqlValue.FromBoolean(col.IsRowGuidCol),
                col.BoundRule is { } rule ? SqlValue.FromInt32(rule.ObjectId) : zeroInt,
                falseBit,
                falseBit,
                falseBit,
                falseBit,
                GeneratedAlwaysDescFor(col),
                col.Type is EncryptedSqlType encrypted ? SqlValue.FromNVarchar(encrypted.EncryptionTypeName) : nullEncryptionTypeDesc,
                nullSysName,
                GraphColumns.Describe(col.GraphKind) is { } graphTypeDesc ? SqlValue.FromString(nvarchar60Catalog, graphTypeDesc) : nullGraphTypeDesc,
                falseBit,
                col.Type is VectorSqlType { IsFloat16: true } ? float16Id : col.Type is VectorSqlType ? float32Id : nullVectorBaseTypeId,
            ];
        }

        // A catalog view's column carries its type's own collation rather
        // than the database's.
        if (systemColumns)
        {
            foreach (var view in SystemViews.Value.Select(static entry => entry.View).Concat(SystemViewFunctions.Value))
            {
                if (hasIdFilter && view.ObjectId != wantObjectId)
                    continue;
                var viewObjectId = SqlValue.FromInt32(view.ObjectId);
                for (var i = 0; i < view.Columns.Length; i++)
                {
                    var column = CatalogListedColumn(view.Name, view.Columns[i]);
                    var row = Row(viewObjectId, column, i + 1, declared: false);
                    row[11] = SqlType.IsCollatedString(column.Type) && column.Type.Collation is { } typeCollation
                        ? SqlValue.FromSystemName(typeCollation.Name)
                        : nullCollation;
                    yield return (row, column, ColumnHost.System);
                }
            }
            foreach (var (name, functionId, type, arity) in SystemFunctions)
            {
                if (type == "FN" || (hasIdFilter && functionId != wantObjectId))
                    continue;
                var columns = Parser.Selection.SystemFunctionColumns(batch, name, arity);
                for (var i = 0; i < columns.Length; i++)
                {
                    var column = CatalogListedColumn(name, columns[i]);
                    var row = Row(SqlValue.FromInt32(functionId), column, i + 1, declared: false);
                    row[11] = !SqlType.IsCollatedString(column.Type) || column.Type.Collation is not { } typeCollation ? nullCollation
                        : SqlValue.FromSystemName(CatalogListedInCiAi.Contains(name + "." + column.Name) ? "Latin1_General_CI_AI" : typeCollation.Name);
                    yield return (row, column, ColumnHost.System);
                }
            }
        }
        if (!userColumns)
            yield break;

        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var t in CatalogTables(schema, batch).OrderBy(t => t.ObjectId))
            {
                if (hasIdFilter && t.ObjectId != wantObjectId)
                    continue;
                var objectId = SqlValue.FromInt32(t.ObjectId);
                foreach (var col in t.Columns)
                    yield return (Row(objectId, col, col.ColumnId, declared: true), col, ColumnHost.Table);
            }
            foreach (var fn in schema.Functions.EnumerateValues().OrderBy(f => f.ObjectId))
            {
                if (hasIdFilter && fn.ObjectId != wantObjectId)
                    continue;
                var (outputColumns, declared) = fn switch
                {
                    InlineTableValuedFunction inline => (inline.OutputColumns, false),
                    MultiStatementTableValuedFunction multiStatement => (multiStatement.OutputColumns, true),
                    ClrTableValuedFunction clr => (clr.OutputColumns, true),
                    _ => ([], false),
                };
                var fnObjectId = SqlValue.FromInt32(fn.ObjectId);
                for (var i = 0; i < outputColumns.Length; i++)
                    yield return (Row(fnObjectId, outputColumns[i], i + 1, declared), outputColumns[i], declared ? ColumnHost.ReturnTable : ColumnHost.Projection);
            }
            foreach (var view in schema.Views.EnumerateValues().OrderBy(v => v.ObjectId))
            {
                if (hasIdFilter && view.ObjectId != wantObjectId)
                    continue;
                var viewObjectId = SqlValue.FromInt32(view.ObjectId);
                var viewColumns = view.CatalogColumns();
                for (var i = 0; i < viewColumns.Length; i++)
                    yield return (Row(viewObjectId, viewColumns[i], i + 1, declared: false), viewColumns[i], ColumnHost.Projection);
            }
            // Table types surface their columns keyed by type_table_object_id.
            foreach (var tt in schema.TableTypes.EnumerateValues().OrderBy(t => t.ObjectId))
            {
                if (hasIdFilter && tt.ObjectId != wantObjectId)
                    continue;
                var typeObjectId = SqlValue.FromInt32(tt.ObjectId);
                for (var i = 0; i < tt.Columns.Length; i++)
                    yield return (Row(typeObjectId, tt.Columns[i], i + 1, declared: true), tt.Columns[i], ColumnHost.TableType);
            }
        }

        // The system base tables' and internal tables' columns list as a
        // table's do (probed 2026-10-16 against SQL Server 2025).
        var serverCollation = batch.Connection.Simulation.ServerCollationName;
        foreach (var table in SystemTableObjects(database))
        {
            if (hasIdFilter && table.ObjectId != wantObjectId)
                continue;
            var objectId = SqlValue.FromInt32(table.ObjectId);
            foreach (var col in table.Definition.HeapColumns(serverCollation))
                yield return (Row(objectId, col, col.ColumnId, declared: true), col, ColumnHost.SystemTable);
        }
    }

    // The fixed schemas real SQL Server ships that the simulator does not
    // materialize as object-hosting Schema instances (dbo / INFORMATION_SCHEMA /
    // sys are materialized). guest and the nine fixed-database-role schemas
    // carry schema_id = principal_id = the role's id (probe-confirmed against
    // sys.schemas on SQL Server 2025). 16388 is deliberately absent, mirroring
    // the fixed-role id gap in Database.FixedDatabaseRoles.
    private static readonly (string Name, int Id)[] FixedCatalogOnlySchemas =
        [("guest", 2), .. Database.FixedDatabaseRoles.Select(r => (r.Name, r.Id))];

    // One sys.schemas row, projecting the owner the schema carries: the like-id
    // principal for a fixed schema until ALTER AUTHORIZATION moves a fixed-role
    // one, dbo for a user schema unless CREATE SCHEMA … AUTHORIZATION or ALTER
    // AUTHORIZATION named another.
    private static SqlValue[] SchemaRow(string name, int schemaId, int ownerPrincipalId) =>
    [
        SqlValue.FromSystemName(name),
        SqlValue.FromInt32(schemaId),
        SqlValue.FromInt32(ownerPrincipalId),
    ];

    /// <summary>
    /// Computes the <c>sys.columns.max_length / precision / scale</c> triple
    /// for a column, matching probe-confirmed SQL Server 2025 values:
    /// <list type="bullet">
    /// <item>max_length is byte width — <c>nvarchar(50)→100</c>,
    /// <c>nchar(50)→100</c>, <c>char(5)→5</c>; <c>-1</c> for the MAX form;
    /// <c>16</c> for text/ntext/image (LOB pointer size); <c>256</c> for
    /// sysname (= nvarchar(128)).</item>
    /// <item>precision / scale are 0 for non-numeric, non-date/time types.
    /// Decimals carry their declared (p, s). A fractional date/time type's
    /// precision is the width of its rendered literal, so the fractional
    /// digits cost their own count plus the decimal point they need:
    /// <c>time(N)</c> is 8 (+ 1 + N when N &gt; 0), <c>datetime2(N)</c> 19,
    /// <c>datetimeoffset(N)</c> 26 — probe-confirmed
    /// (<c>datetime2(3)</c> → 23, <c>datetime2(7)</c> → 27).</item>
    /// </list>
    /// </summary>
    internal static (short MaxLength, byte Precision, byte Scale) GetSysColumnMetadata(HeapColumn col)
    {
        var t = col.PlainType;
        return t switch
        {
            _ when t == SqlType.Bit => (1, 1, 0),
            _ when t == SqlType.TinyInt => (1, 3, 0),
            _ when t == SqlType.SmallInt => (2, 5, 0),
            _ when t == SqlType.Int32 => (4, 10, 0),
            _ when t == SqlType.BigInt => (8, 19, 0),
            _ when t == SqlType.Money => (8, 19, 4),
            _ when t == SqlType.SmallMoney => (4, 10, 4),
            DecimalSqlType d => ((short)d.FixedLength, d.precision, d.scale),
            _ when t == SqlType.Float => (8, 53, 0),
            _ when t == SqlType.Real => (4, 24, 0),
            _ when t == SqlType.Date => (3, 10, 0),
            _ when t == SqlType.SmallDateTime => (4, 16, 0),
            _ when t == SqlType.DateTime => (8, 23, 3),
            DateTime2SqlType dt2 => ((short)dt2.FixedLength, FractionalTimePrecision(19, dt2.precision), (byte)dt2.precision),
            TimeSqlType tm => ((short)tm.FixedLength, FractionalTimePrecision(8, tm.precision), (byte)tm.precision),
            DateTimeOffsetSqlType dto => ((short)dto.FixedLength, FractionalTimePrecision(26, dto.precision), (byte)dto.precision),
            _ when t == SqlType.UniqueIdentifier => (16, 0, 0),
            _ when t == SqlType.RowVersion => (8, 0, 0),
            _ when t is TextSqlType or NTextSqlType || t == SqlType.Image => (16, 0, 0),
            _ when t is SystemNameSqlType => (256, 0, 0),
            CharSqlType c => (c.length, 0, 0),
            NCharSqlType nc => ((short)(nc.length * 2), 0, 0),
            BinarySqlType bn => (bn.length, 0, 0),
            // An unsized string or binary type — the result of an expression
            // such as JSON_VALUE or FORMAT, stored as a computed or view
            // column — reports the width the wire gives it, 8000 bytes (probed
            // 2026-09-30 against SQL Server 2025).
            VarcharSqlType vc => (vc.length == 0 ? (short)(col.MaxLength ?? 8000) : vc.length, 0, 0),
            NVarcharSqlType nv => (
                nv.length switch
                {
                    -1 => -1,
                    0 => (short)((col.MaxLength ?? 4000) * 2),
                    _ => (short)(nv.length * 2),
                },
                0, 0),
            VarbinarySqlType vb => (vb.length == 0 ? (short)(col.MaxLength ?? 8000) : vb.length, 0, 0),
            // xml: real SQL Server reports max_length = -1 (matching the
            // nvarchar(MAX) storage shape) and no numeric precision/scale.
            XmlSqlType => (-1, 0, 0),
            // json: the same LOB shape (probed 2026-09-26).
            JsonSqlType => (-1, 0, 0),
            // geography / geometry: same max_length = -1 reporting as xml,
            // matching the probed sys.columns shape for spatial-typed columns.
            SpatialSqlType => (-1, 0, 0),
            // hierarchyid: 892-byte max representation per the probed
            // sys.types row shape; no numeric precision/scale.
            HierarchyIdSqlType => (892, 0, 0),
            // sql_variant: its 8016-byte maximum (probed 2026-09-25).
            SqlVariantSqlType => (8016, 0, 0),
            // vector(n): its storage length, the 8-byte header plus four bytes
            // an element (probed 2026-09-26).
            VectorSqlType vector => ((short)vector.ByteLength, 0, 0),
            // A CLR user-defined type: its MaxByteSize, -1 for unlimited
            // (probed 2026-09-28).
            ClrUdtSqlType udt => ((short)udt.Udt.MaxByteSize, 0, 0),
            _ => throw new NotSupportedException($"No sys.columns metadata for {t}."),
        };
    }

    /// <summary>
    /// The <c>sys.columns.precision</c> of a fractional date/time type: the
    /// width of its zero-fraction literal plus, when the declared fractional
    /// precision is non-zero, that many digits and the decimal point they need.
    /// </summary>
    private static byte FractionalTimePrecision(byte zeroFractionWidth, int fractionalPrecision) =>
        (byte)(fractionalPrecision == 0 ? zeroFractionWidth : zeroFractionWidth + 1 + fractionalPrecision);

    /// <summary>
    /// Projects <c>sys.synonyms</c> over every schema's <c>Synonyms</c> dict in
    /// ObjectId order. <c>base_object_name</c> carries the bracket-quoted base
    /// name as written at CREATE time; the base is never resolved here, so a
    /// synonym over a missing object still lists (matching real, where the row
    /// exists and the failure waits for first use).
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSynonyms(Database database, SqlType charTwo, SqlValue zeroParent)
    {
        var notPublished = SqlValue.FromBoolean(false);
        var typeCode = SqlValue.FromChar(charTwo, "SN");
        var typeDesc = SqlValue.FromNVarchar("SYNONYM");
        foreach (var (_, schema) in database.Schemas)
        {
            var schemaId = SqlValue.FromInt32(schema.SchemaId);
            foreach (var synonym in schema.Synonyms.EnumerateValues().OrderBy(s => s.ObjectId))
            {
                yield return [
                    SqlValue.FromSystemName(synonym.Name),
                    SqlValue.FromInt32(synonym.ObjectId),
                    Ownership.PrincipalIdValue(synonym.OwnerPrincipalId),
                    schemaId,
                    zeroParent,
                    typeCode,
                    typeDesc,
                    SqlValue.FromDateTime(synonym.CreateDate),
                    SqlValue.FromDateTime(synonym.ModifyDate),
                    notMsShipped,
                    notPublished,
                    notPublished,
                    SqlValue.FromNVarchar(synonym.BaseObjectName),
                ];
            }
        }
    }

    /// <summary>The system objects in <c>sys.objects</c>' column shape, for <c>sys.all_objects</c>.</summary>
    private static IEnumerable<SqlValue[]> EnumerateSystemObjectsAsObjects(SqlValue zeroParent)
    {
        var nullPrincipal = SqlValue.Null(SqlType.Int32);
        var notPublished = SqlValue.FromBoolean(false);
        var msShipped = SqlValue.FromBoolean(true);
        var createDate = SqlValue.FromDateTime(SystemObjectDate);
        foreach (var system in SystemObjects.Value)
        {
            yield return [
                SqlValue.FromInt32(system.ObjectId),
                SqlValue.FromSystemName(system.Name),
                SqlValue.FromInt32(system.SchemaId),
                zeroParent,
                nullPrincipal,
                SqlValue.FromChar(charTwo, system.Type),
                SqlValue.FromNVarchar(system.TypeDesc),
                createDate,
                createDate,
                msShipped,
                notPublished,
                notPublished,
            ];
        }
    }

    private static IEnumerable<SqlValue[]> EnumerateObjects(
        Parser.BatchContext batch,
        Database database,
        SqlType charTwo,
        SqlValue pkType, SqlValue pkTypeDesc,
        SqlValue uqType, SqlValue uqTypeDesc,
        SqlValue checkType, SqlValue checkTypeDesc,
        SqlValue zeroParent, SqlValue notMsShipped)
    {
        _ = batch;
        var nullPrincipal = SqlValue.Null(SqlType.Int32);
        var notPublished = SqlValue.FromBoolean(false);
        var sysSchemaIdValue = SqlValue.FromInt32(Database.SysSchemaId);
        var msShipped = SqlValue.FromBoolean(true);
        var defaultType = SqlValue.FromChar(charTwo, "D ");
        var defaultTypeDesc = SqlValue.FromNVarchar("DEFAULT_CONSTRAINT");
        foreach (var (_, schema) in database.Schemas)
        {
            // Table types' internal type tables: one TYPE_TABLE ('TT') row per
            // user table type, named TT_<type>_<object_id:X8>, homed in the
            // sys schema with is_ms_shipped = 1 (all probe-confirmed against
            // SQL Server 2025; the hex suffix is the object id, byte-matching
            // real's convention). DacFx's table-type populator INNER JOINs
            // sys.objects on type_table_object_id and NREs client-side when
            // the parent row is absent.
            foreach (var tt in schema.TableTypes.EnumerateValues().OrderBy(t => t.ObjectId))
            {
                yield return [
                    SqlValue.FromInt32(tt.ObjectId),
                    SqlValue.FromSystemName($"TT_{tt.Name}_{tt.ObjectId:X8}"),
                    sysSchemaIdValue,
                    zeroParent,
                    nullPrincipal,
                    SqlValue.FromChar(charTwo, "TT"),
                    SqlValue.FromNVarchar("TYPE_TABLE"),
                    SqlValue.FromDateTime(tt.CreateDate),
                    SqlValue.FromDateTime(tt.ModifyDate),
                    msShipped,
                    notPublished,
                    notPublished,
                ];
                // The type's own constraints hang off its type table, in the
                // sys schema and shipped (probed 2026-09-26).
                foreach (var row in ConstraintRows(tt.CatalogShape, msShipped))
                    yield return row;
            }

            // Schema-resident objects in ObjectId order. SchemaObject's
            // ObjectTypeCode / ObjectTypeDescription supply the discriminators,
            // so adding a new schema-object kind (e.g. surfacing Sequences /
            // TableTypes in sys.objects later) only requires implementing the
            // two abstract members on that type.
            foreach (var obj in schema.SchemaObjects().Concat(TempCatalogTables(schema, batch)).OrderBy(o => o.ObjectId))
            {
                var parent = obj is Trigger trigger
                    ? SqlValue.FromInt32(trigger.Parent.ObjectId)
                    : zeroParent;
                yield return [
                    SqlValue.FromInt32(obj.ObjectId),
                    SqlValue.FromSystemName(obj is HeapTable heapTable ? heapTable.CatalogName : obj.Name),
                    SqlValue.FromInt32(obj.SchemaId),
                    parent,
                    Ownership.PrincipalIdValue(obj.OwnerPrincipalId),
                    SqlValue.FromChar(charTwo, obj.ObjectTypeCode),
                    SqlValue.FromNVarchar(obj.ObjectTypeDescription),
                    SqlValue.FromDateTime(obj.CreateDate),
                    SqlValue.FromDateTime(obj.ModifyDate),
                    obj.IsMsShipped ? msShipped : notMsShipped,
                    notPublished,
                    notPublished,
                ];

                // Constraint rows hang off HeapTable parents — emit them
                // immediately after the table they belong to so the natural
                // sys.objects ordering matches probe-confirmed real-server
                // shape (table rows interleaved with their own constraints).
                // A multi-statement TVF's return-table constraints hang off
                // the function the same way (probed 2026-09-26).
                var t = obj switch
                {
                    HeapTable table => table,
                    MultiStatementTableValuedFunction function => function.CatalogShape(),
                    _ => null,
                };
                if (t is null)
                    continue;
                foreach (var row in ConstraintRows(t, notMsShipped))
                    yield return row;
                var createDate = SqlValue.FromDateTime(t.CreateDate);
                var modifyDate = SqlValue.FromDateTime(t.ModifyDate);
                var tableObjectId = SqlValue.FromInt32(t.ObjectId);
            }
        }

        foreach (var row in SystemTableObjectRows(database, msShipped, notPublished))
            yield return row;

        // One table's constraint rows — keys, then defaults, then CHECKs, then
        // foreign keys, real's own object-id order for one CREATE TABLE.
        IEnumerable<SqlValue[]> ConstraintRows(HeapTable t, SqlValue shipped)
        {
            var schemaIdValue = SqlValue.FromInt32(t.SchemaId);
            var createDate = SqlValue.FromDateTime(t.CreateDate);
            var modifyDate = SqlValue.FromDateTime(t.ModifyDate);
            var tableObjectId = SqlValue.FromInt32(t.ObjectId);
            // Constraints carry their own dates: an inline declaration
            // shares the table's CREATE instant, an ALTER TABLE ADD the
            // later one, and a trust toggle advances modify_date alone.
            foreach (var key in t.KeyConstraints)
            {
                yield return [
                    SqlValue.FromInt32(key.ObjectId),
                    SqlValue.FromSystemName(key.Name),
                    schemaIdValue,
                    tableObjectId,
                    nullPrincipal,
                    key.Kind == KeyConstraintKind.PrimaryKey ? pkType : uqType,
                    key.Kind == KeyConstraintKind.PrimaryKey ? pkTypeDesc : uqTypeDesc,
                    SqlValue.FromDateTime(key.CreateDate),
                    SqlValue.FromDateTime(key.ModifyDate),
                    shipped,
                    notPublished,
                    notPublished,
                ];
            }
            // DEFAULT constraints sit between the key constraints and the
            // CHECK constraints in real's own object-id order for one
            // CREATE TABLE (probe-confirmed).
            foreach (var column in t.Columns)
            {
                if (column.DefaultConstraint is not { } df)
                    continue;
                yield return [
                    SqlValue.FromInt32(df.ObjectId),
                    SqlValue.FromSystemName(df.Name),
                    schemaIdValue,
                    tableObjectId,
                    nullPrincipal,
                    defaultType,
                    defaultTypeDesc,
                    SqlValue.FromDateTime(df.CreateDate),
                    SqlValue.FromDateTime(df.ModifyDate),
                    shipped,
                    notPublished,
                    notPublished,
                ];
            }
            foreach (var chk in t.CheckConstraints)
            {
                yield return [
                    SqlValue.FromInt32(chk.ObjectId),
                    SqlValue.FromSystemName(chk.Name),
                    schemaIdValue,
                    tableObjectId,
                    nullPrincipal,
                    checkType,
                    checkTypeDesc,
                    SqlValue.FromDateTime(chk.CreateDate),
                    SqlValue.FromDateTime(chk.ModifyDate),
                    shipped,
                    notPublished,
                    notPublished,
                ];
            }
            foreach (var fk in t.OutgoingForeignKeys)
            {
                yield return [
                    SqlValue.FromInt32(fk.ObjectId),
                    SqlValue.FromSystemName(fk.Name),
                    schemaIdValue,
                    tableObjectId,
                    nullPrincipal,
                    SqlValue.FromChar(charTwo, "F "),
                    SqlValue.FromNVarchar("FOREIGN_KEY_CONSTRAINT"),
                    SqlValue.FromDateTime(fk.CreateDate),
                    SqlValue.FromDateTime(fk.ModifyDate),
                    shipped,
                    notPublished,
                    notPublished,
                ];
            }
            foreach (var ec in t.EdgeConstraints)
            {
                yield return [
                    SqlValue.FromInt32(ec.ObjectId),
                    SqlValue.FromSystemName(ec.Name),
                    schemaIdValue,
                    tableObjectId,
                    nullPrincipal,
                    SqlValue.FromChar(charTwo, "EC"),
                    SqlValue.FromNVarchar("EDGE_CONSTRAINT"),
                    SqlValue.FromDateTime(ec.CreateDate),
                    SqlValue.FromDateTime(ec.ModifyDate),
                    shipped,
                    notPublished,
                    notPublished,
                ];
            }
        }
    }
}
