# Change data capture

Read this when working on the `sys.sp_cdc_*` procedures, the `cdc` schema and its change tables, `cdc.fn_cdc_get_all_changes_*` / `cdc.fn_cdc_get_net_changes_*`, the `sys.fn_cdc_*` functions, or any path that writes a table's rows.
Everything below was probed against SQL Server 2025 on 2027-01-01.

## Who captures, and when

Real's capture job reads the transaction log every five seconds, so a change reaches its change table some time after the commit.
Here the commit itself writes it there, before the client hears of it: a test reads its changes without waiting, and one that polls for them finds them at once.
Nothing depends on SQL Server Agent, which is stopped here; `sys.sp_cdc_scan` succeeds and has nothing to do.

- A write records a `CapturedWrite` in its transaction's undo log through `ChangeDataCapture.Insert` / `Delete` / `Update` / `Moves`, so a rollback, to a savepoint or whole, drops it with the rest.
  A write to a table without an instance pays one length check.
- `UndoLog.Commit` queues what is left on the database's `ChangeDataCapture` while the transaction's locks are still held, which makes the queue's order the order any one row was written in.
- `Simulation.CaptureQueued`, called after every commit, writes the change tables in a session of its own, so the writer needs no rights on them, its `@@ROWCOUNT` and open transactions are left alone, and a snapshot it holds doesn't see them.
  That session waits for no lock: where another one holds a change table, the rows stay queued until it lets go, and the next statement of any session takes them up.

The change tables, the functions and the five tables that describe them are ordinary tables and functions in an ordinary schema, made and read by T-SQL of the procedures' own, so catalog views, permissions, isolation levels and plans need nothing special for them.

## What a write leaves

| Write | Rows in the change table |
|---|---|
| `INSERT`, `DELETE` | one, `__$operation` 2 or 1, every captured column in the mask |
| `UPDATE` | two, 3 with the old values and 4 with the new, the mask naming the captured columns whose stored value changed |
| `UPDATE` that changed no captured column's stored value | none; a change of case alone is a change |
| `UPDATE` of a primary key column | a delete and an insert |
| `UPDATE` of several rows that changed a unique key's column in any of them | a delete and an insert for each of its rows |
| A cascade's rewrite of a referencing row | two, 3 and 4 |
| `MERGE`, a write through a view or a cursor, a trigger's write, a bulk copy, composable DML | what the same writes by themselves leave |

- **Order.** `__$command_id` counts the transaction's commands over every instance, an update's two rows sharing one; all of a statement's deletes come before its inserts.
  `__$seqval` numbers the writes, and where a clustered key moved it goes by the key instead, a delete ahead of an insert of the same key, so that a reader applying changes by `__$seqval` never meets a key twice.
- **Large values.** A `text`, `ntext` or `image` value is NULL in an operation 1 or 3, and a `max`, `xml` or `json` one is NULL in an operation 3 unless the update changed it.
- **Computed columns** are captured as NULL, `rowversion` as `binary(8)`, an alias type as its base type.
- **`max text repl size`** limits a large value a captured column takes, 65,536 bytes as the server ships: a longer one is **Msg 7139** and ends the statement, whatever the recovery model or the Agent's state.
  The stumbling block is real's own; `sp_configure 'max text repl size', -1` lifts it.
  A long value written before its table was captured stands, and an update of another column leaves it be.

## Reading changes

`cdc.fn_cdc_get_all_changes_<instance>` and `cdc.fn_cdc_get_net_changes_<instance>` are inline functions of the simulator's own text.
A range that isn't within the instance's validity (NULL, below its `start_lsn`, above the last captured LSN, or backwards) or an unknown row filter option is real's odd **Msg 313** at state 3, naming `cdc.fn_cdc_get_all_changes_ ... `.
The option is matched without regard to case or surrounding spaces.

A net change is settled from a key's first and last change in the range: an insert that ends deleted is nothing, one that stays is an insert, a last delete is a delete, and everything else is an update, a delete and an insert again included.
`all with mask` fills `__$update_mask` for the updates alone, from the changes of the range; `all with merge` reports 5 for what would be 2 or 4.

LSNs are `binary(10)` values of real's shape, rising with each commit, and comparable only within one database.
`sys.fn_cdc_map_time_to_lsn` and its inverse read `cdc.lsn_time_mapping`, which has a row for each captured transaction.

## Instances and their source

A table has at most two instances, each with its own columns and start.
`ALTER TABLE` of the source is free:

- a column added later is not captured, and one dropped reads NULL from then on;
- a captured column's new type is carried to the change table, with `required_column_update` set on its `cdc.ddl_history` row;
- `cdc.ddl_history` records the `ALTER TABLE` statements that added, altered or dropped a column, as written, and no others.

Refused while a table is captured: `TRUNCATE TABLE` (Msg 4711), renaming any of its columns (Msg 4928, which calls the column `REPLICATED`), dropping the key an instance goes by (Msg 22979), `WRITETEXT` / `UPDATETEXT` of a captured column (Msg 7138, 7137), and making it a temporal table's history (Msg 13521).
Dropping the table is allowed and takes its instances along, which real's capture does at its next scan.
The `cdc` tables refuse `DROP TABLE` and `ALTER TABLE` (Msg 3764) and `sp_rename` (Msg 15001), but take an index, a trigger or a write.

Tables that can't be captured: a history table (Msg 13571), a node or edge table (13927), one with a clustered columnstore index (35353), a memory-optimized one (41385) and one with an encrypted column among those to capture (11430); the last two are by real's message catalog, unprobed.

A role named by `@role_name` is created when it doesn't exist, and holds the `SELECT` on the functions that `public` holds otherwise.
For a caller that is no `db_owner` member, `sys.sp_cdc_help_change_data_capture`, `sys.sp_cdc_get_captured_columns` and `sys.sp_cdc_get_ddl_history` leave out the instances whose role it isn't in or whose columns it can't all select.

A backup carries the capture, and a restore under the name the database had keeps it; under another name it is dropped, unless `WITH KEEP_CDC` asks for it, which then has no jobs until `sys.sp_cdc_add_job` makes them (by the documentation).

## The jobs

The first table captured brings `cdc.<database>_capture` and `cdc.<database>_cleanup`, described in `msdb.dbo.cdc_jobs`, as the Agent's own procedures make them; each says that the Agent isn't running (Msg 22022 at severity 0), as real does over a stopped Agent.
`sys.sp_cdc_change_job`, `_add_job`, `_drop_job` and `_help_jobs` work on them, and `_start_job` / `_stop_job` are told the same.
They go with `sys.sp_cdc_disable_db` or the database, and `msdb.dbo.cdc_jobs` with the last of them.
No job ever runs: changes past their retention stay until `sys.sp_cdc_cleanup_change_table` is called.

## Divergences

- Real captures a DDL statement as its log scan reaches it, by which time the source may have changed again: two `ALTER COLUMN`s between scans set `required_column_update` on the first alone, and a type changed just ahead of the column's drop never reaches the change table.
  Each is captured here as it happens, which is what a running capture job sees of statements five seconds apart.
- A cascade of several parents' new keys is an update here; real writes that or a delete and an insert by the plan it chose, the same cascade turning with the statement's `WHERE`.
- `cdc.lsn_time_mapping` has no rows for transactions that captured nothing, which real adds for an enabling procedure, an update that changed nothing, and an idle scan.
- Dropping the key an instance goes by is one error, without the Msg 3609 of the DDL trigger real raises it from, so it leaves the transaction open; that trigger, `tr_MScdc_ddl_event`, isn't listed in `sys.triggers`.
- The placeholder functions `cdc.fn_cdc_get_all_changes_...` and `cdc.fn_cdc_get_net_changes_...`, `dbo.systranschemas` and the `cdc.sp_*` procedures real keeps for its own use aren't there.
- `sys.dm_cdc_log_scan_sessions` and `sys.dm_cdc_errors` are empty, there being no scan.
- A change table's column takes its source column's mask, the conservative reading: real's masks weren't probed.

## Not modeled yet

- `sys.sp_cdc_generate_wrapper_function`.
- The Agent's running jobs, and with them a retention that clears rows by itself.
