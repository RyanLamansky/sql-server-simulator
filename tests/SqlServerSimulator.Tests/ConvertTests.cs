using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

[TestClass]
public sealed class ConvertTests
{
    [TestMethod]
    [DataRow("convert(int, '42')", 42)]
    [DataRow("convert(int, 1)", 1)]
    [DataRow("convert(bigint, 1)", 1L)]
    [DataRow("convert(varchar(10), 42)", "42")]
    [DataRow("convert(varchar, 12345)", "12345")]
    public void Convert_Basics(string expression, object expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void Convert_DecimalRoundsToTargetScale() => AreEqual(3.14m, ExecuteScalar("select convert(decimal(10,2), 3.14)"));

    [TestMethod]
    public void Convert_NullSourcePassesThroughTypedNull() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select convert(int, null)"));

    [TestMethod]
    public void Convert_NullStyleReturnsNull() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select convert(int, '42', null)"));

    [TestMethod]
    [DataRow("'abc'")]
    [DataRow("'42.5'")]
    public void Convert_StringParseFailure_StillThrows(string source)
    {
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar($"select convert(int, {source})"));
        Contains("Conversion failed", ex.Message);
    }

    [TestMethod]
    public void Convert_NarrowingOverflow_StillThrows()
    {
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar("select convert(tinyint, 300)"));
        Contains("Arithmetic overflow", ex.Message);
    }

    [TestMethod]
    [DataRow(0, "Mar 15 2024 10:20AM")]
    [DataRow(120, "2024-03-15 10:20:30")]
    [DataRow(121, "2024-03-15 10:20:30.000")]
    public void Convert_DateTime_StyleOutputs(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(30), cast('2024-03-15 10:20:30' as datetime), {style})"));

    [TestMethod]
    [DataRow(0, "Mar 15 2024 10:21AM")]
    [DataRow(120, "2024-03-15 10:21:00")]
    [DataRow(121, "2024-03-15 10:21:00.000")]
    public void Convert_SmallDateTime_StyleOutputs(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(30), cast('2024-03-15 10:21:00' as smalldatetime), {style})"));

    [TestMethod]
    [DataRow(0, "Mar 15 2024")]
    [DataRow(120, "2024-03-15")]
    [DataRow(121, "2024-03-15")]
    public void Convert_Date_StyleOutputs(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(30), cast('2024-03-15' as date), {style})"));

    [TestMethod]
    [DataRow(0, "Mar 15 2024 10:20AM")]
    [DataRow(120, "2024-03-15 10:20:30")]
    [DataRow(121, "2024-03-15 10:20:30.1234567")]
    public void Convert_DateTime2_StyleOutputs(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2024-03-15 10:20:30.1234567' as datetime2(7)), {style})"));

    /// <summary>One digit of fraction, a lone <c>f</c> being a whole date to .NET (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("datetime2(1)", 9, "Feb  3 2024 11:59:59.9PM")]
    [DataRow("datetime2(1)", 13, "03 Feb 2024 23:59:59.9")]
    [DataRow("datetime2(1)", 121, "2024-02-03 23:59:59.9")]
    [DataRow("datetime2(1)", 126, "2024-02-03T23:59:59.9")]
    [DataRow("datetimeoffset(1)", 114, "23:59:59.9 +00:00")]
    [DataRow("datetimeoffset(1)", 127, "2024-02-03T23:59:59.9Z")]
    [DataRow("time(1)", 114, "23:59:59.9")]
    [DataRow("time(1)", 126, "23:59:59.9")]
    public void Convert_OneDigitFraction(string type, int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2024-02-03 23:59:59.94' as {type}), {style})"));

    [TestMethod]
    public void Convert_DateTime2_Precision0_Style121_OmitsFractional() =>
        AreEqual("2024-03-15 10:20:30", ExecuteScalar("select convert(varchar(40), cast('2024-03-15 10:20:30' as datetime2(0)), 121)"));

    [TestMethod]
    [DataRow(0, "10:20AM")]
    [DataRow(120, "10:20:30")]
    [DataRow(121, "10:20:30.123")]
    public void Convert_Time_StyleOutputs(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('10:20:30.123' as time(3)), {style})"));

    [TestMethod]
    [DataRow(0, "Mar 15 2024 10:20AM -05:00")]
    [DataRow(120, "2024-03-15 10:20:30 -05:00")]
    [DataRow(121, "2024-03-15 10:20:30.123 -05:00")]
    public void Convert_DateTimeOffset_StyleOutputs(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2024-03-15 10:20:30.123 -05:00' as datetimeoffset(3)), {style})"));

    [TestMethod]
    public void Convert_NoStyle_MatchesCastDefault()
    {
        // No-style CONVERT mirrors CAST: datetime2 stays in ISO form even though style 0 would switch it to legacy.
        AreEqual("2024-03-15 10:20:30.1234567", ExecuteScalar("select convert(varchar(40), cast('2024-03-15 10:20:30.1234567' as datetime2(7)))"));
        AreEqual("Mar 15 2024 10:20AM", ExecuteScalar("select convert(varchar(40), cast('2024-03-15 10:20:30' as datetime))"));
    }

    [TestMethod]
    public void Convert_NVarcharTarget_StyleStillApplies() =>
        AreEqual("2024-03-15 10:20:30.000", ExecuteScalar("select convert(nvarchar(30), cast('2024-03-15 10:20:30' as datetime), 121)"));

    [TestMethod]
    [DataRow("datetime", "'2024-03-15 10:00:00'", "999")]
    [DataRow("datetime2", "'2024-03-15 10:00:00'", "999")]
    [DataRow("time", "'10:00:00'", "999")]
    [DataRow("datetimeoffset", "'2024-03-15 10:00:00 +00:00'", "999")]
    [DataRow("date", "'2024-03-15'", "999")]
    [DataRow("smalldatetime", "'2024-03-15 10:00:00'", "999")]
    public void Convert_BadStyle_RaisesMsg281(string typeName, string sourceLiteral, string style) =>
        AssertSqlMessage(
            $"select convert(varchar(30), cast({sourceLiteral} as {typeName}), {style})",
            $"{style} is not a valid style number when converting from {typeName} to a character string.");

    [TestMethod]
    public void Convert_StyleOnNonDateSource_SilentlyIgnored()
    {
        AreEqual("12345", ExecuteScalar("select convert(varchar(30), 12345, 120)"));
        AreEqual(42, ExecuteScalar("select convert(int, '42', 1)"));
    }

    [TestMethod]
    public void Convert_StringStyle_RaisesMsg8116() =>
        AssertSqlMessage(
            "select convert(varchar(30), cast('2024-03-15' as datetime), '120')",
            "Argument data type varchar is invalid for argument 3 of convert function.");

    [TestMethod]
    public void TryConvert_GoodValue_ReturnsValue() => AreEqual(42, ExecuteScalar("select try_convert(int, '42')"));

    [TestMethod]
    public void TryConvert_NullSource_ReturnsNull() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select try_convert(int, null)"));

    [TestMethod]
    [DataRow("try_convert(int, 'abc')")]              // Msg 245
    [DataRow("try_convert(int, '42.5')")]             // Msg 245
    [DataRow("try_convert(tinyint, '300')")]          // Msg 244
    [DataRow("try_convert(int, '99999999999')")]      // Msg 248
    [DataRow("try_convert(uniqueidentifier, 'bad')")] // Msg 8169
    [DataRow("try_convert(tinyint, 300)")]            // Msg 220 (integer narrowing overflow)
    [DataRow("try_convert(int, 'x', 1)")]             // ignored style + failure → NULL
    public void TryConvert_ConversionFailure_ReturnsNull(string expression) =>
        IsInstanceOfType<DBNull>(ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void TryConvert_TruncatesDecimalToInt() => AreEqual(42, ExecuteScalar("select try_convert(int, 42.7)"));

    [TestMethod]
    public void TryConvert_ExplicitConversionNotAllowed_StillThrows()
    {
        // Msg 529: SQL Server still raises for type pairs where coercion is fundamentally disallowed, even under TRY_CONVERT.
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar("select try_convert(date, 0)"));
        Contains("Explicit conversion", ex.Message);
    }

    [TestMethod]
    public void TryConvert_NullStyle_ReturnsNull() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select try_convert(int, '42', null)"));

    [TestMethod]
    public void Convert_MissingArgs_RaisesSyntaxError()
    {
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar("select convert(int)"));
        Contains("syntax", ex.Message);
    }

    [TestMethod]
    public void Convert_BadTargetType_RaisesMsg243()
    {
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar("select convert(notatype, 1)"));
        Contains("notatype", ex.Message);
    }

    [TestMethod]
    [DataRow(1, "05/13/26")]
    [DataRow(101, "05/13/2026")]
    [DataRow(10, "05-13-26")]
    [DataRow(110, "05-13-2026")]
    [DataRow(12, "260513")]
    [DataRow(112, "20260513")]
    [DataRow(102, "2026.05.13")]
    [DataRow(103, "13/05/2026")]
    [DataRow(23, "2026-05-13")]
    [DataRow(126, "2026-05-13T14:25:36.790")]
    [DataRow(127, "2026-05-13T14:25:36.790")]
    public void Convert_DateTimeStyle(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"declare @d datetime = '2026-05-13T14:25:36.789'; select convert(varchar(40), @d, {style})"));

    [TestMethod]
    [DataRow(1, "05/13/26")]
    [DataRow(101, "05/13/2026")]
    [DataRow(112, "20260513")]
    [DataRow(23, "2026-05-13")]
    [DataRow(126, "2026-05-13")]
    public void Convert_DateStyle(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2026-05-13' as date), {style})"));

    [TestMethod]
    public void Convert_DateTime2Style126_FullPrecision() =>
        AreEqual("2026-05-13T14:25:36.1234567", ExecuteScalar(
            "select convert(varchar(40), cast('2026-05-13T14:25:36.1234567' as datetime2(7)), 126)"));

    [TestMethod]
    public void Convert_DateTimeOffsetStyle126_PreservesOffset() =>
        AreEqual("2026-05-13T14:25:36.1234567+05:30", ExecuteScalar(
            "select convert(varchar(40), cast('2026-05-13T14:25:36.1234567+05:30' as datetimeoffset(7)), 126)"));

    [TestMethod]
    public void Convert_DateTimeOffsetStyle127_ProjectsToUtcWithZ() =>
        AreEqual("2026-05-13T08:55:36.1234567Z", ExecuteScalar(
            "select convert(varchar(40), cast('2026-05-13T14:25:36.1234567+05:30' as datetimeoffset(7)), 127)"));

    [TestMethod]
    [DataRow(101, "05/13/2026")]
    [DataRow(112, "20260513")]
    [DataRow(102, "2026.05.13")]
    [DataRow(103, "13/05/2026")]
    [DataRow(23, "2026-05-13")]
    public void Convert_StringToDateWithStyle(int style, string input) =>
        AreEqual(new DateTime(2026, 5, 13), ExecuteScalar($"select convert(date, '{input}', {style})"));

    // Separators (/ - .) are interchangeable within a style, so a style parses
    // its own layout whichever of the three the input uses.
    [TestMethod]
    [DataRow(101, "05-13-2026")]   // mdy, dash where the style documents slash
    [DataRow(0, "2026-05-13")]     // the default style is the permissive one
    [DataRow(120, "2026-05-13")]   // ODBC canonical, the style's own layout
    [DataRow(102, "2026/05/13")]   // ymd, slash where the style documents dot
    [DataRow(110, "05/13/2026")]   // mdy, slash where the style documents dash
    public void Convert_StringToDate_SeparatorsAreInterchangeable(int style, string input) =>
        AreEqual(new DateTime(2026, 5, 13), ExecuteScalar($"select convert(date, '{input}', {style})"));

    /// <summary>
    /// The legacy targets accept a year-leading form under a four-digit style
    /// and keep the trailing pair in the style's own order, so 103 reads
    /// 2003-04-05 as 5 April rather than 4 May. The modern targets take only
    /// the style's own layout and reject the same string — see
    /// <see cref="Convert_StringToDate_ModernTarget_RejectsYearFirstUnderMdyDmyStyle"/>.
    /// </summary>
    [TestMethod]
    [DataRow(101, "2026-05-13", 5, 13)]
    [DataRow(101, "2026/05/13", 5, 13)]
    [DataRow(103, "2003-04-05", 5, 4)]   // dmy + year-first → trailing pair is day-month
    [DataRow(104, "2003.04.05", 5, 4)]
    public void Convert_StringToDateTime_YearFirstUnderFourDigitStyle(int style, string input, int month, int day)
    {
        var year = input.StartsWith("2026", StringComparison.Ordinal) ? 2026 : 2003;
        AreEqual(new DateTime(year, month, day), ExecuteScalar($"select convert(datetime, '{input}', {style})"));
    }

    /// <summary>
    /// The same strings the legacy targets accept above: a modern target reads
    /// only the style's own layout, so a year-leading form under an mdy / dmy
    /// style is Msg 241 (probe-confirmed — this is not a leniency difference
    /// but a different grammar).
    /// </summary>
    [TestMethod]
    [DataRow(101, "2026-05-13")]
    [DataRow(101, "2026/05/13")]
    [DataRow(103, "2003-04-05")]
    [DataRow(104, "2003.04.05")]
    public void Convert_StringToDate_ModernTarget_RejectsYearFirstUnderMdyDmyStyle(int style, string input) =>
        new Simulation().AssertSqlError($"select convert(date, '{input}', {style})", 241);

    // === Per-style input grammar (two target families) ===

    /// <summary>
    /// A style admits exactly one year width — the published table's
    /// "with century" / "without century" split — so the century restriction
    /// is a rejection, not a reinterpretation.
    /// </summary>
    [TestMethod]
    [DataRow(101, "01/02/99")]     // four-digit style, two-digit input
    [DataRow(1, "01/02/1999")]     // two-digit style, four-digit input
    [DataRow(103, "02/01/99")]
    [DataRow(3, "02/01/1999")]
    public void Convert_StringToDateTime_WrongYearWidthForStyle_RaisesMsg241(int style, string input) =>
        new Simulation().AssertSqlError($"select convert(datetime, '{input}', {style})", 241);

    [TestMethod]
    [DataRow(1, "01/02/99")]
    [DataRow(101, "01/02/1999")]
    public void Convert_StringToDateTime_MatchingYearWidth_Parses(int style, string input) =>
        AreEqual(new DateTime(1999, 1, 2), ExecuteScalar($"select convert(datetime, '{input}', {style})"));

    /// <summary>
    /// A style whose published output carries a month name or is time-only
    /// parses no separator-bearing numeric date at all, whatever that output
    /// looks like — style 23 rejects its own <c>yyyy-mm-dd</c> shape under a
    /// legacy target.
    /// </summary>
    [TestMethod]
    [DataRow(100, "01/02/1999")]
    [DataRow(9, "01/02/1999")]
    [DataRow(23, "1999-01-02")]
    [DataRow(13, "02/01/1999")]
    public void Convert_StringToDateTime_StyleWithNoNumericGrammar_RaisesMsg241(int style, string input) =>
        new Simulation().AssertSqlError($"select convert(datetime, '{input}', {style})", 241);

    /// <summary>
    /// Style 23 does read ISO under a modern target: the modern family takes
    /// the style's own layout, which for 23 is <c>yyyy-mm-dd</c>.
    /// </summary>
    [TestMethod]
    public void Convert_StringToDate_Style23_ReadsIsoOnTheModernTarget() =>
        AreEqual(new DateTime(1999, 1, 2), ExecuteScalar("select convert(date, '1999-01-02', 23)"));

    /// <summary>
    /// The forms every style reads regardless of its numeric grammar.
    /// </summary>
    [TestMethod]
    [DataRow(100, "19990102")]
    [DataRow(100, "990102")]
    [DataRow(9, "Jan 2 1999")]
    [DataRow(13, "2 Jan 1999")]
    [DataRow(23, "Jan 2, 1999")]
    public void Convert_StringToDateTime_SharedForms_AreStyleIndependent(int style, string input) =>
        AreEqual(new DateTime(1999, 1, 2), ExecuteScalar($"select convert(datetime, '{input}', {style})"));

    /// <summary>
    /// The legacy family reserves the <c>T</c> separator for styles 0 / 126 /
    /// 127; the modern family takes it under every style, independent of that
    /// style's numeric grammar.
    /// </summary>
    [TestMethod]
    public void Convert_StringToDateTime_TSeparator_IsLegacyIsoStylesOnly()
    {
        var sim = new Simulation();
        AreEqual(new DateTime(1999, 1, 2, 10, 0, 0), sim.ExecuteScalar("select convert(datetime, '1999-01-02T10:00:00', 0)"));
        AreEqual(new DateTime(1999, 1, 2, 10, 0, 0), sim.ExecuteScalar("select convert(datetime, '1999-01-02T10:00:00', 126)"));
        // A four-digit style reports the out-of-range Msg 242 here, a
        // two-digit or no-numeric one Msg 241 (probe-confirmed).
        _ = sim.AssertSqlError("select convert(datetime, '1999-01-02T10:00:00', 101)", 242);
        _ = sim.AssertSqlError("select convert(datetime, '1999-01-02T10:00:00', 1)", 241);
        _ = sim.AssertSqlError("select convert(datetime, '1999-01-02T10:00:00', 100)", 241);
        // Modern target: accepted under a style that reads no numeric date.
        AreEqual(new DateTime(1999, 1, 2), sim.ExecuteScalar("select convert(date, '1999-01-02T10:00:00', 3)"));
    }

    /// <summary>ISO 8601 wants its <c>T</c>, so legacy 126 / 127 reject a space.</summary>
    [TestMethod]
    public void Convert_StringToDateTime_Style126_RejectsSpaceSeparatedTime() =>
        new Simulation().AssertSqlError("select convert(datetime, '1999-01-02 10:00:00', 126)", 241);

    /// <summary>
    /// An input matching the style's layout whose field value is out of range
    /// is Msg 242 on a legacy target, distinct from a shape the style can't
    /// read at all (Msg 241) and from the modern targets (always 241).
    /// </summary>
    [TestMethod]
    public void Convert_StringToDateTime_OutOfRangeFieldUnderMatchingLayout_RaisesMsg242()
    {
        var sim = new Simulation();
        _ = sim.AssertSqlError("select convert(datetime, '05/13/2026', 103)", 242);   // day-first → month 13
        _ = sim.AssertSqlError("select convert(datetime, '01/02/99', 2)", 242);       // y-m-d → day 99
        _ = sim.AssertSqlError("select convert(datetime, '01/02/1999', 2)", 241);     // not style 2's layout at all
        _ = sim.AssertSqlError("select convert(date, '05/13/2026', 103)", 241);       // modern targets stay on 241
    }

    /// <summary><c>smalldatetime</c> reports its own Msg 295 for a format failure.</summary>
    [TestMethod]
    public void Convert_StringToSmallDateTime_FormatFailure_RaisesMsg295()
    {
        var sim = new Simulation();
        _ = sim.AssertSqlError("select convert(smalldatetime, '01/02/1999', 1)", 295);
        // An out-of-range field is still Msg 242 on this target.
        _ = sim.AssertSqlError("select convert(smalldatetime, '99.01.02', 0)", 242);
    }

    /// <summary>
    /// A trailing <c>Z</c> is universal on the modern targets but legacy-side
    /// belongs to the permissive default and to 127, whose own output carries
    /// it — legacy 126 rejects it.
    /// </summary>
    [TestMethod]
    public void Convert_StringToDateLike_ZoneSuffix_IsStyleAndFamilyGated()
    {
        var sim = new Simulation();
        AreEqual(new DateTime(1999, 1, 2, 10, 0, 0), sim.ExecuteScalar("select convert(datetime, '1999-01-02T10:00:00Z', 0)"));
        AreEqual(new DateTime(1999, 1, 2, 10, 0, 0), sim.ExecuteScalar("select convert(datetime, '1999-01-02T10:00:00Z', 127)"));
        _ = sim.AssertSqlError("select convert(datetime, '1999-01-02T10:00:00Z', 126)", 241);
    }

    [TestMethod]
    [DataRow("Apr 5 2003")]
    [DataRow("April 5, 2003")]
    [DataRow("5 Apr 2003")]
    public void Convert_StringToDate_MonthNameForms_StyleIndependent(string input) =>
        AreEqual(new DateTime(2003, 4, 5), ExecuteScalar($"select convert(date, '{input}', 101)"));

    [TestMethod]
    public void Convert_StringToDateTime_GeneralStyle_AmPmAndSpaceTime()
    {
        AreEqual(new DateTime(2003, 1, 1, 23, 59, 0), ExecuteScalar("select convert(datetime, 'Jan 1 2003 11:59PM', 101)"));
        AreEqual(new DateTime(2003, 4, 5, 10, 20, 30), ExecuteScalar("select convert(datetime, '2003-04-05 10:20:30', 101)"));
    }

    [TestMethod]
    public void Convert_StringToDateTime_GeneralStyle_BareTimeAnchorsTo1900() =>
        AreEqual(new DateTime(1900, 1, 1, 10, 20, 30), ExecuteScalar("select convert(datetime, '10:20:30', 101)"));

    [TestMethod]
    public void Convert_StringToDateTime2_Style126() =>
        AreEqual(new DateTime(2026, 5, 13, 14, 25, 36, 789), ExecuteScalar(
            "select convert(datetime2(3), '2026-05-13T14:25:36.789', 126)"));

    [TestMethod]
    public void Convert_StringToDateTime2_Style127WithZ() =>
        AreEqual(new DateTime(2026, 5, 13, 14, 25, 36, 789), ExecuteScalar(
            "select convert(datetime2(3), '2026-05-13T14:25:36.789Z', 127)"));

    [TestMethod]
    public void Convert_StringToDate_StyleMismatchRaisesMsg9807()
    {
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar(
            "select convert(date, '05/13/2026', 112)"));
        AreEqual(9807, ex.Number);
        Contains("style 112", ex.Message);
    }

    [TestMethod]
    public void Convert_StringToDate_NotADate_RaisesMsg241()
    {
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar(
            "select convert(date, 'nope', 112)"));
        AreEqual(241, ex.Number);
    }

    [TestMethod]
    public void TryConvert_StringToDate_StyleMismatchReturnsNull() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select try_convert(date, '05/13/2026', 112)"));

    [TestMethod]
    public void TryConvert_StringToDate_NotADateReturnsNull() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select try_convert(date, 'nope', 112)"));

    [TestMethod]
    [DataRow(0, "1234567.89")]
    [DataRow(1, "1,234,567.89")]
    [DataRow(2, "1234567.8910")]
    public void Convert_MoneyStyle(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast(1234567.891 as money), {style})"));

    [TestMethod]
    public void Convert_MoneyStyle_Negative()
        => AreEqual("-12.50", ExecuteScalar("select convert(varchar(40), cast(-12.5 as money), 0)"));

    [TestMethod]
    public void Convert_SmallMoneyStyle1()
        => AreEqual("1,234.56", ExecuteScalar("select convert(varchar(40), cast(1234.56 as smallmoney), 1)"));

    [TestMethod]
    public void Convert_MoneyStyle_UnknownStyle_FormatsAsStyle0()
        => AreEqual("1.50|1.5000", ExecuteScalar("select concat(convert(varchar(40), cast(1.5 as money), 99), '|', convert(varchar(40), cast(1.5 as money), 126))"));

    [TestMethod]
    public void Convert_NullStringSource_WithStyle_ReturnsNull()
        => IsInstanceOfType<DBNull>(ExecuteScalar("select convert(datetime2, cast(null as nvarchar(50)), 126)"));

    [TestMethod]
    public void Convert_NullDateSource_WithStyle_ReturnsNull()
        => IsInstanceOfType<DBNull>(ExecuteScalar("select convert(varchar(40), cast(null as datetime2), 121)"));

    // -- Expanded date/time CONVERT-style coverage. Source values match the probe
    // fixtures (2026-05-13 14:25:36.1234567 with timezone +05:30 for offset source)
    // so every DataRow string can be back-traced to the probe output.

    [TestMethod]
    [DataRow(0, "May 13 2026  2:25PM")]
    [DataRow(100, "May 13 2026  2:25PM")]
    [DataRow(1, "05/13/26")]
    [DataRow(101, "05/13/2026")]
    [DataRow(2, "26.05.13")]
    [DataRow(102, "2026.05.13")]
    [DataRow(3, "13/05/26")]
    [DataRow(103, "13/05/2026")]
    [DataRow(4, "13.05.26")]
    [DataRow(104, "13.05.2026")]
    [DataRow(5, "13-05-26")]
    [DataRow(105, "13-05-2026")]
    [DataRow(6, "13 May 26")]
    [DataRow(106, "13 May 2026")]
    [DataRow(7, "May 13, 26")]
    [DataRow(107, "May 13, 2026")]
    [DataRow(8, "14:25:36")]
    [DataRow(24, "14:25:36")]
    [DataRow(108, "14:25:36")]
    [DataRow(9, "May 13 2026  2:25:36:123PM")]
    [DataRow(109, "May 13 2026  2:25:36:123PM")]
    [DataRow(10, "05-13-26")]
    [DataRow(110, "05-13-2026")]
    [DataRow(11, "26/05/13")]
    [DataRow(111, "2026/05/13")]
    [DataRow(12, "260513")]
    [DataRow(112, "20260513")]
    [DataRow(13, "13 May 2026 14:25:36:123")]
    [DataRow(113, "13 May 2026 14:25:36:123")]
    [DataRow(14, "14:25:36:123")]
    [DataRow(114, "14:25:36:123")]
    [DataRow(20, "2026-05-13 14:25:36")]
    [DataRow(120, "2026-05-13 14:25:36")]
    [DataRow(21, "2026-05-13 14:25:36.123")]
    [DataRow(25, "2026-05-13 14:25:36.123")]
    [DataRow(121, "2026-05-13 14:25:36.123")]
    [DataRow(22, "05/13/26  2:25:36 PM")]
    [DataRow(23, "2026-05-13")]
    [DataRow(126, "2026-05-13T14:25:36.123")]
    [DataRow(127, "2026-05-13T14:25:36.123")]
    public void Convert_DateTime_AllStyles(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2026-05-13T14:25:36.123' as datetime), {style})"));

    /// <summary>
    /// The styles read the same whatever the host's culture: month names,
    /// separators and the calendar are the server's, not the machine's.
    /// </summary>
    [TestMethod]
    [DataRow("de-DE")]
    [DataRow("fi-FI")]
    [DataRow("th-TH")]
    public void Convert_DateStyles_IgnoreTheHostCulture(string culture)
    {
        var host = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
        try
        {
            AreEqual("13 May 2026 14:25:36:123|05/13/26  2:25:36 PM|2026-05-13T14:25:36.1234567|13 May 2026 14:25:36.1234567 +00:00", ExecuteScalar("""
                select concat_ws('|',
                    convert(varchar(40), cast('2026-05-13T14:25:36.123' as datetime), 113),
                    convert(varchar(40), cast('2026-05-13T14:25:36.123' as datetime), 22),
                    convert(varchar(40), cast('2026-05-13T14:25:36.1234567' as datetime2), 126),
                    convert(varchar(40), cast('2026-05-13 14:25:36.1234567 +00:00' as datetimeoffset), 113))
                """));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = host;
        }
    }

    [TestMethod]
    [DataRow(0, "May 13 2026  2:25PM")]
    [DataRow(9, "May 13 2026  2:25:00:000PM")]
    [DataRow(13, "13 May 2026 14:25:00:000")]
    [DataRow(14, "14:25:00:000")]
    [DataRow(22, "05/13/26  2:25:00 PM")]
    [DataRow(108, "14:25:00")]
    [DataRow(112, "20260513")]
    public void Convert_SmallDateTime_ExpandedStyles(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2026-05-13T14:25:00' as smalldatetime), {style})"));

    [TestMethod]
    [DataRow(0, "Mar 15 2024")]
    [DataRow(9, "Mar 15 2024")]   // milliseconds suppressed because date has no time
    [DataRow(2, "24.03.15")]
    [DataRow(3, "15/03/24")]
    [DataRow(4, "15.03.24")]
    [DataRow(5, "15-03-24")]
    [DataRow(6, "15 Mar 24")]
    [DataRow(7, "Mar 15, 24")]
    [DataRow(11, "24/03/15")]
    [DataRow(13, "15 Mar 2024")]   // 24-hour time suppressed because no time
    [DataRow(22, "03/15/24")]
    [DataRow(104, "15.03.2024")]
    [DataRow(105, "15-03-2024")]
    [DataRow(106, "15 Mar 2024")]
    [DataRow(107, "Mar 15, 2024")]
    [DataRow(111, "2024/03/15")]
    public void Convert_Date_ExpandedStyles(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2024-03-15' as date), {style})"));

    [TestMethod]
    [DataRow(0, "2:25PM")]
    [DataRow(9, "2:25:36.1234567PM")]
    [DataRow(100, "2:25PM")]
    [DataRow(109, "2:25:36.1234567PM")]
    [DataRow(8, "14:25:36")]
    [DataRow(24, "14:25:36")]
    [DataRow(108, "14:25:36")]
    [DataRow(13, "14:25:36.1234567")]
    [DataRow(14, "14:25:36.1234567")]
    [DataRow(113, "14:25:36.1234567")]
    [DataRow(114, "14:25:36.1234567")]
    [DataRow(20, "14:25:36")]
    [DataRow(120, "14:25:36")]
    [DataRow(21, "14:25:36.1234567")]
    [DataRow(25, "14:25:36.1234567")]
    [DataRow(121, "14:25:36.1234567")]
    [DataRow(22, " 2:25:36 PM")]
    [DataRow(126, "14:25:36.1234567")]
    [DataRow(127, "14:25:36.1234567")]
    public void Convert_Time7_ExpandedStyles(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('14:25:36.1234567' as time(7)), {style})"));

    [TestMethod]
    [DataRow(0, "May 13 2026  2:25PM")]
    [DataRow(9, "May 13 2026  2:25:36.1234567PM")]
    [DataRow(13, "13 May 2026 14:25:36.1234567")]
    [DataRow(14, "14:25:36.1234567")]
    [DataRow(22, "05/13/26  2:25:36 PM")]
    [DataRow(21, "2026-05-13 14:25:36.1234567")]
    [DataRow(126, "2026-05-13T14:25:36.1234567")]
    [DataRow(127, "2026-05-13T14:25:36.1234567")]
    [DataRow(112, "20260513")]
    public void Convert_DateTime2P7_ExpandedStyles(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2026-05-13T14:25:36.1234567' as datetime2(7)), {style})"));

    [TestMethod]
    [DataRow(9, "May 13 2026  2:25:36PM")]
    [DataRow(13, "13 May 2026 14:25:36")]
    [DataRow(14, "14:25:36")]
    [DataRow(21, "2026-05-13 14:25:36")]
    [DataRow(121, "2026-05-13 14:25:36")]
    [DataRow(126, "2026-05-13T14:25:36")]
    public void Convert_DateTime2P0_FractionalSuppressed(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2026-05-13T14:25:36' as datetime2(0)), {style})"));

    [TestMethod]
    [DataRow(0, "May 13 2026  2:25PM +05:30")]
    [DataRow(9, "May 13 2026  2:25:36.1234567PM +05:30")]
    [DataRow(13, "13 May 2026 14:25:36.1234567 +05:30")]
    [DataRow(14, "14:25:36.1234567 +05:30")]
    [DataRow(8, "14:25:36 +05:30")]
    [DataRow(20, "2026-05-13 14:25:36 +05:30")]
    [DataRow(21, "2026-05-13 14:25:36.1234567 +05:30")]
    [DataRow(22, "05/13/26  2:25:36 PM +05:30")]
    [DataRow(126, "2026-05-13T14:25:36.1234567+05:30")]
    [DataRow(127, "2026-05-13T08:55:36.1234567Z")]
    [DataRow(112, "20260513")]                            // date-only style strips offset
    public void Convert_DateTimeOffset_ExpandedStyles(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast('2026-05-13T14:25:36.1234567+05:30' as datetimeoffset(7)), {style})"));

    [TestMethod]
    [DataRow(8)]
    [DataRow(24)]
    [DataRow(108)]
    public void Convert_Date_TimeOnlyStyles_RaiseMsg8114(int style) =>
        AssertSqlMessage(
            $"select convert(varchar(40), cast('2024-03-15' as date), {style})",
            "Error converting data type date to varchar.");

    [TestMethod]
    [DataRow(14)]
    [DataRow(114)]
    public void Convert_Date_FractionalTimeOnlyStyles_RaiseMsg281(int style) =>
        AssertSqlMessage(
            $"select convert(varchar(40), cast('2024-03-15' as date), {style})",
            $"{style} is not a valid style number when converting from date to a character string.");

    [TestMethod]
    [DataRow(1)]
    [DataRow(23)]
    [DataRow(101)]
    [DataRow(112)]
    public void Convert_Time_DateBearingStyles_RaiseMsg8114(int style) =>
        AssertSqlMessage(
            $"select convert(varchar(40), cast('14:25:36' as time(0)), {style})",
            "Error converting data type time to varchar.");

    [TestMethod]
    [DataRow(50)]
    [DataRow(132)]
    [DataRow(200)]
    public void Convert_Time_UnknownStyle_RaisesMsg281(int style) =>
        AssertSqlMessage(
            $"select convert(varchar(40), cast('14:25:36' as time(0)), {style})",
            $"{style} is not a valid style number when converting from time to a character string.");

    [TestMethod]
    public void Convert_Hijri_DateTime2_NvarcharPreservesArabicMonth() =>
        AreEqual("27 ذو القعدة 1447  2:25:36.1234567PM", ExecuteScalar(
            "select convert(nvarchar(64), cast('2026-05-13T14:25:36.1234567' as datetime2(7)), 130)"));

    [TestMethod]
    public void Convert_Hijri_LegacyDateTime_NvarcharColonFractional() =>
        AreEqual("27 ذو القعدة 1447  2:25:36:123PM", ExecuteScalar(
            "select convert(nvarchar(64), cast('2026-05-13T14:25:36.123' as datetime), 130)"));

    [TestMethod]
    public void Convert_Hijri_Date_NumericMonth131() =>
        AreEqual("27/11/1447", ExecuteScalar(
            "select convert(nvarchar(64), cast('2026-05-13' as date), 131)"));

    [TestMethod]
    [DataRow("'2026-04-17'", " 1 ذو القعدة 1447")]    // single-digit Hijri day → space-padded
    [DataRow("'2026-08-15'", " 2 ربيع الاول 1448")]
    [DataRow("'2026-12-15'", " 6 رجب 1448")]
    public void Convert_Hijri_SpacePaddedDay(string source, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(nvarchar(64), cast({source} as date), 130)"));

    [TestMethod]
    [DataRow(0, "1.23457e+006")]
    [DataRow(1, "1.2345679e+006")]
    [DataRow(2, "1.234567890000000e+006")]
    [DataRow(3, "1.2345678899999999e+006")]
    [DataRow(126, "1.234567890000000e+006")]
    public void Convert_Float_StyleOutputs(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast(1234567.89 as float), {style})"));

    [TestMethod]
    [DataRow("0", "0")]
    [DataRow("0.5", "0.5")]
    [DataRow("100", "100")]
    [DataRow("12345", "12345")]
    [DataRow("999999", "999999")]
    [DataRow("1000000", "1e+006")]
    [DataRow("0.0001", "0.0001")]
    [DataRow("9.99e-5", "9.99e-005")]
    public void Convert_Float_Style0_BoundaryFormatting(string literal, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast({literal} as float), 0)"));

    [TestMethod]
    [DataRow(0, "1.23457e+006")]
    [DataRow(1, "1.2345679e+006")]
    [DataRow(126, "1.2345679e+006")]      // real style 126 = 8 sig digits, NOT 16
    public void Convert_Real_StyleOutputs(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast(1234567.89 as real), {style})"));

    [TestMethod]
    [DataRow(99)]
    [DataRow(200)]
    public void Convert_Float_UnknownStyle_FormatsAsStyle0(int style) =>
        AreEqual("1234.5", ExecuteScalar($"select convert(varchar(40), cast(1234.5 as float), {style})"));

    [TestMethod]
    [DataRow(99)]
    public void Convert_Real_UnknownStyle_FormatsAsStyle0(int style) =>
        AreEqual("1.5", ExecuteScalar($"select convert(varchar(40), cast(1.5 as real), {style})"));

    [TestMethod]
    [DataRow(1, "0xAABBCC")]
    [DataRow(2, "AABBCC")]
    public void Convert_Varbinary_ToVarchar_StyleOutputs(int style, string expected) =>
        AreEqual(expected, ExecuteScalar($"select convert(varchar(40), cast(0xAABBCC as varbinary(8)), {style})"));

    [TestMethod]
    public void Convert_Varbinary_Style0_ReinterpretsAsCp1252() =>
        AreEqual("AB", ExecuteScalar("select convert(varchar(40), cast(0x4142 as varbinary(8)), 0)"));

    [TestMethod]
    public void Convert_Varbinary_Empty_StylesEmitEmpty()
    {
        AreEqual("0x", ExecuteScalar("select convert(varchar(40), cast(0x as varbinary(8)), 1)"));
        AreEqual("", ExecuteScalar("select convert(varchar(40), cast(0x as varbinary(8)), 2)"));
    }

    [TestMethod]
    [DataRow(99)]
    public void Convert_Varbinary_UnknownStyle_RaisesMsg9809(int style) =>
        AssertSqlMessage(
            $"select convert(varchar(40), cast(0xAB as varbinary(8)), {style})",
            $"The style {style} is not supported for conversions from varbinary to varchar.");

    /// <summary>
    /// Each CP1252 byte preserved verbatim; "0xAABBCC"u8 = { 0x30, 0x78, 0x41, 0x41, 0x42, 0x42, 0x43, 0x43 }.
    /// </summary>
    [TestMethod]
    public void Convert_String_ToVarbinary_Style0_CopiesBytes() =>
        CollectionAssert.AreEqual(
            "0xAABBCC"u8.ToArray(),
            (byte[])ExecuteScalar("select convert(varbinary(8), '0xAABBCC', 0)")!);

    [TestMethod]
    public void Convert_String_ToVarbinary_Style1_ParsesHexWithPrefix() =>
        CollectionAssert.AreEqual(
            new byte[] { 0xAA, 0xBB, 0xCC },
            (byte[])ExecuteScalar("select convert(varbinary(8), '0xAABBCC', 1)")!);

    [TestMethod]
    public void Convert_String_ToVarbinary_Style2_ParsesHexWithoutPrefix() =>
        CollectionAssert.AreEqual(
            new byte[] { 0xAA, 0xBB, 0xCC },
            (byte[])ExecuteScalar("select convert(varbinary(8), 'AABBCC', 2)")!);

    [TestMethod]
    public void Convert_String_ToVarbinary_Style1_RejectsMissingPrefix() =>
        AssertSqlMessage(
            "select convert(varbinary(8), 'AABBCC', 1)",
            "Error converting data type varchar to varbinary.");

    [TestMethod]
    public void Convert_String_ToVarbinary_Style2_RejectsPresentPrefix() =>
        AssertSqlMessage(
            "select convert(varbinary(8), '0xAABBCC', 2)",
            "Error converting data type varchar to varbinary.");

    [TestMethod]
    [DataRow("'ABCXYZ'")]   // bad hex char
    [DataRow("'A'")]        // odd-length hex
    public void Convert_String_ToVarbinary_Style2_BadHex_RaisesMsg8114(string literal) =>
        AssertSqlMessage(
            $"select convert(varbinary(8), {literal}, 2)",
            "Error converting data type varchar to varbinary.");

    [TestMethod]
    public void TryConvert_String_ToVarbinary_BadHex_ReturnsNull() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select try_convert(varbinary(8), 'ABCXYZ', 2)"));

    /// <summary>
    /// Style renderings and parses probed 2026-09-26 against SQL Server 2025:
    /// styles 6 / 106 zero-pad the day, smalldatetime's ISO form carries no
    /// fraction, a fraction or colon milliseconds may lead AM / PM on the way
    /// back in, and TRY_CONVERT answers NULL for a style the source can't take.
    /// </summary>
    [TestMethod]
    [DataRow("convert(varchar(20), cast('2024-02-05' as date), 6)", "05 Feb 24")]
    [DataRow("convert(varchar(20), cast('2024-02-05' as datetime), 106)", "05 Feb 2024")]
    [DataRow("convert(varchar(30), cast('2024-02-05 17:08' as smalldatetime), 126)", "2024-02-05T17:08:00")]
    [DataRow("convert(varchar(30), convert(datetime, 'Feb  5 2024  7:08:09:123AM', 109), 121)", "2024-02-05 07:08:09.123")]
    [DataRow("convert(varchar(30), convert(datetime2(3), 'Feb 5 2024 5:08:09.123PM', 9), 121)", "2024-02-05 17:08:09.123")]
    [DataRow("convert(varchar(30), convert(date, '02/05/24  7:08:09 AM', 22), 23)", "2024-02-05")]
    [DataRow("isnull(try_convert(varchar(20), cast('2024-02-05' as date), 14), 'N')", "N")]
    public void StyleEdges_MatchReal(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select {expression}"));

    /// <summary>
    /// Numeric renderings probed 2026-09-26 against SQL Server 2025: float
    /// styles 128 / 129 (15 or 7 significant digits, plain inside a decimal
    /// exponent of -6 to 5), money under any style but 0 / 2 / 126 taking
    /// commas, money right-justified in a fixed-length string, a decimal's
    /// trailing zeros dropped under 128 into a national type only, and
    /// TRY_CONVERT's NULL for a style varbinary can't take.
    /// </summary>
    [TestMethod]
    [DataRow("convert(varchar(30), cast(1234567.891 as float), 128)", "1.234567891E6")]
    [DataRow("convert(varchar(30), cast(1234567.891 as float), 129)", "1.234568E6")]
    [DataRow("convert(varchar(30), cast(123456789012345678 as float), 128)", "1.23456789012346E17")]
    [DataRow("convert(varchar(30), cast(0.000001 as float), 128)", "0.000001")]
    [DataRow("convert(varchar(30), cast(1e-7 as float), 128)", "1.0E-7")]
    [DataRow("convert(varchar(30), cast(0 as float), 129)", "0.0E0")]
    [DataRow("convert(varchar(30), cast(999999.96 as real), 128)", "999999.9")]
    [DataRow("convert(varchar(30), cast(1234567.891 as money), 3)", "1,234,567.89")]
    [DataRow("'[' + cast(cast(1234.5 as money) as char(12)) + ']'", "[     1234.50]")]
    [DataRow("'[' + convert(nchar(10), cast(-5 as smallmoney), 1) + ']'", "[     -5.00]")]
    [DataRow("convert(nvarchar(20), cast(123.4500 as decimal(9,4)), 128)", "123.45")]
    [DataRow("convert(varchar(20), cast(123.4500 as decimal(9,4)), 128)", "123.4500")]
    [DataRow("isnull(try_convert(varchar(20), 0x0A1B, 3), 'N')", "N")]
    public void NumericStyleEdges_MatchReal(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void MoneyAssignedToACharColumn_IsRightJustified()
        => AreEqual("[     1234.50]", new Simulation().ExecuteScalar("declare @t table (c char(12)); insert @t values (cast(1234.5 as money)); select '[' + c + ']' from @t"));

    /// <summary>A float literal below the smallest normal value reads as 0 with Msg 337 (probed 2026-09-26 against SQL Server 2025).</summary>
    [TestMethod]
    public void AnUnderflowingFloatLiteral_IsZeroWithAWarning()
    {
        var sim = new Simulation();
        using var connection = (SimulatedDbConnection)sim.CreateOpenConnection();
        var messages = new List<string>();
        connection.InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Message));
        using var command = connection.CreateCommand();
        command.CommandText = "select cast(5e-324 as float)";
        AreEqual(0.0, command.ExecuteScalar());
        AreEqual("Warning: the floating point value '5e-324' is too small. It will be interpreted as 0.", messages.Single());
    }

    /// <summary>A float literal whose value parses to 0 outright warns too, where a zero mantissa doesn't (probed 2026-10-21 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select 1e-400", "1e-400")]
    [DataRow("select 0e400, 1.0e-400", "1.0e-400")]
    public void AFloatLiteralPastTheSmallestDouble_IsZeroWithAWarning(string sql, string literal)
    {
        var sim = new Simulation();
        using var connection = (SimulatedDbConnection)sim.CreateOpenConnection();
        var messages = new List<string>();
        connection.InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Message));
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        AreEqual(0.0, command.ExecuteScalar());
        AreEqual($"Warning: the floating point value '{literal}' is too small. It will be interpreted as 0.", messages.Single());
    }

    /// <summary>A float literal past float's range is Msg 168 as the batch compiles, named without its sign (probed 2026-10-21 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select 1e400", "1e400")]
    [DataRow("print 'ran'; select -1E+400", "1E+400")]
    [DataRow("if 1 = 0 select 1.8e308", "1.8e308")]
    public void AFloatLiteralPastFloatsRange_RaisesMsg168(string sql, string literal)
        => new Simulation().AssertSqlError(sql, 168, $"The floating point value '{literal}' is out of the range of computer representation (8 bytes).");

    /// <summary>
    /// Real's lexer reads on past a literal it refuses, so the batch reports
    /// every one, with the parse's syntax error in source order (probed
    /// 2026-10-21 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1e400, 1e500", 168, "168,168")]
    [DataRow("select from 1e400", 156, "156,168")]
    [DataRow("select 1e400 from;", 168, "168,102")]
    [DataRow("select 1e400 from zzmissing", 168, "168")]
    [DataRow("select 1.000000000000000000000000000000000000001, 2e400", 1007, "1007,168")]
    [DataRow("exec ('select 1e400, 1e401')", 168, "168,168")]
    public void EveryRefusedLiteral_Reports(string sql, int first, string numbers)
        => AreEqual(numbers, string.Join(",", new Simulation().AssertSqlError(sql, first).Errors.Select(static error => error.Number)));

    /// <summary>
    /// The ISO 8601 styles drop a fraction that is all zeros and keep every
    /// digit of one that isn't.
    /// </summary>
    [TestMethod]
    [DataRow("cast('2024-01-15 10:30' as datetime)", 126, "2024-01-15T10:30:00")]
    [DataRow("cast('2024-01-15 10:30' as datetime2(7))", 126, "2024-01-15T10:30:00")]
    [DataRow("cast('2024-01-15 10:30 +05:30' as datetimeoffset(3))", 126, "2024-01-15T10:30:00+05:30")]
    [DataRow("cast('2024-01-15 10:30 +05:30' as datetimeoffset(3))", 127, "2024-01-15T05:00:00Z")]
    [DataRow("cast('10:30' as time(3))", 126, "10:30:00")]
    [DataRow("cast('2024-01-15 10:30:00.5' as datetimeoffset(3))", 126, "2024-01-15T10:30:00.500+00:00")]
    [DataRow("cast('2024-01-15 10:30:00.0000001' as datetime2(7))", 126, "2024-01-15T10:30:00.0000001")]
    public void IsoStyles_DropAllZeroFraction(string source, int style, string expected)
        => AreEqual(expected, ExecuteScalar($"select convert(varchar(40), {source}, {style})"));

    /// <summary>
    /// Style 2 over an empty string is a zero-length value even into
    /// <c>binary(n)</c>, where style 1's <c>'0x'</c> and whitespace pad (probed
    /// 2026-10-06 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void EmptyStringStyle2_IntoBinary_IsEmpty()
    {
        AreEqual("0x01", ExecuteScalar("select convert(varchar(10), convert(binary(3), '', 2) + 0x01, 1)"));
        AreEqual("0x00000001", ExecuteScalar("select convert(varchar(10), convert(binary(3), '0x', 1) + 0x01, 1)"));
        AreEqual("0x00000001", ExecuteScalar("select convert(varchar(10), convert(binary(3), '  ', 2) + 0x01, 1)"));
    }

    /// <summary>
    /// The empty value keeps its zero bytes through a variable, a parameter,
    /// a CAST to its own type and the expressions over it, while a different
    /// <c>binary(n)</c>, a max-typed source and every stored row pad it — the
    /// stored row read back through <c>OUTPUT</c> too (probed 2026-10-17
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("declare @a binary(3) = convert(binary(3), '', 2); select datalength(@a)", 0)]
    [DataRow("declare @a binary(3); set @a = convert(binary(3), '', 2); declare @b binary(3) = @a; select datalength(@b)", 0)]
    [DataRow("declare @a binary(3) = convert(binary(3), '', 2); exec sp_executesql N'select datalength(@p)', N'@p binary(3)', @a", 0)]
    [DataRow("declare @o binary(3); exec sp_executesql N'set @o = convert(binary(3), '''', 2)', N'@o binary(3) output', @o output; select datalength(@o)", 0)]
    [DataRow("select datalength(cast(convert(binary(3), '', 2) as binary(3)))", 0)]
    [DataRow("select datalength(cast(convert(binary(3), '', 2) as binary(4)))", 4)]
    [DataRow("declare @a binary(5) = convert(binary(3), '', 2); select datalength(@a)", 5)]
    [DataRow("select datalength(convert(binary(3), N'', 2))", 0)]
    [DataRow("select datalength(convert(binary(3), cast('' as varchar(max)), 2))", 3)]
    [DataRow("select datalength(coalesce(convert(binary(3), '', 2), 0x01))", 0)]
    [DataRow("select datalength(convert(binary(3), '', 2) + convert(binary(3), '', 2))", 0)]
    [DataRow("select datalength(convert(binary(3), '', 2) + cast(0x01 as binary(1)))", 1)]
    [DataRow("select sql_variant_property(convert(binary(3), '', 2), 'MaxLength')", 3)]
    [DataRow("declare @t table (x binary(3)); insert @t values (convert(binary(3), '', 2)); select datalength(x) from @t", 3)]
    [DataRow("create table #t (x binary(3), y varbinary(5)); insert #t output datalength(inserted.x) values (convert(binary(3), '', 2), null)", 3)]
    [DataRow("create table #t (y varbinary(5)); insert #t values (convert(binary(3), '', 2)); select datalength(y) from #t", 0)]
    [DataRow("create table #t (x binary(3)); insert #t values (0x01); update #t set x = convert(binary(3), '', 2) output datalength(inserted.x)", 3)]
    [DataRow("select convert(binary(3), '', 2) x into #t; select datalength(x) from #t", 3)]
    [DataRow("create table #t (x int); insert #t output datalength(convert(binary(3), '', 2)) values (1)", 0)]
    [DataRow("select datalength(cast(0x01 as binary(4)))", 4)]
    [DataRow("select datalength(cast(1 as binary(2)))", 2)]
    [DataRow("select datalength(cast(newid() as binary(20)))", 20)]
    [DataRow("select datalength(convert(binary(4), '0x', 1))", 4)]
    [DataRow("select datalength(cast(N'a' as binary(4)))", 4)]
    [DataRow("declare @t table (x binary(4)); insert @t values (0x01); select datalength(x) from @t", 4)]
    public void EmptyStringStyle2_IntoBinary_PadsOnlyWhereARowStoresIt(string batch, int expected)
        => AreEqual(expected, ExecuteScalar(batch));

    /// <summary>
    /// The empty value keeps its zero bytes through every intermediate row
    /// that stores nothing — derived tables, CTEs, views, inline TVFs, set
    /// operations, DISTINCT, GROUP BY, aggregates, window functions and sorts
    /// — and compares equal to the padded value, so a group or a DISTINCT
    /// keeps whichever arrived first; a scalar function's RETURN, a static
    /// cursor, and a conversion out of a <c>sql_variant</c> to a
    /// <c>binary(n)</c> pad it, while a stored <c>sql_variant</c> keeps it
    /// (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select datalength(x) from (select convert(binary(3), '', 2) x) d", 0)]
    [DataRow("with c as (select convert(binary(3), '', 2) x) select datalength(x) from c", 0)]
    [DataRow("select top 1 datalength(x) from (select convert(binary(3), '', 2) x union all select cast(0x01 as binary(3))) u", 0)]
    [DataRow("select top 1 datalength(x) from (select convert(binary(3), '', 2) x union select cast(0x01 as binary(3))) u order by x", 0)]
    [DataRow("select datalength(x) from (select distinct convert(binary(3), '', 2) x from (values (1), (2)) v(a)) d", 0)]
    [DataRow("select datalength(x) from (select top 5 convert(binary(3), '', 2) x, a from (values (2), (1)) v(a) order by a) d order by a", 0)]
    [DataRow("select datalength(max(x)) from (select convert(binary(3), '', 2) x) d", 0)]
    [DataRow("select datalength(max(x)) from (select cast(0x000000 as binary(3)) x union all select convert(binary(3), '', 2)) d", 3)]
    [DataRow("select datalength(x) from (select convert(binary(3), '', 2) x from (values (1), (2)) v(a)) d group by x", 0)]
    [DataRow("select count(*) from (select convert(binary(3), '', 2) x union all select cast(0x000000 as binary(3))) d group by x", 2)]
    [DataRow("select datalength(x) from (select distinct x from (select convert(binary(3), '', 2) x union all select cast(0x000000 as binary(3))) d) e", 0)]
    [DataRow("select top 1 datalength(lag(x) over (order by a)) from (select convert(binary(3), '', 2) x, a from (values (1), (2)) v(a)) d order by a desc", 0)]
    [DataRow("select datalength(x) from (select convert(binary(3), '', 2) x, a from (values (1), (2)) v(a)) d order by a offset 1 rows", 0)]
    [DataRow("select datalength(x) from (values (1)) v(a) cross apply (select convert(binary(3), '', 2) x) c", 0)]
    [DataRow("select datalength((select convert(binary(3), '', 2)))", 0)]
    [DataRow("select datalength(x) from (select convert(binary(3), '', 2) x intersect select cast(0x000000 as binary(3))) d", 0)]
    [DataRow("create table #t (a int); insert #t values (1); select datalength(d.x) from #t cross join (select convert(binary(3), '', 2) x) d", 0)]
    [DataRow("create function dbo.f() returns binary(3) as begin return convert(binary(3), '', 2) end", 3, "select datalength(dbo.f())")]
    [DataRow("create function dbo.f() returns table as return select convert(binary(3), '', 2) x", 0, "select datalength(x) from dbo.f()")]
    [DataRow("create view dbo.v as select convert(binary(3), '', 2) x", 0, "select datalength(x) from dbo.v")]
    [DataRow("create table #k (id int primary key); insert #k values (1); declare @x binary(3); declare c cursor dynamic for select convert(binary(3), '', 2) from #k; open c; fetch c into @x; close c; deallocate c; select datalength(@x)", 0)]
    [DataRow("create table #k (id int primary key); insert #k values (1); declare @x binary(3); declare c cursor static for select convert(binary(3), '', 2) from #k; open c; fetch c into @x; close c; deallocate c; select datalength(@x)", 3)]
    [DataRow("create table #s (v sql_variant); insert #s values (convert(binary(3), '', 2)); select datalength(v) from #s", 0)]
    [DataRow("create table #s (v sql_variant); insert #s values (convert(binary(3), '', 2)); select sql_variant_property(v, 'MaxLength') from #s", 3)]
    [DataRow("create table #s (v sql_variant); insert #s values (convert(binary(3), '', 2)); select datalength(cast(v as binary(3))) from #s", 3)]
    [DataRow("create table #s (v sql_variant); insert #s values (convert(binary(3), '', 2)); select datalength(cast(v as varbinary(5))) from #s", 0)]
    [DataRow("create table #s (v sql_variant); insert #s values (convert(binary(3), '', 2)); select count(*) from #s where v = cast(0x000000 as binary(3))", 1)]
    public void EmptyStringStyle2_IntoBinary_KeepsItsLengthThroughIntermediateRows(string batch, int expected, string? query = null)
        => AreEqual(expected, query is null ? ExecuteScalar(batch) : new Simulation().ExecuteBatchesScalar(batch, query));

    /// <summary>
    /// A client reads the empty value at its own length from a result column,
    /// whether a variable, a derived table or a sort produced it (probed
    /// 2026-10-17 against SQL Server 2025 through SqlClient).
    /// </summary>
    [TestMethod]
    [DataRow("declare @b binary(3) = convert(binary(3), '', 2); select @b", 0)]
    [DataRow("select x from (select convert(binary(3), '', 2) x) d", 0)]
    [DataRow("select x from (values (convert(binary(3), '', 2)), (cast(0x01 as binary(3)))) v(x) order by x", 0)]
    [DataRow("select x from (select convert(binary(3), '', 2) x) d order by x", 0)]
    public void EmptyStringStyle2_IntoBinary_ReachesTheClientUnpadded(string query, int expected)
        => HasCount(expected, (byte[])ExecuteScalar(query)!);

    /// <summary>
    /// A <c>sql_variant</c> converts as the value it holds, so the style
    /// applies to that value (probed 2026-10-15 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("cast(cast('2020-01-02 03:04:05' as datetime) as sql_variant)", 121, "2020-01-02 03:04:05.000")]
    [DataRow("cast(cast('2020-01-02 03:04:05' as datetime) as sql_variant)", 101, "01/02/2020")]
    [DataRow("cast(1.5e0 as sql_variant)", 2, "1.500000000000000e+000")]
    [DataRow("cast(0x41 as sql_variant)", 1, "0x41")]
    public void VariantSource_TakesTheStyleOfItsValue(string source, int style, string expected)
        => AreEqual(expected, ExecuteScalar($"select convert(varchar(30), {source}, {style})"));

    /// <summary>
    /// A styled conversion reads a time's minutes and seconds at one digit or
    /// two, as the unstyled one does, and a clock reading whose field is out
    /// of range is the legacy targets' Msg 242, naming the source's own type
    /// (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("N'2026-10-16 0:0:5'", 120, "2026-10-16 00:00:05")]
    [DataRow("N'1900-1-1 0:0:0'", 120, "1900-01-01 00:00:00")]
    [DataRow("N'2026-10-16 0:0:5'", 121, "2026-10-16 00:00:05")]
    [DataRow("N'10/16/2026 0:0:5'", 101, "2026-10-16 00:00:05")]
    [DataRow("N'10:5'", 120, "1900-01-01 10:05:00")]
    public void StyledInput_TakesSingleDigitClockFields(string input, int style, string expected)
        => AreEqual(expected, ExecuteScalar($"select convert(varchar(19), convert(datetime, {input}, {style}), 120)"));

    [TestMethod]
    [DataRow("N'2026-10-16 0:60:0'", "datetime", "The conversion of a nvarchar data type to a datetime data type resulted in an out-of-range value.")]
    [DataRow("N'2026-10-16 24:0:0'", "datetime", "The conversion of a nvarchar data type to a datetime data type resulted in an out-of-range value.")]
    [DataRow("N'2026-2-30 0:0:0'", "datetime", "The conversion of a nvarchar data type to a datetime data type resulted in an out-of-range value.")]
    [DataRow("N'0:60:0'", "datetime", "The conversion of a nvarchar data type to a datetime data type resulted in an out-of-range value.")]
    [DataRow("'2026-10-16 0:60:0'", "smalldatetime", "The conversion of a varchar data type to a smalldatetime data type resulted in an out-of-range value.")]
    public void StyledInput_ClockFieldOutOfRange_IsMsg242(string input, string target, string message)
        => new Simulation().AssertSqlError($"select convert({target}, {input}, 120)", 242, message);

    /// <summary>
    /// Hour 24 is out of range in every styled form, never the next day's
    /// midnight (probed 2026-10-16 against SQL Server 2025): the legacy pair
    /// reports Msg 242, the modern types Msg 241.
    /// </summary>
    [TestMethod]
    [DataRow("datetime", "'2026-10-16 24:0:0'", 120, 242)]
    [DataRow("datetime", "'2026-10-16 24:00'", 120, 242)]
    [DataRow("datetime", "'2026-10-16 24:00:00.000'", 121, 242)]
    [DataRow("datetime", "'2026-10-16 24:00:00:000'", 121, 242)]
    [DataRow("smalldatetime", "'2026-10-16 24:00'", 120, 242)]
    [DataRow("datetime", "'20261016 24:00'", 112, 242)]
    [DataRow("datetime", "'Oct 16 2026 24:00'", 100, 242)]
    [DataRow("datetime", "'10/16/2026 24:00'", 101, 242)]
    [DataRow("datetime", "'16/10/2026 24:00:00'", 103, 242)]
    [DataRow("datetime", "'24:00'", 108, 242)]
    [DataRow("datetime", "'24:00:00:000'", 114, 242)]
    [DataRow("datetime", "'2026-10-16T24:00:00'", 126, 242)]
    [DataRow("datetime", "'2026-10-16 24:00'", 0, 242)]
    [DataRow("datetime2", "'2026-10-16 24:0:0'", 120, 241)]
    [DataRow("datetime2", "'2026-10-16 24:00:00.000'", 121, 241)]
    [DataRow("datetime2", "'20261016 24:00'", 112, 241)]
    [DataRow("datetime2", "'Oct 16 2026 24:00'", 100, 241)]
    [DataRow("datetime2", "'10/16/2026 24:00'", 101, 241)]
    [DataRow("datetime2", "'24:00:00'", 108, 241)]
    [DataRow("datetime2", "'2026-10-16T24:00:00'", 126, 241)]
    [DataRow("datetimeoffset", "'2026-10-16 24:00'", 120, 241)]
    [DataRow("time", "'24:00'", 108, 241)]
    [DataRow("time", "'24:00:00'", 114, 241)]
    public void StyledInput_Hour24_IsRefused(string target, string input, int style, int number)
        => _ = new Simulation().AssertSqlError($"select convert({target}, {input}, {style})", number);

    /// <summary>
    /// A clock field out of range is Msg 242 on the legacy pair whatever the
    /// seconds carry and whichever date form leads, while a fraction or colon
    /// milliseconds too long to read is a format failure (probed 2026-10-16
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("'2026-10-16 0:60:0.000'", 121, 242)]
    [DataRow("'2026-10-16 0:0:60.5'", 121, 242)]
    [DataRow("'2026-10-16 0:60:0:000'", 121, 242)]
    [DataRow("'2026-10-16 0:0:0:1000'", 121, 241)]
    [DataRow("'2026-10-16 0:0:0.12345678'", 121, 241)]
    [DataRow("'Oct 16 2026 0:60'", 100, 242)]
    [DataRow("'20261016 0:60'", 112, 242)]
    [DataRow("'0:60:00.000'", 114, 242)]
    public void StyledInput_ClockFieldOutOfRange_BySecondsAndDateForm(string input, int style, int number)
        => _ = new Simulation().AssertSqlError($"select convert(datetime, {input}, {style})", number);
}
