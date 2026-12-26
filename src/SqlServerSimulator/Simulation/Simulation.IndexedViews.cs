using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;
using StoredIndex = SqlServerSimulator.Storage.Index;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Records a <c>CREATE [UNIQUE] [CLUSTERED | NONCLUSTERED] INDEX … ON
    /// &lt;view&gt;</c> — an indexed (materialized) view. Applies the three
    /// probe-confirmed gates in real SQL Server 2025's order, resolves the
    /// key / INCLUDE columns to <b>view OUTPUT-column</b> ordinals, validates
    /// the current view rows for duplicates when UNIQUE (Msg 1505), records
    /// the index on <see cref="View.Indexes"/>, and wires the base tables so a
    /// later base-table INSERT / UPDATE re-validates uniqueness (Msg 2601).
    /// </summary>
    /// <remarks>
    /// Gate order (probe-confirmed 2026-07-17): <strong>Msg 1939</strong> (view
    /// not schema bound — uses the view's leaf name) fires first; then
    /// <strong>Msg 1941</strong> (a non-unique CLUSTERED index is never
    /// allowed on a view); then <strong>Msg 1940</strong> (any index requires
    /// an existing unique clustered index, i.e. the first index on a view must
    /// be UNIQUE CLUSTERED). The qualifying battery real runs after those —
    /// determinism, DISTINCT / TOP / OUTER JOIN / set-op / subquery shape, and
    /// the aggregate rules — follows in
    /// <see cref="EnforceIndexedViewQualifies"/>. See
    /// <c>docs/indexes.md</c>.
    /// </remarks>
    private void CreateIndexOnView(
        ParserContext context, View view, string indexName, bool isUnique, bool isClustered,
        List<(string Name, bool IsDescending)> keyColumns, List<string> includeColumnNames,
        BooleanExpression? filter, string? filterDefinition, IndexOptions options)
    {
        var collation = context.Batch.CurrentDatabase.Collation;
        var qualifiedViewName = $"{view.Schema.Name}.{view.Name}";

        // The view's stored body is what the index materializes, so both the
        // view's own creation-time QUOTED_IDENTIFIER capture and the indexing
        // session's SET options have to read it the same way. Real checks the
        // view first: a view created under OFF raises Msg 1935 even from a
        // session with QI ON, and only an ON-created view falls through to the
        // session's own Msg 1934 (probe-confirmed).
        if (!view.UsesQuotedIdentifier)
            throw SimulatedSqlException.CannotCreateIndexObjectCreatedWithOptionsOff(view.Name, QuotedIdentifierOptionName);
        if (!view.UsesAnsiNulls)
            throw SimulatedSqlException.CannotCreateIndexObjectCreatedWithOptionsOff(view.Name, "ANSI_NULLS");
        if (IncorrectSetOptionNames(context) is { } setOptions)
            throw SimulatedSqlException.IncorrectSetOptions("CREATE INDEX", setOptions);
        // Every table and function the body reaches carries the same
        // creation-time requirement (probed 2026-10-04 against SQL Server
        // 2025).
        var reachedTables = new HashSet<HeapTable>();
        this.CollectViewBaseTables(context.Batch, view, reachedTables, []);
        foreach (var table in reachedTables)
        {
            if (!table.UsesAnsiNulls)
                throw SimulatedSqlException.CannotCreateIndexObjectCreatedWithOptionsOff(table.Name, "ANSI_NULLS");
        }
        foreach (var function in AnalyzeIndexedViewShape(context.Batch, view).CalledFunctions)
        {
            if (!function.UsesAnsiNulls)
                throw SimulatedSqlException.CannotCreateIndexObjectCreatedWithOptionsOff(function.Name, "ANSI_NULLS");
        }

        if (!view.IsSchemaBound)
            throw SimulatedSqlException.CannotIndexViewNotSchemaBound(view.Name);
        if (isClustered && !isUnique)
            throw SimulatedSqlException.CannotIndexViewNonUniqueClustered(qualifiedViewName);
        StoredIndex? uniqueClustered = null;
        foreach (var existing in view.Indexes)
        {
            if (existing.IsUnique && existing.IsClustered)
            {
                uniqueClustered = existing;
                break;
            }
        }
        if (uniqueClustered is null && !(isUnique && isClustered))
            throw SimulatedSqlException.CannotIndexViewNoUniqueClustered(qualifiedViewName);
        // A view takes one clustered index, and no filter: a clustered one's
        // WHERE is a syntax error there, a nonclustered one's Msg 10610
        // (probed 2026-10-04 against SQL Server 2025).
        if (isClustered && uniqueClustered is not null && !(options.DropExisting && collation.Equals(uniqueClustered.Name, indexName)))
            throw SimulatedSqlException.MoreThanOneClusteredIndexOnView(qualifiedViewName, uniqueClustered.Name);
        if (filter is not null)
        {
            throw isClustered
                ? SimulatedSqlException.SyntaxErrorNearText("WHERE")
                : SimulatedSqlException.FilteredIndexOnView(indexName, qualifiedViewName);
        }

        EnforceIndexedViewQualifies(context, view, indexName);
        this.RejectIndexOverSecurityPolicyTable(context.Batch, view, qualifiedViewName);

        // DROP_EXISTING replaces an index of the same name, keeping the
        // others (probed 2026-10-04 against SQL Server 2025).
        StoredIndex? replaced = null;
        foreach (var existing in view.Indexes)
        {
            if (collation.Equals(existing.Name, indexName))
                replaced = options.DropExisting ? existing : throw SimulatedSqlException.IndexAlreadyExists(indexName, qualifiedViewName);
        }

        var resolvedKeyColumns = new IndexKeyColumn[keyColumns.Count];
        for (var i = 0; i < keyColumns.Count; i++)
        {
            // View row bytes are encoded in OutputColumns order, so the output
            // ordinal doubles as both the storage ordinal (decode) and the
            // column ordinal (sys.index_columns.column_id = ordinal + 1).
            var ordinal = ResolveViewOutputOrdinal(collation, view, keyColumns[i].Name);
            // A float or real key column has to read a column straight;
            // computed, it is Msg 1901 (probed 2026-10-04 against SQL Server
            // 2025).
            if (view.OutputColumns[ordinal].Type is FloatSqlType or RealSqlType && !ViewColumnPassesThrough(view, ordinal))
                throw SimulatedSqlException.ViewIndexKeyImprecise(indexName, qualifiedViewName, view.OutputColumns[ordinal].Name);
            resolvedKeyColumns[i] = new IndexKeyColumn(ordinal, ordinal, keyColumns[i].IsDescending);
        }
        var resolvedIncludeColumns = new int[includeColumnNames.Count];
        var resolvedIncludeOrdinals = new int[includeColumnNames.Count];
        for (var i = 0; i < includeColumnNames.Count; i++)
        {
            var ordinal = ResolveViewOutputOrdinal(collation, view, includeColumnNames[i]);
            resolvedIncludeColumns[i] = ordinal;
            resolvedIncludeOrdinals[i] = ordinal;
        }

        var index = new StoredIndex(
            indexName,
            context.CurrentDatabase.AllocateObjectId(),
            isUnique,
            isClustered,
            resolvedKeyColumns,
            resolvedIncludeColumns,
            resolvedIncludeOrdinals,
            filter,
            filterDefinition,
            // IGNORE_DUP_KEY is unreachable here: an index over a view
            // carrying it is rejected with Msg 1990 before this point.
            options);

        if (isUnique)
        {
            var (schema, rows) = this.MaterializeViewForEnforcement(context.Batch, view);
            if (FindFirstDuplicateViewKey(index, schema, rows) is { } dupKey)
                throw SimulatedSqlException.DuplicateKeyOnCreate(qualifiedViewName, indexName, FormatIndexKeyValues(dupKey));
        }

        StoredIndex[] before = [.. view.Indexes];
        var bases = view.ReferencedBaseTables;
        if (replaced is not null)
            view.Indexes[view.Indexes.IndexOf(replaced)] = index;
        else
            view.Indexes.Add(index);
        this.RegisterViewDependencies(context.Batch, view);
        // An enclosing transaction's rollback takes the index back off, and
        // with the view's first index, its maintenance (probed 2026-10-04
        // against SQL Server 2025).
        RecordDdlUndo(context, () =>
        {
            view.Indexes.Clear();
            view.Indexes.AddRange(before);
            if (before.Length == 0)
                DetachIndexedViewDependencies(view);
            else
                view.ReferencedBaseTables = bases;
        });
    }

    /// <summary>Whether a view's output column reads a base column unchanged.</summary>
    private static bool ViewColumnPassesThrough(View view, int ordinal) =>
        view.BaseColumnOrdinals.Length > ordinal ? view.BaseColumnOrdinals[ordinal] >= 0
            : view.DerivedOutputColumns is { } derived && derived.Length > ordinal && !derived[ordinal];

    private static int ResolveViewOutputOrdinal(Collation collation, View view, string columnName)
    {
        for (var i = 0; i < view.OutputColumns.Length; i++)
        {
            if (collation.Equals(view.OutputColumns[i].Name, columnName))
                return i;
        }
        throw SimulatedSqlException.IndexColumnMissing(columnName);
    }

    /// <summary>
    /// Re-evaluates every indexed view that references <paramref name="mutatedTable"/>
    /// as a base and enforces each view's UNIQUE index, raising
    /// <strong>Msg 2601</strong> (naming the schema-qualified view + index and
    /// rendering the duplicate key) on a collision. Called after an INSERT /
    /// UPDATE has applied its heap writes, so the re-evaluation sees the new
    /// base rows; a violation propagates and <c>RunMutation</c>'s undo log
    /// rolls the statement back (statement atomicity). Zero-cost when the
    /// table has no dependent indexed views. Deletes alone, <paramref name="onlyDeletes"/>,
    /// take rows out of a view and can only duplicate a key that holds a value
    /// computed over them, a group's count (probed 2026-12-26 against SQL
    /// Server 2025).
    /// </summary>
    internal void EnforceIndexedViews(HeapTable mutatedTable, BatchContext batch, bool onlyDeletes = false)
    {
        bool IsJudged(View view, StoredIndex index) =>
            index is { IsUnique: true, IsDisabled: false }
            && (!onlyDeletes || (view.GroupsRows && Array.Exists(index.KeyColumns, column => !ViewColumnPassesThrough(view, column.StorageOrdinal))));

        if (mutatedTable.DependentIndexedViews.Count == 0)
            return;
        foreach (var view in mutatedTable.DependentIndexedViews)
        {
            if (!view.Indexes.Exists(index => IsJudged(view, index)))
                continue;

            var (schema, rows) = this.MaterializeViewForEnforcement(batch, view);
            var qualifiedViewName = $"{view.Schema.Name}.{view.Name}";
            foreach (var index in view.Indexes)
            {
                if (!IsJudged(view, index))
                    continue;
                if (FindFirstDuplicateViewKey(index, schema, rows) is { } dupKey)
                    throw SimulatedSqlException.ViolationOfUniqueIndex(index.Name, qualifiedViewName, FormatIndexKeyValues(dupKey));
            }
        }
    }

    /// <summary>Notes a write of <paramref name="table"/> whose indexed views the statement is to judge once it is done (<see cref="BatchContext.IndexedViewWrites"/>).</summary>
    private static void NoteIndexedViewWrite(BatchContext batch, HeapTable table, bool deletes)
    {
        if (table.DependentIndexedViews.Count == 0)
            return;
        var writes = batch.IndexedViewWrites ??= new(ReferenceEqualityComparer.Instance);
        writes[table] = deletes && writes.GetValueOrDefault(table, true);
    }

    /// <summary>Judges the indexed views over what the statement has noted so far (<see cref="NoteIndexedViewWrite"/>).</summary>
    internal static void EnforceNotedIndexedViews(BatchContext batch)
    {
        if (batch.IndexedViewWrites is not { } writes)
            return;
        batch.IndexedViewWrites = null;
        foreach (var (table, onlyDeletes) in writes)
            batch.Connection.Simulation.EnforceIndexedViews(table, batch, onlyDeletes);
    }

    /// <summary>
    /// Msg 1505 for the first of <paramref name="indexes"/>, unique ones of
    /// <paramref name="view"/> about to be enabled again, that the rows
    /// written while it was disabled leave a duplicate key in.
    /// </summary>
    private void RequireUniqueViewKeys(BatchContext batch, View view, List<StoredIndex> indexes)
    {
        if (!indexes.Exists(static index => index is { IsUnique: true, IsDisabled: true }))
            return;
        var (schema, rows) = this.MaterializeViewForEnforcement(batch, view);
        foreach (var index in indexes)
        {
            if (index is { IsUnique: true, IsDisabled: true } && FindFirstDuplicateViewKey(index, schema, rows) is { } duplicate)
                throw SimulatedSqlException.DuplicateKeyOnCreate($"{view.Schema.Name}.{view.Name}", index.Name, FormatIndexKeyValues(duplicate));
        }
    }

    /// <summary>
    /// Scans the materialized view rows for the first key-tuple collision
    /// under <paramref name="index"/>, returning the duplicate key or null.
    /// NULLs compare equal (SQL Server's UNIQUE-index rule), matching the
    /// heap-table unique-index path (<c>SqlValue.Equals</c>).
    /// </summary>
    private static SqlValue[]? FindFirstDuplicateViewKey(StoredIndex index, SqlType[] schema, List<byte[]> rows)
    {
        var seen = new HashSet<SqlValueKey>();
        foreach (var rowBytes in rows)
        {
            var key = new SqlValue[index.KeyColumns.Length];
            for (var k = 0; k < key.Length; k++)
                key[k] = RowDecoder.DecodeColumn(schema, rowBytes, index.KeyColumns[k].StorageOrdinal);
            if (!seen.Add(new SqlValueKey(key)))
                return key;
        }
        return null;
    }

    /// <summary>
    /// Executes a view body once and materializes its rows into a list, paired
    /// with the body's result schema (for column decode). Mirrors
    /// <see cref="InvokeViewCore"/>'s child-batch construction but returns the
    /// full result eagerly (enforcement needs to re-scan the rows per index).
    /// </summary>
    private (SqlType[] Schema, List<byte[]> Rows) MaterializeViewForEnforcement(BatchContext outerBatch, View view)
    {
        var connection = outerBatch.Connection;
        if (connection.NestingLevel >= SimulatedDbConnection.MaxNestingLevel)
            throw SimulatedSqlException.MaximumNestingLevelExceeded();
        using var bodyCommand = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // view.BodyText is the view's pre-validated stored body, not external input
        bodyCommand.CommandText = view.BodyText;
#pragma warning restore CA2100
        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        var dummyFrame = new UdfFrame(SqlType.Int32);
        // A write through a three-part name maintains the view in its own
        // database.
        var moduleScope = ModuleDatabaseScope.Enter(connection, view.Schema.Database, bindsIdentity: false);
        // The view body re-parses under the view's own creation-time
        // QUOTED_IDENTIFIER capture, not the mutating session's — same rule
        // as InvokeViewCore, and the reason a QI-OFF session can still have
        // its writes maintained against an ON-created indexed view.
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        connection.QuotedIdentifiers = view.UsesQuotedIdentifier;
        var savedAnsiNulls = connection.AnsiNulls;
        connection.AnsiNulls = view.UsesAnsiNulls;
        var innerBatch = new BatchContext(bodyCommand, variables, dummyFrame) { SuppressDiagnosticsResolution = true };
        innerBatch.AdoptStatementFreezeFrom(outerBatch);
        connection.NestingLevel++;
        try
        {
            var parser = innerBatch.Parser;
            parser.MoveNextRequired();
            var bodySelection = ParseBodyQuery(parser);
            var resultSet = bodySelection.Execute(innerBatch, outerResolver: null);
            var rows = new List<byte[]>();
            foreach (var rowBytes in resultSet.RowBytes)
                rows.Add(rowBytes);
            return (resultSet.Schema, rows);
        }
        finally
        {
            // The child batch executes a Selection directly rather than
            // through the dispatch loop, so nothing else runs the loop's
            // statement-end lock release: without this the Sch-S the body
            // took on each base table outlives the statement (and the
            // connection), and the next connection's Sch-M on that table
            // waits forever.
            innerBatch.ReleaseStatementSchemaLocks();
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
            connection.NestingLevel--;
            moduleScope.Exit();
        }
    }

    /// <summary>
    /// Collects the view's base tables (walking JOINs / subqueries / nested
    /// schema-bound views) and registers the view on each base table's
    /// <see cref="HeapTable.DependentIndexedViews"/> so their DML re-validates
    /// it. Runs once per CREATE INDEX at the cold path. View-dependency
    /// tracking isn't otherwise modeled, so this is a targeted re-parse of the
    /// body under a resolution sink rather than a shared dependency graph.
    /// </summary>
    private void RegisterViewDependencies(BatchContext outerBatch, View view)
    {
        var tables = new HashSet<HeapTable>();
        var visited = new HashSet<View>();
        this.CollectViewBaseTables(outerBatch, view, tables, visited);
        view.ReferencedBaseTables = [.. tables];
        view.GroupsRows = this.AnalyzeIndexedViewShape(outerBatch, view).HasGroupBy;
        foreach (var table in tables)
        {
            if (!table.DependentIndexedViews.Contains(view))
                table.DependentIndexedViews.Add(view);
        }
    }

    private void CollectViewBaseTables(BatchContext outerBatch, View view, HashSet<HeapTable> tables, HashSet<View> visited)
    {
        if (!visited.Add(view))
            return;
        var connection = outerBatch.Connection;
        if (connection.NestingLevel >= SimulatedDbConnection.MaxNestingLevel)
            return;
        using var bodyCommand = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // view.BodyText is the view's pre-validated stored body, not external input
        bodyCommand.CommandText = view.BodyText;
#pragma warning restore CA2100
        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        var dummyFrame = new UdfFrame(SqlType.Int32);
        // The view body re-parses under the view's own creation-time
        // QUOTED_IDENTIFIER capture, not the mutating session's — same rule
        // as InvokeViewCore, and the reason a QI-OFF session can still have
        // its writes maintained against an ON-created indexed view.
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        connection.QuotedIdentifiers = view.UsesQuotedIdentifier;
        var savedAnsiNulls = connection.AnsiNulls;
        connection.AnsiNulls = view.UsesAnsiNulls;
        var innerBatch = new BatchContext(bodyCommand, variables, dummyFrame) { SuppressDiagnosticsResolution = true };
        innerBatch.AdoptStatementFreezeFrom(outerBatch);
        var nestedViews = new HashSet<View>();
        innerBatch.DependencySink = (tables, nestedViews);
        connection.NestingLevel++;
        try
        {
            var parser = innerBatch.Parser;
            parser.MoveNextRequired();
            _ = ParseBodyQuery(parser);
        }
        finally
        {
            innerBatch.ReleaseStatementSchemaLocks();
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
            connection.NestingLevel--;
        }
        foreach (var nested in nestedViews)
            this.CollectViewBaseTables(outerBatch, nested, tables, visited);
    }

    /// <summary>
    /// The qualifying battery real SQL Server runs when an index is created on
    /// a view. Every shape below creates fine as a *view* and fails only here
    /// (probe-confirmed against SQL Server 2025), so the check re-parses the
    /// stored body with an <see cref="IndexedViewShape"/> collector installed
    /// rather than inspecting anything stamped at CREATE VIEW.
    /// <para><strong>Gate order is the simulator's own.</strong> Each rejection
    /// was probed in isolation, so real's precedence when a view violates
    /// several at once isn't pinned; a body with both DISTINCT and TOP may name
    /// the other one on real.</para>
    /// </summary>
    private void EnforceIndexedViewQualifies(ParserContext context, View view, string indexName)
    {
        var shape = AnalyzeIndexedViewShape(context.Batch, view);
        // Real database-qualifies the view in every message of this family.
        var qualified = $"{context.Batch.CurrentDatabase.Name}.{view.Schema.Name}.{view.Name}";

        // The one gate whose precedence is probe-confirmed: a CTE-bearing body
        // reports Msg 10137 ahead of the DISTINCT, subquery and
        // nondeterministic-function rejections it also violates.
        if (shape.CteName is { } cteName)
            throw SimulatedSqlException.IndexedViewReferencesCte(qualified, cteName);
        if (shape.ReferencedView is { } referencedView)
            throw SimulatedSqlException.IndexedViewReferencesView(qualified, referencedView);
        // A PIVOT names itself ahead of the derived table it reads.
        if (shape.HasPivot)
            throw SimulatedSqlException.IndexedViewHasPivot(qualified);
        if (shape.DerivedTableAlias is { } derivedAlias)
            throw SimulatedSqlException.IndexedViewReferencesDerivedTable(qualified, derivedAlias);
        if (shape.TableValuedFunction is { } tableValuedFunction)
            throw SimulatedSqlException.IndexedViewReferencesTableValuedFunction(qualified, tableValuedFunction);
        if (shape.UsesOpenJson)
            throw SimulatedSqlException.IndexedViewUsesOpenJson(qualified);
        if (shape.UsesXmlMethod)
            throw SimulatedSqlException.IndexedViewUsesXmlMethod(qualified);
        if (shape.HasTableHint)
            throw SimulatedSqlException.IndexedViewHasTableHint(qualified);
        if (ModuleDeterminism.FindNondeterminism(context.Batch.CurrentDatabase, view) is var (kind, name))
        {
            throw kind switch
            {
                ModuleDeterminism.Nondeterminism.BuiltIn => SimulatedSqlException.IndexedViewIsNondeterministic(qualified, name!),
                ModuleDeterminism.Nondeterminism.ImplicitDateConversion => SimulatedSqlException.IndexedViewHasImplicitDateConversion(qualified),
                ModuleDeterminism.Nondeterminism.UserFunction => SimulatedSqlException.IndexedViewUsesNondeterministicFunction(qualified, name!),
                _ => SimulatedSqlException.IndexedViewHasNondeterministicConvert(qualified),
            };
        }
        if (shape.SelfJoinedTable is { } selfJoined)
        {
            throw SimulatedSqlException.IndexedViewHasSelfJoin(
                qualified,
                $"{context.Batch.CurrentDatabase.Name}.{SchemaNameOf(context.Batch.CurrentDatabase, selfJoined)}.{selfJoined.Name}");
        }
        if (shape.HasDistinct)
            throw SimulatedSqlException.IndexedViewHasDistinct(qualified);
        if (shape.HasTopOrOffset)
            throw SimulatedSqlException.IndexedViewHasTopOrOffset(qualified);
        if (shape.HasOuterJoin)
            throw SimulatedSqlException.IndexedViewHasOuterJoin(qualified);
        if (shape.HasApply)
            throw SimulatedSqlException.IndexedViewHasApply(qualified);
        if (shape.HasSetOperation)
            throw SimulatedSqlException.IndexedViewHasSetOperator(qualified);
        if (shape.HasSubquery)
            throw SimulatedSqlException.IndexedViewHasSubquery(qualified);
        if (shape.HasWindow)
            throw SimulatedSqlException.IndexedViewHasWindow(qualified);
        if (shape.HasHaving)
            throw SimulatedSqlException.IndexedViewHasHaving(qualified);
        if (shape.HasGroupingSets)
            throw SimulatedSqlException.IndexedViewHasGroupingSets(qualified);
        if (shape.UsesStarOperator)
            throw SimulatedSqlException.IndexedViewUsesStarOperator(qualified);
        if (shape.ImpreciseFilterColumn is { } imprecise)
            throw SimulatedSqlException.IndexedViewFiltersOnImpreciseColumn(qualified, imprecise);
        if (shape.ImpreciseFilterConstant)
            throw SimulatedSqlException.IndexedViewHasImpreciseConstant(qualified);

        foreach (var aggregate in shape.Aggregates)
        {
            // COUNT has its own message pointing at COUNT_BIG; the rest of the
            // disallowed family shares Msg 10125 and names itself. Aggregates
            // outside both sets (STRING_AGG and friends) are left alone rather
            // than guessed at — an unprobed rejection would be the
            // over-restrictive direction.
            if (aggregate == AggregateKind.Count)
                throw SimulatedSqlException.IndexedViewUsesCount(qualified);
            if (DisallowedAggregateName(aggregate) is { } aggregateName)
                throw SimulatedSqlException.IndexedViewHasDisallowedAggregate(qualified, aggregateName);
        }

        if (shape.HasGroupBy && !shape.Aggregates.Contains(AggregateKind.CountBig))
            throw SimulatedSqlException.IndexedViewMissingCountBig(qualified);
        if (shape.SumsNullableExpression)
            throw SimulatedSqlException.IndexedViewSumsNullableExpression(indexName, qualified);
        if (shape.ExpressionOverAggregate)
            throw SimulatedSqlException.IndexedViewHasExpressionOverAggregate(indexName, qualified);
        if (shape.GroupingExpressionNotProjected)
            throw SimulatedSqlException.IndexedViewGroupByNotProjected(indexName, qualified);
    }

    /// <summary>
    /// Whether <paramref name="view"/> could carry an index —
    /// <c>OBJECTPROPERTY(…, 'IsIndexable')</c>: schema-bound, created under
    /// <c>QUOTED_IDENTIFIER</c> and <c>ANSI_NULLS</c> ON, and clear of the
    /// whole qualifying battery (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal bool IsViewIndexable(BatchContext batch, View view)
    {
        if (!view.IsSchemaBound || !view.UsesQuotedIdentifier || !view.UsesAnsiNulls)
            return false;
        try
        {
            this.EnforceIndexedViewQualifies(batch.Parser, view, indexName: "");
            return true;
        }
        catch (SimulatedSqlException)
        {
            return false;
        }
    }

    /// <summary>
    /// The name Msg 10125 embeds for an aggregate an indexed view may not use,
    /// or null when the aggregate is allowed (or not classified).
    /// </summary>
    private static string? DisallowedAggregateName(AggregateKind kind) => kind switch
    {
        AggregateKind.Avg => "AVG",
        AggregateKind.Max => "MAX",
        AggregateKind.Min => "MIN",
        AggregateKind.Stdev => "STDEV",
        AggregateKind.StdevP => "STDEVP",
        AggregateKind.Var => "VAR",
        AggregateKind.VarP => "VARP",
        _ => null,
    };

    /// <summary>Schema name for a table, resolved by its schema id.</summary>
    private static string SchemaNameOf(Database database, HeapTable table)
    {
        foreach (var (name, schema) in database.Schemas)
        {
            if (schema.SchemaId == table.SchemaId)
                return name;
        }
        return Database.DefaultSchemaName;
    }

    /// <summary>
    /// Re-parses a view's stored body purely to collect the structural facts
    /// <see cref="EnforceIndexedViewQualifies"/> judges. Mirrors
    /// <c>InvokeViewCore</c>'s child-batch setup but stops at parse — nothing
    /// is executed, so the body's side-effect-free shape is all that's read.
    /// </summary>
    internal IndexedViewShape AnalyzeIndexedViewShape(BatchContext outerBatch, View view)
    {
        using var bodyCommand = new SimulatedDbCommand(this, outerBatch.Connection);
#pragma warning disable CA2100 // view.BodyText is the view's pre-validated stored body, not external input
        bodyCommand.CommandText = view.BodyText;
#pragma warning restore CA2100
        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        var innerBatch = new BatchContext(bodyCommand, variables, new UdfFrame(SqlType.Int32))
        {
            SuppressDiagnosticsResolution = true,
        };
        innerBatch.AdoptStatementFreezeFrom(outerBatch);

        var shape = new IndexedViewShape();
        var parser = innerBatch.Parser;
        parser.IndexedViewShapeCollector = shape;
        try
        {
            parser.MoveNextRequired();
            _ = ParseBodyQuery(parser);
        }
        finally
        {
            innerBatch.ReleaseStatementSchemaLocks();
        }
        shape.HasSubquery = parser.SubqueriesParsed > 0;
        return shape;
    }
}
