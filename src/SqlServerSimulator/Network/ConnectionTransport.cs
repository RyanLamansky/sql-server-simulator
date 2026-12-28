using System.Net;

namespace SqlServerSimulator.Network;

/// <summary>
/// The physical connection behind a session, as <c>sys.dm_exec_connections</c>
/// reports it: the two TCP endpoints and the TDS version a TDS-endpoint
/// client's LOGIN7 named, and the packet traffic counted into it. A MARS
/// connection's requests come over its logical sessions, each with a transport
/// of its own beneath the physical one, which counts no more once they begin.
/// An in-process connection has one with no endpoints, standing in for real's
/// shared-memory transport. <c>sp_reset_connection</c> hands it to the fresh
/// session, since the physical connection survives the reset.
/// </summary>
internal sealed class ConnectionTransport(IPEndPoint? client, IPEndPoint? local, uint protocolVersion, int packetSize, bool encrypted)
{
    public readonly IPEndPoint? Client = client;
    public readonly IPEndPoint? Local = local;
    public readonly uint ProtocolVersion = protocolVersion;
    public readonly int PacketSize = packetSize;

    /// <summary>
    /// The id the client gave the connection in its PRELOGIN (<c>TRACEID</c>),
    /// SqlClient's <c>ClientConnectionId</c>, which the
    /// <c>client_connection_id</c> action reports; empty for a client that
    /// gave none.
    /// </summary>
    public Guid ClientConnectionId;

    /// <summary>The client's own activity id, with its sequence, as the PRELOGIN gave it: what a request that carries none came from.</summary>
    public (Guid Id, uint Sequence)? ClientActivity;

    /// <summary>The physical connection a MARS logical session's transport rides; null for a physical one.</summary>
    public readonly ConnectionTransport? Physical;

    /// <summary>The MARS logical sessions open over this physical connection.</summary>
    public readonly CopyOnWriteList<ConnectionTransport> LogicalSessions = [];

    /// <summary>A MARS logical session's last batch.</summary>
    public string? BatchText;

    private readonly ushort sid;

    /// <summary>The transport of logical session <paramref name="sid"/>, over <paramref name="physical"/>.</summary>
    public ConnectionTransport(ConnectionTransport physical, ushort sid)
        : this(physical.Client, physical.Local, physical.ProtocolVersion, physical.PacketSize, physical.Encrypted)
    {
        this.Physical = physical;
        this.sid = sid;
        this.LastReadTicks = this.LastWriteTicks = this.ConnectTimeUtc.Ticks;
    }

    /// <summary>
    /// The transport request <paramref name="requestId"/> came over: that of the
    /// MARS logical session it numbers (<see cref="SessionRequest.RequestId"/>),
    /// else this one.
    /// </summary>
    public ConnectionTransport OfRequest(int requestId)
    {
        foreach (var session in this.LogicalSessions)
        {
            if (session.sid == requestId - 1)
                return session;
        }
        return this;
    }

    /// <summary>The largest packet the connection carries, a MARS connection's frame header and the 170 bytes real allows for encryption included.</summary>
    public int FramedPacketSize => this.PacketSize
        + (this.Physical is null && this.LogicalSessions.IsEmpty ? 0 : Tds.SmpHeaderSize)
        + (this.Encrypted ? 170 : 0);

    /// <summary>Whether everything the connection carries is encrypted, rather than its login alone.</summary>
    public readonly bool Encrypted = encrypted;

    public readonly DateTime ConnectTimeUtc = DateTime.UtcNow;

    /// <summary>
    /// The <c>connection_id</c>, drawn the first time something reports it:
    /// a draw reads the operating system's random source, which every open
    /// of an in-process connection would otherwise pay for an id that only
    /// the connection DMVs and an audit record ever show. Boxed so that
    /// racing first reads publish one id whole.
    /// </summary>
    public Guid ConnectionId
    {
        get
        {
            if (Volatile.Read(ref this.connectionId) is { } drawn)
                return drawn.Value;
            _ = Interlocked.CompareExchange(ref this.connectionId, new(Guid.NewGuid()), null);
            return this.connectionId.Value;
        }
    }

    private System.Runtime.CompilerServices.StrongBox<Guid>? connectionId;
    public int PacketsRead;
    public int PacketsWritten;
    public long LastReadTicks;
    public long LastWriteTicks;

    /// <summary>Counts one inbound packet.</summary>
    public void CountRead()
    {
        _ = Interlocked.Increment(ref this.PacketsRead);
        _ = Interlocked.Exchange(ref this.LastReadTicks, DateTime.UtcNow.Ticks);
    }

    /// <summary>Counts one outbound packet.</summary>
    public void CountWrite()
    {
        _ = Interlocked.Increment(ref this.PacketsWritten);
        _ = Interlocked.Exchange(ref this.LastWriteTicks, DateTime.UtcNow.Ticks);
    }
}
