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

    // The ERROR token that opens the response.
    private static int ErrorNumber(byte[] response)
    {
        AreEqual(0xAA, response[0]);
        return BitConverter.ToInt32(response, 3);
    }
}
