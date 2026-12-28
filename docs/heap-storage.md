# Heap page lifecycle: reclamation, reuse, DBCC SHRINK

The storage-layer basics (8KB pages, row encoding, LOB chains, flat page list) live in [the engine architecture notes](../src/SqlServerSimulator/AGENTS.md#storage); this covers the reclamation/shrink behavior and its divergences.

**Reclaimed heap space is reused; page lists shrink only from the tail**: superseded row bytes + off-row LOB chains are freed and reused (`HeapPage.Compact` / `Heap.RetireLobChain`), so memory tracks the *peak concurrent* working set — a LOB chain once no running statement can still read it ([below](#a-freed-lob-chain-waits-for-the-statements-that-could-read-it)).
A fully-dead interior page is reused in place but never removed from `Heap.Pages`, and a reclaimed slot keeps a 2-byte zero-extent directory entry — mid-list removal would break the stable `(page, slot)` addresses cursors, version Rids, and forward pointers depend on.

**A short LOB-eligible value stays in its row; a longer one real keeps in its row is parked off it** (`RowEncoder.StoresOffRow`, `RowEncoder.ParkedValueBytes`).
Real's placement is settled first: a `text` / `ntext` / `image` value, one longer than 8,000 bytes, or one in a `large value types out of row` table takes a chain up front, and the row-overflow push weighs every other value as real would.
Only then does a LOB-eligible value still in the row past 256 bytes move to a chain of parked pages (`HeapLobPage.IsParked`), which `STATISTICS IO` doesn't count, so the LOB reads a statement reports stay real's.
The two costs it balances: every read of a row copies the whole row, so a value in it costs each read its length whether the read uses it or not, while a value off-row costs a `HeapLobPage` and an array of its own.
- **Off-row, every value.**
  At about 150 bytes over its payload, a 3.7 GB (unpacked) Configured Commerce export held 6.8 million LOB pages, 5 million of them carrying 64 bytes or less: its import peaked at a 5.2 GB working set and left a 4.4 GB live heap, against 4.1 and 3.4 GB with values of up to 8,000 bytes in their rows (Release, measured 2026-12-04).
- **In the row up to 8,000 bytes, as real places them.**
  A scan that never read AdventureWorks' `Person.Person.Demographics` xml (about 1 KB a row) allocated 25.5 MB and took 5.2 ms where it had taken 3.3 MB and 3.0 ms, and reading the xml got no faster (Release, measured 2026-12-05).
- **The cut.**
  Each array holds the seven header bytes a LOB page reads rather than a `HeapPage`'s 96, which brings an off-row value to some 60 bytes over its payload, and with values past 256 bytes parked AdventureWorks' live heap after import is 115.7 MB and WideWorldImporters' 448.4 MB (121.0 / 473.5 all off-row, 116.4 / 447.3 in the row to 8,000), with that scan back to 3.3 MB and 3.1 ms (Release, measured 2026-12-05).
  A cut anywhere from 64 to 256 bytes measured the same on both; at 512 and 1,024 the scans that skip a medium value began to pay for it again.

**A LOB page holds an array as long as the largest payload it has held, not 8 KB** (`HeapLobPage`): when every `MAX` value went off-row, each of EF Core's default `nvarchar(max)` strings held a whole page — a WideWorldImporters-Standard import allocated 2.6 GB that way against 1.2 GB with sized pages, and AdventureWorks 1.1 against 0.79 GB (Release, measured 2026-10-24).
The storage views' page figures come from real's layout, replayed from the rows' history, never from these pages or arrays.

`DBCC SHRINKDATABASE`/`SHRINKFILE` trim only the *trailing* run of dead/freed-LOB pages (`Heap.TrimTrailingDeadPages` / `TrimTrailingFreeLobPages`, after a version-store GC); interior dead + version-/lock-pinned tail pages stay.
SHRINKDATABASE emits no result set, only a Msg 5201 per file saying it had no free space to give back; SHRINKFILE returns the per-file row with sizes from heap page totals (no physical file model) — the rest of the DBCC family is in [`dbcc.md`](dbcc.md).
Both take `db_owner` (Msg 7983 state 36), and SHRINKFILE's file must be one of the database's — an unknown id, a signed one included, is Msg 8985 state 2 and an unknown name state 1 (probed 2026-10-04 against SQL Server 2025).

A versioning-on **autocommit** UPDATE/DELETE reclaims its superseded chains via a statement-end GC pass when no snapshot is open.

**The scan walks slots inline.**
`Heap.EnumerateRowsWithAddress` is the path every table scan in the engine runs, so it reads each slot directory entry **once** (`HeapPage.TryReadLiveSlot` returns liveness, payload and the forward bit together) and iterates slots itself rather than through a per-page enumerator.
The individual accessors it replaces re-read the same 2-byte entry up to four times per row, and the nested iterator added a `MoveNext` per row on top.
The forward-target set is probed only when it holds something — it is empty for any heap no `UPDATE` has relocated a row in, and its key is a tuple, so testing `Count` first keeps a hash probe off every scanned row.
Both reads stay per row rather than being hoisted, so a heap mutated mid-enumeration is seen exactly as it was before.
Measured on a 228k-row `SELECT COUNT(*)`: **71 ms → 11 ms**, which is the floor under every scan-bound query in the battery.
Each slot is read optimistically against the heap's latch ([below](#concurrent-writers-the-heap-latch)), and the common case of that read — no writer mid-mutation, no forwarded row anywhere in the heap — is inlined into the walk, with one sequence read per row closing that row's validation and opening the next's.

**A live-row scan starts at the first page holding anything but tombstones** (`Heap.firstLivePage`).
A page emptied at the heap's front stays in the page list, whose addresses must hold, so a loop taking a table's first row and deleting it — `DELETE TOP (1)` over a heap, or `WHILE EXISTS` over a table it drains — read every slot the earlier deletes emptied at each step.
64,000 `DELETE TOP (1)` over a heap went from 6.3 s to 1.0 s and 16,000 from 0.86 s to 0.53 s (Release, measured 2026-10-26), against real's 0.76 s and 0.16 s (measured 2026-10-25).
A snapshot reader still walks every page, since its snapshot may predate the deletes (`Heap.EnumerateSlots`).

**The reuse candidates are walked without snapshotting them.**
`Heap.TryReuseReclaimablePage` runs on the insert path — once for every row the tail page can't hold, which on a bulk load is once per page — and the candidate set is a `ConcurrentDictionary`.
Reading its `Keys` property takes *every* one of the dictionary's locks and copies the keys into a fresh collection; the walk enumerates the dictionary directly instead, which is the lock-free weakly-consistent enumeration the set was chosen for, and short-circuits on `IsEmptyLockFree` for the overwhelmingly common heap nothing has deleted from (`IsEmpty` itself takes every lock when the answer is yes).
Removing candidates mid-walk is what that enumerator supports, so the stale-index and exhausted-page removals stay where they were.

**A candidate with too little room stands aside** (`Heap.crowdedPages`).
A slot directory only grows, so delete-and-insert churn leaves pages that are almost all directory, and a page refilled with live rows may keep a dead slot or two just short of the next row's length.
`HeapPage.ReclaimableBytes` walks the whole directory, so an insert that asked each such page again measured thousands of slots a page for every row: a table emptied and filled again took 36 s for 70,000 rows one time in eight, against 0.3 s (2026-12-28), and a 100-row EF Core insert batch into a 5,000-row table whose previous batch was deleted 6.0 ms against 0.52 ms (2026-10-01).
Each is taken off the candidates once measured, and comes back when a delete there commits or a row needs no more than the most any of them could give; what it could hold even emptied (`PageSize − HeaderSize − 2 × SlotCount`) is asked before its slots are.

**The slot total is maintained, not walked.**
`Heap.RowCount` is a field the four seams that move it keep current — `InsertCore` (each insert appends exactly one slot, whether to the tail page, a reused reclaimable page or a fresh one), `TrimTrailingDeadPages` (whole pages off the tail), and `TRUNCATE` plus the undo log's truncation restore, which replace `Heap.Pages` wholesale and re-derive through `Heap.RecomputeRowCount`.
Nothing else changes a page's slot count: a DELETE tombstones its slot in place, an undo un-tombstones it, and `HeapPage.Compact` preserves slot indices by design.
The join planner reads the count once per join level per execution (the seek-vs-hash ratio, and the hash build's row-list sizing), which made the O(pages) walk a per-query cost that grew with the table.
`RecomputeRowCount` is also the walk `Tests.Internal`'s `HeapRowCountTests` asserts the maintained value against, after inserts, deletes, a relocating UPDATE, a rolled-back insert / delete / TRUNCATE, and a `DBCC SHRINKDATABASE`.
It counts *slots* rather than live rows — a tombstone keeps its directory entry — which is what the walk it replaced counted.

**`HeapPage.InstallForward` asserts its extent.**
The 6-byte forward reference is written over the slot's existing payload, so a shorter extent would spill into the neighbouring slot.
Every SQL-reachable row clears that floor (the encoder's header alone — flags, fixed offset, column count, NULL bitmap — is at least 6 bytes), so a `Debug.Assert` on `SlotExtent` is a tripwire on the encoder's minimum rather than a runtime check.

**A row the heap copies is encoded into a reused buffer.**
`RowEncoder.EncodeRow` allocates the row's exact-length array and hands it back, which is what a caller that retains the bytes needs — a result-set row list, an array literal, an undo-log payload.
A caller that hands them straight to a heap and drops them takes `RowEncoder.EncodeRowInto` instead: it writes into a caller-owned buffer, grows it only on a longer row, and returns the length, so a loop costs one buffer rather than one array per row.
Nothing downstream can retain that buffer — `Heap.Insert` / `UpdateAt` take a `ReadOnlySpan<byte>` and copy into the page, and the undo log captures the *old* payload it read from the page.
The bulk paths run through it: both bacpac row loops, `SELECT … INTO`, the TDS bulk load, and the three `ALTER TABLE` rebuild loops.
The buffer is cleared over the row's length before the value pass, which the encoding depends on — the NULL bitmap and the bit-column runs are written with `|=`, a NULL fixed-length column is skipped rather than written, and TagB (byte 1) is written only on a heapless row carrying a short `binary(n)` — and that is the same zeroing a fresh array would have paid for.
Measured on a bacpac import: WideWorldImporters-Full **2906 MB → 2456 MB** of allocation and AdventureWorks **692 MB → 622 MB**, both at unchanged wall clock.
The short-`binary(n)` trailer (`RowEncoder.TagB_ShortBinaryTrailer`) costs an ordinary row a type test per fixed-length column in the encoder and a TagB byte test per fixed-length read in the decoder; a Release scan, sort and `DISTINCT` workload over 200k rows of derived-table projections ran 2377 ms before it and 2349 ms after (best of eight alternating runs, 2026-10-17), inside the noise.
The row-at-a-time DML paths (`INSERT` / `UPDATE` / `MERGE` and the FK-cascade, trigger and legacy-LOB writers) allocate per row, because they thread the image through `BatchContext.ProbeKeyLocksForInsert(HeapTable, byte[])` / `ProbeKeyLocksForUpdate`, which read it but take an array: those signatures and `RowDecoder.DecodeColumn` under them would have to take a span first, since handing them a reused buffer would also reach `Heap.Insert` with a length longer than the row.

**The encode is lossy in exactly one place, and the value form has to reproduce it.**
`varchar` / `char` / `text` encode through their collation's ANSI code page, whose encoder fallback is `?`, so a character the page can't carry is lost on the way to bytes — a narrowing real SQL Server performs too.
Every other family's value factory normalizes its payload at construction (`FromTime` quantizes to the declared precision, `FromDecimal` re-tags to the declared scale, `FromChar` pads by byte count, `FromDateTime` quantizes to 1/300 s, `FromMoney` scales to a long), so for those `Decode(Encode(v))` is the identity.
`RowEncoder.NarrowingColumns` / `RowEncoder.StorageForm` are the pair that lets a consumer holding already-projected `SqlValue` rows apply that one narrowing without building a page image — see [`data-reader.md`](data-reader.md#the-row-form-the-reader-reads).

**The catalog's page counts are real's, not these pages'**: `sys.allocation_units`, `sys.dm_db_partition_stats`, `sys.dm_db_index_physical_stats` and the data-file sizes read the layout real would give each rowset (see [`indexes.md`](indexes.md#storage-figures)), which reads this heap's rows — their order, the bytes a deleted slot still holds, the original extent a forwarded row left — and never its page count, since the encoder's row format and page fill are the simulator's own.
What `Heap.Pages.Count` and `Heap.LobPages.Count` still size is `DBCC SHRINKFILE`'s and `CHECKDB`'s own reports.
See [`catalog-views.md`](catalog-views.md) for the self-consistency contract.

## Row addresses reach expressions through a row locator

A heap source hands each row to the executor as a fresh `byte[]`, and expressions see a row only through the tuple's column resolver, so nothing downstream of a scan knew which `(page, slot)` a value came from.
`RowLocator` carries it: a consumer asks for a name no identifier can spell — a marker character in front of a column's leaf for its `TEXTPTR`, or in front of a source index for the bare address — and the name travels the ordinary resolver chain, correlation to an enclosing query included.
`SourceColumnMemo` binds it on its miss path as a source below -1, which `ResolveAcrossTuple` already branches on for the outer-scope fallthrough, so an ordinary column resolution pays nothing for it.

The address comes from `RowAddressMap` on `StatementContext.RowAddresses`, keyed by the yielded array's reference: every heap row producer a query source reads through — the lock-checked scan (heap and clustered order, snapshot versions), the unlocked scan, the index-seek and snapshot seek materializations, and the cursor's slot scan — records the array against the address it read, but only while the statement has installed a map.
A plan whose query block reads a locator installs one as it starts (`Selection.InstallsRowAddresses`, settled at parse by `ParserContext.ReadsRowLocators`), and `Selection.ExecuteWithRowAddresses` installs one around a body it runs with the address of each row appended to its projection.
With no map installed, each producer tests one local it read once per enumeration.

A joined write's target takes a map of its own instead of the statement's: the map rides on the target's lock plan (`DataLockPlan.WriteTargetAddresses`, set by `FromSource.AsWriteTarget`), and the seek materialization records into it ahead of the statement's, so the target's scan and every seek of it record their rows while a partner, or a subquery reading the same table, records nothing.
The statement's map would have held every row any source of the statement read until it ended — a correlated subquery scanning a table per target row among them.

Because the address is a projected value, it passes through a `TOP`, a sort or a window stage with its row, which is what lets a write through a row-limited or windowed body name the base row behind each row the body yields ([`programmable.md`](programmable.md#updatable-views-dml-through-views)).
A body whose rows arrive through another view, a CTE or a derived table reads them re-encoded, so the address rides through that re-encoding too: while an `ExecuteWithRowAddresses` run drains, a view the run reads runs its own body the same way and records each row it encodes against its body's address (`Simulation.InvokeViewCore`), and a single-source query body the run executes as a source does likewise (`Selection.ExecuteCarryingRowAddresses`, gated on `Selection.CarriesRowAddresses`), down any depth of nesting.
Outside such a run `Selection.Execute` pays one field read for the gate.

Measured on the index replay (2.1M records): **62.2 / 60.7 s** without the mechanism and **62.2 / 60.8 s** with it, and none of the producers' loops gained an allocation.

## Concurrent writers: the heap latch

A table-level IX lock admits every writing session at once, as real's does; real then serializes each page under a latch, which the simulator had no counterpart for, so writers to one table raced on what a write touches.
`ConcurrentWriterTests` reproduces it: eight sessions mixing plain, multi-row and `MERGE` inserts, row-forwarding updates, deletes and rolled-back LOB inserts into one table, beside a `NOLOCK` and a `SNAPSHOT` reader, over a heap and a clustered table, versioned and not.
Before the latch nearly every run of every variant failed (2026-10-01): rows lost — two inserts taking one tail-page slot, so an `OUTPUT` id named a row the other had overwritten — a `NullReferenceException` and torn-page `ArgumentOutOfRangeException`s from readers, a corrupted forward-target `HashSet`, LOB pages freed twice and chains that read short.

`Heap.latch` is one reentrant lock per heap, and its declaration carries the contract: what runs under it, that it is held for the page mutation only, save by a seek-cache rebuild that keeps losing to the writers (`Heap.HoldWriters`, beside which readers go on), and never across a wait on another session, and its order against the lock manager's gate, the version-store gate and the seek caches.
What it covers spans files:
- **Every page write** — `Insert`, `UpdateAt`, `DeleteAt`, the LOB allocator and free, the tail trims, `TRUNCATE`'s swap, and the undo log's rollback and commit writes.
  Commit's `MarkSlotReclaimable` and a compaction reached from another session's insert both rewrite slot directory entries, which is why the undo log takes it too.
- **The seek journal** (`Heap.seekJournal`).
  A writer advances `MutationGeneration` and records its event under the latch, and a seek cache snapshots both under it; with a lock of its own, a snapshot could read a generation whose event wasn't queued yet and step the cache past an insert it never replayed — which is how the clustered variant lost rows that were physically present, a key-order scan following the cache missing them.
  A rollback advances the generation and journals each row write's reversal under the hold that undoes it, the same way.
- **What an insert publishes with its row.**
  `Simulation.InsertRow` runs the row's X lock and its version-store entry inside the latch (`Heap.Insert`'s hook), before any reader can see the slot; the key-range test, which can wait, runs first, outside it.
  Taking the X after the row was visible let a READ COMMITTED reader meet an uncommitted insert with nothing locked yet, and a snapshot read it as committed long ago.
- **A uniqueness check's last look.**
  A write of a checked key (`Heap.Insert` with a guard, `Heap.TryUpdateAt`) first reads the seek journal for what other sessions wrote since its check began, and refuses rather than write a duplicate neither check saw — the journal, unlike the seek cache, is the latch's own, so the look keeps the lock order ([`locking.md`](locking.md#writers-racing-to-one-new-key)).

**Readers take no latch.**
They read optimistically against `Heap.latchSequence`, even at rest and odd while a holder is mid-mutation: note it, read, re-read it, and read again if it moved.
So a scan never sees a torn page, a half-forwarded row or a half-published insert, at two volatile reads per row — one, chained across rows, on the inlined path.
The page accessors on that path bound-check instead of throwing, since what they validate may be torn; `HeapPageList` replaces `List<HeapPage>`, whose `Add` raises the count before storing the page, and the forward-target set is a `ConcurrentDictionary` probed only while a latch-maintained count says it holds anything.
A reader-writer lock per row read would put a lock acquisition on the hottest path in the engine, and reading a page's rows in a batch under the latch would change what a scan sees of a heap its own statement mutates mid-enumeration.
A read that pairs a row with state read after it — its lock, its version chain — notes `Heap.WriteSequence` before the row and reads the slot again when it moved (`Heap.ReadLiveRow`, `Heap.TryReadSlot`); [`locking.md`](locking.md#lock-free-read-fast-path) has the READ COMMITTED wait and the snapshot slot walk built on it.

Measured 2026-10-01 without the latch and with it, one case per process — the micro-benchmarks the best of three rounds, the imports a mean over three to eight runs:

| Case | Before | After |
| ---- | ------ | ----- |
| single-session `INSERT … VALUES` into a heap, plan-cached | 4.63 µs | 4.65 µs |
| identity primary key `INSERT … OUTPUT` | 7.57 µs | 7.56 µs |
| 9,000-byte `varchar(max)` insert | 39.9 µs | 40.0 µs |
| single-row LOB `UPDATE` | 42.8 µs | 43.4 µs |
| 228k-row `COUNT(*)` / `SUM` scan | 20.1 ms | 20.7 ms |
| bacpac import — AdventureWorks / WWI Standard / WWI Full / Insite | 1.95 / 3.29 / 3.36 / 2.72 s | 1.97 / 3.30 / 3.26 / 2.70 s |

The writes are within noise; the scan's 3% is the optimistic read, which cost 5–8% before its common case was inlined and its sequence reads chained.

## A freed LOB chain waits for the statements that could read it

A statement reads a row's bytes and decodes its LOB columns later — a column decodes when first referenced, and a sort, a hash build or a `MERGE`'s target pass holds images for the statement's length — while a READ COMMITTED or `NOLOCK` reader holds no lock that keeps the row's writer out meanwhile.
Freeing a superseded chain the moment its write committed let such a reader follow its image into pages another row had taken, or into an emptied chain; under the concurrent-writers test a `MERGE`'s target pass and a `NOLOCK` aggregate both did.
Real's row lock is held while it reads the row, and its ghost cleanup defers deallocation, so it never meets this.

`LobReclamation` (one per simulation) defers reuse instead: a session's outermost statement announces the epoch it began at on its `SessionToken`, a chain a commit, rollback or version sweep gives up is tagged by advancing the epoch (`Heap.RetireLobChain`), and the heap frees it into the reusable list only once no announced statement began before the tag — checked when an allocation finds the free list empty, and before a shrink trims.
A statement that began after the tag began after the write that superseded the chain had left the heap, so no image it reads names it.
A cached `SELECT` sequence, which replays outside the dispatch loop, announces the same way, and a `SELECT` waiting on its client to read its rows keeps its announcement until its last row is out ([`data-reader.md`](data-reader.md#rows-go-out-as-the-reader-reads-them)), as it keeps its statement snapshot.
While another MARS request of the session runs, a suspended statement's announcement and snapshot move off the session's running slot onto its parked one (`SessionToken.ParkedStatementEpoch` / `ParkedStatementSnapshotXid`, the earliest among its parked requests), which the reclamation and the version sweep read beside it, so the other request's statements announce and end their own without clearing the suspended one's (`SimulatedDbConnection.ParkStatementRegistrations`).
The divergence is the other direction: chains retired beside a long-running statement stay unused until it ends, so `LobPages` grows under LOB churn meanwhile, as real's version and ghost cleanup lag.
A reader that still meets a chain that doesn't match its row — one no announced statement covered — raises Msg 601, real's error for a `NOLOCK` scan meeting data movement.

**A `TRUNCATE` numbers the pages anew**, so the free list and the chains waiting to join it belong to one numbering (`Heap.LobPageSet`): it begins another, and its rollback brings the old one back.
The version sweep gives chains up holding no lock of the table's, so each version names the set its chains are in; by index alone, a sweep beside a `TRUNCATE` freed pages the rows written after it had taken, and one row then showed another's value.

**Exactly one owner frees a chain.**
A version kept for snapshots owns its row's, and the sweep frees them with it; the write itself frees the ones no version keeps as it commits, which under row versioning are those of a row its transaction wrote before (`VersionStore.CaptureWrite`'s answer), and a partition's `TRUNCATE` or `SWITCH` keeps none.
The versions a `SWITCH` sets aside, which nobody can read past it, go as it commits.
A row encoded for the heap and never written, a wait having ended its statement, frees its own (`Heap.FreeUnwritten`).
`LobPageOwnershipTests` checks that every page has one owner.

