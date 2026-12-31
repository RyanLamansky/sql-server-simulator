# Foreign Keys

`FOREIGN KEY` constraints ship: inline + table-level grammar with optional `[CONSTRAINT name]`, full `ON DELETE` / `ON UPDATE` action set (`NO ACTION` / `CASCADE` / `SET NULL` / `SET DEFAULT`), runtime enforcement on `INSERT` / `UPDATE` / `DELETE` / `MERGE`, cascade chains, `DROP TABLE` protection, and the `sys.foreign_keys` + `sys.foreign_key_columns` catalog surface.
Probe-confirmed against SQL Server 2025.

## Grammar

Two equivalent declaration shapes accepted in `CREATE TABLE`:

```sql
-- Inline (single-column FK on the column being declared):
CREATE TABLE c (
  id      int NOT NULL PRIMARY KEY,
  p_id    int NOT NULL [CONSTRAINT fk_c_to_p] [FOREIGN KEY] REFERENCES p (id) [ON DELETE action] [ON UPDATE action] [NOT FOR REPLICATION]
);

-- Table-level (single or multi-column FK):
CREATE TABLE c (
  id      int NOT NULL PRIMARY KEY,
  ra      int NOT NULL,
  rb      int NOT NULL,
  [CONSTRAINT fk_c_to_p] FOREIGN KEY (ra, rb) REFERENCES p (a, b) [ON DELETE action] [ON UPDATE action] [NOT FOR REPLICATION]
);
```

The referenced column list defaults to the parent table's PRIMARY KEY columns when omitted: `REFERENCES p` ≡ `REFERENCES p(<pk-columns>)`.
`FOREIGN KEY` ahead of the inline form's `REFERENCES` is a noise phrase real accepts and the simulator consumes (`ConsumeOptionalForeignKeyNoisePhrase`); the FK is single-column either way, since the inline form's column is the one being declared.

Action variants:

| Token form | `ReferentialAction` | `sys.foreign_keys.*_referential_action` |
|------------|---------------------|------------------------------------------|
| `NO ACTION` (default) | `NoAction` | 0 |
| `CASCADE` | `Cascade` | 1 |
| `SET NULL` | `SetNull` | 2 |
| `SET DEFAULT` | `SetDefault` | 3 |

`ALTER TABLE … ADD CONSTRAINT … FOREIGN KEY …` + `ALTER TABLE … DROP CONSTRAINT …` ship through the same FK pipeline; see [`alter-table.md`](alter-table.md) for the ALTER-side validation rules, `WITH NOCHECK` plumbing, and atomic multi-drop semantics.

## Storage

`HeapTable` carries two mutable lists:

- `OutgoingForeignKeys` — populated on the child (referring) side as each `CREATE TABLE` finishes.
- `IncomingForeignKeys` — populated on the parent (referenced) side at the same time.

`ForeignKey` itself is in `Storage/ForeignKey.cs`: name, object id, both tables, child + referenced full-ordinal arrays, the two `ReferentialAction` values, and an `IsSystemNamed` flag.
Full ordinals (not storage ordinals) because the enforcement loop materializes whole rows.

The two lists wire up symmetrically during the CREATE pass via `Simulation.ResolveForeignKeys`.
Self-referencing FKs are supported (the parent table is already in its schema dict by the time the FK resolves).

## Validation at CREATE

A column listed twice on either side is **Msg 8136**, and lists of different lengths, each column counted once, **Msg 8139**, both as the batch compiles (`RejectUnusableForeignKeyLists`, probed 2026-12-30 against SQL Server 2025).
Any cascading action from an identity column, `ON DELETE CASCADE` included, is **Msg 1788** (probed 2026-12-30).
With no referenced list, more or fewer columns than the referenced primary key has is **Msg 1774** as the statement runs.

1. **Referenced table must exist** — `MultiPartName` lookup against the live schema dict; missing → Msg 1767 naming the constraint and the table as written, then Msg 1750 (probed 2026-09-25).
2. **Referenced columns must exist** — an unknown one → Msg 1770 naming the column and the referenced table, then Msg 1750.
3. **Referenced column set must form a PRIMARY KEY or UNIQUE** — matched in declared order against `referencedTable.KeyConstraints`, then against its unique indexes: an enabled, unfiltered one stands in for a constraint, `DESC` keys and `INCLUDE` columns allowed (probed 2026-10-02 against SQL Server 2025).
   Mismatch → Msg 1776; an omitted list over a table without a primary key → Msg 1773.
   A key resting on a unique index pins it: `DROP INDEX` on it is Msg 3723 at state 6 (state 4 names a constraint's own index), and `ALTER INDEX … DISABLE` disables and distrusts every key resting on it with a Msg 1992 warning apiece, which a later rebuild doesn't undo.
4. **Each column pair must agree** — another type → Msg 1778 (`numeric` and `decimal` are two types, an alias type is its base), the same type at another length, precision or scale → Msg 1753, another collation → Msg 1757, each then Msg 1750.
5. **Cascade-cycle / multiple-path check** — see below. → Msg 1785, then Msg 1750.
6. **The referencing columns can take the action** — `SET NULL` over a NOT NULL one is Msg 1761 then Msg 1750 (probed 2026-10-01); `SET DEFAULT`'s Msg 1762 is below.

Ahead of resolving the referenced table, a three-part name naming another database is **Msg 1763** and a permanent table's reference to a temporary one **Msg 1766** (named by the constraint or its first column), each then Msg 1750, and a referenced column list of another length than the referencing one **Msg 8139** alone (probed 2026-10-01 against SQL Server 2025).

The validation runs across the full pending FK list *before* mutating either table's `OutgoingForeignKeys` / `IncomingForeignKeys`.
The referenced table is redefined too: a `CREATE TABLE` or `ALTER TABLE` making the key takes its Sch-M, waiting out its writers, and holds it to the transaction's end (probed 2026-12-26 against SQL Server 2025).
A failure unwinds the partial `CREATE TABLE` by removing the new table from its dict.

Messages 1767, 1770, 1773, 1776, 1778, 1753 and 1757 end the batch and roll the transaction back, from `CREATE TABLE` as from `ALTER TABLE … ADD`; caught by `TRY`, they doom it (`XACT_STATE()` -1, `ERROR_NUMBER()` 1750) (probed 2026-09-28 against SQL Server 2025).

A **temporary table** takes no foreign key: each one it declares, or `ALTER TABLE` adds, is skipped unresolved with the class-0 **Msg 1756** naming the table (`Skipping FOREIGN KEY constraint '#t' definition for temporary table. …`), and its child rows are never checked.

### The Msg 1785 rule

The cascade graph runs **parent → child**: deleting (or updating the key of) a parent row fires the action on the matching child rows.
Two properties of an edge matter, and they are not the same property:

- an edge **reaches** its child when its action for that operation isn't NO_ACTION, but
- only **CASCADE propagates** — SET NULL and SET DEFAULT write the child row rather than deleting it, so nothing fires from that child in turn.

One operation on one root table then has to land on each table at most once.
A second arrival is the "multiple cascade paths" half of the message; an arrival back at the root is the "cycles" half, a self-reference being the one-edge case.
Delete and update are analysed as separate trees, since a constraint can cascade on one and not the other, and roots are restricted to the tables that can reach the new FK's child — the graph was valid before this edge, so any new violation has to run through it (`CascadeWouldFormCycleOrDuplicate` in `Simulation.Create.cs`).

The propagation distinction is the whole boundary, and both halves of the rule turn on it — probed against SQL Server 2025 over independently-built graphs, since a shared one lets an earlier rejection change what the next case is even asking:

| Graph (edges written child → parent) | Verdict |
|---|---|
| `B→A` SET NULL, `C→B` CASCADE, `C→A` CASCADE | **accepted** — the SET NULL stops, so C is reached once |
| `B→A` CASCADE, `C→B` CASCADE, `C→A` CASCADE | Msg 1785 — deleting A reaches C twice |
| `B→A` CASCADE, `C→B` SET NULL, `C→A` CASCADE | Msg 1785 — the second arrival counts whatever its action |
| `B→A` CASCADE, `C→B` CASCADE (chain, no second path) | **accepted** |
| `C→A` CASCADE, `C→B` CASCADE (two independent roots) | **accepted** |
| `X→Y` SET NULL, `Y→X` SET NULL (loop, nothing propagates) | **accepted** |
| `X→Y` CASCADE, `Y→X` SET NULL (loop, the delete travels) | Msg 1785 |
| `A→A` CASCADE (self-reference) | Msg 1785 |

Both accepted loop-ish shapes turn up in production schemas — a lookup table whose rows a child cascades from while a third table nulls its reference to it, and a pair of tables each holding an optional reference to the other.
Treating every non-NO_ACTION edge as propagating rejects both, which is how the check read before it was probed.

## Enforcement

### Child side (INSERT / UPDATE / MERGE-INSERT / MERGE-UPDATE)

Once a row is written, `EnforceOutgoingForeignKeys` walks `table.OutgoingForeignKeys`.
The row lands first, as real's does, and a parent's delete or key change lands before its children are looked for: of two sessions doing one each, either the child's check waits for the parent's writer or the parent's finds the child (probed 2026-12-25 against SQL Server 2025, a dirty read seeing the child while its check waits).
Checked ahead of the write, a child held up by any lock, a SERIALIZABLE reader's range or another session's U, landed after its parent had gone and stayed an orphan.
The two waiting for each other is a deadlock, on real too.

For each FK:

- A NULL in any child FK column **skips the check** (probe-confirmed — applies to partial NULL in composite FKs too).
- A non-NULL tuple that doesn't match any row of the parent on the FK's referenced columns → Msg 547 with the FK name and the parent's qualified table reference.
  Single-column FK appends `, column 'X'`; composite FK omits the column phrase.
  Self-referencing FK substitutes `FOREIGN KEY SAME TABLE` for `FOREIGN KEY`.
- An INSERT checks a **self-referencing** FK once all its rows are written, and a MERGE every FK, so a row may reference itself or another row of the same statement (`INSERT t VALUES (1, 1)`, probed 2026-10-01 against SQL Server 2025; the MERGE EF Core batches inserts into, probed 2026-10-02).

`ReferencedRowExists` **seeks** the parent rather than scanning it: the referenced columns are always a PK/UNIQUE key, so it probes the parent's per-`Heap` [`HeapSeekCache`](indexes.md) on those columns (the parent's own index, incrementally maintained) and verifies each candidate against live bytes — there's no residual WHERE to discard the cache's stale-entry false-positives, so the verify is mandatory.
Bulk child inserts against a large parent drop from O(children × parent) to one parent-index build plus O(1) per insert (measured ~67× faster for 2 000 inserts against a 20 000-row parent, and the ratio grows with parent size).
The full→storage ordinal map is `HeapTable.StorageOrdinals[fullOrdinal]`.
Every column an FK can legally name is stored — a PERSISTED computed column has a storage slot and a non-persisted one is rejected at declaration (see [Computed columns in a foreign key](#computed-columns-in-a-foreign-key)) — so the seek path always applies and the scan fallback beside it is a guard on the storage layout rather than a live branch.

### Parent side (DELETE / UPDATE / MERGE-DELETE / MERGE-UPDATE)

**The enforcement reads each written row's decoded old values, so every DELETE and UPDATE walk has to decide it needs them.**
The walks — plain, aliased, joined, through a view — each decode a full old row only when something reads it, and `CommitDelete` / `CommitUpdate` skip a row whose image is null, so a walk that left out the incoming-FK term disabled **every** referential action for its form silently: no Msg 547, no CASCADE, no SET NULL, orphaned children rather than a failure.
The aliased DELETE and the joined UPDATE each shipped that way, which is why every walk asks one predicate (`DeleteNeedsOldRows` / `UpdateNeedsOldRows`) and `ForeignKeyTests` pins every spelling by the resulting row counts, not just the error.

**Msg 547 names the table's own database**, like Msg 515 — not the simulator's default database name.

**Which constraint is named when several conflict**: the first in `table.IncomingForeignKeys`, i.e. creation order, matching real's own first-by-object-id choice.
Two databases built from one model by different tools can order their FKs differently, so the *name* in the message can differ between them even though both picked "first" correctly.

After parent-side mutations, `EnforceIncomingForeignKeysOnDelete` (for DELETE) and `EnforceIncomingFkOnUpdate` (for UPDATE) walk `table.IncomingForeignKeys`.
For each FK:

- **UPDATE-side filter**: rows whose referenced-column tuple didn't change are skipped (a non-PK update on the parent is a no-op for the FK).
- For each parent row whose values were affected, find the child rows whose FK tuple matches the parent's old value via `MatchChildRowsToParents`: it **seeks** the child's `HeapSeekCache` on the FK columns once per affected parent key (verifying each candidate against live bytes, de-duplicating by address), falling back to a single full child scan only when an FK column isn't stored.
  Unlike real SQL Server — where an un-indexed FK child column forces a table scan on every parent delete (the classic "always index your FKs" pitfall) — the simulator builds the FK-column index on first touch and amortizes it, so cascades stay fast regardless of declared indexes (a performance divergence, not an observable-behavior one; the result set is identical).
- If matches exist, dispatch on the FK's `DeleteAction` (for DELETE) or `UpdateAction` (for UPDATE):

| Action | Behavior |
|--------|----------|
| `NO ACTION` | Raise Msg 547 with `REFERENCE constraint` wording, naming the child table + column — checked once every cascade the statement sets off has run, so a child another path of the same cascade deleted no longer counts (a country cascading to both an eagle and a kiwi that references the eagle deletes cleanly whichever the cascade reaches first, probed 2026-10-02 against SQL Server 2025). |
| `CASCADE` (DELETE) | Recursively delete the matching child rows (themselves potentially parents — recursion guarded by `MaxCascadeDepth = 32`). |
| `CASCADE` (UPDATE) | Rewrite each child row's FK columns to the parent's new value. |
| `SET NULL` | Rewrite each child row's FK columns to NULL. |
| `SET DEFAULT` | Rewrite each child row's FK columns to each column's `DEFAULT` expression (NULL if no default); a default no parent row carries fails the parent's statement with the child-side Msg 547 (`The DELETE statement conflicted with the FOREIGN KEY constraint …`, probed 2026-10-01). |

**Real's lookups take more locks than these** (probed 2026-12-25 against SQL Server 2025), so sessions that wait or deadlock there can pass each other here, with the same rows left in the end:
- a cascade reads its children under `RangeS-U`, kept to the transaction's end whatever its isolation level, where this one waits for a child's writer and locks the children it finds;
- a parent's delete without an index on the child's column reads every child, waiting for writers of children it has nothing to do with, where this one's seek meets only its own.

Statement-level atomicity continues to apply: a Msg 547 raised mid-cascade unwinds via the undo log, leaving the entire statement's mutations reverted.
Cascade chains recurse up to `MaxCascadeDepth` (32) and then raise `NotSupportedException`.

**An action writes its child rows as a DELETE or UPDATE of them does** (`Simulation.DeleteRowAt` / `RewriteRowAt`, probed 2026-10-01 against SQL Server 2025): under each row's X with its pre-image noted, its version captured for a SNAPSHOT or RCSI reader — who reads the children as they were through the cascade's commit — and a system-versioned child's old row written to its history, the rewritten row's period starting at the statement's time.
Every child row is held in X and read again before the first is written (`HoldChildRowsOfParents`): the session its lock was waited for may have deleted the row or given it another parent, and it is then left alone, or written its other columns, which stay.
Writing the rows as first matched deleted one twice, and the rollback of the second delete brought back a row whose bytes the first had given away, after which every read of the table failed; `Heap` asserts in debug builds that no write reaches a row that is gone.
A SNAPSHOT transaction whose cascade meets a child another transaction changed since its snapshot raises Msg 3960 naming the child table.
So does either side's check that meets a key written since the snapshot (`SnapshotKeyCheck`, probed 2026-12-25 against SQL Server 2025): a row that came to the key or left it, or one there all along whose entry in the index the check reads has changed.
That entry is the whole row where the key is clustered or a child's column has no index, and otherwise the index's columns and the clustered key, so a change to another column is no conflict.
A parent's delete that meets an unchanged child first is Msg 547 all the same.
The writes once skipped the version store, so a snapshot read the cascade's effect while it was still in flight, and a delete cascade took no row X at all.

**A rewrite is judged as an UPDATE of the child** (probed 2026-10-04 against SQL Server 2025): the rewritten rows take a new rowversion, ROW START and computed columns (`StampUpdatedRow`, the step every UPDATE-shaped write shares), the child's CHECK constraints refuse naming the parent's statement (`The DELETE statement conflicted with the CHECK constraint …` under a SET NULL), and its keys and indexed views judge the rewritten rows as one set before any lands (Msg 2627 for two children a SET NULL leaves with the same key).

## A referential action fires the child's triggers

A cascade is part of the firing statement, not nested work under it, and the child table's AFTER triggers fire accordingly (probe-confirmed against SQL Server 2025):

- `ON DELETE CASCADE` fires the child's **AFTER DELETE** trigger; `ON DELETE SET NULL` / `SET DEFAULT` and `ON UPDATE CASCADE` are UPDATEs on the child and fire its **AFTER UPDATE** trigger with both images.
- All of one table's cascaded rows arrive in a **single invocation**, the way an ordinary multi-row DML delivers them.
- `TRIGGER_NESTLEVEL()` reads the statement's own level — **1** under a top-level DELETE, not 2 — because the cascade isn't nested under the parent's trigger.
- They fire once every cascade and every check after them is done, so each trigger sees all the tables as the statement leaves them, and a statement a `NO ACTION` key refuses fires none (probed 2026-12-29).
- Order is the reverse of the one the cascades reach the tables in, keys in creation order and each child's own cascades right after it: with `c` and then `d` referencing the table named and `g` referencing `c`, it is `d`, `g`, `c`, then the named table's own (probed 2026-12-29).
- None fires for a statement whose `OUTPUT` goes to the client, which a trigger on the table named itself would refuse (Msg 334); with `OUTPUT … INTO` alone they do (probed 2026-12-29).
- A `MERGE` that deletes some parents and updates others fires a child's UPDATE triggers and then its DELETE triggers, each once over all of that action's rows, `@@ROWCOUNT` counting both (probed 2026-12-29).
- `@@ROWCOUNT` inside the child's trigger is the **cascaded child** row count, while the statement's own `@@ROWCOUNT` as the client sees it stays the parent's — so the caller's value is saved and put back around the fire.
- The `deleted` / `inserted` images carry computed columns evaluated, persisted or not.

Each cascade notes what it wrote before it goes on from the child (`NoteCascade`), and `FireCascadeTriggers` (`Simulation.ForeignKeys.cs`) runs the notes backwards as the statement's own triggers are about to fire.

**The rewrite recomputes the child's computed columns.** A cascade moves the FK columns, so anything computed from them moves with them — without that a PERSISTED computed column keeps its pre-cascade value on disk, which is visible in a plain `SELECT` and not only through a trigger.

**A `CASCADE` and an INSTEAD OF trigger over the same verb are mutually exclusive.** The cascade writes the child rows itself, which is exactly what an INSTEAD OF trigger exists to intercept, so real refuses the combination from whichever side arrives second:

- **Msg 2113** — `CREATE TRIGGER … INSTEAD OF DELETE | UPDATE` on a table already carrying a `CASCADE` on that verb, naming the table two-part. (Real's wording carries a doubled space in "This is  because"; the simulator reproduces it.)
- **Msg 1787** — such a `CASCADE` declared on a table already carrying that trigger, naming the table unqualified and closing with `Could not create constraint or index. See previous errors.`

The pairing is **action-matched and `CASCADE`-only**, which is narrower than the message's wording suggests — probed one cell at a time:

| trigger | FK action | |
|---|---|---|
| `INSTEAD OF DELETE` | `ON DELETE CASCADE` | refused |
| `INSTEAD OF UPDATE` | `ON UPDATE CASCADE` | refused |
| `INSTEAD OF DELETE` | `ON DELETE SET NULL` / `SET DEFAULT` | allowed |
| `INSTEAD OF DELETE` | `ON UPDATE CASCADE` | allowed |
| `INSTEAD OF UPDATE` | `ON DELETE CASCADE` | allowed |
| `INSTEAD OF INSERT` | any | allowed |

Insite.Commerce is the shipping proof of the `SET NULL` row: it carries `Brand_Instead_Of_Delete` beside `FK_Brand_Vendor ON DELETE SET NULL`, and a gate keyed on "any non-NO_ACTION action" refuses a database real accepts.

## Computed columns in a foreign key

CHECK constraints over computed columns follow the same 8183-vs-1764 split — see [`constraints.md`](constraints.md#computed-columns-in-a-check-constraint).

A **PERSISTED** computed column is a legal referencing column, in all three declaration forms — the inline column tail (`cc AS base + 1 PERSISTED [CONSTRAINT n] [FOREIGN KEY] REFERENCES p(id)`), the table-level list, and `ALTER TABLE … ADD CONSTRAINT`.
It has a storage slot, so enforcement reads its stored value like any other column and takes the same seek path: an INSERT or an UPDATE of the columns the expression reads re-evaluates it and raises Msg 547 against the parent (the UPDATE need never name the FK column), a NO ACTION parent DELETE raises Msg 547 naming the computed column, and `ON DELETE CASCADE` removes the whole child row.

It is also a legal *referenced* column when it carries the PRIMARY KEY / UNIQUE the FK needs — the parent-side seek probes its stored value, and Msg 547 names it.

A **non-persisted** computed column is rejected at declaration, with the message depending on which form declared it (probe-confirmed split):

| Form | Error |
|------|-------|
| Inline column tail | **Msg 8183** — `Only UNIQUE or PRIMARY KEY constraints can be created on computed columns, while CHECK, FOREIGN KEY, and NOT NULL constraints require that computed columns be persisted.` (real rejects at parse, before the constraint reaches resolution) |
| Table-level list, `ALTER TABLE … ADD CONSTRAINT` | **Msg 1764** — `Computed Column '<col>' in table '<table>' is invalid for use in 'FOREIGN KEY CONSTRAINT' because it is not persisted.` (note real's capitalized "Computed Column") |

The referential actions are then restricted to the ones that never *write* the computed column:

| Declared action | Result |
|-----------------|--------|
| `ON DELETE NO ACTION` / `ON DELETE CASCADE` | Accepted — CASCADE removes the whole row rather than writing the column. |
| `ON DELETE SET NULL` / `ON DELETE SET DEFAULT` | **Msg 1765** — `Foreign key '<fk>' creation failed. Only NO ACTION and CASCADE referential delete actions are allowed for referencing computed column '<col>'.` |
| `ON UPDATE NO ACTION` | Accepted. |
| `ON UPDATE CASCADE` / `SET NULL` / `SET DEFAULT` | **Msg 1715** — `Foreign key '<fk>' creation failed. Only NO ACTION referential update action is allowed for referencing computed column '<col>'.` (CASCADE is rejected here where the ON DELETE side accepts it, because an update cascade has to write the column) |

Probed precedence among the four: **Msg 1776** (no matching parent key) beats **1764**, which beats **1765**, which beats **1715**.
`ResolveForeignKeys` applies the three computed-column gates in that order, after the referenced-key check and before the SET DEFAULT / cascade-cycle ones.
Placing them there covers `CREATE TABLE`'s table-level form, `ALTER TABLE … ADD CONSTRAINT`, and the `ALTER TABLE DROP COLUMN` ordinal-shift re-resolution from one site; the inline form's Msg 8183 fires earlier, in `ParseComputedColumnInlineConstraint`.
As with Msg 1776 and Msg 1773, it is followed by **Msg 1750** (`Could not create constraint or index. See previous errors.`), raised with it as one exception.

A *non-persisted* computed **referenced** column is **Msg 1784**, though a UNIQUE key or index holds it: after the referencing column's Msg 1764, 1765 and 1715, and ahead of a type mismatch and the `SET NULL` check (probed 2026-12-24 against SQL Server 2025).

## DROP TABLE protection

A table with `IncomingForeignKeys.Count > 0` cannot be dropped — Msg 3726 (`Could not drop object '<name>' because it is referenced by a FOREIGN KEY constraint.`).
A `DROP TABLE` list reports it and drops the list's other tables, and outside a transaction the batch goes on; inside one it ends the batch and rolls the transaction back as a structural statement's failure does (probed 2026-10-01 against SQL Server 2025).
Drop the child first, or drop the FK via `ALTER TABLE … DROP CONSTRAINT`.

On a successful `DROP TABLE`, the dropped table's `OutgoingForeignKeys` are detached from each parent's `IncomingForeignKeys` list so subsequent DROPs on the parent see the up-to-date reference count.

## Catalog surface

### `sys.objects`

Each FK emits a `'F '` / `FOREIGN_KEY_CONSTRAINT` row interleaved after its child table's row (matching the probe-confirmed `sys.objects` shape).
`parent_object_id` is the child table's id.

### `sys.foreign_keys` — 22 columns

| Column | Source |
|--------|--------|
| `name` | `ForeignKey.Name` |
| `object_id` | `ForeignKey.ObjectId` |
| `principal_id` | NULL |
| `schema_id` | child table's schema id |
| `parent_object_id` | child table's object id |
| `type` | `'F '` |
| `type_desc` | `FOREIGN_KEY_CONSTRAINT` |
| `create_date` / `modify_date` | `ForeignKey.CreateDate` / `.ModifyDate` — the declaring statement's instant (see [`alter-table.md`](alter-table.md#per-constraint-dates)) |
| `is_ms_shipped` / `is_published` / `is_schema_published` | 0 |
| `referenced_object_id` | parent table's object id |
| `key_index_id` | the referenced table's index that backs the FK, resolved through `HeapTable.IndexIdentities()` |
| `is_disabled` / `is_not_for_replication` / `is_not_trusted` | `ForeignKey.IsDisabled` / `.NotForReplication` / `.IsNotTrusted` — a `NOT FOR REPLICATION` key is never trusted ([`constraints.md`](constraints.md#not-for-replication)) |
| `delete_referential_action` | 0/1/2/3 |
| `delete_referential_action_desc` | `NO_ACTION` / `CASCADE` / `SET_NULL` / `SET_DEFAULT` |
| `update_referential_action` | 0/1/2/3 |
| `update_referential_action_desc` | matching string |
| `is_system_named` | `ForeignKey.IsSystemNamed` |

`key_index_id` resolves through the same `HeapTable.IndexIdentities()` allocation authority `sys.key_constraints.unique_index_id` reads: the referenced table's PRIMARY KEY / UNIQUE constraint (or unique index) whose key columns are exactly the columns the FK targets reports its own `sys.indexes.index_id`.
So an FK pointing at a NONCLUSTERED PK reports whatever id that PK landed on rather than 1 — probe-confirmed: with a clustered index holding id 1, real reported 3 for the PK-referencing FK and 2 for one referencing a UNIQUE constraint.

### `sys.foreign_key_columns` — 6 columns

One row per (FK, column-pair).
Composite FKs emit one row per participating column with `constraint_column_id` starting at 1.

| Column | Source |
|--------|--------|
| `constraint_object_id` | FK object id |
| `constraint_column_id` | 1-based position in the FK's column list |
| `parent_object_id` | child table's object id |
| `parent_column_id` | stable `sys.columns.column_id` of the child's FK column |
| `referenced_object_id` | parent table's object id |
| `referenced_column_id` | stable `sys.columns.column_id` of the parent's referenced column |

### `OBJECT_ID(name, 'F')`

Resolves a foreign key by name, as the call without a filter does.

## Auto-generated FK name

Same FNV-1a hash scheme as PK / UQ / CHECK constraint naming, with a different prefix:

- Single-column FK: `FK__<child-table>__<column>__<8 hex>`
- Composite FK: `FK__<child-table>__<8 hex>`

Real keeps the name to thirty characters, and so does `FormatAutoConstraintName`, which the CHECK and DEFAULT names share (probed 2026-10-01 against SQL Server 2025): without a column the table keeps sixteen characters; with one the table and the column share fourteen, the table keeping at least nine — `DF__tabletwel__colum__`, `CK__t__abcdefghijklm__`, `CK__abcdefghijklm__x__`.
A local temp table's name is its underscore-padded name inside tempdb, so `#t` reads `#t___________`.
The 8-hex suffix is deterministic across runs (FNV-1a over table name + column names + declaration index), so test assertions on the auto-name shape are stable.

## EF Core integration

`HasOne` / `WithMany` / `HasForeignKey` end-to-end.
The tests **bootstrap tables with raw `CREATE TABLE` containing the FK**, then exercise the LINQ surface against the schema (same convention as `EFCoreHiLo`).
Once tables exist:

- Child INSERT through `SaveChanges` validates the FK; violations surface as `DbUpdateException` wrapping the simulator's Msg 547.
- `OnDelete(DeleteBehavior.Cascade)` matches the SQL `ON DELETE CASCADE` clause — server-side cascade applies through raw SQL DELETE on the connection.

## Fidelity gaps

- An `UPDATE` that moves a row's clustered key checks its foreign keys again on real, so a row an untrusted key let through is Msg 547 there, though not where an index leads on the referencing column (probed 2026-12-30 against SQL Server 2025); here only an assigned referencing column is checked.

- `ReferencedColumnsFormKey` matches in declared order, so `REFERENCES p(y, x)` against `UNIQUE (x, y)` raises **Msg 1776** as real does (probe-confirmed).
- **`SET DEFAULT`**: a NOT NULL referencing column with no DEFAULT raises **Msg 1762** at declaration, matching real; its text names the constraint in double quotes where Msg 1776 beside it uses single. A **nullable** referencing column without a default is accepted, since NULL is then the value SET DEFAULT sets.
