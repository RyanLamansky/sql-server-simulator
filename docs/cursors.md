# Cursors

T-SQL server-side cursors: `DECLARE … CURSOR`, `OPEN`, `FETCH`, `CLOSE`, `DEALLOCATE`, the `STATIC` / `KEYSET` / `DYNAMIC` sensitivity model, scroll fetches, the `@@FETCH_STATUS` / `@@CURSOR_ROWS` / `CURSOR_STATUS` status surface, and positioned `WHERE CURRENT OF` UPDATE / DELETE.
Behavior probed against SQL Server 2025.

## Layout

- **`Cursor.cs`** (root) — the session-scoped runtime cursor: effective sensitivity, scrollability, read-only flag, the participating base tables, and per-sensitivity position state (the per-source addresses it currently sits on).
  `Open` / `Fetch` / `Close` live here.
- **`SimulatedDbConnection.Cursors`** — per-session `Dictionary<string, Cursor>` (case-insensitive, names are identifiers not `@`-prefixed).
  Plus `LastFetchStatus` (`@@FETCH_STATUS`) and `LastCursorRows` (`@@CURSOR_ROWS`).
  Cleared on `Dispose` (cursors auto-deallocate at session close).
- **`Simulation.Cursor.cs`** — the `DECLARE CURSOR` grammar (SQL-92 + T-SQL extended), `OPEN` / `FETCH` / `CLOSE` / `DEALLOCATE` dispatch, the `FETCH` direction parser, and the `WHERE CURRENT OF` helpers (`ParseWhereCurrentOf` / `CursorRowMatches`) shared by UPDATE / DELETE.
- **`Selection.Cursor.cs`** — `CursorShape` (the parse-time capture of a SELECT's cursor-navigability), `CursorSourcePlan` / `CursorSlot` (the resolved plan and its per-slot backing), `TryBuildCursorPlan` (the DECLARE-time resolution that follows deferred slots down to base tables), the ORDER BY index-coverage rule `CursorSourcePlan.OrderBySuppliedByIndex` and the row-locator rule `CursorSourcePlan.SupportsKeyset`, both resolved at construction, `EnumerateForCursor` (live enumeration over the base heaps, folding the JOIN chain and reusing `ResolveAcrossTuple` + `ComputeOrderKeys`), `ReadKeysetMember` (a KEYSET fetch's read of its member by identity), and the `CursorRow` / identity-comparison helpers, kept inside `Selection` where the private projection / ORDER BY machinery lives.
- **`Selection.CursorReads.cs`** — what an OPEN or a FETCH reads its tables under: the lock plan of each, made then, its rows with those in flight, the waits; see [What a fetch reads](#what-a-fetch-reads).
- **`Simulation.InvokeView.cs`'s `TryParseViewBodyPlan`** — the parse-only view-body seam cursor planning looks through a view with; mirrors `InvokeViewCore`'s child-batch setup but stops at parse and returns null rather than propagating a body error.
- **`Parser/Expressions/CursorScalars.cs`** — `@@FETCH_STATUS`, `@@CURSOR_ROWS`, `CURSOR_STATUS(scope, name)`.
- **`Errors/SimulatedSqlException.CursorErrors.cs`** — Msg 16905 / 16911 / 16915 / 16916 / 16917 / 16924 / 16925 / 16929 / 16931 / 16932 (FOR UPDATE OF) / 16933 (target not one of the cursor's tables) / 16947+3621 (nothing to mutate) / 16947+16934+3621 (OPTIMISTIC conflict chain) / 16950 (unallocated cursor variable) — all probe-confirmed verbatim.
  Msg 16916 and 16950 report, from `OPEN` and `FETCH`, the line of the statement that ran before — 0 when none did, a bare `BEGIN` and a `DECLARE` that initializes nothing not counting, and the statement's own line right after a failed one — and from `CLOSE` and `DEALLOCATE` their own line (probed 2026-09-29 against SQL Server 2025; `BatchContext.PriorStatementLine`).
- **`Simulation.DescribeCursor.cs`** — `sp_cursor_list` and the `sp_describe_cursor` family; see [Describing cursors](#describing-cursors).
- **A fetch's result** names its columns' base tables and columns in the TDS browse tokens real sends with every fetch — see [`tds-endpoint.md`](tds-endpoint.md#per-statement-done-tokens).
  TYPE_WARNING's Msg 16956 and the self-join Msg 16961 ride the `BatchContext.AppendInfoError` info pipeline, not this factory set.

The dispatch routes `Keyword.Declare` to cursor handling when the token after `DECLARE` isn't `@`-prefixed (cursor names are bare identifiers; that's the only non-`@` DECLARE form).
`Keyword.Open` / `Fetch` / `Close` / `Deallocate` get their own dispatch cases and are in `IsStatementBoundary`.
The query after `FOR` parses through the shared body seam, so it may carry a `WITH cte AS (…)` prefix (the bindings are captured into the stored plan at DECLARE, and OPEN re-executes it) → [`ctes.md`](ctes.md#where-a-prefix-may-appear).
Its reads are permission-checked at DECLARE, never at OPEN → [`permissions.md`](permissions.md#enforcement-execution-time).

**API server cursors** (the `sp_cursor*` family SSMS's grid editor and legacy ODBC / OLE DB apps drive as TDS RPC requests, and a batch can call as `EXEC` text) reuse this engine surface: `Simulation.ApiCursors.cs` synthesizes a `DECLARE … CURSOR … FOR <stmt>; OPEN` batch, pulls the engine `Cursor` out of `SimulatedDbConnection.Cursors`, drives `Cursor.Fetch` per row, and runs `UPDATE/DELETE … WHERE CURRENT OF` for positioned edits.
Handle→cursor mapping, the scrollopt/ccopt option translation, and the probed wire contract live in [`tds-endpoint.md`](tds-endpoint.md).

## Sensitivity model (probe-confirmed)

The effective type is resolved at DECLARE from the requested keywords **and** whether the SELECT is navigable — a query whose FROM doesn't reach base tables the cursor can re-fold is forced to STATIC, matching SQL Server's silent conversion.
With a navigable query: explicit `STATIC` / `INSENSITIVE` → STATIC; `KEYSET` → KEYSET; `DYNAMIC` → DYNAMIC; unspecified → KEYSET when `SCROLL` was asked for, DYNAMIC for the forward-only default; `FAST_FORWARD` reads live or settles at OPEN by the shape — see [FAST_FORWARD](#fast_forward).
Two shapes cap the result at KEYSET: a **row limit** anywhere in the shape (see [Row-limited cursors](#row-limited-cursors)) and an **ORDER BY no index delivers** (see [Index-delivered ORDER BY](#index-delivered-order-by)).
Sensitivity and scrollability are separate: naming any of the three implies `SCROLL`, while a cursor that names none stays forward-only *whatever it resolved to* — probe-confirmed that a bare cursor converted to a snapshot (DISTINCT) and one converted to KEYSET (`TOP`) both report Msg 16911 for a scrolling direction, so the test is on the requested keyword, never the effective sensitivity.
A third gate converts KEYSET all the way to a read-only snapshot: every participating base table has to carry a **keyset row locator** (see [The keyset row locator](#the-keyset-row-locator)).

| Type | Membership | Column values | `@@CURSOR_ROWS` | Updatable |
|------|-----------|---------------|-----------------|-----------|
| **STATIC** | frozen snapshot at OPEN | frozen | row count | no (read-only) |
| **KEYSET** | frozen at OPEN (identity set) | re-read live per FETCH | row count | yes |
| **DYNAMIC** | live (inserts appear, deletes vanish) | re-read live per FETCH | `-1` | yes |

- **STATIC** snapshots projected rows once (`Selection.Execute` → decoded `SqlValue[]`); immune to later changes; covers every non-navigable query.
- **KEYSET** snapshots an ordered list of members at OPEN.
  Each FETCH reads the member's base rows by the key each base table is identified by — see [What a keyset member keys on](#what-a-keyset-member-keys-on) — at the member's address while the row there is still the member's, else wherever a delete and insert of the key put it, and evaluates the select list over them (`Selection.ReadKeysetMember`).
  None of the predicates that chose the member is judged again — the WHERE, a join's ON, a derived table's, a CTE's or an APPLY body's — save a view body's: a member whose row no longer passes the cursor's WHERE or joins its partner fetches with status 0 and the row's values, while one its view no longer returns is `-2`; and a side an outer join NULL-extended stays NULL, whatever it would join now (probed 2026-10-26 against SQL Server 2025).
  A fetch loop over 4,000 rows of one table took 3.4 s and takes 57 ms (measured 2026-10-25, Release), against real's 53 ms; over a join of two 4,000-row tables, or a view of that join, it took more than two minutes and takes 130 ms (measured 2026-10-26, Release), against real's 41 ms over the join.
  A value change to non-identity columns shows through (status 0); a deleted-or-key-changed member yields `@@FETCH_STATUS = -2`.
- **DYNAMIC** stores no list; it tracks the last-emitted `(ORDER BY key, identity)` and re-enumerates live each FETCH to find the next/prior row by that total order.
  With no row limit, APPLY or row-level security filter, and joins whose ON predicates read only their rows (a variable among them, read as the `DECLARE` found it), a single step (`FIRST`, `LAST`, `NEXT`, `PRIOR`) instead searches the cursor's joined rows in its order, by their ORDER BY key, which an index delivers, and identity alone, kept while the heaps are unchanged (`Selection.CursorOrder`), and reads rows at their addresses from the last one read until one joins and passes the WHERE.
  Of a table the WHERE gives an index to seek, the order lists the rows under the keys sought alone (`CursorTableRead.SoughtStates`), one in flight under such a key included, and an update or insert that brings a row to them has it read again (`CursorOrder.ReadOn`); a KEYSET's `OPEN` finds its members so too.
  It lists every row where an outer join may leave a side unmatched, and from then on where the keys sought change between two fetches, as a bound of `GETDATE()` does.
  A loop over the 100 rows of 100,000 under an indexed value took 120 ms, most of it to read the table, and takes 2, real taking 1 (measured 2026-12-29, Release).
  A row in flight that isn't under a key sought no longer holds a fetch up, as it doesn't on real where the table is large enough to seek; over a few rows real scans, and waits (compared 2026-12-29 with SQL Server 2025).
  A forward-only default's fetch loop over 4,000 rows of one table took 3.4 s and takes 48 ms (measured 2026-10-25, Release), against real's 53 ms; ordered by its clustered key it took 5.7 s and takes 90 ms, against real's 29 ms; over a join of two 4,000-row tables it took more than two minutes (80 s for 1,000) and takes 145 ms, and over a view of that join 133 ms (measured 2026-10-26, Release), against real's 45 ms over the join.
  The order survives the writes that leave every row in its place — a delete, whose row a fetch passes over, unless an outer join NULL-extends its table's side, and an update keeping a clustered table's key and every column the ORDER BY or an ON predicate reads — read off the heaps' seek journals, which reading the order turns on; an insert, any other write, a write under a view or derived table, or a journal trimmed past the order sends the next fetch to read the rows again (`Selection.CursorOrderRules`).
  A positioned `UPDATE` / `DELETE` reads the row its cursor sits on at its address rather than walking the table for it, so the forward-only default's `WHERE CURRENT OF` update loop over 4,000 rows took 3.3 s and takes 0.3 s, and 16,000 rows 136 s over a clustered table and 0.9 s (measured 2026-10-25, Release), against real's 221 ms for 4,000; ordered by the clustered key it took 5.9 s for 4,000 and takes 0.38 s, against real's 85 ms, and over a join of two 4,000-row tables, updating a column the join doesn't read, it took more than two minutes and takes 0.4 s (measured 2026-10-26, Release), against real's 131 ms.
  Deletes ahead are silently skipped; inserts ahead appear.

A cursor's *position* rides the row's stable `(page, slot)` heap address — one per base table the plan reads, however many layers of view / derived table / CTE sit above it.
`Heap.UpdateAt` (the in-place / forwarding-pointer machinery in `Storage/Heap.cs`) preserves that address through value updates: a fits-in-place rewrite overwrites the slot's bytes; an oversize rewrite appends the new row elsewhere and installs a single-level forwarding pointer at the original slot.
Either way the row's visible address is unchanged, so positioned `WHERE CURRENT OF` DML reaches the row the cursor sits on whatever key it has.

### The keyset row locator

A T-SQL KEYSET keys on a row locator every participating base table has to carry, and a table with none converts the cursor to **`Snapshot | Read Only`** — positioned DML through it is then **Msg 16929**.
The gate sits where sensitivity resolves (`Simulation.Cursor.cs`), so it catches every route to KEYSET, and it reads `CursorSourcePlan.SupportsKeyset`, which walks the plan's flattened `IdentityTables` — so a deferred body's base tables and both sides of a join are covered.
The converted cursor drops its plan and takes the same STATIC path a non-navigable query takes: membership *and* values freeze at OPEN, `@@CURSOR_ROWS` is the row count, and the API path reports the conversion in its `scrollopt` / `ccopt`.

What counts as a locator, probe-confirmed against `sys.dm_exec_cursors(@@SPID).properties`:

| Table carries | Real | Simulator |
|---------------|------|-----------|
| a PRIMARY KEY, clustered or nonclustered | Keyset | KEYSET |
| a UNIQUE constraint | Keyset | KEYSET |
| a unique nonclustered index, or a unique clustered one | Keyset | KEYSET |
| a **disabled** unique index | Keyset | KEYSET |
| a **non-unique clustered** index | Keyset | KEYSET |
| a unique index on a PERSISTED computed column | Keyset | KEYSET |
| nothing (a bare heap, permanent or `#temp`) | Snapshot / Read Only | STATIC |
| only a non-unique nonclustered index | Snapshot / Read Only | STATIC |
| only a **filtered** unique index | Snapshot / Read Only | STATIC |
| an IDENTITY column and no key | Snapshot / Read Only | STATIC |
| a `rowversion` column and no key | Snapshot / Read Only | STATIC |

Two shapes of the rule read oddly and are probe-confirmed both times.
A *disabled* unique index qualifies — real reads the index's presence in metadata rather than its usability, and the cursor takes positioned DML through it.
A *non-unique clustered* index qualifies because SQL Server's uniquifier makes the clustered key fix one row.
Mere existence anywhere on the table is the whole test: the locator's columns need not be projected, or referenced at all.

Every route to KEYSET takes the gate — an explicit `KEYSET`, the KEYSET a plain `SCROLL` implies, the [row-limit](#row-limited-cursors) cap, the [ORDER BY](#index-delivered-order-by) cap, and the `SET @c = CURSOR KEYSET FOR …` cursor-variable form.
DYNAMIC needs no locator and is untouched: an explicit `DYNAMIC` and the bare forward-only default both stay DYNAMIC over a keyless table.
Across a join, *every* participating table must qualify — one keyless side converts the whole cursor.
`TYPE_WARNING` reports the conversion with **Msg 16956** like any other downgrade, for the implied request as much as a spelled-out one.

**API server cursors are exempt.**
The `sp_cursoropen` family keeps KEYSET over a keyless table and takes positioned `sp_cursor` DML through it, keying on the row address the way this engine always does — probe-confirmed, and the split `sys.dm_exec_cursors` itself reports as `API | Keyset` against the T-SQL cursor's `TSQL | Snapshot | Read Only`.
`SimulatedDbCommand.ApiServerCursor` → `BatchContext.ApiServerCursor` carries the origin from the TDS endpoint's synthesized `DECLARE` / `OPEN` pair to the gate.

### What a keyset member keys on

Each base table's rows are identified by one key, resolved per plan as `CursorIdentityKey` and probed row by row on 2026-09-29 against SQL Server 2025:

| Table carries | A member is | Status after the change |
|---------------|-------------|-------------------------|
| a clustered index, unique (PRIMARY KEY, UNIQUE CLUSTERED, or a unique clustered index) | its key's values | `-2` when an UPDATE changes them, `0` when it assigns them their own value |
| a non-unique clustered index | its key's values plus the uniquifier | `-2` whenever an UPDATE *assigns* a key column, even to its own value, and after a delete and re-insert of the same key |
| a heap with a PRIMARY KEY | the PRIMARY KEY's values | `-2` when an UPDATE changes them |
| a heap with only UNIQUE constraints and unique indexes | the one created first — a disabled unique index counts | `-2` when an UPDATE changes it |
| a heap with none (an API server cursor only — a T-SQL one converts) | its address | `-2` after a delete |

A nonclustered PRIMARY KEY beside a clustered index is not what the member keys on: updating the key moves nothing, while updating the clustered key does.
Collation equality decides a key match (`'b'` → `'B'` keeps a case-insensitive unique member), where the uniquifier makes any assignment a new row.

The uniquifier is `Heap.Uniquifiers`: an UPDATE, MERGE, or ON UPDATE CASCADE that assigns a column of a non-unique clustered key draws the row a fresh value from a per-heap counter (`ClusteredScan.NoteKeyAssignment`), and the undo log restores the old one on rollback — real's rolled-back key update leaves the member whole.
A row never so updated reads 0, so the member matches on its key, its uniquifier and its address together.
A row another transaction is writing is listed by the uniquifier it had before (`BatchContext.UniquifierToListBy`), so the cursor waits for it there, as real's does, rather than pass it for one that a rollback then puts back.

A cursor walks a clustered table in its key order — NULLs first under an ascending column, reversed under a descending one — then by uniquifier, and a heap in write order (`CompareCursorRows`), for KEYSET membership and DYNAMIC navigation alike; an ORDER BY's ties fall to the same order, and a join nests each source's.
So a DYNAMIC cursor meets a row whose key an UPDATE moved ahead of it again, a row moved behind it never, and duplicates of a non-unique key in the order their uniquifiers were drawn — insertion order, with a row an UPDATE moved onto the key after the ones already there.

### Which shapes are navigable

Navigability resolves in two passes.
`ComputeCursorShape` runs at SELECT-parse time (beside the view-updatability capture in `Selection.Execution.cs`) and rejects the statement-level constructs no source set can rescue: DISTINCT, an aggregate / GROUP BY / HAVING, a window function, a set-op chain, a parenthesized join group, and any join kind outside INNER / CROSS / LEFT / RIGHT / FULL / CROSS APPLY / OUTER APPLY.
A `TOP` / `OFFSET` / `FETCH` limit is *not* a rejection — it rides along as `CursorShape.RowLimit`, unresolved so its operands re-evaluate against the batch that OPENs.
`TryBuildCursorPlan` then runs at **DECLARE CURSOR** time and resolves each FROM slot, which is what makes a cursor KEYSET / DYNAMIC-eligible.
Deferring the second pass is load-bearing: a view slot's body has to be parsed to see what it reads, and DECLARE is both cheap enough to afford that and the point real SQL Server fixes the cursor's plan at.

A slot resolves when it is a direct base-table scan, or a **deferred body the cursor can follow** — a derived table, a CTE reference, an APPLY right side, or a view — whose own shape resolves in turn, to any depth.
A slot whose rows a *generator* produces (a TVF, a catalog view, `VALUES`, `OPENJSON`, PIVOT, `.nodes()`, a linked server) never resolves, nor does a `FOR SYSTEM_TIME` source; one unresolved slot forces the whole cursor to STATIC.
Both of those match real, which reports the same shapes as read-only snapshots.

Probed against SQL Server 2025 with `sys.dm_exec_cursors(@@SPID).properties`, which reports the effective type:

| Shape | Real | Simulator |
|-------|------|-----------|
| single base table | Dynamic | DYNAMIC |
| 2-, 3-table JOIN; LEFT / RIGHT / FULL / CROSS; comma FROM; self-join | Dynamic | DYNAMIC |
| JOIN + WHERE, JOIN + ORDER BY on an indexed column | Dynamic | DYNAMIC |
| CROSS / OUTER APPLY | Dynamic | DYNAMIC |
| derived table (with WHERE, over a join, nested), CTE | Dynamic | DYNAMIC |
| view over one table, view over a join, view over a view, derived table over a view, view joined to a base table | Dynamic | DYNAMIC |
| TVF (`STRING_SPLIT`), `OPENJSON`, `VALUES` constructor | Snapshot / Read Only | STATIC |
| `FOR SYSTEM_TIME` (`AS OF` / `ALL` / `BETWEEN` / `FROM…TO` / `CONTAINED IN`, with or without `SCROLL`) | Snapshot / Read Only | STATIC |
| `TOP n` / `TOP n PERCENT` / `TOP n WITH TIES` / `OFFSET…FETCH` (also inside a derived table, CTE or view body) | Keyset | KEYSET |
| ORDER BY a column no index delivers | Keyset | KEYSET |
| DISTINCT, GROUP BY, set op (also inside a derived table or view body) | Snapshot / Read Only | STATIC |
| any KEYSET row over a table carrying no [keyset row locator](#the-keyset-row-locator) | Snapshot / Read Only | STATIC |

The conversion boundary follows the deferred body's own constructs: a view whose body carries DISTINCT or GROUP BY is a read-only snapshot on both, a view whose body carries TOP is Keyset on both, and `DECLARE … DYNAMIC TYPE_WARNING` fires Msg 16956 for exactly those and stays silent for a plain view (probe-confirmed).

### Row-limited cursors

A `TOP n` / `TOP n PERCENT` / `TOP n WITH TIES` / `OFFSET … FETCH` limit stays navigable and **caps sensitivity at KEYSET**: the limit chooses which rows are members at OPEN, so there is no live set left for DYNAMIC to walk.
Probe-confirmed against `sys.dm_exec_cursors` — real reports `Keyset` with the limited row count for every one of those forms, whether the limit sits on the cursor's own statement or inside a derived table, a CTE or a view body, and whether the cursor asked for `SCROLL` or took the bare forward-only default.
`CursorSourcePlan.HasRowLimit` (this plan's own limit or any nested slot's) is what performs the cap, so `DYNAMIC` → KEYSET and the bare default → KEYSET; `DECLARE … DYNAMIC TYPE_WARNING` then fires Msg 16956 and `KEYSET TYPE_WARNING` stays silent, matching real.
The cap does **not** make the cursor scrollable: a bare row-limited cursor is still forward-only, and a scrolling direction there is Msg 16911 (including `ABSOLUTE`, since 16925 is dynamic-sensitivity only).

`EnumerateForCursor` takes an `applyRowLimit` flag, true only at OPEN, and applies the limit after the ORDER BY sort through the same `ComputeTopCap` the read path uses — so the rows admitted are exactly the rows the equivalent SELECT returns, `PERCENT`'s ceiling and `WITH TIES`'s boundary extension included.
Per FETCH the flag is false, which is the probed semantic: **membership is frozen**, so a member pushed out of the window by a mid-loop insert still fetches with status 0 and its live values, and only a genuinely deleted (or key-changed) member reports `@@FETCH_STATUS = -2`.

One exception, probe-confirmed: a limit written inside a **view** body re-evaluates on every FETCH, so a member the view no longer returns fetches as `-2` even though its base row still exists.
A derived table's or CTE's limit doesn't (real inlines those, landing the limit on the statement).
A fetch therefore judges a view's body again over the view's rows, its limit included (`Selection.ReadKeysetMember`), which also makes it compose outward — a TOP view read through a derived table is re-evaluated too.

Everything else about a row-limited cursor is ordinary KEYSET: values re-read live, positioned `WHERE CURRENT OF` UPDATE / DELETE reach the base row, and `SCROLL` makes `ABSOLUTE` position within the limited membership.
Covered by `CursorRowLimitTests`.

### Index-delivered ORDER BY

An ORDER BY an index delivers leaves the cursor DYNAMIC; one the plan would have to sort for **caps sensitivity at KEYSET**, since a sorted result is a materialized one.
Probe-confirmed against `sys.dm_exec_cursors`: `ORDER BY` an indexed column reports `Dynamic` with `@@CURSOR_ROWS = -1`, an unindexed one `Keyset` with the row count, and the converted cursor then behaves as an ordinary KEYSET — membership frozen at OPEN, values re-read live, a deleted member `@@FETCH_STATUS = -2`, positioned DML reaching the base row.
`CursorSourcePlan.OrderBySuppliedByIndex` performs the cap alongside `HasRowLimit`, so `DYNAMIC` → KEYSET and the bare default → KEYSET, and neither makes the cursor scrollable.

Each ORDER BY item resolves down to the base-table column it reads — through a positional ordinal, an output alias, a view's or derived table's projection, however deep — and the items are then grouped into maximal consecutive runs per base table.
A run is delivered when some key on its table matches it as a **leading prefix in a consistent direction** (all forward, or all reversed — the backward scan real does for `ORDER BY … DESC`); a run that items from another table follow must additionally be **unique**, since only a key that fixes one row leaves the next source free to decide the rest.
Items past a unique prefix of the same table are redundant and drop out, and an item reading no column at all (`ORDER BY (SELECT NULL)`) constrains no order — real drops it too.
The candidate keys are the table's PRIMARY KEY / UNIQUE constraints and its enabled unfiltered indexes; a non-unique index over a table with a clustered key carries that key's columns after its own (real appends the clustering key as the row locator) and becomes unique with them.

Probe-confirmed row by row, all covered by `CursorOrderCoverageTests`:

| ORDER BY | Real | Simulator |
|----------|------|-----------|
| the clustered PK, ASC or DESC; a nonclustered index's column; a `DESC` index's column either way | Dynamic | DYNAMIC |
| a unique prefix followed by anything of the same table (`id, v`) | Dynamic | DYNAMIC |
| a nonclustered index's column then the clustering key (`v, id`) | Dynamic | DYNAMIC |
| a composite index's prefix (`a` / `a, b`), uniformly reversed (`a DESC, b DESC`) | Dynamic | DYNAMIC |
| a positional ordinal, an output alias, or a view's renamed column resolving to any of the above | Dynamic | DYNAMIC |
| across a join, one indexed run per source, each but the last unique (`a.id, b.id`) | Dynamic | DYNAMIC |
| an unindexed column, on the statement or through a view / derived table / CTE | Keyset | KEYSET |
| a composite out of order (`b, a`), past its length (`a, b, c`), or with mixed directions (`a ASC, b DESC`) | Keyset | KEYSET |
| a filtered index's column (with no matching WHERE), a disabled index's column | Keyset | KEYSET |
| a keyless heap's unindexed column | Snapshot / Read Only | STATIC |
| an order-preserving expression over an indexed column (`v + 1`, `v * 2`, `CAST(v AS bigint)`) | Dynamic | *KEYSET* |
| a filtered index's column with the WHERE the filter matches | Dynamic | *KEYSET* |
| a unique run whose following run is decided by the join rather than an index (1:1 `a.id, b.c`) | Dynamic | *KEYSET* |

The keyless-heap row lands on a snapshot because the KEYSET the cap produces then meets the [row-locator gate](#the-keyset-row-locator); the two conversions compose.
The italicised rows are the residuals — see [Divergences](#divergences-from-sql-server-documented-not-byte-identical).
Real decides this on the finished plan (it converts exactly when the plan carries a Sort), so its reasoning reaches order-preserving expressions and functional dependencies the prefix rule doesn't; each residual converts where real wouldn't, which is the direction the conversion already runs in.

### Multi-source navigation

A cursor's position is the **flattened tuple of stable addresses** of every base table the plan reads — one entry per base-table scan anywhere in the tree, depth-first in slot order, with a null entry on the NULL-extended side of an outer join or an empty OUTER APPLY.
`CursorSourcePlan.SlotIdentityOffset` / `SlotIdentityWidth` locate each FROM slot's contiguous span, so a slot backed by a view over a join contributes two entries and a base-table slot one.
`Cursor.CurrentRids` and `CursorRow.Rids` are arrays of that width, which is what lets positioned DML reach a base table nested arbitrarily deep without the cursor knowing how it got there.

`EnumerateForCursor` scans each slot into a `CursorSlotScan` (bytes + the slot's identity span + its unique keys), folds the JOIN chain left-deep into row-index tuples (`FoldCursorTuples`), then runs the WHERE excluders and projections through the shared hoisted resolver — so the whole shape is re-derived wherever a FETCH walks it and mid-loop changes anywhere in it show.
A base-table slot walks its heap directly; a deferred slot re-enters the enumeration on its own nested plan and **re-encodes** the body's projected values into the bytes the outer plan's column resolution decodes (the source's declared `StoredSchema` — the same layout the deferred source's row stream carries on the ordinary read path), carrying the body's own addresses through unchanged.
That re-encode is the whole cost of the nesting: one row encode per deferred row per walk, on a path that already re-scans every participating heap per walk.
An APPLY right side correlates with the left, so it has no up-front scan — the fold appends its rows to the shared slot scan per left tuple, with `OUTER APPLY` null-filling an empty result.

Probe-confirmed consequences, all covered by `CursorMultiSourceTests` and `CursorDeferredSourceTests`:

- An UPDATE to a column on either side between FETCHes is visible on the next FETCH.
- A row inserted mid-loop appears — including a row inserted into the *inner* side of a CROSS JOIN, against an outer row the cursor hasn't reached yet.
- A row whose partner is deleted mid-loop silently vanishes from a DYNAMIC cursor and yields `@@FETCH_STATUS = -2` on a KEYSET one.
- `@@CURSOR_ROWS` is `-1` for the forward-only default and the row count for `SCROLL` (which resolves to KEYSET, exactly as on a single table — probe-confirmed for a view and a derived table too), and `FETCH ABSOLUTE` on a `SCROLL DYNAMIC` join cursor is Msg 16925 while `RELATIVE` walks.
- A view's own WHERE bounds cursor membership, and an APPLY cursor walks exactly the correlated pairs — the deferred body's predicate runs inside the fold, not as a post-filter.

The fold joins row-index tuples rather than rows, so every intermediate row keeps its per-source address, and a level whose ON predicate equates its source with the sources left of it buckets its rows by those keys as the read path's hash join does ([`joins.md`](joins.md#joindriver)), judging the rest of the predicate over the rows a left tuple's keys find, where a nested loop judged it over every pair: a KEYSET cursor's OPEN over a join of two 16,000-row tables took 16 s and takes 165 ms (measured 2026-10-26, Release), against real's 33 ms.
A DYNAMIC fetch reads one row at its addresses where the [kept order](#sensitivity-model-probe-confirmed) serves it, each slot's scan confined to its row of the tuple and a deferred slot's body to its span.

## FAST_FORWARD

A `FAST_FORWARD` cursor — named so, or one that is forward-only and read-only (`READ_ONLY` or `FOR READ ONLY`, with neither `SCROLL` nor a sensitivity keyword), which `sys.dm_exec_cursors` reports as `Fast_Forward` — runs its plan as the fetches go (probed 2026-09-29 against SQL Server 2025).
Over a navigable shape whose ORDER BY an index delivers it reads live rows: an insert ahead appears, an update shows, a delete ahead vanishes, and a row whose clustered key moved ahead comes round again — `CursorSensitivity.Dynamic` with `Cursor.FastForward` set.
A plan that has to finish a sort or a row limit first, and a non-navigable shape, settle every row and value at OPEN — `CursorSensitivity.Static` — and neither needs a row locator.
One of a row at most, though, an aggregate or a `TOP 1`, is computed at the first FETCH, sort and all, and so is one over no table or a `UNION ALL` of plain reads: a change made between the two shows, and a query that fails does so where the failing row is fetched, and at each fetch after it (`Selection.ComputesAtFirstFetch`, probed 2027-01-01 against SQL Server 2025).
Not followed: a `UNION ALL` over views, settled at OPEN here.
What a live cursor's query computes without reading a row, a select list's `1/0` or a `WHERE` of constants, is evaluated as its plan starts, which is a T-SQL cursor's first FETCH and an API cursor's open, and raises there whether a row comes or not; a keyset's select list waits for its row (`Selection.StartCursor`, probed 2027-01-01).
A `DISTINCT` projecting a key that determines every source it reads — a primary key, unique constraint or unique index, through a derived table, a view or a join on the other side's key — and a `GROUP BY` with no aggregate whose groups hold one row each are dropped as real's optimizer drops them, so such a cursor reads live too; a DYNAMIC or KEYSET request over the same query is still a snapshot (`CursorShape.FastForwardOnly`, probed 2026-10-17 against SQL Server 2025).
Either way `@@CURSOR_ROWS` reads -1 and `CURSOR_STATUS` 1 while open, an empty cursor included, TYPE_WARNING never fires, and `ABSOLUTE` is the forward-only Msg 16911 rather than the dynamic Msg 16925.
An API server cursor's FORWARD_ONLY READ_ONLY request keeps its own negotiation and isn't read as FAST_FORWARD — see [`tds-endpoint.md`](tds-endpoint.md#api-server-cursors-sp_cursor-rpc-family).

## FETCH

`FETCH [NEXT|PRIOR|FIRST|LAST|ABSOLUTE n|RELATIVE n] [FROM] <cursor> [INTO @v,…]` — a direction takes the `FROM`, `FETCH NEXT c` being Msg 102 near the direction (probed 2026-10-02).

- **Scrollability**: naming a sensitivity implies `SCROLL` — `STATIC`, `KEYSET` *and* `DYNAMIC` all scroll unless `FORWARD_ONLY` / `FAST_FORWARD` says otherwise (probe-confirmed).
  A cursor that names none is forward-only and allows only `NEXT`.
- **`ABSOLUTE` on a dynamic-sensitivity cursor** other than a FAST_FORWARD one → **Msg 16925** (`"The fetch type Absolute cannot be used with dynamic cursors."`, direction title-cased).
  Real checks this *before* scrollability, so a bare `FORWARD_ONLY` cursor — which defaults to dynamic sensitivity — reports 16925 for `ABSOLUTE` and 16911 for everything else.
- **Any other non-`NEXT` direction on a non-scrollable cursor** → **Msg 16911** (`"fetch: The fetch type prior cannot be used with forward only cursors."`), whose direction name is **lower-cased**, unlike 16925's.
- **`RELATIVE` is legal on a scrollable DYNAMIC cursor** and walks the live set one row at a time, since there's no stable ordinal to jump to; a zero offset re-reads the current row.
  `ABSOLUTE` is the only direction dynamic sensitivity rejects.
- **INTO** assigns the projected columns to the variables (coerced to each declared type).
  A count mismatch raises **Msg 16924** regardless of whether the FETCH lands on a row.
  On a successful fetch the variables are written; on `-1` (past end) they retain their prior value (probe-confirmed).
- **Without INTO** every FETCH yields a result set — one row when it lands, empty past either end — whose columns end in a hidden `ROWSTAT` int (`VisibleFieldCount` excludes it, and so does `GetValues`), matching what SqlClient reports against SQL Server 2025 (probed 2026-09-25).
  ROWSTAT is 1 for a fetched row and 2 for a deleted keyset member.
- **A deleted keyset member (`-2`) still lands on a row**, which reads as NULL in each column the projection reports nullable and as the type's zero in the rest — 0, the empty GUID, 1900-01-01 for `datetime`, 0001-01-01 for the newer dates, a bounded string or binary filled to its declared length with spaces or zero bytes, an empty `max` value.
  That row goes into INTO variables as well as into the result set (probed 2026-09-25).
- `@@FETCH_STATUS`: `0` success, `-1` past end / no row, `-2` keyset member deleted; a fetch that fails — a cursor that isn't there, a direction refused, a row whose projection raises, a variable its value doesn't fit — reads `-1` (probed 2026-10-02 and 2026-12-29).
  One whose `INTO` list can't take the row puts it back: the next fetch starts from where that one did, and the cursor is on no row until then, a positioned write being Msg 16931 (`Cursor.PutFetchedRowBack`, probed 2026-12-30).
- `FETCH … INTO` takes the conversions an assignment does, and a money value into a string; another pair of types is **Msg 16922** as the fetch lands on a row, before any variable is written (probed 2026-12-29).
  Real's cursor then stands where it was, where this one has moved.
- `@@CURSOR_ROWS` reads 0 once a `CLOSE` or `DEALLOCATE` ran (probed 2026-10-02).
- **A table redefined since the DECLARE** — a column added, dropped or renamed, an index created, a statistic dropped, a foreign key put on it, `sp_recompile`, the table renamed or dropped, even if made again — or a view or function the query names altered fails the OPEN of any cursor with **Msg 16943** state 4, and each later fetch of a KEYSET, DYNAMIC or FAST_FORWARD one, while an open STATIC cursor reads on from the rows it copied (probed 2026-10-03 and 2026-12-28 against SQL Server 2025).
  A TRUNCATE is no redefinition, nor is a change that was rolled back, a statement that failed, a REORGANIZE, or one that found nothing to change: the cursor opens, or fetches on, over the rows there are, a KEYSET's members found again by their keys.
  OPEN and each fetch but a STATIC one hold their tables' definitions as a SELECT does, so either waits for a session with such a change open, under `READ_COMMITTED_SNAPSHOT` too, where the reads take no other lock (`Cursor.HoldTables`; `tools/concurrency`, `cursor-definitions`).
  The cursor notes each table's `HeapTable.DefinitionVersion` as it opens; a fetch once decoded rows in the new layout with the old one and failed outside any SQL error.

## WHERE CURRENT OF

`UPDATE t SET … WHERE CURRENT OF c` / `DELETE FROM t WHERE CURRENT OF c` target exactly the row the cursor is positioned on, found by matching the address the cursor recorded for the identity slot the target resolved to (`PositionedCursorTarget` + `CursorRowMatches`).
The UPDATE / DELETE parsers branch in their WHERE clause: `Keyword.Current` → `ParseWhereCurrentOf`, otherwise a normal boolean WHERE.
The SI tombstone pre-flight is skipped for positioned DML (the cursor already fixed a single live row).
A positioned write that fails on the cursor — no row fetched (Msg 16931), a column outside `FOR UPDATE OF` (Msg 16932) — is followed by Msg 3621, as an ordinary write's error is (probed 2026-10-02).

**The target names a table, not a cursor alias**: `UPDATE a SET …` where `a` is only the cursor's alias is Msg 208 (`Invalid object name 'a'`) from ordinary name resolution, matching real.

### Reference provenance

The target is matched by the reference **as written**, not by the base table behind it — real resolves positioned DML against the reference the cursor's own FROM used, and the simulator carries that as `CursorSourcePlan.IdentityViews` (the view stamping each identity entry, or null).
`ParseWhereCurrentOf` receives the view the statement named alongside the base table the UPDATE / DELETE parser already resolved it to, and both must agree.
Probe-confirmed:

| Cursor reads | Statement must name | Naming anything else |
|--------------|--------------------|----------------------|
| base table `t` | `t` | Msg 16933 |
| view `v` (over one table, over a join) | `v` | Msg 16933 — including the base table under it |
| view `vv` over view `v` | `vv` | Msg 16933 — including the inner `v` *and* the base table |
| derived table / CTE / APPLY body over `t` | `t` | Msg 208 for the alias / CTE name, Msg 16933 for an unrelated table |
| derived table / CTE over view `v` | `v` | Msg 16933 for the base table |

A view is opaque and a query body is transparent, so the two compose: `(SELECT … FROM v) d` is addressed by `v`, and a view whose body reads a derived table is addressed by the view.
Everything the view's own DML path enforces then applies to the positioned write — a `WITH CHECK OPTION` view raises **Msg 550** when the new value would leave the view (probe-confirmed), a DELETE through the same view is unaffected, and a view with a plain WHERE accepts a write that pushes the row out of range.
A view over a JOIN carries its own rule with it: a positioned UPDATE whose SET list lands in one base table writes through, one spanning both is **Msg 4405**, and a positioned DELETE is **Msg 4405** — see [`programmable.md`](programmable.md#dml-through-a-join-view).

`ParseWhereCurrentOf` validates, in this order:

| Condition | Error |
|-----------|-------|
| cursor is read-only (STATIC / FAST_FORWARD / `FOR READ ONLY`) | **Msg 16929** `The cursor is READ ONLY.` + **Msg 3621** (probed 2026-09-29) |
| the reference isn't one the cursor reads, or a `FOR UPDATE OF` list names none of the slot's surface columns | **Msg 16933** `The cursor does not include the table being modified or the table is not updatable through the cursor.` + **Msg 3621** (probed 2026-10-01) |
| the reference reaches more than one identity slot (self-join, including a self-joined view) | **Msg 16961**, severity 0 info — binds the *first* instance and continues |
| cursor isn't positioned on a row (before first FETCH, past the end) | **Msg 16931** `There are no rows in the current fetch buffer.` |
| the target's slot is the NULL-extended side of an outer join or an empty OUTER APPLY, **or** the cursor sits on a keyset hole (last FETCH reported `-2`) | **Msg 16947** + **Msg 3621** `No rows were updated or deleted.` |
| a positioned UPDATE assigns a column outside the `FOR UPDATE OF` list | **Msg 16932** |
| OPTIMISTIC cursor whose row changed out-of-band | **Msg 16947** + **16934** + **3621** |

All probe-confirmed, including the split real makes between 16933 and 16931: naming an unrelated table is 16933 even when the cursor *is* positioned, while naming a correct table before any FETCH is 16931.
The off-a-row cases split by cause, also probe-confirmed: before the first FETCH and past the end are 16931, while a keyset hole is 16947 — the member is gone, so there is nothing to update rather than nothing in the buffer (`Cursor.OnKeysetHole`, set from the FETCH status).
Msg 16947 without the descriptive 16934 is the NULL-extended / keyset-hole case; the OPTIMISTIC conflict adds 16934 — and that detection reaches a base row behind a view, since it reads the flattened address the cursor recorded.
A cursor reading a partitioned view is a read-only snapshot, and a positioned write naming the partitioned view while one reads it ends the session — see [`programmable.md`](programmable.md#partitioned-views).

## Scope: GLOBAL vs LOCAL

Two independent cursor namespaces, both probe-confirmed against SQL Server 2025:

- **GLOBAL** cursors live on `SimulatedDbConnection.Cursors` and persist for the connection (visible across GO-separated batches).
  An error that cuts a batch or body short deallocates those it declared, and those of what it called, whether or not a `TRY` further out catches it; one compiling a statement of it — a missing object — doesn't, and a cursor an earlier batch declared stays (`Simulation.DropCursorsCutShort`, probed 2026-12-27).
- **LOCAL** cursors live on `BatchContext.LocalCursors` and are implicitly deallocated, as cursor variables are, when the frame exits, however it ends: a batch, a procedure, a trigger, a function, an `EXEC('…')` or `sp_executesql` batch.
  `DeclareCursorInScope` picks the map and `TeardownFrameCursors` releases them; whatever runs a body calls it on the way out.

Default scope is the database's `CURSOR_DEFAULT` option — **GLOBAL** as installed (`is_local_cursor_default = 0` for every system and freshly-created database), LOCAL once `ALTER DATABASE … SET CURSOR_DEFAULT LOCAL` sets it (probed 2026-10-02 against SQL Server 2025).
A function's cursor is LOCAL whatever that says, so `GLOBAL` there is **Msg 1048** at `CREATE` (probed 2026-12-27).
A name may exist in **both** scopes at once.
Resolution at a use site (`OPEN` / `CLOSE` / `DEALLOCATE` / `FETCH … FROM` / `WHERE CURRENT OF`):

- Unqualified name → **LOCAL first, then GLOBAL** (probe-confirmed: an unqualified `OPEN c` / `FETCH c` binds the LOCAL `c` when both exist).
- `GLOBAL name` → the global map only.
- Unqualified `DEALLOCATE` removes from LOCAL first (probe-confirmed).

`ResolveCursor` / `ReadCursorReference` in `Simulation.Cursor.cs` centralize this; the use-site parsers all route through them.
`CURSOR_STATUS(scope, name)` is scope-aware: `'local'` / `'global'` consult the respective named map, `'variable'` consults the cursor-variable namespace, and asking the wrong scope returns `-3`.
A NULL or unknown source, or a NULL or empty name, raises Msg 16902 (the source judged first), so the function never answers NULL.

## Cursor variables

`DECLARE @c CURSOR` registers an unallocated slot in `BatchContext.CursorVariables` (a namespace parallel to scalar `Variables` and `TableVariables`; `DECLARE @c CURSOR` routes through `TryParseDeclare`'s CURSOR case).
A cursor variable is a **refcounted reference** to a shared `Cursor` object, so multiple variables share one cursor — **including position** (a fetch on either advances the same cursor).
Probe-confirmed matrix:

| Operation | Effect |
|-----------|--------|
| `DECLARE @c CURSOR` | slot = null; `CURSOR_STATUS('variable','@c')` = **-2** |
| `SET @c = CURSOR [opts] FOR <select>` | builds an unnamed cursor (`IsUnnamed`, refcount 1); status **-1** until OPEN |
| `SET @c2 = @c` / `SET @c = named_cursor` | shares the referenced cursor (refcount++) |
| `OPEN`/`FETCH`/`CLOSE`/`DEALLOCATE @c` | operate on the referenced cursor |
| `DEALLOCATE @c` | drops this variable's reference, returns the slot to -2; the cursor is destroyed only when the last reference goes (`ReleaseVariableReference`) |
| `FETCH … FROM @c` on an unallocated slot | **Msg 16950** (`"The variable '@c' does not currently have a cursor allocated to it."`, class 16 state 2) |

`SET @c = CURSOR …` reuses the shared `BuildCursorDefinition` parser (the same one `DECLARE name CURSOR` uses).
Refcount changes flow through `RebindCursorVariable` (release old, increment new) and `ReleaseVariableReference` (decrement, destroy unnamed-at-zero).

**Cursor parameters** (`CREATE PROC p @c CURSOR VARYING OUTPUT AS …`, or `@c CURSOR [OUTPUT]` in `sp_executesql`'s declarations, where `VARYING` is **Msg 10725**) seed a cursor variable in the called frame (`BatchContext.SeedCursorParameter`), of which `CURSOR_STATUS` answers -3 there.
Passed without `OUTPUT`, the caller's variable goes in with the cursor it holds, for the body to open, fetch and close; passed with it, it has to hold none, and takes back the one the body `SET` and opened (refcounted, so it survives the frame's `TeardownFrameCursors`) — with `sp_executesql` the usual way to a cursor over a dynamic query.
Anything else for a cursor parameter is **Msg 206**, as is a cursor for any other parameter, and nothing at all, `DEFAULT` included, **Msg 201**, or `sp_executesql`'s **Msg 8178** (probed 2026-12-27 against SQL Server 2025).
Probed 2026-09-29 against SQL Server 2025: the parameter must be written `CURSOR VARYING OUTPUT`, in that order (**Msg 1051**, at CREATE, which leaves it and every later parameter undeclared, so the body's uses of them follow as Msg 137; probed 2026-10-19); only an argument written `OUTPUT` receives the cursor, and only an open one; a cursor variable already holding a cursor is **Msg 16951** there, before the body runs.
`DEALLOCATE` of an unallocated cursor variable is Msg 16950, as `OPEN` and `FETCH` of one are.

## Declaration grammar refusals

Contradicting options are **Msg 1048** naming the pair — in an order fixed per pair, not the order written — raised while the batch compiles, so nothing in it runs (probed 2026-09-29 against SQL Server 2025).
`ConflictingCursorOptions` in `Simulation.Cursor.cs` lists the pairs in the order real checks them, the first present being the one reported; `FOR READ ONLY` counts as `READ_ONLY`, and the SQL-92 `INSENSITIVE` conflicts with `FOR UPDATE`.
Real reports the error at the token after the declaration, or at its last line when the batch ends there.
Writing the same option twice is legal.
`READ_ONLY` beside `FOR READ ONLY` is **Msg 1058**; `INSENSITIVE` after `CURSOR` is **Msg 153** (the word belongs to the SQL-92 prefix, and is named lower-cased, for a `SET @c = CURSOR` too); and a SQL-92 prefix (`INSENSITIVE` / `SCROLL` before `CURSOR`) followed by any T-SQL option is **Msg 1049**.
The SQL-92 `INSENSITIVE` cursor is a forward-only snapshot unless `SCROLL` is written too.
A query carrying `SELECT … INTO` is **Msg 154** state 3 (probed 2026-10-02).

**Variables read at `DECLARE`.**
Every cursor type reads the variables its query names as the `DECLARE` found them, whatever they hold at `OPEN` or a later `FETCH` (`BatchContext.CursorDeclarationSnapshot`, which the query's variable references copy; probed 2026-10-02 against SQL Server 2025).
A cursor variable read or assigned as a scalar — `SELECT @c = 1` — is **Msg 16949**.

## FOR UPDATE OF

`FOR UPDATE OF (col, …)` captures the column list on the cursor (`Cursor.ForUpdateColumns`).
The list binds against the query's FROM sources while the batch compiles, whatever the cursor resolves to (probed 2026-09-29 against SQL Server 2025): a name no source carries — an output alias counts for nothing — is **Msg 207**, one only a constructed rowset such as `VALUES` carries is **Msg 412**, and an unprojected column, a joined table's, a view's own and a qualified `t.v` all bind.
A positioned `UPDATE … WHERE CURRENT OF` that assigns a column absent from the list raises **Msg 16932** (`"The cursor has a FOR UPDATE list and the requested column to be updated is not in this list."`).
`FOR UPDATE` without an OF list leaves every column updatable.
`ParseWhereCurrentOf` receives the UPDATE's assigned columns and checks them via `Cursor.IsColumnUpdatable`; DELETE passes null (no column gate).
FAST_FORWARD / STATIC / `FOR READ ONLY` cursors are implicitly read-only → positioned DML raises **Msg 16929** as before.

Over a multi-table cursor the list also narrows the updatable **slots** to those owning a listed column (`Cursor.IsSlotUpdatable`), so a positioned UPDATE *or* DELETE naming any other participating reference is **Msg 16933**, not 16932 — probe-confirmed: with `FOR UPDATE OF v` on `a JOIN b`, `DELETE FROM b … WHERE CURRENT OF` is 16933 while `UPDATE a SET id = …` is 16932 and `DELETE FROM a` succeeds.
A slot a view stamps is matched against the **view's** output columns rather than the base table's, so a `FOR UPDATE OF` list naming a renamed view column narrows as written.

## Concurrency: SCROLL_LOCKS and OPTIMISTIC

`Cursor.Concurrency` (`Default` / `ScrollLocks` / `Optimistic`) is resolved at DECLARE for updatable cursors (read-only cursors ignore it).

- **SCROLL_LOCKS** holds a **cursor-scoped U lock** on the currently-fetched row plus a table-IX from its first fetched row until it closes, neither over a table read `WITH (NOLOCK)`.
  The locks live directly on the `Cursor` (`scrollTableLock` / `scrollRowLock`), *not* in the statement / transaction release lists — probe-confirmed they persist across autocommit statement boundaries while the cursor is positioned.
  Each FETCH moves the U onto the new row (`MoveScrollLock` releases the row scrolled off); a concurrent writer of the held row blocks (U-X conflict), a writer of any other row proceeds.
  Positioned UPDATE upgrades the row to X through the normal writer path (the cursor's U and the writer's X coexist under same-owner re-entrance).
  Locks release on CLOSE, the last DEALLOCATE, frame teardown (LOCAL), and connection dispose (`ReleaseScrollLocks`).
  See [`locking.md`](locking.md).
- **OPTIMISTIC** holds no lock.
  At each FETCH, and after the cursor's own positioned UPDATE, the row's full stored bytes are snapshotted (`optimisticSnapshot`); a positioned UPDATE / DELETE re-reads the live bytes at the row's address and, if they differ (a value change, a rowversion bump, or the row's deletion), raises the optimistic-conflict chain: **Msg 16947** (`"No rows were updated or deleted."`, class 16 state 1 — the number a SqlClient consumer catches) plus the descriptive class-0 **Msg 16934** (`"Optimistic concurrency check failed. The row was modified outside of this cursor."`) and **Msg 3621**, all reproduced in `SimulatedSqlException.Errors`.
  A full-row byte compare subsumes both of real SQL Server's detection bases — the rowversion column when the table has one (its bytes change on any update), a column checksum otherwise.
  The compare comes after the write's U has waited out the row's other writers (`Cursor.CheckOptimisticConflict`), as real's does (probed 2026-10-03 against SQL Server 2025: `LCK_M_U`, then the conflict chain for a row deleted and inserted again meanwhile); comparing first let the write find its row gone afterwards and report success having changed nothing.

## TYPE_WARNING

`TYPE_WARNING` emits **Msg 16956** (`"The created cursor is not of the requested type."`, info severity via `BatchContext.AppendInfoError`) at **DECLARE** time (probe-confirmed, not OPEN) when the requested sensitivity was silently converted to a lesser one — DYNAMIC / KEYSET over a non-navigable shape (DISTINCT, GROUP BY, aggregate, set op, a generator source, or a deferred body carrying any of those) forced to STATIC, DYNAMIC over a row limit or an unindexed ORDER BY forced to KEYSET, or KEYSET over a table carrying no [row locator](#the-keyset-row-locator) forced to STATIC.
The request the keywords **imply** counts as much as one spelled out, probe-confirmed in both directions: a cursor naming no sensitivity (or only `FORWARD_ONLY`) implies DYNAMIC and warns when that converts, and a plain `SCROLL` implies KEYSET and warns when *that* converts to a snapshot.
`STATIC` / `INSENSITIVE` / `FAST_FORWARD` never warn — a snapshot is what they asked for.
It surfaces through the standard `InfoMessage` pipeline.
A deferred body the cursor *can* follow warns about nothing, matching real: `DECLARE … DYNAMIC TYPE_WARNING` over a plain view is silent on both, and over a DISTINCT or TOP view fires on both (probe-confirmed).

## What a fetch reads

An `OPEN` and each `FETCH` read as a `SELECT` of the cursor's query would at that moment, under a lock plan made then (`Selection.CursorReads`): `tools/concurrency/scenarios/cursor*.txt` hold real's answers for every kind of cursor at every isolation level, beside every kind of write and hint (probed 2026-12-25 against SQL Server 2025).

- **The level is the session's at the `OPEN` or `FETCH`**, whatever it was at the `DECLARE`, and each takes its tables' locks anew, so a `TABLOCKX` taken since the `OPEN` holds a fetch up.
  `DECLARE` notes where it bound each table (`DataLockPlan.Site`), and `BatchContext.PlanForRead` makes the plan from there, a subquery's in the select list and a static cursor's whole query included.
- **A row another transaction is writing is waited for as the fetch reaches it**, one it deleted or moved to another key where it stood, and none further along or that the `WHERE` seeks past, even through a view; `READPAST`, `NOLOCK`, `NOWAIT` and the versioned reads act as they do in a `SELECT`.
- **A dynamic cursor's `NEXT`, `PRIOR` or `RELATIVE` starts from the row it stands on**, and so waits for whoever is writing that one; `FIRST`, `LAST` and a keyset cursor's steps don't.
  `RELATIVE` steps one row at a time, waiting on each it passes, and a key deleted and put back where the cursor stands is one it has met.
- **Under `REPEATABLE READ` and `SERIALIZABLE`, or their hints, `UPDLOCK` and `XLOCK`**, a transaction keeps each row fetched, a keyset cursor every member from its `OPEN` on.
- **`SCROLL_LOCKS`** takes its U on the row besides, waiting for it, a dirty read's row included; under `SNAPSHOT` a row changed since the snapshot is Msg 3960.
  Its fetches read the rows as they stand and wait for whoever is writing one even under `READ_COMMITTED_SNAPSHOT`, where a keyset's `OPEN` still reads versions (`tools/concurrency/scenarios/scroll-locks.txt`).
- **A fetch refused a lock stays where it was**, and has sent its result's shape ahead of the error, as one whose select list raises has.

The rows a fetch chooses among are listed before any is locked: the cursor's kept order lists those in flight at every place they have been.
A row waited for is then taken as it stands, and one gone from its place is followed by its key to where a delete and insert put it (`CursorTableRead.Follow`), so the fetch goes on from row to row as real's scan does; after a wait, or for a row that has moved, it goes on in an order read anew, from the place it had reached.
Listing the rows again from the start instead never ends beside writers that never pause, and locking the table to end it holds a cursor up on rows it doesn't read and deadlocks sessions taking rows off a queue.
A listing goes on to the slots written as it ran, which a key a transaction deleted ahead of the walk and inserted again behind it takes (`Heap.EnumerateSlotsPast`).
A keyset cursor's `OPEN` waits for each member in its place in the same way.
A query whose rows can't be read one by one, an `APPLY` or a row limit under it or a side an outer join leaves without a match, is still listed again after each wait, and locks its tables in S for the rest of the statement once it has been 16 times (`CursorReads.ListAgain`), which no lock of real's answers to; a fetch whose session writes the table takes no such lock, as two would each wait on the other, where a keyset's `OPEN`, which has to have every row at rest at once, takes it all the same.
A `SCROLL_LOCKS` fetch has its U only after it has read the row, and so reads it again when it isn't what it was by then.
A session holds a cursor's scroll locks under a token of their own, which its transaction's locks don't conflict with and the deadlock detector follows (`LockManager.SharesSessionScope`): a fetch waiting while a scroll lock blocks the writer it waits for is a deadlock.

A fetch loop over 4,000 rows takes 47 ms over one table and 41 ms over a join, against 49 and 40 ms when it took no lock (measured 2026-12-25, Release).

## SET options and `SET ROWCOUNT`

A cursor keeps the SET options it was declared under (`CursorSetOptions`): an `OPEN`, or a `FETCH` from a KEYSET, DYNAMIC or FAST_FORWARD cursor, under any other values of `ANSI_NULLS`, `ANSI_PADDING`, `ANSI_WARNINGS`, `CONCAT_NULL_YIELDS_NULL`, `NUMERIC_ROUNDABORT`, `ANSI_NULL_DFLT_ON` / `_OFF`, `FORCEPLAN`, `NO_BROWSETABLE`, `DATEFORMAT`, `DATEFIRST`, `LANGUAGE` or `ROWCOUNT` is **Msg 16958** state 3, checked ahead of whether the cursor is open; a STATIC cursor fetches on, and an option changed and changed back leaves the cursor usable (all probed 2026-10-06 against SQL Server 2025).
`ARITHABORT`, `QUOTED_IDENTIFIER`, `NOCOUNT`, `XACT_ABORT`, `TEXTSIZE`, `LOCK_TIMEOUT`, the isolation level, `CURSOR_CLOSE_ON_COMMIT`, `DEADLOCK_PRIORITY` and `STATISTICS IO` aren't among them.

So the `SET ROWCOUNT` a cursor opens under is the one it was declared under, and it caps a STATIC or KEYSET cursor's population as it caps a query — `@@CURSOR_ROWS` reads the cap — while a DYNAMIC cursor fetches past it.

## Per-row projection

A KEYSET, DYNAMIC or FAST_FORWARD cursor evaluates its select list only as a fetch lands on a row (`Selection.CursorRow.ProjectionError`), so `SELECT 1 / (id - 2)` fetches row 1 and fails on row 2, the failed fetch leaving the cursor where it was — a second `FETCH NEXT` meets row 2 again — and `@@FETCH_STATUS` at -1; a STATIC cursor, which projects as it populates, fails its `OPEN` (probed 2026-10-02 and 2026-10-06 against SQL Server 2025).

## `SET CURSOR_CLOSE_ON_COMMIT`

With the option on, a `COMMIT` or `ROLLBACK` that ends a transaction closes every cursor opened inside it — static and cursor-variable cursors included — so a later `FETCH` is Msg 16917 and `CURSOR_STATUS` reads -1 (probed 2026-09-28 against SQL Server 2025).
A cursor opened before the transaction began stays open, as does one when an inner `COMMIT` only decrements `@@TRANCOUNT`, when a rollback to a savepoint ends nothing, or when an auto-commit statement's own transaction ends.
With the option off, neither `COMMIT` nor `ROLLBACK` closes anything, a dynamic or keyset cursor included.
`Cursor.Open` records itself on the session's transaction (`SimulatedDbTransaction.OpenedCursors`), whose end closes the list when the option is on.
`@@OPTIONS & 4` reports the option, `SET ANSI_DEFAULTS ON` turns it on, and a procedure's `SET` of it reverts on return — see [`session-options.md`](session-options.md).

## Describing cursors

`sp_cursor_list @cursor_return OUTPUT, @cursor_scope` and `sp_describe_cursor` / `_columns` / `_tables @cursor_return OUTPUT, @cursor_source, @cursor_identity` answer through a cursor variable they allocate: a scrollable read-only snapshot of their rows (probed 2026-09-29 against SQL Server 2025).
A cursor row carries the reference name, the cursor's name (a cursor a variable's `SET` built is named by that variable, whichever variable reaches it), scope (1 local, 2 global), `CURSOR_STATUS`, model (1 static, 2 keyset, 3 dynamic, 4 fast forward), concurrency (1 read-only, 2 scroll locks, 3 optimistic — the default of an updatable cursor), scrollability, open state, the qualifying row count (0 closed, -1 dynamic or fast forward), the cursor's own last fetch status (-9 before any, kept through CLOSE), column count, and the last operation with its row count (`Cursor.LastOperation`: 1 OPEN, 2 FETCH, 4 positioned UPDATE, 5 positioned DELETE, 6 CLOSE).
`sp_cursor_list` lists the scope's cursors in declaration order, local cursors and cursor variables at scope 1; an out-of-range scope is an informational Msg 16902 that leaves the variable unallocated.
A column row's flags are 0x2 for a fixed-length type, 0x4 for a column the projection reports nullable, and 0x10 for one a positioned UPDATE may assign — never through a read-only cursor, for a rowversion or a computed column, and only for listed columns under `FOR UPDATE OF`; the size is the storage length, 2147483647 for a `max` or LOB type; the ordering columns are always 0 / NULL.
A table row names each table or view the query reads — a view as itself, a `#temp` table under tempdb — for a static cursor as much as a keyset one, with no hint or lock type.
A NULL or unknown source is Msg 16902 (state 40 / 42), a NULL identity Msg 16902 state 43, a missing cursor Msg 16916 state 4, and an undeclared variable Msg 137 state 100, each from the procedure's own line.

### `sys.dm_exec_cursors`

`sys.dm_exec_cursors(session_id)` lists every cursor a session has declared, open or not, with real's 22 columns and shapes (probed 2026-09-30 against SQL Server 2025); 0 or NULL lists every session's, and a session id nobody holds none.
Another session's local cursors and cursor variables are listed while its batch holds them — a blocked one's, for instance — through the session's `FrameCursors` (probed 2026-10-17).
A session without `VIEW SERVER STATE` sees only its own, and the wrong argument count is Msg 313 / Msg 8144 at line 12, as for the other `sys.dm_exec_*` functions.

- **`properties`** is `TSQL | <type> | <concurrency> | <scope> (0)`: `Dynamic`, `Keyset`, `Snapshot` or `Fast_Forward`, then `Read Only`, `Optimistic` or `Scroll Locks`, then `Local` for a `LOCAL` cursor and `Global` otherwise, a cursor variable's included, which is named by its variable (`@cv`).
- **`sql_handle`** is the declaring batch's handle, and **`statement_start_offset`** / **`statement_end_offset`** the byte offsets of the `DECLARE`'s first and last characters in it, so `sys.dm_exec_sql_text` and a substring recover the declaration.
- **`statement_sql_handle`** / **`statement_context_id`** are the `DECLARE` text's Query Store statement handle (real's MD5 derivation, so the bytes match) and the store's context settings id for the session's settings — the declaration adds that row as real's does — while the database's store is READ_WRITE, and NULL with it off.
- **`fetch_status`** is the cursor's own last fetch status: -9 before any, kept through `CLOSE` and a re-`OPEN`.
- **`fetch_buffer_size`** is 1 while the last `FETCH` since `OPEN` landed on a row, else 0; an API server cursor's is the rows its last fetch buffered, `fetch_buffer_start` the first one's position (-1 when it buffered none, and for a DYNAMIC or FAST_FORWARD cursor) and `fetch_status` 0 once it has fetched (probed 2026-10-06).
- **`name`** is NULL for an API server cursor, whose `properties` lead with `API` where a T-SQL cursor's lead with `TSQL` (probed 2026-10-06).
- **`fetch_buffer_start`** is 0 before a `FETCH` since `OPEN`, before the first row and while closed, -1 past the last row, and on a row its 1-based position for a STATIC or KEYSET cursor and -1 for a DYNAMIC or FAST_FORWARD one.
- **`is_open`** follows `OPEN` / `CLOSE`; `is_async_population` and `is_close_on_commit` read 0 — the former under any `cursor threshold` too, real populating a 200,000-row KEYSET synchronously with the option at 0 and at 1000 and reporting its full `@@CURSOR_ROWS` straight after `OPEN` (probed 2026-10-17 against SQL Server 2025) — the latter for a cursor declared under `SET CURSOR_CLOSE_ON_COMMIT ON` too, as real reports one before its `OPEN` — and `ansi_position` 1.

## Not modeled yet

- **A dynamic cursor ordering a heap by its nonclustered key** may fetch a key again that others delete and insert again behind it: rows equal under the `ORDER BY` stand by their addresses here, and the new row's is further along.
- **A view's or derived table's select list is evaluated by a keyset cursor's `OPEN`**, where real leaves it to the `FETCH`: a lock its subquery is refused fails the `OPEN`.
- **A SERIALIZABLE cursor over a range of keys** waits at its first fetch for every delete or move in flight in the range, where real's waits once it comes to the key.
- **A SERIALIZABLE dynamic cursor stepping back over a range** doesn't lock the key the range starts past, which real's backward scan does.
- **A SCROLL_LOCKS cursor over a heap SERIALIZABLE holds in S** reports its row's U in the lock DMVs beside it, where real reports the table's locks alone.
- **An outer join's unmatched side** isn't held up by a row in flight that matches in neither the state it is in nor the ones it was in.

## Divergences from SQL Server (documented, not byte-identical)

- **A keyset or dynamic cursor over an outer join** recomputes a derived table's column for a row without a match on real, so that `ISNULL(p, 2)` reads 2 there, where its own `SELECT` and static cursor read NULL (probed 2026-12-30 against SQL Server 2025); every cursor here reads NULL.
- **`sys.dm_exec_cursors`' cost and plan columns** — `worker_time`, `reads`, `writes` and `dormant_duration` read 0 and `plan_generation_num` 1, where real's count work done and recompiles (a cursor declared in the batch that created its table reports its statement's recompile count there); `cursor_id` is the simulator's own handle numbering, and `statement_context_id` the simulator's own store's id.
- **A cursor declared in a module body** reports offsets into the body's text and a handle of it, where real's are into the module's whole definition.

- **A cursor over a generator source is forced STATIC** — a TVF, a catalog view, `VALUES`, `OPENJSON`, PIVOT, `.nodes()`, a linked server.
  Real reports these as read-only snapshots too (probe-confirmed for `STRING_SPLIT`), so the sensitivity matches; what diverges is only that the simulator arrives there by refusing to plan the slot rather than by the source having no key.
  A `FOR SYSTEM_TIME` source resolves the same way and likewise matches — real reports all five forms as `Snapshot | Read Only`, so positioned DML through one is Msg 16929 on both.
- **Which ORDER BYs an index delivers is decided from the declared keys**, not from a finished plan the way real decides it — see the residual rows of [Index-delivered ORDER BY](#index-delivered-order-by).
  Real keeps an order-preserving expression over an indexed column (`ORDER BY v + 1`) and a filtered index matching the statement's own WHERE dynamic, and its functional-dependency reasoning carries a unique run across a 1:1 join into a run no index delivers; the simulator converts all three to KEYSET.
- **Position is tracked by the flattened tuple of stable heap addresses**, one per base table the plan reads, made possible by `Heap.UpdateAt`'s in-place / forwarding-pointer design (the simulator's UPDATE doesn't relocate rows).
  KEYSET membership keys on the table's [identifying key](#what-a-keyset-member-keys-on).
  The uniquifier stand-in is drawn from a per-heap counter only when an UPDATE assigns a key column, so a row *inserted* onto a key after another row was moved onto it walks ahead of that row, where real draws the inserted row's uniquifier later (the order not probed).
  The ordinary read path's clustered scan orders duplicates by address, so a SELECT with no ORDER BY doesn't follow a moved row's uniquifier the way the cursor does.
- **A view body is re-parsed at DECLARE and the resulting plan is what the cursor re-folds**, so a `CREATE OR ALTER VIEW` between DECLARE and FETCH doesn't reach an open cursor; the ordinary read path re-parses the body per execution and would.
  Real fixes the cursor's plan at DECLARE too, so the direction matches; what isn't modeled is real's schema-change detection.
- **DYNAMIC navigation order without an ORDER BY is each source's scan order nested left-to-right** — clustered key order, or write order for a heap — where real walks its chosen plan's order.
  For the left-deep scan shape the two agree; a plan real would run differently (a hash join reordering the inner, a covering nonclustered index) could emit the same rows in another order.
  Real's plan over `p JOIN o ON o.p_id = p.id`, where only `p.id` is keyed, drives from `o` and seeks `p` for each of its rows, so a row an update joins to an earlier `p` row comes round at its `o` row's place, where here it comes next, at its `p` row's (probed 2026-10-26 against SQL Server 2025).
- **Under an ORDER BY an index delivers, a DYNAMIC cursor breaks ties by the sources' scan order**, where real follows its scan of the index: a descending ORDER BY over a non-unique index meets tied rows in descending clustered-key order there and in ascending order here, and a row whose clustered key an UPDATE changes, under an ORDER BY a unique index delivers, comes round again here where real's scan has passed its key (probed 2026-10-26 against SQL Server 2025).
- **A KEYSET cursor's members tied by its ORDER BY**, and a DYNAMIC one's where no index gives the order, stand in the sources' scan order here, where real lists them [as its sort leaves them](query.md#rows-an-order-by-ties) (probed 2026-12-26 against SQL Server 2025).
- **A KEYSET cursor over a derived table or CTE whose `TOP` picks its rows by an ORDER BY** lists its members in the sources' scan order here, where real lists them in that ORDER BY's, the order its plan sorted them in (probed 2026-10-26 against SQL Server 2025).
- **A KEYSET cursor over a heap whose identifying key is a unique index** walks write order here, where real's READ_ONLY and SCROLL_LOCKS keysets walk the index's key order and its default and OPTIMISTIC ones the heap's (probed 2026-10-19 against SQL Server 2025); the order follows the plan real picks per concurrency, like the static join's order beside it.
- **`@@CURSOR_ROWS` is `-1` throughout for DYNAMIC.**
  Real SQL Server may report a transient positive count for a freshly-opened dynamic cursor before the first fetch (asynchronous population heuristic); the simulator doesn't model the transition.
- **A deleted keyset member's row follows the projection's inferred nullability**, so where that isn't inferred (a deferred source) every column reads NULL where real zeroes the NOT NULL ones.
  A NOT NULL `geography` / `geometry` column reads NULL too: real sends a zero-length spatial value, which the parsed value model can't carry.
- **DECLARE CURSOR inside an un-taken `IF` branch** still parses (and resolves names in) its SELECT — the same eager-resolution quirk all statements share.
- **FAST_FORWARD settles two more redundant operators at OPEN** that real's optimizer drops and then reads live: a `GROUP BY` over a key that carries an aggregate (`SELECT a, MAX(b) FROM t GROUP BY a`), and a set operation whose other branch a contradiction empties (`UNION … WHERE 1 = 0`) (probed 2026-10-17 against SQL Server 2025).
- **Msg 1049's line** varies between runs on real (0 in most placements, a small number in others); the simulator reports 0.
- **`sp_describe_cursor_tables`' server name** is the simulator's `@@SERVERNAME`, and object ids are the simulator's own.
