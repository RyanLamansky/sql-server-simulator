# Parity

What a real SQL Server answered, kept beside the scripts that asked, so that a change is compared with them on any machine, without a server and in about the time the main test suite takes.

```
dotnet run -c Release --project tools/parity -- transcripts            # every script
dotnet run -c Release --project tools/parity -- transcripts joins json --only '^(joins|json) 1' --show
dotnet run -c Release --project tools/parity -- grammar                # every vocabulary
dotnet run -c Release --project tools/parity -- grammar where --words 3
```

Both exit 0 when nothing differs but what is known to, and are parts of [the gate](../gate/README.md).

## `transcripts`: what scripts answer

`transcripts/<topic>.sql` holds cases, each a script of batches played in a database of its own over a connection of its own.
`<topic>.real` has a line for each batch, what SQL Server gave: its rows, the numbers of its messages in their order, `~` where two captures disagreed, a time or a new id; it stays `~` in later captures of the script, until its `.real` file is deleted.
`<topic>.known` marks the batches that differ and are known to.

- **A batch that `DIFFERS`** is a regression, or a change for the better in a batch real answers in a way this doesn't yet.
  `--show` prints the known ones too.
- **One that `NOW AGREES`** has been fixed, on purpose or not: run with `--accept`, which writes the known differences anew, and look at what `git diff` says of the `.known` files before committing them.
- **`--again`** plays each read of the scripts seven times on one connection, four of them with a parameter, and prints those a later run answers otherwise than the first of its kind: what a plan kept too long gives.
  Each query is cut to a page too, once by constants and once by parameters, and both have to be of one length: a `GROUP BY`'s `FETCH NEXT @n ROWS ONLY` once gave every group, in scripts that only ever wrote numbers.
  It takes half as long as the comparison, and the gate runs both.
- **To add a case**, append it to its topic: `-- ## <topic> <next number>`, then its batches, each followed by `go`.
  A batch opening with `-- reconnect` is the first of a new connection.
  A database it makes is called `zz_own_<something>`, which each run names for itself and drops when the case is over.
  One that prints a day or a month is captured alike twice and differs the next day: write `~` for it in the `.real` file.
  A changed case has to be captured again, its answers being filed under a digest of its script.
  Its text may be another's, over tables of its own: the plans of the case before are gone when it begins, which real otherwise runs again without looking at a branch not taken.

The topic `corners` holds what single examples of Microsoft's documentation led to; `failures` asks of each statement that fails, some 900 of them, what its error leaves of an open transaction, uncaught and in a `TRY`.

The cases come from hunting differences one feature at a time in the autumn of 2026: tables small enough to read, batches built from every combination of a few clauses, and whatever once answered wrongly.
Their tables are small, so what goes wrong only past some number of rows isn't found here; [sqllogictest](../sqllogictest/README.md) and EF Core's own suite ask of more.

## `grammar`: what parses

`grammar/<name>.words` is a vocabulary: how each sentence begins, how many words follow at most, whether a sentence is a statement or a whole module, and the words.
Every sequence of them is compiled, a statement in a branch never taken and a module in a transaction rolled back, and has to be accepted or refused as SQL Server did it.
Nearly all are refused, so `<name>.accepted` lists the rest.

Four million sentences take most of that time, `transcripts` a quarter of it, and more cores make both shorter.
They found, in valid T-SQL that was refused, `ORDER BY 'Total'` for a column of that name and `EXEC p THROW`, and the other way `SELECT a = 1 b` and a second `ORDER BY`.
A word may be a phrase (`group by`, `(select 1)`), and one more costs as much as all the others together, so a vocabulary has some twenty words.

`<name>.known` lists the sentences known to differ, one a line, which `--accept` writes anew.

## Capturing

```
SLT_SERVER='Server=localhost;User ID=sa;Password=…;TrustServerCertificate=true' dotnet run -c Release --project tools/parity -- transcripts joins --capture
```

It takes a SQL Server 2025 you may create databases on, `zz_parity_*`, which are dropped at the end, or by the next run where one was cut short; the answers here are of 17.0.5075.4 (CU11 with its security update), 2026-12-31.
Capture against the newest build, and look at what changed: a difference from the last capture is Microsoft's change, and [`ReferenceBuild`](../../src/SqlServerSimulator/ReferenceBuild.cs) names the build the simulator reports.

A statement reaching past its databases (permissions, logins, the server's options, files, another database) is refused before anything is sent (`Reference.Forbidden`).
Some statements a real server doesn't survive, or never answers; keep them out of a script:

- `.modify()` or `JSON_MODIFY` over the `json` type with a key longer than 64 characters ended the server up to CU7.
- An index declared in `CREATE TABLE` whose filter compares a string column with a number, and one filtered on a computed column.
- A window function inside a `WINDOW` clause's definition.
- `REPLICATE` or `SPACE` of 2147483647.
