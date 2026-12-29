using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>What a plain SELECT-project-filter plan was built of; null for any other.</summary>
    private ProjectionPushdown? plainShape;

    private ValueLookup? valueLookup;

    /// <summary>
    /// How to ask whether one value is among those this body lists, <c>SELECT
    /// col FROM t [WHERE …]</c> of a column that holds no NULL and leads a key or
    /// index, without listing them; null for any other body.
    /// </summary>
    internal ValueLookup? LookupByValue()
    {
        if (this.valueLookup is { } known)
            return known;
        if (this.plainShape is not { Sources: [{ BackingTable: { } table, LateralPlan: null, HeapPlan: not null, StorageOrdinals: { } ordinals } source], Joins.Length: 0, Expressions.Count: 1 } shape
            || BodyColumnReference(shape.Expressions, 0) is not { } column
            || FindSourceColumn(shape.Sources, column.ReferencedName) is not (0, var index)
            || source.Columns[index] is { Nullable: true } or { Computed: not null, IsPersisted: false }
            || ordinals[index] < 0 || !shape.Excluders.TrueForAll(static excluder => excluder.ParallelSafe))
        {
            return null;
        }
        return this.valueLookup = new ValueLookup(table, ordinals[index], shape.Excluders.Count != 0, NamesIndex(source, out _),
            BuildNarrowedProjection(shape, [BooleanExpression.Equality(column, new Reference(ValueLookup.Sought))], pushdown: null));
    }

    /// <summary>
    /// The plan of a body narrowed to the rows of one value (<see cref="LookupByValue"/>),
    /// which an <c>[NOT] IN (SELECT …)</c> asked of few rows runs for each, as
    /// real's nested loop seeks each, where listing a large table's values once
    /// costs more than the statement does: <c>WHERE id = 77 AND id NOT IN
    /// (SELECT order_id FROM lines)</c>.
    /// </summary>
    internal sealed class ValueLookup(HeapTable table, int ordinal, bool filters, bool namesIndex, Selection plan)
    {
        /// <summary>What the plan's <c>WHERE</c> calls the value, a name no column can have.</summary>
        public static readonly MultiPartName Sought = new("\0sought");

        /// <summary>The most rows a body lists sooner than it is asked of twice.</summary>
        private const int FewRows = 256;

        /// <summary>How many of the body's rows are listed in about the time one lookup takes, thinly counted.</summary>
        private const int RowsPerLookup = 64;

        /// <summary>
        /// Whether <paramref name="value"/> is among the body's, or null where
        /// they are to be listed: the table is small, the site has asked of
        /// enough rows, or no index is sorted as the comparison goes.
        /// </summary>
        public bool? Contains(RuntimeContext runtime, SqlValue value)
        {
            var rows = table.Heap.RowCount;
            var column = table.StoredColumns[ordinal].Type;
            if (rows <= FewRows || namesIndex || !LeadsSomeKeyOrIndex(table, ordinal)
                || !TryPromoteComparableKeyTypes(column, value.Type, out var common) || !SqlType.KeepsKeyOrder(column, common))
            {
                return null;
            }
            var memo = runtime.Batch.CurrentStatement.SubqueryResults ??= new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
            if (!memo.TryGetValue(this, out var site))
                memo[this] = site = new Site();
            return ++((Site)site).Asked > Math.Max(SemiJoinProbe.PerRowEvaluationsBeforeBuild, rows / RowsPerLookup)
                ? null
                : plan.HasAnyRow(runtime.Batch, name => name.Equals(Sought) ? value : runtime.ResolveColumn(name));
        }

        /// <summary>Whether the body lists more than <paramref name="cap"/> values, as far as an index tells.</summary>
        public bool ListsMoreThan(int cap) =>
            !filters && table.Heap.RowCount > cap && LeadsSomeKeyOrIndex(table, ordinal)
            && HeapSeekCache.For(table.Heap).KeyLockAnchors(
                table.Heap, table.StoredColumns, table.Heap, [ordinal], [table.StoredColumns[ordinal].Type], lower: null, lowerInclusive: true, upper: null, upperInclusive: true, cap) is null;

        /// <summary>Whether few rows are asked of the body sooner than it is listed.</summary>
        public bool IsLarge => table.Heap.RowCount > FewRows && !namesIndex && LeadsSomeKeyOrIndex(table, ordinal);

        private sealed class Site
        {
            public int Asked;
        }
    }
}
