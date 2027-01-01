using System.Buffers.Binary;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using SqlServerSimulator.Network;

namespace SqlServerSimulator;

/// <summary>
/// A bare TDS 8.0 client over a listener's socket, for the requests no driver
/// sends on its own — a bulk-load packet carrying a <c>WRITETEXT BULK</c>'s
/// data, a request arriving while one waits for it — sent and answered one
/// message at a time, each response read whole and handed back as its token
/// bytes for <see cref="TdsSessionFixture.Describe"/>.
/// </summary>
internal sealed class RawTdsClient : IAsyncDisposable
{
    private readonly TcpClient tcp;
    private readonly Stream stream;

    /// <summary>Where the next packet goes, and no other: into the TLS session of a login that alone is encrypted.</summary>
    private Stream? nextPacketStream;

    private RawTdsClient(TcpClient tcp, Stream stream)
    {
        this.tcp = tcp;
        this.stream = stream;
    }

    /// <summary>
    /// Connects with strict encryption (TLS first, ALPN <c>tds/8.0</c>), then
    /// sends the prelogin and a SQL login as <c>sa</c> into
    /// <paramref name="database"/>.
    /// </summary>
    public static async Task<RawTdsClient> ConnectAsync(SimulatedNetworkListener listener, string database, CancellationToken cancellationToken)
    {
        var tcp = new TcpClient();
        await tcp.ConnectAsync("127.0.0.1", listener.Port, cancellationToken);
        var ssl = new SslStream(tcp.GetStream(), leaveInnerStreamOpen: false, (_, _, _, _) => true);
        await ssl.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions
            {
                TargetHost = "localhost",
                ApplicationProtocols = [new SslApplicationProtocol("tds/8.0")],
            },
            cancellationToken);
        var client = new RawTdsClient(tcp, ssl);
        // VERSION, ENCRYPTION (strict), TERMINATOR.
        _ = await client.SendAsync(Tds.PacketPrelogin, [0x00, 0x00, 0x0B, 0x00, 0x06, 0x01, 0x00, 0x11, 0x00, 0x01, 0xFF, 0x11, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03], cancellationToken);
        _ = await client.SendAsync(Tds.PacketLogin7, Login7("sa", "anything", database), cancellationToken);
        return client;
    }

    /// <summary>
    /// Connects as a TDS 7.x client asking for no encryption (<c>Encrypt=False</c>):
    /// the first packet of its login goes inside TLS and every packet after it
    /// in the clear, the rest of a login longer than one among them (probed
    /// 2026-12-27 against SQL Server 2025). <paramref name="loginPadding"/>
    /// unused bytes lengthen the login. Returns the encryption the server
    /// answered with and the login's response.
    /// </summary>
    public static async Task<(RawTdsClient Client, byte Encryption, byte[] LoginResponse)> ConnectInTheClearAsync(SimulatedNetworkListener listener, string database, int loginPadding, CancellationToken cancellationToken)
    {
        var (client, encryption) = await HandshakeInTheClearAsync(listener, cancellationToken);
        return (client, encryption, await client.SendAsync(Tds.PacketLogin7, Login7("sa", "anything", database, loginPadding), cancellationToken));
    }

    /// <summary>The same up to the login, which the next packet sent, going inside TLS, stands in place of.</summary>
    public static async Task<(RawTdsClient Client, byte Encryption)> HandshakeInTheClearAsync(SimulatedNetworkListener listener, CancellationToken cancellationToken)
    {
        var tcp = new TcpClient();
        await tcp.ConnectAsync("127.0.0.1", listener.Port, cancellationToken);
        var network = tcp.GetStream();
        var client = new RawTdsClient(tcp, network);
        // VERSION, ENCRYPTION (off), TERMINATOR.
        var prelogin = await client.SendAsync(Tds.PacketPrelogin, [0x00, 0x00, 0x0B, 0x00, 0x06, 0x01, 0x00, 0x11, 0x00, 0x01, 0xFF, 0x11, 0x00, 0x00, 0x00, 0x00, 0x00, Tds.EncryptOff], cancellationToken);
        var option = 0;
        while (prelogin[option] != Tds.PreloginEncryption)
            option += 5;
        var encryption = prelogin[BinaryPrimitives.ReadUInt16BigEndian(prelogin.AsSpan(option + 1))];

        var framing = new TlsHandshakeFramingStream(network);
        var ssl = new SslStream(framing, leaveInnerStreamOpen: true, (_, _, _, _) => true);
        await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = "localhost" }, cancellationToken);
        framing.EnablePassthrough();
        client.nextPacketStream = ssl;
        return (client, encryption);
    }

    /// <summary>
    /// Connects as a TDS 7.x client that can't encrypt, or with a null
    /// <paramref name="encryption"/> one that doesn't speak of it, its login in
    /// the clear. Returns the encryption the server answered with, null for
    /// none, and the login's response. <paramref name="databaseIsOptional"/>
    /// has the login survive a database it can't open.
    /// </summary>
    public static async Task<(RawTdsClient Client, byte? Encryption, byte[] LoginResponse)> ConnectWithoutTlsAsync(
        SimulatedNetworkListener listener, string database, byte? encryption, CancellationToken cancellationToken, bool databaseIsOptional = false)
    {
        var tcp = new TcpClient();
        await tcp.ConnectAsync("127.0.0.1", listener.Port, cancellationToken);
        var client = new RawTdsClient(tcp, tcp.GetStream());
        // VERSION, ENCRYPTION when given, TERMINATOR.
        byte[] request = encryption is { } asked
            ? [0x00, 0x00, 0x0B, 0x00, 0x06, 0x01, 0x00, 0x11, 0x00, 0x01, 0xFF, 0x11, 0x00, 0x00, 0x00, 0x00, 0x00, asked]
            : [0x00, 0x00, 0x06, 0x00, 0x06, 0xFF, 0x11, 0x00, 0x00, 0x00, 0x00, 0x00];
        var prelogin = await client.SendAsync(Tds.PacketPrelogin, request, cancellationToken);
        byte? answered = null;
        for (var option = 0; prelogin[option] != Tds.PreloginTerminator; option += 5)
        {
            if (prelogin[option] == Tds.PreloginEncryption)
                answered = prelogin[BinaryPrimitives.ReadUInt16BigEndian(prelogin.AsSpan(option + 1))];
        }
        var login = Login7("sa", "anything", database);
        if (databaseIsOptional)
            login[24] &= 0xBF;
        return (client, answered, await client.SendAsync(Tds.PacketLogin7, login, cancellationToken));
    }

    /// <summary>Sends a SQL batch, with a transaction-descriptor ALL_HEADERS ahead of its text.</summary>
    public Task<byte[]> BatchAsync(string sql, CancellationToken cancellationToken) =>
        this.SendAsync(Tds.PacketSqlBatch, [.. AllHeaders(), .. Encoding.Unicode.GetBytes(sql)], cancellationToken);

    /// <summary>Sends an RPC request whose payload is <paramref name="body"/>, after the transaction-descriptor ALL_HEADERS.</summary>
    public Task<byte[]> RpcAsync(byte[] body, CancellationToken cancellationToken) =>
        this.SendAsync(Tds.PacketRpc, [.. AllHeaders(), .. body], cancellationToken);

    /// <summary>Sends a transaction-manager begin request.</summary>
    public Task<byte[]> BeginTransactionAsync(CancellationToken cancellationToken) =>
        this.SendAsync(Tds.PacketTransactionManager, [.. AllHeaders(), 0x05, 0x00, 0x00, 0x00], cancellationToken);

    /// <summary>
    /// Sends one message and reads the response through its last packet; an
    /// empty array when the server closed the connection instead.
    /// </summary>
    public async Task<byte[]> SendAsync(byte packetType, byte[] payload, CancellationToken cancellationToken)
    {
        const int maxData = Tds.DefaultPacketSize - Tds.HeaderSize;
        var offset = 0;
        byte packetId = 1;
        do
        {
            var length = Math.Min(maxData, payload.Length - offset);
            var packet = new byte[Tds.HeaderSize + length];
            packet[0] = packetType;
            packet[1] = (byte)(offset + length == payload.Length ? 0x01 : 0x00);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2), (ushort)packet.Length);
            packet[6] = packetId++;
            payload.AsSpan(offset, length).CopyTo(packet.AsSpan(Tds.HeaderSize));
            await (this.nextPacketStream ?? this.stream).WriteAsync(packet, cancellationToken);
            this.nextPacketStream = null;
            offset += length;
        }
        while (offset < payload.Length);
        await this.stream.FlushAsync(cancellationToken);

        var response = new List<byte>();
        var header = new byte[Tds.HeaderSize];
        while (true)
        {
            if (!await this.ReadExactlyOrEndAsync(header, cancellationToken))
                return [.. response];
            var body = new byte[BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2)) - Tds.HeaderSize];
            if (!await this.ReadExactlyOrEndAsync(body, cancellationToken))
                return [.. response];
            response.AddRange(body);
            if ((header[1] & 0x01) != 0)
                return [.. response];
        }
    }

    private async Task<bool> ReadExactlyOrEndAsync(byte[] buffer, CancellationToken cancellationToken)
    {
        try
        {
            await this.stream.ReadExactlyAsync(buffer, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException)
        {
            return false;
        }
    }

    private static byte[] AllHeaders()
    {
        var headers = new byte[22];
        BinaryPrimitives.WriteUInt32LittleEndian(headers, 22);
        BinaryPrimitives.WriteUInt32LittleEndian(headers.AsSpan(4), 18);
        BinaryPrimitives.WriteUInt16LittleEndian(headers.AsSpan(8), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(headers.AsSpan(18), 1);
        return headers;
    }

    private static byte[] Login7(string user, string password, string database, int padding = 0)
    {
        string[] fields = ["raw", user, password, "raw", "localhost", "", "raw", "", database];
        const int fixedLength = 94;
        var data = new List<byte>(new byte[padding]);
        var offsets = new byte[fixedLength - 36];
        for (var i = 0; i < fields.Length; i++)
        {
            var bytes = Encoding.Unicode.GetBytes(fields[i]);
            if (i == 2)
            {
                for (var b = 0; b < bytes.Length; b++)
                    bytes[b] = (byte)(((bytes[b] << 4) | (bytes[b] >> 4)) ^ 0xA5);
            }
            BinaryPrimitives.WriteUInt16LittleEndian(offsets.AsSpan(i * 4), (ushort)(fixedLength + data.Count));
            BinaryPrimitives.WriteUInt16LittleEndian(offsets.AsSpan((i * 4) + 2), (ushort)fields[i].Length);
            data.AddRange(bytes);
        }
        // ClientID, then the empty SSPI / AtchDBFile / ChangePassword fields.
        for (var i = 0; i < 3; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(offsets.AsSpan(42 + (i * 4)), (ushort)(fixedLength + data.Count));
        var login = new byte[fixedLength + data.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(login, (uint)login.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(login.AsSpan(4), Tds.Version8);
        BinaryPrimitives.WriteUInt32LittleEndian(login.AsSpan(8), Tds.DefaultPacketSize);
        login[24] = 0xE0;
        login[25] = 0x03;
        offsets.CopyTo(login.AsSpan(36));
        data.CopyTo(login, fixedLength);
        return login;
    }

    public async ValueTask DisposeAsync()
    {
        await this.stream.DisposeAsync();
        this.tcp.Dispose();
    }
}
