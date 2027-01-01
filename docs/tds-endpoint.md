# TDS network endpoint

`Simulation.ListenLocalAsync(int port = 1433, CancellationToken cancellationToken = default)` opens a loopback TCP endpoint speaking TDS 7.4, so unmodified SQL Server clients (SqlClient, JDBC, sqlcmd, SSMS) reach the simulator with only a connection-string change.
Returns `Task<SimulatedNetworkListener>`; `port: 0` binds an OS-assigned ephemeral port (read `Port`), the right shape for parallel tests.
Port-in-use surfaces as the raw `SocketException`.
The listener binds IPv4 loopback plus best-effort IPv6 loopback on the same port.
Both listen methods also take a **`SimulatedNetworkListenerOptions`** overload (`Port`, default 1433 matching the int overloads; `BindAddress`; `ServerCertificate`, default null = the process-wide default certificate): a supplied certificate must carry a private key (`ArgumentException` otherwise) and **stays owned by the caller — the listener never disposes it**.
`BindAddress` narrows `ListenNetworkAsync` from all interfaces to exactly one address — its family decides the socket family and **no best-effort other-family sibling is bound** — while `ListenLocalAsync` rejects a non-null value with `ArgumentException` (honoring it would put the loopback method's accept-anyone-until-`CREATE LOGIN` credential model on a network interface).
**`ListenNetworkAsync`** is the all-interfaces sibling (`IPAddress.Any` + best-effort `IPv6Any`, same core): it throws `InvalidOperationException` at call time when no logins are registered — the loopback listener's accept-anyone-until-`CREATE LOGIN` model must never face a network — and its XML docs carry the honest caveat that authentication is the *only* enforcement (no authorization model; every login has unrestricted access; the self-signed cert doesn't authenticate the server).
Oracle: `NetworkListenerTests`.
A listener isn't a catalog endpoint: `sys.endpoints` lists the five system endpoints a real instance ships whatever the simulator listens on, and a TDS session is told apart from an in-process one only by `sysprocesses`' `net_library` (`TCP/IP`) and `net_address` — see [`catalog-views.md`](catalog-views.md).

Connection-string requirements: `TrustServerCertificate=true` where everything is encrypted (the endpoint presents an in-memory self-signed cert, unless the options overload supplied one — a CA-trusted supplied certificate makes the flag unnecessary) and credentials per the enforcement rule below (any credentials when no logins exist).
A loopback listener is reached as `127.0.0.1` or `::1`; Microsoft's ODBC driver on Linux, and so `sqlcmd` and pyodbc, connects `localhost` to the address of the machine's host name instead and times out (traced 2026-12-28 with driver 18), where SqlClient takes either.

**The default certificate is created once per process and shared by every listener that does not supply one** (`TdsServerCertificate.Shared`, a lazily-materialized RSA-2048 self-signed cert).
Generating it costs far more than standing up the listener around it, so a host creating many listeners — a test suite with one per case — would otherwise pay for a key pair per listener; sharing also matches a real server, which presents one identity rather than a fresh one per endpoint.
It is never disposed (a listener disposing it would break every other listener), which is why `SimulatedNetworkListener` tracks no certificate ownership: the private-key certificate it holds is always either the caller's or the process-wide default, and only the per-listener public-part copy exposed as `ServerCertificate` is disposed with the listener.
The default and `Mandatory` encrypt everything.
`Encrypt=False` (`Optional`) encrypts the login alone, as real does unless it forces encryption: the listener answers `ENCRYPT_OFF`, the first packet of the LOGIN7 message goes inside TLS, and every packet after it, the rest of a longer login included, is in the clear (probed 2026-12-27 against SQL Server 2025, where a login sent wholly inside TLS fails once it needs a second packet, as here).
Such a client checks no certificate, so it needs no `TrustServerCertificate`, and `sys.dm_exec_connections.encrypt_option` is `FALSE` for it.
Oracles: `LoginOnlyEncryptionTests`, `LoginOnlyEncryptionRawTests`.
A client that says it can't encrypt (`ENCRYPT_NOT_SUP`, which tedious sends for `encrypt: false`, Knex's default), or says nothing of it, is answered in kind and sends its login, password and all, in the clear, as on real (probed 2027-01-01).
A PRELOGIN's answer holds the options the client sent and no other, and a malformed one closes the connection (`Prelogin`, probed 2027-01-01): Elixir's driver takes an unasked-for INSTOPT for the encryption granted, and couldn't connect while every option was sent.

**`Encrypt=Strict` (TDS 8.0) ships**: the client opens with a bare TLS ClientHello negotiating ALPN `tds/8.0`, and every TDS packet — prelogin included — flows inside the TLS channel; the session routes on the first wire byte (TLS handshake record `0x16` vs cleartext PRELOGIN `0x12`).
SqlClient **ignores `TrustServerCertificate` in strict mode** and always validates the certificate (chain + hostname), so a strict client must pin instead: export `SimulatedNetworkListener.ServerCertificate` (the presented certificate, public part only) to a file and reference it with the connection string's `ServerCertificate` keyword (empirically confirmed against SqlClient 7.0.2 — `TrustServerCertificate=True` alone fails strict with `UntrustedRoot` + hostname mismatch).
Because the default certificate is process-wide, one pin file serves every listener (the shape `StrictEncryptionTests` uses: the shared certificate's public part written once to a fixed-name file in the OS temp directory).
The strict TLS handshake is not version-pinned (TLS 1.3 negotiates; raw records make NewSessionTicket harmless), and LOGINACK echoes TDS version `0x08000000` when LOGIN7 requested it.
MARS and `SqlBulkCopy` ride the strict channel unchanged.
Oracle: `StrictEncryptionTests`.

## Credential enforcement

The knob is T-SQL, not API: `CREATE LOGIN name WITH PASSWORD = '…'` (run through any in-process connection — those never authenticate) populates the server-scope registry `Simulation.Logins`, and the endpoint enforces it; `ALTER LOGIN sa WITH PASSWORD` sets `sa` up the same way.
While neither has run — the zero-configuration default — any LOGIN7 credentials are accepted.
Once one has, the LOGIN7 username must resolve in the registry (keyed case-insensitively, `BuiltInToken.Comparer` like the sibling server-scope dicts) and the password must verify against the stored hash (`PasswordHash.Verify`).
The registry stores the legacy `0x0200` single-pass-SHA-512 format rather than PWDENCRYPT's `0x0300` PBKDF2 — the hashes never leave the simulation's memory, so 100k PBKDF2 iterations would be pure per-connection-open cost; verification dispatches on the version tag so either form verifies.
Failure — wrong password, unknown login, empty password, a login holding no `CONNECT SQL` alike — writes ERROR **Msg 18456 severity 14 state 1**, message `Login failed for user '<name>'.`, then DONE with `DONE_ERROR` and closes the connection; a disabled login given its right password gets **Msg 18470** in the same shape instead.
Shape probe-confirmed against SQL Server 2025: the real server masks the detailed state, so the 18456 causes are client-indistinguishable.
`Simulation.RefuseLogin` is the check, shared with the in-process front door — see [`permissions.md`](permissions.md#the-login-gate).

The LOGIN7 password field de-obfuscates per MS-TDS (each byte XOR 0xA5 then nibble-swap, inverting the client's swap-then-XOR) and its length pair is **char-counted like every other LOGIN7 field** — oracle-confirmed with a surrogate-pair password, where a byte-counted read would overrun.
`ALTER LOGIN … WITH PASSWORD` / `DROP LOGIN` update the registry live (entries are immutable and replaced wholesale, so a concurrent login sees a consistent hash); dropping the last login reverts the endpoint to accept-anything.
Login DDL details in [`permissions.md`](permissions.md).

Once the credentials and the database have settled, the server's **logon triggers** run (`TdsSession.TryFireLogonTriggers`), and again at every pooled connection's reset (`TryResetConnection`).
A refusal at login is the database and language notices then **Msg 17892** with no `LOGINACK`; at a reset it is Msg 17892 and **Msg 596** with `DONE_SRVERROR`, and the session closes — both shapes, and what the trigger body sees, are in [`triggers.md`](triggers.md#logon-triggers).

### Session recovery

A client that asks for the feature in its LOGIN7 (`FEATUREEXT_SRECOVERY`, as SqlClient does unless `ConnectRetryCount` is 0) is told the session's states: all of them in the `FEATUREEXTACK`, and those a request changed in a `SESSIONSTATE` token ahead of its last DONE (`SessionStates`; captured 2026-12-28 against SQL Server 2025, one statement at a time).
A connection found broken between commands then logs in again with the states it was told, and the new session starts from them.

- The states are the `SET` options, `DATEFIRST` and `DATEFORMAT`, `DEADLOCK_PRIORITY`, `LOCK_TIMEOUT`, `STATISTICS IO` / `TIME`, the isolation level, `ROWCOUNT`, `TEXTSIZE`, the `IDENTITY_INSERT` table and `CONTEXT_INFO`, under real's ids and in its bytes; the database and the language travel by name.
  `SESSION_CONTEXT` isn't among them, so a recovered session has none, as on real.
- `@@ROWCOUNT` and `ROWCOUNT_BIG()` are Msg 4083 anywhere in a recovered session's first request, after a statement of its own too, a transaction begun or a change of database being one; and a connection with a reader still open on it isn't recovered at all, which is SqlClient's rule.
- State 254 says the session can't be recovered, by the least reason holding: 4 an open transaction, 5 a temporary table or procedure, local or global, 6 a trace flag ever switched, 7 a global or API cursor, 10 an XML document ever prepared, 12 a session's application lock, 13 an impersonation.
  While it holds nothing else is told, and what changed meanwhile follows once it no longer does.
- A reset puts the client's idea of the session back to its login's.
- **A reset under another identity than the login's ends the session**, an `EXECUTE AS`, a `SETUSER` or an application role: Msg 596 with `DONE_SRVERROR`, Msg 18059 in the error log and a closed connection, so the pool's next user of a connection whose last one forgot `REVERT` gets the error.
  A transaction the reset rolls back is announced ahead of its acknowledgment.

Not modeled yet: the states of `QUERY_GOVERNOR_COST_LIMIT` (1), `STATISTICS XML` / `PROFILE`, `FORCEPLAN` and `REMOTE_PROC_TRANSACTIONS`, which drive nothing here, and a trace flag's hold on the session past a reset.

`SimulatedNetworkListener` is `IDisposable`/`IAsyncDisposable`: disposal is aggressive and waits for nothing — listening sockets close, each session's backing `SimulatedDbConnection` is disposed with normal session teardown semantics (transactions roll back, temp tables drop), and mid-query clients see an abrupt connection reset.
`DisposeAsync` is the same teardown returning a completed task.

## Architecture

Everything lives in `Network/` (internal) except the public `SimulatedNetworkListener` (root) and `Simulation.Listen.cs` (the `ListenLocalAsync` / `ListenNetworkAsync` partial).
One task per accepted socket runs `TdsSession.RunAsync`: prelogin → TLS handshake → LOGIN7 → batch loop (TDS 7.x), or TLS handshake → prelogin → LOGIN7 → batch loop (TDS 8.0 strict, routed by the peeked first byte).
The session maps 1:1 onto a `SimulatedDbConnection`; execution flows through `Simulation.CreateResultSetsForCommand`, which yields both result sets and per-statement `RecordsAffected` — the TDS layer is a pure translator and touches no engine code.

- `TdsPacketTransport` — packet framing both directions: reassembles inbound packet sequences into `TdsMessage` (EOM-terminated), stamps outbound headers (type 0x04, SPID truncated to 16 bits, incrementing packet id).
  The stream it rides is swapped from the raw `NetworkStream` to the `SslStream` after the handshake.
- `TlsHandshakeFramingStream` — the TDS 7.x TLS seam: handshake records travel wrapped in PRELOGIN-type packets, so this shim strips/adds packet headers under `SslStream` during `AuthenticateAsServerAsync`, then flips to transparent passthrough.
  **TLS is pinned to 1.2 on this path**: a TLS 1.3 server emits NewSessionTicket records at handshake completion, which would still be prelogin-wrapped after the client switched to reading raw records ("cannot determine frame size" on the client).
  Matches SqlClient/real-server behavior for pre-TDS-8 encryption.
  The TDS 8.0 strict path needs no shim (the `SslStream` sits directly on the socket, records flow raw) and no version pin.
- `Login7Request` — parses TDS version, packet size (from 512, acked via ENVCHANGE type 4 as real grants it: a multiple of 4, short of the last 192 bytes under a multiple of 8,192, and 32,764 at most, or 16,384 under encryption — probed 2026-12-28), hostname/username/password (de-obfuscated)/appname/database.
  An **empty** requested database maps to the default (user) database; **any non-empty name — including `master` — resolves genuinely through `ChangeDatabase`** (master is a real seeded database, so `Database=master` lands in master rather than being aliased to the default).
  A `ChangeDatabase` failure becomes the probe-confirmed login pair — Msg 4060 severity 11 (`Cannot open database "x" requested by the login. The login failed.`, double-quoted name) then Msg 18456 severity 14 — before the connection closes.
  A client that leaves OptionFlags1's `fDatabase` at a warning, as tedious' `fallbackToDefaultDb` does (MikroORM's setting), is let into its default database instead, after **Msg 4063** (probed 2027-01-01).
  Mid-session `USE` keeps the engine's Msg 911.
- `TdsTokenWriter` — growable token buffer with packetizing flush; the session flushes after every row so memory stays bounded by max(row, packet).
  A packet may end short of whole (`EndPacketShortOf`), which a long value's chunks need.
- `TdsTypeCodec` — COLMETADATA TYPE_INFO + ROW value encoding (details below).
  Schema validated up front so unsupported column types fail as an ERROR token, never a mid-stream desync.
- `TdsCollationCodec` — the COLMETADATA 5-byte collation structure, derived generatively from the collation name plus the core-layer `Collation.LcidAndCodePageByPrefix` probe table (details below).

### Threading model

**A session's engine work never runs on the shared .NET thread pool.**
The engine is synchronous: a statement blocks the thread it runs on for as long as it waits — a `WAITFOR`, a lock wait, `ALTER DATABASE … WITH ROLLBACK`'s settle, a `WAITFOR (RECEIVE …)`.
When the session ran on the pool thread that read its request, every waiting session held one, and the pool adds threads past its floor (one per core) only gradually, so in any process hosting the endpoint the waiting sessions starved everything else on the pool — the endpoint's own accept, TLS handshake and login continuations included.
Measured before the change on a 16-core container, with 100 sessions entering `WAITFOR DELAY` or a lock wait together: logins timed out at 30 seconds while the pool grew from 16 to 102 threads.

`EngineThreads` is the engine's own elastic pool: a job takes an idle worker or starts a new thread at once, so blocked work never waits for a thread, and a worker idle for ten seconds retires.
The listener starts each session with `EngineThreads.RunAsync`, the multiplexer each MARS logical session the same way, and every worker runs under `EngineThreads.Context`, a synchronization context posting each continuation back to a worker.
Every `await` in `TdsSession*.cs` and `TdsTokenWriter.cs` keeps its context (`ConfigureAwait(true)`), so the code after it — the next statement — resumes on a worker, while the socket reads and writes themselves wait on no thread: an idle session holds none, and a session holds one only while a request runs, including while that request waits on its client's window as real's worker does on `ASYNC_NETWORK_IO`.
The layers below (`TdsPacketTransport`, the SMP multiplexer, `SslStream`) stay `ConfigureAwait(false)`: they do I/O only, and their continuations hand straight back up.
Two checks hold the line: `QualityTests.TdsSessionAwaitsKeepTheirContext` fails the build on a `ConfigureAwait(false)` in those files, and a Debug build's `EngineThreads.AssertOffSharedPool` fails a request whose statements reached the pool anyway.
`StatementCoroutine` runs its statements on the same workers, and the service broker's activated readers too, since a reader's `WAITFOR (RECEIVE …)` waits as long as any statement; a background production (`ResultStream.StartBackground`) keeps its own long-running thread.

The cost is one thread handoff per request: the read completes on a pool thread, which posts the session's continuation to a worker.
A worker that has just gone idle spins briefly before it sleeps, so the next request of a client reading quickly finds it awake.
Measured 2026-10-17 on the same container, Release builds, eight clients each looping a 50-row `SELECT`: about 31-34k queries a second before the change and 28-32k after (6-8% fewer on the tightest loop that exists, with no spin it was 10-15%), 200 serial logins in about 0.42 s either way, and with the 100 waiting sessions every login took 3 ms and the pool stayed at 16 threads.

Roads not taken: a dedicated thread per session holds a thread while the session is idle, which an application keeping a connection pool open never releases; making the request path synchronous, blocking its thread on socket writes, keeps a thread through every wait on the client and rewrites every handler; raising the pool's floor from the library changes a process-wide setting its host owns, and only moves the cliff.
The in-process ADO.NET path is untouched: its async methods are `DbCommand`'s and `DbDataReader`'s base implementations, which run the engine synchronously on the caller's thread, so a caller's own threads decide what blocks.
Not modeled yet: real's `max worker threads` cap and the `THREADPOOL` wait past it — the simulator starts a thread for every concurrently running request.

## Batch loop semantics

- **SQLBatch** (type 1): ALL_HEADERS skipped via its leading length DWORD; UCS-2 text executed on the session connection.
  **Every statement closes with a DONE of its own** — see [Per-statement DONE tokens](#per-statement-done-tokens) below — whose count is set under `DONE_COUNT` and whose `DONE_MORE` bit reads "another token follows".
  A DONE's **`CurCmd`** names the kind of statement that produced it, which is what decides whether a client folds the count into `RecordsAffected` — SqlClient sums every DONE's count *except* a SELECT's (`0x00C1`), since a SELECT reports rows returned rather than rows affected.
  A DML statement whose `OUTPUT` clause returns rows closes its result set with its own verb's kind (`0x00C3` / `0x00C4` / `0x00C5` / `0x0117`), because its count *is* a rows-affected count.
  **`SET NOCOUNT ON`** suppresses `DONE_COUNT` on every statement's DONE, result sets included, while the row count itself stays in the token (real's shape) — so an ODBC/pyodbc driver skips the DML's rowcount result and advances to a trailing `SELECT SCOPE_IDENTITY()` (the mssql-django / Django identity pattern; without it the driver stalls on the INSERT's rowcount and never reaches the SELECT), and SqlClient's `ExecuteNonQuery` returns -1.
  Inside a procedure, trigger or dynamic-SQL scope it goes further, dropping every DONEINPROC that would carry neither a result set nor an error.
  The suppression is recorded on the outcome when the statement runs rather than read off the session flag when the DONE is written: the next statement has already executed by then (the outcome enumerator is pulled one ahead), so its own `SET NOCOUNT` would otherwise decide this statement's DONE — and a procedure body's `SET NOCOUNT` reverts before its outcomes reach the writer at all.
  A row-writing statement whose error a `TRY` frame catches — at its own level or any caller's — closes with a DONE counting 0 ahead of the `CATCH` block's output, and a client-bound `OUTPUT` clause's statement with an empty result set instead; each failing write on the way out counts, so an `INSERT` whose trigger's `UPDATE` failed sends two, and an uncaught error sends none (probed 2026-09-28 against SQL Server 2025; `Simulation.CaughtWriteCount`).
  SqlClient folds that 0 into `RecordsAffected`, so `ExecuteNonQuery` over such a batch returns 0 rather than -1, in-process too.
  Batch-level statements use `0xFD DONE`; statements inside a procedure call or an **`EXEC('…')` / sp_executesql dynamic-SQL scope use DONEINPROC** — see [Dynamic-SQL exec scope](#dynamic-sql-exec-scope-doneinprocdoneproc) below.
- **Errors**: `SimulatedSqlException.Errors` map field-for-field onto ERROR tokens (number/state/class/message/server/procedure/line) + DONE with `DONE_ERROR`; the session survives and keeps serving.
  `NotSupportedException` becomes a synthetic ERROR number 50000 class 16 prefixed `SqlServerSimulator:`.
- **Statement-terminating error continuation**: the wire calls `CreateResultSetsForCommand(command, continueOnError: true)`, so a statement-terminating error (severity 11-16, excluding deadlock class 13) mid-batch is emitted as a `SimulatedErrorOutcome` rather than thrown — real SQL Server's default (non-XACT_ABORT) behavior, and the fix that lets SMO's all-`DROP #tmp` Object-Explorer cleanup batch run to completion so it proceeds to enumerate.
  `StreamOutcomesAsync` writes the error's tokens + a DONE carrying `DONE_ERROR` plus the usual more/final bit (mid-batch errors get `DONE_MORE`, a trailing error closes with the final DONE), then continues to the next outcome.
  Batch-aborting errors (deadlock class 13, class ≥ 17, `NotSupportedException`) still throw out of the outcome stream into `ExecuteBatchAsync`'s / the RPC loop's top-level `catch`, which closes the batch with `DONE_ERROR`.
  One that cut a result short comes straight after its rows, with no DONE between (captured 2027-01-01 from SQL Server 2025): `Read` answers false at that DONE, in SqlClient and in `mssql-jdbc`, and a deadlock's victim would take its query for one that found nothing.
  Continuation applies to both SQLBatch and RPC (they share `StreamOutcomesAsync`); an RPC whose earlier statement set an output parameter before a later statement errored still writes that parameter's RETURNVALUE (probe-confirmed against real SQL Server 2025).
  The in-process ADO path never opts in — it stays fail-fast (first error throws).
  Classification is in [`control-flow.md`](control-flow.md); `SET XACT_ABORT ON` suspends the continuation, ending the batch and rolling the transaction back — see [`transactions.md`](transactions.md#set-xact_abort).
- **PRINT / low-severity RAISERROR and every other informational message**: each arrives as an info outcome in the engine's stream and goes out as one INFO token, ahead of the next outcome's tokens — except Msg 8153 and Msg 3621, which close the statement they follow and so are written before that statement's DONE, where real sends them.
  A `PRINT` or `RAISERROR` then closes with its own DONE (`0x00F7` / `0x00F6`), so an INFO never sits against a COLMETADATA with no DONE between — the adjacency SqlClient's token reader stalls on until command timeout, and go-mssqldb drops the message over (go-sqlcmd shakedown).
  An INFO token must never follow the final DONE either, so a response ending in messages closes with the batch's own DONE after them.
- **`USE`**: its ENVCHANGE type 1 goes out ahead of its Msg 5701, followed by the new database's collation as ENVCHANGE type 7, then its DONE (`0x00E2`) — for every `USE`, the current database's included (probed 2026-09-28 against SQL Server 2025).
  A `SET LANGUAGE` likewise sends its ENVCHANGE type 2 ahead of its Msg 5703.
- **Database change at the response's end**: a database change no `USE` announced — a mid-batch change detected by comparing the session database against its value at message start (`databaseAtMessageStart`) — goes out as ENVCHANGE type 1 **before the response's final DONE**; the seam fires at every final-DONE site and is idempotent, so it emits at most once per message.
  Ordering is load-bearing: SqlClient's token reader stalls until command timeout on an ENVCHANGE that arrives after the last DONE (probe-confirmed — this froze SSMS on its first `use [master]` once master existed; go-mssqldb tolerates the late position, which is how the original after-the-DONEs ordering shipped unnoticed).
  The login response synthesizes its own 5701.
- **Reset-connection status bit** (pooled-connection recycle): backing connection disposed and recreated on the login's database, whatever `USE` left the session in (probed 2026-12-26 against SQL Server 2025), acked with the empty ENVCHANGE type 18 before the request's tokens — on a batch, an RPC or a transaction-manager request alike, since a pooled connection's first request after reuse is often SqlClient's `BeginTransaction`.
  The skip-transaction form (`0x10`), which SqlClient sends on a connection enlisted in an ambient transaction, keeps an open transaction: with one open the session carries on unreset — a divergence in the session state the reset would clear — and without one it resets as the plain form does.
  The fresh session keeps its predecessor's `@@SPID`, LOGIN7 client identity and physical-connection record, as real's `sp_reset_connection` does.
  Real's session never stops existing across the reset, so a `KILL` naming the SPID while the backing connection is being swapped waits out the swap (`Simulation.BeginSessionReset`) and kills the successor rather than finding neither connection and raising Msg 6106 against a pooled session its client is merely reusing.
- **Attention** (type 6, mid-stream cancel): a client `SqlCommand.Cancel()` or expiring `CommandTimeout` sends an attention while a batch executes or streams.
  The session notices it *concurrently* — see [Mid-stream attention](#mid-stream-attention-cancel) below — aborts the batch at the next safe point, ends the interrupted response with a `DONE_ERROR` DONE, and acknowledges with a DONE carrying `DONE_ATTN` as a message of its own, with **no error token** (SqlClient synthesizes the surfaced exception itself: Msg -2 "Execution Timeout Expired" for a timeout, Msg 0 for an explicit cancel).
  The session stays alive and reusable.
  An idle attention (or one racing a just-completed response) is acked with the `DONE_ATTN` alone.
  The attention is the only deadline a wire command has: real ends nothing on a server-side timer — a 35-second `WAITFOR` under `CommandTimeout = 3600` returned after 35 seconds, and a `CommandTimeout` shorter than a `WAITFOR` raised Msg -2 with the connection still open (probed 2026-10-10 against SQL Server 2025) — so the session's commands carry no timeout of their own (`TdsSession.CreateCommand`).
  `CommandDeadlineWireTests` shortens the in-process default per simulation (`Simulation.DefaultCommandTimeout`) so a wire command outlasting it needs no 30-second wait.
- **Bulk-load (7)**: `SqlBulkCopy` — the `INSERT BULK` SQL batch opens bulk mode and the following BulkLoadBCP data packet streams rows.
  Full flow + options matrix in [Bulk load](#bulk-load-sqlbulkcopy) below.
  A `WRITETEXT BULK` / `UPDATETEXT BULK` takes the same packet type for its data, a 4-byte length and the bytes: its batch's response ends where the statement waits, and the next message resumes the batch, whatever it is (`TdsSession.TakeBulkTextDataAsync`) — the behavior is in [`legacy-lob.md`](legacy-lob.md#the-bulk-forms).
  A bulk-load packet nothing awaits is answered with a bare DONE carrying the error bit, then the connection closes (probed 2026-10-07 against SQL Server 2025).

### Dynamic-SQL exec scope (DONEINPROC/DONEPROC)

Real SQL Server runs an `EXEC('…')` / `sp_executesql` body as a **nested procedure scope**: the statements inside report **DONEINPROC (0xFF)**, and the scope closes with **RETURNSTATUS (0) + DONEPROC (0xFE)** — the shape a plain batch-level DONE (`0xFD`) does not carry.
Cleartext-probed against SQL Server 2025 (`Encrypt=False` login-only encryption leaves post-login tokens in the clear through a tee proxy) with the SSMS report viewer's environment-probe batch (three batch-level statements — a `SET` assignment and two `SELECT`s — then an `IF … ELSE EXEC('select … CONNECTIONPROPERTY …')`): the batch-level statements reported `0xFD DONE`, the `EXEC`'s inner SELECT reported `0xFF DONEINPROC` with `DONE_MORE|DONE_COUNT`, then `RETURNSTATUS 0` + `0xFE DONEPROC`.
The old simulator emitted a plain `0xFD DONE` for the exec's result set and no RETURNSTATUS/DONEPROC — the divergence that froze the report viewer's connection, whose app is `.NET Framework`'s legacy `System.Data.SqlClient` (native SNI + a stricter, older TDS parser than `Microsoft.Data.SqlClient`).

Modeled via outcome-stream markers: the engine's `ExecuteDynamicBatch`, a batch-level `EXEC` of a procedure (`InvokeProcedure`'s `framesScope`) and a system procedure's call bracket the body's outcomes with `SimulatedProcScopeBoundary` (Enter / Exit) markers; the endpoint renders a statement inside any scope with DONEINPROC, and an Exit as `RETURNSTATUS <status>` + `DONEPROC` (`CurCmd` `0x00E0`) at batch level or a bare `DONEINPROC` (`0x00E0`) when it is nested in another scope or an RPC — even when the body produced no result set.
The status is the procedure's `RETURN` value, else `procFrame.StatusWithoutReturnValue` (so a dynamic batch whose statement failed returns -6, as real's does).
An error that abandons a scope closes it with no RETURNSTATUS and a DONEPROC carrying `DONE_ERROR` — a missing procedure or a failed argument binding included, whose call never began — while a `TRY` that catches it clears the bit (probed 2026-09-28 against SQL Server 2025).
Every in-process outcome consumer (the reader, `ExecuteNonQuery` / `ExecuteScalar`) ignores the markers, since a boundary is neither a query nor an affected-rows outcome.
Oracles: `ProcScopeBoundaryTests` (Tests.Internal, marker emission), `StatementDoneTokenTests` (Tests.Internal, the token sequences), `DynamicSqlExecWireTests` and `StatementDoneWireTests` (Tests.SqlClient, end-to-end over real SqlClient).

## Per-statement DONE tokens

Real closes every statement with a DONE of its own and names the statement's kind in `CurCmd`, its own undocumented statement-type code (captured 2026-09-28 against SQL Server 2025 with a raw TDS client over a 370-case catalog; the codes are `StatementDoneKind`, one constant per kind).
On a connection serving a TDS session (`SimulatedDbConnection.FramesEveryStatement`) the engine hands each statement's kind to the endpoint: it stamps the statement's own result sets and counts with it (`Simulation.FrameStatement`), and for a statement that produced none it sends a count-less `SimulatedNonQuery` standing for the DONE.
In-process connections skip both, since no consumer there reads them.
The rules the capture showed:

- **Which statements send one.**
  `DECLARE` without an initializer, the security, schema, type, synonym and sequence DDL (bar `DROP SEQUENCE` / `DROP SYNONYM`), `SET QUOTED_IDENTIFIER`, `SET PARSEONLY`, `ENABLE` / `DISABLE TRIGGER`, `EXECUTE AS` / `REVERT` and a label send none.
  A response whose last statement sent none — or that an error ended outside any statement — closes with the batch's own DONE, `CurCmd` `0x00FD`, carrying `DONE_ERROR` after an error.
  The security and schema statements among them — a user's, role's, application role's, login's or server role's `CREATE` / `ALTER` / `DROP`, `GRANT` / `DENY` / `REVOKE`, `ALTER AUTHORIZATION`, `ALTER` / `DROP SCHEMA`, `CREATE SYNONYM` — close an error they end with a DONE of their own, `0x00AA`, which a schema's or type's creation and the sequence DDL don't (`StatementDoneKind.SecurityDdlFailed`, captured 2026-10-06 against SQL Server 2025).
- **Under `SET NOEXEC ON`** each statement walked still closes with its kind — a write, an assignment or an initializing `DECLARE` with `DONE_COUNT` and 0, a `SELECT` with no count, both branches of an `IF`, a `WHILE`'s condition and body once, a `TRY` block closed `0x015F` before its `CATCH` opens `0x015E`, a `RETURN` that stops nothing, a procedure call or dynamic SQL a DONEPROC with no status — save one real compiles through simple parameterization, which sends nothing (`BatchContext.FramesUnderNoExec`, captured 2026-10-06 against SQL Server 2025).
- **SELECT-kind statements count a row.**
  `SET @v = …`, a `DECLARE` that initializes (one DONE for the whole statement) and a procedure's valued `RETURN` are `0x00C1` with a count of 1; `SELECT @v = …` counts the rows it read; a cursor `DECLARE`, a `SET @c = CURSOR …` and a `FETCH … INTO` are `0x00C1` with no count.
- **Control flow.**
  An `IF` or `WHILE` condition sends `0x00C0` each time it is evaluated, ahead of the body it chose; `GOTO`, `BREAK` and `CONTINUE` are `0x00CA`; a bare `RETURN` `0x00DB`; `BEGIN TRY` `0x015D`, a `CATCH` entered `0x015E` and the end of the construct `0x015F`, which a `THROW` ending the batch from the `CATCH` never sends.
- **Errors.**
  A statement-terminating error closes its statement's DONE with `DONE_ERROR` and a count of 0, Msg 3621 ahead of it; an error that ends the batch is followed by the batch's `0x00FD` DONE instead, whatever scope raised it, and no scope it abandoned sends its DONEPROC.
  A caught error's statement still sends its DONE, the bit clear — a `THROW` or `RAISERROR` as `0x00F6`.
  An error a compile sends without ending anything — a scalar function call it couldn't inline — has no DONE of its own: the next DONE written, whatever statement sends it (a `SET`, a `BEGIN TRY`), carries `DONE_ERROR` and drops `DONE_COUNT`, keeping the count (`TdsTokenWriter.CarryErrorToNextDone`; captured 2026-09-30 against SQL Server 2025, see [`programmable.md`](programmable.md#inlining-a-call-as-the-query-compiles)).
  A `RAISERROR … WITH LOG` at severity 20 sends Msg 2745 and Msg 596 (line 0, no procedure) after its own, then a DONE carrying `DONE_ERROR | DONE_SRVERROR`; the severity-20 Msg 0 SqlClient reports is SqlClient's own and never goes on the wire (`SimulatedSqlException.EndsSession`).
  A statement ending the session with nothing ahead of its Msg 596 — a positioned write through a partitioned view — takes the DONE of the statement before it down unsent, since real holds a DONE until the next token says whether more follows (captured 2026-10-06 against SQL Server 2025).
- **`INSERT … EXEC`.**
  The executed body's statements send DONEINPROCs with no count — its rows went to the table — and no RETURNSTATUS or DONEPROC, ahead of the `INSERT`'s own DONE.
- **RPC.**
  An RPC's statements all send DONEINPROC, `NOCOUNT` dropping the count-less ones as in any scope; an error ending them closes the RPC's DONEPROC with `DONE_ERROR` and no DONEINPROC of its own, after the error's number as the RETURNSTATUS when it was raised compiling a statement (a syntax error, a missing object), and after nothing when it was raised running one (`THROW`, a failed conversion).
  An `sp_executesql` RPC whose statement failed and carried on returns 0, where the same body run by `EXEC` returns -6.
  One that ends with `@@TRANCOUNT` other than it began with answers Msg 266 after its results, as a procedure does, and the transaction stays open for the next RPC; an error that aborted the batch (Msg 3609 from a trigger's rollback) says no more, and `IMPLICIT_TRANSACTIONS` exempts (probed 2026-09-30 against SQL Server 2025).
  An in-process command carrying parameters is the same scope.
- **Transaction ENVCHANGEs** go out ahead of the DONE of the statement that caused them, a procedure body's too though the body ran whole before its first outcome went out: each outcome carries the count of events recorded when its statement finished (`SimulatedStatementOutcome.TransactionEventMark`).
- **A cursor `FETCH`** sends TABNAME and COLINFO after its COLMETADATA — each column's base table and name, an expression flagged as one, the trailing `ROWSTAT` hidden — which real sends with every fetch (`Selection.CursorBrowse`); a fetch reading no table sends COLINFO alone.
  A cursor asked for as KEYSET or DYNAMIC — named, through `SCROLL` or the forward-only default, or as an API cursor's scroll option — flags its tables' key columns, a clustered table's clustering key (unique or not, over any nonclustered primary key) and a heap's browse-mode key, and keeps the flags when its shape converted it to a snapshot; a STATIC, INSENSITIVE or FAST_FORWARD one, a forward-only read-only one included, flags none (`Cursor.KeyedFetch`; captured 2026-10-17 against SQL Server 2025).
  TABNAME lists the tables the select list reads, in the order it first reads them — a table the statement joins but no column reads is left out — and a derived table, CTE or `APPLY` body is read through to the table or view behind each column at any depth, an expression, an aggregate or a set operation's column there an expression (`SELECT * FROM (SELECT k1, v FROM t) q` names `t` and flags `k1`), while a view is named itself, its expression columns no expressions and its key the base table's it passes through (`Selection.CursorBrowseInfoFor`; captured 2026-10-17 against SQL Server 2025).
  The cursor query's ORDER token follows them, as it does an API cursor's ([The ORDER token](#the-order-token)).
- **A DBCC command's rows** close with a counted DONE of their own, Msg 2528 after it, then the statement's DONE; `CHECKCONSTRAINTS` sends Msg 2528 ahead of its rows' uncounted DONE instead (probed 2026-09-28 through SqlClient's `StatementCompleted` / `InfoMessage` order) → [`dbcc.md`](dbcc.md#the-statements-shape).
- **`DROP LOGIN`** sends two RETURNSTATUS 0 tokens, from the procedures real runs inside it, and no DONE of its own.

- **A system procedure's return status**: 1 after an error of its own or a statement it runs failing, the error's number for `sp_recompile` and the `sys.sp_*` option procedures, and its last statement's `@@ERROR` for `sp_executesql` (8134 after `SELECT 1/0`, 50000 after a `RAISERROR`, 0 when a statement after the error succeeded), where dynamic SQL run by `EXEC` returns a procedure's status (captured 2026-10-06 against SQL Server 2025).
  A procedure that returns a code of its own sends it — `sp_getapplock`'s and `sp_releaseapplock`'s -999 among them (`BatchContext.SystemProcedureStatus`, written by `SetReturnCode`).
  The statements a legacy security procedure runs are its own, closing in DONEINPROCs of their kind with no dynamic-SQL scope around them; one that fails — the `DROP ROLE` behind `sp_droprole`'s Msg 15151, `sp_grantdbaccess`'s `CREATE USER`, the membership pair's `ALTER ROLE` — closes in the failed security statement's `0x00AA`, where a refusal the procedure raises itself closes in `RAISERROR`'s `0x00F6` (`SimulatedSqlException.RaisedByProcedureStatement`; captured 2026-10-17 against SQL Server 2025).
- **An extended procedure's refusal** — `sp_set_session_context`, `sp_xml_preparedocument`, `sp_xml_removedocument`, the text form of `sp_cursorclose`, `sp_execute` and `sp_unprepare`, `sp_getbindtoken`'s missing parameter — has no statement to close: the error, the procedure's RETURNSTATUS (the error's number for `sp_execute` and `sp_unprepare`, 1 for the rest), then its DONEPROC carrying `DONE_ERROR` (`SimulatedSqlException.EndsExtendedProcedure`; captured 2026-10-17 against SQL Server 2025).
- **A procedure's own transaction.**
  The legacy security procedures and `sp_rename`, `sp_recompile`, `sp_changeobjectowner`, `sp_settriggerorder`, `sp_tableoption` (bar its `pintable` option), the extended-property trio and the bind quartet wrap their work in a transaction of their own when the caller has none open, so its ENVCHANGE pair goes out around their outcomes (see [`permissions.md`](permissions.md) for which and when); inside the caller's transaction they nest and announce nothing, `@@TRANCOUNT` one higher until the procedure ends it, so a `TRY` catching a failed statement or a refusal raised ahead of a commit reads the caller's count plus one (captured 2026-10-17 against SQL Server 2025).
  Each ends it on its own side of an error: a failed statement's error goes out first and its rollback after (`sp_droprole`), a refusal of the procedure's own follows a rollback (`sp_addrolemember`'s Msg 15410) or a commit (`sp_rename`'s and `sp_recompile`'s) or precedes the commit (`sp_settriggerorder`'s and `sp_bindefault`'s).
  `sp_addrolemember` and `sp_addsrvrolemember` roll back a caller's transaction too, whole, where their own would roll back, and the call then closes with Msg 266 after its RETURNSTATUS and a DONEPROC carrying `DONE_ERROR` — the one system-procedure path that sends it, since none of the others leaves the count changed.
  A statement that fails as under `XACT_ABORT` — `sp_tableoption`'s Msg 2599, `sp_settriggerorder`'s refusals of a scoped trigger's event from line 135 — rolls the transaction back after its error and ends the batch.
  The extended-property trio makes its change inside a `TRY` after its `BEGIN TRANSACTION`, each closing in a DONEINPROC of its own (`0x00D4`, `0x015D`, then `0x015F` and the commit's `0x00D5`), and its refusal goes out after the `CATCH`'s `0x015E`, a condition and the rollback's `0x00D2`, ending the batch — with a caught `RAISERROR`'s `0x00F6` ahead of the DONEPROC when a `TRY` of the caller's catches it.
  A message inside the transaction goes out between the pair (`sp_rename`'s caution, the bind confirmations), one after it after the commit (`sp_recompile`'s, `sp_changeobjectowner`'s, the unbind confirmations).
- **`sp_getapplock` / `sp_releaseapplock`** close every statement real's procedures run in a DONEINPROC of its own ([`app-locks.md`](app-locks.md#return-codes-vs-raised-errors-the-load-bearing-asymmetry)); a `sys.xp_userlock` refusal closes the call's DONEINPROC with the error bit and the procedure goes on to return -999.

- **The ODBC catalog procedures** run without `NOCOUNT`, so each statement they run ahead of their result closes in a DONEINPROC: an `IF` as a count-less `0x00C0`, an assignment as a `0x00C1` counting its row, which `NOCOUNT ON` drops (`Simulation.CatalogProcSteps.cs`).
  Which statements run follows the arguments — an owner or qualifier given adds a condition, a name of exactly `%` an assignment, a name that picked one object rather than a pattern or a miss its own closing pair — and each procedure builds its sequence from what it was given and found: the `sp_columns` family, `sp_tables`, `sp_pkeys`, `sp_special_columns`, `sp_stored_procedures`, `sp_datatype_info`, `sp_table_privileges`, `sp_column_privileges` and `sp_sproc_columns` (captured 2026-10-17 against SQL Server 2025 over each argument shape the step programs' XML docs name).
  `sp_tables` and `sp_stored_procedures` look a name holding no `%` up by its exact name, an underscore or bracket included — `sp_stored_procedures` in the default schema and `dbo` alone — and `@fUsePattern = 0` both matches exactly and cuts the closing statements short; a `@table_type` list runs a condition per type it can name, an assignment after each it does; and an `sp_stored_procedures` name that brings in the system routines (`sp_`, `xp_`, `fn_`) runs a condition and an assignment more ([`catalog-views.md`](catalog-views.md)).
  `sp_special_columns` closes its row-version listing and a miss with a `RETURN`'s `0x00DB` after the result, and `sp_statistics` / `sp_fkeys` run none ahead of theirs.
- **The other procedures that run without `NOCOUNT`** close their statements the same way, the alphabet growing to a `SET … OFF`'s `0x00BA`, an `EXEC`'s `0x00E0`, a `PRINT`'s `0x00F7`, a `RAISERROR`'s `0x00F6`, a `DBCC`'s `0x00E6`, a cursor's `DECLARE` / `FETCH` as a count-less `0x00C1` and its `OPEN` / `DEALLOCATE` as `0x0020` / `0x002C`, a `TRY`'s `0x015D` / `0x015F`, and the `BEGIN TRANSACTION` / `COMMIT` pair a procedure opens of its own (`ProcedureTransactionSteps`), its ENVCHANGEs ahead of the two (captured 2026-10-17 against SQL Server 2025): `sp_spaceused` (one condition fewer under `@updateusage`), `sp_who` (by what `@loginame` selects), `sp_monitor`, `sp_depends`, `sp_droptype`, `sp_autostats` (its report's `PRINT`s, and the change's cursor over the statistics in a transaction), the message trio (each argument's own shape), `sp_addumpdevice` / `sp_dropdevice`, `sp_approlepassword`, the bind pair's lone `SET` under its `NOCOUNT`, the unbind pair over a column, `sp_refreshview` / `sp_refreshsqlmodule` (whose rebinding sends nothing of its own) and `sp_dropserver`.
  `sp_who`'s `spid`, `ecid`, `status`, `hostname`, `cmd` and `request_id` and `sp_monitor`'s `last_run` are NOT NULL, as real's are.
- **`sp_addlinkedsrvlogin` / `sp_droplinkedsrvlogin`** refuse a caller's transaction, then a caller without the permission (and the first an `@useself` other than true or false) ahead of their own transaction, and a missing server or login inside it after rolling it back; a self-mapping assigns once more ahead of the transaction, and a named login is looked up inside it (captured 2026-10-18 against SQL Server 2025).
- **`sp_tables`' ODBC enumerations** — the databases, the owners, the table types — run their own conditions and end in a `RETURN`, the databases ordered by the first column and the owners by the second, the types unordered; every `sp_tables` result's columns are computed, `0x0021` (captured 2026-10-18).
- **`sp_addlinkedserver`** runs its statements in a transaction of its own, a `SQL Server` product assigning its provider twice over, and refuses the product's and a transaction's shapes ahead of it, the name, provider and style inside it, and a name that exists after rolling it back ([`linked-servers.md`](linked-servers.md#procedures)).
- **A refusal path** — a refusal a procedure raises with a `RAISERROR` and goes on past — closes the statements ahead of its check, the `RAISERROR`'s DONEINPROC carrying the error, and those it goes on to before it returns (`Simulation.RefusalSteps`, and `RaisedAndGoneOn` where a procedure's own code places it): its last assignment in most, a `RETURN`'s `0x00DB` and status -6 in the ODBC catalog set (`CatalogRefusal`); neither `XACT_ABORT` nor the error ends the batch, and inside a `TRY` the `RAISERROR`'s DONEINPROC goes out clear and the error is caught there (captured 2026-10-17 against SQL Server 2025 over `sp_spaceused`, `sp_depends`, `sp_droptype`, `sp_autostats`, the message trio, the device pair, `sp_approlepassword`, the unbind pair, the refresh pair, `sp_who`, `sp_addlinkedserver`, `sp_dropserver` and the ODBC catalog procedures).
  The ODBC catalog procedures refuse a qualifier other than the current database's name — compared as a name, so a pattern is refused too, its own name in another case not — with Msg 15250, where the simulator listed nothing (`CatalogQualifierRefusal`).
  A procedure whose own transaction a failed statement rolled back closes it in `ROLLBACK`'s `0x00D2` (`sp_approlepassword` of a missing role).

**Not modeled yet**: the refusal paths of the procedures the capture didn't reach; an unbinding of a type; the message procedures' arguments in combination; `sp_stored_procedures` under an empty qualifier, which real answers with no rows after a sequence of its own where the simulator refuses it; and the statements `sp_tables_ex` and `sp_table_privileges_ex` run ahead of a found server's query.

## The ORDER token

Real sends an ORDER token (`0xA9`: a length, then one `USHORT` per term) after a result's COLMETADATA — after its TABNAME / COLINFO when it carries them — whenever its statement has an `ORDER BY`, at batch level, in a procedure, in dynamic SQL, over RPC and in a T-SQL or API cursor's every fetch (captured 2026-10-17 against SQL Server 2025 with a raw TDS client).
Each term names its select-list position: an ordinal its number, an unqualified name the output column so named, and anything else the first projection whose expression has the term's shape — `b + 1` matches `b + 1` but not `1 + b`, a column matches through any alias, `SELECT a x, a y … ORDER BY a` is 1 — or 0 when the select list holds none.
A `COLLATE` naming the collation its column already has — `database_default` over a column of the database's collation, or that collation by name — is the column itself, where any other `COLLATE` is an expression of its own.
A term that is a constant, written or reached through its column's alias or ordinal, is left out, so `SELECT a, 1 AS x … ORDER BY x` and `SELECT 1 AS x ORDER BY x` send no token; a variable, `GETDATE()`, `NEWID()` and a subquery are no constants.
A nested query's `ORDER BY` — a derived table's `TOP`, a view's — sends none, nor does `FOR XML` / `FOR JSON` or a statement whose rows go to a table or variables.
The list is computed as the query parses (`Selection.OrderTokenColumns`, carried on `Selection.OrderColumns` and `SimulatedQueryResult.OrderColumns`), so a new path building a statement's result from a `Selection` copies it as it copies `Browse`.

A system procedure's results carry the ORDER its query has: one list per result for most (`Simulation.SystemProcedureResultOrder`), and where the order follows the arguments the procedure sets it itself — `sp_columns` and `sp_stored_procedures` order by position within the one object a name without a wildcard found and by owner and name otherwise — `sp_stored_procedures` by qualifier, owner and name under `@fUsePattern = 0`, where it matches exactly — `sp_fkeys` by the foreign key's side when a primary key table is named, `sp_configure`, `sp_lock` and `sp_helpfile` only when listing everything, `sp_help` without an object, `sp_helpindex` and `sp_helpconstraint` wherever they report.
SqlClient and SMO read past the token, which none of them surfaces.

`catalog_default` names the database's collation (see [`collations.md`](collations.md)), so it is a no-op over such a column too.

## Unexpected-fault handling

The typed catch lists in `RunAsync` / `RunMarsSessionAsync` (`IOException` / `SocketException` / `ObjectDisposedException` / `OperationCanceledException` / `InvalidDataException` / `AuthenticationException`) plus the per-handler `SimulatedSqlException` / `NotSupportedException` conversions handle every anticipated failure.
Behind them sit **two tiers**, and which one runs decides whether the session survives.

### Statement tier — severity 16, session survives

An exception of no anticipated type raised while executing one statement is reported as **Msg 50000 / severity 16** naming the exception type — `"SqlServerSimulator: unhandled OverflowException: Arithmetic operation resulted in an overflow."` — and the connection stays usable.
Wired into every message handler: SQLBatch, RPC (which also carries the `sp_cursor*` family), bulk load, and the transaction manager.

The type name is deliberate: these are simulator defects rather than modeled SQL Server behavior, so naming the type is what makes one findable from a client-side log.

Why the breadth is worth it: the alternative is disproportionate.
A single unmodeled statement used to take the whole connection down, so in a client test suite every later test sharing that connection failed too — one measured Django ORM run had **one** such statement account for 27 of 50 remaining failures, all of them reported as Django's `"Cannot open a new connection in an atomic block"` rather than anything about the statement.
Converting the fault in place turns each of those cascades into a single honest failure.

Two exclusions, both load-bearing: the transport / cancellation types stay with the session loop, which owns disconnect and attention handling; and a fault that struck mid-token goes to the terminal tier instead (below).

### Terminal tier — severity 20, connection closes

What's left — a mid-token fault, or one raised outside a statement handler — would otherwise end the session task silently, leaving the client with a raw transport reset and no message.
This backstop emits a best-effort **Msg 0 / severity 20** ERROR (`"A severe error occurred on the current command. The results, if any, should be discarded."`) — the shape real SQL Server sends for an internal failure — then lets the connection close.
SqlClient treats severity ≥ 20 as fatal: it surfaces a `SqlException` and marks the connection dead, so the failure is diagnosable instead of a bare reset.
(Matched to SqlClient's documented severity-20 handling; not separately probed on a triggered real-server internal error.)

The rest of this section is that tier's detail: an exception of no anticipated type (an internal bug, an unmodeled engine path that throws a raw CLR exception) would otherwise end the session task silently, leaving the client with a raw transport reset and no message — the first thing a real user's tool hits when it sends something the simulator didn't anticipate.
**Mid-token safety is the hard constraint.**
An ERROR token may be appended only at a token boundary — a crash that struck mid-COLMETADATA / mid-ROW left a partial token in the writer's buffer, and appending another token there would desync the stream and make it worse.
`TdsTokenWriter.AtTokenBoundary` tracks this: it is true whenever the buffer ends at a complete token (every self-contained token method runs to completion synchronously, leaving it true), and the three writers that interleave a throw-capable per-column sub-write between a single token's bytes — `WriteColMetadata`, `WriteRow`, `WriteReturnValue` — bracket their body with `EnterComposite()` / `LeaveComposite()`, so a throw mid-body leaves it false.
The backstop (`TryWriteSevereErrorAsync`) appends the ERROR only when `AtTokenBoundary` is true; otherwise it just closes.
Bytes already flushed for the current response stay well-formed either way — a split token's remainder is still buffered, and an ERROR token legally follows any complete tokens (even a partial result set the client then discards).
The MARS per-session loop applies the same backstop so one logical session's crash surfaces as a severe error rather than silently killing the whole mux.
Oracles: `CrashBoundaryTests` (Tests.SqlClient — both tiers end to end), `TokenBoundaryTests` (Tests.Internal, the `AtTokenBoundary` flag invariant).
The forcing seam for the terminal tier is a test-only per-`Simulation` hook (`NetworkBatchCrashHookForTesting`, internal, not public API) invoked *before* the handler's try, so it bypasses the statement tier by construction; the statement tier is forced by a genuinely unmodeled statement instead.

## RPC requests

Parameterized `SqlCommand`s arrive as RPC (packet type 3), never as batches.
`TdsRpc.cs` parses the request (proc name or well-known ProcID, option flags, parameter list with per-parameter TYPE_INFO — the read-side mirror of the type codec, including PLP in both known-length and unknown-length chunked forms; multiple requests in one message split on the 0xFF batch-flag).
**Table-valued parameters (0xF3), CLR-UDT (0xF0), and `sql_variant` (0x62) parameters are decoded** (see [TVP parameters](#tvp-parameters-sqldbtypestructured) + [CLR-UDT / sql_variant parameters](#clr-udt--sql_variant-parameters) below); **every input-parameter TYPE_INFO is accepted** — the last rejection, legacy `image` (0x22), decodes as of 2026-07-19 (see [Legacy text / ntext / image](#legacy-text--ntext--image-wire-forms)).
**Legacy `ntext` (0x63) and `text` (0x23) string parameters ARE decoded** — SqlClient sends the `sp_executesql` `@statement` / `@params` as `ntext` once they exceed nvarchar(4000) (the proc's declared parameter type), so any parameterized query over ~4000 chars arrives this way.
Their wire value is the **legacy 4-byte-length form** (LONGLEN max size + 5-byte collation, then a 4-byte data length + the string bytes — `0xFFFFFFFF` length = NULL), NOT PLP.
This is what unblocks SSMS's Object-Explorer Databases node: SMO's HADR-aware user-database enumeration is a large parameterized query, so it always arrived as an `ntext` param and was rejected before executing — the node stayed empty with no surfaced error while every other server-side fix landed on a code path that never ran.
Probe-confirmed wire shape.

Dispatch (`TdsSession.Rpc.cs`):

- **sp_executesql** (ProcID 10 or by name): first param is the statement, second the declaration string, the rest become `SimulatedDbParameter`s on a Text command — bound by name in the types the declaration gives (`Simulation.DeclareParameters`).
  **Any unnamed value params (index 2+, name='') are named positionally from the declaration** (index 1) via the shared `NameUnnamedParameters` helper, the same mapping `sp_prepexec` / `sp_execute` use — mssql-jdbc's `PreparedStatement` sends its value params positionally, so without this every prepared query failed with Msg 137 "Must declare the scalar variable "@P0"."; SqlClient names its own, so its oracle never caught the gap (`SpExecuteSqlUnnamedParameterTests`).
  Decimal scale rides the CLR decimal value (the engine ignores `DbParameter.Precision/Scale` by design).
- **A parameter whose status byte carries the default flag (0x02) arrives with no value** — SqlClient sends one for a `Value` of C# `null`, as against `DBNull.Value` — and surfaces as a `SimulatedDbParameter` whose `Value` is C# `null`, which the engine reads as *not supplied*: a text command raises **Msg 8178** at line 0 quoting the declaration and statement cut to 64 characters, and a procedure call binds it as an omitted argument, taking the declared default or raising Msg 201 state 4 (probed 2026-10-09 against SQL Server 2025).
  The declaration is the wire's own string on the RPC path (`SimulatedDbCommand.ParameterDeclaration`) and, in process, the one SqlClient builds from the parameter collection, so the in-process message matches the wire's for the same `DbType` and `Size`.
  An output-only parameter is never unsupplied: SqlClient sends it as NULL.
- **Prepared statements**: `sp_prepexec` (13) stores statement + declaration-parsed parameter names in a per-session handle map, executes, and returns the handle via RETURNVALUE; `sp_execute` (12) looks up the handle (miss → Msg 8179); **both name any unnamed wire params positionally from the stored declaration order** (the shared `NameUnnamedParameters` helper) — native ODBC / OLE DB drivers send prepared value params positionally with an empty name (name=''), so without this they fail with Msg 137 "Must declare the scalar variable"; SqlClient names its own, which is why its oracle never caught the gap (`PrepExecUnnamedParameterTests`).
  `sp_prepare` (11) stores without executing; `sp_unprepare` (15) removes.
  The family answers to its names too (`WellKnownProcIds`), and a NULL declaration is an empty one — SQL Server's OLE DB provider prepares a linked server's statement so.
  `sp_prepare`'s RETURN_METADATA option (`@options` & 1) describes the statement's result first where it is one query or write (`Simulation.IsOneQueryOrWrite`), as an empty result set its DONEINPROC counts, by running it under `SET FMTONLY ON` — what the provider reads an `OPENQUERY`'s columns from (probed 2026-10-11 against SQL Server 2025).
  `sp_cursorprepexec` names its cursor value params the same way (`BindTail` → `NameUnnamedParameters`).
  Handles are per-session state on the connection (`SimulatedDbConnection.PreparedStatements`), numbered from 1 and shared with the family's `EXEC`-text form, so a handle an RPC prepared runs from `exec sp_execute` text and the reverse; they are dropped on pooled-connection reset, which opens a fresh connection — SqlClient re-prepares transparently.
- **`sp_reset_connection` by name** resets the session as the message's reset flag does, answering RETURNSTATUS 0 and DONEPROC: SQL Server's OLE DB provider resets a pooled connection to a linked server that way between its catalog calls, where SqlClient sets the flag (probed 2026-10-11 against SQL Server 2025).
- **Direct proc invocation** (nonzero name): `CommandType.StoredProcedure` with a synthesized `ReturnValue`-direction parameter, so the proc's `RETURN n` lands in the RETURNSTATUS token.
  **Unnamed value params (name='') bind to the proc's declared parameters by position**, an empty name yielding a positional `ProcArgument` (null Name), a supplied name binding by name — the same positional/named split `EXEC p 5, 6` vs `EXEC p @a=5` takes.
  Native DB-Library clients (pymssql / FreeTDS, legacy PHP mssql) send every RPC parameter positionally with an empty name, so without this any `callproc` with ≥1 argument failed with Msg 201 "expects parameter '@x', which was not supplied"; SqlClient / ODBC / JDBC name their proc params, which is why those oracles never caught the gap.
  The output-slot writeback key falls back to the parameter ordinal when the name is empty so two positional OUTPUT params don't collide on the shared empty name (`StoredProcedureTests.CommandType_StoredProcedure_UnnamedParameters_BindPositionally`; DB-Library's positional shape surfaces in-process as an empty `SimulatedDbParameter.ParameterName`, which — mirroring ADO.NET — reads back as the empty string, never null).
- **Response shape**: per statement outcome DONEINPROC (0xFF, always `DONE_MORE` since trailing tokens follow), then RETURNSTATUS, RETURNVALUE per output parameter (name-matched by the client), then DONEPROC final.
  Each value goes back in the type the request sent its parameter in, which the declared type has to be assignable to before the text runs (Msg 206 or 257 at line 0, a NULL's type counting too).
  One that doesn't convert afterwards is Msg 8114 state 2, and then neither an output nor the return status goes back (probed 2026-12-30 with SqlClient 8.0.0, 380 pairs of types through a procedure and `sp_executesql`).
  A RETURNVALUE's ordinal is the parameter's place among all the call's arguments, `sp_executesql`'s text and declaration ahead of it, which mssql-jdbc reads (captured 2026-12-29).
  Its flags are all clear, and a scalar function called by name answers with one in place of the RETURNSTATUS: unnamed, status 2, the return type's user type (captured 2026-12-30 from SQL Server 2025).
  Errors: ERROR token(s) + DONEPROC with `DONE_ERROR`.
  Msg 266 sits between the RETURNSTATUS and the output parameters.
  A call refused for a value it brings (Msg 8023) closes with a batch's DONE, after the ENVCHANGE for the transaction the refusal ends: ODBC's manual-commit mode otherwise rolls back one it still believes open, Msg 3903.
- **A malformed request** is Msg 8009 for a parameter of no known type (a fixed-length one is none), Msg 8016 for a length its type has none of or a value longer than declared, Msg 8017 for such a precision or scale, Msg 8023 for a value its type can't hold, Msg 8004 for no procedure's name or id, or Msg 4002 for one that ends early, wherever it does; its transaction is rolled back and the connection stays open.
  SqlClient 8.0.0 sends such itself, for a string of more than 4,000 characters in a `sql_variant` parameter with a smaller `Size`.
  One of the well-known procedures called without an argument it needs, or with one of another type, is that procedure's own error (Msg 201, 214, 16902, 16903) and ends nothing.
  All probed 2026-12-30 against SQL Server 2025 with crafted requests: every type's lengths through 17 and the string types' limits, and each procedure's argument counts and types.
- Output-parameter writeback happens when the engine's outcome enumerator is fully drained — the streaming loop always drains, which is what makes RETURNVALUE correct.

## API server cursors (sp_cursor\* RPC family)

`TdsSession.Cursors.cs` handles the special-ProcID cursor family SSMS's query-editor grid and legacy ODBC / OLE DB server-cursor apps drive, over the operations the `EXEC` text form shares (`Simulation.ApiCursors.cs`; see [The procedures as `EXEC` text](#the-procedures-as-exec-text)).
`WellKnownProcId` in `TdsSession.Rpc.cs` maps both the well-known numeric ProcIDs (1 sp_cursor, 2 sp_cursoropen, 3 sp_cursorprepare, 4 sp_cursorexecute, 5 sp_cursorprepexec, 6 sp_cursorunprepare, 7 sp_cursorfetch, 8 sp_cursoroption, 9 sp_cursorclose) **and** the by-name form (SqlClient sends `CommandType.StoredProcedure` with `CommandText = "sp_cursoropen"` as ProcID 0 + name) to the dispatch.
Each open cursor rides an engine `Cursor` (built by synthesizing a `DECLARE … CURSOR GLOBAL … FOR <stmt>; OPEN` batch and pulling the object out of `SimulatedDbConnection.Cursors` under an opaque `sss_apicursor_<handle>` name), stored under its handle in `SimulatedDbConnection.ApiCursors`, so a handle the RPC form opens the text form fetches and a pooled reset drops them.
The handle is the engine cursor's own, which a T-SQL `DECLARE` draws from too: a session's first is 180150003 and each next one two more (probed 2026-10-16 against SQL Server 2025); prepared cursor handles number from 0x40000001.
Fetch drives `Cursor.Fetch` directly per row; positioned DML sets `Cursor.CurrentRids` to a buffered RID and runs a synthesized `UPDATE/DELETE … WHERE CURRENT OF <name>` so the full engine machinery (triggers, constraints, statement atomicity) fires.
Probed against SQL Server 2025.

**sp_cursoropen**(@cursor OUT, @stmt, @scrollopt IN/OUT, @ccopt IN/OUT, @rowcount OUT) — builds + opens the cursor and writes a **metadata-only announce**: COLMETADATA for the projection plus a trailing `ROWSTAT` int column — NOT NULL and read-only, with a COLINFO token after the COLMETADATA giving it the HIDDEN | EXPRESSION status that SqlClient's `VisibleFieldCount` reads, as real sends a T-SQL `FETCH`'s (captured 2026-09-25) — **zero rows**, closed by a DONEINPROC counting them.
The TABNAME and COLINFO tokens name each column's base table, and a cursor that identifies its rows by key — keyset, dynamic or forward-only, not static or fast-forward — marks the key's columns KEY, which is what SQL Server's OLE DB provider reads a linked server's writable columns from; every fetch's metadata carries them too (probed 2026-10-11 against SQL Server 2025).
Return status 0.
The OUT scrollopt/ccopt are the *effective* (resolved) options, and @rowcount is the row count for keyset/static or −1 for the non-materialized shapes:

| scrollopt (low bits) | requested | effective OUT scrollopt | @rowcount |
|---|---|---|---|
| 0x1 KEYSET | navigable (base tables, joined or not) | 0x1 | row count |
| 0x2 DYNAMIC / 0x4 FORWARD_ONLY | navigable | as requested | −1 |
| 0x2 DYNAMIC / 0x4 FORWARD_ONLY | navigable, capped at KEYSET (an ORDER BY no index delivers, a row limit) | **0x1** | row count |
| 0x8 STATIC | any | 0x8 | row count |
| 0x10 FAST_FORWARD | any | 0x10, ccopt → 0x1 | −1 |
| any other | **non-navigable** (GROUP BY / DISTINCT / set op / a deferred source) | **0x8** (forced STATIC), ccopt → **0x1** READ_ONLY | row count |

"Navigable" is the engine's cursor-plan eligibility — see [`cursors.md`](cursors.md#which-shapes-are-navigable).
A JOIN qualifies, and the fetch buffer holds each row's per-source addresses so `sp_cursor`'s positioned edit reaches whichever participating table `@table` names.
The rows probed 2026-09-29 against SQL Server 2025, the KEYSET cap and FAST_FORWARD's among them.

ccopt low bits: 0x1 READ_ONLY, 0x2 SCROLL_LOCKS, 0x4 OPTIMISTIC (values), 0x8 OPTIMISTIC (rowversion).
A STATIC or FAST_FORWARD request with any of the last three is **Msg 16966** from `sp_cursoropen` at line 1, return status 1, a zero handle, the options echoed and a NULL row count.
The UPDT_IN_PLACE bit (0x4000) comes back on the effective ccopt beside whatever concurrency the cursor settles on; the other `0x1000`-series flag bits are stripped from both values.
On an **invalid statement**, the engine's error (e.g. Msg 208) plus **Msg 16945** (`The cursor was not declared.`, state 2, from the procedure called) are emitted, the handle comes back 0, the option values echo what was sent, and the return status is the engine error number; a statement that isn't one `SELECT` — a batch of several, an `UPDATE` — is **Msg 16938** in place of the engine's error.
`sp_cursorprepexec`'s failing statement is its errors then **Msg 8180** instead, returning 8180 with the preparation handle NULL and nothing prepared.
A statement that compiles and then **fails computing a row** has its shape sent first, by an open that reads its rows (a static one, an AUTO_FETCH) as by a fetch: COLMETADATA, the rows ahead of it, the error and a DONEINPROC with the error bit, after which a fetch returns 0 and an open adds Msg 16945 and returns the error's number (probed 2027-01-01 against SQL Server 2025).
An error that ends a batch — a conversion's, a domain error's, any under `XACT_ABORT` — ends the request with it: the open transaction is rolled back and only a DONEPROC with the error bit follows, no return status and no output parameter (`Simulation.SettleRowError`).
The next fetch starts from where the failing one did.
R2DBC's driver waits for that error bit, and hung on a failing fetch without it.
AUTO_FETCH with a row count of 0 fetches none, and with none sent 20.

**sp_cursorfetch**(@cursor, @fetchtype, @rownum, @nrows) — @rownum / @nrows are **input** for a data fetch: either sent ByRef on a fetch other than INFO is Msg 16902, state 5 for @rownum ahead of state 6 for @nrows, return status 1 (probed 2026-10-07 against SQL Server 2025).
Rows come back as an ordinary result set of up to @nrows rows, closed by a DONEINPROC counting them — under a COLMETADATA of no columns (count `0xFFFF`) when the RPC's fNoMetaData option asks, as SQL Server's OLE DB provider's fetches do, since it holds the open's metadata — each with the trailing ROWSTAT column — 1 for a fetched row, 2 for a keyset member deleted (or key-moved) out from under the cursor, which fills its buffer row with the zeroed-or-NULL values a T-SQL `FETCH` reports and doesn't end the fetch (probed 2026-09-29 against SQL Server 2025). fetchtype: 0x1 FIRST, 0x2 NEXT, 0x4 PREV, 0x8 LAST, 0x10 ABSOLUTE (@rownum), 0x20 RELATIVE (@rownum), 0x80 REFRESH, 0x100 INFO, 0x200 PREV_NOADJUST; 0x400 (SKIP_UPDT_CNCY) beside one of them changes nothing here, and any other combination is Msg 16902.
The buffer is a block of rows that goes where ODBC puts a rowset, whatever the cursor's type (probed 2027-01-01 against SQL Server 2025):

- LAST is the last @nrows rows, PREV the @nrows rows ahead of the buffer's first, and RELATIVE counts from that first row, where the engine cursor sits on the last.
- A block that would start ahead of the first row starts on it instead, and the fetch returns 2; but from a buffer already on the first row, or by an offset longer than the block, it is empty and the cursor stands ahead of the rows.
- PREV_NOADJUST takes the rows that are ahead and no others, so a block near the start is shorter; `mssql-jdbc` steps back with it.
- REFRESH reads the buffer's own rows again, whatever @nrows says, one that is gone coming back with ROWSTAT 2 from a dynamic cursor as from a keyset one, and the next fetch goes on from where the last of them stood; with no buffer, or on a fast-forward cursor, it is Msg 16902 state 45.
- @nrows of 0 moves ahead of the rows with FIRST and past them with LAST, and is Msg 16902 state 7 with any other.
- A forward-only cursor takes FIRST, which starts it over, and a RELATIVE within or past its buffer; a fast-forward one takes NEXT alone.

A **past-end** fetch returns an empty result set with return status 0.
A direction the cursor's type refuses is the T-SQL `FETCH`'s own Msg 16911 / 16925 at line 1, returning 0 with no result set.
A fetch leaves `@@ROWCOUNT` at the rows it sent and `@@FETCH_STATUS` at its last row's status (all probed 2026-10-16 against SQL Server 2025).
**INFO** writes no rows and reports the 1-based position of the last fetch buffer's first row (-1 for an empty one, 0 before any fetch) as @rownum and the cursor's own row count as @nrows, both OUT params.
An open returns only the parameters the client sent as output, which `mssql-jdbc` reads by position: one more, and it takes the scroll option for the row count.
An **invalid handle** → **Msg 16909** (`sp_cursorfetch: The cursor identifier value provided (<hex>) is not valid.`, state 1), return status 1.
Each fetch's RIDs are buffered on the ApiCursor for positioned DML.

**sp_cursor**(@cursor, @optype, @rownum, @table, @col=value…) — positioned DML against the last fetch buffer, @rownum 1-based into it. optype 0x1 UPDATE (named `@col` params become `SET [col] = @col`), 0x2 DELETE, 0x20 SETPOSITION (no DML, just repositions), and 0x4 INSERT, which needs no fetched row (named `@col` params become the new row's columns).
SETPOSITION goes beside an UPDATE or a DELETE, as `mssql-jdbc` sends them, and ABSOLUTE (0x40) too; any other combination is Msg 16902 or, for a misplaced ABSOLUTE, Msg 16904, and a write to a buffer row that is gone writes nothing without an error (probed 2027-01-01 against SQL Server 2025).
A positioned UPDATE or DELETE reports its row in two DONEINPROC tokens and an INSERT in one, each of current command `0x7D` (probed 2026-10-11 against SQL Server 2025: the OLE DB provider writes a linked server's INSERT, and an UPDATE without a WHERE, through these).
The first counts the row it found and the second what it wrote: a row gone sends one, counting 0, and a write that fails sends the first ahead of its error (probed 2026-10-20).
Empty buffer → **Msg 16931** (`There are no rows in the current fetch buffer.`) + Msg 3621; @rownum past the buffer → **Msg 16930** (`The requested row is not in the fetch buffer.`) + Msg 3621; in both the return status is the primary Msg number.
An UPDATE or DELETE through a read-only cursor is **Msg 16929** state 2 from `sp_cursor`, ahead of the buffer checks, and an empty `@table` names the cursor's own table (probed 2026-10-16 against SQL Server 2025).
A DML enforcement failure surfaces the engine error and returns its number, ending the call as a write: Msg 3621 follows it, and a `TRY` catching it gets its count of 0 (probed 2026-10-20).

**sp_cursorprepexec**(@prep OUT, @cursor OUT, @paramdef, @stmt, @scrollopt IN/OUT, @ccopt IN/OUT, @rowcount OUT, params…) — prepares (stores statement + declaration-parsed parameter names in a per-session handle map) and opens in one call, returning both handles; the parameterized statement's bindings are the trailing params.
**sp_cursorexecute**(@prep, @cursor OUT, @scrollopt IN/OUT, @ccopt IN/OUT, @rowcount OUT, params…) re-opens the stored statement with fresh param values, yielding a **new** cursor handle (probe-confirmed).
**sp_cursorprepare**(@handle OUTPUT, @params, @stmt, @options [, @scrollopt [, @ccopt]]) / **sp_cursorunprepare** store / drop without executing (miss → Msg 8179), the two options echoed when sent ByRef (probed 2026-10-07 against SQL Server 2025).
Prepared-cursor parameter values are frozen at open onto the ApiCursor and re-applied to every fetch batch, since a keyset / dynamic cursor re-runs its SELECT per fetch.

**sp_cursorclose**(@cursor) — closes + unbinds, return status 0.
Double-close or invalid handle → **Msg 16909** (state 1), return status 1.

**Accept-and-ignore / divergences (documented, not byte-identical):**

- **sp_cursoroption**: CURSOR_NAME (2) registers the cursor under the name, which T-SQL then reaches it by (`FETCH NEXT FROM name`, `CURSOR_STATUS`), though `sys.dm_exec_cursors` keeps reporting no name; TEXTPTR_ONLY (1) and TEXTDATA (3) check that their column number names a `text` / `ntext` / `image` column (else Msg 16926) and are otherwise discarded, where real then sends that column as a text pointer (`varbinary`, NULL in the probe); SCROLLOPT, CCOPT and ROWCOUNT (4 – 6) refuse every value probed, with Msg 16902 states 12 – 14, and any other code is state 15 (probed 2026-10-16 against SQL Server 2025).
- **Concurrency control is not wired for the API path.** ccopt SCROLL_LOCKS / OPTIMISTIC keep the cursor updatable and echo in the OUT ccopt, but no scroll locks are held and **no optimistic conflict is raised** — probe-confirmed the real API cursor did **not** surface a conflict even with a second connection modifying a buffered row (unlike the T-SQL `OPTIMISTIC` cursor, which raises the Msg 16947 chain).
  The positioned DML uses the default relocate-and-rewrite.
- **Handle values** are a simple per-session counter, not the real server's descriptor-derived integers (opaque to the client).
- **FAST_FORWARD** reads live rows over a navigable shape and settles them at OPEN over a sort, a row limit or a non-navigable one, as the T-SQL `FAST_FORWARD` does — see [`cursors.md`](cursors.md#fast_forward).
- **sp_cursor @rownum = 0** (real: "apply to every buffered row" batch update) is not modeled — only 1-based single-row positioned DML.
- **REFRESH fetchtype (0x80)** maps to a plain re-fetch rather than an in-place buffer refresh.

### The procedures as `EXEC` text

`Simulation.ApiCursorProcs.cs` runs the nine procedures written as `EXEC` text, where each was Msg 2812, through the same operations, so their handles, result sets, errors and return statuses are the RPC form's (probed 2026-10-16 against SQL Server 2025).
What only the text form meets is the check of its arguments, which real makes as the extended procedure reads them: a handle argument that isn't an `int` variable marked `OUTPUT` is Msg 16902 state 16 (`'cursor'` / `'prepared handle'`), an option of another type than `int` — a `0x…` literal included — state 20 for `scrollopt` and 25 for `ccopt` and `rowcount`, an empty or non-string statement state 18, and too few arguments Msg 16903 at a state per procedure (29 `sp_cursoropen` / `sp_cursorprepexec`, 5 `sp_cursorprepare` / `sp_cursorexecute`, 4 `sp_cursoroption`, 6 or 7 `sp_cursor`, 1 `sp_cursorfetch` / `sp_cursorclose`).
An open takes exactly one scroll type and one concurrency, with only the flags it knows past them: anything else is state 24 for `scrollopt` (AUTO_CLOSE, 0x4000, included) and 26 for `ccopt`.
`sp_cursorfetch` takes `@fetchtype` from the six directions and INFO (3, 64 and the like are state 4, REFRESH state 45), `@nrows` 20 when left out and a negative one state 7, and INFO only with both `@rownum` and `@nrows` as `OUTPUT` variables; `sp_cursor` takes one operation (state 33), SETPOSITION alone with no table (Msg 16914), a NULL table state 36 and a value without a column name Msg 16936; `sp_cursorprepare` takes `@options` only as 1 (else Msg 214 state 3) and sends the statement's columns as an empty result set, its check drawing no cursor handle.
Without PARAMETERIZED_STMT `sp_cursoropen` ignores its definitions and values, so a statement naming a parameter fails to declare it (Msg 137 then 16945); `sp_cursorprepexec` refuses definitions without it (state 50), and values to a statement declaring no parameters are Msg 8146.
An error any of them raises ends only the call: the caller's batch goes on and `@@ROWCOUNT` stays as the statement before left it.
`sp_unprepare` and `sp_cursorunprepare` each release the other's handles.

**Not modeled yet**: a statement that is an `EXEC` of a procedure with a single `SELECT`, which real opens a cursor over, fails here with Msg 156 then 16945; real's refusal of one with several (Msg 16937, raised from inside the procedure) isn't modeled either.

**The scrollopt flags past the type** (`Simulation.OpenApiCursor`, all probed 2026-10-06 against SQL Server 2025):

- **PARAMETERIZED_STMT (0x1000)** on an `sp_cursoropen` carrying no parameter definition is **Msg 16902** state 22 (`sp_cursoropen: The value of the parameter 'scrollopt' is invalid.`), return status 1, a zero handle, both options echoed as sent and the row count as sent; an `sp_cursorprepexec` carrying definitions without it is state 50, with a zero handle and row count and nothing prepared (probed 2026-10-16).
- **AUTO_FETCH (0x2000)** fetches the first rows with the open, in its result set — as many as the `@rowcount` sent, else 20 — and returns how many it fetched as `@rowcount`, whatever the cursor's type (a DYNAMIC cursor's included).
- **ccopt's CHECK_ACCEPTED_OPTS (0x10000)** with its `*_ACCEPTABLE` bits refuses nothing, so it is stripped: an OPTIMISTIC request with only READ_ONLY acceptable opens OPTIMISTIC, and a SCROLL_LOCKS or OPTIMISTIC request over a `DISTINCT`, converted to READ_ONLY, opens with only its own concurrency acceptable or none (probed 2026-10-06 and 2026-10-17 against SQL Server 2025).
- **CHECK_ACCEPTED_TYPES (0x8000)** accepts the open only when the type the cursor settled on carries its `*_ACCEPTABLE` bit (its type bit shifted 16: KEYSET 0x10000, DYNAMIC 0x20000, FORWARD_ONLY 0x40000, STATIC 0x80000, FAST_FORWARD 0x100000) — a KEYSET request over a `DISTINCT` needs STATIC acceptable — else it is **Msg 16955** (`Could not create an acceptable cursor.`) and Msg 16945, both state 2, return status 16955, a zero handle, the options echoed and a zero row count.

## Bulk load (SqlBulkCopy)

`SqlBulkCopy.WriteToServer` runs a three-message handshake per batch, all probed against SQL Server 2025 + SqlClient 6.0.2 / 7.0.2.
`TdsSession.BulkLoad.cs` + `TdsBulkLoadReader.cs` (wire) and `Simulation.BulkLoad.cs` (engine) implement it.

1. **Metadata pre-batch** (SQLBatch) — once per `WriteToServer`.
   SqlClient 6.x sends `select @@trancount; SET FMTONLY ON select * from [dest] SET FMTONLY OFF exec ..sp_tablecollations_100 N'[dest]'`; SqlClient 7.x wraps a bigger version that reads the ordered column list from `.[sys].[all_columns]` via `sp_executesql`, then `SET FMTONLY ON; EXEC(N'SELECT '+@cols+' FROM [dest]'); SET FMTONLY OFF; EXEC ..sp_tablecollations_100 …`.
   SqlClient 8.0 goes back to the 6.x form for a load that maps every column by name, and keeps the catalog's for the rest.
   This drove four cross-cutting engine fixes: **FMTONLY is session state** (`SimulatedDbConnection.FmtOnly`) — while ON nothing runs and queries answer their columns ([`session-options.md`](session-options.md#set-fmtonly-on)), each suppressed `INSERT` / `UPDATE` / `DELETE` / `MERGE` / `SELECT … INTO` closing with a DONE counting 0 even under `NOCOUNT`, and one with an `OUTPUT` clause with its empty result set (probed 2026-09-28); **leading-empty-segment names** (`..sp_tablecollations_100`, `FROM .[sys].[all_columns]`) drop their omitted db/schema positions in `BatchContext.ParseObjectName` and the FROM-source dispatch; **`sp_tablecollations_100`** is a modeled system proc returning `colid / name / tds_collation binary(5) / collation` per column (the 5-byte TDS collation from `TdsCollationCodec`, NULL for non-string columns); and **bare `SELECT TOP n *`** parses (the count is a single operand via `Expression.ParsePrimary`, so `TOP 1 *` no longer folds into `1 * …`).
2. **`INSERT BULK` statement** (SQLBatch) — `insert bulk [schema].[table] ([col] Type [COLLATE c], …) [WITH (opt, …)]`.
   It runs as any batch does, its `BulkLoadRequest` telling the engine it is only announced: the statement is checked, a bare DONE answers it (SqlClient reads it before streaming), and the session keeps its text.
   Anything but the rows coming next is **Msg 4022**, the request itself unread, and a transaction-manager request ends the session with Msg 4014 (probed 2026-12-26 against SQL Server 2025).
   One `INSERT BULK` per `BatchSize` chunk (BatchSize 2 over 5 rows → three statements), the metadata pre-batch only once.
   A view is a target too (`Simulation.ViewBulkLoad`): the columns listed say which table takes the rows as an `INSERT`'s do, its `CHECK OPTION` holds whatever the options, a partitioned view is Msg 4437, and a computed column in the list Msg 271; `sp_tablecollations_100` lists a view's columns and answers nothing for a synonym (probed 2026-12-28 against SQL Server 2025).
3. **BulkLoadBCP data packet** (type 7) — COLMETADATA + ROW tokens + DONE, the same wire encoding results use, decoded by `TdsBulkLoadReader`.
   The session runs the `INSERT BULK` again with them, a statement like any other (`Simulation.RunInsertBulkStatement`), so a KILL, a timeout, `XACT_ABORT`, `@@ROWCOUNT` and the transaction are the dispatch loop's; written outside it, a killed load left half its rows and a timed-out one committed them all once whatever it waited for was gone.
   Wire-decode notes: SqlClient sends **FIXEDLENTYPE tokens** (INT4TYPE `0x38`, etc.) with raw un-prefixed values for NOT NULL columns and the nullable variants for nullable columns; **numeric/decimal values carry a fixed sign + 16-byte mantissa** (17 value bytes) behind a length byte that only flags NULL — the precision-implied width the byte reports is ignored.
   **Legacy `text` / `ntext` / `image` destination columns decode**: the COLMETADATA TYPE_INFO is the LONGLEN form (4-byte max size, the 5-byte collation for the string pair, then a two-byte zero-part TableName field SqlClient always sends in a client value stream — no source-table identity), and the ROW value is the in-band text-pointer form (1-byte pointer length, `0` = NULL; else a 16-byte pointer + 8-byte timestamp placeholder — SqlClient fills both with `0xFF` — a 4-byte data length, then the data).
   Cleartext-probed against SqlClient 7.0.2.
   Oracle: `BulkCopyTests.LegacyLobColumns_TextNtextImage_InsertAndRoundTrip`.

**Options matrix** (probed → modeled):

| Option | Real behavior | Simulator |
|---|---|---|
| default (no options) | CHECK / FK not enforced; both left `is_not_trusted = 1` | matches — enforcement skipped, trust flipped on success via the existing plumbing |
| `CheckConstraints` | CHECK / FK enforce (Msg 547); trust unchanged | matches |
| PK / UNIQUE | always enforce, even default (Msg 2627 / 2601) | matches |
| NOT NULL | always enforces (Msg 515) | matches |
| a string or binary longer than its column, trailing spaces included | Msg 4815 (`Received an invalid column length from the bcp client for colid N.`), the transaction gone (probed 2026-12-27) | matches |
| triggers | AFTER triggers do **not** fire by default | matches |
| `FireTriggers` | AFTER triggers fire (INSERTED populated) | matches |
| `FireTriggers` + INSTEAD OF trigger | the trigger takes the rows, the table none | modeled as `BULK INSERT` probes it, which shares the engine (see [`bulk-and-adhoc.md`](bulk-and-adhoc.md#row-errors-batches-and-transactions)) |
| KeepIdentity | expressed by the **identity column's presence in the column list**, not a WITH option; source values kept, seed advances past the max | matches (via IDENTITY_INSERT-style `ObserveExplicit`) |
| no KeepIdentity | identity column omitted from the list; server generates | matches; `SCOPE_IDENTITY()` reads the last generated value, as after `BULK INSERT` |
| `KeepNulls` off | a NULL supplied for a defaulted column takes the DEFAULT | matches |
| `KeepNulls` on | NULL stored as NULL; omitted columns still take their DEFAULT | matches |
| computed / rowversion | client never sends them; server computes / stamps | matches (shared INSERT machinery) |
| a period column in the list | Msg 13536 as the load is announced (seen 2026-12-28) | matches |
| `json` column | sent as `varchar(max)` of no collation, in UTF-8 | matches |
| the load's DONE | command `0xF0`, which SqlClient's statistics count as no insert, the announcement's the batch's own (captured 2026-12-28) | matches |
| external `SqlTransaction` | rollback undoes the bulk rows | matches |
| `BatchSize > 0` | one `INSERT BULK` round per batch, each committing separately | matches |
| no `TableLock` | OBJECT IX, never escalated, and each row's X | matches |
| `TableLock` | the whole table to the transaction's end: BU in a heap without an index, which other loads share; Sch-M where a nonclustered index is kept up beside a heap, or the clustered one is empty; else X (probed 2026-12-26 against SQL Server 2025) | matches (`BatchContext.AcquireBulkLoadLock`, `BULK INSERT`'s `TABLOCK` too), its rows locked one by one below where real locks pages |
| `ORDER` / `ROWS_PER_BATCH` | storage-organization decorations | accepted and ignored |
| INSERT permission; ALTER to keep identity values or pass over constraints or triggers | as `BULK INSERT` documents it, unprobed | Msg 229; Msg 1088 |

**Divergences / not modeled:** client-side validations (string truncation, NULL into a DataTable NOT-NULL column) throw in SqlClient before any bytes hit the wire, so the server never sees them.
ANSI (`varchar`) bulk values decode like RPC params in the code page of the collation they are sent under (`TdsCollationCodec.EncodingFor`), eleven collations' values comparing whole with real's by parameter, table-valued parameter, bulk load and output on 2026-12-27.
`INSERT BULK` into a temp table / view isn't exercised.
The shared column decoder handles the scalar + MAX-LOB + `xml` + legacy-LOB set plus `sql_variant` / CLR-UDT columns; `sql_variant` / spatial / `hierarchyid` bulk destinations aren't separately exercised (they decode through the shared path but no `BulkCopyTests` case drives them).
A **NOT NULL** fixed-width bulk destination arrives as the FIXEDLENTYPE token with an unprefixed value, the read mirror of the result-column rule, so the legacy-scaled families (`money`, `datetime`, `smalldatetime`) each decode through their own fixed-width arm — `BulkCopyTests.NotNullFixedWidthColumns_DecodeFromTheFixedLenForm` drives them, the nullable sibling test drives the N-variants.
An `xml` **TVP** column is the only route to the decoder's XML arm: a bulk-copy `xml` destination travels as the MAX-string form instead.

## Client value decode (`TdsWireValue` + `TdsColumnDecoder`)

Client-authored values reach the endpoint in two framings — as **RPC parameters** (`TdsRpc.cs`, one TYPE_INFO-plus-value per parameter, yielding a `DbType`/`object` carrier the ADO layer binds) and as **columns inside a bulk-load / TVP row** (`TdsColumnDecoder`, COLMETADATA read once then many rows, yielding a `SqlValue` the engine coerces).
These were two parallel TYPE_INFO→value implementations; they share one decode home:

- **`TdsWireValue`** owns the framing-independent core: the low-level primitives (`ReadPlp`, `ScaledUnitsToTicks`, `AssembleLittleEndian`, `ReadThreeByteInt`, `TimeValueBytes`, `ReadCollationUtf8`, `Epoch1900`) and the two **self-describing** value decoders — the `sql_variant` body (`ReadVariantBody`, the read mirror of `TdsTypeCodec.BuildVariantBody`) and the CLR-UDT value builder (`BuildUdtValue`: OrdPath bytes for `hierarchyid`, spatial WKB → WKT for `geography` / `geometry`, Msg 8064 / 8023 on unknown-type / invalid-bytes).
  Because these bodies carry their own type, they decode identically in either framing.
- **`TdsColumnDecoder`** is the single COLMETADATA-shaped value-decode home (bulk + TVP).
  `TdsRpc.cs` keeps only its per-parameter framing and delegates the shared pieces to `TdsWireValue`.
- **Genuinely per-framing wire differences stay separate** (not forced into one function): RPC parameters carry a decimal at its precision-implied width, while the bulk / TVP column stream always sends a fixed 17-byte (sign + 16) decimal behind a NULL-only length byte; RPC uses nullable-variant tokens throughout, the column stream uses FIXEDLENTYPE tokens with raw un-prefixed values for NOT NULL columns.
  Each framing keeps its own scalar switch over these; only the self-describing decoders and primitives are shared.

Unifying the two surfaces is what let `sql_variant` and CLR-UDT **columns** decode inside a TVP and `text` / `ntext` / `image` **columns** decode inside a `SqlBulkCopy` stream — each closed against a cleartext capture of what SqlClient actually sends (see [TVP parameters](#tvp-parameters-sqldbtypestructured) and [Bulk load](#bulk-load-sqlbulkcopy)).

## TVP parameters (`SqlDbType.Structured`)

A `SqlDbType.Structured` parameter arrives as RPC parameter TYPE_INFO `0xF3` (MS-TDS §2.2.5.5.5), decoded by `TdsTableValuedParameterReader` and bound by the class that binds an in-process one, whose rules are in [`table-valued-parameters.md`](table-valued-parameters.md#a-clients-parameter).
Probed against SQL Server 2025 + SqlClient 7.0.

- **Wire form** (after the 0xF3 token): the type's name in three B_VARCHARs, all empty where the client leaves the type to the procedure; a `USHORT` column count, `0xFFFF` for a NULL table, then per column UserType `ULONG` / Flags `USHORT` / TYPE_INFO / ColName B_VARCHAR; optional metadata; a `0x00`; a `0x01` token per row with its values; a final `0x00`.
  A NULL table has no columns but both of the `0x00` tokens: a reader that stops at the count takes them for the next parameter and loses the connection.
  Flag `0x200` marks a column left to the server's default, whose values no row carries.
  TVP_ORDER_UNIQUE (`0x10`), which a `SqlMetaData` with a sort order or `isUnique` sends, is read and set aside, since real takes rows that contradict it; TVP_COLUMN_ORDERING (`0x11`) is refused, for want of a client that sends it.
  **Column metadata + per-value decode are the shared `TdsColumnDecoder`** (the single client-value decode home — same FIXEDLENTYPE-for-NOT-NULL and 17-byte decimal quirks; `nvarchar(N)` columns arrive as maxlen `0xFFFF` with PLP values), which routes `sql_variant` and CLR-UDT columns through the same self-describing decoders the RPC parameter path uses (`TdsWireValue` — see [Client value decode](#client-value-decode-tdswirevalue--tdscolumndecoder)).
- **Sources**: `DataTable`, `IEnumerable<SqlDataRecord>` and `DbDataReader` (a `SqlDataReader` from a second connection), all of which SqlClient sends in this one form, for `CommandType.StoredProcedure` (the procedure's own RPC) and `CommandType.Text` (`sp_executesql`) alike.
- **A `sql_variant` in a row is as wide as its value**: a `SqlDataRecord` sends an exact numeric in as few bytes as its precision needs, where a parameter always takes 16 (captured 2026-12-28), so `ReadVariantBody` goes by the value's own length.
  A time past its day is Msg 8043, and a string sent under the invariant culture or one without a locale id Msg 4012, as on real, which also refuses a handful of newer locale ids the simulator takes.
- **`sql_variant` / UDT columns** decode: a `sql_variant` TVP column arrives as `0x62` + a 4-byte max length with a 4-byte-total-length (0 = NULL) self-describing body value; a `hierarchyid` / `geography` / `geometry` column arrives as `0xF0` + three B_VARCHARs (db / schema / type) with a PLP value — **the same wire forms the matching RPC parameters carry** (cleartext-probed inside TVP_COLMETADATA / TVP_ROW against SQL Server 2025 + SqlClient 7.0.2), so unification made them decode for near-free.
  Oracle: `TvpVariantUdtColumnTests`.
  A LOB-backed TVP column (`geography` / `geometry`, like `nvarchar(max)`) round-trips through both the `sp_executesql` text path (the parameter is a batch table variable) **and** a **stored-procedure READONLY parameter** — the proc-parameter copy re-homes off-row values into the parameter's own heap (see [`table-valued-parameters.md`](table-valued-parameters.md)); `TvpVariantUdtColumnTests.LobBackedColumns_ThroughProcReadonlyParameter_RoundTrip` covers the proc route.

## CLR-UDT / sql_variant parameters

RPC parameter TYPE_INFO `0xF0` (CLR UDT) and `0x62` (`sql_variant`) decode straight into the engine's internal representations and bind by riding a **pre-built `SqlValue` on the parameter** — a fourth `SimulatedDbParameter.Value` carrier shape the variable-seed path (`BatchContext`) and the direct-proc argument binder both recognize alongside the DbType path, since no `DbType` expresses `hierarchyid` / spatial / `sql_variant`.
Both the `sp_executesql` text path (ProcID 10, the value as its own parameter) and direct proc RPC (`CommandType.StoredProcedure`, binds by name) work.
The RPC framing lives in `TdsRpc.cs` (`DecodeClrUdt` / `DecodeSqlVariant`); the self-describing value decoders themselves (`ReadVariantBody`, the UDT value builder) live in `TdsWireValue` and are shared with the TVP / bulk column decoder — see [Client value decode](#client-value-decode-tdswirevalue--tdscolumndecoder).
Probed against SQL Server 2025 + SqlClient 7.0.2.

- **CLR UDT (`0xF0`)** — the client UDT_INFO is **three B_VARCHARs** (db / schema / type, as many as `SqlParameter.UdtTypeName` gives) with **neither** the leading `USHORT` max byte size **nor** the assembly-qualified name the server's COLMETADATA form carries — a shorter shape than the write side.
  The value is PLP: OrdPath bytes for `hierarchyid` (stored verbatim via `SqlValue.FromHierarchyIdBytes`), the UDT serialization for `geography` / `geometry` (decoded to the parsed instance via `SpatialBinaryCodec.TryDecode`).
  NULL is the PLP `0xFF…` sentinel.
  Type name resolves case-insensitively.
  A **registered assembly's type** is found by as much of its name as the client gives, a schema left out searched for as T-SQL does, and its bytes are its own serialized form: bytes it can't read are Msg 8023 state 1, and an unknown name Msg 8064 naming what was sent (compared 2026-12-28 with SQL Server 2025).
  SqlClient serializes a typed `SqlGeography` / `SqlHierarchyId` **or** a raw `byte[]` value to the identical wire form.
  Errors: an unrecognized type name → **Msg 8064** (`Parameter N ([<current-db>].[].[<type>]): The CLR type does not exist or you do not have permissions to access it.` — the server substitutes the current database for the client's empty db segment); spatial bytes the WKB decoder can't model → **Msg 8023** (`… not a valid instance of data type geography …`, at bind).
  Invalid `hierarchyid` bytes are **stored verbatim and fail only at use** (Msg 6522 when `.ToString()` / a method runs) — matching real, which likewise accepts the bytes at bind.
- **`sql_variant` (`0x62`)** — TYPE_INFO is a 4-byte max length (ignored); the value is a 4-byte total length (**0 = NULL**) then the MS-TDS §2.2.5.5.3 body (base-type token + property-byte count + property bytes + inner value), the read mirror of `TdsTypeCodec.BuildVariantBody`, decoded into the inner `SqlValue` and wrapped by `SqlValue.FromVariant` so `SQL_VARIANT_PROPERTY(@p,'BaseType')` reports the sent type.
  SqlClient's per-CLR-type base-type choices (probe-confirmed): `int`/`bigint`/`smallint`/`tinyint`/`bit` direct; `decimal` → `numeric(38, 2)` (base token `0x6C`); `float`/`real` direct; **both `string` and `SqlString` → `nvarchar`** (varchar is not sent as a variant); `DateTime` → `datetime`; `Guid` → `uniqueidentifier`; `SqlMoney` → `money`; `byte[]` → `varbinary`; `TimeSpan` → `time(7)`.
  (SqlClient 7.0.2 mis-serializes a `DateOnly` variant — the stream truncates client-side before the server sees it; not a server concern.)
  `DateTimeOffset` → `datetimeoffset`, which is the one base type SqlClient sends that its CLR-type table doesn't reach through some other value.
  The **body reader and writer are pinned against each other over every base type** by `SqlVariantBodyRoundTripTests` (Tests.Internal), which is what covers the arms SqlClient never writes — `smalldatetime`, `datetime2` and `varchar` all have legal wire forms another driver can send while SqlClient picks a different base type for the same CLR value.
  The blank-padded types are **their own base types both ways**: `char` (`0xAF`) / `nchar` (`0xEF`) / `binary` (`0xAD`) are written and read as declared rather than collapsed into the varying spelling, matching what real reports back from `SQL_VARIANT_PROPERTY(…, 'BaseType')`.
- **Output direction ships** (probe-captured RETURNVALUE shapes, SQL Server 2025 + SqlClient 7.0.2): a `sql_variant` output parameter's RETURNVALUE TYPE_INFO is `0x62` + ULONG max length (8009) with the same 4-byte-total-length + self-describing-body value a variant result column carries; a CLR-UDT output parameter's TYPE_INFO is the **COLMETADATA-shaped** UDT_INFO (USHORT max byte size — 892 for `hierarchyid`, `0xFFFF` for spatial — then db / schema / type B_VARCHARs and the US_VARCHAR assembly-qualified name; richer than the three-B_VARCHAR client request form) with a PLP value, PLP NULL for NULL.
  Real fills the db segment with the current database; the simulator reuses the column writers verbatim (empty db segment — SqlClient reads both).
  The engine value reaches the writer via `SimulatedDbParameter.OutputSqlValue`, an internal side-channel stamped at end-of-batch write-back alongside the CLR `Value` conversion, because the CLR object alone no longer carries the declared type, the variant's inner type or the UDT kind; `TdsSession.Rpc.WriteOutputReturnValues` writes it.
  **Variant decimal bodies are always 1 sign byte + a 16-byte magnitude** regardless of precision (probe-captured in both a result column and a RETURNVALUE): SqlClient's row-value reader tolerates a narrower magnitude but its RETURNVALUE reader reads the fixed 17 data bytes and desyncs on anything shorter — `BuildVariantDecimal` writes the fixed form.
  (**TVP columns** of UDT / `sql_variant` type also decode — the RPC decoders and the column decoder share `TdsWireValue`; see [TVP parameters](#tvp-parameters-sqldbtypestructured).)
  A `sql_variant` parameter written into a column of another type (`insert … (tinyint_col) values (@variant)`) is **Msg 257** whatever its inner value, as on real (probed 2026-10-07 against SQL Server 2025).
  Oracles: `UdtRpcParameterTests`, `SqlVariantRpcParameterTests`, `SqlVariantWireTests` (Tests.SqlClient), using the real `Microsoft.SqlServer.Types` package for typed `SqlGeography` / `SqlHierarchyId` construction (works headless on Linux; `SqlGeometry.STGeomFromText` does **not** — geometry is built from raw WKB bytes).

## Transaction Manager requests

`SqlTransaction` uses TM requests (packet type 14), not SQL text.
Begin (5) opens a transaction at the wire isolation byte's level (`SimulatedDbConnection.StartTransaction`), or nests one level into the transaction already open — silently, with no ENVCHANGE — the requested level applying to the session either way and outliving the transaction.
Commit (7) ends one nesting level and rollback (8) the whole transaction; with nothing open, commit is Msg 3902 at state 3 and rollback Msg 3903 at state 2, whether it was never begun or the engine or SQL text ended it since, and neither opens anything (probed 2026-09-28 against SQL Server 2025 with a raw TDS client).
**`fBeginXact` (bit 0 of the trailing flags byte on commit / rollback, followed by the new transaction's isolation byte and name)**: the client asks the server to open a fresh transaction immediately after ending the current one — how ODBC's autocommit-off mode holds `@@TRANCOUNT` at 1 continuously (probe-confirmed; `IMPLICIT_TRANSACTIONS` stays off). The response then carries the end ENVCHANGE, a begin ENVCHANGE for the follow-on transaction, then DONE. Native DB-Library / ODBC drivers and SQLAlchemy (via pyodbc) depend on this; SqlClient begins each transaction explicitly, so it never sets the flag.
`SqlTransaction.Save(name)` (9) and `Rollback(name)` share the transaction object's savepoint handling (`SimulatedDbTransaction.SetSavepointByName` / `RollbackByName`): a name past 32 characters is Msg 103 at state 30, and a rollback to a savepoint keeps the transaction alive, so no transaction ENVCHANGE is emitted (fBeginXact isn't meaningful there).
Get-DTC-address (0) and promote (6), which a client sends to enlist a second connection in one `System.Transactions` transaction, answer with an address and a token in real's form (captured 2026-12-28 against SQL Server 2025), after which .NET on Linux says itself that it has no coordinator; the promoted transaction reads as a distributed one (`sys.dm_tran_active_transactions.transaction_type` 4) and ends as it would have.
**Not modeled yet**: propagate (1), by which another coordinator's transaction reaches the server — a real server's four-part write inside its own `BEGIN TRAN` through a linked server to the simulator — answers as an unsupported request.
**Names in TM requests are B_VARBYTE** — the length prefix counts UTF-16 *bytes*, unlike the char-counted B_VARCHAR elsewhere (SqlClient writes `name.Length * 2`); misreading it as B_VARCHAR overruns the payload on every savepoint call.

**Every transaction the session begins or ends is announced**, however it happened — SQL text, an implicit transaction, a TM request, a procedure's or trigger's `ROLLBACK`, or the engine (an `XACT_ABORT` error, a string-conversion failure, a doomed transaction's Msg 3998, a deadlock victim, a lock timeout under `XACT_ABORT`, a SNAPSHOT update conflict, a DDL trigger's rollback) — and a nested level never is (probed 2026-09-28 against SQL Server 2025 with a raw TDS client).
Begin is ENVCHANGE type 8 with the descriptor in the new-value field; commit and rollback are types 9 / 10 **carrying the ending transaction's 8-byte descriptor in the old-value field**. The old stunted 3-byte form (type + two empty values) desynced ODBC Driver 18's manual-commit mode ("Protocol error in TDS stream"), which pairs the descriptor across begin/end.
The descriptor is the transaction's own id, unique across the server's sessions as real's is; the client echoes it in ALL_HEADERS, which the listener ignores — the session connection *is* the transaction scope.
The engine records each event on `SimulatedDbConnection.TransactionEvents` (null in process), and `TdsSession.WriteTransactionEnvChanges` writes them ahead of the DONE of the statement that caused them: a rollback an error caused follows that error, as real's does, while a `ROLLBACK` statement's precedes the error its trigger or procedure then raises.
A manual-commit driver reads the rollback ENVCHANGE as "open the next one", which is why `@@TRANCOUNT` reads **1** on the statement after an abort over ODBC where the same session over sqlcmd reads 0.
Oracles: `TransactionEnvChangeTests` and `TransactionManagerFBeginXactTests` (Tests.Internal).

## Type wire codec

Nullable wire variants throughout (INTN 0x26, BITN 0x68, FLTN 0x6D, MONEYN 0x6E, DATETIMN 0x6F, DECIMALN 0x6A, GUIDN 0x24) — legal for non-nullable data.
**DATETIMN carries two types**, told apart by declared length: 4 bytes is `smalldatetime`, 8 is `datetime`.
The 4-byte form binds a pre-built `SqlValue` rather than a CLR `DateTime` plus `DbType.DateTime`, since no `DbType` names `smalldatetime` and the difference is observable — storing such a parameter into a `sql_variant` column keeps `smalldatetime` as the base type on real, where a widened `datetime` reports the wrong one (probe-confirmed 2026-07-30).
That is the same pre-built-value channel the CLR-UDT and `sql_variant` RPC parameters take.
The user type is 0 but for the few types the flags bullet below names.
Specifics:

- **Nullability (fNullable)**: `SimulatedQueryResult.ColumnNullability` drives the per-column flag (first flags byte 0x09 nullable / 0x08 not).
  It's populated by the SELECT projection — the FROM-less shape (`BuildSynthesizedSqlRow`) and every FROM shape however many sources it joins (`BuildSqlProjection`) — via the same `Expression.ResultIsNullable` inference SELECT INTO uses, and a set operation combines its branches' answers (`CombinedNullability`: UNION nullable when either branch is, INTERSECT when both are, EXCEPT as the left branch is — probed 2026-09-24); a DML statement's client `OUTPUT` clause infers its own the same way ([`dml.md`](dml.md#update--delete)); every other producer leaves it null = claim all-nullable.
  A join reads each source against a **per-source NULL-fill map** (`Selection.Execution.cs`'s `NullFilledSources`, mirroring the fold the executor runs): LEFT and OUTER APPLY NULL-fill the right operand, RIGHT the left spine, FULL both, and a parenthesized join group recurses.
  So an INNER join preserves both operands' base nullability while an outer join's NULL-filled side reads nullable however its base column is declared — probe-confirmed against SQL Server 2025 through `sys.dm_exec_describe_first_result_set`, and the same map is what keeps a `SELECT … INTO` from declaring a NULL-extended destination column NOT NULL.
  A GROUP BY that spells any grouping-set form (`ROLLUP` / `CUBE` / `GROUPING SETS` / `WITH ROLLUP` / `WITH CUBE`) makes **every** column reference nullable, even one present in every set — real's rule, probed 2026-09-23 — since a rolled-up row carries the grouped-away column NULL (`FromClause.GroupingSetsWritten`).
  A view's and an inline TVF's `sys.columns` rows read the same inference, so their metadata and a direct read of their body agree.
  **The inference's rule set is documented on `Expression.ResultIsNullable` itself**, and pinned by `ResultNullabilityTests` (the exhaustive matrix, read off the SELECT INTO surface) plus `ColumnNullabilityWireTests` (the wire flag, one pin per cluster).
  Structurally, a direct ref preserves the base column's declaration, a non-NULL literal is NOT NULL, and a parenthesization / `COLLATE` / `AS alias` passes its operand's answer through.
  Per built-in it is an idiosyncratic probed table with no rule behind it: `CEILING` / `FLOOR` / `ROUND` / `SIGN` / `RADIANS` / `GREATEST` / `LEAST` / the six `…FROMPARTS` propagate their arguments' nullability; `PI` / the `GETDATE` family / `CONCAT` / `ROWCOUNT_BIG` / `MIN_ACTIVE_ROWVERSION` / `CURRENT_REQUEST_ID` / `APPLOCK_TEST` and every `@@`-constant but `@@IDENTITY` are unconditionally NOT NULL; everything else claims nullable, including the near neighbours (`ABS`, `POWER`, `RAND`, `NEWID`, every date and string scalar, `CAST` / `CONVERT`, every aggregate).
  Arithmetic `+ - * / %` claims nullable even over two NOT NULL operands, while the bitwise operators and both concatenation spellings (`+` over strings / binaries, `||`) propagate.
  The CASE family (`CASE` / `IIF` / `COALESCE` / `NULLIF`) is the OR over its arms *after* real's constant fold, which drops an arm whose condition folds FALSE and truncates at one that folds TRUE.
  A surviving arm — and every `GREATEST` / `LEAST` argument — then answers for the conversion the arm unification put on it, reading nullable whenever that conversion could alter the value (`SqlType.ConversionPreservesEveryValue`): `COALESCE(<decimal(9, 2) col>, 0)` is nullable because the unification narrows to the column's own width (the literal's *value* is one digit wide) and then converts the literal from its declared `int`, whose ten integral digits don't fit the column's seven, while `COALESCE(<decimal(9, 2) col>, 0.0)` and `COALESCE(<decimal(9, 2) col>, <int col>)` — the latter widening the result to `decimal(12, 2)` — are NOT NULL.
  Loss, not failure, is what the test asks: `decimal` → `float` and `datetime` → `datetime2` can't raise and both read nullable, because a scaled decimal has no exact binary form and `datetime`'s 1/300-second grid lands on no tick grid, where `decimal(9, 0)` → `float` (nine integral digits inside float's 2^53) and `smalldatetime` → `datetime` (a whole minute is a multiple of 1/300 s) are NOT NULL.
  `date` → `datetime` / `smalldatetime` is nullable on range alone (they start in 1753 / 1900).
  Set operators and a VALUES constructor unify the same way and do *not* carry the rule, and `ISNULL` takes argument one's type outright so nothing converts there — both probe-confirmed.
  A NOT NULL claim must be one the value can't contradict, since an over-claim corrupts the stream rather than merely mis-describing it: `CURSOR_STATUS` is NOT NULL because an argument that would have answered NULL raises Msg 16902 instead.
  The FROM-less case matters because native tedious (and `SELECT 1`-style constant probes generally) reads the token name: without it a bare literal projected NOT NULL wrongly carried the N-variant (`select 1` → `IntN` not `Int` — surfaced by the tedious/Node driver, whose metadata exposes the token, where pyodbc / pymssql / JDBC's coarse type codes hid it).
  A derived table's or CTE's columns carry the inner projection's inferred nullability, so a read through one keeps it — real's `SELECT … INTO` does too (probed 2026-09-26).
  **The flag changes both the type token and the value encoding**: with fNullable=0 a fixed-width column carries the **FIXEDLENTYPE token** (INT1 `0x30` / INT2 `0x34` / INT4 `0x38` / INT8 `0x7F` / BIT `0x32` / FLT4 `0x3B` / FLT8 `0x3E` / MONEY4 `0x7A` / MONEY `0x3C` / DATETIM4 `0x3A` / DATETIME `0x3D` — a single byte, no max-length byte) rather than the nullable N-variant, and its ROW value is written raw at the declared width — no length prefix (`WriteTypeInfo(…, notNull)` via `TryFixedLenToken`, paired with `WriteRawFixedValue`).
  This matches real byte-for-byte (probe-captured against SQL Server 2025): the old always-N-variant form (`0x26` INTN, etc. with a max-length byte) desynced the native ODBC driver, which follows the TDS spec and reads a `0x26` value as length-prefixed.
  The other BYTELEN families (date / time / datetime2 / datetimeoffset, DECIMALN, GUIDN) have no FIXEDLENTYPE token, so they keep the N-variant + prefix regardless of the flag, as do all USHORTLEN / PLP forms.
  Load-bearing for DacFx bacpac export: the BCP data-file layout drops per-value prefixes on fixed-width NOT NULL columns per the *wire's* fNullable while the bacpac loader decodes per *model.xml* nullability — disagreement misaligns every exported row (`ColumnNullabilityWireTests`, `FixedLenTokenWireTests`).
- **The rest of the flags** follow the column's character as real sets it (`SimulatedQueryResult.ColumnWireFlags`, values in `ColumnCharacter`, computed once per `Selection` by `Selection.WireFlagsOf`; captured 2026-10-17 against SQL Server 2025 with a raw TDS client over some two hundred shapes, and over every catalog view the simulator models):
  - **A table column** keeps its own: `fIdentity` (`0x10`) and read-only for an identity, `fComputed` (`0x20`) for a computed column, read-only (`0x00`) for a rowversion or period column, updatability-unknown (`0x08`) otherwise, and a sparse column set `0x08` plus `fSparseColumnSet` (`0x0400`).
  - **What reads as the column**: parentheses, a `CAST` / `CONVERT` without a style / `TRY_CAST` to a *nullable* column's own type (length and collation alike), a `COLLATE` naming the collation it already has and a `CASE` / `IIF` whose constant fold leaves one arm of its own type (`Expression.DescribedOperand`) — the same cast over a NOT NULL column, to another length or with a style is an expression.
  - **A scalar expression** of the statement's own select list is `fComputed` — a constant, a variable, a subquery, an expression over an aggregate — and **a derived value** is read-only with neither flag: an aggregate, a window function, a sequence draw, a set operation's column, a `VALUES` constructor's or rowset function's column, and a grouping expression some column of which isn't grouped on its own (`a + 1 … GROUP BY a + 1`, where `GROUP BY a + 1, a` leaves it computed).
  - **A derived table, CTE or `APPLY` body** passes its column reads through, a computed column's `fComputed` included, and reads every expression it projects as a derived value (`ColumnDerivedWireFlags`).
  - **A view or inline function read directly** expands: its columns carry its body's character, a derived value as updatability-unknown (a view's aggregate, window, union or `VALUES` column is `0x08`); an inline function's identity column is `0x08`.
    **Read by a derived table, CTE or `APPLY` body**, its columns are what its catalog entry describes — an identity, a read-only rowversion or period column, and otherwise `0x08`, a computed or expression column included (`ColumnCharacter.AsCatalogColumn`).
  - **A catalog view or system function** (`sys.dm_*`, `sys.fn_*`, `OPENXML`) reads as a view's catalog entry: its columns are `fComputed` where real's definition computes them (`Schemas/CatalogViewComputedColumns.tsv`, captured from every view the simulator models), `0x08` otherwise, where a rowset constructor's — `OPENJSON`, `STRING_SPLIT`, `GENERATE_SERIES`, the `REGEXP_*` pair, `CONTAINSTABLE` / `FREETEXTTABLE` — are derived values (`FromSource.CatalogColumns`).
  - **fCaseSen** (`0x02`) follows the column's type: a case-sensitive or binary collation's string — a literal in a case-sensitive database included — and `xml`.
  - The bits SqlClient reads become `GetSchemaTable`'s `IsIdentity` / `IsAutoIncrement` / `IsReadOnly` / `IsColumnSet`, which `DataTable.Load` copies into its columns, and `sp_describe_first_result_set` reports the same character as `is_updateable` / `is_computed_column` / `is_sparse_column_set` (a grouped query's grouping columns updatable).
  - **The user type** is a rowversion's 80, a native vector's 255, `sysname`'s 256 and an alias type's own `user_type_id`, carried through `ISNULL`, `COALESCE`, `MAX`, a set operation and a subquery as the alias type is; a `CAST` to `sysname` and a `sysname` variable are 256 too, where a string function's result and a `COLLATE` naming another collation are 0 ([`collations.md`](collations.md#type-side-wiring)), and a `sysname` column carries its own collation's bytes (captured 2026-10-18).
  - **Not modeled yet**: `fFixedLenCLRType` (`0x0100`), unprobed because the reference has CLR disabled.
- **NBCROW (`0xD2`)**: a row goes out null-bitmap compressed — one bit per column, then only the non-NULL values — exactly when the bytes its NULLs take in a ROW outweigh the bitmap's `ceil(columns / 8)`, and as a ROW on a tie; real decides row by row, so one result mixes the two (captured 2026-10-17 against SQL Server 2025 with a raw TDS client).
  A NULL weighs one byte in the BYTELEN families and the legacy LOB trio, two in the USHORTLEN ones, four as a `sql_variant` and eight as a PLP sentinel: one NULL `int` among two columns stays a ROW, two go compressed, and a NULL `nvarchar(max)` compresses up to 56 columns and not from 57.
  A cursor fetch's rows follow the same rule, its `ROWSTAT` counted among the columns.
  Every client already meets the token from real; SqlClient reads it as it reads the in-process rows (`NbcRowTokenTests`, `NbcRowWireTests`).

- **decimal**: TYPE_INFO length by precision (5/9/13/17); value = sign byte + little-endian magnitude rescaled to the declared scale via `BigInteger` (round-half-up when the stored .NET decimal scale exceeds the declared).
- **money/smallmoney**: `SqlValue.AsMoneyScaledUnits` (scale-4 int64); money wire order is high-int32 then low-uint32.
- **datetime**: days since 1900-01-01 + 1/300-second units, computed from full-resolution ticks with round-half-up and day-carry at 25 920 000.
  The engine's internal 1/300 resolution transfers exactly; client-visible millisecond rounding then happens in SqlClient itself, same as against a real server.
- **date/time/datetime2/datetimeoffset**: scaled encodings per declared precision (3/4/5 value bytes by scale); datetimeoffset sends UTC time+date plus offset minutes.
- **Strings**: `varchar/char` value bytes use the code page implied by the advertised collation (`TdsCollationCodec.WireEncoding`) so the client's decode round-trips; `nvarchar/nchar/sysname` are UCS-2.
  MAX types use known-length PLP, and `xml` and `json` the unknown-length form as real does; PLP NULL is the 8×0xFF sentinel, non-PLP NULL is length 0xFFFF.
  Each chunk ends where its packet does, and a packet is sent short rather than end on a chunk's length, or on the terminator's last byte (`TdsTypeCodec.WritePlpChunks`, captured 2026-12-28 against SQL Server 2025 at every room from one byte to twelve).
  SqlClient's asynchronous reads depend on both: at some packet sizes a length left alone at a packet's end failed them.
  **A bounded string column's projected width is a wire contract, not just metadata**: COLMETADATA advertises the declared maximum and the ROW value carries its own `USHORT` byte length, so a projection narrower than the value it computes emits a length prefix past the advertised maximum and the stream desyncs — the native ODBC driver reports "Protocol error in TDS stream" and the connection is unusable afterwards.
  A width-deriving expression that can't bound its result therefore falls back to the family container (which advertises 8000 / 4000) rather than to a computed width, and the length-0 container form is what `NationalMaxLength` / `VariableMaxLength` render as that advertised maximum.
  `StringLiteralWidthWireTests` pins the widths the endpoint advertises for the whole width algebra, including the container cases.
- **rowversion**: BIGBINARY(8), big-endian counter bytes from `SqlValue.AsBytes`.
- **`sql_variant`** (type `0x62` SSVARIANTTYPE): COLMETADATA is the type byte + a 4-byte max length (8009 = 8000 data + the 9-byte inner-type header cap).
  Each ROW value is a 4-byte total length (**0 = NULL**, since a non-NULL variant always carries its ≥2-byte inner-type header, so SqlClient reads length 0 as NULL) followed by the MS-TDS 2.2.5.5.3 body: a 1-byte base-type token, a 1-byte property-byte count, the property bytes (5-byte collation + 2-byte max length for strings, precision + scale for decimal, scale for the fractional temporals), then the inner value's raw data bytes.
  Integer / bit / string / NULL are the SqlClient-oracle-verified subset (`SqlVariantWireTests`); the remaining base types follow the same layout.
  `TdsTypeCodec.BuildVariantBody` builds it.
  See [`catalog-views.md`](catalog-views.md) for the type model.
- **`geography` / `geometry`** (UDTTYPE `0xF0`, MS-TDS 2.2.5.5.2): COLMETADATA is a ushort max-byte-size (`0xFFFF` = max) then three B_VARCHAR names (db / schema / type — the db name goes empty because the static codec can't reach the session's current database; schema is `sys`, type is `geography`/`geometry`) and the US_VARCHAR assembly-qualified name (`Microsoft.SqlServer.Types.SqlGeography/SqlGeometry, …, Version=11.0.0.0, …, PublicKeyToken=89845dcd8080cc91`, probe-matched to SQL Server 2025).
  SqlClient surfaces the column as `SqlDbType.Udt`; with `Microsoft.SqlServer.Types` absent (the DacFx case) `GetValue` throws but `GetSqlBytes`/`GetBytes` return the raw bytes.
  The value is PLP (like `varbinary(max)`) carrying the CLR-UDT serialization of the stored instance, produced by `SpatialBinaryCodec` — see [`spatial.md`](spatial.md).
  Removing these from the reject list is what unblocked DacFx bacpac export of WWI's four `geography` columns.
- **`hierarchyid`** (UDTTYPE `0xF0`): the same UDT arm as spatial but with hierarchyid's fixed max byte size **892** (not the `0xFFFF` max sentinel — probe-confirmed via `GetSchemaTable` `ColumnSize`), schema `sys`, type `hierarchyid`, and the `Microsoft.SqlServer.Types.SqlHierarchyId, …, Version=11.0.0.0, …, PublicKeyToken=89845dcd8080cc91` AQN.
  Value is PLP carrying the value's canonical OrdPath bytes verbatim (`SqlValue.AsHierarchyIdBytes`, zero-copy — hierarchyid stores that byte form; see [`hierarchyid.md`](hierarchyid.md)); NULL is the PLP `0xFF…` sentinel.
  SqlClient surfaces it as `SqlDbType.Udt`; DacFx pulls raw bytes via `GetSqlBytes`/`GetBytes`.
  Removing it from the reject list unblocked DacFx export of AW's `OrganizationNode` / `DocumentNode`.
  Oracle: `HierarchyIdWireTests`.
- **`vector`**: a client that asks for the vector feature extension at login (`FEATUREEXT_VECTORSUPPORT`, 0x0E — SqlClient 6.1+) has it acknowledged at version 1 in a FEATUREEXTACK after the packet-size ENVCHANGE, and a float32 vector then travels as the native type: `0xF5`, user type 255, a 2-byte byte length (the 8-byte header and four bytes an element) and the element-type byte 0, the value a 2-byte length (`0xFFFF` NULL) and the stored form (captured 2026-10-02 against SQL Server 2025 through SqlClient 7.0.2).
  A float16 vector, and every vector to a client that didn't ask, travels as `0xA7` `varchar(max)` collated `Latin1_General_100_BIN2_UTF8` holding the text form (probed 2026-09-26 through SqlClient 5.1), user type 255 kept (captured 2026-10-18) — or as `nvarchar(max)` to a client without [UTF-8 support](#utf-8-support) — see [`vector.md`](vector.md).
  A `SqlDbTypeExtensions.Vector` input parameter (`0xF5`: a 2-byte maximum length and the element-type byte, then a 2-byte length — `0xFFFF` NULL — and the vector's binary form) binds as `vector(n)`, whatever was acknowledged.
  Oracle: `VectorWireTests`.
- **`json`**: a client asking for the json feature extension (`FEATUREEXT_JSONSUPPORT`, 0x0D — SqlClient 6+) has it acknowledged at version 1, and a json value then travels as the native `0xF4`, its TYPE_INFO the type byte alone and its value the canonical text as PLP UTF-8 (captured 2026-10-02 through SqlClient 7.0.2); to a client that didn't ask it travels as the same `0xA7` `varchar(max)` text the down-level form Microsoft's json data type page gives for a TDS 7.4 client, or as `nvarchar(max)` to one without [UTF-8 support](#utf-8-support) — see [`json-type.md`](json-type.md).
  A `SqlDbType.Json` input parameter (`0xF4`, no TYPE_INFO, the document as PLP UTF-8) binds as `json`, so `.modify()` and `JSON_MODIFY` insert it as JSON; SqlClient sends the token whatever was acknowledged.
  Oracle: `JsonWireTests`.
- **`text` / `ntext` / `image`** (legacy in-band textptr form) — see [Legacy text / ntext / image](#legacy-text--ntext--image-wire-forms) below.

### UTF-8 support

A client asking for `FEATUREEXT_COLUMNENCRYPTION` (0x04, sent by every SqlClient) has it acknowledged, and reads a key table after every COLMETADATA's column count → [`column-encryption.md`](column-encryption.md#on-the-wire).

A client asking for `FEATUREEXT_DATACLASSIFICATION` (0x09) is told of the classified columns a result reads → [`extended-properties.md`](extended-properties.md#the-data-classification-token).

A client asking for `FEATUREEXT_UTF8_SUPPORT` (0x0A, sent by every SqlClient) has it acknowledged at version 1, ahead of the json and vector acknowledgements in the one FEATUREEXTACK, and receives a UTF-8-collated `varchar` / `char` as itself, its value in UTF-8 bytes.
One that doesn't ask gets it as the `nvarchar` of the same width in the same collation — `char(n)` too, `nvarchar(max)` past 4000 — its value as UTF-16, and a `json` or `vector` it takes no native form of as `nvarchar(max)` in the session database's collation, `vector` keeping user type 255 (captured 2026-10-18 against SQL Server 2025 with a raw TDS 7.4 client sending no feature extension; `TdsTypeCodec.WireType`); a `sql_variant`'s inner value keeps its own type, and the collation ENVCHANGE is the same either way.
An output parameter goes the same way, sent as a result column of its declared type is.
Oracle: `Utf8DownLevelWireTests`.
- Every modeled result-column type has a wire encoding; an unmodeled one would surface as `WriteTypeInfo`'s `NotSupportedException` → ERROR 50000.

### Browse mode (`CommandBehavior.KeyInfo`)

SqlClient sends a `KeyInfo` command as ` SET FMTONLY OFF; SET NO_BROWSETABLE ON;<query> SET NO_BROWSETABLE OFF;`, and `SET NO_BROWSETABLE` is session state here (`SimulatedDbConnection.NoBrowseTable`) rather than a discarded option.
After a parameterized command it sends no `OFF`: the option ends with the `sp_executesql` that set it.
While it is on, the SELECT statement's own query (`Parser/Selection.Browse.cs`) appends, per base table in FROM order, its key columns (the PRIMARY KEY, else a UNIQUE constraint, else an unfiltered unique index) and then its rowversion column that the select list doesn't already read, as hidden trailing columns riding every row; and the result carries `BrowseInfo`, which the endpoint sends after COLMETADATA as **TABNAME** (`0xA4` — each base table as its written name parts) and **COLINFO** (`0xA5` — per column its table number and a status of EXPRESSION `0x04`, KEY `0x08`, HIDDEN `0x10`, DIFFERENT_NAME `0x20` plus the base name).
SqlClient turns those into `GetSchemaTable`'s `BaseTableName` / `BaseColumnName` / `BaseSchemaName` / `IsKey` / `IsHidden` / `IsExpression` / `IsAliased`, which `DataAdapter.FillSchema` and `SqlCommandBuilder` read.
A grouped or DISTINCT query is described without hidden columns, a set operation's columns all read as expressions, and a keyless table contributes only its rowversion (all probed 2026-09-26 against SQL Server 2025).
A query without a FROM describes its columns as expressions once a `WHERE`, a `TOP` or a subquery gives it a plan, and a bare list of values not at all (probed 2026-12-28).
A `FOR XML` or `FOR JSON` document holds the columns written alone, so the statement is read again without the hidden ones once its clause is met (`Simulation.ParseClientQuery`).
A plan parsed under the option is never cached, since what it projects depends on it.
A trailing `FOR BROWSE` puts its one statement in browse mode without the option — the clause arrives after the projection it decides, so the SELECT dispatch reads the statement again as a browse statement when `ParserContext.ForBrowseSeen` says it met one — and over a set operation it is Msg 198.

A derived table, view, CTE or inline function call the statement reads is flattened into the base tables under it, at any depth: its columns name their base columns (`SELECT name FROM (SELECT name, id FROM w1) d` names `w1.name`), TABNAME lists those tables, and their keys and rowversions ride as hidden columns carrying real values — unless the body groups or is DISTINCT, which keeps the names but carries no keys, or is a set operation, whose columns read as expressions (probed 2026-10-06 against SQL Server 2025).
A body flattens by appending its own base tables' hidden columns behind its visible ones (`Selection.BrowseFlattened`), under names no identifier can spell so `*` and name lookup never meet them; a FROM source of a browse statement arms its body's parse through `ParserContext.BrowseFlatten`, a view re-parses its body armed when it runs, and a browse `SELECT`'s `WITH` prefix re-parses its CTE bodies armed.
The in-process reader's `GetSchemaTable` reads the same `BrowseInfo` (see [`data-reader.md`](data-reader.md#getschematable-answers-sqlclients-table)).
A column COLMETADATA describes as the column it reduces to reading — through parentheses, a no-op conversion or `COLLATE`, a settled `CASE` ([the flags](#type-wire-codec)) — names its base column as an aliased one (`Selection.DescribedProjections`), and a `VALUES` constructor's or rowset function's column, a catalog view's computed column and a derived table's or CTE's aggregate read as expressions, where a view's aggregate reads as none (probed 2026-10-17 against SQL Server 2025).
An inline function's body flattens as a view's does, parsed while the statement compiles with each parameter NULL and again armed where it runs (`Simulation.InlineTvfBrowseBody`); a multi-statement function call is a base table of its own, named as it was called and keyed by its return table's PRIMARY KEY or UNIQUE constraint (`FromSource.BrowseReturnTable`; captured 2026-10-18 against SQL Server 2025).
TABNAME names only the tables the columns read, hidden ones included, in the order they first read them — so `SELECT b.w, a.v FROM a CROSS JOIN b` names `b` first though the hidden keys follow FROM order, and a keyless table, one behind a grouped body or every table of a grouped statement no column reads (`SELECT COUNT(*) FROM t`) goes unnamed (captured 2026-10-18).
**Not modeled yet**: real names a catalog view's internal base tables in TABNAME and carries their keys as hidden columns (`sysschobjs$`, `syssingleobjrefs` and `syspalnames` behind `sys.objects`, captured 2026-10-18) — a per-view capture of real's catalog definitions, waiting on a user who needs it.

## Legacy text / ntext / image wire forms

The three deprecated large-object types stream over the wire in their pre-PLP in-band form.
Wire shapes probe-captured against SQL Server 2025 (17.0.4065.4) through a cleartext tee proxy — `Encrypt=False` leaves post-login tokens in the clear —.
`TdsTypeCodec` emits the result side; `TdsRpc.DecodeImage` / `DecodeLegacyLob` read the parameter side.

**COLMETADATA TYPE_INFO.**
LONGLEN types: type byte, then a 4-byte max size — `0x7FFFFFFF` for `text` (0x23) and `image` (0x22), `0x7FFFFFFE` for `ntext` (0x63).
`text`/`ntext` then carry the 5-byte collation (`image` has none).
All three then carry the **TableName field these types uniquely carry** — a `NumParts` byte then that many US_VARCHAR (2-byte-char-count) parts.
Real sends the value's base object: a plain or aliased base-table column reports `[schema, table]` (the alias is discarded); a view column reports `[schema, view]`; an expression column (`CAST('x' AS text)`) reports **NumParts 1 with a single empty part**.
The simulator's result metadata doesn't thread per-column source identity, so it emits that empty-expression form for **every** legacy-LOB column — a documented divergence for base-table/view columns (the field surfaces only as the cosmetic `BaseTableName` in `GetSchemaTable`; SqlClient accepts the empty form real itself sends for expressions).

**ROW value.**
A 1-byte text-pointer length, the text pointer, an 8-byte timestamp, a 4-byte data length, then the raw data.
NULL is a single `0x00` text-pointer-length byte (no timestamp/length/data).
Real sends a **fixed 16-byte placeholder text pointer** (ASCII `"dummy textptr\0\0\0"`) and **8-byte timestamp** (`"dummyTS\0"`) for every value; SqlClient ignores their content, so the simulator mirrors the literal bytes.
Data bytes are CP1252 (per the column collation) for `text`, UTF-16LE for `ntext`, verbatim for `image`; an empty non-NULL value is text-pointer present + data length 0.
A value larger than one packet is written as one contiguous data block — the transport packetizes it, and the real server does the same (probed a 100 KB image / 120 KB ntext).

**Input parameters.**
`image` (0x22): 4-byte LONGLEN max size (no collation), then a 4-byte data length (`0xFFFFFFFF` = NULL) and the raw bytes — the contiguous legacy form, **not PLP**, even for a >1-packet value; binds as `DbType.Binary` and the engine coerces varbinary into the target `image` column.
`text` (0x23) / `ntext` (0x63) parameters were already decoded (`DecodeLegacyLob`, the `sp_executesql` LOB path above).
Both direct-proc RPC and `sp_executesql` bind identically.
Output-direction legacy-LOB parameters aren't a real SQL Server feature and don't arrive.

**`SET TEXTSIZE` truncates at wire egress**: the session byte cap clips `text`/`ntext`/`image` and the MAX-typed trio in result columns and output parameters — the truncation rides the shared client-boundary cursor (`SimulatedQueryResult.CreateClientCursor` → `TextSizeCursor`), so the TDS row writer inherits it; see [`scalars.md`](scalars.md) for the full semantics.
**`SqlBulkCopy` into a `text`/`ntext`/`image` column** decodes (see [Bulk load](#bulk-load-sqlbulkcopy) step 3).
Oracles: `LegacyLobWireTests`, `BulkCopyTests.LegacyLobColumns_TextNtextImage_InsertAndRoundTrip`, `TextSizeWireTests`.

## Collation wire structure

COLMETADATA's 5 bytes = packed uint (LCID bits 0–19, flags 20–27, version nibble 28–31, little-endian) + sortId byte.
Derived generatively per collation (cached by interned reference), validated against a full 5540-name probe of the live reference:

- Flags from name tokens: CI→bit20, AI→bit21, absent KS→bit22 (ignore-kana), absent WS→bit23 (ignore-width), BIN→bit24, BIN2→bit25, as MS-TDS orders them.
- `_UTF8` → bit26, beside a `_BIN2`'s binary-sort bit (`_BIN2_UTF8` reports 0x60).
  Code page becomes 65001.
- `_SC` / `_VSS` set no wire bit — the structure is lossy (5540 names → 3987 distinct tuples).
- Version nibble from the name's number token: none/SQL_*→0, 90→1, 100→2, 140→3, **160→4**.
- LCID + ANSI code page per name-prefix from the core-layer `Collation.LcidAndCodePageByPrefix` (probe-derived, one entry per `KnownPrefixes` key); SQL_* code page comes from the CPnnn token (CP1→1252).
  Anomaly: `SQL_Latin1_General_CP1254_*` reports the Turkish LCID 0x041F (special-cased).
- Baseline `SQL_Latin1_General_CP1_CI_AS` derives to the canonical `09 04 D0 00 34` (sortId 52).
- `COLLATIONPROPERTY(name, 'TDSCollation')`, and `sp_describe_first_result_set`'s `tds_collation_id`, are this structure byte for byte, the two EBCDIC sort variants under their base sort id in all three: captured 2026-12-28 for every collation with a code page, bounded and `max`, column and expression alike, whether or not the client negotiates UTF-8 support.
  An earlier note had the kana and width bits the other way round on the wire, which that capture disproves.

## Login response shape

ENVCHANGE(database, old `master`) → INFO 5701 → ENVCHANGE(language: the session's, `us_english` unless the login's default or the client's LOGIN7 names another) → INFO 5703 in that language's words → ENVCHANGE(SQL collation, type 7: the login's database's 5-byte structure, whose code page the client encodes its `varchar` parameters in) → LOGINACK (TDS 0x74000004 big-endian on the wire, prog name `Microsoft SQL Server`, ProgVersion `17.0` with build **4065** — big-endian `0x0FE1` — in the low 16 bits) → ENVCHANGE(packet size) → DONE.
Server name in every token is `SIMULATED` (matches `SERVERPROPERTY`).
Build 5075 makes `SqlConnection.ServerVersion` report `"17.00.5075"`, and the prelogin VERSION option carries the same build — both mirror the SQL Server 2025 reference (17.0.5075.4) the simulator emulates.
A real build number is load-bearing for SSMS's per-build client feature gates (Activity Monitor / report viewer), which stop immediately on the prior build-0 identity.
**The collation ENVCHANGE is load-bearing for RPC**: SqlClient stores it as the default collation it stamps onto outbound parameter TYPE_INFO, and without it every parameterized command dies client-side in a `NullReferenceException` before any bytes hit the wire.

## Divergences / deferred

- Login INFO states are approximations.
- MARS and TDS 8.0 / `Encrypt=Strict` ship (see [MARS](#mars-multiple-active-result-sets) below and the strict paragraph up top); no integrated auth (an SSPI/FedAuth login presents an empty SQL username, which under a non-empty registry fails as Msg 18456 rather than negotiating).
- Credential-enforcement edges not modeled: password expiration and lockout.
- RPC parameters are gap-free in both directions: every input TYPE_INFO is accepted — TVP / UDT / `sql_variant` / `text` / `ntext` / `image` — every client value-stream column type (bulk / TVP) decodes through the shared `TdsWireValue` / `TdsColumnDecoder`, and output-direction UDT / `sql_variant` parameters write back as RETURNVALUE tokens (see [CLR-UDT / sql_variant parameters](#clr-udt--sql_variant-parameters)).
  Non-cursor well-known ProcIDs beyond the sp_execute/sp_prepare family are rejected with ERROR 50000 naming the id.
- Mid-stream attention (cancel) ships — see below, including inside a single statement.
- SPID in packet headers truncates to 16 bits.
- **A row is gathered whole before its first packet goes out**, so a reader of a very large value waits for all of it: opening one on a 100 MB value took 130 to 400 ms here and nothing measurable on real, the whole read 370 against 435 ms (2026-12-27).
- **TDS 7.1–7.4 clients connect** (the LOGINACK always answers 7.4, or 8.0 under strict); **TDS 7.0** (SQL Server 7.0 / 1998, `tds_version=7.0` in FreeTDS/pymssql) is **not modeled** — its divergent pre-modern-PRELOGIN handshake makes the session close early ("Unexpected EOF" client-side) rather than complete.
  Real SQL Server 2025 still accepts 7.0, so matching it would mean implementing a 27-year-old handshake variant no modern client (SqlClient, JDBC, ODBC 18, pymssql-default) ever requests and the managed oracle can't exercise; deferred as a legacy-protocol edge with no fidelity payoff short of full support.
- **Temp tables created by an RPC `sp_executesql` / `sp_execute` / `sp_prepexec` statement are module-scoped** (dropped when the RPC returns), matching real — so tedious's `execSql`, which routes every statement through `sp_executesql`, can re-run a `create table #t` without a Msg 2714 collision and doesn't leak the temp onto the session. The command carries `ScopeTempTablesToBatch`; the engine drops the batch's registered temps in `CreateResultSetsForCommand`'s finally. See [`temp-tables.md`](temp-tables.md).

## Mid-stream attention (cancel)

A client sends a TDS attention (packet type 6) when `SqlCommand.Cancel()` is called or `CommandTimeout` expires mid-execution/mid-drain, then waits for the server to acknowledge with a DONE carrying the `DONE_ATTN` flag before treating the connection as reusable.
The server emits **no error token** — SqlClient manufactures the surfaced exception from its own state (Msg -2 "Execution Timeout Expired" for a timeout; Msg 0 "Operation cancelled by user" for an explicit cancel), so the endpoint's whole job is to notice the attention, stop, and ack.
Semantics probed against SQL Server 2025.

**Noticing it — carry-forward concurrent read.**
The batch loop keeps exactly one inbound `ReadMessageAsync` in flight at all times.
Between requests it *is* the next request; while one runs, whatever its kind, it doubles as the watcher (`TdsSession.WatchClient`) — in non-MARS TDS the client sends nothing but an attention until it has drained the current response, so a completed read during execution is the cancel, and one that ends or fails means the client, or the listener, is gone.
A continuation fires `SimulatedDbConnection.CancelRequest()` for either, which the engine and the row streamer poll; with the client gone the session then ends, rolling back what it had open.
The in-flight read is **never cancelled** — it is carried across loop iterations (spent read after an attention → fresh read; otherwise it becomes the next request) — so a partially-consumed read can never corrupt packet framing.
This is why a concurrent read rather than pure safe-point polling is required: `WAITFOR DELAY` blocks the session thread, so a poll can't run while it sleeps; the watcher signals from the reader side and the wait wakes on the token's wait handle.
An attention can also come inside a message, from a client giving up on what it was sending: `TdsPacketTransport.ReadMessageAsync` drops that message, as it does one whose last packet carries the ignore bit.

Each request opens an execution scope of its own and counts as a command of the session (`SimulatedDbConnection.BeginCommand`), a cursor call that runs no statement included: such a call was otherwise taken for cancelled by the timeout before it, and a `KILL` that met it rolled its transaction back from the killer's thread.
A pooled connection's reset swaps the backing connection inside the request it comes with, so the watcher is pointed at the new one there; left at the old, that request's timeout was lost.

**Where the engine stops (safe points).**
`SimulatedDbConnection` owns a per-execution `CancellationTokenSource`, replaced at the top of `CreateResultSetsForCommand` (so a cancel against a prior command on the same connection doesn't bleed forward) and connection-scoped so proc / UDF / dynamic-SQL bodies inherit it.
`DispatchStatementsUntil` and the `WHILE` loop poll it at statement / iteration boundaries, raising the attention inside a body that runs within a caller's statement; inside a statement the row loops poll it — the join operators per left row, a fold's leftmost source every 32nd row, a recursive CTE per iteration, the DML target walks per row — and raise the attention the interrupted statement rolls back on (the list and the rules are in [`control-flow.md`](control-flow.md#waitfor-delay)); `WAITFOR DELAY` waits on its wait handle; `StreamOutcomesAsync` polls between outcomes and between rows (never mid-ROW-token).
On cancel the streamer returns a "cancelled" flag and the batch loop writes the acknowledgment below.

**The acknowledgment's shape** (captured 2026-09-30 against SQL Server 2025 through a cleartext tee).
Real ends the interrupted response first: whatever it had buffered, the transaction ENVCHANGEs the unwinding caused, Msg 3621 when the cancel ended a write, then a DONE carrying `DONE_ERROR` that takes the place of a completed statement's DONE nothing has followed yet (it keeps that statement's `CurCmd`, `0x00FD` otherwise), with the end-of-message bit; the `DONE_ATTN` follows as a message of its own.
`TdsSession.WriteAttentionAcknowledgmentAsync` writes the same, taking back a still-buffered trailing DONE (`TdsTokenWriter.TryTakeTrailingDone`) to fold it in.
The fold is load-bearing for what SqlClient shows: with an extra DONE ahead of the notice, SqlClient's reader dropped the Msg 3621 real's response gets listed.
SqlClient also drops it on its asynchronous path (`ExecuteNonQueryAsync` shows its Msg -2 alone where `ExecuteNonQuery` lists the notice after it), from a response carrying a transaction ENVCHANGE — a transaction the batch began, even one it committed — and only sometimes lists it after an explicit `Cancel()`; and it sometimes adds its own "Operation cancelled by user." Msg 0 after its first error, a client-side race seen against real and the simulator alike, so tests assert on neither.

**Transaction / session semantics (probed).**
Under the default `SET XACT_ABORT OFF`, a cancel leaves an open transaction **intact and usable** (`@@TRANCOUNT` unchanged, committed statements' rows preserved).
Under `SET XACT_ABORT ON`, the cancel **rolls the transaction back** (`@@TRANCOUNT` → 0).
The engine applies it as the cancelled batch unwinds (`SimulatedDbConnection.SettleCancelledExecution`), reading the same `XactAbort` the option's error promotion does — see [`transactions.md`](transactions.md#set-xact_abort) — and resets `@@ROWCOUNT` / `@@ERROR` and deallocates the cursors the batch declared there too, for both front doors.
Batch-scoped variables go with the ended batch either way; connection-scoped temp tables persist.
`SimulatedDbCommand.Cancel()` routes to the same machinery, so an in-process `Cancel()` from another thread interrupts a running `WAITFOR` / long batch / long statement identically.
Oracle: `AttentionTests` (Tests.SqlClient), `StatementCancellationTests` and `WaitForDelayTests.Delay_InterruptedByInProcessCancel_ReturnsPromptly` (Tests).

**Partial response packets don't flush early (probed).**
The server accumulates response tokens into a TDS packet and sends it only when the packet fills or the response ends — real SQL Server behaves identically: for `select @p; waitfor delay '00:00:30'` the one-row first result set sits in the send buffer for the full 30 seconds and the client's first `ReadAsync` blocks until the batch ends, on real and sim alike.
Two consequences: a client can't observe an early small result set to sequence a cancel after (the cancel must land while the client read is parked — `AttentionTests` retries via `CancelUntilComplete` for exactly this reason), and the attention path is the only way a blocked mid-batch client wakes early.
A `SqlCommand.Cancel()` racing execution *start* is different: a cancel before the batch begins executing is a documented client-side no-op, and one landing inside `Execute*Async`'s setup surfaces SqlClient's own `InvalidOperationException` instead of the cancel `SqlException` — client-side races independent of the server, so tests never fire a single timer-based cancel.

## MARS (Multiple Active Result Sets)

`MultipleActiveResultSets=True` lets a client run a second command while a reader is still open — the EF-lazy-load shape (iterate a parent query, touch a navigation per row).
Without it SqlClient rejects the overlap client-side ("There is already an open DataReader…").
Negotiation, SMP framing, concurrency model, and probed semantics (SQL Server 2025 + SqlClient 6.0.2 / 7.0.2 below.

**Negotiation (strictly additive).**
The prelogin MARS option is acked `1` **only when the client requested `1`** (`ParsePreloginMars`); a client that doesn't ask, or asks `0`, gets `0` and a byte-identical non-MARS session.
Prelogin, TLS, and LOGIN7 stay raw — the login response is unwrapped.
Only *post-login* TDS messages are SMP-wrapped.

**SMP framing ([MC-SMP]).**
Every post-login TDS packet rides a 16-byte SMP header: SMID `0x53`, FLAGS (SYN `0x01` / ACK `0x02` / FIN `0x04` / DATA `0x08`), SID (`ushort`), LENGTH (`uint`, header-inclusive), SEQNUM (`uint`), WNDW (`uint`) — all little-endian.
`SmpMultiplexer` owns the socket: one read loop demuxes frames into per-session `SmpSession`s, each exposing an `SmpSessionStream` (inbound via a `System.IO.Pipelines.Pipe`, outbound wrapped into DATA frames) that a per-session `TdsPacketTransport` rides — so the existing TDS batch loop (`RunMarsSessionAsync`) is unaware it is multiplexed.
Frame flow **ground-truthed against the real SQL Server 2025** (captured cleartext through a tee proxy: `Encrypt=False` encrypts only the login packet, leaving post-login SMP frames in the clear) — see the server-to-client rules below.

**Native vs managed SNI strictness (load-bearing).**
On Linux, SqlClient uses managed SNI, which is lenient about SMUX; on Windows it uses the closed-source **native SNI**, which validates SMUX strictly and drops the physical connection ("Failed to establish a MARS session … Physical connection is not usable", **SMux provider error 19**) on frames the real server never sends.
Matching *managed SNI's tolerance* is not enough — the server-to-client shape must match what the real server emits (which is what native SNI provably accepts).
Two shapes that managed SNI tolerated but native SNI rejected, both corrected: a **server-emitted SYN** (see below), and **an ACK after every received DATA**.
The `SmpFrameTests` (Tests.Internal) pin the corrected shape so a regression fails on Linux, not only on a Windows host.

Probed frame flow:

- The client opens **session 0** (the primary) with a SYN at connect, then a **new SID per concurrent command** (SYN + DATA carrying the SQLBatch/RPC).
  A reader's session **stays open** (FIN only when disposed); SqlClient **reuses a SID** for successive commands once its prior reader closes (the inner-query loop cycled one SID for all five iterations).
  SEQNUM is 0 on a SYN and increments per DATA (1, 2, 3…).
- **The server sends NO SYN.**
  A client SYN opens the session; the server's *first* server-to-client frame on it is the DATA response (the real server never SYN-acks — emitting one is exactly the native-SNI error-19 violation).
- **Window.**
  WNDW advertises the sender's receive window — *the highest SEQNUM the peer may send*.
  Advancing rules, both directions:
  - *Client → us:* the client piggybacks its window on the **WNDW field of every frame** (DATA carried wnd 4, 5, 6, 7, 8) and sends **no standalone ACKs**, so a session's send window must advance from **every inbound frame's WNDW**, not just ACK frames — updating only on ACK stalls the send window at the SYN's 4.
    `WaitForSendWindowAsync` blocks a DATA send until the window permits, or fails it once the client has closed the session or the connection (`SmpSession.Abandon`), so the request ends and the connection's teardown releases its transaction's locks rather than holding them for a window that never opens.
  - *Us → client:* the server advertises `received + 4` and, matching the real cadence, sends **no standalone ACK for a complete (EOM) request** — the DATA response the batch loop produces piggybacks the advanced window.
    A **standalone ACK is emitted only when consuming client data with no immediate DATA to answer it**: a mid-message (EOM-clear) packet of a multi-packet client request (else the client's send window stalls at its initial size), and an attention taken in while a command runs.
    The ACK's SEQNUM is the session's last-sent DATA sequence; its WNDW is `received + 4`.
- **FIN.**
  On the client's FIN (or connection close) the server **echoes a FIN per session**, SEQNUM = last DATA sequence sent on that session, WNDW = `received + 4`.

**Concurrency model — interleaved inside a statement.**
Real interleaves a connection's requests at packet granularity, one executing at a time: a SELECT runs about 32 KB ahead of its client and then yields mid-statement until the client reads on, and another request runs meanwhile (probed 2026-10-05 against SQL Server 2025).
An earlier record read real as interleaving a SELECT only at statement boundaries; its shape was a second *connection's* DML beside an open reader, which runs at once without waiting or deadlocking (re-probed 2026-10-08 against SQL Server 2025: a reader one row into a 20,000-row table, another connection's delete of half of it ran at once and the reader still read all 20,000), while the same delete as a MARS request on the reader's own connection left the reader 10,000 rows, and a batch's statement after a SELECT ran only once the client had read that SELECT (re-probed 2026-10-08).
A DML statement can't yield, so while its `OUTPUT` rows are still going out every other request is refused (Msg 3980, below).
All logical sessions share the **one** backing `SimulatedDbConnection`; a per-connection `SemaphoreSlim(1,1)` (`engineExecutionGate`) serializes engine execution.
A session holds the gate while its request runs, buffering what it sends (the session's `TdsTokenWriter` runs in `DeferFlush` mode — intermediate per-row flushes accumulate rather than send).
Between two statements — a `SimulatedStatementBoundary` in the outcome stream of a batch the endpoint marks (`SimulatedDbCommand.YieldsBetweenStatements`) — and between two rows of a `SELECT` sending its rows as its client reads them ([`data-reader.md`](data-reader.md#rows-go-out-as-the-reader-reads-them)), the whole packets buffered go out, all but the last DONE, whose more bit the next statement settles; when the client's SMP window can't take them yet, the request steps out of the gate until it has (`TdsSession.SendWhatTheClientTakesAsync`), and the session's other requests run there — beside the suspended statement, whose locks, snapshot and LOB epoch stay its own ([`data-reader.md`](data-reader.md#in-process-mars-overlapping-readers), [`locking.md`](locking.md#lock-owners-of-a-mars-sessions-requests)).
So a statement after a large result set runs once the client has read all but the window's four packets of what came before, seeing what other requests did meanwhile, as on real; after a small one it runs at once (probed 2026-10-06 against SQL Server 2025); and a `SELECT` larger than the window suspends once it has produced what the window and the packet being written hold ([`data-reader.md`](data-reader.md#rows-go-out-as-the-reader-reads-them)), its position's locks held while another request runs, and reads on as the table stands after that request's writes.
Stepping out only while the window is shut is what avoids the deadlock a session waiting on its client while holding the gate would hit, and keeps a request whose output fits running uninterrupted, as real's does.
A procedure an RPC calls streams and pauses as one a batch's `EXEC` calls, as does one `WITH RESULT SETS` calls; an `INSERT … EXEC` runs atomically, as real's does, its body run whole and what the body sent holding the session while it goes out (`SimulatedStatementOutcome.OpensSessionHold`; probed 2026-10-17 against SQL Server 2025: a request behind a body printing 300 messages of 4,000 characters was Msg 3980, where behind a plain `EXEC` of it the request ran, seeing the body's first write and not its last), as does a DML statement, whose `OUTPUT` rows go out as the client reads them while it holds the session (`TdsTokenWriter.HoldSessionFromResultStart`), and whose trigger's rows go out the same way from the statement's own thread ([`data-reader.md`](data-reader.md#a-triggers-rows)), the session held meanwhile as real holds it (Msg 3980, probed 2026-10-09 against SQL Server 2025).

**A request's two lifetimes (probed 2026-10-06 against SQL Server 2025).**
Real tracks a request two ways, and each refusal reads one of them (`SessionRequest`).
- *Running on the server* until its response has gone out: here, from its arrival until just before its last packet goes (`TdsTokenWriter.BeforeEndOfMessage`).
  Ended after the send instead, a client acting on the response's end — EF Core committing the migration transaction its commands ran in — raced the decrement on another session.
- *Outstanding on the client* until it has read past the response's end — even a one-row result the server sent whole.
  SqlClient counts its outstanding requests into every request's transaction-descriptor header (`OutstandingRequestCount`, the request itself included), and real refuses on that count; the endpoint reads it (`TdsSession.ReadOutstandingRequestCount`).
  A request counts toward a transaction only when it began executing in it (`SessionRequest.EnlistedTransactionId`), so an autocommit reader leaves another request free to begin, save and commit its own transaction.

**Transaction refusals.**
- A transaction-manager begin with another request outstanding is **Msg 3988**.
- A commit ending the transaction — through the API or by `COMMIT` — with another request outstanding *in that transaction* is **Msg 3981** state 1, a save point state 2, a rollback to one state 3 (to a name there is none of, Msg 6401 as ever); each rolls the transaction back and ends the batch.
- A rollback of the whole transaction goes ahead.
  Whether it was the API's, `ROLLBACK`'s or a refused commit's, every request still *running* in the transaction then carries on doomed (`XACT_STATE()` -1, a write is Msg 3930) and its response ends with **Msg 3998** at line 1; until they have finished, every new request is **Msg 3989**.
  A request whose response had all gone out is untouched, however much of it the client had yet to read.
- While a DML statement's `OUTPUT` rows are still going out — `INSERT`, `UPDATE`, `DELETE` or `MERGE`, directly or in a procedure — or what an `INSERT … EXEC`'s body sent, every new request, a transaction-manager one and a procedure call included, is **Msg 3980**, ahead of its own checks.
  It waits first, as real's does until its deadlock monitor's next pass (refused after 3.8 to 5.0 seconds, probed 2026-10-09 against SQL Server 2025): here for four seconds, outside the engine gate so the reader can drain the rows meanwhile and let it run (`SimulatedDbConnection.AwaitSessionAsync`); a shorter `CommandTimeout` expires first, as on real, and an in-process command's ends it with Msg -2.
  Rows that fit what the response gets ahead of its client hold nothing, and a DML statement later in a batch holds nothing while the reader is still in an earlier `SELECT`.
  The writer marks each such statement's stretch of the response (`TdsTokenWriter.HoldSession`), and the request holds the session while a packet carrying any of it is going out.

**Transactions a MARS batch begins (probed 2026-09-30 and 2026-10-06 against SQL Server 2025).**
A transaction a batch begins by SQL text — `BEGIN TRANSACTION`, or an `IMPLICIT_TRANSACTIONS` statement — is scoped to that batch: one still open when the batch ends rolls back with **Msg 3997** at line 1, whether or not another request was active, after the batch's own errors (an unbalanced procedure's Msg 266 included); after an `sp_executesql` RPC it rolls back without the message.
A transaction the API began, or an earlier batch, is not the batch's to end, so a nested `BEGIN TRANSACTION` inside one doesn't trip it (`Simulation.EndBatchScopedTransaction`, keyed on `SimulatedDbConnection.TransactionIdAtExecutionStart`).
Another request doesn't see such a transaction, even one running between that batch's statements: `@@TRANCOUNT` reads 0 there, a `COMMIT` there is Msg 3902, and its writes commit on their own; the batch carries on in it afterwards.
Neither 8628 nor 8651 is a MARS error: the first is an optimizer timeout, the second a memory-grant failure (their `sys.messages` text, read 2026-09-30).

**Per-request state (probed 2026-10-06 against SQL Server 2025).**
Each request works on a copy of the session's settings, taken from the published ones as it begins executing and published when its response has gone out, so the last request to finish wins: a reader finishing after another request's `SET DATEFORMAT dmy` puts `mdy` back, and a request never sees what one still running changed.
The copy (`SessionSettings`) holds every `SET` option a module body reverts (`SimulatedDbConnection.SessionOptionScope`) plus `QUOTED_IDENTIFIER`, `PARSEONLY`, `NOCOUNT`, `TEXTSIZE`, `CONTEXT_INFO`, the database context, `@@IDENTITY`, `SCOPE_IDENTITY()`, `@@ROWCOUNT` and `@@ERROR` — so a reader's later statement reads its own `@@ROWCOUNT` and `@@ERROR` whatever ran between, and a request starting meanwhile reads the last finished one's.
`SESSION_CONTEXT` is copied too, but publishing merges it: a request publishes only the keys it set.
A request's cancellation scope, its `sys.dm_exec_requests` row and a transaction its batch began are its own as well; temp tables, cursors and every other transaction stay shared.
So is what its open blocks and calls hold, which another request running while it is parked inside them runs outside of (probed 2026-10-07 against SQL Server 2025): it reads `ERROR_*()` as no `CATCH`'s, a `TRY` it isn't in doesn't decide how `XACT_ABORT` ends its error, and it runs at `@@NESTLEVEL` 0, as the session's identity rather than a module's `WITH EXECUTE AS` (or an `EXECUTE AS` a module body ran), without the `#temp` tables a call created (`SimulatedDbConnection.ParkRequest`).
A batch's own `EXECUTE AS`, `REVERT` or `SETUSER` changes the session's context instead, for every request: the next request to begin while that batch still runs is refused with **Msg 15386**, and the one after it runs in the changed context (`SessionRequest.ChangedSecurityContext`; an `EXECUTE AS` in a branch not taken, or a `REVERT` with nothing to revert, refuses nothing).
One that comes while another request still runs is refused itself with **Msg 15408**, `sp_setapprole` and `sp_unsetapprole` too, and its batch carries on (`SimulatedDbConnection.RefuseSecurityContextChangeBesideRequests`, probed 2026-12-28 against SQL Server 2025); one inside a module or an `EXEC('…')`, which ends with it, is let through, and one inside `sp_executesql`, which doesn't, is not.
`sys.dm_exec_sessions` reports the published settings — even to the request that just changed its own, so a `SET DATEFORMAT dmy` followed by a read of the session's row in one batch still reads `mdy` — while `sys.dm_exec_requests` reports the request's own.
The engine reads and writes the connection's own fields: `SimulatedDbConnection.ResumeRequest` hands them to a request as it starts or carries on, parking the state of the one that ran last in its `SessionRequest` only then, so requests that never overlap swap nothing; `EndSessionRequest` publishes a request's settings as its response ends.

**Request ids (probed 2026-10-06 against SQL Server 2025).**
A request's id — `CURRENT_REQUEST_ID()`, `sys.dm_exec_requests.request_id` — is its SMP session's id plus 1, so SqlClient's first command, on session 1, is 2, and SqlClient reuses a closed reader's session; a session without MARS runs request 0.
`sys.dm_exec_requests` lists a request parked between its statements while its client reads as `suspended` on `ASYNC_NETWORK_IO`, with its own command, text and options.

**Shared session state (probed identical on real).**
One `@@SPID` across all sessions; temp tables, cursors and the connection-level transaction shared.
A `SqlTransaction` spanning two overlapping commands commits/rolls back both.
A command that **omits its `Transaction` property while a `SqlTransaction` is open is rejected by SqlClient client-side** (`InvalidOperationException` "requires the command to have a transaction when the connection … is in a pending local transaction") — **not** a server Msg 3997/3988, so there is nothing for the endpoint to enforce.

**Not modeled yet** (probed 2026-10-05 and 2026-10-06 against SQL Server 2025):
- *A parked request inside a cross-database call under a login that doesn't bypass permissions* resumes with the session's base identity rebound to its user in the module's database, which the call's return doesn't undo.
- Real refuses a request whose transaction descriptor doesn't match the session's open transaction with Msg 3989 — as SqlClient's sends after a commit refused with Msg 3980 — where the simulator reads no descriptor.
- A `sp_set_session_context` key another request published as read-only refuses a later write in a reader's batch on real; here that write lands in the batch's own copy of the session context, and publishing it replaces the key.


**Attention interplay (per session).**
A client attention (cancel/timeout) arrives as a type-6 TDS packet in a DATA frame on **one** session.
The multiplexer routes it: if that session is serving a request (`Executing` — waiting for the gate, running, or sending between statements), it cancels that request (`SessionRequest.Cancel`), whose cancellation scope stays its own while another request runs, and leaves an atomic `AttentionState` flag; if the session is idle, it feeds the attention through the pipe so the parked read wakes.
A request cancelled while its client reads a SELECT so runs none of the statements after it, as on real (probed 2026-10-06 against SQL Server 2025).
The session loop consumes the flag with an `Interlocked.Exchange` **after** clearing `Executing`, de-duping against the pipe-delivered copy so exactly one site emits the single `DONE_ATTN` — closing the race where an attention lands just as execution completes and the cancel no-ops.
A cancel on one session never disturbs another session's reader.

**In-process contract.**
The in-process `SimulatedDbConnection` is a MARS connection: overlapping readers and a second command mid-reader work, and the rules above apply with an open reader as a request, outstanding until it has read past its end — see [`data-reader.md`](data-reader.md#in-process-mars-overlapping-readers).

**Divergences (all frame-shape-safe — spec-consistent frames native SNI accepts):** the mid-message ACK fires once **per** EOM-clear packet whereas the real server ACKs roughly every two (both advance a monotonic `received + 4` window, so the extra ACKs are harmless); a cancel's DONE_ATTN rides one DATA packet where the real server split it across two; and the attention-during-execution ACK can trail its DATA response by a thread-scheduling race (its SEQNUM still equals the last-sent DATA sequence, so it stays spec-valid).
**Not verified on native SNI from this environment** (Linux has only managed SNI): the frame-shape corrections above are derived from the real cleartext trace — the shape native SNI provably accepts — but a Windows re-test is the final confirmation.

## Testing

`SqlServerSimulator.Tests.SqlClient` is the loopback oracle: real `Microsoft.Data.SqlClient` (direct package reference) against `ListenLocalAsync(0)` endpoints.
Where expected values are nontrivial (datetime tick rounding, money scale, collation-dependent varchar bytes), tests use the dual-read pattern — the same query through the in-process ADO surface and through the wire against the same `Simulation`, asserting equality — so the in-process behavior contract stays the single source of truth.

`SqlServerSimulator.Tests.Smo` is the second consumer oracle: real SMO (`Microsoft.SqlServer.SqlManagementObjects`, pinned 172.76.0 — the library behind SSMS Object Explorer + Script-As) connecting over loopback, the permanent home of the SSMS-shakedown surface.
One `[AssemblyInitialize]` fixture (`SmoFixture`) seeds a compact WWI-shaped schema in-code (no bacpac — repo policy) across two schemas (`Sales` / `Application`): identity clustered PKs, a cross-schema FK web plus a multi-column FK, `INCLUDE` + filtered nonclustered indexes, named + auto-named DEFAULT constraints, a CHECK, a computed column, a `rowversion`, a system-versioned temporal pair, extended properties on a table + column, an AFTER INSERT trigger, a view + a proc, and seed rows.
Coverage: Object-Explorer enumeration (`server.Databases` / `db.Tables` / a table's `Columns` / `Indexes` / `ForeignKeys` / `Triggers` / `db.Views` / `db.StoredProcedures` / `ExtendedProperties`); `table.Script(...)` CREATE output asserted line-by-line (`StringAssert`/`Assert.Contains`, not a golden match) for the header, columns, identity, PK, FK+references, INCLUDE index, DEFAULT, CHECK, and the temporal `PERIOD FOR SYSTEM_TIME` / `SYSTEM_VERSIONING = ON` clauses; and `sys.dm_exec_sessions` liveness through the SMO connection.
Graduating this surface exposed and fixed four engine gaps: named inline `CONSTRAINT n DEFAULT (expr)` parsing (the column-constraint switch handled CHECK/REFERENCES/PRIMARY/UNIQUE but not DEFAULT), a `type` / `type_desc` column pair added to `sys.views`, and the catalog views `sys.all_views` / `sys.all_sql_modules` (mirroring `sys.views` / `sys.sql_modules` like `sys.all_objects`), `sys.assemblies` (empty CLR view), and `sys.database_scoped_configurations` (fresh-database defaults) that SMO's Script-As queries read.
