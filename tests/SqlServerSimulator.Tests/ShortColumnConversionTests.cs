using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a short string or binary column stores of a value that isn't text or
/// bytes of its own kind: a number, a uniqueidentifier or a rowversion as a
/// <c>CAST</c> to the column's length leaves it, and a binary in a string
/// column whole or not at all. Every expectation was read off SQL Server 2025
/// on 2026-12-30.
/// </summary>
[TestClass]
public sealed class ShortColumnConversionTests
{
    private const string Guid = "cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)";

    private static readonly string[] Writes =
    [
        "create table t (v {0}); insert t values ({1}); select convert(varchar(80), convert(varbinary(40), v), 1) from t",
        "create table t (v {0}); insert t select {1}; select convert(varchar(80), convert(varbinary(40), v), 1) from t",
        "create table t (v {0}); insert t values (null); update t set v = {1}; select convert(varchar(80), convert(varbinary(40), v), 1) from t",
        "create table t (v {0}); merge t using (select {1} s) s on 1 = 0 when not matched then insert values (s.s); select convert(varchar(80), convert(varbinary(40), v), 1) from t",
        "create table t (v {0} default ({1}), k int); insert t (k) values (1); select convert(varchar(80), convert(varbinary(40), v), 1) from t",
        "declare @t table (v {0}); insert @t values ({1}); select convert(varchar(80), convert(varbinary(40), v), 1) from @t",
    ];

    [TestMethod]
    [DataRow("varbinary(4)", "cast(1.5 as decimal(10, 2))", "0x0A020001")]
    [DataRow("varbinary(4)", "cast(1.5 as decimal(38, 2))", "0x26020001")]
    [DataRow("varbinary(4)", "123456789012", "0x0C000001")]
    [DataRow("varbinary(4)", Guid, "0x22221111")]
    [DataRow("binary(4)", Guid, "0x22221111")]
    [DataRow("varbinary(4)", "cast(258 as bigint)", "0x00000102")]
    [DataRow("varchar(5)", "0x4142430000000000", "0x4142430000")]
    [DataRow("nvarchar(2)", "0x41420000000000", "0x41420000")]
    [DataRow("varchar(5)", "0x4142", "0x4142")]
    public void AValue_IsCutToItsColumn(string column, string value, string expected)
    {
        foreach (var write in Writes)
            AreEqual(expected, new Simulation().ExecuteScalar(string.Format(System.Globalization.CultureInfo.InvariantCulture, write, column, value)));
    }

    [TestMethod]
    [DataRow("varchar(5)", "0x414243444546")]
    [DataRow("varchar(5)", "0x4142434445202020")]
    [DataRow("char(3)", "0x41424344")]
    [DataRow("nvarchar(2)", "0x410042004300")]
    [DataRow("nchar(2)", "0x4100420043")]
    public void ABinaryTooLongForAString_IsRefused(string column, string value)
    {
        foreach (var write in Writes)
        {
            var refused = Throws<SimulatedSqlException>(() => new Simulation().ExecuteScalar(string.Format(System.Globalization.CultureInfo.InvariantCulture, write, column, value)));
            AreEqual(2628, refused.Number);
            EndsWith("column 'v'. Truncated value: ''.", refused.Errors[0].Message);
        }
    }

    [TestMethod]
    public void ABinaryTooLongForAString_IsCutWithoutAnsiWarnings()
        => AreEqual("ABCDE AB", new Simulation().ExecuteScalar("set ansi_warnings off; create table t (v varchar(5), n nvarchar(2)); insert t values (0x414243444546, 0x410042004300); select concat(v, ' ', n) from t"));

    [TestMethod]
    public void ARowversion_IsCutToAStringsLength()
        => AreEqual("5 5 3 4 5", new Simulation().ExecuteScalar("""
            create table s (r rowversion, k int); insert s (k) values (1);
            create table t (b varbinary(4), v varchar(5)); insert t select r, r from s;
            select concat(datalength(cast(r as varchar(5))), ' ', datalength(convert(varchar(5), r)), ' ', datalength(cast(r as varbinary(3))), ' ', datalength(b), ' ', datalength(v)) from s, t
            """));

    /// <summary>The first value its column can't take is the only one a statement reports, whatever else is wrong with it.</summary>
    [TestMethod]
    [DataRow("insert t (b, f) values (N'x', N'x')", 257)]
    [DataRow("insert t (x, b) values (5, cast('2024-05-06' as datetime))", 206)]
    [DataRow("insert t (b, f) select N'x', N'x'", 257)]
    [DataRow("update t set x = 5, b = N'x'", 206)]
    [DataRow("merge t using (select 1 i) s on 1 = 0 when matched then update set b = N'x', f = N'x' when not matched then insert (b, f) values (N'x', N'x');", 257)]
    [DataRow("update t set b = N'x', f = nope", 207)]
    public void SeveralUnassignableValues_ReportOne(string statement, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (b varbinary(4), f binary(4), x xml)");
        var refused = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery(statement));
        AreEqual(number, refused.Number);
        HasCount(1, refused.Errors);
    }
}
