# Common table expressions

`WITH name [(col, …)] AS (SELECT …) [, …] {SELECT|INSERT|UPDATE|DELETE|MERGE} …`.
WITH prefix scopes to exactly one immediately-following statement.
Both non-recursive and recursive forms modeled.

CTE name shadows a real table for the prefixed statement.
Multiple comma-separated CTEs cascade — later ones see earlier ones.

**Recursive form**: anchor branches (no self-ref) run once into a seed rowset; recursive branches (one self-ref each) iterate against the previous rowset until empty or the limit trips Msg 530.
A parenthesized `UNION ALL` brings its branches as members of their own, so `… UNION ALL (SELECT 7 UNION ALL SELECT a + 1 FROM c)` has a second anchor (probed 2027-01-01 against SQL Server 2025).
Each iteration's rows are in hand as it starts, so a few of them drive the join to the next level, seeking it, wherever the member's FROM names the CTE (`FROM o JOIN c ON o.pid = c.id`).
The limit is 100 levels unless the statement's `OPTION (MAXRECURSION N)` says otherwise, `0` lifting it.
It is the statement's (`RecursionLimit`), so it governs the recursive CTEs of whatever real inlines into the statement, however deep — a view it reads or writes through, an inline function, a scalar function that inlines — and none of a multi-statement function's or another scalar function's, whose statements are their own (probed 2026-12-31 against SQL Server 2025).
The limit counts levels that produce rows: a level past it that comes back empty ends the recursion, and one that produces rows is Msg 530 after the levels within the limit were sent, so `n < 101` under the default answers 101 rows (probed 2026-10-26 against SQL Server 2025).
**Not modeled yet**: a body whose every branch reads itself (`SELECT i FROM n UNION ALL SELECT 1`, the self-reference first) is Msg 252 here where real reports Msg 246, no anchor member (probed 2026-10-26 against SQL Server 2025).

Errors:
- **Msg 240**: anchor and recursive parts produce different per-column types (strict type-equality, no Promote-style widening — must explicitly cast).
  Several anchors settle their type among themselves first, as any `UNION ALL` does.
  The collation counts, but not whether a column or a literal brings it, and `sysname` is the `nvarchar(128)` it stands for (probed 2026-12-27 against SQL Server 2025).
  **Divergence**: `numeric(9, 2)` and `decimal(9, 2)` are two types to real there.
- **Msg 247**: anchor branch appears after a recursive branch.
- **Msg 252**: self-reference but no top-level UNION ALL splitting it from an anchor; also fires when UNION-without-ALL is used between branches.
- **Msg 253**: one recursive branch references the CTE more than once.
- **Msg 466** for a `UNION` and **Msg 5336** for a self-reference on the right of an `EXCEPT`, wherever in the recursive member they stand, a subquery included (probed 2027-01-01 against SQL Server 2025).
  Real reports every construct it refuses there (`DISTINCT`, `TOP`, an outer join, grouping, `UNION`) where the simulator stops at the first.
- **Msg 530**: MAXRECURSION exceeded, which ends the batch and rolls its transaction back (probed 2026-12-31 against SQL Server 2025).
- **Msg 8155** for each column with no name, in the body or a list, whether or not anything reads the CTE (probed 2026-12-27 against SQL Server 2025).
- **Msg 239** duplicate CTE name; **Msg 8158**/**8159** rename-list count mismatch; **Msg 1033** ORDER BY in CTE body without TOP/OFFSET/FETCH.

**Msg 1033 covers all five constructs its own text names**, not just the CTE: a view body, an inline function's body, a derived table, and every subquery shape (scalar, `EXISTS`, the quantified comparisons, `IN`) take the same test — `HasOrderBy && !HasTopOrOffsetOrFetch` — at four seams: `Simulation.With.cs` and `Simulation.CreateView.cs` for the two stored bodies, the derived-table arm of the FROM parser, and `Expression.ParseSubqueryRejectingNextValueFor`, which every subquery funnels through.
A companion `TOP`, `OFFSET` or `FETCH` clears it in each (probe-confirmed against SQL Server 2025 on 2026-08-06; `OFFSET 0 ROWS` clears the rejection without dropping a row).
The parenthesized `INSERT … (SELECT …)` source is *not* one of them and takes a stricter rule — both engines refuse an ORDER BY there even with TOP, as Msg 156 near the `ORDER` (`INSERT INTO t (a) (SELECT TOP 1 a FROM u ORDER BY a)`, probed 2026-10-03 against SQL Server 2025).

**A body may end in `FOR XML` or `FOR JSON`**, its `ORDER BY` allowed with it, and is then one row of one column with no name, so the CTE needs a column list (Msg 8155 without).
Over a set operation the clause is Msg 1086 there, as in a view, an inline function, a derived table and a subquery; only a statement's own query takes one (probed 2026-12-27 against SQL Server 2025).

**Not modeled yet**: a CTE that names a column twice is Msg 8156 ahead of the Msg 422 real gives it when nothing reads any CTE, and isn't noticed when the names come from its list and it alone goes unread (probed 2026-12-27).

## The declared column list scopes the recursive member

A recursive member sees the CTE's columns under the names the `WITH cte (a, b, …)` list declares, not the names the anchor's own projection carries.
AdventureWorks' `uspGetBillOfMaterials` family is the shape that turns on it: the anchor projects an unaliased literal `0` in its last slot and the recursive member reads `[RecursionLevel] + 1` against it, unqualified.
So the list installs on the binding before the recursive branches parse, whether the self-reference is aliased (`FROM BOM_cte cte`) or not.

Real still reports the **arity** mismatch only after the whole body binds — a recursive member naming a declared column resolves against the list whatever its length — so `WITH c(a) AS (SELECT 1, 0 UNION ALL SELECT a + 1, 0 FROM c …)` is **Msg 8158** rather than a Msg 207 on `a` (probe-confirmed against SQL Server 2025, both directions).
A list that disagrees with the anchor's arity is resized against the anchor's own names for the duration of the member's parse and left for that check to reject.

## Recursive-member restrictions

SQL Server forbids a set of constructs in a recursive CTE's **recursive member**, each with its own error.
All probe-confirmed verbatim against SQL Server 2025 (2026-07-31):

| Code | Construct |
| --- | --- |
| 460 | `SELECT DISTINCT` |
| 461 | `TOP`, `OFFSET` or `FETCH` |
| 462 | an outer join |
| 467 | `GROUP BY`, `HAVING` or an aggregate |

The restriction covers the recursive member's **whole text**, not just its own SELECT: a `DISTINCT` in a nested subquery, a derived table joined into the member, or an aggregate in a scalar subquery all trip it.
That's why the parser records these at their parse sites (`ParserContext.RecursiveBranchConstructs`) rather than reading them off the member's plan.

They're recorded rather than raised on sight because a branch only becomes *the recursive member* once its parse turns up a self-reference, which can come after the construct — `Simulation.With.cs` raises once the branch is classified.
The **anchor** member and a **non-recursive** CTE keep every one of these constructs.

An `ORDER BY` in the CTE body is Msg 1033, and two self-references in one member Msg 253, as on real.

`OPTION (MAXRECURSION N)` parses inside `Selection.ParseQueryExpression` after ORDER BY/OFFSET/FETCH, once everything it limits has been read.
The rest of the statement `OPTION (…)` list parses here too — see [`query-hints.md`](query-hints.md) for which hints carry meaning and which are accepted and discarded.
EF emits non-recursive CTEs in some shapes (TPC inheritance, certain Distinct/OrderBy/Skip patterns); recursive CTEs only via raw SQL.

## An unread prefix — Msg 422

Real refuses a `WITH` prefix on exactly one statement shape: a bare
`SELECT <expression list>` — no FROM, WHERE, ORDER BY, TOP, DISTINCT, INTO, set operator, subquery, `FOR JSON` / `FOR XML` or `OPTION` clause.
**Msg 422** class 16 state 4, `"Common table expression defined but not used."`, naming no CTE.
Probed against SQL Server 2025 (2026-08-05):

| Statement | Real |
| --- | --- |
| `WITH c AS (…) SELECT 1` | Msg 422 |
| `WITH c AS (…) SELECT 1, 2` / `SELECT getdate()` / `SELECT NULL` / `SELECT @v = 1` | Msg 422 |
| `WITH c1 AS (…), c2 AS (SELECT * FROM c1) SELECT 1` | Msg 422 — a CTE reading a CTE is not a use of the prefix |
| `WITH c AS (…) SELECT 1 WHERE 1 = 1` / `ORDER BY 1` / `TOP 1 1` / `DISTINCT 1` | runs |
| `WITH c AS (…) SELECT 1 UNION SELECT 2` / `SELECT (SELECT MAX(a) FROM t)` | runs |
| `WITH c AS (…) SELECT 1 FOR JSON PATH` / `OPTION (MAXDOP 1)` | runs |
| `WITH c1 AS (…), c2 AS (…), c3 AS (…) SELECT * FROM c1` | runs — one read is enough for the whole prefix |
| `WITH c AS (…) INSERT … / UPDATE … / DELETE … / MERGE … / SELECT … INTO …` | runs |

That shape can name no CTE — it has no FROM and no subquery — so the diagnostic is settled from the statement's shape alone, at the point the outermost query expression finishes parsing.
A nested query is bare on its own account only: the `(SELECT NULL)` of a window's `ORDER BY` inside a statement reading the CTE leaves the statement licensed, so each query expression restores the flag its enclosing query spec set as it ends.
A stored body that parses outside the dispatch loop (a view, an inline TVF, a cursor declaration) never asks the question, which is what keeps those accepting the shape as real does; a procedure's body dispatches statements of its own, so its bare-projection statement raises at `CREATE` like real's.

One divergence remains: real doesn't bind an unread CTE's body at all, so `WITH c AS (SELECT * FROM nosuchtable) SELECT 1` is Msg 422 there and Msg 208 here.
Both refuse.

## DML through a CTE

A DML statement whose target is one of its own CTEs writes through it exactly as through a view with that body (probed 2026-09-25 against SQL Server 2025): `WITH d AS (SELECT id, v FROM t WHERE id = 1) DELETE FROM d WHERE v = 2` deletes from `t`, `UPDATE d` and `INSERT INTO d` pass through too, a derived column is Msg 4406 and an aggregate body Msg 4403.
`Simulation.CteDmlView` builds the unstored view from the CTE's plan with the same analysis `CREATE VIEW` runs, so every rule under [updatable views](programmable.md#updatable-views-dml-through-views) applies — including the row-limited and windowed bodies, which is what makes the dedupe idiom `WITH d AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY k ORDER BY v) rn FROM t) DELETE FROM d WHERE rn > 1` work.
A CTE reading several sources takes the [join-view path](programmable.md#dml-through-a-join-view) as a stored join view does — an `UPDATE`, `INSERT` or `MERGE` writes the one table its columns land in, a `DELETE` is Msg 4405 and a `MERGE`'s lone `DELETE` removes from the first table of its FROM — and a CTE over another CTE descends into that one, the join-view machinery reading a CTE level's body off the binding rather than re-parsing stored text (probed 2026-10-01 against SQL Server 2025).
A CTE named as a joined write's target in its FROM clause writes through as a view there does → [`programmable.md`](programmable.md#a-joined-write-through-a-view).
A body over a `UNION` is Msg 4406 to an `UPDATE` or `INSERT` and Msg 4426 to a `DELETE`, naming the CTE as written.

## Where a prefix may appear

A **statement** may carry one, and so may a **stored body** — but a *parenthesized query* may not, on real or here.

The statement side is the dispatch loop: it clears `ParserContext.CteBindings` per statement and repopulates from a leading WITH before the switch dispatches.
That covers every module whose body is a statement sequence — stored procedures, triggers, multi-statement TVFs, scalar UDF bodies, dynamic SQL.

`WITH XMLNAMESPACES (…)` shares the prefix and so shares this seam, registering on `ParserContext.XmlNamespaces` beside the bindings; it may lead the list (`WITH XMLNAMESPACES (…), c AS (…) SELECT …`) but not follow a CTE → [`xml.md`](xml.md#with-xmlnamespaces).

A stored body is its own parse unit and never reaches that loop, so the prefix is recognized at the body-parse seam instead: `Simulation.ParseBodyQuery` (an optional WITH prefix + `Selection.Parse` at depth 0), shared by every site that parses a body's query.
Those sites are `CREATE` / `ALTER VIEW` and each later re-parse of a view's stored text (invocation, indexed-view materialization, shape analysis, base-table collection), the inline TVF's `RETURN` body at both create and invoke, and `DECLARE … CURSOR FOR`.
The view forms compose with everything else the header carries: the column-rename list, `WITH SCHEMABINDING`, a trailing `WITH CHECK OPTION`, `ALTER VIEW` / `CREATE OR ALTER VIEW`, and the body's own Msg 1033 ORDER BY rule.
A recursive CTE works in a body the same as at statement level — the body re-parses per invocation, so each execution owns fresh bindings.

Parenthesized query positions never route through that seam and so keep rejecting the WITH, which is what real does: a derived table, a scalar or `IN` subquery, a scalar UDF's `RETURN (…)` expression, and `MERGE … USING (…)` all answer **Msg 156** (`Incorrect syntax near the keyword 'with'.`).
Msg 319 and Msg 102 follow it, as on real.
The FROM-clause leg takes one deliberate step to get there: a `(` whose first interior token is WITH is classified as a derived table rather than a parenthesized join group, so the rejection carries 156 instead of the join group's 102.

Two body-side interactions live in their own features:

- **Schema binding** excludes the names a body's own WITH prefix declares from the Msg 4512 two-part-name rule — a one-part CTE reference is the CTE even when the default schema holds a table of that name, whereas a real one-part table reference *inside* a CTE definition still trips it → [`programmable.md`](programmable.md#schema-binding-with-schemabinding).
- **A CTE-bearing view can't be indexed**: `CREATE INDEX` on it is **Msg 10137**, naming the first CTE the body declares → [`indexes.md`](indexes.md).

DML through a CTE-bodied view (`INSERT` / `UPDATE` / `DELETE` against `CREATE VIEW v AS WITH c AS (SELECT … FROM t) SELECT … FROM c`) passes through to the base table as real does, the analysis reading the CTE through its unstored view (probed 2026-10-01 against SQL Server 2025).
