using System.Buffers.Binary;
using System.Data.SqlTypes;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using SqlServerSimulator.Storage.Spatial;

namespace SqlServerSimulator.Storage;

/// <summary>
/// A type-tagged value for the storage layer.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="SqlValue"/> always carries its <see cref="Type"/>; NULL values
/// retain their type so that, e.g., <c>NULL</c> of <c>int</c> can be
/// distinguished from <c>NULL</c> of <c>varchar</c> when needed.
/// </para>
/// <para>
/// The payload is split into a 64-bit primitive field (covering all current
/// fixed-width primitive types) and a reference field (for variable-length
/// types added later such as <c>varchar</c> and <c>varbinary</c>). Each
/// <see cref="SqlType"/> documents which field it uses.
/// </para>
/// </remarks>
[DebuggerDisplay("{DebugDisplay(),nq}")]
internal readonly partial struct SqlValue : IEquatable<SqlValue>, IComparable<SqlValue>
{
    private readonly long primitive;
    private readonly object? reference;

    public readonly SqlType Type;

    public readonly bool IsNull;

    private SqlValue(SqlType type, long primitive, object? reference, bool isNull)
    {
        this.Type = type;
        this.primitive = primitive;
        this.reference = reference;
        this.IsNull = isNull;
    }

    /// <summary>NULL value of the given type.</summary>
    public static SqlValue Null(SqlType type) => new(type, 0, null, isNull: true);

    /// <summary>
    /// Returns a copy of this value re-tagged with a different
    /// <see cref="SqlType"/>. The new type must be wire-compatible with the
    /// current type (same primitive / reference shape) — used by
    /// <c>CollateExpression</c> to swap a string value's type to one carrying
    /// an explicit collation, where the underlying string reference is
    /// unchanged.
    /// </summary>
    internal SqlValue WithType(SqlType type) => new(type, this.primitive, this.reference, this.IsNull);

    /// <summary>
    /// Roughly how many bytes the value takes on its way to a client: a
    /// string's UTF-16 or a binary value's bytes, else eight. What a response
    /// gets ahead of its client is measured with it (see
    /// <see cref="SimulatedQueryResult.ClientBytes"/>).
    /// </summary>
    internal int ClientSizeEstimate => this.IsNull ? 1 : this.reference switch
    {
        string text => 2 + (text.Length * 2),
        byte[] bytes => 2 + bytes.Length,
        _ => 8,
    };

    /// <summary>
    /// <see cref="ClientSizeEstimate"/> with a character value's bytes as its
    /// column sends them: two per character in the <paramref name="national"/>
    /// family, one outside it. What a streamed result measures its window in
    /// (see <see cref="ResultStream"/>).
    /// </summary>
    internal int ClientWireEstimate(bool national) => this.IsNull ? 1 : this.reference switch
    {
        string text => 2 + (national ? text.Length * 2 : text.Length),
        byte[] bytes => 2 + bytes.Length,
        _ => 8,
    };

    /// <summary>Non-NULL <see cref="int"/> value.</summary>
    public static SqlValue FromInt32(int value) => new(SqlType.Int32, value, null, isNull: false);

    /// <summary>Non-NULL <see cref="long"/> (SQL <c>bigint</c>) value.</summary>
    public static SqlValue FromInt64(long value) => new(SqlType.BigInt, value, null, isNull: false);

    /// <summary>Non-NULL <see cref="short"/> (SQL <c>smallint</c>) value.</summary>
    public static SqlValue FromInt16(short value) => new(SqlType.SmallInt, value, null, isNull: false);

    /// <summary>Non-NULL <see cref="byte"/> (SQL <c>tinyint</c>) value.</summary>
    public static SqlValue FromByte(byte value) => new(SqlType.TinyInt, value, null, isNull: false);

    /// <summary>Non-NULL <see cref="bool"/> (SQL <c>bit</c>) value.</summary>
    public static SqlValue FromBoolean(bool value) => new(SqlType.Bit, value ? 1L : 0L, null, isNull: false);

    /// <summary>Non-NULL SQL <c>varchar</c> value (UTF-8 on disk, .NET string in memory). Type collation defaults to <see cref="Collation.Baseline"/> at <see cref="Coercibility.CoercibleDefault"/> — appropriate for literals, parameters, and CAST results.</summary>
    public static SqlValue FromVarchar(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(SqlType.Varchar, 0, value, isNull: false);
    }

    /// <summary>Non-NULL SQL <c>varchar</c> value tagged with an explicit type instance — preserves the column's pinned collation through row decode and per-column INSERT.</summary>
    public static SqlValue FromVarchar(VarcharSqlType type, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(type, 0, value, isNull: false);
    }

    /// <summary>Non-NULL SQL <c>nvarchar</c> value (UTF-16 LE on disk, .NET string in memory). Type collation defaults to <see cref="Collation.Baseline"/> at <see cref="Coercibility.CoercibleDefault"/>.</summary>
    public static SqlValue FromNVarchar(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(SqlType.NVarchar, 0, value, isNull: false);
    }

    /// <summary>Non-NULL SQL <c>nvarchar</c> value tagged with an explicit type instance — preserves the column's pinned collation through row decode and per-column INSERT.</summary>
    public static SqlValue FromNVarchar(NVarcharSqlType type, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(type, 0, value, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>xml</c> value (encoded identically to <c>nvarchar(MAX)</c>;
    /// identity preserved through <see cref="SqlType.Xml"/>).
    /// </summary>
    /// <remarks>
    /// A leading byte-order mark is dropped, which is what real SQL Server does
    /// whenever a string becomes <c>xml</c> — probe-confirmed across a literal
    /// INSERT, a parameter, <c>SqlBulkCopy</c> and an explicit CAST, and
    /// specific to <c>xml</c>: an <c>nvarchar</c> column keeps the mark. Every
    /// path that builds an xml value funnels through here, so the strip lives
    /// at the constructor rather than at each conversion site.
    /// </remarks>
    public static SqlValue FromXml(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(SqlType.Xml, 0, value is ['\uFEFF', ..] ? value[1..] : value, isNull: false);
    }

    /// <summary>
    /// Non-NULL <c>json</c> value from its canonical text, which the caller
    /// has already produced (<see cref="JsonDocumentText.Canonicalize"/>) or
    /// read back from storage.
    /// </summary>
    public static SqlValue FromJson(string canonical)
    {
        ArgumentNullException.ThrowIfNull(canonical);
        return new(SqlType.Json, 0, canonical, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>geography</c> value. Carries the parsed instance; the
    /// storage and wire bytes are SQL Server's spatial UDT serialization,
    /// produced on demand by <see cref="Spatial.SpatialBinaryCodec"/>.
    /// Identity preserved through <see cref="SqlType.Geography"/>.
    /// </summary>
    public static SqlValue FromGeography(SpatialGeometry value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(SqlType.Geography, 0, value, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>geometry</c> value. See <see cref="FromGeography"/> for
    /// the representation; identity is preserved through
    /// <see cref="SqlType.Geometry"/>.
    /// </summary>
    public static SqlValue FromGeometry(SpatialGeometry value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(SqlType.Geometry, 0, value, isNull: false);
    }

    /// <summary>Non-NULL spatial value of whichever type <paramref name="isGeography"/> selects.</summary>
    public static SqlValue FromSpatial(SpatialGeometry value, bool isGeography) =>
        isGeography ? FromGeography(value) : FromGeometry(value);

    /// <summary>
    /// Non-NULL spatial value holding a serialization the spatial library
    /// can't read — the single byte <c>0x00</c> a principal without
    /// <c>UNMASK</c> reads of a masked column, and what storing that value
    /// keeps. Its bytes reach storage, the wire, <c>DATALENGTH</c> and a
    /// binary cast unchanged; anything reading it as a shape raises the
    /// library's format failure, Msg 6522, as real's does (probed 2026-10-16
    /// against SQL Server 2025). The caller transfers ownership of the array.
    /// </summary>
    public static SqlValue FromUnreadableSpatial(SpatialSqlType type, byte[] serialization)
    {
        ArgumentNullException.ThrowIfNull(serialization);
        return new(type.IsGeography ? SqlType.Geography : SqlType.Geometry, 0, serialization, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>sql_variant</c> value wrapping <paramref name="inner"/>.
    /// The inner value carries its own base type, which the variant surfaces
    /// per row. Wrapping is idempotent — a variant never nests, so passing a
    /// variant returns it unchanged. A NULL variant is
    /// <see cref="Null(SqlType)"/> of <see cref="SqlType.SqlVariant"/>, not a
    /// wrapped NULL.
    /// </summary>
    public static SqlValue FromVariant(SqlValue inner) =>
        inner.Type is SqlVariantSqlType ? inner : new(SqlType.SqlVariant, 0, inner, isNull: false);

    /// <summary>
    /// A variant wrapping a decimal-family <paramref name="inner"/> whose
    /// base type is named <c>decimal</c> rather than <c>numeric</c> — the
    /// name a variant keeps from the expression that filled it (see
    /// <see cref="VariantBaseIsDecimal"/>).
    /// </summary>
    public static SqlValue FromVariantNamedDecimal(SqlValue inner) => new(SqlType.SqlVariant, 1, inner, isNull: false);

    /// <summary>
    /// Whether a variant holding a decimal-family value reports its base type
    /// as <c>decimal</c>: real stores the name its source carried — a
    /// <c>decimal</c> column or <c>CAST … AS decimal</c> keeps
    /// <c>decimal</c>, a literal or <c>numeric</c> source <c>numeric</c>
    /// (probed 2026-09-28 against SQL Server 2025). A variant whose source
    /// name isn't known reads <c>numeric</c>.
    /// </summary>
    public bool VariantBaseIsDecimal => this.primitive == 1;

    /// <summary>
    /// <paramref name="converted"/>, <paramref name="source"/> just converted
    /// to <c>sql_variant</c>, with the base type name the source expression
    /// carries: a decimal-family source that doesn't report <c>numeric</c>
    /// names <c>decimal</c>. Anything else passes through unchanged.
    /// </summary>
    public static SqlValue NameVariantBase(SqlValue source, SqlValue converted, bool sourceReportsNumeric) =>
        !sourceReportsNumeric && source is { IsNull: false, Type: DecimalSqlType } && converted is { IsNull: false, Type: SqlVariantSqlType }
            ? FromVariantNamedDecimal(converted.AsVariantInner)
            : converted;

    /// <summary>Non-NULL SQL <c>sysname</c> value (encoded identically to <c>nvarchar</c>; identity preserved across system catalogs).</summary>
    public static SqlValue FromSystemName(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(SqlType.SystemName, 0, value, isNull: false);
    }

    /// <summary>Non-NULL <c>sysname</c> value of <paramref name="type"/>'s collation and rank.</summary>
    public static SqlValue FromSystemName(SystemNameSqlType type, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(type, 0, value, isNull: false);
    }

    /// <summary>Non-NULL SQL <c>varbinary</c> value. The array is held by reference; callers shouldn't mutate it after construction.</summary>
    public static SqlValue FromVarbinary(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(SqlType.Varbinary, 0, value, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>varbinary</c> value carrying an explicit varbinary type
    /// (e.g. <see cref="SqlType.VarbinaryMax"/> for <c>varbinary(max)</c>
    /// producers such as <c>COMPRESS</c> / <c>DECOMPRESS</c>, whose payload can
    /// exceed the bounded 2-byte wire length prefix). The array is held by
    /// reference; callers shouldn't mutate it after construction.
    /// </summary>
    public static SqlValue FromVarbinary(VarbinarySqlType type, byte[] value)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(value);
        return new(type, 0, value, isNull: false);
    }

    /// <summary>Non-NULL ciphertext of an Always Encrypted column's type, held by reference as <see cref="FromVarbinary(byte[])"/> holds its own.</summary>
    public static SqlValue FromCiphertext(EncryptedSqlType type, byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(type, 0, value, isNull: false);
    }

    /// <summary>Non-NULL SQL deprecated <c>text</c> value of the server's default collation; same in-memory shape as <see cref="FromVarchar(string)"/>.</summary>
    public static SqlValue FromText(string value) => FromText(SqlType.Text, value);

    /// <summary>Non-NULL SQL deprecated <c>text</c> value of <paramref name="type"/>.</summary>
    public static SqlValue FromText(TextSqlType type, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(type, 0, value, isNull: false);
    }

    /// <summary>Non-NULL SQL deprecated <c>ntext</c> value of the server's default collation. Encoded as UTF-16 LE bytes.</summary>
    public static SqlValue FromNText(string value) => FromNText(SqlType.NText, value);

    /// <summary>Non-NULL SQL deprecated <c>ntext</c> value of <paramref name="type"/>.</summary>
    public static SqlValue FromNText(NTextSqlType type, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(type, 0, value, isNull: false);
    }

    /// <summary>Non-NULL SQL deprecated <c>image</c> value. Same caller-owns-the-bytes contract as <see cref="FromVarbinary(byte[])"/>.</summary>
    public static SqlValue FromImage(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(SqlType.Image, 0, value, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>char(N)</c> value. The .NET string is normalized so its
    /// storage-encoded form is exactly N bytes: shorter inputs are right-
    /// padded with U+0020 (ASCII space = 1 byte under both CP1252 and UTF-8),
    /// longer inputs are truncated at a rune boundary. Truncation is silent
    /// — matches SQL Server's <c>CAST</c> semantics. The INSERT/UPDATE
    /// pipeline raises Msg 2628 / 8152 before this method is reached when the
    /// source would lose data. The padding count is computed against the
    /// column's collation's <see cref="Collation.StorageEncoding"/>, so a
    /// UTF-8 collation with a 2-byte input into <c>char(5)</c> appends 3
    /// space chars (not 4).
    /// </summary>
    public static SqlValue FromChar(SqlType type, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return type is not CharSqlType c
            ? throw new ArgumentException($"{type} is not a char(N) type.", nameof(type))
            : new(type, 0, c.trimsTrailingSpaces
                ? TrimmedForPaddingOff(NormalizeFixedLengthStringToByteCount(value, c.length, c.Collation.StorageEncoding))
                : NormalizeFixedLengthStringToByteCount(value, c.length, c.Collation.StorageEncoding), isNull: false);
    }

    /// <summary>
    /// <paramref name="value"/> without its trailing spaces, down to one — what
    /// a column created under <c>SET ANSI_PADDING OFF</c> stores, so an empty
    /// string stays empty while a blank one keeps a single space (probed
    /// 2026-10-06 against SQL Server 2025).
    /// </summary>
    internal static string TrimmedForPaddingOff(string value)
    {
        var end = value.Length;
        while (end > 1 && value[end - 1] == ' ')
            end--;
        return end == value.Length ? value : value[..end];
    }

    /// <summary>The binary twin of <see cref="TrimmedForPaddingOff(string)"/>: trailing zero bytes, down to one.</summary>
    internal static byte[] TrimmedForPaddingOff(byte[] value)
    {
        var end = value.Length;
        while (end > 1 && value[end - 1] == 0)
            end--;
        return end == value.Length ? value : value[..end];
    }

    /// <summary>Non-NULL SQL <c>nchar(N)</c> value. Same padding/truncation rule as <see cref="FromChar"/>; declared length is in code units.</summary>
    public static SqlValue FromNChar(SqlType type, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return type is not NCharSqlType nc
            ? throw new ArgumentException($"{type} is not an nchar(N) type.", nameof(type))
            : new(type, 0, NormalizeFixedLengthString(value, nc.length), isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>binary(N)</c> value. Bytes are normalized to the
    /// declared length: shorter inputs are right-padded with <c>0x00</c>,
    /// longer inputs are truncated. The array is owned by the value;
    /// callers shouldn't mutate it after construction.
    /// </summary>
    public static SqlValue FromBinary(SqlType type, byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return type is not BinarySqlType b
            ? throw new ArgumentException($"{type} is not a binary(N) type.", nameof(type))
            : new(type, 0, b.trimsTrailingZeros ? TrimmedForPaddingOff(NormalizeFixedLengthBytes(value, b.length)) : NormalizeFixedLengthBytes(value, b.length), isNull: false);
    }

    /// <summary>
    /// A value of a fixed-length string or binary type carried at its own
    /// length rather than padded to the type's. Two producers make one: Dynamic
    /// Data Masking, as real sends a masked <c>char(6)</c> as <c>xxxx</c> and a
    /// masked <c>binary(4)</c> as the single byte <c>0x30</c> (probed
    /// 2026-09-27 against SQL Server 2025), and <c>CONVERT(binary(N), '', 2)</c>,
    /// whose zero bytes survive every coercion to the same <c>binary(N)</c>.
    /// A row that stores the value pads it: the fixed-length encoder writes
    /// into a cleared slot, and a masked <c>char</c> pads through
    /// <c>DataMasking.ForStorage</c>.
    /// </summary>
    internal static SqlValue UnpaddedFixedLength(SqlType type, object value) => new(type, 0, value, isNull: false);

    /// <summary>
    /// This value padded to its <c>binary(N)</c> type's width when it is
    /// shorter (<see cref="UnpaddedFixedLength"/>), else this value: what a
    /// scalar function's <c>RETURN</c>, a static cursor's worktable and a
    /// conversion out of a <c>sql_variant</c> make of the short value, which
    /// real pads in each (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal SqlValue PaddedToFixedLength() =>
        this.Type is BinarySqlType { IsFixedLength: true } binary && !this.IsNull && this.AsBytes.Length < binary.length
            ? FromBinary(binary, this.AsBytes)
            : this;

    /// <summary>
    /// Wraps the raw <see cref="long"/> counter of a <c>rowversion</c>
    /// value. Stored in the primitive slot — no <c>byte[]</c> allocation —
    /// so encode / decode / equality / compare run alloc-free in the hot
    /// path. Auto-generated values flow in through
    /// <see cref="Database.AllocateRowVersion"/>; the bytes form
    /// (big-endian, 8 bytes) materializes on demand via
    /// <see cref="AsBytes"/> for CAST to varbinary, the wire-typed
    /// accessor, and debug rendering.
    /// </summary>
    public static SqlValue FromRowVersion(long counter) =>
        new(SqlType.RowVersion, counter, reference: null, isNull: false);

    /// <summary>
    /// Returns the raw <see cref="long"/> counter behind a non-NULL
    /// <c>rowversion</c> value. Used by <see cref="RowVersionSqlType.Encode"/>
    /// to write the bytes big-endian without going through
    /// <see cref="AsBytes"/>'s on-demand allocation.
    /// </summary>
    internal long RowVersionCounter => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is not RowVersionSqlType
            ? throw new InvalidOperationException($"Value is {this.Type}, not rowversion.")
            : this.primitive;

    private static string NormalizeFixedLengthString(string value, int length) =>
        value.Length == length ? value
        : value.Length < length ? value.PadRight(length, ' ')
        : value[..length];

    /// <summary>
    /// Normalizes a <c>char(N)</c>-bound value so its
    /// <paramref name="encoding"/>-encoded form is exactly
    /// <paramref name="byteLength"/> bytes. Used by <see cref="FromChar"/>
    /// to honor per-collation storage encoding: CP1252 chars are
    /// single-byte so the result matches <see cref="NormalizeFixedLengthString"/>
    /// trivially, but UTF-8 chars can be 1-4 bytes each so padding must
    /// count bytes rather than chars (a 2-UTF-8-byte <c>é</c> in
    /// <c>char(5)</c> gets 3 trailing spaces, not 4). Truncation walks
    /// runes to avoid splitting a multi-byte sequence; the resulting
    /// rune-truncated string then gets space-padded to the target byte
    /// width when the prefix doesn't land exactly.
    /// </summary>
    private static string NormalizeFixedLengthStringToByteCount(string value, int byteLength, Encoding encoding)
    {
        var actualBytes = encoding.GetByteCount(value);
        if (actualBytes == byteLength) return value;
        if (actualBytes < byteLength)
            return value + new string(' ', byteLength - actualBytes);
        // Truncation: single-byte encodings can slice directly; multi-byte
        // encodings (UTF-8) must walk runes to avoid splitting mid-sequence.
        if (encoding.IsSingleByte) return value[..byteLength];
        var bytesUsed = 0;
        var charsUsed = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            var runeBytes = encoding.GetByteCount(rune.ToString());
            if (bytesUsed + runeBytes > byteLength) break;
            bytesUsed += runeBytes;
            charsUsed += rune.Utf16SequenceLength;
        }
        var pad = byteLength - bytesUsed;
        return pad > 0 ? value[..charsUsed] + new string(' ', pad) : value[..charsUsed];
    }

    private static byte[] NormalizeFixedLengthBytes(byte[] value, int length)
    {
        if (value.Length == length)
            return value;
        var buffer = new byte[length];
        Buffer.BlockCopy(value, 0, buffer, 0, Math.Min(value.Length, length));
        return buffer;
    }

    /// <summary>Non-NULL SQL <c>date</c> value.</summary>
    public static SqlValue FromDate(DateOnly value) => new(SqlType.Date, value.DayNumber, null, isNull: false);

    /// <summary>
    /// Non-NULL legacy SQL <c>datetime</c> value. Inputs are rounded half-up
    /// to the nearest 1/300-second tick; the result is range-checked against
    /// <c>[1753-01-01, 9999-12-31 23:59:59.997]</c>. Out-of-range raises
    /// Msg 242 (the conversion-overflow message SQL Server uses for both
    /// string parses and direct binding paths).
    /// </summary>
    public static SqlValue FromDateTime(DateTime value) => FromDateTime(value, source: null);

    /// <summary>
    /// <see cref="FromDateTime(DateTime)"/> for a value converted from
    /// <paramref name="source"/>, which Msg 242 names. A <c>datetime2</c>
    /// whose rounding alone carries it past the last day clamps to
    /// <c>9999-12-31 23:59:59.997</c> instead, as real does for that source
    /// only (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SqlValue FromDateTime(DateTime value, SqlType? source)
    {
        // Split into day count + time-of-day so the * 300 arithmetic doesn't
        // overflow long for late dates.
        var dayCount = (int)(value.Date - DateTimeSqlType.BaseDate).TotalDays;
        var timeUnits = DateTimeSqlType.UnitsFromTicks(value.TimeOfDay.Ticks);
        if (timeUnits == DateTimeSqlType.TicksPerDay)
        {
            // Half-up rounding pushed past midnight; carry into the next day.
            dayCount++;
            timeUnits = 0;
        }
        if (dayCount == DateTimeSqlType.MaxDayCount + 1 && timeUnits == 0 && source is DateTime2SqlType)
            return new(SqlType.DateTime, DateTimeSqlType.FromParts(DateTimeSqlType.MaxDayCount, DateTimeSqlType.TicksPerDay - 1).Ticks, null, isNull: false);
        if (dayCount is < DateTimeSqlType.MinDayCount or > DateTimeSqlType.MaxDayCount)
            throw SimulatedSqlException.OutOfRangeDateTimeConversion(SqlType.DateTime, source);

        return new(SqlType.DateTime, DateTimeSqlType.FromParts(dayCount, timeUnits).Ticks, null, isNull: false);
    }

    /// <summary>
    /// Non-NULL legacy <c>datetime</c> value built from already-canonical
    /// 100-ns ticks. Bypasses the rounding-and-range-check path; reserved for
    /// the storage-layer decoder, where the bytes were validated at encode
    /// time and the tick count is the source of truth.
    /// </summary>
    internal static SqlValue FromDateTimeUnchecked(DateTime canonical) =>
        new(SqlType.DateTime, canonical.Ticks, null, isNull: false);

    /// <summary>
    /// Non-NULL SQL <c>smalldatetime</c> value. Inputs are first quantized to
    /// legacy 1/300-second tick (matching SQL Server's internal pipeline),
    /// then rounded half-up to the nearest minute; midnight rollover carries
    /// into the next day. The result is range-checked against
    /// <c>[1900-01-01, 2079-06-06 23:59]</c> — out-of-range raises Msg 242
    /// (the same conversion-overflow message SQL Server uses for <c>datetime</c>,
    /// with the type name swapped).
    /// </summary>
    public static SqlValue FromSmallDateTime(DateTime value) => FromSmallDateTime(value, source: null);

    /// <summary>
    /// <see cref="FromSmallDateTime(DateTime)"/> for a value converted from
    /// <paramref name="source"/>, which Msg 242 names.
    /// </summary>
    internal static SqlValue FromSmallDateTime(DateTime value, SqlType? source)
    {
        var dayCount = (int)(value.Date - SmallDateTimeSqlType.BaseDate).TotalDays;
        // Quantize to legacy 1/300s tick first so the .999/.998 boundary
        // matches SQL Server: only ticks at or after the 30s mark roll to
        // the next minute.
        var legacyUnits = DateTimeSqlType.UnitsFromTicks(value.TimeOfDay.Ticks);
        if (legacyUnits == DateTimeSqlType.TicksPerDay)
        {
            dayCount++;
            legacyUnits = 0;
        }
        var quantizedTicks = DateTimeSqlType.TicksFromUnits(legacyUnits);
        // Half-up minute rounding on the quantized ticks. With 1/300s
        // granularity the smallest distance from the 30s boundary is one
        // tick, so adding TicksPerMinute/2 and integer-dividing produces
        // the documented "≥30s rolls up, <30s stays" behavior.
        var minutes = (quantizedTicks + (TimeSpan.TicksPerMinute / 2)) / TimeSpan.TicksPerMinute;
        if (minutes == SmallDateTimeSqlType.MinutesPerDay)
        {
            dayCount++;
            minutes = 0;
        }
        if (dayCount is < 0 or > SmallDateTimeSqlType.MaxDayCount)
            throw SimulatedSqlException.OutOfRangeDateTimeConversion(SqlType.SmallDateTime, source);

        var rounded = SmallDateTimeSqlType.BaseDate.AddDays(dayCount).AddMinutes(minutes);
        return new(SqlType.SmallDateTime, rounded.Ticks, null, isNull: false);
    }

    /// <summary>
    /// Non-NULL <c>smalldatetime</c> value built from already-canonical
    /// 100-ns ticks (must already be aligned to a minute boundary and within
    /// the smalldatetime range). Reserved for the storage-layer decoder.
    /// </summary>
    internal static SqlValue FromSmallDateTimeUnchecked(DateTime canonical) =>
        new(SqlType.SmallDateTime, canonical.Ticks, null, isNull: false);

    /// <summary>
    /// Non-NULL SQL <c>datetime2(N)</c> value. The supplied <paramref name="value"/>
    /// is rounded to the precision of <paramref name="type"/>: SQL Server's
    /// CAST/parameter-binding semantics round half-away-from-zero when more
    /// fractional precision is supplied than the destination can hold — except
    /// where rounding would pass <c>9999-12-31 23:59:59.9999999</c>, which
    /// truncates instead (probe-confirmed 2026-09-23 against SQL Server 2025:
    /// that value as <c>datetime2(0)</c> is <c>23:59:59</c>).
    /// </summary>
    public static SqlValue FromDateTime2(SqlType type, DateTime value)
    {
        if (type is not DateTime2SqlType dt2)
            throw new ArgumentException($"{type} is not a datetime2 type.", nameof(type));
        return new(type, RoundBelowMax(value.Ticks, dt2.ticksPerUnit, 0), null, isNull: false);
    }

    /// <summary>
    /// Rounds <paramref name="ticks"/> half-up to a multiple of
    /// <paramref name="unit"/>, truncating instead when the rounded instant —
    /// shifted back by <paramref name="offsetTicks"/>, for a
    /// <c>datetimeoffset</c>'s UTC side — would pass the last representable
    /// tick.
    /// </summary>
    private static long RoundBelowMax(long ticks, long unit, long offsetTicks)
    {
        if (unit == 1)
            return ticks;
        var rounded = (ticks + (unit / 2)) / unit * unit;
        var max = DateTime.MaxValue.Ticks;
        return rounded > max || rounded - offsetTicks > max ? ticks / unit * unit : rounded;
    }

    /// <summary>
    /// Non-NULL SQL <c>time(N)</c> value. <paramref name="value"/> must fall
    /// within <c>[00:00:00, 24:00:00)</c>; SQL Server rejects negative or
    /// over-24-hour <c>TimeSpan</c>s on its <c>time</c> column. The supplied
    /// value is rounded to the precision of <paramref name="type"/> using
    /// the same half-away-from-zero rule as <see cref="FromDateTime2"/>.
    /// </summary>
    public static SqlValue FromTime(SqlType type, TimeSpan value)
    {
        if (type is not TimeSqlType tt)
            throw new ArgumentException($"{type} is not a time type.", nameof(type));
        if (value.Ticks is < 0 or >= TimeSpan.TicksPerDay)
            throw new ArgumentOutOfRangeException(nameof(value), $"time value must be within [00:00:00, 24:00:00); got {value}.");
        var unit = tt.ticksPerUnit;
        var rounded = unit == 1 ? value.Ticks : (value.Ticks + (unit / 2)) / unit * unit;
        // Half-up rounding can push a value at the day boundary (e.g. 23:59:59.9999999
        // at precision 6) into the next day; clamp to the in-range maximum.
        if (rounded >= TimeSpan.TicksPerDay)
            rounded = TimeSpan.TicksPerDay - unit;
        return new(type, rounded, null, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>datetimeoffset(N)</c> value. The supplied
    /// <paramref name="value"/> is rounded to the precision of
    /// <paramref name="type"/> using the same half-away-from-zero rule as
    /// <see cref="FromDateTime2"/>; the offset is preserved unchanged.
    /// </summary>
    /// <remarks>
    /// The boxed <see cref="DateTimeOffset"/> lives in the reference slot
    /// (mirroring the pattern used for <c>varchar</c>/<c>varbinary</c>); the
    /// primitive slot stores the post-rounding UTC ticks. Equality and
    /// ordering compare by UTC instant only — the offset round-trips on the
    /// value but is intentionally not part of identity, matching SQL Server's
    /// <c>datetimeoffset</c> comparison rule.
    /// </remarks>
    public static SqlValue FromDateTimeOffset(SqlType type, DateTimeOffset value)
    {
        if (type is not DateTimeOffsetSqlType dto)
            throw new ArgumentException($"{type} is not a datetimeoffset type.", nameof(type));
        var unit = dto.ticksPerUnit;
        if (unit != 1)
        {
            // Round the local-instant ticks (DateTimeOffset.Ticks) so that the
            // wall-clock representation rounds half-away-from-zero, matching
            // SQL Server. Reconstructing with the same offset preserves the
            // user-visible time-zone label. Rounding that would carry either
            // the local or the UTC instant past the maximum truncates instead
            // (probe-confirmed 2026-09-23).
            value = new DateTimeOffset(RoundBelowMax(value.Ticks, unit, value.Offset.Ticks), value.Offset);
        }
        return new(type, value.UtcTicks, value, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>uniqueidentifier</c> value. The 16-byte payload is
    /// boxed into the reference slot (mirroring the <see cref="DateTimeOffset"/>
    /// pattern); equality and ordering route through
    /// <see cref="SqlGuid"/> to honor SQL Server's quirky uniqueidentifier
    /// sort order rather than .NET's natural <see cref="Guid.CompareTo(Guid)"/>.
    /// </summary>
    public static SqlValue FromGuid(Guid value) => new(SqlType.UniqueIdentifier, 0, value, isNull: false);

    /// <summary>
    /// Non-NULL SQL <c>hierarchyid</c> value built from the segment-array path
    /// form. The path is encoded into its canonical OrdPath byte form (the
    /// simulator's in-memory representation for <c>hierarchyid</c>, matching what
    /// a real server stores / compares / sends) and stored in the reference slot;
    /// equality and ordering are unsigned bytewise, which equals depth-first tree
    /// order. Raises <see cref="NotSupportedException"/> if a label falls outside
    /// the modeled OrdPath tier range.
    /// </summary>
    public static SqlValue FromHierarchyId(long[][] path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return new(SqlType.HierarchyId, 0, HierarchyIdOrdPath.Encode(path), isNull: false);
    }

    /// <summary>
    /// Non-NULL value of a CLR user-defined type, as its serialized bytes. The
    /// array is held by reference; callers shouldn't mutate it after
    /// construction.
    /// </summary>
    public static SqlValue FromClrUdt(ClrUdtSqlType type, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new(type, 0, bytes, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>hierarchyid</c> value from raw OrdPath bytes, stored
    /// verbatim (no validation or re-encoding) — the passthrough path for BACPAC
    /// import, the ADO.NET byte-parameter path, and <c>CAST(varbinary AS
    /// hierarchyid)</c>, which real doesn't validate either. Lets a value in
    /// an unmodeled tier still round-trip through storage even though
    /// <see cref="AsHierarchyId"/> / <c>ToString()</c> can't decode it. The caller
    /// transfers ownership of the array.
    /// </summary>
    public static SqlValue FromHierarchyIdBytes(byte[] ordPathBytes)
    {
        ArgumentNullException.ThrowIfNull(ordPathBytes);
        return new(SqlType.HierarchyId, 0, ordPathBytes, isNull: false);
    }

    /// <summary>
    /// Non-NULL SQL <c>decimal(p, s)</c> value. The <see cref="Decimal38"/>
    /// payload is held as <see cref="Decimal"/> says; <paramref name="type"/> carries
    /// the precision and scale identity, and the payload is restated at that
    /// declared scale — SQL Server's value carries exactly the declared number
    /// of fractional digits, so <c>CAST(1 AS numeric(10, 2))</c> is
    /// <c>1.00</c> rather than <c>1</c>, which is what a surface writing the
    /// raw number (the JSON builders, <c>CAST … AS varchar</c>) has to see.
    /// Precision remains the caller's to validate (use
    /// <see cref="CoerceTo(SqlType)"/> for the rounding-and-overflow path).
    /// </summary>
    public static SqlValue FromDecimal(SqlType type, Decimal38 value)
    {
        if (type is not DecimalSqlType declared)
            throw new ArgumentException($"{type} is not a decimal type.", nameof(type));
        if (value.Scale == declared.scale)
            return Decimal(type, value);

        // Restating at the declared scale rounds half away from zero when it
        // narrows and pads zeros when it widens; only a value whose digits
        // then leave numeric's own 38 has nowhere to go.
        return Decimal38.TryRescale(value, Decimal38.MaxPrecision, declared.scale, out var scaled)
            ? Decimal(type, scaled)
            : throw SimulatedSqlException.ArithmeticOverflowToNumeric();
    }

    /// <summary>
    /// A decimal value already at its type's scale. A magnitude that fits a
    /// <see cref="long"/> — every <c>decimal(18, s)</c> and most wider ones —
    /// is held signed in the primitive slot with no reference, and only a
    /// wider one is boxed: decoding a decimal column boxed one per value read,
    /// a twentieth of a report battery's allocated bytes. The form is settled
    /// by the value alone, and every value of one type shares its scale, so
    /// two equal values of a type always share a form, which is what lets
    /// equality, hashing and ordering compare the primitive slot directly.
    /// </summary>
    private static SqlValue Decimal(SqlType type, in Decimal38 value) =>
        value.Magnitude <= long.MaxValue
            ? new(type, value.IsNegative ? -(long)(ulong)value.Magnitude : (long)(ulong)value.Magnitude, null, isNull: false)
            : new(type, 0, value, isNull: false);

    /// <summary>
    /// Non-NULL SQL <c>decimal(p, s)</c> value from a .NET
    /// <see cref="decimal"/> — the parameter-binding and client-supplied-value
    /// convenience form. Every .NET <see cref="decimal"/> is inside
    /// <see cref="Decimal38"/>'s range, so the crossing is lossless.
    /// </summary>
    public static SqlValue FromDecimal(SqlType type, decimal value) =>
        FromDecimal(type, Decimal38.FromDotNetDecimal(value));

    /// <summary>
    /// Non-NULL SQL <c>money</c> / <c>smallmoney</c> value. The input is
    /// rounded half-away-from-zero to scale 4 and stored as a scaled int64
    /// (smallmoney is range-checked here too, since it shares this
    /// representation with money). A magnitude past the target's range raises
    /// the exact-numeric source's own error, which is what a conversion out of
    /// a <c>decimal</c> reports; a conversion whose source family reports
    /// something else settles that at its own call site.
    /// </summary>
    public static SqlValue FromMoney(SqlType type, Decimal38 value) =>
        TryFromMoney(type, value, out var money)
            ? money
            : throw SimulatedSqlException.ArithmeticOverflowToTarget(type.ToString()!, state: 4);

    /// <summary>
    /// <see cref="FromMoney(SqlType, Decimal38)"/> for a value an arithmetic
    /// operator or a math function computed: one past the type's range is
    /// real's Msg 8115 at state 2 against the expression — <c>$922337203685477
    /// + $1</c>, <c>ABS</c> of money's minimum, a <c>SUM</c> that outgrows it
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    public static SqlValue FromMoneyComputation(SqlType type, Decimal38 value) =>
        TryFromMoney(type, value, out var money)
            ? money
            : throw SimulatedSqlException.ArithmeticOverflow(type.ToString()!);

    private static bool TryFromMoney(SqlType type, Decimal38 value, out SqlValue money)
    {
        if (type != SqlType.Money && type != SqlType.SmallMoney)
            throw new ArgumentException($"{type} is not a money type.", nameof(type));
        money = default;
        if (!Decimal38.TryRescale(value, Decimal38.MaxPrecision, MoneySqlType.Scale, out var scaled)
            || scaled.Magnitude > (scaled.IsNegative ? (UInt128)long.MaxValue + 1 : long.MaxValue))
        {
            return false;
        }

        var units = scaled.IsNegative ? unchecked(-(long)scaled.Magnitude) : (long)scaled.Magnitude;
        if (type == SqlType.SmallMoney && units is < int.MinValue or > int.MaxValue)
            return false;
        money = new(type, units, null, isNull: false);
        return true;
    }

    /// <summary>Non-NULL SQL <c>money</c> / <c>smallmoney</c> value from a .NET <see cref="decimal"/>.</summary>
    public static SqlValue FromMoney(SqlType type, decimal value) =>
        FromMoney(type, Decimal38.FromDotNetDecimal(value));

    /// <summary>
    /// Internal constructor for the storage-layer decoder: the on-disk
    /// scaled int has already been validated at encode time, so range checks
    /// don't apply.
    /// </summary>
    internal static SqlValue FromMoneyScaledUnits(SqlType type, long units) =>
        new(type, units, null, isNull: false);

    /// <summary>Non-NULL SQL <c>float</c> value. The 8-byte payload lives in the primitive slot via <see cref="BitConverter.DoubleToInt64Bits"/>.</summary>
    public static SqlValue FromDouble(double value) => new(SqlType.Float, BitConverter.DoubleToInt64Bits(value), null, isNull: false);

    /// <summary>Non-NULL SQL <c>real</c> value. The 4-byte payload lives in the primitive slot via <see cref="BitConverter.SingleToInt32Bits"/>.</summary>
    public static SqlValue FromSingle(float value) => new(SqlType.Real, BitConverter.SingleToInt32Bits(value), null, isNull: false);

    /// <summary>
    /// Constructs a string-typed value of the given SQL type, preserving the
    /// target type's pinned collation and coercibility. Used by string
    /// functions (UPPER, LEFT, etc.) that preserve their input's string
    /// subtype and by the cross-string-family coercion path.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="type"/> is not a string type.</exception>
    public static SqlValue FromString(SqlType type, string value) =>
        type is VarcharSqlType v ? FromVarchar(v, value)
        : type is NVarcharSqlType n ? FromNVarchar(n, value)
        : type is SystemNameSqlType systemName ? FromSystemName(systemName, value)
        : type is TextSqlType text ? FromText(text, value)
        : type is NTextSqlType ntext ? FromNText(ntext, value)
        : type == SqlType.Xml ? FromXml(value)
        : type is JsonSqlType ? FromJson(JsonDocumentText.Canonicalize(value))
        : type is SpatialSqlType spatial ? FromSpatial(SpatialWktReader.Read(value, SpatialGeometry.DefaultSridFor(spatial.IsGeography), spatial.IsGeography), spatial.IsGeography)
        : type is CharSqlType ? FromChar(type, value)
        : type is NCharSqlType ? FromNChar(type, value)
        : throw new ArgumentException($"{type} is not a string type.", nameof(type));

    /// <summary>Implicit lift from <see cref="int"/>; convenient in test code.</summary>
    public static implicit operator SqlValue(int value)
    {
        return FromInt32(value);
    }

    private T As<T>(SqlType expected, Func<long, T> project) => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type != expected
            ? throw new InvalidOperationException($"Value is {this.Type}, not {expected}.")
            : project(this.primitive);

    /// <summary>Returns the value as <see cref="int"/>. Throws if NULL or wrong type.</summary>
    public int AsInt32 => this.As(SqlType.Int32, p => (int)p);

    /// <summary>Returns the value as <see cref="long"/>. Throws if NULL or wrong type.</summary>
    public long AsInt64 => this.As(SqlType.BigInt, p => p);

    /// <summary>Returns the value as <see cref="short"/>. Throws if NULL or wrong type.</summary>
    public short AsInt16 => this.As(SqlType.SmallInt, p => (short)p);

    /// <summary>Returns the value as <see cref="byte"/>. Throws if NULL or wrong type.</summary>
    public byte AsByte => this.As(SqlType.TinyInt, p => (byte)p);

    /// <summary>Returns the value as <see cref="bool"/>. Throws if NULL or wrong type.</summary>
    public bool AsBoolean => this.As(SqlType.Bit, p => p != 0);

    /// <summary>Returns the value as <see cref="string"/>. Throws if NULL or if not a string-typed value.</summary>
    public string AsString => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is SpatialSqlType
            // A spatial value's string form is its WKT, Z and M included —
            // what real returns from CAST(… AS nvarchar(max)) and ToString().
            ? SpatialWktWriter.Write(this.AsSpatial, includeZM: true)
            : this.Type.Category != SqlTypeCategory.String && this.Type is not JsonSqlType
                ? throw new InvalidOperationException($"Value is {this.Type}, not a string type.")
                : (string)this.reference!;

    /// <summary>Returns the parsed spatial instance. Throws if NULL or not a <c>geography</c> / <c>geometry</c> value.</summary>
    /// <remarks>An unreadable serialization (<see cref="FromUnreadableSpatial"/>) raises Msg 6522 here, which is where every shape-reading path meets it.</remarks>
    public SpatialGeometry AsSpatial => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.reference as SpatialGeometry ?? (this.Type is SpatialSqlType spatial
            ? throw SimulatedSqlException.SpatialPayloadInvalid(spatial.IsGeography)
            : throw new InvalidOperationException($"Value is {this.Type}, not a spatial type."));

    /// <summary>
    /// A spatial value's UDT serialization — the bytes storage, the wire,
    /// <c>DATALENGTH</c> and a binary cast read: an unreadable one's own,
    /// else the parsed instance's encoding. Throws if NULL or not spatial.
    /// </summary>
    public byte[] SpatialBytes => this.reference is byte[] serialization && this.Type is SpatialSqlType
        ? serialization
        : this.AsSpatial.Encoded(((SpatialSqlType)this.Type).IsGeography);

    /// <summary>Returns the value as <see cref="byte"/><c>[]</c>. Throws if NULL or not a binary/varbinary/image/rowversion value. For rowversion, allocates a fresh 8-byte big-endian buffer on each call (the in-memory rep is the raw <see cref="long"/> counter); the row-encoding hot path goes through <see cref="RowVersionSqlType.Encode"/> instead, which writes the bytes directly into the row buffer.</summary>
    public byte[] AsBytes => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is RowVersionSqlType
            ? RowVersionToBytes(this.primitive)
            : this.Type is not (VarbinarySqlType or BinarySqlType or ImageSqlType or EncryptedSqlType)
                ? throw new InvalidOperationException($"Value is {this.Type}, not varbinary, binary, image, or rowversion.")
                : (byte[])this.reference!;

    private static byte[] RowVersionToBytes(long counter)
    {
        var bytes = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(bytes, counter);
        return bytes;
    }

    /// <summary>Returns the value as <see cref="DateOnly"/>. Throws if NULL or wrong type.</summary>
    public DateOnly AsDate => this.As(SqlType.Date, p => DateOnly.FromDayNumber((int)p));

    /// <summary>Returns the value as <see cref="DateTime"/>. Throws if NULL or not a legacy datetime value.</summary>
    public DateTime AsDateTime => this.As(SqlType.DateTime, p => new DateTime(p));

    /// <summary>Returns the value as <see cref="DateTime"/>. Throws if NULL or not a smalldatetime value.</summary>
    public DateTime AsSmallDateTime => this.As(SqlType.SmallDateTime, p => new DateTime(p));

    /// <summary>Returns the value as <see cref="DateTime"/>. Throws if NULL or not a datetime2 value.</summary>
    public DateTime AsDateTime2 => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is not DateTime2SqlType
            ? throw new InvalidOperationException($"Value is {this.Type}, not a datetime2 type.")
            : new DateTime(this.primitive);

    /// <summary>Returns the value as <see cref="TimeSpan"/>. Throws if NULL or not a time value.</summary>
    public TimeSpan AsTime => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is not TimeSqlType
            ? throw new InvalidOperationException($"Value is {this.Type}, not a time type.")
            : new TimeSpan(this.primitive);

    /// <summary>Returns the value as <see cref="Guid"/>. Throws if NULL or not a uniqueidentifier value.</summary>
    public Guid AsGuid => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type != SqlType.UniqueIdentifier
            ? throw new InvalidOperationException($"Value is {this.Type}, not uniqueidentifier.")
            : (Guid)this.reference!;

    /// <summary>Returns the inner value carried by a non-NULL <c>sql_variant</c>. Throws if NULL or not a sql_variant value.</summary>
    public SqlValue AsVariantInner => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is not SqlVariantSqlType
            ? throw new InvalidOperationException($"Value is {this.Type}, not sql_variant.")
            : (SqlValue)this.reference!;

    /// <summary>
    /// Non-NULL <c>vector(n)</c> value from its storage bytes (see
    /// <see cref="VectorSqlType"/>), which the caller must not mutate.
    /// </summary>
    public static SqlValue FromVector(VectorSqlType type, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new(type, 0, bytes, isNull: false);
    }

    /// <summary>Returns the storage bytes backing a vector value (zero-copy). Throws if NULL or not a vector value.</summary>
    public byte[] AsVectorBytes => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is not VectorSqlType
            ? throw new InvalidOperationException($"Value is {this.Type}, not vector.")
            : (byte[])this.reference!;

    /// <summary>
    /// Returns the hierarchyid path decoded to segment-array form. Throws if
    /// NULL or not a hierarchyid value, and raises real's Msg 6522 (24000) when
    /// the stored bytes aren't a canonical OrdPath encoding — a CAST from
    /// binary stores them unchecked, so decoding is where real notices.
    /// </summary>
    public long[][] AsHierarchyId => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type != SqlType.HierarchyId
            ? throw new InvalidOperationException($"Value is {this.Type}, not hierarchyid.")
            : HierarchyIdOrdPath.DecodeCanonical((byte[])this.reference!);

    /// <summary>A CLR user-defined type's serialized bytes.</summary>
    public byte[] AsClrUdtBytes => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is not ClrUdtSqlType
            ? throw new InvalidOperationException($"Value is {this.Type}, not a CLR user-defined type.")
            : (byte[])this.reference!;

    /// <summary>Returns the raw canonical OrdPath bytes backing a hierarchyid value (zero-copy). Throws if NULL or not a hierarchyid value.</summary>
    public byte[] AsHierarchyIdBytes => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type != SqlType.HierarchyId
            ? throw new InvalidOperationException($"Value is {this.Type}, not hierarchyid.")
            : (byte[])this.reference!;

    /// <summary>
    /// Returns the exact value of a <c>decimal</c> / <c>numeric</c>, all 38
    /// digits of it — the internal accessor every computation site reads.
    /// Throws if NULL or not a decimal-typed value.
    /// </summary>
    public Decimal38 AsDecimal38 => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is not DecimalSqlType declared
            ? throw new InvalidOperationException($"Value is {this.Type}, not a decimal type.")
            : this.reference is null
            ? Decimal38.FromParts(this.primitive < 0 ? (ulong)-this.primitive : (ulong)this.primitive, this.primitive < 0, declared.scale)
            : (Decimal38)this.reference;

    /// <summary>
    /// Returns the value as a .NET <see cref="decimal"/> — the client-boundary
    /// accessor, shedding trailing fractional zeros where that is what it takes
    /// to fit, exactly as SqlClient's own reader does. Throws if NULL, not a
    /// decimal-typed value, or wider than a .NET <see cref="decimal"/> holds.
    /// </summary>
    /// <remarks>
    /// SqlClient answers a minority of non-fitting values with
    /// <c>SqlTypeException("Invalid numeric precision/scale.")</c> instead of
    /// <see cref="OverflowException"/>, from an internal precision-scale check
    /// whose trigger is value-dependent in a way black-box probing couldn't
    /// pin. The one exception is raised uniformly here.
    /// </remarks>
    public decimal AsDecimal => Decimal38.TryToDotNetDecimal(this.AsDecimal38, out var result)
        ? result
        : throw new OverflowException("Conversion overflows.");

    /// <summary>
    /// Returns the money/smallmoney value carrying money's fixed scale of 4 —
    /// the scaled integer alone would drop trailing zeros the real value keeps
    /// (<c>CAST(1 AS money)</c> is <c>1.0000</c>), which shows wherever the raw
    /// number reaches a surface.
    /// </summary>
    public Decimal38 AsMoneyDecimal38
    {
        get
        {
            var units = this.AsMoneyScaledUnits;
            var magnitude = units < 0 ? (UInt128)(ulong)-units : (UInt128)(ulong)units;
            return Decimal38.FromParts(magnitude, units < 0, MoneySqlType.Scale);
        }
    }

    /// <summary>
    /// Returns the money/smallmoney value as a .NET <see cref="decimal"/> at
    /// money's fixed scale of 4. Money's whole range fits, so this crossing
    /// never sheds or raises.
    /// </summary>
    public decimal AsMoney => Decimal38.TryToDotNetDecimal(this.AsMoneyDecimal38, out var result)
        ? result
        : throw new OverflowException("Conversion overflows.");

    /// <summary>Returns the raw scaled-int64 representation of a money/smallmoney value (storage-layer use only).</summary>
    internal long AsMoneyScaledUnits => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type != SqlType.Money && this.Type != SqlType.SmallMoney
            ? throw new InvalidOperationException($"Value is {this.Type}, not a money type.")
            : this.primitive;

    /// <summary>Returns the value as <see cref="double"/>. Throws if NULL or not a float value.</summary>
    public double AsDouble => this.As(SqlType.Float, BitConverter.Int64BitsToDouble);

    /// <summary>
    /// Whether this is an infinity or a NaN, which no <c>float</c> or
    /// <c>real</c> holds: only a client can send one, and real refuses it.
    /// </summary>
    public bool IsNotFinite => !this.IsNull
        && (this.Type == SqlType.Float ? !double.IsFinite(this.AsDouble)
            : this.Type == SqlType.Real ? !float.IsFinite(this.AsSingle)
            : this.Type is SqlVariantSqlType && this.AsVariantInner.IsNotFinite);

    /// <summary>Returns the value as <see cref="float"/>. Throws if NULL or not a real value.</summary>
    public float AsSingle => this.As(SqlType.Real, p => BitConverter.Int32BitsToSingle((int)p));

    /// <summary>Returns the value as <see cref="DateTimeOffset"/>. Throws if NULL or not a datetimeoffset value.</summary>
    public DateTimeOffset AsDateTimeOffset => this.IsNull
        ? throw new InvalidOperationException("Value is NULL.")
        : this.Type is not DateTimeOffsetSqlType
            ? throw new InvalidOperationException($"Value is {this.Type}, not a datetimeoffset type.")
            : (DateTimeOffset)this.reference!;

    /// <summary>
    /// Returns the .NET object representation of this value, or <c>null</c> for SQL NULL.
    /// Used by the data reader at the public-API boundary to expose values via
    /// <see cref="object"/>-typed accessors.
    /// </summary>
    internal object? ToObject() => this.IsNull ? null : this.Type switch
    {
        var t when t == SqlType.Int32 => this.AsInt32,
        var t when t == SqlType.BigInt => this.AsInt64,
        var t when t == SqlType.SmallInt => this.AsInt16,
        var t when t == SqlType.TinyInt => this.AsByte,
        var t when t == SqlType.Bit => this.AsBoolean,
        // SqlClient can't deserialize an unreadable spatial serialization
        // (a masked value's 0x00), and its accessors raise this (probed
        // 2026-10-16 against SQL Server 2025 with SqlClient 7.0).
        SpatialSqlType when this.reference is byte[] => throw new FormatException("One of the identified items was in an invalid format."),
        { Category: SqlTypeCategory.String } => this.AsString,
        VarbinarySqlType or BinarySqlType or ImageSqlType or RowVersionSqlType => this.AsBytes,
        // SqlClient surfaces a date column as DateTime at midnight (Kind=Unspecified)
        // when read via the untyped accessors. EF's DateOnly mapping reads
        // through GetDateTime and converts on its own.
        var t when t == SqlType.Date => this.AsDate.ToDateTime(TimeOnly.MinValue),
        var t when t == SqlType.DateTime => DateTimeSqlType.RoundToClientMilliseconds(this.AsDateTime),
        var t when t == SqlType.SmallDateTime => this.AsSmallDateTime,
        DateTime2SqlType => this.AsDateTime2,
        // SqlClient surfaces a time column as TimeSpan via the untyped
        // accessors. EF's TimeOnly mapping reads through GetFieldValue<TimeOnly>().
        TimeSqlType => this.AsTime,
        DateTimeOffsetSqlType => this.AsDateTimeOffset,
        var t when t == SqlType.UniqueIdentifier => this.AsGuid,
        // hierarchyid surfaces as its raw OrdPath bytes via untyped accessors —
        // the same buffer a real server stores and sends over the UDT wire.
        var t when t == SqlType.HierarchyId => this.AsHierarchyIdBytes,
        // A CLR user-defined type surfaces as its serialized bytes: the class
        // lives in the simulator's own load context, where a caller can't
        // reach it.
        ClrUdtSqlType => this.AsClrUdtBytes,
        DecimalSqlType => this.AsDecimal,
        var t when t == SqlType.Float => this.AsDouble,
        var t when t == SqlType.Real => this.AsSingle,
        var t when t == SqlType.Money || t == SqlType.SmallMoney => this.AsMoney,
        // sql_variant surfaces the inner value's CLR object per row, so an
        // untyped reader accessor hands back bool / int / string / … matching
        // the per-cell base type (the DacFx (bool)reader[…] unbox path).
        SqlVariantSqlType => this.AsVariantInner.ToObject(),
        // A vector surfaces as its text form — what real sends a client that
        // doesn't negotiate SQL Server 2025's vector support.
        VectorSqlType => VectorSqlType.Format(this.AsVectorBytes),
        // So does a json value, for the same reason.
        JsonSqlType => (string)this.reference!,
        _ => throw new NotSupportedException($"No object representation for {this.Type}."),
    };

    /// <summary>
    /// Value equality as SQL Server's identity sees it — what a <c>GROUP BY</c>
    /// key, a join's hash key and a seek's probe compare by. A NULL equals any
    /// other, whatever type each came with: a <c>CASE</c> hands on the untyped
    /// one of an arm written <c>NULL</c> beside another arm's.
    /// </summary>
    /// <remarks>
    /// Two non-NULL values of one type that carry no reference — the integers,
    /// <c>bit</c>, the date-time family, the approximate and money types and
    /// an inline decimal — are equal exactly when their primitives are, which
    /// the type-test chain below reaches only after a dozen tests, once per
    /// probe of every grouping and join key.
    /// </remarks>
    public bool Equals(SqlValue other) =>
        this.reference is null && other.reference is null && ReferenceEquals(this.Type, other.Type) && !this.IsNull && !other.IsNull
            ? this.IdentityPrimitive == other.IdentityPrimitive
            : EqualsSlow(other);

    private bool EqualsSlow(SqlValue other) =>
        this.IsNull || other.IsNull ? this.IsNull && other.IsNull
        : (this.Type == other.Type || IsLengthOnlyBinaryVariance(this.Type, other.Type))
            && (this.Type is SqlVariantSqlType
                ? SqlVariantOrdering.Compare(this.AsVariantInner, other.AsVariantInner) == 0
                : IsStringTypeRef(this.Type)
                ? this.Type.Collation!.Equals(TrimTrailing((string)this.reference!), TrimTrailing((string)other.reference!))
                : this.Type is DateTimeOffsetSqlType
                    ? this.primitive == other.primitive
                    : this.Type == SqlType.UniqueIdentifier
                        ? (Guid)this.reference! == (Guid)other.reference!
                        : this.Type is DecimalSqlType
                            ? (this.reference is null || other.reference is null
                                ? this.reference is null && other.reference is null && this.primitive == other.primitive
                                : (Decimal38)this.reference == (Decimal38)other.reference)
                            : this.Type == SqlType.HierarchyId
                                ? ((byte[])this.reference!).AsSpan().SequenceEqual((byte[])other.reference!)
                                : IsBinaryString(this.Type)
                                    ? WithoutTrailingZeros(this.AsBytes).SequenceEqual(WithoutTrailingZeros(other.AsBytes))
                                    : this.IdentityPrimitive == other.IdentityPrimitive && ReferenceContentEquals(this.reference, other.reference));

    /// <summary>
    /// True for the binary strings whose comparison zero-pads the shorter
    /// operand — <c>0x0102 = 0x010200</c>, and <c>DISTINCT</c> keeps one of
    /// them (probed 2026-09-24 against SQL Server 2025) — which is comparing
    /// them with their trailing zero bytes set aside.
    /// </summary>
    private static bool IsBinaryString(SqlType type) => type is VarbinarySqlType or BinarySqlType or ImageSqlType;

    private static ReadOnlySpan<byte> WithoutTrailingZeros(byte[] bytes) => bytes.AsSpan().TrimEnd((byte)0);

    /// <summary>
    /// The <see cref="primitive"/> payload with IEEE 754 negative zero folded
    /// onto positive zero, so the sign of zero doesn't split identity.
    /// <c>float</c> / <c>real</c> keep the sign of zero as a stored value —
    /// real renders <c>-CAST(0 AS real)</c> as <c>-0</c> — but compare equal to
    /// positive zero everywhere identity is asked: <c>WHERE f = 0</c> matches
    /// both, <c>DISTINCT</c> / <c>GROUP BY</c> / <c>UNION</c> collapse them to
    /// one row (reporting whichever arrived first), and a unique index calls
    /// them duplicates. Only the zero pattern is folded, so NaN — unreachable
    /// through SQL Server's own arithmetic, which raises instead — keeps the
    /// reflexive bitwise identity that IEEE equality would deny it.
    /// </summary>
    private long IdentityPrimitive =>
        this.Type.Category == SqlTypeCategory.Approximate
            && this.primitive == (this.Type == SqlType.Float ? long.MinValue : int.MinValue)
            ? 0
            : this.primitive;

    /// <summary>
    /// Object equality that respects content for <c>byte[]</c> (varbinary) and
    /// delegates to <see cref="object.Equals(object?, object?)"/> otherwise.
    /// String references take a separate, collation-aware path in
    /// <see cref="Equals(SqlValue)"/> and don't reach this helper.
    /// </summary>
    private static bool ReferenceContentEquals(object? a, object? b) => (a, b) switch
    {
        (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
        _ => Equals(a, b),
    };

    /// <summary>
    /// True for the string-family types that participate in SQL Server's
    /// collation-aware comparison (case folding + ANSI trailing-space padding).
    /// Used to gate the per-string equality / hash / compare paths. The
    /// category check covers <c>varchar</c>, <c>nvarchar</c>, <c>sysname</c>,
    /// and the fixed-length cousins <c>char(N)</c>, <c>nchar(N)</c> — all
    /// share the same in-memory string representation.
    /// </summary>
    private static bool IsStringTypeRef(SqlType t) => t.Category == SqlTypeCategory.String;

    /// <summary>
    /// True when two types are both binary strings, differing at most in
    /// declared length or fixedness (<c>varbinary(N)</c> vs <c>binary(M)</c>).
    /// Binary equality / ordering compares the byte spans regardless of
    /// declared length, so the type-identity guards in <see cref="Equals(SqlValue)"/> /
    /// <see cref="CompareTo(SqlValue)"/> admit these pairs — needed since two
    /// binary literals now carry their exact value width (<c>0x01</c> →
    /// <c>varbinary(1)</c>, <c>0x0100</c> → <c>varbinary(2)</c>) and
    /// <c>varbinary</c> coercion doesn't pin the target length.
    /// </summary>
    private static bool IsLengthOnlyBinaryVariance(SqlType a, SqlType b) =>
        a is VarbinarySqlType or BinarySqlType && b is VarbinarySqlType or BinarySqlType;

    /// <summary>
    /// Strips trailing ASCII spaces, modeling SQL Server's ANSI padding for
    /// <c>=</c>/<c>&lt;&gt;</c>/<c>ORDER BY</c> on varchar/nvarchar — only
    /// space (U+0020) is trimmed; other whitespace is significant.
    /// </summary>
    private static string TrimTrailing(string s) => s.TrimEnd(' ');

    /// <summary>An <see cref="OrderHead"/> that says nothing of its value.</summary>
    internal const long NoOrderHead = long.MinValue;

    /// <summary>
    /// A number that orders this value against another of its type wherever the
    /// two numbers differ, so that a search among many values compares whole
    /// only those it leaves tied; <see cref="NoOrderHead"/> ties with any.
    /// <paramref name="collation"/> is the type's, for text.
    /// </summary>
    internal long OrderHead(Collation? collation)
    {
        if (this.IsNull)
            return NoOrderHead;
        switch (this.Type.Category)
        {
            case SqlTypeCategory.Integer or SqlTypeCategory.DateTime or SqlTypeCategory.Money:
                return this.primitive;
            case SqlTypeCategory.Decimal:
                return this.reference is null ? this.primitive : NoOrderHead;
            case SqlTypeCategory.String:
                return collation is null ? NoOrderHead : collation.OrderHead(this.ComparedText);
            case SqlTypeCategory.Approximate:
                // A float's bits order as its magnitude does, sign apart.
                var bits = BitConverter.DoubleToInt64Bits(this.Type == SqlType.Float ? this.AsDouble : this.AsSingle);
                return bits >= 0 ? bits : long.MinValue - bits;
            case SqlTypeCategory.UniqueIdentifier:
                // The last six bytes weigh first, and then the two before them.
                Span<byte> guid = stackalloc byte[16];
                _ = this.AsGuid.TryWriteBytes(guid);
                return (long)((((ulong)BinaryPrimitives.ReadUInt32BigEndian(guid[10..]) << 32) | ((uint)BinaryPrimitives.ReadUInt16BigEndian(guid[14..]) << 16) | BinaryPrimitives.ReadUInt16BigEndian(guid[8..])) ^ (1UL << 63));
            default:
                return NoOrderHead;
        }
    }

    /// <summary>The text as <see cref="CompareTo"/> gives it to the collation.</summary>
    internal string ComparedText => TrimTrailing((string)this.reference!);

    /// <summary>
    /// Orders two non-NULL same-typed values. NULL handling is the caller's
    /// responsibility (SQL's NULL-comparison semantics differ from .NET's
    /// IComparable convention, so we throw here rather than pick a side).
    /// </summary>
    /// <remarks>
    /// Dispatches on <see cref="SqlType.Category"/> so the hot path is a
    /// jump-table-friendly switch rather than the linear type-test chain it
    /// replaced. The single-arm collapse for Integer / DateTime / Money relies
    /// on the invariant that each type in those categories stores its ordered
    /// value directly in <see cref="primitive"/> — Bit's 0/1 sorts as long the
    /// same way <see cref="bool.CompareTo(bool)"/> does, all DateTime variants
    /// already used <see cref="primitive"/>, and Money/SmallMoney hold scaled
    /// integers there. Approximate is the only category that can't unify
    /// (the IEEE 754 bit pattern in <see cref="primitive"/> isn't monotonic
    /// across the sign bit and mishandles NaN), so it splits Float vs Real.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Either operand is NULL.</exception>
    /// <exception cref="NotSupportedException">The operands' types differ, or comparison for that type isn't implemented yet.</exception>
    public int CompareTo(SqlValue other) =>
        this.IsNull || other.IsNull
            ? throw new InvalidOperationException("CompareTo on NULL is undefined; check IsNull before calling.")
            : this.Type != other.Type && !IsLengthOnlyBinaryVariance(this.Type, other.Type)
            ? throw new NotSupportedException($"Cross-type comparison isn't implemented: {this.Type} vs {other.Type}.")
            : this.Type.Category switch
            {
                SqlTypeCategory.Integer or SqlTypeCategory.DateTime or SqlTypeCategory.Money
                    => this.primitive.CompareTo(other.primitive),
                // One type shares one scale, so two inline values order by
                // their scaled integers (see Decimal).
                SqlTypeCategory.Decimal => this.reference is null && other.reference is null
                    ? this.primitive.CompareTo(other.primitive)
                    : this.AsDecimal38.CompareTo(other.AsDecimal38),
                SqlTypeCategory.Approximate => this.Type == SqlType.Float
                    ? this.AsDouble.CompareTo(other.AsDouble)
                    : this.AsSingle.CompareTo(other.AsSingle),
                SqlTypeCategory.String => this.Type.Collation!.Compare(
                    TrimTrailing((string)this.reference!),
                    TrimTrailing((string)other.reference!)),
                SqlTypeCategory.UniqueIdentifier => new SqlGuid(this.AsGuid).CompareTo(new SqlGuid(other.AsGuid)),
                SqlTypeCategory.Other => this.Type switch
                {
                    VarbinarySqlType or BinarySqlType or ImageSqlType => WithoutTrailingZeros(this.AsBytes).SequenceCompareTo(WithoutTrailingZeros(other.AsBytes)),
                    // An index's order alone, which no query sees.
                    EncryptedSqlType => this.AsBytes.AsSpan().SequenceCompareTo(other.AsBytes),
                    RowVersionSqlType => this.primitive.CompareTo(other.primitive),
                    // OrdPath's defining property: unsigned bytewise order equals
                    // depth-first tree order, so hierarchyid comparison is a memcmp.
                    HierarchyIdSqlType => this.AsHierarchyIdBytes.AsSpan().SequenceCompareTo(other.AsHierarchyIdBytes),
                    // A byte-ordered CLR type's serialization sorts as its
                    // values do, which is what the flag promises; an unordered
                    // one never reaches here, its comparisons refused at
                    // compile time.
                    ClrUdtSqlType => this.AsClrUdtBytes.AsSpan().SequenceCompareTo(other.AsClrUdtBytes),
                    // sql_variant orders by datatype-family rank, then value
                    // within the family (probe-confirmed; see SqlVariantOrdering).
                    SqlVariantSqlType => SqlVariantOrdering.Compare(this.AsVariantInner, other.AsVariantInner),
                    _ => throw new NotSupportedException($"Comparison for {this.Type} isn't implemented yet."),
                },
                _ => throw new NotSupportedException($"Comparison for {this.Type} isn't implemented yet."),
            };

    /// <summary>
    /// How a sort orders this value against one it ties with under the string
    /// collation — zero except for the <c>Pref</c> collations' <c>varchar</c>
    /// data (see <see cref="Collation.PreferenceCompare"/>). Applied only once
    /// every sort key ties.
    /// </summary>
    internal int PreferenceCompareTo(SqlValue other) =>
        this.IsNull || other.IsNull || this.Type != other.Type || this.Type.Category != SqlTypeCategory.String
            ? 0
            : this.Type.Collation!.PreferenceCompare((string)this.reference!, (string)other.reference!);

    /// <summary>
    /// Stricter than <see cref="Equals(SqlValue)"/>: true when the two values
    /// would <em>render</em> identically, not merely compare equal. Case,
    /// trailing spaces, a decimal's declared scale and a
    /// <c>datetimeoffset</c>'s written offset are all part of identity here
    /// and none of them is part of equality.
    /// </summary>
    /// <remarks>
    /// Consumed by the parallel grouped accumulation's <c>MIN</c> / <c>MAX</c>
    /// merge: a tie between two values that compare equal is only mergeable
    /// when the serial scan could not have told them apart, since a serial scan
    /// keeps the first-encountered of a tie and a merge has no scan order to
    /// consult. An answer of <see langword="false"/> costs a serial re-run,
    /// never a wrong result, so the conservative direction is to under-claim.
    /// </remarks>
    internal bool IsIdenticalTo(SqlValue other) =>
        this.Type == other.Type
        && this.IsNull == other.IsNull
        && (this.IsNull
            || (this.primitive == other.primitive && ReferenceRendersEqual(this.reference, other.reference)));

    private static bool ReferenceRendersEqual(object? a, object? b) => (a, b) switch
    {
        (null, null) => true,
        (string x, string y) => string.Equals(x, y, StringComparison.Ordinal),
        (Decimal38 x, Decimal38 y) => x == y && x.Scale == y.Scale,
        (DateTimeOffset x, DateTimeOffset y) => x.EqualsExact(y),
        (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
        _ => Equals(a, b),
    };

    public override bool Equals(object? obj) => obj is SqlValue other && this.Equals(other);

    public override int GetHashCode()
    {
        // Fast path for a non-NULL value whose whole identity is (type,
        // primitive) — every integer, bit, date/time and approximate type, and
        // a decimal narrow enough to sit inline (see Decimal). Equality for
        // those ends at the same pair, and a value with a null reference can
        // never be equal to one carrying a reference (equal values share a
        // type, and a type's storage shape is fixed — a decimal's by its
        // value, which equal values share), so the split is consistent. The general path below runs three rounds of the
        // combiner plus a type-test chain, once per row wherever a join, a
        // GROUP BY or a seek keys on the value.
        if (this.IsNull)
            return 0;
        if (this.reference is null && this.Type is not SqlVariantSqlType)
            return HashCode.Combine(this.Type, this.IdentityPrimitive);

        // A binary string hashes by its bytes alone, trailing zeros set aside,
        // since equality ignores both those and the declared length.
        if (IsBinaryString(this.Type))
        {
            var binaryHash = new HashCode();
            binaryHash.AddBytes(WithoutTrailingZeros(this.AsBytes));
            return binaryHash.ToHashCode();
        }

        var hash = new HashCode();
        hash.Add(this.Type);
        if (this.Type is SqlVariantSqlType)
        {
            // Identity is the family-canonical inner value, agreeing with the
            // family-rank equality (int 5 / bigint 5 / decimal 5.00 hash alike).
            hash.Add(SqlVariantOrdering.InnerHashCode(this.AsVariantInner));
        }
        else if (IsStringTypeRef(this.Type))
        {
            // Trailing spaces and case folding are part of equality, so the
            // hash must agree.
            hash.Add(this.Type.Collation!.GetHashCode(TrimTrailing((string)this.reference!)));
        }
        else if (this.Type is DateTimeOffsetSqlType)
        {
            // Equality is by UTC instant; the offset isn't part of identity.
            hash.Add(this.primitive);
        }
        else if (this.Type == SqlType.UniqueIdentifier)
        {
            // Identity is the Guid value alone; the unused primitive slot is zero.
            hash.Add((Guid)this.reference!);
        }
        else if (this.Type is DecimalSqlType)
        {
            // A value too wide to sit inline (see Decimal), keyed on the
            // canonical form, so a declared scale's trailing zeros don't split
            // the hash the way they don't split equality.
            hash.Add((Decimal38)this.reference!);
        }
        else if (this.Type == SqlType.HierarchyId)
        {
            // Equal paths encode to identical OrdPath bytes, so hashing the
            // bytes agrees with the bytewise equality above.
            hash.AddBytes((byte[])this.reference!);
        }
        else if (this.reference is byte[] bytes)
        {
            hash.Add(this.primitive);
            hash.AddBytes(bytes);
        }
        else
        {
            hash.Add(this.IdentityPrimitive);
            hash.Add(this.reference);
        }
        return hash.ToHashCode();
    }

    /// <summary>
    /// Diagnostic-only string rendering, surfaced via
    /// <see cref="DebuggerDisplayAttribute"/>. NOT user-visible — production
    /// paths produce purpose-built formats (CAST-to-varchar, error-message
    /// rendering, key-violation rendering) instead. Internal so callers in
    /// the same project (e.g. <see cref="Parser.Expressions.Value.DebugDisplay"/>)
    /// can compose it; not for use across assemblies.
    /// </summary>
    internal string DebugDisplay() => this.IsNull ? $"NULL ({this.Type})" : $"{this.AsCurrentType()} ({this.Type})";

    private string AsCurrentType() => this.Type switch
    {
        _ when this.Type == SqlType.Int32 => this.AsInt32.ToString(CultureInfo.InvariantCulture),
        _ when this.Type == SqlType.BigInt => this.AsInt64.ToString(CultureInfo.InvariantCulture),
        _ when this.Type == SqlType.SmallInt => this.AsInt16.ToString(CultureInfo.InvariantCulture),
        _ when this.Type == SqlType.TinyInt => this.AsByte.ToString(CultureInfo.InvariantCulture),
        _ when this.Type == SqlType.Bit => this.AsBoolean ? "1" : "0",
        { Category: SqlTypeCategory.String } => $"'{this.AsString}'",
        VarbinarySqlType or BinarySqlType or ImageSqlType or RowVersionSqlType => $"0x{Convert.ToHexString(this.AsBytes)}",
        _ when this.Type == SqlType.Date => $"'{this.AsDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}'",
        _ when this.Type == SqlType.DateTime => $"'{this.AsDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}'",
        _ when this.Type == SqlType.SmallDateTime => $"'{this.AsSmallDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}'",
        DateTime2SqlType dt2 => $"'{this.AsDateTime2.ToString(DateTime2Format(dt2.precision), CultureInfo.InvariantCulture)}'",
        TimeSqlType tt => $"'{FormatTime(this.AsTime, tt.precision)}'",
        DateTimeOffsetSqlType dto => $"'{FormatDateTimeOffset(this.AsDateTimeOffset, dto.precision)}'",
        _ when this.Type == SqlType.UniqueIdentifier => $"'{this.AsGuid:D}'",
        _ when this.Type == SqlType.HierarchyId => $"'{HierarchyIdSqlType.PathToString(this.AsHierarchyId)}'",
        DecimalSqlType => this.AsDecimal38.ToString(),
        // G15 / G7 rather than the style 0 every user-visible surface takes:
        // a debugger wants the value, and style 0's six significant digits
        // would hide the difference between two floats that are not equal.
        _ when this.Type == SqlType.Float => this.AsDouble.ToString("G15", CultureInfo.InvariantCulture),
        _ when this.Type == SqlType.Real => this.AsSingle.ToString("G7", CultureInfo.InvariantCulture),
        _ when this.Type == SqlType.Money || this.Type == SqlType.SmallMoney => this.AsMoneyDecimal38.ToString(),
        SqlVariantSqlType => this.AsVariantInner.AsCurrentType(),
        VectorSqlType => $"'{VectorSqlType.Format(this.AsVectorBytes)}'",
        ClrUdtSqlType => $"0x{Convert.ToHexString(this.AsClrUdtBytes)}",
        JsonSqlType => $"'{this.reference}'",
        _ => "?",
    };
}
