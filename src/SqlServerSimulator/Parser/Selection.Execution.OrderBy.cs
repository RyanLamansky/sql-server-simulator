using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Per-row ORDER BY key computation and lexicographic key comparison. Shared
/// by the buffered, windowed, and top-level set-op ORDER BY paths.
/// </summary>
internal sealed partial class Selection
{
    /// <summary>
    /// Whether a term names the same column a projection or grouping key
    /// reads. The leaf must match, and two qualifiers must agree when both
    /// sides carry one — either side written unqualified matches on the leaf,
    /// since an unqualified reference that resolves at all is unambiguous.
    /// Shared with the grouped-projection resolver, where matching on the leaf
    /// alone made `p.name` bind to a `b.name` grouping key across a join.
    /// A name <c>*</c> expanded to (<see cref="MultiPartName.Exact"/>) is
    /// compared as the written one is, <c>GROUP BY ROLLUP (AA)</c> grouping
    /// the column <c>Aa</c>.
    /// </summary>
    internal static bool SourceReferenceMatches(MultiPartName source, MultiPartName term)
    {
        if (term.IsExact)
            (source, term) = (term, source);
        return term.LeafIs(source.Leaf)
            && (term.ImmediateQualifier is null
                || source.ImmediateQualifier is null
                || term.QualifierIs(source.ImmediateQualifier));
    }

    /// <summary>
    /// Makes each term written as a string the ordinal of the output column it
    /// names: <c>SELECT v AS 'Total' … ORDER BY 'Total' DESC</c> sorts by the
    /// column, a column a <c>*</c> gives and one without an alias too, under
    /// the database's collation. A name none has is Msg 408, as any constant
    /// is, and one two share Msg 209 (probed 2026-12-31 against SQL Server
    /// 2025).
    /// </summary>
    private static void SettleNamedOrderTerms(BatchContext batch, List<OrderBySpec> orderBy, IReadOnlyList<string> outputColumnNames)
    {
        for (var i = 0; i < orderBy.Count; i++)
        {
            if (orderBy[i].OutputName is not { } name)
                continue;
            var names = batch.CurrentDatabase.Collation;
            // Spaces at either's end are nothing under a binary collation too.
            name = name.TrimEnd(' ');
            var ordinal = 0;
            for (var c = 0; c < outputColumnNames.Count; c++)
            {
                if (string.IsNullOrEmpty(outputColumnNames[c]) || !names.Equals(outputColumnNames[c].TrimEnd(' '), name))
                    continue;
                if (ordinal != 0)
                    throw SimulatedSqlException.AmbiguousColumnName(outputColumnNames[c]);
                ordinal = c + 1;
            }
            orderBy[i] = ordinal != 0 ? OrderBySpec.FromOrdinal(ordinal, orderBy[i].Descending) : throw SimulatedSqlException.ConstantExpressionInOrderBy(i + 1);
        }
    }

    /// <summary>
    /// Settles a query's <c>ORDER BY</c> against its select list: refuses a
    /// term repeating another (<see cref="RefuseRepeatedOrderTerms"/>) and,
    /// for a statement's own query (<paramref name="statement"/>), answers
    /// the ORDER token's column list (<see cref="OrderTokenColumns"/>); null
    /// for any other query. Each term is placed once for both.
    /// </summary>
    internal static ushort[]? SettleOrderTerms(FromSource[] sources, List<OrderBySpec> orderBy, IReadOnlyList<Expression> projections, string[] outputColumnNames, bool statement)
    {
        if (orderBy.Count < (statement ? 1 : 2))
            return null;
        var columns = new int[orderBy.Count];
        ShapeKey?[]? projectionKeys = null;
        for (var i = 0; i < columns.Length; i++)
            columns[i] = OrderTermColumn(sources, orderBy[i], projections, outputColumnNames, ref projectionKeys);
        RefuseRepeatedOrderTerms(sources, orderBy, projections, columns);
        return statement ? OrderTokenColumns(orderBy, projections, columns) : null;
    }

    /// <summary>
    /// The ORDER token's column list for a statement's <c>ORDER BY</c>, as
    /// real sends it (probed 2026-10-17 against SQL Server 2025): one entry per
    /// term in written order — the select-list position an ordinal names, an
    /// unqualified name names as an output column's name, or the first
    /// projection whose expression has the term's shape (<c>b + 1</c> matches
    /// <c>b + 1</c> but not <c>1 + b</c>, a column matches through any alias),
    /// and 0 for a term the select list doesn't hold — leaving out a term
    /// that is a constant, written or reached through its column's alias or
    /// ordinal, so a list of constants sends no token at all. A variable,
    /// <c>GETDATE()</c> or a subquery is no constant. <paramref name="columns"/>
    /// holds each term's position.
    /// </summary>
    private static ushort[]? OrderTokenColumns(List<OrderBySpec> orderBy, IReadOnlyList<Expression> projections, int[] columns)
    {
        List<ushort>? tokenColumns = null;
        for (var i = 0; i < columns.Length; i++)
        {
            var column = columns[i];
            var sorted = column == 0 ? orderBy[i].Expr : column <= projections.Count ? projections[column - 1] : null;
            if (sorted is Expressions.NamedExpression named)
                sorted = named.Inner;
            if (sorted is { IsWrittenConstant: true })
                continue;
            (tokenColumns ??= []).Add((ushort)column);
        }
        return tokenColumns?.ToArray();
    }

    /// <summary>
    /// The select-list position <see cref="OrderTokenColumns"/> reports for
    /// one term. <paramref name="projectionKeys"/> keeps each projection's
    /// <see cref="GroupingKey"/> once built, for the query's other terms.
    /// </summary>
    private static int OrderTermColumn(FromSource[] sources, OrderBySpec term, IReadOnlyList<Expression> projections, string[] outputColumnNames, ref ShapeKey?[]? projectionKeys)
    {
        if (term.IsOrdinal)
            return term.Ordinal >= 1 && term.Ordinal <= outputColumnNames.Length ? term.Ordinal : 0;
        var written = term.Expr!;
        while (written is Expressions.Parenthesized parenthesized)
            written = parenthesized.Wrapped;
        if (term.MayNameAlias && written is Expressions.Reference { ReferencedName: { ImmediateQualifier: null } name })
        {
            var named = Array.FindIndex(outputColumnNames, output => name.LeafIs(output));
            if (named >= 0)
                return named + 1;
        }
        var sorted = WithoutNoOpCollate(sources, written);
        // A column's key is the column its name binds to, so it matches only a
        // projection that is a column binding to the same one.
        if (sorted is Expressions.Reference column)
        {
            var bound = TryResolveSourceColumn(sources, column.ReferencedName);
            for (var i = 0; i < projections.Count; i++)
            {
                if (Unwrapped(projections[i]) is Expressions.Reference candidate && SameGroupingColumn(sources, column.ReferencedName, bound, candidate.ReferencedName))
                    return i + 1;
            }
            return 0;
        }
        var key = GroupingKey(sources, sorted);
        projectionKeys ??= new ShapeKey?[projections.Count];
        for (var i = 0; i < projections.Count; i++)
        {
            if (key.Equals(projectionKeys[i] ??= GroupingKey(sources, Unwrapped(projections[i]))))
                return i + 1;
        }
        return 0;

        static Expression Unwrapped(Expression projection)
        {
            if (projection is Expressions.NamedExpression alias)
                projection = alias.Inner;
            while (projection is Expressions.Parenthesized wrapped)
                projection = wrapped.Wrapped;
            return projection;
        }
    }

    /// <summary>
    /// Whether two column names have one <see cref="GroupingKey"/>, the first's
    /// binding already resolved as <paramref name="leftBound"/>: both bind to
    /// the same column, or, binding to none, are spelled alike but for case.
    /// </summary>
    private static bool SameGroupingColumn(FromSource[] sources, MultiPartName left, (int Source, int Column)? leftBound, MultiPartName right) =>
        TryResolveSourceColumn(sources, right) is { } rightBound
            ? leftBound == rightBound
            : leftBound is null && string.Equals(left.ToString(), right.ToString(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <paramref name="term"/> without a <c>COLLATE</c> naming the collation
    /// its column already has — <c>database_default</c> over a column of the
    /// database's collation, or that collation by name — which real reads as
    /// the column itself, matching its select-list item and repeating it
    /// (probed 2026-10-17 against SQL Server 2025); any other term unchanged.
    /// </summary>
    private static Expression WithoutNoOpCollate(FromSource[] sources, Expression term)
    {
        if (term is not Expressions.CollateExpression collate)
            return term;
        var inner = collate.Inner;
        while (inner is Expressions.Parenthesized parenthesized)
            inner = parenthesized.Wrapped;
        return inner is Expressions.Reference reference
            && TryResolveSourceColumn(sources, reference.ReferencedName) is { } at
            && sources[at.Source].Columns[at.Column].Type.Collation is { } own
            && string.Equals(own.Name, collate.ResolvedCollation.Name, StringComparison.OrdinalIgnoreCase)
                ? inner
                : term;
    }

    /// <summary>
    /// Refuses an <c>ORDER BY</c> naming one column twice — Msg 169, at any
    /// query level, a set operation's included — comparing terms as
    /// <see cref="OrderTokenColumns"/> places them: two are one when they
    /// reach the same select-list item, by ordinal, output name or shape, or,
    /// reaching none, have one shape; direction, qualification, case,
    /// parentheses and a no-op <c>COLLATE</c> aside, and a nondeterministic
    /// call like any other. A constant and a term holding a subquery never
    /// repeat, nor do two items projecting the same column
    /// (<c>SELECT a, a b … ORDER BY 1, 2</c>) (probed 2026-10-17 against SQL
    /// Server 2025). <paramref name="columns"/> holds each term's position.
    /// </summary>
    private static void RefuseRepeatedOrderTerms(FromSource[] sources, List<OrderBySpec> orderBy, IReadOnlyList<Expression> projections, int[] columns)
    {
        if (orderBy.Count < 2)
            return;
        var seen = new HashSet<object>();
        for (var i = 0; i < columns.Length; i++)
        {
            var column = columns[i];
            var sorted = column == 0 ? orderBy[i].Expr : column <= projections.Count ? projections[column - 1] : null;
            if (sorted is Expressions.NamedExpression named)
                sorted = named.Inner;
            if (sorted is null || sorted.IsWrittenConstant || (column == 0 && HoldsSubquery(sorted)))
                continue;
            if (!seen.Add(column > 0 ? column : GroupingKey(sources, WithoutNoOpCollate(sources, Unparenthesized(sorted)))))
                throw SimulatedSqlException.OrderByColumnRepeated();
        }

        static Expression Unparenthesized(Expression expression)
        {
            while (expression is Expressions.Parenthesized parenthesized)
                expression = parenthesized.Wrapped;
            return expression;
        }
    }

    private static bool HoldsSubquery(Expression expression)
    {
        var holds = false;
        expression.Walk((node, _) =>
        {
            holds |= node is Expressions.ScalarSubqueryExpression;
            return !holds;
        });
        return holds;
    }

    /// <summary>
    /// The column each projection reads, or null where it isn't a plain column
    /// reference. An alias wrapper is unwrapped first, so <c>c.name AS Col5</c>
    /// reports <c>c.name</c>.
    /// </summary>
    internal static MultiPartName?[]? ProjectionSourceReferences(IReadOnlyList<Expression> projections)
    {
        MultiPartName?[]? sources = null;
        for (var i = 0; i < projections.Count; i++)
        {
            var expression = projections[i] is Expressions.NamedExpression named ? named.Inner : projections[i];
            if (expression is not Expressions.Reference reference)
                continue;
            sources ??= new MultiPartName?[projections.Count];
            sources[i] = reference.ReferencedName;
        }

        return sources;
    }

    /// <summary>
    /// Evaluates each ORDER BY item against the current row. Ordinal items
    /// index directly into the projected row. Expression items resolve column
    /// references through an output-first resolver; without DISTINCT, names
    /// not in the output fall back to source columns (matching SQL Server's
    /// rule that ORDER BY can reference non-selected source columns). With
    /// DISTINCT, source fallback would be ambiguous post-dedup so a missing
    /// output match raises Msg 145.
    /// </summary>
    private static SqlValue[] ComputeOrderKeys(
        List<OrderBySpec> orderBy,
        SqlValue[] projected,
        string[] outputColumnNames,
        MultiPartName?[]? projectionSources,
        bool distinct,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolveSource)
    {
        var keys = new SqlValue[orderBy.Count];
        for (var i = 0; i < orderBy.Count; i++)
        {
            var spec = orderBy[i];
            if (spec.IsOrdinal)
            {
                keys[i] = projected[spec.Ordinal - 1];
                continue;
            }

            keys[i] = spec.Expr!.Run(new RuntimeContext(name =>
            {
                // A *qualified* term names a source column, never an output
                // alias: real orders `SELECT val AS id FROM ob t ORDER BY t.id`
                // by t's id column even though an output alias `id` exists
                // (probe-confirmed). Only an unqualified term matches the
                // select list, so the alias scan is skipped when a qualifier
                // is present — matching on the leaf alone silently sorted by
                // the wrong column whenever a join brought a same-named
                // column into scope (`ORDER BY child.id` binding to the
                // projected `parent.id`). That holds under DISTINCT too: a
                // qualified term there has to match a projected *source*
                // reference (the check below) or it isn't in the select list at
                // all, which is Msg 145 — leaf-matching it against the output
                // names accepted `SELECT DISTINCT val AS id … ORDER BY t.id`,
                // which real rejects (probe-confirmed 2026-07-31).
                if (name.ImmediateQualifier is null && spec.MayNameAlias)
                {
                    for (var j = 0; j < outputColumnNames.Length; j++)
                    {
                        if (name.LeafIs(outputColumnNames[j]))
                            return projected[j];
                    }
                }

                // Under DISTINCT the term must appear in the select list, but
                // it may name the *source* column behind a projected one
                // rather than its output alias: `SELECT DISTINCT c.name AS Col5
                // … ORDER BY c.name` is legal on real, and an ORM aliasing
                // every output positionally leaves no other spelling.
                if (distinct && projectionSources is not null)
                {
                    for (var j = 0; j < projectionSources.Length; j++)
                    {
                        if (projectionSources[j] is { } source && SourceReferenceMatches(source, name))
                            return projected[j];
                    }
                }

                return distinct
                    ? throw SimulatedSqlException.OrderByItemNotInSelectListWithDistinct()
                    : resolveSource(name);
            }, batch));
        }
        return keys;
    }

    /// <summary>
    /// The projected column an <em>unqualified</em> top-level ORDER BY term
    /// names by its output alias, or -1. A qualified term never matches here:
    /// real binds <c>alias.col</c> to the source column, so
    /// <c>SELECT c.extra AS id, c.id AS other … UNION … ORDER BY c.id</c> sorts
    /// by <c>other</c> even though an output alias <c>id</c> exists
    /// (probe-confirmed).
    /// </summary>
    private static int OutputNameOrdinalOf(MultiPartName name, string[] columnNames)
    {
        if (name.ImmediateQualifier is null)
        {
            for (var j = 0; j < columnNames.Length; j++)
            {
                if (name.LeafIs(columnNames[j]))
                    return j;
            }
        }

        return -1;
    }

    /// <summary>
    /// The projected column whose own *source* reference a top-level ORDER BY
    /// term names, or -1. <c>SELECT num AS Col2 … UNION … ORDER BY num</c>
    /// sorts by Col2 on real (probe-confirmed) — the spelling an ORM is left
    /// with when it aliases every output positionally.
    /// </summary>
    private static int ProjectionSourceOrdinalOf(MultiPartName name, MultiPartName?[]? projectionSources)
    {
        if (projectionSources is not null)
        {
            for (var j = 0; j < projectionSources.Length; j++)
            {
                if (projectionSources[j] is { } source && SourceReferenceMatches(source, name))
                    return j;
            }
        }

        return -1;
    }

    /// <summary>
    /// Computes ORDER BY keys for the top-level (post-set-op) sort directly off
    /// an encoded <c>byte[]</c> row, decoding only the columns an ORDER BY item
    /// references rather than the whole tuple. References resolve against the
    /// inner plan's projected columns / ordinals only — there are no source
    /// columns in the combined stream to fall back to, which is why
    /// <see cref="ValidateSetOpOrderByTerms"/> has already rejected every term
    /// that isn't one of them (Msg 104 / 207 / 4104 / 108 at parse, the way
    /// real binds it). <paramref name="columns"/> is the schema's cached
    /// <see cref="HeapColumn"/>[] so each per-column decode hits the RowLayout
    /// geometry cache.
    /// </summary>
    private static SqlValue[] ComputeTopLevelOrderKeys(
        List<OrderBySpec> orderBy,
        string[] columnNames,
        HeapColumn[] columns,
        MultiPartName?[]? projectionSources,
        byte[] rowBytes,
        BatchContext batch)
    {
        // Only a *bare* reference may resolve through the projection-source
        // fallback: real accepts `… UNION … ORDER BY num` (num behind a
        // projected column) but rejects any expression over such a name.
        // The parse-time validation enforces that for a validated plan; the
        // gate also holds the line for the shapes it declines to judge (a
        // branch whose FROM sources weren't captured, or a skip-mode
        // placeholder source).
        var termIsBareReference = false;
        SqlValue ResolveByOutputName(MultiPartName name)
        {
            var ordinal = OutputNameOrdinalOf(name, columnNames);
            if (ordinal < 0 && termIsBareReference)
                ordinal = ProjectionSourceOrdinalOf(name, projectionSources);
            return ordinal >= 0
                ? RowDecoder.DecodeColumn(columns, rowBytes, ordinal)
                : throw SimulatedSqlException.InvalidColumnName(name);
        }

        var keys = new SqlValue[orderBy.Count];
        for (var i = 0; i < orderBy.Count; i++)
        {
            var spec = orderBy[i];
            termIsBareReference = spec.Expr is Expressions.Reference;
            keys[i] = spec.IsOrdinal
                ? RowDecoder.DecodeColumn(columns, rowBytes, spec.Ordinal - 1)
                : spec.Expr!.Run(new RuntimeContext(ResolveByOutputName, batch));
        }
        return keys;
    }

    /// <summary>
    /// Lexicographic compare of two key tuples per the per-key descending
    /// flags. NULL is treated as the smallest value (NULL first under ASC,
    /// NULL last under DESC), matching SQL Server. Cross-type keys are
    /// promoted via <see cref="SqlType.Promote"/> before comparison.
    /// </summary>
    private static int CompareOrderKeys(SqlValue[] a, SqlValue[] b, List<OrderBySpec> orderBy)
    {
        for (var i = 0; i < a.Length; i++)
        {
            var c = CompareSortValues(a[i], b[i]);
            if (orderBy[i].Descending)
                c = -c;
            if (c != 0)
                return c;
        }
        return 0;
    }

    /// <summary>
    /// <see cref="CompareOrderKeys"/> for a sort rather than a peer test: keys
    /// that all tie under the collation still order by a <c>Pref</c> collation's
    /// uppercase preference, key by key. Real applies that preference only once
    /// every key ties, so a later key outranks it. A <c>WITH TIES</c> boundary
    /// reads the same order (the other spelling after a boundary row is no
    /// tie), while a window's peers (<c>RANK</c>, <c>DENSE_RANK</c>) and
    /// equality read <see cref="CompareOrderKeys"/> (probed 2026-09-29 against
    /// SQL Server 2025).
    /// </summary>
    private static int SortOrderKeys(SqlValue[] a, SqlValue[] b, List<OrderBySpec> orderBy)
    {
        var c = CompareOrderKeys(a, b, orderBy);
        if (c != 0)
            return c;
        for (var i = 0; i < a.Length; i++)
        {
            var preference = a[i].PreferenceCompareTo(b[i]);
            if (preference != 0)
                return orderBy[i].Descending ? -preference : preference;
        }
        return 0;
    }

    /// <summary>
    /// One key of <see cref="CompareOrderKeys"/>, ascending: NULL sorts first,
    /// and keys of different declared types compare at their promoted type.
    /// </summary>
    private static int CompareSortValues(SqlValue lk, SqlValue rk)
    {
        if (lk.IsNull)
            return rk.IsNull ? 0 : -1;
        if (rk.IsNull)
            return 1;
        if (lk.Type == rk.Type)
            return lk.CompareTo(rk);
        var common = SqlType.PromoteToCompare(lk.Type, rk.Type);
        return lk.CoerceTo(common).CompareTo(rk.CoerceTo(common));
    }

    /// <summary>
    /// Compares two non-NULL scalar values — the single-key, ascending form of
    /// <see cref="CompareOrderKeys"/>'s per-key compare (promoting to a common
    /// type when the declared types differ). Used to sort the WITHIN GROUP
    /// sort-key values for <c>PERCENTILE_CONT</c> / <c>PERCENTILE_DISC</c>.
    /// </summary>
    private static int CompareScalarValues(SqlValue a, SqlValue b)
    {
        if (a.Type == b.Type)
            return a.CompareTo(b);
        var common = SqlType.PromoteToCompare(a.Type, b.Type);
        return a.CoerceTo(common).CompareTo(b.CoerceTo(common));
    }

    /// <summary>
    /// Largest <c>TOP (n)</c> a grouped query keeps in a bounded heap of groups.
    /// </summary>
    private const int TopNHeapMaxRows = 1024;

    /// <summary>
    /// The row cap a grouped, sorted projection serves from a bounded
    /// <see cref="TopRows{T}"/> of groups instead of sorting them all, or
    /// <see langword="null"/> when it can't: an ORDER BY with a plain small
    /// <c>TOP (n)</c> or <c>FETCH</c>, and no <c>PERCENT</c>, <c>WITH TIES</c>,
    /// <c>OFFSET</c> or <c>DISTINCT</c>. The same test decides whether a
    /// row-level sort lists a work table under <c>STATISTICS IO</c>.
    /// </summary>
    private static int? TopNHeapCap(List<OrderBySpec> orderBy, bool distinct, TopSpec top, int? offsetCount, int? fetchCount)
    {
        if (orderBy.Count == 0 || distinct || top.RequiresBuffering || offsetCount > 0)
            return null;

        // TOP and FETCH are mutually exclusive at parse time (Msg 10741).
        return (top.Count ?? fetchCount) is > 0 and <= TopNHeapMaxRows and var cap ? cap : null;
    }
}
