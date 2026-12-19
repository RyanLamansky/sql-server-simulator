# BACPAC loader

`Simulation.ImportBacpac` loads a `.bacpac` end-to-end.
The implementation is a **translator**, not a second object-construction pipeline: emit T-SQL `CREATE …` from `model.xml`, feed it through the existing parser, then load BCP data files into the resulting tables.

## Public surface

```csharp
// Add a new Database to a Simulation. Default target name:
// Path.GetFileNameWithoutExtension(path) for the file overload, "simulated"
// for the stream overload. Throws InvalidOperationException if a database
// of that name already exists (DACFx-style create-only).
public void ImportBacpac(string path, out BacpacImportResult result, BacpacImportOptions? options = null);
public void ImportBacpac(Stream stream, out BacpacImportResult result, BacpacImportOptions? options = null);
```

`BacpacImportOptions`' members carry their contracts in their XML docs.
It's a sealed `record class` so callers can `options with { … }`; passing the whole `options` argument as `null` is equivalent to passing `new BacpacImportOptions()`.

`BacpacImportResult` is public; `BacpacSkipped` is public:
- `IReadOnlyList<BacpacSkipped> Skipped` — per-element load failures + intentional non-fatal skips
- `IReadOnlyList<string> Warnings` — degradation notices (e.g. unrecognized collation falls back to default)
- `IReadOnlyDictionary<string, int> ElementCounts` — model.xml census, useful for cross-checking against the source bacpac
- Internal mutators (`AddSkipped` / `AddWarning` / `IncrementElementCount` / `AddToElementCount`) are loader-only.
- `TableColumnIsAlias` stays internal.

### Choosing which tables' rows load

`BacpacImportOptions.TableDataFilter` skips a table's **rows**, never the table: a module body binds at CREATE and foreign keys, history links and indexed views name their tables, so leaving a table out would cascade into skips across the schema, while an empty one costs next to nothing.
In WideWorldImporters one history table, `Warehouse.ColdRoomTemperatures_Archive`, is 195 of the 407 MB of row data.
A foreign key left pointing from rows into an emptied table turns untrusted, as real marks unchecked data.
A table turned down isn't a `Skipped` entry, since that list is the feature-gap report callers assert is empty.
Filtering rows within a table isn't built yet: it would save memory but little time, since each row still has to be decompressed and decoded.

### Reading the package

The path overload opens the file once per worker rather than buffering it, so a package past the 2 GB an array holds imports, and its compressed bytes stay off the heap.
The stream overload buffers, since a caller's stream has one cursor and may not seek.

### Default-database & connection routing

`Simulation`'s ctor leaves `Databases` empty.
`SimulatedDbConnection`'s ctor resolves `CurrentDatabase` in three tiers: (1) `"simulated"` if present; (2) lazy-create `"simulated"` when `Databases` is empty (so `new Simulation().ExecuteScalar(...)` still just works); (3) the alphabetically-first existing database otherwise.
The lazy-create makes `new Simulation().ImportBacpac(stream, out _)` succeed against a fresh simulation — the stream-default `"simulated"` name has nothing to collide with until the first connection materializes the seed.
Once a connection has opened (or an `ImportBacpac` has imported a database named `"simulated"`), a subsequent default-name stream import collides and throws — correct create-only behavior.
`sys.databases` iterates every hosted database regardless of which one a given connection points at.
`USE <db>` switches the session's current database (Msg 911 on miss); 3-part names route both reads (SELECT / JOIN / catalog views) and writes across databases.
See [`docs/claude/schemas.md`](schemas.md) for the full multi-database resolution rules.

## Resilient-loader contract

Per-element exceptions land on `Skipped` with a `"Load failed: …"` prefix and the load continues; the entire load doesn't abort because one constraint / view / proc fails.
A data entry outside a `Data/schema.table/` folder is skipped the same way.
What can't load at all — an archive that doesn't read, one without `model.xml`, a model that doesn't parse — throws, and the half-made database is unregistered first, so its name takes the next import.
Deferred-computed-column failures (phase 8, for the rare UDF-forward-ref table) use a `"Deferred: …"` prefix instead, so the `Load_AW_No_Per_Element_Failures` guard test stays meaningful — it would otherwise spuriously fire on known unmodeled-function gaps.

## Code layout

The loader is internal and lives in `src/SqlServerSimulator/Storage/Bacpac/`:

- **`BacpacReader.cs`** — OPC zip walker, dispatches to model + data readers
- **`ModelXmlReader.cs`** — `model.xml` → DDL emitter (the 9-phase dispatcher)
- **`BcpRowReader.cs`** — `*.BCP` → row decoder (the wire-format matrix below)
- **`Spatial/SpatialBinaryCodec.cs`** — see [`spatial.md`](spatial.md)

The public types sit at the project root in namespace `SqlServerSimulator`, beside the rest of the public surface rather than in the layer that happens to consume them:

- **`BacpacImportResult.cs`** — diagnostics carrier, plus `BacpacSkipped`
- **`BacpacImportOptions.cs`** — import options, plus `BacpacTableData`

## Model.xml — 9-phase dispatcher

| Phase | Elements |
|---|---|
| 1 | DB options + schemas + UDDTs + sequences + roles + **logins + users** + table types + XML schema collections + **full-text catalogs** + **filegroups** (registered on `Database.Filegroups` so `sys.filegroups` / `sys.data_spaces` surface them, each rowstore one with a data file) + **partition functions**, then at the end of the phase the **partition schemes** (DacFx lists a scheme ahead of the filegroups it names) |
| 2 | Tables (columns + computed columns inline at model ordinal, defaults inline, `ON scheme(column)` for a table the model places on a partition scheme; a computed expression that forward-references a not-yet-created UDF makes the CREATE TABLE throw, so that one table is re-created with computed columns stripped and they defer to phase 8) |
| 3 | Constraints (PK / UQ / CHECK / DEFAULT — DACFx already parenthesizes `DefaultExpressionScript` (`(NEXT VALUE FOR …)`), so `EmitDefaultConstraint` wraps only an unparenthesized script; wrapping an already-`(…)` script would double the parens the `ALTER … DEFAULT (…)` parser re-derives, diverging from real's single-pair `sys.default_constraints.definition`) |
| 4 | Foreign keys |
| 5 | Deferred system-versioning links (`ALTER TABLE … SET (SYSTEM_VERSIONING = ON (HISTORY_TABLE = …))`) + **full-text indexes** (`CREATE FULLTEXT INDEX … KEY INDEX … ON catalog`; needs the table from phase 2, the catalog from phase 1 and the KEY INDEX, which for a PK / UNIQUE constraint landed in phase 3 — one whose KEY INDEX is a standalone unique index instead fails here and is retried at the end of phase 8, where it reports for real) |
| 6 | Views, then **their indexes** (clustered first — a module body reading a view `WITH (NOEXPAND)` is Msg 8171 at `CREATE` while the view has none (probed 2026-10-04 against SQL Server 2025), which skipped two procedures of a reference bacpac while the indexes landed in phase 8) + **role memberships** (`ALTER ROLE … ADD MEMBER`; waits until every role and user exists whatever order the model listed them in, and still lands before the phase-7 GRANTs) |
| 7 | Programmable objects (procs, scalar / **inline** / multi-stmt TVFs, DML + DDL triggers, GRANT statements). An inline TVF binds its body at CREATE to derive the output columns, so one naming a function declared later in the model fails its first attempt and is re-tried at the end of the phase, looping while each pass lands at least one |
| 8 | Deferred computed columns (only for tables phase 2 fell back on — a forward UDF reference; these append at the end, so their `sys.columns.column_id` lands after the simple columns rather than at the model ordinal) + indexes (order matters: computed cols before filtered indexes that reference them) + **columnstore indexes** (`CREATE … COLUMNSTORE INDEX`, a clustered one without the column list DacFx writes for it) + **XML indexes** (`CREATE [PRIMARY] XML INDEX`; primaries precede secondaries in DACFx's name-sorted document order, so a secondary's `USING XML INDEX` reference resolves) + the **full-text-index retries** phase 5 deferred |
| 9 | Extended properties (incl. the database-DDL-trigger + filegroup host kinds — `@level0type=N'TRIGGER'` / `N'FILEGROUP'`) + **statistics** (`CREATE STATISTICS`; after the indexes so each `stats_id` lands past every index id, the numbering real reports) |

After all 9 phases: BCP data load (parallel per-table with LPT scheduling — see `BacpacReader.cs`).

**Why full-text indexes moved off phase 8**: a module body's `CONTAINS` / `FREETEXT` binds at CREATE, so a procedure written against a full-text-indexed table is real's own **Msg 7601** when the index isn't there yet — which is what refused AdventureWorks' `uspSearchCandidateResumes` while the indexes landed after the phase-7 module bodies.

**Identity counters follow the loaded data.**
Each table's load tracks its IDENTITY column's maximum and advances the counter past it once the stream ends, the way an `IDENTITY_INSERT ON` insert of the same rows would.
Real's own import leaves `IDENT_CURRENT` at the loaded maximum, so without this the counter sits at its declared seed and the first insert into an imported table re-issues a key the data already holds (AdventureWorks' `Sales.SalesOrderDetail`: 121 317 rows, counter at 1).
An empty table keeps its declared seed.

## Name and property conventions the model relies on

- **Bracketed names split on separator dots only.** An identifier may contain a
  dot, and real schemas do it constantly — Entity Framework ships
  `[dbo].[PK_dbo.__MigrationHistory]`. `ModelXmlReader.Leaf` walks the string
  tracking bracket depth (a `]]` pair being an escaped literal bracket) rather
  than taking the last raw dot, which would return the fragment
  `__MigrationHistory]`.
- **`IsNullable` is written only when it differs from the element kind's own
  default, and the kinds disagree.** A `SqlSimpleColumn` omits it for a
  *nullable* column and writes `IsNullable="False"` for NOT NULL; a
  `SqlTableTypeSimpleColumn` omits it for a *NOT NULL* column and writes
  `IsNullable="True"` for nullable. `TranslateSimpleColumn` takes the default
  as a parameter for that reason. `BacpacBuilder` mirrors both conventions —
  writing one of them for both would hide a loader reading the wrong default.
- **Trust state and inline-constraint names ride `<Annotation>` elements, not
  `<Property>`.** `IsNotTrustedPropertyAnnotation` is a bare presence marker
  that becomes `WITH NOCHECK`; a constraint written inline in its table's DDL
  carries no `Name` attribute and keeps its server-generated name on a
  `SqlInlineConstraintAnnotation` instead.
- **A `SqlIndexedColumnSpecification` carries `IsAscending="False"` for a
  descending key** and nothing at all for an ascending one; a filtered index's
  predicate is the `FilterPredicate` *script* property. Dropping either loads
  an index that reads differently from the one exported — a filtered UNIQUE
  index becomes an unconditional one.
- **`DspName` is the schema provider, not the compatibility level.** The root
  attribute names the version the exporting tool targeted; the database's own
  level rides a `CompatibilityMode` property when it differs. The two coincide
  often enough to look interchangeable (AdventureWorks exports Sql170 at level
  170, WideWorldImporters Sql130 at 130), so DspName alone reads correctly
  until a model carries a database set below its server — then it silently
  imports at the wrong level, which matters because the level gates behavior.
  DspName is the fallback; the property wins.
- **`RecoveryMode` is DacFx's encoding, not `sys.databases`'.** The property is
  omitted for the FULL default and written as `1` for SIMPLE / `2` for
  BULK_LOGGED, where the catalog column encodes 1 / 2 / 3 as FULL /
  BULK_LOGGED / SIMPLE — so the loader translates rather than casting
  (probe-confirmed by exporting a database at each of the three settings).
- **`IsReadOnly` has to be applied after the data load.** The model walk runs
  in phase 1, so a READ_ONLY set there would make the database refuse the rest
  of its own import; `BacpacImportResult.DatabaseIsReadOnly` records it and
  `BacpacReader` applies it once every row has landed. DacFx does emit the
  property for a read-only source (probe-confirmed) — an earlier reading that
  it omits one came from `READONLY` table-valued *parameters* matching the same
  attribute name in an unrelated element.
- **Two database options are written only when they differ from DacFx's model defaults, which a fresh database doesn't share.**
  An omitted `ServiceBrokerOption` means the broker disabled and an omitted `TargetRecoveryTimePeriod` a recovery time of 0, so the loader applies both when the model leaves them out (probed 2026-09-30 against SQL Server 2025: the reference's imports of WideWorldImporters and InsiteCommerce read 0, and of WideWorldImporters and AdventureWorks the broker off).
  `IsTornPageProtectionOn="False"` becomes `TORN_PAGE_DETECTION OFF`, which leaves a `CHECKSUM` database `CHECKSUM`.
- **A module body keeps its CRLF line breaks, joins its header with nothing between, and is followed by its footer.**
  The `HeaderContents` annotation ends where the body's own leading line break begins, and the CDATA body carries raw CRLFs that `XmlReader.Create` would fold to LF, so the model is read without end-of-line normalization; the stored definition then matches the reference's byte for byte (probed 2026-09-30 against SQL Server 2025, WideWorldImporters).
  Text after the body in the source batch other than trailing whitespace (a `;` ending a view or an inline function — a procedure's stays in its body) is the annotation's `FooterContents`, which the reference's import keeps, so the loader appends it; `Length` equals header + body + footer (probed 2026-10-10 against SQL Server 2025: a sqlpackage export and import of nineteen modules with every ending, each definition matching the simulator's import).
  DacFx's extract drops a definition's trailing line break, and that round trip restored none; a SQL Server 2022 import of a Configured Commerce bacpac restored one for 27 of its 115 modules, procedures and functions only, with nothing in the model telling them apart (`Length`, `CreateOffset`, the SET-option attributes and the body's last token all fail to), so those definitions end two characters short of that import's.
- **A column's `MaskingFunction` property is its Dynamic Data Masking function**, and a table's `FilegroupForTextImage` relationship its `TEXTIMAGE_ON` filegroup.
- **A table's `IsLargeValueTypesOutOfRow` and `TextInRowSize` properties are its `sp_tableoption` LOB placement options** (a sqlpackage 170.1 export of SQL Server 2022, 2026-12-04).
  The loader sets both right after `CREATE TABLE`, ahead of the data, because the first decides whether each short `(max)` value is stored in its row.

## Data folder names

DacFx percent-encodes a table's `Data/` folder name but leaves the dots inside either half alone, so `[my.sch].[t.u]` is `my.sch.t.u` and only the model says where the schema ends; `BacpacReader.ResolveDataFolder` reads both.
A folder is written only for a table holding rows (probed 2026-12-19 with a sqlpackage 170.4 export of SQL Server 2025).

## BCP wire format

Per-table data lives in `Data/<schema>.<table>/TableData-NNN-NNNNN.BCP`.
Type matrix probe-confirmed against AdventureWorks2025 hex-dumps:

| Type family | Wire layout | NULL sentinel |
|---|---|---|
| Fixed-width numeric (`int`, `bigint`, `smallint`, `tinyint`), temporal (`datetime`, `smalldatetime`, `date`) NOT NULL | raw bytes LE, no prefix | n/a |
| Same types NULLABLE | 1-byte length prefix (= type width) + raw bytes | `0xFF` |
| `bit` (NOT NULL or NULL, with-or-without UDDT alias) | 1-byte length prefix (= 1) + 1 raw byte | `0xFF` |
| Length-prefixed fixed (`uniqueidentifier`, `decimal`/`numeric`, `money`, `smallmoney`, `datetime2(N)`, `time(N)`, `datetimeoffset(N)`) — always 1-byte-prefix even NOT NULL | 1-byte length prefix (= width) + raw bytes | `0xFF` |
| `time(N)` / `datetime2(N)` / `datetimeoffset(N)` specifically | **always the maximum width** — 5 / 8 / 10 bytes — with the value scaled to 7 fractional digits whatever N is | `0xFF` |
| UDDT-aliased columns of any base type (e.g. `dbo.Flag` over bit, `dbo.OrderNumber` over nvarchar) | shaped as if nullable (1-byte / 2-byte / 8-byte prefix per base family) regardless of declared nullability | per base-family NULL sentinel |
| Variable-length bounded (`nvarchar(N)`, `varchar(N)`, `nchar(N)`, `char(N)`, `varbinary(N)`, `binary(N)`) | 2-byte LE byte-length prefix + bytes | `0xFFFF` |
| MAX types (`varchar(MAX)`, `nvarchar(MAX)`, `varbinary(MAX)`), `xml`, `json`, `vector`, CLR-UDT family (`hierarchyid`, `geography`, `geometry`) | 8-byte LE length prefix + N bytes inline (NOT the TDS-PLP chunked encoding) | `0xFFFFFFFFFFFFFFFF` (-1 signed) |

**Probe-confirmed corrections from the original first-cut matrix**:
- `money` / `smallmoney` / `time(N)` / `datetime2(N)` / `datetimeoffset(N)` are fixed-raw with no prefix when NOT NULL (only nullable variants prefix).
- `bit` is 1-byte-length-prefixed regardless of nullability — matches the UDDT-aliased bit shape.
  Probe against AW's plain-bit `Production.Document.FolderFlag` (the only non-UDDT bit column in AW) confirmed.
- MAX types + xml + CLR-UDT all share the **simple inline** 8-byte-prefix shape, NOT the chunked PLP form used in TDS network traffic.
  Probe-confirmed via `ProductPhoto.ThumbNailPhoto` (1077 bytes inline, no chunk markers) and `HumanResources.JobCandidate.Resume` xml (9086 bytes likewise inline).
- The legacy LOB family `text` / `ntext` / `image` takes a **4-byte** LE length prefix instead (`0xFFFFFFFF` = NULL), and `text` is written as UTF-16-LE like every other character column, so a `text` `'abc'` is `06 00 00 00 61 00 62 00 63 00` (probed 2026-10-09 against a `sqlpackage /Action:Export` of a SQL Server 2025 table; neither AdventureWorks nor WideWorldImporters carries one).
- `decimal` / `numeric` carries an inline precision + scale + sign ahead of the mantissa, whose width is the precision tier's (4 / 8 / 12 / 16 bytes for 1-9 / 10-19 / 20-28 / 29-38), and the reader takes the whole mantissa at any tier — a `decimal(38, s)` column round-trips digit for digit.
  `BacpacBuilder`, the test harness that writes these files, takes its values as .NET `decimal`s and so writes narrower ones than the reader accepts.

### The variable-precision temporal family

DacFx writes `time(N)` / `datetime2(N)` / `datetimeoffset(N)` at their **maximum** width, with the value scaled to 7 fractional digits, regardless of the column's declared precision — so a `datetime2(0)` column occupies the same 8 bytes as a `datetime2(7)` one and carries 100-nanosecond units either way.
Reading them at the per-precision width (3/4/5 time bytes) desynchronizes the row and fails the whole table's data file.

That went unnoticed for a long time because **AdventureWorks and WideWorldImporters use precision 7 exclusively**, where the declared and maximum widths coincide.
It was found by exporting a purpose-built table with precisions 0, 3 and 7 side by side via `sqlpackage /Action:Export` and importing the result — the anchor bytes now live in `BacpacLoaderTests.TemporalBcpEncoding_MatchesRealDacFxBytes`, which pins `BacpacBuilder`'s encoder to that export so the harness and the reader can't drift into agreeing with each other.

`datetimeoffset` additionally stores its date and time as the instant in **UTC**, not in the recorded offset's local time: `2024-03-15 13:45:12 +05:30` writes `08:15:12` on 2024-03-15 with offset `+330`.
A large enough offset moves the payload onto a different calendar day than the local value.

**Wire-format gaps** (none seen in AW or WWI):
- `sql_variant` envelope — probably type-tag byte + per-type encoding.
- TDS-PLP chunked form (8-byte length = `0xFFFFFFFFFFFFFFFE` "unknown total", 4-byte-length chunks terminating on 4-byte zero) — not seen in any bacpac shard; reserved for live TDS traffic only.

## BCP-filters-computed-columns contract

DACFx-emitted BCP files exclude computed columns from the wire layout regardless of PERSISTED — neither real `bcp.exe` nor DACFx export them.
`BacpacReader.LoadRowsFromBcp` reads only the non-computed (wire) columns.

**PERSISTED survives to the catalog.**
`ModelXmlReader` reads the `SqlComputedColumn` element's `IsPersisted` property (and `IsPersistedNullable`) and appends a `PERSISTED` / `PERSISTED NOT NULL` marker to the `AS (expr)` fragment (`ComputedPersistedSuffix`) — without it, `sys.computed_columns.is_persisted` reads 0 and DacFx's re-export drops `IsPersisted=True` (WWI's `Application.People.SearchName` and the two `*Transactions.IsFinalized` columns lost the flag).
The explicit `NOT NULL` is required because the simulator's parser defaults a bare `PERSISTED` computed column to nullable (it doesn't infer nullability from the expression), so `IsPersistedNullable=False` must map to `PERSISTED NOT NULL` for `sys.computed_columns.is_nullable` to match the source.

**ROWGUIDCOL and identity NOT FOR REPLICATION survive to the catalog.**
`TranslateSimpleColumn` reads the `SqlSimpleColumn`'s `IsRowGuidColumn` property and appends a `ROWGUIDCOL` keyword after the type (round-trips through `sys.columns.is_rowguidcol`), and reads `IdentityIsNotForReplication` to append `NOT FOR REPLICATION` to the `IDENTITY(seed, increment)` clause (round-trips through `sys.identity_columns.is_not_for_replication`).
Both are metadata-only — replication and the `$ROWGUID` pseudo-column aren't modeled — but DacFx reads the catalog columns on export, so without emitting the clauses the re-exported model dropped `IsRowGuidColumn=True` (29 AW columns) and `IdentityIsNotForReplication=True` (4 AW columns).
A CHECK's or foreign key's `IsNotForReplication` property (the name DacFx 170 exports under, checked 2026-09-26) becomes the constraint's own `NOT FOR REPLICATION` clause.
The extended-property `value` similarly round-trips as `sql_variant` (see [`extended-properties.md`](extended-properties.md)) so DacFx re-scripts the N-prefix — together these closed the AW property-diff tail.

**Persisted computed columns are computed at load.**
A `PERSISTED` marker makes the column `IsStored` — it has a physical storage slot but no BCP wire bytes.
`LoadRowsFromBcp` detects any `IsStored` computed column and switches from the fast wire-encode path to a compute path: read the wire values into their full-table ordinals, evaluate every computed column against its siblings via the shared `Simulation.EvaluateComputedColumns` (using a throwaway `BatchContext` bound to the target database), then `ProjectStoredValues` down to the stored layout and encode.
This mirrors what real SQL Server does on bacpac import (recompute-and-store, since BCP carries no bytes).
Tables *without* a persisted computed column keep the untouched fast path — non-persisted computed columns aren't stored, so their wire layout already equals the stored layout.

## Computed-column ordinal preservation

`EmitTable` emits computed columns **inline in CREATE TABLE at their model ordinal** (`col AS (expr)`), so `sys.columns.column_id` matches the source database.
This matters for system-versioned pairs: DacFx re-export orders `model.xml` columns by `column_id`, and re-import into real SQL Server fails with **Msg 13524** if the base table and its history sibling disagree on ordinals.
WWI's `Application.People` (computed `SearchName` at 4, `OtherLanguages` at 18) and its `People_Archive` sibling (all simple columns, true order) share identical ordinals; all 17 WWI temporal pairs align.

A computed expression that forward-references a user function can't resolve in the CREATE TABLE column-list parser (the UDF only lands in phase 7).
`EmitTable` runs a **two-attempt** strategy per table: build the full DDL with computed columns inline and try it; on any failure *when the table has computed columns*, re-create with computed columns stripped and register the table in a `deferredComputedTables` set that phase 8 consumes (it processes only those tables).
The stripped-then-appended path leaves those computed columns at the **end** of `sys.columns` for that one table — the accepted tradeoff.
AW's `Sales.Customer.AccountNumber` (`isnull('AW'+[dbo].[ufnLeadingZeros]([CustomerID]),'')`) is the only such column across AW + WWI; it lands at ordinal 7 rather than its true 5.
No temporal table in either reference has a UDF-referencing computed column, so no history pair is affected.

The alias side-map (`TableColumnIsAlias`, consumed by the BCP decoder) is built index-aligned to the resulting `HeapTable.Columns` order: full model order (computed slots `false`, never read since BCP filters computed columns out) on the inline path, simple-columns-only on the fallback path (computed appended last).

## XML schema collections + typed-xml columns

`SqlXmlSchemaCollection` elements dispatch in phase 1 (`EmitXmlSchemaCollection`), alongside the other type-namespace objects (UDDTs / table types) so they exist before any table that binds one.
The element carries a single `SchemaExpression` property whose CDATA body is a **complete T-SQL string literal** — DACFx stores the `N'…'` prefix, the surrounding quotes, and any doubled embedded quotes verbatim — so the loader forwards it into `CREATE XML SCHEMA COLLECTION [schema].[name] AS <literal>` without re-wrapping.

A `vector` column arrives as `SqlVectorTypeSpecifier`, its `Dimension` a property and `BaseType` 1 for `float16`; its values, like a `json` column's, are their UTF-16 text — a `float32` one written short (`[1E+10,-3.25]`), a `float16` one in `CAST`'s exponent form — and a `PREVIEW_FEATURES` setting the `float16` column needs arrives as a `SqlGenericDatabaseScopedConfigurationOptions` element, applied in phase 1 (a sqlpackage 170.4 export of SQL Server 2025, 2026-10-20).

Typed-xml columns arrive as `SqlXmlTypeSpecifier` (vs `SqlTypeSpecifier` for every other type) carrying an `XmlSchemaCollection` relationship whose `References` names the bound `[schema].[collection]`.
`TranslateTypeSpecifier` detects the relationship and emits `xml([schema].[collection])` instead of bare `xml`, so `HeapColumn.XmlSchemaCollection` binds and `sys.columns.xml_collection_id` reports the collection's id (0 when untyped).
Only the default CONTENT facet is handled — AW carries no `XmlStyle`/DOCUMENT property (probe: zero occurrences across the model), so a DOCUMENT facet would need a separate property read.
Each typed value is validated and canonicalized as an `INSERT`'s is, a batch of the table's rows at a time across the thread pool (`BacpacReader.BcpRows`), the rows still inserted in order and a failing value raising after the rows ahead of it: validated by the one worker loading its table, `Person.Person`'s 20,000 survey documents were most of a cold AdventureWorks import's wall clock, which went from 2.35 to about 1.75 s (Release, measured 2026-10-24).

This closes the round-trip that made AW's re-exported bacpac lose typed xml: `Person.vAdditionalContactInfo`'s `.value()` XQuery needs typed xml for singleton inference, and untyped columns raise Msg 2389 at real-server re-import.
On the export side, `sys.columns.xml_collection_id` populates from the binding so DacFx re-serializes the `SqlXmlTypeSpecifier` shape.

## XML indexes, full-text, filegroups, DDL-trigger + filegroup extended properties

`ModelXmlReader` dispatches these element families (AW's 16-element export gap → 0).
A `SqlIndex` whose `IndexedObject` resolves to a view is an **indexed view**: the ordinary `EmitIndex` path produces `CREATE UNIQUE CLUSTERED INDEX … ON <view>` (emitted at the end of phase 6, once the schema-bound views exist), which `CREATE INDEX` routes to the view path — see [`indexes.md`](indexes.md).
The remaining four families:

- **`SqlXmlIndex`** (phase 8) → `CREATE [PRIMARY] XML INDEX`.
  Primary form carries `IsPrimary=True` + the indexed `Column` + `IndexedObject`; secondary form carries `PrimaryXmlIndexUsage` (1=PATH / 2=PROPERTY / 3=VALUE) + a `UsingPrimaryXmlIndex` reference.
  The loader-wiring was cheap; the **export** side needed new catalog surface — DacFx's XML-index reverse-engineering query INNER JOINs `sys.index_columns` (one row per XML index) *and* an internal "node table" (`sys.objects` type `IT` / `INTERNAL_TABLE`, one per primary index, parent = base table) joined to `sys.stats` (one row per XML index, named after the index, on the node table's object_id).
  A primary XML index allocates the node-table object id at CREATE; see [`xml.md`](xml.md).
- **`SqlFullTextCatalog`** (phase 1) → `CREATE FULLTEXT CATALOG … WITH ACCENT_SENSITIVITY = {ON|OFF} [AS DEFAULT] AUTHORIZATION owner`.
- **`SqlFullTextIndex`** (phase 8) → `CREATE FULLTEXT INDEX ON t (col [TYPE COLUMN c] LANGUAGE n, …) KEY INDEX key ON catalog`.
  Export needed `sys.fulltext_languages` populated (DacFx INNER JOINs it by `language_id` to name the column's language — an empty view NREs the column-specifier populator) and `sys.fulltext_indexes.data_space_id` = 1 (PRIMARY) + `stoplist_id` = 0 (system stoplist), both of which DacFx INNER JOINs `sys.data_spaces` on the former (NULL drops the parent index element, orphaning its column specifiers → NRE) and reads the latter to decide `DoUseSystemStopList` vs `IsStopListOff`.
  See [`full-text.md`](full-text.md).
- **`SqlFilegroup`** (phase 1) → registers the (non-PRIMARY) filegroup on `Database.Filegroups` so `sys.filegroups` / `sys.data_spaces` surface it and DacFx re-emits the standalone element.
  A rowstore filegroup also gets one data file, named for it plus eight hex digits beside the primary file, as DacFx's import creates one (probed 2026-09-30 against SQL Server 2025); the digits hash the names where real's differ per import.
  A `ContainsMemoryOptimizedData` filegroup becomes the database's `MEMORY_OPTIMIZED_DATA` filegroup with one container in place of a data file, so a `SqlTable` marked `IsMemoryOptimized` lands as a memory-optimized table: created with its primary key inline (its `SqlPrimaryKeyConstraint` element then passed over in phase 3), its `SqlIndex` elements added through `ALTER TABLE … ADD INDEX`, and a memory-optimized `SqlTableType` declared with its `SqlTableTypeIndex` indexes — WideWorldImporters-Full's natively compiled procedure needs both ([`memory-optimized.md`](memory-optimized.md)).
  No physical file model, and a table's `Filegroup` relationship is dropped; an index's or key constraint's becomes its `ON [filegroup]`, which is what keeps a unique index the model places off a partitioned table's scheme from defaulting onto it (and failing Msg 1908).
- **`SqlPartitionFunction`** (phase 1) → `CREATE PARTITION FUNCTION name (type) AS RANGE LEFT | RIGHT FOR VALUES (…)` — `Range` 2 is `RIGHT`, the boundaries are the `SqlPartitionValue` expression scripts.
  **`SqlPartitionScheme`** (end of phase 1) → `CREATE PARTITION SCHEME name AS PARTITION function TO (…)`, its filegroup specifiers in order, the one past the partitions becoming `NEXT USED`.
  A table, index, key constraint or columnstore index carrying `PartitionScheme` + `PartitionColumn` relationships is created `ON scheme(column)`; see [`partitioning.md`](partitioning.md).
  WWI's `[USERDATA]` closes its 1-element gap.
  See [`database-options.md`](database-options.md).
- **`SqlExtendedProperty`** on a **database DDL trigger** (`@level0type=N'TRIGGER'` → class 1, major_id = trigger object_id) or a **filegroup** (`@level0type=N'FILEGROUP'` → class 20 DATASPACE, major_id = data_space_id).
  See [`extended-properties.md`](extended-properties.md).

Both AW + WWI exports re-import cleanly into a real SQL Server 2025 (CU7, full-text installed) with all these elements present; the USERDATA filegroup imports with a DacFx-created default file.

## Reference sample coverage

Reference bacpacs live in `.vs/<probe>/` as gitignored cross-check probes (`aw-crosscheck`, `wwi-crosscheck`).
The retired `*.Tests.Internal/Storage/BacpacLoaderTests.cs` suite has been replaced by synthetic in-memory bacpacs built via `SqlServerSimulator.Bacpac.BacpacBuilder` + `TableBuilder` in `tests/SqlServerSimulator.Tests/Bacpac/`.
CI runs against synthetic builders in seconds.

**AdventureWorks2025** — 100% row coverage (760,167 / 760,167 rows, zero BCP-file failures).
5/5 schemas, 71/71 tables, 90/90 FKs, 89/89 CHECKs, 152/152 DEFAULTs, 89/95 indexes, 11/20 views, 10/10 procs, 11/11 functions, 10/10 DML triggers, 1/1 DDL trigger, 538/538 extended properties, 8/8 XML indexes, 1/1 full-text catalog, 3/3 full-text indexes, 2/2 indexed-view `SqlIndex` elements.
**Import skips are 0**, which took the recursive-CTE column-list scope ([`ctes.md`](ctes.md)), the `IF … ; ELSE` separator ([`control-flow.md`](control-flow.md)), the full-text-before-modules phase move above, and three XML-DML rules — the mutator target's scope, the `with` clause as a whole XQuery expression, and a typed element as a `replace value of` target ([`xml.md`](xml.md)).
All four recursive procedures, the full-text search procedure and both XML-writing triggers execute against the imported database with results identical to the live reference.
The DacFx-export element gap vs the Microsoft original is 0 missing; property diffs are 0.
One divergence surfaces as an "extra" element: AW's system-named UNIQUE constraint on `Production.Document.rowguid` is scripted anonymously (name in an annotation) by DacFx normally, but *named* once the table has a full-text index — and the simulator's auto-generated constraint name (FNV-based) differs from real's object-id-derived one (a documented quirk), so the named form doesn't byte-match.
Doesn't block real import (verified: aw-export re-imports into a live SQL Server 2025, both view indexes present at index_id 1 / CLUSTERED / unique).

**WideWorldImporters-Standard** — end-to-end clean.
48/48 tables, 26/26 sequences, 9/9 roles, 4/4 table types, 8/8 computed columns, 7/7 CHECK constraints, 42/42 procedures, 94/94 indexes, 3/3 views, 1/1 scalar function, 2/2 encryption-key GRANTs, 414/414 extended properties, 4.7M rows.
**Zero remaining Skipped categories**, which took the `TOP (@parameter)` bind rule ([`query.md`](query.md)), `ALTER TABLE … ADD PERIOD FOR SYSTEM_TIME` ([`alter-table.md`](alter-table.md)) and computed-column nullability inference ([`catalog-views.md`](catalog-views.md)) — the last of which is what lets `Warehouse.StockItems` adopt its history table.

**WideWorldImporters-Full** — same row volume + schema as Standard, adds partitioning + columnstore + one natively-compiled procedure + 17 system-versioned base→history pairings.
Its two partition functions and schemes load, `Sales.CustomerTransactions` and `Purchasing.SupplierTransactions` land partitioned with their aligned indexes (`$PARTITION` and `sys.partitions` agree on the per-year row split), and its three columnstore indexes are created.
After the NATIVE_COMPILATION + BEGIN ATOMIC parser support, **WWI-Full reaches zero remaining Skipped categories** — every element type loads cleanly.

**Insite.Commerce** (Optimizely Configured Commerce) — imports clean, zero skips and zero warnings; the third reference bacpac, and the one whose schema is application-shaped rather than sample-shaped.

**Cross-check probes** capture each reference DB's per-column COUNT / MIN / MAX / SUM / SUM(DATALENGTH) against the live SQL Server 2025 reference instance.
WideWorldImporters-Standard cross-checks 100% clean (51/51 tables, every per-column metric byte-equal, zero divergences).
AdventureWorks2025 cross-check is the active fidelity oracle; current state is 55/91 tables clean, 32 → 10 errored, 32 → 9 of 10 scalar UDFs clean.

## Export verification workflow

DacFx export (sqlpackage over the TDS endpoint) is verified in escalating rigor, each layer catching what the previous can't:

1. **Simulator round-trip** — export, re-import through `Simulation.ImportBacpac`, per-table row-count + value spot checks.
   Blind to losses both sides agree on.
2. **Model-diff pre-flight** — diff the exported bacpac's model.xml against the Microsoft-authored original: element inventory by (Type, Name), per-table column order, property bags (harness: the session-local reimport tool's `modeldiff` mode).
   The cheap standing detector for export fidelity gaps — most real-import rejections (duplicate index column Msg 1909, temporal ordinal Msg 13524, Query Store capture mode) were visible here before any import ran.
3. **Real-server import** — `sqlpackage /Action:Import` into an actual SQL Server (the in-container instance gives full sysadmin), then live parity queries against the original imported beside it.
   The strictest oracle: real DacFx validates harder than the simulator's own loader (XQuery singleton inference over typed xml, SYSTEM_VERSIONING ordinal identity, model-schema value ranges).
   Note the original AW bacpac needs full-text installed (`mssql-server-fts` on Linux) or its catalog aborts the import mid-script.

Both AW and WWI exports pass all three layers (row/FK/collection/typed-column parity, 0 missing elements for both).

## Deferred work

- **Real XPath/XQuery evaluation** — see [`xml.md`](xml.md).
- **Real OGC method evaluation** — see [`spatial.md`](spatial.md).
- **Full-text search** — see [`full-text.md`](full-text.md).
- **Per-collation comparison/sort/LIKE** — see [`database-options.md`](database-options.md).
  The metadata round-trips; the comparison semantics still route through default.
