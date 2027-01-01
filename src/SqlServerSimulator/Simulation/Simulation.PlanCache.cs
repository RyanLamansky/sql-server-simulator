using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;
using System.Data.Common;
using System.Runtime.ExceptionServices;

namespace SqlServerSimulator;

// The plan cache over repeated SELECT batches and the token memo: the key and entry, promotion, replay and clearing.
public sealed partial class Simulation
{
    /// <summary>
    /// Per-instance parse-result cache for single-SELECT command batches
    /// (the EF-query shape). Keyed by (<see cref="DbCommand.CommandText"/>,
    /// current database name, parameter type signature); the entry records
    /// the parsed <see cref="Selection"/> and the <see cref="SchemaVersion"/>
    /// it was parsed under, so a DDL bump invalidates without per-entry walk.
    /// Holds about <see cref="PlanCacheCapacity"/> entries, forgetting the
    /// least recently executed when an insert takes it past that (see
    /// <see cref="BoundedCache{TKey, TValue}"/>). Bypassed for batches that
    /// reference session-scoped tables (<c>#temp</c>, <c>##gtemp</c>,
    /// <c>@t</c>), contain DDL, or aren't a single top-level SELECT — the
    /// candidate is captured by the dispatch loop and dropped on any
    /// disqualifying condition.
    /// </summary>
    private readonly BoundedCache<PlanCacheKey, PlanCacheEntry> planCache = new(PlanCacheCapacity);

    /// <summary>The entry count past which each of the compile-side memos evicts (<see cref="BoundedCache{TKey, TValue}"/>).</summary>
    private const int PlanCacheCapacity = 1024;

    /// <summary>
    /// Per-instance memo of tokenized command texts, shared by every parse
    /// this simulation runs — batches, module bodies, stored expressions.
    /// Where <see cref="planCache"/> skips parsing for the one statement kind
    /// that produces a re-executable plan, this skips <em>tokenizing</em> for
    /// every statement kind, including the DML that parses and executes in one
    /// pass. See <see cref="TokenMemo"/> for why it needs no invalidation.
    /// </summary>
    internal readonly TokenMemo TokenMemo = new();

    /// <summary>Test-observable: total hits on the plan cache since
    /// construction. Incremented after a key match against a non-stale
    /// entry, just before <c>ReplayCachedSelection</c> is called.</summary>
    internal long PlanCacheHits;

    /// <summary>Test-observable: total misses on the plan cache where an
    /// eligible command text fell through to the full parse path (either no
    /// key, no entry, or a stale-version entry). Incremented exactly once
    /// per eligible call that doesn't hit.</summary>
    internal long PlanCacheMisses;

    /// <summary>Test-observable: live count of entries in the plan cache.</summary>
    internal int PlanCacheCount => this.planCache.Count;

    /// <summary>Cache key for <see cref="planCache"/> and <see cref="statementPlanSets"/>. The schema-version
    /// is intentionally NOT part of the key — it sits on the entry so a stale
    /// lookup overwrites in place rather than orphaning entries on every DDL.
    /// The session's QUOTED_IDENTIFIER setting IS part of the key: it changes
    /// how <c>"…"</c> tokenizes, so the same text parses to different plans
    /// under each setting (mirroring real SQL Server, whose plan-cache keys
    /// fold in the parse-time SET options).
    /// <para>
    /// The session's isolation level isn't a key component but a cacheability
    /// gate: a plan's FROM sources carry the lock acquisitions their parsing
    /// session made, so replaying one under a different level would settle the
    /// wrong session's protection, or none — a SERIALIZABLE reader's phantom
    /// fence most visibly. Anything but the default READ COMMITTED therefore
    /// skips both the lookup and the promotion and re-parses per execution.
    /// </para></summary>
    internal readonly struct PlanCacheKey(string commandText, string databaseName, string defaultSchemaName, string parameterSignature, bool quotedIdentifiers, DateTextSettings dateText, bool ansiNulls, bool concatNullYieldsNull)
        : IEquatable<PlanCacheKey>
    {
        public readonly string CommandText = commandText;
        public readonly string DatabaseName = databaseName;

        /// <summary>
        /// The effective principal's default schema
        /// (<see cref="BatchContext.DefaultSchemaName"/>), which an unqualified
        /// name searches before <c>dbo</c>: a plan answers only principals
        /// whose default schema is the one it was parsed under, so principals
        /// sharing one — <c>dbo</c> the common case — share plans. Real keys
        /// its plan cache the same way, as the <c>user_id</c> plan attribute,
        /// which holds the default schema's id rather than the user's (probed
        /// 2026-10-04 against SQL Server 2025: two users defaulting to one
        /// schema reuse one plan); real shares a text naming nothing
        /// unqualified across every schema (<c>user_id</c> -2), which the
        /// simulator doesn't distinguish.
        /// </summary>
        public readonly string DefaultSchemaName = defaultSchemaName;
        public readonly string ParameterSignature = parameterSignature;
        public readonly bool QuotedIdentifiers = quotedIdentifiers;

        /// <summary>
        /// What date strings read by, the <c>SET DATEFORMAT</c> order and the
        /// language of which real counts among what a plan is cached under: one
        /// read while parsing reads differently under others.
        /// </summary>
        public readonly DateTextSettings DateText = dateText;

        /// <summary>
        /// <c>ANSI_NULLS</c> and <c>CONCAT_NULL_YIELDS_NULL</c>, which a
        /// comparison and a string <c>+</c> capture while parsing.
        /// </summary>
        public readonly bool AnsiNulls = ansiNulls, ConcatNullYieldsNull = concatNullYieldsNull;

        // Implemented rather than inherited: this is a dictionary key, and
        // ValueType.Equals would box both sides and compare them by reflection.
        // Ordinal string comparison is what EqualityComparer<string>.Default
        // does, so the key keeps the exact identity it had before.
        public bool Equals(PlanCacheKey other) =>
            this.QuotedIdentifiers == other.QuotedIdentifiers
            && this.DateText.Equals(other.DateText)
            && this.AnsiNulls == other.AnsiNulls
            && this.ConcatNullYieldsNull == other.ConcatNullYieldsNull
            && string.Equals(this.CommandText, other.CommandText, StringComparison.Ordinal)
            && string.Equals(this.DatabaseName, other.DatabaseName, StringComparison.Ordinal)
            && string.Equals(this.DefaultSchemaName, other.DefaultSchemaName, StringComparison.Ordinal)
            && string.Equals(this.ParameterSignature, other.ParameterSignature, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is PlanCacheKey other && this.Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(this.CommandText, this.DatabaseName, this.DefaultSchemaName, this.ParameterSignature, this.QuotedIdentifiers, this.DateText, this.AnsiNulls, this.ConcatNullYieldsNull);
    }

    /// <summary>Cache entry: the batch's parsed <see cref="Selection"/>s in
    /// dispatch order, plus the <see cref="SchemaVersion"/> active when they
    /// were parsed. Usually one; a batch of several top-level SELECTs caches
    /// as the sequence it is.</summary>
    private sealed class PlanCacheEntry(Selection[] plans, ReplayedLock[][] locks, (int Start, int End, int Line)[] spans, long schemaVersionAtParse)
    {
        public readonly Selection[] Plans = plans;

        /// <summary>Where each of <see cref="Plans"/> is written in the command, for its Query Store capture, and the line it starts on, for its errors.</summary>
        public readonly (int Start, int End, int Line)[] Spans = spans;

        /// <summary>The locks each of <see cref="Plans"/> took as it parsed, which its replay retakes.</summary>
        public readonly ReplayedLock[][] Locks = locks;
        public readonly long SchemaVersionAtParse = schemaVersionAtParse;

        /// <summary>
        /// The <c>sys.dm_exec_cached_plans</c> plan a replay of this text last
        /// recorded under, which spares the next replay looking it up
        /// (<see cref="BatchContext.CachedPlanMemo"/>).
        /// </summary>
        public readonly System.Runtime.CompilerServices.StrongBox<CachedPlan?> DmvPlan = new();
    }

    /// <summary>
    /// Promotes a freshly-parsed top-level <see cref="Selection"/> into the
    /// per-instance plan cache when the batch context's stashed key
    /// components are set and the live <see cref="SchemaVersion"/> still
    /// matches the version captured at batch start. Called from
    /// <see cref="RunSelectStatement"/> AFTER row materialization but BEFORE
    /// the dispatch yields the outcome — so the entry is in the
    /// cache by the time the consumer sees the first row, even if the
    /// consumer disposes the reader without draining the rest of the
    /// iterator. The caller is responsible for the upstream gates (block
    /// depth, first statement, no session-scoped references, parser at EOB).
    /// </summary>
    internal void TryPromoteSelectionsToPlanCache(BatchContext batch)
    {
        if (batch.PlanCacheSequence is not { Count: > 0 } plans) return;
        if (batch.PlanCacheCommandText is not { } text) return;
        if (batch.PlanCacheDatabaseName is not { } dbName) return;
        if (batch.PlanCacheParameterSignature is not { } paramSig) return;
        if (Volatile.Read(ref this.SchemaVersion) != batch.PlanCacheSchemaVersion) return;
        // A cacheable batch is SELECTs only (no SET can be among them), so the
        // connection's live setting still equals the value at parse.
        var key = new PlanCacheKey(text, dbName, batch.PlanCacheKey!.Value.DefaultSchemaName, paramSig, batch.Connection.QuotedIdentifiers, batch.Connection.DateTextSettings, batch.Connection.AnsiNulls, batch.Connection.ConcatNullYieldsNull);
        // Refresh-in-place semantics: when a DDL has invalidated the prior
        // entry under this key, the new one replaces it without growing the
        // cache.
#if DEBUG
        PlanCacheCaptureAudit.Verify(plans, text);
        PlanCacheCaptureAudit.VerifyPrincipalIndependent(batch.PrincipalReadWhileParsing, text);
#endif
        var entry = new PlanCacheEntry([.. plans], [.. batch.PlanCacheSequenceLocks!], [.. batch.PlanCacheSequenceSpans!], batch.PlanCacheSchemaVersion);
        this.planCache.Set(key, entry);
    }

    /// <summary>
    /// Completes an error a replayed <c>SELECT</c> raised as the dispatch loop
    /// completes a parsed statement's (<c>StatementLifecycle.SettleError</c>):
    /// redacted when a security predicate applied while it ran, attributed to
    /// the statement's line, and with the rollbacks real performs before the
    /// error reaches anyone — a deadlock victim's, the transaction-aborting
    /// class's and <c>SET XACT_ABORT ON</c>'s.
    /// </summary>
    private static SimulatedSqlException SettleReplayedError(BatchContext batch, SimulatedSqlException thrown, int rowSecurityMarks)
    {
        var connection = batch.Connection;
        var ex = connection.RowSecurityMarks != rowSecurityMarks && thrown.RedactedForRowSecurity() is { } redacted ? redacted : thrown;
        ex.ResolveDiagnostics(batch.CurrentStatement.StartLine, batch.LineOffset, batch.ErrorProcedureName);
        if (!ex.RaisingScopeRecorded)
        {
            ex.RaisingScopeRecorded = true;
            ex.RaisedByClientSelect = true;
        }
        if (ex.IsAttention && !ex.AttentionSettled)
        {
            ex.AttentionSettled = true;
            connection.AttentionEndedWrite = false;
        }
        if (ex.Number == 1205 && connection.CurrentTransaction is { } victim)
        {
            if (connection.OpenTryFrames == 0)
                victim.EndRollback();
            else
                victim.Doomed = true;
        }
        if (ex.AbortsTransaction)
            connection.CurrentTransaction?.EndRollback();
        ApplyXactAbortPromotion(connection, ex);
        connection.LastStatementRowCount = 0;
        return ex;
    }

    /// <summary>
    /// Empties the plan cache and the compiled-batch memo beside it — every
    /// entry, or with <paramref name="sqlHandle"/> those whose command text it
    /// hashes (<c>sys.dm_exec_requests.sql_handle</c>'s value) — and, for a
    /// whole-cache clear, the token memo too, so the next execution of any text
    /// tokenizes and parses afresh: <c>DBCC FREEPROCCACHE</c> and
    /// <c>DBCC FREESYSTEMCACHE('ALL')</c>. With <paramref name="database"/>,
    /// only the entries compiled in it, the token memo kept: <c>ALTER DATABASE
    /// SCOPED CONFIGURATION CLEAR PROCEDURE_CACHE</c>.
    /// </summary>
    internal void ClearPlanCache(byte[]? sqlHandle = null, Database? database = null)
    {
        bool Matches(PlanCacheKey key) =>
            (sqlHandle is null || BuiltInResources.SqlHandleOf(key.CommandText).AsSpan().SequenceEqual(sqlHandle.AsSpan(0, BuiltInResources.SqlHandleLength)))
            && (database is null || BuiltInToken.Equals(key.DatabaseName, database.Name));
        var matches = Matches;
        this.planCache.RemoveWhere(matches, static (matches, key) => matches(key));
        this.compiledBatches.RemoveWhere(matches, static (matches, key) => matches(key));
        this.statementPlanSets.RemoveWhere(matches, static (matches, key) => matches(key));
        this.RemoveCachedPlans(sqlHandle, database);
        if (sqlHandle is null)
        {
            this.ForgetSentInliningFailures(database);
            _ = Interlocked.Increment(ref this.modulePlanGeneration);
        }
        if (sqlHandle is null && database is null)
        {
            this.TokenMemo.Clear();
            this.ClearQueryStoreShapes();
        }
    }

    /// <summary>
    /// Whether the statement just parsed is the batch's last: nothing remains
    /// but statement separators. Probes forward from the parser's lookahead
    /// position and restores it, so the caller's cursor is untouched.
    /// <para>
    /// The separator tolerance is what admits the <c>SELECT … ;</c> form every
    /// client that terminates its statements emits. A bare <c>Token is null</c>
    /// test would decline those, and declining them is the difference between
    /// a cache that serves an ORM and one that serves only text with no
    /// trailing punctuation.
    /// </para>
    /// </summary>
    private static bool IsAtEndOfBatch(ParserContext context)
    {
        if (context.Token is null)
            return true;
        if (context.Token is not Operator { Character: ';' })
            return false;
        var checkpoint = context.SaveCheckpoint();
        try
        {
            while (context.Token is Operator { Character: ';' })
                context.MoveNextOptional();
            return context.Token is null;
        }
        catch (SimulatedSqlException)
        {
            // Text the tokenizer refuses lies past the separators. That is not
            // the end of the batch, and raising from here would report the
            // error ahead of the result set this statement has already
            // produced — the dispatch loop reaches the same text a moment
            // later and reports it in its own place.
            return false;
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Builds the plan-cache key for a command, or returns <see langword="null"/>
    /// when caching can't apply (no text, no connection, no current database).
    /// The parameter signature is the parameters' declaration, whose types a
    /// parse settles: a string of another length or a decimal of another scale
    /// has a plan of its own, as on the server.
    /// </summary>
    private static PlanCacheKey? TryBuildPlanCacheKey(SimulatedDbCommand command)
        => string.IsNullOrEmpty(command.SentText) || command.Connection is not { } connection
            ? null
            : BuildPlanCacheParameterSignature(command) is { } sig
                ? PlanCacheKeyFor(connection, command.SentText, sig)
                : null;

    /// <summary>
    /// The key a dynamic batch's compile is remembered under (see
    /// <see cref="CompileBatch"/>): its text, and in place of a command's
    /// parameter signature <paramref name="declarations"/> — how the batch was
    /// called and, for <c>sp_executesql</c>, its parameter definitions, which
    /// settle every type its variables start with — so no top-level command's
    /// key can match it. Null where the plan cache's own gates say no.
    /// </summary>
    private static PlanCacheKey? DynamicBatchKey(SimulatedDbConnection connection, string text, string declarations) =>
        PlanCacheKeyFor(connection, text, "\0" + declarations);

    /// <summary>
    /// The key a module body's statement plans are filed under, taken as the
    /// first of its statements that may have one asks
    /// (<see cref="BatchContext.StatementPlanModule"/>): its text, and in place of a
    /// command's parameter signature the module's object id — the module's
    /// parameters, its schema and its creation-time settings settle what its
    /// body binds to, and altering it moves the schema version every entry is
    /// stamped with — so no command's or dynamic batch's key can match it.
    /// Null where the plan cache's own gates say no.
    /// </summary>
    private static PlanCacheKey? ModuleBodyKey(SimulatedDbConnection connection, Schemas.SchemaObject module, string bodyText) =>
        PlanCacheKeyFor(connection, bodyText, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\u0001{module.ObjectId}"));

    /// <summary>
    /// Files <paramref name="body"/>'s statement plans under <paramref name="key"/>,
    /// so a statement that ran there before replays its plan: a procedure's,
    /// trigger's, function's or dynamic batch's, keyed by
    /// <see cref="ModuleBodyKey"/> or <see cref="DynamicBatchKey"/> and taken
    /// once the body's settings and database are in place.
    /// </summary>
    private void AttachStatementPlans(BatchContext body, PlanCacheKey? key)
    {
        if (key is not { } attached)
            return;
        body.PlanCacheKey = attached;
        body.StatementPlans = this.statementPlanSets.TryGetValue(attached, out var plans) ? plans : null;
    }

    /// <summary>
    /// <paramref name="text"/>'s key under the session's current settings, or
    /// null where caching can't apply: no current database, a session outside
    /// the default READ COMMITTED, one of the options a parse settles, or a
    /// database whose admission a parse checks (see
    /// <see cref="DatabaseAdmissionRestricted"/>).
    /// </summary>
    private static PlanCacheKey? PlanCacheKeyFor(SimulatedDbConnection connection, string text, string signature) =>
        connection is { CurrentDatabase: { } currentDb }
            && connection.SessionIsolationLevel == System.Data.IsolationLevel.ReadCommitted
            && !connection.NoBrowseTable
            // A replayed plan opens no implicit transaction and runs under
            // NOEXEC / PARSEONLY / FMTONLY, each of which a parse settles.
            // SET ROWCOUNT refuses a NEXT VALUE FOR while parsing.
            && connection.RowCountLimit == 0
            && !connection.ImplicitTransactions && !connection.NoExec && connection.Showplan == ShowplanMode.None && !connection.ParseOnly && !connection.FmtOnly
            // A replay reports no STATISTICS IO / TIME, and a compile that
            // reports its time has to run.
            && !connection.StatisticsIo && !connection.StatisticsTime
            && !connection.Simulation.DatabaseAdmissionRestricted
                ? new PlanCacheKey(text, currentDb.Name, connection.Security.EffectiveDefaultSchemaName(currentDb), signature, connection.QuotedIdentifiers, connection.DateTextSettings, connection.AnsiNulls, connection.ConcatNullYieldsNull)
                : null;

    private static string? BuildPlanCacheParameterSignature(SimulatedDbCommand command)
    {
        var parameters = command.Parameters;
        if (parameters.Count == 0)
            return "";
        // A table-valued parameter carries session-scoped data the cache
        // doesn't model.
        for (var i = 0; i < parameters.Count; i++)
        {
            if (TableValuedParameterBinding.CarriesTable(parameters[i]))
                return null;
        }
        try
        {
            var declaration = command.ParameterDeclaration ?? SqlClientParameterDeclaration(parameters);
            return command.Connection is { Simulation.DeclaresColumnEncryption: true }
                ? declaration + EncryptionSignature(parameters.Cast<SimulatedDbParameter>().Select(static parameter => (parameter.ParameterName, parameter.Bound?.Type)))
                : declaration;
        }
        catch (ArgumentException)
        {
            // A value of no DbType has no declaration to key by.
            return null;
        }
    }

    /// <summary>
    /// Which of a batch's parameters came as ciphertext, and of what, which
    /// their declarations don't say: a plan of theirs isn't one of the plain
    /// ones'. Empty for none.
    /// </summary>
    private static string EncryptionSignature(IEnumerable<(string Name, SqlType? Type)> parameters) =>
        string.Concat(parameters.Where(static parameter => parameter.Type is EncryptedSqlType).Select(static parameter => $"\0{parameter.Name} {parameter.Type}"));

    /// <summary>
    /// What a replayed statement gives back as it ends — the reads it counted,
    /// the LOB epoch and statement snapshot it announced — which a statement
    /// whose rows went out as its client read them gives back after its last.
    /// </summary>
    private static void EndReplayedStatement(SimulatedDbConnection connection, IoStatistics? queryStoreIo, bool announcedReader)
    {
        if (queryStoreIo is not null)
            connection.StatementIo = null;
        if (announcedReader)
        {
            LobReclamation.Leave(connection.Session);
            LeaveSnapshot(connection.Session, long.MaxValue);
        }
    }

    /// <summary>
    /// Lets go of the snapshot a statement read at, or a condition, leaving
    /// the session registered at <paramref name="enclosing"/>, the one of the
    /// statement it is nested in.
    /// </summary>
    private static void LeaveSnapshot(SessionToken session, long enclosing)
    {
        if (Volatile.Read(ref session.StatementSnapshotXid) != enclosing)
            Volatile.Write(ref session.StatementSnapshotXid, enclosing);
    }

    /// <summary>
    /// Replays a cached batch's <see cref="Selection"/> sequence against a fresh
    /// <see cref="BatchContext"/> for the incoming command, mirroring the
    /// <see cref="RunSelectStatement"/> for outcome
    /// shape (result-set vs assignment-only NonQuery) and for
    /// <see cref="SimulatedDbConnection.LastStatementRowCount"/>
    /// maintenance. Bypasses tokenization and parsing entirely.
    /// </summary>
    /// <remarks>
    /// The first statement's schema locks can wait out a definition change
    /// that leaves the plans stale; the replay then stops having run nothing
    /// and says so through <paramref name="stale"/>, for the caller to parse
    /// the batch instead.
    /// </remarks>
    private static IEnumerable<SimulatedStatementOutcome> ReplayCachedSelections(SimulatedDbCommand command, PlanCacheEntry entry, System.Runtime.CompilerServices.StrongBox<bool> stale)
    {
        var batch = new BatchContext(command)
        {
            CachedPlanOrigin = CachedPlanOrigin.ClientBatch,
            CachedPlanDatabase = command.Connection?.CurrentDatabase,
            CachedPlanMemo = entry.DmvPlan,
        };
        // A command with parameters runs in a scope of its own, as it does parsed.
        var adHocScope = command.ScopeTempTablesToBatch || command.Parameters.Count > 0;
        IdentityScope? identityScope = adHocScope ? IdentityScope.Enter(batch.Connection) : null;
        var enteredCallerLevels = batch.Connection.ExecutesqlCallerLevels;
        batch.Connection.ExecutesqlCallerLevels = adHocScope ? 2 : 0;
        try
        {
            var connection = batch.Connection;
            SimulatedSqlException? endedBy = null;
            for (var statement = 0; statement < entry.Plans.Length; statement++)
            {
                if (statement > 0 && command.YieldsBetweenStatements)
                    yield return new SimulatedStatementBoundary();
                var selection = entry.Plans[statement];
                // Replay bypasses the dispatch loop, so each statement stamps
                // the per-statement frame the loop's top-of-iteration would.
                // Without the clock a replayed GETDATE() reads
                // default(DateTime) rather than now; without the per-statement
                // clears a second statement would read the first's frozen
                // RAND() draw and cached subquery results, and count no use of
                // an index the first had used. StartLine mirrors the
                // single-statement dispatch value for ERROR_LINE parity.
                batch.CurrentStatement.BeginExecution();
                batch.CurrentStatement.DispatchSerial++;
                batch.CurrentStatement.StartLine = entry.Spans[statement].Line;
                if (batch.Connection.NestingLevel == 0)
                {
                    batch.Connection.Session.StatementStartIndex = entry.Spans[statement].Start;
                    Volatile.Write(ref batch.Connection.Session.StatementTransactionId, 0);
                }
                batch.CurrentStatement.ComputedUniqueKeys = null;
                batch.CurrentStatement.NullEliminated = false;
                batch.CurrentStatement.OwesOverflowNotice = batch.CurrentStatement.OwesDivideByZeroNotice = batch.CurrentStatement.OwesInvalidOperationNotice = false;
                batch.RcsiStatementSnapshotXid = null;
                batch.BumpRowStamp();
                // Query Store times a replayed statement as the dispatch loop
                // does a parsed one, from before the steps its parse took.
                var queryStore = BeginQueryStoreCapture(batch, io: null);
                var queryStoreIo = queryStore is not null ? connection.StatementIo = new IoStatistics() : null;
                var rowSecurityMarks = connection.RowSecurityMarks;
                // The parse this replay skips took these locks and made these
                // checks; the replaying session takes and makes them now, and
                // gives back the statement-scoped locks when the statement
                // ends — when the consumer moves past it, as in the dispatch
                // loop, or in the finally below. A lock wait or check that
                // fails ends the statement as it ended the parse, with no
                // result set sent.
                SimulatedSqlException? refused = null;
                var current = true;
                try
                {
                    current = batch.TakeReplayedLocks(entry.Locks[statement], statement == 0 ? entry.SchemaVersionAtParse : null);
                }
                catch (SimulatedSqlException error)
                {
                    refused = error;
                }
                if (refused is null && statement == 0 && (!current || Volatile.Read(ref connection.Simulation.SchemaVersion) != entry.SchemaVersionAtParse))
                {
                    batch.ReleaseStatementSchemaLocks();
                    EndReplayedStatement(connection, queryStoreIo, announcedReader: false);
                    stale.Value = true;
                    yield break;
                }
                // The cached plan is shared across principals; re-run the
                // SELECT permission check against the replaying session's
                // current principal.
                if (refused is null)
                {
                    try
                    {
                        PermissionEnforcement.CheckReadSources(batch, selection.ReferencedSecurables, selection.ReadColumnsByObject);
                    }
                    catch (SimulatedSqlException error)
                    {
                        refused = error;
                    }
                }
                batch.CurrentStatement.SendsRows = selection.IntoTarget is null && !selection.IsAssignmentOnly;
                batch.CurrentStatement.ReadsOrWritesRows = true;
                batch.CurrentStatement.OnlyAssigns = selection is { IsAssignmentOnly: true, BranchFromSources: [] };
                // As in the dispatch loop, rows before a failing one go out
                // ahead of its error (see EndedByError).
                SimulatedSqlResultSet? executed = null;
                var cutShort = refused;
                int rowCount;
                // As the dispatch loop's statements do (see LobReclamation).
                var announcedReader = connection.Simulation.LobReclamation.Enter(connection.Session);
                // A result larger than real gets ahead of its client goes out
                // as the client reads it, as the dispatch loop sends one.
                ResultStream? stream = null;
                try
                {
                    if (refused is not null)
                        throw refused;
                    // Groups are assigned from as the plan runs, so it has to know how.
                    var assigned = selection.IsAssignmentOnly ? selection.AssignmentsAtEnd(batch) : null;
                    executed = DataMasking.ForClient(selection.Execute(batch), selection.ColumnMasks, batch).WithRowCountLimit(connection.RowCountLimit);
                    if (batch.StreamsResultRows && !selection.IsAssignmentOnly)
                        stream = executed.BeginStreaming(batch.CurrentStatement, batch.Connection);
                    rowCount = stream is not null ? 0 : assigned is not null ? executed.AssignLastRow(assigned, batch) : selection.IsAssignmentOnly ? executed.DrainRows() : executed.MaterializeRows();
                    if (selection.CountsForClauseSourceRows)
                    {
                        if (stream is null)
                            rowCount = executed.ReportedRowCount = batch.CurrentStatement.ForClauseSourceRows;
                        else
                            stream.CountsForClauseSourceRows = true;
                    }
                    if (stream is null && queryStore is { } capture)
                        EndQueryStoreCapture(batch, capture, queryStoreIo, entry.Spans[statement].Start, entry.Spans[statement].End, 0, rowCount);
                }
                catch (SimulatedSqlException error) when (!selection.IsAssignmentOnly)
                {
                    if (queryStore is { } capture)
                        EndQueryStoreCapture(batch, capture, queryStoreIo, entry.Spans[statement].Start, entry.Spans[statement].End, error.IsAttention ? (byte)3 : (byte)4, 0);
                    cutShort = error;
                    rowCount = 0;
                    if (refused is null)
                    {
                        executed ??= new SimulatedSqlResultSet(selection.Schema, selection.ColumnNames, new List<byte[]>())
                        {
                            ColumnNullability = selection.ColumnNullability,
                            ColumnReportsNumeric = selection.ColumnReportsNumeric,
                            ColumnAliasTypes = selection.ColumnAliasTypes,
                            ColumnIdentitySources = selection.ColumnIdentitySources,
                            ColumnWireFlags = selection.ColumnWireFlags,
                            LegacyLobTables = selection.LegacyLobTables,
                            HiddenColumnCount = selection.HiddenColumnCount,
                            Browse = selection.Browse,
                            OrderColumns = selection.OrderColumns,
                            ColumnMasks = selection.ColumnMasks,
                        };
                        executed.EndedByError = true;
                        executed.ErrorCaught = CaughtByTryFrame(batch, error);
                    }
                }
                finally
                {
                    if (stream is null)
                        EndReplayedStatement(connection, queryStoreIo, announcedReader);
                }
                if (stream is null)
                    connection.LastStatementRowCount = rowCount;
                var replayed = selection.IsAssignmentOnly
                    ? new SimulatedNonQuery(rowCount, countsRowsReturned: true)
                    : (SimulatedStatementOutcome?)executed;
                // Replay bypasses the dispatch loop, so it stamps the NOCOUNT
                // suppression and the TEXTSIZE the loop's post-statement
                // walk would have.
                _ = replayed?.CountSuppressed = connection.NoCount;
                if (connection.TextSize >= 0 && replayed is SimulatedQueryResult query)
                    query.ClientTextSize = connection.TextSize;
                foreach (var message in DrainPendingMessages(connection))
                    yield return message;
                if (stream is null)
                {
                    if (replayed is not null)
                        yield return replayed;
                }
                else
                {
                    var finished = false;
                    try
                    {
                        stream.Suspend(batch);
                        // A streaming result is one the statement executed.
                        yield return replayed!;
                        while (true)
                        {
                            stream.Resume(batch);
                            stream.Produce();
                            if (stream.Complete)
                                break;
                            stream.Suspend(batch);
                            yield return ResultStream.Marker;
                        }
                        finished = true;
                    }
                    finally
                    {
                        if (!finished)
                        {
                            stream.Resume(batch);
                            stream.Abandon();
                        }
                        EndReplayedStatement(connection, queryStoreIo, announcedReader);
                    }
                    rowCount = stream.Error is null ? stream.StatementRowCount(batch) : 0;
                    connection.LastStatementRowCount = rowCount;
                    if (stream.Error is { } streamed)
                    {
                        cutShort = streamed;
                        executed!.EndedByError = true;
                        executed.ErrorCaught = CaughtByTryFrame(batch, streamed);
                    }
                    if (queryStore is { } streamedCapture)
                        EndQueryStoreCapture(batch, streamedCapture, queryStoreIo, entry.Spans[statement].Start, entry.Spans[statement].End, cutShort is null ? (byte)0 : cutShort.IsAttention ? (byte)3 : (byte)4, rowCount);
                    // The advance that ran the statement to its end returns
                    // here, before anything its ending sends.
                    yield return ResultStream.Marker;
                }
                if (cutShort is not null)
                {
                    // Settled and sent as the dispatch loop settles and sends
                    // a parsed statement's error: the batch carries on past
                    // one that ends only its statement, stops at one that ends
                    // the batch, and propagates any other.
                    var settled = SettleReplayedError(batch, cutShort, rowSecurityMarks);
                    batch.BatchAborted = EndsBatch(settled);
                    if (batch.BatchAborted)
                        endedBy = settled;
                    if (!batch.BatchAborted && !IsStatementTerminating(settled))
                        ExceptionDispatchInfo.Throw(settled);
                    connection.LastErrorNumber = settled.AtAtErrorNumber;
                    var errorOutcome = new SimulatedErrorOutcome(settled);
                    if (connection.FramesEveryStatement)
                    {
                        errorOutcome.DoneKind = batch.BatchAborted ? StatementDoneKind.Batch : StatementDoneKind.Select;
                        errorOutcome.TransactionEventMark = connection.TransactionEventsRecorded;
                    }
                    yield return errorOutcome;
                    if (settled.FollowingMessage is { } following)
                        yield return new SimulatedInfoOutcome(following, followsRows: true);
                    if (IsStatementTerminationNoticed(batch, settled))
                        yield return new SimulatedInfoOutcome(SimulatedSqlException.StatementTerminatedMessage(batch, settled), followsRows: true);
                    batch.ReleaseStatementSchemaLocks();
                    if (batch.BatchAborted)
                        break;
                    continue;
                }
                // A statement that succeeded clears @@ERROR, as the dispatch
                // loop's does.
                connection.LastErrorNumber = 0;
                if (batch.CurrentStatement.OwesIgnoredDuplicateNotice)
                    yield return IgnoredDuplicateNotice(batch);
                if (batch.CurrentStatement.NullEliminated && connection.AnsiWarnings)
                    yield return NullEliminatedWarning(batch);
                if (batch.CurrentStatement.OwesArithmeticNotice)
                {
                    foreach (var notice in ArithmeticNotices(batch))
                        yield return notice;
                }
                batch.ReleaseStatementSchemaLocks();
            }

            if (WriteBackOutputParameters(batch, endedBy) is { } unreturned)
                yield return new SimulatedErrorOutcome(unreturned);
        }
        finally
        {
            batch.Connection.ExecutesqlCallerLevels = enteredCallerLevels;
            identityScope?.Exit(IdentityScopeKind.Procedure);
            batch.ReleaseStatementSchemaLocks();
            // Whatever a consumer that stopped early left unread goes with it.
            batch.Connection.PendingMessages.Clear();
        }
    }
}
