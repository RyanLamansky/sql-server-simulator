# Built-in scalar functions

## Math scalar functions
`ABS`, `ROUND` (2-/3-arg, half-away-from-zero + truncate mode), `FLOOR`, `CEILING`, `POWER`, `SQRT`, `SIGN`, `LOG` (1-/2-arg), `EXP`, `LOG10`, trig family (`SIN`/`COS`/`TAN`/`ASIN`/`ACOS`/`ATAN`/`ATN2`/`COT`), `PI`, `DEGREES`/`RADIANS`, `SQUARE`.
EF emits all from `Math.X` LINQ; `Math.Truncate(x)` → `ROUND(x, 0, 1)`; `Math.Atan2` → `ATN2`.

**Type-widening rule** (shared across `ABS`/`FLOOR`/`CEILING`/`ROUND`/`SIGN`/`POWER`'s first arg): `tinyint`/`smallint` → `int`; `smallmoney` → `money`; `real`/`bit` → `float` (sic — bit widens to float, not int); everything else preserves.
`FLOOR`/`CEILING` add one specialization to that rule (`MathScalars.FloorCeilingResult`): an exact-numeric input keeps its precision but drops to **scale 0** (the result is integer-valued), so `CEILING(1.1)` → `numeric(2, 0)` value `2`, `CEILING(CAST(1 AS decimal(38,10)))` → `decimal(38, 0)` — probe-confirmed against SQL Server 2025; `money` stays `money`, `float` stays `float`, `int` stays `int`.
`POWER` returns the post-widen type of the *first* arg regardless of exponent — `POWER(int, float) → int` with truncation toward zero — but an exact-numeric base widens its precision to **38** while keeping its scale (`MathScalars.PowerResult`), so `POWER(2.0, 10)` → `numeric(38, 1)` value `1024` (the pre-fix `decimal(2, 1)` couldn't hold it), `POWER(CAST(2 AS decimal(5,3)), 10)` → `decimal(38, 3)`; `money` base stays `money`, `float`/`real` → `float`.
(A variant's `BaseType` follows the spelling the value was declared with, `decimal` or `numeric`, as real's does — see the `SQL_VARIANT_PROPERTY` section.)
`SQRT`/`LOG`/`EXP`/`LOG10` always return float.

**Implicit string coercion** (full math family — `ABS`/`FLOOR`/`CEILING`/`SIGN`/`SQRT`/`DEGREES`/`RADIANS`/`POWER`/`ROUND`/`LOG`/`LOG10`/`EXP`/`SQUARE`/`SIN`/`COS`/`TAN`/`ASIN`/`ACOS`/`ATAN`/`ATN2`/`COT`): string operands route through `MathScalars.CoerceImplicit` → `CoerceTo(SqlType.Float)`.
Bad strings produce Msg 8114 ("Error converting data type varchar to float.") through the existing string-to-float parser.
Probe-confirmed against SQL Server 2025.
The widening rule treats string input as float for projection-schema parity.
Two per-function nuances: `POWER`'s result type follows the **first** arg's widen rule (so `POWER('2', 3) → float` but `POWER(2, '3') → int` with truncation toward zero); `ROUND`'s **value** arg coerces but the `length` / `function` args stay strict-int (Msg 8116 on string, matching real).

**`ROUND` over a `float`** decides by the double's exact binary value, so `ROUND(2.675e0, 2)` is 2.67 (2.675 is stored as 2.67499…) and `ROUND(1.45e0, 1)` 1.4, and its length reaches as far as a double has digits (`ROUND(2.5e-300, 300)` is 2E-300); a bare `NULL` length types the result `float` whatever the value (all probed 2026-10-01 against SQL Server 2025).

**`ROUND`'s length argument** over an exact numeric clamps to ±38 — `numeric`'s own digit domain — and the rounded result settles back into the **argument's declared precision**, so a carry out of it is Msg 8115 state 2: `ROUND(CAST(7.2 AS decimal(2, 1)), -1)` raises where the same value declared `decimal(3, 1)` answers `10.0`, and `ROUND(CAST(94.5 AS decimal(3, 1)), -2)` raises.

Errors: `SQRT(neg)` / `LOG(<= 0)` / `LOG10(<= 0)` / `LOG(x, 1)` / `POWER(neg, frac)` → Msg 3623, which ends the batch as a failed conversion does (probed 2026-12-29).
`POWER(0, neg)` → Msg 8134.
`EXP` / `SQUARE` overflow → Msg 8115 float.
`ABS(int.MinValue)` / `ABS(bigint.MinValue)` → Msg 8115 with the result type's family.
`POWER` int-result overflow → Msg 232, a bigint result past 2^63 Msg 8115 state 2, and a decimal result past `numeric`'s range Msg 8115 state 6 naming the `float` it was computed in.
A money result an operator, an aggregate or a math function computes past the type's range is Msg 8115 state 2 against the expression (`ABS` of money's minimum, `$922337203685477 + $1`), where a `CAST` from `numeric` reports state 4; an integer that can't become a `smallmoney` result is Msg 220 (probed 2026-10-01 against SQL Server 2025).

**Trig family** (`SIN`/`COS`/`TAN`/`ASIN`/`ACOS`/`ATAN`/`ATN2`/`COT`/`PI`/`SQUARE`) always returns `float`.
Domain errors → Msg 3623 (including `ATN2(0, 0)`, which diverges from .NET's `Math.Atan2(0, 0) = 0`).
Wrong arg count → Msg 174 (`"The {lower-name} function requires {N} argument(s)."`) — `pi(1)` raises Msg 174 not Msg 102.

**`DEGREES`/`RADIANS`** are type-preserving with one tweak: `decimal(p, s)` widens to `decimal(38, max(s, 18))` rather than preserving.
Every arm computes in `double` against a **single pre-multiplied ratio** — `180.0 / Math.PI` and `Math.PI / 180.0` — which is what real does whatever the argument's family, so the exact-numeric result is that double's own binary expansion rounded half away from zero at the result's scale.
The digits are probe-matched: `DEGREES(CAST(1.5 AS decimal(10, 2)))` is `85.943669269623484297`, and at `decimal(38, 30)` the same call is `85.943669269623484296971582807600` — the binary fraction running out before the digits do.
Multiplying by the ratio as one constant rather than by 180 and then dividing is load-bearing; `DEGREES(CAST(33644737241.2066 AS decimal(18, 4)))` separates the two.
The integer arm truncates toward zero, `money` comes back at its own scale of 4, and an out-of-range result raises Msg 8115 with the result type's family (`DEGREES(CAST('999999999999999999999' AS decimal(38, 0)))` is state 2 against `numeric`).

## Additional date scalars: `DATENAME` / `DATETRUNC` / `SWITCHOFFSET` / `TODATETIMEOFFSET` / `DATE_BUCKET` / `CURRENT_DATE`

- **`DATENAME(part, date)`** — sibling of `DATEPART` but returns the localized string for the matched part (`'January'` / `'Sunday'` / `'12'` / etc.) as a fixed **`nvarchar(30)`** regardless of the part (probe-confirmed against SQL Server 2025 — the earlier length-0 `nvarchar` container described as `nvarchar(4000)`).
  Reuses `DATEPART`'s keyword tables for part validation and per-type compatibility (same Msg 9810 rejection set).
  Localized names follow .NET's `CultureInfo.InvariantCulture` — month names in English, weekday names in English, numeric parts as base-10 strings.
- **`DATETRUNC(part, date)`** (`Parser/Expressions/DateTimeAdjustments.cs`) — floor to start of the named part.
  Supported parts: `year`/`quarter`/`month`/`week`/`day`/`hour`/`minute`/`second` plus the millisecond/microsecond/nanosecond family.
  Result preserves the input's type (`datetime` → `datetime`, `datetime2(N)` → `datetime2(N)`, a bare `NULL` → `datetime2(7)`); `date` source rejects time-bearing parts via Msg 9810 (reused factory), and so does a part finer than the operand's precision — a millisecond below precision 3, a microsecond below 6 — at state 11.
  A week that would start before 0001-01-01 is Msg 9837 naming the type (probed 2026-10-01 against SQL Server 2025).
- **`SWITCHOFFSET(dto, offset)`** — adjust a `datetimeoffset`'s offset while preserving the UTC instant; both offset (numeric `±N` minutes or string `'±HH:MM'`) forms accepted.
  Result type = input precision preserved (`datetimeoffset(N)`).
- **`TODATETIMEOFFSET(dt, offset)`** — attach an offset to a `datetime` / `datetime2` value, treating the input wall-clock as already in the named zone.
  Result `datetimeoffset(N)` matching input precision.
- Both — and `AT TIME ZONE` — keep the source's fractional precision: `datetime2(N)` / `datetimeoffset(N)` their own, `datetime` 3, `smalldatetime` 0, a string or a `date` 7 (`SwitchOffset.ResultTypeFor`); a value the offset carries out of range in UTC or local time is Msg 9813, state 0 for `SWITCHOFFSET` and 2 for `TODATETIMEOFFSET` (probed 2026-10-01 against SQL Server 2025).
- **`DATE_BUCKET(part, bucket_width, date [, origin])`** (`Parser/Expressions/DateBucket.cs`) — bucket-aligned floor.
  `origin` defaults to `1900-01-01` for date/datetime inputs, `1900-01-01 00:00:00` for time-bearing types and midnight for a `time`, whose bucket wraps past midnight only once it is found (`DATE_BUCKET(hour, 3, '00:00', '10:00')` is `22:00`, probed 2026-12-30), and a NULL origin is the default one; `bucket_width` must be positive (Msg 9834) and refuses a bare `NULL` (Msg 8116), while a typed NULL width answers NULL.
  A bucket starting before its type's range is Msg 9835 (probed 2026-12-30).
  The parts are year through millisecond: a day of year, weekday, ISO week, offset, microsecond or nanosecond is Msg 9810 state 1 for every type (probed 2026-10-01 against SQL Server 2025).
  Returns the same type as `date`.
- **`CURRENT_DATE`** — parens-less, dispatched directly from `Expression.Parse`'s expression-start switch (same shape as `CURRENT_TIMESTAMP`).
  Returns `date`.
  Equivalent to `CAST(SYSDATETIME() AS DATE)` — uses the same per-statement freeze.

## Date scalar functions: `DATEPART` / `DATEADD` / `DATEDIFF` / `DATEDIFF_BIG`
All take a bare datepart keyword, read by one helper (`DatePartKinds.Read`) for every function with a datepart slot.
The slot is a word, not an expression: `DATEADD('day', …)`, a variable or `NULL` there is refused while parsing rather than evaluated, a dotted name is refused naming it whole, and a parenthesized word — `DATEPART((month), d)` — is read through its parentheses (probed 2026-09-26 against SQL Server 2025).
Result types: `DATEPART` → int; `DATEADD` preserves input type; `DATEDIFF` → int; `DATEDIFF_BIG` → bigint.

`DATEPART`/`DATEADD` enforce per-type keyword compatibility: `date` accepts only date parts; `time(N)` only time parts; `datetime`/`smalldatetime`/`datetime2(N)` accept both; `datetimeoffset(N)` adds `tzoffset`.
On top of what a type holds, `DATEADD` and `DATETRUNC` refuse parts of their own — each with a state naming the operand type — and `DATEPART` / `DATENAME` read a `datetime2`'s offset as zero (`DatePartKinds.RequireCompatible`; probed 2026-09-26 against SQL Server 2025).
Wrong combination → Msg 9810.
`DATEADD`'s interval count is `bigint` (`DatePartKinds.CoerceCount` → `CoerceTo(BigInt)`) — real accepts an interval exceeding int32 (`DATEADD(second, 2147483648, …)` lands in 2092); only an interval that pushes the *result* past the target type's range raises **Msg 517** (the `Add`/`checked` narrowing re-wraps it), at state 1 for `datetime`, 2 for `smalldatetime` and 3 for the rest.
A `time` never overflows: it wraps around midnight, rounding to its precision first, so `DATEADD(hour, 25, '23:00')` is 00:00 and `DATEADD(ms, -1, CAST('00:00' AS time(2)))` 00:00 too.
A nanosecond interval rounds to whole 100-ns ticks half away from zero — 50 adds one tick, -49 none (probed 2026-10-01 against SQL Server 2025).
### `SET DATEFIRST` and the parts that read it

`SET DATEFIRST n` names the weekday the week starts on, 1..7, default 7 (Sunday — the us_english setting a fresh session gets under SqlClient and sqlcmd alike).
Session state on `SimulatedDbConnection.DateFirst`, read back by `@@DATEFIRST` as `tinyint`.
Which units follow it, probed against SQL Server 2025:

- **`DATEPART(weekday | dw, …)`** counts from the named day: `(((int)DayOfWeek + 7 - DATEFIRST) % 7) + 1`, so Sunday reads 1 under the default 7, 7 under 1 and 5 under 3.
- **`DATEPART(week, …)`** moves with it — January 1 is in week 1 and the number advances at each named weekday, so 2026-01-04 (a Sunday) opens week 2 under DATEFIRST 7 and stays in week 1 under DATEFIRST 1.
- **`DATETRUNC(week, …)`** anchors on the named day; a Wednesday truncates to the preceding Sunday under 7, the preceding Monday under 1, and to itself under 3.
- **`DATENAME(weekday | dw, …)`** does **not**: the name is the calendar day's own, so a Friday reads `Friday` under DATEFIRST 5 where `DATEPART` reads 1.
- **`DATEPART(iso_week, …)`**, `DATETRUNC(iso_week, …)` and **`DATEDIFF(week, …)`** are all DATEFIRST-independent; the DATEDIFF boundary stays Saturday-to-Sunday whatever the option says.

The argument accepts a literal or an `int` variable.
Outside 1..7 → **Msg 2742** class 16 state 1 echoing the value (`SET DATEFIRST 8 is out of range.`), with a NULL variable rendered as `0` and a negative literal reaching the same message rather than a syntax error.
A parameter that isn't an `int` — a literal past the int range, or a `bigint` variable — → **Msg 2743** class 16 state 3 (`SET DATEFIRST option requires integer parameter.`).
Scoping matches `XACT_ABORT`: a procedure / trigger / dynamic-SQL body's own `SET` binds for the body and reverts on return, and a body with none inherits the caller's — see [`transactions.md`](transactions.md#set-xact_abort).

### `SET LANGUAGE` and the DATEFIRST it moves

`SET LANGUAGE` resolves an official language name or an alias against the 34 rows a stock instance installs (`Language.All`, captured verbatim from SQL Server 2025 on 2026-08-08 and projected by `sys.syslanguages`).
The name may be written bare, quoted, delimited, or held in a variable; matching is case-insensitive but not accent-insensitive, since real compares against the stored name (`Français` has to carry its cedilla).

What a successful one sets:

- **`@@LANGUAGE`** — the *official* name, never the alias the statement was written with, so `SET LANGUAGE German` reads back `Deutsch`.
- **`@@LANGID`** — the language's `langid` as `smallint`, 0 for the `us_english` default.
- **`@@DATEFIRST`** — the language's own, which is the load-bearing coupling: German / French / most of the set are 1, while us_english / Japanese / Portuguese / Brazilian / both Chinese / Korean / Thai are 7.
- **The date order** — the language's own `SET DATEFORMAT` order moves with it, under the same per-batch precedence as `DATEFIRST` and independently of it; see [`casting.md`](casting.md#set-dateformat).

The DATEFIRST half yields to an **explicit `SET DATEFIRST` in the same batch**, and real scopes that precedence to the batch rather than the session: `SET DATEFIRST 3; SET LANGUAGE German` in one batch stays 3, while the same pair split across two batches ends on German's 1 (both probe-confirmed; the flag is `BatchContext.DateFirstSetExplicitly`).
A `SET DATEFIRST` *after* the language simply wins as the later write.

An unrecognized name is **Msg 2740** class 16 state 1 (`SET LANGUAGE failed because '<n>' is not an official language name or a language alias on this SQL Server.`), and the batch carries on past it.
Inside a `BEGIN TRY` block real swallows the failure outright — nothing raised, no `CATCH` entered, the statement no-ops and the body continues (probe-confirmed, dynamic SQL included) — while an `IF` / `WHILE` / `BEGIN…END` body is not a TRY frame and still raises.

The names follow the language too (probed 2026-10-04 against SQL Server 2025): `DATENAME`'s month and weekday read `sys.syslanguages`' own lists (`März`, `Sonntag`; Japanese months are `01` … `12`), a date string's month name is read in the session language alone (`'1 März 2020'` under Deutsch, where `'1 March 2020'` fails), `FORMAT` without a culture formats in the language's (`Language.CultureName`, `février` under French), and Msg 5703 is worded in the language switched to, sent only outside a procedure, trigger or dynamic batch.
A procedure or dynamic batch's `SET LANGUAGE` reverts when it returns.

**Not modeled yet**: the message language of every other diagnostic — real words its errors and DBCC's Msg 2528 in the session language (`Fehler beim Konvertieren des varchar-Werts "x" in den int-Datentyp.` for Msg 245 under Deutsch), where the simulator's stay English.

**Implicit operand coercion** (date argument, all three functions): string operands route through `DatePartKinds.CoerceDateArgumentImplicit` → `CoerceTo(datetime2(7))`, except that `DATEADD` reads a string as `datetime` (its result type, and the type its Msg 517 names; probed 2026-09-23), and so does `DATEDIFF` beside a number, a binary or a bare `NULL` — `DATEDIFF(ms, 0, '1900-01-01 00:00:00.001')` is 0, rounded to 1/300 s, and a string the legacy grammar reads as out of range is Msg 242 there (probed 2026-09-25); integer operands → `CoerceTo(datetime)` (days-since-1900-01-01).
`ParseDateTime2` also accepts a **bare time-of-day string** (`HH:mm[:ss[.fffffff]]`, anchored to 1900-01-01), so `DATEDIFF(second, '11:15:00', <time>)` / `DATEPART(microsecond, '11:15:00')` coerce like real (a Django DurationField/TimeField pattern) rather than raising Msg 241.
Probe-confirmed against SQL Server 2025: `DATEPART(year, 0) = 1900`, `DATEADD(day, 1, 0) = 1900-01-02`, `DATEDIFF(day, 0, '2024-01-31') = 45320`.
`DATEADD`'s offset (second) arg stays strict-int — string offsets raise Msg 9810 ("Argument data type varchar is invalid for argument 2 of dateadd function") just like real SQL Server.

`DATEDIFF`/`DATEDIFF_BIG` count `datepart`-unit *boundaries crossed*, not elapsed time — `datediff(year, '2023-12-31', '2024-01-01')` = 1.
More permissive than DATEPART/DATEADD: every datepart works against every date/time-family combo.
Only `tzoffset` and `iso_week` are rejected unconditionally → Msg 9806.
`datetimeoffset` operands compare via UTC instant.
Result-width overflow → Msg 535.

Unknown keyword → Msg 155 with the calling function's lowercase name embedded.
NULL on any operand → typed NULL.

## Current-time scalars
Result types: `GETDATE`/`GETUTCDATE`/`CURRENT_TIMESTAMP` → `datetime`; `SYSDATETIME`/`SYSUTCDATETIME` → `datetime2(7)`; `SYSDATETIMEOFFSET` → `datetimeoffset(7)`.
EF emits these from `DateTime.UtcNow`/`Now`/`DateTimeOffset.UtcNow` and `HasDefaultValueSql("getutcdate()")`.

**Per-statement freeze**: two `SYSDATETIME()` calls in one SELECT return identical values; an UPDATE that stamps every row writes the same value; successive SELECTs in one batch DO advance.
Captured once per statement-loop iteration into `BatchContext.CurrentStatement.UtcNow`.
A view or inline-TVF body is inlined into the referencing statement and adopts *its* freeze — which batch a module body reads from is the seam described in [`programmable.md`](programmable.md#body-batches-and-the-per-statement-freeze).

**UTC == Local** (Azure SQL Database default): no local-time conversion; all six functions return the same UTC instant (rounded per type — datetime variants quantize to 1/300s tick).
`SYSDATETIMEOFFSET` reports `+00:00`.
`CURRENT_TIMEZONE()` and `CURRENT_TIMEZONE_ID()` agree: `(UTC) Coordinated Universal Time` and `UTC`, each `nvarchar(256)` in the database's collation, as a Linux server on UTC answers (probed 2026-10-15 against SQL Server 2025).
Apps depending on `GETDATE` ≠ `GETUTCDATE` differing by zone won't behave like on-prem; matches cloud default.

**`CURRENT_TIMESTAMP` is parens-less** — only zero-arg function in the grammar without `()`.
Surfaces as `ReservedKeyword { Keyword: Keyword.Current_Timestamp }`, dispatched directly from `Expression.Parse`'s expression-start switch (NOT via `ResolveBuiltIn`).
`CURRENT_TIMESTAMP()` with parens → Msg 102.

## Variadic string concat: `CONCAT` / `CONCAT_WS`
Both stringify each arg via CAST-to-varchar/nvarchar, **skip NULL args** (don't propagate), and **never return NULL** — all-NULL input → `''`.
Result is `nvarchar` if any arg has a national-string type, else `varchar`; **any MAX-typed arg (`varchar(max)` / `nvarchar(max)` / `text` / `ntext`) widens the result to the MAX form** (`SqlType.NVarcharMax` / `SqlType.VarcharMax`), probe-confirmed against SQL Server 2025, so a concatenation past 32,767 chars streams as PLP over the wire instead of overflowing the bounded length prefix.
**Non-MAX result width** is the **sum of the per-argument widths** (`StringConcat.ArgumentWidth`), capped at 8000 (`varchar`) / 4000 (`nvarchar`) and floored at 1 — not the length-0 container (which described as `varchar(8000)`).
Each argument contributes its string-conversion maximum, probe-confirmed against SQL Server 2025: a string type its declared length; `bit` 1, `tinyint` 4, `smallint` 6, `int` 12, `bigint` 24, `real`/`float` 23, `money`/`smallmoney` 40, `decimal`/`numeric` 41 (fixed, precision-independent), `date`/`time`/`datetime`/`datetimeoffset`/`uniqueidentifier` 40; a **bare untyped `NULL` literal contributes 0** (a typed `CAST(NULL AS int)` contributes its type width — the distinction rides `Expression.IsBareNullLiteral`).
So `CONCAT('a',1,NULL,'b')` → `varchar(14)`, `CONCAT(N'a',1)` → `nvarchar(13)`, and `CONCAT_WS` adds one separator width between each value pair (`CONCAT_WS('-','a','b','c')` → `varchar(5)`).
An argument with **no declared width** contributes none, so there is no sum to take and the whole result falls back to the family container instead — the same fallback `LEFT` / `RIGHT` / `SUBSTRING` / `STUFF` / `REPLICATE` take for an operand they can't bound.
`CONCAT(REPLACE('aaa','a','XY'), 'x')` → `varchar(8000)` and its national counterpart → `nvarchar(4000)`, matching real, whose `REPLACE` result is a container too.
Summing one as zero would project `nvarchar(1)` while the concatenation still produced the whole value, and a ROW length prefix past the COLMETADATA maximum is a protocol error rather than a metadata mismatch; a bound parameter has the width it is declared with (`@a nvarchar(2), @b nvarchar(2)` → `nvarchar(4)`).
Arg-count rules → Msg 189: `CONCAT` requires 2-254 args; `CONCAT_WS` requires 3-254 (separator + ≥2 values).
An `xml` or `sql_variant` argument — `SQL_VARIANT_PROPERTY` and `SERVERPROPERTY` results included — can't become the result's string family, which is Msg 257 naming `varchar` or `nvarchar` while compiling, and an `image` is Msg 206; `QUOTENAME` refuses the first two the same way against `nvarchar` (probed 2026-09-25 against SQL Server 2025).

`CONCAT_WS` quirks: NULL separator silently degrades to empty string (NOT NULL propagation despite docs); NULL values skipped entirely (no double separators); `concat_ws(sep, single_value)` → Msg 189 (refuses no-op stringify).

**EF doesn't emit `CONCAT` from `string.Concat`** — that translates to `[a] + N'-' + [b]` (the `+` operator, NULL-propagating).
CONCAT/CONCAT_WS are reachable from raw SQL (`FromSqlInterpolated` / direct command).

## String `+` operator (concatenation)
**NULL-propagating** under the default `CONCAT_NULL_YIELDS_NULL ON`; under OFF one NULL operand reads as empty, while two still give NULL and `||` ignores the option (probed 2026-09-24).
Result is `nvarchar` when either operand is national-string, else `varchar`; a bare `NULL` beside a string counts as a one-character string of its family, so `'abc' + NULL` is `varchar(4)`.
EF's dominant string-concat path.
`text` / `ntext` / `image` / `varbinary` operands → Msg 402 (the [pair grids](arithmetic.md#type-pair-legality)).

**Bare-NULL divergence**: simulator's untyped `NULL` literal carries `SqlType.Int32`, so `'a' + NULL` and `'a' + cast(NULL as int)` are indistinguishable at runtime.
Both treated as string concat (returning NULL of the result string type); matches real SQL Server on bare NULL but diverges from `cast(NULL as int) + 'a'` (real raises Msg 245).
Bare NULL dominates in practice; typed-null-int is a rare hand-written shape EF never emits.

**Result-type fidelity**: `char(N) + char(M)` → `char(N+M)` (capped at 8000); `nchar` analogous; mixed `char + nchar` → `nchar`.
Variable-length pairs and mixed fixed/variable → length-bearing `varchar(N+M)` / `nvarchar(N+M)` (capped at 8000/4000).
LOB and unspecified-length operands fall back to the unspecified form.
A string operand paired with a **numeric** one in `+` `-` `*` `/` implicitly converts to that numeric type (SQL Server's low string-precedence rule — `decimal - '0.4'` → `10.10`, `'3' * float` → float, result carries the numeric partner's type; `TwoSidedExpression.IntegerArithmetic` + `SqlType.PromoteForArithmetic`). Two exceptions: `bit + string` → Msg 402/8117, and modulo (`%`) against a non-integer numeric → Msg 402 ("incompatible in the modulo operator") even though `+ - * /` coerce. A non-numeric string surfaces its target's conversion error (Msg 8114 / 245 / 235).
Every other string pairing under `- * / %` raises real's own refusal from the [pair grids](arithmetic.md#type-pair-legality) — `varchar - varchar` is Msg 402, `varchar * varchar` Msg 8117.

`REGEXP_LIKE` is **not** modeled as a built-in: SQL Server 2025 ships it as a native *reserved predicate* (`WHERE REGEXP_LIKE(col, pattern)`), while `dbo.REGEXP_LIKE(...)` — the schema-qualified scalar form mssql-django emits for Django `__regex` lookups — exists on real only when mssql-django's regex **CLR assembly** is installed.
That CLR path now works (see [`clr-assemblies.md`](clr-assemblies.md)), so the schema-qualified form resolves once the assembly is registered; the bare native predicate remains unbuilt, and with it the compat-170 keyword reservation that makes real reject the unbracketed `dbo.REGEXP_LIKE(...)`.

## Date-construction scalars: `*FROMPARTS` family + `EOMONTH`
Six builders (`DATE`/`DATETIME`/`DATETIME2`/`DATETIMEOFFSET`/`SMALLDATETIME`/`TIME` + `FROMPARTS`).
Shared shape: NULL on any non-precision arg propagates; non-int operands coerce through CAST; out-of-range → Msg 289 with type-specific State (1=date, 2=time, 3=datetime, 5=datetime2, 6=datetimeoffset).
Variable-precision builders (`datetime2`/`datetimeoffset`/`time`) take the precision as a constant-foldable expression — column refs → Msg 10760; out-of-`[0, 7]` → Msg 1002 at class 16 state 2.
A result the legacy rounding or the offset carries out of range is the builder's own Msg 289 rather than a conversion error: `DATETIMEFROMPARTS(9999, 12, 31, 23, 59, 59, 999)`, `SMALLDATETIMEFROMPARTS(2079, 6, 7, 0, 0)`, a `DATETIMEOFFSETFROMPARTS` whose UTC instant leaves years 1–9999 (probed 2026-10-01 against SQL Server 2025).

Per-builder quirks: `DATETIMEFROMPARTS` ms 999 + h23:m59:s59 rolls to next day (1/300s tick rounding); `DATETIMEOFFSETFROMPARTS` enforces sign-consistency between hour/minute_offset (mixed → Msg 289 St 6) and |offset| ≤ 14:00, and adds the two (`-5, -30` is `-05:30`).
`EOMONTH(start_date [, month_offset])` always returns `date` and silently treats NULL `month_offset` as zero (NULL `start_date` propagates normally).

## `AT TIME ZONE`
Postfix operator; LHS-type-discriminated semantics:
- `datetime2`/`datetime`/`smalldatetime AT TIME ZONE 'X'`: treats LHS wall-clock as already in zone X, attaches X's offset.
  A skipped (spring-forward) wall clock reads with the offset in force before the gap and lands past it; a repeated (fall-back) one reads as the earlier instant, in both hemispheres.
  Where a zone's rules write a change of standard offset as daylight time ending (Altai 2016, Venezuela 2007), a skipped wall clock reads with the new offset and lands *before* the gap, and a repeated one at a negative-delta start reads as standard.
- `datetimeoffset AT TIME ZONE 'X'`: preserves UTC instant; both offset and wall-clock change.

Result is always `datetimeoffset` with LHS fractional precision preserved (`datetime2(N)`/`datetimeoffset(N)` → `datetimeoffset(N)`; legacy `datetime` → `datetimeoffset(3)`, `smalldatetime` → `datetimeoffset(0)`).
`date`/`time` LHS → Msg 8116, as is a zone name that isn't a character string (`text` and `ntext` included), naming argument 2.
Unrecognized zone → Msg 9820.
The zone name is any operand short of a binary operator — a dotted column, a call, a `CASE`, a subquery, a `COLLATE` of one — and a run of `AT TIME ZONE` applies left to right (probed 2026-12-24 against SQL Server 2025).
NULL on either side propagates.
A wall clock naming an instant outside the UTC range is Msg 9813 state 1; a `datetimeoffset` whose local time would leave the range instead clamps to that end of the range at `+00:00` — `'0001-01-01 07:59 +00:00' AT TIME ZONE 'Pacific Standard Time'` is `0001-01-01 00:00 +00:00`, and `'9999-12-31 15:00:00.1234 +00:00'` in Tokyo is `9999-12-31 23:59:59.9999 +00:00` (probed 2026-10-16 against SQL Server 2025).

A zone name must be one of the Windows ids `sys.time_zone_info` lists, in any case and without surrounding spaces; an IANA name (`America/New_York`, `Etc/UTC`) is Msg 9820 as on real (probed 2026-10-01 against SQL Server 2025).

### Windows' rules, not the host's

Offsets come from Windows' own per-year rule set, the one real embeds, which the simulator carries as `WindowsTimeZones.tsv` and evaluates in `WindowsTimeZone` — never `TimeZoneInfo`, so a result is the same on every host, whatever its time-zone database.
A zone's first rule reaches back unchanged and its last reaches forward: `'1800-07-01 12:00' AT TIME ZONE 'Pacific Standard Time'` is `-07:00` (summer time in 1800, no local mean time), `1880` Tokyo is `+09:00`, and year 1 in Sydney has January summer time.
Zones with no IANA counterpart (`Kamchatka`, `Mid-Atlantic`) keep their Windows rules.

The rules were reconstructed black-box from real's answers (probed 2026-10-16 against SQL Server 2025, and again 2026-12-31 against CU11, which added three Canadian zones and moved the rules of six others): every offset change of all zones between 1900 and 2104, found by a six-hourly scan plus a fifteen-minute scan across each year boundary and bisected to the millisecond; local wall clocks at and around each change; and random instants across years 1 to 9999 in both directions.
The evaluation reproduces all of them, including real's year-boundary artefacts, which are why `WindowsTimeZone` compares a transition date by month, day and time of day rather than as an instant:
- A southern zone whose summer ends on the first Thursday of January (`Central Brazilian` before 2005) spends the first hour of a year in daylight time on standard time when the previous year's summer ended on January 1 — `'1904-01-01 03:30 +00:00'` is `1903-12-31 23:30 -04:00`, half an hour later `-03:00` again.
- Several zones blip for an hour at the turn of a year their rules changed (`Altai` at the end of 2013 is `+06:00` for an hour between two `+07:00` years), and Samoa crosses the date line at `2011-12-31 11:00 UTC`, a day and an hour after the IANA history's crossing.
- A constant year the reconstruction writes as all-year daylight time with a negative delta moves its year boundary to the written standard offset; `is_currently_dst` reports such a year as standard time, as real reports those zones.

**Divergence:** forty probed wall clocks resolve differently from real, all in the first or last hours of a year in which a zone's rules changed twice: Samoa's on 2009-12-31 and 2010-01-01, and Volgograd's around the turns of 2019, 2020 and 2021.
The reconstruction found no encoding that reproduces these wall clocks together with real's offsets, so the offsets win; every other probed wall clock and every probed instant match.

**Precedence**: `AT TIME ZONE` binds tighter than `+`.
The zone-name slot parses as a primary expression only — literals, `@variables`, single-segment column refs, or parenthesized full expressions.
Multi-part dotted refs and binary chains in the zone slot aren't modeled; wrap in parens.
`AT`/`TIME`/`ZONE` are contextual keywords (still valid identifiers).

## Char-code scalars: `ASCII` / `UNICODE` / `CHAR` / `NCHAR`
Basic one-arg conversions between a character and its code point.

- **`ASCII(input)`** returns `int`.
  Reads the first character of `input` and returns the first byte of its encoding in the argument collation's ANSI code page.
  NULL → NULL; empty string → NULL.
  Unicode input is encoded first, so `ASCII(N'€')` returns 128 (CP1252's `€`); unrepresentable Unicode (emoji etc.) returns 63 via the encoder's `'?'` replacement fallback.
  The code page is the argument's, not always CP1252 — `ASCII` of a `Turkish_CI_AS` column holding `Ğ` is 208 — and under a DBCS code page the result is the *lead* byte of a two-byte character (`こ` under `Japanese_XJIS_140_CI_AS` → 130).
  Non-string inputs implicitly stringify *before* the first-char read, so `ASCII(65)` is 54 (the byte for `'6'`, the first char of `"65"`), not 65.
**`REPLACE` and `CHARINDEX` search under the collation their arguments resolve to** (`StringScalars.CollationFor` → `Collation.IndexOf`), so an explicit `COLLATE` on *any* argument decides the whole call: `REPLACE(name, 'r. r.', '' COLLATE …_CS_AS)` leaves a differently-cased match alone, which is how an ORM forces a case-sensitive replace on a case-insensitive database.
Every half the collation declares folds — case, accent, kanatype and width — and a match consumes as much of the subject as it ate rather than the needle's own length, so `REPLACE` over a decomposed `café` takes the combining mark with the letter.
`TRANSLATE`, `STRING_SPLIT`'s separator and the `TRIM` family's character set read the same primitive; the whole model, including where the five callers' resume rules differ, is in [`collations.md`](collations.md#the-character-matching-string-scalars-search-under-the-collation-too).

- **`UNICODE(input)`** returns `int`.
  Same input-handling shape as `ASCII`, but reads the .NET `char` directly rather than encoding it, so it is code-page independent.
  Supplementary code points (above U+FFFF, e.g. `N'😀'`) return the high surrogate value (55357 for 😀) under the non-SC default collation, and the full code point (128512) under an `_SC` one.
- **`CHAR(code)`** returns `char(1)` (not `varchar(1)` — probe-confirmed via `sql_variant_property(CHAR(65), 'basetype')`).
  NULL → NULL; out-of-range (negative / > 255) → NULL.
  Non-integer inputs truncate-to-int (`CHAR(65.7)` → `'A'`, `CHAR('65')` → `'A'`).
  `CHAR(0)` is a valid NUL character with `DATALENGTH = 1`, not NULL.
- **`NCHAR(code)`** returns `nchar(1)`.
  NULL / out-of-range (negative, > 65535) → NULL.
  Supplementary code points like `NCHAR(128512)` (😀) return NULL rather than emitting a surrogate pair — non-SC collation behavior.

## Basic string scalars: `LEN` / `LOWER` / `UPPER` / `LTRIM` / `RTRIM` / `REVERSE` / `LEFT` / `RIGHT` / `REPLACE` / `CHARINDEX`
**Implicit operand coercion** is shared across the family via `StringScalars.CoerceToVarchar` (mirrors the `MathScalars` pattern).
Non-string operands — integer, decimal, money, float/real, date-time, uniqueidentifier, varbinary/binary — implicit-cast to `varchar` in the active database's collation before the function runs.
Varbinary/binary route through `SqlValue.CoerceBinaryToStringWithStyle(target, 0)`: each byte reinterpret-through CP1252 (varchar) or UTF-16 LE (nvarchar).
`LEN(0x4142202020) = 2` because the trailing 0x20 bytes are CP1252 spaces and trim like ASCII spaces; `LEN(CAST(0x010203 AS binary(10))) = 10` because binary's zero-padding survives `TrimEnd(' ')`.
**Image stays rejected** (Msg 8116) — real SQL Server rejects too, and `IsCoerceableToVarchar` deliberately excludes the legacy LOB form.
Probe-confirmed against SQL Server 2025: `LOWER(12345) = '12345'`, `LEN(CAST('2024-01-15' AS DATE)) = 10`, `LOWER(CAST('2024-01-15 12:34:56' AS DATETIME)) = 'jan 15 2024 12:34pm'` (legacy datetime default format), `REPLACE(CAST('2024-01-15' AS DATE), '-', '/') = '2024/01/15'`.
Source families outside the coerce-able set (varbinary, xml, spatial, table types) raise Msg 8116 via `InvalidArgumentDataType`.
The projection-schema result type for `LEN` is always `int`; the other functions project as `varchar` of the width the source converts to for non-string sources (see [`arithmetic.md`](arithmetic.md#per-function-widths-stringscalars-helpers)) and preserve the input string type otherwise — except that `UPPER` / `LOWER` / `LTRIM` / `RTRIM` / `TRIM` / `REVERSE` turn a fixed-width `char(n)` / `nchar(n)` into `varchar(n)` / `nvarchar(n)`, which is what lets a trim shed the padding (`DATALENGTH(RTRIM(CAST(N'a' AS nchar(5))))` is 2; probed 2026-09-30 against SQL Server 2025).
`REPLACE` runs the coerce per argument with the matching argument index in the Msg 8116 wording.
`CHARINDEX`'s **haystack** (arg 2) coerces (`CHARINDEX('2', 12345) = 2`); the **needle** (arg 1) and **start** (arg 3) stay strict-int / strict-string respectively, matching real's Msg 8116 rejection.
A **binary needle** searches bytes — a `binary(n)` haystack's padding included, the result `bigint` over a `varbinary(max)` haystack — and a string haystack beside it is Msg 257 (probed 2026-10-02 against SQL Server 2025; EF Core translates `byte[].Contains` to it).
An `image` haystack takes a binary needle too, and a string needle over one is Msg 206 naming `varchar` or `nvarchar` (probed 2026-10-19 against SQL Server 2025).
Its result is `bigint` over a `varchar(max)` / `nvarchar(max)` haystack and `int` otherwise, a `text` / `ntext` haystack or a MAX needle included (probed 2026-10-01 against SQL Server 2025).

**`UPPER` / `LOWER` map by the argument's collation** (`CaseMap`), and none of real's tables is the modern Unicode one .NET's `TextInfo` applies (probed 2026-09-28 against SQL Server 2025, every BMP character under two dozen collations).
There are three, chosen by the collation's version and the same under every suffix, binary included: the unversioned, `_90` and `SQL_` collations share one, `_100` has another and `_140` a third — `UPPER(N'µ')` is `µ` under the default collation and `Μ` under `Japanese_XJIS_140_CI_AS`, and `LOWER(NCHAR(4256))` (Georgian `Ⴀ`) is U+10D0 under the default and U+2D00 under `_100`.
A Turkish collation of any version (`SQL_Latin1_General_CP1254_*` too) and an Azeri `_100` one map the dotted and dotless I the Turkish way (`UPPER(N'i')` is `İ`, `LOWER(N'I')` is `ı`) and differ in nothing else; Lithuanian's special casing isn't there, and a supplementary character never maps, under an `_SC` collation included.
The tables are read off real and embedded as runs, so a new .NET Unicode version can't move them.

## ANSI string-syntax alternatives: `||` / `TRIM([side] chars FROM x)` / 2-arg `LTRIM`/`RTRIM` / `GREATEST` / `LEAST`
Alternate / ANSI forms SQL Server 2025 accepts, each probed against the live reference.

- **`||` concatenation** (`Parser/Expressions/Concatenate.cs`, hooked in `Expression.ParseBinaryContinuation` as two adjacent `|` tokens).
  Distinct from `+`: `||` is *always* concatenation and implicitly converts a non-string operand to string (`'a' || 1` → `'a1'`, whereas `'a' + 1` raises Msg 245).
  Same precedence / left-associativity as `+` (`'a' || 'b' + 'c'` → `'abc'`).
  The result is as wide as its operands together, never a fixed-width string, and MAX when one is; a number or a date counts for what `CONCAT` gives it, `'a' || 1` being `varchar(13)`, and an untyped NULL for one character (probed 2026-12-27).
  NULL yields NULL (default `CONCAT_NULL_YIELDS_NULL ON`); result is `nvarchar` when either operand is a national string, else `varchar`.
  Two binaries join as under `+`.
  Requires otherwise at least one string operand and both operands concat-compatible (numeric except `bit`, money, date/time, uniqueidentifier); two numbers (`1 || 2`), a `binary` beside a string, or a `bit` raise **Msg 402** "incompatible in the concat operator".
- **ANSI `TRIM`** (`Parser/Expressions/Trim.cs`) parses `TRIM([ [LEADING|TRAILING|BOTH] chars FROM ] x)` alongside the legacy `TRIM(x)`.
  The trim characters form a *set*, not a substring: `TRIM('ab' FROM 'abxba')` → `'x'`.
  A side keyword makes `chars FROM` mandatory — `TRIM(LEADING FROM x)` → **Msg 156** near FROM.
  NULL `chars` or source yields NULL; an empty set removes nothing.
- **2-arg `LTRIM(x, chars)` / `RTRIM(x, chars)`** (SQL Server 2022+) strip any of the set's characters from the one side; NULL `chars` yields NULL.
  An `nvarchar` character set makes the result of any of the three `nvarchar` (probed 2026-12-30).
- **Membership in an explicit set is decided by the collation** (`StringScalars.TrimUnderCollation`), so `TRIM(N'e' FROM N'café')` is `caf` under an `_AI` collation and `TRIM(N'E' FROM N'cafe')` is `caf` under a `_CI` one.
  The **1-argument forms are not** — real strips U+0020 there and nothing else, so an ideographic space survives a bare `TRIM` under the very collation whose two-argument `N' '` set removes it (probe-confirmed; `StringScalars.TrimSpaces` is the separate body).
- **`GREATEST` / `LEAST`** (`Parser/Expressions/GreatestLeast.cs`, `isLeast` flag) — horizontal max / min.
  All arguments promote to the single highest-precedence result type, NULLs are skipped, and the result is NULL only when every argument is NULL.
  The promotion is the CASE family's arm unification (`SqlType.PromoteBranches`), so an integer-literal argument sizes by its own digit count against a decimal sibling: `GREATEST(<decimal(9, 2) col>, 1)` stays `decimal(9, 2)` where `GREATEST(<decimal(9, 2) col>, 2147483647)` widens to `decimal(12, 2)`.
  Projection nullability follows the same family — see [`tds-endpoint.md`](tds-endpoint.md).
  `GREATEST(1.5, 2)` → `2` as `numeric`; `GREATEST('a','b',3)` → Msg 245 (the int-promoted set can't parse `'a'`), matching real.

## EF.Functions-driven string scalars: `PATINDEX` / `STUFF` / `QUOTENAME` / `REPLICATE` / `SPACE` / `FORMAT`
Bundle that fills out the raw-SQL string surface that EF's `FromSqlInterpolated` and `DefaultValueSql` workloads commonly reach.
None of these are exposed as `EF.Functions.X` LINQ extensions; coverage targets raw-SQL paths.

**Projected result widths** for the length-deriving members here (`STUFF` / `REPLICATE` / `SPACE`, plus `LEFT` / `RIGHT` / `SUBSTRING`) are const-folded from a literal count/length argument to match SQL Server's exact COLMETADATA width — see the *String / binary width algebra* section of [`arithmetic.md`](arithmetic.md).
The rules below describe the *runtime* value; the width bounds it.

- **`PATINDEX(pattern, subject)`** shares LIKE's matcher via `LikeMatcher` (single source of truth for `%`/`_`/`[...]`), so it reads the **subject's collation** the same way — case, accent, kana and width all decide the match, characters group the way LIKE groups them, and the non-Unicode trailing-space slack applies wherever the match has to reach the subject's end (`PATINDEX('x', 'x  ')` is 1 and `PATINDEX(N'x', N'x  ')` is 0). See [the LIKE / PATINDEX matching model](collations.md#like--patindex-matching).
  Anchoring is decided by leading / trailing `%` in the pattern: a leading `%` strips the start anchor (find-anywhere); a trailing `%` strips the end anchor; without either, the pattern is anchored at both ends and only a full-subject match returns 1.
  Leading and trailing `%` characters are consumed by the anchoring decision rather than becoming segments — that's what makes `PATINDEX('%abc%', 'xabcx')` return 2 (position of `abc`) rather than 1 (the position an empty leading match would report).
  The reported position counts UTF-16 units, codepoints under an `_SC_` collation, matching CHARINDEX's dispatch.
  The subject's rejection is about its **type**, not its value: a bare `NULL` literal has none for the binder to match, so it raises **Msg 8116**, while a subject that carries a string type and happens to hold NULL — a typed `CAST(NULL AS varchar(50))`, a NULL-valued variable, a column — propagates NULL like every other string scalar (probe-confirmed against SQL Server 2025).
A scalar UDF that patindexes its own `varchar` parameter is the shape that meets this: the parameter carries a type, so a NULL argument answers NULL rather than raising.
  A NULL *pattern* returns NULL whatever its type.
  Subject non-string raises Msg 8116; pattern non-string implicitly coerces to the subject's string family.
  The subject takes a `text` / `ntext` document but not an `image`, and the pattern refuses all three — see *Legacy LOB arguments* below.
  Result type is `int` for bounded subjects and `bigint` for `varchar(MAX)` / `nvarchar(MAX)` / legacy LOB family.
  No `ESCAPE` clause (Msg 156 at parse, falls out of the general grammar).
- **`STUFF(input, start, length, replacement)`** uses 1-based `start` ∈ `[1, len(input)]`; out-of-range start, `start > len(input)`, `start == len(input) + 1`, and negative `length` all silently return NULL.
  `length` is clamped to remaining when greater than `len(input) - start + 1`.
  NULL `replacement` deletes the range without inserting.
  Result type promotes input and replacement via the standard string-type promotion (nvarchar wins).
  Non-string `input` / `replacement` implicit-coerce to varchar via `StringScalars.CoerceToVarchar` (probe-confirmed: `STUFF(99, 2, 1, 99) = '999'`).
- **`QUOTENAME(name [, delim])`** returns `nvarchar(258)` **carrying the input argument's collation and coercibility** (like the `UPPER`/`LTRIM` family — the result is not pinned to the neutral `SqlType.NVarchar`).
  This matters when the database collation differs from `Collation.Baseline`: a plain literal carries the database collation while a sysname catalog column carries the baseline at Implicit rank, so `'text' + QUOTENAME(sys-catalog sysname)` (SMO's Object-Explorer Urn) resolves via the Implicit collation instead of raising the Msg 468 two-coercible-defaults conflict a Baseline/coercible-default result would trigger.
  Supported delimiter chars: `[`/`]`, `(`/`)`, `<`/`>`, `{`/`}`, `"`, `'`, `` ` ``. The pair is selected by either side (probe-verified: `QUOTENAME('a)b', '(')` doubles `)` inside the body). Multi-char delimiter argument picks the first char. NULL input, NULL delimiter, unsupported delimiter character, and input > 128 chars all return NULL.
  A non-string argument quotes its implicit `nvarchar` rendering (`QUOTENAME(123)` → `[123]`, a date → `[2024-01-15]`, a `varbinary` → the characters its bytes spell), so `image` — the one type with no implicit conversion to `nvarchar` — is the only rejection, and it raises **Msg 206** rather than Msg 8116.
- **`REPLICATE(input, count)`** preserves the input's string type.
  Result truncates to 8000 bytes for non-MAX `varchar`/`nvarchar`; `varchar(MAX)` / `nvarchar(MAX)` / legacy LOB input bypass the cap.
  MAX detection runs at `Run` time off the runtime input value's type: a MAX-declared column or CAST target decodes to a max-form (length -1) / LOB string type that survives `StringScalars.CoerceToVarchar`, so `Replicate.IsMaxForm` reads it directly — no parse-time resolver needed, which is what lets a FROM-source `varchar(MAX)` column bypass the cap (probe-confirmed: `DATALENGTH(REPLICATE(vmaxcol, 200))` = 20000, and the `nvarchar(MAX)` sibling = 40000, while bounded `varchar(20)` / `nvarchar(20)` columns and plain literals stay capped at 8000 — MAX-ness is a property of the declared type, per Microsoft's docs).
  Non-string `input` implicit-coerces to varchar via `StringScalars.CoerceToVarchar` (probe-confirmed: `REPLICATE(12345, 2) = '1234512345'`).
- **`SPACE(count)`** always returns `varchar` (never nvarchar), truncated to 8000 chars.
  NULL / negative count → NULL.
- **`FORMAT(value, format [, culture])`** returns `nvarchar`.
  Accepted value types: numeric (integer / decimal / float / real / money / smallmoney) and date-time family (date / datetime / smalldatetime / datetime2 / datetimeoffset / time).
  Strings, bit, binary, uniqueidentifier, rowversion → Msg 8116 at runtime.
  NULL value → NULL; a bare NULL format → Msg 8116, while a typed NULL one formats as no format string would; the format and the culture take a string and nothing else, a legacy LOB included (Msg 8116 while compiling).
  A .NET `FormatException` (`'D5'` over a decimal) and a date outside the culture calendar's range (`0001-01-01` under `ar-SA`) answer NULL; unrecognized custom-format tokens are echoed verbatim.
  An exact-numeric value **wider than a .NET `decimal`** lays its digits out directly (`Parser/Expressions/WideNumericFormat.cs`), the standard specifiers and every custom pattern — scientific ones included — at real's full 38-digit width.

### FORMAT's culture data and runtime

SQL Server's `FORMAT` is the .NET Framework's formatter on Windows' NLS culture data, and both halves differ from the .NET-on-ICU the simulator runs on.
Both are modeled, and each was read off `FORMAT`'s own output rather than any Windows file (probed 2026-09-29 against SQL Server 2025).

**The culture data** ships as `Parser/Expressions/FormatCultures.tsv`: 929 culture names — every name .NET's ICU lists plus the Windows-only ones (`zh-CHS`, `ca-ES-valencia`, `sr-Latn-CS`, `qps-ploc`, …) — each with its separators, group sizes, currency / percent / negative patterns and digits, calendar, date and time patterns, AM / PM designators, month and day names (genitive forms included) and era text, plus a currency symbol per region; 206 KB, a row written as its nearest earlier row's differences.
The fields were derived by parsing real's outputs over a battery of 1,122 `FORMAT` calls per culture and re-rendering each candidate through .NET until it reproduced them; `FormatCulture` applies a row over a .NET culture clone once per name and caches it, so a call costs a dictionary read.
A name the table lacks resolves as Windows synthesizes it: the longest known prefix of language, script and region supplies the data, and the region supplies the currency symbol — `de-US` is German with `$`, `fr-QQ` French with `¤`, and a language Windows doesn't know takes the generic data `qq-QQ` gets (`¤`, `%` spaced from the number).
An unknown name therefore matches `en-US` in its number format and nowhere else.
Msg 9818 follows Windows' own name grammar: a two- or three-letter language, an optional script, then nothing, a region followed by any subtags of up to eight characters, or a singleton followed by at least one more (`en-US-POSIX`, `en-u-nu-thai`, `ab-cd-ef-gh` pass; `en-POSIX`, `en-aaa`, `en-A` don't) — and a name Windows knows outright passes whatever its shape.

**The Framework's formatting rules** that differ from .NET's are in `Format.Framework.cs`, each with its probe:
- A `float` rounds to 15 significant digits (a `real` to 7) before any specifier sees it, then half away from zero: `'N2'` of 0.125 is `0.13`, a large value pads with zeros past the fifteenth digit, a value rounding to zero drops its sign, and `'R'` is `G15` unless that doesn't read back.
- A decimal zero keeps one phantom digit its scale positions (`'P'` of a `decimal(5, 0)` zero is `000.00%`), and a custom pattern over a decimal or money value stops at its first quoted literal and copies the rest of the format verbatim (`'0''x''0.00'` of 123.456 is `12x0.00`).
- Integers keep their width (`'X'` of `CAST(-1234567 AS int)` is `FFED2979`), and `'R'` is refused for everything but the floating-point types.
- A `date` formats as a midnight `DateTime`, a `datetime` rounds its 1/300-second ticks to the millisecond as `SqlDateTime` does, `'U'` of a culture on a non-Gregorian calendar switches to that culture's Gregorian pattern, month names and — for the Persian- and Pashto-family cultures (`ckb-IR`, `lrc`, `lrc-IR`, `mzn`, `mzn-IR`, `ps`, `ps-AF`, and what inherits them), whose Gregorian day names are their own (`ps` writes `يونۍ` for Sunday, `lrc` and `mzn` `Sun`) — day names, read off `'U'` over twelve months and seven weekdays (probed 2026-09-29 against SQL Server 2025; all 929 names match on two dates), and a `time`'s `'g'` writes the culture's decimal separator.

Measured over all 929 names: the battery the data was derived from went from 74.30% of cells matching real to 99.99%, and a held-out battery of 547 other calls (other values, types and patterns) from 66.87% to 99.99%.

#### Divergences

- A `float` beyond 10^38 in magnitude, or one with digits below 10^-38, formats through .NET's own rounding.

## Argument counts

A built-in's argument count is checked by one table, `BuiltInArity`, before the function's own parser reads a single argument, so a wrong count raises real's class-15 refusal rather than the Msg 102 a positional parser would meet at the stray comma or parenthesis.
The table is real's own behavior read off a sweep of every built-in over zero to four arguments (probed 2026-09-26 against SQL Server 2025), and a new built-in gets its refusal by adding its row.
What the sweep found that a simpler rule would miss:
- The count is refused while parsing, so it outranks every bind error in the statement and fires in a dead `IF` branch.
- The list's own syntax error still comes first — an empty argument, an aggregate's `DISTINCT`, a top-level `FROM` — and the counter steps aside for those.
  The grammar's errors the counter raises itself (probed 2026-10-16 against SQL Server 2025): a comma where an argument belongs is Msg 102 near it, one closing the list Msg 102 near the `)`, and two operands with no comma between them (`ISNULL(1 'x')`) Msg 102 near the second.
  A first argument written `expr AS type`, the `CAST` shape, is Msg 156 near `AS` in capitals at state 10 when it closes the list, Msg 195 state 10 naming an aggregate as written, Msg 102 near a comma after it, and Msg 102 near anything but a type name after the `AS`; `LEFT` and `RIGHT`, keywords with a grammar of their own, refuse the `AS` itself, as every built-in does after a later argument.
- Too few and too many can be refused by different messages (`TRIM`, `OBJECT_DEFINITION`), and the state varies by function and side (`JSON_VALUE`'s 2 and 3).
- A few built-ins refuse an empty list as a syntax error instead (`LEFT()`, `RIGHT()`).
- A built-in with an argument grammar of its own — `CAST` / `PARSE`'s `AS`, `JSON_OBJECT` / `JSON_OBJECTAGG`'s key-value pairs, a datepart — has no row, since a comma count doesn't describe its call.
- A window or ordered-set function is judged by the clauses after its list too (`CheckWindowClauses`), and whether a missing `OVER` or a wrong count is reported first depends on the family: a ranking function's missing `OVER` outranks its count, `LAG` / `LEAD`'s count outranks their `OVER`.

### Divergences

- `JSON_QUERY` with four arguments raises state 2 on real and state 3 here, as with three.
- A `JSON_VALUE` whose `RETURNING` clause is followed by a third argument is Msg 102 near `returning` here; real names the comma.

## An argument's type against the parameter's

A built-in's argument converts to the type its parameter is declared as the way an assignment does, so which types may reach it is the Assign grid's (`SqlType.PairRules.cs`), checked while compiling through `AssignmentRules.ArgumentType` — a typed `NULL` and an empty table's column raise too (probed 2026-09-25 against SQL Server 2025).
The math family's value is declared `float` (whatever type the result keeps), a count or code point `int` (`CHAR`, `NCHAR`, `SPACE`, `REPLICATE`, `LEFT`, `RIGHT`, `EOMONTH`'s offset), and the date of `YEAR` / `MONTH` / `DAY` / `DATEPART` / `DATENAME` / `DATEADD` / `DATEDIFF` `datetime`.
The metadata functions follow the same rule: an object / schema / database / user / type / column id is `int` (`FILEGROUP_NAME`'s `smallint`), a name `nvarchar`, an `OBJECTPROPERTY` / `SERVERPROPERTY` / `SESSIONPROPERTY` / `CONNECTIONPROPERTY` property name `varchar`, and `SUSER_SNAME`'s sid `varbinary`.
So do the `*FROMPARTS` parts (`int`), the `SWITCHOFFSET` / `TODATETIMEOFFSET` offset (`smallint`, a string passing) and `TEXTVALID`'s pointer (`varbinary`), and every one is judged while compiling, ahead of a `*FROMPARTS` scale's own refusal (probed 2026-09-26 against SQL Server 2025).
A date, a binary, xml or a `uniqueidentifier` meeting `float` is Msg 206; a `sql_variant` is Msg 257, or Msg 260 when it is a column of the query.
The date functions then read every accepted number and a binary as `datetime`, not only an integer: `DAY(1.5)` is 2 and `DATEADD(day, 1, 0x01)` is 1900-01-02.
A position / length / count slot is narrower than an `int` conversion (`ScalarArguments.RequireNumericSlot`): SUBSTRING / STUFF / CHARINDEX positions take an integer or a decimal, STR's length and decimals and the bit functions' positions an integer only, and ROUND's length and function and DATEADD's number any number, while a `bit`, a string, a binary or a date is Msg 8116 in every one of them.
Every argument binds before a function applies its own slot rules, so an error inside a later argument outranks a slot refusal of an earlier one — `DATEADD(day, CAST(1e0 AS bit), CAST(1.5 AS uniqueidentifier))` is the CAST's Msg 529 — and DATEADD evaluates its number before its date.
A bare `NULL` takes no part in CHOOSE's, LEAST's or GREATEST's type (`CHOOSE(2, NULL, 'x')` is `x`), DATEADD refuses one as its number with Msg 8116, UNICODE reads a binary as the UTF-16 an `nvarchar` would hold, and Msg 9810 names a datepart by its own name whatever abbreviation was written (`w` included, as weekday) — all probed 2026-09-25 against SQL Server 2025.
`DATETRUNC`, `DATE_BUCKET` and `EOMONTH` are the exception: they take a date (a string too, save `DATE_BUCKET`; not a `time` for `EOMONTH`) and nothing else, so a number is Msg 8116 rather than a conversion.

## Integer arguments outside the parameter's range

An integer argument — a length, position, count, index, code point, object / database / index id, month offset, SRID — is narrowed to the type its parameter is declared as, and one that doesn't fit raises SQL Server's own conversion error rather than leaking .NET's narrowing exception.
`ScalarArguments.CoerceToInt` / `CoerceToSmallInt` is the single narrowing seam (`StringScalars.CoerceLengthArgument` delegates to it), and it routes an overflow through `SimulatedSqlException.TryConversionOverflow` — the same chooser CAST, column assignment and ALTER COLUMN use, so the **source** type picks the error family and the **target** picks the state:

| Argument's source type | Error |
| --- | --- |
| `bigint` / `numeric` | **Msg 8115** state 2, `Arithmetic overflow error converting expression to data type <target>.` |
| `int` narrowing to a `smallint` parameter | **Msg 220** state 1, `Arithmetic overflow error for data type smallint, value = 40000.` |
| `float` / `real` | **Msg 232**, `Arithmetic overflow error for type <target>, value = …` (state 3 for int, 2 for smallint) |
| `money` (int target) | **Msg 237**, `There is insufficient result space to convert a money value to int.` |
| `varchar` holding an out-of-range number | **Msg 248**, `The conversion of the varchar value '3000000000' overflowed an int column.` |

Nearly every parameter is declared `int`.
The `smallint` exceptions are `FILEGROUP_NAME`'s filegroup id, `INDEXKEY_PROPERTY`'s key ordinal (its object and index ids stay int), and the minute offset `SWITCHOFFSET` / `TODATETIMEOFFSET` take — each names `smallint` in its overflow.

Probe-confirmed 2026-07-31 across: the string scalars (SUBSTRING, CHARINDEX, STUFF, REPLICATE, SPACE, CHOOSE, CHAR, NCHAR, PARSENAME, STR, LEFT, RIGHT); the catalog-id scalars (COL_NAME, COLUMNPROPERTY, OBJECT_NAME, OBJECT_SCHEMA_NAME, OBJECT_DEFINITION, OBJECTPROPERTY, OBJECTPROPERTYEX, SCHEMA_NAME, DB_NAME, TYPE_NAME, FILE_NAME, FILEGROUP_NAME, USER_NAME, INDEX_COL, INDEXPROPERTY, INDEXKEY_PROPERTY, STATS_DATE, `fn_virtualfilestats`); the date scalars (EOMONTH, DATE_BUCKET, the `*FROMPARTS` family, SWITCHOFFSET, TODATETIMEOFFSET); CONVERT's style argument; the spatial index / SRID arguments (`STPointN`, `geometry::Point`, `SET @g.STSrid`); and `fn_varbintohexsubstring`'s offset and length.

Three sites answer differently, each probe-confirmed (and STR refuses a `numeric` length outright — see the slot rule above):

- **The bit-manipulation family never narrows at all** — see [Bit manipulation](#bit-manipulation-argument-rules) below.
- **A system procedure's parameter** reports **Msg 8114** state 5 naming both families (`Error converting data type numeric to int.` for a bare literal, `… bigint to int.` for a `CAST(… AS bigint)`) rather than the arithmetic-overflow family, via `ScalarArguments.CoerceProcedureParameter`.
  Confirmed for `sp_getapplock`'s `@LockTimeout` (int), `sp_columns_100`'s `@ODBCVer` (int), and `sp_datatype_info_100`'s `@data_type` (int) / `@ODBCVer` (**tinyint**, which its message names).
- **A cursor `FETCH ABSOLUTE` / `RELATIVE` offset *literal*** past int range is a grammar-level failure, **Msg 1080** class 15 (`The integer value 3000000000 is out of range.`); the same value through a *variable* is accepted and simply positions past the end.

## Gated argument slots

Four argument slots refuse a wrong type outright instead of converting it, reporting **Msg 8116** naming the offending family, the 1-based argument index and the lowercase function name (`Argument data type numeric is invalid for argument 1 of columnproperty function.`):

- `COLUMNPROPERTY` / `INDEXPROPERTY` / `INDEXKEY_PROPERTY`'s **first** argument (the object id).
- `CONVERT` / `TRY_CONVERT`'s **third** argument (the style).

Only the four signed / unsigned integer families pass — `int`, `bigint`, `smallint`, `tinyint`.
`bit`, the exact numerics, `float` / `real`, money, the string families and the date families all raise.
An in-family value past the parameter's range still takes the ordinary conversion surface instead (Msg 8115), so `CONVERT(varchar(30), GETDATE(), CAST(3000000000 AS bigint))` overflows where the bare literal `3000000000` — typed `numeric(10, 0)` per [`arithmetic.md`](arithmetic.md#integer-literals-past-ints-range-type-numericdigit_count-0) — is type-rejected.

The gate is a compile-time one on real, so it precedes the NULL short-circuit: a *typed* NULL raises (`COLUMNPROPERTY(CAST(NULL AS float), …)` → Msg 8116) where the bare `NULL` keyword returns NULL.
A decimal-family argument is spelled `numeric` or `decimal` following the same numeric-vs-decimal naming a projected column uses, read off the argument expression's `ResultReportsNumeric`.
`ScalarArguments.RequireIntegerArgument` is the shared implementation; probe-confirmed 2026-08-01 across all four slots.

The sibling id scalars carry **no** such gate — `OBJECT_NAME`, `COL_NAME`, `OBJECTPROPERTY`, `TYPE_NAME`, `SCHEMA_NAME`, `DB_NAME`, `FILE_NAME`, `FILEGROUP_NAME`, `INDEX_COL`, `STATS_DATE` and the string scalars' position arguments all convert, so a wrong-family or out-of-range argument reaches the ordinary Msg 8115 / 232 / 237 / 220 outcomes above.
The bit-manipulation family gates its own arguments under a separate rule — see [Bit manipulation](#bit-manipulation-argument-rules).

### Divergences

- **Argument evaluation order.**
- **A system procedure's Msg 8114 spells a decimal source `numeric`.**
  Real spells it `numeric` for a literal argument and `decimal` for a declared-`decimal` variable; the simulator's `SqlValue` carries no such name by the time it reaches the parameter boundary, so it takes the literal spelling — exact for every argument the EXEC literal grammar admits, and the same deferred column/variable-source-name boundary [`arithmetic.md`](arithmetic.md#numeric-vs-decimal-reported-type-name) records.

## Bit manipulation argument rules

`GET_BIT` / `SET_BIT` / `LEFT_SHIFT` / `RIGHT_SHIFT` take their position / distance / value argument as a **`bigint`** and never narrow it, so an out-of-`int`-range argument is an ordinary out-of-range outcome rather than a conversion overflow (probe-confirmed 2026-07-31):

- The argument must already be an integer type; decimal, float, money, string, binary and a bare `NULL` all raise **Msg 8116** naming the type, argument index and function (`Argument data type decimal is invalid for argument 2 of get_bit function.`).
  `bit` is rejected everywhere except `SET_BIT`'s third argument, which alone admits it.
- Any other NULL argument, a column's or a variable's, answers NULL whatever the others are, a position out of range included (probed 2026-12-30 against SQL Server 2025).
- A position outside `[0, bit-width - 1]` raises **Msg 9838** — `Parameter 2 in function 'get_bit' is out of range 0 to 31.` — at state **0** for `get_bit` over an integer, **1** over a binary value and **2** for `set_bit` (probed 2026-10-21 against SQL Server 2025).
  The width follows the *first* operand's type (0 to 7 for `tinyint`, 0 to 63 for `bigint`).
- `SET_BIT`'s third argument must be exactly 0 or 1; anything else, at any magnitude, raises **Msg 9839** at state 0 (`Parameter 3 in function 'set_bit' must be 0 or 1.`).
- The shifts have **no range check**: a negative distance shifts the opposite way (`LEFT_SHIFT(255, -4)` = 15, `RIGHT_SHIFT(255, -4)` = 4080, and the `<<` / `>>` operators match), and any magnitude at or past the operand's bit width — including one beyond `int` range — zeroes the result whichever way it points.

Divergence: real distinguishes the bare `NULL` keyword (Msg 8116) from a NULL-valued *typed* argument (result NULL).
The simulator resolves both to the same placeholder-typed value, so every NULL argument takes the Msg 8116 path its first operand always has.

## Legacy LOB arguments

No string function accepts `text`, `ntext` or `image` as the operand it **transforms**: real raises **Msg 8116** naming the type, the 1-based argument position and the function, and so does the simulator.
Probe-confirmed 2026-07-31 across LEN / LEFT / RIGHT / UPPER / LOWER / LTRIM / RTRIM / TRIM / REVERSE / REPLACE / STUFF / REPLICATE / CHARINDEX / PATINDEX / ASCII / UNICODE / SOUNDEX / DIFFERENCE / TRANSLATE / STRING_ESCAPE / STRING_AGG / FORMAT.
Every argument position of a multi-argument member is covered — REPLACE and TRANSLATE reject one in all three of theirs, STUFF in its 1st and 4th, LTRIM / RTRIM in the 2nd (the character set), STRING_AGG in both.

Three members deviate, each probe-confirmed:

- **TRIM** numbers its arguments in written order, so the source is argument 1 in the bare `TRIM(x)` form and argument 2 once a `chars FROM` prefix claims the first slot.
  Written order also decides which of two offending arguments is named — `TRIM(<ntext> FROM <text>)` reports argument 1 — so the character set is gated ahead of the source rather than where it's consumed.
  Its function word is also the only capitalized one real emits — `of Trim function.` beside `of len function.`.
- **DIFFERENCE** takes a `text` argument: it converts implicitly to `varchar` and evaluates, while `ntext` and `image` raise.
  Its own SOUNDEX refuses all three.
- **QUOTENAME** quotes the `nvarchar` rendering of whatever it is given, so `text` / `ntext` and every non-string family quote normally; only `image`, which has no implicit conversion to `nvarchar`, fails — and with **Msg 206** (`Operand type clash: image is incompatible with nvarchar`) rather than the family's Msg 8116.

An argument that is **read** rather than transformed accepts a LOB, which is how a legacy `text` column is meant to be consumed — CHARINDEX's haystack, PATINDEX's subject and SUBSTRING's source all take one (SUBSTRING's admits `image` too and slices bytes — see [`legacy-lob.md`](legacy-lob.md#binary-substring)), as do CONCAT / CONCAT_WS / COALESCE / ISNULL and DATALENGTH.
`StringScalars.CoerceToVarchar`'s `allowLegacyLob` flag marks the coercing sites; `StringScalars.RejectLegacyLob` is the standalone gate for the members that read their argument directly.

The gate is a **compile-time** one, as it is on real: each member's `GetSqlType` resolves the argument's static type through `StringScalars.BindArgument` (or `BindCoercedArgument` for the members whose runtime path goes through `CoerceToVarchar`), which applies the identical `RejectLegacyLobType` / `RejectLegacyLobInCoercion` body the per-value gate calls — so the two phases can't drift, and an **empty** rowset, a never-taken branch, and a module body at CREATE all raise where real raises.
Probe-confirmed on SQL Server 2025: `SELECT LEN(nt) FROM t` fails on an empty table, `WHERE 1 = 0` doesn't rescue it, `WHERE LEN(nt) > 1` fails with the function nowhere in the projection, and `CREATE PROCEDURE` / `CREATE VIEW` / `CREATE FUNCTION` over such a body is refused.
Binding the argument is also what carries an unknown column's Msg 207 out of a predicate — see [`collations.md`](collations.md#compile-time-binding) for the drive sites.

`xml` and `sql_variant` are refused the same way by every string scalar, through the same two gates, save that an argument taking a legacy LOB converts them to `varchar` and so raises that conversion's Msg 257 (probed 2026-09-25 against SQL Server 2025).
The members that read text without converting anything to reach it — SUBSTRING's source, PATINDEX's subject, TRIM, CHARINDEX's needle, STRING_ESCAPE, ISJSON, JSON_VALUE and COMPRESS — go further through `StringScalars.RequireStringArgument`: a number, a date or a `uniqueidentifier` is Msg 8116 too, naming a literal decimal `numeric` as real does.

The types are column-only besides: a local variable declared `text` / `ntext` / `image` raises **Msg 2739** (`The text, ntext, and image data types are invalid for local variables.`), so a string function only ever sees one through a column or a CAST.
The variable is declared all the same, so a later reference to it adds no Msg 137 — an initializer or a sibling declarator included (probed 2026-10-02 against SQL Server 2025).

This is the *argument* rule; the slots these types can't reach at all — sorting, grouping, DISTINCT, the deduping set operators, the aggregates and comparison — are tabulated in [`legacy-lob.md`](legacy-lob.md#where-the-types-cant-go).

### Divergences


## Type-check / random scalars: `ISNUMERIC` / `ISDATE` / `RAND` / `CRYPT_GEN_RANDOM`
- **`ISNUMERIC(expression)`** returns `int` (1 / 0); NULL → 0 (not NULL).
  Text is read in its code page, so `N'２'` is numeric under Latin1, and by one of two conversions (`IsNumeric.LooksNumeric`): a plain number, a sign, digits with a point and an exponent, is one if `float` takes it, and anything else if `money` does.
  So `'$'`, `','`, `'- 5'` and a tab alone are numeric, and `'1.2.3'`, `'1e400'`, a number with a tab after it and spaces alone aren't (50,000 strings of up to four characters and every character beside a digit compared, 2026-12-31 against SQL Server 2025).
  Every number returns 1, a `bit` included (probed 2026-09-25 against SQL Server 2025).
  `ISNUMERIC` and `ISDATE` refuse the legacy LOBs, `xml`, `sql_variant` and the post-2008 date and time types with Msg 8116 while compiling, and answer 0 for the other types they can't read.
  Anything that doesn't fully consume after trimming whitespace returns 0.
- **`ISDATE(expression)`** returns `int` (1 / 0) and validates against the legacy `datetime` range (1753-9999).
  Empty or all-space string short-circuits to 0 (the shared `TryParseLegacyDateTime` treats `""` as datetime base-date for CAST support, but ISDATE specifically rejects), and so does a time the datetime rounding carries past 9999-12-31 (`'9999-12-31 23:59:59.999'`; probed 2026-10-01).
  Modern `date` / `time` / `datetimeoffset` raise Msg 8116 — ISDATE intentionally lives in the legacy datetime domain.
  Integer input is implicitly stringified and re-parsed (so `ISDATE(20260512)` = 1 via `'20260512'` matching `yyyyMMdd`; `ISDATE(1)` = 0 because `'1'` parses to year 1 < 1753).
  Float / decimal / non-integer-non-string types always return 0.
- **`RAND([seed])`** returns `float`.
  The defining behavior is the **runtime-constant** rule: a call site that reads no row — `RAND()`, or a literal or variable seed — produces ONE value reused across every row of the query, and distinct call sites in the same projection each get their own.
  The freeze lives in the executing statement's frame (`StatementContext.StatementScopedValues`), so a plan-cached statement draws afresh per execution.
  A seed that reads the row reseeds per row instead: `RAND(b)` over `b` = 1, 2, 3 answers `RAND(1)`, `RAND(2)`, `RAND(3)` (probed 2026-09-28 against SQL Server 2025).
  The generator is real's own (`RandGenerator` documents the reverse-engineered algorithm), so a seeded call answers real's value — a seed whose magnitude reaches 2147483563 included, which restarts it as `RAND(0)` does.
  NULL seed → NULL output.
- **`CRYPT_GEN_RANDOM(length [, seed])`** draws fresh bytes per row as `varbinary(8000)`, unlike `RAND`'s per-site constant.
  It takes only an `int` length and a `varbinary` seed, stricter than the shared integer-argument seam (`tinyint` is Msg 8116 too), and a non-empty seed shorter than the length answers NULL as an out-of-range length does (probed 2026-09-26 against SQL Server 2025).
  The seed takes no part in the draw; real's values are cryptographically random either way.

## SQL Server 2025 string additions: 2-arg `SUBSTRING` / `UNISTR` / `BASE64_ENCODE` / `BASE64_DECODE`

Probed 2026-09-26 against SQL Server 2025; none is gated on the compatibility level.
- **`SUBSTRING(x, start)`** reads from `start` to the end, keeping the input's type and width as the three-argument form does without a constant length; a start at or below 1 reads the whole string.
- **`UNISTR(x [, escape])`** replaces `\XXXX` (a UTF-16 code unit — a lone surrogate passes through), `\+XXXXXX` (a code point) and a doubled escape character, in the input's own family: a char-family input needs a UTF-8 collation (Msg 9844 otherwise) and stays `varchar`.
  The escape character must be one printable ASCII character (Msg 9843) and not `+`, a quote, a space or a hexit (Msg 9842, which SqlClient reads at state 0); a malformed sequence is Msg 9841 — state 1 for one too short, 2 for one holding a non-hex digit, 3 when the escape character ends the input — and a code point past U+10FFFF still becomes a pair by the surrogate arithmetic, its high half wrapping at sixteen bits (probed 2026-10-21 against SQL Server 2025).
- **`BASE64_ENCODE(varbinary [, url_safe])`** gives the padded standard alphabet, or with a non-zero `url_safe` the `-` / `_` alphabet unpadded, as `varchar(8000)` (`varchar(max)` over a MAX input); **`BASE64_DECODE(varchar)`** reads either alphabet with or without padding as `varbinary(8000)` / `varbinary(max)`, skipping whitespace, and text that isn't Base64 is Msg 9803 with a state per fault (probed 2026-09-26 against SQL Server 2025).
  A NULL `url_safe` means the standard alphabet, and the flag takes an integer or a bit alone.
  Each refuses the other's operand family with Msg 8116.

## SOUNDEX-family + STR + TRANSLATE + STRING_ESCAPE

- **`SOUNDEX(s)`** (`Parser/Expressions/SoundexStrAdditions.cs`) — returns a 4-character SOUNDEX code typed `varchar(5)` whatever the argument (probed 2026-10-01) under the standard algorithm (first letter uppercased, then the consonant-digit map B/F/P/V=1, C/G/J/K/Q/S/X/Z=2, D/T=3, L=4, M/N=5, R=6, vowels/H/W skipped, runs of identical-code letters collapsed, one a vowel or a small `h` or `w` separates counting twice and one a capital `H` or `W` does once: `Ashcraft` is `A226` and `ASHCRAFT` `A261`, probed 2026-12-30, padded with `0` or truncated to length 4).
  A string whose first character isn't a letter is `0000` — a leading space included (probed 2026-09-25 against SQL Server 2025) — and the letters are the plain ones and Latin-1's accented ones, so `Š` isn't one.
  Empty input → `'0000'`.
  NULL → NULL.
- **`DIFFERENCE(s1, s2)`** — scores 0–4 how alike the two strings sound, `int`, NULL on either side → NULL; the rule is on `Difference.Score`, matched against some 87,000 pairs probed 2026-10-17 against SQL Server 2025.
  It is not a comparison of the two `SOUNDEX` results: real codes each string as SOUNDEX does but without letting the first letter's code absorb the run after it (`cc` is `C200` there, `C000` to SOUNDEX) and with a capital `H` or `W` separating a run too, and scores asymmetrically, reading the first code's digits as a needle in the second's — so `'xc'` and `'x'` score 1 and 0 against `'abcd'`, and `DIFFERENCE('x', '1')` is 0 where `DIFFERENCE('1', 'x')` is 3.
  The digit-by-digit count is the odd part: each search starts where the earlier hits' positions add up to, and a digit just missed is sought again from the start.
  Unlike SOUNDEX it accepts a `text` argument (implicitly converted to `varchar`) while refusing `ntext` / `image` — see *Legacy LOB arguments* above.
- **`EDIT_DISTANCE(a, b [, maximum])`**, **`EDIT_DISTANCE_SIMILARITY(a, b)`**, **`JARO_WINKLER_DISTANCE(a, b)`** and **`JARO_WINKLER_SIMILARITY(a, b)`** (`FuzzyStringMatch`), generally available from SQL Server 2025 CU11 and probed there 2026-12-31.
  They count the letters of the arguments' collation (`Collation.ElementsOf`), so under a Windows name `ß` is two, a Czech `ch` one, a letter in another case the same where the name ignores case, and the spaces at the end none; under a binary one a UTF-16 unit is a letter.
  The edit distance takes a swap of neighbors for one edit and edits no part twice, and a result past `maximum` is `maximum` + 1, a negative one being none.
  Jaro-Winkler is the usual one, a tenth for each of up to four letters in common at the start whatever the score, but that a letter has moved where its own partner isn't the next matched one, though both are the same letter.
  Both strings are `varchar` or both `nvarchar`, no `max`, and a `SQL_` collation, the default one among them, is Msg 9847 as a row without a NULL is read.
  20,000 random pairs under six collations answer as real's.
- **`STR(float [, length [, decimals]])`** — right-aligned fixed-width numeric-to-string.
  Defaults: length 10, decimals 0.
  Overflow (formatted value exceeds `length`) returns a string of `*` characters of length `length`.
  The decimals shrink to fit the width *before* rounding, and rounding reads the double's exact value cut to 17 significant digits — rounded up only past a half, so an exact tie goes down — so `STR(99.99, 4, 1)` overflows, `STR(2.675, 5, 2)` is `2.67` and `STR(1234567890123456.75, 30, 1)` ends `.7` — the full rule set is on `Str.Format` (probed 2026-09-23 and 2026-10-01).
  NULL → NULL, as are a length outside 1..8000 and negative decimals.
  Projects `varchar(length)` — a constant `length` (default 10, a negated literal included) clamped to 1..8000, else the `varchar(8000)` container (probe-confirmed against SQL Server 2025: `STR(3.14159, 6, 2)` → `varchar(6)`, `STR(x, 0)` → `varchar(1)` though it answers NULL, a variable length → `varchar(8000)`).
- **`TRANSLATE(input, chars, translations)`** (`Parser/Expressions/StringScalarAdditions.cs`) — character-by-character substitution.
  The input is walked one code unit at a time and each character looked up in `chars` under the collation the three arguments resolve to (`Collation.IndexOfElement`), with the substitution taken from the **position** the lookup reports — so a combining mark is its own character, and `TRANSLATE(N'café', N'e', N'Z')` is `cafZ` under an `_AI` collation and unchanged under an `_AS` one.
  The `chars` and `translations` arguments must have equal length; mismatch raises Msg 9819 via a dedicated `TranslateUnequalChars` factory.
  The input converts from any type, where the two character lists must be strings (Msg 8116).
  The result is `varchar(8000)`, or `nvarchar(4000)` when any argument is Unicode, and MAX only when the input is — `REPLACE` follows the same Unicode rule (probed 2026-09-25 against SQL Server 2025).
  NULL on any operand → NULL.
- **`STRING_ESCAPE(text, 'json')`** — JSON-string escape pass on `text` (escapes `"` `\` `\b` `\f` `\n` `\r` `\t`, `/`, control chars as `\uXXXX`).
  The type is `json` in any case; another string is Msg 13622 and a non-string or bare NULL Msg 8116 (probed 2026-09-26 against SQL Server 2025).
  NULL `text` → NULL.
  Result `nvarchar(max)` (`SqlType.NVarcharMax`, probe-confirmed against SQL Server 2025) — escaping can more than double the input, so the result must stream as PLP.

## CHOOSE / IIF

- **`CHOOSE(index, val1, val2, ...)`** (`Parser/Expressions/Choose.cs`) — 1-based index into the trailing value list.
  Out-of-range (negative / zero / above the value count) → NULL.
  NULL `index` → NULL.
  Result type is the CASE arms' unification over the value list (`Expression.PromoteValueArms`), so an integer literal sizes by its digit count against a decimal sibling: `CHOOSE(1, 1, 2.5)` is `numeric(2, 1)` (probed 2026-10-01).
  Sibling of `IIF`; both translate two-branch / multi-branch conditionals.

## Bit manipulation: `BIT_COUNT` / `GET_BIT` / `SET_BIT` / `LEFT_SHIFT` / `RIGHT_SHIFT`

Five scalars sharing one dispatch file (`Parser/Expressions/BitManipulation.cs`).
All operate on `tinyint` / `smallint` / `int` / `bigint` input (bit-width 8 / 16 / 32 / 64) or a `binary` / `varbinary`, read as one big-endian integer as wide as the value (bit 0 the last byte's low bit), and either preserve the input type — a binary's width included — or return a fixed scalar (probed 2026-09-26 against SQL Server 2025).
Bit positions are 0-based from the LSB.
Out-of-range bit position raises **Msg 9838** (`BitFunctionPositionOutOfRange` factory).
Non-integer input raises **Msg 8116** (`ArgumentDataTypeInvalidForBitFunction`).

- **`BIT_COUNT(num)`** — popcount, returns `bigint`.
- **`GET_BIT(num, index)`** — returns `bit` (0 / 1).
- **`SET_BIT(num, index [, value])`** — returns the input type with the bit at `index` set to `value` (defaults to 1).
  NULL on `num` / `index` → NULL.
- **`LEFT_SHIFT(num, n)`** — arithmetic left shift; high bits truncated when they overflow the input bit-width.
- **`RIGHT_SHIFT(num, n)`** — **logical** right shift (high bits zero-filled, probe-confirmed against SQL Server 2025 — diverges from C#'s `>>` on signed types which is arithmetic).
  Result type preserves input.

### `<<` / `>>` shift operators

The `<<` / `>>` binary operators desugar to the same `BitShift` class as `LEFT_SHIFT` / `RIGHT_SHIFT` — probe-confirmed that operator and function are byte-identical (`5 << 1` = `LEFT_SHIFT(5, 1)` = 10; `0x05 << 1` = `0x0A`; `5 << -1` = 2 reverses direction; binary operand → varbinary).
Tokenized as two adjacent `<` / `>` operators (the tokenizer emits single-char operators), the shift is recognized in `Expression.ParseBinaryContinuation` via a doubled-adjacent peek (`IsAdjacentDoubledOperator`), mirroring the `||`-concat detection — a lone `<` / `>` stays a comparison for the boolean layer.
**Precedence sits at the `+ - & | ^` level** (below `* / %`), left-associative: `2 * 3 << 1` = 12, `4 | 1 << 2` = 20, `5 << 1 + 1` = 11 (all probe-confirmed).
The shared `BitShift` class takes integer and binary operands and a negative distance.

## `HASHBYTES(algorithm, input)`

Cryptographic hash → `varbinary(8000)` (`Parser/Expressions/HashBytes.cs`), backed by the .NET BCL.
Probe-confirmed against SQL Server 2025:

- **Accepted algorithms (case-insensitive):** `MD5`, `MD4`, `SHA` / `SHA1` (identical output), `SHA2_256`, `SHA2_512`.
  The removed `MD2` and any unrecognized name yield a **NULL result** (not an error).
  `MD4` isn't in the BCL, so it's hand-rolled (RFC 1320); every other algorithm routes to the framework.
- **Input** must be a character or binary type: `char`/`varchar`/`text` encode through the collation's ANSI code page, `nchar`/`nvarchar`/`ntext` UTF-16LE, binary verbatim (so `HASHBYTES('SHA2_256','x')` == `HASHBYTES('SHA2_256',0x78)`).
  Probe-confirmed real: hashing a `Turkish_CI_AS` column holding `Ğğ` equals hashing `0xD0F0`, its CP1254 bytes.
  A non-character / non-binary argument (int, numeric, untyped `NULL` literal) raises **Msg 8116** (`InvalidArgumentDataType`, "…of hashbytes function"); a typed-but-NULL string / binary yields a NULL result.

### Unary `~` (bitwise NOT)

`~` (`Parser/Expressions/BitwiseNot.cs`) is the one's-complement prefix operator — tokenized as an `Operator` and parsed in `Expression.Parse`'s pre-primary switch alongside unary `+` / `-`.
Probe-confirmed against SQL Server 2025:

- **Result keeps the operand's exact integer type** — `~1` → `int` -2, `~CAST(0 AS tinyint)` → `tinyint` 255, `~CAST(5 AS smallint)` → `smallint` -6, `~CAST(5 AS bigint)` → `bigint` -6.
  `bit` flips: `~CAST(1 AS bit)` → 0, `~CAST(0 AS bit)` → 1.
  NULL propagates (typed).
- **Only integer-category operands** (`bit` / `tinyint` / `smallint` / `int` / `bigint`).
  Every other operand — decimal / numeric / float / money / string / binary — raises **Msg 8117** (`OperandDataTypeInvalid`, wording `Operand data type <type> is invalid for '~' operator.`) with **no coercion attempt** (even a numeric string like `~'5'` rejects).
  `GetSqlType` enforces the same rule so projection schema and runtime agree.
- **Highest-precedence operator** — binds tighter than `* / % + - & ^ |`, so `~2 * 3` = `(~2) * 3` = -9 and `~2 + 3 * 4` = `(~2) + (3*4)` = 9.
  It gets that for free from where it is parsed: `Expression.ParsePrimary` wraps only the *primary* that follows the `~`, so the operator never swallows a following operator chain and needs no re-homing afterwards.

## CHECKSUM family

- **`CHECKSUM(args...)` / `BINARY_CHECKSUM(args...)`** (`Parser/Expressions/ChecksumAndRowVersion.cs`) reproduce real's algorithm, recovered from probes against SQL Server 2025 (2026-09-25): each argument reduces to a 32-bit value hash and the call folds them in order as `h = rotl(h, 4) ^ v` from zero, a string or binary folding its own units the same way.
  The per-type reductions sit on `Checksum.ValueHash`; `*` expands to every FROM column (Msg 263 with no FROM).
  `CHECKSUM` refuses the legacy LOBs, `xml` and the spatial pair with Msg 8116 state 4, where `BINARY_CHECKSUM` passes over them and raises Msg 8184 only when nothing is left to hash.
  `CHECKSUM` folds a string's collation sort weights rather than its characters, the letters alone, so case and accents drop out: the units of a sort key for `nvarchar` data and a Windows name's `varchar`, and the weights of its SQL sort order for a `SQL_` name's ([`collations.md`](collations.md#how-text-is-weighed)).
  A binary collation folds the UTF-16 units of `nvarchar` data and the bytes of `varchar` data as signed ones (probed 2026-12-31 against SQL Server 2025).
  A `decimal` / `numeric` value hashes as its magnitude rescaled to the widest scale that keeps its integer digits (38 less their count, 38 below one), its significant 32-bit words folded from the lowest: the sign, declared type and trailing zeros drop out (`1`, `10`, `0.1` and `-1` all hash `-1374215283`), a value below one keeps its leading zeros (`0.25` hashes as `25`, `0.025` doesn't), and a magnitude a word narrower folds a word fewer, so `1E-10` hashes as `4294967296` (fitted to 400 random values and every integer to 300, probed 2026-10-18 against SQL Server 2025); `sql_variant`'s exact numbers, `money` included, take the same hash before their family.
  **Divergences**: a string holding a character outside the tables (`Ж`, `日`), or a letter its name's language tailors (`å` under a Danish name, any under a Korean one), doesn't match real's bits.
  In a `sql_variant` text is hashed as `nvarchar` whatever its type, and a `datetime2`'s and a `datetimeoffset`'s hash there isn't matched (probed 2026-12-31 against SQL Server 2025).
- **`CHECKSUM_AGG(expr)`** is the XOR of its `int` operands (NULLs skipped, NULL when none arrive) — real's exact value.
  It takes only `int`; STDEV / VAR and their population forms take a number other than `bit`, and APPROX_COUNT_DISTINCT anything comparable save `sql_variant` / `hierarchyid`, each refusing the rest with Msg 8117 while compiling (state 2 when a DISTINCT would also have to compare an incomparable type).
- **`APPROX_COUNT_DISTINCT(expr)`** counts exactly, where real's HyperLogLog sketch parts from the exact count once two values share one of its 4096 registers — see [`query.md`](query.md#the-approximate-aggregates) for what was probed and why real's hash isn't reproduced.
- **`DATALENGTH(expr)`** returns `bigint` when the operand is `varchar(max)` / `nvarchar(max)` / `varbinary(max)`, else `int` (bounded strings, `xml`, `geography`/`geometry`, fixed-length types) — real's documented split, probe-confirmed against SQL Server 2025.
  Load-bearing for DacFx bacpac export, whose bulk reader emits `DATALENGTH([maxCol])` companions and validates their wire type.
  Spatial operands report the CLR-UDT serialization length (a 2D point = 22, probe-confirmed against WWI), not the simulator's stored WKT byte count — DacFx writes the companion value as the BCP length prefix for the wire bytes, so the two must measure the same form.
  The legacy LOB family (`text`/`ntext`/`image`) reports `int`, matching real — only the three MAX types widen.
  A **`decimal` / `numeric`** operand is sized by the magnitude the value actually holds, *not* by its declared precision — one sign byte plus as many 32-bit mantissa words as the unscaled magnitude needs, so 5 / 9 / 13 / 17 bytes as `|unscaled|` crosses 2^32 / 2^64 / 2^96.
  `CAST(1 AS decimal(38, 0))` reports 5 while the column that stores it occupies 17, and the scale counts toward the magnitude, so `decimal(38, 10)` holding `1.0` reports 9 for an unscaled 10^10.
  The rule is uniform across columns, variables, literals, arithmetic and aggregate results (every band boundary probe-confirmed), which is why `DecimalSqlType.ValueWidth` is separate from the `StorageWidth` the row encoder lays out — the two answer different questions and only the encoder's is precision-driven.
  An **`xml`** operand is sized the same way — by real's *parsed binary* form rather than by the text, so two instances that parse identically report the same size (`<a/>` and `<a></a>` are both 16, and CDATA measures as the text it carries).
  `Storage/XmlBinarySize.cs` carries the rules: a 5-byte document overhead; a **name dictionary** where a name costs `9 + 2 × len` on first appearance and a flat 3 thereafter, so a document of repeated elements grows far more slowly than one of distinct ones; `2 + 2 × len` for a text or comment node, counted in **UTF-16 code units** (an astral character costs two); `5 + 2 × target + 2 × value` for a processing instruction; one byte for an element carrying any attribute, then `nameRef − 1` plus `2 + 2 × len(value)` per attribute; and a **7-bit varint length prefix**, so every counted string gains a byte at 128 characters and another at 16384.
  Whitespace-only element content is not a node at all.
  Namespaces price separately: a declaration is `20 + 4 × len(uri) + 2 × len(prefix)`, re-declaring a prefix already seen is `4 + 2 × len(uri)`, and re-pointing the *default* namespace at a URI the document hasn't carried is `6 + 4 × len(uri)` — the one asymmetry, since a named prefix takes the cheaper form however new its URI.
  `XmlDataLengthCorpusTests` is the guard: 49 documents plus the varint boundaries, every expected value read from the reference server, including shapes the rules were not derived from.

## Gzip scalars: `COMPRESS` / `DECOMPRESS`

`COMPRESS(expr)` (`Parser/Expressions/Compress.cs`) gzip-deflates its argument and returns `varbinary(max)`; `DECOMPRESS(varbinary)` (`Decompress.cs`) inflates it back to `varbinary(max)`.
NULL in → NULL out on both.
Backed by `GZipStream` at the default compression level, with the header's XFL and OS bytes rewritten to real's `04 00`; empty input compresses to no bytes at all.
The argument is settled while compiling (probed 2026-09-25 against SQL Server 2025): `COMPRESS` takes a string or a binary but no `text` / `ntext` / `image` / `xml`, and `DECOMPRESS` only a `binary` / `varbinary`; anything else is Msg 8116, spelling the functions `Compress` / `Decompress`.

**Input encoding** is the load-bearing detail: `COMPRESS` encodes `nchar`/`nvarchar`/`ntext` as UTF-16 LE and `char`/`varchar`/`text` through the collation's ANSI code page before compressing, matching the bytes real SQL Server compresses for those column types; binary types pass through, and anything else falls through to the value's UTF-16 string form.
`DECOMPRESS` returns raw inflated bytes, so callers cast to get text back — WWI's `Website.VehicleTemperatures` does `CAST(DECOMPRESS(…) AS nvarchar(1000))`, which is the shape DacFx-emitted views rely on.

`DECOMPRESS` of bytes that don't open with gzip's magic, or whose trailer disagrees with what inflates, is **Msg 9826**; a stream shorter than its own header and trailer is NULL; no bytes decompress to none.

**Divergences**:
- Real's deflate encoder isn't zlib's, so past a handful of input bytes `COMPRESS`'s payload differs byte-for-byte, though each side inflates the other's.
- A gzip stream long enough to carry a trailer but cut short inside the deflate data inflates to what `GZipStream` recovers, where real answers NULL.

## `FORMATMESSAGE`

**`FORMATMESSAGE(msg_number_or_string, [param, ...])`** (`Parser/Expressions/FormatMessage.cs`) — printf-style message renderer, `nvarchar` result truncated to **2047 characters** (probe-confirmed via `DATALENGTH`).
The formatter is a C-runtime `printf` subset (not `.NET string.Format`), distinct from the RAISERROR-path `Parser/MessageFormatter.cs` because FORMATMESSAGE's error handling differs (see below).

- **Specifier grammar** `%[flags][width][.precision][length]type`: flags `- + 0 # (space)`; width is a digit run or `*` (consumes an int argument); precision `.digits` (min digits for integers, max chars for `%s`); length `l`/`ll`/`h`/`hh` (ignored) or `I64` (bigint); type `s d i u o x X`.
  `%%` emits a literal `%`.
  All forms probe-confirmed: `%5d`→right-pad, `%-5d`→left, `%05d`→zero-pad, `%+d`→forced sign, `%#x`→`0x` prefix, `%.3d`→`005`, `%*d`→arg-driven width, `%u` of `-1`→`4294967295`, `%o`→octal, `%X`→uppercase hex.
- **Argument handling**: a NULL argument or a specifier with no argument renders the literal text `(null)`; extra arguments are ignored; a NULL format string → NULL.
- **Error handling** (the key divergence from RAISERROR, which throws): only a *consumed* argument whose type is fundamentally disallowed — anything but the integer family excluding `bit`, the string family, or the binary family — raises **Msg 2748** (`"Cannot specify <type> data type (parameter N) as a substitution parameter."`, probe-confirmed verbatim).
  Every other failure — a supported-but-mismatched argument (int into `%s`, string/binary into `%d`, bigint into a 32-bit specifier, int into `%I64d`), a malformed specifier, or an **empty format string** — does *not* throw; the whole result becomes SQL Server's terse in-server formatting-error diagnostic (`"Error: 50000, Severity: -1, State: 1. (Params:). The error is printed in terse mode…"` + trailing CRLF), captured byte-exact and returned as data.
- **`msg_id` overload**: a numeric first argument formats a message `sp_addmessage` added; a system id returns **NULL**, real's answer for an *unknown* id, `sys.messages` holding none of real's own rows.
- A `numeric` / `decimal` argument is a valid substitution type that then fails formatting (the terse diagnostic), as on real.

## Password hashing: `PWDENCRYPT` / `PWDCOMPARE`

`Parser/Expressions/PasswordHashing.cs`.
The hash layout reproduces SQL Server's real on-disk format, so **simulator-generated hashes verify against a live server and vice versa** (both directions probe-confirmed against SQL Server 2025).
Layout: 2-byte big-endian version tag, 4-byte random salt, then the derived key.

- **`PWDENCRYPT(clear)`** — always emits the current SQL Server 2025 **`0x0300`** format: `0x0300 || salt(4) || PBKDF2-HMAC-SHA512(UTF-16LE(clear), salt, 100000 iterations, 64 bytes)` = **70 bytes** `varbinary` (probe-confirmed `DATALENGTH` 70).
  A fresh random salt per call, so successive hashes of the same password differ.
  NULL → NULL.
  A clear over **128 characters** raises **Msg 6607 Cls 16 St 5** `Password Encryption: The value supplied for parameter number 1 is invalid.` — probe-confirmed at exactly the 128/129 boundary, same shape for varchar and nvarchar input.
  (A `varchar(max)`-typed oversized input errs as Msg 8152 on real via parameter coercion — unmodeled; the simulator raises 6607 for every oversized input.)
  (Undocumented sibling of `PWDCOMPARE`.)
- **`PWDCOMPARE(clear, hash [, version])`** — `int` `1`/`0` for match/mismatch.
  Recognizes both `0x0300` (PBKDF2, current) and legacy `0x0200` (single-pass `SHA-512(UTF-16LE(clear) || salt)`, SQL Server 2012–2022) by reading the version tag, so it verifies hashes from any of those engines.
  NULL `clear` or NULL `hash` → NULL; a short / malformed / unrecognized-version hash → 0 (probe-confirmed, no error).
  A clear over 128 characters → 0 without hashing: real compares in full rather than truncating (probe-confirmed 0 for a 129-char clear against its own 128-char prefix's hash), and no genuine hash of one exists; real's Msg 8152 for much larger clears (an internal parameter-coercion boundary somewhere in 130–8000) is unmodeled — the simulator returns 0 there.
  The optional third `version` argument (legacy upgrade hint) is accepted and ignored — real SQL Server ignores it for comparison too.
  The 128-char bound is what lets the shared `PasswordHash` hashing paths stackalloc unconditionally.

## `LOGINPROPERTY`

**`LOGINPROPERTY(login_name, property_name)`** (`Parser/Expressions/LoginProperty.cs`) — resolves the single fixed login (`dbo`, the placeholder `SUSER_NAME` reports), `sa`, and any login registered via `CREATE LOGIN` (see [`permissions.md`](permissions.md)); any other name behaves like a nonexistent login and returns **NULL** for every property (probe-confirmed: nonexistent login → NULL across the board).
NULL login / NULL property / unrecognized property → NULL.
Property names case-insensitive.
Values are plausible constants matching the live probe's shape: `PasswordLastSetTime` → the login's actual password-set stamp for a registered login, a fixed seed date `2020-01-01 00:00:00.000` for `dbo`; `BadPasswordTime` / `LockoutTime` → the `1900-01-01` "never" sentinel; `BadPasswordCount` / `IsExpired` / `IsLocked` / `IsMustChange` → `0`; `HistoryLength` → 1 while the login's password policy is checked (sa's is), 0 for a `CHECK_POLICY = OFF` login; `PasswordHashAlgorithm` → 3, SQL Server 2025's PBKDF2 hashing (probed 2026-09-30); `DaysUntilExpiration` / `PasswordHash` → NULL (a low-privilege login sees NULL for the hash on the live server too, matching what the simulator exposes); `DefaultDatabase` → the login's default database, `master` for sa and the session's current database for `dbo`; `DefaultLanguage` → `us_english`.
Like real SQL Server, the result is **`sql_variant`** carrying a per-property inner base type: `datetime` for the time properties (`PasswordLastSetTime` / `BadPasswordTime` / `LockoutTime`), `int` for the counters / `Is*` flags, `nvarchar` for the name properties (all probe-confirmed against SQL Server 2025).
`PasswordHash` is `varbinary` in real but always NULL here (no stored hash), so it surfaces as a NULL `sql_variant`.

## Legacy permission bitmap: `permissions()`

**`permissions([object_id [, 'column']])`** (`Parser/Expressions/PrincipalIdScalars.cs`, `Permissions`) — the deprecated statement/object/column permission bitmap.
Real SQL Server still evaluates it (SSMS's Table Designer issues a pre-open probe batch — `select user_name(), @@MAX_PRECISION, is_member('db_owner'), permissions(), DatabasePropertyEx(db_name(), N'collation'), SERVERPROPERTY('IsFullTextInstalled'), schema_name()` — whose failure on the missing built-in blocked the designer with "Unspecified error"), so **no deprecation warning is raised**.
For `dbo` the masks are the owner's, probed against SQL Server 2025, and a restricted principal's follow its grants:

- **Niladic** → `50201342` — the statement-permission mask a `db_owner` (non-sysadmin) carries in a user database: low bits CREATE TABLE / PROCEDURE / VIEW / RULE / DEFAULT / FUNCTION + BACKUP DATABASE / LOG, each mirrored into the with-grant-option high half (`<<16`); the server-scope CREATE DATABASE bit (probed `+0x10001` in `master`) is absent.
- **`permissions(object_id)`** → `1948217375` (the owner mask for a user table/view) when the id resolves to an object in the current database (walks `Schema.SchemaObjects()` + `Schema.TableTypes`); NULL argument or an id resolving to no object → NULL.
- **`permissions(object_id, 'column')`** → `1082605703` when the id resolves to a table carrying the named column; NULL argument, an unresolved id, or an unknown column → NULL.

Result type `int`.
A procedure's mask is its own (`EXECUTE` alone for a grantee of it).
See [`permissions.md`](permissions.md) for the GRANT/REVOKE/DENY model these defaults stand in for.

## Varbinary-to-hex system functions: `sys.fn_varbintohexsubstring` / `sys.fn_varbintohexstr`

**`sys.fn_varbintohexsubstring(@fFullLength bit, @value varbinary(max), @start int, @length int)`** and **`sys.fn_varbintohexstr(@value varbinary(max))`** (`Parser/Expressions/VarbinaryToHex.cs`) format a `varbinary` as a lowercase hex string → `nvarchar(max)`.
SMO scripts login SIDs and binary defaults through them (`SidHexString`, `fn_replp2pversiontotranid`).
These are **sys-schema-qualified system functions**, not unqualified built-ins: they resolve only as `sys.fn_…` (any database's sys schema, 2- or 3-part) — plus `master.dbo.fn_varbintohexstr` — and are wired into the multi-part call branch in `Expression.cs` (before user-function resolution), *not* into `ResolveBuiltIn`.
An unqualified `fn_varbintohexstr(…)` raises **Msg 195** (not a recognized built-in) and the current database's `dbo.fn_varbintohexstr` raises **Msg 4121** — both probe-confirmed, both preserved.

Probe-confirmed semantics (SQL Server 2025):
- Any NULL argument → NULL.
- `@fFullLength` non-zero prefixes the result with `0x`; zero omits the prefix (`sys.fn_varbintohexsubstring(1, 0x0123ABCDEF, 1, 0)` → `0x0123abcdef`; `@fFullLength = 0` → `0123abcdef`).
- `@start` is a 1-based **byte** offset; `@start < 1` or `@start >` the byte count → NULL (so start 1 on an empty `0x` → NULL).
- `@length <= 0` means "to the end"; a positive length clamps to the bytes remaining from `@start` (`(…, 2, 3)` → `0x23abcd`; `(…, 2, 99)` → `0x23abcdef`).
- Hex digits are lowercase (via `Convert.ToHexStringLower`).
- `fn_varbintohexstr(@value)` ≡ `fn_varbintohexsubstring(1, @value, 1, 0)`.

**Divergence**: the result carries the baseline collation (`SqlType.NVarcharMax`) rather than the database collation real SQL Server stamps — immaterial for the ASCII-only hex output and its standalone-projection use sites.

## Session / connection placeholders

Constants whose values don't carry real session/server identity in the simulator — they exist for SQL emitted by tooling that reads them (DACFx / EF Core / migration scripts) to receive a sensible non-NULL response.

- **`HOST_NAME()`** — the client workstation name the session reported: the connection string's `Workstation ID` / `WSID` keyword in-process, LOGIN7's `HostName` field over the TDS endpoint, `''` when neither supplied one (the common pool default on real SQL Server).
  The same value `sys.dm_exec_sessions.host_name` and `sp_who` / `sp_who2`'s `HostName` project.
- **`APP_NAME()`** — the client application name, from the connection string's `Application Name` / `App` keyword or LOGIN7's `AppName`, `''` when neither supplied one.
  The same value `sys.dm_exec_sessions.program_name` and `sp_who2`'s `ProgramName` project.
- **`HOST_ID()`** — the client process id as a padded `char(10)`, never NULL: the process id a TDS client's LOGIN7 sent, the host process for an in-process session, the value `sys.dm_exec_sessions.host_process_id` and `sysprocesses.hostprocess` report (type probed 2026-10-15 against SQL Server 2025).
- **`PUBLISHINGSERVERNAME()`** — `@@SERVERNAME` as `nvarchar(256)`, a database that isn't replicated publishing from its own server (probed 2026-10-15).
- **`ORIGINAL_DB_NAME()`** — the database the login asked for (the connection string's `Initial Catalog`, LOGIN7's database), or the empty string when it named none, whatever `USE` has done since (probed 2026-09-28 against SQL Server 2025).
- **`GETANSINULL([db])`** — returns 1, under `SET ANSI_NULLS OFF` too.
- **`@@DATEFIRST`** — session state (`SimulatedDbConnection.DateFirst`), default 7 (Sunday), `tinyint`.
  `SET DATEFIRST` carries semantic effect — see [`SET DATEFIRST and the parts that read it`](#set-datefirst-and-the-parts-that-read-it).
- **`@@OPTIONS`** — the fresh-session 5432 with two bits tracking the session: `QUOTED_IDENTIFIER` (256) at the parse position and `XACT_ABORT` (16384) at run time.
  sqlcmd's own fresh session reads 5176, differing only in `QUOTED_IDENTIFIER`.
- **`@@MAX_PRECISION`** — constant 38.
- **`@@MAX_CONNECTIONS`** — constant 32767.
- **`@@SERVERNAME`** — `"SIMULATED"`, an `nvarchar(128)` as `@@SERVICENAME` and `@@REMSERVER` are, where `@@VERSION` is `nvarchar(300)` (probed 2026-10-16 against SQL Server 2025).
- **`@@SERVICENAME`** — `"MSSQLSERVER"`.
- **`@@LANGID`** — session state: the `langid` of the session's `SET LANGUAGE` as `smallint`, 0 for the `us_english` default.
- **`@@LANGUAGE`** — session state: the *official* name of that language (the alias never reads back) — see [`SET LANGUAGE and the DATEFIRST it moves`](#set-language-and-the-datefirst-it-moves).
- **`@@TEXTSIZE`** — session state (`SimulatedDbConnection.TextSize`), default -1 (unlimited — the value a fresh SqlClient login establishes, probe-confirmed).
  `SET TEXTSIZE` carries semantic effect: the byte cap clips MAX-typed / legacy-LOB values at the client boundary (result columns via the `TextSizeCursor` decorator installed by `SimulatedQueryResult.CreateClientCursor`, output parameters at write-back), never server-side computation, variable assignment, or stored data; `varchar(max)`/`text` truncate at 1 byte per char, `nvarchar(max)`/`ntext` at 2 with an odd byte floored, `varbinary(max)`/`image` at raw bytes, while `xml`, bounded var types, and UDTs are exempt.
  Value mapping: `-1` preserved verbatim, `0` and every other negative collapse to 4096; a past-int-range literal raises **Msg 1080**; issued inside a proc body it reverts at proc exit while the body's result sets keep their production-time cap (`ClientTextSize` stamped per statement).
  All probe-confirmed against SQL Server 2025.
- **`@@OPTIONS`** — 5432 (composite of ANSI/ARITHABORT/QUOTED_IDENTIFIER/CONCAT_NULL_YIELDS_NULL flags matching the simulator's defaults).
- **`@@VERSION`** — a multi-line banner mirroring the real SQL Server 2025 `@@VERSION` shape (`Microsoft SQL Server 2025 (RTM-CU11-GDR) (KB5133577) - 17.0.5075.4 (X64)` / build-date line / copyright / edition line), with the simulator's own identity (`Enterprise Developer Edition (64-bit) on SQL Server Simulator`) standing in for real's host-OS line.
- **`SERVERPROPERTY`** answers every documented property the reference build does, the engine's Linux paths and separator included, and types each string property `nvarchar(128)` whatever its value's length, as real does (probed 2026-09-26 against SQL Server 2025).
- **`@@MICROSOFTVERSION`** — int `285217747` (`0x110013D3`), the `(major << 24) | (minor << 16) | build` packing of version `17.0.5075.4` (`(17 << 24) | 5075`), self-consistent with `SERVERPROPERTY('ProductVersion')` = `"17.0.5075.4"` and the real reference instance's value.
  **Version-identity decision**: every version-bearing surface (`SERVERPROPERTY` family, `@@VERSION`, `@@MICROSOFTVERSION`, `xp_msver`, the TDS LOGINACK/prelogin build, `SimulatedDbConnection.ServerVersion`) reports the SQL Server 2025 reference build **17.0.5075.4** (RTM-CU11 with its security update / KB5133577) the simulator emulates; the single source of truth is the internal static `ReferenceBuild` class (root of `src/SqlServerSimulator/`), which holds the `Version` plus the non-derivable CU / KB / banner / xp_msver-FileVersion / resource-timestamp constants — bump there on a reference refresh, and the graduated tests' pinned literals catch any typo.
  The prior build-0 identity was changed because SSMS's Activity Monitor and report viewer gate on a per-build client feature check that stops immediately on build 0.
- **`@@REMSERVER`** — NULL (deprecated in SQL Server proper too).

Server-instance metadata accessed via **`SERVERPROPERTY(name)`** — see [`catalog-views.md`](catalog-views.md).

## System statistical counters + `sys.fn_virtualfilestats`

DBA-introspection surface for cumulative server activity.
Every `@@`-counter is **`int`** (probe-confirmed against SQL Server 2025); real reports live totals since server start, but the in-process simulator performs no physical IO and counts no server-wide packets, so those totals report a plausible **0** (the honest reading for a freshly started, idle instance).
Rarely read from application code; the constants exist so DBA tooling / health scripts receive a sensible non-error response.

- **`@@CPU_BUSY`** / **`@@IDLE`** — the process's CPU time, and the rest of the time since the simulation was made, in ticks of `@@TIMETICKS`, at least 1 each, as health scripts divide by their sum.
- **`@@IO_BUSY`** — 0 (no IO-time accounting).
- **`@@PACK_RECEIVED`** / **`@@PACK_SENT`** — 0 (no TDS packet counting, even on the network endpoint).
- **`@@PACKET_ERRORS`** / **`@@TOTAL_ERRORS`** — 0 (also 0 on a healthy real server).
- **`@@TOTAL_READ`** / **`@@TOTAL_WRITE`** — 0 (no physical disk-read / -write accounting).
- **`@@TIMETICKS`** — **31250**, the hardware-invariant microseconds-per-tick constant real reports (Value-constant form).
- **`@@CONNECTIONS`** — live signal, unlike the frozen constants above: a dedicated `ConnectionsExpression` reads `Simulation.ConnectionsAllocated` (the SPID allocator's distance past its seed of 50), so it advances on every session without separate instrumentation.
  Real reports cumulative login attempts since server start; the session-allocation count is the closest cheap in-process proxy.
  A fresh `Simulation`'s first connection reads 1.

**`sys.fn_virtualfilestats(database_id, file_id)`** — system TVF, invoked bare (`fn_virtualfilestats(...)`) or `sys.`-qualified.
Column shape mirrors real exactly: `(DbId smallint, FileId smallint, TimeStamp bigint, NumberReads bigint, BytesRead bigint, IoStallReadMS bigint, NumberWrites bigint, BytesWritten bigint, IoStallWriteMS bigint, IoStallMS bigint, BytesOnDisk bigint, FileHandle varbinary(8))`.
`NULL` is the wildcard at either argument (all databases / all files); a non-NULL id naming no database or file yields zero rows (including negatives such as `-1`), matching real.
It lists every file of each database as `sys.dm_io_virtual_file_stats` does, `BytesOnDisk` the file's size × 8192 as real's is (probed 2026-10-16 against SQL Server 2025) and `TimeStamp` the milliseconds since the simulation started, with every IO counter 0 and the `FileHandle` all zeros, since no physical file stands behind one.
Wrong arg count matches real: one argument → **Msg 313** (insufficient arguments), three → **Msg 8144** (too many arguments).
The legacy `::` prefix reads as the bare name for the SQL Server 2000 system functions — `fn_virtualfilestats`, `fn_helpcollations`, `fn_listextendedproperty`, `fn_trace_gettable` — in a FROM clause and after `APPLY`; another name is Msg 195 at state 15 and a qualified one (`::sys.fn_…`) Msg 102 near its dot (probed 2026-10-16 against SQL Server 2025).
Dispatch lives in `Parser/Selection.VirtualFileStats.cs`, wired into `ParseSingleFromSourceCore` after `ParseObjectName` (so the `sys.` qualifier parses first, unlike the qualifier-less rowset functions).

## Session-state store: `SESSION_CONTEXT` / `CONTEXT_INFO` / connection scalars

These carry real per-session state on `SimulatedDbConnection` (not placeholder constants), so values persist across batches on the same connection and reset with a new connection.

- **`sp_set_session_context @key, @value [, @read_only]`** + **`SESSION_CONTEXT(N'key')`** — per-session key/value store (backs multi-tenant / row-level-security patterns).
  Named and positional argument forms both work.
  Keys compare exactly but for their **first character, which ignores case**, and trailing spaces (probed 2026-10-04 against SQL Server 2025: a key set as `Key` reads back as `key` but not `KEY`, `key` and `KEY` are two keys, and `TenantId` ≠ `tenantid`) — `SessionContextKeyComparer`.
  A missing key reads as NULL; the key is a `sysname` and takes an `nvarchar` alone — a bare NULL, an `nchar` or a `varchar` raises **Msg 8116** while compiling (`session_context` lowercase in the wording), and a typed NULL key reads NULL (probed 2026-09-26 against SQL Server 2025).
  `sp_set_session_context` refuses, at line 1 under its own name (probed 2026-10-04): fewer than two arguments with **Msg 16903** and more than three with **Msg 16914** (a name that is no parameter is ignored), a NULL or non-string `@key` with **Msg 225**, an empty one or one past 256 bytes with **Msg 15666**, a MAX-typed or `xml` value and a NULL or non-numeric `@read_only` with **Msg 15600** naming `sp_set_connection_context`; re-setting a key previously stored with `@read_only = 1` raises **Msg 15664**.
  Like real SQL Server, `SESSION_CONTEXT` returns **`sql_variant`** preserving the stored value's base type — an `int` stored round-trips as `int`, an `nvarchar` as `nvarchar`.
  The common `WHERE int_col = SESSION_CONTEXT(N'key')` shape works by the comparison path converting the column side up to `sql_variant` and matching within the exact-numeric family (the family rules below).
- **`SESSIONPROPERTY(name)`** (`Parser/Expressions/SessionProperty.cs`) — the current session setting for one of the ANSI / arithmetic SET options: `ANSI_NULLS`, `ANSI_PADDING`, `ANSI_WARNINGS`, `ARITHABORT`, `CONCAT_NULL_YIELDS_NULL`, `NUMERIC_ROUNDABORT`, `QUOTED_IDENTIFIER`.
  DacFx's bacpac-export preamble reads `ISNULL(SESSIONPROPERTY('ANSI_NULLS'), 0)` / `ISNULL(SESSIONPROPERTY('QUOTED_IDENTIFIER'), 1)`.
  Like real SQL Server the result is **`sql_variant`** with an inner base type of `int` (each option reads back 1 / 0).
  **Fresh-session defaults** (probe-confirmed against SQL Server 2025 on a SqlClient connection): every option is 1 **except `ARITHABORT` and `NUMERIC_ROUNDABORT`, which default 0**.
  The six ANSI toggles are recorded as live state on `SimulatedDbConnection` (`AnsiNulls` / `AnsiPadding` / `AnsiWarnings` / `Arithabort` / `ConcatNullYieldsNull` / `NumericRoundabort`) via their `SET` handlers (`RecordSessionStateOption` in `Simulation.Set.cs`, wired into both the single and comma-list `SET opt1, opt2, … ON|OFF` forms); `QUOTED_IDENTIFIER` reads the tracked `QuotedIdentifiers` state.
  A `SET` inside a procedure, trigger or dynamic-SQL body applies there and reverts on return, `ANSI_NULLS` aside, which a procedure or trigger body ignores — see [`session-options.md`](session-options.md#how-far-a-set-reaches).
  `ANSI_PADDING OFF` trims trailing blanks as a column created under it stores them, a nullable `char` included.
  Names are case-insensitive; an unknown option name returns NULL.
- **`CONTEXT_INFO()`** + **`SET CONTEXT_INFO <value>`** — the legacy single 128-byte slot.
  NULL until set; the value is kept as set, at most 128 bytes, and `CONTEXT_INFO()` right-pads it to 128, so `DATALENGTH(CONTEXT_INFO())` reads 128 — and NULL for an empty `0x`.
  The value may be a binary literal, a number written with or without a sign (its binary form, `-1` as `0xFFFFFFFF`), or a variable of any non-string type; a NULL, a string or a value past 128 bytes is Msg 2743, ending the statement alone (probed 2026-09-28 and 2026-10-04 against SQL Server 2025).
  `sys.dm_exec_requests.context_info` reports the bytes as set, `sys.sysprocesses` them padded to `binary(128)`, and `sys.dm_exec_sessions` the value as the session's previous batch ended (`ReportedContextInfo`, empty `0x` before any), the same batch's `SET` showing there only from the next one.
- **`CONNECTIONPROPERTY(name)`** — `sql_variant` (like real), reading the same transport `sys.dm_exec_connections` reports ([`catalog-views.md`](catalog-views.md)), `net_transport` `Session` on a MARS connection over the endpoint: `TCP` and the endpoints over the TDS endpoint, real's `Shared memory` shape in-process.
  Real's base types hold: `nvarchar` throughout, but a `varchar` `client_net_address` and a `smallint` `local_tcp_port` (probed 2026-09-25).
- **`CURRENT_TRANSACTION_ID()`** — bigint from a server-wide counter: one id per user transaction, drawn at its BEGIN, and a fresh one for each autocommit statement that asks; `sys.dm_tran_current_transaction` / `dm_tran_active_transactions` / `dm_tran_session_transactions` list the same ids (probed 2026-09-25).
- **`CURRENT_REQUEST_ID()`** — int, 0 on a session without MARS (probe-confirmed) and the running request's own id on one with it, an in-process session being one.

**`SESSION_ID()` is deliberately not modeled** — it's not a box-product function (raises Msg 195 on SQL Server 2025; it's a dedicated-SQL-pool / cloud surface).
`@@SPID` is the box session-id mechanism.

## `COLLATIONPROPERTY(collation_name, property)`

`Parser/Expressions/CollationProperty.cs`: metadata for a collation.
SSMS's Object-Explorer per-database follow-up runs `COLLATIONPROPERTY((select collation_name from sys.databases where name = …), 'CodePage')`.
Like real SQL Server the result is **`sql_variant`** carrying a per-property inner base type — `CodePage` / `LCID` / `ComparisonStyle` / `CollationId` as `int`, **`Version` as `tinyint`** (probe-confirmed against SQL Server 2025), `Name` as `nvarchar`, `TDSCollation` as `binary(5)`.
An **unrecognized collation name** or an **unknown property** returns a NULL `sql_variant` (matches the reference).
Property names are case-insensitive.

Values derive from the collation model (`Collation.TryGetMetrics`) so any recognized name resolves — the name is re-walked into its prefix / suffix-flags / version / code-page token.
Probe-confirmed against SQL Server 2025: `SQL_Latin1_General_CP1_CI_AS` → CodePage 1252, LCID 1033, ComparisonStyle 196609, Version 0, Name `SQL_Latin1_General_CP1_CI_AS`.

- **CodePage** — the ANSI code page.
  `_UTF8` names → 65001; SQL_\* names read their `CPnnn` name token (CP1 → 1252); Windows names come from the probe-built prefix registry (`Japanese*` → 932, `Latin1_General*` → 1252).
  The same `ResolveAnsiCodePage` that pins `Collation.StorageEncoding`, so the reported page and the stored bytes can't disagree; verified equal to the reference server across all 5540 `sys.fn_helpcollations()` names.
  Twelve Windows prefixes report 0 (Unicode-only) rather than falling back to 1252 — see [`collations.md`](collations.md#unicode-only-collations--msg-459).
- **LCID** — from the probe-built prefix registry (`SQL_Latin1_General` / `Latin1_General` → 0x0409 = 1033, `Japanese` → 0x0411 = 1041); defaults to 0x0409 for a recognized prefix that isn't tabulated.
  The two CP1254 SQL_Latin1 members report the Turkish 0x041F as real does.
  *Known minor divergence: sort-variant prefixes with a distinct sort-order LCID fall back to the base-prefix LCID.*
- **ComparisonStyle** — derived from the suffix flags: binary (`_BIN` / `_BIN2`) → 0, else `ignore-case (0x1 when CI) + ignore-accent (0x2 when AI) + ignore-kana (0x10000 unless KS) + ignore-width (0x20000 unless WS)` (CI_AS → 196609, CI_AI → 196611, CS_AS → 196608, CI_AS_KS_WS → 1).
- **CollationId** — packs a family index (bits 0–6, `Collation.FamilyIndexByPrefix`, a SQL_\* name taking the lowest index among its LCID's Windows prefixes), `_UTF8` (bit 7), `_SC` (bit 8), `_BIN2` (bit 11), the ignore-case / -accent / -kana / -width flags (bits 12–15), `_BIN` (bit 16), the version ordinal (bits 17 up) and a SQL_\* collation's sort order (bits 24–31); a version-140 name sets `_SC` implicitly and bit 9 unless it is `_VSS`.
- **TDSCollation** — the five-byte collation structure, but not byte-for-byte the wire's except for a UTF-8 collation: it swaps the ignore-width and ignore-kana bits and gives the two EBCDIC sort variants their base sort id (see [`tds-endpoint.md`](tds-endpoint.md#collation-wire-structure)).
  Both this and `CollationId` agree with real across all 5540 names (probed 2026-09-26).
- **Version** — the version ordinal from the numeric name token: unversioned / SQL_\* → 0, 90 → 1, 100 → 2, 140 → 3, 160 → 4.
- **Name** — the collation's canonical name.

## `COLLATIONNAME(tds_collation [, flags])`

`Parser/Expressions/CollationName.cs`, undocumented: the inverse of `COLLATIONPROPERTY(…, 'TDSCollation')`, which SQL Server's OLE DB provider asks of a server it links to.
Five bytes some collation's property bytes are answer that collation's name as `nvarchar(128)`; any other bytes, another length or NULL answer NULL.
Collations sharing their bytes — one with `_SC` and one without, a Japanese 140 `_VSS` pair, the two EBCDIC sort variants — answer with the one of smallest collation id, which is how real picks across all 5540 (`TdsCollationCodec.NameForPropertyBytes`; probed 2026-10-11 against SQL Server 2025).
The argument converts as an assignment to `varbinary` does (a string is Msg 257, an `int` converts), and a second argument makes the answer NULL once it converts to `int`.

## `FILEPROPERTY(file_name, property)`

`Parser/Expressions/FileProperty.cs`: per-file metadata for a file of the **current** database.
SSMS's Database Properties → General page reads it (`CAST(FILEPROPERTY(s.name, 'SpaceUsed') AS float) * 8` over `sys.database_files WHERE type = 1`) to compute the log file's used space, and `Database.SpaceAvailable` in SMO drives it.
Returns **`int`** (probe-confirmed against SQL Server 2025).
It reads `Database.Files`, as `sys.database_files` does.
File names are matched with SQL Server's trailing-space-insensitive `=` semantics; property names are case-insensitive and trailing-space insensitive (the property arg is `TrimEnd(' ')`-ed before the switch, matching the probed reference which accepts `'SpaceUsed '`).

- **SpaceUsed** — for the primary data file, `BuiltInResources.SumDataFilePages` (the reserved pages across every allocation unit — Σ `sys.allocation_units.total_pages`, the value the file's reported size is floored by, so SSMS's `SpaceAvailable = size − SpaceUsed` stays non-negative); every row lands in that file, so another data file reports a constant 8 pages and another log file 12, where real reported 8 or 32 and 10 or 12 for fresh ones on different occasions (probed 2026-09-27); the primary log file a synthetic constant (`BuiltInResources.LogFileUsedPages` = 24 pages — the simulator has no log to measure).
- **IsReadOnly** — 1 for a file of a `READ_ONLY` filegroup.
- **IsPrimaryFile** — 1 for the primary data file (file_id 1) alone.
- **IsLogFile** — 1 for a log file.

An **unknown property**, an **unknown file name**, a **NULL file name**, or a **NULL property** all return NULL (all probe-confirmed).
Data-file `SpaceUsed` is self-consistent with `sys.allocation_units` and `sys.database_files` — see the consistency contract in [`catalog-views.md`](catalog-views.md).

`FILEPROPERTYEX(file_name, property)` reads the Azure storage properties (`AccountType`, `BlobTier`, `IsInferredTier`, `IsPageBlob`) a box server's files don't have, so it is a `sql_variant` NULL for every pair of arguments, a known file and property included (probed 2026-10-15 against SQL Server 2025).

## `SQL_VARIANT_PROPERTY(expression, property)`

`Parser/Expressions/SqlVariantProperty.cs`: reports one facet of the `sql_variant` that would capture `expression` — `BaseType` / `Precision` / `Scale` / `MaxLength` / `TotalBytes` / `Collation`.
SSMS's Database Properties dialog reads `SQL_VARIANT_PROPERTY(value, 'BaseType')` off `sys.database_scoped_configurations`.
When `expression` is a **true `sql_variant`** (the primary use — reading the DSC `value` column, or `CAST(x AS sql_variant)`), the function unwraps to the inner value and describes *that* (a variant NULL yields NULL like any NULL).
For a non-variant argument it describes the value directly.
Like real SQL Server the *result* is **`sql_variant`** carrying a per-property inner base type: `BaseType` / `Collation` as `sysname` (an `nvarchar` inner), the four numeric facets as `int` (probe-confirmed against SQL Server 2025).
Property names are case-insensitive.
A NULL expression, a NULL property or an unknown property returns a NULL `sql_variant`.
An expression whose type a `sql_variant` can't hold — a MAX string or binary, a legacy LOB, `xml`, `rowversion`, the spatial types, `hierarchyid` — is **Msg 206** (`Operand type clash: varchar(max) is incompatible with sql_variant`, `timestamp` for rowversion) while compiling, since the argument converts implicitly (probed 2026-09-25).
Probe-confirmed against SQL Server 2025:

- **BaseType** — the bare type name (`1` → `int`, `'abc'` → `varchar`, `N'abc'` → `nvarchar`, `CAST(1 AS bit)` → `bit`, `GETDATE()` → `datetime`).
  Decimal-family values report the spelling they were declared with — `CAST(1 AS decimal(5, 2))` is `decimal`, `CAST(1 AS numeric(5, 2))` and a numeric literal (`1.5`) are `numeric` — through variables, table and variant columns, `CASE` / `UNION`, functions, `SELECT … INTO` and the aggregates (probed 2026-09-29 against SQL Server 2025 over fifteen shapes).
- **Precision / Scale** — the value type's numeric/temporal precision-scale (`1.25` → 3 / 2; `1` → 10 / 0; `datetime` → 23 / 3; `time(7)` → 16 / 7).
  String / binary / guid → 0 / 0.
- **MaxLength** — the type's declared byte width, *not* the value's length: `varchar(10)` → 10, `nvarchar(10)` → 20, `int` → 4, `decimal(5,2)` → 5, `char(5)` → 5, `datetime` → 8.
  A generic string literal takes the value's byte length (`'abc'` → 3, `N'abc'` → 6).
- **TotalBytes** — the value's *actual* byte count plus a per-family overhead: strings **+8**, binary / decimal **+4**, the scale-carrying temporal types (time / datetime2 / datetimeoffset) **+3**, everything else **+2**.
  So `'abc'` → 11, `N'abc'` → 14, `1` → 6, `CAST(1 AS bit)` → 3, `decimal(5,2)` → 9.
- **Collation** — a string value's collation name; NULL for non-strings.

### `sql_variant` expression semantics

`SERVERPROPERTY` / `SESSIONPROPERTY` / `CONNECTIONPROPERTY` / `COLLATIONPROPERTY` / `LOGINPROPERTY` / `SESSION_CONTEXT` / `SQL_VARIANT_PROPERTY` / `DATABASEPROPERTYEX` / `OBJECTPROPERTYEX` all project true `sql_variant` (`SqlType.SqlVariant`), so the flows they realistically feed match real (probe-confirmed against SQL Server 2025):

- **ExecuteScalar / GetValue** surface the inner CLR object (a bare `int` for `SERVERPROPERTY('EngineEdition')`, `string` for `Edition`), so most existing value assertions are unchanged; `GetDataTypeName` reports `sql_variant` and `GetFieldType` is `object`.
- **`ISNULL` / `COALESCE` / `CASE`** keep the `sql_variant` result type (variant has highest data-type precedence in `SqlType.Promote`) and preserve each value's inner type — `ISNULL(SESSIONPROPERTY('ANSI_NULLS'), 0)` stays `sql_variant`.
- **`UNION [ALL]`** keeps each row's own inner base type — no schema unification/promotion (a variant column can be `int` on one row, `nvarchar` on the next).
- **Comparison** with a `sql_variant` on *either* side follows the family rules below — the base-typed side of a mixed pair converts *up* to `sql_variant` (probe-confirmed as `CONVERT_IMPLICIT(sql_variant, …)` in real's plan; the variant never unwraps into ordinary type-precedence promotion).
  So a string variant is less than any exact-numeric value and never equal to it (`variant nvarchar N'5' < 5`, never `=`), cross-family comparison stays value-blind even when one side is a plain literal or column, and **no comparison error is possible** — `variant nvarchar N'abc'` vs `int 5` is cleanly `<`, never Msg 245 (all probe-confirmed, including WHERE and JOIN forms over mixed-inner-type variant columns).
  A bare string literal against a `datetime` variant promotes to a *character*-family variant (not to `datetime`), so `variant datetime = '2020-01-01'` is false while `= CAST('2020-01-01' AS datetime)` is true.
- **`SELECT … INTO`** from a variant-producing built-in creates a `sql_variant` column (probe-confirmed).
- **Arithmetic** rejects: `variant + non-variant` → **Msg 257** (`Implicit conversion from data type sql_variant to <target> is not allowed. Use the CONVERT function to run this query.`); `variant + variant` and `string + variant` → **Msg 402** (`… incompatible in the add operator`).
  `PromoteForArithmetic` is the single source; a runtime guard in `IntegerArithmetic` routes through it so `Run`-time and projection-schema errors agree.
- **Cross-type ordering / grouping** (`Storage/SqlVariantOrdering.cs`, probe-confirmed): comparison is two-level — datatype-family rank first, then value within the family.
  Six families, lowest to highest: **1 `uniqueidentifier`; 2 binary** (`binary`/`varbinary`, byte-lexicographic); **3 character** (`char`/`varchar`/`nchar`/`nvarchar` — Unicode and non-Unicode are ONE family); **4 exact numeric** (`bit`, integer types, `decimal`, `money`/`smallmoney`, compared as decimal); **5 approximate** (`real`/`float` — above *every* exact value regardless of magnitude); **6 date/time** (compared as an instant: `time` anchored to 1900-01-01, `datetimeoffset` by UTC instant).
  Cross-family comparison is value-blind (`float 0.5 > bigint 1000000`); within a family, cross-type values compare by value and equal values are truly equal — `int 5` / `bigint 5` / `decimal 5.00` are one GROUP BY / DISTINCT bucket whose representative is the first value encountered (matching real's plan-order representative), and their ORDER BY tie order is undefined on real (plan-dependent), so tests must not pin it.
  NULL sorts lowest.
  `MIN`/`MAX` pick the family-hierarchy extremes.
  Same-collation character pairs compare under that collation; cross-collation pairs compare by code point **without** a Msg 468 conflict (probed) — the character family hashes by rank alone since no single hash agrees with both regimes.
  The `SqlValue` variant arms (`CompareTo` / `Equals` / `GetHashCode`) implement the rules, so ORDER BY, GROUP BY, DISTINCT, MIN/MAX, and hash joins all inherit them via `SqlValueKey`; a variant-vs-base equi-join key promotes to `sql_variant` (`Promote` → `CoerceTo` wraps the base side), so the hash fast path keys by the same family semantics.
  Oracle: `SqlVariantOrderingTests` (in-process; the one-side-variant comparison tests live there too).

**Conversion to text uses style 0 for a temporal payload**, where the same base type converted directly uses its own ISO default — a `time` reads `1:45PM` through a variant and `13:45:12.345` without one, and `date` / `datetime2` / `datetimeoffset` behave the same way (probe-confirmed 2026-07-30).
`datetime` and `smalldatetime` already default to style 0, so both routes agree there.

## Built-in TVF: `STRING_SPLIT`
`STRING_SPLIT(input, separator [, enable_ordinal])` dispatches in `ParseSingleFromSource` alongside `OPENJSON` — case-insensitive name match before generic name resolution.
Yields one row per substring split on the single-character separator.

- Schema is decided at parse time: 2-arg form projects `(value <input-string-type>)`; 3-arg form with literal `enable_ordinal = 1` adds `ordinal bigint`.
  `enable_ordinal = 0` or NULL collapses back to the 2-arg schema.
  The third argument must be a parse-time-constant integer expression (the schema is shape-fixed at compile time).
  The gate first walks the arg for any variable via `Expression.ContainsVariableReference` — **every** variable-bearing shape raises Msg 8748, not only a bare `@v` (probe-confirmed: `cast(@v as int)`, `@v + 0`, and `(@v)` all reject) — then evaluates against an empty resolver to catch column references.
  Constant shapes with no variable are accepted (probe-confirmed: `cast(1 as int)`, `(1)`, `1 + 0` all add the ordinal column).
  `ContainsVariableReference` walks the whole expression, so a variable is found however deep it sits.
- `value` is as nullable as the input and `ordinal` NOT NULL (probed 2026-12-28 against SQL Server 2025), as `ParserContext.AppliedColumnIsNullable` tells the function of an applied column.
- NULL `input` → zero rows; empty `input` → one row with empty value (and ordinal 1 in the ordinal-enabled form).
- NULL / empty / multi-character `separator` → Msg 214 at runtime (probe-confirmed: validated before the input — NULL sep raises 214 even when input is also NULL).
- The separator is **matched under the collation** the input and separator resolve to (`Collation.IndexOf`), so an accent-insensitive split on `N'e'` also splits at an `é` and a width-insensitive split on `N' '` also splits at an ideographic space.
  What a split *consumes* is one separator character, not however much of the input the match ate — which is where it parts company with `REPLACE`; see [`collations.md`](collations.md#the-character-matching-string-scalars-search-under-the-collation-too).
- Non-int third argument → Msg 8116; `enable_ordinal` literal outside {0, 1, NULL} → Msg 4199.
- Composes with `CROSS APPLY` / `OUTER APPLY` via the lateral-dispatch fast path: `ParseLateralFromSource` recognizes `STRING_SPLIT` (and `OPENJSON`) by name and routes back through `ParseSingleFromSource` with the chained outer-type resolver that includes left-side sources (so `STRING_SPLIT(t.col, ',')` correctly resolves `t.col` against the APPLY's left side).
- Input column type determines the `value` column's string family at parse time (`varchar` → `varchar`; `nvarchar` → `nvarchar`), a fixed-width input splits into unpadded values of the variable form (`char(5)` → `varchar(5)`), and a bare `NULL` is `varchar(1)`; any other input — a number, a date, a binary, `text` / `ntext` — is Msg 8116 while compiling (probed 2026-10-01 against SQL Server 2025).
  The value column inherits MAX-ness from the input's parse-time `GetSqlType` against the outer-type resolver (`ParseStringSplit`).

## Built-in TVF: `GENERATE_SERIES`
`GENERATE_SERIES(start, stop [, step])` (SQL Server 2022+) — third sibling of `STRING_SPLIT` / `OPENJSON` in the `ParseSingleFromSource` dispatch (and the `ParseLateralFromSource` allowlist, so `CROSS APPLY GENERATE_SERIES(1, t.n)` lateral-correlates correctly).
Projects a single column named `value`.
Probe-confirmed against SQL Server 2025.

- Allowed arg types: `tinyint`, `smallint`, `int`, `bigint`, `decimal` / `numeric`.
  Anything else (`float`, `real`, `money`, `varchar`, `date`, …) raises **Msg 8116** at parse, with verbatim wording `Argument data type <type> is invalid for argument <N> of generate_series function`.
- All three args must share the same type.
  Integer subtypes are distinct (`int` + `bigint` raises **Msg 5373**, state 1 where start and stop differ and 2 where only the step does, followed by a Msg 206 clash of each argument with `void type`, all while the batch compiles — probed 2026-10-21 against SQL Server 2025); `decimal` / `numeric` collapse to one family and tolerate differing precision / scale (unified via `SqlType.Promote`, so DECIMAL(10,1) + DECIMAL(10,2) projects DECIMAL with the wider scale).
- Output column type tracks the input type — `tinyint` args project `tinyint`, decimal args project decimal with the unified precision / scale, named `numeric` when any argument is (a decimal literal, a `numeric` cast).
  It is as nullable as the stop and the step, whatever the start, and a step written as a bare `NULL` leaves it NOT NULL (probed 2026-12-28 against SQL Server 2025).
- Step omitted: defaults to `-1` when `start > stop`, else `1` — so `GENERATE_SERIES(5, 1)` yields the descending sequence `5, 4, 3, 2, 1` (probe-confirmed; matches Microsoft's docs).
- Wrong-direction step (positive step with `start > stop`, or negative step with `start < stop`) → empty rowset, no error.
  Step `= 0` → **Msg 4199** (`Argument value 0 is invalid for argument 3 of generate_series function`).
- Any NULL arg → empty rowset (no error, no row).
  Bare untyped `NULL` is also accepted — the column type is inferred from the non-NULL siblings.
- Fewer than 2 args → **Msg 313**; more than 3 → **Msg 8144**.
  (Real server raises the procedure-shaped error numbers even though `GENERATE_SERIES` is a TVF; verbatim wording probed.)
- Internal generation uses `long` arithmetic for integer types and `decimal` for the decimal family.
  `bigint` near `MAX_INT64` terminates via the overflow-edge check (`cur > long.MaxValue - step`) before the addition would wrap, so `GENERATE_SERIES(MAX_INT-7, MAX_INT, 3)` yields three rows just like real SQL Server.

## Built-in TVF: `AI_GENERATE_CHUNKS`

`AI_GENERATE_CHUNKS(source = text, chunk_type = FIXED, chunk_size = n [, overlap = percent] [, enable_chunk_set_id = 0 | 1])` cuts a text into pieces of a size, as retrieval over embeddings wants it (`Selection.GenerateChunks.cs`; probed 2026-12-31 against SQL Server 2025 CU11, which has it without `PREVIEW_FEATURES`).
The columns, argument rules and what counts as a character are on the file's class remarks.

- Each piece opens with the last `overlap` percent of the one before, a fraction of a character rounded down, and the piece that reaches the text's end is the last.
- `chunk_set_id` numbers the texts an `APPLY` hands over in one statement, a NULL one not counted and an empty one counted though it gives no row.

**Divergences:**

- A scalar subquery run for each outer row goes on counting its `chunk_set_id` from row to row, where real begins each at 1.
- A text an `APPLY` hands over twice may be cut once and count once, where real counts each: after `''`, `'ab'`, NULL and `''` again, `'cd'` is set 3 here and 4 there.
- Under a UTF-8 or supplementary-character-aware collation real counts a variation selector with the character before it, and this apart.

## SUSER_SID / SID_BINARY

- **`SUSER_SID([login [, Param2]])`** returns the server login's binary SID, mirroring the `sys.server_principals` sid surface: `sa` → the well-known single byte `0x01`, registry logins (`CREATE LOGIN`) → their deterministic 16-byte synthetic sid (`BuiltInResources.DeriveLoginSid`), unknown names → NULL, NULL → NULL.
  The no-argument form returns `0x01`, matching `sys.dm_exec_sessions.security_id` for the simulator's fixed session principal.
  The optional Param2 (real's skip-name-validation flag) parses and is ignored.
  Result type `varbinary(85)`-family (`SqlType.Varbinary`).
- **`SID_BINARY(sid)`** converts a SID's string form (`S-1-5-32-544`, case-insensitive, the authority decimal or `0x` hex) to the binary one — revision, subauthority count, the 48-bit big-endian authority, then each subauthority little-endian — and anything else, a login name such as `sa` or a binary value included, is NULL (probed 2026-07-10 and 2026-09-30 against SQL Server 2025).
  **`SUSER_SNAME`** names the built-in Windows accounts no login maps — `BUILTIN\Administrators`, `BUILTIN\Users`, `NT AUTHORITY\SYSTEM` — by SID.
  SMO's server bag and SSMS's server-properties batch read `suser_sname(sid_binary(@SqlGroup))` for `SqlDomainGroup`.

## Legacy text-pointer scalars: `TEXTPTR` / `TEXTVALID`

Both scalars, the 16-byte pointer they exchange, and the `READTEXT` / `WRITETEXT` / `UPDATETEXT` statements that resolve one back to a row live in [`legacy-lob.md`](legacy-lob.md), alongside binary `SUBSTRING`.

## Placeholder security / FILESTREAM scalars: `CERTENCODED` / `CERTPRIVATEKEY` / `GET_FILESTREAM_TRANSACTION_CONTEXT`

`Parser/Expressions/CertificateFunctions.cs` (`CertificateFunction`, `isPrivateKey` flag), `Parser/Expressions/GetFilestreamTransactionContext.cs`.
The certificate pair returns a NULL `varbinary(max)` for an id that names no certificate, real's answer; the simulator's certificates carry no X.509 encoding, so one that exists raises `NotSupportedException` (see [`encryption-keys.md`](encryption-keys.md#divergences)).
The simulator models no FILESTREAM storage, so the FILESTREAM function raises.
Probe-confirmed against SQL Server 2025.

- **`CERTENCODED(cert_id)`** → NULL for a nonexistent certificate id.
  Exactly one argument; any other count raises **Msg 174** (`The CertEncoded function requires 1 argument(s).` — PascalCase function name, unlike the lowercase-rendered `PI` / `ISNULL` form).
- **`CERTPRIVATEKEY(cert_id, N'encryption_password' [, N'decryption_password'])`** → NULL.
  Two or three arguments; any other count raises **Msg 189** (`The CertPrivateKey function requires 2 to 3 arguments.`, via `SimulatedSqlException.FunctionArgumentCountRange`).
- **`GET_FILESTREAM_TRANSACTION_CONTEXT()`** raises **Msg 5592** state 2 each time it is evaluated, so a call over no rows answers nothing: the simulated server reports a FILESTREAM access level of 0, as a Linux server always does, and that is real's answer there (probed 2026-10-15 against SQL Server 2025).
  Zero arguments; any argument raises **Msg 174** (`The get_filestream_transaction_context function requires 0 argument(s).` — lowercase function name).

A bare `NULL` argument is Msg 8116 naming `NULL` (`Argument data type NULL is invalid for argument 1 of CertEncoded function.`), as it is for `FORMAT`'s value, `PARSE`'s string, `HASHBYTES`' input, `DATE_BUCKET`'s date, `SUBSTRING`'s string and each `CHECKSUM` argument (probed 2026-09-24).

## Cryptographic functions

`Parser/Expressions/CryptographicFunctions.cs`: one descriptor-driven class for the key and certificate lookups (`KEY_ID`, `KEY_GUID`, `KEY_NAME`, `CERT_ID`, `ASYMKEY_ID`, `CERTPROPERTY`, `ASYMKEYPROPERTY`, `SYMKEYPROPERTY`), the `ENCRYPTBY…` / `DECRYPTBY…` / `SIGNBY…` / `VERIFYSIGNEDBY…` families, `IS_OBJECTSIGNED` and the passphrase pair.
The key and certificate members work over the database's key store, described with it in [`encryption-keys.md`](encryption-keys.md); module signing isn't built, so `IS_OBJECTSIGNED` answers as real does for a signature that doesn't exist, NULL, and a `VERIFYSIGNEDBY…` against a missing key is 0 unless the key id itself is NULL.
`SYMKEYPROPERTY` is NULL for every key, as real's is for any key not from an extensible key management provider.
Results are `int`, `uniqueidentifier` (`KEY_GUID`), `nvarchar(4000)` (`KEY_NAME`), `sql_variant` (the `…PROPERTY` trio) or `varbinary(8000)`.

Each argument position takes one family of types, refused with **Msg 8116** while the batch compiles — an untaken branch too — and a string or binary argument past 8000 bytes is **Msg 8152** state 10 as it runs (probed 2026-10-15 against SQL Server 2025, a 22-function × 14-type matrix that the simulator matches cell for cell):
names take a character string; key and certificate ids and the authenticator flag take `int` and nothing wider or narrower; data, cipher text, passphrases and authenticators take a character or binary string but no legacy LOB; a certificate or key password takes only a Unicode string; `ENCRYPTBYKEY`'s key takes `uniqueidentifier`; `KEY_NAME` takes `varbinary` or `uniqueidentifier`, a signature `binary` or `varbinary`, and `IS_OBJECTSIGNED`'s thumbprint `varbinary` alone.
A bare `NULL` is Msg 8116 too, except in the flag, authenticator and password slots.
Real's argument-count errors spell each name its own way (`Key_Id`, `AsymKey_Id`, `DecryptByKeyAutoCert`, `is_objectsigned`).

**`ENCRYPTBYPASSPHRASE` / `DECRYPTBYPASSPHRASE`** are byte-compatible with real, both ways (`PassPhraseCipher`, its format recovered from real's output): each decrypts the other's cipher text.
The passphrase is read converted to `nvarchar` — a character one as UTF-16LE whatever its type, so `'pw'` and `N'pw'` are one key and a `char(5)` keeps its trailing spaces, a binary one as UTF-16 code units with an odd length zero-padded — and a non-Unicode passphrase past 4000 characters is Msg 8152 state 4.
Only an `add_authenticator` of exactly 1 adds one, and a NULL authenticator then marks the cipher text so that only a decryption asking for one with NULL reads it.
Data past 7,959 bytes (7,939 with an authenticator) makes a cipher text past `varbinary(8000)`, which is NULL.

### Divergences

- **A version-1 cipher text** — the triple-DES format SQL Server 2016 and earlier wrote, which real still decrypts — raises `NotSupportedException` from `DECRYPTBYPASSPHRASE`, since no reference instance can write one to check against; any blob opening `0x01000000` takes that path, where real answers NULL for one it can't read.

## ODBC escape sequences: `{d}` / `{t}` / `{ts}` / `{guid}` / `{fn}` / `{oj}`

The tokenizer emits `{` and `}` as single-char operators (no other T-SQL meaning); `Expression.ParseOdbcEscape` consumes the escape in expression position.

- **`{d 'yyyy-mm-dd'}`** and **`{ts 'yyyy-mm-dd hh:mm:ss'}`** → a `datetime` literal (the string coerced via `Cast.ApplyCoercion`); a date-only string lands at midnight.
- **`{t 'hh:mm:ss'}`** → a `datetime` on the **current date** at the given time — matching SQL Server 2025's time-escape semantics (probe-confirmed: `{t '12:00:00'}` returns today 12:00, not 1900-01-01).
  A plain datetime coercion of a time-only string lands on 1900-01-01, so the parse re-homes the time onto `DateTime.UtcNow.Date`.
- **`{guid '…'}`** → a `uniqueidentifier` literal.
- **`{fn NAME(args)}`** → the mapped built-in scalar function, parsed as a normal call, its name possibly a word T-SQL reserves (`LEFT`, `RIGHT`, `INSERT`, `USER`, `TRUNCATE`, `CURRENT_TIMESTAMP`).
  ODBC-distinct names are renamed to their T-SQL equivalents: `UCASE`→`UPPER`, `LCASE`→`LOWER`, `LENGTH`→`LEN`, `LOCATE`→`CHARINDEX`, `REPEAT`→`REPLICATE`, `IFNULL`→`ISNULL`, `INSERT`→`STUFF`, `NOW`→`GETDATE`, `ATAN2`→`ATN2`, `DAYOFMONTH`→`DAY`, `USER`→`USER_NAME`, `DATABASE`→`DB_NAME` (`MapOdbcFunctionName`).
  A name already matching a T-SQL built-in (`CONCAT`, `LEFT`, `CEILING`, `ABS`, …) passes through unchanged.
  The functions no T-SQL built-in takes the same arguments as parse as the call real rewrites them to (`ParseOdbcOnlyFunction`): `MOD` as `%`, `TRUNCATE` as `ROUND(x, y, 1)`, `DAYOFWEEK` / `DAYOFYEAR` / `HOUR` / `MINUTE` / `SECOND` / `WEEK` / `QUARTER` as `DATEPART` of that part (so `DAYOFWEEK` and `WEEK` follow `DATEFIRST`), `DAYNAME` / `MONTHNAME` as `DATENAME`, `OCTET_LENGTH` / `BIT_LENGTH` as `DATALENGTH` in bytes and in bits, `TIMESTAMPADD` / `TIMESTAMPDIFF` as `DATEADD` / `DATEDIFF` of an `SQL_TSI_` interval (`SQL_TSI_FRAC_SECOND` counting milliseconds, any other unit Msg 155), `CONVERT(value, SQL_type)` as a `CAST` to the type the ODBC name stands for (`Cast.OdbcConvert` — the character and binary names their 8000-byte form, the date and time names `datetime`, `SQL_DECIMAL` / `SQL_NUMERIC` `decimal(38, 4)`, an unknown name Msg 155), and the clock — `CURDATE` / `CURRENT_DATE`, `CURTIME` / `CURRENT_TIME([p])`, `CURRENT_TIMESTAMP([p])` — as `varchar` text of `GETDATE()`, which `{fn CURRENT_TIMESTAMP()}` is too where the bare keyword is `datetime` (`OdbcClockText`, probed 2026-10-26 against SQL Server 2025).
- **`{oj <join chain>}`** in a FROM clause groups its chain as parentheses do, and any other word there is Msg 155 (`NotARecognizedOdbcOuterJoinOption`).


## The native `REGEXP_*` family (SQL Server 2025)

Seven members ship in the box product, in three shapes.
Probed against a live SQL Server 2025 (17.0.4065.4) reference instance.

| Member | Shape | Signature | Result | Compat gate |
| --- | --- | --- | --- | --- |
| `REGEXP_COUNT` | scalar | `(string, pattern [, start [, flags]])` | `int` | none |
| `REGEXP_INSTR` | scalar | `(string, pattern [, start [, occurrence [, return_option [, flags [, group]]]]])` | `int` | none |
| `REGEXP_REPLACE` | scalar | `(string, pattern [, replacement [, start [, occurrence [, flags]]]])` | input family, container width | none |
| `REGEXP_SUBSTR` | scalar | `(string, pattern [, start [, occurrence [, flags [, group]]]])` | input type | none |
| `REGEXP_LIKE` | **predicate** | `(string, pattern [, flags])` | boolean | **170 only** |
| `REGEXP_MATCHES` | rowset | `(string, pattern [, flags])` | 5 columns | **170 only** |
| `REGEXP_SPLIT_TO_TABLE` | rowset | `(string, pattern [, flags])` | 2 columns | **170 only** |

Implementation: `Parser/Expressions/RegexpScalar.cs` (one node, four kinds), `RegexpLikePredicate.cs`, `Parser/Selection.Regexp.cs`, with `RegexpArguments.cs` holding the shared argument rules and `RegexDialect.cs` the pattern translation.

### `REGEXP_LIKE` is a predicate, not a scalar

`SELECT REGEXP_LIKE('abc', 'a.c')` raises **Msg 156** on real, so the construct binds in the WHERE / HAVING / IF / CASE-WHEN / CHECK grammar (`BooleanExpression.ParseAtom`, beside `CONTAINS` / `FREETEXT` / `UPDATE(col)`) rather than in `ResolveBuiltIn`.
Its arity is enforced by the grammar too — a fourth argument or a bare `REGEXP_LIKE(x)` is **Msg 102** near the offending token, not the scalars' Msg 189.
A NULL in any argument yields UNKNOWN, so `NOT REGEXP_LIKE(NULL, 'a')` doesn't pass either.

The keyword reservation that comes with it is covered in [`grammar.md`](grammar.md#compatibility-gated-reservation-regexp_like).

### Argument rules

**Validation order** (probe-confirmed, and observable because the members differ in which check a caller sees first):

1. Operand **type** — Msg 8116, raised even for a typed NULL (`REGEXP_COUNT(CAST(NULL AS int), 'a')`).
   The string operands take *no* implicit conversion: `REGEXP_COUNT(123, '2')` raises where the rest of the string scalars would render the number.
   The bare `NULL` keyword is accepted (it has no type to reject).
2. **NULL** in any argument → NULL result, before the pattern compiles — so `REGEXP_COUNT(NULL, '(')` is NULL, not a pattern error.
   The one exception is `REGEXP_INSTR`'s `return_option`, where NULL reads as the default 0.
3. Numeric **range** — Msg 19301.
4. **Flags** — Msg 19303.
5. **Pattern** compilation — Msg 19300 / 19307 / 19308 / 19309.

**Operand types are settled while compiling**, argument by argument in written order and ahead of any NULL, so an untaken branch, an empty table and a module body at `CREATE` raise them (probed 2026-10-04 against SQL Server 2025 across every argument position of the seven members; `RegexpArguments.BindText` / `BindFlags` / `BindNumber`):
- The input and `REGEXP_REPLACE`'s replacement take any character string but a legacy LOB, MAX included.
- The pattern takes the same, save that a `varchar(max)` or `nvarchar(max)` one is Msg 8116 naming the type `VARCHAR(MAX)/NVARCHAR(MAX)`, at a state of each member's own: 13 for `REGEXP_COUNT`, 15 for `REGEXP_LIKE`, 17 for `REGEXP_REPLACE`, 19 for `REGEXP_SUBSTR`, 21 for `REGEXP_INSTR`, 23 for `REGEXP_MATCHES`, 26 for `REGEXP_SPLIT_TO_TABLE`.
- The flags take only a bounded `varchar` or `char`: a Unicode one is Msg 8116 naming its type, even as a typed NULL, and a `varchar(max)` one is the MAX refusal at the pattern's state plus one.
  The scalars and the predicate test the type first, so `nvarchar(max)` reports only that; the rowset members test MAX first and report both.
- A start, occurrence, return option or group takes `smallint`, `int`, `bigint` or any character string (converted as the call runs, so `'1.5'` is Msg 245 and `'3000000000'` Msg 248); every other type is Msg 8116 — `tinyint`, `decimal` / `numeric`, `money` / `smallmoney`, `float` / `real`, `bit`, every date and time type, the binary types, `uniqueidentifier`, `sql_variant`, `xml` — even as a typed NULL, while the bare `NULL` keyword passes.
  An expression's type is what counts: `CAST(1 AS tinyint) + 0` is an `int` and answers.
- Every refusal is state 1 for the scalars and the predicate, and 25 for `REGEXP_MATCHES` and 28 for `REGEXP_SPLIT_TO_TABLE`.

**Msg 19301** wording is `'<ARG>' value should be greater than or equal to <min> but '<value>' is provided in '<FUNCTION>' function.`, and real's `<min>` isn't always the bound it enforces:

| Function | Argument | State | Reported min | Enforced |
| --- | --- | --- | --- | --- |
| `REGEXP_COUNT` | `START` | 0 | 1 | `>= 1` |
| `REGEXP_REPLACE` | `START` | 1 | 1 | `>= 1` |
| `REGEXP_REPLACE` | `OCCURRENCE` | 2 | 0 | `>= 0` (0 = every match) |
| `REGEXP_INSTR` | `START` | 3 | 1 | `>= 1` |
| `REGEXP_INSTR` | `OCCURRENCE` | 4 | 1 | `>= 1` |
| `REGEXP_INSTR` | `GROUP` | 5 | 1 | `>= 0` — 0 is the whole match |
| `REGEXP_INSTR` | `RETURN_OPTION` | 6 | 0 | exactly `{0, 1}` — 2 is rejected with the same "greater than or equal to 0" text |
| `REGEXP_SUBSTR` | `START` | 7 | 1 | `>= 1` |
| `REGEXP_SUBSTR` | `OCCURRENCE` | 8 | 1 | `>= 1` |
| `REGEXP_SUBSTR` | `GROUP` | 9 | 0 | `>= 0` |

**Flags** are exactly `c` (case-sensitive, the default), `i`, `s` (dot matches newline), `m` (multiline).
Oracle's `x` is **not** accepted.
The match is case-sensitive (`'I'` is rejected) and the characters apply left-to-right, so `'ic'` ends case-sensitive and `'ci'` case-insensitive.
Anything outside the set raises **Msg 19303**, which quotes the *whole* flags string rather than the offending character: `Invalid flag provided. 'imsxc' are not valid flags. Only {c,i,s,m} flags are valid.`

**Arity** is Msg 189 with the lowercase name — `The regexp_count function requires 2 to 4 arguments.` — for the scalars, with maxima 4 / 7 / 6 / 6.
The two rowset members instead report a TVF's **Msg 313** / **Msg 8144** at state 3.

### Result types

- `REGEXP_COUNT` / `REGEXP_INSTR` → `int`.
- `REGEXP_REPLACE` → the **input's** family at container width (`varchar(8000)` / `nvarchar(4000)`, a `char` / `nchar` input `char(8000)` / `nchar(4000)` with its value unpadded, so its `DATALENGTH` is the value's own; probed 2026-10-19), independent of the replacement's family, with MAX carried through unbounded.
  A grown result **truncates silently** at that width rather than raising Msg 8152.
- `REGEXP_SUBSTR` → the input's own declared width (`varchar(10)` in → `varchar(10)` out; `char(5)` in → `varchar(5)`), MAX carried through.


### Per-member semantics

- `occurrence` is 1-based and counts from `start`; `REGEXP_REPLACE` alone accepts 0, meaning every match.
- Characters are counted whole whatever the collation, an emoji as one and half of one as U+FFFD, which is what comes back of it (probed 2026-12-31 against SQL Server 2025 CU11; up to CU7 at least `REGEXP_INSTR` answered in UTF-16 units).
- `REGEXP_INSTR`'s `return_option` 0 reports the match's first character position, 1 reports one past its last.
  A `group` the pattern doesn't have — or that didn't participate — reports 0; `REGEXP_SUBSTR` reports NULL for the same case.
- `REGEXP_REPLACE`'s replacement uses **Oracle's backslash backreferences**, not `$`: `\1`…`\9` insert a capture group (out-of-range → empty), `\\` is one literal backslash, `$` is literal, and every other backslash escape passes through with its backslash intact (`\n` is two characters, `\0` is two characters).
- A pattern that **matches nothing** has `REGEXP_REPLACE` insert at every position: `REGEXP_REPLACE('abc', '', '-')` and one of `x*` are both `'-a-b-c-'` (probed 2026-12-31 against SQL Server 2025 CU11; CU7 left the text alone for an empty pattern).
- **Collation is irrelevant** to matching: a `CI_AS` column still matches case-sensitively unless the `i` flag says otherwise, and there is no accent-insensitive mode.
  The `i` flag applies Unicode simple case folding (É matches é).

### The rowset members

`REGEXP_MATCHES` projects `(match_id bigint, start_position int, end_position int, match_value <input type>, substring_matches json)`.
Every column is NOT NULL but `match_value`, which is as nullable as the input.
`substring_matches` carries one JSON object per capture group with the group's 1-based `start` and its `length`, `null` members for a group that didn't participate, and — when the pattern has **no** capture group — a single entry for the whole match.

A zero-width match reports the same value for `start_position` and `end_position`, **clamped to the input's length**: `REGEXP_MATCHES('aa', 'a*')` reports the trailing empty match at 2, not 3, and `REGEXP_MATCHES('', '')` reports 0.

`REGEXP_SPLIT_TO_TABLE` projects `(value <input type>, ordinal bigint)`, the value as nullable as the input, and runs on a **different match enumeration than every other member**: a zero-width match landing exactly where the previous match ended is discarded.
That one rule is why `REGEXP_COUNT('aXbXc', 'X*')` is 6 while the same pattern splits into just `a` / `b` / `c`.
Beyond it the algorithm is the familiar one: a separator ending at position 0 contributes no leading empty segment, and a trailing segment is emitted only when the last separator didn't end at the input's end — so `('abc', '')` yields three single-character rows and `(',a,', ',')` yields an empty row on both ends.

A NULL in any argument yields an **empty result set** rather than a NULL row.
Both compose with `CROSS APPLY` / `OUTER APPLY` through the same `ParseLateralFromSource` allowlist `STRING_SPLIT` uses.

### Pattern dialect: RE2, not .NET

The engine underneath the box's `REGEXP_*` members is **RE2**.
Its parser error strings surface verbatim inside real's Msg 19300 wrapper, and its C++ octal quirk reproduces exactly — a bare `\1` is rejected as an unsupported backreference while `\101` parses as octal `A`, which is RE2's C++ `ParseEscape` and not Go's.

.NET's `Regex` accepts a strict superset, so `RegexDialect.cs` walks the pattern and does two jobs at once: raise real's error for what RE2 rejects, and rewrite what the two engines spell differently or *mean* differently.

**Rejected — Msg 19300**, `An invalid Pattern '<p>' was provided. Error '<detail>' occurred during evaluation of the Pattern.`:

| Construct | RE2 detail |
| --- | --- |
| `(ab)\1`, `\1a`, `\8` | `invalid escape sequence: \1` / `\8` |
| `(?=…)` / `(?!…)` / `(?<=…)` / `(?<name>…)` | `invalid perl operator: (?=` / `(?!` / `(?<` |
| `(?>…)` atomic group | `invalid perl operator: (?>` |
| `(?#comment)` | `invalid perl operator: (?#` |
| `(?x)` free-spacing | `invalid perl operator: (?x` |
| `(?P=name)` | `invalid perl operator: (?P` |
| `a++` / `a**` / `a*??` / `a+*` / `a{1,2}*` | `bad repetition operator: ++` / … |
| `?a` / `+a` / `\|*` / `(*a)` / `(?i)*` | `no argument for repetition operator: ?` / … |
| `a{1001}` / `a{2,1}` | `invalid repetition size: {1001}` / `{2,1}` |
| `\K` / `\Z` / `\e` / `\cA` / `\N{…}` | `invalid escape sequence: \K` / … |
| `\x{110000}` | `invalid escape sequence: \x{110000` (real drops the closing brace) |
| `[\b]` / `[a-\d]` | `invalid escape sequence: \b` / `\d` |
| `[z-a]` / `[[:foo:]]` / `\p{Foo}` | `invalid character class range: z-a` / `[:foo:]` / `\p{Foo}` |
| `(?P<>a)` / `(?P<a-b>a)` | `invalid named capture group: (?P<>` / `(?P<a-b>` |

Four structural failures get their own numbers instead: an unclosed group → **Msg 19308** `Missing ')' in the Pattern …`, an unclosed class → **Msg 19308** `Missing ']' …`, a stray `)` → **Msg 19307**, a trailing backslash → **Msg 19309**.
Their states split by member family — scalars and the predicate use one set, the two rowset members another:

| Message | Scalar / predicate | Rowset |
| --- | --- | --- |
| 19300 | 1 | 2 |
| 19307 | 1 | 2 |
| 19308 missing `)` | 1 | 3 |
| 19308 missing `]` | 2 | 4 |
| 19309 | 1 | 2 |

**Accepted, and rewritten for .NET**:

| RE2 construct | Why it needs rewriting |
| --- | --- |
| `$` outside multiline | RE2 anchors at end of text; .NET also matches before a trailing newline, so it becomes `\z` |
| `\d` `\D` `\s` `\S` `\w` `\W` | ASCII-only in RE2, Unicode-aware in .NET — each expands to its explicit ASCII class (`\s` is `[\t\n\f\r ]`, excluding vertical tab) |
| `\b` / `\B` | RE2's word set is ASCII, so each expands to the equivalent lookaround pair |
| `[[:alpha:]]` and the other POSIX names | no .NET spelling; expanded to ranges (negated forms to their complement) |
| `\x{…}`, `\0oo`, `\101` | converted to the literal character |
| `\Q…\E` | no .NET equivalent; each character emitted escaped |
| `(?P<name>…)` | emitted as a plain capture group — the name is unobservable through the SQL surface, which sidesteps .NET's stricter naming rules (RE2 accepts `(?P<1x>…)`) |
| `(?U)` ungreedy | no .NET option; the walk swaps each quantifier's greediness while the flag is in scope |

Everything else — `(?:`, `(?i)` / `(?-i)` / `(?ims:…)`, `\A`, `\z`, `\p{L}` general categories, lazy quantifiers, leftmost-first alternation — means the same thing in both engines and passes through.
Alternation is Perl-style leftmost-first, not POSIX leftmost-longest: `REGEXP_SUBSTR('abc', 'a|ab')` is `'a'`.

**Runaway patterns.** Real's RE2 is backtracking-free, so no pattern can run away there.
The simulator reaches the same guarantee by compiling with `RegexOptions.NonBacktracking` wherever the translation allows it, which is everywhere except the `\b` / `\B` expansions (.NET's non-backtracking engine refuses lookaround).
A 5-second per-match timeout (`RegexDialect.MatchTimeout`) bounds those, surfacing .NET's `RegexMatchTimeoutException` — real has no error to mirror there.
Compiled patterns are cached per translated-pattern-plus-options key, bounded at 512 entries.

#### Divergences

- **RE2 Unicode script names** (`\p{Greek}`, `\p{Han}`) raise `NotSupportedException` — .NET's `\p` covers general categories and named blocks, not scripts, and mapping a script onto a same-named block would be wrong.
  The general categories themselves (`\p{L}`, `\p{Lu}`, …) and `\p{Any}` pass through; a name RE2 itself rejects still raises real's Msg 19300, which is why `RegexDialect` carries RE2's script-name table.
- `sp_describe_first_result_set` on real declares `REGEXP_REPLACE(<char(N)>, …)` as `char(8000)` while the value it returns is only the input's width — internally inconsistent.
  The simulator declares and returns the same.
