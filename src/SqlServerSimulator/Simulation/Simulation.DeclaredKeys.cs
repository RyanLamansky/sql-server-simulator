using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// The refusals of a table declaration's keys, inline indexes and foreign key
// lists that the declaration alone decides. Real raises them compiling the
// batch — nothing ahead of the statement runs, an untaken branch refuses, and
// a name already taken is never looked at — for a table, a temporary table, a
// table variable, a table type and a function's return table alike (probed
// 2026-12-30 against SQL Server 2025).
partial class Simulation
{
    /// <summary>
    /// Refuses keys and inline indexes no table could have: two clustered ones
    /// (Msg 8112), a name written twice (Msg 8168), a column listed twice (Msg
    /// 1909), missing (Msg 1911, or Msg 207 in a filter) or of a type no key
    /// takes (Msg 1919), and what <see cref="RejectUnusableKeys"/> does.
    /// </summary>
    private static void RejectUnusableKeysAndIndexes(
        Collation names,
        string tableName,
        string writtenTableName,
        HeapColumn[] columns,
        List<(KeyConstraintKind Kind, string? Name, int[] FullOrdinals, bool? Clustered, IndexOptions Options, bool[] Descending)> pendingKeys,
        List<PendingInlineIndex> pendingIndexes)
    {
        if (pendingKeys.Count == 0 && pendingIndexes.Count == 0)
            return;
        if (pendingIndexes.FindAll(static index => index.IsClustered).Count is > 0 and var clustered
            && (clustered > 1 || pendingKeys.Exists(static key => key.Clustered == true)))
        {
            throw SimulatedSqlException.MultipleClusteredConstraints(tableName);
        }

        RejectUnusableKeys(tableName, writtenTableName, columns, pendingKeys);

        for (var i = 0; i < pendingIndexes.Count; i++)
        {
            var pending = pendingIndexes[i];
            if (pendingIndexes.FindIndex(index => names.Equals(index.Name, pending.Name)) < i
                || pendingKeys.Exists(key => key.Name is { } keyName && names.Equals(keyName, pending.Name)))
            {
                throw SimulatedSqlException.DuplicateNameInStatement(pending.Name, state: 1);
            }

            string[] keyed = [.. pending.Columns.Select(static column => column.ColumnName)];
            RejectDuplicateIndexColumns(names, keyed, pending.IncludeColumnNames, inline: true);
            foreach (var name in keyed)
            {
                // A graph table's pseudo-column resolves against the table.
                if (name.StartsWith('$'))
                    continue;
                if (Array.Find(columns, column => names.Equals(column.Name, name)) is not { } column)
                    throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.IndexColumnMissing(name));
                if (IsTypeNoKeyTakes(column))
                    throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.KeyColumnInvalidType(column.Name, writtenTableName));
            }
            pending.Filter?.VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
            {
                if (!Array.Exists(columns, column => names.Equals(column.Name, name.Leaf)))
                    throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.InvalidColumnName(name));
            }));
        }
    }

    /// <summary>
    /// Refuses a declaration's PRIMARY KEY and UNIQUE constraints for more
    /// than one primary key (Msg 8110) or clustered key (Msg 8112), a key of
    /// too many columns (Msg 1904) or of one twice (Msg 1909), a primary key
    /// over a nullable computed column that isn't persisted (Msg 1711) or any
    /// other nullable one (Msg 8111), and a type no key takes (Msg 1919), a sparse column's
    /// at state 2 in a UNIQUE constraint; a primary key over one is refused as
    /// the statement runs.
    /// </summary>
    private static void RejectUnusableKeys(
        string tableName,
        string writtenTableName,
        IReadOnlyList<HeapColumn> columns,
        IReadOnlyList<(KeyConstraintKind Kind, string? Name, int[] FullOrdinals, bool? Clustered, IndexOptions Options, bool[] Descending)> pendingKeys)
    {
        var primaryKeyCount = 0;
        var clusteredCount = 0;
        for (var c = 0; c < pendingKeys.Count; c++)
        {
            var (kind, _, ordinals, _, _, _) = pendingKeys[c];
            if (kind == KeyConstraintKind.PrimaryKey && ++primaryKeyCount > 1)
                throw SimulatedSqlException.MultiplePrimaryKey(tableName);

            // A single declaration may carry at most one CLUSTERED key. Real
            // gives this its own Msg 8112 rather than the Msg 1902 the CREATE
            // INDEX / ALTER ADD CONSTRAINT paths raise — 1902 names the
            // pre-existing clustered index, which doesn't exist yet when both
            // constraints arrive in the same statement. Ordered after the
            // primary-key count check, which outranks it (probe-confirmed: two
            // PKs, both clustered by default, report Msg 8110).
            if (IsClusteredKey(pendingKeys, c) && ++clusteredCount > 1)
                throw SimulatedSqlException.MultipleClusteredConstraints(tableName);

            // A key of more than 32 columns names an empty index (probed
            // 2026-10-05 against SQL Server 2025).
            if (ordinals.Length > MaxIndexKeyColumns)
                throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.TooManyIndexKeyColumns("", writtenTableName, ordinals.Length));

            for (var i = 0; i < ordinals.Length; i++)
            {
                var column = columns[ordinals[i]];
                if (ordinals.AsSpan(0, i).Contains(ordinals[i]))
                    throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.DuplicateIndexColumn(column.Name, state: 1));
                // A PRIMARY KEY takes a computed column that isn't persisted
                // only where its expression can't be NULL (probed 2026-12-30
                // against SQL Server 2025); UNIQUE takes any. The determinism
                // and precision CREATE INDEX asks for are the run's to check.
                if (column is { Computed: not null, IsPersisted: false, Nullable: true } && kind == KeyConstraintKind.PrimaryKey)
                    throw SimulatedSqlException.ComputedColumnPkRequiresPersisted(column.Name, tableName);
                if (IsTypeNoKeyTakes(column))
                    throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.KeyColumnInvalidType(column.Name, tableName));
                if (kind == KeyConstraintKind.PrimaryKey && column.Nullable)
                    throw SimulatedSqlException.PrimaryKeyOnNullableColumn(tableName);
                if (kind == KeyConstraintKind.Unique && column.IsSparse)
                    throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.KeyColumnInvalidType(column.Name, tableName, state: 2));
            }
        }
    }

    /// <summary>
    /// Whether a computed column's expression can be NULL — real derives it by
    /// the rules that give a projection its COLMETADATA flag, so
    /// <c>CONCAT(a, b)</c> and <c>ISNULL(b, 0)</c> can't while <c>a + b</c> and
    /// <c>LEN(a)</c> can (probe-confirmed cell for cell). A history table's
    /// matching column has to agree, and a primary key over one asks.
    /// </summary>
    private static bool ComputedColumnIsNullable(ParserContext context, List<HeapColumn?> heapColumns, Expression expression, Func<MultiPartName, SqlType> resolveType) =>
        expression.ResultIsNullable(new NullabilityContext(
            context.Batch,
            reference => heapColumns.Find(column => column is not null && context.DeclaredNames.Equals(column.Name, reference.Leaf)) is not { Nullable: false },
            resolveType));

    /// <summary>
    /// Refuses a column's own CHECK that reads another column (Msg 8141),
    /// however deep the reference sits; a table-level one may read any (probed
    /// against SQL Server 2025, an added column's 2026-12-30).
    /// </summary>
    private static void RejectInlineChecksOfOtherColumns(
        Collation names,
        string tableName,
        List<(string? Name, BooleanExpression Predicate, string? InlineColumn, string Definition, bool NotForReplication)> pendingChecks)
    {
        foreach (var pending in pendingChecks)
        {
            if (pending.InlineColumn is not { } owningColumn)
                continue;
            pending.Predicate.VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
            {
                if (!names.Equals(name.Leaf, owningColumn))
                    throw SimulatedSqlException.InlineCheckReferencesAnotherColumn(owningColumn, tableName);
            }));
        }
    }

    /// <summary>
    /// Whether a key or an inline index's key over <paramref name="column"/>
    /// is Msg 1919 for its type; a computed column's MAX type rides on its
    /// type alone.
    /// </summary>
    private static bool IsTypeNoKeyTakes(HeapColumn column) => column.IsLob || column.Type
        is XmlSqlType or SpatialSqlType or VectorSqlType or JsonSqlType or ClrUdtSqlType { Udt.IsByteOrdered: false }
        or VarcharSqlType { length: SqlType.MaxLengthSentinel } or NVarcharSqlType { length: SqlType.MaxLengthSentinel } or VarbinarySqlType { length: SqlType.MaxLengthSentinel };

    /// <summary>
    /// Refuses a FOREIGN KEY naming a column twice on either side (Msg 8136)
    /// or as many referencing columns as not referenced ones (Msg 8139), each
    /// column counted once.
    /// </summary>
    private static void RejectUnusableForeignKeyLists(Collation names, string tableName, List<string> childColumns, List<string> referencedColumns)
    {
        var children = Distinct(childColumns);
        var referenced = Distinct(referencedColumns);
        var mismatched = referenced > 0 && children != referenced;
        if (children != childColumns.Count || referenced != referencedColumns.Count)
            throw SimulatedSqlException.ForeignKeyDuplicateColumns(tableName, mismatched);
        if (mismatched)
            throw SimulatedSqlException.ForeignKeyColumnCountMismatch(tableName);

        int Distinct(List<string> columns)
        {
            var count = 0;
            for (var i = 0; i < columns.Count; i++)
            {
                if (columns.FindIndex(earlier => names.Equals(earlier, columns[i])) == i)
                    count++;
            }
            return count;
        }
    }
}
