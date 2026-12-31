using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Window-projection executor for SELECTs whose projection contains window
/// functions (<c>ROW_NUMBER() OVER(...)</c> or aggregate-OVER). Buffers all
/// post-WHERE tuples, partitions per window's PARTITION BY, computes per-row
/// window values, then runs the projection plus the same DISTINCT / ORDER BY
/// / OFFSET / TAKE post-processing as the non-window buffered path.
/// </summary>
internal sealed partial class Selection
{
    /// <summary>
    /// Projection path for SELECTs whose projection contains window
    /// functions (<c>ROW_NUMBER() OVER(...)</c> or aggregate-OVER). Buffers
    /// all post-WHERE tuples, partitions by each window's PARTITION BY keys,
    /// sorts each ROW_NUMBER partition by the window's ORDER BY keys,
    /// assigns per-partition rank or per-partition aggregate result, then
    /// walks the buffer in original order binding each window expression's
    /// per-tuple value before running the projection. Falls through to the
    /// same OFFSET / TAKE / DISTINCT / ORDER BY post-processing as
    /// <see cref="ProjectBuffered"/>.
    /// </summary>
    private static IEnumerable<SqlValue[]> ProjectWindowedRows(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        string[] outputColumnNames,
        List<OrderBySpec> orderBy,
        bool distinct,
        TopSpec top,
        int? offsetCount,
        int? fetchCount,
        List<WindowExpression> windows,
        SqlType[] windowOperandTypes,
        SqlType[] windowResultTypes,
        bool writesRows,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        // Equality-seek narrowing before the window buffer fills: a window
        // query with a point-equality WHERE on an indexable column
        // (e.g. `... OVER (...) FROM t WHERE indexedcol = @v`) should seek
        // to its few rows and window over those — not full-scan the table.
        // Mirrors the row / aggregate projection paths and reuses the
        // persistent per-Heap seek cache, so the OVER clause no longer
        // defeats the seek (`customer.running_total` on AW dropped ~100× in
        // the workload bench).
        var single = sources.Length == 1 && joins.Length == 0 ? sources[0] : null;
        sources = MaybeApplyIndexSeek(sources, joins, excluders, batch, outerResolver);
        if (single is not null && ReferenceEquals(sources[0], single))
            sources = [InWindowedIndexOrder(sources, windows, excluders, batch, outerResolver)];
        (sources, joins, excluders) = NarrowJoinSources(sources, joins, excluders, batch, outerResolver);

        if (NumbersInArrivalOrder(windows)
            && !distinct && top.Percent is null && !top.WithTies
            && ArrivalOrderSatisfies(orderBy, expressions, outputColumnNames, windows))
        {
            foreach (var row in ProjectArrivalNumberedRows(sources, joins, expressions, excluders, windows, offsetCount ?? 0, top.Count ?? fetchCount, batch, outerResolver))
                yield return row;
            yield break;
        }

        // Step 1: buffer post-WHERE tuples. The same byte[]?[] instance is
        // reused across yields by EnumerateJoinedRows, so each entry is
        // cloned. For each buffered tuple, also pre-compute every window's
        // partition + order keys so the per-row resolver doesn't have to
        // be re-bound during window evaluation.
        // Hoisted per-row resolution scaffolding: one mutable-capture tuple
        // slot, one cached self-referencing resolver lambda, one
        // RuntimeContext — instead of a fresh closure + several delegates per
        // row (the allocation profile's dominant entry). The same slot serves
        // both this buffering loop (live shared tuple) and the projection
        // loop at the end (buffered snapshots) — each assigns before resolving.
        var memo = new SourceColumnMemo();
        var currentTuple = default(byte[]?[])!;
        Func<MultiPartName, SqlValue> resolveSource = null!;
        resolveSource = name => ResolveAcrossTuple(sources, currentTuple, name, batch, outerResolver, memo);
        var rowRuntime = new RuntimeContext(resolveSource, batch);
        var buffered = new List<byte[]?[]>();
        var perWindowKeys = new List<(SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[]>();
        foreach (var tuple in EnumerateJoinedRows(sources, joins, batch, outerResolver))
        {
            currentTuple = tuple;
            var include = true;
            foreach (var excluder in excluders)
            {
                if (excluder.Run(rowRuntime) != true)
                {
                    include = false;
                    break;
                }
            }
            if (!include)
                continue;

            var keys = new (SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[windows.Count];
            for (var w = 0; w < windows.Count; w++)
            {
                var win = windows[w];
                var partitionKeys = new SqlValue[win.PartitionBy.Length];
                for (var p = 0; p < win.PartitionBy.Length; p++)
                    partitionKeys[p] = win.PartitionBy[p].Run(rowRuntime);
                var orderKeys = new SqlValue[win.OrderBy.Length];
                for (var o = 0; o < win.OrderBy.Length; o++)
                    orderKeys[o] = win.OrderBy[o].Expr!.Run(rowRuntime);
                keys[w] = (partitionKeys, orderKeys);
            }

            buffered.Add((byte[]?[])tuple.Clone());
            perWindowKeys.Add(keys);
        }

        // Re-points the hoisted tuple slot at a buffered row and hands back the
        // one shared runtime — the engine's whole view of the row set.
        RuntimeContext RuntimeAtBuffered(int index)
        {
            currentTuple = buffered[index];
            return rowRuntime;
        }

        // Step 2: compute every window's per-row result over the buffered
        // rows. The engine is shared with the grouped path (see
        // BuildAggregateProjectionRows) and reaches rows only through
        // runtimeAt, so it is agnostic to whether a "row" is a joined base
        // tuple or a GROUP BY group.
        var orders = batch.PartitionedMemberRun is null ? SortForWindows(sources, windows, perWindowKeys, buffered.Count, readsTableWhole: sources.Length == 1 && excluders.Count == 0, emits: orderBy.Count == 0) : null;
        var emitOrder = orders?.Emitted;
        // With nothing above the select list to hold rows back, real's plan
        // computes it row by row past the window operators and sends each row
        // on as it goes, so the rows ahead of a failing one reach the client —
        // or an INSERT, which draws their identity values and the failing
        // row's (probed 2026-10-06 against SQL Server 2025).
        var streams = orderBy.Count == 0 && !distinct && offsetCount is null && fetchCount is null && top.Count is null && top.Percent is null;
        SqlValue[][] perWindowResults;
        try
        {
            perWindowResults = ComputeWindowResults(
                windows, perWindowKeys, buffered.Count, RuntimeAtBuffered, windowOperandTypes, windowResultTypes, batch, orders?.OfWindow);
        }
        catch (SimulatedSqlException operandError) when (streams && windows.Count == 1)
        {
            if (WindowRowsAheadOfOperandFailure(windows[0], perWindowKeys, buffered.Count, emitOrder, RuntimeAtBuffered) is int ahead)
            {
                operandError.RaisedInRowProjection = true;
                operandError.HeldRowsDrawn = ahead - 1;
            }
            throw;
        }

        // Step 3: walk buffered tuples in the order real's window sorts leave
        // them in — arrival order when a statement ORDER BY settles it anyway —
        // bind each window's per-tuple result, then project. From here on,
        // mirror ProjectBuffered's DISTINCT / ORDER BY / OFFSET / TAKE
        // post-processing.
        var projectionSources = ProjectionSourceReferences(expressions);
        var projectedBuffer = new List<(SqlValue[] Projected, SqlValue[] Keys)>(buffered.Count);
        var assignsInOrder = AssignsInOrder(expressions, orderBy);
        if (streams)
            NoteWindowSorts(batch, sources, windows, expressions);
        for (var position = 0; position < buffered.Count; position++)
        {
            var i = emitOrder is null ? position : emitOrder[position];
            for (var w = 0; w < windows.Count; w++)
                windows[w].BindResult(batch, perWindowResults[w][i]);

            currentTuple = buffered[i];
            // An assigning query assigns once its rows are sorted.
            var projected = assignsInOrder ? [SqlValue.FromInt32(i)] : new SqlValue[expressions.Count];
            try
            {
                for (var j = 0; !assignsInOrder && j < expressions.Count; j++)
                    projected[j] = expressions[j].Run(rowRuntime);
            }
            catch (SimulatedSqlException projectionError) when (streams)
            {
                projectionError.RaisedInRowProjection = true;
                batch.FailingRowIdentity?.Read(expressions, rowRuntime);
                throw;
            }
            if (streams)
            {
                yield return projected;
                continue;
            }

            var keys = orderBy.Count == 0 ? [] : ComputeOrderKeys(orderBy, projected, outputColumnNames, projectionSources, distinct, batch, resolveSource);
            projectedBuffer.Add((projected, keys));
        }
        if (streams)
            yield break;

        IEnumerable<(SqlValue[] Projected, SqlValue[] Keys)> filtered = projectedBuffer;
        if (distinct)
        {
            var seen = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
            filtered = projectedBuffer.Where(item => seen.Add(item.Projected));
            NoteGroupingWorktable(batch, sources, expressions);
        }

        NoteWindowSorts(batch, sources, windows, expressions);

        var materialized = filtered.ToList();
        if (orderBy.Count > 0)
        {
            var sortsDistinct = distinct && !IsDistinctAlready(sources, joins, expressions);
            if (sortsDistinct)
                materialized.Sort((a, b) => CompareDistinctRows(a.Projected, a.Keys, b.Projected, b.Keys, orderBy));
            var ranked = RankingFor<SqlValue[]>(orderBy, top, offsetCount, fetchCount, arrivalTies: sortsDistinct);
            ranked.AddAll(materialized);
            NoteSortWorktable(batch, sources, orderBy, expressions);
            // A DISTINCT's own sort stands above the numbering.
            var renumbered = writesRows || sortsDistinct || assignsInOrder ? [] : NumbersInOutputOrder(windows, orderBy, expressions, outputColumnNames, sources);
            var number = (long)(offsetCount ?? 0);
            foreach (var entry in ranked.Rank(offsetCount ?? 0, RankWindowEnd(top, offsetCount, fetchCount, ranked.Count)))
            {
                number++;
                if (assignsInOrder)
                {
                    var i = entry.Payload[0].AsInt32;
                    for (var w = 0; w < windows.Count; w++)
                        windows[w].BindResult(batch, perWindowResults[w][i]);
                    currentTuple = buffered[i];
                    yield return expressions.ConvertAll(expression => expression.Run(rowRuntime)).ToArray();
                    continue;
                }
                foreach (var ordinal in renumbered)
                    entry.Payload[ordinal] = SqlValue.FromInt64(number);
                yield return entry.Payload;
            }
            yield break;
        }

        if (distinct)
            SortDistinctRows(materialized, static item => item.Projected, sources, joins, expressions);

        var cap = ComputeTopCap(materialized, item => item.Keys, orderBy, top, fetchCount);

        IEnumerable<(SqlValue[] Projected, SqlValue[] Keys)> windowed = materialized;
        if (offsetCount is { } offset && offset > 0)
            windowed = windowed.Skip(offset);
        if (cap is { } limit)
            windowed = windowed.Take(limit);

        foreach (var (projected, _) in windowed)
            yield return projected;
    }

    /// <summary>
    /// Whether every window numbers its rows in the order they arrive: each is
    /// a <c>ROW_NUMBER()</c> with no <c>PARTITION BY</c> whose ordering is
    /// constant (<c>ORDER BY (SELECT NULL)</c>, the numbers-table idiom, see
    /// <see cref="WindowExpression.OrdersByConstants"/>), so
    /// all rows tie and the arrival-position tiebreak the ranking sort uses
    /// (see <see cref="ComputeWindowResults"/>) is the whole order. Such a
    /// window needs no sort and no buffer — real's plan is a Segment and a
    /// Sequence Project over the input, streaming, with no Worktable in its
    /// <c>STATISTICS IO</c> (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static bool NumbersInArrivalOrder(List<WindowExpression> windows)
    {
        foreach (var window in windows)
        {
            if (window.Kind != WindowKind.RowNumber || window.PartitionBy.Length != 0)
                return false;
            if (!window.OrdersByConstants)
                return false;
        }
        return true;
    }

    /// <summary>
    /// The projected <c>ROW_NUMBER()</c>s that number the rows as the query's
    /// own <paramref name="orderBy"/> leaves them: those whose ordering is
    /// constant, <c>ROW_NUMBER() OVER (ORDER BY (SELECT 1))</c>, with no window
    /// that sorts after them in the select list, where the query orders by
    /// columns alone. Real numbers there above its last sort, and below it
    /// under a computed term or one that reads a window (probed 2026-12-27
    /// against SQL Server 2025).
    /// </summary>
    private static List<int> NumbersInOutputOrder(List<WindowExpression> windows, List<OrderBySpec> orderBy, List<Expression> expressions, string[] outputColumnNames, FromSource[] sources)
    {
        var ordinals = new List<int>();
        for (var w = windows.Count - 1; w >= 0 && windows[w] is { Kind: WindowKind.RowNumber, PartitionBy: [], OrdersByConstants: true } window; w--)
        {
            if (ProjectedWindowOrdinal(expressions, window) is >= 0 and var ordinal)
                ordinals.Add(ordinal);
        }
        return ordinals.Count > 0 && orderBy.TrueForAll(NamesAColumn) ? ordinals : [];

        bool NamesAColumn(OrderBySpec spec)
        {
            var term = Peel(spec.IsOrdinal ? expressions[spec.Ordinal - 1] : spec.Expr!);
            if (!spec.IsOrdinal && spec.MayNameAlias && term is Reference { ReferencedName: { ImmediateQualifier: null } name }
                && Array.FindIndex(outputColumnNames, column => name.LeafIs(column)) is >= 0 and var projected)
            {
                term = Peel(expressions[projected]);
            }
            return term is Reference reference && TryResolveSourceColumn(sources, reference.ReferencedName) is not null;
        }
    }

    /// <summary>
    /// Whether <paramref name="expression"/> has one value for every row the
    /// query reads: <see cref="IsConstantOrdering"/>, or a column its source
    /// says so of (<see cref="ConstantColumns"/>). A source an outer join may
    /// answer with NULLs says it only of the rows it has.
    /// </summary>
    private static bool IsConstantOver(Expression expression, FromSource[] sources, JoinSpec[] joins) =>
        Peel(expression) is Reference reference
            ? TryResolveSourceColumn(sources, reference.ReferencedName) is var (source, column)
                && sources[source].LateralPlan?.ConstantColumns is { } constants && column < constants.Length && constants[column]
                && !Array.Exists(joins, static join => join.Kind is JoinKind.Left or JoinKind.Right or JoinKind.Full or JoinKind.OuterApply)
            : IsConstantOrdering(Peel(expression));

    /// <summary>The <see cref="ConstantColumns"/> of a query projecting <paramref name="expressions"/> over <paramref name="sources"/>.</summary>
    private static bool[]? ConstantColumnsOf(List<Expression> expressions, FromSource[] sources, JoinSpec[] joins)
    {
        bool[]? constants = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (IsConstantOver(expressions[i], sources, joins))
                (constants ??= new bool[expressions.Count])[i] = true;
        }
        return constants;
    }

    /// <summary>
    /// Whether <paramref name="expression"/> has one value for the whole
    /// statement, so ordering by it ties every row: an expression reading no
    /// column and drawing nothing per row (<see cref="Expression.IsRowIndependent"/>),
    /// or a FROM-less, clause-free scalar subquery projecting one — the
    /// <c>(SELECT NULL)</c> a window's ORDER BY takes where Msg 5309 refuses a
    /// bare constant.
    /// </summary>
    private static bool IsConstantOrdering(Expression expression) => expression switch
    {
        Parenthesized parenthesized => IsConstantOrdering(parenthesized.Wrapped),
        ScalarSubqueryExpression { Inner: { BranchFromSources: [], ProjectionExpressions: [var only], ClauseExpressions: null or [] } } => IsConstantOrdering(only),
        _ => expression.IsRowIndependent,
    };

    /// <summary>
    /// Whether rows emitted in arrival order already stand in the statement's
    /// <paramref name="orderBy"/>, given windows that number in arrival order
    /// (<see cref="NumbersInArrivalOrder"/>): every term is constant, or the
    /// first non-constant one is such a row number ascending — a number unique
    /// to its row, so nothing after it can reorder. A statement ORDER BY ties
    /// keep the windows' emit order, which is arrival here.
    /// </summary>
    private static bool ArrivalOrderSatisfies(List<OrderBySpec> orderBy, List<Expression> expressions, string[] outputColumnNames, List<WindowExpression> windows)
    {
        foreach (var spec in orderBy)
        {
            if (!spec.IsOrdinal && IsConstantOrdering(spec.Expr!))
                continue;
            if (spec.Descending)
                return false;
            var term = spec.IsOrdinal ? expressions[spec.Ordinal - 1] : spec.Expr!;
            if (!spec.IsOrdinal && spec.MayNameAlias && Peel(term) is Reference { ReferencedName: { ImmediateQualifier: null } name })
            {
                var alias = Array.FindIndex(outputColumnNames, column => name.LeafIs(column));
                if (alias < 0)
                    return false;
                term = expressions[alias];
            }
            return Peel(term) is WindowExpression window && windows.Contains(window);
        }
        return true;
    }

    /// <summary>
    /// Whether a query without windows of its own receives its rows already in
    /// <paramref name="orderBy"/>: every term is constant, so the sort ties
    /// every row and keeps them as they arrive, or the first non-constant term
    /// is ascending on a column its one source numbers in arrival order
    /// (<see cref="ArrivalNumberedColumns"/>) — the numbers CTE read as
    /// <c>SELECT TOP (n) rn FROM n ORDER BY rn</c>, which real answers with a
    /// Top over the CTE's streaming Sequence Project, sorting nothing.
    /// </summary>
    private static bool OrderArrivesFromSources(FromSource[] sources, JoinSpec[] joins, List<OrderBySpec> orderBy, List<Expression> expressions, string[] outputColumnNames)
    {
        foreach (var spec in orderBy)
        {
            if (!spec.IsOrdinal && IsConstantOrdering(spec.Expr!))
                continue;
            if (spec.Descending || sources is not [{ LateralPlan.ArrivalNumberedColumns: { } numbered }] || joins.Length != 0)
                return false;
            var term = spec.IsOrdinal ? expressions[spec.Ordinal - 1] : spec.Expr!;
            if (!spec.IsOrdinal && spec.MayNameAlias && Peel(term) is Reference { ReferencedName: { ImmediateQualifier: null } alias }
                && Array.FindIndex(outputColumnNames, column => alias.LeafIs(column)) is >= 0 and var projected)
            {
                term = expressions[projected];
            }
            return Peel(term) is Reference reference
                && TryResolveSourceColumn(sources, reference.ReferencedName) is (0, var column)
                && Array.IndexOf(numbered, column) >= 0;
        }
        return true;
    }

    /// <summary>
    /// The streaming route of <see cref="ProjectWindowedRows"/> for windows
    /// that number in arrival order (<see cref="NumbersInArrivalOrder"/>):
    /// each surviving row takes the next number and is projected and sent at
    /// once, the first <paramref name="skip"/> numbered but not projected, and
    /// reading stops after <paramref name="take"/> rows — so a
    /// <c>TOP (n)</c> over a cross join of two large catalogs reads n rows of
    /// the product rather than all of it, as real's Top over its Sequence
    /// Project does, and a row past the limit never evaluates its projection.
    /// </summary>
    private static IEnumerable<SqlValue[]> ProjectArrivalNumberedRows(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        List<WindowExpression> windows,
        int skip,
        int? take,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        if (take <= 0)
            yield break;

        var memo = new SourceColumnMemo();
        var currentTuple = default(byte[]?[])!;
        Func<MultiPartName, SqlValue> resolveSource = null!;
        resolveSource = name => ResolveAcrossTuple(sources, currentTuple, name, batch, outerResolver, memo);
        var rowRuntime = new RuntimeContext(resolveSource, batch);

        long rowNumber = 0;
        var end = take is { } count ? (long)skip + count : long.MaxValue;
        foreach (var tuple in EnumerateJoinedRows(sources, joins, batch, outerResolver))
        {
            currentTuple = tuple;
            var include = true;
            foreach (var excluder in excluders)
            {
                if (excluder.Run(rowRuntime) != true)
                {
                    include = false;
                    break;
                }
            }
            if (!include || ++rowNumber <= skip)
                continue;

            var number = SqlValue.FromInt64(rowNumber);
            foreach (var window in windows)
                window.BindResult(batch, number);
            var projected = new SqlValue[expressions.Count];
            try
            {
                for (var j = 0; j < expressions.Count; j++)
                    projected[j] = expressions[j].Run(rowRuntime);
            }
            catch (SimulatedSqlException projectionError)
            {
                projectionError.RaisedInRowProjection = true;
                batch.FailingRowIdentity?.Read(expressions, rowRuntime);
                throw;
            }
            yield return projected;
            if (rowNumber >= end)
                yield break;
        }
    }

    /// <summary>Notes each window's partitioning and ordering as the sort of its own it is.</summary>
    private static void NoteWindowSorts(BatchContext batch, FromSource[] sources, List<WindowExpression> windows, List<Expression> expressions)
    {
        foreach (var window in windows)
        {
            List<OrderBySpec> windowOrder = [.. window.PartitionBy.Select(static term => OrderBySpec.FromExpression(term, descending: false)), .. window.OrderBy];
            NoteSortWorktable(batch, sources, windowOrder, expressions);
        }
    }

    /// <summary>
    /// Window walk for <c>JSON_OBJECTAGG(key : value) OVER (...)</c>. Unlike
    /// the generic aggregate path, each row contributes two evaluated
    /// expressions (key + value), so the key is set on the aggregator
    /// immediately before its value is added. Whole-partition windows (no
    /// ORDER BY, no explicit frame) compute one object and broadcast it;
    /// running / framed windows rebuild per row over the frame extent (JSON
    /// aggregators are non-removable, matching the generic path's rebuild
    /// fallback). Results are written into <paramref name="results"/> by
    /// buffer index.
    /// </summary>
    private static void ComputeJsonObjectAggWindow(
        WindowExpression win,
        WindowRowContext runtimeAt,
        List<(SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[]> perWindowKeys,
        int w,
        List<OrderBySpec> orderByList,
        SqlType operandType,
        SqlType resultType,
        Dictionary<SqlValue[], List<int>> partitions,
        SqlValue[] results)
    {
        var aggregate = win.AggregateInfo!;
        foreach (var (_, indices) in partitions)
        {
            if (orderByList.Count > 0)
            {
                SortPartition(indices, perWindowKeys, w, orderByList);
            }

            var count = indices.Count;
            var keys = new SqlValue[count];
            var values = new SqlValue[count];
            for (var p = 0; p < count; p++)
            {
                var runtime = runtimeAt(indices[p]);
                keys[p] = aggregate.KeyExpression!.Run(runtime);
                values[p] = aggregate.Operand!.Run(runtime);
            }

            if (orderByList.Count == 0 && win.Frame is null)
            {
                var aggregator = (Aggregators.JsonObjectAggAggregator)Aggregator.Create(aggregate, operandType, resultType);
                for (var p = 0; p < count; p++)
                {
                    aggregator.SetKey(keys[p]);
                    aggregator.Add(values[p]);
                }
                var partitionResult = aggregator.Result();
                foreach (var idx in indices)
                    results[idx] = partitionResult;
                continue;
            }

            var peers = new PartitionPeers(indices, perWindowKeys, w, orderByList);
            for (var i = 0; i < count; i++)
            {
                var (frameStart, frameEnd) = ComputeFrameExtent(win, peers, i);
                var aggregator = (Aggregators.JsonObjectAggAggregator)Aggregator.Create(aggregate, operandType, resultType);
                for (var j = frameStart; j <= frameEnd; j++)
                {
                    aggregator.SetKey(keys[j]);
                    aggregator.Add(values[j]);
                }
                results[indices[i]] = aggregator.Result();
            }
        }
    }

    /// <summary>
    /// One sorted partition as a window's frames read it: its row count, and
    /// each position's peer group — the run of rows whose ORDER BY keys
    /// compare equal — found in one pass when a <c>RANGE</c> bound first asks,
    /// where walking outward from every row to its group's ends cost the
    /// group's size per row, a running total over many tied rows quadratic.
    /// </summary>
    private sealed class PartitionPeers(List<int> indices, List<(SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[]> perWindowKeys, int w, List<OrderBySpec> orderByList)
    {
        private (int[] Starts, int[] Ends)? groups;

        public int Count => indices.Count;

        public bool HasOrderBy => orderByList.Count > 0;

        /// <summary>The first sorted position of position <paramref name="i"/>'s peer group.</summary>
        public int GroupStart(int i) => this.Groups().Starts[i];

        /// <summary>The last sorted position of position <paramref name="i"/>'s peer group.</summary>
        public int GroupEnd(int i) => this.Groups().Ends[i];

        private (int[] Starts, int[] Ends) Groups()
        {
            if (this.groups is { } built)
                return built;
            var count = indices.Count;
            var starts = new int[count];
            var ends = new int[count];
            var groupStart = 0;
            for (var p = 1; p <= count; p++)
            {
                if (p < count && CompareOrderKeys(perWindowKeys[indices[p - 1]][w].OrderKeys, perWindowKeys[indices[p]][w].OrderKeys, orderByList) == 0)
                    continue;
                for (var q = groupStart; q < p; q++)
                {
                    starts[q] = groupStart;
                    ends[q] = p - 1;
                }
                groupStart = p;
            }
            this.groups = (starts, ends);
            return (starts, ends);
        }
    }

    /// <summary>
    /// Computes the per-row frame extent (inclusive <c>[Start, End]</c>
    /// positions in the sorted partition <paramref name="peers"/> reads)
    /// for the window function at position <paramref name="i"/>. Returns
    /// <c>(count, count - 1)</c> — i.e. <c>Start &gt; End</c> — when the
    /// frame is empty (theoretical bounds outside the partition, or both
    /// bounds clamped to the same side and inverted). Default-frame logic:
    /// no <see cref="WindowExpression.Frame"/> + no ORDER BY → whole
    /// partition; no frame + ORDER BY → <c>RANGE UNBOUNDED PRECEDING TO
    /// CURRENT ROW</c> (running-total semantic with peer-tie grouping).
    /// <c>RANGE CURRENT ROW</c> reaches the ends of the row's peer group
    /// (<see cref="PartitionPeers"/>).
    /// </summary>
    private static (int Start, int End) ComputeFrameExtent(WindowExpression win, PartitionPeers peers, int i)
    {
        var count = peers.Count;
        var hasOrderBy = peers.HasOrderBy;
        var frame = win.Frame;

        if (frame is null && !hasOrderBy)
            return (0, count - 1);

        // Default with ORDER BY: RANGE UNBOUNDED PRECEDING TO CURRENT ROW.
        var isRange = frame?.IsRange ?? true;
        var startBound = frame?.Start ?? FrameBound.UnboundedPreceding;
        var endBound = frame?.End ?? FrameBound.CurrentRow;

        var startPos = ResolveBoundPosition(startBound, isRange, peers, i, isStart: true);
        var endPos = ResolveBoundPosition(endBound, isRange, peers, i, isStart: false);

        var actualStart = Math.Max(0, startPos);
        var actualEnd = Math.Min(count - 1, endPos);
        // Empty frame: either start landed past the partition end (frame's
        // first row doesn't exist) or end landed before partition start (frame's
        // last row doesn't exist), or the two crossed after clamping.
        return startPos > count - 1 || endPos < 0 || actualStart > actualEnd
            ? (count, count - 1)
            : (actualStart, actualEnd);
    }

    /// <summary>
    /// The widest <c>ROWS</c> frame real adds up afresh for each row; it
    /// answers a wider one from running totals (probed 2026-12-30 against SQL
    /// Server 2025).
    /// </summary>
    private const int WidestFrameAddedAfresh = 4;

    /// <summary>
    /// The frames of an aggregate that reach the partition's end, added up from
    /// there backward, as real does: a <c>float</c> total's digits and the row
    /// that overflows one depend on the order (probed 2026-12-30 against SQL
    /// Server 2025).
    /// </summary>
    private static void AggregateFramesFromTheEnd(WindowExpression win, PartitionPeers peers, SqlValue[] operands, List<int> indices, SqlValue[] results, Aggregator total)
    {
        var from = operands.Length;
        for (var i = operands.Length - 1; i >= 0; i--)
        {
            var frameStart = ComputeFrameExtent(win, peers, i).Start;
            while (from > frameStart)
                total.Add(operands[--from]);
            results[indices[i]] = total.Result();
        }
    }

    /// <summary>
    /// The frames of a SUM, an AVG or a variance whose start moves. A narrow
    /// <c>ROWS</c> frame and one group of peers are added up afresh. A wider
    /// frame is the total up to its last row less the total up to the row ahead
    /// of its first, so a <c>float</c> far larger than the rest costs every
    /// later frame its digits, and a total that overflows fails or answers NULL
    /// for them all (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static void AggregateFramesFromTotals(WindowExpression win, PartitionPeers peers, SqlValue[] operands, List<int> indices, SqlValue[] results, Aggregator total, Aggregator earlier)
    {
        var frame = win.Frame!;
        if (frame.IsRange || frame.End.RowsAhead - frame.Start.RowsAhead < WidestFrameAddedAfresh)
        {
            var added = (Start: -1, End: -1);
            var answer = default(SqlValue);
            for (var i = 0; i < operands.Length; i++)
            {
                var extent = ComputeFrameExtent(win, peers, i);
                if (extent != added)
                {
                    total.Restart();
                    for (var j = extent.Start; j <= extent.End; j++)
                        total.Add(operands[j]);
                    answer = total.Result();
                    added = extent;
                }
                results[indices[i]] = answer;
            }
            return;
        }

        if (total is Aggregators.NumericAggregatorBase totals && earlier is Aggregators.NumericAggregatorBase earlierTotals)
            totals.CarriesWideTotals = earlierTotals.CarriesWideTotals = true;
        var (lo, hi) = (0, -1);
        for (var i = 0; i < operands.Length; i++)
        {
            var (frameStart, frameEnd) = ComputeFrameExtent(win, peers, i);
            if (frameStart > frameEnd)
            {
                // No rows, whichever the totals: the difference of one and itself.
                results[indices[i]] = total.ResultSince(total);
                continue;
            }
            while (hi < frameEnd)
                total.Add(operands[++hi]);
            while (lo < frameStart)
                earlier.Add(operands[lo++]);
            results[indices[i]] = total.ResultSince(earlier);
        }
    }

    /// <summary>
    /// Maps one <see cref="FrameBound"/> to its row position in the sorted
    /// partition. <c>UNBOUNDED</c> bounds saturate to safe sentinels
    /// (<c>int.MinValue / 2</c> / <c>int.MaxValue / 2</c>) so the caller's
    /// <c>Math.Max(0, ...)</c> / <c>Math.Min(count - 1, ...)</c> clamps
    /// resolve correctly without overflow.
    /// <c>RANGE CURRENT ROW</c> answers the ends of <paramref name="i"/>'s
    /// peer group.
    /// <c>ROWS CURRENT ROW</c> simply returns <paramref name="i"/>.
    /// </summary>
    private static int ResolveBoundPosition(FrameBound bound, bool isRange, PartitionPeers peers, int i, bool isStart) => bound.Kind switch
    {
        FrameBoundKind.UnboundedPreceding => int.MinValue / 2,
        FrameBoundKind.NPreceding => (int)Math.Max(i - bound.Offset, int.MinValue / 2),
        FrameBoundKind.CurrentRow => !isRange ? i : isStart ? peers.GroupStart(i) : peers.GroupEnd(i),
        FrameBoundKind.NFollowing => (int)Math.Min(i + bound.Offset, int.MaxValue / 2),
        FrameBoundKind.UnboundedFollowing => int.MaxValue / 2,
        _ => throw new InvalidOperationException($"Unknown frame bound kind {bound.Kind}."),
    };

    /// <summary>
    /// Evaluates a window-function scalar argument (NTILE's bucket count,
    /// LAG / LEAD offset) once per query against the first buffered row's
    /// resolver. Real SQL Server requires these to be constants / parameters
    /// — for literals this is equivalent to a no-context evaluation, and for
    /// stray column references it surfaces a normal column-not-found error
    /// rather than imposing a parser-side restriction. Buffered must be
    /// non-empty (no-op partitions short-circuit before this call).
    /// </summary>
    private static SqlValue EvaluateScalarArg(Expression arg, int rowCount, WindowRowContext runtimeAt) =>
        rowCount == 0 ? SqlValue.Null(SqlType.Int32) : arg.Run(runtimeAt(0));

    /// <summary>
    /// A window function's operand for every row of a partition, in the
    /// window's order: over a table, real computes it for a row no frame or
    /// offset reaches too, and raises that row's error (probed 2026-12-30
    /// against SQL Server 2025).
    /// </summary>
    private static SqlValue[] OperandValues(Expression operand, List<int> indices, WindowRowContext runtimeAt)
    {
        var values = new SqlValue[indices.Count];
        for (var p = 0; p < values.Length; p++)
            values[p] = operand.Run(runtimeAt(indices[p]));
        return values;
    }

    /// <summary>
    /// Positional row context for the window engine: activates the buffered
    /// row at <paramref name="index"/> and returns the
    /// <see cref="RuntimeContext"/> that expressions evaluate against.
    /// Implementations own a single hoisted resolver + runtime and merely
    /// re-point it, per the per-row-scaffolding rule — so an N-row window
    /// costs no per-row delegate allocations.
    /// </summary>
    internal delegate RuntimeContext WindowRowContext(int index);

    /// <summary>
    /// How many rows real's plan passes on ahead of a window function whose
    /// operand raises, when the select list streams past the window: real
    /// computes the operand row by row in the window's order as each row's
    /// frame needs it, so every earlier partition leaves whole and, in the
    /// failing row's partition, each row whose frame ends before it —
    /// <c>SUM(…) OVER (ORDER BY k)</c> the rows ahead of the failing one's
    /// peers, <c>OVER ()</c> none, <c>LAG(…, n)</c> n more, <c>LEAD(…, n)</c>
    /// n fewer (probed 2026-10-17 against SQL Server 2025). Null for a window
    /// whose operand doesn't raise here or whose frame isn't read that way.
    /// </summary>
    private static int? WindowRowsAheadOfOperandFailure(
        WindowExpression window,
        List<(SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[]> perWindowKeys,
        int rowCount,
        int[]? emitOrder,
        WindowRowContext runtimeAt)
    {
        var operand = window.Kind switch
        {
            WindowKind.Aggregate => window.AggregateInfo?.Operand,
            WindowKind.Lag or WindowKind.Lead or WindowKind.FirstValue or WindowKind.LastValue => window.Operand,
            _ => null,
        };
        if (operand is null)
            return null;
        long offset = 1;
        if (window.Kind is WindowKind.Lag or WindowKind.Lead && window.OffsetArg is not null)
        {
            if (!window.OffsetArg.IsWrittenConstant)
                return null;
            offset = window.OffsetArg.Run(runtimeAt(0)).CoerceTo(SqlType.BigInt).AsInt64;
        }

        // The rows of each partition in the order they leave, partitions in
        // the order they first do.
        var partitions = new Dictionary<SqlValue[], List<int>>(RowEqualityComparer.Instance);
        var partitionOrder = new List<List<int>>();
        for (var position = 0; position < rowCount; position++)
        {
            var row = emitOrder is null ? position : emitOrder[position];
            var key = perWindowKeys[row][0].PartitionKeys;
            if (!partitions.TryGetValue(key, out var members))
            {
                members = [];
                partitions[key] = members;
                partitionOrder.Add(members);
            }
            members.Add(row);
        }

        var orderBy = new List<OrderBySpec>(window.OrderBy);
        var ahead = 0;
        foreach (var members in partitionOrder)
        {
            var failing = -1;
            for (var i = 0; i < members.Count && failing < 0; i++)
            {
                try
                {
                    _ = operand.Run(runtimeAt(members[i]));
                }
                catch (SimulatedSqlException)
                {
                    failing = i;
                }
            }
            if (failing < 0)
            {
                ahead += members.Count;
                continue;
            }

            for (var r = 0; r < members.Count; r++)
            {
                long frameEnd;
                switch (window.Kind)
                {
                    case WindowKind.Lag:
                        frameEnd = r - offset;
                        break;
                    case WindowKind.Lead:
                        frameEnd = r + offset;
                        break;
                    default:
                        var lastPeer = r;
                        while (lastPeer + 1 < members.Count
                            && SortOrderKeys(perWindowKeys[members[lastPeer + 1]][0].OrderKeys, perWindowKeys[members[r]][0].OrderKeys, orderBy) == 0)
                        {
                            lastPeer++;
                        }
                        if (window.Frame is not { } frame)
                        {
                            frameEnd = orderBy.Count == 0 ? members.Count - 1 : lastPeer;
                            break;
                        }
                        frameEnd = frame.End.Kind switch
                        {
                            FrameBoundKind.UnboundedFollowing => members.Count - 1,
                            FrameBoundKind.CurrentRow => frame.IsRange ? lastPeer : r,
                            FrameBoundKind.NFollowing => r + frame.End.Offset,
                            FrameBoundKind.NPreceding => r - frame.End.Offset,
                            _ => r,
                        };
                        break;
                }
                if (frameEnd >= failing)
                    break;
                ahead++;
            }
            return ahead;
        }
        return null;
    }

    /// <summary>
    /// Puts a partition's rows in its window's order. They stand in it where
    /// <see cref="SortForWindows"/> has sorted them, ties as real leaves them;
    /// otherwise ties keep the order the rows arrived in, so that a bounded
    /// <c>ROW_NUMBER()</c> (<see cref="ProjectBoundedRowNumberRows"/>) numbers them alike.
    /// </summary>
    private static void SortPartition(List<int> indices, List<(SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[]> perWindowKeys, int w, List<OrderBySpec> orderBy)
    {
        for (var i = 1; i < indices.Count; i++)
        {
            if (SortOrderKeys(perWindowKeys[indices[i - 1]][w].OrderKeys, perWindowKeys[indices[i]][w].OrderKeys, orderBy) > 0)
            {
                indices.Sort((a, b) =>
                {
                    var comparison = SortOrderKeys(perWindowKeys[a][w].OrderKeys, perWindowKeys[b][w].OrderKeys, orderBy);
                    return comparison != 0 ? comparison : a.CompareTo(b);
                });
                return;
            }
        }
    }

    /// <summary>
    /// The window engine: partitions the row set by each window's PARTITION BY
    /// keys and computes that window's per-row result (ranking, offset,
    /// distribution, percentile, and framed aggregate kinds).
    /// <para>Row-shape agnostic — it addresses rows only by index, reading
    /// pre-computed <paramref name="perWindowKeys"/> and reaching values
    /// through <paramref name="runtimeAt"/>. That is what lets a GROUP BY
    /// query window over its <em>groups</em>: the grouped caller supplies a
    /// context that binds each group's aggregate results, so a window operand
    /// like <c>SUM(SUM(b))</c> resolves its inner aggregate to that group's
    /// value.</para>
    /// </summary>
    private static SqlValue[][] ComputeWindowResults(
        List<WindowExpression> windows,
        List<(SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[]> perWindowKeys,
        int rowCount,
        WindowRowContext runtimeAt,
        SqlType[] windowOperandTypes,
        SqlType[] windowResultTypes,
        BatchContext batch,
        int[]?[]? orders)
    {
        // For each window, group rows by partition key and compute the
        // and compute the per-tuple result. ROW_NUMBER sorts each partition
        // and assigns 1..N ranks; aggregate windows run an Aggregator over
        // every tuple in the partition (no sort) and broadcast the
        // per-partition Result to every tuple in the same partition. The
        // result array is kept as SqlValue[] so the two kinds share storage.
        var perWindowResults = new SqlValue[windows.Count][];
        for (var w = 0; w < windows.Count; w++)
        {
            var win = windows[w];
            var results = new SqlValue[rowCount];
            var partitions = new Dictionary<SqlValue[], List<int>>(RowEqualityComparer.Instance);
            var order = orders?[w];
            for (var position = 0; position < rowCount; position++)
            {
                var i = order is null ? position : order[position];
                var pk = perWindowKeys[i][w].PartitionKeys;
                if (!partitions.TryGetValue(pk, out var list))
                {
                    list = [];
                    partitions[pk] = list;
                }
                list.Add(i);
            }

            var orderByList = new List<OrderBySpec>(win.OrderBy);

            // A level over a partitioned view a write reads per member numbers
            // and frames each member's rows in the order the member reads
            // them, every row a peer: real ignores the window's ORDER BY there
            // (probed 2026-10-01 against SQL Server 2025). Every row takes the
            // first row's keys. WITHIN GROUP's ordering is the percentile's
            // operand, not a window order.
            if (batch.PartitionedMemberRun is not null && orderByList.Count > 0 && rowCount > 0 && win.Kind is not (WindowKind.PercentileCont or WindowKind.PercentileDisc))
            {
                var peerKeys = perWindowKeys[0][w].OrderKeys;
                for (var i = 1; i < rowCount; i++)
                    perWindowKeys[i][w].OrderKeys = peerKeys;
            }

            switch (win.Kind)
            {
                case WindowKind.RowNumber:
                    foreach (var (_, indices) in partitions)
                    {
                        SortPartition(indices, perWindowKeys, w, orderByList);
                        for (var rank = 0; rank < indices.Count; rank++)
                            results[indices[rank]] = SqlValue.FromInt64(rank + 1);
                    }
                    break;

                case WindowKind.Rank:
                    foreach (var (_, indices) in partitions)
                    {
                        SortPartition(indices, perWindowKeys, w, orderByList);
                        long rankValue = 1;
                        for (var i = 0; i < indices.Count; i++)
                        {
                            // Same ORDER BY key as previous → keep prior rank;
                            // otherwise the rank "catches up" to (i+1), so
                            // ties consume rank numbers that the next distinct
                            // group skips.
                            if (i > 0 && CompareOrderKeys(
                                    perWindowKeys[indices[i]][w].OrderKeys,
                                    perWindowKeys[indices[i - 1]][w].OrderKeys,
                                    orderByList) != 0)
                            {
                                rankValue = i + 1;
                            }
                            results[indices[i]] = SqlValue.FromInt64(rankValue);
                        }
                    }
                    break;

                case WindowKind.DenseRank:
                    foreach (var (_, indices) in partitions)
                    {
                        SortPartition(indices, perWindowKeys, w, orderByList);
                        long denseRank = 1;
                        for (var i = 0; i < indices.Count; i++)
                        {
                            if (i > 0 && CompareOrderKeys(
                                    perWindowKeys[indices[i]][w].OrderKeys,
                                    perWindowKeys[indices[i - 1]][w].OrderKeys,
                                    orderByList) != 0)
                            {
                                denseRank++;
                            }
                            results[indices[i]] = SqlValue.FromInt64(denseRank);
                        }
                    }
                    break;

                case WindowKind.NTile:
                    {
                        // NTILE's bucket count: evaluated once per query with
                        // the first buffered row's resolver (matches real SQL
                        // Server's constant-only restriction for the common
                        // case while letting non-constant expressions surface
                        // naturally if a value can't be produced).
                        if (rowCount == 0)
                            break;
                        var bucketValue = EvaluateScalarArg(win.BucketCount!, rowCount, runtimeAt);
                        var bucketCount = bucketValue.IsNull ? 0 : bucketValue.CoerceTo(SqlType.BigInt).AsInt64;
                        if (bucketCount <= 0)
                            throw SimulatedSqlException.NTileBucketCountMustBePositive();
                        foreach (var (_, indices) in partitions)
                        {
                            SortPartition(indices, perWindowKeys, w, orderByList);
                            var count = indices.Count;
                            var smallerSize = count / bucketCount;
                            var firstFewBuckets = count % bucketCount;
                            for (var i = 0; i < count; i++)
                            {
                                // First firstFewBuckets buckets carry (smallerSize+1)
                                // rows; the remainder carry smallerSize. Two-piece
                                // formula keeps integer arithmetic tight.
                                var p = i + 1;
                                var bucket = p <= firstFewBuckets * (smallerSize + 1)
                                    ? ((p - 1) / (smallerSize + 1)) + 1
                                    : smallerSize == 0
                                        ? bucketCount
                                        : firstFewBuckets + ((p - (firstFewBuckets * (smallerSize + 1)) - 1) / smallerSize) + 1;
                                results[indices[i]] = SqlValue.FromInt64(bucket);
                            }
                        }
                    }
                    break;

                case WindowKind.CumeDist:
                    foreach (var (_, indices) in partitions)
                    {
                        SortPartition(indices, perWindowKeys, w, orderByList);
                        var n = indices.Count;
                        var i = 0;
                        while (i < n)
                        {
                            // Walk the peer group sharing this ORDER BY key; every
                            // peer gets (rows with key <= this) / N — i.e. the
                            // group's last 1-based position over N.
                            var j = i;
                            while (j + 1 < n && CompareOrderKeys(
                                    perWindowKeys[indices[j + 1]][w].OrderKeys,
                                    perWindowKeys[indices[j]][w].OrderKeys,
                                    orderByList) == 0)
                            {
                                j++;
                            }
                            var cumeDist = SqlValue.FromDouble((double)(j + 1) / n);
                            for (var k = i; k <= j; k++)
                                results[indices[k]] = cumeDist;
                            i = j + 1;
                        }
                    }
                    break;

                case WindowKind.PercentRank:
                    foreach (var (_, indices) in partitions)
                    {
                        SortPartition(indices, perWindowKeys, w, orderByList);
                        var n = indices.Count;
                        long rankValue = 1;
                        for (var i = 0; i < n; i++)
                        {
                            if (i > 0 && CompareOrderKeys(
                                    perWindowKeys[indices[i]][w].OrderKeys,
                                    perWindowKeys[indices[i - 1]][w].OrderKeys,
                                    orderByList) != 0)
                            {
                                rankValue = i + 1;
                            }
                            // PERCENT_RANK = (RANK - 1) / (N - 1); a single-row
                            // partition is defined as 0 (avoids divide-by-zero).
                            var percentRank = n == 1 ? 0.0 : (double)(rankValue - 1) / (n - 1);
                            results[indices[i]] = SqlValue.FromDouble(percentRank);
                        }
                    }
                    break;

                case WindowKind.PercentileCont:
                case WindowKind.PercentileDisc:
                    {
                        var isDisc = win.Kind == WindowKind.PercentileDisc;
                        var sortType = windowOperandTypes[w];
                        var descending = win.OrderBy[0].Descending;

                        // The percentile fraction is evaluated once per query.
                        // NULL or a value outside [0, 1] surfaces Msg 8727. With
                        // no buffered rows there's no partition to emit into, so
                        // the check is skipped (matches "no rows → no error").
                        var p = 0.0;
                        if (rowCount > 0)
                        {
                            var pValue = EvaluateScalarArg(win.PercentileArg!, rowCount, runtimeAt);
                            if (pValue.IsNull)
                                throw SimulatedSqlException.PercentileInputOutOfRange();
                            p = pValue.CoerceTo(SqlType.Float).AsDouble;
                            if (p is < 0.0 or > 1.0)
                                throw SimulatedSqlException.PercentileInputOutOfRange();
                        }

                        foreach (var (_, indices) in partitions)
                        {
                            // Collect non-NULL WITHIN GROUP sort-key values; NULLs
                            // are excluded from the percentile computation.
                            var values = new List<SqlValue>(indices.Count);
                            foreach (var idx in indices)
                            {
                                var key = perWindowKeys[idx][w].OrderKeys[0];
                                if (!key.IsNull)
                                    values.Add(key);
                            }
                            values.Sort((a, b) =>
                            {
                                var c = CompareScalarValues(a, b);
                                return descending ? -c : c;
                            });

                            SqlValue result;
                            if (values.Count == 0)
                            {
                                result = SqlValue.Null(isDisc ? sortType : SqlType.Float);
                            }
                            else if (isDisc)
                            {
                                // Smallest value whose cumulative distribution >= p:
                                // index ceil(p*n) - 1, clamped. Returned in the sort
                                // expression's own type.
                                var k = Math.Max(0, (int)Math.Ceiling(p * values.Count) - 1);
                                result = values[k].CoerceTo(sortType);
                            }
                            else
                            {
                                // Continuous: linear interpolation at the
                                // one-based row number 1 + p·(n − 1), weighted
                                // (1 − f)·lo + f·hi — real's last bit on all 81
                                // random probes, ascending and descending alike
                                // (2026-10-01, SQL Server 2025), where a
                                // zero-based rank or lo + f·(hi − lo) missed.
                                var rowNumber = 1 + (p * (values.Count - 1));
                                var lo = (int)Math.Floor(rowNumber);
                                var hi = (int)Math.Ceiling(rowNumber);
                                var fraction = rowNumber - lo;
                                var loValue = values[lo - 1].CoerceTo(SqlType.Float).AsDouble;
                                var hiValue = values[hi - 1].CoerceTo(SqlType.Float).AsDouble;
                                result = SqlValue.FromDouble(((1 - fraction) * loValue) + (fraction * hiValue));
                            }

                            foreach (var idx in indices)
                                results[idx] = result;
                        }
                    }
                    break;

                case WindowKind.Lag:
                case WindowKind.Lead:
                    {
                        // No rows, nothing to compute — and the offset can't be
                        // read without a row to evaluate it against.
                        if (rowCount == 0)
                            break;
                        var sign = win.Kind == WindowKind.Lag ? -1 : 1;
                        var operandType = windowOperandTypes[w];
                        // An offset reading the row's own columns is the
                        // row's: real evaluates it per row, so `LAG(v, ti)`
                        // steps back by each row's `ti` (probed 2026-10-01
                        // against SQL Server 2025). Any other offset is one
                        // value for the statement.
                        var perRowOffset = win.OffsetArg is { IsRowIndependent: false };
                        var sharedOffset = win.OffsetArg is null ? SqlValue.FromInt64(1)
                            : perRowOffset ? default : EvaluateScalarArg(win.OffsetArg, rowCount, runtimeAt);
                        foreach (var (_, indices) in partitions)
                        {
                            SortPartition(indices, perWindowKeys, w, orderByList);
                            var values = OperandValues(win.Operand!, indices, runtimeAt);
                            for (var i = 0; i < indices.Count; i++)
                            {
                                var offsetValue = perRowOffset ? win.OffsetArg!.Run(runtimeAt(indices[i])) : sharedOffset;
                                // A NULL offset reaches no row, so the row reads
                                // NULL — the default included (probed 2026-09-25
                                // against SQL Server 2025).
                                if (offsetValue.IsNull)
                                {
                                    results[indices[i]] = SqlValue.Null(operandType);
                                    continue;
                                }
                                var lagOffset = offsetValue.CoerceTo(SqlType.BigInt).AsInt64;
                                if (lagOffset < 0)
                                    throw SimulatedSqlException.NegativeLagLeadOffset(win.OffsetArg!.IsWrittenConstant ? (byte)1 : (byte)2);
                                // Real adds a LEAD's offset to the row's
                                // one-based position in bigint, so an offset
                                // within that much of bigint's maximum overflows
                                // rather than taking the default (probed
                                // 2026-10-01 against SQL Server 2025).
                                if (sign > 0 && lagOffset > long.MaxValue - (i + 1))
                                    throw SimulatedSqlException.ArithmeticOverflow("bigint");
                                // An offset past the partition — however far, a
                                // bigint one included — takes the default.
                                var target = i + (sign * lagOffset);
                                if (target < 0 || target >= indices.Count)
                                {
                                    // Out of partition bounds → DEFAULT expression
                                    // (or typed NULL). Default is evaluated in the
                                    // current row's resolver context, matching real
                                    // SQL Server (default expressions can reference
                                    // the row's columns), then converted to the
                                    // operand's exact type with CAST semantics — so
                                    // `'x'` over an int is Msg 245, `2.9` is 2, and a
                                    // longer string truncates to the operand's
                                    // length. Only a default actually used converts.
                                    if (win.DefaultArg is null)
                                    {
                                        results[indices[i]] = SqlValue.Null(operandType);
                                    }
                                    else
                                    {
                                        results[indices[i]] = Cast.CoerceToDeclared(win.DefaultArg.Run(runtimeAt(indices[i])), operandType);
                                    }
                                }
                                else
                                {
                                    var targetIdx = (int)target;
                                    var value = values[targetIdx];
                                    // IGNORE NULLS steps on past a null target in
                                    // the same direction; running out of partition
                                    // from there is NULL, not the default, which
                                    // only an out-of-partition first step takes
                                    // (probed 2026-09-24 against SQL Server 2025).
                                    while (win.IgnoreNulls && value.IsNull && (targetIdx += sign) >= 0 && targetIdx < indices.Count)
                                        value = values[targetIdx];
                                    results[indices[i]] = value.IsNull ? SqlValue.Null(operandType) : value;
                                }
                            }
                        }
                    }
                    break;

                case WindowKind.FirstValue:
                case WindowKind.LastValue:
                    {
                        // Both walk a per-row frame extent. FIRST_VALUE returns
                        // the operand evaluated at the frame start; LAST_VALUE
                        // at the frame end. Empty-frame extent (start > end)
                        // emits typed NULL — probe-confirmed against SQL Server
                        // for both with explicit frames outside partition.
                        var isLast = win.Kind == WindowKind.LastValue;
                        var operandType = windowOperandTypes[w];
                        foreach (var (_, indices) in partitions)
                        {
                            SortPartition(indices, perWindowKeys, w, orderByList);
                            var peers = new PartitionPeers(indices, perWindowKeys, w, orderByList);
                            var values = OperandValues(win.Operand!, indices, runtimeAt);
                            for (var i = 0; i < indices.Count; i++)
                            {
                                var (frameStart, frameEnd) = ComputeFrameExtent(win, peers, i);
                                if (frameStart > frameEnd)
                                {
                                    results[indices[i]] = SqlValue.Null(operandType);
                                    continue;
                                }
                                var refIdx = isLast ? frameEnd : frameStart;
                                var value = values[refIdx];
                                // IGNORE NULLS answers the frame's first (or
                                // last) non-null value, NULL when it has none.
                                while (win.IgnoreNulls && value.IsNull && refIdx != (isLast ? frameStart : frameEnd))
                                {
                                    refIdx += isLast ? -1 : 1;
                                    value = values[refIdx];
                                }
                                results[indices[i]] = value.IsNull ? SqlValue.Null(operandType) : value;
                            }
                        }
                    }
                    break;

                case WindowKind.Aggregate:
                    {
                        // Aggregate window: per-row Aggregator over the row's
                        // frame extent. Without ORDER BY (and no explicit frame)
                        // every row's frame is the whole partition, so the
                        // result is broadcast — same shape as the pre-frame
                        // implementation. With ORDER BY, default frame is
                        // RANGE UNBOUNDED PRECEDING TO CURRENT ROW (running
                        // total with peer-tie grouping). Operand and result
                        // types were pre-resolved by BuildSqlProjection.
                        var aggregate = win.AggregateInfo!;
                        var operandType = windowOperandTypes[w];
                        var resultType = windowResultTypes[w];

                        // JSON_OBJECTAGG carries a per-row key that the generic
                        // value-only Add path can't thread, so it gets a
                        // dedicated walk. JSON_ARRAYAGG has no second operand and
                        // rides the generic path below unchanged.
                        if (aggregate.Kind == AggregateKind.JsonObjectAgg)
                        {
                            ComputeJsonObjectAggWindow(win, runtimeAt, perWindowKeys, w, orderByList, operandType, resultType, partitions, results);
                            break;
                        }

                        foreach (var (_, indices) in partitions)
                        {
                            if (orderByList.Count > 0)
                            {
                                SortPartition(indices, perWindowKeys, w, orderByList);
                            }

                            // Whole-partition fast path: no ORDER BY and no
                            // explicit frame → compute once + broadcast.
                            if (orderByList.Count == 0 && win.Frame is null)
                            {
                                var aggregator = Aggregator.Create(aggregate, operandType, resultType, batch: batch);
                                // A CLR aggregate reads every argument, not the
                                // operand alone, and takes no frame.
                                if (aggregator is Aggregators.ClrAggregator clrAggregator)
                                {
                                    foreach (var i in indices)
                                        clrAggregator.AccumulateRow(aggregate, runtimeAt(i));
                                    var clrResult = clrAggregator.Result();
                                    foreach (var i in indices)
                                        results[i] = clrResult;
                                    continue;
                                }
                                foreach (var i in indices)
                                {
                                    var operandValue = aggregate.Operand is null
                                        ? SqlValue.Null(SqlType.Int32)
                                        : aggregate.ObserveInput(aggregate.Operand.Run(runtimeAt(i)), runtimeAt(i));
                                    aggregator.Add(operandValue);
                                }
                                var partitionResult = aggregator.Result();
                                foreach (var i in indices)
                                    results[i] = partitionResult;
                                continue;
                            }

                            // Framed path. Evaluate each row's operand exactly
                            // once, in sorted order, then add up the frames.
                            var count = indices.Count;
                            var operandByPos = new SqlValue[count];
                            for (var p = 0; p < count; p++)
                            {
                                operandByPos[p] = aggregate.Operand is null
                                    ? SqlValue.Null(SqlType.Int32)
                                    : aggregate.ObserveInput(aggregate.Operand.Run(runtimeAt(indices[p])), runtimeAt(indices[p]));
                            }

                            // The start advances (so rows leave the frame and the
                            // aggregator must support removal) for any explicit
                            // start bound other than UNBOUNDED PRECEDING. The
                            // default frame (no explicit frame, with ORDER BY) is
                            // UNBOUNDED PRECEDING TO CURRENT ROW — start pinned at
                            // row 0, so it's a pure forward accumulation.
                            var peers = new PartitionPeers(indices, perWindowKeys, w, orderByList);
                            var startAdvances = win.Frame is { } frame && frame.Start.Kind != FrameBoundKind.UnboundedPreceding;
                            if (startAdvances && win.Frame!.End.Kind == FrameBoundKind.UnboundedFollowing)
                            {
                                AggregateFramesFromTheEnd(win, peers, operandByPos, indices, results, Aggregator.Create(aggregate, operandType, resultType, batch: batch));
                                continue;
                            }
                            var slider = Aggregator.Create(aggregate, operandType, resultType, removable: startAdvances, batch: batch);

                            if (startAdvances && slider.KeepsRunningTotal)
                            {
                                AggregateFramesFromTotals(win, peers, operandByPos, indices, results, slider, Aggregator.Create(aggregate, operandType, resultType, batch: batch));
                                continue;
                            }

                            // A distinct count (APPROX_COUNT_DISTINCT(ALL x), the
                            // one real windows) can't undo an Add: re-aggregate
                            // each frame, but off the once-evaluated operands.
                            if (startAdvances && !slider.CanRemove)
                            {
                                for (var i = 0; i < count; i++)
                                {
                                    // Quadratic in the frame, so each row
                                    // polls for a cancel.
                                    batch.PollCancellation();
                                    var (rebuildStart, rebuildEnd) = ComputeFrameExtent(win, peers, i);
                                    var aggregator = Aggregator.Create(aggregate, operandType, resultType, batch: batch);
                                    for (var j = rebuildStart; j <= rebuildEnd; j++)
                                        aggregator.Add(operandByPos[j]);
                                    results[indices[i]] = aggregator.Result();
                                }
                                continue;
                            }

                            // Both bounds only move forward as i does: Add as
                            // the end advances and Remove as the start does
                            // touch each row once.
                            var emptyResult = Aggregator.Create(aggregate, operandType, resultType).Result();
                            var lo = 0;
                            var hi = -1;
                            for (var i = 0; i < count; i++)
                            {
                                var (frameStart, frameEnd) = ComputeFrameExtent(win, peers, i);
                                if (frameStart > frameEnd)
                                {
                                    results[indices[i]] = emptyResult;
                                    continue;
                                }
                                while (hi < frameEnd)
                                    slider.Add(operandByPos[++hi]);
                                while (lo < frameStart)
                                    slider.Remove(operandByPos[lo++]);
                                results[indices[i]] = slider.Result();
                            }
                        }
                    }
                    break;

                default:
                    throw new InvalidOperationException($"Unknown window kind {win.Kind}.");
            }

            perWindowResults[w] = results;
        }

        return perWindowResults;
    }
}
