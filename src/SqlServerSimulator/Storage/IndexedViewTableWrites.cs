using SqlServerSimulator.Schemas;

namespace SqlServerSimulator.Storage;

/// <summary>
/// What a statement wrote of one table that has indexed views, for its views'
/// unique keys to be judged by (<c>Simulation.EnforceNotedIndexedViews</c>).
/// </summary>
internal sealed class IndexedViewTableWrites
{
    /// <summary>Each row written, as the statement found it and left it: null where it inserted or deleted it.</summary>
    public readonly Dictionary<(int Page, int Slot), (SqlValue[]? Before, SqlValue[]? After)> Rows = [];

    /// <summary>The columns an update assigned, by full-row position.</summary>
    public readonly HashSet<int> AssignedColumns = [];

    /// <summary>
    /// The rows whose write touches <paramref name="view"/>: one inserted or
    /// deleted, or updated in a column the view's body reads. Real maintains the
    /// view for one that assigns such a column what it held, and passes the view
    /// by for one that assigns only others (probed 2026-12-28 against SQL Server
    /// 2025).
    /// </summary>
    public Dictionary<(int Page, int Slot), (SqlValue[]? Before, SqlValue[]? After)> Touching(View view, HeapTable table)
    {
        if (!view.ReadBaseColumns.TryGetValue(table, out var names))
            return this.Rows;
        var read = new List<int>(names.Length);
        for (var i = 0; i < table.Columns.Length; i++)
        {
            if (Array.IndexOf(names, table.Columns[i].Name) >= 0)
                read.Add(i);
        }
        if (read.Exists(this.AssignedColumns.Contains))
            return this.Rows;
        var touching = new Dictionary<(int Page, int Slot), (SqlValue[]? Before, SqlValue[]? After)>();
        foreach (var (address, row) in this.Rows)
        {
            if (row is not ({ } before, { } after) || read.Exists(column => !before[column].Equals(after[column])))
                touching[address] = row;
        }
        return touching;
    }
}
