using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The types a CLR user-defined type's members may have, what their arguments
/// convert to, and what a NULL does to them (probed 2026-12-28 against SQL
/// Server 2025).
/// </summary>
[TestClass]
public sealed class ClrTypeMemberArgumentTests
{
    private static readonly Lazy<string> assembly = new(() => ClrAssemblyFixture.HexLiteral(ClrFrameworkFixture.Compile("members", """
        using System; using System.Data.SqlTypes; using System.Globalization; using Microsoft.SqlServer.Server;
        [Serializable] [SqlUserDefinedType(Format.Native)]
        public struct Box : INullable
        {
            int x; bool isNull;
            public bool IsNull { get { return isNull; } }
            public static Box Null { get { Box box = new Box(); box.isNull = true; return box; } }
            public override string ToString() { return isNull ? "none" : x.ToString(CultureInfo.InvariantCulture); }
            public static Box Parse(SqlString s) { Box box = new Box(); box.x = int.Parse(s.Value); return box; }
            public int X { get { return x; } set { x = value; } }
            public SqlDecimal Hundredths { get { return new SqlDecimal(x / 100m); } set { x = value.IsNull ? -1 : (int)(value.Value * 100); } }
            public char C { get { return 'c'; } }
            public char[] Chars { get { return new[] { 'a', 'b' }; } }
            public TimeSpan Span { get { return new TimeSpan(1, 2, 3); } }
            public DateTimeOffset Offset { get { return new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(1)); } }
            public object Variant { get { return 1.5m; } }
            public decimal Tall { get { return 12.5m; } }
            public sbyte Signed { get { return 1; } }
            public double NaN { get { return double.NaN; } }
            public string Exact(SqlDecimal value) { return value.ToString(); }
            public string Plain(decimal value) { return value.ToString(CultureInfo.InvariantCulture); }
            public string Moment(DateTime value) { return value.ToString("s", CultureInfo.InvariantCulture); }
            public string Who(Guid value) { return value.ToString(); }
            public int Count(int value) { return value; }
            public int Narrow(ushort value) { return value; }
            public SqlInt32 Sum(SqlInt32 a, SqlInt32 b) { return (a.IsNull ? -1 : a.Value) + (b.IsNull ? -1 : b.Value); }
            [SqlMethod(OnNullCall = false)] public SqlInt32 SumOf(SqlInt32 a, SqlInt32 b) { return Sum(a, b); }
            [SqlMethod(OnNullCall = false)] public static SqlInt32 Same(SqlInt32 a) { return a.IsNull ? -1 : a.Value; }
            [SqlMethod(InvokeIfReceiverIsNull = true)] public string Describe() { return "box " + ToString(); }
            public string Text { [SqlMethod(InvokeIfReceiverIsNull = true)] get { return "text " + ToString(); } }
            [SqlMethod(IsMutator = true)] public void Put(SqlInt32 value) { x = value.IsNull ? -5 : value.Value; }
            [SqlMethod(IsMutator = true, OnNullCall = false)] public void PutValue(SqlInt32 value) { x = value.Value; }
            [SqlMethod(IsMutator = true)] public void Empty() { isNull = true; }
        }
        public static class F
        {
            [SqlFunction] public static SqlInt32 Sum(SqlInt32 a, SqlInt32 b) { return (a.IsNull ? -1 : a.Value) + (b.IsNull ? -1 : b.Value); }
            [SqlFunction] public static double NaN() { return double.NaN; }
            [SqlFunction] public static char? Letter(char? c) { return c; }
            [SqlFunction] public static object Empty(int n) { return n == 0 ? (object)"" : new byte[0]; }
            [SqlProcedure] public static void Take(int a) { }
        }
        """)));

    private static Simulation Seeded()
    {
        var simulation = ClrAssemblyFixture.TrustingSimulation();
        simulation.ExecuteBatches(
            $"create assembly boxes from {assembly.Value}",
            "create type Box external name boxes.Box",
            "create function Total(@a int, @b int) returns int as external name boxes.F.Sum",
            "create function TotalOf(@a int, @b int) returns int with returns null on null input as external name boxes.F.Sum",
            "create function Preset(@a int = 7, @b int = 9) returns int as external name boxes.F.Sum",
            "create function NaN() returns float as external name boxes.F.NaN",
            "create function Letter(@c nchar(1)) returns nchar(1) as external name boxes.F.Letter",
            "create function Nothing(@n int) returns sql_variant as external name boxes.F.Empty",
            "create procedure Take @a int as external name boxes.F.Take");
        return simulation;
    }

    [TestMethod]
    [DataRow("C", "nchar", (short)2, (byte)0, (byte)0, "c")]
    [DataRow("Chars", "nvarchar", (short)8000, (byte)0, (byte)0, "ab")]
    [DataRow("Span", "time", (short)5, (byte)16, (byte)7, "01:02:03.0000000")]
    [DataRow("Offset", "datetimeoffset", (short)10, (byte)34, (byte)7, "2024-01-02 03:04:05.0000000 +01:00")]
    [DataRow("Variant", "sql_variant", (short)8016, (byte)0, (byte)0, "1.5")]
    [DataRow("Tall", "decimal", (short)17, (byte)38, (byte)0, "13")]
    [DataRow("Text", "nvarchar", (short)8000, (byte)0, (byte)0, "text 3")]
    public void Member_ReadsAsItsType(string member, string type, short length, byte precision, byte scale, string text)
    {
        using var reader = Seeded().ExecuteReader($"""
            declare @b Box = '3'; select @b.{member} as c into #t;
            select t.name, c.max_length, c.precision, c.scale, (select cast(c as nvarchar(50)) from #t)
            from tempdb.sys.columns c join sys.types t on t.user_type_id = c.user_type_id where object_id = object_id('tempdb..#t')
            """);
        IsTrue(reader.Read());
        AreEqual((type, length, precision, scale, text), (reader.GetString(0), reader.GetInt16(1), reader.GetByte(2), reader.GetByte(3), reader.GetString(4)));
    }

    [TestMethod]
    [DataRow("@b.Exact(cast(1.5 as numeric(5, 2)))", "1.50")]
    [DataRow("@b.Exact(cast(1.5 as decimal(38, 10)))", "1.5000000000")]
    [DataRow("@b.Exact(cast(1.5 as money))", "1.5000")]
    [DataRow("@b.Exact(1.5e0)", "2")]
    [DataRow("@b.Exact('5')", "5")]
    [DataRow("@b.Exact(null)", "Null")]
    [DataRow("@b.Plain(cast(1.5 as smallmoney))", "1.5000")]
    [DataRow("@b.Moment(cast('2024-01-02' as date))", "2024-01-02T00:00:00")]
    [DataRow("@b.Moment(cast('2024-01-02 03:04' as smalldatetime))", "2024-01-02T03:04:00")]
    [DataRow("cast(@b.Count('5') as varchar(9))", "5")]
    public void Argument_ConvertsAsRealDoes(string call, string expected)
        => AreEqual(expected, Seeded().ExecuteScalar($"declare @b Box = '3'; select {call}"));

    [TestMethod]
    [DataRow("select @b.Plain(5)", 206, "Operand type clash: int is incompatible with System.Decimal")]
    [DataRow("select @b.Plain(null)", 6569, "'Box::Plain' failed because parameter 1 is not allowed to be null.")]
    [DataRow("select @b.Moment('2024-01-02')", 206, "Operand type clash: varchar is incompatible with System.DateTime")]
    [DataRow("select @b.Who('6F9619FF-8B86-D011-B42D-00C04FC964FF')", 206, "Operand type clash: varchar is incompatible with System.Guid")]
    [DataRow("select @b.Count(getdate())", 257, "Implicit conversion from data type datetime to int is not allowed. Use the CONVERT function to run this query.")]
    [DataRow("select @b.Narrow(1)", 6564, "The method 'Narrow' in class 'Box' in assembly 'members' has some invalid parameter declaration for parameter number 1.")]
    [DataRow("select @b.Signed", 6563, "Method, property or field 'Signed' in class 'Box' in assembly 'members' has invalid return type.")]
    [DataRow("set @b.X = null", 6569, "'Box' failed because parameter 1 is not allowed to be null.")]
    [DataRow("set @b.X = getdate()", 257, "Implicit conversion from data type datetime to int is not allowed. Use the CONVERT function to run this query.")]
    [DataRow("set @b.PutValue(null)", 5303, "The result of applying mutator 'PutValue' on CLR type '@b' cannot be a null value.")]
    [DataRow("set @b.Empty()", 5303, "The result of applying mutator 'Empty' on CLR type '@b' cannot be a null value.")]
    [DataRow("select dbo.Total(getdate(), 1)", 257, "Implicit conversion from data type datetime to int is not allowed. Use the CONVERT function to run this query.")]
    public void Refused(string statement, int number, string message)
        => Seeded().AssertSqlError($"declare @b Box = '3'; {statement}", number, message);

    [TestMethod]
    [DataRow("@b.Sum(null, 2)", 1)]
    [DataRow("@b.SumOf(1, 2)", 3)]
    [DataRow("@b.SumOf(null, 2)", null)]
    [DataRow("Box::Same(null)", null)]
    [DataRow("@b.Describe()", "box 3")]
    [DataRow("@none.Describe()", "box none")]
    [DataRow("@none.Text", "text none")]
    [DataRow("@none.X", null)]
    [DataRow("@none.Sum(1, 2)", null)]
    [DataRow("dbo.Total(null, 2)", 1)]
    [DataRow("dbo.TotalOf(1, 2)", 3)]
    [DataRow("dbo.TotalOf(1, null)", null)]
    [DataRow("dbo.Preset(default, default)", 16)]
    [DataRow("dbo.Preset(1, default)", 10)]
    [DataRow("dbo.Letter(null)", null)]
    [DataRow("dbo.Letter(N'x')", "x")]
    public void Null_ReachesWhatAsksForIt(string call, object? expected)
        => AreEqual(expected ?? DBNull.Value, Seeded().ExecuteScalar($"declare @b Box = '3', @none Box; select {call}"));

    [TestMethod]
    [DataRow("set @b.Hundredths = 1.57", 157)]
    [DataRow("set @b.Hundredths = cast(1.57 as money)", 157)]
    [DataRow("set @b.Hundredths = 1.57e0", 200)]
    [DataRow("set @b.Hundredths = null", -1)]
    [DataRow("set @b.Put(null)", -5)]
    [DataRow("set @b.PutValue(4)", 4)]
    public void Mutation_AssignsWhatItIsGiven(string mutation, int expected)
        => AreEqual(expected, Seeded().ExecuteScalar($"declare @b Box = '3'; {mutation}; select @b.X"));

    [TestMethod]
    public void NotANumber_IsRefused()
    {
        var simulation = Seeded();
        foreach (var statement in (string[])["select dbo.NaN()", "declare @b Box = '3'; select @b.NaN"])
            Contains("System.OverflowException: Arithmetic Overflow.", simulation.AssertSqlError(statement, 6522).Message);
    }

    [TestMethod]
    [DataRow(0, "nvarchar", 2)]
    [DataRow(1, "varbinary", 1)]
    public void EmptyVariant_IsOfOneCharacterOrByte(int which, string type, int length)
        => AreEqual($"{type} {length}", Seeded().ExecuteScalar($"declare @v sql_variant = dbo.Nothing({which}); select concat(cast(sql_variant_property(@v, 'BaseType') as varchar(20)), ' ', cast(sql_variant_property(@v, 'MaxLength') as int))"));

    [TestMethod]
    public void NullOnNullInput_IsInTheCatalog()
        => AreEqual("Letter0NaN0Nothing0Preset0Take0Total0TotalOf1", Seeded().ExecuteScalar("select string_agg(concat(object_name(object_id), null_on_null_input), '') within group (order by object_name(object_id)) from sys.assembly_modules"));
}
