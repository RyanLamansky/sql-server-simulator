# Indexes

`CREATE [UNIQUE] [CLUSTERED | NONCLUSTERED] INDEX` + `DROP INDEX` ship, with full grammar coverage for column ordering (ASC / DESC), INCLUDE columns, WHERE filter, and the WITH (options) clause.
The `sys.indexes` + `sys.index_columns` catalog views project rows for PRIMARY KEY constraints, UNIQUE constraints, CREATE INDEX-declared entries, and XML and spatial indexes (at their own 256000 / 384000 index-id ranges, every option at its default — probed 2026-09-26 against SQL Server 2025) JSON indexes (at 1216000 — see [`json-type.md`](json-type.md#json-indexes)) and vector indexes (at 1152000 — see [`vector.md`](vector.md#vector-indexes)).
Probe-confirmed against SQL Server 2025.

## Grammar

```sql
CREATE [UNIQUE] [CLUSTERED | NONCLUSTERED] INDEX name
    ON table (col [ASC | DESC] [, …])
    [INCLUDE (col [, …])]
    [WHERE filter]
    [WITH (option = value [, …])]
    [ON <filegroup>];

DROP INDEX [IF EXISTS] name ON table [, name ON table [, …]];
DROP INDEX [IF EXISTS] table.name [, table.name [, …]];   -- deprecated two-part form
```

The deprecated `DROP INDEX table.index` form (also `schema.table.index`) is accepted: the rightmost segment names the index, the remaining left segments name the table.
A missing index still raises **Msg 3701** through the same path as the `name ON table` form; the parser branches on whether an `ON` follows the first parsed object name.

**One clustered index per table**: `CREATE CLUSTERED INDEX` on a table that already carries a clustered index — a clustered PRIMARY KEY / UNIQUE constraint (a default PK is clustered) or a prior clustered index — raises **Msg 1902** (`Cannot create more than one clustered index on table 't'. Drop the existing clustered index '…' before creating another.`), naming the existing clustered index.

**Column types are judged first**: ahead of the index name (Msg 1913) and the clustered-index check, a LOB key (`varchar(max)`, `nvarchar(max)`, `varbinary(max)`, `text`, `ntext`, `image`) is **Msg 1919** naming the table as written, an `xml` key **Msg 1977**, a spatial key **Msg 1978** state 1, and a `text` / `ntext` / `image` included column **Msg 1999**, while a MAX or `xml` included column is fine (probed 2026-09-30 against SQL Server 2025).
Inline, an `xml` or spatial key is Msg 1919 too, and every one of them is followed by Msg 1750, as a LOB key constraint's Msg 1919 is.
An index whose key can exceed its 1,700- or 900-byte limit (a `sql_variant` key, say) is built with real's class-0 Msg 1945 warning ([`constraints.md`](constraints.md)).

**No INCLUDE on a clustered index**: a clustered index's leaf *is* the table row, so real refuses the list with **Msg 10601** class 16 state 1, `Cannot specify included columns for a clustered index.` — naming neither the index nor the table, because it is a statement-shape check.
It fires ahead of every name-resolution error (a missing table and a missing INCLUDE column alike) and ahead of Msg 1916, all probe-confirmed, so it sits beside the `IGNORE_DUP_KEY` shape check in `TryParseCreateIndex` and covers the indexed-view path with it.

**The filter's grammar is a restricted one**: an `AND` of `column <op> constant`, `column IN (constants)` and `column IS [NOT] NULL`, the column on the left and each constant a literal, a negated one or a CAST of one.
Its types meet as a query's do (Msg 206), a constant of higher precedence than its column is Msg 10611 — any but a binary one, for a binary column — and one the column's type can't read Msg 10612 (probed 2026-12-30 against SQL Server 2025).
In an inline index real answers a constant of higher precedence by ending the session (Msg 1750, class 21), where this raises Msg 10611 all the same.
Real refuses the other connectives where its parser meets them — **Msg 156** at `OR`, `LIKE`, `BETWEEN`, `EXISTS` or a leading `NOT`, **Msg 102** near `'NOT'` for `NOT IN` — and any other comparison (`a = b`, `1 = a`, `a + 1 = 2`, `a = ABS(1)`, `a = @@SPID`) is **Msg 10735** (probed 2026-09-24).
A bare column, parenthesized or not, is the plain syntax error at the token after it — Msg 102, or Msg 156 for a keyword — where a condition elsewhere would be Msg 4145 (`ParserContext.InFilterPredicate`; probed 2026-10-06), for a filtered statistic as for an index.
A CAST constant is stored as real stores it, `CONVERT([int],(1))`.

The simulator has no B-tree storage, so an index never constrains inserts (UNIQUE aside) and isn't a stored ordered structure.
UNIQUE indexes participate in INSERT / UPDATE / MERGE enforcement alongside `KeyConstraint`.
The `WITH (...)` clause (`Simulation.ParseOptionalIndexWithClause`) is scanned for `IGNORE_DUP_KEY` — the one option with a semantic, see [`constraints.md`](constraints.md#ignore_dup_key) — and for `FILLFACTOR` / `PAD_INDEX` / `ALLOW_ROW_LOCKS` / `ALLOW_PAGE_LOCKS` / `OPTIMIZE_FOR_SEQUENTIAL_KEY`, which `sys.indexes` and `INDEXPROPERTY` report (a columnstore index as allowing neither lock kind) and an `ALTER INDEX … REBUILD WITH` or, for the locking trio, `ALTER INDEX … SET` may change; the legacy unparenthesized `WITH FILLFACTOR = n` is accepted, and a fill factor outside 1 to 100 is **Msg 129** (probed 2026-09-26 against SQL Server 2025).
A `REBUILD` with `RESUMABLE = ON` and no `ONLINE = ON` is **Msg 11438** as `CREATE INDEX`'s is, a bare `WAIT_AT_LOW_PRIORITY` in the list is Msg 102 (it is legal only nested in `ONLINE`'s own list), and an integer given to an `ON` / `OFF` `SET` option — `ALLOW_ROW_LOCKS`, `ALLOW_PAGE_LOCKS`, `OPTIMIZE_FOR_SEQUENTIAL_KEY`, `STATISTICS_NORECOMPUTE` — is **Msg 153** naming it as written where `IGNORE_DUP_KEY`'s is Msg 102 (probed 2026-09-30).
`DROP_EXISTING = ON` replaces the index of that name in place, keeping its `index_id` (the replacement reuses the old object id, which is what index ids are allocated by); a missing one is **Msg 7999**, clustered-to-nonclustered **Msg 1925**, and a PRIMARY KEY / UNIQUE constraint's index may be recreated only as the index the constraint enforces — **Msg 1907** otherwise — so only its options, its place and whether it is clustered change (probed 2026-09-26 and 2027-01-01), a disabled one coming back into service.
The rest (`ONLINE` / `SORT_IN_TEMPDB` / …) are parsed parens-balanced and discarded, once the statement has checked the names against the options it takes — an unknown one is **Msg 155** naming the statement, `REBUILD` and `ALTER TABLE` refuse a few known ones the same way, `COMPRESSION_DELAY` is **Msg 122** and `MAX_DURATION` without `RESUMABLE = ON` **Msg 11431** (probed 2026-09-26).
Not modeled yet: an `ONLINE = ON` operation in a transaction that already holds more than `IS` on the table — it made or wrote it, or read it `TABLOCKX` — is followed by the class-0 Msg 1970 on real, once per operation (probed 2027-01-01 against SQL Server 2025).
The trailing `ON <filegroup>` placement clause (`ON [PRIMARY]`, or a string, `ON 'PRIMARY'`) must name a registered filegroup, which `sys.indexes.data_space_id` then reports; `ON scheme(column)` places the index on a partition scheme — see [`partitioning.md`](partitioning.md#placement).
The same two trailers are accepted on inline `CONSTRAINT … PRIMARY KEY | UNIQUE` clauses inside CREATE TABLE and on `ALTER TABLE … ADD CONSTRAINT … PRIMARY KEY | UNIQUE (cols)`, plus `) ON [PRIMARY] [TEXTIMAGE_ON [PRIMARY]]` at the end of CREATE TABLE — the full SSMS-scripting verbosity surface.

### Inline indexes in CREATE TABLE

Both inline-index forms are accepted inside CREATE TABLE (probe-confirmed against SQL Server 2025):

```sql
CREATE TABLE t (id int, INDEX ix (id));                             -- table-level
CREATE TABLE t (id int, name varchar(10) INDEX ix NONCLUSTERED);    -- column-level, over its column
CREATE TABLE t (id int, name varchar(10) INDEX ix (name, id));      -- column-level, over the columns it lists
CREATE TABLE t (id int PRIMARY KEY NONCLUSTERED, a int INDEX ixa);  -- alongside another column's PK
```

Both take the standalone grammar after the name — `UNIQUE`, `CLUSTERED` / `NONCLUSTERED`, a `WHERE` filter, `WITH (…)` and `ON <filegroup>` — and an `INCLUDE` list after a key list; the column-level form without a key list refuses `INCLUDE` as Msg 102 (probed 2026-09-25).
A column takes one `INDEX` (Msg 8148), none beside its own `PRIMARY KEY` or `UNIQUE` (Msg 10793) and no columnstore one (Msg 35306; all probed 2026-12-28).
The parser collects each into a `PendingInlineIndex` through `ParseInlineIndexBody`, which shares the standalone statement's tail (`ParseIndexTail`) and its shape checks: Msg 10601 (class 15 state 2 inline), Msg 1916 and a filtered `IGNORE_DUP_KEY`'s Msg 10618, the last two followed by Msg 1750 state 0.
After the `HeapTable` is built, `AddInlineIndexes` (`Simulation.CreateIndex.cs`) resolves the columns and appends the same `Index` a standalone CREATE INDEX would (catalog metadata + seek acceleration, uniqueness and the filter enforced).
An index naming one column twice is **Msg 1909** — state 1 within the key list, state 2 when the `INCLUDE` list repeats a key or itself, naming the repeat as written — standalone or inline (inline adds Msg 1750).
What the declaration alone decides about its keys and inline indexes is refused as the batch compiles, so nothing of the batch runs and a branch not taken refuses too: a missing or repeated column, a type no key takes, two clustered ones, two alike in name (`RejectUnusableKeysAndIndexes`, `Simulation.DeclaredKeys.cs`, probed 2026-12-30 against SQL Server 2025 for tables, `#temp` tables, table variables, table types and a function's return table).
The rest — an included column that is missing or of a legacy LOB type, a computed key that isn't deterministic, a sparse column in a `PRIMARY KEY` — runs inside the CREATE TABLE atomic block, so a bad inline index rolls the table back.
An inline filter naming a computed column is Msg 10609 here, where real accepts the `CREATE TABLE` and then fails every statement that names the table with Msg 207 and 4184 (probed 2026-12-30).

A key's or inline index's `WITH (…)` list takes the option names of the statement declaring it (`ParserContext.ColumnIndexOptions`), each refusal raised as the batch compiles, even where a missing table defers the rest of an `ALTER TABLE` (probed 2026-10-07 against SQL Server 2025):
`CREATE TABLE` — a table variable's and a function's return table included — refuses an unknown name and `SORT_IN_TEMPDB` / `ONLINE` / `MAXDOP` / `DROP_EXISTING` with **Msg 155** naming itself; `CREATE TYPE` takes `IGNORE_DUP_KEY` alone, naming `fillfactor`, `data_compression` and `xml_compression` in lower case whatever was written; `ALTER TABLE … ADD` refuses an unknown name and `DROP_EXISTING`.
An unknown name given a number adds Msg 153, `STATISTICS_ONLY` is Msg 102 then Msg 155, `COMPRESSION_DELAY` Msg 122 (then Msg 155 from `CREATE TYPE`), `BUCKET_COUNT` without `HASH` **Msg 10790** state 1 naming it as written, and `RESUMABLE = ON` Msg 11438.
An `ALTER TABLE … ADD` building a constraint `ONLINE = ON` beside anything else — the column it is declared on included — is **Msg 1758**.
An inline `CLUSTERED` index takes the clustering a PRIMARY KEY would by default, leaving the key nonclustered, and a key written `CLUSTERED` beside it is **Msg 8112** (`YieldClusteringToInlineIndex`, probed 2026-10-06).
Table variables and table types take inline indexes too (a table type builds them per instance), and a multi-statement function's return table catalogues them under the function ([`programmable.md`](programmable.md#multi-statement-table-valued-functions)).

## Hypothetical indexes

`CREATE INDEX … WITH STATISTICS_ONLY = n` — any value, in the parenthesized list or the legacy unparenthesized one beside `FILLFACTOR` — makes the index hypothetical, the kind the Database Engine Tuning Advisor creates (probed 2026-10-02 against SQL Server 2025).
It is listed and never built: `sys.indexes` reports it with `is_hypothetical` 1 and `data_space_id` 0 (a clustered one as `CLUSTERED` at an ordinary index id, the heap row staying), `sys.index_columns` lists its keys, `sys.stats` its statistic, `INDEXPROPERTY(…, 'IsHypothetical')` answers 1 and `sp_helpindex` describes it `…, hypothetical` with no location, while `sys.partitions` and the other storage views leave it out.
Nothing reads, seeks or enforces it — a `UNIQUE` one admits duplicates, and an `INDEX` hint naming it is Msg 308 — so it sits in `HeapTable.HypotheticalIndexes`, apart from `HeapTable.Indexes`.
It takes its name and an index id (Msg 1913 for an index of the same name either way), `ALTER INDEX` accepts every form on it and changes nothing, and `DROP INDEX` removes it.
EF Core's scaffolder skips it through `is_hypothetical = 0`.

## Disabled indexes

`DISABLE` takes an index out of service and `REBUILD` puts it back; both live in `Simulation.AlterIndex.cs` alongside the `SET` form, and the state is `Index.IsDisabled` / `KeyConstraint.IsDisabled` (real allows disabling a constraint's backing index even though it refuses to change that constraint's `IGNORE_DUP_KEY` — Msg 1979).
Probed against SQL Server 2025 throughout.

While an index is disabled:

- **Its uniqueness isn't enforced at all** — duplicates insert freely, and for an `IGNORE_DUP_KEY` index they're *stored* rather than skipped, so no Msg 3604 either.
  The three enforcement loops skip disabled entries.
- **A nonclustered one leaves the table fully usable**, reads and writes alike.
- **A clustered one locks the whole table**: every query and every DML raises **Msg 8655** naming the index, because on real the clustered index *is* the table's storage.
  `RejectDisabledClusteredIndex` is the gate, called from the base-table query row source (`Selection`) and the four DML targets (`ProcessHeapInsert`, UPDATE, DELETE, MERGE).
  DDL is deliberately **not** gated — `ALTER INDEX … REBUILD` and `DROP INDEX` keep working on a locked table, which is how real recovers it, so the gate sits at those entry points rather than at table resolution.
  Since a `PRIMARY KEY` defaults clustered, `ALTER INDEX ALL … DISABLE` is the usual way a table ends up locked, and `ALL … REBUILD` is the way back — but not while the table has a spatial or JSON index, where it is Msg 8655 and rebuilds nothing.
  Disabling a clustered index disables, with a Msg 3750 apiece, the nonclustered indexes and keys, then each primary XML index after its secondaries (named on its node table), the spatial and the JSON indexes, each not already disabled; while it is disabled a `REBUILD`, `REORGANIZE` or `SET` of any of them is Msg 1987 (`nonclustered index`, `primary xml index`, `EXTENDED INDEX`, `JSON index`) ahead of its own refusals (probed 2026-10-20 against SQL Server 2025).
- **`SET (…)` against it raises Msg 1973**.
- **A nonclustered one holds no storage**: it keeps its `sys.indexes` and `sys.stats` rows but has no `sys.partitions`, `sys.allocation_units` or `sys.dm_db_partition_stats` row (probed 2026-10-02).
- **A FOREIGN KEY resting on it is disabled with it** — see [`foreign-keys.md`](foreign-keys.md#validation-at-create).
- It can still be dropped.

`REBUILD` re-validates the rows that accumulated while the index was out, exactly as a fresh `CREATE UNIQUE INDEX` would: **Msg 1505** if any duplicate got in, naming the index (or constraint) whose key collided.
Once rebuilt, enforcement returns with the wording of whatever declared it — Msg 2601 for an index, **Msg 2627** for a constraint.
No compressed index or table holds a sparse column or a column set: building or rebuilding one is Msg 10622, and creating the table compressed or adding such a column to it Msg 11418 (probed 2026-12-30 against SQL Server 2025).
A `REBUILD` of an index that was never disabled changes no row, and the form accepts `PARTITION = ALL` plus its own `WITH (…)` block, whose options take effect (`FILLFACTOR`, `DATA_COMPRESSION` …).
`sys.indexes.is_disabled` projects the flag.

**A divergence worth naming**: the seek acceleration below does *not* consult `IsDisabled`.
Real's optimizer ignores a disabled index, but here the seek is a pure accelerator keyed on heap + column ordinals with a residual filter, never an index object, so skipping it couldn't change a result — only a plan, which the simulator doesn't expose.
The observable surface (enforcement, the lockout, the catalog) is what's modeled.

`DisabledIndexTests` is the regression suite.

## REORGANIZE, and the resumable trio

`ALTER INDEX … REORGANIZE` compacts a B-tree's pages in place.
A flat page list has nothing to compact, so what the statement does here is validate, lay the index's [storage figures](#storage-figures) out again in key order, and succeed — probe-confirmed that real leaves the rows identical either way.
The grammar is `REORGANIZE [PARTITION = { ALL | <n> }] [WITH ( option = ON | OFF [, …] )]`, and the validation is where the fidelity sits:

- The `WITH` block takes `LOB_COMPACTION` and `COMPRESS_ALL_ROW_GROUPS` — real accepts the columnstore-shaped second option on a rowstore index without complaint, so neither name is gated on the index kind.
  Anything else is **Msg 155** in REORGANIZE's own wording (`'X' is not a recognized ALTER INDEX REORGANIZE option.`, distinct from the `SET` block's plain text), a non-`ON`/`OFF` value is **Msg 153**, and an empty list is Msg 102 on the closing paren.
- The table in Msg 1973 is named **as written** (`t`, `dbo.t`, `tempdb.dbo.t`), not schema-qualified (probed 2026-09-30).
- A **disabled** index refuses REORGANIZE with **Msg 1973**, but `ALTER INDEX ALL` steps past a disabled index rather than aborting on it — the opposite of the `SET (IGNORE_DUP_KEY …)` fan-out, and probe-confirmed both ways.
- `PARTITION = ALL` is accepted; a partition *number* is refused on an unpartitioned index, and real splits the refusal by what it can name (a partitioned one takes a number it has — see [`partitioning.md`](partitioning.md#rebuilding-one-partition)).
  A named index reports **Msg 7729** State 1 (`… as the index 'ix' is not partitioned.`), while `ALL` reports **Msg 7735** naming the first index the statement would have touched — index_id order, so a key constraint's clustered index first — or the table when it carries no index at all.
- A table carrying no index at all takes `ALL … REORGANIZE` as a no-op success.

`RESUME` / `PAUSE` / `ABORT` address a *paused resumable* index build.
The simulator never starts one — every index is built in place — so the whole model is real's own refusal, raised after the table and the index have resolved and caring nothing about the disabled flag:

- A named index: **Msg 10638**, `ALTER INDEX 'RESUME' failed. There is no pending resumable index operation for the index 'ix' on 't'.` — the table named unqualified, at State **1** for `RESUME` and State **2** for `PAUSE` and `ABORT`.
- `ALL`: **Msg 10680** at Level 11 (not 16), `ALTER INDEX ALL 'RESUME' failed. There is no pending resumable index operation on 't'.`, at State 1 for all three forms and raised without looking at an individual index — a bare heap reports it too.
- `RESUME` alone takes a `WITH (…)` block (`MAX_DURATION = <n> [MINUTES]` / `MAXDOP` / `WAIT_AT_LOW_PRIORITY (…)`), validated by name and discarded; an unrecognized name there is the *plain* Msg 155.
  `PAUSE` and `ABORT` take no block, which real reports as Msg 319, and none of the three takes a `PARTITION` clause.

`AlterIndexMaintenanceTests` is the regression suite.

## Equality-seek acceleration

The acceleration structure is `HeapSeekCache` (`Parser/HeapSeekCache.cs`) — a per-`Heap` index attached through a `ConditionalWeakTable<Heap, HeapSeekCache>` and reached via `HeapSeekCache.For(heap)`.
It's a storage-level accelerator, not a query-planner detail: **the consumers share it** — the query planner (`Selection`'s equality / range / ORDER BY / keyset seeks over `SELECT`), mutation targets (`UPDATE` / `DELETE`'s `WHERE` scan via `Selection.SeekMutationTarget`, and the inverted `MERGE` per-source target seek via `Selection.TryPrepareMergeTargetSeek` — see [UPDATE / DELETE target seeking](#update--delete-target-seeking) and [MERGE target seeking](#merge-target-seeking-loop-inversion)), and constraint enforcement (`Simulation`'s foreign-key parent-existence and cascade lookups, see [`foreign-keys.md`](foreign-keys.md); and PK / UNIQUE / unique-index duplicate detection on INSERT, UPDATE and MERGE, see [`constraints.md`](constraints.md#key-uniqueness-enforcement-seeks-rather-than-scans)).
The first two lean on a residual filter — the query planner keeps the matched conjuncts in WHERE, the mutation loop re-runs the full predicate per row — to discard the cache's stale-entry false-positives; the two enforcement paths have no residual filter, so they re-verify each candidate against live bytes (`HeapSeekCache.AnyRowMatches` / `MatchingRows`).
`SqlValueKey` (an entry's key) is likewise a shared top-level type, not nested in `Selection`.

Although there's no B-tree, an index (or PK / UNIQUE key) **does** accelerate reads via an equality seek on its **leading key-column prefix**.
`Selection.Execution.IndexSeek.cs` collects every top-level WHERE conjunct of the shape `indexedColumn = <stable value>` — where the value side is a literal, a variable, an outer/correlated column reference, an arithmetic node (`TwoSidedExpression`) whose operands are all themselves stable (which is how a negative literal arrives: the parser builds `-1` as `0 - 1`, so `col = -1` and `col = @v + 1` stay sargable — a deterministic operator over row-invariant operands is row-invariant), a `CAST` / `CONVERT` / parenthesization peeling down to one of those (via `Expression.PureConversionOperand`), any node that reads no row (`Expression.IsRowIndependent` — the statement's frozen clock, so `d > DATEADD(day, -7, GETDATE())` seeks as real's runtime constant does), or any other call or `CASE` whose operands are all stable and that draws nothing anew (`ComputesFromStableValues`: `code = UPPER(@c)`, `id = COALESCE(@p, 0)`, `id = dbo.f(@p)`, but not `NEWID()` or a CLR function) — then rewrites a single-base-table scan into a hash-index lookup keyed on the longest leading prefix of some index/key whose columns are all covered by those conjuncts.
So `WHERE a = x AND b = y` against an index on `(a, b, …)` keys on the two-column tuple, not just `a`; conjunct order is irrelevant (columns map to the prefix by ordinal).
A unique key or unfiltered unique index equated whole wins, since it holds one row a probe at most: `WHERE id = @id AND tenant = @t AND deleted = 0` seeks the key on `id` beside an index on `(tenant, deleted)` (measured 2026-12-27 over 20,000 rows of one tenant: 2.4 ms by the index, about 15 µs by the key).
Where none is, the longest usable prefix across all keys/indexes wins, which is what keeps a **non-selective leading column** (a bit flag, a low-cardinality FK) from dragging its whole bucket through the residual filter — the full matched prefix is keyed precisely.
Where that prefix's bucket is wide — over `WeighedBucketRows` rows and one in `WeighedBucketFraction` of the table — every other index the WHERE leads on, by equalities or a range, is counted beside it, and one leaving half as many rows or fewer is sought instead (`NarrowestSeek`), which is what real's statistics lead it to: `WHERE orderid = @o AND tenant = 1 AND deleted = 0` goes by the index on `(orderid)`, not the one on `(tenant, deleted)` (measured 2026-12-27 over 20,000 rows, two tenants: 1.2 ms to 0.02 ms; `created BETWEEN @a AND @b` in the order's place 1.8 ms to 0.01 ms).
The counts step up together, so finding the narrowest costs about what its own rows do, and only the rows decide, so a query repeated over the same ones reads them the same way.
A `SERIALIZABLE` read's fence takes the same choice (`ComputeKeyFence`), and an `INDEX` hint leaves it unasked.
Peeling pure conversions matches real SQL Server keeping `col = CAST(<const> AS …)` sargable (probe-confirmed: integer / decimal widenings of a constant or variable still Index Seek; the cross-type case that does *not* seek there is a `varchar` column under a `SQL_` collation vs an `nvarchar` value, whose order isn't the column's, where the simulator seeks an entry kept in that order).
Every matched conjunct stays in WHERE as a residual filter, so the seek can only narrow the row source, never change results; the per-component key promotion / collation rules mirror the equi-join hash path exactly (`SqlType.Promote` + `CoerceTo` + collation-coercibility `Resolve` guard, applied column-by-column into a multi-value `SqlValueKey`).

A value computed from uncorrelated scalar subqueries is one too, for an equality or a bound on a column that leads a key or index: `id = (SELECT MAX(id) FROM t)`, `id > (SELECT MAX(id) FROM t) - 10` (`IsSubqueryValue`), as on real, whose plan has the value before it seeks (probed 2026-12-29 against SQL Server 2025).
The subquery runs once for the statement, before the seek, over a table of more than 64 rows; one that reads the row, draws anew or raises leaves its conjunct to the residual WHERE.

A WHERE conjunct of the shape `col IN (v1, v2, …)` — or its equivalent OR-of-equalities `col = v1 OR col = v2 OR …`, which EF Core emits for `Contains(...)` against a small list — decomposes through the same path via `BooleanExpression.TryGetEqualityFamily`.
Every candidate must be a stable value and they must all anchor on the same column; a single column's binding then becomes a **multi-value** equality.
A mixed-column OR (`a = 1 OR b = 2`) is not a family one column can hold and takes the [union of seeks](#union-of-seeks-a-cross-column-or) instead.
Surviving probes are unioned into one promoted type (pairwise `SqlType.Promote` across candidates), NULL candidates are dropped (never equal under `=`), and the seek expands across the **cartesian product** of per-column probe arrays — so `a IN (1, 2) AND b = 3` fires two composite-prefix probes against the (a, b) cache and `a IN (1, 2) AND b IN (3, 4)` fires four.
One promoted type can stand for the list only because its values compare with the column alike: each value compares under its own promotion, so a `varbinary` column's `k IN (0x01, 2)` pads for `0x01` and converts the column to `int` for `2` (probed 2026-10-25 against SQL Server 2025), and a list whose values compare as two kinds of type leaves its column to the scan, as does one with a type that doesn't tell the column's values apart beside another ([below](#range-seeks)).
Each tuple is one search of the same per-Heap cache; a row can only sit in one bucket per probe column, so the unioned candidate stream contains no duplicates.
`NOT IN` is an AND-of-inequalities (not a positive equality family) and declines.

A prefix is bounded at the first key column that either has no equality conjunct or whose value side can't anchor a seek (a cross-collation string compare, a promotion or evaluation that throws), and the residual WHERE handles the rest.
**A key column equated to NULL alone is an empty seek**, since no row satisfies the conjunct: `WHERE id = @null`, `a = 1 AND b = @null`, and each NULL among a join's, an `APPLY`'s or a correlated subquery's outer rows.
Taken for a value no seek could find, it once read the whole table, once for each such row: 30 outer rows with ten NULLs against 100,000 went from 80–115 ms to under 0.4 (measured 2026-12-27).
`ANSI_NULLS OFF` and `IS NOT DISTINCT FROM`, under which a NULL has matches, offer no equality to seek by.
A range bound on the key column just past the prefix extends the seek one column further — see [Equality-prefix + range continuation](#equality-prefix--range-continuation).
The per-`Heap` cache is keyed by the leading ordinal and remembers the prefix (ordinals + promoted types) it was built for, serving any request that prefix **covers** (leading-prefix match; a shorter probe stands for every key it begins) and rebuilding from a scan only when a request reaches wider or diverges.

This is the path that collapses a **correlated `EXISTS` / `IN` / scalar subquery** (and an unindexed-inner `APPLY`) from O(outer × inner) toward linear: the inner re-executes per outer row, but a per-table cache (keyed on the `Heap`, built lazily on first seek) persists across those calls.
An equality no index leads on reads a statement's partition of the table's scan instead (see [`subqueries.md`](subqueries.md#an-unindexed-correlation-reads-its-table-once)).
Measured: a correlated `EXISTS` over a 4000 × 16000-row pair dropped from ~1480 ms to ~5 ms, on par with live SQL Server.
An inner reading through a **join** narrows the same way — the enclosing-scope value is stable for the inner plan's whole execution whether that plan has one source or several, which is a classification the multi-source pushdown makes rather than a second mechanism (see [`joins.md`](joins.md#where-pushdown-into-every-base-table-source)).
A scan sitting under a **view or derived table** is reached the other way round: the enclosing WHERE's conjunct is pushed into the body first, and the seek here then sees it as the body's own (see [`joins.md`](joins.md#where-pushdown-into-a-view--derived-table-body)).
A scan under a **grouped** body is reached the same way by the join above it, whose partner keys arrive as an `IN` the seek probes once per key (see [`joins.md`](joins.md#join-key-reduction-of-a-grouped-or-filtered-body)).

The cache is **incrementally maintained**, not rebuilt on every write.
The first seek against a heap builds its entry from a full scan and activates the heap's bounded *mutation journal* (`Heap.ActivateSeekJournal`); thereafter a write appends a visible-row event (insert / delete / update, carrying the before/after row image) rather than invalidating the cache, and the next seek applies that delta (`Heap.SnapshotSeekJournalSince` → `CacheEntry.Apply`, traced as `CacheReplay`) instead of re-scanning.
This kills the per-mutation warm-up: a *mutate-then-seek* loop over a 20 000-row table dropped from ~5.6 ms/iter to ~0.8 ms/iter (the gap widens with table size — a rebuild is O(rows), a replay is O(delta)).
A never-seeked (write-only) table never activates the journal, so it pays nothing, and the write path's row locking / lock-escalation accounting stay untouched — journaling is a side-append under its own lock, not a change to the mutation itself.

**An entry is a B+tree of keys and row addresses** (`KeyIndex`), in the order of the key and, among equal keys, of the address, which one search reads an equality, a range, a leading run of the key or the next rows of an ordered scan from.
Writes change its nodes in place, so a read copies the addresses out while it holds the cache's gate rather than handing back a view of them.
A node keeps beside each key a number that orders it by its first column (`SqlValue.OrderHead`: an integer or date itself, the weights of a text's first four characters), so most of a search compares numbers.
It replaced a hash of the keys, a sorted set of them, a second hash for each shorter probe and two listings of the whole order, each built as some read first needed it.
Those held 336 bytes a row for an integer key and 376 for a short text one, and the tree holds 115 with its keys added in order and 166 out of it (600,000 rows, measured 2026-12-26, Release); an index most rows are deleted from here and there keeps their room until it is built again.
Against them a statement updating 5,000 rows' index column takes half the time and one inserting as many and deleting them a third less, single-row writes and seeks by a number take the same, and a seek by a text whose keys all begin alike half a microsecond more; eight sessions seeking at once get as much done.
Reading an entry without the gate, and asking afterwards whether it had changed, got those eight 2 to 5% more done, which wasn't worth reads that have to survive half-changed nodes.

A full rebuild (traced `CacheBuild`) still happens when the requested prefix differs from the cached one, the journal overflowed its cap so the delta can't be replayed (a large bulk mutation trimmed events the cache needed — `Heap.SeekJournalCapacity`, a sixty-fourth of the rows and never fewer than 512), or the journal was invalidated.
The cap scales with the table because a replay costs per event about what a rebuild costs per row, so any delta well short of the table replays cheaper; the fixed 512 made a 1,000-row DELETE rolled back over 200k rows rebuild (39–40 ms), where it replays in 2.5–3.5 ms (2026-10-07, real 34 ms).
A sixteenth looked slower in one sweep on a rolled-back 20k-row joined UPDATE (60 → 90–107 ms), which interleaved re-runs couldn't separate from the host's noise; a sixty-fourth keeps the same win with a quarter of the retained images, and measured even with the fixed cap on that shape.

**A rollback journals its reversal.**
Undo rewinds pages directly, so `UndoLog.RollbackTo` undoes each row write's entries — one to three, since a forwarded row's write records them at physical addresses, none the visible one (`UndoLog.MarkRowWrite`) — under one latch hold, reads the visible row's image either side, and journals the difference as an insert, delete or update (`Heap.JournalUndoneRowWrite`).
The next seek replays it like any write, so statement-level rollback, `ROLLBACK TRANSACTION` and a savepoint rollback all leave the cache current.
It once invalidated the journal instead, and the next seek rebuilt the whole entry: `BEGIN TRAN; DELETE ord WHERE cust_id = @c; ROLLBACK` over a 200k-row `ord` measured 35 ms against 0.13 ms now and real's 0.6 ms (2026-10-07), which is the shape every test suite that rolls each test back hits.
A rollback undoing more row writes on one heap than its journal keeps invalidates under each group's hold as before, since the replay would find the journal trimmed anyway.
A restored row reads as an insert below the entry's last address, so a clustered entry's heap-order flag (`HeapOrdered`) goes false and the next unordered scan walks the key order once, which restores it.
The replay files it by its address among the rows of its key, which keeps its seek order (see [Seek row order](#seek-row-order)).
`TRUNCATE` and its rollback swap the page list wholesale and still invalidate (`Heap.InvalidateSeekJournal`).
ALTER TABLE replaces the heap instance, so the new heap starts journal-free.
An entry serves every request whose columns lead its own and compare in the same types, widening to the longest prefix any request named (a uniqueness check of `(r, d)` widens `r`'s entry).
A column compared in several types (a `varchar` one by `nvarchar` parameters, whose collation orders it otherwise, and by its own uniqueness check), or leading two indexes both sought past it, has an entry for each, the four read last (`HeapSeekCache.EntriesPerColumn`).
Kept to one for the column, every statement that differed from the one before it built the entry again: 6 to 20 ms over 50,000 rows, where the seek takes microseconds (measured 2026-12-26, Release).
A row whose key is NULL past its lead still files in it, under a NULL component sorting first: a full-arity probe never contains NULL and so never matches it, while a shorter probe (`WHERE r = 1`) must reach it — filing only all-non-NULL keys lost exactly those rows from the narrower seek.
Correctness rests on the heap staying the single source of truth: every matched equality conjunct remains a residual WHERE filter, so a stale entry is only ever a harmless false-positive (the residual drops it; the materializer also de-dups and skips tombstoned slots), while the add side — insert / update-new-key — recomputes from live row bytes and so never drops a live candidate (the one thing that would change results).
The seek isn't a free pass around concurrency control: under a lock-based plan it routes each seeked candidate row through the same `BatchContext.TouchRowForRead` lock / conflict pipeline the full scan uses, so it acquires locks on only the rows it touches (matching a real index seek's footprint).
A tx-scoped row-lock plan (`REPEATABLE READ` / `UPDLOCK` / `XLOCK`) seeks too, and lets go of the lock on a candidate its query's own `WHERE` rejects, so the transaction keeps only the rows it returns, as real's does — see [`locking.md`](locking.md#key-range-locks).
It **declines** — falling back to the full scan — for:

- non-base-table sources (derived tables, `FOR SYSTEM_TIME`), a WHERE with no equality conjunct on any index's leading column (a range-only predicate is handled separately — see [Range seeks](#range-seeks)), and value sides of a collation that doesn't resolve.

### The equality seek's span gate

An equality on a **low-cardinality** column — a flag whose bucket holds most of the table — gives way to the scan once its bucket holds more than three quarters of the rows (`EqualitySpanGateNumerator` / `Denominator`, traced `EqualitySpanTooWide(table)` beside `Scan(table)`), on the range gate's 1024-row floor.
The crossover sits far later than the [range gate's quarter](#the-span-gate) because one key's addresses come back ascending, so the per-address reads walk the heap in order: measured 2026-10-11 over 200k rows (medians of interleaved runs, steady state), a bucket of 50–70% of the table read as fast seeked as scanned, and one of 80% / 90% / 100% read 6–13% / 13–17% / 16–24% faster scanned, over a clustered table and a heap alike, aggregated or drained to the client.

The gate is pure cost policy, and it applies only where the scan is indistinguishable from the seek but for speed:

- **A lone source** — a joined source keeps its seek, since rows outside the bucket would reach the join's `ON`, which runs before any WHERE.
- **The rows come back in the seek's order** — one probe, on the clustered key's prefix or on a whole index key, whose equal keys read by the row locator, which is the order the scan reads ([Clustered scan order](#clustered-scan-order)).
  An `IN` list, or a prefix of a wider nonclustered index, which reads by the rest of its key, keeps its seek.
- **No error moves** — the scan hands every row to the residual WHERE, so the WHERE must open with the keyed equalities and nothing else, each on a non-nullable column read without a conversion that could fail (`KeyedEqualityColumn`), and it then rejects a row outside the bucket before it asks anything that could raise.
  A table under a row-level security filter keeps its seek, since the filter would run over those rows too.
- **No lock moves** — a table another session is writing keeps its seek where real's plan seeks too, on the clustered key's prefix or by a covering index.
  A read taking locks of its own (`REPEATABLE READ`, `SERIALIZABLE`, `UPDLOCK` / `XLOCK`, `PAGLOCK`, a joined write's target) keeps its seek, as does a snapshot read, and the UPDATE / DELETE target paths never take the gate.
  A READ COMMITTED read, which holds no row lock, waits on another session's row the equality rejects once it gives way, as real's scan of the same shape does (probed 2026-10-11 against SQL Server 2025: `SUM(v) … WHERE f = 1` over 2,000 rows, nine in ten at `f = 1`, waited on an uncommitted update of an `f = 2` row; under `REPEATABLE READ` it kept 1,800 key locks, the rows it returned).

`LowCardinalityEqualityTests` pins the rows, their order, the errors and the locks against real's answers; `Tests.Internal/ScanPrefilterTests` guards the trace.

### Snapshot / RCSI seeks (version-aware materialization)

A SNAPSHOT / RCSI reader sees the version visible at its snapshot, which can carry a *different key* than the live heap row — so a live-key-only bucket lookup could miss a row whose key was changed out from under the snapshot.
Rather than declining table-wide whenever the version store is non-empty (which under a busy RCSI workload meant nearly every point lookup full-scanned — a measured ~90–235× regression from a single live version chain), the seek runs and materializes through the version store (`MaterializeSnapshotCandidates`):

- **Bucket candidates** (live rows whose *current* key matched the probe) each resolve to their snapshot-visible version via `VersionStore.ReadSnapshotSlot`, dropping out when not visible.
- **A version-chain sweep** over `Heap.RowVersions` adds the slots whose rows have changed in a column the seek went by, or been deleted — the only rows whose snapshot-visible key can differ from their live key, plus tombstoned slots a pre-delete snapshot still sees (`ResolveTombstonedSlotForSnapshot`).
  Deduplicated by slot against the bucket candidates.

The matched equality conjuncts stay in the residual WHERE, so any candidate whose *resolved* version doesn't actually match the probe (e.g. a live-bucket row whose snapshot-visible version carries the old key) is filtered there — no false positives, and the sweep eliminates false negatives.
Each capture notes the columns its write changes, on the row's chain (`RowVersionChain.ChangedColumns`) and on the heap (`Heap.VersionsChangedColumns`), and a seek by none of the heap's leaves the chains unwalked.
An insert changes none, so an open transaction's own inserts, or a bulk load beside the reader, cost a lookup nothing; walked whole, 4,000 rows inserted in a transaction made each of its lookups by key 1.4 ms, against 21 µs (Release, measured 2026-12-28).
A sweep that finds the heap's last chain gone also replaces the dictionary (`Heap.LetVersionsGo`), whose emptied buckets every lookup walked: 0.4 ms each after 200,000 rows were loaded in one statement.
`ResolveSnapshotXidForRead` is called unconditionally regardless of whether the read seeks or scans, for its snapshot-pinning side effects.

### Range seeks

A WHERE with no usable equality seek but a **range bound on the leading key column** of some index or key narrows to a range seek instead of a full scan (`TrySeekByRange`, traced `RangeSeek(table)`).
Recognized shapes (`BooleanExpression.TryGetRangeOperands` / `TryGetBetweenOperands`): `col > v` / `>=` / `<` / `<=` in either operand order (the operator flips when the column is on the right — `v < col` ≡ `col > v`), and `col BETWEEN lo AND hi` (two-sided inclusive).
Two one-sided bounds on the same column combine (`col > 1 AND col < 9`); first-writer-wins per side, so a redundant looser bound stays a residual filter.
The bound value(s) must be stable (the same literal / variable / parameter / correlated-ref / pure-conversion shapes the equality path accepts), so correlated range subqueries re-evaluate the bound per outer row off the shared cache.

The seek reads the interval off the leading column's entry of the per-`Heap` cache, found by a search for each bound, and inherits its maintenance by journal replay.
Measured: 2000 selective `BETWEEN` (11-row) point-ranges over a 100 000-row table dropped from ~12.0 ms/query (full scan) to ~0.07 ms/query (~180×).

Bounds promote against the column type the same way equality probes do (upward, so an out-of-domain bound like `int_col < 9999999999` is exact, not truncated); a NULL bound makes every comparison UNKNOWN, so the range matches nothing — a valid empty seek, not a scan.
A promotion / collation-conflict failure declines to the scan.
Two bounds, or the values of an `IN` list, may each read the column in a type of their own, where a seek reads it in one: a value is read in its own comparison's type first, and one type serves them all only where each of theirs tells every value of the column apart (`SqlType.KeepsKeyOrder`).
Otherwise the seek leaves out the upper bound, and a list is left to the scan: `k > 9007199254740992 AND k < 1e30` over a `bigint` read as a `float` alone lost 9007199254740993 from a `SELECT`, `UPDATE` or `DELETE`, and `k IN (1.4E-45, 0.1)` over a `real` lost 0.1 (`MixedTypeSeekTests`).
The date of a column bounds the column itself: `CAST(d AS date) = @day`, `CONVERT(date, d) >= @day` and `BETWEEN` seek the times those days take in (`RecordDayBound`), over a `datetime2`, `datetime` or `smalldatetime`, as real does (probed 2026-12-29 against SQL Server 2025).
A `datetimeoffset`'s dates don't follow the order of its times, and real scans for them too, as it does for `DATEDIFF(day, d, @day) = 0`, `YEAR(d)` and a conversion to text.
Not modeled yet: the seeks real makes for an `IN` list of dates, and through a cast to `datetime`, `datetime2` or `smalldatetime`.
A `datetime` bound on a `datetime2` or `datetimeoffset` column, or the reverse, compares at the `datetime`'s exact 1/300-second value, which the bound converted to the column's type would round, so `d < @datetime` would lose the `datetime2` row the value rounds onto, a row real returns (probed 2026-10-26 against SQL Server 2025); the seek instead takes the column value nearest the bound that the operator keeps — the first at or above it for `>=` and the strict `<`, the last at or below it for `<=` and the strict `>` — which reads exactly the rows the comparison keeps, and an equality no column value meets exactly seeks to nothing (`ExactDateTimeBound`, the ordered scan's bounds alike).
This leading-column form is the no-equality fallback; an equality-prefix continued by a range takes the extended equality seek instead (next section).
A range on a column that is neither a leading key column nor the continuation column stays residual.

#### The span gate

A range seek only pays for itself while the interval is **selective**.
It trades a sequential page walk for a per-address `ReadSlotBytes` in the order of the key, so past some share of the table those costs dominate: a `> 100` over WWI's 231 000-row `Sales.OrderLines` (99.9% of the rows) measured **~55 ms seeked against ~35 ms scanned**, and 16 MB more allocated.

So the walk carries a candidate cap: `rowCount / RangeSpanGateDivisor` (4 — a quarter of the table), applied only once the heap holds `RangeSpanGateMinRows` (1024) or more.
`HeapSeekCache.RangeScan` counts the interval's entries, a node at a time, and returns null once they pass it, before copying any, and `TryComputeRangeCandidates` reports `RangeSpanTooWide(table)` and declines to the scan.
Declining before the interval is listed is what keeps the fallback cheap (the same `> 100` measured ~28 ms gated, level with the scan).
The gate lives in the address-only core, so the UPDATE / DELETE path takes it too.

The floor exists because under it the candidate list is small however wide the interval, so the seek can't lose by enough to matter, and leaving the gate off keeps the access path predictable for small tables.
The cache entry is already built when the gate declines, which is deliberate: that build is shared with every other seek against the column and is what makes the *next* narrow range on it free.
The bound conjuncts are residual either way, so the rows are identical whichever path runs, but the locks aren't: a scan meets rows outside the range, and waits on one another session is writing.
Real's plan seeks a range of the clustered key, of a covering index or of an index a hint names however wide it is, and never waits on a row outside it, while its scan for a range no index covers does (probed 2026-12-26 against SQL Server 2025: `tools/concurrency/scenarios/wide-ranges.txt`).
So those ranges give way to the scan only where that can't show (`ScanShowsInLocks`): in a read that holds no lock on what it reads, of a table no session is writing, or under `NOLOCK` or a snapshot.
A write that begins once the scan has can still make it wait on a row outside the range.
`FORCESCAN` and `INDEX(0)` have a read that takes locks scan the table however narrow its range, and wait on whatever another session holds there, as real's plan does.

A seek of a key that runs down some column reads it down (`ClusteredScan.TurnDescending`), which shows in the rows a `TOP` or `SET ROWCOUNT` without an ORDER BY takes: `DELETE TOP (3) … WHERE id < 1269` over a clustered `(id DESC)` takes 1268, 1267 and 1266 (probed 2026-12-26 against SQL Server 2025).

### `LIKE` prefix seeks

With no equality, union or comparison range to seek on, a `LIKE` over a leading key column seeks the range its literal prefix confines its matches to (traced `LikeSeek(table)`), as real's plan seeks a parameterized `LIKE` between `LikeRangeStart` and `LikeRangeEnd`; EF Core's `StartsWith` (`LIKE @p ESCAPE N'\'`) is the shape that matters.
The range is settled per execution from the pattern's value (`LikePrefixRange`): the leading run of ASCII letters and digits, escapes honored, bounded below by the run with its last character stepped back (`Sm` → `Sl`) and above by its successor (`Sn`, a trailing `z`, `Z` or `9` carried into the character before).
Under the binary collations and the Latin1-General tables (`Collation.SortsPrintableAsciiPrefixesTogether`) the run reads on through spaces and ASCII punctuation to the first wildcard and is cut after its last letter or digit, which alone is stepped (`Smith, J` → `Smith, I` and `Smith, K`, `A-9` → `B`), since a punctuation mark's place in a collation's primary order isn't its code point's; EF Core's `StartsWith` over names, codes and addresses carries such a prefix.
The stepped-back lower bound is what keeps it sound under padded comparison: a binary collation pads the shorter operand with spaces and the `SQL_` names' `varchar` order weighs `CHAR(0)` and the controls below the space, so `'Sm' + CHAR(31)` sorts *before* `'Sm'` yet matches `'Sm%'`; every subject starting with the run carries the greater character at the stepped position in code-point and primary order alike.
The `LIKE` stays residual, so the range only has to hold every match.
The rows come back in the scan's order unless an index leading on the column covers what the query reads, as real's plan scans then ([An index that doesn't cover the read](#an-index-that-doesnt-cover-the-read)); EF Core's `StartsWith` with a `Take` over a non-covering index keeps the row real's scan finds first.

The invariant-culture order the other `SQL_` names share keeps the letters-and-digits run: it weighs an ASCII hyphen or apostrophe at the final level only, but a fullwidth one, which `LIKE` matches to it, at the primary level.

It applies under a collation whose order keeps such runs together (`Collation.SortsAsciiPrefixesTogether`): the binary collations, the Latin1-General tables and the invariant-culture order the other `SQL_` names share — never a culture's own order, which may contract a pair (Danish `aa`, Hungarian `cs`) — and only when the `LIKE` resolves to the column's own collation.
A pattern whose run holds no letter or digit, a `NOT LIKE`, a pattern or escape the `LIKE` would raise on, and a read locking rows for its transaction or fencing a range all keep the scan, which matches or raises as before.
An ordered read by the `LIKE` column folds the same range into its walk (`TryApplyOrderedScan`), so `WHERE last LIKE @p ORDER BY last, first` with a `TOP` walks the prefix's keys rather than the index from its start.
EF Core's `StartsWith` with `TOP (10) … ORDER BY LastName, FirstName` over AdventureWorks' 20,000-row `Person` (an RCSI database, so the seek and a sort of its matches) went from 3.3 ms and 3.2 MB to 0.23 ms and 92 KB (Release, one worker, measured 2026-10-24).
Over 20,000 indexed `Customer N` names, `LIKE N'Customer 123%'` with `TOP (10) … ORDER BY name` went from 0.71 ms to 37 µs once the run read through the space, as fast as the same shape over names with no space, and a `COUNT(*)` of `Customer 1999%` from 4.2 ms to 13 µs (Release, one worker, measured 2026-10-24).

### Equality-prefix + range continuation

A stable range bound on the key column **immediately after** the matched equality prefix extends the seek predicate one column further: `WHERE a = @x AND b BETWEEN @lo AND @hi` against a key on `(a, b, …)` seeks the in-range slice of `a = @x`'s group rather than dragging the whole group through the residual filter.
This mirrors a real index seek's predicate shape exactly (probe-confirmed against SQL Server 2025 plan XML): an equality prefix, then **at most one** range column, everything deeper residual — `a = @x AND c > 5` on `(a, b, c)` seeks width-1 on `a` and leaves the `c` bound residual, because a seek predicate can't skip a key column.
(The live server's other composite trick — folding a *leading-column range plus later-column equality* into tightened lexicographic endpoints, `a BETWEEN @1 AND @2 AND b = @3` → `Start (a,b) ≥ (@1,@3), End (a,b) ≤ (@2,@3)` with `b = @3` still residual — trims only the first and last groups of the scanned range, so the simulator's plain leading-range seek plus residual has identical coverage and doesn't mirror it.)

Mechanically the extension reads between two bounds of the same per-`Heap` cache entry the ORDER BY path reads (`HeapSeekCache.PrefixRangeSeek`): each is the prefix probe tuple plus the bound value (a missing side falls back to the prefix tuple alone, which sorts equal to every key sharing it).
It composes with IN-list / OR-family prefixes (each cartesian probe tuple fires its own bounded slice), works correlated (the bound may be an outer reference, re-evaluated per outer row — so `EXISTS (… WHERE c.pid = p.id AND c.num > p.threshold)` seeks the slice per outer row), rides the same snapshot / RCSI version-store materializer and lock-check wrapper as the pure equality seek, and serves the **mutation paths** through the shared candidate core (`SeekMutationTarget` for UPDATE / DELETE, `TryPrepareMergeTargetSeek` for MERGE).
Index choice: a whole unique key or the longest equality prefix still wins, unless another index leaves far fewer rows; a range continuation only breaks ties between same-width prefixes.
A bound that fails to evaluate (promotion / collation conflict) falls back to the pure equality seek on the same prefix; a NULL bound seeks to empty (the bound conjunct is UNKNOWN for every row and stays residual).
Traced as `PrefixRangeSeek(table)` alongside `Seek` / `SeekWidth` (width still counts only the equality columns).

Because the extended seek requests a wider cache prefix (`(a, b)`) than the pure equality lookup (`(a)`), the cache reuses by **covering prefix** rather than exact match: an entry serves any request whose ordinals + promoted types are a leading prefix of its own.
Entries therefore only ever widen — alternating `a = @x` and `a = @x AND b > @y` workloads share one entry instead of rebuilding per query, and a journal-overflow rebuild keeps the entry's own (widest) prefix.

Measured — synthetic (100 000 rows, PK `(cust, seq)`, 200 groups × 500 rows): `cust = @c AND seq BETWEEN @lo AND @lo+10` dropped from ~0.31 ms/query (equality seek on `cust` + 500-row residual filter) to ~0.03 ms/query (~10×, growing with group size).
Real data (WWI `Sales.OrderLines`, index `(StockItemID, PickingCompletedWhen)`, hot item ≈ 5 000 rows): a six-month picking window dropped ~6.5 → ~1.2 ms/query (~5.6×).
The pure `cust = @c` group lookup holds parity before/after the entry widens, and the AW `Person.Person` name-browse (`LastName = @l AND FirstName >= @a AND FirstName < @b`, 211-row group under RCSI) holds baseline parity.

### Union of seeks: a cross-column `OR`

A top-level conjunct that is an `OR` whose **every disjunct seeks on its own** narrows to a union of those seeks (`TryComputeUnionCandidates`, traced `UnionSeek(table,n)` alongside `Seek`, `n` being the disjunct count) rather than falling to a scan.
`WHERE o.CustomerID = 90 OR o.SalespersonPersonID = 16` is the shape: both columns are indexed, but no single column's equality family can express the disjunction, so without the union pass the read scans however well indexed both sides are.
Real unions two Index Seeks under a Concatenation and dedupes; this does the same by **row address** — each disjunct fires its own probe set through the same per-`Heap` cache a lone equality would, and the `(page, slot)` candidates union through a `HashSet`, so a row several disjuncts match is read (and locked) exactly once.
Dedup by address rather than by value is what makes that hold when two disjuncts match one row on two different columns.

Semantics are exact by construction, on the seek's own standing contract: the whole original WHERE — the OR included — stays as the residual filter, and each disjunct's probe set selects a **superset** of the rows that disjunct matches, so their union is a superset of the OR's match set and the residual drops the rest.
NULLs need nothing special: a NULL probe value is skipped as anywhere else, and a row NULL in every disjunct's column matches no probe and reads UNKNOWN in the residual.

A disjunct's conjuncts are collected exactly as a WHERE's are, so an `AND` group inside the OR (`a = 1 OR (b = 2 AND c = 3)`) is **not** a decline — the group seeks on whatever prefix its own terms cover (composite prefix and range continuation included) and its remaining terms stay residual like everything else.
Mixed same/cross-column (`a = 1 OR a = 2 OR b = 3`) is just three disjunct probes.

It declines — silently, to the range seek or the scan — when any disjunct records no stable-value equality on a seekable non-LOB column of *this* source: a bare range or `IS NULL` / `NOT` disjunct, an expression-wrapped column (`ABS(b) = 2`), a non-indexed column, a column of another source, a value side reading a sibling of the same FROM.
That is what keeps the **catch-all** shape (`@p IS NULL OR col = @p`) a scan, as it is on real.
It also declines over a **probe cap** of 64 across the whole disjunction — counted structurally (the product of a disjunct's per-column probe counts, over every column it records) before any probe evaluates, since past that the one-pass scan beats dozens of bucket lookups plus a dedup set.

Two ordering rules make the choice deterministic rather than value-dependent:

- The claim is **exclusive with the IN-family path**: an OR that anchors on one column *is* the IN list `CollectColumnEqualities` already records as a multi-value equality, and is skipped here by a structural test (`IsSingleColumnEqualityFamily`) that doesn't ask which seek actually ran.
- The union is tried **after** the equality-prefix seek and **before** the range seek, and takes the first structurally eligible OR conjunct in written order.
  So a WHERE that seeks on its own conjunction keeps that single access path (the OR stays purely residual), a WHERE offering both an OR and a range bound takes the OR's point probes, and a correlated inner re-planned per outer row keeps one access path whatever the outer values are.
  If the claimed conjunct's probes then fail to anchor (a cross-collation value side collapsing some disjunct's prefix), the read scans rather than passing the claim on — a declined *probe* doesn't mean the disjunct matches nothing, so its contribution can't be treated as empty, where a NULL one's is.

Everything downstream composes because this is just another way a source gets seeked: it rides the same snapshot / RCSI materializer and per-row lock pipeline, sits behind the same tx-scoped-row-lock decline, reports its deduped candidate count so a union on a **non-leftmost** joined source drives the join reorder like any other narrowing, and serves the **mutation** path through the same candidate core (`SeekMutationTarget`, so an UPDATE / DELETE whose WHERE is a cross-column OR seeks its target).
MERGE's per-source target seek doesn't take it yet — `TryPrepareMergeTargetSeek` settles its structural question once for the whole statement (`HasSeekableLeadingPrefix` over the `ON` conjuncts) and would need the union's own plan hoisted out of the per-source delegate.
The SERIALIZABLE phantom fence is settled from the *top-level* conjuncts before any candidate address is read and a disjunction pins no interval on any one key, so a fenced reader locks the whole key space while its read still narrows — as real's does over a small table, whose optimizer scans rather than union two seeks (see [`locking.md`](locking.md#what-the-reader-takes)).

Measured (WWI, `Sales.Orders`, `CustomerID = 90 OR SalespersonPersonID = 16`): ~39 ms → ~5.2 ms, against ~6.5 ms on live SQL Server.

All three single-table projectors — non-aggregate (`ProjectSqlRows`), aggregate (`BuildAggregateProjectionRows`), and window (`ProjectWindowedRows`) — narrow a single-base-table source through the seek, so `SELECT COUNT(*) … WHERE indexedcol = x` and `SELECT … OVER (…) FROM t WHERE indexedcol = x` both seek like their non-aggregate counterpart (without this the window projector silently full-scanned even when its WHERE was perfectly sargable, the regression that made running-total-per-parent EF queries scan the table).
They also push single-source WHERE equality / range predicates onto **every** base-table source of a multi-source FROM before the join (`NarrowJoinSources` — the matched conjuncts stay in the residual WHERE, so narrowing any one source is semantics-preserving for every join kind), and reorder a pure INNER equi-join chain to drive from the source the pushdown narrowed hardest.
The INNER / LEFT equi-join operator then **seeks the inner side per outer row** when that rowset is small relative to the inner and the inner is indexed on the join key — see [`joins.md`](joins.md).

### The scan prefilter: a join source no key can seek

A source whose sargable conjunct lands on a column **no key or index leads** can't seek — but the predicate can still shrink what the join sees.
`TryPrefilterJoinSource` (traced `ScanPrefilter(table,n)`, `n` being the conjuncts pushed) is that fallback: when `NarrowJoinSources`' seek attempt declines for a source, the source's row stream is wrapped in a filter evaluating the WHERE conjuncts that read only that source, and the join reads through it.
It runs only for a multi-source FROM — with one source the residual WHERE already is the scan's filter, so there is nothing to save.

The pushed shapes are the same sargable whitelist the seek's own intake uses: a comparison (`=` / `>` / `>=` / `<` / `<=`, either operand order) or a `BETWEEN` whose column side is a bare reference into this source (`TryIdentifyIndexableColumn`) and whose value side is row-invariant for this execution (`IsStableValueSide` — a literal, a variable, a pure conversion or arithmetic over those, or an enclosing-scope column; a **sibling** of the same FROM declines, since it isn't readable before the join runs).
`[NOT] LIKE` joins them on the same terms — the subject a bare column of this source, the pattern and any `ESCAPE` stable — because it is what EF Core emits for `StartsWith` / `EndsWith` / `Contains`, of which only a prefix on a leading key column [seeks](#like-prefix-seeks).
That structural whitelist is what makes the push provably source-local: both operand shapes are enumerated node by node, so unlike an `Expression.VisitColumnReferences` walk it can't miss a reference buried in a container the walk doesn't descend into.
Every name a pushed conjunct can read is therefore either this source's own column or one the enclosing resolver answers, and the filter resolves through a one-slot tuple over that single source with the enclosing resolver behind it.

Correctness rests on the same residual invariant the seek narrowing does — **the pushed conjunct stays in the enclosing WHERE** — which makes the pass a pure narrowing that can only drop rows the residual would have rejected:

- **Every join kind** is safe, the NULL-extendable side included. All the pushed shapes are NULL-rejecting on the source's own column, so a tuple an outer join NULL-extends because this side lost a row reads UNKNOWN for the very conjunct that dropped it and is excluded — exactly as the matched-but-failing tuple was.
- **`TOP` / `OFFSET`** are unaffected: the row cap applies after the residual WHERE, so the same output rows come out of the same underlying rows, which is also what leaves the scan's **lock footprint** unchanged (the underlying enumeration is untouched; a filtered row was still read and locked).
- A conjunct that **raises** while being prefiltered (a divide-by-zero bound, say) keeps its row rather than dropping it, and lets the residual decide. Dropping it would be the one way the narrowing could change results: the join might never have produced a tuple from that row, in which case the enclosing statement never evaluated the conjunct at all.

Cost is one predicate evaluation per source row against whatever the join saves, so a predicate that drops almost nothing is pure overhead.
Past `PrefilterProbeRows` (4096) rows a pass rate above one half switches the filter off for the rest of the enumeration — sound at any point, since removing no rows is a correct outcome for a pure narrowing.

The pass is the seek's fallback, not its peer: a source the seek narrowed takes the seek and then the [filter below](#a-seeked-source-is-filtered-by-its-other-conjuncts) instead.
The join **reorder** picks its driver by candidate count, which a lazy filtered stream doesn't have, so a filtered source drives only once [a sample](#a-filtered-source-is-counted-by-a-sample) counts it.
A derived source the materialization pass already holds in a list takes the same conjuncts eagerly instead, which gives the reorder an exact count — see [`joins.md`](joins.md#the-where-narrows-a-materialized-source).
What it buys is the join's own strategy switch: a driving table cut to a handful of rows lands under `EquiJoinSeekOrHash`'s outer cap and takes the per-outer-row seek instead of hashing the whole inner.

Measured (WWI, `Sales.Orders JOIN Sales.OrderLines` with a one-week `BETWEEN` on the unindexed `OrderDate` — the shape real also has no index for): **77.3 ms → 26.6 ms** (~2.9×) and 59.2 MB → 8.4 MB allocated, against ~64 ms on live SQL Server.
A year-wide range on the same shape (38% of the table, so the filter keeps filtering but the join still hashes) went 92.0 → 74.4 ms.

#### A seeked source is filtered by its other conjuncts

A joined source a seek narrowed to more than `SeekOuterRowCap` rows is filtered by the WHERE's other sargable conjuncts on it as well (`TryPrefilterSeekedSource`, traced `SeekPrefilter(table,n)`), so `WHERE o.CustomerID = @c AND o.OrderDate BETWEEN @a AND @b` seeks on the customer and the date then cuts the customer's rows before the join reads them, rather than per joined tuple.
It runs on the prefilter's terms — every conjunct stays in the WHERE, each is NULL-rejecting on the source's column, a row a conjunct raises on is kept for the WHERE to decide — and two more keep the WHERE's own errors where they were: only the **leading run** of the WHERE's conjuncts is pushed, every one of them source-local and sargable, and a row is dropped only on a conjunct answering FALSE, never UNKNOWN.
A dropped row is then one the WHERE, asking the same conjuncts first, rejects before it asks anything that could raise; `… AND 10 / o.v > 0 AND o.OrderDate BETWEEN …` pushes nothing past the division.
An equality on a column the seek keyed on isn't pushed (every candidate answers it), so a source with nothing else to push isn't wrapped at all, and a seek of `SeekOuterRowCap` rows or fewer isn't either — the join already seeks those rows' partners one by one, and the filter's setup would land on every execution of a correlated body.
The filter judges itself over its first `SeekOuterRowCap` rows rather than `PrefilterProbeRows`, since a seek's rows are few enough that the long probe would be most of them: over a 1,000-row seek, a conjunct keeping every row read 7% slower over the long probe and 1% over the short one, at the price of a conjunct keeping four rows in five, which read 7% faster over the long probe and level over the short one (measured 2026-10-11).
A filtered seek's count is still the seek's, an upper bound, which [the sample below](#a-filtered-source-is-counted-by-a-sample) refines where the source could drive.

Measured 2026-10-11 (medians, steady state), `ord` (200k) ⋈ `line` (200k, indexed on its order) summed: `o.cust = @c AND o.odate BETWEEN …` over a 1,000-row customer 1.4 → 0.23 ms, the same over a 20,000-row customer 64–78 → 4.2–4.8 ms, `o.cust = @c AND o.status = @s` (one in five) 1.25 → 0.36 ms; a conjunct keeping four rows in five read as before.

#### A filtered source is counted by a sample

A filtered source in the [reorder](joins.md#join-order-reorder)'s commuting prefix past its first slot — the scan prefilter's or a seek's filter — is counted by a sample (`SampleFilteredSource`, traced `SampledFilter(table,n)`, `n` -1 past the sample): its first `SeekOuterRowCap` + 1 rows are read ahead, and a filter that runs dry within them hands the reorder its count, so it can drive.
It is sampled only where the join from it would seek a partner per row — an equi-join edge to a base table with a key or index leading on its side (`SeeksAPartner`) — since that is the plan real drives from the filtered side with, and the one whose order a chain driven from it returns: probed 2026-10-11 against SQL Server 2025, three noted orders joined to their lines, written lines-first, come back order by order where the lines are indexed on their order, and in the lines' own order where they aren't, real then hashing over the filtered orders and probing with the lines, which is the written plan's order (`FilteredJoinSourceTests`).
The sample is the start of the read the join makes anyway — the join's first read of the source replays the sampled rows and reads on from where the sample stopped, a later one reads afresh — and it is taken only where the written order reads the source whole: a written driver known to read more than `SeekOuterRowCap` rows, and too many for the join to seek the source per row, so it hashes over it.
Measured 2026-10-11 (medians, steady state): `FROM line l JOIN ord o ON l.ord_id = o.id WHERE o.note = N'rare'` over a 200k-row `line` and `ord`, five orders noted, went 62–70 → 41–46 ms, the remainder being the filtered scan of `ord`; `FROM ord o JOIN cust c ON c.id = o.cust WHERE c.note = N'vip'` (5 of 20k customers) 26–30 → 4.6 ms; a filter keeping 500 rows, past the sample, and one keeping 60% of `ord` read as before (the latter within 1–2%, the host's noise).

A joined `UPDATE` / `DELETE` prefilters its **target** too where no key seeks it, the filter passing on the very row instances the target's write-target read recorded the addresses of — see [`dml.md`](dml.md#joined-row-sources).

### Catalog views: the row cache's indexes

The catalog views have no heap and no `HeapSeekCache`; their seek counterpart is the cross-statement row cache, whose per-column hash indexes a pushed-down equality or `IN` list seeks and whose join-key indexes a hash join probes in place of its own build — see [`catalog-views.md`](catalog-views.md#cross-statement-row-cache-and-indexes).
Like the seek cache, an index outlives the statement that built it, and is dropped with its rowset when the metadata it covers changes.

### ORDER BY elimination

A `SELECT` from a single base table whose ORDER BY matches the **key order of some index / key** skips the buffer-and-sort entirely: `TryApplyOrderedScan` (traced `OrderedScan(table)`) reads the entry the equality and range seeks read, in its order or — for an all-DESC order — backwards, and routes to the streaming projector.
The residual WHERE and projection preserve order, so the sort (and the full-result buffer) is gone, and `TOP` / a shallow `OFFSET` then materialize only the rows they need.
Three shapes qualify, each a read between two bounds of one entry:

- **Single NOT-NULL leading key column** (`ORDER BY id`), optionally same-column range-narrowed (`WHERE id > 100 ORDER BY id` stays narrowed *and* ordered).
  `SELECT TOP 50 … ORDER BY id` over 100 000 rows dropped from ~65 ms/query (materialize + sort the whole table) to ~7 ms/query — ~8.7×.
- **Multi-column leading prefix** (`ORDER BY a, b` against a key on `(a, b, …)`), the first NOT NULL.
  `SELECT TOP 50 … ORDER BY a, b` over 100 000 composite-key rows dropped from ~111 ms/query (full buffered sort — the previous single-column-only path declined this outright) to ~12 ms/query — ~9.3×.
- **Equality prefix continued by the order columns** (`WHERE a = @x ORDER BY b` against `(a, b)`): columns pinned to a single stable equality value anchor the seek *and* drop out of the sort (they're constant within the result), so the scan reads from the first key `a = @x` begins to the last, and the trailing key columns emerge already ordered.
  Touches only the matching group, not the whole table.
  A folded range on the first order column narrows it further (`WHERE a = @x AND b > 5 ORDER BY b`).
- **Keyset (seek-method) pagination** (`WHERE a > @x OR (a = @x AND b > @y) ORDER BY a, b`, traced `KeysetSeek(table)` alongside `OrderedScan`): the canonical OR-of-AND staircase is recognized (`TryMatchKeyset`, general N columns, `>` for ASC and `<` for a DESC order) as a lexicographic composite cursor and positions the ordered scan just past it via a single exclusive lower bound (upper, for a descending order).
  Recognition reconciles every term's value for a column to one agreed value and bails on any mismatch / NULL / non-stable operand, so the cursor is exactly `(a, …) > (@x, …)` with nothing dropped that the predicate keeps; the OR also stays in the residual WHERE.
  A deep page measured **~18× faster than the equivalent `OFFSET … FETCH`** (1.2 vs 22.5 ms/query at ~90 % depth over 30 000 rows) — the gap grows with depth, since `OFFSET` streams through every skipped row while the cursor seeks straight to its position.
  Only matched without a pinned prefix or a same-column range fold (those are the other ways the leading column gets bounded); an equality-pinned tenant prefix plus a keyset cursor is left for later.
- **A join sorted by one source** (`TOP (20) … FROM o JOIN c ON c.id = o.c WHERE o.s = 3 ORDER BY o.id`, traced `OrderedScan(o)`, `TryDriveInOrder`): the fold drives from the leftmost source and INNER, CROSS, LEFT and both APPLYs emit each left row's tuples together, so scanning the leftmost in order streams the sorted result, and a page stops at its last row instead of sorting every tuple.
  Without a page the order columns must hold a unique key of that source, so no two of its rows tie and the stream is exactly the stable sort it replaces, and the query has no `WHERE`.
  A page takes any index's order, and a `WHERE` but for one testing a column of another source that a key or index leads with, since a seek may find its few rows sooner; its tests of the leftmost go ahead of the first join, but for one that may fail, which another may guard.
  A `WHERE` testing another source has the leftmost read for 16 rows a row wanted at most, and sorts if the page isn't full by then (`PageOrElse`), as it would be read to its end for a filter keeping nothing.
  Its joins seek for each row as it is read (`FromSource.DrivesPage`), and go on by hash once more rows have been than seeks are worth.
  A sort column of another source, a select list drawing `NEXT VALUE FOR` and every decline of the single-source shapes sort as before.
  Over 100,000 rows joined to 5,000 such a page went from 17 ms to 0.05, with a third table of 200,000 from 28 to 0.03, and one whose filter matches nothing from 8.6 to 9.6 (measured 2027-01-01, Release).
- **A read keeping its locks, or passing over others'**, takes that whatever its `WHERE` tests, and drives from a source further right too, the joins reordered: `SELECT TOP (1) … FROM job WITH (UPDLOCK, READPAST) JOIN queue … ORDER BY job.id`, a worker claiming its next job, locks the rows it reads, so that sorting them all left a second worker none where real reads and locks one (probed 2027-01-01 against SQL Server 2025; `tools/concurrency/scenarios/join-claims.txt`).
  So does an `UPDATE` through such a body, and a `ROW_NUMBER()` over one bounded by its reader.

A bound places the walk only when comparing the column in the bound's type keeps its values apart and in order (`SqlType.KeepsKeyOrder`): `k >= @real` over an `int` key walks the whole order with the bound left to the `WHERE`, since several keys are one `real` and the walk would order, and count as read, the one for the other.

An ordered scan reads its rows in runs from its place on (`HeapSeekCache.RowsPast`, [`locking.md`](locking.md#uncommitted-keys-and-deletes-make-their-readers-wait)): sixteen at first and more each time a run is read to its end, each found by one search of the entry, so a loop reading a table's first row by key and deleting it, or marking it processed, costs a search per step rather than a list of all the keys, and a correlated ordered `TOP` reads its rows without paying for the rest of its range or group per outer row.
A snapshot's ordered read takes all its rows at once, since it reads no later write; once such reads since the last write have copied as many rows as the entry holds, the next lists the whole order, and each cuts its part from that until a write moves a key (`CacheEntry.KeyedOrder`, traced `KeyOrderBuild`).
What a read does under the cache's gate every session seeking the table waits for: when a bounded read compared every key it passed there, EF Core's `StartsWith` shape (`LIKE @p ESCAPE … ORDER BY LastName, FirstName` with `TOP (10)` over AdventureWorks' `Person.Person`) ran fewer statements a second on eight workers than on one (measured 2026-10-24).
A search needs the keys in one total order, which every collation's comparer gives ([`collations.md`](collations.md#how-text-is-weighed)).
A deep `OFFSET` with no residual WHERE passes its skipped addresses over without fetching their rows (see [`query.md`](query.md#the-rows-an-offset-skips)), so it costs a walk of offset + fetch addresses, as real's Top over the ordered scan does; with a residual WHERE every skipped row is still read and judged, just not projected.
The keyset seek is the one that turns deep pagination sublinear in the cursor position.

Every shape rides any leading-prefix index — a PK / UNIQUE key *or* a secondary `CREATE INDEX` — identically: an entry is built from the live heap-row bytes keyed by whatever ordinal list the index provides, so there's no clustered-vs-nonclustered distinction (the seek / range / order paths all enumerate `KeyConstraints` then `Indexes`).
A non-unique index over a table with a unique clustered key offers its key columns **continued by the clustered key's** (`EnumerateKeyOrdinals`), the row locator real orders such an index by: `WHERE status = @s ORDER BY id` over `ix(status)` is real's ordered index seek with no sort (probed 2026-10-07 against SQL Server 2025), and streams here too.
A heap's non-unique index has no such continuation — its rows carry no orderable locator — so the same query there is real's seek on `status` and a sort.
Ordered by exactly a unique key's columns (a nonclustered primary key on `id`), no two rows of the group tie, so the group read in that key's order is the sort's own answer, and the pinned group is read that way (`TryFindOrderedSeekPrefix`'s `continued`) from a second seek cache over the heap whose entries continue the index with the key (`HeapSeekCache.ContinuationsFor`); kept apart because the index's own entry, widened to those columns, would list every plain seek of the index by them, where real lists a heap's by RID.
A correlated `CROSS APPLY (SELECT TOP (1) … WHERE o.CustomerId = c.Id ORDER BY o.Id)` over such a heap of 3,000 orders went from 9.6–15 µs and 11 KB per outer row to 2.2–2.3 µs and 5.5 KB, what the same apply without its `ORDER BY` costs (Release, back to back, load average 15, measured 2026-10-17); ordered by any other column the group still sorts.

A page of rows another index finds many of walks its order all the same, `SELECT TOP (1) … WHERE status = 3 ORDER BY created DESC` where one row in five has the status (`MeetsRowsSoonerInOrder`): the rows it passes for each it wants, by how many the other index counts, are at most eight or few beside the table's pages, which is real's choice over tables of 300 to 100,000 rows (probed 2026-12-29 against SQL Server 2025).
Over 100,000 rows that took 8.7 ms, to sort 20,000 of them, and takes 0.03, real taking 0.31 (measured 2026-12-29, Release).
A `WHERE` that asks anything no index counts sorts, where real goes by its statistics.

ORDER BY elimination is the one index optimization that's **observable if wrong** (it's the only place row order is guaranteed), so the bar to apply it is deliberately high — it declines (keeping the buffered sort) for: a nullable first column of the key the WHERE doesn't rule NULL out of (the rows holding NULL in an entry's leading column aren't in it, so a page of such an order reads the whole index as it stands instead, its ties going on by the clustered key, `TryScanIndexInOrder`; a NULL in a later column files first, as on real, so `WHERE state = 0 ORDER BY due` over a nullable `due` reads `(state, due)` in order), a **mixed-direction** multi-column order (an entry, ascending by value, serves only all-ASC forward or all-DESC reversed — per-column index direction isn't modeled), an order whose column sequence isn't a leading prefix of any key, an expression / ordinal sort key, `DISTINCT`, a SNAPSHOT / RCSI read of a table carrying a version chain (see below), a tx-scoped row-lock plan, or a competing equality / IN / range seek on a leading key column the chosen prefix doesn't consume — including an IN-list on the first order column, where the composite equality seek (`a = @x AND b IN (…) ORDER BY b`) pins one column further than the ordered prefix and so wins.
A bound read in a type that orders the column otherwise, an `nvarchar` parameter beside a `varchar` column of a `SQL_` collation above all, can't place the read: a range holding at most the [span gate's](#the-span-gate) quarter of the table is sought in that type and sorted, and a wider one, or a keyset page, reads the index in order from its start with the `WHERE` judging each row (over 50,000 rows a page takes 8 to 13 ms so, and 0.1 ms with a `varchar` parameter; measured 2026-12-26, Release).

#### Under a snapshot

A `SNAPSHOT` or `READ_COMMITTED_SNAPSHOT` read takes the ordered walk while no row of its table has changed under a version (`Heap.VersionsChangedColumns`), resolving each address through the version store as it reads it (`MaterializeOrderedSnapshot`).
Every row's snapshot-visible version is then under its live key, or there is none for a row only inserted, so the index's order is the snapshot's; a changed row's can carry an older key, or be one the live index no longer holds, which the walk would place wrongly, so a table with one sorts.
Whether it has one is settled twice, before the walk's order is read and after, with no heap write between (`SnapshotOrderHolds`): a write and its rollback both inside that span leave no version but may have moved a key under the order.
A write landing after the order is read reaches the walk only through the version store, which hands each row back as the snapshot found it — a row inserted since drops out, one deleted since reads as it was — at the place the order holds for it, so a statement waiting on its client reads on without the live re-read a locking ordered scan makes.
AdventureWorks ships with `READ_COMMITTED_SNAPSHOT ON`, as Azure SQL Database sets it by default and its bacpacs carry it, so before this every paged or `TOP` read there sorted the whole table: EF Core's `Where(ListPrice > p).OrderBy(Name).Skip(n).Take(20)` over `Production.Product` went from 226 µs and 151 KB to 58 µs and 61 KB, and its `StartsWith` with `TOP (10) … ORDER BY LastName, FirstName` over `Person.Person` from 225 µs (the prefix seek and a sort of its matches) to 86 µs (Release, one worker, measured 2026-10-24).

### IS NULL seeks

`WHERE done IS NULL` seeks an index that has the column, after the columns the WHERE pins ahead of it to one value each (`kind = 3 AND done IS NULL` of an index on both), in reads, joins' among them, and in the target of an `UPDATE` or `DELETE` (`Selection.NullSeek`).
The entries other seeks are served from hold no row whose leading column is NULL, so it reads the whole index as that stands, as a page of a nullable column's order does.
Its rows come in the index's own order, so a queue's `TOP (10) … WHERE done IS NULL ORDER BY id` reads ten of them and sorts nothing, and it waits for no row whose column holds a value.
Over 100,000 rows of which 20 are NULL such a read went from 17 ms to 0.13 and an `UPDATE` from 32 to 0.23, real taking 0.33 (measured 2026-12-29, Release).
It declines, for the scan, where a non-covering index has more than the [span gate's](#the-span-gate) share of rows NULL, under `SERIALIZABLE`, whose fence has no interval for a NULL, and of a source some outer join fills with NULLs (`IsNullExtended`), which such a predicate is asked of too.
An `OR` with an `IS NULL` disjunct scans too, and so does a `MERGE` whose `ON` asks one of the target.

### MIN / MAX read off an index's end

An ungrouped query whose every aggregate is a `MIN` or `MAX` of a column an index leads — after the columns its WHERE pins to fixed values — over one table whose WHERE that index's seek consumes whole (the pins, and a range or `BETWEEN` on the aggregated column) reads each answer as a `TOP (1)` over the ordered seek, ascending for `MIN` and descending for `MAX`, taking the first row holding a value (`Selection.TryReadIndexEnds`, through `TryApplyOrderedScan`, whose ordered view leaves NULL keys out).
That is real's plan for one such aggregate at any table size, which meets no NULL and so sends no Msg 8153 where a scan of the same rows would; a WHERE leaving anything of the seek is real's scan, warning of the NULLs it aggregates away, and so is `MIN` beside `MAX` over a nullable column on a small table, so those keep the scan here, while several over columns holding no NULL answer alike either way (probed 2026-10-26 against SQL Server 2025, 3 to 3,000 rows).
Real folds `MIN(k) … WHERE k IS NULL` to NULL without reading the table, sending neither the warning nor an IO line; here it scans and warns.
A read keeping its locks locks the one row it finds, a `SERIALIZABLE` one the range to it (probed 2026-12-29 against SQL Server 2025).
A loop stepping through a table by `SELECT @x = MIN(id) FROM t WHERE id > @x` over 8,000 rows took 6.6 s and takes 0.5 s, against real's 65 ms (measured 2026-10-26, Release).

### UPDATE / DELETE target seeking

A single-table `UPDATE t SET … WHERE …` / `DELETE FROM t WHERE …` narrows its target scan through the same seek cache rather than walking the whole heap.
`Selection.SeekMutationTarget(table, where, batch)` builds a minimal single-source view of the base table, runs the **equality** (longest-prefix, IN-list / OR-family, composite), **cross-column `OR`** (the [union of seeks](#union-of-seeks-a-cross-column-or), in the same order the query path tries it) and **single-column range** analysis the `SELECT` path uses, and returns the seek-narrowed `(page, slot, bytes)` candidates — or `null` when the WHERE carries nothing seekable, so the caller keeps its `Heap.EnumerateRowsWithAddress()` full scan.
The candidate cores (`TryComputeEqualityCandidates` / `TryComputeRangeCandidates`) are factored out of the query path's `TrySeekByLongestPrefix` / `TrySeekByRange`, which wrap them with the read-path lock / snapshot materializer; the mutation path wraps the same cores with `MaterializeMutationCandidates` (dedup + tombstone-skip, yielding heap addresses to rewrite).

Two properties make this a pure narrowing with no fidelity cost:

- **Residual predicate.**
  The mutation loop already re-runs the full WHERE per row (`UPDATE`'s `ResolveOriginal` / `DELETE`'s per-row `where.Run`), so a stale bucket entry or a partly-seekable WHERE (`id = @x AND f(val) = …`) is correct — the seek only narrows which rows the predicate is evaluated against.
  This is the query path's residual-WHERE contract reused, so no live-key re-verify (unlike the FK path).
- **Unchanged lock footprint.**
  The mutation acquires its table-level lock once up front and X-locks **only the rows it commits** (`AcquireRowLockTxScoped` at commit), never the rows the scan merely reads.
  Seeking touches strictly fewer rows but the *committed* set is identical, so the lock footprint is unchanged — no `RowTxScoped` / snapshot gate is needed (the loop reads live addresses, exactly as the scan it replaces does, and the separate snapshot-conflict pass over the version chain is untouched).
  Positioned mutations (`WHERE CURRENT OF`) leave `where` null and so keep the scan — the cursor already fixed a single row.

A small uncorrelated `col IN (SELECT …)` and an `EXISTS` correlating on one target column seek too, from the values or keys their subquery produces — see [`subqueries.md`](subqueries.md#a-small-uncorrelated-in-set-drives-the-read).

Measured: 2 000 point `UPDATE`s by PK over a 20 000-row table ran ~5.4× faster than the same updates filtered on an unindexed column (0.85 vs 4.54 ms/op); the ratio grows with table size, since the scan is O(rows) and the seek amortizes to ~O(1).

The **joined** (`… FROM <sources>`) form takes a different route: its target is a base-table source like the others, read under a write-target lock plan that records each row's address, and every source goes through the read path's own WHERE pushdown — the equi-join's per-outer-row seek of the target included — see [`dml.md`](dml.md#joined-row-sources).

### MERGE target seeking (loop inversion)

MERGE's Phase A is `target × source`: for each target row it scans every source row evaluating the `ON` predicate.
Its `ON` correlates the target to the *source* row (`t.k = s.k`), so the target has no constant predicate to narrow on — but `t.k` *is* a target column and `s.k` is stable *for a given source row*, which is exactly the **correlated-seek** shape the SELECT path already uses (`allowCorrelatedColumnValue: true`).
So when the conditions hold, the loop **inverts** into a match phase: for each source row, `Selection.TryPrepareMergeTargetSeek` seeks the matching target rows (one correlated equality seek per source row, the probe bound through an `outerResolver` over that source row) and groups them by target address into `matchedByTarget` (first-source-wins via source-index order).
The full `ON` predicate is re-run per seeked candidate (residual filter: the seek keys on the equality prefix only, so an extra `ON` term or a stale cache entry is dropped there); `sourceMatched` is set here for Phase B.
This turns the match work from O(target × source) into O(source × log target).

The apply phase then splits on whether a `WHEN NOT MATCHED BY SOURCE` clause is present:

- **No BY-SOURCE clause** — only matched targets do anything, so iterate `matchedByTarget` alone (sorted by `(page, slot)` to restore heap order) and apply the `WHEN MATCHED` action.
  Sublinear in target when matches are sparse.
- **BY-SOURCE clause present** — it has to act on every *un*matched target, so one heap pass (`EnumerateRowsWithAddress`) walks all targets in order: a target in `matchedByTarget` takes its precomputed source list (`WHEN MATCHED`), the rest fall to `WHEN NOT MATCHED BY SOURCE`.
  The inner per-target source loop is gone (the matches were precomputed by seeking), so this is O(target) + the O(source × log target) match phase rather than O(target × source); heap-order interleaving reproduces the scan path's discovery order exactly.
  `ApplyMergeMatched` is the shared apply helper for both passes (first-source-wins + the Msg 8672 multi-match guard).

Phase B (`WHEN NOT MATCHED BY TARGET` → insert unmatched source rows) is unchanged.
Inversion declines when **either** the target is a **view** (its column names don't map to the base heap the seek source is built from) or the `ON` has no equality on a target leading key / index column.
It declines to the heap walk, which hashes the source by the `ON`'s equality keys rather than scanning `target × source` — see [`dml.md`](dml.md#match-strategies) — and only an `ON` with no `target = source` equality at all reaches the quadratic scan.
Measured against the `target × source` scan, which is what a no-key target took before it hashed: a 5-row upsert batch (`WHEN MATCHED UPDATE … WHEN NOT MATCHED INSERT`) into a 20 000-row PK target ran **~9.1× faster** than the same MERGE against a no-key target (4.4 vs 40.0 ms/merge), and a 3 900-row source reconciled against a 4 000-row PK target with a `WHEN NOT MATCHED BY SOURCE UPDATE` ran **~11.6× faster** than the same against a non-seekable `ON` (617 vs 7 171 ms; the equal PK-revalidation of the updated rows is paid on both sides, so the delta is the match phase alone).
Both controls now hash instead, so the remaining gap is the seek's — not the quadratic walk's.

## Storage

`HeapTable.Indexes` is a mutable `List<Index>`, populated by CREATE INDEX and trimmed by DROP INDEX.
The `Index` record carries:

- `Name`, `ObjectId` (allocated from the per-database counter).
- `IsUnique` — drives enforcement.
- `IsClustered` — doesn't alter storage (every table is a flat heap regardless), but **drives index-id allocation**: a clustered index takes `index_id = 1` / `type_desc = CLUSTERED` and suppresses the HEAP row (see [Index-id allocation](#index-id-allocation)).
  `KeyConstraint.IsClustered` is the constraint-side equivalent (PK defaults clustered, UNIQUE defaults nonclustered).
- `KeyColumns[]` — each entry pairs a storage ordinal with the ASC / DESC flag.
- `IncludedColumns[]` — storage ordinals for INCLUDE columns; catalog-only.
- `Filter` (BooleanExpression?) — only honored on UNIQUE indexes.
- `FilterDefinition` (string?) — normalized predicate text for `sys.indexes.filter_definition`, rendered at CREATE INDEX time by `BooleanExpression.RenderFilterDefinition` (see [Filtered-index `filter_definition`](#filtered-index-filter_definition)).

PRIMARY KEY / UNIQUE constraints stay in `HeapTable.KeyConstraints`; sys.indexes synthesizes rows for them alongside the user indexes.

## Enforcement

### INSERT side

`EnforceUniqueIndexes` runs after `EnforceKeyConstraints` in the INSERT path:

1. Skip entirely when no UNIQUE entry exists on the table.
2. For each UNIQUE entry: if the entry has a `Filter`, evaluate it against the new row's full-column values; skip the check entirely when the filter doesn't evaluate `true` (false or UNKNOWN both skip — mirrors SQL Server's filtered-unique-index semantic).
3. Linear-scan the heap.
   For each existing row:
   - If the index has a filter, evaluate against the existing row too; skip when not `true`.
   - Decode the key tuple via storage ordinals and compare to the new row's stored values via `SqlValue.Equals` (which already handles SQL Server's NULLs-equal-for-UNIQUE rule).
   - Raise Msg 2601 on the first collision, naming the qualified table and index.

### UPDATE / MERGE side

`EnforceUniqueIndexesForUpdate` mirrors `EnforceKeyConstraintsForUpdate`:

1. Cross-check every pair of affected rows for collisions within the batch (filter-aware on both sides).
2. For each affected row, walk the non-affected heap looking for collisions (filter-aware).
3. Raise Msg 2601 on the first match.

Filter evaluation reuses the same `EvaluateIndexFilter` helper — a closure-based resolver that maps `MultiPartName` references to the row's column slot by case-insensitive name compare (same shape `EnforceCheckConstraints` uses).

### Filter-aware uniqueness — concrete semantic

A filtered UNIQUE index only constrains rows where `filter` evaluates `true`.
Rows where the filter is `false` or `UNKNOWN` (any NULL operand in the predicate, by three-valued logic) bypass the check entirely.
This is the standard SQL Server behavior — load-bearing for application patterns like "unique among non-archived rows" or "unique when status is active."

### Filtered-index `filter_definition`

At CREATE INDEX time the parsed `WHERE` predicate is rendered into SQL Server's normalized `sys.indexes.filter_definition` form by `BooleanExpression.RenderFilterDefinition(batch)` (the column was always wired to `Index.FilterDefinition`; before, that field was never populated).
The renderer is a `private protected virtual TryAppendFilterDefinition` on `BooleanExpression`, overridden on the renderable filtered-predicate grammar only — `AND`, the six comparisons (`= <> > >= < <=` via a `FilterOperator` token), `IS [NOT] NULL`, and positive `IN`.
The canonical form (probe-confirmed verbatim against SQL Server 2025):

- whole predicate wrapped in one outer paren pair; columns bracketed (`[status]`); comparison operators space-free (`[status]=(1)`); `AND` / `IS [NOT] NULL` / `IN` uppercase-spaced;
- numeric constants parenthesized in invariant culture preserving the **literal's** scale (`amount > 10.5` → `([amount]>(10.5))`, `nm = 0.10` → `([nm]=(0.10))` — the literal's own type, not the column's);
- string constants quoted, N-prefixed when the literal is national (`uname = N'abc'` → `([uname]=N'abc')`);
- a negative literal folds correctly — the parser builds `-1` as `0 - 1`, and operand rendering constant-folds the value side via `Run`, so `x = -1` → `([x]=(-1))`;
- `IN` renders each element parenthesized inside the list (`status in (1,2,3)` → `([status] IN ((1), (2), (3)))`).

A column may be qualified by its table's name alone, which the definition keeps (`([t].[b] IS NOT NULL)`); a schema before it, or another name, is Msg 4104, as in a `CHECK` (probed 2026-12-27 against SQL Server 2025).
Any node outside that grammar returns `false`, so `RenderFilterDefinition` yields NULL and the catalog reports NULL with `has_filter` still set — those shapes (`OR`, `NOT`, `BETWEEN`, function calls) are exactly the ones a real server rejects at CREATE for a filtered index, so a NULL there never hides a definition a real server would have stored.

## Existing-data validation at CREATE

`ValidateExistingRowsForUniqueIndex` linear-scans the heap building a set of (filter-included) key tuples, raising Msg 1505 on the first duplicate.
Non-UNIQUE CREATE INDEX skips this entirely.

## DROP INDEX

`DROP INDEX name ON table` resolves the target table, then walks `HeapTable.Indexes` for a name match.
Four rejection paths:

- Missing parent table: Msg 3701 State 6 (`Cannot drop the index 'dbo.t.ix', because it does not exist or you do not have permission.`).
  `IF EXISTS` suppresses.
- Index name matches a PRIMARY KEY or UNIQUE constraint: Msg 3723 (`An explicit DROP INDEX is not allowed on index 'dbo.t.ix'. It is being used for PRIMARY KEY constraint enforcement.`).
  The PK/UQ kind word is interpolated (`PRIMARY KEY` or `UNIQUE`).
  `IF EXISTS` does NOT suppress — real SQL Server's behavior matches.
- The index is a **history table's clustered index** and its base is on a finite `HISTORY_RETENTION_PERIOD`: Msg 13766 — the index real's aged-data cleanup seeks through, released as soon as the base returns to INFINITE retention or versioning is turned off.
  See [`temporal-tables.md`](temporal-tables.md#the-history-cleanup-index).
- Index not found on the resolved table: Msg 3701 State 7.
  `IF EXISTS` suppresses.

Multi-target `DROP INDEX ix1 ON t1, ix2 ON t2` resolves each entry independently in declaration order; any error short-circuits with whatever drops already happened persisted.
(Real SQL Server has the same behavior — DROP INDEX is not atomic across the comma list.)

## Indexed views

`CREATE [UNIQUE] [CLUSTERED | NONCLUSTERED] INDEX … ON <view>` records an indexed (materialized) view.
`CREATE INDEX` resolves the target as a table first; a table miss retries as a view (`CreateIndexOnView`, `Simulation/Simulation.IndexedViews.cs`).
The simulator never materializes the view — it always expands it at read time (real SQL Server's Enterprise auto-matching of a query to an indexed view isn't modeled either, and results are identical because the view is always expanded), so an indexed view is catalog surface + **live DML uniqueness enforcement** rather than stored rows.

### Storage shape

View indexes reuse `Storage.Index` on a new `View.Indexes` list.
A view has no heap and no storage ordinals, so a view index's key / INCLUDE `IndexKeyColumn` ordinals are **view OUTPUT-column ordinals** — the view row bytes are encoded in `View.OutputColumns` order, so the output ordinal doubles as the storage ordinal (for enforcement decode) and the column ordinal (for `sys.index_columns.column_id = ordinal + 1`, matching `sys.columns` of the view).
`View.IndexIdentities()` is the view analog of `HeapTable.IndexIdentities()`: a view is never a heap (no synthetic index_id-0 row — probe-confirmed: an ordinary view has zero `sys.indexes` rows), the clustered index takes index_id 1 / CLUSTERED, others take 2..N in object-id order.

### Create-time gates (probe-confirmed order, SQL Server 2025)

Applied in this exact order:

1. **Msg 1939** — view not `WITH SCHEMABINDING` (`Cannot create index on view '<leaf>' because the view is not schema bound.`; uses the view's **leaf** name, unlike the two below which schema-qualify).
   `View.IsSchemaBound` is captured at CREATE VIEW time.
2. **Msg 1941** — a **non-unique CLUSTERED** index (`Cannot create nonunique clustered index on view '<schema.view>' … only unique clustered indexes are allowed.`).
   Fires before 1940.
3. **Msg 1940** — the view has no unique clustered index yet **and** this index isn't unique-clustered (`Cannot create index on view '<schema.view>'. It does not have a unique clustered index.`) — i.e. the first index on a view must be UNIQUE CLUSTERED.
   A unique *nonclustered* first index also hits 1940.

Past those, probed 2026-10-04 against SQL Server 2025: a view, base table or function the view reaches created under `ANSI_NULLS OFF` is **Msg 1935** naming it; a second clustered index **Msg 1902** state 3 (except a `DROP_EXISTING` of the same name, which replaces it); a filtered clustered index a syntax error near `WHERE` and a filtered nonclustered one **Msg 10610**; and a key column the view computes as `float` / `real` **Msg 1901**.
`CREATE INDEX`, `DROP INDEX` (a clustered one taking every index and the maintenance with it), `ALTER INDEX … DISABLE` / `REBUILD` and `DROP_EXISTING` all roll back with an enclosing transaction.
`OBJECTPROPERTY(id, 'IsIndexable')` runs the same qualifying battery.

A key column not in the view's output → **Msg 1911** (shared "table, index or view" wording).
At CREATE the current view rows are evaluated once and checked for duplicates → **Msg 1505** on a collision (same factory / rendering as the heap-table create-time path).

An indexed view is schema bound by requirement, so its base tables also carry the [schema-binding dependency gate](programmable.md#schema-binding-with-schemabinding) — `DROP TABLE` on a base is **Msg 3729**, independently of the `DependentIndexedViews` wiring below (that one is about DML re-validation, this one about DDL).
`TRUNCATE TABLE` on a base is Msg 3729 state 2 while the view holds an index (probed 2026-10-04 against SQL Server 2025).

A write to a base table under a session option an indexed view refuses (`ANSI_NULLS` off and its siblings) is **Msg 1934**, which ends the batch (`SimulatedSqlException.IncorrectSetOptionsForWrite`; probed 2026-10-04 against SQL Server 2025).

### DML enforcement (Msg 2601)

Each base table the view references gets the view registered on its `HeapTable.DependentIndexedViews` (collected at CREATE INDEX time by re-parsing the body under a `BatchContext.DependencySink` that records every resolved base table + nested schema-bound view).
Whatever writes a row of such a table notes it as it stood and stands (`NoteIndexedViewWrite`, called where a row is inserted, rewritten or deleted), and once the statement has written them all, ahead of its triggers, one of which could commit a duplicate or take it away, `EnforceNotedIndexedViews` judges each view over them (`Simulation.IndexedViewKeys.cs`):

- The view's body, over the noted rows alone in place of their table (`IndexedViewReads`), gives the rows the view gains and loses.
  A row whose update assigned no column the body reads (`View.ReadBaseColumns`) is left out, as real passes the view by for it.
  A join's other tables are read locking, whatever the session's level, as real maintains a view, and from the noted rows on: with an index to seek by, only a row they join to is waited for, and without one, any that is being written.
  Where a cascade has written several of the view's tables, each one's rows are run through it so for the wait alone, and what the view gains and loses is told from the whole of it, before the statement and after, less the rows that come of none written, all derived from one reading of each table.
- The statement takes X on each of their keys in each unique index to its transaction's end (`IndexedViewKeyLock`), waiting for whoever holds it.
  A row it gains and loses alike has its key locked too, as on real, since it no longer comes of the base rows it did (probed 2026-12-28): a cascade that moved such a row unlocked let another session give the view its key a second time, the other's read having taken one table before the cascade's commit and another after it.
  For an index on a value computed over a group, a count, those are the values its groups had and have, read once the groups are locked.
- The view is then evaluated over all that is committed and the transaction's own, a row another session is writing as it last was committed (`ViewAroundWrites`), and a key gained, by a row it didn't lose alike, that two of them have is **Msg 2601**, naming the schema-qualified view and index and rendering the key.

So a writer of the same key waits, under `READ_COMMITTED_SNAPSHOT`, `SNAPSHOT` and `READ UNCOMMITTED` too, and one of another key doesn't, as on real (`tools/concurrency/scenarios/indexed-views.txt`, probed 2026-12-26 against SQL Server 2025).
Judged by a read of the whole view at the session's level, two sessions each committed one key under row versioning, and writers of unrelated keys waited for each other and deadlocked.
Real's plan for a statement moving a row between two groups scans the view and waits on a third one's writer too, and one that reads a joined table through an index doesn't wait for a change of a column the index lacks, where a lock here is on the whole row.
The wait shows in `sys.dm_os_waiting_tasks` and a deadlock report without the view's name or the key.
The violation throws inside the mutation body, so `RunMutation`'s undo log rolls the statement back (statement atomicity).
The hook is zero-cost (`DependentIndexedViews.Count == 0` guard) for the overwhelmingly common no-indexed-view case.

`CREATE INDEX` on a view re-parses the body three times — the qualifying-battery shape scan, the create-time duplicate-key materialization, and this dependency collection — each in a child `BatchContext` that executes outside the dispatch loop.
Each therefore **releases its own statement schema locks** (`ReleaseStatementSchemaLocks` in the `finally`) rather than relying on the loop's release: without that, the Sch-S the body took on each base table outlives the statement and the connection, and the next connection's Sch-M on that table — a `DROP TABLE` / `ALTER TABLE` — waits forever.

A statement over such a table writes its rows before it sends any to its client.
A trigger on a table a cascade reaches runs with the cascade, before the views are judged, where real judges them first.
A disabled view index enforces nothing, and rebuilding one the rows have meanwhile come to duplicate is Msg 1505 (probed 2026-12-26 against SQL Server 2025).

**A delete can duplicate a key** that holds an aggregate: over a view grouping rows with a unique index on `COUNT_BIG(*)`, deleting a row of a group of two leaves two groups of one, and is Msg 2601 (probed 2026-12-26 against SQL Server 2025).

`FROM <view> WITH (NOEXPAND)` is accepted over a view with an enabled unique clustered index; results are identical since the simulator always expands.
Over any other view or a table it is **Msg 8171** (state 2, at the line of the object's name in a batch and a module alike), on a write's target state 1; an `INDEX` hint naming no index of the view is Msg 308, and one without `NOEXPAND` sends the warning **Msg 4430** (`Selection.ValidateViewIndexHints`; probed 2026-10-04 against SQL Server 2025).

### Catalog surface

View indexes surface through `sys.indexes` (index_id 1 / CLUSTERED / is_unique = 1 / is_primary_key = 0 / is_unique_constraint = 0, no HEAP row), `sys.index_columns` (key columns keyed on the view output ordinal), `sys.stats` + `sys.stats_columns` (one index-backed stat per view index, stats_id = index_id).
`is_schema_bound` surfaces through `sys.sql_modules` / `sys.all_sql_modules` and `OBJECTPROPERTY(id, 'IsSchemaBound')` / `OBJECTPROPERTYEX`.
`sys.partitions` / `sys.allocation_units` / `sys.dm_db_partition_stats` are **not** extended to view indexes (those read heap page counts; real reports a partitions row carrying the materialized view row count, which the simulator doesn't store) — DacFx's index export doesn't need them, and AW re-imports cleanly without them.

## Catalog surface

### `sys.indexes` — 23-column probe-confirmed shape

Real's column order, leading `object_id, name, index_id, type, type_desc, …` and ending `suppress_dup_key_messages, auto_created, optimize_for_sequential_key`.
There is no `statistics_incremental` column — selecting it raises Msg 207 on real too.

One row per (table, index), with ids allocated by the single authority described in [Index-id allocation](#index-id-allocation):

- **Clustered entry** (clustered PK / UNIQUE constraint or `CREATE CLUSTERED INDEX`) at `index_id = 1`, `type = 1`, `type_desc = CLUSTERED`.
  `is_primary_key` / `is_unique` / `is_unique_constraint` reflect the backing object (a non-unique `CREATE CLUSTERED INDEX` is `is_unique = 0`).
- **HEAP row** (only when the table has no clustered index) at `index_id = 0`, `type = 0`, `type_desc = HEAP`, `name = NULL`.
  Matches SQL Server's "the table itself is the heap" semantic.
- **UNIQUE constraints** (nonclustered) at `index_id ≥ 2`, `type_desc = NONCLUSTERED`, `is_unique = 1`, `is_unique_constraint = 1`.
- **CREATE UNIQUE INDEX** at `index_id ≥ 2`, `type_desc = NONCLUSTERED`, `is_unique = 1`, `is_unique_constraint = 0`.
- **Non-UNIQUE CREATE INDEX** and a **NONCLUSTERED PRIMARY KEY** at `index_id ≥ 2`, `type_desc = NONCLUSTERED`.
- **XML indexes** at `index_id` 256000 and up, `type = 3`, `type_desc = XML`; **spatial indexes** at 384000 and up, `type = 4`, `type_desc = SPATIAL` — each also listing its one column in `sys.index_columns`.

### Index-id allocation

`HeapTable.IndexIdentities()` is the **single source of truth** every index-id consumer reads — `sys.indexes` / `sys.index_columns` / `sys.stats` / `sys.stats_columns` / `sys.partitions` / `sys.allocation_units` / `sys.dm_db_partition_stats` (through the shared `EnumerateTableIndexIdentities` flattening), `sys.key_constraints.unique_index_id`, and `INDEX_COL` / `INDEXKEY_PROPERTY` / `STATS_DATE` (through `IndexLookup.ResolveByIndexId`).
It returns the table's canonical `IndexIdentity` rows — `(index_id, type, name, KeyConstraint? Constraint, Index? Index)` — with SQL-Server-exact allocation (probe-confirmed against SQL Server 2025):

- The single **clustered** entry — a clustered PK / UNIQUE constraint (`KeyConstraint.IsClustered`) or a `CREATE CLUSTERED INDEX` (`Index.IsClustered`), whichever has the lowest object id — takes `index_id = 1`, `type = 1`, and **suppresses the HEAP row**.
  The clustered index is always id 1 regardless of creation order (a `CREATE CLUSTERED INDEX` added after nonclustered indexes still lands at 1; those keep their ids).
- With no clustered entry the table is a **heap**: one synthetic row at `index_id = 0`, `type = 0`, no backing object.
  Nonclustered ids on a heap still start at 2 — index_id 1 (the clustered slot) is never reused.
- Every remaining (nonclustered) constraint / index — including a NONCLUSTERED PK — takes an `index_id` from 2, `type = 2`, the ones one statement declares together in **object-id order**.
  An id is **kept for life**: a drop leaves a gap, and the next index, key constraint or statistic takes the lowest id from 2 that nothing on the table holds (`create index i1, i2, i3; drop index i2; create index i4` is `i1` 2, `i4` 3, `i3` 4), one pool for indexes and statistics alike; `DROP_EXISTING` keeps the replaced index's id (probed 2026-09-30 against SQL Server 2025).
  `HeapTable.SettleIndexIds` numbers what is unnumbered, and every add and drop calls it first so a gap is real by the time it matters.

Object-id order is not declaration order for the key constraints and inline indexes of a single declaration: real allocates the clustered one's id first and the rest in **reverse** declaration order, keys and inline `INDEX` clauses interleaved as written (probe-confirmed for `CREATE TABLE` — inline and table-level alike, 2026-09-26 for the indexes — and for an `ALTER TABLE ADD` of several constrained columns), which `Simulation.AllocateDeclarationObjectIds` mirrors for `CREATE TABLE` and `CREATE TYPE … AS TABLE`.
So `create table t (id int primary key nonclustered, u int unique)` answers UNIQUE 2 / PRIMARY KEY 3, and `create table t (a int unique, b int primary key clustered, c int unique)` answers the clustered PK 1, `c`'s UNIQUE 2, `a`'s 3.
A later `ALTER TABLE ADD CONSTRAINT` takes the next id up, since its own id is allocated after everything already there.

A PK defaults **clustered** (unless declared `NONCLUSTERED`); a UNIQUE constraint defaults **nonclustered** (unless declared `CLUSTERED`) — captured at parse time (`ParseInlineKeyKindAndModifiers` → `KeyConstraint.IsClustered`) across inline column constraints, table-level constraints, and `ALTER TABLE ADD CONSTRAINT` (the shape the bacpac loader emits).
At most one clustered index exists per table, enforced on every path: `CREATE INDEX` and `ALTER TABLE ADD CONSTRAINT … CLUSTERED` raise **Msg 1902 State 3** naming the existing clustered index, and two CLUSTERED constraints in one CREATE TABLE raise **Msg 8112** instead (real's distinct message for the case where neither entry exists yet to name). Two PRIMARY KEYs — both clustered by default — report Msg 8110 ahead of either, probe-confirmed.

`compression_delay` carries a columnstore index's delay in minutes and is NULL for every rowstore index (probe-confirmed).
SMO's index-scripting query reads it as `CAST(i.compression_delay AS int)` with no `ISNULL` wrapper.

### `sys.index_columns` — 10-column probe-confirmed shape

One row per (index, column):

- **KEY columns**: `key_ordinal = 1..N`, `is_included_column = 0`, and `index_column_id = 1..N` in an order that splits by index kind —
  a **nonclustered** index numbers them in key order (so `index_column_id = key_ordinal`), while a **clustered** one numbers them in **table column order**, ascending `column_id`.
  `create clustered index ix on t(b, a)` therefore reports `a` at `index_column_id` 1 / `key_ordinal` 2 (probe-confirmed, and the same for a clustered PRIMARY KEY and an indexed view's clustered index); `key_ordinal` carries the key order either way.
- **INCLUDE columns**: `key_ordinal = 0`, `index_column_id = N+1..`, `is_included_column = 1`.
  Only a nonclustered index has any, since a clustered one can't declare an INCLUDE list at all (Msg 10601).
- HEAP entries (index_id = 0) don't appear — real SQL Server's catalog omits them.

`sys.stats_columns.stats_column_id` tracks the sibling `index_column_id` through the same rule (`KeyIndexColumnIds`), so DacFx's join of the two views on `(stats_column_id, column_id)` pairs up for a clustered index too.

`is_descending_key` reflects the per-column DESC flag from CREATE INDEX.
`column_id` is the 1-based full-column ordinal from `sys.columns` (mapped back from the storage ordinal stored on the index).

## `CREATE STATISTICS` / `DROP STATISTICS`

`CREATE STATISTICS <name> ON <table> (<column> [, …]) [WITH <option> [, …]]` records a standalone statistics object on the table; `DROP STATISTICS <table>.<name> [, …]` removes one (each entry addressing its own table, so the leaf is the statistic and everything before it the table).
It carries catalog identity — `sys.stats` rows with `user_created = 1` and `sys.stats_columns` rows in the declared column order, which is what DacFx re-exports, SSMS scripts, and a bacpac's `SqlStatistic` elements round-trip through — and a histogram, under [The statistics lifecycle](#the-statistics-lifecycle).

`stats_id` is drawn from the **same per-table pool the index ids use** — an index-backed statistic shares its index's id, so a table whose PK takes index_id 1 gives its first standalone statistic stats_id 2, a heap's first is 2 as well, and a gap a dropped index or statistic left is filled first (see [Index-id allocation](#index-id-allocation)).

Its option list is strict and closed — `FULLSCAN`, `SAMPLE n {PERCENT | ROWS}`, `NORECOMPUTE`, `INCREMENTAL`, `AUTO_DROP`, `MAXDOP`, `STATS_STREAM` — with none of UPDATE STATISTICS' extras (`ROWCOUNT`, `RESAMPLE`, a bare `PERSIST_SAMPLE_PERCENT`), and a conflict names the later option first (`CreateStatisticsOptions`, probed 2026-10-05 against SQL Server 2025).
`INCREMENTAL = ON` over an unpartitioned table is Msg 9108, any `STATS_STREAM` value Msg 9105 (the stream itself isn't modeled), a repeated column Msg 1909, an XML column Msg 1977, a spatial one Msg 1978, a view not schema-bound Msg 1939.
`DROP STATISTICS` of an index is Msg 3739, and the `ON` form Msg 1053.
Every statistic is built from every row, so the sampling options change nothing a query reads.

Diagnostics, probe-confirmed against SQL Server 2025:

| Case | Error |
|---|---|
| Name the table already carries — **including an index's name**, since statistics and indexes share one per-table name space | **Msg 1927** sev 16 state 2, `There are already statistics on table '<table>' named '<name>'.` |
| Missing table | **Msg 1088** state 12 (shared with `CREATE INDEX`) |
| Missing column | **Msg 1911** |
| `DROP STATISTICS` of one the table doesn't carry | **Msg 3701** sev **11** state 7, `Cannot drop the statistics '<written name>', because it does not exist or you do not have permission.` |

`CREATE STATISTICS … WHERE <predicate>` makes a **filtered statistic**: `sys.stats.has_filter` / `filter_definition` carry the predicate in a filtered index's rendering (a one-candidate `IN` is stored as the equality it is), the options follow the filter (`WITH … WHERE` is Msg 156), and `sp_helpstats` lists it.
The filter takes exactly a filtered index's grammar, and the refusals are shared: Msg 156 / 102 for `OR`, `LIKE`, `BETWEEN`, `NOT`, Msg 112 (state 4) for a variable, Msg 1046 for a subquery, Msg 10620 for a comparison with a literal `NULL` (`b = NULL`, `b IN (1, NULL)`; a `NULL` on the left is Msg 10735), Msg 10735 for anything else that isn't an AND of column-against-constant comparisons, and Msg 10609 for a computed column, each naming the table as written.
The filter binds before the statement's own names: its columns before the key columns (Msg 207 ahead of Msg 1911) and its table before the statement's (Msg 208 for a missing one, where the same statement with no filter is Msg 1088).
A statistic **depends on its key and filter columns**: `ALTER TABLE … DROP COLUMN` of either is Msg 5074 then 4922, and so is an `ALTER COLUMN` that changes a key column's type or nullability or touches a filter column at all (widening a `varchar` key is free); a filtered index's filter columns hold the same way, and `sp_rename … 'COLUMN'` refuses a filter's column from line 905 of the procedure, its key columns free to move (probed 2026-09-30 against SQL Server 2025).

`UPDATE STATISTICS <table> [<name> | (<name> [, …])] [WITH <option> [, …]]` rebuilds the statistics it reaches (`ALL` / `INDEX` / `COLUMNS` choosing which), each taking `no_recompute` from whether this update wrote `NORECOMPUTE`, `has_persisted_sample` from `PERSIST_SAMPLE_PERCENT = ON` and `auto_drop` from `AUTO_DROP` (probed 2026-09-25 and 2026-10-05 against SQL Server 2025).
Its option list is strict, since real's option errors are the observable part; the numbers and their order live on `TryParseUpdateStatistics` (`STATS_STREAM` is Msg 1092 without exactly one statistic named, `ROWCOUNT` / `PAGECOUNT` are taken and change nothing).

## The statistics lifecycle

Every statistic — an index's, a key constraint's, a standalone or an automatic one — carries a `StatisticsState` whose `StatisticsSnapshot` describes the rows as they stood when it was last built (`Simulation.StatisticsLifecycle.cs`): the histogram of its leading column, the density of each key prefix, the header's figures, and the leading column's modification count at the time.
That is what `DBCC SHOW_STATISTICS`, `STATS_DATE`, `sys.dm_db_stats_properties` and `sys.dm_db_stats_histogram` report, so a statistic built over an empty table — every key constraint declared in its `CREATE TABLE` — reports a header of NULLs and no histogram until it is built again, however many rows arrive, as on real (probed 2026-10-04 and 2026-10-05 against SQL Server 2025).

A statistic is built by `CREATE INDEX` over existing rows (a clustered one rebuilding the table's other index statistics), a constraint added over rows, `ALTER INDEX … REBUILD` of the whole index (one partition's rebuild leaves it as it was, probed 2026-10-16 against SQL Server 2025), `UPDATE STATISTICS`, `sp_updatestats`, and the optimizer.
The optimizer's part is `LoadQueryStatistics`, run for each base-table column a query's predicates read — the WHERE, a join's ON, the HAVING, the GROUP BY, a DISTINCT list, an UPDATE's or DELETE's WHERE, a view column passing a base column through, and the columns a non-persisted computed column's expression reads (probed 2026-10-06) — as the query parses: under `AUTO_UPDATE_STATISTICS` it rebuilds every statistic leading with the column that is stale (no snapshot over a table with rows, or modified past real's threshold — 500 modifications up to 500 rows, 6 below 6 rows in a temporary table, else the lesser of 500 + 20 % and √(1000 n)), short of `NORECOMPUTE`; under `AUTO_CREATE_STATISTICS`, a column no statistic leads gets an automatic one, `_WA_Sys_<column id>_<object id>` in eight-digit hex, `auto_created` and `auto_drop` set.
The modification count is the heap's visible inserts and deletes plus each column's updated rows (`HeapTable.ModificationCount`), which `modification_counter` reports.

The histogram has one step per distinct value up to 200, a leading `NULL` step counting the rows whose leading column is NULL; past 200 values, 200 boundaries spread evenly over the sorted values, MIN and MAX always among them, `RANGE_ROWS` / `DISTINCT_RANGE_ROWS` folded from the values between and `AVG_RANGE_ROWS` = `RANGE_ROWS / DISTINCT_RANGE_ROWS` (**1** with no range rows).
Real folds neighbours seen once into one step even below 200: the values 1 to 12 make steps at 1, 3, 5, 7, 9, 11 and 12 (probed 2027-01-01).
The MIN-first, MAX-last envelope is load-bearing for DacFx, whose bacpac-export chunker interpolates boundary parameters between adjacent steps and overflows client-side when the MIN anchor is missing.
A nonclustered index's density vector runs on over the clustered key, unique or not (`a`, then `a, id`), and so does the header's average key length, but for columns the index includes (probed 2027-01-01 against SQL Server 2025).

A build decodes only the statistic's own columns from each row, or the whole row when one of them is computed or a filter reads others (`StoredColumnsAlone`).
Decoding every column, off-row values included, made the automatic statistic on a 1.2-million-row table's `uniqueidentifier` column over half of the first seek's 10 seconds on a 3.7 GB Configured Commerce export (measured 2026-12-07).

A statistic over a computed key evaluates the key over the rows its filter admits as `CREATE` or `UPDATE STATISTICS` builds it, so a row the expression fails on is that error (Msg 8115 for an overflow) — and `CREATE` leaves the statistic created and unbuilt, as real does, the error ending only its statement (probed 2026-10-06 against SQL Server 2025).

Not modeled yet:

- **Step compaction** — real merges adjacent values of similar spread even under 200 distinct values (three values `1, 2, 3` are the steps `1` and `3` on real, three steps here), by its own max-diff algorithm; step placement past 200 values diverges likewise.
  Not chased: the algorithm is real's internal one, which only its output shows.
- **A cached plan's staleness check** — real recompiles a cached plan that isn't trivial once its statistics went stale, and so refreshes them; here the load runs only as a query parses, so a statement the plan cache replays refreshes nothing.
  A trivial plan real keeps as it stands, which the simulator matches: a statement real runs under a prepared plan simple parameterization cached for an earlier text (`Simulation.ReusesCachedParameterizedPlan`) loads, refreshes and creates no statistic, so `where v = 6` after `where v = 2` leaves a stale statistic stale while `… option (recompile)` refreshes it (probed 2026-10-19 against SQL Server 2025).
- **Which predicates load statistics** — real loads none for some statements here that do (probed 2026-10-16 against SQL Server 2025, each a three-row table keyed on `ID`): an `UPDATE` or `DELETE` comparing the key with a local variable (`WHERE ID = @i`, `WHERE ID > @i`), a `SELECT` comparing it with an expression of one (`WHERE ID = @i + 0`), and a statement compiled with its batch before the rows it reads arrived; and with the key's equality settling one row, real creates no automatic statistic for another column the predicate names, where `MAX(V)` over a range of the key creates one there and none here.
- **Automatic statistics through a view column computed from base columns** — `c + 1 AS c1` loads `c` on real and nothing here, as does a predicate on a derived table over a view and a write through a view.
- **A query in a branch the run never takes** — real optimizes every statement of a batch as it compiles it, so `IF 1 = 0 SELECT * FROM t WHERE c = 5` creates the automatic statistic on `c` (probed 2026-10-25 against SQL Server 2025), where the compile walk here parses an untaken branch in skip mode and leaves its statistics to a run that takes it ([`plan-cache.md`](plan-cache.md)).

## `DBCC SHOW_STATISTICS(<table>, <stat>)`

DacFx's `sqlpackage /Action:Export` runs one `dbcc show_statistics(N'[schema].[table]', N'<index-or-stat-name>') with histogram` per table (using the PK / clustered-index statistic name) before bulk-reading it, to chunk the table into extraction ranges.
`TryParseShowStatistics` (`Simulation/Simulation.Dbcc.cs`) peeks past `DBCC`, restoring the cursor on any other subcommand.
Each argument is a string literal whose content is a 1- / 2-part bracketed name (DacFx's form, parsed with the same `ObjectId.TryParseObjectName` seam `OBJECT_ID` uses), a bare dotted / bracketed identifier, or a variable; a number is Msg 2560.
The statement parses mid-batch (DacFx precedes it with a `SELECT TOP 1` probe in the same batch).

The named statistic resolves through [`IndexIdentities()`](#index-id-allocation) and the standalone statistics, and the result sets come from its snapshot ([The statistics lifecycle](#the-statistics-lifecycle)): `STAT_HEADER` (one row, every value NULL but the name for a statistic never built), `DENSITY_VECTOR` and `HISTOGRAM`, in that fixed order, all three without a `WITH`.
The histogram is the probe-confirmed 5 columns: `RANGE_HI_KEY` (typed as the **leading key column's own type** — `int` for an int PK, `datetime2` / `nvarchar` for those keys, reaching real SqlClient through the standard TDS codecs), `RANGE_ROWS` `real`, `EQ_ROWS` `real`, `DISTINCT_RANGE_ROWS` `bigint`, `AVG_RANGE_ROWS` `real`.
Errors mirror real: unresolvable table → Msg 2501, unknown statistic → Msg 2767, NULL / unparseable argument → Msg 2560, an option it doesn't know → Msg 195 state 4 (all probe-confirmed class/state); one argument → Msg 2583 state 5, and a caller without `SELECT` on the table → Msg 229 then Msg 2557 state 7 naming the table as written, Msg 2528 closing each of these and the Msg 2767 (probed 2026-10-04 against SQL Server 2025).
A statistic whose leading column the caller reads masked is Msg 2557 alone, whatever the options ask for, since its histogram's steps are the column's values; a masked column past the first, or in the statistic's filter, shows no value and is no bar (probed 2026-10-25 against SQL Server 2025) → [`data-masking.md`](data-masking.md#unmask).
Msg 2528 follows the rows, the Msg 2767 and the permission refusals unless `NO_INFOMSGS` joins the options (probed 2026-10-25 for the refusals).
`STATS_STREAM` (the serialized histogram blob SMO's `Statistic.Stream` reads) raises `NotSupportedException` — see [`backlog.md`](backlog.md).

## Index DMVs

`sys.dm_db_index_physical_stats` (its rows the [storage figures](#storage-figures), its argument refusals Msg 2591 / 2561 / 2521 as real's), `sys.dm_db_stats_properties`, `sys.dm_db_stats_histogram` and the compatibility views `sysindexes` / `sysindexkeys` project from the same identities and snapshots (`BuiltInResources.IndexDmvs.cs`, `Selection.IndexDmvs.cs`).
The `sys.dm_db_missing_index_*` family and `sys.dm_db_incremental_stats_properties` exist with real's columns and no rows: the simulator keeps no optimizer suggestions.
A NULL or 0 database names every database, as real's functions read it.

### Usage and operational counters

`sys.dm_db_index_usage_stats` and `sys.dm_db_index_operational_stats` read the counters each table keeps per index (`Storage/IndexUsage.cs`, charged by `IndexUsageAccounting`), which follow what real counts (probed 2026-10-16 against SQL Server 2025):

- **A use of each kind counts once per statement execution** (`StatementContext.CountedIndexUses`), with the time it last happened: a read through a seek is a user seek of the index leading on the seek's columns — the clustered one first, then the narrowest — and any other read a user scan of the base index; a correlated inner re-run per outer row counts one seek.
- **A write updates every index it maintains, whether or not it changes a row**: an `INSERT`'s and `DELETE`'s every index, an `UPDATE`'s base index and each nonclustered index holding a column it sets or testing one in its filter (every one when the clustering key moves), a rolled-back or failed statement included.
- **A filtered index is charged only where the query proves its filter** (`Selection.ChargedIndex`, by the proof an [`INDEX` hint](query-hints.md) takes; probed 2026-12-27): a seek where the predicates bound its leading column, a scan in the table's place where they don't and it holds every column read but those the filter fixes.
  The simulator's own seek asks no filter, so one made by an unproven index's columns is charged to another index the predicates bound, or as the base index's scan real makes.
- **A foreign key's check seeks the referenced key once per statement**, a singleton lookup per row, and a parent's delete or key update seeks the child's index leading on the key's columns or scans the child; an update leaving the key's columns alone checks nothing, so a row an untrusted key let in stays writable.
- **Per row**: an inserted entry is a leaf insert, a deleted one a leaf ghost (a heap's a leaf delete), an entry changed in place a leaf update and one whose key moved a ghost and an insert; an equality probe of a whole unique key is a singleton lookup, every other seek or scan a range scan each time it runs.
- **An index build or `UPDATE STATISTICS` over a table holding rows** scans its base index on the engine's account (`system_scans`, and a range scan); the automatic statistics a query creates or refreshes count nothing, real loading none for a trivial plan.
- A usage row appears with an index's first use, and an operational row exists for every index and partition from its creation, its counts on the first partition; dropping an index drops its counters, while a rebuild keeps them, as real's do.
- A `#temp` table, a table variable and a trigger's pseudo-tables aren't counted.

**Divergences**: the plan real picks decides its counts, and the simulator's access paths aren't real's plans — real scans a narrower covering index for `COUNT(*)`, scans rather than seeks-and-looks-up on a small table, and decorrelates a subquery into a second scan — so `user_lookups` stays 0, and a statement's counts can differ where real's optimizer would have chosen otherwise.
The lock, latch, allocation, page-merge, LOB and row-overflow counters of the operational view read 0.
Ola Hallengren's `IndexOptimize` picks each index's action from the [storage figures](#storage-figures) below.

### Storage figures

`sys.dm_db_index_physical_stats`, `sys.allocation_units`, `sys.dm_db_partition_stats`, `sysindexes`' page columns, `sp_spaceused`, `sp_estimate_data_compression_savings`, the buffer descriptors and the data file's `SpaceUsed` all read one model of the pages real would lay each rowset out on (`Storage/StorageLayout.cs`), computed when a view reads it and kept until the table changes, its records sized by `RealRecordFormat` — the format `RealPageLayout` and `LockPageMap` place locks with.
Probed 2026-10-16 against SQL Server 2025, every figure below compared run for run against the same scripts.

Each rowset — the heap, the clustered index, each nonclustered index, and each partition of a partitioned one — is replayed rather than counted:

- **The rows an index was built over are packed in key order**, every level full, the leaf to its fill factor and the levels above it too under `PAD_INDEX`: a `CREATE INDEX`, an added key constraint, `REBUILD`, `REORGANIZE` and `ALTER TABLE … REBUILD` record the heap position they built at (`HeapTable.LayoutBuilds`), a clustered build marking every index, and `TRUNCATE` forgets it.
- **Every later row is inserted in the order the heap holds it**, splitting pages by real's rules, which the `StorageLayout` XML doc lists; the rows of one multi-row statement go in sorted by the index's key, as real's plan sorts them (`HeapTable.AddInsertGroup`, its history bounded by merging the oldest statements' ranges pairwise).
  This reproduces real's page count and fill for ascending, descending, strided, interleaved and MD5-random singleton orders of up to 20,000 rows and for statements of 20 to 5,000 rows, a nonclustered index grown alongside included.
- **A row an open transaction deleted stays in its place as a ghost** (`ghost_record_count`), and a deleted row whose bytes the simulator's page still holds is inserted in its turn and taken out after the rest, as real's ghost cleanup frees its slot: the page stays, an emptied page leaves the index, a heap keeps it.
- **A heap fills its pages in the order it holds its rows**: an `INSERT … SELECT`'s rows to the brim, a row inserted alone while real's free-space map still offers the page (no more than 95% full); a widened row grows in place while its page has room, else leaves a nine-byte stub and moves to the pages after the rest.

What the views read off the replay:

- **Records**: real's data, nonclustered-leaf and non-leaf formats — the row locator, the uniquifier of a repeated non-unique clustered key, a nullable column's NULL bitmap in a non-leaf record, the first non-leaf record of an insert-grown level keeping no key — and real's placement of long values (`RealRecordFormat.Place`): in the row up to 8,000 bytes while the row fits 8,060, the longest pushed off first, LOB pieces of 8,040 bytes, `large value types out of row` and `text in row` as `sp_tableoption` sets them.
- **Fragmentation**: pages are numbered per level in the order they were allocated, the first root taking the leaf numbering's second number as real's does, so a key-ordered load has one page out of order, a descending one all but one, and a random order nearly all.
- **Fullness**: `avg_page_space_used_in_percent` reads each page's bytes less two over 8,094, as real reckons it (probed 2026-10-17 against SQL Server 2025: 18 15-byte records on one page read 304 / 8,094, 3.756%, and every leaf and non-leaf density probed is such a fraction).
- **Page ids**: each page keeps its place among the extents its rowset reserves, which is what the page-level surfaces number it by — see [`dbcc.md`](dbcc.md#the-page-ids).
- **Allocation**: `data_pages` is the leaf, `used_pages` every page of the unit and its IAM page, `total_pages` the IAM page and the extents reserved — a build's leaf and upper levels in extents of their own, an insert-grown index's sharing theirs, an `INSERT … SELECT` of 25 rows or more into an empty clustered index without LOB columns starting its leaf and root each in an extent of its own.
- **Units**: `IN_ROW_DATA` always, `LOB_DATA` for a rowset with a LOB column and `ROW_OVERFLOW_DATA` for one whose longest record would pass 8,060 bytes, empty or not; `sys.dm_db_index_physical_stats` lists the last two only while they hold pages.
- **Modes**: `DETAILED` every level, `LIMITED` and `SAMPLED` the leaf; `LIMITED` leaves the record figures NULL, and `SAMPLED` reads a heap's fragmentation and fragment size as 0, as real's does.
  A filtered index counts the rows its filter admits, `sys.partitions.rows` included.

**Divergences**:

- **Fragment counts run lower than real's**, whose allocation interleaves the extents of the table's other rowsets and of other tables: an ascending load beside four other tables' made eight fragments on real, two here, and a clustered index grown one row at a time beside its nonclustered index read 99% fragmented on real, 0.7% here.
  Real's default `CREATE INDEX` over 20,000 400-byte keys built in parallel, leaving 1,059 leaf pages where its serial build and the figures here leave 1,053.
- **A few random-order loads differ by a page**: 1,950 rows sorted into a 50-row index took 67 pages on real, 66 here, and an interleaved and an MD5-random load read 96.3% and 97.4% fragmented on real, 98.1% and 98.7% here.
- **The delete order isn't kept**: a deleted row is taken out after every insert, where real's freed slot can take a later row, and one the simulator's page has compacted away is replayed as never inserted; ghosts leave once their transaction ends, where real's cleanup takes some seconds; an update changes a row in place, where real moves one whose key changed.
- **Forwarding starts from the simulator's own first sizes**: 476 of 500 widened rows forwarded here, 482 on real.
- **Reserved extents follow real's allocation history**, which the figures don't keep: in a database that had dropped tables, `INSERT … SELECT` of 21 to 200 rows reserved one extent where 25 had reserved three before, and an index grown alongside its table's load reserved 201 pages on real, 177 here.
- **LOB pages are filled in turn**, where real's free-space map kept a 6,014-byte record off a page three small records had started (two pages on real, one here).
- **An `xml` value's binary size is the simulator's**, so its record differs from real's (23 bytes for `<a/>` where real took 31).
- **`sp_tableoption` applies to every value**, where real moves an existing value only when it is next written.
- **`SAMPLED` reads every page**, where real samples past 10,000.
- **A columnstore index holds no pages**: real reports a clustered one as one `CLUSTERED INDEX` row of no pages — a nonclustered one as three, one per delete buffer — with its segments in a LOB unit (five pages used and 25 reserved for 5,000 rows of two `int`s), where one row and no LOB unit are reported here.
- A `PAGE` or `ROW` compressed rowset reports its uncompressed pages.

## EF Migrations integration

EF Core's SqlServer provider emits `CREATE INDEX` (and `CREATE UNIQUE INDEX` for `HasIndex().IsUnique()`) during `EnsureCreated` and during migrations' `Up()` methods.
With the simulator:

- Index creation parses + emits a `sys.indexes` row — `EnsureCreated`'s introspection (which reads sys.indexes back) sees the expected shape.
- `HasIndex().HasFilter("...")` emits a `WHERE` clause — the predicate is captured and honored for UNIQUE indexes (filter-aware uniqueness).
- Non-UNIQUE indexes are no-ops at the storage layer (no query acceleration), but their presence in `sys.indexes` keeps EF Migrations introspection happy.

## Indexed-view qualifying battery

Real SQL Server accepts *any* view body at CREATE VIEW and applies the qualifying rules at **CREATE INDEX** (probe-confirmed: every shape below creates as a view without complaint and fails only when indexed).
The simulator matches that placement — `Simulation.IndexedViews.cs`'s `EnforceIndexedViewQualifies` runs after the 1939 / 1941 / 1940 gates and re-parses the view's stored body with an `IndexedViewShape` collector installed (`ParserContext.IndexedViewShapeCollector`, the same collector pattern aggregates / windows / sequences use, so the recording sites are null checks on the normal path).

| Shape | Msg | State |
|---|---|---|
| A CTE prefix on the body | 10137 | 1 |
| `DISTINCT` | 10100 | 1 |
| `TOP` / `OFFSET` / `FETCH` | 10101 | 1 |
| LEFT / RIGHT / FULL join | 10113 | 1 |
| `UNION` / `INTERSECT` / `EXCEPT` | 10116 | 1 |
| `AVG` / `MIN` / `MAX` / `STDEV*` / `VAR*` (named in the text) | 10125 | 1 |
| Subquery at any depth | 10127 | 1 |
| `COUNT(*)` | 10136 | 1 |
| `GROUP BY` without `COUNT_BIG(*)` | 10138 | 1 |
| `SUM` over a nullable expression | 8662 | **0** |
| Nondeterministic built-in | 1949 | 1 |
| Self-join | 1947 | 1 |
| A view (rather than a table) in `FROM` | 1937 | 1 |
| `PIVOT` / `UNPIVOT` | 10114 | 1 |
| Derived table | 10109 | 1 |
| Table-valued function | 10129 | 1 |
| `OPENJSON` | 10148 | 1 |
| An `xml` method | 1985 | 1 |
| A table hint | 10140 | 1 |
| An implicit string-to-date conversion in a date function | 10139 | 1 |
| A nondeterministic user function | 1956 | 1 |
| A nondeterministic `CONVERT` | 1963 | 1 |
| `HAVING` | 10121 | 1 |
| `ROLLUP` / `CUBE` / `GROUPING SETS` | 10119 | 1 |
| A window function | 10143 | 1 |
| `APPLY` | 10142 | 1 |
| `*` inside a function (`BINARY_CHECKSUM(*)`) | 10117 | 1 |
| Grouping by a `float` / `real` column | 1962 | 1 |
| A `float` / `real` constant in a `WHERE`, join or `GROUP BY` (not a select-list one) | 1964 | 1 |
| An expression over an aggregate, or beside a `GROUP BY` anything but its expressions and aggregates, a constant included | 8668 | 0 |
| A grouping column the select list leaves out, however either spells it | 8660 | 0 |
| A clustered key column that is no grouping column | 8661 | 0 |

Wording is verbatim, including real's **inconsistent quoting**: 10116 / 10138 / 1949 single-quote the view name where the rest use double quotes, and 8662 alone names the *index* as well as the view and carries State 0.
The view is database-qualified (`db.schema.view`) throughout, and Msg 1949 lower-cases the function name regardless of how it was written.

The rows from Msg 1937 down were added from the 2026-10-04 corpus against SQL Server 2025; gate order (`EnforceIndexedViewQualifies`) is the simulator's own except for Msg 10137, whose precedence is probe-confirmed: a CTE-bearing body reports it ahead of the DISTINCT, subquery and nondeterministic-function rejections it also violates, so the check runs first.
10137 embeds a CTE name, and real names the **first the body declares** — not the one the body's SELECT reads, and even when nothing reads it — so `ParseCteBindings` records the first name it registers into the shape collector.
CTE-bodied views themselves ship; only indexing one is refused → [`ctes.md`](ctes.md#where-a-prefix-may-appear).

Nondeterminism is `ModuleDeterminism.FindNondeterminism`, the walk behind `OBJECTPROPERTY(id, 'IsDeterministic')`, so the battery and the property agree: a seeded `RAND(n)` is deterministic, and the kind it finds — a built-in, an implicit date conversion, a `CONVERT`, a user function — picks the message.
Aggregates outside the disallowed set (`STRING_AGG` and friends) are **left alone** rather than guessed at — an unprobed rejection would be the over-restrictive direction.
`SUM` nullability reuses `Expression.ResultIsNullable`, the same rule that drives result-metadata nullability, with an unresolvable column treated as nullable.

Shapes that keep indexing cleanly: inner-join projections (the form AdventureWorks' two indexed views take), `SUM` + `COUNT_BIG` grouped views over NOT NULL columns, and filtered projections.

## Computed columns as index keys

A **non-persisted** computed column is a legal key for an index, a UNIQUE constraint and statistics — AdventureWorks' `AK_SalesOrderHeader_SalesOrderNumber` is the shape — and real puts two preconditions on it, both of which the simulator applies at every declaration site (`CREATE INDEX`, inline and table-level `UNIQUE` at `CREATE TABLE`, `ALTER TABLE … ADD CONSTRAINT`, `CREATE STATISTICS`):

- **Msg 2729** — the expression must be **deterministic**, off the same walk `OBJECTPROPERTY`'s `IsDeterministic` and PERSISTED's own Msg 4936 use.
- **Msg 2799** — it must be **precise**, meaning no `float` / `real` anywhere in it.
  That reaches past the column's own resolved type: `CAST(f AS int)`, `CAST(SQRT(i) AS int)`, `CONVERT(int, CONVERT(float, i))` and `i + CAST(1.5e0 AS int)` are all imprecise even though each lands on `int`, so the check reads the definition's tokens for an approximate column, an explicit `float` / `real` conversion target, a float-returning built-in and a scientific-notation literal (`ComputedColumnPrecision`).
  `POWER`, `DEGREES` and `RADIANS` compute in `float` whatever they return, so any call of one is imprecise, while `ABS`, `CEILING`, `FLOOR`, `ROUND` and `SIGN` of a string are precise though their result is a `float` (probed 2026-12-30 against SQL Server 2025).
  A **persisted** column skips this one — its value is stored, so nothing is re-evaluated.

Both gates fire for a *non-unique* index and for `CREATE STATISTICS` as readily as for a unique one, and both append real's `Could not create constraint or index. See previous errors.` when the failure arrived through a constraint rather than a bare `CREATE INDEX` — the same suffix Msg 1711 carries when a `PRIMARY KEY` names a non-persisted computed column (which stays refused: a PK needs the value stored and non-nullable).

### A filter may not read a computed column

Real refuses a filtered index whose `WHERE` names a computed column — **persisted or not** — with **Msg 10609**, naming the index, the table two-part and the offending column.
Deciding a row's membership means evaluating the predicate, and real won't key an index's contents on a value it re-derives.

The simulator accepted one, which was the over-permissive direction and quietly wrong with it: filter evaluation reads the column out of a decoded row, where a *non-persisted* computed slot is NULL, so every such row fell outside the filter.
The gate sits after the `IGNORE_DUP_KEY`-on-a-filtered-index refusal and ahead of the duplicate-index-name check, which is real's own order (probe-confirmed both ways).

### How the key is read

Those two gates are what make the key well defined: the value is then a reproducible function of the row's stored columns, so it can be evaluated per row rather than stored.
The enforcement paths carry a **full ordinal** beside each key column's storage ordinal (`Index.KeyFullOrdinals`, `KeyConstraint.FullOrdinals`) — a non-persisted computed column's storage entry is `-1` — and read such a key off an evaluated full row instead of out of row bytes.
NULLs collide as they do for a stored key, and Msg 2601 / 2627 / 1505 quote the computed value.

The existing-row side can't use the per-`Heap` seek cache, which indexes stored bytes.
So it scans **once per statement** into a hash set of key tuples (`StatementContext.ComputedUniqueKeys`), and each row the statement admits is added as it goes — which is what makes the rows of one multi-row INSERT collide with each other, and keeps a K-row statement at one scan rather than K.
Measured on AdventureWorks' 31 465-row `Sales.SalesOrderHeader`: inserting 10 rows and inserting 200 cost the same, where the per-row scan they replace would have been 20× apart.
The UPDATE path builds the same set once per statement, excluding the rows it is itself rewriting, and compares those against each other separately; a row whose computed key stands still skips its own check exactly as a stored key does.

## Clustered scan order

A scan of a table with a clustered index reads its rows in key order, as real's clustered index scan does, so a query with no ORDER BY, the rows a `TOP` without one keeps (EF Core's `First()`), and the rows an UPDATE / DELETE walks follow the key rather than write order (probed 2026-09-26 against SQL Server 2025; `ClusteredScan`).
The heap stays in write order, so a scan of a clustered table follows the seek cache's order of the key instead — except when heap order already *is* key order, the common case of a key assigned in insertion order, which the cache entry tracks incrementally (`CacheEntry.HeapOrdered`: an append past the last address with a key no lower than any live one keeps it, anything else clears it, and a full ordered walk that finds the addresses ascending restores it), so those scans keep the sequential walk and its cost (measured: a full scan of WWI `Sales.OrderLines` doubled on the ordered walk and is unchanged with the flag).
A heap that has drifted from key order keeps the walk's addresses and their keys on the cache entry until a write moves a key (`CacheEntry.KeyedOrder`), shared by every scan in between, and a scan that changes them (placing another session's in-flight deletes) copies them first.
Measured 2026-10-17 (Release, alternating builds, load average 15–21): `SELECT TOP (10)` over 3,000 rows written out of key order went from ~200 µs and 140 KB to 5–12 µs and 11 KB, and a procedure hashing a three-row table variable against those rows from 710–870 µs to 500–580 µs.
Where the entry would have to be rebuilt from a scan — after a write the journal couldn't keep, a bulk `DELETE` or a rollback of one — the scan asks the heap's order of one pass over its keys instead (`HeapSeekCache.ReadsInKeyOrder`), remembered until the next write, and builds the entry only where a key is out of order: a rebuild puts every key into an index a scan reading in heap order never uses, which a test deleting a table's rows and rolling back paid on every statement.
With the per-transaction map of deleted rows' images taking one lock stripe and asking `IsEmpty` where every row a rollback let go enumerated it, deleting all 5,000 rows of a two-column table and rolling back went from 8.0 ms to 6.1 ms (`main`: 3.0 ms; Release, measured 2026-10-24), the rest being that map, which a uniqueness check or locking scan of another session waits on, and the row locks.
A key an entry can't serve — a nullable or a descending column — sorts every row's key once per heap generation instead, NULLs first under an ascending column and last under a descending one.
A heap keeps write order, as real's allocation-order scan does.
A SNAPSHOT / RCSI read follows the key as well (probed 2026-12-28 against SQL Server 2025, `tools/concurrency`, `versioned-scan-order`): it takes the same order, each row as its version reads, and the rows it sees under another key than they stand at, or that are gone since, come where that key goes (`BatchContext.SnapshotRowsInKeyOrder`).
EF Core turns `READ_COMMITTED_SNAPSHOT` on in every database it creates, so its queries without an ORDER BY read so.

### An index that covers the query

Real scans a nonclustered index that holds every column a query reads in place of the table, so `SELECT id FROM t` over `CREATE INDEX ix ON t (a)` reads in `a`'s order, and `SELECT *` does once the index includes every other column.
It takes any such index over the table, however wide; among several the one of fewest pages, and of those the one of the highest index id (probed 2026-12-26 against SQL Server 2025, over tables of 5 to 1,000 rows with up to three indexes: 1,152 of 1,152 orders the same).
One a conjunct bounds the leading column of goes ahead of the rest, while a range of the clustered key is sought.

The rows come by the whole of that index: each key column up or down as the index has it, NULLs first in one that runs up, and then the clustered key, or the RID on a heap.
Rows written in key order hide most of that, since nothing then tells the clustered key from the order they were written in, so a probe or a test of it shuffles its inserts (`IndexScanOrderTests`).
An ORDER BY, a window or a GROUP BY an index serves reads the same way, backward where the index runs against it, so `ORDER BY a` over `(a, b DESC)` leaves ties by `b` descending.
Groups come with their keys ascending whichever way the index runs, and one that runs both ways over the grouped columns is no use to them: they are sorted for.
`INDEX(name)` reads in that index's order whether or not it covers, `INDEX(0)` and `INDEX(1)` in the table's, and `FORCESCAN` leaves the choice as it was (all probed 2026-12-26 against SQL Server 2025).

`Selection.InScannedIndexOrder` and `TryScanIndexInOrder` do this through the walk an ordered read takes (`KeyOrderScan`), over a seek cache entry that holds the whole index, directions and NULLs with it (`CacheEntry.Directions`).
So it is lazy, reads on beside writers as real's scan does, and costs a `TOP (1)` a search rather than a sort.
Such an entry is built once and then follows the writes; it serves no seek.

Not modeled yet, most of them reading in the clustered key's order:

- A table of more than 20,000 rows, for which building the entry would cost more than most reads of it.
- A sort over a view, or over a derived table or CTE with a WHERE, whose ties real leaves as the index beneath has them: the body reads an index of its own choosing, and the sort's [own rule](query.md#rows-an-order-by-ties) places its ties.
- The tables of a join, whose order follows the join real picks, and KEYSET and DYNAMIC cursors.
- A table variable, a SERIALIZABLE or `PAGLOCK` read, a read under a security policy's filter, the target of an UPDATE or DELETE, and a SNAPSHOT or RCSI read while a row of the table has versions.
- An index keyed on a computed column that isn't persisted, and one a filter covers the query with.
- An index named by `OPTION (TABLE HINT(…))`.

## Seek row order

A seek with no ORDER BY reads its rows in the order of the index it seeks: by the index key, then by the row locator — the clustered key on a clustered table, the RID on a heap — and an IN list's values (constants or variables alike) in ascending order (probed 2026-10-10 against SQL Server 2025; `SeekRowOrderTests`).
That order holds whatever placed the rows: written out of key order, moved into the key by an UPDATE, or put back by a rolled-back DELETE.
Three pieces reproduce it:

- **An entry keeps the rows of one key by address**, wherever a write puts one — a rollback's restored row, an UPDATE moving a row into the key — which is real's locator order on a heap and on a clustered table whose heap follows its key.
- **A shorter probe reads by the rest of the key**, in whose order the entry holds the keys it begins, and a seek asks for an entry as wide as the index it chose (`ResolveEntry`'s `widenTo`), so `WHERE a = 1` over `ix(a, b)` reads by `b`.
  An entry already wider along another index sharing the lead column is left alone rather than rebuilt in turns; which of two such indexes real reads is the optimizer's choice anyway.
- **A clustered table whose heap has drifted from its key sorts** (`ClusteredScan.OrderSeekCandidates`): a nonclustered seek's candidates there sort by the index key, then the clustered key, then the uniquifier; the clustered entry's `HeapOrdered` flag says when the sort is needed, so a key assigned in insertion order never sorts.
  The flag errs toward false after a rollback until the next ordered walk restores it, which costs those seeks a sort, never their order.
  It is read off an entry already built, or one built for candidates making up a sixteenth of the table or more; fewer candidates sort instead (`ClusteredScan.HeapFollowsKey`), since after an import or a restore, which seek no key while loading rows, the entry would otherwise be built for the first seek of a few rows — on a 3.7 GB export, a 1.2-million-row table's whole entry, about 240 MB, to order three (measured 2026-12-07).
  The candidates sorted that way are counted, and the entry is built once they come to the table's rows, sorting a row costing about what building the entry costs per row.
  Without the count, a seek repeated over a table nothing else seeks by its clustered key sorted every time: 10,000 rows of a restored 200,000-row table read in 6.0 ms, where the flag reads them in 2.0 (Release, measured 2026-12-23).

A SNAPSHOT / RCSI seek returns the rows whose key has changed since its snapshot, or that are gone, after the rest, where real has them at their version's key.
Which index real reads is the optimizer's, and these orders are only real's when the simulator's choice (a whole unique key, else the longest equality prefix, keys before indexes, unless another index leaves far fewer rows) is real's too.
The main shape where it isn't is an index that doesn't cover the read, below.
Nor is a heap's RID placement modeled: after a DELETE then INSERT in one transaction real's insert took the deleted row's RID, where the simulator's lands at the heap's end.

### An index that doesn't cover the read

Real seeks a nonclustered index alone only when its leaf carries every column the query reads: its key and `INCLUDE` columns, and the clustered key it locates rows by.
Over any other index it weighs looking each row up against scanning the table, and scans unless it expects very few rows, so the rows come back in the scan's order.
Over Northwind's 20-page `Orders`, a `LIKE` prefix, a comparison range or an `IN` list on `CustomerID` selecting `OrderDate` read in `OrderID` order from 13 matching rows up, and in the index's order from 4 down.
Over a one-page table, every one of them read in the scan's order (probed 2026-10-25 against SQL Server 2025).

A range seek, whether a comparison or a [`LIKE` prefix](#like-prefix-seeks), follows the scan side of that.
When no index leading on its column covers the read, its candidates sort into the scan's order (`ClusteredScan.OrderAsScanned`): the clustered key's, or address order on a heap.
When one does, the seek reads that index's order (`CoveringRangeKey`), even where another index leading on the column was the first the seek found.
The covering is judged on what the query reads once its readers have narrowed it, so a derived table's column its reader never reads doesn't count: `SELECT id FROM (SELECT id, d FROM o WHERE c LIKE 'F%') x` reads `ix(c)`'s order, as real's does.
Those reads reach the seek as the base-table source's `FromSource.ReadColumns`, gathered with the select-list demand.

Not modeled yet:

- **Real's tipping point.** A range real expects few rows from reads in the index's order there and in the scan's order here.
- **Rows sharing a clustered key.** Real reads them in the order they came to the key, one whose key was assigned, or that was put back or inserted into freed room, last (probed 2026-12-25 against SQL Server 2025, by a scan, by a seek of the key and through another index).
  A scan and a seek of the key here go by their addresses, and only a seek through another index puts a re-keyed one last (`Heap.Uniquifiers`).
  Built once for scans too, it made each go through every row's key and cost a `TOP (1)` of 200,000 rows 7 ms for 0.005 ms, and an insert had to draw a uniquifier as well.
  `LIKE 'SP%'` over `Orders` is one: real's string-summary estimate was 1.6 rows where 13 matched, so it seeked, while `GR%`, also matching 13, was estimated at 16 and scanned.
- **A hint naming an index the WHERE doesn't seek.** Real scans that index, and waits on its entries of rows another session deleted; here the read seeks the table by its WHERE (probed 2026-12-26 against SQL Server 2025).
- **`FORCESCAN` and `INDEX(0)` in a join or under `SERIALIZABLE`.** Real scans the table there too, and waits on any row held in it (probed 2026-12-26 against SQL Server 2025); here a joined table's narrow range and a `SERIALIZABLE` read keep their seek.
- **A count of a column never NULL.** Real counts rows for `COUNT(w)` over a `NOT NULL` `w`, so an index without `w` covers it (probed 2026-12-26 against SQL Server 2025); here `w` is a column the query reads.
- **Equality and `IN` seeks.** These keep the index's order whatever the query reads, so `IN (5, 1)` over a one-page table reads ids 9, 2 here and 2, 9 on real.
  A heap's `SELECT * … WHERE a IN (3, 1)` likewise reads in index order here where real reads by RID.

## Columnstore indexes

`CREATE [CLUSTERED | NONCLUSTERED] COLUMNSTORE INDEX`, standalone or inline in `CREATE TABLE`, is catalog metadata like every other index: it stores nothing, never seeks, and a clustered one leaves the heap in write order and scans unordered (`Simulation.CreateColumnstoreIndex.cs`).
What real reports is modeled — types 5 / 6, every column listed as included with no key ordinal (a clustered one covering every column the table has or later gains), the `ORDER` ordinals, `compression_delay`, `COLUMNSTORE` / `COLUMNSTORE_ARCHIVE` in `sys.partitions` — and so is what real refuses creating, rebuilding or setting one: the factories in `SimulatedSqlException.ColumnstoreErrors.cs` carry the numbers (probed 2026-09-26 against SQL Server 2025).
The option rules follow the target, so an `ALTER INDEX` resolves its index before reading its `WITH` / `SET` list.

## Fidelity gaps

- **A `CREATE INDEX` with no key list** is Msg 35336 here as there, but real's parser then reads on and reports the syntax error it meets past the table name too — `ON t x (a)` adds Msg 102 near '(' (probed 2026-10-21 against SQL Server 2025).
- **Columnstore storage views**: `sys.column_store_segments`, `sys.column_store_dictionaries` and `sys.column_store_row_groups` carry real's shapes and no rows — what real returns over a database holding no compressed row group — and reading `column_store_row_groups` sends the Msg 8625 real's join-hinted definition earns (probed 2026-10-06 against SQL Server 2025).
  Over a columnstore index real's rows describe its own compression (`size_in_bytes`, encodings, dictionary ids, hobt ids — a two-row index already reports one segment per column, `state_description` `COMPRESSED`), which a heap of ordinary rows has no counterpart for: not chased.
  `sys.dm_db_column_store_row_group_physical_stats` lists nothing on the same terms.
  A `vector` or `json` column rides a clustered columnstore index as its other columns do, and is refused as a rowstore or statistics key — see [`vector.md`](vector.md), [`json-type.md`](json-type.md).

- **`filter_definition` edge cases**: a predicate the simulator accepts but can't render canonically reports `filter_definition` NULL with `has_filter` still set; the shapes real accepts render as real's (see [Filtered-index `filter_definition`](#filtered-index-filter_definition)).
- **CLUSTERED keyword drives allocation and scan order, not storage**: `CREATE CLUSTERED INDEX` (and a clustered PK / `UNIQUE CLUSTERED` constraint) correctly reports `index_id = 1` / `type_desc = CLUSTERED` and suppresses the HEAP row (see [Index-id allocation](#index-id-allocation)), and a scan follows its key (see [Clustered scan order](#clustered-scan-order)), but the heap underneath stays in write order.
  A clustered index keyed on a non-persisted computed column leaves the scan in write order, where real follows the computed key, and dropping a clustered index leaves the heap in write order, where real's rebuilt heap keeps an order of its own: the key's for a lone clustered index, but ascending under a descending key a nonclustered key beside it rebuilds with (probed 2026-10-05 and 2026-10-06 against SQL Server 2025).
  Not chased: both follow the rows' physical placement, which the simulator's write-order heap doesn't keep.
- *(the one-clustered-per-table rule now covers every path — see [One clustered index per table](#grammar). The constraint paths raise **Msg 1902 State 3** naming the existing clustered index, except an all-inline CREATE TABLE pair, which real gives its own **Msg 8112** since neither entry exists yet to name; the multiple-PRIMARY-KEY check (Msg 8110) outranks both.)*
- **A memory-optimized table's range key or index with `BUCKET_COUNT`** is Msg 10790 alone, where real's parser carries on to a Msg 319 at the table's own `WITH (MEMORY_OPTIMIZED = ON)` (probed 2026-10-07 against SQL Server 2025).
- **`IGNORE_DUP_KEY` messages and `OUTPUT`** — an insert that ignores duplicates and returns `OUTPUT` rows sends Msg 3604 ahead of the rows, where real sends it after them.
- **DROP INDEX comma list not atomic**: each entry resolves independently.
  Real SQL Server rolls back all on any failure.
- **Indexed-view battery gate order**: each rejection below was probed in isolation, so real's precedence when one view violates several at once isn't pinned — a body with both DISTINCT and TOP may name the other one on real.
  The simulator's order is fixed and documented in `Simulation.IndexedViews.cs`.
- **Columnstore and statistics on an indexed view**: real builds a nonclustered columnstore index or a statistic over a view with a unique clustered index, which raises `NotSupportedException` here (probed 2026-10-04 against SQL Server 2025).
  Without one both are refused with **Msg 1940** naming the view as written — state 1 `Cannot create statistics on view …`, state 2 `Cannot create index on view …`, schema bound or not — and a clustered columnstore index on any view is **Msg 35305** (probed 2026-10-06).
- **Indexed-view `sys.partitions` row**: real reports a `sys.partitions` / `sys.dm_db_partition_stats` row for a view index carrying the materialized row count; the simulator (which never materializes) omits view indexes from those page-count views.
  The same count reads through `OBJECTPROPERTYEX(…, 'Cardinality')`, NULL here, and `sp_spaceused`, which reports NULL rows and no pages here (probed 2026-10-19 against SQL Server 2025: a two-row indexed view is Cardinality 2, `sys.partitions` index 1 with 2 rows).
  `sys.indexes` / `sys.index_columns` / `sys.stats` are populated.
- **Index hints (`SELECT … WITH (INDEX = name)`)** choose no access path — the read seeks or scans as it would unhinted, and the hint only settles which `FORCESEEK` / `FORCESCAN` plans real would refuse (see [`query-hints.md`](query-hints.md#enforced-rejections)).
