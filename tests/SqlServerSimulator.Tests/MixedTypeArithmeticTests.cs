using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>What arithmetic converts a number beside a date or a money to (probed 2026-12-26 against SQL Server 2025).</summary>
[TestClass]
public sealed class MixedTypeArithmeticTests
{
    /// <summary>A number added to a date, or an integer to a money, converts to it first, and overflows where it can't.</summary>
    [TestMethod]
    [DataRow("cast('2020-01-01' as smalldatetime) + (-1)")]
    [DataRow("cast('2020-01-01' as smalldatetime) - (-1)")]
    [DataRow("cast('2020-01-01' as datetime) + (-53691)")]
    [DataRow("cast('9999-01-01' as datetime) - 2958464")]
    [DataRow("cast(922337203685478 as bigint) / cast(2 as money)")]
    [DataRow("cast(1 as money) % cast(922337203685478 as bigint)")]
    [DataRow("cast(214749 as bigint) / cast(2 as smallmoney)")]
    public void Arithmetic_ConvertsTheNumberFirst(string expression) => _ = new Simulation().AssertSqlError($"select {expression}", 8115);

    [TestMethod]
    [DataRow("cast('2020-01-01' as smalldatetime) - 1", "2019-12-31")]
    [DataRow("cast('2020-01-01' as datetime) + (-53690)", "1873-01-01")]
    public void Arithmetic_WithinTheType(string expression, string day) => AreEqual(DateTime.Parse(day, CultureInfo.InvariantCulture), new Simulation().ExecuteScalar($"select {expression}"));
}
