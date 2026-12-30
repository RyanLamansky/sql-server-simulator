using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Requests no driver means to send: a payload that ends early, or whose
/// parameter has no known type, is refused, its transaction rolled back, and
/// the session goes on (probed 2026-12-30 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class MalformedTdsRequestTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("", 4002)]
    [DataRow("0A", 4002)]
    [DataRow("0A007300", 4002)] // a name of ten characters, of which one arrives
    [DataRow("FFFF0A", 4002)]
    [DataRow("FFFF0A00", 4002)]
    [DataRow("FFFF0A000000" + "05", 4002)]
    [DataRow("FFFF0A000000" + "0000", 4002)]
    [DataRow("FFFF0A000000" + "0000E728", 4002)]
    [DataRow("FFFF0A000000" + "0000E72800" + "0904D00034" + "1000" + "7300", 4002)]
    [DataRow("FFFF0A000000" + "000099", 8009)]
    [DataRow("FFFF0A000000" + "00003805000000", 8009)]
    public async Task MalformedRpc_IsRefused_AndTheSessionGoesOn(string body, int number)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var client = await RawTdsClient.ConnectAsync(listener, "simulated", TestContext.CancellationToken);
        AreEqual(number, ErrorNumber(await client.RpcAsync(Convert.FromHexString(body), TestContext.CancellationToken)));
        AreEqual(number, ErrorNumber(await client.RpcAsync(Convert.FromHexString(body), TestContext.CancellationToken)));
    }

    /// <summary>A length its type has none of, a scale or precision past the type's, and a value past what the type holds, each parameter one of <c>sp_who</c>'s.</summary>
    [TestMethod]
    [DataRow("241100", 8016, 1)] // uniqueidentifier
    [DataRow("24100401000000", 8016, 2)]
    [DataRow("260300", 8016, 5)] // int
    [DataRow("261000", 8016, 4)]
    [DataRow("2604080100000000000000", 8016, 45)]
    [DataRow("680200", 8016, 3)] // bit
    [DataRow("6D0500", 8016, 8)] // float
    [DataRow("6E080400000000", 8016, 47)] // money
    [DataRow("6F1000", 8016, 13)] // datetime
    [DataRow("2804000000" + "00", 8016, 77)] // date
    [DataRow("290703000000", 8016, 80)] // time
    [DataRow("290800", 8017, 5)]
    [DataRow("2A0800", 8017, 6)] // datetime2
    [DataRow("2B0800", 8017, 7)] // datetimeoffset
    [DataRow("6A11270000", 8017, 3)] // decimal
    [DataRow("6C11090A00", 8017, 4)]
    [DataRow("6C12090200", 8016, 19)]
    [DataRow("6C1126020101", 8016, 52)]
    [DataRow("A50000FFFF", 8016, 38)] // varbinary
    [DataRow("A5411FFFFF", 8016, 24)]
    [DataRow("AD0400050041414141" + "41", 8016, 25)] // binary
    [DataRow("A704000904D000340500414141" + "4141", 8016, 26)] // varchar
    [DataRow("AF04000904D000340500414141" + "4141", 8016, 53)] // char
    [DataRow("E704000904D000340600410041" + "004100", 8016, 30)] // nvarchar
    [DataRow("E704000904D0003403004100" + "41", 8016, 31)]
    [DataRow("EF00000904D00034FFFF", 8016, 43)] // nchar
    [DataRow("6C0505020501" + "3F420F00", 8023, 1)] // 9999.99 as decimal(5, 2)
    [DataRow("2803FFFFFF", 8023, 1)]
    [DataRow("290705FFFFFFFFFF", 8023, 1)]
    [DataRow("6F0808FFFFFF7F00000000", 8023, 1)]
    public async Task ParameterOfNoSuchLength_IsRefused(string typeAndValue, int number, int state)
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, TestContext.CancellationToken);
        await using var client = await RawTdsClient.ConnectAsync(listener, "simulated", TestContext.CancellationToken);
        var response = await client.RpcAsync(Convert.FromHexString("060073007000" + "5F00770068006F00" + "0000" + "0000" + typeAndValue), TestContext.CancellationToken);
        AreEqual(number, ErrorNumber(response));
        AreEqual(state, response[7]);
    }

    /// <summary>A well-known procedure called without an argument it needs, or with one of another type, is refused by its own error.</summary>
    [TestMethod]
    [DataRow(1, "", 16903, 1)] // sp_cursor
    [DataRow(1, "0001260404" + "01000000", 16902, 1)]
    [DataRow(2, "0001260404" + "01000000", 16903, 29)] // sp_cursoropen
    [DataRow(2, "0001260400" + "0000260400", 16902, 18)]
    [DataRow(3, "", 16903, 5)] // sp_cursorprepare
    [DataRow(4, "0001260404" + "01000000", 16902, 16)] // sp_cursorexecute
    [DataRow(5, "", 16903, 29)] // sp_cursorprepexec
    [DataRow(6, "", 201, 13)] // sp_cursorunprepare
    [DataRow(9, "0000260404" + "05000000", 16909, 1)] // sp_cursorclose
    [DataRow(10, "", 201, 10)] // sp_executesql
    [DataRow(10, "0000260404" + "01000000", 214, 2)]
    [DataRow(11, "", 201, 11)] // sp_prepare
    [DataRow(11, "0001260400" + "0000260400" + "0000260400", 214, 3)]
    [DataRow(12, "", 4002, 2)] // sp_execute
    [DataRow(12, "0000260404" + "63000000", 8179, 1)]
    [DataRow(13, "0000260400" + "0000E7401F0904D00034FFFF" + "0000E7401F0904D00034FFFF", 591, 53)] // sp_prepexec
    [DataRow(15, "0000260404" + "63000000", 8179, 8)] // sp_unprepare
    [DataRow(16, "", 8004, 1)]
    public async Task WellKnownProcedureWithoutItsArguments_IsRefused(int id, string arguments, int number, int state)
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, TestContext.CancellationToken);
        await using var client = await RawTdsClient.ConnectAsync(listener, "simulated", TestContext.CancellationToken);
        for (var again = 0; again < 2; again++)
        {
            var response = await client.RpcAsync([0xFF, 0xFF, (byte)id, 0, 0, 0, .. Convert.FromHexString(arguments)], TestContext.CancellationToken);
            AreEqual(number, ErrorNumber(response));
            AreEqual(state, response[7]);
        }
    }

    // The ERROR token that opens the response.
    private static int ErrorNumber(byte[] response)
    {
        AreEqual(0xAA, response[0]);
        return BitConverter.ToInt32(response, 3);
    }
}
