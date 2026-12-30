using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>The column count <c>sp_describe_first_result_set</c> shares with the DMV, which ends before the TDS columns.</summary>
    private const int DescribedColumnCount = 35;

    private static readonly SqlType[] DescribeDmvSchema = BuildDescribeDmvSchema();

    private static readonly string[] DescribeDmvColumnNames =
    [
        .. Simulation.DescribeColumnNames.AsSpan(0, DescribedColumnCount),
        "error_number", "error_severity", "error_state", "error_message", "error_type", "error_type_desc",
    ];

    private static SqlType[] BuildDescribeDmvSchema()
    {
        SqlType[] schema =
        [
            .. Simulation.DescribeSchema.AsSpan(0, DescribedColumnCount),
            SqlType.Int32, SqlType.Int32, SqlType.Int32, NVarcharSqlType.Get(2048, Collation.Baseline, Coercibility.Implicit),
            SqlType.Int32, NVarcharSqlType.Get(30, Collation.Baseline, Coercibility.Implicit),
        ];
        // The DMV declares system_type_name half as wide as the procedure does.
        schema[5] = NVarcharSqlType.Get(128, Collation.Baseline, Coercibility.Implicit);
        return schema;
    }

    /// <summary>
    /// Built-in system TVF <c>sys.dm_exec_describe_first_result_set(@tsql, @params, @browse_information_mode)</c>
    /// — <c>sp_describe_first_result_set</c>'s rows as a rowset, with the TDS
    /// columns replaced by six <c>error_*</c> columns: a batch that can't be
    /// described answers one row per error (its index in <c>column_ordinal</c>)
    /// rather than raising, and a NULL <c>@tsql</c> answers no rows.
    /// All three arguments are required.
    /// Probed 2026-09-25 against SQL Server 2025.
    /// </summary>
    public static Selection ParseDescribeFirstResultSet(ParserContext context, string functionName)
    {
        var arguments = ParseSystemFunctionArguments(context, functionName, 3);
        return new Selection(DescribeDmvSchema, DescribeDmvColumnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            (batch, outerResolver) => EnumerateDescribeFirstResultSet(arguments[0], arguments[1], arguments[2], batch, outerResolver));
    }

    private static List<byte[]> EnumerateDescribeFirstResultSet(
        Expression tsqlExpr, Expression paramsExpr, Expression browseExpr, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var runtime = new RuntimeContext(outerResolver ?? (n => throw SimulatedSqlException.InvalidColumnName(n)), batch);
        var tsql = tsqlExpr.Run(runtime);
        if (tsql.IsNull)
            return [];
        var parameters = paramsExpr.Run(runtime);
        var browseMode = browseExpr.Run(runtime);
        return DescribedRows(() => batch.Connection.Simulation.DescribeFirstResult(batch, tsql.AsString, parameters, browseMode.IsNull ? 0 : ScalarArguments.CoerceToInt(browseMode)));
    }

    /// <summary>
    /// Built-in system TVF <c>sys.dm_exec_describe_first_result_set_for_object(@object_id, @include_browse_information)</c>
    /// — what a procedure called with no argument would return first, in
    /// <c>sys.dm_exec_describe_first_result_set</c>'s rows: an id that names
    /// no object the caller can see answers Msg 11532, and one naming
    /// anything but a T-SQL procedure or trigger Msg 11531 (probed 2026-12-28
    /// against SQL Server 2025).
    /// </summary>
    public static Selection ParseDescribeFirstResultSetForObject(ParserContext context, string functionName)
    {
        var arguments = ParseSystemFunctionArguments(context, functionName, 2);
        return new Selection(DescribeDmvSchema, DescribeDmvColumnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            (batch, outerResolver) =>
            {
                var id = arguments[0].Run(new RuntimeContext(outerResolver ?? (n => throw SimulatedSqlException.InvalidColumnName(n)), batch));
                var browse = arguments[1].Run(new RuntimeContext(outerResolver ?? (n => throw SimulatedSqlException.InvalidColumnName(n)), batch));
                return DescribedRows(() => DescribeObject(batch, id.IsNull ? 0 : ScalarArguments.CoerceToInt(id), browse.IsNull ? 0 : ScalarArguments.CoerceToInt(browse)));
            });
    }

    private static List<SqlValue[]> DescribeObject(BatchContext batch, int objectId, int browseMode)
    {
        var database = batch.CurrentDatabase;
        if (!PermissionEnforcement.TryMetadataVisibilityPrincipal(batch, database, out var principalId)
            || !ObjectIdIndex.TryFindSchemaObject(batch, database, objectId, out var described, out _)
            || (principalId is { } filter && !PermissionEnforcement.SeesObject(batch, database, filter, described.ObjectId, described.SchemaId)))
        {
            throw SimulatedSqlException.DescribedObjectMissing(objectId);
        }
        return described switch
        {
            Procedure { ClrEntry: null } procedure => batch.Connection.Simulation.DescribeFirstResult(
                batch, $"exec {Simulation.QuoteName(procedure.Schema.Name)}.{Simulation.QuoteName(procedure.Name)}", parameters: null, browseMode),
            Trigger { ClrEntry: null } => throw new NotSupportedException("Describing a trigger's first result set (sys.dm_exec_describe_first_result_set_for_object) isn't supported."),
            _ => throw SimulatedSqlException.DescribedObjectNotProcedure(objectId),
        };
    }

    private static List<byte[]> DescribedRows(Func<List<SqlValue[]>> describe)
    {
        var rows = new List<byte[]>();
        try
        {
            foreach (var described in describe())
            {
                var row = new SqlValue[DescribeDmvSchema.Length];
                described.AsSpan(0, DescribedColumnCount).CopyTo(row);
                for (var i = DescribedColumnCount; i < row.Length; i++)
                    row[i] = SqlValue.Null(DescribeDmvSchema[i]);
                rows.Add(RowEncoder.EncodeRow(DescribeDmvSchema, row));
            }
        }
        catch (SimulatedSqlException error)
        {
            rows.Clear();
            var ordinal = 0;
            foreach (var entry in error.Errors)
            {
                var row = new SqlValue[DescribeDmvSchema.Length];
                for (var i = 0; i < row.Length; i++)
                    row[i] = SqlValue.Null(DescribeDmvSchema[i]);
                var (type, typeDesc) = DescribeErrorType(entry.Number);
                row[1] = SqlValue.FromInt32(ordinal++);
                row[35] = SqlValue.FromInt32(entry.Number);
                row[36] = SqlValue.FromInt32(entry.Class);
                row[37] = SqlValue.FromInt32(entry.State);
                row[38] = SqlValue.FromNVarchar(entry.Message);
                row[39] = SqlValue.FromInt32(type);
                row[40] = SqlValue.FromNVarchar(typeDesc);
                rows.Add(RowEncoder.EncodeRow(DescribeDmvSchema, row));
            }
        }
        return rows;
    }

    /// <summary>
    /// The <c>error_type</c> / <c>error_type_desc</c> pair real files an error
    /// under: the describe-specific refusals name their reason, and every
    /// compile error (Msg 156, 207, 208, 11501 …) is <c>SYNTAX</c>.
    /// </summary>
    private static (int Type, string Description) DescribeErrorType(int number) => number switch
    {
        2812 or 11529 or 11530 => (1, "MISC"),
        11509 or 11511 or 11512 => (3, "CONFLICTING_RESULTS"),
        11513 or 11514 => (4, "DYNAMIC_SQL"),
        11515 => (5, "CLR_PROCEDURE"),
        11519 or 11520 => (7, "EXTENDED_PROCEDURE"),
        11521 => (8, "UNDECLARED_PARAMETER"),
        11525 or 11526 => (10, "TEMPORARY_TABLE"),
        11527 or 11528 => (11, "UNSUPPORTED_STATEMENT"),
        11531 => (12, "OBJECT_TYPE_NOT_SUPPORTED"),
        11532 => (13, "OBJECT_DOES_NOT_EXIST"),
        _ => (2, "SYNTAX"),
    };
}
