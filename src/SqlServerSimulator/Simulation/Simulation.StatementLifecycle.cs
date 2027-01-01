using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// One statement's dispatch lifecycle — begin, enter, run, settle and route an
// error, leave, then send what the statement's ending owes — which
// DispatchFramedStatement drives.
partial class Simulation
{
    /// <summary>
    /// How a dispatched statement ended, which decides what
    /// <see cref="DispatchFramedStatement"/> sends after it.
    /// </summary>
    private enum StatementEnding : byte
    {
        /// <summary>The statement ran without an error.</summary>
        Completed,

        /// <summary>
        /// The error leaves this dispatch frame: an enclosing frame, a module's
        /// caller or the front door handles it.
        /// </summary>
        Propagated,

        /// <summary>
        /// A statement walked in skip mode named something missing, which real
        /// binds only once the statement runs, so the statement is dropped.
        /// </summary>
        Deferred,

        /// <summary>
        /// A binder error joined the report of the module body or batch being
        /// bound (<see cref="BatchContext.CreateTimeBindErrors"/>).
        /// </summary>
        GatheredBindError,

        /// <summary>An enclosing <c>TRY</c> frame caught the error.</summary>
        Caught,

        /// <summary>
        /// The error goes to the client among the batch's outcomes, and the
        /// batch carries on to its next statement unless the error ended it.
        /// </summary>
        Continued,
    }

    /// <summary>
    /// One dispatch of one statement, from its first token to what its ending
    /// sends, in phases: the constructor resets the statement frame and reads
    /// off the leading tokens what the statement's DONE, its statistics and its
    /// Query Store capture need; <see cref="Enter"/> takes what the statement
    /// holds while it runs and <see cref="Leave"/> gives it back;
    /// <see cref="Run"/> runs the statement, with the work real does just
    /// before and after it, and settles and routes the error it raised; then
    /// <see cref="DispatchFramedStatement"/> ends the Query Store capture and
    /// sends what the <see cref="Ending"/> owes, in the order real sends it.
    /// A cross-cutting concern joins the phase whose timing it shares.
    /// </summary>
    /// <remarks>
    /// A local of <see cref="DispatchFramedStatement"/> rather than state on
    /// <see cref="StatementContext"/>: statements nest — an <c>IF</c>'s branch,
    /// a block's body, a procedure's — and every nested statement overwrites
    /// the batch's one statement frame, while what this dispatch reads once
    /// they ran must be its own. A struct, so a statement's dispatch
    /// allocates nothing for it.
    /// </remarks>
    private struct StatementLifecycle
    {
        /// <summary>Where the statement's text starts, for re-reading it.</summary>
        public readonly ParserContext.Checkpoint StatementStart;

        /// <summary>
        /// How many errors a bind had gathered before this statement: a
        /// statement read for its whole report binds its nested ones first,
        /// whose errors follow.
        /// </summary>
        private readonly int gatheredBefore;

        /// <summary>
        /// Whether statements send a DONE of their own on this connection —
        /// only one serving a TDS session renders it — and this one runs.
        /// </summary>
        public readonly bool FramesStatement;

        /// <summary>
        /// The kind the statement names in its own DONE; null when not
        /// <see cref="FramesStatement"/> and for a compound statement, whose
        /// parts send their own.
        /// </summary>
        public readonly ushort? StartDoneKind;

        /// <summary>Whether the statement calls a procedure, which closes with a DONEPROC.</summary>
        public readonly bool IsCall;

        /// <summary>
        /// Whether the statement is a block, an <c>IF</c> or a <c>WHILE</c>,
        /// whose parts own what a failing write reports.
        /// </summary>
        private readonly bool compound;

        /// <summary>
        /// The ShowPlan type of a simple statement a batch walks under
        /// <c>SET SHOWPLAN_*</c>, recorded once it has parsed; null otherwise.
        /// </summary>
        private readonly string? showplanType;

        /// <summary>
        /// Whether the statement sends what its statements produce as each
        /// produces it (<see cref="BatchContext.StreamingFrames"/>): a block, a
        /// <c>TRY</c>, an <c>IF</c>, a <c>WHILE</c> or a procedure or
        /// dynamic-SQL call that runs, nested only in statements that stream
        /// too. One walked without running sends nothing a client could read
        /// meanwhile, so its outcomes gather as a simple statement's do.
        /// </summary>
        public readonly bool Streams;

        /// <summary>
        /// Whether the statement reports its own statistics, which a function
        /// or view body's inline into its caller's.
        /// </summary>
        public readonly bool ReportsStatistics;

        /// <summary>
        /// The DONE kind <c>STATISTICS TIME</c> times the statement as; null
        /// when the option is off or the statement doesn't report.
        /// </summary>
        public readonly ushort? TimedKind;

        /// <summary>
        /// Whether <c>STATISTICS TIME</c> times a procedure call, which reports
        /// after its body.
        /// </summary>
        public readonly bool TimedCall;

        /// <summary>When the statement's <c>STATISTICS TIME</c> clock started.</summary>
        public readonly StatementClock Clock;

        /// <summary>The module a <c>CREATE</c> or <c>ALTER</c> makes, which its time is attributed to.</summary>
        public readonly string? CreatedModule;

        /// <summary>The Query Store capture timing the statement; null when the store won't record it.</summary>
        public QueryStoreCapture? QueryStore;

        /// <summary>The reads <c>STATISTICS IO</c> reports for the statement.</summary>
        public IoStatistics? StatementIo;

        /// <summary>The reads the Query Store capture counts.</summary>
        public IoStatistics? QueryStoreIo;

        /// <summary>How the statement ended; set by <see cref="Run"/>.</summary>
        public StatementEnding Ending;

        /// <summary>The error the statement ended with; null when it completed.</summary>
        public SimulatedSqlException? Error;

        private int? savedThreadId;

        /// <summary>The batch the session ran a statement of before this one entered, put back as it leaves.</summary>
        private BatchContext? savedRunningBatch;

        /// <summary>The statement as the statement events place it, when a running session takes one of them.</summary>
        private ExtendedEvents.XeStatement? xeStatement;
        private bool announcedReader;

        /// <summary>
        /// The snapshot the statement this one is nested in reads at
        /// (<see cref="SessionToken.StatementSnapshotXid"/>), put back as this
        /// one leaves: a <c>WHILE</c> whose body's every read kept its own to
        /// the loop's end had the version store keep all the loop wrote.
        /// </summary>
        private long enclosingSnapshot;

        /// <summary>The target read of the statement this one is nested in (<see cref="SessionToken.TargetWalk"/>), put back as this one leaves.</summary>
        private TargetRead? enclosingWalk;
        private IoStatistics? enclosingIo;
        private FunctionBodyShape? shape;
        private bool opensConditional;
        private bool resumedAtStatementEnd;

        /// <summary>Whether a streaming statement's body is still running (<see cref="StartStreaming"/>).</summary>
        private bool streamOpen;

        /// <summary>
        /// The procedure scopes a streaming statement has sent the opening of
        /// and not the close, which its ending reads as it would its own.
        /// </summary>
        private int streamedOpenScopes;

        /// <summary>Whether a streaming statement sent a result set or a count of its own (see <see cref="StatisticsReport"/>).</summary>
        public bool StreamedOwnOutcome;

        /// <summary>Whether a streaming statement sent a result set.</summary>
        public bool StreamedQuery;

        /// <summary>The statement is walked without running under <c>SET NOEXEC ON</c> (<see cref="BatchContext.FramesUnderNoExec"/>).</summary>
        private readonly bool walksUnderNoExec;

        /// <summary>The statement's error closes with a DONE of its own (<see cref="StatementDoneKind.SecurityDdlFailed"/>).</summary>
        private readonly bool isSecurityDdl;

        /// <summary>A bind or compile walk deferred the statement partway through it, so its resume needs checking.</summary>
        private bool deferredMidStatement;

        /// <summary>Whether the statement stands in a branch not taken or past what ended its batch, rather than having ended it itself, as a <c>RETURN</c> does.</summary>
        private bool beganSkipped;

        /// <summary>
        /// The session's <see cref="SimulatedDbConnection.RowSecurityMarks"/> as
        /// the statement began: a count past it when an error settles means the
        /// statement, or one it ran, applied a security predicate.
        /// </summary>
        private readonly int rowSecurityMarks;

        /// <summary>
        /// What the enclosing statement let its scalar function calls inline
        /// into, and how many calls the compile had gathered, when this one
        /// began (see <see cref="InlinedScalarCalls"/>).
        /// </summary>
        private InliningStatement enclosingInlining;
        private int inlinedCallsBefore;

        /// <summary>
        /// The calls gathered as this statement compiles while it runs — one
        /// its batch's compile deferred, or one carrying <c>OPTION
        /// (RECOMPILE)</c> — whose failures go out ahead of what it sends.
        /// </summary>
        public InlinedScalarCalls? CompiledOnRun;

        /// <summary>
        /// Begins the statement at the cursor: resets the statement frame and
        /// reads off its leading tokens what the rest of the lifecycle needs.
        /// </summary>
        public StatementLifecycle(BatchContext batch, bool atBatchStart)
        {
            // An inline join hint in a statement whose own query doesn't
            // settle its hints — an IF's condition, a SET's subquery — sends
            // its Msg 8625 as the next statement begins, still on its own line.
            if (batch.Parser.JoinOrderEnforced)
            {
                batch.Parser.JoinOrderEnforced = false;
                Selection.SendJoinOrderEnforced(batch);
            }

            // Snapshot the statement-start line before parser advance — used as
            // ERROR_LINE() default when an error fires inside this statement.
            batch.CurrentStatement.StartLine = batch.Parser.Token is { } first ? batch.Parser.LineOf(first) : 1;
            batch.CurrentStatement.StartIndex = batch.Parser.Token?.StartIndex ?? 0;
            if (!batch.IsSkipping)
            {
                batch.CurrentStatement.PriorStatementLine = batch.CountedStatementLine;
                if (batch.Parser.Token is not ReservedKeyword { Keyword: Keyword.Declare } && !AtBareBeginBlock(batch.Parser))
                    batch.CountedStatementLine = batch.CurrentStatement.StartLine;
            }
            this.StatementStart = batch.Parser.SaveCheckpoint();
            if (batch.CachedPlanOrigin is CachedPlanOrigin.ClientBatch or CachedPlanOrigin.DynamicBatch or CachedPlanOrigin.ExecuteSql
                && batch.BlockDepth == 0 && !batch.IsSkipping)
            {
                NoteCachedPlanStatement(batch);
            }
            this.rowSecurityMarks = batch.Connection.RowSecurityMarks;
            this.gatheredBefore = batch.CreateTimeBindErrors?.Count ?? 0;
            // The statement before may have been a SET.
            batch.Connection.PublishDateTextSettings();
            batch.CurrentStatement.BeginDispatch();
            batch.Parser.JoinHintSites = null;
            batch.CurrentStatement.ChangesTableStructure = ChangesTableStructure(batch.Parser);
            this.FramesStatement = batch.Connection.FramesEveryStatement && (!batch.IsSkipping || batch.FramesUnderNoExec);
            this.walksUnderNoExec = this.FramesStatement && batch.FramesUnderNoExec;
            this.StartDoneKind = this.FramesStatement ? StatementDoneKindOf(batch.Parser) : null;
            this.isSecurityDdl = (this.StartDoneKind is null or StatementDoneKind.NoDone) && IsSecurityDdl(batch.Parser);
            this.IsCall = this.FramesStatement && IsProcedureCall(batch.Parser, atBatchStart);
            this.compound = batch.Parser.Token is ReservedKeyword { Keyword: Keyword.If or Keyword.While }
                || (batch.Parser.Token is ReservedKeyword { Keyword: Keyword.Begin } && StatementDoneKindOf(batch.Parser) is null);
            this.showplanType = batch.ShowplanStatements is not null && batch.NoExecActive && !this.compound ? ShowplanStatementType(batch.Parser) : null;
            // An atomic block's work commits or rolls back as one, and only a
            // natively compiled module, whose call gathers its outcomes, holds one.
            this.Streams = !batch.IsSkipping && batch.SendsAsStatementsEnd
                && batch.BindErrors is null && batch.CreateTimeBindErrors is null && !batch.CreateTimeBinding
                && (this.compound
                    ? PeekAfterLead(batch.Parser) is not UnquotedString { ContextualKeyword: ContextualKeyword.Atomic }
                    : IsProcedureCall(batch.Parser, atBatchStart));
            // SET STATISTICS TIME reports each statement that closes with a DONE,
            // and a procedure call after its body (probed 2026-09-28 against SQL
            // Server 2025); a function or view body inlines into its caller's.
            this.ReportsStatistics = Simulation.ReportsStatistics(batch);
            this.TimedKind = this.ReportsStatistics && batch.Connection.StatisticsTime ? this.StartDoneKind ?? StatementDoneKindOf(batch.Parser) : null;
            this.TimedCall = this.ReportsStatistics && batch.Connection.StatisticsTime && (this.IsCall || IsProcedureCall(batch.Parser, atBatchStart));
            this.Clock = this.TimedKind is not null || this.TimedCall ? StatementClock.Start(batch.Connection) : default;
            this.CreatedModule = this.TimedKind is not null ? CreatedModuleName(batch.Parser) : null;
            batch.CurrentStatement.DoneKind = this.StartDoneKind ?? this.TimedKind ?? StatementDoneKind.NoDone;
            batch.CurrentStatement.DoneCount = -1;
            batch.CurrentStatement.StatementVerb = batch.Parser.Token switch
            {
                ReservedKeyword { Keyword: Keyword.Insert } => "INSERT",
                ReservedKeyword { Keyword: Keyword.Update } => "UPDATE",
                ReservedKeyword { Keyword: Keyword.Delete } => "DELETE",
                ReservedKeyword { Keyword: Keyword.Merge } => "MERGE",
                _ => "SELECT",
            };
            if (!batch.IsSkipping)
            {
                var session = batch.Connection.Session;
                session.CurrentCommand = batch.Parser.Token is ReservedKeyword { Keyword: Keyword.WaitFor }
                    ? "WAITFOR"
                    : batch.CurrentStatement.StatementVerb;
                // Offsets are into the command's own text, so only a top-level
                // statement moves them; a module or dynamic-SQL body runs inside
                // the statement that called it.
                if (batch.Connection.NestingLevel == 0)
                {
                    session.StatementStartIndex = batch.Parser.Token!.StartIndex;
                    Volatile.Write(ref session.StatementTransactionId, 0);
                }
            }
            // READ_COMMITTED_SNAPSHOT readers take a fresh snapshot per statement;
            // clearing here ensures the next statement allocates a new Xid on its
            // first user-table read.
            batch.RcsiStatementSnapshotXid = null;
            // Per-statement stamp bump — establishes a fresh "row" context for
            // NEXT VALUE FOR caching at the statement boundary. Multi-row DML
            // and SELECT iterators bump again per-row, but one-shot statements
            // (SET, DECLARE init, RETURN, scalar SELECT) inherit this baseline
            // bump and don't need to advance the stamp themselves.
            batch.BumpRowStamp();
        }

        /// <summary>
        /// Takes what the statement holds while it runs, which
        /// <see cref="Leave"/> gives back.
        /// </summary>
        /// <remarks>
        /// The connection's <c>CurrentExecutingThreadId</c> is set to the
        /// current managed thread for the statement's duration so concurrent
        /// acquirers on the same thread can short-circuit to Msg 1205 (no
        /// progress is possible while this thread is the executor). Save and
        /// restore handles the nested-body case (proc / trigger / UDF dispatch
        /// enters this lifecycle recursively under the same connection).
        /// </remarks>
        public void Enter(BatchContext batch)
        {
            this.beganSkipped = batch.IsSkipping;
            var connection = batch.Connection;
            this.savedThreadId = connection.CurrentExecutingThreadId;
            connection.CurrentExecutingThreadId = Environment.CurrentManagedThreadId;
            this.savedRunningBatch = connection.RunningBatch;
            // A client's batch has no caller, whatever request of the session
            // ran last.
            if (connection.NestingLevel > 0 && this.savedRunningBatch is { } caller && !ReferenceEquals(caller, batch))
                batch.CallerBatch = caller;
            connection.RunningBatch = batch;
            if (!batch.IsSkipping && ExtendedEvents.XeStatementEvents.AnyTaken(connection.Simulation)
                && ExtendedEvents.XeStatementEvents.Place(batch, batch.CurrentStatement.StartIndex) is { } placed)
            {
                this.xeStatement = placed;
                ExtendedEvents.XeStatementEvents.Starting(connection, placed);
            }
            // The outermost statement holds row images for its whole run, a
            // nested one's included, so it alone pins the LOB chains retired
            // meanwhile.
            this.announcedReader = connection.Simulation.LobReclamation.Enter(connection.Session);
            this.enclosingSnapshot = Volatile.Read(ref connection.Session.StatementSnapshotXid);
            this.enclosingWalk = connection.LockOwner.TargetWalk;
            // SET STATISTICS IO: the statement gathers its own reads, its caller's
            // put aside until it completes.
            // Query Store times the statement and counts its reads the same way,
            // for a database whose store is recording.
            this.QueryStore = IsQueryStoreCandidate(batch.Parser.Token) ? BeginQueryStoreCapture(batch, io: null) : null;
            this.enclosingIo = connection.StatementIo;
            if (this.ReportsStatistics)
                connection.StatementIo = connection.StatisticsIo || this.QueryStore is not null ? new IoStatistics() : null;
            this.StatementIo = this.ReportsStatistics && connection.StatisticsIo ? connection.StatementIo : null;
            this.QueryStoreIo = this.QueryStore is not null ? connection.StatementIo : null;
            // Function body-shape recording (Msg 455 / 444 / 443) — active only
            // while a scalar UDF's / multi-statement TVF's body binds at CREATE.
            // An IF / WHILE brackets its contained statements so none of them can
            // satisfy the last-statement rule; the nested dispatch has completed by
            // Leave, which a streaming statement reaches once its body has ended.
            this.shape = batch.FunctionBodyShape;
            this.opensConditional = this.shape is not null && NoteFunctionBodyStatement(batch, this.shape);
            var inlining = batch.Parser.Token switch
            {
                ReservedKeyword { Keyword: Keyword.With or Keyword.Create or Keyword.Alter } => InliningStatement.Barred,
                ReservedKeyword { Keyword: Keyword.Select or Keyword.Insert or Keyword.Update or Keyword.Delete or Keyword.Merge } or Operator { Character: '(' } => InliningStatement.Query,
                _ => InliningStatement.NonQuery,
            };
            batch.CurrentStatement.ReadsOrWritesRows = inlining == InliningStatement.Query || batch.Parser.Token is ReservedKeyword { Keyword: Keyword.With };
            if (inlining == InliningStatement.Query && !batch.IsSkipping && batch.InlinedCalls is null && batch.StatementsCompiledOnRun is { } compiledOnRun
                && this.StatementStart.Token is { } first && compiledOnRun.CompilesNow(first.StartIndex))
            {
                batch.InlinedCalls = this.CompiledOnRun = new InlinedScalarCalls(errors: null, body: false);
            }
            if (batch.InlinedCalls is { Body: false } inlined)
            {
                this.enclosingInlining = inlined.Statement;
                this.inlinedCallsBefore = inlined.Calls.Count;
                inlined.Statement = inlining;
            }
            if (this.opensConditional)
                this.shape!.ConditionalDepth++;
        }

        /// <summary>
        /// Gives back what <see cref="Enter"/> took, and the statement-scoped
        /// Sch-S / Sch-M locks, on success, error or a caught exception alike.
        /// </summary>
        private readonly void Leave(BatchContext batch)
        {
            var connection = batch.Connection;
            batch.CurrentStatement.EndAssigning();
            if (this.StatementStart.Token is { } read)
                batch.SettleNonAnsiStatement(read.StartIndex, this.Error is null);
            // A statement read whole records where it ends; one an error
            // stopped inside leaves its end to the batch's run.
            var placed = this.xeStatement;
            if (batch.StatementEnds is { } ends && this.StatementStart.Token is { } statementToken)
            {
                if (this.Error is null || this.resumedAtStatementEnd || (this.Ending == StatementEnding.Deferred && batch.CurrentStatement.DeferredReadToEnd))
                {
                    var (tight, loose) = StatementEndsOf(batch.Parser, statementToken.StartIndex);
                    if (ends.Record(statementToken.StartIndex, tight, loose))
                    {
                        var text = batch.Parser.Command.SentText;
                        if (tight >= statementToken.StartIndex && tight < text.Length
                            && text.AsSpan(statementToken.StartIndex, tight - statementToken.StartIndex + 1) is var statement
                            && SecretStatements.MayCarry(statement) && SecretStatements.Label(statement) is { } label)
                        {
                            ends.RecordSecret(statementToken.StartIndex, SecretStatements.MaskEnd(text, tight, label), label);
                        }
                        if (placed is { EndRecorded: false })
                            placed = ExtendedEvents.XeStatementEvents.Place(batch, statementToken.StartIndex) ?? placed;
                    }
                }
                else
                {
                    ends.Incomplete = true;
                }
            }
            if (this.showplanType is { } planned && this.Error is null && connection.Showplan != ShowplanMode.None && this.StatementStart.Token is { } planStart)
                NoteShowplanStatement(batch, planStart, planned);
            batch.ReleaseStatementSchemaLocks();
            connection.CurrentExecutingThreadId = this.savedThreadId;
            connection.RunningBatch = this.savedRunningBatch;
            ExtendedEvents.XeObjectEvents.Close(batch, this.Error is null);
            if (placed is not null && (this.Error is not { } failed || CompletesDespite(batch, failed)))
                ExtendedEvents.XeStatementEvents.Completed(connection, placed, (long)System.Diagnostics.Stopwatch.GetElapsedTime(this.xeStatement!.StartedTimestamp).TotalMicroseconds);
            if (this.announcedReader)
                LobReclamation.Leave(connection.Session);
            LeaveSnapshot(connection.Session, this.announcedReader ? long.MaxValue : this.enclosingSnapshot);
            connection.LockOwner.TargetWalk = this.enclosingWalk;
            if (this.ReportsStatistics)
                connection.StatementIo = this.enclosingIo;
            if (this.opensConditional)
                this.shape!.ConditionalDepth--;
            if (batch.InlinedCalls is { Body: false } inlined)
            {
                // A query real binds only once it runs, or one told not to,
                // inlines nothing as the batch compiles.
                if (inlined.Statement != InliningStatement.NonQuery)
                {
                    var deferred = this.Ending == StatementEnding.Deferred || batch.CurrentStatement.BindsDeferredSource;
                    if (deferred || batch.CurrentStatement.DisablesScalarUdfInlining)
                        inlined.DropFrom(this.inlinedCallsBefore);
                    // A statement the compile deferred compiles once it runs, as
                    // does one reading a table variable from compatibility
                    // level 150 on (deferred compilation, probed 2026-09-30
                    // against SQL Server 2025: its calls fail twice), and one
                    // carrying OPTION (RECOMPILE) every time it runs.
                    if (inlined.CompilesBatch && this.StatementStart.Token is { } first)
                    {
                        if (deferred)
                        {
                            inlined.CompileOnRun(first.StartIndex, everyRun: false);
                        }
                        else if (inlined.KeepsAnyFrom(this.inlinedCallsBefore))
                        {
                            if (batch.CurrentStatement.Recompiles)
                                inlined.CompileOnRun(first.StartIndex, everyRun: true);
                            else if (batch.CurrentStatement.ReadsTableVariable && batch.CurrentDatabase.CompatibilityLevel >= CompatibilityLevel.Sql150)
                                inlined.CompileOnRun(first.StartIndex, everyRun: false);
                        }
                    }
                }
                inlined.Statement = this.enclosingInlining;
                if (ReferenceEquals(inlined, this.CompiledOnRun))
                    batch.InlinedCalls = null;
            }
        }

        /// <summary>
        /// Runs the statement into <paramref name="outcomes"/>, then
        /// <see cref="Leave"/>s. An error it raises is settled and routed
        /// (<see cref="Ending"/>); anything else propagates.
        /// </summary>
        /// <remarks>
        /// A simple statement's outcomes are materialized, not yielded, because
        /// an iterator can't catch around a <c>yield</c>. Materialization is
        /// cheap — such a statement produces few outcomes, and a SELECT
        /// produces its rows whole before yielding its result set or, past its
        /// first window, leaves the rest for <see cref="SettleStream"/>'s caller
        /// to produce as the client reads, entered until its last — and it fills
        /// <paramref name="outcomes"/> as the statement produces them, so what
        /// a failing statement sent before its error still reaches the client
        /// first, as real streams it. A statement that runs others — a block,
        /// a <c>TRY</c>, an <c>IF</c>, a <c>WHILE</c>, a call — streams them
        /// instead (<see cref="Streams"/>, <see cref="StreamNext"/>), which is
        /// what lets the request pause between them.
        /// </remarks>
        public void Run(Simulation simulation, BatchContext batch, List<SimulatedStatementOutcome> outcomes, bool afterUnterminatedStatement, bool atBatchStart)
        {
            var connection = batch.Connection;
            var ran = false;
            try
            {
                try
                {
                    if (!batch.IsSkipping && batch.Connection.CurrentTransaction is not null && DatabaseDdlInTransaction(batch.Parser) is { } refusal)
                    {
                        // Parsed without running, so the refusal leaves the cursor
                        // past the statement for the recovery scan.
                        batch.SkipModeFlag = true;
                        try
                        {
                            foreach (var _ in simulation.DispatchOneStatementCore(batch, afterUnterminatedStatement, atBatchStart))
                            {
                            }
                        }
                        finally
                        {
                            batch.SkipModeFlag = false;
                        }
                        throw refusal;
                    }
                    if (connection.ImplicitTransactions && connection.CurrentTransaction is null && OpensImplicitTransactionAsDdl(batch.Parser))
                        batch.BeginImplicitTransaction();
                    foreach (var outcome in simulation.DispatchOneStatementCore(batch, afterUnterminatedStatement, atBatchStart))
                    {
                        if (outcome is SimulatedSqlResultSet && ResultsDisallowed(connection))
                            throw SimulatedSqlException.TriggerReturnedResultSet();
                        outcomes.Add(outcome);
                    }
                    if (batch.CurrentStatement.PendingCompileRefusal is { } heldRefusal && !batch.CurrentStatement.BindsDeferredSource)
                        throw heldRefusal;
                    // Database-scope DDL triggers fire after the statement's own
                    // work completed but inside its error handling, so a body-side
                    // error surfaces as the statement's (and reaches an enclosing
                    // TRY / CATCH, and trips the Msg 3616 swallowed-error rule).
                    simulation.FireDdlTriggers(batch);
                }
                catch (SimulatedSqlException thrown) when (!thrown.EndsCompileSilently)
                {
                    // A refusal the walk held back for the statement's sources
                    // was raised ahead of whatever the statement met after it,
                    // which wins unless it defers the statement.
                    if (batch.CurrentStatement.PendingCompileRefusal is { } pending && batch.IsSkipping && !DefersWithItsStatement(batch, thrown))
                        thrown = pending;
                    this.RouteError(batch, this.SettleError(simulation, batch, thrown, afterUnterminatedStatement, atBatchStart));
                }
                ran = true;
            }
            finally
            {
                // A SELECT whose rows go out as its client reads them holds
                // what it entered with until its last row has (SettleStream);
                // one an error ended after it began gives its rows up.
                var streaming = batch.CurrentStatement.StreamingResult;
                if (streaming is not null && (!ran || this.Error is not null))
                {
                    streaming.Abandon();
                    batch.CurrentStatement.StreamingResult = streaming = null;
                }
                if (streaming is null)
                    this.Leave(batch);
            }
        }

        /// <summary>
        /// Whether a result set a statement produces is refused, Msg 524: while
        /// a trigger runs under <c>disallow results from triggers</c>, in its
        /// body or a procedure or dynamic batch it reaches — DML, DDL and
        /// logon triggers alike, an <c>INSTEAD OF</c> one too — unless an
        /// <c>INSERT … EXEC</c> takes the rows, which never reach the client.
        /// An untaken branch's <c>SELECT</c>, an assignment, <c>SELECT …
        /// INTO</c>, a <c>FETCH … INTO</c> and a <c>DBCC</c> that only prints
        /// produce none, and an empty result set counts (probed 2026-10-17
        /// against SQL Server 2025).
        /// </summary>
        private static bool ResultsDisallowed(SimulatedDbConnection connection) =>
            connection.TriggerNestLevel > 0
            && connection.InsertExecTarget is null
            && connection.Simulation.DisallowsResultsFromTriggers;

        /// <summary>
        /// Ends a statement whose rows went out as its client read them (see
        /// <see cref="ResultStream"/>), once its last row has: its
        /// <c>@@ROWCOUNT</c>, then the error a row raised, settled and routed
        /// as <see cref="Run"/> settles one, then <see cref="Leave"/>.
        /// </summary>
        public void SettleStream(Simulation simulation, BatchContext batch, ResultStream stream, bool afterUnterminatedStatement, bool atBatchStart)
        {
            try
            {
                // A DML statement's write ends with its rows, before an error
                // a row raised — a cancel — is settled.
                stream.EndWrite(commit: stream.Error is null);
                batch.Connection.LastStatementRowCount = stream.Error is null ? stream.StatementRowCount(batch) : 0;
                if (stream.Error is { } error)
                    this.RouteError(batch, this.SettleError(simulation, batch, error, afterUnterminatedStatement, atBatchStart));
            }
            finally
            {
                this.Leave(batch);
            }
        }

        /// <summary>
        /// Ends a statement whose rows were going out as its client read them
        /// when the client went away: gives back what it held.
        /// </summary>
        public readonly void LeaveAbandonedStream(BatchContext batch) => this.Leave(batch);

        /// <summary>
        /// Starts a <see cref="Streams"/> statement's body, whose outcomes
        /// <see cref="StreamNext"/> then reads one at a time for the caller to
        /// send as they come.
        /// </summary>
        /// <remarks>
        /// The body reaches only what <see cref="Run"/> does around a compound
        /// statement or a call: no database DDL refusal or implicit
        /// transaction opens at either.
        /// </remarks>
        public IEnumerator<SimulatedStatementOutcome> StartStreaming(Simulation simulation, BatchContext batch, bool afterUnterminatedStatement, bool atBatchStart)
        {
            this.streamOpen = true;
            batch.StreamingFrames++;
            return simulation.DispatchOneStatementCore(batch, afterUnterminatedStatement, atBatchStart).GetEnumerator();
        }

        /// <summary>
        /// Moves a streaming statement's <paramref name="body"/> to its next
        /// outcome. Once the body has ended — completed, or raised an error,
        /// which is settled and routed as <see cref="Run"/> settles one — the
        /// statement <see cref="Leave"/>s and this answers false.
        /// </summary>
        /// <remarks>
        /// The error is caught around the move rather than around the
        /// <c>yield</c> that sends each outcome, which an iterator can't hold
        /// in a <c>try</c> with a <c>catch</c>: what the body sent before its
        /// error has reached the client already, ahead of it, as real streams
        /// it.
        /// </remarks>
        public bool StreamNext(Simulation simulation, BatchContext batch, IEnumerator<SimulatedStatementOutcome> body, bool afterUnterminatedStatement, bool atBatchStart)
        {
            var more = false;
            try
            {
                try
                {
                    more = body.MoveNext();
                    if (!more)
                    {
                        if (batch.CurrentStatement.PendingCompileRefusal is { } heldRefusal && !batch.CurrentStatement.BindsDeferredSource)
                            throw heldRefusal;
                        simulation.FireDdlTriggers(batch);
                    }
                }
                catch (SimulatedSqlException thrown) when (!thrown.EndsCompileSilently)
                {
                    more = false;
                    if (batch.CurrentStatement.PendingCompileRefusal is { } pending && batch.IsSkipping && !DefersWithItsStatement(batch, thrown))
                        thrown = pending;
                    this.RouteError(batch, this.SettleError(simulation, batch, thrown, afterUnterminatedStatement, atBatchStart));
                }
            }
            finally
            {
                if (!more)
                    this.EndStream(batch);
            }
            return more;
        }

        /// <summary>
        /// Notes an outcome a streaming statement's body sends, as the
        /// statement's ending would read it among its own, and stamps it as
        /// <see cref="Complete"/> stamps one the statement produced.
        /// </summary>
        public void NoteStreamed(BatchContext batch, SimulatedStatementOutcome outcome)
        {
            switch (outcome)
            {
                case SimulatedProcScopeBoundary boundary:
                    this.streamedOpenScopes += boundary.IsEnter ? 1 : -1;
                    break;
                case SimulatedQueryResult query:
                    this.StreamedOwnOutcome = this.StreamedQuery = true;
                    if (query.OriginLine == 0)
                    {
                        query.OriginLine = batch.CurrentStatement.StartLine + batch.LineOffset;
                        query.OriginProcedure = batch.ErrorProcedureName;
                    }
                    break;
                case SimulatedNonQuery:
                    this.StreamedOwnOutcome = true;
                    break;
            }
            outcome.CountSuppressed ??= batch.Connection.NoCount;
        }

        /// <summary>
        /// Ends a streaming statement's body, <see cref="Leave"/>ing once:
        /// as <see cref="StreamNext"/> reaches its end, or when the client
        /// abandons the batch while it runs.
        /// </summary>
        public void EndStream(BatchContext batch)
        {
            if (!this.streamOpen)
                return;
            this.streamOpen = false;
            batch.StreamingFrames--;
            this.Leave(batch);
        }

        /// <summary>
        /// How many procedure or dynamic-SQL scopes the statement opened and
        /// didn't close, among <paramref name="outcomes"/> and what it streamed.
        /// </summary>
        private readonly int OpenScopes(List<SimulatedStatementOutcome> outcomes) =>
            OpenProcScopes(outcomes) + this.streamedOpenScopes;

        /// <summary>
        /// Completes an error the statement raised before anything judges where
        /// it goes: the statement's whole binder report, the line and procedure
        /// the error is attributed to, and the rollbacks real performs before
        /// the error reaches anyone.
        /// </summary>
        private SimulatedSqlException SettleError(Simulation simulation, BatchContext batch, SimulatedSqlException thrown, bool afterUnterminatedStatement, bool atBatchStart)
        {
            var connection = batch.Connection;
            VersionStore.KeepDefinitions(batch);

            // After a failed statement, the next OPEN / FETCH to miss its
            // cursor reports its own line (probed 2026-09-29 against SQL
            // Server 2025).
            batch.CountedStatementLine = -1;

            // A binder error is the first of however many the statement
            // carries; real reports them all, so the statement is read
            // again for the whole report before anything below judges it.
            var ex = thrown;
            // The report reads the statement again, gathering its calls afresh.
            if (batch.InlinedCalls is { Body: false } inlined && !thrown.BindReportSettled && BindErrorReport.StartsReport(thrown))
                inlined.TruncateTo(this.inlinedCallsBefore);
            if (!thrown.BindReportSettled)
                (ex, this.resumedAtStatementEnd) = simulation.ReportEveryBindError(batch, thrown, this.StatementStart, afterUnterminatedStatement, atBatchStart);

            // A statement that applied a security predicate quotes no value,
            // type or name in a conversion or truncation error, whichever row
            // raised it (probed 2026-10-04 against SQL Server 2025).
            if (connection.RowSecurityMarks != this.rowSecurityMarks && ex.RedactedForRowSecurity() is { } redacted)
                ex = redacted;

            // Stamp the batch-relative line / server / procedure the static
            // factories couldn't know at throw time — the ambient-capture
            // point. Syntax errors (severity 15) report the parser's
            // current-token line; runtime / bind errors report the failing
            // statement's start line. The innermost dispatch frame wins:
            // ResolveDiagnostics no-ops on an already-resolved error as it
            // propagates outward (matching SQL Server's innermost-frame
            // attribution for nested calls).
            // Scalar-UDF / TVF / view bodies inline for attribution: they
            // leave the error unresolved so the enclosing invoking
            // statement's frame stamps it (probe-confirmed — real reports
            // the outer statement's line, no procedure). All other frames
            // (top-level, procedure, trigger, dynamic-SQL) resolve here.
            // A function body's failing write ends the calling statement,
            // which real follows with the Msg 3621 a write earns (probed
            // 2026-09-28 against SQL Server 2025).
            if (batch.SuppressDiagnosticsResolution && batch.CurrentStatement.WritesRows && !batch.IsSkipping)
                ex.EndedFunctionWrite = true;
            if (batch.CalledFunctionBody && batch.UdfFrame is not null && !batch.IsSkipping)
                ex.RaisedRunningFunctionBody = true;
            if ((batch.CurrentStatement.WritesText || (ex.Number == 127 && batch.CurrentStatement.WritesRows && connection.FiringTriggers.Count == 0 && !ex.EndedTriggerBody)) && !batch.IsSkipping)
                ex.EndedTextWrite = true;
            if (!batch.SuppressDiagnosticsResolution)
            {
                // A syntax error at the end of the text names the last token,
                // and reports its line (probed 2026-10-15 against SQL Server
                // 2025: `select 1` then `+` on line 4 is Msg 102 at line 4).
                // An INSERT … SELECT's count against its column list is of the
                // statement, though of that class.
                var diagnosticLine = ex.Class == 15 && !ex.RaisedByRaiserror && ex.Number is not (120 or 121)
                    ? (batch.Parser.Token ?? batch.Parser.LastToken)?.LineNumber ?? batch.CurrentStatement.StartLine
                    : batch.CurrentStatement.StartLine;
                ex.ResolveDiagnostics(diagnosticLine, batch.LineOffset, batch.ErrorProcedureName);
                if (!ex.RaisingScopeRecorded)
                {
                    ex.RaisingScopeRecorded = true;
                    ex.RaisedByClientSelect = batch.CurrentStatement.SendsRows && !batch.CurrentStatement.WritesRows && !ex.EndedFunctionWrite;
                    // A call of a procedure that doesn't exist (Msg 2812) is
                    // a called procedure's error as far as the status goes,
                    // and counts for nothing (probed 2026-10-02 against SQL
                    // Server 2025).
                    if (!batch.IsSkipping && batch.ProcFrame is { } procFrame && ex.Class > procFrame.MaxErrorSeverity && ex.Number != 2812)
                        procFrame.MaxErrorSeverity = ex.Class;
                }
            }
            // A cancellation is decided by the innermost statement it
            // interrupted outside any function body: whether that statement
            // ended a write decides the Msg 3621 ahead of the attention's
            // acknowledgment.
            if (ex.IsAttention && !ex.AttentionSettled && !batch.SuppressDiagnosticsResolution)
            {
                ex.AttentionSettled = true;
                connection.AttentionEndedWrite = batch.CurrentStatement.WritesRows && !batch.IsSkipping
                    && batch.TriggerFrame is null && !connection.XactAbort;
            }
            // A deadlock victim, by its number: RAISERROR may raise any error
            // at its severity, 13. Uncaught it ends the transaction before the
            // error reaches anyone; a TRY that will catch it finds it open and
            // doomed, its writes and its locks kept until a ROLLBACK, for
            // which the survivor waits on (probed 2026-10-03 and 2026-12-29
            // against SQL Server 2025).
            if (ex.Number == 1205 && connection.CurrentTransaction is { } victim)
            {
                if (connection.OpenTryFrames == 0)
                    victim.EndRollback();
                else
                    victim.Doomed = true;
            }
            // The transaction-aborting error class does the same, for the
            // same reason and at the same point: real rolls the whole
            // stack back (@@TRANCOUNT 2 reads 0 afterwards, not 1) before
            // the error reaches anyone. Unlike the deadlock victim it also
            // refuses to be caught, so the TRY-frame arm below skips it.
            if (ex.AbortsTransaction)
                connection.CurrentTransaction?.EndRollback();
            // A plan real drops for the error as its statement binds again,
            // past a schema change, leaves the batch to compile whole the next
            // time and be refused (probed 2026-12-29 against SQL Server 2025).
            if (ex.Number is 213 or 273 or 8101 && !batch.IsSkipping && batch is { PlanCacheKey: { } failed, StatementPlanModule: null })
                connection.Simulation.compiledBatches.RemoveWhere(failed, static (failed, key) => key.Equals(failed));
            // Real opens an implicit transaction only once its statement
            // compiled, so a compile error met here takes back the one the
            // statement opened.
            if (batch.CurrentStatement.BeganImplicitTransaction && (IsDeferredCompileError(ex) || ex.Number == 201) && connection.CurrentTransaction is { TranCount: 1 } implicitTransaction)
                implicitTransaction.EndRollback();
            // SET XACT_ABORT ON generalizes that class conditionally: while
            // the option is on, a run-time error that would ordinarily end
            // only its own statement ends the batch and rolls the whole
            // stack back instead. It is NOT the same shape as the
            // unconditional class above — a TRY frame anywhere on the
            // session still catches it, and what the transaction gets is
            // the doomed state rather than a rollback. Applied at the
            // innermost frame and marked, so an outer frame re-raising the
            // same exception doesn't ask twice.
            //
            // A statement only being compiled touches no transaction: its
            // error may be one that waits for the run — an INSERT into the
            // #temp table the body creates — and is judged as the batch's, or
            // the call's, when it isn't.
            if (!batch.IsSkipping)
                ApplyXactAbortPromotion(connection, ex, batch.CurrentStatement.ChangesTableStructure && !(ex.Number == 2727 && batch.CurrentStatement.StatementVerb == "UPDATE" && connection.OpenTryFrames == 0), IsDeferredCompileError(ex) && !ex.EndedCalledBatch ? batch.TryFrameDepth : 0);
            return ex;
        }

        /// <summary>
        /// Decides where a settled error goes (<see cref="Ending"/>), with what
        /// that decision does at once: a batch it ends, a report it joins,
        /// the <c>@@ROWCOUNT</c> a failed statement leaves.
        /// </summary>
        private void RouteError(BatchContext batch, SimulatedSqlException ex)
        {
            var connection = batch.Connection;
            this.Error = ex;
            LetChangedTableNameGo(batch);
            if (batch.FmtOnlyAtStart is { } before && before != connection.FmtOnly && !batch.IsSkipping && IsDeferredCompileError(ex) && !ex.EndedCalledBatch)
                connection.FmtOnly = before;
            // An INSERT that fails takes back the identity value the write
            // nested in it drew (probed 2026-12-27 against SQL Server 2025).
            if (batch.CurrentStatement.NestedWriteRun is { } nested)
                nested.Before.Restore(connection);
            batch.CurrentStatement.OwesIgnoredDuplicateNotice = false;
            // Deferred name resolution: real SQL Server binds object /
            // column names lazily, so an un-taken IF / WHILE branch (or a
            // block skipped after BREAK / CONTINUE / RETURN) that names a
            // nonexistent table or column compiles fine and is discarded.
            // The simulator resolves names inline with parsing, so in skip
            // mode such a failure just means the discarded statement
            // referenced something absent — drop the statement instead of
            // surfacing the error. Checked ahead of the TRY-frame path: a
            // skipped BEGIN TRY body must not activate its CATCH. Only
            // name resolution defers, along with any binder error in a
            // statement that parsed over a missing FROM source — syntax /
            // structural errors carry other numbers and still propagate.
            // Once the batch's compile has read it, none of a skipped statement's
            // binding matters: only DDL ahead of it can have made it fail,
            // `ALTER TABLE t ADD c int; IF 1 = 0 INSERT t VALUES (1)` (probed
            // 2026-12-29 against SQL Server 2025) — but for a full-text
            // condition's syntax, Msg 7630, which is read only as it runs.
            if (batch.IsSkipping
                && (DefersWithItsStatement(batch, ex)
                    || (!batch.CreateTimeBinding && (IsDeferredCompileError(ex) || (this.beganSkipped && this.StatementStart.Token?.StartIndex < batch.CompiledUpTo && ex.Class is >= 11 and <= 16 && ex.Number != 7630)))))
            {
                this.Ending = StatementEnding.Deferred;
                // Real parses the whole batch and binds every statement it
                // doesn't defer, so the walk goes on past a write to a missing
                // target, which the compile pass reads to its end. Any other
                // deferral is raised mid-statement, where EndSkipped's
                // recovery scan may only guess at the statement's end; the
                // walk goes on from a resume it can trust — the statement's
                // separator or the end of the text — and stops on a guess,
                // since walking on from inside the statement would report
                // errors against fragments.
                this.deferredMidStatement = batch.CreateTimeBinding && !batch.CurrentStatement.DeferredReadToEnd;
            }
            else if (batch.CreateTimeBindErrors is { } bindErrors && IsBinderError(ex))
            {
                // A module body reports every binder error it contains, so
                // this one is gathered and the bind resumes at the next
                // statement boundary. Checked ahead of the TRY-frame path
                // because a body's own TRY / CATCH doesn't shield a binder
                // error — binding precedes any of it running
                // (probe-confirmed). Severity 15 is real's parse phase,
                // which preempts the whole report rather than joining it,
                // so those keep propagating from the arm below.
                // A module body binding at CREATE leaves its CREATE TABLE
                // statements to the compile when the module runs, but for an
                // invalid collation or a temporary table the body creates
                // twice (probed 2026-10-20).
                // An INSERT's count, a write's SET options and its view's being
                // of several tables are told only where nothing ahead of them
                // failed (probed 2026-12-29).
                if (!batch.BindReportClosed && !(ex.Number is 109 or 110 or 1934 or 4405 && bindErrors.Count > 0) && !(batch.CurrentStatement.CreatesTable && !batch.CompilingForRun && ex.Number is not (448 or 2714))
                    && (batch.CompilingForRun ? ex : WithoutViewRefusals(ex)) is { } reported)
                {
                    bindErrors.Insert(Math.Min(this.gatheredBefore, bindErrors.Count), reported);
                    batch.BindReportClosed = ex.Number is 213 or 6314 || ex.Errors.Any(static entry => entry.Number == 1750);
                }
                this.Ending = StatementEnding.GatheredBindError;

                // An illegal explicit conversion ends the report where it
                // is: real gathers name-resolution errors across the whole
                // body but stops at a Msg 529, so a body whose first
                // statement carries one reports it alone even when a later
                // statement names a missing column (probed 2026-08-05). A
                // MERGE's Msg 5324 ends it after the rest of its statement's
                // report (probed 2026-10-19), and so does an inline function's
                // Msg 1090 for a table-valued DEFAULT (probed 2026-10-04).
                // A FOR SYSTEM_TIME over a view reading no versioned table
                // (Msg 13544) ends it the same way (probed 2026-10-04), as
                // does a linked server's provider refusing an object's
                // metadata — Msg 7314, 7325, 7357, 9514 (probed 2026-10-05).
                // An XQuery argument's compile error ends it too (probed
                // 2026-10-20), as does a refusal of a format file's contents
                // (probed 2026-10-25), and an OUTPUT to the client of a
                // triggered target (probed 2026-12-30).
                if (ex.Number is 334 or 529 or 1090 or 7314 or 7325 or 7357 or 8622 or 9514 or 13544 || ex.BindsWithBatch || ex.EndsBindReport || ex.XQueryOffset is not null || ex.Errors.Any(static entry => entry.Number == 5324))
                    batch.BatchAborted = true;
            }
            else if (CaughtByTryFrame(batch, ex))
            {
                // Only a batch that runs raises into a TRY frame: an error
                // met while the batch compiles — a syntax error in the TRY
                // body — refuses the whole batch on real rather than
                // reaching the CATCH (probed 2026-09-25 against SQL Server
                // 2025). At run time this arm also absorbs the tail of a
                // statement that failed mid-parse, which the rest of the
                // TRY body skips.
                this.Ending = StatementEnding.Caught;
                // A failed statement leaves @@ROWCOUNT at 0, whatever ran
                // before it (probed 2026-09-27 against SQL Server 2025).
                connection.LastStatementRowCount = 0;
                // Under XACT_ABORT a caught error dooms the transaction, a
                // called batch's syntax error included, and a caught Msg 266
                // — a procedure's or dynamic batch's transaction count left
                // changed — does whatever the option says, where uncaught
                // both leave it committable (probed 2026-10-02 against SQL
                // Server 2025).
                if ((ex.Number == 266 || (ex.RaisedUnderXactAbort ?? connection.XactAbort)) && connection.CurrentTransaction is { } changed)
                    changed.Doomed = true;
            }
            else if (batch.ContinueOnError && batch.ProcFrame is null && batch.TriggerFrame is null && EndsBatch(ex))
            {
                // Batch-aborting error: a bind-class name-resolution
                // failure (missing object / column / ambiguous / could-not-
                // be-bound), an uncaught THROW (ex.TerminatesBatch), or an
                // error XACT_ABORT ON promoted with no TRY frame to catch
                // it (the transaction has already been rolled back). Real
                // SQL Server ends the batch rather than continuing to the
                // next statement — probe-confirmed that a mid-batch THROW
                // leaves the following statement unrun (contrast a
                // severity-16 RAISERROR, which continues). Emit the one
                // error, then set the flag the dispatch loop breaks on — no
                // cursor recovery scan, so the OPTION (USE HINT(...)) tail's
                // `USE` token is never mis-dispatched as a `USE <database>`
                // statement.
                this.Ending = StatementEnding.Continued;
                batch.BatchAborted = true;
                connection.Session.RequestEndedByError = true;
                // One a compile raised leaves @@ROWCOUNT to the statement
                // before it (probed 2026-12-27 against SQL Server 2025).
                if (!IsDeferredCompileError(ex))
                    connection.LastStatementRowCount = 0;
                DropCursorsCutShort(connection, ex, batch.CursorsAtEntry);
            }
            else if (batch.ContinueOnError && !EndsBatch(ex) && IsStatementTerminating(ex) && !(ex.EndedCalledBatch && ReferenceEquals(ex.EndedCalledBatchIn, batch)) && !ex.EndsInsertExec)
            {
                // A continuing procedure, trigger or dynamic-SQL body takes this arm
                // too, and its error travels up among the body's outcomes;
                // one that ends the batch propagates below instead, so it
                // unwinds every caller it reaches.
                this.Ending = StatementEnding.Continued;
                // A called batch a compile or name-resolution error ended
                // leaves @@ROWCOUNT where its last statement put it (probed
                // 2026-10-02 against SQL Server 2025), as does one that
                // leaves the transaction count changed.
                if (!ex.EndedCalledBatch && ex.Number != 266 && !ex.RefusedAheadOfCompile)
                    connection.LastStatementRowCount = 0;
            }
            else
            {
                // A procedure's, dynamic SQL's, trigger's or called
                // function's batch is as far as a batch-aborting
                // name-resolution error — or any error real raises compiling
                // a statement — reaches, so a TRY around the call or the
                // firing statement catches it (probed 2026-10-01 against SQL
                // Server 2025 for a trigger, 2026-10-19 for an added
                // constraint's Msg 1781 through EXEC).
                if ((batch.ProcFrame is not null || batch.TriggerFrame is not null || batch.CalledFunctionBody) && IsDeferredCompileError(ex) && !ex.EndedCalledBatch)
                {
                    ex.EndedCalledBatch = true;
                    ex.EndedCalledBatchIn = batch;
                }
                this.Ending = StatementEnding.Propagated;
            }

            // Every error real raises fires error_reported, intercepted when a
            // TRY frame anywhere on the session will catch it (probed
            // 2026-10-16 against SQL Server 2025); a deferred name never
            // raised one.
            if (this.Ending != StatementEnding.Deferred && !ex.ExtendedEventReported)
            {
                ex.ExtendedEventReported = true;
                var intercepted = this.Ending == StatementEnding.Caught || (connection.OpenTryFrames > 0 && !ex.AbortsTransaction && !ex.IsAttention);
                foreach (var error in ex.Errors)
                    ExtendedEvents.XeEvents.ErrorReported(connection, error, intercepted);
            }
        }

        /// <summary>
        /// What goes out ahead of a <see cref="StatementEnding.Propagated"/>
        /// error, which the caller then throws.
        /// </summary>
        public readonly IEnumerable<SimulatedStatementOutcome> EndPropagated(BatchContext batch, List<SimulatedStatementOutcome> outcomes)
        {
            var connection = batch.Connection;
            var propagated = this.Error!;
            // A module or dynamic batch's failing statement closes with its
            // DONE at its own level when a TRY frame further out is what
            // catches the error — a write with its count — as a caught error's
            // statement does (probed 2026-09-28 against SQL Server 2025).
            var caughtFurtherOut = !batch.IsSkipping && !batch.CreateTimeBinding && connection.OpenTryFrames > 0
                && !propagated.AbortsTransaction && !propagated.IsAttention;
            var count = caughtFurtherOut && !this.compound ? CaughtWriteCount(batch) : null;
            if (this.StartDoneKind is not null)
                _ = FrameStatement(batch, outcomes, standInForNone: this.FramesStatement && caughtFurtherOut && count is null && !this.IsCall);
            foreach (var outcome in ProducedOutcomes(batch, outcomes))
                yield return outcome;
            if (count is not null)
            {
                count.DoneKind = batch.CurrentStatement.DoneKind;
                yield return count;
            }
            else if (OutputCutShort(batch, propagated) is { } columns)
            {
                yield return columns;
            }
        }

        /// <summary>
        /// Moves <paramref name="parser"/>, left wherever the statement's error
        /// interrupted it, to the next statement boundary — skipping the
        /// boundary-like words that are the statement's own, which begins at
        /// <paramref name="statementStart"/>: those a
        /// parenthesized expression or a <c>CASE</c> holds (its <c>ELSE</c> and
        /// <c>END</c>, a subquery's <c>SELECT</c>), an <c>UPDATE</c>'s
        /// <c>SET</c>, an <c>INSERT</c>'s source, the statement a common table
        /// expression introduces, a set operator's next <c>SELECT</c>, a
        /// cursor's query, and everything up to a <c>MERGE</c>'s closing
        /// semicolon. The words before the interrupted token are read from the
        /// statement's start for that: a lock wait timing out at an
        /// <c>UPDATE</c>'s target left the cursor before its <c>SET</c> list,
        /// where the scan once stopped, and the rest of the batch parsed from
        /// there.
        /// </summary>
        internal static void SkipToNextStatement(ParserContext parser, ParserContext.Checkpoint statementStart)
        {
            if (parser.Token is not { } interrupted)
                return;
            var resumeAt = interrupted.StartIndex;
            var parens = 0;
            var cases = 0;
            parser.RestoreCheckpoint(statementStart);
            var kind = parser.Token is ReservedKeyword { Keyword: var first } ? first : (Keyword?)null;
            var clauseTaken = false;
            Token? previous = null;
            while (parser.Token is { } token)
            {
                // A WITH no separator precedes is a clause's or a hint's.
                if (previous is not null && token is ReservedKeyword { Keyword: Keyword.With } && kind != Keyword.With)
                {
                }
                else if (previous is not null && parens <= 0 && cases <= 0 && token is ReservedKeyword { Keyword: var word } && IsStatementBoundary(token))
                {
                    var owned = kind switch
                    {
                        Keyword.Merge => true,
                        Keyword.With when word is Keyword.Select or Keyword.Insert or Keyword.Update or Keyword.Delete or Keyword.Merge => true,
                        Keyword.Update => word == Keyword.Set && !clauseTaken,
                        Keyword.Insert => word is Keyword.Select or Keyword.Exec or Keyword.Execute && !clauseTaken,
                        // ON DELETE SET NULL.
                        Keyword.Alter or Keyword.Create when word == Keyword.Set && previous is ReservedKeyword { Keyword: Keyword.Delete or Keyword.Update } => true,
                        // GENERATED ALWAYS AS ROW END, of a period or a ledger.
                        Keyword.Alter or Keyword.Create when word == Keyword.End => previous is UnquotedString { Value: var generated }
                            && (BuiltInToken.Equals(generated, "ROW") || BuiltInToken.Equals(generated, "TRANSACTION_ID") || BuiltInToken.Equals(generated, "SEQUENCE_NUMBER")),
                        // What an ALTER does: DROP COLUMN, ALTER COLUMN, SET (…).
                        Keyword.Alter when word is Keyword.Drop or Keyword.Alter or Keyword.Set => !clauseTaken,
                        // DROP COLUMN IF EXISTS.
                        Keyword.Alter when word == Keyword.If => previous is ReservedKeyword { Keyword: Keyword.Column or Keyword.Constraint },
                        // A foreign key's referential action.
                        Keyword.Alter or Keyword.Create when word is Keyword.Delete or Keyword.Update => previous is ReservedKeyword { Keyword: Keyword.On },
                        _ => false,
                    } || (word == Keyword.Select && previous is ReservedKeyword { Keyword: Keyword.Union or Keyword.All or Keyword.Except or Keyword.Intersect or Keyword.For })
                        || (word == Keyword.Update && previous is ReservedKeyword { Keyword: Keyword.For });
                    if (owned)
                    {
                        if (kind == Keyword.With)
                            kind = word;
                        else
                            clauseTaken = true;
                    }
                    else if (token.StartIndex >= resumeAt)
                    {
                        return;
                    }
                }
                else if (token.StartIndex >= resumeAt && parens <= 0 && cases <= 0 && IsStatementBoundary(token) && (previous is not null || token is not ReservedKeyword))
                {
                    return;
                }
                else if (token.StartIndex >= resumeAt && parens <= 0 && kind is Keyword.Exec or Keyword.Execute && previous is not null and not ReservedKeyword && LeadsToSelect(parser))
                {
                    return;
                }
                switch (token)
                {
                    case Operator { Character: '(' }:
                        parens++;
                        break;
                    case Operator { Character: ')' }:
                        parens--;
                        break;
                    case ReservedKeyword { Keyword: Keyword.Case } when parens <= 0:
                        cases++;
                        break;
                    case ReservedKeyword { Keyword: Keyword.End } when parens <= 0 && cases > 0:
                        cases--;
                        break;
                    case ReservedKeyword { Keyword: Keyword.Values } when kind == Keyword.Insert && parens <= 0:
                        // A VALUES list is the INSERT's source; a SELECT after
                        // it starts the next statement.
                        clauseTaken = true;
                        break;
                    // Past the name of what it alters an ALTER's action is
                    // under way: ADD, or a word after the name, or an operator.
                    case ReservedKeyword { Keyword: Keyword.Add or Keyword.Check or Keyword.NoCheck or Keyword.Collate } or Operator { Character: not '.' } when kind == Keyword.Alter:
                    case Name when kind == Keyword.Alter && previous is Name:
                        clauseTaken = true;
                        break;
                    // UPDATE STATISTICS has no SET of its own.
                    case ReservedKeyword { Keyword: Keyword.Statistics } when kind == Keyword.Update && previous is ReservedKeyword { Keyword: Keyword.Update }:
                        clauseTaken = true;
                        break;
                    default:
                        break;
                }
                previous = token;
                parser.MoveNextOptional();
            }
        }

        /// <summary>
        /// Whether the recovery scan stopped a query, a DML statement, an
        /// <c>ALTER TABLE</c> or a <c>CREATE INDEX</c> on a
        /// keyword that statement can't hold at its own level — another query
        /// or DML statement past the clauses the scan gives it, or a statement
        /// of a kind no query holds — so the next statement certainly begins
        /// there, as a separator would say. A deferral raised partway through
        /// such a statement then lets the walk go on from it, as real's
        /// compile does (probed 2026-10-17 against SQL Server 2025); a stop on
        /// <c>WITH</c>, which a hint or a clause may lead, stays a guess.
        /// </summary>
        private readonly bool StoppedAtStatementStart(ParserContext parser) =>
            (this.StatementStart.Token is ReservedKeyword { Keyword: Keyword.Select or Keyword.Insert or Keyword.Update or Keyword.Delete }
                // An ALTER TABLE may hold these past its first clause:
                // ALTER COLUMN g DROP ROWGUIDCOL.
                || (parser.Token is not ReservedKeyword { Keyword: Keyword.Alter or Keyword.Delete or Keyword.Drop or Keyword.Update } && this.ChangesTable(parser)))
            && parser.Token is ReservedKeyword
            {
                Keyword: Keyword.Alter or Keyword.Begin or Keyword.Break or Keyword.Close or Keyword.Commit or Keyword.Continue
                    or Keyword.Create or Keyword.Dbcc or Keyword.Deallocate or Keyword.Declare or Keyword.Delete or Keyword.Deny
                    or Keyword.Drop or Keyword.End or Keyword.Exec or Keyword.Execute or Keyword.Goto or Keyword.Grant or Keyword.If
                    or Keyword.Insert or Keyword.Open or Keyword.Print or Keyword.RaisError or Keyword.Return or Keyword.Revoke
                    or Keyword.Rollback or Keyword.Save or Keyword.Select or Keyword.Set or Keyword.Truncate or Keyword.Update
                    or Keyword.Use or Keyword.While
            };

        // Whether the statement is an ALTER TABLE or a CREATE INDEX: the other
        // ALTERs and CREATEs may hold a body of statements.
        private readonly bool ChangesTable(ParserContext parser)
        {
            if (this.StatementStart.Token is not ReservedKeyword { Keyword: Keyword.Alter or Keyword.Create })
                return false;
            var stoppedAt = parser.SaveCheckpoint();
            parser.RestoreCheckpoint(this.StatementStart);
            parser.MoveNextOptional();
            var changes = this.StatementStart.Token is ReservedKeyword { Keyword: Keyword.Alter }
                ? parser.Token is ReservedKeyword { Keyword: Keyword.Table }
                : parser.Token is ReservedKeyword { Keyword: Keyword.Index or Keyword.Unique or Keyword.Clustered or Keyword.NonClustered };
            parser.RestoreCheckpoint(stoppedAt);
            return changes;
        }

        /// <summary>
        /// Ends a <see cref="StatementEnding.Deferred"/> statement or one whose
        /// error a bind gathered: resumes at the next statement boundary and
        /// sends what the statement produced before it failed.
        /// </summary>
        public readonly IEnumerable<SimulatedStatementOutcome> EndSkipped(BatchContext batch, List<SimulatedStatementOutcome> outcomes)
        {
            // The parser threw mid-statement; advance to the next statement
            // boundary so the outer dispatch loop resumes cleanly (same
            // cursor-recovery scan the TRY-caught path uses). No
            // @@ERROR / InFlightError mutation — a skipped statement is
            // conceptually never compiled, not run-and-failed, and a gathered
            // bind error belongs to the CREATE the bind serves.
            // A bind's re-read that reached the statement's end, or a deferred
            // statement read to its end, left the cursor at the next
            // statement, which may open with a `(`.
            var parser = batch.Parser;
            if (!(parser.Token is Operator { Character: '(' } paren && (this.resumedAtStatementEnd || parser.StatementEndedOnParen == paren.StartIndex)))
                SkipToNextStatement(parser, this.StatementStart);
            // A scan that stopped on a separator (or ran out of body) resumed
            // where a statement really begins; one that stopped on a keyword
            // guessed, and the bind reads a later severity-15 error from a
            // guessed position as recovery noise.
            var resumedCleanly = this.resumedAtStatementEnd || parser.Token is null or Operator { Character: ';' };
            if (this.Ending == StatementEnding.GatheredBindError)
                batch.BindResumedCleanly = resumedCleanly;
            else if (this.deferredMidStatement && !resumedCleanly && !this.StoppedAtStatementStart(parser))
                batch.BatchAborted = true;
            foreach (var outcome in ProducedOutcomes(batch, outcomes))
                yield return outcome;
        }

        /// <summary>
        /// Sends a <see cref="StatementEnding.Continued"/> error to the client
        /// with what the statement produced ahead of it and the statistics,
        /// notices and closed scopes that follow it.
        /// </summary>
        public readonly IEnumerable<SimulatedStatementOutcome> EndContinued(BatchContext batch, List<SimulatedStatementOutcome> outcomes)
        {
            var connection = batch.Connection;
            var continuedError = this.Error!;
            // Top-level statement-terminating continuation: the statement
            // failed but the batch proceeds to the next one (real SQL Server's
            // default, non-XACT_ABORT severity model). Set @@ERROR so a
            // following statement observes it, but do NOT touch InFlightError /
            // ErrorSignaled — those are TRY/CATCH-only state, and this error is
            // bound for the client, not a CATCH block. Same cursor-recovery
            // scan the deferred-name and TRY-caught paths use, then emit the
            // error into the shared outcome stream so both front doors render
            // it (the wire writes error token(s); the in-process reader
            // converts it to a throw); the outer dispatch loop resumes at the
            // next statement.
            connection.LastErrorNumber = continuedError.AtAtErrorNumber;
            // A batch-aborting error skips the cursor-recovery scan: the outer
            // dispatch loop breaks on BatchAborted, so the cursor position no
            // longer matters and scanning could only mis-stop on a keyword-like
            // token inside the failed statement's own tail.
            if (!batch.BatchAborted)
                SkipToNextStatement(batch.Parser, this.StatementStart);
            // The error closes with its statement's DONE — or, when it ended
            // the batch, with the batch's closing one, and when it ended a
            // procedure call, with that call's DONEPROC (probed 2026-09-28
            // against SQL Server 2025).
            var errorOutcome = new SimulatedErrorOutcome(continuedError);
            List<SimulatedStatementOutcome>? closedScopes = null;
            if (this.FramesStatement)
            {
                if (this.StartDoneKind is not null)
                    _ = FrameStatement(batch, outcomes, standInForNone: false);
                if (continuedError.ClosesAbandonedScopes)
                {
                    errorOutcome.DoneKind = StatementDoneKind.ClosedByScope;
                    closedScopes = [];
                    for (var kept = 0; kept < continuedError.ScopesKeptOpen; kept++)
                        closedScopes.Add(new SimulatedProcScopeBoundary(isEnter: false) { Unsent = true });
                    // The scopes inside the TRY's close clear, all but the
                    // outermost, whose DONEPROC ends the response.
                    var closing = this.OpenScopes(outcomes) - continuedError.ScopesKeptOpen;
                    CloseAbandonedProcScopes(batch, closing - 1, closedScopes, isCall: false, endedByError: false);
                    CloseAbandonedProcScopes(batch, Math.Min(closing, 1), closedScopes, isCall: false, endedByError: true);
                }
                else if (batch.BatchAborted)
                {
                    errorOutcome.DoneKind = StatementDoneKind.Batch;
                }
                else if (this.IsCall && continuedError.EndsExtendedProcedure && this.OpenScopes(outcomes) <= 1)
                {
                    errorOutcome.DoneKind = StatementDoneKind.ClosedByScope;
                    closedScopes = [ExtendedProcedureExit(batch, continuedError.SystemProcedureReturnCode)];
                }
                else if (this.IsCall && continuedError.RaisedBySystemProcedure && this.OpenScopes(outcomes) == 1)
                {
                    errorOutcome.DoneKind = continuedError.RaisedByProcedureStatement ? StatementDoneKind.SecurityDdlFailed : StatementDoneKind.RaisError;
                    closedScopes = [ScopeExit(batch, continuedError.SystemProcedureReturnCode)];
                }
                else if (this.IsCall || this.OpenScopes(outcomes) > 0)
                {
                    errorOutcome.DoneKind = StatementDoneKind.ClosedByScope;
                    closedScopes = [];
                    CloseAbandonedProcScopes(batch, this.OpenScopes(outcomes), closedScopes, this.IsCall, endedByError: true);
                }
                else
                {
                    errorOutcome.DoneKind = batch.CurrentStatement.DoneKind is not StatementDoneKind.NoDone ? batch.CurrentStatement.DoneKind
                        : this.isSecurityDdl ? StatementDoneKind.SecurityDdlFailed
                        : StatementDoneKind.Batch;
                }
                errorOutcome.InModule = batch.ProcFrame is not null || batch.TriggerFrame is not null;
                errorOutcome.TransactionEventMark = continuedError.TransactionEventMark >= 0 ? continuedError.TransactionEventMark : connection.TransactionEventsRecorded;
            }
            // A statement compiled before its error ran into it.
            if (this.TimedKind is not null && !batch.BatchAborted && connection.StatisticsTime && (batch.CurrentStatement.CallsUserFunction || CompilesParameterized(batch, this.StatementStart)))
                yield return new SimulatedInfoOutcome(CompileTime(batch, clock: null, batch.CurrentStatement.StartLine + batch.LineOffset, batch.ErrorProcedureName));
            foreach (var outcome in ProducedOutcomes(batch, outcomes))
                yield return outcome;
            if (OutputCutShort(batch, continuedError) is { } columns)
                yield return columns;
            if (!continuedError.UnseenInProcess || connection.FramesEveryStatement)
                yield return errorOutcome;
            if (continuedError.FollowingMessage is { } following)
                yield return new SimulatedInfoOutcome(following, followsRows: true);
            // A statement its error ended still reports its time, after the
            // error and ahead of Msg 3621; one that ended the batch doesn't
            // (probed 2026-09-28 against SQL Server 2025).
            if ((this.TimedKind is not null || this.TimedCall) && !batch.BatchAborted && connection.StatisticsTime)
                yield return new SimulatedInfoOutcome(ExecutionTimes(batch, this.Clock, this.CreatedModule), followsRows: true);
            // So does what an absorbed overflow owes, a NULL a NOT NULL column
            // then refused among them (probed 2026-12-29).
            foreach (var owed in ArithmeticNotices(batch))
                yield return owed;
            // Msg 3621 goes out ahead of the statement's DONE, as real sends it.
            if (IsStatementTerminationNoticed(batch, continuedError))
            {
                yield return new SimulatedInfoOutcome(
                    continuedError.IsIdentityOverflow
                        ? SimulatedSqlException.ArithmeticOverflowOccurredMessage(batch)
                        : SimulatedSqlException.StatementTerminatedMessage(batch, continuedError),
                    followsRows: true);
            }
            else if (continuedError.IsIdentityOverflow && batch.BatchAborted)
            {
                // The overflow ends the batch and rolls back, and its Msg 3606
                // then names no statement: line 1, outside any module (probed
                // 2026-09-28 against SQL Server 2025).
                var notice = SimulatedSqlException.ArithmeticOverflowOccurredMessage(batch);
                notice.LineNumber = 1;
                notice.Procedure = string.Empty;
                yield return new SimulatedInfoOutcome(notice);
            }
            // What the statement's aggregates skipped it still says, though it
            // failed (probed 2026-12-29 against SQL Server 2025).
            if (batch.CurrentStatement.NullEliminated && connection.AnsiWarnings)
            {
                batch.CurrentStatement.NullEliminated = false;
                yield return NullEliminatedWarning(batch);
            }
            if (closedScopes is not null)
            {
                foreach (var closed in closedScopes)
                    yield return closed;
            }
        }

        /// <summary>
        /// Hands a <see cref="StatementEnding.Caught"/> error to its
        /// <c>CATCH</c> block and sends what the failed statement still owes
        /// the client: its outcomes, its DONE, the count a write reports and
        /// its time.
        /// </summary>
        public readonly IEnumerable<SimulatedStatementOutcome> EndCaught(BatchContext batch, List<SimulatedStatementOutcome> outcomes)
        {
            var connection = batch.Connection;
            var caught = this.Error!;
            var caughtCount = batch.IsSkipping ? null : CaughtWriteCount(batch);
            // First error in this TRY body wins; subsequent throws while
            // already-signaled (from skip-mode parsers that still hit
            // runtime errors) silently swallow — the captured first error
            // is what CATCH sees.
            if (!batch.ErrorSignaled)
            {
                // The exception's diagnostics were resolved by SettleError,
                // so ERROR_LINE() / ERROR_PROCEDURE() report the same
                // values the exception carries (probe-confirmed parity).
                // An error raised as several — a constraint failure and its
                // Msg 1750, a CREATE SCHEMA failure and its Msg 2759 — is the
                // last of them to ERROR_NUMBER() and its siblings, as on real
                // (probed 2026-09-24 against SQL Server 2025); a compile-time
                // report is its first.
                var shown = caught.CatchReadsFirstEntry ? caught.Errors[0] : caught.Errors[^1];
                var notCreated = caught.CaughtAsConstraintNotCreated ? SimulatedSqlException.ConstraintNotCreated : null;
                batch.InFlightError = new CaughtError(
                    notCreated?.Number ?? shown.Number,
                    notCreated?.Message ?? shown.Message,
                    notCreated?.Class ?? shown.Class,
                    notCreated?.State ?? shown.State,
                    shown.LineNumber,
                    shown.Procedure.Length == 0 ? null : shown.Procedure,
                    caught.CatchReadsFirstEntry || caught.Errors.Count < 2 ? null : [.. caught.Errors.SkipLast(1)],
                    caught.AbortsAsUnderXactAbort || caught.RaisedUnderXactAbort == true || caught.AbortsByArithmetic || caught.Number is 266 or 628);
                batch.ErrorSignaled = true;
            }
            connection.LastErrorNumber = caught.AtAtErrorNumber;
            // Any error of severity >= 11 raised while a trigger body runs
            // aborts the firing statement at trigger exit (Msg 3616) even
            // though this CATCH swallowed it — real doesn't let a body's own
            // TRY / CATCH rescue the statement that fired it (probe-confirmed,
            // including for a module the body called; severity <= 10 is
            // informational and leaves the unit intact). A body that turned
            // XACT_ABORT off first keeps the error from dooming anything, and
            // the statement stands (probed 2026-09-28 against SQL Server
            // 2025), a nested trigger's body too.
            if (connection.TriggerNestLevel > 0 && caught.Class >= 11 && (caught.RaisedUnderXactAbort ?? connection.XactAbort))
                connection.TriggerBodyErrorRaised = true;

            // The parser threw mid-statement, so the cursor is at an
            // unpredictable position. Advance to the next statement boundary
            // (a `;`, statement-starting keyword like `END`, or EOB) so the
            // outer DispatchStatementsUntil loop can resume cleanly — without
            // this scan it'd re-dispatch the same partially-parsed statement
            // and infinite-loop. IsStatementBoundary treats `END` as a stop,
            // so we land at `END TRY` for the typical case.
            SkipToNextStatement(batch.Parser, this.StatementStart);
            // A caught error's statement still closes with its DONE, the error
            // bit clear — a procedure call with its DONEPROC, no return status
            // (probed 2026-09-28 against SQL Server 2025).
            if (this.FramesStatement)
            {
                if (this.IsCall || this.OpenScopes(outcomes) > 0)
                {
                    CloseAbandonedProcScopes(batch, this.OpenScopes(outcomes), outcomes, this.IsCall, endedByError: false);
                }
                else if (this.StartDoneKind is not null)
                {
                    _ = caughtCount?.DoneKind = batch.CurrentStatement.DoneKind;
                    _ = FrameStatement(batch, outcomes, standInForNone: caughtCount is null);
                }
            }
            // The statement's NOCOUNT governs its own count, as a completed
            // statement's does — a trigger body's, though the body's SET reverts
            // before the firing statement sends what it buffered (probed
            // 2026-10-06 against SQL Server 2025).
            foreach (var outcome in outcomes)
                outcome.CountSuppressed ??= connection.NoCount;
            foreach (var outcome in ProducedOutcomes(batch, outcomes))
                yield return outcome;
            if (caughtCount is not null)
                yield return caughtCount;
            if ((this.TimedKind is not null || this.TimedCall) && connection.StatisticsTime)
                yield return new SimulatedInfoOutcome(ExecutionTimes(batch, this.Clock, this.CreatedModule));
        }

        /// <summary>
        /// Settles a <see cref="StatementEnding.Completed"/> statement's
        /// <c>@@ERROR</c>, gives its outcomes their DONE, and stamps on each
        /// what the session was when the statement produced it.
        /// </summary>
        public readonly void Complete(BatchContext batch, List<SimulatedStatementOutcome> outcomes)
        {
            var connection = batch.Connection;
            // Skip-mode statements don't count toward @@ERROR reset (skip-mode
            // dispatch is conceptually "didn't run" — the surrounding scope owns
            // @@ERROR). Successful real statements clear @@ERROR to 0 unless the
            // statement explicitly opted out (RAISERROR sev ≤ 10 WITH SETERROR
            // wrote its own number and asked us not to clobber it). One holding
            // the statement whose error ended the batch leaves its number.
            if (!batch.IsSkipping && !batch.CurrentStatement.SuppressErrorReset && !batch.BatchAborted)
                connection.LastErrorNumber = batch.CurrentStatement.ErrorLeft;

            // Stamp the session TEXTSIZE in effect when this statement produced
            // its rows: client-boundary cursors truncate under the producing
            // statement's cap even when the session value changes before the
            // (lazily-read) result is drained — notably a proc body's SET
            // TEXTSIZE, which reverts at proc exit while its result sets keep it.
            // Stamped in the same walk: the producing statement's line and
            // enclosing procedure, which a downstream projection (EXEC … WITH
            // RESULT SETS) attributes its errors to. Already-stamped results pass
            // through untouched so the innermost producing frame wins.
            if (this.walksUnderNoExec)
                FrameUnranStatement(batch, outcomes, this.StatementStart, this.IsCall);
            // A WRITETEXT BULK waiting for its data sends its DONE once it has
            // written them.
            else if (this.StartDoneKind is not null && outcomes is not [.., SimulatedBulkTextRequest])
                _ = FrameStatement(batch, outcomes, standInForNone: true);
            foreach (var o in outcomes)
            {
                // SET NOCOUNT ON suppresses the statement's count wherever a client
                // reads one. Recorded per outcome rather than read at consumption
                // time because a procedure body's SET NOCOUNT reverts when the body
                // exits, which is before the caller pulls the outcomes the body
                // produced; the null-coalescing assignment keeps the innermost
                // producing frame's setting for the same reason the stamps below
                // do.
                o.CountSuppressed ??= connection.NoCount;
                if (o is not SimulatedQueryResult query)
                    continue;
                if (connection.TextSize >= 0)
                    query.ClientTextSize = connection.TextSize;
                if (query.OriginLine == 0)
                {
                    query.OriginLine = batch.CurrentStatement.StartLine + batch.LineOffset;
                    query.OriginProcedure = batch.ErrorProcedureName;
                }
            }
        }
    }
}
