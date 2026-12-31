# Collations — per-column declaration, coercibility, Msg 468 / 457 / 456 / 451 / 446 / 4191

Every string-categorized `SqlType` instance carries a `(Collation, Coercibility)` pair.
CREATE TABLE / ALTER COLUMN pin the declared collation at `Implicit` rank onto the column's `SqlType`; values decoded from the column inherit that type instance through row decode, so `SqlValue.CompareTo` / `Equals` / `GetHashCode` honor the declared rules.
Cross-collation operand pairs that can't be resolved by coercibility either report where they arise — Msg 468 (comparison / set ops / LIKE, and any pair of explicit `COLLATE` postfixes) or Msg 457 (a `varchar`-family `+` / `||` / CASE / UNION ALL result) — or travel outward as SQL Server's *No collation* label until something demands a definite collation: Msg 451 at an output column, Msg 4191 at an operation that needs one, Msg 446 at DISTINCT / CONVERT / COLLATE, Msg 456 at an assignment target, Msg 5335 at a deduping set operator.

## Type-side wiring

`VarcharSqlType` / `NVarcharSqlType` / `CharSqlType` / `NCharSqlType` intern per `(length, Collation, Coercibility)` trio via a 3-tuple `ConcurrentDictionary`.
The existing length-only `Get(N)` overloads return the `(N, Collation.Baseline, CoercibleDefault)` variant — matching the literal / parameter / CAST-of-literal contexts that historically didn't pin collation.
New `Get(length, collation, coercibility)` overloads return the column-pinned variant.
The `varchar` / `char` pair intern under `Collation.ForVarcharStorage()`, so a type built from a database or column collation always carries the collation's non-Unicode sort body — a `CHAR(n)` result once compared through the default collation's Unicode weights, ignoring `CHAR(0)` where real's varchar sort doesn't.
The `nvarchar` / `nchar` / `sysname` ones intern under its way back, `Collation.ForUnicodeStorage()`, since one that takes its collation from a `varchar` operand would otherwise compare by the non-Unicode rules: a `varchar` `'æ'` equals `N'ae'` whichever side of the `=` it stands on, and no `varchar` `'ae'` (probed 2026-12-26 against SQL Server 2025).

`TextSqlType` / `NTextSqlType` are interned by collation and rank too, a `text` value encoding in its collation's code page as a `varchar`'s does; the types are told by class, never against `SqlType.Text`.
A collation that reads supplementary characters or is UTF-8 is none of theirs: Msg 4188 for a column or parameter, its database's default included, Msg 4189 for a `CAST` or `COLLATE` (probed 2026-12-28 against SQL Server 2025).
`SystemNameSqlType` interns per collation and rank as `nvarchar` does, and keeps the alias — user type 256 in COLMETADATA and `sp_describe_first_result_set` — through a conversion, a variable, `ISNULL` and a promotion between two sysnames, where a string function's result and a `COLLATE` naming another collation are the `nvarchar(128)` it aliases (`SystemNameSqlType.Recollated`; probed 2026-10-18 against SQL Server 2025).
A `sysname` variable or parameter holds it at a variable's coercible-default rank (`VariableSlot.DeclaredType`), so `catalog_column LIKE @sysname` takes the column's collation rather than raising Msg 468 (probed 2026-10-16 against SQL Server 2025).
A variable's string type takes the current database's collation, as do a module's and a dynamic batch's parameters and a function's result (`Simulation.InDatabaseCollation`; probed 2026-10-18 and 2026-12-27: in a `Latin1_General_CS_AS` database `@a = @b` compares case-sensitively).
`ALTER DATABASE … COLLATE` takes a module's along, and [some objects refuse it](database-options.md#collate-clause).

`SqlType.WithCollation(Collation, Coercibility)` is the virtual that rewraps a string type with new metadata; non-string types return `this`.
Used by `CollateExpression` for the postfix override and by CREATE TABLE / ALTER COLUMN for the column declaration.

## Coercibility precedence

`Coercibility` enum: `CoercibleDefault` (0) &lt; `Implicit` (1) &lt; `Explicit` (2).
Maps to SQL Server's collation-precedence ranks:

| Rank | Source | Wins over |
|---|---|---|
| `CoercibleDefault` | Literal, parameter, CAST of a coercible-default source, system-function result | nothing |
| `Implicit` | Column reference, CAST of a column, computed-column expression | `CoercibleDefault` |
| `Explicit` | `COLLATE` postfix on an expression | both lower ranks |

`Collation.Resolve(SqlType, SqlType)` returns `(Collation, Coercibility)?`: the winning pair when one rank is higher, the shared collation when both are the same rank, `null` when both are the same rank but the collations differ (caller raises Msg 468 / 457) — **except at `CoercibleDefault` rank, where two operands never conflict**.
SQL Server's rules make two coercible-default operands always resolve to the current database's default collation; the simulator doesn't thread the active database collation into this static resolver, so it picks the operand carrying a concrete (non-`Baseline`) collation over the `Baseline` fallback that unpinned system-function results use — equality-neutral for the ASCII identifiers these comparisons overwhelmingly involve.
Without this, a baseline-collated system-function result (e.g. `DATABASEPROPERTYEX(...)`) compared with a database-collation literal under a non-baseline database collation raised a spurious Msg 468 (surfaced by SMO's "Script Table as → CREATE To" against WWI's `Latin1_General_100_CI_AS`).

## Value-side compare path

`SqlValue.CompareTo` / `Equals` / `GetHashCode` route through `this.Type.Collation ?? Collation.Baseline`.
Same-type pairs (which after the interning split are also same-collation pairs) take the fast path.
Cross-type cases flow through `CompareValuesPromoted` (in `BooleanExpression.cs`), which:

1. Rejects a pair the comparison grid refuses — a LOB operand even beside a NULL, any other pair once both values are non-NULL (see [`arithmetic.md`](arithmetic.md#type-pair-legality); the compile-time check has normally raised it already).
2. Runs `Collation.Resolve` for string-string pairs with different types; raises **Msg 468 State 9** on conflict (probe-confirmed wording: `Cannot resolve the collation conflict between "X" and "Y" in the <op> operation.`).
   The check fires before NULL short-circuits, matching real SQL Server (`NULL = NULL` across cross-collation columns also raises).
3. Falls through to `SqlType.Promote` + per-side `CoerceTo` for the value coercion.

The fast path uses `SqlValue.WithType` to re-tag a value with a different `SqlType` instance — used by `CollateExpression.Run` to apply the explicit collation rewrap without re-allocating the underlying string reference.

## Decode preserves column type instance

`VarcharSqlType.Decode` and `NVarcharSqlType.Decode` thread `this` (the actual interned instance) into `SqlValue.FromVarchar(VarcharSqlType, string)` / `FromNVarchar(NVarcharSqlType, string)` rather than the singleton `FromVarchar(string)` overload, so the column's collation/coercibility survives the decode.
The parallel `SqlValue.FromString(type, value)` similarly preserves the target type during cross-string coercion.

`CharSqlType.Decode` / `NCharSqlType.Decode` pass `this` (via `FromChar` / `FromNChar`), so the decoded value carries the column's collation.

## Operator-site enforcement

- **Comparison (`=` / `&lt;&gt;` / `&lt;` / `&gt;` / `&lt;=` / `&gt;=` / `IN` / `BETWEEN` / `ALL` / `ANY`)** — all funnel through `CompareValuesPromoted`.
  Msg 468 with the per-op name (`"equal to"`, `"not equal to"`, `"less than"`, …).
- **`LIKE`** — `LikeExpression.Run` calls `Collation.Resolve(l.Type, r.Type)` on the runtime values' types.
  Replaces the old parse-time `PeelExplicitCollation` walk, which only caught explicit COLLATE postfixes.
  Conflict raises Msg 468 with operator name `"like"`.
  The resolved collation then decides the match itself, every half of it — see [LIKE / PATINDEX matching](#like--patindex-matching) below.
  Compiling the pattern is memoized per node (`LikeMatcher.Cache`, shared with `PATINDEX`) — see [the pattern memo](#the-pattern-compilation-is-memoized-per-node) below.
- **String concat (`+`)** — `Add.StringConcatenation` hands the operand pair to `UnresolvedCollation.Settle`, which either settles it, marks the result unresolved, or raises (see [the propagation rules](#an-unresolved-collation-propagates--coercibilitynocollation)); the `varchar`-family raise is **Msg 457 State 1**, and real calls string `+` *add*.
  `TwoSidedExpression.GetSqlType` runs the same body so the projection schema's result type matches the runtime value's type — RowEncoder rejects mismatched instances, so the GetSqlType / Run paths must stay aligned.
- **ANSI concat (`||`)** — `Concatenate.ResolveResultType` (shared by `Run` and `GetSqlType`) settles the same way naming the **`concat`** operator where `+` names `add` (probe-confirmed both ways).
- **Value-arm unification (`CASE` / `COALESCE` / `IIF`)** — `Expression.PromoteValueArms` folds the arms pairwise through the same seam, naming the **`CASE`** operator, which is what real says for `COALESCE` too (it desugars to a CASE).
  `ISNULL` is the exception that never conflicts: it takes its first argument's collation outright rather than unifying (probe-confirmed — `ISNULL(<CI col>, <CS col>)` returns the rowset), so an already-unresolved argument rides through it.
- **`CONCAT` / `CONCAT_WS`** — `StringConcat.CollationAccumulator` left-folds the string arguments (`CONCAT_WS`'s separator participates like any other; non-string arguments stringify into the accumulated collation and contribute nothing), so the result carries a column's collation instead of the database default.
  An unresolvable fold marks the result rather than raising, for **both** string families — see [Msg 451](#msg-451--the-output-column-message) for where that lands.

## LIKE / PATINDEX matching

`LikeMatcher` compiles a pattern into a segment list — literal runs, `%`, `_`, character classes — and matches it against the subject under the **resolved collation's whole comparison semantics**.
Both front doors share it: `LIKE` / `NOT LIKE` compile anchored at both ends, `PATINDEX` consumes a leading / trailing `%` into the anchoring decision instead (so `PATINDEX('%abc', 'xabc')` reports 2, where the content starts) and reports the match position in UTF-16 units, codepoints under `_SC_`.
The whole model below is probe-confirmed against SQL Server 2025; the matrix lives in `LikeCollationTests`, each case naming its probe row.

**The subject is a sequence of characters, not of UTF-16 units.**
A base character carries its combining marks — `N'e' + NCHAR(0x0301)` matches `N'_'` and not `N'__'`, and so does a halfwidth kana plus its voiced sound mark — while a bare mark, a CR and an LF each stand alone.
Which marks do so goes by the collation's version alone (`WeightlessCharacters.IsStandingMark`, probed 2026-12-30 against SQL Server 2025 over every BMP mark under 13 names): the vowel signs of Thai and most Indic scripts are characters of their own, 117 of them under the unversioned names, the Arabic ones included, 142 under `_90`, 389 under `_100` and 714 under `_140`, so `N'ที่' LIKE N'ท%'` is true everywhere and `N'कु' LIKE N'क_'` from `_90`.
From `_100` a pattern that is a literal and one `%` may end ahead of a mark, `N'e' + NCHAR(0x0301) LIKE N'e%'`, as no other pattern may, unless the two are a letter of the collation's language — Vietnamese `é`, Hungarian `ű`, a Hindi consonant and its anusvara under Indic_General (`Collation.IsLetterOfItsOwn`, compared over half a million letter and mark pairs for each of 45 names) — and under any name marks behind a `%` with no letter to ride on match as if they weren't there: `N'abc' LIKE N'%' + NCHAR(0x0301) + N'%'` is true.
The mark splits off straight after the letter it stands on, not after another mark, and only where the pattern's last letter is written in the same case and width: a decomposed `café` is `LIKE N'CAFe%'` and not `LIKE N'cafE%'` (probed 2026-12-30 against SQL Server 2025).
Every boundary the match lands on is a character boundary, which is what makes `PATINDEX(N'%e%', N'Xe' + NCHAR(0x0301) + N'Y')` answer 0 under an accent-sensitive collation: the base `e` alone isn't a character there.
A **surrogate pair** reads three ways, and the collation's vintage picks (`Collation.SurrogateMatching`, derived in the name parser):

| Collation | `emoji LIKE N'_'` | `emoji LIKE N'__'` |
|---|---|---|
| unversioned — the `SQL_*` family and the pre-100 Windows names | no | no |
| versioned (`_90_`, `_100_`) and every binary collation | no | **yes** |
| supplementary-character-aware (`_SC`, v140+) | **yes** | no |

A literal still matches the pair under all three, and so does `%`.

**A literal run compares by [weight](#how-text-is-weighed)**, and what it consumed of the subject is what its elements took: five UTF-16 units for a four-unit run when an accent-insensitive `cafe` eats a following combining mark.
So `N'café' LIKE N'cafe%'` matches under `_CI_AI`, a decomposed subject matches a composed pattern, and `_KS_` / `_WS_` stop the kana and width folding exactly as they stop it for `=`.
Turkish is why the ordinal fast path below has to be proven rather than assumed: `N'I' COLLATE Turkish_CI_AS LIKE N'i'` answers no.

**A character class is ordered by the collation.**
A range tests `Collation.Compare` and a single member tests `Collation.Equals`, so `[a-c]` under `Latin1_General_CS_AS` holds `A` and `B` but not `C` (the collation interleaves the cases), `á` falls inside `[a-c]` under an accent-*sensitive* collation, and a fullwidth `５` falls inside `[0-9]` even under `_WS`.
A reversed range (`[c-a]`) is unsatisfiable rather than fatal — `[c-a1]` still matches `1`.
Read by weights (`Collation.IsInClassRange`), a class has rules of its own, probed 2026-12-31 against SQL Server 2025 with 7,000 random classes of `-`, `^`, spaces and letters under seven collations, all alike:
- A range whose upper bound is a `-` with more behind it has none: `[b--^]` holds `b`, all above it but a lone `ー`, and `^`.
- The `-` right behind a range is a member only at the class's end, and one more takes the character after it along: `[a-b-z]` holds `a`, `b` and `z`, and `[a-b--z]` `a` and `b` alone.
- Every more `^` goes with the negating one, so `[^^]` holds everything.
- A mark by itself is below the hyphen and the apostrophe, those below the space, and the space below the rest.
- A ligature stands right behind its first letter written plain and before that letter with an accent, and two of them by their codes: `[a-ß]` holds `s` and neither `ś` nor `æ`, which `[ß-z]` do (the basic plane compared for ten ranges: exact under the names before `_100`, and but for some Arabic ligatures from there on).

To `nvarchar` under a binary name the `]` ending a class also bounds the range a `-` before it opens: `[A-]` holds `A` to `]`, and `[a-]` nothing.
Members are characters, so `[` + `e` + U+0301 + `]` is one member, and to a binary collation two.
A pair is one member under a supplementary-character-aware name, two where each half is a character, and none where the collation gives it no weight, so `LIKE N'%[😀]%'` is true of nothing under the default collation (probed 2026-12-31 against SQL Server 2025).
An empty `[]` never matches, real's silent failure.
An escape inside a class makes the next character an ordinary member, a `]`, `-` or `^` too, and is none itself (`[!%]` holds `%` alone); an escaped member can end a range, but begin one only under a binary name or in a `SQL_` name's `varchar`.
A class without its `]` ends with the pattern, so `LIKE N'%' + N'[ab' + N'%'` finds what ends in `a`, `b` or `%`; under a binary name, and in the `varchar` data of a `SQL_` one, it never matches either (every pattern of up to five parts from three vocabularies compared over eight types and collations, 2026-12-31 against SQL Server 2025).

**Wildcards and the escape character are matched by code point**, never through the collation: a fullwidth `％` is a literal, and `ESCAPE N'e'` makes neither the pattern's `E` nor its `é` an escape.
What an escape protects is still an ordinary literal that compares under the collation.
The escape itself converts to `varchar(1)` whatever its type — `ESCAPE 1` is `'1'`, a date escapes with its first character, and `ESCAPE 1.5` or a `money` raises that conversion's own overflow (Msg 8115 / 234) — and a NULL escape escapes nothing; a `sql_variant` or `xml` in any of the three slots is Msg 8116 against the "like function" (probed 2026-09-25 against SQL Server 2025).

**Trailing-space slack is the non-Unicode family's.**
A subject may carry trailing U+0020 the pattern didn't consume — `'x  ' LIKE 'x'` — but a single `nvarchar` / `nchar` operand makes the comparison Unicode and the slack disappears: `N'x  ' LIKE N'x'`, `N'x  ' LIKE 'x'` and `'x  ' LIKE N'x'` all answer no.
The rule is the operand types', not storage's, so a `char(10)` holding `'x'` matches `'x'` and an `nchar(10)` doesn't, and a `char(10)` subject against an `nvarchar` pattern doesn't either.
The pattern's own trailing spaces are significant in every case, and `PATINDEX` takes the same rule wherever its match has to reach the subject's end.

### Cost, and the ordinal fast path

Matching by weight is more expensive per character than an ordinal compare, so the matcher proves its way onto an ordinal path instead of assuming it.
`Collation.PrintableAsciiFoldsCaseOnly` decides eligibility: across U+0020..U+007E, the collation's equality has to be exactly ordinal equality plus — for a case-insensitive collation — the 26 ASCII letter-case pairs.
It is computed once per collation instance by bucketing the 95 characters through `Collation.GetHashCode` (equal strings hash equally, so only same-bucket pairs can be equal) and checking every collision, plus the 26 pairs directly; `Turkish_CI_AS` fails it, which is the point.
With that established, a literal run whose own window — the run's length plus three characters, so a combining mark or the rest of a `dzs` right after it sends the match back to the weights — is printable ASCII compares with an ordinal `StartsWith`.
Only the `%`-then-literal shape classifies the *whole* subject, because that is what licenses skipping ahead with an ordinal `IndexOf` instead of walking character by character.

Measured on the WWI battery: `UPPER(Description) LIKE 'USB%'` over 228k rows runs **36.7 ms** against the regex engine's 93 ms, and `StockItemName LIKE '%shark%'` 0.14 ms against ~1 ms.

**Nested `%`s match in linear time.**
Each `%` with something after it tries the rest of the pattern at every character boundary on, so k of them nested — `'%a%a%b'`, or one under `PATINDEX`'s search for a start — took n^k steps where real answers at once: `'%a%a%b'` against 2,000 characters took 187 s and `'%a%a%a%b'` against 250 took 23 s, both 0 ms on real (probed and measured 2026-10-25, Release).
A match remembers where each `%`'s failed scans have been (`LikeMatcher.Tried`) and stops a rescan where it would retrace one, which changes no answer: the two take 6.7 ms and 1.2 ms, and a differential fuzz of 160,000 subject and pattern pairs, 42,000 of them nested, against the matcher without the memory — weightless characters, combining marks and surrogate pairs under six collations, through `LIKE` and `PATINDEX` — found no difference.

## The character-matching string scalars search under the collation too

`CHARINDEX`, `REPLACE`, `TRANSLATE`, `STRING_SPLIT` (its separator) and the `TRIM` / `LTRIM` / `RTRIM` family (their character set) all match through one primitive, `Collation.IndexOf` in `Collation.Matching.cs`, so the collation decides them the way it decides `=` and `LIKE`.
Which collation is the arguments' own resolution (`StringScalars.CollationFor`), so an explicit `COLLATE` on **any** argument decides the whole call — including `REPLACE`'s replacement and `TRANSLATE`'s translation list, neither of which is ever compared.
The whole model below is probe-confirmed against SQL Server 2025; the matrix lives in `StringScalarCollationTests`, each case naming its probe row.

**Every half the name declares folds.**
`CHARINDEX(N'e', N'café')` is 4 under `_AI` and 0 under `_AS`; `TRANSLATE(N'cafe', N'E', N'Z')` is `cafZ` under `_CI` and unchanged under `_CS`; a fullwidth `ａ` finds a halfwidth `a` unless the name carries `_WS`, and hiragana finds katakana unless it carries `_KS`.
A binary collation folds nothing.

**How much of the subject a match consumes is not the needle's length.**
An accent-insensitive `e` matches a decomposed `e` + U+0301 and eats both code units, so `REPLACE` over a decomposed `café` comes back as a four-character `cafX`.
Each caller applies its own rule to that length, and they genuinely differ:

| scalar | resumes at |
|---|---|
| `REPLACE` | past the whole match — `REPLACE(N'assb', NCHAR(0x00DF), N'Q')` on real is `aQb` |
| `STRING_SPLIT` | one separator character past the match's **start** — the same pair splits into `a` and `sb` |
| `CHARINDEX` | reports the match's start; the position counts UTF-16 units, codepoints under `_SC_` |

**`TRANSLATE` and the `TRIM` family ask a different question**: they walk their input one code unit at a time and ask whether the *character set* holds that character, which is `Collation.IndexOfElement` — a search whose subject is the set.
So a combining mark is its own candidate (a decomposed `café` keeps its mark and only the base letter is substituted or stripped), and `TRANSLATE` substitutes by the **position** the search reports rather than by a member index.
Under an `_SC` collation `TRANSLATE` walks code points instead, in all three arguments: a surrogate pair counts once toward the Msg 9828 length check and maps whole, and a lone half matches only a lone half in the list, never half of a pair (probed 2026-09-25 against SQL Server 2025).
`STRING_SPLIT` likewise takes a surrogate pair as its one-character separator exactly when the resolved collation is `_SC`, whichever argument carries it.

**A weightless needle is not found.**
An empty string, and a bare combining mark under an accent-insensitive collation, match at every position with zero length; real reports not-found for both, so the match length is what the miss is keyed on rather than a special case per caller (`CHARINDEX(N'', N'abc')` and `CHARINDEX(NCHAR(0x0301), N'abc')` are each 0).

**The one-argument `TRIM` / `LTRIM` / `RTRIM` forms are not collation-driven.**
Real strips U+0020 there and nothing else, so an ideographic space survives a bare `TRIM` under the very collation whose two-argument `N' '` set removes it — the one place the two forms disagree, and the reason `StringScalars.TrimSpaces` sits beside `TrimUnderCollation`.

`Collation.IsPrefix` is the same primitive's anchored form, and `LikeMatcher`'s literal runs go through it.
The [ordinal fast path](#cost-and-the-ordinal-fast-path) carries over unchanged: an all-printable-ASCII needle against an all-printable-ASCII subject takes a vectorized ordinal `IndexOf` under the same `PrintableAsciiFoldsCaseOnly` proof, which is every call under an ASCII workload.

## The pattern compilation is memoized per node

`LIKE` / `NOT LIKE` / `PATINDEX` compile a SQL pattern into a `LikeMatcher`: the pattern is walked, the segment list built, and each character class's printable-ASCII bitmap filled with 95 collation comparisons.
Compiling the pattern per row instead costs roughly a microsecond and a few kilobytes each time.
`LikeMatcher.Cache` — one instance on each `LikeExpression` / `PatIndex` node — holds the last compilation and its whole input: the **pattern text**, the **escape character**, and the **resolved collation**.
A literal or a parameter hands out the same pattern for every row of a statement, so one entry is enough; a per-row pattern column misses every time and recompiles exactly as it did before, one reference compare later.

On a 228k-row `WHERE Description LIKE 'USB%'`, per-row compilation measures 285 ms and 782 MB against the memoized 35 ms and 68 MB — and the same scan reading the column and doing nothing else costs 23 ms and 68 MB, so the residual is the matching itself.

The memo is read and written concurrently, because the plan cache shares a node across sessions: the entry is immutable and published through `Volatile`, and two threads racing to fill it compile equivalent matchers.
A `LikeMatcher` is immutable, so matching is thread-safe.

Two of the three key components are per-node stable in every shape reachable through SQL today — the escape character can vary per row (`… LIKE 'A_B' ESCAPE <expression>`), but the resolved collation can't, since every route to a second collation for one node (`COLLATE` postfix, a `CASE` over two differently-collated columns, a set operation) is settled statically or is a Msg 451 / 468 conflict.
The collation stays in the key anyway: the memo's contract is the whole input, not the parts that happen to vary.

## Compile-time binding

Every one of those sites binds at **parse**, so an **empty** rowset raises exactly what a populated one does — real compiles the rule rather than evaluating it, probe-confirmed across SQL Server 2025 on empty tables.

`BooleanExpression.Bind(batch, resolveColumnType)` is the predicate-side counterpart to `Expression.GetSqlType`: it types both operands of each comparison shape and runs `BooleanExpression.RequireResolvableCollation` over the pair — the same body `CompareValuesPromoted` calls per value, so the two phases can't drift.
The comparison subclasses each declare their `OperatorName`, which both phases weave into the message.
Drive sites, all handing over the resolver that scope already had:

| Clause | Where the bind runs | Resolver |
|---|---|---|
| `WHERE` / `HAVING` / `GROUP BY` term / a JOIN's `ON` | `Selection.BuildSqlProjection`, after the projection types | `ResolveColumnTypeAcrossSources` over the FROM sources |
| single-table `UPDATE` / `DELETE` `WHERE` + the `SET` values | `Simulation.Update.cs` / `Simulation.Delete.cs` | `Selection.TargetColumnTypeResolver` (target's columns, or the view's projection) |
| joined `UPDATE` / `DELETE` `WHERE` + the `SET` values | same files | `Selection.ColumnTypeResolverFor` over the parsed sources |
| `MERGE`'s `ON` and each `WHEN … AND` | `Simulation.Merge.cs` | the existing two-sided `ResolveMergeColumnType` |
| a `CASE`'s `WHEN` predicates / compare values | `CaseExpression.GetSqlType` | whatever resolver the enclosing expression got |

A DML predicate parses with its resolver installed as `ParserContext.OuterTypeResolver` (`Selection.ParseAndBindPredicate`), and a JOIN's `ON` with the sources parsed so far (`ParseOnPredicateWithScope`) — the same chaining `ConsumeWhereOrderByWithOuterScope` gives a SELECT's WHERE, and what lets a subquery *inside* one of those clauses resolve the enclosing columns while typing its own projection.
SMO's index-scripting query needs exactly that: it nests `(select min(index_id) from sys.indexes where object_id = tbl.object_id)` inside an `ON`.

The check runs at parse, which a plan-cache hit skips — so a cached plan has to be invalidated when a column's collation changes, and it is: every successful `ALTER` bumps the `Simulation.SchemaVersion` the cache entry is stamped with, so the re-parse picks up the new conflict.

## `COLLATE` postfix

`CollateExpression.Run` rewraps the value's type via `WithCollation(this.ResolvedCollation, Coercibility.Explicit)`.
`GetSqlType` propagates the same override through projection.
A non-string operand — xml and a bare `NULL` included — raises Msg 447 while compiling, and it outranks an unknown collation name's Msg 448, which real raises only over a string (probed 2026-09-26 against SQL Server 2025).

A `varchar` / `char` moved to a collation of another code page converts there and then — best fit, else `?` — so what reads it next sees the converted text: `LOWER(CAST(CHAR(192) AS varchar(1)) COLLATE SQL_Latin1_General_CP437_CI_AS)` is `a`, the `À` having become `A` at the `COLLATE` (probed 2026-09-28 against SQL Server 2025).
A `+` or `||` converts its operand whose collation loses the precedence the same way before the two join (`Add.TextInCodePageOf`), while `CONCAT` and `CONCAT_WS` copy a `varchar` argument's bytes through unconverted, read in the result's code page: over a Greek `s`, `'ßé' + s` is `?eαβ` and `CONCAT('ßé', s)` is `ίιαβ` (probed 2026-10-25 against SQL Server 2025).

Chained `expr COLLATE A COLLATE B` rejects with Msg 156 at parse time (probe-confirmed).
Unknown collation name raises Msg 448 at parse time.

### The postfix on a parenthesized group, in a predicate

`WHERE (a + b) COLLATE X LIKE 'ab%'` reaches the boolean grammar's one ambiguous position: a leading `(` at the predicate-atom level is either a grouped sub-predicate (`WHERE (col = 5) AND …`) or a parens-wrapped *value* on a comparison's left (`WHERE (a + b) = 5`), and `BooleanExpression.LookaheadValueLhs` decides by peeking the single token past the matching `)`.
`COLLATE` belongs in that token set: only a character **value** takes the postfix, and the comparison it belongs to (`= 'x'`, `LIKE 'x%'`, `IN (…)`, `IS NULL`, `BETWEEN`) sits past the collation name, out of the one-token peek's reach — so without it the whole shape read as a boolean group and reported Msg 4145 at the `)`.

Real accepts it in every predicate position — WHERE, HAVING, a JOIN `ON`, a CHECK constraint — over any value expression the parens can hold, a `CASE` and a scalar subquery included, and against every comparison form (probe-confirmed 2026-08-05, including `NOT LIKE` / `NOT IN` / `NOT BETWEEN` and a leading `NOT`).
It refuses the same postfix on a parenthesized *boolean* — **Msg 156** near `COLLATE`, the way it refuses `(a = 'a') LIKE 'x'` (Msg 156) and `(a = 'a') + 1` (Msg 102) — so routing that spelling down the value path costs nothing real accepted.
The simulator reports the same three.

The disambiguation's other guards are untouched: a top-level `,` inside the parens still routes to the boolean-group path so a row constructor reports its own Msg 4145 at the comma, and a second `COLLATE` is the Msg 156 above.

The pseudo-collations **`catalog_default`** and **`database_default`** resolve before the name lookup, both to `context.Batch.CurrentDatabase.Collation` (resolved at parse time to the active database): a non-contained database's catalog collation is its own, so `catalog_default` is not `Collation.Catalog`, the fixed collation of the `_desc` columns below (probed 2026-10-17 against SQL Server 2025: in a `Latin1_General_CS_AS` database `'a' = 'A' COLLATE catalog_default` is false, and in master or tempdb it is master's collation).
SMO's system-configuration query uses `name COLLATE catalog_default` to normalize catalog string columns, an explicit collation that wins over the catalog's implicit one whatever it names.

The **column-definition** COLLATE sites — CREATE TABLE / ALTER COLUMN / `DECLARE @t TABLE` / CREATE TYPE AS TABLE / `#temp` — resolve the same two keywords through the shared `CollateExpression.ResolvePseudoCollationName(name, batch)` seam, which expands both keywords to the active database's collation *name*, storing the concrete name as the column's collation (so `sys.columns.collation_name` reports the resolved name, matching real).
Any other name passes through unchanged to the per-site `Collation.IsRecognized` gate, where a name it doesn't know is real's Msg 448 at state 2, as it is for a postfix `COLLATE` at state 1 (probed 2026-10-01 against SQL Server 2025).
The keyword match is case-insensitive (`COLLATE DATABASE_DEFAULT` works).
Resolution at bind time is plan-cache-safe: column DDL isn't plan-cached, and the cache keys per database regardless.
The SSMS Disk Usage report declares `nvarchar(…) COLLATE database_default` table variables; before this seam those were rejected.

**Probed `database_default` semantics** (SQL Server 2025, distinctive-collation scratch database): `database_default` resolves to the **session** database's collation in *every* context, including `#temp` columns — real does **not** use tempdb's collation there (`SQL_VARIANT_PROPERTY(cast(#t.c as sql_variant), 'Collation')` reports the session DB's collation, not tempdb's).
This matches the simulator's `CurrentDatabase.Collation` resolution exactly.
`catalog_default` resolves the same way in every one of those contexts — a postfix, a comparison, a column definition, `ALTER COLUMN`, a table variable and a `#temp` column — and a `COLLATE catalog_default` over a database-collation column is the column itself in the ORDER token and the column metadata.
Containment isn't modeled, so the contained-database catalog collation never applies.

## Database default and `#temp` inheritance

`Simulation.Create.cs`'s column wiring (shared by CREATE TABLE / ALTER TABLE ADD / DECLARE @t / CREATE TYPE AS TABLE / temp-table paths) resolves the column's pinned collation as: explicit `COLLATE` clause first, else the default of the database its table goes in (`ParserContext.ColumnCollation`, from `ColumnCollationFor`), else the session database's.
A temporary table goes in tempdb, so its columns take tempdb's collation — the server's — whatever database the session is in, and one joined to a table of a database with another collation is Msg 468 unless its column says `COLLATE database_default`; a table created through a three-part name takes its target's; a table variable and a table type take the session database's (probed 2026-10-25 against SQL Server 2025).

## Server-level seed: `Simulation.ServerCollationName`

`Simulation.ServerCollationName` (string-typed `init`-only property, defaults to `SQL_Latin1_General_CP1_CI_AS`) is the seed for every freshly-created `Database`: both the lazy `"simulated"` seed picked up on first `CreateDbConnection` and bacpac imports that don't carry their own collation declaration.
Mirrors SQL Server's `model.collation` role; `init`-only reflects real SQL Server's install-time immutability (the only way to change it on a real instance is the `sqlservr -m -q` rebuild-master dance, blocked outright on Azure SQL).
Setter validates against `Collation.TryGet` and raises `ArgumentException` on an unrecognized name.

Important fidelity edge — the seed knob closes a documented identifier-dict-comparer gap.
Per-database dict comparers (`Database.Schemas`, `Schema.HeapTables`, etc.) are built at `Database` construction time from the seeded collation; `ALTER DATABASE COLLATE` updates `Database.Collation` for future identifier compares but doesn't rebuild the existing dict comparers.
Setting `ServerCollationName` at construction means the dict comparer is right from the start: e.g., `CREATE SCHEMA DBO` on a CS-seeded DB succeeds (both `dbo` and `DBO` coexist as distinct schemas, probe-confirmed verbatim on real SQL Server 2025), whereas the post-hoc `ALTER DATABASE simulated COLLATE SQL_Latin1_General_CP1_CS_AS` path raises Msg 2714 because the stale CI dict comparer still treats `DBO == dbo`.
Coverage: the `ServerCollationName_*` region in `NameComparisonRegimeTests.cs`.

## Result-type collation routing through the active database

`Expression.GetSqlType` takes a `BatchContext batch` parameter (paired with `Expression.Run`'s `RuntimeContext.Batch`), so result types that depend on the active database — notably string-typed scalar function returns and the MERGE `$action` pseudo-column — pin the per-DB collation at both parse-time schema computation and runtime value construction.
The parity contract is preserved: both sides resolve from the same `batch.CurrentDatabase.Collation`.

Sites routed through the active DB collation:
- `CHAR(N)` / `NCHAR(N)` result type (`CharFromCode` / `NCharFromCode`).
- `hierarchyid.ToString()` and spatial / XML method calls that return string-typed values.
- `MERGE … OUTPUT $action` (`Simulation.Merge.MergeActionReference`).
- `sys.fn_listextendedproperty` `value` projection column (`Selection.ListExtendedProperty.cs`).
- `SqlType.PromoteForArithmetic`'s string-concat path derives the result collation via `Collation.Resolve(a, b)` from the operands' coercibility ranks rather than defaulting to `Collation.Baseline`.
- **`CAST` / `CONVERT` to a character type** (`Cast.ResultStringType`, shared by `Cast` and `ConvertExpression` at both `GetSqlType` and `Run`): a **character source** carries its collation and coercibility through; a **non-character source** yields the database default collation with `CoercibleDefault` coercibility.
  So `CAST(int AS varchar)` concatenates and compares cleanly with literals and other database-collation values (was `Collation.Baseline`, which raised Msg 457/468 under a non-baseline database — surfaced by SMO's `'extended_index_' + CAST(i.object_id AS varchar)` and `CONVERT(nvarchar(128), DATABASEPROPERTYEX(...))` patterns).
  Probe-confirmed against SQL Server 2025: `CAST(<char COLLATE X> AS varchar)` keeps `X`; `CAST(<int> AS varchar)` gets the database default.

Probe-confirmed fidelity (real SQL Server CS database): `SELECT IIF(CHAR(65) = CHAR(97), 'eq', 'neq')` returns `'neq'` (literals don't case-fold under CS).
The simulator matches; the `CsDatabase_*CharFunctionResultUsesActiveCollation` tests in `NameComparisonRegimeTests.cs` lock the behavior in.

Sites that intentionally stay on `Collation.Baseline`:
- `SqlType.Varchar` / `NVarchar` pseudo-singletons and `SqlType.GetChar` / `GetNChar` static bridges — type-identity placeholders.
- `text` / `ntext` `Collation` overrides — server-default-only types.
  (Real SQL Server pins these per-database; a per-Simulation routing model is deferred.)
- Error-message type placeholders, dynamic-SQL string extraction, PRINT formatting — collation irrelevant to the surfaced value.
- `Simulation.ServerCollation` initializer — the deliberate anchor for "what does the simulator's hardcoded baseline resolve to."

## Catalog name columns take the database's collation

A database-scoped catalog view's name and text columns read in the collation of the database they are read from, a server-scoped view's (`sys.databases`, `sys.server_principals`, the instance DMVs) in the server's, and the fixed-collation columns below in theirs (probed 2026-10-18 against SQL Server 2025, every modeled view and system function described in a `Latin1_General_CS_AS` database and a default one).
`Schemas/CatalogViewDatabaseCollatedColumns.tsv` lists, per view or function, the columns that take the database's; `CatalogView.ColumnsIn` re-collates them for a read, and a system function's rowset is re-collated as it binds.
So in a case-sensitive database `sys.objects.name` compares case-sensitively and joins a column of that collation, while `sys.objects` against `sys.databases`, `master.sys.objects` or a column in another collation is Msg 468, as on real; `master.sys.objects` read from it keeps master's collation.
A declared view column that takes the database's collation is declared in `Collation.Baseline`, which `ColumnsIn` leaves as it stands in a database of that collation.

## Catalog views pin `_desc` / enum columns to `Collation.Catalog`

`Collation.Catalog` resolves to `Latin1_General_CI_AS_KS_WS`, the collation SQL Server 2025 reports on 425 of its catalog columns — the `_desc` enums, the type codes, `permission_name` — and the one its Msg 451 names when such a column meets a database-collation one (`sys.all_columns.collation_name` and `SQL_VARIANT_PROPERTY(…, 'Collation')`, probed 2026-09-25).
The rest of real's collated catalog columns carry the server collation (`Collation.Baseline`) or a fixed one of their own — `Latin1_General_BIN` for the Service Broker and CLR-assembly names, `Latin1_General_CI_AI` for `sys.spatial_reference_systems`' text — and each declaration names whichever real reports, found by sweeping every view's `sp_describe_first_result_set` against real (2026-09-25); so not every `_desc` column is catalog-collated (the availability-group ones are the server's).
The simulator once pinned `Latin1_General_100_CI_AS_KS_WS_SC` instead — the contained-database catalog collation Microsoft's "Contained Database Collations" doc names — but a non-contained instance never reports it, and the two sort some characters differently, so real's value is the one that matches both the metadata and the behavior.

The catalog-view registrations (across the `BuiltInResources.<Topic>.cs` partials) share `nvarchar60Catalog` / `nvarchar128Catalog` / `charTwo` / `charOne` as `private static readonly` fields in root `BuiltInResources.cs`, all at `Collation.Catalog` + `Coercibility.Implicit`.
Sites that pin to catalog:

- Most `_desc` columns (`type_desc`, `class_desc`, `state_desc`, `temporal_type_desc`, `delete_referential_action_desc`, etc.).
- `sys.database_permissions.permission_name`.
- The `type` / `state` char(1)/char(2) enum-code columns and matching cell-value sites (`fkType` 'F ', `ckType` 'C ', `dfType` 'D ', `pkType` 'PK', `uqType` 'UQ', etc.).
- The null-`_desc` placeholder in `sys.spatial_indexes` (cell carries the catalog tag for visual consistency; row encode/decode routes through the column type anyway).

`Coercibility.Implicit` matches real SQL Server's behavior for explicit-`COLLATE`-pinned columns: catalog-column-vs-literal comparisons resolve under the catalog collation rather than rank-ambiguously.
`RowEncoder.IsCompatibleColumnType` accepts `CharSqlType` / `NCharSqlType` pairs with matching length but differing collation/coercibility (mirroring the existing var-family rule), so cells from `SqlType.GetChar(N)` bridges still flow through the catalog-pinned column types without false rejections.

## String literals carry the active DB collation

`Tokenizer.NextToken` takes a `Collation activeCollation` parameter; `ParserContext.MoveNext` threads `context.CurrentDatabase.Collation` in.
The two string-literal entry points (`ParseStringLiteral` for `'foo'`, `ParseNPrefixedStringLiteral` for `N'foo'`) construct `VarcharSqlType.Get(0, activeCollation, Coercibility.CoercibleDefault)` / `NVarcharSqlType` and tag the resulting `SqlValue` with it.
Other literal kinds (varbinary `0xHEX`, currency `$1.23`) don't carry collation and ignore the parameter.
A `'foo'` body is also read in that collation's code page (`Tokenizer.InCodePage`), so a character the page lacks is its best fit or `?` before the literal reaches anything: `UNICODE('水')` is 63 under Latin1 and 27700 under `Japanese_CI_AS`, and `'水'` stores `?` even into an `nvarchar` column — real's missing-`N` data loss (probed 2026-09-25).

**That is an expression's literal.**
Where the grammar itself asks for one, it keeps its characters whatever its prefix, and the readers take `Literal.Text` rather than its value: `EXEC ('…')`'s statement (`EXEC ('SELECT N''中''')` returns `中`; a variable beside it is of its own type) and `OPENQUERY`'s, `RAISERROR`'s and `THROW`'s message, a column's alias (`AS 'ř'`, `'ř' = 1`), `FOR XML`'s and `FOR JSON`'s names, `XMLNAMESPACES`, a path in the `WITH` list of `OPENJSON` or `OPENXML`, and file and filegroup names.
The name `DBCC` takes, an XML schema collection's text, a mark's description, `PARSE`'s culture and every function's argument are expressions (probed 2026-12-31 against SQL Server 2025).

Effect: `SELECT IIF('A' = 'a', 'eq', 'neq')` on a CS database returns `'neq'` (case-sensitive), matching real SQL Server.
The `CsDatabase_TwoVarcharLiteralsCompareCaseSensitively` / `CsDatabase_TwoNVarcharLiteralsCompareCaseSensitively` tests in `NameComparisonRegimeTests.cs` lock the behavior in.

`ALTER COLUMN` without an explicit `COLLATE` clause preserves the existing column's collation (probe-aligned).
With an explicit `COLLATE`, the new collation pins at `Implicit` rank.

## Parser-driven catalog

`Collation.TryGet(name)` decodes the grammatical shape of a name and constructs the matching instance on demand; results are interned so the same name always resolves to the same reference.
The complete `sys.fn_helpcollations()` catalog ships — 5540 names total (77 SQL_* + 5463 non-SQL_*), probed against SQL Server 2025 and validated against the per-prefix tail-set tables in `Collation.Catalog.cs`.
Names outside the catalog (whether outright misspellings or grammar-valid but never-shipped combinations like `Pashto_CI_AS` or `Latin1_General_140_BIN`) are real's Msg 448 in direct SQL — `ALTER` / `CREATE DATABASE … COLLATE` and a `WITH RESULT SETS` column at state 3 and 2, ending the batch while it compiles (probed 2026-10-21 against SQL Server 2025) — and surface on `BacpacImportResult.Warnings` for BACPAC loads, whose loader checks the name before it emits the statement.

### Architecture

Three files carry the work:

- **`Collation.Catalog.cs`** — data.
  An entry per prefix (`KnownPrefixes`: prefix → human-readable description prefix); 77 SQL_* per-name entries (`SqlServerSortOrders`: full name → sort order number + human prefix); 9 distinct tail-set patterns (`Pattern0Tails`..`Pattern8Tails`) covering every (prefix, version, flag) combination real SQL Server ships across the non-SQL_* family; the 89 non-SQL_* prefixes share these 9 patterns via `PrefixToPattern`.
- **`Collation.Parser.cs`** — `TryParse(name)` tokenizes the suffix from the right, extracts version / code-page / flag bitmask, then validates: SQL_* names against `SqlServerSortOrders`, non-SQL_* names against the prefix's tail-set pattern.
  Description column is generated from the flag bitmask + prefix metadata + (for SQL_*) the baked sort order.
- **`Collation.cs`** — abstract base + the binary bodies (`BinaryCollationBody` for `_BIN`/`_BIN2` with the pre-Bin2 position-0-quirk dispatch, `AnsiBinaryCollation` and `Utf8CodepointBinaryCollation` for the varchar-storage substitutes); `WindowsCollation` and `SortOrderCollation` have [files of their own](#how-text-is-weighed).

### Behavioral notes by family

- **SQL_\* family**: Unicode data by a Windows family's weights, `varchar` data by the [SQL sort order](#the-varchar-data-of-a-sql_-name) where it is modeled.
  Description carries the per-name SQL Server Sort Order number + Code Page (extracted from the `CP*` token).
- **`_BIN`** engages the pre-2005 position-0-codeunit / position-1+-codepoint quirk; `_BIN2` is pure UTF-16 code-unit ordinal.
- **`_UTF8` collations**: storage encoding flips from CP1252 to UTF-8 for varchar/char columns.
  `_BIN2_UTF8` substitutes `Utf8CodepointBinaryCollation` (codepoint-order = UTF-8 byte order) on varchar storage.
- **`_SC_` collations** (and v140+ implicitly): set `IsSupplementaryCharacterAware` on the constructed instance, driving codepoint-aware LEN/SUBSTRING/etc. dispatch (see [`_SC_` function-semantics dispatch](#_sc_-function-semantics-dispatch)).
- **`_AI` flag**: a diacritic folds for every comparison the collation drives — `=`, DISTINCT, ORDER BY, an index seek's range and LIKE alike.
  A name carrying neither `_AI` nor `_AS` is accent-sensitive, the grammar's own default.
  Note what that means for a key: an accent-only variant of an existing value violates a PRIMARY KEY under an `_AI` collation (Msg 2627, probe-confirmed).
- **`_KS_` / `_WS_` flags**: hiragana against katakana, and full against half width, weigh; without them `ア`, `あ` and `ｱ` are one.

## How text is weighed

Every name that isn't binary compares by the weights its family and version have on real, which `Collation.Weights.txt` holds for every character of the BMP (`CollationWeights`, read by `WindowsCollation`).
.NET's `CompareInfo` isn't asked: it orders symbols, scripts and ideographs its own way, equates others, and knows neither the versions nor most of the languages' rules, so that about 11% of random pairs of symbol-laden strings under `French_CI_AS` and 8% under the default collation came out in another order than real's.

**Where the weights come from.**
They were read off SQL Server 2025 by its own answers (swept 2026-12-31, all 141 case-insensitive names): the order of `NCHAR(n) + N'o'` for every `n`, which of those are one letter (`x + N'p'` above `y + N'o'`), the accent each adds (the Hebrew accents weigh 3 to 51, so any sum can be written behind a letter until two are equal), and with the accents evened out the order in case, width and kana.
[`tools/collation-weights`](../tools/collation-weights/README.md) does it again.

**A family is its version's table and a short list.**
Twenty-odd families, French, Greek, Arabic and Thai among them, order all 44,000 characters the unversioned table knows exactly as Latin1_General does, and so do the 59,000 of `_100`; the others place a few letters elsewhere — Swedish `å ä ö w`, Spanish `ñ`, Ukrainian `ь` — which is all a section for one holds, 20 to 1,000 bytes.
Every `SQL_` name's Unicode data is a Windows family's (`CollationWeights.FamilyOf`).
`_90`, `_100` and `_140` each know more characters than the one before; what a version doesn't know [weighs nothing](#characters-real-gives-no-weight-by-collation-version).

**The levels**, each over the whole text before the next:

- **Letters**, which every character with a weight of its own is to the comparison, `$` and `😀` included: `'à' < 'Ao'`, `'#500' < '1'`.
- **Accents**, which add up: `é` is `e` + 12, and so is `e` followed by U+0301, so a letter equals its decomposition where the sums agree and not where real's table has something else (`Ơ` isn't `O` + U+031B).
  French takes the last difference in the text instead of the first.
  An accent-insensitive name skips them, but from `_100` only for the European alphabets: a tone mark on a Thai letter, a Hebrew point or a voiced kana counts under `_100_CI_AI` too.
- **Case**, lowercase first save under Hungarian_Technical, and with it, for a `_WS` name, the width of Latin letters.
- **Small and large kana**, then **hiragana and katakana** for a `_KS` name, then the **width of kana** for a `_WS` one.
- **Hyphen, apostrophe, the soft hyphen and the controls**, which weigh only here: `'coop' < 'co-op'`, `'cant' < "can't"`.

A letter is one or two units of two bytes in a sort key, which `CHECKSUM` folds, so the units are here as well and `CHECKSUM` of any text is real's (compared 2026-12-31 over random strings under every name; `゠` and `ゟ` from `_100` aside).

The shorter text is padded with spaces.
A mark with no letter to be on, at the start or behind a hyphen, is an accent above any letter's.

**More than a character by itself:**

- **Letters of several characters.**
  Czech `ch`, Hungarian `dzs`, Danish `aa` have a place of their own, and are one character to every search: `N'Chata' LIKE N'C%'` is false under `Czech_CI_AS`, `LIKE N'_ata'` true and `CHARINDEX(N'c', N'chata')` 0, while `cH` is two (794 pairs under 141 names).
  Hungarian writes one twice by doubling its first character, `ssz` for `szsz`.
  From `_100` so is a letter the language has apart when written with its mark, `a` + U+0308 for Swedish `ä`.
  A `SQL_` name's `varchar` data has none to a search.
- **Ligatures and the like**, 34 in the unversioned table and 620 from `_100`, most of those Arabic, weigh as their letters: `N'Straße' = N'Strasse'`, `N'ǽ' = N'áé'`, `N'㎡' = N'm²'`.
  A language that has one for a letter keeps it (`Æ` in Danish), and one whose letters would be a digraph is still two letters (`ǳ` in unversioned Hungarian).
  The German phone book has its umlauts for ligatures, `N'Müller' = N'Mueller'`, though not an umlaut written as a letter and a mark.
- **Marks that repeat.**
  `ー` weighs as the vowel of the kana before it, and `ゝ ゞ ヽ ヾ 々 〱 〲` as that kana again, half a step above it, under every name: `N'カード'` sorts with `N'カアド'`.
  Behind anything but kana they repeat that, `N'aー' = N'aa'`.
- **Thai vowels written ahead** of their consonant sort behind it under a Thai name, as a dictionary has it (`กา เก แก ไก ขา`), and the two are one character to a search.

A character with a compatibility form needs no rule: `①`, `Ⅴ` and `℃` have places of their own, and `²` and a fullwidth letter are `2` and the letter in another width.

**Checked** by ranking random strings on both engines under 118 names, over symbols, Latin letters with marks and digraphs, the whole BMP and Japanese, in six combinations of sensitivities: no pair differs but under the names below.

**East Asian orders of ideographs** take a table each, 15 to 120 KB of base64, and eight are embedded: `Chinese_PRC`, `Chinese_PRC_Stroke`, `Chinese_Taiwan_Stroke`, `Japanese`, `Japanese_Unicode`, `Korean_Wansung`, `Chinese_Traditional_Stroke_Count_100` and `Japanese_Bushu_Kakusu_100`.
The others borrow a neighbor's (`CollationWeights.Neighbor`), over their own version's table, with Hangul ahead of the ideographs as real has it from `_90`.
Share of random pairs of strings half of the whole BMP that differ from real (measured 2026-12-31):

| Names | Differ |
|---|---|
| the eight | none |
| `Japanese_XJIS_100`, `_140` | 0.1% |
| `Japanese_90`, `Chinese_PRC_90`, the `_90` stroke names, `Korean_90` | 1–2% |
| `Chinese_Traditional_Stroke_Order_100` | 2% |
| `Chinese_Simplified_Pinyin_100`, `Chinese_Simplified_Stroke_Order_100`, `Chinese_Taiwan_Bopomofo` | 5–6% |
| `Korean_100` | 11–13% |

`Korean_90` also has kana elsewhere, 17% of pairs of Japanese strings.

**Matching.**
`LIKE` literal runs, `PATINDEX` and the [character-matching scalars](#the-character-matching-string-scalars-search-under-the-collation-too) go by the same elements (`TableMatch`): a run matches where its elements equal the subject's at the name's strengths and end on a character's end, so `N'ß' LIKE N'ss'` and `CHARINDEX(N'ss', N'aßb')` find it, and `N'ß' LIKE N's%'` doesn't (probed 2026-10-02).
A search differs from a comparison in this (all probed 2026-12-31 against SQL Server 2025):

- From `_100` it takes no superscript, subscript or circled digit for the plain one, `CHARINDEX(N'2', N'x²')` being 0 where `N'²' = N'2'`; and it does take a wide hyphen or apostrophe for the narrow one, which a comparison there tells apart.
- It takes no mark that repeats a letter for the letter, `N'カー' LIKE N'カア'` being false under `Japanese_CI_AI`, where the two are equal.
- Under about thirty `_100` names it finds no ligature with a letter the language tailors, neither by its letters nor by itself: `CHARINDEX(N'ss', N'Straße')` and `CHARINDEX(N'ß', N'Straße')` are 0 under `Polish_100_CI_AS` (`WindowsCollation.UnseenLigatures`).
  `ゟ` and `ヿ` are such under every name.
- In a character class a ligature matches itself alone, case included, so `N'Æ' LIKE N'[æ]'` is false.
- A needle of nothing but marks is found where the text begins, if a mark is there or on its first letter, whichever marks they are, and nowhere else; marks ahead of a letter in it count for nothing.

**How it runs.**
This is the engine's hottest string path.
A weight is one `ulong`, its letter in the high bits, and a comparison walks both texts once: past what they begin with alike, then character by character as long as each is a letter by itself, noting the first difference at each level below, and element by element (`Cursor`) from the first character that isn't.
Nothing is allocated.
A family's table is 512 KB, built the first time one of its names compares.
Against `CompareInfo` sorting, searching and `REPLACE` over accented text are two to five times as fast (50,000 rows, measured 2026-12-31, Release).

### The `varchar` data of a `SQL_` name

A Windows name's `varchar` data compares as its Unicode data does.
A `SQL_` name's takes its SQL sort order instead (`SortOrderCollation`), 52 for the default collation, 51 for `CP1_CS_AS`, 54 for `CP1_CI_AI` and one of its own for each of the 73 that aren't binary.
A sort order is one number for each byte of the code page, the letter in its low byte and the accent in the high one, or the case with it where the name is case-sensitive, and `CHECKSUM` of the byte is that number, which is how they were read (probed 2026-12-31 against SQL Server 2025; they put 500 strings of random bytes and of letter pairs in the order the server has, under every name).
One `nvarchar` operand has both compared as Unicode, in `LIKE` and the searching functions as in `=`, so `N'Soe%'` finds the `varchar` `'Sœmore'` that `'Soe%'` doesn't; the index is in the other order, so such a `LIKE` scans, as it does on real (probed 2026-12-31).

It is per character, with no minimal-weight characters (`'coop' > 'co-op'`) and `CHAR(0)` below everything:

- The letters of both texts compare first and then the rest of each weight: the accents under sort order 52, the accents and the case, **uppercase first**, under 51 (`ORDER BY` over `a, A, b, B` is `A a B b`, so `MIN` / `MAX` over a pair report `A` / `a`), and only the cedilla under 54.
- `æ`, `œ`, `ß` and `þ` are two letters where the sort order has them so, `æ` and `ß` in most, `œ` and `þ` in a few, and the second has an accent above every real one, so `'ae' < 'æ'` and `'ss' < 'ß'`, which no name has equal.
- Czech, Slovak, Croatian and Hungarian ones have `ch`, `dž lj nj` and `cs dz gy ly ny sz ty zs` for letters in their order, though no search does.
- `CHAR(0)` and the controls weigh below the space, and a shorter string compares as if space-padded, so a control sorts a string *before* its own prefix: `'a' + CHAR(0) + 'b' < 'ab'`, `'a' + CHAR(9) < 'a'`, `CHAR(0) <> ''` (probed 2026-09-26).
  Every other non-binary `SQL_` collation's `varchar` data weights `CHAR(0)` the same way, and so does the matching seam under all of them — `LIKE 'ab'` doesn't match `'a' + CHAR(0) + 'b'`, `CHARINDEX` / `REPLACE` find the NUL (probed 2026-09-28).
  A `LIKE` pattern's literal run that ends in NULs takes exactly that many of the subject's, whatever wildcard follows: `'a' + CHAR(0) + 'b' LIKE 'a' + CHAR(0) + '_'` and `CHAR(0) LIKE CHAR(0) + '%'` are true, and a lone `CHAR(0)` is a character (`LIKE '_'` true, `LIKE ''` false; probed 2026-09-30).
  Unicode data and the Windows collations ignore `CHAR(0)` on real as well.
- The nine `Pref` names (`SQL_Latin1_General_Pref_CP1` / `CP437` / `CP850`, `Danish`, `Icelandic`, `Scandinavian`, `SwedishPhone`, `SwedishStd`, `AltDiction`) compare equal across a case pair in every operator, yet their `varchar` data sorts the pair uppercase first, at the first character the spellings differ in (`AB`, `Ab`, `aB`, `ab`), while their `nvarchar` data doesn't (probed 2026-09-29 against SQL Server 2025 across all nine).
  The preference is only a **final tiebreak**: it applies once every `ORDER BY` key ties, so a later key outranks it (`ORDER BY v, id` keeps `id` order across a pair), it reverses under `DESC`, and it decides a `TOP … WITH TIES` boundary, where `RANK` / `DENSE_RANK` peers and equality still see one value.
  `Collation.PreferenceCompare` carries it, and `SortOrderKeys` (the sort-site sibling of `CompareOrderKeys`), `STRING_AGG` / `JSON_ARRAYAGG`'s `WITHIN GROUP` sort and the top-N heaps apply it; `MIN` / `MAX` keep the first-seen spelling, as real does.
  A `GROUP BY` / `DISTINCT` / `UNION` / `INTERSECT` reports the first-seen spelling here; real reports its uppercase-preferred one while its plan sorts and the first-seen one once it hashes — over a heap of `'a'`, n × `'b'`, `'A'`, both `DISTINCT` and `GROUP BY` answer `A` up to about 760 rows and `a` from about 770 (probed 2026-10-04 against SQL Server 2025).
  **Settled — don't re-pitch:** real itself doesn't guarantee the spelling — its cost model's sort-or-hash choice decides it.

### One order, and hashes that agree

**Which spelling `MIN` / `MAX` / a group key reports.**
Among values the collation calls equal — trailing spaces, case under `_CI_`, `'ก'` beside `'ก '` — real reports the **first one its operator reads**, for `MIN`, `MAX`, a `GROUP BY` key, `DISTINCT` and a window's `MAX … OVER`, serial stream or hash aggregate alike; the simulator's aggregators keep the first too (probed 2026-09-29 against SQL Server 2025 over heaps, clustered and indexed tables in four collations and four string types).
So the spelling is decided by the order rows reach the operator, and wherever real's plan sorts first, by its **Sort operator's order among ties**, which isn't stable: `ORDER BY g` over a heap whose `g` values run `1, 0, 1, 0, 0, 1, 1, 1, 1` returns the first `1` row last.
So a grouped `MAX` over tied spellings can report another one than real's; a parallel plan's choice is nondeterministic on real itself.
Not modeled yet: the tie order itself is ([`query.md`](query.md#rows-an-order-by-ties)), but `MIN` and `MAX` don't read their rows in it.

`Equals` is `Compare == 0` behind an ordinal shortcut, and `GetHashCode` mixes the letters and, under an accent-sensitive name, their accents, leaving out the spaces at the end and what is only looked at last.
Every character has one weight whatever it is compared with, so the order is one total order, which an index's key order, a sort and a seek's binary search all assume.
`CollationHashConsistencyTests` (Tests.Internal) guards both, and that the short way through plain text answers as the long one.

Downstream effect: every hash container keyed by the collation folds alternate spellings — fullwidth / decomposed references to user tables, schemas, and procedures resolve (`Database.Schemas`, `Schema.HeapTables` / `Procedures`), EXEC duplicate-named-argument detection folds (`@a` + fullwidth `@ａ` → Msg 8143 echoing the first-seen spelling), and GROUP BY / DISTINCT buckets fold data-level variants (`N's'`, `N'ｓ'`, `N'S'` → one group — probe-confirmed).
Coverage: the `Regime1_*` fullwidth/decomposed tests in `NameComparisonRegimeTests.cs`.

## Whose collation a name compares under

Two names are one where the database's collation has them equal.
Under `Latin1_General_CI_AS`, the default and every other case-insensitive, accent-sensitive one without letters of its own, that is what `BuiltInToken` answers, `[Grösse]` naming the column `Größe` included.
An accent-insensitive database crosses accents (`select prenom` reads `prénom`), a Turkish one tells `ID` from `id`, a German phone book one has `Mueller` for `Müller`, and a case-sensitive or binary one tells case apart (probed 2026-12-31 against SQL Server 2025 in databases of ten collations; `DatabaseCollationNameTests`).
Whose collation that is, probed 2026-12-28 in `Latin1_General_CS_AS` databases beside case-insensitive ones (`CaseSensitiveDatabaseTests`):

- **A column** compares under the collation of the database its table, view or function is in, whatever database reads it: `select ID from cs.dbo.t` is Msg 207 from a case-insensitive database, where `ci.dbo.t` answers it from a case-sensitive one.
- **A temporary table's, a table variable's and a table type's columns** are tempdb's and tell no case apart, so `create table #t (a int, A int)` is Msg 2705 where the table itself could be created.
  So is the temporary table's own name, as a qualifier too.
- **An alias** — a table's, a column's, a CTE's, a window's, a derived table's columns — compares under the current database's, as do a rowset function's columns (`OPENJSON`, `STRING_SPLIT`, `OPENXML`, `CHANGETABLE`, `CONTAINSTABLE`) and a savepoint's name.
- **`INSERTED`'s and `DELETED`'s columns** in an `OUTPUT` clause tell no case apart where either the written table's database or the current one doesn't: from a case-insensitive database, `inserted.A` of a table with `a` and `A` is whichever comes first, though `SET A = …` beside it writes `A`.
- **A `MERGE`'s aliases** are the current database's and each side's columns their own database's.
- **A linked server's table's columns** follow the database it is in (unprobed).
- **A system object** is spelled as it ships, its schema too (`sys.Objects`, `SYS.objects` and `information_schema.tables` are Msg 208), in the database the reference lands in; its columns tell no case apart.
- **The language's own words** never compare under a collation, contextual ones (`TIES`, `WINDOW`, `TABLESAMPLE`'s, `{fn …}`'s), `public` and a `GOTO`'s label included.

How it is carried: `Database.Naming` is the collation where it compares names otherwise than `BuiltInToken` (`Collation.NamesPlainly`) and null everywhere else, so an ordinary database pays one null test.
A name written in a query holds its database's (`MultiPartName.LeafIs` / `QualifierIs`), a source its columns' (`FromSource.IsColumn` / `IsNamedBy`), and a table or view its own (`HeapTable.Names`, `View.Names`).
A reference the engine builds to a source's own column, as `*` expands to, is `MultiPartName.Exact` and binds by its spelling alone, or `*` over `d1` and `D1` reads one of them twice.
Compare a written name through one of those, never through `CurrentDatabase.Collation`, which is right only for an object of the current database, and a word of the language through `BuiltInToken`.

### Divergences

- The columns of a `MERGE`'s joined `USING` side all compare as its first case-sensitive source's do.
- In a case-insensitive database real keeps apart two columns selected from a case-sensitive one that differ in case, through a derived table or `SELECT INTO`; here they are a repeated name.
- `sp_set_session_context`'s keys fold as in a case-insensitive database.

## Name regimes outside the database collation

Two more surfaces do **not** follow the database collation (both probe-confirmed on a real `SQL_Latin1_General_CP1_CS_AS` database):

- **A variable's name**, a table's or a cursor's too, compares as under the default collation in every database: `declare @vx int; set @VX = 5` succeeds on a CS database, as does fullwidth `@ｖx` for `@vx`, `@strasse` is `@straße`, and `@e` isn't `@é` even in an accent-insensitive one (`BatchContext.VariableNameComparer`).
  Note the contrast: *named-argument-to-parameter matching* (`exec p @A=1` against declared `@a`) **does** follow the database collation — on the CS database the case-flipped name doesn't bind (Msg 8144 too-many-arguments for sp_executesql).
- **Temp-table names** stay case-insensitive on a CS database (`#zzc` ≡ `#ZZC`), consistent with tempdb's server-collation inheritance.

Related tokenizer rule: combining marks are identifier *continuation* characters (`IdentifierCharacters`) — a decomposed spelling (`zzcafe` + U+0301) both tokenizes and resolves against a composed `zzcafé` table on the live server (probed); resolution comes free from the NFC step in hash canonicalization plus the inner equality.

### Fixed tokens: `BuiltInToken`

Spec-defined strings that no `ALTER DATABASE COLLATE` reaches — the `INSERTED` / `DELETED` pseudo-tables, `OBJECT_ID`'s type-filter codes, `sp_addextendedproperty`'s argument names and level-type values — match through `BuiltInToken` rather than through any `Collation`.
It compares as the default collation does (`Collation.Baseline`), so those sites keep matching a wrong-case or fullwidth spelling (`'u'`, `ｉnserted`, `'ｓchema'`) even on a case-sensitive database — probe-confirmed, and covered by the regime-1 tests in `NameComparisonRegimeTests`.

Most calls answer without reaching that comparison.
When **both** operands consist only of ASCII alphanumerics, an ordinal-ignore-case compare gives the same answer and stands in; anything else falls back to the collation.
The equivalence holds over that range because each ASCII alphanumeric carries its own primary collation weight, case is the only difference the collation erases, and none of them participate in a contraction, an expansion, or a zero weight.
Both characters that break it are outside the range and both are load-bearing here, which is why the guard is alphanumerics rather than "is ASCII": a **fullwidth** `Ｓ` matches an ASCII `S`, and a character the unversioned table doesn't know carries no weight at all, so `a` + U+0378 is `a`.
`BuiltInTokenComparisonTests` pins the equivalence exhaustively over one- and two-character words and pins both fallback shapes.

`GetHashCode` stays the collation's for every input, because equality reaches *across* the shortcut boundary — an in-range `SCHEMA` equals an out-of-range `ｓchema` — so only a width- and case-folding hash keeps the pair in one bucket.
That is also why a `Frozen*` collection keyed by `BuiltInToken.Comparer` is the wrong shape for a small accept-list: its hash per lookup costs more than walking the whole list of candidates (measured at roughly 62 ns against 36 ns for a twelve-entry walk).
`ObjectId.ClassifyTypeFilter` is the pattern to copy where a value is matched against many codes — classify once into a discriminator, then dispatch on that.

**Choosing a matcher.**
The three matchers, in cost order: a `switch` over string constants or `string.Equals(…, Ordinal[IgnoreCase])` (~1 ns, and a miss against a differently-sized literal is only a length check), `BuiltInToken`, and a `Collation` (the database's own semantics, mandatory for user identifiers).
Pick by the semantics the site needs, then keep the shape simple, because the measured traps run the other way from intuition:

- A short chain of ordinal compares **beats** a `Frozen*` lookup; hashing pays off at `ResolveBuiltIn`'s scale (~300 entries), not an accept-list's.
- Uppercasing into a `stackalloc` span to reach a span `switch` (the SSS003 / SSS007 shape) may cost more than the chain it replaces at accept-list size; it too earns its keep across `ResolveBuiltIn`.
- What does cost is **materializing a string to feed a lookup** when the token already exposes `Source` as a span (`Frozen*.GetAlternateLookup<ReadOnlySpan<char>>` is the fix), and **repeating a compare per row** that a parse-time discriminator settles once (`XmlMethodCall`'s `XmlMethod`, `ObjectId.ClassifyTypeFilter`).

These compares sit behind the memo layers (`SourceColumnMemo`, the plan cache), so none of it moves a realistic query measurably; treat it as allocation and clarity work, not throughput work.

## Characters real gives no weight, by collation version

A code point real's weight table has nothing for is **ignorable**: `N'a' + NCHAR(0x0378) + N'b' = N'ab'` under every non-binary collation.
Which code points those are depends on the collation's **version alone** — the unversioned names (the `SQL_*` family included), `_90`, `_100` and `_140` — and not on language, case, kana or width; an accent-insensitive name adds the marks it folds (probed 2026-09-29 against SQL Server 2025 by testing all 65,536 BMP code units under 31 names).
The sets shrink as the tables grow: 21,229 code units under the unversioned names, 13,414 under `_90`, 5,838 under `_100` and 3,373 under `_140`, so `N'Ә'` (U+04D8) is ignorable before `_90` and `N'Ͱ'` (U+0370) before `_140`.
Surrogates split the same way: an unversioned name ignores every surrogate code unit, a supplementary character included, while `_90` and later weigh each half of a pair by itself but for the first halves U+D880..U+DB7F, which weigh nothing.
So a supplementary character orders by its code point, after every alphabet, and names that start with an emoji sort last: U+10000 to U+1FFFF before Hangul and the ideographs, plane 2 and the planes 15 and 16 after them, and a character of the planes 3 to 14 by its second half alone, U+30000 equal to U+40000 and between U+1FFFF and Hangul (probed 2026-12-31 against SQL Server 2025, 400 random strings under nine names).
Unless the name is supplementary-character-aware, a search and `LIKE` find half of a pair too: `CHARINDEX(NCHAR(0xDE00), N'a😀')` is 3 under `Latin1_General_100_CI_AS` and 0 under its `_SC` form.
`PATINDEX` answers the position of the first character that weighs something, save for a pattern that starts with a literal or is all `%`: `N'%b%'` is found at 2 in `NCHAR(888) + N'b'` and `N'b%'` at 1.

The sets come with the [weights](#how-text-is-weighed), and a search sees through such characters:
- A needle that is all such is found only where the search begins, if that weighs nothing either: under the default collation `CHARINDEX(N'😀', N'👍 hi')` is 1, and 0 in `N'hi 👍'` (probed 2026-12-31).
- What stands right after a match is not the match's, so `REPLACE(N'a 😀', N' ', N'_')` keeps its emoji under the default collation, but for U+0E4C and, by version, four more (`WeightlessCharacters.GoesWithMatch`); a needle that ends in such a character, or is a bare mark, takes them all.
- A match begins at the first character of it that weighs, so `CHARINDEX` of `NCHAR(888) + N'b'` in `N'a' + NCHAR(888) + N'b'` is 3 (probed 2026-12-31 against SQL Server 2025).

`LIKE`'s `_` doesn't count an ignorable character as one of its own: it rides with the character before it, or at the start with the one after, so `N'a' + NCHAR(0x0378) + N'b' LIKE N'a_b'` is false and `LIKE N'ab'` true, `NCHAR(0x0378) + N'b' LIKE N'_b'` is false, and `N'a' + NCHAR(0x0378) LIKE N'a'` true — the same for U+200D and for a NUL in Unicode data, while a minimal-weight `NCHAR(1)` is a character (`LIKE N'a_b'` true).
With no character to ride with, a subject made only of ignorables reads as empty: `NCHAR(0) LIKE N''` and `NCHAR(0) + NCHAR(0x200D) LIKE N''` are true, `NCHAR(0) LIKE N'_'` and `LIKE N'[^a]'` false (probed 2026-09-30 against SQL Server 2025).
The same holds for `varchar` data under the Windows collations, whose `CHAR(0)` is ignorable too (`('a' + CHAR(0) + 'b') COLLATE Latin1_General_CI_AS LIKE 'a_b'` is false).
A grid of U+0000, U+0001, U+00AD, U+200B, U+200D and U+0378 in and around subjects and patterns, under unversioned, `_100`, `_140`, `SQL_`, UTF-8 and binary names, matches real in both types.
Not modeled yet: U+FFFF makes `LIKE N'%' + NCHAR(65535) + N'%'` false on real even over a subject holding it, where it is true here; `N'a' + NCHAR(65535) + N'b' LIKE N'a[^x]b'` is false on both (probed 2026-10-19 against SQL Server 2025).





## Binary collation storage-aware dispatch

`Latin1_General_BIN`, `Latin1_General_BIN2`, and `Latin1_General_100_BIN2_UTF8` each carry two comparer bodies and dispatch on the column's storage type via `Collation.ForVarcharStorage()`.
The virtual returns `this` by default; binary collations override to point at a storage-flavored sibling.
`VarcharSqlType.WithCollation` and `CharSqlType.WithCollation` call it at column-pin time; `NVarcharSqlType` / `NCharSqlType` don't substitute (UTF-16 storage matches the UTF-16 code-unit-order body).
Substituted siblings share the same `Name` so catalog views report one collation name and `Collation.Resolve` treats them as the same collation for cross-operand coercibility.

| Outer collation | nvarchar / nchar body | varchar / char body |
|---|---|---|
| `Latin1_General_BIN` | `BinaryCollation` via `StringComparer.Ordinal` at position 0; codepoint-combining at position 1+ (see "pre-2005 _BIN" note below) | `Cp1252BinaryCollation` — CP1252 byte sequence compare |
| `Latin1_General_BIN2` | `BinaryCollation` via `StringComparer.Ordinal` (UTF-16 code-unit ordinal throughout) | `Cp1252BinaryCollation` |
| `Latin1_General_100_BIN2_UTF8` | `BinaryCollation` (UTF-16 code-unit ordinal — `_UTF8` is a no-op on nvarchar storage) | `Utf8CodepointBinaryCollation` — codepoint-order compare (≡ UTF-8 byte order, ≡ surrogate-pair-combined scalar order) |

The three varchar bodies pairwise diverge on the same 0x80-0x9F window: codepoints whose CP1252 representation lands in that range scatter across the BMP — `€` U+20AC → CP1252 0x80, `ƒ` U+0192 → 0x83, `Ÿ` U+0178 → 0x9F, `‚` U+201A → 0x82.
CP1252 byte order, UTF-8 byte order, and UTF-16 code-unit order give three different rankings for any set spanning that window.
Probe-confirmed against SQL Server 2025: `varchar BIN2` of `{Z, €, ƒ, NBSP}` sorts Z, €, ƒ, NBSP (CP1252 byte order); same data on `varchar BIN2_UTF8` sorts Z, NBSP, ƒ, € (codepoint = UTF-8 byte order).

**Guard — nvarchar `_BIN2` is UTF-16 *code-unit*, not code-point; don't "fix" it.**
Microsoft's `_BIN2` documentation describes the ordering in code-point terms, which invites a well-meaning correction toward 32-bit scalar comparison.
Empirically (probed on SQL Server 2025) the box compares UTF-16 code units — i.e. surrogate pairs are compared as their two 16-bit halves, not as the combined scalar.
So `(nchar(0xD83D)+nchar(0xDE00)) < nchar(0xE000)` is **true** under `Latin1_General_BIN2` (emoji U+1F600 sorts before U+E000 because the high surrogate 0xD83D < 0xE000), even though the scalar 0x1F600 > 0xE000.
`StringComparer.Ordinal` is UTF-16 code-unit comparison, so `BinaryCollation` over `Ordinal` is byte-exact for nvarchar BIN2 *including* emoji / supplementary chars — adding code-point logic would break currently-correct behavior.
(The varchar `_BIN2_UTF8` substitute *is* codepoint-ordered, because UTF-8 byte order equals surrogate-pair-combined scalar order — that's the one place the two coincide.)

## Storage code page

`varchar` / `char` store through the collation's **own ANSI code page**, not CP1252 for everything.
`Collation.AnsiCodePage` carries it (what `COLLATIONPROPERTY(name, 'CodePage')` reports), and `Collation.StorageEncoding` is the matching encoder, interned per code page by `Collation.AnsiEncoding` with an `EncoderReplacementFallback("?")` so an unrepresentable character narrows to `?` the way real does rather than throwing.
Resolution lives in one place — `Collation.Parser.cs`'s `ResolveAnsiCodePage`, shared by `CreateInstance` and `TryGetMetrics` so storage and the catalog can't disagree: `_UTF8` → 65001, else a `CPnnn` name token (the SQL_\* family carries its page there — `CP1` = 1252, `CP850` = 850), else the per-prefix registry in `Collation.LcidCodePage.cs`.

Verified exhaustively: all **5540** names from `sys.fn_helpcollations()` report the same code page as the reference server, and storage bytes + `DATALENGTH` + `LEN` match byte-for-byte across one representative collation per code page (1250, 1251, 1252, 1253, 1254, 1255, 1256, 1257, 1258, 874, 932, 936, 949, 950, 850, 437).

- **The byte budget is the code page's.**
  `varchar(N)` counts N **bytes**, so under a DBCS page fewer characters fit: five CP932 kana need ten bytes, and `varchar(5)` holds two.
  `Simulation.Coerce.EnforceMaxLength` measures with `GetByteCount`, and `Collation.ClipToByteBudget` does the clipping wherever a value is cut down — CAST/CONVERT to a narrower target, Msg 2628's `Truncated value:` prefix, a write under `SET ANSI_WARNINGS OFF` (which truncates where it would raise Msg 2628), and the `ALTER COLUMN` narrowing scan.
  It never splits a multi-byte character (or a surrogate pair), matching real: `CAST(<five kana> AS varchar(5))` yields two kana / four bytes, and the Msg 2628 text reports `'こん'`.
- **String functions stay character-based.**
  `LEN`, `LEFT`, `RIGHT`, `SUBSTRING` count characters while `DATALENGTH` and the declared width count bytes — so `LEFT(v, 2)` over CP932 kana is two characters and four bytes.
- **`ASCII` reads the argument's code page**, first byte only: `Ğ` under Turkish is 208 (CP1254), `こ` under Japanese is 130 (the CP932 lead byte).
  `UNICODE` is code-point based and so is code-page independent.
- **`CAST(varchar AS varbinary)` renders the stored bytes**, so it agrees with `DATALENGTH` over the same expression.
  This path used `Encoding.Latin1` before, which is ISO-8859-1 rather than CP1252 — it differs across 0x80-0x9F *and* best-fit-folds (`€` → `?`, `Š` → `S`, `—` → `-`), so the default collation returned wrong bytes for its own repertoire.
- **Binary collations byte-compare in their code page** (`AnsiBinaryCollation`), so `Japanese_BIN2` on varchar orders by CP932 bytes.
  Its buffers size by `GetByteCount`, not character count, which a DBCS page would overflow.

### Unicode-only collations — Msg 459

Twelve Windows prefixes have no ANSI code page at all (Assamese, Bengali, Divehi, Indic_General, Khmer, Lao, Maltese, Maori, Nepali, Pashto, Syriac, Tibetan); real reports their `COLLATIONPROPERTY` code page as **0** and rejects them on a char family type with **Msg 459** (Class 16 State 2, batch-aborting — `TRY`/`CATCH` doesn't intercept it):

> Collation 'Assamese_100_CI_AS' is supported on Unicode data types only and cannot be applied to char, varchar or text data types.

`Collation.RejectIfUnicodeOnly` fires from the `VarcharSqlType` / `CharSqlType` constructors — the one chokepoint every char-family pairing interns through, so the check runs once per triple and never on the cache-hit path, and `StorageEncoding` downstream is always code-page-bearing.
`text` needs its own gate at the CREATE TABLE / ALTER COLUMN column sites because it reports the shared `Collation.Baseline` instance rather than interning a per-column type (see [Type-side wiring](#type-side-wiring)).
`nvarchar` under these collations is accepted, as on real.

### UTF-8 storage encoding

Three modeled collations carry UTF-8 as their `StorageEncoding`: `Latin1_General_100_CI_AS_SC_UTF8`, `_CS_AS_SC_UTF8`, `_BIN2_UTF8`.
The encoding is read by `VarcharSqlType.Encode` / `Decode` / `GetVariableByteCount` (and the same trio on `CharSqlType`) at row-encode time, and by `Simulation.Coerce.EnforceMaxLength` for the per-row byte-budget check.
Net effects:

- **`DATALENGTH`** returns UTF-8 byte counts (`café` → 5, NBSP → 2, 😀 → 4) on varchar / char columns.
- **`varchar(N)`** budgets N **bytes**, not N characters: `é` (2 UTF-8 bytes) fits in `varchar(2)` exactly; appending one ASCII byte overflows to Msg 2628 / 8152.
- **`char(N)`** pads to N **bytes**: `é` in `char(5)` stores as the 2 UTF-8 bytes + 3 ASCII space bytes (= 5 bytes).
  The padding count is computed against the column's storage encoding via `NormalizeFixedLengthStringToByteCount` in `SqlValue`.
  Truncation walks runes to avoid splitting a UTF-8 sequence mid-codepoint.
- **Sort** behavior is varchar-storage-specific: `BIN2_UTF8` substitutes the `Utf8CodepointBinaryCollation` body (codepoint order); the two `*_SC_UTF8` siblings keep their `CompareInfo`-routed bodies (operate on UTF-16 strings; storage encoding doesn't affect them).
- **`nvarchar` / `nchar` with `*_UTF8` collation** is a partial no-op: storage stays UTF-16 (UTF-8 byte width never materializes), sort body stays the UTF-16-friendly one.
  The `_SC_` flag (on `_CI_AS_SC_UTF8` / `_CS_AS_SC_UTF8`) still affects LEN / SUBSTRING semantics on nvarchar — see [`_SC_` function-semantics dispatch](#_sc_-function-semantics-dispatch).

**Not modeled yet:** a `varchar` literal beyond ASCII compared with a UTF-8 column keeps its code page's bytes on real, which read as UTF-8 are no character, so `WHERE s = 'é'` finds nothing, `s <> 'é'` everything and `s < 'é'` nothing, in `IN`, `NULLIF`, `CASE` and a join on it alike (probed 2026-12-30 against SQL Server 2025).
An `N'é'` literal, a variable, a `CAST`, and a statement simple parameterization takes — `SELECT id FROM t WHERE s = 'é'` alone, but not with a `TOP` — compare as they should; here all of them do.

### Microsoft-docs-vs-real-behavior gap: BIN2 is code *unit*, not code point

Microsoft's [Collation and Unicode Support](https://learn.microsoft.com/en-us/sql/relational-databases/collations/collation-and-unicode-support) page states "In a `BIN2` collation all characters are sorted according to their code points." This is **inaccurate for supplementary characters on nvarchar**.
Empirical behavior on SQL Server 2025 (probed, three routes — `NCHAR`-synthesized, parameter-passed .NET string, raw SQL literal — all agree): BIN2 nvarchar compares UTF-16 16-bit code units, which differs from code-point order when surrogate pairs are involved.

Demo: `(NCHAR(0xD83D) + NCHAR(0xDE00))` (the surrogate pair for 😀 U+1F600) sorts BEFORE `NCHAR(0xE000)` under BIN2, because the high surrogate D83D (0xD83D) < E000 (0xE000) as 16-bit values.
Under code-point order, U+1F600 (0x1F600) > U+E000 would put the emoji last.
Real SQL Server returns the code-unit answer; the simulator's `StringComparer.Ordinal` (which is also code-unit) matches.

Community sources documenting the same gap:
- [Solomon Rutzky — Differences Between the Various Binary Collations (Sql Quantum Leap, 2019)](https://sqlquantumleap.com/2019/03/13/differences-between-the-various-binary-collations-cultures-versions-and-bin-vs-bin2/): "the BIN2 collations, when dealing with NVARCHAR data, sort by code *unit*, not by code *point*."
- [SQLServerCentral mirror of the same analysis](https://www.sqlservercentral.com/blogs/differences-between-the-various-binary-collations-cultures-versions-and-bin-vs-bin2).

This aligns with the [Unicode specification](https://www.unicode.org/versions/latest/) — UTF-16 binary order is not codepoint order when supplementary characters are present.
SQL Server matches the Unicode spec; only its own product docs are out of step.
Don't "fix" the simulator by adding code-point logic — that would introduce a divergence where none exists.

The pre-2005 `_BIN` (not `_BIN2`) variant has a different, real quirk: at position 0 it's code-unit (same as BIN2), but at position 1+ it switches to code-point.
Probe-confirmed via `'Z'+emoji > 'Z'+nchar(0xE000)` returning TRUE under BIN and FALSE under BIN2.
**The simulator models this**: `Latin1_General_BIN.Compare` (the nvarchar body) overrides `BinaryCollation.Compare` to walk the strings with the asymmetric rule — first 16-bit unit raw, then surrogate-pair-combining scalar compare.
`Equals` / `GetHashCode` stay on `Ordinal` because equality of code-unit sequences implies equality of scalar sequences regardless of which rule walked them.

## `_SC_` function-semantics dispatch

`Collation.IsSupplementaryCharacterAware` (virtual, default `false`; `true` for an `_SC` name and for the `_140` names, which are supplementary-aware without the suffix) drives nine functions to switch between UTF-16 code-unit semantics (non-`_SC_`) and Unicode-codepoint semantics (`_SC_`).
Each function reads the dispatch flag off its input value's `SqlType.Collation`, or off the collation its arguments resolve to where it matches one against another, so a postfix `COLLATE …_SC_UTF8` flips the semantic per-call.
Probe-confirmed against SQL Server 2025.

| Function | Non-`_SC_` (code units) | `_SC_` (codepoints) |
|---|---|---|
| `LEN(N'😀')` | 2 | 1 |
| `SUBSTRING(N'😀X', 1, 1)` | lone high surrogate (`0xD83D`) | full emoji (`0xD83D 0xDE00`) |
| `LEFT(N'😀X', 1)` | lone high surrogate | full emoji |
| `RIGHT(N'X😀', 1)` | lone low surrogate (`0xDE00`) | full emoji |
| `CHARINDEX(N'X', N'😀X')` | 3 | 2 |
| `PATINDEX(N'%X%', N'😀X')` | 3 | 2 |
| `REVERSE(N'😀X')` | `X` + low surrogate + high surrogate (split pair) | `X` + full emoji (intact pair) |
| `UNICODE(N'😀')` | 55357 (high surrogate value) | 128512 (U+1F600 codepoint) |
| `STUFF(N'😀X', 1, 1, N'Y')` | `Y` + lone low surrogate + `X` (replaces 1 code unit) | `Y` + `X` (replaces full codepoint) |
| `CAST(N'a😀' AS nvarchar(2))` | `a` + lone high surrogate | `a` |

`SupplementaryCharacters` (in `Parser/Expressions/`) is the count each of them asks, and says what else is one character: in UTF-8 data, and in all data under a version 140 name, a variation selector goes with the character before it, so `LEN` of `'❤️'` is 1 there and 2 in other `nvarchar` data, and a cut to a length keeps the two together.
The cut of a cast, or at 4,000 characters, is whole only from a sized national string; `ISNULL`, a variable and a MAX string part the pair (probed 2026-12-31 against SQL Server 2025).
Half of a pair standing alone becomes U+FFFD in UTF-8 data.
The non-`_SC_` path stays on .NET's native code-unit operations (`string.Length`, `Substring`, `IndexOf`, etc.), which already match real SQL Server's non-`_SC_` semantics.

**Lone-surrogate preservation:** the nvarchar / nchar / sysname / ntext row encoders byte-copy UTF-16 LE directly (`SystemNameSqlType.Utf16LeEncode` / `Utf16LeDecode` via `MemoryMarshal.AsBytes`) instead of routing through `Encoding.Unicode.GetBytes`, which silently rewrites lone surrogates to `U+FFFD` via its `EncoderReplacementFallback`.
Every other place Unicode text meets bytes takes the same helpers — `CAST` / `CONVERT` in both directions, `HASHBYTES`, `COMPRESS`, the `sql_variant` image, the TDS reader and writer and the BCP reader — since real keeps the raw unit through all of them (`CONVERT(varbinary, N'x' + NCHAR(55357))` is `0x78003DD8`, probed 2026-09-25).
Real SQL Server preserves lone surrogates end-to-end (probe-confirmed: `SUBSTRING(N'😀X', 1, 1)` on a non-`_SC_` column round-trips through `sys.columns` storage with the lone high surrogate intact); the byte-copy path keeps the simulator's fidelity bar.



## An unresolved collation propagates — `Coercibility.NoCollation`

A conflict a producing operator can't settle doesn't always report there.
SQL Server's collation-precedence rules define a fourth coercibility label, **No collation**, and an expression carrying it travels until something demands a definite collation — which is then what reports, in its own words.
The simulator models the label as `Coercibility.NoCollation` plus an `UnresolvedCollation` (a `Collation` remembering the conflicting pair and the operator that produced it, interned per triple, every member delegating to the left operand's collation so a marker that escapes the modeled consumers degrades rather than crashes).
`Collation.Resolve` returns the marker for any pairing that touches one, so propagation is the default and each consumer opts into reporting.

### Which producers travel and which report

`UnresolvedCollation.Settle` holds the whole rule for `+` / `||` / `CASE`-arm unification / `UNION ALL`'s per-column unification, all probe-confirmed against SQL Server 2025:

| Operand pair | `varchar` / `char` result | `nvarchar` / `nchar` result |
|---|---|---|
| two `Explicit` postfixes | **Msg 468** naming the operator | **Msg 468** naming the operator |
| an operand already carrying a conflict | **Msg 456** naming the *producing* operator | travels |
| otherwise unresolvable | **Msg 457** naming this operator | travels |

The split is the **result family**, not the operator: a `varchar` carries a code page and can't be materialized without knowing which, so the conversion fails where it stands; UTF-16 needs none, so the conflict rides along.
A mixed `varchar` + `nvarchar` pair promotes to `nvarchar` and travels.
`CONCAT` / `CONCAT_WS` travel for **both** families — they mark the result rather than materializing one, and a `varchar` `CONCAT` reports only when something downstream converts it.
Real spells string `+` as `add`, `||` as `concat`, and upper-cases the set operator.

### Msg 451 — the output-column message

An output column has to name one collation, so a conflict that reaches a projection slot reports **Msg 451 State 1**:

```
Cannot resolve collation conflict between "R" and "L" in concat operator occurring in SELECT statement column 1.
```

Note there's no leading *the* (Msg 468's wording has one), the collation names follow the same right-then-left order every other site uses, the operator named is the one that **produced** the conflict however far upstream, and the tail names the **clause and the 1-based ordinal of the slot being settled**.
`Selection.BuildSqlProjection` checks each bound term via `RequireSettledOutputCollation`:

| Clause | Ordinal (probe-confirmed) |
|---|---|
| `SELECT` | the projection's 1-based position |
| `ORDER BY` | the ORDER BY item's 1-based position, independent of the select list |
| `GROUP BY` | the grouping term's position **plus one** — the grouped projection real builds carries one column ahead of the keys |

**The select list settles last.**
A `WHERE` predicate's Msg 4191, a `GROUP BY` term's Msg 451 and an `ORDER BY` term's all report ahead of it, and an `ORDER BY` naming the conflicted projection column — by ordinal *or* by alias — reports as `ORDER BY statement column <n>` rather than the select list's slot (all probe-confirmed).
So the select-list slot is recorded during the projection loop and raised only once every other clause has bound.

Only a **statement's own** projection names a collation, and two of those don't: an `INSERT … SELECT` source and a `SELECT @v = …` list, where the assignment target supplies one (see Msg 456 below).
A **nested** query — a derived table, CTE, subquery, `EXISTS` body, or a view or inline function inlined into its caller — never settles its own output collation: the conflict travels on in its column's type, and whatever reads that column reports it as its own (probed 2026-09-23).
So `SELECT COUNT(*) FROM (SELECT concat(a, b) x …) d` answers, `SELECT x FROM (…) d` is Msg 451 at the outer select list, `WHERE d.x = 'q'` is Msg 4191, and an `INSERT` or `SET @v = (SELECT …)` reading it is Msg 456.
`QueryScope.NamesOutputCollation` carries the rule.
`SELECT … INTO` is not an assignment in that sense: it has to materialize a column of its own, so it raises.
A column `SELECT … INTO` makes keeps its expression's collation at implicit coercibility, an explicit `COLLATE` included, so a later `col + N'x' COLLATE DATABASE_DEFAULT` binds (probed 2026-10-16 against SQL Server 2025).
Like every other site the check binds at compile time, so an empty rowset and a `CREATE PROCEDURE` whose body carries the conflict both raise, the latter attributed to the module.

### Msg 4191 — the consuming operation reports

An operation that needs a definite collation to do its work reports **Msg 4191 State 9**, naming only itself — not the conflicting pair, and not the operator that produced the conflict:

```
Cannot resolve collation conflict for len operation.
```

The demanding set (probe-confirmed, each naming itself lower-cased): `LEN`, `UPPER`, `LOWER`, `LTRIM`, `RTRIM`, `TRIM` — real's own odd one out, which reports `Trim` capitalized — `SUBSTRING`, `CHARINDEX` and `PATINDEX` (from either operand), `REPLACE`, `REVERSE`, `STUFF`, `LEFT`, `RIGHT`, `SOUNDEX`, `DIFFERENCE`, `TRANSLATE`, `UNICODE`, `STRING_AGG`, the `MAX` / `MIN` aggregates, `LIKE`, and every comparison — which uses the spelled-out vocabulary Msg 468 uses (`equal to`, `not equal to`, `less than`, `greater than or equal to`), with `IN` and `BETWEEN` reporting through the comparison they desugar to.
The gate is `UnresolvedCollation.Require`, reached from `StringScalars.BindArgument` / `BindCoercedArgument` (so the compile-time and per-value paths can't drift, exactly as the Msg 8116 legacy-LOB gate beside it doesn't) and from `BooleanExpression.RequireResolvableCollation`, which both `Bind` and the per-value `CompareValuesPromoted` run.

The complement travels instead: `REPLICATE`, `STRING_ESCAPE`, `QUOTENAME`, `SPACE`, `ISNULL`, `IIF`, a `CAST` to a Unicode target, and a `+` whose other operand is settled all hand the conflict onward — those sites pass `propagatesUnresolvedCollation: true` where they share the bind seam.
`DATALENGTH`, `ASCII`, `COUNT`, `HASHBYTES` and `FORMAT` never look at collation and answer normally.

### Msg 446 — DISTINCT / CONVERT / COLLATE

One message, one State per operation, naming the producing operator and the consuming one together:

| Operation | State | Applies to |
|---|---|---|
| `DISTINCT` | **11** | both families, the projection-level `SELECT DISTINCT` and an aggregate's own `COUNT(DISTINCT …)` |
| `CONVERT` | **20** | a `CAST` / `CONVERT` to a `varchar`-family target (spelled `CONVERT` for `CAST` too); a Unicode target propagates instead |
| `COLLATE` | **6** | a postfix on a `varchar`-family value; on the Unicode family the postfix settles the conflict outright and the statement runs |

A conversion never *resolves* a conflict — it inherits the source's collation, marker included.

### Msg 456 — an assignment target that can't settle it

Which family raises at an implicit conversion is the **source**'s, not the destination's (probe-confirmed): an unresolved `nvarchar` assigns into a `varchar` column silently, where an unresolved `varchar` is refused even assigning into `nvarchar`.

```
Implicit conversion of varchar value to varchar cannot be performed because the resulting collation is unresolved due to collation conflict between "R" and "L" in concat operator.
```

Note the wording differs from Msg 457's in two places — *the **resulting** collation is unresolved due to collation conflict* where 457 says *the collation of the value is unresolved due to **a** collation conflict* — and the operator named is the one that produced the conflict, not the assignment consuming it.
`UnresolvedCollation.RequireAssignable` runs it at the `INSERT … SELECT` source, the `SELECT @v = …` item (through `AssignmentExpression.GetSqlType`, which binds its source for exactly this), and both of `UPDATE`'s `SET`-value bind loops.

## Set-operation collation resolution

Cross-collation branches of a set operation must resolve to a single output collation, and the check binds at **compile time** — probe-confirmed against SQL Server 2025 that it fires on empty tables.
`Selection.Execution.SetOps.cs`'s per-column unification loop runs at parse, so the check lands in the right phase naturally.

| Operation | Error | Wording |
|---|---|---|
| `UNION` / `INTERSECT` / `EXCEPT`, branches freshly conflicting | **Msg 468, State 9** | `Cannot resolve the collation conflict between "R" and "L" in the UNION\|INTERSECT\|EXCEPT operation.` |
| `UNION` / `INTERSECT` / `EXCEPT`, a branch already unresolved | **Msg 5335, State 1** | `The data type nvarchar cannot be used as an operand to the UNION, INTERSECT or EXCEPT operators because it is not comparable.` |
| `UNION ALL` | per [`UnresolvedCollation.Settle`](#which-producers-travel-and-which-report) — **Msg 457** for a `varchar` result, the marker for `nvarchar`, then **Msg 451** at the combined output column |

The value-comparing operators have to dedup, and a value with no collation has no comparison to dedup by; `UNION ALL` only concatenates, so it settles like the string operators do.
The combined column *is* an output column when the set operation is a statement's own query, so its ordinal counts by output position like the select list's; in a nested query or an assignment source it travels on like any other nested column.
Note real upper-cases the set operator where it lower-cases the comparison / `add` names, and says *operation* for 468 versus *operator* for 457.
Collation names follow the same right-then-left order the comparison sites use.

Resolution follows `Collation.Resolve`'s precedence, so these bind cleanly: an explicit `COLLATE` on one branch (Explicit outranks Implicit), a literal branch (coercible-default yields), matching collations, and non-string columns.
A `CAST` does **not** resolve a conflict — the cast result inherits the source column's collation, so `CAST(x AS nvarchar(10))` on both branches still raises (probe-confirmed).

## Known gaps

- **A `LIKE` of real's that is wrong by itself**: under the names from `_100` on, a try behind a `%` that fails past a class resumes where it stopped instead of a character on, so a pattern with a `_` or a letter behind the class loses rows and finds others: `N'aab' LIKE N'%[a]_'` is false and `N'aba'` true, and `N'%[a-z]_[0-9]%'` misses `N'a%b:9'`.
  Here they are matched as the older names match them, which is what the pattern says.
  149 of the 3,906 patterns of up to five parts from `[a]`, `_`, `%`, `a` and `b` are affected, none of them classes and `%` alone, and no simple rule fits them all (2026-12-31 against SQL Server 2025).
- **A `CONCAT` into a UTF-8 result keeps bytes no .NET string holds.**
  Real stores an argument's bytes as they are, so `CONCAT('ßé', s)` over a UTF-8 `s` holds `DF E9`, which isn't UTF-8; here each such byte reads as `?`, so `DATALENGTH` agrees but the bytes are `3F 3F`, `LEN` counts two characters where real counts one, and a client shows `?` where real's shows U+FFFD (probed 2026-10-25 against SQL Server 2025).
- **A standalone combining mark matches any other standalone mark on real.**
  `TRANSLATE(NCHAR(0x0308) + …, NCHAR(0x0301), N'd')` substitutes on real and doesn't here, and the same equivalence shows up in `TRIM`'s character set, in `REPLACE`'s pattern and in a `STRING_SPLIT` separator — as [`CHARINDEX` of one](#how-text-is-weighed) does in both engines.
  A differential fuzz of the five scalars against live (3,000 random cases per seed over an alphabet holding three bare marks) puts the whole class at ~1% of cases; with the marks removed from the alphabet the same fuzz is 0.2%.
- **An unresolved collation reaching a consumer the marker model doesn't cover.**
  The catalog under [Msg 4191](#msg-4191--the-consuming-operation-reports) is what probing established; a value with no collation that reaches full-text, spatial, XML or the JSON builders isn't gated, and a conflict that survives to execution falls back to the left operand's collation rather than raising.
  The consumers that fall through to that fallback here, each refused on real (probed 2026-10-07 against SQL Server 2025, `a + b` over two `nvarchar` columns of different collations): `SQL_VARIANT_PROPERTY` (Msg 456 converting to `sql_variant`), a window's `PARTITION BY` and `ORDER BY` (a Msg 451 for each clause), `UNION` (Msg 5335, where the simulator reports the output column's Msg 451), `EXCEPT` (Msg 4191 state 9, likewise), and `HASHBYTES` / `CHECKSUM` / `BINARY_CHECKSUM` (Msg 446 state 13 for the checksum operation).
- **An operator that converts an unresolved string doesn't refuse it.**
  Real raises Msg 456 when arithmetic or a set operator's type unification implicitly converts a `varchar` whose collation is unresolved (`concat(a, b) + 1`, `… UNION ALL SELECT 1`, `… UNION ALL SELECT N'q'`, each naming the destination type), and Msg 457 when `+` meets one (`SET @v += (SELECT concat(a, b) …)`); the simulator converts the value (a runtime Msg 245 for a non-number) or, at a statement's own set operation, reports the output column's Msg 451, and the `SET @v +=` form is Msg 456 as it runs (probed 2026-09-23).
  A conversion to `datetime` is the odd one out on real too: it raises the ordinary runtime Msg 241.
- **Msg 456 names the source type as its destination too.**
  The seam that raises it carries the value's type, not the target's, so a *cross-family* assignment (`insert <nvarchar col> select concat(<varchar pair>)`) reads `varchar value to varchar` where real reads `varchar value to nvarchar`.
  Number, State, the collation pair and the producing operator all match; the same-family assignment — much the more common one — is verbatim.
- **A `text` / `ntext` column's explicit COLLATE reaches the catalog and nothing else.**
  `sys.columns` reports the declared collation, but the simulator's single-instance modeling collapses all text/ntext values to the default, so the column stores CP1252 and compares under the default regardless of the clause.
  The clause is still *validated* — a Unicode-only collation on `text` raises Msg 459 from the column-declaration site (see [Unicode-only collations](#unicode-only-collations--msg-459)).
  Low impact (text/ntext deprecated since SQL Server 2005).
- **Orders of ideographs that are borrowed.**
  The East Asian names without a table of their own differ from real as [measured](#how-text-is-weighed), and all of their Hangul compatibility letters are found by a search that real has apart under `Chinese_PRC_90`.
- **Marks behind punctuation.**
  A mark right behind a hyphen or apostrophe weighs by itself on real, by a rule that counts the hyphens before it (`N'--́ab'` before `N'-́ab'`); here it is below a mark at the start, however many there are (probed 2026-12-31 against SQL Server 2025).
- **Small corners of single languages** (all probed 2026-12-31 against SQL Server 2025).
  `°` is a mark on some letters under Tamazight, and an acute one makes `ḿ` and `ĺ` other letters under Icelandic and Polish `_100`, where here all three weigh as anywhere.
  Under Syriac_90 real's order of text that starts with a mark isn't one order.
  Under an unversioned Hungarian `_AI` name real reads `ssz` as `szsz` in a search and as `s` and `sz` in a comparison and, by the pattern, in `LIKE`; here it is the second in all three.
  Mapudungan, Czech and Slovak `_100` have `d·` `l·` `n·` `t·`, and Upper Sorbian `dź`, for letters.
- **Arabic ligatures with a vowel sign** are found by their letters from `_100`, where a search on real passes over a few (`U+FC5B`, `U+FE71` and their like).
- **A range of supplementary characters in a `LIKE` class.**
  Under a supplementary-character-aware name real holds `😎` in `[😎-😏]` and `[a-😏]` and in neither `[😀-😏]` nor `[👍-😏]`, by a rule not found; here all four hold it (probed 2026-12-31 against SQL Server 2025).
- **Where a tag character is found.**
  Under such a name `CHARINDEX` of one in `N'a'` followed by it is 1 on real and 2 here.
- **Non-`_SC` `TRANSLATE` over surrogate halves.**
  Here each half maps by its own position; real reads the halves as weightless riders on one character, by a rule not yet explained: `TRANSLATE(N'x' + <pair>, <pair>, N'ZQ')` is `xZZ`, `TRANSLATE(N'a😀', N'😀', N'xy')` is `axx` (`axy` here), `TRANSLATE(N'😀😁', N'😁', N'xy')` is `xxxx`, a lone low surrogate looked up in a list holding only the high one translates (`TRANSLATE(N'a' + NCHAR(56832), NCHAR(55357), N'x')` is `ax`), yet `TRANSLATE(N'😀', N'x😀', N'abc')` leaves the input unchanged (probed 2026-09-29 and 2026-10-01, re-checked 2026-10-03 against SQL Server 2025).

## Cross-references

- Database-level `ALTER DATABASE COLLATE` and the parser-driven recognition gate → [`database-options.md`](database-options.md).
- BACPAC import collation handling (loader warns on names the parser rejects and continues) → [`bacpac-loader.md`](bacpac-loader.md).
