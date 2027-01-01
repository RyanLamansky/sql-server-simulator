using System.Collections.Frozen;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// The ODBC/JDBC catalog stored procedures: sp_tables (SQLTables) and
// sp_columns_100 (SQLColumns). JDBC's DatabaseMetaData.getTables /
// getColumns (Hibernate schema validation, generic tooling) call these on
// connect to enumerate the live catalog. Unlike sp_datatype_info_100's static
// type table, these project the current database's schema objects (user
// HeapTables + Views). Result-set shapes and per-column values are
// probe-confirmed against SQL Server 2025 (2026-07-23). The type facts that
// come from the ODBC type mapping (DATA_TYPE / SQL_DATA_TYPE / SQL_DATETIME_SUB
// / NUM_PREC_RADIX / the parameterless PRECISION) are read out of the shared
// sp_datatype_info_100 raw tables rather than re-derived; PRECISION for
// parameterized types, LENGTH, SCALE, CHAR_OCTET_LENGTH, and the legacy
// SS_DATA_TYPE token are computed per column.
partial class Simulation
{
    private static readonly VarcharSqlType CatalogVarchar32 =
        VarcharSqlType.Get(32, Collation.Baseline, Coercibility.Implicit);

    private static readonly VarcharSqlType CatalogVarchar254 =
        VarcharSqlType.Get(254, Collation.Baseline, Coercibility.Implicit);

    private static readonly NVarcharSqlType CatalogNVarchar4000 =
        NVarcharSqlType.Get(4000, Collation.Baseline, Coercibility.Implicit);

    private static readonly CharSqlType CatalogChar1 =
        CharSqlType.Get(1, Collation.Baseline, Coercibility.Implicit);

    private static readonly VarcharSqlType CatalogVarchar128 =
        VarcharSqlType.Get(128, Collation.Baseline, Coercibility.Implicit);

    // sp_stored_procedures reports PROCEDURE_NAME as nvarchar(134): the 128-char
    // sysname plus the trailing ";<group-number>" (probe-confirmed shape).
    private static readonly NVarcharSqlType CatalogNVarchar134 =
        NVarcharSqlType.Get(134, Collation.Baseline, Coercibility.Implicit);

    // sp_tables: TABLE_QUALIFIER / TABLE_OWNER / TABLE_NAME (sysname),
    // TABLE_TYPE (varchar(32)), REMARKS (varchar(254)) — probe-confirmed shape.
    private static readonly SqlType[] SpTablesSchema =
    [
        SqlType.SystemName, SqlType.SystemName, SqlType.SystemName,
        CatalogVarchar32, CatalogVarchar254,
    ];

    private static readonly string[] SpTablesColumnNames =
        ["TABLE_QUALIFIER", "TABLE_OWNER", "TABLE_NAME", "TABLE_TYPE", "REMARKS"];

    // sp_columns_100: the 29-column ODBC SQLColumns result set. Probe-confirmed
    // types — sysname for the four name columns + the SS_UDT/XML name columns;
    // smallint for DATA_TYPE / SCALE / RADIX / NULLABLE / SQL_DATA_TYPE /
    // SQL_DATETIME_SUB / the SS_IS_* flags; int for PRECISION / LENGTH /
    // CHAR_OCTET_LENGTH / ORDINAL_POSITION; varchar(254) for REMARKS /
    // IS_NULLABLE; nvarchar(4000) for COLUMN_DEF / SS_UDT_ASSEMBLY_TYPE_NAME;
    // tinyint for SS_DATA_TYPE.
    private static readonly SqlType[] SpColumnsSchema =
    [
        SqlType.SystemName, // TABLE_QUALIFIER
        SqlType.SystemName, // TABLE_OWNER
        SqlType.SystemName, // TABLE_NAME
        SqlType.SystemName, // COLUMN_NAME
        SqlType.SmallInt,   // DATA_TYPE
        SqlType.SystemName, // TYPE_NAME
        SqlType.Int32,      // PRECISION
        SqlType.Int32,      // LENGTH
        SqlType.SmallInt,   // SCALE
        SqlType.SmallInt,   // RADIX
        SqlType.SmallInt,   // NULLABLE
        CatalogVarchar254,  // REMARKS
        CatalogNVarchar4000, // COLUMN_DEF
        SqlType.SmallInt,   // SQL_DATA_TYPE
        SqlType.SmallInt,   // SQL_DATETIME_SUB
        SqlType.Int32,      // CHAR_OCTET_LENGTH
        SqlType.Int32,      // ORDINAL_POSITION
        CatalogVarchar254,  // IS_NULLABLE
        SqlType.SmallInt,   // SS_IS_SPARSE
        SqlType.SmallInt,   // SS_IS_COLUMN_SET
        SqlType.SmallInt,   // SS_IS_COMPUTED
        SqlType.SmallInt,   // SS_IS_IDENTITY
        SqlType.SystemName, // SS_UDT_CATALOG_NAME
        SqlType.SystemName, // SS_UDT_SCHEMA_NAME
        CatalogNVarchar4000, // SS_UDT_ASSEMBLY_TYPE_NAME
        SqlType.SystemName, // SS_XML_SCHEMACOLLECTION_CATALOG_NAME
        SqlType.SystemName, // SS_XML_SCHEMACOLLECTION_SCHEMA_NAME
        SqlType.SystemName, // SS_XML_SCHEMACOLLECTION_NAME
        SqlType.TinyInt,    // SS_DATA_TYPE
    ];

    private static readonly string[] SpColumnsColumnNames =
    [
        "TABLE_QUALIFIER", "TABLE_OWNER", "TABLE_NAME", "COLUMN_NAME", "DATA_TYPE",
        "TYPE_NAME", "PRECISION", "LENGTH", "SCALE", "RADIX", "NULLABLE", "REMARKS",
        "COLUMN_DEF", "SQL_DATA_TYPE", "SQL_DATETIME_SUB", "CHAR_OCTET_LENGTH",
        "ORDINAL_POSITION", "IS_NULLABLE", "SS_IS_SPARSE", "SS_IS_COLUMN_SET",
        "SS_IS_COMPUTED", "SS_IS_IDENTITY", "SS_UDT_CATALOG_NAME", "SS_UDT_SCHEMA_NAME",
        "SS_UDT_ASSEMBLY_TYPE_NAME", "SS_XML_SCHEMACOLLECTION_CATALOG_NAME",
        "SS_XML_SCHEMACOLLECTION_SCHEMA_NAME", "SS_XML_SCHEMACOLLECTION_NAME", "SS_DATA_TYPE",
    ];

    // sp_pkeys: TABLE_QUALIFIER / TABLE_OWNER / TABLE_NAME / COLUMN_NAME /
    // PK_NAME (sysname), KEY_SEQ (smallint) — probe-confirmed shape.
    private static readonly SqlType[] SpPkeysSchema =
    [
        SqlType.SystemName, SqlType.SystemName, SqlType.SystemName,
        SqlType.SystemName, SqlType.SmallInt, SqlType.SystemName,
    ];

    private static readonly string[] SpPkeysColumnNames =
        ["TABLE_QUALIFIER", "TABLE_OWNER", "TABLE_NAME", "COLUMN_NAME", "KEY_SEQ", "PK_NAME"];

    // sp_statistics_100: the 13-column ODBC SQLStatistics result set.
    // Probe-confirmed types — sysname for the four name columns; smallint for
    // NON_UNIQUE / TYPE / SEQ_IN_INDEX; char(1) for COLLATION; int for
    // CARDINALITY / PAGES; varchar(128) for FILTER_CONDITION.
    private static readonly SqlType[] SpStatisticsSchema =
    [
        SqlType.SystemName, // TABLE_QUALIFIER
        SqlType.SystemName, // TABLE_OWNER
        SqlType.SystemName, // TABLE_NAME
        SqlType.SmallInt,   // NON_UNIQUE
        SqlType.SystemName, // INDEX_QUALIFIER
        SqlType.SystemName, // INDEX_NAME
        SqlType.SmallInt,   // TYPE
        SqlType.SmallInt,   // SEQ_IN_INDEX
        SqlType.SystemName, // COLUMN_NAME
        CatalogChar1,       // COLLATION
        SqlType.Int32,      // CARDINALITY
        SqlType.Int32,      // PAGES
        CatalogVarchar128,  // FILTER_CONDITION
    ];

    private static readonly string[] SpStatisticsColumnNames =
    [
        "TABLE_QUALIFIER", "TABLE_OWNER", "TABLE_NAME", "NON_UNIQUE", "INDEX_QUALIFIER",
        "INDEX_NAME", "TYPE", "SEQ_IN_INDEX", "COLUMN_NAME", "COLLATION", "CARDINALITY",
        "PAGES", "FILTER_CONDITION",
    ];

    // TABLE_NAME and TYPE are described NOT NULL (probed 2026-10-02 against SQL Server 2025).
    private static readonly bool[] SpStatisticsNullability =
        [true, true, false, true, true, true, false, true, true, true, true, true, true];

    // sp_stored_procedures: the 8-column ODBC SQLProcedures result set.
    // Probe-confirmed types — sysname for the two name columns, nvarchar(134)
    // for PROCEDURE_NAME, int for the three param/result counts, varchar(254)
    // for REMARKS, smallint for PROCEDURE_TYPE.
    private static readonly SqlType[] SpStoredProceduresSchema =
    [
        SqlType.SystemName, SqlType.SystemName, CatalogNVarchar134,
        SqlType.Int32, SqlType.Int32, SqlType.Int32, CatalogVarchar254, SqlType.SmallInt,
    ];

    private static readonly string[] SpStoredProceduresColumnNames =
    [
        "PROCEDURE_QUALIFIER", "PROCEDURE_OWNER", "PROCEDURE_NAME", "NUM_INPUT_PARAMS",
        "NUM_OUTPUT_PARAMS", "NUM_RESULT_SETS", "REMARKS", "PROCEDURE_TYPE",
    ];

    // ODBC type-mapping rows keyed by base type name, one index per version —
    // the same raw tables sp_datatype_info_100 serves, minus the identity /
    // sysname aliases (those carry the same DATA_TYPE as their base but a
    // duplicate name). sp_columns_100 reads DATA_TYPE, SQL_DATA_TYPE,
    // SQL_DATETIME_SUB, NUM_PREC_RADIX, and the parameterless PRECISION out of
    // these, so the two procs can't drift on the shared type facts.
    // Lazy so the build, and the raw tables it reads, wait for the first
    // procedure that needs them.
    private static readonly Lazy<FrozenDictionary<string, object?[]>> SpDatatypeInfoByNameV2 =
        new(() => BuildDatatypeInfoNameIndex(DatatypeInfoTables.DatatypeInfoV2Raw));

    private static readonly Lazy<FrozenDictionary<string, object?[]>> SpDatatypeInfoByNameV3 =
        new(() => BuildDatatypeInfoNameIndex(DatatypeInfoTables.DatatypeInfoV3Raw));

    private static FrozenDictionary<string, object?[]> BuildDatatypeInfoNameIndex(object?[][] raw)
    {
        var index = new Dictionary<string, object?[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in raw)
        {
            var name = (string)row[0]!;
            if (name.Contains("identity", StringComparison.Ordinal) || name == "sysname")
                continue;
            _ = index.TryAdd(name, row);
        }

        return index.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Handles <c>EXEC sp_tables [@table_name] [, @table_owner]
    /// [, @table_qualifier] [, @table_type]</c> — the proc ODBC's
    /// <c>SQLTables</c> / JDBC's <c>getTables</c> call to enumerate the current
    /// database's tables and views. <c>@table_name</c> / <c>@table_owner</c>
    /// are LIKE patterns (NULL → all) unless <c>@fUsePattern</c> is 0; <c>@table_qualifier</c> restricts to a
    /// database name (another is Msg 15250); <c>@table_type</c> is a quoted
    /// comma-list (<c>"'TABLE','VIEW'"</c>). Rows sort by TABLE_TYPE,
    /// TABLE_QUALIFIER, TABLE_OWNER, TABLE_NAME (probe-confirmed).
    /// <para>
    /// ODBC's three enumerations answer apart (captured 2026-10-18 against SQL
    /// Server 2025): a qualifier of <c>%</c> with an empty name and owner lists
    /// the databases but <c>model</c>, whatever the type; an owner of
    /// <c>%</c> with an empty name and qualifier lists the owners the listing
    /// would name; and a type of <c>%</c> with the other three empty lists the
    /// three table types — each after its own conditions and ending in a
    /// <c>RETURN</c>. An empty qualifier otherwise matches no database rather
    /// than being refused.
    /// </para>
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpTables(BatchContext batch)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (tableName, tableOwner, tableQualifier, tableType, usePattern) = ParseSpTablesArgs(arguments);
        if (SpTablesEnumeration(batch, tableName, tableOwner, tableQualifier, tableType) is var (enumerationSteps, enumeration))
        {
            foreach (var step in ProcedureSteps(batch, enumerationSteps))
                yield return step;
            yield return enumeration;
            yield return StatementDone(batch, StatementDoneKind.Return);
            yield break;
        }
        var database = batch.CurrentDatabase;
        var qualifier = SqlValue.FromSystemName(database.Name);
        var nullRemarks = SqlValue.Null(CatalogVarchar254);
        // Under @fUsePattern = 0 a name and an owner match exactly, under the
        // database's collation.
        var namePattern = usePattern ? CompileCatalogPattern(database.Collation, tableName) : null;
        var ownerPattern = usePattern ? CompileCatalogPattern(database.Collation, tableOwner) : null;
        // A name without an owner, or with an empty one, is its own schema's;
        // where that holds none, only a pattern without one looks further.
        var unowned = string.IsNullOrEmpty(tableOwner);
        var ownSchema = unowned ? SchemaOfUnownedName(batch, tableName, HoldsTableOrView) : null;
        bool NameMatches(string candidate) => usePattern ? Matches(namePattern, candidate) : tableName is null || database.Collation.Equals(tableName, candidate);
        bool OwnerMatches(string candidate) =>
            ownSchema is not null ? database.Collation.Equals(ownSchema.Name, candidate)
            : unowned ? tableOwner is null && (usePattern || tableName is null)
            : usePattern ? Matches(ownerPattern, candidate) : database.Collation.Equals(tableOwner, candidate);
        var exactFound = false;
        var (tables, views) = (NamesTableType(tableType, "TABLE", database.Collation), NamesTableType(tableType, "VIEW", database.Collation));

        var rows = new List<SqlValue[]>();
        var visible = PermissionEnforcement.ObjectVisibility(batch, database);
        if (tableQualifier is null || batch.CurrentDatabase.Collation.Equals(tableQualifier, database.Name))
        {
            foreach (var (_, schema) in database.Schemas)
            {
                foreach (var (_, table) in schema.HeapTables)
                    exactFound |= tableName is not null && database.Collation.Equals(tableName, table.Name);
                foreach (var (_, view) in schema.Views)
                    exactFound |= tableName is not null && database.Collation.Equals(tableName, view.Name);
                if (!OwnerMatches(schema.Name))
                    continue;
                var owner = SqlValue.FromSystemName(schema.Name);
                foreach (var (_, table) in schema.HeapTables)
                {
                    if (visible?.Invoke(table) != false)
                        AddTableRow(rows, owner, table.Name, "TABLE");
                }
                foreach (var (_, view) in schema.Views)
                {
                    if (visible?.Invoke(view) != false)
                        AddTableRow(rows, owner, view.Name, "VIEW");
                }
            }

            // The catalog views list too, as views of their own schemas, and the
            // tables real ships beside them as tables (probed 2026-09-26 and
            // 2026-10-19 against SQL Server 2025).
            foreach (var (view, schemaId) in BuiltInResources.SystemViews.Value)
            {
                var schemaName = schemaId == Database.InformationSchemaId ? "INFORMATION_SCHEMA" : "sys";
                if (OwnerMatches(schemaName))
                    AddTableRow(rows, SqlValue.FromSystemName(schemaName), view.Name, view.IsTable ? "TABLE" : "VIEW");
            }
        }

        void AddTableRow(List<SqlValue[]> into, SqlValue owner, string name, string type)
        {
            if (!(type == "TABLE" ? tables : views) || !NameMatches(name))
                return;

            into.Add([
                qualifier, owner, SqlValue.FromSystemName(name),
                SqlValue.FromString(CatalogVarchar32, type), nullRemarks,
            ]);
        }

        rows.Sort((a, b) => CompareSpTablesRows(a, b, database.Collation));
        // An empty qualifier names no database, which isn't refused.
        if (CatalogQualifierRefusal(batch, "sp_tables", tableQualifier is "" ? null : tableQualifier, "IIIIII", 86) is { } refused)
        {
            foreach (var outcome in refused)
                yield return outcome;
            yield break;
        }
        foreach (var step in ProcedureSteps(batch, SpTablesSteps(tableName, tableOwner, tableQualifier, tableType, usePattern, exactFound)))
            yield return step;
        yield return new SimulatedSqlResultSet(SpTablesSchema, SpTablesColumnNames, rows) { OrderColumns = [4, 1, 2, 3], ColumnWireFlags = SpTablesWireFlags };
    }

    /// <summary>
    /// <c>sp_tables</c>' columns, each computed, as real's describe them
    /// (captured 2026-10-18 against SQL Server 2025).
    /// </summary>
    private static readonly byte[] SpTablesWireFlags = [ColumnCharacter.Computed, ColumnCharacter.Computed, ColumnCharacter.Computed, ColumnCharacter.Computed, ColumnCharacter.Computed];

    /// <summary>
    /// One of the ODBC enumerations <see cref="InvokeSpTables"/> answers apart,
    /// with the conditions it runs ahead of its result: the databases, the
    /// owners or the table types; null for an ordinary listing.
    /// </summary>
    private static (string Steps, SimulatedSqlResultSet Result)? SpTablesEnumeration(BatchContext batch, string? tableName, string? tableOwner, string? tableQualifier, string? tableType)
    {
        if (tableName is not "")
            return null;
        var nullName = SqlValue.Null(SqlType.SystemName);
        var nullType = SqlValue.Null(CatalogVarchar32);
        var nullRemarks = SqlValue.Null(CatalogVarchar254);
        if (tableOwner is "" && tableQualifier is "%")
        {
            var databases = batch.Connection.Simulation.Databases.EnumerateValues()
                .Where(static database => database.Name != Simulation.ModelDatabaseName)
                .Select(static database => database.Name)
                .Order(Collation.Baseline);
            List<SqlValue[]> databaseRows = [.. databases.Select(name => (SqlValue[])[SqlValue.FromSystemName(name), nullName, nullName, nullType, nullRemarks])];
            return ("I", new SimulatedSqlResultSet(SpTablesSchema, SpTablesColumnNames, databaseRows) { OrderColumns = [1], ColumnWireFlags = SpTablesWireFlags });
        }
        if (tableOwner is "%" && tableQualifier is "")
        {
            var database = batch.CurrentDatabase;
            var visible = PermissionEnforcement.ObjectVisibility(batch, database);
            var owners = new SortedSet<string>(database.Collation) { "INFORMATION_SCHEMA", "sys" };
            foreach (var (_, schema) in database.Schemas)
            {
                if (schema.HeapTables.EnumerateValues().Any(table => visible?.Invoke(table) != false)
                    || schema.Views.EnumerateValues().Any(view => visible?.Invoke(view) != false))
                {
                    _ = owners.Add(schema.Name);
                }
            }
            List<SqlValue[]> ownerRows = [.. owners.Select(owner => (SqlValue[])[nullName, SqlValue.FromSystemName(owner), nullName, nullType, nullRemarks])];
            return ("II", new SimulatedSqlResultSet(SpTablesSchema, SpTablesColumnNames, ownerRows) { OrderColumns = [2], ColumnWireFlags = SpTablesWireFlags });
        }
        if (tableOwner is "" && tableQualifier is "" && tableType is "%")
        {
            List<SqlValue[]> typeRows = [.. ((string[])["SYSTEM TABLE", "TABLE", "VIEW"]).Select(type => (SqlValue[])[nullName, nullName, nullName, SqlValue.FromString(CatalogVarchar32, type), nullRemarks])];
            return ("III", new SimulatedSqlResultSet(SpTablesSchema, SpTablesColumnNames, typeRows) { ColumnWireFlags = SpTablesWireFlags });
        }
        return null;
    }

    // Sort order: TABLE_TYPE, TABLE_QUALIFIER, TABLE_OWNER, TABLE_NAME, under
    // the database's collation.
    private static int CompareSpTablesRows(SqlValue[] a, SqlValue[] b, Collation collation)
    {
        for (var i = 3; ; i = i == 3 ? 0 : i + 1)
        {
            var cmp = collation.Compare(a[i].AsString, b[i].AsString);
            if (cmp != 0)
                return cmp;
            if (i == 2)
                return 0;
        }
    }

    private static (string? Name, string? Owner, string? Qualifier, string? Type, bool UsePattern) ParseSpTablesArgs(
        List<ProcArgument> arguments)
    {
        string? name = null, owner = null, qualifier = null, type = null;
        var usePattern = true;
        var positional = 0;
        foreach (var arg in arguments)
        {
            if (arg.Name is null)
            {
                switch (positional++)
                {
                    case 0: name = CatalogStringArg(arg); break;
                    case 1: owner = CatalogStringArg(arg); break;
                    case 2: qualifier = CatalogStringArg(arg); break;
                    case 3: type = CatalogStringArg(arg); break;
                    case 4: usePattern = CatalogUsePatternArg(arg); break;
                    default: throw CatalogBindingError(SimulatedSqlException.TooManyArgumentsToFunction("sp_tables"));
                }

                continue;
            }

            switch (arg.Name)
            {
                case var n when BuiltInToken.Equals(n, "table_name"): name = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "table_owner"): owner = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "table_qualifier"): qualifier = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "table_type"): type = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "fUsePattern"): usePattern = CatalogUsePatternArg(arg); break;
                default: throw CatalogBindingError(SimulatedSqlException.NotAParameterForProcedure(arg.Name, "sp_tables"));
            }
        }

        return (name, owner, qualifier, type, usePattern);
    }

    /// <summary>The ODBC driver generation an <c>sp_columns</c> version answers for.</summary>
    private enum SpColumnsVersion
    {
        Classic,
        V90,
        V100,
        V170,
    }

    /// <summary>
    /// Whether an ODBC catalog procedure's name argument picked one object —
    /// written without a wildcard (<c>%</c>, <c>_</c>, <c>[</c>) and found —
    /// which real answers ordered by position within that object, where a
    /// pattern or a miss orders by owner and name first (probed 2026-10-17
    /// against SQL Server 2025, <c>sp_columns</c> and
    /// <c>sp_stored_procedures</c>).
    /// </summary>
    private static bool NamesOneObject(string? name, bool found) =>
        found && name is not null && !HasCatalogWildcard(name);

    /// <summary>
    /// Handles <c>EXEC sp_columns_100 [@table_name] [, @table_owner]
    /// [, @table_qualifier] [, @column_name] [, @NameScope] [, @ODBCVer]</c> —
    /// the proc ODBC's <c>SQLColumns</c> / JDBC's <c>getColumns</c> call — and
    /// its versions. One row per column of every matching table / view, in
    /// ORDINAL_POSITION order. <c>@table_name</c> / <c>@table_owner</c> /
    /// <c>@column_name</c> are LIKE patterns; <c>@ODBCVer</c> (&lt; 3 → 2)
    /// selects the temporal DATA_TYPE codes / float-real precision the same way
    /// sp_datatype_info_100 does, and defaults to 3 for <c>_170</c> alone.
    /// <c>@NameScope</c> (<c>_100</c> and <c>_170</c>) is the ODBC driver's
    /// name scope: 0 lists a column set in place of its sparse columns, 2
    /// every column, 3 the sparse columns alone, and any other value nothing;
    /// <c>_170</c> lists the <c>json</c> and <c>vector</c> columns the others
    /// leave out, under ODBC 3 (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpColumns(BatchContext batch, string procedure, SpColumnsVersion version)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var classic = version == SpColumnsVersion.Classic;
        RequireFirstParameter(arguments, procedure, "table_name");
        var (tableName, tableOwner, tableQualifier, columnName, nameScope, odbcVer) = ParseSpColumnsArgs(arguments, procedure, version);
        var database = batch.CurrentDatabase;
        var qualifier = SqlValue.FromSystemName(database.Name);
        var byName = (odbcVer >= 3 ? SpDatatypeInfoByNameV3 : SpDatatypeInfoByNameV2).Value;
        var namePattern = CompileCatalogPattern(database.Collation, tableName);
        var ownerPattern = CompileCatalogPattern(database.Collation, tableOwner);
        var columnPattern = CompileCatalogPattern(database.Collation, columnName);
        // An owner of % is none here.
        var ownSchema = tableOwner is null or "%" ? SchemaOfUnownedName(batch, tableName, HoldsTableOrView) : null;

        var rows = new List<SqlValue[]>();
        var matchedObject = false;
        var visible = PermissionEnforcement.ObjectVisibility(batch, database);
        // In tempdb a #temp name finds the session's table, listed under its
        // name inside tempdb (probed 2026-10-06 against SQL Server 2025).
        if (database.Name == TempdbDatabaseName && tableName is ['#', ..] && !tableName.StartsWith("##", StringComparison.Ordinal)
            && batch.TryResolveTable(new MultiPartName(tableName), out var tempTable) && Matches(ownerPattern, Database.DefaultSchemaName))
        {
            matchedObject = true;
            AppendColumnRows(rows, qualifier, SqlValue.FromSystemName(Database.DefaultSchemaName), tempTable.CatalogName, tempTable.Columns, byName, columnPattern, version, nameScope, odbcVer);
        }
        if (nameScope is 0 or 2 or 3 && (tableQualifier is null || batch.CurrentDatabase.Collation.Equals(tableQualifier, database.Name)))
        {
            foreach (var schema in database.Schemas.EnumerateValues().OrderBy(s => s.Name, database.Collation))
            {
                if (ownSchema is null ? !Matches(ownerPattern, schema.Name) : schema != ownSchema)
                    continue;
                var owner = SqlValue.FromSystemName(schema.Name);
                foreach (var table in schema.HeapTables.EnumerateValues().OrderBy(t => t.Name, database.Collation))
                {
                    if (Matches(namePattern, table.Name) && visible?.Invoke(table) != false)
                    {
                        matchedObject = true;
                        AppendColumnRows(rows, qualifier, owner, table.Name, table.Columns, byName, columnPattern, version, nameScope, odbcVer);
                    }
                }

                foreach (var view in schema.Views.EnumerateValues().OrderBy(v => v.Name, database.Collation))
                {
                    if (Matches(namePattern, view.Name) && visible?.Invoke(view) != false)
                    {
                        matchedObject = true;
                        AppendColumnRows(rows, qualifier, owner, view.Name, view.CatalogColumns(), byName, columnPattern, version, nameScope, odbcVer);
                    }
                }

                // The schema's catalog views list their columns too (probed
                // 2026-09-26 against SQL Server 2025).
                foreach (var (systemView, schemaId) in BuiltInResources.SystemViews.Value.OrderBy(v => v.View.Name, database.Collation))
                {
                    if (schemaId == schema.SchemaId && Matches(namePattern, systemView.Name))
                        AppendColumnRows(rows, qualifier, owner, systemView.Name, systemView.Columns, byName, columnPattern, version, nameScope, odbcVer);
                }
            }
        }

        var result = version switch
        {
            SpColumnsVersion.Classic => new SimulatedSqlResultSet(ClassicSpColumnsSchema, ClassicSpColumnsColumnNames, rows),
            SpColumnsVersion.V90 => new SimulatedSqlResultSet(SpColumns90Schema, SpColumns90ColumnNames, rows),
            _ => new SimulatedSqlResultSet(SpColumnsSchema, SpColumnsColumnNames, rows) { ColumnNullability = SpColumnsNullability },
        };
        var oneObject = NamesOneObject(tableName, matchedObject);
        // The qualifier is checked after the version's and ODBC version's
        // leading statements and two conditions.
        var checkedAfter = (version is SpColumnsVersion.Classic or SpColumnsVersion.V170 ? "S" : "") + "I" + (odbcVer != 3 || version == SpColumnsVersion.V170 ? "S" : "") + "II";
        if (CatalogQualifierRefusal(batch, procedure, tableQualifier, checkedAfter, version switch { SpColumnsVersion.Classic => 24, SpColumnsVersion.V90 => 22, SpColumnsVersion.V100 => 23, _ => 26 }) is { } refused)
        {
            foreach (var outcome in refused)
                yield return outcome;
            yield break;
        }
        foreach (var step in ProcedureSteps(batch, SpColumnsSteps(version, odbcVer, tableName, tableOwner, tableQualifier, columnName, oneObject)))
            yield return step;
        result.OrderColumns = oneObject ? [17] : [2, 3, 17];
        yield return result;
    }

    private static void AppendColumnRows(
        List<SqlValue[]> rows, SqlValue qualifier, SqlValue owner, string tableName,
        HeapColumn[] columns, FrozenDictionary<string, object?[]> byName, LikeMatcher? columnPattern, SpColumnsVersion version, int? nameScope, int odbcVer)
    {
        var tableNameValue = SqlValue.FromSystemName(tableName);
        var hasColumnSet = Array.Exists(columns, static column => column.IsColumnSet);
        // Real lists a vector or json column only from _170 under ODBC 3:
        // the older versions' sp_datatype_info has no entry for either for
        // the join to find (probed 2026-09-26 and 2026-10-16 against SQL
        // Server 2025).
        var listsNewTypes = version == SpColumnsVersion.V170 && odbcVer >= 3;
        for (var i = 0; i < columns.Length; i++)
        {
            var col = columns[i].Described;
            // A sparse column set stands in for its sparse columns (probed
            // 2026-10-06), unless the name scope asks for them.
            var inScope = nameScope switch
            {
                2 => true,
                3 => col.IsSparse,
                _ => !(hasColumnSet && col.IsSparse),
            };
            if (!inScope || !Matches(columnPattern, col.Name) || (col.Type is VectorSqlType or JsonSqlType && !listsNewTypes))
                continue;
            var row = col.Type is VectorSqlType or JsonSqlType
                ? NewTypeSpColumnsRow(qualifier, owner, tableNameValue, col, i + 1)
                : BuildSpColumnsRow(qualifier, owner, tableNameValue, col, i + 1, byName);
            rows.Add(version switch
            {
                SpColumnsVersion.Classic => ClassicSpColumnsRow(row, col),
                SpColumnsVersion.V90 => SpColumns90Row(row, col),
                _ => row,
            });
        }
    }

    /// <summary>
    /// A <c>json</c> or <c>vector</c> column as <c>sp_columns_170</c> reports
    /// it: <c>SQL_SS_JSON</c> (-157) of length 0, or <c>SQL_SS_VECTOR</c>
    /// (-156) of its byte length and scale 0, with its own type id as
    /// <c>SS_DATA_TYPE</c> (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static SqlValue[] NewTypeSpColumnsRow(SqlValue qualifier, SqlValue owner, SqlValue tableName, HeapColumn col, int ordinal)
    {
        var (code, typeName, length, ssDataType) = col.Type is VectorSqlType vector ? ((short)-156, "vector", vector.ByteLength, (byte)245) : ((short)-157, "json", 0, (byte)244);
        var nullSmall = SqlValue.Null(SqlType.SmallInt);
        var zero = SqlValue.FromInt16(0);
        var nullName = SqlValue.Null(SqlType.SystemName);
        return
        [
            qualifier, owner, tableName, SqlValue.FromSystemName(col.Name), SqlValue.FromInt16(code), SqlValue.FromSystemName(typeName),
            code == -157 ? SqlValue.FromInt32(0) : SqlValue.Null(SqlType.Int32), SqlValue.FromInt32(length),
            code == -156 ? zero : nullSmall, nullSmall, SqlValue.FromInt16(col.Nullable ? (short)1 : (short)0), SqlValue.Null(CatalogVarchar254),
            SpColumnDefault(col), SqlValue.FromInt16(code), nullSmall, SqlValue.FromInt32(length), SqlValue.FromInt32(ordinal),
            SqlValue.FromString(CatalogVarchar254, col.Nullable ? "YES" : "NO"), SqlValue.FromInt16(col.IsSparse ? (short)1 : (short)0), zero,
            SqlValue.FromInt16(col.Computed is not null ? (short)1 : (short)0), zero, nullName, nullName, SqlValue.Null(CatalogNVarchar4000),
            nullName, nullName, nullName, SqlValue.FromByte(ssDataType),
        ];
    }

    // DATA_TYPE and SQL_DATA_TYPE go out NOT NULL from _100 on (probed
    // 2026-10-16 against SQL Server 2025).
    private static readonly bool[] SpColumnsNullability = [.. Enumerable.Range(0, 29).Select(static i => i is not (4 or 13))];

    // sp_columns_90's 25 columns: sp_columns_100's without the four SS_IS_*
    // flags.
    private static readonly SqlType[] SpColumns90Schema = [.. SpColumnsSchema[..18], .. SpColumnsSchema[22..]];

    private static readonly string[] SpColumns90ColumnNames = [.. SpColumnsColumnNames[..18], .. SpColumnsColumnNames[22..]];

    /// <summary>
    /// An <c>sp_columns_100</c> row as <c>sp_columns_90</c> reports it (probed
    /// 2026-10-16 against SQL Server 2025): the date and time types after
    /// <c>datetime</c> read as the older <c>sp_columns</c> reads them, an
    /// <c>nvarchar</c> (-9) of their literal's length, and a spatial type as a
    /// <c>varbinary</c> (-3) of length -1; the MAX types, <c>xml</c> and the
    /// other CLR types keep their <c>_100</c> values.
    /// </summary>
    private static SqlValue[] SpColumns90Row(SqlValue[] row, HeapColumn col)
    {
        SqlValue[] downlevel = [.. row[..18], .. row[22..]];
        switch (col.Type)
        {
            case DateSqlType or TimeSqlType or DateTime2SqlType or DateTimeOffsetSqlType:
                Array.Copy(ClassicSpColumnsRow(row, col), downlevel, 18);
                break;
            case SpatialSqlType:
                downlevel[4] = downlevel[13] = SqlValue.FromInt16(-3);
                downlevel[7] = SqlValue.FromInt32(-1);
                break;
        }
        return downlevel;
    }

    // The older sp_columns' 19 columns: sp_columns_100's first 18 plus its
    // closing SS_DATA_TYPE.
    private static readonly SqlType[] ClassicSpColumnsSchema = [.. SpColumnsSchema[..18], SpColumnsSchema[28]];

    private static readonly string[] ClassicSpColumnsColumnNames = [.. SpColumnsColumnNames[..18], SpColumnsColumnNames[28]];

    /// <summary>
    /// An <c>sp_columns_100</c> row as the older <c>sp_columns</c> reports it,
    /// for drivers that predate the newer types (probed 2026-09-25 against SQL
    /// Server 2025): <c>date</c> / <c>time</c> / <c>datetime2</c> /
    /// <c>datetimeoffset</c> read as <c>nvarchar</c> (-9) of their literal's
    /// length, <c>xml</c> and <c>nvarchar(max)</c> as <c>ntext</c> (-10),
    /// <c>varchar(max)</c> as <c>text</c> (-1), <c>varbinary(max)</c> as
    /// <c>image</c> (-4), and the CLR types as <c>image</c>-coded (-4) under
    /// their own names; every other column keeps its <c>_100</c> values.
    /// </summary>
    private static SqlValue[] ClassicSpColumnsRow(SqlValue[] row, HeapColumn col)
    {
        var classic = new SqlValue[19];
        Array.Copy(row, classic, 18);
        classic[18] = row[28];

        var isMax = col.MaxLength == SqlType.MaxLengthSentinel;
        (short DataType, string? TypeName, int Precision, int Length, int? OctetLength)? downlevel = col.Type switch
        {
            DateSqlType or TimeSqlType or DateTime2SqlType or DateTimeOffsetSqlType =>
                (-9, null, row[6].AsInt32, row[6].AsInt32 * 2, null),
            XmlSqlType => (-10, null, 1073741823, 2147483646, 2147483646),
            NVarcharSqlType when isMax || col.Type is NVarcharSqlType { length: SqlType.MaxLengthSentinel } =>
                (-10, "ntext", 1073741823, 2147483646, 2147483646),
            VarcharSqlType when isMax || col.Type is VarcharSqlType { length: SqlType.MaxLengthSentinel } =>
                (-1, "text", 2147483647, 2147483647, 2147483647),
            VarbinarySqlType when isMax || col.Type is VarbinarySqlType { length: SqlType.MaxLengthSentinel } =>
                (-4, "image", 2147483647, 2147483647, 2147483647),
            SpatialSqlType => (-4, null, 2147483647, 2147483647, 2147483647),
            HierarchyIdSqlType => (-4, null, 892, 892, 892),
            ClrUdtSqlType udt => (-4, null, udt.Udt.MaxByteSize, udt.Udt.MaxByteSize, udt.Udt.MaxByteSize),
            _ => null,
        };
        if (downlevel is { } mapped)
        {
            classic[4] = SqlValue.FromInt16(mapped.DataType);
            if (mapped.TypeName is { } typeName)
                classic[5] = SqlValue.FromSystemName(typeName);
            classic[6] = SqlValue.FromInt32(mapped.Precision);
            classic[7] = SqlValue.FromInt32(mapped.Length);
            classic[8] = SqlValue.Null(SqlType.SmallInt);
            classic[9] = SqlValue.Null(SqlType.SmallInt);
            classic[13] = SqlValue.FromInt16(mapped.DataType);
            classic[14] = SqlValue.Null(SqlType.SmallInt);
            classic[15] = mapped.OctetLength is { } octets ? SqlValue.FromInt32(octets) : SqlValue.Null(SqlType.Int32);
        }

        return classic;
    }

    private static SqlValue[] BuildSpColumnsRow(
        SqlValue qualifier, SqlValue owner, SqlValue tableName,
        HeapColumn col, int ordinal, FrozenDictionary<string, object?[]> byName)
    {
        // numeric keeps its own spelling, with its own ODBC code (probed
        // 2026-10-02 against SQL Server 2025).
        var spelledNumeric = col.SpelledNumeric && col.Type is DecimalSqlType;
        var baseName = spelledNumeric ? "numeric" : SpColumnsTypeName(col.Type);
        // A CLR type has no sp_datatype_info row: real reports it as
        // SQL_SS_UDT (-151) with no radix or datetime subcode.
        var clrAssemblyName = SpColumnsClrAssemblyName(col.Type);
        // sysname reads nvarchar's type facts under its own name.
        var row = clrAssemblyName is null
            ? byName[baseName == "sysname" ? "nvarchar" : baseName]
            : [baseName, -151, null, null, null, null, null, null, null, null, null, null, null, null, null, -151, null, null, null, null];
        var (typePrecision, length, scale, charOctetLength) = SpColumnGeometry(col);
        var precision = typePrecision ?? (int)row[2]!;
        // A view's column passing an identity through reads as one too, and an
        // alias-typed column names its alias (probed 2026-09-26 against SQL
        // Server 2025). An exact-numeric identity spells its type with empty
        // parentheses, `decimal() identity` (probed 2026-10-02).
        var isIdentity = (col.Identity ?? col.IdentitySource) is not null;
        var isComputed = col.Computed is not null && !col.IsColumnSet;
        var shownName = col.AliasType?.Name ?? (isIdentity && col.Type is DecimalSqlType ? baseName + "()" : baseName);

        SqlValue Smallint(object? cell) =>
            cell is null ? SqlValue.Null(SqlType.SmallInt) : SqlValue.FromInt16((short)(int)cell);
        SqlValue NullableInt(int? value) =>
            value is { } v ? SqlValue.FromInt32(v) : SqlValue.Null(SqlType.Int32);
        SqlValue Flag(bool value) => SqlValue.FromInt16(value ? (short)1 : (short)0);

        return
        [
            qualifier,
            owner,
            tableName,
            SqlValue.FromSystemName(col.Name),
            SqlValue.FromInt16((short)(int)row[1]!),                              // DATA_TYPE
            SqlValue.FromSystemName(isIdentity ? shownName + " identity" : shownName), // TYPE_NAME
            SqlValue.FromInt32(precision),                                       // PRECISION
            SqlValue.FromInt32(length),                                          // LENGTH
            scale is { } s ? SqlValue.FromInt16((short)s) : SqlValue.Null(SqlType.SmallInt), // SCALE
            Smallint(row[17]),                                                   // RADIX
            Flag(col.Nullable),                                                  // NULLABLE
            SqlValue.Null(CatalogVarchar254),                                    // REMARKS
            SpColumnDefault(col),                                                // COLUMN_DEF
            SqlValue.FromInt16((short)(int)row[15]!),                            // SQL_DATA_TYPE
            Smallint(row[16]),                                                   // SQL_DATETIME_SUB
            NullableInt(charOctetLength),                                        // CHAR_OCTET_LENGTH
            SqlValue.FromInt32(ordinal),                                         // ORDINAL_POSITION
            SqlValue.FromString(CatalogVarchar254, col.Nullable ? "YES" : "NO"), // IS_NULLABLE
            Flag(col.IsSparse),                                                  // SS_IS_SPARSE
            Flag(col.IsColumnSet),                                               // SS_IS_COLUMN_SET
            Flag(isComputed),                                                    // SS_IS_COMPUTED
            Flag(isIdentity),                                                    // SS_IS_IDENTITY
            clrAssemblyName is null ? SqlValue.Null(SqlType.SystemName) : qualifier,              // SS_UDT_CATALOG_NAME
            clrAssemblyName is null ? SqlValue.Null(SqlType.SystemName) : SqlValue.FromSystemName("sys"), // SS_UDT_SCHEMA_NAME
            clrAssemblyName is null                                              // SS_UDT_ASSEMBLY_TYPE_NAME
                ? SqlValue.Null(CatalogNVarchar4000)
                : SqlValue.FromString(CatalogNVarchar4000, clrAssemblyName),
            SqlValue.Null(SqlType.SystemName),                                   // SS_XML_SCHEMACOLLECTION_CATALOG_NAME
            SqlValue.Null(SqlType.SystemName),                                   // SS_XML_SCHEMACOLLECTION_SCHEMA_NAME
            SqlValue.Null(SqlType.SystemName),                                   // SS_XML_SCHEMACOLLECTION_NAME
            SqlValue.FromByte(spelledNumeric ? (byte)(col.Nullable ? 108 : 63) : SpColumnsSsDataType(col.Type, col.Nullable)), // SS_DATA_TYPE
        ];
    }

    private static SqlValue SpColumnDefault(HeapColumn col) =>
        col.DefaultConstraint?.Definition is { } def
            ? SqlValue.FromString(CatalogNVarchar4000, def)
            : SqlValue.Null(CatalogNVarchar4000);

    // The ODBC/legacy base type name — the key into the sp_datatype_info raw
    // tables. A DecimalSqlType reads as decimal here; the numeric spelling is
    // the column's own SpelledNumeric, which the caller checks first.
    // sysname reports as nvarchar.
    private static string SpColumnsTypeName(SqlType type) => type switch
    {
        _ when type == SqlType.Bit => "bit",
        _ when type == SqlType.TinyInt => "tinyint",
        _ when type == SqlType.SmallInt => "smallint",
        _ when type == SqlType.Int32 => "int",
        _ when type == SqlType.BigInt => "bigint",
        DecimalSqlType => "decimal",
        _ when type == SqlType.Money => "money",
        _ when type == SqlType.SmallMoney => "smallmoney",
        _ when type == SqlType.Float => "float",
        _ when type == SqlType.Real => "real",
        _ when type == SqlType.Date => "date",
        _ when type == SqlType.SmallDateTime => "smalldatetime",
        _ when type == SqlType.DateTime => "datetime",
        DateTime2SqlType => "datetime2",
        TimeSqlType => "time",
        DateTimeOffsetSqlType => "datetimeoffset",
        _ when type == SqlType.UniqueIdentifier => "uniqueidentifier",
        _ when type == SqlType.RowVersion => "timestamp",
        _ when type is TextSqlType => "text",
        _ when type is NTextSqlType => "ntext",
        _ when type == SqlType.Image => "image",
        _ when type is SystemNameSqlType => "sysname",
        CharSqlType => "char",
        NCharSqlType => "nchar",
        VarcharSqlType => "varchar",
        NVarcharSqlType => "nvarchar",
        BinarySqlType => "binary",
        VarbinarySqlType => "varbinary",
        XmlSqlType => "xml",
        SqlVariantSqlType => "sql_variant",
        GeographySqlType => "geography",
        GeometrySqlType => "geometry",
        HierarchyIdSqlType => "hierarchyid",
        ClrUdtSqlType udt => udt.Udt.Name,
        _ => throw new NotSupportedException($"sp_columns_100 does not model {type} columns."),
    };

    // The assembly-qualified CLR type sp_columns_100 names for a CLR-typed
    // column's SS_UDT_ASSEMBLY_TYPE_NAME (probed 2026-09-25), or null for
    // every other type.
    private static string? SpColumnsClrAssemblyName(SqlType type) => type switch
    {
        GeographySqlType => "Microsoft.SqlServer.Types.SqlGeography, " + SqlServerTypesAssembly,
        GeometrySqlType => "Microsoft.SqlServer.Types.SqlGeometry, " + SqlServerTypesAssembly,
        HierarchyIdSqlType => "Microsoft.SqlServer.Types.SqlHierarchyId, " + SqlServerTypesAssembly,
        ClrUdtSqlType udt => udt.Udt.AssemblyQualifiedName,
        _ => null,
    };

    private const string SqlServerTypesAssembly =
        "Microsoft.SqlServer.Types, Version=11.0.0.0, Culture=neutral, PublicKeyToken=89845dcd8080cc91";

    // Per-column geometry: PRECISION (null → take the parameterless value from
    // the sp_datatype_info row), LENGTH, SCALE, CHAR_OCTET_LENGTH. All
    // probe-confirmed against SQL Server 2025. LENGTH is the ODBC transfer
    // size in bytes (storage bytes for numerics, the *_STRUCT size for
    // date/time, byte width for strings/binary, precision+2 for decimal/money);
    // CHAR_OCTET_LENGTH is set only for string / binary / LOB / xml types
    // (where it equals LENGTH) and NULL otherwise.
    private static (int? Precision, int Length, int? Scale, int? CharOctetLength) SpColumnGeometry(HeapColumn col) =>
        col.Type switch
        {
            _ when col.Type == SqlType.Bit => (null, 1, null, null),
            _ when col.Type == SqlType.TinyInt => (null, 1, 0, null),
            _ when col.Type == SqlType.SmallInt => (null, 2, 0, null),
            _ when col.Type == SqlType.Int32 => (null, 4, 0, null),
            _ when col.Type == SqlType.BigInt => (null, 8, 0, null),
            DecimalSqlType d => (d.precision, d.precision + 2, d.scale, null),
            _ when col.Type == SqlType.Money => (null, 21, 4, null),
            _ when col.Type == SqlType.SmallMoney => (null, 12, 4, null),
            _ when col.Type == SqlType.Float => (null, 8, null, null),
            _ when col.Type == SqlType.Real => (null, 4, null, null),
            _ when col.Type == SqlType.Date => (null, 6, 0, null),
            _ when col.Type == SqlType.SmallDateTime => (null, 16, 0, null),
            _ when col.Type == SqlType.DateTime => (null, 16, 3, null),
            DateTime2SqlType dt2 => (ScaledTemporalPrecision(19, dt2.precision), 16, dt2.precision, null),
            TimeSqlType tm => (ScaledTemporalPrecision(8, tm.precision), 12, tm.precision, null),
            DateTimeOffsetSqlType dto => (ScaledTemporalPrecision(26, dto.precision), 20, dto.precision, null),
            _ when col.Type == SqlType.UniqueIdentifier => (null, 16, null, null),
            _ when col.Type == SqlType.RowVersion => (null, 8, null, 8),
            _ when col.Type is TextSqlType => (null, 2147483647, null, 2147483647),
            _ when col.Type is NTextSqlType => (null, 2147483646, null, 2147483646),
            _ when col.Type == SqlType.Image => (null, 2147483647, null, 2147483647),
            XmlSqlType => (null, 0, null, 0),
            _ when col.Type is SystemNameSqlType => (128, 256, null, 256),
            CharSqlType c => (c.length, c.length, null, c.length),
            NCharSqlType nc => (nc.length, nc.length * 2, null, nc.length * 2),
            VarcharSqlType vc => vc.length < 1 ? (0, 0, null, 0) : (vc.length, vc.length, null, vc.length),
            NVarcharSqlType nv => nv.length < 1 ? (0, 0, null, 0) : (nv.length, nv.length * 2, null, nv.length * 2),
            BinarySqlType bn => (bn.length, bn.length, null, bn.length),
            VarbinarySqlType vb => vb.length < 1 ? (0, 0, null, 0) : (vb.length, vb.length, null, vb.length),
            SqlVariantSqlType => (0, 8000, null, 8000),
            SpatialSqlType => (0, 0, null, 0),
            HierarchyIdSqlType => (892, 892, null, 892),
            ClrUdtSqlType udt => (udt.Udt.MaxByteSize, udt.Udt.MaxByteSize, null, udt.Udt.MaxByteSize),
            _ => throw new NotSupportedException($"sp_columns_100 does not model {col.Type} columns."),
        };

    /// <summary>
    /// The rendered width of a fractional-second temporal type — the ODBC
    /// display precision <c>sp_columns_100</c> and <c>sp_help</c> both report.
    /// A zero scale renders no fractional part, so it stays at the base width;
    /// any other scale adds its digits plus the decimal point.
    /// </summary>
    internal static int ScaledTemporalPrecision(int baseWidth, int scale) =>
        scale == 0 ? baseWidth : baseWidth + scale + 1;

    // SS_DATA_TYPE: the legacy tabular-storage token (old syscolumns.type).
    // Integer / exact-numeric / approximate / money / datetime types switch to
    // their nullable ("N") variant when the column allows NULL, and the
    // fixed-length char / binary families (timestamp included) to their
    // variable-length token; variable strings / binaries, uniqueidentifier,
    // bit, sql_variant, the fraction-second temporal types and xml carry one
    // token regardless. Probe-confirmed against SQL Server 2025 (2026-09-25);
    // bigint's 63 / 108 pairing is a documented sp_columns quirk.
    private static byte SpColumnsSsDataType(SqlType type, bool nullable)
    {
        var (notNull, orNull) = type switch
        {
            _ when type == SqlType.Bit => (50, 50),
            _ when type == SqlType.TinyInt => (48, 38),
            _ when type == SqlType.SmallInt => (52, 38),
            _ when type == SqlType.Int32 => (56, 38),
            _ when type == SqlType.BigInt => (63, 108),
            DecimalSqlType => (55, 106),
            _ when type == SqlType.Money => (60, 110),
            _ when type == SqlType.SmallMoney => (122, 110),
            _ when type == SqlType.Float => (62, 109),
            _ when type == SqlType.Real => (59, 109),
            _ when type == SqlType.DateTime => (61, 111),
            _ when type == SqlType.SmallDateTime => (58, 111),
            _ when type == SqlType.Date => (0, 0),
            TimeSqlType => (0, 0),
            DateTime2SqlType => (0, 0),
            DateTimeOffsetSqlType => (0, 0),
            _ when type == SqlType.UniqueIdentifier => (37, 37),
            _ when type == SqlType.RowVersion => (45, 37),
            _ when type is TextSqlType => (35, 35),
            _ when type is NTextSqlType => (35, 35),
            _ when type == SqlType.Image => (34, 34),
            XmlSqlType => (0, 0),
            SqlVariantSqlType => (39, 39),
            SpatialSqlType or HierarchyIdSqlType or ClrUdtSqlType => (23, 23),
            CharSqlType or NCharSqlType => (47, 39),
            VarcharSqlType or NVarcharSqlType => (39, 39),
            _ when type is SystemNameSqlType => (39, 39),
            BinarySqlType => (45, 37),
            VarbinarySqlType => (37, 37),
            _ => (0, 0),
        };

        return (byte)(nullable ? orNull : notNull);
    }

    // The older sp_columns takes no @fUsePattern, and reads any @ODBCVer but 3
    // as 2 where the later versions read any value from 3 up as 3; _100 and
    // _170 take @NameScope ahead of @ODBCVer (probed 2026-10-16 against SQL
    // Server 2025).
    private static (string? Name, string? Owner, string? Qualifier, string? Column, int? NameScope, int OdbcVer) ParseSpColumnsArgs(
        List<ProcArgument> arguments, string procedureName, SpColumnsVersion version)
    {
        var classic = version == SpColumnsVersion.Classic;
        var scoped = version is SpColumnsVersion.V100 or SpColumnsVersion.V170;
        string? name = null, owner = null, qualifier = null, column = null;
        int? nameScope = 0;
        var odbcVer = version == SpColumnsVersion.V170 ? 3 : 2;
        var positional = 0;
        foreach (var arg in arguments)
        {
            if (arg.Name is null)
            {
                switch (positional++)
                {
                    case 0: name = CatalogStringArg(arg); break;
                    case 1: owner = CatalogStringArg(arg); break;
                    case 2: qualifier = CatalogStringArg(arg); break;
                    case 3: column = CatalogStringArg(arg); break;
                    case 4 when scoped: nameScope = CatalogNameScope(arg); break;
                    case 4: odbcVer = CatalogOdbcVer(arg); break;
                    case 5 when scoped: odbcVer = CatalogOdbcVer(arg); break;
                    case 5 when !classic: break; // @fUsePattern — pattern mode is always on
                    case 6 when scoped: break;
                    default: throw CatalogBindingError(SimulatedSqlException.TooManyArgumentsToFunction(procedureName));
                }

                continue;
            }

            switch (arg.Name)
            {
                case var n when BuiltInToken.Equals(n, "table_name"): name = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "table_owner"): owner = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "table_qualifier"): qualifier = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "column_name"): column = CatalogStringArg(arg); break;
                case var n when scoped && BuiltInToken.Equals(n, "NameScope"): nameScope = CatalogNameScope(arg); break;
                case var n when BuiltInToken.Equals(n, "ODBCVer"): odbcVer = CatalogOdbcVer(arg); break;
                case var n when !classic && BuiltInToken.Equals(n, "fUsePattern"): break;
                default: throw CatalogBindingError(SimulatedSqlException.NotAParameterForProcedure(arg.Name, procedureName));
            }
        }

        return (name, owner, qualifier, column, nameScope, classic ? (odbcVer == 3 ? 3 : 2) : odbcVer < 3 ? 2 : 3);
    }

    // A surplus argument (Msg 8144), an unknown name (Msg 8145) or an argument
    // to a procedure taking none (Msg 8146) is the parameter binder's refusal
    // to the catalog procedures, at line 0 (probed 2026-10-16 against SQL
    // Server 2025).
    private static SimulatedSqlException CatalogBindingError(SimulatedSqlException refusal)
    {
        refusal.SystemProcedureBindingError = true;
        return refusal;
    }

    // A NULL @NameScope lists nothing.
    private static int? CatalogNameScope(ProcArgument arg) =>
        arg.IsDefault ? 0 : arg.Value.IsNull ? null : ScalarArguments.CoerceProcedureParameter(arg.Value, SqlType.Int32);

    /// <summary>
    /// Handles <c>EXEC sp_pkeys @table_name [, @table_owner]
    /// [, @table_qualifier]</c> — the proc ODBC's <c>SQLPrimaryKeys</c> /
    /// JDBC's <c>getPrimaryKeys</c> call. One row per primary-key column of the
    /// named table, in key order; <c>KEY_SEQ</c> is the 1-based position within
    /// the key and <c>PK_NAME</c> is the constraint name. <c>@table_name</c> /
    /// <c>@table_owner</c> are exact identifiers (not LIKE patterns —
    /// probe-confirmed: a wildcard matches nothing); a table with no PRIMARY KEY
    /// yields zero rows.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpPkeys(BatchContext batch)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        RequireFirstParameter(arguments, "sp_pkeys", "table_name");
        var (tableName, tableOwner, tableQualifier) = ParseSpPkeysArgs(arguments);
        var database = batch.CurrentDatabase;
        var collation = database.Collation;
        var qualifier = SqlValue.FromSystemName(database.Name);

        var rows = new List<SqlValue[]>();
        var ownSchema = tableOwner is null ? SchemaOfUnownedName(batch, tableName, HoldsTableOrView) : null;
        if (tableName is not null && (tableQualifier is null || collation.Equals(tableQualifier, database.Name)))
        {
            foreach (var (_, schema) in database.Schemas)
            {
                if (tableOwner is null ? schema != ownSchema : !collation.Equals(tableOwner, schema.Name))
                    continue;
                if (!schema.HeapTables.TryGetValue(tableName, out var table) || table.IsTableVariable)
                    continue;

                var pk = FindPrimaryKey(table);
                if (pk is null)
                    continue;

                var owner = SqlValue.FromSystemName(schema.Name);
                var tableNameValue = SqlValue.FromSystemName(table.Name);
                var pkName = SqlValue.FromSystemName(pk.Name);
                for (var i = 0; i < pk.FullOrdinals.Length; i++)
                {
                    var column = table.Columns[pk.FullOrdinals[i]];
                    rows.Add([
                        qualifier, owner, tableNameValue,
                        SqlValue.FromSystemName(column.Name),
                        SqlValue.FromInt16((short)(i + 1)), pkName,
                    ]);
                }
            }
        }

        if (CatalogQualifierRefusal(batch, "sp_pkeys", tableQualifier, "II", 17) is { } refused)
        {
            foreach (var outcome in refused)
                yield return outcome;
            yield break;
        }
        foreach (var step in ProcedureSteps(batch, SpPkeysSteps(tableOwner, tableQualifier)))
            yield return step;
        yield return new SimulatedSqlResultSet(SpPkeysSchema, SpPkeysColumnNames, rows);
    }

    private static KeyConstraint? FindPrimaryKey(HeapTable table)
    {
        foreach (var constraint in table.KeyConstraints)
        {
            if (constraint.Kind == KeyConstraintKind.PrimaryKey)
                return constraint;
        }

        return null;
    }

    /// <summary>
    /// A catalog procedure's required first parameter, which real refuses
    /// with Msg 201 when it is passed neither by position nor by name — an
    /// explicit NULL is passing it (probed 2026-09-26 against SQL Server
    /// 2025).
    /// </summary>
    private static void RequireFirstParameter(List<ProcArgument> arguments, string procedureName, string parameterName)
    {
        foreach (var argument in arguments)
        {
            if (argument.Name is null || BuiltInToken.Equals(argument.Name, parameterName))
                return;
        }
        throw SimulatedSqlException.ProcedureExpectsParameter(procedureName, parameterName);
    }

    private static (string? Name, string? Owner, string? Qualifier) ParseSpPkeysArgs(List<ProcArgument> arguments)
    {
        string? name = null, owner = null, qualifier = null;
        var positional = 0;
        foreach (var arg in arguments)
        {
            if (arg.Name is null)
            {
                switch (positional++)
                {
                    case 0: name = CatalogStringArg(arg); break;
                    case 1: owner = CatalogStringArg(arg); break;
                    case 2: qualifier = CatalogStringArg(arg); break;
                    default: throw CatalogBindingError(SimulatedSqlException.TooManyArgumentsToFunction("sp_pkeys"));
                }

                continue;
            }

            switch (arg.Name)
            {
                case var n when BuiltInToken.Equals(n, "table_name"): name = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "table_owner"): owner = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "table_qualifier"): qualifier = CatalogStringArg(arg); break;
                default: throw CatalogBindingError(SimulatedSqlException.NotAParameterForProcedure(arg.Name, "sp_pkeys"));
            }
        }

        return (name, owner, qualifier);
    }

    /// <summary>
    /// Handles <c>EXEC sp_statistics_100 @table_name [, @table_owner]
    /// [, @table_qualifier] [, @index_name] [, @is_unique] [, @accuracy]
    /// [, @ODBCVer]</c> and its older twin <c>sp_statistics</c>, which real
    /// answers identically for the rowstore indexes the simulator models —
    /// the proc ODBC's <c>SQLStatistics</c> / JDBC's
    /// <c>getIndexInfo</c> call. Emits a table-cardinality summary row first
    /// (<c>TYPE = 0</c>, index columns NULL), then one row per index key column
    /// (<c>TYPE = 1</c> clustered / <c>3</c> nonclustered, <c>COLLATION</c>
    /// 'A'/'D', <c>NON_UNIQUE</c> 0/1). <c>@table_name</c> is an exact
    /// identifier; <c>@index_name</c> is a LIKE pattern over the index rows
    /// (default <c>'%'</c>; an explicit NULL emits the summary row alone —
    /// probed 2026-09-25);
    /// <c>@is_unique = 'Y'</c> restricts to unique indexes (the summary row is
    /// always emitted). <c>CARDINALITY</c> is the
    /// live row count for the table / clustered index (NULL for nonclustered)
    /// and <c>PAGES</c> is the heap's data-page count — an approximation, since
    /// the simulator keeps no separate clustered-index or statistics storage.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpStatistics(BatchContext batch, string procedureName)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        RequireFirstParameter(arguments, procedureName, "table_name");
        var (tableName, tableOwner, tableQualifier, indexName, uniqueOnly) = ParseSpStatisticsArgs(arguments, procedureName);
        var database = batch.CurrentDatabase;
        var collation = database.Collation;
        var qualifier = SqlValue.FromSystemName(database.Name);

        var rows = new List<SqlValue[]>();
        var ownSchema = tableOwner is null ? SchemaOfUnownedName(batch, tableName, HoldsTableOrView) : null;
        if (tableName is not null && (tableQualifier is null || collation.Equals(tableQualifier, database.Name)))
        {
            foreach (var (_, schema) in database.Schemas)
            {
                if (tableOwner is null ? schema != ownSchema : !collation.Equals(tableOwner, schema.Name))
                    continue;
                if (!schema.HeapTables.TryGetValue(tableName, out var table) || table.IsTableVariable)
                    continue;

                AppendStatisticsRows(rows, qualifier, schema.Name, table, indexName, uniqueOnly, collation);
            }
        }

        if (CatalogQualifierRefusal(batch, procedureName, tableQualifier, "", 22, returns: false) is { } refused)
        {
            foreach (var outcome in refused)
                yield return outcome;
            yield break;
        }
        yield return new SimulatedSqlResultSet(SpStatisticsSchema, SpStatisticsColumnNames, rows) { ColumnNullability = SpStatisticsNullability };
    }

    private static void AppendStatisticsRows(
        List<SqlValue[]> rows, SqlValue qualifier, string schemaName, HeapTable table,
        string? indexName, bool uniqueOnly, Collation collation)
    {
        var owner = SqlValue.FromSystemName(schemaName);
        var tableNameValue = SqlValue.FromSystemName(table.Name);
        var indexQualifier = SqlValue.FromSystemName(table.Name);
        var cardinality = SqlValue.FromInt32((int)table.Heap.CountLiveRows());
        var pages = SqlValue.FromInt32(table.Heap.Pages.Count);
        var nullShort = SqlValue.Null(SqlType.SmallInt);
        var nullName = SqlValue.Null(SqlType.SystemName);
        var nullChar = SqlValue.Null(CatalogChar1);
        var nullInt = SqlValue.Null(SqlType.Int32);
        // FILTER_CONDITION is NULL even for a filtered index (probed
        // 2026-10-02 against SQL Server 2025).
        var nullFilter = SqlValue.Null(CatalogVarchar128);

        // Table-cardinality summary row (SQL_TABLE_STAT): TYPE 0, every index
        // column NULL, CARDINALITY / PAGES from the live heap.
        rows.Add([
            qualifier, owner, tableNameValue, nullShort, nullName, nullName,
            SqlValue.FromInt16(0), nullShort, nullName, nullChar, cardinality, pages, nullFilter,
        ]);

        // @index_name is a LIKE pattern applied to the index rows; an explicit
        // NULL emits the summary row alone. The summary row above is always
        // present.
        if (indexName is null)
            return;
        var indexPattern = CompileCatalogPattern(collation, indexName);

        var indexRows = new List<SqlValue[]>();
        foreach (var identity in table.IndexIdentities())
        {
            if (identity.IsHeap || !Matches(indexPattern, identity.Name!))
                continue;

            var isClustered = identity.Type == 1;
            var (nonUnique, keyColumns) = StatisticsKeyColumns(table, identity);
            if (uniqueOnly && nonUnique != 0)
                continue;

            var type = SqlValue.FromInt16(isClustered ? (short)1 : (short)3);
            var nonUniqueValue = SqlValue.FromInt16((short)nonUnique);
            var indexNameValue = SqlValue.FromSystemName(identity.Name!);
            var rowCardinality = isClustered ? cardinality : nullInt;
            var rowPages = isClustered ? pages : nullInt;

            for (var i = 0; i < keyColumns.Length; i++)
            {
                var (columnName, descending) = keyColumns[i];
                indexRows.Add([
                    qualifier, owner, tableNameValue, nonUniqueValue, indexQualifier,
                    indexNameValue, type, SqlValue.FromInt16((short)(i + 1)),
                    SqlValue.FromSystemName(columnName),
                    SqlValue.FromString(CatalogChar1, descending ? "D" : "A"),
                    rowCardinality, rowPages, nullFilter,
                ]);
            }
        }

        // ODBC SQLStatistics row order: NON_UNIQUE, TYPE, INDEX_NAME,
        // SEQ_IN_INDEX (all ascending). The summary row stays first.
        indexRows.Sort((a, b) => CompareSpStatisticsRows(a, b, collation));
        rows.AddRange(indexRows);
    }

    // A constraint-backed index (PRIMARY KEY / UNIQUE) is always unique; a
    // CREATE INDEX-backed one carries its own UNIQUE flag. Either carries its
    // per-column ASC / DESC direction.
    private static (int NonUnique, (string Name, bool Descending)[] KeyColumns) StatisticsKeyColumns(
        HeapTable table, IndexIdentity identity)
    {
        if (identity.Constraint is { } constraint)
        {
            var columns = new (string, bool)[constraint.FullOrdinals.Length];
            for (var i = 0; i < columns.Length; i++)
                columns[i] = (table.Columns[constraint.FullOrdinals[i]].Name, constraint.IsDescending(i));
            return (0, columns);
        }

        var index = identity.Index!;
        var keyColumns = new (string, bool)[index.KeyColumns.Length];
        for (var i = 0; i < keyColumns.Length; i++)
        {
            var key = index.KeyColumns[i];
            keyColumns[i] = (table.Columns[key.ColumnOrdinal].Name, key.IsDescending);
        }

        return (index.IsUnique ? 0 : 1, keyColumns);
    }

    // Sort by NON_UNIQUE (cell 3), TYPE (cell 6), INDEX_NAME (cell 5),
    // SEQ_IN_INDEX (cell 7) — the ODBC-documented order; every cell is non-NULL
    // on index rows.
    private static int CompareSpStatisticsRows(SqlValue[] a, SqlValue[] b, Collation collation)
    {
        var cmp = a[3].AsInt16.CompareTo(b[3].AsInt16);
        if (cmp != 0)
            return cmp;
        cmp = a[6].AsInt16.CompareTo(b[6].AsInt16);
        if (cmp != 0)
            return cmp;
        cmp = collation.Compare(a[5].AsString, b[5].AsString);
        return cmp != 0 ? cmp : a[7].AsInt16.CompareTo(b[7].AsInt16);
    }

    private static (string? Name, string? Owner, string? Qualifier, string? IndexName, bool UniqueOnly) ParseSpStatisticsArgs(
        List<ProcArgument> arguments, string procedureName)
    {
        // @index_name defaults to '%', so an omitted or DEFAULT argument lists
        // every index and only an explicit NULL leaves the summary row alone
        // (probed 2026-09-25 against SQL Server 2025).
        string? name = null, owner = null, qualifier = null, indexName = "%";
        var uniqueOnly = false;
        var positional = 0;
        foreach (var arg in arguments)
        {
            if (arg.Name is null)
            {
                switch (positional++)
                {
                    case 0: name = CatalogStringArg(arg); break;
                    case 1: owner = CatalogStringArg(arg); break;
                    case 2: qualifier = CatalogStringArg(arg); break;
                    case 3: indexName = arg.IsDefault ? "%" : CatalogStringArg(arg); break;
                    case 4: uniqueOnly = CatalogIsUnique(arg); break;
                    case 5: break; // @accuracy — no live statistics to tune
                    case 6: break; // @ODBCVer — result shape is version-invariant
                    default: throw CatalogBindingError(SimulatedSqlException.TooManyArgumentsToFunction(procedureName));
                }

                continue;
            }

            switch (arg.Name)
            {
                case var n when BuiltInToken.Equals(n, "table_name"): name = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "table_owner"): owner = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "table_qualifier"): qualifier = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "index_name"): indexName = arg.IsDefault ? "%" : CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "is_unique"): uniqueOnly = CatalogIsUnique(arg); break;
                case var n when BuiltInToken.Equals(n, "accuracy"): break;
                case var n when BuiltInToken.Equals(n, "ODBCVer"): break;
                default: throw CatalogBindingError(SimulatedSqlException.NotAParameterForProcedure(arg.Name, procedureName));
            }
        }

        return (name, owner, qualifier, indexName, uniqueOnly);
    }

    // @is_unique = 'Y' restricts to unique indexes; anything else (default 'N')
    // returns all indexes.
    private static bool CatalogIsUnique(ProcArgument arg)
    {
        var value = CatalogStringArg(arg)?.Trim();
        return value is { Length: > 0 } && (value[0] == 'Y' || value[0] == 'y');
    }

    /// <summary>
    /// Handles <c>EXEC sp_stored_procedures [@sp_name] [, @sp_owner]
    /// [, @sp_qualifier] [, @fUsePattern]</c> — the proc ODBC's
    /// <c>SQLProcedures</c> / JDBC's <c>getProcedures</c> call. One row per
    /// user stored procedure in the current database; <c>PROCEDURE_NAME</c>
    /// carries the trailing <c>;1</c> group number, the three param/result
    /// counts report <c>-1</c> (real doesn't compute them), and
    /// <c>PROCEDURE_TYPE</c> is 2 (SQL_PT_PROCEDURE). <c>@sp_name</c> /
    /// <c>@sp_owner</c> are LIKE patterns unless <c>@fUsePattern</c> is 0.
    /// Beside the database's own routines it lists the <c>sys</c> procedures
    /// and functions the simulator models — the <c>sys.system_objects</c>
    /// rows of a SQL procedure (<c>;1</c>) or a SQL function (<c>;0</c>), an
    /// extended procedure never — under the database's name, as real does
    /// (captured 2026-10-17 against SQL Server 2025, whose listing holds some
    /// sixteen hundred), ordered by owner and name under the database's
    /// collation.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpStoredProcedures(BatchContext batch)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (spName, spOwner, spQualifier, usePattern) = ParseSpStoredProceduresArgs(arguments);
        var database = batch.CurrentDatabase;
        var qualifier = SqlValue.FromSystemName(database.Name);
        // Under @fUsePattern = 0 a name and an owner match exactly, under the
        // database's collation, and one of exactly % stands for none.
        var namePattern = usePattern ? CompileCatalogPattern(database.Collation, spName) : null;
        var ownerPattern = usePattern ? CompileCatalogPattern(database.Collation, spOwner) : null;
        var ownSchema = spOwner is null ? SchemaOfUnownedName(batch, spName, HoldsRoutine) : null;
        var exactName = spName == "%" ? null : spName;
        var exactOwner = spOwner == "%" ? null : spOwner;
        bool NameMatches(string candidate) => usePattern ? Matches(namePattern, candidate) : exactName is null || database.Collation.Equals(exactName, candidate);
        bool OwnerMatches(string candidate) =>
            ownSchema is not null ? database.Collation.Equals(ownSchema.Name, candidate)
            : usePattern ? Matches(ownerPattern, candidate) : exactOwner is null || database.Collation.Equals(exactOwner, candidate);
        var exactFound = false;
        var negativeOne = SqlValue.FromInt32(-1);
        var nullRemarks = SqlValue.Null(CatalogVarchar254);
        var procedureType = SqlValue.FromInt16(2);

        // A user routine lists when the session can see it, a system one
        // always — but under a name only when the name begins as a system
        // routine's does, sp_, xp_ or fn_ as a LIKE pattern reads them — and
        // the lookup by exact name searches the default schema and dbo alone
        // (probed 2026-10-17 against SQL Server 2025).
        var visible = PermissionEnforcement.ObjectVisibility(batch, database);
        var listsSystem = exactName is null || Array.Exists(SystemRoutinePrefixes, prefix => prefix.IsMatch(exactName, trailingSpaceSlack: false));
        var defaultSchema = batch.DefaultSchemaName;
        var rows = new List<SqlValue[]>();
        var userRows = 0;
        if (spQualifier is null || database.Collation.Equals(spQualifier, database.Name))
        {
            foreach (var (_, schema) in database.Schemas)
            {
                if (exactName is not null && (database.Collation.Equals(schema.Name, defaultSchema) || database.Collation.Equals(schema.Name, "dbo")))
                {
                    foreach (var (_, procedure) in schema.Procedures)
                        exactFound |= database.Collation.Equals(exactName, procedure.Name);
                    foreach (var (_, function) in schema.Functions)
                        exactFound |= database.Collation.Equals(exactName, function.Name);
                }
                if (!OwnerMatches(schema.Name))
                    continue;
                var owner = SqlValue.FromSystemName(schema.Name);
                foreach (var (_, procedure) in schema.Procedures)
                {
                    if (!NameMatches(procedure.Name) || visible?.Invoke(procedure) == false)
                        continue;
                    rows.Add([
                        qualifier, owner,
                        SqlValue.FromString(CatalogNVarchar134, procedure.Name + ";1"),
                        negativeOne, negativeOne, negativeOne, nullRemarks, procedureType,
                    ]);
                    // A procedure group lists each numbered member under its own number.
                    foreach (var groupNumber in procedure.Numbered?.Keys ?? Enumerable.Empty<short>())
                    {
                        rows.Add([
                            qualifier, owner,
                            SqlValue.FromString(CatalogNVarchar134, $"{procedure.Name};{groupNumber}"),
                            negativeOne, negativeOne, negativeOne, nullRemarks, procedureType,
                        ]);
                    }
                }
                // Functions list too, numbered ;0 but typed as procedures
                // (probed 2026-09-26 against SQL Server 2025).
                foreach (var (_, function) in schema.Functions)
                {
                    if (!NameMatches(function.Name) || visible?.Invoke(function) == false)
                        continue;
                    rows.Add([
                        qualifier, owner,
                        SqlValue.FromString(CatalogNVarchar134, function.Name + ";0"),
                        negativeOne, negativeOne, negativeOne, nullRemarks, procedureType,
                    ]);
                }
            }

            userRows = rows.Count;
            if (listsSystem && OwnerMatches("sys"))
            {
                var sys = SqlValue.FromSystemName("sys");
                foreach (var system in BuiltInResources.SystemObjects.Value)
                {
                    var number = system.Type switch
                    {
                        "FN" or "IF" or "TF" => ";0",
                        "P " => ";1",
                        _ => null,
                    };
                    if (number is null || system.SchemaId != Database.SysSchemaId)
                        continue;
                    if (!NameMatches(system.Name))
                        continue;
                    rows.Add([
                        qualifier, sys,
                        SqlValue.FromString(CatalogNVarchar134, system.Name + number),
                        negativeOne, negativeOne, negativeOne, nullRemarks, procedureType,
                    ]);
                }
            }
        }

        rows.Sort((a, b) => database.Collation.Compare(a[1].AsString, b[1].AsString) is var owner and not 0 ? owner : database.Collation.Compare(a[2].AsString, b[2].AsString));
        // A name without an owner picks one routine only when the lookup found
        // it; with an owner, when the owner holds it.
        var oneObject = usePattern && NamesOneObject(spName, exactOwner is null ? exactFound : userRows > 0);
        if (CatalogQualifierRefusal(batch, "sp_stored_procedures", spQualifier, "III", 27) is { } refused)
        {
            foreach (var outcome in refused)
                yield return outcome;
            yield break;
        }
        foreach (var step in ProcedureSteps(batch, SpStoredProceduresSteps(spName, spOwner, spQualifier, usePattern, exactFound, oneObject, listsSystem)))
            yield return step;
        // Real orders by owner and name, or by qualifier, owner and name for
        // one routine a name picked and whenever it matches exactly (captured
        // 2026-10-17 against SQL Server 2025).
        yield return new SimulatedSqlResultSet(SpStoredProceduresSchema, SpStoredProceduresColumnNames, rows)
        {
            OrderColumns = oneObject || !usePattern ? [1, 2, 3] : [2, 3],
            ColumnWireFlags = Parser.Selection.DerivedColumns(SpStoredProceduresColumnNames.Length),
        };
    }

    /// <summary>
    /// The name prefixes that bring <c>sp_stored_procedures</c>' listing the
    /// system routines, matched as LIKE patterns against the name argument
    /// under the baseline collation, so <c>sp%</c> and <c>SP_HELP</c> qualify
    /// and <c>sp</c> doesn't.
    /// </summary>
    private static readonly LikeMatcher[] SystemRoutinePrefixes = [CompileCatalogPattern(Collation.Baseline, "fn_%")!, CompileCatalogPattern(Collation.Baseline, "sp_%")!, CompileCatalogPattern(Collation.Baseline, "xp_%")!];

    private static (string? Name, string? Owner, string? Qualifier, bool UsePattern) ParseSpStoredProceduresArgs(
        List<ProcArgument> arguments)
    {
        string? name = null, owner = null, qualifier = null;
        var usePattern = true;
        var positional = 0;
        foreach (var arg in arguments)
        {
            if (arg.Name is null)
            {
                switch (positional++)
                {
                    case 0: name = CatalogStringArg(arg); break;
                    case 1: owner = CatalogStringArg(arg); break;
                    case 2: qualifier = CatalogStringArg(arg); break;
                    case 3: usePattern = CatalogUsePatternArg(arg); break;
                    default: throw CatalogBindingError(SimulatedSqlException.TooManyArgumentsToFunction("sp_stored_procedures"));
                }

                continue;
            }

            switch (arg.Name)
            {
                case var n when BuiltInToken.Equals(n, "sp_name"): name = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "sp_owner"): owner = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "sp_qualifier"): qualifier = CatalogStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "fUsePattern"): usePattern = CatalogUsePatternArg(arg); break;
                default: throw CatalogBindingError(SimulatedSqlException.NotAParameterForProcedure(arg.Name, "sp_stored_procedures"));
            }
        }

        return (name, owner, qualifier, usePattern);
    }

    // A catalog procedure's @fUsePattern: omitted / NULL is the declared default 1.
    private static bool CatalogUsePatternArg(ProcArgument arg) =>
        arg.IsDefault || arg.Value.IsNull || ScalarArguments.CoerceProcedureParameter(arg.Value, SqlType.Bit) != 0;

    private static string? CatalogStringArg(ProcArgument arg) =>
        arg.IsDefault || arg.Value.IsNull ? null : arg.Value.CoerceTo(SqlType.NVarchar).AsString;

    private static int CatalogOdbcVer(ProcArgument arg) =>
        arg.IsDefault || arg.Value.IsNull ? 2 : ScalarArguments.CoerceProcedureParameter(arg.Value, SqlType.Int32);

    // A bit-declared system-proc flag (sp_spaceused's @oneresultset /
    // @include_total_xtp_storage): omitted / NULL is the declared default 0.
    private static bool CatalogFlagArg(ProcArgument arg) =>
        !arg.IsDefault && !arg.Value.IsNull && ScalarArguments.CoerceProcedureParameter(arg.Value, SqlType.Bit) != 0;

    /// <summary>
    /// Whether <c>@table_type</c> names <paramref name="type"/>: its first 100
    /// characters hold the name between single quotes, whatever stands around
    /// it, as JDBC's driver has it, whose list comes with every quote doubled.
    /// NULL names every type and an empty list none (probed 2027-01-01 against
    /// SQL Server 2025).
    /// </summary>
    private static bool NamesTableType(string? tableType, string type, Collation collation) =>
        tableType is null || collation.IndexOf(tableType.Length > 100 ? tableType[..100] : tableType, $"'{type}'", 0, out _) >= 0;

    // A null pattern matches everything; otherwise a T-SQL LIKE pattern
    // compiled under the collation of the database whose names it is held
    // against. The arguments are nvarchar sysname on real, so the match takes
    // no trailing-space slack.
    private static LikeMatcher? CompileCatalogPattern(Collation names, string? pattern) =>
        pattern is null ? null : LikeMatcher.Compile(pattern, escapeChar: null, names, forPatIndex: false);

    /// <summary>
    /// The schema a catalog procedure means by a name it is given without an
    /// owner: the session's default schema or dbo, where that holds an object
    /// of the kind, and null where neither does or the name holds a <c>%</c>
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    private static Schema? SchemaOfUnownedName(BatchContext batch, string? name, Func<Schema, string, bool> holds)
    {
        if (name is null || name.Contains('%', StringComparison.Ordinal))
            return null;
        var leaf = ObjectId.TryParseObjectName(name, out var parsed) && parsed.Count == 1 ? parsed.Leaf : name;
        foreach (var schemaName in (ReadOnlySpan<string>)[batch.DefaultSchemaName, Database.DefaultSchemaName])
        {
            if (batch.CurrentDatabase.Schemas.TryGetValue(schemaName, out var schema) && holds(schema, leaf))
                return schema;
        }
        return null;
    }

    private static bool HoldsTableOrView(Schema schema, string name) => schema.HeapTables.ContainsKey(name) || schema.Views.ContainsKey(name);

    private static bool HoldsRoutine(Schema schema, string name) => schema.Procedures.ContainsKey(name) || schema.Functions.ContainsKey(name);

    private static bool Matches(LikeMatcher? pattern, string value) =>
        pattern is null || pattern.IsMatch(value, trailingSpaceSlack: false);
}
