using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

internal sealed partial class Selection
{
    /// <summary>
    /// An ordered scan's place in the index it reads. Real's scan reads the
    /// index as it goes: it returns the row standing next past its position,
    /// whatever other sessions have moved, inserted or deleted meanwhile, so a
    /// row moved ahead of it is returned there, a second time if it was read
    /// before, one moved behind it isn't, and nothing at or behind the position
    /// is read again (probed 2026-12-24 against SQL Server 2025, reads held up
    /// twice between rows by locks their <c>WHERE</c> waits on).
    /// <para>
    /// So the position is all that is kept. The rows past it are read ahead in
    /// runs (<see cref="HeapSeekCache.RowsPast"/>), each good until the heap is
    /// written, and read again from the position then; a run read short costs a
    /// search of the index, so a scan beside steady writers pays for one
    /// per row and still gets on.
    /// </para>
    /// <para>
    /// The keys an open transaction has taken away are missing from the index
    /// here, where real keeps them as ghosts under that transaction's X, so
    /// they are met apart (<see cref="AwaitKeysInFlight"/>).
    /// </para>
    /// <para>
    /// With <paramref name="directions"/> it reads a whole index as that stands
    /// (<see cref="HeapSeekCache.RowsPast"/>), and <paramref name="descending"/>
    /// says that it does so backward.
    /// </para>
    /// </summary>
    private sealed class KeyOrderScan(
        HeapSeekCache cache, HeapTable table, HeapColumn[] schema, Heap? lobStore, int[] ordinals, SqlType[] commons,
        SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, bool descending, bool[]? directions = null)
    {
        private readonly Heap heap = table.Heap;

        // The run being read, whether a key put back since makes it one to read
        // again though the heap stands as it did, the next of its rows, and how
        // many rows to ask for when it ends: more each time one is read to its
        // end.
        private KeyRun? run;
        private bool outdated;
        private int next;
        private int limit = FirstRun;

        private const int FirstRun = 16;
        private const int LongestRun = 4096;

        // The row passed last, null as the scan begins.
        private KeyPosition? passed;

        // Whether no two rows share a key as the scan compares it, asked for
        // only once something other than the first run needs it.
        private bool? unique;

        private bool IsUnique => this.unique ??= HoldsUniqueKey(table, [.. ordinals]) && this.KeepsKeysApart();

        private bool KeepsKeysApart()
        {
            for (var i = 0; i < ordinals.Length; i++)
            {
                if (!SqlType.KeepsKeyOrder(schema[ordinals[i]].Type, commons[i]))
                    return false;
            }
            return true;
        }

        // The keys past the position that other sessions' open transactions
        // have taken away, or are about to, each with its row's lock, in the
        // order the scan reads; the next to meet; HeapTable.RowsSuperseded as
        // they were gathered; and HeapTable.KeysPutBack as of the run.
        private List<(KeyPosition At, LockResource Lock)>? inFlight;
        private int nextInFlight;
        private long gatheredThrough = -1;
        private long putBack;

        // The rows read of an index that lets two share a key, the first apart,
        // the latest MostRecent of the rest and where the next goes, and, once
        // one had to be looked for, the keys that tell all of them apart.
        private byte[]? firstRead;
        private List<byte[]>? recentlyRead;
        private int replaces;
        private HashSet<SqlValueKey>? keysRead;
        private long began;

        private const int MostRecent = 4096;

        /// <summary>
        /// Notes <paramref name="image"/> as read. Rows sharing a key stand here
        /// in the order of their addresses, where real's index goes on by what
        /// locates them, so one deleted and inserted again under the same key
        /// comes up ahead of the scan, which has read it
        /// (<see cref="WasRead"/>).
        /// </summary>
        public void NoteRead(byte[] image)
        {
            if (this.unique == true)
                return;
            if (this.keysRead is { } keys)
                this.AddKey(keys, image);
            else if (this.firstRead is null)
                (this.firstRead, this.began) = (image, this.run!.Generation);
            else if ((this.recentlyRead ??= []).Count < MostRecent)
                this.recentlyRead.Add(image);
            else
                this.recentlyRead[this.replaces++ % MostRecent] = image;
        }

        /// <summary>Whether the row <paramref name="image"/> of <paramref name="row"/> is one the scan has read, at another address, under the key it stands at.</summary>
        public bool WasRead(KeyPosition row, byte[] image) =>
            this.firstRead is not null && this.unique != true && this.began != Volatile.Read(ref this.heap.MutationGeneration)
            && this.passed is { } last && HeapSeekCache.CompareKeys(row.Key, last.Key) == 0 && this.IsAmongRead(image);

        private bool IsAmongRead(byte[] image)
        {
            if (this.keysRead is not { } keys)
            {
                this.keysRead = keys = [];
                this.AddKey(keys, this.firstRead!);
                this.recentlyRead?.ForEach(read => this.AddKey(keys, read));
                this.recentlyRead = null;
            }
            return this.TryReadIdentity(image, out var key) && keys.Contains(key);
        }

        private void AddKey(HashSet<SqlValueKey> keys, byte[] image)
        {
            if (this.TryReadIdentity(image, out var key))
                _ = keys.Add(key);
        }

        private bool TryReadIdentity(byte[] image, out SqlValueKey key)
        {
            key = default;
            this.identity ??= BatchContext.RowIdentityKey(table) is { } named && HoldsUniqueKey(table, [.. named.Ordinals]) ? named : ([], []);
            var (identifying, types) = this.identity.Value;
            return identifying.Length != 0 && HeapSeekCache.TryComputeKey(image, identifying, types, schema, this.heap, out key);
        }

        // What names each row whatever its address, or nothing.
        private (int[] Ordinals, SqlType[] Commons)? identity;

        /// <summary>
        /// Whether nothing has written the heap since the row
        /// <see cref="TryNext"/> answered was listed, so it stands where it was
        /// found and nothing stands before it.
        /// </summary>
        public bool IsCurrent => Volatile.Read(ref this.heap.MutationGeneration) == this.run!.Generation;

        /// <summary>Takes the scan to the start of its order.</summary>
        public void Begin()
        {
            (this.run, this.next, this.limit, this.passed) = (null, 0, FirstRun, null);
            (this.inFlight, this.nextInFlight, this.gatheredThrough) = (null, 0, -1);
            (this.firstRead, this.recentlyRead, this.keysRead) = (null, null, null);
        }

        /// <summary>The next row past the last <see cref="Pass">passed</see>; false when none is.</summary>
        public bool TryNext(BatchContext batch, out KeyPosition row)
        {
            if (this.run is null || this.outdated || !this.IsCurrent)
                this.ReadRun(batch, FirstRun);
            while (this.next == this.run!.Count)
            {
                if (this.run.Last)
                {
                    row = default;
                    return false;
                }
                this.ReadRun(batch, Math.Min(this.limit * 4, LongestRun));
            }
            row = this.run[this.next];
            return true;
        }

        /// <summary>Moves on to <paramref name="row"/>, the one <see cref="TryNext"/> answered last, read or not.</summary>
        public void Pass(KeyPosition row)
        {
            this.passed = row;
            this.next++;
        }

        /// <summary>Whether <paramref name="image"/>, read of <paramref name="row"/>, carries the key it was found under.</summary>
        public bool Carries(KeyPosition row, byte[] image) =>
            this.TryReadKey(image, out var key) && HeapSeekCache.CompareKeys(key, row.Key) == 0;

        private void ReadRun(BatchContext batch, int rows)
        {
            this.outdated = false;
            this.putBack = Volatile.Read(ref table.KeysPutBack);
            var own = batch.OwnWritesOf(table);
            this.limit = own is null ? rows : int.MaxValue;
            this.next = 0;
            // One met before may be missing from these rows.
            this.nextInFlight = 0;
            this.run = cache.RowsPast(this.heap, schema, lobStore, ordinals, commons, lower, lowerInclusive, upper, upperInclusive, descending,
                this.passed, this.passed is not null && this.IsUnique, this.run, this.limit, directions);
            if (own is not null)
                this.run = this.AsFound(own, this.run);
        }

        // `read` as the statement found it: the rows another request of its
        // transaction wrote since it began stand where they stood then (see
        // BatchContext.OwnWritesOf).
        private KeyRun AsFound(OwnWriteImages own, KeyRun read)
        {
            var anchors = new List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)>(read.Count);
            for (var i = 0; i < read.Count; i++)
            {
                var row = read[descending ? read.Count - 1 - i : i];
                anchors.Add((row.Key, [row.Address]));
            }
            var addresses = new List<(int Page, int Slot)>();
            var keys = new List<SqlValueKey>();
            foreach (var (key, rids) in BatchContext.WithOwnWrites(table, own, read.Entry.Ordinals, read.Entry.Commons, anchors, lower, lowerInclusive, upper, upperInclusive, directions))
            {
                foreach (var rid in rids)
                {
                    if (this.IsAhead(new(key!.Value, rid)))
                    {
                        addresses.Add(rid);
                        keys.Add(key.Value);
                    }
                }
            }
            return new(read.Entry, addresses, keys, 0, addresses.Count, fromEnd: descending, last: true);
        }

        private bool TryReadKey(byte[] image, out SqlValueKey key) =>
            this.run!.Entry.TryReadKey(image, schema, lobStore, out key);

        // Whether a row there would be the scan's to read yet.
        private bool IsAhead(KeyPosition at)
        {
            if (this.passed is not { } last)
                return true;
            return this.IsUnique
                ? HeapSeekCache.CompareKeys(at.Key, last.Key, directions) is var compared && (descending ? compared < 0 : compared > 0)
                : this.InReadOrder(at, last) > 0;
        }

        // How two places compare in the order the scan reads.
        private int InReadOrder(KeyPosition x, KeyPosition y) => descending ? y.CompareTo(x, directions) : x.CompareTo(y, directions);

        private bool IsWithinBounds(SqlValueKey key) =>
            (lower is not { } from || (HeapSeekCache.CompareKeys(key, from) is var low && (low > 0 || (low == 0 && lowerInclusive))))
            && (upper is not { } to || (HeapSeekCache.CompareKeys(key, to) is var high && (high < 0 || (high == 0 && upperInclusive))));

        /// <summary>
        /// Waits in <paramref name="mode"/> on the next key an open transaction
        /// has deleted, or moved its row off, standing between the position and
        /// <paramref name="reached"/>, the row <see cref="TryNext"/> answered,
        /// or its end, null: real's scan waits on such a key as it reaches it,
        /// and not on one further along, so <c>TOP (1)</c> returns ahead of a
        /// delete past its row (probed 2026-12-24 against SQL Server 2025). True
        /// when a wait or a rollback since may have put a key back, the next
        /// row then to be asked for again. The lock of a row further along that
        /// the scan has, <paramref name="had"/>, goes before it waits.
        /// </summary>
        /// <remarks>
        /// A key is noted before it goes and <see cref="HeapTable.KeysPutBack"/>
        /// counts it before its note does, so one missing from the run is among
        /// the notes read after it, or counted by the time they are. Whether a
        /// noted row is gone, or stands under its key after all, is asked only as
        /// the scan reaches it: its write may have been still to come when the
        /// notes were read.
        /// </remarks>
        public bool AwaitKeysInFlight(KeyPosition? reached, BatchContext batch, LockMode mode, ref (int Page, int Slot)? had, ref LockResource? rejected)
        {
            if (Volatile.Read(ref table.RowsSuperseded) is var noted && noted != this.gatheredThrough)
            {
                this.gatheredThrough = noted;
                this.GatherKeysInFlight(batch);
            }
            while (this.inFlight is { } keys && this.nextInFlight < keys.Count)
            {
                var (at, rowLock) = keys[this.nextInFlight];
                if (reached is { } row && this.InReadOrder(at, row) > 0)
                    break;
                this.nextInFlight++;
                // The run's own to wait on, where the row stands.
                if ((reached is { } next && next.CompareTo(at) == 0) || !this.IsAhead(at))
                    continue;
                if (had is { } held)
                {
                    batch.ReleaseRejectedRow(table, held.Page, held.Slot, mode, ref rejected);
                    had = null;
                }
                if (batch.AwaitRowWritersOf(table, rowLock, mode)
                    || (this.heap.ReadLiveRow(at.Address.Page, at.Address.Slot) is { } live && this.Carries(at, live)))
                {
                    return this.outdated = true;
                }
            }
            // Counted after the heap's generation moves, so a run read between
            // the two is current and is read again all the same.
            return this.outdated = Volatile.Read(ref table.KeysPutBack) != this.putBack;
        }

        private void GatherKeysInFlight(BatchContext batch)
        {
            this.inFlight = null;
            this.nextInFlight = 0;
            if (table.SupersededKeyImages.IsEmptyLockFree())
                return;
            // A whole index's keys have NULLs, which are looked for by none.
            var sought = (lower is null && upper is null) || directions is not null ? (SoughtKeys?)null : new(ordinals, commons, lower, lowerInclusive, upper, upperInclusive);
            foreach (var (address, superseded) in table.SupersededRows(batch.Connection.LockOwner, sought))
            {
                foreach (var image in superseded)
                {
                    if (this.TryReadKey(image, out var key) && this.IsWithinBounds(key) && this.IsAhead(new(key, address)))
                        (this.inFlight ??= []).Add((new(key, address), superseded.Lock));
                }
            }
            this.inFlight?.Sort((x, y) => this.InReadOrder(x.At, y.At));
        }
    }

    /// <summary>
    /// The rows <paramref name="scan"/> meets, each with the per-row checks
    /// <see cref="MaterializeWithLockChecks"/> makes, <paramref name="qualifier"/>'s
    /// among them. The first <paramref name="skip"/> — an <c>OFFSET</c> no
    /// residual <c>WHERE</c> stands between — are locked and counted where they
    /// stand as the scan passes them, like any read row, but neither decoded
    /// nor yielded, so a deep page costs a walk of addresses. A scan of an index
    /// that holds all it reads counts the pages of that,
    /// <paramref name="rowsPerPage"/> to each, and not the heap's.
    /// </summary>
    /// <remarks>
    /// A row is passed only once it is seen to stand where the scan found it,
    /// its lock had and no wait behind it; otherwise the scan asks again for the
    /// next past its position, so whatever a wait outlasted is met as it stands
    /// after it. Where that is another row, one that arrived ahead of the one
    /// waited for, the lock had meanwhile is given back first: kept, it
    /// deadlocked with a read that had the other already.
    /// </remarks>
    private static IEnumerable<byte[]> ReadInKeyOrder(HeapTable table, BatchContext batch, DataLockPlan plan, KeyOrderScan scan, int skip, RowLockQualifier? qualifier, int rowsPerPage = 0)
    {
        var io = batch.Connection.StatementIo?.Touch(table);
        _ = io?.ScanCount += 1;
        var (lastPage, passed) = (-1, 0);
        var addresses = plan.WriteTargetAddresses ?? batch.CurrentStatement.RowAddresses;
        var heap = table.Heap;
        var ownWrites = new BatchContext.OwnWriteView(batch, table);
        var session = batch.Connection.LockOwner;
        // A SERIALIZABLE read keeps the rows its WHERE rejects too, since one
        // changed so that it passes would be a phantom.
        var qualifying = qualifier is not null && plan.RowMode is not null && plan.SerializableRangeMode is null;
        var tuple = qualifying ? new byte[]?[1] : [];
        LockResource? rejected = null;
        var runtime = qualifying ? QualifierRuntime(qualifier!, tuple, batch) : default;
        var waits = !plan.NoLockReader && !plan.SkipBlockedRows;
        var mode = plan.RowMode ?? LockMode.Shared;
        // A row whose lock the scan keeps and has yet to read, for it to find
        // again after a wait, or to let go of before it turns back.
        (int Page, int Slot)? had = null;
        scan.Begin();
        while (true)
        {
            var found = scan.TryNext(batch, out var row);
            if (had is { } left && !(found && row.Address == left))
            {
                batch.ReleaseRejectedRow(table, left.Page, left.Slot, mode, ref rejected);
                had = null;
            }
            if (waits && scan.AwaitKeysInFlight(found ? row : null, batch, mode, ref had, ref rejected))
                continue;
            if (!found)
                break;
            var (page, slot) = row.Address;
            // A row another request of the statement's transaction wrote since
            // the statement began reads as the statement found it.
            var noted = ownWrites.TryRead(batch, table, row.Address, out var bytes);
            // The sequence says whether the image read here still is the row's
            // once its lock is had.
            var sequence = heap.WriteSequence;
            var fetched = noted || skip == 0 || !scan.IsCurrent;
            if (fetched && !noted)
                bytes = heap.ReadLiveRow(page, slot);
            if (fetched && bytes is null)
            {
                // Deleted since it was listed: a waiting read meets the key
                // where it stood. One listed of a heap as it stands is a listing
                // the cache kept for a row that is gone.
                if (!noted && ((waits && batch.AwaitRowRewriter(table, row.Address, mode)) || !scan.IsCurrent))
                    continue;
                scan.Pass(row);
                continue;
            }
            var lockWaits = session.LockWaits;
            if (!batch.TouchRowForRead(table, page, slot, plan))
            {
                scan.Pass(row);
                continue;
            }
            // Taken twice, it is held once.
            if (had is not null)
                batch.ReleaseRowLockAcquisition(table, page, slot, mode);
            had = plan.RowMode is null ? null : row.Address;
            if (!noted && !scan.IsCurrent)
            {
                if (waits && session.LockWaits != lockWaits)
                    continue;
                if (heap.WriteSequence != sequence || !fetched)
                    bytes = heap.ReadLiveRow(page, slot) is { } read ? batch.SettleReadCommitted(table, page, slot, plan, read, sequence) : null;
                if (bytes is null || (waits && session.LockWaits != lockWaits) || !scan.Carries(row, bytes))
                    continue;
            }
            had = null;
            if (!noted && skip == 0 && scan.WasRead(row, bytes!))
            {
                scan.Pass(row);
                continue;
            }
            io?.Enter(rowsPerPage == 0 ? page : passed++ / rowsPerPage, ref lastPage);
            scan.Pass(row);
            if (skip > 0)
            {
                skip--;
                batch.PollCancellation();
                continue;
            }
            addresses?.Record(bytes!, page, slot);
            if (qualifying)
            {
                tuple[0] = bytes;
                if (!Qualifies(qualifier!.Conjuncts, runtime))
                {
                    batch.ReleaseRejectedRow(table, page, slot, plan.RowMode!.Value, ref rejected);
                    continue;
                }
            }
            scan.NoteRead(bytes!);
            yield return bytes!;
        }
        if (qualifying)
            tuple[0] = null;
    }

    /// <summary>
    /// The rest of a locking scan in clustered-key order whose addresses were
    /// listed as it began, once its statement has waited on its client: real's
    /// scan, reading the index as it goes, then reads a key inserted ahead of
    /// it and not one deleted (probed 2026-10-08 against SQL Server 2025 at
    /// every locking level). A key equal to the last row's is in the rest, the
    /// scan passing over the rows it has read.
    /// </summary>
    private sealed class SuspendedScanRest(HeapTable table, KeyLockGroup rowGroup)
    {
        private StatementContext? statement;
        private int suspensions;
        private long generation;

        /// <summary>The last row the scan read, which the rest reads on from.</summary>
        public byte[]? LastRead;

        /// <summary>Notes where the scan begins: the statement whose waits on its client it watches, and the heap as it stands.</summary>
        public void Begin(BatchContext batch)
        {
            this.statement = batch.CurrentStatement;
            this.suspensions = this.statement.Suspensions;
            this.generation = Volatile.Read(ref table.Heap.MutationGeneration);
            this.LastRead = null;
        }

        /// <summary>Whether the statement waited on its client since the scan last asked and the heap changed meanwhile, so the scan reads on from the order as it stands then.</summary>
        public bool Moved()
        {
            if (this.statement!.Suspensions == this.suspensions)
                return false;
            this.suspensions = this.statement.Suspensions;
            var now = Volatile.Read(ref table.Heap.MutationGeneration);
            if (now == this.generation)
                return false;
            this.generation = now;
            return true;
        }

        /// <summary>
        /// The addresses from the last row read on; the rows another request of
        /// the statement's transaction wrote since it began stand where the
        /// statement found them (see <see cref="BatchContext.OwnWritesOf"/>).
        /// </summary>
        public List<(int Page, int Slot)> InKeyOrder(BatchContext batch)
        {
            var heap = table.Heap;
            SqlValueKey? last = this.LastRead is { } read ? rowGroup.ReadKey(read) : null;
            var run = HeapSeekCache.For(heap).RowsPast(heap, table.StoredColumns, heap, rowGroup.Ordinals, rowGroup.Commons, last, last is not null, null, false, descending: false);
            var order = new List<(int Page, int Slot)>(run.Count);
            for (var i = 0; i < run.Count; i++)
                order.Add(run[i].Address);
            return batch.OwnWritesOf(table) is { } own
                ? [.. BatchContext.WithOwnWrites(table, own, rowGroup.Ordinals, rowGroup.Commons, [.. order], last, last is not null, null, false)]
                : order;
        }
    }
}
