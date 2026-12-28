using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Which CLR types a routine may declare for each T-SQL type, and how values
/// cross between them (probed 2026-12-28 against SQL Server 2025 over every
/// pair, as parameters, return values, OUTPUT parameters and columns).
/// </summary>
[TestClass]
public sealed class ClrSignatureTests
{
    private static readonly string[] ClrTypes =
    [
        "bool", "byte", "sbyte", "short", "ushort", "int", "uint", "long", "float", "double", "decimal", "char", "string", "object", "byte[]", "char[]",
        "DateTime", "DateTimeOffset", "TimeSpan", "Guid", "bool?", "byte?", "short?", "int?", "long?", "float?", "double?", "decimal?", "DateTime?",
        "DateTimeOffset?", "TimeSpan?", "Guid?", "SqlChars", "SqlBytes", "SqlString", "SqlBinary", "SqlInt32", "SqlDecimal", "SqlMoney", "SqlDateTime",
        "SqlGuid", "SqlXml", "SqlByte", "SqlInt16", "SqlInt64", "SqlSingle", "SqlDouble", "SqlBoolean",
    ];

    private static string Id(string clrType) => clrType.Replace("[]", "Array", StringComparison.Ordinal).Replace("?", "Nullable", StringComparison.Ordinal);

    private static readonly Lazy<string> assembly = new(() => ClrAssemblyFixture.HexLiteral(ClrFrameworkFixture.Compile("signatures", $$"""
        using System; using System.Collections; using System.Data.SqlTypes; using Microsoft.SqlServer.Server;
        [Serializable] [SqlUserDefinedAggregate(Format.Native)]
        public struct Lengths
        {
            int n;
            public void Init() { n = 0; }
            public void Accumulate(int a, string s) { n += a + (s == null ? 100 : s.Length); }
            public void Merge(Lengths other) { n += other.n; }
            public int Terminate() { return n; }
        }
        public class E
        {
            {{string.Concat(ClrTypes.Select(static type => $$"""
            [SqlFunction] public static {{type}} Echo_{{Id(type)}}({{type}} x) { return x; }
            [SqlFunction] public static int In_{{Id(type)}}({{type}} x) { return 1; }
            [SqlFunction] public static {{type}} Out_{{Id(type)}}() { return default({{type}}); }
            [SqlFunction(FillRowMethodName = "Fill_{{Id(type)}}")] public static IEnumerable Rows_{{Id(type)}}() { return new int[1]; }
            public static void Fill_{{Id(type)}}(object o, out {{type}} x) { x = default({{type}}); }

            """))}}
            [SqlFunction] public static string Long(int n) { return new string('x', n); }
            [SqlFunction] public static SqlChars LongChars(int n) { return new SqlChars(new string('x', n)); }
            [SqlFunction] public static byte[] LongBytes(int n) { return new byte[n]; }
            [SqlFunction] public static SqlBytes LongSqlBytes(int n) { return new SqlBytes(new byte[n]); }
            [SqlFunction] public static SqlChars NullChars(int n) { return null; }
            [SqlFunction] public static decimal Third(int n) { return 1.23956789m * n; }
            [SqlFunction] public static DateTime Moment(int n) { return new DateTime(n, 1, 2, 23, 59, 59, 999).AddTicks(5000); }
            [SqlFunction] public static TimeSpan Span(int n) { return new TimeSpan(n, 23, 59, 59, 999).Add(new TimeSpan(5000)); }
            [SqlFunction] public static string Kind(object o) { return o == null ? "null" : o.GetType().Name; }
            [SqlFunction] public static string Bytes(SqlBytes b) { return b == null ? "null" : b.IsNull ? "Null" : b.Storage + " " + b.Length + " " + b.MaxLength; }
            [SqlFunction] public static object Any(int n)
            {
                switch (n)
                {
                    case 0: return null;
                    case 1: return 1;
                    case 2: return "s";
                    case 3: return 1.5m;
                    case 4: return new DateTime(2024, 1, 2);
                    case 5: return new byte[] { 1 };
                    case 6: return 'c';
                    case 7: return SqlInt32.Null;
                    case 8: return (sbyte)1;
                    case 9: return new Version(1, 2);
                    case 10: return new string('x', 5000);
                    default: return new DateTime(1700, 1, 1);
                }
            }
            [SqlProcedure] public static void Outputs(int a, ref string s, out int o, ref int? n, ref decimal d)
            {
                o = a * 2; s = s + "!"; n = n == null ? 5 : (int?)null; d += 1;
            }
        }
        """)));

    private static Simulation Seeded()
    {
        var simulation = ClrAssemblyFixture.TrustingSimulation();
        _ = simulation.ExecuteNonQuery($"create assembly sig from {assembly.Value}");
        return simulation;
    }

    /// <summary>What binds as a parameter, with what doesn't as a return value and, after a slash, as a column; nothing else binds.</summary>
    [TestMethod]
    [DataRow("bit", "bool bool? SqlBoolean")]
    [DataRow("tinyint", "byte byte? SqlByte")]
    [DataRow("smallint", "short short? SqlInt16")]
    [DataRow("int", "int int? SqlInt32")]
    [DataRow("bigint", "long long? SqlInt64")]
    [DataRow("real", "float float? SqlSingle")]
    [DataRow("float", "double double? SqlDouble")]
    [DataRow("decimal(10,2)", "decimal decimal? SqlDecimal")]
    [DataRow("money", "decimal decimal? SqlMoney", "decimal decimal?", "decimal decimal?")]
    [DataRow("smallmoney", "decimal decimal? SqlMoney", "decimal decimal? SqlMoney", "decimal decimal?")]
    [DataRow("date", "DateTime DateTime?")]
    [DataRow("time(3)", "TimeSpan TimeSpan?")]
    [DataRow("datetime", "DateTime DateTime? SqlDateTime")]
    [DataRow("datetime2(7)", "DateTime DateTime?")]
    [DataRow("smalldatetime", "DateTime DateTime? SqlDateTime", "DateTime DateTime? SqlDateTime", "DateTime DateTime?")]
    [DataRow("datetimeoffset(7)", "DateTimeOffset DateTimeOffset?")]
    [DataRow("uniqueidentifier", "Guid Guid? SqlGuid")]
    [DataRow("nchar(5)", "string char[] SqlChars SqlString")]
    [DataRow("nvarchar(5)", "string char[] SqlChars SqlString")]
    [DataRow("nvarchar(max)", "string char[] SqlChars SqlString")]
    [DataRow("nvarchar(1)", "char string char[] SqlChars SqlString")]
    [DataRow("varbinary(5)", "byte[] SqlBytes SqlBinary")]
    [DataRow("varbinary(max)", "byte[] SqlBytes SqlBinary")]
    [DataRow("xml", "SqlXml")]
    [DataRow("sql_variant", "object")]
    [DataRow("varchar(5)", "", "", null)]
    [DataRow("hierarchyid", "", "", null)]
    public void EachType_BindsItsOwn(string sqlType, string parameters, string notReturned = "", string? notColumns = "")
    {
        var simulation = Seeded();
        using var connection = simulation.CreateOpenConnection();
        bool Creates(string sql, string drop)
        {
            try
            {
                _ = connection.CreateCommand(sql).ExecuteNonQuery();
            }
            catch (SimulatedSqlException refused) when (refused.Number is 6551 or 6552 or 6258)
            {
                return false;
            }
            _ = connection.CreateCommand(drop).ExecuteNonQuery();
            return true;
        }
        static string Except(string all, string some) => string.Join(' ', all.Split(' ').Except(some.Split(' ')));
        string Bound(Func<string, string> create) => string.Join(' ', ClrTypes.Where(type => Creates(create(Id(type)), "drop function f")));
        string InOrder(string types) => string.Join(' ', ClrTypes.Intersect(types.Split(' ')));

        AreEqual(InOrder(parameters), Bound(id => $"create function f(@x {sqlType}) returns int as external name sig.E.In_{id}"));
        AreEqual(InOrder(Except(parameters, notReturned)), Bound(id => $"create function f() returns {sqlType} as external name sig.E.Out_{id}"));
        if (notColumns is not null)
            AreEqual(InOrder(Except(parameters, notColumns)), Bound(id => $"create function f() returns table (x {sqlType}) as external name sig.E.Rows_{id}"));
    }

    [TestMethod]
    [DataRow("int", "int", "70000", "70000")]
    [DataRow("bit", "bool?", "1", "1")]
    [DataRow("float", "double", "2.25", "2.25")]
    [DataRow("decimal(10,2)", "decimal", "12.34", "12.34")]
    [DataRow("date", "DateTime", "'2024-02-29'", "2024-02-29")]
    [DataRow("time(3)", "TimeSpan", "'12:34:56.789'", "12:34:56.789")]
    [DataRow("datetime2(7)", "DateTime?", "'2024-02-29 12:34:56.7891234'", "2024-02-29 12:34:56.7891234")]
    [DataRow("datetimeoffset(7)", "DateTimeOffset", "'2024-02-29 12:34:56.7891234 +02:00'", "2024-02-29 12:34:56.7891234 +02:00")]
    [DataRow("uniqueidentifier", "Guid", "'6F9619FF-8B86-D011-B42D-00C04FC964FF'", "6F9619FF-8B86-D011-B42D-00C04FC964FF")]
    [DataRow("nvarchar(5)", "string", "N'aé'", "aé")]
    [DataRow("nchar(5)", "char[]", "N'aé'", "aé   ")]
    [DataRow("nvarchar(max)", "SqlChars", "N'aé'", "aé")]
    [DataRow("nvarchar(1)", "char", "N'é'", "é")]
    [DataRow("varbinary(max)", "SqlBytes", "0x4142", "AB")]
    [DataRow("varbinary(5)", "byte[]", "0x4142", "AB")]
    [DataRow("sql_variant", "object", "cast(7 as smallint)", "7")]
    public void Values_CrossBothWays(string sqlType, string clrType, string value, string text)
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery($"create function f(@x {sqlType}) returns {sqlType} as external name sig.E.Echo_{Id(clrType)}");
        AreEqual(text, simulation.ExecuteScalar($"select convert(varchar(60), dbo.f({value}))"));
        if (clrType is "string" or "char[]" or "byte[]" or "object" || clrType.EndsWith('?') || clrType.StartsWith("Sql", StringComparison.Ordinal))
            AreEqual(DBNull.Value, simulation.ExecuteScalar("select dbo.f(null)"));
        else
            AreEqual("'f' failed because parameter 1 is not allowed to be null.", simulation.AssertSqlError("select dbo.f(null)", 6569).Message);
    }

    /// <summary>.NET's decimal holds 96 bits of an exact numeric's 128: the rest go without a word, and a scale past 28 is refused.</summary>
    [TestMethod]
    public void Decimal_TakesWhatItCanHold()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "create function f(@x decimal(38,0)) returns decimal(38,0) as external name sig.E.Echo_decimal",
            "create function g(@x decimal(38,30)) returns decimal(38,30) as external name sig.E.Echo_decimal");
        AreEqual("28016574778770235489068777471", simulation.ExecuteScalar("select convert(varchar(60), dbo.f(99999999999999999999999999999999999999))"));
        Contains("Decimal's scale value must be between 0 and 28, inclusive.", simulation.AssertSqlError("select dbo.g(1.5)", 6522).Message);
    }

    [TestMethod]
    [DataRow("nvarchar(5)", "Long", "5", "xxxxx")]
    [DataRow("nchar(5)", "Long", "3", "xxx  ")]
    [DataRow("nvarchar(5)", "Long", "6", "System.Data.SqlServer.TruncationException: Trying to convert return value or output parameter of size 12 bytes to a T-SQL type with a smaller size limit of 10 bytes.")]
    [DataRow("nchar(5)", "LongChars", "6", "at System.Data.SqlServer.Internal.CXVariantBase.RgCharToWSTR(")]
    [DataRow("varbinary(5)", "LongBytes", "6", "of size 6 bytes to a T-SQL type with a smaller size limit of 5 bytes.")]
    [DataRow("varbinary(max)", "LongBytes", "0", "")]
    [DataRow("varbinary(max)", "LongSqlBytes", "0", null)]
    [DataRow("nvarchar(max)", "NullChars", "0", null)]
    [DataRow("nvarchar(5)", "NullChars", "0", "System.NullReferenceException: Object reference not set to an instance of an object.")]
    [DataRow("decimal(5,2)", "Third", "1", "1.24")]
    [DataRow("decimal(5,2)", "Third", "1000", "System.Data.SqlTypes.SqlTruncateException: Numeric arithmetic causes truncation.")]
    [DataRow("datetime2(3)", "Moment", "2024", "2024-01-03 00:00:00.000")]
    [DataRow("date", "Moment", "2024", "2024-01-02")]
    [DataRow("datetime", "Moment", "1700", "SqlDateTime overflow. Must be between 1/1/1753 12:00:00 AM and 12/31/9999 11:59:59 PM.")]
    [DataRow("time(3)", "Span", "0", "23:59:59.999")]
    [DataRow("time(3)", "Span", "1", "System.OverflowException: Arithmetic operation resulted in an overflow.")]
    public void Results_FitTheirDeclaredType(string sqlType, string method, string argument, string? expected)
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery($"create function f(@x int) returns {sqlType} as external name sig.E.{method}");
        object? actual;
        try
        {
            actual = simulation.ExecuteScalar($"select convert(varchar(60), dbo.f({argument}))");
        }
        catch (DbException refused)
        {
            Contains(expected!, refused.Message);
            return;
        }
        AreEqual((object?)expected ?? DBNull.Value, actual);
    }

    /// <summary>What a <c>sql_variant</c> parameter hands an <c>object</c>.</summary>
    [TestMethod]
    [DataRow("1", "SqlInt32")]
    [DataRow("'a'", "SqlString")]
    [DataRow("0x01", "SqlBytes")]
    [DataRow("1.5", "SqlDecimal")]
    [DataRow("cast('2024-01-01' as date)", "DateTime")]
    [DataRow("cast('2024-01-01' as datetime)", "SqlDateTime")]
    [DataRow("cast('01:00' as time)", "TimeSpan")]
    [DataRow("null", "DBNull")]
    public void Variant_ArrivesAsItsBaseType(string value, string kind)
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery("create function f(@x sql_variant) returns nvarchar(100) as external name sig.E.Kind");
        AreEqual(kind, simulation.ExecuteScalar($"select dbo.f({value})"));
    }

    [TestMethod]
    [DataRow(0, null)]
    [DataRow(1, "int 1")]
    [DataRow(2, "nvarchar s")]
    [DataRow(3, "numeric 1.5")]
    [DataRow(4, "datetime Jan  2 2024 12:00AM")]
    [DataRow(5, "varbinary \u0001")]
    [DataRow(6, "nvarchar c")]
    [DataRow(7, "System.Data.SqlTypes.SqlNullValueException: Data is Null.")]
    [DataRow(8, "System.ArgumentException: The parameter data type of SByte is invalid.")]
    [DataRow(9, "No mapping exists from object type System.Version to a known managed provider native type.")]
    [DataRow(10, "of size 10000 bytes to a T-SQL type with a smaller size limit of 8000 bytes.")]
    [DataRow(11, "SqlDateTime overflow.")]
    public void Object_BecomesAVariant(int which, string? expected)
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery("create function f(@x int) returns sql_variant as external name sig.E.[Any]");
        object? actual;
        try
        {
            actual = simulation.ExecuteScalar($"declare @v sql_variant = dbo.f({which}); select convert(varchar(20), sql_variant_property(@v, 'BaseType')) + ' ' + convert(varchar(60), @v)");
        }
        catch (DbException refused)
        {
            Contains(expected!, refused.Message);
            return;
        }
        AreEqual((object?)expected ?? DBNull.Value, actual);
    }

    /// <summary>A max value arrives as a stream, a bounded one in a buffer.</summary>
    [TestMethod]
    public void SqlBytes_TellsAMaxValueApart()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "create function f(@x varbinary(max)) returns nvarchar(100) as external name sig.E.Bytes",
            "create function g(@x varbinary(10)) returns nvarchar(100) as external name sig.E.Bytes");
        AreEqual("Stream 2 -1 Null Buffer 2 2 Null", simulation.ExecuteScalar("select concat_ws(' ', dbo.f(0x0102), dbo.f(null), dbo.g(0x0102), dbo.g(null))"));
    }

    /// <summary>What an <c>out</c> parameter is called with never reaches the routine; NULL to a <c>ref</c> one of a value type is Msg 6569 naming its place.</summary>
    [TestMethod]
    public void OutputParameters_ComeBack()
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery("create procedure p @a int, @s nvarchar(5) output, @o int output, @n int output, @d decimal(10,2) output as external name sig.E.Outputs");
        const string Call = "declare @s nvarchar(5) = {0}, @o int, @n int = {1}, @d decimal(10,2) = {2}; exec p 4, @s output, @o output, @n output, @d output; select concat_ws(' ', @s, @o, isnull(convert(varchar(9), @n), '-'), @d)";
        static string Of(string s, string n, string d) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Call, s, n, d);
        AreEqual("ab! 8 5 2.50", simulation.ExecuteScalar(Of("N'ab'", "null", "1.5")));
        AreEqual("! 8 - 2.50", simulation.ExecuteScalar(Of("null", "1", "1.5")));
        AreEqual("'p' failed because parameter 5 is not allowed to be null.", simulation.AssertSqlError(Of("null", "1", "null"), 6569).Message);
        Contains("of size 12 bytes to a T-SQL type with a smaller size limit of 10 bytes.", simulation.AssertSqlError(Of("N'abcde'", "1", "1"), 6522).Message);
    }

    [TestMethod]
    public void Aggregate_AccumulatesPlainTypes()
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery("create aggregate a(@a int, @s nvarchar(10)) returns int external name sig.Lengths");
        AreEqual(105, simulation.ExecuteScalar("select dbo.a(x, s) from (values (1, N'ab'), (2, null)) v(x, s)"));
        AreEqual("'a' failed because parameter 1 is not allowed to be null.", simulation.AssertSqlError("select dbo.a(x, s) from (values (1, N'ab'), (null, N'x')) v(x, s)", 6569).Message);
    }
}
