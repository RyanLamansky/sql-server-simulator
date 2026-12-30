using System.Globalization;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// Browse mode: a SELECT statement run under SET NO_BROWSETABLE ON — which
// SqlClient wraps a CommandBehavior.KeyInfo command in — carries its base
// tables' key and rowversion columns as hidden trailing columns, and tells
// the client each column's base table and column (the TDS TABNAME and COLINFO
// tokens), from which SqlClient's GetSchemaTable fills BaseTableName,
// BaseColumnName, IsKey, IsHidden, IsExpression and IsAliased.
internal sealed partial class Selection
{
    /// <summary>
    /// Whether this query specification is a browse-mode statement's own —
    /// the statement's query rather than a nested one, not a set operation's
    /// branch (the set operation's result is described as a whole), not an
    /// <c>INTO</c> or an assignment — consuming the statement's flag either
    /// way. A grouped or DISTINCT one is described but gets no hidden columns
    /// (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    private static bool TakeBrowseStatement(BatchContext parseBatch, QueryScope scope, MultiPartName? intoTarget, bool isAssignmentOnly)
    {
        var context = parseBatch.Parser;
        if (!context.BrowseStatement || scope.Position != QueryPosition.Statement)
            return false;
        context.BrowseStatement = false;
        return intoTarget is null && !isAssignmentOnly
            && context.Token is not ReservedKeyword { Keyword: Keyword.Union or Keyword.Except or Keyword.Intersect };
    }

    /// <summary>
    /// Browse metadata for the result of a set operation or of a query without
    /// a FROM, whose columns name no base table: every one reads as an
    /// expression.
    /// </summary>
    internal static BrowseInfo TablelessBrowseInfo(int columns)
    {
        var info = new (byte Table, byte Status, string? BaseName)[columns];
        Array.Fill(info, (0, 0x04, null));
        return new BrowseInfo([], info);
    }

    /// <summary>
    /// Whether this query block is a body a browse statement flattens (see
    /// <see cref="ParserContext.BrowseFlattenBody"/>) — not a set operation's
    /// branch, an <c>INTO</c> or an assignment.
    /// </summary>
    private static bool FlattensForBrowse(ParserContext context, MultiPartName? intoTarget, bool isAssignmentOnly) =>
        context.BrowseFlattenBody && !context.InParenthesizedBranch && intoTarget is null && !isAssignmentOnly
        && context.Token is not ReservedKeyword { Keyword: Keyword.Union or Keyword.Except or Keyword.Intersect };

    /// <summary>
    /// Whether this plan is a body a browse statement flattens: its columns
    /// describe down to its base tables, and its last
    /// <see cref="HiddenColumnCount"/> columns carry their hidden browse columns.
    /// </summary>
    internal bool BrowseFlattened;

    /// <summary>
    /// Whether a flattened body passes its rows through whole — no grouping,
    /// DISTINCT or HAVING — so the statement over it carries their keys.
    /// </summary>
    internal bool BrowsePassesRows;

    /// <summary>
    /// Appends, for each base table a browse statement reaches — in FROM order,
    /// through the derived tables, views, CTEs and inline functions it
    /// flattens, a multi-statement function's return table among them — its key columns
    /// and then its rowversion column that the select list doesn't already
    /// read, as the hidden columns real carries in every row; returns how many.
    /// A table reached through a grouped or DISTINCT body contributes none.
    /// </summary>
    private static int AppendBrowseHiddenColumns(FromSource[] sources, List<Expression> expressions)
    {
        var hidden = 0;
        foreach (var (table, keyed) in BrowseTables(sources))
        {
            if (!keyed)
                continue;
            foreach (var ordinal in BrowseColumnOrdinals(BrowseHeap(table)!))
            {
                if (expressions.Exists(expression => BrowseBaseColumn(sources, expression) is { Table: { } projected, Ordinal: var o } && ReferenceEquals(projected, table) && o == ordinal)
                    || BrowseReference(sources, table, ordinal) is not { } reference)
                {
                    continue;
                }
                expressions.Add(reference);
                hidden++;
            }
        }
        return hidden;
    }

    /// <summary>
    /// Each base table <paramref name="sources"/> reach, flattened through the
    /// bodies a browse statement flattens, in FROM order — and whether its
    /// rows reach the statement whole, so its key columns can ride them.
    /// </summary>
    private static IEnumerable<(FromSource Table, bool Keyed)> BrowseTables(FromSource[] sources, bool keyed = true)
    {
        foreach (var source in sources)
        {
            if (source.BrowseBody is { } body)
            {
                if (body is { BrowseFlattened: true, BranchFromSources: { } inner })
                {
                    foreach (var table in BrowseTables(inner, keyed && body.BrowsePassesRows))
                        yield return table;
                }
            }
            else if (BrowseHeap(source) is not null)
            {
                yield return (source, keyed);
            }
        }
    }

    /// <summary>
    /// The base table browse mode describes <paramref name="source"/> as: its
    /// own table, or a multi-statement function call's return table; null for
    /// any other source.
    /// </summary>
    private static HeapTable? BrowseHeap(FromSource source) =>
        source is { BackingTable: { } table, IsPlaceholder: false } ? table : source.BrowseReturnTable?.Shape;

    /// <summary>
    /// The base-table column <paramref name="expression"/> reads, through any
    /// flattened body between — the base table's FROM source and the column's
    /// ordinal — or, where it reads none, whether it is an expression (a
    /// computed value, or a column of a set operation's body).
    /// </summary>
    private static (FromSource? Table, int Ordinal, bool IsExpression) BrowseBaseColumn(FromSource[] sources, Expression expression)
    {
        if (Unaliased(expression) is not Reference reference)
            return (null, -1, true);
        var (sourceIndex, columnIndex) = FindSourceColumn(sources, reference.ReferencedName);
        if (sourceIndex < 0)
            return (null, -1, false);
        var source = sources[sourceIndex];
        if (source.BrowseBody is { } body)
        {
            if (body.IsSetOperationResult)
                return (null, -1, true);
            // A view's aggregate reads as no expression (probed 2026-10-06
            // against SQL Server 2025), though a derived table's or CTE's does
            // (probed 2026-10-17), as the statement's own does.
            return body is { BrowseFlattened: true, BranchFromSources: { } inner, ProjectionExpressions: { } projections } && columnIndex < projections.Length
                ? Unaliased(projections[columnIndex]) is AggregateExpression ? (null, -1, source.BackingView is null) : BrowseBaseColumn(inner, body.DescribedProjections is { } described && columnIndex < described.Length ? described[columnIndex] : projections[columnIndex])
                : (null, -1, false);
        }
        // A VALUES constructor's or rowset constructor's column is an
        // expression, as is a catalog view's or system function's computed one
        // (probed 2026-10-17 against SQL Server 2025).
        return BrowseHeap(source) is not null ? (source, columnIndex, false)
            : (null, -1, source.ComputedCatalogColumns() is { } computed ? columnIndex < computed.Length && computed[columnIndex] : source.ConstructsRows);
    }

    /// <summary>
    /// A reference, from the level of <paramref name="sources"/>, to column
    /// <paramref name="ordinal"/> of the base table <paramref name="table"/> —
    /// the table's own column, or the column of the body that reaches it which
    /// reads that column, under the base column's name — or null where nothing
    /// passes it up.
    /// </summary>
    private static Expression? BrowseReference(FromSource[] sources, FromSource table, int ordinal)
    {
        var name = BrowseHeap(table)!.Columns[ordinal].Name;
        foreach (var source in sources)
        {
            if (ReferenceEquals(source, table))
                return new Reference(source.Qualifier, name);
            if (source.BrowseBody is { BrowseFlattened: true, BranchFromSources: { } inner, ProjectionExpressions: { } projections })
            {
                for (var i = 0; i < projections.Length && i < source.ColumnNames.Length; i++)
                {
                    if (BrowseBaseColumn(inner, projections[i]) is { Table: { } reached, Ordinal: var o } && ReferenceEquals(reached, table) && o == ordinal)
                        return new NamedExpression(new Reference(source.Qualifier!, source.ColumnNames[i]), name);
                }
            }
        }
        return null;
    }

    /// <summary>
    /// The name a flattened body's hidden column <paramref name="index"/> goes
    /// by in the FROM source over it — one no identifier can spell, so only the
    /// browse statement's own hidden references reach it.
    /// </summary>
    internal static string BrowseHiddenName(int index) => "\u0001browse" + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The browse metadata for a statement whose last <paramref name="hidden"/>
    /// columns are browse mode's own. TABNAME lists the tables the columns
    /// read, hidden ones included, in the order they first read them, so a
    /// table no column reads — a keyless one, or one behind a grouped body or
    /// under a grouped statement — goes unnamed (captured 2026-10-18 against
    /// SQL Server 2025: <c>SELECT b.w, a.v FROM a CROSS JOIN b</c> names
    /// <c>b</c> first while its hidden keys follow FROM order, and
    /// <c>SELECT COUNT(*) FROM t</c> names no table).
    /// </summary>
    private static BrowseInfo BrowseInfoFor(FromSource[] sources, List<Expression> expressions, string[] outputColumnNames, int hidden)
    {
        var reachable = new HashSet<FromSource>(ReferenceEqualityComparer.Instance);
        foreach (var (table, _) in BrowseTables(sources))
            _ = reachable.Add(table);
        var tables = new List<string[]>();
        var tableNumbers = new Dictionary<FromSource, int>(ReferenceEqualityComparer.Instance);

        var columns = new (byte Table, byte Status, string? BaseName)[expressions.Count];
        for (var i = 0; i < expressions.Count; i++)
        {
            var isHidden = i >= expressions.Count - hidden;
            var (table, ordinal, isExpression) = BrowseBaseColumn(sources, expressions[i]);
            if (table is null || !reachable.Contains(table))
            {
                columns[i] = (0, (byte)(isExpression ? 0x04 : 0), null);
                continue;
            }
            if (!tableNumbers.TryGetValue(table, out var tableNumber))
            {
                tables.Add(BrowseName(table));
                tableNumbers[table] = tableNumber = tables.Count;
            }

            var heap = BrowseHeap(table)!;
            var baseName = heap.Columns[ordinal].Name;
            var renamed = !string.Equals(outputColumnNames[i], baseName, StringComparison.Ordinal);
            var status = (Array.IndexOf(BrowseKeyOrdinals(heap), ordinal) >= 0 ? 0x08 : 0)
                | (isHidden ? 0x10 : 0)
                | (renamed ? 0x20 : 0);
            columns[i] = ((byte)tableNumber, (byte)status, renamed ? baseName : null);
        }

        return new BrowseInfo([.. tables], columns);
    }

    // A table or view as TABNAME has it: as the query wrote it, or as the
    // synonym it wrote does (probed 2026-12-30 against SQL Server 2025).
    private static string[] BrowseName(FromSource table)
    {
        if (table.ViaSynonym is { } synonym)
        {
            var parts = new string[synonym.BaseObject.Count];
            for (var i = 0; i < parts.Length; i++)
                parts[i] = synonym.BaseObject[i] ?? string.Empty;
            return parts;
        }
        return (table.WrittenObjectName ?? table.BrowseReturnTable?.Name ?? table.BackingTable?.Name ?? table.BackingView!.Name).Split('.');
    }

    /// <summary>
    /// The browse metadata a cursor's every fetch sends: each column's table
    /// and name and whether it is an expression, the tables in TABNAME being
    /// those the select list reads, in the order it first reads them.
    /// </summary>
    /// <remarks>
    /// A derived table, CTE or <c>APPLY</c> body is read through to the table
    /// or view its column reads, at any depth — an expression, an aggregate
    /// or a set operation's column there an expression — while a view is
    /// named itself, its columns its own and none of them an expression, its
    /// key the base table's key it passes through (captured 2026-10-17
    /// against SQL Server 2025: <c>SELECT * FROM (SELECT k1, v FROM t) q</c>
    /// names <c>t</c>, <c>SELECT x.v FROM t x CROSS JOIN u</c> names no
    /// <c>u</c>, <c>SELECT u.b, t.v …</c> names <c>u</c> first).
    /// </remarks>
    private static BrowseInfo CursorBrowseInfoFor(FromSource[] sources, List<Expression> expressions, string[] outputColumnNames, bool described = false)
    {
        var tables = new List<string[]>();
        var tableNumbers = new Dictionary<FromSource, int>(ReferenceEqualityComparer.Instance);
        var columns = new (byte Table, byte Status, string? BaseName)[expressions.Count];
        for (var i = 0; i < expressions.Count; i++)
        {
            var (table, baseName, key, isExpression) = CursorBaseColumn(sources, expressions[i], described);
            if (table is null || baseName is null)
            {
                columns[i] = (0, (byte)(isExpression ? 0x04 : 0), null);
                continue;
            }
            if (!tableNumbers.TryGetValue(table, out var tableNumber))
            {
                tables.Add(BrowseName(table));
                tableNumbers[table] = tableNumber = tables.Count;
            }
            var renamed = !string.Equals(outputColumnNames[i], baseName, StringComparison.Ordinal);
            columns[i] = ((byte)tableNumber, (byte)((key ? 0x08 : 0) | (renamed ? 0x20 : 0)), renamed ? baseName : null);
        }
        return new BrowseInfo([.. tables], columns);
    }

    /// <summary>
    /// The table or view a cursor's fetch names for <paramref name="expression"/>
    /// (<see cref="CursorBrowseInfoFor"/>), the column's name there and
    /// whether it is the table's cursor key — browse mode's own where the
    /// cursor is only <paramref name="described"/> (probed 2026-12-30 against
    /// SQL Server 2025); or, reading none, whether it is an expression.
    /// </summary>
    private static (FromSource? Table, string? BaseName, bool Key, bool IsExpression) CursorBaseColumn(FromSource[] sources, Expression expression, bool described)
    {
        if (Unaliased(expression) is not Reference reference)
            return (null, null, false, true);
        var (sourceIndex, columnIndex) = FindSourceColumn(sources, reference.ReferencedName);
        if (sourceIndex < 0)
            return (null, null, false, false);
        var source = sources[sourceIndex];
        if (source is { BackingTable: { } heap, IsPlaceholder: false })
            return (source, heap.Columns[columnIndex].Name, Array.IndexOf(described ? BrowseKeyOrdinals(heap) : CursorKeyOrdinals(heap), columnIndex) >= 0, false);
        if (source.BackingView is { } view)
        {
            // Only described, a cursor over a view has no key.
            var key = !described && view is { BaseTable: { } baseTable } && view.BaseColumnOrdinals[columnIndex] is >= 0 and var baseOrdinal
                && Array.IndexOf(CursorKeyOrdinals(baseTable), baseOrdinal) >= 0;
            return (source, source.ColumnNames[columnIndex], key, false);
        }
        if (source is { LateralIsQueryBody: true, LateralPlan: { } body })
        {
            if (body.IsSetOperationResult)
                return (null, null, false, true);
            if (body is { BranchFromSources: { } inner, ProjectionExpressions: { } projections } && columnIndex < projections.Length)
            {
                return Unaliased(projections[columnIndex]) is AggregateExpression
                    ? (null, null, false, true)
                    : CursorBaseColumn(inner, body.DescribedProjections is { } shown && columnIndex < shown.Length ? shown[columnIndex] : projections[columnIndex], described);
            }
        }
        return (null, null, false, false);
    }

    // The key browse mode identifies a table's rows by, then its rowversion
    // column, which a keyless table contributes on its own.
    private static IEnumerable<int> BrowseColumnOrdinals(HeapTable table)
    {
        foreach (var ordinal in BrowseKeyOrdinals(table))
            yield return ordinal;
        for (var c = 0; c < table.Columns.Length; c++)
        {
            if (table.Columns[c].Type == SqlType.RowVersion)
                yield return c;
        }
    }

    // A unique clustered index's key, constraint or not, else the PRIMARY
    // KEY's, else that of the unique, unfiltered index with the lowest
    // index_id, its columns nullable or not and the index disabled or not
    // (probed 2026-12-30 against SQL Server 2025).
    private static int[] BrowseKeyOrdinals(HeapTable table)
    {
        table.SettleIndexIds();
        (int Rank, int[] Ordinals)? best = null;
        foreach (var constraint in table.KeyConstraints)
        {
            Offer(constraint.IsClustered ? -1 : constraint.Kind == KeyConstraintKind.PrimaryKey ? 0 : constraint.IndexId, constraint.FullOrdinals);
        }
        foreach (var index in table.Indexes)
        {
            if (index is { IsUnique: true, Filter: null, IsHypothetical: false })
                Offer(index.IsClustered ? -1 : index.IndexId, index.KeyFullOrdinals);
        }
        return best?.Ordinals ?? [];

        void Offer(int rank, int[] ordinals)
        {
            if (best is not { } held || rank < held.Rank)
                best = (rank, ordinals);
        }
    }

    /// <summary>
    /// The columns a cursor's COLINFO flags as its table's key: a clustered
    /// table's clustering key, unique or not and whatever PRIMARY KEY sits
    /// beside it, else browse mode's key (captured 2026-10-17 against SQL
    /// Server 2025: a nonclustered primary key over a clustered index on
    /// another column flags that column, over a heap the key itself).
    /// </summary>
    private static int[] CursorKeyOrdinals(HeapTable table)
    {
        foreach (var constraint in table.KeyConstraints)
        {
            if (constraint.IsClustered && !constraint.IsDisabled)
                return constraint.FullOrdinals;
        }
        foreach (var index in table.Indexes)
        {
            if (index.IsClustered && !index.IsDisabled)
                return index.KeyFullOrdinals;
        }
        return BrowseKeyOrdinals(table);
    }

    /// <summary>Computes <see cref="LegacyLobTables"/>: a derived table is read through, a view named itself.</summary>
    private static string[]?[]? LegacyLobTablesOf(Expression[] expressions, FromSource[] sources, SqlType[] schema)
    {
        string[]?[]? tables = null;
        for (var i = 0; i < expressions.Length; i++)
        {
            if (schema[i].IsLegacyLob && CursorBaseColumn(sources, expressions[i], described: true).Table is { } table)
                (tables ??= new string[]?[expressions.Length])[i] = table.WrittenObjectName?.Split('.') ?? BrowseName(table);
        }
        return tables;
    }

    private static Expression Unaliased(Expression expression) =>
        expression is NamedExpression named ? named.Inner : expression;

    /// <summary>
    /// The base-table column output column <paramref name="index"/> reads
    /// directly — the table and its column ordinal — or null for a computed
    /// column, one read through anything but a base table, or a shape that
    /// kept no sources.
    /// </summary>
    internal (HeapTable Table, int Ordinal)? ProjectionBaseColumn(int index)
    {
        if (this.BranchFromSources is not { } sources || this.ProjectionExpressions is not { } expressions
            || index >= expressions.Length || Unaliased(expressions[index]) is not Reference reference)
        {
            return null;
        }
        var (sourceIndex, columnIndex) = FindSourceColumn(sources, reference.ReferencedName);
        return sourceIndex >= 0 && sources[sourceIndex] is { BackingTable: { } table, IsPlaceholder: false, LateralPlan: null }
            ? (table, columnIndex)
            : null;
    }

    /// <summary>A selection that yields <paramref name="rows"/>, encoded to
    /// <paramref name="schema"/>, every time it runs.</summary>
    internal static Selection FromRows(SqlType[] schema, string[] columnNames, List<byte[]> rows) =>
        new(schema, columnNames, hasOrderBy: false, hasTopOrOffsetOrFetch: false, (_, _) => rows);
}
