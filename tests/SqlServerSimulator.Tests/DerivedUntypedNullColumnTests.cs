using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// A derived source's column that holds only bare NULLs reads, wherever it is
/// referenced, as the untyped <c>NULL</c> keyword itself: a slot that accepts
/// the keyword accepts the column, a slot that refuses it refuses the column
/// with the same message, and a common-type site lets it yield to a typed
/// sibling. Probe-confirmed 2026-12-17 against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class DerivedUntypedNullColumnTests
{
    [TestMethod]
    [DataRow("trim(d.v)")]
    [DataRow("compress(d.v)")]
    [DataRow("isjson(d.v)")]
    [DataRow("json_value(d.v, '$.a')")]
    [DataRow("string_escape(d.v, 'json')")]
    [DataRow("charindex(d.v, N'abc')")]
    [DataRow("(select charindex(d.v, N'abc'))")]
    public void AcceptingSlot_AnswersNull(string expression) =>
        AreEqual(DBNull.Value, ExecuteScalar($"select {expression} from (select NULL as v) d"));

    [TestMethod]
    public void AcceptingSlot_ReachedThroughApplyAndGrouping_AnswersNull() =>
        AreEqual(1, ExecuteScalar("""
            select count(*)
            from (select NULL as v) d
            cross apply (select charindex(d.v, N'abc') as c) a
            group by charindex(d.v, N'abc')
            """));

    [TestMethod]
    [DataRow("select substring(d.v, 1, 1) from (select NULL as v) d", 1, "substring")]
    [DataRow("select format(d.v, 'N') from (select NULL as v) d", 1, "format")]
    [DataRow("select format(1, d.v) from (select NULL as v) d", 2, "format")]
    [DataRow("select hashbytes(d.v, 'a') from (select NULL as v) d", 1, "hashbytes")]
    [DataRow("select date_bucket(day, d.v, sysdatetime()) from (select NULL as v) d", 2, "Date_Bucket")]
    [DataRow("select date_bucket(day, 1, d.v) from (select NULL as v) d", 3, "Date_Bucket")]
    [DataRow("select try_parse(d.v as int) from (select NULL as v) d", 1, "parse")]
    [DataRow("select certencoded(d.v) from (select NULL as v) d", 1, "CertEncoded")]
    [DataRow("select (select substring(d.v, 1, 1)) from (select NULL as v) d", 1, "substring")]
    [DataRow("select substring(d.v, 1, 1) from (select NULL as v where 0 = 1) d", 1, "substring")]
    [DataRow("if 1 = 0 select format(d.v, 'N') from (select NULL as v) d", 1, "format")]
    [DataRow("select count(*) from (select NULL as v) d group by date_bucket(day, d.v, sysdatetime())", 2, "Date_Bucket")]
    public void RefusingSlot_RefusesAsTheKeyword(string sql, int argument, string function) =>
        AssertSqlError(sql, 8116, $"Argument data type NULL is invalid for argument {argument} of {function} function.");

    [TestMethod]
    public void Checksum_RefusesAsTheKeyword() =>
        AssertSqlError("select 1 from (select NULL as v) d where checksum(d.v) = 1", 8116, 4, "Argument data type NULL is invalid for argument 1 of checksum function.");

    [TestMethod]
    public void BareNullRefusal_ReportsAfterAnUnresolvedName() =>
        AssertSqlError("select nocol, hashbytes(NULL, 'a')", 207, "Invalid column name 'nocol'.");

    [TestMethod]
    [DataRow("case when 1 = 0 then d.v else 'a' end")]
    [DataRow("coalesce(d.v, 'a')")]
    [DataRow("isnull(d.v, 'a')")]
    [DataRow("choose(2, d.v, 'a')")]
    public void CommonTypeSite_YieldsToTypedSibling(string expression) =>
        AreEqual("varchar", ExecuteScalar($"select sql_variant_property({expression}, 'BaseType') from (select NULL as v) d"));
}
