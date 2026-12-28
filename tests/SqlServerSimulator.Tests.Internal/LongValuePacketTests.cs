using System.Buffers.Binary;
using SqlServerSimulator.Network;
using SqlServerSimulator.Storage;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// How a <c>MAX</c> value lies in its packets: a chunk ends with its packet,
/// and a packet ends short rather than take a chunk's length with less than
/// two bytes behind it, or the terminator as its very last bytes (captured
/// 2026-12-28 against SQL Server 2025 over every room from one byte to
/// twelve). SqlClient's asynchronous reads rely on it.
/// </summary>
[TestClass]
public sealed class LongValuePacketTests
{
    private const int PacketSize = 512;

    private const int Capacity = PacketSize - Tds.HeaderSize;

    /// <summary>The value begins with <paramref name="room"/> bytes of its packet left past its total length.</summary>
    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(4, 4)]
    [DataRow(5, 5)]
    [DataRow(6, 0)]
    [DataRow(7, 0)]
    public void Chunk_GoesToTheNextPacketWithoutRoomForItsStart(int room, int unused)
    {
        var packets = Packets(Capacity - room - sizeof(ulong), 1000);
        HasCount(Capacity - unused, packets[0]);
        var first = unused == 0 ? packets[0].AsSpan(Capacity - room) : packets[1];
        AreEqual(unused == 0 ? room - sizeof(uint) : Capacity - sizeof(uint), BinaryPrimitives.ReadInt32LittleEndian(first));
        AreEqual(1000, ValueLength(packets, Capacity - room));
    }

    /// <summary>The value ends with <paramref name="room"/> bytes of its packet left.</summary>
    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(4, 4)]
    [DataRow(5, 0)]
    [DataRow(6, 0)]
    public void Terminator_GoesToTheNextPacketAheadOfItsLastByte(int room, int unused)
    {
        var length = Capacity - 20 - sizeof(uint) - room;
        var packets = Packets(20 - sizeof(ulong), length);
        HasCount(unused == 0 ? 1 : 2, packets);
        HasCount(unused == 0 ? 20 + sizeof(uint) + length + sizeof(uint) : Capacity - unused, packets[0]);
        AreEqual(length, ValueLength(packets, 20));
    }

    /// <summary>What follows an early end is packed as if the message began there.</summary>
    [TestMethod]
    public void PacketsAfterAnEarlyEndAreWhole()
    {
        var packets = Packets(Capacity - 3 - sizeof(ulong), 5000);
        HasCount(Capacity - 3, packets[0]);
        foreach (var packet in packets[1..^1])
            HasCount(Capacity, packet);
    }

    /// <summary>The packets of <paramref name="before"/> bytes, a row's token the last of them, then a <c>varbinary(max)</c> of <paramref name="length"/>.</summary>
    private static byte[][] Packets(int before, int length)
    {
        var stream = new MemoryStream();
        var writer = new TdsTokenWriter(new TdsPacketTransport(stream) { PacketSize = PacketSize });
        writer.WriteBytes(new byte[before - 1]);
        using (var cursor = new SimulatedSqlResultSet([SqlType.VarbinaryMax], ["c"], [[SqlValue.FromVarbinary(new byte[length])]]).CreateCursor())
        {
            IsTrue(cursor.MoveNext());
            TdsTypeCodec.WriteRow(writer, [SqlType.VarbinaryMax], cursor, [true]);
        }
        writer.FlushAsync(final: true, CancellationToken.None).AsTask().GetAwaiter().GetResult();
        var sent = stream.ToArray().AsSpan();
        var packets = new List<byte[]>();
        while (!sent.IsEmpty)
        {
            var size = BinaryPrimitives.ReadUInt16BigEndian(sent[2..]);
            packets.Add(sent[Tds.HeaderSize..size].ToArray());
            sent = sent[size..];
        }
        return [.. packets];
    }

    /// <summary>The chunks' bytes, the first one's length at <paramref name="at"/> of the packets joined.</summary>
    private static int ValueLength(byte[][] packets, int at)
    {
        var message = packets.SelectMany(static packet => packet).ToArray().AsSpan(at);
        var total = 0;
        while (BinaryPrimitives.ReadInt32LittleEndian(message) is var chunk and not 0)
        {
            total += chunk;
            message = message[(sizeof(uint) + chunk)..];
        }
        HasCount(sizeof(uint), message.ToArray());
        return total;
    }

    /// <summary>The packet size a login gets for the one it asks (probed 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow(512, 512)]
    [DataRow(515, 512)]
    [DataRow(1828, 1828)]
    [DataRow(7999, 7996)]
    [DataRow(8000, 8000)]
    [DataRow(8001, 8000)]
    [DataRow(8191, 8000)]
    [DataRow(8192, 8000)]
    [DataRow(16383, 16192)]
    [DataRow(32767, 32576)]
    [DataRow(32768, 32764)]
    [DataRow(8001, 8000, true)]
    [DataRow(16384, 16192, true)]
    [DataRow(16385, 16384, true)]
    [DataRow(32767, 16384, true)]
    public void Login_IsGrantedAPacketSize(int asked, int granted, bool encrypted = false) => AreEqual(granted, TdsSession.GrantedPacketSize(asked, encrypted));
}
