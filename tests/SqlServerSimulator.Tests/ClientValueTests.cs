using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Globalization;
using System.Xml;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The values a caller hands to parameters and asks of a reader, as SqlClient
/// takes and gives them: every kind of value against every
/// <see cref="DbType"/>, and every column type read as every type, were probed
/// 2026-12-27 through SqlClient 8.0.0 over SQL Server 2025.
/// </summary>
[TestClass]
public sealed class ClientValueTests
{
    private static object Value(string name) => name switch
    {
        nameof(SqlInt32) => new SqlInt32(5),
        "SqlInt32.Null" => SqlInt32.Null,
        nameof(SqlInt64) => new SqlInt64(5),
        nameof(SqlByte) => new SqlByte(5),
        nameof(SqlBoolean) => new SqlBoolean(true),
        nameof(SqlString) => new SqlString("héł"),
        "SqlString.Null" => SqlString.Null,
        nameof(SqlDecimal) => new SqlDecimal(12.345m),
        nameof(SqlMoney) => new SqlMoney(1.5m),
        nameof(SqlDouble) => new SqlDouble(1.5),
        nameof(SqlDateTime) => new SqlDateTime(2024, 2, 3, 4, 5, 6),
        nameof(SqlGuid) => new SqlGuid("00000001-0002-0003-0405-060708090a0b"),
        nameof(SqlBinary) => new SqlBinary([1, 2, 3]),
        nameof(SqlBytes) => new SqlBytes(new MemoryStream([1, 2, 3, 4])),
        nameof(SqlChars) => new SqlChars("abc".ToCharArray()),
        nameof(SqlXml) => new SqlXml(XmlReader.Create(new StringReader("<a><b/></a>"))),
        nameof(Stream) => new MemoryStream([1, 2, 3, 4, 5]),
        "a stream part way" => new MemoryStream([1, 2, 3, 4, 5]) { Position = 2 },
        "a long stream" => new MemoryStream(new byte[9000]),
        nameof(TextReader) => new StringReader("héł"),
        "a long reader" => new StringReader(new string('x', 5000)),
        nameof(XmlReader) => XmlReader.Create(new StringReader("<?xml version='1.0'?><a x='1'><b/>t</a>")),
        "enum" => DayOfWeek.Friday,
        "char" => 'x',
        "char[]" => "abc".ToCharArray(),
        "string" => "hello",
        "byte[]" => new byte[] { 1, 2, 3, 4 },
        "int" => 5,
        "decimal" => 12.345m,
        "TimeOnly" => new TimeOnly(4, 5, 6),
        "a number's text" => "5",
        "a date's text" => "2024-02-03",
        "Uri" => new Uri("http://a/"),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    private static string Show(object value) => value switch
    {
        DBNull => "NULL",
        byte[] bytes => bytes.Length > 8 ? $"{bytes.Length} bytes" : "0x" + Convert.ToHexString(bytes),
        string text => text.Length > 40 ? $"{text.Length} characters" : text,
        DateTime moment => moment.ToString("s", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };

    private static DbParameter Add(DbCommand command, object? value, DbType? type = null, int size = 0)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@p";
        if (type is { } given)
            parameter.DbType = given;
        parameter.Size = size;
        parameter.Value = value;
        _ = command.Parameters.Add(parameter);
        return parameter;
    }

    [TestMethod]
    [DataRow(nameof(SqlInt32), DbType.Int32, "int", "5")]
    [DataRow("SqlInt32.Null", DbType.Int32, "int", "NULL")]
    [DataRow(nameof(SqlInt64), DbType.Int64, "bigint", "5")]
    [DataRow(nameof(SqlByte), DbType.Byte, "tinyint", "5")]
    [DataRow(nameof(SqlBoolean), DbType.Boolean, "bit", "True")]
    [DataRow(nameof(SqlString), DbType.String, "nvarchar", "héł")]
    [DataRow("SqlString.Null", DbType.String, "nvarchar", "NULL")]
    [DataRow(nameof(SqlDecimal), DbType.Decimal, "decimal", "12.345")]
    [DataRow(nameof(SqlMoney), DbType.Currency, "money", "1.5000")]
    [DataRow(nameof(SqlDouble), DbType.Double, "float", "1.5")]
    [DataRow(nameof(SqlDateTime), DbType.DateTime, "datetime", "2024-02-03T04:05:06")]
    [DataRow(nameof(SqlGuid), DbType.Guid, "uniqueidentifier", "00000001-0002-0003-0405-060708090a0b")]
    [DataRow(nameof(SqlBinary), DbType.Binary, "varbinary", "0x010203")]
    [DataRow(nameof(SqlBytes), DbType.Binary, "varbinary", "0x01020304")]
    [DataRow(nameof(SqlChars), DbType.String, "nvarchar", "abc")]
    [DataRow(nameof(SqlXml), DbType.Xml, "xml", "<a><b /></a>")]
    [DataRow(nameof(Stream), DbType.Binary, "varbinary", "0x0102030405")]
    [DataRow("a stream part way", DbType.Binary, "varbinary", "0x030405")]
    [DataRow("a long stream", DbType.Binary, "varbinary", "9000 bytes")]
    [DataRow(nameof(TextReader), DbType.String, "nvarchar", "héł")]
    [DataRow("a long reader", DbType.String, "nvarchar", "5000 characters")]
    [DataRow(nameof(XmlReader), DbType.Xml, "xml", "<a x=\"1\"><b />t</a>")]
    [DataRow("enum", DbType.Int32, "int", "5")]
    [DataRow("char", DbType.String, "nvarchar", "x")]
    [DataRow("char[]", DbType.String, "nvarchar", "abc")]
    public void Parameter_InfersItsType(string value, DbType inferred, string type, string shown)
    {
        using var command = new Simulation().CreateOpenConnection().CreateCommand("select @p");
        AreEqual(inferred, Add(command, Value(value)).DbType);
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(type, reader.GetDataTypeName(0));
        AreEqual(shown, Show(reader.GetValue(0)));
    }

    [TestMethod]
    [DataRow(nameof(SqlString), DbType.AnsiString, 0, "hél")]
    [DataRow(nameof(SqlString), DbType.String, 2, "hé")]
    [DataRow("string", DbType.String, 2, "he")]
    [DataRow("byte[]", DbType.Binary, 3, "0x010203")]
    [DataRow(nameof(Stream), DbType.Binary, 3, "0x010203")]
    [DataRow(nameof(TextReader), DbType.String, 2, "hé")]
    [DataRow(nameof(XmlReader), DbType.String, 0, "<a x=\"1\"><b />t</a>")]
    [DataRow(nameof(SqlXml), DbType.String, 0, "<a><b /></a>")]
    [DataRow("enum", DbType.String, 0, "Friday")]
    [DataRow("enum", DbType.Boolean, 0, "True")]
    [DataRow("int", DbType.String, 0, "5")]
    [DataRow("a number's text", DbType.Int32, 0, "5")]
    [DataRow("a date's text", DbType.DateTime2, 0, "2024-02-03T00:00:00")]
    [DataRow("char", DbType.Int32, 0, "120")]
    [DataRow("string", DbType.StringFixedLength, 7, "hello  ")]
    [DataRow("string", DbType.AnsiStringFixedLength, 0, "hello")]
    [DataRow("SqlInt32.Null", DbType.Guid, 0, "NULL")]
    [DataRow(nameof(SqlInt32), DbType.Object, 0, "5")]
    [DataRow(nameof(SqlString), DbType.Object, 0, "héł")]
    [DataRow("byte[]", DbType.Object, 0, "0x01020304")]
    [DataRow("decimal", DbType.Object, 0, "12.345")]
    [DataRow(nameof(SqlChars), DbType.Object, 0, "NULL")]
    public void Parameter_ConvertsToItsType(string value, DbType type, int size, string shown)
    {
        using var command = new Simulation().CreateOpenConnection().CreateCommand("select @p");
        _ = Add(command, Value(value), type, size);
        AreEqual(shown, Show(command.ExecuteScalar()!));
    }

    [TestMethod]
    [DataRow(nameof(SqlInt32), DbType.Int64, "Failed to convert parameter value from a SqlInt32 to a Int64.")]
    [DataRow(nameof(SqlDateTime), DbType.DateTime2, "Failed to convert parameter value from a SqlDateTime to a DateTime.")]
    [DataRow(nameof(SqlMoney), DbType.Decimal, "Failed to convert parameter value from a SqlMoney to a Decimal.")]
    [DataRow(nameof(Stream), DbType.String, "Failed to convert parameter value from a MemoryStream to a String.")]
    [DataRow(nameof(TextReader), DbType.Binary, "Failed to convert parameter value from a StringReader to a Byte[].")]
    [DataRow("string", DbType.Binary, "Failed to convert parameter value from a String to a Byte[].")]
    [DataRow("char", DbType.Decimal, "Failed to convert parameter value from a Char to a Decimal.")]
    [DataRow("Uri", DbType.String, "Failed to convert parameter value from a Uri to a String.")]
    public void Parameter_RefusesWhatDoesNotConvert(string value, DbType type, string message)
    {
        using var command = new Simulation().CreateOpenConnection().CreateCommand("select @p");
        _ = Add(command, Value(value), type);
        AreEqual(message, Throws<InvalidCastException>(command.ExecuteScalar).Message);
    }

    [TestMethod]
    public void Parameter_RefusesTextThatIsNoNumber()
    {
        using var command = new Simulation().CreateOpenConnection().CreateCommand("select @p");
        _ = Add(command, "hello", DbType.Int32);
        AreEqual("Failed to convert parameter value from a String to a Int32.", Throws<FormatException>(command.ExecuteScalar).Message);
        AreEqual("No mapping exists from DbType UInt32 to a known SqlDbType.", Throws<ArgumentException>(() => command.CreateParameter().DbType = DbType.UInt32).Message);
        AreEqual(ParameterDirection.Input, command.CreateParameter().Direction);
    }

    /// <summary>A reader's text for an <c>xml</c> parameter goes to the server without its encoding, which its parser refuses, where an <see cref="XmlReader"/>'s or a string's is taken.</summary>
    [TestMethod]
    public void Parameter_XmlFromATextReader_IsMsg9420()
    {
        using var command = new Simulation().CreateOpenConnection().CreateCommand("select @p");
        _ = Add(command, new StringReader("<a/>"), DbType.Xml);
        AreEqual(9420, Throws<SimulatedSqlException>(command.ExecuteScalar).Number);
    }

    /// <summary>A stream is read from where it stands, once an execution, and left at its end, in a procedure's call as in a batch.</summary>
    [TestMethod]
    [DataRow(CommandType.Text, "insert t values (@p)")]
    [DataRow(CommandType.StoredProcedure, "keep")]
    public void Parameter_ReadsItsStreamOnce(CommandType type, string text)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (id int identity, v varbinary(max))", "create procedure keep @p varbinary(max) as insert t values (@p)");
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand(text);
        command.CommandType = type;
        var stream = new MemoryStream([1, 2, 3, 4]) { Position = 1 };
        _ = Add(command, stream);
        AreEqual(1, command.ExecuteNonQuery());
        AreEqual(4, stream.Position);
        AreEqual(1, command.ExecuteNonQuery());
        AreEqual("0x020304,0x", simulation.ExecuteScalar("select string_agg(convert(varchar(20), v, 1), ',') within group (order by id) from t"));
    }

    [TestMethod]
    public void OutputParameter_KeepsTheFormItWasGiven()
    {
        using var command = new Simulation().CreateOpenConnection().CreateCommand("set @p = @p + N'!'");
        var parameter = Add(command, new SqlString("a"));
        parameter.Direction = ParameterDirection.InputOutput;
        _ = command.ExecuteNonQuery();
        AreEqual("a!", ((SqlString)parameter.Value!).Value);
        parameter.Value = "b";
        _ = command.ExecuteNonQuery();
        AreEqual("b!", parameter.Value);
        parameter.Value = SqlString.Null;
        _ = command.ExecuteNonQuery();
        AreEqual(SqlString.Null, parameter.Value);
    }

    private static DbDataReader Read(string type, string value)
    {
        var reader = new Simulation().CreateOpenConnection().CreateCommand($"select cast({value} as {type}) as c").ExecuteReader();
        IsTrue(reader.Read());
        return reader;
    }

    [TestMethod]
    [DataRow("int", "5", typeof(SqlInt32), "5")]
    [DataRow("bigint", "5", typeof(SqlInt64), "5")]
    [DataRow("bit", "1", typeof(SqlBoolean), "True")]
    [DataRow("decimal(38,3)", "12345678901234567890123456789012345.678", typeof(SqlDecimal), "12345678901234567890123456789012345.678")]
    [DataRow("money", "1.5", typeof(SqlMoney), "1.5000")]
    [DataRow("float", "1.5", typeof(SqlDouble), "1.5")]
    [DataRow("char(4)", "'ab'", typeof(SqlString), "ab  ")]
    [DataRow("uniqueidentifier", "'00000001-0002-0003-0405-060708090a0b'", typeof(SqlGuid), "00000001-0002-0003-0405-060708090a0b")]
    [DataRow("sql_variant", "5", typeof(SqlInt32), "5")]
    [DataRow("nvarchar(9)", "null", typeof(SqlString), "Null")]
    [DataRow("varbinary(9)", "null", typeof(SqlBinary), "Null")]
    [DataRow("xml", "null", typeof(SqlXml), "Null")]
    public void ProviderSpecificValue_IsTheSqlTypesOne(string type, string value, Type provider, string shown)
    {
        using var reader = Read(type, value);
        var read = reader.GetProviderSpecificValue(0);
        AreEqual(provider, read.GetType());
        AreEqual(shown, read switch { INullable { IsNull: true } => "Null", SqlMoney money => Show(money.Value), SqlDouble number => Show(number.Value), _ => read.ToString() });
        AreEqual(type == "sql_variant" ? typeof(object) : provider, reader.GetProviderSpecificFieldType(0));
        var values = new object[1];
        AreEqual(1, reader.GetProviderSpecificValues(values));
        AreEqual(provider, values[0].GetType());
    }

    [TestMethod]
    public void GetFieldValue_ReadsSqlTypesStreamsAndReaders()
    {
        using (var number = Read("int", "5"))
        {
            AreEqual(new SqlInt32(5), number.GetFieldValue<SqlInt32>(0));
            AreEqual(new SqlInt32(5), number.GetFieldValue<INullable>(0));
            AreEqual("Unable to cast object of type 'System.Data.SqlTypes.SqlInt32' to type 'System.Data.SqlTypes.SqlString'.", Throws<InvalidCastException>(() => number.GetFieldValue<SqlString>(0)).Message);
            AreEqual("Invalid attempt to GetStream on column 'c'. The GetStream function can only be used on columns of type Binary, Image, Udt or VarBinary.", Throws<InvalidCastException>(() => number.GetFieldValue<Stream>(0)).Message);
            AreEqual("Invalid attempt to GetTextReader on column 'c'. The GetTextReader function can only be used on columns of type Char, NChar, NText, NVarChar, Text or VarChar.", Throws<InvalidCastException>(() => number.GetTextReader(0)).Message);
            AreEqual("Invalid attempt to GetXmlReader on column 'c'. The GetXmlReader function can only be used on columns of type Xml.", Throws<InvalidCastException>(() => number.GetFieldValue<XmlReader>(0)).Message);
        }
        using (var bytes = Read("varbinary(max)", "0x0102"))
        using (var copy = new MemoryStream())
        {
            bytes.GetFieldValue<Stream>(0).CopyTo(copy);
            AreEqual("0102", Convert.ToHexString(copy.ToArray()));
        }
        using (var text = Read("nvarchar(max)", "N'ał'"))
            AreEqual("ał", text.GetFieldValue<TextReader>(0).ReadToEnd());
        using (var none = Read("nvarchar(max)", "null"))
            AreEqual("", none.GetTextReader(0).ReadToEnd());
        using var xml = Read("xml", "'<a x=\"1\"><b/></a>'");
        using var document = xml.GetFieldValue<XmlReader>(0);
        IsTrue(document.Read());
        AreEqual("<a x=\"1\"><b /></a>", document.ReadOuterXml());
        AreEqual("<a x=\"1\"><b /></a>", xml.GetFieldValue<SqlXml>(0).Value);
        AreEqual("<a x=\"1\"><b /></a>", xml.GetFieldValue<SqlString>(0).Value);
    }

    /// <summary>A NULL read as anything but <see cref="object"/>, a nullable type among them, is refused as NULL, not as a cast of it.</summary>
    [TestMethod]
    public void GetFieldValue_OfNull()
    {
        using var reader = Read("int", "null");
        _ = Throws<SqlNullValueException>(() => reader.GetFieldValue<int>(0));
        _ = Throws<SqlNullValueException>(() => reader.GetFieldValue<int?>(0));
        _ = Throws<SqlNullValueException>(() => reader.GetFieldValue<string>(0));
        AreEqual(DBNull.Value, reader.GetFieldValue<object>(0));
        IsTrue(reader.GetFieldValue<SqlInt32>(0).IsNull);
    }

    [TestMethod]
    public void TypedGetter_OfAnotherType_IsAnInvalidCast()
    {
        using var reader = Read("bigint", "5");
        AreEqual("Unable to cast object of type 'System.Int64' to type 'System.Int32'.", Throws<InvalidCastException>(() => reader.GetInt32(0)).Message);
        AreEqual("Unable to cast object of type 'System.Int64' to type 'System.String'.", Throws<InvalidCastException>(() => reader.GetString(0)).Message);
        AreEqual("Unable to cast object of type 'System.Int64' to type 'System.Boolean'.", Throws<InvalidCastException>(() => reader.GetBoolean(0)).Message);
        AreEqual("Unable to cast object of type 'System.Int64' to type 'System.DateTime'.", Throws<InvalidCastException>(() => reader.GetDateTime(0)).Message);
        AreEqual("Invalid attempt to GetBytes on column 'c'.  The GetBytes function can only be used on columns of type Text, NText, or Image.", Throws<InvalidCastException>(() => reader.GetBytes(0, 0, null, 0, 0)).Message);
        AreEqual("Unable to cast object of type 'System.Data.SqlTypes.SqlInt64' to type 'System.Data.SqlTypes.SqlString'.", Throws<InvalidCastException>(() => reader.GetChars(0, 0, null, 0, 0)).Message);
        using var variant = Read("sql_variant", "5");
        AreEqual(5, variant.GetInt32(0));
    }

    [TestMethod]
    [DataRow("nvarchar(max)", "N'ał'", "61004201")]
    [DataRow("varchar(max)", "'ab'", "6162")]
    [DataRow("json", "'{\"a\":1}'", "7B2261223A317D")]
    public void GetBytes_OfWholeText_AreItsOwn(string type, string value, string bytes)
    {
        using var reader = Read(type, value);
        var buffer = new byte[16];
        AreEqual(bytes, Convert.ToHexString(buffer, 0, (int)reader.GetBytes(0, 0, buffer, 0, 16)));
    }
}
