using System.Data;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// End-to-end coverage of the tokenized literal forms ('foo', N'foo',
/// 0xHEX) and the SQL Server semantics they exercise: ANSI trailing-space
/// padding for varchar/nvarchar equality, case-insensitive default collation,
/// accent-sensitive comparison, escape handling for embedded apostrophes, and
/// no-padding equality for varbinary.
/// </summary>
[TestClass]
public class StringLiteralTests
{
    [TestMethod]
    [DataRow("'a' = 'a'", 1)]
    [DataRow("'a' = 'A'", 1)]                  // case-insensitive default collation
    [DataRow("'a' = 'b'", 0)]
    [DataRow("'a' = 'a '", 1)]                 // ANSI trailing-space padding
    [DataRow("'a ' = 'a  '", 1)]
    [DataRow("'' = '   '", 1)]                 // empty equals all-spaces under padding
    [DataRow("'a' = ' a'", 0)]                 // leading spaces are significant
    [DataRow("'café' = 'cafe'", 0)]            // accent-sensitive
    [DataRow("'café' = 'CAFÉ'", 1)]            // accents preserved across case fold
    public void VarcharEquality(string condition, int expectedRows) =>
        HasCount(expectedRows, new Simulation().ExecuteReader($"select 1 where {condition}").EnumerateRecords());

    [TestMethod]
    [DataRow("N'a' = N'A'", 1)]
    [DataRow("N'Bjørn' = N'BJØRN'", 1)]
    [DataRow("N'Bjørn  ' = N'BJØRN'", 1)]
    [DataRow("N'a' = N'b'", 0)]
    public void NVarcharEquality(string condition, int expectedRows) =>
        HasCount(expectedRows, new Simulation().ExecuteReader($"select 1 where {condition}").EnumerateRecords());

    [TestMethod]
    [DataRow("'a' < 'b'", 1)]
    [DataRow("'a' < 'a'", 0)]
    [DataRow("'b' > 'a'", 1)]
    [DataRow("'a' <= 'A   '", 1)]                 // case fold + ANSI padding produce equality, so <= is true
    [DataRow("'a' >= 'A   '", 1)]
    [DataRow("'a' < 'A   '", 0)]                  // ... but strict less-than is false
    [DataRow("'apple' < 'banana'", 1)]
    [DataRow("'banana' > 'apple'", 1)]
    public void VarcharOrdering(string condition, int expectedRows) =>
        HasCount(expectedRows, new Simulation().ExecuteReader($"select 1 where {condition}").EnumerateRecords());

    [TestMethod]
    [DataRow("0x0102 < 0x0103", 1)]
    [DataRow("0x0103 > 0x0102", 1)]
    [DataRow("0x01 < 0x0100", 0)]                 // the shorter side is zero-padded (probed 2026-09-24)
    [DataRow("0x0100 > 0x01", 0)]
    [DataRow("0x01 < 0x0101", 1)]
    [DataRow("0x01 = 0x01", 1)]
    public void VarbinaryOrdering(string condition, int expectedRows) =>
        HasCount(expectedRows, new Simulation().ExecuteReader($"select 1 where {condition}").EnumerateRecords());

    [TestMethod]
    [DataRow("'a' = null", 0)]                    // any comparison with NULL is UNKNOWN, no row
    [DataRow("null = 'a'", 0)]
    [DataRow("null = null", 0)]                   // even NULL = NULL is UNKNOWN
    [DataRow("'' = null", 0)]
    public void NullVsString_AlwaysUnknown(string condition, int expectedRows) =>
        HasCount(expectedRows, new Simulation().ExecuteReader($"select 1 where {condition}").EnumerateRecords());

    [TestMethod]
    [DataRow("0xDEAD = 0xDEAD", 1)]
    [DataRow("0xDEAD = 0xBEEF", 0)]
    [DataRow("0xdead = 0xDEAD", 1)]            // hex digits are case-insensitive in the literal
    [DataRow("0x01 = 0x0100", 1)]              // trailing zero bytes don't count (probed 2026-09-24)
    [DataRow("0x = 0x", 1)]                    // bodiless 0x is the empty varbinary
    [DataRow("0x = 0xAB", 0)]                  // empty != non-empty
    public void VarbinaryEquality(string condition, int expectedRows) =>
        HasCount(expectedRows, new Simulation().ExecuteReader($"select 1 where {condition}").EnumerateRecords());

    [TestMethod]
    public void HexLiteral_OddLengthZeroPadsHighNibble()
    {
        // 0xABC → 0x0ABC (high nibble defaulted to 0, matching SQL Server).
        HasCount(1, new Simulation().ExecuteReader("select 1 where 0xABC = 0x0ABC").EnumerateRecords());
    }

    [TestMethod]
    public void HexLiteral_BarePrefix_IsEmptyVarbinary()
    {
        // SQL Server accepts 0x with no hex body as a zero-length varbinary;
        // the simulator follows.
        var bytes = (byte[])new Simulation().ExecuteScalar("select 0x")!;
        IsEmpty(bytes);
    }

    [TestMethod]
    public void StringLiteral_EmbeddedApostropheEscape()
    {
        // 'foo''bar' parses as foo'bar.
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t ( v varchar(20) )").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t values ( 'foo''bar' )").ExecuteNonQuery();
        AreEqual("foo'bar", connection.CreateCommand("select v from t").ExecuteScalar());
    }

    [TestMethod]
    public void StringLiteral_Unclosed_RaisesError()
    {
        var ex = Throws<SimulatedSqlException>(() => new Simulation().ExecuteReader("select 1 where 'unclosed = 1").EnumerateRecords().ToArray());
        Assert.Contains("Unclosed quotation mark", ex.Message);
    }

    [TestMethod]
    public void Insert_VarcharLiteral_StoresAndReadsBack()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t ( v varchar(20) )").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t values ( 'hello' )").ExecuteNonQuery();
        AreEqual("hello", connection.CreateCommand("select v from t").ExecuteScalar());
    }

    [TestMethod]
    public void Insert_NVarcharLiteral_StoresAndReadsBack()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t ( v nvarchar(20) )").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t values ( N'café' )").ExecuteNonQuery();
        AreEqual("café", connection.CreateCommand("select v from t").ExecuteScalar());
    }

    [TestMethod]
    public void Insert_HexLiteral_StoresAndReadsBack()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t ( v varbinary(8) )").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t values ( 0xDEADBEEF )").ExecuteNonQuery();
        var read = (byte[]?)connection.CreateCommand("select v from t").ExecuteScalar();
        CollectionAssert.AreEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, read);
    }

    [TestMethod]
    public void FromTableWhere_FiltersByVarcharLiteral()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t ( name varchar(20) )").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t values ( 'Alice' ), ( 'Bob' ), ( 'Carol' )").ExecuteNonQuery();

        // Case-insensitive + ANSI padding: 'BOB ' matches 'Bob'.
        using var reader = connection.CreateCommand("select name from t where name = 'BOB '").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("Bob", reader[0]);
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void FromTableWhere_FiltersByVarbinaryLiteral()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t ( id int, payload varbinary(4) )").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t values ( 1, 0xDEAD ), ( 2, 0xBEEF )").ExecuteNonQuery();

        using var reader = connection.CreateCommand("select id from t where payload = 0xBEEF").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(2, reader[0]);
        IsFalse(reader.Read());
    }

    /// <summary>A backslash ending a line continues a string or binary literal on the next (probed 2026-12-31 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("'a\\\nb'", "6162")]
    [DataRow("'a\\\r\nb'", "6162")]
    [DataRow("'a\\\rb'", "610D62")]
    [DataRow("'a\\\\\r\nb'", "615C62")]
    [DataRow("'a\\\r\n\r\nb'", "610D0A62")]
    [DataRow("'a\\\n\\\nb'", "6162")]
    [DataRow("'a\\ \nb'", "615C200A62")]
    [DataRow("'\\\n''\\\n'", "27")]
    [DataRow("'\\'", "5C")]
    [DataRow("0x12\\\n34", "1234")]
    [DataRow("0x12\\\r\n34\\\r\n56", "123456")]
    [DataRow("0x1\\\n23", "0123")]
    [DataRow("0x12\\\n", "12")]
    [DataRow("0x\\\n12", "12")]
    public void ALineEndingInABackslash_IsContinued(string literal, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"select convert(varchar(40), convert(varbinary(20), {literal}), 2)"));

    [TestMethod]
    public void AContinuedLine_StillCountsAsALine()
    {
        var error = Throws<SimulatedSqlException>(static () => new Simulation().ExecuteNonQuery("declare @a varchar(9) = 'a\\\nb'\nselect 1/0"));
        AreEqual(3, error.LineNumber);
        AreEqual(1, new Simulation().ExecuteScalar("select [a\\\nb] from (select 1 as [a\\\nb]) t"), "a delimited name keeps both characters");
        _ = new Simulation().AssertSqlError("select 0x12\\\r34", 102);
    }

    /// <summary>
    /// A literal with no <c>N</c> goes through the code page as an expression
    /// alone: where the grammar asks for one, it keeps its characters (probed
    /// 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec('select N''中ř''')", "中ř")]
    [DataRow("exec('select ' + 'N''中''' + ' + N''ř''')", "中ř")]
    [DataRow("declare @v varchar(20) = ' + N''ř'''; exec('select N''中''' + @v)", "中r")]
    [DataRow("exec('exec(''select N''''中'''''')')", "中")]
    [DataRow("begin try throw 50000, 'ř中', 1 end try begin catch select error_message() end catch", "ř中")]
    [DataRow("begin try raiserror('ř中 %s', 16, 1, 'ř') end try begin catch select error_message() end catch", "ř中 r")]
    [DataRow("select 1 a for xml path('ř中'), root('Ł')", "<Ł><ř中><a>1</a></ř中></Ł>")]
    [DataRow("select 1 a for xml raw('ř中')", "<ř中 a=\"1\"/>")]
    [DataRow("with xmlnamespaces('ř中' as x) select 1 as 'x:a' for xml path('')", "<x:a xmlns:x=\"ř中\">1</x:a>")]
    [DataRow("select 1 as 'ř.中' for json path, root('Ł')", "{\"Ł\":[{\"ř\":{\"中\":1}}]}")]
    [DataRow("select a from openjson(N'{\"ř\":\"x\"}') with (a nvarchar(5) '$.\"ř\"')", "x")]
    [DataRow("select 'ř中'", "r?")]
    [DataRow("select value from openjson(N'{\"ř\":[\"x\"]}', '$.\"ř\"')", null)]
    public void ALiteralTheGrammarAsksFor_KeepsItsCharacters(string sql, string? expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar(sql));

    [TestMethod]
    public void AColumnsAlias_KeepsItsCharacters()
    {
        using var reader = new Simulation().ExecuteReader("select 1 as 'ř中', 'Ł' = 2, 3 'Größe'");
        AreEqual("ř中 Ł Größe", string.Join(' ', Enumerable.Range(0, 3).Select(reader.GetName)));
        AreEqual("ř", new Simulation().ExecuteScalar("exec('create view v as select 1 as ''ř'''); select name from sys.columns where object_id = object_id('v')"));
    }
}
