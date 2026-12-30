# Table-valued parameters (`CREATE TYPE … AS TABLE`)

User-defined table types + their TVP / `DECLARE @t MyType` consumers.
Probed against SQL Server 2025.
Shares the column-list parser with `CREATE TABLE` / `DECLARE @t TABLE` (`Simulation.ParseColumnList` with an `isTableType` flag).

## Storage scope

`CREATE TYPE schema.name AS TABLE (column_list)` registers a `TableType` in `Schema.TableTypes` (per-database, per-schema dict).
Each consumer site (`DECLARE @t MyType`, TVP procedure parameter, ADO.NET `SqlDbType.Structured`-shaped parameter) calls `TableType.Clone` to materialize a fresh `HeapTable` instance with `IsTableVariable = true` and (for procedure parameters / ADO.NET TVPs) `IsTableValuedParameter = true`.
The clone's `object_id` is freshly allocated; constraint names are regenerated per clone (matching probe — each `DECLARE @t MyType` gets unique PK / UNIQUE name hashes).

Type-name namespace is separate from the object namespace: a table named `foo` and a table type named `foo` coexist (probe-confirmed; Msg 2714 only fires within the object namespace).
The type-name namespace **is** shared with `Schema.AliasTypes` (scalar UDDTs) — duplicate-name collisions across either dict raise Msg 219 verbatim.
See [`alias-types.md`](alias-types.md) for the parallel `CREATE TYPE … FROM <builtin>` shape.

Allocators:
- `Database.AllocateObjectId()` — assigns `type_table_object_id` per type (and the per-clone object_id at each `Clone` call).
- `Database.AllocateUserTypeId()` — assigns `user_type_id` starting at 256 (system types occupy ids 0–255 per real SQL Server convention).

## Grammar (CREATE TYPE)

```
CREATE TYPE schema.name AS TABLE ( column_or_table_constraint [, column_or_table_constraint]... )
DROP TYPE [IF EXISTS] schema.name
```

Coverage mirrors `DECLARE @t TABLE` (shared parser):

- Columns with type + optional `(N)` / `(p, s)` spec.
- `NULL` / `NOT NULL` nullability.
- `DEFAULT expr` column default.
- `IDENTITY [(seed, increment)]`.
- Inline anonymous `PRIMARY KEY` (single column) and table-level anonymous `PRIMARY KEY (cols)` (bare-nullable columns promoted to NOT NULL, explicit-NULL columns referenced by table-level PK → Msg 8111).
- Inline / table-level anonymous `UNIQUE`.
- Inline / table-level `CHECK (predicate)` (inline form rejects peer-column refs via Msg 8141).
- Computed columns `col AS expr [PERSISTED [NOT NULL]]` (PERSISTED is parsed but functionally a no-op).
- `rowversion` / `timestamp` (one per type — second declaration raises Msg 2738).

Rejected at parse time (probe-confirmed against real SQL Server's grammar):

- **`CONSTRAINT name`** (named constraints, inline or table-level) → **Msg 156** ("Incorrect syntax near the keyword 'CONSTRAINT'") — distinct from `DECLARE @t TABLE`'s Msg 102 wording.
- **`REFERENCES`** (foreign keys) → **Msg 156** ("Incorrect syntax near the keyword 'REFERENCES'").
- **`AS <basetype>` scalar UDT form** — only `AS TABLE` is modeled.

Existence checks (probe-confirmed):

- **Duplicate type name within the schema** → **Msg 219** ("The type 'X' already exists, or you do not have permission to create it.") — distinct wording from Msg 2714's cross-namespace object collision.
- **`DROP TYPE` against a missing name** → **Msg 218** ("Could not find the type 'X'.
  Either it does not exist or you do not have the necessary permission.").
  `IF EXISTS` suppresses silently.
- **`DROP TYPE` while referenced by a procedure or function** → **Msg 3732** ("Cannot drop type 'X' because it is being referenced by object 'Y'.
  There may be other objects that reference this type."), naming the type as the `DROP` wrote it.
  The simulator names the first one found, of the database's procedures and functions and the temporary procedures created there, by their names inside `tempdb` (real names a single one too, however many there are).
  It behaves as under `SET XACT_ABORT ON` whatever the option, as real's does: uncaught it ends the batch and rolls back an open transaction, while a `CATCH` takes it (probed 2026-10-06 against SQL Server 2025, an alias type a column uses alike).

## `DECLARE @t MyType` binding

`Simulation.Declare.cs` accepts the type-name form alongside the inline `TABLE` form.
Two disambiguation rules:

- **Multi-part type name** (e.g. `dbo.MyType`) — unambiguous; resolved via `BatchContext.TryResolveTableType`.
  Miss raises Msg 2715 ("Cannot find data type X."), followed by the informational Msg 2724 ("Parameter or variable '@t' has an invalid data type.").
- **1-part type name** — `BatchContext.TryResolveTableType` runs first against the default schema; on miss falls through to the scalar parser (`SqlType.GetByName`).
  Both `DECLARE @t int` and `DECLARE @t MyType` work through this path.

Per-clone `HeapTable` is registered on `BatchContext.TableVariables` (same dict as inline `@t TABLE`-form variables).

Multi-variable DECLARE with TVP types works (`DECLARE @t1 dbo.MyType, @t2 dbo.MyType`) — probe-confirmed differs from inline `TABLE` (which rejects multi-variable with Msg 102).
`SET IDENTITY_INSERT @t ON` still rejects with Msg 102 (matching inline `@t TABLE`).

## Stored procedure TVP parameter

`CREATE PROC name @rows schema.MyType READONLY` registers a `ProcedureParameter` with `TableType` non-null.
The READONLY keyword is mandatory (probe-confirmed Msg 352 wording: "The table-valued parameter '@rows' must be declared with the READONLY option.").
Grammar restrictions on a TVP-typed parameter (all probe-confirmed Msg 102):

- `= default` after the type is rejected.
- `OUTPUT` after the type is rejected (TVP parameters are implicitly read-only — there's no writeback).

The procedure-body source capture is the same as scalar / table-returning procs: re-tokenized per invocation.
DML statements (`INSERT` / `UPDATE` / `DELETE` / `MERGE`) targeting the parameter raise **Msg 10700** ("The table-valued parameter '@X' is READONLY and cannot be modified.") at body parse time (probe-confirmed wording; check fires when the resolved target table has `IsTableValuedParameter = true`).

That lands at **`CREATE PROCEDURE`**, matching real: the CREATE binds the body against a seeded READONLY clone of the parameter's type, so the write is caught there and the procedure isn't created (probe-confirmed level 16, state 1, `Procedure p`, line 1, with `OBJECT_ID('p')` still NULL) — see [`programmable.md`](programmable.md#create-time-body-binding).
The parameter-list rule is checked at CREATE too: a table-type parameter without `READONLY` raises **Msg 352** (level 15, state 1) and the procedure isn't created.

`DROP TYPE` reference-scan walks every schema's `Procedures` and `Functions` dicts and rejects with Msg 3732 if any parameter's `TableType` matches.

## Function and `sp_executesql` TVP parameters

Every function kind — inline, multi-statement and scalar — and an `sp_executesql` declaration take a table-type parameter, under the procedure's rules: `READONLY` is mandatory (Msg 352), the body reads it as a read-only table variable (a write is Msg 10700, at `CREATE` for a function), and its type resolves one- or two-part (`TryResolveTableTypeParameter`, shared by all three parsers; probed 2026-10-04 against SQL Server 2025).
The differences from a procedure's are real's own:
- A function parameter's written default is Msg 206 against the type (`NULL is incompatible with tt`), where a procedure's is Msg 102; `sp_executesql`'s default or `OUTPUT` is Msg 102.
- A `WITH SCHEMABINDING` function whose parameter names its type in one part is Msg 2789 state 2, once, for the first such parameter.
- A scalar function with one is not inlineable: `sys.sql_modules.is_inlineable` is 0 and `WITH INLINE = ON` is Msg 16203.

A call passes a table variable of the parameter's own type, bare or parenthesized (`Parser/Expressions/TableValuedArgument.cs`, resolved by name as the call runs, so a cached plan reads the replaying batch's variable); the body gets a copy of its rows (`Simulation.CloneTableValuedArgument`, the procedure path's too).
Anything else is Msg 206 naming what was passed — `NULL`, a scalar type, another table type, or `table` for one declared inline — raised while the batch compiles for a function call and as the call binds for `sp_executesql`, whose binding and declaration errors end only the call, so the caller's batch runs on.
`DEFAULT` passes an empty table to a scalar or multi-statement function and to `sp_executesql`, where it leaves any parameter unsupplied; an inline function's is Msg 1090 state 4 (`Invalid default for parameter 1.`), which also ends the batch's compile report there.
The catalog lists a function's TVP parameter as a procedure's — `sys.parameters` type 243, `is_readonly`, `INFORMATION_SCHEMA.PARAMETERS` `table type`, `sp_help`'s row and a `TYPE` row in `sys.sql_expression_dependencies` — and `sp_describe_first_result_set` / `sp_describe_undeclared_parameters` read a declared one as an empty table.

## EXEC with TVP argument

Two-shape recognition in `ParseExecArgument`:

- `EXEC p @local_t` where `@local_t` resolves to a table variable (`BatchContext.TableVariables` lookup hit): the `ProcArgument.TableValue` field carries the live `HeapTable` reference.
  Scalar fallback through `GetVariableSlot` runs only on a TableVariables miss.
- `EXEC p @rows = @local_t` named form: same path inside `ParseExecArgument` after the named-arg checkpoint logic resolves `@rows = ` as the parameter name.

`Simulation.InvokeProcedure` binding:

- Allocates a parallel `boundTableValues` array alongside `boundValues`.
- For each TVP parameter: clones the type into a fresh TVP-flagged `HeapTable`, then bulk-copies the supplied source's rows via `Heap.EnumerateRows()` → `Heap.Insert()`.
  Pass-by-value semantics matching real SQL Server's TVP copy.
  When the type has any off-row-capable column (`Heap.ReclaimColumns` non-null — a LOB-typed column or any variable-length column, since bounded var columns overflow-push past 8060 bytes), each row decodes from the source heap and re-encodes against the clone's heap so LOB chains are re-homed; raw row bytes would carry pointers into the *source* heap's `LobPages` and dangle.
  Pointer-free schemas keep the raw byte copy.
- Unsupplied TVP parameters get an empty clone (probe-confirmed: `EXEC p` with the TVP arg omitted is legal).
- Anything but a table of the parameter's own type is Msg 206 naming what was passed: a scalar's type, `NULL`, another table type, or `table` for one declared inline (probed 2026-12-27 against SQL Server 2025).

The child `BatchContext` is constructed via a new ctor overload that accepts the seeded `tableVariables` dict alongside `variables`.

## A client's parameter

`TableValuedParameterBinding` binds a command's parameter that carries a table: a `DataTable`, an `IDataReader`, a sequence of `IDataRecord` (which an `IEnumerable<SqlDataRecord>` is), or no value at all but a `TypeName`, which is a table of no rows.
`SqlDbType` has no counterpart on `SimulatedDbParameter`, so the value and `TypeName` are what say so.

```csharp
var p = cmd.CreateParameter();
p.ParameterName = "@rows";
p.Value = dataTable;
p.TypeName = "dbo.MyType";
cmd.Parameters.Add(p);
```

A text command's becomes a read-only table variable of the batch (`Seed`); a procedure call's is bound to the parameter of its name (`ForProcedure`).
Each column is sent of its *source's* type and converted by the server as an `INSERT` converts it, so `TableValuedParameterSource` first says what SqlClient would send (compared 2026-12-30 with SqlClient 8.0.0 over random tables, `DataTable` and `DataTableReader` alike):

- A `string` column is `nvarchar`, a `DateTime` one `datetime2(7)`, and a `DataTable`'s `decimal` one `numeric` of as many digits as its rows need.
- A `DataTable`'s own reader says nothing of a decimal's digits, and its column goes as `numeric(18, 0)`, which cuts the fraction off.
- A column of a type SqlClient has none for, `object` included, is its `ArgumentException`, before anything is sent.
- Two types an assignment doesn't take are refused even where the table has no rows, and a value the client can't send comes before whatever the server would refuse, whichever rows they are in.
- The simulator's own reader keeps each column's exact type, and a `SqlDataRecord` the types of its metadata, a time cut to its digits.

The rest was probed 2026-12-27 against SQL Server 2025 with SqlClient 7.0:

- **`TypeName` may be left out of a procedure call**, whose own declaration says what the table is, as Dapper's `AsTableValuedParameter()` does.
  A text command without one is the `ArgumentException` SqlClient raises before it sends anything, as `DBNull` for a value and any direction but `Input` are its `NotSupportedException`.
- A type name of the procedure's that isn't the parameter's own type is Msg 206 state 3 whatever the two have in common, one that doesn't exist Msg 2715, one naming a database Msg 8047.
  A table for a name the procedure doesn't have is Msg 349, where any other value is Msg 8145.
- **Columns bind by position**, whatever a `DataTable` calls them; another number of them is Msg 500.
- **A column that takes no value** — identity (Msg 1077), computed (Msg 271), rowversion (Msg 273) — is refused whatever its rows hold, NULLs or no rows included, unless the client leaves it to the server, as only a `SqlMetaData` with `useServerDefault` can.
  A value set on such a record all the same is never sent, and a column with a `DEFAULT` takes it.
  In process a record's own `GetSqlMetaData` is asked, by reflection, since the library doesn't reference SqlClient; a record without one is taken to leave such a column to the server.
- An identity column counts from its seed in each variable and parameter of the type.
- The rows meet the type's NOT NULL, CHECK, keys, unique indexes and lengths.
  Real reports a refusal at line 0, followed by Msg 8061 where a procedure was called and by Msg 3621 where it was a row rather than a column.

The locks the type's name takes are given back once the rows are in; a refused parameter or text once kept them for the life of the session, and an `sp_executesql` declaration naming the type did every time, so that another session's `DROP TYPE` waited for good.

Over the network endpoint the same class takes what `TdsTableValuedParameterReader` decoded (`TableValuedParameterData`); its wire form is in [`tds-endpoint.md`](tds-endpoint.md#tvp-parameters-sqldbtypestructured).

## Catalog views

- **`sys.types`**: ships full surface (35 system types + every user-defined table type).
  Table-type rows carry `system_type_id = 243`, `is_user_defined = 1`, `is_table_type = 1`, `is_nullable = 0` (probe-confirmed G1).
  The legacy `systypes` compatibility view projects it, a table type included (see [`catalog-views.md`](catalog-views.md)).
- **`sys.table_types`**: per-database list of user-defined table types only — `name / type_table_object_id / is_user_defined / schema_id / user_type_id`.
- **`sys.columns`**: extended to project columns through `type_table_object_id` (probe G3 join shape works end-to-end). is_identity / is_computed inherit from the column definition.
- **`sys.parameters`**: extended with `is_readonly` (true for TVP parameters, false otherwise).
  TVP rows surface `system_type_id = 243` and the TVP's `user_type_id` instead of the placeholder `Int32` type.
- **`INFORMATION_SCHEMA.DOMAINS`**: one row per table type, interleaved with the alias types in `user_type_id` order; `DATA_TYPE` is the literal `'table type'` and every facet column NULL.
- **`sys.objects`**: the type itself doesn't appear, but its backing type table does — `TT_<type>_<object_id:X8>`, type `TT`, schema `sys`, `is_ms_shipped` 1.
- **The type's own constraints and indexes** list as children of that type table wherever a table's would — `sys.objects` / `sys.all_objects`, `sys.key_constraints`, `sys.check_constraints`, `sys.default_constraints`, `sys.indexes` / `sys.index_columns`, `sys.stats` / `sys.stats_columns`, `INFORMATION_SCHEMA.TABLE_CONSTRAINTS` (schema `sys`, no table named), `CHECK_CONSTRAINTS` and `CONSTRAINT_COLUMN_USAGE` (its CHECKs only) — under the `sys` schema and shipped, but in no partition view (probed 2026-09-26 against SQL Server 2025).
  `TableType.CatalogShape` holds them, resolved once at CREATE TYPE under the type table's id and named after it; each `@t` clone resolves copies of its own.

## `TYPE_ID(name)`

Scalar function resolving a system or user-defined type name to its `user_type_id` (or NULL on miss).
1- or 2-part name; brackets stripped.
The common idiom `IF type_id('dbo.MyType') IS NOT NULL DROP TYPE dbo.MyType` works.

## Fidelity gaps remaining

- **Which of two faults in one row is reported**: a NULL in a NOT NULL column is reported before a value that doesn't convert, where real's order depends on the types.
- **Msg 2812 for a procedure that doesn't exist** has state 1 and no procedure name where the call passes a table, and is reported here as for any other call.
- **Constraint-name hashes** — clones embed the @t name in the hash.
  Real SQL Server's table-type clone names differ in suffix derivation; constraint-violation error wording follows the other [generated names](constraints.md#generated-constraint-names) (the `PK__#<hex>__<8hex>` shape uses the simulator's FNV-1a convention).
- **`ALTER TYPE`** — doesn't exist in real SQL Server for table types (must DROP + CREATE).
  Not modeled, matching that.

## Architecture notes

- **`Schema.TableTypes` is its own dict** (not folded into a unified `UserDefinedTypes` dict).
  Future scalar UDTs can grow a sibling dict if/when they ship.
  Mirrors how Views and Procedures got their own dicts at their bundles.
- **`TableType.PendingKeys` / `PendingChecks` stored, not pre-resolved**.
  Constraint resolution runs per `Clone()` so each @t / TVP parameter gets fresh constraint names embedding its own target name.
  Computed columns and `HeapColumn[]` are resolved once at CREATE TYPE and shared by reference (immutable post-CREATE TYPE).
- **`HeapTable.IsTableValuedParameter` distinct from `IsTableVariable`**: every TVP is also a table variable; the extra flag gates the Msg 10700 enforcement at the four DML sites (INSERT / UPDATE / DELETE / MERGE).
  TVP parameter clones set both flags; `DECLARE @t MyType` only sets `IsTableVariable`.
- **Row copy at TVP binding**: real SQL Server's TVP semantics are pass-by-value (the proc body's modifications don't affect the caller).
  Since Msg 10700 already blocks all body-side modifications, pass-by-reference would be observably equivalent — but the simulator does a row-copy for clarity, and to keep the documented semantics true independently of where the gate fires.
  The per-row insert routes through `Simulation.InsertTableValuedParameterRow`, which enforces the table type's NOT NULL / CHECK / PK / UNIQUE constraints (shared with the TDS-wire TVP path).
- **The ADO.NET concrete-pipeline classes (`SimulatedDbConnection` / `SimulatedDbCommand` / `SimulatedDbParameter` / `SimulatedDbParameterCollection` / `SimulatedDbDataReader` / `SimulatedDbTransaction`) are all public** with `new`-shadowed strongly-typed return shapes (`CreateCommand` → `SimulatedDbCommand`, `CreateParameter` → `SimulatedDbParameter`, `Parameters` → `SimulatedDbParameterCollection`, `ExecuteReader` → `SimulatedDbDataReader`, `BeginTransaction` → `SimulatedDbTransaction`).
  `TypeName` rides as an ordinary `SimulatedDbParameter` property; consumers never need a downcast when the variables are typed concretely.
