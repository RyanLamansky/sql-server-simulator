using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

/// <summary>
/// A table-valued parameter as the TDS endpoint decoded it (RPC parameter type
/// <c>0xF3</c>), carried on <see cref="SimulatedDbParameter.Value"/> for
/// <see cref="TableValuedParameterBinding"/>. Each cell has the type the client
/// declared its column with, and is converted to the table type's column as its
/// row goes in, so text under an <c>int</c> column is Msg 245.
/// </summary>
internal sealed class TableValuedParameterData(string typeName, bool isNull, bool[] defaulted, List<SqlValue[]> rows)
{
    /// <summary>The table type's name as the client sent it, each part bracketed; empty where it left that to the procedure.</summary>
    public readonly string TypeName = typeName;

    /// <summary>Whether the client sent NULL, which describes no columns and is a table of no rows.</summary>
    public readonly bool IsNull = isNull;

    /// <summary>For each column, whether the client leaves its values to the server's default.</summary>
    public readonly bool[] Defaulted = defaulted;

    /// <summary>The rows, each a value for every column the client declared, a defaulted one's unset.</summary>
    public readonly List<SqlValue[]> Rows = rows;
}
