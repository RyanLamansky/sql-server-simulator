using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    private static readonly VarcharSqlType DatatypeInfoVarchar32 =
        VarcharSqlType.Get(32, Collation.Baseline, Coercibility.Implicit);

    private static readonly NVarcharSqlType DatatypeInfoNVarchar128 =
        NVarcharSqlType.Get(128, Collation.Baseline, Coercibility.Implicit);

    /// <summary>
    /// Column schema for <c>sp_datatype_info_100</c> — the 20-column ODBC
    /// <c>SQLGetTypeInfo</c> result set (probe-confirmed shape against SQL
    /// Server 2025 via <c>sp_describe_first_result_set</c>). Columns are
    /// left all-nullable (<c>ColumnNullability</c> unset) like the other
    /// fixed-set system procs. The two <c>int</c> columns are <c>PRECISION</c>
    /// (index 2) and <c>NUM_PREC_RADIX</c> (index 17); every other numeric
    /// column is <c>smallint</c>.
    /// </summary>
    private static readonly SqlType[] DatatypeInfoSchema =
    [
        DatatypeInfoNVarchar128, // TYPE_NAME
        SqlType.SmallInt,        // DATA_TYPE
        SqlType.Int32,           // PRECISION
        DatatypeInfoVarchar32,   // LITERAL_PREFIX
        DatatypeInfoVarchar32,   // LITERAL_SUFFIX
        DatatypeInfoVarchar32,   // CREATE_PARAMS
        SqlType.SmallInt,        // NULLABLE
        SqlType.SmallInt,        // CASE_SENSITIVE
        SqlType.SmallInt,        // SEARCHABLE
        SqlType.SmallInt,        // UNSIGNED_ATTRIBUTE
        SqlType.SmallInt,        // MONEY
        SqlType.SmallInt,        // AUTO_INCREMENT
        DatatypeInfoNVarchar128, // LOCAL_TYPE_NAME
        SqlType.SmallInt,        // MINIMUM_SCALE
        SqlType.SmallInt,        // MAXIMUM_SCALE
        SqlType.SmallInt,        // SQL_DATA_TYPE
        SqlType.SmallInt,        // SQL_DATETIME_SUB
        SqlType.Int32,           // NUM_PREC_RADIX
        SqlType.SmallInt,        // INTERVAL_PRECISION
        SqlType.SmallInt,        // USERTYPE
    ];

    private static readonly string[] DatatypeInfoColumnNames =
    [
        "TYPE_NAME", "DATA_TYPE", "PRECISION", "LITERAL_PREFIX", "LITERAL_SUFFIX",
        "CREATE_PARAMS", "NULLABLE", "CASE_SENSITIVE", "SEARCHABLE", "UNSIGNED_ATTRIBUTE",
        "MONEY", "AUTO_INCREMENT", "LOCAL_TYPE_NAME", "MINIMUM_SCALE", "MAXIMUM_SCALE",
        "SQL_DATA_TYPE", "SQL_DATETIME_SUB", "NUM_PREC_RADIX", "INTERVAL_PRECISION", "USERTYPE",
    ];

    /// <summary>
    /// The datatype-info row tables, held apart from the type's other statics:
    /// their thousands of boxed cells were a large share of the work every
    /// process paid initializing <see cref="Simulation"/>, and here they build
    /// when a procedure first reads them.
    /// </summary>
    private static class DatatypeInfoTables
    {
        // The authoritative datatype-info rows, one raw 20-element array per type,
        // transcribed verbatim from the probe-captured reference data: JSON null =
        // SQL NULL, a string cell = a non-NULL varchar/nvarchar (an empty string
        // stays a non-NULL empty string), a numeric cell = smallint or int per the
        // schema. Two version-tagged sets: ODBC 2.x (concise temporal codes,
        // decimal float/real precision) and ODBC 3.x (verbatim 91/93 temporal codes,
        // binary float/real precision). Both are pre-sorted by the proc's ORDER BY
        // (DATA_TYPE, AUTO_INCREMENT, MONEY, USERTYPE).
        internal static readonly object?[][] DatatypeInfoV2Raw =
        [
            ["datetimeoffset", -155, 34, "'", "'", "scale", 1, 0, 3, null, 0, null, "datetimeoffset", 0, 7, -155, 0, null, null, 0],
            ["time", -154, 16, "'", "'", "scale", 1, 0, 3, null, 0, null, "time", 0, 7, -154, 0, null, null, 0],
            ["xml", -152, 0, "N'", "'", null, 1, 1, 0, null, 0, null, "xml", null, null, -152, null, null, null, 0],
            ["sql_variant", -150, 8000, null, null, null, 1, 0, 2, null, 0, null, "sql_variant", 0, 0, -150, null, 10, null, 0],
            ["uniqueidentifier", -11, 36, "'", "'", null, 1, 0, 2, null, 0, null, "uniqueidentifier", null, null, -11, null, null, null, 0],
            ["ntext", -10, 1073741823, "N'", "'", null, 1, 0, 1, null, 0, null, "ntext", null, null, -10, null, null, null, 0],
            ["nvarchar", -9, 4000, "N'", "'", "max length", 1, 0, 3, null, 0, null, "nvarchar", null, null, -9, null, null, null, 0],
            ["sysname", -9, 128, "N'", "'", null, 0, 0, 3, null, 0, null, "sysname", null, null, -9, null, null, null, 18],
            ["nchar", -8, 4000, "N'", "'", "length", 1, 0, 3, null, 0, null, "nchar", null, null, -8, null, null, null, 0],
            ["bit", -7, 1, null, null, null, 1, 0, 2, null, 0, null, "bit", 0, 0, -7, null, null, null, 16],
            ["tinyint", -6, 3, null, null, null, 1, 0, 2, 1, 0, 0, "tinyint", 0, 0, -6, null, 10, null, 5],
            ["tinyint identity", -6, 3, null, null, null, 0, 0, 2, 1, 0, 1, "tinyint identity", 0, 0, -6, null, 10, null, 5],
            ["bigint", -5, 19, null, null, null, 1, 0, 2, 0, 0, 0, "bigint", 0, 0, -5, null, 10, null, 0],
            ["bigint identity", -5, 19, null, null, null, 0, 0, 2, 0, 0, 1, "bigint identity", 0, 0, -5, null, 10, null, 0],
            ["image", -4, 2147483647, "0x", null, null, 1, 0, 0, null, 0, null, "image", null, null, -4, null, null, null, 20],
            ["varbinary", -3, 8000, "0x", null, "max length", 1, 0, 2, null, 0, null, "varbinary", null, null, -3, null, null, null, 4],
            ["binary", -2, 8000, "0x", null, "length", 1, 0, 2, null, 0, null, "binary", null, null, -2, null, null, null, 3],
            ["timestamp", -2, 8, "0x", null, null, 0, 0, 2, null, 0, null, "timestamp", null, null, -2, null, null, null, 80],
            ["text", -1, 2147483647, "'", "'", null, 1, 0, 1, null, 0, null, "text", null, null, -1, null, null, null, 19],
            ["char", 1, 8000, "'", "'", "length", 1, 0, 3, null, 0, null, "char", null, null, 1, null, null, null, 1],
            ["numeric", 2, 38, null, null, "precision,scale", 1, 0, 2, 0, 0, 0, "numeric", 0, 38, 2, null, 10, null, 10],
            ["numeric() identity", 2, 38, null, null, "precision", 0, 0, 2, 0, 0, 1, "numeric() identity", 0, 0, 2, null, 10, null, 10],
            ["decimal", 3, 38, null, null, "precision,scale", 1, 0, 2, 0, 0, 0, "decimal", 0, 38, 3, null, 10, null, 24],
            ["money", 3, 19, "$", null, null, 1, 0, 2, 0, 1, 0, "money", 4, 4, 3, null, 10, null, 11],
            ["smallmoney", 3, 10, "$", null, null, 1, 0, 2, 0, 1, 0, "smallmoney", 4, 4, 3, null, 10, null, 21],
            ["decimal() identity", 3, 38, null, null, "precision", 0, 0, 2, 0, 0, 1, "decimal() identity", 0, 0, 3, null, 10, null, 24],
            ["int", 4, 10, null, null, null, 1, 0, 2, 0, 0, 0, "int", 0, 0, 4, null, 10, null, 7],
            ["int identity", 4, 10, null, null, null, 0, 0, 2, 0, 0, 1, "int identity", 0, 0, 4, null, 10, null, 7],
            ["smallint", 5, 5, null, null, null, 1, 0, 2, 0, 0, 0, "smallint", 0, 0, 5, null, 10, null, 6],
            ["smallint identity", 5, 5, null, null, null, 0, 0, 2, 0, 0, 1, "smallint identity", 0, 0, 5, null, 10, null, 6],
            ["float", 6, 15, null, null, null, 1, 0, 2, 0, 0, 0, "float", null, null, 6, null, 10, null, 8],
            ["real", 7, 7, null, null, null, 1, 0, 2, 0, 0, 0, "real", null, null, 7, null, 10, null, 23],
            ["date", 9, 10, "'", "'", null, 1, 0, 3, null, 0, null, "date", null, 0, 9, 1, null, null, 0],
            ["datetime2", 11, 27, "'", "'", "scale", 1, 0, 3, null, 0, null, "datetime2", 0, 7, 9, 3, null, null, 0],
            ["datetime", 11, 23, "'", "'", null, 1, 0, 3, null, 0, null, "datetime", 3, 3, 9, 3, null, null, 12],
            ["smalldatetime", 11, 16, "'", "'", null, 1, 0, 3, null, 0, null, "smalldatetime", 0, 0, 9, 3, null, null, 22],
            ["varchar", 12, 8000, "'", "'", "max length", 1, 0, 3, null, 0, null, "varchar", null, null, 12, null, null, null, 2],
        ];

        internal static readonly object?[][] DatatypeInfoV3Raw =
        [
            ["datetimeoffset", -155, 34, "'", "'", "scale", 1, 0, 3, null, 0, null, "datetimeoffset", 0, 7, -155, 0, null, null, 0],
            ["time", -154, 16, "'", "'", "scale", 1, 0, 3, null, 0, null, "time", 0, 7, -154, 0, null, null, 0],
            ["xml", -152, 0, "N'", "'", null, 1, 1, 0, null, 0, null, "xml", null, null, -152, null, null, null, 0],
            ["sql_variant", -150, 8000, null, null, null, 1, 0, 2, null, 0, null, "sql_variant", 0, 0, -150, null, 10, null, 0],
            ["uniqueidentifier", -11, 36, "'", "'", null, 1, 0, 2, null, 0, null, "uniqueidentifier", null, null, -11, null, null, null, 0],
            ["ntext", -10, 1073741823, "N'", "'", null, 1, 0, 1, null, 0, null, "ntext", null, null, -10, null, null, null, 0],
            ["nvarchar", -9, 4000, "N'", "'", "max length", 1, 0, 3, null, 0, null, "nvarchar", null, null, -9, null, null, null, 0],
            ["sysname", -9, 128, "N'", "'", null, 0, 0, 3, null, 0, null, "sysname", null, null, -9, null, null, null, 18],
            ["nchar", -8, 4000, "N'", "'", "length", 1, 0, 3, null, 0, null, "nchar", null, null, -8, null, null, null, 0],
            ["bit", -7, 1, null, null, null, 1, 0, 2, null, 0, null, "bit", 0, 0, -7, null, null, null, 16],
            ["tinyint", -6, 3, null, null, null, 1, 0, 2, 1, 0, 0, "tinyint", 0, 0, -6, null, 10, null, 5],
            ["tinyint identity", -6, 3, null, null, null, 0, 0, 2, 1, 0, 1, "tinyint identity", 0, 0, -6, null, 10, null, 5],
            ["bigint", -5, 19, null, null, null, 1, 0, 2, 0, 0, 0, "bigint", 0, 0, -5, null, 10, null, 0],
            ["bigint identity", -5, 19, null, null, null, 0, 0, 2, 0, 0, 1, "bigint identity", 0, 0, -5, null, 10, null, 0],
            ["image", -4, 2147483647, "0x", null, null, 1, 0, 0, null, 0, null, "image", null, null, -4, null, null, null, 20],
            ["varbinary", -3, 8000, "0x", null, "max length", 1, 0, 2, null, 0, null, "varbinary", null, null, -3, null, null, null, 4],
            ["binary", -2, 8000, "0x", null, "length", 1, 0, 2, null, 0, null, "binary", null, null, -2, null, null, null, 3],
            ["timestamp", -2, 8, "0x", null, null, 0, 0, 2, null, 0, null, "timestamp", null, null, -2, null, null, null, 80],
            ["text", -1, 2147483647, "'", "'", null, 1, 0, 1, null, 0, null, "text", null, null, -1, null, null, null, 19],
            ["char", 1, 8000, "'", "'", "length", 1, 0, 3, null, 0, null, "char", null, null, 1, null, null, null, 1],
            ["numeric", 2, 38, null, null, "precision,scale", 1, 0, 2, 0, 0, 0, "numeric", 0, 38, 2, null, 10, null, 10],
            ["numeric() identity", 2, 38, null, null, "precision", 0, 0, 2, 0, 0, 1, "numeric() identity", 0, 0, 2, null, 10, null, 10],
            ["decimal", 3, 38, null, null, "precision,scale", 1, 0, 2, 0, 0, 0, "decimal", 0, 38, 3, null, 10, null, 24],
            ["money", 3, 19, "$", null, null, 1, 0, 2, 0, 1, 0, "money", 4, 4, 3, null, 10, null, 11],
            ["smallmoney", 3, 10, "$", null, null, 1, 0, 2, 0, 1, 0, "smallmoney", 4, 4, 3, null, 10, null, 21],
            ["decimal() identity", 3, 38, null, null, "precision", 0, 0, 2, 0, 0, 1, "decimal() identity", 0, 0, 3, null, 10, null, 24],
            ["int", 4, 10, null, null, null, 1, 0, 2, 0, 0, 0, "int", 0, 0, 4, null, 10, null, 7],
            ["int identity", 4, 10, null, null, null, 0, 0, 2, 0, 0, 1, "int identity", 0, 0, 4, null, 10, null, 7],
            ["smallint", 5, 5, null, null, null, 1, 0, 2, 0, 0, 0, "smallint", 0, 0, 5, null, 10, null, 6],
            ["smallint identity", 5, 5, null, null, null, 0, 0, 2, 0, 0, 1, "smallint identity", 0, 0, 5, null, 10, null, 6],
            ["float", 6, 53, null, null, null, 1, 0, 2, 0, 0, 0, "float", null, null, 6, null, 2, null, 8],
            ["real", 7, 24, null, null, null, 1, 0, 2, 0, 0, 0, "real", null, null, 7, null, 2, null, 23],
            ["varchar", 12, 8000, "'", "'", "max length", 1, 0, 3, null, 0, null, "varchar", null, null, 12, null, null, null, 2],
            ["date", 91, 10, "'", "'", null, 1, 0, 3, null, 0, null, "date", null, 0, 9, 1, null, null, 0],
            ["datetime2", 93, 27, "'", "'", "scale", 1, 0, 3, null, 0, null, "datetime2", 0, 7, 9, 3, null, null, 0],
            ["datetime", 93, 23, "'", "'", null, 1, 0, 3, null, 0, null, "datetime", 3, 3, 9, 3, null, null, 12],
            ["smalldatetime", 93, 16, "'", "'", null, 1, 0, 3, null, 0, null, "smalldatetime", 0, 0, 9, 3, null, null, 22],
        ];

        internal static readonly SqlValue[][] DatatypeInfoV2Rows = BuildDatatypeInfoRows(DatatypeInfoV2Raw);

        internal static readonly SqlValue[][] DatatypeInfoV3Rows = BuildDatatypeInfoRows(DatatypeInfoV3Raw);

        // The older sp_datatype_info's rows, captured verbatim from SQL Server
        // 2025 (2026-09-25) in the order it returns them: its backward-compatible
        // columns report date / time / datetime2 / datetimeoffset as nvarchar (-9)
        // and xml as ntext (-10), for drivers that predate those types, and its
        // ORDER BY adds a hidden mapped-type key, so the rows keep this order
        // rather than being re-sorted.
        internal static readonly object?[][] ClassicDatatypeInfoV2Raw =
        [
            ["sql_variant", -150, 8000, null, null, null, 1, 0, 2, null, 0, null, "sql_variant", 0, 0, -150, null, 10, null, 0],
            ["uniqueidentifier", -11, 36, "'", "'", null, 1, 0, 2, null, 0, null, "uniqueidentifier", null, null, -11, null, null, null, 0],
            ["ntext", -10, 1073741823, "N'", "'", null, 1, 0, 1, null, 0, null, "ntext", null, null, -10, null, null, null, 0],
            ["xml", -10, 1073741823, "N'", "'", null, 1, 1, 0, null, 0, null, "xml", null, null, -10, null, null, null, 0],
            ["nvarchar", -9, 4000, "N'", "'", "max length", 1, 0, 3, null, 0, null, "nvarchar", null, null, -9, null, null, null, 0],
            ["sysname", -9, 128, "N'", "'", null, 0, 0, 3, null, 0, null, "sysname", null, null, -9, null, null, null, 18],
            ["date", -9, 10, "'", "'", null, 1, 0, 3, null, 0, null, "date", null, null, -9, null, null, null, 0],
            ["time", -9, 16, "'", "'", null, 1, 0, 3, null, 0, null, "time", null, null, -9, null, null, null, 0],
            ["datetime2", -9, 27, "'", "'", null, 1, 0, 3, null, 0, null, "datetime2", null, null, -9, null, null, null, 0],
            ["datetimeoffset", -9, 34, "'", "'", null, 1, 0, 3, null, 0, null, "datetimeoffset", null, null, -9, null, null, null, 0],
            ["nchar", -8, 4000, "N'", "'", "length", 1, 0, 3, null, 0, null, "nchar", null, null, -8, null, null, null, 0],
            ["bit", -7, 1, null, null, null, 1, 0, 2, null, 0, null, "bit", 0, 0, -7, null, null, null, 16],
            ["tinyint", -6, 3, null, null, null, 1, 0, 2, 1, 0, 0, "tinyint", 0, 0, -6, null, 10, null, 5],
            ["tinyint identity", -6, 3, null, null, null, 0, 0, 2, 1, 0, 1, "tinyint identity", 0, 0, -6, null, 10, null, 5],
            ["bigint", -5, 19, null, null, null, 1, 0, 2, 0, 0, 0, "bigint", 0, 0, -5, null, 10, null, 0],
            ["bigint identity", -5, 19, null, null, null, 0, 0, 2, 0, 0, 1, "bigint identity", 0, 0, -5, null, 10, null, 0],
            ["image", -4, 2147483647, "0x", null, null, 1, 0, 0, null, 0, null, "image", null, null, -4, null, null, null, 20],
            ["varbinary", -3, 8000, "0x", null, "max length", 1, 0, 2, null, 0, null, "varbinary", null, null, -3, null, null, null, 4],
            ["binary", -2, 8000, "0x", null, "length", 1, 0, 2, null, 0, null, "binary", null, null, -2, null, null, null, 3],
            ["timestamp", -2, 8, "0x", null, null, 0, 0, 2, null, 0, null, "timestamp", null, null, -2, null, null, null, 80],
            ["text", -1, 2147483647, "'", "'", null, 1, 0, 1, null, 0, null, "text", null, null, -1, null, null, null, 19],
            ["char", 1, 8000, "'", "'", "length", 1, 0, 3, null, 0, null, "char", null, null, 1, null, null, null, 1],
            ["numeric", 2, 38, null, null, "precision,scale", 1, 0, 2, 0, 0, 0, "numeric", 0, 38, 2, null, 10, null, 10],
            ["numeric() identity", 2, 38, null, null, "precision", 0, 0, 2, 0, 0, 1, "numeric() identity", 0, 0, 2, null, 10, null, 10],
            ["decimal", 3, 38, null, null, "precision,scale", 1, 0, 2, 0, 0, 0, "decimal", 0, 38, 3, null, 10, null, 24],
            ["money", 3, 19, "$", null, null, 1, 0, 2, 0, 1, 0, "money", 4, 4, 3, null, 10, null, 11],
            ["smallmoney", 3, 10, "$", null, null, 1, 0, 2, 0, 1, 0, "smallmoney", 4, 4, 3, null, 10, null, 21],
            ["decimal() identity", 3, 38, null, null, "precision", 0, 0, 2, 0, 0, 1, "decimal() identity", 0, 0, 3, null, 10, null, 24],
            ["int", 4, 10, null, null, null, 1, 0, 2, 0, 0, 0, "int", 0, 0, 4, null, 10, null, 7],
            ["int identity", 4, 10, null, null, null, 0, 0, 2, 0, 0, 1, "int identity", 0, 0, 4, null, 10, null, 7],
            ["smallint", 5, 5, null, null, null, 1, 0, 2, 0, 0, 0, "smallint", 0, 0, 5, null, 10, null, 6],
            ["smallint identity", 5, 5, null, null, null, 0, 0, 2, 0, 0, 1, "smallint identity", 0, 0, 5, null, 10, null, 6],
            ["float", 6, 15, null, null, null, 1, 0, 2, 0, 0, 0, "float", null, null, 6, null, 10, null, 8],
            ["real", 7, 7, null, null, null, 1, 0, 2, 0, 0, 0, "real", null, null, 7, null, 10, null, 23],
            ["datetime", 11, 23, "'", "'", null, 1, 0, 3, null, 0, null, "datetime", 3, 3, 9, 3, null, null, 12],
            ["smalldatetime", 11, 16, "'", "'", null, 1, 0, 3, null, 0, null, "smalldatetime", 0, 0, 9, 3, null, null, 22],
            ["varchar", 12, 8000, "'", "'", "max length", 1, 0, 3, null, 0, null, "varchar", null, null, 12, null, null, null, 2],
        ];

        internal static readonly object?[][] ClassicDatatypeInfoV3Raw =
        [
            ["sql_variant", -150, 8000, null, null, null, 1, 0, 2, null, 0, null, "sql_variant", 0, 0, -150, null, 10, null, 0],
            ["uniqueidentifier", -11, 36, "'", "'", null, 1, 0, 2, null, 0, null, "uniqueidentifier", null, null, -11, null, null, null, 0],
            ["ntext", -10, 1073741823, "N'", "'", null, 1, 0, 1, null, 0, null, "ntext", null, null, -10, null, null, null, 0],
            ["xml", -10, 1073741823, "N'", "'", null, 1, 1, 0, null, 0, null, "xml", null, null, -10, null, null, null, 0],
            ["nvarchar", -9, 4000, "N'", "'", "max length", 1, 0, 3, null, 0, null, "nvarchar", null, null, -9, null, null, null, 0],
            ["sysname", -9, 128, "N'", "'", null, 0, 0, 3, null, 0, null, "sysname", null, null, -9, null, null, null, 18],
            ["date", -9, 10, "'", "'", null, 1, 0, 3, null, 0, null, "date", null, null, -9, null, null, null, 0],
            ["time", -9, 16, "'", "'", null, 1, 0, 3, null, 0, null, "time", null, null, -9, null, null, null, 0],
            ["datetime2", -9, 27, "'", "'", null, 1, 0, 3, null, 0, null, "datetime2", null, null, -9, null, null, null, 0],
            ["datetimeoffset", -9, 34, "'", "'", null, 1, 0, 3, null, 0, null, "datetimeoffset", null, null, -9, null, null, null, 0],
            ["nchar", -8, 4000, "N'", "'", "length", 1, 0, 3, null, 0, null, "nchar", null, null, -8, null, null, null, 0],
            ["bit", -7, 1, null, null, null, 1, 0, 2, null, 0, null, "bit", 0, 0, -7, null, null, null, 16],
            ["tinyint", -6, 3, null, null, null, 1, 0, 2, 1, 0, 0, "tinyint", 0, 0, -6, null, 10, null, 5],
            ["tinyint identity", -6, 3, null, null, null, 0, 0, 2, 1, 0, 1, "tinyint identity", 0, 0, -6, null, 10, null, 5],
            ["bigint", -5, 19, null, null, null, 1, 0, 2, 0, 0, 0, "bigint", 0, 0, -5, null, 10, null, 0],
            ["bigint identity", -5, 19, null, null, null, 0, 0, 2, 0, 0, 1, "bigint identity", 0, 0, -5, null, 10, null, 0],
            ["image", -4, 2147483647, "0x", null, null, 1, 0, 0, null, 0, null, "image", null, null, -4, null, null, null, 20],
            ["varbinary", -3, 8000, "0x", null, "max length", 1, 0, 2, null, 0, null, "varbinary", null, null, -3, null, null, null, 4],
            ["binary", -2, 8000, "0x", null, "length", 1, 0, 2, null, 0, null, "binary", null, null, -2, null, null, null, 3],
            ["timestamp", -2, 8, "0x", null, null, 0, 0, 2, null, 0, null, "timestamp", null, null, -2, null, null, null, 80],
            ["text", -1, 2147483647, "'", "'", null, 1, 0, 1, null, 0, null, "text", null, null, -1, null, null, null, 19],
            ["char", 1, 8000, "'", "'", "length", 1, 0, 3, null, 0, null, "char", null, null, 1, null, null, null, 1],
            ["numeric", 2, 38, null, null, "precision,scale", 1, 0, 2, 0, 0, 0, "numeric", 0, 38, 2, null, 10, null, 10],
            ["numeric() identity", 2, 38, null, null, "precision", 0, 0, 2, 0, 0, 1, "numeric() identity", 0, 0, 2, null, 10, null, 10],
            ["decimal", 3, 38, null, null, "precision,scale", 1, 0, 2, 0, 0, 0, "decimal", 0, 38, 3, null, 10, null, 24],
            ["money", 3, 19, "$", null, null, 1, 0, 2, 0, 1, 0, "money", 4, 4, 3, null, 10, null, 11],
            ["smallmoney", 3, 10, "$", null, null, 1, 0, 2, 0, 1, 0, "smallmoney", 4, 4, 3, null, 10, null, 21],
            ["decimal() identity", 3, 38, null, null, "precision", 0, 0, 2, 0, 0, 1, "decimal() identity", 0, 0, 3, null, 10, null, 24],
            ["int", 4, 10, null, null, null, 1, 0, 2, 0, 0, 0, "int", 0, 0, 4, null, 10, null, 7],
            ["int identity", 4, 10, null, null, null, 0, 0, 2, 0, 0, 1, "int identity", 0, 0, 4, null, 10, null, 7],
            ["smallint", 5, 5, null, null, null, 1, 0, 2, 0, 0, 0, "smallint", 0, 0, 5, null, 10, null, 6],
            ["smallint identity", 5, 5, null, null, null, 0, 0, 2, 0, 0, 1, "smallint identity", 0, 0, 5, null, 10, null, 6],
            ["float", 6, 53, null, null, null, 1, 0, 2, 0, 0, 0, "float", null, null, 6, null, 2, null, 8],
            ["real", 7, 24, null, null, null, 1, 0, 2, 0, 0, 0, "real", null, null, 7, null, 2, null, 23],
            ["varchar", 12, 8000, "'", "'", "max length", 1, 0, 3, null, 0, null, "varchar", null, null, 12, null, null, null, 2],
            ["datetime", 93, 23, "'", "'", null, 1, 0, 3, null, 0, null, "datetime", 3, 3, 9, 3, null, null, 12],
            ["smalldatetime", 93, 16, "'", "'", null, 1, 0, 3, null, 0, null, "smalldatetime", 0, 0, 9, 3, null, null, 22],
        ];

        internal static readonly SqlValue[][] ClassicDatatypeInfoV2Rows = BuildDatatypeInfoRows(ClassicDatatypeInfoV2Raw);

        internal static readonly SqlValue[][] ClassicDatatypeInfoV3Rows = BuildDatatypeInfoRows(ClassicDatatypeInfoV3Raw);

        // sp_datatype_info_90 is the older set with xml as itself (-152),
        // listed first; sp_datatype_info_170 adds json and vector under ODBC 3
        // (probed 2026-10-16 against SQL Server 2025).
        internal static readonly SqlValue[][] DatatypeInfo90V2Rows = Native90Rows(DatatypeInfoV2Raw, ClassicDatatypeInfoV2Rows);

        internal static readonly SqlValue[][] DatatypeInfo90V3Rows = Native90Rows(DatatypeInfoV3Raw, ClassicDatatypeInfoV3Rows);

        internal static readonly SqlValue[][] DatatypeInfo170V3Rows =
        [
            BuildDatatypeInfoRow(["json", -157, 2147483647, "'", "'", null, 1, 1, 0, null, 0, null, "json", null, null, -157, null, null, null, 2]),
            BuildDatatypeInfoRow(["vector", -156, 8000, "'", "'", "dimensions,base_type", 1, 0, 0, null, 0, null, "vector", null, null, -156, null, null, null, 4]),
            .. DatatypeInfoV3Rows,
        ];

        private static SqlValue[][] Native90Rows(object?[][] native, SqlValue[][] classic) =>
            [BuildDatatypeInfoRow(Array.Find(native, static row => (string)row[0]! == "xml")!), .. classic.Where(static row => row[0].AsString != "xml")];
    }

    private static SqlValue[][] BuildDatatypeInfoRows(object?[][] raw)
    {
        var rows = new SqlValue[raw.Length][];
        for (var i = 0; i < raw.Length; i++)
            rows[i] = BuildDatatypeInfoRow(raw[i]);
        return rows;
    }

    private static SqlValue[] BuildDatatypeInfoRow(object?[] raw)
    {
        var row = new SqlValue[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            var type = DatatypeInfoSchema[i];
            row[i] = raw[i] switch
            {
                null => SqlValue.Null(type),
                string text => SqlValue.FromString(type, text),
                int number => type == SqlType.SmallInt ? SqlValue.FromInt16((short)number) : SqlValue.FromInt32(number),
                _ => throw new InvalidOperationException($"Unsupported datatype-info cell {raw[i]}."),
            };
        }

        return row;
    }

    /// <summary>
    /// Handles <c>EXEC sp_datatype_info_100 [@data_type] [, @ODBCVer]</c> — the
    /// proc ODBC's <c>SQLGetTypeInfo</c> calls on connect to learn each type's
    /// precision/scale (also reached via the <c>sys.sp_datatype_info_100</c>
    /// name-form RPC through a synthesized EXEC) — and its other versions: the
    /// older <c>sp_datatype_info</c> pre-2008 drivers call, which reads the
    /// downlevel row set, <c>_90</c>, which reads it with <c>xml</c> as itself,
    /// and <c>_170</c>, which adds <c>json</c> and <c>vector</c> under ODBC 3,
    /// its default. Mirrors the real proc's
    /// semantics: <c>@data_type</c> (positional or named, absent → 0, an
    /// explicit NULL → no rows) selects a single <c>DATA_TYPE</c> when non-zero
    /// or every type when 0;
    /// <c>@ODBCVer</c> (positional or named, absent → 2) collapses to 2 (values
    /// &lt; 3) or 3, choosing the version-tagged row set — the split drives the
    /// temporal <c>DATA_TYPE</c> codes (e.g. <c>datetime2</c> = 11 in v2, 93 in
    /// v3) and float/real precision + radix. Rows are filtered by <c>DATA_TYPE</c>
    /// in range and sorted by (<c>DATA_TYPE</c>, <c>AUTO_INCREMENT</c>,
    /// <c>MONEY</c>, <c>USERTYPE</c>) with NULL <c>AUTO_INCREMENT</c> first.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpDatatypeInfo(BatchContext batch, string procedure, SpColumnsVersion version)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (dataType, odbcVer) = ParseDatatypeInfoArgs(arguments, procedure, version == SpColumnsVersion.V170 ? 3 : 2);
        var classic = version is SpColumnsVersion.Classic or SpColumnsVersion.V90;
        var source = (version, odbcVer >= 3) switch
        {
            (SpColumnsVersion.Classic, true) => DatatypeInfoTables.ClassicDatatypeInfoV3Rows,
            (SpColumnsVersion.Classic, false) => DatatypeInfoTables.ClassicDatatypeInfoV2Rows,
            (SpColumnsVersion.V90, true) => DatatypeInfoTables.DatatypeInfo90V3Rows,
            (SpColumnsVersion.V90, false) => DatatypeInfoTables.DatatypeInfo90V2Rows,
            (SpColumnsVersion.V170, true) => DatatypeInfoTables.DatatypeInfo170V3Rows,
            (_, true) => DatatypeInfoTables.DatatypeInfoV3Rows,
            (_, false) => DatatypeInfoTables.DatatypeInfoV2Rows,
        };
        // CASE_SENSITIVE of a character type is the database's own (probed
        // 2027-01-01 against SQL Server 2025).
        if (batch.CurrentDatabase.Collation.CaseSensitive)
        {
            source = Array.ConvertAll(source, static row =>
            {
                if (row[0].AsString is not ("char" or "nchar" or "ntext" or "nvarchar" or "sysname" or "text" or "varchar"))
                    return row;
                SqlValue[] sensitive = [.. row];
                sensitive[7] = SqlValue.FromInt16(1);
                return sensitive;
            });
        }

        // An explicit NULL @data_type matches no type — the proc's range test
        // compares against NULL (probed 2026-09-25) — where an omitted one is
        // the declared 0, every type.
        List<SqlValue[]> rows = [];
        if (dataType is { } wanted)
        {
            var (low, high) = wanted == 0 ? (-32768, 32767) : (wanted, wanted);
            bool InRange(SqlValue[] row) => row[1].AsInt16 >= low && row[1].AsInt16 <= high;
            var matching = source.Where(InRange);
            var aliases = AliasTypeDatatypeInfoRows(batch.CurrentDatabase, source).Where(InRange);
            if (classic)
            {
                rows = [.. matching];
                foreach (var alias in aliases)
                    rows.Insert(ClassicAliasPosition(rows, alias), alias);
            }
            else
            {
                rows = [.. matching.Concat(aliases)
                    .OrderBy(row => (int)row[1].AsInt16)
                    .ThenBy(DatatypeInfoOrderKey12)
                    .ThenBy(row => (int)row[10].AsInt16)
                    .ThenBy(row => (int)row[19].AsInt16)];
            }
        }

        // Its steps are the same whatever it was given.
        foreach (var step in ProcedureSteps(batch, "SISISS"))
            yield return step;
        yield return new SimulatedSqlResultSet(DatatypeInfoSchema, DatatypeInfoColumnNames, rows)
        {
            ColumnNullability = version switch
            {
                SpColumnsVersion.V170 => DatatypeInfo170Nullability,
                SpColumnsVersion.V100 => DatatypeInfo100Nullability,
                _ => DatatypeInfoClassicNullability,
            },
        };
    }

    // The columns each version sends NOT NULL: SEARCHABLE and MONEY in every
    // one, SQL_DATA_TYPE from _100 on, DATA_TYPE in _170 (probed 2026-10-16
    // against SQL Server 2025).
    private static readonly bool[] DatatypeInfoClassicNullability = [.. Enumerable.Range(0, 20).Select(static i => i is not (8 or 10))];

    private static readonly bool[] DatatypeInfo100Nullability = [.. Enumerable.Range(0, 20).Select(static i => i is not (8 or 10 or 15))];

    private static readonly bool[] DatatypeInfo170Nullability = [.. Enumerable.Range(0, 20).Select(static i => i is not (1 or 8 or 10 or 15))];

    /// <summary>
    /// The current database's alias types, each as its base type's row reads
    /// in <paramref name="source"/> under the alias's own name, with its
    /// declared precision (a string's length, a decimal's precision), its
    /// scale as both scale bounds where the base has any, its nullability, no
    /// <c>CREATE_PARAMS</c> and its <c>user_type_id</c> as <c>USERTYPE</c>
    /// (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static List<SqlValue[]> AliasTypeDatatypeInfoRows(Database database, SqlValue[][] source)
    {
        var rows = new List<SqlValue[]>();
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, alias) in schema.AliasTypes)
            {
                var baseName = alias.SpelledNumeric && alias.UnderlyingType is DecimalSqlType ? "numeric" : SpColumnsTypeName(alias.UnderlyingType);
                if (Array.Find(source, row => row[0].AsString == baseName) is not { } baseRow)
                    continue;
                var (precision, _, scale, _) = SpColumnGeometry(new HeapColumn(alias.Name, alias.UnderlyingType, alias.DeclaredMaxLength, alias.IsNullable));
                var row = (SqlValue[])baseRow.Clone();
                var name = SqlValue.FromString(DatatypeInfoSchema[0], alias.Name);
                row[0] = row[12] = name;
                if (precision is { } declared)
                    row[2] = SqlValue.FromInt32(declared);
                row[5] = SqlValue.Null(DatatypeInfoSchema[5]);
                row[6] = SqlValue.FromInt16(alias.IsNullable ? (short)1 : (short)0);
                if (scale is { } declaredScale && !row[13].IsNull)
                    row[13] = row[14] = SqlValue.FromInt16((short)declaredScale);
                row[19] = SqlValue.FromInt16((short)alias.UserTypeId);
                rows.Add(row);
            }
        }
        return rows;
    }

    /// <summary>
    /// Where the older procedure's order puts an alias type's row: among its
    /// <c>DATA_TYPE</c>'s rows by the newer procedure's keys, ahead of the
    /// date and time types it reads down-level as strings.
    /// </summary>
    private static int ClassicAliasPosition(List<SqlValue[]> rows, SqlValue[] alias)
    {
        static (int, int, int) Key(SqlValue[] row) => (DatatypeInfoOrderKey12(row), row[10].AsInt16, row[19].AsInt16);
        var last = -1;
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row[1].AsInt16 != alias[1].AsInt16 || row[0].AsString is "date" or "time" or "datetime2" or "datetimeoffset")
                continue;
            if (Key(row).CompareTo(Key(alias)) > 0)
                return i;
            last = i;
        }
        return last < 0 ? rows.Count : last + 1;
    }

    // AUTO_INCREMENT (column index 11) sort key: NULL sorts first, matching
    // ORDER BY ascending, so a NULL cell maps to int.MinValue.
    private static int DatatypeInfoOrderKey12(SqlValue[] row) => row[11].IsNull ? int.MinValue : row[11].AsInt16;

    private static (int? DataType, int OdbcVer) ParseDatatypeInfoArgs(List<ProcArgument> arguments, string procedureName, int defaultOdbcVer)
    {
        int? dataType = 0;
        var odbcVer = defaultOdbcVer;
        var positional = 0;
        foreach (var arg in arguments)
        {
            if (arg.Name is null)
            {
                switch (positional++)
                {
                    case 0: dataType = DatatypeInfoDataTypeArg(arg); break;
                    case 1: odbcVer = DatatypeInfoArgValue(arg, 2, SqlType.TinyInt); break;
                    default: throw CatalogBindingError(SimulatedSqlException.TooManyArgumentsToFunction(procedureName));
                }

                continue;
            }

            switch (arg.Name)
            {
                case var n when BuiltInToken.Equals(n, "data_type"): dataType = DatatypeInfoDataTypeArg(arg); break;
                case var n when BuiltInToken.Equals(n, "ODBCVer"): odbcVer = DatatypeInfoArgValue(arg, 2, SqlType.TinyInt); break;
                default: throw CatalogBindingError(SimulatedSqlException.NotAParameterForProcedure(arg.Name, procedureName));
            }
        }

        return (dataType, odbcVer < 3 ? 2 : 3);
    }

    private static int? DatatypeInfoDataTypeArg(ProcArgument arg) =>
        arg.IsDefault ? 0 : arg.Value.IsNull ? null : ScalarArguments.CoerceProcedureParameter(arg.Value, SqlType.Int32);

    private static int DatatypeInfoArgValue(ProcArgument arg, int fallback, SqlType target) =>
        arg.IsDefault || arg.Value.IsNull ? fallback : ScalarArguments.CoerceProcedureParameter(arg.Value, target);
}
