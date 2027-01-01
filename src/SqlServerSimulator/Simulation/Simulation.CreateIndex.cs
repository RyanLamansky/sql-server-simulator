using System.Diagnostics.CodeAnalysis;
using System.Text;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;
using StoredIndex = SqlServerSimulator.Storage.Index;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Resolves <paramref name="name"/> to the table a statement changes, and
    /// takes the lock the change needs, with the table's name, to the
    /// transaction's end. <paramref name="admit"/> refuses the statement first,
    /// so one without permission waits for nobody. What the change depends on,
    /// the table's indexes and constraints above all, is read only past this,
    /// for another session's change the statement waited for may have changed
    /// it. It may have dropped the table, too: with another in its place, an
    /// <c>ALTER TABLE</c> changes that one (<paramref name="followsName"/>),
    /// where any other statement finds no table (probed 2026-12-27 against SQL
    /// Server 2025).
    /// </summary>
    /// <remarks>
    /// The lock is the table's Sch-M, for its XML, spatial, JSON and vector
    /// indexes, statistics and columns' names too, or, building a nonclustered
    /// index (<paramref name="buildsNonclustered"/>), S, which waits out an open
    /// writer and holds new writers off while readers go on (probed 2026-10-07
    /// and 2026-12-27 against SQL Server 2025).
    /// </remarks>
    private static bool TryResolveTableToChange(
        BatchContext batch, MultiPartName name, Action<HeapTable> admit, [NotNullWhen(true)] out HeapTable? table, bool buildsNonclustered = false, bool followsName = false)
    {
        while (batch.TryFindTableToLock(name, out table))
        {
            if (!followsName && batch.StatementsOverReplacedTables?.Contains(batch.CurrentStatement.StartIndex) == true)
                break;
            admit(table);
            if (GraphColumns.SchemaOf(batch.DatabaseFor(table), table) is { } schema)
                batch.HoldSchema(schema);
            if (!buildsNonclustered)
            {
                batch.AcquireTableRedefinitionLock(table);
            }
            else
            {
                // It changes the table's definition too, which a suspended read
                // of the transaction refuses (probed 2026-10-09).
                batch.Connection.RefuseDefinitionBesideSuspendedRead(table.SchemaLock);
                if (IsLockableTable(table) || BatchContext.IsLocalTempName(table.Name))
                    batch.AcquireTransactionLock(table.TableDataLock, LockMode.Shared);
            }
            if (batch.TryFindTableToLock(name, out var standing) && ReferenceEquals(standing, table))
            {
                HoldChangedTableName(batch, table, columnsUnchanged: buildsNonclustered);
                return true;
            }
            if (!followsName)
                break;
        }
        table = null;
        return false;
    }

    /// <summary>
    /// Binds the table an index or statistics statement names as its batch
    /// compiles, which waits there for another session's change to it, as a
    /// query's table does: a timeout ends the batch before any of it runs, a
    /// <c>TRY</c> or an untaken branch around the statement or not (probed
    /// 2026-12-30 against SQL Server 2025). One the wait ends with another
    /// table in its place leaves the statement without a table, as a wait at
    /// its run does (<see cref="TryResolveTableToChange"/>). Always true, for
    /// the statement passed over.
    /// </summary>
    private static bool BindTableToChange(BatchContext batch, MultiPartName name)
    {
        var bound = batch.TryFindTableToLock(name, out var found);
        if (batch.TryResolveTable(name, out var standing) && bound && !ReferenceEquals(found, standing))
            _ = ((batch.CompiledFor ?? batch).StatementsOverReplacedTables ??= []).Add(batch.CurrentStatement.StartIndex);
        return true;
    }

    /// <summary>
    /// What <see cref="TryResolveTableToChange"/> asks first for an index on
    /// the table <paramref name="written"/> names: <c>ALTER</c> on it, the lack
    /// of which reads as the table missing.
    /// </summary>
    private static Action<HeapTable> AdmitsIndex(BatchContext batch, MultiPartName written, byte state = 12) => table =>
    {
        if (!table.IsTableVariable && !PermissionEnforcement.HasObjectAlter(batch, batch.DatabaseFor(table), table.ObjectId, table.SchemaId))
            throw SimulatedSqlException.CannotFindObjectForCreateIndex(written.ToString(), state);
    };

    /// <summary>
    /// Holds the name of a table a statement is changing to the transaction's
    /// end, which is what another session's scan of <c>sys.objects</c> waits on
    /// (probed 2026-12-24 and 2026-12-25 against SQL Server 2025). Taken once
    /// the table is locked, never ahead of it: a change still waiting for its
    /// table keeps nobody from the catalog, and holding the name through that
    /// wait deadlocked the session it waited for as it read
    /// <c>sys.objects</c>. With <paramref name="columnsUnchanged"/> a read
    /// seeking the table's columns by its id goes ahead, as beside an open
    /// nonclustered build.
    /// </summary>
    private static void HoldChangedTableName(BatchContext batch, HeapTable table, bool columnsUnchanged = false)
    {
        if (table.IsTableVariable || table.Name.StartsWith('#') || Storage.GraphColumns.SchemaOf(batch.DatabaseFor(table), table) is not { } schema)
            return;
        batch.LockDefinitionName(schema, table.Name, timeoutEnds: DefinitionTimeout.Statement);
        batch.CurrentStatement.ChangedTable = table;
        if (!columnsUnchanged)
            batch.NoteDefinedObject(schema, table.Name, table.ObjectId, prior: true);
    }

    /// <summary>
    /// Lets go of the name <see cref="HoldChangedTableName"/> took for a
    /// statement that changed nothing, by its error or for finding nothing to
    /// drop: real locks a table's catalog row as it writes it, and keeps the
    /// table itself locked either way (probed 2026-12-27 against SQL Server
    /// 2025).
    /// </summary>
    internal static void LetChangedTableNameGo(BatchContext batch)
    {
        if (batch.CurrentStatement.ChangedTable is not { } table)
            return;
        batch.CurrentStatement.ChangedTable = null;
        if (Storage.GraphColumns.SchemaOf(batch.DatabaseFor(table), table) is { } schema)
            batch.ReleaseDefinitionName(schema, table.Name);
    }

    /// <summary>
    /// Takes the name <paramref name="leaf"/> for a <c>DROP</c> of what
    /// <paramref name="objects"/> hold under it, once
    /// <paramref name="lockObject"/> has locked that, in the order every change
    /// to a table takes the two (<see cref="HoldChangedTableName"/>). One
    /// created since the look at the name is locked ahead of the name too: a
    /// drop that held the name as it waited for the object deadlocked with
    /// another that held the object.
    /// </summary>
    private static void LockObjectThenName<T>(
        BatchContext batch, Schema schema, System.Collections.Concurrent.ConcurrentDictionary<string, T> objects, string leaf, Action<T> lockObject)
        where T : Schemas.SchemaObject
    {
        batch.HoldSchema(schema);
        while (true)
        {
            var standing = objects.GetValueOrDefault(leaf);
            if (standing is not null)
                lockObject(standing);
            batch.LockDefinitionName(schema, leaf);
            if (ReferenceEquals(objects.GetValueOrDefault(leaf), standing))
                return;
            batch.ReleaseDefinitionName(schema, leaf);
        }
    }

    /// <summary>
    /// Parses <c>CREATE [UNIQUE] [CLUSTERED | NONCLUSTERED] INDEX name ON
    /// table (col [ASC | DESC] [, …]) [INCLUDE (col [, …])] [WHERE filter]
    /// [WITH (option [, …])]</c>. Cursor on entry: any of <c>UNIQUE</c> /
    /// <c>CLUSTERED</c> / <c>NONCLUSTERED</c> / <c>INDEX</c> (the keyword
    /// the dispatcher hit just after <c>CREATE</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The simulator has no B-tree storage: an index is catalog metadata, and
    /// the key columns a read or a uniqueness check seeks by through the
    /// heap's seek cache (see <c>docs/indexes.md</c>). A UNIQUE index enforces
    /// the NULL-handling rule <see cref="KeyConstraint"/> applies — first NULL
    /// allowed, second raises Msg 2601. When a
    /// WHERE filter is present, only rows for which the filter evaluates
    /// true participate in the uniqueness check, mirroring SQL Server's
    /// filtered-unique-index semantic.
    /// </para>
    /// <para>
    /// The <c>WITH (option = value, …)</c> clause's options are checked by
    /// name and kept where the catalog reports them, <c>IGNORE_DUP_KEY</c>
    /// changing what a duplicate does. <c>CLUSTERED</c> doesn't change storage
    /// — every table is a flat heap — but gives a scan its key order, and
    /// gates the <c>INCLUDE</c> list, which real refuses on a clustered index
    /// (Msg 10601) since its leaf already carries every column.
    /// </para>
    /// </remarks>
    internal static bool TryParseCreateIndex(ParserContext context)
    {
        var onlineBefore = context.OnlineIndexBuildsParsed;
        var isUnique = false;
        var isClustered = false;
        while (true)
        {
            switch (context.Token)
            {
                case ReservedKeyword { Keyword: Keyword.Unique } when !isUnique:
                    isUnique = true;
                    context.MoveNextRequired();
                    continue;
                case ReservedKeyword { Keyword: Keyword.Clustered } when !isClustered:
                    isClustered = true;
                    context.MoveNextRequired();
                    continue;
                case ReservedKeyword { Keyword: Keyword.NonClustered }:
                    context.MoveNextRequired();
                    continue;
                case ReservedKeyword { Keyword: Keyword.Index }:
                    break;
                case UnquotedString { Span: var word } when word.Equals("COLUMNSTORE", StringComparison.OrdinalIgnoreCase):
                    return ParseCreateColumnstoreIndex(context, isUnique, isClustered);
                default:
                    return false;
            }
            break;
        }

        // Cursor on INDEX. Index name follows.
        if (context.GetNextRequired() is not Name nameToken)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var indexName = nameToken.Value;

        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.On })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        context.MoveNextRequired();
        var targetTableName = BatchContext.TableDefinitionName(context, BatchContext.ParseObjectName(context));

        // A table with no key list after it is Msg 35336, a value there the
        // syntax error at it (probed 2026-10-21 against SQL Server 2025:
        // `ON t WHERE …`, `ON t x (a)` and `ON t` alone are Msg 35336, `ON t
        // 5` Msg 102).
        if (context.GetNextOptional() is not Operator { Character: '(' })
        {
            throw context.Token is Numeric or Literal or Operator { Character: not ';' }
                ? SimulatedSqlException.SyntaxErrorNear(context)
                : SimulatedSqlException.ColumnstoreKeyListMissing();
        }

        var keyColumns = new List<(string Name, bool IsDescending)>();
        do
        {
            if (context.GetNextRequired() is not Name keyCol)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            var isDescending = false;
            context.MoveNextRequired();
            switch (context.Token)
            {
                case ReservedKeyword { Keyword: Keyword.Asc }:
                    context.MoveNextRequired();
                    break;
                case ReservedKeyword { Keyword: Keyword.Desc }:
                    isDescending = true;
                    context.MoveNextRequired();
                    break;
            }
            keyColumns.Add((keyCol.Value, isDescending));
        } while (context.Token is Operator { Character: ',' });

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();

        var (includeColumnNames, filter, filterDefinition, indexOptions) = ParseIndexTail(context, indexName, targetTableName.ToString(), acceptsInclude: true, IndexOptionStatement.CreateIndex, refuseFilter: isClustered);
        var ignoreDupKey = indexOptions.IgnoreDupKey;

        // Both statement-shape checks precede every name-resolution error,
        // including a missing table, so they fire here rather than after the
        // target binds — and, being statement-shape checks, regardless of skip
        // state. Probe-confirmed that a clustered INCLUDE reports ahead of
        // IGNORE_DUP_KEY when a statement carries both.
        if (isClustered && includeColumnNames.Count > 0)
            throw SimulatedSqlException.IncludedColumnsOnClusteredIndex();
        if (ignoreDupKey && !isUnique)
            throw SimulatedSqlException.IgnoreDupKeyOnNonUniqueIndex();
        // A column named twice refuses the batch as it compiles, over a table
        // the batch creates too (probed 2026-10-19 against SQL Server 2025),
        // and not the module holding it as that is created (2026-12-30).
        if (!context.Batch.IsSkipping || context.Batch.CompilingForRun)
            RejectDuplicateIndexColumns(context.Batch.CurrentDatabase.Collation, [.. keyColumns.Select(static k => k.Name)], includeColumnNames, inline: false);

        if (context.Batch.IsSkipping)
        {
            // A filter binds as the batch compiles, where the key's columns
            // wait for the statement (probed 2026-12-30 against SQL Server 2025).
            if (filter is not null && context.Batch.CompilingForRun && context.Batch.TryResolveTable(targetTableName, out var filtered))
                _ = BindFilterColumns(context.Batch, filtered, filter);
            return BindTableToChange(context.Batch, targetTableName);
        }

        if (context.Batch.TryResolveSynonym(targetTableName, out _))
            throw SimulatedSqlException.IndexOnNonTableObject(targetTableName.ToString());
        // CREATE INDEX is gated on ALTER of the table it lands on — Msg 1088
        // state 12, naming the table as written (probe-confirmed; the DROP /
        // ALTER INDEX forms use state 9).
        var admits = AdmitsIndex(context.Batch, targetTableName);
        void admit(HeapTable target)
        {
            RejectOnMemoryOptimized(target, "The operation 'CREATE INDEX'", 7);
            target.OwningDatabase?.RejectWriteWhenReadOnly();
            admits(target);
        }
        if (!TryResolveTableToChange(context.Batch, targetTableName, admit, out var table, buildsNonclustered: !isClustered))
        {
            // CREATE INDEX ON a view → indexed (materialized) view. Views live
            // in a separate namespace from heap tables, so table resolution
            // misses first; the view path applies the schema-binding /
            // unique-clustered gates and records the index on the View.
            if (context.Batch.TryResolveView(targetTableName, out var view))
            {
                if (!PermissionEnforcement.HasObjectAlter(context.Batch, context.Batch.DatabaseFor(view), view.ObjectId, view.SchemaId))
                    throw SimulatedSqlException.CannotFindObjectForCreateIndex(targetTableName.ToString());
                if (ignoreDupKey)
                    throw SimulatedSqlException.IgnoreDupKeyOnViewIndex();
                context.Batch.Connection.Simulation.CreateIndexOnView(context, view, indexName, isUnique, isClustered, keyColumns, includeColumnNames, filter, filterDefinition, indexOptions);
                RecordDdlEvent(context, "CREATE_INDEX", EventSchemaName(targetTableName), indexName, "INDEX", view.Name, "VIEW");
                return true;
            }
            // A synonym, function or procedure of that name is no table to index
            // (probed 2026-10-05 against SQL Server 2025).
            if (context.Batch.TryResolveFunctionName(targetTableName, out _) || context.Batch.TryResolveProcedure(targetTableName, out _))
            {
                throw SimulatedSqlException.IndexOnNonTableObject(targetTableName.ToString());
            }
            // A filter binds first, so its table is an ordinary missing object.
            throw filter is not null
                ? SimulatedSqlException.InvalidObjectName(targetTableName, state: 101)
                : SimulatedSqlException.CannotFindObjectForCreateIndex(targetTableName.ToString());
        }

        if (context.OnlineIndexBuildsParsed != onlineBefore && BatchContext.IsLocalTempName(table.Name))
            throw SimulatedSqlException.TemporaryTableIndexBuiltOnline();
        RecordTableDdlUndo(context, table);

        var qualifiedTableName = FormatQualifiedTableName(targetTableName, table);
        // A nonclustered index points into the clustered one, which has to be
        // in service (probed 2026-10-05 against SQL Server 2025).
        if (!isClustered && !indexOptions.StatisticsOnly && DisabledClusteredIndexName(table) is not null)
            throw SimulatedSqlException.NonclusteredOnDisabledClustered(indexName, targetTableName.ToString());

        // Unlike Msg 1916, this one names the table, so it can only be raised
        // once the target has bound — probe-confirmed: a filtered index over a
        // missing table reports the missing object instead.
        if (ignoreDupKey && filter is not null)
            throw SimulatedSqlException.IgnoreDupKeyOnFilteredIndex("create", indexName, qualifiedTableName);

        if (filter is not null)
        {
            foreach (var ordinal in BindFilterColumns(context.Batch, table, filter))
            {
                if (table.Columns[ordinal].Type is ClrUdtSqlType or HierarchyIdSqlType or SpatialSqlType)
                    throw SimulatedSqlException.FilteredIndexOnClrColumn(indexName, targetTableName.ToString(), table.Columns[ordinal].Name);
            }
            RejectComputedColumnInIndexFilter(table, indexName, targetTableName.ToString(), filter);
            RejectFilterConstantTypes(context.Batch, table, indexName, targetTableName.ToString(), filter);
        }
        if (isClustered && FirstSparseKey(table, [.. keyColumns]) is { } sparse)
            throw SimulatedSqlException.KeyColumnInvalidType(sparse, targetTableName.ToString(), state: 3);
        if (IsCompressedOverSparse(table.Columns, indexOptions))
            throw SimulatedSqlException.CompressedIndexOverSparseColumns(indexName);

        // An edge's $from_id / $to_id keys the hidden object id and graph id
        // pair it renders from, in that order and the written direction
        // (probed 2026-10-11 against SQL Server 2025).
        keyColumns = [.. ExpandGraphEndpointKeys(table, [.. keyColumns])];
        includeColumnNames = ExpandGraphEndpointKeys(table, includeColumnNames);
        RejectIndexColumnTypes(table, [.. keyColumns.Select(static k => k.Name)], includeColumnNames, indexName, targetTableName.ToString());
        if (keyColumns.Count > MaxIndexKeyColumns)
            throw SimulatedSqlException.TooManyIndexKeyColumns(indexName, targetTableName.ToString(), keyColumns.Count);
        // A table or view holds at most 999 nonclustered indexes (probed
        // 2026-10-05 against SQL Server 2025).
        if (!isClustered && !indexOptions.DropExisting
            && table.Indexes.Count(static ix => !ix.IsClustered) + table.KeyConstraints.Count(static key => !key.IsClustered) >= 999)
        {
            throw SimulatedSqlException.TooManyNonclusteredIndexes(indexName);
        }

        // DROP_EXISTING = ON replaces the index of that name, keeping its
        // index_id; without it the name must be new (probed 2026-09-26
        // against SQL Server 2025).
        StoredIndex? replaced = null;
        KeyConstraint? replacedConstraint = null;
        foreach (var existing in table.Indexes)
        {
            if (context.Batch.CurrentDatabase.Collation.Equals(existing.Name, indexName))
                replaced = indexOptions.DropExisting ? existing : throw SimulatedSqlException.IndexAlreadyExists(indexName, targetTableName.ToString());
        }
        foreach (var kc in table.KeyConstraints)
        {
            if (context.Batch.CurrentDatabase.Collation.Equals(kc.Name, indexName))
                replacedConstraint = indexOptions.DropExisting ? kc : throw SimulatedSqlException.IndexAlreadyExists(indexName, targetTableName.ToString());
        }
        // Indexes and statistics share one per-table namespace (probed
        // 2026-10-05 against SQL Server 2025: Msg 1913 names both).
        if (table.UserStatistics.Exists(statistic => context.Batch.CurrentDatabase.Collation.Equals(statistic.Name, indexName))
            || table.JsonIndexes.Exists(json => context.Batch.CurrentDatabase.Collation.Equals(json.Name, indexName))
            || table.VectorIndexes.Exists(vector => context.Batch.CurrentDatabase.Collation.Equals(vector.Name, indexName))
            || table.HypotheticalIndexes.Exists(hypothetical => context.Batch.CurrentDatabase.Collation.Equals(hypothetical.Name, indexName)))
        {
            throw SimulatedSqlException.IndexAlreadyExists(indexName, targetTableName.ToString());
        }
        if (indexOptions.DropExisting)
        {
            if (replaced is null && replacedConstraint is null)
                throw SimulatedSqlException.IndexNotFoundForDropExisting(indexName, targetTableName.ToString());
            if ((replaced?.IsClustered ?? replacedConstraint!.IsClustered) && !isClustered)
                throw SimulatedSqlException.DropExistingClusteredToNonclustered();
        }

        RejectDuplicateIndexColumns(context.Batch.CurrentDatabase.Collation, [.. keyColumns.Select(static k => k.Name)], includeColumnNames, inline: false);
        // A missing key column is reported ahead of a clustered index the table
        // already has (probed 2027-01-01 against SQL Server 2025).
        foreach (var (name, _) in keyColumns)
            _ = ResolveColumnOrdinal(table, name);

        // A table can carry at most one clustered index — a clustered PK/UQ
        // constraint or a prior CREATE CLUSTERED INDEX. Msg 1902 names the
        // existing one (a default PK is clustered).
        if (isClustered && replacedConstraint is not { IsClustered: true } && !indexOptions.StatisticsOnly)
        {
            var existingClustered =
                table.KeyConstraints.FirstOrDefault(k => k.IsClustered)?.Name
                ?? table.Indexes.FirstOrDefault(ix => ix.IsClustered && ix != replaced)?.Name;
            if (existingClustered is not null)
                throw SimulatedSqlException.MoreThanOneClusteredIndex(targetTableName.ToString(), existingClustered);
        }

        var resolvedKeyColumns = new IndexKeyColumn[keyColumns.Count];
        for (var i = 0; i < keyColumns.Count; i++)
        {
            var fullOrdinal = ResolveColumnOrdinal(table, keyColumns[i].Name);
            if (table.Columns[fullOrdinal].Type is VectorSqlType or JsonSqlType or ClrUdtSqlType { Udt.IsByteOrdered: false })
                throw SimulatedSqlException.VectorKeyColumnInvalid(table.Columns[fullOrdinal].Name, targetTableName.ToString(), table.Columns[fullOrdinal].Type switch { JsonSqlType => 3, VectorSqlType => 4, _ => 1 });
            // The table is named as the statement wrote it (probed 2026-10-01
            // bare and 2026-10-04 schema-qualified against SQL Server 2025).
            RejectComputedKeyColumnNotIndexable(context.Batch.CurrentDatabase, table.Columns, targetTableName.ToString(), table.Columns[fullOrdinal], indexName, viaConstraint: false);
            RejectRandomizedKeyColumn(table.Columns[fullOrdinal], table.Name);
            resolvedKeyColumns[i] = new IndexKeyColumn(table.StorageOrdinals[fullOrdinal], fullOrdinal, keyColumns[i].IsDescending);
        }
        var resolvedIncludeColumns = new int[includeColumnNames.Count];
        var resolvedIncludeOrdinals = new int[includeColumnNames.Count];
        for (var i = 0; i < includeColumnNames.Count; i++)
        {
            var fullOrdinal = ResolveColumnOrdinal(table, includeColumnNames[i]);
            // An included computed column is stored in the index, so it has to
            // be deterministic, though it may be imprecise (probed 2026-10-05
            // against SQL Server 2025).
            if (table.Columns[fullOrdinal] is { Computed: not null, IsPersisted: false, ComputedDefinition: { } includedDefinition } included
                && !Schemas.ModuleDeterminism.IsComputedColumnDeterministic(context.CurrentDatabase, table.Columns, includedDefinition))
            {
                throw SimulatedSqlException.ComputedColumnNotDeterministicForIndex(included.Name, targetTableName.ToString(), viaConstraint: false);
            }
            resolvedIncludeColumns[i] = table.StorageOrdinals[fullOrdinal];
            resolvedIncludeOrdinals[i] = fullOrdinal;
        }

        // Nor may the unique index a foreign key is bound to become another,
        // though it may include what it likes, or the clustered one (probed
        // 2027-01-01 against SQL Server 2025).
        bool IsBoundTo(int indexId) => table.IncomingForeignKeys.Exists(fk => fk.KeyIndexId == indexId);
        if (replaced is not null && IsBoundTo(replaced.IndexId))
        {
            if (isClustered && !replaced.IsClustered)
                throw SimulatedSqlException.DropExistingReferencedToClustered();
            if (!isUnique || filter is not null)
                throw SimulatedSqlException.DropExistingConstraintMismatch(replaced.Name, state: 1);
            if (!resolvedKeyColumns.AsSpan().SequenceEqual(replaced.KeyColumns))
                throw SimulatedSqlException.DropExistingConstraintMismatch(replaced.Name, state: 2);
        }

        // Recreating a constraint's index keeps the constraint, so the new
        // definition has to be the one it enforces — the same key, unique,
        // unfiltered, nothing included — and only its options, where it is
        // stored and whether it is clustered change, which is how a table with
        // a clustered key is partitioned (probed 2027-01-01 against SQL Server
        // 2025).
        if (replacedConstraint is { } constraint)
        {
            if (isClustered && !constraint.IsClustered && IsBoundTo(constraint.IndexId))
                throw SimulatedSqlException.DropExistingReferencedToClustered();
            if (!isUnique || ignoreDupKey || filter is not null || resolvedIncludeColumns.Length > 0
                || resolvedKeyColumns.Length != constraint.FullOrdinals.Length
                || resolvedKeyColumns.Where((k, i) => k.ColumnOrdinal != constraint.FullOrdinals[i] || k.IsDescending != constraint.IsDescending(i)).Any())
            {
                throw SimulatedSqlException.DropExistingConstraintMismatch(constraint.Name, state: !isUnique || ignoreDupKey || filter is not null || resolvedIncludeColumns.Length > 0 ? (byte)1 : (byte)2);
            }
            var keyPlacement = PlacementFor(context.Batch, table, indexOptions.DataSpace);
            RequirePartitionColumnInUniqueKey(keyPlacement, table, constraint.FullOrdinals, indexName, isConstraint: false);
            var keyFilegroup = FilegroupFor(context.Batch, table, indexOptions.DataSpace);
            if (keyPlacement is null)
                RejectIndexOnEmptyFilegroup(context.Batch, table, keyFilegroup);
            var recreated = constraint.Recreated(isClustered, indexOptions);
            (recreated.PartitionDataCompression, recreated.PartitionXmlCompression) = PartitionCompressionsOf(keyPlacement, indexOptions, indexName);
            table.KeyConstraints.Replace(constraint, recreated);
            table.SettleIndexIds();
            if (isClustered)
            {
                table.Partitioning = keyPlacement;
                table.FilegroupId = keyFilegroup;
            }
            else
            {
                recreated.Partitioning = keyPlacement;
                recreated.FilegroupId = keyFilegroup;
            }
            var buildsEvery = isClustered && !constraint.IsClustered;
            NoteIndexBuild(context.Batch, table, buildsEvery ? null : recreated.IndexId);
            BuildStatistics(context.Batch, table, statistic => buildsEvery ? statistic.User is null : ReferenceEquals(statistic.State, recreated.Statistics));
            ExtendedEvents.XeObjectEvents.NoteIndexNamed(context.Batch, ExtendedEvents.XeEventKind.ObjectCreated, table, indexName);
            RecordDdlEvent(context, "CREATE_INDEX", EventSchemaName(targetTableName), indexName, "INDEX", table.Name, "TABLE");
            return true;
        }

        var index = new StoredIndex(
            indexName,
            replaced?.ObjectId ?? context.CurrentDatabase.AllocateObjectId(),
            isUnique,
            isClustered,
            resolvedKeyColumns,
            resolvedIncludeColumns,
            resolvedIncludeOrdinals,
            filter,
            filterDefinition,
            indexOptions);

        // A filtered index or one over a computed column stores the value of
        // an expression, so real refuses to build it from a session whose SET
        // options would read that expression differently (Msg 1934, naming
        // every offending option). A plain index over plain columns is
        // unaffected (probe-confirmed).
        // A table created under ANSI_NULLS OFF carries that capture, which
        // refuses such an index first (Msg 1935, probed 2026-10-04 against SQL
        // Server 2025).
        if ((filter is not null || IndexCoversComputedColumn(table, index)) && !table.UsesAnsiNulls)
            throw SimulatedSqlException.ObjectCreatedWithSetOptionsOff(table.Name, "ANSI_NULLS");
        if ((filter is not null || IndexCoversComputedColumn(table, index)) && IncorrectSetOptionNames(context) is { } setOptions)
            throw SimulatedSqlException.IncorrectSetOptions("CREATE INDEX", setOptions);

        // A hypothetical index is never built: no uniqueness check, no
        // placement, no storage — a catalog entry and a statistic (probed
        // 2026-10-02 against SQL Server 2025: a UNIQUE one admits duplicates).
        if (index.IsHypothetical)
        {
            table.SettleIndexIds();
            table.HypotheticalIndexes.Add(index);
            table.NoteStatisticsCreated(index.Name, context.CurrentDatabase.Collation);
            ExtendedEvents.XeObjectEvents.NoteIndexNamed(context.Batch, ExtendedEvents.XeEventKind.ObjectCreated, table, indexName);
            RecordDdlEvent(context, "CREATE_INDEX", EventSchemaName(targetTableName), indexName, "INDEX", table.Name, "TABLE");
            return true;
        }

        index.KeyMayExceedLimit = WarnOfWideIndexKey(context.Batch, table.Columns, [.. resolvedKeyColumns.Select(static key => key.ColumnOrdinal)], indexName, isClustered, rejectFixedOverflow: true);
        if (index.KeyMayExceedLimit)
        {
            table.KeysMayExceedLimit = true;
            SqlValue[]? existing = null;
            foreach (var rowBytes in table.Heap.EnumerateRows())
                RejectOversizedEntry(index.Name, index.KeyFullOrdinals, isClustered, DecodeFullRowWithComputed(table, rowBytes, context.Batch, ref existing));
        }
        var placement = PlacementFor(context.Batch, table, index.WrittenDataSpace);
        var filegroup = FilegroupFor(context.Batch, table, index.WrittenDataSpace);
        (index.PartitionDataCompression, index.PartitionXmlCompression) = PartitionCompressionsOf(placement, indexOptions, indexName);
        if (placement is null && indexOptions.StatisticsIncremental)
            throw SimulatedSqlException.StatisticsCannotBeIncremental(state: 9);
        if (IndexCoversComputedColumn(table, index))
            EvaluateIndexedComputedColumns(table, index, context.Batch);
        if (isUnique)
        {
            RequirePartitionColumnInUniqueKey(placement, table, [.. resolvedKeyColumns.Select(static key => key.ColumnOrdinal)], indexName, isConstraint: false);
            ValidateExistingRowsForUniqueIndex(table, index, context.Batch, qualifiedTableName);
        }
        if (placement is null)
            RejectIndexOnEmptyFilegroup(context.Batch, table, filegroup);

        if (replaced is not null)
        {
            index.IndexId = replaced.IndexId;
            table.Indexes.Replace(replaced, index);
        }
        else
        {
            table.SettleIndexIds();
            table.Indexes.Add(index);
        }
        // Building an index builds its statistic; a clustered one builds every
        // index, whose rows point into it, unless it replaces one of the same
        // key (probed 2026-12-27 against SQL Server 2025).
        var buildsAll = isClustered && !(replaced is not null && replaced.IsUnique == isUnique && resolvedKeyColumns.AsSpan().SequenceEqual(replaced.KeyColumns));
        table.SettleIndexIds();
        NoteIndexBuild(context.Batch, table, buildsAll ? null : index.IndexId);
        table.NoteStatisticsCreated(index.Name, context.CurrentDatabase.Collation);
        BuildStatistics(context.Batch, table, statistic => buildsAll ? statistic.User is null : ReferenceEquals(statistic.State, index.Statistics));
        if (isClustered)
        {
            table.Partitioning = placement;
            table.FilegroupId = filegroup;
        }
        else
        {
            index.Partitioning = placement;
            index.FilegroupId = filegroup;
        }
        ExtendedEvents.XeObjectEvents.NoteIndexNamed(context.Batch, ExtendedEvents.XeEventKind.ObjectCreated, table, indexName);
        RecordDdlEvent(context, "CREATE_INDEX", EventSchemaName(targetTableName), indexName, "INDEX", table.Name, "TABLE");
        return true;
    }

    /// <summary>
    /// Each partition's data and XML compression as <paramref name="options"/>
    /// writes them, which needs a partitioned index (probed 2026-10-05 against
    /// SQL Server 2025).
    /// </summary>
    private static (List<byte>? Data, List<byte>? Xml) PartitionCompressionsOf(Schemas.PartitionPlacement? placement, IndexOptions options, string indexName)
    {
        if (placement is null)
        {
            return options.CompressionOnPartitions || options.XmlPartitionCompressions is not null
                ? throw SimulatedSqlException.PartitionNumberOnUnpartitionedCreate(indexName)
                : (null, null);
        }

        SimulatedSqlException Missing(long number) => SimulatedSqlException.InvalidPartitionNumber(number, indexName, placement.Fanout, kind: "index");
        return (
            options.PartitionCompressions is { } data ? PartitionCompression.Apply(options.DataCompression ?? 0, null, placement.Fanout, data, Missing) : null,
            options.XmlPartitionCompressions is { } xml ? PartitionCompression.Apply(options.XmlCompression == true ? (byte)1 : (byte)0, null, placement.Fanout, xml, Missing, xml: true) : null);
    }

    /// <summary>
    /// Raises <b>Msg 10609</b> when a filtered index's predicate reads a
    /// computed column. Real refuses it whether or not the column is
    /// <c>PERSISTED</c>: deciding a row's membership means evaluating the
    /// predicate, and real won't key an index's contents on an expression it
    /// re-derives. The simulator accepting one was the more dangerous
    /// divergence direction — its filter evaluation reads the column out of a
    /// decoded row, where a non-persisted computed slot is NULL, so every such
    /// row silently fell outside the filter.
    /// </summary>
    private static void RejectComputedColumnInIndexFilter(
        HeapTable table, string indexName, string qualifiedTableName, BooleanExpression filter, bool forStatistics = false)
    {
        var collation = table.Names;
        string? offending = null;
        filter.VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
        {
            if (offending is not null)
                return;
            foreach (var column in table.Columns)
            {
                if (collation.Equals(column.Name, name.Leaf) && column.Computed is not null)
                {
                    offending = column.Name;
                    return;
                }
            }
        }));

        if (offending is not null)
            throw SimulatedSqlException.FilteredIndexOnComputedColumn(indexName, qualifiedTableName, offending, forStatistics);
    }

    /// <summary>
    /// Refuses a filter comparing a CLR-typed column (Msg 10619) or comparing a
    /// column with a constant the column would have to be converted to — an
    /// approximate number against an exact column, a non-string against a
    /// string column, a Unicode string against a non-Unicode one (Msg 10611);
    /// an exact number of higher precedence, money, a binary or a date string
    /// is converted to the column instead (probed 2026-10-05 against SQL Server
    /// 2025).
    /// </summary>
    private static void RejectFilterConstantTypes(BatchContext batch, HeapTable table, string indexName, string writtenTableName, BooleanExpression filter)
    {
        // The filter's types meet before its constants are judged (probed
        // 2026-12-30 against SQL Server 2025: a uniqueidentifier against 5 is
        // the binder's Msg 206).
        filter.Bind(batch, name => Array.Find(table.Columns, column => table.Names.Equals(column.Name, name.Leaf))?.Type ?? throw SimulatedSqlException.InvalidColumnName(name));
        filter.VisitFilterComparisons((name, constant) =>
        {
            if (Array.Find(table.Columns, column => table.Names.Equals(column.Name, name.Leaf)) is not { } column)
                return;
            if (column.Type is ClrUdtSqlType or HierarchyIdSqlType or SpatialSqlType)
                throw SimulatedSqlException.FilteredIndexOnClrColumn(indexName, writtenTableName, column.Name);
            SqlType constantType;
            try
            {
                constantType = constant.GetSqlType(batch, static name => throw SimulatedSqlException.InvalidColumnName(name));
            }
            catch (SimulatedSqlException)
            {
                return;
            }
            var columnType = column.Type;
            var columnIsString = columnType.Category == SqlTypeCategory.String;
            var refused = (constantType.Category == SqlTypeCategory.Approximate && columnType.Category != SqlTypeCategory.Approximate)
                || (columnIsString && constantType.Category != SqlTypeCategory.String && constantType is not (VarbinarySqlType or BinarySqlType))
                || (columnType is VarcharSqlType or CharSqlType && constantType is NVarcharSqlType or NCharSqlType)
                || (columnType is VarbinarySqlType or BinarySqlType && constantType is not (VarbinarySqlType or BinarySqlType));
            if (refused)
                throw SimulatedSqlException.FilterConstantOfHigherPrecedence(indexName, writtenTableName, column.Name);
            if (columnIsString || constantType.Category != SqlTypeCategory.String)
                return;
            try
            {
                _ = constant.Run(new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), batch)).CoerceTo(columnType);
            }
            catch (SimulatedSqlException)
            {
                throw SimulatedSqlException.FilterConstantNotConvertible(indexName, writtenTableName, column.Name);
            }
        });
    }

    /// <summary>The first sparse column of a clustered index's key, which takes none (Msg 1919 state 3, probed 2026-12-30 against SQL Server 2025).</summary>
    private static string? FirstSparseKey(HeapTable table, (string Name, bool IsDescending)[] keyColumns)
    {
        foreach (var (name, _) in keyColumns)
        {
            if (Array.Find(table.Columns, column => table.Names.Equals(column.Name, name)) is { IsSparse: true } sparse)
                return sparse.Name;
        }
        return null;
    }

    /// <summary>
    /// Whether an index's <c>DATA_COMPRESSION</c> meets a sparse column or
    /// column set, which no compressed index stands over (Msg 10622).
    /// </summary>
    private static bool IsCompressedOverSparse(IReadOnlyList<HeapColumn> columns, IndexOptions options) =>
        (options.DataCompression is > 0 || options.PartitionCompressions?.Exists(static clause => clause.Level > 0) == true)
            && columns.Any(static column => column.IsSparse || column.IsColumnSet);

    /// <summary>
    /// An inline index's column, whose absence (Msg 1911) real follows with
    /// the declaration's Msg 1750, at state 1 for an included one (probed
    /// 2026-10-06 and 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static int ResolveInlineIndexColumn(HeapTable table, string columnName, bool included)
    {
        try
        {
            return ResolveColumnOrdinal(table, columnName);
        }
        catch (SimulatedSqlException missing) when (missing.Number == 1911)
        {
            throw SimulatedSqlException.FollowedByConstraintNotCreated(missing, state: included ? (byte)1 : (byte)0);
        }
    }

    /// <summary>
    /// Builds the indexes declared inline in a CREATE TABLE, a table variable,
    /// a multi-statement function's return table or a table type's instance
    /// (the table-level <c>INDEX ix (cols)</c> and
    /// column-level <c>col type INDEX ix</c> forms) against the freshly-created
    /// <paramref name="table"/>. Each maps to the
    /// same <see cref="StoredIndex"/> the standalone CREATE INDEX builds
    /// (catalog metadata + seek acceleration), <c>UNIQUE</c>, <c>INCLUDE</c>, a
    /// filter and <c>IGNORE_DUP_KEY</c> included; the table is empty, so there
    /// are no existing rows for a unique one to check.
    /// </summary>
    internal static void AddInlineIndexes(BatchContext batch, HeapTable table, string writtenTableName, IReadOnlyList<PendingInlineIndex> pendingIndexes, int[]? objectIds = null)
    {
        var collation = table.Names;
        for (var position = 0; position < pendingIndexes.Count; position++)
        {
            var pending = pendingIndexes[position];
            // Two inline indexes of one declaration named alike are the
            // statement's own clash (probed 2026-10-06 against SQL Server 2025).
            for (var earlier = 0; earlier < position; earlier++)
            {
                if (collation.Equals(pendingIndexes[earlier].Name, pending.Name))
                    throw SimulatedSqlException.DuplicateNameInStatement(pending.Name, state: 1);
            }
            foreach (var existing in table.Indexes)
            {
                if (collation.Equals(existing.Name, pending.Name))
                    throw SimulatedSqlException.IndexAlreadyExists(pending.Name, writtenTableName);
            }
            foreach (var kc in table.KeyConstraints)
            {
                if (collation.Equals(kc.Name, pending.Name))
                    throw SimulatedSqlException.IndexAlreadyExists(pending.Name, writtenTableName);
            }
            if (pending.IsClustered)
            {
                var existingClustered =
                    table.KeyConstraints.FirstOrDefault(k => k.IsClustered)?.Name
                    ?? table.Indexes.FirstOrDefault(ix => ix.IsClustered)?.Name;
                if (existingClustered is not null)
                    throw SimulatedSqlException.MoreThanOneClusteredIndex(table.Name, existingClustered);
            }
            // Real accepts an inline index filtered on a computed column, then
            // fails every statement naming the table with Msg 207 and 4184
            // (probed 2026-12-30 against SQL Server 2025); CREATE INDEX's
            // refusal says what is wrong.
            // A constant CREATE INDEX refuses makes real end the session here
            // (probed 2026-12-30), so it is refused the same way too.
            if (pending.Filter is not null)
            {
                RejectComputedColumnInIndexFilter(table, pending.Name, writtenTableName, pending.Filter);
                try
                {
                    RejectFilterConstantTypes(batch, table, pending.Name, writtenTableName, pending.Filter);
                }
                catch (SimulatedSqlException refused) when (refused.Errors.Count == 1)
                {
                    throw SimulatedSqlException.FollowedByConstraintNotCreated(refused);
                }
            }
            if (pending.IsClustered && !pending.IsColumnstore && FirstSparseKey(table, pending.Columns) is { } sparse)
                throw SimulatedSqlException.FollowedByConstraintNotCreated(SimulatedSqlException.KeyColumnInvalidType(sparse, writtenTableName, state: 3));
            if (IsCompressedOverSparse(table.Columns, pending.Options))
                throw SimulatedSqlException.FollowedByConstraintNotCreated(SimulatedSqlException.CompressedIndexOverSparseColumns(pending.Name));

            if (pending.IsColumnstore)
            {
                try
                {
                    table.Indexes.Add(ResolveInlineColumnstoreIndex(table, pending, objectIds?[position] ?? batch.CurrentDatabase.AllocateObjectId()));
                }
                catch (SimulatedSqlException refused) when (refused.Number is 35307 or 35339 or 35343)
                {
                    throw SimulatedSqlException.FollowedByConstraintNotCreated(refused);
                }
                continue;
            }

            RejectDuplicateIndexColumns(collation, [.. pending.Columns.Select(static c => c.ColumnName)], pending.IncludeColumnNames, inline: true);
            var pendingColumns = ExpandGraphEndpointKeys(table, pending.Columns);
            var pendingIncludes = ExpandGraphEndpointKeys(table, pending.IncludeColumnNames);
            // CREATE TABLE's own index follows the refusal with Msg 1750, at
            // state 0 after a key's 1919 and state 1 after an included column's
            // 1999 (probed 2026-09-30 against SQL Server 2025).
            try
            {
                RejectIndexColumnTypes(table, [.. pendingColumns.Select(static c => c.ColumnName)], pendingIncludes, pending.Name, writtenTableName, inline: true);
            }
            catch (SimulatedSqlException refused) when (refused.Number is 1919 or 1999)
            {
                throw SimulatedSqlException.FollowedByConstraintNotCreated(refused, state: refused.Number == 1919 ? (byte)0 : (byte)1);
            }

            var keyColumns = new IndexKeyColumn[pendingColumns.Length];
            for (var i = 0; i < pendingColumns.Length; i++)
            {
                var fullOrdinal = ResolveInlineIndexColumn(table, pendingColumns[i].ColumnName, included: false);
                RejectRandomizedKeyColumn(table.Columns[fullOrdinal], table.Name, viaConstraint: true);
                RejectComputedKeyColumnNotIndexable(batch.CurrentDatabase, table.Columns, writtenTableName, table.Columns[fullOrdinal], pending.Name, viaConstraint: true);
                keyColumns[i] = new IndexKeyColumn(table.StorageOrdinals[fullOrdinal], fullOrdinal, pendingColumns[i].IsDescending);
            }
            var includeColumns = new int[pendingIncludes.Count];
            var includeOrdinals = new int[pendingIncludes.Count];
            for (var i = 0; i < includeColumns.Length; i++)
            {
                var fullOrdinal = ResolveInlineIndexColumn(table, pendingIncludes[i], included: true);
                if (table.Columns[fullOrdinal] is { Computed: not null, IsPersisted: false, ComputedDefinition: { } definition } included
                    && !Schemas.ModuleDeterminism.IsComputedColumnDeterministic(batch.CurrentDatabase, table.Columns, definition))
                {
                    throw SimulatedSqlException.ComputedColumnNotDeterministicForIndex(included.Name, writtenTableName, viaConstraint: true);
                }
                includeColumns[i] = table.StorageOrdinals[fullOrdinal];
                includeOrdinals[i] = fullOrdinal;
            }
            var index = new StoredIndex(
                pending.Name,
                objectIds?[position] ?? batch.CurrentDatabase.AllocateObjectId(),
                pending.IsUnique,
                pending.IsClustered,
                keyColumns,
                includeColumns,
                includeOrdinals,
                pending.Filter,
                pending.FilterDefinition,
                pending.Options);
            if (!table.IsTableVariable && !table.IsTypeTable)
                PlaceNewIndex(batch, table, index);
            table.Indexes.Add(index);
            table.NoteStatisticsCreated(index.Name, batch.CurrentDatabase.Collation);
        }
    }

    /// <summary>
    /// A declaration's columnstore index, checked as a standalone one is:
    /// one per table, and only columns its kind can hold.
    /// </summary>
    private static StoredIndex ResolveInlineColumnstoreIndex(HeapTable table, PendingInlineIndex pending, int objectId)
    {
        var collation = table.Names;
        if (table.Indexes.Exists(ix => ix.IsColumnstore))
            throw SimulatedSqlException.MultipleColumnstoreIndexes();
        RejectDuplicateIndexColumns(collation, [.. pending.Columns.Select(static c => c.ColumnName)], [], inline: true);
        var ordinals = pending.IsClustered
            ? [.. Enumerable.Range(0, table.Columns.Length)]
            : pending.Columns.Select(c => ResolveColumnOrdinal(table, c.ColumnName)).ToArray();
        foreach (var ordinal in ordinals)
        {
            if (!pending.IsClustered && table.Columns[ordinal].Computed is not null)
                throw SimulatedSqlException.ColumnstoreIndexComputedColumn(table.Columns[ordinal].Name, table.Name);
            if (ColumnstoreRefusesType(table.Columns[ordinal], pending.IsClustered))
                throw SimulatedSqlException.ColumnstoreUnsupportedType(table.Columns[ordinal].Name);
        }
        var fullOrdinals = pending.IsClustered ? [] : ordinals;
        return new StoredIndex(
            pending.Name,
            objectId,
            isUnique: false,
            pending.IsClustered,
            keyColumns: [],
            [.. fullOrdinals.Select(o => table.StorageOrdinals[o])],
            fullOrdinals,
            pending.Filter,
            pending.FilterDefinition,
            pending.Options,
            isColumnstore: true,
            columnstoreOrder: [.. pending.ColumnstoreOrder.Select(name => ResolveColumnOrdinal(table, name))]);
    }

    /// <summary>
    /// Refuses an index naming a column twice (Msg 1909), in its key list or
    /// between that and its <c>INCLUDE</c> list; an index declared inline in
    /// <c>CREATE TABLE</c> follows it with Msg 1750 state 0.
    /// </summary>
    private static void RejectDuplicateIndexColumns(Collation collation, string[] keyColumnNames, List<string> includeColumnNames, bool inline)
    {
        string[] all = [.. keyColumnNames, .. includeColumnNames];
        for (var i = 1; i < all.Length; i++)
        {
            for (var j = 0; j < i; j++)
            {
                if (!collation.Equals(all[i], all[j]))
                    continue;
                var duplicate = SimulatedSqlException.DuplicateIndexColumn(all[i], state: i < keyColumnNames.Length ? (byte)1 : (byte)2);
                throw inline ? SimulatedSqlException.ConstraintRefusedCompiling(duplicate) : duplicate;
            }
        }
    }

    /// <summary>
    /// Refuses a key or included column whose type an index can't hold, ahead
    /// of the name, the clustered-index and every later check: a LOB key is
    /// Msg 1919 naming the table as written, an <c>xml</c> key Msg 1977, a
    /// spatial key Msg 1978, and a <c>text</c> / <c>ntext</c> / <c>image</c>
    /// included column Msg 1999 (probed 2026-09-30 against SQL Server 2025:
    /// an index named like an existing one over an <c>nvarchar(max)</c> key is
    /// Msg 1919, not Msg 1913). An index CREATE TABLE declares
    /// (<paramref name="inline"/>) reports an <c>xml</c> or spatial key as Msg
    /// 1919 too. A name no column answers is left to the resolution that
    /// follows.
    /// </summary>
    private static void RejectIndexColumnTypes(HeapTable table, List<string> keyColumnNames, List<string> includeColumnNames, string indexName, string writtenTableName, bool inline = false)
    {
        foreach (var name in keyColumnNames)
        {
            switch (Array.Find(table.Columns, column => table.Names.Equals(column.Name, name)))
            {
                case { Type: XmlSqlType or SpatialSqlType } typed when inline:
                    throw SimulatedSqlException.KeyColumnInvalidType(typed.Name, writtenTableName);
                case { Type: XmlSqlType } xml:
                    throw SimulatedSqlException.IndexKeyOnXmlColumn(indexName, writtenTableName, xml.Name);
                case { Type: SpatialSqlType } spatial:
                    throw SimulatedSqlException.VectorKeyColumnInvalid(spatial.Name, writtenTableName, state: 1);
                case { Type: not (VectorSqlType or JsonSqlType), IsLob: true } lob:
                    throw SimulatedSqlException.KeyColumnInvalidType(lob.Name, writtenTableName);
                // A computed column's MAX type rides on its type alone.
                case { Computed: not null, Type: VarcharSqlType { length: SqlType.MaxLengthSentinel } or NVarcharSqlType { length: SqlType.MaxLengthSentinel } or VarbinarySqlType { length: SqlType.MaxLengthSentinel } } computedMax:
                    throw SimulatedSqlException.KeyColumnInvalidType(computedMax.Name, writtenTableName);
            }
        }
        foreach (var name in includeColumnNames)
        {
            if (Array.Find(table.Columns, column => table.Names.Equals(column.Name, name)) is { Type.IsLegacyLob: true } legacy)
                throw SimulatedSqlException.IncludedColumnInvalidType(legacy.Name, writtenTableName);
        }
    }

    /// <summary>
    /// An index's or statistic's written columns with each <c>$from_id</c> /
    /// <c>$to_id</c> of an edge table replaced by the object id and graph id
    /// columns it renders from, which are what real keys (probed 2026-10-11
    /// against SQL Server 2025).
    /// </summary>
    internal static (string ColumnName, bool IsDescending)[] ExpandGraphEndpointKeys(HeapTable table, (string ColumnName, bool IsDescending)[] columns)
    {
        if (table.GraphKind != GraphTableKind.Edge)
            return columns;
        var expanded = new List<(string ColumnName, bool IsDescending)>(columns.Length);
        foreach (var (name, descending) in columns)
        {
            if (GraphColumns.EndpointKeyNames(table.Columns, name) is { } pair)
                expanded.AddRange(pair.Select(column => (column, descending)));
            else
                expanded.Add((name, descending));
        }
        return [.. expanded];
    }

    /// <summary>An index's included or a statistic's columns, expanded as its key columns are.</summary>
    internal static List<string> ExpandGraphEndpointKeys(HeapTable table, List<string> columns) =>
        table.GraphKind != GraphTableKind.Edge
            ? columns
            : [.. columns.SelectMany(name => GraphColumns.EndpointKeyNames(table.Columns, name) ?? [name])];

    private static int ResolveColumnOrdinal(HeapTable table, string columnName)
    {
        for (var i = 0; i < table.Columns.Length; i++)
        {
            if (table.Names.Equals(table.Columns[i].Name, columnName))
                return i;
        }
        // A node's or edge's identifier keys an index as the graph id it
        // renders (probed 2026-10-05 against SQL Server 2025); the endpoint
        // pseudo-columns key as the column they name.
        return GraphColumns.IdentifierKeyOrdinal(table.Columns, columnName) is var graphId and >= 0 ? graphId
            : columnName.StartsWith('$') && Array.FindIndex(table.Columns, c => GraphColumns.IsPseudoColumnFor(c.Name, columnName)) is var pseudo and >= 0 ? pseudo
            : throw SimulatedSqlException.IndexColumnMissing(columnName);
    }

    /// <summary>
    /// Schema-qualified table name in the form <c>dbo.Table</c> — used in
    /// index-related error messages where SQL Server's wording always
    /// includes the schema (verbatim against probed Msg 1913 / 3701 / 3723).
    /// </summary>
    private static string FormatQualifiedTableName(MultiPartName written, HeapTable table) =>
        written.Count >= 2 ? $"{written.ImmediateQualifier}.{table.Name}" : $"{Database.DefaultSchemaName}.{table.Name}";

    /// <summary>
    /// Linear-scan validation of existing rows for a new UNIQUE index.
    /// Decodes each row's key tuple (and evaluates the WHERE filter when
    /// present, skipping rows whose filter doesn't evaluate true), raising
    /// Msg 1505 on the first duplicate. Filter-aware: rows excluded by the
    /// filter aren't checked, mirroring SQL Server's filtered-unique-index
    /// semantic.
    /// </summary>
    private static void ValidateExistingRowsForUniqueIndex(HeapTable table, StoredIndex index, BatchContext batch, string qualifiedTableName)
    {
        // Hashed rather than compared against every prior key: the walk this
        // replaces was quadratic in the table's row count, which a computed key
        // (whose every key read evaluates an expression) makes twice as costly.
        var seen = new HashSet<SqlValueKey>();
        var storedColumns = table.StoredColumns;
        var lobStore = table.Heap;

        // A filter, or a key naming a non-persisted computed column, needs the
        // whole row — the latter because the value exists nowhere else.
        var needsFullRow = index.Filter is not null || !index.KeysAreStored;
        SqlValue[]? fullRow = null;
        SqlValue[]? lowestDuplicate = null;

        foreach (var rowBytes in table.Heap.EnumerateRows())
        {
            if (needsFullRow)
            {
                fullRow = DecodeFullRowWithComputed(table, rowBytes, batch, ref fullRow);
                if (index.Filter is { } filter && EvaluateIndexFilter(filter, table, fullRow, batch) != true)
                    continue;
            }

            SqlValue[] key;
            if (index.KeysAreStored)
            {
                key = new SqlValue[index.KeyColumns.Length];
                for (var k = 0; k < index.KeyColumns.Length; k++)
                    key[k] = RowDecoder.DecodeColumn(storedColumns, rowBytes, index.KeyColumns[k].StorageOrdinal, lobStore);
            }
            else
            {
                key = ReadKeyByFullOrdinals(index.KeyFullOrdinals, fullRow!);
            }

            if (!seen.Add(new SqlValueKey(key)) && (lowestDuplicate is null || CompareIndexKeys(key, lowestDuplicate, index.KeyColumns) < 0))
                lowestDuplicate = key;
        }
        if (lowestDuplicate is not null)
            throw SimulatedSqlException.DuplicateKeyOnCreate(qualifiedTableName, index.Name, FormatIndexKeyValues(lowestDuplicate));
    }

    /// <summary>
    /// Orders two key tuples as the index orders them — each column ascending or
    /// descending as declared, a NULL lowest — which is the order real's sort
    /// meets duplicates in when it builds a unique index, so the duplicate a
    /// Msg 1505 quotes is the first in key order, not in write order (probed
    /// 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static int CompareIndexKeys(SqlValue[] x, SqlValue[] y, IndexKeyColumn[] columns) =>
        CompareIndexKeys(x, y, i => i < columns.Length && columns[i].IsDescending);

    /// <inheritdoc cref="CompareIndexKeys(SqlValue[], SqlValue[], IndexKeyColumn[])"/>
    internal static int CompareIndexKeys(SqlValue[] x, SqlValue[] y, Func<int, bool> isDescending)
    {
        for (var i = 0; i < x.Length; i++)
        {
            int c;
            if (x[i].IsNull || y[i].IsNull)
                c = x[i].IsNull == y[i].IsNull ? 0 : x[i].IsNull ? -1 : 1;
            else
                c = x[i].CompareTo(y[i]);
            if (c != 0)
                return isDescending(i) ? -c : c;
        }
        return 0;
    }

    /// <summary>
    /// Evaluates a filtered-index <c>WHERE</c> predicate against a single
    /// row. <paramref name="rowValues"/> is indexed in full-column order
    /// (matching <see cref="HeapTable.Columns"/>); the resolver maps a
    /// referenced column name to its slot via case-insensitive name
    /// compare, the same shape <c>EnforceCheckConstraints</c> uses.
    /// </summary>
    internal static bool? EvaluateIndexFilter(BooleanExpression filter, HeapTable table, SqlValue[] rowValues, BatchContext batch)
    {
        SqlValue ResolveByName(MultiPartName reference)
        {
            for (var k = 0; k < table.Columns.Length; k++)
            {
                if (table.Names.Equals(table.Columns[k].Name, reference.Leaf))
                    return rowValues[k];
            }
            throw SimulatedSqlException.InvalidColumnName(reference);
        }
        var runtime = new RuntimeContext(ResolveByName, batch);
        return filter.Run(runtime);
    }

    /// <summary>
    /// As the above, of a row's image, reading no column but the filter's: that
    /// of a deleted row may point at large values whose pages are gone.
    /// </summary>
    internal static bool? EvaluateIndexFilter(BooleanExpression filter, HeapTable table, byte[] image, BatchContext batch) =>
        filter.Run(new RuntimeContext(
            reference => Array.FindIndex(table.Columns, column => table.Names.Equals(column.Name, reference.Leaf)) is >= 0 and var ordinal
                ? RowDecoder.DecodeColumn(table.StoredColumns, image, table.StorageOrdinals[ordinal], table.Heap)
                : throw SimulatedSqlException.InvalidColumnName(reference), batch));

    /// <summary>
    /// Renders an index-violation key tuple for Msg 2601 the same way
    /// <c>FormatKeyValue</c> does for Msg 2627 (NULL as <c>&lt;NULL&gt;</c>,
    /// strings raw, numerics in invariant culture). Reuses the existing
    /// helper.
    /// </summary>
    internal static string FormatIndexKeyValues(SqlValue[] keyValues)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < keyValues.Length; i++)
        {
            if (i > 0)
                _ = sb.Append(", ");
            _ = sb.Append(FormatKeyValue(keyValues[i]));
        }
        return sb.ToString();
    }

    /// <summary>
    /// The clauses an index takes after its key list, standalone or declared
    /// inline in a <c>CREATE TABLE</c>: <c>INCLUDE (…)</c> where
    /// <paramref name="acceptsInclude"/> says (a column-level inline index
    /// takes none), a <c>WHERE</c> filter, <c>WITH (option = value, …)</c> and
    /// an <c>ON</c> placement, which rides back on
    /// <see cref="IndexOptions.DataSpace"/>. Every index option but
    /// <c>IGNORE_DUP_KEY</c>, the one with a semantic here, is discarded.
    /// </summary>
    private static (List<string> IncludeColumnNames, BooleanExpression? Filter, string? FilterDefinition, IndexOptions Options) ParseIndexTail(
        ParserContext context, string indexName, string tableLeaf, bool acceptsInclude, IndexOptionStatement statement = IndexOptionStatement.Unchecked, string? optionIndexName = null, bool refuseFilter = false, bool rangeIndex = false)
    {
        var includeColumnNames = new List<string>();
        if (acceptsInclude && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Include })
        {
            if (context.GetNextRequired() is not Operator { Character: '(' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            do
            {
                if (context.GetNextRequired() is not Name incCol)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                includeColumnNames.Add(incCol.Value);
                context.MoveNextRequired();
            } while (context.Token is Operator { Character: ',' });
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
        }

        BooleanExpression? filter = null;
        string? filterDefinition = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Where })
        {
            // A clustered index takes no filter: the parser stops at WHERE
            // (probed 2026-10-05 against SQL Server 2025).
            if (refuseFilter)
                throw SimulatedSqlException.SyntaxErrorNearText("WHERE");
            context.MoveNextRequired();
            RejectFilterPredicateKeywords(context);
            using (ParserScope.Enter(ref context.InFilterPredicate, true))
                filter = BooleanExpression.Parse(context);
            CheckFilterPredicate(filter, statistics: false, indexName, tableLeaf);
            // Render the parsed predicate into SQL Server's normalized
            // filter_definition form ([col]=(1) AND …) for sys.indexes. Null
            // when the predicate falls outside the renderable filtered grammar
            // — exactly the shapes a real server rejects in a filtered index.
            filterDefinition = filter.RenderFilterDefinition(context.Batch);
        }

        var options = ParseOptionalIndexWithClause(context, statement, optionIndexName, rangeIndex: rangeIndex)
            .WithDataSpace(ParseOptionalDataSpaceClause(context, out _));
        // An index's FILESTREAM_ON names where FILESTREAM data goes, which no
        // table here has (Msg 1716 state 2, probed 2026-10-05).
        if (statement == IndexOptionStatement.CreateIndex && context.Token is StringToken { Span: var fileStreamKeyword }
            && fileStreamKeyword.Equals("FILESTREAM_ON", StringComparison.OrdinalIgnoreCase))
        {
            if (context.GetNextRequired() is not Name)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            if (!context.Batch.IsSkipping)
                throw SimulatedSqlException.FileStreamOnWithoutFileStreamColumns(state: 2);
        }
        return (includeColumnNames, filter, filterDefinition, options);
    }

    /// <summary>
    /// The refusals a filtered index's or statistic's parsed <c>WHERE</c>
    /// meets, in the order real reports them: a variable (Msg 112), a
    /// subquery (Msg 1046), a comparison with a literal <c>NULL</c>
    /// (Msg 10620), then anything but an AND of column-against-constant
    /// comparisons (Msg 10735); probed 2026-09-30 against SQL Server 2025.
    /// </summary>
    internal static void CheckFilterPredicate(BooleanExpression filter, bool statistics, string objectName, string tableLeaf)
    {
        var hasVariable = false;
        var hasSubquery = false;
        filter.VisitOperandExpressions(operand => operand.Walk((node, _) =>
        {
            hasVariable |= node is VariableReference;
            hasSubquery |= node is ScalarSubqueryExpression;
            return true;
        }));
        if (hasVariable)
            throw SimulatedSqlException.VariablesNotAllowedInCreateIndex();
        if (hasSubquery)
            throw SimulatedSqlException.SubqueriesNotAllowedInThisContext();
        if (filter.FilterComparesToNullLiteral)
            throw SimulatedSqlException.FilterComparesToNullLiteral(statistics, objectName, tableLeaf);
        if (!filter.IsFilteredIndexShape)
        {
            throw statistics
                ? SimulatedSqlException.IncorrectFilteredStatisticsWhereClause(objectName, tableLeaf)
                : SimulatedSqlException.IncorrectFilteredIndexWhereClause(objectName, tableLeaf);
        }
    }

    /// <summary>
    /// The <see cref="HeapTable.Columns"/> indices a filter reads; a name the
    /// table lacks is Msg 207, which real reports ahead of the key columns'
    /// own Msg 1911, and one qualified by anything but the table's name alone,
    /// its schema included, Msg 4104 (probed 2026-12-27 against SQL Server
    /// 2025).
    /// </summary>
    internal static int[] BindFilterColumns(BatchContext batch, HeapTable table, BooleanExpression filter)
    {
        var collation = table.Names;
        List<int> ordinals = [];
        MultiPartName? missing = null;
        filter.VisitOperandExpressions(operand => operand.VisitColumnReferences(reference =>
        {
            // A temporary table is another name to its own filters (probed
            // 2026-12-27 against SQL Server 2025).
            RejectOtherQualifier(batch.CurrentDatabase, reference, table.Name.StartsWith('#') ? "" : table.Name);
            var found = Array.FindIndex(table.Columns, column => table.Names.Equals(column.Name, reference.Leaf));
            if (found < 0)
                missing ??= reference;
            else if (!ordinals.Contains(found))
                ordinals.Add(found);
        }));
        return missing is { } unresolved ? throw SimulatedSqlException.InvalidColumnName(unresolved) : [.. ordinals];
    }

    /// <summary>
    /// Whether a column in a table's own definition is qualified by something
    /// other than the table's name alone, the one form that binds there. A
    /// restore takes any: a rename leaves the name a definition was written
    /// with.
    /// </summary>
    internal static bool HasOtherQualifier(Database database, MultiPartName column, string tableName) =>
        column.Count > 1 && !(column.Count == 2 && database.Collation.Equals(column.ImmediateQualifier!, tableName)) && database.RestoringConnection is null;

    /// <summary>Raises Msg 4104 for a column <see cref="HasOtherQualifier"/> tells of.</summary>
    internal static void RejectOtherQualifier(Database database, MultiPartName column, string tableName)
    {
        if (HasOtherQualifier(database, column, tableName))
            throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(column.ToString());
    }

    /// <summary>
    /// A filtered index's WHERE takes only an AND of comparisons, so real
    /// refuses the other connectives as the parser meets them — Msg 156 at
    /// <c>OR</c>, <c>LIKE</c>, <c>BETWEEN</c>, <c>EXISTS</c> or a leading
    /// <c>NOT</c>, and Msg 102 near <c>NOT</c> for <c>NOT IN</c> (probed
    /// 2026-09-24 against SQL Server 2025). Scans ahead and restores the
    /// cursor, leaving the ordinary parse to build the predicate.
    /// </summary>
    private static void RejectFilterPredicateKeywords(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        var depth = 0;
        var expectTerm = true;
        Token? previous = null;
        while (context.Token is { } token)
        {
            switch (token)
            {
                case ReservedKeyword { Keyword: Keyword.With or Keyword.On } when depth == 0:
                case Operator { Character: ';' }:
                // The end of an inline index's element, whose list goes on, or
                // the next statement with no semicolon before it.
                case Operator { Character: ',' or ')' } when depth == 0:
                case var _ when depth == 0 && IsStatementBoundary(token):
                    context.RestoreCheckpoint(checkpoint);
                    return;
                case ReservedKeyword { Keyword: Keyword.Or or Keyword.Like or Keyword.Between or Keyword.Exists } keyword:
                    throw SimulatedSqlException.SyntaxErrorNearKeyword(keyword);
                case ReservedKeyword { Keyword: Keyword.Not } keyword when previous is not ReservedKeyword { Keyword: Keyword.Is }:
                    throw expectTerm ? SimulatedSqlException.SyntaxErrorNearKeyword(keyword) : SimulatedSqlException.SyntaxErrorNearText("NOT");
                case Operator { Character: '(' }:
                    depth++;
                    break;
                case Operator { Character: ')' }:
                    depth--;
                    break;
            }
            expectTerm = token is Operator { Character: '(' } or ReservedKeyword { Keyword: Keyword.And };
            previous = token;
            if (!context.MoveNext())
                break;
        }
        context.RestoreCheckpoint(checkpoint);
    }
}
