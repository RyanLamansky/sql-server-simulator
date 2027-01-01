# JOINs / APPLY

INNER / bare `JOIN` (= INNER) / LEFT [OUTER] / RIGHT [OUTER] / FULL [OUTER] / CROSS / CROSS APPLY / OUTER APPLY.
Multi-table chains compose left-to-right.
ON-predicate UNKNOWN excludes.
APPLY is the lateral form: the right side is re-executed per outer row and takes no ON clause.
Its right side may be a plain table or view too, which real accepts as a join with nothing to correlate (probed 2026-10-02 against SQL Server 2025).
Execution lives in `Selection.Execution.Joins.cs`.

## Comma-separated FROM (ANSI-89)

`FROM a, b WHERE a.id = b.id` parses as a sequence of explicit-join chains spliced with `JoinKind.Cross` joins.
Each comma starts a fresh chain via the same `ParseExplicitJoinChain` helper the JOIN-keyword loop calls, so any explicit JOINs *within* a chain bind before the cross-splice.

A chain with a `RIGHT` or `FULL` join in it is a [group](#parenthesized-join-groups), as if written in parentheses, since it keeps rows its own left side has no match for before the comma multiplies what it comes to: `FROM o, r FULL JOIN s ON …` is `o CROSS JOIN (r FULL JOIN s)`, where folding it in one with `o` lost rows of `s` (probed 2026-12-29 against SQL Server 2025).
Every other chain folds left-deep with what is ahead of it, which comes to the same rows.

A chain is a scope of its own: an `ON` or an `APPLY` body in `FROM a, b JOIN c ON …` sees `b` and `c` but not `a` — see [the scope of an `ON` and an `APPLY` body](#the-scope-of-an-on-and-an-apply-body).

### Cross→Inner equi-join rewrite

A bare `JoinKind.Cross` (from either a comma or an explicit `CROSS JOIN`) carries no ON predicate, so `ApplyJoin` never computes an equi-plan for it — it would always fall to the O(L×R) nested loop, even when WHERE carries a clean `a.k = b.k`.
`RewriteCommaJoinsToEquiJoins` (run once at parse time, inside `BuildSqlProjection`, so the rewritten `joins[]` is captured in the cached plan) closes that gap: for each Cross level with no ON and a re-enumerable (non-lateral) right side, it scans the WHERE conjuncts for equi-keys connecting a prior source to that level (the same `TryExtractEquiKey` classifier the explicit-JOIN equi-plan uses), synthesizes them into an ON via `BooleanExpression.And`, and flips the level to `JoinKind.Inner`.
It then rides `EquiJoinSeekOrHash` / `HashEquiJoin` exactly like an explicitly-written `INNER JOIN … ON`.

`FROM a, b WHERE a.k = b.k` ≡ `a INNER JOIN b ON a.k = b.k` — the textbook inner-join ON/WHERE identity.
**Correctness is anchored by the residual invariant**: every pulled conjunct *stays* in the WHERE excluders (never removed), so flipping Cross→Inner can only drop rows the WHERE would drop anyway.
The post-WHERE result is therefore provably unchanged regardless of outer joins elsewhere in the chain — converting a `Cross` level mixed with a preceding LEFT JOIN's null-extended side, or feeding a later LEFT JOIN, leaves the surrounding outer-join semantics intact.
An `INNER JOIN` whose own `ON` holds no equality takes one the same way, and a later inner join's `ON` gives one as the WHERE does, keeping it too: `a JOIN b ON b.p > 0 JOIN c ON a.w = b.p` joins a and b by the equality, and so does the outer join a condition on its NULLs makes an inner one (`InnerWhereUnmatchedRowsFail`, which runs the rewrite again).
Over 900 rows and 700 each was their product, 110 ms with the equality in the WHERE and past 10 seconds beside a third table, against 0.7 and 126 with it (measured 2026-12-30).
Only equi-keys are pulled; a non-equi WHERE term (`b.id > 10`) stays a post-join filter, so the synthesized ON's residual count is 0.
A derived-table right side after a comma keeps its `LateralPlan` at parse time, so the parse-time pass skips it; the rewrite runs again once the [materialization below](#deferred-sources-materialize-once-per-enumeration) has its rows in hand (`MaterializeAndJoin`), as it does for the sources of an `UPDATE` or `DELETE`, whose target joins the FROM as a `Cross` level when the FROM leaves it out: `UPDATE o SET … FROM s WHERE s.k = o.id`.
Without it each was the product of its sides: over 20,000 rows and 1,000, 1,500 ms for the derived table and 6 seconds for the write, both under 40 with it (measured 2026-12-29).

The rewrite reads the **written order**: a level whose every WHERE partner is written to its right has nothing to key on yet and stays `Cross`.
A comma list written out of join order (`FROM t51, t29, t31, t55 WHERE a51 = b31 AND …`) therefore keeps levels that multiply the rowset by a whole table each; the execution-time [reorder](#join-order-reorder) is what connects it.

## Exposed names

Two sources in one FROM clause may not share an exposed name (`AddSource` in `Selection.FromClause.cs`, probed 2026-09-26 against SQL Server 2025).
An unaliased table, view or catalog view exposes the last part of its name, so `t`, `dbo.t` and `s.t` all collide; an alias, and a CTE referenced without one, is a correlation name; an unaliased rowset function (`OPENJSON`) exposes nothing.
Which of the three messages real raises depends on whether each side is a correlation name, and a MERGE whose source shares its target's exposed name raises its own.
An `UPDATE`'s or `DELETE`'s target joins the rule when it is written with more than one part: `UPDATE dbo.q … FROM u q` is Msg 1012, unless the clause reads `q` itself under another alias, which is then the target; a target of one part is an alias in the clause before it is an object's name, a view's or CTE's too (`Simulation.AliasedTargetIndex`, probed 2026-12-29).
The check runs as each source joins the list, across parenthesized groups and APPLY alike, so the first collision in written order is the one reported.
It ends the statement's binding: an earlier join's `ON` error reports ahead of it and nothing after it does (`FROM t JOIN u ON nosuch = 1 JOIN u ON 1 = 1` gives Msg 207 then Msg 1013, probed 2026-09-27) — see [`errors.md`](errors.md#a-statements-whole-binder-report).

### Divergences

- An alias spelled as its own table's last part (`FROM t t`) reads as no alias, so a collision with it is reported as the table's rather than the correlation name's.

## The scope of an `ON` and an `APPLY` body

An `ON` binds against its own chain's sources up to and including its join's right operand, and an `APPLY` right side — a body, a rowset function's arguments, a `VALUES` row — against its chain's sources to its left (probed 2026-10-08 against SQL Server 2025).
Neither sees an earlier comma-separated item (Msg 4104 qualified, 207 not), an enclosing group's sources, or a source joined after it.
So `a JOIN b ON x = y JOIN c ON c.id = a.id` with `x` in `a` and `c` reads `a.x` rather than raising Msg 209, a subquery in the `ON` correlates through the same scope, and a name the scope lacks binds to an enclosing query even when a later source carries it; a joined `UPDATE` / `DELETE`'s target, appended when its `FROM` doesn't name it, is outside every `ON`.
The `WHERE` and the clauses after it see every source, where the same `x` is Msg 209.

Everything after the parse — the output keys, the planner and its seeks, the per-row tuple resolver, a correlated body's outer resolver — resolves a name across the whole FROM clause, and giving each of them a scope of its own is the road not taken: `Selection.PartialScopeBinding` instead qualifies each name a source outside its scope also carries by the source that bound it, so reading it across the whole clause agrees.
A new parse site binding against part of a FROM clause takes its resolver from `PartialScopeBinding.ResolverOver` and collects into `ParserContext.PartialScopeReferences`, or its names are read across the whole clause.

A name bound to an unaliased rowset function, which exposes none, is qualified by a name `Pin` gives that source and no query can write, so `FROM OPENJSON(…) JOIN c ON value = '1' JOIN (SELECT 1 AS value) z ON 1 = 1` answers as on real (probed 2026-10-08 and 2026-10-17 against SQL Server 2025).

**Divergence** — an enclosing query's name qualified by an exposed name a later source of the subquery repeats can't be written as a qualified name, so it still resolves across the whole FROM clause: `o.oz` in `… ON a.id = o.oz JOIN e o ON …` reads the outer `o` on real and `e`'s column here (probed 2026-10-08 against SQL Server 2025).

## Parenthesized join groups

`FROM A LEFT JOIN (B JOIN C ON c1) ON c2` — a **parenthesized join expression as a join operand**.
The group is a *grammar grouping*, not a derived-table scope: `B` and `C` keep their own qualifiers and resolve outside the parens (the outer `ON` and the SELECT list reference `B.*` / `C.*` directly, unlike a `(SELECT …) x` derived table).
It changes associativity from the default left-deep fold — the interior `ON c1` binds first, then `ON c2` joins the accumulated left spine against the *whole group*, and an outer-join miss NULL-fills **every** group member (both `B` and `C` read as typed NULL).
Semantics probed against SQL Server 2025.

**Parsing** (`Selection.FromClause.cs`).
`NextSourceIsJoinGroup` peeks one token past the source's opening `(`: a `SELECT` marks a derived table and `VALUES` a table-value constructor (both keep their existing paths); anything else is a join group.
`ParseJoinGroup` recurses into `ParseExplicitJoinChain` over the *same* flat `sources[]` / `joins[]` lists, so the group's members occupy their own slots.
Two positions accept a group:

- **Leftmost operand** (`(A JOIN B ON x) LEFT JOIN C …`) splices directly into the spine with no marker — a left-deep spine already groups its left operand, so a left-side group is a no-op.
- **Right operand** (`A LEFT JOIN (B JOIN C ON c1) ON c2`) is the associativity-changing case.
  The connecting `JoinSpec` records `GroupCount` (the group's source count) and is inserted *ahead* of the interior joins the recursion appended (at the pre-recursion `joins.Count`, since the flat `joins.Count == sources.Count − 1` invariant doesn't hold mid-parse of an enclosing group).

**As an `APPLY`'s right side**, `a CROSS APPLY (b JOIN c ON c.k = a.k)`, a group sees the row it is applied to in its `ON`s, bodies and functions' arguments, as an enclosing query's (`JoinSpec.AppliedTo`), and is joined anew for each that reads other values than one before it (`GroupApply`; probed 2026-12-31 against SQL Server 2025).
One over tables alone under `CROSS APPLY`, without a `RIGHT` or `FULL` join, goes on from the left side's chain instead and is planned with it.
An `OUTER APPLY` of tables that reads its left row reads them whole for each, where real joins them all at once.

**Without parentheses** a join may nest the same way: `A LEFT JOIN B JOIN C ON c1 ON c2` is `A LEFT JOIN (B JOIN C ON c1) ON c2`, any depth deep.
When a join's right source is followed by another join keyword instead of its `ON`, `ParseJoinClauses` recurses (`nested: true`) and the connecting `JoinSpec` takes the `GroupCount` the parenthesized form does; inside it, an `ON` after a `CROSS JOIN` or `APPLY` belongs to the enclosing join and ends the recursion.
A parenthesized right source is followed the same way (`A JOIN (B JOIN C ON c1) CROSS APPLY f(B.x) g ON c2`; probed 2026-12-28 against SQL Server 2025).

**Each `ON` binds only its own join's sources** — the slot range `JoinSpec.ScopeStart` .. `ScopeEnd`, which starts at the current comma item or group.
Naming an earlier comma item (`FROM a, b JOIN c ON c.id = a.id`), an enclosing group's table from inside it, or a table that appears later in the chain is Msg 4104 on real; `WHERE` still sees every source (probed 2026-09-24 against SQL Server 2025).

A group must contain at least one join — a parenthesized single source (`(t)`) is Msg 102 (`near ')'`), matching real.
A group takes **no alias**: `(…) AS x` → Msg 156 near `AS`, `(…) x` → Msg 102 near the name.
A comma inside the parens (`(A, B)`) is Msg 102 near `,` (real rejects it too).

**Execution** (`Selection.Execution.Joins.cs`).
The fold is generalized to `EnumerateFoldRange(sources, joins, start, count, …)` over a contiguous slot range — the whole FROM at the top level, and each group's interior when materialized.
A level whose `JoinSpec.GroupCount > 1` routes through `GroupJoin`: it materializes the group's interior fold once (uncorrelated to the left — a group can't correlate to the join's left side, matching real) into per-slot-range snapshots, then nested-loop joins the left spine against them by the connecting join's kind.
LEFT/FULL emit unmatched-left rows with the whole range NULL-filled; RIGHT/FULL emit unmatched group rows with the left spine NULL-filled.
Nesting recurses (`A LEFT JOIN (B JOIN (C JOIN D …) …) …`).
Because a group spans multiple slots per join level, `ContainsJoinGroup(joins)` bypasses the flat left-deep optimizations (comma→equi rewrite, `MaybeApplyIndexSeek`, `TryApplyOrderedScan`) — the equi-join fast path is skipped for group levels; interior single-source joins still take it.
Correctness over a rare, typically tiny shape (SSMS's Table Designer partition-metadata query is the motivating consumer — all-empty catalog views).

## JoinDriver

`JoinDriver` is a fold over `joins[]`: the leftmost rowset is wrapped with each join's operator in turn to produce the final enumerator.
`ApplyJoin` picks the operator per join level — and is the single point where the strategy (hash vs nested loop) is decided.

**Cancellation inside the fold.**
Every join operator polls the execution's cancellation once per row it reads from its left (`BatchContext.ThrowIfCancelled`), and the fold's leftmost source every 32nd row it yields (`BatchContext.PollCancellation` in `EnumerateLeftmost`), so a `CommandTimeout` or `Cancel()` interrupts a long fold — or a single-source statement, whose only level is the leftmost — instead of waiting for the statement boundary.
The join operators look on every row because one left row can cost a whole right-side scan; the leftmost strides because a scan's rows are cheap and the look reads through the connection, and the stride's counter lives on the batch so a source read a row at a time — a recursive CTE's member, a correlated inner plan — still reaches it.
See [`control-flow.md`](control-flow.md#waitfor-delay) for how the interrupted statement surfaces.

### Equi-join fast path

`TryPlanEquiJoin` splits an INNER / LEFT / RIGHT / FULL ON predicate into equality keys plus a residual of everything else.
A key is a `left.col = right.col` conjunct (bare-column `Reference`s, each classified by a single `FindSourceColumn` lookup), or a column of the level's source equated with an expression computed over the sources left of it (`TryExtractComputedEquiKey`: `b.id = a.id + 1`, `b.d = DATEADD(day, 1, a.d)`) through nodes that answer the same however often they are asked, a T-SQL function's call among them.
Only the bare pairs steer the join order; a computed key is hashed once per left row, or read as the per-outer seek's value, where the nested loop evaluated it for every pair.
Measured 2026-10-25 (Release, the faster of two runs): 4,000 rows joined to themselves on `b.id = a.id + 1` took 2.1 s and take 17 ms, and an `UPDATE … FROM` over that join 2.1 s and 34 ms.
An empty build computes no probe key, so a key that would raise for some left row raises nothing, as under the nested loop and under real's hash join, which doesn't read its probe side past an empty build (probed 2026-10-25 against SQL Server 2025: `a LEFT JOIN e ON e.x = 10 / a.y` over an empty `e` and a zero `y` returns every `a` row).
Nor does a left side without a row have the right's keys computed, so that text no row is compared with is never converted: `t JOIN STRING_SPLIT('a', ',') s ON s.value = t.id` over an empty `t` is no row, and `RIGHT JOIN` over that one table on the left the one row (over a join on its left, or a `FULL JOIN` of some shapes, real computes the keys), where the same join over a `t` keyed on `id` is Msg 245, real seeking `t` by each of the text's values (probed 2027-01-01; `EquiJoinPlan.MaySeekLeft`).
An INNER / LEFT predicate with no equality conjunct of its own but an OR of disjuncts that each hold one — `b.id = a.id OR b.id = a.id + 1` — reads the inner once and buckets it by each disjunct's keys (`TryPlanDisjunctiveJoin`, `CandidateHashJoin`), and a left row judges the whole predicate over the rows any of its keys finds, in the inner's order: 8,000 rows joined to themselves so took 19.6 s and take 40 ms, against real's 61 ms (measured 2026-10-25, Release).
One whose equality computes over the level's own row — `CAST(o.d AS date) = n.d`, `o.id = CAST(s.value AS int)` — goes the same way, its one key computed once per row of each side (`TryPlanComputedJoin`).
A row whose key can't be computed is judged against every row of the other side, so the `ON` raises where the nested loop would have it raise and not where another conjunct rules the pair out first.
One with no equality at all whose `ON` bounds a column leading a key or index by the row before — `o.d >= n.d AND o.d < DATEADD(day, 1, n.d)`, `b.id BETWEEN a.id AND a.id + 2` — seeks that range for each outer row (`RangeSeekJoin`), until the ranges have come to a quarter of what scanning would have read.
A comma list's or `CROSS JOIN`'s WHERE makes either kind of join as well, once the [order](#join-order-reorder) is settled (`JoinCrossesByComparisons`).
Over 100,000 rows, 60 days of a calendar joined to them by such a range took 2.0 s and take under 50 ms, and by `DATEDIFF(day, '2020-01-01', o.d) = n.i` 1.7 s and as little, against real's 9 and 15 ms (measured 2026-12-29, Release).
With ≥1 equi-key, RIGHT / FULL route straight to `HashEquiJoin` (their unmatched-right tracking needs the inner materialized), while **INNER / LEFT go through `EquiJoinSeekOrHash`**, which adaptively chooses between a per-outer index seek on the inner and the hash build:

- It buffers the outer up to `SeekOuterBufferCap` (4096).
  If the outer is worth seeking **and** the inner is a base table whose join key the seek can use (probed once on the first buffered outer row — `NarrowedRows` returns no rows on decline; the decline is value-independent), it seeks the inner per outer row and re-checks the full ON predicate as a residual filter.
  What the ON offers the seek — its conjuncts, the columns it equates and bounds — is collected on the first row and kept (`SeekConjunctShape`), each seek's rows are read without a `FromSource` of their own, and the index usage counters ask the table's indexes once (`IndexUsageAccounting.SeekedIndexMemo`), so a later outer row only evaluates its probes and seeks.
  Measured 2026-10-17 (Release, alternating builds, load average 11–17): a 101-customer range joined to their 303 orders allocates 2.6 KB per outer row where it allocated 4.7 KB, and runs 236–250 µs where it ran 300–320 µs.
  A seek then allocates no requery closures (`CandidateRequery`), no dedup set for a list of up to eight candidates, no qualifier closure where nothing qualifies, no probe enumerator or list and no sort closure over a heap already in key order: the WWI batteries' scalar-UDF and correlated-subquery shapes allocate 34–36% fewer bytes a run (`udf.inline_equivalent` 188 → 120 MB) and spend 5–12% less CPU (2026-10-17, Release, minimum of four alternating rounds at a load average of 11–14).
  The inner's per-`Heap` seek cache builds once and **persists across outer rows and across query executions**, whereas `HashEquiJoin` rebuilds its dictionary every execution — so the repeated small-outer "filter parent, fetch children" shape collapses from a full inner scan per call to a seek (`order.detail` on AdventureWorks: ~290 ms → 0.08 ms after the one-time build).
- "Worth seeking" is an outright cap plus a ratio: up to `SeekOuterRowCap` (128) outer rows the seek always wins, and past it up to the buffer cap the seek still wins when the inner **table** carries at least `SeekInnerRowsPerOuterRow` (4) rows per outer row.
  A seek costs one call per outer row while a hash costs one build row per inner row, so the crossover is a ratio rather than an absolute outer size — a 200-row outer hashes against a 200-row inner and seeks against a 4000-row one.
  This is what lets a reordered chain keep seeking past its first link, where a fixed cap stalled it the moment the driving set outgrew 128.
- An inner that a seek of its own `WHERE` narrowed is sought whole, by the join's key, where the outer has no more rows than that seek listed (`KeySeeksBeat`, `FromSource.Narrowed`) and until the key's seeks have found more, whose remaining outer rows hash the list instead.
  `UPDATE o … FROM c JOIN o ON o.customer = c.id WHERE c.id = 12 AND o.status = 0`, with an index on both columns and half of 100,000 rows of that status, hashed 50,000 of them to find 20, and went from 19 ms to 0.4, real taking 0.36 (measured 2026-12-29, Release).
  It read, and waited on, rows of the status that belong to other customers, too, where real reads the customer's (probed 2026-12-29 against SQL Server 2025: `tools/concurrency/scenarios/join-keys.txt`).
  The leading conjuncts of the `WHERE` on that inner are asked of each row found, so the next link joins as few rows as the list would have given it.
- Otherwise (an outer past the buffer cap, a mid-sized outer against a comparable inner, or an unindexed / non-base-table inner) it replays the buffered outer rows — then the remainder — into `HashEquiJoin`, so a large outer never pays per-outer overhead.
  LEFT keeps its NULL-extend-on-no-match semantic on both paths.
- The driving set is shrunk first by the WHERE pushdown below, which is what makes the per-outer inner seek win for the common filter-then-join shape.

**Building the hash over the smaller side was measured and moved nothing** (2026-08-05): an INNER join at fold level 1 over two un-narrowed base tables, building over WWI's 70,510-row `Sales.Invoices` rather than the 228,265-row `Sales.InvoiceLines`, read 102.2 ms min against the control's 97.4, allocation unchanged at 74 MB — both arrangements compute one key per row of *both* sides, which is the cost the build's row-list appends hide behind.
The `COUNT(DISTINCT …)` per group over that join that prompted it decomposes as 10.6 ms for the bare scan, 49.3 with the join, 81.4 with the `GROUP BY` and 102.5 with the distinct sets, against live's 54 ms at DOP 8, so what is left there is grouping and intra-query parallelism rather than the join strategy.
**Settled — don't re-pitch:** measured with no gain, and which side real builds is its cost model's choice, not a guarantee.

**A join on one integer key buckets by the value itself** (`IntegerKeyed`): equal values of the promoted integer type are equal integers, so a `long` keys the chains exactly as the tuple key would, the build allocates no key array per distinct value, neither side's probe pays the tuple key's hashing and type-tested equality, and the build reads its key straight off each row rather than through the tuple resolver.
Its buckets are sized up front (`DistinctKeysExpected`) from the table's rows where a key constraint or unique index covers the column alone, else from the reciprocal of the density a statistic leading with the column last measured — a capacity only, which a stale figure costs a regrowth.
Measured 2026-10-17 (Release, minimum of six alternating rounds at a load average of 3–13): a bare `COUNT(*)` over `Invoices ⋈ InvoiceLines` 104 → 59 ms of CPU, and the WWI reports hashing that join 7–30% less CPU and 7–9% fewer bytes (`insel.year_join` 103 → 73 ms, `conditional.agg_pivot` 163 → 133, `derived.agg_join_last` 109 → 90).

### Joins nothing reads

A join that can neither add a row nor take one away, whose columns nothing reads, is left out of the plan as real leaves it out (`Selection.UnreadJoins.cs`), so its table is neither read nor locked: `SELECT a.id FROM a LEFT JOIN b ON b.id = a.bid` answers beside a writer of `b`, as does a view over that join read for its `a` columns alone.
What qualifies was mapped on 2026-12-30 against SQL Server 2025, over 120 shapes, by which queries wait for a writer of the joined table:

- a `LEFT JOIN` (or a `RIGHT JOIN` of one source, mirrored) whose `ON` equates every column of a unique key of its right side with something read elsewhere, whatever else the `ON` says — a table's primary key, unique constraint or unfiltered unique index, or what a view, CTE or derived table keeps of one, its `GROUP BY` or `DISTINCT` columns included;
  The comparison has to be the one the key is indexed by (`ComparesAsKeyed`, probed over 13 types of key against 18 of value): any number or string against an `int` key, a `date` against a `datetime2` one; not a `varchar` key read as `int` or `nvarchar`, an `int` one read as `float`, nor either side under a `COLLATE` of another collation, where one value meets several rows.
  A `FOR SYSTEM_TIME` read has no keys, its history repeating them, nor has a view or derived table over one;
- an `OUTER APPLY` whose body answers one row at most — a literal `TOP 1`, a scalar aggregate, a unique key pinned by the outer row — and a `CROSS APPLY` or `CROSS JOIN` whose body always answers one;
- any `LEFT JOIN` or `OUTER APPLY` at all where duplicate rows make no difference: `DISTINCT` without a window, a grouping whose only aggregates are `MIN` and `MAX`, `EXISTS`, and a joined `UPDATE` or `DELETE`.

A `TABLOCK` or `TABLOCKX` hint keeps the table in; no other hint does.
The reads are the ones the projection demand gathers (see [`query.md`](query.md#columns-no-reader-reads)), each join's `ON` a slot of its own there, live while its source is read; the joins are judged from the last to the first, since a later one's `ON` may be all that reads an earlier one's table.
`JoinSpec.IsUnread` carries the answer to every runner of the plan, which takes its sources and joins through `WithoutUnreadJoins`; a new runner does too, or it reads columns their bodies left uncomputed.

**Not modeled yet**: a branch of a `UNION`, `EXCEPT` or `INTERSECT`, or an `IN`'s query, whose duplicates make no difference either; a grouped body whose keys the outer row pins; a parenthesized join group; and a `FAST_FORWARD` cursor's query.

### WHERE pushdown into every base-table source

`NarrowJoinSources` (`Selection.Execution.IndexSeek.cs`, run by all three projectors — row, aggregate and window) attempts the single-source equality / range seek against the statement's WHERE excluders for **each** base-table FROM source, not just the leftmost.
The array is cloned rather than mutated, per the shared-plan contract in [`plan-cache.md`](plan-cache.md).

A probe value naming a **column** is classified rather than refused outright, against the whole FROM the narrowed source belongs to (`MaybeApplyIndexSeek(…, planSources: sources)` → `IsEnclosingScopeReference`).
A name resolving to a **sibling** source of that FROM declines — it isn't readable before the join runs.
One resolving to **none** of them is what the per-row resolver hands to the enclosing scope (`ResolveAcrossTuple`'s fallback), so it is fixed for the duration of one execution of this plan — the plan being what re-executes per enclosing row — and anchors the seek exactly as a variable does.
That classification is what seeks the inner side of a correlated subquery whose own FROM is a join, instead of hash-building it once per outer row: the WWI `SUM` over `Invoices ⋈ InvoiceLines` correlated to `Customers` went **79,316 ms → ~205 ms** (live 214 ms), matching the same body wrapped in a scalar UDF, whose `@c` parameter always passed the stability test.
A single-table mutation keeps the flat refusal (`allowCorrelatedColumnValue: false`) — it has no enclosing scope to read a column from.

**Narrowing any one source is semantics-preserving for every join kind**, because the matched conjuncts *stay* in the residual WHERE — the same invariant the comma→equi rewrite rests on.
A tuple an outer join NULL-extends because the narrowed side lost its match reads that side's column as NULL, so the conjunct that justified the narrowing is UNKNOWN and the tuple is excluded — exactly as it excluded the matched-but-failing tuple before.
That covers the NULL-supplied side of LEFT / RIGHT / FULL and the unmatched-right tail alike.

A source is narrowed by whichever seek shape its conjuncts offer, the cross-column `OR`'s [union of seeks](indexes.md#union-of-seeks-a-cross-column-or) included — that pass reports its deduped candidate count like any other seek, so an OR-narrowed non-leftmost source drives the reorder below on the same terms.
A disjunct naming a **sibling** source (`t.a = 1 OR j.jid = 11`) declines it for the same reason a sibling probe value does.
A source the seek leaves with many rows is filtered further by the WHERE's other sargable conjuncts on it, as one no key can seek is filtered by all of them — see [`indexes.md`](indexes.md#a-seeked-source-is-filtered-by-its-other-conjuncts).

A narrowed source drops its `DataLockPlan`, so it is never re-seeked per outer row by the join; it becomes a small hash build side instead.
Past the leftmost slot the pass skips a source whose lock plan owes a SERIALIZABLE / `HOLDLOCK` phantom fence — the fence is settled inside the seek attempt, so probing every source would change which key ranges a SERIALIZABLE reader locks and when.
The leftmost slot keeps its long-standing unconditional attempt.

A joined UPDATE / DELETE narrows through `NarrowMutationJoinSources`, the same pushdown over every source its target included, gated at every slot including the leftmost — see [`dml.md`](dml.md#joined-row-sources).

### Conditions ahead of a join that may raise

In a query with an `APPLY`, or a join whose `ON` computes or converts something of a row (`JoinSpec.MayRaise`), `TestAheadOfJoins` moves each condition of the `WHERE` to the first join after the sources it reads, which tests their rows before it reads its own (`JoinSpec.Ahead`), or to the join of the one source it reads, which tests that source's rows before computing their key (`JoinSpec.Own`).
`JOIN n ON n.k = CAST(t.s AS int) WHERE ISNUMERIC(t.s) = 1` converts no `'x'`, `FROM t CROSS APPLY OPENJSON(t.doc) o WHERE ISJSON(t.doc) = 1` opens no document that isn't one, and `… CROSS APPLY OPENJSON(o.value) i WHERE o.type = 4` no scalar.
Real places every filter so (probed 2026-12-30 against SQL Server 2025, some 70 shapes, 12,000 random `OPENJSON` queries and 20,000 random joins on converted text); a condition an `ON` makes of one side alone goes ahead of the rest of it too, an inner join's reaching the joins before it, and a `WHERE` over joined rows tests what reads one table first, whatever it costs.
Those made at one place are sorted as one filter's, the cheapest first and the `ON`'s ahead of the `WHERE`'s that cost the same: `ON … AND ISNUMERIC(p.v) = 1 WHERE CAST(p.v AS int) > 1` converts no `'x'`, and `ON … AND CAST(p.v AS int) > 1 WHERE ISNUMERIC(p.v) = 1` does.
A moved condition leaves the `WHERE`, answering once for every row joined to the one it was tested of.
None moves ahead of a `RIGHT` or `FULL` join, which makes rows of its own (it is asked once that join is made), nor does one that calls a user's function or may answer otherwise the second time.

**Not modeled yet**: real reads nothing of one side of a join whose other is empty, so a conversion nothing guards isn't made there; and it derives conditions through a join's equality (`b.r = a.w AND b.r > 0` guards `5 / a.w`).

### WHERE pushdown into a view / derived-table body

A base-table source can be seeked where it stands; a source reading through a *query body* can't, because the filter above it never reaches the scan inside it.
`PushWhereIntoDeferredSources` (`Selection.Execution.PredicatePushdown.cs`, run at the top of the row-source closure ahead of the materialization below, so all three projectors take it) moves the eligible top-level WHERE conjuncts **into** such a body, where the body's own passes — this one included — take them from there.
Recursion needs no loop: the rebuilt body runs the same pass over its own FROM, which is what carries a filter down a chain of views.
Measured on a five-deep chain of WWI views filtered on a key (`WHERE CustomerID = 90` over `Sales.Orders`): **177 ms → 1.6 ms**, and the inline nested-derived-table spelling of the same query **129 ms → 1.2 ms** (0.1× the live server).

The **conjunct stays in the enclosing WHERE**, the same residual invariant the base-table pushdown above rests on — and here it is what makes the push safe for every join kind, because the pushable shapes are all NULL-rejecting.
A tuple an outer join NULL-extends because the pushed side lost its match reads UNKNOWN for the very conjunct that justified the push, and is excluded exactly as the matched-but-failing tuple was.
That is why `IS NULL` is *not* a pushable shape: pushing the anti-join idiom's `WHERE v.col IS NULL` would turn every row the body dropped into a NULL-extended match, which is the one way this rewrite can invent rows.

**Eligible body** — a SELECT-project-filter: no TOP / OFFSET / FETCH, no window, no ORDER BY.
Each reads the row set as a whole, so a filter one level up would see a different one.
A `DISTINCT` body qualifies, since a filter on its columns keeps or drops every duplicate of a row together, and a **set operation** takes the conjunct into every branch whose own shape takes it (`Selection.PushIntoBranches`) — a row the filter drops leaves every branch it came from, whichever rows the operator keeps — so `SELECT x FROM (SELECT DISTINCT k, 10 / (k - 3) AS x FROM t) d WHERE k <> 3` and its `UNION`, `UNION ALL`, `INTERSECT` and `EXCEPT` spellings filter beneath the body, as on real (probed 2026-10-17 against SQL Server 2025, alike under `RECOMPILE`, `MAXDOP 1`, a forced parallel plan, the union and join hints and four index layouts).
Both stay unpushed past the leftmost source of a query run once per enclosing row (`Selection.PushdownReadsWholeRows`): there the body's rows, [materialized once](#deferred-sources-materialize-once-per-enumeration) and narrowed or looked up per run, cost less than the body run again filtered for every run — at the price of the narrowing keeping a row a raising conjunct fails on, where real's pushed filter raises.
A **`GROUP BY` body** qualifies too, for the conjuncts naming an output column that projects one of its **grouping columns** unchanged (`GroupingColumnProjections`): such a filter removes whole groups, and a group the enclosing statement was going to discard contributes to no other group's aggregate — nor to any other group's HAVING, which is evaluated per group.
A grouping *expression* projected as written (`SELECT MONTH(d) AS m … GROUP BY MONTH(d)`) qualifies the same way, the pushed conjunct reading the expression over each row — its value is what puts the row in its group (`GroupingColumnProjections`, matched on the containment rule's `GroupingKey`); a projection merely *containing* it (`MONTH(d) + 1`), one drawing a per-call value, and an aggregate output column decline.
A join body qualifies (the conjunct lands in its WHERE and its own narrowing takes over), as does a body carrying its own WHERE: the two filters become one, [ordered by cost](query.md#the-order-a-filters-tests-run-in).
So **Msg 245** comes of `SELECT code FROM (SELECT code FROM t WHERE ISNUMERIC(code) = 1) d WHERE code = 5` over a non-numeric row, as on real: the two tests cost the same, and the enclosing query's is first.
A pushed conjunct weighs what it does where it is written and as much more as what the body evaluates in place of its columns, so over a column that is `x / d` it comes after the body's `d <> 0`; one that may raise is held back once another before it stays behind; and a join's keys come after all of the body's own.
A set operation's branch reads its column in the operation's type before the conjunct does, where the two differ in kind.
The eligibility is recorded at parse as a `PredicatePushdown` delegate on the plan, which is also how every non-body `LateralPlan` (a multi-statement function, VALUES, OPENJSON, PIVOT, a catalog view, a linked-server query) declines: it carries none.
An inline function's call takes conjuncts as a view's reference does, what its body is having been noted at `CREATE` (`InlineTableValuedFunction.BodyKind`).

**Eligible conjunct** — one whose every column operand resolves to *that* source (a sibling's column isn't in the body's scope, and an enclosing scope's could silently rebind to a same-named body column), in one of the shapes `BooleanExpression.TryRebindOperands` rebuilds: a comparison, `<>` included, a `BETWEEN`, `LIKE`, `IS NOT NULL`, the equality family an `IN` list / OR-of-equalities decomposes into, or a `NOT` over one.
An operand may also compute over that source's columns — `WHERE k % 1000 <> 3` — when it is NULL wherever a column it reads is (columns, literals, arithmetic, unary minus, the conversions and functions like `ABS` and `LEN`), so the rebuilt predicate stays NULL-rejecting; it travels as a `SlotExpression` that runs the written expression over the body's row, each name it reads answered by the body's projection of the column, and reaches a `DISTINCT`, `UNION`, `UNION ALL` or grouped body as a plain column's conjunct does (probed 2026-10-17 against SQL Server 2025, alike under every plan, hint and layout tried) — but no `INTERSECT` or `EXCEPT` branch, where real's answer followed its plan ([`query.md`](query.md#divergences)).
Every other operand has to be row-independent, and is **evaluated once at the push**.
That is what lets a conjunct cross into a view body, whose plan doesn't exist until the reference executes: the conjunct travels as a *template* whose column operands are output-column **ordinals** and whose value operands are already constants — the only two things a body parsed later (in a child `BatchContext` holding none of the caller's variables) can read.
`Selection.ForView`'s wrapper carries the templates to that parse and applies them after the body binds and its permission check runs; the projection plan rebinds each ordinal to its own projection expression, declining an output column that is anything but a plain column projection (identity or rename).
Every decline is silent — the conjunct simply stays where it was written.

Cloned, never mutated, per the shared-plan contract in [`plan-cache.md`](plan-cache.md): the push builds a new `Selection` over the same parse-time tree and a new `FromSource` reading through it, both per execution.
A view's *stored definition* is untouched, so `sp_helptext` and the dependency surfaces (which read `View.BodyText`, not plans) see the view as written.

A body with **windows** takes a conjunct on a plain column that every one of them partitions by (`BuildPushedWindows`), as real's does: `WHERE cid = 17 AND rn = 1` over a view numbering each customer's orders seeks that customer's.
Real moves a `LIKE` on the column too, though it tells apart values that partition as one, so that over `'a'` and `'a '` a `LIKE 'a_'` leaves `COUNT(*) OVER (PARTITION BY nm)` counting the second alone, and so does this (probed 2026-12-29 against SQL Server 2025).
Real moves one under a `COLLATE` of its own as well, to the same effect, which is asked after the windows here.

### A page of a view, a function or a derived table

`SELECT TOP (1) … FROM v WHERE id > @last ORDER BY id`, which EF Core writes over an entity mapped to a view and over composed `FromSql`, reads an index of the view's table in order no further than the page, as over the table itself: `Selection.LimitPushdown` hands the body the order and the number of rows, which its own passes take from there, through views over views.
It asks that the query read the one body alone, without `DISTINCT`, `WITH TIES` or `PERCENT`, sorted by columns the body reads rather than computes — a computed one may be left for its reader to compute, and a body sorting by it would sort NULLs — and that every test of the WHERE went into the body, since the first rows of a body that left one behind aren't the first that pass it.
The query still sorts and counts what comes back.
A filter predicate on the view itself keeps the page out of it.
On 20,000 rows such a page is a hundred times faster than reading the view whole.

### Join-key reduction of a grouped or filtered body

A filter written above a `GROUP BY` body reaches it by name; a filter written on the *other side of a join* to it doesn't, and the body then aggregates every group in the table for a join that can use one of them.
`ReduceBodiesByJoinKeys` (same file, run between the push above and the materialization below) closes that: for a still-deferred grouped source equi-joined on one of its grouping columns, it collects the **distinct values the partner side carries in the joined column** and pushes them below the body's grouping as a membership predicate — real's semi-join reduction.
Measured on WWI's `Customers c JOIN (SELECT CustomerID, SUM(…) FROM Invoices ⋈ InvoiceLines GROUP BY CustomerID) d ON d.CustomerID = c.CustomerID`: filtered to one customer **156 ms → 1.4 ms** (live 3.3 ms), filtered to thirty **200 ms → 31 ms** (live 61 ms), and the joined-UPDATE spelling of the same shape **164 ms → 10 ms** (live 63 ms).
**A plain project-filter body is reduced likewise**, to the keys of a partner of at most `SeekOuterRowCap` (128) rows, where the body's tables hold `ReducibleBodyRows` (256) or more — a view's whatever its size, which isn't known until it is parsed — and outside a query run once per enclosing row, where one materialized body serves every run.
That is EF Core's `Include` under a query filter, `o LEFT JOIN (SELECT … FROM l WHERE l.Tenant = 1 AND l.Deleted = 0) l ON l.OrderId = o.Id WHERE o.Id = @id`: over 20,000 lines of two tenants **5.0 ms → 0.02 ms**, and with a second filtered level **7.0 ms → 0.03 ms** (measured 2026-12-27).
A base table its own conjuncts leave more than 128 rows of takes the keys of a partner they leave fewer of beside those conjuncts (`KeysOfSmallPartner`, in the narrowing pass), so the same query without the derived table no longer hashes the tenant's lines: **1.3 ms → about 0.04 ms**.
Every equality the two are joined on gives a set, so a composite key's columns narrow together, and [the index leaving fewest rows](indexes.md) is sought by whichever serves.
The join takes the partner's rows as they were read for the keys: read again, one another session had since given another key would find the source without its matches.
A partner whose keys are most of the table reduces to itself and is neutral — the WWI report shape filtered to 459 of 663 customers measures the same either way.
A body joined on a grouping *expression* reduces the same way, the key set filtering the expression's value: a point join to `SELECT cust_id / 1000 AS bucket, SUM(amount) … GROUP BY cust_id / 1000` over 200k rows went 48 → 32 ms (measured 2026-10-07; real 9.7 ms) — what remains is the scan, since nothing seeks an expression.

**Legality.** The reduction is *implied by the join* rather than added to it, so unlike the pushdown above it needs no residual copy: the equi-join `ON` stays exactly as written, and for every surviving tuple the body's key equals the partner's, so a body row whose key no partner row carries can match nothing.
The partner may itself be narrowed here by the enclosing WHERE (the same seek `NarrowJoinSources` applies), which is sound for that pass's own reason: those conjuncts stay residual over the whole result, so a partner row they exclude belongs to no surviving tuple.
A NULL partner key is left out of the set — NULL never equi-joins, so no body row it would have kept survives the join anyway.

**The body must not be preserved by an outer join** (`BodyIsReducible`): dropping a row of a preserved side would drop a result row real returns, while dropping one from an inner or NULL-supplied side can only drop tuples the join or the WHERE discarded.
So a `LEFT` join preserves everything left of the source it attaches, a `RIGHT` join preserves the source it attaches, `FULL` preserves both, and `APPLY` declines outright (its right side re-executes per outer row rather than reading a fixed rowset), as does a parenthesized join group.
Each of those declines is pinned by a row-level test whose values real returns.

**The partner has to be a cheap bounded read**: a re-enumerable rowset rather than another deferred body, carrying no `READPAST` (whose skip set is what the two reads would disagree about) and no lock plan whose footprint the extra read would change (a SERIALIZABLE phantom fence, tx-scoped row locks), and fitting the 1024-row cap — past which the reduction declines silently, since a key set that large neither narrows the body much nor stays cheap to carry.
The probe **reads the partner ahead of the join**, which is one extra bounded read of a source the join reads again; for a read that reordering is invisible, and for a joined mutation the partner may be the target itself — where the pre-statement rows are what the enumeration reads however many times it runs (the Halloween reasoning in [`dml.md`](dml.md#joined-row-sources)).
The two reads agree unless another session commits between them, the window READ COMMITTED already leaves open between any two reads of one statement — and `READPAST`, whose skip set makes disagreement the normal case rather than a race, is exactly what the gate above turns away.

The key set travels as one more **template** (`KeySetMembership`) over the same seam the written conjuncts use, so it crosses into a view body's later parse and down a chain of bodies identically.
It is written as a set rather than as the equality family an `IN` list decomposes into, so a body the filter can't seek pays one hash lookup per row instead of one comparison per key per row — and it still *exposes* that family, which is what lets the seek underneath the body probe once per key.
Membership is the `=` operator's own semantics: both sides are coerced to the promotion target `TryPromoteComparableKeyTypes` settles for the joined pair, the same contract the equi-join hash buckets rest on.
A grouped **view** reference reports its eligibility from the updatability rejection CREATE VIEW recorded (`Aggregate` / `GroupBy`) — the body isn't parsed until the reference executes, and that is the only shape metadata available before it is.

A joined UPDATE / DELETE takes this pass too, through `Selection.PrepareMutationJoinSources`, with no DML-specific code: the pass only ever rewrites a deferred body's slot, which the mutation target — a base table the write pipeline addresses row by row — can never be.

### Join-order reorder

`ReorderJoinChain` (run per execution at the end of `NarrowJoinSources`) rebuilds a chain of **INNER equi-joins and `CROSS` / comma levels** in a better order, for two reasons: to drive from a source the pushdown narrowed that the FROM clause doesn't name first, and to connect a comma list the written order leaves as a cross product.
INNER and CROSS joins commute and their ON conjuncts are WHERE-equivalent, so the conjunction of every ON conjunct over the cross product is the result whatever order the sources fold in: any permutation that keeps each conjunct's two sources both placed by the step it attaches to produces the same rows.
Row *order* can change, which is legal without an ORDER BY.
Column resolution is name-based and rejects an ambiguous unqualified name outright (Msg 209), so it is order-independent too.

It reorders the chain's **commuting prefix** — the leading run of `Inner` joins with an `ON` and `Cross` joins without one, up to the first outer join, `APPLY` or parenthesized group.
Whatever follows joins the prefix's rows as a whole, a set no order inside the prefix changes, so the tail keeps its slots and its joins; its ON clauses bind by name, wherever the prefix's sources land.
It engages only when every one of these holds:

- The prefix holds at least two sources.
- Every prefix ON conjunct is either an equality between two **distinct** sources' bare column references with a key-type pair the runtime `=` could promote — an **edge** of the join graph, the level-independent counterpart of `TryExtractEquiKey` — or a conjunct that can move (`SourcesReadByMovableConjunct`): its value depends only on the row it is handed (`ParallelSafe` — no subquery, whose names the walk doesn't see, no module or sequence call) and every column it names binds to a prefix source or to an enclosing query.
  A movable conjunct (`ON a.k = b.k AND b.flag = 1`, a non-equality between two sources) re-attaches at the step that places the last source it reads, or the first join when it reads only the driver or none; anything else declines the whole reorder.
- No prefix source carries a `LateralPlan` (moving it would change how often it runs), no source is a skip-mode placeholder, and no two sources share an exposed name.
- There is a reason to move: a driver (below), or a `Cross` level.
  A pure INNER chain with no driver keeps its written order outright.

**An outer join whose unmatched rows the statement turns away is an inner one** (`InnerWhereUnmatchedRowsFail`), and commutes as one: the `WHERE`, or the `ON` of an inner join after it, asks of a column it fills with NULL what no NULL answers (`RejectsNull`: a comparison, `LIKE`, `IN`, `BETWEEN` or `IS NOT NULL` of the column itself, or of arithmetic or a conversion over it, but of no function).
A `FULL JOIN` that keeps one side's unmatched rows alone is a `LEFT` or `RIGHT` one.
`o LEFT JOIN x ON x.k = o.id WHERE x.v = 1` over 100,000 rows of `o` and two of `x` took 27 ms and takes 0.05, real taking 0.33 (measured 2026-12-29, Release).
An inner join *before* a `RIGHT JOIN` says nothing of the rows that one leaves unmatched, which come after it.

**The driver** is the best **non-leftmost** narrowed prefix source (`CanDrive`): one seeking at most `SeekOuterRowCap` rows, or up to `SeekOuterBufferCap` where the written driver reads `SeekInnerRowsPerOuterRow` times more — the ratio at which `EquiJoinSeekOrHash` keeps seeking the next link, so the narrowed outer still seeks where the written one would have scanned.
The written driver's count is its own seek's, or its table's row count when nothing narrowed it; a prefiltered written driver (whose lazy stream has no count) admits only the 128-row rule.
A filtered source — the scan prefilter's or a seek's filter — counts once a sample of its first `SeekOuterRowCap` + 1 rows runs dry, taken where the written driver would hash over it and the join from it would seek a partner per row (see [`indexes.md`](indexes.md#a-filtered-source-is-counted-by-a-sample)); one whose filter keeps more never drives.
Several narrowed sources compete on the seek's own candidate count (ties break on the written order); a narrowed leftmost that seeks at least as few already drives, and a wider narrowing leaves the leftmost driving rather than trading a small outer's per-outer seeks for a large one's hash probes.
A chain with a `Cross` level and no such driver drives from its leftmost source.

**A source small on its own drives too**, narrowed or not, WHERE or no WHERE (`CountSmallSources`): a base table — a table variable or a `#temp` of a few ids included — or a derived table, CTE or generator whose rows are in hand (a `VALUES` list, `OPENJSON`, `STRING_SPLIT`), of at most `SeekOuterRowCap` rows, the written driver at least `SmallSourceDriverRatio` (64) times larger, joined to a partner a key or index lets the join seek per row.
A `WHERE` on the written driver that no seek can use changes nothing in that count: the scan it filters reads the table whole.
Where one of a table's own indexes does narrow it, but to no fewer rows than the small source has, that list is given back and the table sought by its unique key instead, whichever of the two is written first (`DriveIntoWideSeek`).
It is given back only where the resulting order seeks that table next: an `ON` holding a subquery or a function call keeps the written order, a key compared as another type may not be sought by it, and the whole table read in place of the list would cost more and wait on rows the list leaves out.
A table read with a `SERIALIZABLE` or `HOLDLOCK` hint keeps its own seek, whose key range is what it locks.
The pair may be joined on an expression over the small side, `o.id = CAST(s.value AS int)` beside a `STRING_SPLIT` (`TryExtractComputedEdge`), which the join from it seeks by.
Written second, its join hashed over it and probed with every row of the written driver; driving, it seeks the few rows its own name.
The ratio is fitted to real's own choice, so the rows leave in the order real's plan returns them: joining a 3,000-row clustered table to a heap on its key, SQL Server 2025 looped over the heap's 40 rows and seeked the table, and merged at 50; over 30,000 rows it looped at 100 and hashed at 200 (probed 2026-10-17).
A procedure's `SELECT … FROM Orders o JOIN @ids i ON i.Id = o.Id` with three ids against 3,000 orders written out of key order went from 459 to 38 µs a call, the `#temp` spelling from 457 to 58 µs (measured 2026-10-17, Release, load average 2–5).
Against 100,000 rows, one to five rows joined on the key went from 7–10 ms to under 0.1 for the `VALUES`, derived-table, CTE, `OPENJSON` and `STRING_SPLIT` spellings, and for a joined `UPDATE` and `DELETE` whatever their partner, which the rule once left out (measured 2026-12-27).
Real drives from the small side in every one of those spellings, as the order their rows leave in shows (probed the same day over 20,000 rows).
A partner nothing lets the join seek keeps the written order, since driving would only trade one hash for another.

**A chain with a `Cross` level also reads the WHERE's equi-conjuncts as graph edges**, which is what connects a comma list written out of join order.
A WHERE conjunct attached as an ON conjunct stays in the WHERE — the comma rewrite's residual invariant — so it can only drop tuples the WHERE drops anyway; a conjunct the comma rewrite already moved into an ON is one edge, not two.
A pure INNER chain doesn't read its WHERE this way, so a shape that never had a `Cross` level keys exactly what it keyed before.

Placement is greedy from the driver: the candidates at each step are the unplaced sources connected to the placed set by an equi-conjunct, and a candidate whose connecting columns **cover one of its own unique keys** (a PRIMARY KEY / UNIQUE constraint, or an enabled unfiltered unique index) wins — that join can't multiply the driving set, so the outer stays small enough for the next link to seek.
Ties break on the written order.
When no candidate connects, a pure INNER chain declines; a chain with a `Cross` level starts the next **connected component** as a `Cross` step, from its hardest-narrowed source or else its first-written one, so a genuine cross product is taken between whole components — after the narrowed one — rather than inside one.
Each conjunct then re-attaches at the step that places the later of its two sources, so a conjunct pairing two sources the reorder placed earlier rides along at the step that completed the pair.
An order identical to the written one returns nothing: the comma rewrite already gave each written level every equality its left side could supply.

Measured on sqllogictest's `select5.test` (64 ten-row tables, 732 queries joining 4 to 64 of them as comma lists in shuffled order, each with one key filter), in-process with a 15-second `CommandTimeout`: before, 20-table joins took 2.3–4.9 s and the run stopped at its 211th query, a 21-table join that ran past a 40-second wall without honoring its timeout; after, all 732 answer in **7.9 s total, the slowest in 47 ms** (a 63-table join), and a differential run against SQL Server 2025 matched all 732.
On WWI, a four-table comma list written out of join order (`InvoiceLines, Customers, StockItems, Invoices` filtered to one customer) went **196 ms → 3.4 ms** (live 1.0 ms), level with its in-order spelling; the unfiltered three-table one **211 ms → 102 ms**, whose remaining gap to its in-order spelling measured as warm-up rather than plan (both ~40 ms once tiered up).

A materialized derived table (see below) can be a reorder *member* — its rows are fixed for the enumeration — and drives once the WHERE has [narrowed its rows](#the-where-narrows-a-materialized-source), which hands back a count as a seek does, or, unnarrowed, when it is small on its own.

A joined UPDATE / DELETE and a write through a join view reorder too, unless a `TOP` or `SET ROWCOUNT` keeps the rows the written order reaches first; the target can drive or be sought like any base table, since its rows reach the write through the addresses its write-target read records, and its partners are counted as a read's are — see [`dml.md`](dml.md#joined-row-sources).
Measured 2026-10-07 on a generated `ord` (200k) ⋈ `cust` (20k) filtered on `c.id = 77`, medians: the joined `UPDATE` **58–72 → 0.2 ms** whichever source the FROM names first (live 1.0 ms), the joined `DELETE` of a different customer's rows each run **41–58 → 0.15 ms** (live 2.5 ms), and the write through the join view **110–115 → 0.27 ms** (live 1.0 ms).

Measured on the WWI six-table chain filtered on its fourth source (`WHERE c.CustomerID = 90`): **246 ms → 1.4 ms** (live 7.4 ms), the same chain filtered on its last source **233 ms → 15.6 ms** (live 51 ms), and the hand-reordered control **57 ms → 10.8 ms**.

Measured 2026-10-07 on a generated `line` (200k) ⋈ `ord` (200k) ⋈ `cust` (20k) chain filtered on `c.id = 77`, medians against the live reference: a single-source ON conjunct (`… AND o.status = 3`) **122 → 0.09 ms** (live 0.39), the chain followed by a `LEFT JOIN region` **130 → 0.09 ms** (live 0.37), and both together **140 → 0.12 ms** (live 0.37); a `cust` narrowed to 500 rows by `c.region = 5` driving `ord` (200k) **25 → 3.0 ms** (live 12.9), and driving `ord` and then `line` **128 → 75 ms** (live 13.7) — each now drives from `cust`, the order real's plan returns its rows in.

The original equi-join win still stands — with ≥1 equi-key the inner is indexed by the promoted keys and probed once per left row, O(L + R) vs the nested loop's O(L × R) (an AdventureWorks 9-table view drops from a multi-minute hang to sub-second).

- Bucket keys reuse GROUP BY's collation-consistent `SqlValueKey`, coercing both sides to the `SqlType.Promote` common type so equality matches the `=` operator exactly.
- Bucket membership is a forward-linked chain over row ordinals (`buckets[key] = (head, tail)` + one shared `next` list) rather than a `List<int>` per key — the per-key list allocations and growth churn were the hash build's dominant profiled cost on a 228k-row build side.
  Forward links keep probe emission in build order, byte-identical to the per-key-list behavior.
  The chain is appended **through a ref into the value slot** (`CollectionsMarshal.GetValueRefOrAddDefault`), so a build row costs one hash-and-probe: asking `TryGetValue` and then writing through the indexer hashed every repeated key twice, a third of a 228k-row build's CPU.
  Key computation writes into one reused scratch array; the first row of a key hands that array to the dictionary and takes a fresh one, so an allocation is paid per *distinct* key rather than per row.
  Both row lists are sized from the backing table's row count where there is one, and the matched-right bitmap is allocated only for RIGHT / FULL, the two kinds that read it.
- NULL keys are excluded (NULL = NULL is UNKNOWN) but retained for the unmatched-right tail of RIGHT / FULL.
- Residual non-equi conjuncts are re-checked per probed candidate (a conjunct passes only when it evaluates to `true`, matching the streaming path's `== true` gate).
- Falls back to the nested-loop operators below for non-equi ON predicates, the lateral / derived-table right sides the materialization pass below declines, CROSS / APPLY, and key-type pairs `SqlType.Promote` rejects (LOB, collation conflict, a pair the unification grid refuses) — preserving their exact per-row error behavior.
  So does a `datetime` beside a `datetime2` or `datetimeoffset`: `=` reads the `datetime` at its exact 1/300-second value, so `.003` equals no `datetime2` at all, while a key converted to the common type rounds it onto `.0033333` (probed 2026-10-26 against SQL Server 2025).

MERGE's own match phase hashes its source the same way when the target can't be seeked, over its two name spaces rather than a `FromSource[]`; the key-type rule is literally shared (`TryPromoteComparableKeyTypes`).
See [`dml.md`](dml.md#match-strategies).

### A non-APPLY source's arguments can't read a sibling

SQL Server binds a FROM source's own arguments in a scope holding **none** of that FROM's sources — only `CROSS` / `OUTER APPLY` makes a right side lateral.
So `FROM t JOIN STRING_SPLIT(t.csv, ',') s ON …` is **Msg 4104** ("The multi-part identifier "t.csv" could not be bound"), class 16 state 1, and the simulator raises it from `RejectSiblingReferences` (`Selection.FromClause.cs`).

Probed against SQL Server 2025 (2026-08-05) across `STRING_SPLIT`, `OPENJSON`, an inline and a multi-statement TVF and a `VALUES` constructor, as a `JOIN` / `CROSS JOIN` / comma / `LEFT JOIN` right side, as the leftmost source naming a *later* sibling, as one generator naming another's output column, as an argument naming the generator's own alias, and inside a joined `UPDATE`'s FROM: every one is Msg 4104 on the written multi-part name.
Two neighbours settle the shape of the rule:

- The **unqualified** spelling (`STRING_SPLIT(csv, ',')`) is real's plain **Msg 207** on the leaf — the name resolves to nothing once the siblings are out of scope, rather than a multi-part identifier failing to bind.
- A qualifier naming a sibling is 4104 **whether or not the column exists** (`t.nosuch` is 4104, not 207), because what failed is the qualifier's presence in the scope.

**What stays legal**: the same source under `CROSS` / `OUTER APPLY`, a literal or variable argument, and — the case the rejection must not touch — an argument reading an **enclosing** query's column, which is ordinary correlation (a generator inside a select-list subquery, an `EXISTS` body, or an APPLY body's own FROM all keep working, at any depth).
That query's source answers even where a source of this FROM has its alias: `… FROM t s WHERE EXISTS (SELECT 1 FROM STRING_SPLIT(s.csv, ',') s)`, and under an `APPLY` where the alias is the source's own or a later one's (`Selection.OutsideResolver`; probed 2026-12-30, 45 shapes).

**How it's collected.** A `Reference` is recorded into `ParserContext.FromSourceColumnSink` at the one place the parser builds one (`Expression.Counted`), and the sink is installed only while a **non-APPLY** source is parsed — `ParseLateralFromSource` deliberately never installs it.
The *reference object* is recorded rather than its name, because the dotted parts are appended after construction.
A nested `Selection` parse suspends the sink, so a derived table's own body never contributes.
The check runs once the whole FROM is parsed, since a source may name a sibling written after it; a generator that types its arguments as it parses them raises Msg 207 from inside that parse first, so the source parse also catches Msg 207 and re-reports it as 4104 when the collected reference is qualified by a source already written to its left.

**The two shapes the sink can't see** — a **derived table** whose body names a sibling (`FROM t JOIN (SELECT t.id AS x) d ON 1 = 1`) and a generator's **scalar-subquery argument** doing the same (`STRING_SPLIT((SELECT MAX(t.csv)), ',')`) — reach the same Msg 4104 through the general unbindable-name rule instead, since each is a nested scope that binds neither the sibling nor anything enclosing.
See [Which error an unresolved name reports](schemas.md#which-error-an-unresolved-name-reports); the sink and that rule agree because they encode the same question.

Real follows the 4104 with the argument's own type complaint (Msg 8116, "void type", for `STRING_SPLIT`); the simulator raises the leading error alone, as it does for every multi-error statement response.

### Deferred sources materialize once per enumeration

A `LateralPlan` source — a derived table, a CTE reference, a view, a catalog view, a TVF, `VALUES`, `OPENJSON` — is re-executed per left-side row by the streaming operators, and `TryPlanEquiJoin` rejects it outright (line "`sources[level].LateralPlan is not null`").
The execution-time `MaterializeUncorrelatedDeferredSources` pass (`Selection.Execution.cs`, run at the top of the row-source closure before any projection path builds its resolver closures) replaces the ones whose rows can't change across one enumeration with a once-materialized `Rows` list, so the nested loop stops re-executing them and `TryPlanEquiJoin` keys them into the O(L + R) hash build.
It runs *after* the WHERE pushdown and the join-key reduction above, so what a source materializes is already narrowed.
It clones the array rather than mutating the plan's own `FromSource[]`, per the shared-plan contract in [`plan-cache.md`](plan-cache.md).

Two kinds of source qualify:

- A **`MaterializeOnce` catalog view**, wherever it sits: its generator takes no outer resolver, so it can't correlate.
  This removes both the per-outer-row re-generation and the O(L × R) loop from catalog multi-joins (SMO's per-column property-bag query) — see [`catalog-views.md`](catalog-views.md) for the correlation-safety contract and measured improvement.
  A whole cacheable view is handed over as its cached rowset (`FromSource.CatalogRows`) rather than copied, and `HashEquiJoin` then probes the rowset's persisted index instead of building one — see [`catalog-views.md`](catalog-views.md#cross-statement-row-cache-and-indexes).
- Any **non-leftmost, non-APPLY source with a `LateralPlan`** — a derived table, a CTE reference, a view, or a generator.
  SQL Server requires `APPLY` for laterality, so none of them can read a sibling FROM source.
  Each *can* read an enclosing statement's row, but that row is fixed for one execution of this `Selection` (the enclosing query re-executes the whole plan per enclosing row), so every re-execution within one enumeration would return identical rows.

What materializes is the source, never the product: a cross join of two catalog views holds the right side's rows once and nested-loops the left over them, so a `TOP (n)` above it reads n tuples.
The numbers-table idiom over such a product streams through its window too — see [`query.md`](query.md#a-window-numbering-in-arrival-order-streams).

**The rows outlive the enumeration when the body reads nothing outside itself.**
An enumeration nested in an enclosing query re-runs per enclosing row — the body of a correlated `EXISTS`, once per outer row — and would materialize the source again each time.
So inside such a scope the materializing execution runs under the [uncorrelated-subquery memo](subqueries.md#an-outer-independent-inner-plan-runs-once-per-statement)'s latch, and a body that consulted neither the enclosing row nor a per-call-varying built-in stores its rows on the statement under its plan, which every later enumeration reuses.
EF Core's `ExecuteDelete` over a navigation (`DELETE … WHERE EXISTS (SELECT 1 FROM Orders JOIN (SELECT … FROM [Order Details] WHERE …) …)`) re-ran the derived table's scan of `Order Details` for each of the first 128 candidate rows, until the [semi-join switch](subqueries.md#an-equi-correlated-body-switches-to-a-hash-semi--anti-join) took over; it now runs it once (91 → 42 ms).

The leftmost source stays deferred — a fold range's leftmost slot already executes its plan once and streams, so materializing it buys nothing and costs the buffer.
The leftmost slot of a parenthesized join group is skipped for the same reason (`GroupJoin` materializes the whole interior as a unit).

**A query run once per enclosing row runs its leftmost body whole once, from its second run.**
Inside a correlated `EXISTS`, a scalar subquery or an `APPLY` body, the leftmost slot's plan runs again for every enclosing row, so the first run streams — its reader may stop at its first row — and the second runs it whole under the probe, keeping its rows on the statement when it read nothing of the enclosing row and drew nothing per call, and marking the plan to stream per row otherwise, so a correlated body runs whole once at most.
Nothing is kept inside a recursive member's iteration (`BatchContext.RecursiveIterations`), where a body over the member's own reference reads rows each iteration changes without reading the enclosing row.
A slot a pass rewrote for the run — a pushed filter, a bounded row number — is a plan of that run's own and streams.
`EXISTS (SELECT 1 FROM (SELECT TOP (100) … FROM o ORDER BY o.v) d WHERE d.cid = c.id)` over 100 rows of `c` and 20,000 of `o` went from 196 ms to 21 ms, against real's 4 ms (Release, measured 2026-10-26).
The second run reads the whole body where real's lazy spool reads only what its readers ask for, so a column the reader reads that raises on a body row past every reader's stop raises here and not there.

A **generator-backed source** — a TVF, `VALUES`, `OPENJSON` / `OPENXML`, `STRING_SPLIT`, a linked-server query, `xml.nodes()` — qualifies on the same terms, because its arguments provably read no sibling: naming one is Msg 4104 (the section above), and everything else they can read (a literal, a variable, an enclosing scope's column) is fixed for one execution of this plan.
Measured on WWI, `Sales.Invoices` (70,510 rows) joined to `GENERATE_SERIES(1, 20)` on an equi key: **160.9 ms / 83.9 MB → 24.5 ms / 9.7 MB**, since materializing is also what lets `TryPlanEquiJoin` hash the level instead of re-running the generator per left row.

**A per-call-varying built-in is drawn where real draws it.**
Real merges a body projecting `NEWID()` or `CRYPT_GEN_RANDOM` into the query reading it and draws the value once per row that query produces — wherever the source sits, the leftmost slot and a CTE read twice included — unless the body reads the value itself (probed 2026-09-28 against SQL Server 2025).
A body reads it under `DISTINCT` over a FROM, as an `ORDER BY` key under `TOP` / `OFFSET`, in a set operation, and as a multi-row `VALUES`; there the value is drawn once per body row and every reader sees that draw, leftmost or not.
Everything else merges: a FROM-less body, `TOP` without an order on the drawn column, `WHERE`, `GROUP BY`, aggregates, window functions, a single-row `VALUES`, a view (whose volatility CREATE VIEW records, the body not being parsed until a reference runs), and a body passing a nested body's drawn column through.

The parse records this on the body as `Selection.VolatileColumns`, and each source reading it carries the drawn columns as `FromSource.VolatileRefresh`.
`EnumerateJoinedRows` re-draws them into a fresh row for every output tuple of a multi-source read, so two references to one column within a row agree and each row reads its own value; a single-source read is left alone, since each body row is one output row there.
Because the reader supplies the fresh values, the body's own rows are the same however often it runs, and the materialization keeps its reuse; so does a body that draws its values once.
Only a plan whose body isn't known here, or one whose drawn column reads a body column (`CONCAT(b, NEWID())`, which can't be re-evaluated outside the body), declines through `SimulatedDbConnection.VolatileEvaluations` — sampled around the materializing execution, the same gate the uncorrelated-subquery memo applies, see [`subqueries.md`](subqueries.md) — and keeps its per-row execution.
`RAND()` needs no gate — both engines freeze it for the statement.
The declining source's probing execution is discarded; `NEXT VALUE FOR`, the other counter-bumping built-in, is Msg 11719 on real inside any of these bodies, so the discarded execution's only reachable side effect is an unobservable extra `NEWID()` draw.

**Divergences** (both re-probed 2026-10-06 against SQL Server 2025).
A drawn column reading a body column keeps the body's draw in the leftmost slot, where real re-draws it per output row (`(SELECT CAST(b AS varchar(3)) + CAST(NEWID() AS varchar(36)) AS s FROM m) d CROSS JOIN n` reads 30 distinct values there over 3 × 10 rows, 3 here).
Not modeled yet: re-drawing it outside the body needs the body columns it reads carried along with the row.
And an `APPLY` body `TOP 1 … ORDER BY` a non-drawn column draws once on real (`n OUTER APPLY (SELECT TOP 1 NEWID() AS g FROM m ORDER BY b)` reads one value over ten rows) where the simulator re-runs it per row — the same body under `CROSS JOIN` merges on real, so the rule there is the optimizer's choice of plan rather than the body's shape.
Not chased, for that reason.

Measured on the WWI report shape `Customers JOIN (SELECT CustomerID, SUM(…) FROM Invoices JOIN InvoiceLines … GROUP BY CustomerID) agg ON …`: **77.6 s → 170 ms** (0.8× the live server), the CTE spelling of the same query **78.8 s → 165 ms**, and the same query written derived-table-first unchanged at ~148 ms.

A joined UPDATE / DELETE takes this pass too, through `Selection.PrepareMutationJoinSources` — the same gates and the same volatility rule — see [`dml.md`](dml.md#joined-row-sources).
It declines in skip mode: a skipped statement commits nothing, so the pass is pure cost there and the materializing execution would run a body on behalf of a statement that never runs.

**Divergence — a body that raises is evaluated even when the left side is empty.**
The pass runs the plan to completion before the join driver asks for a row, so `FROM <empty t> JOIN (<body that raises at runtime>) d ON …` raises where real, which never drives a row into the derived table, answers the empty rowset (probe-confirmed against SQL Server 2025, for both the SELECT and the joined-UPDATE spelling).
A non-empty left side raises on both engines.
Making the materialization demand-driven would close it, but the volatility gate samples `VolatileEvaluations` *around* the execution to decide whether the source may be reused at all, so the decision can't be deferred to the first demand without restructuring that gate.

#### The WHERE narrows a materialized source

A materialized source is still read whole by the join, and nothing can seek into a body: a set operation joined in a query run per enclosing row, which no WHERE conjunct is [pushed into](#where-pushdown-into-a-view--derived-table-body) there, keeps every row however selective the WHERE is on it.
So `NarrowJoinSources` cuts the materialized list itself by the conjuncts the [scan prefilter](indexes.md#the-scan-prefilter-a-join-source-no-key-can-seek) would push (`TryNarrowMaterializedSource`, traced `MaterializedFilter(alias,conjuncts,kept)`) — eagerly, since the rows are already in hand, so the narrowing reports how many rows it kept and a source cut to a few can drive the [reorder](#join-order-reorder), seeking its base-table partner per row.
It is a pure narrowing on the prefilter's own terms (every pushed conjunct stays in the WHERE, each is NULL-rejecting on the source's column, a conjunct that raises keeps its row for the WHERE to decide), and a source whose columns the reader re-draws per output row declines, since the value a conjunct would read here isn't the re-drawn one.
`Tests.Internal/MaterializedSourceNarrowingTests` guards the trace (the narrowing, the reorder and the per-row seek it buys), and `JoinPredicatePushdownTests` pins the rows.

**A later execution looks the rows up.**
Where the first pushed conjunct is a plain `=` between the source's column and the execution's fixed value, the second execution over the same materialized rows builds a hash of them by that column, held for the statement (`TryNarrowByEqualityIndex`, traced `MaterializedLookup(alias)`), and every execution from then on reads the rows holding the value from it and runs only the rest of the conjuncts over them.
It answers only where the pass would answer the same: the column's values, NULLs included, and the probe value must all have one type, which is the pairing the `=` answers by `SqlValue.Equals` without converting or raising — any other, a `sql_variant`, or a value side that raises leaves the execution to the pass — and the pass's give-up past its probe window is replayed over the found rows' positions, so the kept rows, their order and their count are the pass's own.
Measured 2026-10-17, a `CROSS APPLY` over 1,000 outer rows whose body joins a 10,000-row table to the `UNION` of a 5,000-row one on `o.cust_id = c.cust_id` went from 576–815 ms to 20–41 ms a statement, against real's 6.8–9.6 ms; what is left is the union's one materialization and the per-row seek's re-plan of its partner.

The shape that needs it is a correlated body — an `APPLY`, an `EXISTS`, a scalar subquery — joining a body that reads no outer row, with the correlation on the body's column: `… CROSS APPLY (SELECT … FROM f JOIN (<UNION>) d ON f.k = d.k WHERE d.parent = outer.k AND NOT EXISTS (…f…))`.
The union materializes once per statement, but the conjunct naming the outer row could only reject a tuple after the join had paired the partner's whole table with the whole union, and after every conjunct written ahead of it — a correlated `NOT EXISTS` over the partner — had run for each of those tuples, on every outer row.
An EF Core split query from a commerce platform's search-index rebuild over its `ContentItem` / `ContentItemField` tables (a `CROSS APPLY` and an `EXISTS` of that shape over 881 and 5,859 rows, with a dozen `NOT EXISTS` latest-version filters) went **26–28 s → 2.3–2.8 s** on a fresh simulation and **0.6 s** once warm, allocation 34 GB → 0.4 GB (measured 2026-10-10 in process; SQL Server 2022 answers the same 4,909 rows in ~0.45 s).

### Nested-loop fallback

INNER / CROSS / LEFT / CROSS APPLY / OUTER APPLY stream one upstream tuple at a time.
RIGHT / FULL materialize `sources[level].Rows` into a list and track a `matched[]` bitmap across the entire upstream iteration so unmatched right rows can be emitted (with all prior slots NULL-filled) after upstream is exhausted.

**RIGHT / FULL with a derived-table right side** materialize the lateral plan once via the enclosing-scope `outerResolver` (not the joined-tuple resolver) — these operators did it before the shared materialization pass existed and still hold the fallback for the sources the pass declines — so non-correlated and outer-correlated derived tables work; lateral correlation to the left side is rejected because the derived-table parse doesn't wire the left-source snapshot resolver — left-side references are Msg 4104 while binding, as on real.

**Table-value-constructor (`(VALUES …) alias(cols)`) sources** are one more `LateralPlan` shape: a `CROSS` / `OUTER APPLY` VALUES source correlates to the left row (its cell expressions re-evaluate per outer tuple through the joined-tuple resolver), and `JoinDriver` treats it exactly like a derived-table SELECT right side.
Parsing / type-promotion / error surface live in [`query.md`](query.md) (projection section).

## Row order of a join

Without an ORDER BY, a join's rows leave in the order of whichever input real drives, and real picks it by cost (probed 2026-09-29 against SQL Server 2025): for two small unindexed heaps it builds or loops on the **smaller** input — a hash join then returns rows in the larger (probe) input's scan order, a nested loop in the smaller (outer) one's, and which of the two real takes turns on its estimates (over the same two nine- and five-row heaps, `ON h.id = h2.id` hashed and `ON h.g = h2.g` looped).
A seekable clustered inner gets a nested loop driven by the other input, and two clustered inputs joined on their keys come back in key order.
The simulator drives from the written left input (or the reorder's driver, which includes a [small source written second](#join-order-reorder) against a seekable large one, real's loop over the few rows), so its order matches real's where the left input is the one real drives — the common `FROM big JOIN small` shape real hashes, and every `LEFT JOIN` over small tables — and differs otherwise; modeling real's choice would need its cost model, so arrival order stands.
**Settled — don't re-pitch:** real itself doesn't guarantee a join's row order — its cost model picks the driving input from estimates, so the same query's order moves with the data and statistics.

## EF Core mapping

EF Core 10's LINQ `LeftJoin` / `RightJoin` operators translate to LEFT / RIGHT JOIN respectively and route through this pipeline.
.NET 10 LINQ doesn't expose a `FullJoin` operator, so FULL OUTER JOIN is reachable only via raw SQL.

## Strategy guard (test diagnostics)

The strategy chosen per join is recorded through the opt-in `JoinDiagnostics.Sink` — a `[ThreadStatic]` ambient list, null by default.
Most kinds log at the single `ApplyJoin` dispatch point; INNER / LEFT equi-joins log from inside `EquiJoinSeekOrHash` once the seek-vs-hash choice is made (`NestedLoopIndexSeek(keys=N)` vs `HashMatch(keys=N,residual=M)`).
A reordered chain logs one `Reorder(i,j,k,…)` entry naming the placement order in **written** source indices, so `Reorder(2,1,0)` reads "drive from the third-written source" — a driver move and a connected comma list alike; its absence means the written order stood.
`Tests.Internal/JoinStrategyTests` reads it to assert the per-outer seek engages for a small filtered outer with an indexed inner, the hash build for a large outer or unindexed inner, the nested loop for non-equi / CROSS, and each condition that engages or declines the reorder — guarding against a silent fall-back to the O(L × R) loop, a perf regression the correctness suite wouldn't catch.
The result-level counterpart is `Tests`' `JoinPredicatePushdownTests`, which pins the rows each shape produces either way.

MERGE's match phase logs into the same sink (`Merge:TargetSeek` / `Merge:HashMatch(keys=N,residual=M)` / `Merge:Scan`), guarded by `Tests.Internal/MergeMatchStrategyTests` — see [`dml.md`](dml.md#match-strategies).
