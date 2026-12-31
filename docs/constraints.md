# CHECK / PRIMARY KEY / UNIQUE constraint enforcement

Sibling deep-dives: [`foreign-keys.md`](foreign-keys.md) (the FK family in full), [`indexes.md`](indexes.md) (seek acceleration mechanics), [`alter-table.md`](alter-table.md) (ADD/DROP CONSTRAINT incl. trust toggling).

- `CHECK`: inline single-column + table-level; Msg 547 per row on definitely-false predicate (UNKNOWN passes — opposite of WHERE).
  A table-level CHECK that reads exactly one column is filed as that column's, as real files it (probed 2026-09-25): its auto-name carries the column, `sys.check_constraints.parent_column_id` and `sp_helpconstraint` name it, and its Msg 547 ends `column 'a'`.
  Inline column-level CHECK may only reference its owning column — peer refs raise **Msg 8141** at CREATE TABLE (probe-confirmed).
  The walker (`Expression.VisitColumnReferences` + `BooleanExpression.VisitOperandExpressions`) reaches every expression kind, so a peer inside `DATEPART` or a nested `CASE` is caught at CREATE as on real.
  Table-level CHECK has no peer restriction.
  A CHECK or a computed column admits no subquery (**Msg 1046**) and no aggregate (**Msg 175**), and a function its definition calls is pinned as a schema-bound module's referent is: `DROP FUNCTION` and `ALTER FUNCTION` are **Msg 3729** naming the constraint, a DEFAULT's call likewise (probed 2026-10-01 against SQL Server 2025).
  Every refused constraint declaration — Msg 8141 here, 1711, 2729, 2799, 1781, 1754, the foreign-key family — is followed by **Msg 1750** as its own message and ends the batch (`FollowedByConstraintNotCreated`, probed 2026-10-01).
  Real judges a CHECK once its row has landed, row by row, so a function the CHECK calls reads the row being written and the statement's rows before it, not after (probed 2026-10-07 against SQL Server 2025): `CHECK (dbo.cnt() < 3)` over `SELECT COUNT(*) FROM t` refuses the third row, `CHECK (dbo.maxid() = id)` admits `VALUES (1), (2), (3)` but not `(3), (2), (1)`, and the duplicate-counting `CHECK (dbo.dup(k) = 1)` refuses an UPDATE swapping two keys, whose first rewrite meets the second's old key.
  A CHECK calling a user function (`CheckConstraint.CallsUserFunction`) waits for the write in INSERT, UPDATE, MERGE and the foreign-key cascades (`EnforceLandedRowChecks`), its refusal undone with the statement; the others are judged before the write, where their verdict can't differ.
  `BULK INSERT … CHECK_CONSTRAINTS` and a table-valued parameter's rows still judge every CHECK before the write.
  Real raises a row's PRIMARY KEY / UNIQUE violation (Msg 2627) ahead of its CHECK's Msg 547 — a duplicate an `IGNORE_DUP_KEY` key drops is never judged — and a CHECK's ahead of an RLS block predicate's, a view's CHECK OPTION Msg 550 and a FOREIGN KEY's Msg 547 (probed 2026-10-07 and 2026-10-25 against SQL Server 2025); an `INSERT` follows that order here.
  **Divergence**: an `UPDATE` or `MERGE` reports a plain CHECK ahead of a key, where real reports the key first when one row breaks both, and the CHECK first when the two fall on different rows of a two-row `UPDATE` (probed 2026-10-25); a function-calling CHECK reports after all four everywhere.
  A predicate over a computed column has its own persistence rules — [below](#computed-columns-in-a-check-constraint).
- `PRIMARY KEY` / `UNIQUE` / secondary `CREATE INDEX`: no B-tree; reads, `UPDATE`/`DELETE`/`MERGE` target scans, **and key-uniqueness enforcement itself** go through the **incrementally-maintained** per-`Heap` seek acceleration (equality / IN / leading-column range / equality-prefix+range continuation / ORDER BY elimination / keyset).
  Seek shapes, mutation/MERGE seeking, journal mechanics, decline rules, residual-WHERE invariant in [`indexes.md`](indexes.md); the enforcement seek's own decline rules are [below](#key-uniqueness-enforcement-seeks-rather-than-scans).
  Violations: PK/UNIQUE *constraints* raise Msg 2627; unique *indexes* raise Msg 2601 — the offending key's rendering is [below](#how-the-duplicate-key-value-renders).
  UNIQUE treats NULLs as equal (the signature SQL Server divergence from ANSI).
  A key or index whose columns can together pass 900 bytes clustered or 1700 nonclustered is built with the class-0 **Msg 1945** warning (`WarnOfWideIndexKey`, probed 2026-10-01).
  A `PRIMARY KEY` written without `CLUSTERED` is clustered unless another key of the same declaration asks for `CLUSTERED`, which leaves the primary key nonclustered rather than colliding; two explicit ones are **Msg 8112** (`IsClusteredKey`, probed 2026-10-02 against SQL Server 2025).
  A temp table's explicitly named constraint shares tempdb's namespace with every session's temp tables, so a script with `#u (… CONSTRAINT pk_tmp …)` fails with Msg 2714 once two sessions run it at a time, after waiting for the other's transaction to end (`ClaimTemporaryConstraintName`, probed 2026-10-01 and 2026-12-30); an unnamed one, or a temp table's index, never does.
- `FOREIGN KEY`: inline / table-level / named forms; all four referential actions on `ON DELETE`/`ON UPDATE`; enforced at INSERT/UPDATE/DELETE/MERGE; full `sys.foreign_keys` / `sys.foreign_key_columns`.
  Enforcement **seeks the shared `HeapSeekCache`** (live-byte verified, no residual WHERE).
  Referential-action, cascade-cycle, PK/UNIQUE-target, NULL-skip rules + Msg numbers in [`foreign-keys.md`](foreign-keys.md).

## How the duplicate-key value renders

The `The duplicate key value is (…)` tail of Msg 2627 / 2601 (and the
`DuplicateKeyOnCreate` variant a `CREATE UNIQUE INDEX` over existing rows
raises) is not a per-type table but three rules, probed across every
key-eligible type against SQL Server 2025 (2026-08-08):

1. **NULL** is `<NULL>`.
2. **A string is its raw text** — no enclosing quotes, and `char`'s padding kept, so a `char(5)` holding `ab` renders `ab   `.
3. **The opaque-identifier family is lower case**: a `uniqueidentifier`, and `0x`-prefixed hex for the binary types and for `hierarchyid` (which reports its OrdPath bytes, not its path text — `/1/2/` renders `0x5b40`).
   Both diverge from their own conversions, which are *upper* case on real: `CAST(<guid> AS varchar)` gives `0E984725-…` and `CONVERT(varchar, <bin>, 1)` gives `0xDEADBEEF`.
4. **Everything else is the ordinary implicit string conversion** — exactly what `CAST(<value> AS varchar)` produces.

Rule 4 is the one that carries the surprises, and each is real's own:

| Type | Renders as | Note |
|---|---|---|
| `datetime` / `smalldatetime` | `Aug  8 2026  1:02AM` | style 0, not an ISO layout (note the doubled spaces) |
| `datetime2(3)` | `2026-08-08 01:02:03.456` | trimmed to the *declared* precision, not seven digits |
| `time(2)` | `01:02:03.45` | likewise |
| `datetimeoffset(1)` | `2026-08-08 01:02:03.4 +05:30` | likewise, offset kept |
| `money` / `smallmoney` | `12345.68` | two decimals, not the four it stores |
| `float` / `real` | `1.23457e+009` | style 0 — see [`casting.md`](casting.md) |
| `decimal(10, 4)` | `123.4500` | declared scale preserved |

A `sql_variant` key unwraps and its inner value takes the same rules, so a
`datetime` inside one also renders `Aug  8 2026  1:02AM`.

`Simulation.Coerce.FormatKeyValue` is the single renderer behind all three call
sites; `KeyConstraintTests.DuplicateKeyValue_RenderingPerType` pins the table
above type-by-type.

## One inline constraint of each kind per column (Msg 8148 / 8151)

A single column definition admits at most one inline constraint of each kind.
A second raises **Msg 8148** `More than one column <kind> constraint specified for column 'b', table 't'.` — `CHECK`, `DEFAULT`, `UNIQUE` and `PRIMARY KEY` each echoing their own keyword, whether the pair is named, unnamed, or one of each.
An inline `PRIMARY KEY` beside an inline `UNIQUE` is **Msg 8151** (`Both a PRIMARY KEY and UNIQUE constraint have been defined for column 'b', table 't'. Only one is allowed.`) in either order instead.
Both fire wherever a column definition is parsed: CREATE TABLE, `DECLARE @t TABLE` (the message names `@t`), `CREATE TYPE … AS TABLE`, `ALTER TABLE … ADD <column>`, and the inline tail of a **persisted computed column**.

The restriction is on the column *definition* only — a table-level `CHECK` over a column that already carries an inline one is legal, as is a later `ALTER TABLE … ADD CHECK`, and a `DEFAULT` pairs with a `CHECK` freely.
Clauses of *different* kinds compose in any order and either naming, so a column may carry an unnamed `UNIQUE` followed by a `CONSTRAINT ck CHECK (…)` — the shape Django's schema editor emits for a field that is both `unique=True` and constrained.
All probe-confirmed against SQL Server 2025.

**Divergence**: the message names the table by the leaf the parser carries, where real echoes the name as written (`table 'dbo.t'` for a schema-qualified CREATE) — shared with the sibling column-definition errors (Msg 8141 / 8147).

A second nullability marker on one column, `NULL` or `NOT NULL` in any pairing, is **Msg 8150** (probed 2026-10-02 against SQL Server 2025).

## A column-level key naming its columns

A column-level `PRIMARY KEY` or `UNIQUE` may carry a column list, `b bigint CONSTRAINT ux UNIQUE (a, b)`, and is then the key the list names, as a table-level one would be: the column carrying it takes part only when listed, and a primary key makes NOT NULL only the columns it lists (probed 2026-10-02 against SQL Server 2025).
The list sits between the clustering and the `WITH` options, a direction after it is Msg 156, and a name it lacks or repeats is Msg 1911 or 1909, each then Msg 1750.
In `ALTER TABLE … ADD` the list reaches the table's existing columns too.
A column-level `FOREIGN KEY (col) REFERENCES` names its referencing column the same way, and more than one column on either side is **Msg 8140**.

In `CREATE TABLE` the list, and a table-level key's or foreign key's, may name a column declared after it (`ResolveColumnsDeclaredLater`, probed 2026-12-30 against SQL Server 2025).

## Computed columns as a primary key

A primary key takes a computed column that isn't persisted where its expression can't be NULL, `c AS ISNULL(a * 2, 0) PRIMARY KEY`, and is Msg 1711 otherwise (probed 2026-12-30 against SQL Server 2025).
A persisted one becomes NOT NULL for its key instead.
Either has to be deterministic and precise, as an index's column does.

## Generated constraint names

An unnamed PRIMARY KEY or UNIQUE constraint is `PK__<table8>__<16hex>` / `UQ__<table8>__<16hex>`, the hex a 64-bit FNV-1a.
CHECK, FOREIGN KEY and DEFAULT names are `CK__` / `FK__` / `DF__` ahead of `<table>__[<col>__]<8hex>`, a 32-bit one, cut to real's thirty characters ([`foreign-keys.md`](foreign-keys.md#auto-generated-fk-name)).
They are the same on every run but won't match real's, whose hex comes from the object id.

## Constraint naming metadata

`sys.check_constraints.is_system_named` is 1 for every server-generated name and 0 for a `CONSTRAINT name` one, on both declaration paths — CREATE TABLE (inline column tail and table-level list) and `ALTER TABLE … ADD` — matching real (probe-confirmed against SQL Server 2025, which reports the same split for `sys.default_constraints` and `sys.key_constraints`).

## `NOT FOR REPLICATION`

`CHECK NOT FOR REPLICATION (…)` — inline, table-level and through `ALTER TABLE … ADD` — and a foreign key's trailing `NOT FOR REPLICATION` (after its referential actions, never before them: Msg 156 on the `ON`) are kept on the constraint (probed 2026-09-26 against SQL Server 2025).
With no replication agent, the flag changes nothing at run time: the constraint is still enforced, and adding one still validates the existing rows.
What it does change is trust: such a constraint is born untrusted and stays untrusted through `WITH CHECK CHECK CONSTRAINT`, so `is_not_trusted`, `CnstIsNotTrusted` and `sp_helpconstraint`'s `Not_For_Replication` status all report it.
A table variable's and table type's grammar has no such clause — Msg 102 on the `not`.

## PERSISTED needs a deterministic expression

`PERSISTED` stores the expression's value once, so real refuses one whose expression it classifies nondeterministic: **Msg 4936**, `Computed column '<col>' in table '<table>' cannot be persisted because the column is non-deterministic.`, with the table named unqualified.
The gate is applied at every declaration site, behind the SET-option gate (Msg 1934) that the same declaration already takes.
A `CREATE TABLE`'s, `CREATE TYPE`'s and `ALTER TABLE`'s is met as the statement runs, as a row too wide is (Msg 1701): a `TRY` catches it, an untaken branch holds it, a taken name is reported first, and it rolls the transaction back; a table variable's ends its batch's compile (probed 2026-12-31 against SQL Server 2025).

Determinism is the same question `OBJECTPROPERTY(…, 'IsDeterministic')` answers for a schema-bound module, so it runs the same walk (see [`catalog-views.md`](catalog-views.md)): the nondeterministic-built-in table, the `CAST` / `CONVERT` **style rule**, and the transitive descent into referenced functions and views.
That is what makes `CONVERT(varchar(20), <datetime col>, 112)` persistable while style 0 is not, and what leaves `NEWID()` / `GETDATE()` refused whatever wraps them.
A **`type::Method(…)` static call is not the built-in of the same name** — real persists a computed `geography::Parse('POINT(0 0)')` while refusing the scalar `PARSE(s AS int)`, so the walk skips a name whose preceding token is `::`.
A *non-persisted* computed column takes no gate at all: it is evaluated per read, so nondeterminism is exactly what it is for.

Two refusals settle the column's type in `CREATE TABLE` whether persisted or not (probed 2026-10-02 against SQL Server 2025): a bare `NULL` body gives it none, which real words as a type it can't find — **Msg 2715** state 6, `Column, parameter, or variable #<position>: Cannot find data type NULL.` — and a body whose collation stays unresolved (`a + b` over two implicit collations) is **Msg 451** state 16, naming `CREATE TABLE statement column <position>`, as a projection's unresolved output column is.

## The functions a default, check or computed column may call

Whose declaration it is decides (`DeclaringTable`, all probed 2026-12-31 against SQL Server 2025).

- **A table's** are its own database's, so a temporary table's are `tempdb`'s: `CREATE TABLE #t (a int DEFAULT dbo.f(1))` finds no `dbo.f` of the current database.
  A missing one is Msg 342 in a default and Msg 4121 in the other two; one written with its database is Msg 128 in a default and Msg 4120 in the other two, whichever database it is.
- **A table variable's, a table type's and a function's return table's** call no function of a user's and no method of a CLR type, `geography`'s and `hierarchyid`'s included, whether or not it exists: Msg 4105 in a default, as in a `CREATE DEFAULT`, and Msg 2785 in the other two, or Msg 207 on the schema's name where the function is missing.
  `$PARTITION` is Msg 4105 there too.

A constraint's refusal carries its Msg 1750.

## Which CHECK constraints an UPDATE is judged by

Only those that read a column it sets, themselves or through a computed column, those that read a rowversion or period column, and those that read no column at all (`CheckConstraint.IsJudgedBy`, probed 2026-12-30 against SQL Server 2025).
It shows in a row an untrusted constraint let stand, which stays writable in its other columns; a `MERGE`'s update and a foreign key's cascade follow the same rule, while a row a partitioned view moves between its tables is judged whole.

## Computed columns in a CHECK constraint

A **PERSISTED** computed column carries a CHECK in every form: the inline column tail (`cc AS a + 1 PERSISTED [CONSTRAINT n] CHECK (cc > 0)`), the table-level list, `ALTER TABLE … ADD CONSTRAINT … CHECK`, and the inline tail of an `ALTER TABLE … ADD` of the computed column itself.
Enforcement reads the stored value like any other column, so an INSERT out of range raises Msg 547 and so does an UPDATE of the underlying column that drives the expression out of range without ever naming the computed column.
An unnamed inline CHECK auto-names as the column-level shape `CK__<table>__<column>__<hex>`, the same as a regular column's.

A computed column takes several inline constraints in any order — `PERSISTED PRIMARY KEY CHECK (cc > 0)`, the reverse, and the doubly-named `CONSTRAINT ck CHECK (…) CONSTRAINT uq UNIQUE` all parse — so `ParseComputedColumnInlineConstraint` loops rather than reading one constraint.
A PRIMARY KEY naming the computed column promotes it to NOT NULL, inline and table-level alike, exactly as it does a regular column: the promotion happens where the computed `HeapColumn` is materialized, since `ParseColumnList`'s promotion loop walks the column list while that slot is still an unresolved placeholder.

A **non-persisted** computed column is evaluated per read, and its expression resolves against **its own row's source** rather than the enclosing query's tuple.
A write doesn't evaluate one either unless a key or index covers it: `b AS 1 / a` takes a zero `a`, and only the query, the `OUTPUT` or the write whose `WHERE` or `SET` reads `b` raises (probed 2026-09-24, a write's reads 2026-12-26), where a persisted or indexed one fails the write.
The write still fills the slot for the enforcement paths, swallowing that error into a NULL, and `OUTPUT` re-evaluates the column from the row rather than reading the slot; a trigger's `INSERTED.b` reads it the way a scan does.
That distinction only shows when two sources expose the same underlying column name — `deleted d JOIN inserted i` in a trigger body, a self-join, or two tables that each have a column `a` — where resolving through the tuple made the expression's *own* column reference ambiguous and reported Msg 209 on a statement real answers.
Msg 1759 is what makes the narrow scope sufficient: a computed column may only name stored columns of its own table, so the row is the whole scope its expression needs (`Selection.ResolveWithinSource`).

A **UNIQUE** constraint takes a *non-persisted* computed column and enforces it, evaluating the value per row; a **PRIMARY KEY** still needs it persisted and non-nullable (**Msg 1711**, with real's trailing `Could not create constraint or index. See previous errors.`).
The determinism and precision preconditions real puts on any such key — **Msg 2729** / **Msg 2799** — and how the enforcement reads it are in [`indexes.md`](indexes.md#computed-columns-as-index-keys); a UNIQUE constraint takes the same gates a `CREATE INDEX` does, since it is the same index underneath.

A **non-persisted** computed column is rejected, with the message depending on how the predicate reaches it (probe-confirmed split, the same shape the FK family has):

| Form | Error |
|------|-------|
| CHECK inline on the non-persisted column itself | **Msg 8183** — `Only UNIQUE or PRIMARY KEY constraints can be created on computed columns, while CHECK, FOREIGN KEY, and NOT NULL constraints require that computed columns be persisted.` (real rejects at parse, before the constraint reaches resolution) |
| Table-level list, `ALTER TABLE … ADD CONSTRAINT`, or an inline CHECK on a *persisted* column reaching a non-persisted computed peer | **Msg 1764** — `Computed Column '<col>' in table '<table>' is invalid for use in 'CHECK CONSTRAINT' because it is not persisted.` (note real's capitalized "Computed Column") |

Msg 1764 **beats Msg 8141**: an inline CHECK reaching a non-persisted computed peer reports the persistence failure, not the peer-reference one, so `RejectChecksOverNonPersistedComputedColumns` runs ahead of the peer-reference walk at every site.
The peer-reference gate still wins when the peer is persisted or regular.
`WITH NOCHECK` doesn't excuse Msg 1764 — real rejects the declaration itself, and the option only skips the existing-row scan.
As with the FK family's Msg 1764, it is followed by **Msg 1750** (`Could not create constraint or index. See previous errors.`) — state 0 here, where the FK form's is 1 (probed 2026-09-24).

Both gates reach `DECLARE @t TABLE` and `CREATE TYPE … AS TABLE` through the shared column parser, naming the variable (`'@t'`) or the type in the Msg 1764 text.
The Msg 1764 walk shares `Expression.VisitColumnReferences` with the Msg 8141 gate.

## `IGNORE_DUP_KEY`

Declared on a UNIQUE index or a PRIMARY KEY / UNIQUE constraint, the option turns a duplicate row into a *skip*: the INSERT drops that row, keeps going with the rest, and reports success.
Every behavior below was probed against SQL Server 2025.

**Where it may be declared** — a unique index (`CREATE UNIQUE INDEX … WITH (IGNORE_DUP_KEY = ON)`), a table-level `PRIMARY KEY (…)` / `UNIQUE (…) WITH (…)` constraint, the same constraints inline on a column (`id int primary key with (…)`), and `ALTER TABLE … ADD CONSTRAINT … WITH (…)`.
[`ALTER TABLE … REBUILD`](alter-table.md#rebuild) changes it later, on a constraint's index too.
It stores on `Index.IgnoreDupKey` / `KeyConstraint.IgnoreDupKey` and surfaces as `sys.indexes.ignore_dup_key`.
`ParseOptionalIndexWithClause` reads it out of the option list; an option the statement doesn't take is Msg 155.

**What the skip does.** The row isn't written, doesn't reach `OUTPUT`, doesn't reach a trigger's `INSERTED`, and doesn't count: rows-affected and `@@ROWCOUNT` report only the rows that landed, and `@@ERROR` stays 0.
A severity-**0** Msg 3604 (`Duplicate key was ignored.`) goes out once per statement however many rows were dropped, behind the statement's `OUTPUT` rows and what its triggers sent, and not at all when none were or the statement fails (`StatementContext.OwesIgnoredDuplicateNotice`, probed 2026-12-31 against SQL Server 2025).
An identity value is still consumed by a row that gets dropped.
The option is per key, not per table: a row duplicating a lenient index's key is skipped while one duplicating a strict index's key on the same table still raises.
With two lenient keys, a row that repeats an earlier one of its own statement and holds a NULL a column can't take is skipped here, where real raises Msg 515 (probed 2026-12-30).
A duplicate *within* one `VALUES` list is skipped the same way as one against an existing row, and `INSERT … SELECT` behaves identically.

Enforcement signals the skip by returning `RowKeyVerdict.SkipDuplicate` rather than throwing, so which callers honor it is visible at the call sites: the INSERT statement and BCP bulk load act on it, while **UPDATE and MERGE never ask** — real keeps raising Msg 2601 / 2627 on both, including MERGE's `WHEN NOT MATCHED THEN INSERT`, so the update-path enforcers are unchanged.

**Where real refuses it** (all faithful rejections, so the simulator raises them too):

| declaration | error |
| --- | --- |
| non-unique `CREATE INDEX` | **Msg 1916**, `"CREATE INDEX options nonunique and ignore_dup_key are mutually exclusive."` — a statement-shape check, probe-confirmed to fire ahead of table, column and duplicate-name resolution, so it names nothing |
| filtered unique index | **Msg 10618**, `"Cannot create filtered index … "` — names the table, so it can only raise once the target has bound |
| index on a view | **Msg 1990** |
| `ALTER INDEX … SET` on a non-unique index | **Msg 1915** — a different number *and* wording from CREATE's 1916 |
| `ALTER INDEX … SET` on a filtered index | **Msg 10618** with the verb `alter` in place of `create` |
| `ALTER INDEX … SET` on a constraint-backed index | **Msg 1979** — real accepts the option in a constraint's own declaration but refuses to change it afterwards |

Because filtered unique indexes reject the option outright, there is no filtered-plus-`IGNORE_DUP_KEY` interaction to model anywhere.

### `ALTER INDEX … SET`

`Simulation.AlterIndex.cs` implements `ALTER INDEX { name | ALL } ON <table> SET ( option [, …] )`.
`IGNORE_DUP_KEY` is honored, and `ALLOW_ROW_LOCKS` / `ALLOW_PAGE_LOCKS` / `OPTIMIZE_FOR_SEQUENTIAL_KEY` / `STATISTICS_NORECOMPUTE` / `COMPRESSION_DELAY` change what `sys.indexes` and `sys.stats` report.
An index option `SET` can't change (`FILLFACTOR`, `PAD_INDEX`, `ONLINE` …) is Msg 155 naming an "ALTER INDEX SET option", any other name Msg 155 naming an "ALTER INDEX option" (probed 2026-09-26 against SQL Server 2025).
The list is validated **strictly**: an unknown name raises **Msg 155**, and a value that isn't `ON` / `OFF` (or a numeric where one belongs) is **Msg 102**, as is an empty list.
A named target resolves against the table's indexes *and* its key constraints — that's what makes Msg 1979 reachable.
`ALL` fans out over every index and aborts on the first refusal, so a table carrying any key constraint can't have the option set table-wide; a SET that never mentions `IGNORE_DUP_KEY` has nothing to refuse and sweeps cleanly.
Missing index → **Msg 2727** (Level 11); missing table → **Msg 1088** (State 9, the object name in double quotes).

`FILLFACTOR` is a reserved keyword where every other option name is an ordinary identifier, so the option name is read off `Token.Source` rather than as an identifier token, which is what lets its refusal name it.

The `DISABLE` / `REBUILD` / `REORGANIZE` / `RESUME` / `PAUSE` / `ABORT` forms ship too — see [`indexes.md`](indexes.md#disabled-indexes).
A disabled index isn't enforced at all, so an `ALTER INDEX … DISABLE` earlier in a script silently stops later duplicate checks — worth knowing when reading probe transcripts, since it is exactly what made one of this feature's own probes look like a divergence.

`IgnoreDupKeyTests` is the regression suite.

## Key-uniqueness enforcement seeks rather than scans

Four enforcement paths ask the same question — *does a live row already carry this key tuple?* — and all four answer it by seeking the shared per-`Heap` cache, the way foreign-key parent-existence already did:
`EnforceKeyConstraints` / `EnforceUniqueIndexes` (`Simulation.Coerce.cs`, reached from INSERT, `OUTPUT … INTO` a keyed table, the TVP row materializer, and BCP bulk load) and `EnforceKeyConstraintsForUpdate` / `EnforceUniqueIndexesForUpdate` (`Simulation.Update.cs`, reached from UPDATE and MERGE).

`TryPrepareKeySeek` is the shared gate.
It resolves the per-component promoted types the seek entry keys on — each key column's own stored type, the same convention `TryMapFkColumnsToStorage` uses — and builds the probe through `TryBuildSeekProbe`, which both families share.
A seek hit *is* the duplicate: `HeapSeekCache.AnyRowMatches` / `MatchingRows` verify every candidate against live bytes and skip tombstoned slots, so unlike the query path there's no residual WHERE to lean on.
Correctness rests on `SqlValueKey`'s per-component equality being the same comparison the scan made — `SqlValue.Equals`, including its collation-aware ANSI-padded string path — and on `SqlValue.GetHashCode` folding case and trailing spaces to agree with it, so a case-insensitive or trailing-space duplicate lands in the bucket its collision needs.

A row breaking several keys reports real's choice (probed 2026-10-06 against SQL Server 2025): any `IGNORE_DUP_KEY` key it duplicates drops it with Msg 3604 whatever else it breaks, and otherwise the clustered key raises first, then the rest in `index_id` order — which is `sys.indexes`' numbering, not declaration order (`CREATE TABLE` numbers a nonclustered primary key ahead of a `UNIQUE` declared before it).
`EnforceRowKeys` / `EnforceKeysForUpdate` keep checking past the first duplicate only to find an outranking one, and settle the table's index ids only then, so a unique row pays nothing for the ranking.
Which row of a multi-row `UPDATE` reports is the first in the simulator's row order, where real's depends on its narrow-or-wide update plan.

Two conditions decline the seek and fall back to the full scan, which stays the oracle:

- **A NULL key component.**
  The cache drops NULL keys at build time (they can never satisfy `=`), so its entries can't express UNIQUE's NULLs-collide rule — a NULL probe has to scan or a second NULL would insert silently.
  Non-NULL probes are unaffected: an existing NULL row can't collide with them anyway, so its absence from the entry is free.
- **A key column with no storage slot**, which the seek can't decode.

Size is deliberately *not* a third condition.
A minimum-heap-size gate was built, measured and dropped: it won nowhere — 500 keyed tables seeded 1 / 3 / 10 / 50 rows each landed within run-to-run noise with and without it, since building an entry over a heap that small is nearly free — and it cost 26% at 200 rows per table and up to 1.9× per insert on a few-hundred-row narrow table, whose rows all still fit inside the single page it exempted.
The memory argument for it doesn't survive either: a table big enough for its index to matter is past any such threshold by definition, so the gate only ever exempted indexes that were trivially small, while making enforcement allocate *more* (every scan comparison decodes a value — 224 MiB against 177 MiB over a 300-table × 100-row fixture).
The whole-suite timing can't see the difference in either direction; it sits under the ±3% run-to-run noise.

The check runs outside the heap's latch, since it can wait on another session's uncommitted key, so two sessions writing one new key could each pass it; the write's last look under the latch is what closes that ([`locking.md`](locking.md#writers-racing-to-one-new-key)).

A filtered unique index seeks like any other: the key narrows the candidates, then the filter is evaluated on each candidate's own decoded row (`DecodeFullRow`), so only filter-passing rows on both sides participate.

### The UPDATE path compares within the statement, then against the heap

An affected row's new key has to clear two comparisons: against the other affected rows' new keys, and against the rows the statement isn't touching.
The second is the seek described above, with `affectedAddrs` excluding the statement's own rows.
The first goes through `AffectedKeyIndex` — the affected rows' new key tuples plus an occurrence count per distinct tuple, so "does another affected row carry this key?" is a hash probe.
It is built at most once per constraint or index — on that constraint's first moved row, and not at all for a constraint no row moved.

Two details keep the index faithful to the pairwise walk it replaces.
`SqlValueKey` compares per component through `SqlValue.Equals` and folds two NULLs together — UNIQUE's NULLs-collide rule — and hashes to agree, so unlike the heap-side seek (whose entries drop NULL keys) this index carries them and a NULL-bearing key still finds its duplicate inside the statement (`Update_TwoMovedRowsOntoTheSameNullKey_Raises`).
And a filtered index counts only the affected rows inside its set, which `FilterMembership` decides once per row rather than once per pair as the walk did — so a collision among rows that all sit *outside* the filter is correctly not a violation (`Update_TwoMovedRowsOntoTheSameKeyOutsideFilteredIndex_Succeeds`).

The row-major loop order is unchanged, so which of several simultaneous violations gets reported is the same as the walk's.

#### Rows whose key stood still skip their own check

`KeyTupleMoved` drops an affected row's own uniqueness check when the UPDATE didn't move its key tuple: the row was unique before the statement, non-affected rows don't change, and a collision with a row whose key *did* move is caught when that row is checked, since every affected row stays a comparison target either way.
Without it a bulk UPDATE built the key index and seeked for every row even when it never touched the key.

The pre-update key comes from the captured old row when there is one (OUTPUT clause, trigger present, MERGE's matched updates) and otherwise straight off the row's heap slot — validation runs before the rewrite phase, so the slot still holds the old bytes and only the key columns need decoding.
`FullOld` is null on the plain UPDATE path, which is exactly the shape that matters, so reading the slot is what makes the skip fire at all rather than a no-op.
A sentinel `(-1, i)` address (MERGE's pending inserts, which have no pre-update state) and an unreadable slot both count as moved and take the full check.

The skip is taken for an **unfiltered** index only: a filter can read columns outside the key, so a row whose key stood still can still have moved into the filtered set and collided there (`Update_MovingIntoFilteredSetWithStandingKey_Raises`).

`Index.KeyStorageOrdinals` is the projection the seek keys on, materialized at index construction.
`ALTER TABLE … DROP COLUMN` shifts every later storage slot down and remaps it in the same loop that rewrites `Index.KeyColumns`, so the two can't drift — a stale copy there decodes the wrong column, which is how it first went wrong.

**Cost.** Enforcement was O(N) per row, so loading N rows into a keyed table was quadratic: 50 000 single-row inserts into a `PRIMARY KEY` table took 48.9 s, rising through 0.20 ms/insert at 5 000 rows to 1.93 ms at 50 000.
Seeking makes it flat — the same load is ~1.2 s (**~40×**), and per-insert cost holds at ~0.005–0.014 ms across 1 000 → 50 000 rows, matching a keyless heap's.
A bulk UPDATE on 20 000 rows went from 2 163 ms to ~50–75 ms when it leaves the key alone, and from 2 582 ms to ~90–185 ms when it moves the key on every row — the second being the affected-vs-affected comparison, quadratic until `AffectedKeyIndex` replaced the walk.
Both now grow linearly: the key-moving statement lands at ~165 ms on 50 000 rows, where the quadratic shape predicted ~16 s.
The price is the seek entry's memory (a key and an address per row) and journal maintenance on any keyed table — the same structure a point-lookup query would have built anyway — plus, per key-moving UPDATE, one `SqlValueKey` per affected row.

Because enforcement now seeks per row, a bulk INSERT into a keyed table replays the mutation journal as it goes and leaves the cache current, so such a table no longer reaches the journal cap that would force a rebuild (`IndexSeekTests.BulkInsertBeyondJournalCap_FallsBackToRebuild` uses a non-unique index for exactly that reason).

`KeyUniquenessSeekTests` is the regression suite, running the semantics on tables large enough to span pages: Msg 2627 / 2601 wording, composite full-vs-partial keys, NULLs-collide, case-insensitive and trailing-space duplicates, filtered indexes on both sides, re-insert after DELETE and after ROLLBACK, UPDATE into an existing key, a non-key UPDATE not colliding with itself, mass key shift (`SET id = id + 1`) succeeding while one into untouched rows raises, two moved rows landing on one key (plain, NULL, composite, and inside vs outside a filtered index), a moved key landing on a standing affected row, MERGE, and the DROP COLUMN ordinal shift.
