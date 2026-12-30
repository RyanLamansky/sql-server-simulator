using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What <c>ALTER TABLE … ADD</c> stores in the rows a DEFAULT fills: kept once in
/// real's metadata, a <c>varchar(n)</c> loses its trailing spaces and a
/// <c>varbinary(n)</c> its zero bytes, unless the statement writes the rows for
/// another reason. Every expectation was read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class AlterTableAddFillTests
{
    [TestMethod]
    [DataRow("v varchar(10) not null default ('a  ')", 1)]
    [DataRow("v varchar(10) not null default ('   ')", 1)]
    [DataRow("v varchar(10) not null default ('')", 0)]
    [DataRow("v varchar(10) null default ('a  ') with values", 1)]
    [DataRow("v varbinary(9) not null default (0x412000)", 2)]
    [DataRow("v varbinary(9) not null default (0x000000)", 1)]
    [DataRow("v varchar(10) not null default ('a  ') unique", 1)]
    [DataRow("v varchar(10) not null default ('a  '), w int null", 1)]
    [DataRow("v nvarchar(10) not null default (N'a  ')", 6)]
    [DataRow("v varchar(max) not null default ('a  ')", 3)]
    [DataRow("v char(4) not null default ('a')", 4)]
    [DataRow("v varchar(10) not null default ('a  ') check (len(v) > 0)", 3)]
    [DataRow("v varchar(10) not null default ('a  '), w int identity", 3)]
    [DataRow("v varchar(10) not null default ('a  '), w rowversion", 3)]
    [DataRow("v varchar(10) not null default ('a  '), w uniqueidentifier not null default newid()", 3)]
    [DataRow("v varchar(10) not null default ('a  '), w as (v + 'x') persisted", 3)]
    [DataRow("v varchar(10) not null default ('a  '), w varchar(max) not null default 'b'", 3)]
    public void AFilledRow_HoldsAsManyBytes(string added, int bytes)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int); insert t values (1)");
        _ = sim.ExecuteNonQuery($"alter table t add {added}");
        AreEqual(bytes, System.Convert.ToInt32(sim.ExecuteScalar("select datalength(v) from t"), System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void ARowInsertedAfter_KeepsTheDefaultWhole()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int); insert t values (1); alter table t add v varchar(10) not null default ('a  '); insert t (k) values (2)");
        AreEqual("1:1 2:3", sim.ExecuteScalar("select string_agg(concat(k, ':', datalength(v)), ' ') within group (order by k) from t"));
    }

    /// <summary>A number too wide for a short string column, where the session lets it overflow, is stored as NULL.</summary>
    [TestMethod]
    [DataRow("varchar(2)", "cast(12345 as bigint)", true)]
    [DataRow("nvarchar(2)", "12345", true)]
    [DataRow("nchar(2)", "1234.5", true)]
    [DataRow("char(2)", "cast(1234.5 as float)", true)]
    [DataRow("varchar(2)", "12345", false)]
    public void AnOverflowTheSessionAbsorbs(string type, string value, bool isNull)
    {
        var sim = new Simulation();
        AreEqual(isNull ? 1 : 0, sim.ExecuteScalar($"set ansi_warnings off; create table t (v {type}); insert t values ({value}); select iif(v is null, 1, 0) from t"));
    }
}
