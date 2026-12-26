using SqlServerSimulator.Storage;
using Index = SqlServerSimulator.Storage.Index;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// Shared lookup machinery for the <c>INDEX_COL</c> /
/// <c>INDEXKEY_PROPERTY</c> / <c>STATS_DATE</c> functions: resolves an
/// <c>index_id</c> back to the corresponding <see cref="Index"/> or
/// <see cref="KeyConstraint"/> on a <see cref="HeapTable"/>, mirroring the
/// emission order used by <c>sys.indexes</c> / <c>sys.index_columns</c>.
/// </summary>
/// <remarks>
/// Resolution defers entirely to <see cref="HeapTable.IndexIdentities"/> — the
/// single index-id allocation authority — so <c>INDEX_COL</c> /
/// <c>INDEXKEY_PROPERTY</c> / <c>STATS_DATE</c> agree with <c>sys.indexes</c>
/// on every id. The clustered entry is <c>index_id = 1</c>; a heap's synthetic
/// <c>index_id = 0</c> row has no key columns (this function returns <c>null</c>
/// for ids below 1), and remaining indexes occupy 2..N.
/// </remarks>
internal static class IndexLookup
{
    /// <summary>
    /// Resolves <paramref name="indexId"/> against <paramref name="table"/>.
    /// Returns either a <see cref="KeyConstraint"/> (PK / UQ) or a
    /// <see cref="Index"/>, never both. Returns <c>null</c> when the
    /// id is out of range or refers to the heap row.
    /// </summary>
    public static (KeyConstraint? Constraint, Index? Index)? ResolveByIndexId(HeapTable table, int indexId)
    {
        if (indexId < 1)
            return null;

        foreach (var identity in table.IndexIdentities())
        {
            if (identity.IndexId == indexId)
                return (identity.Constraint, identity.Index);
        }
        return null;
    }

    /// <summary>
    /// The <see cref="HeapTable.Columns"/> position of the
    /// <paramref name="keyId"/>-th (1-based) column of the standalone statistic
    /// <paramref name="statsId"/> names, or -1 — which <c>INDEX_COL</c> and
    /// <c>INDEXKEY_PROPERTY</c> answer as they do an index's (probed
    /// 2026-10-05 against SQL Server 2025).
    /// </summary>
    public static int StatisticKeyColumn(HeapTable table, int statsId, int keyId)
    {
        foreach (var statistic in table.UserStatistics)
        {
            if (statistic.StatsId == statsId)
                return keyId >= 1 && keyId <= statistic.ColumnFullOrdinals.Length ? statistic.ColumnFullOrdinals[keyId - 1] : -1;
        }
        return -1;
    }

    /// <summary>
    /// Returns the (column position, IsDescending) pair for the
    /// <paramref name="keyId"/>-th (1-based) key column of the resolved
    /// index, or <c>null</c> if <paramref name="keyId"/> is out of range or
    /// refers to an INCLUDE column. PK / UQ constraints don't track per-
    /// column DESC, so they always report <c>false</c>.
    /// </summary>
    public static (int Ordinal, bool IsDescending)? GetKeyColumn(KeyConstraint? constraint, Index? index, int keyId)
    {
        if (keyId < 1)
            return null;
        if (constraint is not null)
        {
            return keyId > constraint.FullOrdinals.Length
                ? default((int, bool)?)
                : (constraint.FullOrdinals[keyId - 1], constraint.IsDescending(keyId - 1));
        }
        return index is null
            ? null
            : keyId > index.KeyColumns.Length
                ? default((int, bool)?)
                : (index.KeyColumns[keyId - 1].ColumnOrdinal, index.KeyColumns[keyId - 1].IsDescending);
    }
}
