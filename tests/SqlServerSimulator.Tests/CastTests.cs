using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

[TestClass]
public sealed class CastTests
{
    [TestMethod]
    [DataRow("cast(1 as int)", 1)]
    [DataRow("cast(1 as bigint)", 1L)]
    [DataRow("cast(1 as smallint)", (short)1)]
    [DataRow("cast(255 as tinyint)", (byte)255)]
    [DataRow("cast(1 as bit)", true)]
    [DataRow("cast(0 as bit)", false)]
    [DataRow("cast(-1 as int)", -1)]              // regression: unary minus inside CAST
    [DataRow("cast(-(2 + 3) as int)", -5)]        // unary minus + parenthesized
    public void Cast(string expression, object expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void Cast_NullPassesThroughWithRetargetedType() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select cast(null as int)"));

    [TestMethod]
    [DataRow("cast(cast(1.5 as float) as decimal(9,2))")]   // float -> decimal
    [DataRow("cast(cast(1.5 as real) as decimal(9,2))")]    // real  -> decimal
    public void FloatFamily_ToDecimal_IsAllowed(string expression) =>
        AreEqual(1.5m, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void FloatValue_AssignedToDecimalColumn_Coerces()
    {
        // ODBC / pyodbc binds a Python float parameter as float, so SQLAlchemy's
        // insert of a decimal value lands as a float-to-decimal assignment —
        // permitted (implicit), not the Msg 529 explicit-conversion rejection.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (d decimal(9,2))");
        _ = sim.ExecuteNonQuery("insert t values (cast(91.5 as float))");
        AreEqual(91.5m, sim.ExecuteScalar("select d from t"));
    }

    [TestMethod]
    public void FloatToDecimal_OutOfRange_RaisesMsg8115() =>
        // Past .NET decimal's range: the conversion overflows to Msg 8115,
        // matching real's arithmetic-overflow error rather than succeeding.
        _ = new Simulation().AssertSqlError("select cast(cast(1e30 as float) as decimal(9,2))", 8115);

    [TestMethod]
    // The Msg 220 state is target-keyed: tinyint 2, smallint 1
    // (probe-confirmed 2026-07-31).
    [DataRow("select cast(300 as tinyint)", "tinyint", "300", (byte)2)]
    [DataRow("select cast(99999 as smallint)", "smallint", "99999", (byte)1)]
    [DataRow("select cast(-1 as tinyint)", "tinyint", "-1", (byte)2)]
    [DataRow("select convert(tinyint, 300)", "tinyint", "300", (byte)2)]
    [DataRow("select cast(cast(70000 as int) as smallint)", "smallint", "70000", (byte)1)]
    public void Cast_IntegerNarrowingOverflow_RaisesMsg220WithValue(string sql, string type, string value, byte state)
    {
        var ex = new Simulation().AssertSqlError(sql, 220);
        AreEqual($"Arithmetic overflow error for data type {type}, value = {value}.", ex.Message);
        AreEqual(state, ex.State);
    }

    [TestMethod]
    // bigint source can exceed real's 32-bit %ld slot, so it keeps the generic
    // Msg 8115; likewise a wider (int) target and a non-integer (decimal) source.
    [DataRow("select cast(cast(300 as bigint) as tinyint)")]
    [DataRow("select cast(9999999999 as int)")]
    [DataRow("select cast(300.0 as tinyint)")]
    public void Cast_NonIntegerNarrowNarrowingOverflow_RaisesMsg8115(string sql) =>
        Contains("Arithmetic overflow", AssertSqlError(sql, 8115).Message);

    /// <summary>
    /// float/real sources report the value-bearing Msg 232 with six
    /// fractional digits, state keyed by target (tinyint 1, smallint 2,
    /// int 3); a bigint target keeps the generic Msg 8115. Probe-confirmed
    /// against SQL Server 2025 (2026-07-31).
    /// </summary>
    [TestMethod]
    [DataRow("select cast(cast(300 as float) as tinyint)", "tinyint", "300.000000", (byte)1)]
    [DataRow("select cast(cast(300 as real) as tinyint)", "tinyint", "300.000000", (byte)1)]
    [DataRow("select cast(cast(70000 as float) as smallint)", "smallint", "70000.000000", (byte)2)]
    [DataRow("select cast(cast(3000000000.5 as float) as int)", "int", "3000000000.500000", (byte)3)]
    public void Cast_FloatOverflow_RaisesMsg232WithValue(string sql, string type, string value, byte state)
    {
        var ex = new Simulation().AssertSqlError(sql, 232);
        AreEqual($"Arithmetic overflow error for type {type}, value = {value}.", ex.Message);
        AreEqual(state, ex.State);
    }

    [TestMethod]
    public void Cast_FloatOverflow_BigintTarget_RaisesMsg8115() =>
        Contains("bigint", AssertSqlError("select cast(cast(1e19 as float) as bigint)", 8115).Message);

    /// <summary>
    /// money splinters per target — Msg 232 state 11 for tinyint, Msg 220
    /// state 7 for smallint with the value in money's ×10000 tick
    /// representation, Msg 237 for int — while smallmoney keeps the generic
    /// Msg 8115 everywhere. Probe-confirmed against SQL Server 2025
    /// (2026-07-31).
    /// </summary>
    [TestMethod]
    public void Cast_MoneyOverflow_SplintersPerTarget()
    {
        var tiny = new Simulation().AssertSqlError("select cast(cast(400 as money) as tinyint)", 232);
        AreEqual("Arithmetic overflow error for type tinyint, value = 400.000000.", tiny.Message);
        AreEqual((byte)11, tiny.State);

        var small = new Simulation().AssertSqlError("select cast(cast(70000 as money) as smallint)", 220);
        AreEqual("Arithmetic overflow error for data type smallint, value = 700000000.", small.Message);
        AreEqual((byte)7, small.State);

        AreEqual(
            "There is insufficient result space to convert a money value to int.",
            AssertSqlError("select cast(cast(99999999999 as money) as int)", 237).Message);

        Contains("tinyint", AssertSqlError("select cast(cast(300 as smallmoney) as tinyint)", 8115).Message);
    }

    [TestMethod]
    public void TryCast_IntegerNarrowingOverflow_ReturnsNull() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select try_cast(300 as tinyint)"));

    [TestMethod]
    [DataRow("cast('42' as int)", 42)]
    [DataRow("cast('-42' as int)", -42)]
    [DataRow("cast('+42' as int)", 42)]
    [DataRow("cast('  42  ' as int)", 42)]      // whitespace tolerated
    [DataRow("cast('007' as int)", 7)]          // leading zeros fine
    [DataRow("cast('' as int)", 0)]             // empty → 0
    [DataRow("cast('   ' as int)", 0)]          // whitespace-only → 0
    public void Cast_StringToInt32(string expression, int expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    [DataRow("'abc'", "Conversion failed when converting the varchar value 'abc' to data type int.")]
    [DataRow("'42.5'", "Conversion failed when converting the varchar value '42.5' to data type int.")]
    [DataRow("'0x42'", "Conversion failed when converting the varchar value '0x42' to data type int.")]
    public void Cast_BadStringToInt32_RaisesMsg245(string source, string expected) =>
        AssertSqlMessage($"select cast({source} as int)", expected);

    [TestMethod]
    public void Cast_NVarcharToInt32_UsesNVarcharInErrorMessage() =>
        AssertSqlMessage("select cast(N'abc' as int)", "Conversion failed when converting the nvarchar value 'abc' to data type int.");

    [TestMethod]
    public void Cast_StringOverflow_TinyInt_RaisesMsg244WithINT1() =>
        AssertSqlMessage("select cast('300' as tinyint)", "The conversion of the varchar value '300' overflowed an INT1 column. Use a larger integer column.");

    [TestMethod]
    public void Cast_StringOverflow_SmallInt_RaisesMsg244WithINT2() =>
        AssertSqlMessage("select cast('99999' as smallint)", "The conversion of the varchar value '99999' overflowed an INT2 column. Use a larger integer column.");

    [TestMethod]
    // Msg 244's state is target-keyed: INT1 1, INT2 2 (probe-confirmed
    // 2026-07-31).
    public void Cast_StringOverflow_StateIsTargetKeyed()
    {
        AreEqual((byte)1, new Simulation().AssertSqlError("select cast('300' as tinyint)", 244).State);
        AreEqual((byte)2, new Simulation().AssertSqlError("select cast('99999' as smallint)", 244).State);
    }

    [TestMethod]
    public void Cast_StringOverflow_Int_RaisesMsg248() =>
        AssertSqlMessage("select cast('99999999999' as int)", "The conversion of the varchar value '99999999999' overflowed an int column.");

    [TestMethod]
    public void Cast_StringOverflow_BigInt_RaisesMsg8115()
    {
        var ex = AssertSqlError("select cast('99999999999999999999' as bigint)", 8115);
        Contains("Arithmetic overflow", ex.Message);
        Contains("bigint", ex.Message);
    }

    [TestMethod]
    [DataRow("'1'", true)]
    [DataRow("'0'", false)]
    [DataRow("'true'", true)]
    [DataRow("'TRUE'", true)]
    [DataRow("'false'", false)]
    [DataRow("'FALSE'", false)]
    [DataRow("'  true  '", true)]       // surrounding whitespace tolerated
    [DataRow("'2'", true)]              // any non-zero numeric → true
    [DataRow("'-1'", true)]
    [DataRow("'000'", false)]           // all-zero digit string → false
    [DataRow("''", false)]              // empty → false
    [DataRow("'   '", false)]           // whitespace-only → false
    [DataRow("'99999999999999999999'", true)]   // exceeds long but bit ignores magnitude
    public void Cast_StringToBit(string source, bool expected) =>
        AreEqual(expected, ExecuteScalar($"select cast({source} as bit)"));

    [TestMethod]
    [DataRow("'yes'")]
    [DataRow("'no'")]
    [DataRow("'t'")]
    [DataRow("'truex'")]
    [DataRow("'1.0'")]              // decimal point not accepted even for bit
    public void Cast_BadStringToBit_RaisesMsg245(string source)
    {
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar($"select cast({source} as bit)"));
        Contains("Conversion failed", ex.Message);
        Contains("to data type bit", ex.Message);
    }

    [TestMethod]
    [DataRow("cast(42 as varchar(10))", "42")]
    [DataRow("cast(-42 as varchar(10))", "-42")]
    [DataRow("cast(0 as varchar(10))", "0")]
    [DataRow("cast(cast(255 as tinyint) as varchar(5))", "255")]
    [DataRow("cast(cast(1 as bit) as varchar(5))", "1")]
    [DataRow("cast(cast(0 as bit) as varchar(5))", "0")]
    public void Cast_IntegerToString(string expression, string expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void Cast_BigIntToVarchar_PreservesFullRange()
    {
        // Numeric literal tokens are int-bounded; source bigint constructed via string parse.
        AreEqual("9223372036854775807", ExecuteScalar("select cast(cast('9223372036854775807' as bigint) as varchar(30))"));
    }

    [TestMethod]
    [DataRow("cast('2026-05-04' as date)", "2026-05-04")]
    [DataRow("cast('20260504' as date)", "2026-05-04")]
    [DataRow("cast('2026-05-04T13:45:30' as date)", "2026-05-04")]
    [DataRow("cast(N'2026-05-04' as date)", "2026-05-04")]
    // Year-first with a slash / dot separator: unambiguous (4-digit year leads)
    // and accepted by real SQL Server's default parse. The `.dates()` /
    // `.datetimes()` date-truncation an ORM emits builds these (Django over
    // mssql-django) — a plain-`-`-only parser rejected them (Msg 241).
    [DataRow("cast('2026/05/04' as date)", "2026-05-04")]
    [DataRow("cast('2026/5/4' as date)", "2026-05-04")]
    [DataRow("cast('2026.05.04' as date)", "2026-05-04")]
    [DataRow("cast('2026/01/01' as datetime2)", "2026-01-01")]
    [DataRow("convert(datetime2, '2026/06/15')", "2026-06-15")]
    public void Cast_StringToDate(string expression, string expectedIso)
    {
        var dt = IsInstanceOfType<DateTime>(ExecuteScalar($"select {expression}"));
        AreEqual(DateTime.Parse(expectedIso, System.Globalization.CultureInfo.InvariantCulture), dt);
    }

    [TestMethod]
    [DataRow("not a date")]
    [DataRow("2026-13-01")]
    public void Cast_BadStringToDate_RaisesConversionFailed(string text) =>
        AssertSqlMessage($"select cast('{text}' as date)", "Conversion failed when converting date and/or time from character string.");

    [TestMethod]
    [DataRow("cast(cast('2026-05-04' as date) as varchar(10))", "2026-05-04")]
    [DataRow("cast(cast('2026-05-04' as date) as nvarchar(10))", "2026-05-04")]
    public void Cast_DateToString(string expression, string expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void Cast_DateNullPassesThrough() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select cast(cast(null as date) as varchar(10))"));

    [TestMethod]
    [DataRow("cast('2026-05-04 13:45:30' as datetime2(0))", "2026-05-04T13:45:30")]
    [DataRow("cast('2026-05-04 13:45:30.123' as datetime2(3))", "2026-05-04T13:45:30.123")]
    [DataRow("cast('2026-05-04T13:45:30.1234567' as datetime2(7))", "2026-05-04T13:45:30.1234567")]
    public void Cast_StringToDateTime2(string expression, string expectedIso)
    {
        var dt = IsInstanceOfType<DateTime>(ExecuteScalar($"select {expression}"));
        AreEqual(DateTime.Parse(expectedIso, System.Globalization.CultureInfo.InvariantCulture), dt);
    }

    [TestMethod]
    [DataRow("cast(cast('2026-05-04 13:45:30' as datetime2(0)) as varchar(20))", "2026-05-04 13:45:30")]
    [DataRow("cast(cast('2026-05-04 13:45:30.123' as datetime2(3)) as varchar(25))", "2026-05-04 13:45:30.123")]
    [DataRow("cast(cast('2026-05-04 13:45:30.1234567' as datetime2(7)) as varchar(30))", "2026-05-04 13:45:30.1234567")]
    public void Cast_DateTime2ToString(string expression, string expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void Cast_DateTime2_NarrowingPrecisionRoundsHalfUp()
    {
        var dt = IsInstanceOfType<DateTime>(ExecuteScalar("select cast(cast('2026-05-04 13:45:30.5' as datetime2(7)) as datetime2(0))"));
        AreEqual(new DateTime(2026, 5, 4, 13, 45, 31), dt);
    }

    /// <summary>
    /// Rounding that would carry past <c>9999-12-31 23:59:59.9999999</c>
    /// truncates instead, whatever the source; below the maximum the same
    /// fraction still rounds up across midnight.
    /// </summary>
    [TestMethod]
    [DataRow("cast('9999-12-31 23:59:59.9999999' as datetime2(0))", "9999-12-31T23:59:59")]
    [DataRow("cast('9999-12-31 23:59:59.9999999' as datetime2(3))", "9999-12-31T23:59:59.999")]
    [DataRow("cast('9999-12-31 23:59:59.5' as datetime2(0))", "9999-12-31T23:59:59")]
    [DataRow("cast(cast('9999-12-31 23:59:59.9999999' as datetime2) as datetime2(1))", "9999-12-31T23:59:59.9")]
    [DataRow("convert(datetime2(0), '9999-12-31T23:59:59.9999999')", "9999-12-31T23:59:59")]
    [DataRow("cast('2024-01-01 23:59:59.9999999' as datetime2(0))", "2024-01-02T00:00:00")]
    public void Cast_DateTime2_RoundingPastTheMaximumTruncates(string expression, string expectedIso) =>
        AreEqual(DateTime.Parse(expectedIso, CultureInfo.InvariantCulture), ExecuteScalar($"select {expression}"));

    /// <summary>
    /// A <c>datetimeoffset</c> truncates when rounding would carry either its
    /// local or its UTC instant past the maximum.
    /// </summary>
    [TestMethod]
    [DataRow("9999-12-31 23:59:59.9999999 +00:00", "9999-12-31T23:59:59+00:00")]
    [DataRow("9999-12-31 18:59:59.9999999 -05:00", "9999-12-31T18:59:59-05:00")]
    [DataRow("9999-12-31 23:59:59.9999999 +05:00", "9999-12-31T23:59:59+05:00")]
    public void Cast_DateTimeOffset_RoundingPastTheMaximumTruncates(string input, string expectedIso)
    {
        var actual = IsInstanceOfType<DateTimeOffset>(ExecuteScalar($"select cast('{input}' as datetimeoffset(0))"));
        var expected = DateTimeOffset.Parse(expectedIso, CultureInfo.InvariantCulture);
        AreEqual(expected.DateTime, actual.DateTime);
        AreEqual(expected.Offset, actual.Offset);
    }

    [TestMethod]
    public void Cast_DateToDateTime2_AppliesMidnight() =>
        AreEqual(new DateTime(2026, 5, 4), IsInstanceOfType<DateTime>(ExecuteScalar("select cast(cast('2026-05-04' as date) as datetime2(7))")));

    [TestMethod]
    public void Cast_DateTime2ToDate_DropsTimePortion() =>
        AreEqual(new DateTime(2026, 5, 4), IsInstanceOfType<DateTime>(ExecuteScalar("select cast(cast('2026-05-04 13:45:30' as datetime2(7)) as date)")));

    [TestMethod]
    public void Cast_DateTime2NullPassesThrough() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select cast(cast(null as datetime2(7)) as varchar(30))"));

    [TestMethod]
    [DataRow("cast('13:45:30' as time(0))", "13:45:30")]
    [DataRow("cast('13:45:30.123' as time(3))", "13:45:30.123")]
    [DataRow("cast('13:45:30.1234567' as time(7))", "13:45:30.1234567")]
    [DataRow("cast('00:00:00' as time(7))", "00:00:00")]
    public void Cast_StringToTime(string expression, string expected)
    {
        var ts = IsInstanceOfType<TimeSpan>(ExecuteScalar($"select {expression}"));
        AreEqual(TimeSpan.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), ts);
    }

    [TestMethod]
    [DataRow("not a time")]
    [DataRow("25:00:00")]                               // out of [0,24)
    [DataRow("13:45:99")]
    public void Cast_BadStringToTime_RaisesConversionFailed(string text) =>
        AssertSqlMessage($"select cast('{text}' as time(7))", "Conversion failed when converting date and/or time from character string.");

    [TestMethod]
    [DataRow("cast(cast('13:45:30' as time(0)) as varchar(20))", "13:45:30")]
    [DataRow("cast(cast('13:45:30.123' as time(3)) as varchar(20))", "13:45:30.123")]
    [DataRow("cast(cast('13:45:30.1234567' as time(7)) as varchar(20))", "13:45:30.1234567")]
    public void Cast_TimeToString(string expression, string expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void Cast_Time_NarrowingPrecisionRoundsHalfUp() =>
        AreEqual(new TimeSpan(13, 45, 31), IsInstanceOfType<TimeSpan>(ExecuteScalar("select cast(cast('13:45:30.5' as time(7)) as time(0))")));

    [TestMethod]
    public void Cast_DateTime2ToTime_DropsDatePortion() =>
        AreEqual(new TimeSpan(13, 45, 30), IsInstanceOfType<TimeSpan>(ExecuteScalar("select cast(cast('2026-05-04 13:45:30' as datetime2(7)) as time(7))")));

    [TestMethod]
    public void Cast_TimeToDateTime2_FillsLegacyDate()
    {
        // SQL Server fills date portion with 1900-01-01 for time → datetime2.
        AreEqual(new DateTime(1900, 1, 1, 13, 45, 30), IsInstanceOfType<DateTime>(ExecuteScalar("select cast(cast('13:45:30' as time(7)) as datetime2(7))")));
    }

    [TestMethod]
    public void Cast_TimeNullPassesThrough() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select cast(cast(null as time(7)) as varchar(20))"));

    [TestMethod]
    [DataRow("cast('2026-05-04 13:45:30 -07:00' as datetimeoffset(0))", "2026-05-04T13:45:30-07:00")]
    [DataRow("cast('2026-05-04 13:45:30.123 +03:00' as datetimeoffset(3))", "2026-05-04T13:45:30.123+03:00")]
    [DataRow("cast('2026-05-04 13:45:30.1234567 +00:00' as datetimeoffset(7))", "2026-05-04T13:45:30.1234567+00:00")]
    public void Cast_StringToDateTimeOffset(string expression, string expectedIso)
    {
        var dto = IsInstanceOfType<DateTimeOffset>(ExecuteScalar($"select {expression}"));
        AreEqual(DateTimeOffset.Parse(expectedIso, System.Globalization.CultureInfo.InvariantCulture), dto);
    }

    [TestMethod]
    public void Cast_StringWithoutOffsetToDateTimeOffset_AssumesUtc()
    {
        var dto = IsInstanceOfType<DateTimeOffset>(ExecuteScalar("select cast('2026-05-04 13:45:30' as datetimeoffset(0))"));
        AreEqual(new DateTimeOffset(2026, 5, 4, 13, 45, 30, TimeSpan.Zero), dto);
        AreEqual(TimeSpan.Zero, dto.Offset);
    }

    [TestMethod]
    [DataRow("not a datetimeoffset")]
    [DataRow("2026-13-01 13:45:30 +00:00")]
    public void Cast_BadStringToDateTimeOffset_RaisesConversionFailed(string text) =>
        AssertSqlMessage($"select cast('{text}' as datetimeoffset(7))", "Conversion failed when converting date and/or time from character string.");

    [TestMethod]
    [DataRow("cast(cast('2026-05-04 13:45:30 -07:00' as datetimeoffset(0)) as varchar(40))", "2026-05-04 13:45:30 -07:00")]
    [DataRow("cast(cast('2026-05-04 13:45:30.123 +03:00' as datetimeoffset(3)) as varchar(40))", "2026-05-04 13:45:30.123 +03:00")]
    public void Cast_DateTimeOffsetToString(string expression, string expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void Cast_DateTimeOffset_NarrowingPrecisionRoundsHalfUp()
    {
        var dto = IsInstanceOfType<DateTimeOffset>(ExecuteScalar("select cast(cast('2026-05-04 13:45:30.5 -07:00' as datetimeoffset(7)) as datetimeoffset(0))"));
        AreEqual(new DateTimeOffset(2026, 5, 4, 13, 45, 31, TimeSpan.FromHours(-7)), dto);
    }

    [TestMethod]
    public void Cast_DateTime2ToDateTimeOffset_AssumesZeroOffset()
    {
        var dto = IsInstanceOfType<DateTimeOffset>(ExecuteScalar("select cast(cast('2026-05-04 13:45:30' as datetime2(7)) as datetimeoffset(7))"));
        AreEqual(new DateTimeOffset(2026, 5, 4, 13, 45, 30, TimeSpan.Zero), dto);
    }

    [TestMethod]
    public void Cast_DateTimeOffsetToDateTime2_DropsOffset()
    {
        // datetimeoffset → datetime2 returns the LOCAL wall-clock and discards the offset.
        AreEqual(new DateTime(2026, 5, 4, 13, 45, 30), IsInstanceOfType<DateTime>(ExecuteScalar("select cast(cast('2026-05-04 13:45:30 -07:00' as datetimeoffset(7)) as datetime2(7))")));
    }

    [TestMethod]
    public void Cast_DateToDateTimeOffset_AppliesMidnightAndZeroOffset() =>
        AreEqual(new DateTimeOffset(2026, 5, 4, 0, 0, 0, TimeSpan.Zero), IsInstanceOfType<DateTimeOffset>(ExecuteScalar("select cast(cast('2026-05-04' as date) as datetimeoffset(7))")));

    [TestMethod]
    public void Cast_DateTimeOffsetToDate_DropsTimeAndOffset()
    {
        // Local date, not the UTC-shifted one.
        AreEqual(new DateTime(2026, 5, 4), IsInstanceOfType<DateTime>(ExecuteScalar("select cast(cast('2026-05-04 23:45:30 -07:00' as datetimeoffset(7)) as date)")));
    }

    [TestMethod]
    public void Cast_TimeToDateTimeOffset_FillsLegacyDateAndZeroOffset() =>
        AreEqual(new DateTimeOffset(1900, 1, 1, 13, 45, 30, TimeSpan.Zero), IsInstanceOfType<DateTimeOffset>(ExecuteScalar("select cast(cast('13:45:30' as time(7)) as datetimeoffset(7))")));

    [TestMethod]
    public void Cast_DateTimeOffsetToTime_DropsDateAndOffset() =>
        AreEqual(new TimeSpan(13, 45, 30), IsInstanceOfType<TimeSpan>(ExecuteScalar("select cast(cast('2026-05-04 13:45:30 -07:00' as datetimeoffset(7)) as time(7))")));

    [TestMethod]
    public void Cast_DateTimeOffsetNullPassesThrough() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select cast(cast(null as datetimeoffset(7)) as varchar(40))"));

    [TestMethod]
    public void Cast_UnknownTypeName_RaisesMsg243() =>
        AssertSqlMessage("select cast('x' as intz)", "Type intz is not a defined system type.");

    [TestMethod]
    public void Cast_LengthSpecifierOnFixedType_RaisesMsg291()
    {
        // Note: SQL Server's Msg 291 message lacks a trailing period.
        AssertSqlMessage("select cast('x' as int(4))", "CAST or CONVERT: invalid attributes specified for type 'int'");
    }

    [TestMethod]
    public void Cast_VarcharSizeExceedsMaximum_UsesTypeWording()
    {
        // CAST form of Msg 131 says "given to the type 'T'" rather than column-context "given to the column 'V'".
        AssertSqlMessage("select cast('x' as varchar(8001))", "The size (8001) given to the type 'varchar' exceeds the maximum allowed for any data type (8000).");
    }

    [TestMethod]
    public void Cast_VarbinarySizeExceedsMaximum_UsesTypeWording() =>
        AssertSqlMessage("select cast(0xAB as varbinary(8001))", "The size (8001) given to the type 'varbinary' exceeds the maximum allowed for any data type (8000).");

    [TestMethod]
    public void Cast_NVarcharSizeExceedsMaximum_UsesConvertSpecificationWording() =>
        AssertSqlMessage("select cast(N'x' as nvarchar(4001))", "The size (4001) given to the convert specification 'nvarchar' exceeds the maximum allowed for any data type (4000).");

    [TestMethod]
    public void Cast_InvalidScale_OnLine1_PrefixesLine1()
    {
        // Msg 1002 is one of the few SQL Server errors that puts the line number into the message text itself.
        AssertSqlMessage("select cast('x' as datetime2(8))", "Line 1: Specified scale 8 is invalid.");
    }

    [TestMethod]
    public void Cast_InvalidScale_OnLaterLine_PrefixesActualLine()
    {
        // Line N tracks the line of the offending type token. Single-statement form so ExecuteScalar surfaces the parse error immediately.
        AssertSqlMessage("\n\nselect cast('x' as datetime2(8))", "Line 3: Specified scale 8 is invalid.");
    }

    [TestMethod]
    public void Cast_InvalidScale_InLaterStatementOfBatch_FailsTheBatch()
    {
        // The batch compiles before any of it runs, so the error in statement 3
        // is the batch's whole response, raised by ExecuteReader.
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select 1;\nselect 2;\nselect cast('x' as datetime2(8))");
        var ex = Throws<SimulatedSqlException>(command.ExecuteReader);
        AreEqual("Line 3: Specified scale 8 is invalid.", ex.Message);
    }

    [TestMethod]
    [DataRow("date")]
    [DataRow("datetime2")]
    [DataRow("time")]
    [DataRow("datetimeoffset")]
    public void Cast_IntToNonLegacyDateType_RaisesMsg529(string targetType)
    {
        // Only legacy datetime/smalldatetime accept integer casts; non-legacy types reject with Msg 529.
        AssertSqlMessage($"select cast(0 as {targetType})", $"Explicit conversion from data type int to {targetType} is not allowed.");
    }

    [TestMethod]
    [DataRow("date")]
    [DataRow("datetime2")]
    [DataRow("time")]
    [DataRow("datetimeoffset")]
    public void Cast_NonLegacyDateTypeToInt_RaisesMsg529(string sourceType)
    {
        var seed = sourceType == "time" ? "12:00:00" : "2024-01-15";
        AssertSqlMessage($"select cast(cast('{seed}' as {sourceType}) as int)", $"Explicit conversion from data type {sourceType} to int is not allowed.");
    }

    // image → any string family is a disallowed explicit conversion (Msg 529),
    // not a byte reinterpretation like varbinary → string. The target renders
    // with its "(max)" suffix for the MAX form but drops a bounded declared
    // length to the root name — probe-confirmed against SQL Server 2025 and
    // surfaced by tiberius (the sim previously raised a generic Msg 50000
    // "No coercion implemented").
    [TestMethod]
    [DataRow("nvarchar(max)", "nvarchar(max)")]
    [DataRow("varchar(max)", "varchar(max)")]
    [DataRow("nvarchar(10)", "nvarchar")]
    [DataRow("varchar(20)", "varchar")]
    [DataRow("char(5)", "char")]
    public void Cast_ImageToString_RaisesMsg529(string targetType, string rendered)
        => AssertSqlMessage($"select cast(cast(0x01 as image) as {targetType})",
            $"Explicit conversion from data type image to {rendered} is not allowed.");

    [TestMethod]
    [DataRow("cast('hello world' as varchar(5))", "hello")]
    [DataRow("cast(N'hello world' as nvarchar(5))", "hello")]
    [DataRow("cast('hello world' as varchar(1))", "h")]
    [DataRow("cast(cast('2026-05-09' as date) as varchar(9))", "2026-05-0")]
    [DataRow("cast(cast('12:00:00' as time(0)) as varchar(7))", "12:00:0")]
    [DataRow("cast(cast('2026-05-09 12:00:00' as datetime) as varchar(10))", "May  9 202")]
    public void Cast_NarrowVarchar_StringAndDateSources_SilentlyTruncate(string expression, string expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void Cast_NarrowVarbinary_SilentlyTruncates()
    {
        var result = ExecuteScalar("select cast(0x0102030405 as varbinary(3))") as byte[];
        IsNotNull(result);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, result);
    }

    /// <summary>
    /// String → varbinary CAST encodes through CP1252 for varchar/char and
    /// UTF-16 LE for nvarchar/nchar, then the CAST-level path truncates to
    /// the declared length. <c>varbinary(N)</c> never pads. Probe-confirmed
    /// against SQL Server 2025 (2026-05-22).
    /// </summary>
    [TestMethod]
    public void Cast_VarcharToVarbinary_EncodesCp1252Bytes()
    {
        var result = ExecuteScalar("select cast('abc' as varbinary(10))") as byte[];
        IsNotNull(result);
        CollectionAssert.AreEqual("abc"u8.ToArray(), result);
    }

    [TestMethod]
    public void Cast_NarrowVarbinary_StringSource_Truncates()
    {
        var result = ExecuteScalar("select cast('abcdefghijklmn' as varbinary(5))") as byte[];
        IsNotNull(result);
        CollectionAssert.AreEqual("abcde"u8.ToArray(), result);
    }

    [TestMethod]
    public void Cast_NvarcharToVarbinary_EncodesUtf16LeBytes()
    {
        var result = ExecuteScalar("select cast(N'abc' as varbinary(10))") as byte[];
        IsNotNull(result);
        CollectionAssert.AreEqual(new byte[] { 0x61, 0x00, 0x62, 0x00, 0x63, 0x00 }, result);
    }

    /// <summary>
    /// <c>binary(N)</c> right-pads with zero bytes when the source encoding
    /// is shorter than N (verified <c>CAST('abc' AS BINARY(10)) →
    /// 0x61626300000000000000</c>). FromBinary applies the
    /// pad-or-truncate normalization inside the CoerceTo path.
    /// </summary>
    [TestMethod]
    public void Cast_VarcharToFixedBinary_PadsWithZeros()
    {
        var result = ExecuteScalar("select cast('abc' as binary(10))") as byte[];
        IsNotNull(result);
        CollectionAssert.AreEqual(new byte[] { 0x61, 0x62, 0x63, 0, 0, 0, 0, 0, 0, 0 }, result);
    }

    [TestMethod]
    public void Cast_VarcharToFixedBinary_LongerSourceTruncates()
    {
        var result = ExecuteScalar("select cast('abcdefghijklmn' as binary(5))") as byte[];
        IsNotNull(result);
        CollectionAssert.AreEqual("abcde"u8.ToArray(), result);
    }

    [TestMethod]
    [DataRow("cast(123456 as varchar(3))", "*")]
    [DataRow("cast(123456 as varchar(5))", "*")]
    [DataRow("cast(-123 as varchar(3))", "*")]
    [DataRow("cast(cast(255 as tinyint) as varchar(2))", "*")]
    [DataRow("cast(cast(32767 as smallint) as varchar(4))", "*")]
    public void Cast_IntToNarrowVarchar_ReturnsAsteriskFallback(string expression, string expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void Cast_IntToNarrowNVarchar_RaisesMsg8115() =>
        AssertSqlMessage("select cast(123456 as nvarchar(3))", "Arithmetic overflow error converting expression to data type nvarchar.");

    /// <summary>bigint doesn't get the asterisk fallback that smaller integers do.</summary>
    [TestMethod]
    public void Cast_BigIntToNarrowVarchar_RaisesMsg8115() =>
        AssertSqlMessage("select cast(cast(123 as bigint) as varchar(2))", "Arithmetic overflow error converting expression to data type varchar.");

    /// <summary>
    /// Decimal/numeric source picks the "numeric"-worded variant of Msg 8115,
    /// distinct from the "expression"-worded integer variant.
    /// </summary>
    [TestMethod]
    public void Cast_DecimalToNarrowVarchar_RaisesMsg8115WithNumericWording() =>
        AssertSqlMessage("select cast(cast(123.45 as decimal(5,2)) as varchar(5))", "Arithmetic overflow error converting numeric to data type varchar.");

    [TestMethod]
    public void Cast_MoneyToNarrowVarchar_RaisesMsg234() =>
        AssertSqlMessage("select cast(cast(99.99 as money) as varchar(4))", "There is insufficient result space to convert a money value to varchar.");

    [TestMethod]
    public void Cast_FloatToNarrowVarchar_RaisesMsg232()
    {
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar("select cast(cast(1.5e30 as float) as varchar(5))"));
        Contains("Arithmetic overflow error for type varchar", ex.Message);
    }

    /// <summary>
    /// CAST/CONVERT context defaults to length 30 (vs column-context 1). 'hello'
    /// fits in 30 so it round-trips; would truncate to 'h' if width were 1.
    /// </summary>
    [TestMethod]
    [DataRow("varchar")]
    [DataRow("nvarchar")]
    public void Cast_NoParensVarcharFamily_DefaultsToWidth30(string typeName) =>
        AreEqual("hello", ExecuteScalar($"select cast('hello' as {typeName})"));

    [TestMethod]
    public void Cast_NoParensVarbinary_DefaultsToWidth30()
    {
        // 5 bytes fits in 30; would truncate to 1 byte if width were the column-context default.
        var result = ExecuteScalar("select cast(0x0102030405 as varbinary)") as byte[];
        IsNotNull(result);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5 }, result);
    }

    [TestMethod]
    [DataRow("try_cast('42' as int)", 42)]
    [DataRow("try_cast(42 as int)", 42)]
    [DataRow("try_cast(42 as bigint)", 42L)]
    [DataRow("try_cast('  42  ' as int)", 42)]
    [DataRow("try_cast('' as int)", 0)]
    public void TryCast_GoodValue_ReturnsValue(string expression, object expected) =>
        AreEqual(expected, ExecuteScalar($"select {expression}"));

    [TestMethod]
    public void TryCast_NullSource_ReturnsNull() =>
        IsInstanceOfType<DBNull>(ExecuteScalar("select try_cast(null as int)"));

    [TestMethod]
    [DataRow("try_cast('abc' as int)")]                       // Msg 245
    [DataRow("try_cast('1.5' as int)")]                       // Msg 245
    [DataRow("try_cast('0x05' as int)")]                      // Msg 245
    [DataRow("try_cast('not a date' as date)")]               // Msg 241
    [DataRow("try_cast('2026-13-01' as date)")]               // Msg 241
    [DataRow("try_cast('not a guid' as uniqueidentifier)")]   // Msg 8169
    [DataRow("try_cast('99999' as tinyint)")]                 // Msg 244
    [DataRow("try_cast('99999' as smallint)")]                // Msg 244
    [DataRow("try_cast(99999 as tinyint)")]                   // Msg 244
    [DataRow("try_cast(2147483648 as int)")]                  // Msg 8115
    [DataRow("try_cast(123.456 as decimal(3,1))")]            // Msg 8115
    [DataRow("try_cast(cast(300 as float) as tinyint)")]      // Msg 232
    [DataRow("try_cast(cast(99999999999 as money) as int)")]  // Msg 237
    [DataRow("try_cast(cast(70000 as money) as smallint)")]   // Msg 220 (money ticks)
    [DataRow("try_cast('9999-12-31 23:59:59.999' as datetime)")] // Msg 242
    public void TryCast_ConversionFailure_ReturnsNull(string expression) =>
        IsInstanceOfType<DBNull>(ExecuteScalar($"select {expression}"));

    /// <summary>
    /// Mirrors CAST: silent truncation for string sources is not a
    /// conversion failure, so TRY_CAST returns the truncated string, not NULL.
    /// </summary>
    [TestMethod]
    public void TryCast_OversizeStringTruncates() =>
        AreEqual("hel", ExecuteScalar("select try_cast('hello' as varchar(3))"));

    [TestMethod]
    public void TryCast_ExplicitConversionNotAllowed_StillThrowsMsg529() =>
        AssertSqlMessage("select try_cast(0 as date)", "Explicit conversion from data type int to date is not allowed.");

    [TestMethod]
    public void TryCast_InnerCastFailure_StillPropagates()
    {
        // TRY_CAST swallows only the cast-level failure, not source-evaluation
        // errors. The inner CAST raises Msg 245 before the outer wrapper sees a value.
        var ex = Throws<SimulatedSqlException>(() => ExecuteScalar("select try_cast(cast('abc' as int) as bigint)"));
        Contains("Conversion failed", ex.Message);
    }

    // --- varbinary → date-family decoding ---
    //
    // SSMS bulk-INSERT export emits each date/time/datetime/datetimeoffset
    // literal as `CAST(0x… AS <type>)` against the SQL Server binary wire
    // format. The reference bytes below were probed against SQL Server 2025
    // on 2026-05-17 using
    // `select cast(cast('2017-07-26T19:46:29.3386912+00:00' as datetimeoffset(7)) as varbinary(20))`
    // and matching variants for each target type. Layouts:
    //   date              — 3 bytes LE: days since 0001-01-01
    //   time(N)           — 1 scale byte + LE time ticks (10^-N s units),
    //                       3 / 4 / 5 bytes for scales 0–2 / 3–4 / 5–7
    //   datetime2(N)      — 1 scale byte + LE time + LE 3-byte date
    //   datetimeoffset(N) — same as datetime2 + LE int16 offset minutes;
    //                       SQL Server stores the time + date in UTC
    //   datetime          — 8 bytes BE: int32 days since 1900-01-01 + uint32
    //                       1/300-second ticks since midnight
    //   smalldatetime     — 4 bytes BE: uint16 days + uint16 minutes

    [TestMethod]
    public void CastVarbinaryToDate_RoundTripsViaWireFormat() =>
        AreEqual(new DateTime(2017, 7, 26), ExecuteScalar("select cast(0x173D0B as date)"));

    [TestMethod]
    public void CastVarbinaryToDateTime2Scale7_RoundTripsViaWireFormat() =>
        AreEqual(new DateTime(2017, 7, 26, 19, 46, 29), ExecuteScalar("select cast(0x078058F3BFA5173D0B as datetime2(7))"));

    [TestMethod]
    public void CastVarbinaryToDateTime2Scale0_RoundTripsViaWireFormat() =>
        AreEqual(new DateTime(2017, 7, 26, 19, 46, 29), ExecuteScalar("select cast(0x00151601173D0B as datetime2(0))"));

    [TestMethod]
    public void CastVarbinaryToDateTimeOffsetUtc_RoundTripsViaWireFormat() =>
        AreEqual(
            new DateTimeOffset(2017, 7, 26, 19, 46, 29, TimeSpan.Zero).AddTicks(3386912),
            ExecuteScalar("select cast(0x07A00627C0A5173D0B0000 as datetimeoffset(7))"));

    // -05:00 wall-clock has UTC components 2017-07-27T00:46:29.3386912,
    // stored as the UTC time/date bytes plus a signed offset of -300 minutes.
    [TestMethod]
    public void CastVarbinaryToDateTimeOffsetWithOffset_RoundTripsViaWireFormat() =>
        AreEqual(
            new DateTimeOffset(2017, 7, 26, 19, 46, 29, TimeSpan.FromHours(-5)).AddTicks(3386912),
            ExecuteScalar("select cast(0x07A04E937E06183D0BD4FE as datetimeoffset(7))"));

    [TestMethod]
    public void CastVarbinaryToLegacyDateTime_RoundTripsViaWireFormat() =>
        AreEqual(new DateTime(2017, 7, 26, 19, 46, 29), ExecuteScalar("select cast(0x0000A7BC0145E09C as datetime)"));

    [TestMethod]
    public void CastVarbinaryToSmallDateTime_RoundTripsViaWireFormat() =>
        AreEqual(new DateTime(2017, 7, 26, 19, 46, 0), ExecuteScalar("select cast(0xA7BC04A2 as smalldatetime)"));

    [TestMethod]
    public void CastVarbinaryToTime_RoundTripsViaWireFormat() =>
        AreEqual(new TimeSpan(19, 46, 29), ExecuteScalar("select cast(0x078058F3BFA5 as time(7))"));

    /// <summary>Any non-zero number is bit 1, a fraction included.</summary>
    [TestMethod]
    [DataRow("0.1", true)]
    [DataRow("-0.5", true)]
    [DataRow("0.0", false)]
    [DataRow("1e-10", true)]
    [DataRow("cast(0.01 as money)", true)]
    public void NumberToBit_AnyNonZeroIsOne(string source, bool expected)
        => AreEqual(expected, ExecuteScalar($"select cast({source} as bit)"));

    /// <summary>
    /// A national string narrowed to an ANSI type takes the code page's
    /// best-fit mapping as part of the conversion, so it compares as stored.
    /// </summary>
    [TestMethod]
    [DataRow("N'Ā'", "A")]
    [DataRow("N'ł'", "l")]
    [DataRow("N'中'", "?")]
    [DataRow("N'αβΩ' collate Greek_CI_AS", "αβΩ")]
    public void NationalToVarchar_BestFits(string source, string expected)
        => AreEqual(expected, ExecuteScalar($"select cast({source} as varchar(5))"));

    [TestMethod]
    public void NationalToVarchar_ComparesAsNarrowed()
        => AreEqual(1, ExecuteScalar("select case when cast(N'Ā' as varchar(5)) = 'A' then 1 else 0 end"));

    /// <summary>The legacy pair reads at most three fractional-second digits.</summary>
    [TestMethod]
    [DataRow("datetime", 241)]
    [DataRow("smalldatetime", 295)]
    public void StringToLegacyDateTime_FourFractionDigits_Refused(string type, int number)
        => new Simulation().AssertSqlError($"select cast('2024-01-01 10:00:00.1234' as {type})", number);

    // ---- which message an unreadable string reports, probed 2026-09-25 ----

    [TestMethod]
    [DataRow("cast('abc' as int)", 245, "Conversion failed when converting the varchar value 'abc' to data type int.")]
    [DataRow("cast(cast('abc' as char(5)) as int)", 245, "Conversion failed when converting the varchar value 'abc  ' to data type int.")]
    [DataRow("cast(cast(N'abc' as nchar(4)) as smallint)", 245, "Conversion failed when converting the nvarchar value 'abc ' to data type smallint.")]
    [DataRow("cast('abc' as bigint)", 8114, "Error converting data type varchar to bigint.")]
    [DataRow("cast('1.5' as bigint)", 8114, "Error converting data type varchar to bigint.")]
    [DataRow("cast(cast('abc' as char(5)) as float)", 8114, "Error converting data type varchar to float.")]
    [DataRow("cast(N'abc' as real)", 8114, "Error converting data type nvarchar to real.")]
    [DataRow("cast('abc' as money)", 235, "Cannot convert a char value to money. The char value has incorrect syntax.")]
    [DataRow("cast('abc' as smallmoney)", 293, "Cannot convert char value to smallmoney. The char value has incorrect syntax.")]
    public void UnreadableString_ReportsTheTargetsMessage(string expression, int error, string message)
        => new Simulation().AssertSqlError($"select {expression}", error, message);

    [TestMethod]
    public void TryConvert_UnreadableSmallMoney_IsNull()
        => IsInstanceOfType<DBNull>(new Simulation().ExecuteScalar("select try_convert(smallmoney, 'abc')"));

    [TestMethod]
    [DataRow("'300' = cast(1 as tinyint)", 0)]
    [DataRow("cast(1 as tinyint) < '300'", 1)]
    [DataRow("'70000' = cast(1 as smallint)", 0)]
    [DataRow("cast(1 as tinyint) in ('300', 2)", 0)]
    public void StringComparedWithASmallInteger_ComparesAsInt(string predicate, int expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select case when {predicate} then 1 else 0 end"));

    /// <summary>
    /// A binary or a string beside a small integer that is constant compares
    /// as <c>int</c>, through a join, a derived table and a list as by itself
    /// (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("t join u on u.id = t.id where b >= cast(1 as tinyint)", "1,2,3")]
    [DataRow("(select id, b from t) t where b >= cast(1 as tinyint)", "1,2,3")]
    [DataRow("t where b >= cast(1 as tinyint) or id = 99", "1,2,3")]
    [DataRow("t where b in (cast(0 as tinyint), cast(1 as tinyint))", "2,4")]
    [DataRow("t where b = @o", "2")]
    [DataRow("t where b = cast(@o as tinyint)", "2")]
    [DataRow("t join u on u.id = t.id where s = cast(1 as tinyint)", "2,4")]
    public void ColumnComparedWithASmallConstant_ComparesAsInt(string from, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table t (id int, b binary(2), s varchar(9)); insert t values (1, 0x3100, '300'), (2, 0x0001, '1'), (3, 0x0101, '257'), (4, 0x0000, '1');
            create table u (id int); insert u values (1), (2), (3), (4);
            declare @o tinyint = 1; select string_agg(t.id, ',') within group (order by t.id) from {from}
            """));

    [TestMethod]
    public void StringAddedToATinyint_StillOverflows()
        => _ = new Simulation().AssertSqlError("select '300' + cast(1 as tinyint)", 244);

    // ---- money to an integer, probed 2026-09-25 ----

    [TestMethod]
    [DataRow("1.5", "int", 2L)]
    [DataRow("2.5", "bigint", 3L)]
    [DataRow("-1.5", "smallint", -2L)]
    [DataRow("-0.5", "int", -1L)]
    [DataRow("-0.4", "int", 0L)]
    [DataRow("255.4", "tinyint", 255L)]
    [DataRow("2147483647.5", "bigint", 2147483648L)]
    public void MoneyToInteger_RoundsHalfAwayFromZero(string value, string target, long expected)
        => AreEqual(expected, Convert.ToInt64(new Simulation().ExecuteScalar($"select cast(cast({value} as money) as {target})"), CultureInfo.InvariantCulture));

    [TestMethod]
    [DataRow("cast(cast(-0.5 as money) as tinyint)", 232, "Arithmetic overflow error for type tinyint, value = -0.500000.")]
    [DataRow("cast(cast(40000 as money) as smallint)", 220, "Arithmetic overflow error for data type smallint, value = 400000000.")]
    [DataRow("cast(cast(2147483647.5 as money) as int)", 237, "There is insufficient result space to convert a money value to int.")]
    [DataRow("cast(cast(2147483647.49 as money) as smallint)", 237, "There is insufficient result space to convert a money value to smallint.")]
    [DataRow("cast(cast(3000000000 as money) as tinyint)", 237, "There is insufficient result space to convert a money value to tinyint.")]
    [DataRow("cast(cast(255.5 as smallmoney) as tinyint)", 8115, "Arithmetic overflow error converting expression to data type tinyint.")]
    [DataRow("cast(cast(32767.5 as smallmoney) as smallint)", 220, "Arithmetic overflow error for data type smallint, value = 32767.")]
    public void MoneyToInteger_OverflowReportsByTarget(string expression, int error, string message)
        => new Simulation().AssertSqlError($"select {expression}", error, message);

    [TestMethod]
    public void BinaryComparedWithASmallint_ComparesAsInt()
        => AreEqual(1, new Simulation().ExecuteScalar("select case when 0xFF00 > cast(-3 as smallint) then 1 else 0 end"));

    [TestMethod]
    public void SysnameSource_IsNamedNvarchar()
        => new Simulation().AssertSqlError("select cast(sql_variant_property(1, 'BaseType') as float)", 8114, "Error converting data type nvarchar to float.");

    // ---- a number into a narrow string, probed 2026-09-25 ----

    [TestMethod]
    [DataRow("123", "char(2)", "*")]
    [DataRow("123", "varchar(2)", "*")]
    public void IntegerIntoANarrowAnsiString_IsAnAsterisk(string value, string target, string expected)
        => AreEqual(expected, ((string)new Simulation().ExecuteScalar($"select cast({value} as {target})")!).TrimEnd());

    [TestMethod]
    [DataRow("1.25", "char(2)", 8115)]
    [DataRow("cast(123.5 as money)", "char(2)", 234)]
    [DataRow("123e0", "char(2)", 232)]
    [DataRow("123", "nchar(2)", 8115)]
    [DataRow("123e0", "nvarchar(2)", 8115)]
    public void NumberIntoANarrowString_Overflows(string value, string target, int error)
        => _ = new Simulation().AssertSqlError($"select cast({value} as {target})", error);

    [TestMethod]
    public void FloatIntoANarrowVarchar_NamesItsValueAtState2()
    {
        var error = new Simulation().AssertSqlError("select cast(123e0 as varchar(2))", 232);
        AreEqual("Arithmetic overflow error for type varchar, value = 123.000000.", error.Errors[0].Message);
        AreEqual((byte)2, error.Errors[0].State);
    }

    [TestMethod]
    public void IntegerComparedWithSmallMoney_ComparesAsMoney()
        => AreEqual(1, new Simulation().ExecuteScalar("select case when 2147483647 > cast(2.25 as smallmoney) then 1 else 0 end"));

    [TestMethod]
    [DataRow("cast(1e0 as varbinary(8))", "0x3FF0000000000000")]
    [DataRow("cast(1e0 as varbinary(4))", "0x00000000")]
    [DataRow("cast(1e0 as binary(10))", "0x00003FF0000000000000")]
    [DataRow("cast(cast(1.5 as real) as varbinary(8))", "0x3FC00000")]
    [DataRow("cast(cast(1.5 as money) as varbinary(8))", "0x0000000000003A98")]
    public void ApproximateOrMoneyToBinary_LaysOutItsBigEndianBytes(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select convert(varchar(40), {expression}, 1)"));

    [TestMethod]
    [DataRow("'300' > ti", 244)]
    [DataRow("'a' > ti", 245)]
    [DataRow("'70000' > si", 244)]
    public void StringComparedWithASmallIntegerColumn_ConvertsToTheColumnsType(string predicate, int error)
        => _ = new Simulation().AssertSqlError($"create table t (ti tinyint, si smallint); insert t values (1, 1); select count(*) from t where {predicate}", error);

    [TestMethod]
    public void BinaryComparedWithASmallintColumn_ComparesAsSmallint()
        => AreEqual(0, new Simulation().ExecuteScalar("create table t (vb varbinary(4), si smallint); insert t values (0xFF00, 1); select count(*) from t where vb > si"));

    /// <summary>Bytes counting a day past 9999 are no date (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("date", "0x0102FF")]
    [DataRow("datetime2(0)", "0x000000000102FF")]
    [DataRow("datetimeoffset(0)", "0x000000000102FF0000")]
    public void BinaryPastTheLastDay_IsNoDate(string type, string bytes)
    {
        var sim = new Simulation();
        _ = sim.AssertSqlError($"select cast({bytes} as {type})", 241);
        AreEqual(DBNull.Value, sim.ExecuteScalar($"select try_convert({type}, {bytes})"));
    }

    [TestMethod]
    public void StringComparedWithASmallIntegerVariable_ComparesAsInt()
        => AreEqual(1, new Simulation().ExecuteScalar("declare @t tinyint = 1; select case when '300' > @t then 1 else 0 end"));

    [TestMethod]
    [DataRow("cast(2958463.99e0 as datetime)", "9999-12-31 23:45:36.000")]
    [DataRow("cast(cast(2958463.5 as decimal(10,1)) as datetime)", "9999-12-31 12:00:00.000")]
    [DataRow("cast(65535.99e0 as smalldatetime)", "2079-06-06 23:46:00.000")]
    [DataRow("cast(-0.0003 as smalldatetime)", "1900-01-01 00:00:00.000")]
    public void FractionalDays_OnTheLastDay_AreInRange(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select convert(varchar(30), {expression}, 121)"));

    [TestMethod]
    [DataRow("cast(2958464e0 as datetime)", "datetime")]
    [DataRow("cast(65535.9999e0 as smalldatetime)", "smalldatetime")]
    [DataRow("cast(-0.0004 as smalldatetime)", "smalldatetime")]
    public void FractionalDays_PastTheLastDay_Overflow(string expression, string type)
        => new Simulation().AssertSqlError($"select {expression}", 8115, $"Arithmetic overflow error converting expression to data type {type}.");

    [TestMethod]
    [DataRow("cast('-' as int)", "0")]
    [DataRow("cast(' + ' as bigint)", "0")]
    [DataRow("cast('- 1' as int)", "-1")]
    [DataRow("cast('- 1' as decimal(5,2))", "-1.00")]
    [DataRow("cast('-' as bit)", "0")]
    [DataRow("cast('- 1' as bit)", "1")]
    [DataRow("cast('.' as money)", "0.00")]
    [DataRow("cast('-.' as money)", "0.00")]
    public void SignSpacedFromOrStandingWithoutDigits_Reads(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select cast({expression} as varchar(10))"));

    [TestMethod]
    public void SignAloneIntoDecimal_Overflows()
    {
        var error = new Simulation().AssertSqlError("select cast('-' as decimal(5,2))", 8115);
        AreEqual("Arithmetic overflow error converting varchar to data type numeric.", error.Errors[0].Message);
        AreEqual((byte)6, error.Errors[0].State);
    }

    /// <summary>
    /// A <c>Z</c> is upper case only, and the legacy pair takes it after a
    /// time standing alone, an ISO date or a bare year, spaced or not, where
    /// the newer types take it after any time (probed 2026-09-25 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("'12:00Z' as datetime", "1900-01-01 12:00:00.000")]
    [DataRow("'12:00 PM Z' as datetime", "1900-01-01 12:00:00.000")]
    [DataRow("'2020-01-01 Z' as datetime", "2020-01-01 00:00:00.000")]
    [DataRow("'2020 Z' as smalldatetime", "2020-01-01 00:00:00.000")]
    [DataRow("'2020-01-01T12:00:00 Z' as datetime", "2020-01-01 12:00:00.000")]
    [DataRow("'2020-01-01 12:00Z' as datetime2", "2020-01-01 12:00:00.0000000")]
    public void ZoneSuffix_Reads(string cast, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select convert(varchar(30), cast({cast}), 121)"));

    [TestMethod]
    [DataRow("'12:00z' as datetime2")]
    [DataRow("'2020-01-01z' as date")]
    [DataRow("'2020-01-01 12:00Z' as datetime")]
    [DataRow("'2020-01-01 Z' as datetime2")]
    [DataRow("'2020Z' as datetime2")]
    [DataRow("'Z1' as datetime")]
    public void ZoneSuffix_Refused(string cast)
        => new Simulation().AssertSqlError($"select cast({cast})", 241);

    [TestMethod]
    [DataRow("'Z'", "datetime", "varchar")]
    [DataRow("' T '", "smalldatetime", "varchar")]
    [DataRow("'-'", "datetime", "varchar")]
    [DataRow("'pm'", "datetime", "varchar")]
    [DataRow("'Z12:00'", "datetime", "varchar")]
    [DataRow("N'Z'", "datetime", "nvarchar")]
    public void LoneMarker_IsOutOfRangeToTheLegacyPair(string literal, string target, string source)
        => new Simulation().AssertSqlError($"select cast({literal} as {target})", 242, $"The conversion of a {source} data type to a {target} data type resulted in an out-of-range value.");

    [TestMethod]
    public void SmallMoneyIntoTooShortString_RaisesMsg292()
        => new Simulation().AssertSqlError("select cast(cast(12.5 as smallmoney) as nvarchar(3))", 292, "There is insufficient result space to convert a smallmoney value to nvarchar.");

    [TestMethod]
    [DataRow("try_cast(cast(1234.5 as money) as varchar(3))")]
    [DataRow("try_convert(char(3), cast(1234.5 as money), 1)")]
    [DataRow("try_convert(varchar(3), cast(12.5 as smallmoney))")]
    public void TryConversionIntoTooShortString_IsNull(string expression)
        => IsInstanceOfType<DBNull>(new Simulation().ExecuteScalar($"select {expression}"));

    /// <summary>
    /// A styled CONVERT meets the declared length as CAST does: a date's text
    /// is cut, money's overflows (a char target included), and hex is cut at a
    /// whole byte (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("convert(varchar(5), cast('2020-01-02 03:04:05' as datetime), 121)", "2020-")]
    [DataRow("convert(nvarchar(5), cast('2020-01-02' as date), 101)", "01/02")]
    [DataRow("convert(varchar(3), 0x414243, 1)", "0x")]
    [DataRow("convert(varchar(1), 0x4142, 1)", "")]
    [DataRow("convert(nvarchar(3), 0x4142, 2)", "41")]
    [DataRow("convert(char(5), 0x414243, 1)", "0x41 ")]
    public void StyledConversion_MeetsTheDeclaredLength(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select {expression}"));

    [TestMethod]
    [DataRow("convert(varchar(3), cast(1234.5 as money), 1)", "varchar")]
    [DataRow("convert(char(3), cast(1234.5 as money), 1)", "varchar")]
    [DataRow("convert(nvarchar(3), cast(1234.5 as money), 2)", "nvarchar")]
    public void StyledMoneyIntoTooShortString_RaisesMsg234(string expression, string target)
        => new Simulation().AssertSqlError($"select {expression}", 234, $"There is insufficient result space to convert a money value to {target}.");

    [TestMethod]
    [DataRow("cast(cast('2020-01-02' as date) as numeric(5,1))", "numeric")]
    [DataRow("convert(decimal(5,1), cast('2020-01-02' as date))", "decimal")]
    public void IllegalConversion_NamesTheTargetAsWritten(string expression, string target)
        => new Simulation().AssertSqlError($"select {expression}", 529, $"Explicit conversion from data type date to {target} is not allowed.");

    [TestMethod]
    [DataRow("'a' + char(0) + 'b' + 1", "varchar", "a.b")]
    [DataRow("N'a' + nchar(0) + N'b' + 1", "nvarchar", "a.b")]
    [DataRow("cast(0xFF00 as varchar(5)) + 1", "varchar", "ÿ.")]
    public void MessageQuotingANul_PrintsItAsAPeriod(string expression, string type, string shown)
        => new Simulation().AssertSqlError($"select {expression}", 245, $"Conversion failed when converting the {type} value '{shown}' to data type int.");

    [TestMethod]
    [DataRow("power(2147483647, 2)", "int", "4611686014132420600.000000", 3)]
    [DataRow("cast(cast(12345678901234567890123 as float) as varchar(10))", "varchar", "12345678901234568000000.000000", 2)]
    public void ApproximateOverflow_NamesSeventeenDigits(string expression, string type, string value, int state)
    {
        var error = new Simulation().AssertSqlError($"select {expression}", 232);
        AreEqual($"Arithmetic overflow error for type {type}, value = {value}.", error.Errors[0].Message);
        AreEqual((byte)state, error.Errors[0].State);
    }

    /// <summary>
    /// The newer date types write the layout their binary reading takes —
    /// scale, scaled time, days since 0001-01-01, offset — and refuse too
    /// narrow a target except for a date, which is cut (probed 2026-09-25
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("cast(cast('2020-01-02 03:04:05.1234567' as datetime2) as varbinary(20))", "0x07071768B71991400B")]
    [DataRow("cast(cast('2020-01-02 03:04:05.12' as datetime2(2)) as varbinary(20))", "0x0280DA1091400B")]
    [DataRow("cast(cast('03:04:05' as time(0)) as varbinary(20))", "0x00252B00")]
    [DataRow("cast(cast('2020-01-02 03:04:05.1234567 +01:30' as datetimeoffset) as varbinary(20))", "0x07077BC1240D91400B5A00")]
    [DataRow("cast(cast('2020-01-02 03:04:05.1234567' as datetime2) as binary(12))", "0x07071768B71991400B000000")]
    [DataRow("cast(cast('2020-01-02' as date) as binary(2))", "0x9140")]
    [DataRow("cast(cast('2020-01-02' as date) as varbinary(1))", "0x91")]
    public void ModernTemporalToBinary_WritesItsLayout(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select convert(varchar(40), {expression}, 1)"));

    [TestMethod]
    [DataRow("cast(cast('2020-01-02 03:04:05' as datetime2) as varbinary(8))")]
    [DataRow("cast(cast('03:04:05' as time) as binary(2))")]
    [DataRow("cast(cast('2020-01-02 03:04:05 +01:30' as datetimeoffset(0)) as binary(4))")]
    public void ScalePrefixedTemporalIntoTooNarrowBinary_RaisesMsg8152(string expression)
    {
        var error = new Simulation().AssertSqlError($"select {expression}", 8152);
        AreEqual("String or binary data would be truncated.", error.Errors[0].Message);
        AreEqual((byte)17, error.Errors[0].State);
    }

    [TestMethod]
    public void ModernTemporalToBinary_RoundTrips()
        => AreEqual("2020-01-02 03:04:05.1234567", new Simulation().ExecuteScalar("select convert(varchar(30), cast(cast(cast('2020-01-02 03:04:05.1234567' as datetime2) as varbinary(20)) as datetime2), 121)"));

    [TestMethod]
    public void TryCastOfScalePrefixedTemporalIntoTooNarrowBinary_IsNull()
        => IsInstanceOfType<DBNull>(new Simulation().ExecuteScalar("select try_cast(sysdatetime() as binary(4))"));

    [TestMethod]
    [DataRow("cast(1e300 as real)", 232, "Arithmetic overflow error for type real, value = 1000000000000000100000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000.000000.")]
    [DataRow("cast('1e300' as real)", 8115, "Arithmetic overflow error converting expression to data type real.")]
    public void FloatPastRealsRange_Overflows(string expression, int number, string message)
        => new Simulation().AssertSqlError($"select {expression}", number, message);

    [TestMethod]
    [DataRow("varchar(max)", "'a'")]
    [DataRow("nvarchar(max)", "N'a'")]
    [DataRow("varbinary(max)", "0x01")]
    public void MaxFormToSqlVariant_RaisesMsg529(string type, string value)
        => new Simulation().AssertSqlError($"declare @v {type} = {value}; select cast(@v as sql_variant)", 529, $"Explicit conversion from data type {type} to sql_variant is not allowed.");

    [TestMethod]
    [DataRow("declare @v varchar(max) = 'a'; select @v + 1", 245, "Conversion failed when converting the varchar value 'a' to data type int.")]
    [DataRow("declare @v nvarchar(max) = 'a'; select cast(@v as int)", 245, "Conversion failed when converting the nvarchar value 'a' to data type int.")]
    [DataRow("declare @v varchar(max) = 'a'; select cast(@v as decimal(5,2))", 8114, "Error converting data type varchar to numeric.")]
    public void MaxFormConversionFailure_NamesTheFamily(string sql, int number, string message)
        => new Simulation().AssertSqlError(sql, number, message);

    [TestMethod]
    public void MoneyPastIntsRange_ToInt_IsMsg237()
        => new Simulation().AssertSqlError("select cast(cast(922337203685477.5807 as money) as int)", 237, "There is insufficient result space to convert a money value to int.");

    // A styled hex string into binary(n) pads short input with zeros and cuts
    // long input to n (probed 2026-09-25 against SQL Server 2025).
    [TestMethod]
    public void StyledHexToFixedBinary_PadsAndTruncates()
    {
        using var reader = new Simulation().ExecuteReader("select convert(binary(4), '0x0102', 1), convert(binary(4), '0102', 2), convert(binary(2), '0x010203', 1), convert(binary(4), N'0x0A', 1)");
        IsTrue(reader.Read());
        AreEqual("01020000|01020000|0102|0A000000", string.Join("|", Enumerable.Range(0, 4).Select(i => Convert.ToHexString((byte[])reader.GetValue(i)))));
    }

    /// <summary>
    /// A lone surrogate survives every conversion between Unicode text and
    /// bytes as its raw UTF-16 unit, where a .NET encoder would substitute
    /// U+FFFD; the hash, the sql_variant image and COMPRESS read the same
    /// bytes (values are SQL Server 2025's).
    /// </summary>
    [TestMethod]
    public void LoneSurrogate_KeepsItsCodeUnitBetweenTextAndBytes()
    {
        using var reader = new Simulation().ExecuteReader("""
            select unicode(convert(nvarchar(5), 0x3DD8)), unicode(cast(0x00DE7900 as nvarchar(5))),
                convert(varbinary(20), N'x' + nchar(55357)), hashbytes('MD5', N'x' + nchar(55357)),
                convert(varbinary(20), cast(N'x' + nchar(55357) as sql_variant)),
                unicode(substring(cast(decompress(compress(N'x' + nchar(55357))) as nvarchar(5)), 2, 1))
            """);
        IsTrue(reader.Read());
        AreEqual(55357, reader.GetInt32(0));
        AreEqual(56832, reader.GetInt32(1));
        AreEqual("78003DD8", Convert.ToHexString((byte[])reader.GetValue(2)));
        AreEqual("CD44D42421C4E5A5113051F60A9B241C", Convert.ToHexString((byte[])reader.GetValue(3)));
        AreEqual("78003DD8", Convert.ToHexString((byte[])reader.GetValue(4)));
        AreEqual(55357, reader.GetInt32(5));
    }

    /// <summary>
    /// An integer converting to a decimal it can't fit reports state 6 when
    /// the value would need more than numeric's 38 digits at the target's
    /// scale, state 8 when it only exceeds the declared precision.
    /// </summary>
    [TestMethod]
    [DataRow("cast(1 as decimal(38, 38))", "int", 6)]
    [DataRow("cast(10 as decimal(38, 37))", "int", 6)]
    [DataRow("cast(cast(1 as bigint) as decimal(38, 38))", "bigint", 6)]
    [DataRow("cast(1 as decimal(37, 37))", "int", 8)]
    [DataRow("cast(10 as decimal(5, 4))", "int", 8)]
    public void IntegerToDecimalOverflow_StateByDomain(string expression, string source, int state)
    {
        var ex = AssertSqlError($"select {expression}", 8115);
        AreEqual($"Arithmetic overflow error converting {source} to data type numeric.", ex.Message);
        AreEqual(state, ex.State);
    }

    /// <summary>
    /// A conversion real refuses, with its number, state and wording (probed
    /// 2026-10-02 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select cast(cast(1.5 as money) as decimal(38, 38))", 234, 1, "There is insufficient result space to convert a money value to numeric.")]
    [DataRow("select cast(cast(1.5 as smallmoney) as decimal(38, 38))", 292, 1, "There is insufficient result space to convert a smallmoney value to numeric.")]
    [DataRow("select cast(cast(12345.6789 as money) as decimal(5, 2))", 8115, 8, "Arithmetic overflow error converting money to data type numeric.")]
    [DataRow("select cast(cast('123' as char(5)) as decimal(38, 38))", 8115, 8, "Arithmetic overflow error converting varchar to data type numeric.")]
    [DataRow("select cast(cast(N'7' as nvarchar(max)) as decimal(38, 38))", 8115, 8, "Arithmetic overflow error converting nvarchar to data type numeric.")]
    [DataRow("select cast(cast('1753-01-01' as datetime) as decimal(38, 38))", 8115, 6, "Arithmetic overflow error converting datetime to data type numeric.")]
    [DataRow("select cast(cast('2079-06-06' as smalldatetime) as decimal(38, 38))", 8115, 6, "Arithmetic overflow error converting smalldatetime to data type numeric.")]
    [DataRow("select cast(cast(1 as bit) as decimal(38, 38))", 8115, 6, "Arithmetic overflow error converting tinyint to data type numeric.")]
    [DataRow("select cast('1.79E+309' as real)", 8115, 2, "Arithmetic overflow error converting expression to data type real.")]
    [DataRow("select cast('1' + char(0) as int)", 245, 1, "Conversion failed when converting the varchar value '1.' to data type int.")]
    [DataRow("select cast('1' + char(0) as bigint)", 8114, 5, "Error converting data type varchar to bigint.")]
    [DataRow("select cast('1' + char(0) as money)", 235, 0, "Cannot convert a char value to money. The char value has incorrect syntax.")]
    [DataRow("select cast('+-1' as money)", 235, 0, "Cannot convert a char value to money. The char value has incorrect syntax.")]
    [DataRow("select cast('99999999999' as smallmoney)", 294, 0, "The conversion from char data type to smallmoney data type resulted in a smallmoney overflow error.")]
    [DataRow("select cast(N'99999999999' as smallmoney)", 8115, 2, "Arithmetic overflow error converting expression to data type smallmoney.")]
    [DataRow("select cast(0x01 as xml)", 9403, 1, "XML parsing: line 0, character 0, unrecognized input signature")]
    [DataRow("select cast(0xE9 as xml)", 9403, 1, "XML parsing: line 0, character 0, unrecognized input signature")]
    [DataRow("select cast(cast('/1/2/' as hierarchyid) as binary(10))", 6207, 1, "Error converting sys.hierarchyid to fixed length binary type. The result would be padded and cannot be converted back.")]
    [DataRow("select cast(cast('/1/2/' as hierarchyid) as varbinary(1))", 9801, 1, "Error converting sys.hierarchyid to binary. The result would be truncated.")]
    [DataRow("declare @a numeric(18, 0) = 7, @b datetime = '2024-01-03'; select isnull(@a, @b)", 257, 3, "Implicit conversion from data type datetime to numeric is not allowed. Use the CONVERT function to run this query.")]
    public void Cast_RefusesAsRealDoes(string sql, int number, int state, string message)
    {
        var ex = new Simulation().AssertSqlError(sql, number);
        AreEqual(message, ex.Errors[0].Message);
        AreEqual(state, ex.State);
    }

    /// <summary>
    /// Values real's conversions produce where the simulator once differed
    /// (probed 2026-10-02 against SQL Server 2025), rendered as text so a
    /// binary result compares too.
    /// </summary>
    [TestMethod]
    [DataRow("convert(varchar(20), cast(cast('-1e-400' as float) as varbinary(8)), 1)", "0x0000000000000000")]
    [DataRow("convert(varchar(20), cast(cast('2.2250738585072009E-308' as float) as varbinary(8)), 1)", "0x0000000000000000")]
    [DataRow("convert(varchar(20), cast(cast('-0' as float) as varbinary(8)), 1)", "0x8000000000000000")]
    [DataRow("convert(varchar(20), cast(cast('1e-40' as real) as varbinary(4)), 1)", "0x000116C2")]
    [DataRow("cast(cast('{6F9619FF-8B86-D011-B42D-00C04FD430C8}x' as uniqueidentifier) as varchar(36))", "6F9619FF-8B86-D011-B42D-00C04FD430C8")]
    [DataRow("convert(varchar(20), cast(cast(N'7' as nvarchar(max)) as binary(5)), 1)", "0x3700200020")]
    [DataRow("convert(varchar(20), cast(cast(N'7' as nvarchar(40)) as binary(5)), 1)", "0x3700000000")]
    [DataRow("convert(varchar(20), cast(cast(cast(N'7' as nvarchar(max)) as timestamp) as varbinary(8)), 1)", "0x3700000000000000")]
    [DataRow("convert(varchar(20), convert(varbinary(10), '41 ' + char(9) + char(13) + char(10), 2), 1)", "0x41")]
    [DataRow("convert(varchar(20), convert(varbinary(10), '0x41 ', 1), 1)", "0x41")]
    [DataRow("isnull(convert(varchar(20), try_cast(cast(0xFFFFFFFF as binary(4)) as datetime)), 'NULL')", "NULL")]
    [DataRow("isnull(convert(varchar(20), try_cast(cast('2024-01-01' as date) as binary(2)), 1), 'NULL')", "NULL")]
    [DataRow("convert(varchar(20), cast(cast('2024-01-01' as date) as binary(2)), 1)", "0x4546")]
    [DataRow("case when try_cast(cast('/1/2/' as hierarchyid) as nvarchar(1)) is null then 'NULL' end", "NULL")]
    [DataRow("isnull(convert(varchar(20), try_cast(cast('/1/2/' as hierarchyid) as binary(10)), 1), 'NULL')", "NULL")]
    [DataRow("cast(cast(0.1 as decimal(5, 1)) - cast(0.1 as real) as varchar(20))", "0")]
    public void Cast_ValueAsRealGives(string expression, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"select {expression}"));

    /// <summary>
    /// A hierarchyid too long for a string target is real's CLR truncation
    /// failure, which <c>TRY_CAST</c> into a <c>varchar</c> still raises.
    /// </summary>
    [TestMethod]
    [DataRow("select cast(cast('/1/2/' as hierarchyid) as varchar(3))", "smaller size limit of 6 bytes")]
    [DataRow("select try_cast(cast('/1/2/' as hierarchyid) as char(3))", "smaller size limit of 6 bytes")]
    [DataRow("select cast(cast('/1/2/' as hierarchyid) as nvarchar(1))", "smaller size limit of 2 bytes")]
    public void Cast_HierarchyIdTooLongForString_RaisesTruncation(string sql, string limit)
    {
        var ex = new Simulation().AssertSqlError(sql, 6522);
        Contains("System.Data.SqlServer.TruncationException: Trying to convert return value or output parameter of size 10 bytes", ex.Errors[0].Message);
        Contains(limit, ex.Errors[0].Message);
    }

    /// <summary>A MAX string that doesn't parse as a hierarchyid fails at state 1, a bounded one at 2.</summary>
    [TestMethod]
    [DataRow("varchar(max)", 1)]
    [DataRow("nvarchar(max)", 1)]
    [DataRow("varchar(10)", 2)]
    public void Cast_UnreadableHierarchyIdText_StateByWidth(string type, int state) =>
        AreEqual(state, new Simulation().AssertSqlError($"select cast(cast('abc' as {type}) as hierarchyid)", 6522).State);

    /// <summary>
    /// A <c>datetime</c> compares with a <c>datetime2</c> or
    /// <c>datetimeoffset</c> at its exact 1/300-second value (probed 2026-10-02
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("@d = cast('2024-01-01 00:00:00.0033333' as datetime2)", 0)]
    [DataRow("@d > cast('2024-01-01 00:00:00.0033333' as datetime2)", 1)]
    [DataRow("@d < cast('2024-01-01 00:00:00.0033334' as datetime2)", 1)]
    [DataRow("@d > cast('2024-01-01 00:00:00.003' as datetime2(3))", 1)]
    [DataRow("cast('2024-01-01 00:00:00.0033333' as datetime2) in (@d)", 0)]
    [DataRow("@d = cast('2024-01-01 00:00:00.0033333 +00:00' as datetimeoffset)", 0)]
    [DataRow("cast('2024-01-01 00:00:00.010' as datetime) = cast('2024-01-01 00:00:00.01' as datetime2)", 1)]
    public void DateTimeAgainstDateTime2_ComparesExactly(string predicate, int expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"declare @d datetime = '2024-01-01 00:00:00.003'; select case when {predicate} then 1 else 0 end"));

    /// <summary>
    /// The paths that match on a key or a bound converted to one type — a hash
    /// join, MERGE's match, an <c>IN</c> subquery's probe set, a range seek
    /// from either side — compare a <c>datetime</c> exactly too, where the
    /// converted value paired <c>.003</c> with <c>.0033333</c> and a strict
    /// bound lost the row the value rounded onto (probed 2026-10-26 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select count(*) from #o o join #d d on d.d = o.od", 1)]
    [DataRow("select count(*) from #o o left join #d d on d.d = o.od where d.id is null", 2)]
    [DataRow("select count(*) from #o o join (select cast(d as datetimeoffset(7)) z from #d) d on d.z = o.od", 1)]
    [DataRow("select count(*) from #o o where o.od in (select d from #d)", 1)]
    [DataRow("select count(*) from #o o where o.od not in (select d from #d)", 2)]
    [DataRow("select count(*) from #o o where o.od in (select d.d from #d d where d.id = o.oid)", 1)]
    [DataRow("merge #d t using #o s on t.d = s.od when matched then update set id = t.id + 10; select count(*) from #d where id > 10", 1)]
    [DataRow("create index ix on #d (d); select count(*) from #d where d < @x", 1)]
    [DataRow("create index ix on #o (od); select count(*) from #o where od > @p", 3)]
    [DataRow("create index ix on #o (od); select count(*) from #o where od < @q", 2)]
    public void DateTimeAgainstDateTime2_KeyedPathsCompareExactly(string query, int expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table #d (id int primary key, d datetime2(7));
            insert #d values (1, '2020-01-01 00:00:00.0033333'), (2, '2020-01-01 00:00:00.0066667'), (3, '2020-01-01 00:00:00.010');
            create table #o (oid int primary key, od datetime);
            insert #o values (1, '2020-01-01 00:00:00.003'), (2, '2020-01-01 00:00:00.007'), (3, '2020-01-01 00:00:00.010');
            declare @x datetime = '2020-01-01 00:00:00.003', @p datetime2(7) = '2020-01-01 00:00:00.0033333', @q datetime2(7) = '2020-01-01 00:00:00.0066667';
            {query}
            """));

    /// <summary>
    /// A range or equality over an indexed column that reads a <c>datetime</c>
    /// at its exact value seeks on the column's own values — the nearest one
    /// each operator keeps — rather than on the bound converted, so every
    /// operator keeps real's rows; a <c>datetimeoffset</c> compares at UTC
    /// (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("td", "d > @lo", "2,3,4,5")]
    [DataRow("td", "d >= @lo", "2,3,4,5")]
    [DataRow("td", "d > @hi", "3,4,5")]
    [DataRow("td", "d >= @hi", "3,4,5")]
    [DataRow("td", "d < @lo", "1")]
    [DataRow("td", "d <= @lo", "1")]
    [DataRow("td", "d < @hi", "1,2")]
    [DataRow("td", "d <= @hi", "1,2")]
    [DataRow("td", "d = @lo", "")]
    [DataRow("td", "d = @ex", "4")]
    [DataRow("td", "d >= @ex", "4,5")]
    [DataRow("td", "d > @ex", "5")]
    [DataRow("td", "d between @hi and @ex", "3,4")]
    [DataRow("t2", "d > @a", "2,3,4,5")]
    [DataRow("t2", "d >= @a", "2,3,4,5")]
    [DataRow("t2", "d < @a", "1")]
    [DataRow("t2", "d <= @a", "1")]
    [DataRow("t2", "d = @a", "")]
    [DataRow("t2", "d > @b", "4,5")]
    [DataRow("t2", "d <= @b", "1,2,3")]
    [DataRow("t2", "d = @c", "5")]
    [DataRow("t2", "d >= @c", "5")]
    [DataRow("t2", "d between @a and @b", "2,3")]
    [DataRow("t3", "d > @a", "2,3,4")]
    [DataRow("t3", "d >= @a", "2,3,4")]
    [DataRow("t3", "d < @a", "1")]
    [DataRow("t3", "d <= @a", "1")]
    [DataRow("t3", "d = @a", "")]
    [DataRow("t3", "d = @c", "4")]
    [DataRow("tz", "d > @a", "2,3,4")]
    [DataRow("tz", "d >= @a", "2,3,4")]
    [DataRow("tz", "d <= @a", "1")]
    [DataRow("tz", "d = @c", "3,4")]
    [DataRow("tz", "d < @c", "1,2")]
    public void DateTimeAgainstDateTime2_IndexedBoundsKeepRealsRows(string table, string predicate, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table td (id int primary key, d datetime index ix_d);
            insert td values (1, '2024-01-01 00:00:00.000'), (2, '2024-01-01 00:00:00.003'), (3, '2024-01-01 00:00:00.007'), (4, '2024-01-01 00:00:00.010'), (5, '2024-01-02');
            create table t2 (id int primary key, d datetime2(7) index ix_d);
            insert t2 values (1, '2024-01-01 00:00:00.0033333'), (2, '2024-01-01 00:00:00.0033334'), (3, '2024-01-01 00:00:00.0066666'), (4, '2024-01-01 00:00:00.0066667'), (5, '2024-01-01 00:00:00.0100000');
            create table t3 (id int primary key, d datetime2(3) index ix_d);
            insert t3 values (1, '2024-01-01 00:00:00.003'), (2, '2024-01-01 00:00:00.004'), (3, '2024-01-01 00:00:00.007'), (4, '2024-01-01 00:00:00.010');
            create table tz (id int primary key, d datetimeoffset(7) index ix_d);
            insert tz values (1, '2024-01-01 00:00:00.0033333 +00:00'), (2, '2024-01-01 05:00:00.0033334 +05:00'), (3, '2024-01-01 00:00:00.0100000 +00:00'), (4, '2023-12-31 19:00:00.0100000 -05:00');
            declare @lo datetime2(7) = '2024-01-01 00:00:00.0033333', @hi datetime2(7) = '2024-01-01 00:00:00.0033334', @ex datetime2(7) = '2024-01-01 00:00:00.0100000';
            declare @a datetime = '2024-01-01 00:00:00.003', @b datetime = '2024-01-01 00:00:00.007', @c datetime = '2024-01-01 00:00:00.010';
            select isnull(string_agg(id, ',') within group (order by id), '') from {table} where {predicate}
            """));

    /// <summary>A CONVERT style the conversion can't take names the target's own family.</summary>
    [TestMethod]
    [DataRow("select convert(nvarchar(30), cast('2024-03-05' as date), 8)", 8114, "Error converting data type date to nvarchar.")]
    [DataRow("select convert(nvarchar(30), cast('07:08' as time), 101)", 8114, "Error converting data type time to nvarchar.")]
    [DataRow("select convert(varbinary(10), '0x41FF', 3)", 9809, "The style 3 is not supported for conversions from varchar to varbinary.")]
    [DataRow("select convert(varbinary(10), N'0x41FF', 9)", 9809, "The style 9 is not supported for conversions from nvarchar to varbinary.")]
    [DataRow("select convert(varbinary(10), N'0x41FF', 2)", 8114, "Error converting data type nvarchar to varbinary.")]
    public void Convert_UnsupportedStyle_NamesTheFamilies(string sql, int number, string message) =>
        new Simulation().AssertSqlError(sql, number, message);

    /// <summary>What random calls over columns found wrong (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select cast(cast('Hello World' as sql_variant) as varchar(10))", "Hello Worl")]
    [DataRow("select convert(nvarchar(3), cast('Hello' as sql_variant))", "Hel")]
    [DataRow("select cast(cast(12345 as sql_variant) as varchar(3))", "*")]
    [DataRow("select cast(cast(cast('2024-01-02' as date) as sql_variant) as varchar(4))", "Jan ")]
    [DataRow("select concat(cast(cast('1900-01-01 10:00' as datetime) as bit), cast(cast('1900-01-01' as datetime) as bit), cast(cast('1900-01-01 00:01' as smalldatetime) as bit))", "101")]
    [DataRow("select concat(round(cast(9223372036854775807 as bigint), -2), ' ', round(cast(9223372036854775807 as bigint), -18), ' ', round(cast(9223372036854775807 as bigint), -20), ' ', round(cast(4000000000000000000 as bigint), -19), ' ', round(cast(-15 as bigint), -1), ' ', round(cast(9223372036854775807 as bigint), -19, 1))", "9223372036854775800 9000000000000000000 0 0 -20 0")]
    [DataRow("select concat(len(replicate('ABCDEFG', 5000)), right(replicate('ABCDEFG', 5000), 1), len(replicate(N'abc', 3000)), ' ', len(replicate(cast('ABCDEFG' as varchar(max)), 5000)))", "7994G3999 35000")]
    public void Call_OverAColumnsValues(string batch, string expected) => Assert.AreEqual(expected, new Simulation().ExecuteScalar(batch));

    /// <summary>A number a variant holds overflows a short national text, and a bigint rounding past its type is Msg 8115.</summary>
    [TestMethod]
    [DataRow("select cast(cast(12345 as sql_variant) as nvarchar(3))")]
    [DataRow("select round(cast(9223372036854775807 as bigint), -1)")]
    [DataRow("select round(cast(5000000000000000000 as bigint), -19)")]
    public void Call_Overflows(string batch) => _ = new Simulation().AssertSqlError(batch, 8115);

    /// <summary>Smaller finds of the same comparisons (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("set ansi_warnings off; set arithabort off; select isnull(cast(cast(3000000000 as money) as int), -7)", -7)]
    [DataRow("select patindex('%%b%', 'aab')", 3)]
    [DataRow("select patindex('%%%_b%', 'aaab')", 3)]
    [DataRow("select patindex('%%', 'aab')", 1)]
    [DataRow("select case when N'æ' = N'ae' collate Greek_CI_AS and N'co-op' > N'coop' collate Cyrillic_General_CI_AS and N'co-op' < N'coopa' collate Hebrew_100_CI_AS then 1 else 0 end", 1)]
    public void Find_Answers(string batch, int expected) => Assert.AreEqual(expected, new Simulation().ExecuteScalar(batch));

    /// <summary>DATE_BUCKET's origin has the date's type, at any scale (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    public void DateBucket_OriginIsOfTheDatesType()
    {
        var simulation = new Simulation();
        simulation.AssertSqlError("select date_bucket(day, 7, cast('2024-03-05' as date), cast('2020-01-01' as datetime))", 8116, "Argument data type datetime is invalid for argument 4 of Date_Bucket function.");
        _ = simulation.AssertSqlError("select date_bucket(day, 7, cast('2024-03-05' as datetime2), '2020-01-01')", 8116);
        Assert.AreEqual("2024-02-28 00:00:00.0000000", simulation.ExecuteScalar("select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('2020-01-01' as datetime2(3))), 121)"));
    }
}
