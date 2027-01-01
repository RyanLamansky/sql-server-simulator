using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// The column definitions of one <c>ALTER TABLE … ADD</c> list, collected
    /// element by element while <see cref="TryParseAlterTableAddConstraint"/>
    /// walks the list and applied together by <see cref="ApplyAddedColumns"/>
    /// before any constraint element of the list runs.
    /// </summary>
    /// <remarks>
    /// Column definition grammar is the same as <c>CREATE TABLE</c>'s column-
    /// list path — type with optional length / scale; any combination of
    /// <c>IDENTITY</c> / <c>NULL</c>|<c>NOT NULL</c> / <c>DEFAULT</c> /
    /// <c>PRIMARY KEY</c>|<c>UNIQUE</c> / <c>CHECK</c> / <c>REFERENCES</c> /
    /// <c>CONSTRAINT</c>-name forms; computed columns via <c>name AS expr</c>.
    /// Shared via <see cref="ParseOneColumnIntoLists"/>.
    /// </remarks>
    private sealed class AddedColumns
    {
        public readonly HeapTable Table;
        public readonly List<HeapColumn?> HeapColumns = [];
        public readonly List<bool> ExplicitNull = [];
        public readonly List<(KeyConstraintKind Kind, string? Name, int[] FullOrdinals, bool? Clustered, IndexOptions Options, bool[] Descending)> PendingKeys = [];
        public readonly List<(string? Name, BooleanExpression Predicate, string? InlineColumn, string Definition, bool NotForReplication)> PendingChecks = [];
        public readonly List<(int Index, string Name, Expression Expression, bool Persisted, bool Nullable, string Definition)> PendingComputed = [];
        public readonly List<PendingForeignKey> PendingForeignKeys = [];

        /// <summary>The foreign keys to the table itself, which may rest on a key or an index the list adds (probed 2027-01-01 against SQL Server 2025).</summary>
        public readonly List<PendingForeignKey> OwnForeignKeys = [];
        public readonly List<int> WithValuesColumns = [];

        /// <summary>A <c>PERIOD FOR SYSTEM_TIME</c> element of the list, naming the period pair its columns declare.</summary>
        public readonly List<(string StartCol, string EndCol)> PendingPeriod = [];
        private int identityCount;

        /// <summary>Whether the list has constraints of its own beside the columns.</summary>
        public bool AddsConstraints;

        /// <summary>The table as the statement names it, as a column it already has is reported (probed 2027-01-01 against SQL Server 2025).</summary>
        public readonly string WrittenName;

        public AddedColumns(ParserContext context, MultiPartName tableName)
        {
            this.WrittenName = tableName.Written;
            // Resolved in skip mode too, for the ordinals a column error names.
            // A missing table defers the statement there (Msg 4902 is a
            // deferrable name error), so no column is checked before it.
            if (!context.Batch.TryResolveTable(tableName, out var table))
            {
                RejectVariableAhead(context);
                RejectIndexOptionsAhead(context);
                throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
            }
            this.Table = table;
            this.identityCount = table.IdentityOrdinal >= 0 ? 1 : 0;
            // A table whose clustered index is disabled takes no new column
            // (probed 2026-10-05 against SQL Server 2025).
            if (!context.Batch.IsSkipping && DisabledClusteredIndexName(table) is { } disabled)
                throw SimulatedSqlException.OperationOnTableWithDisabledClusteredIndex(table.Name, disabled);
        }

        /// <summary>
        /// Real refuses a declared variable in what the statement adds while
        /// it parses, ahead of the missing table that defers the rest — so the
        /// batch fails as it compiles, its earlier CREATE TABLE never running
        /// (probed 2026-10-06 against SQL Server 2025). Leaves the cursor where
        /// it was.
        /// </summary>
        private static void RejectVariableAhead(ParserContext context)
        {
            if (context.VariablesRefusedIn is not { } statement)
                return;
            var checkpoint = context.SaveCheckpoint();
            var depth = 0;
            while (context.Token is { } token && (depth > 0 || (token is not Operator { Character: ';' } && !IsStatementBoundary(token))))
            {
                switch (token)
                {
                    case Operator { Character: '(' }:
                        depth++;
                        break;
                    case Operator { Character: ')' }:
                        depth--;
                        break;
                    case AtPrefixedString variable when context.Batch.Variables.ContainsKey(variable.Value):
                        throw SimulatedSqlException.VariablesNotAllowed(statement);
                }
                context.MoveNextOptional();
            }
            context.RestoreCheckpoint(checkpoint);
        }

        /// <summary>
        /// Real checks a key's <c>WITH (…)</c> option names as the statement
        /// parses, so one ALTER TABLE doesn't take fails the batch even where
        /// the missing table defers the rest (probed 2026-10-07 against SQL
        /// Server 2025: the CREATE TABLE ahead of it in the batch never runs).
        /// Leaves the cursor where it was.
        /// </summary>
        private static void RejectIndexOptionsAhead(ParserContext context)
        {
            var checkpoint = context.SaveCheckpoint();
            var hash = false;
            Token? previous = null;
            while (context.Token is { } token)
            {
                switch (token)
                {
                    // A mask's or an encryption's own WITH list.
                    case ReservedKeyword { Keyword: Keyword.With } when previous is UnquotedString { Span: var word }
                        && (word.Equals("MASKED", StringComparison.OrdinalIgnoreCase) || word.Equals("ENCRYPTED", StringComparison.OrdinalIgnoreCase)):
                        break;
                    // A type's length, a key's column list, a CHECK's predicate.
                    case Operator { Character: '(' }:
                        Selection.SkipBalancedParens(context);
                        break;
                    case Operator { Character: ',' }:
                        hash = false;
                        break;
                    case UnquotedString { Span: var word } when word.Equals("HASH", StringComparison.OrdinalIgnoreCase):
                        hash = true;
                        break;
                    // WITH would read as a statement boundary, a CTE's opener.
                    case ReservedKeyword { Keyword: Keyword.With }:
                        var withAt = context.SaveCheckpoint();
                        var options = context.GetNextOptional() is Operator { Character: '(' };
                        context.RestoreCheckpoint(withAt);
                        if (!options)
                        {
                            context.RestoreCheckpoint(checkpoint);
                            return;
                        }
                        _ = ParseOptionalIndexWithClause(context, IndexOptionStatement.AlterTable, rangeIndex: !hash);
                        previous = null;
                        continue;
                    case Operator { Character: ';' }:
                    case var _ when IsStatementBoundary(token):
                        context.RestoreCheckpoint(checkpoint);
                        return;
                }
                previous = token;
                context.MoveNextOptional();
            }
            context.RestoreCheckpoint(checkpoint);
        }

        /// <summary>Parses one column definition, leaving the cursor on the token after it.</summary>
        public void ParseOne(ParserContext context)
        {
            using var declared = ParserScope.Enter(ref context.DeclaredColumnTypes, DeclaredColumnTypesOf(context, this.Table.Columns, this.HeapColumns));
            using var database = ParserScope.Enter(ref context.ColumnsDatabase, TableDatabaseFor(context.Batch, this.Table.Name, this.Table.OwningDatabase ?? context.Batch.CurrentDatabase));
            ParseOneColumnIntoLists(
                context,
                this.Table.Name,
                isTableVariable: false,
                isTableType: false,
                this.HeapColumns,
                this.ExplicitNull,
                this.PendingKeys,
                this.PendingChecks,
                this.PendingComputed,
                this.PendingPeriod,
                this.PendingForeignKeys,
                ref this.identityCount,
                withValuesColumns: this.WithValuesColumns,
                ordinalOffset: this.Table.Columns.Length,
                existingColumns: this.Table.Columns);
        }
    }

    /// <summary>
    /// The <see cref="ParserContext.DeclaredColumnTypes"/> of an <c>ALTER TABLE … ADD</c>: the table's
    /// columns, then any the same statement adds ahead of the one parsing.
    /// </summary>
    private static Func<MultiPartName, SqlType?> DeclaredColumnTypesOf(ParserContext context, HeapColumn[] existing, List<HeapColumn?>? added)
    {
        var collation = context.CurrentDatabase.Collation;
        return name => name.Count != 1 ? null
            : (Array.Find(existing, column => collation.Equals(column.Name, name.Leaf))
                ?? added?.Find(column => column is not null && collation.Equals(column.Name, name.Leaf)))?.Type;
    }

    /// <summary>
    /// Adds the columns an <c>ALTER TABLE … ADD</c> list defined, with their
    /// inline constraints, and re-encodes every row against the widened
    /// schema. A column the list's table-level <c>PRIMARY KEY</c> names
    /// (<paramref name="primaryKeyColumns"/>) is NOT NULL unless declared
    /// <c>NULL</c>, as <c>CREATE TABLE</c> promotes one (probed 2026-09-25
    /// against SQL Server 2025). Returns what puts the table's columns and
    /// rows back if a later element of the list fails; a failure here puts
    /// them back itself.
    /// </summary>
    /// <remarks>
    /// Enforces Msg 2705 (duplicate column name on the table) and Msg 4901
    /// (NOT NULL without DEFAULT / IDENTITY / ROWVERSION on a non-empty
    /// table). New PK / UNIQUE / CHECK / FK declarations are resolved via the
    /// same pipelines CREATE TABLE uses, with full ordinals shifted by the
    /// existing column count. The rewrite is eager regardless of column
    /// nullability or DEFAULT shape, which keeps <see cref="RowDecoder"/>
    /// simple at the cost of an O(rows) scan (real has a metadata-only
    /// optimization for many shapes).
    /// </remarks>
    private static AddedColumnsUndo ApplyAddedColumns(ParserContext context, AddedColumns added, List<string>? primaryKeyColumns, List<string>? constraintNames)
    {
        var table = added.Table;
        // A history table's columns follow its base's, never a statement of
        // their own (probed 2026-10-04 against SQL Server 2025).
        if (table.IsHistoryTable)
            throw SimulatedSqlException.HistoryTableColumnChange("ADD", null, QualifyTableName(table, context.Batch.DatabaseFor(table)));
        var heapColumns = added.HeapColumns;
        var pendingChecks = added.PendingChecks;
        var collation = table.Names;
        var tableIsEmpty = true;
        foreach (var _ in table.Heap.EnumerateRows())
        {
            tableIsEmpty = false;
            break;
        }

        var newNames = BindAddedColumns(context, added, primaryKeyColumns, constraintNames);
        // State 4 for a name the table already has, where one the list repeats
        // is state 3 (probed 2026-09-25 against SQL Server 2025), ahead of a
        // constraint's name that is taken too (probed 2027-01-01).
        foreach (var column in heapColumns)
        {
            if (Array.Exists(table.Columns, existing => collation.Equals(existing.Name, column!.Name)))
                throw SimulatedSqlException.DuplicateColumnInTable(column!.Name, added.WrittenName, 4);
        }
        foreach (var name in newNames)
            AssertConstraintNameUnique(table, name, context.Batch);

        var existingCount = table.Columns.Length;
        var newColumns = new HeapColumn[heapColumns.Count];
        for (var i = 0; i < heapColumns.Count; i++)
        {
            if (heapColumns[i] is null)
                throw new InvalidOperationException($"Computed-column resolution left index {i} unresolved.");
            newColumns[i] = heapColumns[i]!;
        }
        if (!context.Batch.Connection.AnsiPadding)
            newColumns = UnderSessionAnsiPadding(newColumns, context.Batch.Connection);

        // A table holds one ROWGUIDCOL; adding a second is Msg 8196 state 16.
        if (Array.Exists(newColumns, column => column.IsRowGuidCol) && Array.Exists(table.Columns, column => column.IsRowGuidCol))
            throw SimulatedSqlException.MultipleRowGuidColumns(16);

        if (added.PendingKeys.Exists(static key => key.Kind == KeyConstraintKind.PrimaryKey) && table.KeyConstraints.Exists(static key => key.Kind == KeyConstraintKind.PrimaryKey))
            throw SimulatedSqlException.PrimaryKeyAlreadyExists(table.Name);

        if (!tableIsEmpty)
        {
            foreach (var c in newColumns)
            {
                // A computed column has a value for every row (probed 2026-12-30
                // against SQL Server 2025).
                if (c.Computed is not null)
                    continue;
                if (c.Nullable || c.Default is not null || c.Identity is not null || c.Type == SqlType.RowVersion)
                    continue;
                throw SimulatedSqlException.AddColumnRequiresDefaultOrNullable(c.Name, table.Name);
            }
        }

        if (Array.Exists(newColumns, static column => column.IsSparse || column.IsColumnSet) && HoldsCompressedRows(table))
            throw SimulatedSqlException.SparseColumnsIncompatibleWithCompression(table.Name);

        // A system-versioned table's history takes the columns too, which
        // refuses an identity or a computed column outright, and a sparse one
        // the engine-built history's PAGE compression can't hold (probed
        // 2026-10-04 against SQL Server 2025).
        var history = table.SystemVersioning;
        if (history is not null)
        {
            foreach (var c in newColumns)
            {
                if (c.Identity is not null)
                    throw SimulatedSqlException.HistoryTableCannotTakeIdentity(QualifyTableName(history, context.Batch.DatabaseFor(history)));
                if (c.Computed is not null)
                    throw SimulatedSqlException.ComputedColumnWhileSystemVersioned();
                if (c.IsSparse && history.PageCompressed)
                    throw SimulatedSqlException.SparseColumnsIncompatibleWithCompression(history.Name);
            }
        }

        // Shift PK / UQ FullOrdinals to the combined-column index space. A key
        // written without CLUSTERED over a table that has a clustered index is
        // nonclustered, as ADD CONSTRAINT's is (probed 2026-12-30 against SQL
        // Server 2025).
        var clusteredName = table.KeyConstraints.FirstOrDefault(static key => key.IsClustered)?.Name
            ?? table.Indexes.FirstOrDefault(static index => index.IsClustered)?.Name;
        var shiftedKeys = new List<(KeyConstraintKind Kind, string? Name, int[] FullOrdinals, bool? Clustered, IndexOptions Options, bool[] Descending)>();
        foreach (var k in added.PendingKeys)
        {
            if (clusteredName is not null && k.Clustered == true)
                throw SimulatedSqlException.FollowedByConstraintNotCreated(SimulatedSqlException.MoreThanOneClusteredIndex(table.Name, clusteredName));
            int[] shifted = [.. k.FullOrdinals.Select(ordinal => ordinal + existingCount)];
            shiftedKeys.Add((k.Kind, k.Name, shifted, clusteredName is null ? k.Clustered : false, k.Options, k.Descending));
        }

        var undo = new AddedColumnsUndo(table);
        var originalKeyCount = table.KeyConstraints.Items.Length;
        var originalCheckCount = table.CheckConstraints.Items.Length;
        var originalFkCount = table.OutgoingForeignKeys.Items.Length;

        var combined = new HeapColumn[existingCount + newColumns.Length];
        Array.Copy(table.Columns, combined, existingCount);
        Array.Copy(newColumns, 0, combined, existingCount, newColumns.Length);
        RejectTooManyColumns(combined, table.Name);
        RejectOversizedMinimumRow(combined, table.Name);
        table.Columns = combined;
        table.RecomputeStorageProjections();
        table.AdoptColumnSet();
        // Each added column takes the next id past the watermark, so it never
        // reuses the id of a previously dropped column (probe-confirmed).
        table.AssignColumnIds();

        var tableDatabase = TableDatabaseFor(context.Batch, table.Name, table.OwningDatabase ?? context.CurrentDatabase);
        try
        {
            if (shiftedKeys.Count > 0)
            {
                var resolved = ResolveKeyConstraints(table.Name, combined, shiftedKeys, tableDatabase, context.Batch.CurrentStatement.UtcNow);
                foreach (var kc in resolved)
                {
                    table.KeyConstraints.Add(kc);
                    table.NoteStatisticsCreated(kc.Name, context.CurrentDatabase.Collation);
                }
            }

            if (pendingChecks.Count > 0)
            {
                var checks = ResolveCheckConstraints(table.Name, pendingChecks, tableDatabase, context.Batch.CurrentStatement.UtcNow, columns: [.. table.Columns]);
                foreach (var ck in checks)
                    table.CheckConstraints.Add(ck);
            }

            if (added.PendingForeignKeys.Count > 0)
            {
                var shiftedForeignKeys = new List<PendingForeignKey>();
                foreach (var pf in added.PendingForeignKeys)
                {
                    var shifted = new int[pf.ChildFullOrdinals.Length];
                    for (var i = 0; i < shifted.Length; i++)
                        shifted[i] = pf.ChildFullOrdinals[i] + existingCount;
                    var own = added.AddsConstraints && context.Batch.TryResolveTable(pf.ReferencedTable, out var referenced) && ReferenceEquals(referenced, table);
                    (own ? added.OwnForeignKeys : shiftedForeignKeys).Add(pf.WithChildFullOrdinals(shifted));
                }
                ResolveForeignKeys(table, shiftedForeignKeys, context);
            }

            RewriteHeapForAddColumns(table, newColumns, existingCount, added.WithValuesColumns, context,
                writesRows: pendingChecks.Count > 0 || added.PendingForeignKeys.Count > 0);

            // The rows the rewrite filled meet the columns' own constraints:
            // a NOT NULL default a CHECK refuses is Msg 547, and a UNIQUE over
            // a column every row fills alike — NULL included — Msg 1505
            // (probed 2026-10-01 against SQL Server 2025).
            for (var i = originalKeyCount; i < table.KeyConstraints.Items.Length; i++)
                ValidateExistingRowsForKeyConstraint(table, table.KeyConstraints.Items[i], context.Batch);
            for (var i = originalCheckCount; i < table.CheckConstraints.Items.Length; i++)
                ValidateExistingRowsForCheckConstraint(context, table, table.CheckConstraints.Items[i]);
            for (var i = originalFkCount; i < table.OutgoingForeignKeys.Items.Length; i++)
                ValidateExistingRowsForForeignKey(context, table, table.OutgoingForeignKeys.Items[i]);
            if (history is not null)
                undo.History = AddHistoryColumns(context, history, newColumns, added.WithValuesColumns);
        }
        catch
        {
            // Roll back partial schema mutation on any post-mutate failure —
            // including the watermark, so a failed ADD doesn't consume ids.
            undo.Restore();
            while (table.KeyConstraints.Items.Length > originalKeyCount)
                table.KeyConstraints.RemoveAt(table.KeyConstraints.Items.Length - 1);
            while (table.CheckConstraints.Items.Length > originalCheckCount)
                table.CheckConstraints.RemoveAt(table.CheckConstraints.Items.Length - 1);
            while (table.OutgoingForeignKeys.Items.Length > originalFkCount)
            {
                var stale = table.OutgoingForeignKeys.Items[^1];
                table.OutgoingForeignKeys.RemoveAt(table.OutgoingForeignKeys.Items.Length - 1);
                _ = stale.ReferencedTable.IncomingForeignKeys.Remove(stale);
            }
            throw;
        }

        WarnOfOversizedMaximumRow(context.Batch, table.Columns, table.Name, state: 2);
        return undo;
    }

    /// <summary>
    /// Settles the columns an ADD list defines, against the table as it stands
    /// and touching nothing of it: computed columns take their type, the
    /// list's PRIMARY KEY makes its columns NOT NULL, and what the definitions
    /// alone decide is refused — as the batch compiles, so that nothing of it
    /// runs (probed 2026-12-30 against SQL Server 2025). A column the table
    /// already has, and what its rows or indexes refuse, wait for the run.
    /// </summary>
    /// <returns>The names the definitions give their constraints, the table's others to be told apart from as the statement runs.</returns>
    private static List<string> BindAddedColumns(ParserContext context, AddedColumns added, List<string>? primaryKeyColumns, List<string>? constraintNames)
    {
        var table = added.Table;
        var heapColumns = added.HeapColumns;
        var collation = table.Names;
        if (added.PendingComputed.Count > 0)
            ResolveComputedColumnsForAddColumn(context.Batch, collation, table, heapColumns, added.PendingComputed);

        for (var i = 1; i < heapColumns.Count; i++)
        {
            if (heapColumns.FindIndex(column => collation.Equals(column!.Name, heapColumns[i]!.Name)) < i)
                throw SimulatedSqlException.DuplicateColumnInTable(heapColumns[i]!.Name, table.Name, 3);
        }
        var names = ConstraintNamesOf(collation, heapColumns, added.PendingKeys, added.PendingChecks, added.PendingForeignKeys, []);
        foreach (var name in names)
        {
            if (constraintNames?.Exists(other => collation.Equals(other, name)) == true)
                throw SimulatedSqlException.DuplicateNameInStatement(name);
        }

        RejectNullablePrimaryKeyColumns(table, primaryKeyColumns, added);

        // An added column's inline CHECK may not read a non-persisted computed
        // column — Msg 1764, over the pre-existing columns as well as the ones
        // this statement adds.
        List<HeapColumn?> visible = [.. table.Columns, .. heapColumns];
        if (added.PendingChecks.Count > 0)
        {
            BindCheckConstraints(context.Batch, visible, added.PendingChecks, table.Name);
            RejectChecksOverNonPersistedComputedColumns(collation, table.Name, visible, added.PendingChecks);
            RejectInlineChecksOfOtherColumns(collation, table.Name, added.PendingChecks);
        }
        if (!table.KeyConstraints.Exists(static key => key.Kind == KeyConstraintKind.PrimaryKey) || !added.PendingKeys.Exists(static key => key.Kind == KeyConstraintKind.PrimaryKey))
        {
            RejectUnusableKeys(table.Name, table.Name, visible!,
                [.. added.PendingKeys.Select(key => key with { FullOrdinals = [.. key.FullOrdinals.Select(ordinal => ordinal + table.Columns.Length)] })]);
        }
        return names;
    }

    /// <summary>
    /// Makes NOT NULL the added columns a list's PRIMARY KEY names, as
    /// <c>CREATE TABLE</c> does, and refuses one written <c>NULL</c> or a
    /// nullable column of the table's own (Msg 8111) — which a batch that
    /// makes the column NOT NULL just ahead of the key meets too, compiled
    /// against the table as it was (probed 2026-12-30 against SQL Server
    /// 2025). A table with a primary key refuses the second first, as the
    /// statement runs.
    /// </summary>
    private static void RejectNullablePrimaryKeyColumns(HeapTable table, List<string>? primaryKeyColumns, AddedColumns? added)
    {
        if (primaryKeyColumns is null || table.KeyConstraints.Exists(static key => key.Kind == KeyConstraintKind.PrimaryKey))
            return;
        foreach (var name in primaryKeyColumns)
        {
            var at = added is null ? -1 : added.HeapColumns.FindIndex(column => table.Names.Equals(column!.Name, name));
            var column = at >= 0 ? added!.HeapColumns[at] : Array.Find(table.Columns, column => table.Names.Equals(column.Name, name));
            if (column is not { Nullable: true } || IsTypeNoKeyTakes(column))
                continue;
            if (at < 0 || added!.ExplicitNull[at] || column is { Computed: not null, IsPersisted: false })
                throw SimulatedSqlException.PrimaryKeyOnNullableColumn(table.Name);
            added.HeapColumns[at] = WithNotNull(column);
        }
    }

    /// <summary>
    /// What <see cref="ApplyAddedColumns"/> changed about the table itself —
    /// its column array, the column-id watermark and its rows, which the
    /// rewrite moved to a fresh <see cref="Heap"/> — so a later element of
    /// the same ADD list that fails can put them back. The constraint lists
    /// are the caller's to restore.
    /// </summary>
    private sealed class AddedColumnsUndo(HeapTable table)
    {
        private readonly HeapColumn[] columns = table.Columns;
        private readonly int maxColumnId = table.MaxColumnIdUsed;
        private readonly Heap heap = table.Heap;
        private readonly HeapColumn[]? layout = table.Heap.ReclaimColumns;

        /// <summary>The history table's own undo, when the table is system-versioned.</summary>
        public AddedColumnsUndo? History;

        public void Restore()
        {
            table.Heap = this.heap;
            table.Columns = this.columns;
            table.RecomputeStorageProjections();
            this.heap.ReclaimColumns = this.layout;
            table.MaxColumnIdUsed = this.maxColumnId;
            this.History?.Restore();
        }
    }

    /// <summary>
    /// Adds to <paramref name="history"/> the plain counterparts of the columns
    /// an <c>ALTER TABLE … ADD</c> gave its system-versioned base — no
    /// identity, default or constraint, as a built history mirrors its base —
    /// filling its rows the way the base's were filled, a NOT NULL column's
    /// default included (probed 2026-10-04 against SQL Server 2025). Returns
    /// what puts the history back.
    /// </summary>
    private static AddedColumnsUndo AddHistoryColumns(ParserContext context, HeapTable history, HeapColumn[] baseColumns, List<int> withValuesColumns)
    {
        RecordTableDdlUndo(context, history);
        var undo = new AddedColumnsUndo(history);
        var historyColumns = new HeapColumn[baseColumns.Length];
        var defaults = new Expression?[baseColumns.Length];
        for (var i = 0; i < baseColumns.Length; i++)
        {
            var c = baseColumns[i];
            historyColumns[i] = new HeapColumn(c.Name, c.Type, c.MaxLength, c.Nullable, collation: c.Collation, spelledNumeric: c.SpelledNumeric)
            {
                AliasType = c.AliasType,
                IsSparse = c.IsSparse,
            };
            defaults[i] = c.Default;
        }
        var existingCount = history.Columns.Length;
        var combined = new HeapColumn[existingCount + historyColumns.Length];
        Array.Copy(history.Columns, combined, existingCount);
        Array.Copy(historyColumns, 0, combined, existingCount, historyColumns.Length);
        history.Columns = combined;
        history.RecomputeStorageProjections();
        history.AssignColumnIds();
        try
        {
            RewriteHeapForAddColumns(history, historyColumns, existingCount, withValuesColumns, context, defaults);
        }
        catch
        {
            undo.Restore();
            throw;
        }
        return undo;
    }

    private static void ResolveComputedColumnsForAddColumn(
        BatchContext batch,
        Collation collation,
        HeapTable table,
        List<HeapColumn?> heapColumns,
        List<(int Index, string Name, Expression Expression, bool Persisted, bool Nullable, string Definition)> pendingComputed)
    {
        SqlType ResolveReference(MultiPartName reference)
        {
            RejectOtherQualifier(batch.CurrentDatabase, reference, table.Name);
            foreach (var existing in table.Columns)
            {
                if (collation.Equals(existing.Name, reference.Leaf))
                {
                    return existing.Computed is not null
                        ? throw SimulatedSqlException.ComputedColumnReferencedInComputed(existing.Name, table.Name)
                        : existing.Type;
                }
            }
            for (var i = 0; i < heapColumns.Count; i++)
            {
                if (heapColumns[i] is { } sibling && collation.Equals(sibling.Name, reference.Leaf))
                {
                    return sibling.Computed is not null
                        ? throw SimulatedSqlException.ComputedColumnReferencedInComputed(sibling.Name, table.Name)
                        : sibling.Type;
                }
            }
            throw SimulatedSqlException.InvalidColumnName(reference);
        }

        // Same rule CREATE TABLE applies: the expression's own nullability is
        // the column's.
        bool ResolveReferenceNullable(MultiPartName reference)
        {
            foreach (var existing in table.Columns)
            {
                if (collation.Equals(existing.Name, reference.Leaf))
                    return existing.Nullable;
            }
            foreach (var sibling in heapColumns)
            {
                if (sibling is not null && collation.Equals(sibling.Name, reference.Leaf))
                    return sibling.Nullable;
            }
            return true;
        }

        foreach (var pc in pendingComputed)
        {
            if (Parser.Expressions.XmlMethodCall.AppearsIn(pc.Expression))
                throw SimulatedSqlException.XmlMethodInComputedColumn(pc.Name, table.Name, "ALTER TABLE", tableVariable: false);
            RejectNullComputedColumn(pc.Expression, pc.Definition, table.Columns.Length + pc.Index + 1);
            // Same PERSISTED gate CREATE TABLE applies, under ALTER's own verb
            // (probe-confirmed Msg 1934 "ALTER TABLE failed …").
            if (pc.Persisted && !batch.IsSkipping && IncorrectSetOptionNames(batch.Parser) is { } setOptions)
                throw SimulatedSqlException.IncorrectSetOptions("ALTER TABLE", setOptions);
            if (pc.Persisted && !batch.IsSkipping)
            {
                var scope = new List<HeapColumn?>(table.Columns.Length + heapColumns.Count);
                scope.AddRange(table.Columns);
                scope.AddRange(heapColumns);
                RejectNondeterministicPersisted(batch.Parser, scope, pc.Name, table.Name, pc.Definition);
            }
            if (batch.Connection.Simulation.DeclaresColumnEncryption)
                Parser.Expressions.Reference.RejectEncryptedArguments(pc.Expression, ResolveReference, batch);
            Parser.Expressions.Reference.MarkNumericSpelled(pc.Expression, name =>
                Array.Exists(table.Columns, peer => peer.SpelledNumeric && collation.Equals(peer.Name, name.Leaf))
                || heapColumns.Exists(peer => peer is { SpelledNumeric: true } && collation.Equals(peer.Name, name.Leaf)));
            var computedType = pc.Expression.GetSqlType(batch, ResolveReference);
            if (UnresolvedCollation.On(computedType) is { } conflict)
                throw SimulatedSqlException.UnresolvedCollationInOutputColumn(conflict.RightName, conflict.LeftName, conflict.OperatorName, "ALTER TABLE", table.Columns.Length + pc.Index + 1, state: 16);
            var inferredNullable = pc.Expression.ResultIsNullable(new NullabilityContext(batch, ResolveReferenceNullable, ResolveReference));
            heapColumns[pc.Index] = new HeapColumn(pc.Name, computedType, maxLength: null, nullable: pc.Nullable && inferredNullable, computedExpression: pc.Expression, isPersisted: pc.Persisted, computedDefinition: pc.Definition,
                spelledNumeric: computedType is DecimalSqlType && pc.Expression.ResultReportsNumeric)
            {
                ComputesNullable = inferredNullable,
            };
        }
    }

    /// <summary>
    /// What <paramref name="source"/>, an added column's <c>DEFAULT</c>, gives
    /// an existing row, converted as an INSERT converts it: too long a text is
    /// Msg 2628, too large a number Msg 220 (probed 2026-12-30 against SQL
    /// Server 2025).
    /// </summary>
    private static SqlValue BackfillValue(Expression source, HeapColumn column, HeapTable table, RuntimeContext runtime)
    {
        try
        {
            return CoerceForInsert(EnforceMaxLength(source.Run(runtime), column, table, runtime.Batch), column);
        }
        catch (SimulatedSqlException conversion)
        {
            conversion.EndedColumnRewrite = true;
            throw;
        }
    }

    /// <summary>
    /// Computes the constant <paramref name="source"/>, an added column's
    /// default, ahead of any conversion and whether or not a row needs it: one
    /// that raises, <c>1 / 0</c>, is no default (its error, then Msg 1750, as
    /// the statement compiles; probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static void ComputeDefault(Expression source, RuntimeContext runtime)
    {
        try
        {
            _ = source.Run(runtime);
        }
        catch (SimulatedSqlException error)
        {
            throw SimulatedSqlException.ConstraintRefusedCompiling(error);
        }
    }

    /// <summary>Refuses a NULL an existing row would take in a column added NOT NULL (Msg 515, as an UPDATE's), a computed one included.</summary>
    private static SqlValue RequireBackfill(SqlValue value, HeapColumn column, HeapTable table)
    {
        if (!value.IsNull || column.Nullable)
            return value;
        var refusal = SimulatedSqlException.CannotInsertNull(column.Name, QualifyForNullMessage(table), "UPDATE");
        refusal.EndedColumnRewrite = true;
        throw refusal;
    }

    /// <summary>
    /// Re-encodes every row in <paramref name="table"/>'s heap against the
    /// post-ADD schema. New columns get NULL (when nullable) or their
    /// DEFAULT-evaluated value (when NOT NULL) or a per-row identity value
    /// (when IDENTITY) — matches SQL Server's probe-confirmed semantic that
    /// DEFAULT on a nullable ADD does NOT backfill, only the NOT NULL form
    /// does, unless the DEFAULT says <c>WITH VALUES</c>
    /// (<paramref name="withValuesColumns"/>). After the rewrite, <paramref name="table"/>'s old <c>Heap</c>
    /// is discarded.
    /// </summary>
    /// <remarks>
    /// Real keeps the filled value once, in its metadata, where no other part
    /// of the statement has it write the rows, and that keeps no trailing
    /// spaces of a <c>varchar(n)</c> nor zero bytes of a <c>varbinary(n)</c>, a
    /// rebuild or an update of the row bringing none back. An identity, a
    /// <c>rowversion</c>, a persisted column, a value drawn per row or of a
    /// large type, and a CHECK or foreign key
    /// (<paramref name="writesRows"/>) write them, and the value whole
    /// (probed 2026-12-30 against SQL Server 2025).
    /// </remarks>
    private static void RewriteHeapForAddColumns(HeapTable table, HeapColumn[] newColumns, int existingCount, List<int> withValuesColumns, ParserContext context, Expression?[]? defaults = null, bool writesRows = false)
    {
        // A heap holding only deleted rows' slots is rewritten too: those
        // slots keep the layout they were written under (RecomputeStorageProjections).
        if (table.Heap.RowCount == 0)
        {
            // A table whose rows are all deleted converts a NOT NULL column's
            // constant all the same, where one that has held none since it was
            // created or truncated leaves the default for an INSERT to convert
            // (probed 2026-12-30 against SQL Server 2025).
            // The constant itself is computed either way, 1 / 0 refusing it.
            foreach (var column in newColumns)
            {
                if (column is not { Nullable: false, Default: { IsWrittenConstant: true } constant })
                    continue;
                var emptyRuntime = new RuntimeContext(NoColumnResolver, context.Batch);
                if (table.Heap.Pages.Count > 0)
                    _ = BackfillValue(constant, column, table, emptyRuntime);
                else
                    ComputeDefault(constant, emptyRuntime);
            }
            return;
        }

        // Pre-evaluate the backfilled DEFAULT expressions once (constant snapshot —
        // probe-confirmed that GETDATE() in a DEFAULT backfill produces a
        // single timestamp for every existing row).
        var backfillValues = new SqlValue?[newColumns.Length];
        // …except a sequence draw or a random value, which each existing row
        // takes its own of — NEWID() and whatever reads it, where RAND() alone
        // is the statement's (probed 2026-10-04 and 2026-12-30 against SQL
        // Server 2025).
        var drawsPerRow = new bool[newColumns.Length];
        var batch = context.Batch;
        var runtime = new RuntimeContext(NoColumnResolver, batch);
        for (var i = 0; i < newColumns.Length; i++)
        {
            var c = newColumns[i];
            if (!c.IsStored)
                continue;
            // A nullable column takes its DEFAULT only under WITH VALUES.
            if (c.Nullable && !withValuesColumns.Contains(i))
            {
                backfillValues[i] = SqlValue.Null(c.Type);
                continue;
            }
            if (c.Identity is not null || c.Type == SqlType.RowVersion)
                continue;
            if ((defaults?[i] ?? c.Default) is not { } defaultExpr)
                continue;
            defaultExpr.Walk((node, _) =>
            {
                drawsPerRow[i] |= node is Parser.Expressions.NextValueFor or Parser.Expressions.NewId or Parser.Expressions.NewSequentialId or Parser.Expressions.CryptGenRandom;
                return true;
            });
            if (defaultExpr.IsWrittenConstant)
                ComputeDefault(defaultExpr, runtime);
            if (!drawsPerRow[i])
                backfillValues[i] = BackfillValue(defaultExpr, c, table, runtime);
        }

        for (var i = 0; i < newColumns.Length; i++)
        {
            var c = newColumns[i];
            writesRows |= drawsPerRow[i] || c.Identity is not null || c.Type == SqlType.RowVersion || c.IsPersisted
                || (c.IsLob && backfillValues[i] is { IsNull: false });
        }
        if (!writesRows)
        {
            for (var i = 0; i < newColumns.Length; i++)
            {
                if (backfillValues[i] is { } value)
                    backfillValues[i] = WithoutPadding(value);
            }
        }

        // Pre-compute the pre-add stored column array (the layout the old
        // rows were encoded against). Walking table.Columns[0..existingCount]
        // captures it — same array reference would also do since the new
        // columns appended after.
        var preAddStoredCount = 0;
        for (var i = 0; i < existingCount; i++)
        {
            if (table.Columns[i].IsStored)
                preAddStoredCount++;
        }
        var preAddStoredColumns = new HeapColumn[preAddStoredCount];
        var s = 0;
        for (var i = 0; i < existingCount; i++)
        {
            if (table.Columns[i].IsStored)
                preAddStoredColumns[s++] = table.Columns[i];
        }

        var oldHeap = table.Heap;
        var newHeap = new Heap { Owner = table };
        var newStoredColumns = table.StoredColumns;
        // A PERSISTED computed column added over existing rows stores its
        // expression's value for each, read off the row's other columns.
        var persistsComputed = Array.Exists(newColumns, static column => column is { Computed: not null, IsPersisted: true });
        var fullRow = persistsComputed ? new SqlValue[table.Columns.Length] : null;

        // One encoded-row buffer for the rebuild — Insert copies into the page.
        byte[]? encoded = null;
        foreach (var oldBytes in oldHeap.EnumerateRows())
        {
            var newStoredValues = new SqlValue[newStoredColumns.Length];
            for (var i = 0; i < preAddStoredCount; i++)
                newStoredValues[i] = RowDecoder.DecodeColumn(preAddStoredColumns, oldBytes, i, oldHeap);

            var newStorageIndex = preAddStoredCount;
            batch.BumpRowStamp();
            for (var i = 0; i < newColumns.Length; i++)
            {
                var c = newColumns[i];
                if (!c.IsStored)
                    continue;
                if (drawsPerRow[i])
                    backfillValues[i] = BackfillValue((defaults?[i] ?? c.Default)!, c, table, runtime);
                newStoredValues[newStorageIndex] = c.Identity is not null
                    ? CoerceForIdentity(GenerateIdentity(c), c)
                    : c.Type == SqlType.RowVersion
                        ? SqlValue.FromRowVersion(context.Batch.DatabaseFor(table).AllocateRowVersion())
                        : backfillValues[i] is { } backfill ? RequireBackfill(backfill, c, table) : SqlValue.Null(c.Type);
                newStorageIndex++;
            }

            if (fullRow is not null)
            {
                for (var i = 0; i < fullRow.Length; i++)
                    fullRow[i] = table.StorageOrdinals[i] is var slot and >= 0 ? newStoredValues[slot] : SqlValue.Null(table.Columns[i].Type);
                for (var i = 0; i < newColumns.Length; i++)
                {
                    if (newColumns[i] is not { Computed: not null, IsPersisted: true })
                        continue;
                    var ordinal = existingCount + i;
                    try
                    {
                        fullRow[ordinal] = EvaluateComputedColumn(table, fullRow, ordinal, batch);
                    }
                    catch (SimulatedSqlException evaluation)
                    {
                        evaluation.EndedColumnRewrite = true;
                        throw;
                    }
                    newStoredValues[table.StorageOrdinals[ordinal]] = RequireBackfill(fullRow[ordinal], newColumns[i], table);
                }
            }

            var length = RowEncoder.EncodeRowInto(newStoredColumns, newStoredValues, newHeap, ref encoded);
            _ = newHeap.Insert(encoded.AsSpan(0, length));
        }

        table.AdoptHeap(newHeap, newStoredColumns);
    }

    /// <summary>
    /// Drops the columns <paramref name="items"/> names, whose rows are then
    /// rewritten once; false when an <c>IF EXISTS</c> left none to drop. Each
    /// is looked up and its dependencies checked in turn, one dropped ahead of
    /// another no longer depending on it: <c>DROP COLUMN doubled, a</c> takes a
    /// computed column and what it reads (probed 2026-12-31 against SQL Server
    /// 2025).
    /// </summary>
    /// <remarks>
    /// Surviving constraints, indexes and foreign keys have their column
    /// ordinals remapped in place, and a column's
    /// <see cref="DefaultConstraint"/> goes with it.
    /// </remarks>
    private static bool DropColumns(ParserContext context, HeapTable table, ReadOnlySpan<DroppedItem> items)
    {
        if (table.IsHistoryTable)
            throw SimulatedSqlException.HistoryTableColumnChange("DROP", null, QualifyTableName(table, context.Batch.DatabaseFor(table)));

        var toDropOrdinals = new List<int>();
        foreach (var item in items)
        {
            context.AlterTableActions?.DroppedColumns.Add(item.Name);
            var ordinal = Array.FindIndex(table.Columns, column => table.Names.Equals(column.Name, item.Name));
            if (ordinal < 0)
            {
                if (item.IfExists)
                    continue;
                throw SimulatedSqlException.DropColumnDoesNotExist(item.Name, table.Name);
            }
            if (table.Columns[ordinal].GraphKind != GraphColumnKind.None)
                throw SimulatedSqlException.InternalGraphColumnCannotBeAltered(state: 5);
            RejectColumnDropBlockers(context, table, ordinal, toDropOrdinals);
            toDropOrdinals.Add(ordinal);
        }

        if (toDropOrdinals.Count == 0)
            return false;

        // A system-versioned table's history drops the same columns, and what
        // depends on them there blocks the drop as well — the cleanup index on
        // the period pair, say (probed 2026-10-04 against SQL Server 2025).
        var history = table.SystemVersioning;
        var historyOrdinals = history is null ? null : HistoryOrdinalsFor(table, history, toDropOrdinals);
        for (var i = 0; i < historyOrdinals?.Count; i++)
            RejectColumnDropBlockers(context, history!, historyOrdinals[i], historyOrdinals.GetRange(0, i));

        var dataColumns = table.Columns.Count(column => column.Computed is null);
        foreach (var ordinal in toDropOrdinals)
        {
            if (table.Columns[ordinal].Computed is null && --dataColumns == 0)
                throw SimulatedSqlException.DropColumnLeavesNoDataColumn(table.Columns[ordinal].Name, table.Name);
        }

        foreach (var ordinal in toDropOrdinals)
            DropAutoStatisticsOn(table, ordinal);
        DropColumnsAt(table, toDropOrdinals);
        if (history is not null)
        {
            foreach (var ordinal in historyOrdinals!)
                DropAutoStatisticsOn(history, ordinal);
            RecordTableDdlUndo(context, history);
            DropColumnsAt(history, historyOrdinals!);
        }
        return true;
    }

    /// <summary>
    /// The positions in <paramref name="history"/> of the columns of
    /// <paramref name="table"/> at <paramref name="ordinals"/>, matched by name
    /// as the versioning link's shape check matched them.
    /// </summary>
    private static List<int> HistoryOrdinalsFor(HeapTable table, HeapTable history, List<int> ordinals)
    {
        var mapped = new List<int>(ordinals.Count);
        foreach (var ordinal in ordinals)
        {
            var match = Array.FindIndex(history.Columns, column => history.Names.Equals(column.Name, table.Columns[ordinal].Name));
            if (match >= 0)
                mapped.Add(match);
        }
        return mapped;
    }

    /// <summary>
    /// Raises Msg 5074 per object depending on the column at
    /// <paramref name="ordinal"/>, about to be dropped, then Msg 4922; a
    /// computed column among <paramref name="droppedFirst"/> is none.
    /// </summary>
    private static void RejectColumnDropBlockers(ParserContext context, HeapTable table, int ordinal, List<int> droppedFirst)
    {
        var col = table.Columns[ordinal];
        // A full-text-indexed column refuses the drop on its own
        // (probed 2026-10-05 against SQL Server 2025).
        if (table.FullTextIndex?.Columns.Exists(column => column.ColumnId == col.ColumnId) == true)
            throw SimulatedSqlException.FullTextColumnDropped(col.Name);
        var blockers = CollectColumnBlockers(context.Batch.CurrentDatabase, table, ordinal, col, includeCheckAndDefault: true, includeIndexes: true, includeStatistics: true, includeFilterIndexes: true);
        _ = blockers.RemoveAll(blocker => blocker.Kind == SimulatedSqlException.AlterColumnBlockerKind.Column
            && droppedFirst.Exists(dropped => table.Names.Equals(table.Columns[dropped].Name, blocker.Name)));
        if (blockers.Count > 0)
            throw SimulatedSqlException.ColumnHasDependencies("DROP COLUMN", col.Name, blockers);
    }

    /// <summary>
    /// Drops the auto-created statistics on the column at
    /// <paramref name="ordinal"/>, which dropping the column or changing its
    /// type takes with it where a user statistic would refuse (probed
    /// 2026-10-05 against SQL Server 2025).
    /// </summary>
    private static void DropAutoStatisticsOn(HeapTable table, int ordinal)
    {
        if (table.UserStatistics.Exists(statistic => statistic.AutoCreated && statistic.DependsOn(ordinal)))
            _ = table.UserStatistics.RemoveAll(statistic => statistic.AutoCreated && statistic.DependsOn(ordinal));
    }

    /// <summary>
    /// Removes the columns at <paramref name="toDropOrdinals"/> from
    /// <paramref name="table"/>: remaps every surviving constraint, index,
    /// foreign key, statistic and the period pair, rewrites the rows and swaps
    /// the column array.
    /// </summary>
    private static void DropColumnsAt(HeapTable table, List<int> toDropOrdinals)
    {
        // Apply phase. Build full-ordinal and storage-ordinal mappings
        // (old → new), then remap every surviving constraint / index / FK,
        // rewrite the heap projecting surviving storage slots, and swap the
        // table's Columns array.
        var keep = new bool[table.Columns.Length];
        for (var i = 0; i < table.Columns.Length; i++)
            keep[i] = true;
        foreach (var o in toDropOrdinals)
            keep[o] = false;

        var oldFullToNew = new int[table.Columns.Length];
        var n = 0;
        for (var i = 0; i < table.Columns.Length; i++)
            oldFullToNew[i] = keep[i] ? n++ : -1;

        var oldStorageColumns = table.StoredColumns;
        var oldStorageOrdinals = (int[])table.StorageOrdinals.Clone();
        var oldStorageToNew = new int[oldStorageColumns.Length];
        var newStorageIndex = 0;
        for (var i = 0; i < table.Columns.Length; i++)
        {
            var storeOrd = oldStorageOrdinals[i];
            if (storeOrd < 0)
                continue;
            oldStorageToNew[storeOrd] = keep[i] ? newStorageIndex++ : -1;
        }

        // Remap surviving constraint/index/FK ordinals in place.
        // Non-persisted computed columns carry storage ordinal -1
        // (no row-storage slot) — pass those through unmapped.
        foreach (var kc in table.KeyConstraints)
        {
            for (var i = 0; i < kc.StorageOrdinals.Length; i++)
            {
                if (kc.StorageOrdinals[i] >= 0)
                    kc.StorageOrdinals[i] = oldStorageToNew[kc.StorageOrdinals[i]];
                kc.FullOrdinals[i] = oldFullToNew[kc.FullOrdinals[i]];
            }
        }
        foreach (var ix in table.Indexes)
        {
            for (var i = 0; i < ix.KeyColumns.Length; i++)
            {
                var keyCol = ix.KeyColumns[i];
                var storageOrdinal = keyCol.StorageOrdinal < 0 ? keyCol.StorageOrdinal : oldStorageToNew[keyCol.StorageOrdinal];
                ix.KeyColumns[i] = new IndexKeyColumn(storageOrdinal, oldFullToNew[keyCol.ColumnOrdinal], keyCol.IsDescending);
                // The projected copies move in lockstep — they are the same
                // ordinals, materialized once at construction.
                ix.KeyStorageOrdinals[i] = storageOrdinal;
                ix.KeyFullOrdinals[i] = oldFullToNew[keyCol.ColumnOrdinal];
            }
            for (var i = 0; i < ix.IncludedColumns.Length; i++)
            {
                if (ix.IncludedColumns[i] >= 0)
                    ix.IncludedColumns[i] = oldStorageToNew[ix.IncludedColumns[i]];
                ix.IncludedColumnOrdinals[i] = oldFullToNew[ix.IncludedColumnOrdinals[i]];
            }
        }
        foreach (var ix in table.Indexes)
        {
            for (var i = 0; i < ix.ColumnstoreOrder.Length; i++)
                ix.ColumnstoreOrder[i] = oldFullToNew[ix.ColumnstoreOrder[i]];
        }
        foreach (var view in HeapTableSnapshot.ViewsOver(table, table.OwningDatabase))
        {
            for (var i = 0; i < view.BaseColumnOrdinals.Length; i++)
            {
                if (view.BaseColumnOrdinals[i] >= 0)
                    view.BaseColumnOrdinals[i] = oldFullToNew[view.BaseColumnOrdinals[i]];
            }
        }
        foreach (var xmlIndex in table.XmlIndexes)
            xmlIndex.ColumnOrdinal = oldFullToNew[xmlIndex.ColumnOrdinal];
        // Its position counts from 1.
        foreach (var spatialIndex in table.SpatialIndexes)
            spatialIndex.ColumnOrdinal = oldFullToNew[spatialIndex.ColumnOrdinal - 1] + 1;
        foreach (var jsonIndex in table.JsonIndexes)
            jsonIndex.ColumnOrdinal = oldFullToNew[jsonIndex.ColumnOrdinal];
        foreach (var vectorIndex in table.VectorIndexes)
            vectorIndex.ColumnOrdinal = oldFullToNew[vectorIndex.ColumnOrdinal];
        foreach (var fk in table.OutgoingForeignKeys)
        {
            for (var i = 0; i < fk.ChildColumnOrdinals.Length; i++)
                fk.ChildColumnOrdinals[i] = oldFullToNew[fk.ChildColumnOrdinals[i]];
        }
        foreach (var fk in table.IncomingForeignKeys)
        {
            for (var i = 0; i < fk.ReferencedColumnOrdinals.Length; i++)
                fk.ReferencedColumnOrdinals[i] = oldFullToNew[fk.ReferencedColumnOrdinals[i]];
        }
        // A statistic on a surviving column follows it to its new position;
        // replaced rather than edited so the table's DDL undo snapshot keeps the old.
        table.UserStatistics.Refill(Array.ConvertAll(table.UserStatistics.Items, statistic => statistic.Remapped(oldFullToNew)));

        // Rewrite heap rows projecting surviving storage slots.
        RewriteHeapForDropColumns(table, oldStorageColumns, oldStorageToNew, newStorageIndex);

        var newColumns = new HeapColumn[n];
        var c2 = 0;
        for (var i = 0; i < table.Columns.Length; i++)
        {
            if (keep[i])
                newColumns[c2++] = table.Columns[i];
        }
        table.Columns = newColumns;
        table.RecomputeStorageProjections();
        KeyLockGroup.FollowMovedColumns(table);
        if (table.PeriodColumns is { } period && oldFullToNew[period.StartOrdinal] >= 0 && oldFullToNew[period.EndOrdinal] >= 0)
            table.PeriodColumns = (oldFullToNew[period.StartOrdinal], oldFullToNew[period.EndOrdinal]);
    }


    /// <summary>
    /// Returns true when the given CHECK predicate references a column
    /// by name. Walks the expression tree structurally — same shape the
    /// inline-CHECK peer-reference walker uses at CREATE TABLE.
    /// </summary>
    private static bool CheckPredicateReferencesColumn(Collation collation, BooleanExpression predicate, string columnName)
    {
        var found = false;
        predicate.VisitOperandExpressions(operand =>
        {
            if (found)
                return;
            operand.VisitColumnReferences(reference =>
            {
                if (!found && collation.Equals(reference.Leaf, columnName))
                    found = true;
            });
        });
        return found;
    }

    /// <summary>
    /// Parses <c>ALTER TABLE … ALTER COLUMN col TYPE[(precision[,scale])]
    /// [COLLATE coll] [SPARSE] [MASKED WITH (…)] [NULL|NOT NULL]</c>. Cursor on the <c>ALTER</c>
    /// keyword on entry. Single-column shape only (real SQL Server's
    /// grammar doesn't accept comma-separated multi-column ALTER).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The <c>ADD | DROP</c> attribute forms branch off to
    /// <see cref="TryParseAlterColumnAttribute"/>.
    /// </para>
    /// <para>
    /// Apply pipeline matches probe-confirmed SQL Server semantics:
    /// computed and rowversion columns reject with Msg 4928; PK / UQ /
    /// FK (in &amp; out) / computed-column dependencies always block (Msg 5074);
    /// indexes block only on actual <see cref="SqlType"/>-subclass change
    /// (length widening within the same family permitted); existing rows
    /// are coerced per-row through <see cref="SqlValue.CoerceTo"/>, which
    /// raises Msg 245 / 241 / 220 / 8115 for the matching conversion
    /// failures; <c>NULL</c>→<c>NOT NULL</c> flips with existing NULL data
    /// raise Msg 515; identity / DEFAULT / inline CHECK preserve through
    /// the column instance swap.
    /// </para>
    /// </remarks>
    private static bool TryParseAlterTableAlterColumn(ParserContext context, MultiPartName tableName)
    {
        // Cursor on ALTER; advance to COLUMN.
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Column })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // A graph pseudo-column is no column to name here: Msg 102 at it
        // (probed 2026-10-05 against SQL Server 2025).
        if (context.GetNextRequired() is not Name nameToken || nameToken is UnquotedString { Value: ['$', ..] })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var columnName = nameToken.Value;
        context.AlterTableActions?.AlteredColumns.Add(columnName);

        // `ALTER COLUMN col ADD | DROP <attribute>` follows the column name
        // directly, without a type keyword.
        context.MoveNextRequired();
        if (context.Token is ReservedKeyword { Keyword: Keyword.Add or Keyword.Drop } addOrDrop)
            return TryParseAlterColumnAttribute(context, tableName, columnName, adding: addOrDrop.Keyword == Keyword.Add);

        // A multi-word synonym (`double precision`, `national character
        // varying`) names its type here as in CREATE TABLE (probed 2026-09-30
        // against SQL Server 2025).
        var (qualifiedTypeName, typeName) = TypeNameSynonyms.ReadTypeName(context);
        context.MoveNextOptional();

        int? declaredMaxLength = null;
        int? declaredScale = null;
        (XmlSchemaCollection? Collection, bool Document) xmlTyping = default;
        if (context.Token is Operator { Character: '(' } && qualifiedTypeName.Count == 1 && BuiltInToken.Equals(typeName.Value, "xml") && PeekIsXmlSchemaArgument(context))
        {
            xmlTyping = ParseXmlSchemaCollectionArgument(context);
            context.MoveNextOptional();
        }
        else if (context.Token is Operator { Character: '(' })
        {
            _ = context.GetNextRequired();
            declaredMaxLength = TypeNameSynonyms.ReadFirstTypeArgument(context, columnDefinition: true);

            switch (context.GetNextRequired())
            {
                case Operator { Character: ',' }:
                    _ = context.GetNextRequired();
                    declaredScale = TypeNameSynonyms.ReadSecondTypeArgument(context, typeName, columnDefinition: true);
                    if (context.GetNextRequired() is not Operator { Character: ')' })
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    break;
                case Operator { Character: ')' }:
                    break;
                default:
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            context.MoveNextOptional();
        }

        // Optional COLLATE clause. The collation name is a single identifier
        // token (e.g. `Latin1_General_BIN`). Captured here and applied to the
        // new SqlType below; when absent, the existing column's collation is
        // preserved.
        string? newCollationName = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Collate })
        {
            context.MoveNextRequired();
            newCollationName = Parser.Expressions.CollateExpression.ResolvePseudoCollationName(context.Token switch
            {
                UnquotedString us => us.Value,
                Name n => n.Value,
                _ => throw SimulatedSqlException.SyntaxErrorNear(context),
            }, context.Batch);
            newCollationName = Collation.TryGet(newCollationName)?.Name
                ?? throw SimulatedSqlException.InvalidCollation(newCollationName, state: 2);
            context.MoveNextOptional();
        }

        // SPARSE follows COLLATE and precedes MASKED WITH; a restatement
        // without it makes the column non-sparse (probed 2026-10-02 against
        // SQL Server 2025).
        var sparse = false;
        if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Sparse })
        {
            sparse = true;
            context.MoveNextOptional();
        }

        // A MASKED WITH clause sits between COLLATE and the nullability; a type
        // change without one drops the column's mask, even to the same type
        // (probed 2026-09-27 against SQL Server 2025).
        var maskingFunctionText = context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Masked }
            ? ParseMaskedWithClause(context)
            : null;
        if (maskingFunctionText is not null && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Sparse })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        ColumnEncryptionClause? encryption = maskingFunctionText is null && IsKeyWord(context.Token, "ENCRYPTED") ? new(context) : null;

        bool? nullable = null;
        switch (context.Token)
        {
            case ReservedKeyword { Keyword: Keyword.Not }:
                if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Null })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                nullable = false;
                context.MoveNextOptional();
                break;
            case ReservedKeyword { Keyword: Keyword.Null }:
                nullable = true;
                context.MoveNextOptional();
                break;
        }
        if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Masked or ContextualKeyword.Sparse })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        // A column can't become an identity column (probed 2026-10-01).
        if (context.Token is ReservedKeyword { Keyword: Keyword.Identity } identityKeyword)
            throw SimulatedSqlException.SyntaxErrorNearKeyword(identityKeyword);
        SkipOnlineClause(context, tableName);

        if (context.Batch.IsSkipping)
            return true;

        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());

        var ordinal = -1;
        for (var i = 0; i < table.Columns.Length; i++)
        {
            if (table.Names.Equals(table.Columns[i].Name, columnName))
            {
                ordinal = i;
                break;
            }
        }
        if (ordinal < 0)
            throw SimulatedSqlException.AlterColumnDoesNotExist(columnName, table.Name);
        if (table.IsHistoryTable)
            throw SimulatedSqlException.HistoryTableColumnChange("ALTER", columnName, QualifyTableName(table, context.Batch.DatabaseFor(table)));

        var existingCol = table.Columns[ordinal];
        if (existingCol.GraphKind != GraphColumnKind.None)
            throw SimulatedSqlException.InternalGraphColumnCannotBeAltered(state: 2);
        if (existingCol.Computed is not null)
            throw SimulatedSqlException.CannotAlterColumnOfKind(columnName, "COMPUTED");
        if (existingCol.Type == SqlType.RowVersion)
            throw SimulatedSqlException.CannotAlterColumnOfKind(columnName, "timestamp");
        if (existingCol.GeneratedAs != GeneratedAlwaysAsRow.None)
            throw SimulatedSqlException.PeriodColumnCannotBeAltered(columnName);

        var (newType, newMaxLength, aliasIsNullable, aliasType) = ResolveTypeReference(
            context.Batch, qualifiedTypeName, typeName, declaredMaxLength, declaredScale,
            index: ordinal + 1, TypeSpecSite.Column, columnName: columnName);
        // A vector column converts only to and from the character strings and
        // keeps its dimension count, and a json column becomes nothing but
        // json while a string becomes json; the change is refused by the
        // assignment grid before any row is read, rows or not (probed
        // 2026-09-26 against SQL Server 2025).
        // A JSON index on the column refuses the change ahead of that grid
        // (probed 2026-09-27 against SQL Server 2025).
        if (table.JsonIndexes.Find(index => index.ColumnOrdinal == ordinal) is { } jsonIndex)
            throw SimulatedSqlException.ColumnHasDependencies("ALTER COLUMN", columnName, [(jsonIndex.Name, SimulatedSqlException.AlterColumnBlockerKind.Index)]);
        if (table.VectorIndexes.Find(index => index.ColumnOrdinal == ordinal) is { } vectorIndex)
            throw SimulatedSqlException.ColumnHasDependencies("ALTER COLUMN", columnName, [(vectorIndex.Name, SimulatedSqlException.AlterColumnBlockerKind.Index)]);
        if ((existingCol.Type is VectorSqlType or JsonSqlType || newType is VectorSqlType or JsonSqlType)
            && SqlType.PairError(TypePairOperation.Assign, existingCol.Type, newType, "") is { } vectorError)
        {
            throw vectorError;
        }
        if (newType == SqlType.RowVersion)
            throw SimulatedSqlException.CannotAlterColumnToTimestamp(columnName);
        // For ALTER COLUMN, the precedence is: explicit NULL/NOT NULL on the
        // ALTER clause wins; otherwise alias-default; otherwise preserve
        // existing column nullability. Matches column-on-CREATE-TABLE
        // semantics for the alias-default propagation step.
        // A restatement naming neither NULL nor NOT NULL leaves the column
        // nullable — `ALTER COLUMN a bigint` over a NOT NULL `a`, and under
        // SET ANSI_NULL_DFLT_ON OFF too (probed 2026-10-01 against SQL Server
        // 2025) — unless an alias type says otherwise or the column is an
        // identity, which is never nullable (probed 2026-12-30).
        if (nullable == true && existingCol.Identity is not null)
            throw SimulatedSqlException.IdentityOnNullableColumn(columnName, table.Name, state: 2);
        var newNullable = nullable ?? aliasIsNullable ?? (existingCol.Identity is null);

        // A SPARSE the new definition can't carry is refused ahead of the
        // conversion check (probed 2026-10-02 against SQL Server 2025:
        // `int` to `text SPARSE` is Msg 1731, not Msg 206).
        if (sparse)
        {
            if (existingCol.Default is not null)
                throw SimulatedSqlException.CannotMakeColumnSparseWithDefault(columnName, table.Name);
            if (!newNullable || existingCol.Identity is not null || existingCol.IsRowGuidCol || !SparseEligible(newType))
                throw SimulatedSqlException.CannotCreateSparseColumn(columnName, table.Name);
        }

        if (encryption is not null || existingCol.Type is EncryptedSqlType)
        {
            newType = AlteredEncryptedType(
                context.Batch,
                existingCol,
                SqlType.IsCollatedString(newType)
                    ? newType.WithCollation((newCollationName is null ? null : Collation.TryGet(newCollationName)) ?? context.Batch.CurrentDatabase.Collation, Coercibility.Implicit)
                    : newType,
                encryption,
                aliasType);
        }

        // A change no CAST could make is Msg 206, rows or not (probed
        // 2026-10-01 against SQL Server 2025: date to int, int to date, int to
        // uniqueidentifier).
        if (Parser.Expressions.Cast.IsIllegalExplicitConversion(existingCol.Type, newType))
            throw SimulatedSqlException.OperandTypeClash(existingCol.Type, newType);
        // One only an explicit conversion makes is the assignment grid's Msg
        // 257 — date-time to a number or a binary, sql_variant to anything,
        // a string to a binary — save an xml column becoming a string or a
        // binary, which the change takes (probed 2026-10-07 against SQL
        // Server 2025, rows or not).
        if (existingCol.Type is not XmlSqlType && SqlType.PairError(TypePairOperation.Assign, existingCol.Type, newType, "") is { } explicitOnly)
            throw explicitOnly;

        // Collation: an explicit COLLATE wins; without one the column takes
        // the database default, whatever it carried before — a restatement
        // resets a declared collation (probed 2026-10-02 against SQL Server
        // 2025).
        string? newCollationStored;
        if (newType.Category == SqlTypeCategory.String)
        {
            var newCollation =
                (newCollationName is not null ? Collation.TryGet(newCollationName) : null)
                ?? context.Batch.CurrentDatabase.Collation;
            if (!context.Batch.IsSkipping && SqlType.RefusesCollation(newType, newCollation))
                throw SimulatedSqlException.LegacyLobCollationNotSupported(columnName, newType, newCollation, state: 2);
            newType = newType.WithCollation(newCollation, Coercibility.Implicit);
            newCollationStored = newCollationName;
        }
        else
        {
            newCollationStored = newType is EncryptedSqlType { Collation: not null } ? newCollationName : null;
        }

        // Identity preservation: ALTER COLUMN keeps the IdentityState alive
        // (probe-confirmed — INT IDENTITY → BIGINT keeps the counter), and
        // SQL Server forbids changing identity to a type no identity takes.
        // The grammar already excludes IDENTITY in the ALTER COLUMN clause
        // (Msg 156 from the parser), so the target type is all to validate.
        if (existingCol.Identity is not null && !IdentityState.IsIdentityType(newType))
            throw SimulatedSqlException.IdentityColumnMustBeIntegerType(columnName);

        // Blocker detection. Computed-column and schema-bound module
        // dependencies block unconditionally. A CHECK or DEFAULT blocks a
        // change of type — the family, the collation, or a move to or from
        // MAX — but not of length, precision, scale or nullability (probed
        // 2026-09-25 against SQL Server 2025: varchar(10)→varchar(5) passes a
        // CHECK, int→bigint and varchar→nvarchar don't). A foreign key, at
        // either end, blocks any change of type or size, a longer varchar
        // included, but no nullability change. An index, a UNIQUE or PRIMARY
        // KEY and a statistic block a change of type, a change of size other
        // than a variable-length type growing, and NULL to NOT NULL; a PRIMARY
        // KEY blocks NOT NULL to NULL as well. Restating the column as it is
        // passes all of them (probed 2026-09-30 against SQL Server 2025). A
        // memory-optimized table's index blocks the growth too (probed
        // 2026-10-02).
        // A sysname is the nvarchar(128) it aliases (probed 2026-12-30).
        static SqlType Aliased(SqlType type) => type is SystemNameSqlType sysname ? NVarcharSqlType.Get(128, sysname.Collation, sysname.Coercibility) : type;
        var (before, after) = (Aliased(existingCol.Type), Aliased(newType));
        // So does a change of an xml column's schema collection, or of
        // whether it holds documents alone (probed 2027-01-01).
        var isTypeChange = before.GetType() != after.GetType()
            || existingCol.XmlSchemaCollection != xmlTyping.Collection
            || existingCol.XmlDocument != xmlTyping.Document
            || !Equals(existingCol.Type.Collation, newType.Collation)
            || Parser.Expressions.StringScalars.IsMaxForm(existingCol.Type) != Parser.Expressions.StringScalars.IsMaxForm(newType)
            || (existingCol.Type is VarbinarySqlType { length: SqlType.MaxLengthSentinel }) != (newType is VarbinarySqlType { length: SqlType.MaxLengthSentinel });
        var isSizeChange = isTypeChange || !string.Equals(before.ToString(), after.ToString(), StringComparison.Ordinal);
        var isVariableLengthGrowth = (before, after) switch
        {
            (VarcharSqlType narrow, VarcharSqlType wide) => narrow.length > 0 && wide.length > narrow.length,
            (NVarcharSqlType narrow, NVarcharSqlType wide) => narrow.length > 0 && wide.length > narrow.length,
            (VarbinarySqlType narrow, VarbinarySqlType wide) => narrow.length > 0 && wide.length > narrow.length,
            // Its ciphertext stays as it is.
            (EncryptedSqlType, EncryptedSqlType) => true,
            _ => false,
        };
        var keyBlocks = isTypeChange || (isSizeChange && (!isVariableLengthGrowth || table.IsMemoryOptimized)) || (existingCol.Nullable && !newNullable);
        var blockers = CollectColumnBlockers(
            context.Batch.CurrentDatabase, table, ordinal, existingCol,
            includeCheckAndDefault: isTypeChange,
            includeIndexes: keyBlocks,
            includeStatistics: keyBlocks,
            includeFilterStatistics: true,
            includeFilterIndexes: true,
            includePrimaryKey: keyBlocks || (!existingCol.Nullable && newNullable),
            includeUniqueKeys: keyBlocks,
            includeForeignKeys: isSizeChange);
        if (blockers.Count > 0)
            throw SimulatedSqlException.ColumnHasDependencies("ALTER COLUMN", columnName, blockers);
        if (keyBlocks)
            DropAutoStatisticsOn(table, ordinal);
        var maskingFunction = maskingFunctionText is null ? null : MaskingFunction.Parse(maskingFunctionText, columnName, newType);

        var newColumn = new HeapColumn(
            existingCol.Name,
            newType,
            newMaxLength,
            newNullable,
            identity: existingCol.Identity,
            defaultExpression: existingCol.Default,
            generatedAs: existingCol.GeneratedAs,
            isHidden: existingCol.IsHidden,
            collation: newCollationStored,
            spelledNumeric: SqlType.IsNumericSpelling(qualifiedTypeName, context.Batch.TryResolveAliasType(qualifiedTypeName, out var spellingAlias) ? spellingAlias : null))
        {
            DefaultConstraint = existingCol.DefaultConstraint,
            AliasType = aliasType,
            // ALTER COLUMN replaces the HeapColumn instance but not the
            // column's catalog identity — real keeps column_id across a type
            // change (probe-confirmed), as it does across sp_rename.
            ColumnId = existingCol.ColumnId,
            MaskingFunction = maskingFunction,
            Sensitivity = existingCol.Sensitivity,
            IsSparse = sparse,
            XmlSchemaCollection = xmlTyping.Collection,
            XmlDocument = xmlTyping.Document,
        };
        if (xmlTyping.Collection is not null)
            RequireColumnTypeReferences(context.Batch, [newColumn]);
        if (maskingFunction is not null)
            context.Batch.Connection.Simulation.DeclaresDataMasks = true;

        // Validate + rewrite. Even when the encoded bytes don't change (e.g.
        // varchar(50)→varchar(100)), the per-column SqlType reference does, so
        // the row decoder needs the new column's Type to be in StoredColumns
        // / Schema before decoding. The strategy: build a candidate new
        // Columns array, swap it in, then do the heap walk under the new
        // schema. If the walk throws, restore the original.
        var originalColumns = table.Columns;
        var originalHeap = table.Heap;
        var newColumns = (HeapColumn[])table.Columns.Clone();
        newColumns[ordinal] = newColumn;
        if (newType.IsFixedLength)
            RejectOversizedMinimumRow(newColumns, table.Name, replaced: existingCol.Type.IsFixedLength && existingCol.Type.FixedLength < newType.FixedLength ? existingCol : null);
        table.Columns = newColumns;
        table.RecomputeStorageProjections();

        // The rewrite writes every row, so an error it ends with is followed
        // by Msg 3621 as a DML statement's is.
        context.Batch.CurrentStatement.WritesRows = context.Batch.CurrentStatement.CountsNoRows = true;
        try
        {
            RewriteHeapForAlterColumn(table, ordinal, newColumn, originalColumns, context.Batch);
            // A system-versioned table's history takes the same change, and its
            // rows meet the new definition too — a NULL there refuses NOT NULL
            // with Msg 515 naming the history table (probed 2026-10-04 against
            // SQL Server 2025).
            if (table.SystemVersioning is { } history
                && Array.FindIndex(history.Columns, column => history.Names.Equals(column.Name, existingCol.Name)) is >= 0 and var historyOrdinal)
            {
                AlterHistoryColumn(context, history, historyOrdinal, newColumn);
            }
        }
        catch
        {
            table.Heap = originalHeap;
            table.Columns = originalColumns;
            table.RecomputeStorageProjections();
            throw;
        }

        WarnOfOversizedMaximumRow(context.Batch, table.Columns, table.Name, state: 1);
        return true;
    }

    /// <summary>
    /// Gives <paramref name="history"/>'s column at <paramref name="ordinal"/>
    /// the type, nullability and collation an <c>ALTER COLUMN</c> gave its
    /// base's <paramref name="baseColumn"/>, rewriting its rows; a failure puts
    /// the history back and propagates.
    /// </summary>
    private static void AlterHistoryColumn(ParserContext context, HeapTable history, int ordinal, HeapColumn baseColumn)
    {
        RecordTableDdlUndo(context, history);
        var existing = history.Columns[ordinal];
        var historyColumn = new HeapColumn(
            existing.Name,
            baseColumn.Type,
            baseColumn.MaxLength,
            baseColumn.Nullable,
            collation: baseColumn.Collation,
            spelledNumeric: baseColumn.SpelledNumeric)
        {
            AliasType = baseColumn.AliasType,
            ColumnId = existing.ColumnId,
            IsSparse = baseColumn.IsSparse,
            XmlSchemaCollection = baseColumn.XmlSchemaCollection,
            XmlDocument = baseColumn.XmlDocument,
        };
        var originalColumns = history.Columns;
        var originalHeap = history.Heap;
        var columns = (HeapColumn[])originalColumns.Clone();
        columns[ordinal] = historyColumn;
        history.Columns = columns;
        history.RecomputeStorageProjections();
        try
        {
            RewriteHeapForAlterColumn(history, ordinal, historyColumn, originalColumns, context.Batch);
        }
        catch
        {
            history.Heap = originalHeap;
            history.Columns = originalColumns;
            history.RecomputeStorageProjections();
            throw;
        }
    }

    /// <summary>
    /// The objects that keep <c>ALTER TABLE { DROP | ALTER } COLUMN</c> from
    /// touching the column at <paramref name="ordinal"/>, in the order real
    /// reports them — by kind (the DEFAULT, computed columns, CHECKs,
    /// schema-bound modules, key constraints, indexes, outgoing then incoming
    /// foreign keys), creation order within a kind (probed 2026-09-25 against
    /// SQL Server 2025). The flags say whether CHECK / DEFAULT constraints and
    /// indexes count; everything else always does.
    /// </summary>
    private static List<(string Name, SimulatedSqlException.AlterColumnBlockerKind Kind)> CollectColumnBlockers(
        Database database, HeapTable table, int ordinal, HeapColumn col, bool includeCheckAndDefault, bool includeIndexes,
        bool includedColumnsBlock = true, bool includeStatistics = false, bool includeFilterStatistics = false, bool includeFilterIndexes = false,
        bool includePrimaryKey = true, bool includeUniqueKeys = true, bool includeForeignKeys = true)
    {
        var collation = table.Names;
        var blockers = new List<(string Name, SimulatedSqlException.AlterColumnBlockerKind Kind, int Rank, int ObjectId)>();
        var storageOrdinal = table.StorageOrdinals[ordinal];
        const SimulatedSqlException.AlterColumnBlockerKind objectKind = SimulatedSqlException.AlterColumnBlockerKind.Object;

        if (includeCheckAndDefault && col.DefaultConstraint is { } df)
            blockers.Add((df.Name, objectKind, 0, df.ObjectId));
        // A bound CREATE DEFAULT / CREATE RULE object blocks as a DEFAULT
        // constraint does (probed 2026-09-26 against SQL Server 2025).
        if (includeCheckAndDefault && col.BoundDefault is { } boundDefault)
            blockers.Add((boundDefault.Name, objectKind, 0, boundDefault.ObjectId));
        if (includeCheckAndDefault && col.BoundRule is { } boundRule)
            blockers.Add((boundRule.Name, objectKind, 0, boundRule.ObjectId));
        for (var i = 0; i < table.Columns.Length; i++)
        {
            if (table.Columns[i].Computed is { } expr && ComputedReferencesColumn(collation, expr, col.Name))
                blockers.Add((table.Columns[i].Name, SimulatedSqlException.AlterColumnBlockerKind.Column, 1, i));
        }
        if (includeCheckAndDefault)
        {
            foreach (var ck in table.CheckConstraints)
            {
                if ((ck.InlineColumn is not null && collation.Equals(ck.InlineColumn, col.Name)) || CheckPredicateReferencesColumn(collation, ck.Predicate, col.Name))
                    blockers.Add((ck.Name, objectKind, 2, ck.ObjectId));
            }
        }
        foreach (var (module, moduleId) in SchemaBinding.ColumnReferencingModules(database, table, col.Name))
            blockers.Add((module, objectKind, 3, moduleId));
        // A table partitioned on the column names itself (probed 2026-09-27
        // against SQL Server 2025), whatever the change.
        if (ReferenceEquals(table.Partitioning?.Column, col))
            blockers.Add((table.Name, objectKind, 4, int.MinValue));
        // So does a full-text index's TYPE COLUMN (probed 2026-10-05).
        if (table.FullTextIndex?.Columns.Exists(column => column.TypeColumnId == col.ColumnId) == true)
            blockers.Add((table.Name, objectKind, 4, int.MinValue));
        foreach (var kc in table.KeyConstraints)
        {
            var keyCounts = kc.Kind == KeyConstraintKind.PrimaryKey ? includePrimaryKey : includeUniqueKeys;
            // The full-text index's key is named as the index it is (probed
            // 2026-10-21 against SQL Server 2025).
            if ((keyCounts && Array.IndexOf(kc.FullOrdinals, ordinal) >= 0) || ReferenceEquals(kc.Partitioning?.Column, col))
            {
                var keysFullText = table.FullTextIndex is { } fullText && collation.Equals(kc.Name, fullText.KeyIndexName);
                blockers.Add((kc.Name, keysFullText ? SimulatedSqlException.AlterColumnBlockerKind.Index : objectKind, 4, kc.ObjectId));
            }
        }
        // A spatial index depends on its column whatever the change (probed
        // 2026-10-05 against SQL Server 2025).
        foreach (var xmlIndex in table.XmlIndexes)
        {
            if (includeIndexes && xmlIndex.IsPrimary && xmlIndex.ColumnOrdinal == ordinal)
                blockers.Add((xmlIndex.Name, SimulatedSqlException.AlterColumnBlockerKind.Index, 5, int.MaxValue));
        }
        foreach (var spatial in table.SpatialIndexes)
        {
            if (includeIndexes && spatial.ColumnOrdinal == ordinal + 1)
                blockers.Add((spatial.Name, SimulatedSqlException.AlterColumnBlockerKind.Index, 5, spatial.ObjectId));
        }
        if (includeIndexes)
        {
            foreach (var ix in table.Indexes)
            {
                if (Array.IndexOf(ix.KeyFullOrdinals, ordinal) >= 0 || (includedColumnsBlock && Array.IndexOf(ix.IncludedColumnOrdinals, ordinal) >= 0))
                    blockers.Add((ix.Name, SimulatedSqlException.AlterColumnBlockerKind.Index, 5, ix.ObjectId));
            }
        }
        if (includeStatistics || includeFilterStatistics)
        {
            foreach (var statistic in table.UserStatistics)
            {
                // An auto-created statistic goes with the change instead (see
                // DropAutoStatisticsOn).
                if (!statistic.AutoCreated && (includeStatistics ? statistic.DependsOn(ordinal) : statistic.FiltersOn(ordinal)))
                    blockers.Add((statistic.Name, SimulatedSqlException.AlterColumnBlockerKind.Statistics, 5, int.MaxValue - 1));
            }
        }
        // A filtered index depends on every column its predicate reads, whatever
        // the change (probed 2026-09-30 against SQL Server 2025).
        if (includeFilterIndexes)
        {
            foreach (var ix in table.Indexes)
            {
                if (ix.Filter is { } indexFilter && ComputedReferencesFilterColumn(collation, indexFilter, col.Name) && !blockers.Exists(blocker => blocker.ObjectId == ix.ObjectId))
                    blockers.Add((ix.Name, SimulatedSqlException.AlterColumnBlockerKind.Index, 5, ix.ObjectId));
            }
        }
        foreach (var ix in table.Indexes)
        {
            if (ReferenceEquals(ix.Partitioning?.Column, col) && !blockers.Exists(blocker => blocker.ObjectId == ix.ObjectId))
                blockers.Add((ix.Name, SimulatedSqlException.AlterColumnBlockerKind.Index, 5, ix.ObjectId));
        }
        // A JSON index blocks both verbs whatever the change (probed
        // 2026-09-27 against SQL Server 2025).
        foreach (var jsonIndex in table.JsonIndexes)
        {
            if (jsonIndex.ColumnOrdinal == ordinal)
                blockers.Add((jsonIndex.Name, SimulatedSqlException.AlterColumnBlockerKind.Index, 5, int.MaxValue));
        }
        foreach (var vectorIndex in table.VectorIndexes)
        {
            if (vectorIndex.ColumnOrdinal == ordinal)
                blockers.Add((vectorIndex.Name, SimulatedSqlException.AlterColumnBlockerKind.Index, 5, int.MaxValue));
        }
        foreach (var fk in table.OutgoingForeignKeys)
        {
            if (includeForeignKeys && Array.IndexOf(fk.ChildColumnOrdinals, ordinal) >= 0)
                blockers.Add((fk.Name, objectKind, 6, fk.ObjectId));
        }
        foreach (var fk in table.IncomingForeignKeys)
        {
            if (includeForeignKeys && Array.IndexOf(fk.ReferencedColumnOrdinals, ordinal) >= 0)
                blockers.Add((fk.Name, objectKind, 7, fk.ObjectId));
        }

        return [.. blockers.OrderBy(static b => b.Rank).ThenBy(static b => b.ObjectId).Select(static b => (b.Name, b.Kind))];
    }

    private static bool ComputedReferencesFilterColumn(Collation collation, BooleanExpression filter, string columnName)
    {
        var found = false;
        filter.VisitOperandExpressions(operand => operand.VisitColumnReferences(reference =>
        {
            if (!found && collation.Equals(reference.Leaf, columnName))
                found = true;
        }));
        return found;
    }

    /// <summary>
    /// Names the filtered indexes and statistics whose predicate reads a column,
    /// the objects <c>sp_rename … 'COLUMN'</c> refuses to move it from under.
    /// </summary>
    internal static List<(string Name, SimulatedSqlException.AlterColumnBlockerKind Kind)> FilterDependents(Database database, HeapTable table, int ordinal)
    {
        var collation = database.Collation;
        var name = table.Columns[ordinal].Name;
        List<(string Name, SimulatedSqlException.AlterColumnBlockerKind Kind)> dependents = [];
        foreach (var ix in table.Indexes)
        {
            if (ix.Filter is { } indexFilter && ComputedReferencesFilterColumn(collation, indexFilter, name))
                dependents.Add((ix.Name, SimulatedSqlException.AlterColumnBlockerKind.Index));
        }
        foreach (var statistic in table.UserStatistics)
        {
            if (statistic.FiltersOn(ordinal))
                dependents.Add((statistic.Name, SimulatedSqlException.AlterColumnBlockerKind.Statistics));
        }
        return dependents;
    }

    /// <summary>
    /// Returns true when a computed-column expression references the named
    /// column. Structural walk via <see cref="Expression.VisitColumnReferences(Action{MultiPartName})"/>
    /// — same shape <see cref="CheckPredicateReferencesColumn"/> uses.
    /// </summary>
    private static bool ComputedReferencesColumn(Collation collation, Expression computed, string columnName)
    {
        var found = false;
        computed.VisitColumnReferences(reference =>
        {
            if (!found && collation.Equals(reference.Leaf, columnName))
                found = true;
        });
        return found;
    }

    /// <summary>
    /// Walks every row in the heap, decoding the target column under the old
    /// <see cref="HeapColumn"/> layout, coercing to the new type via
    /// <see cref="SqlValue.CoerceTo"/>, and re-encoding against the new
    /// <c>StoredColumns</c> array. Enforces NOT NULL flips by raising Msg 515
    /// on any pre-existing NULL. The conversion call lets <c>CoerceTo</c>'s
    /// own error paths (Msg 220 / 245 / 241 / 8115) surface unchanged;
    /// <see cref="OverflowException"/> from in-range integer narrowing is
    /// translated to Msg 220 with the target type name + offending value.
    /// </summary>
    private static void RewriteHeapForAlterColumn(HeapTable table, int ordinal, HeapColumn newCol, HeapColumn[] originalColumns, BatchContext batch)
    {
        var oldStorageOrdinal = -1;
        var preAddStoredCount = 0;
        for (var i = 0; i < originalColumns.Length; i++)
        {
            if (!originalColumns[i].IsStored)
                continue;
            if (i == ordinal)
                oldStorageOrdinal = preAddStoredCount;
            preAddStoredCount++;
        }
        // Non-stored column ALTER (computed-without-PERSISTED) can't reach
        // here — TryParseAlterTableAlterColumn rejects computed columns up
        // front with Msg 4928. Assert for clarity; not a reachable runtime.
        if (oldStorageOrdinal < 0)
            return;

        // A heap holding only deleted rows' slots is rewritten too: those
        // slots keep the layout they were written under (RecomputeStorageProjections).
        if (table.Heap.RowCount == 0)
            return;

        // Build a snapshot of the pre-ALTER stored-column layout so the
        // decoder reads with the old SqlType references.
        var oldStoredColumns = new HeapColumn[preAddStoredCount];
        var s = 0;
        for (var i = 0; i < originalColumns.Length; i++)
        {
            if (originalColumns[i].IsStored)
                oldStoredColumns[s++] = originalColumns[i];
        }

        var newStoredColumns = table.StoredColumns;
        var newStorageOrdinal = table.StorageOrdinals[ordinal];
        // newStorageOrdinal can't be < 0 since the new column inherits the
        // stored-vs-computed shape from the old (we reject computed columns
        // up front, and IsStored is true for everything else).

        var oldHeap = table.Heap;
        var newHeap = new Heap { Owner = table };
        // One encoded-row buffer for the rebuild — Insert copies into the page.
        byte[]? encoded = null;
        foreach (var oldBytes in oldHeap.EnumerateRows())
        {
            var newStoredValues = new SqlValue[newStoredColumns.Length];
            for (var i = 0; i < oldStoredColumns.Length; i++)
            {
                var decoded = RowDecoder.DecodeColumn(oldStoredColumns, oldBytes, i, oldHeap);
                if (i == oldStorageOrdinal)
                {
                    if (decoded.IsNull)
                    {
                        if (!newCol.Nullable)
                        {
                            var nullError = SimulatedSqlException.AlterColumnNullInNonNullColumn(newCol.Name, QualifyForNullMessage(table));
                            nullError.EndedColumnRewrite = true;
                            throw nullError;
                        }
                        newStoredValues[newStorageOrdinal] = SqlValue.Null(newCol.Type);
                    }
                    else
                    {
                        newStoredValues[newStorageOrdinal] = ConvertForAlteredColumn(decoded, newCol, table, batch);
                    }
                }
                else
                {
                    // Map old storage ordinal i to new storage ordinal — the
                    // single-column ALTER doesn't reshuffle other ordinals,
                    // so old i maps to new i for everything except the
                    // altered column.
                    newStoredValues[i] = decoded;
                }
            }

            var length = RowEncoder.EncodeRowInto(newStoredColumns, newStoredValues, newHeap, ref encoded);
            _ = newHeap.Insert(encoded.AsSpan(0, length));
        }

        table.AdoptHeap(newHeap, newStoredColumns);
    }

    /// <summary>
    /// One stored value converted for <c>ALTER COLUMN</c>: a write's rules —
    /// a string or binary too long is Msg 2628 (naming no value), a number
    /// into a string converts as a <c>CAST</c> would, and under <c>SET
    /// ANSI_WARNINGS OFF</c> a truncation cuts and an overflow stores NULL
    /// (probed 2026-10-01 against SQL Server 2025) — with the overflow errors
    /// the column change reports, each followed by Msg 3621.
    /// </summary>
    private static SqlValue ConvertForAlteredColumn(SqlValue value, HeapColumn column, HeapTable table, BatchContext batch)
    {
        var owedNotice = batch.CurrentStatement.OwesOverflowNotice;
        try
        {
            var source = EnforceMaxLength(value, column, table, batch, reportsValue: false);
            try
            {
                return Parser.Expressions.Cast.ValidateTypedXml(source.CoerceTo(column.Type), column.XmlSchemaCollection, column.XmlDocument);
            }
            catch (OverflowException)
            {
                // Same source-type-keyed error family as CAST and column
                // assignment (probe-confirmed for ALTER COLUMN too,
                // 2026-07-31): int-family sources give the value-bearing Msg
                // 220, float/real Msg 232, a bigint source the generic Msg 8115
                // naming the target, and a non-integer narrowing (decimal
                // precision change) Msg 8115's numeric wording.
                throw SimulatedSqlException.TryConversionOverflow(source, column.Type)
                    ?? (SqlType.IsIntegerCategory(source.Type)
                        ? SimulatedSqlException.ArithmeticOverflow(column.Type.ToString()!)
                        : SimulatedSqlException.ArithmeticOverflowToNumeric());
            }
        }
        catch (SimulatedSqlException overflow) when (batch.AbsorbsArithmeticFault(overflow))
        {
            // The column change sends no Msg 3606 for it (probed 2026-10-01).
            batch.CurrentStatement.OwesOverflowNotice = owedNotice;
            return Parser.Expressions.Cast.AbsorbedOverflow(column.Type);
        }
        catch (SimulatedSqlException conversion)
        {
            conversion.EndedColumnRewrite = true;
            throw;
        }
    }

    private static void RewriteHeapForDropColumns(HeapTable table, HeapColumn[] oldStoredColumns, int[] oldStorageToNew, int newStoredCount)
    {
        // A heap holding only deleted rows' slots is rewritten too: those
        // slots keep the layout they were written under (RecomputeStorageProjections).
        if (table.Heap.RowCount == 0)
            return;

        var newStoredColumns = new HeapColumn[newStoredCount];
        for (var i = 0; i < oldStoredColumns.Length; i++)
        {
            var mapped = oldStorageToNew[i];
            if (mapped >= 0)
                newStoredColumns[mapped] = oldStoredColumns[i];
        }

        var oldHeap = table.Heap;
        var newHeap = new Heap { Owner = table };
        // One encoded-row buffer for the rebuild — Insert copies into the page.
        byte[]? encoded = null;
        foreach (var oldBytes in oldHeap.EnumerateRows())
        {
            var newStoredValues = new SqlValue[newStoredCount];
            for (var i = 0; i < oldStoredColumns.Length; i++)
            {
                var mapped = oldStorageToNew[i];
                if (mapped < 0)
                    continue;
                newStoredValues[mapped] = RowDecoder.DecodeColumn(oldStoredColumns, oldBytes, i, oldHeap);
            }
            var length = RowEncoder.EncodeRowInto(newStoredColumns, newStoredValues, newHeap, ref encoded);
            _ = newHeap.Insert(encoded.AsSpan(0, length));
        }

        table.AdoptHeap(newHeap, newStoredColumns);
    }

    /// <summary>
    /// Passes over an <c>ALTER COLUMN</c>'s <c>WITH (ONLINE = ON | OFF)</c>,
    /// which changes only how long real holds its lock. It takes no other
    /// option and no second one (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    private static void SkipOnlineClause(ParserContext context, MultiPartName tableName)
    {
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            return;
        if (context.GetNextRequired() is not Operator { Character: '(' }
            || !IsKeyWord(context.GetNextRequired(), "ONLINE")
            || context.GetNextRequired() is not Operator { Character: '=' }
            || context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.On or Keyword.Off } setting
            || context.GetNextRequired() is not Operator { Character: ')' })
        {
            throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        context.MoveNextOptional();
        if (setting.Keyword == Keyword.On && !context.Batch.IsSkipping && BatchContext.IsLocalTempName(tableName.Leaf))
            throw SimulatedSqlException.TemporaryTableColumnAlteredOnline();
    }

    /// <summary>
    /// Parses <c>ALTER TABLE … ALTER COLUMN &lt;col&gt; { ADD | DROP }
    /// { ROWGUIDCOL | SPARSE | PERSISTED | MASKED | HIDDEN | NOT FOR REPLICATION }</c>.
    /// ROWGUIDCOL picks the column <c>$ROWGUID</c> reads, and SPARSE is
    /// metadata, the row encoder already omitting NULLs, so either toggle is a
    /// marker flip with no storage effect.
    /// </summary>
    /// <remarks>
    /// Probe-confirmed refusals: a missing column is <b>Msg 4924</b> (State 1,
    /// where the PERSISTED form's is State 2), <c>ADD ROWGUIDCOL</c> on a table
    /// that already has one is <b>Msg 4925</b> and on a non-<c>uniqueidentifier</c>
    /// column <b>Msg 2761</b>, <c>DROP ROWGUIDCOL</c> where nothing carries it is
    /// <b>Msg 4926</b>, and <c>ADD SPARSE</c> on a NOT NULL / IDENTITY /
    /// ROWGUIDCOL column or one of the refused types is <b>Msg 1731</b>, on a
    /// computed column <b>Msg 4928</b> and on one carrying a DEFAULT
    /// <b>Msg 11410</b>. Real follows Msg 4925 / 4926 with a terminating
    /// <b>Msg 1750</b>, which the simulator omits — the first message is the
    /// load-bearing signal.
    /// </remarks>
    private static bool TryParseAlterColumnAttribute(
        ParserContext context, MultiPartName tableName, string columnName, bool adding)
    {
        var attribute = context.GetNextRequired() switch
        {
            ReservedKeyword { Keyword: Keyword.RowGuidCol } => ColumnAttribute.RowGuidCol,
            ReservedKeyword { Keyword: Keyword.Not } when TryConsumeNotForReplication(context) => ColumnAttribute.NotForReplication,
            UnquotedString { ContextualKeyword: ContextualKeyword.Sparse } => ColumnAttribute.Sparse,
            UnquotedString { ContextualKeyword: ContextualKeyword.Persisted } => ColumnAttribute.Persisted,
            UnquotedString { ContextualKeyword: ContextualKeyword.Masked } => ColumnAttribute.Masked,
            UnquotedString { ContextualKeyword: ContextualKeyword.Hidden } => ColumnAttribute.Hidden,
            _ => throw SimulatedSqlException.SyntaxErrorNear(context),
        };
        // ADD MASKED carries a `WITH (FUNCTION = '…')` clause; the others take
        // nothing.
        string? maskingFunctionText = null;
        if (attribute == ColumnAttribute.Masked && adding)
            maskingFunctionText = ParseMaskedWithClause(context);
        else if (attribute != ColumnAttribute.NotForReplication)
            context.MoveNextOptional();
        if (attribute == ColumnAttribute.Sparse)
            SkipOnlineClause(context, tableName);
        // PERSISTED takes no NOT NULL here, unlike a column definition's.
        if (attribute == ColumnAttribute.Persisted && context.Token is ReservedKeyword { Keyword: Keyword.Not } persistedTrailer)
            throw SimulatedSqlException.SyntaxErrorNearKeyword(persistedTrailer);
        if (context.Batch.IsSkipping)
            return true;

        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());

        HeapColumn? found = null;
        var collation = table.Names;
        foreach (var candidate in table.Columns)
        {
            if (collation.Equals(candidate.Name, columnName))
            {
                found = candidate;
                break;
            }
        }
        var target = found ?? throw SimulatedSqlException.AlterColumnDoesNotExist(columnName, table.Name, state: attribute switch { ColumnAttribute.Persisted => 2, ColumnAttribute.NotForReplication => 3, _ => 1 });

        if (attribute == ColumnAttribute.Persisted)
        {
            AlterColumnPersisted(context, table, target, adding);
            return true;
        }

        if (attribute == ColumnAttribute.Masked)
        {
            // Adding or dropping a mask takes ALTER ANY MASK on top of the
            // table's ALTER (probed 2026-10-04 against SQL Server 2025: Msg
            // 15247 state 5).
            if (!PermissionEnforcement.HoldsDatabasePermission(context.Batch, context.Batch.DatabaseFor(table), "ALTER ANY MASK"))
                throw SimulatedSqlException.UserDoesNotHavePermission(state: 5);
            AlterColumnMask(context, table, target, maskingFunctionText);
            return true;
        }

        // HIDDEN is open only to a period column, and toggles the parent's
        // flag alone: a history sibling's columns are never hidden (probed
        // 2026-10-02 against SQL Server 2025). Repeating a toggle is a no-op.
        if (attribute == ColumnAttribute.Hidden)
        {
            if (target.GeneratedAs == GeneratedAlwaysAsRow.None)
                throw SimulatedSqlException.HiddenOnNonGeneratedColumn(target.Name, table.Name);
            if (target.IsHidden != adding)
            {
                var columns = (HeapColumn[])table.Columns.Clone();
                columns[Array.IndexOf(columns, target)] = target.WithHidden(adding);
                table.Columns = columns;
                table.RecomputeStorageProjections();
            }
            return true;
        }

        // An identity column's alone, and repeating one is a no-op (probed
        // 2026-12-29 against SQL Server 2025).
        if (attribute == ColumnAttribute.NotForReplication)
        {
            var identity = target.Identity ?? throw SimulatedSqlException.NotForReplicationOnNonIdentityColumn(target.Name, table.Name);
            identity.NotForReplication = adding;
            return true;
        }

        if (attribute == ColumnAttribute.RowGuidCol)
        {
            if (!adding)
            {
                var carrier = FindRowGuidColumn(table) ?? throw SimulatedSqlException.NoRowGuidColToDrop(table.Name);
                carrier.IsRowGuidCol = false;
                return true;
            }
            if (FindRowGuidColumn(table) is not null)
                throw SimulatedSqlException.TableAlreadyHasRowGuidCol(table.Name);
            if (target.Type != SqlType.UniqueIdentifier)
                throw SimulatedSqlException.RowGuidColRequiresUniqueIdentifier();
            target.IsRowGuidCol = true;
            return true;
        }

        if (!adding)
        {
            target.IsSparse = false;
            return true;
        }
        if (target.Computed is not null)
            throw SimulatedSqlException.CannotAlterColumnOfKind(columnName, "COMPUTED");
        if (target.Default is not null)
            throw SimulatedSqlException.CannotMakeColumnSparseWithDefault(columnName, table.Name);
        if (!target.Nullable || target.Identity is not null || target.IsRowGuidCol || !SparseEligible(target.Type))
            throw SimulatedSqlException.CannotCreateSparseColumn(columnName, table.Name);
        if (HoldsCompressedRows(table))
            throw SimulatedSqlException.SparseColumnsIncompatibleWithCompression(table.Name);
        target.IsSparse = true;
        return true;
    }

    /// <summary>Whether the table or any of its indexes is compressed, which a sparse column can't join (Msg 11418).</summary>
    private static bool HoldsCompressedRows(HeapTable table) =>
        table.HeapDataCompression > 0
            || table.KeyConstraints.Exists(static key => key.DataCompression > 0)
            || table.Indexes.Exists(static index => index.DataCompression > 0);

    private enum ColumnAttribute
    {
        RowGuidCol,
        Sparse,
        Masked,
        Persisted,
        Hidden,
        NotForReplication,
    }

    /// <summary>
    /// <c>ALTER COLUMN c { ADD | DROP } PERSISTED</c>: converts a computed
    /// column between stored and evaluated-on-read in place, idempotently,
    /// which moves a storage slot in or out of every row (probed 2026-09-28
    /// against SQL Server 2025). <c>ADD</c> takes a deterministic expression
    /// (Msg 4936) and evaluates it for every row, so a row it fails on ends
    /// the statement as a write does; <c>DROP</c> is refused while a CHECK, a
    /// key, an index keying the column (an included column doesn't count), a
    /// statistics object, a foreign key or a schema-bound module depends on it
    /// (Msg 5074 each, then Msg 4922). A column that isn't computed is
    /// Msg 4919.
    /// </summary>
    private static void AlterColumnPersisted(ParserContext context, HeapTable table, HeapColumn target, bool adding)
    {
        if (target.Computed is null)
            throw SimulatedSqlException.PersistedOnNonComputedColumn(target.Name);
        if (target.IsPersisted == adding)
            return;

        var database = context.Batch.CurrentDatabase;
        var ordinal = Array.IndexOf(table.Columns, target);
        if (adding)
        {
            if (target.ComputedDefinition is { } definition
                && !Schemas.ModuleDeterminism.IsComputedColumnDeterministic(database, table.Columns, definition))
            {
                throw SimulatedSqlException.ComputedColumnCannotBePersisted(target.Name, table.Name);
            }
        }
        else
        {
            var blockers = CollectColumnBlockers(database, table, ordinal, target,
                includeCheckAndDefault: true, includeIndexes: true, includedColumnsBlock: false, includeStatistics: true);
            if (blockers.Count > 0)
                throw SimulatedSqlException.ColumnHasDependencies("ALTER COLUMN", target.Name, blockers);
        }

        var originalColumns = table.Columns;
        var originalStorageOrdinals = table.StorageOrdinals;
        var originalStoredColumns = table.StoredColumns;
        var newColumns = (HeapColumn[])originalColumns.Clone();
        newColumns[ordinal] = target.WithPersisted(adding);
        table.Columns = newColumns;
        table.RecomputeStorageProjections();

        // The slots after the one gained or lost shift; the keys and indexes
        // that name slots follow them, and back again on a rollback.
        var oldToNew = new int[originalStoredColumns.Length];
        var newToOld = new int[table.StoredColumns.Length];
        for (var i = 0; i < newColumns.Length; i++)
        {
            var before = originalStorageOrdinals[i];
            var after = table.StorageOrdinals[i];
            if (before >= 0)
                oldToNew[before] = after;
            if (after >= 0)
                newToOld[after] = before;
        }

        // Every row is rewritten, so an error evaluating one is followed by
        // Msg 3621 as a DML statement's is.
        context.Batch.CurrentStatement.WritesRows = context.Batch.CurrentStatement.CountsNoRows = true;
        try
        {
            var oldHeap = table.Heap;
            var newHeap = new Heap { Owner = table };
            var newStoredColumns = table.StoredColumns;
            var full = new SqlValue[newColumns.Length];
            byte[]? encoded = null;
            foreach (var oldBytes in oldHeap.EnumerateRows())
            {
                for (var i = 0; i < newColumns.Length; i++)
                {
                    full[i] = originalStorageOrdinals[i] is var stored and >= 0
                        ? RowDecoder.DecodeColumn(originalStoredColumns, oldBytes, stored, oldHeap)
                        : SqlValue.Null(newColumns[i].Type);
                }
                if (adding)
                {
                    try
                    {
                        full[ordinal] = EvaluateComputedColumn(table, full, ordinal, context.Batch);
                    }
                    catch (SimulatedSqlException evaluation)
                    {
                        evaluation.EndedColumnRewrite = true;
                        throw;
                    }
                }
                var values = new SqlValue[newStoredColumns.Length];
                for (var i = 0; i < newColumns.Length; i++)
                {
                    if (table.StorageOrdinals[i] is var slot and >= 0)
                        values[slot] = full[i];
                }
                var length = RowEncoder.EncodeRowInto(newStoredColumns, values, newHeap, ref encoded);
                _ = newHeap.Insert(encoded.AsSpan(0, length));
            }
            table.AdoptHeap(newHeap, newStoredColumns);
        }
        catch
        {
            table.Columns = originalColumns;
            table.RecomputeStorageProjections();
            throw;
        }
        var slotAfter = table.StorageOrdinals[ordinal];
        var slotBefore = originalStorageOrdinals[ordinal];
        RemapStorageSlots(table, oldToNew, ordinal, slotAfter);
        RecordDdlUndo(context, () => RemapStorageSlots(table, newToOld, ordinal, slotBefore));
    }

    /// <summary>
    /// Moves every storage slot a key constraint or index names through
    /// <paramref name="slotMap"/>, and points whatever names the column at
    /// <paramref name="columnOrdinal"/> at <paramref name="columnSlot"/> — -1
    /// being the no-slot marker a non-persisted computed column carries.
    /// </summary>
    private static void RemapStorageSlots(HeapTable table, int[] slotMap, int columnOrdinal, int columnSlot)
    {
        int Map(int slot) => slot >= 0 ? slotMap[slot] : slot;
        foreach (var key in table.KeyConstraints)
        {
            for (var i = 0; i < key.StorageOrdinals.Length; i++)
                key.StorageOrdinals[i] = key.FullOrdinals[i] == columnOrdinal ? columnSlot : Map(key.StorageOrdinals[i]);
        }
        foreach (var index in table.Indexes)
        {
            for (var i = 0; i < index.KeyColumns.Length; i++)
            {
                var keyColumn = index.KeyColumns[i];
                var slot = keyColumn.ColumnOrdinal == columnOrdinal ? columnSlot : Map(keyColumn.StorageOrdinal);
                index.KeyColumns[i] = new IndexKeyColumn(slot, keyColumn.ColumnOrdinal, keyColumn.IsDescending);
                index.KeyStorageOrdinals[i] = slot;
            }
            for (var i = 0; i < index.IncludedColumns.Length; i++)
                index.IncludedColumns[i] = index.IncludedColumnOrdinals[i] == columnOrdinal ? columnSlot : Map(index.IncludedColumns[i]);
        }
        KeyLockGroup.FollowMovedColumns(table);
    }

    private static HeapColumn? FindRowGuidColumn(HeapTable table)
    {
        foreach (var column in table.Columns)
        {
            if (column.IsRowGuidCol)
                return column;
        }
        return null;
    }

    /// <summary>
    /// The types real refuses to make sparse: the legacy LOBs, the spatial pair
    /// and user-defined types. Probe-confirmed as part of the Msg 1731 message's
    /// own list.
    /// </summary>
    private static bool SparseEligible(SqlType type) =>
        type is not TextSqlType && type is not NTextSqlType && type != SqlType.Image
        && type != SqlType.Geography && type != SqlType.Geometry && type != SqlType.RowVersion;
}
