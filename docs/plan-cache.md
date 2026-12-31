# Plan cache

Two per-`Simulation` reuse layers over a repeated `CommandText`, one stacked on the other:

- **The plan cache** stores two kinds of plan.
  For a batch whose every top-level statement is a SELECT — the EF Core query shape — it stores the parsed `Selection` sequence, and a repeat call against the same text (with matching parameter types) skips tokenization and parsing entirely; only the row source executes.
  For any other batch, and for a procedure's, trigger's, function's or dynamic batch's body, it stores a plan per `SELECT`, `INSERT`, `UPDATE`, `DELETE` and `MERGE` — EF Core's modification and bulk-update shapes, the joined forms, a write through a view and its `OUTPUT` clause, a query source, a statement holding a subquery and one under a `WITH` prefix included, in a block, an `IF`, a `WHILE` or a `TRY` as at the top, and in a body an `INSERT … EXEC` runs — and a repeat call walks the batch as usual but skips parsing those statements ([Statement plans](#statement-plans)).
- **The token memo** stores the tokenized form of *any* command text.
  A repeat call re-parses but scans no characters and allocates no tokens.
  It is what serves the statements that have no plan to cache, it backs the first parse of a text the plan cache will go on to store, and it is what a DML statement plan jumps over.

The two are independent: a plan-cache hit never consults the memo (it doesn't parse at all), and a memo hit says nothing about whether a plan will be stored.
[Which statement kinds reach which layer](#statement-kind-eligibility-what-can-be-replayed) is the substance of the split.

Neither layer is what `sys.dm_exec_cached_plans` lists: the DMVs read a third structure that keeps what *real* keeps, whatever the simulator found cheap to replay — see [The plan-cache DMVs](#the-plan-cache-dmvs).

## Cache key

`Simulation.PlanCacheKey` holds the command text, the connection's current database, its parameters' declaration as `sp_executesql` takes it (the client's own over the TDS endpoint), the session's effective `QUOTED_IDENTIFIER` setting, its `DateTextSettings` (the `SET DATEFORMAT` order, the language and the two-digit-year cutoff, by which a date string read while parsing reads), and its `ANSI_NULLS` and `CONCAT_NULL_YIELDS_NULL` settings.
Any of those can affect what the parse produces, so a mismatch demands a fresh parse.
Every other session setting is read by the executing batch at run time, which `PlanCacheSessionTests` pins by differential: a replay under `DATEFIRST`, `LANGUAGE`, `ARITHABORT` / `ANSI_WARNINGS`, `NUMERIC_ROUNDABORT`, `TEXTSIZE`, `CONTEXT_INFO`, session context, an open transaction, a `#temp` table or another principal must answer what a fresh parse under that setting answers, in both directions.
`QUOTED_IDENTIFIER` is in the key because it changes what the *same text* tokenizes to — `"x"` is a delimited identifier when on, a varchar literal when off — so a cached plan from one setting is wrong under the other.
Backed by `ConcurrentDictionary` with the default ordinal-case-sensitive string comparer.

So a string parameter without a `Size` has a plan for each length of value, and a decimal without a `Precision` one for each precision and scale, as they do on the server.
That costs a parse, around 0.1 ms, for each new length `AddWithValue` code brings; EF Core and Dapper give their strings one size, 4000, for this reason.
A command with a table-valued parameter isn't cached: its rows are session-scoped data the cache doesn't model.

## Invalidation: `Simulation.SchemaVersion`

Each cache entry stamps the `Simulation.SchemaVersion` it was parsed under.
A lookup compares against the live version; mismatch = stale = re-parse.
The fresh parse overwrites the stale entry via the dictionary's indexer rather than `TryAdd`, so DDL doesn't accumulate orphaned entries under the same key.

Bump sites:

- CREATE / DROP / ALTER (the dispatch arm in `DispatchOneStatementCore` — these three cases were peeled out of the unified arm specifically to host the bump), except a `CREATE TABLE` or `DROP TABLE` naming only temp tables (`ChangedOnlyTempTables`).
  Nothing cached depends on one: a statement plan over a temp table replays only for a run finding that same table under its name (`StatementPlanEntry.TempTables`), which a table created again isn't, no compile that looked one up or created one is remembered (`ResolvedTempTable`), and tempdb's catalog views read through their generators.
  Bumping for one staled every session's plans whenever any session churned a temp table — a plan-cached point `SELECT` ran 3.1 µs alone and 19.5 µs with another session creating and dropping a `#temp` between its executions, re-parsing every time (measured 2026-10-08).
- `Simulation.ImportBacpac` (new database adds schema).
- `Simulation.AddRemoteSimulation` (changes what an active linked-server name will resolve to at the next `sp_addlinkedserver`).
- `sp_addlinkedserver` / `sp_dropserver` (changes the active linked-server table, which four-part-name FROM clauses resolve against at parse time).

Non-DDL statements that touch principal / permission / extended-property / trigger-enable state don't bump — cached plans don't depend on those for parse-time validity ([principal independence](#principal-independence)).
Every bump also invalidates the catalog row cache, which the non-DDL metadata changes invalidate on their own — see [`catalog-views.md`](catalog-views.md#cross-statement-row-cache-and-indexes).

## Clearing: `DBCC FREEPROCCACHE`

`Simulation.ClearPlanCache` removes entries rather than staling them: `DBCC FREEPROCCACHE` (bare, or naming the `default` pool, which holds every plan here) and `DBCC FREESYSTEMCACHE('ALL' | 'SQL Plans')` empty the plan cache (both kinds of plan), the compiled-batch memo and the token memo, so the next execution of any text tokenizes, compiles and parses afresh.
Given a `sql_handle` (the value `sys.dm_exec_requests.sql_handle` reports), `FREEPROCCACHE` removes the plan cache and compiled-batch entries whose command text hashes to it, and leaves the token memo alone.
`ALTER DATABASE SCOPED CONFIGURATION CLEAR PROCEDURE_CACHE` removes the plan cache and compiled-batch entries compiled in the session's database, and leaves the token memo alone.
Each of the three also empties what the [plan-cache DMVs](#the-plan-cache-dmvs) list in the same scope, and a plan handle `sys.dm_exec_cached_plans` reports removes that one plan; the `internal` pool names nothing. `DbccPlanCacheTests` (Tests.Internal) pins each scope of the parse caches.
A session with `STATISTICS IO` or `TIME` on neither reads nor fills either cache, so its every batch compiles and reports ([`session-options.md`](session-options.md#statistics-time)).

What a compile sends rather than refuses rides on whether it happens: the Msg 208 a scalar function call that couldn't inline earns goes out only when its batch's text compiles, so a cache hit sends nothing, as real's plan reuse does; the texts that sent theirs are remembered under the schema version they compiled under (`Simulation.SendsInliningFailures`) for the compiles no cache skips, and the three clearings above forget them too.
A batch holding an `OPTION (RECOMPILE)` statement with such a call is never remembered as compiled, since real compiles it afresh every time ([`programmable.md`](programmable.md#inlining-a-call-as-the-query-compiles)).

## Promotion happens inline in the SELECT arm

The natural place for cache-add would be "after the dispatch loop, before the iterator returns".
The dispatch is an iterator method, though: code after `yield return outcome` runs only when the consumer pulls the next value.
For `ExecuteReader` with a single SELECT — the dominant EF shape — the consumer reads rows and holds the reader; the iterator pauses at the yield, and until the reader advances or disposes the post-yield code never runs.
A post-yield promotion wouldn't fire until then — too late for a caller that reuses the plan while the reader is still open.
(Reader `Dispose` *does* drain the outcome stream — the statement-level drain for batch-error continuation — so it would eventually reach the post-yield code, but relying on that would still miss the pre-dispose window.)

So `Simulation.CreateResultSetsForCommand` stashes the cache-key components on the `BatchContext`, and the SELECT arm (`RunSelectStatement`) calls `TryPromoteSelectionsToPlanCache` **inline, before the dispatch yields the outcome**, after rows are materialized.
Gates checked at the SELECT arm: `BlockDepth == 0` (top-level statement, not inside an IF / WHILE / BEGIN / TRY block), `!IsAssignmentOnly`, and `!HasSessionScopedReference` (next section).
A SELECT passing those joins `BatchContext.PlanCacheSequence`; the promotion itself fires at the statement that finds nothing but separators left.

## The entry is a statement *sequence*

A batch of several top-level SELECTs caches as the sequence it is, and the replay yields one result set per plan.
Two mechanisms carry it:

- **Eligibility by counting.** `BatchContext.TopLevelStatementsDispatched` counts what the dispatch loop ran; `PlanCacheSequence` counts what the SELECT arm collected.
  Equal counts at the promotion site mean every statement the batch ran was an admitted SELECT — anything else (a `SET`, a DML write, a `BEGIN…END` block, an `EXEC`) advances the counter without contributing a plan and so declines the whole batch.
  Counting keeps the eligibility rule in one place instead of a decline call in every arm of the dispatch switch.
  (The loop counts the current statement only after the arm returns, hence the `+ 1` at the comparison.)
- **End-of-batch by probe.** `IsAtEndOfBatch` walks forward over `;` separators from the parser's lookahead position and restores it, so **a trailing semicolon no longer disqualifies** — which is the difference between a cache that serves an ORM and one that serves only text with no trailing punctuation.
  The probe swallows a tokenizer error rather than raising it: text the tokenizer refuses lying past the separators is not the end of the batch, and reporting it from here would put the error ahead of the result set the statement has already produced.

`ReplayCachedSelections` loops the sequence, and each iteration re-stamps the per-statement frame the dispatch loop's top-of-iteration would have — `UtcNow`, `StatementScopedValues`, `SubqueryResults`, `RcsiStatementSnapshotXid`, `BumpRowStamp` — so a second statement neither reads the first's frozen `RAND()` draw nor its cached subquery results, and `LastStatementRowCount` advances statement by statement.

One gate sits further out, in `TryBuildPlanCacheKey`, so it suppresses the **lookup** as well as the promotion: the session must be at the default **READ COMMITTED**.
The table-level locks a parse takes, and the per-row lock plan it hands its FROM sources, are chosen by the isolation level, so a plan parsed under one level replayed under another would take the wrong locks — a SERIALIZABLE reader's key-range fence most visibly (see [`locking.md`](locking.md#key-range-locks)).
A session at any other level re-parses per execution.
The same gate holds `SET IMPLICIT_TRANSACTIONS`, `NOEXEC`, `PARSEONLY` and `FMTONLY` off: each is settled while a statement parses — the transaction it opens, whether it runs at all, and whether it returns only metadata — so a replay would skip it (see [`session-options.md`](session-options.md)).
It also holds while any database is single-user, restricted or in a rollback's transition (`Simulation.DatabaseAdmissionRestricted`): the admission checks behind Msg 924 and 952 run as a name resolves, per session, so a plan the single user cached would let another session's replay past them; the mode changes also retire every plan cached before them.

## Disqualifying state: `HasSessionScopedReference`

A batch's `HasSessionScopedReference` flag suppresses cache promotion.
It's set in these places, all at parse time:

1. **`BatchContext.TryResolveTable` for `#temp` / `##gtemp` / `@t`**: those bindings hold a specific `HeapTable` instance whose identity is meaningful only to this session (or this batch, for `@t`).
   A cross-session plan-cache replay would project the wrong instance.
   A local `#temp` table or a table variable a statement recording its plan binds is named by the plan instead (`BatchContext.StatementTempTables`), and folds into the flag once the statement has parsed, so only the batch's SELECT sequence stays out.
2. **`BuildSynthesizedSqlRow` (the FROM-less SELECT path)**: that path types, then evaluates, projection expressions at parse time and bakes the resulting `SqlValue`s into the row source.
   Caching would emit those stale values forever; `NEWID()` / `GETDATE()` / `@@TRANCOUNT` / `NEXT VALUE FOR seq` need a fresh parse per call.
   A list holding a subquery or an enclosing query's column, or under a `WHERE`, is evaluated by the run instead and keeps its plan, unless it has a row limit or calls a user function: EF Core's `Any()`, `SELECT CASE WHEN EXISTS (…)`, was parsed on every call until it did, which took four fifths of its time.
3. **The recursive-CTE builder** (`Simulation.With.cs`): a recursive-CTE plan rebinds `CteBinding.CurrentIterationRows` at execution time, so a cached copy replayed by two commands concurrently would cross-feed iteration rowsets.
   A FROM-less anchor (`SELECT 1 … UNION ALL …`) is disqualified by rule 2 already; the builder's own flag covers the others.
   Non-recursive CTEs stay cacheable (their bindings are read-only after parse).
4. **A trigger body's `inserted` / `deleted` of its firing's own** (`TryResolveTable`): a firing finding its parent's kept pair taken — by another session, or by a firing it is nested in — materializes a pair for itself, which no later firing reads, so a plan binding one couldn't serve again; the statement also records nothing at all (`StatementBindsFiringPseudoTables`), leaving the kept pair's plans in place.
   The kept pair itself is no session-scoped reference: a plan over it replays for whichever firing holds it ([`triggers.md`](triggers.md#statement-plans-over-the-pseudo-tables)).

All conditions disqualify identically at the promotion site.
The flag name is intentionally general — what matters is "this plan can't be safely replayed", not the cause.

## Statement-kind eligibility: what can be replayed

A cache entry has to be a **re-executable artifact**: an object between "text" and "rows" that a second execution can run without the first one's parse.
`Selection.Parse` returns a plan and `Selection.Execute` runs it; that split is what the SELECT sequence stores.
`INSERT`, `UPDATE`, `DELETE` and `MERGE` hand their parse to an execution half at a split point ([Statement plans](#statement-plans)), and that plan is what a DML entry stores; a `SELECT` among other statements stores its `Selection` the same way.
Every other statement family the dispatch switch routes to **parses and executes in a single interleaved pass**, so there is nothing to hold on to.

| Statement kind | Plan cache | Why |
|---|---|---|
| `SELECT` (first) | **Admitted** | `Selection` is a plan; the shared-plan contract below governs it. |
| `SELECT` (second and later, top-level) | **Admitted** | Cached as a sequence; the replay re-stamps each statement's own frame. |
| `SELECT … ;` (trailing separators) | **Admitted** | The end-of-batch probe walks separators. |
| Assignment-only `SELECT` | Declined from the sequence, **admitted per statement** | It yields no result set, so it declines the sequence by count; as a statement plan it assigns the executing batch's variables (`AssignmentExpression` finds its variable by name per row). |
| `SELECT` beside statements with no plan, or inside a block, an `IF`, a `WHILE` or a `TRY`, at the top of a batch or in a module body, under a `WITH` prefix too | **Admitted per statement** | Its `Selection` is the plan; the gates are [below](#what-a-statement-plan-declines). |
| `SELECT … INTO` | Declined | It creates its table as it runs. |
| `INSERT … VALUES` / `SELECT` / `DEFAULT VALUES`, `UPDATE` / `DELETE` with or without a `FROM` clause, `MERGE` from a `VALUES` list, a table, a common table expression or a query — into a table or through a view, its `OUTPUT` clause, subqueries and a `WITH` prefix included | **Admitted per statement** | In any batch or module body, beside statements with no plan; the gates are [below](#what-a-statement-plan-declines). |
| `INSERT … EXEC`, a write through a view with a trigger down its chain, a write whose target is a common table expression, a statement under `WITH CHANGE_TRACKING_CONTEXT` | Declined | `INSERT … EXEC` runs its source as it parses — the body it runs keeps its statements' plans ([below](#module-bodies)); the rest are [below](#what-a-statement-plan-declines). |
| `SET` (the whole family), `DECLARE`, `SET @v`, `RETURN` | Declined | A `SET` carries a session effect, not a plan; it parses every time (the pair EF emits costs about a microsecond with the token memo), and a batch holding one keeps its statement plans. |
| A `RETURN`'s, `SET`'s or `DECLARE`'s value, an `IF`'s or `WHILE`'s condition | **Admitted per value** | In a module's body, and in a batch where it holds a subquery (`Simulation.ParseValueByPlan`); a scalar function keeps one whose parse has no effects by itself (`ParseBodyExpression`). |
| DDL, `EXEC`, transactions, cursors | Declined | DDL bumps `SchemaVersion` (it invalidates rather than caches); the rest have no plan object either. |

Everything in the declined column still gets the token memo, which is the part of the front half that can be shared with no replay-safety question at all — because parsing still runs, so nothing parse-time is reused across executions.

## Statement plans

A statement plan is cached **per statement**, not per batch: `Simulation.statementPlanSets` maps the batch's `PlanCacheKey` — or a module body's ([below](#module-bodies)) — to a `StatementPlanSet`, which maps the ordinal in the text's memoized token sequence where a statement starts to a `StatementPlanEntry`.
The batch looks its set up once as it starts, and the dispatch loop runs as it always does — every `SET`, `DECLARE` and condition parses or takes its own value's entry — until an `INSERT` / `UPDATE` / `DELETE` / `MERGE` arm reaches `RunDmlStatement`, or the `SELECT` arm `RunSelectStatement`, which finds the entry for the statement starting at the cursor.
A `SELECT`'s plan is its `Selection`, its split point the end of its parse: the replay jumps the cursor, retakes the parse's locks and flags (`StatementPlanEntry.ReplayParse`), and carries on through the rest of the arm — the trailing-token check, the read permission check, the rows — as the parsed statement does.

**The split point.**
Each parser builds its plan where its last token is consumed and hands it to the execution half — on every execution, cached or not, so the fresh path and the replay run the same code:

| Statement | Plan | Execution half |
|---|---|---|
| `INSERT … VALUES` | `InsertPlan` | `RunInsertValues` |
| `INSERT … SELECT`, `INSERT … DEFAULT VALUES` | `InsertSourcePlan` (the insert's plan and the source `Selection`) | `InsertSourceRows` |
| `UPDATE` / `DELETE` of one target | `UpdatePlan` / `DeletePlan` | `RunUpdate` / `RunDelete` |
| `UPDATE` / `DELETE` with a `FROM` clause | `JoinedUpdatePlan` / `JoinedDeletePlan` (the sources and joins as parsed, the target's slot) | `RunJoinedUpdate` / `RunJoinedDelete` |
| `MERGE` | `MergePlan` | `RunMerge` |

What moved to put each point where it is, none of it raising, so no move reorders an error: `IDENTITY_INSERT` and an `INSTEAD OF` trigger's enabled state are read by the execution half; a joined `UPDATE`'s write masks are applied there, as the single-target form's are; an `INSERT … SELECT`'s `TOP` / `SET ROWCOUNT` limit is settled there; and a parenthesized `INSERT` source reads its closing parentheses before the source runs rather than after, which only a syntax error the compile walk refuses first could observe.
A joined write's execution half narrows, reorders and marks its write target on a copy of the plan's source array, so the plan's own stays as parsed; the target an `UPDATE t … FROM u` appends reads through a per-execution row source like any parsed one.
A `MERGE`'s point is its required `;`, ahead of the permission checks, which were already the first thing its execution did.
The execution half reads no tokens; a Debug build throws if the cursor moved past the recorded end while it ran.

**Recording.**
`RunDmlStatement` arms `BatchContext.DmlPlanRecording` and the `ReplayLockLog` around the parse; the split point (`NoteDmlPlan`) takes the plan, the cursor's checkpoint, the locks the parse took and the statement-frame flags it set (`OpensTransaction`, `CallsUserFunction`, the permanent / temporary object reads, the client `OUTPUT` shape — `StatementPlanRecording.TakeParse`), and disarms the log so the execution half's row locks stay out.
`RunSelectStatement` takes the same from its parse once it ends (`ParseSelectStatementRecording`).
A statement whose execution half fails is still recorded: its parse was complete.
A statement the split point declines is recorded as declined — an entry with no plan, stamped with the schema version — so its later runs parse without arming anything.

**Replay.**
Inside `RunMutation`, exactly where the parse would have run, the replay jumps the cursor to the recorded end (`ParserContext.JumpTo`, only when the token there is the memoized sequence's own), retakes the recorded locks as the replaying session, restores the flags, then runs the execution half.
Everything around the statement — `RunMutation`'s atomicity and undo log, the dispatch loop's error handling, `@@ROWCOUNT`, `NOCOUNT`, Query Store capture, the trailing-token check — is the ordinary path, which is what keeps a replayed statement's errors, their lines and their order the parsed statement's.
Locks come before flags because a parse takes its locks before it reaches anything that sets one; a lock wait that ends the statement ends it with the frame the parse had at that point.

**Why the parse half is safe to skip.**
What a DML parse checks is either decided by the text and the schema — the same key and `SchemaVersion` decide it the same way, and a parse that raised records nothing — or read from the session.
The session reads are handled one of three ways: moved into the execution half (above), repeated from the recording (locks, flags, and the permission checks a parse makes — `INSERT`'s on its target or view and the view's broken ownership chain, a joined write's `SELECT` on each source and its verb on the target, an `INSERT … SELECT` source's reads — each a `CompiledPermissionCheck`), or gated so they can't differ (below).
Nothing a plan holds depends on the principal that parsed it ([below](#principal-independence)).
`DmlPlanReplayTests` (public API) is the differential: each test runs a text several times against one simulation, the later runs replaying, and against a second whose plan cache is emptied before every run, and compares the transcripts — result sets, row counts, every error's number, class, state, line and message, info messages and the table afterwards — over constraint, conversion, truncation (either message, as `VERBOSE_TRUNCATION_WARNINGS` picks), `NOT NULL`, foreign-key, duplicate-key, divide-by-zero and trigger-rollback errors, `XACT_ABORT`, `IDENTITY_INSERT`, `SET ROWCOUNT` and trigger state flipped between runs, a `TOP (@n)` that trims the parsed tuples, identity, rowversion, sequence-default and computed values, a schema change under `OUTPUT INSERTED.*`, explicit transactions, `TRY` / `CATCH`, error lines deep in a batch, Query Store's record of the runs, another session's lock and 8 concurrent replayers — and for `MERGE`, the EF shapes' errors, a trigger rollback under `OUTPUT … INTO @inserted0`, an upsert from a table under `TOP (@n)` and `SET ROWCOUNT`, an `INSTEAD OF` trigger created and toggled between runs, `OUTPUT … INTO` a table whose schema changes, and 8 sessions replaying one plan into their own table variables.
The shapes the joined, view, subquery and source-query plans added run the same differential: `ExecuteUpdate`'s and `ExecuteDelete`'s errors and row counts, a joined write's partners changing between runs under `OUTPUT` of partner columns and `SET ROWCOUNT`, a target the `FROM` clause omits, the joined forms under either `XACT_ABORT` in a transaction, subqueries in `WHERE` and `SET` (Msg 512 and a zero divisor among them), `INSERT … SELECT`'s truncation, overflow, identity, `TOP (@n)` and sequence draws, FROM-less and set-operation sources, `DEFAULT VALUES`, a `MERGE` from a query's multiple matches, writes through a `WITH CHECK OPTION` view, row-level security under a session context flipped between runs, two principals in alternation over a masked `INSERT … SELECT`, a partner table only one may read and a view whose broken ownership chain only one may write through, and 8 sessions replaying one joined `UPDATE`.
The residue's shapes run it too: a write through a view's `OUTPUT` clause over derived columns under divide-by-zero, the `SET` options and `XACT_ABORT`, the view and its base table altered between runs, a masked column through it for principals in alternation with `UNMASK` revoked and granted and `UPDATE` denied, and an `OUTPUT … INTO` a `#temp` recreated in other shapes; an `INSERT … SELECT` into a table a policy names under a flipped session context, its block predicate refusing a row, truncation under either `ANSI_WARNINGS`, the policy switched off and on, the table altered, the principal's `SELECT` revoked and its `INSERT` denied, from a `#temp` recreated between runs, and under a non-schema-bound predicate whose function is altered; the four verbs under `WITH` prefixes over errors, the `SET` options, `XACT_ABORT` in a transaction, schema changes, a recreated `#temp`, principals reading a table only one may read and a masked column through a common table expression, a lock timeout on a common table expression's table, and `WITH CHANGE_TRACKING_CONTEXT` tagging each run's own value.

### What a statement plan declines

Checked per statement, since an earlier statement in the batch can change what the key was taken under (`MayCacheStatementPlan`):

- The batch or body has a plan-cache key (so the READ COMMITTED and session-option gates [above](#the-entry-is-a-statement-sequence) hold), and the statement is not skipping, not being read again for a binder report and not compiling as it runs this time (`StatementsCompiledOnRun`): a deferred statement's first run and an `OPTION (RECOMPILE)` statement's every run send what their compile meets, which a replay wouldn't.
  A statement in a block, an `IF` branch, a `WHILE` body or a `TRY` / `CATCH` qualifies as one at the top does: it parses the same text the same way, a branch not taken is skipped rather than parsed for a plan, and a `WHILE` body's next iteration replays what its first recorded.
- `QUOTED_IDENTIFIER`, the `DateTextSettings`, `ANSI_NULLS`, `CONCAT_NULL_YIELDS_NULL` and the database still equal the key's; the isolation level and the gated options are read live.
- Any principal: the plans are principal-independent ([below](#principal-independence)), so a restricted principal, an `EXECUTE AS` frame and an application role replay what another principal recorded, and a masked column changes nothing.

And per shape, at the split point (`NoteDmlPlan` plus each parser's `admitted`, `TakeParse` for both kinds):

- No session-scoped reference — a global `##temp` table, a TVP, a trigger's `inserted` / `deleted` materialized for its firing alone, a FROM-less `SELECT`'s values settled while parsing — and no informational message queued by the parse (a join-order warning, say), which a replay wouldn't send; no `OPTION (RECOMPILE)`, no `SELECT … INTO`.
  A local `#temp` table or a table variable binds the plan to the table it read, which only a run finding that table under its name replays: a loop's next iteration and the calls that see a caller's table replay, while another session's table, or one created or declared again, parses — a `SELECT` over a `#temp` table in a 20,000-iteration loop went from 1.16 s to 0.58 s, what the same loop over a permanent table costs (measured 2026-10-26, Release), against real's 82 ms.

- A table in the session's own database, a `#temp` table or table variable bound as a query's is, or a stored view writing through to its one base table (`AdmitsDmlPlan`): not a TVP (any session-scoped reference in the statement), a linked server's table, or a table whose writes check the session's SET options (an indexed view, a filtered index, a persisted computed column — `RequiresCorrectSetOptions`).
  A view qualifies with no trigger, enabled or not, on it or on a view down its chain (`ViewChainHasTrigger`), since which way a write through a view routes is settled while parsing from its `INSTEAD OF` triggers' enabled state.
  Its `OUTPUT` clause replays: the reader of the view's columns off a base row holds the chain's parsed projections and nothing of the parsing batch, each read running against the executing one (`SingleBaseViewReader`), and the view's columns it binds carry their masks as definitions.
- A subquery, a derived table and a `MERGE`'s query source replay: their plans are the objects a cached `SELECT` holds, and the scopes a DML statement installs for its own columns while they parse hold the database, never the parse (`TargetColumnTypeResolver`, `UpdateTargetTypeResolver`, `MergeColumnScope`), since a nested query keeps the scope it parsed under — the capture audit refused every one that held the `ParserContext` or the batch.
- No `.modify()` / CLR mutator or variable assignment in an `UPDATE`'s `SET` list.
- An `INSERT … SELECT` into a table a security policy names notes the policy as it parses, ahead of its source query's parse — binding a non-schema-bound predicate, and marking the session so the statement's conversion errors read redacted — and that note is a recorded step (`RowSecurity.NoteWriteWhileParsing`), which the replay makes again in the same place among the parse's locks and checks, stopping to parse instead if a definition change moved the schema version under it.
- An `OUTPUT … INTO` target that is a table variable the batch declares or a table passing the same checks as the statement's own; and a client `OUTPUT` only on a table with no trigger at all, since Msg 334 is settled while parsing and `ENABLE TRIGGER` doesn't bump the schema version.
  A table variable belongs to its batch, so the plan holds its name and each execution writes the executing batch's (`OutputTarget`): every batch running the same text declares it the same way, which keeps the parse's column mapping right for each.
  A table-valued parameter is declined, its type standing outside the key.
- For `MERGE`: a `VALUES` list, a query, or a table in the session's database as the source, a target as above, no `INSTEAD OF` trigger on the target table, enabled or not — which actions such triggers take is settled while parsing from their enabled state (Msg 5316) — and no `.modify()` in an `UPDATE SET`.
- No `WHERE CURRENT OF` and no `XACT_STATE()` (whose mark is a per-statement object).

EF Core's shapes for a table with triggers — `DECLARE @inserted0 TABLE`, then an `INSERT` or `MERGE … OUTPUT … INTO @inserted0` and a `SELECT` from it, and `UPDATE … ; SELECT @@ROWCOUNT` — all replay their DML; the `SELECT` over the table variable parses each time.
So do `ExecuteUpdate` and `ExecuteDelete`'s `UPDATE [b] SET … FROM [Blogs] AS [b] WHERE …` and `DELETE FROM [b] FROM [Blogs] AS [b] WHERE …`, a navigation's `EXISTS` subquery or join included.

### A statement under a `WITH` prefix

The dispatch loop parses a `WITH` prefix's common table expressions ahead of the statement they lead, so a statement under one files its plan where the `WITH` stands, and its recording begins there: `PrepareCtePrefixPlan` arms it before the prefix parses, so the locks, permission checks, statement-frame flags, session-scoped references and queued messages the common table expressions' parse settles are the statement's, and the arm that follows — `SELECT` or DML — carries the same recording on (`ParserContext.CtePrefixPlan`).
A replay finds the entry at the `WITH`, jumps the cursor past the unparsed prefix to the statement's keyword (`StatementPlanEntry.Statement`), for the dispatch loop to route it to its arm as a parse would, and the arm replays from there; where the replay can't run after all — a definition change its locks waited out — the prefix parses again and then the statement (`ParseSkippedCtePrefix`).
A DML statement takes the prefix's locks inside `RunMutation`, where a parse takes them outside it; a lock timeout on a common table expression's table ends the statement the same either way, which `DmlPlanReplayTests.UnderAWithPrefix_ALockTimeoutOnTheCommonTableExpressionsTable` pins.
What the prefix's shape decides follows the statement's ordinary rules: a recursive common table expression marks the statement session-scoped, a write whose target is a common table expression is an updatable view with no stored body and declines, and a `MERGE` reads one as a source as it reads a query.
`WITH CHANGE_TRACKING_CONTEXT (…)` sets the statement's tag as the prefix parses, read from its variable where it stands, so its statement keeps no plan.

### Module bodies

A procedure's, DML trigger's, scalar or multi-statement function's and dynamic batch's body runs its statements through the same dispatch loop, so the same plans serve it once its batch has a key.
A dynamic batch with declarations (`sp_executesql`, `EXEC (…)`) takes the key its compile is remembered under (`DynamicBatchKey`).
A module's body takes `ModuleBodyKey`: the body text, the database, the session settings the plan cache keys on — the module's own `QUOTED_IDENTIFIER` and `ANSI_NULLS`, which the call swaps in, and the caller's `DateTextSettings` and `CONCAT_NULL_YIELDS_NULL` — the default schema of whoever runs it, and in place of a parameter signature the module's object id, whose parameters, schema and `EXECUTE AS` settle every type and name the body binds.
The key is taken by the body's first statement that may have a plan (`BatchContext.StatementPlanModule`), so a body with none — a function's lone `RETURN` — never builds one.
What else a body's binding reads is either repeated per execution or declines, the way a top-level statement's is:

- **The module's version.** `ALTER` and every schema change move the schema version each entry is stamped with, so the next call records again; `DBCC FREEPROCCACHE` and `CLEAR PROCEDURE_CACHE` remove the entries with the batch ones.
- **Recompile requests.** A call that compiles the body afresh — `EXEC … WITH RECOMPILE`, a procedure created `WITH RECOMPILE` — takes no key, and a statement compiling as it runs ([above](#what-a-statement-plan-declines)) parses; `sp_recompile` leaves the entries, which hold nothing a compile sends.
- **Temporary objects.** A `#temp` table binds its statement's plan to the table it read, so a caller's table replays across the calls that see it, while the body's own, created by each call, parses every call — real recompiles such a statement too, on the temp table's own DDL; a table variable belongs to the call, so a statement reading one replays within the call and parses at the next, and a TVP marks its statement session-scoped, so it parses every call.
- **A trigger's pseudo-tables.** `inserted` / `deleted` are a pair kept on the parent and refilled per firing, so a statement over them replays, but only in a firing holding the pair its plan names (`StatementPlanEntry.PseudoTables`, checked by `CurrentStatementPlan`); a firing that found the pair taken parses them as tables of its own ([`triggers.md`](triggers.md#statement-plans-over-the-pseudo-tables)).
- **Principals.** The ownership chain the body runs under (`OwnershipChainOwnerId`), its `EXECUTE AS` frame, masks, row-level security and the permission checks are read as each call runs or repeated from the recording, as for any principal ([below](#principal-independence)).
- **What a call reads of its caller.** `@@PROCID`, the error attribution (`ErrorProcedureName`, `LineOffset`) and the body's variables are read from the executing batch, never the plan.
- **An `INSERT … EXEC` caller.** A procedure or dynamic batch the statement runs keeps its statements' plans, since everything the insert decides about its result sets — whether a set's shape fits the target, the conversion of its rows — runs in the arm or the insert after the statement's parse (`RequireInsertExecAssignable`), and a dynamic batch takes its `DynamicBatchKey` there as anywhere; the `INSERT … EXEC` statement itself still parses.

`StatementPlanReplayTests` (public API) holds procedure, RPC, trigger, function and dynamic-batch calls to a fresh parse's transcript — results, counts, errors with their line and procedure, `ERROR_PROCEDURE` / `ERROR_LINE` in a `CATCH`, `@@PROCID`, loops and branches, each caller's differently shaped `#temp`, a schema change, an `ALTER`, `DATEFORMAT`, `CONCAT_NULL_YIELDS_NULL`, `ANSI_NULLS` and the isolation level changed between calls, principals in alternation through a masked column and a broken ownership chain, `EXECUTE AS OWNER`, row-level security over a flipped session context, a trigger's rollback and Query Store's record, an `INSERT … EXEC` of a procedure and of `sp_executesql` beside a direct call under the `SET` options, an `ALTER PROCEDURE` reshaping its result and permission changes, a procedure's statements under `WITH` prefixes (`XMLNAMESPACES` included) over errors, schema and permission changes and Query Store's record, and a caller's `#temp` recreated under both — and 8 sessions calling one procedure at once; `StatementPlanCacheTests` (Tests.Internal) counts which statements replay.

**A replayed `SELECT` sequence settles its errors.**
The differential found the top-level sequence replay (`ReplayCachedSelections`) diverging from the dispatch loop whenever a cached statement raised: the error reported line 0 rather than its statement's, `XACT_ABORT` left the transaction open, a later statement of the batch never ran, a function body's failed write sent no Msg 3621 and a successful replay left `@@ERROR` standing.
The replay now settles the error as the dispatch loop does (`SettleReplayedError`) and carries on past one that ends only its statement; `StatementPlanReplayTests.SelectSequence_ErrorsSettleAsParsedOnes` and the wire test `CachedSelectSequence_RunsOnPastAnError_AsItsParsedRunDid` pin it.
The same held for the steps a statement's parse took ahead of its rows: a replaying principal refused a read, or a recorded lock that timed out, raised out of the replay at line 0 and ended the batch, where the parsed statement's refusal ends only itself with no result set sent; the replay now settles those as it settles a row's error, minus the result set, which `SelectSequence_AReadAnotherPrincipalIsRefused_SettlesAsParsed` and `SelectSequence_ALockTimeoutOnALaterStatementsTable_SettlesAsParsed` pin.

## The token memo

`Simulation.TokenMemo` (`Parser/TokenMemo.cs`) maps a tokenization identity to the `Token[]` a `ParserContext` walks.
`ParserContext.MoveNext` reads from the array when one is bound and tokenizes live otherwise, collecting as it goes.

**Key** — `(CommandText, Collation, CompatibilityLevel, QuotedIdentifiers)`: every input `Tokenizer.NextToken` reads.
The text and the `QUOTED_IDENTIFIER` setting decide the token shapes, the collation tags string-literal `SqlValue`s, and the compatibility level decides which words are reserved (`REGEXP_LIKE` at 170).
The collation is compared by reference — a database holds one instance and re-collating installs a different one.

**No invalidation.**
Tokenization is a pure function of those four, so an entry can never go stale; unlike a plan, which stamps `SchemaVersion` because it holds resolved schema objects, a memo holds tokens, which *name* schema objects without resolving them.
There is no bump site to maintain.

**It reaches every parse**, not just top-level batches: a procedure / function / trigger body re-tokenizes its stored text through a synthesized `SimulatedDbCommand` on every invocation, and that goes through the same store.

Four rules keep a shared sequence honest — three of them found by things that broke:

1. **Published only on a complete, error-free tokenization.**
   The publish sits where `NextToken` returns null.
   A text the tokenizer refuses (Msg 102 / 103 / 105 / 113) additionally **abandons** the collection at the throw, because the tokenizer leaves its index past the span it was reading, so the dispatch loop's error recovery can resume beyond the refused text and still reach end-of-text — publishing a sequence with the refused span missing.
   Without the abandon, `select 'unterminated` reported Msg 105 on its first execution and Msg 102 forever after.
2. **Collected by ordinal, not by appending.**
   The parser re-reads: `SaveCheckpoint` / `RestoreCheckpoint` moves the cursor backwards *and forwards* (the `FROM`-clause probe scans ahead, rewinds to re-read the select list, then jumps back to where the scan stopped).
   Each token is written at `memoPosition`, the ordinal it belongs at; an appending collector produced a spliced sequence the moment a restore jumped forward, and the replay then parsed to something else entirely.
3. **A text that rewrites the tokenizer's own inputs is never published.**
   `SET QUOTED_IDENTIFIER` (and the `ANSI_DEFAULTS` bundle carrying it), `USE`, and `ALTER` of the current database's collation or compatibility level all change what the characters *after* them tokenize to, so no single sequence is correct for such a text.
   The live parse abandons the memo the moment the inputs move, but that alone isn't enough: tokenizing runs ahead of dispatch, and a lookahead reaching end-of-text over a batch with no separators completes the sequence *before* the statement that flips the setting has run.
   Judging the finished sequence — a scan for those tokens at publish time — needs no ordering assumption at all.
4. **Abandoned mid-parse if the inputs move anyway.**
   Checked per `MoveNext` against the bound key.
   Everything consumed so far was read under the old inputs and stays valid — the character index is one past it — so live tokenization simply resumes.

Tokens themselves are immutable: `Token` holds `(command, startIndex, length)` readonly, and the one mutable member in the hierarchy is `UnquotedString.ContextualKeyword`'s lazy classification, which is an idempotent pure function of the token's own span written to an enum field — a benign race whichever thread gets there first.

Capacity is the plan cache's, with its eviction and admission (see [Capacity](#capacity)).
A parse whose sequence the memo refuses still collects it: Query Store reads a statement's tokens back from it (`ParserContext.StatementTokens`) rather than tokenizing the text again, and the batch compile walk hands its sequence to the run that follows it, which reads it whether the memo kept it or not — a one-off text is tokenized once, and reaches the memo once, which is what lets the memo's admission tell it from a repeated one.

## The shared-plan contract: per-execution state lives per execution

A cached `Selection` is **one object executed by many commands, possibly concurrently**.
Anything that varies per execution must therefore live in execution-scoped state (`BatchContext` / `StatementContext`), never on the plan or its expression tree.
The original single-owner assumption ("Expression instances aren't shared across queries, and query execution is single-threaded") predated the cache; latent violations shipped with it, the first four fixed together after the AW / WWI workload driver surfaced intermittent sim-vs-live divergences in aggregate / window templates under 8-worker concurrency, the rest as a replay on a second connection surfaced them:

- **Aggregate / window bind results** — `AggregateExpression` / `WindowExpression` bound each group's / row's computed value into instance fields before projecting; two concurrent executions interleaved binds and projected each other's values (measured ~1% of reads wrong; zero single-threaded).
  The results move to `BatchContext.BoundProjectionResults` (lazily-allocated, reference-keyed by expression instance); `BindResult(batch, value)` writes it, `Run` reads it through `runtime.Batch`.
- **`TOP (@p)` / `OFFSET @o` / `FETCH @f` counts** — parse-time-resolved ints baked the first execution's parameter values into the plan, freezing EF `Take`/`Skip` pagination deterministically (`@p = 2` then `@p = 5` both returned 2 rows).
  The expressions are stored (`FromClause.OffsetExpression` / `FetchExpression`, `topExpression`) and re-resolved per execution at the top of the row-source closure (`ResolveRowCountLimit` — also applied by the set-op chain's `ApplyTopLevelOrderBy`); parse still resolves once for immediate literal validation (Msg 10742 / 10744 fidelity).
- **`RAND()` draws** — instance-cached, so a cached plan replayed the same "random" value forever.
  The draw freezes in `StatementContext.StatementScopedValues` (per statement execution — cleared by the dispatch loop's top-of-iteration alongside the `UtcNow` refresh), preserving the probe-confirmed per-call-site-per-statement semantics.
- **The statement clock on replay** — `ReplayCachedSelection` bypasses the dispatch loop and never stamped `CurrentStatement.UtcNow`, so a replayed `GETDATE()` read `default(DateTime)`.
  The replay path stamps `UtcNow` + `StartLine` itself.
- **The session scalars** — `@@SPID`, `@@TRANCOUNT`, `@@DATEFIRST`, `@@LANGUAGE`, `@@LANGID`, `@@TEXTSIZE` and `@@LOCK_TIMEOUT` read the `ParserContext` they were parsed under, so a plan one session cached answered every later session with the first one's values (`WHERE session_id = @@SPID` over a DMV found no row).
  They read `runtime.Batch.Connection` instead; a primary-constructor `ParserContext` an expression's `Run` touches is the shape to look for.
- **The session a replay reads as** — a base-table FROM source held the lock-checked scan iterator built over the *parsing* batch, so every replay probed and took row locks as the session that compiled the plan.
  A replay then read past that session's own uncommitted writes, waited with its lock timeout (and ignored its own `NOWAIT`), leaked an `UPDLOCK` read's statement-scoped U lock onto a batch that had already ended, and — once the compiling connection was disposed — raised `ObjectDisposedException` from its cancellation source on meeting another session's lock, which over TDS ended the session.
  A `FOR SYSTEM_TIME AS OF @p` source likewise evaluated its bounds against the parsing batch, answering every replay with the first execution's parameter.
  Both are now a `PerExecutionRows` — `LockCheckedScanRows` and `TemporalRowSource` — built per execution from the batch `FromSource.RowsFor` is handed; enumerating one directly throws, so a missed enumeration site fails loudly.
- **The locks a parse takes** — schema-stability locks as a name resolves, and a FROM source's table-level IS / IX / S / X — were taken by the first execution only, so a replay read through another session's `TABLOCKX` without waiting.
  The SELECT arm records them (`BatchContext.ReplayLockLog`, armed only while a cacheable top-level SELECT parses) into the cache entry beside its plan, and the replay retakes them as its own session before it runs and releases the statement-scoped ones when the statement ends, as the dispatch loop does.
- **What a plan keeps alive** — a closure built while parsing shares its compiler-generated display class with every other closure of the same method, so a runtime row source that captured nothing session-scoped still rooted the parsing batch when a sibling parse-time lambda read it.
  Every cached plan held its compiling connection alive, and an abandoned connection that had compiled one was never finalized and never reclaimed (see [`locking.md`](locking.md#abandoned-session-reclamation)).
  The fix is shape, not policy: a parse-time lambda that reads the batch moves into a static helper (`Selection.ProjectionMasks`, `Selection.TypeResolverOver`) so nothing the plan holds reaches it.
- **Settings the dispatch loop applies around a statement** — a replay under `SET FMTONLY ON` returned rows where the dispatch loop answers metadata alone, and one under `SET TEXTSIZE` returned untruncated values because the loop's post-statement walk is what stamps the client limit.
  `FMTONLY` joined the lookup gate, and the replay stamps `TEXTSIZE` itself.
- **The `OUTPUT` projection** — `OutputProjection` and its `INTO` target held the parsing batch for the rows they project and write, and cached which masks apply on the instance, so a DML plan could not be shared at all.
  Both take the executing batch per row instead, and the masks resolve per call, which only a clause over masked columns pays for.
  An `INTO` table variable is the parsing batch's own table, which a replay would have written in place of its own; the target keeps its name and finds it in the executing batch, and resolving it no longer marks the statement session-scoped.

When adding any executor or expression feature that computes per-row / per-group / per-execution values, bind them through `BatchContext` / `StatementContext` — never through fields on parse-time objects.

**The contract is checked in Debug builds.**
`PlanCacheCaptureAudit.Verify` runs at every promotion and walks everything a cached plan reaches — fields, closures' targets, iterator state machines, collections — stopping at the shared server objects a plan may hold (tables, databases, schema objects, collations, types), and throws on reaching a `BatchContext`, `ParserContext`, `StatementContext`, connection, command, transaction, `SessionToken`, security context, `VariableSlot`, undo log, `#temp` table or table variable its entry doesn't name, or SERIALIZABLE fence state.
Every test that caches a plan therefore checks it, and CI's Debug leg fails on a new capture; the Release build carries no cost.
It catches a reference, not a value: state a parse *copies* out of the session — a folded constant, a setting read into a field — is what the differential tests in `PlanCacheSessionTests` are for.
The one copied value it does catch is the principal's: the parse of every statement the cache may keep is watched (`PlanCacheCaptureAudit.WatchPrincipalReads`, over reads of `SessionSecurityContext.Effective`), and a plan whose parse read it outside a step its replay repeats is refused as it enters the cache ([below](#principal-independence)).

## Principal independence

A cached plan is shared by every principal that sends its text, so it carries definitions and lists, never a decision made for the principal that parsed it; each replay makes those decisions again as its own principal.
The per-principal state a parse meets, and where each piece lives:

| State | On the plan | Decided |
|---|---|---|
| A query's read permissions (`SELECT`, a scalar UDF's `EXECUTE`, a view's broken ownership chain) | `Selection.ReferencedSecurables` / `ReadColumnsByObject` and each view's body reads | Per execution (`CheckReadSources`), replay included |
| `UPDATE` / `DELETE` / `MERGE` target permissions | The target and the written name | In the execution half |
| `INSERT`'s target permission, `CHANGETABLE`'s `VIEW CHANGE TRACKING` | A `CompiledPermissionCheck` among the recorded locks | While parsing — after the compile walk's binder errors and ahead of any row's, which is where real's Msg 229 falls (probed 2026-10-04 against SQL Server 2025) — and again by the replay at the same step |
| A query's output masks (`Selection.ColumnMasks`), a cursor's, `OUTPUT`'s, `SELECT … INTO`'s and `INSERT … SELECT`'s | `DataMask` definitions | At the sink, per execution |
| `UPDATE … SET`'s and `MERGE`'s write masks | `UpdatePlan.SetMasks` / `MergePlan.WriteMasks` as `DataMask` definitions | Once per execution, by the execution half |
| A conversion error's redaction, a variable assignment's mask, a scalar UDF's return mask | Definitions on the expression or the function | When the value is computed |
| A `NEXT VALUE FOR`'s `UPDATE`, metadata visibility in the catalog views and `OBJECT_ID`, the identity scalars | Nothing | When the expression runs |
| `EXECUTE AS` / application-role identity | Nothing — the capture audit refuses a `SessionSecurityContext` | Read from the executing session |
| A table's row-level security predicates | Nothing — the table, whose predicates each execution looks up | As the statement reads or writes, its `USER_NAME()` / `SESSION_CONTEXT` read then ([`row-level-security.md`](row-level-security.md#plan-cache-and-cost)) |
| Name resolution | Objects an unqualified name resolved to through the principal's default schema | While parsing, through the default schema the key holds (below) |

The default schema an unqualified name searches before `dbo` ([`schemas.md`](schemas.md#default-schemas-and-unqualified-names)) is the one binding a plan takes from its principal, so it is a `PlanCacheKey` component: principals sharing a default schema — `dbo` and every user declaring none, the common case — share plans, and a principal with another parses its own.
The batch takes it from the key (`BatchContext.SeedDefaultSchemaName`) rather than reading the session as it parses, and `MayCacheStatementPlan` compares it per statement, since an `EXECUTE AS` earlier in the batch changes it; a recomputation while a parse is watched is excused for the same reason.
The schema name a plan records for a permission message (`ReferencedSecurable`) is the resolved schema's.
Real keys the same way — the `user_id` plan attribute holds the default schema's id, not the user's, so two users sharing a default schema reuse one plan (probed 2026-10-04 against SQL Server 2025) — but shares a text naming nothing unqualified across every default schema (`user_id` -2), which the simulator doesn't distinguish.
`PlanCacheDefaultSchemaTests` (Tests.Internal) runs principals with different and with shared default schemas through one text in alternation, and an `EXECUTE AS` mid-batch.

`MayCacheStatementPlan` (then `MayCacheDmlPlan`) once kept DML plans to `dbo` and to simulations with no masked column, because `UPDATE` and `MERGE` settled their write masks for the parsing principal and `INSERT` checked its target as it parsed; with both following the table, every principal caches.
The `SELECT` cache never had such a gate, and a `CHANGETABLE` reference was the one parse-time check the principal-read watch found it skipping on replay: a plan `dbo` compiled answered a principal without `VIEW CHANGE TRACKING` with rows where a fresh parse refuses it.

A view body bound while the referencing statement parses reads the principal too — a FROM-less body evaluates a scalar UDF there — but nothing it settles changes by principal: any error but a missing name leaves the view's recorded columns, and execution parses the body again as the executing principal, so the watch excuses it.
The compiled-batch memo and the module plans record only whether a compile walk passed, and that walk runs in skip mode, which no permission check reads.

`PlanCachePrincipalTests` (Tests.Internal) runs two principals — logins on their own connections, `EXECUTE AS` frames on theirs, and one connection switching between them — through one text in alternation, the one able to unmask or write beside the one not, and asserts each gets its own answer from a plan recorded once and replayed by both: a masked `UPDATE`, `MERGE` and `DELETE … OUTPUT`, an `INSERT` and an `UPDATE` one principal may not make, and a `CHANGETABLE` read; `DmlPlanReplayTests` holds the same alternations to a fresh parse's transcript.

## Co-fix: `VariableReference` resolves at Run time

Pre-cache, `VariableReference` captured the live `VariableSlot` instance at parse time (`context.Batch.GetVariableSlot(name)`).
That worked cleanly within a single batch because the captured slot is the same one `SET @v` mutates — the slot reference threads the parse-then-execute lifetime.

But that capture binds the reference to the **parsing batch's** `Variables` dict.
A cached `Selection` replayed under a fresh `BatchContext` would still read the original batch's slot — projecting the parse-time parameter value forever, ignoring the new call's parameter binding.

`VariableReference.Run(runtime)` reads `runtime.Batch.Variables[name].Value` at each call.
Intra-batch `SET @v` mutations still surface because the lookup returns the same slot those statements mutate; cross-batch replay correctly picks up the new batch's binding.
Parse-time `context.Batch.GetVariableSlot(name)` is still called once (for the Msg 137 "must declare scalar variable" check and for the `DeclaredType` capture `GetSqlType` needs at parse time).

## Replay path

A cache hit short-circuits the full dispatch via `ReplayCachedSelection`:

- New `BatchContext` for the incoming command (seeds `Variables` from parameters, allocates the same lock / undo / lifecycle scaffolding the standard path would).
- Per statement: the recorded parse-time locks and permission checks are retaken as the replaying session, the read permission check reruns against its principal, and the statement-scoped locks are released when the statement ends.
- `selection.Execute(batch)` runs the cached Selection.
  `MaterializeRows()` drains them, mirroring the standard path's `LastStatementRowCount` accounting — and, like the standard path, keeping the producer's own row form (see [`data-reader.md`](data-reader.md#the-row-form-the-reader-reads)); a result past the first window streams as the standard path's does, the statement's count, Query Store capture, LOB epoch and statement locks settling after its last row ([`data-reader.md`](data-reader.md#rows-go-out-as-the-reader-reads-them)).
- Outcome shape: `SimulatedSqlResultSet` (the only shape we cache — assignment-only Selections never cache).
- `NOCOUNT` and `TEXTSIZE` are stamped on the outcome as the dispatch loop's post-statement walk would, `WriteBackOutputParameters` runs, and queued messages are placed in the outcome stream, same as the standard path.
- Each statement records its Query Store execution, under the command-text span its entry kept (`PlanCacheEntry.Spans`), as the dispatch loop records a parsed one ([`database-options.md`](database-options.md#capture)).

The replay path is also where `PlanCacheHits` increments; misses increment in `CreateResultSetsForCommand` on the fall-through.

## Capacity

The plan cache, the statement plan sets, the compiled-batch memo, the token memo, the statement ends and Query Store's statement shapes share one policy (`BoundedCache`): about 1024 entries (4096 for the shapes), past which an insert evicts the least recently used half.
A full cache admits a new key only on its second arrival, so one-off texts never enter it once it has filled; until then every key is admitted on arrival, so a simulation serving one test caches what it repeats from its first repeat.
Refreshing a known key — a DDL invalidation overwriting under the same key — needs no admission and doesn't grow the cache.

A first-come cap with no eviction, as the cache once had, let a test run's one-off texts — a seed script, hand-written statements with literals — fill it, after which every repeated query compiled on every execution for the rest of the run: over an imported AdventureWorks, an EF-shaped point lookup by key went from 4.7 to 32 µs and a three-table join from 9 to 56 µs once 1024 one-off texts had run (Release, one worker, measured 2026-10-24).
Admitting every one-off text instead and evicting by recency cost a stream of one-off statements about a quarter of its speed, nearly all of it in garbage collection: each cached plan lived long enough to be promoted before a sweep evicted it, and those collections ran over the whole imported database — the second-arrival rule is what took that back.

Statement ends that may carry a secret are pinned rather than bounded, since their entry is what masks the secret wherever the text is reported; under the first-come cap a batch past it reported its password in the clear.

## Test observability

`Simulation.PlanCacheHits` and `PlanCacheMisses` (`long`, `Interlocked.Increment`-mutated) plus `PlanCacheCount` (the maintained entry count) are `internal` and consumed by `PlanCacheTests` to assert hit / miss behavior at boundary conditions: identical-query replay, distinct CommandTexts get distinct entries, DDL invalidation, temp-table disqualification, table-variable disqualification, distinct parameter types get distinct entries, identical parameter types with different values still hit, result correctness across hit / miss, non-SELECT batch bypass.
The sequence rules add: a multi-SELECT batch caches as one entry whose replay reproduces both result sets, a trailing semicolon still caches, a batch mixing a SELECT with an `INSERT` or a `SET` doesn't, the replay refreshes per-statement state (two `RAND()` statements draw twice, on the cached path as on the uncached one), and `@@ROWCOUNT` after a replayed sequence reads the last statement's count.
The shared-plan contract has its own section of tests there: parameterized TOP / OFFSET-FETCH replay resolves new values, RAND re-draws per execution, GETDATE reads the current clock on replay, recursive CTEs decline caching under either anchor shape, and two 8-worker concurrency tests hammer one cached aggregate / window plan asserting zero cross-execution contamination.
`PlanCacheSessionTests` (public API) replays one text across connections: a replay meeting another session's lock after its compiler was disposed times out rather than raising `ObjectDisposedException`, it doesn't read past the compiler's own uncommitted write or another session's `TABLOCKX` insert, it waits with its own lock timeout and honors `NOWAIT`, its `UPDLOCK` read holds for its own transaction and releases outside one, an RCSI replay reads its own statement's snapshot, `FOR SYSTEM_TIME AS OF @p` reads each execution's parameter, and the session-setting differential above.
`PlanCacheRetentionTests` (Tests.Internal) pins that an abandoned connection whose SELECT became a cached plan is still finalized and reclaimed.

`Simulation.DmlPlanHits` and `DmlPlanRecordings` back `DmlPlanCacheTests` (Tests.Internal): EF Core's insert, update-batch, delete, `MERGE`, trigger-table, `ExecuteUpdate` and `ExecuteDelete` shapes (`OUTPUT … INTO @inserted0` included), a `MERGE` from a table, from a query and through a view, a subquery and a correlated `EXISTS`, `INSERT … SELECT` (parenthesized too) and `DEFAULT VALUES`, the joined forms (a target the `FROM` clause omits included) and a write through a view replay statement by statement; a `MERGE` into a table variable each run declares again or onto a table with an `INSTEAD OF` trigger, a client `OUTPUT` on a triggered table, a write through a view with a trigger, a write whose target is a common table expression or under a recursive one or `WITH CHANGE_TRACKING_CONTEXT`, a `#temp` target created again each run or another session's, another isolation level and a key option changed mid-batch all re-parse, while an impersonated principal, a `#temp` target the session keeps, a write through a view with an `OUTPUT` clause, an `INSERT … SELECT` into a table a policy names — schema-bound or not — and a statement under a `WITH` prefix or inside a block replay; a schema change re-parses once and then replays again, `FREEPROCCACHE` drops the plans, parameter types keep separate plans, and an abandoned connection that recorded a plan is still reclaimed.
`Simulation.SelectPlanHits` and `SelectPlanRecordings` count the `SELECT` statement plans, and back `StatementPlanCacheTests` (Tests.Internal) beside the DML counters: a procedure's queries and writes replay from the call after the one that recorded them — called as text, as an RPC, from a `WHILE` loop, through `sp_executesql` — as do a trigger's statements — over the pseudo-tables too, fired per `MERGE` action, through an `INSTEAD OF` on a view, and with a firing nested on the same table parsing its own without displacing the outer firing's plans, while a `GLOBAL` cursor left open over `inserted` makes each firing record afresh — a function's query, a procedure's statements under `WITH` prefixes, and the body an `INSERT … EXEC` runs — a procedure's or a dynamic batch's — while `WITH RECOMPILE` (on the procedure or the call), `OPTION (RECOMPILE)` and a TVP parse every call, a caller's `#temp` table replays while it stands, and a table variable, read or written, replays in its batch's loop and parses in each batch declaring it again, and an `ALTER` or `FREEPROCCACHE` records again.
`PlanCacheTests.TempTableChurnOnAnotherSession_LeavesPlansStanding` pins that another session's temp-table `CREATE` / `DROP` leaves a `SELECT` and a DML plan replaying.
Whether a replay reports what a fresh parse reports is `DmlPlanReplayTests`' and `StatementPlanReplayTests`' ([above](#statement-plans)).

`Simulation.TokenMemo`'s `Hits` / `Misses` / `Count` back `TokenMemoTests`: a repeated DML batch is served on its second execution, a text carrying every token shape replays identically, each `QUOTED_IDENTIFIER` setting gets its own entry while a text that *flips* it mid-batch is never served, a tokenizer error reports the same message on every execution, the back-and-forth-lookahead shape memoizes what it parsed, a procedure body is served across invocations, and 8 workers share one sequence with no divergence.
Those tests deliberately use plan-cache-declined shapes: a bare repeated SELECT is served by the plan cache and never reaches the memo at all, which makes a memo-hit assertion over one silently vacuous.

## Performance impact

Four measurement rules every figure below follows, each learned from a number that misled:

- **One case per process.** Measuring several cases in one process made the results order-dependent by up to 2×, since whichever case ran first absorbed the tiered JIT's warm-up ("fixed text" read 28.3 µs first and 14.5 µs last).
- **Warm by elapsed time, not by an iteration count.** A single-row `UPDATE` batch read ~100 µs after 3,000 iterations and 12 µs after 100,000.
- **How a benchmark resets its table is part of what it measures.** `DELETE` leaves dead pages an insert's reuse walk visits and `TRUNCATE` doesn't, and a table that only grows makes any target scan grow with it — so measure the shape you mean, and say which.
- **Run each case in several processes and compare their allocation counts too.** String hashing is randomized per process, so a cost that depends on a dictionary's enumeration order differs between two processes of one build: a non-`dbo` `SELECT` whose permission check walked `Database.Schemas` until it met `dbo` read 3.9 µs and 10.6 KB per execution in one process and 9.0 µs and 15.8 KB in the next, and a pair of single runs compared that way can show a change that isn't there.

### The plan cache

Measured against `.vs/workload/` benches:

- Point lookup (`SELECT … WHERE pk = @v`): ~0.020 → 0.005 ms steady-state (~4×).
- Multi-join EF shape (3 tables, complex projection, indexed WHERE): ~0.058 ms steady-state.
- AW workload @16 workers: 884 → ~940 qps (~+6%).
- WWI workload @16 workers: flat — runtime is dominated by execution of large report queries, not parse cost.

The cache pays off proportionally to the parse-cost-to-execution-cost ratio.
The complex EF projections with many joins and `OUTER APPLY` chains for owned types — where parse can hit several milliseconds — see the biggest absolute savings.

### The token memo

A/B against the same build with the memo's binding disabled, EF Core 10's own emitted batch texts, steady-state (the row inserted each iteration is deleted again so the table doesn't grow), best of three runs:

| Batch | Memo off | Memo on | Δ |
|---|---|---|---|
| `SET …; SET NOCOUNT ON; INSERT … OUTPUT INSERTED.[Id] VALUES (…)` | 38.4 µs | 34.6 µs | −10% |
| `SET …; SET NOCOUNT ON; UPDATE … OUTPUT 1 WHERE …` | 14.6 µs | 12.4 µs | −15% |
| `SET …; SET NOCOUNT ON; DELETE … OUTPUT 1 WHERE …` | 12.9 µs | 11.0 µs | −14% |
| `SET …; SET NOCOUNT ON; MERGE … OUTPUT` (3 rows) | 199.7 µs | 185.3 µs | −7% |
| The `SET` pair alone | 1.9 µs | 1.2 µs | −35% |
| `EXEC` of a procedure (body re-parses per call) | 29.1 µs | 25.3 µs | −13% |
| A plan-cached `SELECT` | 1.54 µs | 1.55 µs | none — the replay path never tokenizes |

The pattern is the same one the plan cache shows: the saving is a fixed per-text cost, so it reads as a large fraction of a small batch and a small one of a heavy `MERGE`.

**These deltas exceed what a tokenize-only measurement predicts, and the gap is the point.**
Timing `Tokenizer.NextToken` in a loop over the same texts gives 2.4–2.9 µs for the INSERT batch, where the end-to-end saving is ~3.8 µs.
A memo skips more than the character scan: it skips **constructing** the tokens, and construction is where every word is classified against the reserved keywords (then through `Enum.TryParse<Keyword>`, since replaced — see [one-off texts](#one-off-texts-a-cpu-profile-of-the-parse)).
It also makes `UnquotedString.ContextualKeyword`'s lazy classification a once-ever cost rather than a once-per-parse one, because the token instance carrying the memoized field is shared across executions.
An earlier estimate (2026-07-30) put a token cache at "~10% of parse cost, ~5–8% of the operation" and shelved it on that basis; it was measuring the scan and missing both amortizations.
The lesson generalizes: **for a cache, measure by disabling it in the real pipeline, not by timing the work you think it removes.**

**At the EF Core level the win is much smaller**, and the honest number is worth recording: a `SaveChanges` inserting one row measured 203.8 µs against 198.7 µs, and updating one row 52.4 µs against 47.0 µs — roughly 2–9%, because EF's own change tracking, SQL generation and materialization dominate a round trip that spends ~35 µs inside the simulator.
The 3-row `MERGE` shape is dominated by execution (~2.3 ms per `SaveChanges`) and the memo is invisible in it.
The simulator-side batch cost is what improves 10–35%; the fraction of a caller's time that is is the caller's business.

### DML statement plans

EF Core 10 `SaveChanges` through `UseSqlServerSimulator`, one case per process, each process warmed for 8 s and then timed for 6 s (median `SaveChanges`), three processes per case alternating the build without DML plans (A) and with them (B), median of the three (measured 2026-09-29):

| Case | Rows | A | B | Δ |
|---|---|---|---|---|
| Insert (`INSERT … OUTPUT` for one row) | 1 | 39.4 µs | 30.7 µs | −22% |
| Insert (`MERGE`) | 10 | 280.2 µs | 280.8 µs | none |
| Insert (`MERGE`) | 100 | 7.61 ms | 7.74 ms | none (bimodal, p25 ~1.5 ms, p75 ~12.8 ms either way) |
| Update (`UPDATE … OUTPUT 1` per row) | 1 | 35.1 µs | 26.6 µs | −24% |
| Update | 10 | 165.7 µs | 116.1 µs | −30% |
| Update | 100 | 1.55 ms | 1.09 ms | −30% |
| Delete (`DELETE … OUTPUT 1` per row) | 1 | 35.6 µs | 27.8 µs | −22% |
| Delete | 10 | 155.9 µs | 118.5 µs | −24% |
| Delete | 100 | 1.34 ms | 0.97 ms | −28% |

Inside the simulator the single-row `UPDATE` batch goes from 12.2 µs to 7.9 µs and the ten-statement one from 104 µs to 63 µs.
A `Stopwatch` split of the interleaved statement before the change put its parse half at 4.2 µs (`UPDATE`), 3.5 µs (`DELETE`) and 5.5 µs (`INSERT`) against 5.7, 3.6 and 4.5 µs of execution, which matches the in-simulator saving.
The `SaveChanges` saving is about twice that (8.5 µs for the one-row update); the difference wasn't isolated.
A 10-row `MERGE` spent about 17 µs parsing and about 450 µs executing then, which is why its plan waited until [its execution costs](#ef-cores-multi-row-insert) came down.

**The per-statement trigger lookup** is memoized per parent.
A DML statement asks two to five times whether its target carries a trigger, and each ask walked every schema's `Triggers` through `ConcurrentDictionary.Values`, which takes every bucket lock and copies the contents.
In a 10-row EF `MERGE` insert those asks were 8.2% of the simulator's time, `GetValues` alone 6.9%, most of it `AcquireAllLocks`.
`Simulation.TriggersAttachedTo` keeps the answer on the parent stamped with `SchemaVersion`, and the catalog walks that read `.Values` enumerate the dictionary instead (SSS012).
Same method, the build with neither change (A) against both (B) (measured 2026-09-29):

| Case | A | B | Δ |
|---|---|---|---|
| Insert (`MERGE`), 10 rows | 279.3 µs | 272.5 µs | −2% |
| Insert, 1 row | 30.9 µs | 28.6 µs | −7% |
| Update, 1 row | 26.5 µs | 25.4 µs | −4% |
| `OBJECTPROPERTY` / `OBJECT_ID` over `sys.objects`, 50 tables in 3 schemas (ADO.NET, one `SELECT`) | 745.9 µs | 490.0 µs | −34% |

The lookup disappears from the `MERGE` profile, but the `MERGE` stays dominated by its execution, so the EF-level saving there is small.
The catalog query gains most because `OBJECTPROPERTY` finds its object by id through every schema's nine object dictionaries, which each row copied through `.Values`.
The sqllogictest index replay (60.3 s against 61.5 s) and the `SqlServerSimulator.Tests` run (39 s either way) didn't move.

The token memo's EF-level figures above (~200 µs for a one-row insert) came from shorter runs; after a time-based warm-up the same insert measures ~39 µs, so read those as un-warmed.

### EF Core's multi-row insert

EF Core 10's `SaveChanges` for several new rows sends one batch per 42 rows: a `MERGE … USING (VALUES …) ON 1=0 … OUTPUT` for an identity key (into `@inserted0` beside a trigger, which also sends two-row batches as single-row `INSERT`s), and a multi-row `INSERT … VALUES` for a client-generated key.
Those exact texts and parameters were captured from `SaveChanges` and replayed through ADO.NET, one case per process, each warmed for half its run and timed for the other half (8 s runs, 10 s over the 5,000-row table; median batch), at 2, 10 and 100 rows (measured 2026-10-01).
With the target emptied between batches (`TRUNCATE`):

| Shape | Rows | Before | After | Δ |
|---|---|---|---|---|
| Identity key (`MERGE`) | 2 | 14.7 µs | 9.9 µs | −33% |
| Identity key | 10 | 40.6 µs | 21.5 µs | −47% |
| Identity key | 100 | 564 µs | 175 µs | −69% |
| GUID key (`INSERT … VALUES`) | 2 | 8.1 µs | 5.8 µs | −28% |
| GUID key | 10 | 35.0 µs | 16.6 µs | −53% |
| GUID key | 100 | 613 µs | 151 µs | −75% |
| Triggered table | 2 | 53.2 µs | 46.3 µs | −13% |
| Triggered table (`MERGE … INTO @inserted0`) | 10 | 94.2 µs | 65.4 µs | −31% |
| Triggered table | 100 | 866 µs | 420 µs | −51% |
| Computed + `rowversion` columns (`MERGE`) | 2 | 17.6 µs | 11.7 µs | −34% |
| Computed + `rowversion` columns | 10 | 51.6 µs | 27.2 µs | −47% |
| Computed + `rowversion` columns | 100 | 695 µs | 228 µs | −67% |

Over a table already holding 5,000 rows, the inserted ones deleted between batches:

| Shape | Rows | Before | After |
|---|---|---|---|
| Identity key | 2 | 844 µs | 28 µs |
| Identity key | 10 | 1.62 ms | 46 µs |
| Identity key | 100 | 14.7 ms | 0.52 ms |
| GUID key | 100 | 7.0 ms | 0.96 ms |
| Triggered table | 10 | 2.71 ms | 114 µs |

What the time went to, in the order the fixes took it, cumulatively on the identity key at 10 / 100 rows over the emptied target:

- **Query Store's declaration prefix searched the variables quadratically** (41 → 37 µs; 564 → 406 µs, GUID 100 rows 614 → 259 µs).
  It found each named variable's declared spelling by walking every key with a culture-aware compare; it now looks a name up ordinally first.
- **A `MERGE` read its whole target for `ON 1=0`** (406 → 325 µs at 100 rows; the 5,000-row table's 33× above).
  It decoded every target row and ran the ON per target × source pair, so the cost grew with the table, which is what the [DML-plan measurement](#dml-statement-plans)'s bimodal 100-row `MERGE` was.
  An ON settled non-TRUE while compiling, with no `NOT MATCHED BY SOURCE` clause, now reads no target, as real's plan doesn't ([`dml.md`](dml.md#match-strategies)).
- **`ConcurrentDictionary.IsEmpty` takes every bucket lock when the answer is yes** — the per-row uniqueness check's test for another session's pending key asked it once per row (325 → 313 µs); SSS012 now refuses it.
- **Every variable lookup built an ICU sort key** (~80 ns) to hash the name (37 → 29 µs; 313 → 241 µs; GUID 249 → 157 µs): a batch seeds, binds, reads and Query-Store-describes each parameter through `BatchContext.Variables`; `MemoizedNameComparer` memoizes the hash by ordinal text.
- **Every identifier match through a collation ran its full weight compare** (29 → 22 µs; 241 → 178 µs) — resolving `i.[Name]` against the target, the source alias and `INSERTED` once per row; `SQL_Latin1_General_CP1_CI_AS`'s compare of two equal strings also allocated two lists for its ignorable-character tiebreak.
  Identical text now answers equal before either collation family compares.
- Closures allocated per row whether or not a table had a rule or `CHECK`, a `RuntimeContext` per value or OUTPUT column, an unsized parameter dictionary, and a dedup set for a uniqueness probe that found nothing (22 → 21 µs; 178 → 174 µs).
- **Delete-and-insert churn left pages whose slot directory filled them** — each still a reuse candidate for the one dead row it couldn't hold — and every insert that missed the tail page walked each candidate's whole directory ([`heap-storage.md`](heap-storage.md)); the 5,000-row table's 100-row batch went from 6.0 ms to 0.52 ms on that alone.

After them, a thread-time profile of the 10-row identity `MERGE` put about a fifth of the batch in parsing the statement, which the [`MERGE` plan](#merge-statement-plans) then took.

### `MERGE` statement plans

Same captured texts and method as [above](#ef-cores-multi-row-insert) (8 s per process, half warm-up, median batch; two processes per case alternating the build without `MERGE` plans and with them, each case's two runs agreeing within 2%), target emptied between batches (measured 2026-10-01):

| Shape | Rows | Before | After | Δ |
|---|---|---|---|---|
| Identity key (`MERGE … OUTPUT`) | 2 | 9.9 µs | 6.8 µs | −31% |
| Identity key | 10 | 21.4 µs | 16.8 µs | −21% |
| Identity key | 100 | 171 µs | 143 µs | −17% |
| Triggered table (`MERGE … OUTPUT … INTO @inserted0`) | 10 | 66.3 µs | 55.2 µs | −17% |
| Triggered table | 100 | 408 µs | 366 µs | −10% |
| Computed + `rowversion` columns (`MERGE`) | 2 | 11.5 µs | 8.1 µs | −30% |
| Computed + `rowversion` columns | 10 | 27.0 µs | 21.8 µs | −19% |
| Computed + `rowversion` columns | 100 | 226 µs | 194 µs | −14% |

The GUID-key shape (`INSERT … VALUES`) and the triggered table's two-row batch (single-row `INSERT`s with no `OUTPUT`) were plan-cached already and didn't move.
Over the 5,000-row table (10 s runs, inserted rows deleted between batches) the 10-row identity batch went from 45.5 to 36.4 µs and the triggered one from 111 to 101 µs.
The saving is the statement's parse, a fixed cost per statement plus a share per `VALUES` row, so it reads as a third of the smallest batch and a sixth of the largest.

**The compile walk needs no plan.**
A batch that compiled cleanly is remembered under its key and schema version (`compiledBatches`), and a repeat of it skips the walk outright, so a repeated `MERGE` batch parses its statement once per run, not twice — a thread-time profile of the 10-row identity batch puts `CompileBatch` under 1%.
The walk still runs where the memo can't help — a first execution, a batch that looked up or created a `#temp` table, one holding an `OPTION (RECOMPILE)` inlining failure — and there a plan recorded by a run would rarely exist yet; the walk also binds on a throwaway context whose statements record nothing, so it stays a parse (see [below](#the-compile-walk-against-the-run) for what that costs and why the run doesn't reuse it).

### Plans for every principal

EF Core 10's update and identity-key insert texts with a masked column in the table (`email()` on an `nvarchar(100)`, the values written from parameters), replayed through ADO.NET, one case per process, 4 s warm-up then 4 s timed (median batch), three processes per case alternating the build where `MayCacheDmlPlan` (now `MayCacheStatementPlan`) declined both principal kinds below (A) and the principal-independent one (B) (measured 2026-10-04):

| Case | Principal | A | B | Δ |
|---|---|---|---|---|
| `UPDATE … OUTPUT 1`, 1 row | a login's non-`dbo` user | 29.8 µs | 27.1 µs | −9% |
| `MERGE … OUTPUT`, 10 rows (target truncated between batches by a `dbo` session) | a login's non-`dbo` user | 44.3 µs | 27.1 µs | −39% |
| `UPDATE … OUTPUT 1`, 1 row | `dbo` | 9.2 µs | 6.3 µs | −32% |
| `MERGE … OUTPUT`, 10 rows | `dbo` | 36.5 µs | 22.1 µs | −39% |

`dbo` gains too, since one masked column anywhere in the simulation had declined every DML plan.

The non-`dbo` update still ran about three times as long as `dbo`'s, and the gap was the permission checks after all: making every check bypass (`PermissionEnforcement.Bypasses` answering true) put each non-`dbo` case below at `dbo`'s time.
Each check walked every stored permission row — a user database starts with 235, nearly all `public`'s `SELECT` on the system objects — once per object and again per column the statement named, and found the object again by id in a walk of every schema's objects to ask for its owner.
The sampling profiler attributed 29–45% of the non-`dbo` `SELECT` to `BeginQueryStoreCapture`'s `Stopwatch.GetTimestamp`, a safe point, rather than to the checks.

Kept, each by its own A/B (alternating builds, one case per process) and documented on its declaration:

- the checker reads the rows stored on each satisfier's securable from an index (`PermissionRows`) rather than walking them all — the non-`dbo` `SELECT` 19.4–22.3 → 3.9–6.2 µs, the masked `UPDATE` 17.9–23.4 → 7.3 µs;
- a check holding the object asks it for its owner (`Ownership.RegisteredOwnerId`) — the object a column target, a recorded read (`ReferencedSecurable.Securable`), a procedure or a scalar function carries — so no check walks the schemas by id, which took the process-to-process spread out of every case (the `SELECT` 3.8–8.8 → 3.8 µs, a procedure call 10.4–11.8 → 10.0 µs);
- the satisfiers a check builds are enumerated from the permission graph's links rather than collected into a list (−1.4 KB per `SELECT`);
- an object with no column-level row answers every column as it answers itself (`PermissionChecker.HasColumnRows`), so a granted object skips the per-column checks (the `SELECT` 3.7 → 3.1 µs);
- an `UPDATE` plan keeps the columns its statement reads and assigns (`UpdatePlan.ColumnTargets`) rather than visiting its expressions per execution (7.0 → 6.5 µs, −2 KB);
- a database request falling through to the login's server permissions builds its server-principal closure once for the whole covering chain (`ServerLoginRights.Implies`), which every unmasked column's refused `UNMASK` reaches (the masked `SELECT` 4.9 → 4.45 µs).

Not built: a memo of check answers per principal and securable.
It would have to follow the permission rows, role membership — which `sp_addrolemember` changes without a schema-version bump — object, schema and role ownership, and the login's server permissions and roles, for the 0.3–0.6 µs a single-row statement's checks still cost; a closure cached per principal was passed over for the same reason.
`PermissionChangeReplayTests` (Tests.Internal) holds a cached plan to a fresh parse's answers across a grant and revoke, a column deny, a role-membership change in both forms, `ALTER AUTHORIZATION` on an object and a schema, a rolled-back revoke, an ownership chain an owner change breaks, and `EXECUTE AS` / `REVERT`.

The same texts in every shape the work touched, the target table 100 rows (the `INSERT` and `MERGE` target truncated every 1,000 and 100 executions by a `dbo` session), one case per process, 3 s warm-up then 3 s timed (median batch), the two builds alternating (measured 2026-10-05).
A non-`dbo` login and an `EXECUTE AS USER` frame, before → after; an `email()` mask on the table's `nvarchar` column changed nothing for the statements that write around it (`UPDATE`, `INSERT`, `MERGE`), and a security policy on another table nothing for any case, so the masked rows below are the reads that return the column:

| Case | `dbo` | Login | `EXECUTE AS USER` |
|---|---|---|---|
| `SELECT` one row by key | 2.7 µs | 17.1 → 3.1 µs | 22.2 → 3.0 µs |
| … reading the masked column | 2.7 µs | 21.1 → 4.3 µs | 19.4 → 3.6 µs |
| EF Core's `UPDATE … OUTPUT 1`, one row | 5.9 µs | 17.9 → 6.4 µs | 17.9 → 6.4 µs |
| EF Core's identity `INSERT … OUTPUT` | 4.8 µs | 8.5 → 5.3 µs | 7.1 → 5.2 µs |
| EF Core's `MERGE … OUTPUT`, 10 rows | 19.3 µs | 25.6 → 20.0 µs | 25.8 → 19.7 µs |
| `SELECT` of 1,000 rows | 163 µs | 148 → 173 µs | 178 → 166 µs |
| … reading the masked column | 162 µs | 264 → 260 µs | 257 → 217 µs |
| `CommandType.StoredProcedure` call of a one-row `SELECT` | 9.5 µs | 12.2 → 10.1 µs | 14.4 → 10.1 µs |
| … reading the masked column | 10.0 µs | 19.8 → 12.2 µs | 18.3 → 11.3 µs |

The 1,000-row scan is within its run-to-run noise (±15%) for every principal before and after; with a masked column the remainder is masking 1,000 values, which `dbo` doesn't do.

### EF Core functional workload

Measured 2026-10-02 with four classes of EF Core 10.0.2's own `EFCore.SqlServer.FunctionalTests` — `NorthwindMiscellaneousQuerySqlServerTest` (942 tests), `GearsOfWarQuerySqlServerTest` (1,195), `GraphUpdatesSqlServerIdentityTest` (1,788) and `NorthwindBulkUpdatesSqlServerTest` (180) — one class per process, through the in-process connection (the local `.vs/efcore-shakedown` harness's `EFSIM_INPROC=1` mode) and once over the TDS endpoint.
The plan cache is not where that workload's time goes; this records where it does, because the answer decided which passes changed.

**The simulator is the minority of a class's wall time.**
A class run is 14–41 s, of which about 10 s is the test platform discovering the suite's 51k tests, and in the query classes 11–20 s is the JIT compiling the dynamic methods EF Core builds for its shapers and the tests' expected results.
The simulator's own share was isolated by capturing every ADO.NET call a class made and replaying the stream against a fresh `Simulation` in a process of its own (a scratch harness, not in the repo): cold — one replay, JIT included, which is what a class run pays — and warm, a later pass in the same process.

| Class | Run, before → after | Simulator cold | Simulator warm |
|---|---|---|---|
| Northwind miscellaneous | 41.3 s → 38.7 s | 5.60 s → 4.64 s | 2.86 s → 1.06 s |
| Northwind bulk updates | 14.9 s → 13.6 s | 3.80 s → 3.08 s | 1.45 s → 0.68 s |
| Graph updates | 23.1 s → 23.1 s | 2.84 s → 2.91 s | 0.67 s → 0.65 s |
| Gears of War | 28.6 s → 28.8 s | 4.23 s → 4.23 s | 3.13 s → 3.13 s |

Gears of War's 3 s is real time: its seed script waits `WAITFOR DELAY '00:00:03'` for full-text population, which the simulator honors.
The cold-minus-warm gap, 2.2–2.8 s in every class, is the runtime's tiered JIT over the simulator's code — about 0.6 s compiling some 4,500 methods at tier 0, the rest running them unoptimized — and dominates the graph-updates class, whose 19k commands cost ~30 µs each warm.
A replayed run checks behavior too: each command's results hash into a digest, and every kept change left all four digests byte-identical.

Four passes were kept, each measured by replay A/B (alternating builds, one case per process), and each documented on its declaration:

- the scan prefilter pushes `[NOT] LIKE` (`IsSourceLocalLike`), so a `LIKE N'A%'` leftmost source of a cross join feeds its 30 rows to the join rather than 689k tuples;
- a joined `UPDATE` / `DELETE` prefilters its target (`NarrowMutationJoinSources`), so EF Core's `ExecuteDelete` over a navigation runs its `APPLY` body only for target rows the WHERE keeps;
- the semi-join switch keys EF Core's NULL-matching correlation (`TryClassifyNullMatchingCorrelation`);
- `Token.LineAt` counts with a vectorized scan — every statement asks for its starting line, so a long seed script paid a scan of its prefix per statement.

**The sampling profiler misled repeatedly.**
EventPipe's sampler stops a thread at a safe point, so a sample lands where the code polls, not where it spends: `Thread.PollGC`, `Monitor.Enter_Slowpath`, `Array.Copy`, `DateTime.UtcNow` and `Stopwatch.GetTimestamp` led the leaf lists while the work sat in their callers.
Three changes chasing such leaves measured flat and were dropped: `SourceColumnMemo` growing by doubling with a next-slot cursor (allocation −8%, time ±1%), `LockManager` pulsing its gate only when a waiter waits (0%), and settling a sorted projection's `NEXT VALUE FOR` walk once per plan (±1%, where the sampler said 4%).
What the replay's per-statement timing found instead — a handful of statements carrying most of two classes' warm time — is what the kept passes answer.

Two runtime-level levers were measured and are not the library's to pull: ReadyToRun-compiling the simulator cut the cold replay by ~0.5 s in two classes and nothing in the third, but slowed the warm passes 8–30% and doubles the assembly (7 MB → 14.5 MB); `DOTNET_TieredPGO=0` cut the graph-updates cold replay 28%, a setting of the consumer's process.

Over TDS a `SELECT 1` round trip is ~180 µs against ~8 µs in process (real SQL Server 2025 on the same machine: ~320 µs), which is the whole difference in the one class it shows in: graph updates runs ~11 s of tests in process and ~17 s over the wire, while the query classes, whose time is EF Core's own, run the same either way.

#### Second pass: the simulator inside the test process

Measured 2026-10-03 over the same four classes plus `ComplexNavigationsQuerySqlServerTest` (622 tests) and `JsonQuerySqlServerTest` (445), with a third measure beside the replay's two: the time a class run spends inside the simulator's own calls (execute, read, next result, close), summed by a timing wrapper around the in-process connection.
That in-process figure is the one the earlier replays understated.

| Class | In process, before → after | Replay cold | Replay warm |
|---|---|---|---|
| Northwind miscellaneous | 3.36 s → 3.00 s | 4.45 s → 3.51 s | 1.08 s → 0.93 s |
| Northwind bulk updates | 2.90 s → 2.12 s | 2.84 s → 2.32 s | 0.63 s → 0.56 s |
| Graph updates | 3.49 s → 3.30 s | 2.75 s → 2.67 s | 0.62 s → 0.62 s |
| Gears of War (less its 3 s `WAITFOR`) | 1.08 s → 1.09 s | 1.24 s → 1.19 s | 0.15 s → 0.15 s |
| Complex navigations | 0.79 s → 0.76 s | 0.94 s → 0.93 s | 0.29 s → 0.26 s |
| JSON query | 0.58 s → 0.59 s | 0.74 s → 0.73 s | 0.18 s → 0.17 s |

The replay's cold column now includes constructing the `Simulation`, which the earlier table's didn't; every replayed result hashed identically before and after.

**Inside the test process the simulator runs mostly unoptimized.**
Graph updates spends 3.5 s in the simulator in process against 2.6 s for a cold replay and 0.6 s warm, and a JIT trace of the class run shows why: of the ~2,900 simulator methods it compiles, 187 reach the optimized tier and 1,730 stop at the instrumented copy the runtime builds on the way there.
A method only starts counting its calls toward tier-up once no new method has been compiled for 100 ms, and EF Core compiles methods for every query it shapes, so in a test process that pause rarely comes.
Two process settings confirm it and stay the consumer's to choose: `DOTNET_TC_CallCountingDelayMs=0` cut graph updates from 3.5 s to 1.7 s in the simulator and from 23.5 s to 16.3 s of wall time, and `DOTNET_TieredPGO=0` to 2.3 s and 17.9 s.
The library's own lever is `[MethodImpl(Tiering.OptimizeFirstCall)]` (`MethodImplOptions.AggressiveOptimization`), now on twenty methods of per-statement and per-row bookkeeping — lock grant and release, the seek cache's entry resolution and rebuild, I/O statistics, the name memo, statement begin — chosen because they make no virtual or delegate call, the only thing the profile-guided recompile they give up would have bought them.
Measured alone it took 4% off graph updates and 6% off Northwind in process and 13% off the Northwind cold replay, at the price of ~10 ms of optimized compilation per process; the warm replays moved under 1%.
A wider set taking in the join and seek planners, whose expression trees call virtually, took 6–7% in process but slowed the warm replays 5–11%, so it was dropped.

**Startup** — a bare `new Simulation()`, connection, `SELECT 1`, `sys.databases` probe and a short CREATE / INSERT / SELECT script in a fresh process — went from ~398 ms to ~368 ms, and constructing the `Simulation` from ~131 ms to ~110 ms.
The constructor's share was mostly the type initializers: `Simulation`'s 43 KB of static-field IL (23 ms to compile before it ran), half of it the datatype-info tables' 3,000-odd boxed cells, a `RegexOptions.Compiled` collation-name pattern (emitted and compiled at startup, which also made `CreateDbConnection` cost 20–60 ms by chance of timing), and `BuiltInResources`' built-in permission table.
The datatype-info tables and the permission table moved into types of their own, initialized on first read, and both regexes became `[GeneratedRegex]`; a catalog view's seek-column ranking dropped the LINQ sort a first catalog read compiled for it.
Part of the constructor's gain reappears in later statements, which now compile the BCL code the compiled regex used to compile first, so the whole-script figure is the honest one.
The first command of every class, the fixture's `sys.databases` probe, still costs ~160 ms cold: building every catalog view (~50 ms, about half of it compiling the `Register*` methods) and compiling the parse and execute path.
What remains of the cold cost is a long tail — ~5,400 methods at ~0.1 ms each for Gears of War, whose cold replay is 55% compilation.

**A fresh simulation's own allocation**, which a suite building one per test pays every time, was 540 KB for `new Simulation()` and 635 KB with a connection opened, three quarters of it two things: the seeded permission rows every database copied into a list of its own (now held as the shared seed arrays until something reads or changes them, which a `dbo`-only test never does), and the concurrent dictionaries of every schema, database and key store, each striped over a lock object per processor (sixteen here) where only DDL writes them (now one stripe and no preallocated table).
It now allocates 121 KB and 149 KB, under `main`'s 171 KB and 215 KB, and fifty constructions with a connection opened take 4.4 ms against 6.7–7.0 ms before, `main`'s time (Release, measured 2026-10-24 on a 16-core box).
A first `CREATE TABLE` / `INSERT` / `SELECT` in it still allocates 217 KB against `main`'s 54 KB: the table's page, its per-table lock and statistics dictionaries, some of which every row lock writes and so keep their striping, and a first catalog read's caches.

Kept, each measured by alternating builds one case per process:

- an uncorrelated deferred source inside a per-row body is materialized once per statement rather than once per enclosing row (see [`joins.md`](joins.md#deferred-sources-materialize-once-per-enumeration)) — EF Core's `ExecuteDelete` over a navigation, 91 → 42 ms, and the bulk-updates class 21% warm;
- ORDER BY elimination over a join sorted by its leftmost source's unique key ([`indexes.md`](indexes.md#order-by-elimination)) — the three-way cross join `TOP (1)` from ~92 ms to ~31 µs, Northwind 16% warm;
- the seek journal finds its replay start by binary search (`Heap.FirstSeekJournalEventAfter`) instead of walking all 512 events, the third cost the first pass left — the Northwind seed's inserts 170 → 160 ms cold;
- the tiering attribute and the startup changes above.

Measured flat and dropped: the name memo (`SourceColumnMemo`) starting its scan after its last hit, and again growing by doubling over immutable entries (allocation −4% per statement, time unchanged in replay and in process) — the sampler put an eighth of graph updates' simulator time in it, which was its safe-point bias rather than the memo's work; building the eight non-default Latin1 weight tables lazily (2 ms); and moving `BuiltInResources`' other large tables out of its initializer, worth ~7 ms on the first catalog read, left in the backlog.

### Joined, view, subquery and source-query plans

ADO.NET against a 1,000-row `Blogs` (clustered on `Id`) and a 5,000-row `Posts` indexed on `BlogId`, one case per process, 3 s warm-up then 3 s timed (median of 0.25 s blocks), three processes per build alternating the build at the previous commit (A) and this one (B), the median of the three (measured 2026-10-08):

| Shape | A | B | Δ |
|---|---|---|---|
| EF Core `ExecuteUpdate`, one row by key (`UPDATE [b] SET … FROM [Blogs] AS [b] WHERE [b].[Id] = @p0`) | 144.9 µs | 6.5 µs | −96% |
| EF Core `ExecuteDelete`, one row by key | 639 µs | 7.0 µs | −99% |
| `ExecuteDelete` over a navigation (`… WHERE [v].[Id] = @p0 AND EXISTS (…)`) | 702 µs | 9.5 µs | −99% |
| Two-table joined `UPDATE`, one target row | 21.4 µs | 9.3 µs | −56% |
| Two-table joined `DELETE`, one target row | 25.4 µs | 10.3 µs | −60% |
| `UPDATE … SET v = (SELECT COUNT(*) …)` by key | 25.5 µs | 8.7 µs | −66% |
| `INSERT … SELECT` of one row | 16.0 µs | 5.6 µs | −65% |
| `MERGE` from a grouped query | 47.1 µs | 9.8 µs | −79% |
| `UPDATE` through a one-table view | 7.6 µs | 6.1 µs | −20% |
| `UPDATE … WHERE Id IN (SELECT …)` (Django's related-filter shape) | 185 µs | 164 µs | −11% |
| A single-table `UPDATE` by key, plan-cached in both | 5.64 µs | 5.63 µs | none |

The `ExecuteUpdate` / `ExecuteDelete` collapse is mostly the [lone-target seek](dml.md#joined-row-sources) — the alias form scanned the whole table, about 14 µs with the seek alone — and the plan takes the rest; the `DELETE` cases scan a 5,000-row table at A.
The other shapes save their parse, a fifth to four fifths of the statement.
The `IN (<query>)` update saves its parse but still judges all 1,000 target rows, which is [a backlog item](backlog.md#complex-query-execution--perf-residuals).

**A temp table churned beside cached plans.**
The same method, with a second session running `create table #x (a int); drop table #x` between each timed execution (untimed): a plan-cached point `SELECT` 19.5 → 3.4 µs (3.1 µs with no churn) and the single-table `UPDATE` 12.1 → 6.0 µs, since a temp table's DDL no longer stales every plan ([above](#invalidation-simulationschemaversion)).

**The suites.**
The sqllogictest replays, the two builds alternating twice: `refs/random` 50.3 / 52.0 s at A against 49.5 / 51.5 s at B, `refs/index` 66.0 / 65.6 s against 64.4 / 66.3 s — flat, its texts being unique.
EF Core 10.0.2's functional classes in process (`EFSIM_INPROC=1`, the two builds alternating twice, wall time of the class run): bulk updates 13.2 / 12.7 → 12.9 / 12.8 s, graph updates 22.9 / 23.1 → 22.9 / 23.0 s, Northwind miscellaneous 38.4 / 38.1 → 38.1 / 38.2 s, every outcome the same — each test there sends its statement once, so neither a cached plan nor a remembered compile has a second run to serve.

### Module bodies and `SELECT` statement plans

ADO.NET against a 1,000-row table clustered on `Id`, one case per process, 3 s warm-up then 3 s timed (median of 0.25 s blocks), three processes per build alternating the build at the previous commit (A) and this one (B), the median of the three (measured 2026-10-08):

| Shape | A | B | Δ |
|---|---|---|---|
| A one-`SELECT` procedure by key, as an RPC | 9.9 µs | 4.8 µs | −52% |
| A two-statement procedure (`SELECT`, `UPDATE`), as an RPC | 20.4 µs | 9.6 µs | −53% |
| … as `EXEC p2 @id` | 24.2 µs | 11.7 µs | −52% |
| A ten-statement procedure (assignment, `SELECT`s, `UPDATE`s, `INSERT`, `DELETE`, an `IF`) | 96.1 µs | 34.7 µs | −64% |
| The two-statement procedure called 100 times from a `WHILE` loop, per call | 22.3 µs | 11.3 µs | −49% |
| `sp_executesql` of a `SELECT` and an `UPDATE` | 26.5 µs | 12.7 µs | −52% |
| `SET NOCOUNT ON; SELECT … WHERE Id = @id` | 10.5 µs | 4.6 µs | −56% |
| A scalar function assigning through a `SELECT`, called over 1,000 rows | 8.82 ms | 3.90 ms | −56% |
| A scalar function `RETURN @x * 2` over 1,000 rows | 1.13 ms | 1.11 ms | none |
| A non-inlined `DECLARE` / `IF` / `SET` / `RETURN` function over 1,000 rows | 3.29 ms | 3.25 ms | none |
| A single-row `INSERT` firing a trigger that copies `inserted` | 24.8 µs | 23.7 µs | within noise |
| A plan-cached point `SELECT` (the sequence replay) | 2.97 µs | 2.96 µs | none |

A body's saving is its statements' parse, as a batch's DML plans' is, so it scales with the statements a call runs and leaves the rest of the call — the child batch, the `ModulePlan` check, the dispatch — where it was; a procedure call still costs about 2 µs more than the same `SELECT` replayed as a batch.
The `RETURN`-only function and the trigger have no statement a plan serves ([below](#not-modeled--future)).
The sqllogictest replays, whose texts are unique, didn't move — `refs/random` 51.0 / 50.7 s before against 50.6–51.7 s after, `refs/index` 66.3 / 65.7 s against 66.4–67.7 s — nor did EF Core 10.0.2's functional classes in process (stored-procedure updates 3 s, bulk updates 2 s, graph updates 11 s, Northwind miscellaneous 27–28 s, the same outcomes either way).

Values, conditions, bodies read per row and rows an `APPLY` runs for (Release, this container, best of two, before → after, real beside; measured 2026-12-30):

| Shape | Before | After | Real |
|---|---|---|---|
| `RETURN (SELECT … WHERE key = @x)`, per call | 96 µs | 15 µs | 1 µs |
| `RETURN CASE WHEN EXISTS (…) …`, per call | 71 µs | 15 µs | 1 µs |
| `CROSS APPLY` of a multi-statement function, 2,000 rows calling it with 50 values | 4,950 ms | 143 ms | 1,330 ms |
| … of an inline aggregate, 500 rows with 50 values | 1,190 ms | 145 ms | 43 ms |
| `EXISTS` on a range of the outer row's group, 2,000 rows over 20,000 | 290 ms | 27 ms | 60 ms |
| `x IN (SELECT … WHERE q.g < p.g)`, 1,000 rows over 20,000 | 3,750 ms | 240 ms | 4 ms |
| `CROSS APPLY (SELECT TOP 1 … ORDER BY …)` by a unique key, 20,000 rows | 80 ms | 80 ms | 20 ms |

### The compile walk against the run

A throwaway build that skipped `CompileBatch` outright bounds what sharing the walk's parse with the run could win (one process per case, 2 s warm-up then 2 s timed, measured 2026-10-08):

| Batch | Walk and run | Run alone | Walk's share |
|---|---|---|---|
| Ad hoc point `SELECT` (a distinct text each execution) | 21.6 µs | 12.7 µs | 41% |
| Ad hoc two-table join and aggregate | 52.8 µs | 33.3 µs | 37% |
| Ad hoc single-row `UPDATE` | 13.0 µs | 8.8 µs | 32% |
| A repeated batch creating, filling, reading and dropping a `#temp` | 84.9 µs | 45.6 µs | 46% |
| A repeated `EXEC sp_executesql` | 21.2 µs | 14.8 µs | 30% |
| A repeated parameterized EF batch (`UPDATE … ; SELECT …`) | 19.9 µs | 18.8 µs | 5% |
| A repeated procedure call, as text or as an RPC | 26.0 / 23.4 µs | 26.7 / 23.5 µs | none |

The last two already skip the walk (`compiledBatches`, `ModulePlan`), paying at most the memo's lookup, and the repeated `sp_executesql` now does too: remembering a dynamic batch's compile (`DynamicBatchKey`) took it from 21.7 to 15.3 µs, the bound.
The ad hoc and `#temp` rows are what's left, and the walk can't simply be skipped there — see the [backlog entry](backlog.md#complex-query-execution--perf-residuals) for why; [one-off texts](#one-off-texts-a-cpu-profile-of-the-parse) below took the parse's constant factors first.
Those rows didn't move (ad hoc `SELECT` 21.3 → 21.5 µs, join 51.6 → 51.2 µs, `UPDATE` 13.0 → 13.0 µs, the `#temp` batch 81.6 → 80.6 µs).

**A first compile's plain queries run on the walk's own parse.**
The walk's skip-mode parse can't serve the run — it binds lock plans as `Bypass`, a missing table as a placeholder, and settles what only a compile does — so for a `SELECT` it parses the statement as the run would instead (`Simulation.TryParseQueryForRun`): skip mode and create-time binding set aside, under `BatchContext.ParsesForRun`, which makes every lock, parse-time permission check and statistic the parse would take a logged step rather than an act, and declines anything else that would act on the server rather than bind — a wait on another session's change, a message, a memory-optimized table's isolation check.
The parse is filed on the running batch (`BatchContext.WalkPlans`), and the statement's first execution replays it where it would have parsed the statement again, exactly as it replays a cached plan, taking the logged locks and checks then, loading the deferred statistics where its own parse would have loaded them, and filing the plan in the cache as its own parse would have been filed, which a loop's later executions replay — so a query in a branch the run never takes is left to the run that does.
The walk still takes a name's Sch-S as it binds, as it always has, so a batch still waits at compile on another session's redefinition.

What the walk's own parse settles beyond binding is why some statements decline, parsed by the walk its way and by the run again: a hint (a join hint's warning, an optimizer refusal), a user or CLR function call (its inlining, settled compiling), a temporary table or table variable, a sequence, a FROM-less query evaluated as it parses, `SELECT … INTO`, three- and four-part names, `FIPS_FLAGGER`, a security policy (bound with the batch), and a session under the settings a cached plan stays out of.
Nor is a statement past a `CREATE`, `ALTER` or `DROP` in its batch attempted (`BatchContext.WalkMetDdl`): the run's DDL leaves any plan parsed past it stale by the time the run reaches it, and over a table the batch creates the attempt only throws.
That spared the commonest one-batch test — create a table, fill it, read it, on a new simulation — an attempt costing about a seventh of the batch (measured 2026-10-25).
A token pre-scan (`ReadsAsPlainQuery`) turns most of those away before the parse begins, since an attempt abandoned partway costs its parse; what it can't see — a view's body bound as the query parses, an error — abandons by throwing (`RunParseDeclinedException`), and the parser's statement state is put back (`ParserContext.StatementState`) for the walk's own parse to begin as if the attempt never ran, which `RunParseAudit` checks field by field in a Debug build.

**Writes run on it too.**
A plain `INSERT`, `UPDATE` or `DELETE` parses for the run the same way (`Simulation.ParseWriteForRun`), inside the mutation scope the walk's own parse runs in, as far as its split point (`NoteDmlPlan`).
There the plan is taken and the walk gets its skip mode back, so the execution half runs skipped as it does after the walk's own parse; a plan the split doesn't take declines.
Fewer writes qualify than queries, because some routes run the statement without ever reaching a split point: an `INSTEAD OF` trigger or a partitioned view behind a view, an executed source.
So the token pre-scan (`PlainWriteTarget`) takes only a one- or two-part target with no `TOP`, hint, `OUTPUT` or joined `FROM`, and the attempt starts only once that name finds a table.
That check also spares a batch writing a table it creates ahead of the write the cost of an attempt bound to fail.
A view or remote target the parse meets anyway declines (`RouteViewWrite`, `ParseDmlTargetName`), and a Debug build raises if a write parsed for the run ever returns without reaching its split.
Measured as below, a ten-column `INSERT … VALUES` went from 20.3 µs and 26.8 KB to 17.8 µs and 24.5 KB, and an `UPDATE` of two columns by key from 14.3 µs and 28.9 KB to 13.4 µs and 26.7 KB (measured 2026-10-25).
Of that `UPDATE`'s remaining walk, about 2.5 µs is its parse for the run, with the walk's per-statement scaffolding and Query Store's capture (about 2 µs) the rest of a one-off write's overhead.

A `MERGE`, the writes above the walk turns away, a statement under a `WITH` prefix and a module body still parse twice (see the [backlog](backlog.md#complex-query-execution--perf-residuals)).

ADO.NET over the one-off harness, medians of three processes per build alternating, the baseline the commit before (measured 2026-10-25):

| Shape | Before | After | KB per execution |
|---|---|---|---|
| Point `SELECT` by key | 20.3 µs | 15.3 µs | 34.0 → 25.5 |
| Three-table join with `WHERE` and `ORDER BY` | 72.6 µs | 54.1 µs | 73.5 → 56.2 |
| EF-style parameterized `SELECT` | 59.5 µs | 46.5 µs | 59.4 → 44.8 |
| SMO-style `sys.tables` query | 90.1 µs | 57.6 µs | 105.4 → 62.7 |
| SMO's column query | 184.5 µs | 123.7 µs | 143.8 → 95.0 |
| `INSERT … VALUES` of 10 columns | 21.0 µs | 20.0 µs | 29.4 → 26.8 |
| `UPDATE` of two columns by key | 15.1 µs | 14.8 µs | 29.7 → 28.9 |

### Trigger bodies over their pseudo-tables, and function calls

ADO.NET against a 1,000-row table clustered on `Id` under an `AFTER INSERT, UPDATE, DELETE` trigger writing `inserted FULL JOIN deleted` into an identity-keyed audit table, one case per process, 3 s warm-up then 3 s timed (median of 0.25 s blocks), three processes per build alternating the build at the previous commit (A) and this one (B), the median of the three (measured 2026-10-08):

| Shape | A | B | Δ |
|---|---|---|---|
| A single-row `UPDATE` firing the trigger | 56.4 µs | 16.0 µs | −72% |
| A 100-row `UPDATE` firing it | 638 µs | 589 µs | −8% |
| A single-row `INSERT` and `DELETE`, two firings | 95.2 µs | 26.7 µs | −72% |
| A 100-row `INSERT … SELECT` and `DELETE` | 1,266 µs | 1,122 µs | −11% |
| A one-row `MERGE` firing it (update or insert) | 59.1 µs | 17.4 µs | −71% |
| A two-row `MERGE` firing it twice, and a `DELETE` | 153 µs | 49.0 µs | −68% |
| A scalar function `RETURN @x * 2` (`INLINE = OFF`) over 1,000 rows | 1.19 ms | 0.99 ms | −17% |
| A `DECLARE` / `IF` / `SET` / `RETURN` function over 1,000 rows | 4.54 ms | 4.00 ms | −12% |
| A two-`INSERT` multi-statement function called 100 times from a `WHILE` loop | 1.96 ms | 1.77 ms | −9% |

A firing's saving is its statement's parse, so it is what a few-row firing spends and a small share of a 100-row one, whose audit rows dominate.
The function rows come from the call's construction (see [`programmable.md`](programmable.md#body-batches-and-the-per-statement-freeze)): allocation per scalar call fell from 4.1 to 3.1 KB, and a body with no plan to replay keeps its parse ([below](#not-modeled--future)).
The sqllogictest `refs/random` replay took 51 / 52 s before and 51 / 52 s after, and EF Core 10.0.2's stored-procedure update, Northwind bulk update, triggers, identity graph update and Northwind miscellaneous classes in process 30 s either way, with the same outcomes.

### The residue: a view's `OUTPUT`, a secured target, an `INSERT … EXEC` body, a `WITH` prefix

Each shape that no plan reached was first profiled with the ptrace sampler (see [one-off texts](#one-off-texts-a-cpu-profile-of-the-parse)) to see what share of it a plan could take, since a plan saves only the parse.
Then ADO.NET against a 1,000-row `Customers`, 3,000-row `Orders` schema, one case per process, 3 s warm-up then 3 s timed (median of 0.05 s blocks), five processes per build alternating the build at the previous commit (A) and this one (B), the median of the five (measured 2026-10-17, on a host at a load average of 10–16 on 16 cores, so the times spread widely and the allocation per execution is the steadier figure):

| Shape | A | B | KB per execution |
|---|---|---|---|
| `UPDATE` through a one-table view `OUTPUT inserted.Id, inserted.City` by key | 36.5 µs | 8.7 µs | 42.0 → 17.7 |
| `INSERT … SELECT` of one row into a table a security policy names (filter and block predicates) | 22.4 µs | 10.9 µs | 31.9 → 21.6 |
| `INSERT … EXEC` of a one-`SELECT` procedure | 38.2 µs | 19.4 µs | 29.2 → 21.2 |
| `WITH s AS (… WHERE Id = @x) INSERT … SELECT … FROM s` | 24.0 µs | 8.0 µs | 32.8 → 15.9 |
| `WITH s AS (… WHERE Id = @id) MERGE … USING s … UPDATE` | 34.3 µs | 10.9 µs | 37.4 → 21.9 |
| A procedure's `WITH o AS (…) SELECT … FROM o JOIN Customers …` | 540 µs | 498 µs | 417.9 → 398.0 |
| A single-table `UPDATE` by key, plan-cached in both | 6.69 µs | 6.67 µs | 16.0 |

The procedure with a common table expression saves its parse and stays dominated by its execution; so does every other shape the profiles looked at, which is why their plans weren't built: a write through a view with an `INSTEAD OF` trigger (~3% parse in 690 µs, the view read whole), a write whose target is a common table expression (~6% in 240 µs, the base scanned), a procedure joining a table variable or `#temp` (~5% in about 1 ms), and EF Core's triggered `SaveChanges`, whose `SELECT … FROM @inserted0` costs ~8 µs while the statement's thread handoffs cost hundreds on a loaded host — since taken only when a trigger with rows to send may be reached ([`data-reader.md`](data-reader.md#a-triggers-rows)) — each recorded in the [backlog](backlog.md#complex-query-execution--perf-residuals).

### One-off texts: a CPU profile of the parse

A text neither memo serves pays both parses, so its cost is the parse's constant factors.
ADO.NET over a 1,000-customer / 2,000-order / 3,000-line schema, each text made unique by a trailing comment, one case per process, 2 s warm-up then 3 s timed (median of 0.1 s blocks), three processes per build alternating the two builds, the median of the three (measured 2026-10-08):

| Shape | Before | After | Δ | KB per execution |
|---|---|---|---|---|
| Point `SELECT` by key | 29.7 µs | 18.2 µs | −39% | 49.8 → 38.9 |
| Three-table join with `WHERE` and `ORDER BY` | 109 µs | 61.2 µs | −44% | 138 → 98 |
| `INSERT … VALUES` of 10 columns | 29.7 µs | 18.0 µs | −40% | 37.7 → 31.7 |
| `UPDATE` of two columns by key | 19.9 µs | 12.7 µs | −36% | 33.1 → 29.7 |
| EF-style parameterized `SELECT` (brackets, aliases, `LEFT JOIN`, `LIKE`) | 64.0 µs | 47.0 µs | −27% | 125 → 77 |
| SMO-style `sys.tables` query with a correlated `sys.extended_properties` subquery | 187 µs | 90.3 µs | −52% | 206 → 132 |
| SMO's column query (`sys.all_columns` joined to `sys.types`, `sys.indexes`, `sys.index_columns`) | 381 µs | 206 µs | −46% | 288 → 194 |

The sqllogictest replays, whose texts are unique, moved with it: `refs/random` 49.6 / 49.9 s before against 43.1 / 43.3 s after, `refs/index` 66.7 / 66.7 s against 55.4 / 55.3 s (alternating builds, the same outcome classes).
EF Core 10.0.2's Gears of War, Northwind miscellaneous and Northwind where query classes in process took 14, 27–28 and 20 s either way with the same outcomes, since EF's own work and tier-0 code dominate a test process.

**The profile.**
dotnet-trace's EventPipe sampler doesn't give one: it suspends the runtime and records each thread where it stops, which for running managed code is the next GC safe point, so 77% of a one-off `SELECT`'s samples landed in `Thread.PollGC` under `Buffer.BulkMoveWithWriteBarrier` — the poll a reference-array copy makes — and the rest at P/Invoke transitions.
That is the "`Stack` growing" an earlier thread-time sample blamed on the expression walks.
Kernel sampling (`perf`, `dotnet-trace collect-linux`) needs `perf_event_open`; where that is refused, a `ptrace` sampler interrupting the thread at 2 kHz and reading its instruction pointer and frame-pointer chain, resolved against the map `DOTNET_PerfMapEnabled=1` writes, gives a true CPU profile, and `dotnet-trace`'s `gc-verbose` profile still gives the allocation ticks.
Before the changes, the point `SELECT` spent 77% of its samples parsing, 42% of them in the compile walk, and the leaf frames were:

- **`Enum.TryParse` classifying each word**, 15–29% across the shapes: it compares the word to every member name in turn, and the tokenizer asked it of every unquoted word against the ~190 reserved keywords.
  `EnumNameLookup` answers from a frozen dictionary, handing anything it can't answer identically back to `Enum.TryParse`; `EnumNameLookupTests` holds the two together.
- **Column-name matching**, 10%: `FindSourceColumnOfAnyKind` ran for 77 resolutions of the four references in the point `SELECT`, each comparing every column through `BuiltInToken`, which re-checked both names for its ordinal shortcut per compare and sent any name with an underscore to ICU.
  The shortcut now admits `_ @ # $`, which is most of what catalog queries compare (−17% for the SMO-style query alone), and a source settles once whether its column names take it.
- **Object-name hashing**, 7%: one object reference is hashed by every dictionary the resolver tries — the catalog views under an ICU sort key, then a schema's views, synonyms, functions and tables under Latin1-General's weight walk — on both parses; `MemoizedHashComparer` memoizes the hash by text.
- **Allocation**, the native runtime frames, a libc memory fill, thread-local lookup and the write barrier together about a quarter of the samples, while GC suspensions came to about 1% of wall time — so it is the per-object allocation path, not collection, that allocation costs here.
  A sixth of a one-off `SELECT`'s bytes was `ExpressionNode.Walk`'s shape and stack, now reused per thread (−7% on the point `SELECT` and the join); blank runs are skipped without building a `Whitespace` token, and a quoted body or bracketed name without an escape is cut from the text rather than built a character at a time.

Each step's own A/B, same method, point `SELECT` / join / SMO-style query: the keyword lookup −23% / −28% / −24% (−33% on the `INSERT`); the identifier marks in the ordinal shortcut −2% / 0 / −17%; the per-source column-name check −7% / −2% / −4%; the hash memo −9% / −9% / −2%; the reused walk state −7% / −7% / −5%; blank skipping −2% / −4% / −6%; the literal fast paths with the read-column recorder's ordinal path −2% / −1% / −5%; one walk marking both of a reference's column facts, with `IsVariableComputation` answering a column reference without a walk, −1% / −5% / −3%.

**What the profile shows after**: the compile walk is 35% of the point `SELECT` and the two parses 63%; native runtime frames still a quarter; `FindSourceColumnOfAnyKind` 5–6% from its call count rather than its compares; the walk visitors' delegates 6–10% of the bytes, the largest single type; `BuiltInArity.For`'s ~300-arm switch 3% of the SMO-style query.
The [next pass](#one-off-texts-the-profiles-leftovers) took them.

### One-off texts: the profile's leftovers

The same harness and method, the baseline a release build of the commit that ended the first pass, five processes per build alternating (measured 2026-10-08):

| Shape | Before | After | Δ | KB per execution |
|---|---|---|---|---|
| Point `SELECT` by key | 17.8 µs | 15.2 µs | −15% | 38.9 → 29.5 |
| Three-table join with `WHERE` and `ORDER BY` | 62.2 µs | 54.7 µs | −12% | 98.0 → 76.4 |
| `INSERT … VALUES` of 10 columns | 18.6 µs | 18.6 µs | 0 | 31.7 → 31.2 |
| `UPDATE` of two columns by key | 12.9 µs | 12.6 µs | −2% | 29.7 → 27.1 |
| EF-style parameterized `SELECT` | 48.2 µs | 44.0 µs | −9% | 77.2 → 62.2 |
| SMO-style `sys.tables` query | 91.3 µs | 73.4 µs | −20% | 132 → 103 |
| SMO's column query | 208 µs | 137 µs | −35% | 194 → 147 |
| A repeated `EXEC` of a one-`SELECT` procedure | 5.34 µs | 5.21 µs | −2% | 15.5 → 13.4 |

The sqllogictest replays, three runs per build alternating, medians: `refs/random` 45.9 s before against 44.6 s after (−3%, its runs 45.7–46.3 s against 43.3–47.5 s), `refs/index` 58.6 s against 54.9 s (−6%), the same outcome classes — their statements are mostly expressions over a column or two of one table, which the column passes touch least.

- **Column resolution**, a memo rather than fewer callers.
  The point `SELECT`'s 71 resolutions across its two parses and its run were about a dozen passes over the same four references, each a pass a different rule needs, so `SourceBindingMemo` answers a name a second time while a query's `ON`, `WHERE` or projection binds: keyed by the sources' identities in order, which the `[.. sources]` copies keep, and by the name's part strings, which a parsed reference keeps, it leaves 15.
  Two passes needed no resolution at all: the `.nodes()` column check runs only where a scope holds a `.nodes()` source, and the column-read recorder only where a source is a table or view, which no catalog query's is.
  `FindSourceColumnOfAnyKind` went from 6.1% of the point `SELECT`'s samples to 1.5%.
- **A spatial-property probe** was the SMO column query's largest leaf, uncovered once the resolutions shrank: every `alias.column` asked every column of every source in scope whether it is spatial, 12% of the query's samples in type checks and their lambdas, settled once per source now.
- **The walk's delegates.**
  `ExpressionNode.Walk` takes its state by reference (`Walk<TState>(ref TState, NodeVisitor<TState>)`), as does `VisitColumnReferences`, and the hot visitors are static: the walk delegates went from 5–6% of a one-off statement's bytes to none sampled, the column visitors with them, and the other delegates from 5–9% to 3–6%.
  The rest were method-group conversions — `BuildSqlProjection` handed its resolver to each pass as a fresh delegate — and an exception built for every `ON` clause in case it held an aggregate.
  A name token cuts its string once, where every read of a dotted member's name cut another (6% of the join's bytes by then).
- **`BuiltInArity.For`** looks the rule up in a frozen dictionary by the uppercase name the caller holds; the 230-arm span switch it replaces compiled to 47 KB of tier-1 code and was 1.9% of the SMO column query.
- **The second `BatchContext`** costs the point `SELECT` 0.3% of its samples and 1.9 KB — the context, its parser and statement contexts and the copied variable maps — about 5% of its bytes.
  Most of what it holds the walk needs, so it stays; a batch whose compile is remembered no longer builds it before finding that out, which is the `EXEC` row above, and empty table-variable and cursor maps are no longer copied into it.
- **The walk's discarded plan metadata.**
  Two pieces are skipped where it is provable that nothing changes: the semi-join shape of a query with no enclosing scope, which can't correlate, so the shape was always null; and a statement's own output keys, which only a source's plan is ever asked for, where no bind-error report is being gathered — otherwise deriving them resolves only names typing, the `WHERE` and each `ON` already resolved against the same sources, an `ON`'s names pinned to the sources its own scope bound them to ([`joins.md`](joins.md#the-scope-of-an-on-and-an-apply-body)).
  The rest stays: nullability, volatile and identity columns and the wire flags are read off a statement's plan by a set operation combining branches and by `CREATE VIEW`.
  The compile walk went from 37% of the point `SELECT` to 35%, and `BuildSqlProjection` from 25% to 19%.

What stays: the first resolution of each name (`ResolveSourceColumnOfAnyKind`, 1.5% of the point `SELECT`, 5% of the SMO column query, much of it the join planner's at run time), the read recorder's own scan of a table query's columns (1.5%), `BuildSqlProjection`'s closure, which captures most of its locals, and the native allocation path, still about a fifth of the samples.

### One-off texts: what every query's parse pays for checks it doesn't need

The same harness, re-run on 2026-10-25, found one-off statements 40–65% slower than the leftovers pass had left them: the release build of that pass's commit, measured the same day on the same box, ran the point `SELECT` in 15.0 µs, the join in 53.3 µs, the `INSERT` in 18.1 µs, the `UPDATE` in 12.2 µs and the EF-style query in 42.6 µs.
Much of the growth was the capture the plan-cache DMVs added ([below](#the-plan-cache-dmvs)), which reads every statement's Query Store shape whatever the database's store does ([`database-options.md`](database-options.md#capture)); the rest was spread over the fidelity checks a query's parse had gained, several of which paid for structures only their own shapes use.
Medians of three processes per build alternating, the baseline the commit before:

| Shape | Before | After | KB per execution |
|---|---|---|---|
| Point `SELECT` by key | 21.6 µs | 21.7 µs | 35.2 → 34.0 |
| Three-table join with `WHERE` and `ORDER BY` | 83.4 µs | 74.0 µs | 91.1 → 73.5 |
| `INSERT … VALUES` of 10 columns | 25.5 µs | 22.7 µs | 35.9 → 29.4 |
| `UPDATE` of two columns by key | 18.9 µs | 16.8 µs | 32.4 → 29.7 |
| EF-style parameterized `SELECT` | 69.5 µs | 59.7 µs | 72.7 → 59.4 |

- **Placing `ORDER BY` terms** against the select list, for the repeated-term refusal and the ORDER token alike, built a shape key for the term and for every projection, per term, in each of the two and in both parses — 14 KB of the join.
  The terms are placed once for both (`Selection.SettleOrderTerms`), a column term matches a column projection by the column each binds to, and any other term builds each projection's key once.
- **A `MATCH` scope per `WHERE` and `ON` clause**, ten collections each, built whether or not the clause held a `MATCH`; its collections are built as a pattern first fills them.
- **Closures allocated on entry**: settling a query's `SHORTEST_PATH`s allocated one before finding the query had no `MATCH`, and the forced-seek check one per source, for a lambda only an index hint reaches.
- **Query Store's shape** of a one-off write rendered its forced-parameterized form, which only a database parameterizing by force reads, and its simple-parameterized text twice where one rendering served both ([`database-options.md`](database-options.md#capture)).

What stayed of the capture, switched off to measure it, was 2.5 µs of the point `SELECT`, 11 µs of the join, 6.5 µs of the `INSERT` and 4.6 µs of the `UPDATE`, a quarter to nearly half of it the garbage collection of what the plan registry kept alive: up to 10,000 one-off plans, each with its batch text and statement shapes, the oldest evicted as each new one arrived, so each lived long enough to die in generation 2 (the join's stream held 15 MB more live heap, its collections pausing 4.9 µs per statement against 1.0 µs).
An ad hoc plan used only once now leaves after 1,024 newer ones ([below](#the-plan-cache-dmvs)), which took the point `SELECT` to 20.7 µs, the join to 72.6 µs, the `INSERT` to 21.2 µs and the `UPDATE` to 14.9 µs (the same method), the join's collections to 2.1 µs per statement.

### A long script's statements

A batch of many statements — a seed script of single-row `INSERT`s, the shape of EF Core's Northwind seed — paid three costs per statement that grew with the text ahead of it, so its first run was quadratic in its length:

- **Filing each statement's plan** copied the text's whole `StatementPlanSet`; it files in place.
- **Each statement's end** searched the whole batch text for a secret statement's marker words (`SecretStatements.MayCarry`); it searches the statement's own text.
- **Each statement's start**, and each table a query names, counted the line breaks from the start of the text (`Token.LineNumber`); `ParserContext.LineOf` counts on from the line it last placed.

Measured 2026-10-25 (Release, one batch per fresh simulation, the faster of two runs):

| Batch | Before | After |
|---|---|---|
| 16,384 single-row `INSERT`s into a keyed table | 2.9 s | 0.25 s |
| 16,384 single-row `INSERT`s into a heap | 2.1 s | 0.14 s |
| 16,384 `SET`s | 325 ms | 40 ms |
| 8,192 `SELECT`s | 614 ms | 72 ms |

## The plan-cache DMVs

`sys.dm_exec_cached_plans`, `sys.dm_exec_query_stats`, `sys.dm_exec_procedure_stats`, `sys.dm_exec_trigger_stats`, `sys.dm_exec_function_stats`, `sys.dm_exec_query_optimizer_info` and the `sys.dm_exec_plan_attributes` / `sys.dm_exec_query_plan` / `sys.dm_exec_text_query_plan` functions read `Simulation.CachedPlans` (`CachedPlans.cs`, hooks in `Simulation.CachedPlans.cs`), a registry of the plans real would hold.
It is deliberately not the parse caches above: those keep what the simulator can replay (SELECT sequences, statement plans), which is neither what real compiles nor what it keeps, and coupling the two would make a DMV row appear or vanish with an internal optimization.
Probed 2026-10-15 against SQL Server 2025.

**Which batches get a plan.**
A client's batch is an `Adhoc` plan of its text, or a `Prepared` one when it carries parameters — real receives those as `sp_executesql`, so the plan's text is the declaration in parentheses followed by the batch (`(@a int)select …`), the declaration being the one a TDS RPC sent or the one SqlClient would build from the parameters.
`EXEC('…')` is an `Adhoc` plan of its own and `sp_executesql` a `Prepared` one when it declares parameters, `Adhoc` when it declares none.
Real keeps a plan only for a batch holding a statement with a query plan — the statements Query Store captures ([`database-options.md`](database-options.md#capture)) — so `select 1`, `DECLARE` / `SET @v`, `PRINT`, an `EXEC` of a procedure, DDL alone and the like leave none, except that a batch of nothing but `SET` options and transaction statements (`BEGIN TRAN`, `COMMIT`, `SAVE TRAN`) is kept; one declaring a table variable is never kept.
The plan is added at the batch's first statement that has one (`Simulation.CachedPlanOfBatch`), which also counts the batch's use, and a settings-only batch as it ends.
A statement simple parameterization rewrites runs under a `Prepared` plan of the rewritten text, its batch an `Adhoc` shell holding no statement of its own; each compile of a shell — the first execution of each distinct ad hoc text — counts a use of the prepared plan, which counts every execution of the statement.
That text declares its parameters in number order, where Query Store's puts an `UPDATE`'s `WHERE` parameters first — `(@1 varchar(8000),@2 tinyint)` against `(@2 tinyint,@1 varchar(8000))` for `update t set b = 'z' where a = 1` (probed 2026-10-15 against SQL Server 2025).

**Which plans leave.**
Real keeps its plans while memory lasts, and under pressure removes first the ones whose current cost has reached zero, which is where an ad hoc plan starts and where only a reference to it moves it from (Microsoft's query processing architecture guide, "Remove execution plans from the plan cache").
The registry stands in for that pressure with counts (`CachedPlanRegistry`): it holds up to 10,000 plans, the oldest leaving first, and judges each ad hoc plan once 1,024 newer ad hoc plans have arrived, removing it then unless a batch used it again — a cap on every one-off batch's plan alone kept each long enough to be collected in generation 2 ([what that cost](#one-off-texts-what-every-querys-parse-pays-for-checks-it-doesnt-need)).

**Modules.**
A procedure's call, a DML trigger's firing and a call of a scalar or multi-statement function the optimizer doesn't inline each run under a `Proc` or `Trigger` plan of the module, keyed by its object id (`BeginCachedModuleCall` / `EndCachedModuleCall`), whose call statistics feed the three module DMVs — procedures, DML triggers and scalar functions, a multi-statement function getting a plan but no row, as on real.
A function's plan counts one use per calling statement however many rows call it (`StatementContext.DispatchSerial` tells the statements apart), while `sys.dm_exec_function_stats` counts every call.
A procedure compiled every call (`WITH RECOMPILE` on it or on the `EXEC`) keeps no plan; a natively compiled module isn't measured.
`sp_recompile` of a procedure or trigger removes its plan at once, and an altered or dropped module's plan, like a dropped database's, is gone the next time the DMVs are read (`Simulation.LiveCachedPlans`).
A body compiled afresh because an object it reads changed (`ModulePlan`, see [Module bodies](#module-bodies)) keeps its plan and its uses, its statements starting their counts over under the next `plan_generation_num`.

**Statements.**
`sys.dm_exec_query_stats` has a row per statement a plan ran, recorded from the same capture that times a statement for Query Store (`EndQueryStoreCapture`), which now times every statement of a batch with a plan whether or not its database's store records: a database with its store off still pays the clock and the reads count.
Offsets are bytes into the plan's text, the end offset the last character's, as real reports them — so a prepared batch's statements sit past its declaration and a module's where its `CREATE` text has them.
`statement_sql_handle` is the type byte 9 and the MD5 of the text Query Store stores for the statement, which matches real's bytes; `query_hash` / `query_plan_hash` and `statement_context_id` are Query Store's (the latter NULL while the database's store is off).

**Handles.**
A batch's `sql_handle` is the one `sys.dm_exec_requests` reports for its text (real's MD5 bytes); a module's is the type byte 3, the database and object ids and the procedure number, eight bytes between standing in for real's unrecovered ones.
A plan handle is the type byte (6 for a batch, 5 for a module), the database id, the object id and four bytes derived from the cache key, so a plan compiled again under the same key gets the handle it had, as real's did.
`sys.dm_exec_sql_text` resolves a plan handle to the plan's text and database, a batch's SQL handle to its text with no database, and a module's SQL handle to its definition, number 1 for a procedure.
A statement resolves handles through one index of what each named as its run first looked (`Simulation.HandleIndexFor`) — the live plans, the running batches, the cached ones — so a monitoring query applying `sys.dm_exec_sql_text` or a plan function to every cached plan probes a dictionary per row where it walked every plan and session, quadratic in the plans held (3,000 plans: 1.7 s to 29 ms, Release, measured 2026-10-25).

**Plan functions.**
`sys.dm_exec_plan_attributes` lists real's 29 attributes in real's order and base types: the cache key the plan compiled under (`dbid_execute` 0 for a batch), then one execution context reused at every later use, then the SQL handle.
`sys.dm_exec_query_plan` gives a ShowPlan XML document with a statement element per statement the plan ran — real's attributes, `RetrievedFromCache="true"` and an empty `QueryPlan`, as Query Store's plans have (the simulator has no optimizer whose operators it could describe); `sys.dm_exec_text_query_plan` gives it as text, the whole batch for offsets 0 and -1 (each one's `DEFAULT`), one statement for its own start offset with its end offset or -1, and a NULL plan for offsets placing no statement.
A handle shorter than a plan handle is Msg 569 (state 5, or 10 from `dm_exec_plan_attributes`), a string Msg 257, and a NULL or unknown handle answers no rows.
Every one of these needs `VIEW SERVER PERFORMANCE STATE` (Msg 300 then 297), as the other server-scope DMVs do ([`catalog-views.md`](catalog-views.md)).

**Cost.**
A tight loop of a plan-cached point `SELECT` measured 2.65 µs against 2.55 µs without the registry, and 2.55 µs against 2.30 µs in a database with its store off, which paid nothing for a statement's capture until the registry needed one (measured 2026-10-15, best of five rounds, Release build).
A replayed SELECT batch remembers its plan on its parse-cache entry (`BatchContext.CachedPlanMemo`), so a repeat skips the lookup — and with it the declaration a parameterized command's key needs.

### Divergences

- **Timing and I/O columns are the simulator's own measures**: worker and elapsed time in microseconds of its own clock, logical reads as `STATISTICS IO` counts them; physical reads, writes, CLR time, grants, threads, spills, columnstore and page-server figures read 0 and every statement's DOP is 1.
- **`bucketid`, `size_in_bytes`, `memory_object_address`** are stand-ins derived from the plan, constant for it but not real's values; `refcounts` is 2 and `pool_id` 2 (the default pool) for every plan.
- **A plan leaves by count, not by memory**: past 1,024 newer ad hoc plans an ad hoc plan used once is gone, and past 10,000 plans the oldest, where real without memory pressure still lists both ([which plans leave](#the-plan-cache-dmvs)).
- **What makes a statement recompile is coarser for batches**: a batch's statements keep counting across schema changes where real's recompile and start over under a new `plan_generation_num`; a module's start over when its body's plan doesn't stand, all its statements together, where real's recompile one by one, each taking the next generation (probed 2026-10-15: two statements reached generations 2 and 3).
- **A deferred compile doesn't decline a batch**: real kept no plan for `create table x …; select * from x` or `…; insert x select …` but kept `…; insert x values (…)` and `select … into x …; select * from x` (probed 2026-10-15); the simulator keeps all four.
- **A plan whose batch never reaches a statement with a plan isn't cached**: real compiles the whole batch first, so `if 1 = 0 select * from t` has a plan whose statement never ran.
  For the same reason a batch reading the plan-cache DMVs finds its own plan listed on real, its statements' rows counted so far, and doesn't here (probed 2026-10-15).
- **Views and inlined functions get no `Parse Tree` entry** (`objtype` `View`, or `Proc` for an inlined scalar function), nor does an extended or CLR procedure get a plan.
- **`dm_exec_query_optimizer_info`** counts the statements the plans hold — `optimizations`, `trivial plan` and a full search's first stage by the statement's shape, the write kinds — with 0 for the elapsed time and final cost; the other counters read 0 occurrences.

## Not modeled / future

- **DML plans for the declined shapes** — a write through a view with a trigger down its chain, the `INSERT … EXEC` statement itself (its body's statements replay), a write whose target is a common table expression, and `WITH CHANGE_TRACKING_CONTEXT`; [what each costs](#the-residue-a-views-output-a-secured-target-an-insert--exec-body-a-with-prefix) is mostly its execution rather than its parse.
- **Plans for a statement reading a table variable or a `#temp` table across batches**: the plan binds the instance its batch or session holds, so a batch declaring its table variable again parses — EF Core's `SELECT … FROM @inserted0` beside a triggered table's `MERGE` each time, ~8 µs of a `SaveChanges` — where reading the table by name, as an `OUTPUT … INTO` target is, would share the plan.
- **Plans for a multi-statement function's writes to its return table**, which is a new table each call, as the pseudo-tables once were for each firing.
- **`SET` / `DECLARE` as recordable effects**, which is what a batch mixing them with a SELECT would need to cache as a SELECT sequence; the DML statement plans don't need it, since they sit beside statements that still parse.
- Parameter-sniffing-style value-dependent plan selection (the simulator has no cost-based optimizer, so this doesn't apply).
