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
    /// col FROM t [WHERE …]</c>, without listing them; null for any other body.
    /// </summary>
    internal ValueLookup? LookupByValue()
    {
        if (this.valueLookup is { } known)
            return known;
        if (this.plainShape is not { Sources: [{ BackingTable: { } table, LateralPlan: null, HeapPlan: { } locks, StorageOrdinals: { } ordinals } source], Joins.Length: 0, Expressions.Count: 1 } shape
            || BodyColumnReference(shape.Expressions, 0) is not { } column
            || FindSourceColumn(shape.Sources, column.ReferencedName) is not (0, var index)
            || source.Columns[index] is { Computed: not null, IsPersisted: false }
            || ordinals[index] < 0 || !shape.Excluders.TrueForAll(static excluder => excluder.ParallelSafe))
        {
            return null;
        }
        var nullable = source.Columns[index].Nullable && !shape.Excluders.Exists(excluder =>
            excluder.RejectsNull((operand, _) => operand is Reference read && FindSourceColumn(shape.Sources, read.ReferencedName) == (0, index), negate: false));
        return this.valueLookup = new ValueLookup(
            table, ordinals[index], shape.Excluders.Count != 0, NamesIndex(source, out _), locks,
            ConjunctsOf(shape.Excluders).FindAll(conjunct => ReadsOnlyLocalColumns(conjunct, shape.Sources)) is var own && own.Exists(static conjunct => conjunct.MayRaise)
                ? BuildNarrowedProjection(shape.WithoutFilter(), own, pushdown: null) : null,
            BuildNarrowedProjection(shape, [BooleanExpression.Equality(column, new Reference(ValueLookup.Sought))], pushdown: null),
            nullable ? BuildNarrowedProjection(shape.WithoutFilter(), [new BooleanExpression.IsNullExpression(column, negated: false)], pushdown: null) : null);
    }

    /// <summary>
    /// The plan of a body narrowed to the rows of one value (<see cref="LookupByValue"/>),
    /// which an <c>[NOT] IN (SELECT …)</c> runs for a row where that costs less
    /// than listing the body's values: asked of few rows, as real's nested loop
    /// seeks each (<c>WHERE id = 77 AND id NOT IN (SELECT order_id FROM lines)</c>),
    /// or listing them anew for nearly every row, as a body does that reads it
    /// other than by an equality (<c>WHERE v IN (SELECT u.v FROM u WHERE u.id &lt; t.id)</c>),
    /// which real joins by the value.
    /// </summary>
    internal sealed class ValueLookup(HeapTable table, int ordinal, bool filters, bool namesIndex, DataLockPlan locks, Selection? ownFilter, Selection plan, Selection? nulls)
    {
        /// <summary>What the plan's <c>WHERE</c> calls the value, a name no column can have.</summary>
        public static readonly MultiPartName Sought = new("\0sought");

        /// <summary>The most rows a body lists sooner than it is asked of twice.</summary>
        private const int FewRows = 256;

        /// <summary>How many of the body's rows are listed in about the time one lookup takes, thinly counted.</summary>
        private const int RowsPerLookup = 64;

        /// <summary>
        /// Whether <paramref name="value"/> is among those the body lists for
        /// this row, or null where they are to be listed: listing them for
        /// <paramref name="site"/> costs less, the comparison isn't one an index
        /// or a hash makes, or the body may list a NULL, which leaves a value it
        /// lacks UNKNOWN, and <paramref name="nullsMatter"/>. So they are too
        /// where the read keeps its locks and a NULL matters, none of which it
        /// would then hold a range over.
        /// </summary>
        public bool? Contains(RuntimeContext runtime, SqlValue value, object site, bool nullsMatter)
        {
            var column = table.StoredColumns[ordinal].Type;
            var keepsLocks = runtime.Batch.PlanForRead(table, locks) is { RowTxScoped: true } or { SerializableRangeMode: not null } or { SkipBlockedRows: true };
            if (!(UncorrelatedSubqueryCache.HasRun(runtime.Batch, site) is null
                    ? !(keepsLocks && nullsMatter && nulls is not null) && this.AsksFew(runtime, column, value)
                    : !keepsLocks && UncorrelatedSubqueryCache.ListsAnew(runtime.Batch, site, table.Heap.RowCount) && TryPromoteComparableKeyTypes(column, value.Type, out _)
                        && !this.OwnFilterFails(runtime)))
            {
                return null;
            }
            return plan.HasAnyRow(runtime.Batch, name => name.Equals(Sought) ? value : runtime.ResolveColumn(name)) ? true
                : nullsMatter && nulls is not null && this.HoldsNull(runtime) ? null : false;
        }

        // Whether the site has been asked of few rows, of a table of many whose
        // index is sorted as the comparison goes.
        private bool AsksFew(RuntimeContext runtime, SqlType column, SqlValue value)
        {
            var rows = table.Heap.RowCount;
            return rows > FewRows && !namesIndex && LeadsSomeKeyOrIndex(table, ordinal)
                && TryPromoteComparableKeyTypes(column, value.Type, out var common) && SqlType.KeepsKeyOrder(column, common)
                && ++this.SiteOf(runtime).Asked <= Math.Max(SemiJoinProbe.PerRowEvaluationsBeforeBuild, rows / RowsPerLookup);
        }

        // Whether the column holds a NULL in any row, which the body's own filter
        // may yet drop: listing its values tells.
        private bool HoldsNull(RuntimeContext runtime) =>
            this.SiteOf(runtime).HoldsNull ??= nulls!.HasAnyRow(runtime.Batch, runtime.ResolveColumn);

        /// <summary>
        /// Whether what the filter asks of the table alone fails for some row of
        /// it, which listing the body meets, as real does where it filters the
        /// table to join it, and a lookup would pass over.
        /// </summary>
        public bool OwnFilterFails(RuntimeContext runtime)
        {
            if (ownFilter is null)
                return false;
            var site = this.SiteOf(runtime);
            if (site.OwnFilterFails is { } known)
                return known;
            try
            {
                foreach (var _ in ownFilter.Execute(runtime.Batch, runtime.ResolveColumn).RowBytes)
                {
                }
                site.OwnFilterFails = false;
            }
            catch (SimulatedSqlException failure) when (failure.MayBeAskedAgain)
            {
                site.OwnFilterFails = true;
            }
            return site.OwnFilterFails.Value;
        }

        private Site SiteOf(RuntimeContext runtime)
        {
            var memo = runtime.Batch.CurrentStatement.SubqueryResults ??= new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
            if (!memo.TryGetValue(this, out var site))
                memo[this] = site = new Site();
            return (Site)site;
        }

        /// <summary>Whether the body lists more than <paramref name="cap"/> values, as far as an index tells.</summary>
        public bool ListsMoreThan(int cap) =>
            !filters && nulls is null && table.Heap.RowCount > cap && LeadsSomeKeyOrIndex(table, ordinal)
            && HeapSeekCache.For(table.Heap).KeyLockAnchors(
                table.Heap, table.StoredColumns, table.Heap, [ordinal], [table.StoredColumns[ordinal].Type], lower: null, lowerInclusive: true, upper: null, upperInclusive: true, cap) is null;

        /// <summary>Whether few rows are asked of the body sooner than it is listed.</summary>
        public bool IsLarge => table.Heap.RowCount > FewRows && !namesIndex && LeadsSomeKeyOrIndex(table, ordinal);

        private sealed class Site
        {
            public int Asked;
            public bool? HoldsNull, OwnFilterFails;
        }
    }
}
