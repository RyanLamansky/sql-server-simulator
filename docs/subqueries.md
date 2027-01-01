# Subqueries

`EXISTS`/`NOT EXISTS` (multi-column inner OK); `expr [NOT] IN (SELECT …)` (single inner column, Msg 116); scalar `(SELECT col FROM …)` (single column, single-row Msg 512 per outer row, empty → typed NULL); `expr <op> {ANY|SOME|ALL} (SELECT col …)` quantified comparison, all six operators + T-SQL synonyms (`!=` `!<` `!>`), predicate-only (SELECT-list use → Msg 102 at the operator); SOME aliases ANY.

Redundant parentheses around an `EXISTS` subquery are accepted at any depth — `EXISTS((SELECT …))`, `EXISTS(((SELECT …)))` (probe-confirmed legal on SQL Server 2025; DacFx emits the doubly-parenthesized form in its extended-properties reverse-engineering query).
`ParseExists` (`BooleanExpression.cs`) counts the extra opening parens after the mandatory first one and demands a matching close-paren count; an unbalanced close raises Msg 102.
`IN ((SELECT …))` is the subquery in as many parentheses as it has, every row of it a candidate, and not a list of one scalar subquery, which a second row would fail (probed 2027-01-01 against SQL Server 2025); `IN ((SELECT …), 3)` is such a list.
A scalar `((SELECT …))` needs nothing of its own: the expression parser takes the parentheses.

Three-valued semantics: empty inner → ALL vacuously true / ANY vacuously false (independent of LHS NULL); a NULL on either side taints to UNKNOWN.

All forms correlate at arbitrary depth (via `outerResolver` / `outerTypeResolver` — see the [Selection notes](../src/SqlServerSimulator/AGENTS.md#selection)).

## An outer-independent inner plan runs once per statement

A correlated subquery re-executes its inner `Selection` per outer row; one that never reads the enclosing row executes **once for the whole statement** and every later row reads the memoized result (`Parser/UncorrelatedSubqueryCache.cs`).
All four consuming shapes share it — the scalar `(SELECT …)`, `EXISTS`, `[NOT] IN (SELECT …)` and the quantified comparison — each memoizing its own result shape under its own expression instance.

**Detection is a runtime probe on the first execution, not a parse-time analysis.**
The site wraps the caller's outer-row resolver in a delegate that latches when it is consulted, runs the plan under that wrapper, and asks afterwards whether the latch tripped.
An untripped latch means the work that produced this result never looked at the outer row; data being fixed for the statement's duration, every later row would recompute the identical value.
A tripped latch records the site as per-row and it executes exactly as it did before — the probing execution's own result is still correct for the row that triggered it, so nothing is wasted, and the recorded verdict skips the probe allocation for the rest of the statement.
The reasoning survives partial consumption (`EXISTS` stops at the first row): what matters is that the *consumed prefix* was produced without reading the outer row, which makes that prefix — and the answer drawn from it — the same for every outer row.

Two sites in one statement are memoized independently, and the scope is the statement rather than the lateral invocation: a subquery under a `CROSS APPLY` that re-runs per outer row still executes once when it reads neither scope.

Results live on `StatementContext.SubqueryResults` (keyed by expression instance, reference identity), never on the expression — the shared-plan contract in [`plan-cache.md`](plan-cache.md#the-shared-plan-contract-per-execution-state-lives-per-execution) requires it, since one `Selection` is executed by many commands, possibly concurrently.
The dispatch loop clears the memo at the top of each statement alongside the `UtcNow` refresh, so a `WHILE` body's next iteration re-reads a table the previous iteration wrote.

### A per-call-varying built-in declines the reuse

`SimulatedDbConnection.VolatileEvaluations` counts evaluations of the built-ins whose value differs between two calls inside one statement — `NEWID()` and `NEXT VALUE FOR`.
It is sampled around the probing execution, and a plan that moved it is recorded as per-row however outer-independent it is.

This is fidelity, not caution.
Probe-confirmed against SQL Server 2025: `SELECT COUNT(DISTINCT g) FROM (SELECT (SELECT TOP 1 NEWID() FROM Sales.Customers) AS g FROM Sales.Orders WHERE OrderID <= 100) x` reports **100** distinct values on real — it re-draws per outer row — while `RAND()` in the same shape reports **1**.
`RAND()` and the current-time family therefore need no gate: both engines already freeze them for the statement (`StatementContext`).

The counter has a second consumer with the same reasoning: the once-per-enumeration materialization of a deferred FROM source, in [`joins.md`](joins.md#deferred-sources-materialize-once-per-enumeration).
It also counts reads of a value the enclosing query binds per group — an aggregate that query owns, `GROUPING` — which differ from one outer row to the next without the plan consulting the outer row ([`query.md`](query.md#aggregate-ownership-across-scopes)).

### A correlated plan replays for a row reading the same values

A site whose first execution read the outer row keys its results by the values of the names it consulted (`UncorrelatedSubqueryCache.KeyedSite`), compared as they render (`SqlValue.IsIdenticalTo`), so a later row reading the same values replays the result rather than running the plan.
A name counts as consulted once the outer row answers it: seeking a scan by the values of an `IN` subquery that reads that same scan materializes those values ahead of the scan, asks the scan's column of the outer row, fails and declines, and the name it asked for joins no key.
A deterministic plan handed the same values takes the same path through its rows, so the replay is exact; a run that consults a name outside the key starts the memo over under the wider key, and one that draws a per-call value sends the site per row as above.
Measured 2026-10-25 (Release, the faster of two runs): over 4,000 rows, `WHERE a.x > (SELECT AVG(b.x) FROM t b WHERE b.g = a.g)` across 10 groups took 1.7 s and takes 23 ms, and `WHERE a.id = (SELECT MAX(b.id) FROM t b WHERE b.s = a.s)` across 13 groups 2.6 s and 46 ms.
A correlation reading a unique column gains nothing: every row is a new key, filed until the site's capacity.
A quantified comparison's ordering operators answer a replayed result from its bounds — its least and greatest value and whether one is NULL, settled once for each result — rather than comparing the row with each value: `WHERE a.x >= ALL (SELECT b.x FROM t b WHERE b.g = a.g)` over 64,000 rows in 10 groups took 5.2 s and takes 0.6 s, and 1.3 s on real (2026-10-25, Release).
Its two equality forms, `<> ANY` and `= ALL`, answer a result read a second time from its distinct non-NULL values, hashed at the type the pair compares in as an `IN` subquery's probe set is, while a result read once is walked, which is cheaper than hashing it.

### An unindexed correlation reads its table once

A per-row plan whose base-table source no index can seek, but whose WHERE pins one of its columns to a value fixed for the execution — `b.g = a.g` over an unindexed `g` — reads that table once per statement, bucketed by the column, and each execution takes its key's bucket as the rows its scan would have yielded (`Selection.TryReadCorrelatedPartition`, keyed on `StatementContext.CorrelatedScanPartitions`).
The partition is built from the scan's own row stream, so its locks, snapshot, row-level security, `STATISTICS IO` and index usage are the scan's, charged once; every conjunct stays in the residual WHERE.
It takes one equality of one value, whose bucket keeps the scan's order, which a body without ORDER BY reads (a `FOR XML PATH('')` concatenation, a bare `TOP 1`), and declines for a column whose values could fail converting to the probe's type, a locking or fencing plan, and a probe the seek itself declines (NULL, a collation conflict).
A probe reading the outer row builds the partition on its first execution; one fixed for the statement waits for a second, and a write to the table between two executions sends the next to the scan, so a statement writing the table as it reads reads its rows as the writes leave them.
An ascending ORDER BY the clustered key delivers would walk the whole order per outer row instead (`TryApplyOrderedScan`), so a correlated read pinning no prefix gives the walk up for the partition and a sort, which meets ties in the walk's order.
Real reads such a table once too, into a hash or a spool its plan probes per outer row (probed 2026-10-26 against SQL Server 2025: `STATISTICS IO` reports two scans of the table for a correlated count grouped over it, the outer query's and the subquery's, and a 500-scan worktable beside them for the `FOR XML PATH` form).
Measured 2026-10-26 (Release) over 20,000 rows in 500 groups: the grouped `FOR XML PATH` concatenation took 1.35 s and takes 0.17 s, against real's 58 ms; a correlated `COUNT(*)` per group 1.41 s and 0.12 s, against 20 ms; with the subquery ordered by the clustered key 1.85 s and 0.19 s, against 116 ms.

## An equi-correlated body switches to a hash semi / anti-join

A correlated `EXISTS` / `NOT EXISTS` / `[NOT] IN (SELECT …)` re-executes its inner plan per outer row.
Past **128 evaluations within one statement** the site executes a **decorrelated key plan** once instead — the same body with its correlation equalities removed and its projection replaced by the inner columns those equalities named — and every later row probes the result (`Parser/SemiJoinIndex.cs`, `Parser/Selection.SemiJoin.cs`).
An `IN` compares a row with the values under its key, hashed once a second row asks for a key of more than eight.
Where listing a body's values fails, the body is read for a row only as far as the row's match, as real reads it for a few rows, and a body whose test of its own rows fails for one of them fails once sixteen have asked.
`= ANY` is an `IN` and `<> ALL` a `NOT IN` from the parser on; the other quantified forms keep their per-row comparison.

**Eligibility is classified once at parse** and captured in the plan (so it is value-independent and survives the plan cache).
The WHERE has to split into *correlation equi-conjuncts* — `<bare column of this body> = <enclosing-scope expression>`, the value side taking the same stability rule an index seek's probe does and naming at least one enclosing column — plus a residual reading only this body's own sources.
Everything that reads the row set as a whole declines, because the body's answer would then depend on *which* rows the correlation kept: `DISTINCT`, `TOP` / `OFFSET` / `FETCH`, `GROUP BY` / `HAVING`, an aggregate, a window, an `ORDER BY`.
So does a correlated reference anywhere but those conjuncts — a residual conjunct, a JOIN `ON`, the projection — and a key pair whose types `TryPromoteComparableKeyTypes` won't settle (the same gate the equi-join hash buckets rest on, so a bucket means what evaluating the `=` meant: collation folding, ANSI trailing-space padding, cross-width promotion).

A correlation conjunct may also be the **NULL-matching** form EF Core writes when it compares two nullable columns, `i = o OR (i IS NULL AND o IS NULL)` (either order within each part), over a bare body column `i` and a bare enclosing column `o`.
It is TRUE exactly when the two are equal or both NULL — a NULL on one side only leaves UNKNOWN OR FALSE — so the key plan keys it like an equality whose NULL is one more key value (`SemiJoinShape.NullMatches`): the build keeps that component's NULL and a NULL outer probes for it, where a plain `=`'s NULL keys nothing.

**The switch is adaptive**, mirroring `EquiJoinSeekOrHash`'s philosophy.
Below the threshold nothing changes, so a small outer never pays a build it can't amortize.
Past it, an inner the per-row path **seeks** (a lone base table with a key / index leading on a correlation column) keeps running per row until the outer reaches a quarter of that table's row count — the build costs one pass over the whole table while the per-row path pays only for the rows each key selects, the same conservative 4:1 crossover the join planner uses.
An inner with no such index is a scan per outer row and takes no delay.

**A fan-out-aware crossover was built and measured out** (2026-08-05): the delay assumes each key selects about one row, and both a key-count probe on `HeapSeekCache` and an ordinal carried on `SemiJoinShape` were tried as the estimator for the real fan-out.
Neither helped, measured against a control binary: the shape that prompted it (`delete.exists_73k`) correlates on `Sales.Orders`' primary key, so its fan-out is 1; and where fan-out is genuinely high the build loses anyway — `corr.not_exists` (663 Customers over 73k Orders on `CustomerID`, fan-out 111) flips onto the build and regresses from 40.31 ms median to 45.31.
The model misses an asymmetry: the seek cache persists across executions while the decorrelated build re-runs every statement, so a per-row seek is cheaper than its row count says, and a crossover that improves on the constant has to price that in.
**Settled — don't re-pitch:** measured with no gain, and real's own operator choice for these shapes is a cost-model decision it doesn't guarantee, so there is no fidelity reason to revisit it either.
Only the ordinal remains; real picks a set-based operator for each of these shapes (a Merge Join for the ordered-key semi-joins, a Hash Match left anti semi join for the 663-row outer, a Nested Loops over the seeks for a small `IN` drive side, probed 2026-08-05 with `SET STATISTICS XML ON`).

**The one-shot execution runs under the correlation latch** the outer-independence probe already owns (`OuterRowProbe`): a key plan that consulted the outer row — a correlation hidden inside a nested subquery, which the parse-time classification doesn't see into — or that drew a per-call-varying built-in declines the site for the rest of the statement, and the row that triggered the build falls back to its own per-row execution.
An error raised while building declines the same way rather than surfacing, so the per-row path stays the one that decides whether a row's inner result raises: this transform reads rows a short-circuiting per-row evaluation might never touch, but it never converts that into an error the query didn't have.
Real, which filters the inner table as it joins it, does fail for a row no outer row comes to: `WHERE EXISTS (SELECT 1 FROM i WHERE i.a = o.a AND 10 / i.z > 0)` is Msg 8134 for 200 outer rows over one bad `z`, though it answers for a few outer rows, under an `OR`, in a `CASE` and in a `SET` (probed 2026-12-31 against SQL Server 2025).

**NULL rules** (probed against SQL Server 2025 as the four forms × NULL outer key × NULL inner key × NULL inner projection matrix, and identical to what the per-row path already answered):

- A row whose **inner** key has a NULL component is dropped while building — `NULL = NULL` is UNKNOWN, so it equi-matches no outer key, a NULL one included — except in a NULL-matching component, where the NULL is a key.
- A NULL **outer** key selects no inner row: `EXISTS` false, `NOT EXISTS` true, `IN` false, `NOT IN` true — except in a NULL-matching component, where it selects the inner rows whose key is NULL there.
- `IN` / `NOT IN` carry **`sawNull` per correlation key**, not globally: a NULL projection under key *k* turns a miss into UNKNOWN only for the outer rows whose key is *k*. A key no inner row carries is a definite miss (false / true) however many NULLs the other keys' groups hold.

### A NULL left side settles on the inner's emptiness

`x IN (S)` is an OR of `x = s` over S, so a NULL left side has no bearing on the answer beyond whether S is empty: an OR over no elements is FALSE whatever `x` is, and one over a non-empty S is UNKNOWN because every comparison against NULL is.
`InSubqueryExpression.NullLeftSide` reads exactly that — `negated` (FALSE for `IN`, TRUE for `NOT IN`) when the body produced no row, UNKNOWN when it produced any — through the same three sources of inner rows the value path uses, so the decorrelated per-key index, the statement's materialized memo and the per-row execution all answer identically.
Per correlation key, a key no inner row carries (a NULL-component key included) is the empty case.

Probed against SQL Server 2025 (2026-08-05): `NULL IN (SELECT v FROM t WHERE 1 = 0)` is `F` and `NULL NOT IN (…)` is `T`, the same pair over a non-empty body is `U` in both directions, and a body whose only row is NULL is non-empty and therefore `U`.
A `TOP 0` body and a `(VALUES …) WHERE 1 = 0` body are two more ways to be empty.

**The emptiness probe doesn't project.**
Real needs the body's *shape* and not its values, so a projection that raises answers anyway: `NULL IN (SELECT 1/0 FROM <non-empty>)` is UNKNOWN and `EXISTS (SELECT 1/0 FROM <non-empty>)` TRUE, aggregates, windows, `DISTINCT` and a `TOP … ORDER BY` body included (probed 2026-09-25).
`Selection.HasAnyRow` asks a plan for that: it marks the plan on `BatchContext.ExistenceProbe` while draining it, and a SELECT body so marked projects nothing unless an `ORDER BY` reads the projection; its WHERE, joins, `HAVING` and row limit still run, so a raising **WHERE** or `HAVING` raises on both.
The probe leaves the uncorrelated-subquery memo alone, since a later non-NULL left side needs the values.
An `EXISTS` body's bare `*` isn't expanded at all, so a grouped body may select it (`EXISTS (SELECT * FROM t GROUP BY a HAVING COUNT(*) > 1)`), while any other select list — a column, `t.*`, an expression, a set operation's branch — is still judged against the grouping, Msg 8120 for an ungrouped column (probed 2026-10-16 against SQL Server 2025).

### The hashed `IN` probe

An uncorrelated `IN (SELECT …)` materializes its inner column once — non-NULL values in row order, plus a `sawNull` flag — and builds a `HashSet<SqlValue>` over them, so the per-row membership test is a lookup rather than a walk of the inner result.
`SqlValue`'s own `Equals` / `GetHashCode` pair carries the collation semantics (case folding, ANSI trailing-space padding), so the hash agrees with the `=` the walk would have run.

The probe set is built only where promotion stays inside one type family (same `SqlTypeCategory`, neither side LOB, category not `Other`), so coercing a value to the common type is a widening rather than the value-dependent conversion a cross-family pair runs.
That matters for error fidelity: `int IN (SELECT <varchar column>)` has to raise its Msg 245 from the comparison, in row order, not while a probe set is being built — so that pair declines the hash and takes the walk.
A `datetime` beside a `datetime2` or `datetimeoffset` stays in one family yet declines too, since `=` reads the `datetime` at its exact 1/300-second value, which no converted key holds ([`joins.md`](joins.md#equi-join-fast-path)).
The set is also keyed by the LHS type it was built against; an LHS of any other type (a `sql_variant` row, a runtime-narrowed value) falls back to the walk for that row.
A correlated `IN` keeps the per-row streaming walk, short-circuiting on the first match, until the semi-join switch above or [the lookup by value](#a-few-rows-ask-a-large-in-body-one-by-one) takes over.

### A small uncorrelated `IN` set drives the read

An uncorrelated `col IN (SELECT …)` whose materialized set is at most **64** non-NULL values exposes them to the index seek as an equality family on `col`, so a read whose subject column **leads** some key / index *drives from the values* — one seek per value — instead of scanning the outer and probing every row against the hash.
It is the same family a written `IN (1, 2, 3)` list decomposes into, and it rides the seek's existing per-column probe expansion.

The values only exist once the body has run, so the seek planner asks the conjunct for its subject first (an indexable, key-leading column of the source it is narrowing) and materializes only then — through the statement's own subquery memo, so the per-row evaluation reads the same values rather than running the body twice, and a **correlated** body simply records itself as per-row there and declines.
`NOT IN` never drives (its matches are the complement).
NULL values are left out of the probes — they equi-match nothing — and the `IN` conjunct stays in the residual WHERE like every other matched conjunct, which is what keeps the three-valued answer exact for the rows the seek selected and makes the rows it skipped ones the predicate answered FALSE or UNKNOWN for anyway.
A set of nothing, or of NULLs alone, names no row, and none is read, so a clean-up with nothing to do, `DELETE t WHERE id IN (SELECT …)`, reads none of `t`.
The uncorrelated scalar subqueries of the other conditions run all the same, for real has their values, and raises what they raise, before it reads a row; over a table without rows, where real does too, they aren't run here (probed 2026-12-29).

One value for every 64 of the table's rows drives, between 64 and 1,024 of them (`DrivingValueCap`), so that a page of ids, `WHERE id IN (SELECT TOP (100) id …)`, seeks each: over 40,000 rows 100 ids went from 4.7 to 0.4 ms and 620 from 4.9 to 1.9, and by a foreign key of 20 rows a value 100 went from 4.7 to 1.9 and 620 stayed level (measured 2026-12-28).

Measured on WideWorldImporters (`Sales.Orders.CustomerID IN (SELECT … FROM Sales.Customers WHERE CustomerID IN (801, 802, 803))`): **17.3 ms → 0.2 ms**, against 1.4 ms live.

**An `EXISTS` drives the same way**, where nothing else gives the read a seek of no more rows than the cap (`SeeksMoreThan`) and its body correlates on one equality with a column leading a key or index: the site's decorrelated key plan ([above](#an-equi-correlated-body-switches-to-a-hash-semi--anti-join)) is built before the outer is read rather than past the per-row threshold (`SemiJoinProbe.BuildFirst`), and its keys, up to the same cap, become the column's probes, while the per-row evaluation probes the same build.
A body of no more rows than the cap is always built first, and a larger one only where a filter or a join of its own may leave it few keys: as the only predicate wherever the scan would have come to build it, beside others, which may leave the scan few rows to ask it of, where its tables hold no more rows than the outer.
The build declines as the switch's does — an error, a body reading the outer row, a per-call-varying built-in — and so does a correlation with more than one key column or one matching NULLs, leaving the scan.
Over 100,000 rows, `SELECT … WHERE EXISTS (SELECT 1 FROM s WHERE s.k = o.id)` with three rows in `s` reads about 10 pages, as on real, where the scan read 2,269 (measured 2026-12-29).

**Either may be one side of an `OR`** whose other sides seek, `WHERE id = 5 OR id IN (SELECT …)`: its values join the [union of seeks](indexes.md#union-of-seeks-a-cross-column-or) once each other side is seen to seek.
Over 100,000 rows a `DELETE` by an `EXISTS` that finds nothing took 38 ms and takes 0.07, one with `AND customer < 100000` beside it 60 and 0.1, and the `OR` 48 and 0.07, real taking 0.3 for each (measured 2026-12-29, Release).

**A write drives as a read does**: a single-table `UPDATE` or `DELETE` (`Selection.SeekMutationTarget`) and an aliased or joined one alike, over a target of more than 64 rows, since over fewer running the subquery first cost more than it saved (a `DELETE` over an empty table, 3.8 → 4.7 µs).
Django's related-filter `UPDATE … WHERE id IN (SELECT U0.id …)` updating one row of 1,000 went from 168 µs to 8.6 µs, and the same write as an `EXISTS` from 432 µs to 8.5 µs (measured 2026-10-08, ADO.NET, one case per process, median of three).
`SubqueryDrivenWriteTests` runs each shape against a keyed table and an unindexed copy and compares what the two send and leave behind.

### A few rows ask a large `IN` body one by one

`x [NOT] IN (SELECT col FROM t [WHERE …])` over a column that holds no NULL and leads a key or index is answered for the first rows by a seek of `x` in it, as real's nested loop answers it, and only past 128 rows, or one for every 64 of the table's, by listing the column once for the statement (`Selection.ValueLookup`).
A table of up to 256 rows is listed at once, and so is a body whose comparison no index is sorted by.
Nor is such a body run for the values to [drive](#a-small-uncorrelated-in-set-drives-the-read) a read from where an index tells they are too many, or another condition seeks few rows.
Over 100,000 and 200,000 rows `WHERE id = 77 AND id NOT IN (SELECT order_id FROM lines)` took 45 ms and takes 0.03, twenty rows of a customer 75 and 0.3, and `IF 77 IN (SELECT id FROM orders)` 18 and 0.14, real taking 0.35 for each (measured 2026-12-29, Release).
A miss in a column that holds a NULL anywhere has the values listed, since one there leaves it UNKNOWN, save in a filter's plain `IN`, which only asks for TRUE.

**A body that reads the outer row other than by an equality** is asked for the one value too, `WHERE v IN (SELECT u.v FROM u WHERE u.id < t.id)`: it lists its values anew for nearly every row, where real joins by the value and asks the rest of each match.
The site lists them for sixteen keys first, and goes on replaying them where few keys serve many rows (`UncorrelatedSubqueryCache.ListsAnew`); the lookup then seeks an index, or reads the table once into a [partition](#an-unindexed-correlation-reads-its-table-once) by the value.
A body goes on listing where the read keeps its locks, and where what it asks of its own table alone fails for some row, which is asked once for the statement, since the lookup would pass that row over.
Over 5,000 rows on each side `v = ANY (SELECT u.v FROM u WHERE u.id <> t.id)` took 7.8 s and takes 45 ms, `s IN (…)` of a range and an inequality 7.8 s and 0.47, and `v IN (…)` of a range 0.74 and 0.28, real taking 3 to 6 ms (measured 2026-12-31, Release).

### Divergences

The materializing first execution reads the inner plan to completion, where the pre-existing per-row walk short-circuited on the first match.
A runtime error carried by a *later* inner row therefore surfaces where a lucky early match used to hide it — which is the more faithful direction, since real materializes the subquery once.

Probed 2026-10-01 and 2026-10-03 against SQL Server 2025:

- **Msg 8153 from a quantified comparison.** `id > ANY (SELECT k …)` and `id < ANY (…)` over a subquery holding a NULL send the NULL-elimination warning on real, which runs them as an aggregate over the subquery — over a three-row outer table, though not over a one-row one; `= ANY`, `> ALL`, `0 > ANY` and `IN` don't, so which shapes warn follows real's rewrite rather than a rule the simulator models.
  **Settled — don't re-pitch:** real itself doesn't guarantee the warning — it rides an optimizer rewrite that the outer table's size turns on and off.

Set ops (`UNION`/`UNION ALL`/`INTERSECT`/`EXCEPT`) are legal in every subquery context (via `Selection.Parse` → `ParseQueryExpression`), so EF Core 7+'s TPC shape (UNION ALL in a derived table) ships end-to-end.
An `EXISTS` reads no select list, except that an `INTERSECT` or `EXCEPT` in it compares what both sides select (`BooleanExpression.ComparesItsRows`): `EXISTS (SELECT s.a EXCEPT SELECT t.a)` is the comparison that takes two NULLs for equal, a `MERGE`'s `WHEN MATCHED` condition more often than not (probed 2026-12-27 against SQL Server 2025).
A branch's own `TOP … ORDER BY` ahead of a set operator — `WHERE g IN (SELECT TOP 1 k FROM u ORDER BY k UNION SELECT 3)` — orders that branch alone, as in every nested query (see [`query.md`](query.md#pagination-offset--fetch)).

Set-op semantics themselves (dedup rules, NULL-equality in set-op matching, precedence, ORDER BY placement) are covered in [`query.md`](query.md).
