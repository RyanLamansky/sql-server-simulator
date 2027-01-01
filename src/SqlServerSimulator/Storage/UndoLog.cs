using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SqlServerSimulator.Storage;

/// <summary>
/// Discriminator for the heap-mutation entries an <see cref="UndoLog"/>
/// records. Each entry's reverse operation is the symmetric one:
/// <see cref="Insert"/> rolls back by tombstoning the slot;
/// <see cref="Delete"/> rolls back by clearing the tombstone bit.
/// </summary>
internal enum UndoKind
{
    Insert,
    Delete,
}

/// <summary>
/// Per-slot UPDATE flavor recorded by <see cref="UndoLog"/>. Each variant's
/// undo is the inverse of <see cref="Heap.UpdateAt"/>'s mutating action: an
/// <see cref="InPlaceRewrite"/> overwrites the slot back to its pre-UPDATE
/// payload; a <see cref="ForwardInstall"/> additionally clears the forward
/// bit; a <see cref="ForwardRetarget"/> restores the pre-UPDATE forward
/// target. The paired insert at the new target (and the paired tombstone of
/// the old target, in the retarget case) ride their own
/// <see cref="UndoKind.Insert"/> / <see cref="UndoKind.Delete"/> entries.
/// </summary>
internal enum SlotRewriteKind
{
    InPlaceRewrite,
    ForwardInstall,
    ForwardRetarget,
}

/// <summary>
/// Per-statement and per-connection-transaction record
/// of heap mutations and temp-table DDL, walked in reverse on rollback.
/// Insert entries are undone by tombstoning the slot they created; delete
/// entries by clearing the tombstone bit on the slot they cleared.
/// <c>CREATE TABLE #foo</c> entries undo by removing the table from the
/// connection's <see cref="SimulatedDbConnection.TempTables"/> dict;
/// <c>DROP TABLE #foo</c> entries undo by restoring the table. UPDATE
/// decomposes to a delete-of-old plus an insert-of-new pair, so its
/// rollback is naturally the inverse pair walked LIFO.
/// </summary>
/// <remarks>
/// Identity counters and the database-scoped rowversion counter are
/// intentionally outside the log — probe-confirmed against SQL Server
/// 2025 (2026-05-08): both keep advancing even when the writes that
/// consumed their values are rolled back. Off-row LOB chains, by contrast,
/// are reclaimed: a slot entry's <see cref="UndoEntry.Commit"/> returns the
/// chains a committed UPDATE / DELETE superseded to the heap's free-list, and
/// an Insert / InPlaceRewrite entry's <see cref="UndoEntry.Undo"/> frees the
/// chain a rolled-back write allocated. A permanent object's DDL records a
/// <see cref="SchemaChange"/> entry; see <c>docs/transactions.md</c>.
/// </remarks>
/// <param name="reclamation">
/// Defers the reuse of the off-row chains the log frees until no running
/// statement can hold an image naming them; null for a table variable's log,
/// whose rows only its own session reads.
/// </param>
internal sealed class UndoLog(LobReclamation? reclamation)
{
    private readonly List<UndoEntry> entries = [];

    /// <summary>
    /// The next row operation's number for a <c>GENERATED ALWAYS AS
    /// SEQUENCE_NUMBER</c> column, counted from 0 per transaction — this log's
    /// lifetime (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    public long LedgerSequence;

    /// <summary>
    /// Whether this is an auto-commit statement's own log, which a <c>BEGIN
    /// TRANSACTION</c> in a body the statement runs nests in: see
    /// <see cref="TakenOverBy"/>.
    /// </summary>
    public bool JoinsTransaction;

    /// <summary>
    /// The transaction a <c>BEGIN TRANSACTION</c> made of the statement this
    /// is the log of, at two levels: the statement ends the outer one itself.
    /// </summary>
    public SimulatedDbTransaction? TakenOverBy;

    // Set by the first change tracking entry, so a commit that recorded none
    // skips the versioning pass.
    private bool recordsChangeTracking;

    /// <summary>
    /// How many entries changed a row of one of <paramref name="heaps"/>, or —
    /// with <paramref name="temporaryTables"/> — created or dropped a temporary
    /// table: what <c>DBCC OPENTRAN</c> and
    /// <c>sys.dm_tran_database_transactions</c> ask of another session's
    /// transaction. That session may be appending or rolling back meanwhile, so
    /// the entries are walked as they stood, one it has yet to store skipped.
    /// </summary>
    public int Changes(HashSet<Heap> heaps, bool temporaryTables)
    {
        var changes = 0;
        foreach (var stored in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(this.entries))
        {
            if (stored is not { } entry)
                continue;
            if (entry.AffectedHeap is { } heap
                ? heaps.Contains(heap)
                : temporaryTables && entry is TempTableCreation or TempTableRemoval or LocalTempTableCreation or LocalTempTableRemoval)
            {
                changes++;
            }
        }
        return changes;
    }

    // What was rolled back to a savepoint, or to a failed statement's start,
    // wrote, and wrote again undoing it.
    private long undoneLength;

    /// <summary>
    /// About how many bytes real's log holds of the transaction, which decides
    /// the victim of a deadlock: 120 for its beginning, the row and some 100
    /// more for each row put in or taken out, and again for each nonclustered
    /// index, 120 and what it grew or shrank by for one changed in its place
    /// (measured 2026-12-29 against SQL Server 2025 by
    /// <c>database_transaction_log_bytes_used</c>). Past a few thousand entries
    /// the rest count as those did on average. Another session's log is read,
    /// while that session waits, under the lock manager's gate, so the entries
    /// carry their lengths: a read of the heap waits out a write in progress,
    /// which waits for that gate to lock the row it puts in.
    /// </summary>
    public long LogLength()
    {
        const int Walked = 4096;
        var stored = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(this.entries);
        var length = 0L;
        for (var i = 0; i < stored.Length && i < Walked; i++)
            length += stored[i]?.LogLength ?? 0;
        if (stored.Length > Walked)
            length = length / Walked * stored.Length;
        length += this.undoneLength;
        return length == 0 ? 0 : length + 120;
    }

    /// <summary>
    /// The statements of this transaction waiting on their clients whose
    /// reads keep the rows they began with (<see cref="OwnWriteImages"/>);
    /// null while none is. Changed only under its own lock.
    /// </summary>
    public List<OwnWriteImages>? ImageWatchers;

    /// <summary>Registers <paramref name="images"/> for the visible row writes this log records from here on.</summary>
    public void Watch(OwnWriteImages images)
    {
        lock (this.entries)
            this.ImageWatchers = [.. this.ImageWatchers ?? [], images];
    }

    /// <summary>Stops noting writes for <paramref name="images"/>.</summary>
    public void Unwatch(OwnWriteImages images)
    {
        lock (this.entries)
        {
            if (this.ImageWatchers is not { } watchers)
                return;
            List<OwnWriteImages> rest = [.. watchers];
            _ = rest.Remove(images);
            this.ImageWatchers = rest.Count == 0 ? null : rest;
        }
    }

    /// <summary>
    /// Notes, for each <see cref="ImageWatchers"/> entry, that the visible row
    /// at <paramref name="address"/> of <paramref name="heap"/> is about to be
    /// written, <paramref name="before"/> its image now — null for a row being
    /// inserted — and <paramref name="position"/> the log's length before the
    /// write's entries.
    /// </summary>
    public void NoteVisibleWrite(Heap heap, (int Page, int Slot) address, byte[]? before, int position)
    {
        if (this.ImageWatchers is not { } watchers)
            return;
        foreach (var images in watchers)
            images.Note(heap, address, before, position);
    }

    /// <summary>How many nonclustered indexes the <c>UPDATE</c> under way assigns a column of, each row's old and new entry there counting in <see cref="LogLength"/>.</summary>
    public int IndexesRewritten;

    /// <summary>The stored columns of no fixed length the statement under way assigns, and how many images of each it logs; null for none.</summary>
    public List<(int StorageOrdinal, int Images)>? LongColumnsAssigned;

    /// <summary>
    /// What the row being written logs of the values assigned to it that may
    /// stand off it. One the statement leaves as it was counts nothing, though
    /// storing the row again puts it off the row anew.
    /// </summary>
    public int OffRowAssigned;

    /// <summary>What the statement under way logs of a row's values it changes in place.</summary>
    public int RewrittenInPlace;

    /// <summary>Whether the statement under way has said what it logs of the rows it rewrites.</summary>
    public bool Rewrites;

    /// <summary>Ends what the statement under way said of the rows it rewrites.</summary>
    public void EndRewrites() => (this.Rewrites, this.IndexesRewritten, this.LongColumnsAssigned, this.OffRowAssigned, this.RewrittenInPlace) = (false, 0, null, 0, 0);

    // What a rewrite of a row logs past its header: what the row grew or shrank
    // by, the bytes assigned that stand off it, and its entries in the indexes
    // rewritten.
    private int RewriteLength(Heap heap, int oldLength, int newLength) =>
        Math.Abs(newLength - oldLength) + this.TakeOffRowAssigned(heap) + this.RewrittenInPlace + (232 * this.IndexesRewritten);

    private int TakeOffRowAssigned(Heap heap) => heap.TakeOffRowLength() == 0 ? 0 : this.OffRowAssigned;

    // Whether the session's database logs what is written to the heap, as
    // tempdb does a temp table's.
    private static bool IsLoggedHere(Heap heap) => heap.Owner is not { OwningDatabase: null };

    private static int NonclusteredIndexesOf(HeapTable? table)
    {
        var count = 0;
        if (table is not null)
        {
            foreach (var key in table.KeyConstraints)
                count += key.IsClustered ? 0 : 1;
            foreach (var index in table.Indexes)
                count += index.IsClustered ? 0 : 1;
        }
        return count;
    }

    // A row that has outgrown its slot is put in another, as a new one is.
    public void RecordInsert(Heap heap, int pageIndex, int slotIndex, int length) =>
        this.entries.Add(new SlotChange(heap, UndoKind.Insert, pageIndex, slotIndex, length + (this.Rewrites ? this.TakeOffRowAssigned(heap) : heap.TakeOffRowLength()), freeOnCommit: false));

    public void RecordDelete(Heap heap, int pageIndex, int slotIndex, int length, bool freeOnCommit = false) =>
        this.entries.Add(new SlotChange(heap, UndoKind.Delete, pageIndex, slotIndex, length, freeOnCommit));

    public void RecordInPlaceRewrite(Heap heap, int pageIndex, int slotIndex, byte[] oldPayload, int newLength, bool freeOnCommit = false) =>
        this.entries.Add(new SlotRewrite(heap, SlotRewriteKind.InPlaceRewrite, pageIndex, slotIndex, oldPayload, default, default, freeOnCommit) { LengthChange = this.RewriteLength(heap, oldPayload.Length, newLength) });

    public void RecordForwardInstall(Heap heap, int pageIndex, int slotIndex, byte[] oldPayload, (int Page, int Slot) installedTarget, bool freeOnCommit = false) =>
        this.entries.Add(new SlotRewrite(heap, SlotRewriteKind.ForwardInstall, pageIndex, slotIndex, oldPayload, default, installedTarget, freeOnCommit));

    public void RecordForwardRetarget(Heap heap, int pageIndex, int slotIndex, (int Page, int Slot) oldTarget, (int Page, int Slot) newTarget) =>
        this.entries.Add(new SlotRewrite(heap, SlotRewriteKind.ForwardRetarget, pageIndex, slotIndex, [], oldTarget, newTarget, freeOnCommit: false));

    public void RecordForwardedPointerDelete(Heap heap, int pageIndex, int slotIndex, (int Page, int Slot) target) =>
        this.entries.Add(new ForwardedPointerDelete(heap, pageIndex, slotIndex, target));

    /// <summary>
    /// Closes one visible row write — an insert, a delete or an update of the
    /// row at <paramref name="visibleRow"/> — whose entries run from
    /// <paramref name="firstEntry"/> to the end of the log: a forwarded row's
    /// write records two or three entries at physical addresses, none of them
    /// the visible one. <see cref="RollbackTo"/> undoes the group under one
    /// latch hold and journals what it did to the visible row.
    /// </summary>
    public void MarkRowWrite(int firstEntry, (int Page, int Slot) visibleRow)
    {
        var last = this.entries[^1];
        last.VisibleRow = visibleRow;
        last.RowWriteLength = this.entries.Count - firstEntry;
    }

    public void RecordTempTableCreation(ConcurrentDictionary<string, HeapTable> owner, string name) =>
        this.entries.Add(new TempTableCreation(owner, name));

    public void RecordTempTableRemoval(ConcurrentDictionary<string, HeapTable> owner, string name, HeapTable table) =>
        this.entries.Add(new TempTableRemoval(owner, name, table));

    /// <summary>
    /// A local temp table's create and drop go through the session's registry
    /// rather than a plain dictionary, so undoing one also restores which of
    /// the same-named tables a nested scope hides is visible.
    /// </summary>
    public void RecordLocalTempTableCreation(SimulatedDbConnection connection, HeapTable table) =>
        this.entries.Add(new LocalTempTableCreation(connection, table));

    /// <inheritdoc cref="RecordLocalTempTableCreation"/>
    public void RecordLocalTempTableRemoval(SimulatedDbConnection connection, HeapTable table) =>
        this.entries.Add(new LocalTempTableRemoval(connection, table));

    /// <summary>
    /// Records a catalog change to a permanent object — created, altered or
    /// dropped — whose rollback runs <paramref name="undo"/> and then
    /// invalidates every cached plan, since a plan compiled since may name the
    /// object as it stood.
    /// </summary>
    public void RecordSchemaChange(Simulation simulation, Action undo, int logLength = 0)
    {
        this.HoldsSchemaChange = true;
        this.entries.Add(new SchemaChange(simulation, undo, logLength));
    }

    /// <summary>Whether the transaction has changed a definition, taken back since or not.</summary>
    public bool HoldsSchemaChange;

    /// <summary>
    /// Records a Service Broker change — a message sent or received, an
    /// endpoint created or ended, a conversation group locked — whose
    /// rollback runs <paramref name="undo"/> and whose commit runs
    /// <paramref name="commit"/>, which publishes the change to other
    /// sessions (see <see cref="BrokerRuntime"/>).
    /// </summary>
    public void RecordBrokerChange(Action undo, Action commit) =>
        this.entries.Add(new BrokerChange(undo, commit));

    /// <summary>
    /// Records an object event's closing phase: <paramref name="commit"/>
    /// fires as the transaction commits — a log's in the reverse of the order
    /// recorded, as real closes them — and <paramref name="rollback"/> as it
    /// rolls back past it (see <c>XeObjectEvents</c>).
    /// </summary>
    public void RecordObjectEvent(Action commit, Action rollback)
    {
        this.entries.Add(new ObjectEventPhase(commit, rollback));
        this.recordsObjectEvents = true;
    }

    /// <summary>
    /// Records a <c>DBCC CHECKIDENT</c> reseed, which a rollback undoes
    /// (probed 2026-09-24 against SQL Server 2025) though a generated value
    /// never is.
    /// </summary>
    public void RecordIdentityReseed(IdentityState state, (Int128? HighWaterMark, Int128? ReseededStart) snapshot) =>
        this.entries.Add(new IdentityReseed(state, snapshot));

    /// <summary>
    /// Records a row's prior <see cref="Heap.Uniquifiers"/> entry (0 for none)
    /// before a clustered-key update redraws it, so a rollback restores the
    /// row's cursor identity.
    /// </summary>
    public void RecordUniquifier(Heap heap, (int Page, int Slot) address, long previous) =>
        this.entries.Add(new UniquifierChange(heap, address, previous));

    /// <summary>
    /// Records <paramref name="versions"/> a <c>SWITCH</c> set aside
    /// (<see cref="VersionStore.SetAsideVersions"/>), whose off-row chains
    /// nobody can read once it commits.
    /// </summary>
    public void RecordVersionsSetAside(List<HistoricalVersion> versions)
    {
        if (versions.Count != 0)
            this.entries.Add(new VersionsSetAside(versions));
    }

    /// <summary>Records a <c>TRUNCATE</c>, which swapped out all <paramref name="heap"/> held.</summary>
    public void RecordTruncation(Heap heap, List<HeapPage> oldPages, List<HeapLobPage> oldLobPages, HashSet<(int Page, int Slot)> oldForwardTargets, Heap.LobPageSet oldLobSet, (IdentityState State, (Int128? HighWaterMark, Int128? ReseededStart) Position)[] identitySnapshots)
    {
        this.entries.Add(new HeapTruncation(heap, oldPages, oldLobPages, oldForwardTargets, oldLobSet, identitySnapshots));
        this.recordsTruncation = true;
    }

    /// <summary>Set once the log records a <c>TRUNCATE</c>, whose heap's earlier entries commit as nothing (see <see cref="Commit"/>).</summary>
    private bool recordsTruncation;

    /// <summary>
    /// Records a write to a change-tracked table, published with its
    /// transaction's version when the log commits and dropped when the write
    /// rolls back.
    /// </summary>
    public void RecordChangeTracking(PendingRowChange change)
    {
        this.recordsChangeTracking = true;
        this.entries.Add(new ChangeTrackingRow(change));
    }

    /// <summary>
    /// Records a write to a table under change data capture, queued for its
    /// database's capture when the log commits and dropped when the write
    /// rolls back.
    /// </summary>
    public void RecordCapture(CapturedWrite write)
    {
        this.capturedFrom ??= DateTime.UtcNow;
        this.entries.Add(new CapturedRow(write));
    }

    /// <summary>When the first captured write was recorded, null while there is none.</summary>
    private DateTime? capturedFrom;

    private void QueueCaptured(DateTime begunAt)
    {
        var databases = new List<(ChangeDataCapture Capture, List<CapturedWrite> Writes)>(1);
        foreach (var entry in this.entries)
        {
            if (entry is not CapturedRow { Write: var write } || write.Table.OwningDatabase?.ChangeDataCapture is not { } capture)
                continue;
            var at = databases.FindIndex(held => held.Capture == capture);
            if (at < 0)
                databases.Add((capture, [write]));
            else
                databases[at].Writes.Add(write);
        }
        foreach (var (capture, writes) in databases)
            capture.Enqueue(writes, begunAt);
    }

    /// <summary>
    /// Records a row write to a table whose database keeps a log
    /// (<see cref="Database.KeepsLog"/>), published as part of its
    /// transaction's <see cref="Backup.LoggedCommit"/> when the log commits
    /// and dropped when the write rolls back.
    /// </summary>
    public void RecordLoggedRow(Database database, HeapTable table, Backup.LoggedRowChange change)
    {
        this.recordsLog = true;
        this.entries.Add(new LoggedRow(database, table, change));
    }

    // Set by the first logged row, so a commit that wrote none in a logging
    // database skips the publishing pass.
    private bool recordsLog;

    // Set by the first object event, so a commit that recorded none skips
    // the closing pass.
    private bool recordsObjectEvents;

    /// <summary>
    /// Appends one <see cref="Backup.LoggedCommit"/> to each logging database
    /// this transaction wrote rows in, its rows in write order and each written table's identity positions as the commit
    /// leaves them.
    /// </summary>
    private void PublishLog(LogCommitDetails details)
    {
        var commits = new List<(Database Database, Backup.LoggedCommit Commit, List<HeapTable> Tables)>(1);
        var now = DateTime.UtcNow;
        foreach (var entry in this.entries)
        {
            if (entry is LoggedRow row)
            {
                var (_, commit, tables) = CommitFor(row.Database);
                commit.Rows.Add(row.Change);
                if (!tables.Contains(row.Table))
                    tables.Add(row.Table);
            }
        }
        foreach (var (database, commit, tables) in commits)
        {
            foreach (var table in tables)
            {
                for (var c = 0; c < table.Columns.Length; c++)
                {
                    if (table.Columns[c].Identity is { } identity)
                    {
                        var (highWaterMark, reseededStart) = identity.ReseedSnapshot();
                        commit.Identities.Add((table.ObjectId, c, highWaterMark, reseededStart));
                    }
                }
            }
            database.AppendToLog(commit);
        }

        (Database Database, Backup.LoggedCommit Commit, List<HeapTable> Tables) CommitFor(Database database)
        {
            foreach (var held in commits)
            {
                if (held.Database == database)
                    return held;
            }
            var added = (database, new Backup.LoggedCommit
            {
                CommitUtc = now,
                MarkName = details.MarkName,
                MarkDescription = details.MarkDescription,
                MarkUtc = details.MarkUtc,
            }, new List<HeapTable>());
            commits.Add(added);
            return added;
        }
    }

    /// <summary>
    /// The databases whose tables this log changed rows of, in first-write
    /// order: where a marked transaction's mark goes.
    /// </summary>
    public List<Database> WrittenDatabases()
    {
        var databases = new List<Database>(1);
        foreach (var entry in this.entries)
        {
            if (entry.AffectedHeap?.Owner?.OwningDatabase is { } database && !databases.Contains(database))
                databases.Add(database);
        }
        return databases;
    }

    /// <summary>
    /// Records a truncation of a change-tracked table, which on commit forgets
    /// the table's history and raises its minimum valid version.
    /// </summary>
    public void RecordChangeTrackingTruncation(TableChangeTracking tracking, Database database)
    {
        this.recordsChangeTracking = true;
        this.entries.Add(new ChangeTrackingTruncation(tracking, database));
    }

    /// <summary>
    /// Whether this log holds an uncommitted change to the tracked row
    /// <paramref name="key"/> — which <c>CHANGETABLE(VERSION …)</c> reports as
    /// a NULL version inside the writing transaction.
    /// </summary>
    public bool HasPendingChange(TableChangeTracking tracking, Parser.SqlValueKey key)
    {
        if (!this.recordsChangeTracking)
            return false;
        foreach (var entry in this.entries)
        {
            if (entry is ChangeTrackingRow row && ReferenceEquals(row.Change.Tracking, tracking) && key.Equals(new Parser.SqlValueKey(row.Change.Key)))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Current end-of-log position, captured by callers as a marker before a
    /// scope of mutations so a later <see cref="RollbackTo"/> can undo only
    /// that scope. Used both for statement-level atomicity (marker = position
    /// at statement start) and for explicit transactions where a failed
    /// statement undoes its own writes without disturbing prior committed-
    /// to-the-tx writes.
    /// </summary>
    public int Position => this.entries.Count;

    /// <summary>
    /// Walks the log in LIFO order from the current end down to (and not
    /// including) <paramref name="position"/>, applying the inverse
    /// operation for each entry, and trims the log to that length. A
    /// position of 0 unwinds the entire log (equivalent to
    /// <see cref="Rollback"/>). A position past the end is already undone:
    /// an error inside a trigger body can roll the whole transaction back
    /// before the firing statement unwinds to the marker it took.
    /// </summary>
    public void RollbackTo(int position)
    {
        if (position >= this.entries.Count)
            return;
        // Not looked up, as each row's length would have to be: a small row's.
        this.undoneLength += 230L * (this.entries.Count - position);

        // Undo rewinds heap state by mutating pages directly, so each row
        // write's group is undone under one latch hold that also journals the
        // reversal (Heap.JournalUndoneRowWrite): a seek cache replays it like
        // any write instead of rebuilding from a scan, and no reader sees the
        // rewound row at a generation whose journal lacks it. Two cases
        // invalidate the journal under the hold instead: an entry that changes
        // heap state wholesale (a TRUNCATE), and a heap whose undone row writes
        // outnumber what its journal keeps, whose replay would find it trimmed.
        // Invalidating once the whole log was unwound left a window in which a
        // seek read the cache at the generation it was built for while the
        // heap already held a restored row the cache lacked: a concurrent
        // scan's key order missed the row.
        var overrun = this.HeapsOverrunningSeekJournal(position);
        for (var i = this.entries.Count - 1; i >= position;)
        {
            var entry = this.entries[i];
            if (entry.RowWriteLength != 0)
            {
                Debug.Assert(i - entry.RowWriteLength + 1 >= position, "A rollback marker never falls inside one row write.");
                var heap = entry.AffectedHeap!;
                using var latch = heap.EnterLatch();
                var journaled = heap.SeekJournalActive && overrun?.Contains(heap) != true;
                // A read that looked a key up while this write was in flight
                // looks again once it is back (HeapTable.KeysPutBack).
                var shared = heap.Owner is { IsTableVariable: false } table ? table : null;
                var before = journaled || shared is not null ? heap.VisibleRowImage(entry.VisibleRow) : null;
                for (var end = i - entry.RowWriteLength; i > end; i--)
                    this.entries[i].Undo(reclamation);
                var after = journaled || shared is not null ? heap.VisibleRowImage(entry.VisibleRow) : null;
                Volatile.Write(ref heap.RowsChanged, heap.RowsChanged + 1);
                if (journaled || !heap.SeekJournalActive)
                    heap.JournalUndoneRowWrite(entry.VisibleRow, before, after);
                else
                    heap.InvalidateSeekJournal();
                // Counted once the heap's generation has moved: a reader that
                // finds it counted then brings its seek cache up to the undo,
                // where one between the two would seek the cache as it was and
                // take the count for one it had seen.
                if (shared is not null && after is not null && (before is null || shared.KeysDiffer(before, after)))
                    _ = Interlocked.Increment(ref shared.KeysPutBack);
            }
            else if (entry.AffectedHeap is { } heap)
            {
                using var latch = heap.EnterLatch();
                entry.Undo(reclamation);
                heap.InvalidateSeekJournal();
                i--;
            }
            else
            {
                entry.Undo(reclamation);
                i--;
            }
        }

        this.entries.RemoveRange(position, this.entries.Count - position);
        if (this.ImageWatchers is { } watchers)
        {
            foreach (var images in watchers)
                images.Forget(position);
        }
    }

    // The heaps whose row writes past `position` outnumber the events their
    // seek journal keeps; null when no heap's can (the log is shorter than the
    // smallest journal).
    private HashSet<Heap>? HeapsOverrunningSeekJournal(int position)
    {
        if (this.entries.Count - position <= 512)
            return null;
        var counts = new Dictionary<Heap, int>();
        for (var i = position; i < this.entries.Count; i++)
        {
            if (this.entries[i] is { RowWriteLength: not 0, AffectedHeap: { } heap })
                CollectionsMarshal.GetValueRefOrAddDefault(counts, heap, out _)++;
        }
        HashSet<Heap>? overrun = null;
        foreach (var (heap, count) in counts)
        {
            if (!heap.HasSeekJournalRoom(count))
                _ = (overrun ??= []).Add(heap);
        }
        return overrun;
    }

    /// <summary>
    /// Convenience — full rollback to position 0. Equivalent to
    /// <c>RollbackTo(0)</c>.
    /// </summary>
    public void Rollback() => RollbackTo(0);

    /// <summary>
    /// Finalizes the log on transaction commit: each entry's
    /// <see cref="UndoEntry.Commit"/> runs (reclaiming the off-row LOB chains
    /// a committed UPDATE / DELETE superseded, where the entry was recorded
    /// with <c>freeOnCommit</c>), then all entries are discarded. The heap
    /// writes themselves stay — the log's only remaining job at commit is to
    /// hand back the storage the superseded rows no longer need. Replaces the
    /// former discard-only <c>Clear</c>; rollback still goes through
    /// <see cref="Rollback"/> / <see cref="RollbackTo"/>, which never call
    /// <see cref="UndoEntry.Commit"/>.
    /// </summary>
    public void Commit(LogCommitDetails details = default)
    {
        if (this.recordsChangeTracking)
        {
            PublishChangeTracking();
            this.recordsChangeTracking = false;
        }
        if (this.capturedFrom is { } begunAt)
        {
            this.QueueCaptured(begunAt);
            this.capturedFrom = null;
        }
        if (this.recordsLog)
        {
            this.PublishLog(details);
            this.recordsLog = false;
        }
        // A row write ahead of a TRUNCATE of its heap names a slot of the
        // pages the truncation dropped wholesale, its off-row chains with
        // them: the address now names another row, if any, so it commits as
        // nothing.
        var truncatedLater = this.recordsTruncation ? this.EntriesAheadOfATruncation() : null;
        this.recordsTruncation = false;
        for (var i = 0; i < this.entries.Count; i++)
        {
            if (truncatedLater is null || !truncatedLater[i])
                this.entries[i].Commit(reclamation);
        }
        if (this.recordsObjectEvents)
        {
            this.recordsObjectEvents = false;
            for (var i = this.entries.Count - 1; i >= 0; i--)
            {
                if (this.entries[i] is ObjectEventPhase phase)
                    phase.Committed();
            }
        }
        this.entries.Clear();
    }

    /// <summary>Which entries write a heap a later entry truncates.</summary>
    private bool[] EntriesAheadOfATruncation()
    {
        var ahead = new bool[this.entries.Count];
        var truncated = new HashSet<Heap>(ReferenceEqualityComparer.Instance);
        for (var i = this.entries.Count - 1; i >= 0; i--)
        {
            var entry = this.entries[i];
            if (entry is HeapTruncation && entry.AffectedHeap is { } heap)
                _ = truncated.Add(heap);
            else
                ahead[i] = entry.AffectedHeap is { } written && truncated.Contains(written);
        }
        return ahead;
    }

    /// <summary>
    /// Gives each database whose tracked tables this transaction changed one
    /// new version, and publishes the changes under it in log order. A
    /// truncation alone draws no version (probed 2026-09-27 against SQL
    /// Server 2025), so its minimum valid version is the one current before
    /// the transaction's own.
    /// </summary>
    private void PublishChangeTracking()
    {
        var databases = new List<Database>(1);
        foreach (var entry in this.entries)
        {
            var database = entry switch
            {
                ChangeTrackingRow row => row.Change.Database,
                ChangeTrackingTruncation truncation => truncation.Database,
                _ => null,
            };
            if (database is not null && !databases.Contains(database))
                databases.Add(database);
        }
        foreach (var database in databases)
            database.CommitChangeTracking(version => this.PublishChangeTracking(database, version));
    }

    // Applies this log's tracked changes to one database under the version
    // its commit draws; returns whether any change drew it.
    private bool PublishChangeTracking(Database database, long version)
    {
        var drawn = false;
        foreach (var entry in this.entries)
        {
            switch (entry)
            {
                case ChangeTrackingRow row when row.Change.Database == database:
                    row.Change.Tracking.Apply(row.Change, version);
                    drawn = true;
                    break;
                case ChangeTrackingTruncation truncation when truncation.Database == database:
                    truncation.Tracking.Reset(version - 1);
                    break;
                default:
                    break;
            }
        }
        return drawn;
    }

    /// <summary>
    /// Reads the row at <paramref name="page"/>/<paramref name="slot"/>
    /// (dereferencing one level of forwarding) and returns its off-row LOB
    /// chains to the heap's free-list. No-op when the heap carries no
    /// reclaim layout (no off-row-capable column, or a bare scratch heap).
    /// </summary>
    private static void FreeChainsAtSlot(Heap heap, int page, int slot, LobReclamation? reclamation)
    {
        if (heap.ReclaimColumns is null)
            return;
        var bytes = heap.ReadSlotBytes(page, slot);
        if (bytes is not null)
            FreeChainsInBytes(heap, bytes, reclamation);
    }

    /// <summary>Frees the off-row LOB chains referenced by an already-materialized row image.</summary>
    private static void FreeChainsInBytes(Heap heap, ReadOnlySpan<byte> rowBytes, LobReclamation? reclamation)
    {
        if (heap.ReclaimColumns is not { } columns)
            return;
        var heads = new List<int>(1);
        RowDecoder.CollectLobHeads(columns, rowBytes, heads);
        for (var i = 0; i < heads.Count; i++)
            heap.RetireLobChain(heads[i], reclamation);
    }

    private abstract class UndoEntry
    {
        public abstract void Undo(LobReclamation? reclamation);

        /// <summary>
        /// The heap this entry mutates, or null for entries that touch no heap
        /// (temp-table DDL). <see cref="RollbackTo"/> journals or invalidates
        /// the heap's seek journal under the latch hold its undo runs in.
        /// </summary>
        public virtual Heap? AffectedHeap => null;

        /// <summary>What the entry adds to <see cref="UndoLog.LogLength"/>; nothing for one that records no write of its own.</summary>
        public virtual long LogLength => 0;

        /// <summary>
        /// On the last entry of a row write's group (<see cref="MarkRowWrite"/>),
        /// the group's entry count, with the visible row it wrote in
        /// <see cref="VisibleRow"/>; 0 on every other entry.
        /// </summary>
        public int RowWriteLength;

        public (int Page, int Slot) VisibleRow;

        /// <summary>
        /// Runs when the enclosing transaction commits. Default no-op; the
        /// slot-mutation entries override it to reclaim superseded LOB chains.
        /// </summary>
        public virtual void Commit(LobReclamation? reclamation)
        {
        }
    }

    private sealed class SlotChange(Heap heap, UndoKind kind, int pageIndex, int slotIndex, int length, bool freeOnCommit) : UndoEntry
    {
        public readonly Heap Heap = heap;
        public readonly UndoKind Kind = kind;
        public readonly int PageIndex = pageIndex;
        public readonly int SlotIndex = slotIndex;
        public readonly bool FreeOnCommit = freeOnCommit;

        public override Heap? AffectedHeap => this.Heap;

        public readonly int Length = length;

        public override long LogLength => !IsLoggedHere(this.Heap) ? 0
            : (this.Kind == UndoKind.Insert ? 100 : 96) + this.Length + (116L * NonclusteredIndexesOf(this.Heap.Owner));

        public override void Undo(LobReclamation? reclamation)
        {
            using var latch = this.Heap.EnterLatch();
            var page = this.Heap.Pages[this.PageIndex];
            switch (this.Kind)
            {
                case UndoKind.Insert:
                    // The row this INSERT created is being unwound; its off-row
                    // chains were allocated by the rolled-back statement and no
                    // surviving row, undo entry, or version references them.
                    // Rollback is terminal — the row can't come back and an
                    // uncommitted insert is invisible to every snapshot — so the
                    // slot is reclaimable just like a committed DELETE's: mark it
                    // so Compact packs the row-payload bytes away and later
                    // inserts reuse the space, instead of leaking a slot's worth
                    // of bytes per rolled-back insert.
                    FreeChainsAtSlot(this.Heap, this.PageIndex, this.SlotIndex, reclamation);
                    page.DeleteSlot(this.SlotIndex);
                    page.MarkSlotReclaimable(this.SlotIndex);
                    this.Heap.MarkPageReclaimable(this.PageIndex);
                    break;
                case UndoKind.Delete:
                    // Un-tombstone: the row (and its chains) become live again,
                    // so nothing is freed here.
                    page.UndeleteSlot(this.SlotIndex);
                    this.Heap.NoteSlotLive(this.PageIndex);
                    break;
            }
        }

        public override void Commit(LobReclamation? reclamation)
        {
            if (this.Kind != UndoKind.Delete)
                return;
            // A committed DELETE's row is permanently gone. Reclaim its off-row
            // LOB chains when no version owns them (freeOnCommit = versioning was
            // off), and mark its heap-page slot reclaimable so compaction can
            // pack away the row-payload bytes and reuse the space — independent
            // of versioning, since snapshot history reads a version-store copy,
            // not the live (now tombstoned) slot.
            using var latch = this.Heap.EnterLatch();
            if (this.FreeOnCommit)
            {
                FreeChainsAtSlot(this.Heap, this.PageIndex, this.SlotIndex, reclamation);
                // A version of the row keeps its place among those sharing its
                // key, which a snapshot's cursor finds it by.
                _ = this.Heap.Uniquifiers?.TryRemove((this.PageIndex, this.SlotIndex), out _);
            }
            this.Heap.Pages[this.PageIndex].MarkSlotReclaimable(this.SlotIndex);
            this.Heap.MarkPageReclaimable(this.PageIndex);
        }
    }

    /// <summary>
    /// Undo entry for an UPDATE flavor recorded by <see cref="Heap.UpdateAt"/>.
    /// See <see cref="SlotRewriteKind"/> for the per-variant inverse.
    /// <c>SecondaryTarget</c> carries the installed target on ForwardInstall and
    /// the new target on ForwardRetarget; <c>OldTarget</c> carries the
    /// pre-UPDATE forward target on ForwardRetarget.
    /// </summary>
    private sealed class SlotRewrite(Heap heap, SlotRewriteKind kind, int pageIndex, int slotIndex, byte[] oldPayload, (int Page, int Slot) oldTarget, (int Page, int Slot) secondaryTarget, bool freeOnCommit) : UndoEntry
    {
        public readonly Heap Heap = heap;
        public readonly SlotRewriteKind Kind = kind;
        public readonly int PageIndex = pageIndex;
        public readonly int SlotIndex = slotIndex;
        public readonly byte[] OldPayload = oldPayload;
        public readonly (int Page, int Slot) OldTarget = oldTarget;
        public readonly (int Page, int Slot) SecondaryTarget = secondaryTarget;
        public readonly bool FreeOnCommit = freeOnCommit;

        public override Heap? AffectedHeap => this.Heap;

        public int LengthChange;

        public override long LogLength => IsLoggedHere(this.Heap) ? 120 + this.LengthChange : 0;

        public override void Undo(LobReclamation? reclamation)
        {
            using var latch = this.Heap.EnterLatch();
            var page = this.Heap.Pages[this.PageIndex];
            switch (this.Kind)
            {
                case SlotRewriteKind.InPlaceRewrite:
                    // At this point the slot holds the (rolled-back) new payload;
                    // free its chains before overwriting with the old image,
                    // whose chains were never freed (Commit didn't run).
                    FreeChainsAtSlot(this.Heap, this.PageIndex, this.SlotIndex, reclamation);
                    page.RewriteSlotInPlace(this.SlotIndex, this.OldPayload);
                    break;
                case SlotRewriteKind.ForwardInstall:
                    // The new payload lives at the installed target; its chains
                    // ride that target's paired Insert entry (freed there on
                    // rollback). Here we only restore the original slot's old
                    // image — its chains stay live, so nothing is freed.
                    page.ClearForward(this.SlotIndex);
                    page.RewriteSlotInPlace(this.SlotIndex, this.OldPayload);
                    this.Heap.UnregisterForwardTargetForUndo(this.SecondaryTarget);
                    break;
                case SlotRewriteKind.ForwardRetarget:
                    // Pointer-only swap; the old target's chains ride its paired
                    // Delete entry and the new target's its paired Insert entry.
                    page.RewriteForward(this.SlotIndex, this.OldTarget);
                    this.Heap.SwapForwardTargetForUndo(this.OldTarget, this.SecondaryTarget);
                    break;
            }
        }

        public override void Commit(LobReclamation? reclamation)
        {
            // InPlaceRewrite / ForwardInstall both supersede the original
            // row, whose pre-update image is OldPayload — reclaim its off-row
            // chains when no version owns them. ForwardRetarget carries no
            // superseded payload of its own (its old target rides a Delete).
            if (this.FreeOnCommit && this.Kind != SlotRewriteKind.ForwardRetarget)
                FreeChainsInBytes(this.Heap, this.OldPayload, reclamation);
        }
    }

    /// <summary>
    /// Undo entry for the forwarding-pointer half of a forwarded-row DELETE
    /// (the relocated target is handled by a paired <see cref="UndoKind.Delete"/>
    /// <see cref="SlotChange"/>). The pointer slot holds a forward pointer, not a
    /// row, so commit reclaims only its directory slot — never decoding it for
    /// LOB chains — and undo resurrects the pointer and re-registers the target.
    /// </summary>
    private sealed class ForwardedPointerDelete(Heap heap, int pageIndex, int slotIndex, (int Page, int Slot) target) : UndoEntry
    {
        public readonly Heap Heap = heap;
        public readonly int PageIndex = pageIndex;
        public readonly int SlotIndex = slotIndex;
        public readonly (int Page, int Slot) Target = target;

        public override Heap? AffectedHeap => this.Heap;

        public override void Undo(LobReclamation? reclamation)
        {
            using var latch = this.Heap.EnterLatch();
            this.Heap.Pages[this.PageIndex].UndeleteSlot(this.SlotIndex);
            this.Heap.NoteSlotLive(this.PageIndex);
            this.Heap.ReinstateForwardTargetForUndo(this.Target);
        }

        public override void Commit(LobReclamation? reclamation)
        {
            using var latch = this.Heap.EnterLatch();
            this.Heap.Pages[this.PageIndex].MarkSlotReclaimable(this.SlotIndex);
            this.Heap.MarkPageReclaimable(this.PageIndex);
        }
    }

    private sealed class UniquifierChange(Heap heap, (int Page, int Slot) address, long previous) : UndoEntry
    {
        public override void Undo(LobReclamation? reclamation) => heap.RestoreUniquifier(address, previous);
    }

    private sealed class BrokerChange(Action undo, Action commit) : UndoEntry
    {
        public override void Undo(LobReclamation? reclamation) => undo();

        public override void Commit(LobReclamation? reclamation) => commit();
    }

    private sealed class ObjectEventPhase(Action commit, Action rollback) : UndoEntry
    {
        public override void Undo(LobReclamation? reclamation) => rollback();

        public void Committed() => commit();
    }

    // Putting the versions back is the rollback of what set them aside.
    private sealed class VersionsSetAside(List<HistoricalVersion> versions) : UndoEntry
    {
        public override void Undo(LobReclamation? reclamation)
        {
        }

        public override void Commit(LobReclamation? reclamation)
        {
            foreach (var version in versions)
                VersionStore.FreeVersionChains(version, reclamation);
        }
    }

    private sealed class IdentityReseed(IdentityState state, (Int128? HighWaterMark, Int128? ReseededStart) snapshot) : UndoEntry
    {
        public override void Undo(LobReclamation? reclamation) => state.RestoreReseed(snapshot);
    }

    private sealed class TempTableCreation(ConcurrentDictionary<string, HeapTable> owner, string name) : UndoEntry
    {
        public readonly ConcurrentDictionary<string, HeapTable> Owner = owner;
        public readonly string Name = name;

        public override void Undo(LobReclamation? reclamation) => this.Owner.TryRemove(this.Name, out _);
    }

    private sealed class LocalTempTableCreation(SimulatedDbConnection connection, HeapTable table) : UndoEntry
    {
        public readonly SimulatedDbConnection Connection = connection;
        public readonly HeapTable Table = table;

        public override void Undo(LobReclamation? reclamation) => this.Connection.RemoveTempTable(this.Table);
    }

    private sealed class LocalTempTableRemoval(SimulatedDbConnection connection, HeapTable table) : UndoEntry
    {
        public readonly SimulatedDbConnection Connection = connection;
        public readonly HeapTable Table = table;

        public override void Undo(LobReclamation? reclamation) => this.Connection.ReinstateTempTable(this.Table);
    }

    // A logged row has nothing to undo either: dropping the entry is the
    // rollback, which takes the row out of its transaction's commit.
    private sealed class LoggedRow(Database database, HeapTable table, Backup.LoggedRowChange change) : UndoEntry
    {
        public readonly Database Database = database;
        public readonly HeapTable Table = table;
        public readonly Backup.LoggedRowChange Change = change;

        public override void Undo(LobReclamation? reclamation)
        {
        }
    }

    // Neither change tracking entry has anything to undo: dropping the entry
    // is the rollback.
    private sealed class ChangeTrackingRow(PendingRowChange change) : UndoEntry
    {
        public readonly PendingRowChange Change = change;

        public override void Undo(LobReclamation? reclamation)
        {
        }
    }

    private sealed class CapturedRow(CapturedWrite write) : UndoEntry
    {
        public readonly CapturedWrite Write = write;

        public override void Undo(LobReclamation? reclamation)
        {
        }
    }

    private sealed class ChangeTrackingTruncation(TableChangeTracking tracking, Database database) : UndoEntry
    {
        public readonly TableChangeTracking Tracking = tracking;

        public readonly Database Database = database;

        public override void Undo(LobReclamation? reclamation)
        {
        }
    }

    private sealed class SchemaChange(Simulation simulation, Action undo, int logLength) : UndoEntry
    {
        public override long LogLength => logLength;

        public readonly Simulation Simulation = simulation;
        public readonly Action Reverse = undo;

        public override void Undo(LobReclamation? reclamation)
        {
            this.Reverse();
            this.Simulation.BumpSchemaVersion();
        }
    }

    private sealed class TempTableRemoval(ConcurrentDictionary<string, HeapTable> owner, string name, HeapTable table) : UndoEntry
    {
        public readonly ConcurrentDictionary<string, HeapTable> Owner = owner;
        public readonly string Name = name;
        public readonly HeapTable Table = table;

        public override void Undo(LobReclamation? reclamation) => this.Owner[this.Name] = this.Table;
    }

    /// <summary>
    /// Records a <c>TRUNCATE TABLE</c> against <paramref name="heap"/>. The
    /// snapshots are the pre-truncate <see cref="Heap.Pages"/> /
    /// <see cref="Heap.LobPages"/> list contents and each identity column's
    /// pre-truncate position, a <c>DBCC CHECKIDENT</c> reseed still pending
    /// included. Undo splices the snapshot lists back
    /// into the live heap and restores each identity state — probe-
    /// confirmed against SQL Server 2025 that a rollback after TRUNCATE
    /// restores both the row data AND the identity counter (distinct from
    /// the simulator's general "identity bypasses the log" rule, which
    /// applies to INSERT only).
    /// </summary>
    private sealed class HeapTruncation(Heap heap, List<HeapPage> oldPages, List<HeapLobPage> oldLobPages, HashSet<(int Page, int Slot)> oldForwardTargets, Heap.LobPageSet oldLobSet, (IdentityState State, (Int128? HighWaterMark, Int128? ReseededStart) Position)[] identitySnapshots) : UndoEntry
    {
        public override long LogLength => 800;

        public override Heap? AffectedHeap => heap;

        public override void Undo(LobReclamation? reclamation)
        {
            using var latch = heap.EnterLatch();
            heap.Pages.Replace(oldPages);
            _ = heap.RecomputeRowCount();
            heap.LobPages.Clear();
            heap.LobPages.AddRange(oldLobPages);
            heap.RestoreForwardTargets(oldForwardTargets);
            // The restored LobPages are indexed by their original positions, so
            // the pre-truncate free-list indices are valid again.
            heap.LobSet = oldLobSet;
            // The restored pages carry their slots' reclaimable bits, so rescan
            // to reconstruct the candidate set.
            heap.RebuildReclaimablePages();
            for (var i = 0; i < identitySnapshots.Length; i++)
                identitySnapshots[i].State.RestoreReseed(identitySnapshots[i].Position);
        }
    }
}

/// <summary>
/// What a committing transaction tells its <see cref="UndoLog"/> for the
/// databases' logs (<see cref="Backup.DatabaseLog"/>): the mark a <c>BEGIN
/// TRAN name WITH MARK</c> placed. The default is an auto-commit
/// statement's, which places none.
/// </summary>
internal readonly struct LogCommitDetails(string? markName, string? markDescription, DateTime markUtc)
{
    public readonly string? MarkName = markName;
    public readonly string? MarkDescription = markDescription;
    public readonly DateTime MarkUtc = markUtc;
}
