# Working Notes

Orientation for anyone changing this code, person or agent; coding agents load it automatically.
`README.md` is for people using the simulator.
Each `CLAUDE.md` only imports the `AGENTS.md` beside it, so edit the `AGENTS.md`.

## Identity

`SqlServerSimulator`: in-process .NET 10 SQL Server simulation.
An **ADO.NET stand-in for `Microsoft.Data.SqlClient`** — consumers create a `Simulation`, get a `SimulatedDbConnection` via `CreateDbConnection()`, and use it with (e.g.) `Microsoft.EntityFrameworkCore.SqlServer` instead of SqlClient over the wire.
The full ADO.NET concrete-pipeline chain (`SimulatedDb{Connection,Command,Parameter,ParameterCollection,DataReader,Transaction}` + `SimulatedSqlException` + the info-message family) is public with `new`-shadowed strongly-typed returns, mirroring SqlClient's shape so consumers downcast and reach concrete properties identically.
Public surface beyond that chain is intentionally minimal so internals stay free to refactor; `QualityTests.PublicApiWhitelist` is authoritative and fails on unintended expansion — resist adding to it.
**The engine runs under the invariant culture, never the host's**: each public member that runs engine code opens `CultureScope.Engine()` for its duration (its XML doc covers lazy work, user callbacks and SQLCLR's own `en-US`), so a new public entry point opens it too.
Every test project pins `fi-FI` ([`HostileCulture.cs`](tests/SqlServerSimulator.Tests/HostileCulture.cs), linked into the others), so a leak fails CI.

`SqlServerSimulator.EFCore` is a sibling package whose only public method is `UseSqlServerSimulator(DbContextOptionsBuilder, DbConnection)`.
EF Core's SqlServer provider keeps emitting SQL-Server-flavored SQL; the adapter registers an `IRelationalTypeMappingSourcePlugin` for the (CLR, store) pairs whose default mappings downcast to `SqlParameter` (the simulator's connection isn't a `SqlConnection`).

**Packaging:** only `SqlServerSimulator` publishes — the root `Directory.Build.props` defaults every project to `IsPackable=false` and the package project alone opts back in.
The adapter stays in-repo-but-unpublished as a deliberate demand signal, so don't pitch publishing it without a user request.

## Operating goal

High-fidelity emulation.
Authenticity over desirability — when SQL Server is quirky or lossy (CP1252 best-fit and `?` replacement, ANSI trailing-space `=` padding, `LEN` excluding trailing spaces), mirror it.
Fidelity has caught real upstream bugs (EF Core 10's `Math.Sign(decimal)` mismatch) — when a probe feels wrong, verify against the reference before relaxing the simulator; matching a real cross-stack quirk is the feature, not a bug.
EF Core trusts the simulator end-to-end (`*.Tests.EFCore` is the regression oracle, must stay green).
Beyond that floor, priority is broad coverage weighted by popularity (user wins) × ease (thoroughness wins).
The living [`docs/backlog.md`](docs/backlog.md) — missing features, fidelity gaps, design choices, exclusions — is ordered by that weighting non-authoritatively; read it before new feature work or pitching a built-in.

**Nothing is permanently out of scope.**
Every gap is a *not yet*: scope statements in this file and under `docs/` are descriptive snapshots of what's built, never decisions to exclude.
The picking-of-battles is a cost ordering, not a boundary — read an unbuilt feature as queued, not closed.
The rare genuinely-settled call is marked **settled — don't re-pitch** and carries its reason; absent that marker, anything is fair game.

## Feature-bundle workflow

1. **Probe.**
   Behavior questions get answered against a real SQL Server 2025 reference (its connection details are each contributor's own, never committed).
   Probe scaffolds live in `/tmp/<probe-name>/`, deleted after.
   Only graduated regression tests land in `*.Tests` / `*.Tests.EFCore`.
   EF Core probes clean up with `DROP TABLE IF EXISTS`, **never** `Database.EnsureDeleted()`.
   A probe reveals *server* behavior, not *doc* content: don't write "Microsoft's docs claim X but…" without reading the MSDN page.
2. **Surface decisions.**
   Before writing code, if there are non-obvious design choices to be made, provide them to the user with a recommendation.
   Ambitious, high-effort options will always be chosen by the user and don't need to be surfaced.
3. **Implement + test.**
   `*.Tests` exercises public API; `*.Tests.EFCore` validates the oracle.
   `*.Tests.Internal` only for things genuinely unreachable from public SQL.
   `*.Tests.EFCore` must drive EF Core's LINQ→SQL emission (and C#-side surface like `HasTrigger` / `UseHiLo` / `UseTpcMappingStrategy` that shifts the emit shape across EF versions), **not** hand-written SQL through `FromSql*` / `SqlQuery` — that's parser testing in disguise (covered once by `EFCoreFromSql.cs`).
4. **Update AGENTS.md and `docs/`.**
   Move bullets between What's-modeled / Not-modeled as scope changes.
   Deep-dives, quirks and divergences live under `docs/`; a rule that binds code outside its feature joins the engine notes' [where new code plugs in](src/SqlServerSimulator/AGENTS.md#where-new-code-plugs-in).
   This file stays under 32 KiB, which `QualityTests` enforces: Codex reads no further by default.
5. **Single-sentence commit.**
   Squashes capture end state.
   Message = *what changed* + *why*; omit CI-visible status (test counts, build state) — GitHub surfaces it and it goes stale.
   Don't run `git commit` — the user holds signing credentials.

## Build / test

```
dotnet build
dotnet test
```

Projects live under `src/` (`SqlServerSimulator`, `SqlServerSimulator.EFCore`, `SqlServerSimulator.Analyzers`, `SqlServerSimulator.ClrShim` — built and embedded in the simulator's dll, never referenced — and `Example`) and `tests/`; the sln and both props files stay at the repo root, so `dotnet build` / `dotnet test` run from the root unchanged.
`tools/` holds local tooling, in the sln under a `tools` folder so CI compiles it but outside the analyzer and test gates — [`tools/sqllogictest/`](tools/sqllogictest/README.md) is the differential sweep whose in-process replay (`./tools/sqllogictest/replay.sh`, less time than the main test suite) catches regressions across millions of generated queries the committed suites never write; run it before committing a change to parsing, binding or expression evaluation.
[`tools/concurrency/`](tools/concurrency/README.md) plays scripted sessions against real's captured answers and random ones against invariants; run both modes before committing a change to locking, a read or write path, or the seek cache.
[`RaceTests`](tests/SqlServerSimulator.Tests.Internal/RaceTests.cs) runs sessions one at a time in an order a seed gives, so that a race it finds is replayed by its seed; the same changes want a longer run of it (`RACE_RUNS=3000`), Debug build only.
[`tools/parity/`](tools/parity/README.md) holds real's answers to tens of thousands of batches, feature by feature, and to which of four million sentences parse; a change to what a statement answers or accepts wants it.
[`tools/gate/`](tools/gate/README.md) is the full gate: one script runs all four, and both configurations' builds and suites, in fresh worktrees; run it before a push.
[`tools/suites/`](tools/suites/README.md) runs EF Core's and Django's own suites, plays a project's own SQL scripts, and says how to run some thirty others; EF Core's comes before a push that touches the planner, subqueries or binding.
[`tools/fuzz/`](tools/fuzz/README.md) asks a real server and the simulator random questions.
[`tools/perf/`](tools/perf/README.md) times two builds on EF Core's everyday queries; a change to parsing, planning or a command's path wants it.
[`tools/bacpac/`](tools/bacpac/README.md) imports a bacpac and compares every column with the database it came from.
[`tools/reference/`](tools/reference/README.md) is what to do when SQL Server gets a new build.
Shared build settings live in the root `Directory.Build.props` (TargetFramework, nullable, warnings-as-errors, `EnforceCodeStyleInBuild=true` — so `dotnet build` runs the IDE / SSS / MSTEST analyzers and fails on violations); package versions are centralized in `Directory.Packages.props` (NuGet CPM), with deliberate per-project divergences as visible `VersionOverride`s (Tests.Smo pins SqlClient 6.1.x, SMO's supported line, while Tests.SqlClient tests the current 8.x — the reason those two projects stay separate).
Csprojs carry only per-project content.
No separate `dotnet format` pass — it catches nothing build doesn't but line endings, which git settles.
CI matrix: Debug + Release.
`obj/` permission errors mean building outside the dev container; `rm -rf obj/ bin/` clears them.
Building while another long-lived `dotnet` process runs can fail with tens of thousands of bogus `CS0246` "type or namespace not found" errors — MSBuild node reuse racing it, not a code or restore problem, and `rm -rf obj/ bin/` does not clear it.
The tell is that identical back-to-back invocations alternate between failing and clean; build with `MSBUILDDISABLENODEREUSE=1` (add `-m:1` if it persists), or don't build concurrently.
Line endings are LF everywhere, and git is what holds them there: `.gitattributes` `* text=auto eol=lf` stores every text file with LF and checks it out with LF on Windows and Linux alike.
The build doesn't check them — IDE0055 passes a source file an editor saved with CRLF (seen 2026-10-25 on the .NET 10 SDK) — so such a file builds, and its commit stores it with LF.

**Inner loop: invoke the built test DLL directly**, which skips MSBuild entirely:

```
dotnet test tests/SqlServerSimulator.Tests/bin/Debug/net10.0/SqlServerSimulator.Tests.dll --filter "FullyQualifiedName~Foo"
```

That's somewhat faster than `dotnet test <csproj> --no-build --filter`, which pays MSBuild's fixed cost on top; either serves a tight loop.
Rebuild the one project (`dotnet build src/SqlServerSimulator/SqlServerSimulator.csproj`) when the DLL goes stale; full `dotnet build` + `dotnet test` is the pre-commit checkpoint.
While iterating, add `-p:RunAnalyzers=false` to those rebuilds: the analyzers the build runs (the IDE / CA rules, the SSS rules) roughly double a compile of the library, and almost all of that cost is Microsoft's, not the SSS rules'.
Trim analysis (IL2xxx / IL3xxx) runs only in Release, which CI's Release leg enforces; `dotnet build -c Release` (or `-p:EnableTrimAnalyzer=true`) runs it locally when touching reflection → [`build-analyzers.md`](docs/build-analyzers.md).
The plain `dotnet build` stays the gate, since a style or analyzer violation only surfaces there.
All tests use method-level parallelism.

**No large binary files in the repo** (bacpacs included — the WWI/AW `.bacpac` fixtures live gitignored under `.vs/`, local-only).
Tests get their data by scripting the key shapes in-code (`CREATE TABLE` + inserts, `BacpacBuilder` for import tests), never by committing a fixture blob.

## Architecture

**Read [`src/SqlServerSimulator/AGENTS.md`](src/SqlServerSimulator/AGENTS.md) before changing the engine**: its layout, storage, type system, query execution, the six context scopes and where new state belongs.
Not every tool loads a nested `AGENTS.md` by itself, so open the one nearest your change: [`Network/`](src/SqlServerSimulator/Network/AGENTS.md) for the TDS endpoint, [`SqlServerSimulator.Tests`](tests/SqlServerSimulator.Tests/AGENTS.md) and [`SqlServerSimulator.Tests.SqlClient`](tests/SqlServerSimulator.Tests.SqlClient/AGENTS.md) for tests.

## Conventions that fail builds

The repo's own analyzers (`src/SqlServerSimulator.Analyzers`) enforce these, and each diagnostic's message and description name the fix and the exemptions.
Write to them up front to save a build round trip:

- **SSS001**: no auto-properties or trivial wrappers on non-public types; expose the field (`public readonly T Foo = expr;`).
- **SSS002** / **SSS010** / **SSS011**: on non-public members, declare the concrete type rather than a supertype or collection interface, for fields, parameters and return types respectively.
  SSS010 and SSS011 judge from call-site and return evidence, so fixing one declaration exposes the next: **rebuild until the build is clean**.
- **SSS003** / **SSS007**: switch on a `stackalloc` `Span<char>` case-fold rather than `ToUpperInvariant()`, and match its arms with string constants rather than `SequenceEqual` guards; `ResolveBuiltIn` in `Parser/Expression.cs` is the reference shape.
- **SSS004**: a chain of `x is T { P: … }` tests on the same scrutinee is one `switch`.
- **SSS005**: constant-only switch arms are sorted (strings ordinal, numbers numerically).
- **SSS006**: consecutive discarded `StringBuilder` calls on one builder are one fluent chain.
- **SSS008**: a `static readonly` collection is an array or a `Frozen*` type.
- **SSS009**: a non-public type is not a `record`; use a plain class or struct with readonly fields, implementing `IEquatable<T>` if it is a key (`Simulation.PlanCacheKey`).
- **SSS012**: never read a `ConcurrentDictionary`'s `.Values` / `.Keys` (a lock sweep and a full copy per read) or `.IsEmpty` (a lock sweep whenever it answers yes); enumerate the dictionary (`foreach (var (_, v) in dict)`, `dict.EnumerateValues()`, `dict.IsEmptyLockFree()`), and take `dict.ToArray()` where a point-in-time snapshot is the point.
- **SSS013**: hold a `ParserContext` field for a lexical scope with a guard — `using var x = ParserScope.Enter(ref context.Field, value);`, `ParserScope.Save`, or an `Enter*` method on `ParserContext` for a grouped position — never a saved local restored in a `finally`.
- **SSS014**: a `$"…"` that becomes a `string` formats its holes with the current culture, which CA1305 doesn't check; build one holding a date, time or floating-point hole with `string.Create(CultureInfo.InvariantCulture, $"…")`.
- **SSS015**: never read the host's local clock or zone (`DateTime.Now`, `TimeZoneInfo.Local`, `ToLocalTime()`); the simulated server's clock is UTC — the statement's `UtcNow`, the transaction's `SystemTimeUtc`.
- **SSS016**: one `///` comment, one `<summary>`; a second is a member inserted between another member's documentation and its declaration, so move the displaced block back to its member.
- **SSS017**: no `!` on a value already declared not-null (a non-nullable parameter, local, field, property or method result, a value type, `this`, `new`, a string); it stands in for the SDK's IDE0370, disabled for build speed → [`build-analyzers.md`](docs/build-analyzers.md).
- **SSS018**: a disposable `new` that is only used through its members, or thrown away at once, is declared `using`; it stands in for CA2000, disabled for build speed, so an ownership transfer it can't see takes the pragma.
- **SSS019**: no BCL numeric operation whose result moved between .NET 10 and .NET 11 — a `double` / `float` → `decimal` conversion, `Math.Round(double, int)`, `RadiansToDegrees` / `DegreesToRadians`; the message names the engine's runtime-independent replacement.
- A deliberate exception takes `#pragma warning disable SSSnnn` plus a one-line rationale.
- **MSTEST0049**: async tests thread `TestContext.CancellationToken` (`public TestContext TestContext { get; set; } = null!;`).
- **MSTEST0037**: prefer `Assert.IsEmpty(values)` and typed asserts over generic ones.

## Style notes

- **A doc line earns its place only when the information isn't already in the repo, and belongs as close to the code as it can get.**
  Restating the repo is worse than writing nothing: the copy drifts, and the drifted copy is trusted.
  The observed failure is always the same shape — a doc describing a gap that had since been closed, or pointing at a member that had been renamed.
  - **Distance is decay.** Prefer, in order: an analyzer or test that fails the build; an XML doc on the declaration itself; a comment at the site; a feature doc under `docs/`; `AGENTS.md`.
    Each step out is a step further from the thing that would have to change with it, so put a fact at the innermost level that can hold it and stop there.
    A rule you can enforce should never be a sentence instead.
  - **`docs/` earns what no single declaration owns**: probe results against real — *especially* the negative ones and the ones we deliberately don't match — measurements and the conclusion they license, roads not taken and what made the cheaper rule wrong, cost orderings, and invariants spanning files.
  - **`AGENTS.md` earns only what you need before knowing which file to open.**
  - **Don't write** what a grep answers: message numbers and wordings (the error factories carry them in XML docs that can't drift from the code they sit on), which shapes are accepted or rejected (the test suites are the behavior contract), member / type / column rosters.
  - **Say how long something takes beside something the reader can run** ("twice the main test suite"), hardware and load differing; seconds only with their machine and date.
  - **Date an observation of the outside world, never a fact about this repo.**
    `probed 2026-08-06 against SQL Server 2025` is what makes a claim re-checkable rather than folklore, because the thing observed is versioned and remote.
    A date or count describing the repo itself — how many factories there are, when a sweep ran, how many gaps it closed — is a snapshot that rots on contact and that a grep answers better anyway.
- **Markdown: one sentence per line.**
  In `.md` files, end each sentence with a newline instead of flowing paragraphs — line diffs then localize to the changed sentence, and rendering is identical (single newlines don't break paragraphs).
  Sentences continuing a bullet item go on their own lines indented to the bullet's text column.
  Never split inside code fences, tables, headings, or link/inline-code spans; abbreviations (`e.g.`, `i.e.`, `vs.`) and dotted values (`17.0.4065.4`, `sys.tables`) are not sentence ends.
- **No temporal words in code comments** — "currently", "now", "yet", "new" age badly.
- **Fields over auto-properties on non-public types** (SSS001 generalized).
- **The XML docs on the public surface are consumer-facing output, and `QualityTests` fails the build over two ways they rot.**
  A cref to an internal name (`PublicApiDocsAvoidInternalCrefs`) dangles in consumer IntelliSense and implies stability for a name we're free to rename; state the contract in prose (`"an unrecognized collation name raises ArgumentException"`, not a cref to internal `Collation.IsRecognized`).
  Watch the shadowing case the test also catches: inside `SimulatedDbConnection`, `cref="Simulation"` binds to that type's own internal field until it's written namespace-qualified.
  A `///` comment on a *partial* declaration of a public type (`PublicTypeDocsHaveOneSummary`) is concatenated into the one summary a consumer reads — a note about what a partial file holds is a `//` comment.
- **No conversation-scratch framing in code/docs/commits** — "Camp A/B", "this bundle", "Stage 1/2", "as we discussed" mean nothing to a future reader; describe behavior/motivation absolutely, cross-reference a sibling by the behavior it names, not the work-stage.
- **Gap vocabulary: a gap is "not built yet", never "out of scope".**
  `deliberate` / `intentional` may describe *how shipped behavior works* — an approximation, shortcut, or divergence chosen on purpose — but never *whether a gap closes*; attach those words to a shape, not to an absence.
  Skip the justifying clause too ("real rejects it anyway", "no consumer reads it"): it explains low priority but reads as closed.
  Only a call that genuinely shouldn't be revisited says **settled — don't re-pitch** with its reason.
  A gap the user has parked says **Deferred until requested**: listed so its findings stay findable, picked up only when a user asks (see [`backlog.md`](docs/backlog.md)).
  Heading vocabulary in `docs/`: **Not modeled yet** for absences, **Divergences** for shipped-but-not-byte-identical, and real's-own-error rejections fold into the feature's modeled description rather than any gap list.
- **AssemblyHooks**: each test project's `AssemblyHooks.cs` has a `static [TestClass] [AssemblyInitialize]` warming shared init once before the parallel run.
  Without it, the first test batch races to init hot shared state and serializes on contention.
  The analyzer-tests' Roslyn-cache warm-up is the worst case (~3x slowdown); the pattern generalizes to any expensive first-touch shared resource.

## SimulatedSqlException vs NotSupportedException

- `SimulatedSqlException` for behavior matching SQL Server.
  Mirrors number/class/state/message.
- `NotSupportedException` for valid SQL Server features the simulator hasn't built.
  Name the unmodeled feature.
- **Control flow signals via flags, not exceptions.**
  BREAK / CONTINUE / RETURN / THROW set a typed `BatchContext` flag (`LoopControl` + skip predicate), never a signal exception — `yield return` inside try/catch composes badly with iterator dispatch, and the flag reuses the skip-mode plumbing that no-ops un-taken IF branches.
  Parse-time structural checks (BREAK outside WHILE → Msg 135) fire regardless of skip state.
  Exceptions stay for true errors.

## What's modeled

The `*.Tests` and `*.Tests.EFCore` suites are the authoritative behavior contract.
The [Feature reference](#feature-reference) index maps every modeled area to its deep-dive — **presence there means it's modeled**; read the linked doc on demand when working in that area.

**Raising real SQL Server's own error is modeled behavior**, so a rejection lives in its feature's deep-dive alongside what the feature accepts, never in a gap list — accepting the statement instead would regress fidelity, and the simulator accepting what real rejects is the more dangerous divergence direction (see the over-permissive section of [`backlog.md`](docs/backlog.md)).
Distinguish one from a *gap* that happens to raise: the `SEMANTIC*` rowsets raise `NotSupportedException` because semantic search is unbuilt, which is a not-yet.

### EF Core adapter coverage
`UseSqlServerSimulator(...)` covers seven SqlParameter-downcast pairs: `DateOnly→date`, `DateTime→date`, `DateTime→smalldatetime`, `TimeOnly→time(N)`, `TimeSpan→time(N)`, `decimal→money`, `decimal→smallmoney`.
Without the adapter these throw at SaveChanges.
MAX-string family flows through plain `UseSqlServer`.

### Feature reference

Per-feature deep-dives live under `docs/`.
Each entry is a **trigger, not a summary**: it names the area well enough to match your task against, and the linked doc is the catalog.
So an entry's silence means nothing — **grep the linked file before concluding something isn't modeled**, and read it before working in that area.
A rule that binds code outside its own feature is in the engine notes, under [where new code plugs in](src/SqlServerSimulator/AGENTS.md#where-new-code-plugs-in).

- [scalars](docs/scalars.md): math, date, string and bit functions, HASHBYTES, cryptography, FORMAT, COMPRESS, built-in TVFs, `@@` constants, SESSION_CONTEXT, `sys.fn_*`, ODBC escapes, `SET DATEFIRST` / `LANGUAGE`, the `REGEXP_*` family
- [legacy-lob](docs/legacy-lob.md): `text` / `ntext` / `image`, TEXTPTR, READTEXT / WRITETEXT / UPDATETEXT, the types that can't be compared
- [arithmetic](docs/arithmetic.md): type promotion, which types may meet, `Decimal38`, precision and scale, overflow, literal typing
- [casting](docs/casting.md): CAST / CONVERT / TRY_* / PARSE, date text and styles, `SET DATEFORMAT`, conversion legality
- [client-classes](docs/client-classes.md): the ADO.NET classes in process, opening and closing, `CommandBehavior`, output parameters, `InfoMessage`, the parameter collection
- [data-reader](docs/data-reader.md): `SimulatedDbDataReader`, parameter values, results sent as they are read, in-process MARS, client-side rounding
- [query](docs/query.md): SELECT, aggregates, GROUP BY, window functions, set operations, CASE, TOP, OFFSET/FETCH, TABLESAMPLE, `SET ROWCOUNT`, row order without ORDER BY and among its ties, outer-scope correlation, unread columns, the order a filter's tests run in
- [subqueries](docs/subqueries.md): EXISTS / IN / scalar / quantified, correlation, decorrelation
- [joins](docs/joins.md): JOIN, APPLY, hash or nested loop, predicate pushdown, deferred sources
- [pivot](docs/pivot.md): PIVOT / UNPIVOT
- [dml](docs/dml.md): INSERT, UPDATE, DELETE, MERGE, SELECT INTO, OUTPUT, composable DML, rowversion, identity, `@@ROWCOUNT`
- [control-flow](docs/control-flow.md): variables, IF / WHILE / GOTO, TRY/CATCH, THROW, `@@ERROR`, XACT_STATE, WAITFOR, PRINT, batch compilation, cancel and timeout
- [errors](docs/errors.md): line numbers, `ERROR_*`, where messages land among results, a statement's whole binder report
- [cursors](docs/cursors.md): lifecycle, sensitivity and concurrency, cursor variables, `WHERE CURRENT OF`
- [ctes](docs/ctes.md): WITH, recursion, where a prefix may appear
- [json](docs/json.md): `JSON_*`, ISJSON, OPENJSON, FOR JSON, JSON paths
- [json-type](docs/json-type.md): the native `json` type, JSON_CONTAINS, `modify`, JSON indexes
- [schemas](docs/schemas.md): name resolution, default schemas, CREATE / DROP DATABASE, `OBJECT_*` / `SCHEMA_*` / `DB_*`, cross-database access, synonyms
- [catalog-views](docs/catalog-views.md): `sys.*`, INFORMATION_SCHEMA, DMVs, wait statistics, performance counters, OBJECTPROPERTY, `sp_help`, `sp_describe_first_result_set`, `sp_who`, `sp_configure`, error log, dependencies, OLE DB schema rowsets
- [extended-events](docs/extended-events.md): event sessions, targets, `system_health`, deadlock and blocked-process reports
- [trace](docs/trace.md): `sp_trace_*`, `fn_trace_*`, the default trace
- [audit](docs/audit.md): server audits and their specifications, `sys.fn_get_audit_file`
- [programmable](docs/programmable.md): functions, views, procedures, dynamic SQL, ALTER / CREATE OR ALTER, WITH RESULT SETS, SCHEMABINDING, DML through views, partitioned views
- [clr-assemblies](docs/clr-assemblies.md): CREATE ASSEMBLY, EXTERNAL NAME modules, CLR types and aggregates, the context connection
- [temp-tables](docs/temp-tables.md): `#t` / `##t`, DROP and TRUNCATE TABLE, temporary procedures
- [table-variables](docs/table-variables.md): `DECLARE @t TABLE`, OUTPUT INTO
- [table-valued-parameters](docs/table-valued-parameters.md): `CREATE TYPE … AS TABLE`, READONLY, ADO.NET TVPs
- [alias-types](docs/alias-types.md): `CREATE TYPE … FROM`, multi-part type names
- [rules-and-defaults](docs/rules-and-defaults.md): CREATE RULE / DEFAULT, `sp_bindrule` / `sp_bindefault`
- [extended-properties](docs/extended-properties.md): `sp_addextendedproperty`, `fn_listextendedproperty`, sensitivity classifications
- [sequences](docs/sequences.md): NEXT VALUE FOR, `sp_sequence_get_range`
- [triggers](docs/triggers.md): DML, DDL, logon and server triggers, INSERTED / DELETED, EVENTDATA, firing order
- [constraints](docs/constraints.md): CHECK, PRIMARY KEY, UNIQUE, computed columns, IGNORE_DUP_KEY, generated constraint names
- [foreign-keys](docs/foreign-keys.md): referential actions, cascades
- [temporal-tables](docs/temporal-tables.md): system versioning, FOR SYSTEM_TIME, history retention
- [change-tracking](docs/change-tracking.md): CHANGETABLE, `CHANGE_TRACKING_*`
- [change-data-capture](docs/change-data-capture.md): `sp_cdc_*`, change tables, `fn_cdc_*`
- [alter-table](docs/alter-table.md): ADD / DROP / ALTER COLUMN, constraints, REBUILD, trust, a DEFAULT's scope
- [indexes](docs/indexes.md): index DDL, columnstore, indexed views, statistics, the access path a read takes, index and storage DMVs
- [partitioning](docs/partitioning.md): partition functions and schemes, SWITCH, filegroups
- [query-hints](docs/query-hints.md): table, join and OPTION hints, plan guides
- [heap-storage](docs/heap-storage.md): pages, reclamation, shrink, the heap latch, LOB chains, row locators
- [dbcc](docs/dbcc.md): DBCC, CHECKPOINT, page numbering
- [plan-cache](docs/plan-cache.md): the plan cache and token memo, what a plan may hold, the plan-cache DMVs
- [transactions](docs/transactions.md): atomicity, the undo log, savepoints, XACT_ABORT, implicit transactions, DDL rollback
- [session-options](docs/session-options.md): SET options, `@@OPTIONS`, SHOWPLAN, STATISTICS IO / TIME
- [locking](docs/locking.md): locks, MVCC, SNAPSHOT / RCSI, deadlocks, timeouts, KILL, escalation, lock DMVs, bound sessions
- [memory-optimized](docs/memory-optimized.md): MEMORY_OPTIMIZED tables, natively compiled modules
- [app-locks](docs/app-locks.md): `sp_getapplock`, EF's migrations lock
- [service-broker](docs/service-broker.md): queues, conversations, activation, event and query notifications
- [vector](docs/vector.md): the `vector` type, VECTOR_DISTANCE, vector indexes, VECTOR_SEARCH
- [agent](docs/agent.md): SQL Server Agent's msdb procedures and reports
- [database-mail](docs/database-mail.md): `sp_send_dbmail`, `sysmail_*`
- [hierarchyid](docs/hierarchyid.md): OrdPath storage, its methods
- [permissions](docs/permissions.md): GRANT / DENY / REVOKE, principals, roles, ownership chaining, EXECUTE AS, logins, credentials
- [encryption-keys](docs/encryption-keys.md): master, asymmetric and symmetric keys, certificates, signing
- [column-encryption](docs/column-encryption.md): Always Encrypted, column master and encryption keys, `ENCRYPTED WITH`, `sp_describe_parameter_encryption`
- [row-level-security](docs/row-level-security.md): security policies, filter and block predicates
- [data-masking](docs/data-masking.md): MASKED WITH, UNMASK
- [graph](docs/graph.md): node and edge tables, MATCH, SHORTEST_PATH
- [full-text](docs/full-text.md): CONTAINS, FREETEXT, word breaking, stoplists, stemming
- [xml](docs/xml.md): the `xml` type and its methods, schema collections, FOR XML, OPENXML, XML indexes
- [spatial](docs/spatial.md): `geography`, `geometry`
- [database-options](docs/database-options.md): ALTER DATABASE, files and filegroups, database states, scoped configuration, Query Store
- [collations](docs/collations.md): collation precedence and conflicts, code pages, sort weights, LIKE / PATINDEX matching
- [grammar](docs/grammar.md): statement parsers, separators, reserved keywords, QUOTED_IDENTIFIER, statements refused as unbuilt
- [sqllogictest](docs/sqllogictest.md): differential testing and its traps
- [bacpac-loader](docs/bacpac-loader.md): `ImportBacpac`, the BCP wire format
- [backup-restore](docs/backup-restore.md): BACKUP, RESTORE, database snapshots, the log chain, the server's disk, detach and attach
- [bulk-and-adhoc](docs/bulk-and-adhoc.md): BULK INSERT, OPENROWSET, OPENDATASOURCE
- [linked-servers](docs/linked-servers.md): four-part names, OPENQUERY, `EXEC … AT`, loopback servers
- [tds-endpoint](docs/tds-endpoint.md): the network listener, RPC, API cursors, MARS over the wire, COLMETADATA, DONE tokens

## Not modeled yet

Status, not decision.
Everything here is unbuilt for cost reasons and is fair game to pick up.
This is a trigger list: [`backlog.md`](docs/backlog.md) carries the weighting, and the linked deep-dive carries the detail and the probe results.
Entries that raise a *real* SQL Server error deliberately are **not** here; they're coverage, and live in their feature's deep-dive.
The feature docs' own **Not modeled yet** sections hold the smaller gaps.

- **A few `SET <option>` toggles still parse and are discarded** — `STATISTICS XML` / `PROFILE`, which return no plans, and `FORCEPLAN`; the `SHOWPLAN_*` plans carry no operator tree → [`session-options.md`](docs/session-options.md#not-modeled-yet).
  The same goes for most `ALTER DATABASE … SET` options → [`database-options.md`](docs/database-options.md).
- **Heap allocation tracking** (a flat page list, no IAM/PFS) → [`heap-storage.md`](docs/heap-storage.md).
- **A binder report's names after a column-free type check in the same term**, and a name only a run reaches → [`errors.md`](docs/errors.md#not-modeled-yet-1).
