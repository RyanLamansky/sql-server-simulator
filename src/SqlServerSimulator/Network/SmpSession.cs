using System.IO.Pipelines;

namespace SqlServerSimulator.Network;

/// <summary>
/// One SMP logical session: a demultiplexed bidirectional TDS stream riding a
/// MARS connection. Inbound demuxed TDS bytes arrive through a
/// <see cref="System.IO.Pipelines.Pipe"/> that the multiplexer's read loop
/// feeds; outbound TDS packets are wrapped into SMP DATA frames by the
/// multiplexer under this session's sequence/window state. An
/// <see cref="SmpSessionStream"/> over this session is what a per-session
/// <see cref="TdsPacketTransport"/> reads from and writes to, so the TDS batch
/// loop is unaware it is multiplexed.
/// </summary>
internal sealed class SmpSession(ushort sid, SmpMultiplexer multiplexer, uint peerWindow, ConnectionTransport transport)
{
    private readonly Pipe inbound = new();
    private readonly Lock windowGate = new();
    private uint peerWindow = peerWindow;
    private TaskCompletionSource windowSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Set once the client is gone: no window will open again.
    private bool abandoned;

    /// <summary>The SMP session id (SID) this logical session carries.</summary>
    public readonly ushort Sid = sid;

    /// <summary>The session as the connection's metadata reports it.</summary>
    public readonly ConnectionTransport Transport = transport;

    /// <summary>Writer the multiplexer feeds demuxed inbound TDS bytes into.</summary>
    public PipeWriter InboundWriter => this.inbound.Writer;

    /// <summary>Reader an <see cref="SmpSessionStream"/> pulls inbound TDS bytes from.</summary>
    public PipeReader InboundReader => this.inbound.Reader;

    /// <summary>Sequence number of the last DATA frame sent to the client.</summary>
    public uint SendSequence;

    /// <summary>Count of DATA frames received from the client.</summary>
    public uint ReceivedSequence;

    /// <summary>
    /// 1 when a client attention (cancel) has targeted this session and has not
    /// yet been acknowledged. Set by the multiplexer, consumed exactly once by
    /// the session loop via <see cref="System.Threading.Interlocked.Exchange(ref int, int)"/>
    /// so an attention racing a just-completed command is neither dropped nor
    /// double-acknowledged.
    /// </summary>
    public int AttentionState;

    /// <summary>
    /// The request this session is serving, written before
    /// <see cref="Executing"/> is set so an attention that sees the flag
    /// reaches the request it targets.
    /// </summary>
    public SessionRequest? Request;

    /// <summary>The bulk load this session's client has announced.</summary>
    public readonly BulkLoadWait Bulk = new();

    /// <summary>
    /// Set while this session serves a request — waiting for the execution
    /// gate, running under it, or sending between its statements — when an
    /// attention cancels the request rather than waiting in the pipe.
    /// </summary>
    public volatile bool Executing;

    /// <summary>How many more DATA frames the client's window lets this session send without waiting.</summary>
    public long SendWindowRemaining()
    {
        lock (this.windowGate)
            return (long)this.peerWindow - this.SendSequence;
    }

    /// <summary>The receive window advertised to the client (received count plus slack).</summary>
    public uint ReceiveWindow => this.ReceivedSequence + Tds.SmpWindow;

    /// <summary>Wraps one outbound TDS packet as an SMP DATA frame for this session.</summary>
    public ValueTask SendOutboundAsync(ReadOnlyMemory<byte> tdsPacket, CancellationToken cancellationToken) =>
        multiplexer.SendDataAsync(this, tdsPacket, cancellationToken);

    /// <summary>Records the client's advertised send window and wakes a blocked sender.</summary>
    public void SetPeerWindow(uint window)
    {
        lock (this.windowGate)
        {
            if (window > this.peerWindow)
                this.peerWindow = window;
            var signal = this.windowSignal;
            this.windowSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = signal.TrySetResult();
        }
    }

    /// <summary>
    /// Ends the wait of a send the client's window holds back, and refuses
    /// every later one, the client having gone: the request sending fails as
    /// its connection's other writes do, so its session's loop ends and the
    /// connection under it is torn down, its transaction's locks with it.
    /// </summary>
    public void Abandon()
    {
        lock (this.windowGate)
        {
            this.abandoned = true;
            _ = this.windowSignal.TrySetResult();
        }
    }

    /// <summary>Blocks until the client's window permits the next DATA sequence number.</summary>
    public async ValueTask WaitForSendWindowAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            Task wait;
            lock (this.windowGate)
            {
                if (this.abandoned)
                    throw new IOException("The client closed the MARS connection.");
                if (this.SendSequence + 1 <= this.peerWindow)
                    return;
                wait = this.windowSignal.Task;
            }

            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
