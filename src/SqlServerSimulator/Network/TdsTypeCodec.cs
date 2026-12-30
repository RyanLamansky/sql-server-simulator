using System.Buffers.Binary;
using System.Data;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Network;

/// <summary>
/// Translates result-set schemas and values into the TDS wire encoding:
/// COLMETADATA TYPE_INFO per column and the per-cell value bytes of ROW
/// tokens. Nullable columns use the N-variant wire form (INTN, BITN, FLTN,
/// MONEYN, DATETIMN, DECIMALN, GUIDN); a NOT NULL column of a fixed-width
/// family carries the FIXEDLENTYPE token instead (INT4, BIT, MONEY, DATETIME,
/// …) with its ROW value written raw, matching real byte-for-byte.
/// </summary>
internal static class TdsTypeCodec
{
    private static readonly DateTime Epoch1900 = new(1900, 1, 1);

    // Real SQL Server 2025 sends these exact placeholder bytes as the 16-byte
    // text pointer and 8-byte timestamp of every text / ntext / image result
    // value — ASCII "dummy textptr\0\0\0" and "dummyTS\0". SqlClient ignores
    // their content (they exist only so the deprecated in-band value form is
    // well-shaped), so mirroring the literal bytes matches real exactly.
    // Probe-captured against SQL Server 2025 through a cleartext tee proxy
    // (Encrypt=False leaves post-login tokens in the clear), 2026-07-19.
    private static readonly byte[] LegacyLobTextPointer = "dummy textptr\0\0\0"u8.ToArray();

    private static readonly byte[] LegacyLobTimestamp = "dummyTS\0"u8.ToArray();

    /// <summary>
    /// <paramref name="columnNullability"/> feeds each column's fNullable
    /// flag (first flags byte 0x09 nullable / 0x08 not) and selects the type
    /// token for fixed-width families — NOT NULL emits the FIXEDLENTYPE token
    /// (INT4 / BIT / MONEY / DATETIME / …), nullable the N-variant; null claims
    /// every column nullable. NOT NULL flags are load-bearing for DacFx bacpac
    /// export — its BCP data files drop the per-value length prefix on
    /// fixed-width columns whose result metadata says NOT NULL, and the
    /// bacpac loader decodes per the model.xml declaration, so a false
    /// nullable claim here misaligns every exported row.
    /// The last <paramref name="hiddenColumnCount"/> columns are read-only
    /// and followed by a COLINFO token marking them hidden, which is where
    /// SqlClient reads hidden status from — real flags a cursor fetch's
    /// trailing <c>ROWSTAT</c> that way, with COLMETADATA flags of zero
    /// (captured against SQL Server 2025, 2026-09-25).
    /// </summary>
    public static void WriteColMetadata(TdsTokenWriter writer, SqlType[] schema, string[] columnNames, bool[]? columnNullability, bool[]? columnReportsNumeric = null, int hiddenColumnCount = 0, byte[]? columnWireFlags = null, string databaseName = "", BrowseInfo? browse = null, ushort[]? orderColumns = null, Schemas.AliasType?[]? columnAliasTypes = null, Parser.DataMask?[]? columnMasks = null)
    {
        var firstHidden = schema.Length - hiddenColumnCount;
        writer.EnterComposite();
        writer.WriteByte(Tds.TokenColMetadata);
        writer.WriteUInt16(checked((ushort)schema.Length));
        var keys = writer.ColumnEncryption ? WriteColumnKeys(writer, schema) : null;
        for (var i = 0; i < schema.Length; i++)
        {
            var type = schema[i];
            writer.WriteUInt32(UserTypeOf(writer, type, columnAliasTypes?[i]));
            var notNull = columnNullability is not null && !columnNullability[i];
            // A cursor fetch's hidden ROWSTAT is read-only; browse mode's
            // hidden key and rowversion columns keep their own character.
            var hidden = i >= firstHidden && browse is null;
            var character = hidden ? ColumnCharacter.ReadOnly : columnWireFlags is { } flags ? flags[i] : ColumnCharacter.UpdatableUnknown;
            // fCaseSen follows the column's type: a case-sensitive or binary
            // collation's string, and xml (captured 2026-10-17 against SQL
            // Server 2025).
            var caseSensitive = type is XmlSqlType || type.Collation is { CaseSensitive: true };
            writer.WriteByte((byte)((character & 0x3F) | (caseSensitive ? 0x02 : 0) | (notNull ? 0 : 1)));
            var encrypted = keys is null ? null : type as EncryptedSqlType;
            writer.WriteByte((byte)(((character & ColumnCharacter.ColumnSet) != 0 ? 0x04 : 0) | (encrypted is null ? 0 : FlagEncrypted)));
            var reportsNumeric = columnReportsNumeric is not null && columnReportsNumeric[i];
            WriteTypeInfo(writer, type, notNull, reportsNumeric, databaseName);
            if (encrypted is not null)
            {
                writer.WriteUInt16(checked((ushort)keys!.IndexOf(encrypted.Key)));
                WriteEncryption(writer, encrypted);
            }
            writer.WriteBVarchar(columnNames[i]);
        }

        if (writer.DataClassificationVersion > 0 && columnMasks is not null)
            WriteDataClassification(writer, columnMasks, firstHidden);

        if (browse is not null)
        {
            WriteBrowseTokens(writer, browse);
        }
        else if (hiddenColumnCount > 0)
        {
            // COLINFO: per column its 1-based number, table number (0, no
            // TABNAME) and status — a hidden column's is HIDDEN | EXPRESSION.
            writer.WriteByte(Tds.TokenColInfo);
            writer.WriteUInt16(checked((ushort)(schema.Length * 3)));
            for (var i = 0; i < schema.Length; i++)
            {
                writer.WriteByte(checked((byte)(i + 1)));
                writer.WriteByte(0);
                writer.WriteByte(i >= firstHidden ? (byte)0x14 : (byte)0);
            }
        }

        // ORDER: the select-list position of each ORDER BY term, 0 for one
        // the select list doesn't hold, after the browse tokens (captured from
        // SQL Server 2025, 2026-10-17).
        if (orderColumns is not null)
        {
            writer.WriteByte(Tds.TokenOrder);
            writer.WriteUInt16(checked((ushort)(orderColumns.Length * 2)));
            foreach (var column in orderColumns)
                writer.WriteUInt16(column);
        }

        writer.LeaveComposite();
    }

    // fEncrypted, in the second byte of a column's or a return value's flags.
    private const int FlagEncrypted = 0x08;

    /// <summary>
    /// The column encryption keys <paramref name="schema"/>'s columns are
    /// encrypted by, a count and each once with its protections: what a client
    /// that asked for column encryption reads after every COLMETADATA's column
    /// count, none being a count of 0 (captured 2026-12-28 against SQL Server
    /// 2025).
    /// </summary>
    private static List<Schemas.ColumnEncryptionKey> WriteColumnKeys(TdsTokenWriter writer, SqlType[] schema)
    {
        var keys = new List<Schemas.ColumnEncryptionKey>();
        foreach (var type in schema)
        {
            if (type is EncryptedSqlType { Key: var key } && !keys.Contains(key))
                keys.Add(key);
        }
        writer.WriteUInt16(checked((ushort)keys.Count));
        foreach (var key in keys)
        {
            writer.WriteUInt32((uint)key.Database.Id);
            writer.WriteUInt32((uint)key.Id);
            writer.WriteUInt32(1);
            writer.WriteBytes(key.MetadataVersion);
            var values = key.Values.Values;
            writer.WriteByte((byte)values.Length);
            foreach (var value in values)
            {
                writer.WriteUInt16(checked((ushort)value.EncryptedValue.Length));
                writer.WriteBytes(value.EncryptedValue);
                writer.WriteBVarchar(value.MasterKey.ProviderName);
                writer.WriteUsVarchar(value.MasterKey.Path);
                writer.WriteBVarchar(value.AlgorithmName);
            }
        }
        return keys;
    }

    /// <summary>What a value of <paramref name="type"/> is once decrypted and how it was encrypted: the plain type's user type and TYPE_INFO, the one algorithm, its kind and the version it normalizes values by.</summary>
    private static void WriteEncryption(TdsTokenWriter writer, EncryptedSqlType type)
    {
        writer.WriteUInt32(0);
        WriteTypeInfo(writer, type.Plain, notNull: false);
        writer.WriteByte(2);
        writer.WriteByte(type.Randomized ? (byte)2 : (byte)1);
        writer.WriteByte(1);
    }

    // The classifications of the columns each result column reads, straight
    // after the columns themselves: the labels and the information types, each
    // once, then per column its classifications by their places in those lists,
    // 0xFFFF for one without, and in version 2 their ranks, -1 for none, with
    // the highest ahead of the columns. A result reading no classified column
    // has no token (captured 2026-12-28 against SQL Server 2025).
    private static void WriteDataClassification(TdsTokenWriter writer, Parser.DataMask?[] masks, int width)
    {
        var (labels, types, highest) = (new List<(string, string)>(), new List<(string, string)>(), -1);
        var any = false;
        foreach (var mask in masks)
        {
            foreach (var given in mask?.Classified ?? [])
            {
                any = true;
                highest = Math.Max(highest, given.Rank ?? -1);
                _ = PlaceOf(labels, given.Label, given.LabelId);
                _ = PlaceOf(types, given.InformationType, given.InformationTypeId);
            }
        }
        if (!any)
            return;
        writer.WriteByte(Tds.TokenDataClassification);
        WriteNames(writer, labels);
        WriteNames(writer, types);
        var ranked = writer.DataClassificationVersion > 1;
        if (ranked)
            writer.WriteInt32(highest);
        writer.WriteUInt16(checked((ushort)width));
        for (var i = 0; i < width; i++)
        {
            var classified = i < masks.Length && masks[i] is { } mask ? mask.Classified : [];
            writer.WriteUInt16(checked((ushort)classified.Length));
            foreach (var given in classified)
            {
                writer.WriteUInt16(PlaceOf(labels, given.Label, given.LabelId));
                writer.WriteUInt16(PlaceOf(types, given.InformationType, given.InformationTypeId));
                if (ranked)
                    writer.WriteInt32(given.Rank ?? -1);
            }
        }

        static ushort PlaceOf(List<(string, string)> names, string? name, string? id)
        {
            if (name is null && id is null)
                return ushort.MaxValue;
            var pair = (name ?? "", id ?? "");
            var place = names.IndexOf(pair);
            if (place < 0)
            {
                place = names.Count;
                names.Add(pair);
            }
            return checked((ushort)place);
        }

        static void WriteNames(TdsTokenWriter writer, List<(string Name, string Id)> names)
        {
            writer.WriteUInt16(checked((ushort)names.Count));
            foreach (var (name, id) in names)
            {
                writer.WriteBVarchar(name);
                writer.WriteBVarchar(id);
            }
        }
    }

    // Browse mode's TABNAME — each base table as a count of name parts, each
    // a US_VARCHAR — then COLINFO: per column its number, table number and
    // status, with the base name as a B_VARCHAR when the column is renamed
    // (captured from SQL Server 2025, 2026-09-26).
    private static void WriteBrowseTokens(TdsTokenWriter writer, BrowseInfo browse)
    {
        var tabNameLength = 0;
        foreach (var parts in browse.Tables)
        {
            tabNameLength++;
            foreach (var part in parts)
                tabNameLength += 2 + (part.Length * 2);
        }
        // A result reading no table sends no TABNAME (probed 2026-09-28
        // against SQL Server 2025, a cursor fetch of constants).
        if (browse.Tables.Length > 0)
        {
            writer.WriteByte(Tds.TokenTabName);
            writer.WriteUInt16(checked((ushort)tabNameLength));
            foreach (var parts in browse.Tables)
            {
                writer.WriteByte(checked((byte)parts.Length));
                foreach (var part in parts)
                {
                    writer.WriteUInt16(checked((ushort)part.Length));
                    writer.WriteBytes(System.Text.Encoding.Unicode.GetBytes(part));
                }
            }
        }

        var colInfoLength = 0;
        foreach (var (_, _, baseName) in browse.Columns)
            colInfoLength += 3 + (baseName is null ? 0 : 1 + (baseName.Length * 2));
        writer.WriteByte(Tds.TokenColInfo);
        writer.WriteUInt16(checked((ushort)colInfoLength));
        for (var i = 0; i < browse.Columns.Length; i++)
        {
            var (table, status, baseName) = browse.Columns[i];
            writer.WriteByte(checked((byte)(i + 1)));
            writer.WriteByte(table);
            writer.WriteByte(status);
            if (baseName is not null)
            {
                writer.WriteByte(checked((byte)baseName.Length));
                writer.WriteBytes(System.Text.Encoding.Unicode.GetBytes(baseName));
            }
        }
    }

    /// <summary>
    /// Writes one row as real does: an NBCROW (<c>0xD2</c>) — a bitmap of one
    /// bit per column, then only the non-NULL values — when the NULL forms it
    /// leaves out (<see cref="NullValueBytes"/>) outweigh the bitmap, else a
    /// ROW, so a tie stays a ROW. Real decides row by row: one NULL <c>int</c>
    /// among two columns is a ROW, two NULL <c>int</c>s an NBCROW, and a NULL
    /// <c>nvarchar(max)</c> an NBCROW up to 56 columns and a ROW from 57
    /// (captured 2026-10-17 against SQL Server 2025 with a raw TDS client).
    /// </summary>
    public static void WriteRow(TdsTokenWriter writer, SqlType[] schema, RowCursor cursor, bool[]? columnNullability)
    {
        var values = writer.RowValues(schema.Length);
        var nullBytes = 0;
        for (var i = 0; i < schema.Length; i++)
        {
            values[i] = cursor[i];
            if (values[i].IsNull)
                nullBytes += NullValueBytes(writer, schema[i]);
        }

        var bitmapBytes = (schema.Length + 7) / 8;
        var compressed = nullBytes > bitmapBytes;
        writer.EnterComposite();
        writer.WriteByte(compressed ? Tds.TokenNbcRow : Tds.TokenRow);
        if (compressed)
        {
            for (var b = 0; b < bitmapBytes; b++)
            {
                var bits = 0;
                for (var i = b * 8; i < Math.Min(schema.Length, (b * 8) + 8); i++)
                {
                    if (values[i].IsNull)
                        bits |= 1 << (i - (b * 8));
                }

                writer.WriteByte((byte)bits);
            }
        }

        for (var i = 0; i < schema.Length; i++)
        {
            if (compressed && values[i].IsNull)
                continue;
            if (columnNullability is not null && !columnNullability[i] && IsRawWhenNotNull(schema[i]))
                WriteRawFixedValue(writer, schema[i], values[i]);
            else
                WriteValue(writer, schema[i], values[i]);
        }

        Array.Clear(values, 0, schema.Length);
        writer.LeaveComposite();
    }

    /// <summary>
    /// The bytes a NULL of <paramref name="type"/> takes in a ROW token, as
    /// <see cref="WriteValue"/> writes it: the PLP sentinel's eight for the
    /// MAX and PLP-only types, a <c>sql_variant</c>'s four-byte zero length,
    /// the USHORTLEN families' <c>0xFFFF</c>, and one byte for the BYTELEN
    /// families and the legacy LOB trio's empty text pointer.
    /// </summary>
    private static int NullValueBytes(TdsTokenWriter writer, SqlType type) => WireType(writer, type) switch
    {
        VarcharSqlType { length: SqlType.MaxLengthSentinel } or NVarcharSqlType { length: SqlType.MaxLengthSentinel } or VarbinarySqlType { length: SqlType.MaxLengthSentinel } => 8,
        XmlSqlType or JsonSqlType or SpatialSqlType or HierarchyIdSqlType or ClrUdtSqlType => 8,
        VectorSqlType => IsNativeVector(writer, type) ? 2 : 8,
        SqlVariantSqlType => 4,
        VarcharSqlType or CharSqlType or NVarcharSqlType or NCharSqlType or SystemNameSqlType or VarbinarySqlType or BinarySqlType or RowVersionSqlType => 2,
        _ => 1,
    };

    /// <summary>
    /// The bytes of length prefix a fixed-length value of <paramref name="type"/>
    /// carries in a ROW token: none for a NOT NULL value written raw
    /// (<see cref="IsRawWhenNotNull"/>), two for the USHORTLEN families
    /// (<c>char</c>, <c>nchar</c>, <c>binary</c>, <c>rowversion</c>), one for
    /// every other.
    /// </summary>
    internal static int FixedValuePrefix(SqlType type, bool notNull) =>
        notNull && IsRawWhenNotNull(type) ? 0
        : type is CharSqlType or NCharSqlType or BinarySqlType or RowVersionSqlType ? 2
        : 1;

    /// <summary>
    /// The fixed-width wire families whose NOT NULL COLMETADATA carries the
    /// FIXEDLENTYPE token (INT1 / INT2 / INT4 / INT8 / BIT / FLT4 / FLT8 /
    /// MONEY4 / MONEY / DATETIM4 / DATETIME) rather than the nullable N-variant,
    /// and whose ROW value is therefore written raw at the declared width — real
    /// sends exactly this form (probe-captured against SQL Server 2025), and it
    /// keeps COLMETADATA and ROW consistent (a FIXEDLENTYPE value carries no
    /// length prefix). The other BYTELEN families (date / time / datetime2 /
    /// datetimeoffset, DECIMALN, GUIDN) and every USHORTLEN / PLP form have no
    /// FIXEDLENTYPE token, so they keep the N-variant plus length prefix
    /// regardless of the nullability flag. Must stay aligned with the fNullable
    /// flag <see cref="WriteColMetadata"/> emits and the token
    /// <see cref="TryFixedLenToken"/> selects — all three read the same
    /// per-column nullability array.
    /// </summary>
    private static bool IsRawWhenNotNull(SqlType type) => type
        is TinyIntSqlType or SmallIntSqlType or Int32SqlType or BigIntSqlType
        or BitSqlType or RealSqlType or FloatSqlType
        or SmallMoneySqlType or MoneySqlType
        or DateTimeSqlType or SmallDateTimeSqlType;

    /// <summary>
    /// Maps an <see cref="IsRawWhenNotNull"/> family to its FIXEDLENTYPE
    /// COLMETADATA token — the byte real emits for a NOT NULL column of that
    /// type (probe-captured against SQL Server 2025, 2026-07-22). A FIXEDLENTYPE
    /// token is a single byte with no trailing max-length byte. Returns false
    /// for every other type (those keep their nullable N-variant token
    /// unconditionally).
    /// </summary>
    private static bool TryFixedLenToken(SqlType type, out byte token)
    {
        token = type switch
        {
            TinyIntSqlType => 0x30,        // INT1
            SmallIntSqlType => 0x34,       // INT2
            Int32SqlType => 0x38,          // INT4
            BigIntSqlType => 0x7F,         // INT8
            BitSqlType => 0x32,            // BIT
            RealSqlType => 0x3B,           // FLT4
            FloatSqlType => 0x3E,          // FLT8
            SmallMoneySqlType => 0x7A,     // MONEY4
            MoneySqlType => 0x3C,          // MONEY
            SmallDateTimeSqlType => 0x3A,  // DATETIM4
            DateTimeSqlType => 0x3D,       // DATETIME
            _ => 0,
        };

        return token != 0;
    }

    /// <summary>
    /// Writes one cell of an <see cref="IsRawWhenNotNull"/> family as raw
    /// payload bytes — no length prefix, no NULL form (the column's
    /// metadata claims NOT NULL, so a NULL cell can't occur here).
    /// </summary>
    private static void WriteRawFixedValue(TdsTokenWriter writer, SqlType type, SqlValue value)
    {
        switch (type)
        {
            case TinyIntSqlType:
                writer.WriteByte(value.AsByte);
                break;
            case SmallIntSqlType:
                writer.WriteUInt16((ushort)value.AsInt16);
                break;
            case Int32SqlType:
                writer.WriteInt32(value.AsInt32);
                break;
            case BigIntSqlType:
                writer.WriteInt64(value.AsInt64);
                break;
            case BitSqlType:
                writer.WriteByte(value.AsBoolean ? (byte)1 : (byte)0);
                break;
            case RealSqlType:
                writer.WriteUInt32(BitConverter.SingleToUInt32Bits(value.AsSingle));
                break;
            case FloatSqlType:
                writer.WriteUInt64(BitConverter.DoubleToUInt64Bits(value.AsDouble));
                break;
            case SmallMoneySqlType:
                writer.WriteInt32((int)value.AsMoneyScaledUnits);
                break;
            case MoneySqlType:
                var scaled = value.AsMoneyScaledUnits;
                writer.WriteInt32((int)(scaled >> 32));
                writer.WriteUInt32((uint)scaled);
                break;
            case SmallDateTimeSqlType:
                {
                    var dt = value.AsSmallDateTime;
                    writer.WriteUInt16((ushort)(dt.Date - Epoch1900).Days);
                    writer.WriteUInt16((ushort)((dt.Hour * 60) + dt.Minute));
                    break;
                }

            case DateTimeSqlType:
                {
                    var dt = value.AsDateTime;
                    var days = (dt.Date - Epoch1900).Days;
                    var thirds = (uint)(((dt.TimeOfDay.Ticks * 3) + 50_000) / 100_000);
                    if (thirds == 25_920_000)
                    {
                        days++;
                        thirds = 0;
                    }

                    writer.WriteInt32(days);
                    writer.WriteUInt32(thirds);
                    break;
                }

            default:
                throw new InvalidOperationException($"not an IsRawWhenNotNull type: {type}");
        }
    }

    /// <summary>
    /// RETURNVALUE token carrying an output parameter (or a prepared-statement
    /// handle) back to the client, which matches it by name, falling back to
    /// ordinal when the name is empty.
    /// </summary>
    public static void WriteReturnValue(TdsTokenWriter writer, ushort ordinal, string name, DbType dbType, object? value)
    {
        var declared = SqlType.GetByDbType(dbType);
        var sqlValue = value is null or DBNull ? SqlValue.Null(declared) : declared.ConvertParameter(value);
        WriteReturnValue(writer, ordinal, name, sqlValue.IsNull ? declared : sqlValue.Type, sqlValue);
    }

    /// <summary>
    /// RETURNVALUE token from an engine-typed <see cref="SqlValue"/> — the
    /// path for <c>sql_variant</c> and CLR-UDT (<c>hierarchyid</c> /
    /// <c>geography</c> / <c>geometry</c>) output parameters, whose wire form
    /// (self-describing variant body; UDT_INFO + PLP value) needs the value's
    /// own type identity rather than a <see cref="DbType"/> mapping.
    /// Probe-captured against SQL Server 2025 (2026-07-19): the RETURNVALUE
    /// TYPE_INFO and value bytes are the same forms the matching result
    /// columns carry, so the column writers are reused as-is.
    /// </summary>
    public static void WriteReturnValue(TdsTokenWriter writer, ushort ordinal, string name, SqlValue value, string databaseName = "")
        => WriteReturnValue(writer, ordinal, name, value.Type, value, databaseName);

    /// <summary>
    /// The RETURNVALUE a scalar function called by RPC answers with, in place
    /// of a RETURNSTATUS: unnamed, status 2, the return type's own user type
    /// and no flags (captured 2026-12-30 from SQL Server 2025).
    /// </summary>
    public static void WriteFunctionValue(TdsTokenWriter writer, Schemas.ScalarFunction function, SqlValue value, string databaseName)
        => WriteReturnValue(writer, 0, "", value.Type, value, databaseName, function);

    private static void WriteReturnValue(TdsTokenWriter writer, ushort ordinal, string name, SqlType wireType, SqlValue sqlValue, string databaseName = "", Schemas.ScalarFunction? function = null)
    {
        writer.EnterComposite();
        writer.WriteByte(Tds.TokenReturnValue);
        writer.WriteUInt16(ordinal);
        writer.WriteBVarchar(name);
        writer.WriteByte(function is null ? (byte)1 : (byte)2);
        writer.WriteUInt32(function is null ? 0 : UserTypeOf(writer, wireType, function.ReturnAliasType));
        writer.WriteByte(0);
        var encrypted = writer.ColumnEncryption ? wireType as EncryptedSqlType : null;
        writer.WriteByte(encrypted is null ? (byte)0 : (byte)FlagEncrypted);

        // Output parameters are nullable — real sends the N-variant token in a
        // RETURNVALUE regardless of the value, so the fixed-token path is off.
        WriteTypeInfo(writer, wireType, notNull: false, databaseName: databaseName);
        if (encrypted is not null)
            WriteEncryption(writer, encrypted);
        WriteValue(writer, wireType, sqlValue);
        writer.LeaveComposite();
    }

    /// <summary>
    /// A result column's COLMETADATA user type: a rowversion's 80, a float32
    /// vector's 255 — native or sent as text — <c>sysname</c>'s 256 and an
    /// alias type's own <c>user_type_id</c>, 0 for the rest (captured
    /// 2026-10-17 and 2026-10-18 against SQL Server 2025).
    /// </summary>
    private static uint UserTypeOf(TdsTokenWriter writer, SqlType type, Schemas.AliasType? alias) =>
        alias is not null ? (uint)alias.UserTypeId
        : type is RowVersionSqlType ? 0x50u
        : IsNativeVector(writer, type) || (!writer.NativeVector && type is VectorSqlType { IsFloat16: false }) ? 0xFFu
        : type is SystemNameSqlType ? 0x100u
        : 0u;

    /// <summary>
    /// The type <paramref name="type"/> travels to this client as. One that
    /// negotiated no UTF-8 support gets a UTF-8-collated <c>varchar</c> or
    /// <c>char</c> as the <c>nvarchar</c> of the same width in the same
    /// collation (<c>nvarchar(max)</c> past 4000), and a <c>json</c> or
    /// <c>vector</c> it can't take natively as <c>nvarchar(max)</c> in the
    /// session database's collation, each value as UTF-16 (captured 2026-10-18
    /// against SQL Server 2025 with a raw TDS client sending no feature
    /// extension); a <c>sql_variant</c>'s value keeps its own type.
    /// </summary>
    private static SqlType WireType(TdsTokenWriter writer, SqlType type) =>
        type is EncryptedSqlType encrypted ? encrypted.Carrier
        : writer.Utf8Support ? type
        : type switch
        {
            VarcharSqlType varchar when varchar.Collation.AnsiCodePage == 65001 => NVarcharSqlType.Get(NationalWidth(varchar.length), varchar.Collation, varchar.Coercibility),
            CharSqlType fixedChar when fixedChar.Collation.AnsiCodePage == 65001 => NVarcharSqlType.Get(NationalWidth(fixedChar.length), fixedChar.Collation, fixedChar.Coercibility),
            JsonSqlType when !writer.NativeJson => NVarcharSqlType.Get(SqlType.MaxLengthSentinel, writer.DatabaseCollation, Coercibility.Implicit),
            VectorSqlType when !IsNativeVector(writer, type) => NVarcharSqlType.Get(SqlType.MaxLengthSentinel, writer.DatabaseCollation, Coercibility.Implicit),
            _ => type,
        };

    /// <summary>The <c>nvarchar</c> width a UTF-8 string of <paramref name="length"/> bytes travels as down-level.</summary>
    private static int NationalWidth(int length) => length is SqlType.MaxLengthSentinel or > 4000 ? SqlType.MaxLengthSentinel : length;

    /// <summary><paramref name="value"/> of <paramref name="type"/> as the <paramref name="wire"/> type <see cref="WireType"/> chose for it.</summary>
    private static SqlValue WireValue(SqlType type, NVarcharSqlType wire, SqlValue value) =>
        value.IsNull ? SqlValue.Null(wire)
        : SqlValue.FromNVarchar(wire, type is VectorSqlType ? VectorSqlType.Format(value.AsVectorBytes) : value.AsString);

    /// <summary>Whether <paramref name="type"/> goes to this client as the native float32 vector type.</summary>
    private static bool IsNativeVector(TdsTokenWriter writer, SqlType type) =>
        writer.NativeVector && type is VectorSqlType { IsFloat16: false };

    private static void WriteTypeInfo(TdsTokenWriter writer, SqlType type, bool notNull, bool reportsNumeric = false, string databaseName = "")
    {
        type = WireType(writer, type);
        // A NOT NULL fixed-width column carries the FIXEDLENTYPE token (single
        // byte, no max-length byte), matching real — the N-variant token below
        // is the nullable-only form. The paired ROW value is written raw (see
        // WriteRawFixedValue); COLMETADATA and ROW must agree on which token
        // family a column uses, so both read the same per-column nullability.
        if (notNull && TryFixedLenToken(type, out var fixedToken))
        {
            writer.WriteByte(fixedToken);
            return;
        }

        switch (type)
        {
            case TinyIntSqlType:
                writer.WriteByte(0x26);
                writer.WriteByte(1);
                break;
            case SmallIntSqlType:
                writer.WriteByte(0x26);
                writer.WriteByte(2);
                break;
            case Int32SqlType:
                writer.WriteByte(0x26);
                writer.WriteByte(4);
                break;
            case BigIntSqlType:
                writer.WriteByte(0x26);
                writer.WriteByte(8);
                break;
            case BitSqlType:
                writer.WriteByte(0x68);
                writer.WriteByte(1);
                break;
            case RealSqlType:
                writer.WriteByte(0x6D);
                writer.WriteByte(4);
                break;
            case FloatSqlType:
                writer.WriteByte(0x6D);
                writer.WriteByte(8);
                break;
            case SmallMoneySqlType:
                writer.WriteByte(0x6E);
                writer.WriteByte(4);
                break;
            case MoneySqlType:
                writer.WriteByte(0x6E);
                writer.WriteByte(8);
                break;
            case DecimalSqlType d:
                // NUMERICN (0x6C) vs DECIMALN (0x6A): identical wire body, but
                // the token drives the reported type name (JDBC
                // getColumnTypeName). A numeric-named projection column emits
                // NUMERICN; both store identically. RETURNVALUE keeps DECIMALN.
                writer.WriteByte(reportsNumeric ? (byte)0x6C : (byte)0x6A);
                // The declared maximum is always the 38-digit width, 17, what
                // SqlClient reports as ColumnSize; each value still carries
                // its precision's own length (captured against SQL Server
                // 2025, 2026-09-26).
                writer.WriteByte(17);
                writer.WriteByte(d.precision);
                writer.WriteByte(d.scale);
                break;
            case UniqueIdentifierSqlType:
                writer.WriteByte(0x24);
                writer.WriteByte(16);
                break;
            case DateSqlType:
                writer.WriteByte(0x28);
                break;
            case TimeSqlType t:
                writer.WriteByte(0x29);
                writer.WriteByte((byte)t.precision);
                break;
            case DateTime2SqlType d2:
                writer.WriteByte(0x2A);
                writer.WriteByte((byte)d2.precision);
                break;
            case DateTimeOffsetSqlType dto:
                writer.WriteByte(0x2B);
                writer.WriteByte((byte)dto.precision);
                break;
            case SmallDateTimeSqlType:
                writer.WriteByte(0x6F);
                writer.WriteByte(4);
                break;
            case DateTimeSqlType:
                writer.WriteByte(0x6F);
                writer.WriteByte(8);
                break;
            case VarcharSqlType v:
                writer.WriteByte(0xA7);
                writer.WriteUInt16(VariableMaxLength(v.length, 8000));
                TdsCollationCodec.For(v.Collation).Write(writer);
                break;
            case CharSqlType c:
                writer.WriteByte(0xAF);
                writer.WriteUInt16(VariableMaxLength(c.length, 8000));
                TdsCollationCodec.For(c.Collation).Write(writer);
                break;
            case NVarcharSqlType nv:
                writer.WriteByte(0xE7);
                writer.WriteUInt16(NationalMaxLength(nv.length));
                TdsCollationCodec.For(nv.Collation).Write(writer);
                break;
            case SystemNameSqlType sysname:
                writer.WriteByte(0xE7);
                writer.WriteUInt16(256);
                TdsCollationCodec.For(sysname.Collation).Write(writer);
                break;
            case NCharSqlType nc:
                writer.WriteByte(0xEF);
                writer.WriteUInt16(NationalMaxLength(nc.length));
                TdsCollationCodec.For(nc.Collation).Write(writer);
                break;
            case VarbinarySqlType vb:
                writer.WriteByte(0xA5);
                writer.WriteUInt16(VariableMaxLength(vb.length, 8000));
                break;
            case BinarySqlType b:
                writer.WriteByte(0xAD);
                writer.WriteUInt16(VariableMaxLength(b.length, 8000));
                break;
            case RowVersionSqlType:
                writer.WriteByte(0xAD);
                writer.WriteUInt16(8);
                break;
            case XmlSqlType:
                writer.WriteByte(0xF1);
                writer.WriteByte(0);
                break;
            case VectorSqlType vector when IsNativeVector(writer, vector):
                // The native type a vector-aware client negotiated: the byte
                // length of the stored form (8-byte header and four bytes an
                // element) and the element type, 0 for float32 (captured
                // 2026-10-02 against SQL Server 2025 through SqlClient 7.0.2).
                writer.WriteByte(0xF5);
                writer.WriteUInt16(checked((ushort)(VectorSqlType.HeaderLength + (vector.dimensions * 4))));
                writer.WriteByte(0);
                break;
            case VectorSqlType:
                // A client without vector support — and any float16 vector,
                // which real sends as text even to a vector-aware one — gets
                // varchar(max) holding the text form, collated
                // Latin1_General_100_BIN2_UTF8 (probed 2026-09-26 against SQL
                // Server 2025 through SqlClient 5.1).
                writer.WriteByte(0xA7);
                writer.WriteUInt16(0xFFFF);
                TdsCollationCodec.For(VectorWireCollation).Write(writer);
                break;
            case JsonSqlType when writer.NativeJson:
                // The native json type is the type byte alone (captured
                // 2026-10-02 against SQL Server 2025 through SqlClient 7.0.2).
                writer.WriteByte(0xF4);
                break;
            case JsonSqlType:
                // Without json support negotiated, real's down-level form for a
                // TDS 7.4 client is the same varchar(max) collated
                // Latin1_General_100_BIN2_UTF8, per the json data type's own
                // documentation.
                writer.WriteByte(0xA7);
                writer.WriteUInt16(0xFFFF);
                TdsCollationCodec.For(VectorWireCollation).Write(writer);
                break;
            case SqlVariantSqlType:
                // SSVARIANTTYPE: a LONGLEN type whose TYPE_INFO is the type
                // byte plus a 4-byte max length (8009 = 8000 data bytes + the
                // 9-byte inner-type header cap). MS-TDS 2.2.5.4.3 / 2.2.5.5.3.
                writer.WriteByte(0x62);
                writer.WriteUInt32(8009);
                break;
            case SpatialSqlType spatial:
                // UDTTYPE (MS-TDS 2.2.5.5.2): a PLP type whose TYPE_INFO is a
                // ushort max-byte-size (0xFFFF = max) then the three B_VARCHAR
                // names (db / schema / type) and the US_VARCHAR assembly-
                // qualified type name — the db being the session's current one
                // (captured against SQL Server 2025, 2026-09-26). Probe-confirmed
                // against SQL Server 2025 (2026-07-16).
                writer.WriteByte(0xF0);
                writer.WriteUInt16(0xFFFF);
                writer.WriteBVarchar(databaseName);
                writer.WriteBVarchar("sys");
                writer.WriteBVarchar(spatial.SqlServerName);
                writer.WriteUsVarchar(SpatialAssemblyQualifiedName(spatial));
                break;
            case ClrUdtSqlType udt:
                // UDTTYPE (MS-TDS 2.2.5.5.2) for a CLR user-defined type: its
                // MaxByteSize (0xFFFF for unlimited), the type's own database /
                // schema / name and its assembly-qualified class name, which a
                // client loads to materialize the value.
                writer.WriteByte(0xF0);
                writer.WriteUInt16(udt.Udt.MaxByteSize < 0 ? (ushort)0xFFFF : (ushort)udt.Udt.MaxByteSize);
                writer.WriteBVarchar(udt.Udt.Schema.Database.Name);
                writer.WriteBVarchar(udt.Udt.Schema.Name);
                writer.WriteBVarchar(udt.Udt.Name);
                writer.WriteUsVarchar(udt.Udt.AssemblyQualifiedName);
                break;
            case HierarchyIdSqlType:
                // UDTTYPE (MS-TDS 2.2.5.5.2), the same shape as the spatial arm
                // above but with hierarchyid's fixed 892-byte max size (not the
                // 0xFFFF max sentinel) and the SqlHierarchyId assembly-qualified
                // name. Probe-confirmed against SQL Server 2025 (2026-07-16:
                // GetSchemaTable ColumnSize = 892, UdtAssemblyQualifiedName as
                // below), with the same session-database db name.
                writer.WriteByte(0xF0);
                writer.WriteUInt16(892);
                writer.WriteBVarchar(databaseName);
                writer.WriteBVarchar("sys");
                writer.WriteBVarchar("hierarchyid");
                writer.WriteUsVarchar(HierarchyIdAssemblyQualifiedName);
                break;
            case TextSqlType tx:
                // TEXTTYPE (MS-TDS 2.2.5.4.2): LONGLEN max size 0x7FFFFFFF, the
                // 5-byte collation, then the TableName field these legacy LOB
                // types uniquely carry. Probe-captured 2026-07-19.
                writer.WriteByte(0x23);
                writer.WriteUInt32(0x7FFFFFFF);
                TdsCollationCodec.For(tx.Collation).Write(writer);
                WriteLegacyLobTableName(writer);
                break;
            case NTextSqlType nx:
                // NTEXTTYPE: identical shape to TEXTTYPE but LONGLEN max size
                // 0x7FFFFFFE (the value real sends for ntext).
                writer.WriteByte(0x63);
                writer.WriteUInt32(0x7FFFFFFE);
                TdsCollationCodec.For(nx.Collation).Write(writer);
                WriteLegacyLobTableName(writer);
                break;
            case ImageSqlType:
                // IMAGETYPE: LONGLEN max size 0x7FFFFFFF then TableName — no
                // collation (binary).
                writer.WriteByte(0x22);
                writer.WriteUInt32(0x7FFFFFFF);
                WriteLegacyLobTableName(writer);
                break;
            default:
                throw new NotSupportedException($"The network listener does not support '{type.SqlServerName}' result columns.");
        }
    }

    private static void WriteValue(TdsTokenWriter writer, SqlType type, SqlValue value)
    {
        if (WireType(writer, type) is NVarcharSqlType wire && !ReferenceEquals(wire, type))
        {
            value = WireValue(type, wire, value);
            type = wire;
        }
        else if (type is EncryptedSqlType encrypted)
        {
            type = encrypted.Carrier;
        }
        switch (type)
        {
            case TinyIntSqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(1);
                writer.WriteByte(value.AsByte);
                break;
            case SmallIntSqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(2);
                writer.WriteUInt16((ushort)value.AsInt16);
                break;
            case Int32SqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(4);
                writer.WriteInt32(value.AsInt32);
                break;
            case BigIntSqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(8);
                writer.WriteInt64(value.AsInt64);
                break;
            case BitSqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(1);
                writer.WriteByte(value.AsBoolean ? (byte)1 : (byte)0);
                break;
            case RealSqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(4);
                writer.WriteUInt32(BitConverter.SingleToUInt32Bits(value.AsSingle));
                break;
            case FloatSqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(8);
                writer.WriteUInt64(BitConverter.DoubleToUInt64Bits(value.AsDouble));
                break;
            case SmallMoneySqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(4);
                writer.WriteInt32((int)value.AsMoneyScaledUnits);
                break;
            case MoneySqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(8);
                var scaled = value.AsMoneyScaledUnits;
                writer.WriteInt32((int)(scaled >> 32));
                writer.WriteUInt32((uint)scaled);
                break;
            case DecimalSqlType d:
                WriteDecimal(writer, d, value);
                break;
            case UniqueIdentifierSqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(16);
                Span<byte> guid = stackalloc byte[16];
                _ = value.AsGuid.TryWriteBytes(guid);
                writer.WriteBytes(guid);
                break;
            case DateSqlType:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(3);
                WriteThreeByteDays(writer, value.AsDate.DayNumber);
                break;
            case TimeSqlType t:
                if (WroteByteLengthNull(writer, value))
                    break;

                writer.WriteByte(TimeValueBytes(t.precision));
                WriteScaledTime(writer, value.AsTime.Ticks, t.precision);
                break;
            case DateTime2SqlType d2:
                {
                    if (WroteByteLengthNull(writer, value))
                        break;

                    writer.WriteByte((byte)(TimeValueBytes(d2.precision) + 3));
                    var dt = value.AsDateTime2;
                    WriteScaledTime(writer, dt.TimeOfDay.Ticks, d2.precision);
                    WriteThreeByteDays(writer, DateOnly.FromDateTime(dt).DayNumber);
                    break;
                }

            case DateTimeOffsetSqlType dto:
                {
                    if (WroteByteLengthNull(writer, value))
                        break;

                    writer.WriteByte((byte)(TimeValueBytes(dto.precision) + 5));
                    var dtoValue = value.AsDateTimeOffset;
                    var utc = dtoValue.UtcDateTime;
                    WriteScaledTime(writer, utc.TimeOfDay.Ticks, dto.precision);
                    WriteThreeByteDays(writer, DateOnly.FromDateTime(utc).DayNumber);
                    writer.WriteUInt16((ushort)(short)dtoValue.Offset.TotalMinutes);
                    break;
                }

            case SmallDateTimeSqlType:
                {
                    if (WroteByteLengthNull(writer, value))
                        break;

                    writer.WriteByte(4);
                    var dt = value.AsSmallDateTime;
                    writer.WriteUInt16((ushort)(dt.Date - Epoch1900).Days);
                    writer.WriteUInt16((ushort)((dt.Hour * 60) + dt.Minute));
                    break;
                }

            case DateTimeSqlType:
                {
                    if (WroteByteLengthNull(writer, value))
                        break;

                    writer.WriteByte(8);
                    var dt = value.AsDateTime;
                    var days = (dt.Date - Epoch1900).Days;
                    var thirds = (uint)(((dt.TimeOfDay.Ticks * 3) + 50_000) / 100_000);
                    if (thirds == 25_920_000)
                    {
                        days++;
                        thirds = 0;
                    }

                    writer.WriteInt32(days);
                    writer.WriteUInt32(thirds);
                    break;
                }

            case VarcharSqlType v:
                WriteSingleByteString(writer, v.Collation, v.length, value);
                break;
            case CharSqlType c:
                WriteSingleByteString(writer, c.Collation, c.length, value);
                break;
            case NVarcharSqlType nv:
                WriteNationalString(writer, nv.length, value);
                break;
            case SystemNameSqlType:
                WriteNationalString(writer, 128, value);
                break;
            case NCharSqlType nc:
                WriteNationalString(writer, nc.length, value);
                break;
            case VarbinarySqlType vb:
                WriteBinary(writer, vb.length, value);
                break;
            case BinarySqlType b:
                WriteBinary(writer, b.length, value);
                break;
            case RowVersionSqlType:
                WriteBinary(writer, 8, value);
                break;
            case XmlSqlType:
                if (value.IsNull)
                    writer.WriteUInt64(ulong.MaxValue);
                else
                    WritePlpChunks(writer, SystemNameSqlType.Utf16LeBytes(value.AsString), statesLength: false, chunkMultiple: sizeof(char));
                break;
            case VectorSqlType vector when IsNativeVector(writer, vector):
                // USHORTLEN: the stored form itself, header included, or 0xFFFF.
                if (value.IsNull)
                {
                    writer.WriteUInt16(0xFFFF);
                }
                else
                {
                    var bytes = value.AsVectorBytes;
                    writer.WriteUInt16(checked((ushort)bytes.Length));
                    writer.WriteBytes(bytes);
                }
                break;
            case VectorSqlType:
                if (value.IsNull)
                    writer.WriteUInt64(ulong.MaxValue);
                else
                    WritePlpChunks(writer, System.Text.Encoding.UTF8.GetBytes(VectorSqlType.Format(value.AsVectorBytes)));
                break;
            case JsonSqlType:
                if (value.IsNull)
                    writer.WriteUInt64(ulong.MaxValue);
                else
                    WritePlpChunks(writer, System.Text.Encoding.UTF8.GetBytes(value.AsString), statesLength: false);
                break;
            case SqlVariantSqlType:
                WriteVariant(writer, value);
                break;
            case SpatialSqlType:
                if (value.IsNull)
                    writer.WriteUInt64(ulong.MaxValue);
                else
                    WritePlpChunks(writer, value.SpatialBytes);
                break;
            case HierarchyIdSqlType:
                if (value.IsNull)
                    writer.WriteUInt64(ulong.MaxValue);
                else
                    WritePlpChunks(writer, value.AsHierarchyIdBytes);
                break;
            case ClrUdtSqlType:
                if (value.IsNull)
                    writer.WriteUInt64(ulong.MaxValue);
                else
                    WritePlpChunks(writer, value.AsClrUdtBytes);
                break;
            case TextSqlType tx:
                WriteLegacyLob(writer, value.IsNull ? null : TdsCollationCodec.For(tx.Collation).WireEncoding.GetBytes(value.AsString));
                break;
            case NTextSqlType:
                WriteLegacyLob(writer, value.IsNull ? null : SystemNameSqlType.Utf16LeBytes(value.AsString));
                break;
            case ImageSqlType:
                WriteLegacyLob(writer, value.IsNull ? null : value.AsBytes);
                break;
            default:
                throw new NotSupportedException($"The network listener does not support '{type.SqlServerName}' result columns.");
        }
    }

    /// <summary>
    /// The TableName field carried only by the text / ntext / image TYPE_INFO
    /// (MS-TDS 2.2.7.4). Real SQL Server sends the value's base table as a
    /// <c>[schema, table]</c> (or <c>[schema, view]</c>) name; the simulator's
    /// result metadata does not thread per-column source-table identity, so it
    /// emits the single-empty-part form real uses for expression columns
    /// (e.g. <c>CAST(x AS text)</c>) — NumParts 1 plus one empty US_VARCHAR.
    /// Probe-captured 2026-07-19; SqlClient accepts it (the field surfaces only
    /// as the cosmetic <c>BaseTableName</c> in <c>GetSchemaTable</c>).
    /// </summary>
    private static void WriteLegacyLobTableName(TdsTokenWriter writer)
    {
        writer.WriteByte(1);
        writer.WriteUsVarchar(string.Empty);
    }

    /// <summary>
    /// Writes a text / ntext / image ROW value in the legacy in-band form
    /// (MS-TDS 2.2.5.5.1): a NULL is a single zero text-pointer-length byte; a
    /// non-NULL value is the 16-byte text pointer + 8-byte timestamp
    /// placeholders real sends, a 4-byte data length, then the raw data bytes
    /// (CP1252 for text, UTF-16LE for ntext, verbatim for image). The
    /// transport packetizes an oversize value transparently, so the data is
    /// written as one contiguous block. Probe-captured 2026-07-19.
    /// </summary>
    private static void WriteLegacyLob(TdsTokenWriter writer, byte[]? data)
    {
        if (data is null)
        {
            writer.WriteByte(0);
            return;
        }

        writer.WriteByte(16);
        writer.WriteBytes(LegacyLobTextPointer);
        writer.WriteBytes(LegacyLobTimestamp);
        writer.WriteUInt32((uint)data.Length);
        writer.WriteBytes(data);
    }

    /// <summary>
    /// Writes a <c>sql_variant</c> cell per MS-TDS 2.2.5.5.3: a 4-byte total
    /// length (0xFFFFFFFF for NULL) followed by the variant body — a 1-byte
    /// base-type token, a 1-byte property-byte count, the property bytes
    /// (collation + max length for strings, precision + scale for decimal,
    /// scale for the fractional temporal types), then the inner value's raw
    /// data bytes. The integer / bit / string / NULL forms the catalog surface
    /// produces are the oracle-verified subset; the remaining base types follow
    /// the same MS-TDS layout for completeness.
    /// </summary>
    private static void WriteVariant(TdsTokenWriter writer, SqlValue value)
    {
        // A NULL sql_variant is a zero total length: a non-NULL variant always
        // carries at least the 2-byte type + prop-count header, so SqlClient
        // reads length 0 as NULL (not the 0xFFFFFFFF charbin sentinel).
        if (value.IsNull)
        {
            writer.WriteUInt32(0);
            return;
        }

        var body = BuildVariantBody(value.AsVariantInner);
        writer.WriteUInt32((uint)body.Length);
        writer.WriteBytes(body);
    }

    private static byte[] BuildVariantBody(SqlValue inner)
    {
        var t = inner.Type;
        switch (t)
        {
            case BitSqlType: return [0x32, 0, inner.AsBoolean ? (byte)1 : (byte)0];
            case TinyIntSqlType: return [0x30, 0, inner.AsByte];
            case SmallIntSqlType:
                {
                    var body = NumericBody(0x34, 2);
                    BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(2), inner.AsInt16);
                    return body;
                }

            case Int32SqlType:
                {
                    var body = NumericBody(0x38, 4);
                    BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(2), inner.AsInt32);
                    return body;
                }

            case BigIntSqlType:
                {
                    var body = NumericBody(0x7F, 8);
                    BinaryPrimitives.WriteInt64LittleEndian(body.AsSpan(2), inner.AsInt64);
                    return body;
                }

            case RealSqlType:
                {
                    var body = NumericBody(0x3B, 4);
                    BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(2), BitConverter.SingleToUInt32Bits(inner.AsSingle));
                    return body;
                }

            case FloatSqlType:
                {
                    var body = NumericBody(0x3E, 8);
                    BinaryPrimitives.WriteUInt64LittleEndian(body.AsSpan(2), BitConverter.DoubleToUInt64Bits(inner.AsDouble));
                    return body;
                }

            case SmallMoneySqlType:
                {
                    var body = NumericBody(0x7A, 4);
                    BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(2), (int)inner.AsMoneyScaledUnits);
                    return body;
                }

            case MoneySqlType:
                {
                    var body = NumericBody(0x3C, 8);
                    var scaled = inner.AsMoneyScaledUnits;
                    BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(2, 4), (int)(scaled >> 32));
                    BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(6, 4), (uint)scaled);
                    return body;
                }

            case UniqueIdentifierSqlType:
                {
                    var body = NumericBody(0x24, 16);
                    _ = inner.AsGuid.TryWriteBytes(body.AsSpan(2));
                    return body;
                }

            case DateSqlType:
                {
                    var body = NumericBody(0x28, 3);
                    WriteThreeByteDaysSpan(body.AsSpan(2), inner.AsDate.DayNumber);
                    return body;
                }

            case SmallDateTimeSqlType:
                {
                    var body = NumericBody(0x3A, 4);
                    var dt = inner.AsSmallDateTime;
                    BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2, 2), (ushort)(dt.Date - Epoch1900).Days);
                    BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(4, 2), (ushort)((dt.Hour * 60) + dt.Minute));
                    return body;
                }

            case DateTimeSqlType:
                {
                    var body = NumericBody(0x3D, 8);
                    var dt = inner.AsDateTime;
                    var days = (dt.Date - Epoch1900).Days;
                    var thirds = (uint)(((dt.TimeOfDay.Ticks * 3) + 50_000) / 100_000);
                    if (thirds == 25_920_000)
                    {
                        days++;
                        thirds = 0;
                    }

                    BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(2, 4), days);
                    BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(6, 4), thirds);
                    return body;
                }

            case TimeSqlType tm: return ScaledTemporalVariantBody(0x29, tm.precision, TimeValueBytes(tm.precision), inner.AsTime.Ticks, dayNumber: null);
            case DateTime2SqlType dt2:
                {
                    var dt = inner.AsDateTime2;
                    return ScaledTemporalVariantBody(0x2A, dt2.precision, TimeValueBytes(dt2.precision) + DateValueBytes, dt.TimeOfDay.Ticks, DateOnly.FromDateTime(dt).DayNumber);
                }

            case DateTimeOffsetSqlType dto:
                {
                    var dtoValue = inner.AsDateTimeOffset;
                    var utc = dtoValue.UtcDateTime;
                    var body = ScaledTemporalVariantBody(0x2B, dto.precision, TimeValueBytes(dto.precision) + DateValueBytes + 2, utc.TimeOfDay.Ticks, DateOnly.FromDateTime(utc).DayNumber);
                    BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(body.Length - 2), (short)dtoValue.Offset.TotalMinutes);
                    return body;
                }

            case DecimalSqlType d: return BuildVariantDecimal(d, inner);
            case VarcharSqlType v: return BuildVariantString(0xA7, v.Collation, inner, national: false);
            case CharSqlType c: return BuildVariantString(0xAF, c.Collation, inner, national: false);
            case NVarcharSqlType nv: return BuildVariantString(0xE7, nv.Collation, inner, national: true);
            case SystemNameSqlType: return BuildVariantString(0xE7, null, inner, national: true);
            case NCharSqlType nc: return BuildVariantString(0xEF, nc.Collation, inner, national: true);
            case VarbinarySqlType: return BuildVariantBinary(0xA5, inner);
            case BinarySqlType: return BuildVariantBinary(0xAD, inner);
            default:
                throw new NotSupportedException($"sql_variant inner type '{t.SqlServerName}' has no wire encoding.");
        }
    }

    /// <summary>Width of the day-number field the dated temporal types carry after their time field.</summary>
    private const int DateValueBytes = 3;

    /// <summary>A variant body with a 0-property-byte header (type token + cbProps=0) sized for <paramref name="dataLength"/> data bytes.</summary>
    private static byte[] NumericBody(byte typeToken, int dataLength)
    {
        var body = new byte[2 + dataLength];
        body[0] = typeToken;
        body[1] = 0;
        return body;
    }

    /// <summary>
    /// A variant body for one of the scale-carrying temporal types: a 1-property
    /// header holding the scale, then the scaled time field, then — for the dated
    /// ones — the day number. <paramref name="dataLength"/> counts every data
    /// byte the type carries, day number and <c>datetimeoffset</c>'s trailing
    /// offset included, since the caller owns whatever follows the day number.
    /// </summary>
    private static byte[] ScaledTemporalVariantBody(byte typeToken, int scale, int dataLength, long timeTicks, int? dayNumber)
    {
        var body = new byte[3 + dataLength];
        body[0] = typeToken;
        body[1] = 1;
        body[2] = (byte)scale;
        var data = body.AsSpan(3);
        var timeBytes = TimeValueBytes(scale);
        WriteScaledTimeSpan(data[..timeBytes], timeTicks, scale);
        if (dayNumber is { } dn)
            WriteThreeByteDaysSpan(data.Slice(timeBytes, DateValueBytes), dn);
        return body;
    }

    private static byte[] BuildVariantString(byte typeToken, Collation? collation, SqlValue inner, bool national)
    {
        var codec = TdsCollationCodec.For(collation);
        var data = national
            ? SystemNameSqlType.Utf16LeBytes(inner.AsString)
            : codec.WireEncoding.GetBytes(inner.AsString);
        var body = new byte[2 + 7 + data.Length];
        body[0] = typeToken;
        body[1] = 7;
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(2, 4), codec.Info);
        body[6] = codec.SortId;
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(7, 2), (ushort)Math.Clamp(data.Length, national ? 2 : 1, 8000));
        data.CopyTo(body.AsSpan(9));
        return body;
    }

    private static byte[] BuildVariantBinary(byte typeToken, SqlValue inner)
    {
        var data = inner.AsBytes;
        var body = new byte[2 + 2 + data.Length];
        body[0] = typeToken;
        body[1] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2, 2), (ushort)Math.Clamp(data.Length, 1, 8000));
        data.CopyTo(body.AsSpan(4));
        return body;
    }

    private static byte[] BuildVariantDecimal(DecimalSqlType type, SqlValue inner)
    {
        // Server-sent variant decimal data is always 1 sign byte + a 16-byte
        // magnitude regardless of precision (probe-captured 2026-07-19 in both
        // a result column and a RETURNVALUE; RPC *request* decimals are the
        // precision-width exception, on the decode side). SqlClient's row
        // reader tolerates a narrower magnitude but its RETURNVALUE reader
        // reads the fixed 17 and desyncs on anything shorter.
        const int magnitudeBytes = 16;
        // 2 prop bytes (precision, scale); data = 1 sign byte + magnitude.
        var body = new byte[2 + 2 + 1 + magnitudeBytes];
        body[0] = 0x6A;
        body[1] = 2;
        body[2] = type.precision;
        body[3] = type.scale;

        var number = AtDeclaredScale(inner.AsDecimal38, type);
        body[4] = number.IsNegative ? (byte)0 : (byte)1;
        BinaryPrimitives.WriteUInt128LittleEndian(body.AsSpan(5, magnitudeBytes), number.Magnitude);
        return body;
    }

    private static void WriteScaledTimeSpan(Span<byte> destination, long ticks, int scale)
    {
        var units = ticks;
        for (var i = scale; i < 7; i++)
            units /= 10;
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = (byte)units;
            units >>= 8;
        }
    }

    private static void WriteThreeByteDaysSpan(Span<byte> destination, int dayNumber)
    {
        destination[0] = (byte)dayNumber;
        destination[1] = (byte)(dayNumber >> 8);
        destination[2] = (byte)(dayNumber >> 16);
    }

    private static bool WroteByteLengthNull(TdsTokenWriter writer, SqlValue value)
    {
        if (!value.IsNull)
            return false;

        writer.WriteByte(0);
        return true;
    }

    private static void WriteDecimal(TdsTokenWriter writer, DecimalSqlType type, SqlValue value)
    {
        if (WroteByteLengthNull(writer, value))
            return;

        var magnitudeBytes = MagnitudeBytes(type.precision);
        writer.WriteByte((byte)(magnitudeBytes + 1));

        var number = AtDeclaredScale(value.AsDecimal38, type);
        writer.WriteByte(number.IsNegative ? (byte)0 : (byte)1);

        Span<byte> raw = stackalloc byte[16];
        BinaryPrimitives.WriteUInt128LittleEndian(raw, number.Magnitude);
        writer.WriteBytes(raw[..magnitudeBytes]);
    }

    /// <summary>
    /// The value restated at the column's declared scale, which is what the
    /// wire mantissa is: the 38-digit magnitude little-endian behind a sign
    /// byte, with no rescaling left to do once the value carries the scale the
    /// metadata announced.
    /// </summary>
    private static Decimal38 AtDeclaredScale(in Decimal38 value, DecimalSqlType type) =>
        value.Scale == type.scale ? value
        : Decimal38.TryRescale(value, type.precision, type.scale, out var restated) ? restated
        : throw new OverflowException($"decimal({type.precision}, {type.scale}) value does not fit its wire width.");

    private static void WriteSingleByteString(TdsTokenWriter writer, Collation? collation, short declaredLength, SqlValue value)
    {
        var codec = TdsCollationCodec.For(collation);
        if (declaredLength == SqlType.MaxLengthSentinel)
        {
            if (value.IsNull)
                writer.WriteUInt64(ulong.MaxValue);
            else
                WritePlpChunks(writer, codec.WireEncoding.GetBytes(value.AsString));
            return;
        }

        if (value.IsNull)
        {
            writer.WriteUInt16(0xFFFF);
            return;
        }

        var bytes = codec.WireEncoding.GetBytes(value.AsString);
        writer.WriteUInt16(BoundedWireLength(bytes.Length));
        writer.WriteBytes(bytes);
    }

    private static void WriteNationalString(TdsTokenWriter writer, short declaredLength, SqlValue value)
    {
        if (declaredLength == SqlType.MaxLengthSentinel)
        {
            if (value.IsNull)
                writer.WriteUInt64(ulong.MaxValue);
            else
                WritePlpChunks(writer, SystemNameSqlType.Utf16LeBytes(value.AsString));
            return;
        }

        if (value.IsNull)
        {
            writer.WriteUInt16(0xFFFF);
            return;
        }

        var text = value.AsString;
        writer.WriteUInt16(BoundedWireLength(text.Length * 2));
        writer.WriteUcs2(text);
    }

    private static void WriteBinary(TdsTokenWriter writer, short declaredLength, SqlValue value)
    {
        if (declaredLength == SqlType.MaxLengthSentinel)
        {
            if (value.IsNull)
                writer.WriteUInt64(ulong.MaxValue);
            else
                WritePlpChunks(writer, value.AsBytes);
            return;
        }

        if (value.IsNull)
        {
            writer.WriteUInt16(0xFFFF);
            return;
        }

        var bytes = value.AsBytes;
        writer.WriteUInt16(BoundedWireLength(bytes.Length));
        writer.WriteBytes(bytes);
    }

    /// <summary>
    /// The 2-byte length prefix for a bounded (non-MAX) string / binary value.
    /// An oversize value here would be a wire-encoding impossibility for the
    /// declared bounded type; throw <see cref="InvalidDataException"/> — the
    /// one exception type <c>TdsSession.RunAsync</c>'s catch boundary treats as
    /// a clean session end — rather than letting an unchecked
    /// <see cref="OverflowException"/> escape and kill the session as a silent
    /// transport error. In practice the engine clamps values to their declared
    /// bounds, so this fires only for a scalar mistyped as bounded-instead-of-
    /// MAX (the class of bug that made OBJECT_DEFINITION's ~250 KB result crash
    /// the session before it was retyped <see cref="SqlType.NVarcharMax"/>).
    /// </summary>
    private static ushort BoundedWireLength(int byteLength) =>
        byteLength > ushort.MaxValue
            ? throw new InvalidDataException(
                $"A bounded string/binary value of {byteLength} bytes exceeds the {ushort.MaxValue}-byte wire limit for its declared type; a MAX type is required to stream it.")
            : (ushort)byteLength;

    /// <summary>
    /// PLP: total length, or that it is unknown as real sends <c>xml</c> and
    /// <c>json</c>, chunks each ending where its packet does, zero
    /// terminator. SqlClient relies on the chunks ending so, as real's do
    /// (probed 2026-12-27 against SQL Server 2025): within a chunk it misreads
    /// a character that two packets share once they arrive apart, which TLS
    /// hides by handing it whole packets. It relies too on a chunk's length
    /// having some of the chunk behind it in its packet: real sends a packet
    /// short rather than end it on a length, or on the terminator's last byte
    /// (probed 2026-12-28 over every room from one byte to twelve).
    /// </summary>
    private static void WritePlpChunks(TdsTokenWriter writer, byte[] bytes, bool statesLength = true, int chunkMultiple = 1)
    {
        const ulong unknownLength = ulong.MaxValue - 1;
        const int leastRoomForChunk = sizeof(uint) + 2;
        const int leastRoomForTerminator = sizeof(uint) + 1;
        writer.WriteUInt64(statesLength ? (ulong)bytes.Length : unknownLength);
        for (var sent = 0; sent < bytes.Length;)
        {
            writer.EndPacketShortOf(leastRoomForChunk);
            var room = writer.RoomInPacket() - sizeof(uint);
            var chunk = Math.Min(room - (room % chunkMultiple), bytes.Length - sent);
            writer.WriteUInt32((uint)chunk);
            writer.WriteBytes(bytes.AsSpan(sent, chunk));
            sent += chunk;
        }

        writer.EndPacketShortOf(leastRoomForTerminator);
        writer.WriteUInt32(0);
    }

    private static ushort VariableMaxLength(short declaredLength, int fallback) =>
        declaredLength == SqlType.MaxLengthSentinel
            ? (ushort)0xFFFF
            : declaredLength > 0 ? (ushort)declaredLength : (ushort)fallback;

    private static ushort NationalMaxLength(short declaredChars) =>
        declaredChars == SqlType.MaxLengthSentinel
            ? (ushort)0xFFFF
            : declaredChars > 0 ? (ushort)(declaredChars * 2) : (ushort)8000;

    private static byte TimeValueBytes(int scale) => scale <= 2 ? (byte)3 : scale <= 4 ? (byte)4 : (byte)5;

    private static void WriteScaledTime(TdsTokenWriter writer, long ticks, int scale)
    {
        var units = ticks;
        for (var i = scale; i < 7; i++)
            units /= 10;

        var bytes = TimeValueBytes(scale);
        for (var i = 0; i < bytes; i++)
        {
            writer.WriteByte((byte)units);
            units >>= 8;
        }
    }

    private static void WriteThreeByteDays(TdsTokenWriter writer, int dayNumber)
    {
        writer.WriteByte((byte)dayNumber);
        writer.WriteByte((byte)(dayNumber >> 8));
        writer.WriteByte((byte)(dayNumber >> 16));
    }

    private static int MagnitudeBytes(byte precision) => precision <= 9 ? 4 : precision <= 19 ? 8 : precision <= 28 ? 12 : 16;

    /// <summary>
    /// The assembly-qualified CLR type name a UDT COLMETADATA advertises for a
    /// spatial column — the string SqlClient exposes as
    /// <c>UdtAssemblyQualifiedName</c> and uses to locate
    /// <c>Microsoft.SqlServer.Types</c>. When that assembly is absent (the
    /// common DacFx case) SqlClient returns the raw serialization bytes via
    /// <c>GetSqlBytes</c> / <c>GetBytes</c>. Version/token match SQL Server 2025
    /// (probed 2026-07-16).
    /// </summary>
    internal static string SpatialAssemblyQualifiedName(SpatialSqlType type)
    {
        const string tail = ", Microsoft.SqlServer.Types, Version=11.0.0.0, Culture=neutral, PublicKeyToken=89845dcd8080cc91";
        return type is GeographySqlType
            ? "Microsoft.SqlServer.Types.SqlGeography" + tail
            : "Microsoft.SqlServer.Types.SqlGeometry" + tail;
    }

    /// <summary>The collation of the <c>varchar(max)</c> a vector or json column travels as.</summary>
    private static readonly Collation VectorWireCollation = Collation.Get("Latin1_General_100_BIN2_UTF8");

    /// <summary>
    /// The assembly-qualified CLR type name a hierarchyid UDT COLMETADATA
    /// advertises — the string SqlClient exposes as
    /// <c>UdtAssemblyQualifiedName</c>. With <c>Microsoft.SqlServer.Types</c>
    /// absent (the DacFx case) SqlClient hands back the raw OrdPath bytes via
    /// <c>GetSqlBytes</c> / <c>GetBytes</c>. Version/token probe-matched to SQL
    /// Server 2025 (2026-07-16).
    /// </summary>
    internal const string HierarchyIdAssemblyQualifiedName =
        "Microsoft.SqlServer.Types.SqlHierarchyId, Microsoft.SqlServer.Types, Version=11.0.0.0, Culture=neutral, PublicKeyToken=89845dcd8080cc91";
}
