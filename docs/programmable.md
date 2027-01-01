# Programmable objects — UDFs, TVFs, views

## Where a module statement may sit in its batch

Two rules, and which one a module kind gets follows from how its body ends.

**Msg 111 — must be *first*.**
`CREATE` / `ALTER` of a `VIEW`, `FUNCTION`, `TRIGGER`, `PROCEDURE` or `SCHEMA` has to open its batch, and since there is no `GO`, a batch is one `CommandText`.
So `IF OBJECT_ID(…) IS NOT NULL DROP FUNCTION …; CREATE FUNCTION …` raises where two commands succeed (`ExecuteBatches` in the tests is the split), and a lone leading `;` doesn't count as a statement (probe-confirmed).
Real's state byte identifies the kind: 4 / 5 for CREATE / ALTER FUNCTION, 6 / 7 for CREATE / ALTER TRIGGER, 9 / 10 for CREATE / ALTER VIEW, 12 for CREATE RULE, 13 for CREATE DEFAULT, 14 for CREATE SCHEMA, and 1 for the merged `'CREATE/ALTER PROCEDURE'` label.
`CREATE OR ALTER` reports under the plain `CREATE` label and state — real names the statement by the verb it started with.

**Msg 156 / 102 — a VIEW or FUNCTION must be its batch's *only* statement.**
Their bodies run to the end of the batch, so a token left over after the body is an ordinary syntax error at that token: **Msg 156** class 15 state 1 naming the keyword when it is one (`Incorrect syntax near the keyword 'SELECT'.`), **Msg 102** otherwise, carrying the module's **unqualified** name as `Procedure` and the offending token's own line.
It fires while the batch parses, so the module is *not* created (probe-confirmed by reading back `OBJECT_ID`).
The keyword is echoed as the source spelled it — `select`, `SeLeCt` — not canonicalized.
All four function shapes take the rule: scalar, multi-statement TVF, and the inline TVF in both its parenthesized and bare-`RETURN` forms.
Trailing `;` separators (any number) and trailing comments are not statements and are accepted.

**Procedures and triggers take no such check.**
Their bodies are multi-statement and read to end-of-batch, so a trailing statement is *swallowed into the body* — probe-confirmed on real by executing the module and by reading `OBJECT_DEFINITION`, which shows the trailing statement inside the stored definition.

`RejectStatementAfterModuleBody` in `Simulation.ModuleDefinition.cs` is the shared check, called from the view parser and from all three function tails once each has captured its body.
All of the above probed against SQL Server 2025 on 2026-08-04.

**Every error a `CREATE VIEW` or `CREATE FUNCTION` raises names the module as its `Procedure`**, as the statement wrote it (leaf name, brackets dropped, case kept) — the syntax family, the binder, the body-shape ones and even the Msg 2714 name collision (probed 2026-09-25): both set `BatchContext.ErrorProcedureName` once the name parses.
A body that doesn't open with a query (after an optional `WITH` prefix) is the syntax error at its first token, and a procedure or trigger body can't open with a bare procedure name — the module's `CREATE`, not the body, is its batch's first statement, so the implicit `EXECUTE` form is Msg 102 there.

## CREATE-time body binding

A module's body is **bound when the module is created**, and a binder error aborts the `CREATE` — the module isn't created, and an `ALTER` / `CREATE OR ALTER` leaves the previous body standing.
Every binder error the body carries is reported, not just the first — see [The whole report](#the-whole-report).
Only *missing-object* resolution defers, which is real's deferred name resolution.
Probe-confirmed end to end against SQL Server 2025 (2026-08-01) for procedures, scalar UDFs, multi-statement TVFs and DML / DDL triggers; views and inline TVFs never deferred anything (real binds them fully, Msg 208 included) and already did so here through their output-column inference.

`Simulation.BindModuleBodyAtCreate` (in `Simulation.BindModuleBody.cs`) is the one implementation.
Its walk, `BindWithoutRunning`, is also how every batch compiles before it runs ([`control-flow.md`](control-flow.md#batch-compilation)).
It re-tokenizes the captured body on a throwaway child `BatchContext` built by the same per-kind constructor the invocation uses — so the body sees the frame it will run under — and runs it through the normal dispatch loop with **skip mode** on (`BatchContext.SkipModeFlag`) plus `BatchContext.CreateTimeBinding`.
Skip mode is the existing "parse and resolve, don't execute" machinery the un-taken-`IF` path uses ([`control-flow.md`](control-flow.md)); `CreateTimeBinding` adds the behaviors specific to binding — permission enforcement off (a bind reads nothing, and real binds under the module's own ownership chain), stop-at-first-deferral (below), and the **`SET`-option gates off** (real accepts `CREATE PROCEDURE … AS INSERT <gated table>` under `QUOTED_IDENTIFIER OFF` and raises Msg 1934 only when the body runs, though a never-taken `IF` branch at top level *does* raise — see [`grammar.md`](grammar.md#set-option-gates--msg-1934--msg-1935)).

The bind runs under the **creating** session's `QUOTED_IDENTIFIER`, which is also the setting the module captures, so the text is read the same way here as it will be at every later invocation.
Per-call re-tokenization then swaps the session flag to that capture for the body's duration ([`grammar.md`](grammar.md#per-object-creation-time-capture)) — the reason a module body is immune to whatever the caller set.

Each kind seeds the bind batch the way its invocation would:

| Kind | Seeded | Frame |
| --- | --- | --- |
| Procedure | parameters as typed NULL slots; a TVP parameter as an empty **READONLY** clone of its type; a cursor parameter as an unallocated cursor variable | `ProcFrame` |
| Scalar UDF | parameters as typed NULL slots, a TVP parameter as a procedure's | `UdfFrame` (what makes value-form `RETURN` legal) |
| Multi-statement TVF | parameters as a scalar UDF's, plus the `@r` return table | **none** — the absence is what raises Msg 178 on a value-form `RETURN`, which real also reports at CREATE |
| DML trigger | empty `INSERTED` / `DELETED` shaped like the parent | `TriggerFrame` over a stand-in `Trigger` (object id 0, never registered) carrying the parent, which `UPDATE(col)` resolves against |
| DDL trigger | — | `TriggerFrame` over a stand-in `DdlTrigger`, empty `EVENTDATA()` |

**Ordering**: the bind runs before the schema dict is touched and before the name-collision gates, matching real — probe-confirmed that a body error beats Msg 2714 for a plain `CREATE` over a taken name and Msg 208 for a bare `ALTER` of a name nothing holds.
`CREATE TRIGGER` is the one exception in the other direction: real reports **Msg 8197** for a missing parent *ahead* of the body error, so parent resolution stays first.

**Error shape**: severity / state as usual, the body's **CREATE-relative line** (Msg 111 forces the CREATE to open its batch, so that is also real's batch-relative line), and the module's **unqualified** name as `Procedure` / `ERROR_PROCEDURE()` — `pshape`, not `dbo.pshape`.
That is the opposite of the schema-qualified attribution an *invocation*-time procedure-body error carries; see [`errors.md`](errors.md).
The error is ordinary and catchable — a `CREATE` issued through dynamic SQL inside `TRY` / `CATCH` lands in the CATCH.

### What defers

The statement's whole binding defers as soon as any object in it is missing — real's rule, and the simulator reaches it two ways.
A FROM-clause table or schema-qualified function that doesn't resolve becomes a placeholder source, which also makes unresolved column references across that statement's sources bind leniently; a missing DML / DROP target raises Msg 208, which the dispatch loop swallows.
Probe-confirmed deferrals, all creating successfully on real and here: a missing table, a missing column on a missing table, a column qualified to a missing source, a missing table-valued function, a missing INSERT / MERGE / DROP target, a `#temp` or `##temp` that doesn't exist yet (including a bad column on a `#temp` the body creates itself), a table the body itself creates or `SELECT … INTO`s, a missing database, `EXEC` of a missing procedure, argument errors on an `EXEC` of an existing one, a not-yet-created scalar UDF (which is what makes a **recursive** UDF creatable), and anything inside a dynamic-SQL string.

Statement granularity is real's: a body whose first statement names a missing table and whose second names a bad column on an existing one still reports Msg 207, in either order.

A missing DML target's statement is read to its end over placeholder columns before its Msg 208 is swallowed, so the bind goes on past it and reports the binder errors on both sides together (probed 2026-10-01 against SQL Server 2025).

**Stop-at-a-mid-statement-deferral is the divergence.**
When the deferral is raised partway through a statement — an `ALTER TABLE` of a missing table, a binder error in a statement over a placeholder source — the only recovery is a scan to the next statement-boundary token, which can still land inside the failed statement.
Binding on from there would report errors against fragments, so `CreateTimeBinding` sets `BatchContext.BatchAborted` and the rest of the body binds when a call first compiles it ([`control-flow.md`](control-flow.md#batch-compilation)).
Real keeps binding, because it knows where the statement ended.

### What binds

Everything else the parser and the static type path check.
Probe-confirmed as CREATE-time on real and matched here: **Msg 207** (invalid column on an existing table, including on `INSERTED` / `DELETED`, on a body-declared table variable, inside `UPDATE(col)`, and in a `WHERE` / `HAVING` / `MERGE`-`ON` / `SET`-value position), **209**, **8120**, **306**, **108**, **156** / **102**, **137**, **134**, **135**, **402**, **8144**, **178**, **10700** (a body writing its own READONLY TVP — see [`table-valued-parameters.md`](table-valued-parameters.md)), **8116** (a legacy-LOB string-scalar argument — see [`scalars.md`](scalars.md#legacy-lob-arguments)), and **468** / **457** (a cross-collation comparison or unification — see [`collations.md`](collations.md#compile-time-binding)).
A never-taken `IF` or `WHILE` branch binds too, on both sides.

An aggregate whose only column reference resolves in **no** scope is part of that set: `HAVING MAX(nosuchcol) = 1` is Msg 207 here as it is on real, at CREATE and in a plain statement alike.
The outer scope chain is what separates it from the genuinely-outer `(SELECT MAX(t.a) FROM u)`, which real binds to the enclosing query and creates without complaint (see [`query.md`](query.md#outer-scope-correlation-in-the-select-list)); a FROM-clause placeholder suspends the question entirely, since the name could belong to the missing object.

### Body-shape rules — Msg 455 / 444 / 443 / 1075

A **scalar UDF** and a **multi-statement TVF** carry three rules beyond name binding, all reported at `CREATE` / `ALTER`.
Procedures, triggers and inline TVFs are exempt (probe-confirmed: a procedure body may `SELECT`, `PRINT`, `INSERT` and `SET NOCOUNT ON` freely — and that `SET NOCOUNT` reverts when the body exits, alongside `TEXTSIZE` and `QUOTED_IDENTIFIER`; see [`data-reader.md`](data-reader.md#recordsaffected) for the scope table and what it decides).
The walk that binds the body gathers them into `FunctionBodyShape` (`Parser/FunctionBodyShape.cs`), reached through `BatchContext.FunctionBodyShape`, which is non-null only for those two kinds.

- **Msg 455** class 16 state 2, *"The last statement included within a function must be a return statement."*
  Real means the last **top-level** statement literally: a trailing `IF` whose every arm returns doesn't satisfy it (`IF @x = 1 RETURN 1 ELSE RETURN 2` as the final statement is still Msg 455), nor does a `WHILE` whose body ends in `RETURN` — but a bare `BEGIN … END` is transparent, so a trailing block ending in `RETURN` is accepted.
  The line it reports is the innermost trailing statement's, even when the rule fails because that statement sits inside the `IF` / `WHILE`.
- **Msg 444** class 16, *"Select statements included within a function cannot return data to a client."*
  State **2** when the query reads a rowset — a FROM clause at any depth, or a set operator — and **3** for a wholly-computed projection (`SELECT 1`, `SELECT @x`).
  An assignment-only `SELECT @v = …` is legal; `SELECT … INTO` is Msg 443 instead.
- **Msg 443** class 16, *"Invalid use of a side-effecting operator '&lt;name&gt;' within a function."*
  The name is real's own spelling, and the state groups the operator family: **15** for writing / state-changing statements — `INSERT` / `UPDATE` / `DELETE` / `MERGE`, `TRUNCATE TABLE`, `SELECT INTO`, `BEGIN TRANSACTION` / `COMMIT TRANSACTION` / `ROLLBACK TRANSACTION` / `SAVEPOINT`, and every `SET` form (`SET OPTION ON` / `SET OPTION OFF` for the boolean toggles, `SET TRANSACTION ISOLATION LEVEL`, `SET ROW COUNT`, `SET TEXTSIZE`, `SET STATISTICS ON` / `OFF`, `SET IDENTITY_INSERT ON` / `OFF`, and `SET COMMAND` for the remaining value-taking ones), `CREATE TABLE` and `DBCC`; **14** for `DROP OBJECT` (any `DROP`), `KILL`, `INSERT EXEC`, `PRINT`, `RAISERROR`, `THROW`, `WAITFOR`, `EXECUTE STRING` (the `EXEC (…)` form) and the `BEGIN TRY` / `END TRY` / `BEGIN CATCH` / `END CATCH` delimiters; **1** for a side-effecting built-in, named the way the catalog spells it — `newid`, `newsequentialid`, `rand`, `Crypt_Gen_Random`.
  A DML write whose target is a **table variable** is legal, in a scalar UDF's own `DECLARE @t TABLE` and a TVF's return table alike, so only a write reaching a persistent table is recorded — or one whose `OUTPUT` clause has no `INTO`, which would send its rows to the client: that is Msg 443 state 15 under the statement's own verb even over a table variable, once per statement whatever else refuses it (probed 2026-09-30 against SQL Server 2025; `OUTPUT … INTO @r` is legal, and a procedure takes the bare clause).
  `EXEC <proc>` and `EXEC sp_executesql` stay creatable, as do the current-time readers; the call is **Msg 557** state 2 as it runs, for anything but a function, an `xp_` procedure or `sp_set_session_context` (probed 2026-10-04 against SQL Server 2025).
- A temporary table — `CREATE TABLE #t` or a write to one — is **Msg 2772** in place of Msg 443, a `FETCH` without `INTO` Msg 444 state 2, and `USE` **Msg 154** (probed 2026-10-04 against SQL Server 2025).
  Each delimiter of a `TRY` / `CATCH` reports at its own line.

A fourth rule sits in real's **parse** phase rather than beside these, and behaves accordingly:

- **Msg 1075** class 15 state 1, *"RETURN statements in scalar valued functions must include an argument."*
  Every `RETURN` in a **scalar UDF** carries the value it returns, wherever the statement sits — a mid-body `IF @x = 1 RETURN` and a trailing bare `RETURN` report it alike, and so does one inside a `WHILE`.
  The bare form is the *required* one in a multi-statement TVF (mid-body as well as trailing) and legal in a procedure, so the check hangs off `BatchContext.UdfFrame`, the frame only a scalar UDF's body carries.
  Being parse-phase, it preempts the whole report: a body carrying a bad column, a `PRINT` and a bare `RETURN` reports only the 1075 (probe-confirmed for each pairing).

**Ordering**: real reports *every* binder error in the body before *any* shape error — probed with a `PRINT` on line 3 and a bad column on line 4, which reports Msg 207 first, and with a body carrying both plus a missing trailing `RETURN`, which reports 207, 443, 455 in that order.
That is why violations are gathered through the walk and appended behind the binder's own errors once the body has bound.
Among shape violations, source order decides, and Msg 455 comes last because its statement is the body's last.

### The whole report

Real reports every binder error a body contains, so the bind gathers them instead of stopping at the first: a severity-16 error is recorded on `BatchContext.CreateTimeBindErrors` and the walk resumes at the next statement boundary, and the whole run leaves the `CREATE` as **one exception carrying an entry each**, in source order.
Each statement contributes its own whole report — every unbindable reference, in the binder's order — see [`errors.md`](errors.md#a-statements-whole-binder-report); an inline function's body, read outside the dispatch loop, reports the same way through `Simulation.ReportingEveryBindError`.
That is what a client sees from real — probe-confirmed through SqlClient, whose `SqlException.Errors` holds both Msg 207s of a two-bad-column body with their own lines and the module name on each — and the wire path writes one ERROR token per entry, so both front doors match.
A body's own `TRY` / `CATCH` shields none of them (probe-confirmed): binding precedes any of it running, so the gather is checked ahead of the TRY-frame path in the dispatch loop.
Procedures, triggers, scalar UDFs and multi-statement TVFs all report their run this way, and an `ALTER` reports it while leaving the previous body standing.

**An illegal explicit conversion ends the report where it is.** Real gathers name-resolution errors across the whole body but stops at a **Msg 529**, so a body whose first statement carries one reports it alone even when a later statement names a missing column, while a name error found first reports with the conversion behind it (probed 2026-08-05).
An XQuery argument's compile error ends it the same way (probed 2026-10-20).
The conversion itself is settled from the two types — see [`casting.md`](casting.md#conversion-legality-is-settled-while-compiling) — so it reaches the bind through the same projection typing every other binder error does.
A `CREATE TABLE`'s missing XML schema collection (Msg 6314) or constraint it can't create (Msg 1911 then Msg 1750) ends the report the same way, in a batch's compile as in a body's; a later `DECLARE`'s missing type still replaces the whole report, as it does any (probed 2026-10-20 against SQL Server 2025).

**A body's `CREATE TABLE` binds when the module runs, not at `CREATE`.**
Its bad computed column, constraint column, type, xml collection, precision or duplicate column waits, and the `CREATE` succeeds, but for an invalid collation (Msg 448), a temporary table the body creates twice (Msg 2714) and its parse-phase errors (Msg 128), which refuse it.
The first run's compile then reports the error before any of the body runs, as a statement-ending error the caller's `TRY` catches (probed 2026-10-20 against SQL Server 2025); the bind marks the statement (`StatementContext.CreatesTable`) and drops the error rather than gathering it.

**Severity 15 is real's parse phase and preempts the whole report**: a body with a bad column on one line and an undeclared variable on the next reports only Msg 137, and Msg 195 / 156 / 1075 behave the same.
The simulator reproduces that by letting a severity-15 error propagate on sight rather than gathering it — with one guard.
The walk resumes from a recovery scan, and a scan that stopped on a keyword rather than a separator can be pointing inside the statement that failed; a severity-15 error raised from such a position is more likely a diagnostic against a fragment than against the body, so it is dropped and the gathered errors are reported instead (`BatchContext.BindResumedCleanly`).

### Divergences

- **Errors report in source order, where real's binder makes two passes.**
  Probed with a bad column, a GROUP BY containment error and another bad column on three consecutive lines: real reports the two Msg 207s and *then* the Msg 8120, while the simulator reports all three in the order they are written.
- **A bind abandoned at a deferral reports only what it gathered, and leaves Msg 455 unrun.**
  The stop-at-first-deferral divergence above means the walk never saw the body's real last statement, so the rule is skipped rather than guessed at; real, which knows where the deferred statement ended, keeps checking.
- **A `NotSupportedException` never blocks a CREATE.** An unmodeled feature in the body is a simulator gap rather than real's binder speaking; refusing the module would be strictly worse than the status quo, so the bind swallows it and the gap resurfaces at invocation.

### Skip mode had to stop executing

The bind exposed places where skip mode parsed *and ran*, which for a body whose parameters stand in as typed NULLs produced errors real never reports.
Each is now gated, and each is a fidelity gain for un-taken branches too (real runs neither):

- `INSERT`'s per-row work — DEFAULT evaluation, identity / rowversion allocation, computed columns, and the NOT NULL / CHECK / key enforcement — is skipped, as is evaluating a `VALUES` tuple (a `NEXT VALUE FOR` cell was burning a sequence value) and executing an `INSERT … SELECT`'s source query.
- `UPDATE` / `DELETE` drop their row source and `MERGE` returns before its match walk, so a body's `WHERE` / `SET` / `ON` can't raise a runtime error over the table's current contents.
- `UserFunctionCall.Run` / `ClrFunctionCall.Run` return a typed NULL.
  This one is load-bearing rather than an optimization: the FROM-less-`SELECT` fast path bakes its projection values during the **parse**, so without it every `SELECT dbo.f()` in a body would dispatch the function's own body while the module was being created.

## Body batches and the per-statement freeze

Every module body runs on a child `BatchContext`, and the per-statement current-time freeze (`BatchContext.CurrentStatement.UtcNow`, read by `GETDATE` / `GETUTCDATE` / `CURRENT_TIMESTAMP` / `SYSDATETIME` / `SYSUTCDATETIME` / `SYSDATETIMEOFFSET` / `CURRENT_DATE`) lives on that frame — so *which* batch a body runs on decides which instant it reads.
Two regimes, matching real:

- **Bodies that dispatch statements of their own** — procedure, trigger, scalar-UDF, multi-statement-TVF bodies — go through the dispatch loop, which stamps a fresh `UtcNow` per body statement.
  Probe-confirmed: a scalar-UDF body that spins for 1.2 seconds between two `SYSDATETIME()` calls reads two values 1.2 seconds apart.
- **Bodies real inlines into the referencing statement's plan** — view and inline-TVF bodies — never reach the dispatch loop (they parse and execute a single `Selection` directly), so they adopt the referencing statement's freeze via `BatchContext.AdoptStatementFreezeFrom`.
  Probe-confirmed: a view projecting `SYSDATETIME()`, read once per row across a 300,000-row scan, yields one constant value equal to the referencing statement's own `SYSDATETIME()`; an inline TVF applied per row does the same.
  The same call sites cover the indexed-view helpers (body materialization for enforcement, dependency collection, shape analysis) and the CREATE-time inline-TVF output-column inference, all of which parse a body on a child batch.

Adopting rather than re-stamping also keeps the value live: because the body re-parses per call, a baked projection value can't go stale, and a later statement reading the same view sees a later instant.

**Why the seam is load-bearing**: an inlined body whose batch inherits nothing reads `default(DateTime)`, which makes `SYSDATETIME()` in a view return `0001-01-01` and `GETDATE()` — whose `datetime` range starts at 1753 — raise **Msg 242** (`"The conversion of a varchar data type to a datetime data type resulted in an out-of-range value."`) at first read for a view, at CREATE for an inline TVF.
`StatementContext.UtcNow` is seeded at construction as the floor against that, so an un-inherited body batch still serves a live instant rather than year 1; the adoption on top of it is what makes the instant the *right* one.
Regression coverage: `CurrentTimeFunctionTests`.

**A body's statements replay from plans.**
A procedure's, DML trigger's, scalar or multi-statement function's and dynamic batch's `SELECT` and DML statements run from the statement plans their first call recorded, keyed by the module ([`plan-cache.md`](plan-cache.md#module-bodies)); the body still dispatches statement by statement, so the freeze, the error attribution, `@@PROCID`, streaming and skip mode are the parsed body's.
A statement over a TVP parses on every call, one over a `#temp` table the call creates or a table variable it declares parses at each call and replays within it, one over a caller's `#temp` table replays across the calls that see it, and every statement of a call that compiles afresh (`WITH RECOMPILE`) parses; a trigger's statements over `inserted` / `deleted` replay too, the pair being kept across firings ([`triggers.md`](triggers.md#statement-plans-over-the-pseudo-tables)).

**What a call costs besides its statements.**
A scalar function's call builds a child batch — the `BatchContext`, its `ParserContext` and `StatementContext`, the parameters' `VariableSlot`s — and dispatches the body through the loop, which allocates its iterators per statement; that is most of a `RETURN @x * 2` call, whose parse is a small share.
A call borrows the session's body command (`SimulatedDbConnection.RentBodyCommand`) rather than building one, since a command registers for finalization; the batch's cursor, table-variable, declaration-site and sequence maps, its `NOWAIT` and SERIALIZABLE-fence sets are made only when used; a table variable's, pseudo-table's or return table's concurrent maps take one lock where a shared table's take one per processor; and the dispatch loop skips the arithmetic-notice, statistics and DDL-trigger steps a statement owes nothing to rather than entering them.
Measured 2026-10-08 (see [`plan-cache.md`](plan-cache.md#trigger-bodies-over-their-pseudo-tables-and-function-calls)) that took a `RETURN @x * 2` call over 1,000 rows from 1.19 to 0.99 ms and a `DECLARE` / `IF` / `SET` / `RETURN` body from 4.54 to 4.00 ms.
A scalar function's `SET`, `DECLARE` and `RETURN` values and its `IF` and `WHILE` conditions are kept as the first call's parse built them, on the function, and a later call under the same schema version, database and parse-time settings takes the tree and jumps past its tokens (`Simulation.ParseBodyExpression`) — only for a tree of literals, built-in-typed variables, arithmetic, comparisons and the logical connectives, whose parse does nothing else (`BooleanExpression.ParsesWithoutEffects`); the statements around them still dispatch as written.
Measured 2026-10-17 (Release, alternating builds, 3,000 calls a query, load average about 16) that took the `DECLARE` / `IF` / `SET` / `RETURN` body from 10.6–10.7 to 9.0–9.1 ms and 7.2 to 6.3 KB a call, and a `RETURN @x * 2` call from 4.0–4.1 to 3.8–4.0 ms.
What is left is the child batch's own objects (about 1.1, 0.55 and 0.35 KB — the `BatchContext`, `ParserContext` and `StatementContext`), the dispatch loop's per-statement iterators and lifecycle, and the parse of a `DECLARE`'s type — see the [backlog](backlog.md#complex-query-execution--perf-residuals).

## The body-introducing `AS` is optional

SQL Server's `CREATE FUNCTION` grammar takes the `AS` before a function body as **optional**, for all three function kinds — `RETURNS nvarchar(4000) BEGIN … END` creates the same scalar UDF as `RETURNS nvarchar(4000) AS BEGIN … END`, and the inline (`RETURNS TABLE RETURN (…)`) and multi-statement (`RETURNS @r TABLE (…) BEGIN … END`) forms take the same licence.
`CREATE PROCEDURE` does **not** share it: omitting the keyword there is Msg 102 at the following token.
Probe-confirmed against SQL Server 2025.
Hand-written functions do omit it, so a parser that required the keyword drops them on import.
`ConsumeOptionalBodyAs` in `Simulation.CreateFunction.cs` is the single seam — the CLR form still needs the keyword, since `EXTERNAL` only follows it.

## The `WITH` option clause

Every module kind reads its option clause through one parser, `ParseModuleOptions`, over two grammars (probed 2026-09-26 against SQL Server 2025): a function's, which alone reads `RETURNS NULL ON NULL INPUT`, `CALLED ON NULL INPUT` and `INLINE = ON | OFF` as options, and every other module's, which alone recognizes `RECOMPILE` and `VIEW_METADATA`.
Outside a function, the multi-word forms are therefore a syntax error on their second word.
The clause is judged only once it has parsed and its host's next token is in place, so a syntax error after it wins; then, in written order, a repeat is Msg 1039, an unrecognized word Msg 195, and an option the host's grammar parses but the host refuses Msg 487 (`InvalidOptionState` is the grid).
`ENCRYPTION` hides the definition: the module keeps no `DefinitionText`, so `sys.sql_modules`, `OBJECT_DEFINITION`, `INFORMATION_SCHEMA`'s definition columns and `sys.syscomments` read NULL, `OBJECTPROPERTY(…, 'IsEncrypted')` reads 1, and `sp_helptext` prints Msg 15471 — while the body, held apart as `BodyText`, runs and feeds the dependency surfaces unchanged (probed 2026-09-26 against SQL Server 2025).
An `ALTER` without the option brings the text back.
Last, `SCHEMABINDING` and `NATIVE_COMPILATION` must come together on a procedure or trigger, and `NATIVE_COMPILATION` needs `SCHEMABINDING` on a function, or it is Msg 10796 — which real reports at line 16 of the module whatever its length.

## Parameter lists and return types

What real refuses in a module's declaration, and where it reports it (probed 2026-09-30 against SQL Server 2025):
- **A parameter is `@name [AS] type [NULL | NOT NULL] [= default]`** in every list, a table-valued one included; `NOT NULL` is Msg 11555 outside a natively compiled module, reported for the first alone (`ParameterGrammarTests`; probed 2026-12-27).
- **Msg 346** (class 15) for `READONLY` on a parameter that isn't table-valued — any function kind, a procedure, an `sp_executesql` declaration — at the parameter's own line.
  The keyword comes after a default and closes the declaration: `@p int READONLY OUTPUT` is Msg 102 at the `OUTPUT`.
- **Msg 2715** state 3 for a parameter's, variable's or function return's type that doesn't resolve, each followed by an informational **Msg 2724** state 2 naming it (a column's Msg 2715 is state 6 and alone).
  `SqlClient` collects a batch's errors first and its warnings after them, so an in-process client reads every 2724 behind the errors (`SimulatedSqlException.ForClient`), while the TDS stream sends each one where real does.
- **Msg 2724** state 3 for a function parameter declared `timestamp` / `rowversion`, naming the first; a procedure takes the type.
- **Msg 2733** for a scalar function returning `timestamp`, at the line the statement ends on.
- **Msg 443** state 16, the `TIMESTAMP` operator, for a `timestamp` column in a multi-statement function's return table (at the return variable's line) or in a table variable a scalar or multi-statement function's body declares — a shape violation, so it follows the body's binder errors.
  A column written as just `timestamp` is such a column, named timestamp.
- **Msg 206** state 2, or **Msg 257** state 3 for a conversion real makes only explicitly, for a parameter default that can't be assigned to the parameter's type — every function kind and a procedure, on `CREATE` and `ALTER` alike (`@p date = 1`, `@p timestamp = 'abc'`).

The order: the parameter list's and return type's errors are held until the whole statement has parsed (`HeldDeclarationErrors`), so a syntax error in the body outranks them, and then preempt the body's bind — a missing type's 2715s if any parameter has one; else the first unassignable default alone, ahead of a `timestamp` parameter's 2724 too; else Msg 2733 alone if the return type raises it; else every parameter's 346 in parameter order.
Msg 2724 comes after a clean bind of the body and after the name-collision check, so a binder error or Msg 2714 outranks it, and an `ALTER` it refuses leaves the function as it was.
A CLR module resolves its assembly first (a missing one is Msg 6528 over a `READONLY` parameter or a `timestamp` return); past a resolved assembly the held errors come next, which is unprobed.

A procedure default that converts at the call but fails to (`@p int = 'abc'`) is the call's binding error, at line 0 under the procedure, as an argument's is.

A default is a constant and nothing more, for a procedure and a function alike (`ParseParameterDefault`, probed 2026-10-02 against SQL Server 2025): a literal, a number with an optional `-` (a `+` is Msg 102), `NULL` or `DEFAULT`, an `@@` function, or a bare or bracketed name, which is the `nvarchar` string of its text (`@a varchar(10) = abc`); `= 1 + 1` and `= GETDATE()` are Msg 102 at the `+` and the `(`.

**Divergences.**
- Real reports a return-table `timestamp` column's Msg 443 *ahead* of the Msg 207 raised inside an `INSERT` into that table, which the simulator reports behind it, as it does every other binder error.

## Scalar user-defined functions
`CREATE FUNCTION schema.name(@p type [= default], ...) RETURNS <type> [WITH RETURNS NULL ON NULL INPUT] [AS] BEGIN ... END`, called as `SELECT schema.fn(args)`.
Body source captured between outer `BEGIN`/`END` (BEGIN TRAN/TRANSACTION/DISTRIBUTED skipped during nesting) and re-tokenized per call; parameters seed a child `BatchContext.Variables`, value-form RETURN lands in `BatchContext.UdfFrame.ReturnedValue`.
Probed against SQL Server 2025.

- **2-part-name required.**
  Bare `fn(x)` → **Msg 195** ("not a recognized built-in function name") — real SQL Server treats unqualified UDF calls as built-in misses.
  Schema-qualified miss → **Msg 4121** ("Cannot find either column or the user-defined function or aggregate").
- **BEGIN/END required.**
  Inline `as return @x*10` → Msg 102.
- **Body content**: `DECLARE` / `SET` / `SELECT @v = expr` / `IF` / `WHILE` / `BEGIN…END` / `BREAK` / `CONTINUE` / `RETURN <value>`.
  Variables declared inside are function-scoped.
- **`RETURN <value>`** legal only inside a UDF body — outside raises **Msg 178** at parse time; inside, value coerces to declared return type.
- **Arity errors**: too few → **Msg 313**; too many → **Msg 8144**.
- **RETURN converts as an assignment does**: a value the return type can't hold is its conversion error (Msg 220 for an overflowing integer).
- **Declared widths bind**: a string or binary parameter or return type cuts its value to the declared width, as a variable assignment does, and one written without a width is 1 wide — for every function kind, procedure and `sp_executesql` parameter alike, where only a `CAST` defaults to 30 (probed 2026-09-27 against SQL Server 2025).
- **DEFAULT keyword required for omission.**
  `fn()` raises Msg 313 even when every parameter has a declared default — the `DEFAULT` keyword is the only legal omission (re-evaluated per call in the child batch), and for a parameter with no default it passes NULL.
- **WITH RETURNS NULL ON NULL INPUT**: any NULL argument, a `DEFAULT` that resolves to NULL included, short-circuits the body and returns typed NULL; with `CALLED ON NULL INPUT` beside it, **Msg 1052**.
- **`EXEC [@r =] fn args`** runs a scalar function as a procedure (`ScalarFunction.ProcedureForm`): its arguments bind and are refused as one's, its body runs on past an error, reported under the function's name at the body's line where a call in an expression ends the calling statement, and `@r` gets its value, NULL when the `RETURN` itself failed.
  An `INSERT … EXEC` of one inserts nothing, `RETURNS NULL ON NULL INPUT` doesn't count for it, and its body may run `sp_executesql` (compared 2026-12-30 with SQL Server 2025).
  Called from the body of a function an expression calls, its errors are the calling statement's.
- **Header refusals**: an `OUTPUT` parameter is Msg 181, a `text` / `ntext` / `image` return type Msg 2733 naming it, a `sys` or `INFORMATION_SCHEMA` schema Msg 2760, and `EXECUTE AS` a missing user Msg 15151 — for a scalar and a multi-statement function alike.
- **WITH SCHEMABINDING** records on `UserDefinedFunction.IsSchemaBound`, surfacing through `sys.sql_modules.is_schema_bound` / `OBJECTPROPERTY(id,'IsSchemaBound')`, gating `OBJECTPROPERTY(id,'IsDeterministic')` (see [`catalog-views.md`](catalog-views.md#isdeterministic)), and enrolling the body's references in the dependency gate — [Schema binding](#schema-binding-with-schemabinding).
  `ENCRYPTION` and the rest of the clause are [The `WITH` option clause](#the-with-option-clause).
- **Recursion cap: 32.**
  Tracked by `SimulatedDbConnection.NestingLevel`; exceeding → **Msg 217**.
  Shared with future stored procs / triggers / views.
- **Catalog surface**: `sys.objects` `type='FN'` / `type_desc='SQL_SCALAR_FUNCTION'`.
  `sys.parameters` emits one row per declared parameter (parameter_id 1+, `is_output=0`) plus a `parameter_id=0` return-type row (empty name, `is_output=1`).
  `max_length` is 0 across the board — pending wiring `GetSysColumnMetadata` to bare `SqlType`.
- **`OBJECT_ID(name, 'FN')`** routes to function resolution; the `'IF'` / `'TF'` filters resolve inline / multi-statement TVFs respectively; no-filter form tries function then table.
  Other codes (V / P / ...) route to the matching object kind.
- **DROP FUNCTION [IF EXISTS] schema.name[, ...]**: same shape as DROP TABLE; missing target → **Msg 3701** with "function" wording variant.
- **`ALTER FUNCTION` / `CREATE OR ALTER FUNCTION`** replace the definition in place across all three function kinds — see [Replacing a module](#replacing-a-module--alter--create-or-alter).
- **Batch position**: `CREATE FUNCTION` must both open its batch (Msg 111) and be its only statement (Msg 156 / 102) — see [Where a module statement may sit in its batch](#where-a-module-statement-may-sit-in-its-batch).

- **The body-shape rules apply**: Msg 455 (last statement must be `RETURN`), Msg 444 (a body `SELECT` returning to the client), Msg 443 (a side-effecting operator) and Msg 1075 (a bare `RETURN`) all refuse the `CREATE` — see [Body-shape rules](#body-shape-rules--msg-455--444--443--1075).

A call leaves the caller's `@@ROWCOUNT` as it was, whatever the body's statements counted (probed 2026-10-04 against SQL Server 2025).

An `EXEC` naming a table-valued function, inline or not, is **Msg 2809** naming the function bare (`… because 'f' is a table valued function object.`), as it names an aggregate (probed 2026-10-06 against SQL Server 2025).
A function refused for an `OUTPUT` parameter (Msg 181) goes on to a **Msg 178** for each valued `RETURN` in its body, which real's parser reads as a batch's once it has recovered past the refusal; an inline function's body has none.
A valued `RETURN` outside a module reads its value before refusing it, so the value's own parse errors — Msg 102, 137, 195 — come first, while a binder error in it never does (probed 2026-10-06).

### Inlining a call as the query compiles

From compatibility level 150 real inlines an inlineable scalar function (one [`catalog-views.md`](catalog-views.md#inline_type--is_inlineable)'s `inline_type` reports as inlining) into the query calling it as that query compiles, so a body that no longer binds — it names an object since dropped — fails while the **batch compiles** (probed 2026-09-30 against SQL Server 2025).
The failure is a **non-aborting Msg 208** attributed to the function, at the reference's line in the batch that created it (line **12** for any qualified name, real's own constant — re-probed 2026-10-04, where an earlier reading had 13), sent once per call ahead of everything the batch runs — an earlier statement's rows included, past any `TRY`, and for a call a false conjunct never reaches; the statement then runs and raises its own Msg 208 when it calls the body, a write it ends earning Msg 3621.
`InlinedScalarCalls` (`Parser/InlinedScalarCalls.cs`) gathers the calls the compile walk binds, and `Simulation.ScalarInliningFailures` reads a function's body as it binds at `CREATE` to find what it would meet: its first missing object, or failing that the failures of the functions it calls, which inline with it (a nested call fails under the inner function).
An inline function's or view's body expands into the query, so its calls inline too.

Which calls inline was probed site by site, and the rule set is on `InlinedScalarCalls`' XML docs: a query or DML statement's calls, and a subquery's anywhere but an `IF` / `WHILE` condition; never an `ORDER BY` or `GROUP BY` call, a `DECLARE` / `SET` / `PRINT` operand, a statement led by a common table expression or carrying `USE HINT ('DISABLE_TSQL_SCALAR_UDF_INLINING')`, nor the select list of a variable-assigning `SELECT` without `FROM` or `WHERE`, of a `DISTINCT` ordered query, or of an ordered set operation's branches.
`TSQL_SCALAR_UDF_INLINING` off, compatibility level 140, `WITH INLINE = OFF` or a non-inlineable body (`WHILE`, `GETDATE` …) sends nothing.

**When it is sent.**
Real sends the failures only as a plan compiles: the batch's compile, a deferred statement's when it first runs (a table created in the batch, a table variable from level 150, whose statements compile again once their rows are known — such a call fails twice), and an `OPTION (RECOMPILE)` statement's every time it runs, whose batch compiles afresh every time too.
A batch that compiled reuses its plan, so running the same text again sends nothing — dynamic SQL included — until the schema changes or the plan cache is cleared (`InlinedScalarCalls.CompileOnRun`, `Simulation.SendsInliningFailures`).
A batch that fails to compile carries the failures among its binder errors where each call bound, and none at all after a syntax error or a binder error met ahead of the call.

**In a procedure or trigger body.**
A procedure's body compiles when a call first runs it — a nested `EXEC`, `EXEC ('…')` and `sp_executesql` alike — and a DML trigger's when it first fires, so the failures go out then, inside the call ahead of the body's first statement and past any `TRY` in it, taking that statement's `DONEINPROC` count as a batch's take its first `DONE` (probed 2026-10-01 against SQL Server 2025).
Later calls reuse the plan and send nothing until it no longer stands; `ModulePlan` on `Procedure.CompiledPlan` / `Trigger.CompiledPlan` carries the rules: `DBCC FREEPROCCACHE`, `sp_recompile` of the module or of a table it reads (which also moves the table's `modify_date`), and a change to an object it depends on — a table it reads altered or dropped, a function it calls altered, or an object such a function reads dropped — while an unrelated `CREATE` or `DROP` and `sp_recompile` of a called function leave it standing.
A recompile for a changed object raises none of the body's binder errors, which are its statements' as they run ([`control-flow.md`](control-flow.md#batch-compilation)).
`EXEC … WITH RECOMPILE` compiles afresh without replacing the plan, a procedure created `WITH RECOMPILE` compiles on every call, and the body's deferred and `OPTION (RECOMPILE)` statements compile as the plan runs them, as a batch's do.
`Simulation.CompileModuleBody` reads the body with the batch compile's own walk, so a body that doesn't compile sends no failure of this kind: it reports its binder errors before its first statement runs and keeps no plan ([`control-flow.md`](control-flow.md#batch-compilation)).

**How it is sent.**
The failure is a `SimulatedErrorOutcome` marked `RaisedWhileCompiling`, with no DONE of its own: on the wire the next DONE, whatever statement sends it, carries `DONE_ERROR` and drops `DONE_COUNT` while keeping its count, so SqlClient raises no `StatementCompleted` for that statement and leaves its rows out of `RecordsAffected` — and the in-process surface leaves them out too (`CompileErrorCount`).
`@@ERROR` reads 208 until the first statement ends.
In-process, the failure is an error like any other, so `ExecuteReader` raises it with the rest of the batch's errors (see [`errors.md`](errors.md#the-message-stream)).

**Not modeled yet.**
- A body whose column no longer exists fails on real too, sending its whole binder report twice, attributed to the function, ahead of the query's own Msg 207; here the query's Msg 207 goes out alone (probed 2026-10-07 against SQL Server 2025).
- Real sends nothing for a deferred statement over an empty `#temp` table created in the batch, where one over an empty permanent table does; both send here.
- A statement whose `GROUP BY` raises Msg 164 reports it alone here, where real reports the earlier calls' failures first.

## Inline table-valued functions
`CREATE FUNCTION schema.name(@p type [= default], ...) RETURNS TABLE [WITH SCHEMABINDING | ENCRYPTION] AS RETURN [(] <SELECT> [)]`, called from a FROM clause.
Stored as `InlineTableValuedFunction` alongside `ScalarFunction` under the abstract `UserDefinedFunction` base in `Schema.Functions`.
Body runs inside a child `BatchContext` with parameters seeded as variables, returned as a synthetic `Selection.ForInlineTvf` wrapped in a `FromSource.LateralPlan`; the reference keeps the parsed body from one run to the next, as a view's does (`InlinedBodyPlan`), each run taking its locks and permission checks again.
Same 32-level recursion cap (Msg 217) as scalar UDFs.
Probed against SQL Server 2025.

- **Body grammar**: exactly one SELECT, optionally carrying a `WITH cte AS (…)` prefix ([`ctes.md`](ctes.md#where-a-prefix-may-appear)).
  Parens optional.
  Multi-statement inside parens → Msg 102.
  The body's stored span is measured by a token scan (`CaptureInlineTvfBody`) rather than by a parse, and the paren-less form's terminator — a statement keyword — counts only at the body's own nesting level, so a SELECT belonging to a derived table, a subquery or a CTE definition doesn't truncate the span.
  A body opening with `WITH` also spends one depth-0 statement keyword on the query the prefix scopes to.
- **WITH-clause options**: `SCHEMABINDING` records on `UserDefinedFunction.IsSchemaBound` (same surfaces and same dependency gate as scalar UDFs — [Schema binding](#schema-binding-with-schemabinding)).
  The options a table-valued function refuses are in [The `WITH` option clause](#the-with-option-clause).
- **CREATE-time validation**: body parses once with parameters seeded as typed variables; `OutputColumns` derives from the resulting projection.
  Unnamed column → **Msg 4514** (distinct from SELECT INTO's Msg 1038), a `FOR XML` / `FOR JSON` column included.
  `NEWID()` / `RAND()` in the body is **Msg 443**, `TABLESAMPLE` **Msg 478**, `INTO` and `OPTION` a syntax error, and a column alias list over a table-valued function source **Msg 317** (probed 2026-10-04 against SQL Server 2025).
  Duplicate column name → **Msg 4506** (distinct from SELECT INTO's Msg 2705).
- **Argument parsing** shares `UserFunctionCall.ParseFunctionArguments` with scalar UDFs — same `DEFAULT` rule (omission → Msg 313), same Msg 313 / 8144 arity errors.
- **Kind-vs-position routing**: `ScalarFunction` in FROM or APPLY → **Msg 208** state 224 (treated as missing-object, not kind-mismatch).
  A table-valued function in expression position → **Msg 4121** through the existing factory, before its arguments bind.
  Too few arguments in FROM is Msg 313 state 3, at line 12 inside a module's binding.
- **Writes through the function**: `INSERT` / `UPDATE` / `DELETE` name an inline function as they name a view — its body's single table takes the write, the parameters bound per statement (`Simulation.TryResolveFunctionWriteTarget`); a multi-statement function there is **Msg 270** (probed 2026-10-04 against SQL Server 2025).
  The joined form whose alias names the call (`DELETE f FROM dbo.f(1) f JOIN …`) writes through it the same way, a derived column refused with Msg 4406 naming the function, a multi-statement function Msg 270 (`FromSource.FunctionWriteView`, probed 2026-10-06 against SQL Server 2025).
  **Not modeled yet**: that form over a call whose arguments read a column raises `NotSupportedException`.
- **CROSS APPLY / OUTER APPLY**: the right side is a parenthesized derived table, a TVF, or a plain table or view, which joins with nothing to correlate (probed 2026-10-02 against SQL Server 2025; EF Core emits `OUTER APPLY [t] AS [x]` for a nested `SelectMany`).
  `ParseLateralFromSource` peeks; a missing table there is Msg 208.
- **Catalog surface**: `sys.objects` `type='IF'` / `type_desc='SQL_INLINE_TABLE_VALUED_FUNCTION'`.
  `sys.columns` emits one row per output column (`is_identity=0`, `is_computed=0`).
  `sys.parameters` skips the `parameter_id=0` return-row (the TABLE shape lives in sys.columns).
  `OBJECT_ID(name, 'IF')` resolves TVFs only; `'FN'` filter doesn't match; no-filter form tries both kinds.

**Fidelity gaps**:
- **Forward refs aren't deferred** — an inline TVF binds its body in full (real does too: probe-confirmed that a body over a missing table reports Msg 208 at CREATE, unlike a procedure's or a scalar UDF's), so a self-recursive one fails at CREATE with Msg 208 where real reports a different error path.

## Multi-statement table-valued functions
`CREATE FUNCTION schema.name(@p type [= default], ...) RETURNS @r TABLE (column-list) [WITH SCHEMABINDING | ENCRYPTION] AS BEGIN ... END`, called from a FROM clause exactly like an inline TVF.
Stored as `MultiStatementTableValuedFunction` alongside `ScalarFunction` / `InlineTableValuedFunction` under the abstract `UserDefinedFunction` base in `Schema.Functions`.
The function class captures parsed `OutputColumns` + `KeyConstraints` + `CheckConstraints` once at CREATE time; the body re-tokenizes per call.
Probed against SQL Server 2025.

- **Body grammar**: `BEGIN ... END` block; nesting walked at token level (same code path as scalar UDF body capture).
  Body statements freely `INSERT INTO @r` / `UPDATE @r` / `DELETE @r`, may read other tables, may call other functions.
  Bare `RETURN;` exits the body and projects the accumulated `@r` rows to the caller; fall-through without `RETURN` also projects.
- **Return-table column features**: same as `DECLARE @t TABLE` (the column-list parsers share `TryParseTableVariableColumnsAndConstraints`) — typed columns, NULL / NOT NULL, IDENTITY, DEFAULT, non-persisted computed columns, inline + table-level CHECK, PRIMARY KEY, UNIQUE, inline `INDEX`.
  A persisted computed column is **Msg 4936**, a return variable sharing a parameter's name **Msg 134**, and a `NEWID()` default Msg 443 reported after the body's binder errors (probed 2026-10-04 against SQL Server 2025).
  Each call starts the identity over, and the rows reach the caller re-encoded with the computed columns evaluated.
  Named constraints (`CONSTRAINT pk PRIMARY KEY`) and FOREIGN KEY are rejected (Msg 102) at parse, inherited from the column-list parser's `isTableVariable: true` branch.
- **Per-call execution**: `Simulation.InvokeMultiStatementTvf` allocates a child `BatchContext` (no `UdfFrame` / no `ProcFrame`), pre-seeds parameters as variables and constructs a fresh `HeapTable` for `@r` registered in `TableVariables[returnVariableName]`.
  Constraint instances (`KeyConstraint[]` / `CheckConstraint[]`) are shared across calls, being immutable.
  After body dispatch, the accumulated `@r` rows yield to the FROM-source driver.
- **RETURN handling**: bare `RETURN;` sets `BatchContext.ReturnSignaled` (the dispatch loop bails the same way procedure bodies do).
  Value-form `RETURN N` raises **Msg 178** at CREATE, as on real.
- **WITH-clause options**: `SCHEMABINDING` records on `UserDefinedFunction.IsSchemaBound` and enrolls the body in the dependency gate ([Schema binding](#schema-binding-with-schemabinding)); `EXECUTE AS` runs the body as that principal.
- **CROSS APPLY / OUTER APPLY**: works through the same `ParseSingleFromSource` branch as inline TVF — both function kinds dispatch through `Selection.ForInlineTvf` / `Selection.ForMultiStatementTvf` returning a `FromSource.LateralPlan`.
  Arguments evaluate against the outer row scope per call.
- **Catalog surface**: `sys.objects` `type='TF'` / `type_desc='SQL_TABLE_VALUED_FUNCTION'` (distinct from inline TVF's `'IF'`).
  `OBJECT_ID(name, 'TF')` resolves multi-statement TVFs only.
  The return table's columns are catalogued as a table's are (probed 2026-09-26): `sys.columns` with their declared nullability, identity and computed flags, and `sys.identity_columns` / `sys.computed_columns` / `sys.default_constraints` rows keyed by the function — a computed column's `definition` NULL, and an unnamed constraint named after the function (`DF__f__x__…`) though its errors name the table `@r`.
  Msg 2628 is the exception, naming the table for the function (`db.dbo.f`), while Msg 547 names the function's database; a failing write there ends the calling statement with Msg 3621 as a write of its own would (`HeapTable.ReturnTableOf`, probed 2026-09-28 against SQL Server 2025).
- **EF Core integration**: `HasDbFunction` mapped to an `IQueryable<T>`-returning DbContext method emits `SELECT ... FROM dbo.fn(@p)` through the SqlServer provider; the simulator dispatches the body and yields rows back through the same FROM-source pipeline.
  LINQ composition (`Where` / `OrderBy` / `Select`) applies to the function's result rows post-dispatch — no pushdown into the body.

- **The body-shape rules apply**: Msg 455 (last statement must be `RETURN`, which for this kind means the bare form), Msg 444 and Msg 443 all refuse the `CREATE` — see [Body-shape rules](#body-shape-rules--msg-455--444--443--1075).
  `INSERT` / `UPDATE` / `DELETE` against the `@r` return table is legal; a write reaching a persistent table is Msg 443.
  **Msg 178** (value-form RETURN) fires at CREATE too — the body bind carries no frame, which is the same absence the invocation relies on ([CREATE-time body binding](#create-time-body-binding)).

**Fidelity gaps**:
- PK / UNIQUE / CHECK violations in the body surface as runtime errors (Msg 2627 / Msg 547), as on real (probed 2026-12-24 against SQL Server 2025).
  Its PRIMARY KEY / UNIQUE / CHECK / DEFAULT constraints and their indexes are listed the same way, in `sys.objects`, `sys.key_constraints`, `sys.check_constraints`, `sys.indexes` and `sys.index_columns` (a heap row where no key is clustered), through `MultiStatementTableValuedFunction.CatalogShape`.
- A return-table column's `SPARSE` is a syntax error at it (Msg 102), as a table type's is, where a table variable takes it; an inline `INDEX` is catalogued under the function in `sys.indexes`, `sys.index_columns` and `sys.stats`, the clustered one first and the rest in reverse declaration order, as a table's are; and the body reads `@@NESTLEVEL` as a level of its own, where a view's or an inline function's body reads its caller's (probed 2026-10-06 against SQL Server 2025).
  An earlier record had the multi-statement body reading 0; its probe's case, `SELECT n FROM dbo.tf()` beside `SELECT n FROM dbo.itf()` in separate batches, read 1 for the multi-statement function and 0 for the inline one then and when re-run (2026-10-08 against SQL Server 2025), so the 0 was the inline function's row.

## Views
`CREATE VIEW schema.name [(col_list)] [WITH SCHEMABINDING | ENCRYPTION | VIEW_METADATA] AS <SELECT> [WITH CHECK OPTION]`, referenced from FROM as `FROM schema.view [alias]` (or unqualified `FROM view`).
Stored as `View` in `Schema.Views`.
Body re-parsed per call inside a child `BatchContext`, returned as `Selection.ForView` wrapped in a `FromSource.LateralPlan`.
A referencing statement's eligible WHERE conjuncts ride that wrapper into the body parse and are applied to the body plan, so a filter written above a view (or a chain of them) reaches the base scan underneath — see [`joins.md`](joins.md#where-pushdown-into-a-view--derived-table-body).
Read-side only, and the stored definition is untouched, so the catalog and dependency surfaces see the body as written.
Same 32-level recursion cap (Msg 217) as scalar UDFs / inline TVFs.
Probed against SQL Server 2025.

- **Body grammar**: a single SELECT, optionally carrying a `WITH cte AS (…)` prefix — recognized at the body-parse seam rather than by the statement dispatch loop, which a body never reaches → [`ctes.md`](ctes.md#where-a-prefix-may-appear).
  ORDER BY without TOP / OFFSET / FETCH → **Msg 1033** (same factory CTE bodies use).
- **Column-rename list**: `CREATE VIEW v(a, b) AS SELECT ...` renames the projection.
  Count mismatch → **Msg 8158** (too few listed) / **Msg 8159** (too many) — shared factories with CTE rename lists — and a duplicate name in the list Msg 8156, all at line 12 as real's rebind reports them.
- **CREATE refusals**: a `#` name is **Msg 4103**, a `sys` or `INFORMATION_SCHEMA` schema Msg 2760, more than 1,024 columns **Msg 4505**, `INTO` or `OPTION` in the body a syntax error, and a `NOEXPAND` hint on a table Msg 8171 at the line of the table's name (probed 2026-10-04 against SQL Server 2025).
- **CREATE-time validation**: body parses once to derive `OutputColumns`.
  Unnamed projection — a `FOR XML` / `FOR JSON` column without a rename list included — → **Msg 4511** (distinct from inline TVF's Msg 4514 and SELECT INTO's Msg 1038 — different wording too: `"Create View or Function failed because no column name was specified for column N."`).
  Duplicate column name → **Msg 4506** (shared with inline TVFs).
- **A reference re-binds the body and maps it by position** (`Simulation.BindViewColumns`): the column *names and their count* are the ones recorded at CREATE, while each column's *type* is what the body projects now.
  Only a `SELECT *` body over a table changed since CREATE can drift, and real's positional mapping is observable there (probed 2026-09-23): a column added to the first table of `SELECT * FROM t CROSS JOIN u` reads under `u`'s recorded name, a dropped-and-recreated base table serves its new leading column under the old name and new type, a retyped column reads its new type, and a body left with fewer columns than recorded names is **Msg 4502**.
  A column added past the recorded ones isn't reachable by name (Msg 207).
  A body that no longer binds — a dropped table, a renamed column — is its binder error (Msg 208 / 207 / 4104) at line 12 followed by **Msg 4413** naming the outermost view, raised while the referencing statement compiles (probed 2026-09-24, line 2026-10-04).
  An inline function's body maps the same way, for a call and for a write through one (`Simulation.InlineTvfColumns`, probed 2026-12-25), where a `SELECT *` function whose table had gained a column failed with the engine's own row-format error; a multi-statement one's `INSERT … SELECT *` is Msg 213 as it runs.
  Msg 4502 names the reference as written, and one a level down is followed by Msg 4413 for the module over it.
  An inline function's body that no longer binds is refused where it is called as a view's is; the body's error names the innermost view or function as its procedure, and the trailer names the reference as written, at line 12 when schema-qualified (probed 2026-09-26).
- **`sp_refreshview` / `sp_refreshsqlmodule`** re-run the module's stored `CREATE` text as an `ALTER` under its captured `QUOTED_IDENTIFIER` / `ANSI_NULLS`, which is what re-records a drifted `SELECT *` view's names; a schema-bound module is left alone with the class-0 **Msg 2023**, an unresolvable name (or, for `sp_refreshview`, a non-view) is **Msg 15165**, and a body that no longer binds reports its binder error alone, attributed to `sys.sp_refreshsqlmodule_internal` at line 85 (probed 2026-09-24 and 2026-10-04).
  It keeps the module's permissions, column ones too, as Microsoft's page says and an `ALTER VIEW` doesn't, each following its column by name or, where a `SELECT *` lost the name, by place.
  It advances `modify_date` and raises no DDL event, and `sp_refreshsqlmodule`'s `@namespace` has it take a DDL trigger (probed 2027-01-01 against SQL Server 2025).
- **WITH-clause options**: `SCHEMABINDING` is captured on `View.IsSchemaBound` (it gates `CREATE INDEX` on the view, surfaces through `sys.sql_modules.is_schema_bound` / `OBJECTPROPERTY(id,'IsSchemaBound')`, is the precondition `OBJECTPROPERTY(id,'IsDeterministic')` reads — see [`catalog-views.md`](catalog-views.md#isdeterministic) — and enrolls the body's references in the dependency gate, [Schema binding](#schema-binding-with-schemabinding)).
  `VIEW_METADATA` is recorded on `View.HasViewMetadata`, read by `sys.views.has_opaque_metadata`.
  **`WITH CHECK OPTION`** (trailing the body) parses and records on `View.WithCheckOption`, enforced at DML time (Msg 550), and a write through it over a `TOP` / `OFFSET` body — directly or a view below — is **Msg 4427** (probed 2026-10-04 against SQL Server 2025); it may follow any body end — a bare projection, a table name, a hint, an alias, a `GROUP BY` — since a `WITH` followed by `CHECK` ends the query rather than opening a CTE or a hint.
  The body may also sit in parentheses, to any depth, which the stored definition keeps along with the option (probed 2026-09-25).
  A schema-bound view can carry a unique clustered index — an **indexed view** — see [`indexes.md`](indexes.md).
- **Routing in expression position**: a view name used as a scalar value raises **Msg 4104** (`"The multi-part identifier '...' could not be bound."`), NOT Msg 4121 — views look like tables to the expression parser.
- **Unqualified names work**: `FROM v1` falls back to `dbo.v1` (probe-confirmed real SQL Server accepts both).
- **Catalog surface**:
  - `sys.objects` `type='V '` (char(2) padded) / `type_desc='VIEW'`.
  - `sys.views` (load-bearing subset): `object_id`, `name`, `schema_id`, `with_check_option`, `is_date_correlation_view` (always False).
  - `sys.columns` emits one row per output column (`is_identity=0`, `is_computed=0`, `is_nullable` from the body's projection inference).
  - `INFORMATION_SCHEMA.VIEWS` (full ISO 6-col shape): `VIEW_DEFINITION` surfaces the stored body text; `CHECK_OPTION` is `'CASCADE'` / `'NONE'`; **`IS_UPDATABLE` always `'NO'`** — probe-confirmed real SQL Server hardcodes this regardless of actual updatability.
  - `INFORMATION_SCHEMA.TABLES` includes views with `TABLE_TYPE='VIEW'`.
  - `OBJECT_ID(name, 'V')` resolves views only; no-filter form falls through both functions and views before tables.
- **DROP VIEW [IF EXISTS] schema.name[, ...]**: same shape as DROP TABLE / DROP FUNCTION; missing target → **Msg 3701** with `view` wording variant.
- **`ALTER VIEW` / `CREATE OR ALTER VIEW`** replace the body in place, keeping the object id, object-level grants and `INSTEAD OF` triggers but dropping column-level permissions and any indexes — see [Replacing a module](#replacing-a-module--alter--create-or-alter).
- **EF Core integration**: `ToView()` mapping works end-to-end.
  Keyless entities (`HasNoKey().ToView("name")`) project rows from CREATE VIEW-produced views; the simulator's per-call body re-parse handles correlated LINQ-emitted WHERE clauses against the view's projection.

## Schema binding (`WITH SCHEMABINDING`)
`WITH SCHEMABINDING` on a view, scalar function, inline TVF or multi-statement TVF pins everything the body names: the referenced objects can't be dropped, altered, renamed or moved while the module stands.
`Schemas/SchemaBinding.cs` holds both halves — the reverse lookup the DDL gates consult, and the forward rules a schema-bound body's own references obey.
Every message below was probe-confirmed verbatim against SQL Server 2025 (2026-08-01).

**No stored dependency record.**
The reference set is recomputed from the module body on every gate check rather than recorded at CREATE.
A module's dependencies die with the module and travel with a replacement body for free that way, so there is no registry to invalidate on ALTER / DROP / `ALTER SCHEMA TRANSFER`.
The sweep is gated on `View.IsSchemaBound` / `UserDefinedFunction.IsSchemaBound`, so a database with no schema-bound modules pays only a dictionary walk, and DDL is the only caller.
The body walk re-tokenizes the stored source and lifts every dotted name chain out of the token stream — the same shape [`ModuleDeterminism`](catalog-views.md#isdeterministic) walks for its own question, kept separate because that one bails at the first nondeterministic built-in and needs neither column names nor FROM-clause positions.

**What the gate blocks** (the referent is schema-qualified, the blocking module surfaces as its bare leaf; real names **one** blocker and picks the oldest, which the simulator matches by ordering candidates by object id):

| Statement | Error |
| --- | --- |
| `DROP TABLE` / `DROP VIEW` / `DROP FUNCTION` of a referenced object | **Msg 3729** state 1 — `Cannot DROP TABLE 'dbo.t' because it is being referenced by object 'v'.` |
| `ALTER` / `CREATE OR ALTER` of a referenced view or function | **Msg 3729** state 3 — `Cannot ALTER 'dbo.f' because it is being referenced by object 'v'.` (no object kind in the wording; the altered module is the error's Procedure attribution) |
| `ALTER TABLE DROP COLUMN` / `ALTER COLUMN` of a referenced column | **Msg 5074** — the module joins the constraint / index blocker list as `The object 'v' is dependent on column 'a'.`, ordered after DEFAULT and before indexes; see [`alter-table.md`](alter-table.md) |
| `sp_rename` of a referenced table or column | **Msg 15336** — `Object 'dbo.t' cannot be renamed because the object participates in enforced dependencies.` (echoes `@objname` as passed); so is that of a function or sequence a `DEFAULT`, `CHECK` or computed column uses (probed 2027-01-01) |
| `ALTER SCHEMA … TRANSFER` of a referenced object | **Msg 15348** — `Cannot transfer a schemabound object.` |

Deliberately *not* blocked, each probe-confirmed: `ALTER TABLE … ADD` a new column; `TRUNCATE TABLE` on a referenced table; `ALTER SCHEMA … TRANSFER` of the schema-bound module itself; and every one of these against a **non**-schema-bound dependent, where real's late binding lets the DROP / ALTER through and the dependent breaks at its next call.
Both echo the target **as the statement spelled it** — `DROP TABLE t` reports `'t'` and `DROP TABLE dbo.t` reports `'dbo.t'`, and the ALTER leg does the same (probe-confirmed) — while the blocking module surfaces as its bare leaf however it was referenced.

A schema-bound function a table's computed column calls blocks the function's `DROP` / `ALTER` the same way, naming the table (Msg 3729; probed 2026-10-04 against SQL Server 2025).

`DROP TABLE` runs the FK gate first: a table that is both an FK parent and a schema-bound view's base reports **Msg 3726**, not 3729.

**What a schema-bound body may reference.**
Both checks run at CREATE / ALTER of the schema-bound module, off the same extraction:

- A FROM-clause source named with anything other than a two-part name → **Msg 4512** state 3 (`Cannot schema bind view 'dbo.v' because name 't' is invalid for schema binding. Names must be in two-part format and an object cannot reference itself.`), for the one-part (`FROM t`), three-part (`FROM other.dbo.t`) and empty-schema (`FROM .t`) forms alike.
  The refusals name the module as its `CREATE` wrote it, `'v'` for `CREATE VIEW v`, and a table-valued function of either kind as a `table valued function` (probed 2026-10-21 against SQL Server 2025).
- A referenced view or function that isn't itself schema bound → **Msg 4513** state 2 (`Cannot schema bind view 'dbo.v'. 'dbo.plain' is not schema bound.`) — the rule that keeps the dependency graph closed under schema binding.
- A user alias type spelled anywhere in a schema-bound **function** → **Msg 2792**, ahead of every rule above: a parameter, the scalar return type, a local variable, or a table column of the return table or a local table variable (probed 2026-09-29 against SQL Server 2025).
  A scalar return type is reported first, at the closing `END`'s line, then each parameter and variable at its own line, one error each (state 1); a table column is reported (state 2, once however many columns, at the last statement's line) only when no state-1 site exists.
  `sysname` and the built-in types are accepted, a `CAST` to an alias type is Msg 243 either way, and a view over an alias-typed column is accepted.
  Variables are found by a token walk of the body's `DECLARE` statements (`SchemaBinding.EnforceNoAliasTypes`), not the bound tree.
- A two-part name that doesn't resolve → **Msg 208** at CREATE, even in a scalar function's body, whose unbound names otherwise defer — schema binding defers nothing (probed 2026-09-26).
- A `sys` or `INFORMATION_SCHEMA` object → **Msg 2720**, and a synonym → **Msg 2788** (probed 2026-10-04 against SQL Server 2025).

**What a schema-bound body may not write.**
A select-list star, bare or qualified, is **Msg 1054** (*"Syntax '\*' is not allowed in schema-bound objects."*), and so is `GROUP BY ALL`'s `ALL` (state 8, see [`query.md`](query.md#group-by-all)) — both raised by the parser as it reads the token, so they outrank every binder error, a missing object and a name collision, and fire at the token's own line (probed 2026-09-30 against SQL Server 2025).
`COUNT(*)`, `CHECKSUM(*)`, multiplication and an `OUTPUT` clause's `inserted.*` are no select-list star and pass.
The state tells where the star sits: 6 (bare) / 7 (qualified) in a view's or inline function's defining query at any depth and in any nested query of a function's statement list — a subquery, `EXISTS`, a derived table, a CTE — and 1 / 2 in the statement's own query there: a `SELECT` statement, a cursor's query, an `INSERT` source, every branch of a set operation among them.
`ParserContext.SchemaBoundBody` carries the rule: set by the module's option clause and left set to the end of the batch, which such a body always runs to.
Real's parser recovers past the refusal as past a syntax error ([`errors.md`](errors.md#syntax-error-recovery)), reading the rest of the body as statements — so a later star in a restarted query is state 1 or 2, a derived table after the refused star is Msg 102 at its alias (Msg 156 at an `AS`), and a `GROUP BY ALL` after a refused star is never reached.
Procedures and triggers aren't schema bound (Msg 10796 outside native compilation), so the rule never reaches them.

**Divergences**:
- **Column dependency is name-based.** Real tracks the exact columns a body binds; column references here resolve per row through a name-keyed resolver, so there is no parse-time (table, ordinal) binding to consult.
  A module counts as depending on column `C` of table `T` when it references `T` *and* its body mentions the identifier `C` anywhere.
  That is exact for the single-table bodies schema binding is used for — a column the body never names stays droppable, matching real — and over-restrictive only when a body joins two referenced tables that share a column name and touches just one of them.
- **The Msg 4512 one-part leg only fires for a name that resolves to an object** in the default schema.
  A derived-table alias is indistinguishable from a table in a token stream, so requiring the name to resolve is what keeps a legal body (probe-confirmed legal on real, as is a built-in TVF like `FROM STRING_SPLIT(…)`) out of the message; an alias that happens to collide with a real table is reported.
  A **CTE name is excluded outright**: the body's leading `WITH` prefix is walked for the names it declares, and a one-part reference to one of them is skipped even when the default schema holds a table of that name — real reads it as the CTE (probe-confirmed).
  The exclusion covers only the declared names; a real one-part table reference *inside* a CTE definition still raises 4512.
- **Msg 5074's blocker lines merge into one exception** rather than real's line-per-blocker Msg 5074 stream followed by a Msg 4922 — the pre-existing shape the constraint and index blockers already use.
- **Real's blocker ordering isn't reproduced**: real interleaves by its own dependency-graph order (probed CHECK → view → PK on one column), where the simulator keeps its fixed walker order.
  The view-before-index relationship *is* matched.
- **The dependency surfaces run a wider walk of their own.** `sys.sql_expression_dependencies`, the two `sys.dm_sql_referen*_entities` DMVs and `sp_depends` need dependency rows for *every* referencing kind, not just the schema-bound ones this gate walks, so `Schemas/ModuleDependencies.cs` carries its own statement-frame-aware walk over the same stored definition text and this gate keeps its narrower one — see [`catalog-views.md`](catalog-views.md#expression-dependencies).
  Both share the name-based column-granularity model above.

## Updatable views (DML through views)
INSERT / UPDATE / DELETE through a view route to the view's eventual base `HeapTable` with view-aware column-name translation, visibility filtering, and (optional) WITH CHECK OPTION enforcement.
Worked out via `AnalyzeViewUpdatability` (in `Simulation.CreateView.Updatability.cs`) onto the `View`, at CREATE VIEW and again by the first reference after the schema has changed (`Simulation.BindForWrites`, `View.BoundAt`), the views beneath it first, since real expands a view into each statement: a write reaches a table dropped and made again, a synonym's new target and an altered inner view's filter, columns and hints (probed 2026-12-28 against SQL Server 2025, `ViewOverChangedObjectsTests`).
Kept from CREATE, they sent such a write to the dropped table without an error.
The names the body binds stay held to the statement's end, as those it names itself do (`Simulation.BindWriteTarget`), or a column another session added between left the table rows of the old shape.
The first six: `BaseTable` / `BaseColumnOrdinals` / `RejectionReason` / `IsJoinUpdatable` / `VisibilityCheck` / `CheckOptionCheck`.
Probed against SQL Server 2025.

**Eligible shape** (each level in a view-on-view chain must satisfy all):
- Exactly one FROM source (a heap table, another updatable view, or a CTE or derived table, which the analysis reads as the unstored view `Simulation.CteDmlView` / `DerivedTableDmlView` builds for it) — a multi-source body, and a chain whose bottom is one, take the [join-view DML](#dml-through-a-join-view) path instead, and a source that is a [partitioned view](#partitioned-views) routes the write to its members.
- No DISTINCT, no aggregates, no GROUP BY, no HAVING, no window functions, no set-op chain.
  ORDER BY alone is allowed (it only affects reads).
  A TOP / OFFSET / FETCH row limit or a window function leaves the body updatable on real, but only to the rows the body yields (`DELETE` through a `TOP 1` view deletes one row; `DELETE … WHERE rn > 1` through a `ROW_NUMBER()` view dedupes — probed 2026-09-25).
  Such a view is marked (`View.IsRowLimited` / `View.IsWindowed`), and an `UPDATE`, `DELETE` or `MERGE` through it runs the body once with each output row's base address carried through its row-limit or window stage (`MaterializeRowSelectiveViewRows` over `Selection.ExecuteWithRowAddresses`; see [`heap-storage.md`](heap-storage.md#row-addresses-reach-expressions-through-a-row-locator)).
  The write then takes exactly those rows — the one a `TOP 1 id … ORDER BY v` chose between two `id = 1` rows included — and its `WHERE` / `SET` (and a `MERGE`'s `ON`) read the body's derived columns (`rn`) off them; writing a derived column is still Msg 4406 (probed 2026-09-30 against SQL Server 2025).
  A body reading another view or a CTE — over a row-limited or windowed one, or itself limiting rows it reads through one (`TOP 1 id FROM v1 ORDER BY v`) — carries the address through that source's re-encoding (see [`heap-storage.md`](heap-storage.md#row-addresses-reach-expressions-through-a-row-locator)), so the write takes the row its limit chose there too, between rows its projection can't tell apart included (probed 2026-10-01 against SQL Server 2025, through views, CTEs and a view over a filtered view).
  A positioned write (`WHERE CURRENT OF`) names its row exactly, and an `INSERT` isn't reached by the limit, so both go through as before.
- Every column referenced in any WHERE clause up the chain maps to a real base-table column (no WHERE that references an upstream derived projection).

Selection-side capture is `Selection.UpdatabilityProfile` (set in `BuildSqlProjection` when shape-eligible) + `Selection.UpdatabilityRejection` (drives Msg 4403 vs Msg 4405 vs Msg 4406 at the DML site).
`FromSource.BackingView` mirrors `FromSource.BackingTable` so the chained-view analyzer can recurse to find the eventual base.

**Per-output-column updatability**: `View.BaseColumnOrdinals[i]` is the base-table ordinal for column `i`, or `-1` when the projection is a derived expression (anything other than a `Reference` possibly wrapped in `NamedExpression` from `AS alias`).
The map composes through view-on-view chains so a renamed column at level 1 referenced through level 2 still resolves to its base ordinal.

**DML routing**:
- **INSERT**: `ProcessViewInsert` routes through `RouteViewWrite` (an `INSTEAD OF` trigger, the base table, a join view, else Msg 4403 / Msg 4405 by `RejectionReason`); a view with a `BaseTable` goes to `ProcessHeapInsert(baseTable, context, destinationView)`.
  Column-name lookups in the explicit list translate through `BaseColumnOrdinals`; touching a `-1` ordinal raises **Msg 4406**.
  Implicit column list (no `(cols)` after view name) expands to the view's projection columns mapped to base ordinals, by [an INSERT's rules](dml.md#the-positional-column-list), and defaults fire normally for unlisted base columns.
  The resulting width is what the statement's value count is measured against — see [INSERT value counts](dml.md#insert-value-counts) for the Msg 213 / 110 / 109 split, which applies to a view target exactly as to a table.
  A `BaseTable`-less but `IsJoinUpdatable` view branches to [DML through a join view](#dml-through-a-join-view), which reads the column list off a parser checkpoint before it can name a target.
- **UPDATE**: `ParseUpdate` resolves the leading identifier as a view, threads `leadingView` into `ResolveSetAssignments` (view-name → base-ordinal translation, same Msg 4406 path) and `ExecuteUpdateAgainstTable`.
  The heap scan gates `VisibilityCheck` before the user's WHERE — UPDATE through a filtered view only affects rows visible through the view.
  WHERE column references resolve against view's output columns first (so an UPDATE against a renamed view uses the rename, not the base name).
  A `BaseTable`-less but `IsJoinUpdatable` view branches to the same join-view path, which the SET list can't route until it has parsed.
- **DELETE**: `ParseDelete` mirrors the same shape.
  Same visibility filter + column-name remap.

**WITH CHECK OPTION** (Msg 550): a per-row post-construction check that fires after row construction (INSERT) or post-update value computation (UPDATE) and before the heap write.
The closure on `View.CheckOptionCheck` AND's together every CHECK OPTION-bearing level's visibility (= that level's WHERE composed with all upstream WHEREs) up the chain — so a chained view-on-view with CHECK OPTION at one or both levels enforces both correctly.
Cascade behavior: a CHECK OPTION at any level "spans" the upstream views, matching SQL Server's `"or spans a view that specifies WITH CHECK OPTION"` wording.
DELETE never fires Msg 550 (a row leaving the view is fine).

**Errors** (all probe-confirmed verbatim against SQL Server 2025):
- **A module's `CREATE` says nothing of a view or CTE that can't be written through** — Msg 4403, 4406, 4426, 4427, the partitioned views' own and a `DELETE`'s 4405 — which waits for the module to run.
  A column list spanning two of a join's tables, and a derived table's own messages, refuse the `CREATE` (probed 2026-12-27 against SQL Server 2025).
- **Msg 4403**: INSERT / UPDATE / DELETE through a view with aggregate / DISTINCT / GROUP BY — when the write names only plain columns.
  One naming a derived column (an aggregate, an expression, or a column an underlying view derived; an INSERT without a list names them all) is Msg 4406 instead, and an unknown name Msg 207, since real binds the written columns before refusing (`View.DerivedOutputColumns`, probed 2026-09-25).
  These refusals name the view as the statement wrote it — `v` or `dbo.v`, Msg 4406 included (probed 2026-10-01 against SQL Server 2025) — and in a batch whose compile deferred the target (a `#temp` the batch creates) they end the batch as real's compile-time refusal does.
  Body of the message names the view (`"Cannot update the view or function 'dbo.v' because it contains aggregates, or a DISTINCT or GROUP BY clause, or PIVOT or UNPIVOT operator."`).
- **Msg 4426** (`View 'c' is not updatable because the definition contains a UNION operator.`): DELETE through a view or CTE whose body a `UNION` or `UNION ALL` tops, or that reads one; an UPDATE or INSERT through one is Msg 4406, every column being derived, and an unknown column Msg 207 first.
  When the union's **first** branch reads several sources, a `DELETE` is Msg 4405 instead, through a view over it, a CTE and a derived table alike — a later branch's join and a `MERGE`'s delete keep 4426 (`View.UnionLeadsWithJoin`, probed 2026-10-01 against SQL Server 2025).
  An `EXCEPT` or `INTERSECT` over a `UNION` is Msg 4406 to an UPDATE and Msg 4403 to a DELETE, as a plain `EXCEPT` is to both (probed 2026-10-01 against SQL Server 2025, MERGE taking the refusal of its actions).
  Through a view reading a stored `UNION` view, Msg 4406 names the `UNION` view bare rather than the one written (`View.UnionOwnerName`), where the `UNION` view itself and a CTE are named as written.
  A stored `UNION ALL` view each of whose branches reads one table plainly is a [partitioned view](#partitioned-views), refused by that feature's own rules when its members don't qualify; one with a filtered, joined, grouped or view-reading branch, or a member with a computed column, refuses as a plain union.
- **Msg 4405**: DELETE through a multi-source view, an INSERT whose column list doesn't name one base table's columns, and an UPDATE whose SET list spans two of them.
  Real raises the same for all three (state 1, `"View or function 'dbo.v' is not updatable because the modification affects multiple base tables."`) — a DELETE removes a whole row and so touches every base table whatever the view projects.
- **Msg 4406**: INSERT or UPDATE touched a derived projection column.
  A body reading a table value constructor or a built-in rowset function — `VALUES`, `OPENJSON`, `STRING_SPLIT`, directly or through a view, CTE or derived table — takes every column as derived, so every write through it is Msg 4406, a `DELETE` included, and an `UPDATE` of a derived table Msg 4421; a joined write naming the constructor or rowset function itself as its target refuses the same way (`ViewUpdatabilityRejection.ConstructedRows`, `FromSource.ConstructsRows`, probed 2026-10-01 against SQL Server 2025).
  An `UPDATE` of a constructor reading an `APPLY`'s left side — `UPDATE d SET id = 5 FROM u CROSS APPLY (VALUES (u.id)) d(id)` — ends the session on real, even in a branch the batch never takes, and here too.
  Per-column gate — a view with mixed direct + derived columns accepts INSERT/UPDATE on the direct columns and DELETE through it works fine.
  Msg 4405 and Msg 4406 are both raised as the **left-to-right walk of the list meets them**, so a derived target beside a single other one reports 4406 whichever order they appear in, and only a list whose earlier pair already spans two base tables reports 4405 ahead of a derived column behind it (probe-confirmed on both verbs).
- **Msg 550**: WITH CHECK OPTION violation (covers chain spans).

**OUTPUT through a view** (probed 2026-09-27 against SQL Server 2025): `INSERTED` / `DELETED` are the **view's** columns, in its order and under its names — `INSERTED.*` expands to them, a base column the view renamed or doesn't project is Msg 207, and the view's own name as a qualifier is Msg 4104.
A derived column is computed from the written row (`Simulation.ViewOutput.cs` runs each level's projection down the chain to the base row), and only when the clause names it: `OUTPUT inserted.id` succeeds where `OUTPUT inserted.q` over a `10 / a` column raises Msg 8134 and rolls the statement back.
A masked column masks as the view reads it, to the client and into an `INTO` target.
A window's column real computes again there, over the rows written: `DELETE d OUTPUT deleted.rn WHERE rn = 4` answers 1, and two rows numbered 2 and 4 come out as 1 and 2, where the `WHERE` and `SET` read the body's own numbers (`NumberWrittenRows`); `INSERTED` may not name one, Msg 404 (probed 2027-01-01 against SQL Server 2025).
A row several of a join's rows show counts once there.
A window another view, CTE or derived table under the one written computes raises `NotSupportedException`, as a `MERGE` into a joined view does for any window's column.
The base table's AFTER triggers refuse an `OUTPUT` without `INTO` (Msg 334), and the message names that **base table**, not the view.
Through a join view `INSERTED` may name only columns reading nothing but the table written — a column of the other table, or one derived from both, is **Msg 404** (`The column reference "inserted.n" is not allowed because it refers to a base table that is not being modified in this statement.`, the view's own spelling, lowercase `inserted` whatever was written), one per column and ahead of any Msg 207 the clause also raises — while `DELETED` reads each row's join as it stood, the other table's columns included.
Under an `INSTEAD OF` trigger the rows are the trigger's pseudo-table rows — see [`triggers.md`](triggers.md#instead-of-on-views).

**Catalog surface**: unchanged — `INFORMATION_SCHEMA.VIEWS.IS_UPDATABLE` stays hardcoded `'NO'` (probe-confirmed real SQL Server always reports `'NO'` here regardless of actual updatability, so the existing surface is correct).

**No-WITH-CHECK-OPTION quirk** (probe-confirmed): a filtered view without WITH CHECK OPTION accepts INSERTs that produce rows outside its WHERE, and UPDATEs that move rows out of view.
The row lands in the base; the view's WHERE only filters reads.
The simulator preserves this — `VisibilityCheck` gates UPDATE/DELETE *row selection* (which rows to mutate), not INSERT acceptance.

**Derived columns a write reads.** An `UPDATE`'s `SET` values and a write's `WHERE` read a view's derived column as the view computes it, through every level of a chain (`SingleBaseViewReader`; probed 2026-10-06 against SQL Server 2025: `UPDATE v SET o = s2` where `s2` is `s + 'x'`), an error the computation raises ending the write.
A chained view's own `WHERE` over a column the level below derives filters the write the same way, under `WITH CHECK OPTION` too; below a windowed or row-limited level the body's run picks the rows instead, which over a partitioned view is each member's run (probed 2026-10-01 and 2026-10-06: `UPDATE ww SET v = rn` through `SELECT k, v, rn FROM w WHERE c > 0`, `c` a `COUNT(*) OVER ()`).

Over a partitioned view's level deriving a column by a scalar expression the chained `WHERE` reads it off each partitioned-view row the same way (probed 2026-10-17 against SQL Server 2025: `UPDATE w2` through `SELECT k, v FROM w1 WHERE d > 10`, `d` being `v * 10`).

## A joined write through a view

A joined `UPDATE` / `DELETE` whose target is a view, CTE or derived table writes through it: the leading name aliases a FROM source reading one (`UPDATE a SET … FROM v AS a JOIN u …`, EF Core's ExecuteUpdate shape over an entity mapped onto a view; `UPDATE d SET … FROM (SELECT … FROM t) d`), names the view the clause reads (`UPDATE v SET … FROM v JOIN u …`), or names one the clause never introduced, which joins as an implicitly cross-joined source as a table target does.
An alias outranks a table of the same name, which `ExecuteJoinedUpdate` / `ExecuteJoinedDelete` hand back to this path once their FROM clause shows it.
Probed 2026-10-01 against SQL Server 2025; `Simulation.JoinedViewTarget.cs` holds both verbs, entered from `ParseUpdate` / `ParseDelete` once they have read the FROM clause ahead of the SET list or the `OUTPUT` clause (`Selection.PreParseMutationFrom`).

- **The target is the view's rows.**
  Real reads the target as the view yields it — its filter, row limit and window applied — and writes the base rows those show, each once however many partners it joins (the first one's values, as for a table), so `@@ROWCOUNT` counts base rows and the base table's triggers fire once.
  Its body reads by what the statement asks of it, as a query over the view has it read: the `WHERE`'s conjuncts on the target's own columns and the keys of a partner of few rows (`Selection.TargetTemplates`), so that `UPDATE v … FROM dbo.v v WHERE v.id = 77` over 100,000 rows seeks the one and waits for no other, where it took 110 ms to read them all and takes 0.3, as real does (measured 2026-12-29, Release; `tools/concurrency/scenarios/join-keys.txt`).
  A row limit takes no such condition, and a window one on its partition alone, though a `ROW_NUMBER()` stops at the last number the `WHERE` asks for, in the form without a FROM clause too: `WITH q AS (SELECT *, ROW_NUMBER() OVER (ORDER BY id) n FROM t WHERE status = 0) UPDATE q … WHERE n <= 3` reads the first three rows of the status.
  A single-table view or CTE stands in its slot as its body's rows, each carrying its base address (`MaterializeViewTarget` over `ViewRowsWithAddresses`), so a `TOP` view's limit and a derived column (`a.d`) read as the view reads them; a join view runs the [join-view machinery](#dml-through-a-join-view) with the statement's own FROM clause as a chain of no levels whose target source nests the view.
- **Refusals name the target as written** — the alias, or the leading name as spelled (`'v'`, `'dbo.v'`): a derived SET target is Msg 4406, a join view's SET list spanning two tables or any DELETE through it Msg 4405, an aggregate view Msg 4403.
  A derived table target takes real's own messages for the same refusals, naming the alias — **Msg 4421** for a derived column, a `UNION` body's `UPDATE` included, **4418** for an aggregate or `DISTINCT` body, **4417** for a `UNION` body's `DELETE`, **4420** for a SET list spanning a join — save a `DELETE` over a join, which stays the view's Msg 4405 (`View.IsDerivedTable`, probed 2026-10-01 against SQL Server 2025).
  Such a refusal raises while the parser still sits ahead of the FROM clause, so the statement first moves past it (`ResumePastFrom`), and the batch resumes after the statement rather than inside a derived table's body.
  A view carrying an `INSTEAD OF` trigger for the action is **Msg 414** (UPDATE) / **415** (DELETE) naming the view bare (`UPDATE is not allowed because the statement updates view "vi" which participates in a join and has an INSTEAD OF UPDATE trigger.`) when the FROM clause joins it to another source; another action's trigger leaves the write to the base table.
  A FROM clause naming the view alone, aliased or not, hands the trigger the view's rows its `WHERE` picks, as the form with no FROM clause does — `INSERTED` / `DELETED`, `@@ROWCOUNT` and `OUTPUT` alike (probed 2026-10-01 against SQL Server 2025).
- **`WITH CHECK OPTION`** judges the written row through the view (Msg 550), a view joined to itself included.
- **`OUTPUT`** reads the view's columns as the forms without a FROM clause do — through a join view `INSERTED` refusing the other table's columns (Msg 404) and `DELETED` reading the row's join — and the statement's other sources through their qualifiers, as a table target's does (see [`dml.md`](dml.md#update--delete)); the base table's triggers refuse it to the client with Msg 334 naming that table.
  The alias form's `OUTPUT`, written ahead of the FROM clause naming its target, binds once that clause is read, a table target's included, whose Msg 334 names the alias.

## Writes through a CTE or derived table

A CTE target is the unstored view `Simulation.CteDmlView` builds from the CTE's body with the analysis `CREATE VIEW` runs, cached on its `CteBinding`, so every rule above applies to it — a body over a join writes the one table its columns land in, a body over another CTE descends into that one, and a source reading a CTE reads it through the same view (`FromSource.UpdatableView`).
A stored view whose body is a CTE passes writes through the same way.
See [`ctes.md`](ctes.md#dml-through-a-cte).

A derived table is the same unstored view over its body (`DerivedTableDmlView`, cached on the source's `DerivedTableBinding`), so a view, CTE or join view reading one writes through it to the table it reads, its filter and row limit applied, and a joined write may name one as its target (probed 2026-10-01 against SQL Server 2025).

An `APPLY`'s correlated body is a derived table only to a joined write naming it as its target (`DerivedTableBinding.Correlated`, `FromSource.WriteTargetView`), which real writes through to the table it reads, each base row once, a row-limited body's `TOP` picking per left row (probed 2026-10-01 against SQL Server 2025).
Its rows depend on the left row, so they can't be read once up front: the walk installs `Selection.AddressCarryingWalk` as the row-address probe, so the body records each row it yields against its base address as the join runs it, and a row another session's write changed is judged again by running the whole join (`CorrelatedQualifyingTuple`).
Its `WHERE` reads the left side, so the analysis reads no visibility check off it (`View.IsCorrelated`).
**Not modeled yet**: a joined `UPDATE` through a correlated body reading several sources (`cross apply (select c.k, c.v from c join d on … where c.k = outer.k) x`) raises `NotSupportedException`, where real writes the one table the `SET` list lands in (probed 2026-10-07 against SQL Server 2025); the join-view level stack re-parses a body with no outer row to correlate against.

A view, CTE or derived table whose single source is a view carrying an `INSTEAD OF` trigger for the action hands that trigger the view's rows it shows — its filter applied, the statement's `WHERE`, `SET` and `INSERT` column list naming its columns — as a write naming the triggered view would, for the joined form naming it alone and the forms with no `FROM` clause; a derived column it adds is Msg 4406 (4421 for a derived table), and nothing reaches the base table (`InsteadOfLevelView`, probed 2026-10-01 against SQL Server 2025 for `UPDATE`, `DELETE` and `INSERT`).
The triggered view need not be updatable itself: `View.SourceView` is the way down to it.
Further levels over that one are looked through too, every filter on the way applied and a derived column refused naming the level the statement wrote (probed 2026-10-06 against SQL Server 2025, two stored views over the triggered one and a CTE over one).

## DML through a join view

A view whose body reads several sources is `BaseTable`-less and carries `ViewUpdatabilityRejection.MultipleSources`, but real accepts a write through it as long as the columns it names **land entirely in one base table** — an UPDATE's SET list or an INSERT's column list, which is all the view's columns when it has none or says `DEFAULT VALUES` (probed 2026-12-28 against SQL Server 2025).
The restriction is on the write targets, not on what the WHERE reads.
A **single-source view reading such a view** carries the same pair, so the shape composes to any depth: `AnalyzeViewUpdatability` propagates `MultipleSources` + `IsJoinUpdatable` up the chain and the write walks the levels at the statement.
DELETE stays Msg 4405 whatever it touches, which is what real does — it removes a whole row and so reaches every base table.
Probed against SQL Server 2025 (17.0.4065.4).

`ParseUpdate` routes to `ExecuteJoinViewUpdate` in `Simulation.Update.JoinView.cs`, `ProcessViewInsert` to `ProcessJoinViewInsert`; the level machinery both share is `Simulation.JoinViewDml.cs`.

**The level stack** is `JoinViewChain`: index 0 is the multi-source view, each higher index a single-source view reading the one below, and the last is the view the statement named (whose name every error reports).
Each level's body is **re-parsed at the statement** (`Simulation.ParseViewBodyPlan`, the propagating twin of the cursor-planning `TryParseViewBodyPlan`) rather than captured at CREATE, because the profile carries live `FromSource` row enumerators — the same reason the read path re-parses per reference.
`ViewUpdatabilityProfile` therefore holds `Sources` / `Joins` alongside the projections and excluders.

**Chained resolvers, not a flattened source set.** `BuildChainResolvers` returns one resolver per level, each answering a name written against its own level's output columns by evaluating that column's projection in the level below's context; the bottom level's projections read the join tuple directly.
That keeps every level's expressions in the names they were written with — no rewriting — and gives each level's WHERE excluders their own runtime context.

**Binding the write targets.** `DescendToBaseColumn` resolves a column name one level at a time: output ordinal → that ordinal's projection → the name it references at the level below, until the bottom, where `FindSourceColumn` names the `(source, column)`.
A level whose projection isn't a direct column reference is Msg 4406 naming the statement's view; targets landing in more than one source are Msg 4405; the winning source is the target, and its `FromSource.BackingTable` is the heap the statement writes (a target source that is itself a view or a derived table stays Msg 4405).
Both are raised as the left-to-right walk of the list meets them.
Identity / computed / rowversion / GENERATED ALWAYS UPDATE targets report exactly as they do on a direct UPDATE (`RejectUnmodifiableSetTarget`).

**INSERT reads its column list twice.** `ProcessHeapInsert` needs its target table before it parses the list, and the list is what names the target — so `ProcessJoinViewInsert` scans the names off a `ParserContext` checkpoint, descends each, and hands the resolved base columns back through `JoinViewInsertPlan` for the rewound parse to replay.
The UPDATE path needs no such scan: its SET list has already parsed by the time it routes.
Everything downstream of the target is the ordinary heap insert — defaults fire for the untargeted columns, the base table's IDENTITY allocates and `SCOPE_IDENTITY` reports it (`SET IDENTITY_INSERT` names the **base table**; real answers Msg 8105 for the view name), and a NOT NULL column the list omits reports the base table's own Msg 515.
No column list at all — including `DEFAULT VALUES` — has nothing to route on and is Msg 4405, as on real.

**UPDATE execution** mirrors the alias-form joined UPDATE — join tuples, a target read that records each row's address, dedupe by `(page, slot)`, and the same narrowing and reorder, by the view's filters rebound onto its sources (see [`dml.md`](dml.md#joined-row-sources)) — with two view-shaped differences:

- The statement's WHERE and SET expressions name the top level's **output** columns, so each resolves by evaluating that column's projection down the chain against the current tuple.
  That makes a **derived output column readable in the WHERE** even though writing one is Msg 4406, matching real — at any level.
- Every level's own WHERE gates which tuples are candidates, the way the composed `VisibilityCheck` does on the single-base path.

Dedupe is what makes a base row appearing in several join tuples take the SET **once**: a 1-side row joined to three rows advances by one increment and reports `@@ROWCOUNT` 1 (probe-confirmed).
When the SET reads the many side, the tuple it lands on is undefined in real and the first one here — the walk's order, the same rule the alias-form joined UPDATE follows.
Through an outer-join view the preserved side is writable on a NULL-extended row while the nullable side has nothing to write and the statement affects zero rows rather than raising (probe-confirmed).

**A join that limits or numbers its rows** writes the rows its body yields alone, each base row once: `WITH d AS (SELECT TOP (1) j.id, j.v FROM job j JOIN queue q ON … ORDER BY j.due) UPDATE d SET v = 1` writes one row, as does one over a `TOP` a source of the join holds (probed 2027-01-01 against SQL Server 2025).
Walking the join can't tell which those are, so once the `SET` list has named the table, the view stands for one over that table alone (`LimitedJoinTarget`, `View.WritingOnly`) and takes the single-table path: its body runs once carrying the address of the written source's row (`BatchContext.WritesThrough`), and the other tables' columns are what its rows hold.
A `DELETE` goes the same way through a join reading one table beside sources that build their rows, `VALUES` or a `SELECT` without a `FROM`, as a CTE computing with `CROSS APPLY (VALUES (LOWER(t.name))) x(k)` does (`LoneTableTarget`; probed 2027-01-01); over two tables it is Msg 4405.

**WITH CHECK OPTION** covers the body's WHERE *and* the join at every level that carries one: the written row must find a join partner and pass every WHERE from the bottom up through that level.
`ChainRowRemainsVisible` re-runs the join with the target source narrowed to the one written row, so a row that changed which partner it matches is judged on its new partner — real accepts exactly that, and refuses a value that leaves the WHERE or a join key that matches nothing (all three probe-confirmed, on INSERT as on UPDATE).
Only the **highest** CHECK OPTION level is evaluated, since visibility there implies visibility at every level below.
The probe row is encoded with no LOB store, which keeps every value inline and allocates no off-row chain for a row that may never be written; its ceiling is the encoder's 65535-byte var-offset cap.

**A join view over a join view flattens.**
A bottom source that is itself a join view nests its own `JoinViewChain` (`JoinViewChain.Nested`), and `DescendToBaseColumn` carries a written column down through it, so a target is a **path** of source indexes, outermost chain first.
The write runs over the outer chain's tuples with each nested view's slot replaced by that view's rows, computed from its own tuples and recorded against them (`SourcesAlongPath`), which is how an outer tuple leads back to the base row's `(page, slot)`; a base row several outer tuples show still takes the SET once.
`WITH CHECK OPTION` re-runs the outermost chain carrying one with the written row standing in at the bottom, so an inner view's filter judges it.
Targets on two paths are Msg 4405, and DELETE stays Msg 4405 (all probed 2026-09-27 against SQL Server 2025).
A bottom source that is a **single-table view** — or a derived table, read as its unstored view (probed 2026-10-01 for UPDATE, INSERT and MERGE) — takes the same path as a degenerate nested chain — one source, no joins (`ReadsThroughChain`, `BuildJoinViewChain(…, nested: true)`) — so a write reaches the view's table, a derived column of that view is Msg 4406, and its `WHERE` gates the rows (probed 2026-09-30 for UPDATE, INSERT and MERGE).
The DML errors name the view as written, qualified or not (probed 2026-09-30).

A source that is a view with an `INSTEAD OF` trigger, or reads one, ends the descent whatever that view's shape (`InsteadOfViewAt`): an INSERT of its columns goes to the trigger, and an UPDATE of them is Msg 414 naming the triggered view (probed 2026-12-28 against SQL Server 2025).

**A broken ownership chain is checked per base table**: every base table whose owner isn't the view's is checked for SELECT on the columns the statement reads of it — its join and filter columns and whatever the `WHERE` and `SET` values reach through the view — and the written one for UPDATE on the columns assigned, both column-grain; an INSERT checks only its INSERT on the written table (probed 2026-09-27 against SQL Server 2025) → [`permissions.md`](permissions.md#ownership).

**Positioned DML follows for free.** `WHERE CURRENT OF` through a join-view cursor binds via the identity slot the cursor stamped with that view, so a single-base positioned UPDATE writes through, a SET list spanning both base tables is Msg 4405, a positioned DELETE is Msg 4405, and naming the base table under the view is Msg 16933 — see [`cursors.md`](cursors.md#where-current-of).

**MERGE** into a join view matches and acts on the **view's own rows**, the way a MERGE into a view with INSTEAD OF triggers does, and then carries each action to the base row that view row shows (`Simulation.Merge.JoinView.cs`); the written table's rows are read under a U it keeps until it has written (see [`locking.md`](locking.md#a-writers-target-read)).
Every action must land in one base table — the `UPDATE SET` targets and the `INSERT` column list, bound left to right across the `WHEN` clauses as the UPDATE path binds its SET list, a split across two being Msg 4405 and a derived target Msg 4406, both naming the view as written.
An `INSERT` with no column list, or `DEFAULT VALUES`, is of all the view's columns.
A `DELETE` removes the row from the table the other actions write, or with no other action from the **first table in the bottom view's `FROM`** (probed 2026-09-27 and 2026-09-28 against SQL Server 2025).

`PlanJoinViewMerge` settles the table and `LoadJoinViewMergeRows` fills the view-shaped target from the chain's own join tuples, recording against each row the written table's `(page, slot)` — or none, for a row NULL-extended on that side.
`CommitJoinViewMerge` then builds the base table's own action lists and commits them as a MERGE into that table would, so its constraints, foreign keys, identity, change tracking and AFTER triggers all apply.
The rules the translation adds, each probed 2026-09-28:

- A base row two view rows show takes one `DELETE` but not two `UPDATE`s: the second is **Msg 8672**, even when it writes the same value, and `@@ROWCOUNT` counts base rows.
  Msg 8672 ends the batch and rolls the transaction back as under `XACT_ABORT`, on a table target as much as a view.
- An `UPDATE` landing on a row an outer join NULL-extended is real's **Msg 8705** (`A DML statement encountered a missing entry in index ID 1 of table ID …`), and nothing is written.
- `WITH CHECK OPTION` judges the written row through the join, as the UPDATE path does.
- `OUTPUT` reads the view's rows: `DELETED` the whole row as it stood, `INSERTED` only the columns reading the written table (Msg 404 per column otherwise), with its identity and computed values read back from the row written and a derived column computed from it (probed 2026-09-30); the written table's triggers refuse an `OUTPUT` without `INTO` with Msg 334 naming that table.

**Not modeled yet**:
- `OUTPUT` through a join view whose written table sits under a **nested join view** raises `NotSupportedException`, for UPDATE, INSERT and MERGE alike.
  Under a single-table view source it ships: `INSERTED` computes that view's row from the written one, a derived column included, and `DELETED` reads the row's own join tuple (probed 2026-09-30 against SQL Server 2025).
- The broken-chain check gathers only the outermost chain's own base tables, and real reports the SELECT and the write denials together where the simulator raises the first.
- `WITH CHECK OPTION` over a join of the written table with itself is judged against the table as it was: `INSERT` through `SELECT d.id, d.k FROM a x JOIN a d ON d.id = x.id … WITH CHECK OPTION` is Msg 550 where real, which judges the rows once all are written, inserts it (probed 2026-12-30 against SQL Server 2025).
- A write through a view that left-joins a partitioned view is Msg 4405, where real writes the table beside it (probed 2026-12-30).
- A `CHECK OPTION` view over an `OUTER APPLY (SELECT TOP 1 …)` takes writes real refuses with Msg 4427 (probed 2026-12-30).

## Partitioned views

A stored `UNION ALL` view each of whose branches reads one base table with no filter, row limit, window, `DISTINCT`, grouping or join is a partitioned view (`View.PartitionedBase`, settled at `CREATE VIEW` from the body's `Selection.UnionAllBranches`); `INSERT`, `UPDATE` and `DELETE` through it route to the members by the CHECK constraints on a partitioning column, as do a view, CTE or derived table over it, whose filter picks the rows (probed 2026-10-01 against SQL Server 2025).
`Simulation.PartitionedView.cs` holds it.
A member is a table in any database of the simulation, or a linked server's table read by its four-part name, which makes the view a distributed partitioned view (see below).
There is no catalog surface: real exposes no `OBJECTPROPERTY` for it.

**Whether the members qualify** is settled at every write, since their keys and constraints may have changed, in real's order — each refusal names the view `db.schema.view` and a member `[db].[schema].[table]`:

- One table read by two members is Msg 4442; a member projecting one column twice Msg 4443, naming the first such member's column but the **last** member's table, as real does.
- A member without a primary key is Msg 4440; a key column the union carries converted (a member's type differs from the union's, a string's or binary's length aside) or not at all Msg 4444; keys in other view columns than the first member's Msg 4445.
- The partitioning column is the first view column that every member carries as itself and whose trusted, enabled CHECK constraints over that column alone keep the members' values — NULL included — apart, read through `ValueDomain` with real's partitioned-view reading: `NOT`, `<>`, `NOT BETWEEN` and `NOT IN` over an exact shape are the complement, and an integer bounded by a fraction (`k < 10.5`) rounds.
  `LIKE`, a function of the column, a CHECK over two columns or a disabled / untrusted / `NOT FOR REPLICATION` one constrain nothing.
  Real reads each constraint alone, never several's intersection: two members are apart when one constraint of each keeps them so, and `k < 12` beside `k NOT BETWEEN 10 AND 11` partitions nothing from a `10 … 19` member (probed 2026-10-01 against SQL Server 2025).
  None is Msg 4436 state 12, and one found outside the primary keys state 13.
- A member column converted to the type it already has — `CAST(v AS int)` or `CONVERT(int, v)` over an `int` column — is the column itself to a write, though a key column so written still fails the key check (Msg 4444, probed 2026-10-01).

**What the write may do** comes after (`RefusePartitionedWrite`): a written column the union derives is Msg 271 (state 3 on `INSERT`, 2 on `UPDATE`); a member column the view doesn't deliver Msg 4438 (state 17 / 16 / 14 / 18 for an `INSERT`, an `UPDATE`, an `UPDATE` of the partitioning column and a `DELETE`); a member's identity column refuses an `INSERT` (4433), a member's `rowversion` column an `INSERT` or `UPDATE` (4431), and a member's `INSTEAD OF` trigger every write (4434).
An `UPDATE` of the partitioning column may move a row to another member, which inserts the row whole: every column must then be one the union doesn't derive (Msg 271, checked after 4438), and it is refused by a member's identity (4450), a cascading key referencing a member (4452), a member's DML trigger (4453) and member column types that differ (4454 for the partitioning column, 4456 for another; an `INSERT` takes 4454 too).
Ahead of all of it: `OUTPUT` is Msg 489, `TOP` Msg 417, a `DEFAULT` (or `DEFAULT VALUES`) Msg 4449, a statement reading a member table — in its source, `WHERE`, `SET` values or another `FROM` source, the view itself counting as its first member — Msg 4439, and a `MERGE` target Msg 5317.
An `INSERT` naming fewer than every column is Msg 4448, after the members' checks.

**Routing**: each row goes to the first member, in the union's order, whose **first-created** constraint over the partitioning column admits its partitioning value — the others meet it there, so with `k >= 0` created ahead of `k < 10` a `12` lands in that member and fails the second with Msg 547 (probed 2026-10-01 against SQL Server 2025); a row none admits, NULL included, is **Msg 4457**, which ends the batch with an open transaction left standing and is raised only after the members' own writes, whose errors (a duplicate key) come first whatever the row order.
An `UPDATE` deletes every row it moves out of its member first, then updates the rows staying put, then inserts the moved rows into their new members, so rows trading members pass; a moved row's constraint refusals name the `UPDATE`.
The members are written last to first, which is the order their triggers fire in, each only for its own rows, and `@@ROWCOUNT` counts the view's rows.
`WITH CHECK OPTION` on a view over the partitioned view isn't enforced, as on real.

**A level over the partitioned view that limits its rows, projects a window or derives a column** shows each member's rows as its body yields them for that member alone, which is how real evaluates it (probed 2026-10-01 against SQL Server 2025): a `TOP` picks each member's own rows (`UPDATE` through `SELECT TOP 1 … ORDER BY v DESC` over two members writes two rows), and a window numbers and frames each member's rows apart, in the order the member reads them, its `ORDER BY` ignored — `ROW_NUMBER()` counts in key order, `RANK()` is 1 everywhere, `COUNT(*) OVER ()` is the member's count, while `PARTITION BY` keeps its meaning.
The walk runs the level's body once per member with `BatchContext.PartitionedMemberRun` set, under which the partitioned view's reference yields only that member's branch (`InvokeViewCore`) and the window engine gives every row the first row's order keys; a derived column the statement reads is the level's own value.

**A positioned write** never passes: a cursor reading a partitioned view is a `Snapshot | Read Only` cursor, so naming a level over it is Msg 16929 and naming another table Msg 16933, each followed by Msg 3621.
Naming the partitioned view itself while the cursor reads it — directly, through a view, a derived table or a join, opened or not — ends the session on real (Msg 596 then the severity-20 Msg 0, its transaction rolled back, probed 2026-10-01 against SQL Server 2025), and here too (`Cursor.PartitionedViewsRead`).

**`BULK INSERT`** into a partitioned view or a view over one is Msg 4437 state 4 naming the partitioned view, once its members qualify; real settles it while the batch compiles when the file can be read, so an untaken branch holding it ends the batch, and a missing file is Msg 4860 first (probed 2026-10-01).
A login without `CONTROL SERVER` meets the load's run-time refusals instead, its file unopened — a rule of the simulator's own.
Into a union that is no partitioned view the load meets the refusal an `INSERT` naming every column does — Msg 4406, naming the view as written.

Real's session-ending answer sends nothing ahead of its Msg 596, so the DONE of the statement before it, which real holds until the next token, goes down unsent — the row count a client was owed included (probed 2026-10-06 against SQL Server 2025); the TDS endpoint takes that DONE back (`TdsSession.TakeBackDoneAheadOfKill`).

**A distributed partitioned view** — a member on a linked server (`FromSource.RemoteTable`) — reads as any union does and is checked as a local one is, a remote member named `[server].[db].[schema].[table]` in its refusals, and every write through it, or through a level over it, then ends in the refusal of the distributed transaction its members need, whether or not one is open and whichever members its rows would reach (`RefuseDistributedPartitionedWrite`): over a loopback that is Msg 3910 at line 1, ending the batch (probed 2026-10-17 against SQL Server 2025, ahead of routing, so a row no member admits is Msg 3910 too).
Over a remote server the refusal is the one a remote write's enlistment meets, Msg 7391 after the provider's Msg 7412 — the remote-write refusal ([`linked-servers.md`](linked-servers.md)), not probed for a partitioned view; out of the box no coordinator accepts the transaction, so no write through one commits.

## Stored procedures
`CREATE [OR ALTER] PROCEDURE schema.name [(@p type [= default] [OUTPUT], ...)] [WITH options] AS body` lives in `Schema.Procedures`.
Body source captured from `AS` to end-of-batch (BEGIN/END is optional — probe-confirmed), re-tokenized per call inside a child `BatchContext` with parameters seeded as variables and a `ProcFrame` carrying the return-code slot.
EXEC's result sets propagate to the outer caller (distinct from scalar UDFs, which discard).
Same 32-level recursion cap (Msg 217) shared with UDFs / views via `SimulatedDbConnection.NestingLevel`.
Probed against SQL Server 2025.
A temporary procedure (`#p` / `##p`) lives in `tempdb` and binds in the database it was created in — see [`temp-tables.md`](temp-tables.md#temporary-procedures-p-and-p).

**Grammar**:
- **Body capture**: from the first token after `AS` to end-of-batch, with empty bodies legal (`CREATE PROC p AS` with nothing after `AS` succeeds — probe-confirmed; the per-call invocation short-circuits when `BodyText` is empty so the parser doesn't reject empty `CommandText`).
  Separately, the handlers also capture the *full* original statement text into `SchemaObject.DefinitionText` (verb normalized to `CREATE`) for `OBJECT_DEFINITION` / `sys.sql_modules` / `INFORMATION_SCHEMA.ROUTINES.ROUTINE_DEFINITION` — see [`catalog-views.md`](catalog-views.md).
- **Parens around parameter list optional**: `CREATE PROC p (@x int)` and `CREATE PROC p @x int` are equivalent.
- **WITH options**: `EXECUTE AS CALLER|SELF|OWNER|'name'` is applied as an impersonation frame at invocation, a `'name'` no user of the database carries being Msg 15151 at `CREATE` (probed 2026-10-02); `RECOMPILE` and `FOR REPLICATION` parse and are ignored — see [The `WITH` option clause](#the-with-option-clause) for what the clause refuses.
- **`NATIVE_COMPILATION`** requires a `BEGIN ATOMIC WITH (…)` body, which runs as one transaction or savepoint and reaches only memory-optimized tables — see [`memory-optimized.md`](memory-optimized.md#natively-compiled-modules).
  Anywhere else the block is refused as real refuses it (probed 2026-09-25): a procedure, function or trigger body without it is Msg 10782 as the module binds at `CREATE`, and a batch or dynamic-SQL string is Msg 102 at `ATOMIC`.
- **`CREATE OR ALTER`** is an upsert: creates when missing, replaces when present — see [Replacing a module](#replacing-a-module--alter--create-or-alter) for what the replacement preserves.
- **Bare `CREATE PROC` on existing name** raises **Msg 2714** (same factory as duplicate CREATE TABLE).
- **Bare `ALTER PROC` on missing name** raises **Msg 208** (NOT Msg 3701 — distinct from DROP); on a name another object kind holds, **Msg 2010**.
- **`DROP PROCEDURE [IF EXISTS] schema.name[, name...]`**: comma-list form; missing target → **Msg 3701** with `"Cannot drop the procedure 'X', …"` wording variant (`CannotDropProcedureDoesNotExist` factory).
- **Msg 111 batch-first rule** is enforced under the merged `'CREATE/ALTER PROCEDURE'` label, state 1 (same stance as UDFs / views / triggers / schemas).

**EXEC statement grammar** (`Simulation.Exec.cs`):
- **`EXEC [@rc =] target [args]`** where `target` is a procedure name (or `( <string-expr> )` for dynamic SQL).
  The optional `[@rc = ]` between EXEC and the proc name captures the return code into a caller variable — probe-confirmed position (NOT `@rc = EXEC ...` at statement start).
- **Argument forms**: positional / named (`@p = value`) / mixed positional-then-named.
  Once any named arg appears, every following arg must also be named (Msg 119).
  Each argument value must be a literal (numeric / string / NULL), a **bare identifier** (unquoted or bracketed — a legacy T-SQL form SQL Server treats as an `nvarchar` constant of the identifier's verbatim, case-preserved text, probed 2026-10-06; how Alembic / SSMS pass `sp_rename`'s new-name argument, `EXEC sp_rename 'books.title', headline, 'COLUMN'`), an `@variable` (with optional `OUTPUT`/`OUT` suffix), or the `DEFAULT` keyword — probe-confirmed: arithmetic expressions like `EXEC p @x - 1` raise Msg 102 at parse.
- **Unqualified names work**: `EXEC p1` resolves to `dbo.p1` (probe-confirmed; matches view-routing relaxation).
- **EXEC missing proc** → **Msg 2812** (`"Could not find stored procedure 'X'."`) — distinct error from Msg 208 / 3701; State 62 verbatim.
  A module body calling one is still created, and its `CREATE` sends an informational **Msg 2007** per call (`The module 'p' depends on the missing object 'x'. …`) at the `CREATE`'s line, untaken branches included — not for a `#` procedure, a synonym, the module itself (`BatchContext.MissingProcedureReferences`, probed 2026-10-02 against SQL Server 2025) or a name a variable holds (`EXEC @proc …`, probed 2026-10-16).
- **A database that doesn't exist** in the name is **Msg 911** state 4 as the call runs, for a system procedure too, ending the batch and its transaction as under `XACT_ABORT` (probed 2026-12-30 against SQL Server 2025).
- **EXEC in expression position** (`SELECT EXEC p`) → Msg 156 via the standard non-statement-start path.

**Error matrix at EXEC**:
- The argument count is judged first: any argument to a procedure declaring no parameters is **Msg 8146** state 2, and more arguments than parameters **Msg 8144** (`"Procedure or function X has too many arguments specified."`), named ones included (probed 2026-09-25 against SQL Server 2025).
- **Msg 201** (`"Procedure or function 'X' expects parameter '@Y', which was not supplied."`) for a missing required parameter (no default), state 4, judged over every name the call supplies however often.
- Then each argument binds in the order written, at line 0 under the procedure: a second argument for a parameter — named, or naming one a positional argument took — is **Msg 8143** (`"Parameter '@X' was supplied multiple times."`, the first spelling), an `OUTPUT` the parameter doesn't declare **Msg 8162**, a value that won't assign or convert **Msg 206** / **8114**; an unknown name stops the repeated-name check and is **Msg 8145** once the walk ends.
  So a repeated name to a one-parameter procedure is the count's Msg 8144, `@a = 1, @a = 'x'` is Msg 8143 where `@a = 'x', @a = 1` is Msg 8114, and `@z = 1, @a = 1, @a = 2` is Msg 8145 (probed 2026-10-06 against SQL Server 2025).
  Each is the `EXEC`'s own run-time error, though an argument's Msg 206 or 257 is a number real otherwise raises only compiling a statement: a `TRY` around the call catches it, and uncaught it ends the statement but not the batch (probed 2026-10-26 against SQL Server 2025).
  An `EXEC` of a scalar function raises them the same way, under the function.
  What they leave goes by whether the module has a plan (probed 2026-12-30 against SQL Server 2025): without one `@@ROWCOUNT` keeps the value it had, while with one, compiled under the session's own options and still in the cache, it is 0, Msg 8114 and 8146 carry state 1, and Msg 8144 ends the batch and its transaction as under `XACT_ABORT`.
- **Msg 119** (mixing named-then-positional) — verbatim wording probe-confirmed; its parameter number counts `sp_executesql`'s statement and declaration arguments.
- `sp_executesql`'s values are constants as an `EXEC` argument's are — a literal, a negated number, a bare identifier read as a string, an `@@` function — but a leading `+` is Msg 102, and `OUTPUT` after a constant (an `@@` function included, for any procedure) is **Msg 179** (probed 2026-10-16 against SQL Server 2025).
- `sp_executesql` refuses a declaration naming a parameter twice (**Msg 134**) or declaring one `NOT NULL` (**Msg 11555**) (probed 2026-10-04 against SQL Server 2025).
- A syntax error in `sp_executesql`'s declarations (`N'a int'`, `N'@a int +'`) still compiles the statement, against the parameters a comma completed before the error, so its Msg 137 for `@a` follows the Msg 102; the statement never runs, a `CATCH` reads the Msg 102 and `@@ERROR` and `EXEC @rc =`'s status the last error — a declaration or argument error is the status in general (probed 2026-10-06 against SQL Server 2025).
- **Msg 8114** state 5 for an argument that won't convert names a written number with a decimal point or past `int`'s range as `numeric`, the type real gives the literal (probed 2026-10-04 against SQL Server 2025).
- `VARYING` straight after a scalar parameter's type — a procedure's or a function's — is Msg 102 near `'varying'` in lower case; after a default it is Msg 156 at the keyword (probed 2026-10-06 against SQL Server 2025).
- **Msg 8162** state 2, at line 0 under the procedure, for a variable passed `OUTPUT` to a parameter not declared `OUTPUT`, and the procedure doesn't run; **Msg 179** for a constant passed `OUTPUT`, as the batch compiles — for `sp_executesql`'s arguments too (probed 2026-10-02).
  An `OUTPUT` argument's variable must take the parameter's type implicitly too, or the call is Msg 257 or 206 and the body never runs — `sp_executesql`'s as a procedure's (compared 2026-12-30 with SQL Server 2025).

**OUTPUT parameters**:
- Procedure parameters declared with `OUTPUT` / `OUT` get `ProcedureParameter.IsOutput = true`; the EXEC argument's optional `OUTPUT` keyword binds the caller's `@variable` slot (captured live, not by value) into `ProcArgument.OutputSlot`.
- At proc exit, OUTPUT-declared params whose call-site also passed OUTPUT copy the child batch's final variable value back to the caller's slot.
  **Probe-confirmed quirks**:
  - Caller that omits `OUTPUT` on an OUTPUT-declared parameter: writeback is suppressed (caller's variable retains its pre-EXEC value).
  - A body that runs on past a statement error writes back as usual; one an error ends — into the caller's `CATCH`, or by `THROW` — writes nothing back, and the caller's variable keeps its pre-`EXEC` value (probed 2026-09-24).
  - A value the caller's variable can't hold is **Msg 8114** state 2 at line 0 under the procedure, and ends the batch (probed 2026-10-02).
- For `CommandType.StoredProcedure` callers (`SimulatedDbCommand.CommandType = StoredProcedure`), parameters with `ParameterDirection.Output` / `InputOutput` writeback to `DbParameter.Value` at end-of-call; `ParameterDirection.ReturnValue` captures the proc's return code (default 0).

**RETURN semantics**:
- Bare `RETURN` exits the procedure early; subsequent statements in the body don't execute (propagates through `IF` / `BEGIN…END` / `WHILE` via `BatchContext.ReturnSignaled`, same plumbing as bare-batch RETURN).
- `RETURN <expr>` evaluates the expression, coerces to `int`, lands in `ProcFrame.ReturnCode`.
  **Probe-confirmed: `RETURN NULL` yields 0 in the caller's `@rc`**, and sends Msg 282 saying so — NULL coerces to 0 in this slot specifically (NOT propagated as `DBNull`), distinct from how NULL flows through other expression contexts.
- `RETURN 'abc'` (non-coercible string) raises **Msg 245** at the proc body's RETURN statement.
  A value that fails with an error ending only its statement — `RETURN 1 / 0`, a value past `int` — returns NULL, so Msg 282 follows the error and the status is 0 (`SimulatedSqlException.FollowingMessage`, probed 2026-10-02), but under `XACT_ABORT` it ends the batch (probed 2026-12-30).
- A status the caller's `@rc` can't hold (`tinyint` for `RETURN 500`) is **Msg 8114** state 3 at line 0 under the procedure, the variable kept, and the batch runs on, `XACT_ABORT` or not; a `TRY` neither catches it nor lets it be sent (probed 2026-10-02 and 2026-12-30).
- A body that ends without a `RETURN` value, a bare `RETURN` included, returns 0 — or, when its own statements raised an error, `10 - severity` for the most severe of them: −6 after a severity-16 error, −1 after severity 11 (`ProcFrame.StatusWithoutReturnValue`, probed 2026-09-24 against SQL Server 2025).
  An error counts even when the body's own `TRY` caught it, and doesn't when a procedure or dynamic SQL the body called raised it — nor does the Msg 2812 of a call to a procedure that doesn't exist (probed 2026-10-02); a `RETURN` value set after the error wins.
  A body an error ends assigns the caller's `@rc` nothing.
- Value-form RETURN is also legal inside scalar UDF bodies (existing); the parse-time check accepts either `BatchContext.UdfFrame` or `BatchContext.ProcFrame` being non-null.

**Numbered procedures** (probed 2026-09-26 against SQL Server 2025): `CREATE PROCEDURE p;N` (N from 2 to 32767, else Msg 1005 carrying the number's line) adds member N to the group whose number 1 is `p`, and `EXEC p;N` runs it — the `;` there is never a statement separator, since no statement opens with a number.
A member lives on its group (`Procedure.Numbered`), shares its name and object id, and reports as it (`ERROR_PROCEDURE`, `@@PROCID`, Msg 201).
Creating one needs number 1 (Msg 2730, severity 11) and a free number (Msg 2004), and altering one needs it to exist (Msg 208 state 7); `ALTER PROCEDURE p` keeps the members, `sp_rename` carries them, and `DROP PROCEDURE p` drops the whole group, a member alone being a syntax error at its `;`.
`sys.procedures`, `sys.parameters`, `sys.sql_modules` and `OBJECT_DEFINITION` see only number 1; the members list in `sys.numbered_procedures` / `sys.numbered_procedure_parameters` and in `sp_stored_procedures` as `p;N`, and `sp_helptext p` runs on through their text.
Every error a `CREATE PROCEDURE` raises names the procedure, and a repeated parameter name is Msg 134, as in a function's list.

**Multi-result-set forwarding**: a procedure body's `SELECT` statements yield result sets through the outer caller's iterator (`ExecuteReader().NextResult()` walks them).
Unlike UDF bodies, the proc invocation iterates `DispatchStatementsUntil` and yields each outcome.
Output parameter values populate AFTER reader close — probe-confirmed: real SQL Server holds OUTPUT param values until the response stream's done message, which `SimulatedDbDataReader` mirrors via the standard ADO.NET timing.

**Recursion**: each proc call increments `SimulatedDbConnection.NestingLevel`; entering a body at the cap raises Msg 217 (verbatim same wording as scalar UDFs / views), which acts as under `XACT_ABORT`: uncaught it ends the batch and rolls the transaction back, caught it dooms it (probed 2026-10-02).
`@@NESTLEVEL` reads the counter as int; an `EXEC ('…')` batch is one level below its caller and an `sp_executesql` one two, the procedure counting as one (probed 2026-10-02).

**`@@PROCID`**: the `object_id` of the procedure, scalar or multi-statement function, or trigger whose body is running (`BatchContext.ModuleObjectId`) — so `OBJECT_NAME(@@PROCID)` names each of the four and reads NULL in an inline function, whose body runs inside its caller's statement (probed 2026-09-28 against SQL Server 2025).
Outside a module it is the batch's ad hoc object id, the one its `sql_handle` carries: a hash of the batch text below 2^30, equal for equal texts in any database, a dynamic batch's its own text's (probed 2026-10-06).
**Divergence**: real's hash function isn't recovered, so the value is a stand-in of the same shape whose digits differ (`BuiltInResources.AdHocObjectIdOf`).
None of CRC-32, Adler-32, FNV-1 / 1a, djb2, sdbm, Jenkins' one-at-a-time or Murmur3 over the text's UTF-16 or ANSI bytes fits, nor a polynomial hash modulo 2^32, 2^31 − 1 or 1,000,000,007, and the value isn't linear over GF(2); varying a batch's last character moves it by ±314,159,269 modulo 1,000,000,007 within runs of four code points that XOR patterns reorder, which points at a hash mixing XOR with that multiplier and modulus (probed 2026-10-17 against SQL Server 2025).
Used by tooling that introspects the calling proc from inside its own body (e.g. logging procs that record their own `OBJECT_NAME(@@procid)`).

**A procedure ending in `RETURN`** leaves its caller's `@@ROWCOUNT` at what the `RETURN` counted: one row when it carries a status (`RETURN 0`, `RETURN @x`, `RETURN (SELECT …)`), none when bare, and the last statement's count when the body runs off its end (probed 2026-09-28 against SQL Server 2025).

**A module reached through a three-part name** binds and runs in its own database — see [`schemas.md`](schemas.md#modules-reached-through-a-three-part-name).

**`CommandType.StoredProcedure` entrypoint**: `SimulatedDbCommand.CommandType` accepts `StoredProcedure`; on execute, `CreateResultSetsForCommand` short-circuits the parser path and routes directly to `InvokeProcedure` with arguments translated from `DbParameterCollection`.
Each `DbParameter` binds to a proc parameter by name (the `@` prefix is stripped if present); `ParameterDirection.Output` / `InputOutput` writeback paths and the optional `ParameterDirection.ReturnValue` capture mirror the EXEC-text behavior.
The name isn't T-SQL (`ReadCalledName`, probed 2026-12-30 against SQL Server 2025): each part is delimited whole or taken as it stands, so `dbo.odd name` calls `[odd name]` while `p 5`, ` p` and `exec p` are Msg 2812 naming them, a `;2` behind it picks a numbered procedure, and one real can't read (`x[p]`, `p.`) is Msg 2812 for `''`.
It may name a scalar function, whose value comes back as the return value, of its own type whatever the parameter asked for, or a linked server's procedure.
A call that ends in Msg 266 has returned, so its output parameters and return value are set beside the error.

**Catalog surface**:
- `sys.objects` `type='P '` (char(2) trailing-space padded) / `type_desc='SQL_STORED_PROCEDURE'`.
- `sys.procedures` (load-bearing subset): `object_id`, `name`, `schema_id`, `type`, `type_desc`, `create_date`, `modify_date`, `is_ms_shipped`.
- `sys.parameters` emits one row per declared parameter (parameter_id 1+); no `parameter_id=0` row (distinct from scalar UDFs — proc has no return-type slot in this view).
  `is_output` reflects the `OUTPUT`/`OUT` declaration.
- `INFORMATION_SCHEMA.ROUTINES`: `ROUTINE_TYPE='PROCEDURE'`, `DATA_TYPE=NULL` for procs.
- `INFORMATION_SCHEMA.PARAMETERS` (8-col subset): `PARAMETER_MODE='IN'`/`'INOUT'` (no `'OUT'`-only — procedures always reflect OUTPUT as INOUT, probe-confirmed).
- `OBJECT_ID(name, 'P')` resolves procedures only; no-filter form tries function → view → procedure → table in order.

**Fidelity gaps**:
- **`sys.parameters`** ships the full documented 16-column shape — `object_id` / `name` / `parameter_id` / `system_type_id` / `user_type_id` / `max_length` / `precision` / `scale` (the same triple `sys.columns` computes, so `nvarchar(40)` reports the byte width 80, `int` reports 4 / 10 / 0, and a table-valued parameter the MAX sentinel -1 with no precision / scale) / `is_output` / `is_cursor_ref` / `has_default_value` / `is_xml_document` (an `xml(DOCUMENT …)` parameter's) / `default_value` (first-class **`sql_variant`** matching real SQL Server; always a NULL variant — parameter default values aren't tracked) / `xml_collection_id` (a typed `xml` parameter's collection) / `is_readonly` / `is_nullable`.
  **`sys.all_parameters`** shares the same shape: the user objects' rows, then **`sys.system_parameters`**' rows, which are the parameters of the system procedures the simulator carries as SQL Server 2025's `sys.system_parameters` lists them (read 2026-10-11, `BuiltInResources.SystemProcedureParameters`).
  Real's system rows also cover its system functions' parameters, which neither view lists yet.
  SMO's UserDefinedFunction / StoredProcedure scripting reads the return / parameter metadata through `sys.all_parameters` (`LEFT JOIN … ret_param.object_id = udf.object_id AND ret_param.is_output = 1`), reading `max_length` / `precision` / `scale` / `is_xml_document` / `xml_collection_id`.
- **`sys.parameters.has_default_value`** is `False` for every T-SQL module's parameter (matches probed real SQL Server behavior — even `@x int = 5` shows `has_default_value=False`); only a CLR module reports its declared defaults there, with the constant in `default_value` (see [`clr-assemblies.md`](clr-assemblies.md#catalog-surface)).
- **`sys.procedures.modify_date`** tracks the last ALTER: an unaltered module reports `create_date`, and every `ALTER` / `CREATE OR ALTER` leg advances `modify_date` while `create_date` holds (probe-confirmed).
- **EXEC argument value-grammar limited to literals + `@var` + `DEFAULT`** — matches real SQL Server (Msg 102 on arithmetic), but the *type* of the literal is taken from the source token, not coerced through any inference like real SQL Server's procedure-call binding.
- **`@@ROWCOUNT` inside a proc body** isn't isolated from the caller — same gap documented for UDF bodies.
- **`OUTPUT` parameter timing**: the simulator's `SimulatedDbDataReader` populates output `DbParameter.Value` after the reader closes (via the synthesized `WriteBackOutputParameters` path), matching real SqlClient's general behavior; pre-close access reads the pre-EXEC value.
- `INSERT … EXEC` **ships** — the INSERT parser takes `EXEC` as a third row source alongside VALUES / SELECT, appending every result set the proc or dynamic batch yields.
  See [`dml.md`](dml.md#insert--exec).

## `EXECUTE … WITH RESULT SETS`

The `WITH` trailer on an `EXECUTE` statement, parsed by `Simulation.ResultSets.cs` and layered over the invoked module's outcomes as a projection.
Probed against SQL Server 2025 (2026-07-31).

**Grammar**: `WITH <option> [, …]`, where an option is `RECOMPILE` (compiles the body afresh for this call without replacing its plan) or one of the three `RESULT SETS` forms.
Order is free (`WITH RECOMPILE, RESULT SETS …` and the reverse both parse), a second `RESULT SETS` is Msg 102, and a stray token after the clause is Msg 102 naming it.
A character string's `EXEC (…)` takes `RESULT SETS` alone: `RECOMPILE` is Msg 102 on the word and a second option Msg 102 on its comma (probed 2026-10-07 against SQL Server 2025).
The `WITH` is claimed only when an execute option follows it, so a CTE behind an `EXEC` still dispatches as its own statement.

**The three forms**:
- `RESULT SETS UNDEFINED` — no-op; the module's own metadata stands.
- `RESULT SETS NONE` — declares zero sets. A module that sends one raises **Msg 11535**; a pure-DML module satisfies it (row counts aren't result sets).
- `RESULT SETS ( <definition> [, …] )` — one definition per set, each its own parenthesized `(column_name data_type [COLLATE …] [NULL | NOT NULL], …)` list.
  The doubled parentheses are load-bearing: a single set still writes `((…))`, and a bare `(…)` fails at the first column name.
  Omitted nullability means nullable.

**The shorthand definitions** stand in for a column list and mix freely with it (probed 2026-09-27 against SQL Server 2025):
- `AS OBJECT name` takes a table's, view's or table-valued function's columns — identity and computed ones included — with each column's own nullability as the declared one, so a `NOT NULL` column refuses a NULL with Msg 11553.
  A `#temp` table qualifies.
- `AS TYPE name` takes a table type's columns.
- `AS FOR XML` declares the one `ntext` column a `FOR XML` query sends, under the same `XML_F52E2B61-…` name; anything not implicitly convertible to `ntext` is Msg 11538.
- A name of more than two parts, or one naming nothing of the kind, is **Msg 11533** (`AS OBJECT` — real's wording opens with `Type` anyway) or **Msg 11534** (`AS TYPE`), echoing the name as written.

**Where it applies**: the procedure form, `EXEC (@sql)`, and `sp_executesql`, including the `@rc =` return-code and implicit-`EXEC` shapes.
Not the system procedures (`sp_help`, `sp_tables`, …), whose arg parsers don't reach the option list.
`INSERT … EXEC` **rejects** the clause with Msg 102 — real does too, and reports the token one late (`'SETS'`, not `'WITH'`), which the simulator mirrors.

**The projection**: the declared names and types replace the module's, reaching the in-process reader's `GetName` / `GetDataTypeName` / `GetFieldType` and the wire's COLMETADATA (including the `NULL` / `NOT NULL` flag).
Values convert through the CAST value path, so the `varchar` asterisk fallback, silent narrowing truncation and rounding behave as they do in a CAST.

**The contract errors**:
- **Msg 11535** — more sets sent than declared.
- **Msg 11536** — fewer sets sent than declared.
- **Msg 11537** — a set's column count doesn't match its definition (note real's wording asymmetry: `result set number N` here, `result set #N` in 11538 / 11553).
- **Msg 11538** — the declared type isn't reachable from the run-time type by *implicit* conversion.
  This is a narrower gate than CAST: `xml` → `varchar` and `varchar` → `varbinary` both have a legal explicit CAST and are still refused.
  Both type names render bare, so a `decimal(5,2)` declaration reports `'decimal'`.
  The gate is a family matrix (`IsImplicitlyConvertible` / `ConversionFamilyOf`), differentially checked cell-by-cell against real over a 25 × 25 type grid: 601 of 625 cells agree, and the 24 left over are all `hierarchyid`-as-source, whose probe values couldn't be built while `SqlValue.CoerceTo` had no string → `hierarchyid` conversion — those cells are unchecked rather than known to differ.
- **Msg 11553** — a `NOT NULL` column received a NULL. Raised per row as the set streams, so preceding rows reach the client.
- **Msg 8114** state 2 — a value-level conversion failure, with both type names *decorated* (`Error converting data type varchar(5) to numeric(5,2).`; state probed 2026-10-02).
  Real routes every conversion rule through this one number here, so the simulator remaps the CAST path's own failures (Msg 245 / 8115 / 8170 / …) onto it.

**Where the contract applies**: each client `SELECT` of the called module — or of a procedure or dynamic batch it calls in turn — claims its declared set and converts its rows as it produces them (`BatchContext.ResultSetsSink`, `Simulation.ClaimResultSet`), so Msg 11535 / 11537 / 11538 are raised by that statement before it sends anything, and Msg 11553 and the Msg 8114 failure by it as it produces the failing row, the rows before it out first.
They are that statement's own errors: `ERROR_PROCEDURE()` reads the innermost producing procedure and `ERROR_LINE()` its statement's line, a `TRY` around the `SELECT` inside the module catches them, and nothing after the failing statement runs — the module's later statements included (probed 2026-10-09 against SQL Server 2025).
Uncaught, Msg 11535 / 11536 / 11537 / 11538 / 11553 end the batch and leave a transaction open, as a `THROW` does, and caught leave it committable; the Msg 8114 failure ends the batch and rolls the transaction back, as a conversion failure does, and caught dooms it (probed 2026-10-09).
A nested `EXECUTE … WITH RESULT SETS` converts through its own contract and then the enclosing one's.
A set something other than a module's `SELECT` sends — a DML statement's `OUTPUT`, a system procedure's, a trigger's — is claimed as the `EXECUTE` receives it and converts as its reader reads it, attributed through `SimulatedQueryResult.OriginLine` / `OriginProcedure`.
Msg 11536 belongs to the `EXECUTE` statement itself and leaves `ERROR_PROCEDURE()` NULL.
The module's rows stream as its client reads them, as an `EXEC` without the clause does ([`data-reader.md`](data-reader.md#rows-go-out-as-the-reader-reads-them)): a `REPEATABLE READ` reader two rows in holds the keys of the twenty rows produced, and a value failing at row 1,500 raises once the client reads there (probed 2026-10-09 against SQL Server 2025).

**Divergence**: a set a module sends other than through a `SELECT` of its own converts as its reader reads it, outside the statement that sent it, so a failure there isn't that statement's to catch.

## Replacing a module — `ALTER` / `CREATE OR ALTER`

`ALTER {VIEW | FUNCTION | PROCEDURE | TRIGGER}` and `CREATE OR ALTER {VIEW | FUNCTION | PROCEDURE | TRIGGER}` all reuse the matching `CREATE` parser — the grammar is identical, and only the existence-check direction and the preserved identity differ.
`Simulation.Alter.cs` routes the ALTER verb; the `CREATE OR ALTER` arm lives in `Simulation.Create.cs`.
The shared rules live in `ResolveModuleAlterTarget` / `ResolveModuleSchema` (`Simulation.ModuleDefinition.cs`), so a new module kind gets them by calling one helper.
Probed against SQL Server 2025 (2026-07-31).

**What the replacement preserves**:
- `SchemaObject.ObjectId` and `SchemaObject.CreateDate`.
- Every permission granted on the module — object-scope permission rows key off `object_id`, so preserving the id preserves the grants with no extra work.
- A view's `INSTEAD OF` triggers, which reseat onto the replacement instance (the trigger-to-parent match is by reference, so `Trigger.Parent` is repointed explicitly).

**What it resets**:
- `SchemaObject.ModifyDate` advances to the statement's frozen `UtcNow`.
- A view's indexes and its schema-binding: `ALTER VIEW` on an indexed view drops the indexes along with the `WITH SCHEMABINDING` that allowed them, and the base tables stop re-validating the view's unique keys (`DetachIndexedViewDependencies` unwires `HeapTable.DependentIndexedViews`, which `DROP VIEW` also calls).

**Errors**:
- **Bare `ALTER` on a name nothing holds** → **Msg 208** state 6, including when the *schema* qualifier doesn't exist (`ALTER VIEW nosuch.v` reports `Invalid object name 'nosuch.v'`, not the Msg 2760 either `CREATE` form reports).
- **Replacing a view or function a schema-bound module references** → **Msg 3729** state 3, from the same choke point (`ResolveModuleAlterTarget`) — see [Schema binding](#schema-binding-with-schemabinding).
- **Either ALTER leg over a name another object kind holds** → **Msg 2010** (`"Cannot perform alter on 'X' because it is an incompatible object type."`), where the name echoes what the statement wrote — an unqualified reference stays unqualified, brackets are stripped.
  That covers `ALTER VIEW` over a table, `ALTER FUNCTION` over a procedure, `ALTER PROCEDURE` over a table, and `CREATE OR ALTER` landing on any of them.
- **`ALTER TRIGGER` takes the same Msg 2010 gate**, over a table, a view or a procedure name, on both ALTER legs.
  Two trigger-specific errors sit around it, in real's own order: a missing `ON` target reports **Msg 8197** first (`"The object 'dbo.nosuch' does not exist or is invalid for this operation."`), ahead of any check on the trigger name; and a trigger that exists but hangs off a *different* parent is **Msg 2110** (`"Cannot alter trigger 'dbo.tr' on 'dbo.tb' because this trigger does not belong to this object. …"`, Class 15), with both names echoing what the statement wrote.
  The ALTER is refused outright there — the trigger stays on its original parent rather than re-homing.
- **A function's kind is fixed at creation.**
  An `ALTER FUNCTION` body that writes a different kind (scalar ↔ inline TVF ↔ multi-statement TVF) is the same **Msg 2010**, and the stored function is left untouched.
  A T-SQL body over a CLR routine takes the same branch by construction — the type codes differ, so the narrowing finds nothing of the declared kind — but an `AS EXTERNAL NAME` body over a T-SQL function or procedure is **Msg 6530** state 3 naming the bare leaf (probed 2026-09-28 against SQL Server 2025; see [`clr-assemblies.md`](clr-assemblies.md#procedures)).
- **Bare `CREATE` on an existing name** stays **Msg 2714**.
- **Batch position** applies to the ALTER forms too, at their own states — see [Where a module statement may sit in its batch](#where-a-module-statement-may-sit-in-its-batch).

**A database-qualified name is rejected** on every one of these statements, `CREATE` / `ALTER` / `CREATE OR ALTER` alike: **Msg 166** `'CREATE/ALTER {VIEW | FUNCTION | PROCEDURE | TRIGGER}' does not allow specifying the database name as a prefix to the object name.`
Real always names the statement in that combined `CREATE/ALTER` form whichever verb was written, and rejects a prefix naming the *current* database as readily as any other (probe-confirmed).
A server prefix (four-part name) is **Msg 117** instead (`"contains more than the maximum number of prefixes. The maximum is 2."`).
A `DROP` of one takes none either, nor does a synonym's or a sequence's `CREATE` or `DROP`, each named as `'DROP VIEW'` and so on, an `ALTER SEQUENCE` as `'CREATE SEQUENCE'` (`RejectDatabasePrefix`, probed 2027-01-01).
Both live in `RejectQualifiedModuleName` (`Simulation.ModuleDefinition.cs`), called by each module parser right after it reads its name.

**Both legs are permission-gated**, through the shared `CheckModuleDdlPermission` in `Simulation.ModuleDefinition.cs`.
A statement that *creates* — a plain `CREATE`, or a `CREATE OR ALTER` over a free name — takes the database-scope CREATE-of-that-kind permission plus schema ALTER (Msg 262 state 18 / Msg 2760).
A statement that *replaces* takes ALTER on the module instead, reporting **Msg 3701** sev 14 state 20 (`Cannot alter the <kind> '<leaf>'…`) when it's missing; the create permission alone does not admit it, probe-confirmed.
See [`permissions.md`](permissions.md#ddl-statement-gates).

## `EXEC @variable`

`EXEC @v [args]` invokes the procedure a character-string variable names — parsed as a written name would be, system procedures included, and reported under that spelling (probed 2026-09-23, `Simulation.ProcedureNameFromVariable`).
A variable of any other type is **Msg 8199**, a NULL **Msg 2812** for `''`, and a string that is no name, `x[p]` or an empty one, **Msg 203** (probed 2026-12-30).
The string is read as `CommandType.StoredProcedure`'s is, without the `;` number.

## Dynamic SQL (`EXEC (@sql)` / `sp_executesql`)
Two re-tokenizing paths in `Simulation.ExecDynamicSql.cs`.
Both run the dynamic batch inside its own child `BatchContext` (a `ProcFrame` with `IsDynamicSql` set, where `RETURN <value>` is Msg 178 as in a batch), share the outer connection's database / transaction state, and forward result sets to the outer caller.
**Outer `@`-variables are NOT visible** — probe-confirmed: a dynamic batch referencing an undeclared `@x` raises Msg 137.
**The dynamic batch inherits the enclosing module's `QUOTED_IDENTIFIER`**, not the session's — an `EXEC ('SELECT "x"')` inside a procedure created under `SET QUOTED_IDENTIFIER OFF` reads a string literal even when the caller's session is ON (probe-confirmed).
That falls out of how the capture is applied: invocation swaps the session flag for the body's duration, and the dynamic command seeds from the connection like any other ([`grammar.md`](grammar.md#per-object-creation-time-capture)).
A `SET QUOTED_IDENTIFIER` *inside* the dynamic batch still scopes to that batch alone.
**A `USE` inside the dynamic batch binds for that batch only** — probe-confirmed for both forms: the statements after it in the same dynamic string see the new database, and the caller resumes on the one it was on.
That scoping is what lets `sp_MSforeachdb`'s `'USE [?]; …'` idiom run each command against its own database without moving the session (see [`catalog-views.md`](catalog-views.md)).

**`EXEC (<string-expr>)`**:
- Operand evaluates in the outer batch's context (so `EXEC ('SELECT ' + @col + ' FROM t')` works), then the resulting string is dispatched as a fresh batch.
- The operand is string literals and variables joined by `+` and nothing else — a function call, a parenthesis or a binary literal is Msg 102 at that token, `NULL` or `COLLATE` Msg 156, and an `xml` variable Msg 257 as it runs (probed 2026-09-26).
  EXEC joins the parts itself rather than through `+`: a non-string variable converts on its own (`'SELECT ' + @int` runs), a `datetime` at style 0 and a binary as its bytes, and a NULL one adds nothing (probed 2026-10-02).
- `AS USER = 'name'` / `AS LOGIN = 'name'` after the parenthesis runs the batch in that context, reverting when it returns (probed 2026-10-02).
- NULL string operand → silent no-op (matches real SQL Server's permissive handling).
- The form takes no return-code variable: `EXEC @rc = ('...')` is Msg 102 near the `(`.

**`EXEC sp_executesql N'sql', N'@p1 type [OUTPUT], ...', @p1 = value, @p2 = @callervar OUTPUT, ...`**:
- First argument is the SQL text; second (optional) is a parameter-declaration string parsed by `ParseSpExecuteSqlParamDefinitions` (mini-parser: `@name type [OUTPUT]` entries, comma-separated).
- Remaining arguments bind values to declared params (positional or named); `OUTPUT` keyword on an `@variable`-valued arg writes the dynamic batch's final variable value back to the caller's slot at exit.
- The pre-declared `@`-variables exist as the dynamic batch's own `Variables` dict — they don't leak into the outer scope.
- Probe-confirmed: `sp_executesql` works with no parameters (`EXEC sp_executesql N'SELECT 42'`); with no statement at all it is its own Msg 201 state 10, naming `@statement` (probed 2026-10-02).
- Called through a database — `EXEC other.sys.sp_executesql N'…'`, the idiom for running dynamic SQL elsewhere — its batch runs in that database (probed 2026-10-02).
- A dynamic batch's `USE` sends no Msg 5701 (probed 2026-10-02).
- Its return status is `@@ERROR` as the dynamic batch left it — 0 after a clean last statement, the error's number after an error that compiling or name resolution ended the batch with (probed 2026-09-24).
- **The first two arguments bind by position and their names are not checked.**
  A `@name =` prefix is accepted and discarded, so `@stmt =`, `@statement =`, `@sql =` and even `@nonsense =` all run the same statement — probe-confirmed.
  Naming them doesn't reorder them either: `@params = N'select 5 as v', @stmt = N'@x int'` takes the *first written* argument as the statement, which Msg 8178 then quotes back as `'(@x int)select 5 as v'`.
  This matters because `EXEC dbo.sp_executesql @statement = N'CREATE PROCEDURE …'` is what the SSMS / DacFx "create the stub if it isn't there" idiom emits, wrapped in an `IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(…) AND type in (N'P', N'PC'))` guard — one of the most common generated scripts there is.
  Only the *trailing* value arguments are matched against the declaration list, where the name is load-bearing (`@y = 2, @x = 1` binds by name, and an OUTPUT writeback needs it).
- **A declaration may carry a constant default**, ahead of `OUTPUT` as a procedure parameter's does (`@p int = 5 OUTPUT`): a literal, a signed number, `NULL` or `DEFAULT` (read as NULL); anything else is a syntax error at it, and a variable Msg 137 (probed 2026-09-25).
  The declarations parse the way real reads them, as the parenthesized list Msg 8178 prints, so a list that ends early is Msg 102 near its closing `)` and text after it Msg 4124.
  A declaration string that opens with a **query** — the transposed-arguments shape `N'select 2'` — reads as a complete parenthesized query, so the statement text after it is Msg 4124; it is read, not bound (a missing table raises nothing, a sequence draw takes no value), takes no `ORDER BY` / `OPTION` (Msg 156 on the keyword) or `;` (Msg 102) of its own, and a nested `(` not followed by a query is Msg 102 at the token after it (probed 2026-09-29 against SQL Server 2025).
  Every error the declarations raise is at line 1 whatever line the call sits on, and a run of text after a list real then parses as a batch of its own (`N'@a int) x'` is Msg 102 near the second `)`) is not modeled yet.
- **A bound value is assigned to its parameter as `SET` assigns a variable**, so one past the declared width is cut to it — `@a nvarchar(2)` bound `N'abcd'` reads `ab` — for an `sp_executesql` declaration as for a procedure parameter (probed 2026-09-25).
- **Every declared parameter without a default must be supplied** — **Msg 8178**, quoting the two argument strings verbatim as `'(<declarations>)<statement>'`, spacing and all.
  An explicit `NULL` counts as supplied; an omission does not; OUTPUT parameters are no exception; and where several are missing the **first declared** one is named.
  An argument name matching no declaration is **Msg 8144** (`Procedure or function  has too many arguments specified.` — real names an empty procedure there, hence the double space), and a missing declaration is reported *ahead* of an unknown name when both are wrong.
  Once any argument has been given as `@name = value`, every later one must be too — **Msg 119**, and the rule spans the whole list, so naming the first argument already obliges the second.
  All of it probe-confirmed against SQL Server 2025, severity and state included.
