using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// The index the usage counters charge a read of <paramref name="source"/>
    /// to where a filtered index of its table bears on it, and whether as a
    /// seek; null where none does, for the read to be charged as it was made.
    /// Real reads a filtered index only where the query proves its filter
    /// (<see cref="FilterProof"/>): seeking it where the conjuncts bound its
    /// leading column, and scanning it in the table's place where they don't
    /// and it holds every column read but those the filter fixes (probed
    /// 2026-12-27 against SQL Server 2025). The simulator's own seek asks no
    /// filter, so one made by the columns of an index left unproven is charged
    /// to another index they bound, or as the scan real makes.
    /// </summary>
    private static (int IndexId, bool Seeks)? ChargedIndex(FromSource source, List<BooleanExpression> conjuncts, int[]? keyed, bool seeks, BatchContext batch, FromSource[]? planSources = null)
    {
        if (source is not { BackingTable: { OwningDatabase: not null } table, LateralPlan: null } || batch.IsSkipping || !table.Indexes.Exists(static index => ReadsFiltered(index)))
            return null;
        var equalities = CollectColumnEqualities(source, conjuncts, allowCorrelatedColumnValue: true, planSources);
        var bounds = CollectRangeBounds(source, conjuncts, allowCorrelatedColumnValue: true, planSources);
        var madeBy = seeks ? IndexUsageAccounting.IndexSoughtBy(table, keyed) : IndexUsageAccounting.BaseIndexId(table);
        var (madeStands, madeReach) = (true, 0);
        (int IndexId, int Reach)? filtered = null, unfiltered = null;
        int? scanned = null;
        foreach (var entry in table.IndexIdentities())
        {
            if (entry.IsHeap || entry.Constraint is { IsDisabled: true } || entry.Index is { IsDisabled: true } or { IsHypothetical: true } or { IsColumnstore: true })
                continue;
            var key = entry.Constraint is { } constraint ? constraint.StorageOrdinals : entry.Index!.KeyStorageOrdinals;
            var reach = 0;
            while (reach < key.Length && equalities.ContainsKey(key[reach]))
                reach++;
            if (reach == key.Length && (entry.Constraint is not null || entry.Index is { IsUnique: true, Filter: null }))
                return null;
            if (reach < key.Length && bounds.ContainsKey(key[reach]))
                reach++;
            if (entry.Index is not { Filter: { } filter } index)
            {
                if (entry.IndexId == madeBy)
                    madeReach = reach;
                if (reach > 0 && (unfiltered is not { } other || reach >= other.Reach))
                    unfiltered = (entry.IndexId, reach);
                continue;
            }
            // Proving a filter costs more than the rest together, so it is asked
            // only of an index the answer could name.
            var scans = reach == 0 && LeafCovers(table, index.KeyFullOrdinals, [.. index.IncludedColumnOrdinals, .. ColumnsFixedBy(filter, table, batch)], LocatorOf(table), source.ReadColumns);
            if (reach == 0 && !scans && entry.IndexId != madeBy)
                continue;
            if (!new FilterProof(batch, [source], 0, table, index, conjuncts).Proves(filter, unreadable: false))
            {
                madeStands &= entry.IndexId != madeBy;
                continue;
            }
            if (scans)
                scanned = entry.IndexId;
            else if (reach > 0 && (filtered is not { } best || reach >= best.Reach))
                filtered = (entry.IndexId, reach);
        }

        if (filtered is { } sought && sought.Reach >= (madeStands ? madeReach : 0))
            return (sought.IndexId, true);
        if (seeks && madeStands)
            return null;
        if (seeks && unfiltered is { } instead)
            return (instead.IndexId, true);
        return scanned is { } whole ? (whole, false) : seeks ? (IndexUsageAccounting.BaseIndexId(table), false) : null;
    }

    private static bool ReadsFiltered(Storage.Index index) => index is { Filter: not null, IsDisabled: false, IsHypothetical: false, IsColumnstore: false };

    // The columns a filter leaves one value, whose test a query repeating it
    // needs no longer make.
    private static List<int> ColumnsFixedBy(BooleanExpression filter, HeapTable table, BatchContext batch)
    {
        var conditions = new List<BooleanExpression>();
        filter.CollectConjuncts(conditions);
        var columns = new List<int>();
        foreach (var condition in conditions)
        {
            if (condition.TryGetEqualityOperands(out var left, out var right)
                && (left as Expressions.Reference ?? right as Expressions.Reference) is { } reference
                && Array.FindIndex(table.Columns, column => batch.CurrentDatabase.Collation.Equals(column.Name, reference.ReferencedName.Leaf)) is >= 0 and var ordinal)
            {
                columns.Add(ordinal);
            }
        }
        return columns;
    }

    /// <summary>The one source a query scans, to be charged to the filtered index real scans or seeks for it (<see cref="ChargedIndex"/>).</summary>
    private static FromSource[] ChargedToFilteredIndex(FromSource[] sources, List<BooleanExpression> excluders, BatchContext batch) =>
        sources is [{ Seeks: false, SeekOrdinals: null } source] && ChargedIndex(source, ConjunctsOf(excluders), keyed: null, seeks: false, batch) is var (indexId, seeks)
            ? [source.ChargedTo(indexId, seeks)]
            : sources;
}
