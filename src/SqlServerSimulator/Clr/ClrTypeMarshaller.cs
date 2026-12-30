using System.Data;
using System.Data.SqlTypes;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Clr;

/// <summary>
/// Where a T-SQL type meets a routine's signature, which decides how narrowly
/// real matches the money and smalldatetime types.
/// </summary>
internal enum ClrBinding
{
    /// <summary>An argument passed in.</summary>
    Parameter,

    /// <summary>A return value, or a parameter passed by reference.</summary>
    Result,

    /// <summary>A column a table-valued function's <c>FillRow</c> sets.</summary>
    Column,
}

/// <summary>
/// Maps between the storage layer's <see cref="SqlValue"/> / <see cref="SqlType"/>
/// pair and the CLR types a SQLCLR routine declares: a
/// <see cref="System.Data.SqlTypes"/> struct, or the plain type, nullable or
/// not, it wraps.
/// </summary>
/// <remarks>
/// The mapping is <strong>strict</strong>, matching real SQL Server over every
/// pair of T-SQL and CLR types (probed 2026-12-28 against SQL Server 2025):
/// <c>varchar</c> binds to no string type, <c>bit</c> and <c>bigint</c> to no
/// <c>int</c>, <c>money</c> to <see cref="decimal"/> only on the way in. Each
/// mismatch raises Msg 6551 (return) or Msg 6552 (parameter) at CREATE.
/// </remarks>
internal static class ClrTypeMarshaller
{
    /// <summary>
    /// Whether <paramref name="sqlType"/> is a T-SQL type that binds to
    /// <paramref name="clrType"/> there.
    /// </summary>
    public static bool Matches(SqlType sqlType, Type clrType, ClrBinding binding)
    {
        var plain = Nullable.GetUnderlyingType(clrType) ?? clrType;
        return sqlType switch
        {
            NVarcharSqlType or NCharSqlType or SystemNameSqlType => clrType == typeof(SqlString) || clrType == typeof(string) || clrType == typeof(SqlChars) || clrType == typeof(char[])
                || (plain == typeof(char) && Limit(sqlType) == 1),
            Int32SqlType => clrType == typeof(SqlInt32) || plain == typeof(int),
            BigIntSqlType => clrType == typeof(SqlInt64) || plain == typeof(long),
            SmallIntSqlType => clrType == typeof(SqlInt16) || plain == typeof(short),
            TinyIntSqlType => clrType == typeof(SqlByte) || plain == typeof(byte),
            BitSqlType => clrType == typeof(SqlBoolean) || plain == typeof(bool),
            FloatSqlType => clrType == typeof(SqlDouble) || plain == typeof(double),
            RealSqlType => clrType == typeof(SqlSingle) || plain == typeof(float),
            DecimalSqlType => clrType == typeof(SqlDecimal) || plain == typeof(decimal),
            MoneySqlType => clrType == typeof(SqlMoney) || (plain == typeof(decimal) && binding == ClrBinding.Parameter),
            SmallMoneySqlType => (clrType == typeof(SqlMoney) && binding != ClrBinding.Result) || (plain == typeof(decimal) && binding == ClrBinding.Parameter),
            DateTimeSqlType => clrType == typeof(SqlDateTime) || plain == typeof(DateTime),
            SmallDateTimeSqlType => (clrType == typeof(SqlDateTime) && binding != ClrBinding.Result) || (plain == typeof(DateTime) && binding == ClrBinding.Parameter),
            DateSqlType or DateTime2SqlType => plain == typeof(DateTime),
            TimeSqlType => plain == typeof(TimeSpan),
            DateTimeOffsetSqlType => plain == typeof(DateTimeOffset),
            VarbinarySqlType or BinarySqlType or VectorSqlType => clrType == typeof(SqlBinary) || clrType == typeof(byte[]) || clrType == typeof(SqlBytes),
            UniqueIdentifierSqlType => clrType == typeof(SqlGuid) || plain == typeof(Guid),
            XmlSqlType => clrType == typeof(SqlXml),
            SqlVariantSqlType => clrType == typeof(object),
            ClrUdtSqlType udt => clrType == udt.Udt.Type,
            _ => false,
        };
    }

    /// <summary>The characters or bytes <paramref name="type"/> declares, none for a <c>max</c> type or one that declares no length.</summary>
    private static int? Limit(SqlType type) => type switch
    {
        NVarcharSqlType { length: > 0 } nvarchar => nvarchar.length,
        NCharSqlType nchar => nchar.length,
        SystemNameSqlType => 128,
        VarbinarySqlType { length: > 0 } varbinary => varbinary.length,
        BinarySqlType binary => binary.length,
        // Its own, which nothing marshalled is held to.
        VectorSqlType => int.MaxValue,
        _ => null,
    };

    /// <summary>
    /// An argument as the routine takes it: <see cref="ToClr"/>, refusing a
    /// NULL to a parameter that can't hold one (Msg 6569, numbering it from
    /// 1), and a <c>decimal</c> of a scale .NET's can't with the exception
    /// real raises.
    /// </summary>
    public static object? Argument(SqlValue value, Type clrType, string routineName, int position, byte throwState)
    {
        if (value.IsNull)
        {
            if (value.Type is not ClrUdtSqlType && clrType.IsValueType && Nullable.GetUnderlyingType(clrType) is null && !typeof(INullable).IsAssignableFrom(clrType))
                throw SimulatedSqlException.ClrParameterNotNull(routineName, position);
        }
        else if (value.Type is DecimalSqlType { scale: > 28 } && clrType != typeof(SqlDecimal))
        {
            throw SimulatedSqlException.ClrRoutineThrew(routineName, ClrExceptionReport.DecimalScale, throwState);
        }
        else if (clrType == typeof(char?) && value.AsString.Length == 0)
        {
            throw SimulatedSqlException.ClrRoutineThrew(routineName, ClrExceptionReport.NoCharacter, throwState);
        }
        return ToClr(value, clrType);
    }

    /// <summary>
    /// Converts an argument value into what a routine's parameter of
    /// <paramref name="clrType"/> takes, boxed. NULL maps to a
    /// <see cref="System.Data.SqlTypes"/> type's own <c>Null</c>, so the
    /// routine sees <c>IsNull</c> rather than a CLR <see langword="null"/>; to
    /// <see cref="DBNull"/> for an <see cref="object"/>; and otherwise to
    /// <see langword="null"/>.
    /// </summary>
    public static object? ToClr(SqlValue value, Type clrType) => value.Type is ClrUdtSqlType udt
        ? udt.Udt.ToClr(value)
        : value.IsNull
        ? NullOf(clrType)
        : clrType == typeof(SqlString) ? ToSqlString(value.AsString, value.Type.Collation)
            : clrType == typeof(SqlInt32) ? new SqlInt32(value.AsInt32)
            : clrType == typeof(SqlInt64) ? new SqlInt64(value.AsInt64)
            : clrType == typeof(SqlInt16) ? new SqlInt16(value.AsInt16)
            : clrType == typeof(SqlByte) ? new SqlByte(value.AsByte)
            : clrType == typeof(SqlBoolean) ? new SqlBoolean(value.AsBoolean)
            : clrType == typeof(SqlDouble) ? new SqlDouble(value.AsDouble)
            : clrType == typeof(SqlSingle) ? new SqlSingle(value.AsSingle)
            : clrType == typeof(SqlDecimal) ? ToSqlDecimal(value.AsDecimal38)
            : clrType == typeof(SqlMoney) ? new SqlMoney(value.AsMoney)
            : clrType == typeof(SqlDateTime) ? new SqlDateTime(value.Type is SmallDateTimeSqlType ? value.AsSmallDateTime : value.AsDateTime)
            : clrType == typeof(SqlBinary) ? new SqlBinary(BytesOf(value))
            : clrType == typeof(SqlGuid) ? new SqlGuid(value.AsGuid)
            : clrType == typeof(SqlXml) ? new SqlXml(new MemoryStream(System.Text.Encoding.Unicode.GetBytes(value.AsString)))
            : ToPlain(value, Nullable.GetUnderlyingType(clrType) ?? clrType);

    private static object ToPlain(SqlValue value, Type clrType) =>
        clrType == typeof(string) ? value.AsString
        : clrType == typeof(int) ? value.AsInt32
        : clrType == typeof(long) ? value.AsInt64
        : clrType == typeof(short) ? value.AsInt16
        : clrType == typeof(byte) ? value.AsByte
        : clrType == typeof(bool) ? value.AsBoolean
        : clrType == typeof(double) ? value.AsDouble
        : clrType == typeof(float) ? value.AsSingle
        : clrType == typeof(decimal) ? ToDecimal(value)
        : clrType == typeof(DateTime) ? value.Type switch
        {
            DateSqlType => value.AsDate.ToDateTime(TimeOnly.MinValue),
            DateTime2SqlType => value.AsDateTime2,
            SmallDateTimeSqlType => value.AsSmallDateTime,
            _ => value.AsDateTime,
        }
        : clrType == typeof(TimeSpan) ? value.AsTime
        : clrType == typeof(DateTimeOffset) ? value.AsDateTimeOffset
        : clrType == typeof(Guid) ? value.AsGuid
        : clrType == typeof(char[]) ? value.AsString.ToCharArray()
        : clrType == typeof(char) ? value.AsString is { Length: > 0 } text ? text[0] : '\0'
        : clrType == typeof(SqlChars) ? new SqlChars(value.AsString.ToCharArray())
        : clrType == typeof(byte[]) ? BytesOf(value).Clone()
        // A max value arrives as a stream, its MaxLength -1.
        : clrType == typeof(SqlBytes) ? value.Type is VarbinarySqlType { length: < 0 } ? new SqlBytes(new MemoryStream((byte[])BytesOf(value).Clone())) : new SqlBytes((byte[])BytesOf(value).Clone())
        : clrType == typeof(object) ? ToContextValue(value, Collation.Baseline) is var inner && inner is SqlBinary binary ? new SqlBytes(binary.Value) : inner!
        : throw new NotSupportedException($"CLR type '{clrType.FullName}' is not a modeled SQLCLR parameter type.");

    private static byte[] BytesOf(SqlValue value) => value.Type is VectorSqlType ? value.AsVectorBytes : value.AsBytes;

    /// <summary>
    /// An exact-numeric value as .NET's <see cref="decimal"/>, which holds 96
    /// bits of its 128: real drops the others without a word (probed
    /// 2026-12-28 against SQL Server 2025, where thirty-eight nines arrive as
    /// 28016574778770235489068777471).
    /// </summary>
    private static decimal ToDecimal(SqlValue value)
    {
        if (value.Type is MoneySqlType or SmallMoneySqlType)
            return value.AsMoney;
        var exact = value.AsDecimal38;
        return new decimal(unchecked((int)(uint)exact.Magnitude), unchecked((int)(uint)(exact.Magnitude >> 32)), unchecked((int)(uint)(exact.Magnitude >> 64)), exact.IsNegative, exact.Scale);
    }

    /// <summary>
    /// Converts what a routine returned, or left in a parameter or column of
    /// <paramref name="clrType"/>, into a <see cref="SqlValue"/> of the
    /// <paramref name="declared"/> type.
    /// </summary>
    /// <returns>False where real's marshalling throws, with the report of the exception it raises in <paramref name="refusal"/>.</returns>
    public static bool TryFromClr(object? result, Type clrType, SqlType declared, out SqlValue value, [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? refusal)
    {
        refusal = null;
        value = SqlValue.Null(declared);
        if (declared is ClrUdtSqlType udt)
        {
            value = udt.Udt.FromClr(result);
            return true;
        }
        if (declared is SqlVariantSqlType)
            return TryVariantFromClr(result, out value, out refusal);
        if (result is null)
        {
            if ((clrType == typeof(SqlChars) || clrType == typeof(SqlBytes)) && Limit(declared) is not null)
                refusal = ClrExceptionReport.NullReference;
            return refusal is null;
        }
        if (result is INullable { IsNull: true })
            return true;

        switch (declared)
        {
            case NVarcharSqlType or NCharSqlType or SystemNameSqlType:
                var text = result switch
                {
                    SqlString s => s.Value,
                    SqlChars chars => new string(chars.Value),
                    char[] chars => new string(chars),
                    char character => character.ToString(),
                    _ => (string)result,
                };
                if (Limit(declared) is { } characters && text.Length > characters)
                {
                    refusal = ClrExceptionReport.Truncation(text.Length * sizeof(char), characters * sizeof(char), result is SqlString or string ? ClrExceptionReport.FromString : ClrExceptionReport.FromChars);
                    return false;
                }
                value = declared is NCharSqlType ? SqlValue.FromNVarchar(text).CoerceTo(declared) : SqlValue.FromString(declared, text);
                return true;
            case VarbinarySqlType or BinarySqlType or VectorSqlType:
                var bytes = result switch
                {
                    SqlBinary binary => binary.Value,
                    SqlBytes wrapped => wrapped.Value,
                    _ => (byte[])result,
                };
                if (Limit(declared) is { } most && bytes.Length > most)
                {
                    refusal = ClrExceptionReport.Truncation(bytes.Length, most, result is SqlBinary ? ClrExceptionReport.FromSqlBinary : ClrExceptionReport.FromBytes);
                    return false;
                }
                // Real reads a max SqlBytes with nothing in it as NULL.
                if (declared is not VarbinarySqlType { length: < 0 } || bytes.Length != 0 || result is not SqlBytes)
                    value = declared is VectorSqlType vector ? SqlValue.FromVector(vector, bytes) : SqlValue.FromVarbinary(bytes).CoerceTo(declared);
                return true;
            case DecimalSqlType:
                try
                {
                    var exact = FromSqlDecimal(result is decimal number ? new SqlDecimal(number) : (SqlDecimal)result);
                    value = SqlValue.FromDecimal(DecimalSqlType.Get(Decimal38.MaxPrecision, exact.Scale), exact).CoerceTo(declared);
                }
                catch (SimulatedSqlException)
                {
                    refusal = ClrExceptionReport.NumericTruncation;
                }
                return refusal is null;
            case DateTimeSqlType when result is DateTime moment:
                if (moment < SqlDateTime.MinValue.Value)
                    refusal = ClrExceptionReport.DateTimeOverflow;
                else
                    value = SqlValue.FromDateTime(new SqlDateTime(moment).Value);
                return refusal is null;
            case DateSqlType:
                value = SqlValue.FromDate(DateOnly.FromDateTime((DateTime)result));
                return true;
            case DateTime2SqlType:
                value = SqlValue.FromDateTime2(SqlType.GetDateTime2(7), (DateTime)result).CoerceTo(declared);
                return true;
            case DateTimeOffsetSqlType:
                value = SqlValue.FromDateTimeOffset(SqlType.GetDateTimeOffset(7), (DateTimeOffset)result).CoerceTo(declared);
                return true;
            case TimeSqlType:
                var time = (TimeSpan)result;
                if (time < TimeSpan.Zero || time >= TimeSpan.FromDays(1))
                    refusal = ClrExceptionReport.TimeOverflow;
                else
                    value = SqlValue.FromTime(SqlType.GetTime(7), time).CoerceTo(declared);
                return refusal is null;
            case FloatSqlType or RealSqlType when NonFinite(result) is { } constructor:
                refusal = ClrExceptionReport.NotFinite(constructor, clrType == typeof(double?) ? ClrExceptionReport.FromNullableDouble : "");
                return false;
            default:
                value = result is INullable ? FromSqlType(result, declared) : FromRecordValue(result, declared);
                return true;
        }
    }

    /// <summary>The constructor real's marshalling hands <paramref name="result"/> to and which throws, for a NaN or an infinity, which no <c>float</c> holds; null for any other.</summary>
    internal static string? NonFinite(object? result) => result switch
    {
        double number when !double.IsFinite(number) => "SqlDouble..ctor(Double value)",
        float number when !float.IsFinite(number) => "SqlSingle..ctor(Single value)",
        _ => null,
    };

    /// <summary>
    /// What a routine returns as an <see cref="object"/>, in the
    /// <c>sql_variant</c> real makes of it (probed 2026-12-28 against SQL
    /// Server 2025): a <see cref="DateTime"/> is a <c>datetime</c>, a
    /// <see cref="decimal"/> a <c>numeric</c> of its own precision and scale.
    /// </summary>
    private static bool TryVariantFromClr(object? result, out SqlValue value, [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? refusal)
    {
        value = SqlValue.Null(SqlType.SqlVariant);
        refusal = result switch
        {
            INullable { IsNull: true } => ClrExceptionReport.VariantOfNull(result.GetType().Name),
            sbyte or ushort or uint or ulong => ClrExceptionReport.VariantRefused($"The parameter data type of {result.GetType().Name} is invalid."),
            string { Length: > 4000 } text => ClrExceptionReport.VariantTruncation(text.Length * sizeof(char), characters: true),
            char[] { Length: > 4000 } text => ClrExceptionReport.VariantTruncation(text.Length * sizeof(char), characters: true),
            SqlString { Value.Length: > 4000 } text => ClrExceptionReport.VariantTruncation(text.Value.Length * sizeof(char), characters: true),
            SqlChars { Length: > 4000 } text => ClrExceptionReport.VariantTruncation((int)text.Length * sizeof(char), characters: true),
            byte[] { Length: > 8000 } bytes => ClrExceptionReport.VariantTruncation(bytes.Length, characters: false),
            SqlBinary { Length: > 8000 } bytes => ClrExceptionReport.VariantTruncation(bytes.Length, characters: false),
            SqlBytes { Length: > 8000 } bytes => ClrExceptionReport.VariantTruncation((int)bytes.Length, characters: false),
            DateTime moment when moment < SqlDateTime.MinValue.Value => ClrExceptionReport.VariantDateTimeOverflow,
            double or float when NonFinite(result) is { } constructor => ClrExceptionReport.NotFinite(constructor, ClrExceptionReport.VariantFrames),
            null or DBNull or INullable or string or char or char[] or byte[] or bool or byte or short or int or long or float or double or decimal or DateTime or DateTimeOffset or TimeSpan or Guid => null,
            _ => ClrExceptionReport.VariantRefused($"No mapping exists from object type {result.GetType().FullName} to a known managed provider native type."),
        };
        if (refusal is not null)
            return false;
        value = result switch
        {
            null or DBNull => value,
            decimal number => FromRecordValue(new SqlDecimal(number), SqlType.SqlVariant),
            DateTime moment => SqlValue.FromVariant(SqlValue.FromDateTime(new SqlDateTime(moment).Value)),
            // Nothing is declared as one character or byte.
            string { Length: 0 } or char[] { Length: 0 } or SqlString { Value.Length: 0 } or SqlChars { Length: 0 }
                => SqlValue.FromVariant(SqlValue.FromNVarchar(NVarcharSqlType.Get(1, Collation.Baseline, Coercibility.Implicit), "")),
            byte[] { Length: 0 } or SqlBinary { Length: 0 } or SqlBytes { Length: 0 }
                => SqlValue.FromVariant(SqlValue.FromVarbinary(VarbinarySqlType.Get(1), [])),
            _ => FromRecordValue(result, SqlType.SqlVariant),
        };
        return true;
    }

    /// <summary>A <see cref="System.Data.SqlTypes"/> struct that isn't NULL as a value of <paramref name="returnType"/>, one of the types it binds to.</summary>
    private static SqlValue FromSqlType(object result, SqlType returnType) => result switch
    {
        SqlString s => SqlValue.FromString(returnType, s.Value),
        SqlInt32 i => SqlValue.FromInt32(i.Value),
        SqlInt64 i => SqlValue.FromInt64(i.Value),
        SqlInt16 i => SqlValue.FromInt16(i.Value),
        SqlByte b => SqlValue.FromByte(b.Value),
        SqlBoolean b => SqlValue.FromBoolean(b.Value),
        SqlDouble d => SqlValue.FromDouble(d.Value),
        SqlSingle f => SqlValue.FromSingle(f.Value),
        SqlDecimal d => SqlValue.FromDecimal(returnType, FromSqlDecimal(d)),
        SqlMoney m => SqlValue.FromMoney(returnType, m.Value),
        SqlDateTime d => returnType is SmallDateTimeSqlType ? SqlValue.FromSmallDateTime(d.Value) : SqlValue.FromDateTime(d.Value),
        SqlBinary b => SqlValue.FromVarbinary(b.Value),
        SqlGuid g => SqlValue.FromGuid(g.Value),
        SqlXml x => SqlValue.FromXml(x.Value),
        _ => throw new NotSupportedException($"CLR type '{result.GetType().FullName}' is not a modeled SQLCLR return type."),
    };

    /// <summary>
    /// The exact-numeric value as a <see cref="SqlDecimal"/>, all 38 digits of
    /// it — the CLR type carries the same width the server does, so this
    /// crossing is lossless where the .NET <see cref="decimal"/> one is not. Its
    /// precision is <paramref name="declared"/>, else the digits it has.
    /// </summary>
    internal static SqlDecimal ToSqlDecimal(in Decimal38 value, int declared = 0)
    {
        Span<byte> bytes = stackalloc byte[16];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt128LittleEndian(bytes, value.Magnitude);
        var precision = (byte)Math.Clamp(Math.Max(Math.Max(value.SignificantDigits(), value.Scale), declared), 1, Decimal38.MaxPrecision);
        return new SqlDecimal(
            precision,
            value.Scale,
            !value.IsNegative,
            System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]));
    }

    /// <summary>The inverse of <see cref="ToSqlDecimal"/>, reading the routine's returned value at full width.</summary>
    internal static Decimal38 FromSqlDecimal(SqlDecimal value)
    {
        var data = value.Data;
        var magnitude = ((UInt128)(uint)data[3] << 96)
            | ((UInt128)(uint)data[2] << 64)
            | ((UInt128)(uint)data[1] << 32)
            | (uint)data[0];
        return Decimal38.FromParts(magnitude, !value.IsPositive, value.Scale);
    }

    /// <summary>What a parameter of <paramref name="clrType"/> takes for NULL (see <see cref="ToClr"/>).</summary>
    private static object? NullOf(Type clrType) =>
        clrType == typeof(SqlString) ? SqlString.Null
        : clrType == typeof(SqlInt32) ? SqlInt32.Null
        : clrType == typeof(SqlInt64) ? SqlInt64.Null
        : clrType == typeof(SqlInt16) ? SqlInt16.Null
        : clrType == typeof(SqlByte) ? SqlByte.Null
        : clrType == typeof(SqlBoolean) ? SqlBoolean.Null
        : clrType == typeof(SqlDouble) ? SqlDouble.Null
        : clrType == typeof(SqlSingle) ? SqlSingle.Null
        : clrType == typeof(SqlDecimal) ? SqlDecimal.Null
        : clrType == typeof(SqlMoney) ? SqlMoney.Null
        : clrType == typeof(SqlDateTime) ? SqlDateTime.Null
        : clrType == typeof(SqlBinary) ? SqlBinary.Null
        : clrType == typeof(SqlGuid) ? SqlGuid.Null
        : clrType == typeof(SqlXml) ? SqlXml.Null
        : clrType == typeof(SqlChars) ? SqlChars.Null
        : clrType == typeof(SqlBytes) ? SqlBytes.Null
        : clrType == typeof(object) ? DBNull.Value
        : null;

    /// <summary>
    /// The T-SQL type of a column a CLR procedure declared through
    /// <c>SqlMetaData</c>, character columns taking
    /// <paramref name="collation"/> (the database's).
    /// </summary>
    public static SqlType ColumnType(SqlDbType dbType, long maxLength, byte precision, byte scale, Collation collation)
    {
        var length = maxLength < 0 ? SqlType.MaxLengthSentinel : (int)maxLength;
        return dbType switch
        {
            SqlDbType.BigInt => SqlType.BigInt,
            SqlDbType.Binary => BinarySqlType.Get(length),
            SqlDbType.Bit => SqlType.Bit,
            SqlDbType.Char => CharSqlType.Get(length, collation, Coercibility.CoercibleDefault),
            SqlDbType.Date => SqlType.Date,
            SqlDbType.DateTime => SqlType.DateTime,
            SqlDbType.DateTime2 => SqlType.GetDateTime2(scale),
            SqlDbType.DateTimeOffset => SqlType.GetDateTimeOffset(scale),
            SqlDbType.Decimal => DecimalSqlType.Get(precision, scale),
            SqlDbType.Float => SqlType.Float,
            SqlDbType.Image => SqlType.Image,
            SqlDbType.Int => SqlType.Int32,
            SqlDbType.Money => SqlType.Money,
            SqlDbType.NChar => NCharSqlType.Get(length, collation, Coercibility.CoercibleDefault),
            SqlDbType.NText => SqlType.NText,
            SqlDbType.NVarChar => NVarcharSqlType.Get(length, collation, Coercibility.CoercibleDefault),
            SqlDbType.Real => SqlType.Real,
            SqlDbType.SmallDateTime => SqlType.SmallDateTime,
            SqlDbType.SmallInt => SqlType.SmallInt,
            SqlDbType.SmallMoney => SqlType.SmallMoney,
            SqlDbType.Text => SqlType.Text,
            SqlDbType.Time => SqlType.GetTime(scale),
            SqlDbType.Timestamp => SqlType.RowVersion,
            SqlDbType.TinyInt => SqlType.TinyInt,
            SqlDbType.UniqueIdentifier => SqlType.UniqueIdentifier,
            SqlDbType.VarBinary => VarbinarySqlType.Get(length),
            SqlDbType.VarChar => VarcharSqlType.Get(length, collation, Coercibility.CoercibleDefault),
            SqlDbType.Variant => SqlType.SqlVariant,
            SqlDbType.Xml => SqlType.Xml,
            _ => throw new NotSupportedException($"A SqlMetaData column of type {dbType} is not modeled."),
        };
    }

    /// <summary>
    /// Converts a value a routine stored in a <c>SqlDataRecord</c> — a plain
    /// CLR value or a <see cref="System.Data.SqlTypes"/> struct — to
    /// <paramref name="target"/>, the type of the column it fills. A decimal
    /// with more fractional digits than its column drops the extra ones
    /// rather than rounding (probed 2026-09-28 against SQL Server 2025: 1.5
    /// sent as <c>decimal(18, 0)</c> reads 1).
    /// </summary>
    public static SqlValue FromRecordValue(object? value, SqlType target)
    {
        if (value is null or DBNull or INullable { IsNull: true })
            return SqlValue.Null(target);

        if (target is DecimalSqlType { scale: var targetScale } && value is decimal or SqlDecimal)
        {
            var exact = value is decimal plain ? new SqlDecimal(plain) : (SqlDecimal)value;
            if (exact.Scale > targetScale)
                value = SqlDecimal.AdjustScale(exact, targetScale - exact.Scale, fRound: false);
        }

        var natural = value switch
        {
            string text => SqlValue.FromNVarchar(text),
            char[] chars => SqlValue.FromNVarchar(new string(chars)),
            char character => SqlValue.FromNVarchar(character.ToString()),
            int number => SqlValue.FromInt32(number),
            long number => SqlValue.FromInt64(number),
            short number => SqlValue.FromInt16(number),
            byte number => SqlValue.FromByte(number),
            bool flag => SqlValue.FromBoolean(flag),
            double number => SqlValue.FromDouble(number),
            float number => SqlValue.FromSingle(number),
            decimal number => SqlValue.FromDecimal(DecimalSqlType.Get(Decimal38.MaxPrecision, number.Scale), number),
            DateTime moment => SqlValue.FromDateTime2(SqlType.GetDateTime2(7), moment),
            DateTimeOffset moment => SqlValue.FromDateTimeOffset(SqlType.GetDateTimeOffset(7), moment),
            TimeSpan time => SqlValue.FromTime(SqlType.GetTime(7), time),
            Guid guid => SqlValue.FromGuid(guid),
            byte[] bytes => SqlValue.FromVarbinary(bytes),
            SqlString text => SqlValue.FromNVarchar(text.Value),
            SqlDecimal number => FromSqlType(number, DecimalSqlType.Get(Math.Max(number.Precision, (byte)1), number.Scale)),
            SqlMoney money => SqlValue.FromMoney(SqlType.Money, money.Value),
            SqlBinary bytes => SqlValue.FromVarbinary(bytes.Value),
            SqlBytes bytes => SqlValue.FromVarbinary(bytes.Value),
            SqlChars chars => SqlValue.FromNVarchar(new string(chars.Value)),
            INullable => FromSqlType(value, SqlType.SqlVariant),
            _ => throw new InvalidCastException($"A value of type {value.GetType().FullName} cannot be sent in a SqlDataRecord."),
        };
        return natural.CoerceTo(target);
    }

    /// <summary>
    /// The type a context-connection command's parameter declares: its
    /// <see cref="SqlDbType"/> and size when set, and otherwise its value's —
    /// a string as <c>nvarchar</c> of its own length (<c>max</c> past 4000), a
    /// byte array as <c>varbinary</c> likewise past 8000, a
    /// <see cref="decimal"/> at its own precision and scale, a NULL as
    /// <c>nvarchar</c> (probed 2026-09-28 against SQL Server 2025). A sized
    /// type with no size takes its value's length.
    /// </summary>
    public static SqlType ContextParameterType(SqlDbType dbType, bool typed, int size, byte precision, byte scale, object? value, Collation collation)
    {
        if (!typed)
        {
            return value switch
            {
                string text => Sized(SqlDbType.NVarChar, text.Length),
                char[] chars => Sized(SqlDbType.NVarChar, chars.Length),
                SqlString { IsNull: false } text => Sized(SqlDbType.NVarChar, text.Value.Length),
                SqlChars { IsNull: false } chars => Sized(SqlDbType.NVarChar, (int)chars.Length),
                byte[] bytes => Sized(SqlDbType.VarBinary, bytes.Length),
                SqlBinary { IsNull: false } bytes => Sized(SqlDbType.VarBinary, bytes.Length),
                SqlBytes { IsNull: false } bytes => Sized(SqlDbType.VarBinary, (int)bytes.Length),
                decimal number => NaturalDecimal(new SqlDecimal(number)),
                SqlDecimal { IsNull: false } number => NaturalDecimal(number),
                DateTimeOffset => SqlType.GetDateTimeOffset(7),
                TimeSpan => SqlType.GetTime(7),
                _ => ColumnType(dbType, 1, 18, 0, collation),
            };
        }

        return dbType switch
        {
            SqlDbType.Char or SqlDbType.NChar or SqlDbType.VarChar or SqlDbType.NVarChar or SqlDbType.Binary or SqlDbType.VarBinary
                => Sized(dbType, size != 0 ? size : LengthOf(value)),
            SqlDbType.Decimal when precision == 0 => value switch
            {
                decimal number => NaturalDecimal(new SqlDecimal(number)),
                SqlDecimal { IsNull: false } number => NaturalDecimal(number),
                _ => DecimalSqlType.Get(18, scale),
            },
            SqlDbType.DateTime2 or SqlDbType.Time or SqlDbType.DateTimeOffset => ColumnType(dbType, 0, 0, scale == 0 ? (byte)7 : scale, collation),
            _ => ColumnType(dbType, size, precision, scale, collation),
        };

        SqlType Sized(SqlDbType sized, int length)
        {
            var limit = sized is SqlDbType.NChar or SqlDbType.NVarChar ? 4000 : 8000;
            return ColumnType(sized, length < 0 || length > limit ? -1 : Math.Max(length, 1), 0, 0, collation);
        }
    }

    private static DecimalSqlType NaturalDecimal(SqlDecimal value) =>
        DecimalSqlType.Get(Math.Max(value.Precision, value.Scale), value.Scale);

    private static int LengthOf(object? value) => value switch
    {
        string text => text.Length,
        char[] chars => chars.Length,
        SqlString { IsNull: false } text => text.Value.Length,
        byte[] bytes => bytes.Length,
        SqlBinary { IsNull: false } bytes => bytes.Length,
        _ => 1,
    };

    /// <summary>
    /// A context-connection parameter's value as <paramref name="type"/>, a
    /// string or binary value first cut to <paramref name="size"/> when that
    /// is set, as the provider cuts it before sending.
    /// </summary>
    public static SqlValue ContextParameterValue(object? value, SqlType type, int size)
    {
        if (size > 0)
        {
            value = value switch
            {
                string text when text.Length > size => text[..size],
                char[] chars when chars.Length > size => chars[..size],
                SqlString { IsNull: false } text when text.Value.Length > size => new SqlString(text.Value[..size]),
                byte[] bytes when bytes.Length > size => bytes[..size],
                SqlBinary { IsNull: false } bytes when bytes.Length > size => new SqlBinary(bytes.Value[..size]),
                _ => value,
            };
        }

        return value switch
        {
            SqlDateTime { IsNull: false } moment => SqlValue.FromDateTime(moment.Value).CoerceTo(type),
            SqlGuid { IsNull: false } guid => SqlValue.FromGuid(guid.Value).CoerceTo(type),
            SqlBoolean { IsNull: false } flag => SqlValue.FromBoolean(flag.Value).CoerceTo(type),
            SqlXml { IsNull: false } xml => SqlValue.FromXml(xml.Value).CoerceTo(type),
            _ => FromRecordValue(value, type),
        };
    }

    /// <summary>
    /// A value as a context-connection reader serves it: its
    /// <see cref="System.Data.SqlTypes"/> struct where it has one — a
    /// character string carrying its collation's locale — and otherwise its
    /// plain-CLR form (<c>date</c> and <c>datetime2</c> as
    /// <see cref="DateTime"/>, <c>time</c> as <see cref="TimeSpan"/>), a
    /// <c>sql_variant</c> as its base value's, and a NULL as the struct's own
    /// <c>Null</c> or <see cref="DBNull"/> (probed 2026-09-28 against SQL
    /// Server 2025).
    /// </summary>
    public static object? ToContextValue(SqlValue value, Collation fallback)
    {
        var type = value.Type;
        if (type is SqlVariantSqlType)
            return value.IsNull ? DBNull.Value : ToContextValue(value.AsVariantInner, fallback);
        if (type is ClrUdtSqlType udt)
            return value.IsNull ? DBNull.Value : udt.Udt.ToClr(value);
        var (_, providerType) = ContextFieldTypes(type);
        if (value.IsNull)
            return typeof(INullable).IsAssignableFrom(providerType) ? NullOf(providerType) : DBNull.Value;
        return type switch
        {
            DateSqlType => value.AsDate.ToDateTime(TimeOnly.MinValue),
            DateTime2SqlType => value.AsDateTime2,
            TimeSqlType => value.AsTime,
            DateTimeOffsetSqlType => value.AsDateTimeOffset,
            VectorSqlType => ToSqlString(SimulatedDbDataReader.ClientString(value), fallback),
            JsonSqlType => ToSqlString(value.AsString, fallback),
            HierarchyIdSqlType => new SystemTypeValue(HierarchyIdSqlType.PathToString(value.AsHierarchyId)),
            SpatialSqlType => new SystemTypeValue(value.AsString),
            RowVersionSqlType or ImageSqlType or BinarySqlType or VarbinarySqlType => new SqlBinary(value.AsBytes),
            VarcharSqlType or NVarcharSqlType or CharSqlType or NCharSqlType or TextSqlType or NTextSqlType or SystemNameSqlType
                => ToSqlString(value.AsString, type.Collation ?? fallback),
            _ => ToClr(value, providerType),
        };
    }

    /// <summary>
    /// A <c>hierarchyid</c> or spatial value as a routine reads it, standing
    /// for the <c>Microsoft.SqlServer.Types</c> object real hands out, which
    /// writes itself as this does.
    /// </summary>
    private sealed class SystemTypeValue(string text)
    {
        public override string ToString() => text;
    }

    /// <summary>
    /// <paramref name="text"/> as the <see cref="SqlString"/> a routine
    /// receives, carrying <paramref name="collation"/>'s locale — or
    /// <c>en-US</c>'s, the culture the CLR host presents, without one. The
    /// one-argument constructor would take the thread culture's instead, the
    /// invariant culture's inside the engine, which a routine's own
    /// <c>new SqlString(…)</c> under <c>en-US</c> then refuses to
    /// concatenate or compare with.
    /// </summary>
    public static SqlString ToSqlString(string text, Collation? collation) =>
        new(text, collation is not null && Collation.TryGetMetrics(collation.Name, out var metrics) ? metrics.Lcid : 1033);

    /// <summary>
    /// A context-connection reader's <c>GetFieldType</c> and
    /// <c>GetProviderSpecificFieldType</c> for a column of
    /// <paramref name="type"/> (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    public static (Type FieldType, Type ProviderType) ContextFieldTypes(SqlType type) => type switch
    {
        Int32SqlType => (typeof(int), typeof(SqlInt32)),
        BigIntSqlType => (typeof(long), typeof(SqlInt64)),
        SmallIntSqlType => (typeof(short), typeof(SqlInt16)),
        TinyIntSqlType => (typeof(byte), typeof(SqlByte)),
        BitSqlType => (typeof(bool), typeof(SqlBoolean)),
        FloatSqlType => (typeof(double), typeof(SqlDouble)),
        RealSqlType => (typeof(float), typeof(SqlSingle)),
        DecimalSqlType => (typeof(decimal), typeof(SqlDecimal)),
        MoneySqlType or SmallMoneySqlType => (typeof(decimal), typeof(SqlMoney)),
        DateTimeSqlType or SmallDateTimeSqlType => (typeof(DateTime), typeof(SqlDateTime)),
        DateSqlType or DateTime2SqlType => (typeof(DateTime), typeof(DateTime)),
        TimeSqlType => (typeof(TimeSpan), typeof(TimeSpan)),
        DateTimeOffsetSqlType => (typeof(DateTimeOffset), typeof(DateTimeOffset)),
        UniqueIdentifierSqlType => (typeof(Guid), typeof(SqlGuid)),
        XmlSqlType => (typeof(string), typeof(SqlXml)),
        SqlVariantSqlType => (typeof(object), typeof(object)),
        ClrUdtSqlType udt => (udt.Udt.Type, udt.Udt.Type),
        HierarchyIdSqlType or SpatialSqlType or RowVersionSqlType or ImageSqlType or BinarySqlType or VarbinarySqlType => (typeof(byte[]), typeof(SqlBinary)),
        _ => (typeof(string), typeof(SqlString)),
    };

    /// <summary>
    /// A CLR type as the server's messages spell it: the C# keyword for a
    /// primitive, the simple name otherwise.
    /// </summary>
    public static string DisplayName(Type type) => Type.GetTypeCode(type) switch
    {
        TypeCode.Boolean => "bool",
        TypeCode.Byte => "byte",
        TypeCode.Char => "char",
        TypeCode.Decimal => "decimal",
        TypeCode.Double => "double",
        TypeCode.Int16 => "short",
        TypeCode.Int32 => "int",
        TypeCode.Int64 => "long",
        TypeCode.SByte => "sbyte",
        TypeCode.Single => "float",
        TypeCode.String => "string",
        TypeCode.UInt16 => "ushort",
        TypeCode.UInt32 => "uint",
        TypeCode.UInt64 => "ulong",
        _ => type == typeof(object) ? "object" : type.Name,
    };
}
