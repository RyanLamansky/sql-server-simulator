# `hierarchyid` data type

Storage, two static factories, six instance methods, comparison, and `ORDER BY` honoring path order.

## Surface

**Static factories**:
- `hierarchyid::Parse(str)` — parses canonical path syntax (`/`, `/1/`, `/1/2.5/3/`, `/-1/`, etc.).
- `hierarchyid::GetRoot()` — returns the empty path `/`.
- Any other name, `parse` included since names match case-sensitively, is Msg 6506 (probed 2026-10-21 against SQL Server 2025).

**Instance methods**:
- `.GetLevel()` → `smallint` (segment count).
- `.GetAncestor(n)` → ancestor path n levels up; raises Msg 6522 on `n < 0` or `n > level`.
- `.GetDescendant(child1, child2)` → a fresh descendant path between two siblings, in all four `(NULL, NULL)` / `(c, NULL)` / `(NULL, c)` / `(c1, c2)` combinations; between two dotted siblings the label is real's generator's own (`LabelBetween`, matched against SQL Server 2025 across 120 random ordered pairs on 2026-09-25).
- `.IsDescendantOf(other)` → `bit`.
- `.GetReparentedValue(oldRoot, newRoot)` → the path with its `oldRoot` prefix swapped for `newRoot`; NULL for a NULL argument.

Arguments convert as assignments do: a string reads as a path (`@h.GetDescendant('/1/3/', NULL)`), and a type that can't convert is refused while binding — `IsDescendantOf(1)` is Msg 206, `GetAncestor('x')` Msg 245 (probed 2026-09-25 against SQL Server 2025).
- `.ToString()` → `nvarchar(4000)` canonical path string.

**Operators**: comparison + `ORDER BY` follow lexicographic path order.
Probe-canonical sequence: `/`, `/-1/`, `/1/`, `/1/1/`, `/1/1/1/`, `/1/2/`, `/2/`.

## Storage — canonical OrdPath bytes

The in-memory representation **is** SQL Server's OrdPath binary encoding (the byte form a real server stores).
`SqlValue` holds a `byte[]` in its reference slot; the page codec, `CAST … AS varbinary`, the TDS UDT wire arm, and `DATALENGTH` are all the same buffer — zero re-encoding, byte-identical to a real server.
The segment-array (`long[][]`) form is a transient decode used only by `ToString()` / the instance methods; labels are `long` because the ordinal domain is wider than `int`.

- `SqlValue.FromHierarchyId(long[][])` — encodes the path to OrdPath bytes (used by `Parse`, `GetRoot`, and every method that builds a result path).
- `SqlValue.FromHierarchyIdBytes(byte[])` — stores raw bytes verbatim (BACPAC import, ADO.NET byte parameters, the reverse CAST after it validates).
- `SqlValue.AsHierarchyId` — decodes bytes → `long[][]` on demand.
- `SqlValue.AsHierarchyIdBytes` — the raw OrdPath bytes (zero-copy).

Comparison / equality / `ORDER BY` / hash are **unsigned bytewise** on those bytes — OrdPath's defining property is that memcmp equals depth-first pre-order traversal, so this is byte-for-byte real's index-key order for free.
`HierarchyIdSqlType.Encode/Decode/GetVariableByteCount` (`Storage/HierarchyIdType.cs`) are a verbatim byte copy; the root `/` is 0 bytes and `DATALENGTH('/') = 0`.

`sys.types` row: `system_type_id=240`, `user_type_id=128`, `max_length=892`.

## OrdPath codec — `Storage/HierarchyIdOrdPath.cs`

`HierarchyIdOrdPath.Encode(long[][])` / `.Decode(bytes)` are the single canonical codec.
Each label of a path is a self-delimiting bit sequence — a prefix-free tier code, value bits interleaved with fixed structural bits, then a terminator bit; labels concatenate with no separator and the stream zero-pads to a byte boundary.
A **dotted sub-ordinal** (`/1/2.3/` = `[[1],[2,3]]`) encodes every non-final label of a segment as `ordinal + 1` with terminator `0`, the last label normally with terminator `1` — the order-preserving trick that sorts a dotted continuation after the plain node and before its next sibling.
The decoder reads dotted forms back via the terminator bit (the previous decoder could not).

**Tier domain: ordinals −281479271682120 .. 281479271683151** — real's whole range, bounded by the two widest tiers' 48 value bits, with every boundary byte-anchored by a live SQL Server 2025 probe (2026-08-08).
`V` = value-bit group MSB→LSB, digit = fixed structural bit, final bit = terminator; ordinal = base + value:

| Prefix | Layout | Ordinal range |
|---|---|---|
| `01` | `VV 1` | 0..3 |
| `100` | `VV 1` | 4..7 |
| `101` | `VVV 1` | 8..15 |
| `110` | `VV 0 V 1 VVV 1` | 16..79 |
| `1110` | `VVV 0 VVV 0 V 1 VVV 1` | 80..1103 |
| `11110` | `VVVVV 0 VVV 0 V 1 VVV 1` | 1104..5199 |
| `111110` | `V×19 0 V×6 0 VVV 0 V 1 VVV 1` | 5200..4294972495 |
| `111111` | `V×14 0 V×21 0 V×6 0 VVV 0 V 1 VVV 1` | 4294972496..281479271683151 |
| `0011` | `VVVV 1` | −8..−1 |
| `0010` | `VV 0 V 1 VVV 1` | −72..−9 |
| `00011011` | `VVV 0 VVV 0 V 1 VVV 1` | −1096..−73 |
| `00011010` | same layout | −2120..−1097 |
| `00011001` | same layout | −3144..−2121 |
| `00011000` | same layout | −4168..−3145 |
| `000101` | the `111110` layout | −4294971464..−4169 |
| `000100` | the `111111` layout | −281479271682120..−4294971465 |

The two widest tiers are wider than the ordinals that reach them: the negative 32-bit tier's base is `−4294971464`, whose lowest 4168 values fall under the narrower tiers already covering `−4168..−1`, so they never encode.

Outside the domain, `hierarchyid::Parse` is **Msg 6522** like any other malformed input (real's own `HierarchyIdException 24001`).
A **non-final** dotted label encodes as `ordinal + 1`, so one at the very top of the domain has nowhere to go: real refuses `/281479271683151.1/` while accepting both `/281479271683150.1/` and `/1.281479271683151/`.
A *computed* ordinal past the top — `GetDescendant` above the last child — is real's other 6522 form, state 2 naming `WriteOrd` (`24006: SqlHierarchyId.WriteOrd failed because its result is too big.`).

**Reverse CAST `CAST(varbinary AS hierarchyid)` takes any bytes** — real stores a non-canonical string (wrong pad bits: `0x59` vs canonical `0x58`; all-zero non-empty `0x00`; garbage prefix; trailing bytes), hands it back through `CAST … AS varbinary` and compares it bytewise, and refuses it only when a method decodes it (Msg 6522, 24000; probed 2026-09-25 against SQL Server 2025).
`SqlValue.AsHierarchyId` decodes through `HierarchyIdOrdPath.DecodeCanonical`, which re-encodes and requires byte equality, so the refusal lands wherever real's would.
`0x` (empty) → root `/`.

Anchored test vectors live in `HierarchyIdOrdPathTests` (Tests.Internal); the byte-identical CAST + reverse-CAST + multi-tier ORDER BY probes live in `HierarchyIdTests`; the wire form in `HierarchyIdWireTests` (Tests.SqlClient).

## Parser wiring

`Expression.cs` gains two cases in the binary-operator loop:

- **`Operator { Character: ':' }`** — recognizes the `hierarchyid::` type-scope shape (requires a second `:` immediately after, plus the prior `Reference` token to be the bare 1-part name `hierarchyid`, case-insensitive).
  Dispatches to `HierarchyIdStaticCall.Parse`.
  The same dispatch path also handles `geography::` / `geometry::` (see [`spatial.md`](spatial.md)).

- **`Operator { Character: '.' }`** extended — when the dotted-name component matches one of the closed accept-list method names (`GetLevel` / `GetAncestor` / `GetDescendant` / `GetReparentedValue` / `IsDescendantOf` / `ToString`) **and** the very next token is `(`, dispatch to `HierarchyIdMethodCall.Parse` instead of the existing multipart-`Reference` path.
  Uses `SaveCheckpoint` / `RestoreCheckpoint` to peek without committing.

Known gap from the closed-list approach: a schema-qualified call of a user function carrying a method's name (`dbo.GetLevel(1)`, `dbo.ToString(1)`) dispatches as the method and fails on its argument count, Msg 174, where real calls the function (probed 2026-12-24 against SQL Server 2025); one named for a spatial method (`dbo.STArea(1)`) is Msg 4121 the same way.
A column of such a name resolves as the column.

`HierarchyIdMethodCall.Run` is also polymorphic on receiver type — a spatial receiver calling `.ToString()` falls through to the spatial WKT path (see [`spatial.md`](spatial.md)) rather than the hierarchyid canonical-path format.

The type's one property is `IsNull` — `bit`, NULL over a NULL value, false otherwise, and Msg 6506 written as a method (probed 2026-10-26 against SQL Server 2025).
It rides the spatial member node (`SpatialMethodCall`), whose catalog spells it too, and a `hierarchyid` column takes the property form as a spatial one does ([`spatial.md`](spatial.md#the-property-form-of-a-spatial-column)), so any other name written on the value — a spatial member, an xml method, a property form of one of its own methods (`h.GetLevel`) — is the CLR type's Msg 6592 for a property and Msg 6506 for a method.

## Errors

Every refusal is **Msg 6522 state 2** in the library's own wording — `hierarchyid::Parse` / a string conversion (24001), a non-canonical binary on decode (24000), `GetAncestor(-1)` (an `ArgumentOutOfRangeException` whose 24011 text rides the `Parameter name:` line), `GetDescendant`'s non-child (24008) and out-of-order (24007) arguments, `GetReparentedValue`'s non-ancestor (24009), and the too-big ordinal (24006).
The text stops at the repeated exception-type line, before the stack frames real appends, as the spatial family's does ([`spatial.md`](spatial.md)).

`.Read` is Msg 156, as on real, where `Read` is a keyword; `.Write()` is Msg 6506 on a column and Msg 102 on a variable, where real counts its arguments (Msg 174; probed 2026-12-24 against SQL Server 2025).

A written `varchar` constant converted to `hierarchyid` in a statement over a permanent table — `INSERT t (h) SELECT 'bad'`, `VALUES`, `UPDATE … SET`, `CAST` or `CONVERT` in a select list — fails at state 1, real folding the constant as the batch compiles as it does a CLR type's `Parse` ([`clr-assemblies.md`](clr-assemblies.md)); a Unicode constant stays at state 2 even there, as do a variable, a statement over no table or a temporary one, a subquery's constant and `hierarchyid::Parse` (probed 2026-10-17 against SQL Server 2025).
**Not modeled yet**: a comparison's conversion (`WHERE h = 'bad'`) is state 1 on real and 2 here, where `CAST(CAST('bad' AS varchar(10)) AS hierarchyid)` is state 2 on both (probed 2026-10-19 against SQL Server 2025).
A `hierarchyid` column's member in an `UPDATE`'s SET list (`SET n.Foo = 1`) is Msg 4104 here, where real reads it as the CLR type's member and reports Msg 6592 for a name the type lacks, as it does for a spatial column's (probed 2026-10-06 against SQL Server 2025).
So is the read-only `IsNull`'s assignment (`SET @h.IsNull = 1`), Msg 102 here and Msg 6595 on real, and a member spelled `isnull` in lower case, Msg 102 here and real's Msg 6592, its members matching case-sensitively (probed 2026-10-26).

The conversion from bytes refuses one ending in a zero byte (`0x00`, `0x0000`, `0x5800`) with that 24000 failure — a variable, a column write, `DATALENGTH` alike — and `TRY_CAST` answers NULL; other malformed bytes (`0xFF`, `0x01`) pass the conversion and fail when a method or the client decodes them (probed 2026-10-06 against SQL Server 2025).
