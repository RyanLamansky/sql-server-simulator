using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

/// <summary>
/// A table-valued parameter's value as SqlClient would send it: each column of
/// the type its <em>source</em> gives it, whatever the table type's is, for the
/// server to convert. A <see cref="DataTable"/>'s columns have their CLR types'
/// — a string <c>nvarchar</c>, a <see cref="DateTime"/> <c>datetime2</c>, a
/// decimal of the digits the column's rows need — and so do a reader's, whose
/// decimals are <c>numeric(18, 0)</c> where its schema doesn't say; the
/// simulator's own reader and an <c>SqlDataRecord</c> have their exact ones.
/// Every mapping was read off SQL Server 2025 through SqlClient 8.0.0 on
/// 2026-12-30.
/// </summary>
internal static class TableValuedParameterSource
{
    /// <summary>What <paramref name="value"/> sends, or null where it is no table's. The rows are converted as they are read.</summary>
    public static TableValuedParameterData? AsSent(object? value, Database? database)
    {
        var collation = database?.Collation ?? Collation.Baseline;
        return value switch
        {
            TableValuedParameterData sent => sent,
            DataTable table => OfTable(table, collation),
            SimulatedDbDataReader reader => OfOwnReader(reader),
            IDataReader reader => OfReader(reader, collation),
            IEnumerable<IDataRecord> records => OfRecords(records, collation),
            _ => null,
        };
    }

    private static TableValuedParameterData OfTable(DataTable table, Collation collation)
    {
        if (table.Columns.Count == 0)
            throw new ArgumentException("There are not enough fields in the Structured type.  Structured types must have at least one field.");
        var types = new SqlType[table.Columns.Count];
        for (var i = 0; i < types.Length; i++)
        {
            var column = table.Columns[i];
            types[i] = column.DataType == typeof(decimal) || column.DataType == typeof(SqlDecimal) ? DecimalOf(table, i)
                : TypeOf(column.DataType, column.MaxLength, collation) ?? throw Unsupported(column.ColumnName, column.DataType.Name);
        }
        return new("", isNull: false, types, new bool[types.Length], Rows());

        IEnumerable<SqlValue[]> Rows()
        {
            var row = new SqlValue[types.Length];
            foreach (DataRow given in table.Rows)
            {
                for (var i = 0; i < row.Length; i++)
                    row[i] = ValueOf(given[i], types[i]);
                yield return row;
            }
        }
    }

    // As many digits on either side of the point as any of the rows has.
    private static SqlType DecimalOf(DataTable table, int ordinal)
    {
        int integral = 0, scale = 0;
        var largest = 0m;
        foreach (DataRow row in table.Rows)
        {
            switch (row[ordinal])
            {
                case decimal value:
                    scale = Math.Max(scale, value.Scale);
                    largest = Math.Max(largest, Math.Abs(value));
                    // A zero has the one digit where it has no scale.
                    if (value == 0m && value.Scale == 0)
                        integral = Math.Max(integral, 1);
                    break;
                case SqlDecimal { IsNull: false } value:
                    (integral, scale) = (Math.Max(integral, value.Precision - value.Scale), Math.Max(scale, value.Scale));
                    break;
            }
        }
        if (largest >= 1m)
            integral = Math.Max(integral, Decimal38.FromDotNetDecimal(decimal.Truncate(largest)).SignificantDigits());
        return integral + scale <= Decimal38.MaxPrecision ? SqlType.GetDecimal(Math.Max(1, integral + scale), scale)
            : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Precision '{integral + scale}' required to send all values in column '{table.Columns[ordinal].ColumnName}' exceeds the maximum supported precision '38'. The values must all fit in a single precision."));
    }

    // SqlClient takes its own reader's columns, and so its rows, as they are.
    private static TableValuedParameterData OfOwnReader(SimulatedDbDataReader reader)
    {
        var types = reader.ColumnTypes;
        return new("", isNull: false, types, new bool[types.Length], Rows());

        IEnumerable<SqlValue[]> Rows()
        {
            var row = new SqlValue[types.Length];
            while (reader.Read())
            {
                for (var i = 0; i < row.Length; i++)
                    row[i] = reader.ValueAt(i);
                yield return row;
            }
        }
    }

    private static TableValuedParameterData OfReader(IDataReader reader, Collation collation)
    {
        var schema = reader is DbDataReader ? reader.GetSchemaTable() : null;
        var types = new SqlType[reader.FieldCount];
        for (var i = 0; i < types.Length; i++)
        {
            var described = schema?.Rows[i];
            var type = described?[SchemaTableColumn.DataType] as Type ?? reader.GetFieldType(i);
            types[i] = type == typeof(object) ? VarbinarySqlType.MaxForm
                : type == typeof(decimal) || type == typeof(SqlDecimal) ? SqlType.GetDecimal(Told(SchemaTableColumn.NumericPrecision) ?? 18, Told(SchemaTableColumn.NumericScale) ?? 0)
                : TypeOf(type, Told(SchemaTableColumn.ColumnSize) ?? -1, collation) ?? throw Unsupported(reader.GetName(i), type.ToString());

            int? Told(string column) => described?[column] is { } told and not DBNull ? System.Convert.ToInt32(told, CultureInfo.InvariantCulture) : null;
        }
        return new("", isNull: false, types, new bool[types.Length], Rows());

        IEnumerable<SqlValue[]> Rows()
        {
            var row = new SqlValue[types.Length];
            while (reader.Read())
            {
                for (var i = 0; i < row.Length; i++)
                    row[i] = reader.IsDBNull(i) ? SqlValue.Null(types[i]) : ValueOf(ReadAs(i), types[i]);
                yield return row;
            }
        }

        // A value that isn't what its column says fails as the getter does.
        object ReadAs(int i) => types[i] switch
        {
            NVarcharSqlType => reader.GetValue(i) is char[] characters ? characters : reader.GetString(i),
            VarbinarySqlType => (byte[])reader.GetValue(i),
            DateSqlType or DateTime2SqlType => reader.GetDateTime(i),
            TimeSqlType => (TimeSpan)reader.GetValue(i),
            DateTimeOffsetSqlType => (DateTimeOffset)reader.GetValue(i),
            DecimalSqlType { precision: var precision, scale: var scale } => SqlDecimal.ConvertToPrecScale(new SqlDecimal(reader.GetDecimal(i)), precision, scale),
            Int32SqlType => reader.GetInt32(i),
            BigIntSqlType => reader.GetInt64(i),
            SmallIntSqlType => reader.GetInt16(i),
            TinyIntSqlType => reader.GetByte(i),
            BitSqlType => reader.GetBoolean(i),
            FloatSqlType => reader.GetDouble(i),
            RealSqlType => reader.GetFloat(i),
            UniqueIdentifierSqlType => reader.GetGuid(i),
            _ => reader.GetValue(i),
        };
    }

    private static TableValuedParameterData OfRecords(IEnumerable<IDataRecord> records, Collation collation)
    {
        var enumerator = records.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            enumerator.Dispose();
            throw new ArgumentException("There are no records in the SqlDataRecord enumeration. To send a table-valued parameter with no rows, use a null reference for the value instead.");
        }
        var first = enumerator.Current;
        var types = new SqlType[first.FieldCount];
        bool[]? defaulted = null;
        for (var i = 0; i < types.Length; i++)
        {
            types[i] = DescribedBy(first, i, collation, out var leftToServer)
                ?? (first.GetFieldType(i) is var type && type == typeof(object) ? SqlType.SqlVariant
                    : type == typeof(decimal) ? SqlType.GetDecimal(Decimal38.MaxPrecision, 10)
                    : TypeOf(type, -1, collation) ?? throw Unsupported(first.GetName(i), type.ToString()));
            if (leftToServer is { } left)
                (defaulted ??= new bool[types.Length])[i] = left;
        }
        return new("", isNull: false, types, defaulted, Rows());

        IEnumerable<SqlValue[]> Rows()
        {
            using (enumerator)
            {
                var row = new SqlValue[types.Length];
                do
                {
                    var record = enumerator.Current;
                    for (var i = 0; i < row.Length; i++)
                        row[i] = record.IsDBNull(i) ? SqlValue.Null(types[i]) : ValueOf(record.GetValue(i), types[i]);
                    yield return row;
                }
                while (enumerator.MoveNext());
            }
        }
    }

    // What a SqlDataRecord's own metadata says of a column, SqlClient's or
    // another library's copy of it: its type, and whether its client leaves it
    // to the server's default. Neither for a record that can't say.
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "A record whose GetSqlMetaData was trimmed away is one that can't say.")]
    private static SqlType? DescribedBy(IDataRecord record, int ordinal, Collation collation, out bool? leftToServer)
    {
        leftToServer = null;
        if (record.GetType().GetMethod("GetSqlMetaData", [typeof(int)]) is not { } describe || describe.Invoke(record, [ordinal]) is not { } metadata)
            return null;
        leftToServer = Told<bool>("UseServerDefault");
        if (Told<SqlDbType>("SqlDbType") is not { } type || Told<long>("MaxLength") is not { } length)
            return null;
        var size = length is < 0 or > 8000 ? SqlType.MaxLengthSentinel : (int)length;
        return type switch
        {
            SqlDbType.BigInt => SqlType.BigInt,
            SqlDbType.Binary => BinarySqlType.Get(size),
            SqlDbType.Bit => SqlType.Bit,
            SqlDbType.Char => CharSqlType.Get(size, collation, Coercibility.CoercibleDefault),
            SqlDbType.Date => SqlType.Date,
            SqlDbType.DateTime => SqlType.DateTime,
            SqlDbType.DateTime2 => SqlType.GetDateTime2(Told<byte>("Scale") ?? 7),
            SqlDbType.DateTimeOffset => SqlType.GetDateTimeOffset(Told<byte>("Scale") ?? 7),
            SqlDbType.Decimal => SqlType.GetDecimal(Told<byte>("Precision") ?? 18, Told<byte>("Scale") ?? 0),
            SqlDbType.Float => SqlType.Float,
            SqlDbType.Image or SqlDbType.VarBinary => VarbinarySqlType.Get(type == SqlDbType.Image ? SqlType.MaxLengthSentinel : size),
            SqlDbType.Int => SqlType.Int32,
            SqlDbType.Money => SqlType.Money,
            SqlDbType.NChar => NCharSqlType.Get(size, collation, Coercibility.CoercibleDefault),
            SqlDbType.NText or SqlDbType.NVarChar => NVarcharSqlType.Get(type == SqlDbType.NText || size > 4000 ? SqlType.MaxLengthSentinel : size, collation, Coercibility.CoercibleDefault),
            SqlDbType.Real => SqlType.Real,
            SqlDbType.SmallDateTime => SqlType.SmallDateTime,
            SqlDbType.SmallInt => SqlType.SmallInt,
            SqlDbType.SmallMoney => SqlType.SmallMoney,
            SqlDbType.Text or SqlDbType.VarChar => VarcharSqlType.Get(type == SqlDbType.Text ? SqlType.MaxLengthSentinel : size, collation, Coercibility.CoercibleDefault),
            SqlDbType.Time => SqlType.GetTime(Told<byte>("Scale") ?? 7),
            SqlDbType.TinyInt => SqlType.TinyInt,
            SqlDbType.UniqueIdentifier => SqlType.UniqueIdentifier,
            SqlDbType.Variant => SqlType.SqlVariant,
            SqlDbType.Xml => SqlType.Xml,
            _ => null,
        };

        T? Told<T>(string property) where T : struct => metadata.GetType().GetProperty(property)?.GetValue(metadata) as T?;
    }

    // The type SqlClient takes a CLR type for, a string or binary one of the
    // given length where that fits, or null for one it doesn't take.
    private static SqlType? TypeOf(Type type, int length, Collation collation) => type switch
    {
        _ when type == typeof(string) || type == typeof(char) || type == typeof(char[]) || type == typeof(SqlString) || type == typeof(SqlChars) =>
            NVarcharSqlType.Get(length is > 0 and <= 4000 ? length : SqlType.MaxLengthSentinel, collation, Coercibility.CoercibleDefault),
        _ when type == typeof(byte[]) || type == typeof(SqlBinary) || type == typeof(SqlBytes) => VarbinarySqlType.Get(length is > 0 and <= 8000 ? length : SqlType.MaxLengthSentinel),
        _ when type == typeof(bool) || type == typeof(SqlBoolean) => SqlType.Bit,
        _ when type == typeof(byte) || type == typeof(SqlByte) => SqlType.TinyInt,
        _ when type == typeof(short) || type == typeof(SqlInt16) => SqlType.SmallInt,
        _ when type == typeof(int) || type == typeof(SqlInt32) => SqlType.Int32,
        _ when type == typeof(long) || type == typeof(SqlInt64) => SqlType.BigInt,
        _ when type == typeof(float) || type == typeof(SqlSingle) => SqlType.Real,
        _ when type == typeof(double) || type == typeof(SqlDouble) => SqlType.Float,
        _ when type == typeof(SqlMoney) => SqlType.Money,
        _ when type == typeof(Guid) || type == typeof(SqlGuid) => SqlType.UniqueIdentifier,
        _ when type == typeof(DateTime) || type == typeof(SqlDateTime) => SqlType.GetDateTime2(7),
        _ when type == typeof(DateTimeOffset) => SqlType.GetDateTimeOffset(7),
        _ when type == typeof(TimeSpan) || type == typeof(TimeOnly) => SqlType.GetTime(7),
        _ when type == typeof(DateOnly) => SqlType.Date,
        _ when type == typeof(SqlXml) => SqlType.Xml,
        _ => null,
    };

    private static ArgumentException Unsupported(string column, string type) => new($"The type of column '{column}' is not supported.  The type is '{type}'");

    private static SqlValue ValueOf(object? value, SqlType type)
    {
        // What most columns hold, ahead of the rest's many tests.
        switch (value)
        {
            case int number when type is Int32SqlType:
                return SqlValue.FromInt32(number);
            case string text when type is NVarcharSqlType national:
                return SqlValue.FromNVarchar(national, text);
            case DateTime moment when type is DateTime2SqlType { precision: 7 }:
                return SqlValue.FromDateTime2(type, moment);
            case null or DBNull or INullable { IsNull: true }:
                return SqlValue.Null(type);
        }
        if (type is SqlVariantSqlType)
            return ParameterBinding.VariantOf(value);
        var plain = value switch
        {
            char character => character.ToString(),
            char[] characters => new string(characters),
            SqlString text => text.Value,
            SqlChars text => new string(text.Value),
            SqlXml document => document.Value,
            SqlBinary bytes => bytes.Value,
            SqlBytes bytes => bytes.Value,
            SqlBoolean flag => flag.Value,
            SqlByte number => number.Value,
            SqlInt16 number => number.Value,
            SqlInt32 number => number.Value,
            SqlInt64 number => number.Value,
            SqlSingle number => number.Value,
            SqlDouble number => number.Value,
            SqlMoney money => money.Value,
            SqlGuid guid => guid.Value,
            SqlDateTime moment => moment.Value,
            _ => value,
        };
        // A record's metadata may give a time fewer digits, which cuts it.
        return type switch
        {
            TimeSqlType when plain is TimeSpan time && (time < TimeSpan.Zero || time.Days != 0) => throw new ArgumentException("Invalid value for this metadata."),
            TimeSqlType { precision: var digits } when plain is TimeSpan time => type.ConvertParameter(new TimeSpan(Cut(time.Ticks, digits))),
            DateTime2SqlType { precision: var digits } when plain is DateTime moment => type.ConvertParameter(new DateTime(Cut(moment.Ticks, digits))),
            DateTimeOffsetSqlType { precision: var digits } when plain is DateTimeOffset moment => type.ConvertParameter(new DateTimeOffset(Cut(moment.Ticks, digits), moment.Offset)),
            DecimalSqlType { precision: var precision, scale: var scale } when plain is decimal number && number.Scale <= scale && Decimal38.FromDotNetDecimal(number) is var exact
                && exact.Magnitude < Decimal38.Pow10[precision - scale + number.Scale] => SqlValue.FromDecimal(type, exact),
            DecimalSqlType => SqlValue.FromDecimal(type, Clr.ClrTypeMarshaller.FromSqlDecimal(SqlDecimal.ConvertToPrecScale(plain is SqlDecimal number ? number : new SqlDecimal((decimal)plain), ((DecimalSqlType)type).precision, ((DecimalSqlType)type).scale))),
            NVarcharSqlType characters => SqlValue.FromNVarchar(characters, (string)plain),
            VarbinarySqlType binary => SqlValue.FromVarbinary(binary, (byte[])plain),
            VarcharSqlType or CharSqlType => Parser.Expressions.Cast.ApplyCoercion(SqlValue.FromNVarchar((string)plain), type, type is VarcharSqlType varchar ? varchar.length : null),
            _ => type.ConvertParameter(plain),
        };
    }

    private static long Cut(long ticks, int digits) => ticks - (ticks % (long)Math.Pow(10, 7 - digits));
}
