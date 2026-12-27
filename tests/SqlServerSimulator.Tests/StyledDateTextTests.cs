using System.Text;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a string reads as under every <c>CONVERT</c> style, to
/// <c>datetimeoffset</c> and to <c>datetime</c>: the newer types' reading and
/// the older pair's. Every row was generated from SQL Server 2025's answers
/// (2026-12-27).
/// </summary>
[TestClass]
public sealed class StyledDateTextTests
{
    private static readonly int[] Styles =
        [.. Enumerable.Range(0, 15), .. Enumerable.Range(20, 6), .. Enumerable.Range(100, 15), 120, 121, 126, 127, 130, 131];

    /// <summary>A run of styles is written by its ends; a style no value lists refuses the text.</summary>
    [TestMethod]
    [DataRow("", "1900-01-01 under 0-127; 2464-12-29 under 130-131", "1900-01-01 under 0-131")]
    [DataRow("2010", "2010-01-01 under 0-127; 2571-09-21 under 130-131", "2010-01-01 under 0-127; 2571-09-21 under 130-131")]
    [DataRow("20100205", "2010-02-05 under 0-127; 2571-10-25 under 130-131", "2010-02-05 under 0-126; 2571-10-25 under 130-131")]
    [DataRow("201002", "2020-10-02 under 0-127; 2582-02-25 under 130-131", "2020-10-02 under 0-126; 2582-02-25 under 130-131")]
    [DataRow("2010-02-05", "2010-02-05 under 0 20-21 23 25 102 111 120-127", "2010-02-05 under 0 20-21 101-102 110-111 120-127; 2010-05-02 under 103-105; 2572-01-18 under 130-131")]
    [DataRow("2010/02/05", "2010-02-05 under 0 20-21 23 25 102 111 120-127", "2010-02-05 under 0 20-21 101-102 110-111 120-121; 2010-05-02 under 103-105; 2572-01-18 under 130-131")]
    [DataRow("2010-2-5", "2010-02-05 under 0 20-21 23 25 102 111 120-127", "2010-02-05 under 0 20-21 101-102 110-111 120-121; 2010-05-02 under 103-105; 2572-01-18 under 130-131")]
    [DataRow("2010 - 02 - 05", "2010-02-05 under 0 20-21 23 25 102 111 120-127", "2010-02-05 under 0 20-21 101-102 110-111 120-121; 2010-05-02 under 103-105; 2572-01-18 under 130-131")]
    [DataRow("2010-02/05", "", "2010-02-05 under 0 20-21 101-102 110-111 120-121; 2010-05-02 under 103-105; 2572-01-18 under 130-131")]
    [DataRow("2010-25-12", "", "2010-12-25 under 103-105; 2572-09-04 under 130-131")]
    [DataRow("02/05/2010", "2010-02-05 under 0 101 110; 2010-05-02 under 103-105; 2572-01-18 under 131", "2010-02-05 under 0 20-21 101-102 110-111 120-121; 2010-05-02 under 103-105; 2572-01-18 under 130-131")]
    [DataRow("25/12/2010", "2010-12-25 under 103-105; 2572-09-04 under 131", "2010-12-25 under 103-105; 2572-09-04 under 130-131")]
    [DataRow("02.05.10", "2010-02-05 under 0-1 10 22; 2002-05-10 under 2 11; 2010-05-02 under 3-5", "2010-02-05 under 0-1 10; 2002-05-10 under 2 11; 2010-05-02 under 3-5")]
    [DataRow("10-2-5", "2005-10-02 under 0-1 10 22; 2010-02-05 under 2 11; 2005-02-10 under 3-5", "2005-10-02 under 0-1 10; 2010-02-05 under 2 11; 2005-02-10 under 3-5")]
    [DataRow("02/2010/05", "", "2010-02-05 under 0 20-21 101-102 110-111 120-121; 2010-05-02 under 103-105; 2572-01-18 under 130-131")]
    [DataRow("2010-002-05", "", "2010-02-05 under 0 20-21 101-102 110-111 120-121; 2010-05-02 under 103-105; 2572-01-18 under 130-131")]
    [DataRow("Feb 5 2010", "2010-02-05 under 0-127", "2010-02-05 under 0-126")]
    [DataRow("5-Feb-2010", "2010-02-05 under 0-127", "2010-02-05 under 0-126")]
    [DataRow("2010-Jun", "", "2010-06-01 under 0-126")]
    [DataRow("2010 Feb", "2010-02-01 under 0-127", "2010-02-01 under 0-126")]
    [DataRow("1:2", "1900-01-01 01:02:00 under 0-127; 2464-12-29 01:02:00 under 130-131", "1900-01-01 01:02:00 under 0-131")]
    [DataRow("1PM", "1900-01-01 13:00:00 under 0-127; 2464-12-29 13:00:00 under 130-131", "1900-01-01 13:00:00 under 0-131")]
    [DataRow("1:2:3 : 5", "1900-01-01 01:02:03.0050000 under 0-127; 2464-12-29 01:02:03.0050000 under 130-131", "1900-01-01 01:02:03.007 under 0-131")]
    [DataRow("1:2 .5", "", "1900-01-01 01:02:00.500 under 0-131")]
    [DataRow("1:2:3. 5", "1900-01-01 01:02:03.5000000 under 0-127; 2464-12-29 01:02:03.5000000 under 130-131", "1900-01-01 01:02:03.500 under 0-131")]
    [DataRow("1:2:3.123456789", "1900-01-01 01:02:03.1234568 under 0-127; 2464-12-29 01:02:03.1234568 under 130-131", "")]
    [DataRow("001:2:3", "", "1900-01-01 01:02:03 under 0-131")]
    [DataRow("24:00", "", "")]
    [DataRow("2010-02-05 1:2:3 PM", "2010-02-05 13:02:03 under 0 20-21 23 25 102 111 120-127", "2010-02-05 13:02:03 under 0 20-21 101-102 110-111 120-121; 2010-05-02 13:02:03 under 103-105; 2572-01-18 13:02:03 under 130-131")]
    [DataRow("2010-02-05 1:2:3 .5", "2010-02-05 01:02:03.5000000 under 0 20-21 23 25 102 111 120-127", "2010-02-05 01:02:03.500 under 0 20-21 101-102 110-111 120-121; 2010-05-02 01:02:03.500 under 103-105; 2572-01-18 01:02:03.500 under 130-131")]
    [DataRow("20100205 1:2", "2010-02-05 01:02:00 under 0-127; 2571-10-25 01:02:00 under 130-131", "2010-02-05 01:02:00 under 0-126; 2571-10-25 01:02:00 under 130-131")]
    [DataRow("Feb 5 2010 1PM", "2010-02-05 13:00:00 under 0-127", "2010-02-05 13:00:00 under 0-126")]
    [DataRow("1:2:3 2010-02-05", "", "2010-02-05 01:02:03 under 0 20-21 101-102 110-111 120-121; 2010-05-02 01:02:03 under 103-105; 2572-01-18 01:02:03 under 130-131")]
    [DataRow("1PM 02/05/2010", "", "2010-02-05 13:00:00 under 0 20-21 101-102 110-111 120-121; 2010-05-02 13:00:00 under 103-105; 2572-01-18 13:00:00 under 130-131")]
    [DataRow("1:2:3 20100205", "", "2010-02-05 01:02:03 under 0-126; 2571-10-25 01:02:03 under 130-131")]
    [DataRow("2010-02-05T01:02:03", "2010-02-05 01:02:03 under 0-127; 2571-10-25 01:02:03 under 130-131", "2010-02-05 01:02:03 under 0 126-127")]
    [DataRow("2010-2-5T01:02:03", "2010-02-05 01:02:03 under 0-127; 2571-10-25 01:02:03 under 130-131", "")]
    [DataRow("2010-02-05T1:02:03", "", "")]
    [DataRow("2010-02-05T01:2:3", "2010-02-05 01:02:03 under 0-127; 2571-10-25 01:02:03 under 130-131", "")]
    [DataRow("2010-02-05T01:02", "", "")]
    [DataRow("2010-02-05T01:02:03.123", "2010-02-05 01:02:03.1230000 under 0-127; 2571-10-25 01:02:03.1230000 under 130-131", "2010-02-05 01:02:03.123 under 0 126-127")]
    [DataRow("2010-02-05T01:02: 03", "", "2010-02-05 01:02:03 under 0 126-127")]
    [DataRow("2010-02-05T01:02:03PM", "", "2010-02-05 13:02:03 under 0 127")]
    [DataRow("2010-02-05 T01:02:03", "2010-02-05 01:02:03 under 0-127; 2571-10-25 01:02:03 under 130-131", "")]
    [DataRow("2010-02-05t01:02:03", "", "")]
    [DataRow("2010/02/05T01:02:03", "", "")]
    [DataRow("20100205T01:02:03", "", "")]
    [DataRow("2010-02-05Z", "2010-02-05 under 0-127; 2571-10-25 under 130-131", "2010-02-05 under 0 127")]
    [DataRow("2010-02-05 Z", "", "2010-02-05 under 0 127")]
    [DataRow("2010-2-5Z", "2010-02-05 under 0-127; 2571-10-25 under 130-131", "")]
    [DataRow("2010Z", "", "2010-01-01 under 0 127")]
    [DataRow("01:02:03Z", "1900-01-01 01:02:03 under 0-127; 2464-12-29 01:02:03 under 130-131", "1900-01-01 01:02:03 under 0 127")]
    [DataRow("1PM Z", "1900-01-01 13:00:00 under 0-127; 2464-12-29 13:00:00 under 130-131", "1900-01-01 13:00:00 under 0 127")]
    [DataRow("2010-02-05T01:02:03Z", "2010-02-05 01:02:03 under 0-127; 2571-10-25 01:02:03 under 130-131", "2010-02-05 01:02:03 under 0 127")]
    [DataRow("2010-02-05T01:02:03 Z", "", "2010-02-05 01:02:03 under 0 127")]
    [DataRow("2010-02-05 01:02:03Z", "2010-02-05 01:02:03 under 0 20-21 23 25 102 111 120-127", "")]
    [DataRow("2010-02-05 01:02:03z", "", "")]
    [DataRow("2010-02-05T01:02:03.1234567Z", "2010-02-05 01:02:03.1234567 under 0-127; 2571-10-25 01:02:03.1234567 under 130-131", "")]
    [DataRow("2010-02-05T01:02:03-08:00", "2010-02-05 01:02:03 -08:00 under 0-127; 2571-10-25 01:02:03 -08:00 under 130-131", "")]
    [DataRow("2010-02-05T01:02:03+1:30", "", "")]
    [DataRow("2010-02-05+01:30", "2010-02-05 +01:30 under 0-127; 2571-10-25 +01:30 under 130-131", "")]
    [DataRow("2010-02-05+1:30", "", "")]
    [DataRow("2010-02-05 01:02:03 + 1 : 30", "2010-02-05 01:02:03 +01:30 under 0 20-21 23 25 102 111 120-127", "")]
    [DataRow("2010-02-05 01:02:03-1:5", "2010-02-05 01:02:03 -01:05 under 0 20-21 23 25 102 111 120-127", "")]
    [DataRow("2010-02-05 01:02:03+14:00", "2010-02-05 01:02:03 +14:00 under 0 20-21 23 25 102 111 120-127", "")]
    [DataRow("2010-02-05 01:02:03+14:01", "", "")]
    [DataRow("1PM +1:30", "1900-01-01 13:00:00 +01:30 under 0-127; 2464-12-29 13:00:00 +01:30 under 130-131", "")]
    [DataRow("1448-01-30", "1448-01-30 under 0 20-21 23 25 102 111 120-127", "")]
    [DataRow("02/05/2010 1:2:3+1:30", "2010-02-05 01:02:03 +01:30 under 0 101 110; 2010-05-02 01:02:03 +01:30 under 103-105; 2572-01-18 01:02:03 +01:30 under 131", "")]
    public void ReadsUnderEveryStyle(string text, string newer, string older)
    {
        var simulation = new Simulation();
        AreEqual(newer, Readings(simulation, "datetimeoffset", text));
        AreEqual(older, Readings(simulation, "datetime", text));
    }

    /// <summary>What <paramref name="type"/> reads <paramref name="text"/> as, each value with the styles it is read under.</summary>
    private static string Readings(Simulation simulation, string type, string text)
    {
        List<(string Value, List<int> At)> readings = [];
        using var reader = simulation.ExecuteReader(
            $"select convert(varchar(50), try_convert({type}, '{text}', style), 121) from (values {string.Join(", ", Styles.Select((style, at) => $"({at}, {style})"))}) s(at, style) order by at");
        for (var at = 0; reader.Read(); at++)
        {
            if (reader.IsDBNull(0))
                continue;
            var value = reader.GetString(0)
                .Replace(".0000000", "", StringComparison.Ordinal).Replace(" 00:00:00", "", StringComparison.Ordinal)
                .Replace(".000", "", StringComparison.Ordinal).Replace(" +00:00", "", StringComparison.Ordinal);
            var known = readings.Find(reading => reading.Value == value);
            if (known.At is null)
                readings.Add(known = (value, []));
            known.At.Add(at);
        }
        return string.Join("; ", readings.Select(static reading => $"{reading.Value} under {Runs(reading.At)}"));
    }

    private static string Runs(List<int> at)
    {
        var runs = new StringBuilder();
        for (var i = 0; i < at.Count; i++)
        {
            var first = i;
            while (i + 1 < at.Count && at[i + 1] == at[i] + 1)
                i++;
            _ = runs.Append(runs.Length == 0 ? "" : " ").Append(Styles[at[first]].ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (i > first)
                _ = runs.Append('-').Append(Styles[at[i]].ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        return runs.ToString();
    }

    /// <summary>
    /// A numeric date under a style that reads none is the newer types' own
    /// Msg 9807, and a number that is no style's is Msg 9809 to them and one
    /// more such style to the older pair.
    /// </summary>
    [TestMethod]
    [DataRow("convert(date, '2010-02-05', 100)", 9807)]
    [DataRow("convert(datetime2, N'20100205', 999)", 9809)]
    [DataRow("convert(datetime, '2010-02-05', 999)", 241)]
    [DataRow("convert(smalldatetime, '2010-02-05', 100)", 295)]
    [DataRow("convert(datetime, '2010-25-12', 121)", 242)]
    [DataRow("convert(datetime, '2010-02-05T01:02:03', 121)", 242)]
    [DataRow("cast('2010-02-05T01:02:03-08:00' as datetime)", 241)]
    [DataRow("convert(varchar(60), cast('0622-07-17' as date), 131)", 9814)]
    public void Refusals(string expression, int number)
        => _ = new Simulation().AssertSqlError($"select {expression}", number);

    /// <summary>The Hijri calendar's first and last days, a year written in four digits.</summary>
    [TestMethod]
    [DataRow("0622-07-18", " 1/01/0001")]
    [DataRow("9999-12-31", " 3/04/9666")]
    public void TheHijriCalendarsEnds(string date, string hijri)
    {
        var simulation = new Simulation();
        AreEqual(hijri, simulation.ExecuteScalar($"select convert(varchar(60), cast('{date}' as date), 131)"));
        AreEqual(date, simulation.ExecuteScalar($"select convert(varchar(10), convert(date, '{hijri}', 131), 23)"));
    }

    /// <summary>An offset under a style is kept, and one that carries the instant out of the calendar refused.</summary>
    [TestMethod]
    public void AnOffsetThatLeavesTheCalendar()
        => _ = new Simulation().AssertSqlError("select convert(datetimeoffset, '0001-01-01T00:00:00+05:00', 126)", 8114);
}
