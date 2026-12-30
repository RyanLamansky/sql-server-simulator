using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for <c>FORMAT(value, format [, culture])</c>. The
/// implementation routes through .NET's <see cref="IFormattable"/> on the
/// underlying CLR value — so .NET's format-token rules (and quirks)
/// determine whether the result is the format string echoed, a properly
/// formatted value, or NULL via <see cref="FormatException"/>.
/// </summary>
[TestClass]
public sealed class FormatTests
{
    [TestMethod]
    public void IntN0_ThousandsSeparated()
        => AreEqual("1,234,567", ExecuteScalar("select FORMAT(1234567, 'N0')"));

    /// <summary>A value exactly between two of the digits its type keeps rounds away from zero (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("cast(100002.25 as real)", "N1", "100,002.3")]
    [DataRow("cast(-100002.25 as real)", "P1", "-10,000,230.0%")]
    [DataRow("cast(100002.25 as real)", "G", "100002.3")]
    [DataRow("cast(100000000000002.5 as float)", "N0", "100,000,000,000,003")]
    [DataRow("cast(100002.35 as real)", "N1", "100,002.4")]
    public void FloatTie_RoundsAwayFromZero(string value, string format, string expected)
        => AreEqual(expected, ExecuteScalar($"select FORMAT({value}, '{format}')"));

    [TestMethod]
    public void IntN2_TwoDecimalPlaces()
        => AreEqual("1,234,567.00", ExecuteScalar("select FORMAT(1234567, 'N2')"));

    [TestMethod]
    public void DecimalCurrency_EnUS()
        => AreEqual("$1,234.56", ExecuteScalar("select FORMAT(cast(1234.56 as decimal(10,2)), 'C', 'en-US')"));

    [TestMethod]
    public void DateCustomFormat()
        => AreEqual("2026-05-12", ExecuteScalar("select FORMAT(cast('2026-05-12' as date), 'yyyy-MM-dd')"));

    [TestMethod]
    public void NumberDeDE_DecimalCommaThousandsDot()
        => AreEqual("1.234,50", ExecuteScalar("select FORMAT(cast(1234.5 as decimal(10,2)), 'N2', 'de-DE')"));

    [TestMethod]
    public void NullValue_ReturnsNull()
        => IsInstanceOfType<DBNull>(ExecuteScalar("select FORMAT(cast(NULL as int), 'N0')"));

    /// <summary>Probe-confirmed: NULL format raises Msg 8116 even with a NULL value side.</summary>
    [TestMethod]
    public void NullFormat_RaisesMsg8116()
        => AssertSqlError("select FORMAT(1234, NULL)", 8116);

    [TestMethod]
    public void StringInput_RaisesMsg8116()
        => AssertSqlError("select FORMAT('abc', 'N0')", 8116);

    [TestMethod]
    public void BitInput_RaisesMsg8116()
        => AssertSqlError("select FORMAT(cast(1 as bit), 'N0')", 8116);

    /// <summary>
    /// .NET's int.ToString accepts unrecognized custom-format strings by
    /// echoing them — matching SQL Server's documented passthrough.
    /// </summary>
    [TestMethod]
    public void UnrecognizedFormat_OnInt_Passthrough()
        => AreEqual("qq qq", ExecuteScalar("select FORMAT(1234, 'qq qq')"));

    /// <summary>
    /// .NET's decimal.ToString throws FormatException for the D specifier
    /// (decimals don't support D). SQL Server catches and returns NULL.
    /// </summary>
    [TestMethod]
    public void IncompatibleFormat_OnDecimal_ReturnsNull()
        => IsInstanceOfType<DBNull>(ExecuteScalar("select FORMAT(cast(42 as decimal(10,0)), 'D5')"));

    [TestMethod]
    [DataRow("qq-QQ")]
    [DataRow("en_US")]
    [DataRow("x-y")]
    public void UnknownCulture_FallsBackToEnUS(string culture)
        => AreEqual("1,234", ExecuteScalar($"select FORMAT(1234, 'N0', '{culture}')"));

    [TestMethod]
    [DataRow("'x'", "x")]
    [DataRow("''", "")]
    [DataRow("' en-US'", " en-US")]
    [DataRow("'abc-DEFGH'", "abc-DEFGH")]
    [DataRow("null", "NULL")]
    [DataRow("cast(null as nvarchar(5))", "NULL")]
    public void MalformedCulture_RaisesMsg9818(string culture, string named)
        => new Simulation().AssertSqlError($"select FORMAT(cast(null as int), 'N', {culture})", 9818, $"The culture parameter '{named}' provided in the function call is not supported.");

    [TestMethod]
    [DataRow("FORMAT(1, 1)", "int", 2)]
    [DataRow("FORMAT(1, cast('N' as text))", "text", 2)]
    [DataRow("FORMAT(1, 'N', 0x01)", "varbinary", 3)]
    public void FormatAndCulture_TakeOnlyAString(string call, string type, int argument)
        => new Simulation().AssertSqlError($"select {call}", 8116, $"Argument data type {type} is invalid for argument {argument} of format function.");

    [TestMethod]
    public void TypedNullFormat_FormatsAsNoFormatWould()
        => AreEqual("1", ExecuteScalar("select FORMAT(1, cast(null as nvarchar(5)))"));

    [TestMethod]
    public void DateTimeCustomFormat()
        => AreEqual("12/05/2026 13:45", ExecuteScalar("select FORMAT(cast('2026-05-12T13:45:00' as datetime2), 'dd/MM/yyyy HH:mm')"));

    /// <summary>The default number and percent precision is two digits, as Windows' culture data has it.</summary>
    [TestMethod]
    [DataRow("format(1234.5, 'N')", "1,234.50")]
    [DataRow("format(1234.5, 'P')", "123,450.00%")]
    [DataRow("format(1234.5, 'N', 'de-DE')", "1.234,50")]
    [DataRow("format(1234.5e0, 'N')", "1,234.50")]
    public void DefaultPrecision_IsTwo(string expression, string expected)
        => AreEqual(expected, ExecuteScalar($"select {expression}"));

    /// <summary>The other number-format cells where Windows' culture data differs from ICU's (probed 2026-09-24).</summary>
    [TestMethod]
    [DataRow("format(-1234.5, 'C')", "($1,234.50)")]
    [DataRow("format(-1234.5, 'C', 'en-GB')", "-£1,234.50")]
    [DataRow("format(-1234.5, 'C', 'ja-JP')", "-\u00A51,235")]
    [DataRow("format(1234.5, 'N', 'fr-FR')", "1\u00A0234,50")]
    [DataRow("format(-1234.5, 'C', 'fr-FR')", "-1\u00A0234,50 €")]
    public void CultureCells_FollowWindows(string expression, string expected)
        => AreEqual(expected, ExecuteScalar($"select {expression}"));
}
