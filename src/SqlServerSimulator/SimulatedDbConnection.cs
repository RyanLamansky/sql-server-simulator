using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

/// <summary>
/// ADO.NET <see cref="DbConnection"/> against a
/// <see cref="SqlServerSimulator.Simulation"/> — qualified because this type
/// carries a field of that name, which an unqualified reference binds to
/// instead. Obtain via <see cref="Simulation.CreateDbConnection"/>; constructor is
/// internal (apps shouldn't materialize the connection without a backing
/// simulation). The class is public so consumers can cast a base-typed
/// <see cref="DbConnection"/> down to subscribe to
/// <see cref="InfoMessage"/> the same way they would against a
/// <c>SqlConnection</c>.
/// </summary>
public sealed class SimulatedDbConnection : DbConnection, ICloneable
{
    internal readonly Simulation Simulation;

    internal SimulatedDbConnection(Simulation simulation)
        : this(simulation, simulation.AllocateSpid())
    {
    }

    /// <summary>
    /// A session under a given SPID: the TDS endpoint's <c>sp_reset_connection</c>
    /// replaces a pooled session with a fresh one that keeps its predecessor's
    /// <c>@@SPID</c>, as real's reset does.
    /// </summary>
    internal SimulatedDbConnection(Simulation simulation, int spid)
    {
        this.Simulation = simulation;
        this.PendingMessages = new PendingMessageQueue(this);
        this.engineCalls = new EngineCalls(this);
        this.Session = new SessionToken(spid)
        {
            Owner = new WeakReference<SimulatedDbConnection>(this, trackResurrection: true),
        };
        this.CurrentDatabase = ResolveInitialDatabase(simulation);
        simulation.RegisterConnection(this);
        // Opening a session is the cheapest already-taken path there is, so it
        // carries the sweep that reclaims sessions whose connection was
        // abandoned without a Dispose.
        _ = simulation.ReclaimAbandonedSessions();
    }

    /// <summary>
    /// This session's identity as every shared structure records it — lock
    /// holds, <c>##temp</c> ownership, the active-SNAPSHOT registry and the
    /// simulation's session list all name the token rather than the connection.
    /// See <see cref="SessionToken"/> for why the indirection is one-way.
    /// </summary>
    internal readonly SessionToken Session;

    /// <summary>
    /// The session's security identity: original login, base database
    /// principal, and impersonation stack. Defaults to the dbo-everywhere
    /// identity (<see cref="SessionSecurityContext.CreateDefault"/>), so an
    /// unauthenticated in-process connection is indistinguishable from today.
    /// Restamped at <see cref="Open"/> when the connection string carries a
    /// <c>User ID</c>, and by the TDS endpoint from the validated login;
    /// mutated by <c>EXECUTE AS</c> / <c>REVERT</c> and module
    /// <c>WITH EXECUTE AS</c>. Read by the identity scalars.
    /// </summary>
    internal SessionSecurityContext Security = SessionSecurityContext.CreateDefault();

    /// <summary>
    /// Picks the database a fresh connection points its
    /// <see cref="CurrentDatabase"/> at. Three-tier resolution:
    /// <list type="number">
    /// <item>The conventional default (<see cref="Simulation.DefaultDatabaseName"/>)
    /// if present — preserves the all-T-SQL "fresh Simulation just works"
    /// path.</item>
    /// <item>Otherwise pick the alphabetically-first user database — predictable
    /// fallback for the multi-import scenario, matching the ordering
    /// <c>sys.databases</c> uses. The always-present system databases
    /// (master / tempdb / model / msdb) are excluded from this pick so a fresh
    /// connection never lands on one by default. Pending real
    /// <c>USE &lt;db&gt;</c> support, the user can still inspect any database
    /// via catalog views regardless of which one a connection's CurrentDatabase
    /// happens to be pointed at.</item>
    /// <item>When no user database exists (only the seeded system databases),
    /// lazily seed the default — the first connection pays the cost of
    /// materializing the default when no import preceded it.</item>
    /// </list>
    /// Only the seed takes the <see cref="Simulation.Databases"/> lock: every
    /// connection a parallel test run opens comes through here, and the
    /// first two tiers read the concurrent dictionary as they find it.
    /// </summary>
    private static Database ResolveInitialDatabase(Simulation simulation)
    {
        if (FirstUserDatabase(simulation) is { } found)
            return found;
        lock (simulation.Databases)
        {
            if (FirstUserDatabase(simulation) is { } seededMeanwhile)
                return seededMeanwhile;
            var seeded = new Database(Simulation.DefaultDatabaseName, simulation.ServerCollation);
            // Already inside lock (simulation.Databases) — use the
            // lock-held registration so the seed gets a stored database_id
            // (the smallest free id ≥ 5, normally 5 on a fresh simulation).
            simulation.RegisterUserDatabaseLocked(seeded);
            return seeded;
        }
    }

    /// <summary>
    /// The first two tiers of <see cref="ResolveInitialDatabase"/>: the
    /// conventional default when present, else the alphabetically-first
    /// database that isn't a system one, else null.
    /// </summary>
    private static Database? FirstUserDatabase(Simulation simulation)
    {
        if (simulation.Databases.TryGetValue(Simulation.DefaultDatabaseName, out var existing))
            return existing;
        Database? first = null;
        string? firstName = null;
        foreach (var (name, database) in simulation.Databases)
        {
            if (!Simulation.SystemDatabaseNames.Contains(name) && (firstName is null || StringComparer.OrdinalIgnoreCase.Compare(name, firstName) < 0))
                (first, firstName) = (database, name);
        }
        return first;
    }

    /// <summary>
    /// Session id. Allocated once at connection construction via
    /// <see cref="Simulation.AllocateSpid"/>; first user connection on a
    /// fresh <see cref="Simulation"/> gets 51, matching SQL Server's
    /// "user SPIDs start at 51" convention. Surfaced in Msg 1205's
    /// deadlock-victim wording (<c>Process ID &lt;N&gt;</c>) and will surface
    /// in <c>@@SPID</c> / <c>sys.dm_exec_sessions.session_id</c> if those
    /// are ever projected.
    /// </summary>
    internal int Spid => this.Session.Spid;

    /// <summary>
    /// Session-scoped <c>@@LOCK_TIMEOUT</c>. Default is <c>-1</c> (wait
    /// indefinitely — probe-confirmed against SQL Server 2025: a fresh
    /// connection reads <c>@@LOCK_TIMEOUT = -1</c> before any explicit
    /// <c>SET LOCK_TIMEOUT</c>). <c>0</c> = fail-fast on first conflict;
    /// positive N = wait up to N ms before raising Msg 1222. Set via
    /// <c>SET LOCK_TIMEOUT &lt;N&gt;</c>.
    /// </summary>
    internal int LockTimeoutMillis = -1;

    /// <summary>
    /// The session's own <see cref="LockTimeoutMillis"/> while an attempt a
    /// statement may give up reads without waiting, which
    /// <c>@@LOCK_TIMEOUT</c> still answers; null otherwise.
    /// </summary>
    internal int? LockTimeoutBehindAttempt;

    /// <summary>
    /// Session-scoped <c>SET TEXTSIZE</c> state: the byte cap applied to
    /// MAX-typed and legacy-LOB values (<c>varchar/nvarchar/varbinary(max)</c>,
    /// <c>text</c>/<c>ntext</c>/<c>image</c>) as they leave the server for the
    /// client — result columns and output parameters; never server-side
    /// computation, variable assignment, or stored data. <c>-1</c> (the
    /// fresh-session default a SqlClient login establishes, and the only
    /// negative preserved verbatim) means unlimited; <c>SET TEXTSIZE 0</c> and
    /// every other negative collapse to 4096. All probe-confirmed against SQL
    /// Server 2025 (2026-07-19). Read by <c>@@TEXTSIZE</c> and stamped onto
    /// each result set at statement production.
    /// </summary>
    internal int TextSize = -1;

    /// <summary>
    /// Session-scoped <c>SET FMTONLY</c> state. While <see langword="true"/>,
    /// statements are described rather than run
    /// (<c>Simulation.TreatmentUnderFmtOnly</c>).
    /// </summary>
    internal bool FmtOnly;

    /// <summary>Whether the describing in progress asks what a cursor over the query sends (browse mode 2), each column under the table or view it was read of.</summary>
    internal bool DescribesCursor;

    /// <summary>The code paths an <c>sp_describe_first_result_set</c> in progress follows through its batch, described under <see cref="FmtOnly"/>; null otherwise.</summary>
    internal FirstResultSetPaths? DescribedPaths;

    /// <summary>
    /// Session-scoped <c>NOCOUNT</c> setting: while <see langword="true"/>
    /// (toggled by top-level <c>SET NOCOUNT ON|OFF</c>, default off) a
    /// statement's rows-affected count is suppressed — the TDS DONE token omits
    /// the <c>DONE_COUNT</c> flag. Load-bearing for the ubiquitous
    /// <c>SET NOCOUNT ON; INSERT …; SELECT SCOPE_IDENTITY()</c> identity-retrieval
    /// pattern (mssql-django, and any ODBC/pyodbc data layer): without the count
    /// suppressed the driver stalls on the INSERT's rowcount result instead of
    /// advancing to the trailing SELECT (probe-confirmed against SQL Server 2025).
    /// </summary>
    internal bool NoCount;

    /// <summary>
    /// Session-scoped <c>QUOTED_IDENTIFIER</c> setting: <see langword="true"/>
    /// (the default, matching SqlClient connections — probe-confirmed
    /// <c>@@OPTIONS &amp; 256</c> is set on a fresh session) tokenizes
    /// <c>"…"</c> as a delimited identifier; <see langword="false"/> as a
    /// varchar string literal. Mutated by top-level
    /// <c>SET QUOTED_IDENTIFIER</c> / <c>SET ANSI_DEFAULTS</c> — even from a
    /// never-taken conditional branch, because SQL Server applies the option
    /// at parse time (probe-confirmed). SETs inside dynamic SQL or a
    /// procedure body do NOT write here (dynamic SQL scopes the change to
    /// its own batch; procedure bodies ignore it entirely).
    /// </summary>
    internal bool QuotedIdentifiers = true;

    /// <summary>
    /// The session's <c>SET FIPS_FLAGGER</c> level (<see cref="Parser.FipsLevel"/>),
    /// which applies as a batch parses, so a statement after the <c>SET</c> in
    /// its own batch is flagged, and the warnings go out as a batch compiles
    /// (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal byte FipsFlagger;

    /// <summary>
    /// Session-scoped <c>ANSI_NULLS</c> setting, surfaced by
    /// <c>SESSIONPROPERTY('ANSI_NULLS')</c>. Defaults to <see langword="true"/>
    /// (a fresh SqlClient session reports 1 — probe-confirmed). A comparison
    /// reads it while parsing to decide whether <c>= NULL</c> is two-valued,
    /// each CREATE stamps it onto the object's <c>SchemaObject.UsesAnsiNulls</c>
    /// capture, and a module invocation swaps that capture in for its body.
    /// Mutated by <c>SET ANSI_NULLS ON|OFF</c> (including the comma-list form)
    /// as it runs; like <c>QUOTED_IDENTIFIER</c>, a SET inside a procedure /
    /// function / trigger body doesn't write here, while one in dynamic SQL
    /// applies to that batch and reverts with it (probed 2026-09-28 against SQL
    /// Server 2025).
    /// </summary>
    internal bool AnsiNulls = true;

    /// <summary>
    /// Session-scoped <c>ANSI_PADDING</c> setting (default <see langword="true"/>),
    /// surfaced by <c>SESSIONPROPERTY('ANSI_PADDING')</c>. Parse-and-discard for
    /// storage semantics; recorded so the option reads back. Scoping matches
    /// <see cref="XactAbort"/>.
    /// </summary>
    internal bool AnsiPadding = true;

    /// <summary>
    /// Session-scoped <c>ANSI_WARNINGS</c> setting (default <see langword="true"/>),
    /// surfaced by <c>SESSIONPROPERTY('ANSI_WARNINGS')</c>. Off, a write
    /// truncates an over-long string silently, no Msg 8153 is sent, and — with
    /// <see cref="Arithabort"/> also off — a divide by zero or an overflow
    /// answers NULL (<c>BatchContext.AbsorbsArithmeticFault</c>). Scoping
    /// matches <see cref="XactAbort"/>.
    /// </summary>
    internal bool AnsiWarnings = true;

    /// <summary>
    /// Session-scoped <c>ARITHABORT</c> setting. Defaults to
    /// <see langword="false"/> — a fresh SqlClient session reports 0
    /// (probe-confirmed), the one option of this family that defaults off.
    /// Surfaced by <c>SESSIONPROPERTY('ARITHABORT')</c>; on, it keeps a divide
    /// by zero or an overflow an error whatever <see cref="AnsiWarnings"/>
    /// says. Scoping matches <see cref="XactAbort"/>.
    /// </summary>
    internal bool Arithabort;

    /// <summary>
    /// Session-scoped <c>ARITHIGNORE</c> setting (default <see langword="false"/>).
    /// On, a divide by zero or an overflow that <see cref="AnsiWarnings"/> and
    /// <see cref="Arithabort"/> both off answer with NULL sends no Msg 3606 /
    /// 3607 after it; with either of them on it changes nothing (probed
    /// 2026-09-28 against SQL Server 2025). Scoping matches
    /// <see cref="XactAbort"/>.
    /// </summary>
    internal bool ArithIgnore;

    /// <summary>
    /// Session-scoped <c>CONCAT_NULL_YIELDS_NULL</c> setting (default
    /// <see langword="true"/>), surfaced by
    /// <c>SESSIONPROPERTY('CONCAT_NULL_YIELDS_NULL')</c>, and captured while
    /// parsing by each string <c>+</c>. Scoping matches <see cref="XactAbort"/>.
    /// </summary>
    internal bool ConcatNullYieldsNull = true;

    /// <summary>
    /// Session-scoped <c>NUMERIC_ROUNDABORT</c> setting (default
    /// <see langword="false"/>), surfaced by
    /// <c>SESSIONPROPERTY('NUMERIC_ROUNDABORT')</c>; when set, a lost
    /// fractional digit is Msg 8115 (<c>Cast.RejectRoundingUnderRoundAbort</c>).
    /// Scoping matches <see cref="XactAbort"/>.
    /// </summary>
    internal bool NumericRoundabort;

    /// <summary>
    /// Session-scoped <c>SET NO_BROWSETABLE</c> (default off), which SqlClient
    /// wraps a <c>CommandBehavior.KeyInfo</c> command in: while on, a SELECT
    /// statement's result carries its base tables' key and rowversion columns
    /// as hidden trailing columns plus the browse metadata (see
    /// <c>Selection.BrowseInfoFor</c>). A plan parsed under it is never cached.
    /// </summary>
    internal bool NoBrowseTable;

    /// <summary>
    /// The <c>SET</c> switches that change nothing else here but that
    /// <c>DBCC USEROPTIONS</c> lists while on.
    /// </summary>
    internal ListedOnlyOptions ListedOnlyOptions;

    /// <summary>
    /// <c>SET STATISTICS IO</c> / <c>TIME</c>: while on, each statement is
    /// followed by its Msg 3615 table lines / Msg 3612 execution times, and
    /// each compile by a Msg 3613 (<see cref="StatementIo"/>,
    /// <c>Simulation.StatisticsMessages</c>). A module body's <c>SET</c>
    /// reverts when it returns.
    /// </summary>
    internal bool StatisticsIo, StatisticsTime;

    /// <summary>
    /// What the statement running in the innermost frame that reports for
    /// itself has read, while <see cref="StatisticsIo"/> is on; null
    /// otherwise, which is what every read path tests. A procedure, trigger
    /// or dynamic-SQL statement installs its own for its duration and restores
    /// its caller's; a function or view body inlines, adding to its caller's.
    /// </summary>
    internal Parser.IoStatistics? StatementIo;

    /// <summary>
    /// The time this session has spent in <c>WAITFOR</c>, in
    /// <see cref="TimeSpan"/> ticks, which <c>STATISTICS TIME</c> takes out of
    /// a statement's CPU time.
    /// </summary>
    internal long WaitedTicks;

    /// <summary>
    /// <see cref="WaitedTicks"/> and the time the runtime has paused every
    /// thread to collect garbage, in ticks: what a statement's elapsed time
    /// counts that ran none of its work, taken out of its CPU time as the
    /// difference across the statement. A collection is the simulator's own
    /// cost and no part of the server's, and a parallel test run's frequent
    /// ones would otherwise reach Query Store's capture budget in place of
    /// the statement's own work.
    /// </summary>
    internal long IdleTicks => this.WaitedTicks + GC.GetTotalPauseDuration().Ticks;

    /// <summary>
    /// Whether this connection serves a TDS session, whose response gives
    /// every statement a DONE token of its own, each naming the statement's
    /// kind (see <see cref="StatementDoneKind"/>). While set, the engine sends
    /// an outcome for each statement that would otherwise produce none — a
    /// <c>SET</c>, a <c>BEGIN TRANSACTION</c>, an <c>IF</c> condition — and
    /// brackets every procedure call in scope markers. In-process consumers
    /// ignore both, so an in-process connection doesn't produce them.
    /// </summary>
    internal bool FramesEveryStatement;

    /// <summary>
    /// Whether this connection serves a MARS session its client asked for —
    /// over the endpoint, or by its connection string — where a transaction a
    /// batch begins by SQL text is scoped to that batch: one still open when
    /// the batch ends is rolled back, with Msg 3997 after a SQL batch and
    /// silently after an RPC (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    internal bool ScopesTransactionsToBatch;

    /// <summary>
    /// Whether this session runs MARS: the in-process connection always does,
    /// a TDS session when its client asked for it. Outside MARS a session in a
    /// transaction locks a local temp table exclusively whatever it does with
    /// it (<c>BatchContext.AcquireLocalTempLock</c>).
    /// </summary>
    internal bool RunsMars = true;

    /// <summary>
    /// The batch a <c>WRITETEXT BULK</c> or <c>UPDATETEXT BULK</c> suspended
    /// while it waits for its data, which the session's next request resumes
    /// in place of its own; null when none waits.
    /// </summary>
    internal SimulatedBulkTextRequest? ParkedBulkText;

    /// <summary>
    /// Ends a batch <see cref="ParkedBulkText"/> holds without resuming it, as
    /// an attention, the session's end or a request real can't take in its
    /// place does: the batch unwinds where it waits.
    /// </summary>
    internal void AbandonParkedBulkText()
    {
        if (Interlocked.Exchange(ref this.ParkedBulkText, null) is { Batch: { } batch })
            batch.Dispose();
    }

    /// <summary>
    /// A transaction-manager request — the in-process <c>BeginTransaction</c>,
    /// <c>Commit</c>, <c>Rollback</c> or <c>Save</c> stands in for one —
    /// arriving while a bulk form waits for its data ends the session, as on
    /// real: Msg 4014, Msg 3621 and Msg 596, the waiting batch abandoned and
    /// its transaction rolled back (probed 2026-10-07 against SQL Server
    /// 2025, whatever the statement sat in).
    /// </summary>
    internal void RefuseTransactionRequestWhileBulkTextWaits()
    {
        if (this.ParkedBulkText is null)
            return;
        var fatal = SimulatedSqlException.NetworkInputFatal();
        fatal.ResolveDiagnostics(1, 0, "");
        var ended = SimulatedSqlException.FromErrors([.. fatal.Errors, SimulatedSqlException.AttentionStatementTerminatedMessage(this), .. SimulatedSqlException.SessionKilled().Errors]);
        this.Close();
        throw ended;
    }

    /// <summary>
    /// The requests this session is serving (see <see cref="SessionRequest"/>)
    /// that are still running or still outstanding: over TDS, the MARS
    /// requests received and not yet fully answered — executing, waiting for
    /// the execution gate, or still sending a response — and in process, the
    /// commands still running or whose readers haven't read past their
    /// batch's end. Guarded by <see cref="requestsGate"/>.
    /// </summary>
    private readonly List<SessionRequest> pendingRequests = [];

    private readonly Lock requestsGate = new();

    /// <summary>
    /// The request whose statements are running now, if any; MARS rules weigh
    /// the rest of <see cref="pendingRequests"/> against it.
    /// </summary>
    internal SessionRequest? ExecutingRequest;

    /// <summary>
    /// A transaction another request ended — a Msg 3981 abort or a rollback —
    /// while requests working on it were running; every request arriving until
    /// they have finished is Msg 3989 (probed 2026-10-06 against SQL Server
    /// 2025). 0 for none.
    /// </summary>
    private long abandonedTransactionId;

    /// <summary>
    /// The session's settings as its last finished request left them, which
    /// the next request to execute starts from and <c>sys.dm_exec_sessions</c>
    /// reports — even while a request has changed its own copy (probed
    /// 2026-10-06 against SQL Server 2025). Null while the connection's own
    /// fields are the published settings: outside MARS, and in process until
    /// a request starts while another is unfinished.
    /// </summary>
    internal SessionSettings? PublishedSettings;

    /// <summary>
    /// The request whose execution state the connection's own fields hold —
    /// the last to run — or null when they hold the session's published
    /// state. A request leaves its state there when it stops running, and
    /// only parks it once another needs the fields
    /// (<see cref="ResumeRequest"/>), so requests that never overlap pay
    /// nothing.
    /// </summary>
    private SessionRequest? occupant;

    /// <summary>
    /// Counts a request in: a TDS MARS request as it arrives, an in-process
    /// command as it starts, which also enlists it in the open transaction.
    /// <paramref name="consumed"/> is false for an in-process reader, which
    /// stays outstanding until it has read past its end.
    /// </summary>
    internal SessionRequest BeginSessionRequest(bool inProcess, bool consumed = true)
    {
        var request = new SessionRequest(inProcess, consumed);
        if (inProcess)
            request.EnlistedTransactionId = this.CurrentTransaction?.TransactionId ?? 0;
        lock (this.requestsGate)
        {
            // An in-process request takes the lowest number no outstanding one
            // holds, as SqlClient reuses a closed reader's logical session.
            if (inProcess && this.pendingRequests.Count != 0)
            {
                for (var taken = true; taken;)
                {
                    taken = false;
                    foreach (var pending in this.pendingRequests)
                    {
                        if (pending.RequestId == request.RequestId && !pending.Consumed)
                        {
                            request.RequestId++;
                            taken = true;
                        }
                    }
                }
            }
            this.pendingRequests.Add(request);
        }
        return request;
    }

    /// <summary>
    /// Ends a request's run on the server, its response all gone out,
    /// publishing its settings over the session's when other requests have
    /// overlapped it. An in-process request ends while it is running, leaving
    /// the connection's fields the published settings.
    /// </summary>
    internal void EndSessionRequest(SessionRequest request)
    {
        lock (this.requestsGate)
        {
            if (request.Finished || !(request.Consumed ? this.pendingRequests.Remove(request) : this.pendingRequests.Contains(request)))
                return;
            request.Finished = true;
            if (this.PublishedSettings is not { } published)
            {
                if (ReferenceEquals(this.occupant, request))
                {
                    this.occupant = null;
                    this.RequestLockOwner = null;
                }
                // Nothing overlapped the request, so nothing else holds what
                // it started from.
                if (request.StartSettings is { } unshared)
                {
                    request.StartSettings = null;
                    this.spareStartSettings = unshared;
                }
                return;
            }
            var running = ReferenceEquals(this.occupant, request) && !request.Parked;
            if ((running ? SessionSettings.Capture(this) : request.Settings) is { } settings)
                this.PublishedSettings = published = settings.PublishOver(published, request.StartSettings ?? published);
            if (!running)
                return;
            published.ApplyTo(this);
            this.occupant = null;
            this.RequestLockOwner = null;
            if (!request.InProcess)
                return;
            foreach (var pending in this.pendingRequests)
            {
                if (!pending.Finished)
                    return;
            }
            // Nothing else is unfinished: the connection's fields are the
            // published settings again.
            this.PublishedSettings = null;
        }
    }

    /// <summary>Records that the client has read past the end of a request's response.</summary>
    internal void ConsumeRequest(SessionRequest request)
    {
        lock (this.requestsGate)
        {
            request.Consumed = true;
            if (request.Finished)
                _ = this.pendingRequests.Remove(request);
        }
    }

    /// <summary>
    /// An in-process reader's start settings that no other command came to
    /// need, kept for the next reader to refill rather than allocate.
    /// </summary>
    private SessionSettings? spareStartSettings;

    /// <summary>The connection's settings now, in the spare instance when there is one.</summary>
    private SessionSettings TakeStartSettings()
    {
        if (this.spareStartSettings is not { } spare)
            return SessionSettings.Capture(this);
        this.spareStartSettings = null;
        spare.Refill(this);
        return spare;
    }

    /// <summary>
    /// Makes <paramref name="request"/> the one executing: the request that
    /// last ran parks its state, and this one takes the connection's fields
    /// back from where it parked its own, or, executing for the first time,
    /// starts from the session's published settings and enlists in the open
    /// transaction. Each request so works on its own copy of the session's
    /// settings, <c>@@ROWCOUNT</c>, <c>@@ERROR</c>, cancellation scope and
    /// the transaction its batch began, between its statements as another
    /// runs (probed 2026-10-06 against SQL Server 2025). Called before each
    /// stretch of a request's execution — under the TDS endpoint's execution
    /// gate, or as an in-process command's outcome stream advances.
    /// </summary>
    internal void ResumeRequest(SessionRequest request)
    {
        this.JoinBackgroundProduction();
        this.ExecutingRequest = request;
        if (ReferenceEquals(this.occupant, request))
        {
            // Parked with nothing run since: its settings are still the
            // connection's.
            if (request.Parked)
            {
                request.Parked = false;
                this.RestoreExecution(request);
            }
            return;
        }
        var prior = this.occupant;
        if (prior is { Parked: false, Finished: false })
            this.ParkRequest(prior);
        this.occupant = request;
        // The first overlap in process: the request that was running began
        // from the published settings, which the connection's fields held.
        var published = this.PublishedSettings ??= prior?.StartSettings;
        if (request.Parked)
        {
            request.Parked = false;
            (request.Settings ?? published)?.ApplyTo(this);
            this.RestoreExecution(request);
            return;
        }
        if (prior is not null)
            published?.ApplyTo(this);
        // An in-process reader may still be running when another command
        // starts, which then starts from what this one started from.
        request.StartSettings = published ?? (request.Consumed ? null : this.TakeStartSettings());
        request.EnlistedTransactionId = this.CurrentTransaction?.TransactionId ?? 0;
        // Beside another unfinished request, this one holds its own statements'
        // locks apart from that one's.
        if (this.pendingRequests.Count > 1 && this.HasOtherUnfinishedRequest(request))
            request.LockOwner = new SessionToken(this.Session.Spid) { Owner = this.Session.Owner, RunningMember = this.Session, IsRequestOwner = true };
        this.RequestLockOwner = request.LockOwner;
        this.LockOwner.RequestParked = false;
    }

    /// <summary>Whether a request of this session other than <paramref name="request"/> is still running on the server.</summary>
    private bool HasOtherUnfinishedRequest(SessionRequest request)
    {
        lock (this.requestsGate)
        {
            foreach (var pending in this.pendingRequests)
            {
                if (pending != request && !pending.Finished)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Takes over the request a pooled connection's reset is executing on a
    /// MARS session: the request goes on as this fresh session's, from its
    /// settings.
    /// </summary>
    internal void AdoptRequest(SessionRequest request)
    {
        lock (this.requestsGate)
            this.pendingRequests.Add(request);
        this.ExecutingRequest = request;
        this.occupant = request;
        this.RequestLockOwner = request.LockOwner;
        request.StartSettings = this.PublishedSettings;
        request.EnlistedTransactionId = 0;
    }

    /// <summary>
    /// Stops executing <paramref name="request"/> for another to run, parking
    /// its state at once: the TDS endpoint's request stepping out of the
    /// execution gate, whose state no other thread may read off the
    /// connection's fields later.
    /// </summary>
    internal void SuspendRequest(SessionRequest request, bool finished = false)
    {
        if (ReferenceEquals(this.occupant, request) && !request.Parked)
            this.ParkRequest(request, finished);
        this.ExecutingRequest = null;
    }

    /// <summary>
    /// Moves the connection's per-request state into <paramref name="request"/>.
    /// A request that has <paramref name="finished"/> leaves the session any
    /// transaction its batch left open, as a cancelled one does.
    /// </summary>
    private void ParkRequest(SessionRequest request, bool finished = false)
    {
        // What the request holds is no longer the running statement's.
        this.LockOwner.RequestParked = true;
        request.Settings = SessionSettings.Capture(this);
        request.TransactionIdAtExecutionStart = this.TransactionIdAtExecutionStart;
        request.AttentionEndedWrite = this.AttentionEndedWrite;
        request.CancelledUnderXactAbort = this.CancelledUnderXactAbort;
        request.CursorsDeclaredInExecution = this.CursorsDeclaredInExecution;
        var session = this.Session;
        request.BatchText = session.BatchText;
        request.StatementStartIndex = session.StatementStartIndex;
        request.RequestStartUtc = session.RequestStartUtc;
        request.CurrentCommand = session.CurrentCommand;
        request.OpenTryFrames = this.OpenTryFrames;
        request.EnclosingCatchError = this.EnclosingCatchError;
        request.NestingLevel = this.NestingLevel;
        request.ExecutesqlLevels = this.ExecutesqlLevels;
        request.ExecutesqlCallerLevels = this.ExecutesqlCallerLevels;
        request.TemporaryModuleCallerDatabase = this.TemporaryModuleCallerDatabase;
        this.OpenTryFrames = 0;
        this.EnclosingCatchError = null;
        this.NestingLevel = 0;
        this.ExecutesqlLevels = this.ExecutesqlCallerLevels = 0;
        this.TemporaryModuleCallerDatabase = null;
        // A statement suspended mid-way keeps what it pinned and timed.
        var statement = request.Statement ??= new();
        statement.Io = this.StatementIo;
        this.StatementIo = null;
        if (session.AwaitingClientRequest == request.RequestId)
        {
            statement.AwaitingClient = true;
            session.AwaitingClientRequest = -1;
        }
        this.ParkStatementRegistrations(statement);
        request.ImpersonationFrames = finished ? null : this.Security.TakeRequestFrames();
        request.ModuleTempTables = finished ? null : this.TakeModuleTempTables();
        if (this.PendingMessages.Count != 0)
        {
            request.PendingMessages = [.. this.PendingMessages];
            this.PendingMessages.Clear();
        }
        // A transaction the request's batch began goes with it; a
        // transaction-manager request runs no batch.
        if (!finished && request.Scope is not null && this.CurrentTransaction is { } open && open.TransactionId > this.TransactionIdAtExecutionStart)
        {
            request.Transaction = open;
            this.CurrentTransaction = request.DisplacedTransaction;
        }
        else
        {
            request.Transaction = null;
        }
        request.DisplacedTransaction = null;
        Volatile.Write(ref this.executionScope, ExecutionScope.Parked);
        this.RequestLockOwner = null;
        request.Parked = true;
    }

    /// <summary>
    /// Moves the LOB epoch and statement snapshot of the request's statement
    /// suspended mid-way off the session's running-statement registrations
    /// onto its parked ones, where the LOB reclamation and the version sweep
    /// still see them while another request's statements register their own.
    /// </summary>
    private void ParkStatementRegistrations(ParkedStatement statement)
    {
        var session = this.Session;
        var epoch = Volatile.Read(ref session.StatementEpoch);
        var snapshot = Volatile.Read(ref session.StatementSnapshotXid);
        if (epoch == long.MaxValue && snapshot == long.MaxValue)
            return;
        statement.Epoch = epoch;
        statement.SnapshotXid = snapshot;
        // Published parked before it leaves the running slot, so a sweep in
        // between sees it in one or the other.
        lock (this.requestsGate)
        {
            _ = Interlocked.Exchange(ref session.ParkedStatementEpoch, Math.Min(session.ParkedStatementEpoch, epoch));
            _ = Interlocked.Exchange(ref session.ParkedStatementSnapshotXid, Math.Min(session.ParkedStatementSnapshotXid, snapshot));
        }
        Volatile.Write(ref session.StatementEpoch, long.MaxValue);
        Volatile.Write(ref session.StatementSnapshotXid, long.MaxValue);
    }

    /// <summary>Undoes <see cref="ParkStatementRegistrations"/> as the request runs again.</summary>
    private void RestoreStatementRegistrations(ParkedStatement statement)
    {
        if (statement.Epoch == long.MaxValue && statement.SnapshotXid == long.MaxValue)
            return;
        var session = this.Session;
        _ = Interlocked.Exchange(ref session.StatementEpoch, statement.Epoch);
        _ = Interlocked.Exchange(ref session.StatementSnapshotXid, statement.SnapshotXid);
        statement.Epoch = long.MaxValue;
        statement.SnapshotXid = long.MaxValue;
        lock (this.requestsGate)
        {
            long epoch = long.MaxValue, snapshot = long.MaxValue;
            foreach (var pending in this.pendingRequests)
            {
                if (pending.Statement is not { } parked)
                    continue;
                epoch = Math.Min(epoch, parked.Epoch);
                snapshot = Math.Min(snapshot, parked.SnapshotXid);
            }
            Volatile.Write(ref session.ParkedStatementEpoch, epoch);
            Volatile.Write(ref session.ParkedStatementSnapshotXid, snapshot);
        }
    }

    /// <summary>Gives the connection back the per-request state <see cref="ParkRequest"/> took.</summary>
    private void RestoreExecution(SessionRequest request)
    {
        this.TransactionIdAtExecutionStart = request.TransactionIdAtExecutionStart;
        this.AttentionEndedWrite = request.AttentionEndedWrite;
        this.CancelledUnderXactAbort = request.CancelledUnderXactAbort;
        this.CursorsDeclaredInExecution = request.CursorsDeclaredInExecution;
        var session = this.Session;
        session.BatchText = request.BatchText;
        session.StatementStartIndex = request.StatementStartIndex;
        session.RequestStartUtc = request.RequestStartUtc;
        session.CurrentCommand = request.CurrentCommand ?? session.CurrentCommand;
        this.OpenTryFrames = request.OpenTryFrames;
        this.EnclosingCatchError = request.EnclosingCatchError;
        this.NestingLevel = request.NestingLevel;
        this.ExecutesqlLevels = request.ExecutesqlLevels;
        this.ExecutesqlCallerLevels = request.ExecutesqlCallerLevels;
        this.TemporaryModuleCallerDatabase = request.TemporaryModuleCallerDatabase;
        if (request.ImpersonationFrames is { } frames)
        {
            request.ImpersonationFrames = null;
            this.Security.RestoreRequestFrames(frames);
        }
        if (request.ModuleTempTables is { } tables)
        {
            request.ModuleTempTables = null;
            foreach (var table in tables)
                this.ReinstateTempTable(table);
        }
        if (request.PendingMessages is { } queued)
        {
            request.PendingMessages = null;
            foreach (var message in queued)
                this.PendingMessages.Enqueue(message);
        }
        if (request.Transaction is { Ended: false } own)
        {
            request.DisplacedTransaction = this.CurrentTransaction;
            this.CurrentTransaction = own;
        }
        request.Transaction = null;
        Volatile.Write(ref this.executionScope, request.Scope ?? ExecutionScope.Parked);
        if (request.Statement is { } statement)
        {
            this.StatementIo = statement.Io;
            statement.Io = null;
            if (statement.AwaitingClient)
            {
                statement.AwaitingClient = false;
                session.AwaitingClientRequest = request.RequestId;
            }
            this.RestoreStatementRegistrations(statement);
        }
        this.RequestLockOwner = request.LockOwner;
        this.LockOwner.RequestParked = false;
    }

    /// <summary>
    /// The requests of this session that are running on the server but parked
    /// while another runs, with the state <c>sys.dm_exec_requests</c> reports
    /// for each.
    /// </summary>
    internal SessionRequest[] ParkedRequests()
    {
        if (this.pendingRequests.Count == 0)
            return [];
        lock (this.requestsGate)
        {
            List<SessionRequest>? parked = null;
            foreach (var request in this.pendingRequests)
            {
                if (request is { Finished: false, Parked: true } && request != this.ExecutingRequest)
                    (parked ??= []).Add(request);
            }
            return parked is null ? [] : [.. parked];
        }
    }

    /// <summary>
    /// Whether the client has another request outstanding — in
    /// <paramref name="transactionId"/>, when given — beside the executing
    /// one: over TDS what the client counted in the executing request's
    /// header, which only counts toward a transaction the request itself
    /// works in; in process, a reader that hasn't read past its end.
    /// </summary>
    internal bool OtherRequestsOutstanding(long transactionId = 0)
    {
        if (this.ExecutingRequest is { InProcess: false } wire)
            return wire.OutstandingRequestCount > 1 && (transactionId == 0 || wire.EnlistedTransactionId == transactionId);
        if (this.pendingRequests.Count <= (this.ExecutingRequest is null ? 0 : 1))
            return false;
        lock (this.requestsGate)
        {
            foreach (var request in this.pendingRequests)
            {
                if (request != this.ExecutingRequest && !request.Consumed && (transactionId == 0 || request.EnlistedTransactionId == transactionId))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// How long a request waits on another sending a DML statement's
    /// <c>OUTPUT</c> rows before Msg 3980 refuses it: real's deadlock monitor
    /// refuses it at its next pass, which came 3.8 to 5.0 seconds in (probed
    /// 2026-10-09 against SQL Server 2025), so a shorter <c>CommandTimeout</c>
    /// expires first, and a reader draining the rows meanwhile lets the
    /// request run.
    /// </summary>
    internal static readonly TimeSpan SessionBusyWait = TimeSpan.FromSeconds(4);

    /// <summary>Whether a request other than <paramref name="asking"/> holds the session sending a DML statement's <c>OUTPUT</c> rows, or mid-statement (<see cref="SessionRequest.MidStatement"/>).</summary>
    internal bool SessionHeldByOtherRequest(SessionRequest? asking)
    {
        if (this.pendingRequests.Count <= (asking is null ? 0 : 1))
            return false;
        lock (this.requestsGate)
        {
            foreach (var request in this.pendingRequests)
            {
                if (request != asking && !request.Finished && (request.HoldsSession || request.MidStatement))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Waits, before <paramref name="asking"/> starts, while another request
    /// holds the session sending a DML statement's <c>OUTPUT</c> rows — up to
    /// <see cref="SessionBusyWait"/>, after which <see cref="RefuseNewRequest"/>
    /// refuses it with Msg 3980, or until <paramref name="timeout"/> (none when
    /// null) expires first, which ends it with the timeout's Msg -2 — or until
    /// <paramref name="stop"/> says the asker went away.
    /// </summary>
    internal async ValueTask AwaitSessionAsync(SessionRequest? asking, TimeSpan? timeout, Func<bool>? stop = null)
    {
        var started = Environment.TickCount64;
        while (this.KeepsAwaitingSession(asking, timeout, stop, started))
            await Task.Delay(SessionBusyPoll).ConfigureAwait(false);
    }

    /// <summary><see cref="AwaitSessionAsync"/> for a caller that runs the engine synchronously, in process.</summary>
    internal void AwaitSession(SessionRequest? asking, TimeSpan? timeout)
    {
        if (!this.SessionHeldByOtherRequest(asking))
            return;
        // The reader it waits for may be another thread's, which reads on only
        // in its turn.
        // A command that runs meanwhile is a request of its own, so none is
        // executing by the time it can.
        var executing = this.ExecutingRequest;
        this.ExecutingRequest = null;
        var steppedOut = this.engineCalls.StepOut();
        if (steppedOut is null)
            this.ExecutingRequest = executing;
        try
        {
            var started = Environment.TickCount64;
            while (this.KeepsAwaitingSession(asking, timeout, stop: null, started))
                Thread.Sleep(SessionBusyPoll);
        }
        finally
        {
            // Refused where another thread closes the connection, for which
            // the command finds itself cancelled.
            if (steppedOut is not null && this.engineCalls.StepIn(steppedOut) && asking is not null)
                this.ResumeRequest(asking);
        }
    }

    private const int SessionBusyPoll = 25;

    private bool KeepsAwaitingSession(SessionRequest? asking, TimeSpan? timeout, Func<bool>? stop, long started)
    {
        if (!this.SessionHeldByOtherRequest(asking) || stop?.Invoke() == true)
            return false;
        var waited = TimeSpan.FromMilliseconds(Environment.TickCount64 - started);
        if (timeout is { } limit && limit < SessionBusyWait && waited >= limit)
            throw SimulatedSqlException.ExecutionTimeoutExpired();
        return waited < SessionBusyWait;
    }

    /// <summary>
    /// The error a request starting now meets because of another still
    /// running, or null: Msg 3980 while one is sending a DML statement's
    /// <c>OUTPUT</c> rows, Msg 15386 once after one changed the session's
    /// security context, Msg 3989 while one works on a transaction another
    /// request ended under it.
    /// </summary>
    internal SimulatedSqlException? RefuseNewRequest()
    {
        // The common case, nothing beside the asking request, takes no lock:
        // one counted in meanwhile hasn't run, so can refuse nothing.
        if (this.pendingRequests.Count <= (this.ExecutingRequest is null ? 0 : 1))
            return null;
        lock (this.requestsGate)
        {
            var abandoned = false;
            foreach (var request in this.pendingRequests)
            {
                if (request == this.ExecutingRequest || request.Finished)
                    continue;
                if (request.HoldsSession || request.MidStatement)
                    return SimulatedSqlException.RequestWhileSessionBusy();
                if (request.ChangedSecurityContext)
                {
                    request.ChangedSecurityContext = false;
                    return SimulatedSqlException.SecurityContextChangingInAnotherBatch();
                }
                abandoned |= this.abandonedTransactionId != 0 && request.EnlistedTransactionId == this.abandonedTransactionId;
            }
            if (abandoned)
                return SimulatedSqlException.RequestWithoutValidTransactionDescriptor();
            this.abandonedTransactionId = 0;
        }
        return null;
    }

    /// <summary>
    /// Refuses a change of the session's security context while another
    /// request still runs, one whose rows the client has yet to read included.
    /// </summary>
    internal void RefuseSecurityContextChangeBesideRequests(bool reverting)
    {
        if (this.pendingRequests.Count <= (this.ExecutingRequest is null ? 0 : 1))
            return;
        lock (this.requestsGate)
        {
            foreach (var request in this.pendingRequests)
            {
                if (request != this.ExecutingRequest && !request.Finished)
                    throw SimulatedSqlException.SecurityContextChangeBesideAnotherBatch(reverting);
            }
        }
    }

    /// <summary>
    /// A commit ending <paramref name="transaction"/> (state 1), a save
    /// point in it (state 2) or a rollback to one it has (state 3), by SQL
    /// text or through the API, while another request working on it is
    /// outstanding: real refuses it with Msg 3981 and rolls the transaction
    /// back, while a rollback of the whole goes ahead (probed 2026-09-30,
    /// 2026-10-06 and 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal void RefuseTransactionOperationWithRequestsPending(SimulatedDbTransaction transaction, byte state)
    {
        if (!this.OtherRequestsOutstanding(transaction.TransactionId))
            return;
        transaction.EndRollback();
        this.LastErrorNumber = 3981;
        throw SimulatedSqlException.TransactionOperationWithPendingRequests(state);
    }

    /// <summary>
    /// A transaction rolled back while other requests working on it are still
    /// running: each ends with Msg 3998, and until they have every request
    /// arriving is Msg 3989 (probed 2026-10-06 against SQL Server 2025). One
    /// whose response has all gone out is untouched, however much of it the
    /// client has yet to read.
    /// </summary>
    internal void NoteTransactionRolledBack(SimulatedDbTransaction transaction)
    {
        lock (this.requestsGate)
        {
            foreach (var request in this.pendingRequests)
            {
                if (request == this.ExecutingRequest || request.Finished || request.EnlistedTransactionId != transaction.TransactionId)
                    continue;
                request.TransactionEndedUnder = true;
                this.abandonedTransactionId = transaction.TransactionId;
            }
        }
    }

    /// <summary>
    /// The MARS refusals a transaction-manager request meets on real, for the
    /// in-process API calls that stand in for one: an open reader is a
    /// pending request, and the error is reported at line 1 as real reports
    /// a transaction-manager request's.
    /// </summary>
    internal void RefuseApiRequest()
    {
        this.JoinBackgroundProduction();
        this.AwaitSession(this.ExecutingRequest, timeout: null);
        if (this.RefuseNewRequest() is { } refused)
            throw AtLineOne(refused);
    }

    /// <summary>
    /// <see cref="RefuseTransactionOperationWithRequestsPending"/> for an
    /// in-process API commit or save, reported at line 1 (see
    /// <see cref="RefuseApiRequest"/>).
    /// </summary>
    internal void RefuseApiTransactionOperation(SimulatedDbTransaction transaction, byte state)
    {
        try
        {
            this.RefuseTransactionOperationWithRequestsPending(transaction, state);
        }
        catch (SimulatedSqlException refused)
        {
            throw AtLineOne(refused);
        }
    }

    internal static SimulatedSqlException AtLineOne(SimulatedSqlException error)
    {
        error.ResolveDiagnostics(1, 0, "");
        return error;
    }

    /// <summary>
    /// Rolls back the session's open transaction and each one a parked
    /// request's batch began, as ending the session does.
    /// </summary>
    private void RollBackTransactions()
    {
        // A transaction other sessions share goes on without this one (probed
        // 2026-10-07 against SQL Server 2025: it outlives the session that
        // began it).
        if (this.CurrentTransaction is { } open && (open.Members is null || !open.Detach(this)))
            open.EndRollback();
        SessionRequest[] pending;
        lock (this.requestsGate)
            pending = [.. this.pendingRequests];
        foreach (var request in pending)
        {
            if (request.Transaction is { Ended: false } own)
                own.EndRollback();
            request.Transaction = null;
        }
    }

    /// <summary>Forgets every pending request, as closing the session does.</summary>
    private void ForgetRequests()
    {
        this.RollBackTransactions();
        lock (this.requestsGate)
            this.pendingRequests.Clear();
        this.ExecutingRequest = null;
        this.RequestLockOwner = null;
        this.abandonedTransactionId = 0;
        Volatile.Write(ref this.Session.ParkedStatementEpoch, long.MaxValue);
        Volatile.Write(ref this.Session.ParkedStatementSnapshotXid, long.MaxValue);
    }

    /// <summary>
    /// Session-scoped <c>XACT_ABORT</c> setting (default
    /// <see langword="false"/>, surfaced as <c>@@OPTIONS &amp; 16384</c>).
    /// While on, a run-time error that would otherwise terminate only its own
    /// statement instead ends the batch and rolls the session's whole
    /// transaction stack back; caught by a <c>TRY</c> frame it leaves the
    /// transaction doomed instead
    /// (<see cref="SimulatedDbTransaction.Doomed"/>). It also decides whether a
    /// client attention (or an <c>ExecuteReader</c> caller's <c>Cancel()</c>)
    /// rolls an open transaction back. A procedure / trigger / dynamic-SQL
    /// body's own SET applies inside the body and reverts when it returns — see
    /// <see cref="SessionOptionScope"/>.
    /// </summary>
    internal bool XactAbort;

    /// <summary>
    /// Session-scoped <c>IMPLICIT_TRANSACTIONS</c> setting (default
    /// <see langword="false"/>, surfaced as <c>@@OPTIONS &amp; 2</c>). While on,
    /// a statement that reads or writes an object opens a transaction when
    /// none is open, which stays open until a <c>COMMIT</c> or
    /// <c>ROLLBACK</c> — see <c>BatchContext.BeginImplicitTransaction</c>.
    /// Scoping matches <see cref="XactAbort"/>, and a procedure or dynamic
    /// batch ending with it on raises no Msg 266 for the transaction count it
    /// changed (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal bool ImplicitTransactions;

    /// <summary>
    /// Session-scoped <c>CURSOR_CLOSE_ON_COMMIT</c> setting (default
    /// <see langword="false"/>, surfaced as <c>@@OPTIONS &amp; 4</c>). While
    /// on, ending a transaction by <c>COMMIT</c> or <c>ROLLBACK</c> closes
    /// every cursor opened inside it. Scoping matches <see cref="XactAbort"/>
    /// (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal bool CursorCloseOnCommit;

    /// <summary>
    /// Session-scoped <c>ANSI_NULL_DFLT_ON</c> / <c>ANSI_NULL_DFLT_OFF</c> pair
    /// (<c>@@OPTIONS &amp; 1024</c> / <c>2048</c>): what a <c>CREATE TABLE</c>
    /// column that states neither <c>NULL</c> nor <c>NOT NULL</c> gets. Setting
    /// either on turns the other off, and with both off the database's
    /// <c>ANSI_NULL_DEFAULT</c> option decides. A fresh SqlClient session has
    /// <see cref="AnsiNullDefaultOn"/> set. Scoping matches
    /// <see cref="XactAbort"/> (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal bool AnsiNullDefaultOn = true, AnsiNullDefaultOff;

    /// <summary>
    /// Session-scoped <c>SET NOEXEC</c>: while on, each statement compiles —
    /// raising what compiling raises — but doesn't run, <c>SET NOEXEC OFF</c>
    /// alone excepted. Scoping matches <see cref="XactAbort"/> (probed
    /// 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal bool NoExec;

    /// <summary>
    /// Session-scoped <c>SET SHOWPLAN_TEXT</c> / <c>_ALL</c> / <c>_XML</c>:
    /// while one is on, a batch compiles as under <see cref="NoExec"/> —
    /// running nothing but the <c>SET</c> turning it off — and answers its
    /// statements' plans in place of their results.
    /// </summary>
    internal ShowplanMode Showplan;

    /// <summary>
    /// Session-scoped <c>SET PARSEONLY</c>: while on, a batch is only checked
    /// for syntax — nothing binds and nothing runs. Applied while the batch
    /// parses, as <c>QUOTED_IDENTIFIER</c> is, so it governs the whole batch
    /// that sets it and a batch turning it off runs (probed 2026-09-28 against
    /// SQL Server 2025).
    /// </summary>
    internal bool ParseOnly;

    /// <summary>
    /// Session-scoped <c>SET DEADLOCK_PRIORITY</c> in -10..10 (<c>LOW</c> -5,
    /// <c>NORMAL</c> 0, <c>HIGH</c> 5), read by
    /// <c>sys.dm_exec_sessions.deadlock_priority</c>. Scoping matches
    /// <see cref="XactAbort"/>.
    /// </summary>
    internal int DeadlockPriority;

    /// <summary>
    /// The batch whose statement the session runs innermost — a module body's
    /// inside its caller's (<see cref="Parser.BatchContext.CallerBatch"/>) —
    /// which a deadlock or blocked-process report reads the execution stack
    /// of while the session waits. Set as each statement enters and put back
    /// as it leaves. Held here rather than on <see cref="Session"/>, whose
    /// token must not keep an abandoned connection alive.
    /// </summary>
    internal Parser.BatchContext? RunningBatch;

    /// <summary>
    /// Session-scoped <c>SET ROWCOUNT</c> cap: the maximum number of rows a
    /// statement returns or changes, <c>0</c> meaning unlimited (the default).
    /// <c>bigint</c>-wide because real accepts a <c>bigint</c> variable there
    /// even though the literal form is bounded by <c>int</c>. Scoping matches
    /// <see cref="XactAbort"/>.
    /// </summary>
    internal long RowCountLimit;

    /// <summary>
    /// Session-scoped <c>SET DATEFIRST</c> value in 1..7, naming which weekday
    /// starts the week (default <c>7</c> = Sunday, the us_english setting).
    /// Read by <c>@@DATEFIRST</c>, by <c>DATEPART</c> / <c>DATENAME</c>'s
    /// <c>weekday</c> and <c>week</c> units and by <c>DATETRUNC(week, …)</c>;
    /// the ISO units and <c>DATEDIFF(week, …)</c> ignore it. Scoping matches
    /// <see cref="XactAbort"/>.
    /// </summary>
    internal byte DateFirst = 7;

    /// <summary>
    /// Session-scoped <c>SET DATEFORMAT</c> order (default us_english's
    /// <c>mdy</c>), which decides how a numeric date string's parts read. A
    /// successful <c>SET LANGUAGE</c> moves it to the language's own unless the
    /// batch set it explicitly, and scoping matches <see cref="XactAbort"/>
    /// (probed 2026-09-24 against SQL Server 2025). Each statement publishes it
    /// in <see cref="DateTextSettings"/> for the conversion to read.
    /// </summary>
    internal DateOrder DateFormat = DateOrder.Mdy;

    /// <summary>
    /// Session-scoped <c>SET LANGUAGE</c> value, defaulting to the instance's
    /// <c>us_english</c>. Read by <c>@@LANGUAGE</c> (the official name) and
    /// <c>@@LANGID</c>; a successful <c>SET LANGUAGE</c> also carries the
    /// language's own <see cref="Language.DateFirst"/> into
    /// <see cref="DateFirst"/> and its date order into <see cref="DateFormat"/>,
    /// each unless the batch has set that explicitly.
    /// Message language itself isn't modeled — every diagnostic stays English.
    /// </summary>
    internal Language Language = Language.Default;

    /// <summary>
    /// The language the client's LOGIN7 named, empty when it named none, which
    /// a pooled connection's reset starts the session in again.
    /// </summary>
    internal string ClientLanguage = "";

    /// <summary>
    /// What a login starts its session with, before anything it runs (probed
    /// 2026-10-17 against SQL Server 2025):
    /// <list type="bullet">
    /// <item>the server's <c>user options</c> bits the client's login doesn't
    /// settle itself — <c>ARITHABORT</c>, <c>ARITHIGNORE</c>, <c>NOCOUNT</c>,
    /// <c>NUMERIC_ROUNDABORT</c> and, unprobed, <c>XACT_ABORT</c> — where the
    /// ANSI group, <c>QUOTED_IDENTIFIER</c>, <c>CURSOR_CLOSE_ON_COMMIT</c>,
    /// <c>IMPLICIT_TRANSACTIONS</c> and <c>ANSI_NULL_DFLT_OFF</c> keep what
    /// the login sets, and bit 1 has no option;</item>
    /// <item>the language <paramref name="clientLanguage"/> names, else the
    /// login's default language, with its <c>DATEFIRST</c> and
    /// <c>DATEFORMAT</c> as <c>SET LANGUAGE</c> moves them.</item>
    /// </list>
    /// </summary>
    internal void StartLoginSession(string? loginName, string clientLanguage)
    {
        var options = this.Simulation.UserOptions;
        if (options != 0)
        {
            this.Arithabort |= (options & 64) != 0;
            this.ArithIgnore |= (options & 128) != 0;
            this.NoCount |= (options & 512) != 0;
            this.NumericRoundabort |= (options & 8192) != 0;
            this.XactAbort |= (options & 16384) != 0;
        }
        this.ClientLanguage = clientLanguage;
        var language = (clientLanguage.Length != 0 ? Language.Find(clientLanguage) : null)
            ?? (loginName is not null && this.Simulation.TryFindLogin(loginName, out var login) ? Language.Find(login.DefaultLanguage) : null)
            ?? Language.Default;
        if (!ReferenceEquals(language, this.Language))
        {
            this.Language = language;
            this.DateFirst = language.DateFirst;
            this.DateFormat = DateOrder.Find(language.DateFormat)!;
        }
    }

    /// <summary>
    /// Set while the server's logon triggers run for this session opening,
    /// where <c>SET NOCOUNT OFF</c> has no effect (real writes a notice to its
    /// error log instead; probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal bool RunningLogonTriggers;

    /// <summary>
    /// The session options a procedure / trigger / dynamic-SQL body may change
    /// for its own duration only: real applies the change inside the body and
    /// restores the caller's value when the body returns (probed against SQL
    /// Server 2025 for each). <c>ANSI_NULLS</c> joins them for dynamic SQL,
    /// a procedure or trigger body ignoring its own <c>SET</c> of it. Captured
    /// on entry to a body and written back in the body's <c>finally</c>; a
    /// MARS request's own copy of the session's settings carries one too
    /// (<see cref="SessionSettings"/>), so an option added here is each
    /// request's own as well.
    /// </summary>
    internal readonly struct SessionOptionScope(SimulatedDbConnection connection)
    {
        public readonly bool XactAbort = connection.XactAbort;
        public readonly long RowCountLimit = connection.RowCountLimit;
        public readonly byte DateFirst = connection.DateFirst;
        public readonly DateOrder DateFormat = connection.DateFormat;
        public readonly bool AnsiNulls = connection.AnsiNulls;
        public readonly bool AnsiPadding = connection.AnsiPadding;
        public readonly bool AnsiWarnings = connection.AnsiWarnings;
        public readonly bool Arithabort = connection.Arithabort;
        public readonly bool ArithIgnore = connection.ArithIgnore;
        public readonly bool ConcatNullYieldsNull = connection.ConcatNullYieldsNull;
        public readonly bool NumericRoundabort = connection.NumericRoundabort;
        public readonly bool ImplicitTransactions = connection.ImplicitTransactions;
        public readonly bool CursorCloseOnCommit = connection.CursorCloseOnCommit;
        public readonly bool AnsiNullDefaultOn = connection.AnsiNullDefaultOn;
        public readonly bool AnsiNullDefaultOff = connection.AnsiNullDefaultOff;
        public readonly bool NoExec = connection.NoExec;
        public readonly ShowplanMode Showplan = connection.Showplan;
        public readonly int DeadlockPriority = connection.DeadlockPriority;
        public readonly bool StatisticsIo = connection.StatisticsIo;
        public readonly bool StatisticsTime = connection.StatisticsTime;
        public readonly Language Language = connection.Language;
        public readonly int LockTimeoutMillis = connection.LockTimeoutMillis;
        public readonly IsolationLevel IsolationLevel = connection.SessionIsolationLevel;
        public readonly bool FmtOnly = connection.FmtOnly;
        public readonly bool NoBrowseTable = connection.NoBrowseTable;
        public readonly HeapTable? IdentityInsertTable = connection.IdentityInsertTable;

        public void Restore(SimulatedDbConnection connection)
        {
            // LANGUAGE, LOCK_TIMEOUT, the isolation level, FMTONLY,
            // IDENTITY_INSERT and NO_BROWSETABLE revert with the rest (probed
            // 2026-10-04 and 2026-12-28 against SQL Server 2025).
            connection.Language = this.Language;
            connection.LockTimeoutMillis = this.LockTimeoutMillis;
            connection.SessionIsolationLevel = this.IsolationLevel;
            connection.FmtOnly = this.FmtOnly;
            connection.NoBrowseTable = this.NoBrowseTable;
            connection.IdentityInsertTable = this.IdentityInsertTable;
            if (connection.ExecutionCancellationRequested)
                connection.CancelledUnderXactAbort ??= connection.XactAbort;
            connection.XactAbort = this.XactAbort;
            connection.RowCountLimit = this.RowCountLimit;
            connection.DateFirst = this.DateFirst;
            connection.DateFormat = this.DateFormat;
            connection.AnsiNulls = this.AnsiNulls;
            connection.AnsiPadding = this.AnsiPadding;
            connection.AnsiWarnings = this.AnsiWarnings;
            connection.Arithabort = this.Arithabort;
            connection.ArithIgnore = this.ArithIgnore;
            connection.ConcatNullYieldsNull = this.ConcatNullYieldsNull;
            connection.NumericRoundabort = this.NumericRoundabort;
            connection.ImplicitTransactions = this.ImplicitTransactions;
            connection.CursorCloseOnCommit = this.CursorCloseOnCommit;
            connection.AnsiNullDefaultOn = this.AnsiNullDefaultOn;
            connection.AnsiNullDefaultOff = this.AnsiNullDefaultOff;
            connection.NoExec = this.NoExec;
            connection.Showplan = this.Showplan;
            connection.DeadlockPriority = this.DeadlockPriority;
            connection.StatisticsIo = this.StatisticsIo;
            connection.StatisticsTime = this.StatisticsTime;
        }
    }

    /// <summary>
    /// Count of <c>BEGIN TRY</c> frames open anywhere on this session, across
    /// nested procedure / trigger / dynamic-SQL bodies. A body carries its own
    /// <c>BatchContext.TryFrameDepth</c>, but whether an
    /// <c>XACT_ABORT</c>-promoted error rolls the transaction back or merely
    /// dooms it depends on whether <em>any</em> frame will catch it — a
    /// procedure with no <c>TRY</c> of its own called from inside one dooms the
    /// transaction (probe-confirmed), so the question has to be asked of the
    /// whole stack.
    /// </summary>
    internal int OpenTryFrames;

    /// <summary>
    /// The error the innermost running <c>CATCH</c> on the session's call
    /// stack handles, which the <c>ERROR_*()</c> functions read in a body
    /// that has no <c>CATCH</c> of its own running — a procedure, dynamic
    /// batch, function or trigger the <c>CATCH</c> called (probed 2026-10-02
    /// against SQL Server 2025). Saved and restored around each <c>CATCH</c>.
    /// </summary>
    internal Parser.CaughtError? EnclosingCatchError;

    /// <summary>
    /// The cancellation scope of the command executing on this connection,
    /// replaced at the start of each top-level command execution
    /// (<see cref="Simulation.CreateResultSetsForCommand"/>). The engine polls
    /// its token at statement boundaries and inside <c>WAITFOR</c>; the
    /// TDS endpoint's attention watcher and <see cref="SimulatedDbCommand.Cancel"/>
    /// trigger it. Connection-scoped rather than command-scoped so a proc /
    /// UDF / dynamic-SQL body (which shares the connection but wraps a fresh
    /// body command) inherits the same cancellation signal. MARS requests take
    /// turns, each parking its own while another runs
    /// (<see cref="SessionRequest.Scope"/>), and where commands of several
    /// threads overlap each asks for its own (<see cref="OwnExecutionScope"/>).
    /// </summary>
    private ExecutionScope executionScope = new(timeout: null);

    /// <summary>
    /// Begins a fresh cancellation scope for one top-level command execution,
    /// in place of any prior (possibly already-cancelled) one. Called at the
    /// top of <see cref="Simulation.CreateResultSetsForCommand"/> so both the
    /// in-process ADO surface and the TDS wire path get a clean token per
    /// execution — a cancel that fired against a previous command doesn't
    /// bleed into the next one on the same connection.
    /// <paramref name="ownRequest"/> is the request the command opened, null
    /// for one that runs as part of another's, or beside another call.
    /// </summary>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    internal ExecutionScope BeginExecutionScope(TimeSpan? timeout, SessionRequest? ownRequest)
    {
        var fresh = new ExecutionScope(timeout);
        this.TransactionIdAtExecutionStart = this.Simulation.LastAllocatedTransactionId;
        this.AttentionEndedWrite = false;
        this.CancelledUnderXactAbort = null;
        this.CursorsDeclaredInExecution = null;
        var previous = Interlocked.Exchange(ref this.executionScope, fresh);
        // Another call under way — another thread's command, or the one whose
        // message a handler answers with this — still polls the scope this one
        // replaces, and its request, if that is the one executing, keeps it.
        var besideAnother = this.engineCalls.BeginScope(fresh);
        if (!besideAnother && !ReferenceEquals(previous, ExecutionScope.Parked) && !this.IsScopeOfAnotherRequest(previous, ownRequest))
            previous.Dispose();
        // A request's scope stays its own, for a cancel to reach it while it
        // is parked.
        var request = besideAnother ? ownRequest : this.ExecutingRequest;
        if (request is not null)
            Volatile.Write(ref request.Scope, fresh);
        // A KILL landing after the command was counted in but before this
        // scope existed cancelled the previous one; it ends this one. So
        // does an attention that targeted the running wire request before its
        // execution reached here — SqlClient sends one attention per cancel.
        if (this.Killed || (this.requestSequence != 0 && Volatile.Read(ref this.attentionRequest) == Volatile.Read(ref this.requestSequence)))
            fresh.CancelByUser();
        else if (request is { AttentionReceived: true })
            request.Cancel();
        return fresh;
    }

    // Whether an open reader's request, which reads on under it, has the scope.
    private bool IsScopeOfAnotherRequest(ExecutionScope scope, SessionRequest? own)
    {
        if (this.pendingRequests.Count <= (own is null ? 0 : 1))
            return false;
        lock (this.requestsGate)
        {
            foreach (var request in this.pendingRequests)
            {
                if (!ReferenceEquals(request, own) && ReferenceEquals(Volatile.Read(ref request.Scope), scope))
                    return true;
            }
            return false;
        }
    }

    private void HoldScope(ExecutionScope scope) => Volatile.Write(ref this.executionScope, scope);

    /// <summary>
    /// The scope of the command the calling thread runs: the connection's, but
    /// where commands of several threads overlap, one of which may take that,
    /// or leave it parked, at any moment.
    /// </summary>
    internal ExecutionScope OwnExecutionScope => this.engineCalls.OwnScope() ?? Volatile.Read(ref this.executionScope);

    /// <summary>
    /// The statements of this session's requests suspended while their
    /// clients read the rows they sent (see <see cref="ResultStream"/>); null
    /// until one first suspends.
    /// </summary>
    internal List<ResultStream>? SuspendedStreams;

    /// <summary>
    /// The rows the statement producing rows for its client reads in place of
    /// what another request of its transaction wrote while it waited (see
    /// <see cref="Storage.OwnWriteImages"/>); null whenever no such statement
    /// is running.
    /// </summary>
    internal Storage.OwnWriteImages? ActiveOwnWriteImages;

    /// <summary>
    /// The statement producing its rows on a thread of its own while its
    /// client reads (see <see cref="ResultStream"/>), which every other entry
    /// into the session's engine waits out first
    /// (<see cref="JoinBackgroundProduction"/>); null while none does.
    /// </summary>
    internal volatile ResultStream? BackgroundProduction;

    /// <summary>
    /// Waits out a statement producing its rows in the background, unless the
    /// caller is that production: the session's engine runs one request at a
    /// time.
    /// </summary>
    /// <remarks>
    /// In process a production has a turn (<see cref="EngineCalls"/>), so only
    /// a caller whose turn it is part of waits for it here: another's comes
    /// once it has ended, or while it waits for a lock that caller may hold.
    /// </remarks>
    internal void JoinBackgroundProduction()
    {
        if (this.BackgroundProduction is { } producing && (producing.Turn is not { } turn || this.engineCalls.SharesTurn(turn)))
            producing.JoinBackground();
    }

    /// <summary>
    /// Refuses a definition change of <paramref name="resource"/> — a
    /// statement's Sch-M on it, a nonclustered index build on its table —
    /// while a statement of another request working in the executing
    /// request's transaction is suspended on its client holding a lock on it,
    /// with Msg 3970, as real refuses it (probed 2026-10-09 against SQL Server
    /// 2025). A change of an object no such statement holds goes ahead beside
    /// it, as real's does, and so does every row write in the transaction,
    /// which the suspended statement reads past
    /// (<see cref="ResultStream.OwnWrites"/>).
    /// </summary>
    internal void RefuseDefinitionBesideSuspendedRead(LockResource resource)
    {
        if (this.SuspendedStreams is not { Count: > 0 } suspended || this.CurrentTransaction is not { } transaction || this.ExecutingRequest is not { } writer)
            return;
        ResultStream[] snapshot;
        lock (suspended)
            snapshot = [.. suspended];
        foreach (var stream in snapshot)
        {
            if (stream.Request is { } request && request != writer && !request.Finished
                && request.EnlistedTransactionId == transaction.TransactionId && stream.HoldsStatementLock(resource))
            {
                throw SimulatedSqlException.DefinitionConflictsWithPendingOperation();
            }
        }
    }

    /// <summary>
    /// Cancels a statement producing its rows in the background as its command
    /// or the session ends, and waits it out, so what it held is given back
    /// with the rest; another MARS request's is only waited out.
    /// </summary>
    internal void EndBackgroundProduction()
    {
        if (this.BackgroundProduction is not { } producing || (producing.Turn is { } turn && !this.engineCalls.SharesTurn(turn)))
            return;
        if (producing.Request is null || this.ExecutingRequest is null || ReferenceEquals(producing.Request, this.ExecutingRequest))
            producing.CancelStatement();
        producing.JoinBackground();
    }

    /// <summary>
    /// Abandons each statement suspended on its client as the session ends:
    /// its reader stops, and what the statement held goes back.
    /// </summary>
    private void AbandonSuspendedStreams()
    {
        foreach (var stream in this.SnapshotSuspendedStreams())
            stream.AbandonByConsumer?.Invoke();
    }

    /// <summary>The statements suspended on their clients as of now, newest first, the registry left empty.</summary>
    private ResultStream[] SnapshotSuspendedStreams()
    {
        if (this.SuspendedStreams is not { } suspended)
            return [];
        lock (suspended)
        {
            ResultStream[] snapshot = [.. suspended];
            suspended.Clear();
            Array.Reverse(snapshot);
            return snapshot;
        }
    }

    /// <summary>
    /// The latest wire request <see cref="BeginRequest"/> numbered; 0 for a
    /// connection no TDS session drives.
    /// </summary>
    private long requestSequence;

    /// <summary>The wire request the latest attention targeted.</summary>
    private long attentionRequest;

    /// <summary>
    /// Numbers a non-MARS TDS request before anything can cancel it; a MARS
    /// request is cancelled through its own <see cref="SessionRequest"/>. An
    /// attention can arrive before the request's execution opens its scope in
    /// <see cref="BeginExecutionScope"/>; naming the request lets that scope
    /// honor it, where cancelling whatever source was current then hit the
    /// previous execution's and lost it.
    /// </summary>
    internal long BeginRequest() => Interlocked.Increment(ref this.requestSequence);

    /// <summary>
    /// A client attention against wire request <paramref name="request"/>:
    /// cancels its execution when it is still the current request, and is
    /// remembered so a scope the request opens afterwards starts cancelled.
    /// </summary>
    internal void CancelRequest(long request)
    {
        // The exchange fences the write against the scope read below, pairing
        // with BeginExecutionScope's exchange-then-read: one side always sees
        // the other.
        _ = Interlocked.Exchange(ref this.attentionRequest, request);
        if (request == Volatile.Read(ref this.requestSequence))
            this.CancelExecution();
    }

    /// <summary>
    /// True when the current execution was aborted by its <c>CommandTimeout</c>
    /// rather than by a <see cref="CancelExecution"/> caller — the discriminator
    /// between the Msg -2 and Msg 0 surfaces.
    /// </summary>
    internal bool ExecutionTimedOut =>
        !this.closedOverCommands && this.OwnExecutionScope is { IsCancellationRequested: true, CancelledByUser: false };

    /// <summary>
    /// Set while a <see cref="Close"/> ends the commands other threads run:
    /// each finds itself cancelled at its next safe point, whichever of their
    /// scopes the connection holds.
    /// </summary>
    private volatile bool endingCommands;

    /// <inheritdoc cref="endingCommands"/>
    internal bool EndsCommands => this.endingCommands;

    /// <summary>Set from such a <see cref="Close"/> until the connection opens again: what ended its commands was no <c>CommandTimeout</c>.</summary>
    private volatile bool closedOverCommands;

    /// <inheritdoc cref="closedOverCommands"/>
    internal bool ClosedOverCommands => this.closedOverCommands;

    /// <summary>
    /// The query notification request the TDS request running carried, which
    /// each query it runs subscribes under (see <see cref="QueryNotificationRequest"/>);
    /// null for a request without one.
    /// </summary>
    internal QueryNotificationRequest? PendingQueryNotification;

    /// <summary>The current execution's cancellation token; the engine's safe-point poll target, and what a wait holds.</summary>
    internal CancellationToken ExecutionCancellationToken => this.endingCommands ? new(canceled: true) : this.OwnExecutionScope.Token;

    /// <summary>
    /// Whether the current execution has been cancelled — the per-row poll the
    /// join operators make, which skips materializing a token.
    /// </summary>
    internal bool ExecutionCancellationRequested =>
        this.endingCommands || (this.engineCalls.Overlap ? this.OwnExecutionScope : Volatile.Read(ref this.executionScope)).IsCancellationRequested;

    /// <summary>
    /// The server's last allocated transaction id when the current execution
    /// began (see <see cref="BeginExecutionScope"/>): a transaction with a
    /// greater id began during it. Read by the rules that turn on whether the
    /// batch itself opened a transaction — whether SqlClient shows the Msg 3621
    /// an attention sends after a write, and a MARS batch's Msg 3997.
    /// </summary>
    internal long TransactionIdAtExecutionStart;

    /// <summary>The id of the last transaction this session began, by SQL text, implicitly or through the API.</summary>
    internal long LastBegunTransactionId;

    /// <summary>Whether a transaction began on this session during the current execution, whether or not it is still open.</summary>
    internal bool TransactionBegunInExecution => this.LastBegunTransactionId > this.TransactionIdAtExecutionStart;

    /// <summary>
    /// Set when a cancellation ended a write, so the attention's
    /// acknowledgment is preceded by Msg 3621, as real sends it: when the
    /// interrupted statement — the innermost one outside any function body —
    /// is an <c>INSERT</c>, <c>UPDATE</c>, <c>DELETE</c>, <c>MERGE</c> or
    /// <c>SELECT … INTO</c>, not inside a trigger, with <c>XACT_ABORT</c> off
    /// (captured 2026-09-30 against SQL Server 2025). SqlClient then shows it
    /// among the exception's errors only when no transaction began during the
    /// batch — even one it already committed — which is what the in-process
    /// surface mirrors.
    /// </summary>
    internal bool AttentionEndedWrite;

    /// <summary>
    /// <c>XACT_ABORT</c> as the innermost body a cancellation interrupted had
    /// it, noted as the body puts its caller's options back; null where none
    /// ran.
    /// </summary>
    internal bool? CancelledUnderXactAbort;

    /// <summary>
    /// The <c>GLOBAL</c> cursors the current execution declared, which a
    /// cancellation deallocates: real drops a cursor its interrupted batch
    /// declared, while one an earlier batch declared survives, open and
    /// positioned (probed 2026-09-30 against SQL Server 2025). Null until one
    /// is declared.
    /// </summary>
    internal List<Cursor>? CursorsDeclaredInExecution;

    /// <summary>How many <c>GLOBAL</c> cursors the current execution has declared, which a scope notes as it opens for <see cref="DropDeclaredCursors"/>.</summary>
    internal int DeclaredCursorCount => this.CursorsDeclaredInExecution?.Count ?? 0;

    /// <summary>
    /// Leaves the session as a cancelled execution leaves it on real, once the
    /// engine has unwound it: under <c>SET XACT_ABORT ON</c>, a procedure's own
    /// included, an open transaction rolls back (under <c>OFF</c> it survives,
    /// usable);
    /// <c>@@ROWCOUNT</c> and <c>@@ERROR</c> read 0 whatever ran before the
    /// cancel; and the global cursors the batch declared are deallocated
    /// (probed 2026-09-30 against SQL Server 2025). Idempotent.
    /// </summary>
    internal void SettleCancelledExecution()
    {
        if ((this.CancelledUnderXactAbort ?? this.XactAbort) && this.CurrentTransaction is { } transaction)
            transaction.EndRollback();
        this.LastStatementRowCount = 0;
        this.LastErrorNumber = 0;
        this.DropDeclaredCursors(from: 0);
    }

    /// <summary>
    /// Deallocates the <c>GLOBAL</c> cursors the current execution has declared
    /// since it had declared <paramref name="from"/> of them.
    /// </summary>
    internal void DropDeclaredCursors(int from)
    {
        if (this.CursorsDeclaredInExecution is not { } declared || declared.Count <= from)
            return;
        foreach (var cursor in declared.Skip(from))
        {
            // An API cursor may go by the name sp_cursoroption gave it too.
            string[] names = [.. this.Cursors.Where(entry => ReferenceEquals(entry.Value, cursor)).Select(static entry => entry.Key)];
            foreach (var name in names)
                _ = this.Cursors.TryRemove(name, out _);
            if (names.Length != 0 && cursor.VariableRefCount == 0)
                cursor.ReleaseScrollLocks(this);
            if (this.ApiCursors.TryGetValue(cursor.Handle, out var api) && ReferenceEquals(api.Cursor, cursor))
                _ = this.ApiCursors.Remove(cursor.Handle);
        }
        declared.RemoveRange(from, declared.Count - from);
    }

    /// <summary>
    /// Requests cancellation of the command currently executing on this
    /// connection. Safe to call from any thread (the TDS attention watcher, an
    /// <c>ExecuteReader</c> caller's <c>Cancel()</c>): the engine observes the
    /// cancellation at its next safe point and aborts the batch.
    /// </summary>
    internal void CancelExecution() => Volatile.Read(ref this.executionScope).CancelByUser();

    /// <summary>
    /// UTC instant this connection object was constructed, surfaced as
    /// <c>sys.dm_exec_sessions.login_time</c> (and its
    /// <c>last_request_start_time</c> / <c>last_request_end_time</c>
    /// placeholders). Construction is the closest simulator analogue to a
    /// login handshake — the TDS endpoint constructs one per authenticated
    /// session, and in-process consumers construct via
    /// <c>CreateDbConnection()</c>.
    /// </summary>
    internal readonly DateTime LoginTimeUtc = DateTime.UtcNow;

    /// <summary>
    /// Set when the running command raised an error that ends the session (a
    /// severity 20 <c>RAISERROR … WITH LOG</c>); the command closes the
    /// connection once the error has been delivered.
    /// </summary>
    internal bool SessionEnding;

    /// <summary>
    /// Set by another session's <c>KILL</c>. A command running when it lands
    /// ends with Msg 596 and the connection closes behind it; an idle
    /// session's transaction rolls back at once, and its next command finds
    /// the connection broken (see <see cref="Kill"/>).
    /// </summary>
    internal volatile bool Killed;

    /// <summary>How many commands are executing on this connection right now, which is how <see cref="Kill"/> tells a running session from an idle one.</summary>
    private int commandsInFlight;

    /// <summary>
    /// Orders another session's <see cref="Kill"/> against this session's own
    /// thread: whether a command is in flight, the start of the next one, and
    /// the teardown <see cref="Close"/> and <see cref="Dispose(bool)"/> run.
    /// Without it a kill could find the session idle, roll its transaction
    /// back from the killer's thread while the session's thread began a
    /// command or closed itself, and the two rollbacks released the same
    /// locks twice.
    /// </summary>
    private readonly Lock sessionGate = new();

    /// <summary>
    /// Counts a command in; one a <see cref="Kill"/> overtook since it found
    /// the connection sound (<see cref="RecoverKilledSession"/>) finds it broken.
    /// </summary>
    internal void BeginCommand()
    {
        lock (this.sessionGate)
        {
            if (!this.Killed)
            {
                _ = Interlocked.Increment(ref this.commandsInFlight);
                return;
            }
        }
        this.Close();
        throw SimulatedSqlException.ConnectionBroken();
    }

    /// <summary>Whether a command of the session is under way.</summary>
    internal bool RunsACommand => Volatile.Read(ref this.commandsInFlight) > 0;

    /// <summary>Whether the session is a linked server's, sleeping in its provider's pool; the next call it serves gets a connection of its own.</summary>
    internal volatile bool IdleForLinkedServer;

    /// <summary>The database an <c>ALTER DATABASE</c> or the like of the session waits to have to itself, null while none does.</summary>
    internal volatile Database? AwaitedDatabase;

    /// <summary>How often a broken connection may be recovered, <c>ConnectRetryCount</c>'s 1 unless the connection string says 0.</summary>
    private int connectRetryCount = 1;

    /// <summary>Whether the session was killed idle, holding nothing that keeps SqlClient from recovering one.</summary>
    private bool recoverable;

    /// <summary>Set from a session's recovery to the end of its first request — a batch, a transaction begun or a change of database — which can't read <c>@@ROWCOUNT</c>.</summary>
    internal bool RowCountLost;

    /// <summary>
    /// <see cref="LastStatementRowCount"/> as <c>@@ROWCOUNT</c> reads it, which
    /// anywhere in a recovered session's first request is Msg 4083, the row
    /// counts of its own statements included (probed 2026-12-28 against SQL
    /// Server 2025).
    /// </summary>
    internal int ReadRowCount() => this.RowCountLost ? throw SimulatedSqlException.RowCountLost() : this.LastStatementRowCount;

    /// <summary>One thread's recovery at a time, taken outside any call into the engine, which closing the old session waits for.</summary>
    private readonly Lock recoveryGate = new();

    /// <summary>
    /// Logs in again in place of a session killed since the last command, as
    /// SqlClient does by itself: its database, language and <c>SET</c> options
    /// come along and nothing else does, and the connection's
    /// <c>StateChange</c> says nothing (probed 2026-12-28 against SQL Server
    /// 2025). One that held what no new session can be given is closed instead.
    /// </summary>
    internal void RecoverKilledSession()
    {
        if (!this.Killed || this.state != ConnectionState.Open)
            return;
        lock (this.recoveryGate)
        {
            if (!this.Killed || this.state != ConnectionState.Open)
                return;
            if (!this.recoverable)
            {
                this.Close();
                throw SimulatedSqlException.ConnectionBroken();
            }
            // SqlClient recovers none with a reader left open on it either.
            if (this.HasOpenReader())
            {
                this.Close();
                throw SimulatedSqlException.ConnectionBrokenBesideReader();
            }
            using var culture = CultureScope.Engine();
            this.LogInAgain();
        }
    }

    private void LogInAgain()
    {
        var states = Network.SessionStates.Capture(this);
        var (database, language) = (this.CurrentDatabase.Name, this.Language);
        _ = this.CloseSession();
        try
        {
            this.OpenSession(recovered: database);
            this.Simulation.FireLogonTriggers(this, isPooled: false);
        }
        catch (SimulatedSqlException)
        {
            _ = this.CloseSession();
            this.OnStateChange(ClosedByCaller);
            throw SimulatedSqlException.ConnectionNotRecovered();
        }
        this.Language = language;
        Network.SessionStates.Recover(this, states);
        this.RowCountLost = true;
    }

    /// <summary>Counts the running commands over to the session a pooled connection's reset puts in this one's place.</summary>
    internal void HandCommandsTo(SimulatedDbConnection fresh)
    {
        for (var left = Interlocked.Exchange(ref this.commandsInFlight, 0); left > 0; left--)
            fresh.BeginCommand();
    }

    /// <summary>Counts a wire request out, closing the session where a <see cref="Kill"/> met it outside any command of its own.</summary>
    internal void EndWireRequest()
    {
        this.EndCommand();
        if (this.SessionEnding)
        {
            this.SessionEnding = false;
            this.Close();
        }
    }

    internal void EndCommand()
    {
        if (Interlocked.Decrement(ref this.commandsInFlight) == 0)
            this.RowCountLost = false;
        this.ReportedContextInfo = this.ContextInfo;
    }

    /// <summary>Drops the physical connection under this session: the TDS endpoint's socket, for a session it hosts.</summary>
    internal Action? AbortTransport;

    /// <summary>
    /// Ends this session as a <c>KILL</c> from another does (probed 2026-09-30
    /// against SQL Server 2025): a running command is cancelled and answers
    /// Msg 596 as it unwinds, its transaction rolled back and the connection
    /// closed after it; an idle session's transaction rolls back at once, its
    /// locks going with it, and the session leaves <c>sys.dm_exec_sessions</c>.
    /// </summary>
    internal void Kill()
    {
        // A statement waiting on its client to read its rows ends at once,
        // as real ends a request suspended on ASYNC_NETWORK_IO; one running
        // meets the cancellation below.
        var cutAReader = false;
        if (this.SuspendedStreams is { } suspended)
        {
            ResultStream[] waiting;
            lock (suspended)
                waiting = [.. suspended];
            foreach (var stream in waiting)
                cutAReader |= stream.AbandonIfSuspended();
        }
        lock (this.sessionGate)
        {
            this.Killed = true;
            this.Simulation.UnregisterConnection(this);
            if (Volatile.Read(ref this.commandsInFlight) > 0)
            {
                this.SessionEnding = true;
                this.CancelExecution();
                lock (this.requestsGate)
                {
                    foreach (var request in this.pendingRequests)
                        request.Cancel();
                }
                return;
            }
            this.recoverable = !cutAReader && this.connectRetryCount > 0 && this.AbortTransport is null && Network.SessionStates.UnrecoverableReason(this) == 0;
            this.RollBackTransactions();
            this.ReleaseSessionAppLocks();
        }
        this.AbortTransport?.Invoke();
    }

    /// <summary>The physical connection this session rides, which <c>sys.dm_exec_connections</c> reports.</summary>
    internal Network.ConnectionTransport Transport = new(client: null, local: null, protocolVersion: 0, packetSize: 0, encrypted: false);

    /// <summary>
    /// The client workstation name this session reported: the connection
    /// string's <c>Workstation ID</c> / <c>WSID</c> keyword in-process, the
    /// LOGIN7 <c>HostName</c> field over the TDS endpoint. Empty when neither
    /// supplied one — the pool default real SQL Server also reports. Surfaces
    /// as <c>HOST_NAME()</c>, <c>sys.dm_exec_sessions.host_name</c>, and the
    /// <c>HostName</c> column of <c>sp_who</c> / <c>sp_who2</c>.
    /// </summary>
    internal string ClientHostName = "";

    /// <summary>
    /// The client process this session reported: LOGIN7's <c>ClientPID</c>
    /// over the TDS endpoint, the host process in-process. Surfaces as
    /// <c>HOST_ID()</c>, <c>sys.dm_exec_sessions.host_process_id</c> and
    /// <c>sysprocesses.hostprocess</c>.
    /// </summary>
    internal int ClientProcessId = Environment.ProcessId;

    /// <summary>
    /// The autocommit transaction of the session's running top-level
    /// statement, drawn on first ask — by the statement itself or by another
    /// session's view of it — so <c>sys.dm_exec_requests.transaction_id</c>,
    /// <c>sys.dm_tran_active_transactions</c> and the statement's own
    /// <c>CURRENT_TRANSACTION_ID()</c> agree.
    /// </summary>
    internal long RunningStatementTransactionId()
    {
        var session = this.Session;
        var drawn = Volatile.Read(ref session.StatementTransactionId);
        if (drawn != 0)
            return drawn;
        var allocated = this.Simulation.AllocateTransactionId();
        return Interlocked.CompareExchange(ref session.StatementTransactionId, allocated, 0) is var raced and not 0 ? raced : allocated;
    }

    /// <summary>Set on a pooled session a reset replaces, whose end is no logout.</summary>
    internal bool ReplacedByReset;

    /// <summary>
    /// The packet size a TDS MARS session's login negotiated, which bounds the
    /// first window a streamed result produces before the endpoint's writer
    /// reads it (<see cref="ResultStream"/>); 0 for every other session.
    /// </summary>
    internal int MarsPacketBytes;

    /// <summary>
    /// The client application name this session reported: the connection
    /// string's <c>Application Name</c> / <c>App</c> keyword in-process, the
    /// LOGIN7 <c>AppName</c> field over the TDS endpoint. Empty when neither
    /// supplied one. Surfaces as <c>APP_NAME()</c>,
    /// <c>sys.dm_exec_sessions.program_name</c>, and <c>sp_who2</c>'s
    /// <c>ProgramName</c> column.
    /// </summary>
    internal string ClientApplicationName = "";

    /// <summary>
    /// The database the login asked for — the connection string's
    /// <c>Initial Catalog</c> or LOGIN7's database — which
    /// <c>ORIGINAL_DB_NAME()</c> reports, empty when it asked for none (probed
    /// 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal string OriginalDatabaseName = "";

    /// <summary>
    /// Session-scoped transaction-isolation level. Default is
    /// <see cref="IsolationLevel.ReadCommitted"/> (matches SQL Server's
    /// connection-default). Mutated by
    /// <c>SET TRANSACTION ISOLATION LEVEL { READ UNCOMMITTED | READ COMMITTED |
    /// REPEATABLE READ | SNAPSHOT | SERIALIZABLE }</c>; carries forward across
    /// statements until the next SET or connection close. Drives:
    /// <list type="bullet">
    /// <item><c>READ UNCOMMITTED</c> — readers behave like <c>WITH (NOLOCK)</c>
    /// (skip row-conflict check, dirty reads).</item>
    /// <item><c>READ COMMITTED</c> (default) — readers conflict-check each
    /// row against tx-scoped row-X holders and retain no row-S, or read the
    /// statement's own snapshot under <c>READ_COMMITTED_SNAPSHOT</c>.</item>
    /// <item><c>REPEATABLE READ</c> — readers acquire tx-scoped row-S per
    /// row read (so reread sees the same value).</item>
    /// <item><c>SERIALIZABLE</c> — REPEATABLE READ plus the key ranges a seek
    /// reads through, or the table where no key serves the read.</item>
    /// <item><c>SNAPSHOT</c> — readers see the transaction's snapshot and take
    /// no row locks.</item>
    /// </list>
    /// The rules are in <c>docs/locking.md</c>.
    /// </summary>
    internal IsolationLevel SessionIsolationLevel = IsolationLevel.ReadCommitted;

    /// <summary>
    /// Managed thread id of the OS thread currently executing a command
    /// against this connection, or <c>null</c> when no command is in flight.
    /// Set at the top of <see cref="Simulation.CreateResultSetsForCommand"/>'s
    /// outer wrapper and cleared in its <c>finally</c>. Drives
    /// <see cref="LockManager"/>'s same-thread-deadlock detection: a
    /// conflicting holder whose <see cref="CurrentExecutingThreadId"/>
    /// matches the caller's thread can't release without the caller
    /// releasing first, so Msg 1205 fires immediately instead of waiting.
    /// Lives on <see cref="Session"/> because the lock manager reads it about
    /// other sessions, where only their tokens are in hand.
    /// </summary>
    internal int? CurrentExecutingThreadId
    {
        get => this.Session.CurrentExecutingThreadId;
        set => this.Session.CurrentExecutingThreadId = value;
    }

    /// <summary>
    /// Resource this connection is currently blocked waiting to acquire,
    /// or <c>null</c> when not in a wait state. Set under the
    /// <see cref="LockManager"/> gate when the acquisition first blocks and
    /// left set until it finishes — the wait re-checks its conflict between
    /// <see cref="Monitor.Wait(object, int)"/> slices, and dropping the edge
    /// there would read as "not blocked" to the DMVs, which enumerate without
    /// the gate. Cleared once on the way out, exception paths (Msg 1222 /
    /// 1205) included, so no stale edge survives. Read by
    /// other connections' cycle-detection walks (under the same gate, so
    /// the snapshot is consistent) to spot a wait-for-graph cycle that
    /// includes this connection.
    /// </summary>
    internal LockResource? WaitingOnResource => this.WaitRecord?.WaitingOnResource;

    /// <summary>
    /// Mode this connection is currently waiting to acquire on
    /// <see cref="WaitingOnResource"/>, or <c>null</c> when not waiting.
    /// Surfaced through <c>sys.dm_os_waiting_tasks.wait_type</c> as
    /// <c>LCK_M_&lt;mode&gt;</c> (e.g. <c>LCK_M_X</c>, <c>LCK_M_S</c>) and
    /// through <c>sys.dm_tran_locks.request_mode</c> for WAIT-status rows.
    /// </summary>
    internal LockMode? WaitingForMode => this.WaitRecord?.WaitingForMode;

    /// <summary>
    /// The token a lock wait of this session is recorded on — its
    /// <see cref="LockOwner"/>, whose waits are this session's while it is
    /// the one running under it, or its <see cref="SessionScope"/> while a
    /// cursor's scroll lock waits — or null while another session bound to the
    /// same transaction is.
    /// </summary>
    internal SessionToken? WaitRecord
    {
        get
        {
            // A cursor's scroll lock waits under the session's cursor scope.
            if (this.sessionScope is { WaitingOnResource: not null } scope)
                return scope;
            var owner = this.LockOwner;
            return ReferenceEquals(owner.Acting, this.Session) ? owner : null;
        }
    }

    /// <summary>
    /// The token this session's locks, and its uncommitted writes, are held
    /// under: its own <see cref="Session"/>, or while it is bound to a
    /// transaction other sessions share — through <c>sp_bindsession</c>, or
    /// as a loopback server's session enlisted in its caller's — the owner
    /// those sessions share (<see cref="SimulatedDbTransaction.LockOwner"/>),
    /// so none of them blocks on another's locks or reads another's writes as
    /// uncommitted.
    /// </summary>
    /// <remarks>
    /// Real separates a session's MARS requests by the transaction each works
    /// in, so beside another unfinished request a request's own statements,
    /// and a transaction it begins, are held under a token of its own
    /// (<see cref="SessionRequest.LockOwner"/>), and a request working in a
    /// transaction holds what that transaction does.
    /// </remarks>
    internal SessionToken LockOwner => this.SharedLockOwner ?? this.CurrentTransaction?.LockOwner ?? this.RequestLockOwner ?? this.Session;

    /// <summary>
    /// The token a cursor's scroll locks are held under: the session's whole,
    /// shared by every request of it (<see cref="SessionToken.IsSessionScope"/>),
    /// so a positioned update meets its cursor's lock as its own whichever
    /// request runs it.
    /// </summary>
    internal SessionToken SessionScope => this.sessionScope ??= new SessionToken(this.Session.Spid) { Owner = this.Session.Owner, RunningMember = this.Session, IsSessionScope = true };

    private SessionToken? sessionScope;

    /// <summary>
    /// The token the executing request holds its autocommit statements'
    /// locks under, when it isn't the session's own (see
    /// <see cref="SessionRequest.LockOwner"/>); null otherwise.
    /// </summary>
    internal SessionToken? RequestLockOwner;

    /// <summary>
    /// The shared owner <see cref="LockOwner"/> names while this session is
    /// attached to a transaction other sessions share; null otherwise.
    /// </summary>
    internal SessionToken? SharedLockOwner;

    /// <summary>
    /// How this session takes part in a transaction other sessions share, as
    /// <c>sys.dm_tran_session_transactions</c> reports it.
    /// </summary>
    internal TransactionMembership Membership;

    /// <summary>
    /// This session's own <c>@@TRANCOUNT</c> in a shared transaction while
    /// another member runs: each bound session nests on its own count, and
    /// any one's outermost <c>COMMIT</c> commits the transaction for all
    /// (probed 2026-10-07 against SQL Server 2025). The running member's
    /// count is <see cref="SimulatedDbTransaction.TranCount"/>.
    /// </summary>
    internal int BoundTranCount;

    /// <summary>
    /// The shared transaction another member committed or rolled back while
    /// this session was attached, which its next batch reports with the
    /// informational Msg 3926; null when there is none to report.
    /// </summary>
    internal SimulatedDbTransaction? EndedUnderBinding;

    /// <summary>
    /// The databases of the execution contexts this session's running batch
    /// is nested in — a dynamic batch's caller, a module body's — each held
    /// in a shared lock as its current database is, while the nested one
    /// runs (probed 2026-10-07 against SQL Server 2025).
    /// </summary>
    /// <remarks>Replaced whole on each change, since another session's lock DMV reads it.</remarks>
    internal Database[] EnclosingDatabases = [];

    /// <summary>Notes that a nested execution context leaves <paramref name="enclosing"/> to run in another database.</summary>
    internal void EnterNestedDatabase(Database enclosing) => this.EnclosingDatabases = [.. this.EnclosingDatabases, enclosing];

    /// <summary>Returns from the innermost nested execution context <see cref="EnterNestedDatabase"/> noted.</summary>
    internal void LeaveNestedDatabase() => this.EnclosingDatabases = this.EnclosingDatabases[..^1];

    /// <summary>
    /// <c>@@TRANCOUNT</c> as another session's report reads it: the running
    /// member's count from the transaction, a bound member's own otherwise.
    /// </summary>
    internal int OpenTransactionCount => this.CurrentTransaction switch
    {
        null => 0,
        { Members: not null } shared when !shared.IsRunBy(this) => this.BoundTranCount,
        var own => own.TranCount,
    };

    /// <summary>
    /// The database this session is pointed at. Defaults to the entry named
    /// <see cref="Simulation.DefaultDatabaseName"/> at connection construction;
    /// future <c>USE &lt;db&gt;</c> support will switch the pointer to a
    /// different entry of <see cref="Simulation.Databases"/>. Per-database
    /// state (heap tables, compatibility level, rowversion counter) reads
    /// through this pointer.
    /// </summary>
    internal Database CurrentDatabase;

    /// <summary>
    /// Local temp tables (<c>#foo</c>) created from this session. Real SQL
    /// Server name-mangles internally so two sessions can each hold a
    /// <c>#foo</c> independently; the simulator keeps user-visible names
    /// (the mangling is invisible at the SQL surface) and isolates by giving
    /// each connection its own dictionary. Cleared in <see cref="Dispose"/>,
    /// matching the real-server rule that <c>#foo</c> auto-drops at session
    /// close. Global temp tables (<c>##foo</c>) are modeled separately on
    /// <see cref="Simulation.GlobalTempTables"/> (instance-wide).
    /// </summary>
    /// <remarks>
    /// Probe-confirmed against SQL Server 2025: <c>#foo</c> persists across
    /// batches in the same connection, is invisible to other connections
    /// (Msg 208 on access), and database-qualified references
    /// (<c>tempdb..#foo</c>, <c>tempdb.dbo.#foo</c>, even
    /// <c>claude..#foo</c>) all resolve to the local session's table — the
    /// database qualifier is effectively ignored for <c>#</c> names.
    /// </remarks>
    internal readonly ConcurrentDictionary<string, HeapTable> TempTables = new(concurrencyLevel: 1, capacity: 0, BuiltInToken.Comparer);

    private int temporaryObjectSuffix;

    /// <summary>
    /// The name a local temporary procedure <paramref name="name"/> (<c>#p</c>)
    /// of this session carries in <c>tempdb</c>, which its catalog lists and
    /// Msg 201 / 8144 spell out: the written name padded with underscores to
    /// 120 characters and eight hex digits naming the session, which every
    /// temporary procedure of one session shares and each session draws from a
    /// server-wide counter (probed 2026-10-16 against SQL Server 2025, whose
    /// counter every login advances where this one advances as a session first
    /// needs it).
    /// </summary>
    internal string TemporaryProcedureName(string name)
    {
        if (this.temporaryObjectSuffix == 0)
            _ = Interlocked.CompareExchange(ref this.temporaryObjectSuffix, this.Simulation.AllocateTemporaryObjectSuffix(), 0);
        return $"{name.PadRight(120, '_')}{this.temporaryObjectSuffix:X8}";
    }

    /// <summary>
    /// The database <c>DB_NAME()</c>, <c>DB_ID()</c> and dynamic SQL see while
    /// a temporary procedure's body runs bound to the database it was created
    /// in: the one the call came from (probed 2026-10-16 against SQL Server
    /// 2025). Null outside such a body, and for the duration of any other
    /// module body it calls, which reports its own (<see cref="ModuleDatabaseScope"/>).
    /// </summary>
    internal Database? TemporaryModuleCallerDatabase;

    /// <summary>The database <c>DB_NAME()</c> with no argument names: <see cref="TemporaryModuleCallerDatabase"/> inside a temporary procedure, else the current one.</summary>
    internal Database ReportedDatabase => this.TemporaryModuleCallerDatabase ?? this.CurrentDatabase;

    /// <summary>
    /// The local temp tables a nested scope's same-named table hides, keyed by
    /// name, most recently hidden last. A procedure, trigger or dynamic-SQL
    /// body may create a <c>#temp</c> its caller already has; its statements,
    /// and the modules it calls, then see its own, and the caller's is visible
    /// again once that one is dropped or the body ends (probed 2026-09-24
    /// against SQL Server 2025). <see cref="TempTables"/> holds only the
    /// visible one of each name.
    /// </summary>
    private readonly Dictionary<string, List<HeapTable>> shadowedTempTables = new(BuiltInToken.Comparer);

    /// <summary>Backs <see cref="Parser.BatchContext.TempTableScopeId"/>; 0 is the session's own scope.</summary>
    internal int LastTempTableScopeId;

    /// <summary>
    /// Registers a local temp table created in the scope <paramref name="table"/>
    /// names (<see cref="HeapTable.TempScopeId"/>), hiding a caller's
    /// same-named table. False when the visible table of that name belongs to
    /// the same scope, which is Msg 2714.
    /// </summary>
    internal bool TryAddTempTable(HeapTable table)
    {
        if (this.TempTables.TryGetValue(table.Name, out var visible))
        {
            if (visible.TempScopeId == table.TempScopeId)
                return false;
            this.Shadow(visible);
        }
        this.TempTables[table.Name] = table;
        table.InternalName = this.Simulation.AllocateTempTableInternalName(table.Name);
        return true;
    }

    /// <summary>
    /// Removes <paramref name="table"/>, making visible the table it hid, if
    /// any. A table no longer registered — one its scope already dropped — is
    /// left alone, so this serves a transaction's undo of the create as well.
    /// </summary>
    internal void RemoveTempTable(HeapTable table)
    {
        if (this.TempTables.TryGetValue(table.Name, out var visible) && visible == table)
        {
            if (this.shadowedTempTables.TryGetValue(table.Name, out var hidden))
            {
                this.TempTables[table.Name] = hidden[^1];
                hidden.RemoveAt(hidden.Count - 1);
                if (hidden.Count == 0)
                    _ = this.shadowedTempTables.Remove(table.Name);
            }
            else
            {
                _ = this.TempTables.TryRemove(table.Name, out _);
            }
        }
        else if (this.shadowedTempTables.TryGetValue(table.Name, out var hidden) && hidden.Remove(table) && hidden.Count == 0)
        {
            _ = this.shadowedTempTables.Remove(table.Name);
        }
    }

    /// <summary>
    /// Makes a dropped <paramref name="table"/> visible again, as a
    /// transaction's undo of its <c>DROP</c> does: whatever became visible in
    /// its place goes back into hiding.
    /// </summary>
    internal void ReinstateTempTable(HeapTable table)
    {
        if (this.TempTables.TryGetValue(table.Name, out var visible))
            this.Shadow(visible);
        this.TempTables[table.Name] = table;
    }

    /// <summary>
    /// Takes the local temp tables a module scope created off the session, for
    /// a request stepping aside inside a module call: they are that call's,
    /// and another request doesn't see them (probed 2026-10-07 against SQL
    /// Server 2025). A session-scope table the request's batch created stays.
    /// </summary>
    private List<HeapTable>? TakeModuleTempTables()
    {
        if (this.TempTables.IsEmptyLockFree())
            return null;
        List<HeapTable>? taken = null;
        foreach (var (_, hidden) in this.shadowedTempTables)
        {
            foreach (var table in hidden)
            {
                if (table.TempScopeId != 0)
                    (taken ??= []).Add(table);
            }
        }
        foreach (var (_, table) in this.TempTables)
        {
            if (table.TempScopeId != 0)
                (taken ??= []).Add(table);
        }
        if (taken is not null)
        {
            foreach (var table in taken)
                this.RemoveTempTable(table);
        }
        return taken;
    }

    private void Shadow(HeapTable table)
    {
        if (!this.shadowedTempTables.TryGetValue(table.Name, out var hidden))
            this.shadowedTempTables[table.Name] = hidden = [];
        hidden.Add(table);
    }

    /// <summary>
    /// Documents <c>sp_xml_preparedocument</c> has prepared on this session,
    /// keyed by the handle it handed back — the store <c>OPENXML</c> reads and
    /// <c>sp_xml_removedocument</c> releases. Session-scoped like
    /// <see cref="TempTables"/>: probe-confirmed against SQL Server 2025 that a
    /// handle survives batch boundaries and a transaction rollback but is
    /// invisible to every other session (Msg 8179), and dropped at close.
    /// </summary>
    internal readonly ConcurrentDictionary<int, PreparedXmlDocument> PreparedXmlDocuments = new(concurrencyLevel: 1, capacity: 0);

    /// <summary>
    /// The symmetric keys the session has opened (<c>sys.openkeys</c>), in
    /// opening order, under a lock on the list. A key stays open until
    /// <c>CLOSE</c>, its drop or the session's end: a rollback leaves an
    /// opened key open and a closed one closed (probed 2026-10-15 against SQL
    /// Server 2025).
    /// </summary>
    internal readonly List<Schemas.OpenSymmetricKey> OpenSymmetricKeys = [];

    /// <summary>The databases whose master key the session has opened with <c>OPEN MASTER KEY</c>, under a lock on the list.</summary>
    internal readonly List<Database> OpenMasterKeys = [];

    /// <summary>
    /// Backs the next <c>sp_xml_preparedocument</c> handle. Real hands out
    /// <c>1, 3, 5, …</c> per session and never reuses a released value
    /// (probe-confirmed); the counter is read pre-increment by two, so it
    /// starts one below the first handle.
    /// </summary>
    private int lastPreparedXmlHandle = -1;

    /// <summary>Whether the session ever prepared one, removed since or not.</summary>
    internal bool PreparedAnXmlDocument => this.lastPreparedXmlHandle >= 0;

    /// <summary>Whether a temporary table or procedure, local or global, is this session's.</summary>
    internal bool OwnsTemporaryObjects
    {
        get
        {
            if (!this.TempTables.IsEmptyLockFree())
                return true;
            foreach (var (_, table) in this.Simulation.GlobalTempTables)
            {
                if (ReferenceEquals(table.OwnerSession, this.Session))
                    return true;
            }
            foreach (var (_, procedure) in this.Simulation.TempdbDbo.Procedures)
            {
                if (ReferenceEquals(procedure.OwnerSession, this.Session))
                    return true;
            }
            return false;
        }
    }

    /// <summary>Allocates the next document handle for this session.</summary>
    internal int NextPreparedXmlHandle() => Interlocked.Add(ref this.lastPreparedXmlHandle, 2);

    /// <summary>
    /// The session's open transaction, however it began — SQL text, the API
    /// or <c>IMPLICIT_TRANSACTIONS</c> — or null if none; a nested
    /// <c>BeginTransaction</c> adds a level to it rather than replacing it
    /// (<see cref="SimulatedDbTransaction.Nest"/>).
    /// Statements executed via this connection consult this field through
    /// <see cref="Simulation.RunMutation"/> — when set, mutations append to
    /// the transaction's <see cref="UndoLog"/> so an eventual
    /// <see cref="SimulatedDbTransaction.EndRollback"/> can unwind them.
    /// </summary>
#pragma warning disable CA2213 // Ended by EndRollback on dispose; its API object is the caller's to dispose.
    internal SimulatedDbTransaction? CurrentTransaction;
#pragma warning restore CA2213

    /// <summary>
    /// The session's transaction beginnings and endings not yet reported to the
    /// client, in order, which the TDS endpoint turns into transaction
    /// ENVCHANGE tokens: real announces every transaction the session opens or
    /// ends — by SQL text, a transaction-manager request, an implicit
    /// transaction or the engine — and nothing for a nested level (probed
    /// 2026-09-28 against SQL Server 2025). Null in process, where nothing
    /// reads them, so recording costs one null check.
    /// </summary>
    internal List<(TransactionEvent Event, SimulatedDbTransaction Transaction, int Serial)>? TransactionEvents;

    /// <summary>
    /// How many events <see cref="TransactionEvents"/> has ever recorded — each
    /// event's serial is the count before it — so an outcome stamped with the
    /// count when its statement finished (<see cref="SimulatedStatementOutcome.TransactionEventMark"/>)
    /// says which events that statement's DONE follows.
    /// </summary>
    internal int TransactionEventsRecorded;

    /// <summary>Records a transaction event for the TDS endpoint to announce; a no-op in process.</summary>
    internal void RecordTransactionEvent(TransactionEvent transactionEvent, SimulatedDbTransaction transaction)
    {
        if (!transaction.Unannounced)
            this.TransactionEvents?.Add((transactionEvent, transaction, this.TransactionEventsRecorded++));
    }

    /// <summary>
    /// Backs <c>@@ROWCOUNT</c>. Updated after each statement in
    /// <see cref="Simulation.CreateResultSetsForCommand"/>: DML mutations
    /// write their affected-row count; SELECT writes its produced-row count
    /// after the reader fully iterates; SELECT-assign writes the rows-scanned
    /// count; <c>SET @v</c> and <c>DECLARE @v T = init</c> write 1, a SET of a
    /// session option 0; bare
    /// <c>DECLARE @v T</c> (no initializer) leaves it unchanged; most other
    /// statement kinds reset to 0. Probe-confirmed against SQL Server 2025
    /// (2026-05-12).
    /// </summary>
    internal int LastStatementRowCount;

    /// <summary>
    /// The row count the statement events' <c>last_row_count</c> reports: the
    /// last statement's that counts rows, where a session option or
    /// <c>PRINT</c> leaves it standing though <c>@@ROWCOUNT</c> reads 0
    /// (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    internal ulong XeLastRowCount;

    /// <summary>The rows the statement events have counted in the procedure body running innermost.</summary>
    internal long XeModuleRows;

    /// <summary>The rows the procedure a statement just called counted, its completed event's <c>row_count</c>; -1 when it called none.</summary>
    internal long XeCallRows = -1;

    /// <summary>
    /// Backs <c>@@ERROR</c>: error number of the most recently completed
    /// statement on this connection, or <c>0</c> on success. Set by the
    /// <c>TRY/CATCH</c> dispatch wrapper when a statement throws a
    /// <see cref="SimulatedSqlException"/> caught at a TRY boundary; reset to
    /// <c>0</c> after every successful statement (so the value reflects the
    /// previous-statement-only contract, matching SQL Server).
    /// </summary>
    internal int LastErrorNumber;

    /// <summary>
    /// Running count of built-in evaluations whose value can differ between two
    /// evaluations inside one statement — <c>NEWID()</c> and
    /// <c>NEXT VALUE FOR</c>, which draw or advance per call. Every other
    /// candidate is already frozen for the statement's duration
    /// (<c>RAND()</c> and the current-time family both live in
    /// <see cref="Parser.StatementContext"/>), so they don't count here.
    /// A read of a value an enclosing query binds per group counts too — an
    /// aggregate that query owns, <c>GROUPING</c> / <c>GROUPING_ID</c> — since
    /// it changes from one enclosing row to the next without the plan reading
    /// it through the enclosing row's resolver (probed 2026-09-28 against SQL
    /// Server 2025: <c>SELECT b, (SELECT SUM(t.a) FROM u) FROM t GROUP BY
    /// b</c> answers each group's own sum).
    /// <para>
    /// Read only as a before / after pair by
    /// <see cref="Parser.UncorrelatedSubqueryCache"/>: a subquery plan whose
    /// single execution moved this counter can't have its result replayed for
    /// the rest of the statement, because real re-draws it per outer row —
    /// probe-confirmed against SQL Server 2025, where
    /// <c>(SELECT TOP 1 NEWID() FROM …)</c> read once per row across a 100-row
    /// outer yields 100 distinct values. Lives on the session rather than the
    /// batch so a draw inside a scalar-UDF body — which runs in a child
    /// <see cref="Parser.BatchContext"/> sharing this connection — still
    /// declines the enclosing subquery's cache.
    /// </para>
    /// </summary>
    internal long VolatileEvaluations;

    /// <summary>
    /// Running count of subquery-plan executions on this session — one per
    /// <c>EXISTS</c> / <c>IN (SELECT …)</c> / quantified / scalar-subquery
    /// evaluation that actually ran its inner plan rather than reading a
    /// statement-scoped result. Bumped by
    /// <see cref="Parser.UncorrelatedSubqueryCache.Open"/>; the
    /// difference across a command is what makes "ran once for the whole
    /// statement" versus "ran once per outer row" directly assertable, the way
    /// <see cref="Simulation.PlanCacheHits"/> does for the plan cache.
    /// </summary>
    internal long SubqueryPlanExecutions;

    /// <summary>
    /// The session's <c>RAND</c> generator: a seeded call resets it, and an
    /// unseeded one continues from wherever the session left it.
    /// </summary>
    internal readonly Parser.Expressions.RandGenerator Rand = new();

    /// <summary>
    /// The last <c>SqlRowSet</c> number a <c>FOR XML … XMLSCHEMA</c> without a
    /// target URI drew: each execution draws the next, so a session's inline
    /// schemas are <c>urn:schemas-microsoft-com:sql:SqlRowSet1</c>, <c>2</c> …
    /// (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal int XmlSchemaRowSetNumber;

    /// <summary>The last <c>Schema</c> number a <c>FOR XML … XMLDATA</c> drew; see <see cref="XmlSchemaRowSetNumber"/>.</summary>
    internal int XmlDataSchemaNumber;

    /// <summary>
    /// Current nesting depth of in-flight function / procedure / trigger /
    /// view bodies on this connection, incremented as each body is entered
    /// and decremented as it exits. Real SQL Server caps this combined depth
    /// at 32 — exceeding raises <c>Msg 217</c> (probe-confirmed verbatim
    /// against SQL Server 2025).
    /// </summary>
    internal int NestingLevel;

    /// <summary>
    /// How many of <see cref="NestingLevel"/> the <c>sp_executesql</c> and
    /// prepared-statement calls in progress added. They are no scope of their
    /// own to the session's security context: an <c>EXECUTE AS</c> in one
    /// outlasts it, and a <c>REVERT</c> ends its caller's.
    /// </summary>
    internal int ExecutesqlLevels;

    /// <summary>
    /// What <c>@@NESTLEVEL</c> adds for the <c>sp_executesql</c> a command with
    /// parameters runs under and the batch inside it, which are no frame of the
    /// engine's (probed 2026-12-30 against SQL Server 2025: 2 in the text, 3 in
    /// a procedure it calls).
    /// </summary>
    internal int ExecutesqlCallerLevels;

    /// <summary>The modules and <c>EXEC('…')</c>s the running statement is inside, a scope each to <c>EXECUTE AS</c> and <c>REVERT</c>.</summary>
    internal int SecurityScopeLevel => this.NestingLevel - this.ExecutesqlLevels;

    /// <summary>
    /// How many of <see cref="NestingLevel"/>'s frames are view or inline
    /// function bodies, which count toward the cap but which real inlines
    /// into the referencing statement, so <c>@@NESTLEVEL</c> leaves them out
    /// (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    internal int InlinedBodyDepth;

    /// <summary>
    /// The views and inline functions whose bodies are being bound, outermost
    /// first: one named again beneath itself is refused (Msg 4429).
    /// </summary>
    internal readonly List<Schemas.SchemaObject> BodiesBeingBound = [];

    /// <summary>
    /// The server's installed <c>nested triggers</c> option as the request
    /// running on this session began: real reads it as the batch compiles,
    /// so a <c>RECONFIGURE</c> takes effect from the next request, dynamic
    /// SQL and procedures the request runs included (probed 2026-10-06
    /// against SQL Server 2025).
    /// </summary>
    internal bool NestedTriggersThisRequest = true;

    /// <summary>
    /// The server's installed <c>two digit year cutoff</c> as the request
    /// running on this session began: like
    /// <see cref="NestedTriggersThisRequest"/>, a <c>RECONFIGURE</c> reaches
    /// a session's conversions from its next request, dynamic SQL the request
    /// runs included (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal TwoDigitYearCutoff TwoDigitYearCutoffThisRequest = TwoDigitYearCutoff.Default;

    /// <summary>What date strings read by on this session, one instance while they stand.</summary>
    internal DateTextSettings DateTextSettings
    {
        get => field.Are(this.DateFormat, this.Language, this.TwoDigitYearCutoffThisRequest)
            ? field
            : field = new(this.DateFormat, this.Language, this.TwoDigitYearCutoffThisRequest);
    } = DateTextSettings.Default;

    /// <summary>
    /// Has date strings read by this session's settings from here on. Whatever
    /// runs a session's statements or goes on producing their rows calls it
    /// first, another session having published its own on the same thread;
    /// it is free where they stand already.
    /// </summary>
    internal void PublishDateTextSettings() => DateTextSettings.Current = this.DateTextSettings;

    /// <summary>
    /// Counts each time a statement on this session applies a row-level
    /// security predicate. A statement compares it with the count it started
    /// at, nested statements included, to tell whether its conversion errors
    /// read redacted (see <see cref="Parser.SecurityPredicateRunner.For"/>).
    /// </summary>
    internal int RowSecurityMarks;

    /// <summary>
    /// How many natively compiled modules' <c>BEGIN ATOMIC</c> blocks the
    /// session is running inside. A memory-optimized table reached there runs
    /// at the block's own isolation level, so the session-level rules real
    /// applies elsewhere (Msg 41368 / 41333 / 41332) don't.
    /// </summary>
    internal int AtomicBlockDepth;

    /// <summary>Real SQL Server's combined nesting cap (probe-confirmed).</summary>
    internal const int MaxNestingLevel = 32;

    /// <summary>
    /// True while an <c>INSERT … EXEC</c> is draining its source EXEC's
    /// result sets on this connection. An <c>INSERT … EXEC</c> encountered
    /// while this is set (i.e. inside the executed procedure / dynamic
    /// batch) raises <strong>Msg 8164</strong> "An INSERT EXEC statement
    /// cannot be nested." (probe-confirmed against SQL Server 2025).
    /// </summary>
    internal bool InsertExecActive;

    /// <summary>
    /// The columns an <c>INSERT … EXEC</c> in progress writes, which each
    /// <c>SELECT</c> the executed body runs is judged against as it compiles
    /// and converts its rows to as it produces them; null otherwise.
    /// </summary>
    internal InsertExecTarget? InsertExecTarget;

    /// <summary>
    /// Sets the <c>INSERT … EXEC</c> in progress aside while the engine or a
    /// CLR routine runs a batch whose rows it reads itself, which are neither
    /// judged against the target nor converted to its types.
    /// </summary>
    internal Parser.ParserScope<InsertExecTarget?> ReadsRowsItself(bool itself = true) =>
        Parser.ParserScope.Enter(ref this.InsertExecTarget, itself ? this.InsertExecTarget?.ForOthersRows() : this.InsertExecTarget);

    /// <summary>
    /// The triggers mid-fire on this connection, innermost last: each frame
    /// carries the trigger's ObjectId, whether it's an AFTER DML trigger and
    /// whether it's a DDL trigger (which <c>TRIGGER_NESTLEVEL</c> counts as
    /// AFTER, though the nesting rule below doesn't). The
    /// DML dispatcher reads it to decide whether a trigger fires at all —
    /// <c>Simulation.CanFireTrigger</c> holds the rules. A stack rather than a
    /// set because both rules are positional: direct recursion is the
    /// <em>innermost</em> frame naming the same trigger (real re-fires a
    /// trigger that's further up the stack — probe-confirmed indirect
    /// recursion), and the <c>nested triggers</c> server option asks whether
    /// any AFTER frame is present.
    /// </summary>
    internal readonly List<(int ObjectId, bool IsAfter, bool IsDdl)> FiringTriggers = [];

    /// <summary>
    /// Current trigger nesting depth — incremented each time a trigger
    /// body begins executing on this connection, decremented on exit.
    /// Surfaced by the <c>TRIGGER_NESTLEVEL()</c> scalar (probe-confirmed
    /// to return 1 at the top-level DML's first trigger and 2+ when
    /// trigger bodies fire further DML that itself triggers).
    /// </summary>
    internal int TriggerNestLevel;

    /// <summary>
    /// The context connection of the innermost SQLCLR routine running on this
    /// session, whose entry transaction a <c>COMMIT</c> or <c>ROLLBACK</c> may
    /// not end; <see langword="null"/> outside one.
    /// </summary>
    internal Simulation.ClrContextConnection? ClrContext;

    /// <summary>
    /// The undo log of the statement that fired the trigger currently
    /// running on this connection, or <c>null</c> outside any trigger.
    /// A trigger body doesn't get an atomic scope of its own: real SQL Server
    /// rolls back the firing statement and everything its triggers wrote as a
    /// single unit, so mutations underneath a trigger join this log instead of
    /// taking a throwaway one they'd commit on their own success
    /// (probe-confirmed — an audit-log INSERT in a body whose later statement
    /// throws does not survive, and neither does one written by a stored
    /// procedure the body called).
    /// Session-scoped rather than per-<see cref="Parser.BatchContext"/>
    /// precisely because it has to reach those nested modules, each of which
    /// runs in a child batch of its own.
    /// Only consulted in auto-commit: under an explicit transaction every
    /// statement already shares <c>SimulatedDbTransaction.UndoLog</c>, and the
    /// firing statement's marker covers the trigger's writes.
    /// </summary>
    internal Storage.UndoLog? TriggerStatementUndoLog;

    /// <summary>The log of the session's latest statement to write outside a transaction, empty once that is done.</summary>
    internal Storage.UndoLog? StatementLog;

    /// <summary>About how much real's log holds of what the session's transaction, or its statement outside one, has written (<see cref="Storage.UndoLog.LogLength"/>).</summary>
    internal long WrittenLogLength => (this.CurrentTransaction?.UndoLog ?? this.StatementLog)?.LogLength() ?? 0;

    /// <summary>
    /// How many transactions deep the session stands: its transaction's count,
    /// or the 1 of the auto-commit statement a trigger's or an
    /// <c>INSERT … EXEC</c>'s body runs in.
    /// </summary>
    internal int OpenTranCount => this.CurrentTransaction?.TranCount ?? (this.TriggerStatementUndoLog is not null ? 1 : 0);

    /// <summary>
    /// Whether an <c>EXECUTE</c> that <paramref name="entered"/> at another
    /// depth than it leaves is told so with Msg 266, which none under a trigger
    /// is, however deep it is called (probed 2026-12-27 against SQL Server
    /// 2025).
    /// </summary>
    internal bool ReportsTranCount(int entered) => this.TriggerNestLevel == 0 && this.OpenTranCount != entered;

    /// <summary>
    /// The statement-scoped locks of the auto-commit statement that fired the
    /// running trigger, paired with <see cref="TriggerStatementUndoLog"/>: the
    /// data locks a statement underneath takes — a body's write, a
    /// <c>REPEATABLE READ</c> read — join them as that statement ends, held
    /// until the firing statement's own end as real holds them to its
    /// transaction's (probed 2026-10-09 against SQL Server 2025: another
    /// session's read of a row a trigger body inserted waits while the firing
    /// statement's client reads the body's later rows). Null outside a trigger,
    /// and under an explicit transaction, whose own list holds them.
    /// </summary>
    internal List<(Storage.LockResource Resource, Storage.LockMode Mode, SessionToken Owner)>? TriggerStatementLocks;

    /// <summary>
    /// Set when a <c>ROLLBACK</c> or <c>COMMIT</c> inside the running trigger
    /// body ended the transaction — the user's, or the firing statement's own
    /// auto-commit unit, which reads as <c>@@TRANCOUNT</c> 1 in the body. The
    /// body runs on, and real then aborts the batch with Msg 3609 when it
    /// returns with no transaction open (probed 2026-09-26 and 2026-09-28
    /// against SQL Server 2025).
    /// </summary>
    internal bool TriggerTransactionEnded;

    /// <summary>
    /// Set when a trigger body ended the transaction and returned with another
    /// of its own open — which leaves the firing statement standing, where
    /// returning with none open is Msg 3609 (probed 2026-09-28 against SQL
    /// Server 2025).
    /// </summary>
    internal bool TriggerReplacedTransaction;

    /// <summary>
    /// Set when a logon trigger's <c>COMMIT</c> committed the unit the login
    /// runs in, after which nothing the bodies do refuses the login (probed
    /// 2026-09-28 against SQL Server 2025); read and cleared by
    /// <c>Simulation.FireLogonTriggers</c>.
    /// </summary>
    internal bool LogonUnitCommitted;

    /// <summary>
    /// The pending-version list of the statement that fired the currently
    /// running trigger, paired with <see cref="TriggerStatementUndoLog"/> so
    /// MVCC row versions created underneath a trigger are finalized or
    /// discarded with the firing statement rather than on their own.
    /// </summary>
    internal List<Storage.PendingVersionEntry>? TriggerStatementVersionEntries;

    /// <summary>
    /// The savepoints a trigger body's <c>SAVE TRANSACTION</c> set on
    /// <see cref="TriggerStatementUndoLog"/> — the auto-commit unit a body
    /// reads as <c>@@TRANCOUNT</c> 1 takes one as a transaction does, and a
    /// <c>ROLLBACK TRANSACTION</c> naming it undoes back to it (probed
    /// 2026-10-04 against SQL Server 2025). Each entry is the name, the undo
    /// log's position and the pending-version count when it was set.
    /// </summary>
    internal List<(string Name, int UndoPosition, int VersionEntryCount)>? TriggerUnitSavepoints;

    /// <summary>
    /// Set when an error a body's <c>TRY</c> caught under <c>XACT_ABORT ON</c>
    /// doomed <see cref="TriggerStatementUndoLog"/>'s auto-commit unit, as it
    /// dooms a user transaction: <c>XACT_STATE()</c> reads -1 and a write is
    /// Msg 3930 (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal bool TriggerUnitDoomed;

    /// <summary>
    /// While a DDL trigger's body runs, how many <c>TRY</c> frames were open
    /// around the statement it fired for and that statement's own
    /// <c>XACT_ABORT</c>, by which an error leaving the body for one of them
    /// dooms the transaction or not, from a DML trigger the body fires too;
    /// null outside one (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal (int TryFrames, bool XactAbort)? DdlTriggerCaller;

    /// <summary>
    /// Set when an error of severity 11 or higher was raised while the
    /// currently running trigger body executed and a <c>TRY</c> / <c>CATCH</c>
    /// swallowed it. The trigger dispatcher reads it when the body returns and
    /// raises Msg 3616, because real aborts the batch and rolls the unit back
    /// regardless of the body having handled the error itself
    /// (probe-confirmed). Saved and cleared per body so a handled error in one
    /// trigger doesn't condemn the next.
    /// Connection-scoped so an error caught inside a stored procedure the body
    /// called still counts, matching real.
    /// </summary>
    internal bool TriggerBodyErrorRaised;

    /// <summary>
    /// Suppresses database-scope DDL trigger firing for every statement on this
    /// session. Set by the BACPAC loader, whose synthesized DDL rebuilds a
    /// database that may already carry an audit trigger of its own — real's own
    /// import path disables DDL triggers for the same reason, and firing an
    /// imported trigger against half-built schema would fail the load.
    /// </summary>
    internal bool SuppressDdlTriggers;

    /// <summary>Whether the <c>ALTER</c> the session runs is <c>sp_refreshsqlmodule</c>'s, which affects no permission of the module.</summary>
    internal bool RefreshesModule;

    /// <summary>
    /// The instant every statement on this session takes as its time instead of
    /// the clock, or null for the clock: <c>RESTORE DATABASE</c> replays each
    /// object's DDL at the object's own creation instant, so its
    /// <c>create_date</c> comes back as it was backed up.
    /// </summary>
    internal DateTime? PinnedUtcNow;

    /// <summary>
    /// The schema an unqualified name created on this session lands in instead
    /// of the principal's default, or null: <c>RESTORE DATABASE</c> replays a
    /// module's verbatim definition in the schema the module was in.
    /// </summary>
    internal string? ReplayDefaultSchema;

    /// <summary>
    /// The name a module's <c>CREATE</c> on this session creates it under in
    /// place of the one it writes, or null, and the same for the table or view
    /// a trigger's names: <c>RESTORE DATABASE</c> replays a module's
    /// definition, which keeps the names it was written with through
    /// <c>sp_rename</c> and <c>ALTER SCHEMA … TRANSFER</c>.
    /// </summary>
    internal Parser.MultiPartName? ReplayName, ReplayParent;

    /// <summary>
    /// Whether a module's <c>CREATE</c> on this session leaves its body unbound
    /// and finds a renamed type by a name it once had: <c>RESTORE DATABASE</c>
    /// brings back a module whose text no longer binds as it was, to fail where
    /// it is called.
    /// </summary>
    internal bool ReplaysUnbound;

    /// <summary>
    /// <c>@@IDENTITY</c>: the last identity value an INSERT on this session
    /// produced, in any scope but a function's. Cleared (set to <c>null</c>)
    /// by an INSERT whose target takes none (<see cref="SettleInsertIdentity"/>),
    /// except that a trigger generating none leaves its firing statement's
    /// value in place — see <see cref="IdentityScope"/>.
    /// </summary>
    internal Int128? LastIdentity;

    /// <summary>
    /// <c>SCOPE_IDENTITY()</c>: <see cref="LastIdentity"/> as the current
    /// scope — the batch, a procedure, trigger or function body, a dynamic-SQL
    /// batch — last set it; each scope starts at <c>null</c> and its caller
    /// reads its own value again when it returns (<see cref="IdentityScope"/>).
    /// </summary>
    internal Int128? ScopeIdentity;

    /// <summary>
    /// How many INSERTs on this session have produced an identity value — what
    /// tells <see cref="IdentityScope"/> whether a trigger produced one.
    /// </summary>
    internal long IdentityGenerations;

    /// <summary>
    /// The last identity value drawn in any scope but a function's, whatever an
    /// INSERT into a table without one has made of <see cref="LastIdentity"/>
    /// since: what a trigger leaves <c>@@IDENTITY</c>.
    /// </summary>
    internal Int128? LastDrawnIdentity;

    /// <summary>
    /// Records an INSERT's identity outcome in both <see cref="LastIdentity"/>
    /// and <see cref="ScopeIdentity"/>: its last identity value, or
    /// <c>null</c> when it produced none.
    /// </summary>
    internal void RecordInsertIdentity(Int128? value)
    {
        this.LastIdentity = this.ScopeIdentity = value;
        if (value is null)
            return;
        this.LastDrawnIdentity = value;
        this.IdentityGenerations++;
    }

    /// <summary>
    /// Settles <c>@@IDENTITY</c> and <c>SCOPE_IDENTITY()</c> after an
    /// <c>INSERT</c>, a <c>SELECT … INTO</c> or a <c>MERGE</c> that has an
    /// insert action, whether it ran or not: NULL where the statement
    /// <paramref name="draws"/> no identity value, its target having no
    /// identity column or leaving its rows to an <c>INSTEAD OF</c> trigger;
    /// <paramref name="last"/>, the last value drawn, one an
    /// <c>IGNORE_DUP_KEY</c> index dropped after the last row written included;
    /// and what they were where no row was written (probed 2026-12-27 against
    /// SQL Server 2025).
    /// </summary>
    internal void SettleInsertIdentity(bool draws, Int128? last)
    {
        if (!draws || last is not null)
            this.RecordInsertIdentity(draws ? last : null);
    }

    /// <summary>
    /// The command a module body's batch reads its text through, kept between
    /// calls (see <see cref="RentBodyCommand"/>); null while a call holds it.
    /// </summary>
    private SimulatedDbCommand? idleBodyCommand;

    /// <summary>
    /// A command carrying <paramref name="bodyText"/> for a function's or
    /// trigger's body batch, handed back with <see cref="ReturnBodyCommand"/>
    /// once the call ends. Such a command carries nothing but its text, so the
    /// session keeps one for every call rather than building one per call
    /// (each registers for finalization); a call nested in another holding it
    /// builds its own.
    /// </summary>
    internal SimulatedDbCommand RentBodyCommand(string bodyText)
    {
        if (Interlocked.Exchange(ref this.idleBodyCommand, null) is not { } command)
        {
            command = new SimulatedDbCommand(this.Simulation, this);
#pragma warning disable CA1816 // The session keeps the command for its lifetime and never disposes it, so it needs no finalization.
            GC.SuppressFinalize(command);
#pragma warning restore CA1816
        }
#pragma warning disable CA2100 // A module's body text is the simulator's own stored span, not external input.
        command.CommandText = bodyText;
#pragma warning restore CA2100
        return command;
    }

    /// <summary>Hands back a command <see cref="RentBodyCommand"/> lent, for the next call.</summary>
    internal void ReturnBodyCommand(SimulatedDbCommand command) => Volatile.Write(ref this.idleBodyCommand, command);

    /// <summary>
    /// T-SQL cursors declared on this session, keyed case-insensitively by
    /// name (cursor names are identifiers, not <c>@</c>-prefixed). Populated
    /// by <c>DECLARE … CURSOR</c>, removed by <c>DEALLOCATE</c>; cleared on
    /// <see cref="Dispose"/> (cursors are session-scoped). The simulator
    /// collapses SQL Server's GLOBAL/LOCAL cursor-scope distinction into this
    /// single per-connection map.
    /// </summary>
    internal readonly ConcurrentDictionary<string, Cursor> Cursors = new(concurrencyLevel: 1, capacity: 0, BuiltInToken.Comparer);

    /// <summary>
    /// The session's live LOCAL cursors and cursor-variable cursors, each with
    /// the name <c>sys.dm_exec_cursors</c> reports it by, from its creation
    /// until it is destroyed. They live on the frames running, which another
    /// session can't reach, so it reads them here — real lists them for a
    /// session mid-batch, a blocked one for instance (probed 2026-10-17
    /// against SQL Server 2025).
    /// </summary>
    internal readonly ConcurrentDictionary<Cursor, string> FrameCursors = new(concurrencyLevel: 1, capacity: 0, ReferenceEqualityComparer.Instance);

    /// <summary>The statements prepared on this session, by handle.</summary>
    internal readonly Dictionary<int, PreparedStatement> PreparedStatements = [];

    /// <summary>The last prepared-statement handle handed out; a session numbers its handles from 1.</summary>
    private int lastPreparedHandle;

    /// <summary>The API server cursors open on this session, by handle.</summary>
    internal readonly Dictionary<int, ApiServerCursor> ApiCursors = [];

    /// <summary>The cursor statements prepared on this session, by handle.</summary>
    internal readonly Dictionary<int, PreparedApiCursor> PreparedApiCursors = [];

    /// <summary>
    /// The last prepared-cursor handle handed out; a session numbers its
    /// handles from 0x40000001 (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private int lastCursorPrepHandle = FirstCursorPrepHandle;

    private const int FirstCursorPrepHandle = 0x40000000;

    /// <summary>Prepares cursor <paramref name="statement"/> under the next handle, which it answers.</summary>
    internal int PrepareCursor(string statement, string declaration) =>
        this.StorePreparedCursor(new PreparedApiCursor(statement, declaration));

    /// <summary>Stores <paramref name="prepared"/> under the next cursor-preparation handle, which it answers.</summary>
    internal int StorePreparedCursor(PreparedApiCursor prepared)
    {
        var handle = ++this.lastCursorPrepHandle;
        this.PreparedApiCursors[handle] = prepared;
        return handle;
    }

    /// <summary>Prepares <paramref name="statement"/> under the next handle, which it answers.</summary>
    internal int Prepare(string statement, string declaration)
    {
        var handle = ++this.lastPreparedHandle;
        this.PreparedStatements[handle] = new PreparedStatement(statement, declaration);
        return handle;
    }

    /// <summary>
    /// Backs <c>@@FETCH_STATUS</c>: the status of the most recent <c>FETCH</c>
    /// on this connection (0 success, -1 past end / no row, -2 keyset member
    /// deleted). Session-global across all cursors, matching SQL Server.
    /// </summary>
    internal int LastFetchStatus;

    /// <summary>
    /// Backs <c>@@CURSOR_ROWS</c>: row count of the most recently OPENed cursor
    /// (count for STATIC / KEYSET, <c>-1</c> for DYNAMIC). Real SQL Server may
    /// transiently report a positive count for a freshly-opened dynamic cursor
    /// (asynchronous population); the simulator reports <c>-1</c> throughout.
    /// </summary>
    internal int LastCursorRows;

    /// <summary>
    /// The last handle given a cursor this session declared — the number
    /// <c>sp_describe_cursor</c> reports as <c>cursor_handle</c>. Real hands a
    /// fresh session's first cursor 180150003 and each later one the next odd
    /// number (probed 2026-09-29 against SQL Server 2025).
    /// </summary>
    internal int LastCursorHandle = FirstCursorHandle;

    private const int FirstCursorHandle = 180150001;

    /// <summary>
    /// The one table <c>SET IDENTITY_INSERT … ON</c> has on in this session, or
    /// null. The setting is the table's, not its name's: it follows a rename,
    /// and a table made under a dropped one's name starts without it, while a
    /// drop rolled back leaves it on (probed 2027-01-01 against SQL Server
    /// 2025). Whether a dropped table still holds it is
    /// <see cref="IdentityInsertHolder"/>'s to say.
    /// </summary>
    internal HeapTable? IdentityInsertTable;

    /// <summary><see cref="IdentityInsertTable"/> while that table exists, which keeps another from taking the setting.</summary>
    internal HeapTable? IdentityInsertHolder
    {
        get
        {
            if (this.IdentityInsertTable is not { } table)
                return null;
            if (table.OwningDatabase is not { } owner)
                return Exists(this.TempTables) || Exists(this.Simulation.GlobalTempTables) ? table : null;
            foreach (var (_, schema) in owner.Schemas)
            {
                if (schema.SchemaId == table.SchemaId)
                    return Exists(schema.HeapTables) ? table : null;
            }
            return null;

            bool Exists(ConcurrentDictionary<string, HeapTable> tables) => tables.TryGetValue(table.Name, out var found) && ReferenceEquals(found, table);
        }
    }

    /// <summary>
    /// Per-session key/value store backing <c>SESSION_CONTEXT(key)</c> and
    /// <c>sp_set_session_context</c>. Keys are case-sensitive (<see cref="StringComparer.Ordinal"/>),
    /// matching SQL Server's binary key comparison regardless of database
    /// collation (probe-confirmed: a key set as <c>TenantId</c> isn't readable
    /// as <c>tenantid</c>). Each entry carries the stored value (type-preserved,
    /// though <c>SESSION_CONTEXT</c> surfaces it as nvarchar since the simulator
    /// has no <c>sql_variant</c>) and whether it was set <c>@read_only = 1</c>
    /// — a read-only key rejects further writes with Msg 15664. Session-scoped:
    /// lives for the connection's lifetime, persisting across batches.
    /// </summary>
    internal readonly Dictionary<string, (SqlValue Value, bool ReadOnly)> SessionContext = new(SessionContextKeyComparer.Instance);

    /// <summary>
    /// Backs <c>CONTEXT_INFO()</c> / <c>SET CONTEXT_INFO</c>: the bytes as set,
    /// at most 128, null until the first <c>SET CONTEXT_INFO</c>.
    /// <c>CONTEXT_INFO()</c> right-pads them to 128 and reads an empty value as
    /// NULL, while <c>sys.dm_exec_requests</c> reports them as set (probed
    /// 2026-10-04 against SQL Server 2025). Session-scoped.
    /// </summary>
    internal byte[]? ContextInfo;

    /// <summary>
    /// The <see cref="ContextInfo"/> the session had when its last command
    /// ended, which is what <c>sys.dm_exec_sessions</c> reports — a
    /// <c>SET CONTEXT_INFO</c> shows there from the next batch on (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal byte[]? ReportedContextInfo;

    /// <summary>
    /// Active session-scoped trace flags toggled via <c>DBCC TRACEON(N)</c>
    /// / <c>DBCC TRACEOFF(N)</c>; the server-wide ones a <c>-1</c> argument
    /// turns on live in <see cref="Simulation.GlobalTraceFlags"/>.
    /// </summary>
    internal readonly HashSet<int> TraceFlags = [];

    /// <summary>Whether the session ever switched one, on or off.</summary>
    internal bool SwitchedTraceFlag;

    /// <summary>
    /// Decides whether string truncation should raise the verbose Msg 2628
    /// (with table, column, and truncated value) or the legacy Msg 8152
    /// (single line, no detail): this connection's trace flag 460 forces
    /// verbose whatever else says; otherwise the current database's
    /// <c>VERBOSE_TRUNCATION_WARNINGS</c> scoped configuration selects it at a
    /// compatibility level of 150 or more (probed 2026-09-27 against SQL
    /// Server 2025: level 140 stays legacy with the option on, and trace flag
    /// 460 wins over the option off).
    /// </summary>
    internal bool IsVerboseTruncationActive() =>
        this.TraceFlags.Contains(460)
        || this.Simulation.IsGlobalTraceFlagOn(460)
        || (this.CurrentDatabase.ScopedConfiguration.VerboseTruncationWarnings
            && this.CurrentDatabase.CompatibilityLevel >= CompatibilityLevel.Sql150);

    /// <summary>
    /// Fires once per informational message a command produces — a
    /// <c>PRINT</c>, a severity-0-10 <c>RAISERROR</c>, a warning — as the
    /// command's execution reaches it: during <c>ExecuteReader</c> for what
    /// precedes the first result set and during <c>NextResult</c> for what
    /// follows, in order with the results. As with SqlClient, a message that
    /// shares a stretch of the batch with an error travels in that error's
    /// exception instead, and <c>ExecuteNonQuery</c> / <c>ExecuteScalar</c>
    /// deliver a batch's messages once it completes, <c>ExecuteNonQuery</c>
    /// all in one event. Mirrors the shape of
    /// <c>SqlConnection.InfoMessage</c> so consumers can subscribe identically
    /// after casting a base-typed <see cref="DbConnection"/> down to
    /// <see cref="SimulatedDbConnection"/>.
    /// </summary>
    public event EventHandler<SimulatedInfoMessageEventArgs>? InfoMessage;

    /// <summary>
    /// Informational messages the engine has produced and no statement has
    /// yet placed in the outcome stream. The dispatch loop drains it around
    /// each statement's outcomes; a wrapper that consumes a body's outcomes
    /// itself (a trigger, <c>INSERT … EXEC</c>) hands the body's messages back
    /// here so the enclosing statement places them.
    /// </summary>
    internal readonly PendingMessageQueue PendingMessages;

    /// <summary>Delivers <paramref name="messages"/> to <see cref="InfoMessage"/> subscribers in one event.</summary>
    internal void RaiseInfoMessages(List<SimulatedError> messages)
    {
        if (this.InfoMessage is not { } handlers)
            return;
        using var culture = CultureScope.Host();
        // Between two stretches of its command, which can wait here for a
        // command another thread runs on the connection.
        var steppedOut = this.engineCalls.StepOut();
        try
        {
            handlers(this, new SimulatedInfoMessageEventArgs(new SimulatedErrorCollection([.. messages])));
        }
#pragma warning disable CA1031 // SqlClient lets nothing a handler throws reach the command.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
        if (steppedOut is not null && !this.engineCalls.StepIn(steppedOut))
            throw new InvalidOperationException(ClosedConnection);
    }

    /// <summary>
    /// Until one is set, the connection string announces what the connection
    /// is: a MARS one, whose overlapping readers it allows and whose rules it
    /// applies (see <see cref="RefuseNewRequest"/>). EF Core reads the keyword
    /// to decide whether a user transaction's <c>SaveChanges</c> may take a
    /// savepoint, which real refuses with Msg 3981 while a reader in the
    /// transaction is open.
    /// </summary>
    private string connectionString = "MultipleActiveResultSets=True";
    private string? pendingUserId;
    private string? pendingPassword;
    private string? pendingInitialCatalog;

    /// <inheritdoc/>
    [AllowNull]
    public override string ConnectionString
    {
        get => this.connectionString;
        set
        {
            // SqlConnection forbids mutating the connection string on an open
            // connection; mirror that. The connection is bound to its
            // Simulation at creation, so Data Source / Server are ignored — the
            // parser recognizes only the credential + database keywords that
            // carry meaning in-process.
            if (this.state == ConnectionState.Open)
                throw new InvalidOperationException("Not allowed to change the 'ConnectionString' property. The connection's current state is open.");
            this.ParseConnectionString(value);
        }
    }

    /// <summary>
    /// Minimal <c>SqlConnectionStringBuilder</c>-style parser: splits on
    /// <c>;</c>, matches keys case-insensitively, and captures the credential,
    /// initial-catalog and client-identity keywords that carry in-process
    /// meaning (<c>User ID</c>/<c>UID</c>, <c>Password</c>/<c>PWD</c>,
    /// <c>Initial Catalog</c>/<c>Database</c>, <c>Workstation ID</c>/<c>WSID</c>,
    /// <c>Application Name</c>/<c>App</c>), <c>MultipleActiveResultSets</c> and
    /// <c>ConnectRetryCount</c>. Every other keyword (Server,
    /// Encrypt, Pooling, …) is accepted and ignored — the connection is already
    /// bound to its Simulation. Values may be wrapped in matching single or
    /// double quotes.
    /// </summary>
    private void ParseConnectionString(string? value)
    {
        this.connectionString = value ?? "";
        this.allowsOverlappingReaders = false;
        this.ScopesTransactionsToBatch = false;
        this.connectRetryCount = 1;
        this.pendingUserId = null;
        this.pendingPassword = null;
        this.pendingInitialCatalog = null;
        this.ClientHostName = "";
        this.ClientApplicationName = "";
        if (string.IsNullOrEmpty(value))
            return;
        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = part.IndexOf('=', StringComparison.Ordinal);
            if (equals < 0)
                continue;
            var key = part[..equals].Trim();
            var raw = part[(equals + 1)..].Trim();
            var unquoted = raw.Length >= 2 && ((raw[0] == '\'' && raw[^1] == '\'') || (raw[0] == '"' && raw[^1] == '"'))
                ? raw[1..^1]
                : raw;
            if (KeyMatches(key, "User ID", "UID"))
                this.pendingUserId = unquoted;
            else if (KeyMatches(key, "Password", "PWD"))
                this.pendingPassword = unquoted;
            else if (KeyMatches(key, "Initial Catalog", "Database"))
                this.pendingInitialCatalog = unquoted;
            else if (KeyMatches(key, "Workstation ID", "WSID"))
                this.ClientHostName = unquoted;
            else if (KeyMatches(key, "Application Name", "App"))
                this.ClientApplicationName = unquoted;
            else if (KeyMatches(key, "MultipleActiveResultSets", "Multiple Active Result Sets"))
                this.allowsOverlappingReaders = this.ScopesTransactionsToBatch = BuiltInToken.Equals(unquoted, "true") || BuiltInToken.Equals(unquoted, "yes");
            else if (KeyMatches(key, "Connect Retry Count", "ConnectRetryCount") && int.TryParse(unquoted, NumberStyles.None, CultureInfo.InvariantCulture, out var retries))
                this.connectRetryCount = retries;
        }
    }

    private static bool KeyMatches(string key, string canonical, string alias) =>
        key.Equals(canonical, StringComparison.OrdinalIgnoreCase)
        || key.Equals(alias, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public override string Database => this.CurrentDatabase.Name;

    /// <summary>
    /// The fixed data-source name reported by <see cref="DataSource"/>.
    /// Real <c>SqlException.Server</c> / <c>SqlError.Server</c> carry the
    /// connection's data source (probe-confirmed against SQL Server 2025 —
    /// <c>ex.Server</c> reports <c>localhost,1433</c>, the connect target, not
    /// the server's <c>@@SERVERNAME</c>), so simulated errors stamp this value
    /// as their <see cref="SimulatedError.Server"/>. Distinct from the TDS
    /// ERROR-token server field, which carries the server's own name
    /// (<c>SIMULATED</c>, matching <c>SERVERPROPERTY('ServerName')</c>).
    /// </summary>
    internal const string DataSourceName = "simulator";

    /// <inheritdoc/>
    public override string DataSource => DataSourceName;

    /// <inheritdoc/>
    public override string ServerVersion
    {
        get
        {
            this.RequireOpen();
            return ReferenceBuild.MajorMinorBuild;
        }
    }

    // SqlClient's refusal of what only an open connection can do or tell.
    private void RequireOpen()
    {
        if (this.state != ConnectionState.Open)
            throw new InvalidOperationException(ClosedConnection);
    }

    private const string ClosedConnection = "Invalid operation. The connection is closed.";

    private ConnectionState state;

    /// <inheritdoc/>
    public override ConnectionState State => this.state;

    /// <summary>
    /// Switches the session's current database to the named one, the
    /// ADO.NET equivalent of issuing <c>USE &lt;db&gt;</c> on this connection.
    /// A missing database raises Msg 911 (the same error the <c>USE</c> path
    /// reports); a null or empty name raises <see cref="ArgumentException"/>,
    /// matching SqlClient. Like <c>USE</c>, the switch is not transactional.
    /// </summary>
    public override void ChangeDatabase(string databaseName)
    {
        this.RequireOpen();
        // The message names a blank name too, which goes to the server all the
        // same and is a database that doesn't exist.
        if (string.IsNullOrEmpty(databaseName))
            throw new ArgumentException("Database cannot be null, the empty string, or string of only whitespace.");
        this.RecoverKilledSession();
        this.RefuseBesideOpenReader();
        using var call = this.EnterEngine(ClosedConnection);
        using var culture = CultureScope.Engine();

        Simulation.SwitchDatabase(this, databaseName);
        this.RowCountLost = false;
    }

    /// <summary>
    /// Session-owned application locks (<c>sp_getapplock @LockOwner =
    /// 'Session'</c>), one entry per successful acquire (probe-confirmed
    /// reference counting: N acquires need N releases). Released in bulk at
    /// <see cref="Close"/> / <see cref="Dispose(bool)"/> — probe-confirmed
    /// that session-owned locks release when the session ends, surviving any
    /// number of intervening transactions. Transaction-owned locks live on
    /// <c>SimulatedDbTransaction.TransactionAppLocks</c> instead.
    /// </summary>
    internal readonly List<AppLockHold> SessionAppLocks = [];

    /// <summary>
    /// Releases every session-owned application lock. Idempotent — the list
    /// clears — so the <see cref="Close"/>-then-<see cref="Dispose(bool)"/>
    /// sequence releases once.
    /// </summary>
    private void ReleaseSessionAppLocks()
    {
        var manager = this.Simulation.LockManager;
        for (var i = this.SessionAppLocks.Count - 1; i >= 0; i--)
            manager.Release(this.SessionAppLocks[i].LockResource, this.SessionAppLocks[i].Mode, this.Session);
        this.SessionAppLocks.Clear();
    }

    /// <summary>
    /// The readers opened on the connection and not yet closed, which closing
    /// the connection closes first, each running what remains of its batch to
    /// its end, as SqlClient's close does (probed 2026-10-09 against SQL
    /// Server 2025: a batch whose reader was two rows into a 2,000-row result
    /// when its connection closed ran its later statements, a transaction it
    /// began and committed included).
    /// A reader of a statement running on a thread of its own is named weakly
    /// (<see cref="HoldReaderWeakly"/>), since that thread keeps the
    /// connection reachable and a reader its application dropped unclosed
    /// must still be collectible for the statement to notice.
    /// </summary>
    private readonly List<object> openReaders = [];

    internal void TrackReader(SimulatedDbDataReader reader, bool weakly)
    {
        lock (this.openReaders)
            this.openReaders.Add(weakly ? new WeakReference<SimulatedDbDataReader>(reader) : reader);
    }

    // Whether the connection string asks for what one never set has: a MARS
    // connection, whose commands may run beside its open readers.
    private bool allowsOverlappingReaders = true;

    /// <summary>
    /// Refuses what SqlClient refuses beside a reader not yet closed, however
    /// far it has read: any command, transaction request or change of database
    /// on a connection whose string doesn't ask for
    /// <c>MultipleActiveResultSets</c>, and the reader's own
    /// <paramref name="command"/> on one that does (compared 2026-12-27 with
    /// SqlClient 8.0).
    /// </summary>
    internal void RefuseBesideOpenReader(SimulatedDbCommand? command = null)
    {
        lock (this.openReaders)
        {
            foreach (var tracked in this.openReaders)
            {
                var reader = tracked as SimulatedDbDataReader ?? (((WeakReference<SimulatedDbDataReader>)tracked).TryGetTarget(out var alive) ? alive : null);
                if (reader is null || reader.IsClosed)
                    continue;
                if (!this.allowsOverlappingReaders)
                    throw new InvalidOperationException("There is already an open DataReader associated with this Connection which must be closed first.");
                if (command is not null && reader.IsOf(command))
                    throw new InvalidOperationException("There is already an open DataReader associated with this Command which must be closed first.");
            }
        }
    }

    private bool HasOpenReader()
    {
        lock (this.openReaders)
        {
            return this.openReaders.Exists(static tracked =>
                (tracked as SimulatedDbDataReader ?? (((WeakReference<SimulatedDbDataReader>)tracked).TryGetTarget(out var alive) ? alive : null)) is { IsClosed: false });
        }
    }

    /// <summary>Names <paramref name="reader"/> weakly among <see cref="openReaders"/> from now on.</summary>
    internal void HoldReaderWeakly(SimulatedDbDataReader reader)
    {
        lock (this.openReaders)
        {
            var at = this.openReaders.IndexOf(reader);
            if (at >= 0)
                this.openReaders[at] = new WeakReference<SimulatedDbDataReader>(reader);
        }
    }

    internal void ForgetReader(SimulatedDbDataReader reader)
    {
        lock (this.openReaders)
        {
            for (var i = this.openReaders.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(this.openReaders[i], reader)
                    || (this.openReaders[i] is WeakReference<SimulatedDbDataReader> weak && (!weak.TryGetTarget(out var open) || ReferenceEquals(open, reader))))
                {
                    this.openReaders.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>Closes each reader still open, the latest first (see <see cref="openReaders"/>).</summary>
    private void CloseOpenReaders() => this.EndOpenReaders(abandon: false);

    /// <summary>
    /// Ends each reader still open without running the rest of its batch, as
    /// real ends the request of a session whose client went away: the
    /// abandoned-session sweep, whose session no client will read again.
    /// </summary>
    internal void AbandonOpenReaders() => this.EndOpenReaders(abandon: true);

    private void EndOpenReaders(bool abandon)
    {
        object[] open;
        lock (this.openReaders)
        {
            if (this.openReaders.Count == 0)
                return;
            open = [.. this.openReaders];
        }
        for (var i = open.Length - 1; i >= 0; i--)
        {
            var reader = open[i] switch
            {
                SimulatedDbDataReader held => held,
                WeakReference<SimulatedDbDataReader> weak => weak.TryGetTarget(out var alive) ? alive : null,
                _ => null,
            };
            if (abandon)
                reader?.Abandon();
            else
                _ = reader?.CloseCore();
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The session ends with it: an open transaction rolls back, and its
    /// temporary tables, cursors, locks, <c>SET</c> options and place in
    /// another database go, so that opening the connection again begins one
    /// afresh, as SqlClient's does, whose pool resets the session it hands out.
    /// </remarks>
    public override void Close()
    {
        if (this.CloseSession())
            this.OnStateChange(ClosedByCaller);
    }

    private static readonly StateChangeEventArgs ClosedByCaller = new(ConnectionState.Open, ConnectionState.Closed);
    private static readonly StateChangeEventArgs OpenedByCaller = new(ConnectionState.Closed, ConnectionState.Open);

    // Ends the session, saying whether the connection was open.
    private bool CloseSession()
    {
        using var culture = CultureScope.Engine();
        this.EndRunningCommands();
        this.CloseOpenReaders();
        // A reader that takes its connection along has closed it by now.
        var wasOpen = this.state == ConnectionState.Open;
        this.EndBackgroundProduction();
        this.AbandonSuspendedStreams();
        this.AbandonParkedBulkText();
        lock (this.sessionGate)
        {
            this.ForgetRequests();
            this.ReleaseSessionAppLocks();
            this.state = ConnectionState.Closed;
        }
        if (this.sessionEnded)
            return wasOpen;
        this.sessionEnded = true;
        // Clearing the dict releases each table's Heap and LOB pages for GC;
        // nothing else holds long-lived references to them after the session
        // ends.
        this.TempTables.Clear();
        this.shadowedTempTables.Clear();
        // Prepared XML documents are session-scoped too; releasing them here
        // is what makes a session that forgot sp_xml_removedocument stop
        // holding its DOMs.
        this.PreparedXmlDocuments.Clear();
        lock (this.OpenSymmetricKeys)
            this.OpenSymmetricKeys.Clear();
        lock (this.OpenMasterKeys)
            this.OpenMasterKeys.Clear();
        // The open GLOBAL cursors may still hold SCROLL_LOCKS locks.
        if (!this.Cursors.IsEmptyLockFree())
        {
            foreach (var (_, cursor) in this.Cursors)
                cursor.ReleaseScrollLocks(this);
            this.Cursors.Clear();
        }
        this.FrameCursors.Clear();
        if (this.Session.OwnsTempdbObjects)
            this.DropTempdbObjects();
        return wasOpen;
    }

    private void DropTempdbObjects()
    {
        // Probe-confirmed against SQL Server 2025 (pooling disabled) that
        // owner-disconnect drops ##foo unconditionally, regardless of other
        // sessions' prior or in-flight references. Enumerating a
        // ConcurrentDictionary tolerates removals mid-walk, this loop's own and
        // other connections' alike.
        foreach (var (name, _) in this.Simulation.GlobalTempTables)
        {
            if (this.Simulation.GlobalTempTables.TryGetValue(name, out var table)
                && ReferenceEquals(table.OwnerSession, this.Session))
            {
                _ = this.Simulation.GlobalTempTables.TryRemove(name, out _);
            }
        }
        // Temporary procedures, local and global, end with the session that
        // created them — a pooled connection's reset included — while a call
        // already running finishes (probed 2026-10-16 against SQL Server 2025).
        var tempdbProcedures = this.Simulation.TempdbDbo.Procedures;
        foreach (var (name, procedure) in tempdbProcedures)
        {
            if (ReferenceEquals(procedure.OwnerSession, this.Session))
                _ = tempdbProcedures.TryRemove(new KeyValuePair<string, Schemas.Procedure>(name, procedure));
        }
    }

    // Whether the connection's session has ended, by a close or for good.
    private bool sessionEnded;

    private readonly EngineCalls engineCalls;

    /// <summary>
    /// The calls into the engine that run a connection's commands. The
    /// commands of several threads take turns, a reader's between one call
    /// that produces rows and the next, as the requests of a MARS session do on
    /// the TDS endpoint: real, under MARS, serves a connection several threads
    /// share (probed 2026-12-28 against SQL Server 2025, six threads). A call
    /// within another — a message handler's command, or one a statement running
    /// on a thread of its own makes — is part of that one's turn, and a
    /// production in the background has a turn until it ends.
    /// </summary>
    internal sealed class EngineCalls(SimulatedDbConnection connection)
    {
        // Waited on, so a plain object rather than a Lock.
        private readonly object gate = new();
        private readonly List<Call> calls = [];
        private readonly List<Waiter> waiters = [];
        private int closer;

        /// <summary>One call: the thread that made it, and the cancellation scope of the command it runs, null before that opens one.</summary>
        internal sealed class Call(int thread, ExecutionScope? scope)
        {
            /// <summary>The thread, 0 for a background production's until it begins.</summary>
            public int Thread = thread;

            public ExecutionScope? Scope = scope is { Disposed: false } ? scope : null;

            /// <summary>The statement producing its rows in the background here; null for any other call.</summary>
            public ResultStream? Production;

            /// <summary>Whether it waits for a lock another request of the session holds, its turn lent (<see cref="Lend"/>).</summary>
            public bool Lent;
        }

        /// <summary>
        /// A turn lent while its command waits for a lock, with what the
        /// session held of the command, which <see cref="Reclaim"/> puts back.
        /// </summary>
        internal sealed class Loan(EngineCalls calls, List<Call> lent, SimulatedDbConnection connection)
        {
            private readonly SessionRequest? request = connection.ExecutingRequest;
            private readonly Storage.OwnWriteImages? ownWrites = connection.ActiveOwnWriteImages;
            private readonly int? thread = connection.CurrentExecutingThreadId;

            /// <summary>Takes the turn back once whoever reads on in it has left, for the command to run on.</summary>
            public void Reclaim()
            {
                calls.Reclaim(lent);
                if (this.request is { } waited)
                    connection.ResumeRequest(waited);
                connection.CurrentExecutingThreadId = this.thread;
                connection.ActiveOwnWriteImages = this.ownWrites;
            }
        }

        /// <summary>A thread waiting for its turn, on behalf of a command that a <see cref="SimulatedDbCommand.Cancel"/> can end the wait of.</summary>
        internal sealed class Waiter(EngineCalls calls, ExecutionScope? scope, bool readsOn)
        {
            /// <summary>Whether it is an open reader's, reading on or closing, which a lent turn is for.</summary>
            public readonly bool ReadsOn = readsOn;

            public readonly int Thread = Environment.CurrentManagedThreadId;
            public readonly ExecutionScope? Scope = scope;
            private readonly long since = Environment.TickCount64;
            public bool Granted, Cancelled;

            /// <summary>
            /// Whether it has waited so long that the next turn is its own.
            /// Until then a turn goes to whichever thread asks first, mostly
            /// the one that had it: handing each to the next in line costs a
            /// thread switch a call.
            /// </summary>
            public bool Overdue => Environment.TickCount64 - this.since >= 10;

            public void Cancel()
            {
                lock (calls.gate)
                {
                    this.Cancelled = true;
                    Monitor.PulseAll(calls.gate);
                }
            }
        }

        /// <summary>
        /// Whether more than one call is under way, one within another or a
        /// production in the background beside its consumer. While only one
        /// is, the connection holds its scope.
        /// </summary>
        public volatile bool Overlap;

        /// <summary>
        /// Notes a call of the caller's thread once its turn comes, or answers
        /// that another is closing the connection or has.
        /// <paramref name="scope"/> is the cancellation scope of the command it
        /// runs on, null for one that opens its own there, and
        /// <paramref name="command"/> the command, whose
        /// <see cref="DbCommand.CommandTimeout"/> and cancel the wait answers to.
        /// <paramref name="readsOn"/> says that an open reader reads on or
        /// closes, which may let go of a lock the turn is lent to wait for.
        /// </summary>
        public bool TryEnter(ExecutionScope? scope = null, SimulatedDbCommand? command = null, bool readsOn = false)
        {
            if (command is { } asking)
                asking.WaitedForTurn = default;
            var own = Environment.CurrentManagedThreadId;
            lock (this.gate)
            {
                if (this.WithinTurn(own))
                {
                    this.calls.Add(new(own, scope));
                    this.Settle();
                    return true;
                }
                if (this.closer != 0 && this.closer != own)
                    return false;
                var free = readsOn && this.calls.Count != 0 ? this.IsLent : this.calls.Count == 0 && this.waiters is not [{ Overdue: true }, ..];
                if (!free && this.closer != own)
                    return this.AwaitTurn(new Waiter(this, scope, readsOn), command);
                this.calls.Add(new(own, scope));
                this.Settle();
                return true;
            }
        }

        // Whether the turn is lent, nobody reading on in it and its owner still
        // waiting for its lock.
        private bool IsLent => this.reclaiming == 0 && this.calls.TrueForAll(static call => call.Lent);

        private int reclaiming;

        /// <summary>Whether <paramref name="call"/> runs in the turn the caller's thread has.</summary>
        public bool SharesTurn(Call call)
        {
            var own = Environment.CurrentManagedThreadId;
            lock (this.gate)
                return !call.Lent && this.calls.Contains(call) && this.InnermostOf(own) is not null;
        }

        /// <summary>
        /// Lends the turn the caller's thread has to the session's readers, one
        /// of which holds the lock it is about to wait for: reading on, or
        /// closing, lets go of it. Null for a thread in no turn, as on the TDS
        /// endpoint. Called under the lock manager's gate, so it waits for
        /// nobody.
        /// </summary>
        public Loan? Lend()
        {
            lock (this.gate)
            {
                var running = this.calls.FindAll(static call => !call.Lent);
                if (running.Count == 0 || !this.WithinTurn(Environment.CurrentManagedThreadId))
                    return null;
                foreach (var call in running)
                    call.Lent = true;
                Monitor.PulseAll(this.gate);
                return new(this, running, connection);
            }
        }

        private void Reclaim(List<Call> lent)
        {
            lock (this.gate)
            {
                this.reclaiming++;
                while (this.calls.Exists(static call => !call.Lent))
                    _ = Monitor.Wait(this.gate);
                this.reclaiming--;
                foreach (var call in lent)
                    call.Lent = false;
            }
        }

        // Whether a thread's call is part of the turn under way: its own
        // command's, or a thread's that runs a statement for the one whose turn
        // it is.
        private bool WithinTurn(int thread) => this.InnermostOf(thread) is not null || StatementCoroutine.OnAnyStatementThread;

        // Looped over rather than searched with a predicate, which captures
        // the thread: a command enters, begins its scope and leaves.
        private Call? InnermostOf(int thread)
        {
            for (var i = this.calls.Count - 1; i >= 0; i--)
            {
                if (this.calls[i].Thread == thread)
                    return this.calls[i];
            }
            return null;
        }

        private bool AwaitTurn(Waiter waiter, SimulatedDbCommand? command)
        {
            this.waiters.Add(waiter);
            if (command is { } begins)
                begins.WaitingTurn = waiter;
            var began = Environment.TickCount64;
            var deadline = command is { CommandTimeout: > 0 and var seconds } ? began + (seconds * 1000L) : long.MaxValue;
            ResultStream? behind = null;
            try
            {
                while (!waiter.Granted)
                {
                    // The wait counts toward the CommandTimeout of a production
                    // in the background, whose client isn't waiting for it
                    // otherwise.
                    if (this.calls.Find(static call => call is { Production: not null, Lent: false })?.Production is var producing && !ReferenceEquals(producing, behind))
                    {
                        behind?.EndWaitedFor();
                        behind = producing;
                        behind?.BeginWaitedFor();
                    }
                    if (this.closer != 0)
                        return false;
                    if (this.calls.Count == 0)
                    {
                        // Free, so nothing else would wake an overdue one.
                        if (this.waiters[0] is not { Overdue: true })
                            this.Grant(waiter);
                        else
                            this.PassTurn();
                        continue;
                    }
                    if (waiter.ReadsOn && this.IsLent)
                    {
                        this.Grant(waiter);
                        continue;
                    }
                    if (waiter.Cancelled)
                        throw SimulatedSqlException.Aggregate([SimulatedSqlException.CommandCancelled(), SimulatedSqlException.OperationCancelled()]);
                    var left = deadline - Environment.TickCount64;
                    if (left <= 0)
                        throw SimulatedSqlException.ExecutionTimeoutExpired();
                    _ = Monitor.Wait(this.gate, (int)Math.Min(left, int.MaxValue));
                }
                return true;
            }
            finally
            {
                behind?.EndWaitedFor();
                _ = this.waiters.Remove(waiter);
                if (command is { } ended)
                {
                    ended.WaitingTurn = null;
                    ended.WaitedForTurn = TimeSpan.FromMilliseconds(Environment.TickCount64 - began);
                }
                // Woken for a turn it didn't take.
                if (!waiter.Granted)
                    this.PassTurn();
            }
        }

        private void Grant(Waiter next)
        {
            _ = this.waiters.Remove(next);
            next.Granted = true;
            this.calls.Add(new(next.Thread, next.Scope));
            this.Settle();
        }

        // The turn has ended: it is the longest waiting thread's where it is
        // overdue, whose call is noted here so that none comes between, and
        // otherwise free, one of them woken to ask for it.
        private void PassTurn()
        {
            if (this.calls.Count != 0)
            {
                // Lent, it is the owner's to take back or another reader's.
                if (this.calls.Exists(static call => call.Lent))
                    Monitor.PulseAll(this.gate);
                return;
            }
            if (this.waiters.Count == 0 || this.closer != 0)
                return;
            if (!this.waiters[0].Overdue)
            {
                Monitor.Pulse(this.gate);
                return;
            }
            this.Grant(this.waiters[0]);
            Monitor.PulseAll(this.gate);
        }

        /// <summary>
        /// Notes the call of a production about to run in the background for
        /// the caller's thread, as part of the caller's turn or in one of its
        /// own, which lasts until <see cref="Leave(Call)"/>: null where another
        /// thread is closing the connection. The thread that runs it says so by
        /// <see cref="Call.Thread"/>.
        /// </summary>
        public Call? TryEnterBackground(ResultStream producing, ExecutionScope scope)
        {
            if (!this.TryEnter(readsOn: true))
                return null;
            var production = new Call(thread: 0, scope) { Production = producing };
            lock (this.gate)
            {
                this.calls.Add(production);
                Monitor.PulseAll(this.gate);
            }
            this.Leave();
            return production;
        }

        /// <summary>
        /// Gives up the turn of the caller's thread between two stretches of
        /// its command, for what another thread has to do first, answering the
        /// call <see cref="StepIn"/> takes one again for. Null, nothing given
        /// up, for a call within another or in none.
        /// </summary>
        public Call? StepOut()
        {
            lock (this.gate)
            {
                if (this.calls is not [{ } only] || only.Thread != Environment.CurrentManagedThreadId)
                    return null;
                this.calls.Clear();
                this.PassTurn();
                this.Settle();
                return only;
            }
        }

        /// <summary>Takes a turn again for <paramref name="call"/>; false where another thread is closing the connection.</summary>
        public bool StepIn(Call call) => this.TryEnter(call.Scope);

        /// <summary>
        /// Refuses other threads' calls from now on, for the caller's to close
        /// the connection: a command that found it open a moment ago hasn't
        /// necessarily entered.
        /// </summary>
        public void CloseToOthers()
        {
            lock (this.gate)
            {
                this.closer = Environment.CurrentManagedThreadId;
                Monitor.PulseAll(this.gate);
            }
        }

        public void Reopen()
        {
            lock (this.gate)
                this.closer = 0;
        }

        /// <summary>Ends the innermost call of the caller's thread.</summary>
        public void Leave()
        {
            var own = Environment.CurrentManagedThreadId;
            lock (this.gate)
            {
                if (this.InnermostOf(own) is { } innermost)
                    this.Leave(innermost);
            }
        }

        /// <summary>Ends <paramref name="call"/>, and with it the turn it is the last of.</summary>
        public void Leave(Call call)
        {
            lock (this.gate)
            {
                _ = this.calls.Remove(call);
                this.PassTurn();
                this.Settle();
            }
        }

        // A call left alone, or entering alone, finds the connection holding
        // its scope before it stops looking for its own.
        private void Settle()
        {
            if (this.calls is [{ Scope: { } alone }])
                connection.HoldScope(alone);
            this.Overlap = this.calls.Count > 1;
        }

        /// <summary>Notes the scope the calling thread's innermost command opened, answering whether another call is under way.</summary>
        public bool BeginScope(ExecutionScope scope)
        {
            var own = Environment.CurrentManagedThreadId;
            lock (this.gate)
            {
                var innermost = this.InnermostOf(own);
                if (innermost is { } noted)
                    noted.Scope = scope;
                return this.calls.Count > (innermost is null ? 0 : 1);
            }
        }

        /// <summary>The cancellation scope of the calling thread's command, null outside any or before it opens one.</summary>
        public ExecutionScope? OwnScope()
        {
            var own = Environment.CurrentManagedThreadId;
            lock (this.gate)
                return this.InnermostOf(own)?.Scope;
        }

        /// <summary>
        /// Cancels the scope of each other thread's command, which one
        /// beginning beside it may have replaced as the connection's.
        /// </summary>
        public void CancelOthers()
        {
            var own = Environment.CurrentManagedThreadId;
            ExecutionScope?[] scopes;
            lock (this.gate)
                scopes = [.. this.calls.Where(call => call.Thread != own).Select(static call => call.Scope)];
            foreach (var scope in scopes)
                scope?.CancelByUser();
        }

        /// <summary>Whether a thread other than the caller's is inside.</summary>
        public bool AnyOnAnotherThread()
        {
            var own = Environment.CurrentManagedThreadId;
            lock (this.gate)
            {
                foreach (var call in this.calls)
                {
                    if (call.Thread != own)
                        return true;
                }
                return false;
            }
        }
    }

    /// <summary>
    /// Has the calling thread run this connection's command, or begin or end
    /// its transaction, in its turn (<see cref="EngineCalls"/>) until the scope
    /// ends, for a <see cref="Close"/> on another to wait for, or refuses it in
    /// <paramref name="refusal"/>'s words where one is under way.
    /// <paramref name="scope"/> is the cancellation scope of a command run on,
    /// so that it can be reached.
    /// </summary>
    internal EngineCall EnterEngine(string refusal, ExecutionScope? scope = null, SimulatedDbCommand? command = null, bool readsOn = false) => new(this.engineCalls, refusal, scope, command, readsOn);

    /// <inheritdoc cref="EngineCalls.Lend"/>
    internal EngineCalls.Loan? LendTurn() => this.engineCalls.Lend();

    /// <summary><see cref="EngineCalls.TryEnterBackground"/>, for a connection whose commands take turns there: in process.</summary>
    internal EngineCalls.Call? TryEnterBackground(ResultStream producing, ExecutionScope scope) => this.engineCalls.TryEnterBackground(producing, scope);

    /// <inheritdoc cref="EngineCalls.Leave(EngineCalls.Call)"/>
    internal void LeaveBackground(EngineCalls.Call call) => this.engineCalls.Leave(call);

    /// <summary><see cref="EnterEngine"/> for a caller with nothing to say where another thread closes the connection; <see cref="LeaveEngine"/> ends it.</summary>
    internal bool TryEnterEngine(bool readsOn = false) => this.engineCalls.TryEnter(readsOn: readsOn);

    /// <inheritdoc cref="TryEnterEngine"/>
    internal void LeaveEngine() => this.engineCalls.Leave();

    /// <summary>One call of <see cref="EnterEngine"/>.</summary>
    internal readonly ref struct EngineCall
    {
        private readonly EngineCalls? calls;

        public EngineCall(EngineCalls calls, string refusal, ExecutionScope? scope, SimulatedDbCommand? command, bool readsOn)
        {
            this.calls = calls;
            if (!calls.TryEnter(scope, command, readsOn))
                throw new InvalidOperationException(refusal);
        }

        // Default for a call within another.
        public void Dispose() => this.calls?.Leave();
    }

    // Ends the commands other threads are running, whose transaction would
    // otherwise roll back under them, and the statements they had left commit
    // on their own. Each is cancelled again and again as it is waited for: one
    // that has only just begun has yet to set up what a cancel reaches.
    private void EndRunningCommands()
    {
        this.engineCalls.CloseToOthers();
        if (!this.engineCalls.AnyOnAnotherThread())
            return;
        this.closedOverCommands = true;
        this.endingCommands = true;
        var ended = SpinWait.SpinUntil(
            () =>
            {
                if (!this.engineCalls.AnyOnAnotherThread())
                    return true;
                this.engineCalls.CancelOthers();
                lock (this.requestsGate)
                {
                    foreach (var request in this.pendingRequests)
                        request.Cancel();
                }
                return false;
            },
            TimeSpan.FromSeconds(10));
        // One still running finds itself cancelled until the connection opens
        // again.
        if (ended)
            this.endingCommands = false;
    }

    private bool disposed;

    // What the first session began with, which each one after it begins with.
    private SessionSettings? atFirstLogin;

    /// <summary>
    /// Begins another session on a connection that was closed, with what a
    /// session has at its login and nothing of the one before it, under the
    /// same SPID, as real's <c>sp_reset_connection</c> does. Every field that
    /// holds session state is reset here or with <see cref="SessionSettings"/>;
    /// a test compares a reopened connection's fields with a new one's.
    /// </summary>
    private void BeginAnotherSession(SessionSettings settings)
    {
        this.sessionEnded = false;
        this.Security = SessionSecurityContext.CreateDefault();
        if (!this.Simulation.Databases.TryGetValue(settings.Database.Name, out var database) || !ReferenceEquals(database, settings.Database))
            this.CurrentDatabase = ResolveInitialDatabase(this.Simulation);
        // The isolation level is the one setting a reset leaves as it was
        // (probed 2026-12-27 against SQL Server 2025).
        var isolationLevel = this.Killed ? IsolationLevel.ReadCommitted : this.SessionIsolationLevel;
        settings.ApplyTo(this);
        this.SessionIsolationLevel = isolationLevel;
        this.PublishedSettings = null;
        this.FipsFlagger = 0;
        this.NoBrowseTable = false;
        this.DescribesCursor = false;
        this.ListedOnlyOptions = default;
        this.TraceFlags.Clear();
        this.SwitchedTraceFlag = false;
        this.ReportedContextInfo = null;
        this.PendingMessages.Clear();
        this.PendingQueryNotification = null;
        this.CursorsDeclaredInExecution = null;
        this.PreparedStatements.Clear();
        this.ApiCursors.Clear();
        this.PreparedApiCursors.Clear();
        this.lastPreparedXmlHandle = -1;
        this.lastPreparedHandle = 0;
        this.lastCursorPrepHandle = FirstCursorPrepHandle;
        this.LastCursorHandle = FirstCursorHandle;
        this.LastFetchStatus = 0;
        this.LastCursorRows = 0;
        this.XeLastRowCount = 0;
        this.LastDrawnIdentity = null;
        this.XmlSchemaRowSetNumber = 0;
        this.XmlDataSchemaNumber = 0;
        this.LastTempTableScopeId = 0;
        this.temporaryObjectSuffix = 0;
        this.Membership = TransactionMembership.None;
        this.BoundTranCount = 0;
        this.EndedUnderBinding = null;
        this.SharedLockOwner = null;
        if (this.Killed)
        {
            this.Killed = false;
            this.SessionEnding = false;
            this.Simulation.RegisterConnection(this);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The <paramref name="disposing"/> <see langword="false"/> arm is the
    /// finalizer's — <see cref="System.ComponentModel.Component"/> already
    /// gives every connection one, so a connection an application opened and
    /// dropped without disposing reaches this method at some GC's discretion.
    /// It hands itself to the simulation's abandoned-session queue (which
    /// resurrects it) instead of tearing down here: the teardown rolls a
    /// transaction back and pulses the lock manager's gate, and neither
    /// belongs on the finalizer thread. Real SqlClient's finalizer closes the
    /// socket the same way and the server resets the session; without this
    /// arm the session's locks, <c>##temp</c> tables and version-store pin
    /// would be held for the life of the process.
    /// </remarks>
    protected override void Dispose(bool disposing)
    {
        if (!disposing)
        {
            if (!this.Session.Reclaimed)
                this.Simulation.EnqueueAbandonedSession(this);
        }
        else if (!this.disposed)
        {
            this.disposed = true;
            var wasOpen = this.CloseSession();
            this.Session.Reclaimed = true;
            if (!ReferenceEquals(this.executionScope, ExecutionScope.Parked))
                this.executionScope.Dispose();
            this.Simulation.UnregisterConnection(this);
            this.connectionString = "";
            if (wasOpen)
                this.OnStateChange(ClosedByCaller);
        }
        base.Dispose(disposing);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Opening is a login, so the server's enabled logon triggers run once the
    /// identity is settled; one that fails refuses the open with Msg 17892 and
    /// leaves the connection closed.
    /// </remarks>
    public override void Open()
    {
        if (this.disposed)
            throw new InvalidOperationException("The ConnectionString property has not been initialized.");
        if (this.state == ConnectionState.Open)
            throw new InvalidOperationException("The connection was not closed. The connection's current state is open.");
        using (CultureScope.Engine())
        {
            this.OpenSession();
            try
            {
                this.Simulation.FireLogonTriggers(this, isPooled: false);
            }
            catch
            {
                _ = this.CloseSession();
                throw;
            }
            // Another thread may have disposed it meanwhile, finding it closed.
            if (this.disposed)
            {
                _ = this.CloseSession();
                throw new InvalidOperationException("The ConnectionString property has not been initialized.");
            }
        }
        this.OnStateChange(OpenedByCaller);
    }

    /// <summary>
    /// <see cref="Open"/> without the logon triggers, for the TDS endpoint,
    /// which settles the login's identity afterwards and fires them itself.
    /// </summary>
    /// <param name="recovered">
    /// The database a killed session was in, which its recovery opens whatever
    /// has become of the one it logged in to (probed 2026-12-28 against SQL
    /// Server 2025); null for an open.
    /// </param>
    internal void OpenSession(string? recovered = null)
    {
        // One closed before its first login has had no session to end.
        if (this.atFirstLogin is null)
            (this.atFirstLogin, this.sessionEnded) = (SessionSettings.Capture(this), false);
        else if (this.sessionEnded)
            this.BeginAnotherSession(this.atFirstLogin);
        this.OriginalDatabaseName = this.pendingInitialCatalog ?? "";
        // Connection-string authentication. A User ID validates against the
        // CREATE LOGIN registry (one with no SQL login accepts anything, mirroring the
        // TDS endpoint) and stamps the session principal to the login's mapped
        // database user in the target database; failures raise the Msg 18456 /
        // 4060 shapes. No User ID keeps exactly today's behavior — the default
        // dbo identity — with an optional Initial Catalog switch.
        if (this.pendingUserId is { } userId)
        {
            this.AuthenticateConnectionStringLogin(userId, this.pendingPassword ?? "", recovered ?? this.pendingInitialCatalog);
        }
        else if ((recovered ?? this.pendingInitialCatalog) is { Length: > 0 } catalog)
        {
            // An offline database refuses the login as a missing one does
            // (probed 2026-10-10 against SQL Server 2025: Msg 4060).
            // So does a single-user database another session holds, once the
            // login has waited for it (probed 2026-10-11 against SQL Server 2022).
            if (this.Simulation.Databases.TryGetValue(catalog, out var requested)
                && (requested.State is DatabaseState.Offline or DatabaseState.Restoring || !requested.WaitForSingleUserSlot(this)))
            {
                throw SimulatedSqlException.CannotOpenDatabaseRequestedByLogin(catalog);
            }
            Simulation.SwitchDatabase(this, catalog);
        }
        this.StartLoginSession(this.pendingUserId, "");
        this.RowCountLost = false;
        this.endingCommands = false;
        this.closedOverCommands = false;
        this.engineCalls.Reopen();
        this.state = ConnectionState.Open;
    }

    /// <summary>
    /// Makes a session just opened <paramref name="login"/>'s, which something
    /// else let in, in its database where the login has a user there and
    /// otherwise in <c>master</c>.
    /// </summary>
    internal void SignInAs(string login, string? password)
    {
        if (!Simulation.TryMapLoginToDatabaseUser(this.Simulation, this.CurrentDatabase, login, out var principal))
        {
            this.CurrentDatabase = this.Simulation.Databases[Simulation.MasterDatabaseName];
            if (!Simulation.TryMapLoginToDatabaseUser(this.Simulation, this.CurrentDatabase, login, out principal))
                throw SimulatedSqlException.CannotOpenDatabaseRequestedByLogin(Simulation.MasterDatabaseName);
        }
        this.Security = this.Simulation.BuildAuthenticatedSecurityContext(principal, login, password);
    }

    /// <summary>
    /// Validates a connection-string login against <see cref="Simulation.Logins"/>,
    /// resolves the requested (or default) database, maps the login to its
    /// database user there, and stamps <see cref="Security"/>. Mirrors the TDS
    /// endpoint's connect flow for the in-process front door.
    /// </summary>
    private void AuthenticateConnectionStringLogin(string userId, string password, string? initialCatalog)
    {
        if (this.Simulation.RefuseLogin(userId, password, Simulation.LocalMachineClient) is { } refusal)
            throw refusal;

        Database target;
        if (initialCatalog is { Length: > 0 })
        {
            // In transition: a lone Msg 18456, as the TDS login is refused.
            if (this.Simulation.Databases.TryGetValue(initialCatalog, out var settling) && settling.IsInTransitionFor(this))
                throw SimulatedSqlException.LoginFailed(userId);
            if (!this.Simulation.Databases.TryGetValue(initialCatalog, out var requested) || requested.State is DatabaseState.Offline or DatabaseState.Restoring || !requested.WaitForSingleUserSlot(this))
            {
                this.Simulation.LogLoginFailure(userId, 18456, 38, Simulation.ExplicitDatabaseReason(initialCatalog), Simulation.LocalMachineClient);
                throw SimulatedSqlException.CannotOpenDatabaseRequestedByLogin(initialCatalog);
            }
            target = requested;
        }
        else if (!this.Simulation.TryFindDefaultDatabase(this, userId, out target))
        {
            this.Simulation.LogLoginFailure(userId, 18456, 40, this.Simulation.DefaultDatabaseReason(userId), Simulation.LocalMachineClient);
            throw SimulatedSqlException.CannotOpenUserDefaultDatabase();
        }

        if (!Simulation.TryMapLoginToDatabaseUser(this.Simulation, target, userId, out var principal))
        {
            if (initialCatalog is { Length: > 0 })
                this.Simulation.LogLoginFailure(userId, 18456, 38, Simulation.ExplicitDatabaseReason(initialCatalog), Simulation.LocalMachineClient);
            throw SimulatedSqlException.CannotOpenDatabaseRequestedByLogin(target.Name);
        }

        this.CurrentDatabase = target;
        this.Security = this.Simulation.BuildAuthenticatedSecurityContext(principal, userId, password);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Mirrors SqlClient over SQL Server 2025 (probed 2026-09-28 through
    /// SqlClient 7): an unspecified level begins at read committed, a
    /// transaction SQL text began is nested into rather than refused, and the
    /// level stays the session's after the transaction ends.
    /// </remarks>
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
    {
        this.RecoverKilledSession();
        using var call = this.EnterEngine(ClosedConnection);
        this.RequireOpen();
        using var culture = CultureScope.Engine();
        this.RefuseBesideOpenReader();
        if (this.CurrentTransaction is { HoldsApiTransaction: true })
            throw new InvalidOperationException("SqlConnection does not support parallel transactions.");
        if (isolationLevel == IsolationLevel.Chaos)
            throw ClientEnumeration.NotSupported(isolationLevel);
        if (isolationLevel == IsolationLevel.Unspecified)
            isolationLevel = IsolationLevel.ReadCommitted;
        this.RefuseTransactionRequestWhileBulkTextWaits();
        this.RefuseApiRequest();
        if (this.OtherRequestsOutstanding())
            throw AtLineOne(SimulatedSqlException.NewTransactionWhileRequestsRunning());
        if (this.CurrentTransaction is { } open)
        {
            this.SessionIsolationLevel = isolationLevel;
            return open.Nest(isolationLevel);
        }
        var tx = this.StartTransaction(isolationLevel);
        tx.BegunByApi = true;
        this.RowCountLost = false;
        return tx;
    }

    /// <summary>
    /// Opens a transaction the way a transaction-manager begin request does:
    /// a requested level applies to the session and outlives the transaction,
    /// as it does on real, where the session reads it after the commit or
    /// rollback too (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal SimulatedDbTransaction StartTransaction(IsolationLevel isolationLevel)
    {
        if (isolationLevel != IsolationLevel.Unspecified)
            this.SessionIsolationLevel = isolationLevel;
        return this.CurrentTransaction = new SimulatedDbTransaction(this.Simulation, this, isolationLevel);
    }

    /// <summary>
    /// Opens a transaction whose beginning and end the client isn't told of:
    /// the one a request carries on in, doomed, after another request ended
    /// the one it worked in — the client was told of that ending — and an
    /// <c>INSERT … EXEC</c>'s own, which a loopback server's call feeding it
    /// runs in.
    /// </summary>
    internal SimulatedDbTransaction StartUnannouncedTransaction()
    {
        var events = this.TransactionEvents;
        this.TransactionEvents = null;
        try
        {
            var transaction = this.StartTransaction(IsolationLevel.Unspecified);
            transaction.Unannounced = true;
            return transaction;
        }
        finally
        {
            this.TransactionEvents = events;
        }
    }

    /// <inheritdoc/>
    protected override DbCommand CreateDbCommand()
    {
        return new SimulatedDbCommand(this.Simulation, this);
    }

    /// <summary>A closed connection to the same simulation with this one's connection string.</summary>
    object ICloneable.Clone() => new SimulatedDbConnection(this.Simulation) { ConnectionString = this.connectionString };

    /// <summary>Strongly-typed shadow over <see cref="DbConnection.CreateCommand"/>.</summary>
    public new SimulatedDbCommand CreateCommand() => new(this.Simulation, this);

    /// <summary>Strongly-typed shadow over <see cref="DbConnection.BeginTransaction()"/>.</summary>
    public new SimulatedDbTransaction BeginTransaction() => (SimulatedDbTransaction)base.BeginTransaction();

    /// <summary>Strongly-typed shadow over <see cref="DbConnection.BeginTransaction(IsolationLevel)"/>.</summary>
    public new SimulatedDbTransaction BeginTransaction(IsolationLevel isolationLevel) => (SimulatedDbTransaction)base.BeginTransaction(isolationLevel);
}
