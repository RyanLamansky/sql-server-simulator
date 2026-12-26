using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// How the body of an indexed view reads its tables as its unique keys are
/// judged, whatever the session's isolation level: the rows of
/// <paramref name="standIns"/> in place of a table's own, and of the others
/// the latest, waiting for those another session is writing as real's
/// maintenance of a view does, or <paramref name="dirty"/>, as they stand.
/// </summary>
internal sealed class IndexedViewReads(Dictionary<HeapTable, HeapTable>? standIns, bool dirty)
{
    /// <summary>The table to read for <paramref name="table"/>, and <paramref name="hints"/> as it is to be read.</summary>
    public HeapTable Read(HeapTable table, ref Selection.TableHintInfo hints)
    {
        if (standIns is not null && standIns.TryGetValue(table, out var standIn))
            return standIn;
        if (dirty)
            hints.NoLock = true;
        else
            hints.ReadCommittedLock = true;
        return table;
    }
}
