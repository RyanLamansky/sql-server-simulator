using System.Buffers.Binary;
using System.Text;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Network;

/// <summary>
/// The framing-independent half of the TDS client-value codec: the low-level
/// numeric / temporal primitives, the PLP reader, and the two self-describing
/// value forms — the <c>sql_variant</c> body (MS-TDS §2.2.5.5.3) and the CLR-UDT
/// value — whose bytes carry their own type and so decode the same regardless of
/// whether they arrive as an RPC parameter (<see cref="TdsRpcRequest"/>) or as a
/// column inside a bulk-load / table-valued-parameter row
/// (<see cref="TdsColumnDecoder"/>). Both surfaces call in here so the shared
/// logic lives once; each keeps only its own outer framing (RPC reads a
/// TYPE_INFO-plus-single-value per parameter and yields a <c>DbType</c> carrier;
/// the column decoder reads COLMETADATA once then many rows and yields a
/// <see cref="SqlValue"/>).
/// </summary>
internal static class TdsWireValue
{
    public static readonly DateTime Epoch1900 = new(1900, 1, 1);

    /// <summary>Reads the 5-byte collation structure, returning the encoding of a <c>varchar</c> value under it.</summary>
    public static Encoding ReadCollationEncoding(TdsValueReader reader) =>
        TdsCollationCodec.EncodingFor(reader.ReadUInt32(), reader.ReadByte());

    /// <summary>
    /// Reads one <c>vector</c> value: a 2-byte length, <c>0xFFFF</c> for NULL,
    /// then the vector's own binary form.
    /// </summary>
    public static SqlValue ReadVector(TdsValueReader reader, int maxLength, bool float16)
    {
        var length = reader.ReadUInt16();
        if (length == 0xFFFF)
            return SqlValue.Null(VectorSqlType.Get(Math.Max(1, (maxLength - VectorSqlType.HeaderLength) / (float16 ? 2 : 4)), float16));
        var bytes = reader.ReadBytes(length).ToArray();
        return SqlValue.FromVector(VectorSqlType.Get(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)), float16), bytes);
    }

    /// <summary>
    /// Reads a PLP value: a uint64 total length (all-ones = NULL, all-ones-minus-one
    /// = unknown length) followed by length-prefixed chunks terminated by a
    /// zero-length chunk. Chunks are accumulated regardless of the declared total.
    /// </summary>
    public static byte[]? ReadPlp(TdsValueReader reader)
    {
        var total = reader.ReadUInt64();
        if (total == 0xFFFFFFFFFFFFFFFF)
            return null;

        using var accumulated = new MemoryStream();
        while (true)
        {
            var chunkLength = reader.ReadUInt32();
            if (chunkLength == 0)
                break;

            accumulated.Write(reader.ReadBytes((int)chunkLength));
        }

        return accumulated.ToArray();
    }

    public static byte TimeValueBytes(byte scale) =>
        scale > 7
            ? throw new InvalidDataException($"Time scale {scale} exceeds the maximum of 7.")
            : scale <= 2 ? (byte)3 : scale <= 4 ? (byte)4 : (byte)5;

    public static long ScaledUnitsToTicks(long units, byte scale)
    {
        var factor = 1L;
        for (var i = scale; i < 7; i++)
            factor *= 10;

        return units * factor;
    }

    public static long AssembleLittleEndian(ReadOnlySpan<byte> bytes)
    {
        var value = 0L;
        for (var i = 0; i < bytes.Length; i++)
            value |= (long)bytes[i] << (8 * i);

        return value;
    }

    public static int ReadThreeByteInt(ReadOnlySpan<byte> bytes) =>
        bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);

    private static int MagnitudeBytes(byte precision) => precision <= 9 ? 4 : precision <= 19 ? 8 : precision <= 28 ? 12 : 16;

    /// <summary>
    /// Builds the <see cref="SqlValue"/> for a CLR-UDT value from its type name
    /// and PLP bytes: OrdPath bytes for <c>hierarchyid</c> (stored verbatim), the
    /// MS spatial binary for <c>geography</c> / <c>geometry</c> (decoded to WKT).
    /// Another name is a type of a registered assembly, found as
    /// <paramref name="connection"/>'s principal finds one, its bytes the
    /// value's own; one that names no such type raises Msg 8064, and bytes the
    /// type can't read, or the spatial decoder can't model, Msg 8023 — both
    /// probe-confirmed against SQL Server 2025, <paramref name="ordinal"/>, 0
    /// for a column of a row, and <paramref name="parameterName"/> naming the
    /// parameter.
    /// </summary>
    public static SqlValue BuildUdtValue((string Database, string Schema, string Type) name, SimulatedDbConnection connection, int ordinal, string parameterName, byte[]? bytes)
    {
        var typeName = name.Type;
        if (typeName.Equals("hierarchyid", StringComparison.OrdinalIgnoreCase))
            return bytes is null ? SqlValue.Null(SqlType.HierarchyId) : SqlValue.FromHierarchyIdBytes(bytes);

        var isGeography = typeName.Equals("geography", StringComparison.OrdinalIgnoreCase);
        if (isGeography || typeName.Equals("geometry", StringComparison.OrdinalIgnoreCase))
        {
            SqlType type = isGeography ? SqlType.Geography : SqlType.Geometry;
            if (bytes is null)
                return SqlValue.Null(type);
            var instance = Storage.Spatial.SpatialBinaryCodec.TryDecode(bytes, isGeography)
                ?? throw SimulatedSqlException.RpcInvalidUdtInstance(ordinal, parameterName, typeName);
            return SqlValue.FromSpatial(instance, isGeography);
        }

        var database = name.Database.Length == 0 ? connection.CurrentDatabase
            : connection.Simulation.Databases.TryGetValue(name.Database, out var named) ? named : null;
        foreach (var schemaName in database is null ? [] : name.Schema.Length != 0 ? [name.Schema] : new[] { connection.Security.EffectiveDefaultSchemaName(database), Database.DefaultSchemaName })
        {
            if (database!.Schemas.TryGetValue(schemaName, out var schema)
                && schema.AliasTypes.TryGetValue(typeName, out var alias)
                && alias.UnderlyingType is ClrUdtSqlType type)
            {
                if (bytes is null)
                    return SqlValue.Null(type);
                try
                {
                    if (ordinal != 0 && connection.Simulation.ClrEnabled && type.Udt.Deserialize(bytes) is System.Data.SqlTypes.INullable { IsNull: true })
                        return SqlValue.Null(type);
                }
                catch (SimulatedSqlException)
                {
                    throw SimulatedSqlException.RpcInvalidUdtInstance(ordinal, parameterName, type.Udt.Name, state: 1);
                }
                return SqlValue.FromClrUdt(type, bytes);
            }
        }
        throw SimulatedSqlException.RpcClrTypeDoesNotExist(ordinal, name.Database.Length == 0 ? connection.CurrentDatabase.Name : name.Database, name.Schema, typeName);
    }

    /// <summary>
    /// Reads the MS-TDS §2.2.5.5.3 <c>sql_variant</c> body of
    /// <paramref name="length"/> bytes — base-type token, property-byte count,
    /// per-family property bytes, then the raw inner value in all the rest —
    /// into the matching inner <see cref="SqlValue"/>. The base-type tokens and
    /// property layouts mirror <c>TdsTypeCodec.BuildVariantBody</c> exactly. One
    /// holding no value of its base type is a <see cref="FormatException"/>, for
    /// the caller that knows its place to report.
    /// </summary>
    public static SqlValue ReadVariantBody(TdsValueReader reader, uint length)
    {
        var baseType = reader.ReadByte();
        var propBytes = reader.ReadByte();
        var valueBytes = checked((int)length) - 2 - propBytes;
        if (valueBytes < 0)
            throw new InvalidDataException($"A sql_variant value of {length} bytes can't hold {propBytes} bytes of properties.");
#pragma warning disable SSS005 // Grouped by variant base-type family (fixed-length / temporal / decimal / string / binary), not numeric order.
        return baseType switch
        {
            0x30 => SqlValue.FromByte(reader.ReadByte()),
            0x32 => SqlValue.FromBoolean(reader.ReadByte() != 0),
            0x34 => SqlValue.FromInt16(BinaryPrimitives.ReadInt16LittleEndian(reader.ReadBytes(2))),
            0x38 => SqlValue.FromInt32(BinaryPrimitives.ReadInt32LittleEndian(reader.ReadBytes(4))),
            0x7F => SqlValue.FromInt64(BinaryPrimitives.ReadInt64LittleEndian(reader.ReadBytes(8))),
            0x3B => SqlValue.FromSingle(BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(reader.ReadBytes(4)))),
            0x3E => SqlValue.FromDouble(BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(reader.ReadBytes(8)))),
            0x7A => SqlValue.FromMoney(SqlType.SmallMoney, BinaryPrimitives.ReadInt32LittleEndian(reader.ReadBytes(4)) / 10000m),
            0x3C => ReadVariantMoney(reader),
            0x24 => SqlValue.FromGuid(new Guid(reader.ReadBytes(16))),
            0x28 => SqlValue.FromDate(DateOnly.FromDayNumber(ReadThreeByteInt(reader.ReadBytes(3)))),
            0x3A => ReadVariantSmallDateTime(reader),
            0x3D => ReadVariantDateTime(reader),
            0x6A or 0x6C => ReadVariantDecimal(reader, propBytes, valueBytes),
            0x29 => ReadVariantTime(reader),
            0x2A => ReadVariantDateTime2(reader),
            0x2B => ReadVariantDateTimeOffset(reader),
            // The blank-padded half of each pair carries its own token, and real
            // reports it back as its own base type (`SQL_VARIANT_PROPERTY` says
            // char / nchar / binary, not the varying spelling), so the token
            // picks the declared type rather than collapsing to the varying one.
            0xA7 or 0xAF => ReadVariantAnsiString(reader, propBytes, valueBytes, fixedWidth: baseType == 0xAF),
            0xE7 or 0xEF => ReadVariantNationalString(reader, propBytes, valueBytes, fixedWidth: baseType == 0xEF),
            0xA5 or 0xAD => ReadVariantBinary(reader, propBytes, valueBytes, fixedWidth: baseType == 0xAD),
            _ => throw new NotSupportedException($"The network listener does not accept sql_variant values with base type token 0x{baseType:X2}."),
        };
#pragma warning restore SSS005
    }

    private static SqlValue ReadVariantMoney(TdsValueReader reader)
    {
        var payload = reader.ReadBytes(8);
        var high = BinaryPrimitives.ReadInt32LittleEndian(payload);
        var low = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
        return SqlValue.FromMoney(SqlType.Money, (((long)high << 32) | low) / 10000m);
    }

    private static SqlValue ReadVariantSmallDateTime(TdsValueReader reader)
    {
        var payload = reader.ReadBytes(4);
        var days = BinaryPrimitives.ReadUInt16LittleEndian(payload);
        var minutes = BinaryPrimitives.ReadUInt16LittleEndian(payload[2..]);
        return SqlValue.FromSmallDateTime(Epoch1900.AddDays(days).AddMinutes(minutes));
    }

    private static SqlValue ReadVariantDateTime(TdsValueReader reader)
    {
        var payload = reader.ReadBytes(8);
        var days = BinaryPrimitives.ReadInt32LittleEndian(payload);
        var thirds = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
        return SqlValue.FromDateTime(DateTimeSqlType.FromParts(days, thirds));
    }

    // Its magnitude is as wide as the precision needs from a SqlDataRecord, and
    // 16 bytes whatever it is from a parameter.
    private static SqlValue ReadVariantDecimal(TdsValueReader reader, byte propBytes, int valueBytes)
    {
        var precision = reader.ReadByte();
        var scale = reader.ReadByte();
        for (var i = 2; i < propBytes; i++)
            _ = reader.ReadByte();
        var type = SqlType.GetDecimal(precision, scale);
        var isNegative = reader.ReadByte() != 1;
        var magnitude = reader.ReadBytes(valueBytes - 1);
        Span<byte> assembled = stackalloc byte[16];
        assembled.Clear();
        magnitude[..Math.Min(magnitude.Length, 16)].CopyTo(assembled);
        return SqlValue.FromDecimal(type, Decimal38.FromParts(BinaryPrimitives.ReadUInt128LittleEndian(assembled), isNegative, scale));
    }

    private static SqlValue ReadVariantTime(TdsValueReader reader)
    {
        var scale = reader.ReadByte();
        var ticks = ScaledUnitsToTicks(AssembleLittleEndian(reader.ReadBytes(TimeValueBytes(scale))), scale);
        return ticks < TimeSpan.TicksPerDay
            ? SqlValue.FromTime(SqlType.GetTime(scale), TimeSpan.FromTicks(ticks))
            : throw new FormatException("The time of a sql_variant lies past the end of its day.");
    }

    private static SqlValue ReadVariantDateTime2(TdsValueReader reader)
    {
        var scale = reader.ReadByte();
        var timeBytes = TimeValueBytes(scale);
        var payload = reader.ReadBytes(timeBytes + 3);
        var ticks = ScaledUnitsToTicks(AssembleLittleEndian(payload[..timeBytes]), scale);
        var days = ReadThreeByteInt(payload[timeBytes..]);
        return SqlValue.FromDateTime2(SqlType.GetDateTime2(scale), DateOnly.FromDayNumber(days).ToDateTime(TimeOnly.MinValue).AddTicks(ticks));
    }

    private static SqlValue ReadVariantDateTimeOffset(TdsValueReader reader)
    {
        var scale = reader.ReadByte();
        var timeBytes = TimeValueBytes(scale);
        var payload = reader.ReadBytes(timeBytes + 5);
        var ticks = ScaledUnitsToTicks(AssembleLittleEndian(payload[..timeBytes]), scale);
        var days = ReadThreeByteInt(payload[timeBytes..(timeBytes + 3)]);
        var offsetMinutes = BinaryPrimitives.ReadInt16LittleEndian(payload[(timeBytes + 3)..]);
        var offset = TimeSpan.FromMinutes(offsetMinutes);
        var utcTicks = DateOnly.FromDayNumber(days).ToDateTime(TimeOnly.MinValue).Ticks + ticks;
        return SqlValue.FromDateTimeOffset(SqlType.GetDateTimeOffset(scale), new DateTimeOffset(utcTicks + offset.Ticks, offset));
    }

    // A string of a SqlDataRecord goes out in its client's own culture, which
    // real refuses where that is the invariant one or one with no locale id
    // (probed 2026-12-28 against SQL Server 2025).
    private static Encoding ReadVariantCollation(TdsValueReader reader)
    {
        const uint LcidBits = 0xFFFFF;
        var info = reader.ReadUInt32();
        return (info & LcidBits) is 0x7F or 0x1000
            ? throw SimulatedSqlException.InvalidTdsCollation()
            : TdsCollationCodec.EncodingFor(info, reader.ReadByte());
    }

    private static SqlValue ReadVariantAnsiString(TdsValueReader reader, byte propBytes, int valueBytes, bool fixedWidth)
    {
        var encoding = ReadVariantCollation(reader);
        var maxLength = reader.ReadUInt16();
        for (var i = 7; i < propBytes; i++)
            _ = reader.ReadByte();
        var text = encoding.GetString(reader.ReadBytes(valueBytes));
        return fixedWidth
            ? SqlValue.FromString(CharSqlType.Get(text.Length, Collation.Baseline, Coercibility.Implicit), text)
            : SqlValue.FromVarchar(VarcharSqlType.Get(Math.Clamp((int)maxLength, 1, 8000), Collation.Baseline, Coercibility.Implicit), text);
    }

    private static SqlValue ReadVariantNationalString(TdsValueReader reader, byte propBytes, int valueBytes, bool fixedWidth)
    {
        _ = ReadVariantCollation(reader);
        var maxLength = reader.ReadUInt16();
        for (var i = 7; i < propBytes; i++)
            _ = reader.ReadByte();
        var text = SystemNameSqlType.Utf16LeDecode(reader.ReadBytes(valueBytes));
        return fixedWidth
            ? SqlValue.FromString(NCharSqlType.Get(text.Length, Collation.Baseline, Coercibility.Implicit), text)
            : SqlValue.FromNVarchar(NVarcharSqlType.Get(Math.Clamp(maxLength / 2, 1, 4000), Collation.Baseline, Coercibility.Implicit), text);
    }

    private static SqlValue ReadVariantBinary(TdsValueReader reader, byte propBytes, int valueBytes, bool fixedWidth)
    {
        var maxLength = reader.ReadUInt16();
        for (var i = 2; i < propBytes; i++)
            _ = reader.ReadByte();
        var bytes = reader.ReadBytes(valueBytes).ToArray();
        return fixedWidth
            ? SqlValue.FromBinary(BinarySqlType.Get(bytes.Length), bytes)
            : SqlValue.FromVarbinary(VarbinarySqlType.Get(Math.Clamp((int)maxLength, 1, 8000)), bytes);
    }
}
