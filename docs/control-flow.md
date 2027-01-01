# Variables and control flow

## Variables: `DECLARE` / `SET` / `SELECT @v = expr`
Per-batch scalar variables.
`DECLARE @v TYPE [= expr] [, @w TYPE [= expr] ...]` registers slots; `SET @v = expr` and `SELECT @v = expr [, @w = expr2 ...]` mutate them.
SqlClient parameters seed the same store as if pre-DECLAREd, so a parameter and a DECLARE can't share a name (Msg 134).
An initializer that fails — its expression raising, or its subquery timing out or deadlocking on a lock it takes as it parses, running or while the batch compiles — still declares the variable, NULL, for the statements after the error, as real's compile-time declaration does (probed 2026-10-03 against SQL Server 2025); only a syntax error leaves it undeclared, each later reference then Msg 137.
The subquery's case once left it undeclared, so a batch compiled while another session redefined the table failed with Msg 137 alone.

Variable references resolve at runtime via a captured `VariableSlot` — required because mutations between statements have to be visible to subsequent reads.
Assignment coercion routes through `Cast.ApplyCoercion` so the slot's declared type is honored: `SET @v(varchar(3)) = 'hello'` truncates to `'hel'`; `SET @v(int) = 'abc'` raises Msg 245.

**A string variable grows in place.**
An assignment of a `varchar(max)` / `nvarchar(max)` variable followed by more text — `@v + a`, `@v += a`, `CONCAT(@v, a)`, `COALESCE(@v + ',', '') + a` — appends to the variable's text without copying it (`StringAppend`), where real copies the whole string at each step, more cheaply than a copy costs here: over 32,000 rows `SELECT @v = @v + ',' + s` takes 86 ms on real, 0.9 s here copying the string and 14 ms appending to it (2026-10-25, Release).
The text joins on when the variable is read, in the one copy a read costs, so a loop reading the variable at each step stays quadratic, as real's is.

**SELECT-assign quirks**:
- All-or-nothing: `SELECT @v = 1, 2` (mixing assign and projection) → Msg 141.
- Only a statement's own query assigns, and not across a set operation's branches: everywhere else an assignment is refused as the batch compiles (`AssignmentPlacementTests`), a set operation pair by pair of its branches (`Selection.RefuseAssignmentInSetOperation`).
- Empty result-set keeps prior value (no rows iterate, slot unchanged); `SET @v = (SELECT no rows)` differs — assigns NULL.
- Rows assign one after another in the order the `ORDER BY` puts them, each reading what the row before left, so `SELECT @s = @s + name FROM t ORDER BY name` joins every name — a grouped query's too.
- **A computed `ORDER BY` term ends that**: over one source every assignment is then computed ahead of the sort with the variables as the statement found them, so `… ORDER BY LEN(name)`, `ORDER BY -id`, `ORDER BY NEWID()` and `ORDER BY 1`, naming the joined text itself, each leave the last row's name alone.
  - A column, an aggregate, a window function, a subquery, what the query groups by, however it is written, or what is the same for every row isn't computed, so `… GROUP BY YEAR(d) ORDER BY YEAR(d)` joins every year; nor does a term count behind columns holding a key.
  - Neither is one step from a column that loses nothing, which real sorts by the column: a constant added, or a positive one multiplied by, that doesn't convert it (`x + 1` of an `int`, not of a `smallint`, and money never multiplied), or a cast that holds every value (`int` to `float`, `date` to `datetime2`, but not `date` to `datetime` nor `decimal(9, 2)` to `float`).
    A second step is computed: `x + 1 + 1`.
  - Under a row limit only an assignment a term equals is computed ahead: `SELECT TOP 3 @s = @s + name … ORDER BY -id` joins three.
  - **With a filter beneath the sort** — a `WHERE` real doesn't simplify away, a `HAVING` on an aggregate, a derived table's own `WHERE` or `TOP` — real weighs what it would carry through the sort, a plain column's too, and computes ahead of it whatever isn't wider than what it is made of.
    So `SELECT @n = @n + v FROM t WHERE v > 10 ORDER BY name` leaves one row's `v`, while `… @s = @s + name … ORDER BY LEN(name)` joins every name again and a sum taken beside a count adds up.
    A value of variable length weighs two bytes and half of what it may hold, each part of an expression that reads no assigned variable its own type's width (`LEFT(b, 2)` 3, `REPLACE(s, 'x', 'y')` 4,002), a number the width of what the arithmetic converts it to, and a column the sort carries anyway nothing.
    Nothing is weighed where an index gives the order, nor for plain columns over a heap without an index.
  - **A filter that keeps every row** (`WHERE active = 1` where all are) real can sort ahead of, carrying the plain columns the query reads, the filter's among them: if those are narrower than the values and the sort's own terms, every row assigns, so the total above adds up under `v > 0` where every `v` is positive.
    One row of 2,000 dropped is enough to end it, and so is a filter through a function, which real has no statistics for.
    A text column the filter reads weighs its average length there and two bytes, two more where nothing else carried is text.
    `AssigningSort.Computes` settles it as the statement runs, by the rows sorted against those read, or the table's live ones where a seek or a view read them.
  - A window function in the query, one `OVER ()` aside, or a grouped query sorted by an aggregate, has the same weighing done whatever its filter or `HAVING`, unless the sort is by the window's own order.
    Where a grouped query assigns only its key, `@list = CONCAT(@list, k, ',')`, the `HAVING` counts as a filter does: real reckons what `COUNT(*) > n` keeps from the average number of rows a group has, and sorts first where it takes enough groups to be dropped, so a list of duplicates sorted by their number is often its last key alone (`AssigningSort.ComputesGroups`).
  - A `DISTINCT` computes them all ahead too, unless its rows are distinct already.
  - An assignment that only copies a variable, `@b = @a`, is made as its row is assigned, whatever the others are.

  `Selection.SettleAssignments` has the rule and `WidensRows` the widths, `AssignmentOrderTests` the shapes; it was drawn from some 5,500 queries and then checked against thousands of random ones (probed 2026-12-31 against SQL Server 2025).
- Divergences there: over a join, an `APPLY` or a catalog view, a computed term keeps the row-by-row form, which real's plan for a join of two small tables mostly did and another needn't; a computed column of an inline function counts as a column, where real computes it; a `VALUES` list's rows are weighed on real without a filter; an index giving the order by its key and then the clustered one's isn't taken as giving it; and of what real's statistics would say, the average length of a text column where the sort computes a term, and a filter comparing with a local variable, whose value real doesn't know, are not weighed.
- The list assigning a variable reads it as the rows so far left it; its `WHERE` and `ON`, a subquery or a derived table's column in that list, and an `UPDATE`'s `OUTPUT` read it as the statement began, so `SELECT @max = v FROM t WHERE v > @max` ends with the last row above the first `@max` (`RuntimeContext.RunningVariables`; probed 2026-12-30 against SQL Server 2025, 45 shapes).
  In that list too, a `sql:variable` reads it as the statement began.
  Differences: in the list its `SUM(@v)` and a `LAG`'s default read the running value on real and a `CHOOSE` of constants the starting one, where each is the other way here, and the left side of an `IN (SELECT …)` or a quantified comparison what the row before left, where it is the running value here.
- The dispatch drains rows for side-effects and yields a `SimulatedNonQuery` rather than a result set (matches SQL Server's no-result-set-envelope behavior for SELECT-assign).

**Re-execution is not re-declaration.**
A loop body re-dispatches its statements, so the same `DECLARE` runs once per pass — which is legal, because T-SQL hoists the declaration to the batch and leaves only the assignment behind.
The two are told apart by *where the declaration was written*: `BatchContext.VariableDeclarationSites` records each variable against the batch-text offset of the `DECLARE` that introduced it, so a re-execution reports the same offset and a second textual `DECLARE` a different one.
Offset alone can't settle `DECLARE @a int, @a int` — one statement naming the same variable twice, which real still refuses — so the parse also tracks the names the current statement has already introduced.
On a re-execution the slot is kept and only the initializer runs again, which is exactly what real does (all probe-confirmed against SQL Server 2025):

| shape | result | why |
| --- | --- | --- |
| `DECLARE @q int = 5` in a 3-pass loop, `@q + 1` summed | **18** | the initializer re-runs every pass (6+6+6), rather than running once and carrying (6+7+8) |
| `DECLARE @q int` in a 3-pass loop, incremented | **6** | no initializer means no reset — the value carries (1+2+3) |
| `DECLARE @t TABLE` in a 3-pass loop, one insert each | **3 rows** | a re-executed declaration does not start an empty table |

The initializer is execution-scoped, so it must not run under `IsSkipping` — the pass that *ends* a `WHILE` still walks the body to get past it, and assigning there would overwrite the last real iteration's value with NULL.

**Errors**: Msg 137 use-before-declare (existing factory); Msg 134 duplicate DECLARE (also fires for parameter+DECLARE collision, and stays an error however unreachable the second declaration is — the check is compile-scoped over the batch text); Msg 141 mixed assignment + retrieval; standard CAST errors propagate from coercion (Msg 245, Msg 8115, etc.).
`DECLARE @v INT NOT NULL` and `DECLARE @v INT = DEFAULT` raise Msg 102 / 156 respectively (DECLARE doesn't accept column-style constraints — falls out of grammar mismatch).
The optional `AS` before the type (`DECLARE @v AS INT`) is accepted, and an initializer-less DECLARE may end the batch (`DECLARE @x int`, `DECLARE @x varchar(20)`) — the type-spec parse tolerates end-of-input rather than requiring a following token.

**An `@@` name no built-in claims is an ordinary variable** whose name starts with `@` — a local, a table or cursor variable, a procedure's, function's or dynamic batch's parameter and its named argument (`DECLARE @@x int = 5; SELECT @@x`, `@@`, `@@@x`) — while a built-in's name is Msg 102 where a variable is declared (`DECLARE @@version int`, probed 2026-10-16 and 2026-10-17 against SQL Server 2025).
The tokenizer settles it: such a name is an `AtPrefixedString` whose value keeps the second `@`, so the `Variables` key of `@@x` is `@x`, and only a built-in is a `DoubleAtPrefixedString`.

**Output-parameter write-back**: at end of batch, the dispatch walks the parameter list and copies each `InputOutput` / `Output` direction parameter's final slot value back to `DbParameter.Value`.
Mirrors SqlClient's round-trip behavior for hand-rolled scripts that mutate parameters.

**`@@ROWCOUNT`**: tracks the most-recently-completed statement's row count via `SimulatedDbConnection.LastStatementRowCount`.
SELECT row counts populate after the dispatch materializes rows up-front (so the next statement in the batch sees the final count); DML mutations write their affected count; `SET` / `DECLARE @v = init` write 1; bare `DECLARE @v` (no initializer) preserves the prior count; transaction / DDL statements reset to 0.
A statement that fails resets it to 0 as well, whether the batch continues past the error or a `CATCH` block reads it (probed 2026-09-27 against SQL Server 2025).

**`@@ERROR`**: error number of the most-recently-completed statement; `int`.
Backed by `SimulatedDbConnection.LastErrorNumber`, which the per-statement dispatch wrapper sets to a failed statement's number, whether a `CATCH` or the client receives the error, and resets to 0 when a statement succeeds.
`StatementContext.SuppressErrorReset` exempts the statements that leave it alone: a `RAISERROR(..., sev ≤ 10, ...) WITH SETERROR`, which forces 50000; a `DECLARE` with no initializer; and an `EXEC` of a procedure or dynamic SQL, after which it reads whatever the body's last statement left; and a `BEGIN … END` block, which reads as its last statement left it — a procedure body's `RETURN` resets it like any statement, so a caller after `select 1/0; return 4` reads 0 (probed 2026-10-04 against SQL Server 2025).
A statement that fires a trigger leaves what the last body it fired did, 50000 past one a `RAISERROR` closes, and a label leaves what the statement before it did (probed 2026-12-29 against SQL Server 2025).
An `IF` or `WHILE` condition resets it, so the branch or loop body reads 0; a cursor `DECLARE` and one with any initializer reset it as statements do (all probed 2026-09-24 against SQL Server 2025).

**`@@TRANCOUNT`** / **`XACT_STATE()`**: transaction-state surface.
`@@TRANCOUNT` reads `SimulatedDbConnection.CurrentTransaction?.TranCount` as `int` (0 when no transaction is active).
`XACT_STATE()` (`Parser/Expressions/TransactionScalarFunctions.cs`) returns a tristate `smallint`: `0` = no active transaction, `1` = active and committable, `-1` = doomed (active but uncommittable — see [`transactions.md`](transactions.md)).
It reads 1 with no user transaction too, for the transaction real opens for the statement it sits in, while `@@TRANCOUNT` stays 0 — see [The statement's own transaction](transactions.md#the-statements-own-transaction).

**Compound assignment** (`SET @v += expr` / `-=` / `*=` / `/=` / `%=` / `&=` / `|=` / `^=` / `||=`) is a parse-time desugar: `@v += rhs` is rewritten as `FromCompoundOp('+', VariableReference(@v), rhs)` and routed through the existing assignment path, so the arithmetic / string-concat dispatch handles three-valued logic (NULL on either side propagates), string `+=` concatenates `varchar` / `nvarchar`, decimal / money widening matches plain `+`, and divide-by-zero raises Msg 8134.
The two characters of a compound op must be adjacent in source — probe-confirmed: `SET @v + = 5` (with a space) raises Msg 102 in real SQL Server, so `TwoSidedExpression.TryReadCompoundOp` checks that they touch.
`||=` concatenates as `||` does, a NULL giving NULL whatever `CONCAT_NULL_YIELDS_NULL` says (probed 2027-01-01); `SET col ||= DEFAULT` is Msg 10708 here as the others are, where real answers nothing at all, for the batch's other statements either.
The same helper drives `UPDATE t SET col op= expr` (both bare and `t.col` qualified forms; mixed plain/compound across multiple SET-list entries).
**Table variables** (`DECLARE @t TABLE (...)`) ship — see [Table variables](table-variables.md) for the storage scope, grammar coverage, non-transactional semantics, and `OUTPUT … INTO @t`.

## T-SQL control flow: `IF` / `BEGIN…END` / `WHILE` / `BREAK` / `CONTINUE` / `RETURN` / `GOTO`
`IF <boolean-expr> <stmt> [ELSE <stmt>]`, `BEGIN <stmt>+ END` compound blocks, `WHILE <boolean-expr> <stmt>` loops with `BREAK` / `CONTINUE`, bare `RETURN` for batch-level early-exit, and `GOTO <label>` (its own section below).
TRY/CATCH + THROW + ERROR_*() functions ship as a separate section below.
Value-form `RETURN N` ships inside scalar-UDF and procedure bodies (see [`programmable.md`](programmable.md)) and raises Msg 178 in a batch or dynamic SQL.
Probed against SQL Server 2025.

- **Body grammar**: exactly one statement.
  The famous T-SQL footgun `IF cond SELECT 'a' SELECT 'b'` runs *both* SELECTs — only the first is the IF body; the second escapes the IF as a subsequent batch-level statement.
  Replicated.
- **Dangling-else binds to the inner IF** (standard rule).
  `IF 1=0 IF 1=1 stmt ELSE stmt` → outer skips the entire inner-IF including its ELSE; no output.
- **Cond must be a Boolean predicate** (`BooleanExpression`).
  Bare values raise **Msg 4145** (`"An expression of non-boolean type specified in a context where a condition is expected, near 'X'"`): `IF 1`, `IF NULL`, `IF 'abc'`, `IF (cast(null as bit))` — bit is *not* boolean in SQL Server's static type check.
  Implemented by changing `BooleanExpression.ParseComparison`'s default (atom-without-comparison-op) case from Msg 102 to Msg 4145 (cross-cuts WHERE / HAVING / ON / CHECK too; probe-confirmed they share the wording).
- **Three-valued cond**: only an explicit `true` takes THEN; both `false` and UNKNOWN go to ELSE (`IF 1 = null …` → ELSE).
- **`BEGIN` disambiguation**: peek the token after `BEGIN`.
  `TRAN`/`TRANSACTION` → existing `TryParseBeginTransaction`.
  `DISTRIBUTED` → the same `TryParseBeginTransaction` path, since nothing here is remote and real behaves identically until something enlists — see [`transactions.md`](transactions.md).
  `TRY` (unquoted) → `ParseTryCatch` (see the TRY/CATCH section).
  `ATOMIC` → a compound block whose options map onto the session (the natively-compiled-procedure boundary is modeled at parser fidelity).
  Everything else → compound block.
  Implemented via `ParserContext.SaveCheckpoint`/`RestoreCheckpoint` so the transaction-start case re-parses through the unchanged `TryParseBeginTransaction` path.
- **Empty `BEGIN END`** (and `BEGIN ; END` with only separators) → **Msg 102** near `'end'`.
  Variables declared inside a block are batch-scoped, not block-scoped (visible after `END`) — matches existing batch-scope model on `BatchContext.Variables`.
- **`@@ROWCOUNT`**: an IF that ran no branch (cond false, no ELSE) resets `@@ROWCOUNT` to 0.
  An IF whose body ran lets the body's last statement set `@@ROWCOUNT` normally.
  Probe-confirmed.

**WHILE specifics**: `BooleanExpression.Parse` for cond (Msg 4145 on non-boolean, same path as IF).
`ParserContext.SaveCheckpoint` captures the body-start; `RestoreCheckpoint` before each iteration so the body re-parses from scratch (variable references hold live `VariableSlot` references, so cond / body mutations between iterations are visible).
After every exit path (cond initially false, cond goes false mid-loop, BREAK) `@@ROWCOUNT` resets to 0 — probe-confirmed, independent of what the body's last statement produced.
Empty `BEGIN END` body raises Msg 102 (same rule as IF).
One-statement-body footgun: `WHILE @i<2 set @i=@i+1 select @i` — the `SELECT` is *not* part of the body; it runs once after the loop exits.

**BREAK / CONTINUE — flag-based, not exception-based.**
`BatchContext.LoopControl` enum (`None` / `Break` / `Continue`).
The BREAK parser sets it to `Break`; the CONTINUE parser sets it to `Continue`.
The innermost WHILE consumes and clears the flag.
The `IsSkipping` property OR's the flag into the skip predicate, so subsequent statements in the body block naturally no-op (`set @sum = @sum + 100;` after a `BREAK` doesn't run — probe-confirmed).
Nested loops work because each WHILE clears its own flag before returning to its caller, so the outer never sees the inner's break/continue.
This composes cleanly with iterator-based dispatch in a way exception-based signaling doesn't — see `feedback_no_exceptions_for_control_flow.md`.

**BREAK / CONTINUE outside a loop** raises **Msg 135** / **Msg 136** verbatim: `"Cannot use a BREAK statement outside the scope of a WHILE statement."` / `"Cannot use a CONTINUE statement outside the scope of a WHILE statement."`.
The check on `BatchContext.LoopDepth == 0` fires *unconditionally* — real SQL Server applies the loop-scope check at compile time, so the simulator does too.
**This is distinct from the un-taken-branch deferred-name-resolution behavior** described below: name resolution defers in skip mode, but BREAK's structural scope check does not — `IF 1=0 BREAK` at batch top level fires Msg 135 even though the branch is un-taken.
Inside a real WHILE, `LoopDepth > 0` lets BREAK in an un-taken IF body just no-op (because the `!IsSkipping` gate on the flag *write* prevents the actual control transfer).

**No iteration limit** — as on real, a runaway `WHILE` ends only at the command timeout or a cancel, which the loop's between-statement check observes (probed 2026-09-30 against SQL Server 2025).
An error that ends the batch from the body — an uncaught `THROW`, a string conversion failure — ends the loop with it (probed 2026-10-02).

**`LoopDepth` is bumped unconditionally** (even when the WHILE itself is in skip mode) so BREAK / CONTINUE inside the body — including inside un-taken IF branches — never see Msg 135 / 136 fire incorrectly.
The flag-write gate (`!IsSkipping`) handles the runtime "BREAK in skipped-IF inside WHILE" case.

**`RETURN` — bare-form only, batch-exit propagation.**
Set `BatchContext.ReturnSignaled = true` (gated on `!IsSkipping`); `IsSkipping` OR's it in, and the dispatch loop's `DispatchStatementsUntil` checks the flag at the top of every iteration to `yield break`.
The WHILE iteration loop checks after every body dispatch (RETURN propagates *through* WHILE — only `BREAK` / `CONTINUE` are caught by the innermost loop).
`ParseBeginBlock` short-circuits its "expect END" check when the flag is set, since RETURN may fire mid-block before the cursor reaches END.
End result: bare RETURN exits the entire batch — through any nesting of IF / BEGIN…END / WHILE — and any code after it (including `SELECT 'after'` follow-ups or unreached `END` terminators) never executes.

**`RETURN <value>` raises Msg 178** verbatim (`"A RETURN statement with a return value cannot be used in this context."`) at parse time, regardless of skip mode — outside a scalar-UDF or procedure body (see [`programmable.md`](programmable.md)).
Compile-time check (same pattern as BREAK Msg 135): `IF 1=0 RETURN 5` raises Msg 178 even though the branch is un-taken.
The simulator detects "value follows" via `IsStatementBoundary(context.Token)` — any non-boundary token after RETURN (operators, variables, literals, parens, non-statement-start keywords) triggers Msg 178; boundary tokens (`;`, EOB, statement-start keywords like SELECT/INSERT/IF/etc.) leave RETURN bare.

**Un-taken-branch skip mode** (`BatchContext.SkipModeFlag` + `IsSkipping` computed property).
The IF parser sets `SkipModeFlag` around dispatch of the un-taken branch (THEN if cond false, ELSE if cond true), then restores in a `finally`.
`IsSkipping = SkipModeFlag || LoopControl != None || ReturnSignaled` is the combined predicate every statement parser reads.
Skip-mode propagates through nested IF/BEGIN/WHILE automatically — a nested IF inside a skipped block reads `IsSkipping=true`, short-circuits cond eval entirely (so a divide-by-zero inside un-evaluated cond doesn't fire), and dispatches both its branches in skip mode.
A WHILE in skip mode never iterates; it skip-dispatches its body once to advance the cursor and exits.
A running WHILE whose condition turns false steps past its body to where the body's last run ended, walking it in skip mode only when it never ran: a walk at every exit made a nest of WHILEs quadratic in its depth, real's 1,014 levels taking 0.34 s in Release (measured 2026-10-25), and seconds in Debug.

Each statement parser still runs its full parse — the cursor advances normally, names resolve, expressions parse — but gates its state mutation on `!batch.IsSkipping`.
Touchpoints: SELECT `Execute` call in the dispatch, `ProcessHeapInsert`'s heap insert + `LastIdentity` update, `CommitUpdate`'s heap delete+insert, `CommitDelete`'s heap delete, MERGE's INSERT branch, `TryParseCreate`'s dict add + Msg 2714 existence check, `DropOneTable`'s lookup + Msg 3701 + dict remove, `ExecuteSelectInto`'s create + bulk-insert, `TryParseSetVariable`'s `slot.Value =` (plus its RHS evaluation), `TryParseSetIdentityInsert`'s state change, `TryParseDeclare`'s dict add + Msg 134 duplicate check + initializer evaluation, `TryParseBeginTransaction` / `TryParseCommit` / `TryParseRollbackTransaction` / `TryParseSavepoint`'s state changes (including their no-active-tx error checks), `TryParseAlter`'s database property write, `TryParseDbcc`'s trace-flag mutation.
The dispatch loop also suppresses `yield return` for SELECT results and the `LastStatementRowCount` update on skipped statements.

**Dispatch refactor**: extracted `DispatchOneStatement(batch, requireSemicolonBeforeCte)` and `DispatchStatementsUntil(batch, endKeyword)` from `CreateResultSetsForCommand`.
The top-level loop calls `DispatchStatementsUntil(null)`; `ParseBeginBlock` calls `DispatchStatementsUntil(Keyword.End)`; `ParseIfStatement` and `ParseWhileStatement` call `DispatchOneStatement` directly (the body of each is exactly one statement).
`IsStatementBoundary` includes `If` / `Else` / `End` / `While` / `Break` / `Continue` / `Return` so the cursor-normalization at the end of each dispatch correctly recognizes nested-control terminators.
`Selection.ParseInner`'s projection-list terminator switch lists the same set plus `Drop` so `SELECT ... ELSE` / `SELECT ... END` / `SELECT ... BREAK` / etc. correctly stop at the keyword instead of throwing Msg 102.

**Deferred name resolution in skipped branches** — the compile-vs-defer rule (probe-confirmed against SQL Server 2025).
Real SQL Server binds *base object* names lazily but binds *columns of a resolvable table* eagerly at compile time.
So deferral is scoped to a missing object, and the matrix is:

| shape in an un-taken branch | real SQL Server |
| --- | --- |
| missing **table** in FROM (incl. `EXISTS` / scalar subquery inside an `IF` cond) | **defers** — compiles, discarded, no error |
| missing **schema-qualified (2+part) function** call | **defers** (Msg 4121 only when *taken*) |
| missing **column on a resolvable table** | **Msg 207 at compile**, batch dead — even in the dead branch |
| bare **1-part unresolved function** | **Msg 195 at compile** (a missing built-in, not deferred) |
| ambiguous column (Msg 209) / unbindable multi-part (Msg 4104) | compile error, unless a missing table is also in the statement (then the whole statement's binding defers) |
| syntax / structural error (Msg 102 / 156) | compile error, always |

The simulator has no compile/run split — it resolves inline with parsing — so it reproduces this two ways:

- **Placeholder parse-continuation (the primary mechanism).**
  A skip-mode FROM-clause table miss (`Selection.FromClause.cs`, the `TryResolveTable` fail) substitutes a **`FromSource.DeferredPlaceholder`** (`FromSource.IsPlaceholder`) instead of throwing Msg 208; a skip-mode schema-qualified function miss (`Expression.cs`, `ParseDeferredCallAndDiscard`) parses-and-discards the argument list and yields a placeholder `Value` instead of throwing Msg 4121.
  The statement then parses to completion and is discarded whole (skip mode gates its execution).
  This is what stops the **orphaned-fragment cascade**: without it, an `EXISTS (SELECT … FROM <missing>)` inside a skipped `IF` condition throws mid-parse and the recovery scan orphans the trailing THEN / `ELSE` / `END` into bare statements (spurious Msg 102 / 156, and over the wire an infinite error stream — an SSMS Query Store probe hits exactly this).
  With the placeholder the inner IF parses its full THEN+ELSE and the whole thing skip-completes.
  Column references across a source set that contains a placeholder bind leniently (`Selection.ResolveColumnTypeAcrossSources` returns a placeholder type; `FindSourceColumn`'s Msg 209 is suppressed) — matching "any missing object defers the whole statement's binding." Without a placeholder in scope, a missing column on a resolvable table still raises Msg 207.
- **Residual object-name swallow.**
  The remaining object-resolution sites that still resolve inline — DML target tables (INSERT / UPDATE / DELETE / MERGE), `NEXT VALUE FOR` sequences, XML schema collections — throw Msg 208 in skip mode, and an `ALTER TABLE … ADD` of columns to a missing table Msg 4902, which real defers the same way (its column errors wait behind the missing table, probed 2026-09-25); both are caught in `DispatchOneStatement`'s materialize-then-catch wrapper.
  `IsDeferrableNameResolutionError` is `{208, 4902}` (Msg 207 removed — it must reach the batch-aborting path per the matrix); the wrapper swallows the error, advances the cursor to the next statement boundary, and drops the statement with **no** `@@ERROR` / `InFlightError` mutation.
  Runs *ahead* of the TRY-frame path so a skipped `BEGIN TRY` body's missing-name error doesn't activate its CATCH.
  A missing DML target reads the rest of its statement over placeholder columns before it throws — every INSERT source an `EXEC` included, and a MERGE's whole tail ([`grammar.md`](grammar.md#trailing-token-tightening)) — so the swallow starts at the statement's true end.
  Residual divergence: because this path uses the flat recovery scan rather than placeholder parse-continuation, the astronomically-rare shape of a deferred *sequence / XML-collection* reference immediately followed by an orphan-prone `ELSE` / `END` can still mis-navigate — the common table / column / function / DML-target shapes are fully covered.
  Read to its end, such a statement leaves the compile walk and a CREATE-time bind to go on past it (`StatementContext.DeferredReadToEnd`); any other swallowed deferral was raised mid-statement, and stops them there rather than binding on from an unreliable cursor ([`programmable.md`](programmable.md#what-defers)).

**Skip mode parses; it must not execute.**
Several statement processors used to run per-row work in skip mode, which was invisible while the only skip-mode client was a dead branch over literal values — and became wrong the moment [CREATE-time module binding](programmable.md#create-time-body-binding) started binding every body in skip mode with its parameters standing in as typed NULLs.
Each of these is now gated on `IsSkipping`, and each is a fidelity gain for dead branches too (real runs neither):
`INSERT`'s per-row loop (DEFAULT evaluation, identity / rowversion allocation, computed columns, NOT NULL / CHECK / key enforcement), the evaluation of an `INSERT`'s `VALUES` tuples (a `NEXT VALUE FOR` cell burned a sequence value) and the execution of an `INSERT … SELECT`'s source query;
`UPDATE` / `DELETE`'s row source and `MERGE`'s whole match walk;
and `UserFunctionCall.Run` / `ClrFunctionCall.Run`, which return a typed NULL — load-bearing rather than an optimization, since the FROM-less-`SELECT` fast path bakes its projection values during the *parse* and would otherwise dispatch a scalar UDF's body from a statement that never ran.

A missing-column Msg 207 (or ambiguity / unbindable-identifier) surfacing from a skipped statement is **batch-aborting** (`IsBatchAbortingNameResolution`), so it stops the batch even from a dead branch, matching real.
`ParseBeginBlock` / `ParseBeginAtomicBlock` short-circuit their "expect END" check on `BatchContext.BatchAborted` (alongside `ReturnSignaled`) so a batch-abort mid-block surfaces the real error instead of a spurious Msg 102 near the abandoned token.

Variable declarations are the counterpart rule (probe-confirmed): `DECLARE` is compile-scoped batch-wide, so a DECLARE in an un-taken branch still registers its slot (scalar, `@t TABLE`, and table-type forms alike) — only the initializer is execution-scoped (skipped → the variable stays NULL).
Consequently duplicate names raise Msg 134 even when either declaration sits in a dead branch, and `SET @undeclared` raises Msg 137 even in a skipped branch — variable-name resolution never defers, unlike table/function names.
SSMS's server-properties batch relies on exactly this split (dead Managed-Instance branch declaring and assigning variables while referencing `master.sys.server_resource_stats`).
The shared column-list parser signals skip mode to its CREATE FUNCTION caller so a skipped `CREATE FUNCTION … RETURNS @r TABLE` still doesn't register the function (DDL stays execution-scoped).

Only name resolution defers — syntax / structural errors carry other numbers (Msg 102, etc.) and still propagate from skipped branches, matching real SQL Server.
BREAK / CONTINUE / RETURN / THROW scope checks (Msg 135 / 136 / 178 / 10704) also still fire in skip mode — those are compile-time *structural* checks, not name resolution, so they don't defer.

**Fidelity gap — CREATE/ALTER inside a control-flow body raises Msg 111, not Msg 156**: the must-be-first-statement check for `CREATE/ALTER PROCEDURE / FUNCTION / VIEW / TRIGGER / SCHEMA` is enforced at parse time.
Inside `IF` / `WHILE` / `BEGIN…END`, `BatchContext.BlockDepth > 0` triggers Msg 111; real SQL Server's parser surfaces Msg 156 ("Incorrect syntax near 'procedure'") at the same position.
Same end state (statement rejected), different code.
Inner CommandText-equivalent contexts (procedure / function / trigger / dynamic-SQL bodies) get a fresh `BatchContext` and the flag resets, so a CREATE PROCEDURE as the first statement of a proc body succeeds (real SQL Server raises Msg 156 here — related minor divergence; no real application emits nested CREATE PROCEDUREs).

### `GOTO` and labels

`GOTO <label>` jumps to a `label:` declaration elsewhere in the same batch or module body.
A label is an **unquoted** identifier followed directly by a single `:` — real refuses the delimited spelling (`[my label]:` is Msg 102) and a space before the colon (`lbl :` is Msg 102, probed 2026-09-30) — and label names are matched under the database collation, so `GOTO L` finds `l:`.

**The label pass runs while the batch compiles**, ahead of every statement, which is what makes three refusals compile-phase (all class 15, all probe-confirmed against SQL Server 2025 on 2026-08-08):

- **Msg 133** — `A GOTO statement references the label '<n>' but the label has not been declared.`
  Fires even for a `GOTO` under an untaken branch, and a `PRINT` written before it produces no output.
  It reports the batch's last line, which real reaches before it knows the label is missing (probed 2026-10-02).
- **Msg 132** — `The label '<n>' has already been declared. Label names must be unique within a query batch or stored procedure.`
  Fires with no `GOTO` referencing the label at all.
- **Msg 1026** — `GOTO cannot be used to jump into a TRY or CATCH scope.`, state 0.
  Only *entry* is refused, a TRY body's jump into its own CATCH included; jumping out of a TRY or CATCH block is legal (probed 2026-10-02).

`Simulation.ScanBatchLabels` is that pass.
It walks the token stream once, tracking parenthesis depth and a stack of open `CASE` / `BEGIN…END` / `BEGIN TRY` / `BEGIN CATCH` constructs, and records each label's position plus the two nesting counts the jump needs.
Reading a lone `:` at parenthesis depth zero is what separates a label from the `::` of `hierarchyid::Parse` / `SCHEMA::x` (two adjacent operators) and from `JSON_OBJECT('a': 1)`'s key separator (always inside parentheses).
The whole walk is skipped unless the batch's raw text carries a `:` or the letters `goto` — two vectorized text searches almost every batch fails — so an ordinary batch pays nothing for the feature.

**The jump is a flag, not an exception**, following the same rule as BREAK / CONTINUE / RETURN.
`BatchContext.PendingGotoLabel` makes `IsSkipping` true, so every enclosing dispatch loop unwinds without demanding its own terminator, and the jump is serviced by the innermost loop the label is inside — compared on `BatchContext.DispatchLoopDepth`, which counts only the loops `BEGIN…END` / `BEGIN TRY` / `BEGIN CATCH` open (distinct from `BlockDepth`, which an `IF` / `WHILE` over a single statement also bumps).
That is what lets `WHILE … BEGIN … GOTO l; l: … END` keep iterating while `WHILE … BEGIN … GOTO l; END l: …` leaves the loop.
A `GOTO` that is the batch's last statement still jumps, and a label begins the next statement as a keyword does, so `DECLARE @i int = 0` on one line runs on into `l:` on the next (probed 2026-09-28 against SQL Server 2025).
Jumping *into* a block — legal on real, which simply runs on from the label — leaves that block's opening `BEGIN` unexecuted, so `BatchContext.PendingBlockEnds` counts the `END`s the loop then steps over.

Labels are scoped to their batch or module body: a procedure carries its own set, and reusing the caller's name is not a collision.
A batch defining a procedure, function or trigger leaves the scan to the body's bind, so its label errors name the module (probed 2026-10-02).

**Not modeled yet**: a `GOTO` into a `WHILE` body whose `BREAK` then runs is Msg 135 here, where real leaves the loop and runs on; and a label past 128 characters reports its Msg 103 once at line 0, where real reports it for the `GOTO` and the label, at their line (probed 2026-10-02 against SQL Server 2025).

### Separators between the THEN branch and `ELSE`

Real allows statement separators in that slot: `IF @o = 1 PRINT 'a'; ELSE PRINT 'b'` parses, as does a run of them and the `BEGIN … END; ELSE` form — AdventureWorks' `ddlDatabaseTriggerLog` writes the first shape.
The separators are consumed only when an `ELSE` actually follows, so an IF with none leaves its terminator for the dispatch loop and the next statement still runs.
An `ELSE IF` chain threads the same rule at every arm.

## Batch compilation

Real compiles a whole batch before running any of it, so an error its compiler raises is the batch's entire response: no statement runs, the ones before the error included, and a `TRY` / `CATCH` in the batch never sees it (probed 2026-09-24 against SQL Server 2025).
`Simulation.CompileBatch` reproduces that ahead of the dispatch loop, for a top-level batch and for each dynamic-SQL batch (`EXEC('…')` / `sp_executesql`).
The batch's text walks the dispatch loop once on a throwaway `BatchContext` in skip mode with `CreateTimeBinding` set — the walk a module body takes at `CREATE` ([`programmable.md`](programmable.md)) — and what it raises is yielded as one `SimulatedErrorOutcome` before anything runs, so `ExecuteReader` throws it.
The report follows real's two phases:
- Binder errors are gathered across every statement, in order (`IsBinderError`: severity 16, plus the severity-15 Msg 1087, which real gathers too), each statement contributing its whole report — see [`errors.md`](errors.md#a-statements-whole-binder-report).
  An `IF` / `WHILE` condition's report comes first and its branches report as statements of their own after it.
- A parse-phase error — a syntax error, an undeclared variable — preempts the report and comes back alone.
  So does a `DECLARE`'s missing or oversized type, real's parse phase too though severity 16: a batch or module body carrying one reports every such Msg 2715 (with its 2724 note) and every Msg 1087, wherever they sit, and none of its binder errors (`SimulatedSqlException.PreemptsBinderErrors`, probed 2026-09-30 against SQL Server 2025).
- A scalar function call the compile inlines but whose body no longer binds adds a non-aborting Msg 208 that goes out ahead of everything the batch runs, or joins a failing compile's report where the call bound — see [`programmable.md`](programmable.md#inlining-a-call-as-the-query-compiles).

A statement naming an object that doesn't exist when the batch compiles — a table the batch itself creates, a `#temp` a `SELECT … INTO` makes — binds when it runs, so the statements before it have run by then.
Only its binding waits: real parses the whole batch first, so its syntax errors, and those of every statement after it, refuse the batch before anything runs, and the statements after it bind as the batch compiles (probed 2026-10-01 against SQL Server 2025).
Skip mode's placeholder source is that deferral, and a binder error in a statement over one defers with it (`StatementContext.BindsDeferredSource`), as do the few severity-15 errors real's binder raises (`DefersWithItsStatement`).
A write to a missing table reads the rest of its statement over placeholder columns too ([`grammar.md`](grammar.md#trailing-token-tightening)), and the walk goes on past it; what in such a write reads no column of the target binds as the batch compiles — an `INSERT`'s `VALUES` tuples and source query, where `INSERT t VALUES (nosuch)` is Msg 207 before anything runs.
Everything else binds against the schema as the batch found it, which is where real's familiar same-batch traps come from: `ALTER TABLE t ADD b …; SELECT b FROM t` is Msg 207 with the column never added, a type created and used in one batch is Msg 2715, and a table dropped and re-created with other columns binds its old definition.
A `USE` does move the walk: what follows it binds in the database it names, which `CompileBatch` puts back once the walk ends (probed 2026-09-28 against SQL Server 2025).
A `USE` naming a database that doesn't exist when the batch compiles — one the batch itself creates first included, and from an untaken branch — refuses the batch with Msg 911; met running a dynamic batch, the Msg 911 acts as under `XACT_ABORT`, ending the caller's batch and rolling its transaction back unless a `TRY` around the call catches it (probed 2026-10-02).
A variable whose `DECLARE` names a missing type is declared anyway, so later references bind rather than raising Msg 137.
A `SET @v = <value>` whose type the walk can settle is judged against the variable's then, so `SET @nv = (SELECT … FOR XML …, TYPE)` is Msg 257 with nothing run; a value naming what the batch has yet to create defers to its run (probed 2026-10-02 against SQL Server 2025).
Two statements creating one `#` / `##` table — `CREATE TABLE` or `SELECT … INTO`, even from opposite IF branches or with a `DROP` between — are Msg 2714 state 1 while compiling (`BatchContext.NoteTempTableCreation`), so nothing runs and a module body doing it is refused at `CREATE` (probed 2026-09-24 and 2026-09-26).

The walk runs nothing, so whatever a statement checks against session state or live rows waits for the run: `IDENTITY_INSERT`, a cursor's existence and position, a DML `TOP (@n)`, `NEXT VALUE FOR`, and data locks (`AcquireDataLockIfApplicable` bypasses in skip mode, since a transaction-scoped lock would outlive the statement it was taken for).
It does take Sch-S on what it names, as real's compile does, so a table another session is redefining holds the whole batch, and a lock timeout there refuses it with nothing run ([`locking.md`](locking.md#table-level-and-schema-lock-behaviors)).

A refusal real settles compiling a statement waits with it when the statement reads what the batch has yet to create: a DML `TOP`'s written constant (Msg 127, 1031, 1060) on an `UPDATE`, `DELETE` or `MERGE` — never an `INSERT`'s — and a `NEXT VALUE FOR` in a derived table or subquery (Msg 11719), whose sequence's own absence defers nothing (probed 2026-10-06 against SQL Server 2025).
The walk holds the refusal on `StatementContext.PendingCompileRefusal` until the statement has parsed, and raises it then unless the statement read a placeholder source; an error the statement meets after it wins only by deferring the statement.
Met as the deferred statement runs, the refusal takes the statement's first line and ends the batch uncaught by a `TRY` in its scope, with no Msg 3621 (`RefusedRecompilingDeferred`); an untaken branch, which nothing compiles as the batch runs, raises nothing.

A batch that compiled is remembered under its `PlanCacheKey` with the `SchemaVersion` it compiled under (`compiledBatches`), so a repeated text — every EF Core modification batch — skips the walk until DDL bumps the version.
Walked again then, it isn't refused for what it can no longer bind, nor is a module whose plan stood until a table it reads changed: real keeps the plan and binds each statement as it runs, so a branch not taken raises nothing and the statements before a dropped column's Msg 207 have run, where text new to the cache and `WITH RECOMPILE` are refused whole (probed 2026-12-29 against SQL Server 2025).
A trigger whose own table changed compiles whole again, though real does so for a `DISABLE TRIGGER` on it too and this doesn't, and a batch that then fails with Msg 213, 273 or 8101 loses its plan, so its next run is refused before it starts.
A dynamic batch is remembered the same way, under its text and how it was called — `EXEC (…)`, or `sp_executesql` with its parameter definitions, which settle every type its variables start with (`DynamicBatchKey`) — so a repeated `sp_executesql` in a procedure compiles once per schema version, and what its compile sends still goes out the first time only.
One that looked up or created a `#temp` isn't remembered, since what it bound to was the session's, and a temp table's own `CREATE` / `DROP` moves no schema version (see [`plan-cache.md`](plan-cache.md#invalidation-simulationschemaversion)).
The three per-simulation caches keep their own entry counts: `ConcurrentDictionary.Count` takes every lock the dictionary has, and reading it on each fresh text cost more than the walk itself.

One failure ends the compile with no message at all — a table variable defaulting to a sequence that doesn't exist yet — and reaches a caller only through an open `TRY` or `XACT_ABORT`, as the client's own severe error ([`sequences.md`](sequences.md#a-table-variables-default-ends-its-batchs-compile-silently)).

A `TRY` frame the walk parses catches nothing: a syntax error inside a `TRY` body is the batch's compile error, as it is on real, rather than something its `CATCH` handles (probed 2026-09-25); only a batch that runs raises into a frame.

An error that ends a procedure's or dynamic SQL's batch — a compile error, or a missing object at run time — reaches no further: in the caller the `EXEC` fails like any statement, the caller's batch goes on, and a `TRY` around the `EXEC` catches it (`SimulatedSqlException.EndedCalledBatch`, probed 2026-09-24).
Such an error leaves `@@ROWCOUNT` where the called batch's last statement put it (probed 2026-10-02).

A procedure or DML trigger body compiles again as a whole when a call first runs it (`CompileModuleBody`), so a statement over a table created after the module binds then, untaken branches included, and every binder error it holds is reported before the body's first statement runs (probed 2026-10-01 against SQL Server 2025).
A procedure's is the `EXEC`'s own error, as dynamic SQL's is: the caller goes on, a `TRY` around the call catches it with the procedure as `ERROR_PROCEDURE()`, and neither a return status nor an `OUTPUT` value comes back.
A trigger's ends the firing statement as its body's errors do under the body's `XACT_ABORT ON`, so the batch ends and the write rolls back unless a `TRY` around the statement catches it — as it also catches a missing object the body names when it runs.
A body that doesn't compile keeps no plan, so the next call compiles and reports it again; one that compiles keeps its plan until an object it reads changes (see `ModulePlan`).

A deferral raised partway through a statement — a binder error in one reading a table the batch creates, `CREATE TABLE t …; SELECT a FROM t WHERE a = CAST(1 AS xml);`, whose Msg 529 real defers — leaves the walk going on from the statement's end when the recovery scan finds it for certain, so a later statement's binder error refuses the batch before anything runs, as on real (probed 2026-10-06 and 2026-10-17 against SQL Server 2025).
The scan is certain at the statement's `;` or the end of the text, and, for a `SELECT`, `INSERT`, `UPDATE` or `DELETE`, at a keyword that statement can't hold at its own level: another query or DML statement past the clauses the scan gives it, or a statement no query holds — `PRINT`, `DECLARE`, `SET`, `IF`, `BEGIN`, `EXEC` and the like (`StoppedAtStatementStart`).
An `ALTER TABLE` or `CREATE INDEX` ends as surely at such a keyword but `DROP`, `ALTER`, `UPDATE` or `DELETE`, which it may hold itself, so `CREATE TABLE #t (…) ALTER TABLE #t ADD b int IF 1 = 0 SELECT @nope` is refused whole without a semicolon in it (probed 2026-12-31 against SQL Server 2025).

### Not modeled yet

- **The walk still stops at a deferral raised mid-statement whose end the recovery scan only guesses**: in another kind of statement, or at a `WITH`, which a hint or a clause may lead, since resuming from a guess — tried — reports errors against the tail of the deferred statement (`ALTER TABLE … ADD … WITH VALUES`).
  Real keeps compiling the statements after it, so an error past one surfaces here only when its statement runs — after the statements ahead of it have run (probed 2026-10-01 and 2026-10-06 against SQL Server 2025).
  A syntax error (Msg 102 / 156) surfacing that way at least ends the batch (`EndsBatch`), as real's refusal would have, rather than the dispatch resuming inside the broken statement's tail.

## Statement-terminating vs batch-aborting errors (unified continue-on-error)

In SQL Server most errors are **statement-terminating, not batch-terminating**: the failed statement ends but the batch continues to the next one (unless `SET XACT_ABORT ON`, or a batch/connection-aborting severity).
The engine models this as its **only** mode — there is no fail-fast fork.
Every top-level batch continues past a statement-terminating error, emitting a **`SimulatedErrorOutcome`** into one shared outcome stream, and **two renderers** consume it: the TDS wire writes error tokens; the in-process ADO surface converts outcomes to SqlClient-shaped exceptions.
Behavior was probed against real SQL Server 2025 + `Microsoft.Data.SqlClient` and treated as ground truth.

`Simulation.CreateResultSetsForCommand(command, continueOnError = true)` defaults its flag to `true`; both the in-process front door (`SimulatedDbCommand`) and `TdsSession.StreamOutcomesAsync` set it, so both render the same stream.
The flag marks a **top-level batch** (threaded onto `BatchContext.ContinueOnError`), and a procedure, trigger or dynamic-SQL body inherits it as [below](#procedure-and-dynamic-sql-bodies); UDF and view bodies leave it `false`, so their errors **throw** and surface at the invoking statement rather than being emitted as outcomes (the parameter survives only because `TdsSession` — which must not be edited — passes it by name).

**The seam** is the catch in `StatementLifecycle.Run` (`Simulation.StatementLifecycle.cs`), one phase of the per-statement lifecycle `DispatchOneStatement` drives.
Its materialize-then-catch wrapper (a) rolls back on deadlock class 13, (b) defers name-resolution errors in skip mode, (c) records the error into a `CATCH` frame when `TryFrameDepth > 0`.

**A statement that runs others streams them instead.**
A block, a `TRY`, an `IF`, a `WHILE` and a procedure or dynamic-SQL call that run (`StatementLifecycle.Streams`) send each outcome as their statements produce it, catching around each move of the body (`StreamNext`) rather than around the `yield` an iterator can't hold in a `try` with a `catch`; the error then settles and routes exactly as `Run`'s does, its ending reading what already went out from a summary (open procedure scopes, whether a result set or a count went out).
That is what lets a request pause between them — for another MARS request ([`tds-endpoint.md`](tds-endpoint.md#mars-multiple-active-result-sets)) or for a bulk form's data ([`legacy-lob.md`](legacy-lob.md)) — and it holds only while every statement enclosing one streams (`BatchContext.StreamingFrames`, `CallerStreams`).
Skip mode, the compile walk and a module bind still gather, as does every simple statement, and a call whose outcomes something else consumes — an `INSERT … EXEC`, a function body, and a trigger body unless its firing statement runs on a thread of its own ([`data-reader.md`](data-reader.md#a-triggers-rows)) — gathers its body's too.
Messages a streaming body queued go out ahead of the next outcome it sends, as a gathered statement's precede all of its own.
A new path that runs a body by collecting its outcomes into a list is a place no request can pause inside; one that streams them must restore what the body changed on the session in a `finally` the client abandoning the batch reaches too.
Continuation adds: when `TryFrameDepth == 0` and `ContinueOnError` is set, a statement-terminating error is captured into a local and — after the `finally` — the cursor is advanced to the next statement boundary (the same recovery scan the TRY-caught and deferred-name paths use), `@@ERROR` (`connection.LastErrorNumber`) is set to the error number, and a `SimulatedErrorOutcome` carrying the exception (and a **`RowReturning`** flag, below) is `yield return`ed before `yield break`.
This path deliberately does **not** touch `InFlightError` / `ErrorSignaled` — those are TRY/CATCH-only state; outside a TRY the error goes to the client, not a CATCH block.

**Batch-aborting errors** — a path sits *before* the statement-terminating one and stops the whole batch (emit the one error, set `BatchContext.BatchAborted`, `DispatchStatementsUntil` breaks on the flag, **no** cursor-recovery scan).
Two kinds:
- **Bind-class name-resolution misses** (`IsBatchAbortingNameResolution`: Msg 208 invalid object, 207 invalid column, 209 ambiguous column, 4104 unbindable multi-part identifier, 4121 unfound column/function, 195 unrecognized function), which reach run time from a statement [batch compilation](#batch-compilation) deferred.
  Raised in a procedure or dynamic batch, one ends that batch — a `BEGIN … END` block around the failing statement included (`SimulatedSqlException.EndedCalledBatchIn`) — and only the caller carries on (probed 2026-09-28 against SQL Server 2025).
  Real SQL Server aborts the remaining batch (probe-confirmed: `SELECT 1; SELECT * FROM missing; SELECT 2` streams `1`, surfaces one Msg 208, never runs `SELECT 2` — contrast Msg 3701 / 8134 / a severity-16 RAISERROR, which continue).
- **Any other compile error of a deferred statement** (`IsDeferredCompileError`) — a type check, a grouping rule, a table hint, a derived table's column names — which real meets recompiling the statement once its table exists (`CREATE TABLE t2 (a int); INSERT t2 VALUES (1, 2); PRINT 'after'` never prints; probed 2026-09-26 against SQL Server 2025).
  Like the name-resolution set, a `TRY` in the same scope doesn't catch it, while one raised by a called procedure or dynamic batch is caught (`CaughtByTryFrame`), an `IF` or a block between the two making no difference (probed 2026-12-29).
- **A run-time severity-15 error** — a row count's Msg 127, 1014, 1031, 10742, 10743 or 10744 — ends the batch too, but a `TRY` catches it.
  A negative `TOP`'s Msg 127 leaves an open transaction alone and, ending a statement that writes, earns its Msg 3621, out of a procedure or dynamic batch too; the others roll the transaction back, or doom it when caught, as under `XACT_ABORT ON` (probed 2026-09-26 and 2027-01-01 against SQL Server 2025).
- **An uncaught `THROW`** (`SimulatedSqlException.TerminatesBatch`, set by the THROW factories).
  Real SQL Server's `THROW` terminates the batch even though it shares class 16 with a *continuing* `RAISERROR` — probe-confirmed (`… RAISERROR('x',16,1); INSERT; THROW 50001,'y',1; INSERT` runs two inserts, aggregates Msg 50000 + 50001, and skips the third).
  The flag on the exception is what distinguishes the two.

Skipping the recovery scan is load-bearing: it kills the **abandoned-mid-parse cascade** — the error is thrown mid-parse (e.g. inside a DacFx `SELECT * FROM (…) AS [_results] OPTION (USE HINT('FORCE_LEGACY_CARDINALITY_ESTIMATION'))`), and the scan would otherwise stop on the OPTION clause's leading `USE` token and re-dispatch `USE HINT(…)` as a `USE <database>` statement → spurious Msg 911 / 319 / 102.
Regression: `BatchErrorRecoveryTests` (both `SqlServerSimulator.Tests` and `.Tests.SqlClient`).

**Classification** — `IsStatementTerminating`: continue when `ex.Class is >= 11 and <= 16 && ex.Number != 1205`, or for a `RAISERROR` through severity 19 (`WITH LOG`), after which real's batch carries on too (probed 2026-09-28 against SQL Server 2025), unless the error is batch-aborting (name-resolution set or `TerminatesBatch`, checked in an earlier branch).
Severity ≤ 10 are informational (not raised as errors — they flow to `InfoMessage`); severity ≥ 17 are batch/connection-terminating → abort; deadlock (Msg 1205, class 13) is the one in-range exception → abort (its class-13 rollback fires first).
The reachable batch-aborting cases are the few errors of class 17 and up (Msg 8631, a linked server's Msg 7215, `KILL`'s and `RAISERROR`'s session-ending ones), deadlock (concurrent sessions), `NotSupportedException` (any unmodeled feature; it propagates out of the stream to the caller / wire top-level `catch`), the name-resolution set, and an uncaught THROW.

**In-process rendering** — `SimulatedDbCommand` + `SimulatedDbDataReader` convert the outcome stream to exceptions ([`data-reader.md`](data-reader.md) has the reader detail).
`ExecuteNonQuery` / `ExecuteScalar` drain the whole batch (all side effects persist), then throw one `SimulatedSqlException` whose `Errors` collection aggregates every statement error in batch order, followed by the batch's informational messages (`SimulatedSqlException.Aggregate`; a lone error with no messages is rethrown as-is — see [`errors.md`](errors.md#the-message-stream)).
`ExecuteScalar` returns the first result set's first value only when the batch produced no error.
The reader surfaces errors **positionally**: a row-returning statement's error (SELECT / VALUES — `SimulatedErrorOutcome.RowReturning`, set from the leading token via `StatementContext.LeadingKeywordReturnsRows`) throws on the first `Read` and the reader survives to the next result set; a non-row-returning error (INSERT / UPDATE / DELETE / DDL) throws eagerly on the advance onto it (`ExecuteReader` or `NextResult`), matching how SqlClient surfaces an error token that no COLMETADATA precedes — and what lets EF Core's no-OUTPUT modification batches, which never call `Read`, still observe a failure.
Reader `Dispose` drains the batch's remaining statements (side effects persist) and swallows their errors.

**Wire framing** — `StreamOutcomesAsync` has an arm for `SimulatedErrorOutcome`: write the error token(s) via `WriteErrors`, then a DONE carrying `DONE_ERROR` OR'd with the normal more/final bit.
See [`tds-endpoint.md`](tds-endpoint.md).

A `SELECT` that errors mid-scan (`SELECT 10/id …`) sends the rows ahead of the failing one first, as on real.

Continuation is what `SET XACT_ABORT ON` suspends: under the option a statement-terminating run-time error ends the batch and rolls the transaction back instead of continuing, and caught by a `TRY` frame it leaves the transaction doomed — see [`transactions.md`](transactions.md#set-xact_abort).

### Procedure and dynamic-SQL bodies

A procedure or dynamic-SQL body runs on past a statement-terminating error the way a batch does: `PRINT 'p1'; SELECT 1/0; PRINT 'p2'` sends `p1`, the error and `p2`, and the caller carries on after the `EXEC` (probed 2026-09-24 against SQL Server 2025).
The body inherits continuation when its caller continues and has no `TRY` open (`ContinuesCalledBatch`), and its errors travel up among its outcomes to whichever front door renders them.
An open `TRY` in the caller catches the body's first error and abandons the rest of the body.
An `INSERT … EXEC` body runs on the same way, its later result sets inserted ([`dml.md`](dml.md#insert--exec)).
An error that ends the batch — an uncaught `THROW`, an `XACT_ABORT`-promoted error — ends every caller's batch too, while a name-resolution miss ends only the body's (`EndedCalledBatch`, above).
A trigger body continues the same way, but it starts under `XACT_ABORT ON`, so only an error that option exempts gets to — see [`triggers.md`](triggers.md#errors-in-a-trigger-body).

Whatever a statement sent before an error that ends it reaches the client first, as real streams it: the dispatch wrapper collects a statement's outcomes as they arrive and sends them, with the messages it queued and any trigger body's output (`ProducedOutcomes`), ahead of the error on every path.
That is what keeps a body's `PRINT`s and result sets ahead of the `CATCH` that caught its error, and a trigger body's ahead of the firing statement's error.

A body's return status and `sp_executesql`'s are in [`programmable.md`](programmable.md#stored-procedures).

## TRY/CATCH + ERROR_*() + live @@ERROR + THROW
`BEGIN TRY ... END TRY BEGIN CATCH ... END CATCH` blocks parse via `Simulation.TryCatch.cs:ParseTryCatch`.
TRY and CATCH aren't reserved keywords (contextual identifiers), so the BEGIN dispatch site peeks the next token: `Tran`/`Transaction` routes to `TryParseBeginTransaction`, `TRY` (unquoted) routes here, `ATOMIC` is Msg 10782 in a module that isn't natively compiled ([`memory-optimized.md`](memory-optimized.md)) and Msg 102 in an ad hoc batch, anything else falls through to `ParseBeginBlock`.
Probed against SQL Server 2025.

**Catch boundary mechanism.**
`DispatchOneStatement` is split into an outer wrapper + a `DispatchOneStatementCore` iterator (yield-return inside try/catch isn't legal in C#, so the wrapper's `StatementLifecycle.Run` collects Core's outcomes into a list as they arrive and runs the C# `try { ... } catch (SimulatedSqlException ex) { ... }` around that, the TRY frame being one route of the catch's `RouteError`).
On catch: captures into `BatchContext.InFlightError` (struct: number / message / severity / state / line / procedure), sets `BatchContext.ErrorSignaled = true` so `IsSkipping` picks it up, writes `Connection.LastErrorNumber = ex.Number` (backs live `@@ERROR`), then advances the cursor forward to the next statement boundary (`IsStatementBoundary`-token / `;` / EOB) so the outer dispatch loop can resume cleanly instead of re-dispatching the same partially-parsed statement (which infinite-loops).
Successful statements clear `LastErrorNumber` back to 0.
**This is exception-handling for actual error handling, not control-flow-via-exceptions** — the in-band signal "now run CATCH" still flows through the existing skip-mode flag plumbing.

**Scope tracking.**
`BatchContext.TryFrameDepth` counts active TRY *bodies* (decremented when CATCH starts, since CATCH isn't inside its own TRY).
`BatchContext.CatchDepth` counts active CATCH bodies (gates `THROW;` re-raise legality and the in-CATCH detection for `ERROR_*()`).
`BatchContext.InFlightError` is set on catch and read by the error-functions; nested TRY/CATCH saves+restores it around inner CATCH dispatch — if the inner CATCH re-throws (`THROW;`), the throw propagates through the outer TRY's still-active wrap which captures the re-thrown error into `InFlightError`, so the restore is gated on "is the post-CATCH state still signaled" (don't restore if so — the outer wrap already updated to the re-thrown values).

**ERROR_*() scalars** (`Parser/Expressions/ErrorFunctions.cs`): zero-arg `ERROR_NUMBER` / `ERROR_MESSAGE` / `ERROR_SEVERITY` / `ERROR_STATE` / `ERROR_LINE` / `ERROR_PROCEDURE`.
All return typed NULL outside a CATCH; inside one they project the captured fields — `ERROR_MESSAGE()` as `nvarchar(4000)`, `ERROR_PROCEDURE()` as `nvarchar(128)`.
A procedure, dynamic batch, function or trigger a CATCH calls reads the caller's error too, unless a CATCH of its own is running (`SimulatedDbConnection.EnclosingCatchError`, probed 2026-10-02 against SQL Server 2025).
A `RETURN`, or a `GOTO` out of the block, ends a TRY or CATCH body like any other block.
The `CaughtError` captures the caught exception's *resolved* `LineNumber` / `Procedure`, so `ERROR_LINE()` and `ERROR_PROCEDURE()` report exactly what the exception carries — the procedure's name as its invocation spelled it inside a stored-procedure body (see [`errors.md`](errors.md)), NULL for top-level / dynamic-SQL scopes.
Line-number semantics (statement-start for runtime/bind, token line for syntax, CREATE-relative for proc bodies) live in [`errors.md`](errors.md).

**THROW statement** (`Simulation.Throw.cs`): two forms, both raise `SimulatedSqlException` (caught at the wrap boundary if in a TRY, propagates out of the batch otherwise).
THROW is a **contextual** keyword in SQL Server's grammar (not in the reserved list — introduced with TRY/CATCH in SQL Server 2012, can still be used as a column alias / variable / identifier).
The dispatch case-matches `UnquotedString u when u.Span.Equals("THROW", ...)` rather than going through `ReservedKeyword`; `IsStatementBoundary` has a parallel UnquotedString branch so the post-dispatch cursor-normalization recognizes it.
Statement adjacency requires `;` before THROW (probe-confirmed: `select 1 throw 50000, 'msg', 1` is parsed as `SELECT 1 AS throw` then Msg 102 on the trailing `50000`, while `select 1; throw 50000, 'msg', 1` works).
- **`THROW;`** (no args) — re-raise current error from enclosing CATCH.
  Reconstructs the exception from `InFlightError` (number / message / severity / state) — a re-raised severity-14 error is class 14 again (probed 2026-10-02).
  Outside CATCH → **Msg 10704** verbatim.
  Compile-time check: fires even from un-taken IF branches (same pattern as Msg 178 / Msg 135) — but the check is **lexical**: a bare `THROW` inside a CATCH whose TRY body succeeded (the CATCH skip-parses) is legal, so the skip-dispatch branch bumps `CatchDepth` too (SSMS's Select-Top-1000 server-properties batch has exactly that shape).
- **`THROW <number>, <message>, <state>;`** — raise new error.
  Each arg is a full `Expression` (so literals, `@variables`, casts, etc. all work).
  Severity is fixed at class 16 regardless of number — probe-confirmed (`THROW 50001, 'custom', 7` reports Class 16, State 7).
  NULL on any arg surfaces a generic raised error; real SQL Server has more specific paths but apps rarely hit them.

**Live @@ERROR.**
`LastErrorExpression` reads `runtime.Batch.Connection.LastErrorNumber`, which a caught error sets like any other; which statements reset it is under [`@@ERROR`](#variables-declare--set--select-v--expr).

**Grammar edges.**
- `BEGIN TRY` and `END CATCH` each leave `@@ERROR` and `@@ROWCOUNT` at 0, where a block, an `IF` or a `WHILE` leaves what its last statement did (probed 2026-12-29).
- A construct below a failed statement of a `TRY` is passed over whole (`PassTryCatchOver`).
- Behind an `EXEC` with no semicolon between, `THROW` is that call's argument: `EXEC LogError THROW` passes `'THROW'` and the error isn't raised again (probed 2026-12-31 against SQL Server 2025).
- A bare `THROW` raises the error as its own statement's (`SimulatedSqlException.Reraised`): an enclosing `TRY` catches it, a missing name's included, and uncaught it rolls back under `XACT_ABORT` whatever its severity, and without it where the error was raised under the option, a trigger's among them, would have rolled back by itself (Msg 245, 628) or had doomed the transaction (Msg 266), with no Msg 3998 after it, which a `THROW` with arguments does leave (probed 2026-12-29).
  It leaves `@@ERROR` at 0, in the `CATCH` around it and in the next batch, where one with arguments leaves its number (probed 2026-12-29).
- Empty TRY body (`BEGIN TRY END TRY ...`) → **Msg 102** ("Incorrect syntax near 'try'") — probe-confirmed wording.
  Empty CATCH body is legal.
- TRY / CATCH are case-insensitive contextual identifiers (`BEGIN TrY ... END try ...` works).
- `BEGIN TRY` must be matched by `END TRY BEGIN CATCH ... END CATCH` — the parser strictly enforces this two-pair shape.
- Statement-level atomicity preserved in CATCH: a multi-row INSERT failing on row N rolls back its partial heap writes via the existing undo log before the caught error materializes (CATCH sees zero rows in the dest).
  The IF/WHILE skip-mode plumbing also composes: an `IF 1=0 BEGIN TRY ... END CATCH` skip-dispatches the TRY body (no runtime errors fire) and CATCH never activates.
- Transactions: caught errors don't auto-rollback explicit transactions (matches real SQL Server's XACT_ABORT OFF default).
  The standard `IF @@TRANCOUNT > 0 ROLLBACK` idiom in CATCH works.
  Under `SET XACT_ABORT ON` the same caught error leaves the transaction **doomed** — `@@TRANCOUNT` unchanged, `XACT_STATE()` reading `-1`, and the next statement that writes refused with Msg 3930; see [`transactions.md`](transactions.md#set-xact_abort).

**Fidelity gaps.**
- **ERROR_LINE() / ERROR_PROCEDURE()** report the exception's resolved line / procedure (see [`errors.md`](errors.md)); residuals there (tokenizer-thrown multi-line literals; UDF/TVF/trigger/view bodies) are narrow.

## `RAISERROR`
`RAISERROR (msg, severity, state [, arg]…) [WITH option[, option]…]` — fires an error of the supplied severity / state, or surfaces an informational message at severity ≤ 10.
`msg` is either an inline format string (`varchar`/`nvarchar` literal or `@variable`) or a numeric `msg_id`; the per-arg substitution machinery is a C-runtime-style printf subset shipped via `Parser/MessageFormatter.cs`.

**Severity routing** (probe-confirmed against SQL Server 2025):
- Severity 0-10 → informational.
  Doesn't throw; doesn't enter TRY/CATCH; doesn't update `@@ERROR` unless `WITH SETERROR` forces it to 50000.
  NULL / negative severity treated as 0.
- Severity 11-18 → catchable error.
  Throws `SimulatedSqlException` with `Number=50000`, `Class=severity`, `State=state`.
  Caught by enclosing TRY/CATCH; outside TRY/CATCH it ends its statement and the batch runs on — severity 15 included, though every other severity-15 error is real's parse phase (probed 2026-10-02).
- Severity 19 and up → Msg 2754 ("Error severity levels greater than 18 can only be specified by members of the sysadmin role, using the WITH LOG option") unless a sysadmin — or the in-process default session, which passes every server-scope gate — writes `WITH LOG`.
  Severity 19 then raises like 11-18; 20 and up ends the connection ([below](#raiserror)).

**State**: a NULL variable is 0, a negative state reports 1, and anything past 255 wraps modulo 256 — 300 reports 44 (probed 2026-09-24 against SQL Server 2025; real doesn't raise).

**The control arguments** — message, severity and state — take no `NULL` keyword (Msg 156) and a numeric literal there must be an `int` (Msg 1080, echoing `16.5` or `2147483648`); the severity and state take no string literal (Msg 102) (probed 2026-10-02 against SQL Server 2025).

**The message** — inline, registered or `THROW`'s — keeps at most 2,047 characters, the first 2,044 and `...`, whatever a substitution's width asked for; `ERROR_MESSAGE()` then reads 2,047 (`Simulation.CapRaisedMessage`, probed 2026-10-02).
Msg 105's echo of an unclosed literal is cut the same way.

**Format-specifier coverage** (`%[flags][width][.precision][length]type`):
- Types: `%s` (string), `%d` / `%i` (signed int), `%u` (unsigned int — negative int32 renders as uint32), `%o` (octal), `%x` / `%X` (hex lower/upper), `%%` (literal `%`).
- Length modifiers: `l` or `L` (no-op — SQL Server's long is 32-bit), `h` (a smallint or tinyint and nothing else, read unsigned by `%hu` / `%hx`; refused for `%s` with Msg 2787), `I64` (bigint and nothing else: an int argument is Msg 2786, as a bigint is for bare `%d`).
  A numeric literal argument past `int` or with a fraction arrives as `bigint`, truncated, and a negated one inside `int`'s range (`-2147483648`) is an `int`.
- A binary argument to an integer specifier reads as the big-endian integer its last four bytes spell — `%x` of `0x0102030405` is `2030405` — and is refused by `%I64` and `%h` (probed 2026-10-02).
- Width / precision / flags: right-align (default), `-` left-align, `0` zero-pad, `+` and a space sign a non-negative `%d` / `%i`, `#` prefixes a nonzero `%o` with `0` and a nonzero `%x` / `%X` with `0x` / `0X` (zero padding going after the prefix), `.N` for string precision (max chars from source) and for an integer's minimum digit count (which turns `0` off), `*` for either taken from the next argument.
  Each flag is written at most once; a repeat is Msg 2787 (flags probed 2026-10-02 against SQL Server 2025).
- NULL substitution: renders the literal text `(null)` regardless of specifier; same for missing args (more specifiers than supplied args).
  Extra args beyond the specifier count are silently ignored.
- Unsupported specifier letters (`%c`, `%p`, `%f`, trailing lone `%`), and a `.` with neither digits nor `*`, raise Msg 2787 echoing the format string from the `%` to its end.
  Real SQL Server's `%c` rejection was a probe surprise — it's documented in older references but not in SQL Server 2025's runtime.
- Arg-type mismatch raises Msg 2786 with the 1-based parameter index ("The data type of substitution parameter N does not match the expected type of the format specification").
- A substitution that isn't an integer (bit excluded), a string or a binary is Msg 2748 naming its type and its position among all the arguments — whether a specifier reads it or not, except a decimal, which is refused only when read.
- More than 20 substitution args raises Msg 2747 ("Too many substitution parameters for RAISERROR. Cannot exceed 20 substitution parameters") — applied even when the format string has no specifiers.

**msg_id matrix**: a numeric `msg_id` reads the message registry `sp_addmessage` fills (see [`catalog-views.md`](catalog-views.md#system-procedures-over-the-registries)).
- `msg_id = 50000` (the synthesized id for the inline-string form) or `msg_id < 13000` → Msg 2732 ("Error number N is invalid. The number must be from 13000 through 2147483647 and it cannot be 50000"), including a NULL id typed as an integer, which reads as 0.
- A registered id formats the message's text for the language of the session and takes the message's own severity for a negative literal severity; a `NULL` literal message is the empty message.
- Any other numeric id → Msg 18054 ("Error N, severity S, state T was raised, but no message with that error number was found in sys.messages. If error is larger than 50000, make sure the user-defined message is added using sp_addmessage").
  `ERROR_NUMBER()` reads 18054, but `@@ERROR` reads the id asked for at severity 11 and up or `WITH SETERROR` (`SimulatedSqlException.AtAtErrorNumber`, probed 2026-10-02), and so it does past a message its arguments don't fit, 50000 for an inline one's Msg 2786 or 2787 (probed 2026-12-29).
  Below severity 11 a `TRY` on the stack loses either refusal: nothing is sent, no `CATCH` runs and the batch goes on, `@@ERROR` at 0 in the `TRY` itself and the number in a procedure it called (probed 2026-12-29).
  Real's own system rows (about 16,750 per language) are not carried, so a system id such as 13001 lands here.
- Inline-string form (`RAISERROR('text', …)`) always uses msg id 50000.
- `FORMATMESSAGE(msg_number, …)` formats a registered message, or for an unregistered number returns the terse text `Error: {id}, Severity: {severity}, State: 1. (Params:)…` (probed 2026-09-30 against SQL Server 2025).
- A `THROW` message is read for `%` escapes as an operating-system message template, not as `RAISERROR`'s format (probed 2026-09-30 against SQL Server 2025): `%%`, `%.`, `%!` and a percent before a space send the character after it, `%0` vanishes, `%n` sends a line break then its own `n`, and any other `%` — `%d`, `%s`, a digit, a letter, a trailing one — leaves the message empty (`Simulation.FormatThrowMessage`).
  An empty message goes out on the wire as one space, which a `CATCH` never sees (`ERROR_MESSAGE()` is empty).
  A bare `THROW` sends every entry of an error real raised as several — `3728` then `3727` for a constraint drop, `5011` then `5069` for `ALTER DATABASE` — each as it was, the caught one last.

**WITH options**: comma-separated list after the closing `)`; any other word is Msg 195 state 4 (`'bogus' is not a recognized option.`, probed 2026-10-02).
`LOG` raises Msg 2778 ("Only System Administrator can specify WITH LOG option for RAISERROR command") for a session that is neither a sysadmin nor an `ALTER TRACE` holder, and otherwise writes the error log at any severity, a caught error included, as a registered message marked `@with_log` does without it → [`catalog-views.md`](catalog-views.md#the-sql-server-error-log).
`NOWAIT` sends an informational message to the client at once, with whatever the batch sent before it: over the wire the packet goes out short, and in process a reader on a result set ahead of it returns while the batch has yet to run on (`SimulatedError.SendsNow`, timed 2026-12-27 against SQL Server 2025).
An error's, at severity 11 and up, goes out with its packet as without the option.
`SETERROR` is the load-bearing option for severity ≤ 10: it forces `@@ERROR` to 50000 for the next statement to read; without it, sev ≤ 10 leaves `@@ERROR` untouched.

**Grammar restriction**: `msg` / severity / state / sub args accept only literals, signed numeric literals, `@variable` references, and — as a substitution — `NULL` or an `@@` variable such as `@@SERVERNAME`; arbitrary expressions (`CAST(...)`, function calls, arithmetic) raise Msg 102 at parse time, as does an `@@` variable anywhere else (probed 2026-12-27 against SQL Server 2025).

**Severity 19 and up** takes `WITH LOG` (Msg 2754 without it), and `WITH LOG` takes a sysadmin — which the in-process default is, as it passes every server-scope gate.
**Severity 20 and up ends the session** (probed 2026-09-25 against SQL Server 2025): the raised error arrives followed by Msg 2745 (`Process ID n has raised user error 50000, severity 20. SQL Server is terminating this process.`), Msg 596 at severity 21 and the severity-20 Msg 0 `A severe error occurred on the current command.  The results, if any, should be discarded.`; the transaction rolls back, no `CATCH` intercepts it, the rest of the batch never runs, and the connection is closed once the command has delivered it — `SimulatedDbConnection.SessionEnding`, read by the command wrapper, and over the TDS endpoint the socket closes too.
A command on the closed connection is then SqlClient's `InvalidOperationException` (`ExecuteReader requires an open and available Connection. The connection's current state is closed.`), as it is for any connection that isn't open.

**Fidelity gaps** (modeled deviations):
- `WITH LOG` writes the SQL Server error log alone: real on Windows writes the Windows event log too, which a Linux server doesn't have.
- System-message ids registered in real SQL Server's `sys.messages` (e.g. `RAISERROR(13001, 16, 1)` surfaces the system "file name" message text) fall through to Msg 18054 here.
- Severity ≤ 10 messages are informational and flow to `SimulatedDbConnection.InfoMessage` (verified for both `RAISERROR('m', 10, 1)` and `RAISERROR('m', 0, 1)`) rather than being raised — matching the severity table above.
  Severity 10 arrives with class 0, as every severity-10 message does on real; severities 1-9 keep their number (probed 2026-09-23).
  The behavioral effects (TRY/CATCH skip, `@@ERROR` via SETERROR) are preserved alongside the delivered text.
- `NOWAIT` is structurally ignored (no streaming model); real SQL Server flushes the buffer immediately.

## `PRINT`
`PRINT <expression>` parses + evaluates the operand and delivers the text to `SimulatedDbConnection.InfoMessage`, the simulator's stand-in for `SqlConnection.InfoMessage` (`DbConnection` defines no such event, so the shape is mirrored rather than inherited).
Each message is its own event, in its place among the batch's results — see [`errors.md`](errors.md#the-message-stream).
The evaluation isn't a no-op: operand-side errors still surface — `PRINT 'val=' + 5` raises Msg 245 because the `+` operator's int-side promotion tries to parse `'val='` as int (probe-confirmed against SQL Server 2025).

Probe-confirmed semantics:
- `PRINT NULL` and `PRINT ''` deliver a message whose whole body is a single U+0020 space — real emits exactly one character rather than an empty message.
- `PRINT` resets `@@ROWCOUNT` to 0 — applied by the dispatcher after the parser returns.
- The operand converts implicitly to `nvarchar`, so `xml`, `sql_variant` and the CLR types (`hierarchyid`, the spatial pair, a user type) are Msg 257 and `image` / `rowversion` Msg 206 as the batch compiles (probed 2026-10-02 against SQL Server 2025).
- Skip-mode (un-taken IF, after BREAK / CONTINUE / RETURN) suppresses operand evaluation entirely, so an error-bearing operand in a skipped branch doesn't fire.
  Standard pattern: parse the expression unconditionally to advance the cursor, then gate `expression.Run` on `!batch.IsSkipping`.
- Rollback doesn't undo a PRINT (real SQL Server's InfoMessage stream is non-transactional too), and the simulator's delivery is likewise outside the undo log.
- The message truncates at **8000** characters, or **4000** when the operand is one of the national string types (`nvarchar` / `nchar` / `ntext`).
  Real delivers exactly that many characters and drops the rest without a warning.

### The operand admits only scalar expressions

`PRINT` has no column scope and no rowset scope, so real refuses both a name and a subquery there, in whichever order the left-to-right reading meets them:

- A name — bare, bracketed or dotted — is **Msg 128**, class 15 state 1: `The name "a.b" is not permitted in this context. Valid expressions are constants, constant expressions, and (in some contexts) variables. Column names are not permitted.`
  The name is rendered as written, double-quoted, with brackets stripped.
- A subquery at any depth, a function argument or a `CASE` arm included, is **Msg 1046**: `Subqueries are not allowed in this context. Only scalar expressions are allowed.`
- `PRINT bbb + (SELECT 1)` reports Msg 128 and `PRINT (SELECT 1) + bbb` reports Msg 1046 — the reading order decides, not the construct.

Both are settled while parsing (`ParserContext.ScalarOnlyOperand` arms the recording; `Expression.Counted` notes the first reference and `ParseSubqueryRejectingNextValueFor` refuses a subquery), so an un-taken `IF` branch and a module body at CREATE raise where real raises.
A name the parser turns into a function call is withdrawn from the record at the same seam that un-counts it, which is why `PRINT DB_NAME()` still prints.

### Non-string operands

The rendering is the implicit conversion to a character string real applies, not a bare cast:

| Operand | Rendering |
| --- | --- |
| `datetime` / `smalldatetime` | style 0 — `Aug  6 2026  1:45PM` |
| `date` / `time` / `datetime2` / `datetimeoffset` | the type's own ISO layout — `2026-08-06`, `13:45:12.1234567`, `2026-08-06 13:45:12.345`, `2026-08-06 13:45:12.3450000 +05:30` |
| `money` / `smallmoney` | two decimals — `1.00` |
| `float` / `real` | style 0 — six significant digits, scientific with a three-digit exponent outside `[1e-4, 1e6)`: `1.23457e+018`, `1.234e-006`, `1e+006`, and `123456` unchanged |
| `binary` / `varbinary` / `image` | `0x`-prefixed hex, not style 0's byte reinterpretation |
| everything else | the ordinary coercion to `varchar` |

## `WAITFOR DELAY`
`WAITFOR DELAY '<time>'` and `WAITFOR DELAY @variable` block the calling thread on a cancellable wait, matching real SQL Server's "blocks the connection" semantics.
Operand grammar is strict (matches probe of SQL Server 2025): only a varchar/nvarchar string literal or an `@-variable` reference; `cast(...)`, an integer literal and a bare `NULL` literal fail at parse (Msg 102/156), and any word but `DELAY` / `TIME` after `WAITFOR` is Msg 155 (probed 2026-10-02).
The operand is a time of day as real's `datetime` conversion reads one (`TryParseWaitForTime`, probed 2026-09-28 and 2026-10-02 against SQL Server 2025): surrounding blanks ignored, `h:m[:s[.fff | :fff]]` with any number of digits per field, minutes and seconds under 60, at most three fraction digits, and an optional `AM` / `PM` (`12 AM`, `00:00:00.01AM`); a date part, a bare number or `'00:00:00.0001'` is out.
- A literal is read while the batch compiles, so a malformed one is **Msg 148** with nothing in the batch run, from an untaken branch too.
- A variable is read as it runs: a non-MAX string one failing the same grammar is the conversion's **Msg 241**, which ends the batch, and a MAX one is Msg 241 whatever it holds; an `int` / `smallint` one counts days and waits nothing; a `datetime` one waits its time of day; any other type — `time`, `datetime2`, `float`, `tinyint`, … — is **Msg 9815** (`"Waitfor delay and waitfor time cannot be of type time."`), which ends only its statement.
Empty string and NULL-valued variable both silently succeed as zero delay.
`@@ROWCOUNT` resets to 0.
Skip-mode suppresses the sleep entirely (an `IF 1=0 WAITFOR DELAY '00:00:10'` returns instantly).

**`WAITFOR TIME`** reads its operand exactly as `DELAY` does — the same grammar, the same Msg 148 / 241 / 9815 / 102 refusals, the same Msg 443 inside a function — and waits until the server's clock next reads that time of day (probed 2026-10-10 against SQL Server 2025).
- The clock is `GETDATE()`'s, the server's local time — UTC in the simulator, so the time is compared with UTC, never the host's zone.
- A time already passed today waits until tomorrow, however recently it passed: a target 5 ms behind the clock, or an `'hh:mm:ss'` truncating a moment just past, waits the day around, while one 300 ms ahead waits about 300 ms — real honors the milliseconds.
- An empty string, an `int` / `smallint` variable and `'00:00:00'` are midnight, so they wait until then, while a NULL-valued variable of any accepted type returns at once — unlike `DELAY`, where empty and NULL are alike a zero wait.
- A `datetime` variable's date is ignored; only its time of day counts.
- `@@ROWCOUNT` resets to 0, an open transaction is untouched, and `sys.dm_exec_requests` reports `command` and `wait_type` `WAITFOR`, all as for `DELAY`.

The day-around arithmetic is `Simulation.WaitForTimeDelay`, held to a fixed clock by `WaitForTimeDelayTests` (Tests.Internal), since the engine reads the live clock and has no injectable one; the public tests build their targets from `GETDATE()` a few hundred milliseconds ahead and prove a passed target's day-long wait by cancelling it.

Cancellation and `CommandTimeout` below apply to both forms.
**Cancellation**: an `ExecuteReaderAsync` caller's `CancellationToken` *is* observed — the sleep waits on the per-execution `CancellationTokenSource`'s handle (see [`tds-endpoint.md`](tds-endpoint.md#mid-stream-attention-cancel)), so a token cancelled 400 ms into a 5-second `WAITFOR` ends the wait at 400 ms and aborts the batch at the statement boundary (a trailing `SELECT 42` in the same batch doesn't run).
The cancelled execution then surfaces as **Msg 0** (`SimulatedSqlException`) from `ExecuteReader` / `ExecuteNonQuery` / `ExecuteScalar` and their async forms — the exception real SqlClient manufactures for an attention, so a caller can't mistake a cancelled batch for a legitimately empty answer.
A token already cancelled *before* execute, and one observed while draining an already-open reader, both keep the ADO.NET base class's `TaskCanceledException` — matching real, which reserves the Msg 0 shape for the mid-execution case.

**`CommandTimeout`** is enforced in-process by the same machinery: `BeginExecutionScope` arms the execution's cancellation source with `CancelAfter`, so an expiry aborts through the identical safe-point path and surfaces **Msg -2, Class 11, State 0** (`Execution Timeout Expired.  …` — SqlClient's own wording, double space included).
The cause is recovered from a flag `CancelExecution` sets rather than a second token, so a caller-driven cancel stays Msg 0 while a deadline expiry reports Msg -2.
The default is **30 seconds** (SqlClient's) and `CommandTimeout = 0` is infinite.
The clock stops while a `SELECT` waits on its reader to read the rows it sent, and each read that resumes the statement rearms it in full, since SqlClient counts only the time a call spends waiting on the server ([`data-reader.md`](data-reader.md#rows-go-out-as-the-reader-reads-them)).
Probe-confirmed against SQL Server 2025: the connection stays usable afterwards and an **open transaction survives** the timeout (`@@TRANCOUNT` unchanged), the same shape a cancel has under the default `SET XACT_ABORT OFF` — see [`transactions.md`](transactions.md).
The wire path needs none of this: SqlClient enforces its own `CommandTimeout` client-side by sending an attention, which the endpoint already answers.

**Enforcement is at safe points, not a hard deadline.**
A timeout is observed at a statement boundary, a `WHILE` iteration, during a `WAITFOR` wait, and inside a statement at the row loops' polls: each row a join level reads from its left ([`joins.md`](joins.md#joindriver)), every 32nd row of a fold's leftmost source — which every row any `SELECT`, `INSERT … SELECT`, aggregate, sort or window reads passes through, whatever produced it — each iteration of a recursive CTE, each row of a quadratic window frame, each row an `UPDATE` / `DELETE` / `MERGE` walks, and each row an `OFFSET` passes over.
The poll's cost and why it strides are on `BatchContext.PollCancellation`.
Inside a statement the cancellation raises the same Msg -2 / Msg 0 marked as an attention (`SimulatedSqlException.IsAttention`): no `TRY` frame catches it, it ends the batch, and the interrupted statement rolls back like any failed one — so an interrupted `INSERT … SELECT` inside an open transaction leaves the transaction open with the earlier statements' rows, and under `SET XACT_ABORT ON` the transaction rolls back (all four probed 2026-09-27 against SQL Server 2025 through SqlClient 7.0.2, with a one-second timeout on a nine-way cross product).

**A body inside a statement ends that statement.**
Between two statements of a function, procedure, trigger or dynamic-SQL body, and at a `WHILE` iteration inside one, the cancellation raises the attention rather than quietly ending the body (`BatchContext.CancelledAtStatementBoundary`), since a quiet stop would hand the caller a function that returned a half-computed value or let a trigger's statement commit.
So a function looping per row ends its calling `INSERT`, which rolls back; a trigger's cancel rolls back its firing statement; and a procedure's already-completed statements keep their work while the one interrupted rolls back (all probed 2026-09-30 against SQL Server 2025 through SqlClient 7.0.2).

**What the next command sees** (probed 2026-09-30): `@@ROWCOUNT` and `@@ERROR` read 0 whatever ran before the cancel, a `SET` option the batch changed stays changed, its temp tables stay, and a `GLOBAL` cursor the cancelled batch declared is gone while one an earlier batch declared survives open and positioned — `SimulatedDbConnection.SettleCancelledExecution` applies all of it, with the `XACT_ABORT` rollback, for both front doors.
A cancel that ended a write — an `INSERT`, `UPDATE`, `DELETE`, `MERGE` or `SELECT … INTO`, outside a trigger and with `XACT_ABORT` off — is followed by Msg 3621 at line 1, which the in-process exception lists after its Msg -2 / Msg 0 as SqlClient's synchronous path does; SqlClient leaves it out when a transaction began during the batch, and so does the in-process surface (the wire shape is in [`tds-endpoint.md`](tds-endpoint.md#mid-stream-attention-cancel)).
A `SELECT … INTO` whose load is cancelled leaves its new table behind, empty, as an error ending the load does.
