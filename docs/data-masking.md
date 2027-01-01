# Dynamic Data Masking

A column declared or altered `MASKED WITH (FUNCTION = '…')` reads through its masking function for any principal without `UNMASK`, while `dbo`, `db_owner`, `CONTROL` and an `UNMASK` grant see the stored value.
Everything below was probed 2026-09-27 against SQL Server 2025 unless it says otherwise.

The pieces: `MaskingFunction` (`Storage/`) parses, validates and applies one function; `HeapColumn.MaskingFunction` is the catalog truth; `DataMask` (`Parser/`) is the compile-time answer to "how does this output column mask, and which masked table columns does it read"; `DataMasking` applies those answers at a statement's output for the executing principal.

## DDL

`MASKED WITH ( FUNCTION = 'text' )` sits after the type, `COLLATE` and `SPARSE` and before every other column clause — after `NULL`, `DEFAULT`, `IDENTITY`, a key, `ROWGUIDCOL` or `GENERATED ALWAYS` it is Msg 102 near `masked`, and `COLLATE` or `SPARSE` after it is a syntax error too.
It is accepted in `CREATE TABLE`, `ALTER TABLE … ADD`, a `#temp` table, a table variable and `CREATE TYPE … AS TABLE`, on every type including `rowversion`, the CLR types, `sql_variant`, `xml`, `json` and a key or sparse column; a computed column takes no mask (Msg 102).
The function text may be an `N'…'` literal.

`ALTER TABLE … ALTER COLUMN c ADD MASKED WITH (…)` sets or replaces the mask and `DROP MASKED` clears it (Msg 16007 when there is none); both are metadata changes a rolled-back transaction reverses.
For a principal other than `dbo` either one takes `ALTER` on the table and database-scope `ALTER ANY MASK` (`CONTROL` covers it), refusing with Msg 15247 state 5 (probed 2026-10-04 against SQL Server 2025).
A computed column is Msg 4928, and a column a computed column reads is Msg 5074 then Msg 4922 state 9, whichever way; an index on the column doesn't matter.
`ALTER COLUMN c <type>` drops the mask — even to the same type — unless it restates one: `ALTER COLUMN c varchar(20) MASKED WITH (…) NULL`, the clause between `COLLATE` and the nullability.
`SELECT … INTO` never copies a mask.

### The function grammar

The text is read from its first `(` to its last `)`, and the checks run in this order:

| Case | Result |
|---|---|
| empty text | Msg 16002 |
| no `(` | Msg 16006 naming the whole text (`'default'`, `'default)'`) |
| no `)` after the `(` | Msg 16006 naming what precedes the `(` |
| anything after the last `)` | Msg 16004 naming what precedes the `(`, unrecognized or not (`'  Default ( ) '` reports `'  Default '`) |
| a name other than the five, case-insensitively, spaces included (`' default()'`, `'default ()'`) | Msg 16002 |
| a function the column's type doesn't take | Msg 16003, the function named in lowercase |
| the wrong argument count (whitespace alone is none) | Msg 16004 |
| a bad argument | Msg 16005 |

All six are raised at state 0.
Type legality: `default()` takes any type; `email()` and `partial()` the character types, `text` / `ntext` included, but not binary; `random()` the numeric types; `datetime()` the date and time types, `date` only with `Y` / `M` / `D` and `time` only with `h` / `m` / `s`.
`partial(prefix, "padding", suffix)` takes unsigned digit strings (leading zeros allowed, `-1` and `1.0` refused) and a double-quoted padding with `""` escaping a quote; a single-quoted padding is Msg 16005.
`random(low, high)` takes plain decimal literals — an optional leading minus, no exponent, no `+`, no quotes — converted to the column's type as an assignment would, so a decimal column rounds them to its scale and a bound the type can't hold is refused; `low > high` is refused, a `bit` takes only 0 and 1, and an integer column refuses a fraction.
`datetime("X")` takes one case-sensitive double-quoted part.

`sys.masked_columns.masking_function` is the canonical form: the lowercase name and each argument re-rendered, joined by `", "` — `partial(1, "a""b", 0)`, `random(1.56, 3.00)` for a `decimal(6,2)`, `random(1, 2.1235)` for `money` (rounded to four places, trailing zeros dropped), `random(1.5, 2.5)` for a float written `1.50, 2.500`, `-0` kept for a float.

## Catalog

`sys.masked_columns` lists a table's and a table type's masked columns — `sys.columns`' row, then `definition` NULL, `uses_database_collation` and `is_persisted` 0, `masking_function`; `sys.columns.is_masked` is 1 for them, and `COLUMNPROPERTY(…, 'IsMasked')` answers.
A view's column is never masked in the catalog, though it masks when read.
`OBJECTPROPERTY(…, 'TableHasMaskedColumns')` is NULL on real and here, and `sp_help` / `sp_columns` / `INFORMATION_SCHEMA.COLUMNS` show nothing of the mask.
`masking_function` carries the catalog collation, so concatenating it with `name` is Msg 451, as on real.

## UNMASK

`GRANT` / `DENY` / `REVOKE UNMASK` at database scope, `ON SCHEMA::`, `ON` a table, and on a table's columns (`ON t(c)` or `UNMASK (c) ON t`); a view or any other object kind is Msg 4606, and the rows project through `sys.database_permissions` as type `UMSK`.
The ordinary checker answers: a column DENY masks that column under a database-wide GRANT, a role grant counts, `db_owner` and `CONTROL` on the table or database unmask, and `HAS_PERMS_BY_NAME(…, 'UNMASK')` reads it.
An output column reading several masked columns is unmasked only when every one is.
`UNMASK` is checked on the table a view or module reads, and ownership chaining doesn't unmask: a `dbo` procedure or view read by a restricted principal returns masked values.
A `#temp` table's creator reads it unmasked; a table variable masks for its reader and is unmasked by a database-scope grant (an assumption — a table variable has no object grant to probe).
`DBCC SHOW_STATISTICS` of a statistic leading on a column the caller reads masked is refused rather than masked (Msg 2557) → [`indexes.md`](indexes.md#dbcc-show_statisticstable-stat).

## What a principal without UNMASK reads

The functions:
- `default()`: `xxxx` cut to a shorter declared length (`char(2)` → `xx`, `nchar(1)` → `x`), sent unpadded for a fixed-length type; the single byte `0x30` for `binary` / `varbinary` / `image`, whatever `binary(n)`'s length; zero; `1900-01-01 00:00:00` (at `+00:00` for `datetimeoffset`, `00:00:00` for `time`); the empty GUID; eight zero bytes for `rowversion`; `<masked />`; `{"masked":true}`; the byte `0x00` for `hierarchyid`, which nothing can decode.
  A `geography` or `geometry` reads as the single byte `0x00` too, a serialization the spatial library can't read, and a `vector` as the binary types' `0x30`, a vector of no elements (probed 2026-10-16 against SQL Server 2025 with SqlClient 7.0 and 5.1).
  SqlClient's `GetValue` raises `FormatException` on the spatial byte (`HierarchyIdException` on `hierarchyid`'s) while `GetBytes` and `GetSqlBytes` read it; its native vector reader raises `ArgumentOutOfRangeException` on the one-byte vector, as it buffers the row under `ReadAsync`, and the connection is lost; a client reading vectors as text reads `[]`.
  The in-process reader raises the same `FormatException` from `GetValue` and `GetString` and reads the byte through `GetBytes` (which reads any spatial or `hierarchyid` column's serialization), and reads the vector as `[]`.
  Stored by `SELECT … INTO` or `INSERT … SELECT`, each keeps its byte: `DATALENGTH` 1 and a binary cast `0x00`, while any read of a spatial value's shape — a method, a property, `ToString()`, a string cast — is Msg 6522's `FormatException`, and the vector reads as `[]`, its norm 0, its cosine distance from itself 1, its normalization itself, against another vector Msg 42204 naming 0 dimensions, and `VECTORPROPERTY(…, 'Dimensions')` Msg 42206 state 4, whose detail is real's `BAD HEADER` read as UTF-16.
  A `sql_variant` masks as its base type does, but a character payload is always the whole `xxxx`.
- `email()`: the first character, then `XXX@XXXX.com`, cut to the type's length; an empty string reads as `default()`.
- `partial(p, "pad", s)`: when the value is longer than `p + s` (trailing spaces and a `char`'s padding count), its first `p` characters, the padding and its last `s`; otherwise the padding alone; cut to the type's length.
- `random(low, high)`: a fresh value per row, an integer, a decimal at the column's scale, money at four places, a float anywhere between.
- `datetime("X")`: the part reset — the year to 2000, the month or day to 1, an hour, minute or second to 0 — with fractional seconds always dropped and a `datetimeoffset` keeping its clock time at `+00:00`.

NULL stays NULL, and a non-NULL result of an expression over a NULL masked value still masks (`ISNULL(masked_null, 'q')` reads `xxxx`).
`CASE`, `IIF`, `COALESCE` and `CHOOSE` meet their arms' masks as a set operation's branches do — `COALESCE(email_col, 'none')` reads `nXXX@XXXX.com` for a NULL — while `ISNULL` is an ordinary function and reads `default()` (probed 2026-10-19 against SQL Server 2025).
How the function reaches an output column, and which clauses read the stored value instead, is `DataMask`'s XML doc.
Past a single query it rides the same seams: a derived table's, CTE's, view's, inline TVF's and `PIVOT`'s column carries its query's mask as `HeapColumn.DerivedMask` — a view's and an inline TVF's re-settled at each reference, so a mask the base table gained or lost since `CREATE` reaches them (probed 2026-09-29) — and so does a `VALUES` constructor column whose cells read an enclosing query's masked column, the masks of its cells meeting as a set operation's branches do; a user table-valued function's argument reading a masked column masks every column it returns as `default()`, an `email()` one included (probed 2026-09-29), a computed column over a masked column reads as `default()`, a FOR JSON / FOR XML subquery's whole document reads as `default()`, and `UNPIVOT` over a masked column masks both its value and its name column as `default()`.
A recursive CTE's columns take its branches' masks as a set operation's do; a mask only a recursive branch brings, whose value the next iteration may move to any other column, masks every column, or every masked one where it adds to a column's own; a built-in rowset function's columns (`STRING_SPLIT`, `OPENJSON`, `GENERATE_SERIES`, the `REGEXP_*` ones, `.nodes()`) read `default()` when an argument reads a masked column, as a user function's do (unprobed, the stricter reading).

The sinks, each applying its plan's masks for the executing principal:
- a SELECT's result set, a cursor's `FETCH` and an API cursor's `sp_cursorfetch`, a statement-level FOR JSON / untyped FOR XML document (its rows masked before serializing — a nested FOR JSON column inside it reads as a bare `xxxx`); a statement-level `FOR XML … TYPE` document reads as `<masked />` whole;
- `SELECT … INTO` and `INSERT … SELECT`, which store the masked values;
- `INSERT … VALUES ((SELECT masked …))`, which stores `default()` of the value's type whatever the column's function;
- `UPDATE … SET`, which stores the masked value of its expression at the target column's type — `SET s = s + '!'` overwrites the column with its own mask, `SET plain = LEFT(s, 2)` stores `xxxx` into a `varchar(20)` — and through a view masks each view column as its base column;
- `MERGE`'s `UPDATE SET` and `INSERT VALUES`, whose values for one target column meet as a `CASE`'s arms do: a bare source column stores its function, any other expression over one `default()`, and an unmasked value written by another action beside a masked one is masked too (`UPDATE SET s = s + src.x` with `INSERT VALUES (src.id, src.x)` stores `xxxx` both ways); its `OUTPUT` masks the source's columns as the source query projects them;
- `OUTPUT` `INSERTED` / `DELETED`, to the client and into an `INTO` target — through a view, each view column as the view reads it;
- `SELECT @v = …`, `SET @v = …` and `DECLARE @v = …`: through the column's function when the variable is declared as the value's own type, else `default()` of the variable's type (`varchar(40)` keeps `jXXX@XXXX.com`, `varchar(20)` reads `xxxx`).

A correlated subquery or an `APPLY` body projecting an enclosing query's masked column masks it as a direct reference would (`SELECT (SELECT t.s)` keeps `s`'s function, `CROSS APPLY (SELECT UPPER(t.s))` reads `default()`): `ParserContext.OuterMaskResolver` chains the enclosing scopes' masks beside their column types.

A scalar UDF's call reads as `default()` of its return type wherever a query projects it — a select list, `SET @v =`, `SELECT @v =`, `UPDATE … SET`, `INSERT … SELECT` — when its result reads a masked column, but a `DECLARE @v = dbo.f()` initializer and a `WHERE` read the stored value.
Inside the body nothing masks: `SELECT @v = s` assigns the stored value and a comparison on it sees it.
Real settles the result's mask by data flow, inlineable or not: a variable assigned from a masked column carries it until reassigned from something that doesn't, a `CASE WHEN` or `IF` over it passes nothing on, and every `RETURN` counts whichever branch it sits in — so `IF @x = 1 SELECT @v = s … RETURN @v` masks even when the branch isn't taken.
What an assignment in a branch or a loop doesn't clear is the stricter reading, unprobed: `IF @x = 1 SET @v = 'z'` leaves `@v` masked, as does `SELECT @v = 'z'` over a table or behind a `WHERE` or `TOP`; a loop's turns pass a mask on to one another; and in a body with a `GOTO` nothing clears one and every variable counts.
The body binds in the function's own database, and functions that call each other mask what any of them reads.
`Simulation.ScalarFunctionReturnMask` walks the body once without running and keeps the answer per schema version.

A conversion error raised computing a masked output column's value, for a principal who reads it masked, hides its value and type names: Msg 245 reads `Conversion failed when converting the ****** value '******' to data type ******.`, and Msg 220, 232 and 248 redact the same way; Msg 8114, 8115, 235 and 241 quote no value and keep their text.
A `WHERE`, an `ORDER BY` or a `CASE WHEN` condition reads the stored value, and its error quotes it.
So does a `WITHIN GROUP` ordering, a window percentile's included though it is the value the percentile returns: `STRING_AGG(id, ',') WITHIN GROUP (ORDER BY masked)` and `PERCENTILE_CONT(0.5) WITHIN GROUP (ORDER BY masked) OVER ()` read unmasked, while `APPROX_PERCENTILE_*`, whose ordering is its operand, masks (probed 2026-10-07 against SQL Server 2025).
The projection's `CAST`, `CONVERT` and operator nodes carry the column's mask (`ErrorMask`) for this.

A plan compiles its masks once — `Selection.ColumnMasks`, null for any query reading no masked column — and every sink tests that array before anything else, so an unmasked query pays one null test.
The projection walk that fills it is skipped outright until the simulation's first mask is declared (`Simulation.DeclaresDataMasks`).
What a plan holds is the masks' definitions, the same for every principal; which of them apply is settled at the sink for the executing principal, `UPDATE`'s and `MERGE`'s write masks (`UpdatePlan.SetMasks`, `MergePlan.WriteMasks`) once per execution by the statement's execution half.
That is what lets one cached plan serve a principal with `UNMASK` and one without ([`plan-cache.md`](plan-cache.md#principal-independence)): when the write masks were settled while parsing, a masked column anywhere in the simulation kept every DML statement from caching, and an EF Core update or 10-row insert over a masked table ran 9–39% slower for it (measured 2026-10-04, [`plan-cache.md`](plan-cache.md#plans-for-every-principal)).

## Divergences

- Only a `CAST`, a `CONVERT` or an operator redacts its error; a value-quoting error another function raises over a masked argument keeps its text here, unprobed on real (`ABS(s)` raises Msg 8114, which quotes nothing).
- A cursor's `FETCH` and a masked `char` / `binary` value written to storage are padded to the type's length, as a stored value is, where a SELECT sends it unpadded.
- A masked `float16` vector reads as `[]` here; real breaks off its response inside the value, and the client reports a transport-level error (probed 2026-10-16 against SQL Server 2025).
- Over a stored masked vector, real's vector functions read past its one byte: `VECTOR_DISTANCE` with `euclidean` or `dot`, and inserting it into another vector column, fail a server assertion (Msg 3624, severity 20, ending the session), and `VECTOR_NORM`'s `norm2` and `norminf` in one select list are Msg 8115 though each alone is 0 (probed 2026-10-16 against SQL Server 2025); the simulator reads it as a vector of no elements throughout.
