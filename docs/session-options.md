# Session `SET` options

`Simulation.Set.cs` parses every `SET <option>` form from one closed accept-list; the options with an effect are handled by name there and the rest are accepted and discarded.
This doc is the catalog of which ones carry state, when a `SET` takes effect, and how far it reaches.
The option-specific behavior lives with its feature: `IMPLICIT_TRANSACTIONS` in [`transactions.md`](transactions.md#set-implicit_transactions), `CURSOR_CLOSE_ON_COMMIT` in [`cursors.md`](cursors.md#set-cursor_close_on_commit), `DEADLOCK_PRIORITY`'s victim choice in [`locking.md`](locking.md#cycle-detection), `XACT_ABORT` in [`transactions.md`](transactions.md#set-xact_abort), `QUOTED_IDENTIFIER` in [`grammar.md`](grammar.md), `TEXTSIZE` / `DATEFIRST` / `LANGUAGE` / `CONTEXT_INFO` in [`scalars.md`](scalars.md).

## When a `SET` applies

Two clocks, probed against SQL Server 2025:

- **Parse time** — `QUOTED_IDENTIFIER`, the `ANSI_DEFAULTS` bundle's share of it, `PARSEONLY` and `FIPS_FLAGGER` ([below](#fips_flagger)).
  These apply as the batch parses, so they reach statements textually after them whatever the control flow, and a `SET` in a never-taken branch still counts.
  Because a whole batch parses before any of it runs, what the batch's `@@OPTIONS` reads for `QUOTED_IDENTIFIER` is the value its **last** such `SET` leaves, even at a read written ahead of it, and the last `SET PARSEONLY` decides whether any of the batch runs (probed 2026-09-28).
  A dynamic batch's own hold for it and the batches it runs, and go back as it ends (probed 2026-12-31).
  The simulator parses and runs statement by statement, so `Simulation.ScanParseTimeOptions` reads the batch's tokens ahead of running it, for a batch whose text names one of the options.
- **Run time** — everything else: a `SET` applies as it runs, so the batch's compile walk and an un-taken branch leave it alone, and a statement ahead of it runs under the old setting (probed 2026-09-26).
  `RecordSessionStateOption` records the on/off ones; the value-taking ones are handled beside it.

## How far a `SET` reaches

A procedure, trigger or dynamic-SQL body's `SET` applies inside the body and reverts when the body returns, the caller's value restored by `SimulatedDbConnection.SessionOptionScope` at each invocation seam and around a parameterized ad-hoc command (which SqlClient sends as `sp_executesql`).
That holds for `ANSI_PADDING`, `ANSI_WARNINGS`, `ARITHABORT`, `ARITHIGNORE`, `CONCAT_NULL_YIELDS_NULL`, `NUMERIC_ROUNDABORT`, `ANSI_NULL_DFLT_ON` / `_OFF`, `IMPLICIT_TRANSACTIONS`, `CURSOR_CLOSE_ON_COMMIT`, `NOEXEC`, `DEADLOCK_PRIORITY`, `XACT_ABORT`, `ROWCOUNT`, `DATEFIRST`, `DATEFORMAT`, `NOCOUNT`, `TEXTSIZE` and `STATISTICS IO` / `TIME` (probed 2026-09-28: a procedure setting five of the ANSI toggles reads `@@OPTIONS` 9568 inside and the caller 5432 after), and for `LANGUAGE`, `LOCK_TIMEOUT`, the transaction isolation level, `FMTONLY` and `IDENTITY_INSERT` (probed 2026-10-04), and `NO_BROWSETABLE` (probed 2026-12-28).
`ANSI_NULLS` and `QUOTED_IDENTIFIER` are the exceptions: a procedure or trigger body ignores its own `SET` of them, running under the setting captured when the module was created, while dynamic SQL applies them to its own batch.
A function body may `SET` those two — and nothing else, Msg 443 refusing the rest — and ignores them the same way (probed 2026-10-04).
`PARSEONLY` in a procedure, trigger or function body refuses the `CREATE` with Msg 1059, at line 0 wherever the `SET` sits (probed 2026-09-28).

On a MARS connection each request works on its own copy of every one of these, published as its response ends, so the last request to finish wins, and `sys.dm_exec_sessions` reports the published values — see [`tds-endpoint.md`](tds-endpoint.md#mars-multiple-active-result-sets).

## Lists and refused forms

A comma list of on/off options (`SET NOCOUNT, XACT_ABORT ON`) applies every one as it would alone, `NOEXEC` last so the options beside it still take effect, and `SET STATISTICS IO, TIME ON` takes a list too (probed 2026-10-04 against SQL Server 2025).

An on/off option given any other value is Msg 102 state 4 naming the option (`SET NOCOUNT maybe` is near `'nocount'`), `SET @@x = …` is Msg 137 state 1 naming `@@x` — but a built-in `@@` function there is Msg 102 at it (`SET @@ROWCOUNT = 5`) — and an isolation level outside the five is Msg 102 at it (probed 2026-10-02 and 2026-10-04 against SQL Server 2025).
The value-taking options refuse a value their grammar has no slot for (probed 2026-10-04):

- `LOCK_TIMEOUT` takes an `int` literal alone, a sign allowed, and `QUERY_GOVERNOR_COST_LIMIT` a number alone; anything else — a string, NULL, a variable, a value past `int` — is Msg 102 state 3 near the option's name in upper case.
- `TEXTSIZE` takes no variable (Msg 102 at it); `ROWCOUNT` takes an integer variable, any other type — a string holding a number, a decimal — being Msg 507.
- `DATEFIRST` given a string or NULL is Msg 2743 state 3, `DATEFORMAT` and `LANGUAGE` given a number or NULL Msg 2743 state 2, and `DEADLOCK_PRIORITY` given NULL or a string other than its three names Msg 2755; each ends only the statement.
- `SET OFFSETS keyword [, …] ON | OFF` parses and is discarded; `SET FIPS_FLAGGER` takes `'ENTRY'`, `'FULL'`, `'INTERMEDIATE'` or `OFF`, another level being Msg 102 state 3 at it.
- A `SET SHOWPLAN_*` in a procedure, function or trigger body refuses the `CREATE` with Msg 1067 state 1 at line 0, and one on or off must be the batch's first statement — Msg 1067 state 1 at line 0 after another statement or under an `IF` or `WHILE`, at the `BEGIN TRY`'s line inside a `TRY` — where a bare scalar `DECLARE` doesn't count and a `BEGIN … END` block may hold it; turning one on must also stand alone, in no list (state 1) and with nothing after it (state 2).
- `SET IDENTITY_INSERT`'s refusals (Msg 1088, 8105, 8106, 8107) name the table as written and end the batch (`EndingBatch`).

## `@@OPTIONS`, `SESSIONPROPERTY` and `sys.dm_exec_sessions`

`@@OPTIONS` (`OptionsExpression`) carries `IMPLICIT_TRANSACTIONS` 2, `CURSOR_CLOSE_ON_COMMIT` 4, `ANSI_WARNINGS` 8, `ANSI_PADDING` 16, `ANSI_NULLS` 32, `ARITHABORT` 64, `ARITHIGNORE` 128, `QUOTED_IDENTIFIER` 256, `NOCOUNT` 512, `ANSI_NULL_DFLT_ON` 1024, `ANSI_NULL_DFLT_OFF` 2048, `CONCAT_NULL_YIELDS_NULL` 4096, `NUMERIC_ROUNDABORT` 8192 and `XACT_ABORT` 16384; a fresh SqlClient session reads 5432.
`NOEXEC`, `PARSEONLY` and `DEADLOCK_PRIORITY` have no bit.
`SESSIONPROPERTY` answers only its documented seven and NULL for the rest — `IMPLICIT_TRANSACTIONS`, `CURSOR_CLOSE_ON_COMMIT` and `ANSI_NULL_DFLT_ON` included (probed 2026-09-28).
`sys.dm_exec_sessions` / `sys.dm_exec_requests` report `ansi_null_dflt_on`, `deadlock_priority`, and `ansi_defaults`, which reads 1 only while all seven options the bundle sets are on, so a SqlClient session — whose login turns `IMPLICIT_TRANSACTIONS` and `CURSOR_CLOSE_ON_COMMIT` back off — reads 0.
For the session reading it, `sys.dm_exec_sessions`' `quoted_identifier` — and the `QUOTED_IDENTIFIER` part of `ansi_defaults` — is the value its batch began with, a `SET` inside the batch reaching only the next one (probed 2026-10-06 against SQL Server 2025).

## What a session starts with: `user options` and the login's language

Probed 2026-10-17 against SQL Server 2025, a session a login opens — in-process, over TDS, or again at a pooled reset — starts with two server-level defaults, which `SimulatedDbConnection.StartLoginSession` applies:

- The `user options` bits the login doesn't settle itself: with it at 517 a SqlClient session reads `@@OPTIONS` 5944 (5432 + `NOCOUNT`), at 192 5624 and at 10240 13624, and sqlcmd's ODBC session the same bits over its own 5176 — so `ARITHABORT`, `ARITHIGNORE`, `NOCOUNT` and `NUMERIC_ROUNDABORT` join, `CURSOR_CLOSE_ON_COMMIT` and `ANSI_NULL_DFLT_OFF` don't, and bit 1 shows nowhere.
  The ANSI group, `QUOTED_IDENTIFIER` and `IMPLICIT_TRANSACTIONS` are taken to be the login's like those two, and `XACT_ABORT` to join like `NOCOUNT`; neither was probed, a server-wide `IMPLICIT_TRANSACTIONS` or `XACT_ABORT` being too disruptive to the shared reference.
  A session already open keeps what it had.
- The language the client's login names (SqlClient's `Current Language`), else the login's default, with its `DATEFIRST` and `DATEFORMAT` as `SET LANGUAGE` moves them; a pooled reset starts it there again, and a language the server doesn't have refuses the login with Msg 4019 and Msg 18456 (the error log's state 17).
  The login response's language ENVCHANGE and Msg 5703 name it.
  A login made without `DEFAULT_LANGUAGE` — `CREATE LOGIN` or `sp_addlogin` — keeps the server's `default language` (a langid) as its default, as does `sp_defaultlanguage` without one, while a login made before keeps its own.

## `ARITHIGNORE` and `ARITHABORT`

Probed 2026-09-28 against SQL Server 2025, a divide by zero, an arithmetic overflow (Msg 8134, 220, 232, 8115) or a math function's invalid operation (Msg 3623: `SQRT(-1)`, `LOG(0)`) under each pairing of `ANSI_WARNINGS` and `ARITHABORT`:

| `ANSI_WARNINGS` | `ARITHABORT` | Real |
| --- | --- | --- |
| on | either | the error ends its statement, and the batch runs on; Msg 3623 ends the batch and rolls back, as under `XACT_ABORT` |
| off | off | NULL, then Msg 3606, 3607 or 3622 after the statement's rows ([`errors.md`](errors.md#the-message-stream)); under `ARITHIGNORE ON` the NULL alone, but for Msg 3622 |
| off | on | the error ends the batch and rolls the transaction back as under `XACT_ABORT` — a procedure's error ends its caller's batch, and a `TRY` that catches it is left with a doomed transaction (`Simulation.ApplyXactAbortPromotion`) |

So `ARITHIGNORE` only reaches the NULL-answering pairing (`BatchContext.AbsorbsArithmeticFault`), a write storing the NULL included, as does negating a type's minimum (`-CAST(-2147483648 AS int)`, probed 2026-10-02), a math function (`MathFunction`, probed 2026-12-29) and the condition of an `IF` or a `WHILE`, whose notice comes ahead of its body (probed 2026-12-30).
**Not modeled yet**: a function's `int` argument out of range (`LEFT('abc', 99999999999)`) raises there, where real's is NULL.
`SESSIONPROPERTY('ARITHIGNORE')` is NULL, as for the other options outside its documented seven.

## `ANSI_DEFAULTS`

Sets `ANSI_NULLS`, `ANSI_NULL_DFLT_ON`, `ANSI_PADDING`, `ANSI_WARNINGS`, `CURSOR_CLOSE_ON_COMMIT`, `IMPLICIT_TRANSACTIONS` and `QUOTED_IDENTIFIER` together, on or off — the first six as it runs, `QUOTED_IDENTIFIER` as it parses (probed 2026-09-28: 5432 → 5438 on, 4096 off).

## `ANSI_NULL_DFLT_ON` / `ANSI_NULL_DFLT_OFF`

What a `CREATE TABLE` column stating neither `NULL` nor `NOT NULL` gets (`Simulation.DefaultsColumnsToNull`): nullable under `ANSI_NULL_DFLT_ON`, `NOT NULL` under `ANSI_NULL_DFLT_OFF`, and with both off the database's `ANSI_NULL_DEFAULT` — tempdb's, off, for a `#temp` table.
Setting either on turns the other off; setting one off leaves the other alone, so `SET ANSI_NULL_DFLT_ON OFF` alone already makes columns `NOT NULL` under a database whose option is off.
An alias type's own nullability wins, a computed column's follows its expression, and the rule reaches no other column source: a table variable, a table type, `ALTER TABLE … ADD`, `ALTER COLUMN` and `SELECT … INTO` keep their own (all probed 2026-09-28).
The database's `ANSI_NULL_DEFAULT` is read as the batch compiled: one an `ALTER DATABASE` changes in the same batch reaches only later batches (`BatchContext.CompiledAnsiNullDefaults`, probed 2026-09-28).

## `ANSI_NULLS OFF` in a comparison

A plain `=` or `<>` takes a NULL for a value only beside a written `NULL` or a variable, where the equality of an `IN`, of `= ANY` and its like and of a simple `CASE` does whatever it compares: `id NOT IN (k, 9)` keeps the row whose `k` is NULL, which `id <> k` doesn't (probed 2026-12-30 against SQL Server 2025, 100 conditions).
An index seeks the constants of an `IN` list; a variable, which may hold a NULL to match, is compared row by row.

## `ANSI_PADDING OFF` at `CREATE TABLE`

A table, `#temp` table, `ALTER TABLE … ADD` column or `SELECT … INTO` created under `SET ANSI_PADDING OFF` keeps it per column (`HeapColumn.IsAnsiPaddingOff`), all probed 2026-10-06 against SQL Server 2025:

- `sys.columns.is_ansi_padded` reads 0 for every column but the Unicode ones, and `COLUMNPROPERTY(…, 'UsesAnsiTrim')` 0 for the single-byte string and binary ones (`sql_variant` keeps 1).
- A bounded `varchar` / `varbinary` stores a written value without its trailing spaces / zero bytes, down to one, so `''` stays empty and `'  '` keeps one space; `max` types and the Unicode ones store as written.
  Real leaves the zero bytes of a converted `decimal` alone (probed 2026-12-30), which are dropped here.
- A nullable `char` / `binary` stores as its variable-length twin under the same trimming, `''` becoming one space, and reads back unpadded while every surface still names it `char(n)` (`CharSqlType.PaddingOffForm`); a `NOT NULL` one pads as usual.
- `SELECT … INTO` copies a `varchar` value untrimmed but stores a `char` value trimmed, and a column copied from a trimming `char` keeps trimming whatever the session says; `ALTER COLUMN` pads again; a table variable always pads.

## `NOEXEC`

While on, each statement compiles — the batch's compile still raises what compiling raises, Msg 207 on a known table's missing column — but nothing runs: no rows, no messages, no `PRINT` / `RAISERROR`, no DDL, no variable assignment, no `USE`, and a deferred missing object raises nothing.
`SET NOEXEC OFF` is the one statement that still runs, so `SET NOEXEC ON; SELECT 1; SET NOEXEC OFF; SELECT 2` returns only 2 (probed 2026-09-28).
The batch walks its statements in skip mode (`BatchContext.NoExecActive`, part of `IsSkipping`); `SET NOEXEC OFF` consults `SkipsForControlFlow`, the skip mode short of it, so one in an un-taken branch still doesn't run.
Over TDS each statement walked still sends the DONE naming its kind, a write's with a count of 0 — see [`tds-endpoint.md`](tds-endpoint.md#per-statement-done-tokens).

## `SHOWPLAN_TEXT` / `SHOWPLAN_ALL` / `SHOWPLAN_XML`

While one is on, a batch compiles as under `NOEXEC` — raising what compiling raises, running nothing, its `SET SHOWPLAN_* OFF` the one statement that runs — and answers its statements' plans in place of their results (probed 2026-10-26 against SQL Server 2025), which is what SSMS's estimated plan reads.
`SHOWPLAN_XML` answers one row in one `Microsoft SQL Server 2005 XML Showplan` column, the batch's ShowPlan document; `SHOWPLAN_TEXT` sends each statement holding a query in a `StmtText` result of its own, the statements between them gathered in one; `SHOWPLAN_ALL` sends a row each in its eighteen columns.
A statement holding a query takes its Query Store shape's element (`Simulation.AppendShowPlanStatement`), the rest real's type read off their leading tokens (`ASSIGN`, `PRINT`, `EXECUTE PROC`, `SET ON/OFF` …), and a `DECLARE` that initializes nothing is left out as real folds it into a neighbor's text (`Simulation.Showplan.cs`).
Which switch is on is session state (`SimulatedDbConnection.Showplan`); a batch under one records its statements as they compile (`BatchContext.ShowplanStatements`), and the plan caches stand down beside it as they do beside `NOEXEC`.

## `PARSEONLY`

While on, a batch is checked for syntax alone: a syntax error (class 15) is reported, and binder errors and the batch itself are not.
It applies as the batch parses, so the batch that sets it runs none of its statements — those ahead of the `SET` included — and a batch turning it off runs (probed 2026-09-28).

## `DEADLOCK_PRIORITY`

Takes `LOW` (-5), `NORMAL` (0), `HIGH` (5) or an integer in -10..10, from a literal, a quoted string or a variable of an integer or string type, a NULL variable reading as `NORMAL`; anything else — 11, `MEDIUM`, 2.5 — is Msg 2755.

## `FIPS_FLAGGER`

A level other than `OFF` makes a batch's compile send a warning, class 0, for each non-ANSI construct it reads, in the order real's parser meets them and ahead of anything the batch runs or a compile error it raises (probed 2026-10-17 against SQL Server 2025 at all three levels).
The level applies as the batch parses, so the statements after the `SET` in its own batch are flagged, a `SET` turning it on flags itself — naming its own line, sent at the next statement's — and one turning it off nothing; a batch running on a plan it compiled before sends nothing again.
The warnings are collected on the walk's `BatchContext.FipsWarnings`, each under the position real's lexer meets it at, and sent as the walk ends.

- **Msg 1021** names a statement: `PRINT`, `RAISERROR`, `THROW`, `RETURN`, `GOTO`, `WAITFOR`, `USE`, `CHECKPOINT`, `KILL`, `DBCC`, `RECONFIGURE`, `READTEXT`, `BREAK`, `CONTINUE`, `EXECUTE` (an `INSERT … EXEC`'s source among it), `EXECUTE AS`, `WITH`, `SET` (state 50 for an on/off option, 1 for the rest, never `SET @x`), `BEGIN` / `SAVE TRANSACTION`, `TRUNCATE TABLE`, `DROP` and `DROP INDEX`, `UPDATE STATISTICS`, `ENABLE` / `DISABLE TRIGGER`, `BACKUP DATABASE`, `CREATE` (`CREATE OR ALTER` among it) and `ALTER` of a database, procedure or function, `ALTER TABLE` / `INDEX`, and `CREATE INDEX`, `TRIGGER`, `SCHEMA`, `TYPE`, `SEQUENCE`, `SYNONYM`, `ROLE`, `USER` and `LOGIN` — and above `ENTRY`, `DEALLOCATE`.
  `SELECT`, the DML verbs, `CREATE TABLE` / `VIEW`, `DECLARE`, `COMMIT` / `ROLLBACK`, `GRANT` / `REVOKE` / `DENY`, a block, a `TRY` and an `IF` without `ELSE` aren't flagged; an `IF` is flagged at its `ELSE` and a `WHILE` once its body is read, at the line the parser reads on at, both naming line -1.
  A statement's warning goes out at its start, or — for the ones whose warning follows the name they read (`SET`, `DROP` — `DROP INDEX t.ix` after the `t` —, `TRUNCATE`, `EXECUTE` of a procedure, `GOTO`, `WITH`, `CHECKPOINT`, `ALTER INDEX`, `BACKUP`, `CREATE` and `ALTER DATABASE`, and the `CREATE`s of a sequence, synonym, role, user or login) — after that name, and then only if the statement reads without error.
- **Msg 1022** names a clause: `TOP` on a `SELECT`, `INSERT` or `UPDATE` (state 62, every level; a `DELETE`'s or `MERGE`'s isn't flagged), following the token after its count, and under `ENTRY` `CASE`, which `COALESCE` and `NULLIF` count as (state 6).
- **Msg 1024** names a function in lower case: `convert` and `try_convert` below `FULL` (state 5), `current_timestamp` and `current_date` under `ENTRY` (state 6); `CAST`, `ISNULL`, `IIF` and the rest aren't flagged.
- **Msg 1025** names an identifier longer than 18 characters at every level — state 1, or 2 bracketed, a double-quoted one unflagged, a variable never — at the line of the statement holding it (`ParserContext.NoteNonAnsiIdentifier`).
  Each occurrence is flagged, a name a module's `CREATE` gives included, and a module body's warnings at its `CREATE` name the module.

## `STATISTICS IO`

Probed 2026-09-28 against SQL Server 2025 through the `.vs/edge-probe` differential harness, whose `diffcase.py` blanks the figures: the message shape, presence and order match real, and the figures are the simulator's own.

- **What reports.**
  Each statement that read or wrote a table sends one Msg 3615 per table after it completes — a query's after its DONE, a write's ahead of it, an `IF` / `WHILE` condition's ahead of the branch it chose, a write's ahead of the triggers it fires — and a statement that failed, or touched no table, sends none.
  A write whose `OUTPUT` returned rows sends them after the rows' DONE and closes with a second DONE counting the rows written, as real does only while a statistics option reports.
  A scalar function's or view's reads count in the calling statement; a multi-statement function's body reports nothing, and the caller reports its scan of the return table under a table variable's `#` + 8-hex name.
  A procedure's, trigger's and dynamic batch's statements report for themselves, attributed to the module as its errors are (`IoStatistics`, `SimulatedDbConnection.StatementIo`).
- **Names.**
  A table by its bare name, a `#temp` table by its padded internal name, a table variable by its `#` + 8-hex one; a trigger's `inserted` / `deleted` are never listed, except that an `INSTEAD OF` trigger's read of them is a `Worktable` line and the firing statement lists one too.
- **Work tables.**
  `Worktable` (with `Workfile` ahead of it for a hash join) lists with no scans and no reads where real's plan sorts or hashes: an `ORDER BY` or window ordering a single table's key or index doesn't already supply (a bounded `TOP` sort lists none), a `GROUP BY` / `DISTINCT` its keys don't already group or make distinct, `UNION` / `INTERSECT` / `EXCEPT`, a `MERGE`, a cursor fetch, and a query's hash join — a write's joins are nested loops on real and list none.
  The tests (`Selection.IoWorktables.cs`) approximate real's plan choice from the one table's keys, since the simulator sorts and hashes either way.
- **Order.**
  The most recently first-touched table first, which is real's order for an `INSERT … SELECT` (target first), a nested-loop join (inner first), a `MERGE` (target, `Worktable`, source) and a sort or hash over what it read (`Worktable` first).
- **Figures.**
  A scan counts one, a seek one per key it probes except a single lookup of a whole unique key or index, which counts none as on real; a logical read is one heap page the read entered, and a row an `INSERT` writes one more, so a seek that finds nothing reads none where real reads its B-tree's depth; a LOB read is one LOB-chain page decoded, save a parked value's ([`heap-storage.md`](heap-storage.md)), which real keeps in its row.
  `DATALENGTH` decodes a value off its chain, so a `varchar` / `nvarchar` / `varbinary(max)` or `json` value real stores off its row behind an in-row root (over 8,000 bytes, or pushed off to fit) counts its LOB pages where real reads the length off the root and counts none, in the select list and in `WHERE` alike; real counts one for an `xml` value and for any value of a `large value types out of row` table, and the simulator counts at least one there too (probed 2026-12-05 against SQL Server 2025).
  Closing it takes a length-only read of a stored column, which no column resolver offers: a value reaches an expression only decoded.
  Page counts are approximate besides: `LEN` of a 100,000-byte value reads 4 LOB pages on real and 13 here, one per chain page.
  Physical and read-ahead reads are always 0: after `DBCC DROPCLEANBUFFERS` real reports a physical read for the first scan, and the simulator, having no disk, has no cold cache to model.

Cost when off: each scan or seek tests `SimulatedDbConnection.StatementIo` once and each row a local for null, and the LOB reader bumps a per-heap counter; the index sqllogictest replay measured no difference (61.0 s / 61.3 s against 60.1 s / 62.9 s with the change stashed).

## `STATISTICS TIME`

Probed 2026-09-28 against SQL Server 2025.

- **Msg 3613** (`SQL Server parse and compile time: `, then `   CPU time = n ms, elapsed time = n ms.` on its own line) goes out for each compile: a batch's, ahead of its first output and at the line of its last top-level statement (-1 when that is a `TRY`); a procedure's and a trigger's on every call, at the body's last statement's line and naming the module; a dynamic batch's; a statement real compiles through simple parameterization (`BindErrorReport.IsSimplyParameterizable`) and one calling a user function, each ahead of its output.
  The batch that turns the option on sends no compile of its own, and a batch creating a procedure, function, trigger or view attributes its compile and its statement's time to the module.
- **Msg 3612** (a newline, ` SQL Server Execution Times:`, then `   CPU time = n ms,  elapsed time = n ms.`) follows every statement that closes with a DONE ([`tds-endpoint.md`](tds-endpoint.md#per-statement-done-tokens)) — a bare `DECLARE` and a label send none — an `IF` / `WHILE` condition each time it runs, `BEGIN TRY`, a `CATCH` entered and `END CATCH`, and an `EXEC` after its body; placed as `STATISTICS IO`'s lines are, after them.
  A statement its error ended reports after the error and ahead of Msg 3621; one whose error ended the batch reports nothing; the `SET` turning the option on or off reports nothing.
- **Figures.**
  Elapsed time is the statement's wall clock, truncated to the millisecond; CPU time is the same less what the session spent in `WAITFOR`, the simulator running a statement on one thread.
  A module's and a parameterized statement's compile report 0, the simulator compiling them as they run.

While either option is on the session skips the plan cache and the compiled-batch memo, so each batch compiles and reports.

## `SET FMTONLY ON`

SqlClient asks for a command's columns this way (`CommandBehavior.SchemaOnly`, `SqlBulkCopy`), and the engine itself for `sp_prepare`, `sp_describe_first_result_set` and an `OPENQUERY`'s columns.
Real walks the batch in its text's order and meets every statement once, whichever way it would have branched: both arms of an `IF`, a loop's body, a `CATCH`, what follows a `RETURN` or `GOTO`, and the bodies of the procedures and dynamic batches it calls (`Simulation.TreatmentUnderFmtOnly`, probed 2026-12-28 against SQL Server 2025).
A query or an `OUTPUT` clause answers its columns without a row, a variable takes its value (NULL where that would need a subquery, a user-defined function or a sequence, and none from a `SELECT @v = …` over a table), and nothing else has any effect or sends any message: not DDL, not `BEGIN TRAN`, not `EXECUTE AS`, not another `SET`.
So a `#temp` table the batch would create isn't there to be described (Msg 208, which no `CATCH` sees), and the idiom `IF 1 = 0 SET FMTONLY OFF` takes effect, until the procedure it stands in returns.
A batch that a missing name of its own ends leaves the option as the batch found it, alone among the options it set, while any other error, or one of a batch it called, leaves it on (`BatchContext.FmtOnlyAtStart`).

**Divergences:** real walks into its own system procedures, whose every query then answers (`sp_who` four times, `sp_helptext` with Msg 208 for its temporary table); here one that reports answers its result sets once, and any other nothing.
An `ELSE` after a lone `SET FMTONLY OFF` is passed over where real runs it.

## Not modeled yet

- A batch turning `PARSEONLY` on and then off around a statement over a missing table: real's outcome follows no rule the probes have pinned (probed 2026-10-19 against SQL Server 2025).
  `SET PARSEONLY ON; SELECT x FROM nowhere; SET PARSEONLY OFF;` reports the Msg 208 and leaves the option off; wrapped in `BEGIN TRY … END TRY` it reports nothing and leaves it on, the next batch unrun; with a `SELECT 'p'` ahead of the failing one it sends that row, then nothing, and leaves the option on.
  The simulator settles the option from the batch's last `SET` as it parses, as it does for every other batch, and reports the Msg 208.
- `ANSI_PADDING OFF` beyond a table's columns: real then drops the trailing blanks of a `char` variable or a catalog view's `char` column as it converts to `varchar` or `nvarchar` (`DECLARE @c char(5) = 'a'; SET @v = @c` leaves one byte, `sys.objects.type` in a `UNION` with `nvarchar` is `U`), though not a table's column or a literal; here they stay (probed 2027-01-01 against SQL Server 2025).
- `FIPS_FLAGGER`'s warnings real's own internal statements send: a second `ALTER TABLE` at line 1 after one adding a `CHECK` constraint, the `TOP` / `ORDER` of an `UPDATE STATISTICS`'s sampling queries, the second `CONVERT` or `TOP` of a statement real parameterizes or inserts into a table variable from, and a procedure's `CREATE PROCEDURE` and name as its first call compiles it — only the body's own statements are flagged then.
  Statements outside the probed set (`RESTORE`, `ALTER SCHEMA` …) aren't flagged, and a select-list alias repeated across a set operation's branches is flagged per occurrence where real flags the first (probed 2026-10-17 against SQL Server 2025).
- `STATISTICS XML` / `PROFILE` return plans beside each statement's results; they parse and are discarded, so no plan result set arrives.
- The `SHOWPLAN_*` plans carry no operator tree: real's operator rows and elements are its optimizer's (`|--Table Scan(OBJECT:(…), WHERE:(… = CONVERT_IMPLICIT(int,[@1],0)))`, costs and estimates in `SHOWPLAN_ALL` / `_XML`), so `SHOWPLAN_TEXT` leaves out the plan result set real sends after each query's text, `SHOWPLAN_ALL` the operator rows and `SHOWPLAN_XML` the `RelOp` tree and `StmtCond`'s nesting, its statements listed flat (probed 2026-10-06 and 2026-10-26 against SQL Server 2025).
  Not chased either: the slice of the batch text real reports as a statement's, which takes in the comments before it, its own or a neighbor's separator and a `DECLARE` with no initializer, and a procedure call's `StoredProc` element listing the body's statements.
- A statement under `SHOWPLAN_*` reading a table its batch creates is planned here, where real compiles it without the table — the `CREATE` doesn't run — and raises Msg 208 for the batch (probed 2026-10-26 against SQL Server 2025).
- `STATISTICS IO` lists nothing for a catalog view, where real lists the system base tables it read (`sysschobjs` …), and a system procedure's statements report nothing, where real's report each of its own (`sp_help`'s compile and a Msg 3612 per statement).
- `STATISTICS IO` orders a hash join's, an `EXCEPT`'s and a foreign-key check's tables by the simulator's own read order, which is not always real's (a hash join's build side first, a referenced table ahead of the written one), lists no `Worktable` for an `UPDATE` of a key column, where real's split-sort lists one, and lists one ahead of a `FAST_FORWARD` cursor's live read, where real lists the table alone.
  These follow real's plan: not chased.
- `FORCEPLAN`, `QUERY_GOVERNOR_COST_LIMIT`, `REMOTE_PROC_TRANSACTIONS` and `DISABLE_DEF_CNST_CHK` have no effect; `FORCEPLAN`, `REMOTE_PROC_TRANSACTIONS` and the `STATISTICS XML` / `PROFILE` switches are kept only for `DBCC USEROPTIONS` to list ([`dbcc.md`](dbcc.md#useroptions)) and for a cursor's declared options (`FORCEPLAN`, [`cursors.md`](cursors.md#set-options-and-set-rowcount)), and not reverted when a module body that set them returns.
  `FORCEPLAN`'s join order is the optimizer's to honor and shows only in a plan or in the order of rows no `ORDER BY` fixes: not chased.
