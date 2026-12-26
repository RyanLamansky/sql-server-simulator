using System.Globalization;
using System.Text;
using SqlServerSimulator.Storage.Spatial;

namespace SqlServerSimulator.Storage;

internal readonly partial struct SqlValue
{
    /// <summary>
    /// Returns this value re-typed as <paramref name="target"/> when a safe
    /// conversion exists; widens or narrows between SQL integer-family types
    /// using <c>checked</c> arithmetic so out-of-range narrowings throw
    /// <see cref="OverflowException"/>. Bit participates as a 0/1 integer
    /// (true=1, false=0; non-zero on the way back is true). Same-typed values
    /// pass through. NULLs re-type freely (no overflow possible).
    /// </summary>
    /// <remarks>
    /// Date/time cross-type conventions (matching SQL Server):
    /// <list type="bullet">
    /// <item><c>time → datetime2</c> fills the date portion with
    /// <c>1900-01-01</c> (SQL Server's legacy default fill); the reverse
    /// drops the date.</item>
    /// <item><c>datetime2 / date / time → datetimeoffset</c> treats the
    /// source as a <c>+00:00</c> wall-clock (no time-zone inference).</item>
    /// <item><c>datetimeoffset → datetime2 / date / time</c> returns the
    /// local (offset-bearing) value and drops the offset, not the UTC
    /// instant.</item>
    /// </list>
    /// </remarks>
    /// <exception cref="OverflowException">Value doesn't fit the narrower target type.</exception>
    /// <exception cref="NotSupportedException">No conversion is implemented between this value's type and <paramref name="target"/>.</exception>
    public SqlValue CoerceTo(SqlType target)
    {
        if (this.Type == target)
            return this;
        if (this.IsNull)
            return Null(target);
        if (target is JsonSqlType || this.Type is JsonSqlType)
            return this.CoerceJson(target);
        if (target is VectorSqlType || this.Type is VectorSqlType)
            return this.CoerceVector(target);
        if (target is ClrUdtSqlType || this.Type is ClrUdtSqlType)
            return this.CoerceClrUdt(target);

        // sql_variant wraps any base value (CAST(x AS sql_variant),
        // ISNULL(variant, x) coercing the fallback); coercing a variant to a
        // concrete type unwraps the inner value and re-coerces it.
        if (target is SqlVariantSqlType)
            return FromVariant(this);
        if (this.Type is SqlVariantSqlType)
        {
            // A temporal payload converts to text with style 0, where the same
            // base type converted directly uses its own ISO default — real
            // gives '1:45PM' for a time inside a variant and '13:45:12.345'
            // for the time itself (probe-confirmed for date / time /
            // datetime2 / datetimeoffset). datetime and smalldatetime already
            // default to style 0, so the two paths agree there.
            // A short binary(N) the variant holds converts to a binary(M) padded, even to
            // its own type (probed 2026-10-17 against SQL Server 2025).
            var inner = this.AsVariantInner;
            return SqlType.IsStringCategory(target) && !inner.IsNull && IsTemporal(inner.Type)
                ? inner.CoerceDateTimeToStringWithStyle(target, 0)
                : target is BinarySqlType ? inner.PaddedToFixedLength().CoerceTo(target) : inner.CoerceTo(target);
        }

        static bool IsTemporal(SqlType type) =>
            type == SqlType.Date || type == SqlType.DateTime || type == SqlType.SmallDateTime
            || type is DateTime2SqlType or TimeSqlType or DateTimeOffsetSqlType;

        // decimal → decimal, hoisted ahead of the crossings below: a decimal
        // column feeding a CASE arm and then a SUM takes this several times per
        // row, and the general dispatch reaches its decimal branch only after a
        // dozen type tests. Identical to that branch — see the
        // <see cref="CoerceToDecimal"/> arm it duplicates.
        if (target is DecimalSqlType hotDecimalTarget && this.Type is DecimalSqlType)
            return FromDecimal(hotDecimalTarget, RescaleOrOverflow(this.AsDecimal38, hotDecimalTarget, this.Type));

        if (SqlType.IsIntegerCategory(this.Type) && SqlType.IsIntegerCategory(target))
        {
            var widened = this.Type == SqlType.Bit ? (this.AsBoolean ? 1L : 0L)
                : this.Type == SqlType.TinyInt ? this.AsByte
                : this.Type == SqlType.SmallInt ? this.AsInt16
                : this.Type == SqlType.Int32 ? this.AsInt32
                : this.AsInt64;
            return target == SqlType.Bit ? FromBoolean(widened != 0)
                : target == SqlType.TinyInt ? FromByte(checked((byte)widened))
                : target == SqlType.SmallInt ? FromInt16(checked((short)widened))
                : target == SqlType.Int32 ? FromInt32(checked((int)widened))
                : FromInt64(widened);
        }

        if (SqlType.IsStringCategory(this.Type) && SqlType.IsIntegerCategory(target))
            return ParseStringToInteger(this.AsString, this.Type, target);
        if (SqlType.IsIntegerCategory(this.Type) && SqlType.IsStringCategory(target))
            return FromString(target, FormatIntegerToString(this));

        // String ↔ string crossings: same content, target's encoding and
        // padding rules. char(N) / nchar(N) targets carry length on the
        // SqlType and pad-or-truncate inside FromString. varchar / nvarchar
        // targets are stateless singletons here; their declared CAST length
        // is enforced separately by Cast.EnforceTargetMaxLength after this
        // method returns. INSERT/UPDATE truncation (Msg 2628 / 8152) is
        // pre-checked at the column-write boundary before this method runs.
        if (SqlType.IsStringCategory(this.Type) && SqlType.IsStringCategory(target))
        {
            // Real parses every value it converts to xml, so a malformed one
            // raises here rather than surviving to its first read.
            return target is XmlSqlType && this.Type is not XmlSqlType
                ? this.CoerceToXml(preserveWhitespace: false)
                : this.Type is VarcharSqlType or CharSqlType or TextSqlType && target is VarcharSqlType or CharSqlType
                    && this.Type.Collation is { } sourceCollation && target.Collation is { } targetCollation
                    && sourceCollation.StorageEncoding != targetCollation.StorageEncoding
                    ? MoveToCodePage(this.AsString, this.Type is VarcharSqlType { length: > 0 } source ? source.length : null, target, targetCollation)
                : FromString(target, this.AsString);
        }

        // Binary ↔ binary crossings: binary(N) pads or truncates; varbinary
        // wraps the source bytes unchanged under the target's declared
        // length, which a sql_variant reports (every varbinary target below
        // keeps it the same way, its cut left to Cast.EnforceTargetMaxLength).
        // image (the deprecated always-LOB type) shares the byte-bag shape,
        // so any binary source can land in an image target and image rebinds
        // back to varbinary/binary.
        // A value already of the target binary(N) is left as it is, so the
        // unpadded empty one CONVERT's style 2 makes stays empty through a
        // variable, a parameter or a CAST to its own type (probed 2026-10-17
        // against SQL Server 2025).
        if (this.Type is VarbinarySqlType or BinarySqlType or ImageSqlType && target is BinarySqlType targetBinary)
            return this.Type == targetBinary ? this : FromBinary(targetBinary, this.AsBytes);
        if (this.Type is VarbinarySqlType or BinarySqlType or ImageSqlType && target is VarbinarySqlType)
            return FromVarbinary((VarbinarySqlType)target, this.AsBytes);
        if (this.Type is VarbinarySqlType or BinarySqlType && target == SqlType.Image)
            return FromImage(this.AsBytes);

        // Binary → string crossing: reinterpret each byte through the target
        // string family's encoding (CP1252 for varchar/char, UTF-16 LE for
        // nvarchar/nchar). Image is intentionally excluded — real SQL Server
        // raises Msg 8116 for the implicit-coerce path on image, matching
        // the rejection at LEN / LOWER / etc. Probe-confirmed 2026-05-22:
        // <c>LEN(0x4142202020) = 2</c> (trailing CP1252-space bytes trim
        // like ASCII spaces in the resulting varchar), <c>LOWER(0x414243) =
        // 'abc'</c>, <c>LEN(CAST(0x010203 AS binary(10))) = 10</c>
        // (binary's zero-padding survives TrimEnd(' ') because nulls aren't
        // spaces). Implementation routes through the existing
        // <see cref="CoerceBinaryToStringWithStyle"/> at style 0.
        // varbinary / binary → geography / geometry deserializes the UDT byte
        // form, so it has to precede the general binary-to-string branch below:
        // the spatial types sit in the string category, and reinterpreting
        // their bytes as text is what real does not do.
        if (this.Type is VarbinarySqlType or BinarySqlType && target is SpatialSqlType binaryToSpatial)
            return FromSpatial(SpatialBinaryCodec.Decode(this.AsBytes, binaryToSpatial.IsGeography), binaryToSpatial.IsGeography);

        if (this.Type is VarbinarySqlType or BinarySqlType && SqlType.IsStringCategory(target))
        {
            return target is XmlSqlType
                ? this.CoerceToXml(preserveWhitespace: false)
                : this.CoerceBinaryToStringWithStyle(target, 0);
        }

        // image → string: real disallows the explicit CAST outright (Msg 529)
        // rather than reinterpreting bytes the way varbinary does — image is
        // the always-LOB binary type with no defined text conversion. Probe-
        // confirmed 2026-07-23 via tiberius: CAST(CAST(0x01 AS image) AS
        // varchar(max) / nvarchar(max)) → Msg 529 (the implicit-coerce path
        // through LEN / LOWER is a separate Msg 8116). Without this the crossing
        // fell to the generic "No coercion implemented" NotSupportedException.
        if (this.Type is ImageSqlType && SqlType.IsStringCategory(target))
            throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target);

        // varbinary / binary → integer family (bit/tinyint/smallint/int/bigint):
        // big-endian, left-truncate to the target width (keep the rightmost
        // bytes), zero-fill the high bytes when the source is shorter, then
        // read as a two's-complement integer of the target width. Silent —
        // SQL Server never raises an overflow here. Probe-confirmed against
        // SQL Server 2025 (2026-07-14): <c>cast(0x0102 as int) = 258</c>,
        // <c>cast(0x0102030405 as int) = 33752069</c> (last four bytes),
        // <c>cast(0xFF01 as tinyint) = 1</c>, <c>cast(0x0100 as bit) = 0</c>,
        // <c>cast(0x01 as bit) = 1</c>, <c>cast(0x as int) = 0</c>,
        // <c>cast(0xFFFFFFFF as int) = -1</c>.
        if (this.Type is VarbinarySqlType or BinarySqlType && SqlType.IsIntegerCategory(target))
            return VarbinaryToInteger(this.AsBytes, target);

        // String → binary crossing: encode the string into raw bytes using
        // CP1252 for varchar/char/sysname sources and UTF-16 LE for
        // nvarchar/nchar sources. <c>varbinary(N)</c> targets get the raw
        // byte buffer (CAST-level <see cref="Cast.EnforceTargetMaxLength"/>
        // truncates to N afterwards); <c>binary(N)</c> targets route through
        // <see cref="FromBinary"/> for zero-pad-or-truncate to the declared
        // length. Probe-confirmed against SQL Server 2025 (2026-05-22):
        // <c>CAST('abc' AS VARBINARY(10)) = 0x616263</c> (no padding),
        // <c>CAST('abc' AS BINARY(10)) = 0x61626300000000000000</c> (padded),
        // <c>CAST(N'abc' AS VARBINARY(10)) = 0x610062006300</c> (UTF-16 LE).
        // geography / geometry ↔ varbinary / binary: a spatial value's byte
        // form is SQL Server's UDT serialization, not its WKT text, so the
        // cast round-trips through the binary codec. This has to precede the
        // string-category branch below because the spatial types sit in that
        // category. The inbound direction raises real's own version failure
        // (Msg 6522 / 24210) on bytes it can't read.
        if (this.Type is SpatialSqlType && target is VarbinarySqlType)
            return FromVarbinary((VarbinarySqlType)target, this.SpatialBytes);
        if (this.Type is SpatialSqlType && target is BinarySqlType spatialBinaryTarget)
            return FromBinary(spatialBinaryTarget, this.SpatialBytes);

        if (SqlType.IsStringCategory(this.Type) && target is VarbinarySqlType)
            return FromVarbinary((VarbinarySqlType)target, EncodeStringForBinary(this.AsString, this.Type));
        if (SqlType.IsStringCategory(this.Type) && target is BinarySqlType targetStringToBinary)
        {
            var encoded = EncodeStringForBinary(this.AsString, this.Type);
            return FromBinary(targetStringToBinary, this.Type is NVarcharSqlType { length: SqlType.MaxLengthSentinel } ? PadWithUnicodeSpaces(encoded, targetStringToBinary.length) : encoded);
        }

        // Integer family → binary / varbinary: big-endian native-width two's-
        // complement bytes (bit/tinyint → 1, smallint → 2, int → 4, bigint →
        // 8). <c>binary(N)</c> is fixed-width — left-zero-pad or left-truncate
        // to exactly N; <c>varbinary(N)</c> keeps the native width and only
        // left-truncates when N is narrower (never left-pads). Probe-confirmed
        // against SQL Server 2025 (2026-07-14): <c>cast(258 as binary(4)) =
        // 0x00000102</c>, <c>cast(258 as varbinary(4)) = 0x00000102</c>,
        // <c>cast(258 as binary(1)) = 0x02</c>, <c>cast(-1 as binary(4)) =
        // 0xFFFFFFFF</c>, <c>cast(cast(1 as tinyint) as varbinary(4)) =
        // 0x01</c> (native width kept), <c>cast(258 as binary) = 30
        // zero-padded bytes</c> (CAST default length 30).
        if (SqlType.IsIntegerCategory(this.Type) && target is BinarySqlType intToBinary)
            return FromBinary(intToBinary, EncodeIntegerToBinary(this, intToBinary.length, fixedWidth: true));
        if (SqlType.IsIntegerCategory(this.Type) && target is VarbinarySqlType intToVarbinary)
            return FromVarbinary((VarbinarySqlType)target, EncodeIntegerToBinary(this, intToVarbinary.length, fixedWidth: false));

        // A float / real lays out its IEEE bits and a money / smallmoney its
        // scaled units, big-endian at their own width, and fits the target as
        // an integer does (probed 2026-09-25 against SQL Server 2025:
        // CAST(1e0 AS varbinary(4)) is 0x00000000, CAST($1.5 AS varbinary(8))
        // 0x0000000000003A98).
        if (this.Type.Category is SqlTypeCategory.Approximate or SqlTypeCategory.Money && target is BinarySqlType or VarbinarySqlType)
        {
            var native = this.Type == SqlType.Float ? BitConverter.DoubleToInt64Bits(this.AsDouble)
                : this.Type == SqlType.Real ? BitConverter.SingleToInt32Bits(this.AsSingle)
                : this.AsMoneyScaledUnits;
            var nativeWidth = this.Type == SqlType.Float || this.Type == SqlType.Money ? 8 : 4;
            return target is BinarySqlType fixedTarget
                ? FromBinary(fixedTarget, FitToBinaryWidth(native, nativeWidth, fixedTarget.length, fixedWidth: true))
                : FromVarbinary((VarbinarySqlType)target, FitToBinaryWidth(native, nativeWidth, ((VarbinarySqlType)target).length, fixedWidth: false));
        }

        // rowversion converts out as the binary(8) it is: bigint reads the 8
        // bytes big-endian (the database-scoped @@DBTS counter is exposed as a
        // signed bigint), varbinary / binary copy them, and every other target
        // takes the binary path — a narrower integer the rightmost bytes, a
        // datetime the day / tick pair. In, a value lands as binary(8) would —
        // a binary or string padded or cut on the right, a number or datetime
        // right-aligned (probe-confirmed against SQL Server 2025, 2026-09-23:
        // CAST(0x0102 AS timestamp) is 0x0102000000000000, CAST(1 AS timestamp)
        // 0x0000000000000001).
        if (this.Type is RowVersionSqlType)
        {
            return target is VarbinarySqlType ? FromVarbinary((VarbinarySqlType)target, this.AsBytes)
                : target is BinarySqlType targetRvBinary ? FromBinary(targetRvBinary, this.AsBytes)
                : target is DecimalSqlType rowVersionToDecimal ? this.CoerceToDecimal(rowVersionToDecimal)
                : target == SqlType.SmallDateTime ? FromSmallDateTime(DecodeSmallDateTimeFromBytes(this.AsBytes, fromRowVersion: true))
                : FromBinary(SqlType.GetBinary(8), this.AsBytes).CoerceTo(target);
        }
        if (target is RowVersionSqlType)
        {
            // A string pads with zeros here whatever its type, an
            // nvarchar(max) included (probed 2026-10-02 against SQL Server 2025).
            var asBinary = SqlType.IsStringCategory(this.Type)
                ? FromBinary(SqlType.GetBinary(8), EncodeStringForBinary(this.AsString, this.Type))
                : this.CoerceTo(SqlType.GetBinary(8));
            return FromRowVersion(System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(asBinary.AsBytes));
        }

        // decimal → binary: the numeric byte form DecodeNumericFromBytes reads
        // back. binary(N) left-pads it with zeros like an integer, but a
        // narrower target keeps its leading bytes (probe-confirmed against SQL
        // Server 2025, 2026-09-24: CAST(CAST(1.5 AS decimal(5, 1)) AS
        // binary(2)) is 0x0501).
        if (this.Type is DecimalSqlType decimalSource && target is BinarySqlType or VarbinarySqlType)
        {
            var numeric = EncodeNumericToBytes(this.AsDecimal38, decimalSource);
            return target is BinarySqlType decimalToBinary
                ? FromBinary(decimalToBinary, numeric.Length < decimalToBinary.length ? RightAligned(numeric, decimalToBinary.length) : numeric)
                : FromVarbinary((VarbinarySqlType)target, numeric);
        }

        // datetime / smalldatetime → binary: the stored day / tick form, big
        // endian and right-aligned like an integer's — binary(N) pads or cuts
        // on the left, varbinary(N) only cuts (probe-confirmed against SQL
        // Server 2025, 2026-09-23: CAST(<datetime> AS binary(4)) keeps the
        // time half).
        if (this.Type is DateTimeSqlType or SmallDateTimeSqlType && target is BinarySqlType or VarbinarySqlType)
        {
            var legacy = this.EncodeLegacyDateTime();
            return target is BinarySqlType dateTimeToBinary
                ? FromBinary(dateTimeToBinary, RightAligned(legacy, dateTimeToBinary.length))
                : FromVarbinary((VarbinarySqlType)target, ((VarbinarySqlType)target).length is > 0 and var width && width < legacy.Length ? RightAligned(legacy, width) : legacy);
        }

        // date / time / datetime2 / datetimeoffset → binary: the layouts the
        // decoders below read, left-aligned — binary(N) pads with zeros on the
        // right. Too narrow a target cuts a date silently, but the three
        // scale-prefixed types refuse with Msg 8152 state 17 (probed 2026-09-25
        // against SQL Server 2025); a varbinary(N)'s own width is checked with
        // the declared length in Cast.EnforceTargetMaxLength.
        if (EncodeModernTemporal() is { } temporal && target is BinarySqlType or VarbinarySqlType)
        {
            if (target is not BinarySqlType fixedTarget)
                return FromVarbinary((VarbinarySqlType)target, temporal);
            if (fixedTarget.length < temporal.Length && this.Type != SqlType.Date)
                throw SimulatedSqlException.StringOrBinaryWouldBeTruncatedLegacy(state: 17);
            return FromBinary(fixedTarget, temporal);
        }

        // hierarchyid ↔ string: the canonical /1/2/ path text both ways, the
        // conversion a CASE or a comparison against a string literal needs.
        if (this.Type is HierarchyIdSqlType && SqlType.IsStringCategory(target))
        {
            var path = HierarchyIdSqlType.PathToString(this.AsHierarchyId);
            var limit = target switch
            {
                VarcharSqlType { length: > 0 } v => v.length,
                NVarcharSqlType { length: > 0 } n => n.length,
                CharSqlType c => c.length,
                NCharSqlType nc => nc.length,
                _ => int.MaxValue,
            };
            return path.Length > limit
                ? throw SimulatedSqlException.HierarchyIdStringTruncated(path.Length, limit)
                : FromString(target, path);
        }
        if (target is HierarchyIdSqlType && SqlType.IsStringCategory(this.Type))
        {
            try
            {
                return FromHierarchyId(HierarchyIdSqlType.ParsePath(this.AsString));
            }
            catch (SimulatedSqlException) when (this.Type is VarcharSqlType { length: SqlType.MaxLengthSentinel } or NVarcharSqlType { length: SqlType.MaxLengthSentinel })
            {
                throw SimulatedSqlException.HierarchyIdParseFailed(this.AsString, state: 1);
            }
            // An ANSI string's failure is real's at state 1 where it folds a
            // written constant as the batch compiles, as a CLR type's Parse
            // is (ConstantFolding.FoldsClrParseFailure); a Unicode one stays
            // at 2 even there (probed 2026-10-17 against SQL Server 2025).
            catch (SimulatedSqlException failure) when (this.Type is VarcharSqlType or CharSqlType)
            {
                failure.IsClrTypeParseFailure = true;
                throw;
            }
        }

        // An ANSI string reaches image as its code-page bytes; a Unicode one is
        // real's Msg 529 (the explicit-conversion table's image row).
        if (target is ImageSqlType && this.Type is CharSqlType or VarcharSqlType or TextSqlType)
            return FromImage(EncodeStringForBinary(this.AsString, this.Type));

        // hierarchyid ↔ varbinary/binary: hierarchyid stores its canonical
        // OrdPath bytes, so CAST(node AS varbinary) is a zero-copy byte read
        // (byte-identical to a real server). The reverse — CAST(0x… AS
        // hierarchyid) — takes the bytes as they are: real stores, compares
        // and hands back a non-canonical string without complaint and raises
        // only when a method decodes it (probed 2026-09-25 against SQL Server
        // 2025), which AsHierarchyId's canonical decode reproduces.
        // A binary target too short is refused rather than cut, and a
        // binary(N) longer than the bytes rather than padded.
        if (this.Type is HierarchyIdSqlType && target is VarbinarySqlType hierarchyToVarbinary)
        {
            return hierarchyToVarbinary.length > 0 && this.AsHierarchyIdBytes.Length > hierarchyToVarbinary.length
                ? throw SimulatedSqlException.HierarchyIdBinaryMismatch(truncated: true)
                : FromVarbinary((VarbinarySqlType)target, this.AsHierarchyIdBytes);
        }
        if (this.Type is HierarchyIdSqlType && target is BinarySqlType hierarchyToBinary)
        {
            return this.AsHierarchyIdBytes.Length == hierarchyToBinary.length
                ? FromBinary(hierarchyToBinary, this.AsHierarchyIdBytes)
                : throw SimulatedSqlException.HierarchyIdBinaryMismatch(truncated: this.AsHierarchyIdBytes.Length > hierarchyToBinary.length);
        }
        // The conversion reads the bytes far enough to refuse a trailing zero
        // byte, which no OrdPath ends in; anything else waits for a method or
        // the client to decode it (probed 2026-10-06 against SQL Server 2025).
        if (this.Type is VarbinarySqlType or BinarySqlType && target is HierarchyIdSqlType)
        {
            return this.AsBytes is [.., 0]
                ? throw SimulatedSqlException.HierarchyIdInvalidBinary()
                : FromHierarchyIdBytes(this.AsBytes);
        }

        // uniqueidentifier crossings: only string ↔ uid and varbinary ↔ uid
        // are allowed. Every other source/target pair surfaces as Msg 529.
        if (target == SqlType.UniqueIdentifier)
            return this.CoerceToUniqueIdentifier();
        if (this.Type == SqlType.UniqueIdentifier)
            return this.CoerceFromUniqueIdentifier(target);

        // decimal/numeric crossings: integer↔decimal (within-precision),
        // string↔decimal (parses with half-away-from-zero rounding),
        // decimal↔decimal (scale change with the same rounding rule).
        if (target is DecimalSqlType targetDecimal)
            return this.CoerceToDecimal(targetDecimal);
        if (this.Type is DecimalSqlType)
            return this.CoerceFromDecimal(target);

        // float / real crossings: any numeric or string source coerces in
        // (string parses as double, decimal/integer widens). Targets accept
        // truncation-toward-zero on float→integer and standard double→
        // decimal conversion.
        if (target == SqlType.Float || target == SqlType.Real)
            return this.CoerceToApproximate(target);

        // money / smallmoney crossings: string parses with currency-symbol
        // and thousands-comma stripping (Msg 235 on bad input), integer/
        // decimal widen straight in via the scale-4 storage rep, and an
        // approximate source reads its exact binary value at scale 4. The
        // money target is tested ahead of the approximate source so that
        // last pair reaches the money arm rather than falling to Msg 529.
        if (SqlType.IsMoneyCategory(target))
            return this.CoerceToMoney(target);

        if (SqlType.IsApproximateNumericCategory(this.Type))
            return this.CoerceFromApproximate(target);
        if (SqlType.IsMoneyCategory(this.Type))
            return this.CoerceFromMoney(target);

        // Date/time → integer: only the legacy types (datetime / smalldatetime)
        // round-trip through an integer day count; everything else throws
        // Msg 529 from inside the helper.
        if (SqlType.IsDateTimeCategory(this.Type) && SqlType.IsIntegerCategory(target))
            return this.CoerceDateTimeToInteger(target);

        // Date/time crossings: dispatch by target, with each per-target helper
        // handling all valid sources. Date/time → string is its own branch
        // because the target is a string-family member.
        return target switch
        {
            _ when target == SqlType.Date => this.CoerceToDate(),
            _ when target == SqlType.DateTime => this.CoerceToDateTime(),
            _ when target == SqlType.SmallDateTime => this.CoerceToSmallDateTime(),
            DateTime2SqlType targetDt2 => this.CoerceToDateTime2(targetDt2),
            TimeSqlType targetTime => this.CoerceToTime(targetTime),
            DateTimeOffsetSqlType targetDto => this.CoerceToDateTimeOffset(targetDto),
            _ when SqlType.IsStringCategory(target) => this.CoerceDateTimeToString(target),
            _ => throw new NotSupportedException($"No coercion implemented from {this.Type} to {target}."),
        };
    }

    private SqlValue CoerceToDate() => this.Type switch
    {
        _ when SqlType.IsStringCategory(this.Type) => FromDate(ParseDate(this.AsString)),
        _ when this.Type == SqlType.DateTime => FromDate(DateOnly.FromDateTime(this.AsDateTime)),
        _ when this.Type == SqlType.SmallDateTime => FromDate(DateOnly.FromDateTime(this.AsSmallDateTime)),
        DateTime2SqlType => FromDate(DateOnly.FromDateTime(this.AsDateTime2)),
        DateTimeOffsetSqlType => FromDate(DateOnly.FromDateTime(this.AsDateTimeOffset.DateTime)),
        VarbinarySqlType or BinarySqlType => FromDate(DecodeDateFromBytes(this.AsBytes)),
        _ when SqlType.IsIntegerCategory(this.Type) => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, SqlType.Date),
        _ => throw new NotSupportedException($"No coercion implemented from {this.Type} to {SqlType.Date}."),
    };

    private SqlValue CoerceToDateTime() => this.Type switch
    {
        _ when SqlType.IsStringCategory(this.Type) => FromDateTime(ParseLegacyDateTime(this.AsString, this.Type)),
        _ when this.Type == SqlType.Date => FromDateTime(this.AsDate.ToDateTime(TimeOnly.MinValue), this.Type),
        _ when this.Type == SqlType.SmallDateTime => FromDateTime(this.AsSmallDateTime),
        DateTime2SqlType => FromDateTime(this.AsDateTime2, this.Type),
        TimeSqlType => FromDateTime(new DateTime(1900, 1, 1).Add(this.AsTime)),
        DateTimeOffsetSqlType => FromDateTime(this.AsDateTimeOffset.DateTime, this.Type),
        VarbinarySqlType or BinarySqlType => FromDateTime(DecodeLegacyDateTimeFromBytes(this.AsBytes)),
        _ when SqlType.IsIntegerCategory(this.Type) => CoerceIntegerDaysToDateTime(AsInt64Widened(this)),
        DecimalSqlType => CoerceFractionalDaysToDateTime(FractionalDaysOrOverflow(this.AsDecimal38, SqlType.DateTime)),
        _ when this.Type == SqlType.Float => CoerceFractionalDaysToDateTime(FractionalDaysOrOverflow(this.AsDouble, SqlType.DateTime)),
        _ when this.Type == SqlType.Real => CoerceFractionalDaysToDateTime(FractionalDaysOrOverflow(this.AsSingle, SqlType.DateTime)),
        _ when SqlType.IsMoneyCategory(this.Type) => CoerceFractionalDaysToDateTime(this.AsMoney),
        _ => throw new NotSupportedException($"No coercion implemented from {this.Type} to {SqlType.DateTime}."),
    };

    private SqlValue CoerceToSmallDateTime() => this.Type switch
    {
        _ when SqlType.IsStringCategory(this.Type) => FromSmallDateTime(ParseSmallDateTime(this.AsString, this.Type)),
        _ when this.Type == SqlType.Date => FromSmallDateTime(this.AsDate.ToDateTime(TimeOnly.MinValue), this.Type),
        _ when this.Type == SqlType.DateTime => FromSmallDateTime(this.AsDateTime, this.Type),
        DateTime2SqlType => FromSmallDateTime(this.AsDateTime2, this.Type),
        TimeSqlType => FromSmallDateTime(new DateTime(1900, 1, 1).Add(this.AsTime)),
        DateTimeOffsetSqlType => FromSmallDateTime(this.AsDateTimeOffset.DateTime, this.Type),
        VarbinarySqlType or BinarySqlType => FromSmallDateTime(DecodeSmallDateTimeFromBytes(this.AsBytes, fromRowVersion: false)),
        _ when SqlType.IsIntegerCategory(this.Type) => CoerceIntegerDaysToSmallDateTime(AsInt64Widened(this)),
        DecimalSqlType => CoerceFractionalDaysToSmallDateTime(FractionalDaysOrOverflow(this.AsDecimal38, SqlType.SmallDateTime)),
        _ when this.Type == SqlType.Float => CoerceFractionalDaysToSmallDateTime(FractionalDaysOrOverflow(this.AsDouble, SqlType.SmallDateTime)),
        _ when this.Type == SqlType.Real => CoerceFractionalDaysToSmallDateTime(FractionalDaysOrOverflow(this.AsSingle, SqlType.SmallDateTime)),
        _ when SqlType.IsMoneyCategory(this.Type) => CoerceFractionalDaysToSmallDateTime(this.AsMoney),
        _ => throw new NotSupportedException($"No coercion implemented from {this.Type} to {SqlType.SmallDateTime}."),
    };

    private SqlValue CoerceToDateTime2(DateTime2SqlType target) => this.Type switch
    {
        _ when SqlType.IsStringCategory(this.Type) => FromDateTime2(target, ParseDateTime2(this.AsString)),
        _ when this.Type == SqlType.Date => FromDateTime2(target, this.AsDate.ToDateTime(TimeOnly.MinValue)),
        _ when this.Type == SqlType.DateTime => FromDateTime2(target, this.AsDateTime),
        _ when this.Type == SqlType.SmallDateTime => FromDateTime2(target, this.AsSmallDateTime),
        DateTime2SqlType => FromDateTime2(target, this.AsDateTime2),
        // SQL Server fills the date portion with 1900-01-01 for time → datetime2,
        // matching its legacy default. The reverse direction drops the date.
        TimeSqlType => FromDateTime2(target, new DateTime(1900, 1, 1).Add(this.AsTime)),
        // datetimeoffset → datetime2 returns the local (offset-bearing)
        // wall-clock and discards the offset, not the UTC instant.
        DateTimeOffsetSqlType => FromDateTime2(target, this.AsDateTimeOffset.DateTime),
        VarbinarySqlType or BinarySqlType => FromDateTime2(target, DecodeDateTime2FromBytes(this.AsBytes)),
        _ when SqlType.IsIntegerCategory(this.Type) => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target),
        _ => throw new NotSupportedException($"No coercion implemented from {this.Type} to {target}."),
    };

    private SqlValue CoerceToTime(TimeSqlType target) => this.Type switch
    {
        _ when SqlType.IsStringCategory(this.Type) => FromTime(target, ParseTime(this.AsString)),
        TimeSqlType => FromTime(target, this.AsTime),
        _ when this.Type == SqlType.DateTime => FromTime(target, this.AsDateTime.TimeOfDay),
        _ when this.Type == SqlType.SmallDateTime => FromTime(target, this.AsSmallDateTime.TimeOfDay),
        DateTime2SqlType => FromTime(target, this.AsDateTime2.TimeOfDay),
        DateTimeOffsetSqlType => FromTime(target, this.AsDateTimeOffset.DateTime.TimeOfDay),
        VarbinarySqlType or BinarySqlType => FromTime(target, DecodeTimeFromBytes(this.AsBytes)),
        _ when SqlType.IsIntegerCategory(this.Type) => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target),
        _ => throw new NotSupportedException($"No coercion implemented from {this.Type} to {target}."),
    };

    private SqlValue CoerceToDateTimeOffset(DateTimeOffsetSqlType target) => this.Type switch
    {
        _ when SqlType.IsStringCategory(this.Type) => FromDateTimeOffset(target, ParseDateTimeOffset(this.AsString, this.Type)),
        // Casts up from offset-less types treat the source as a +00:00
        // wall-clock (no time-zone inference, matching SQL Server).
        _ when this.Type == SqlType.Date => FromDateTimeOffset(target, new DateTimeOffset(this.AsDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)),
        _ when this.Type == SqlType.DateTime => FromDateTimeOffset(target, new DateTimeOffset(this.AsDateTime, TimeSpan.Zero)),
        _ when this.Type == SqlType.SmallDateTime => FromDateTimeOffset(target, new DateTimeOffset(this.AsSmallDateTime, TimeSpan.Zero)),
        DateTime2SqlType => FromDateTimeOffset(target, new DateTimeOffset(this.AsDateTime2, TimeSpan.Zero)),
        TimeSqlType => FromDateTimeOffset(target, new DateTimeOffset(new DateTime(1900, 1, 1).Add(this.AsTime), TimeSpan.Zero)),
        DateTimeOffsetSqlType => FromDateTimeOffset(target, this.AsDateTimeOffset),
        VarbinarySqlType or BinarySqlType => FromDateTimeOffset(target, DecodeDateTimeOffsetFromBytes(this.AsBytes)),
        _ when SqlType.IsIntegerCategory(this.Type) => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target),
        _ => throw new NotSupportedException($"No coercion implemented from {this.Type} to {target}."),
    };

    /// <summary>
    /// Coerces an integer day count into legacy <c>datetime</c>. The integer
    /// is interpreted as days-since-1900-01-01 (the legacy base date);
    /// fractional days come from string- or future float/decimal-source
    /// paths, not this one. Out-of-range integers raise Msg 8115 with the
    /// target type name in the text — distinct from the Msg 242 used by
    /// string-source overflow.
    /// </summary>
    private static SqlValue CoerceIntegerDaysToDateTime(long days) =>
        days is < DateTimeSqlType.MinDayCount or > DateTimeSqlType.MaxDayCount
            ? throw SimulatedSqlException.ArithmeticOverflow("datetime")
            : FromDateTimeUnchecked(DateTimeSqlType.BaseDate.AddDays(days));

    /// <summary>
    /// Coerces an integer day count into <c>smalldatetime</c>. Range
    /// constraint matches the on-disk uint16 day count (0-65535); negative
    /// values and values past the type's maximum raise Msg 8115 with the
    /// target name.
    /// </summary>
    private static SqlValue CoerceIntegerDaysToSmallDateTime(long days) =>
        days is < 0 or > SmallDateTimeSqlType.MaxDayCount
            ? throw SimulatedSqlException.ArithmeticOverflow("smalldatetime")
            : FromSmallDateTimeUnchecked(SmallDateTimeSqlType.BaseDate.AddDays(days));

    /// <summary>
    /// Coerces a fractional day count (decimal / float / real / money source)
    /// into legacy <c>datetime</c>. The whole part is days-since-1900-01-01;
    /// the fractional part is fraction-of-a-day (verified <c>0.5 → noon</c>,
    /// <c>1.25 → 1900-01-02 06:00:00</c>). The result is routed through
    /// <see cref="FromDateTime(DateTime)"/> so it picks up the same
    /// half-up rounding to legacy 1/300-second tick that string and direct
    /// <c>DateTime</c> sources use.
    /// </summary>
    /// <remarks>
    /// The last day's fraction is in range (probed 2026-09-25 against SQL
    /// Server 2025: <c>CAST(2958463.99e0 AS datetime)</c> is 9999-12-31
    /// 23:45:36).
    /// </remarks>
    private static SqlValue CoerceFractionalDaysToDateTime(decimal days) =>
        days is < DateTimeSqlType.MinDayCount or >= DateTimeSqlType.MaxDayCount + 1
            ? throw SimulatedSqlException.ArithmeticOverflow("datetime")
            : FromDateTime(DateTimeSqlType.BaseDate.AddTicks((long)decimal.Round(days * TimeSpan.TicksPerDay, 0, MidpointRounding.AwayFromZero)));

    /// <summary>
    /// Fractional-day counterpart of <see cref="CoerceIntegerDaysToSmallDateTime"/>.
    /// Routes through <see cref="FromSmallDateTime(DateTime)"/> for
    /// minute-boundary rounding.
    /// </summary>
    private static SqlValue CoerceFractionalDaysToSmallDateTime(decimal days)
    {
        if (days is < 0 or >= SmallDateTimeSqlType.MaxDayCount + 1)
            throw SimulatedSqlException.ArithmeticOverflow("smalldatetime");
        // A fraction that rounds past the last minute overflows the same way
        // (65535.9999 is Msg 8115, probed 2026-09-25 against SQL Server 2025).
        var ticks = (long)decimal.Round(days * TimeSpan.TicksPerDay, 0, MidpointRounding.AwayFromZero);
        var minutes = (ticks + (TimeSpan.TicksPerMinute / 2)) / TimeSpan.TicksPerMinute;
        return minutes >= (SmallDateTimeSqlType.MaxDayCount + 1L) * SmallDateTimeSqlType.MinutesPerDay
            ? throw SimulatedSqlException.ArithmeticOverflow("smalldatetime")
            : FromSmallDateTime(SmallDateTimeSqlType.BaseDate.AddTicks(ticks));
    }

    /// <summary>
    /// Coerces a legacy <c>datetime</c> or <c>smalldatetime</c> value to an
    /// integer day count, with fractional days rounded half-away-from-zero
    /// (matching SQL Server). Other date/time sources raise Msg 529
    /// (explicit-CAST-not-allowed). Narrow integer targets (tinyint /
    /// smallint) range-check the day count and raise Msg 8115 with the
    /// target name on overflow — different from the Msg 244 used by
    /// string-source overflow.
    /// </summary>
    private SqlValue CoerceDateTimeToInteger(SqlType target)
    {
        if (this.Type != SqlType.DateTime && this.Type != SqlType.SmallDateTime)
            throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target);

        var ticks = this.Type == SqlType.DateTime
            ? this.AsDateTime.Ticks - DateTimeSqlType.BaseDate.Ticks
            : this.AsSmallDateTime.Ticks - SmallDateTimeSqlType.BaseDate.Ticks;
        // Half-away-from-zero rounding: bias by +half-day for non-negative
        // ticks, -half-day for negative, then truncate via integer division.
        var halfDay = TimeSpan.TicksPerDay / 2;
        var biased = ticks >= 0 ? ticks + halfDay : ticks - halfDay;
        var days = biased / TimeSpan.TicksPerDay;

        try
        {
            return target == SqlType.Bit ? FromBoolean(days != 0)
                : target == SqlType.TinyInt ? FromByte(checked((byte)days))
                : target == SqlType.SmallInt ? FromInt16(checked((short)days))
                : target == SqlType.Int32 ? FromInt32(checked((int)days))
                : FromInt64(days);
        }
        catch (OverflowException)
        {
            throw SimulatedSqlException.ArithmeticOverflow(target.ToString()!);
        }
    }

    /// <summary>
    /// Widens any integer-category value to <see cref="long"/>. Mirrors the
    /// inline expression used inside the integer-widening branch of
    /// <see cref="CoerceTo"/>; extracted so the integer→datetime paths and
    /// the date-arithmetic operator can share it without duplicating the
    /// per-source-type pattern.
    /// </summary>
    internal static long AsInt64Widened(SqlValue value) =>
        value.Type == SqlType.Bit ? (value.AsBoolean ? 1L : 0L)
        : value.Type == SqlType.TinyInt ? value.AsByte
        : value.Type == SqlType.SmallInt ? value.AsInt16
        : value.Type == SqlType.Int32 ? value.AsInt32
        : value.AsInt64;

    /// <summary>
    /// Constructs a legacy <c>datetime</c> from a tick count measured from
    /// 1900-01-01 00:00:00 (i.e. <c>value.Ticks - BaseDate.Ticks</c>). Used
    /// by the date-arithmetic path, where operands resolve to ticks-from-base
    /// before the operator runs and the post-arithmetic tick count needs to
    /// re-materialize as a datetime. Out-of-range raises Msg 8115 with the
    /// target type name in the text.
    /// </summary>
    internal static SqlValue CoerceTicksSinceBaseToDateTime(long ticks)
    {
        var minTicks = DateTimeSqlType.MinDayCount * TimeSpan.TicksPerDay;
        var maxTicks = ((DateTimeSqlType.MaxDayCount + 1L) * TimeSpan.TicksPerDay) - 1;
        return ticks < minTicks || ticks > maxTicks
            ? throw SimulatedSqlException.ArithmeticOverflow("datetime")
            : FromDateTimeUnchecked(DateTimeSqlType.BaseDate.AddTicks(ticks));
    }

    /// <summary>
    /// Constructs a <c>smalldatetime</c> from ticks-since-1900-01-01.
    /// Inputs are expected to be minute-aligned (every operand the
    /// arithmetic path produces is a multiple of <c>TicksPerMinute</c>).
    /// Out-of-range raises Msg 8115 with the target name.
    /// </summary>
    internal static SqlValue CoerceTicksSinceBaseToSmallDateTime(long ticks)
    {
        var maxTicks = (SmallDateTimeSqlType.MaxDayCount * TimeSpan.TicksPerDay)
            + ((SmallDateTimeSqlType.MinutesPerDay - 1) * TimeSpan.TicksPerMinute);
        return ticks < 0 || ticks > maxTicks
            ? throw SimulatedSqlException.ArithmeticOverflow("smalldatetime")
            : FromSmallDateTimeUnchecked(SmallDateTimeSqlType.BaseDate.AddTicks(ticks));
    }

    private SqlValue CoerceDateTimeToString(SqlType target) => this.Type switch
    {
        _ when this.Type == SqlType.Date => FromString(target, this.AsDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        _ when this.Type == SqlType.DateTime => FromString(target, FormatLegacyDateTime(this.AsDateTime)),
        _ when this.Type == SqlType.SmallDateTime => FromString(target, FormatLegacyDateTime(this.AsSmallDateTime)),
        DateTime2SqlType srcDt2 => FromString(target, this.AsDateTime2.ToString(DateTime2Format(srcDt2.precision), CultureInfo.InvariantCulture)),
        TimeSqlType srcTime => FromString(target, FormatTime(this.AsTime, srcTime.precision)),
        DateTimeOffsetSqlType srcDto => FromString(target, FormatDateTimeOffset(this.AsDateTimeOffset, srcDto.precision)),
        _ => throw new NotSupportedException($"No coercion implemented from {this.Type} to {target}."),
    };

    /// <summary>
    /// CONVERT-style string formatting for a <c>money</c>/<c>smallmoney</c>
    /// source. Style <c>0</c> emits with no thousands separators and 2
    /// fractional digits (<c>1234567.89</c>); style <c>1</c> adds comma
    /// thousands separators (<c>1,234,567.89</c>); style <c>2</c> drops the
    /// thousands separators and uses 4 fractional digits (<c>1234567.8910</c>).
    /// Probe-confirmed verbatim against SQL Server 2025 (2026-05-13); every
    /// other style formats as style 1 (probed 2026-09-26).
    /// </summary>
    internal SqlValue CoerceMoneyToStringWithStyle(SqlType target, int style)
    {
        var value = this.AsMoney;
        var formatted = style switch
        {
            0 => value.ToString("F2", CultureInfo.InvariantCulture),
            2 or 126 => value.ToString("F4", CultureInfo.InvariantCulture),
            _ => value.ToString("N2", CultureInfo.InvariantCulture),
        };
        return FromString(target, RightJustifiedInFixedLength(target, formatted));
    }

    /// <summary>
    /// A money value's text in a fixed-length <c>char</c> / <c>nchar</c> is
    /// right-justified, padded on the left where every other type pads on the
    /// right (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    private static string RightJustifiedInFixedLength(SqlType target, string text) => target switch
    {
        CharSqlType { length: var length } when text.Length < length => text.PadLeft(length),
        NCharSqlType { length: var length } when text.Length < length => text.PadLeft(length),
        _ => text,
    };

    /// <summary>
    /// String → date-like coercion with a CONVERT style hint. Every style
    /// carries its own input grammar, and the grammar additionally depends on
    /// whether the target is a legacy or a modern date type — probed
    /// exhaustively against SQL Server 2025 (40 styles × 19 input shapes × 6
    /// targets). See <c>docs/casting.md</c> for the tables.
    /// </summary>
    /// <remarks>
    /// <para>
    /// There are exactly two grammars. The <strong>legacy</strong> family
    /// (<c>datetime</c> / <c>smalldatetime</c>) reads a style's numeric date as
    /// an order (<see cref="DatePartOrder"/>) plus a year width, where the
    /// width is the published table's "with century" / "without century"
    /// split — <c>CONVERT(datetime, '01/02/99', 101)</c> fails because 101 is a
    /// four-digit-year style and <c>… '01/02/1999', 1)</c> because 1 is a
    /// two-digit one. Four-digit legacy styles additionally accept a
    /// year-leading form, with the remaining pair still in the style's own
    /// order, which is why style 103 reads <c>1999-01-02</c> as 2 Jan.
    /// </para>
    /// <para>
    /// The <strong>modern</strong> family (<c>date</c> / <c>datetime2</c> /
    /// <c>time</c> / <c>datetimeoffset</c>) instead accepts only the style's
    /// <em>own published output layout</em>: style 101 takes
    /// <c>mm/dd/yyyy</c> but not year-first, style 120 takes
    /// <c>yyyy-mm-dd</c> but not <c>mm/dd/yyyy</c>, and style 23 — which reads
    /// nothing numeric under the legacy family — takes ISO. It also accepts a
    /// <c>T</c> separator under every style, where the legacy family reserves
    /// <c>T</c> for 0 / 126 / 127.
    /// </para>
    /// <para>
    /// Independently of both, most styles accept a set of <em>shared</em>
    /// forms: separatorless <c>yyyyMMdd</c> / <c>yyMMdd</c>, the English
    /// month-name spellings, and a bare time (anchored to 1900-01-01).
    /// Legacy 127 accepts none of them; 130 / 131 exclude the month-name ones.
    /// </para>
    /// </remarks>
    internal SqlValue CoerceStringToDateLikeWithStyle(SqlType target, int style)
    {
        // datetime / smalldatetime share one grammar; date / datetime2 / time /
        // datetimeoffset share the other (probe-confirmed: the four modern
        // targets differ from the legacy pair in exactly the same 88 cells).
        var legacyFamily = target is DateTimeSqlType or SmallDateTimeSqlType;
        var grammar = GrammarForStyle(style, legacyFamily);
        // A trailing `Z` is universal in the modern family; the legacy one
        // takes it only under the permissive default style and under 127, the
        // style whose own output carries the UTC suffix — 126 rejects it
        // (probe-confirmed).
        var allowsZoneSuffix = !legacyFamily || style is 0 or 127;

        // `smalldatetime` reports its own Msg 295 for a format failure where
        // every other target reports Msg 241; an out-of-range *value* is
        // Msg 242 on all of them (probe-confirmed).
        var sourceType = this.Type;
        SimulatedSqlException Fail(bool outOfRange) =>
            outOfRange && legacyFamily ? SimulatedSqlException.OutOfRangeDateTimeConversion(target, sourceType)
            : target is SmallDateTimeSqlType ? SimulatedSqlException.ConversionFailedSmallDateTimeFromString()
            : SimulatedSqlException.ConversionFailedDateTimeFromString();
        var input = this.AsString.Trim();

        // A bare time anchors to 1900-01-01 and is accepted under every style.
        if (TryParseBareTime(input, out var timeOnly))
            return FromDateTime2(SqlType.GetDateTime2(7), timeOnly).CoerceTo(target);
        if (IsClockShape(input))
            throw Fail(outOfRange: true);

        var (datePart, timePart, separator) = SplitDateAndTime(input);

        // The legacy family reserves `T` for the ISO styles. Which error it
        // reports depends on whether the style could read the date half at all
        // (probe-confirmed: style 101 gives the out-of-range Msg 242, styles 1
        // and 100 give Msg 241).
        if (separator == 'T' && !grammar.AllowsIsoT)
        {
            throw Fail(grammar.Order != DatePartOrder.None && grammar.FourDigitYear);
        }

        if (TryParseSharedForm(grammar, datePart, timePart, allowsZoneSuffix, out var shared, out var sharedOutOfRange))
            return FromDateTime2(SqlType.GetDateTime2(7), shared).CoerceTo(target);
        if (sharedOutOfRange)
            throw Fail(outOfRange: true);

        // An unambiguous ISO 8601 date-with-`T` is accepted under every style
        // in the modern family, independent of that style's numeric grammar —
        // `CONVERT(date, '1999-01-02T10:00:00', 3)` succeeds where the plain
        // `1999-01-02` under style 3 does not.
        if (!legacyFamily && separator == 'T'
            && DateTime.TryParseExact(datePart, "yyyy-MM-dd", UsCulture, DateTimeStyles.None, out var isoDate)
            && TryAttachTime(isoDate, timePart, allowsZoneSuffix, out var isoWithTime))
        {
            return FromDateTime2(SqlType.GetDateTime2(7), isoWithTime).CoerceTo(target);
        }

        // The mirror rule for legacy 126 / 127: ISO 8601 wants its `T`, so a
        // space-separated time is rejected for their numeric form.
        if (separator == ' ' && grammar.RequiresIsoDash)
            throw Fail(outOfRange: false);

        if (TryParseStyleNumericForm(grammar, datePart, timePart, allowsZoneSuffix, out var numeric, out var wrongWidthOnly, out var outOfRange))
            return FromDateTime2(SqlType.GetDateTime2(7), numeric).CoerceTo(target);

        // A numeric date the style has no grammar for at all — as opposed to
        // one that merely got the year width wrong — reports the style-mismatch
        // Msg 9807 on the modern targets. The legacy targets funnel every
        // failure to Msg 241 instead (probe-confirmed both ways).
        throw !legacyFamily && grammar.Order == DatePartOrder.None && !wrongWidthOnly && LooksNumericDate(datePart)
            ? SimulatedSqlException.InputCharacterStringStyleMismatch(style)
            : Fail(outOfRange);
    }

    /// <summary>Order of the date parts a style's numeric form uses.</summary>
    private enum DatePartOrder
    {
        /// <summary>The style accepts no separator-bearing numeric date at all.</summary>
        None,
        Mdy,
        Dmy,
        /// <summary>Year leads, at the style's own width.</summary>
        Ymd,
    }

    /// <summary>
    /// One style's string-input grammar for one target family.
    /// <see cref="TwoDigitYear"/> / <see cref="FourDigitYear"/> are the
    /// "without century" / "with century" halves of SQL Server's style table;
    /// a style admits exactly one except style 0, which takes either.
    /// </summary>
    private readonly struct StyleDateGrammar(
        DatePartOrder order,
        bool twoDigitYear,
        bool fourDigitYear,
        bool allowsYearFirstAlternative,
        bool allowsIsoT,
        bool requiresIsoDash,
        bool allowsSharedForms,
        bool allowsMonthNames)
    {
        public readonly DatePartOrder Order = order;
        public readonly bool TwoDigitYear = twoDigitYear;
        public readonly bool FourDigitYear = fourDigitYear;
        public readonly bool AllowsYearFirstAlternative = allowsYearFirstAlternative;
        public readonly bool AllowsIsoT = allowsIsoT;
        public readonly bool RequiresIsoDash = requiresIsoDash;
        public readonly bool AllowsSharedForms = allowsSharedForms;
        public readonly bool AllowsMonthNames = allowsMonthNames;
    }

    private static StyleDateGrammar GrammarForStyle(int style, bool legacyFamily) =>
        legacyFamily ? LegacyGrammar(style) : ModernGrammar(style);

    private static StyleDateGrammar LegacyGrammar(int style) => style switch
    {
        // The default style is the permissive one: either year width, and the
        // only style outside 126 / 127 taking a `T` separator.
        0 => new(DatePartOrder.Mdy, twoDigitYear: true, fourDigitYear: true, allowsYearFirstAlternative: true,
                 allowsIsoT: true, requiresIsoDash: false, allowsSharedForms: true, allowsMonthNames: true),
        1 or 10 => new(DatePartOrder.Mdy, true, false, false, false, false, true, true),
        3 or 4 or 5 => new(DatePartOrder.Dmy, true, false, false, false, false, true, true),
        2 or 11 => new(DatePartOrder.Ymd, true, false, false, false, false, true, true),
        20 or 21 or 101 or 102 or 110 or 111 or 120 or 121 => new(DatePartOrder.Mdy, false, true, true, false, false, true, true),
        103 or 104 or 105 => new(DatePartOrder.Dmy, false, true, true, false, false, true, true),
        126 => new(DatePartOrder.Ymd, false, true, false, true, true, true, true),
        // 127 is the one style rejecting the shared forms outright.
        127 => new(DatePartOrder.Ymd, false, true, false, true, true, false, false),
        // Hijri input isn't modeled; acceptance matches, the calendar doesn't.
        130 or 131 => new(DatePartOrder.Mdy, false, true, true, false, false, true, false),
        // Every remaining style reads only the shared forms — its own numeric
        // layout is an *output* format that says nothing about what it parses.
        _ => new(DatePartOrder.None, false, false, false, false, false, true, true),
    };

    /// <summary>
    /// The modern family's grammar: the style's own output layout is the whole
    /// numeric grammar (no year-first alternative), and `T` is universal.
    /// </summary>
    private static StyleDateGrammar ModernGrammar(int style)
    {
        var (order, fourDigit) = style switch
        {
            1 => (DatePartOrder.Mdy, false),
            101 or 110 or 22 => (DatePartOrder.Mdy, style != 22),
            10 => (DatePartOrder.Mdy, false),
            3 or 4 or 5 => (DatePartOrder.Dmy, false),
            103 or 104 or 105 => (DatePartOrder.Dmy, true),
            2 or 11 => (DatePartOrder.Ymd, false),
            20 or 21 or 23 or 25 or 102 or 111 or 120 or 121 or 126 or 127 => (DatePartOrder.Ymd, true),
            // Style 0 stays the permissive default in both families.
            0 => (DatePartOrder.Mdy, true),
            _ => (DatePartOrder.None, false),
        };
        return style == 0
            ? new(DatePartOrder.Mdy, true, true, true, true, false, true, true)
            : new(order, !fourDigit && order != DatePartOrder.None, fourDigit, false, true, false, true, style is not (130 or 131));
    }

    // A fraction or colon milliseconds may precede AM / PM, spaced or not —
    // the shape styles 9 / 109 / 130 / 131 write (probed 2026-09-26 against SQL
    // Server 2025). The minutes and seconds take one digit or two, as the
    // unstyled grammar's do (probed 2026-10-16: style 120 reads
    // `2026-10-16 0:0:5`).
    private static readonly string[] BareTimeFormats =
    [
        "H:m", "H:m:s", "H:m:s.f", "H:m:s.ff", "H:m:s.fff", "H:m:s.ffff",
        "H:m:s.fffff", "H:m:s.ffffff", "H:m:s.fffffff", "H:m:s:fff",
        "h:m tt", "h:m:s tt", "h:mtt", "h:m:stt",
        .. from fraction in (string[])[".f", ".ff", ".fff", ".ffff", ".fffff", ".ffffff", ".fffffff", ":fff"]
           from meridiem in (string[])["tt", " tt"]
           select $"h:m:s{fraction}{meridiem}",
    ];

    /// <summary>
    /// Whether <paramref name="timePart"/> is a plain clock reading — two or
    /// three colon-separated numbers of at most two digits, the seconds
    /// optionally carrying a fraction of up to seven digits or colon
    /// milliseconds of up to three — whose failure to parse is a field out of
    /// range (<c>0:60:0</c>, <c>24:0:0</c>, <c>0:60:0.000</c>), which the
    /// legacy targets report as Msg 242; an eighth fractional digit or a fourth
    /// millisecond one is a format failure instead (probed 2026-10-16 against
    /// SQL Server 2025).
    /// </summary>
    private static bool IsClockShape(string timePart)
    {
        var text = timePart.Trim();
        var point = text.IndexOf('.', StringComparison.Ordinal);
        if (point >= 0)
        {
            var fraction = text[(point + 1)..];
            if (fraction.Length is < 1 or > 7 || !fraction.All(char.IsAsciiDigit))
                return false;
            text = text[..point];
        }
        var parts = text.Split(':');
        return (parts.Length is 2 or 3 || (parts.Length == 4 && point < 0 && parts[3].Length is >= 1 and <= 3 && parts[3].All(char.IsAsciiDigit)))
            && (point < 0 || parts.Length == 3)
            && parts.Take(3).All(part => part.Length is 1 or 2 && part.All(char.IsAsciiDigit));
    }

    private static readonly string[] MonthNameFormats =
    [
        "MMM d yyyy", "MMM d, yyyy", "d MMM yyyy", "MMMM d yyyy", "MMMM d, yyyy", "d MMMM yyyy",
        "MMM d yy", "MMM d, yy", "d MMM yy", "MMMM d yy", "MMMM d, yy", "d MMMM yy",
    ];

    private static bool TryParseBareTime(string input, out DateTime result)
    {
        if (TryParseClock(input, out var time))
        {
            result = DateTimeSqlType.BaseDate.Add(time);
            return true;
        }
        result = default;
        return false;
    }

    /// <summary>
    /// Reads <paramref name="text"/> against <see cref="BareTimeFormats"/>,
    /// refusing an hour past 23 before the BCL sees it: SQL Server refuses
    /// <c>24:00</c> in every styled form (probed 2026-10-16 against SQL Server
    /// 2025), and from .NET 11 <c>DateTime.TryParseExact</c>
    /// reads it as the next day's midnight. A minute or second of 60 stays the
    /// BCL's to refuse, on both runtimes.
    /// </summary>
    private static bool TryParseClock(string text, out TimeSpan timeOfDay)
    {
        timeOfDay = default;
        if (HasHourPast23(text) || !DateTime.TryParseExact(text, BareTimeFormats, UsCulture, DateTimeStyles.AllowWhiteSpaces, out var time))
            return false;
        timeOfDay = time.TimeOfDay;
        return true;
    }

    /// <summary>
    /// Whether the leading number of <paramref name="clock"/>, its hour, is
    /// past 23 — or longer than the two digits <c>H</c> and <c>h</c> read.
    /// </summary>
    private static bool HasHourPast23(ReadOnlySpan<char> clock)
    {
        clock = clock.TrimStart();
        var digits = clock.IndexOfAnyExceptInRange('0', '9');
        if (digits < 0)
            digits = clock.Length;
        return digits > 2 || (digits == 2 && (clock[0] > '2' || (clock[0] == '2' && clock[1] >= '4')));
    }

    /// <summary>
    /// Splits a trailing time-of-day off the date portion, reporting which
    /// character separated them so the caller can enforce the ISO-only
    /// <c>T</c> rule. The separator is <c>'\0'</c> when the input is date-only.
    /// Scans from the right, because the date half may itself contain spaces
    /// (<c>Jan 2 1999 10:00</c>).
    /// </summary>
    private static (string Date, string Time, char Separator) SplitDateAndTime(string input)
    {
        var t = input.IndexOf('T', StringComparison.OrdinalIgnoreCase);
        // A leading `T` would be a month name's letter, not a separator; the
        // date half has to have some substance before it counts.
        if (t > 0 && char.IsAsciiDigit(input[t - 1]) && t + 1 < input.Length && char.IsAsciiDigit(input[t + 1]))
            return (input[..t], input[(t + 1)..], 'T');

        for (var i = input.LastIndexOf(' '); i > 0; i = input.LastIndexOf(' ', i - 1))
        {
            var tail = input[(i + 1)..];
            // Only a genuine clock reading ends the date half. An AM/PM marker
            // is part of the time, so keep widening left past it.
            if (tail.Contains(':', StringComparison.Ordinal)
                && (IsClockShape(tail) || TryParseClock(tail, out _)))
            {
                return (input[..i].TrimEnd(' '), tail, ' ');
            }
        }
        return (input, string.Empty, '\0');
    }

    /// <summary>
    /// The forms accepted regardless of a style's numeric grammar:
    /// separatorless <c>yyyyMMdd</c> / <c>yyMMdd</c> and the English
    /// month-name spellings. <paramref name="outOfRange"/> reports a date that
    /// read whose clock reading has a field out of range
    /// (<c>Oct 16 2026 24:00</c>), Msg 242 on the legacy targets (probed
    /// 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static bool TryParseSharedForm(StyleDateGrammar grammar, string datePart, string timePart, bool allowsZoneSuffix, out DateTime result, out bool outOfRange)
    {
        result = default;
        outOfRange = false;
        if (!grammar.AllowsSharedForms)
            return false;
        DateTime date;
        if (datePart.Length is 8 or 6 && datePart.All(char.IsAsciiDigit))
        {
            if (!DateTime.TryParseExact(datePart, datePart.Length == 8 ? "yyyyMMdd" : "yyMMdd", UsCulture, DateTimeStyles.None, out date))
                return false;
        }
        else if (!grammar.AllowsMonthNames || !DateTime.TryParseExact(datePart, MonthNameFormats, UsCulture, DateTimeStyles.AllowWhiteSpaces, out date))
        {
            return false;
        }
        if (TryAttachTime(date, timePart, allowsZoneSuffix, out result))
            return true;
        outOfRange = IsClockShape(timePart);
        return false;
    }

    /// <summary>
    /// Parses the separator-bearing numeric date a style's grammar admits.
    /// <paramref name="wrongWidthOnly"/> reports that the shape was right for
    /// this style but the year width wasn't, which keeps a century-restriction
    /// failure on the Msg 241 path rather than the style-mismatch Msg 9807.
    /// </summary>
    private static bool TryParseStyleNumericForm(StyleDateGrammar grammar, string datePart, string timePart, bool allowsZoneSuffix, out DateTime result, out bool wrongWidthOnly, out bool outOfRange)
    {
        result = default;
        wrongWidthOnly = false;
        outOfRange = false;
        if (grammar.Order == DatePartOrder.None || !LooksNumericDate(datePart))
            return false;

        // 126 / 127 under the legacy family pin the dash form; `yyyy/MM/dd` is
        // rejected there but accepted under the modern one.
        if (grammar.RequiresIsoDash && datePart.Contains('/', StringComparison.Ordinal))
            return false;
        if (grammar.RequiresIsoDash && datePart.Contains('.', StringComparison.Ordinal))
            return false;

        // Separators are interchangeable, so normalize to one and let the
        // format list carry the ordering.
        var normalized = datePart.Replace('-', '/').Replace('.', '/');
        var yearFirst = normalized.Length > 4 && normalized[..4].All(char.IsAsciiDigit) && normalized[4] == '/';

        string[] formats;
        if (grammar.Order == DatePartOrder.Ymd)
        {
            if (!yearFirst && grammar.FourDigitYear)
                return false;
            formats = grammar.FourDigitYear ? ["yyyy/M/d"] : ["yy/M/d"];
        }
        else if (yearFirst)
        {
            // Only the legacy four-digit styles take a year-leading form, and
            // the remaining pair stays in the style's own order.
            if (!grammar.AllowsYearFirstAlternative)
                return false;
            formats = grammar.Order == DatePartOrder.Dmy ? ["yyyy/d/M"] : ["yyyy/M/d"];
        }
        else
        {
            formats = grammar.Order == DatePartOrder.Dmy ? ["d/M/yy", "d/M/yyyy"] : ["M/d/yy", "M/d/yyyy"];
        }

        if (!DateTime.TryParseExact(normalized, formats, UsCulture, DateTimeStyles.None, out var parsed))
        {
            // The layout was right for this style and only a field value was
            // out of range (`05/13/2026` read day-first under 103, month 13):
            // real reports the out-of-range Msg 242 rather than a format
            // failure. A shape that doesn't fit the style at all stays 241.
            outOfRange = MatchesLayoutShape(grammar, normalized, yearFirst);
            return false;
        }

        // The century restriction. `yy` and `yyyy` are distinguished by the
        // token's digit count, since TryParseExact's `yy` accepts four digits.
        var yearToken = yearFirst || grammar.Order == DatePartOrder.Ymd
            ? normalized[..normalized.IndexOf('/', StringComparison.Ordinal)]
            : normalized[(normalized.LastIndexOf('/') + 1)..];
        if (!(yearToken.Length == 4 ? grammar.FourDigitYear : grammar.TwoDigitYear))
        {
            wrongWidthOnly = true;
            return false;
        }
        // TryParseExact's own short-year pivot is 2049; the server's is the
        // request's two digit year cutoff.
        if (yearToken.Length <= 2 && TwoDigitYearCutoff.Current.Expand(parsed.Year % 100) is var year && year != parsed.Year)
        {
            if (year is < 1 or > 9999 || parsed.Day > DateTime.DaysInMonth(year, parsed.Month))
            {
                outOfRange = true;
                return false;
            }
            parsed = new DateTime(year, parsed.Month, parsed.Day);
        }

        if (TryAttachTime(parsed, timePart, allowsZoneSuffix, out result))
            return true;
        outOfRange = IsClockShape(timePart);
        return false;
    }

    /// <summary>
    /// Whether the input has this style's layout — three numeric tokens, the
    /// year one at an accepted width and the other two no wider than two
    /// digits — ignoring whether the field values are in range. That's the
    /// line between an out-of-range value (Msg 242 on the legacy targets) and
    /// a shape the style can't read at all (Msg 241): style 2 reads
    /// <c>01/02/99</c> as a y-m-d with an impossible day and reports 242, but
    /// <c>01/02/1999</c> isn't its layout at all and reports 241.
    /// </summary>
    private static bool MatchesLayoutShape(StyleDateGrammar grammar, string normalized, bool yearFirst)
    {
        var parts = normalized.Split('/');
        if (parts.Length != 3 || !parts.All(t => t.Length > 0 && t.All(char.IsAsciiDigit)))
            return false;
        var yearIndex = grammar.Order == DatePartOrder.Ymd || yearFirst ? 0 : 2;
        for (var i = 0; i < 3; i++)
        {
            if (i != yearIndex && parts[i].Length > 2)
                return false;
        }
        return parts[yearIndex].Length == 4 ? grammar.FourDigitYear : grammar.TwoDigitYear;
    }

    private static bool LooksNumericDate(string datePart) =>
        datePart.Length > 0
        && datePart.All(c => char.IsAsciiDigit(c) || c is '/' or '-' or '.')
        && datePart.Any(c => c is '/' or '-' or '.');

    private static bool TryAttachTime(DateTime date, string timePart, bool allowsZoneSuffix, out DateTime result)
    {
        if (timePart.Length == 0)
        {
            result = date;
            return true;
        }
        // The wall-clock reading is what SQL Server keeps for a `Z` suffix, so
        // strip it rather than shifting.
        var trimmed = allowsZoneSuffix ? timePart.Trim().TrimEnd('Z', 'z') : timePart.Trim();
        if (!TryParseClock(trimmed, out var time))
        {
            result = default;
            return false;
        }
        result = date.Add(time);
        return true;
    }

    private static readonly CultureInfo UsCulture = CultureInfo.GetCultureInfo("en-US");

    /// <summary>
    /// Parses a string into an integer-family <see cref="SqlValue"/> matching
    /// SQL Server's CAST semantics. Empty / whitespace-only strings convert
    /// to 0. Leading <c>+</c>/<c>-</c> signs and surrounding whitespace are
    /// accepted; decimal points, scientific notation, and hex prefixes are
    /// not (they raise Msg 245). For <c>bit</c> targets, the literal words
    /// <c>true</c>/<c>false</c> are accepted case-insensitively, and any
    /// digit-string with at least one non-zero digit yields true regardless
    /// of magnitude (no overflow check applies — bit holds a single boolean).
    /// Overflow on <c>tinyint</c>/<c>smallint</c>/<c>int</c> raises a
    /// target-specific message; <c>bigint</c> overflow falls through to the
    /// generic Msg 8115 arithmetic-overflow path.
    /// </summary>
    private static SqlValue ParseStringToInteger(string source, SqlType sourceType, SqlType target)
    {
        if (target == SqlType.Bit)
            return ParseStringToBit(source, sourceType);

        // Only spaces surround the digits: a tab, a line break or a
        // non-breaking space is unreadable (probe-confirmed against SQL
        // Server 2025, for varchar and nvarchar sources alike).
        var trimmed = source.Trim(' ');
        if (trimmed.Length == 0)
            return FromInt64(0).CoerceTo(target);
        // A sign may stand alone — reading as 0 — or be spaced from its digits
        // (probed 2026-09-25 against SQL Server 2025: '-' is 0, '- 1' is -1).
        if (trimmed[0] is '+' or '-')
        {
            var digits = trimmed.AsSpan(1).TrimStart(' ');
            if (digits.IsEmpty)
                return FromInt64(0).CoerceTo(target);
            if (digits[0] is not ('+' or '-'))
                trimmed = string.Concat(trimmed.AsSpan(0, 1), digits);
        }

        // .NET's parsers let trailing NULs through; real reads one as any
        // other stray character.
        var hasNul = trimmed.Contains('\0', StringComparison.Ordinal);
        if (hasNul || !long.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed))
        {
            // long.TryParse fails for both bad format and out-of-long-range.
            // BigInteger disambiguates: if it parses as BigInteger, it's
            // valid digits — overflow rather than format error.
            if (!hasNul && System.Numerics.BigInteger.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
                throw OverflowOnConvert(sourceType, source, target);
            // A bigint target reports the 8114 form where the narrower integers
            // report Msg 245 (probed 2026-09-25 against SQL Server 2025).
            throw target == SqlType.BigInt
                ? SimulatedSqlException.StringConversionToNumberFailed(sourceType, "bigint")
                : SimulatedSqlException.ConversionFailedFromString(sourceType, source, target);
        }

        try
        {
            return FromInt64(parsed).CoerceTo(target);
        }
        catch (OverflowException)
        {
            throw OverflowOnConvert(sourceType, source, target);
        }
    }

    /// <summary>
    /// Bit-target string parsing. Bypasses the long-range check that the
    /// integer-family path uses: SQL Server treats <c>bit</c> CAST as a
    /// truthiness test (any non-zero digit → true), so a digit string longer
    /// than <see cref="long"/> can hold (e.g. <c>'9999999999999999999'</c>)
    /// still casts cleanly without raising an overflow error.
    /// </summary>
    private static SqlValue ParseStringToBit(string source, SqlType sourceType)
    {
        var trimmed = source.Trim(' ');
        if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase))
            return FromBoolean(true);
        if (trimmed.Equals("false", StringComparison.OrdinalIgnoreCase))
            return FromBoolean(false);

        if (trimmed.Length == 0)
            return FromBoolean(false);

        // A sign may stand alone or be spaced from the digits (probed
        // 2026-09-25 against SQL Server 2025: '-' is 0, '- 1' is 1).
        var body = trimmed[0] is '+' or '-' ? trimmed[1..].TrimStart(' ') : trimmed;
        if (body.Length == 0)
            return FromBoolean(false);

        var sawNonZero = false;
        foreach (var c in body)
        {
            if (c is < '0' or > '9')
                throw SimulatedSqlException.ConversionFailedFromString(sourceType, source, SqlType.Bit);
            if (c != '0')
                sawNonZero = true;
        }
        return FromBoolean(sawNonZero);
    }

    /// <summary>
    /// Maps a target integer type to its target-specific overflow exception.
    /// <c>tinyint</c>/<c>smallint</c> use Msg 244 with the SQL-internal
    /// names <c>INT1</c>/<c>INT2</c>; <c>int</c> uses Msg 248 (lowercase
    /// "int"); <c>bigint</c> falls through to Msg 8115 (and never reaches
    /// here for string→int paths because long parse caught the overflow,
    /// but kept for symmetry).
    /// </summary>
    private static SimulatedSqlException OverflowOnConvert(SqlType sourceType, string sourceValue, SqlType target) =>
        target == SqlType.TinyInt ? SimulatedSqlException.OverflowConvertingNarrowInt(sourceType, sourceValue, "INT1", state: 1)
        : target == SqlType.SmallInt ? SimulatedSqlException.OverflowConvertingNarrowInt(sourceType, sourceValue, "INT2", state: 2)
        : target == SqlType.Int32 ? SimulatedSqlException.OverflowConvertingToInt(sourceType, sourceValue)
        : SimulatedSqlException.ArithmeticOverflow(target.ToString()!);

    private SqlValue CoerceToMoney(SqlType target) => this.Type switch
    {
        _ when SqlType.IsStringCategory(this.Type) => this.MoneyFromNonDecimalSource(target, Decimal38.FromDotNetDecimal(ParseMoneyString(this.AsString, target))),
        _ when SqlType.IsIntegerCategory(this.Type) => this.MoneyFromNonDecimalSource(target, Decimal38.FromInt64(AsInt64Widened(this))),
        DecimalSqlType => FromMoney(target, this.AsDecimal38),
        _ when SqlType.IsMoneyCategory(this.Type) => this.MoneyFromNonDecimalSource(target, this.AsMoneyDecimal38),
        _ when this.Type == SqlType.Float => FromMoney(target, FloatToMoneyChecked(this.AsDouble, target)),
        _ when this.Type == SqlType.Real => FromMoney(target, FloatToMoneyChecked(this.AsSingle, target)),
        // varbinary / binary → money / smallmoney: the payload's rightmost
        // 8 (money) / 4 (smallmoney) bytes are the raw scale-4 currency units,
        // read big-endian as a two's-complement integer then divided by 10000.
        // Probe-confirmed 2026-07-14: <c>cast(0x01 as money) = 0.0001</c>,
        // <c>cast(0x01 as smallmoney) = 0.0001</c>.
        VarbinarySqlType or BinarySqlType => FromMoney(target, VarbinaryToMoneyUnits(this.AsBytes, target)),
        DateTimeSqlType or SmallDateTimeSqlType => this.MoneyFromNonDecimalSource(target, this.LegacyDayCount(MoneySqlType.Scale)),
        _ => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target),
    };

    /// <summary>
    /// <c>money</c> / <c>smallmoney</c> from a source family that reports its
    /// own overflow error rather than the exact-numeric one
    /// <see cref="FromMoney(SqlType, Decimal38)"/> raises. Probed against
    /// SQL Server 2025: a <c>tinyint</c> / <c>smallint</c> / <c>int</c> source
    /// reports the value-bearing Msg 220 at state 3, a <c>money</c> source
    /// narrowing to <c>smallmoney</c> reports Msg 237 at state 3, and a
    /// <c>bigint</c> or character source reports Msg 8115's generic
    /// "expression" wording at state 2.
    /// </summary>
    private SqlValue MoneyFromNonDecimalSource(SqlType target, in Decimal38 value)
    {
        var limit = target == SqlType.SmallMoney ? (UInt128)int.MaxValue + 1 : (UInt128)long.MaxValue + 1;
        if (Decimal38.TryRescale(value, Decimal38.MaxPrecision, MoneySqlType.Scale, out var scaled)
            && scaled.Magnitude <= (scaled.IsNegative ? limit : limit - 1))
        {
            return FromMoney(target, scaled);
        }

        throw SqlType.IsIntegerCategory(this.Type) && this.Type != SqlType.BigInt
            ? SimulatedSqlException.ArithmeticOverflowForDataType(
                target.SqlServerName, this.CoerceTo(SqlType.BigInt).AsInt64.ToString(CultureInfo.InvariantCulture), state: 3)
            : SqlType.IsMoneyCategory(this.Type)
                ? SimulatedSqlException.InsufficientResultSpaceForMoneyToSmallMoney()
            : target == SqlType.SmallMoney && this.Type is CharSqlType or VarcharSqlType
                ? SimulatedSqlException.CharToSmallMoneyOverflow()
                : SimulatedSqlException.ArithmeticOverflow(target.SqlServerName);
    }

    private SqlValue CoerceFromMoney(SqlType target)
    {
        var m = this.AsMoney;
        // Money → varchar uses 2 decimal places by default — the storage
        // scale is 4 but the textual default is 2 (verified against SQL
        // Server 2025: <c>$5.95 → '5.95'</c>, <c>$0 → '0.00'</c>,
        // money max → <c>'922337203685477.58'</c>).
        if (SqlType.IsStringCategory(target))
            return FromString(target, RightJustifiedInFixedLength(target, m.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)));
        if (target is DecimalSqlType targetDecimal)
            return FromDecimal(targetDecimal, RescaleOrOverflow(this.AsMoneyDecimal38, targetDecimal, this.Type));
        if (SqlType.IsMoneyCategory(target))
            return FromMoney(target, m);
        if (target == SqlType.Float)
            return FromDouble((double)m);
        if (target == SqlType.Real)
            return FromSingle((float)m);
        if (target == SqlType.DateTime)
            return this.CoerceToDateTime();
        if (target == SqlType.SmallDateTime)
            return this.CoerceToSmallDateTime();
        if (!SqlType.IsIntegerCategory(target))
            throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target);

        // Any non-zero value is bit 1, a fraction included (probe-confirmed
        // 2026-09-23: CAST(0.01 AS money) → 1); the integers truncate.
        if (target == SqlType.Bit)
            return FromBoolean(m != 0);

        // Money → integer rounds half away from zero, unlike decimal and
        // float, which truncate (probed 2026-09-25 against SQL Server 2025:
        // $1.5 is 2, -$0.5 is -1).
        var rounded = decimal.Round(m, 0, MidpointRounding.AwayFromZero);
        if (target == SqlType.BigInt)
            return FromInt64((long)rounded);
        if (this.Type == SqlType.Money)
        {
            // Past int's range the target picks only the state — judged on the
            // rounded value for int but the unrounded one for tinyint and
            // smallint ($2147483647.49 is Msg 237 to both, and 2147483647 to
            // int); within it, the narrower two keep their own messages.
            if ((target == SqlType.Int32 ? rounded : m) is < int.MinValue or > int.MaxValue)
            {
                throw target == SqlType.TinyInt ? SimulatedSqlException.MoneyPastIntegerRange("tinyint", 3)
                    : target == SqlType.SmallInt ? SimulatedSqlException.MoneyPastIntegerRange("smallint", 2)
                    : SimulatedSqlException.MoneyPastIntegerRange("int", 1);
            }
            if (target == SqlType.TinyInt && rounded is < 0 or > byte.MaxValue)
                throw SimulatedSqlException.ArithmeticOverflowForType("tinyint", m.ToString("F6", System.Globalization.CultureInfo.InvariantCulture), state: 11);
            if (target == SqlType.SmallInt && rounded is < short.MinValue or > short.MaxValue)
                throw SimulatedSqlException.ArithmeticOverflowForDataType("smallint", (m * 10000m).ToString("F0", System.Globalization.CultureInfo.InvariantCulture), state: 7);
        }
        else
        {
            // smallmoney never passes int; its narrower overflows report the
            // generic Msg 8115 for tinyint and Msg 220 naming the whole part
            // for smallint.
            if (target == SqlType.TinyInt && rounded is < 0 or > byte.MaxValue)
                throw SimulatedSqlException.ArithmeticOverflow("tinyint");
            if (target == SqlType.SmallInt && rounded is < short.MinValue or > short.MaxValue)
                throw SimulatedSqlException.ArithmeticOverflowForDataType("smallint", decimal.Truncate(m).ToString("F0", System.Globalization.CultureInfo.InvariantCulture), state: 5);
        }
        return target == SqlType.TinyInt ? FromByte((byte)rounded)
            : target == SqlType.SmallInt ? FromInt16((short)rounded)
            : FromInt32((int)rounded);
    }

    /// <summary>
    /// Parses a string into a <see cref="decimal"/> for money-target CAST.
    /// Strips a leading currency symbol from the documented set and any
    /// thousands commas, accepts an optional sign in either pre- or
    /// post-symbol position, then defers to <c>decimal.TryParse</c>
    /// for the numeric body. Bad input raises Msg 235 (the money-specific
    /// "Cannot convert a char value" message — distinct from Msg 8114
    /// used by decimal / float). Verified against SQL Server 2025:
    /// <list type="bullet">
    /// <item><c>'5.95'</c>, <c>'$5.95'</c>, <c>'-$5.95'</c>, <c>'$-5.95'</c>
    /// all valid</item>
    /// <item><c>'  $5.95  '</c> (surrounding whitespace) valid</item>
    /// <item><c>'$5,000.00'</c> (thousands comma) valid</item>
    /// <item><c>'5.5e2'</c> rejected</item>
    /// <item>an empty body — <c>''</c>, whitespace, or a sign, symbol or
    /// commas alone (<c>'$'</c>, <c>'-'</c>, <c>','</c>) — is 0 (probed
    /// 2026-09-24)</item>
    /// </list>
    /// </summary>
    private static decimal ParseMoneyString(string source, SqlType target)
    {
        // Only spaces may lead the amount, while whitespace of any kind may
        // trail it (probe-confirmed against SQL Server 2025).
        var span = source.AsSpan().TrimStart(' ').TrimEnd();
        // Optional sign before currency symbol.
        var negative = false;
        if (span.Length > 0 && (span[0] == '+' || span[0] == '-'))
        {
            negative = span[0] == '-';
            span = span[1..];
        }
        // Optional currency symbol — drop one if present, else carry on.
        var hadSymbol = span.Length > 0 && IsCurrencySymbol(span[0]);
        if (hadSymbol)
            span = span[1..];
        // A second sign is allowed only after the symbol (e.g.
        // <c>'$-5.95'</c>); a doubled sign without one is unreadable
        // ('+-1' is Msg 235, probed 2026-10-02 against SQL Server 2025).
        if (hadSymbol && span.Length > 0 && (span[0] == '+' || span[0] == '-'))
        {
            negative ^= span[0] == '-';
            span = span[1..];
        }
        // Strip thousands commas — money parsing is lenient about them
        // even though the literal grammar is not.
        Span<char> buffer = stackalloc char[span.Length];
        var written = 0;
        foreach (var c in span)
        {
            if (c != ',')
                buffer[written++] = c;
        }
        var body = buffer[..written].TrimStart(' ');
        // SQL Server's money parser does NOT accept scientific notation. A
        // decimal point alone is 0 too ('.' and '-.', probed 2026-09-25).
        if (body.Length == 0 || body is ".")
            return 0;
        return body.IndexOfAny(['e', 'E', '\0']) >= 0
            || !decimal.TryParse(
                body,
                System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,
                out var d)
                    ? throw (target == SqlType.SmallMoney ? SimulatedSqlException.CannotConvertCharToSmallMoney() : SimulatedSqlException.CannotConvertCharToMoney())
                    : negative ? -d : d;
    }

    /// <summary>
    /// True for the currency symbols SQL Server accepts in <c>money</c>
    /// literals and string-to-money CAST. Set was verified against SQL
    /// Server 2025: dollar / cent / pound / yen / euro / Thai baht plus the
    /// first half of the Unicode Currency Symbols block (U+20A0-U+20B1
    /// inclusive — <c>₠</c> through <c>₱</c>). The newer Indian rupee
    /// (<c>₹</c>, U+20B9) and beyond are rejected by SQL Server.
    /// </summary>
    private static bool IsCurrencySymbol(char c) =>
        c is '$' or '¢' or '£' or '¥' or '฿' or (>= '₠' and <= '₱');

    private SqlValue CoerceToApproximate(SqlType target)
    {
        // Empty / whitespace-only strings → 0.0 (verified against SQL Server
        // 2025; differs from decimal, where empty raises Msg 8114).
        var d = this.Type switch
        {
            _ when SqlType.IsStringCategory(this.Type) => ParseStringToDouble(this.AsString, this.Type, target),
            _ when SqlType.IsIntegerCategory(this.Type) => AsInt64Widened(this),
            DecimalSqlType => this.AsDecimal38.ToDouble(),
            _ when this.Type == SqlType.Float => this.AsDouble,
            _ when this.Type == SqlType.Real => this.AsSingle,
            _ when SqlType.IsMoneyCategory(this.Type) => (double)this.AsMoney,
            DateTimeSqlType or SmallDateTimeSqlType => this.LegacyDayCountAsDouble(),
            _ => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target),
        };
        if (target == SqlType.Float)
            return FromDouble(d);
        // A value past real's range is Msg 232 naming it at seventeen digits —
        // the generic Msg 8115 from a string — not an infinity (probed
        // 2026-09-25 against SQL Server 2025).
        var narrowed = (float)d;
        if (float.IsInfinity(narrowed) && double.IsFinite(d))
        {
            throw SqlType.IsStringCategory(this.Type)
                ? SimulatedSqlException.ArithmeticOverflow("real")
                : SimulatedSqlException.ArithmeticOverflowForType("real", d, state: 2);
        }
        return FromSingle(narrowed);
    }

    private SqlValue CoerceFromApproximate(SqlType target)
    {
        var d = this.Type == SqlType.Float ? this.AsDouble : (double)this.AsSingle;
        if (SqlType.IsStringCategory(target))
            return FromString(target, this.FormatApproximateWithStyle(0));
        if (target is DecimalSqlType targetDecimal)
            return FromDecimal(targetDecimal, FloatToDecimal38(d, targetDecimal, this.Type));
        if (target == SqlType.DateTime)
            return this.CoerceToDateTime();
        if (target == SqlType.SmallDateTime)
            return this.CoerceToSmallDateTime();
        if (!SqlType.IsIntegerCategory(target))
            throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target);

        // Any non-zero value is bit 1, a fraction included (probe-confirmed
        // 2026-09-23: 1e-10 → 1); the integers truncate.
        if (target == SqlType.Bit)
            return FromBoolean(d != 0);

        // Float → int truncates toward zero (verified 1.5 → 1, -1.5 → -1).
        var truncated = Math.Truncate(d);
        try
        {
            return target == SqlType.Bit ? FromBoolean(truncated != 0)
                : target == SqlType.TinyInt ? FromByte(checked((byte)truncated))
                : target == SqlType.SmallInt ? FromInt16(checked((short)truncated))
                : target == SqlType.Int32 ? FromInt32(checked((int)truncated))
                : FromInt64(checked((long)truncated));
        }
        catch (OverflowException)
        {
            // float/real report the value-bearing Msg 232 for tinyint /
            // smallint / int targets; a bigint target stays Msg 8115.
            throw SimulatedSqlException.TryConversionOverflow(this, target)
                ?? SimulatedSqlException.ArithmeticOverflow(target.ToString()!);
        }
    }

    /// <summary>
    /// Parses a string into a <see cref="double"/> using SQL Server's
    /// <c>float</c> CAST rules: signed, decimal point optional, scientific
    /// notation accepted, surrounding whitespace stripped. Empty / whitespace-
    /// only strings return <c>0</c> (different from <c>decimal</c>, which
    /// rejects empty). <c>'inf'</c>/<c>'NaN'</c> are also rejected
    /// (verified Msg 8114 St 5 against SQL Server 2025).
    /// </summary>
    private static double ParseStringToDouble(string source, SqlType sourceType, SqlType target)
    {
        // Whitespace of any kind may lead the number — a tab, a line break, a
        // non-breaking or ideographic space — but only spaces may trail it,
        // and a varchar non-breaking space leading a real is refused where
        // it leads a float (probe-confirmed against SQL Server 2025). An
        // infinity or NaN symbol .NET would read is refused too.
        // A string of spaces alone reads as zero; any other whitespace-only
        // string is unreadable.
        if (source.AsSpan().Trim(' ').IsEmpty)
            return 0.0;
        var leading = source.AsSpan();
        while (leading.Length > 0 && char.IsWhiteSpace(leading[0])
            && !(leading[0] == '\u00A0' && target == SqlType.Real && !SqlType.IsNationalStringCategory(sourceType)))
        {
            leading = leading[1..];
        }
        var trimmed = leading.TrimEnd(' ').ToString();
        // A D marks the exponent as an E does (probed 2026-09-24 against SQL
        // Server 2025: '1d2' and '-1D+1' read as 100 and -10).
        if (trimmed.AsSpan().IndexOfAny('d', 'D') is >= 0 and var exponent)
            trimmed = string.Concat(trimmed.AsSpan(0, exponent), "e", trimmed.AsSpan(exponent + 1));
        if (!double.TryParse(
            trimmed,
            System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint | System.Globalization.NumberStyles.AllowExponent,
            System.Globalization.CultureInfo.InvariantCulture,
            out var d) || double.IsNaN(d) || !trimmed.AsSpan().ContainsAnyInRange('0', '9'))
        {
            throw SimulatedSqlException.StringConversionToNumberFailed(sourceType, target == SqlType.Real ? "real" : "float");
        }
        // A number past float's range is an overflow rather than unreadable,
        // named for the target; one below the smallest normal double reads as
        // a positive zero, while a written zero keeps its sign (probed
        // 2026-10-02 against SQL Server 2025: '2.2250738585072009E-308' and
        // '-1e-400' are 0, '-0' is -0).
        return double.IsInfinity(d) ? throw SimulatedSqlException.ArithmeticOverflow(target == SqlType.Real ? "real" : "float")
            : !double.IsNormal(d) && (d != 0 || !IsZeroMantissa(trimmed)) ? 0.0
            : d;
    }

    /// <summary>
    /// ANSI text taken into another code page's collation is converted there —
    /// best fit or '?' — within its own declared byte budget, whole characters
    /// only: compared with <c>'ss' COLLATE &lt;a _UTF8 name&gt;</c>, a
    /// <c>varchar(1)</c> <c>'ß'</c> reads empty, and against a code page 850
    /// name <c>'Ÿ'</c> reads <c>'Y'</c> (probed 2026-10-02 against SQL Server
    /// 2025).
    /// </summary>
    private static SqlValue MoveToCodePage(string text, int? sourceLength, SqlType target, Collation targetCollation)
    {
        if (Ascii.IsValid(text))
            return FromString(target, text);
        var stored = RowEncoder.StorageForm(FromString(target, text), target);
        // A declared target length is the budget — a column written takes
        // what fits it (probed 2026-10-05 against SQL Server 2025: a varchar(1)
        // literal 'é' stores whole in a varchar(10) UTF-8 column), a MAX one
        // none (probed 2026-10-19: 'mé' stores whole in a varchar(max) one) —
        // else the source's own.
        var budget = target switch
        {
            VarcharSqlType { length: > 0 } bounded => bounded.length,
            VarcharSqlType { length: -1 } => null,
            _ => sourceLength,
        };
        return target is VarcharSqlType && budget is int bytes
            && Collation.ClipToByteBudget(stored.AsString, bytes, targetCollation.StorageEncoding) is var clipped
            && clipped.Length != stored.AsString.Length
                ? FromString(target, clipped)
                : stored;
    }

    /// <summary>
    /// An <c>nvarchar(max)</c> value fills the rest of a <c>binary(N)</c> with
    /// UTF-16 spaces rather than zeros — <c>CAST(CAST(N'7' AS nvarchar(max)) AS
    /// binary(5))</c> is <c>0x3700200020</c>, where a bounded <c>nvarchar</c> or
    /// a <c>varchar(max)</c> pads with zeros (probed 2026-10-02 against SQL
    /// Server 2025).
    /// </summary>
    private static byte[] PadWithUnicodeSpaces(byte[] bytes, int length)
    {
        if (bytes.Length >= length)
            return bytes;
        var padded = new byte[length];
        bytes.CopyTo(padded, 0);
        for (var i = bytes.Length; i < length; i += 2)
            padded[i] = 0x20;
        return padded;
    }

    /// <summary>Whether the digits ahead of a numeric text's exponent are all zero.</summary>
    private static bool IsZeroMantissa(ReadOnlySpan<char> text)
    {
        var exponent = text.IndexOfAny('e', 'E');
        return !(exponent < 0 ? text : text[..exponent]).ContainsAnyInRange('1', '9');
    }

    /// <summary>
    /// Whether these bytes can't open a UTF-8 document — a control character
    /// other than tab, line feed or carriage return, or a lead byte starting no
    /// valid sequence — which real refuses before any parse, at line 0 (probed
    /// 2026-10-02 against SQL Server 2025: 0x01, 0x80, 0xE9, 0xFFFF and 0xEFBB
    /// are Msg 9403; 0x09, 0x7F and 0xC3A9 read).
    /// </summary>
    private static bool OpensNoUtf8Document(byte[] bytes)
    {
        if (bytes.Length == 0)
            return false;
        if (bytes[0] < 0x20)
            return bytes[0] is not (0x09 or 0x0A or 0x0D);
        if (bytes[0] < 0x80)
            return false;
        _ = System.Text.Unicode.Utf8.ToUtf16(bytes.AsSpan(0, Math.Min(bytes.Length, 4)), stackalloc char[4], out var read, out _, replaceInvalidSequences: false, isFinalBlock: false);
        return read == 0;
    }

    /// <summary>
    /// A string or binary value converted to <c>xml</c>: parsed, so a
    /// malformed one raises real's parse error, and stored in the canonical
    /// form real serializes it as (see <see cref="XmlWellFormedness"/>).
    /// <paramref name="preserveWhitespace"/> is <c>CONVERT</c> style 1, which
    /// keeps whitespace-only text; any other source takes the ordinary
    /// conversion.
    /// </summary>
    internal SqlValue CoerceToXml(bool preserveWhitespace)
    {
        if (this.IsNull || this.Type is XmlSqlType)
            return this.CoerceTo(SqlType.Xml);
        if (SqlType.IsStringCategory(this.Type))
        {
            var national = SqlType.IsNationalStringCategory(this.Type);
            return FromXml(XmlWellFormedness.Canonical(national ? this.AsString : RedecodeDeclaredXml(this.AsString, this.Type.Collation), national, preserveWhitespace));
        }
        if (this.Type is VarbinarySqlType or BinarySqlType)
        {
            var (text, national) = DecodeXmlBytes(this.AsBytes);
            return FromXml(XmlWellFormedness.Canonical(text, national, preserveWhitespace));
        }
        return this.CoerceTo(SqlType.Xml);
    }

    /// <summary>
    /// Reads a binary value as XML text the way real does, probed 2026-09-23
    /// against SQL Server 2025: a byte-order mark decides the encoding (UTF-8,
    /// or UTF-16 either way round), so does an unmarked UTF-16 <c>&lt;</c>
    /// (<c>3C 00</c> / <c>00 3C</c>); otherwise the XML declaration's
    /// encoding, and failing that UTF-8. A byte sequence the encoding can't
    /// read decodes to U+FFFF, which the parse then reports as the illegal
    /// XML character real reports there (<c>0x3C613EE9…</c>, a bare Latin-1
    /// <c>é</c>, is Msg 9420). Answers whether the text arrived as UTF-16.
    /// </summary>
    internal static (string Text, bool National) DecodeXmlBytes(byte[] bytes)
    {
        switch (bytes)
        {
            case [0xEF, 0xBB, 0xBF, ..]:
                return (StrictXmlEncoding(Encoding.UTF8).GetString(bytes, 3, bytes.Length - 3), false);
            case [0xFF, 0xFE, ..]:
                return (StrictXmlEncoding(Encoding.Unicode).GetString(bytes, 2, bytes.Length - 2), true);
            case [0xFE, 0xFF, ..]:
                return (StrictXmlEncoding(Encoding.BigEndianUnicode).GetString(bytes, 2, bytes.Length - 2), true);
            case [0x3C, 0x00, ..]:
                return (StrictXmlEncoding(Encoding.Unicode).GetString(bytes), true);
            case [0x00, 0x3C, ..]:
                return (StrictXmlEncoding(Encoding.BigEndianUnicode).GetString(bytes), true);
        }

        if (OpensNoUtf8Document(bytes))
            throw SimulatedSqlException.XmlParsingFailed(XmlParseError.UnrecognizedInputSignature, 0, 0);

        var encoding = Encoding.UTF8;
        if (DeclaredXmlEncoding().Match(Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, 200))) is { Success: true } declared)
        {
            // An unrecognized name, or a 16-bit encoding these bytes can't be,
            // reaches the parse as written, which reports it.
            try
            {
                if (Encoding.GetEncoding(declared.Groups[1].Value) is not (UnicodeEncoding or UTF32Encoding) and var named)
                    encoding = named;
            }
            catch (ArgumentException)
            {
            }
        }
        return (StrictXmlEncoding(encoding).GetString(bytes), false);
    }

    /// <summary>
    /// A <c>varchar</c> document read as its bytes in its own code page under
    /// the single-byte or UTF-8 encoding its declaration names, as real reads
    /// it (probed 2026-10-19 against SQL Server 2025: <c>'Ã©'</c> declared
    /// <c>utf-8</c> is <c>é</c>, and a bare <c>é</c> declared <c>utf-8</c> is
    /// Msg 9420); a 16-bit or unrecognized name reaches the parse as written,
    /// which reports it.
    /// </summary>
    private static string RedecodeDeclaredXml(string text, Collation? collation)
    {
        if (Ascii.IsValid(text) || collation is null || DeclaredXmlEncoding().Match(text) is not { Success: true } declared)
            return text;
        try
        {
            return Encoding.GetEncoding(declared.Groups[1].Value) is not (UnicodeEncoding or UTF32Encoding) and var named && named.CodePage != collation.StorageEncoding.CodePage
                ? StrictXmlEncoding(named).GetString(collation.StorageEncoding.GetBytes(text))
                : text;
        }
        catch (ArgumentException)
        {
            return text;
        }
    }

    private static Encoding StrictXmlEncoding(Encoding encoding) =>
        Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ExceptionFallback, new DecoderReplacementFallback("\uFFFF"));

    [System.Text.RegularExpressions.GeneratedRegex(@"^<\?xml[^>]*?\sencoding\s*=\s*[""']([^""']+)[""']")]
    private static partial System.Text.RegularExpressions.Regex DeclaredXmlEncoding();

    private SqlValue CoerceToDecimal(DecimalSqlType target) => this.Type switch
    {
        _ when SqlType.IsStringCategory(this.Type) => FromDecimal(target, ParseDecimal(this.AsString, this.Type, target)),
        _ when SqlType.IsIntegerCategory(this.Type) => FromDecimal(target, RescaleOrOverflow(Decimal38.FromInt64(AsInt64Widened(this)), target, this.Type)),
        DecimalSqlType => FromDecimal(target, RescaleOrOverflow(this.AsDecimal38, target, this.Type)),
        _ when SqlType.IsMoneyCategory(this.Type) => FromDecimal(target, RescaleOrOverflow(this.AsMoneyDecimal38, target, this.Type)),
        // float / real → decimal is a permitted conversion (implicit and
        // explicit), not the Msg 529 rejection: an out-of-range magnitude
        // raises Msg 8115 arithmetic overflow. real converts from its own
        // 4-byte value (not widened to double first) so the decimal keeps the
        // ~7-significant-digit representation real does. Probe-confirmed
        // against SQL Server 2025 (2026-07-23; ODBC / pyodbc binds a Python
        // float parameter as float, so SQLAlchemy's decimal inserts land here).
        _ when this.Type == SqlType.Float => FromDecimal(target, FloatToDecimal38(this.AsDouble, target, SqlType.Float)),
        _ when this.Type == SqlType.Real => FromDecimal(target, FloatToDecimal38(this.AsSingle, target, SqlType.Real)),
        VarbinarySqlType or BinarySqlType or RowVersionSqlType => FromDecimal(target, RescaleOrOverflow(DecodeNumericFromBytes(this.AsBytes, this.Type), target, SqlType.Varbinary)),
        DateTimeSqlType or SmallDateTimeSqlType => FromDecimal(target, RescaleOrOverflow(this.LegacyDayCount(target.scale), target, this.Type)),
        _ => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target),
    };

    /// <summary>
    /// A legacy <c>datetime</c> / <c>smalldatetime</c> as the number it
    /// converts to: days since 1900-01-01 with the time as the exact fraction
    /// of a day — a datetime's 1/300-second granules over 25,920,000, a
    /// smalldatetime's minutes over 1,440 — rounded half away from zero at
    /// <paramref name="scale"/>. <c>2023-12-31 11:59:59.997</c> is
    /// <c>45289.49999996141975308642</c> at scale 20, and
    /// <c>1899-12-31 18:00</c> is <c>-0.25</c> (probed 2026-09-24 against SQL
    /// Server 2025).
    /// </summary>
    private Decimal38 LegacyDayCount(int scale)
    {
        var (numerator, unitsPerDay) = this.LegacyDayUnits();
        var scaled = numerator * System.Numerics.BigInteger.Pow(10, scale);
        var quotient = System.Numerics.BigInteger.DivRem(System.Numerics.BigInteger.Abs(scaled), unitsPerDay, out var remainder);
        if (remainder * 2 >= unitsPerDay)
            quotient++;
        return quotient >= System.Numerics.BigInteger.Pow(10, Decimal38.MaxPrecision)
            ? throw SimulatedSqlException.ArithmeticOverflowConverting(this.Type, "numeric", state: 6)
            : Decimal38.FromParts((UInt128)quotient, scaled.Sign < 0, scale);
    }

    /// <summary>The <see cref="LegacyDayCount"/> value as <c>float</c> reads it.</summary>
    private double LegacyDayCountAsDouble()
    {
        var (numerator, unitsPerDay) = this.LegacyDayUnits();
        return (double)numerator / unitsPerDay;
    }

    /// <summary>A legacy date-time as whole time units since 1900-01-01, and the units in a day.</summary>
    private (System.Numerics.BigInteger Units, long UnitsPerDay) LegacyDayUnits()
    {
        if (this.Type is SmallDateTimeSqlType)
        {
            var small = this.AsSmallDateTime;
            return (((System.Numerics.BigInteger)(small.Date - SmallDateTimeSqlType.BaseDate).Days * 1440) + (long)small.TimeOfDay.TotalMinutes, 1440);
        }
        var value = this.AsDateTime;
        return (((System.Numerics.BigInteger)(value.Date - DateTimeSqlType.BaseDate).Days * DateTimeSqlType.TicksPerDay) + DateTimeSqlType.UnitsFromTicks(value.TimeOfDay.Ticks), DateTimeSqlType.TicksPerDay);
    }

    /// <summary>
    /// <c>float</c> / <c>real</c> → <c>decimal</c>, reading the operand's
    /// <b>exact</b> binary value and rounding half away from zero at the
    /// target's scale — real's own rule, so
    /// <c>CAST(CAST(1.1 AS real) AS decimal(20, 10))</c> is
    /// <c>1.1000000238</c> rather than a seven-digit approximation, and
    /// <c>CAST(CAST(1e30 AS float) AS decimal(38, 0))</c> is the double's
    /// exact <c>1000000000000000019884624838656</c>. NaN, an infinity or a
    /// magnitude past the target raises Msg 8115 at real's state 6.
    /// </summary>
    private static Decimal38 FloatToDecimal38(double value, DecimalSqlType target, SqlType source) =>
        Decimal38.TryFromDouble(value, target.precision, target.scale, out var result)
            ? result
            : throw SimulatedSqlException.ArithmeticOverflowConverting(source, "numeric", state: 6);

    /// <summary>
    /// <c>float</c> / <c>real</c> → <c>money</c> / <c>smallmoney</c>: the same
    /// exact-binary reading at money's fixed scale of 4. A magnitude past the
    /// target's range is the value-bearing Msg 232 an approximate source
    /// reports, with the six fractional digits real writes.
    /// </summary>
    private static Decimal38 FloatToMoneyChecked(double value, SqlType target) =>
        Decimal38.TryFromDouble(value, MoneySqlType.Precision, MoneySqlType.Scale, out var result)
            && result.Magnitude <= (UInt128)(target == SqlType.SmallMoney ? int.MaxValue : long.MaxValue)
            ? result
            : throw SimulatedSqlException.ArithmeticOverflowForType(target.SqlServerName, value, state: 2);

    private SqlValue CoerceFromDecimal(SqlType target)
    {
        var d = this.AsDecimal38;
        if (SqlType.IsStringCategory(target))
            return FromString(target, d.ToString());
        if (target == SqlType.Float)
            return FromDouble(d.ToDouble());
        if (target == SqlType.Real)
            return FromSingle((float)d.ToDouble());
        if (SqlType.IsMoneyCategory(target))
            return FromMoney(target, d);
        if (target == SqlType.DateTime)
            return this.CoerceToDateTime();
        if (target == SqlType.SmallDateTime)
            return this.CoerceToSmallDateTime();
        if (!SqlType.IsIntegerCategory(target))
            throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target);

        // Any non-zero value is bit 1, a fraction included (probe-confirmed
        // 2026-09-23: 0.1 and -0.5 → 1), and no value is out of its range.
        if (target == SqlType.Bit)
            return FromBoolean(!d.IsZero);

        // Decimal → integer truncates toward zero (verified against
        // SQL Server 2025: 1.5 → 1, -1.5 → -1, 0.5 → 0). Range overflow
        // raises the standard Msg 8115 with the target type name.
        if (!Decimal38.TryToInt64(d, out var truncated))
            throw SimulatedSqlException.ArithmeticOverflow(target.ToString()!);
        try
        {
            return target == SqlType.Bit ? FromBoolean(truncated != 0)
                : target == SqlType.TinyInt ? FromByte(checked((byte)truncated))
                : target == SqlType.SmallInt ? FromInt16(checked((short)truncated))
                : target == SqlType.Int32 ? FromInt32(checked((int)truncated))
                : FromInt64(truncated);
        }
        catch (OverflowException)
        {
            throw SimulatedSqlException.ArithmeticOverflow(target.ToString()!);
        }
    }

    /// <summary>
    /// Restates <paramref name="value"/> at <paramref name="target"/>'s scale —
    /// rounding half away from zero where that narrows it (verified against
    /// SQL Server 2025: <c>'12.345' → 12.35</c>, <c>'-12.345' → -12.35</c>) and
    /// padding zeros where it widens it — and validates the result against the
    /// target's declared precision, reporting Msg 8115 in the source's own
    /// wording when it doesn't fit.
    /// </summary>
    private static Decimal38 RescaleOrOverflow(in Decimal38 value, DecimalSqlType target, SqlType source) =>
        Decimal38.TryRescale(value, target.precision, target.scale, out var result)
            ? result
            : throw DecimalConversionOverflow(value, target, source);

    /// <summary>
    /// Msg 8115 for a value that outgrew a <c>decimal</c> / <c>numeric</c>
    /// target, named the way real names it: the source family, with a
    /// <c>decimal</c> source reported as <c>numeric</c> — probe-confirmed
    /// across int / bigint / money / varchar / numeric sources.
    /// </summary>
    /// <remarks>
    /// A numeric source splits the state by how far the value overran: state 6
    /// where restating it at the target's scale would need more than 38 digits
    /// (<c>CAST(CAST(370.93049074045129 AS decimal(18, 14)) AS
    /// decimal(38, 37))</c>), state 8 where it stays inside 38 and merely
    /// exceeds the declared precision (<c>CAST(CAST(123456 AS decimal(9, 0)) AS
    /// decimal(5, 0))</c>). An integer source splits the same way while naming
    /// its own family — <c>CAST(1 AS decimal(38, 38))</c> is state 6,
    /// <c>CAST(1 AS decimal(37, 37))</c> state 8 (probed 2026-10-01 against SQL
    /// Server 2025). Every other source family reports state 8.
    /// </remarks>
    private static SimulatedSqlException DecimalConversionOverflow(in Decimal38 value, DecimalSqlType target, SqlType source)
    {
        var state = Decimal38.TryRescale(value, Decimal38.MaxPrecision, target.scale, out _) ? (byte)8 : (byte)6;
        return source is DecimalSqlType ? SimulatedSqlException.ArithmeticOverflowToTarget("numeric", state)
            : SqlType.IsMoneyCategory(source) && state == 6 ? SimulatedSqlException.InsufficientResultSpaceForMoney(source, "numeric", state: 1)
            : source == SqlType.Bit ? SimulatedSqlException.ArithmeticOverflowConverting(SqlType.TinyInt, "numeric", state)
            : SimulatedSqlException.ArithmeticOverflowConverting(source, "numeric", SqlType.IsIntegerCategory(source) || source is DateTimeSqlType or SmallDateTimeSqlType ? state : (byte)8);
    }

    /// <summary>
    /// A <c>decimal</c> read as a fractional day count for the legacy
    /// date/time conversions. Only a magnitude far outside every legal
    /// date leaves the .NET <see cref="decimal"/> range, so failing to cross
    /// is real's own Msg 8115 against the date target.
    /// </summary>
    private static decimal FractionalDaysOrOverflow(in Decimal38 value, SqlType target) =>
        Decimal38.TryToDotNetDecimal(value, out var days)
            ? days
            : throw SimulatedSqlException.ArithmeticOverflow(target.ToString()!);

    // The same of a float, a billion days being far outside every date too.
    private static decimal FractionalDaysOrOverflow(double value, SqlType target) =>
        Math.Abs(value) < 1e9 ? BinaryFloatToDecimal.FromDouble(value) : throw SimulatedSqlException.ArithmeticOverflow(target.ToString()!);

    private static decimal FractionalDaysOrOverflow(float value, SqlType target) =>
        Math.Abs(value) < 1e9f ? BinaryFloatToDecimal.FromSingle(value) : throw SimulatedSqlException.ArithmeticOverflow(target.ToString()!);

    /// <summary>
    /// Parses a string into a <c>decimal</c> / <c>numeric</c> using SQL
    /// Server's own grammar: surrounding whitespace, one leading sign, digits
    /// with at most one decimal point, and nothing else — no exponent, no
    /// grouping separator, no currency symbol, each of which real answers with
    /// Msg 8114 (probe-confirmed, <c>'1e5'</c> included; empty and
    /// whitespace-only likewise, distinct from float where empty is 0).
    /// Fractional digits past the target's scale round half away from zero, and
    /// the digit count is judged after that rounding.
    /// </summary>
    private static Decimal38 ParseDecimal(string source, SqlType sourceType, DecimalSqlType target)
    {
        // Only spaces surround the number, as for the integer family; the
        // shared parser also serves PARSE(), which trims every kind.
        if (HasNonSpaceWhitespaceEdge(source))
            throw SimulatedSqlException.StringConversionToNumberFailed(sourceType, "numeric");
        // A sign may be spaced from its digits ('- 1' is -1), and a sign
        // alone is the overflow a number past numeric's domain reports
        // (probed 2026-09-25 against SQL Server 2025).
        var trimmed = source.AsSpan().Trim(' ');
        if (trimmed.Length > 0 && trimmed[0] is '+' or '-')
        {
            var digits = trimmed[1..].TrimStart(' ');
            if (digits.IsEmpty)
                throw SimulatedSqlException.ArithmeticOverflowConverting(sourceType, "numeric", state: 6);
            if (digits[0] is not ('+' or '-'))
                source = string.Concat(trimmed[..1], digits);
        }
        return Decimal38.TryParse(source, target.precision, target.scale, out var parsed) switch
        {
            Decimal38ParseOutcome.Success => parsed,
            Decimal38ParseOutcome.ExceedsNumericDomain =>
                throw SimulatedSqlException.ArithmeticOverflowConverting(sourceType, "numeric", state: 6),
            Decimal38ParseOutcome.ExceedsDeclaredPrecision =>
                throw SimulatedSqlException.ArithmeticOverflowConverting(sourceType, "numeric", state: 8),
            _ => throw SimulatedSqlException.StringConversionToNumberFailed(sourceType, "numeric"),
        };
    }

    private static bool HasNonSpaceWhitespaceEdge(string source)
    {
        var trimmed = source.AsSpan().Trim(' ');
        return trimmed.Length > 0 && (char.IsWhiteSpace(trimmed[0]) || char.IsWhiteSpace(trimmed[^1]));
    }

    private SqlValue CoerceToUniqueIdentifier() => this.Type switch
    {
        _ when SqlType.IsStringCategory(this.Type) => FromGuid(ParseGuid(this.AsString)),
        VarbinarySqlType or BinarySqlType => FromGuid(VarbinaryToGuid(this.AsBytes)),
        _ => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, SqlType.UniqueIdentifier),
    };

    private SqlValue CoerceFromUniqueIdentifier(SqlType target) => target switch
    {
        _ when SqlType.IsStringCategory(target) => FromString(target, this.AsGuid.ToString("D").ToUpperInvariant()),
        _ when target is VarbinarySqlType => FromVarbinary((VarbinarySqlType)target, this.AsGuid.ToByteArray()),
        BinarySqlType binTarget => FromBinary(binTarget, this.AsGuid.ToByteArray()),
        _ => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target),
    };

    /// <summary>
    /// Parses a string into a <see cref="Guid"/> matching SQL Server's
    /// <c>uniqueidentifier</c> CAST rules. Accepts the <c>D</c>
    /// (<c>xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx</c>) and <c>B</c> (the same
    /// surrounded by braces) forms, case-insensitive on hex, with trailing
    /// whitespace allowed but leading whitespace rejected. A string longer
    /// than the 36-char D-form is accepted by parsing the leading 36
    /// characters and ignoring any trailing content (probe-confirmed:
    /// <c>'…-xxxxxxxxxxxx' + arbitrary tail</c> converts to the leading GUID —
    /// SSMS's Database Properties dialog leans on this, emitting an over-long
    /// all-zero GUID literal via <c>ISNULL(mirroring_guid, '0000…0000')</c>).
    /// Every parse failure surfaces as the same Msg 8169.
    /// </summary>
    private static Guid ParseGuid(string source)
    {
        // .NET's Guid.TryParseExact silently trims leading whitespace; SQL
        // Server's CAST does not, of any kind (a tab, a non-breaking space).
        // Reject the leading-whitespace case explicitly before delegating.
        if (source.Length > 0 && char.IsWhiteSpace(source[0]))
            throw SimulatedSqlException.ConversionFailedFromStringToUniqueIdentifier();
        var trimmed = source.TrimEnd();
        return Guid.TryParseExact(trimmed, "D", out var g) || Guid.TryParseExact(trimmed, "B", out g)
            ? g
            : source.Length >= 36 && Guid.TryParseExact(source.AsSpan(0, 36), "D", out g)
                ? g
            // A braced form ignores what follows its closing brace as the bare
            // form ignores what follows its 36th character (probed 2026-10-02
            // against SQL Server 2025).
            : source.Length >= 38 && Guid.TryParseExact(source.AsSpan(0, 38), "B", out g)
                ? g
                : throw SimulatedSqlException.ConversionFailedFromStringToUniqueIdentifier();
    }

    /// <summary>
    /// Builds a <see cref="Guid"/> from a varbinary payload, mirroring SQL
    /// Server's lenient length handling: payloads shorter than 16 bytes are
    /// right-padded with zeros, longer payloads are truncated to the first
    /// 16 bytes. No length error is raised.
    /// </summary>
    private static Guid VarbinaryToGuid(byte[] bytes)
    {
        Span<byte> buffer = stackalloc byte[16];
        bytes.AsSpan(0, Math.Min(16, bytes.Length)).CopyTo(buffer);
        return new Guid(buffer);
    }

    // Binary wire-format decoders for the date/time family. Encodings probed
    // against SQL Server 2025 on 2026-05-17 via
    // CAST(CAST(<literal> AS <date-type>) AS varbinary(20)). The layouts
    // documented at each helper match the bytes SSMS emits in BACPAC-style
    // INSERT statements (`CAST(0x… AS DateTimeOffset)`), which is how
    // generated seed-data scripts commonly serialize their date columns.
    //
    // Common to time(N) / datetime2(N) / datetimeoffset(N):
    //   scale byte 0–7, then a little-endian unsigned integer giving the
    //   wall-clock time in 10^(-scale)-second units, sized 3 / 4 / 5 bytes
    //   for scales 0–2 / 3–4 / 5–7 respectively. Followed (for datetime2 and
    //   datetimeoffset) by 3 little-endian bytes of days since 0001-01-01,
    //   and (for datetimeoffset only) a 2-byte signed little-endian offset
    //   in minutes. datetimeoffset stores time + date as UTC; the offset
    //   shifts back to the original wall-clock during round-trip.
    //
    // Bytes the layout can't read are real's Msg 241, the same failure a
    // string reports (probed 2026-09-25 against SQL Server 2025: 0x01 and
    // 0xFF0A0B0C to date). Real also reads some longer all-zero forms and a
    // few other lengths the layout above doesn't, which aren't modeled.

    /// <summary>
    /// The inverse of the decoders below for a <c>date</c>, <c>time</c>,
    /// <c>datetime2</c> or <c>datetimeoffset</c> value; null for any other type.
    /// </summary>
    private byte[]? EncodeModernTemporal() => this.Type switch
    {
        DateTime2SqlType dateTime2 => EncodeScaledTemporal((byte)dateTime2.precision, this.AsDateTime2.TimeOfDay, DateOnly.FromDateTime(this.AsDateTime2), offsetMinutes: null),
        TimeSqlType time => EncodeScaledTemporal((byte)time.precision, this.AsTime, date: null, offsetMinutes: null),
        DateTimeOffsetSqlType offset => EncodeScaledTemporal(
            (byte)offset.precision,
            this.AsDateTimeOffset.UtcDateTime.TimeOfDay,
            DateOnly.FromDateTime(this.AsDateTimeOffset.UtcDateTime),
            (short)this.AsDateTimeOffset.Offset.TotalMinutes),
        _ when this.Type == SqlType.Date => EncodeDate(this.AsDate),
        _ => null,
    };

    private static byte[] EncodeDate(DateOnly date)
    {
        var bytes = new byte[3];
        WriteLittleEndian(bytes, 0, 3, (ulong)date.DayNumber);
        return bytes;
    }

    /// <summary>
    /// The scale byte, the time of day in 10^-scale-second units, then the
    /// date and the offset where the type has them.
    /// </summary>
    private static byte[] EncodeScaledTemporal(byte scale, TimeSpan timeOfDay, DateOnly? date, short? offsetMinutes)
    {
        var width = TimeWidthForScale(scale);
        var bytes = new byte[1 + width + (date is null ? 0 : 3) + (offsetMinutes is null ? 0 : 2)];
        bytes[0] = scale;
        WriteLittleEndian(bytes, 1, width, (ulong)(timeOfDay.Ticks / TicksPerScaledUnit(scale)));
        if (date is DateOnly day)
            WriteLittleEndian(bytes, 1 + width, 3, (ulong)day.DayNumber);
        if (offsetMinutes is short minutes)
            WriteLittleEndian(bytes, 1 + width + 3, 2, (ushort)minutes);
        return bytes;
    }

    private static long TicksPerScaledUnit(byte scale) => (long)Math.Pow(10, 7 - scale);

    private static void WriteLittleEndian(byte[] bytes, int offset, int width, ulong value)
    {
        for (var i = 0; i < width; i++)
            bytes[offset + i] = (byte)(value >> (8 * i));
    }

    private static DateOnly DecodeDateFromBytes(byte[] bytes) =>
        bytes.Length != 3
            ? throw SimulatedSqlException.ConversionFailedDateTimeFromString()
            : DateOnly.MinValue.AddDays((int)ReadLittleEndianUInt(bytes, 0, 3));

    private static TimeSpan DecodeTimeFromBytes(byte[] bytes)
    {
        if (bytes.Length < 1)
            throw SimulatedSqlException.ConversionFailedDateTimeFromString();
        var scale = bytes[0];
        var timeBytes = TimeWidthForScale(scale);
        return bytes.Length != 1 + timeBytes
            ? throw SimulatedSqlException.ConversionFailedDateTimeFromString()
            : DecodeTimeOfDay(bytes, 1, timeBytes, scale);
    }

    private static DateTime DecodeDateTime2FromBytes(byte[] bytes)
    {
        if (bytes.Length < 4)
            throw SimulatedSqlException.ConversionFailedDateTimeFromString();
        var scale = bytes[0];
        var timeBytes = TimeWidthForScale(scale);
        if (bytes.Length != 1 + timeBytes + 3)
            throw SimulatedSqlException.ConversionFailedDateTimeFromString();
        var time = DecodeTimeOfDay(bytes, 1, timeBytes, scale);
        var date = DateOnly.MinValue.AddDays((int)ReadLittleEndianUInt(bytes, 1 + timeBytes, 3));
        return date.ToDateTime(TimeOnly.MinValue).Add(time);
    }

    private static DateTimeOffset DecodeDateTimeOffsetFromBytes(byte[] bytes)
    {
        if (bytes.Length < 6)
            throw SimulatedSqlException.ConversionFailedDateTimeFromString();
        var scale = bytes[0];
        var timeBytes = TimeWidthForScale(scale);
        if (bytes.Length != 1 + timeBytes + 3 + 2)
            throw SimulatedSqlException.ConversionFailedDateTimeFromString();
        var utcTime = DecodeTimeOfDay(bytes, 1, timeBytes, scale);
        var utcDate = DateOnly.MinValue.AddDays((int)ReadLittleEndianUInt(bytes, 1 + timeBytes, 3));
        var offsetMinutes = (short)(bytes[1 + timeBytes + 3] | (bytes[1 + timeBytes + 4] << 8));
        // SQL Server stores the UTC instant; the constructor expects a local
        // wall-clock + offset, so shift back by adding the offset to the UTC
        // components before composing.
        var utc = new DateTime(utcDate.Year, utcDate.Month, utcDate.Day, 0, 0, 0, DateTimeKind.Unspecified).Add(utcTime);
        var localWallClock = utc.AddMinutes(offsetMinutes);
        return new DateTimeOffset(localWallClock, TimeSpan.FromMinutes(offsetMinutes));
    }

    /// <summary>
    /// Reads SQL Server's own <c>numeric</c> byte form, the one
    /// <c>CAST(&lt;decimal&gt; AS varbinary)</c> writes: precision, scale, a
    /// reserved byte, a sign byte (zero for negative), then the magnitude
    /// little-endian. Anything else — too short, a precision outside 1–38, a
    /// scale past the precision, a magnitude wider than the precision, a
    /// negative zero (probed 2026-09-24) — is
    /// real's Msg 8114, spelled <c>varbinary</c> for either binary source and
    /// <c>timestamp</c> for a rowversion (probe-confirmed against SQL Server
    /// 2025, 2026-09-23).
    /// </summary>
    private static Decimal38 DecodeNumericFromBytes(byte[] bytes, SqlType source)
    {
        var precision = bytes.Length > 4 ? bytes[0] : 0;
        var scale = bytes.Length > 4 ? bytes[1] : 0;
        UInt128 magnitude = 0;
        var fits = precision is >= 1 and <= Decimal38.MaxPrecision && scale <= precision;
        for (var i = bytes.Length - 1; fits && i >= 4; i--)
        {
            fits = magnitude >> 120 == 0;
            magnitude = (magnitude << 8) | bytes[i];
        }

        fits = fits && (magnitude != 0 || bytes[3] != 0);
        var value = fits ? Decimal38.FromParts(magnitude, bytes[3] == 0, scale) : default;
        return fits && value.SignificantDigits() <= precision
            ? value
            : throw SimulatedSqlException.ConvertingDataTypeError(source is RowVersionSqlType ? "timestamp" : "varbinary", "numeric");
    }

    /// <summary>
    /// The inverse of <see cref="DecodeNumericFromBytes"/>: the declared
    /// precision and scale, a zero byte, the sign (1 for zero or positive),
    /// then the magnitude little-endian in as few four-byte words as hold it
    /// — <c>CAST(CAST(1.5 AS decimal(5, 1)) AS varbinary)</c> is
    /// <c>0x050100010F000000</c> (probe-confirmed against SQL Server 2025,
    /// 2026-09-24).
    /// </summary>
    private static byte[] EncodeNumericToBytes(in Decimal38 value, DecimalSqlType type)
    {
        var magnitude = value.Magnitude;
        var words = 1;
        while (words < 4 && magnitude >> (32 * words) != 0)
            words++;
        var bytes = new byte[4 + (words * 4)];
        bytes[0] = type.precision;
        bytes[1] = type.scale;
        bytes[3] = value.IsNegative ? (byte)0 : (byte)1;
        for (var i = 0; i < words * 4; i++)
            bytes[4 + i] = (byte)(magnitude >> (8 * i));
        return bytes;
    }

    /// <summary>
    /// The rightmost <paramref name="width"/> bytes of a binary value, zero
    /// padded on the left when it is shorter — how real reads a binary as a
    /// fixed-width date/time form, the same big-endian alignment the integer
    /// conversions use (probe-confirmed against SQL Server 2025, 2026-09-23:
    /// <c>CAST(0x0102 AS datetime)</c> is <c>1900-01-01 00:00:00.860</c>).
    /// </summary>
    private static byte[] RightAligned(byte[] bytes, int width)
    {
        if (bytes.Length == width)
            return bytes;
        var aligned = new byte[width];
        var take = Math.Min(width, bytes.Length);
        Array.Copy(bytes, bytes.Length - take, aligned, width - take, take);
        return aligned;
    }

    /// <summary>
    /// The inverse of <see cref="DecodeLegacyDateTimeFromBytes"/> /
    /// <see cref="DecodeSmallDateTimeFromBytes"/>: a <c>datetime</c>'s 8-byte
    /// day / 1/300-second pair, or a <c>smalldatetime</c>'s 4-byte day /
    /// minute pair, big-endian.
    /// </summary>
    private byte[] EncodeLegacyDateTime()
    {
        var baseDate = new DateTime(1900, 1, 1);
        if (this.Type is SmallDateTimeSqlType)
        {
            var small = this.AsSmallDateTime;
            var smallBytes = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(smallBytes, (ushort)(small.Date - baseDate).Days);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(smallBytes.AsSpan(2), (ushort)small.TimeOfDay.TotalMinutes);
            return smallBytes;
        }

        var value = this.AsDateTime;
        var bytes = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes, (value.Date - baseDate).Days);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), (uint)DateTimeSqlType.UnitsFromTicks(value.TimeOfDay.Ticks));
        return bytes;
    }

    /// <summary>
    /// Decodes the legacy 8-byte <c>datetime</c> binary format, read from the
    /// rightmost eight bytes: a big-endian signed day count since 1900-01-01,
    /// then a big-endian count of 1/300-second granules. A day outside the
    /// type's range or a granule count past midnight is real's Msg 210.
    /// </summary>
    private static DateTime DecodeLegacyDateTimeFromBytes(byte[] bytes)
    {
        var aligned = RightAligned(bytes, 8);
        var days = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(aligned);
        var units = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(aligned.AsSpan(4));
        if (days is < DateTimeSqlType.MinDayCount or > DateTimeSqlType.MaxDayCount || units >= DateTimeSqlType.TicksPerDay)
            throw SimulatedSqlException.ConversionFailedFromBinaryToDateTime();

        return DateTimeSqlType.FromParts(days, units);
    }

    /// <summary>
    /// Decodes the legacy 4-byte <c>smalldatetime</c> binary format, read from
    /// the rightmost four bytes: 2 bytes big-endian unsigned days since
    /// 1900-01-01, then 2 bytes big-endian unsigned minutes since midnight.
    /// A minute count past midnight or a day past 2079-06-06 is real's Msg 210
    /// from a binary, but Msg 8115 from a rowversion (probe-confirmed against
    /// SQL Server 2025, 2026-09-23).
    /// </summary>
    private static DateTime DecodeSmallDateTimeFromBytes(byte[] bytes, bool fromRowVersion)
    {
        var aligned = RightAligned(bytes, 4);
        var days = (aligned[0] << 8) | aligned[1];
        var minutes = (aligned[2] << 8) | aligned[3];
        const int MaxDays = 65378; // 2079-06-06
        return days <= MaxDays && minutes < 1440 ? new DateTime(1900, 1, 1).AddDays(days).AddMinutes(minutes)
            : fromRowVersion ? throw SimulatedSqlException.ArithmeticOverflow("smalldatetime")
            : throw SimulatedSqlException.ConversionFailedFromBinaryToDateTime();
    }

    private static int TimeWidthForScale(byte scale) => scale switch
    {
        <= 2 => 3,
        <= 4 => 4,
        <= 7 => 5,
        _ => throw SimulatedSqlException.ConversionFailedDateTimeFromString(),
    };

    private static TimeSpan DecodeTimeOfDay(byte[] bytes, int offset, int width, byte scale)
    {
        var raw = ReadLittleEndianUInt(bytes, offset, width);
        // raw is in 10^(-scale)-second units. Convert to .NET Ticks (10^-7 s):
        // multiplier = 10^(7-scale).
        var multiplier = scale switch
        {
            0 => 10_000_000L,
            1 => 1_000_000L,
            2 => 100_000L,
            3 => 10_000L,
            4 => 1_000L,
            5 => 100L,
            6 => 10L,
            _ => 1L,
        };
        return TimeSpan.FromTicks(raw * multiplier);
    }

    private static long ReadLittleEndianUInt(byte[] bytes, int offset, int width)
    {
        long acc = 0;
        for (var i = 0; i < width; i++)
            acc |= (long)bytes[offset + i] << (i * 8);
        return acc;
    }

    /// <summary>
    /// Formats an integer-family value as a SQL-Server-compatible string:
    /// signed decimal digits in invariant culture; <c>bit</c> renders as
    /// <c>"1"</c>/<c>"0"</c>.
    /// </summary>
    private static string FormatIntegerToString(SqlValue value) =>
        value.Type == SqlType.Bit ? (value.AsBoolean ? "1" : "0")
        : value.Type == SqlType.TinyInt ? value.AsByte.ToString(CultureInfo.InvariantCulture)
        : value.Type == SqlType.SmallInt ? value.AsInt16.ToString(CultureInfo.InvariantCulture)
        : value.Type == SqlType.Int32 ? value.AsInt32.ToString(CultureInfo.InvariantCulture)
        : value.AsInt64.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Encodes a string for binary/varbinary CAST: UTF-16 LE for
    /// <c>nvarchar</c> / <c>nchar</c> / <c>ntext</c> / <c>sysname</c> sources,
    /// otherwise the source collation's own storage encoding — the bytes the
    /// column actually holds, so <c>CONVERT(varbinary, col)</c> agrees with
    /// <c>DATALENGTH(col)</c> and round-trips. Matches the default-style
    /// (style 0) byte rendering real SQL Server uses; explicit-style CONVERT
    /// routes through <see cref="CoerceStringToBinaryWithStyle"/> for the
    /// hex-string forms.
    /// </summary>
    /// <remarks>
    /// Not <c>Encoding.Latin1</c>: that is ISO-8859-1, which differs from
    /// CP1252 across 0x80-0x9F and best-fit-folds rather than preserving
    /// (probe-confirmed real: <c>€</c> → 0x80, <c>Š</c> → 0x8A, <c>—</c> →
    /// 0x97, where Latin1 gives 0x3F / 0x53 / 0x2D).
    /// </remarks>
    private static byte[] EncodeStringForBinary(string source, SqlType sourceType) =>
        sourceType is NVarcharSqlType or NCharSqlType or NTextSqlType or SystemNameSqlType
            ? SystemNameSqlType.Utf16LeBytes(source)
            : (sourceType.Collation ?? Collation.Baseline).StorageEncoding.GetBytes(source);

    /// <summary>
    /// Decodes a varbinary/binary payload into an integer-family value the way
    /// SQL Server's binary→integer CAST does: big-endian, keeping the rightmost
    /// <c>width</c> bytes (left-truncation), zero-filling the high bytes when the
    /// payload is shorter, then reading the window as a two's-complement integer
    /// of the target's width. Truncation is silent (no overflow). <c>bit</c>
    /// tests only the final byte for non-zero; an empty payload is 0 / false.
    /// </summary>
    private static SqlValue VarbinaryToInteger(ReadOnlySpan<byte> bytes, SqlType target)
    {
        if (target == SqlType.Bit)
            return FromBoolean(bytes.Length > 0 && bytes[^1] != 0);

        var width = target == SqlType.TinyInt ? 1
            : target == SqlType.SmallInt ? 2
            : target == SqlType.Int32 ? 4
            : 8;
        Span<byte> buffer = stackalloc byte[8];
        var take = Math.Min(width, bytes.Length);
        // Right-align the rightmost `take` source bytes into the low end of the
        // 8-byte window so a big-endian int64 read yields the target integer.
        bytes[^take..].CopyTo(buffer[(8 - take)..]);
        var value = System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(buffer);
        return target == SqlType.TinyInt ? FromByte((byte)value)
            : target == SqlType.SmallInt ? FromInt16((short)value)
            : target == SqlType.Int32 ? FromInt32((int)value)
            : FromInt64(value);
    }

    /// <summary>
    /// Decodes a varbinary/binary payload into a <c>money</c>/<c>smallmoney</c>
    /// value: the rightmost 8 (money) / 4 (smallmoney) bytes are read big-endian
    /// as a two's-complement integer of scale-4 currency units, then divided by
    /// 10000. Shorter payloads zero-fill the high bytes.
    /// </summary>
    private static decimal VarbinaryToMoneyUnits(ReadOnlySpan<byte> bytes, SqlType target)
    {
        var width = target == SqlType.SmallMoney ? 4 : 8;
        Span<byte> buffer = stackalloc byte[8];
        var take = Math.Min(width, bytes.Length);
        bytes[^take..].CopyTo(buffer[(8 - take)..]);
        var units = System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(buffer);
        // smallmoney is a 4-byte signed unit count; sign-extend from int32.
        if (target == SqlType.SmallMoney)
            units = (int)units;
        return units / 10000m;
    }

    /// <summary>
    /// Encodes an integer-family value into big-endian bytes for a binary /
    /// varbinary CAST target. The value is first rendered in its native width
    /// (bit/tinyint → 1, smallint → 2, int → 4, bigint → 8) as big-endian
    /// two's-complement, then fitted to the target width: fixed-width
    /// <c>binary(N)</c> left-zero-pads or left-truncates to exactly N bytes;
    /// <c>varbinary(N)</c> keeps the native width and only left-truncates when
    /// N is narrower (never left-pads). Length ≤ 0 (unspecified / MAX
    /// varbinary) keeps the native width.
    /// </summary>
    private static byte[] EncodeIntegerToBinary(SqlValue value, int declaredLength, bool fixedWidth)
    {
        var native = value.Type == SqlType.SmallInt ? 2
            : value.Type == SqlType.Int32 ? 4
            : value.Type == SqlType.BigInt ? 8
            : 1;
        return FitToBinaryWidth(AsInt64Widened(value), native, declaredLength, fixedWidth);
    }

    /// <summary>
    /// The low <paramref name="native"/> bytes of <paramref name="value"/>,
    /// big-endian, fitted to a binary target the way every number converts:
    /// fixed-width <c>binary(N)</c> left-zero-pads or left-truncates to exactly
    /// N bytes; <c>varbinary(N)</c> keeps the native width and only
    /// left-truncates when N is narrower. Length ≤ 0 keeps the native width.
    /// </summary>
    private static byte[] FitToBinaryWidth(long value, int native, int declaredLength, bool fixedWidth)
    {
        Span<byte> wide = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(wide, value);
        var nativeBytes = wide[(8 - native)..];

        var width = fixedWidth ? declaredLength
            : declaredLength <= 0 ? native
            : Math.Min(declaredLength, native);

        var result = new byte[width];
        if (width <= native)
            nativeBytes[(native - width)..].CopyTo(result);
        else
            nativeBytes.CopyTo(result.AsSpan(width - native));
        return result;
    }

    /// <summary>
    /// A vector's conversions, which reach the character strings and nothing
    /// else: text reads as a JSON array (<see cref="VectorSqlType.Parse"/>),
    /// a vector writes its text form but refuses (Msg 42211) a bounded target
    /// too narrow to hold all of it, and a vector re-typed to another
    /// dimension count is Msg 42204 naming the source's count first.
    /// </summary>
    private SqlValue CoerceVector(SqlType target)
    {
        if (target is VectorSqlType targetVector)
        {
            return this.Type switch
            {
                VectorSqlType sourceVector when sourceVector.IsFloat16 != targetVector.IsFloat16 =>
                    throw SimulatedSqlException.VectorBaseTypeConversion(sourceVector.BaseTypeName, targetVector.BaseTypeName),
                VectorSqlType sourceVector => sourceVector.dimensions == targetVector.dimensions
                    ? FromVector(targetVector, this.AsVectorBytes)
                    : throw SimulatedSqlException.VectorDimensionsMismatch(sourceVector.dimensions, targetVector.dimensions, 1),
                _ when SqlType.IsCollatedString(this.Type) && !this.Type.IsLegacyLob => FromVector(targetVector, VectorSqlType.Parse(this.AsString, targetVector.dimensions, float16: targetVector.IsFloat16)),
                _ => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target),
            };
        }
        if (!SqlType.IsCollatedString(target) || target.IsLegacyLob)
            throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target);
        var text = VectorSqlType.Format(this.AsVectorBytes);
        var width = target switch
        {
            VarcharSqlType { length: > 0 } varchar => varchar.length,
            NVarcharSqlType { length: > 0 } nvarchar => nvarchar.length,
            CharSqlType fixedChar => fixedChar.length,
            NCharSqlType fixedNChar => fixedNChar.length,
            SystemNameSqlType => 128,
            _ => int.MaxValue,
        };
        return text.Length > width ? throw SimulatedSqlException.VectorTruncation() : FromString(target, text);
    }

    /// <summary>
    /// A json value's conversions: a character string reads as a document
    /// (<see cref="JsonDocumentText.Canonicalize"/>), as does a vector's text
    /// form; json writes its canonical text to a string, refusing (Msg 13639)
    /// a bounded target too narrow for all of it, and reads as a vector, an
    /// object refused as a vector (Msg 13670 state 20) before its text is read
    /// (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    private SqlValue CoerceJson(SqlType target)
    {
        if (target is JsonSqlType)
        {
            return this.Type switch
            {
                VectorSqlType => FromJson(JsonDocumentText.Canonicalize(VectorSqlType.Format(this.AsVectorBytes))),
                _ when SqlType.IsCollatedString(this.Type) && !this.Type.IsLegacyLob => FromJson(JsonDocumentText.Canonicalize(this.AsString)),
                _ => throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target),
            };
        }
        var text = this.AsString;
        if (target is VectorSqlType vector)
        {
            return text.StartsWith('{')
                ? throw SimulatedSqlException.VectorJsonInvalid("Key-Value Not Supported", 20)
                : FromVector(vector, VectorSqlType.Parse(text, vector.dimensions, mismatchState: 2, float16: vector.IsFloat16));
        }
        if (!SqlType.IsCollatedString(target) || target.IsLegacyLob)
            throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target);
        var width = target switch
        {
            VarcharSqlType { length: > 0 } varchar => varchar.length,
            NVarcharSqlType { length: > 0 } nvarchar => nvarchar.length,
            CharSqlType fixedChar => fixedChar.length,
            NCharSqlType fixedNChar => fixedNChar.length,
            SystemNameSqlType => 128,
            _ => int.MaxValue,
        };
        return text.Length > width ? throw SimulatedSqlException.JsonTargetTooSmall() : FromString(target, text);
    }

    /// <summary>
    /// The conversions a CLR user-defined type takes part in (probed
    /// 2026-09-28 against SQL Server 2025): a character string reaches it
    /// through the class's <c>Parse</c> and leaves it through its
    /// <c>ToString()</c>; <c>xml</c> is the class's XML serialization both
    /// ways; a binary string is its serialized bytes both ways,
    /// save that a <c>binary(n)</c> wider than the value is Msg 6207. A value
    /// the class reports <c>IsNull</c> for is SQL NULL. Everything else was
    /// refused while compiling.
    /// </summary>
    private SqlValue CoerceClrUdt(SqlType target)
    {
        // The type's code runs only while clr enabled is on; a compiled CAST
        // or CONVERT checked it already, an implicit conversion checks here.
        if (Parser.Expressions.Cast.RunsClrTypeCode(this.Type, target))
            ((target as ClrUdtSqlType) ?? (ClrUdtSqlType)this.Type).Udt.Assembly.Host.RequireClrEnabled();
        if (target is ClrUdtSqlType udtTarget)
        {
            if (this.Type is XmlSqlType)
                return udtTarget.Udt.FromXmlText(this.AsString);
            if (SqlType.IsCollatedString(this.Type))
                return udtTarget.Udt.ParseText(this.AsString);
            if (this.Type is VarbinarySqlType or BinarySqlType)
            {
                var bytes = this.AsBytes;
                return udtTarget.Udt.Deserialize(bytes) is System.Data.SqlTypes.INullable { IsNull: true }
                    ? Null(target)
                    : FromClrUdt(udtTarget, bytes);
            }
        }
        else if (this.Type is ClrUdtSqlType udtSource)
        {
            if (target is XmlSqlType)
                return FromXml(udtSource.Udt.ToXmlText(this));
            if (SqlType.IsCollatedString(target))
                return FromString(target, udtSource.Udt.ToText(this));
            if (target is VarbinarySqlType)
                return FromVarbinary((VarbinarySqlType)target, this.AsClrUdtBytes);
            if (target is BinarySqlType fixedTarget)
            {
                var bytes = this.AsClrUdtBytes;
                return fixedTarget.length > bytes.Length
                    ? throw SimulatedSqlException.ClrUdtToPaddedBinary($"{udtSource.Udt.Schema.Name}.{udtSource.Udt.Name}")
                    : FromBinary(fixedTarget, bytes);
            }
        }

        throw SimulatedSqlException.ExplicitConversionNotAllowed(this.Type, target);
    }
}
