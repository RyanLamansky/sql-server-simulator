using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Per-statement scratch. One <see cref="StatementContext"/> instance is
/// allocated per batch (stored on <see cref="BatchContext.CurrentStatement"/>)
/// and overwritten in place by the dispatch loop at the top of each
/// statement iteration. Late-bound expressions
/// (<see cref="Expressions.CurrentTimeFunction"/>) read through
/// <see cref="RuntimeContext.Batch"/>'s <see cref="BatchContext.CurrentStatement"/>
/// at runtime so a parsed expression reused across batches (e.g. a column
/// default's <c>getutcdate()</c>) resolves against the *executing*
/// statement's frame rather than a long-frozen capture.
/// </summary>
/// <remarks>
/// Statement-scoped concerns (a <c>TRY ... CATCH</c> error slot, an EXEC
/// return-value slot, nested statement frames for stored-proc calls) land
/// here without needing to invent a new scope.
/// </remarks>
internal sealed class StatementContext
{
    /// <summary>
    /// Per-statement-execution values for expressions that freeze once per
    /// statement execution — the <c>RAND()</c> call-site family — keyed by
    /// expression instance (reference identity). Cleared by the dispatch loop
    /// at the top of each statement iteration alongside the
    /// <see cref="UtcNow"/> refresh, so a re-executed statement (WHILE-loop
    /// body, plan-cache replay under a fresh batch) draws fresh values while
    /// every call within one execution reuses its call site's value. Lives
    /// here — not on the expression — because a plan-cached <c>Selection</c>
    /// shares its tree across command executions.
    /// </summary>
    public Dictionary<Expression, Storage.SqlValue>? StatementScopedValues;

    /// <summary>
    /// Per-statement results of subquery plans that proved outer-independent on
    /// their first execution, keyed by the consuming expression instance
    /// (reference identity); see <see cref="UncorrelatedSubqueryCache"/> for the
    /// entry shapes and the sentinel that marks a site as needing per-row
    /// execution. A deferred FROM source's materialized rows share it, keyed by
    /// the source's plan (<c>Selection.StatementMaterializedRows</c>). Cleared by the dispatch loop at the top of each statement
    /// iteration alongside the <see cref="UtcNow"/> refresh — the statement is
    /// the scope over which the data a subquery reads is fixed. Lives here —
    /// not on the expression — because a plan-cached <c>Selection</c> shares its
    /// tree across concurrent command executions.
    /// </summary>
    public Dictionary<object, object>? SubqueryResults;

    /// <summary>
    /// Per equality conjunct narrowing a materialized FROM source, the hash
    /// over that source's rows its later executions look up
    /// (<c>Selection.TryNarrowByEqualityIndex</c>). Cleared with
    /// <see cref="SubqueryResults"/>, whose materialized rows it indexes.
    /// </summary>
    public Dictionary<BooleanExpression, Selection.MaterializedEqualityIndex>? MaterializedEqualityIndexes;

    /// <summary>
    /// Per <c>IN</c> list of literals and variables, its values hashed once a
    /// few rows have asked (<see cref="BooleanExpression.InListProbe"/>).
    /// Several threads of a parallel read ask at once. A list in a variable's
    /// own assignment, whose values the rows change, has none.
    /// </summary>
    public ConcurrentDictionary<BooleanExpression, BooleanExpression.InListProbe>? InListProbes;

    /// <summary>What each variable the statement's rows have assigned held before the first did; null while none has.</summary>
    private List<(VariableSlot Slot, SqlValue Value)>? startValues;

    /// <summary>Whether a row of the statement has assigned a variable, without which each holds what it did.</summary>
    public bool HasAssigned => this.startValues is not null;

    /// <summary>Keeps what <paramref name="slot"/> holds, a row being about to assign it, for the statement's other readers (<see cref="RuntimeContext.RunningVariables"/>).</summary>
    public void NoteAssigning(VariableSlot slot)
    {
        if (this.StartValueOf(slot) is null)
            (this.startValues ??= []).Add((slot, slot.Value));
    }

    /// <summary>What <paramref name="slot"/> held as the statement began, or null where no row has assigned it.</summary>
    public SqlValue? StartValueOf(VariableSlot slot)
    {
        if (this.startValues is not { } held)
            return null;
        foreach (var (assigned, value) in held)
        {
            if (ReferenceEquals(assigned, slot))
                return value;
        }
        return null;
    }

    /// <summary>
    /// What <paramref name="slot"/> held as the statement began, which is what
    /// a <c>sql:variable</c> reads wherever its method stands (probed
    /// 2026-12-30 against SQL Server 2025).
    /// </summary>
    public SqlValue AsBegan(VariableSlot slot) => this.StartValueOf(slot) ?? slot.Value;

    /// <summary>Leaves the variables as the statement's last row did, for whatever runs next.</summary>
    public void EndAssigning() => this.startValues = null;

    /// <summary>
    /// Per base-table source a correlated plan scans once per outer row, its
    /// rows bucketed by a column its equality conjunct pins
    /// (<c>Selection.TryReadCorrelatedPartition</c>). Cleared with
    /// <see cref="SubqueryResults"/>, as the statement is the scope over which
    /// the rows it read stand.
    /// </summary>
    public Dictionary<FromSource, Selection.CorrelatedScanPartition>? CorrelatedScanPartitions;

    /// <summary>
    /// The values this statement has drawn, in draw order, from each sequence
    /// its <c>NEXT VALUE FOR … OVER (ORDER BY …)</c> references read: the row
    /// ranked k takes the k-th, so the draws follow the <c>OVER</c> ordering
    /// whatever order the rows are projected in. Keyed by sequence because
    /// every reference to one sequence in a statement writes the same
    /// <c>OVER</c> (Msg 11727). Cleared with the statement's other per-run
    /// caches.
    /// </summary>
    public Dictionary<Schemas.Sequence, List<Storage.SqlValue>>? OrderedSequenceDraws;

    /// <summary>
    /// The symmetric keys this run's <c>DECRYPTBYKEYAUTOCERT</c> calls have
    /// opened. Real keeps such a key open for the rest of the statement, so a
    /// later call decrypts with it whatever certificate and password it names,
    /// while the next statement starts without it (probed 2026-10-15 against
    /// SQL Server 2025). Cleared with the statement's other per-run caches.
    /// </summary>
    public List<Schemas.SymmetricKey>? AutoOpenedKeys;

    /// <summary>
    /// The heap addresses of the rows this statement's scans and seeks have
    /// handed out, while something in it reads a <see cref="RowLocator"/>;
    /// null otherwise, which is what keeps every producer's per-row cost at
    /// one hoisted null test. Installed by a plan whose query reads a locator
    /// as its execution starts (<see cref="Selection.InstallsRowAddresses"/>)
    /// and by <see cref="Selection.ExecuteWithRowAddresses"/>; cleared with the
    /// statement's other per-run caches.
    /// </summary>
    public RowAddressMap? RowAddresses;

    /// <summary>
    /// For a write through a body numbering its rows or joining them, the row
    /// it yielded for each base row judged, by the base row's decoded values:
    /// what <c>DELETED</c> and a <c>MERGE</c>'s clauses read of a column the
    /// base row alone can't compute. Null for any other statement.
    /// </summary>
    public Dictionary<SqlValue[], SqlValue[]>? YieldedRows;

    /// <summary>
    /// Existing rows' key tuples for each unique index or constraint whose key
    /// names a <em>non-persisted computed</em> column, keyed by the index /
    /// constraint instance (reference identity). Such a key can't be seeked —
    /// the per-<c>Heap</c> seek cache indexes stored bytes and the value has no
    /// storage slot — so the set is built from one scan and probed per row,
    /// which is what keeps a multi-row INSERT linear rather than re-scanning
    /// the table for every row. Cleared by the dispatch loop at the top of each
    /// statement iteration: the statement is the span over which the caller
    /// owns every write to the heap, and each row it admits is added here as it
    /// goes.
    /// </summary>
    public Dictionary<object, ComputedKeySet>? ComputedUniqueKeys;

    /// <summary>
    /// How many rows the FOR JSON / FOR XML clause that finished last
    /// serialized, which a SELECT statement streaming its document reports as
    /// its row count (see <see cref="Selection.CountsForClauseSourceRows"/>).
    /// </summary>
    public int ForClauseSourceRows;

    /// <summary>The <c>SET ROWCOUNT</c> limit a statement's own FOR JSON / FOR XML document takes as it starts reading its rows, 0 for none.</summary>
    public long ForClauseRowLimit;

    /// <summary>
    /// Fully-drained catalog-view rows, keyed by the view and the database it
    /// was scoped to (both by reference identity), so every later read of the
    /// same view within the statement is served from here rather than
    /// regenerating it. The scope is the statement because that is the span
    /// over which a metadata view's content is fixed: DDL runs as its own
    /// statement, and the session identity the visibility filter reads can't
    /// change mid-statement either.
    /// <para>
    /// This is what makes a correlated body affordable. A <c>CROSS APPLY</c>
    /// or scalar subquery that reads a catalog view re-executes its plan per
    /// outer row — correctly, since it is correlated — but the view inside it
    /// is not correlated, and regenerating it each time is the whole cost:
    /// <c>sys.columns</c> over a 300-table database takes ~10 ms to project,
    /// which over 4,300 outer rows is 45 seconds of repeated identical work.
    /// </para>
    /// <para>
    /// Only populated once a sequence is drained to completion, so a
    /// <c>TOP 1</c> read still streams and stops early instead of paying to
    /// materialize the whole view. Cleared by the dispatch loop at the top of
    /// each statement iteration alongside <see cref="UtcNow"/>. Lives here —
    /// not on the view — because a <see cref="Schemas.CatalogView"/> is
    /// registered process-wide and shared by every concurrent session.
    /// </para>
    /// </summary>
    public Dictionary<(Schemas.CatalogView View, Database Database), byte[][]>? CatalogViewRows;

    /// <summary>
    /// What each plan or SQL handle named as the statement's run first looked
    /// one up (<see cref="Simulation.HandleIndexFor"/>); cleared per run.
    /// </summary>
    public HandleIndex? HandleIndex;

    /// <summary>
    /// The rows each user database's catalog base tables hold for what its
    /// user made, counted once per run for the system tables' rowsets
    /// (<c>BuiltInResources.UserCatalogRows</c>); cleared with the statement's
    /// other per-run caches.
    /// </summary>
    public Dictionary<Database, long[]>? UserCatalogRowCounts;

#if DEBUG
    /// <summary>
    /// The cached catalog rowsets this statement has already checked against a
    /// fresh generation (<see cref="Schemas.CatalogRowCache"/>), so the Debug
    /// audit runs once per rowset per statement rather than once per read.
    /// </summary>
    public HashSet<Schemas.CatalogRowSet>? AuditedCatalogRowSets;
#endif

    /// <summary>
    /// UTC timestamp captured at the top of each top-level statement and
    /// consumed by the current-time scalar functions (<c>GETDATE</c>,
    /// <c>GETUTCDATE</c>, <c>SYSDATETIME</c>, <c>SYSUTCDATETIME</c>,
    /// <c>SYSDATETIMEOFFSET</c>, <c>CURRENT_TIMESTAMP</c>). Real SQL Server
    /// freezes these within a statement (probe-confirmed 2026-05-09 — two
    /// <c>SYSDATETIME()</c> calls in one SELECT return identical values to
    /// the 7th decimal digit; an UPDATE that stamps every row with
    /// <c>SYSDATETIME()</c> writes the same value into all rows). The
    /// simulator follows by capturing once per statement and serving every
    /// call within that statement from the same snapshot. The simulator
    /// does no local-time conversion: per the Azure SQL Database default,
    /// local-time-returning variants (<c>GETDATE</c> / <c>SYSDATETIME</c> /
    /// <c>CURRENT_TIMESTAMP</c>) and UTC-returning variants share this
    /// single UTC instant, and <c>SYSDATETIMEOFFSET</c> reports a
    /// <c>+00:00</c> offset.
    /// <para>
    /// Seeded at construction rather than left at <see cref="DateTime"/>'s
    /// default: a body batch that never reaches the dispatch loop (a view or
    /// inline-TVF body, which is parsed and executed directly) would otherwise
    /// serve <c>0001-01-01</c> to every current-time call — a value outside
    /// legacy <c>datetime</c>'s range, so <c>GETDATE()</c> raised Msg 242
    /// instead of returning a time. Such bodies overwrite this with the
    /// referencing statement's own freeze via
    /// <see cref="BatchContext.AdoptStatementFreezeFrom"/>; the seed is the
    /// floor for any batch that inherits nothing.
    /// </para>
    /// </summary>
    public DateTime UtcNow = DateTime.UtcNow;

    /// <summary>
    /// The statement's <c>WITH CHANGE_TRACKING_CONTEXT (…)</c> value, which
    /// every change-tracked row it writes carries; null without the clause.
    /// A trigger's statements run in their own frame, so they don't inherit it.
    /// </summary>
    public byte[]? ChangeTrackingContext;

    /// <summary>
    /// The id of the autocommit transaction this statement runs in when the
    /// session has no user transaction, drawn from the server-wide counter on
    /// first read and 0 until then; cleared alongside the <see cref="UtcNow"/>
    /// refresh, so each autocommit statement reports an id of its own.
    /// </summary>
    public long AutocommitTransactionId;

    /// <summary>
    /// 1-based line within the batch where this statement started (taken
    /// from <see cref="Token.LineNumber"/> of the leading token at dispatch
    /// time). Used as the default for <c>ERROR_LINE()</c> when an error fires
    /// inside this statement: the exception itself doesn't carry a line so
    /// the statement-start line is the closest approximation available.
    /// </summary>
    public int StartLine;

    /// <summary>
    /// <see cref="BatchContext.CountedStatementLine"/> as this statement began:
    /// the line real reports an <c>OPEN</c> or <c>FETCH</c> of a missing cursor
    /// or an unallocated cursor variable at (probed 2026-09-29 against SQL
    /// Server 2025).
    /// </summary>
    public int PriorStatementLine;

    /// <summary>
    /// Per table — and apart from it, per nonclustered index whose keys it
    /// locks — the row and key locks this statement has taken there, which
    /// is what real's lock escalation counts: a statement, not a transaction,
    /// crossing the threshold escalates (probed 2026-09-28 against SQL Server
    /// 2025 — two SERIALIZABLE reads of 4 000 keys each in one transaction
    /// keep all 8 001 key locks). Cleared by the dispatch loop at the top of
    /// each statement iteration.
    /// </summary>
    public Dictionary<object, LockEscalationTally>? LockTallies;

    /// <summary>Set by a bulk load, whose locks real never escalates (probed 2026-12-26 against SQL Server 2025: a load of 12,000 rows kept its table IX).</summary>
    public bool KeepsRowLocks;

    /// <summary>
    /// Tables this statement escalated outside a transaction, with the table
    /// mode taken — inside one the transaction records it, since the lock
    /// outlives the statement there.
    /// </summary>
    public Dictionary<Storage.HeapTable, Storage.LockMode>? EscalatedTables;

    /// <summary>
    /// Tables whose whole key space a SERIALIZABLE read of this statement has
    /// locked, each with the mode, so a source read again and again — a
    /// correlated subquery's, parsed anew each time — doesn't walk it again
    /// (<see cref="BatchContext.EnsureSerializableTableLock"/>).
    /// </summary>
    public HashSet<(Storage.HeapTable, Storage.LockMode)>? WholeFences;

    /// <summary>The table this write finds its row in by the least or greatest value of a column (<see cref="Selection.FindsByOwnKeyEnd"/>), whose other read of it is then for update.</summary>
    public Storage.HeapTable? KeyEndRead;

    /// <summary>
    /// Set once an <c>IGNORE_DUP_KEY</c> index or constraint has made this
    /// statement skip a duplicate row: real sends one class-0 Msg 3604 however
    /// many it skipped, behind the statement's rows and what its triggers sent,
    /// and none for a statement that then fails (probed 2026-12-31 against SQL
    /// Server 2025).
    /// </summary>
    public bool OwesIgnoredDuplicateNotice;

    /// <summary>
    /// Latched once a full-text predicate in this statement has reported the
    /// words it ignored (Msg 9927), which real does once per statement however
    /// many rows the predicate evaluates.
    /// </summary>
    public bool ReportedNoiseWords;

    /// <summary>
    /// Latched when an aggregate in this statement skipped a NULL input while
    /// <c>ANSI_WARNINGS</c> was on. Real then sends Msg 8153 once, after the
    /// statement's rows (probed 2026-09-23), so the dispatch loop reads this
    /// only once the statement's outcomes have been yielded.
    /// </summary>
    public bool NullEliminated;

    /// <summary>
    /// Set as the statement parses where its errors go out around its rows
    /// (<see cref="ErrorsBehind"/>), which it then sends as it ends rather than
    /// as its client reads them.
    /// </summary>
    public bool SendsWhole;

    /// <summary>Errors the statement sends ahead of what it produces without failing.</summary>
    public List<SimulatedSqlException>? ErrorsAhead;

    /// <summary>Errors the statement sends behind its rows without failing.</summary>
    public List<SimulatedSqlException>? ErrorsBehind;

    /// <summary>What <c>@@ERROR</c> reads after the statement, which succeeds all the same; 0 as after any other.</summary>
    public int ErrorLeft;

    /// <summary>
    /// The class-0 notices an absorbed arithmetic fault owes this statement
    /// (<see cref="BatchContext.AbsorbsArithmeticFault"/>) — Msg 3606 for an
    /// overflow, 3607 for a division by zero, each once. Real sends them after
    /// the statement's rows, as it does Msg 8153, and always 3606 first
    /// whichever fault came first (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    public bool OwesOverflowNotice, OwesDivideByZeroNotice, OwesInvalidOperationNotice;

    /// <summary>Whether any of the three is owed.</summary>
    public bool OwesArithmeticNotice => this.OwesOverflowNotice || this.OwesDivideByZeroNotice || this.OwesInvalidOperationNotice;

    /// <summary>
    /// Takes on what the statement of a view's or function's body owes, which
    /// real merges into the one reading it: an aggregate in a view warns of the
    /// NULL it skipped as one written in the query does (probed 2027-01-01
    /// against SQL Server 2025).
    /// </summary>
    public void TakeNoticesOf(StatementContext body)
    {
        this.NullEliminated |= body.NullEliminated;
        this.OwesOverflowNotice |= body.OwesOverflowNotice;
        this.OwesDivideByZeroNotice |= body.OwesDivideByZeroNotice;
        this.OwesInvalidOperationNotice |= body.OwesInvalidOperationNotice;
    }

    /// <summary>
    /// Set by a statement that writes rows — <c>INSERT</c>, <c>UPDATE</c>,
    /// <c>DELETE</c>, <c>MERGE</c>, <c>SELECT … INTO</c>, and the rewrite
    /// <c>ALTER TABLE … ALTER COLUMN</c> runs — once it begins executing.
    /// An execution error it then ends with is followed by Msg 3621
    /// (see <c>Simulation.IsStatementTerminationNoticed</c>).
    /// </summary>
    public bool WritesRows;

    /// <summary>
    /// Set beside <see cref="WritesRows"/> by a write that counts no rows —
    /// the rewrite <c>ALTER TABLE … ALTER COLUMN</c> runs, and the
    /// conversation statements but <c>RECEIVE</c>: one a <c>TRY</c> catches
    /// leaves the statement's DONE without a count (probed 2026-10-19 and
    /// 2026-10-20 against SQL Server 2025).
    /// </summary>
    public bool CountsNoRows;

    /// <summary>
    /// Set by <c>WRITETEXT</c> and <c>UPDATETEXT</c> once they reach their
    /// pointer's value: an error after that — the value, an offset, the copy
    /// form's source, the bulk form's data — aborts as under
    /// <c>XACT_ABORT</c> and is followed by Msg 3621 at line 1, and one a
    /// <c>TRY</c> catches leaves the statement's DONE without a count (probed
    /// 2026-10-07 against SQL Server 2025).
    /// </summary>
    public bool WritesText;

    /// <summary>
    /// The kind real names in this statement's own DONE token
    /// (<see cref="StatementDoneKind"/>), read off its leading tokens when it
    /// starts and refined by a parser that learns more — a <c>DECLARE</c>'s
    /// initializer, a <c>SET</c>'s option, a <c>RETURN</c>'s value.
    /// </summary>
    public ushort DoneKind;

    /// <summary>
    /// The count that DONE reports, or -1 for none: 1 for a <c>SET</c> or
    /// <c>DECLARE</c> assigning a variable and a procedure's valued
    /// <c>RETURN</c>, which real counts as one row.
    /// </summary>
    public int DoneCount;

    /// <summary>
    /// The shape of the result set a row-writing statement's <c>OUTPUT</c>
    /// clause returns to the client, recorded as the clause parses; null when
    /// it has none or directs its rows <c>INTO</c> a table.
    /// </summary>
    public (SqlType[] Schema, string[] Names)? ClientOutputShape;

    /// <summary>
    /// Whether the statement reads a DML statement nested as its
    /// <c>INSERT … SELECT</c> source (composable DML), which keeps it out of
    /// the plan caches.
    /// </summary>
    public bool ReadsNestedWrite;

    /// <summary>The nested write itself, which runs whether or not the source around it reads a row.</summary>
    public DmlStatementPlan? NestedWritePlan;

    /// <summary>
    /// Set while the statement's nested write runs, which writes its rows
    /// before its source hands them on rather than as a client reads them.
    /// </summary>
    public bool RunsNestedWrite;

    /// <summary>
    /// The rows the statement's nested write sent through its <c>OUTPUT</c>,
    /// once it has run — once per execution of the statement, however often
    /// its source is read — and the identity values the session had before it
    /// and after; null until it runs.
    /// </summary>
    public (List<byte[]> Rows, IdentityValues Before, IdentityValues After)? NestedWriteRun;

    /// <summary>The nested write's trigger firings, given the outer <c>INSERT</c>'s row count once it has written.</summary>
    public List<Action<int>>? NestedWriteTriggers;

    /// <summary>
    /// What the statement's referential actions wrote of each table with a
    /// trigger to fire for it, in the order the cascade reached them.
    /// </summary>
    public List<Simulation.CascadedWrite>? Cascades;

    /// <summary>
    /// Set once a DML statement writing as it sends has sent its result set
    /// (<c>Simulation.SendAsWritten</c>), which carries the statement's count
    /// whatever ends it: a TRY frame catching its error adds no count of its
    /// own (<see cref="ClientOutputShape"/>).
    /// </summary>
    public bool SentWrittenRows;

    /// <summary>
    /// Whether this is a <c>SELECT</c> sending its rows to the client — neither
    /// assigning variables nor directing them <c>INTO</c> a table — set as it
    /// starts executing.
    /// </summary>
    public bool SendsRows;

    /// <summary>Whether this is a <c>SELECT</c> that assigns variables and reads no <c>FROM</c>, whose calls real doesn't inline, set as it starts executing.</summary>
    public bool OnlyAssigns;

    /// <summary>
    /// Set while a statement writing a table (not a table variable) runs,
    /// inside the transaction real opens for it: <c>@@TRANCOUNT</c> read
    /// there counts that one too, so an auto-commit <c>INSERT … VALUES
    /// (@@TRANCOUNT)</c> stores 2 and one under a single <c>BEGIN TRAN</c>
    /// stores 2 as well, and so does a <c>SELECT @@TRANCOUNT … INTO</c>
    /// (probed 2026-09-26 and 2026-12-27 against SQL Server 2025).
    /// </summary>
    public bool TransactedWrite;

    /// <summary>
    /// The statement's write to a linked server's table, which runs against a
    /// local stand-in and is replayed on the server once the statement's own
    /// work succeeds (<see cref="RemoteWrite.Replay"/>).
    /// </summary>
    public RemoteWrite? RemoteWrite;

    /// <summary>
    /// The alias an UPDATE or DELETE names as its target ahead of a FROM
    /// clause, so a four-part source carrying it becomes the statement's
    /// <see cref="RemoteWrite"/> rather than a read.
    /// </summary>
    public string? RemoteWriteAlias;

    /// <summary>The statement <see cref="RemoteWriteAlias"/> belongs to.</summary>
    public RemoteWriteKind RemoteWriteAliasKind;

    /// <summary>
    /// Set as the statement compiles something real opens a transaction for
    /// even when nothing is written — a FROM source other than a derived table
    /// or <c>VALUES</c>, a function or sequence object, a metadata, security
    /// or session built-in, a CLR type — which <c>XACT_STATE()</c> reads as 1
    /// while <c>@@TRANCOUNT</c> stays 0 (probed 2026-09-28 against SQL Server
    /// 2025). Published to <see cref="TransactionMark"/> once an
    /// <c>XACT_STATE()</c> call has taken one.
    /// </summary>
    public bool OpensTransaction;

    /// <summary>
    /// Set when the statement opened the session's transaction under
    /// <c>SET IMPLICIT_TRANSACTIONS ON</c>; an error real raises compiling the
    /// statement then takes the transaction back with it, since real opens it
    /// only once the statement compiled.
    /// </summary>
    public bool BeganImplicitTransaction;

    /// <summary>
    /// Set as the statement calls a user function, which opens an implicit
    /// transaction only once a query holding the call has parsed — a
    /// <c>SET</c>, a <c>DECLARE</c> initializer or a <c>SELECT</c> assigning
    /// variables with no FROM calls one outside any (probed 2026-09-28 against
    /// SQL Server 2025).
    /// </summary>
    public bool CallsUserFunction;

    /// <summary>
    /// The mark the statement's <c>XACT_STATE()</c> calls read, allocated by
    /// the first of them, so a mark met later in the statement's text — the
    /// FROM clause after the select list — still reaches them, and a cursor
    /// or a cached plan re-running the expression reads what its own
    /// statement compiled.
    /// </summary>
    public StatementTransactionMark? TransactionMark;

    /// <summary>Records one of the constructs <see cref="OpensTransaction"/> lists.</summary>
    public void MarkOpensTransaction()
    {
        this.OpensTransaction = true;
        if (this.TransactionMark is { } mark)
            mark.Opens = true;
    }

    /// <summary>The mark an <c>XACT_STATE()</c> call reads, shared by the statement's calls.</summary>
    public StatementTransactionMark TakeTransactionMark() => this.TransactionMark ??= new() { Opens = this.OpensTransaction };

    private Dictionary<Expression, long>? chunkSets;

    /// <summary>The number of the next text the <c>AI_GENERATE_CHUNKS</c> call reading <paramref name="source"/> cuts in the statement, from 1.</summary>
    public long NextChunkSet(Expression source)
    {
        this.chunkSets ??= [];
        return this.chunkSets[source] = this.chunkSets.GetValueOrDefault(source) + 1;
    }

    /// <summary>
    /// Set in skip mode when a FROM source names an object that doesn't exist,
    /// so the statement parsed over a placeholder. Real binds none of such a
    /// statement until it runs, so a binder error it raises defers with it.
    /// </summary>
    public bool BindsDeferredSource;

    /// <summary>The Msg 2007 notes of the module being created, held until its name is known to be free or one to replace.</summary>
    public List<SimulatedError>? ModuleNotes;

    /// <summary>The limit an <c>UPDATE</c>, <c>DELETE</c>, <c>INSERT</c> or <c>MERGE</c> set its recursive CTEs, for those of the view it writes through; null for the default.</summary>
    public RecursionLimit? WriteRecursion;

    /// <summary>
    /// Set once the statement is known to be a <c>CREATE TABLE</c>, whose
    /// binder errors a module body binding at <c>CREATE</c> leaves for the
    /// compile when the module runs, as real does (probed 2026-10-20 against
    /// SQL Server 2025).
    /// </summary>
    public bool CreatesTable;

    /// <summary>
    /// Set in skip mode when a statement whose write target doesn't exist was
    /// read to its end before raising its deferred name-resolution error, so a
    /// compile walk resumes at the statement after it rather than stopping
    /// there, as real parses the whole batch before deferring any of it.
    /// </summary>
    public bool DeferredReadToEnd;

    /// <summary>
    /// The closing phases of the object events an autocommit statement fired
    /// (<c>XeObjectEvents</c>), each its commit and its rollback, which the
    /// statement's end fires in reverse as it succeeded or failed.
    /// </summary>
    public List<(Action Commit, Action Rollback)>? ObjectEventPhases;

    /// <summary>
    /// The object accesses the statement has audited, by object and action,
    /// so a statement naming an object twice writes one record (probed
    /// 2026-10-17 against SQL Server 2025: a table joined to itself).
    /// </summary>
    public HashSet<long>? AuditedAccesses;

    /// <summary>
    /// Set by <c>OPTION (USE HINT ('DISABLE_TSQL_SCALAR_UDF_INLINING'))</c>,
    /// which keeps the statement's scalar function calls from inlining (see
    /// <see cref="InlinedScalarCalls"/>).
    /// </summary>
    public bool DisablesScalarUdfInlining;

    /// <summary>
    /// Set by <c>OPTION (RECOMPILE)</c>, which compiles the statement again
    /// every time it runs (see <see cref="InlinedScalarCalls"/>).
    /// </summary>
    public bool Recompiles;

    /// <summary>
    /// Set as the statement resolves a table variable, which real compiles
    /// again when the statement first runs, once it knows the variable's rows
    /// (see <see cref="InlinedScalarCalls"/>).
    /// </summary>
    public bool ReadsTableVariable;

    /// <summary>
    /// Set as the statement resolves a permanent table or view, and as it
    /// resolves a <c>#temp</c> table or a table variable; read through
    /// <see cref="FoldsConstantsAtCompile"/>.
    /// </summary>
    public bool ReadsPermanentObject, ReadsTemporaryObject;

    /// <summary>
    /// Whether real compiles this statement with its batch, folding its
    /// written constants then: one naming permanent tables or views and no
    /// temporary object, whose compilation isn't deferred to run time.
    /// </summary>
    public bool FoldsConstantsAtCompile() => this.ReadsPermanentObject && !this.ReadsTemporaryObject;

    /// <summary>
    /// 0-based character offset within the batch text where this statement's
    /// leading token starts (taken from <see cref="Token.StartIndex"/> of the
    /// leading token at dispatch time). The <c>CREATE</c> / <c>ALTER</c>
    /// handlers use it as the start of the module-definition slice they store
    /// for <c>OBJECT_DEFINITION</c> / <c>sys.sql_modules</c>. Points at the
    /// verb keyword itself (any leading whitespace / comment trivia the
    /// tokenizer already skipped is not included — a documented cosmetic
    /// divergence from SQL Server, which keeps leading trivia in the stored
    /// definition).
    /// </summary>
    public int StartIndex;

    /// <summary>
    /// Set true by a statement whose end-of-dispatch <c>@@ERROR</c> value
    /// should survive the dispatch wrapper's "successful statement clears
    /// <c>@@ERROR</c> to 0" rule. Used by <c>RAISERROR ... WITH SETERROR</c>
    /// at severities ≤ 10: the statement didn't throw (informational
    /// severities don't raise), but <c>WITH SETERROR</c> still forces
    /// <c>@@ERROR</c> to <c>50000</c> for the next statement to observe
    /// (probe-confirmed against SQL Server 2025). An <c>EXEC</c> of a procedure
    /// or of dynamic SQL sets it too: <c>@@ERROR</c> after one reads whatever
    /// the body's last statement left (probed 2026-09-24). Reset to false at
    /// the start of each statement iteration by the dispatch loop.
    /// </summary>
    public bool SuppressErrorReset;

    /// <summary>
    /// Whether real would run the statement under a prepared plan simple
    /// parameterization cached for an earlier text — 0 until asked, then 1 for
    /// no and 2 for yes (<c>Simulation.ReusesCachedParameterizedPlan</c>).
    /// Reset by <see cref="BeginDispatch"/>.
    /// </summary>
    public byte ReusesPreparedPlan;

    /// <summary>
    /// The statistics the statement's compile loaded or refreshed, each loaded
    /// once however often its predicates name the column; null until an
    /// <c>auto_stats</c> event is taken. Reset by <see cref="BeginDispatch"/>.
    /// </summary>
    public List<(HeapTable Table, int StatsId)>? LoadedStatistics;

    /// <summary>
    /// The statement declared scalar variables with no initializer, which
    /// leaves a <c>SET SHOWPLAN_*</c> after it the batch's first statement
    /// (see <see cref="BatchContext.ShowplanRefusalLine"/>). Reset by
    /// <see cref="BeginDispatch"/>.
    /// </summary>
    public bool DeclaresOnly;

    /// <summary>
    /// DDL events this statement raised, appended by the statement's own
    /// processor once its work succeeded and drained by the dispatch loop,
    /// which fires the matching database-scope DDL triggers. Null until a DDL
    /// statement records something; reset at the top of each statement
    /// iteration alongside <see cref="UtcNow"/>. Statement-scoped because the
    /// events belong to one statement's completion and the text span
    /// <see cref="StartIndex"/> anchors is that statement's.
    /// </summary>
    public List<DdlEventInfo>? PendingDdlEvents;

    /// <summary>
    /// How to reverse what this statement's DDL changed, recorded outside a
    /// transaction while a DDL trigger could fire for it
    /// (<c>Simulation.RecordDdlUndo</c>). The triggers' auto-commit unit takes
    /// them first, so a body's error or <c>ROLLBACK</c> undoes the DDL with
    /// the body's own writes, as real's does (probed 2026-10-06 against SQL
    /// Server 2025).
    /// </summary>
    public List<Action>? AutocommitDdlUndo;

    /// <summary>
    /// The tables the statement has given another definition, each with the
    /// <see cref="HeapTable.DefinitionVersion"/> it had, for one that fails or
    /// comes to change nothing (<c>VersionStore.KeepDefinitions</c>).
    /// </summary>
    public List<(HeapTable Table, long Version)>? Redefined;

    /// <summary>The table whose name the statement holds as the one it changes, let go where it comes to change nothing (<c>Simulation.LetChangedTableNameGo</c>).</summary>
    public HeapTable? ChangedTable;

    /// <summary>
    /// A refusal real settles as it compiles the statement — a DML
    /// <c>TOP</c>'s of its written constant, a <c>NEXT VALUE FOR</c>'s in a
    /// nested query — met in skip mode and raised once the statement has
    /// parsed, unless the statement binds with a source the batch has yet to
    /// create (<see cref="BindsDeferredSource"/>) and so compiles only as it
    /// runs (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    public SimulatedSqlException? PendingCompileRefusal;

    /// <summary>
    /// Object id of a database-scope DDL trigger this statement <em>created</em>,
    /// excluded from its own statement's fire set: real doesn't run a brand-new
    /// trigger for the <c>CREATE TRIGGER</c> that made it, though a sibling
    /// trigger does see the <c>CREATE_TRIGGER</c> event (probe-confirmed).
    /// An <c>ALTER</c> leaves this null, because the trigger already existed —
    /// which is why real does run the replaced body for its own
    /// <c>ALTER_TRIGGER</c>.
    /// </summary>
    public int? DdlTriggerCreatedThisStatement;

    /// <summary>
    /// The statement name Msg 1934 echoes when a SET-option gate rejects an
    /// expression buried inside the statement rather than the statement's own
    /// target — an XML data-type method is the case that needs it. Real names
    /// the enclosing DML verb (<c>INSERT … SELECT @x.value(…)</c> reports
    /// <c>INSERT</c>) and falls back to <c>SELECT</c> everywhere else,
    /// including a bare <c>SET @i = @x.value(…)</c> (probe-confirmed). Set at
    /// dispatch entry from the leading token; the gates whose statement is
    /// unambiguous (DML targets, CREATE TABLE / INDEX) pass their own verb
    /// instead of reading this.
    /// </summary>
    public string StatementVerb = "SELECT";

    /// <summary>
    /// The statement changes a table's or index's structure — ALTER TABLE,
    /// CREATE / ALTER / DROP INDEX, CREATE / UPDATE STATISTICS, DROP TABLE, TRUNCATE
    /// TABLE — whose severity-16 run-time errors end the batch and roll the
    /// transaction back as under <c>SET XACT_ABORT ON</c> (probed 2026-09-26
    /// against SQL Server 2025), save a statistic's computed key failing to
    /// evaluate (<c>SimulatedSqlException.RaisedBuildingStatistics</c>). Set at
    /// dispatch entry.
    /// </summary>
    public bool ChangesTableStructure;

    /// <summary>
    /// Counts the statements dispatched on this frame, so a function's cached
    /// plan can tell one calling statement from the next
    /// (<see cref="Simulation.BeginCachedModuleCall"/>).
    /// </summary>
    public int DispatchSerial;

    /// <summary>
    /// Clears what a statement latches as it runs for its dispatch to read
    /// once it ends — once per dispatch of a statement, before its first token
    /// is read. A statement nested in this one (an <c>IF</c>'s branch, a
    /// block's body) clears them again as it starts.
    /// </summary>
    public void BeginDispatch()
    {
        this.DispatchSerial++;
        this.SuppressErrorReset = false;
        this.ReusesPreparedPlan = 0;
        this.LoadedStatistics = null;
        this.CountsRowsSupersededOf = null;
        this.DeclaresOnly = false;
        this.OwesIgnoredDuplicateNotice = false;
        this.ReportedNoiseWords = false;
        this.NullEliminated = false;
        this.SendsWhole = false;
        this.ErrorsAhead = null;
        this.ErrorsBehind = null;
        this.ErrorLeft = 0;
        this.OwesOverflowNotice = this.OwesDivideByZeroNotice = this.OwesInvalidOperationNotice = false;
        this.WritesRows = false;
        this.CountsNoRows = false;
        this.WritesText = false;
        this.ClientOutputShape = null;
        this.ReadsNestedWrite = false;
        this.NestedWritePlan = null;
        this.NestedWriteRun = null;
        this.NestedWriteTriggers = null;
        this.Cascades = null;
        this.SentWrittenRows = false;
        this.CutShortWrite = null;
        this.SendsRows = false;
        this.OnlyAssigns = false;
        this.TransactedWrite = false;
        this.BindsDeferredSource = false;
        this.chunkSets = null;
        this.CreatesTable = false;
        this.DeferredReadToEnd = false;
        this.ObjectEventPhases = null;
        this.AuditedAccesses = null;
        this.DisablesScalarUdfInlining = false;
        this.Recompiles = false;
        this.ReadsTableVariable = false;
        this.ReadsPermanentObject = this.ReadsTemporaryObject = false;
        this.OpensTransaction = false;
        this.BeganImplicitTransaction = false;
        this.CallsUserFunction = false;
        this.ModuleNotes = null;
        this.WriteRecursion = null;
        this.TransactionMark = null;
        this.PendingDdlEvents = null;
        this.AutocommitDdlUndo = null;
        this.Redefined = null;
        this.ChangedTable = null;
        this.PendingCompileRefusal = null;
        this.DdlTriggerCreatedThisStatement = null;
        this.ProbedTable = null;
        this.OtherProbed?.Clear();
    }

    /// <summary>
    /// The row a <c>READ COMMITTED</c> read of the statement probed last
    /// (<c>BatchContext.TouchRowForRead</c>), with <see cref="ProbedPage"/>
    /// and <see cref="ProbedSlot"/>, and how many it has probed: a
    /// <c>SELECT</c> suspended on its client holds that row's S while it
    /// waits when the row is where its scan stands (see
    /// <see cref="ResultStream"/>).
    /// </summary>
    public Storage.HeapTable? ProbedTable;

    public int ProbedPage, ProbedSlot;

    public long RowsProbed;

    /// <summary>
    /// The row each other table a <c>READ COMMITTED</c> read of the statement
    /// probed stands on — a correlated subquery's, an <c>APPLY</c> body's —
    /// and <see cref="RowsProbed"/> as it was probed: real holds the S of
    /// every scan's position while the statement waits on its client, so the
    /// tables probed while its last row was produced hold theirs too (probed
    /// 2026-10-09 against SQL Server 2025: a reader two rows into a scan
    /// filtered by a correlated <c>COUNT(*)</c> over another table held two
    /// <c>KEY S</c>, and three beside an <c>EXISTS</c> over a third).
    /// </summary>
    public List<ProbedPosition>? OtherProbed;

    /// <summary>
    /// Moves the probe position to <paramref name="table"/>, keeping the one it
    /// leaves among <see cref="OtherProbed"/>.
    /// </summary>
    public void SwitchProbedTable(Storage.HeapTable table)
    {
        if (this.ProbedTable is { } left)
        {
            var others = this.OtherProbed ??= [];
            var kept = false;
            for (var i = 0; i < others.Count; i++)
            {
                if (ReferenceEquals(others[i].Table, left))
                {
                    others[i] = new ProbedPosition(left, this.ProbedPage, this.ProbedSlot, this.RowsProbed);
                    kept = true;
                }
                else if (ReferenceEquals(others[i].Table, table))
                {
                    others.RemoveAt(i--);
                }
            }
            if (!kept)
                others.Add(new ProbedPosition(left, this.ProbedPage, this.ProbedSlot, this.RowsProbed));
        }
        this.ProbedTable = table;
    }

    /// <summary>
    /// How many times a <c>SELECT</c> of the batch has waited on its client
    /// mid-result (<see cref="ResultStream"/>): a scan that sees it move reads
    /// on as the table stands after another request's or session's writes.
    /// Only ever counts up.
    /// </summary>
    public int Suspensions;

    /// <summary>
    /// The table a <c>MERGE</c> counts its own part of
    /// <see cref="Storage.HeapTable.RowsSuperseded"/> on, in
    /// <see cref="RowsSuperseded"/>, to tell other sessions' writes by the rest.
    /// </summary>
    public HeapTable? CountsRowsSupersededOf;

    /// <summary>The rows of <see cref="CountsRowsSupersededOf"/> the statement has superseded.</summary>
    public long RowsSuperseded;

    /// <summary>
    /// The rows a <c>SELECT</c> left to produce as its client reads them,
    /// which the dispatch loop takes over once the statement has sent its
    /// result set (see <see cref="ResultStream"/>); null for any other
    /// statement.
    /// </summary>
    public ResultStream? StreamingResult;

    /// <summary>
    /// The error that ended a DML statement writing its <c>OUTPUT</c> rows as
    /// it sends them before its first window was out: the statement's result
    /// set carries the rows written before it, and the dispatch loop raises
    /// it once that result set has gone out, as it raises a <c>SELECT</c>'s.
    /// </summary>
    public SimulatedSqlException? CutShortWrite;

    /// <summary>
    /// The index uses this run of the statement has counted, each counted
    /// once per run (see <see cref="Storage.IndexUsageAccounting"/>); null
    /// until the first.
    /// </summary>
    public HashSet<(Storage.HeapTable Table, int IndexId, Storage.IndexOperation Operation)>? CountedIndexUses;

    /// <summary>The indexes the statement's last write maintains, settled once for its rows; null before its first write.</summary>
    public Storage.IndexWritePlan? IndexWrites;

    /// <summary>Whether the statement is a <c>SELECT</c> or DML statement, a <c>WITH</c> ahead of it or not, rather than one that defines something or runs others.</summary>
    public bool ReadsOrWritesRows;

    /// <summary>Whether every row of the assigning <c>SELECT</c> under way only computes its values, the last row's being assigned (<see cref="Selection.AssignmentsAtEnd"/>).</summary>
    public bool AssignsAtEnd;

    /// <summary>The sort of the assigning <c>SELECT</c> under way that settles <see cref="AssignsAtEnd"/> once it has its rows; null where that is known.</summary>
    public Selection.AssigningSort? AssigningSort;

    /// <summary>Whether the statement is an <c>INSERT … VALUES</c>, whose rows reach an empty table's pages as real's insert of a row set does rather than its bulk path (<see cref="Storage.InsertGroup"/>).</summary>
    public bool InsertsTuples;

    /// <summary>What the statement logs of the large values it changes in place (<see cref="Expressions.WriteMutator"/>), which is what it writes there rather than the values; null while it changes none so.</summary>
    public int? LoggedInPlace;

    /// <summary>
    /// Freezes the current time for one run of the statement's text and
    /// clears the caches that run fills — once per run, a re-read for the
    /// statement's whole binder report included.
    /// </summary>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    public void BeginExecution()
    {
        this.UtcNow = DateTime.UtcNow;
        this.AssignsAtEnd = false;
        this.AssigningSort = null;
        this.StatementScopedValues = null;
        this.SubqueryResults = null;
        this.MaterializedEqualityIndexes = null;
        this.InListProbes = null;
        this.startValues = null;
        this.CorrelatedScanPartitions = null;
        this.OrderedSequenceDraws = null;
        this.AutoOpenedKeys = null;
        this.RowAddresses = null;
        this.YieldedRows = null;
        this.CatalogViewRows = null;
        this.HandleIndex = null;
        this.UserCatalogRowCounts = null;
#if DEBUG
        this.AuditedCatalogRowSets = null;
#endif
        this.AutocommitTransactionId = 0;
        this.ChangeTrackingContext = null;
        this.LockTallies = null;
        this.KeepsRowLocks = false;
        this.EscalatedTables = null;
        this.WholeFences = null;
        this.KeyEndRead = null;
        this.RemoteWrite = null;
        this.RemoteWriteAlias = null;
        this.CountedIndexUses = null;
        this.IndexWrites = null;
        this.InsertsTuples = false;
        this.LoggedInPlace = null;
    }
}

/// <summary>
/// Whether the statement an <c>XACT_STATE()</c> call was compiled in opens a
/// transaction for itself; see <see cref="StatementContext.OpensTransaction"/>.
/// </summary>
internal sealed class StatementTransactionMark
{
    public bool Opens;
}

/// <summary>
/// One statement's lock count on one table, and when escalation is next
/// attempted there.
/// </summary>
internal sealed class LockEscalationTally
{
    /// <summary>Row and key locks taken.</summary>
    public int Count;

    /// <summary>
    /// The estimated lock total at which escalation is next tried — real's
    /// first attempt comes at 6 250, and a refused one is retried every 1 250
    /// locks after (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    public int NextAttempt = FirstAttempt;

    /// <summary>
    /// Whether any lock counted is a U or X (or a range mode with one as its
    /// key part), which escalates to a table X rather than S.
    /// </summary>
    public bool Exclusive;

    /// <summary>
    /// Whether the statement holds key locks on the table's clustered key,
    /// which its row locks sit under: real holds one lock per key, so a row
    /// lock there adds nothing to the count.
    /// </summary>
    public bool RowsKeyLocked;

    /// <summary>The estimated total real's first escalation attempt comes at.</summary>
    public const int FirstAttempt = 6250;

    /// <summary>How many more locks a refused attempt waits for.</summary>
    public const int RetryInterval = 1250;
}

/// <summary>Where a <c>READ COMMITTED</c> read of one table stands, and the statement's probe count as it got there.</summary>
internal readonly struct ProbedPosition(Storage.HeapTable table, int page, int slot, long stamp)
{
    public readonly Storage.HeapTable Table = table;
    public readonly int Page = page;
    public readonly int Slot = slot;
    public readonly long Stamp = stamp;
}
