using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Network;

/// <summary>
/// Decodes the <c>BulkLoadBCP</c> token stream (MS-TDS §2.2.6.4, packet type
/// 7) SqlClient's <c>SqlBulkCopy</c> sends after an <c>INSERT BULK</c> batch:
/// a COLMETADATA token declaring the column TYPE_INFO, then a run of ROW
/// tokens carrying values in the same wire encoding <see cref="TdsTypeCodec"/>
/// writes for result rows, terminated by a DONE token. The per-column TYPE_INFO
/// and per-value decode are the shared <see cref="TdsColumnDecoder"/> (also
/// driving table-valued-parameter rows); this file owns only the bulk framing.
/// </summary>
internal static class TdsBulkLoadReader
{
    /// <summary>
    /// Parses the COLMETADATA + ROW stream into a per-row array of values,
    /// each row in COLMETADATA (= <c>INSERT BULK</c> column-list) order, which
    /// is that of <paramref name="plan"/>'s columns. SqlClient
    /// sends a <c>json</c> column's text as a <c>varchar(max)</c> of no
    /// collation, holding UTF-8. A client that negotiated column encryption
    /// (<paramref name="columnEncryption"/>) puts the keys and each encrypted
    /// column's encryption in the metadata, as the server does in a result's.
    /// </summary>
    public static List<SqlValue[]> ReadRows(byte[] payload, BulkInsertPlan plan, SimulatedDbConnection connection, bool columnEncryption)
    {
        var targets = plan.TargetColumns;
        var reader = new TdsValueReader(payload);
        var token = reader.ReadByte();
        if (token != Tds.TokenColMetadata)
            throw new InvalidDataException($"A bulk-load stream must begin with COLMETADATA (0x81); found 0x{token:X2}.");

        var columnCount = reader.ReadUInt16();
        var columns = new TdsColumnDecoder.Column[columnCount];
        var encrypted = new EncryptedSqlType?[columnCount];
        if (columnEncryption)
            TdsColumnDecoder.SkipColumnKeys(reader);
        for (var i = 0; i < columnCount; i++)
        {
            _ = reader.ReadUInt32(); // UserType
            var flags = reader.ReadUInt16();
            columns[i] = TdsColumnDecoder.ReadColumnMetadata(reader, connection);
            if ((flags & 0x0800) != 0)
                encrypted[i] = TdsColumnDecoder.ReadColumnEncryption(reader, connection, i < targets.Length ? targets[i] : null);
            // Ciphertext the client passes on as the bytes it is (SqlClient's
            // AllowEncryptedValueModifications).
            else if (i < targets.Length && targets[i].Type is EncryptedSqlType target)
                encrypted[i] = plan.TakesCiphertext && columns[i].IsBinary ? target : throw SimulatedSqlException.BulkLoadColumnTypeInvalid(i + 1);
            columns[i].BulkOrdinal = i + 1;
            columns[i].ReadsJson = i < targets.Length && targets[i].Type is JsonSqlType;
            _ = reader.ReadUcs2(reader.ReadByte()); // ColName (B_VARCHAR, empty in bulk)
        }

        var rows = new List<SqlValue[]>();
        while (!reader.AtEnd)
        {
            var rowToken = reader.ReadByte();
            if (rowToken == Tds.TokenRow)
            {
                var values = new SqlValue[columnCount];
                for (var i = 0; i < columnCount; i++)
                {
                    var value = columns[i].ReadValue(reader);
                    values[i] = encrypted[i] is { } type ? value.IsNull ? SqlValue.Null(type) : SqlValue.FromCiphertext(type, value.AsBytes) : value;
                }
                rows.Add(values);
                continue;
            }

            // DONE / DONEINPROC / DONEPROC terminate the stream.
            if (rowToken is Tds.TokenDone or Tds.TokenDoneInProc or Tds.TokenDoneProc)
                break;

            throw new InvalidDataException($"Unexpected token 0x{rowToken:X2} in a bulk-load ROW stream.");
        }

        return rows;
    }
}
