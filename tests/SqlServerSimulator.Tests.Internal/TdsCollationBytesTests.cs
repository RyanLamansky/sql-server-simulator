using SqlServerSimulator.Network;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The five bytes a column's collation is sent as (captured 2026-12-28 from
/// SQL Server 2025 with a raw TDS client, one that negotiates UTF-8 support
/// and one that doesn't), which <c>COLLATIONPROPERTY</c> reports too.
/// </summary>
[TestClass]
public sealed class TdsCollationBytesTests
{
    [TestMethod]
    [DataRow("Albanian_CI_AS", "1C04D00000")]
    [DataRow("Albanian_CI_AS_KS", "1C04900000")]
    [DataRow("Albanian_CI_AS_WS", "1C04500000")]
    [DataRow("Latin1_General_100_CI_AS_KS", "0904902000")]
    [DataRow("Latin1_General_BIN2", "0904000200")]
    [DataRow("Albanian_100_CI_AS_WS_SC_UTF8", "1C04502400")]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "0904D00034")]
    [DataRow("SQL_EBCDIC1141_CP1_CS_AS", "0704C100D3")]
    [DataRow("SQL_EBCDIC277_2_CP1_CS_AS", "0604C000D4")]
    public void Bytes_AreReals(string collation, string bytes)
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"select convert(varchar(20), collationproperty('{collation}', 'TDSCollation'), 2)";
        AreEqual(bytes, command.ExecuteScalar());
        AreEqual(bytes, Convert.ToHexString(TdsCollationCodec.For(Collation.Get(collation)).Bytes));
    }
}
