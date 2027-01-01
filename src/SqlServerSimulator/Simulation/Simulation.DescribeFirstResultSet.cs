using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// The describe result's name columns, <c>nvarchar(128)</c> rather than
    /// <c>sysname</c> (captured 2026-10-18 against SQL Server 2025: user type 0
    /// in COLMETADATA for the procedure and the function alike).
    /// </summary>
    private static readonly NVarcharSqlType DescribeName = NVarcharSqlType.Get(128, Collation.Baseline, Coercibility.Implicit);

    internal static readonly SqlType[] DescribeSchema =
    [
        SqlType.Bit, SqlType.Int32, DescribeName, SqlType.Bit, SqlType.Int32, NVarcharSqlType.Get(128, Collation.Baseline, Coercibility.Implicit),
        SqlType.SmallInt, SqlType.TinyInt, SqlType.TinyInt, DescribeName, SqlType.Int32, DescribeName,
        DescribeName, DescribeName, NVarcharSqlType.Get(4000, Collation.Baseline, Coercibility.Implicit), SqlType.Int32, DescribeName, DescribeName,
        DescribeName, SqlType.Bit, SqlType.Bit, SqlType.Bit, DescribeName, DescribeName,
        DescribeName, DescribeName, DescribeName, SqlType.Bit, SqlType.Bit, SqlType.Bit,
        SqlType.Bit, SqlType.Bit, SqlType.SmallInt, SqlType.Bit, SqlType.SmallInt, SqlType.Int32,
        SqlType.Int32, SqlType.Int32, SqlType.TinyInt,
    ];

    internal static readonly string[] DescribeColumnNames =
    [
        "is_hidden", "column_ordinal", "name", "is_nullable", "system_type_id", "system_type_name",
        "max_length", "precision", "scale", "collation_name", "user_type_id", "user_type_database",
        "user_type_schema", "user_type_name", "assembly_qualified_type_name", "xml_collection_id", "xml_collection_database", "xml_collection_schema",
        "xml_collection_name", "is_xml_document", "is_case_sensitive", "is_fixed_length_clr_type", "source_server", "source_database",
        "source_schema", "source_table", "source_column", "is_identity_column", "is_part_of_unique_key", "is_updateable",
        "is_computed_column", "is_sparse_column_set", "ordinal_in_order_by_list", "order_by_is_descending", "order_by_list_length", "tds_type_id",
        "tds_length", "tds_collation_id", "tds_collation_sort_id",
    ];

    /// <summary>
    /// <c>sp_describe_first_result_set @tsql [, @params [, @browse_information_mode]]</c>
    /// — one row per column of the first result set <c>@tsql</c> would return,
    /// found by walking it under <c>SET FMTONLY ON</c>.
    /// A batch that doesn't compile reports its errors followed by Msg 11501,
    /// and one with no result set describes nothing. Column shapes and values
    /// probed 2026-09-24 against SQL Server 2025. Browse mode 1 describes the
    /// query as <c>FOR BROWSE</c> sends it, each column with its base table and
    /// the tables' unselected key columns hidden after them, and mode 2 as a
    /// cursor does, under the table or view it was read of and with a hidden
    /// <c>ROWSTAT</c> (probed 2026-12-30).
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeSpDescribeFirstResultSet(BatchContext batch)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        SqlValue? tsql = null, parameters = null, browseMode = null;
        var positional = 0;
        foreach (var argument in arguments)
        {
            var slot = argument.Name is null
                ? positional++
                : argument.Name.Equals("tsql", StringComparison.OrdinalIgnoreCase) ? 0
                : argument.Name.Equals("params", StringComparison.OrdinalIgnoreCase) ? 1
                : argument.Name.Equals("browse_information_mode", StringComparison.OrdinalIgnoreCase) ? 2
                : throw SimulatedSqlException.InvalidProcedureParameters("sp_describe_first_result_set");
            switch (slot)
            {
                case 0: tsql = argument.Value; break;
                case 1: parameters = argument.Value; break;
                case 2: browseMode = argument.Value; break;
                default: throw SimulatedSqlException.TooManyArgumentsToFunction("sp_describe_first_result_set");
            }
        }
        // A missing statement is Msg 201 state 20, and a NULL or non-Unicode
        // one Msg 214, at line 1 (probed 2026-10-04 against SQL Server 2025);
        // a browse mode outside 0 .. 2 is Msg 11552.
        if (tsql is not { } text)
            throw SimulatedSqlException.ProcedureExpectsParameter("sp_describe_first_result_set", "tsql", state: 20);
        if (text.IsNull || !SqlType.IsNationalStringCategory(text.Type))
            throw SimulatedSqlException.ProcedureExpectsNVarcharMaxParameter("tsql");
        if (browseMode is { IsNull: false } mode && (!SqlType.IsIntegerCategory(mode.Type) || mode.CoerceTo(SqlType.BigInt).AsInt64 is < 0 or > 2))
            throw SimulatedSqlException.BrowseInformationModeNotValid();

        var rows = this.DescribeFirstResult(batch, text.AsString, parameters, browseMode is { IsNull: false } asked ? (int)asked.CoerceTo(SqlType.BigInt).AsInt64 : 0);
        yield return new SimulatedSqlResultSet(DescribeSchema, DescribeColumnNames, rows.ConvertAll(row => RowEncoder.EncodeRow(DescribeSchema, row)));
    }

    /// <summary>
    /// The engine <c>sp_describe_first_result_set</c> and
    /// <c>sys.dm_exec_describe_first_result_set</c> share: one row per column
    /// of the first result set <paramref name="tsql"/> would return, found by
    /// walking it under <c>SET FMTONLY ON</c>, and none when it has no result
    /// set. Every code path counts (<see cref="FirstResultSetPaths"/>): the
    /// first sets of all of them must have one shape, and a path an object's
    /// absence ends counts only where every other ends so too. A batch — or a
    /// parameter declaration list — that doesn't compile raises its errors
    /// followed by Msg 11501.
    /// </summary>
    internal List<SqlValue[]> DescribeFirstResult(BatchContext batch, string tsql, SqlValue? parameters, int browseMode = 0)
    {
        try
        {
            FirstResultSetPaths? paths = null;
            var undeclared = new HashSet<string>(BatchContext.VariableNameComparer);
            while (paths is null)
            {
                try
                {
                    paths = this.WalkDescribedBatch(batch, tsql, parameters, undeclared, browseMode);
                }
                catch (SimulatedSqlException error) when (error.Number == 137 && UndeclaredName(error) is { } name && undeclared.Add(name))
                {
                    // A name no declaration gives is a parameter, which the
                    // walk declares as it meets one, all but a few sites
                    // reading their variables some other way.
                }
            }
            return paths switch
            {
                { Sets.Count: not 0 } => DescribeCommonShape(paths.Sets, batch, browseMode),
                { ReachesEnd: true } => [],
                { Missed: { } missed } => throw missed,
                _ => throw SimulatedSqlException.DescribedBatchNeverEnds(),
            };
        }
        catch (SimulatedSqlException refusal) when (refusal.Number is >= DescribeRefusalFirst and <= DescribeRefusalLast)
        {
            foreach (var entry in refusal.Errors)
                (entry.LineNumber, entry.Procedure) = (1, "sp_describe_first_result_set");
            throw;
        }
        catch (SimulatedSqlException error)
        {
            // An object that isn't there ends a path as it runs, so that
            // every path fails (Msg 11529); anything else is a compile error.
            // The follow-up reports the line of the error it follows, and a
            // name miss, found while running the batch, names the procedure on
            // both (probed 2026-09-28 against SQL Server 2025).
            var missing = error.Number is 208 or 2812;
            var followUp = missing ? SimulatedSqlException.MetadataCouldNotBeDetermined() : SimulatedSqlException.BatchCouldNotBeAnalyzed();
            var last = error.Errors[^1];
            foreach (var entry in missing ? [.. error.Errors] : (List<SimulatedError>)[])
                entry.Procedure = "sp_describe_first_result_set";
            followUp.ResolveDiagnostics(0, last.LineNumber, missing ? "sp_describe_first_result_set" : last.Procedure);
            var whole = SimulatedSqlException.Aggregate([error, followUp]);
            // A CATCH reads the compile error itself, but of a missing object the
            // report that closes it (probed 2027-01-01 against SQL Server 2025).
            whole.CatchReadsFirstEntry = !missing;
            whole.SystemProcedureBindingError = true;
            throw whole;
        }
    }

    /// <summary>
    /// Walks <paramref name="tsql"/> under <c>SET FMTONLY ON</c>, following
    /// its code paths to their first result sets, <paramref name="undeclared"/>
    /// taking each name nothing declares.
    /// </summary>
    private FirstResultSetPaths WalkDescribedBatch(BatchContext batch, string tsql, SqlValue? parameters, HashSet<string> undeclared, int browseMode)
    {
        var connection = batch.Connection;
        var (savedFmtOnly, savedPaths, savedDeduction) = (connection.FmtOnly, connection.DescribedPaths, UndeclaredParameterDeduction.Current);
        // Describing runs nothing, so it opens no IMPLICIT_TRANSACTIONS
        // transaction (probed 2026-09-28 against SQL Server 2025), where a
        // SET FMTONLY ON query does.
        var savedImplicitTransactions = connection.ImplicitTransactions;
        connection.ImplicitTransactions = false;
        connection.FmtOnly = true;
        var (savedNoBrowseTable, savedDescribesCursor) = (connection.NoBrowseTable, connection.DescribesCursor);
        (connection.NoBrowseTable, connection.DescribesCursor) = (browseMode == 1, browseMode == 2);
        var paths = connection.DescribedPaths = new();
        // The deduction settles the pairs an undeclared parameter's
        // placeholder type would clash in.
        var deduction = UndeclaredParameterDeduction.Current = new(undeclared);
        using var ownRows = connection.ReadsRowsItself();
        try
        {
            var declared = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
            Dictionary<string, HeapTable>? tables = null;
            if (parameters is { IsNull: false } parameterText)
            {
                var declarations = ParseSpExecuteSqlParamDefinitions(parameterText.AsString, connection);
                foreach (var parameter in declarations)
                {
                    if (parameter.TableType is null)
                        declared[parameter.Name] = new VariableSlot(parameter.Type, declaredMaxLength: null, SqlValue.Null(parameter.Type), parameter: null);
                }
                tables = EmptyTableValuedParameters(declarations, batch);
            }
            foreach (var name in undeclared)
                declared[name] = new VariableSlot(SqlType.Int32, declaredMaxLength: null, SqlValue.Null(SqlType.Int32), parameter: null);

            foreach (var outcome in this.ExecuteDynamicBatch(batch, tsql, declared, tableVariables: tables, describedParameters: deduction))
            {
                // A refusal to describe ends the question outright, however
                // the batch runs on past errors.
                if (outcome is SimulatedErrorOutcome { Exception: { Number: >= DescribeRefusalFirst and <= DescribeRefusalLast } refusal })
                    throw refusal.CopyOfError();
            }
            return paths;
        }
        finally
        {
            (connection.FmtOnly, connection.DescribedPaths, UndeclaredParameterDeduction.Current) = (savedFmtOnly, savedPaths, savedDeduction);
            connection.ImplicitTransactions = savedImplicitTransactions;
            (connection.NoBrowseTable, connection.DescribesCursor) = (savedNoBrowseTable, savedDescribesCursor);
        }
    }

    // Msg 11509 to 11530, the reasons a batch that compiles isn't described.
    private const int DescribeRefusalFirst = 11509;
    private const int DescribeRefusalLast = 11530;

    private static readonly VarcharSqlType Float16DescribeType = VarcharSqlType.Get(-1, Collation.Get("Latin1_General_100_BIN2_UTF8"), Coercibility.Implicit);

    /// <summary>
    /// The base table browse information names for a column — its database,
    /// schema, table and own name — the name resolved as the batch reads it.
    /// </summary>
    private static (string Database, string Schema, string Table)? DescribedSource(BatchContext batch, BrowseInfo? browse, int index)
    {
        if (browse is null || index >= browse.Columns.Length || browse.Columns[index].Table is not (> 0 and var number))
            return null;
        var parts = browse.Tables[number - 1];
        // A table variable has no name to give (probed 2026-12-30 against SQL
        // Server 2025).
        if (parts[^1].StartsWith('@'))
            return null;
        var database = parts.Length > 2 && parts[^3].Length > 0 ? parts[^3] : batch.CurrentDatabase.Name;
        var schema = parts.Length > 1 && parts[^2].Length > 0 ? parts[^2]
            : batch.TryResolveView(new MultiPartName(parts[^1]), out var view) ? view.Schema.Name
            : batch.TryResolveTable(new MultiPartName(parts[^1]), out var table) && table.OwningDatabase is { } owner && owner.Schemas.EnumerateValues().FirstOrDefault(candidate => candidate.SchemaId == table.SchemaId) is { } own ? own.Name
            : Database.DefaultSchemaName;
        return (database, schema, parts[^1]);
    }

    private static SqlValue[] DescribeColumn(SimulatedQueryResult result, int index, BatchContext batch, int browseMode)
    {
        var databaseName = batch.CurrentDatabase.Name;
        var source = DescribedSource(batch, browseMode == 0 ? null : result.Browse, index);
        var (_, browseStatus, baseName) = browseMode != 0 && result.Browse is { } browse && index < browse.Columns.Length ? browse.Columns[index] : default;
        // An unsized string result describes as the width the wire reports
        // for it (COLMETADATA's 8000 bytes).
        var type = result.Schema[index] switch
        {
            NVarcharSqlType { length: 0 } unsized => NVarcharSqlType.Get(4000, unsized.Collation, unsized.Coercibility),
            VarcharSqlType { length: 0 } unsized => VarcharSqlType.Get(8000, unsized.Collation, unsized.Coercibility),
            // A float16 vector describes as the varchar(max) text real sends
            // every client for it (probed 2026-09-29 against SQL Server 2025).
            VectorSqlType { IsFloat16: true } => Float16DescribeType,
            // Ciphertext, whatever it is of (probed 2026-12-28 against SQL
            // Server 2025).
            EncryptedSqlType encrypted => encrypted.Carrier,
            var declared => declared,
        };
        var numeric = type is DecimalSqlType && result.ColumnReportsNumeric is { } spelled && spelled[index];
        var nullable = result.ColumnNullability is not { } nullability || nullability[index];
        var origin = result.ColumnOrigins?[index];
        var name = result.ColumnNames[index];
        var (maxLength, precision, scale) = BuiltInResources.GetSysColumnMetadata(new HeapColumn(string.Empty, type, maxLength: null, nullable: true));
        // A legacy LOB describes as unbounded where sys.columns reads its
        // 16-byte pointer, and a FOR XML / FOR JSON stream's column leaves its
        // identity, updatable, computed and column-set flags NULL (probed
        // 2026-10-19 against SQL Server 2025).
        if (type is TextSqlType or NTextSqlType or ImageSqlType)
            maxLength = -1;
        var streamed = result.Schema.Length == 1 && name is Selection.ForXmlColumnName or Selection.ForJsonColumnName;
        var collation = type.Category == SqlTypeCategory.String ? type.Collation : null;
        var (tdsType, tdsLength) = DescribeTdsType(type, !nullable, numeric, maxLength);
        var codec = collation is null ? null : Network.TdsCollationCodec.For(collation);
        var nullName = SqlValue.Null(DescribeName);
        var nullBit = SqlValue.Null(SqlType.Bit);
        var nullSmall = SqlValue.Null(SqlType.SmallInt);
        var nullInt = SqlValue.Null(SqlType.Int32);
        var alias = result.ColumnAliasTypes?[index];
        // The system CLR types describe as user types of sys in the current
        // database, naming their assembly (probed 2026-10-05 against SQL
        // Server 2025).
        var systemClrType = type == SqlType.HierarchyId ? "Microsoft.SqlServer.Types.SqlHierarchyId"
            : type is SpatialSqlType spatial ? spatial.ClrTypeName
            : null;
        // So does sysname, with no assembly (probed 2026-10-18).
        var systemUserType = systemClrType is not null || type is SystemNameSqlType;
        return
        [
            SqlValue.FromBoolean((browseStatus & 0x10) != 0),
            SqlValue.FromInt32(index + 1),
            string.IsNullOrEmpty(name) ? nullName : SqlValue.FromNVarchar(DescribeName, name),
            SqlValue.FromBoolean(nullable),
            SqlValue.FromInt32(numeric ? 108 : type.SystemTypeId),
            SqlValue.FromNVarchar(DescribeTypeName(type, numeric)),
            SqlValue.FromInt16(maxLength),
            SqlValue.FromByte(precision),
            SqlValue.FromByte(scale),
            collation is null ? nullName : SqlValue.FromNVarchar(DescribeName, collation.Name),
            alias is not null ? SqlValue.FromInt32(alias.UserTypeId) : type is VectorSqlType || systemUserType ? SqlValue.FromInt32(type.UserTypeId) : nullInt,
            alias is not null ? SqlValue.FromNVarchar(DescribeName, alias.Schema.Database.Name) : systemUserType ? SqlValue.FromNVarchar(DescribeName, databaseName) : nullName,
            alias is not null ? SqlValue.FromNVarchar(DescribeName, alias.Schema.Name) : systemUserType ? SqlValue.FromNVarchar(DescribeName, "sys") : nullName,
            alias is not null ? SqlValue.FromNVarchar(DescribeName, alias.Name) : systemUserType ? SqlValue.FromNVarchar(DescribeName, type is SystemNameSqlType ? "sysname" : type.SqlServerName) : nullName,
            systemClrType is not null
                ? SqlValue.FromNVarchar($"{systemClrType}, Microsoft.SqlServer.Types, Version=11.0.0.0, Culture=neutral, PublicKeyToken=89845dcd8080cc91")
                : SqlValue.Null(NVarcharSqlType.Get(4000, Collation.Baseline, Coercibility.Implicit)),
            nullInt, nullName, nullName, nullName,
            SqlValue.FromBoolean(false),
            SqlValue.FromBoolean(type is XmlSqlType || (collation is not null && (collation.Name.Contains("_CS", StringComparison.OrdinalIgnoreCase) || collation.Name.Contains("_BIN", StringComparison.OrdinalIgnoreCase)))),
            SqlValue.FromBoolean(false),
            nullName,
            source is var (sourceDatabase, _, _) ? SqlValue.FromNVarchar(DescribeName, sourceDatabase) : nullName,
            source is var (_, sourceSchema, _) ? SqlValue.FromNVarchar(DescribeName, sourceSchema) : nullName,
            source is var (_, _, sourceTable) ? SqlValue.FromNVarchar(DescribeName, sourceTable) : nullName,
            source is null ? nullName : SqlValue.FromNVarchar(DescribeName, baseName ?? name),
            streamed ? nullBit : SqlValue.FromBoolean(result.ColumnWireFlags is { } identityFlags
                ? identityFlags[index] == ColumnCharacter.Identity
                : (origin?.Identity ?? origin?.IdentitySource ?? result.ColumnIdentitySources?[index]) is not null),
            browseMode == 0 ? nullBit : SqlValue.FromBoolean((browseStatus & 0x08) != 0),
            // Describing reads a column's COLMETADATA character: updatable,
            // computed, a sparse column set — a grouped query's grouping
            // columns as updatable as any (probed 2026-10-17 against SQL
            // Server 2025).
            streamed ? nullBit : SqlValue.FromBoolean(result.ColumnWireFlags is { } updatableFlags
                ? ColumnCharacter.IsUpdatable(updatableFlags[index])
                : !result.IsGrouped && origin is { Identity: null } && (origin.Computed is null || origin.GraphKind != GraphColumnKind.None) && type != SqlType.RowVersion),
            streamed ? nullBit : SqlValue.FromBoolean(result.ColumnWireFlags is { } computedFlags
                ? ColumnCharacter.IsComputed(computedFlags[index])
                : origin is { Computed: not null, GraphKind: GraphColumnKind.None } || (origin is null && result.ColumnIsComputed is { } computed && computed[index])),
            streamed ? nullBit : SqlValue.FromBoolean(result.ColumnWireFlags is { } setFlags && (setFlags[index] & ColumnCharacter.ColumnSet) != 0),
            nullSmall, SqlValue.Null(SqlType.Bit), nullSmall,
            SqlValue.FromInt32(tdsType),
            SqlValue.FromInt32(tdsLength),
            // tds_collation_id is COLLATIONPROPERTY's form of the word, its
            // width and kana bits the other way round from the wire's but for a
            // UTF-8 collation (probed 2026-10-18 against SQL Server 2025).
            codec is null ? nullInt : SqlValue.FromInt32(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(codec.Bytes)),
            codec is null ? SqlValue.Null(SqlType.TinyInt) : SqlValue.FromByte(codec.SortId),
        ];
    }

    /// <summary>The declaration real writes in <c>system_type_name</c>: <c>varchar(10)</c>, <c>numeric(5,2)</c>, <c>nvarchar(max)</c>.</summary>
    private static string DescribeTypeName(SqlType type, bool numeric) => type switch
    {
        DecimalSqlType d => $"{(numeric ? "numeric" : "decimal")}({d.precision},{d.scale})",
        SystemNameSqlType => "nvarchar(128)",
        _ => type.ToString()!.Replace("(MAX)", "(max)", StringComparison.Ordinal),
    };

    /// <summary>
    /// The TDS type token and length real reports for a column: the
    /// fixed-length token for a NOT NULL fixed-width type and the nullable
    /// variant otherwise (as COLMETADATA carries them), 17 for decimal, 65535
    /// for a MAX type, 8100 for xml and json, a legacy LOB's 2³¹ − 1 (an ntext's one byte
    /// short), and a vector's own 245.
    /// </summary>
    private static (int TypeId, int Length) DescribeTdsType(SqlType type, bool notNull, bool numeric, short maxLength) => type switch
    {
        TinyIntSqlType => (notNull ? 48 : 38, 1),
        SmallIntSqlType => (notNull ? 52 : 38, 2),
        Int32SqlType => (notNull ? 56 : 38, 4),
        BigIntSqlType => (notNull ? 127 : 38, 8),
        BitSqlType => (notNull ? 50 : 104, 1),
        RealSqlType => (notNull ? 59 : 109, 4),
        FloatSqlType => (notNull ? 62 : 109, 8),
        SmallMoneySqlType => (notNull ? 122 : 110, 4),
        MoneySqlType => (notNull ? 60 : 110, 8),
        SmallDateTimeSqlType => (notNull ? 58 : 111, 4),
        DateTimeSqlType => (notNull ? 61 : 111, 8),
        DecimalSqlType => (numeric ? 108 : 106, 17),
        XmlSqlType or JsonSqlType => (type.SystemTypeId, 8100),
        NTextSqlType => (99, 2147483646),
        TextSqlType or ImageSqlType => (type.SystemTypeId, 2147483647),
        // rowversion travels as BIGBINARY and sql_variant at 8009 (probed
        // 2026-10-04 against SQL Server 2025).
        SqlVariantSqlType => (98, 8009),
        _ when type == SqlType.RowVersion => (173, 8),
        // A vector-aware client's own token for the type (probed 2026-09-26
        // against SQL Server 2025).
        VectorSqlType => (245, maxLength),
        _ => (type.SystemTypeId, maxLength < 0 ? 65535 : maxLength),
    };
}
