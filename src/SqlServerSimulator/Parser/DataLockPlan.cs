using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Per-row lock strategy returned by
/// <see cref="BatchContext.AcquireDataLockIfApplicable(HeapTable, Selection.TableHintInfo, bool, bool)"/>
/// after acquiring the appropriate table-level data lock. Encodes
/// what the per-row enumeration / mutation code should do at each row
/// touch — acquire a particular mode tx-scoped, probe-only with optional
/// READPAST-skip on conflict, or skip the row check entirely (dirty-read).
/// </summary>
internal readonly struct DataLockPlan(
    LockMode? rowMode,
    bool rowTxScoped,
    bool skipBlockedRows,
    bool noLockReader,
    LockMode? serializableRangeMode = null,
    PhantomFenceState? fence = null,
    bool lockingRead = false,
    bool snapshotConflictCheck = false,
    RowAddressMap? writeTargetAddresses = null,
    PagePosition? pages = null,
    bool heldByStatement = false,
    CursorReadSite? site = null,
    TargetRead? target = null, long? writeTargetSnapshot = null,
    bool leavesSnapshot = false,
    KeyLockGroup? indexAlone = null)
{
    /// <summary>
    /// Lock mode to acquire per touched row, or <c>null</c> when no row-
    /// level acquire happens. Null + <see cref="NoLockReader"/>=false means
    /// "probe only" (RC reader fast path); null + NoLockReader=true means
    /// "skip everything" (NOLOCK / READ UNCOMMITTED).
    /// </summary>
    public readonly LockMode? RowMode = rowMode;

    /// <summary>
    /// True when per-row acquires hold to COMMIT / ROLLBACK; false marks the lock as statement-scoped.
    /// </summary>
    public readonly bool RowTxScoped = rowTxScoped;

    /// <summary>
    /// <c>READPAST</c> hint: instead of waiting on a row-X holder, skip the
    /// blocked row entirely. Used by the reader's per-row touch.
    /// </summary>
    public readonly bool SkipBlockedRows = skipBlockedRows;

    /// <summary>
    /// True when the reader should bypass even the probe-and-wait path —
    /// dirty-read semantics. Set by <c>WITH (NOLOCK)</c> hint and by the
    /// <c>READ UNCOMMITTED</c> session isolation level.
    /// </summary>
    public readonly bool NoLockReader = noLockReader;

    /// <summary>
    /// The range mode a SERIALIZABLE / <c>HOLDLOCK</c> reader still owes
    /// phantom protection in, or <c>null</c> for every other reader. The
    /// table-level acquisition made so far doesn't cover it, so whoever
    /// consumes the source settles it — the index-seek path by locking the
    /// keys the predicate's interval reaches in this mode, every other path by
    /// falling back to the whole key space a scan reaches, or the table S a
    /// heap scan takes (<c>BatchContext.EnsureSerializableTableLock</c>).
    /// <para>
    /// <c>RangeS-S</c> for a plain SERIALIZABLE read, <c>RangeS-U</c> when it
    /// carries <c>UPDLOCK</c> and <c>RangeX-X</c> when it carries
    /// <c>XLOCK</c> — the modes real reports for the same three reads.
    /// </para>
    /// </summary>
    public readonly LockMode? SerializableRangeMode = serializableRangeMode;

    /// <summary>
    /// Shared cell recording whether this source's fence has been settled,
    /// non-null exactly when <see cref="SerializableRangeMode"/> is. The plan
    /// is a struct copied into <c>FromSource.HeapPlan</c> and into the row
    /// wrapper, so the reference is what makes the two see one another's work:
    /// a source that locked the keys its predicate reaches must not then have
    /// the whole key space added on top by the scan wrapper, which would
    /// re-block the keys the seek deliberately left free.
    /// </summary>
    public readonly PhantomFenceState? Fence = fence;

    /// <summary>
    /// The read carries a hint that makes it a locking read
    /// (<c>Selection.TableHintInfo.LocksRead</c>), so row versioning —
    /// <c>READ_COMMITTED_SNAPSHOT</c>'s statement snapshot or a
    /// <c>SNAPSHOT</c> transaction's — doesn't answer it: it waits out
    /// writers and reads the latest committed row under the locks it takes.
    /// </summary>
    public readonly bool LockingRead = lockingRead;

    /// <summary>
    /// The read carries <c>UPDLOCK</c>, <c>XLOCK</c> or <c>TABLOCKX</c>, which
    /// under <c>SNAPSHOT</c> isolation raise Msg 3960 on a row another
    /// transaction committed a change to after the snapshot, as the update
    /// they announce would (probed 2026-10-03 against SQL Server 2025).
    /// </summary>
    public readonly bool SnapshotConflictCheck = snapshotConflictCheck;

    /// <summary>
    /// Set on the plan of a joined <c>UPDATE</c> / <c>DELETE</c>'s target
    /// (<see cref="ForWriteTarget"/>): the map each row the target's scan or
    /// seek yields is recorded in against its heap address, which is how the
    /// write finds the row behind a join tuple. Scoped to the target's reads,
    /// unlike the statement's <see cref="StatementContext.RowAddresses"/>, so
    /// a partner source or a subquery reading the same table records nothing.
    /// </summary>
    public readonly RowAddressMap? WriteTargetAddresses = writeTargetAddresses;

    /// <summary>The snapshot a joined <c>UPDATE</c> or <c>DELETE</c> in a <c>SNAPSHOT</c> transaction reads its target at, beside <see cref="WriteTargetAddresses"/>; null for one that reads what stands.</summary>
    public readonly long? WriteTargetSnapshot = writeTargetSnapshot;

    /// <summary>
    /// For a <c>PAGLOCK</c> read, the page lock it takes on each page its rows
    /// are on and the page it last locked; null for every other read
    /// (<c>BatchContext.TouchPage</c>).
    /// </summary>
    public readonly PagePosition? Pages = pages;

    /// <summary>
    /// For a table a cursor's query reads, where <c>DECLARE</c> bound it: its
    /// <c>OPEN</c> and <c>FETCH</c>es read under a plan made anew from there
    /// (<c>BatchContext.PlanForRead</c>). Null for every other read.
    /// </summary>
    public readonly CursorReadSite? Site = site;

    /// <summary>
    /// Set on the plan an <c>UPDATE</c> or <c>DELETE</c> of one table reads that
    /// table by (<see cref="ForTargetRead"/>): what it waits in at a row, and
    /// what it holds of the row it met last. Null for every other read.
    /// </summary>
    public readonly TargetRead? Target = target;

    /// <summary>This plan, bound at <paramref name="site"/>.</summary>
    public DataLockPlan At(CursorReadSite site) =>
        new(this.RowMode, this.RowTxScoped, this.SkipBlockedRows, this.NoLockReader, this.SerializableRangeMode, this.Fence, this.LockingRead, this.SnapshotConflictCheck, this.WriteTargetAddresses, this.Pages, this.HeldByStatement, site, leavesSnapshot: this.LeavesSnapshot);

    /// <summary>This plan with <see cref="LockingRead"/> and <see cref="SnapshotConflictCheck"/> set as given.</summary>
    public DataLockPlan WithVersioningRule(bool lockingRead, bool snapshotConflictCheck) =>
        new(this.RowMode, this.RowTxScoped, this.SkipBlockedRows, this.NoLockReader, this.SerializableRangeMode, this.Fence, lockingRead, snapshotConflictCheck, this.WriteTargetAddresses, this.Pages, writeTargetSnapshot: this.WriteTargetSnapshot);

    /// <summary>
    /// The read is one of a <c>SNAPSHOT</c> transaction whose hint names a level
    /// (<c>Selection.TableHintInfo.NamedLevel</c>): it reads by that level's
    /// rules, neither at the transaction's snapshot nor fixing it (probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    public readonly bool LeavesSnapshot = leavesSnapshot;

    /// <summary>This plan with <see cref="LeavesSnapshot"/> set.</summary>
    public DataLockPlan LeavingSnapshot() =>
        new(this.RowMode, this.RowTxScoped, this.SkipBlockedRows, this.NoLockReader, this.SerializableRangeMode, this.Fence, this.LockingRead, this.SnapshotConflictCheck, this.WriteTargetAddresses, this.Pages, leavesSnapshot: true);

    /// <summary>
    /// The nonclustered index that carries every column the query reads of the
    /// table, by which a plain <c>READ COMMITTED</c> seek comes to its rows:
    /// real's plan reads it alone, and so waits for a row's writer only where
    /// that has written the row's entry there.
    /// </summary>
    public readonly KeyLockGroup? IndexAlone = indexAlone;

    /// <summary>This plan of a plain <c>READ COMMITTED</c> read, with <see cref="IndexAlone"/> set.</summary>
    public DataLockPlan OfIndex(KeyLockGroup index) =>
        new(this.RowMode, this.RowTxScoped, this.SkipBlockedRows, this.NoLockReader, pages: this.Pages, site: this.Site, leavesSnapshot: this.LeavesSnapshot, indexAlone: index);

    /// <summary>
    /// Whether the row locks go with the statement rather than its
    /// transaction: the U a write reads its target in through a body that
    /// numbers or limits its rows, save where <c>UPDLOCK</c> or <c>REPEATABLE
    /// READ</c> has it kept (probed 2026-12-25 against SQL Server 2025, which
    /// keeps it in U at that level too).
    /// </summary>
    public readonly bool HeldByStatement = heldByStatement;

    /// <summary>
    /// This plan of a source some write reads its target through: each row taken
    /// in U, or the X its hint asks for, and read as it stands, a row another
    /// session's lock refuses waited for or, <paramref name="readsPast"/>,
    /// passed. <paramref name="kept"/> says the hint on the target asks to keep
    /// them.
    /// </summary>
    public DataLockPlan ForWrittenBody(bool readsPast, bool kept) =>
        new(this.RowMode == LockMode.Exclusive ? LockMode.Exclusive : LockMode.Update, rowTxScoped: true, skipBlockedRows: readsPast, noLockReader: false,
            lockingRead: true, heldByStatement: !(this.RowTxScoped || kept));

    /// <summary>
    /// This plan of the read a write takes its row from, the least or greatest
    /// value of the column it finds the row by
    /// (<see cref="StatementContext.KeyEndRead"/>): in U, or RangeS-U where it
    /// fences, kept to the statement's end or the transaction's as it was.
    /// </summary>
    public DataLockPlan ForKeyEnd() =>
        new(this.RowMode == LockMode.Exclusive ? LockMode.Exclusive : LockMode.Update, rowTxScoped: true, this.SkipBlockedRows, noLockReader: false,
            this.SerializableRangeMode is LockMode.RangeSharedShared ? LockMode.RangeSharedUpdate : this.SerializableRangeMode, this.Fence,
            lockingRead: true, heldByStatement: !this.RowTxScoped && this.SerializableRangeMode is null, site: this.Site);

    /// <summary>
    /// The plan a single-table <c>UPDATE</c> or <c>DELETE</c> reads its target
    /// by: a row another session is writing waited for as
    /// <paramref name="target"/> says, or, <paramref name="readsPast"/>, passed.
    /// </summary>
    public static DataLockPlan ForTargetRead(TargetRead target, bool readsPast) =>
        new(rowMode: null, rowTxScoped: false, skipBlockedRows: readsPast, noLockReader: false, lockingRead: true, writeTargetAddresses: target.Rows, target: target);

    /// <summary>
    /// Plan for a joined write's target read: the heap's live rows, every one
    /// recorded in <paramref name="addresses"/>, with no lock taken and no
    /// snapshot consulted, a row in flight settled as
    /// <see cref="RowAddressMap.Settling"/> says — the write waits in U on each row it judges
    /// qualifying and X-locks the rows it keeps, as the single-table walk
    /// does, so a seek narrowing the read never changes its lock footprint. Or
    /// its rows as <paramref name="snapshot"/> sees them, for a write that is
    /// then refused for one of them another transaction has changed since.
    /// </summary>
    public static DataLockPlan ForWriteTarget(RowAddressMap addresses, long? snapshot) =>
        new(rowMode: null, rowTxScoped: false, skipBlockedRows: false, noLockReader: true, writeTargetAddresses: addresses, writeTargetSnapshot: snapshot);

    /// <summary>
    /// Plan for sources where data locks don't apply (table variables,
    /// local temp tables, system tables). Acquires nothing; the reader /
    /// writer iterator's per-row touch is a no-op.
    /// </summary>
    public static readonly DataLockPlan Bypass = new(rowMode: null, rowTxScoped: false, skipBlockedRows: false, noLockReader: true);

    /// <summary>
    /// Plan for <c>WITH (NOLOCK)</c> / <c>READ UNCOMMITTED</c> isolation —
    /// reader skips conflict checks entirely.
    /// </summary>
    public static readonly DataLockPlan NoLock = new(rowMode: null, rowTxScoped: false, skipBlockedRows: false, noLockReader: true);
}

/// <summary>
/// What passes between an <c>UPDATE</c> or <c>DELETE</c> and the read of its
/// target, one row at a time: the read says where the row is and what lock its
/// wait for the row left it with, and the statement keeps the row or lets it go
/// before it asks for the next, as real's does (probed 2026-12-25 against SQL
/// Server 2025: a write held up on its fifth row holds X on the four before it
/// that qualified, or U where its plan reads every row before writing any, and
/// nothing of the others).
/// </summary>
/// <param name="table">The target.</param>
/// <param name="where">The statement's <c>WHERE</c>, for how the read waits; null through a view.</param>
/// <param name="snapshot">See <see cref="Snapshot"/>.</param>
/// <param name="top">The statement's <c>TOP</c>.</param>
internal sealed class TargetRead(HeapTable table, BooleanExpression? where, long? snapshot, Selection.DmlTopLimit? top)
{
    /// <summary>
    /// The snapshot of the <c>SNAPSHOT</c> transaction writing the table, once
    /// it has one: the rows are read as it sees them, no lock waited for, and
    /// one the statement keeps that another transaction has changed or deleted
    /// since is Msg 3960 (probed 2026-12-25 against SQL Server 2025: a row put
    /// in since is not met, and one changed is nothing to a <c>TOP</c> that ends
    /// before it). Null for any other write, and for one wholly through a seek
    /// of the clustered key and limited by no <c>TOP</c>, which real makes
    /// without reading ahead and which a row put in its range since ends the
    /// same way.
    /// </summary>
    public readonly long? Snapshot = snapshot;

    private (LockMode Mode, KeyLockGroup? ThroughIndex)? waits;

    /// <summary>The row read last, against its address.</summary>
    public readonly RowAddressMap Rows = new(newestOnly: true);

    /// <summary>The address of the row the read met last, <see cref="Hold"/> its lock.</summary>
    public (int Page, int Slot) Met;

    /// <summary>What the read holds of the row at <see cref="Met"/>, until the statement keeps the row or it is let go.</summary>
    public TargetRowHold Hold;

    /// <summary>
    /// Set by the statement on the row it was handed: another session deleted
    /// it before its lock was had, so the read goes on as if it had yet to come
    /// to it, for its key may stand again elsewhere.
    /// </summary>
    public bool Lost;

    /// <summary>
    /// Set by the statement on the row it was handed: another session changed it
    /// before its lock was had, and the statement keeps it as it stands since,
    /// so the read isn't to meet it again in the place that gave it.
    /// </summary>
    public bool KeptChanged;

    /// <summary>
    /// The lock a row another session is writing is waited for in — U, or X for
    /// a write wholly through a seek of the clustered key
    /// (<see cref="Selection.WhereIsClusteredKeySeek"/>) — and the nonclustered
    /// index the read's seek reaches the row through
    /// (<see cref="Selection.MutationSeekIndex"/>), whose key it holds in U
    /// meanwhile, null for any other read. Worked out at the first wait.
    /// </summary>
    public (LockMode Mode, KeyLockGroup? ThroughIndex) Waits => this.waits ??=
        where is null ? (LockMode.Update, null)
        : Selection.WhereIsClusteredKeySeek(table, where, top) ? (LockMode.Exclusive, null)
        : (LockMode.Update, Selection.MutationSeekIndex(table, where));

    /// <summary>
    /// Whether the read reaches <paramref name="target"/>'s rows through
    /// <paramref name="group"/>, a nonclustered index, asked by another session
    /// and so worked out apart from <see cref="Waits"/>.
    /// </summary>
    public bool ComesThrough(HeapTable target, KeyLockGroup group) =>
        ReferenceEquals(table, target) && where is not null && !Selection.WhereIsClusteredKeySeek(table, where, top) && ReferenceEquals(Selection.MutationSeekIndex(table, where), group);

    /// <summary>The nonclustered index the read reaches <paramref name="target"/>'s rows through, or null.</summary>
    public KeyLockGroup? IndexOf(HeapTable target) => ReferenceEquals(table, target) ? this.Waits.ThroughIndex : null;
}

/// <summary>
/// A <c>PAGLOCK</c> read's page locks, allocated with its source's
/// <see cref="DataLockPlan"/> and shared by every copy of it: the mode it
/// locks each page in, whether it holds them to its transaction's end or only
/// while it stands on the page — real's <c>READ COMMITTED</c> page lock
/// moves with the scan — and the page it last locked.
/// </summary>
internal sealed class PagePosition(LockMode mode, bool held)
{
    public readonly LockMode Mode = mode;

    public readonly bool Held = held;

    /// <summary>The page last locked, in the table's <c>RealPageLayout</c>; -1 before the first.</summary>
    public int Page = -1;

    /// <summary>The page lock a read that doesn't hold its pages stands on, which it lets go as it moves on.</summary>
    public Storage.LockResource? Standing;
}

/// <summary>
/// One SERIALIZABLE / <c>HOLDLOCK</c> heap source's phantom-fence bookkeeping,
/// allocated with the source's <see cref="DataLockPlan"/> and shared by every
/// copy of it: whether the fence this source owes has been taken, whichever
/// form it took, and over which keys.
/// </summary>
internal sealed class PhantomFenceState
{
    /// <summary>
    /// Set once this source's fence — its keys, the whole key space or a table S — is
    /// held. Read by <c>BatchContext.EnsureSerializableTableLock</c>, whose
    /// fallback is otherwise reached from the scan wrapper even for a source
    /// the index-seek path already fenced with a range.
    /// </summary>
    public bool Settled;

    // Which run of the source's plan this is the fence of (RenewFor).
    private int run;

    /// <summary>
    /// Forgets what an earlier run of the plan locked: a <c>WHILE</c>'s
    /// condition is parsed once and evaluated again and again, what an
    /// evaluation held going as it ends or with a transaction its body ends.
    /// </summary>
    public void RenewFor(int run)
    {
        if (this.run == run)
            return;
        this.run = run;
        this.Settled = this.LocksRows = this.LocksAsScanned = false;
        this.FencedGroup = null;
    }

    /// <summary>
    /// The lock group whose keys the fence locked — the clustered key's, or a
    /// heap's unique index read through row lookups — else <c>null</c>. The
    /// fence locks the keys the table held as it was taken, and a key a write
    /// in flight deleted then is in none of them — though the read, waiting
    /// that write out, reads the row its transaction put back under the key —
    /// so a row read after the table changed is locked as it is read
    /// (<c>BatchContext.TouchRowForRead</c>), as real's read locks each key
    /// it reaches.
    /// </summary>
    public KeyLockGroup? FencedGroup;

    /// <summary>The heap's <see cref="Heap.MutationGeneration"/> just before <see cref="FencedGroup"/>'s keys were read for the fence.</summary>
    public long FencedGeneration;

    /// <summary>
    /// Whether the fence locks the rows it finds rather than the keys — one of
    /// unique points alone, as real takes it, or a heap's index read through
    /// lookups — so a row read after the table changed takes its row S
    /// rather than its key's range lock.
    /// </summary>
    public bool LocksRows;

    /// <summary>
    /// Whether the fence is a scan's of the clustered key taken key by key as
    /// the scan reaches each row, as real's is — <see cref="FencedGroup"/>'s
    /// key of each row read, then the infinity anchor at the scan's end — so a
    /// reader suspended mid-result holds the ranges behind its position alone
    /// (<c>BatchContext.EnsureSerializableTableLock</c>).
    /// </summary>
    public bool LocksAsScanned;

    /// <summary>
    /// Records that the fence about to be taken locks <paramref name="group"/>'s
    /// keys over <paramref name="intervals"/> as <paramref name="table"/> holds
    /// them now, looking each key's rows up when <paramref name="lookupRows"/>.
    /// </summary>
    public void NoteKeysFenced(HeapTable table, KeyLockGroup group, List<KeyFenceInterval> intervals, bool lookupRows)
    {
        if (!group.IsRowGroup && !lookupRows)
            return;
        this.FencedGroup = group;
        this.LocksRows = !group.IsRowGroup || intervals.TrueForAll(interval => interval.UniquePoint);
        // A read of every key reads the rows the keys leave out as well, each
        // locked as it is read, whenever that is.
        this.FencedGeneration = group.HasUnorderedRows && intervals.Exists(static interval => interval is { Lower: null, Upper: null })
            ? long.MinValue
            : Volatile.Read(ref table.Heap.MutationGeneration);
    }
}

/// <summary>
/// Why a row lock is being taken, which decides what a held key lock on the
/// row's keys means to it: a read tests only the clustered key's lock in its
/// own mode; a delete tests the lock on each of its keys; an update's
/// pre-image tests the clustered key's lock alone, leaving a nonclustered
/// index to the rewrite site, which knows whether the update touches it. A new
/// row's X comes with the row, after its own test of the gaps its keys land in
/// (<see cref="BatchContext.ProbeKeyLocksForInsert"/>).
/// </summary>
internal enum RowLockPurpose
{
    /// <summary>A reader's S / U / X on a row it reads.</summary>
    Read,

    /// <summary>The X on a row about to be deleted.</summary>
    Delete,

    /// <summary>The X on a row about to be rewritten, taken on its old image.</summary>
    UpdatePreImage,
}

/// <summary>
/// What a writer's target read holds on the row it is judging
/// (<see cref="BatchContext.AwaitTargetRow"/>,
/// <see cref="BatchContext.HoldQualifyingTargetRow"/>).
/// </summary>
[Flags]
internal enum TargetRowHold : byte
{
    /// <summary>Nothing yet: no other session's lock stood in the way.</summary>
    None = 0,

    /// <summary>The U the read waited in, held until the row's X or its rejection.</summary>
    Update = 1,

    /// <summary>The X the row's write takes, held to the transaction's end.</summary>
    Exclusive = 2,

    /// <summary>The row was deleted while the read waited on its writer.</summary>
    Gone = 4,
}

/// <summary>
/// Who takes a key fence, which decides how a hit on a unique key is locked:
/// a reader takes the plain key lock real takes there, a writer — an UPDATE,
/// a DELETE, a MERGE's probe — nothing past the X its write takes (probed
/// 2026-09-28 against SQL Server 2025).
/// </summary>
internal enum KeyFenceKind
{
    /// <summary>A SERIALIZABLE / HOLDLOCK read.</summary>
    Read,

    /// <summary>A SERIALIZABLE UPDATE / DELETE / MERGE.</summary>
    Write,
}

/// <summary>
/// One interval of an index's key space a fence reads: the bounds (tuples
/// possibly shorter than the key, compared in the types the predicate
/// promoted the key columns to), and
/// whether it pins every column of a unique key by equality — the shape real
/// locks with a plain key lock on a hit.
/// </summary>
internal readonly struct KeyFenceInterval(SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, bool uniquePoint)
{
    /// <summary>Lower bound, or null for an open side.</summary>
    public readonly SqlValueKey? Lower = lower;

    /// <summary>Whether <see cref="Lower"/> is inside the interval.</summary>
    public readonly bool LowerInclusive = lowerInclusive;

    /// <summary>Upper bound, or null for an open side.</summary>
    public readonly SqlValueKey? Upper = upper;

    /// <summary>Whether <see cref="Upper"/> is inside the interval.</summary>
    public readonly bool UpperInclusive = upperInclusive;

    /// <summary>Whether the interval is one full key of a unique index.</summary>
    public readonly bool UniquePoint = uniquePoint;

    /// <summary>The whole key space — what a scan reaches.</summary>
    public static readonly KeyFenceInterval Everything = new(null, false, null, false, false);
}

/// <summary>
/// One step a cached statement's parse took that a replay takes again — a
/// lock on <see cref="Resource"/>, the <c>NOWAIT</c> hint on
/// <see cref="NoWaitTable"/>, a write's <c>READPAST</c> on <see cref="ReadPastWrite"/>, the permission check <see cref="Check"/>, or a
/// write's note of <see cref="RowSecurityWrite"/>'s security predicates —
/// recorded so a plan-cache replay retakes it, in the parse's order, as the
/// replaying session (<c>BatchContext.TakeReplayedLocks</c>).
/// </summary>
internal readonly struct ReplayedLock
{
    public ReplayedLock(LockResource resource, LockMode mode, bool noWait, bool transactionScoped)
    {
        this.Resource = resource;
        this.Mode = mode;
        this.NoWait = noWait;
        this.TransactionScoped = transactionScoped;
    }

    public ReplayedLock(HeapTable noWaitTable)
        : this(noWaitTable, rowSecurityWrite: false)
    {
    }

    public ReplayedLock(CompiledPermissionCheck check) => this.Check = check;

    private ReplayedLock(HeapTable readPastWrite, LockMode mode, bool kept)
    {
        this.ReadPastWrite = readPastWrite;
        this.Mode = mode;
        this.TransactionScoped = kept;
    }

    /// <summary>The step of a write noting that it reads past the locks on <paramref name="table"/>'s rows (<c>BatchContext.NoteReadPastWrite</c>).</summary>
    public static ReplayedLock ForReadPastWrite(HeapTable table, bool kept) => new(table, LockMode.Update, kept);

    private ReplayedLock(HeapTable table, bool rowSecurityWrite)
    {
        if (rowSecurityWrite)
            this.RowSecurityWrite = table;
        else
            this.NoWaitTable = table;
    }

    /// <summary>The step of a write noting <paramref name="table"/>'s security predicates as it parses (<see cref="RowSecurity.NoteWriteWhileParsing"/>).</summary>
    public static ReplayedLock ForRowSecurityWrite(HeapTable table) => new(table, rowSecurityWrite: true);

    /// <summary>The locked resource; null for a <see cref="NoWaitTable"/> or <see cref="Check"/> step.</summary>
    public readonly LockResource? Resource;

    /// <summary>The mode taken on <see cref="Resource"/>.</summary>
    public readonly LockMode Mode;

    /// <summary>Whether the acquisition refused to wait.</summary>
    public readonly bool NoWait;

    /// <summary>Held to the transaction's end rather than the statement's.</summary>
    public readonly bool TransactionScoped;

    /// <summary>A table the statement writes with a <c>READPAST</c> hint.</summary>
    public readonly HeapTable? ReadPastWrite;

    /// <summary>A table the statement named with a <c>NOWAIT</c> hint.</summary>
    public readonly HeapTable? NoWaitTable;

    /// <summary>A permission check the parse made (<c>PermissionEnforcement.CheckWhileParsing</c>).</summary>
    public readonly CompiledPermissionCheck? Check;

    /// <summary>A table a write noted as one a security policy names (<see cref="RowSecurity.NoteWrite"/>).</summary>
    public readonly HeapTable? RowSecurityWrite;
}
