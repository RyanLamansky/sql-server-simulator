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

## Scripts without a suite

Some projects keep their database in T-SQL: an install script, years of upgrades and hundreds of stored procedures, which no test of theirs runs by itself.
[`scripts.cs`](scripts.cs) plays such scripts on the real server and on the simulator, batch by batch, compares what each answers and then what the catalog holds of what they made, and with `--call` calls every procedure, function and view with several sets of made-up arguments, each call rolled back.

```
export SLT_SERVER='Server=…'       # as the fuzzers take it
dotnet run -c Release tools/suites/scripts.cs -- ~/server/util/Migrator/DbScripts --call
dotnet run -c Release tools/suites/scripts.cs -- dnn.txt --replace '{databaseOwner}=dbo.' --replace '{objectQualifier}=' --call
dotnet run -c Release tools/suites/scripts.cs -- ~/sql-docs/docs/t-sql/functions --database zz_aw --bacpac ~/AdventureWorks2025.bacpac --apart
```

It reads Markdown as well, a page standing for its `sql` examples.
Examples are written for a database that exists: `--bacpac` has the simulator import one, and the real server's copy of it, which the run doesn't make, be restored under the name `--database` gives.
With `--apart` each page is played in a session of its own, in a transaction rolled back at its end, so that one page's examples don't change what the next one's find; a page that commits still does, so restore the copy between runs.

What differs is in `scripts.diff`; the database, `zz_scripts` unless `--database` names another, stays for a look, and is dropped and made again by the next run.
The scripts are a stranger's, so they are played as that database's own user, who can write nowhere else on the server, and batches whose words reach past it (`USE`, another database's name, a login, a server setting) are left out; read through them first all the same.

| Project | Scripts, in order | Batches | Calls | How it stands (2027-01-01) |
| --- | --- | --- | --- | --- |
| Bitwarden's server, `bitwarden/server` at `e215c3b` | `util/Migrator/DbScripts` | 3,612 | 3,217 | every batch the same; 12 calls differ, 8 in reading bad JSON beside an empty table, 4 in which of two foreign keys is named |
| DotNetNuke, `dnnsoftware/Dnn.Platform` at `f09b6e4` | in `DNN Platform/Website/Providers/DataProviders/SqlDataProvider`, `InstallCommon`, `InstallMembership`, `InstallProfile`, `InstallRoles`, `DotNetNuke.Schema`, `DotNetNuke.Data`, the versions from 07.00.00, then each module's; beside that, all the versions from the first | 6,001 | 4,071 | every batch the same; some 20 calls differ, in the GUID the install draws, file sizes, and plans choosing what to read first |
| Ed-Fi's data store, `Ed-Fi-Alliance-OSS/Ed-Fi-ODS` at `0b72187` | `Application/EdFi.Ods.Standard/Standard/6.2.0/Artifacts/MsSql/Structure/Ods`, its `Changes` and `RecordOwnership`, then `Data/Ods`; apart, `Artifacts/MsSql/Structure/Admin` and `Security` with `Data/Security` | 12,394 | 43 | the same |
| mojoPortal, `i7MEDIA/mojoportal` at `3ba1c76` | `SchemaInstallScripts/mssql/4.2.1.0.config` of `mojoportal-core`, then every feature's install and upgrade scripts | 5,072 | 5,008 | one batch ends in another list of syntax errors |
| Microsoft's FHIR server, `microsoft/fhir-server` at `85fa69a` | in `src/Microsoft.Health.Fhir.SqlServer/Features/Schema/Migrations`, `111.sql` and the `.diff.sql` after it, the `WAITFOR` delays replaced by none | 146 | 319 | a class-0 notice of an online index built in its table's transaction; calls differ in ids drawn from the clock |
| Microsoft's samples, `microsoft/sql-server-samples` | a list of the scripts under `samples/databases`, `demos` and `features` that need no other database, loop over nothing and make no user or login | 948 | 188 | 38 batches differ: `LEDGER` tables, which aren't built, and statements wrong in two ways at once, which name the other; calls differ over those tables, `ORDER BY` ties and bad JSON beside an empty table |
| Microsoft's documentation, `MicrosoftDocs/sql-docs` at `57927aa` | the pages with examples under `docs/t-sql` and `docs/relational-databases`, some 1,700, played apart over AdventureWorks | 5,300 | – | one batch in six differs, nearly all of them over what a page names and the copy lacks, over features not built (Change Data Capture, ledger tables, semantic search), ids, dates, and row order without an `ORDER BY`; read by eye |

They found what no suite had: a write through a limited join writing every row of it, `EXEC p (SELECT …)` refused, an indexed view refused for how it spelled a column, no warning of the NULLs an aggregate in a view skips, a transaction left open by an error passed on under `XACT_ABORT`, and the switch of a sliding window refused.
A script that fills a table with millions of rows, as some samples do, is worth leaving out of the list: it holds up the real server for everyone on it.

## The suites

| Suite | Source | To make it take a server | Tests | How it stands |
| --- | --- | --- | --- | --- |
| EF Core, SQL Server functional | `dotnet/efcore` at `v10.0.2` | `efcore.py` | 51,446 | 2 fail here alone, one test run both ways, on the row order a join hands its sort (2026-12-31) |
| Django | 5.1.15 with `mssql-django` 1.7.4 and `pyodbc` 5.3.0 | `django_suite.py`; all but GIS, PostgreSQL and two apps whose migrations fail on both | 16,795 | 186 fail, each of them on real too (real's 2026-10-05, the simulator's 2026-12-31) |
| Dapper | `DapperLib/Dapper` at `03e41f4` | `SqlServerConnectionString`; `net10.0` alone | 1,003 | none fails here, 8 on real (2026-12-27) |
| SqlClient, ManualTests | `dotnet/SqlClient` | `config.jsonc`; the databases `Northwind` and `UdtTestDb`, by its scripts | 2,360 | left are named pipes, sparse columns' stored size and Japanese in legacy text (2026-12-28) |
| Hibernate ORM, core | `hibernate/hibernate-orm` at `b9be6fd`, over `mssql-jdbc` 13.6 | `-Pdb=mssql -DdbHost=<host:port>`, given before the test resources are first built; `sa` with the password `Hibernate_orm_test`, by `ALTER LOGIN`, and the databases its `db.sh` makes, case-sensitive and under `READ_COMMITTED_SNAPSHOT`, one a worker | 34,329 | all pass (2027-01-01) |
| TypeORM | `typeorm/typeorm` at `965f18c`, over `tedious` | `ormconfig.json` in `packages/typeorm` with one `mssql` entry for its server; `sa` and the database `tempdb`, as its sample has them | 3,187 | all pass but the one that starts Redis in Docker (2027-01-01) |
| Knex | `knex/knex` at `e25d54b`, over `tedious`, unencrypted as its configuration leaves it | `DB=mssql` and `test/mocha-integration-config-test.js`; port 21433, the password and the database `knex_test` of its `docker-compose.yml`, which allows snapshot isolation | 487 | all pass (2027-01-01) |
| Prisma, its functional tests | `prisma/prisma` at 7.10.1, over `@prisma/adapter-mssql` and so `tedious`, its databases made by its Rust engine over `tiberius` | `pnpm i`, `pnpm build`, then `pnpm run test:functional:code --adapter js_mssql` in `packages/client`, the host and port in `.db.env` | 1,023 | all pass (2027-01-01) |
| Prisma, its integration and migration tests | the same, over `mssql` and, migrating, over its Rust engine's `tiberius` | `npx jest --runInBand mssql` in `packages/integration-tests`, and `npx jest --runInBand MigrateDev MigrateDiff sqlserver.test DbExecute` in `packages/migrate` with the `TEST_SKIP_` variables of the other servers; even so it asks those servers' ports too, which a stub that closes them at once spares two minutes each | 118 and 24 | all pass (2027-01-01) |
| MikroORM, its SQL Server files | `mikro-orm/mikro-orm` at `01b72a6`, over `tedious`, unencrypted | the test files that name `mssql` and no other server, `npm_lifecycle_event=test:sqlite` to leave MongoDB out; port 1433 and `sa` with the password `Root.Root`. **its setup and teardown drop databases of whatever server answers on that port**, so never beside one that matters | 263 | all pass (2027-01-01) |
| Sequelize 7, integration | `sequelize/sequelize` at `f146c08`, over `tedious` | `DIALECT=mssql`; port 22019, the password and the database `sequelize_test` of its `dev/mssql/latest`, under `READ_COMMITTED_SNAPSHOT` | 2,016 | all pass but one that wants another wording for a port nobody listens on (2027-01-01) |
| GORM | `go-gorm/gorm` at `ead4e04`, over `go-mssqldb` | `go test` in `tests` with `GORM_DIALECT=sqlserver`; port 9930 and the password of its `compose.yml` | 384 | all pass (2027-01-01) |
| bun | `uptrace/bun` at 7e1360c, over `go-mssqldb` | `go test -run '.*/mssql2019.*'` in `internal/dbtest`, `MSSQL2019` holding the connection's URL, `TZ=UTC` | 320 | all pass, 19 skipped (2027-01-01) |
| xorm | `gitea.com/xorm/xorm` at 14f1fc3, over `go-mssqldb` | `go test ./tests/... -db=mssql -conn_str=…` with the arguments of its `Makefile`, once with `-quote=always` and once `reserved` | 357 | all pass, either way (2027-01-01) |
| ActiveRecord | `rails-sqlserver/activerecord-sqlserver-adapter` 8.1.5, over `tiny_tds` and so FreeTDS, with Rails' own tests | `bundle exec rake test` with `ACTIVERECORD_UNITTEST_HOST` and `_PORT`; the login `rails` with an empty password, a `sysadmin`, and the databases `activerecord_unittest` and `activerecord_unittest2`; `pg` out of the `Gemfile` | 9,400 | 12 fail: 8 look for operators in a `SHOWPLAN`, which has none here, one wants Postgres, three come and go with the order of the tests (2027-01-01) |
| Ecto | `elixir-ecto/ecto_sql` at 37370e9, over `tds` 2.3.8, a driver of its own | `ECTO_ADAPTER=tds MSSQL_URL=sa:<password>@<host>:<port> mix test`; it makes its database, `ecto_test` | 378 | 4 fail, which look for a plan under `STATISTICS PROFILE` (2027-01-01) |
| Exposed | `JetBrains/Exposed` at 6e28281, over `mssql-jdbc` and, in its `r2dbc` modules, over `r2dbc-mssql` | `./gradlew :exposed-tests:test_sqlserver :exposed-r2dbc-tests:test_sqlserver`, and the same task of its date, JSON, crypt and money modules; `withContainer = false` in `build.gradle.kts`, port 3005 and the password of its `compose` file, and `databaseName=master` in the JDBC URL of `TestDB.kt` | 1,817 | all pass (2027-01-01) |
| Liquibase | `liquibase/liquibase-test-harness` at f750fa9, over `mssql-jdbc` | its `mssql-init.sql` played first, then `mvn test -DdbName=mssql -DdbVersion=2025` with `-Dtest=LiquibaseHarnessSuiteTest,SnapshotObjectTests,GenerateChangelogTest,FoundationalTest`; port 1436 and the password of its `harness-config.yml` | 71 | all pass (2027-01-01) |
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
