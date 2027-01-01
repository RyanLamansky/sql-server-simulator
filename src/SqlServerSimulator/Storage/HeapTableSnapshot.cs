using SqlServerSimulator.Schemas;

namespace SqlServerSimulator.Storage;

/// <summary>
/// Everything a table-scoped DDL statement — <c>ALTER TABLE</c>, <c>CREATE</c>
/// / <c>DROP</c> / <c>ALTER INDEX</c>, a column or index <c>sp_rename</c> —
/// can change about a <see cref="HeapTable"/>, captured before it runs so a
/// transaction rollback can put the table back as it stood.
/// </summary>
/// <remarks>
/// The capture leans on those statements never rewriting storage in place: a
/// column change builds a fresh <see cref="Heap"/> and column array and swaps
/// them in, so holding the old references is enough to restore the rows. What
/// they do mutate in place — names, the disabled / untrusted flags, a
/// column's default, the constraint and index lists — is copied value by
/// value.
/// </remarks>
internal sealed class HeapTableSnapshot
{
    private readonly HeapTable table;
    private readonly string name;
    private readonly DateTime modifyDate;
    private readonly byte lockEscalation;
    private readonly Schemas.PartitionPlacement? partitioning;
    private readonly int filegroupId;
    private readonly int lobFilegroupId;
    private readonly int maxColumnIdUsed;
    private readonly (int IndexId, int Partition, int IdPart)[] rowsetIds;
    private readonly HeapColumn[] columns;
    private readonly (string Name, int ColumnId, bool IsRowGuidCol, bool IsSparse, Parser.Expression? Default, DefaultConstraint? DefaultConstraint, string? DefaultName, SensitivityClassification? Sensitivity, bool IdentityNotForReplication)[] columnState;
    private readonly Heap heap;
    private readonly HeapColumn[]? heapLayout;
    private readonly HeapTable? systemVersioning;
    private readonly bool isHistoryTable;
    private readonly bool periodInheritedFromBase;
    private readonly int historyRetentionPeriod;
    private readonly HistoryRetentionUnit historyRetentionUnit;
    private readonly FullTextIndex? fullTextIndex;
    private readonly TableChangeTracking? changeTracking;
    private readonly KeyConstraint[] keyConstraints;
    private readonly (string Name, bool IgnoreDupKey, bool IsDisabled, StorageOptions Options)[] keyState;
    private readonly CheckConstraint[] checkConstraints;
    private readonly (string Name, bool IsNotTrusted, bool IsDisabled, string? Definition, bool IsSystemNamed)[] checkState;
    private readonly ForeignKey[] outgoingForeignKeys;
    private readonly ForeignKey[] incomingForeignKeys;
    private readonly (ForeignKey Key, string Name, bool IsNotTrusted, bool IsDisabled)[] foreignKeyState;
    private readonly Index[] indexes;
    private readonly (string Name, bool IgnoreDupKey, bool IsDisabled, StorageOptions Options, int CompressionDelay, bool ColumnstoreArchive)[] indexState;
    private readonly (IndexKeyColumn[] Live, IndexKeyColumn[] Kept)[] indexKeyColumns;

    // The column positions a dropped column moves in place, of every key, index
    // and view over the table: each array and what it held.
    private readonly (int[] Live, int[] Kept)[] ordinals;

    // The columns of each foreign key by their ids: the other table may have
    // dropped some of its own meanwhile, for good.
    private readonly (ForeignKey Key, int[] ChildIds, int[] ReferencedIds)[] foreignKeyColumns;
    private readonly UserStatistic[] userStatistics;
    private readonly XmlIndex[] xmlIndexes;
    private readonly int[] xmlOrdinals;
    private readonly SpatialIndex[] spatialIndexes;
    private readonly int[] spatialOrdinals;
    private readonly JsonIndex[] jsonIndexes;
    private readonly (string Name, int ColumnOrdinal, bool IsDisabled)[] jsonIndexState;
    private readonly VectorIndex[] vectorIndexes;
    private readonly (string Name, int ColumnOrdinal)[] vectorIndexState;
    private readonly (Trigger Trigger, bool IsDisabled)[] triggers;
    private readonly (EdgeConstraint Constraint, string Name, bool IsDisabled, bool IsNotTrusted)[] edgeConstraints;
    private readonly (int StartOrdinal, int EndOrdinal)? periodColumns;
    private readonly StorageOptions heapOptions;
    private readonly bool pageCompressed;

    public HeapTableSnapshot(HeapTable table, Database? database)
    {
        this.table = table;
        this.name = table.Name;
        this.modifyDate = table.ModifyDate;
        this.lockEscalation = table.LockEscalation;
        this.partitioning = table.Partitioning;
        this.filegroupId = table.FilegroupId;
        this.lobFilegroupId = table.LobFilegroupId;
        this.maxColumnIdUsed = table.MaxColumnIdUsed;
        this.rowsetIds = table.RowsetIds;
        this.columns = table.Columns;
        this.columnState = Array.ConvertAll(table.Columns, column => (
            column.Name, column.ColumnId, column.IsRowGuidCol, column.IsSparse, column.Default, column.DefaultConstraint,
            column.DefaultConstraint?.Name, column.Sensitivity, column.Identity?.NotForReplication == true));
        this.heap = table.Heap;
        this.heapLayout = table.Heap.ReclaimColumns;
        this.systemVersioning = table.SystemVersioning;
        this.isHistoryTable = table.IsHistoryTable;
        this.periodInheritedFromBase = table.PeriodInheritedFromBase;
        this.historyRetentionPeriod = table.HistoryRetentionPeriod;
        this.historyRetentionUnit = table.HistoryRetentionUnit;
        this.fullTextIndex = table.FullTextIndex;
        this.changeTracking = table.ChangeTracking;
        this.keyConstraints = table.KeyConstraints.Items;
        this.keyState = Array.ConvertAll(this.keyConstraints, key => (key.Name, key.IgnoreDupKey, key.IsDisabled, StorageOptions.Of(key)));
        this.checkConstraints = table.CheckConstraints.Items;
        this.checkState = Array.ConvertAll(this.checkConstraints, check => (check.Name, check.IsNotTrusted, check.IsDisabled, check.Definition, check.IsSystemNamed));
        this.outgoingForeignKeys = table.OutgoingForeignKeys.Items;
        this.incomingForeignKeys = table.IncomingForeignKeys.Items;
        this.foreignKeyState = [.. this.outgoingForeignKeys.Concat(this.incomingForeignKeys).Distinct()
            .Select(key => (key, key.Name, key.IsNotTrusted, key.IsDisabled))];
        this.indexes = table.Indexes.Items;
        this.indexState = Array.ConvertAll(this.indexes, index => (index.Name, index.IgnoreDupKey, index.IsDisabled, StorageOptions.Of(index), index.CompressionDelay, index.ColumnstoreArchive));
        this.indexKeyColumns = Array.ConvertAll(this.indexes, static index => (index.KeyColumns, (IndexKeyColumn[])index.KeyColumns.Clone()));
        List<int[]> positions = [];
        foreach (var key in this.keyConstraints)
            positions.AddRange([key.StorageOrdinals, key.FullOrdinals]);
        foreach (var index in this.indexes)
            positions.AddRange([index.KeyStorageOrdinals, index.KeyFullOrdinals, index.IncludedColumns, index.IncludedColumnOrdinals, index.ColumnstoreOrder]);
        foreach (var view in ViewsOver(table, database))
            positions.Add(view.BaseColumnOrdinals);
        this.foreignKeyColumns = Array.ConvertAll(this.foreignKeyState, static state => (state.Key,
            Array.ConvertAll(state.Key.ChildColumnOrdinals, ordinal => state.Key.ChildTable.Columns[ordinal].ColumnId),
            Array.ConvertAll(state.Key.ReferencedColumnOrdinals, ordinal => state.Key.ReferencedTable.Columns[ordinal].ColumnId)));
        this.ordinals = [.. positions.Select(static live => (live, (int[])live.Clone()))];
        this.userStatistics = table.UserStatistics.Items;
        this.xmlIndexes = table.XmlIndexes.Items;
        this.xmlOrdinals = Array.ConvertAll(this.xmlIndexes, static index => index.ColumnOrdinal);
        this.spatialIndexes = table.SpatialIndexes.Items;
        this.spatialOrdinals = Array.ConvertAll(this.spatialIndexes, static index => index.ColumnOrdinal);
        this.jsonIndexes = table.JsonIndexes.Items;
        this.jsonIndexState = [.. table.JsonIndexes.Select(static index => (index.Name, index.ColumnOrdinal, index.IsDisabled))];
        this.vectorIndexes = table.VectorIndexes.Items;
        this.vectorIndexState = [.. table.VectorIndexes.Select(static index => (index.Name, index.ColumnOrdinal))];
        this.triggers = database is null
            ? []
            : [.. database.Schemas.EnumerateValues().SelectMany(schema => schema.Triggers.EnumerateValues())
                .Where(trigger => ReferenceEquals(trigger.Parent, table))
                .Select(trigger => (trigger, trigger.IsDisabled))];
        this.edgeConstraints = Array.ConvertAll(table.EdgeConstraints.Items, static edge => (edge, edge.Name, edge.IsDisabled, edge.IsNotTrusted));
        this.periodColumns = table.PeriodColumns;
        this.heapOptions = StorageOptions.OfHeap(table);
        this.pageCompressed = table.PageCompressed;
    }

    public void Restore()
    {
        var table = this.table;
        table.Name = this.name;
        table.ModifyDate = this.modifyDate;
        table.LockEscalation = this.lockEscalation;
        table.Partitioning = this.partitioning;
        table.FilegroupId = this.filegroupId;
        table.LobFilegroupId = this.lobFilegroupId;
        table.MaxColumnIdUsed = this.maxColumnIdUsed;
        table.RowsetIds = this.rowsetIds;
        table.Columns = this.columns;
        for (var i = 0; i < this.columns.Length; i++)
        {
            var column = this.columns[i];
            var state = this.columnState[i];
            column.Name = state.Name;
            column.ColumnId = state.ColumnId;
            column.IsRowGuidCol = state.IsRowGuidCol;
            column.IsSparse = state.IsSparse;
            column.Default = state.Default;
            column.DefaultConstraint = state.DefaultConstraint;
            column.Sensitivity = state.Sensitivity;
            _ = column.Identity?.NotForReplication = state.IdentityNotForReplication;
            if (state.DefaultConstraint is { } defaultConstraint)
                defaultConstraint.Name = state.DefaultName!;
        }
        table.Heap = this.heap;
        table.RecomputeStorageProjections();
        // A heap the change kept, being empty, took the new layout, and rows
        // the transaction wrote into it since leave their slots behind, so it
        // takes back its own by hand.
        this.heap.ReclaimColumns = this.heapLayout;
        table.Heap.InvalidateSeekJournal();
        table.SupersededKeys.Drop();
        table.SystemVersioning = this.systemVersioning;
        table.IsHistoryTable = this.isHistoryTable;
        table.PeriodInheritedFromBase = this.periodInheritedFromBase;
        table.HistoryRetentionPeriod = this.historyRetentionPeriod;
        table.HistoryRetentionUnit = this.historyRetentionUnit;
        table.FullTextIndex = this.fullTextIndex;
        table.ChangeTracking = this.changeTracking;

        table.KeyConstraints.Refill(this.keyConstraints);
        for (var i = 0; i < this.keyConstraints.Length; i++)
        {
            var key = this.keyConstraints[i];
            (key.Name, key.IgnoreDupKey, key.IsDisabled, var options) = this.keyState[i];
            options.RestoreTo(key);
        }
        table.CheckConstraints.Refill(this.checkConstraints);
        for (var i = 0; i < this.checkConstraints.Length; i++)
        {
            var check = this.checkConstraints[i];
            (check.Name, check.IsNotTrusted, check.IsDisabled, check.Definition, check.IsSystemNamed) = this.checkState[i];
        }

        // A foreign key lives on both of its tables' lists, so one the
        // statement added or dropped here has to leave or rejoin the other
        // table's list too.
        foreach (var added in table.OutgoingForeignKeys.Except(this.outgoingForeignKeys))
            _ = added.ReferencedTable.IncomingForeignKeys.Remove(added);
        foreach (var dropped in this.outgoingForeignKeys.Except(table.OutgoingForeignKeys))
        {
            if (!dropped.ReferencedTable.IncomingForeignKeys.Contains(dropped))
                dropped.ReferencedTable.IncomingForeignKeys.Add(dropped);
        }
        table.OutgoingForeignKeys.Refill(this.outgoingForeignKeys);
        foreach (var dropped in this.incomingForeignKeys.Except(table.IncomingForeignKeys))
        {
            if (!dropped.ChildTable.OutgoingForeignKeys.Contains(dropped))
                dropped.ChildTable.OutgoingForeignKeys.Add(dropped);
        }
        table.IncomingForeignKeys.Refill(this.incomingForeignKeys);
        foreach (var (key, keyName, isNotTrusted, isDisabled) in this.foreignKeyState)
            (key.Name, key.IsNotTrusted, key.IsDisabled) = (keyName, isNotTrusted, isDisabled);

        table.Indexes.Refill(this.indexes);
        for (var i = 0; i < this.indexes.Length; i++)
        {
            var index = this.indexes[i];
            (index.Name, index.IgnoreDupKey, index.IsDisabled, var options, index.CompressionDelay, index.ColumnstoreArchive) = this.indexState[i];
            options.RestoreTo(index);
        }
        foreach (var (live, kept) in this.indexKeyColumns)
            kept.CopyTo(live, 0);
        foreach (var (live, kept) in this.ordinals)
            kept.CopyTo(live, 0);
        foreach (var (key, childIds, referencedIds) in this.foreignKeyColumns)
        {
            Find(key.ChildColumnOrdinals, key.ChildTable, childIds);
            Find(key.ReferencedColumnOrdinals, key.ReferencedTable, referencedIds);
        }
        KeyLockGroup.FollowMovedColumns(table);
        table.UserStatistics.Refill(this.userStatistics);
        table.XmlIndexes.Refill(this.xmlIndexes);
        for (var i = 0; i < this.xmlIndexes.Length; i++)
            this.xmlIndexes[i].ColumnOrdinal = this.xmlOrdinals[i];
        table.SpatialIndexes.Refill(this.spatialIndexes);
        for (var i = 0; i < this.spatialIndexes.Length; i++)
            this.spatialIndexes[i].ColumnOrdinal = this.spatialOrdinals[i];
        table.JsonIndexes.Refill(this.jsonIndexes);
        for (var i = 0; i < this.jsonIndexes.Length; i++)
            (this.jsonIndexes[i].Name, this.jsonIndexes[i].ColumnOrdinal, this.jsonIndexes[i].IsDisabled) = this.jsonIndexState[i];
        table.VectorIndexes.Refill(this.vectorIndexes);
        for (var i = 0; i < this.vectorIndexes.Length; i++)
            (this.vectorIndexes[i].Name, this.vectorIndexes[i].ColumnOrdinal) = this.vectorIndexState[i];
        foreach (var (trigger, isDisabled) in this.triggers)
            trigger.IsDisabled = isDisabled;
        table.EdgeConstraints.Refill(Array.ConvertAll(this.edgeConstraints, static state => state.Constraint));
        foreach (var (edge, name, isDisabled, isNotTrusted) in this.edgeConstraints)
            (edge.Name, edge.IsDisabled, edge.IsNotTrusted) = (name, isDisabled, isNotTrusted);
        table.PeriodColumns = this.periodColumns;
        this.heapOptions.RestoreToHeap(table);
        table.PageCompressed = this.pageCompressed;
        // What the storage views lay out follows the options put back.
        _ = Interlocked.Increment(ref table.LayoutVersion);
    }

    /// <summary>The views of <paramref name="database"/> whose columns map onto <paramref name="table"/>'s.</summary>
    internal static IEnumerable<Schemas.View> ViewsOver(HeapTable table, Database? database) =>
        database is null ? [] : database.Schemas.EnumerateValues().SelectMany(schema => schema.Views.EnumerateValues()).Where(view => ReferenceEquals(view.BaseTable, table));

    private static void Find(int[] ordinals, HeapTable table, int[] ids)
    {
        for (var i = 0; i < ordinals.Length; i++)
        {
            if (table.OrdinalOfColumn(ids[i]) is >= 0 and var ordinal)
                ordinals[i] = ordinal;
        }
    }

    /// <summary>
    /// The storage options a rebuild or an <c>ALTER INDEX … SET</c> changes in
    /// place on an index, a key constraint's index or the heap, the
    /// per-partition lists copied, since a rebuild edits them.
    /// </summary>
    private readonly struct StorageOptions
    {
        private readonly byte fillFactor;
        private readonly bool isPadded;
        private readonly bool allowRowLocks;
        private readonly bool allowPageLocks;
        private readonly bool optimizeForSequentialKey;
        private readonly bool statisticsNoRecompute;
        private readonly byte dataCompression;
        private readonly List<byte>? partitionDataCompression;
        private readonly bool xmlCompression;
        private readonly List<byte>? partitionXmlCompression;

        private StorageOptions(byte fillFactor, bool isPadded, bool allowRowLocks, bool allowPageLocks, bool optimizeForSequentialKey, bool statisticsNoRecompute,
            byte dataCompression, List<byte>? partitionDataCompression, bool xmlCompression, List<byte>? partitionXmlCompression)
        {
            this.fillFactor = fillFactor;
            this.isPadded = isPadded;
            this.allowRowLocks = allowRowLocks;
            this.allowPageLocks = allowPageLocks;
            this.optimizeForSequentialKey = optimizeForSequentialKey;
            this.statisticsNoRecompute = statisticsNoRecompute;
            this.dataCompression = dataCompression;
            this.partitionDataCompression = Copy(partitionDataCompression);
            this.xmlCompression = xmlCompression;
            this.partitionXmlCompression = Copy(partitionXmlCompression);
        }

        public static StorageOptions Of(KeyConstraint key) => new(key.FillFactor, key.IsPadded, key.AllowRowLocks, key.AllowPageLocks, key.OptimizeForSequentialKey,
            key.StatisticsNoRecompute, key.DataCompression, key.PartitionDataCompression, key.XmlCompression, key.PartitionXmlCompression);

        public static StorageOptions Of(Index index) => new(index.FillFactor, index.IsPadded, index.AllowRowLocks, index.AllowPageLocks, index.OptimizeForSequentialKey,
            index.StatisticsNoRecompute, index.DataCompression, index.PartitionDataCompression, index.XmlCompression, index.PartitionXmlCompression);

        public static StorageOptions OfHeap(HeapTable table) => new(table.HeapFillFactor, table.HeapIsPadded, table.HeapAllowRowLocks, table.HeapAllowPageLocks, false,
            false, table.HeapDataCompression, table.HeapPartitionDataCompression, table.HeapXmlCompression, table.HeapPartitionXmlCompression);

        public void RestoreTo(KeyConstraint key)
        {
            key.FillFactor = this.fillFactor;
            key.IsPadded = this.isPadded;
            key.AllowRowLocks = this.allowRowLocks;
            key.AllowPageLocks = this.allowPageLocks;
            key.OptimizeForSequentialKey = this.optimizeForSequentialKey;
            key.StatisticsNoRecompute = this.statisticsNoRecompute;
            key.DataCompression = this.dataCompression;
            key.PartitionDataCompression = Copy(this.partitionDataCompression);
            key.XmlCompression = this.xmlCompression;
            key.PartitionXmlCompression = Copy(this.partitionXmlCompression);
        }

        public void RestoreTo(Index index)
        {
            index.FillFactor = this.fillFactor;
            index.IsPadded = this.isPadded;
            index.AllowRowLocks = this.allowRowLocks;
            index.AllowPageLocks = this.allowPageLocks;
            index.OptimizeForSequentialKey = this.optimizeForSequentialKey;
            index.StatisticsNoRecompute = this.statisticsNoRecompute;
            index.DataCompression = this.dataCompression;
            index.PartitionDataCompression = Copy(this.partitionDataCompression);
            index.XmlCompression = this.xmlCompression;
            index.PartitionXmlCompression = Copy(this.partitionXmlCompression);
        }

        public void RestoreToHeap(HeapTable table)
        {
            table.HeapFillFactor = this.fillFactor;
            table.HeapIsPadded = this.isPadded;
            table.HeapAllowRowLocks = this.allowRowLocks;
            table.HeapAllowPageLocks = this.allowPageLocks;
            table.HeapDataCompression = this.dataCompression;
            table.HeapPartitionDataCompression = Copy(this.partitionDataCompression);
            table.HeapXmlCompression = this.xmlCompression;
            table.HeapPartitionXmlCompression = Copy(this.partitionXmlCompression);
        }

        private static List<byte>? Copy(List<byte>? list) => list is null ? null : [.. list];
    }
}
