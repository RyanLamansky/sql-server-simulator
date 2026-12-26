using SqlServerSimulator.Network;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The framing of a message its client gives up on part way through, which the
/// client's own drivers show only when they stop between two rows of a bulk load.
/// </summary>
[TestClass]
public sealed class TdsPacketTransportTests
{
    public TestContext TestContext { get; set; } = null!;

    private static byte[] Packet(byte type, byte status, params byte[] payload) =>
        [type, status, 0, (byte)(Tds.HeaderSize + payload.Length), 0, 0, 1, 0, .. payload];

    private async Task<string> ReadAsync(params byte[][] packets)
    {
        using var stream = new MemoryStream([.. packets.SelectMany(static packet => packet)]);
        var transport = new TdsPacketTransport(stream);
        var read = new List<string>();
        while (await transport.ReadMessageAsync(TestContext.CancellationToken) is { } message)
            read.Add($"{message.PacketType}:{Convert.ToHexString(message.Payload)}");
        return string.Join(' ', read);
    }

    [TestMethod]
    public async Task AttentionInsideAMessage_DropsIt() =>
        AreEqual("6: 1:05", await this.ReadAsync(
            Packet(Tds.PacketBulkLoad, 0, 1, 2),
            Packet(Tds.PacketBulkLoad, 0, 3),
            Packet(Tds.PacketAttention, Tds.StatusEndOfMessage),
            Packet(Tds.PacketSqlBatch, Tds.StatusEndOfMessage, 5)));

    [TestMethod]
    public async Task IgnoredMessage_IsDropped() =>
        AreEqual("7:0102 1:05", await this.ReadAsync(
            Packet(Tds.PacketBulkLoad, 0, 1),
            Packet(Tds.PacketBulkLoad, Tds.StatusEndOfMessage, 2),
            Packet(Tds.PacketSqlBatch, 0, 3),
            Packet(Tds.PacketSqlBatch, Tds.StatusEndOfMessage | Tds.StatusIgnore, 4),
            Packet(Tds.PacketSqlBatch, Tds.StatusEndOfMessage, 5)));
}
