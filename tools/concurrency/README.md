# Concurrency runner

Checks what several sessions do to each other, which a test of one statement at a time can't see: who waits for whom, what a read returns around another session's open transaction, and whether anything is lost, doubled or out of order.
It is in the solution, so every build compiles it, but it isn't a test project; run it after a change to locking, to a read or write path, or to the seek cache.

```
dotnet build tools/concurrency -c Release
dotnet tools/concurrency/bin/Release/net10.0/ConcurrencyRunner.dll scenarios
dotnet tools/concurrency/bin/Release/net10.0/ConcurrencyRunner.dll stress 20
```

Building it rebuilds the simulator along with it, so a run measures the working tree.
Both modes exit 1 when something is wrong.

## `scenarios`: scripted, compared with real

Each scenario under `scenarios/` is a script of steps taken by named sessions.
It runs on the simulator over its TDS listener, and what every step did is compared with what SQL Server 2025 answered, which is committed beside it in the `.real` file.
So a run needs no server; most of it is waiting, so it takes about as long on any machine, somewhat longer than the main test suite.

| Option | Meaning |
| --- | --- |
| `<file>.txt …` | Only these files, rather than every one. |
| `--only <regex>` | Only the scenarios whose name matches. |
| `--all` | Print every transcript, not only the ones that need a look. |
| `--capture` | Ask the real server again and rewrite the `.real` files. Needs `SLT_SERVER`, the connection string the [sqllogictest runner](../sqllogictest/README.md) uses, for a login that can create databases; it works in `zz_concurrency_0` to `_5` and leaves them there, empty. |

A captured answer carries a fingerprint of its scenario's steps, so an edited scenario reads `NOT CAPTURED` until it is captured again.

### Writing one

```
## a deleted key is waited on
S: create table t (k int primary key); insert t values (1), (2)
A: begin tran; delete t where k = 1
B: select k from t order by k
waits
A: rollback
```

| Step | Meaning |
| --- | --- |
| `S: <sql>` | Setup, on a connection of its own; silent unless it fails. |
| `A: <sql>` to `F: <sql>` | That session runs the batch. One that waits on a lock is reported as waiting and finishes under a later step. |
| `A~2: <sql>` | The session opens a reader and reads two rows, leaving the rest unread. `A+` reads on to the end, `A!` cancels and closes it. |
| `A?` | Waits for that session's batch to finish. |
| `O: <sql>` | A query from outside; `{A}` is session A's id. |
| `locks`, `waits` | The locks the sessions hold and wait for, and who waits behind whom. |
| `known: <why>` | The simulator is known to differ here, and which part of the docs says so. It is reported if it stops differing. |

A heading with holes stands for every combination of their options: `## {write} / {end}` with `@write: delete = delete t where k = 1` and `@end: commit = commit` lines, a step's `{write}` and `{end}` taking the option's text.

Whether a statement waits is read from the server's own list of waiting tasks rather than from elapsed time, so a scenario takes milliseconds and doesn't depend on the machine's speed.
Only a statement that neither finishes nor waits on a lock, a `WAITFOR` or a long computation, is timed: it counts as waiting after 0.7 seconds.

## `stress [seconds] [seed]`: random, checked against rules

Sessions run random statements at once, in process, against rules that hold whatever the interleaving, the first by itself for a third of the time and then all of them together:

- writers that only roll back never show in any read, at `READ COMMITTED` or above, over a narrow table, one of many pages, a heap and one whose rows share clustered keys;
- while other sessions move some rows' keys and commit, a read with an `ORDER BY` returns its rows in order and each row that stays put once; at `REPEATABLE READ` none comes twice, and at `SERIALIZABLE` they are all there;
- a key that transactions only ever delete and put back is met once by every read and every kind of cursor, whichever way its index runs;
- workers taking rows off a queue by a cursor never get the same one, nor deadlock;
- every increment finds its rows and stays, through a join, a `MERGE` or the first rows of a body as well, whatever a transaction that rolls back had taken away;
- a key a transaction moved its row off can't be inserted until it ends;
- a `SERIALIZABLE` transaction that reads twice, one key or a range, is answered alike, and an upsert under `HOLDLOCK` never meets a duplicate key;
- each command of the threads that share one connection answers as it would alone, a read ending with its last row, and none leaves a lock behind;
- under foreign keys, cascading or not, no child is left without its parent, and none loses an update to a cascade;
- nobody hangs, and the only error is a deadlock's.

The seed fixes the statements each session runs, not how the sessions interleave, so a failure doesn't replay by its seed alone.
To pin one down, narrow the run to the table and statements that failed, and once the order of events is clear, write it as a scenario.
