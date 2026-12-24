# Working Notes — `SqlServerSimulator` (engine architecture)

Read when working in this directory.
Builds on the root [`AGENTS.md`](../../AGENTS.md); the TDS endpoint has its own notes in [`Network/AGENTS.md`](Network/AGENTS.md).

Layout: `Storage/` (pages, types, row encoder/decoder, heap, constraints, lock manager + DMVs), `Parser/` (tokenizer, expressions, query planning + execution), `Simulation/` (per-statement-kind partials), `Schemas/` (`SchemaObject` hierarchy + alias/catalog-view/full-text/spatial/xml-schema-collection types), `Errors/` (exception factory partials), root (`Simulated*` ADO.NET front-door + `Simulation` / `Database` / `Schema` / supporting types).

## Storage
8KB heap pages; rows are encoded bytes navigated column-by-column without rehydrating.
Every non-NULL variable-length column carries a 1-byte inline/pointer marker; a LOB-eligible value flows through a parallel LOB-page chain when real stores it off-row, every other variable-length value starts inline with the largest pushed off-row until the row fits 8060 bytes, and a LOB-eligible value real keeps in its row is then parked off-row past 256 bytes, uncounted by `STATISTICS IO`, since every row read copies the whole row.
Allocation is a flat page list (no IAM/PFS).
**The scan and encode/decode paths are measured hot spots**: `Heap.EnumerateRowsWithAddress` (every table scan), `RowDecoder.ColumnsFor` / `DecodeColumn`, and the `RowEncoder.EncodeRow` / `EncodeRowInto` overloads carry XML docs saying what not to undo and why.
Read them before touching those members → [`heap-storage.md`](../../docs/heap-storage.md).
**Sessions write one heap at once under IX**, so every page mutation runs under the heap's latch (`Heap.EnterLatch`), which is never held across a wait on another session, and readers take none — they validate against its sequence; a new page-writing path takes the latch, and a new insert site goes through `Simulation.InsertRow` so its row lock and version entry publish with the row → [`heap-storage.md`](../../docs/heap-storage.md#concurrent-writers-the-heap-latch).

## Type system
`SqlType` / `SqlValue` is the storage-layer pair.
Three coercion paths: `SqlValue.Coerce` (runtime values), `SqlType.Promote` (static unification for CASE / set ops / COALESCE), `SqlType.PromoteForArithmetic(a, b, op)` (per-operator decimal/integer/money/float result type — single source of truth for `TwoSidedExpression.GetSqlType` + `DecimalArithmetic`; static/runtime parity required since the row encoder rejects type mismatches).

## Selection
`Selection.cs` + `Selection.Execution.cs` are a partial-class pair.
`Parse → Selection`, `Execute → SimulatedSqlResultSet`.
Correlated subqueries re-run the plan per outer row via `outerResolver` (execute) / `outerTypeResolver` (parse), both walking arbitrary depth via `ParserContext.OuterTypeResolver` + the runtime arg.
**Derived tables in FROM are always deferred** (`FromSource.LateralPlan`), matching SQL Server's "any FROM derived table can correlate" — needed because outer refs in WHERE/ON resolve through `Run`, not `GetSqlType`.
A deferred source whose rows can't change across one enumeration — any **non-leftmost, non-APPLY** `LateralPlan` source (derived table / CTE / view / generator), plus every catalog view — is executed once per enumeration by `MaterializeUncorrelatedDeferredSources` instead of once per left-side row, which also makes it hash-join-eligible; APPLY keeps per-row execution, and a `NEWID()` a body projects is re-drawn per output row by the reader, as real merges the body — see [`joins.md`](../../docs/joins.md#deferred-sources-materialize-once-per-enumeration).

## Multi-source rows
`FromSource[]`; enumeration rows are `byte[]?[]`, one slot per source, null = NULL-filled outer-join side.
Column resolution is qualifier-aware via `FindSourceColumn` / `ResolveAcrossTuple` (ambiguous unqualified name → Msg 209), memoized per enumeration in `SourceColumnMemo`, which is execution-scoped per the plan-cache shared-plan contract.
**Per-row resolver loops use the hoisted-scaffolding pattern**: one mutable-capture tuple slot + one cached _self-referencing lambda_ + one `RuntimeContext` per loop.
Never pass a local function as its own `selfRecursive` argument; that allocates a delegate per resolution per row, which once measured as 41% of profile bytes.
The same rule reaches the _arrays_ a per-row loop fills (grouping keys, hash-join bucket keys, bounded-`TOP` projections): write into reused scratch and copy out only where something retains them.
The aggregate executor accumulates straight off the enumeration for a single grouping set, which is observable in _which_ error a row raises → [`query.md`](../../docs/query.md#streaming-accumulation-and-where-an-error-surfaces).
A base row's heap address reaches an expression as a `RowLocator` name the tuple resolver binds below -1, read from a map the heap row producers fill only while a statement installs one; a consumer that needs a row's identity past a projection, sort or window asks for it this way rather than threading addresses through a stage → [`heap-storage.md`](../../docs/heap-storage.md#row-addresses-reach-expressions-through-a-row-locator).

## `MultiPartName`
Readonly struct, up to 4 inline slots.
API: `Leaf`, `ImmediateQualifier` (null when unqualified — pair with `Collation.Baseline.Equals(name.ImmediateQualifier, "INSERTED")`, which folds null into `false`), `Count`, `ToString()`.

## Matching a name against a fixed vocabulary
Three matchers: string constants / `Ordinal[IgnoreCase]` compares, `BuiltInToken` (spec-defined tokens), and a `Collation` (mandatory for user identifiers).
Pick by the semantics the site needs, then keep the shape simple: a short ordinal chain beats a `Frozen*` lookup at accept-list size → [`collations.md`](../../docs/collations.md#fixed-tokens-builtintoken).

## Exception factories
`SimulatedSqlException` ctor is private; each error case is an `internal static` factory in a topical partial (`TypeErrors`, `SchemaErrors`, `ConstraintErrors`, `ResolutionErrors`, `QueryErrors`, `SyntaxErrors`).
The number lands in `Data["HelpLink.EvtID"]`.
**Grep for an existing factory before adding one.**

## Expression evaluation
`Expression.Run(RuntimeContext)` (runtime) and `Expression.GetSqlType(BatchContext, …)` (static, for projection schema) must agree on result type — drift breaks union/CASE/coalesce schema.
Both take a `BatchContext` so database-dependent result types (notably the collation of literal / CAST / function-result strings) stay in parse/runtime parity.
`RuntimeContext` bundles `ResolveColumn` (per-row lookup) + `Batch`; expressions needing batch/session/database state read `runtime.Batch.*`.
`BooleanExpression.Run` returns `bool?` (three-valued); WHERE/MERGE-ON exclude UNKNOWN, CHECK passes it.
Aggregates: subclass `Aggregator` (`Add(SqlValue)` / `Result()`), register in `AggregateExpression`'s dispatch.

## Context layering
Six scopes, one home each.
**Add new state to whichever class matches its true scope** — when in doubt, ask who outlives whom.
Field rosters live in the source XML docs; this captures only identity + load-bearing contracts.

- **`Simulation`** = server / instance.
  Holds the `Databases` dict and the `init`-only `ServerCollationName`, which seeds every new `Database` ([`collations.md`](../../docs/collations.md#server-level-seed-simulationservercollationname)).
  Its public surface is whatever `QualityTests.PublicApiWhitelist` lists.
- **`Database`** (internal) = one database.
  Holds `Schemas`, `CompatibilityLevel`, `CollationName`, the rowversion counter (`@@DBTS`), the MVCC version store, and the principal / permission / extended-property / full-text / DDL-trigger surfaces.
  All four system databases are seeded at construction, and a fresh connection lazily seeds and lands on `simulated`; ids, the id allocator and `has_dbaccess` are in [`schemas.md`](../../docs/schemas.md).
  `#temp` routes through the connection's `TempTables`, not the seeded `tempdb`.
  A three-part name routes reads and writes cross-database, with per-database state following the *target* (`HeapTable.OwningDatabase` / `BatchContext.DatabaseFor`) while `@@ROWCOUNT` / `SCOPE_IDENTITY` / the transaction stay the session's → [`schemas.md`](../../docs/schemas.md#cross-database-writes).
- **`Schema`** (internal) = one namespace in a database.
  Holds the object dicts (`HeapTables` / `Functions` / `Views` / `Procedures` / `Sequences` / `Triggers` — DML triggers share the object namespace) + the type namespace (`TableTypes` / `AliasTypes` / `XmlSchemaCollections`).
  Schema-qualified refs route through `Database.Schemas[<schema>]`; unqualified falls back to `DefaultSchemaName` (`"dbo"`).
- **`SimulatedDbConnection`** = session.
  Holds the `@@`-state (`SCOPE_IDENTITY` / `@@ROWCOUNT` / `@@ERROR`), `CurrentDatabase` / `CurrentTransaction`, per-session `TempTables`, `NestingLevel`, isolation and lock-timeout settings, and two contracts:
  - `Session`: the one-way `SessionToken` every shared structure names the session by, so an abandoned connection can be reclaimed → [`locking.md`](../../docs/locking.md#abandoned-session-reclamation).
  - `Security`: the login, database principal and impersonation stack; the default is dbo everywhere, and dbo bypasses same-database checks → [`permissions.md`](../../docs/permissions.md).
  - `ResumeRequest`: MARS requests (`SessionRequest`, in-process commands included) take turns on these fields between statements, each parking its own copy while another runs, so state real keeps per request joins `SessionSettings` (published as the request ends) or the parked execution state → [`tds-endpoint.md`](../../docs/tds-endpoint.md#mars-multiple-active-result-sets).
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
