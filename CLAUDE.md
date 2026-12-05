# Claude Working Notes

Auto-loaded orientation.
`README.md` is for humans.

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
The living [`docs/claude/backlog.md`](docs/claude/backlog.md) — missing features, fidelity gaps, design choices, exclusions — is ordered by that weighting non-authoritatively; read it before new feature work or pitching a built-in.

**Nothing is permanently out of scope.**
Every gap is a *not yet*: scope statements in this file and under `docs/claude/` are descriptive snapshots of what's built, never decisions to exclude.
The picking-of-battles is a cost ordering, not a boundary — read an unbuilt feature as queued, not closed.
The rare genuinely-settled call is marked **settled — don't re-pitch** and carries its reason; absent that marker, anything is fair game.

## Feature-bundle workflow

1. **Probe.**
   Behavior questions get answered against a real SQL Server 2025 reference (connection in user memory).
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
4. **Update CLAUDE.md and `docs/claude/`.**
   Move bullets between What's-modeled / Not-modeled as scope changes.
   Deep-dives — *and feature-specific quirks/divergences* — live under `docs/claude/`; the Quirks section here is only for cross-cutting divergences with no feature-doc home.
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
`tools/` holds local tooling, in the sln under a `tools` folder so CI compiles it but outside the analyzer and test gates — [`tools/sqllogictest/`](tools/sqllogictest/README.md) is the differential sweep whose in-process replay (`./tools/sqllogictest/replay.sh`, about a minute) catches regressions across millions of generated queries the committed suites never write; run it before committing a change to parsing, binding or expression evaluation.
Shared build settings live in the root `Directory.Build.props` (TargetFramework, nullable, warnings-as-errors, `EnforceCodeStyleInBuild=true` — so `dotnet build` runs the IDE / SSS / MSTEST analyzers and fails on violations); package versions are centralized in `Directory.Packages.props` (NuGet CPM), with deliberate per-project divergences as visible `VersionOverride`s (Tests.Smo pins SqlClient 6.1.x, SMO's supported line, while Tests.SqlClient tests the current 7.x — the reason those two projects stay separate).
Csprojs carry only per-project content.
No separate `dotnet format` pass — it catches nothing build doesn't but line endings, which git settles.
CI matrix: Debug + Release.
`obj/` permission errors mean building outside the dev container; `rm -rf obj/ bin/` clears them.
Building while another long-lived `dotnet` process runs can fail with tens of thousands of bogus `CS0246` "type or namespace not found" errors — MSBuild node reuse racing it, not a code or restore problem, and `rm -rf obj/ bin/` does not clear it.
The tell is that identical back-to-back invocations alternate between failing and clean; build with `MSBUILDDISABLENODEREUSE=1` (add `-m:1` if it persists), or don't build concurrently.
Line endings are LF everywhere, and git is what holds them there: `.gitattributes` `* text=auto eol=lf` stores every text file with LF and checks it out with LF on Windows and Linux alike.
The build doesn't check them — IDE0055 passes a source file an editor saved with CRLF (seen 2026-10-25 on the .NET 10 SDK) — so such a file builds, and its commit stores it with LF.

MSBuild's share of a round trip is a modest fixed cost and the tests themselves are the bulk of it — `SqlServerSimulator.Tests` most of all — so `--filter` saves real time on the csproj path too.
That balance depends on generated directories staying out of MSBuild's default item globs (`DefaultItemExcludes` in the root `Directory.Build.props`): the globs walk a project folder on every evaluation, so a grown `TestResults` tree becomes the dominant cost of even a no-op build.
`dotnet msbuild <proj> /profileevaluation:<file>` names the offending glob if a round trip ever goes mysteriously slow.

**Inner loop: invoke the built test DLL directly**, which skips MSBuild entirely:

```
dotnet test tests/SqlServerSimulator.Tests/bin/Debug/net10.0/SqlServerSimulator.Tests.dll --filter "FullyQualifiedName~Foo"
```

That's somewhat faster than `dotnet test <csproj> --no-build --filter`, which pays MSBuild's fixed cost on top; either serves a tight loop.
Rebuild the one project (`dotnet build src/SqlServerSimulator/SqlServerSimulator.csproj`) when the DLL goes stale; full `dotnet build` + `dotnet test` is the pre-commit checkpoint.
While iterating, add `-p:RunAnalyzers=false` to those rebuilds: the analyzers the build runs (the IDE / CA rules, the SSS rules) roughly double a compile of the library, and almost all of that cost is Microsoft's, not the SSS rules'.
Trim analysis (IL2xxx / IL3xxx) runs only in Release, which CI's Release leg enforces; `dotnet build -c Release` (or `-p:EnableTrimAnalyzer=true`) runs it locally when touching reflection → [`build-analyzers.md`](docs/claude/build-analyzers.md).
The plain `dotnet build` stays the gate, since a style or analyzer violation only surfaces there.
All tests use method-level parallelism.

**No large binary files in the repo** (bacpacs included — the WWI/AW `.bacpac` fixtures live gitignored under `.vs/`, local-only).
Tests get their data by scripting the key shapes in-code (`CREATE TABLE` + inserts, `BacpacBuilder` for import tests), never by committing a fixture blob.

## Architecture

Layout: `Storage/` (pages, types, row encoder/decoder, heap, constraints, lock manager + DMVs), `Parser/` (tokenizer, expressions, query planning + execution), `Simulation/` (per-statement-kind partials), `Schemas/` (`SchemaObject` hierarchy + alias/catalog-view/full-text/spatial/xml-schema-collection types), `Errors/` (exception factory partials), root (`Simulated*` ADO.NET front-door + `Simulation` / `Database` / `Schema` / supporting types).

### Storage
8KB heap pages; rows are encoded bytes navigated column-by-column without rehydrating.
Every non-NULL variable-length column carries a 1-byte inline/pointer marker; a LOB-eligible value flows through a parallel LOB-page chain when real stores it off-row, every other variable-length value starts inline with the largest pushed off-row until the row fits 8060 bytes, and a LOB-eligible value real keeps in its row is then parked off-row past 256 bytes, uncounted by `STATISTICS IO`, since every row read copies the whole row.
Allocation is a flat page list (no IAM/PFS).
**The scan and encode/decode paths are measured hot spots**: `Heap.EnumerateRowsWithAddress` (every table scan), `RowDecoder.ColumnsFor` / `DecodeColumn`, and the `RowEncoder.EncodeRow` / `EncodeRowInto` overloads carry XML docs saying what not to undo and why.
Read them before touching those members → [`heap-storage.md`](docs/claude/heap-storage.md).
**Sessions write one heap at once under IX**, so every page mutation runs under the heap's latch (`Heap.EnterLatch`), which is never held across a wait on another session, and readers take none — they validate against its sequence; a new page-writing path takes the latch, and a new insert site goes through `Simulation.InsertRow` so its row lock and version entry publish with the row → [`heap-storage.md`](docs/claude/heap-storage.md#concurrent-writers-the-heap-latch).

### Type system
`SqlType` / `SqlValue` is the storage-layer pair.
Three coercion paths: `SqlValue.Coerce` (runtime values), `SqlType.Promote` (static unification for CASE / set ops / COALESCE), `SqlType.PromoteForArithmetic(a, b, op)` (per-operator decimal/integer/money/float result type — single source of truth for `TwoSidedExpression.GetSqlType` + `DecimalArithmetic`; static/runtime parity required since the row encoder rejects type mismatches).

### Selection
`Selection.cs` + `Selection.Execution.cs` are a partial-class pair.
`Parse → Selection`, `Execute → SimulatedSqlResultSet`.
Correlated subqueries re-run the plan per outer row via `outerResolver` (execute) / `outerTypeResolver` (parse), both walking arbitrary depth via `ParserContext.OuterTypeResolver` + the runtime arg.
**Derived tables in FROM are always deferred** (`FromSource.LateralPlan`), matching SQL Server's "any FROM derived table can correlate" — needed because outer refs in WHERE/ON resolve through `Run`, not `GetSqlType`.
A deferred source whose rows can't change across one enumeration — any **non-leftmost, non-APPLY** `LateralPlan` source (derived table / CTE / view / generator), plus every catalog view — is executed once per enumeration by `MaterializeUncorrelatedDeferredSources` instead of once per left-side row, which also makes it hash-join-eligible; APPLY keeps per-row execution, and a `NEWID()` a body projects is re-drawn per output row by the reader, as real merges the body — see [`joins.md`](docs/claude/joins.md#deferred-sources-materialize-once-per-enumeration).

### Multi-source rows
`FromSource[]`; enumeration rows are `byte[]?[]`, one slot per source, null = NULL-filled outer-join side.
Column resolution is qualifier-aware via `FindSourceColumn` / `ResolveAcrossTuple` (ambiguous unqualified name → Msg 209), memoized per enumeration in `SourceColumnMemo`, which is execution-scoped per the plan-cache shared-plan contract.
**Per-row resolver loops use the hoisted-scaffolding pattern**: one mutable-capture tuple slot + one cached _self-referencing lambda_ + one `RuntimeContext` per loop.
Never pass a local function as its own `selfRecursive` argument; that allocates a delegate per resolution per row, which once measured as 41% of profile bytes.
The same rule reaches the _arrays_ a per-row loop fills (grouping keys, hash-join bucket keys, bounded-`TOP` projections): write into reused scratch and copy out only where something retains them.
The aggregate executor accumulates straight off the enumeration for a single grouping set, which is observable in _which_ error a row raises → [`query.md`](docs/claude/query.md#streaming-accumulation-and-where-an-error-surfaces).
A base row's heap address reaches an expression as a `RowLocator` name the tuple resolver binds below -1, read from a map the heap row producers fill only while a statement installs one; a consumer that needs a row's identity past a projection, sort or window asks for it this way rather than threading addresses through a stage → [`heap-storage.md`](docs/claude/heap-storage.md#row-addresses-reach-expressions-through-a-row-locator).

### `MultiPartName`
Readonly struct, up to 4 inline slots.
API: `Leaf`, `ImmediateQualifier` (null when unqualified — pair with `Collation.Baseline.Equals(name.ImmediateQualifier, "INSERTED")`, which folds null into `false`), `Count`, `ToString()`.

### Matching a name against a fixed vocabulary
Three matchers: string constants / `Ordinal[IgnoreCase]` compares, `BuiltInToken` (spec-defined tokens), and a `Collation` (mandatory for user identifiers).
Pick by the semantics the site needs, then keep the shape simple: a short ordinal chain beats a `Frozen*` lookup at accept-list size → [`collations.md`](docs/claude/collations.md#fixed-tokens-builtintoken).

### Exception factories
`SimulatedSqlException` ctor is private; each error case is an `internal static` factory in a topical partial (`TypeErrors`, `SchemaErrors`, `ConstraintErrors`, `ResolutionErrors`, `QueryErrors`, `SyntaxErrors`).
The number lands in `Data["HelpLink.EvtID"]`.
**Grep for an existing factory before adding one.**

### Expression evaluation
`Expression.Run(RuntimeContext)` (runtime) and `Expression.GetSqlType(BatchContext, …)` (static, for projection schema) must agree on result type — drift breaks union/CASE/coalesce schema.
Both take a `BatchContext` so database-dependent result types (notably the collation of literal / CAST / function-result strings) stay in parse/runtime parity.
`RuntimeContext` bundles `ResolveColumn` (per-row lookup) + `Batch`; expressions needing batch/session/database state read `runtime.Batch.*`.
`BooleanExpression.Run` returns `bool?` (three-valued); WHERE/MERGE-ON exclude UNKNOWN, CHECK passes it.
Aggregates: subclass `Aggregator` (`Add(SqlValue)` / `Result()`), register in `AggregateExpression`'s dispatch.

### Context layering
Six scopes, one home each.
**Add new state to whichever class matches its true scope** — when in doubt, ask who outlives whom.
Field rosters live in the source XML docs; this captures only identity + load-bearing contracts.

- **`Simulation`** = server / instance.
  Holds the `Databases` dict and the `init`-only `ServerCollationName`, which seeds every new `Database` ([`collations.md`](docs/claude/collations.md#server-level-seed-simulationservercollationname)).
  Its public surface is whatever `QualityTests.PublicApiWhitelist` lists.
- **`Database`** (internal) = one database.
  Holds `Schemas`, `CompatibilityLevel`, `CollationName`, the rowversion counter (`@@DBTS`), the MVCC version store, and the principal / permission / extended-property / full-text / DDL-trigger surfaces.
  All four system databases are seeded at construction, and a fresh connection lazily seeds and lands on `simulated`; ids, the id allocator and `has_dbaccess` are in [`schemas.md`](docs/claude/schemas.md).
  `#temp` routes through the connection's `TempTables`, not the seeded `tempdb`.
  A three-part name routes reads and writes cross-database, with per-database state following the *target* (`HeapTable.OwningDatabase` / `BatchContext.DatabaseFor`) while `@@ROWCOUNT` / `SCOPE_IDENTITY` / the transaction stay the session's → [`schemas.md`](docs/claude/schemas.md#cross-database-writes).
- **`Schema`** (internal) = one namespace in a database.
  Holds the object dicts (`HeapTables` / `Functions` / `Views` / `Procedures` / `Sequences` / `Triggers` — DML triggers share the object namespace) + the type namespace (`TableTypes` / `AliasTypes` / `XmlSchemaCollections`).
  Schema-qualified refs route through `Database.Schemas[<schema>]`; unqualified falls back to `DefaultSchemaName` (`"dbo"`).
- **`SimulatedDbConnection`** = session.
  Holds the `@@`-state (`SCOPE_IDENTITY` / `@@ROWCOUNT` / `@@ERROR`), `CurrentDatabase` / `CurrentTransaction`, per-session `TempTables`, `NestingLevel`, isolation and lock-timeout settings, and two contracts:
  - `Session`: the one-way `SessionToken` every shared structure names the session by, so an abandoned connection can be reclaimed → [`locking.md`](docs/claude/locking.md#abandoned-session-reclamation).
  - `Security`: the login, database principal and impersonation stack; the default is dbo everywhere, and dbo bypasses same-database checks → [`permissions.md`](docs/claude/permissions.md).
  - `ResumeRequest`: MARS requests (`SessionRequest`, in-process commands included) take turns on these fields between statements, each parking its own copy while another runs, so state real keeps per request joins `SessionSettings` (published as the request ends) or the parked execution state → [`tds-endpoint.md`](docs/claude/tds-endpoint.md#mars-multiple-active-result-sets).
  Full roster in the source XML docs.
- **`BatchContext`** (internal, `Parser/`) = one command execution.
  Owns the `ParserContext` (parse-time scratch) + batch-lifetime runtime state: `Variables`, `TableVariables` (`@t`), `CurrentUndoLog`, `CurrentTableVarUndoLog` (statement-only, disjoint from the tx-scoped log so `ROLLBACK TRAN` skips `@t`), `UdfFrame` / `ProcFrame` (non-null in a UDF/proc body — gates value-form `RETURN`).
  Exposes the **resolver contract** the parser depends on:
  - `TryResolveTable` — `#foo` → `Connection.TempTables` (any qualifier); `@t` → `TableVariables` (1-part only); else named schema, an unqualified name searching the principal's default schema (a module body's own schema) before `dbo`.
    An unqualified `CREATE` target asks `TryResolveCreateSchema` instead.
  - `TryResolveFunction` — 2-/3-part only.
    `TryResolveProcedure` accepts 1-part.
    `TryResolveTableType` accepts 1-part + `dbo` fallback.
  - `ParseObjectName(context, acceptTableVariable=false)` — 1-4-segment dotted form, compresses empty middle segments.
    `acceptTableVariable` routes `@t` to a 1-part leaf at DML/FROM sites, rejects it elsewhere.
  - Threaded into every `Expression.Run(RuntimeContext)` via `runtime.Batch`.
  - UDF/proc invocation allocates a child `BatchContext` via the body ctor: parameters pre-seed `Variables`, the frame is set, the body text re-tokenizes through a synthesized `SimulatedDbCommand`.
    UDF bodies discard yielded result sets; proc bodies forward them.
- **`StatementContext`** (internal, `Parser/`) = the dispatch loop's per-statement frame.
  Allocated once per batch and overwritten at the top of each iteration; holds `UtcNow` (the per-statement freeze the time scalars read).
  Nested statements overwrite it too, so what one statement's dispatch reads after its nested ones ran lives on its `StatementLifecycle` (`Simulation.StatementLifecycle.cs`), a struct local whose phases — begin, enter / leave, run, settle and route an error, then what the ending sends — are where a new cross-cutting per-statement concern plugs in.

**Don't stack misfit state into these buckets unthinkingly**: if no scope fits, introduce the missing one, don't squat on a neighbor.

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
- **SSS017**: no `!` on a value already declared not-null (a non-nullable parameter, local, field, property or method result, a value type, `this`, `new`, a string); it stands in for the SDK's IDE0370, disabled for build speed → [`build-analyzers.md`](docs/claude/build-analyzers.md).
- **SSS018**: a disposable `new` that is only used through its members, or thrown away at once, is declared `using`; it stands in for CA2000, disabled for build speed, so an ownership transfer it can't see takes the pragma.
- **SSS019**: no BCL numeric operation whose result moved between .NET 10 and .NET 11 — a `double` / `float` → `decimal` conversion, `Math.Round(double, int)`, `RadiansToDegrees` / `DegreesToRadians`; the message names the engine's runtime-independent replacement.
- A deliberate exception takes `#pragma warning disable SSSnnn` plus a one-line rationale.
- **MSTEST0049**: async tests thread `TestContext.CancellationToken` (`public TestContext TestContext { get; set; } = null!;`).
- **MSTEST0037**: prefer `Assert.IsEmpty(values)` and typed asserts over generic ones.

## Style notes

- **A doc line earns its place only when the information isn't already in the repo, and belongs as close to the code as it can get.**
  Restating the repo is worse than writing nothing: the copy drifts, and the drifted copy is trusted.
  The observed failure is always the same shape — a doc describing a gap that had since been closed, or pointing at a member that had been renamed.
  - **Distance is decay.** Prefer, in order: an analyzer or test that fails the build; an XML doc on the declaration itself; a comment at the site; a feature doc under `docs/claude/`; `CLAUDE.md`.
    Each step out is a step further from the thing that would have to change with it, so put a fact at the innermost level that can hold it and stop there.
    A rule you can enforce should never be a sentence instead.
  - **`docs/claude/` earns what no single declaration owns**: probe results against real — *especially* the negative ones and the ones we deliberately don't match — measurements and the conclusion they license, roads not taken and what made the cheaper rule wrong, cost orderings, and invariants spanning files.
  - **`CLAUDE.md` earns only what you need before knowing which file to open.**
  - **Don't write** what a grep answers: message numbers and wordings (the error factories carry them in XML docs that can't drift from the code they sit on), which shapes are accepted or rejected (the test suites are the behavior contract), member / type / column rosters.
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
  A gap the user has parked says **Deferred until requested**: listed so its findings stay findable, picked up only when a user asks (see [`backlog.md`](docs/claude/backlog.md)).
  Heading vocabulary in `docs/claude/`: **Not modeled yet** for absences, **Divergences** for shipped-but-not-byte-identical, and real's-own-error rejections fold into the feature's modeled description rather than any gap list.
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

**Raising real SQL Server's own error is modeled behavior**, so a rejection lives in its feature's deep-dive alongside what the feature accepts, never in a gap list — accepting the statement instead would regress fidelity, and the simulator accepting what real rejects is the more dangerous divergence direction (see the over-permissive section of [`backlog.md`](docs/claude/backlog.md)).
Distinguish one from a *gap* that happens to raise: the `SEMANTIC*` rowsets raise `NotSupportedException` because semantic search is unbuilt, which is a not-yet.

### EF Core adapter coverage
`UseSqlServerSimulator(...)` covers seven SqlParameter-downcast pairs: `DateOnly→date`, `DateTime→date`, `DateTime→smalldatetime`, `TimeOnly→time(N)`, `TimeSpan→time(N)`, `decimal→money`, `decimal→smallmoney`.
Without the adapter these throw at SaveChanges.
MAX-string family flows through plain `UseSqlServer`.

### Feature reference

Per-feature deep-dives live under `docs/claude/`.
Each entry below is a **trigger, not a summary**: it names the area well enough to match your task against, and the linked doc is the catalog.
So an entry's silence means nothing — **grep the linked file before concluding something isn't modeled**, and read it before working in that area.
Where an entry carries a second clause it is because that fact changes what you'd *write*, not merely what you'd find.

- **Built-in scalars** — the math / date / string / bit families, HASHBYTES / CHECKSUM, the cryptographic family, FORMAT, COMPRESS, the built-in TVFs, `@@`-constants, SESSION_CONTEXT / CONTEXT_INFO, `sys.fn_*`, ODBC escapes, and `SET DATEFIRST` / `SET LANGUAGE`.
  One shared seam narrows every integer argument, so a new id / position / count parameter gets its range error for free by routing through it → [`scalars.md`](docs/claude/scalars.md).
- **The native `REGEXP_*` family** (SQL Server 2025) — the four scalars, the `REGEXP_LIKE` predicate, the two rowset members, and the RE2 pattern dialect the simulator translates into .NET `Regex`.
  RE2 is not a `Regex` subset in either direction: some constructs are refused and others silently mean something else → [`scalars.md`](docs/claude/scalars.md#the-native-regexp_-family-sql-server-2025).
- **Legacy LOB** — where `text` / `ntext` / `image` can't go, binary `SUBSTRING`, `TEXTPTR` / `TEXTVALID`, and `READTEXT` / `WRITETEXT` / `UPDATETEXT`, the `BULK` forms included.
  A bulk form **suspends its batch** on its connection, and the connection's next command resumes it in place of its own text.
  The non-comparable rejections split by *slot* rather than by type, so `xml` and the spatial pair share most of them → [`legacy-lob.md`](docs/claude/legacy-lob.md).
- **Type promotion and arithmetic** — `Promote` / `PromoteForArithmetic`, `Storage/Decimal38`, decimal precision-scale, integer overflow and literal typing.
  `PromoteForArithmetic` is the single source of truth for both `GetSqlType` and the runtime; **they must agree**, because the row encoder rejects a type mismatch.
  Whether two types may unify, compare or meet in an operator — and which error real raises when not — is a probed per-class grid (`SqlType.PairRules.cs`), checked while compiling → [`arithmetic.md`](docs/claude/arithmetic.md).
- **`Cast` / coercion** — CAST / CONVERT / TRY_* / PARSE, the string→date grammar with `SET DATEFORMAT` and the per-style CONVERT inputs, and the `float` / `real` → string style split.
  Conversion *legality* is settled from the two types while compiling, so a typed NULL and an empty rowset raise it too → [`casting.md`](docs/claude/casting.md).
- **`SimulatedDbDataReader` client surface** — typed accessors, `GetOrdinal` precedence, the client-side rounding and materialization divergences, the in-process MARS rules, under which an open reader is a request whose batch runs ahead of it, and the `SELECT` (or DML statement's `OUTPUT` rows) that sends its rows as its reader reads them, suspended between windows on `ASYNC_NETWORK_IO` with the locks of its position while the session's other requests run beside it.
  A suspended statement's per-statement state on the connection — its LOB epoch, snapshot, statistics, timeout — parks with its request (`SimulatedDbConnection.ParkRequest`), so new state of that kind joins the park.
  The suspension lives inside the batch's outcome stream, so a new loop over a streaming command's outcomes passes over `SimulatedRowsProduced` markers.
  Under lock contention the statement produces on a thread of its own while its reader reads, so a new path into a session's engine waits that out first (`SimulatedDbConnection.JoinBackgroundProduction`), and a new read path takes a row another request of the statement's transaction wrote as the statement found it (`BatchContext.TryReadOwnWrite`).
  A streaming command's DML statement that may reach a trigger whose body may send rows runs on a thread of its own too (`StatementCoroutine`), so the trigger's rows go out as they are read: a new statement form that sends rows must count in `TriggerBodyScan`, and engine state a statement reads must not be thread-affine → [`data-reader.md`](docs/claude/data-reader.md).
- **`Selection`, aggregates, window functions, set ops, CASE, OFFSET/FETCH, `TOP`, named windows, `TABLESAMPLE`, `SET ROWCOUNT`, the row order a query without ORDER BY returns** — with the aggregate / GROUP BY binding rules and the frame-and-ordering gates.
  A grouping *expression* covers a matching projection sub-expression rather than the columns it names, and the parallel grouped accumulation ships **off by default** → [`query.md`](docs/claude/query.md).
  A derived source's column may be computed by its reader, where the reader uses it, rather than by its body, so a new path reading such a column goes through `Selection.ReadSourceColumn`, never the row's bytes, and a body may carry hidden trailing columns for it, which a new path walking a source's columns by position skips → [`query.md`](docs/claude/query.md#a-read-column-is-evaluated-where-its-reader-uses-it).
  A derived table's, view's or CTE's body computes only the columns its reader names (`ProjectionDemand`), so a new clause reading a source joins `NoteProjectionDemand`'s walk, and a new path reading a body's rows by position hands it no demand → [`query.md`](docs/claude/query.md#columns-no-reader-reads).
- **Subqueries** — EXISTS / IN / scalar / quantified, three-valued rules, arbitrary-depth correlation, and the two decorrelation transforms.
  Whether an inner plan runs once per statement or once per outer row is decided by a **runtime probe**, not by parse-time inspection → [`subqueries.md`](docs/claude/subqueries.md).
- **Outer-scope correlation from the select list, and aggregate ownership across scopes** — the FROM clause binds before the select list, which is SQL Server's binder order rather than the written one, and an aggregate reading only an enclosing query's columns belongs to that query wherever it is written → [`query.md`](docs/claude/query.md#outer-scope-correlation-in-the-select-list).
- **JOIN / APPLY** — every join kind, comma-FROM, the hash-vs-nested-loop choice, WHERE pushdown and the narrowed-source-first reorder.
  A deferred FROM source that can't change across one enumeration is materialized once; APPLY isn't, and a body's `NEWID()` column is re-drawn per output row → [`joins.md`](docs/claude/joins.md).
- **`PIVOT` / `UNPIVOT`** — both attach as a postfix wrapper on the derived-table `LateralPlan` seam → [`pivot.md`](docs/claude/pivot.md).
- **UPDATE / DELETE / INSERT…SELECT / SELECT…INTO / MERGE / OUTPUT, composable DML**, plus rowversion, the identity helpers and `@@ROWCOUNT` → [`dml.md`](docs/claude/dml.md).
  A client `OUTPUT` a streaming consumer reads makes the executor hand its rows back unwritten, each row's write running as it is sent, in the order real's plan for the shape writes them (`Simulation.WriteOrder`), so a new executor path picks its order → [`data-reader.md`](docs/claude/data-reader.md#a-dml-statements-output-rows).
- **Variables, control flow, TRY/CATCH + THROW + ERROR_\*, `@@ERROR` / `@@TRANCOUNT` / `XACT_STATE`, `WAITFOR DELAY` / `TIME`, PRINT, GOTO, batch compilation, statement errors inside procedure and dynamic-SQL bodies, and the safe points where a cancel or `CommandTimeout` ends a running statement** — a new row loop that can run long polls `BatchContext.PollCancellation`.
  Every batch walks once in skip mode before it runs, so a check that reads session state or live rows (a cursor, `IDENTITY_INSERT`, a variable's value, a lock) must wait for `!IsSkipping` or it fails batches real runs.
  Blocks, `TRY`, `IF`, `WHILE` and procedure or dynamic-SQL calls stream their statements' outcomes so a request can pause inside them, so a body run by gathering its outcomes into a list is one no request pauses inside → [`control-flow.md`](docs/claude/control-flow.md).
- **Error diagnostics** — line-number rules per context, `Server` / `Procedure` population, `ERROR_LINE` / `ERROR_PROCEDURE` parity, where informational messages (PRINT, Msg 3621 / 8153 …) and a compile's non-aborting errors land among a batch's results and errors, and a statement's whole binder report.
  A failing statement is **read again** for that report, so a site that meets a name miss records it on `BatchContext.BindErrors` when one is installed rather than throwing → [`errors.md`](docs/claude/errors.md).
- **Cursors** — the full lifecycle, the sensitivity / scrollability / concurrency matrix, cursor variables, multi-source and deferred-source cursors, `WHERE CURRENT OF`.
  Several ordinary shapes silently **convert** a cursor's sensitivity, and a keyless table converts it to read-only → [`cursors.md`](docs/claude/cursors.md).
- **CTEs** — the shapes, the recursive member's restrictions, the declared column list's scoping, and where a `WITH` prefix may appear → [`ctes.md`](docs/claude/ctes.md).
- **JSON** — the JSON_\* scalars, ISJSON, OPENJSON, `FOR JSON`, and one shared path parser, SQL Server 2025's advanced array accessors (`[*]`, ranges, lists, `last`, `.*`) and `JSON_QUERY … WITH ARRAY WRAPPER` included.
  Every one of them reads the document left to right and stops as soon as the path is settled, so the same document can raise for one path and answer for another.
  Whether a value embeds in a JSON producer as JSON or as a quoted string is a mark on its `nvarchar` type (`NVarcharSqlType.jsonText`), so a new JSON-producing function returns `SqlType.JsonTextMax` → [`json.md`](docs/claude/json.md).
- **Name resolution, per-principal default schemas, schemas, CREATE / DROP DATABASE, the `OBJECT_*` / `SCHEMA_*` / `DB_*` scalars, cross-database reads and writes, synonyms** — with the reserved-schema pin.
  An unqualified name searches the principal's default schema before `dbo`, but a module body's queries search the module's own schema, so a new module-body batch site sets `BatchContext.ModuleSchema`.
  An unresolved column splits by *what* failed: a bad qualifier is Msg 4104 on the whole name, everything else Msg 207 on the leaf.
  A module body runs in the database that owns it, entered through `ModuleDatabaseScope`, which a new module-invocation path must enter too → [`schemas.md`](docs/claude/schemas.md).
- **System metadata surfaces** — the `sys.*` / `INFORMATION_SCHEMA.*` views, the system base tables and internal tables every database lists in them, `OBJECTPROPERTY`, the `sp_help` family, `sp_describe_first_result_set`, `sp_who`, `sp_configure`, the OLE DB schema-rowset procedures a real server's linked server reads the simulator through, the SQL Server error log and its readers and writers, and the expression-dependency surfaces.
  All six dependency surfaces project from one walk of stored definition **text**, which is what reproduces real's name-based refresh rules.
  The metadata views' rows persist **across statements** (`Simulation.CatalogRows`), so a new path that changes what one projects must invalidate that cache.
  The wait statistics and performance counters count only what their seams see — a finished wait through `Simulation.RecordWait`, a lock request through `LockManager.TryAcquire` — so a new wait or lock path goes through them → [`catalog-views.md`](docs/claude/catalog-views.md).
- **Extended Events** — the engine's catalog (`sys.dm_xe_packages` / `_objects` / `_object_columns` / `_map_values`), real's own rows zipped into the assembly from `ExtendedEvents/Metadata/`; `CREATE` / `ALTER` / `DROP EVENT SESSION` with predicates, actions, targets and options, `system_health` and the other default sessions, the `sys.server_event_session*` catalog and the running-session `sys.dm_xe_session*` views, the events fired (`error_reported`, the batch, RPC, statement and module pairs, login and logout, waits, attention, the object, lock-timeout, escalation and `auto_stats` events, the blocked-process report and the deadlock reports `system_health` keeps and trace flags 1204 / 1222 log) into the ring-buffer, counter, histogram, pairing and file targets, and `sys.fn_xe_file_target_read_file`.
  A session definition is immutable, so an `ALTER` builds a replacement that a refusal partway discards; `error_reported` fires from `StatementLifecycle.RouteError` and the connection's `PendingMessageQueue`, so an error or numbered message raised past both fires none; a new firing site asks `XeEvents.Takes` for its `XeEventKind`, one array read, before building anything → [`extended-events.md`](docs/claude/extended-events.md).
- **SQL Trace** — `sp_trace_create` / `setevent` / `setfilter` / `setstatus` / `generateevent` with real's errors and return codes, `sys.traces`, the `fn_trace_get*` functions, `fn_trace_gettable` over a trace's in-memory files and their rollovers, the default trace's object events, and the trace catalog views, real's rows zipped from `Trace/Metadata/`.
  A trace class fires off the Extended Events firing it maps onto (`XeEvents.Fire` delivers to `TraceEvents`), so a new Extended Events firing site reaches traces too; a trace's rows are the simulator's own form, never a file real's tools read → [`trace.md`](docs/claude/trace.md).
- **SQL Server Audit** — `CREATE` / `ALTER` / `DROP SERVER AUDIT` and the server and database audit specifications, their catalog views, `sys.dm_server_audit_status`, `sys.dm_audit_actions` / `_class_type_map` (real's rows zipped from `Audit/Metadata/`), the records audits write and `sys.fn_get_audit_file` reading them back.
  A record is a firing of the private `SecAudit.audit_event`, judged by the audit's predicate as an event session's is; a new audited site builds an `AuditOccurrence` for `AuditEvents.Write` only after `Simulation.RunningAudits` is non-null → [`audit.md`](docs/claude/audit.md).
- **Scalar UDFs / TVFs / views / stored procs / dynamic SQL, the `ALTER` / `CREATE OR ALTER` path, `WITH RESULT SETS`, `WITH SCHEMABINDING`, DML through views, CTEs and derived tables, partitioned views**.
  A module body **binds at CREATE** — every binder error at once, in source order — while a missing object still defers, and a scalar UDF a query inlines compiles with that query, which is when a body naming a dropped object fails → [`programmable.md`](docs/claude/programmable.md).
- **CLR assemblies** — `CREATE` / `DROP ASSEMBLY`, `EXTERNAL NAME` scalar and table-valued functions, procedures, triggers and `CREATE AGGREGATE`, CLR user-defined types (`CREATE TYPE … EXTERNAL NAME`), the context connection, `Simulation.EnableClr` and `clr enabled`, static SAFE verification, `clr strict security` and the trusted-assembly list.
  Only a `SAFE` assembly built for the .NET Framework registers, as on real's Linux server, so a test assembly is compiled against the Framework reference assemblies (`ClrFrameworkFixture.Compile`), never emitted for .NET.
  A registered assembly's `System.Data` and `Microsoft.SqlServer.Server` references resolve to a load-context shim, the embedded `SqlServerSimulator.ClrShim` build, which also carries the in-process `System.Data.SqlClient` provider → [`clr-assemblies.md`](docs/claude/clr-assemblies.md).
- **`#foo` / `##foo` routing, DROP TABLE, TRUNCATE TABLE, temporary procedures (`#p` / `##p`)** — a temporary procedure lives in `tempdb`'s `dbo` under its padded name but binds in the database it was created in → [`temp-tables.md`](docs/claude/temp-tables.md).
- **`DECLARE @t TABLE`, table-variable DML, `OUTPUT … INTO`** — the column features ship; real's own `DECLARE` grammar refuses named constraints and FKs → [`table-variables.md`](docs/claude/table-variables.md).
- **`CREATE TYPE … AS TABLE`, TVP params + `READONLY`, ADO.NET TVP** → [`table-valued-parameters.md`](docs/claude/table-valued-parameters.md).
- **`CREATE TYPE … FROM <builtin>` (scalar alias types / UDDTs), multi-part type references** → [`alias-types.md`](docs/claude/alias-types.md).
- **`CREATE DEFAULT` / `CREATE RULE`, `sp_bindefault` / `sp_bindrule` and their unbind pair, Msg 513** — a binding sets the column's ordinary default expression, and a rule judges only the columns a write sets → [`rules-and-defaults.md`](docs/claude/rules-and-defaults.md).
- **`sp_addextendedproperty` / `fn_listextendedproperty` / `sys.extended_properties`** → [`extended-properties.md`](docs/claude/extended-properties.md).
- **`CREATE/ALTER/DROP SEQUENCE`, `NEXT VALUE FOR` and its `OVER (ORDER BY …)`, `sp_sequence_get_range`, `sys.sequences`** — a reference is refused in nine distinct contexts, all settled at parse, so the sequence never advances → [`sequences.md`](docs/claude/sequences.md).
- **DML, DDL and server-scope triggers** — `CREATE TRIGGER`, `INSERTED` / `DELETED`, `EVENTDATA()`, `UPDATE(col)` / `COLUMNS_UPDATED()`, firing order, the two nesting options, and `ON ALL SERVER` triggers: logon triggers firing on every session open (in-process, TDS login and pooled reset) and server-scope DDL triggers.
  A trigger body has **no atomic scope of its own**: it and the firing statement roll back as one unit → [`triggers.md`](docs/claude/triggers.md).
- **CHECK / PRIMARY KEY / UNIQUE enforcement, the computed-column rules, `IGNORE_DUP_KEY`** — enforcement shares the per-`Heap` seek cache with reads and FK checks → [`constraints.md`](docs/claude/constraints.md).
- **`FOREIGN KEY` + referential actions** — including the child triggers a cascade fires and its mutual exclusion with an `INSTEAD OF` trigger over the same verb → [`foreign-keys.md`](docs/claude/foreign-keys.md).
- **`PERIOD FOR SYSTEM_TIME`, the history sibling and its validation, `DATA_CONSISTENCY_CHECK`, `HISTORY_RETENTION_PERIOD`, all five `FOR SYSTEM_TIME` query forms over tables and views, the `TRANSACTION_ID` / `SEQUENCE_NUMBER` generated columns** — a schema change to the base reaches its history too → [`temporal-tables.md`](docs/claude/temporal-tables.md).
- **Change tracking** — the database and table switches, `CHANGETABLE(CHANGES | VERSION …)`, `WITH CHANGE_TRACKING_CONTEXT`, the `CHANGE_TRACKING_*` scalars and catalog.
  Tracked writes ride the undo log and draw **one version per committing transaction** in `UndoLog.Commit`, so a new write site records through `TableChangeTracking` or its rows go untracked → [`change-tracking.md`](docs/claude/change-tracking.md).
- **`ALTER TABLE` ADD / DROP / ALTER COLUMN + CONSTRAINT, the period pair, `REBUILD`, trust toggling**.
  A DEFAULT expression has an **empty scope** — a name inside one is Msg 128 even when it *is* a column → [`alter-table.md`](docs/claude/alter-table.md).
- **`CREATE INDEX`, inline indexes, columnstore indexes, indexed views, `ALTER INDEX`, disabled indexes, `CREATE` / `UPDATE STATISTICS`, the statistics lifecycle and `DBCC SHOW_STATISTICS`, the index DMVs, computed columns as keys** — plus the **access-path choices** a read makes over the per-`Heap` seek cache, which is where query throughput actually lives.
  A scan of a clustered table follows its **key order**, not write order, so an unordered result or a bare `TOP` over one reads by key.
  A statistic is a **snapshot** of the rows it was last built over, refreshed or auto-created as a query's predicates parse, so a new write path must count its modifications (`HeapTable.NoteColumnsUpdated`), and a new read or write path charges the index usage counters (`IndexUsageAccounting`).
  The storage views' page figures replay each rowset into real's page layout from the rows' history, so a new path that builds an index records it (`HeapTable.NoteLayoutBuild`) and a new insert site goes through `Simulation.InsertRow` → [`indexes.md`](docs/claude/indexes.md).
- **Partitioning** — `CREATE` / `ALTER` / `DROP PARTITION FUNCTION` and `SCHEME`, `$PARTITION`, tables and indexes `ON scheme(column)`, the per-partition catalog, `TRUNCATE … WITH (PARTITIONS …)`, `ALTER TABLE … SWITCH`, per-partition `DATA_COMPRESSION`, and `ALTER DATABASE … ADD | REMOVE FILEGROUP`.
  A partition is a **logical assignment** computed from the row's partition column, never a separate store, so every per-partition count reads the whole table → [`partitioning.md`](docs/claude/partitioning.md).
- **Table hints (`WITH (NOLOCK …)`), inline join hints, statement `OPTION (…)` hints and plan guides**, including `FORCESEEK`'s nested form, the lock-hint conflict matrix, the plans real refuses under the access-path and join hints (Msg 8622, settled while the batch compiles) and the legacy no-`WITH` parenthesized form.
  A statement's `OPTION` clause is checked against every query it parsed once its outermost query ends (`SettleStatementHints`), so a new statement kind that takes one routes through `ParseOptionalDmlOptionClause` → [`query-hints.md`](docs/claude/query-hints.md).
- **Heap page lifecycle** — reclamation / reuse, tail-only shrink, `DBCC SHRINKDATABASE` / `SHRINKFILE`, `Heap.RowCount`, which callers may take the reused encode buffer, the heap latch concurrent writers share and the optimistic reads beside it, and why a freed LOB chain waits for every statement that began before it was freed → [`heap-storage.md`](docs/claude/heap-storage.md).
- **DBCC and `CHECKPOINT`** — the cache commands, `USEROPTIONS`, `OPENTRAN`, `SQLPERF`, `LOGINFO`, the `TRACE*` trio, `HELP`, `CHECKCONSTRAINTS`, the consistency checks and table maintenance, `SHOWCONTIG` and `IND`, with their messages, permissions and `@@ROWCOUNT` rules.
  The page-level surfaces — `IND`, `SHOWCONTIG`, `CHECKALLOC`, the buffer descriptors, `sys.dm_db_database_page_allocations` — share one numbering of file 1 (`BuiltInResources.MapPages`), so a new one reads its ids there.
  A `WITH` word that is no DBCC option stops the batch at compile, everything else raises as the statement runs → [`dbcc.md`](docs/claude/dbcc.md).
- **Per-`Simulation` plan cache and token memo** — the two reuse layers over a repeated `CommandText`; the plan cache holds SELECT sequences and per-statement `SELECT` / `INSERT` / `UPDATE` / `DELETE` / `MERGE` plans — joined, through a view, holding subqueries and under a `WITH` prefix included — for a batch and for a procedure's, trigger's, function's or dynamic batch's body alike.
  Cached plans are **shared**, so per-execution state belongs on `StatementContext`, never on the plan, and so does anything decided for the principal: a permission check made while parsing goes through `PermissionEnforcement.CheckWhileParsing` so a replay repeats it, and a mask rides the plan as a definition.
  A first compile's plain queries and writes run on the compile walk's own parse, made under `BatchContext.ParsesForRun`, so a new parse-time act on the server — a lock, a wait, a message, a statistic — logs for the replay or declines the attempt there, never happening while the batch compiles.
  A write's parse for the run ends at its split point (`NoteDmlPlan`), so a new write route that runs rows before reaching one declines under `ParsesForRun`, as `RouteViewWrite` does.
  The plan-cache DMVs (`sys.dm_exec_cached_plans`, `dm_exec_query_stats`, the module stats and plan-handle functions) read neither layer but a registry of what *real* would keep (`Simulation.CachedPlans`), fed from the statement capture Query Store shares → [`plan-cache.md`](docs/claude/plan-cache.md).
- **Transactions** — statement atomicity, the undo log, BEGIN / COMMIT / ROLLBACK / SAVE, `SET XACT_ABORT`, `SET IMPLICIT_TRANSACTIONS`, and the rare transaction-*aborting* error class that unwinds the whole stack → [`transactions.md`](docs/claude/transactions.md).
- **Session `SET` options** — which carry state, the parse-time pair against the run-time rest, how far a module body's `SET` reaches, `@@OPTIONS` / `ANSI_DEFAULTS` / `ANSI_NULL_DFLT_*` / `NOEXEC` / `SHOWPLAN_*` / `PARSEONLY` / `DEADLOCK_PRIORITY`, and the `STATISTICS IO` / `TIME` messages.
  A new option's state joins `SimulatedDbConnection.SessionOptionScope` so a body's `SET` reverts on return and a MARS request works on its own copy (`SessionSettings`) → [`session-options.md`](docs/claude/session-options.md).
- **Locking, MVCC, SNAPSHOT / RCSI, deadlock and timeout, `KILL <spid>` against the simulation's own sessions, the lock DMVs, key and key-range locks anchored on index keys, page locks over real's page layout (`PAGLOCK`'s, and the intents under every row and key lock, which the lock DMVs derive from those locks), per-statement escalation, what a reader suspended mid-result holds per level and hint, application-lock siblings, bound sessions sharing a transaction (`sp_bindsession`, a loopback server's enlisted call), the lock owners of a MARS session's requests**.
  Every shared structure names a session by its one-way `SessionToken`, which is what lets an abandoned connection be collected and torn down; what holds a lock or writes a row is `connection.LockOwner` — the token a bound session shares with its transaction's other sessions, a transaction's own, or a MARS request's beside another — so a new lock site takes `LockOwner`, never `Session`, unless the lock is the whole session's (`SessionScope`).
  A row a statement deletes or rewrites goes through `Simulation.DeleteRowAt` / `RewriteRowAt` (an insert through `InsertRow`), which take its X and capture its version; a write site bypassing them is read in flight by a snapshot.
  A key deleted and inserted again in one transaction lands at a new address, so a new path that reads or writes rows by address must follow the key there (`BatchContext.RowsOfDeletedKey`) or it misses the row.
  A statement creating, altering, dropping or renaming an object holds its name and the object to the transaction's end, so a new DDL site takes both (`BatchContext.LockDefinitionName` / `LockDefinition`) before it looks the name up → [`locking.md`](docs/claude/locking.md).
- **Memory-optimized tables** — the `MEMORY_OPTIMIZED_DATA` filegroup and its containers, `MEMORY_OPTIMIZED = ON` tables and table types, hash indexes, the DDL, hints and isolation levels such a table refuses, and natively compiled modules with their atomic blocks.
  The rows sit on the ordinary heap: every read of one is a snapshot read, and a write meeting another transaction's never waits but fails at once (Msg 41302) → [`memory-optimized.md`](docs/claude/memory-optimized.md).
- **Application locks** — `sp_getapplock` / `sp_releaseapplock` / `APPLOCK_MODE` / `APPLOCK_TEST`, and EF's `__EFMigrationsLock` → [`app-locks.md`](docs/claude/app-locks.md).
- **Service Broker** — message types, contracts, queues, services, routes, remote service bindings, broker priorities and their catalog views, and conversations: `BEGIN DIALOG`, `SEND`, `RECEIVE`, `GET` / `MOVE` / `END CONVERSATION`, timers, the `WAITFOR` forms and the transmission queue, activation, which runs a queue's procedure on a background session as messages commit, event notifications, and query notifications (`SqlDependency`'s server side) over TDS.
  A queue is a schema object; the other objects are database-scoped on `Database.ServiceBroker`, created on first use with the objects real ships, and conversations are the simulation's (`Simulation.Broker`), each change riding its statement's undo log, so a path that only asks whether any exist reads the `…IfUsed` form → [`service-broker.md`](docs/claude/service-broker.md).
- **`vector`** — `vector(n)` storage, the JSON text form in both directions, the string-only conversions, the non-comparable refusals, `VECTOR_DISTANCE` / `VECTOR_NORM` / `VECTOR_NORMALIZE` / `VECTORPROPERTY`, the catalog surfaces, and the `PREVIEW_FEATURES` surface: the `float16` base type, `CREATE VECTOR INDEX` and `VECTOR_SEARCH`.
  The functions are bit-exact to real's SIMD kernels, whose summation order is reverse-engineered, and clients read the text form over a down-level `varchar(max)`.
  `VECTOR_SEARCH` answers the exact nearest rows where real's DiskANN approximates, and a vector index leaves its table read-only, refused where real's optimizer meets the write → [`vector.md`](docs/claude/vector.md).
- **`json`** — the native type: its canonical text, the `DATALENGTH` of its binary form, the string-only conversions, the non-comparable refusals, how the JSON functions read and return it, `JSON_CONTAINS`, `JSON_VALUE … RETURNING`, the `modify` method and `CREATE JSON INDEX`.
  Every path into the type canonicalizes (whitespace, repeated names, escapes, exponent numbers as `decimal(38, 10)`), and property names are kept exactly as written → [`json-type.md`](docs/claude/json-type.md).
- **SQL Server Agent's msdb surface** — the job, step, target-server, schedule, operator, alert, notification and category procedures, the `sp_help_*` reports, `sysjobs_view`, `dbo.agent_datetime` and the Agent roles' permissions, as a Linux server with its Agent stopped runs them.
  A change real would notify the service of answers the stopped Agent's Msg 22022 at severity 0, a start or stop is refused with it past any `TRY`, and each refusal carries its inner verification procedure and line (`SimulatedSqlException.AgentSite`) → [`agent.md`](docs/claude/agent.md).
- **Database Mail** — `sp_send_dbmail`, the account, profile, profile-account and principal-profile procedures, the settings, start / stop / status / queue, the `sysmail_*` tables and views, the deletion procedures, `DatabaseMailUserRole` and the `Database Mail XPs` gate.
  The simulator sends no mail: a queued item fails at once, in its sender's transaction, with the event-log rows real writes for a mail server it can't reach → [`database-mail.md`](docs/claude/database-mail.md).
- **`hierarchyid`** — OrdPath storage, byte-identical CAST / wire / DATALENGTH, and the full sixteen-tier ordinal domain (wider than `int`, so labels are `long`) → [`hierarchyid.md`](docs/claude/hierarchyid.md).
- **`GRANT` / `REVOKE` / `DENY`** — securable resolution (objects, schemas, users, roles, and the type / XML schema collection / full-text catalog / key classes), the covering scope walk, role closure, ownership and `ALTER AUTHORIZATION`, ownership chaining by owner, `EXECUTE AS`, application roles, login and server-scope DDL, the Windows logins real's Linux install carries (with `xp_logininfo` and the legacy Windows-login procedures), a gate on every modeled CREATE / ALTER / DROP, and the server permissions and fixed server roles — the login gate, the server-scope statement gates, and what a server permission implies in every database — and server and database scoped credentials.
  A cross-database reference resolves the login's user in the **target**, and dbo bypasses every check → [`permissions.md`](docs/claude/permissions.md).
- **Encryption keys** — the master key, certificates, asymmetric and symmetric keys, `OPEN` / `CLOSE`, `sys.openkeys` and the functions that encrypt, decrypt and sign with them.
  A key's material sits in the clear on the store and each protector is a check, so `ENCRYPTBYKEY` from the same `KEY_SOURCE` reads real's cipher text while certificates round-trip only within the simulator; open keys are session state that outlives a rollback, while key DDL rolls back → [`encryption-keys.md`](docs/claude/encryption-keys.md).
- **Row-level security** — `CREATE` / `ALTER` / `DROP SECURITY POLICY`, filter and block predicates, their catalog and dependencies, and the conversion errors a statement applying one redacts.
  Predicates are looked up and run per execution, never settled while a plan parses, and a filter applies to `dbo` too, ahead of anything the statement evaluates over the row; a new path reading a table's rows for a statement filters them through `RowSecurity` → [`row-level-security.md`](docs/claude/row-level-security.md).
- **Dynamic Data Masking** — `MASKED WITH`, `ALTER COLUMN … ADD | DROP MASKED`, `sys.masked_columns`, `UNMASK` at every scope, and what a principal without it reads and writes.
  Each output column's mask compiles onto the plan and applies only at the statement's output sinks, so predicates, joins and ordering read stored values → [`data-masking.md`](docs/claude/data-masking.md).
- **Graph tables** — `AS NODE` / `AS EDGE`, the `$node_id` / `$edge_id` / `$from_id` / `$to_id` pseudo-columns and their JSON identifiers, edge constraints, `MATCH`, `SHORTEST_PATH` with its graph path aggregates, and the six identifier functions.
  A pseudo-column is a computed column over hidden ones, resolved by name prefix, and a `MATCH` hop desugars into equalities the join planner hashes → [`graph.md`](docs/claude/graph.md).
- **Full-text search** — the catalogs and indexes, `CONTAINS` / `FREETEXT`, the two rowset functions, the whole `contains_search_condition` grammar, the word breaker (fitted to real's `sys.dm_fts_parser`, which ships too, with the index keyword DMVs), every language's stoplist and the English stemmer.
  Searches read live rows rather than a crawled index, so a write is searchable immediately where real's lags → [`full-text.md`](docs/claude/full-text.md).
- **`xml` type and XML schema collections** — the XSD compile checks a collection's text passes through in real's three-pass order, typed writes and canonical form, the schema component catalog views and their id numbering, the XQuery-subset evaluator behind `.value()` / `.nodes()` / `.query()` / `.exist()`, `.modify()` XML-DML, XML indexes, `FOR XML` in all four modes with its `XMLSCHEMA` / `XMLDATA` inline schemas, and `OPENXML`.
  `OPENXML`'s patterns are **XPath 1.0** through the DOM, not the XQuery translator → [`xml.md`](docs/claude/xml.md).
- **`geography` / `geometry`** — the parsed value model, WKT / WKB / GML, the reference systems and the per-SRID measures, the member surface, spatial indexes, the measures, the DE-9IM topological engines, validity, the derived points, the constructive operations and spatial aggregates, and the curved kinds and `FULLGLOBE`.
  Round-earth measures follow the **great elliptic arc**, which is not the geodesic, and every constructive operation computes on real's **2^48-step precision grid**, whose snapping is what a result's last digits carry → [`spatial.md`](docs/claude/spatial.md).
- **`ALTER DATABASE SET <option>`, the `ONLINE` / `OFFLINE` / `EMERGENCY` states, the database-level `COLLATE` clause, the database's files and filegroups (`ADD | MODIFY | REMOVE FILE`, `MODIFY FILEGROUP`, `CREATE DATABASE`'s file list), and `ALTER DATABASE SCOPED CONFIGURATION`** — most `SET` options parse-and-discard; the load-bearing ones (compat level, the snapshot pair, `TRUSTWORTHY`, `DB_CHAINING`, `READ_ONLY`, `QUERY_STORE`) are listed in the doc.
  `QUERY_STORE` is the only one with a sub-grammar of its own, and a store in READ_WRITE — every user database's default, AUTO mode — captures statements, their texts and runtime statistics from the dispatch loop and the plan-cache replay alike, with the eleven `sp_query_store_*` procedures acting on it → [`database-options.md`](docs/claude/database-options.md#query-store).
- **Per-column / per-expression collation, coercibility precedence, the cross-collation error family, the per-collation ANSI code page, the per-version weightless characters, the Latin1-General and East Asian weight tables, and the `LIKE` / `PATINDEX` matcher**.
  A subject is read as **characters, not UTF-16 units**, and collation is bound at compile time so an empty rowset raises → [`collations.md`](docs/claude/collations.md).
- **Grammar-level rules** — new statement parsers, dispatch-loop separators, `QUOTED_IDENTIFIER` and its per-object capture, reserved-keyword gating, the trailing-token tightenings and the module batch-position pair.
  A statement real runs that isn't built is refused by name from one list (`UnbuiltStatementForms`), so building one removes its entry → [`grammar.md`](docs/claude/grammar.md).
- **sqllogictest as a differential oracle** — why a live server is the oracle and the corpus's own expected results are not, and the methodology traps that fabricate findings in *any* differential harness → [`sqllogictest.md`](docs/claude/sqllogictest.md).
- **BACPAC import** — `Simulation.ImportBacpac`, `BacpacImportOptions`, the BCP wire format, `BacpacBuilder`, and the phase order a module body's own bind imposes → [`bacpac-loader.md`](docs/claude/bacpac-loader.md).
- **BACKUP / RESTORE** — full and differential `BACKUP DATABASE` and `BACKUP LOG` to `DISK`, tail-log backups, `RESTORE DATABASE` / `RESTORE LOG` sequences (`NORECOVERY`, `STANDBY`, `STOPAT` and marks, recovery alone), `VERIFYONLY` / `HEADERONLY` / `FILELISTONLY` / `LABELONLY`, the log chain and msdb's history, the server's disk (`sys.dm_os_file_exists`, `xp_dirtree`, `xp_create_subdir`, `xp_delete_file`), `Simulation.OpenServerFile`, the simulator's own backup format, the `RESTORING` state, and detaching and attaching (`sp_detach_db`, `DBCC DETACHDB`, `CREATE DATABASE … FOR ATTACH`, `sp_attach_db`), a detached database being a backup in its own primary data file.
  A backup is a `DatabaseImage` that recreates each object through its DDL under its original ids, then stamps what DDL can't set; a restore over unchanged definitions only swaps the rows.
  New database or object state must be captured there (or refused by the capture), or a restore silently drops it.
  While a log chain runs the database logs each committed row write from the heap's visible-write seams (`Heap.LogWrite`, through the undo log), so a new path writing a table's rows without an undo log goes unlogged and a point-in-time restore misses it → [`backup-restore.md`](docs/claude/backup-restore.md).
- **Bulk loads and ad hoc data sources** — `BULK INSERT` (every option, the character / CSV / native / format-file readers, row errors and `MAXERRORS`, batches), `OPENROWSET(BULK …)` (`SINGLE_BLOB` / `CLOB` / `NCLOB`, format files), `OPENROWSET` over a provider and `OPENDATASOURCE`.
  Files come from the server's disk — the simulation's own, in memory, unless the host supplies `Simulation.OpenServerFile`, which receives each path as the Linux server's file layer reads it — and the simulator models that Linux server whatever its host, so `CODEPAGE` is refused and only a `CONTROL SERVER` login reaches a file → [`bulk-and-adhoc.md`](docs/claude/bulk-and-adhoc.md).
- **Linked servers** — `AddRemoteSimulation`, `sp_addlinkedserver`, `sp_serveroption`, the linked-login procedures, four-part reads and writes, `OPENQUERY` as source and target, `EXEC … AT`, remote procedure calls, `sys.servers` and `sysservers`, `sp_linkedservers` / `sp_testlinkedserver` / `sp_catalogs`.
  A write runs locally against a stand-in of the remote table and replays on the remote inside one remote transaction; inside a local transaction it is real's out-of-the-box distributed-transaction refusal, never a commit, while a loopback's remote call runs in the caller's transaction → [`linked-servers.md`](docs/claude/linked-servers.md).
- **TDS network endpoint** — `ListenLocalAsync` / `ListenNetworkAsync`, the SQLBatch / RPC / TM / BulkLoad families, API server cursors, attention, MARS, TDS 8.0, and the projection-nullability inference behind COLMETADATA's `fNullable` and the column character behind its other flags, which a new FROM-source kind settles in `Selection.SourceColumnWireFlags`.
  Every statement closes with a DONE naming its kind, so a new statement kind needs its `StatementDoneKind` mapping; the engine sends the stand-in outcomes only on a TDS session's connection.
  An ordered result carries the ORDER token's list (`SimulatedQueryResult.OrderColumns`), so a new path building a result from a `Selection` copies it as it copies `Browse`.
  Oracles are `*.Tests.SqlClient` + `*.Tests.Smo` → [`tds-endpoint.md`](docs/claude/tds-endpoint.md).

## Not modeled yet

Status, not decision.
Everything here is unbuilt for cost reasons and is fair game to pick up.
This is a trigger list: [`backlog.md`](docs/claude/backlog.md) carries the weighting, and the linked deep-dive carries the detail and the probe results.
Entries that raise a *real* SQL Server error deliberately are **not** here; they're coverage, and live in their feature's deep-dive.
The feature docs' own **Not modeled yet** sections hold the smaller gaps.

- **A few `SET <option>` toggles still parse and are discarded** — `STATISTICS XML` / `PROFILE`, which return no plans, and `FORCEPLAN`; the `SHOWPLAN_*` plans carry no operator tree → [`session-options.md`](docs/claude/session-options.md#not-modeled-yet).
  The same goes for most `ALTER DATABASE … SET` options → [`database-options.md`](docs/claude/database-options.md).
- **Heap allocation tracking** (a flat page list, no IAM/PFS) → [`heap-storage.md`](docs/claude/heap-storage.md).
- **A binder report's names after a column-free type check in the same term**, and a name only a run reaches → [`errors.md`](docs/claude/errors.md#not-modeled-yet-1).

## Quirks (modeled, not byte-identical to SQL Server)

Cross-cutting divergences with no single feature-doc home; feature-specific quirks live in their `docs/claude/` deep-dive's divergence section (via [Feature reference](#feature-reference)).

- `decimal` / `numeric`: carried in `Storage/Decimal38`, a purpose-built `UInt128` magnitude + sign + scale covering `numeric`'s whole 38-digit domain, so every value real represents computes, stores and renders here — including the declared scale's own trailing zeros (`CAST(1 AS numeric(38, 30))` carries all thirty).
  The one narrowing is the **client** edge, and it is real SqlClient's: `GetDecimal` / `GetValue` shed trailing fractional zeros to fit a .NET `decimal` and raise `OverflowException("Conversion overflows.")` when nothing can be shed.
  SqlClient answers a minority of non-fitting values with `SqlTypeException("Invalid numeric precision/scale.")` instead, off a value-dependent internal path; the simulator raises `OverflowException` uniformly — see [`arithmetic.md`](docs/claude/arithmetic.md#the-backing-type) and [`data-reader.md`](docs/claude/data-reader.md).
- Auto-generated constraint names: PK/UNIQUE shape `PK__<table8>__<16hex>` / `UQ__<table8>__<16hex>` (16-hex 64-bit FNV-1a); CK/FK/DF shape `CK__<table>__[<col>__]<8hex>` (8-hex 32-bit FNV-1a), cut to real's thirty characters.
  Deterministic across runs, distinct from SQL Server's object-id-derived hex (won't byte-match).
- Client-surface streaming and heap-page divergences live in [`data-reader.md`](docs/claude/data-reader.md) and [`heap-storage.md`](docs/claude/heap-storage.md).
