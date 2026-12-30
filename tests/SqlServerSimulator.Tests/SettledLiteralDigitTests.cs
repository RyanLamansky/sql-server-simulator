using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A conditional settled while compiling divides a decimal as the literal it
/// comes to, sized by its digits. Every expectation was read off SQL Server 2025
/// on 2026-12-30.
/// </summary>
[TestClass]
public sealed class SettledLiteralDigitTests
{
    [TestMethod]
    [DataRow("d / nullif(4, 0)", "0.750000")]
    [DataRow("d / nullif(4, i)", "0.75000000")]
    [DataRow("d / nullif(i, 4)", "3.000000000000000")]
    [DataRow("d / nullif(4, 4000)", "0.750000")]
    [DataRow("d / nullif(400, 0)", "0.00750000")]
    [DataRow("d / nullif(400, 4)", "0.00750000")]
    [DataRow("d / nullif(4, 0) + 0", "0.750000")]
    [DataRow("d / nullif(4, null)", "0.750000")]
    [DataRow("d / nullif(4, 0.5)", "0.750000")]
    [DataRow("d / nullif(4, '0')", "0.750000")]
    [DataRow("d / nullif((4), 0)", "0.750000")]
    [DataRow("d / nullif(4, 1 - 1)", "0.750000")]
    [DataRow("d / nullif(2 + 2, 0)", "0.750000000000000")]
    [DataRow("d / nullif(4, abs(0))", "0.750000")]
    [DataRow("d / nullif(nullif(4, 0), 1)", "0.750000")]
    [DataRow("d / coalesce(4, 0)", "0.750000")]
    [DataRow("d / coalesce(4, 400)", "0.750000")]
    [DataRow("d / coalesce(4, i)", "0.750000")]
    [DataRow("d / coalesce(i, 4)", "3.000000000000000")]
    [DataRow("d / coalesce(null, 4)", "0.750000")]
    [DataRow("d / coalesce(null, 4, 400)", "0.750000")]
    [DataRow("d / coalesce(nullif(4, 0), i)", "0.750000000000000")]
    [DataRow("d / isnull(4, 0)", "0.750000000000000")]
    [DataRow("d / isnull(nullif(4, 0), 1)", "0.75000000")]
    [DataRow("d / case when 1 = 1 then 4 end", "0.750000")]
    [DataRow("d / case when i = 1 then nullif(4, 0) end", "0.75000000")]
    [DataRow("d / iif(1 = 1, 4, 5)", "0.750000")]
    [DataRow("d / iif(i = 1, 4, 500)", "0.750000000000000")]
    [DataRow("d / coalesce(4, 2.5)", "0.7500000")]
    [DataRow("d / coalesce(4, '5')", "0.750000")]
    [DataRow("d / iif(1 = 1, 4, 2.5)", "0.7500000")]
    [DataRow("d / iif(1 = 1, 4, '5')", "0.750000")]
    [DataRow("d / coalesce(4, cast(9 as bigint))", "0.750000000000000000000000")]
    [DataRow("d / case when 1 = 1 then i else 4 end", "3.000000000000000")]
    [DataRow("d / -coalesce(4, 0)", "-0.750000000000000")]
    [DataRow("d / -nullif(4, 0)", "-0.7500000000")]
    [DataRow("d / (coalesce(4, 0))", "0.750000")]
    [DataRow("d / nullif(100.0, 0)", "0.030000000")]
    public void DividesADecimal(string expression, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        $"create table t (i int, d decimal(18, 4)); insert t values (1, 3); select cast({expression} as sql_variant) from t") is decimal value
            ? value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : null);
}
