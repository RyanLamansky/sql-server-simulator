# SMO sweep

SQL Server Management Objects, the library under SSMS, asked for every property and script of a server and one of its databases, on the simulator and on a real server, and the two compared.
Each property it drains and each `Script()` it calls sends the catalog queries SSMS would, some sixty thousand of them, so this is the widest check there is of the `sys` views: a column missing or of another type, a flag that is off, an object listed twice.

```
export SLT_SERVER='Server=localhost;User ID=sa;Password=…;TrustServerCertificate=true'
dotnet run -c Release --project tools/smo-sweep -- simulator ~/WideWorldImporters-Standard.bacpac
dotnet run -c Release --project tools/smo-sweep -- real WideWorldImporters
dotnet run -c Release --project tools/smo-sweep -- diff
```

The database is one both sides have: `WideWorldImporters` is Microsoft's sample, whose `.bacpac` the simulator imports and whose backup a real server restores ([its releases](https://github.com/Microsoft/sql-server-samples/releases/tag/wide-world-importers-v1.0)).
The real server is only read.
The real side takes somewhat longer than the main test suite, having a thousand system procedures more to describe, and the simulator's side less.

A sweep that couldn't open the database, or left something out, says so and doesn't exit 0, and what it did read isn't taken for that side's report.

The reports are in `TestResults/smo-sweep/`: what each side answered, `diff.json` with every property of both, and `triage.md`, which is the one to read.
It sorts what differs:

- **a: unexplained** is what to look at.
- **b** is what isn't built: the system objects the simulator lacks, a serialized statistic.
- **c** is the server's own: names, dates, sizes, ids, its other databases and logins.
- **d** is left on purpose: whether a system module's text is encrypted, the simulator holding none.

On 2026-12-31, against 17.0.5075.4, 61,700 of the properties both have agreed, and the unexplained ones were the names of six system functions' result variables, which a module's text holds.
A system module's text is never read, on either side.

`--workers 1` walks with a single connection, which with `SMO_SWEEP_SQLLOG=1` puts every statement SMO sends into `progress-<side>.log` beside the property that asked for it.
What it finds is mended in the engine and pinned in [`SqlServerSimulator.Tests.Smo`](../../tests/SqlServerSimulator.Tests.Smo) or the catalog tests.
