# The ADO.NET classes in process

What client code sees of `SimulatedDbConnection`, `SimulatedDbCommand`, their parameters and their reader apart from the data: states, events, refusals and what each `CommandBehavior` does.
The reader's values and typed getters are in [`data-reader.md`](data-reader.md), a parameter's value and declared type in [`casting.md`](casting.md) and [`plan-cache.md`](plan-cache.md), and a table for a parameter in [`table-valued-parameters.md`](table-valued-parameters.md#a-clients-parameter).

Everything here answers as SqlClient does over SQL Server 2025, compared 2026-12-27 by one program of some 200 small cases run through SqlClient 8.0.0 and in process; `ClientContractTests` keeps the answers.
Before that comparison 84 of 181 cases differed, though EF Core's 51,000 tests passed: they run through the network endpoint, where SqlClient itself keeps this contract.
Dapper's own suite, run in process, is what showed the gap.

## A connection's sessions

- `Open` begins a session and `Close` or `Dispose` ends it: an open transaction rolls back, a reader still open is closed first, and temporary tables, cursors, locks, `SET` options, prepared handles and the place in another database go.
  Opened again, the connection has a session as new as its first, under the same SPID, where SqlClient's pool would hand out one that `sp_reset_connection` had reset.
- A command another thread runs as the connection closes is cancelled and waited for, for ten seconds at most, since with its transaction rolled back under it the statements it had left would commit on their own.
- **The isolation level is the one thing that stays**, as it does on a pooled connection of real's, the network endpoint's reset included.
- Session state is in some 150 fields of the connection, so `ReopenedConnectionTests` changes every one of them by reflection and compares a reopened connection with a new one; a new field is reset in `BeginAnotherSession` or listed there with its reason.
- `StateChange` fires for each open and close, once.
  An exception its handler throws reaches the code that opened or closed the connection, where one an `InfoMessage` handler throws goes nowhere.
  A disposed connection can't be opened, a closed one can't begin a transaction, change its database or tell its version, and an open one can't be opened.

## Commands

- A command may be given another connection, or none, and its connection, transaction and text are judged as it runs; a transaction that has completed is no longer the command's.
- `SingleRow` and `SingleResult` decide what is read, not what runs: the rest of the batch runs and counts, its results and errors unseen.
  A `SingleRow` reader's second `Read` still throws an error that ends its result set.
  `SchemaOnly` runs the batch under `SET FMTONLY ON` and `KeyInfo` under `SET NO_BROWSETABLE ON`, together as a data adapter asks for them.
  Both are statements around the command's text (`SimulatedDbCommand.TextFor`), so `CREATE PROCEDURE` or a call without `EXEC` is refused there, and a batch that ends early or in a `--` comment leaves its option on for the session (probed 2026-12-29 with SqlClient 8.0.0).
  `CloseConnection` closes the connection with the reader, and at once where the command fails.
- A command with parameters is the statement of an `sp_executesql`, as SqlClient sends it: its temporary tables and `SET`s end with it, those read while parsing too, `@@NESTLEVEL` is 2 in it, a `SET LANGUAGE` is silent, a transaction it leaves open or doomed is Msg 266, and its text stands behind the parameters' declarations, so `CREATE VIEW` or any other statement that must be its batch's first is Msg 156 at the word after its verb (probed 2026-12-30 with SqlClient 8.0.0: 115 batches each run with a parameter).
- Output parameters and the return value reach a reader's caller once it is past the last result, or closed: read sooner an output parameter is empty, and any other as it was.
  One that a run-time error, a timeout or a cancel ends leaves them so, and one that doesn't compile returns them as they were sent, an output-only one NULL.
  A text's return value is `@@ERROR` as it ended, or the number of the error that kept it from compiling, as `sp_executesql` returns it (`SimulatedDbCommand.ReturnCode`, which the network endpoint sends too; captured 2026-12-27 from SQL Server 2025).
- `ExecuteNonQuery` fires one `InfoMessage` for all of a batch's messages, or none where an error's exception carries them; `ExecuteScalar` and a reader fire one for each as it comes.
  A message after an error ahead of the first result set joins that error's exception, and one behind where the caller stopped — closing the reader, or an error thrown from a later result — goes unheard (probed 2026-12-27 with SqlClient 8.0.0).
- `ExecuteScalar` reads the rest of the batch and throws the first error after its value, as SqlClient does from version 7 on; version 6 returned the value and dropped the error (probed 2026-12-27 with 6.1.3 and 8.0.0).
- A cancelled or timed-out command lists what SqlClient adds once the server acknowledges it (`Operation cancelled by user.`) where SqlClient does.
- **Whether a command may run beside an open reader is the connection string's to say**, as it is SqlClient's: without `MultipleActiveResultSets=True` a reader not yet closed, however far it has read, refuses every other command, transaction request and change of database, and with it the reader's own command alone.
  A connection never given a string has one that asks for it, which is what EF Core's lazy loading needs ([`data-reader.md`](data-reader.md#in-process-mars-overlapping-readers)).
  A test whose connection string is the application's thus meets the refusal the application would.
- `Prepare` refuses parameters whose type, size or precision was left to the value, and has no other effect.

## Parameters

- A parameter is in one collection at a time, an unnamed one is named `Parameter1` as it is added, and a text command naming one twice is Msg 134.
- `Precision` and `Scale` take through `IDbDataParameter`, which `DbParameter` implements by ignoring both: Dapper sets them so.
- `Size` left unset tells the value's length, and `Precision` and `Scale` a decimal's once the type is set to decimal.
- Asked its `DbType`, a parameter given a character or an array of them holds a string from then on, and one that has taken an output has the type of what it holds (probed 2026-12-30).
- An infinity or a NaN is refused as the server refuses it, whatever the text: Msg 8023 naming the parameter by its place in the request SqlClient makes, and Msg 8043 in a table's row; a bulk load's row is Msg 7339 (probed 2026-12-27).
  Real numbers a table-valued parameter 1 or now and then 2, by no rule found; it is 1 here.
  The refusal ends the transaction, whatever `XACT_ABORT` says.
- A table's row refused for anything else — a key, a constraint, a length — does so too where a procedure was called, whose `@@ERROR` is then 8061; for a text it goes by `XACT_ABORT` (probed 2026-12-27).

## Not modeled yet

- **`DbConnection.CreateBatch`**: `CanCreateBatch` is false, so a caller that asks falls back.
- **A `DbProviderFactory`**, and with it a data adapter or a command builder to make from the connection.
- **`GetSchema`**, whose metadata collections SqlClient reads from the catalog.

## Divergences

- A stored procedure's name with blanks around it is found.
- A reader neither closed nor read to its end refuses the next command until it is closed even once it has been garbage-collected, where SqlClient's connection notices that it is gone.
- Two commands on two threads without `MultipleActiveResultSets` can wait for one another, where SqlClient's fail in one of several ways: neither is meant to be used so.
