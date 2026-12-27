using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Globalization;
using System.Text;
using System.Xml;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

/// <summary>
/// A parameter's value as SqlClient would send it: converted to what its
/// <see cref="DbType"/> takes, unwrapped from its
/// <see cref="System.Data.SqlTypes"/> form, read from the stream or reader
/// supplying it, and cut to the parameter's size. Every kind of value against
/// every <see cref="DbType"/> was probed 2026-12-27 through SqlClient 8.0.0
/// over SQL Server 2025.
/// </summary>
internal static class ParameterBinding
{
    /// <summary>
    /// The type a parameter declares and its value; <paramref name="isWhole"/>
    /// where the type is a <c>max</c> one, asked for by a size of -1 or by a
    /// value that is read as it is sent.
    /// </summary>
    public static (SqlType Declared, SqlValue Value) Bind(DbParameter parameter, out bool isWhole)
    {
        var read = (parameter as SimulatedDbParameter)?.ReadValue;
        var raw = read ?? parameter.Value;
        var dbType = parameter.DbType;
        isWhole = false;
        if (dbType == DbType.Object)
            return (SqlType.SqlVariant, ToVariant(raw));
        var type = SqlType.GetByDbType(dbType);
        if ((read is not null || parameter.Size == SqlType.MaxLengthSentinel) && BatchContext.AsMaxVariant(type) is { } whole)
        {
            type = whole;
            isWhole = true;
        }
        var value = raw is null or DBNull or INullable { IsNull: true }
            ? SqlValue.Null(type)
            : Convert(raw, dbType, type, parameter.Size);
        if (dbType is DbType.AnsiStringFixedLength or DbType.StringFixedLength && !isWhole)
        {
            // Of the size its parameter gives, or else its value's length, which
            // an nchar takes only from what is text to begin with.
            var limit = dbType == DbType.StringFixedLength ? 4000 : 8000;
            var length = parameter.Size > 0 ? parameter.Size
                : !value.IsNull && value.AsString.Length != 0 && (dbType == DbType.AnsiStringFixedLength || raw is string or char or char[] or SqlString or SqlChars) ? value.AsString.Length
                : limit;
            if (length <= limit)
            {
                type = dbType == DbType.StringFixedLength
                    ? NCharSqlType.Get(length, type.Collation!, type.Coercibility)
                    : CharSqlType.Get(length, type.Collation!, type.Coercibility);
                value = value.CoerceTo(type);
            }
        }
        return (type, value);
    }

    /// <summary>
    /// What <paramref name="parameter"/>'s value gives to read, from where it
    /// stands to its end or the parameter's size: a stream's bytes for a binary
    /// type, a <see cref="TextReader"/>'s or <see cref="XmlReader"/>'s text for
    /// a character one or <c>xml</c>. Null for any other value. Read once an
    /// execution, so a second one finds it at its end, as SqlClient's does.
    /// </summary>
    public static object? Read(SimulatedDbParameter parameter)
    {
        if (parameter.Value is not (Stream or TextReader or XmlReader) || parameter.Direction is ParameterDirection.Output or ParameterDirection.ReturnValue)
            return null;
        var limit = parameter.Size > 0 ? parameter.Size : int.MaxValue;
        switch (parameter.Value, TargetOf(parameter.DbType))
        {
            case (Stream stream, var target) when target == typeof(byte[]):
                using (var bytes = new MemoryStream())
                {
                    var buffer = new byte[8192];
                    while (bytes.Length < limit && stream.Read(buffer, 0, (int)Math.Min(buffer.Length, limit - bytes.Length)) is > 0 and var count)
                        bytes.Write(buffer, 0, count);
                    return bytes.ToArray();
                }
            case (TextReader reader, var target) when target == typeof(string):
                var text = new StringBuilder();
                var characters = new char[4096];
                while (text.Length < limit && reader.Read(characters, 0, Math.Min(characters.Length, limit - text.Length)) is > 0 and var read)
                    _ = text.Append(characters, 0, read);
                // SqlClient sends the text without saying how it is encoded,
                // which the server's parser then trips over.
                return parameter.DbType != DbType.Xml || text.Length == 0 ? text.ToString()
                    : throw SimulatedSqlException.XmlParsingFailed(XmlParseError.IllegalXmlCharacter, 1, 2);
            case (XmlReader reader, var target) when target == typeof(string):
                var document = TextOf(reader);
                return document.Length > limit ? document[..limit] : document;
            default:
                return null;
        }
    }

    /// <summary>
    /// Hands <paramref name="value"/>, what the statement left an output
    /// parameter holding, to the caller: in its
    /// <see cref="System.Data.SqlTypes"/> form where the parameter was given one.
    /// </summary>
    public static void WriteBack(DbParameter parameter, SqlValue value)
    {
        if (parameter is SimulatedDbParameter { Direction: not ParameterDirection.ReturnValue } simulated)
            simulated.OutputSqlValue = value;
        parameter.Value = parameter.Value is INullable ? SimulatedDbDataReader.ProviderValue(value)
            : value.IsNull ? DBNull.Value
            : value.ToObject();
    }

    /// <summary>The <see cref="DbType"/> SqlClient infers for a parameter given only <paramref name="value"/>.</summary>
    public static DbType Infer(object? value) => value switch
    {
        null or DBNull or char[] or SqlString or SqlChars or TextReader => DbType.String,
        byte[] or Stream or SqlBinary or SqlBytes => DbType.Binary,
        XmlReader or SqlXml => DbType.Xml,
        DateOnly => DbType.Date,
        DateTimeOffset => DbType.DateTimeOffset,
        TimeOnly or TimeSpan => DbType.Time,
        Guid or SqlGuid => DbType.Guid,
        SqlInt32 => DbType.Int32,
        SqlInt64 => DbType.Int64,
        SqlInt16 => DbType.Int16,
        SqlByte => DbType.Byte,
        SqlBoolean => DbType.Boolean,
        SqlDecimal => DbType.Decimal,
        SqlMoney => DbType.Currency,
        SqlDouble => DbType.Double,
        SqlSingle => DbType.Single,
        SqlDateTime => DbType.DateTime,
        // An enum's type code is its underlying type's.
        _ => Type.GetTypeCode(value.GetType()) switch
        {
            TypeCode.Boolean => DbType.Boolean,
            TypeCode.Byte => DbType.Byte,
            TypeCode.Char or TypeCode.String => DbType.String,
            TypeCode.DateTime => DbType.DateTime,
            TypeCode.Decimal => DbType.Decimal,
            TypeCode.Double => DbType.Double,
            TypeCode.Int16 => DbType.Int16,
            TypeCode.Int32 => DbType.Int32,
            TypeCode.Int64 => DbType.Int64,
            TypeCode.Single => DbType.Single,
            TypeCode.SByte or TypeCode.UInt16 or TypeCode.UInt32 or TypeCode.UInt64 =>
                throw new ArgumentException($"The parameter data type of {value.GetType().Name} is invalid."),
            _ => throw NoMapping(value),
        },
    };

    private static ArgumentException NoMapping(object value) =>
        new($"No mapping exists from object type {value.GetType().FullName} to a known managed provider native type.");

    // The CLR type SqlClient converts a value of each type to.
    private static Type TargetOf(DbType dbType) => dbType switch
    {
        DbType.Binary => typeof(byte[]),
        DbType.Boolean => typeof(bool),
        DbType.Byte => typeof(byte),
        DbType.Currency or DbType.Decimal => typeof(decimal),
        DbType.Date or DbType.DateTime or DbType.DateTime2 => typeof(DateTime),
        DbType.DateTimeOffset => typeof(DateTimeOffset),
        DbType.Double => typeof(double),
        DbType.Guid => typeof(Guid),
        DbType.Int16 => typeof(short),
        DbType.Int32 => typeof(int),
        DbType.Int64 => typeof(long),
        DbType.Object => typeof(object),
        DbType.Single => typeof(float),
        DbType.Time => typeof(TimeSpan),
        _ => typeof(string),
    };

    private static SqlValue Convert(object raw, DbType dbType, SqlType type, int size)
    {
        var target = TargetOf(dbType);
        // A decimal wider than .NET's arrives so from the TDS endpoint.
        if (raw.GetType() == target || raw is Decimal38)
            return type.ConvertParameter(raw is TimeSpan time ? TimeOfDay(time) : Cut(raw, size));
        object converted;
        try
        {
            converted = raw switch
            {
                SqlString text when target == typeof(string) => text.Value,
                SqlChars text when target == typeof(string) => new string(text.Value),
                SqlXml document when target == typeof(string) => document.Value,
                char[] characters when target == typeof(string) => new string(characters),
                SqlBinary bytes when target == typeof(byte[]) => bytes.Value,
                SqlBytes bytes when target == typeof(byte[]) => bytes.Value,
                SqlInt32 number when target == typeof(int) => number.Value,
                SqlInt64 number when target == typeof(long) => number.Value,
                SqlInt16 number when target == typeof(short) => number.Value,
                SqlByte number when target == typeof(byte) => number.Value,
                SqlBoolean flag when target == typeof(bool) => flag.Value,
                SqlDecimal number when dbType == DbType.Decimal => Clr.ClrTypeMarshaller.FromSqlDecimal(number),
                SqlMoney money when dbType == DbType.Currency => money.Value,
                SqlDouble number when target == typeof(double) => number.Value,
                SqlSingle number when target == typeof(float) => number.Value,
                SqlDateTime moment when dbType == DbType.DateTime => moment.Value,
                SqlGuid guid when target == typeof(Guid) => guid.Value,
                INullable => throw new InvalidCastException(),
                // Those the types themselves tell apart: a date from a
                // DateOnly, a time from a TimeOnly, a decimal from a double.
                DateOnly when dbType == DbType.Date => raw,
                TimeOnly => raw,
                DateTime when target == typeof(DateTimeOffset) => raw,
                double or float when target == typeof(decimal) => raw,
                string text when dbType == DbType.Currency => decimal.Parse(text, NumberStyles.Currency, CultureInfo.InvariantCulture),
                string text when target == typeof(TimeSpan) => TimeSpan.Parse(text, CultureInfo.InvariantCulture),
                string text when target == typeof(DateTimeOffset) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture),
                _ => System.Convert.ChangeType(raw, target, CultureInfo.InvariantCulture),
            };
            if (converted is not TimeSpan)
                return type.ConvertParameter(Cut(converted, size));
        }
        catch (Exception refused) when (refused is InvalidCastException or NotSupportedException or FormatException or OverflowException)
        {
            var message = $"Failed to convert parameter value from a {raw.GetType().Name} to a {target.Name}.";
            throw refused switch
            {
                FormatException => new FormatException(message, refused),
                OverflowException => new OverflowException(message, refused),
                _ => new InvalidCastException(message, refused),
            };
        }
        return type.ConvertParameter(TimeOfDay((TimeSpan)converted));
    }

    private static TimeSpan TimeOfDay(TimeSpan time) => time >= TimeSpan.Zero && time.Days == 0 ? time
        : throw new OverflowException($"SqlDbType.Time overflow.  Value '{time}' is out of range.  Must be between 00:00:00.0000000 and 23:59:59.9999999.");

    // Past the size its parameter gives, SqlClient sends no more of a value.
    private static object Cut(object value, int size) => value switch
    {
        string text when size > 0 && text.Length > size => text[..size],
        byte[] bytes when size > 0 && bytes.Length > size => bytes[..size],
        _ => value,
    };

    /// <summary>
    /// A <c>sql_variant</c> parameter's value, whose base type is the one
    /// inferred for it. SqlClient sends <see cref="SqlBytes"/> and
    /// <see cref="SqlChars"/> as NULL and <see cref="SqlXml"/> as empty text.
    /// </summary>
    private static SqlValue ToVariant(object? raw)
    {
        switch (raw)
        {
            case null or DBNull or INullable { IsNull: true } or SqlBytes or SqlChars:
                return SqlValue.Null(SqlType.SqlVariant);
            case SqlXml:
                return SqlValue.FromVariant(SqlValue.FromNVarchar(""));
            case char:
                throw new ArgumentException("The parameter data type of Char is invalid.");
            case char[] or Stream or TextReader or XmlReader:
                throw NoMapping(raw);
            default:
                var dbType = Infer(raw);
                return SqlValue.FromVariant(Convert(raw, dbType, SqlType.GetByDbType(dbType), size: 0));
        }
    }

    private static string TextOf(XmlReader reader)
    {
        var text = new StringBuilder();
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            if (reader.ReadState == ReadState.Initial)
                _ = reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.XmlDeclaration)
                    _ = reader.Read();
                else
                    writer.WriteNode(reader, defattr: true);
            }
        }
        return text.ToString();
    }
}
