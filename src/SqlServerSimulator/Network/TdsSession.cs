using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SqlServerSimulator.Network;

/// <summary>
/// One accepted TCP connection: drives the prelogin exchange, the TLS
/// handshake, LOGIN7, and then the batch loop, mapping the session onto one
/// <see cref="SimulatedDbConnection"/>. Runs as a single task; teardown is
/// triggered by client disconnect, listener disposal, or a protocol error.
/// </summary>
internal sealed partial class TdsSession(Simulation simulation, Socket socket, X509Certificate2 certificate) : IDisposable, ISmpHost
{
    /// <summary>The ALPN protocol name a TDS 8.0 strict-encryption client negotiates.</summary>
    private static readonly SslApplicationProtocol Tds8AlpnProtocol = new("tds/8.0");

    private readonly Queue<SimulatedError> pendingInfoMessages = new();
    private SimulatedDbConnection? connection;

    /// <summary>
    /// The request the non-MARS <see cref="watcher"/> guards. Each has an object
    /// of its own, so one's attention, however late it is acted on, can't reach
    /// the next.
    /// </summary>
    private WatchedRequest? watched;

    /// <summary>
    /// The read in flight beside the request a non-MARS session runs. The
    /// client sends nothing but an attention until it has drained the
    /// response, so the read completing with one is its cancel, and with
    /// nothing, or an error, that it is gone.
    /// </summary>
    private Task<TdsMessage?>? watcher;

    /// <summary>
    /// Serializes engine execution across all SMP logical sessions on a MARS
    /// connection: real MARS is cooperative multiplexing, never parallel
    /// execution, and the engine assumes one executor per connection
    /// (<c>CurrentExecutingThreadId</c>, transaction machinery). A session
    /// holds it while its request runs, buffering what each statement
    /// produces, and steps out between two statements only while what it
    /// buffered waits on the client's window, so the session's other
    /// requests run there and never inside a statement. Unused by non-MARS
    /// sessions.
    /// </summary>
    private readonly SemaphoreSlim engineExecutionGate = new(1, 1);

    /// <summary>The database the login landed in, which a pooled connection's reset goes back to.</summary>
    private string? loginDatabase;

    /// <summary>What the client was told of the session's states, null for one that asked for no session recovery.</summary>
    private SessionStates? sessionStates;

    private SmpMultiplexer? multiplexer;
    private int marsPacketSize = Tds.DefaultPacketSize;

    /// <summary>The data classification version acknowledged at login, 0 for none.</summary>
    private byte dataClassificationVersion;

    /// <summary>Whether column encryption was acknowledged at login.</summary>
    private bool columnEncryption;

    /// <summary>The JSON support version acknowledged at login, 0 for none.</summary>
    private byte jsonSupportVersion;

    /// <summary>The vector support version acknowledged at login, 0 for none.</summary>
    private byte vectorSupportVersion;

    /// <summary>Whether UTF-8 support was acknowledged at login (<see cref="TdsTokenWriter.Utf8Support"/>).</summary>
    private bool utf8Support;

    /// <summary>
    /// Closes the socket; the session task observes the closure at its next
    /// I/O operation and runs its normal cleanup.
    /// </summary>
    public void Abort() => socket.Dispose();

    /// <summary>
    /// Ends the connection an idle session's <c>KILL</c> severs, closing it in
    /// order so the client finds it dead at its next command as it does after
    /// real's kill, rather than meeting a reset.
    /// </summary>
    public void CloseGracefully()
    {
        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch (SocketException)
        {
            // Already gone: the dispose below is all that's left to do.
        }
        catch (ObjectDisposedException)
        {
            return;
        }
        socket.Dispose();
    }

    /// <summary>
    /// Tears down the session's backing connection and the MARS machinery.
    /// Called by the listener after <see cref="RunAsync"/> returns; the
    /// connection's own teardown rolls back open transactions and drops temp
    /// tables.
    /// </summary>
    public void Dispose()
    {
        this.connection?.Dispose();
        this.engineExecutionGate.Dispose();
        this.multiplexer?.Dispose();
    }

    /// <summary>
    /// Whether the session serves a socket (<see cref="RunAsync"/>), whose
    /// engine work runs on the engine's own threads; the test-only entries
    /// run a handler on the caller's.
    /// </summary>
    private bool hosted;

    /// <summary>
    /// Fails, in a Debug build, when a socket's engine work runs on the
    /// shared pool (<see cref="EngineThreads.AssertOffSharedPool"/>):
    /// every <c>await</c> on the way from a request to its statements keeps
    /// its context, so one among them dropping it would put the
    /// statements on the shared pool, whose threads they hold while they wait.
    /// </summary>
    [System.Diagnostics.Conditional("DEBUG")]
    private void AssertOnEngineThread()
    {
        if (this.hosted)
            EngineThreads.AssertOffSharedPool();
    }

    /// <summary>
    /// Serves the socket until it closes. Runs on the engine's own threads
    /// (<see cref="EngineThreads.RunAsync"/>), and every <c>await</c> in the
    /// session keeps its context, so each request's statements run there while
    /// the socket's reads and writes wait on no thread.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        this.hosted = true;
        CultureScope.SetEngine();
        Stream transportStream = new NetworkStream(socket, ownsSocket: true);
        TdsTokenWriter? writer = null;
        try
        {
            // TDS 8.0 (Encrypt=Strict) opens with a bare TLS ClientHello
            // negotiating ALPN "tds/8.0", and every TDS packet — prelogin
            // included — then flows inside the TLS channel. TDS 7.x opens
            // with a cleartext PRELOGIN packet and wraps the TLS handshake
            // in prelogin packets afterward. The first byte on the wire
            // routes between them.
            var peek = new byte[1];
            if (await socket.ReceiveAsync(peek, SocketFlags.Peek, cancellationToken).ConfigureAwait(true) == 0)
                return;

            var strictEncryption = peek[0] == Tds.TlsRecordHandshake;
            if (strictEncryption)
            {
                var strictSsl = new SslStream(transportStream, leaveInnerStreamOpen: false);
                transportStream = strictSsl;
                await strictSsl.AuthenticateAsServerAsync(
                    new SslServerAuthenticationOptions
                    {
                        ServerCertificate = certificate,
                        ApplicationProtocols = [Tds8AlpnProtocol],
                    },
                    cancellationToken).ConfigureAwait(true);
            }

            var transport = new TdsPacketTransport(transportStream);

            var prelogin = await transport.ReadMessageAsync(cancellationToken).ConfigureAwait(true);
            if (prelogin is null || prelogin.PacketType != Tds.PacketPrelogin)
                return;

            var clientEncryption = ParsePreloginEncryption(prelogin.Payload);
            var fedAuthRequested = ParsePreloginHasOption(prelogin.Payload, Tds.PreloginFedAuthRequired);
            var marsRequested = ParsePreloginMars(prelogin.Payload);
            // The client's wish is answered in kind, as by a real server that
            // doesn't force encryption (probed 2027-01-01 against SQL Server
            // 2025): one that asks for none (Encrypt=False) has its login
            // encrypted and nothing after it, and one that says it can't, or
            // says nothing, sends even its login in the clear.
            var encryption = strictEncryption ? Tds.EncryptRequired : clientEncryption switch
            {
                null or Tds.EncryptOff or Tds.EncryptNotSupported => clientEncryption,
                _ => Tds.EncryptOn,
            };
            var loginOnly = encryption == Tds.EncryptOff;
            var encrypted = encryption is Tds.EncryptOn or Tds.EncryptRequired;
            await transport.WritePacketAsync(Tds.PacketTabularResult, BuildPreloginResponse(fedAuthRequested, marsRequested, encryption), endOfMessage: true, cancellationToken).ConfigureAwait(true);
            var clearStream = transportStream;
            if (!strictEncryption && (loginOnly || encrypted))
            {
                var framing = new TlsHandshakeFramingStream(clearStream);
                var ssl = new SslStream(framing, leaveInnerStreamOpen: false);
                transportStream = ssl;
                // TLS 1.2 ceiling, matching SqlClient and real SQL Server for
                // prelogin-wrapped encryption: a TLS 1.3 server emits session
                // tickets at handshake completion, which would still be wrapped
                // in prelogin packets after the client has switched to reading
                // raw records. The strict path above is the protocol's TLS 1.3
                // home (records flow raw, so tickets are harmless).
#pragma warning disable CA5398
                await ssl.AuthenticateAsServerAsync(
                    new SslServerAuthenticationOptions
                    {
                        ServerCertificate = certificate,
                        EnabledSslProtocols = SslProtocols.Tls12,
                    },
                    cancellationToken).ConfigureAwait(true);
#pragma warning restore CA5398
                if (loginOnly)
                {
                    framing.EnableRecordPassthrough();
                    transport.SwitchStreamPastNextPacket(clearStream, () =>
                    {
                        transportStream = clearStream;
                        framing.Detach();
                        ssl.Dispose();
                    });
                }
                else
                {
                    framing.EnablePassthrough();
                }
                transport.SwitchStream(ssl);
            }

            var loginMessage = await transport.ReadMessageAsync(cancellationToken).ConfigureAwait(true);
            if (loginMessage is null || loginMessage.PacketType != Tds.PacketLogin7)
                return;

            var login = Login7Request.Parse(loginMessage.Payload);
            if (login.PacketSize >= 512)
                transport.PacketSize = GrantedPacketSize(login.PacketSize, encrypted);

            // The native json and vector types go to a client that asked for
            // them, at the highest version modeled (captured 2026-10-02 against
            // SQL Server 2025 through SqlClient 7.0.2).
            this.jsonSupportVersion = Math.Min(login.JsonSupportVersion, (byte)1);
            this.vectorSupportVersion = Math.Min(login.VectorSupportVersion, (byte)1);
            this.utf8Support = login.Utf8Support;
            this.dataClassificationVersion = Math.Min(login.DataClassificationVersion, (byte)2);
            this.columnEncryption = login.ColumnEncryption;
            writer = new TdsTokenWriter(transport) { NativeJson = this.jsonSupportVersion > 0, NativeVector = this.vectorSupportVersion > 0, Utf8Support = this.utf8Support, DataClassificationVersion = this.dataClassificationVersion, ColumnEncryption = this.columnEncryption };
            if (simulation.RefuseLogin(login.UserName, login.Password, ClientForErrorLog(socket), login.NewPassword) is { } refusal)
            {
                // Probe-confirmed shape: one error at severity 14 state 1 — Msg
                // 18456 with identical wording for a wrong password, an unknown
                // login, an empty password and a login without CONNECT SQL (the
                // real server masks the detailed state from clients), Msg 18470
                // for a disabled one — then the connection closes.
                writer.WriteErrorOrInfo(Tds.TokenError, refusal.Number, refusal.State, refusal.Class, refusal.Message, "SIMULATED", "", 1);
                writer.WriteDone(Tds.DoneError, 0);
                await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
                return;
            }

            if (!this.TryOpenConnection(login, writer))
            {
                await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
                return;
            }

            if (login.NewPassword is { } newPassword)
                simulation.ChangePassword(login.UserName, newPassword);
            transport.Spid = unchecked((ushort)this.connection!.Spid);
            this.connection.Transport = transport.Counters = new ConnectionTransport(
                Ipv4Form(socket.RemoteEndPoint), Ipv4Form(socket.LocalEndPoint), login.TdsVersion, transport.PacketSize, encrypted);
            ParsePreloginTraceId(prelogin.Payload, this.connection.Transport);
            if (!this.TryFireLogonTriggers(writer))
            {
                await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
                return;
            }
            this.connection.TransactionEvents = [];
            this.connection.RunsMars = marsRequested;
            this.WriteLoginResponse(writer, transport.PacketSize, login.TdsVersion == Tds.Version8 ? Tds.Version8 : Tds.Version74);
            await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);

            // MARS negotiated: prelogin, TLS, and LOGIN7 stayed raw (the login
            // response above is unwrapped), but every post-login TDS message is
            // wrapped in SMP frames. Hand the socket to the multiplexer, which
            // demuxes SMP sessions and drives one batch loop per session against
            // this shared connection. Non-MARS keeps the single-session loop
            // below byte-for-byte.
            if (marsRequested)
            {
                this.connection.ScopesTransactionsToBatch = true;
                this.connection.PublishedSettings = SessionSettings.Capture(this.connection);
                this.marsPacketSize = transport.PacketSize;
                this.connection.MarsPacketBytes = transport.PacketSize;
                this.multiplexer = new SmpMultiplexer(transportStream, this, this.connection.Transport);
                await this.multiplexer.RunAsync(cancellationToken).ConfigureAwait(true);
                return;
            }

            // One inbound read is always in flight. Between requests it is the
            // next request; while one runs it is the watcher. It is never cancelled mid-read —
            // it is carried forward across iterations — so packet framing can
            // never be corrupted by a partially-consumed read.
            var pendingRead = transport.ReadMessageAsync(cancellationToken).AsTask();
            var bulk = new BulkLoadWait();
            while (true)
            {
                var message = await pendingRead.ConfigureAwait(true);
                if (message is null)
                    return;

                // A WRITETEXT BULK waiting for its data takes whatever comes
                // next, in place of what that message asks.
                string? resumed = null;
                if (this.connection!.ParkedBulkText is { } parkedBulkText)
                {
                    if (!await this.TakeBulkTextDataAsync(parkedBulkText, message, writer, cancellationToken).ConfigureAwait(true))
                        return;
                    if (this.connection.ParkedBulkText is null)
                    {
                        pendingRead = transport.ReadMessageAsync(cancellationToken).AsTask();
                        continue;
                    }
                    resumed = parkedBulkText.CommandText;
                }

                if (message.PacketType == Tds.PacketAttention)
                {
                    // Attention with nothing executing: the session was idle, or
                    // the attention raced a response that already completed
                    // naturally. Either way, acknowledge it — SqlClient waits for
                    // the DONE_ATTN before declaring the connection reusable — and
                    // keep the session alive.
                    this.AbandonBulkLoad(bulk);
                    await this.WriteAttentionAcknowledgmentAsync(writer, interrupted: false, cancellationToken).ConfigureAwait(true);
                    await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
                    pendingRead = transport.ReadMessageAsync(cancellationToken).AsTask();
                    continue;
                }

                this.WatchClient(transport, cancellationToken);
                this.AssertOnEngineThread();
                await this.ServeRequestAsync(message, resumed, bulk, writer, cancellationToken).ConfigureAwait(true);
                this.WriteSessionStateChanges(writer);

                // Only the watcher and another session's KILL cancel a request,
                // and the watcher does as it completes. An attention that
                // arrives after this check leaves it to be carried forward and
                // acknowledged on the next iteration's idle branch, never lost.
                var cancelled = this.connection!.ExecutionCancellationRequested;
                if (cancelled && this.connection.Killed)
                {
                    // Its error tokens and the DONE that carries the
                    // server-error bit stand where an attention's
                    // acknowledgment would, and the connection closes behind
                    // them.
                    var killed = SimulatedSqlException.SessionKilled();
                    WriteErrors(writer, killed);
                    writer.WriteDoneToken(Tds.TokenDone, ErrorDoneStatus(killed), 0, StatementDoneKind.Batch);
                }
                else if (cancelled)
                {
                    // With the client gone there is nobody to answer; the
                    // session's end rolls back what the request left open.
                    if (await this.watcher!.ConfigureAwait(true) is null)
                        return;
                    // The engine settled the cancelled request as it unwound
                    // (SimulatedDbConnection.SettleCancelledExecution); send
                    // what that announces, then the single DONE_ATTN the
                    // client is waiting for.
                    bulk.Announced = null;
                    await this.WriteAttentionAcknowledgmentAsync(writer, interrupted: true, cancellationToken).ConfigureAwait(true);
                }

                await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);

                // A command whose error ended the session closed its connection;
                // real drops the client there too.
                if (this.connection!.State == System.Data.ConnectionState.Closed)
                    return;

                // The watcher's read is the next request, or still awaits it,
                // unless it brought the attention.
                pendingRead = cancelled ? transport.ReadMessageAsync(cancellationToken).AsTask() : this.watcher!;
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException or InvalidDataException or AuthenticationException)
        {
            // Client disconnects, listener teardown, and malformed traffic
            // all land here; the session simply ends.
        }
#pragma warning disable CA1031 // Terminal backstop: every exception type must surface as an in-band severe error, not a silent transport reset.
        catch (Exception)
        {
            // Terminal crash boundary: an exception the typed handlers above
            // didn't anticipate (and never converted to an ERROR token). Rather
            // than letting the session die silently — the client seeing only a
            // raw transport reset — emit a best-effort in-band severe error so
            // SqlClient surfaces a SqlException, then let the connection close.
            await TryWriteSevereErrorAsync(writer, cancellationToken).ConfigureAwait(true);
        }
#pragma warning restore CA1031
        finally
        {
            // The connection, transaction, and MARS machinery are torn down in
            // Dispose (invoked by the listener once this returns); here only the
            // transport stream, a RunAsync-local, needs releasing.
            await transportStream.DisposeAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Starts the <see cref="watcher"/> for the request about to run.</summary>
    private void WatchClient(TdsPacketTransport transport, CancellationToken cancellationToken)
    {
        this.watched = new(this.connection!);
        // Not every request opens a scope of its own: a cursor call's cancel
        // would otherwise reach the statement before it, whose own cancel would
        // end the call.
        _ = this.connection!.BeginExecutionScope(timeout: null, ownRequest: null);
        this.watcher = transport.ReadMessageAsync(cancellationToken).AsTask();
        _ = this.watcher.ContinueWith(
            static (read, state) =>
            {
                _ = read.Exception;
                if (EndsRequest(read))
                    ((WatchedRequest)state!).Cancel();
            },
            this.watched,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.DenyChildAttach,
            TaskScheduler.Default);
    }

    /// <summary>One request as the connection it runs on numbers it, which a pooled connection's reset replaces.</summary>
    private sealed class WatchedRequest(SimulatedDbConnection connection)
    {
        private volatile Tuple<SimulatedDbConnection, long> target = Tuple.Create(connection, connection.BeginRequest());

        public void MoveTo(SimulatedDbConnection fresh) => this.target = Tuple.Create(fresh, fresh.BeginRequest());

        public void Cancel()
        {
            var (connection, number) = this.target;
            connection.CancelRequest(number);
        }
    }

    private static bool EndsRequest(Task<TdsMessage?> read) =>
        !read.IsCompletedSuccessfully || read.Result is null or { PacketType: Tds.PacketAttention };

    /// <summary>
    /// Runs one request, <paramref name="resumed"/> the text of the batch it
    /// brings the data of, counted as a command of the session throughout, so
    /// a KILL cancels it for this thread to roll back whatever it is doing.
    /// </summary>
    private async ValueTask ServeRequestAsync(TdsMessage message, string? resumed, BulkLoadWait bulk, TdsTokenWriter writer, CancellationToken cancellationToken)
    {
        try
        {
            this.connection!.BeginCommand();
        }
        catch (SimulatedSqlException broken)
        {
            WriteErrors(writer, AtLineOne(broken));
            writer.WriteDone(Tds.DoneError, 0);
            return;
        }
        try
        {
            // Rows real awaits are the only thing it takes next: anything else
            // is refused unread.
            if (resumed is not null)
            {
                await this.ExecuteBatchTextAsync(resumed, writer, cancellationToken).ConfigureAwait(true);
                return;
            }
            if (bulk.Announced is not null || message.PacketType == Tds.PacketBulkLoad)
            {
                await this.ExecuteBulkLoadAsync(message, bulk, writer, cancellationToken).ConfigureAwait(true);
                return;
            }
            switch (message.PacketType)
            {
                case Tds.PacketSqlBatch:
                    await this.ExecuteBatchAsync(message, bulk, writer, cancellationToken).ConfigureAwait(true);
                    break;
                case Tds.PacketRpc:
                    await this.ExecuteRpcMessageAsync(message, writer, cancellationToken).ConfigureAwait(true);
                    break;
                case Tds.PacketTransactionManager:
                    this.ExecuteTransactionManagerRequest(message, writer);
                    break;
                default:
                    writer.WriteErrorOrInfo(
                        Tds.TokenError, 50000, 1, 16,
                        $"The SqlServerSimulator network listener does not support TDS request type {message.PacketType}.",
                        "SIMULATED", "", 1);
                    writer.WriteDone(Tds.DoneError, 0);
                    break;
            }
        }
        finally
        {
            this.connection!.EndWireRequest();
        }
    }

    /// <summary>
    /// The Msg 0 / severity 20 error real SQL Server sends when an internal
    /// failure aborts the current command; SqlClient treats severity ≥ 20 as
    /// fatal — it surfaces a <c>SqlException</c> and marks the connection dead.
    /// </summary>
    internal const string SevereErrorMessage = "A severe error occurred on the current command. The results, if any, should be discarded.";

    /// <summary>
    /// Whether an exception none of the per-statement typed catches anticipated
    /// can still be reported in band as a <em>statement-level</em> error,
    /// leaving the session usable — as opposed to escaping to the terminal
    /// crash boundary, which reports severity 20 and kills the connection.
    /// </summary>
    /// <remarks>
    /// <para>Worth the breadth because the alternative is disproportionate: a
    /// single unmodeled statement used to take the whole connection down with
    /// it, so in a test suite every later test sharing that connection failed
    /// too. One measured run had a single such statement account for 27 of 50
    /// failures — the cascade cost far exceeds the underlying gap.</para>
    /// <para>Two exclusions. Transport and cancellation types must keep flowing
    /// to the session loop, which owns disconnect and attention handling. And
    /// the writer must be at a token boundary: a fault that struck mid-token
    /// has already emitted a partial token, so appending ERROR would desync the
    /// stream — that case still belongs to the terminal backstop.</para>
    /// </remarks>
    private static bool IsRecoverableStatementFault(Exception ex, TdsTokenWriter writer) =>
        writer.AtTokenBoundary
        && ex is not (IOException or SocketException or ObjectDisposedException
            or OperationCanceledException or InvalidDataException or AuthenticationException);

    /// <summary>
    /// Reports an unanticipated exception as a severity-16 statement error, so
    /// the client sees a diagnosable failure and keeps the connection. The
    /// exception type is named because these are simulator defects rather than
    /// modeled SQL Server behavior, and the type is what makes them findable.
    /// </summary>
    private static void WriteUnexpectedStatementFault(TdsTokenWriter writer, Exception ex) =>
        writer.WriteErrorOrInfo(
            Tds.TokenError, 50000, 1, 16,
            $"SqlServerSimulator: unhandled {ex.GetType().Name}: {ex.Message}", "SIMULATED", "", 1);

    /// <summary>
    /// Best-effort terminal backstop: appends a severity-20 ERROR + DONE to the
    /// response and flushes it, so an otherwise-silent session crash reaches the
    /// client as a <c>SqlException</c> rather than a bare transport reset. Only
    /// runs when the writer is at a token boundary
    /// (<see cref="TdsTokenWriter.AtTokenBoundary"/>) — a crash that struck
    /// mid-COLMETADATA / mid-ROW left a partial token buffered, and appending
    /// another token there would desync the stream, so the connection just
    /// closes. Any bytes already flushed for the current response stay
    /// well-formed: an ERROR token legally follows complete tokens (even a
    /// partial result set the client then discards).
    /// </summary>
    private static async ValueTask TryWriteSevereErrorAsync(TdsTokenWriter? writer, CancellationToken cancellationToken)
    {
        if (writer is null || !writer.AtTokenBoundary)
            return;

        try
        {
            writer.WriteErrorOrInfo(Tds.TokenError, 0, 1, 20, SevereErrorMessage, ServerName, "", 0);
            writer.WriteDone(Tds.DoneError, 0);
            await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException or InvalidDataException or AuthenticationException)
        {
            // The connection is already going away; the backstop is best-effort.
        }
    }

    private bool TryOpenConnection(Login7Request login, TdsTokenWriter writer)
    {
        // A recovery opens the database the broken session was in, whatever has
        // become of the one it logged in to (probed 2026-12-28 against SQL
        // Server 2025).
        var requestedDatabase = login.RecoveredDatabase.Length != 0 ? login.RecoveredDatabase : login.Database;
        var userName = login.UserName;
        var opened = simulation.CreateDbConnection();
        opened.OpenSession();
        // LOGIN7 carries the client's workstation and application names; the
        // session keeps them for HOST_NAME() / APP_NAME(),
        // sys.dm_exec_sessions and the sp_who family.
        opened.ClientHostName = login.HostName;
        opened.ClientApplicationName = login.AppName;
        opened.ClientProcessId = login.ClientProcessId;
        opened.OriginalDatabaseName = login.Database;
        var target = opened.CurrentDatabase;
        if (login.RecoveredDatabase.Length != 0)
        {
            _ = simulation.TryFindDefaultDatabase(opened, userName, out var own);
            this.loginDatabase = login.Database.Length != 0 ? login.Database : own.Name;
        }
        if (requestedDatabase.Length > 0)
        {
            // A database an ALTER DATABASE … WITH ROLLBACK holds in transition
            // refuses the login at once with a lone Msg 18456 state 1 — no
            // Msg 4060 — which SqlClient doesn't retry (probed 2026-10-11
            // against SQL Server 2022).
            if (simulation.Databases.TryGetValue(requestedDatabase, out var requested) && requested.IsInTransitionFor(opened))
            {
                var refusal = SimulatedSqlException.LoginFailed(userName);
                writer.WriteErrorOrInfo(Tds.TokenError, refusal.Number, refusal.State, refusal.Class, refusal.Message, "SIMULATED", "", 1);
                writer.WriteDone(Tds.DoneError, 0);
                opened.Dispose();
                return false;
            }
            var reached = false;
            try
            {
                opened.ChangeDatabase(requestedDatabase);
                reached = Simulation.TryMapLoginToDatabaseUser(simulation, opened.CurrentDatabase, userName, out _);
            }
            catch (SimulatedSqlException)
            {
                // Said below: the engine's Msg 911 is a mid-session USE's.
            }
            if (reached)
            {
                target = opened.CurrentDatabase;
            }
            else if (!login.FallsBackToDefaultDatabase)
            {
                // Probe-confirmed shape for a login whose requested database
                // can't be opened: Msg 4060 severity 11 (database name in
                // double quotes) followed by Msg 18456 severity 14, then the
                // connection closes.
                return this.FailLogin(writer, requestedDatabase, userName, opened, requestedDatabase);
            }
            else
            {
                opened.ChangeDatabase(target.Name);
                if (!simulation.TryFindDefaultDatabase(opened, userName, out target))
                    return FailLogin(writer, SimulatedSqlException.CannotOpenUserDefaultDatabase(), userName, opened);
                var fallback = SimulatedSqlException.UsingDefaultDatabaseInstead(requestedDatabase, target.Name);
                writer.WriteErrorOrInfo(Tds.TokenError, fallback.Number, fallback.State, fallback.Class, fallback.Message, ServerName, "", 1);
                opened.ChangeDatabase(target.Name);
            }
        }
        else if (!simulation.TryFindDefaultDatabase(opened, userName, out target))
        {
            simulation.LogLoginFailure(userName, 18456, 40, simulation.DefaultDatabaseReason(userName), ClientForErrorLog(socket));
            return FailLogin(writer, SimulatedSqlException.CannotOpenUserDefaultDatabase(), userName, opened);
        }
        else if (!ReferenceEquals(target, opened.CurrentDatabase))
        {
            opened.ChangeDatabase(target.Name);
        }

        // Map the validated login to its database user in the connect-target
        // database and stamp the session principal (mapped user / guest-in-
        // master / 4060-refusal per the shared resolution). A refusal writes the
        // same 4060 + 18456 pair as a missing database.
        if (!Simulation.TryMapLoginToDatabaseUser(simulation, target, userName, out var principal))
            return this.FailLogin(writer, target.Name, userName, opened, requestedDatabase);
        opened.Security = simulation.BuildAuthenticatedSecurityContext(principal, userName, login.NewPassword ?? login.Password);
        var askedLanguage = login.RecoveredLanguage.Length != 0 ? login.RecoveredLanguage : login.Language;
        if (askedLanguage.Length != 0 && Language.Find(askedLanguage) is null)
        {
            simulation.LogLoginFailure(userName, 18456, 17, "Unable to determine the initial language and date format.", ClientForErrorLog(socket));
            var languageRefusal = SimulatedSqlException.LoginLanguageNotFound(askedLanguage);
            writer.WriteErrorOrInfo(Tds.TokenError, languageRefusal.Number, languageRefusal.State, languageRefusal.Class, languageRefusal.Message, ServerName, "", 1);
            writer.WriteErrorOrInfo(Tds.TokenError, 18456, 1, 14, $"Login failed for user '{userName}'.", ServerName, "", 1);
            writer.WriteEnvChange(Tds.EnvDatabase, opened.Database, "master");
            writer.WriteErrorOrInfo(Tds.TokenInfo, 5701, 2, 0, $"Changed database context to '{opened.Database}'.", ServerName, "", 1);
            writer.WriteDone(Tds.DoneError, 0);
            opened.Dispose();
            return false;
        }
        opened.StartLoginSession(userName, login.Language);
        this.loginDatabase ??= opened.Database;
        if (login.SessionRecovery)
        {
            this.sessionStates = new SessionStates();
            if (login.RecoveredLanguage.Length != 0)
                opened.Language = Language.Find(login.RecoveredLanguage)!;
            SessionStates.Recover(opened, login.RecoveredStates);
            opened.RowCountLost = login.RecoveredStates.Length != 0;
        }

        opened.FramesEveryStatement = true;
        opened.AbortTransport = this.CloseGracefully;
        this.connection = opened;
        return true;
    }

    /// <summary>
    /// Runs the server's logon triggers for the login just settled. A refusal
    /// reaches the client after the login's database and language notices, as
    /// real sends them (probed 2026-09-28 against SQL Server 2025: SqlClient
    /// reports Msg 17892 with Msg 5701 and 5703 beside it), and closes the
    /// connection without a LOGINACK.
    /// </summary>
    private bool TryFireLogonTriggers(TdsTokenWriter writer)
    {
        this.AssertOnEngineThread();
        var opened = this.connection!;
        try
        {
            simulation.FireLogonTriggers(opened, isPooled: false);
            return true;
        }
        catch (SimulatedSqlException ex)
        {
            var database = opened.Database;
            writer.WriteEnvChange(Tds.EnvDatabase, database, "master");
            writer.WriteErrorOrInfo(Tds.TokenInfo, 5701, 2, 0, $"Changed database context to '{database}'.", ServerName, "", 1);
            writer.WriteEnvChange(Tds.EnvLanguage, opened.Language.Name, "");
            writer.WriteErrorOrInfo(Tds.TokenInfo, 5703, 1, 0, opened.Language.ChangedMessage, ServerName, "", 1);
            WriteErrors(writer, ex);
            writer.WriteDone(Tds.DoneError, 0);
            this.connection = null;
            opened.Dispose();
            return false;
        }
    }

    /// <summary>
    /// Refuses a login its database can't be opened for — Msg 4060 then Msg
    /// 18456 — logging the refusal at state 38 when the login named the
    /// database itself.
    /// </summary>
    private bool FailLogin(TdsTokenWriter writer, string databaseName, string userName, SimulatedDbConnection opened, string requestedDatabase)
    {
        if (requestedDatabase.Length > 0)
            simulation.LogLoginFailure(userName, 18456, 38, Simulation.ExplicitDatabaseReason(requestedDatabase), ClientForErrorLog(socket));
        return FailLogin(writer, SimulatedSqlException.CannotOpenDatabaseRequestedByLogin(databaseName), userName, opened);
    }

    private static bool FailLogin(TdsTokenWriter writer, SimulatedSqlException reason, string userName, SimulatedDbConnection opened)
    {
        writer.WriteErrorOrInfo(Tds.TokenError, reason.Number, reason.State, reason.Class, reason.Message, "SIMULATED", "", 1);
        writer.WriteErrorOrInfo(Tds.TokenError, 18456, 1, 14, $"Login failed for user '{userName}'.", "SIMULATED", "", 1);
        writer.WriteDone(Tds.DoneError, 0);
        opened.Dispose();
        return false;
    }

    /// <summary>
    /// The packet size a login that asks for <paramref name="asked"/> bytes
    /// gets: a multiple of four, short of the last 192 bytes under a multiple
    /// of 8,192, and 32,764 at the most, or 16,384 where everything is
    /// encrypted (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static int GrantedPacketSize(int asked, bool encrypted)
    {
        if (encrypted && asked > 16384)
            return 16384;
        if (asked > short.MaxValue)
            return short.MaxValue & ~3;
        var pagesEnd = (asked + 8191) & ~8191;
        return Math.Min(asked & ~3, pagesEnd - asked < 192 ? pagesEnd - 192 : asked);
    }

    private void WriteLoginResponse(TdsTokenWriter writer, int packetSize, uint tdsVersion)
    {
        var database = this.connection!.Database;
        writer.WriteEnvChange(Tds.EnvDatabase, database, "master");
        writer.WriteErrorOrInfo(Tds.TokenInfo, 5701, 2, 0, $"Changed database context to '{database}'.", "SIMULATED", "", 1);
        // The login's database's collation, whose code page the client encodes
        // its varchar parameters in (probed 2026-12-27 against SQL Server 2025).
        var collation = TdsCollationCodec.For(this.connection.CurrentDatabase.Collation);
        writer.WriteEnvChangeSqlCollation(collation.Info, collation.SortId);
        // The session starts in the language its login settled.
        var language = this.connection.Language;
        writer.WriteEnvChange(Tds.EnvLanguage, language.Name, "");
        writer.WriteErrorOrInfo(Tds.TokenInfo, 5703, 1, 0, language.ChangedMessage, "SIMULATED", "", 1);
        this.announcedLanguage = language.Name;
        writer.WriteLoginAck(
            tdsVersion,
            "Microsoft SQL Server",
            checked((byte)ReferenceBuild.Version.Major),
            checked((byte)ReferenceBuild.Version.Minor),
            checked((ushort)ReferenceBuild.Version.Build));
        writer.WriteEnvChange(Tds.EnvPacketSize, packetSize.ToString(System.Globalization.CultureInfo.InvariantCulture), Tds.DefaultPacketSize.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // Real acknowledges a requested feature after the packet-size change,
        // UTF-8 support at version 1 ahead of the json and vector pair
        // (captured 2026-10-18 against SQL Server 2025).
        // Session recovery comes first, with every state (captured 2026-12-28).
        if (this.sessionStates is not null || this.columnEncryption || this.dataClassificationVersion > 0 || this.utf8Support || this.jsonSupportVersion > 0 || this.vectorSupportVersion > 0)
        {
            Span<(byte, byte)> features = stackalloc (byte, byte)[5];
            var count = 0;
            if (this.columnEncryption)
                features[count++] = (0x04, 1);
            if (this.dataClassificationVersion > 0)
                features[count++] = (0x09, this.dataClassificationVersion);
            if (this.utf8Support)
                features[count++] = (0x0A, 1);
            if (this.jsonSupportVersion > 0)
                features[count++] = (0x0D, this.jsonSupportVersion);
            if (this.vectorSupportVersion > 0)
                features[count++] = (0x0E, this.vectorSupportVersion);
            writer.WriteFeatureExtAck(this.sessionStates?.Acknowledge(this.connection), features[..count]);
        }
        writer.WriteDone(Tds.DoneFinal, 0);
    }

    /// <summary>
    /// Cancels the request <paramref name="session"/> is serving. Called by
    /// the multiplexer when a client attention targets a session serving one,
    /// running or parked between its statements; the request object is that
    /// request's alone, so the cancel can't reach the next.
    /// </summary>
    public void CancelConnectionExecution(SmpSession session) => Volatile.Read(ref session.Request)?.Cancel();

    /// <summary>
    /// Serves one request of a MARS logical session: runs it under the
    /// connection's execution gate into the session's deferred-flush writer —
    /// stepping out between statements while what it produced waits on the
    /// client (see <see cref="SendWhatTheClientTakesAsync"/>) — then acknowledges
    /// any attention and sends the rest of the response.
    /// </summary>
    private async Task ServeMarsRequestAsync(SmpSession session, SessionRequest request, TdsMessage message, TdsTokenWriter writer, CancellationToken cancellationToken)
    {
        bool cancelled;
        if (message.PacketType is Tds.PacketSqlBatch or Tds.PacketRpc or Tds.PacketTransactionManager)
            request.OutstandingRequestCount = ReadOutstandingRequestCount(message.Payload);
        Volatile.Write(ref session.Request, request);
        session.Executing = true;
        try
        {
            // Another request sending a DML statement's OUTPUT rows holds the
            // session: this one waits beside it, outside the gate so that
            // request can drain, until Msg 3980 refuses it.
            await this.connection!.AwaitSessionAsync(request, timeout: null, stop: () => request.AttentionReceived).ConfigureAwait(true);
            await this.engineExecutionGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        }
        catch
        {
            session.Executing = false;
            throw;
        }
        this.AssertOnEngineThread();
        this.connection!.ResumeRequest(request);
        try
        {
            // Another request still pending can refuse this one outright.
            if (this.connection.RefuseNewRequest() is { } refused)
            {
                WriteErrors(writer, AtLineOne(refused));
                writer.WriteDone(Tds.DoneError, 0);
            }
            else
            {
                await this.ServeRequestAsync(message, resumed: null, session.Bulk, writer, cancellationToken).ConfigureAwait(true);
                this.WriteSessionStateChanges(writer);
            }

            // Read under the lock: the engine settled a cancelled batch (its
            // XACT_ABORT rollback included) as it unwound here.
            cancelled = this.connection!.ExecutionCancellationRequested;
        }
        finally
        {
            this.connection!.SuspendRequest(request, finished: true);
            session.Executing = false;
            _ = this.engineExecutionGate.Release();
        }

        // Consume any attention the multiplexer signalled. Reading the flag
        // with an exchange AFTER clearing Executing closes the race where the
        // attention lands just as execution finishes: the multiplexer either
        // saw Executing and left the flag for this exchange, or saw it cleared
        // and fed the pipe — the exchange de-dupes so exactly one site emits
        // the DONE_ATTN.
        var attention = Interlocked.Exchange(ref session.AttentionState, 0) == 1;
        if (this.connection!.Killed)
        {
            // As without MARS, but that the connection's other requests share
            // the socket, which goes with the session.
            var killed = SimulatedSqlException.SessionKilled();
            WriteErrors(writer, killed);
            writer.WriteDoneToken(Tds.TokenDone, ErrorDoneStatus(killed), 0, StatementDoneKind.Batch);
            await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
            this.CloseGracefully();
            return;
        }
        if (cancelled || attention)
        {
            this.AbandonBulkLoad(session.Bulk);
            await this.WriteAttentionAcknowledgmentAsync(writer, interrupted: cancelled, cancellationToken).ConfigureAwait(true);
        }

        await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>
    /// Runs the TDS batch loop for one SMP logical session. Mirrors the
    /// non-MARS loop but over a per-session transport riding the session's
    /// demuxed stream, guards engine execution with the per-connection
    /// execution gate, and buffers each statement's output (deferred flush)
    /// so a window-blocked send happens outside the gate. All logical
    /// sessions share this session's <see cref="SimulatedDbConnection"/>.
    /// </summary>
    public async Task RunMarsSessionAsync(SmpSession session, CancellationToken cancellationToken)
    {
        CultureScope.SetEngine();
        using var logicalStream = new SmpSessionStream(session);
        var transport = new TdsPacketTransport(logicalStream)
        {
            PacketSize = this.marsPacketSize,
            Spid = unchecked((ushort)this.connection!.Spid),
            Counters = session.Transport,
        };
        var writer = new TdsTokenWriter(transport) { DeferFlush = true, MarsSession = session, NativeJson = this.jsonSupportVersion > 0, NativeVector = this.vectorSupportVersion > 0, Utf8Support = this.utf8Support, DataClassificationVersion = this.dataClassificationVersion, ColumnEncryption = this.columnEncryption };
        try
        {
            while (true)
            {
                var message = await transport.ReadMessageAsync(cancellationToken).ConfigureAwait(true);
                if (message is null)
                    return;

                if (message.PacketType == Tds.PacketAttention)
                {
                    // Idle-session attention, delivered through the pipe (the
                    // executing case is handled after the switch). Ack only if
                    // this consumes the flag — a post-execution check may already
                    // have consumed it when the attention raced completion.
                    this.AbandonBulkLoad(session.Bulk);
                    if (Interlocked.Exchange(ref session.AttentionState, 0) == 1)
                    {
                        await this.WriteAttentionAcknowledgmentAsync(writer, interrupted: false, cancellationToken).ConfigureAwait(true);
                        await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
                    }

                    continue;
                }

                var serving = this.connection!;
                var request = serving.BeginSessionRequest(inProcess: false);
                request.RequestId = session.Sid + 1;
                // The request is done once its whole response has gone out,
                // which for a large result waits on the client: it ends as its
                // last packet goes, or on the way out if no packet does. A
                // rollback another request made of the transaction it works on
                // meanwhile ends its response with Msg 3998.
                var ended = false;
                void End()
                {
                    if (ended)
                        return;
                    ended = true;
                    if (request.TransactionEndedUnder && writer.ReopenFinalDone())
                    {
                        var uncommittable = AtLineOne(SimulatedSqlException.UncommittableTransactionAtEndOfBatch());
                        WriteErrors(writer, uncommittable);
                        writer.WriteDoneToken(Tds.TokenDone, ErrorDoneStatus(uncommittable), 0, StatementDoneKind.Batch);
                    }
                    EndRequest();
                }
                // A reset moves the request to the fresh connection.
                void EndRequest() => (this.connection ?? serving).EndSessionRequest(request);
                writer.BeforeEndOfMessage = End;
                writer.Request = request;
                try
                {
                    await this.ServeMarsRequestAsync(session, request, message, writer, cancellationToken).ConfigureAwait(true);
                }
                finally
                {
                    writer.BeforeEndOfMessage = null;
                    writer.Request = null;
                    if (!ended)
                    {
                        ended = true;
                        EndRequest();
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException or InvalidDataException or AuthenticationException)
        {
            // Client disconnect / teardown / malformed traffic ends the session.
        }
#pragma warning disable CA1031 // Terminal backstop: a MARS session's unanticipated exception must surface as a severe error, not silently kill the mux.
        catch (Exception)
        {
            // Terminal crash boundary for one MARS logical session: emit a
            // best-effort severe error rather than letting an unanticipated
            // exception fault the session loop and silently kill the whole mux.
            // The FIN in the finally still tears just this session down.
            await TryWriteSevereErrorAsync(writer, cancellationToken).ConfigureAwait(true);
        }
#pragma warning restore CA1031
        finally
        {
            try
            {
                await this.multiplexer!.SendFinAsync(session, CancellationToken.None).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
            {
            }
        }
    }

    private async ValueTask ExecuteBatchAsync(TdsMessage message, BulkLoadWait bulk, TdsTokenWriter writer, CancellationToken cancellationToken)
    {
        if (this.ResetRequested(message))
        {
            if (!this.TryResetConnection(writer))
                return;
            writer.WriteResetConnectionAck();
        }

        // Test-only: force an exception the typed catches below don't handle, to
        // exercise the terminal crash boundary. No-op in production (hook null).
        simulation.NetworkBatchCrashHookForTesting?.Invoke();
        // A query notification request rides the request's ALL_HEADERS.
        this.connection!.PendingQueryNotification = QueryNotificationRequest.FromAllHeaders(message.Payload);
        this.connection.Session.RequestActivity = ReadTraceActivity(message.Payload);
        var text = ExtractBatchText(message.Payload);
        var announced = IsBulkInsertBatch(text) ? new BulkLoadRequest(readRows: null) : null;
        await this.ExecuteBatchTextAsync(text, writer, cancellationToken, announced).ConfigureAwait(true);
        if (announced is { Accepted: true })
            bulk.Announced = text;
    }

    /// <summary>
    /// A command on the session's connection with no deadline of its own, for
    /// every command the session runs for its client. A client's
    /// <c>CommandTimeout</c> is the client's to enforce — SqlClient sends an
    /// attention when it expires, which the session honors — and real SQL
    /// Server ends nothing on a timer of its own, so a command left at the
    /// in-process default would end every request running past 30 seconds,
    /// whatever timeout the client chose.
    /// </summary>
    private static SimulatedDbCommand CreateCommand(SimulatedDbConnection connection) =>
        new(connection.Simulation, connection) { CommandTimeout = 0 };

    /// <summary>
    /// Runs a SQL batch's text and streams its response, converting an error
    /// that escapes it into the response's closing tokens.
    /// </summary>
    private async ValueTask ExecuteBatchTextAsync(string batchText, TdsTokenWriter writer, CancellationToken cancellationToken, BulkLoadRequest? bulkLoad = null)
    {
        this.databaseAtMessageStart = this.connection!.Database;
        try
        {
            using var command = CreateCommand(this.connection);
#pragma warning disable CA2100 // This IS a SQL endpoint: the batch text is the client's query by design.
            command.CommandText = batchText;
#pragma warning restore CA2100
            command.YieldsBetweenStatements = this.multiplexer is not null;
            command.StreamsResultRows = true;
            command.BulkLoad = bulkLoad;
            // A cancelled batch (return value true) leaves the DONE_ATTN
            // acknowledgment to the session loop; nothing more to emit here.
            _ = await this.StreamOutcomesAsync(command, writer, Tds.TokenDone, trailingTokensFollow: false, cancellationToken).ConfigureAwait(true);
        }
        catch (SimulatedSqlException ex)
        {
            if (!this.FlushInfoMessages(writer))
                TakeBackDoneAheadOfKill(writer, ex);
            WriteErrors(writer, ex);
            this.WriteSessionEnvChangesIfAny(writer);
            writer.WriteDoneToken(Tds.TokenDone, ErrorDoneStatus(ex), 0, StatementDoneKind.Batch);
        }
        catch (NotSupportedException ex)
        {
            _ = this.FlushInfoMessages(writer);
            writer.WriteErrorOrInfo(Tds.TokenError, 50000, 1, 16, $"SqlServerSimulator: {ex.Message}", "SIMULATED", "", 1);
            this.WriteSessionEnvChangesIfAny(writer);
            writer.WriteDoneToken(Tds.TokenDone, Tds.DoneError, 0, StatementDoneKind.Batch);
        }
#pragma warning disable CA1031 // Deliberate: an unmodeled statement must not cost the whole session — see IsRecoverableStatementFault.
        catch (Exception ex) when (IsRecoverableStatementFault(ex, writer))
        {
            _ = this.FlushInfoMessages(writer);
            WriteUnexpectedStatementFault(writer, ex);
            this.WriteSessionEnvChangesIfAny(writer);
            writer.WriteDoneToken(Tds.TokenDone, Tds.DoneError, 0, StatementDoneKind.Batch);
        }
#pragma warning restore CA1031
    }

    /// <summary>
    /// Tells a client that may recover the session what the request it just
    /// answered changed of it.
    /// </summary>
    private void WriteSessionStateChanges(TdsTokenWriter writer)
    {
        if (this.sessionStates is { } states && writer.EndsInDone && states.Changes(this.connection!) is { } changes)
            _ = writer.TryWriteSessionState(changes);
    }

    /// <summary>
    /// The session database when the current batch / RPC message began, for
    /// detecting a mid-message <c>USE</c>. Emitted as ENVCHANGE type 1 via
    /// <see cref="WriteSessionEnvChangesIfAny"/>, which must run
    /// BEFORE the response's final DONE: SqlClient's token reader stalls
    /// until command timeout on an ENVCHANGE that arrives after the last
    /// DONE (probe-confirmed 2026-07-15 — the SSMS freeze on
    /// <c>use [master]</c>; go-mssqldb tolerates the late position, which is
    /// how the ordering shipped unnoticed).
    /// </summary>
    private string? databaseAtMessageStart;

    /// <summary>
    /// The error that ended the statements an RPC ran, which closes the RPC's
    /// DONEPROC rather than a DONEINPROC of its own; set by
    /// <see cref="StreamOutcomesAsync"/> and taken by the RPC handler.
    /// </summary>
    private SimulatedSqlException? rpcEndingError;

    /// <summary>Whether <see cref="rpcEndingError"/> came before anything else the statements sent.</summary>
    private bool rpcEndedAtOnce;

    /// <summary>The language the session last announced with ENVCHANGE type 2.</summary>
    private string announcedLanguage = "us_english";

    /// <summary>
    /// Writes the session-state ENVCHANGEs a message may have earned: the
    /// database-change ENVCHANGE when the session database differs from
    /// <see cref="databaseAtMessageStart"/> (the <c>USE</c> statement's own
    /// INFO 5701 is the engine's, and precedes it here where real sends it
    /// after), and
    /// the transaction-ended ENVCHANGE when the engine ended the session's
    /// transaction underneath the TM layer. Idempotent — each arm records its
    /// new baseline, so the several call sites (per-final-DONE seams and error
    /// paths) emit at most once per change.
    /// </summary>
    private void WriteSessionEnvChangesIfAny(TdsTokenWriter writer)
    {
        this.WriteTransactionEnvChanges(writer);
        this.WriteDatabaseEnvChange(writer);
    }

    /// <summary>
    /// The database ENVCHANGE, when the session database differs from the one
    /// last announced.
    /// </summary>
    private void WriteDatabaseEnvChange(TdsTokenWriter writer)
    {
        var current = this.connection!.Database;
        if (this.databaseAtMessageStart is null || string.Equals(current, this.databaseAtMessageStart, StringComparison.Ordinal))
            return;
        writer.WriteEnvChange(Tds.EnvDatabase, current, this.databaseAtMessageStart);
        this.databaseAtMessageStart = current;
    }

    /// <summary>
    /// Writes a transaction ENVCHANGE for each transaction the session began or
    /// ended since the last call — by SQL text, a transaction-manager request,
    /// an implicit transaction or the engine (an error that rolls it back, a
    /// deadlock victim, a trigger's <c>ROLLBACK</c>) — as real does at the
    /// point it happens: begin in the new-value field, commit or rollback in
    /// the old-value field, under a descriptor unique across the server's
    /// sessions — the transaction's own id (probed 2026-09-28 against SQL
    /// Server 2025). Each call site sits
    /// ahead of the next token the response writes, so an event lands where
    /// real sends it, less the DONE real gives the statement that caused it.
    /// </summary>
    private void WriteTransactionEnvChanges(TdsTokenWriter writer, int limit = int.MaxValue)
    {
        if (this.connection?.TransactionEvents is not { Count: > 0 } events)
            return;
        var count = Math.Min(limit, events.Count);
        for (var i = 0; i < count; i++)
        {
            var (transactionEvent, transaction, _) = events[i];
            writer.WriteEnvChangeTransaction(
                transactionEvent switch
                {
                    TransactionEvent.Begin => Tds.EnvBeginTransaction,
                    TransactionEvent.Commit => Tds.EnvCommitTransaction,
                    _ => Tds.EnvRollbackTransaction,
                },
                (ulong)transaction.TransactionId);
        }
        events.RemoveRange(0, count);
    }

    /// <summary>
    /// How many transaction events are pending — taken before a lookahead
    /// runs the next statement, so that statement's events wait for its own
    /// tokens rather than going out ahead of the DONE of the one before it.
    /// </summary>
    private int PendingTransactionEventCount => this.connection?.TransactionEvents?.Count ?? 0;

    /// <summary>
    /// The pending transaction events the statement that produced
    /// <paramref name="outcome"/> had recorded by the time it finished, which
    /// go out ahead of its DONE; <paramref name="unstamped"/> for an outcome
    /// carrying no mark.
    /// </summary>
    private int EventsBefore(SimulatedStatementOutcome outcome, int unstamped)
    {
        if (outcome.TransactionEventMark < 0 || this.connection?.TransactionEvents is not { } events)
            return unstamped;
        var count = 0;
        while (count < events.Count && events[count].Serial < outcome.TransactionEventMark)
            count++;
        return count;
    }

    /// <summary>
    /// The pending transaction events that go out ahead of an outcome's first
    /// token: all of them, except that a rollback the outcome's own error
    /// caused goes out after that error, as real sends it (probed 2026-09-28
    /// against SQL Server 2025) — unless a system procedure rolled back before
    /// raising it (<see cref="SimulatedSqlException.FollowsTransactionEnd"/>).
    /// </summary>
    private int TransactionEventsAheadOf(SimulatedStatementOutcome outcome)
    {
        var count = this.EventsBefore(outcome, this.PendingTransactionEventCount);
        return count > 0
            && outcome is SimulatedErrorOutcome { Exception.FollowsTransactionEnd: false } or SimulatedSqlResultSet { EndedByError: true, ErrorCaught: false }
            && this.connection!.TransactionEvents![count - 1].Event == TransactionEvent.Rollback
                ? count - 1
                : count;
    }

    /// <summary>
    /// An outcome as the response renders it: whether its DONE is a
    /// DONEINPROC, which it is inside a procedure, trigger or dynamic-SQL
    /// scope and throughout an RPC.
    /// </summary>
    private readonly struct RenderedOutcome(SimulatedStatementOutcome outcome, bool inProc, bool withoutStatus = false)
    {
        public readonly SimulatedStatementOutcome Outcome = outcome;
        public readonly bool InProc = inProc;

        /// <summary>
        /// Whether a scope's exit, rendered as a DONEPROC, sends no
        /// RETURNSTATUS ahead of it: a nested one a resumed response renders
        /// at batch level (see <see cref="ResponseScopes.Resumed"/>).
        /// </summary>
        public readonly bool WithoutStatus = withoutStatus;
    }

    /// <summary>
    /// The procedure and dynamic-SQL scopes a response's outcomes are inside.
    /// </summary>
    private sealed class ResponseScopes
    {
        /// <summary>The scopes the response's outcomes entered and haven't left.</summary>
        public int Entered;

        /// <summary>
        /// The scopes the batch was inside when a bulk form suspended it,
        /// which the response resuming it is inside until it leaves them. Real
        /// renders that response at batch level throughout — a DONE where a
        /// DONEINPROC would go, a nested scope's exit a DONEPROC with no
        /// RETURNSTATUS, <c>NOCOUNT</c> dropping no DONE — until the outermost
        /// call returns (probed 2026-10-07 against SQL Server 2025).
        /// </summary>
        public int Resumed;
    }

    /// <summary>
    /// The scopes a suspended batch was inside, for the response resuming it
    /// (<see cref="ResponseScopes.Resumed"/>); 0 outside one.
    /// </summary>
    private int resumedScopes;

    /// <summary>
    /// The outcomes that put a token on the wire, each with where it renders.
    /// Scope entry markers write nothing, and inside a scope <c>NOCOUNT</c>
    /// drops every DONEINPROC that would carry neither a result set nor an
    /// error — a DML statement's, a <c>SET</c>'s, a nested call's — where at
    /// batch level it only clears the count bit (probed 2026-09-28 against
    /// SQL Server 2025). Filtering ahead of the writer is what lets the more
    /// bit read "another token follows".
    /// </summary>
    private static IEnumerable<RenderedOutcome> RenderedOutcomes(IEnumerable<SimulatedStatementOutcome> outcomes, bool rpc, ResponseScopes scopes)
    {
        foreach (var outcome in outcomes)
        {
            switch (outcome)
            {
                case SimulatedProcScopeBoundary { IsEnter: true }:
                    scopes.Entered++;
                    continue;
                case SimulatedProcScopeBoundary { Unsent: true }:
                    scopes.Entered = Math.Max(scopes.Entered - 1, 0);
                    continue;
                case SimulatedProcScopeBoundary when scopes.Resumed > 0:
                    if (scopes.Entered > 0)
                        scopes.Entered--;
                    else
                        scopes.Resumed--;
                    yield return scopes.Resumed > 0 || scopes.Entered > 0
                        ? new(outcome, inProc: false, withoutStatus: true)
                        : new(outcome, outcome.InModule || rpc);
                    continue;
                case SimulatedProcScopeBoundary exit:
                    scopes.Entered = Math.Max(scopes.Entered - 1, 0);
                    var nested = scopes.Entered > 0 || exit.InModule || rpc;
                    if (nested && exit.CountSuppressed == true && !exit.EndedByError)
                        continue;
                    yield return new(outcome, nested);
                    continue;
                case SimulatedReturnStatus when scopes.Resumed > 0:
                    yield return new(outcome, scopes.Entered > 0 || scopes.Resumed > 1);
                    continue;
                case SimulatedReturnStatus:
                    // Rendered where the exit it precedes would be.
                    yield return new(outcome, scopes.Entered > (rpc ? 0 : 1) || outcome.InModule);
                    continue;
            }
            if (scopes.Resumed > 0)
            {
                yield return new(outcome, inProc: false);
                continue;
            }
            var inProc = scopes.Entered > 0 || outcome.InModule || rpc;
            if (inProc && outcome is SimulatedNonQuery { CountSuppressed: true })
                continue;
            yield return new(outcome, inProc);
        }
    }

    /// <summary>
    /// Executes a command and streams its outcomes as result-set and DONE
    /// tokens, every statement closing with a DONE of its own that names its
    /// kind (<see cref="StatementDoneKind"/>) — a plain DONE at batch level,
    /// DONEINPROC inside a scope — and every procedure or dynamic-SQL scope
    /// with RETURNSTATUS + DONEPROC, or a DONEINPROC when it is nested in
    /// another. RPC responses pass <paramref name="trailingTokensFollow"/>,
    /// because RETURNVALUE / RETURNSTATUS / DONEPROC still follow and every
    /// DONEINPROC must carry the more bit. Fully drains the outcome
    /// enumerator, which is what triggers the engine's output-parameter
    /// writeback.
    /// </summary>
    private async ValueTask<bool> StreamOutcomesAsync(SimulatedDbCommand command, TdsTokenWriter writer, byte doneToken, bool trailingTokensFollow, CancellationToken cancellationToken)
    {
        // The request runs on, reported waiting on its client only while a
        // send of its response waits (see SessionToken.SendingToClient).
        var session = this.connection!.Session;
        var outer = session.SendingToClient;
        session.SendingToClient = true;
        try
        {
            return await this.WriteOutcomesAsync(command, writer, doneToken, trailingTokensFollow, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            session.SendingToClient = outer;
        }
    }

    /// <summary>The body of <see cref="StreamOutcomesAsync"/>.</summary>
    private async ValueTask<bool> WriteOutcomesAsync(SimulatedDbCommand command, TdsTokenWriter writer, byte doneToken, bool trailingTokensFollow, CancellationToken cancellationToken)
    {
        var scopes = new ResponseScopes { Resumed = this.resumedScopes };
        this.resumedScopes = 0;
        using var outcomes = RenderedOutcomes(simulation.CreateResultSetsForCommand(command, continueOnError: true), trailingTokensFollow, scopes).GetEnumerator();

        var hasOutcome = outcomes.MoveNext();
        // Whether the last token written closes with a DONE; when it doesn't,
        // the batch closes with one of its own.
        var closed = false;
        var unclosedError = false;

        // An error that escapes the outcome stream while it looks ahead — one
        // ending the batch, or an RPC's procedure — is raised once the outcome
        // just written has its DONE, which carries the more bit since the
        // error's tokens follow it, as real sends them.
        ExceptionDispatchInfo? escaped = null;
        bool Advance()
        {
            this.AssertOnEngineThread();
            try
            {
                return outcomes.MoveNext();
            }
            catch (Exception ex) when (ex is SimulatedSqlException or NotSupportedException)
            {
                escaped = ExceptionDispatchInfo.Capture(ex);
                return true;
            }
        }

        // Steps past the outcome just written, first writing any message that
        // closes it (Msg 8153, Msg 3621) ahead of its DONE, where real sends it.
        bool AdvancePastClosingMessages()
        {
            var more = Advance();
            while (more && escaped is null && outcomes.Current.Outcome is SimulatedInfoOutcome { FollowsRows: true } closing)
            {
                var message = closing.Message;
                writer.WriteErrorOrInfo(Tds.TokenInfo, message.Number, message.State, message.Class, message.Message, ServerName, message.Procedure, message.LineNumber);
                more = Advance();
            }
            return more;
        }

        var sentAny = false;
        for (; hasOutcome; sentAny = true)
        {
            // Client attention (SqlCommand.Cancel / CommandTimeout) observed at
            // an outcome boundary: stop producing, leaving the DONE_ATTN ack to
            // the caller. Disposing the enumerator here unwinds the engine's
            // batch (its finally runs; output-parameter writeback does not).
            if (this.connection!.ExecutionCancellationToken.IsCancellationRequested)
                return true;

            await this.SendWholePacketsAsync(writer, cancellationToken).ConfigureAwait(true);
            escaped?.Throw();
            var rendered = outcomes.Current;
            var outcome = rendered.Outcome;
            var effectiveDoneToken = rendered.InProc ? Tds.TokenDoneInProc : doneToken;
            if (outcome.OpensSessionHold)
                writer.MarkSessionHoldStart();

            // A streamed result set's marker, which its rows' writer reads.
            if (outcome is SimulatedRowsProduced)
            {
                hasOutcome = Advance();
                continue;
            }

            // Between two of a MARS request's statements: what the ones before
            // went out, the request stepping aside while it waits on the
            // client.
            if (outcome is SimulatedStatementBoundary)
            {
                if (this.FlushInfoMessages(writer))
                    closed = false;
                await this.SendWhatTheClientTakesAsync(writer, cancellationToken).ConfigureAwait(true);
                if (this.connection.ExecutionCancellationRequested)
                    return true;
                hasOutcome = Advance();
                continue;
            }

            // An informational message is an INFO token ahead of whatever the
            // next outcome writes, and carries no DONE of its own. A USE's
            // Msg 5701 follows the database ENVCHANGE and precedes the new
            // database's collation, as real sends them; a rename's sends no
            // collation.
            if (outcome is SimulatedInfoOutcome info)
            {
                if (info.Message.Number == 5701)
                {
                    // Every USE announces its database, the current one included.
                    _ = this.FlushInfoMessages(writer);
                    writer.WriteEnvChange(Tds.EnvDatabase, this.connection.Database, this.databaseAtMessageStart ?? this.connection.Database);
                    this.databaseAtMessageStart = this.connection.Database;
                    var message = info.Message;
                    writer.WriteErrorOrInfo(Tds.TokenInfo, message.Number, message.State, message.Class, message.Message, ServerName, message.Procedure, message.LineNumber);
                    if (!message.RenamedDatabase)
                    {
                        var collation = TdsCollationCodec.For(this.connection.CurrentDatabase.Collation);
                        writer.WriteEnvChangeSqlCollation(collation.Info, collation.SortId);
                    }
                    closed = false;
                }
                // A SET LANGUAGE's Msg 5703 follows the language ENVCHANGE.
                else if (info.Message.Number == 5703)
                {
                    _ = this.FlushInfoMessages(writer);
                    writer.WriteEnvChange(Tds.EnvLanguage, this.connection.Language.Name, this.announcedLanguage);
                    this.announcedLanguage = this.connection.Language.Name;
                    this.pendingInfoMessages.Enqueue(info.Message);
                }
                // One a system procedure sent inside the transaction it opened
                // follows that transaction's beginning and precedes its end.
                else if (info.TransactionEventMark >= 0)
                {
                    _ = this.FlushInfoMessages(writer);
                    this.WriteTransactionEnvChanges(writer, this.EventsBefore(info, 0));
                    this.pendingInfoMessages.Enqueue(info.Message);
                    _ = this.FlushInfoMessages(writer);
                    closed = false;
                }
                else
                {
                    this.pendingInfoMessages.Enqueue(info.Message);
                    if (info.Message.SendsNow)
                    {
                        this.WriteTransactionEnvChanges(writer);
                        _ = this.FlushInfoMessages(writer);
                        closed = false;
                        await writer.FlushNowAsync(cancellationToken).ConfigureAwait(true);
                    }
                }
                hasOutcome = Advance();
                continue;
            }

            this.WriteTransactionEnvChanges(writer, this.TransactionEventsAheadOf(outcome));
            _ = this.FlushInfoMessages(writer);

            // A return status sent ahead of the error that closes its scope,
            // or on its own (DROP LOGIN's pair), which leaves the batch to
            // close with a DONE of its own.
            if (outcome is SimulatedReturnStatus returned)
            {
                if (!rendered.InProc)
                {
                    writer.WriteReturnStatus(returned.Status);
                    closed = false;
                }
                hasOutcome = Advance();
                continue;
            }

            // A scope's exit closes it with RETURNSTATUS + DONEPROC, or a
            // DONEINPROC when nested — neither carrying a status when an error
            // abandoned the scope, the DONEPROC then carrying the error bit.
            if (outcome is SimulatedProcScopeBoundary exit)
            {
                var exitEvents = this.EventsBefore(exit, this.PendingTransactionEventCount);
                hasOutcome = Advance();
                var exitStatus = this.OutcomeDoneStatus(hasOutcome, trailingTokensFollow);
                if (exit.EndedByError)
                    exitStatus |= Tds.DoneError;
                this.WriteTransactionEnvChanges(writer, exitEvents);
                if ((exitStatus & Tds.DoneMore) == 0)
                    this.WriteSessionEnvChangesIfAny(writer);
                if (!rendered.InProc && !rendered.WithoutStatus && exit.ReturnStatus is int returnStatus)
                    writer.WriteReturnStatus(returnStatus);
                writer.WriteDoneToken(rendered.InProc ? Tds.TokenDoneInProc : Tds.TokenDoneProc, exitStatus, 0, StatementDoneKind.Execute);
                closed = true;
                unclosedError = false;
                continue;
            }

            if (outcome is SimulatedQueryResult query)
            {
                // A statement still producing its rows produces more as they
                // go out (see ResultStream), each window one advance of the
                // outcome stream.
                var streamed = query is SimulatedSqlResultSet { Stream: { Complete: false } open } ? open : null;
                if (streamed is { } stream)
                {
                    // A MARS request's packets wait in the writer for the
                    // client's window, which runs the statement's four packets
                    // ahead of the client itself (see SendWhatTheClientTakesAsync).
                    if (writer.MarsSession is not null)
                    {
                        stream.LeadPackets = 1;
                        stream.ConsumerPacketRoom = writer.RoomInPacket;
                    }
                    stream.FramesPackets = true;
                    stream.Pull = () =>
                    {
                        if (Advance() && escaped is null && outcomes.Current.Outcome is not SimulatedRowsProduced)
                            throw new InvalidOperationException("A streamed result set's statement sent an outcome before its rows ended.");
                    };
                    // A KILL ends a request waiting on its client by dropping
                    // the connection under it, as real does.
                    stream.AbandonByConsumer = this.connection.AbortTransport;
                }
                writer.MarkResultStart();
                // A DML statement's OUTPUT rows going out as it produces them
                // hold a MARS session from their first.
                if (query is SimulatedSqlResultSet { Stream.PendingWrite: not null })
                    writer.HoldSessionFromResultStart();
                writer.DatabaseCollation = this.connection!.CurrentDatabase.Collation;
                TdsTypeCodec.WriteColMetadata(writer, query.Schema, query.ColumnNames, query.ColumnNullability, query.ColumnReportsNumeric, query.HiddenColumnCount, query.ColumnWireFlags, this.connection.CurrentDatabase.Name, query.Browse, query.OrderColumns, query.ColumnAliasTypes, query.ColumnMasks, query.LegacyLobTables);
                long rows = 0;
                using (var cursor = query.CreateClientCursor())
                {
                    while (cursor.MoveNext())
                    {
                        TdsTypeCodec.WriteRow(writer, query.Schema, cursor, query.ColumnNullability);
                        rows++;
                        await this.FlushRowAsync(writer, cancellationToken).ConfigureAwait(true);
                        // A MARS request's statement suspended on its client
                        // steps aside for the session's other requests while
                        // the client's window is shut, as real's does.
                        if (streamed is { Complete: false } && writer.MarsSession is not null)
                            await this.SendWhatTheClientTakesAsync(writer, cancellationToken).ConfigureAwait(true);
                        // Mid-result-set attention: stop between rows (never
                        // mid-row — the flush above closed the last ROW token).
                        // The partial rows already sent are discarded client-side
                        // once it reads the DONE_ATTN the caller emits.
                        if (this.connection!.ExecutionCancellationToken.IsCancellationRequested)
                            return true;
                    }
                }

                var queryEvents = this.EventsBefore(query, this.PendingTransactionEventCount);
                hasOutcome = escaped is not null || AdvancePastClosingMessages();
                // An error that cut the rows short and ends more than its
                // statement, a deadlock's, closes them in place of a DONE,
                // which JDBC's driver reads as a result with no more rows and
                // the error as nobody's (captured 2027-01-01 from SQL Server
                // 2025). One that escaped for another reason follows their DONE.
                if (query is SimulatedSqlResultSet { EndedByError: true, ErrorCaught: false })
                    escaped?.Throw();
                // A statement whose own error cut its rows short sends that
                // error ahead of the result set's DONE, as real does.
                var cutShort = false;
                if (query is SimulatedSqlResultSet { EndedByError: true, ErrorCaught: false } && hasOutcome && escaped is null && outcomes.Current.Outcome is SimulatedErrorOutcome cutShortError)
                {
                    WriteErrors(writer, cutShortError.Exception);
                    queryEvents = this.EventsBefore(cutShortError, this.PendingTransactionEventCount);
                    hasOutcome = AdvancePastClosingMessages();
                    cutShort = true;
                    // One that ended the batch too closes, in an RPC, with the
                    // RPC's DONEPROC alone.
                    if (trailingTokensFollow && Simulation.EndsBatch(cutShortError.Exception))
                    {
                        this.WriteTransactionEnvChanges(writer, queryEvents);
                        this.rpcEndingError = cutShortError.Exception;
                        closed = false;
                        continue;
                    }
                }
                var queryStatus = this.OutcomeDoneStatus(hasOutcome, trailingTokensFollow);
                // A statement its own error cut short reports no count at all,
                // not even for the rows it sent first — DONE_ERROR with a zero
                // count (captured from SQL Server 2025, 2026-09-26) — so
                // SqlClient raises no StatementCompleted for it.
                if (cutShort)
                {
                    queryStatus |= Tds.DoneError;
                    rows = 0;
                }
                // Real reports a result set's row count under DONE_COUNT and
                // drops the flag (keeping the count itself) under NOCOUNT.
                else
                {
                    // A caught error's statement counts nothing either, but
                    // still reports that count (probed 2026-09-26).
                    if (query is SimulatedSqlResultSet { ErrorCaught: true })
                        rows = 0;
                    else if (query is SimulatedSqlResultSet { ReportedRowCount: >= 0 and var reported })
                        rows = reported;
                    if (query.CountSuppressed != true)
                        queryStatus |= Tds.DoneCount;
                }
                this.WriteTransactionEnvChanges(writer, queryEvents);
                if ((queryStatus & Tds.DoneMore) == 0)
                    this.WriteSessionEnvChangesIfAny(writer);
                // CurCmd tells the client whether that count is rows returned
                // or rows affected. A DML statement's OUTPUT clause makes the
                // statement tabular without making its count a SELECT's.
                writer.WriteDoneToken(effectiveDoneToken, queryStatus, rows, DoneKindOf(query));
                // A DML statement's OUTPUT rows hold a MARS session while
                // they go out.
                if (!query.CountsRowsReturned)
                    writer.HoldSession();
                closed = true;
                unclosedError = false;
            }
            else if (outcome is SimulatedErrorOutcome { RaisedWhileCompiling: true } compiling)
            {
                // A compile's non-aborting error has no DONE of its own; the
                // next DONE carries its error bit.
                WriteErrors(writer, compiling.Exception);
                writer.CarryErrorToNextDone();
                closed = false;
                hasOutcome = Advance();
            }
            else if (outcome is SimulatedErrorOutcome errorOutcome)
            {
                // Statement-terminating error the engine chose to continue past
                // (continueOnError): its error token(s), then the statement's
                // DONE carrying DONE_ERROR — or none, when the procedure scope
                // it ended closes with a DONEPROC carrying the bit, and the
                // batch's closing DONE when it ended the batch.
                TakeBackDoneAheadOfKill(writer, errorOutcome.Exception);
                WriteErrors(writer, errorOutcome.Exception);
                // The rollback the error caused goes out ahead of the Msg 3621
                // closing its statement (probed 2026-10-07 against SQL Server
                // 2025).
                this.WriteTransactionEnvChanges(writer, this.EventsBefore(errorOutcome, this.PendingTransactionEventCount));
                hasOutcome = AdvancePastClosingMessages();
                if (errorOutcome.DoneKind == StatementDoneKind.ClosedByScope)
                {
                    closed = false;
                    unclosedError = true;
                    continue;
                }
                // An error that ended the batch closes it with the batch's own
                // DONE, whatever scope it was raised in — or, in an RPC, with
                // the RPC's DONEPROC.
                var errorKind = errorOutcome.DoneKind == StatementDoneKind.NoDone ? StatementDoneKind.Batch : errorOutcome.DoneKind;
                if (trailingTokensFollow && (errorKind == StatementDoneKind.Batch || Simulation.EndsBatch(errorOutcome.Exception)))
                {
                    this.rpcEndingError = errorOutcome.Exception;
                    this.rpcEndedAtOnce = !sentAny;
                    closed = false;
                    continue;
                }
                var status = (ushort)(this.OutcomeDoneStatus(hasOutcome, trailingTokensFollow) | ErrorDoneStatus(errorOutcome.Exception));
                if ((status & Tds.DoneMore) == 0)
                    this.WriteSessionEnvChangesIfAny(writer);
                writer.WriteDoneToken(errorKind == StatementDoneKind.Batch ? doneToken : effectiveDoneToken, status, 0, errorKind);
                closed = true;
                unclosedError = false;
            }
            else
            {
                var affected = outcome.RecordsAffected;
                // SET NOCOUNT ON suppresses the rows-affected count: the DONE
                // omits DONE_COUNT so an ODBC/pyodbc driver skips this DML result
                // and advances to a trailing SELECT SCOPE_IDENTITY() (the
                // mssql-django identity pattern — without this it stalls on the
                // INSERT's rowcount). Read off the outcome rather than the live
                // session flag: the statement after this one runs on the
                // MoveNext below, and its own SET NOCOUNT would otherwise decide
                // this statement's DONE.
                var suppressCount = outcome.CountSuppressed == true;
                var statementEvents = this.EventsBefore(outcome, this.PendingTransactionEventCount);
                hasOutcome = AdvancePastClosingMessages();
                var status = this.OutcomeDoneStatus(hasOutcome, trailingTokensFollow);
                if (affected >= 0 && !suppressCount)
                    status |= Tds.DoneCount;

                this.WriteTransactionEnvChanges(writer, statementEvents);
                if ((status & Tds.DoneMore) == 0)
                    this.WriteSessionEnvChangesIfAny(writer);
                // Real keeps the row count in the token and only clears the
                // flag, so a suppressed count still goes out as the number.
                writer.WriteDoneToken(effectiveDoneToken, status, Math.Max(affected, 0), DoneKindOf(outcome));
                if (outcome.ClosesSessionHold)
                    writer.HoldSessionFromMark();
                closed = true;
                unclosedError = false;
            }
        }

        // A response whose last statement sent no DONE of its own — a batch
        // ending in a DECLARE, an empty one, one an error ended — or that ends
        // in messages (INFO may never follow the final DONE) closes with the
        // batch's own DONE, which carries the error bit of an error left
        // without one (probed 2026-09-28 against SQL Server 2025). A mid-batch
        // USE's ENVCHANGE must likewise precede the final DONE.
        var flushedTrailing = this.FlushInfoMessages(writer);
        // A bulk form suspended the batch: the response resuming it starts
        // inside the scopes this one ended in.
        var suspendedInScope = false;
        if (this.connection!.ParkedBulkText is { } parked)
        {
            parked.OpenScopes = scopes.Entered + scopes.Resumed;
            suspendedInScope = parked.OpenScopes > 0;
        }
        if (!trailingTokensFollow && (flushedTrailing || !closed))
        {
            this.WriteSessionEnvChangesIfAny(writer);
            writer.WriteDoneToken(doneToken, unclosedError ? Tds.DoneError : Tds.DoneFinal, 0, StatementDoneKind.Batch);
        }
        // A statement's DONE went out expecting the next statement to send
        // something, which it didn't: that DONE ends the response — a
        // DONEINPROC as the DONE, or the DONEPROC of a scope's exit, real ends
        // a response a bulk form suspended inside a call with.
        else if (!trailingTokensFollow)
        {
            if (suspendedInScope)
                writer.EndFinalDoneInScope();
            _ = writer.TryCloseFinalDone(this.WriteSessionEnvChangesIfAny);
        }

        return false;
    }

    /// <summary>
    /// Between two statements of a MARS request, or between two rows of a
    /// <c>SELECT</c> it is sending as its client reads them: the packets it
    /// filled go out — all but its last DONE, whose more bit the next
    /// statement settles. When the client's window can't take them yet, the
    /// request steps out of the execution gate until it has, so the session's
    /// other requests run meanwhile — a suspended statement holding what its
    /// position holds — and only then runs on: real runs a batch's statement
    /// once its client has read all but about 32 KB of what the batch sent
    /// before it, and suspends a <c>SELECT</c> about 40 KB ahead of its client
    /// (probed 2026-10-05 and 2026-10-06 against SQL Server 2025).
    /// </summary>
    private async ValueTask SendWhatTheClientTakesAsync(TdsTokenWriter writer, CancellationToken cancellationToken)
    {
        if (writer is not { MarsSession: { } session, Request: { } request })
            return;
        var packets = writer.CompletePacketsPending();
        if (packets == 0)
            return;
        if (packets <= session.SendWindowRemaining())
        {
            await writer.FlushCompletePacketsAsync(cancellationToken).ConfigureAwait(true);
            return;
        }
        var connection = this.connection!;
        var database = this.databaseAtMessageStart;
        connection.Session.SendingToClient = false;
        connection.SuspendRequest(request);
        _ = this.engineExecutionGate.Release();
        try
        {
            await writer.FlushCompletePacketsAsync(cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            // The batch's own unwinding, an error's included, runs on its
            // state under the gate.
            await this.engineExecutionGate.WaitAsync(CancellationToken.None).ConfigureAwait(true);
            connection.ResumeRequest(request);
            connection.Session.SendingToClient = true;
            this.databaseAtMessageStart = database;
        }
    }

    /// <summary>
    /// Sends the packets a row completed, the request reported waiting on its
    /// client (<see cref="SessionToken.SendingToClient"/>) only while the
    /// socket can't take them.
    /// </summary>
    private ValueTask FlushRowAsync(TdsTokenWriter writer, CancellationToken cancellationToken) =>
        this.AwaitSendAsync(writer.FlushAsync(final: false, cancellationToken));

    /// <summary>
    /// Sends the packets a batch's statements have filled with their DONEs, as
    /// real does while the batch runs on: a client reading synchronously wakes
    /// on each and sees its own cancel, which <c>System.Data.SqlClient</c>
    /// otherwise holds back until the read returns, and a loop's DONEs don't
    /// pile up (probed 2026-12-29 against SQL Server 2025). A MARS request
    /// sends its own between statements (<see cref="SendWhatTheClientTakesAsync"/>).
    /// </summary>
    private ValueTask SendWholePacketsAsync(TdsTokenWriter writer, CancellationToken cancellationToken) =>
        writer.DeferFlush || writer.CompletePacketsPending() == 0 ? ValueTask.CompletedTask : this.AwaitSendAsync(writer.FlushCompletePacketsAsync(cancellationToken));

    // Waits for a send, the request reported waiting on its client only while
    // the socket can't take it.
    private async ValueTask AwaitSendAsync(ValueTask flush)
    {
        if (flush.IsCompleted)
        {
            await flush.ConfigureAwait(true);
            return;
        }
        var session = this.connection!.Session;
        session.SendingToClient = false;
        try
        {
            await flush.ConfigureAwait(true);
        }
        finally
        {
            session.SendingToClient = true;
        }
    }

    /// <summary>
    /// The kind an outcome's DONE names: what its statement stamped, else a
    /// result set's SELECT.
    /// </summary>
    private static ushort DoneKindOf(SimulatedStatementOutcome outcome) =>
        outcome.DoneKind != StatementDoneKind.NoDone ? outcome.DoneKind
            : outcome.CountsRowsReturned ? StatementDoneKind.Select
            : (ushort)0;

    /// <summary>
    /// DONE status for a completed outcome: more tokens follow when another
    /// outcome exists, the response is an RPC (RETURNSTATUS / DONEPROC still
    /// come), or queued info messages remain to be written — the trailing-
    /// PRINT case, whose INFO must precede the batch's final DONE.
    /// </summary>
    private ushort OutcomeDoneStatus(bool hasOutcome, bool trailingTokensFollow) =>
        hasOutcome || trailingTokensFollow || this.pendingInfoMessages.Count > 0 ? Tds.DoneMore : Tds.DoneFinal;

    /// <summary>
    /// Forgets the bulk load a request announced, if any: one its client gives
    /// up before it sends the rows ends the transaction under
    /// <c>XACT_ABORT</c>, as a statement interrupted does (probed 2026-12-27
    /// against SQL Server 2025).
    /// </summary>
    private void AbandonBulkLoad(BulkLoadWait bulk)
    {
        if (bulk.Announced is not null && this.connection is { XactAbort: true, CurrentTransaction: { } abandoned })
            abandoned.EndRollback();
        bulk.Announced = null;
    }

    /// <summary>
    /// Acknowledges an attention as real does (captured 2026-09-30 against
    /// SQL Server 2025 through a cleartext tee). When it interrupted the
    /// batch, the batch's response ends first: the transaction ENVCHANGEs its
    /// unwinding recorded, Msg 3621 when it ended a write (see
    /// <see cref="SimulatedDbConnection.AttentionEndedWrite"/>), and a DONE
    /// carrying <c>DONE_ERROR</c>, which takes the place — and the statement
    /// kind — of a completed statement's DONE nothing has followed yet. The
    /// <c>DONE_ATTN</c> the client waits for before reusing the connection
    /// follows as a message of its own, and is the whole acknowledgment of an
    /// attention that found nothing running.
    /// </summary>
    private async ValueTask WriteAttentionAcknowledgmentAsync(TdsTokenWriter writer, bool interrupted, CancellationToken cancellationToken)
    {
        var connection = this.connection!;
        var curCmd = StatementDoneKind.Batch;
        if (interrupted && writer.TryTakeTrailingDone(out var pending))
            curCmd = pending;
        this.WriteTransactionEnvChanges(writer);
        if (interrupted)
        {
            if (connection.AttentionEndedWrite)
            {
                connection.AttentionEndedWrite = false;
                var message = SimulatedSqlException.AttentionStatementTerminatedMessage(connection);
                writer.WriteErrorOrInfo(Tds.TokenInfo, message.Number, message.State, message.Class, message.Message, ServerName, message.Procedure, message.LineNumber);
            }
            writer.WriteDoneToken(Tds.TokenDone, Tds.DoneError, 0, curCmd);
            await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
        }
        writer.WriteDoneToken(Tds.TokenDone, Tds.DoneAttention, 0, StatementDoneKind.Batch);
    }

    /// <summary>The client address the error log names for a refused login over this socket.</summary>
    private static string ClientForErrorLog(Socket socket) =>
        Ipv4Form(socket.RemoteEndPoint)?.Address.ToString() ?? Simulation.LocalMachineClient;

    /// <summary>
    /// An endpoint as <c>sys.dm_exec_connections</c> prints it: a dual-mode
    /// socket's IPv4-mapped address in its IPv4 form.
    /// </summary>
    private static IPEndPoint? Ipv4Form(EndPoint? endPoint) =>
        endPoint is IPEndPoint { Address.IsIPv4MappedToIPv6: true } mapped
            ? new IPEndPoint(mapped.Address.MapToIPv4(), mapped.Port)
            : endPoint as IPEndPoint;

    /// <summary>
    /// Resets the session for a pooled connection's reuse, which is a login
    /// again as far as logon triggers go: they fire with <c>IsPooled</c> 1
    /// (probed 2026-09-28 against SQL Server 2025). A refusal kills the
    /// session — Msg 17892 then Msg 596 fail the request that carried the
    /// reset, and the connection closes — and returns false; so does an
    /// impersonation, a <c>SETUSER</c> or an application role the session still
    /// stands under, with Msg 596 alone and Msg 18059 in the error log. A
    /// transaction the reset rolls back is announced ahead of either (probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    private bool TryResetConnection(TdsTokenWriter writer)
    {
        var resetting = this.connection!;
        if (resetting.CurrentTransaction is { } transaction)
            writer.WriteEnvChangeTransaction(Tds.EnvRollbackTransaction, (ulong)transaction.TransactionId);
        if (resetting.Security.IsImpersonating)
        {
            simulation.ErrorLog.WriteError(DateTime.UtcNow, ErrorLog.SessionProcess(resetting.Spid), 18059, 20, 1, "The connection has been dropped because the principal that opened it subsequently assumed a new security context, and then tried to reset the connection under its impersonated security context. This scenario is not supported. See \"Impersonation Overview\" in Books Online.");
            WriteErrors(writer, SimulatedSqlException.SessionInKillState());
            writer.WriteDone(Tds.DoneError | Tds.DoneServerError, 0);
            resetting.Close();
            return false;
        }
        try
        {
            this.ResetConnection();
            this.sessionStates?.Settle(this.connection!);
            simulation.FireLogonTriggers(this.connection!, isPooled: true);
            this.connection!.TransactionEvents = [];
            return true;
        }
        catch (SimulatedSqlException ex)
        {
            // DONE_SRVERROR marks the request as killed, which SqlClient
            // reports as its own severe error after these two.
            WriteErrors(writer, ex);
            WriteErrors(writer, SimulatedSqlException.SessionInKillState());
            writer.WriteDone(Tds.DoneError | Tds.DoneServerError, 0);
            this.connection!.Close();
            return false;
        }
    }

    /// <summary>
    /// Whether <paramref name="message"/> asks for a pooled connection's reset.
    /// The skip-transaction form asks to keep the transaction as it is —
    /// SqlClient sends it on a connection enlisted in an ambient transaction —
    /// so it resets only a session with no transaction open; with one, the
    /// session carries on unreset rather than losing the transaction.
    /// </summary>
    private bool ResetRequested(TdsMessage message) =>
        (message.FirstStatus & Tds.StatusResetConnection) != 0
        || ((message.FirstStatus & Tds.StatusResetConnectionSkipTran) != 0 && this.connection!.CurrentTransaction is null);

    private void ResetConnection()
    {
        var spid = this.connection!.Spid;
        simulation.BeginSessionReset(spid);
        try
        {
            this.ReplaceConnectionForReset();
        }
        finally
        {
            simulation.EndSessionReset(spid);
        }
    }

    private void ReplaceConnectionForReset()
    {
        var previous = this.connection!;
        // The login's own, whatever USE left the session in (probed 2026-12-26
        // against SQL Server 2025).
        var database = this.loginDatabase ?? previous.Database;
        var clientHostName = previous.ClientHostName;
        var clientApplicationName = previous.ClientApplicationName;
        var loginName = previous.Security.OriginalLoginName;
        // Closing the session forgets its requests, the one bringing the reset
        // among them.
        var resetting = previous.ExecutingRequest;
        previous.ReplacedByReset = true;
        previous.Dispose();

        var fresh = new SimulatedDbConnection(simulation, previous.Spid);
        fresh.OpenSession();
        // The SPID, the physical connection and the client identity LOGIN7
        // reported outlive the reset.
        fresh.Transport = previous.Transport;
        fresh.ClientHostName = clientHostName;
        fresh.ClientApplicationName = clientApplicationName;
        fresh.OriginalDatabaseName = previous.OriginalDatabaseName;
        // The isolation level is the one setting a reset leaves as it was
        // (probed 2026-12-27 against SQL Server 2025).
        fresh.SessionIsolationLevel = previous.SessionIsolationLevel;
        previous.HandCommandsTo(fresh);
        this.connection = fresh;
        // An attention for the request that brings the reset reaches the
        // session it runs in, whichever it arrived ahead of.
        if (this.watcher is { } read)
        {
            this.watched!.MoveTo(fresh);
            if (read.IsCompleted && EndsRequest(read))
                this.watched.Cancel();
        }
        this.pendingInfoMessages.Clear();
        if (!string.Equals(fresh.Database, database, StringComparison.Ordinal))
            fresh.ChangeDatabase(database);

        // Re-stamp the session principal from the original login so a reset
        // connection keeps its mapped-user identity (the reset preserves the
        // login, only the session state is cleared).
        if (previous.Security.Base is { AdministersServer: true } administrator)
            fresh.Security = new(new SecurityPrincipalFrame(Database.DboPrincipalId, "dbo", administrator.LoginName, administersServer: true), loginName, previous.Security.Password);
        else if (Simulation.TryMapLoginToDatabaseUser(simulation, fresh.CurrentDatabase, loginName, out var principal))
            fresh.Security = simulation.BuildAuthenticatedSecurityContext(principal, loginName, previous.Security.Password);
        // A reset starts the session again as its login did.
        fresh.StartLoginSession(loginName, previous.ClientLanguage);

        fresh.FramesEveryStatement = true;
        fresh.ScopesTransactionsToBatch = this.multiplexer is not null;
        if (this.multiplexer is not null)
        {
            fresh.PublishedSettings = SessionSettings.Capture(fresh);
            if (resetting is not null)
                fresh.AdoptRequest(resetting);
        }
        fresh.AbortTransport = this.CloseGracefully;
    }

    /// <summary>
    /// The server-name field carried by every ERROR / INFO token — the
    /// server's own name (<c>@@SERVERNAME</c> / <c>SERVERPROPERTY('ServerName')</c>),
    /// which a real SQL Server writes into these tokens and which token-rendering
    /// clients (sqlcmd) display. Distinct from <see cref="SimulatedError.Server"/>
    /// (the connection data source that SqlClient surfaces on
    /// <c>SqlException.Server</c>); SqlClient ignores this token field.
    /// </summary>
    internal const string ServerName = "SIMULATED";

    /// <summary>Writes all queued info messages as INFO tokens; true when any were written.</summary>
    private bool FlushInfoMessages(TdsTokenWriter writer)
    {
        var any = false;
        while (this.pendingInfoMessages.TryDequeue(out var error))
        {
            writer.WriteErrorOrInfo(Tds.TokenInfo, error.Number, error.State, error.Class, error.Message, ServerName, error.Procedure, error.LineNumber);
            any = true;
        }

        return any;
    }

    /// <summary>
    /// A statement ending the session with nothing ahead of its Msg 596 takes
    /// the DONE before it down unsent: real holds a statement's DONE until the
    /// next token says whether more follows (probed 2026-10-06 against SQL
    /// Server 2025, where a <c>RAISERROR</c>'s own messages ahead of its 596
    /// send it).
    /// </summary>
    private static void TakeBackDoneAheadOfKill(TdsTokenWriter writer, SimulatedSqlException exception)
    {
        if (exception is { EndsSession: true, Number: 596 })
            _ = writer.TryTakeTrailingDone(out _);
    }

    private static void WriteErrors(TdsTokenWriter writer, SimulatedSqlException exception)
    {
        foreach (var error in exception.Errors)
        {
            if ((exception.EndsSession || exception.RaisedByClient) && error.Number == 0)
                continue;
            var sessionKilled = exception.EndsSession && error.Number == 596;
            // An informational entry riding with the errors (Msg 2724 after a
            // parameter's Msg 2715) goes out as the INFO token real sends.
            writer.WriteErrorOrInfo(error.Class <= 10 ? Tds.TokenInfo : Tds.TokenError, error.Number, error.State, error.Class, error.Message, ServerName, sessionKilled ? "" : error.Procedure, sessionKilled ? 0 : error.LineNumber);
        }
    }

    /// <summary>The DONE status bits an error's closing DONE carries.</summary>
    private static ushort ErrorDoneStatus(SimulatedSqlException exception) =>
        exception.EndsSession ? (ushort)(Tds.DoneError | Tds.DoneServerError) : Tds.DoneError;

    /// <summary>Skips the ALL_HEADERS section and decodes the UCS-2 batch text.</summary>
    private static string ExtractBatchText(byte[] payload) =>
        Encoding.Unicode.GetString(payload.AsSpan(SkipAllHeaders(payload)));

    /// <summary>
    /// Returns the offset just past the ALL_HEADERS section, whose leading
    /// little-endian length includes itself.
    /// </summary>
    internal static int SkipAllHeaders(byte[] payload)
    {
        if (payload.Length >= 4)
        {
            var headersLength = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(payload);
            if (headersLength >= 4 && headersLength <= payload.Length)
                return headersLength;
        }

        return 0;
    }

    /// <summary>
    /// The <c>OutstandingRequestCount</c> of a request's transaction-descriptor
    /// header (ALL_HEADERS type 2): how many requests the client has
    /// outstanding on the connection, this one included, a reader counting
    /// until it has read past its response's end. 1 when the header is absent.
    /// </summary>
    internal static int ReadOutstandingRequestCount(byte[] payload)
    {
        var end = SkipAllHeaders(payload);
        var offset = 4;
        while (offset + 6 <= end)
        {
            var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(offset));
            if (length < 6 || offset + length > end)
                break;
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(offset + 4)) == 2 && length >= 18)
                return System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(offset + 14));
            offset += length;
        }
        return 1;
    }

    /// <summary>
    /// The client's activity a request's trace header (ALL_HEADERS type 3)
    /// names, which SqlClient sends while something listens to its traces; null
    /// without one.
    /// </summary>
    private static (Guid Id, uint Sequence)? ReadTraceActivity(byte[] payload)
    {
        var end = SkipAllHeaders(payload);
        var offset = 4;
        while (offset + 6 <= end)
        {
            var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(offset));
            if (length < 6 || offset + length > end)
                break;
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(offset + 4)) == 3 && length >= 26)
                return (new Guid(payload.AsSpan(offset + 6, 16)), System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(offset + 22)));
            offset += length;
        }
        return null;
    }

    /// <summary>
    /// Takes the connection and activity ids a client's PRELOGIN names it by,
    /// 36 bytes with the activity's sequence, which real's events leave at 0
    /// (captured 2026-12-28 against SQL Server 2025).
    /// </summary>
    private static void ParsePreloginTraceId(ReadOnlySpan<byte> payload, ConnectionTransport transport)
    {
        for (var i = 0; (i + 5) <= payload.Length && payload[i] != Tds.PreloginTerminator; i += 5)
        {
            var offset = (payload[i + 1] << 8) | payload[i + 2];
            if (payload[i] != Tds.PreloginTraceId || ((payload[i + 3] << 8) | payload[i + 4]) < 36 || offset + 36 > payload.Length)
                continue;
            transport.ClientConnectionId = new Guid(payload.Slice(offset, 16));
            transport.ClientActivity = (new Guid(payload.Slice(offset + 16, 16)), 0);
            return;
        }
    }

    /// <summary>The encryption a client's PRELOGIN asks for, null where it says nothing of it.</summary>
    private static byte? ParsePreloginEncryption(ReadOnlySpan<byte> payload)
    {
        for (var i = 0; (i + 5) <= payload.Length && payload[i] != Tds.PreloginTerminator; i += 5)
        {
            if (payload[i] != Tds.PreloginEncryption)
                continue;

            var offset = (payload[i + 1] << 8) | payload[i + 2];
            if (offset < payload.Length)
                return payload[offset];
        }

        return null;
    }

    private static bool ParsePreloginHasOption(ReadOnlySpan<byte> payload, byte option)
    {
        for (var i = 0; (i + 5) <= payload.Length && payload[i] != Tds.PreloginTerminator; i += 5)
        {
            if (payload[i] == option)
                return true;
        }

        return false;
    }

    private static bool ParsePreloginMars(ReadOnlySpan<byte> payload)
    {
        for (var i = 0; (i + 5) <= payload.Length && payload[i] != Tds.PreloginTerminator; i += 5)
        {
            if (payload[i] != Tds.PreloginMars)
                continue;

            var offset = (payload[i + 1] << 8) | payload[i + 2];
            if (offset < payload.Length)
                return payload[offset] == 1;
        }

        return false;
    }

    private static byte[] BuildPreloginResponse(bool includeFedAuth, bool marsRequested, byte? encryption)
    {
        // Options: VERSION(6) ENCRYPTION(1) INSTOPT(1) THREADID(0) MARS(1)
        // [FEDAUTHREQUIRED(1)], each with a 5-byte descriptor, then the
        // terminator, then the data region the offsets point into. ENCRYPTION
        // answers a client that named it.
        var data = new List<(byte Token, byte[] Value)>
        {
            // VERSION = major, minor, build (big-endian u16), subbuild (u16,
            // zero like real's prelogin); values derive from ReferenceBuild.
            (Tds.PreloginVersion,
                [
                    checked((byte)ReferenceBuild.Version.Major),
                    checked((byte)ReferenceBuild.Version.Minor),
                    (byte)(ReferenceBuild.Version.Build >> 8),
                    (byte)(ReferenceBuild.Version.Build & 0xFF),
                    0,
                    0,
                ]),
            (Tds.PreloginEncryption, [encryption ?? 0]),
            (Tds.PreloginInstance, [0]),
            (Tds.PreloginThreadId, []),
            (Tds.PreloginMars, [marsRequested ? (byte)1 : (byte)0]),
        };
        if (includeFedAuth)
            data.Add((Tds.PreloginFedAuthRequired, [0]));
        if (encryption is null)
            _ = data.RemoveAll(static option => option.Token == Tds.PreloginEncryption);

        var dataStart = (data.Count * 5) + 1;
        var totalData = 0;
        foreach (var (_, value) in data)
            totalData += value.Length;

        var response = new byte[dataStart + totalData];
        var descriptor = 0;
        var cursor = dataStart;
        foreach (var (token, value) in data)
        {
            response[descriptor] = token;
            response[descriptor + 1] = (byte)(cursor >> 8);
            response[descriptor + 2] = (byte)cursor;
            response[descriptor + 3] = (byte)(value.Length >> 8);
            response[descriptor + 4] = (byte)value.Length;
            value.CopyTo(response, cursor);
            cursor += value.Length;
            descriptor += 5;
        }

        response[descriptor] = Tds.PreloginTerminator;
        return response;
    }
}
