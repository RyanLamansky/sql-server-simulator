namespace SqlServerSimulator.Network;

/// <summary>
/// Decodes a table-valued parameter (RPC parameter type <c>0xF3</c>, MS-TDS
/// §2.2.5.5.5): the type's name in three parts, the columns as the client
/// declares them or the mark of a NULL table, metadata about how the rows are
/// sorted, and the rows, each holding a value in the encoding
/// <see cref="TdsColumnDecoder"/> reads for every column but those left to the
/// server's default.
/// </summary>
internal static class TdsTableValuedParameterReader
{
    /// <summary>In place of a column count: the table is NULL, and no columns follow.</summary>
    private const ushort NullTable = 0xFFFF;

    /// <summary>The column flag of one whose values the client leaves out, for the server's default.</summary>
    private const ushort DefaultColumn = 0x200;

    private const byte TvpEndToken = 0x00;
    private const byte TvpRowToken = 0x01;
    private const byte TvpOrderUnique = 0x10;
    private const byte TvpColumnOrdering = 0x11;

    /// <summary>Reads what follows the parameter's type token, up to and including the token that ends its rows.</summary>
    public static TableValuedParameterData Read(TdsValueReader reader, SimulatedDbConnection connection)
    {
        var typeName = "";
        for (var part = 0; part < 3; part++)
        {
            var name = ReadBVarchar(reader);
            if (name.Length != 0 || typeName.Length != 0)
                typeName += (typeName.Length == 0 ? "" : ".") + (name.Length == 0 ? "" : Simulation.QuoteName(name));
        }

        var columnCount = reader.ReadUInt16();
        var isNull = columnCount == NullTable;
        var columns = new TdsColumnDecoder.Column[isNull ? 0 : columnCount];
        var defaulted = new bool[columns.Length];
        for (var i = 0; i < columns.Length; i++)
        {
            _ = reader.ReadUInt32(); // UserType
            defaulted[i] = (reader.ReadUInt16() & DefaultColumn) != 0;
            columns[i] = TdsColumnDecoder.ReadColumnMetadata(reader, connection);
            _ = ReadBVarchar(reader); // ColName: columns bind by position
        }

        byte token;
        while ((token = reader.ReadByte()) != TvpEndToken)
        {
            switch (token)
            {
                case TvpOrderUnique:
                    // How a SqlMetaData says the rows are sorted, or a column's
                    // values distinct. Real takes rows that aren't (probed
                    // 2026-12-27 against SQL Server 2025), so nothing rests on it.
                    for (var left = reader.ReadUInt16(); left > 0; left--)
                    {
                        _ = reader.ReadUInt16(); // column
                        _ = reader.ReadByte(); // direction and uniqueness
                    }
                    break;
                case TvpColumnOrdering:
                    throw new NotSupportedException("The network listener doesn't decode a table-valued parameter whose columns come in another order than its type's (TVP_COLUMN_ORDERING).");
                default:
                    throw new InvalidDataException($"Unexpected token 0x{token:X2} in table-valued-parameter column metadata.");
            }
        }

        var rows = new List<Storage.SqlValue[]>();
        while ((token = reader.ReadByte()) != TvpEndToken)
        {
            if (token != TvpRowToken)
                throw new InvalidDataException($"Unexpected token 0x{token:X2} in a table-valued-parameter ROW stream.");

            var row = new Storage.SqlValue[columns.Length];
            for (var i = 0; i < columns.Length; i++)
            {
                if (defaulted[i])
                    continue;
                try
                {
                    row[i] = columns[i].ReadValue(reader);
                }
                catch (FormatException)
                {
                    throw SimulatedSqlException.TableValuedParameterValueInvalid(rows.Count + 1, i + 1, Storage.SqlType.SqlVariant);
                }
            }
            rows.Add(row);
        }

        return new TableValuedParameterData(typeName, isNull, Array.ConvertAll(columns, column => column.TypeOrNull(connection.CurrentDatabase.Collation)), defaulted, rows);
    }

    private static string ReadBVarchar(TdsValueReader reader) => reader.ReadUcs2(reader.ReadByte());
}
