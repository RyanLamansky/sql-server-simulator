# Other projects' suites

Test suites written against SQL Server by people who never heard of this simulator, run against it.
They ask what nobody here thought to ask, over tables of real size, and they have found much of what the repository's own tests missed.
None is in the repository: each entry names the source, what has to change in it to take a server it is given, and how it stood when it was last run.

## The two with runners

[`efcore.py`](efcore.py) and [`django_suite.py`](django_suite.py) run theirs over several simulators at once, each started for its share of the work, and compare what fails with `efcore.known` and `django.known`, the tests that fail on real too or are known to differ.
How to get each suite is at the head of its script.

```
python3 tools/suites/efcore.py ~/efcore                                              # all of it, three to four times as long as the main test suite
python3 tools/suites/efcore.py ~/efcore --only NorthwindWhereQuery
python3 tools/suites/django_suite.py ~/django --python ~/django-venv/bin/python          # about as long, over five simulators
```

They exit 0 when what fails is what was known to; `FAILS` marks a regression, `PASSES` a test that failed before.
A test fixed on purpose leaves the list with `--accept`.
Each simulator takes up to 2 GB (`DOTNET_GCHeapHardLimit`), so fewer `--lanes` where there is less memory than that.

## Running another

1. Clone the project at the commit named, into a directory of its own outside this repository, make the changes named and build it.
2. Start a listener: `dotnet run -c Release --project tools/suites/host -- 14330`, with `--login` for a driver whose login has to exist (`suite` / `suite`).
   `DOTNET_GCHeapHardLimit=0x80000000` keeps it within 2 GB.
3. Point the suite at `Server=127.0.0.1,14330;User ID=sa;Password=any;TrustServerCertificate=True` and run it; then at a SQL Server 2025, never both at once, since they share the names of their databases.
4. Compare the two runs test by test: `python3 -I tools/suites/compare.py real.trx simulator.trx`.
   The aim is that the simulator fails what real fails and nothing else, in both directions, and the numbers alone don't say so.
5. Drop what the suite left on the real server.

What such runs teach about reading them is in [the oracles' notes](../../docs/sqllogictest.md#other-differential-oracles).

## Which to run when

**EF Core's, before pushing a change to the planner, to subqueries, to joins or to how names bind.**
It is the largest, 51,000 tests of queries a real ORM writes, and takes three to four times as long as this repository's main test suite.
On 2026-12-31 a change passed the whole gate and three reviews and failed six of its tests: an `IN` over `OPENJSON` or `STRING_SPLIT` of the row's own column raised Msg 207 from the sixteenth row on.

The rest before a release, and after a change to what they lean on: Dapper's and SqlClient's for the wire and the client classes, Hangfire's, Wolverine's, NServiceBus's and MassTransit's for locking, NHibernate's, linq2db's and Django's for queries, tSQLt's for modules and errors.

SMO, which SSMS is built on, has no suite to run but is asked for everything it can read: [the sweep](../smo-sweep/README.md).

## The suites

| Suite | Source | To make it take a server | Tests | How it stands |
| --- | --- | --- | --- | --- |
| EF Core, SQL Server functional | `dotnet/efcore` at `v10.0.2` | `efcore.py` | 51,446 | 2 fail here alone, one test run both ways, on the row order a join hands its sort (2026-12-31) |
| Django | 5.1.15 with `mssql-django` 1.7.4 and `pyodbc` 5.3.0 | `django_suite.py`; all but GIS, PostgreSQL and two apps whose migrations fail on both | 16,795 | 186 fail, each of them on real too (real's 2026-10-05, the simulator's 2026-12-31) |
| Dapper | `DapperLib/Dapper` at `03e41f4` | `SqlServerConnectionString`; `net10.0` alone | 1,003 | none fails here, 8 on real (2026-12-27) |
| SqlClient, ManualTests | `dotnet/SqlClient` | `config.jsonc`; the databases `Northwind` and `UdtTestDb`, by its scripts | 2,360 | left are named pipes, sparse columns' stored size and Japanese in legacy text (2026-12-28) |
| NHibernate | `nhibernate/nhibernate-core` 5.6.0 | `hibernate.cfg.xml` beside the tests; `net8.0` alone | 14,580 | 130 fail, as they do on real (compared 2026-12-27, as many 2026-12-31) |
| linq2db | `linq2db/linq2db` v6.3.0 | `UserDataProviders.json` with `SqlServer.2025.MS`; `-c Testing`; leave out `VisitorHops` | 6,295 | 4 fail here alone, 7 on real alone (2026-12-27) |
| SQLAlchemy | branch `rel_2_0`, 2.0.60, over `pyodbc` | `--dburi`; `test/dialect/mssql test/dialect/test_suite.py`, then `test/sql test/engine test/orm test/base test/ext` | 5,499 | one fails here, on the order of a join over catalog views (2026-12-31) |
| RepoDB | `mikependon/RepoDB` at `1e243f4` | `REPODB_SQLSVR_CONSTR` and its likes; `net11.0` out of the project files | 7,481 | the same 13 fail on both (compared 2026-12-27, as many 2026-12-31) |
| Hangfire, SQL Server | `HangfireIO/Hangfire` | `Hangfire_SqlServer_ConnectionStringTemplate` | 1,006 | as on real (2026-12-27) |
| tSQLt | its script installs it and its tests; needs `clr enabled` | `exec tSQLt.RunAll` | 1,070 | 41 end otherwise on Linux, 39 of them for line endings (2026-12-27) |
| Rebus | `rebus-org/Rebus.SqlServer` at `8050bf5` | `REBUS_SQLSERVER` | 214 | one differs, a 100 MB value gathered whole before it is sent (2026-12-27) |
| NServiceBus | `Particular/NServiceBus.SqlServer` at `d473196` | `SqlServerTransportConnectionString`; four databases, `nservicebus` among them, whose names it holds | – | all pass here; on real 10 to 13 fall to deadlocks (2026-12-27) |
| MassTransit, SQL transport | `MassTransit/MassTransit` at `42e2867` | patched to read its server; filter `FullyQualifiedName~SqlServer` | 25 | as on real (2026-12-27) |
| Wolverine | `JasperFx/wolverine` at `30b5b4b` | `WOLVERINE_SQLSERVER`, with `localhost`; `net11.0` out of the project files | 1,358 | all pass but two it skips (2026-12-28) |
| Quartz.NET | `quartznet/quartznet` at `3a58b56` | patched to take a server for its containers; `TestCategory=db-sqlserver` | 350 | as on real (2026-12-28) |
| Durable Task, SQL | `microsoft/durabletask-mssql` at `b883c1e` | patched to read its server; leave out the upgrade tests, which restore a `.bak` | 136 | all pass (2026-12-27) |
| FluentMigrator | `fluentmigrator/fluentmigrator` at `6d22bd2` | `FM_TestConnectionStrings__SqlServer2016__ConnectionString` and `…__IsEnabled`; `net11.0` out of the project files | 470 | the same one fails on both (2026-12-27) |
| Respawn | `jbogard/Respawn` at `f550203` | leave out its container fixtures | 25 | all pass (2026-12-27) |
| EF6, functional | `dotnet/ef6` | `-f net10.0 -p:TreatWarningsAsErrors=false`; leave out `ForLocalDb`, `SqlCe` and `SqlServerCompact` | – | some 75 fail on both, one here alone on the order of an `INTERSECT` (2026-12-27) |
| Orleans, ADO.NET | `dotnet/orleans` v10.4.2 | `OrleansMsSqlConnectionString`; category `SqlServer`; `-p:NuGetAudit=false` | 270 | the same 6 fail on both (2026-12-28) |
| NPoco | `schotime/NPoco` | `NPOCO_TestDbConnectionString`; `SQLLocalDatabase` replaced by `SqlServerDatabase` | 799 | as on real (2026-12-28) |
| FreeSql | `dotnetcore/FreeSql` | patched to read its server | 292 | the same 49 fail on both (2026-12-28) |
| SqlSugar | `DotNetNext/SqlSugar` | its `Main` replaced, which stops at the first failure; `TZ=UTC` | 166 | the same 32 fail on both (2026-12-28) |
| DistributedLock | `madelson/DistributedLock` | patched to read its server, `TrustServerCertificate` left out; `TZ=UTC` | 826 | as on real (2026-12-29) |
| SQLStreamStore | its `MsSql` and `MsSql.V3` tests | `SqlServerContainer` patched to read its server | 385 | as on real (2026-12-29) |
| Brighter, MSSQL | `BrighterCommand/Brighter` | `Sql__TestsBrighterConnectionString`; `net11.0` out of both props files | 739 | as on real (2026-12-29) |
| Akka.Persistence.Sql | `akkadotnet/Akka.Persistence.Sql` | Docker cut out of `DockerContainer.InitializeAsync`; a hundred databases at once | 332 | as on real (2026-12-29) |
| YesSql | `sebastienros/yessql` | its connection string | 538 | as on real (2026-12-28) |
| Insight.Database | `jonwagner/Insight.Database` | its connection string | 850 | as on real (2026-12-28) |
| EFCore.BulkExtensions | v10.0.2 | its connection string | 57 | as on real, where 7 fail (2026-12-28) |

A count is a dash where none was kept.

A suite's own waits and its containers make some runs long on both sides; where one has `--filter`, begin with a class.
