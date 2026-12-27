using System.Data;
using System.Data.Common;

namespace SqlServerSimulator;

/// <summary>
/// A result set's column, of its row in the schema table: what SqlClient's
/// reader answers from <c>GetColumnSchema</c>, which leaves out where a column
/// comes from unless the result was read for that.
/// </summary>
internal sealed class SimulatedDbColumn : DbColumn
{
    public SimulatedDbColumn(DataRow row, bool browse)
    {
        this.ColumnName = (string)row["ColumnName"];
        this.ColumnOrdinal = (int)row["ColumnOrdinal"];
        this.ColumnSize = (int)row["ColumnSize"];
        this.NumericPrecision = (short)row["NumericPrecision"];
        this.NumericScale = (short)row["NumericScale"];
        this.DataType = row["DataType"] as Type;
        this.DataTypeName = (string)row["DataTypeName"];
        this.UdtAssemblyQualifiedName = row["UdtAssemblyQualifiedName"] as string;
        this.AllowDBNull = (bool)row["AllowDBNull"];
        this.IsAutoIncrement = (bool)row["IsAutoIncrement"];
        this.IsIdentity = (bool)row["IsIdentity"];
        this.IsLong = (bool)row["IsLong"];
        this.IsReadOnly = (bool)row["IsReadOnly"];
        this.IsUnique = (bool)row["IsUnique"];
        if (!browse)
            return;
        this.IsAliased = (bool)row["IsAliased"];
        this.IsExpression = (bool)row["IsExpression"];
        this.IsHidden = (bool)row["IsHidden"];
        this.IsKey = (bool)row["IsKey"];
        this.BaseColumnName = row["BaseColumnName"] as string;
        this.BaseTableName = row["BaseTableName"] as string;
        this.BaseSchemaName = row["BaseSchemaName"] as string;
    }
}
