using System.Buffers.Binary;
using System.Text;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Network;

/// <summary>
/// Decodes one column's TYPE_INFO and its per-row value from a client-authored
/// value stream — the encoding shared by <c>SqlBulkCopy</c>'s BulkLoadBCP rows
/// (<see cref="TdsBulkLoadReader"/>) and table-valued-parameter rows
/// (<see cref="TdsTableValuedParameterReader"/>). Both carry column metadata
/// (TYPE_INFO) followed by row tokens whose per-column values use the same wire
/// forms <see cref="TdsTypeCodec"/> writes for result rows; this is the read
/// mirror of that value codec. Each decoded value is a <see cref="SqlValue"/>
/// typed at its wire type; the engine coerces it to the destination on insert.
/// </summary>
internal static class TdsColumnDecoder
{
    /// <summary>
    /// Reads a column's TYPE_INFO (the type token plus its type-specific
    /// metadata bytes) into a <see cref="Column"/> whose
    /// <see cref="Column.ReadValue"/> decodes the matching per-row value.
    /// </summary>
    public static Column ReadColumnMetadata(TdsValueReader reader, SimulatedDbConnection connection)
    {
        var token = reader.ReadByte();
#pragma warning disable SSS005 // Grouped by TDS TYPE_INFO shape (fixed-length / decimal / temporal / string / binary), not numeric order.
        switch (token)
        {
            // FIXEDLENTYPE tokens (MS-TDS §2.2.5.4.1): SqlClient sends these for
            // NOT NULL columns — no TYPE_INFO bytes and a raw, un-prefixed value.
            case 0x30: // INT1TYPE
            case 0x32: // BITTYPE
            case 0x34: // INT2TYPE
            case 0x38: // INT4TYPE
            case 0x3A: // DATETIM4TYPE
            case 0x3B: // FLT4TYPE
            case 0x3C: // MONEYTYPE
            case 0x3D: // DATETIMETYPE
            case 0x3E: // FLT8TYPE
            case 0x7A: // MONEY4TYPE
            case 0x7F: // INT8TYPE
                return new Column(token, 0, 0, 0, null);
            case 0x26: // INTN
            case 0x68: // BITN
            case 0x6D: // FLTN
            case 0x6E: // MONEYN
            case 0x6F: // DATETIMN
            case 0x24: // GUIDN
                return new Column(token, reader.ReadByte(), 0, 0, null);
            case 0x6A: // DECIMALN
            case 0x6C: // NUMERICN
                {
                    var declared = reader.ReadByte();
                    var precision = reader.ReadByte();
                    var scale = reader.ReadByte();
                    return new Column(token, declared, precision, scale, null);
                }

            case 0x28: // DATEN (no scale)
                return new Column(token, 0, 0, 0, null);
            case 0x29: // TIMEN
            case 0x2A: // DATETIME2N
            case 0x2B: // DATETIMEOFFSETN
                return new Column(token, 0, 0, reader.ReadByte(), null);
            case 0xA7: // BIGVARCHAR
            case 0xAF: // BIGCHAR
                {
                    var maxLength = reader.ReadUInt16();
                    var (collation, sortId) = (reader.ReadUInt32(), reader.ReadByte());
                    return new Column(token, maxLength, 0, 0, TdsCollationCodec.EncodingFor(collation, sortId)) { HasNoCollation = collation == 0 && sortId == 0 };
                }

            case 0xE7: // NVARCHAR
            case 0xEF: // NCHAR
                {
                    var maxLength = reader.ReadUInt16();
                    _ = TdsWireValue.ReadCollationEncoding(reader);
                    return new Column(token, maxLength, 0, 0, null);
                }

            case 0xA5: // BIGVARBINARY
            case 0xAD: // BIGBINARY
                return new Column(token, reader.ReadUInt16(), 0, 0, null);
            case 0xF1: // XML
                {
                    if (reader.ReadByte() == 1)
                    {
                        _ = reader.ReadUcs2(reader.ReadByte());
                        _ = reader.ReadUcs2(reader.ReadByte());
                        _ = reader.ReadUcs2(reader.ReadUInt16());
                    }

                    return new Column(token, 0, 0, 0, null);
                }

            // Legacy large objects (LONGLEN): a 4-byte max size, then the 5-byte
            // collation for text / ntext (image carries none), then the TableName
            // field these types uniquely carry (SqlClient sends a zero part count
            // in a client value stream — no source-table identity). The per-row
            // value is the in-band text-pointer form, decoded in ReadLegacyLob.
            case 0x23: // TEXT
                {
                    _ = reader.ReadUInt32();
                    var encoding = TdsWireValue.ReadCollationEncoding(reader);
                    SkipLegacyLobTableName(reader);
                    return new Column(token, 0, 0, 0, encoding);
                }

            case 0x63: // NTEXT
                {
                    _ = reader.ReadUInt32();
                    _ = TdsWireValue.ReadCollationEncoding(reader);
                    SkipLegacyLobTableName(reader);
                    return new Column(token, 0, 0, 0, null);
                }

            case 0x22: // IMAGE (no collation)
                {
                    _ = reader.ReadUInt32();
                    SkipLegacyLobTableName(reader);
                    return new Column(token, 0, 0, 0, null);
                }

            case 0x62: // sql_variant — 4-byte max length (ignored; the value body is self-describing)
                _ = reader.ReadUInt32();
                return new Column(token, 0, 0, 0, null);
            case 0xF0: // CLR UDT — three B_VARCHAR names (db / schema / type); no max size, no assembly-qualified name
                {
                    var typeName = (reader.ReadUcs2(reader.ReadByte()), reader.ReadUcs2(reader.ReadByte()), reader.ReadUcs2(reader.ReadByte()));
                    return new Column(token, 0, 0, 0, null, typeName, connection);
                }

            case 0xF5: // vector — maximum length, then the element type
                return new Column(token, reader.ReadUInt16(), 0, reader.ReadByte(), null);
            case 0xF4: // json
                return new Column(token, 0, 0, 0, null);
            default:
                throw new NotSupportedException($"The network listener does not decode client value column type token 0x{token:X2}.");
        }
#pragma warning restore SSS005
    }

    /// <summary>
    /// Skips the TableName field carried only by the text / ntext / image
    /// TYPE_INFO: a <c>SqlBulkCopy</c> hands back the name the destination
    /// column's own metadata gave (<see cref="SimulatedQueryResult.LegacyLobTables"/>),
    /// its length in characters ahead of it (probed 2026-07-19 with SqlClient
    /// 7.0.2 and 2026-12-30 with 8.0.0).
    /// </summary>
    private static void SkipLegacyLobTableName(TdsValueReader reader) => _ = reader.ReadUcs2(reader.ReadUInt16());

    /// <summary>
    /// Reads what follows an encrypted RPC parameter's value — the plain
    /// type's TYPE_INFO, then how it was encrypted and by which key — and
    /// answers the parameter holding the value as that key's ciphertext (as
    /// SqlClient sends it, captured 2026-12-28).
    /// </summary>
    public static TdsRpcParameter ReadEncryptedParameter(TdsValueReader reader, SimulatedDbConnection connection, TdsRpcParameter parameter)
    {
        var plain = ReadColumnMetadata(reader, connection).DeclaredType(connection.CurrentDatabase.Collation);
        _ = reader.ReadByte(); // the algorithm, 2
        var randomized = reader.ReadByte() == 2;
        var (databaseId, keyId) = ((int)reader.ReadUInt32(), (int)reader.ReadUInt32());
        _ = reader.ReadBytes(4 + 8 + 1); // the key's version and metadata version, then the normalization's
        var type = FindKey(connection, databaseId, keyId).TypeOf(plain, randomized);
        return new TdsRpcParameter(parameter.Name, parameter.IsOutput, System.Data.DbType.Binary, parameter.Value is byte[] bytes ? SqlValue.FromCiphertext(type, bytes) : SqlValue.Null(type)) { IsDefault = parameter.IsDefault };
    }

    /// <summary>
    /// Reads an encrypted bulk column's encryption: the ordinal of its key
    /// among those ahead of the columns, its plain type and how it was
    /// encrypted, which has to be how <paramref name="target"/>, the column it
    /// goes to, is.
    /// </summary>
    public static EncryptedSqlType ReadColumnEncryption(TdsValueReader reader, SimulatedDbConnection connection, HeapColumn? target)
    {
        _ = reader.ReadUInt16();
        _ = reader.ReadUInt32();
        var plain = ReadColumnMetadata(reader, connection).DeclaredType(connection.CurrentDatabase.Collation);
        _ = reader.ReadByte();
        var randomized = reader.ReadByte() == 2;
        _ = reader.ReadByte();
        return target?.Type is EncryptedSqlType encrypted
            ? encrypted.Key.TypeOf(plain, randomized)
            : throw SimulatedSqlException.OperandTypeClash(plain.SqlServerName + " encrypted", target?.Type.SqlServerName ?? "varbinary");
    }

    /// <summary>Reads past the keys a bulk load's metadata lists ahead of its columns, without the protections a server's lists.</summary>
    public static void SkipColumnKeys(TdsValueReader reader)
    {
        for (var left = reader.ReadUInt16(); left > 0; left--)
        {
            _ = reader.ReadBytes(4 + 4 + 4 + 8);
            if (reader.ReadByte() != 0)
                throw new InvalidDataException("A bulk load's column encryption key names protections, which only a server sends.");
        }
    }

    private static Schemas.ColumnEncryptionKey FindKey(SimulatedDbConnection connection, int databaseId, int keyId)
    {
        foreach (var (_, database) in connection.Simulation.Databases)
        {
            if (database.Id != databaseId)
                continue;
            foreach (var (_, key) in database.EncryptionKeys.ColumnEncryptionKeys)
            {
                if (key.Id == keyId)
                    return key;
            }
        }
        throw SimulatedSqlException.IncorrectEncryptionMetadata(SimulatedSqlException.ColumnKeyNotFound("column encryption key", keyId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>One column's TYPE_INFO and its per-value decoder.</summary>
    public sealed class Column(byte token, int declaredOrMax, byte precision, byte scale, Encoding? encoding, (string Database, string Schema, string Type) udt = default, SimulatedDbConnection? connection = null)
    {
        /// <summary>The column's place in a bulk load, 1-based, which holds each value to the length its metadata declares; 0 elsewhere.</summary>
        public int BulkOrdinal;

        public bool IsBinary => token is 0xA5 or 0xAD;

        /// <summary>The type the TYPE_INFO declares, of the kinds Always Encrypted takes, a string's in <paramref name="collation"/>.</summary>
        public SqlType DeclaredType(Collation collation) => (token, declaredOrMax) switch
        {
            (0x24, _) => SqlType.UniqueIdentifier,
            (0x26, 1) => SqlType.TinyInt,
            (0x26, 2) => SqlType.SmallInt,
            (0x26, 4) => SqlType.Int32,
            (0x26, 8) => SqlType.BigInt,
            (0x28, _) => SqlType.Date,
            // SqlClient names the fixed-length form of a bulk column's.
            (0x30, _) => SqlType.TinyInt,
            (0x32, _) => SqlType.Bit,
            (0x34, _) => SqlType.SmallInt,
            (0x38, _) => SqlType.Int32,
            (0x3A, _) => SqlType.SmallDateTime,
            (0x3B, _) => SqlType.Real,
            (0x3C, _) => SqlType.Money,
            (0x3D, _) => SqlType.DateTime,
            (0x3E, _) => SqlType.Float,
            (0x7A, _) => SqlType.SmallMoney,
            (0x7F, _) => SqlType.BigInt,
            (0x29, _) => SqlType.GetTime(scale),
            (0x2A, _) => SqlType.GetDateTime2(scale),
            (0x2B, _) => SqlType.GetDateTimeOffset(scale),
            (0x68, _) => SqlType.Bit,
            (0x6A or 0x6C, _) => SqlType.GetDecimal(precision, scale),
            (0x6D, 4) => SqlType.Real,
            (0x6D, 8) => SqlType.Float,
            (0x6E, 4) => SqlType.SmallMoney,
            (0x6E, 8) => SqlType.Money,
            (0x6F, 4) => SqlType.SmallDateTime,
            (0x6F, 8) => SqlType.DateTime,
            (0xA5, _) => VarbinarySqlType.Get(Length(declaredOrMax)),
            (0xA7, _) => VarcharSqlType.Get(Length(declaredOrMax), collation, Coercibility.CoercibleDefault),
            (0xAD, _) => BinarySqlType.Get(declaredOrMax),
            (0xAF, _) => CharSqlType.Get(declaredOrMax, collation, Coercibility.CoercibleDefault),
            (0xE7, _) => NVarcharSqlType.Get(declaredOrMax == PlpLength ? SqlType.MaxLengthSentinel : declaredOrMax / 2, collation, Coercibility.CoercibleDefault),
            (0xEF, _) => NCharSqlType.Get(declaredOrMax / 2, collation, Coercibility.CoercibleDefault),
            _ => throw new InvalidDataException($"TDS type token 0x{token:X2} of length {declaredOrMax} isn't one an encrypted value has."),
        };

        /// <summary><see cref="DeclaredType"/>, or null for a type it doesn't know: xml, a <c>sql_variant</c>, a CLR type, a vector, json, a legacy large object.</summary>
        public SqlType? TypeOrNull(Collation collation) => token is 0xF1 or 0x62 or 0xF0 or 0xF5 or 0xF4 or 0x23 or 0x63 or 0x22 ? null : this.DeclaredType(collation);

        private const int PlpLength = 0xFFFF;

        private static int Length(int declared) => declared == PlpLength ? SqlType.MaxLengthSentinel : declared;

        /// <summary>Whether the column is a <c>varchar</c> whose metadata names no collation.</summary>
        public bool HasNoCollation;

        /// <summary>Whether a bulk load puts the column's values into a <c>json</c> column, whose text without a collation is UTF-8.</summary>
        public bool ReadsJson;

        public SqlValue ReadValue(TdsValueReader reader) => token switch
        {
            // FIXEDLENTYPE: raw value bytes, no length prefix.
            0x30 => SqlValue.FromByte(reader.ReadByte()),
            0x32 => SqlValue.FromBoolean(reader.ReadByte() != 0),
            0x34 => SqlValue.FromInt16(BinaryPrimitives.ReadInt16LittleEndian(reader.ReadBytes(2))),
            0x38 => SqlValue.FromInt32(BinaryPrimitives.ReadInt32LittleEndian(reader.ReadBytes(4))),
            0x7F => SqlValue.FromInt64(BinaryPrimitives.ReadInt64LittleEndian(reader.ReadBytes(8))),
            0x3B => SqlValue.FromSingle(BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(reader.ReadBytes(4)))),
            0x3E => SqlValue.FromDouble(BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(reader.ReadBytes(8)))),
            0x7A => SqlValue.FromMoney(SqlType.SmallMoney, BinaryPrimitives.ReadInt32LittleEndian(reader.ReadBytes(4)) / 10000m),
            0x3C => ReadFixedMoney(reader),
            0x3A => ReadFixedSmallDateTime(reader),
            0x3D => ReadFixedDateTime(reader),
            0x26 => this.ReadIntN(reader),
            0x68 => ByteLenNull(reader, SqlType.Bit) ?? SqlValue.FromBoolean(reader.ReadByte() != 0),
            0x6D => this.ReadFloatN(reader),
            0x6E => this.ReadMoneyN(reader),
            0x6F => this.ReadDateTimeN(reader),
            0x24 => ByteLenNull(reader, SqlType.UniqueIdentifier) ?? SqlValue.FromGuid(new Guid(reader.ReadBytes(16))),
            0x6A or 0x6C => this.ReadDecimal(reader),
            0x28 => ByteLenNull(reader, SqlType.Date) ?? SqlValue.FromDate(DateOnly.FromDayNumber(TdsWireValue.ReadThreeByteInt(reader.ReadBytes(3)))),
            0x29 => this.ReadTime(reader),
            0x2A => this.ReadDateTime2(reader),
            0x2B => this.ReadDateTimeOffset(reader),
            0xA7 or 0xAF => this.ReadAnsiString(reader),
            0xE7 or 0xEF => this.ReadNationalString(reader),
            0xA5 or 0xAD => this.ReadBinary(reader),
            0xF1 => ReadXml(reader),
            0x62 => this.ReadVariant(reader),
            0xF0 => this.ReadUdt(reader),
            0xF4 => TdsWireValue.ReadPlp(reader) is { } json ? SqlValue.FromNVarchar(Encoding.UTF8.GetString(json)) : SqlValue.Null(SqlType.Json),
            0xF5 => TdsWireValue.ReadVector(reader, declaredOrMax, float16: scale == 1),
            0x22 or 0x23 or 0x63 => this.ReadLegacyLob(reader),
            _ => throw new InvalidDataException($"No client-value decoder for type token 0x{token:X2}."),
        };

        /// <summary>
        /// Decodes a <c>sql_variant</c> column value: a 4-byte total length
        /// (<c>0</c> = NULL) then the MS-TDS §2.2.5.5.3 self-describing body — the
        /// same value form an RPC <c>sql_variant</c> parameter and a result
        /// <c>sql_variant</c> column carry, so the shared body reader decodes it.
        /// </summary>
        private SqlValue ReadVariant(TdsValueReader reader)
        {
            var length = reader.ReadUInt32();
            if (length > 8016 && this.BulkOrdinal != 0)
                throw SimulatedSqlException.BulkLoadColumnLengthInvalid(this.BulkOrdinal);
            return length == 0
                ? SqlValue.Null(SqlType.SqlVariant)
                : SqlValue.FromVariant(TdsWireValue.ReadVariantBody(reader, length));
        }

        // The length ahead of a string or binary value that isn't MAX.
        private int ReadLength(TdsValueReader reader)
        {
            var length = reader.ReadUInt16();
            return length != 0xFFFF && length > declaredOrMax && this.BulkOrdinal != 0
                ? throw SimulatedSqlException.BulkLoadColumnLengthInvalid(this.BulkOrdinal)
                : length;
        }

        /// <summary>
        /// Decodes a CLR-UDT column value (PLP-carried OrdPath bytes for
        /// <c>hierarchyid</c> or MS spatial binary for <c>geography</c> /
        /// <c>geometry</c>) via the shared builder, matching the RPC-parameter
        /// UDT decode.
        /// </summary>
        private SqlValue ReadUdt(TdsValueReader reader) =>
            TdsWireValue.BuildUdtValue(udt, connection!, 0, udt.Type, TdsWireValue.ReadPlp(reader));

        /// <summary>
        /// Decodes a legacy large-object column value in the in-band text-pointer
        /// form (MS-TDS §2.2.5.5.1) SqlClient sends in a bulk-load stream: a
        /// 1-byte text-pointer length (<c>0</c> = NULL), else the text pointer +
        /// 8-byte timestamp placeholders, a 4-byte data length, then the data
        /// (CP1252 / UTF-8 for text, UTF-16LE for ntext, verbatim for image). The
        /// wire-typed value coerces into the destination text / ntext / image
        /// column on insert.
        /// </summary>
        private SqlValue ReadLegacyLob(TdsValueReader reader)
        {
            var pointerLength = reader.ReadByte();
            if (pointerLength == 0)
                return SqlValue.Null(token == 0x63 ? SqlType.NVarchar : token == 0x22 ? SqlType.VarbinaryMax : SqlType.Varchar);

            _ = reader.ReadBytes(pointerLength);
            _ = reader.ReadBytes(8);
            var data = reader.ReadBytes(checked((int)reader.ReadUInt32()));
            return token switch
            {
                0x22 => SqlValue.FromVarbinary(data.ToArray()),
                0x63 => SqlValue.FromNVarchar(SystemNameSqlType.Utf16LeDecode(data)),
                _ => SqlValue.FromVarchar(encoding!.GetString(data)),
            };
        }

        private SqlValue ReadIntN(TdsValueReader reader)
        {
            var length = reader.ReadByte();
            if (length == 0)
                return SqlValue.Null(IntType(declaredOrMax));
            var raw = TdsWireValue.AssembleLittleEndian(reader.ReadBytes(length));
            return declaredOrMax switch
            {
                1 => SqlValue.FromByte((byte)raw),
                2 => SqlValue.FromInt16((short)raw),
                4 => SqlValue.FromInt32((int)raw),
                _ => SqlValue.FromInt64(raw),
            };
        }

        private SqlValue ReadFloatN(TdsValueReader reader)
        {
            var length = reader.ReadByte();
            if (length == 0)
                return SqlValue.Null(declaredOrMax == 4 ? SqlType.Real : SqlType.Float);
            var payload = reader.ReadBytes(length);
            return length == 4
                ? SqlValue.FromSingle(BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(payload)))
                : SqlValue.FromDouble(BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(payload)));
        }

        private SqlValue ReadMoneyN(TdsValueReader reader)
        {
            var length = reader.ReadByte();
            if (length == 0)
                return SqlValue.Null(declaredOrMax == 4 ? SqlType.SmallMoney : SqlType.Money);
            var payload = reader.ReadBytes(length);
            long scaled;
            if (length == 4)
            {
                scaled = BinaryPrimitives.ReadInt32LittleEndian(payload);
            }
            else
            {
                var high = BinaryPrimitives.ReadInt32LittleEndian(payload);
                var low = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
                scaled = ((long)high << 32) | low;
            }

            return SqlValue.FromMoney(length == 4 ? SqlType.SmallMoney : SqlType.Money, scaled / 10000m);
        }

        private SqlValue ReadDateTimeN(TdsValueReader reader)
        {
            var length = reader.ReadByte();
            if (length == 0)
                return SqlValue.Null(declaredOrMax == 4 ? SqlType.SmallDateTime : SqlType.DateTime);
            var payload = reader.ReadBytes(length);
            if (length == 4)
            {
                var days = BinaryPrimitives.ReadUInt16LittleEndian(payload);
                var minutes = BinaryPrimitives.ReadUInt16LittleEndian(payload[2..]);
                return SqlValue.FromSmallDateTime(TdsWireValue.Epoch1900.AddDays(days).AddMinutes(minutes));
            }

            var dtDays = BinaryPrimitives.ReadInt32LittleEndian(payload);
            var thirds = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
            return SqlValue.FromDateTime(DateTimeSqlType.FromParts(dtDays, thirds));
        }

        private SqlValue ReadDecimal(TdsValueReader reader)
        {
            // SqlClient writes every non-NULL numeric value as a sign byte
            // followed by a fixed 16-byte little-endian mantissa (17 value
            // bytes), regardless of the precision-implied width the length byte
            // reports (probe-confirmed 2026-07-18: decimal(5,2) and
            // decimal(12,3) both carry 17 value bytes behind length bytes 5 and
            // 9). The length byte only distinguishes NULL (0) from non-NULL.
            var type = SqlType.GetDecimal(precision, scale);
            if (reader.ReadByte() == 0)
                return SqlValue.Null(type);
            var isNegative = reader.ReadByte() != 1;
            var magnitude = reader.ReadBytes(16);
            return SqlValue.FromDecimal(type, Decimal38.FromParts(BinaryPrimitives.ReadUInt128LittleEndian(magnitude), isNegative, scale));
        }

        private SqlValue ReadTime(TdsValueReader reader)
        {
            var length = reader.ReadByte();
            var type = SqlType.GetTime(scale);
            if (length == 0)
                return SqlValue.Null(type);
            var ticks = TdsWireValue.ScaledUnitsToTicks(TdsWireValue.AssembleLittleEndian(reader.ReadBytes(length)), scale);
            return SqlValue.FromTime(type, TimeSpan.FromTicks(ticks));
        }

        private SqlValue ReadDateTime2(TdsValueReader reader)
        {
            var length = reader.ReadByte();
            var type = SqlType.GetDateTime2(scale);
            if (length == 0)
                return SqlValue.Null(type);
            var timeBytes = length - 3;
            var payload = reader.ReadBytes(length);
            var ticks = TdsWireValue.ScaledUnitsToTicks(TdsWireValue.AssembleLittleEndian(payload[..timeBytes]), scale);
            var days = TdsWireValue.ReadThreeByteInt(payload[timeBytes..]);
            return SqlValue.FromDateTime2(type, DateOnly.FromDayNumber(days).ToDateTime(TimeOnly.MinValue).AddTicks(ticks));
        }

        private SqlValue ReadDateTimeOffset(TdsValueReader reader)
        {
            var length = reader.ReadByte();
            var type = SqlType.GetDateTimeOffset(scale);
            if (length == 0)
                return SqlValue.Null(type);
            var timeBytes = length - 5;
            var payload = reader.ReadBytes(length);
            var ticks = TdsWireValue.ScaledUnitsToTicks(TdsWireValue.AssembleLittleEndian(payload[..timeBytes]), scale);
            var days = TdsWireValue.ReadThreeByteInt(payload[timeBytes..(timeBytes + 3)]);
            var offsetMinutes = BinaryPrimitives.ReadInt16LittleEndian(payload[(timeBytes + 3)..]);
            var offset = TimeSpan.FromMinutes(offsetMinutes);
            var utcTicks = DateOnly.FromDayNumber(days).ToDateTime(TimeOnly.MinValue).Ticks + ticks;
            return SqlValue.FromDateTimeOffset(type, new DateTimeOffset(utcTicks + offset.Ticks, offset));
        }

        private SqlValue ReadAnsiString(TdsValueReader reader)
        {
            var bytes = this.ReadStringBytes(reader);
            return bytes is null ? SqlValue.Null(SqlType.Varchar)
                : this.ReadsJson && this.HasNoCollation ? SqlValue.FromNVarchar(Encoding.UTF8.GetString(bytes))
                : SqlValue.FromVarchar(encoding!.GetString(bytes));
        }

        private SqlValue ReadNationalString(TdsValueReader reader)
        {
            var bytes = this.ReadStringBytes(reader);
            return bytes is null ? SqlValue.Null(SqlType.NVarchar) : SqlValue.FromNVarchar(SystemNameSqlType.Utf16LeDecode(bytes));
        }

        private byte[]? ReadStringBytes(TdsValueReader reader)
        {
            if (declaredOrMax == 0xFFFF)
                return TdsWireValue.ReadPlp(reader);
            var length = this.ReadLength(reader);
            return length == 0xFFFF ? null : reader.ReadBytes(length).ToArray();
        }

        private SqlValue ReadBinary(TdsValueReader reader)
        {
            if (declaredOrMax == 0xFFFF)
            {
                var plp = TdsWireValue.ReadPlp(reader);
                return plp is null ? SqlValue.Null(SqlType.VarbinaryMax) : SqlValue.FromVarbinary(plp);
            }

            var length = this.ReadLength(reader);
            return length == 0xFFFF ? SqlValue.Null(SqlType.Varbinary) : SqlValue.FromVarbinary(reader.ReadBytes(length).ToArray());
        }

        private static SqlValue ReadXml(TdsValueReader reader)
        {
            var bytes = TdsWireValue.ReadPlp(reader);
            if (bytes is null)
                return SqlValue.Null(SqlType.Xml);
            var value = SystemNameSqlType.Utf16LeDecode(bytes);
            if (value is ['\uFEFF', ..])
                value = value[1..];
            return SqlValue.FromXml(XmlWellFormedness.Canonical(value, nationalSource: true));
        }

        private static SqlType IntType(int declaredLength) => declaredLength switch
        {
            1 => SqlType.TinyInt,
            2 => SqlType.SmallInt,
            4 => SqlType.Int32,
            _ => SqlType.BigInt,
        };

        private static SqlValue? ByteLenNull(TdsValueReader reader, SqlType nullType) =>
            reader.ReadByte() == 0 ? SqlValue.Null(nullType) : null;

        private static SqlValue ReadFixedMoney(TdsValueReader reader)
        {
            var payload = reader.ReadBytes(8);
            var high = BinaryPrimitives.ReadInt32LittleEndian(payload);
            var low = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
            return SqlValue.FromMoney(SqlType.Money, (((long)high << 32) | low) / 10000m);
        }

        private static SqlValue ReadFixedSmallDateTime(TdsValueReader reader)
        {
            var payload = reader.ReadBytes(4);
            var days = BinaryPrimitives.ReadUInt16LittleEndian(payload);
            var minutes = BinaryPrimitives.ReadUInt16LittleEndian(payload[2..]);
            return SqlValue.FromSmallDateTime(TdsWireValue.Epoch1900.AddDays(days).AddMinutes(minutes));
        }

        private static SqlValue ReadFixedDateTime(TdsValueReader reader)
        {
            var payload = reader.ReadBytes(8);
            var days = BinaryPrimitives.ReadInt32LittleEndian(payload);
            var thirds = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
            return SqlValue.FromDateTime(DateTimeSqlType.FromParts(days, thirds));
        }
    }

}
