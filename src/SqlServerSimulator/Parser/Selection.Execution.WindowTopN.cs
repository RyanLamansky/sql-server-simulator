using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// Rebuilds a <c>ROW_NUMBER()</c>-only window body so that it keeps only the
    /// rows an enclosing statement's constant bound on the row number can use, or
    /// returns null when the bound names an output column that isn't this body's
    /// row number. Set only on the projection plan
    /// <see cref="BuildSqlProjection"/> builds for a body whose single window
    /// function is a bare <c>ROW_NUMBER()</c> projection — see
    /// <see cref="RowNumberWindowShape"/> for the shape rules — so every other
    /// <see cref="FromSource.LateralPlan"/> declines by carrying no delegate.
    /// <para>
    /// The bound travels as an output-column <b>ordinal</b> plus two evaluated
    /// row-number limits, the same currency
    /// <c>Selection.Execution.PredicatePushdown.cs</c>'s templates use: an
    /// ordinal and a constant are the only two things a body and the statement
    /// above it agree on without sharing a name scope.
    /// </para>
    /// <para>
    /// Never mutates: a bind returns a new <see cref="Selection"/> over the same
    /// parse-time tree, per the shared-plan contract in
    /// <c>docs/plan-cache.md</c>.
    /// </para>
    /// </summary>
    internal Func<RowNumberBound, Selection?>? RowNumberBoundPushdown;

    /// <summary>
    /// A view reference's counterpart of <see cref="RowNumberBoundPushdown"/>:
    /// the body isn't parsed until the reference executes, so which output
    /// column is its row number isn't known here, and the reference takes every
    /// bound the enclosing WHERE puts on any of its columns, offering them to
    /// the body's own <see cref="RowNumberBoundPushdown"/> once it is parsed
    /// (<c>Simulation.InvokeView</c>). Set only on the plan
    /// <see cref="ForView"/> builds.
    /// </summary>
    internal Func<List<RowNumberBound>, Selection>? ViewRowNumberBoundPushdown;

    /// <summary>
    /// An enclosing statement's constant bound on a derived table's row-number
    /// column: the body's output <see cref="Ordinal"/> the bound was written
    /// against, and the inclusive row-number window
    /// <c>[<see cref="Lower"/>, <see cref="Upper"/>]</c> the enclosing WHERE
    /// leaves surviving. <see cref="Lower"/> is at least 1;
    /// <see cref="Upper"/> may be 0, which is an empty window (a bound like
    /// <c>rn &lt; 1</c> that keeps nothing).
    /// </summary>
    internal readonly struct RowNumberBound(int ordinal, int lower, int upper)
    {
        public readonly int Ordinal = ordinal;
        public readonly int Lower = lower;
        public readonly int Upper = upper;
    }

    /// <summary>
    /// Hands every FROM source reading through a <c>ROW_NUMBER()</c>-only body
    /// the row-number bound the enclosing WHERE puts on it, so the body keeps a
    /// bounded per-partition selection instead of sorting every partition in
    /// full and projecting every row for the filter above to throw away.
    /// Returns <paramref name="sources"/> unchanged (no copy) when nothing
    /// binds.
    /// <para>
    /// <b>The bounding conjunct stays in the enclosing WHERE.</b> That is the
    /// residual invariant every narrowing pass here rests on (see
    /// <see cref="PushWhereIntoDeferredSources"/> and
    /// <see cref="TryPrefilterJoinSource"/>): the body drops only rows whose row
    /// number falls outside the window the conjunct itself rejects, so the pass
    /// can only remove tuples the statement was going to discard. It holds for
    /// every join kind for the same reason the pushed conjuncts do — a bound is
    /// a comparison against the row-number column, so a tuple an outer join
    /// NULL-extends because this side lost its rows reads UNKNOWN for the very
    /// conjunct that justified the bound and is excluded.
    /// </para>
    /// </summary>
    private static FromSource[] BoundRowNumberBodies(
        FromSource[] sources, List<BooleanExpression> excluders, BatchContext batch)
    {
        if (excluders.Count == 0)
            return sources;

        List<BooleanExpression>? conjuncts = null;
        FromSource[]? rewritten = null;
        for (var i = 0; i < sources.Length; i++)
        {
            var bind = sources[i].LateralPlan?.RowNumberBoundPushdown;
            var bindView = sources[i].LateralPlan?.ViewRowNumberBoundPushdown;
            if (bind is null && bindView is null)
                continue;
            if (conjuncts is null)
            {
                conjuncts = [];
                foreach (var excluder in excluders)
                    excluder.CollectConjuncts(conjuncts);
            }

            var bounds = CollectRowNumberBounds(conjuncts, sources, i, batch);
            if (bindView is not null)
            {
                if (bounds.Count == 0)
                    continue;
                rewritten ??= (FromSource[])sources.Clone();
                rewritten[i] = sources[i].WithPushedPlan(bindView(bounds));
                continue;
            }

            foreach (var bound in bounds)
            {
                if (bind!(bound) is not { } bounded)
                    continue;
                rewritten ??= (FromSource[])sources.Clone();
                rewritten[i] = sources[i].WithPushedPlan(bounded);
                WindowStrategyDiagnostics.Sink?.Add(
                    $"RowNumberBound({sources[i].Qualifier},{bound.Lower}..{bound.Upper})");
                break;
            }
        }

        return rewritten ?? sources;
    }

    /// <summary>
    /// Every inclusive row-number window the top-level WHERE conjuncts pin on a
    /// column of the source at <paramref name="index"/>. One is offered per
    /// bounded column rather than per conjunct, so the two halves of
    /// <c>rn &gt; 50000 AND rn &lt;= 50050</c> combine — and the body itself
    /// decides which column is its row number, which is why a bound is collected
    /// for each rather than guessed here.
    /// <para>
    /// A bound's value side has to be row-independent (a literal, a variable, a
    /// parameter, or arithmetic over those) and is evaluated <b>once, here</b>:
    /// the value is fixed for the whole enumeration by construction. An operand
    /// that raises while evaluating declines that conjunct rather than reporting
    /// early, matching the pushdown templates. Rounding is outward on both sides
    /// (<c>rn &lt;= 2.5</c> keeps two rows, <c>rn &gt;= 2.5</c> starts at three),
    /// so a fractional comparand can never tighten the window past what the
    /// residual comparison itself rejects.
    /// </para>
    /// </summary>
    private static List<RowNumberBound> CollectRowNumberBounds(
        List<BooleanExpression> conjuncts, FromSource[] sources, int index, BatchContext batch)
    {
        long[]? lower = null;
        long[]? upper = null;
        var columnCount = sources[index].ColumnNames.Length;

        void Record(int ordinal, RangeComparison op, double value)
        {
            lower ??= FilledBounds(columnCount, 1L);
            upper ??= FilledBounds(columnCount, long.MaxValue);
            switch (op)
            {
                // Row numbers are integers, so each comparison rounds outward to
                // the nearest one it admits — `rn > 2.5` starts at 3, `rn < 2.5`
                // ends at 2 — which can never keep out a row the comparison
                // itself would have kept.
                case RangeComparison.Greater:
                    lower[ordinal] = Math.Max(lower[ordinal], SaturatingAdd(SaturatingFloor(value), 1L));
                    break;
                case RangeComparison.GreaterOrEqual:
                    lower[ordinal] = Math.Max(lower[ordinal], SaturatingCeiling(value));
                    break;
                case RangeComparison.Less:
                    upper[ordinal] = Math.Min(upper[ordinal], SaturatingCeiling(value) - 1L);
                    break;
                case RangeComparison.LessOrEqual:
                    upper[ordinal] = Math.Min(upper[ordinal], SaturatingFloor(value));
                    break;
            }
        }

        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetRangeOperands(out var left, out var op, out var right))
            {
                if (TryIdentifyBoundedColumn(sources, index, left, out var leftOrd)
                    && EvaluateRowNumberBoundValue(right, batch) is { } rightValue)
                {
                    Record(leftOrd, op, rightValue);
                }
                else if (TryIdentifyBoundedColumn(sources, index, right, out var rightOrd)
                    && EvaluateRowNumberBoundValue(left, batch) is { } leftValue)
                {
                    Record(rightOrd, FlipComparison(op), leftValue);
                }

                continue;
            }

            if (conjunct.TryGetBetweenOperands(out var subject, out var low, out var high))
            {
                if (TryIdentifyBoundedColumn(sources, index, subject, out var betweenOrd)
                    && EvaluateRowNumberBoundValue(low, batch) is { } lowValue
                    && EvaluateRowNumberBoundValue(high, batch) is { } highValue)
                {
                    Record(betweenOrd, RangeComparison.GreaterOrEqual, lowValue);
                    Record(betweenOrd, RangeComparison.LessOrEqual, highValue);
                }

                continue;
            }

            // `rn = k` alone, and the OR-of-equalities family an `IN` list
            // decomposes into — a disjunction, so it bounds the window by the
            // smallest and largest of its comparands rather than by any one.
            List<(Expression Left, Expression Right)> pairs;
            if (conjunct.TryGetEqualityOperands(out var equalLeft, out var equalRight))
                pairs = [(equalLeft, equalRight)];
            else if (conjunct.TryGetEqualityFamily(out var family))
                pairs = family;
            else
                continue;

            var familyOrdinal = -1;
            var familyLow = double.PositiveInfinity;
            var familyHigh = double.NegativeInfinity;
            foreach (var (pairLeft, pairRight) in pairs)
            {
                var (ordinal, value) = BoundedEqualityPair(sources, index, pairLeft, pairRight, batch);
                if (value is not { } comparand || (familyOrdinal >= 0 && familyOrdinal != ordinal))
                {
                    familyOrdinal = -1;
                    break;
                }

                familyOrdinal = ordinal;
                familyLow = Math.Min(familyLow, comparand);
                familyHigh = Math.Max(familyHigh, comparand);
            }

            if (familyOrdinal >= 0)
            {
                Record(familyOrdinal, RangeComparison.GreaterOrEqual, familyLow);
                Record(familyOrdinal, RangeComparison.LessOrEqual, familyHigh);
            }
        }

        List<RowNumberBound> bounds = [];
        if (lower is null || upper is null)
            return bounds;
        for (var ordinal = 0; ordinal < columnCount; ordinal++)
        {
            // An unbounded upper limit narrows nothing — a lower limit alone
            // would still have to rank every row of the partition, and the
            // bounded path exists to avoid exactly that.
            if (upper[ordinal] == long.MaxValue)
                continue;
            bounds.Add(new RowNumberBound(
                ordinal,
                (int)Math.Clamp(lower[ordinal], 1L, int.MaxValue),
                (int)Math.Clamp(upper[ordinal], 0L, int.MaxValue)));
        }

        return bounds;
    }

    /// <summary>
    /// One equality leaf read as a bound: the ordinal of whichever side is a
    /// bare column of the source at <paramref name="index"/> and the numeric
    /// value of the other, or <c>(-1, null)</c> when neither side is.
    /// </summary>
    private static (int Ordinal, double? Value) BoundedEqualityPair(
        FromSource[] sources, int index, Expression left, Expression right, BatchContext batch) =>
        TryIdentifyBoundedColumn(sources, index, left, out var leftOrdinal)
            ? (leftOrdinal, EvaluateRowNumberBoundValue(right, batch))
            : TryIdentifyBoundedColumn(sources, index, right, out var rightOrdinal)
                ? (rightOrdinal, EvaluateRowNumberBoundValue(left, batch))
                : (-1, null);

    /// <summary>A <paramref name="length"/>-long bound array preset to <paramref name="fill"/>.</summary>
    private static long[] FilledBounds(int length, long fill)
    {
        var bounds = new long[length];
        Array.Fill(bounds, fill);
        return bounds;
    }

    /// <summary>The smallest integer at least <paramref name="value"/>, clamped to the row-number domain rather than overflowing.</summary>
    private static long SaturatingCeiling(double value) =>
        value <= 1.0 ? 1L : value >= long.MaxValue ? long.MaxValue : (long)Math.Ceiling(value);

    /// <summary>The largest integer at most <paramref name="value"/>, clamped to the row-number domain rather than overflowing.</summary>
    private static long SaturatingFloor(double value) =>
        value <= 0.0 ? 0L : value >= long.MaxValue ? long.MaxValue : (long)Math.Floor(value);

    /// <summary><paramref name="left"/> + <paramref name="right"/>, saturating at <see cref="long.MaxValue"/>.</summary>
    private static long SaturatingAdd(long left, long right) =>
        left > long.MaxValue - right ? long.MaxValue : left + right;

    /// <summary>
    /// The output ordinal of <paramref name="candidate"/> when it is a bare
    /// column reference into the source at <paramref name="index"/> — the only
    /// shape a row-number bound can be written against, since anything else
    /// names a value the body's row number isn't.
    /// </summary>
    private static bool TryIdentifyBoundedColumn(
        FromSource[] sources, int index, Expression candidate, out int ordinal)
    {
        while (candidate is Parenthesized parenthesized)
            candidate = parenthesized.Wrapped;
        if (candidate is Reference reference)
        {
            var (source, column) = FindSourceColumn(sources, reference.ReferencedName);
            if (source == index)
            {
                ordinal = column;
                return true;
            }
        }

        ordinal = -1;
        return false;
    }

    /// <summary>
    /// A bound comparand's numeric value, or null when the operand isn't
    /// row-independent, is NULL, or can't be read as a number. Evaluated against
    /// a resolver that refuses column references, so nothing row-dependent can
    /// slip through the <see cref="Expression.IsRowIndependent"/> gate.
    /// </summary>
    private static double? EvaluateRowNumberBoundValue(Expression operand, BatchContext batch)
    {
        if (!operand.IsRowIndependent)
            return null;
        try
        {
            var value = operand.Run(new RuntimeContext(
                static name => throw SimulatedSqlException.ColumnReferenceNotAllowed(name), batch));
            if (value.IsNull)
                return null;
            var number = value.CoerceTo(SqlType.Float).AsDouble;
            return double.IsNaN(number) ? null : number;
        }
        catch (Exception ex) when (ex is SimulatedSqlException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Records the bounded-selection shape of a body whose <b>only</b> window
    /// function is a bare <c>ROW_NUMBER()</c> projection: a plain
    /// SELECT-project-filter otherwise — no DISTINCT, no TOP / OFFSET / FETCH,
    /// no GROUP BY / HAVING / aggregate, no ORDER BY.
    /// <para>
    /// The one-window rule is what makes the bound legal rather than merely
    /// convenient. Every other window kind's per-row value is a property of the
    /// <em>whole</em> partition — a <c>SUM(x) OVER (PARTITION BY p)</c> beside
    /// the row number reads every row of the partition, and <c>RANK</c> /
    /// <c>DENSE_RANK</c> number ties alike, so no row count bounds how many rows
    /// carry a rank at or below <c>k</c>. Only <c>ROW_NUMBER</c> assigns
    /// <c>1 … n</c> one row at a time, which is what lets a partition answer a
    /// row-number window from its own top rows alone.
    /// </para>
    /// </summary>
    private sealed class RowNumberWindowShape(
        SqlType[] schema,
        string[] columnNames,
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        WindowExpression window,
        int rowNumberOrdinal)
    {
        public readonly SqlType[] Schema = schema;
        public readonly string[] ColumnNames = columnNames;
        public readonly FromSource[] Sources = sources;
        public readonly JoinSpec[] Joins = joins;
        public readonly List<Expression> Expressions = expressions;
        public readonly List<BooleanExpression> Excluders = excluders;
        public readonly WindowExpression Window = window;

        /// <summary>The output ordinal this body projects its <c>ROW_NUMBER()</c> at — the one ordinal a bound may name.</summary>
        public readonly int RowNumberOrdinal = rowNumberOrdinal;
    }

    /// <summary>
    /// The window body's <see cref="RowNumberBoundPushdown"/>: a plan reading the
    /// same rows through the bounded per-partition selection. Declines (null)
    /// when the bound names an output column other than the row number, which is
    /// how an unrelated constant comparison on the same derived table — a
    /// <c>WHERE x.OrderID &lt;= 100</c> beside the <c>rn</c> filter — falls
    /// through without bounding anything.
    /// </summary>
    private static Selection? BuildBoundedRowNumberPlan(RowNumberWindowShape shape, RowNumberBound bound)
    {
        if (bound.Ordinal != shape.RowNumberOrdinal)
            return null;
        var startupFilter = StartupFilter.Of(shape.Sources, shape.Excluders);
        // As BuildPushedProjection's.
        Selection? self = null;
        return self = new Selection(
            shape.Schema,
            shape.ColumnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            valueRowSource: (batch, outerResolver) =>
            {
                var (readSources, readJoins) = WithoutUnreadJoins(shape.Sources, shape.Joins);
                var (begun, read) = StartupFilter.Begin(startupFilter, readSources, shape.Excluders, batch, outerResolver);
                var execSources = PushWhereIntoDeferredSources(begun, read, batch, nested: outerResolver is not null);
                execSources = BoundRowNumberBodies(execSources, read, batch);
                execSources = ReduceBodiesByJoinKeys(execSources, readJoins, read, batch, outerResolver);
                (execSources, var execJoins) = MaterializeAndJoin(execSources, readJoins, read, batch, outerResolver);
                return ProjectBoundedRowNumberRows(
                    execSources, execJoins, ReferenceEquals(batch.RowAddressProbe, self) ? [.. shape.Expressions, AddressOfWritten(shape.Sources, batch)] : shape.Expressions, read, shape.Window,
                    bound.Lower, bound.Upper, batch, outerResolver);
            })
        {
            CarriesRowAddresses = shape.Sources.Length == 1,
            JoinedSources = shape.Sources.Length == 1 ? null : shape.Sources,
        };
    }

    /// <summary>
    /// The bounded counterpart of <see cref="ProjectWindowedRows"/> for a body
    /// whose single window is a <c>ROW_NUMBER()</c> an enclosing statement
    /// bounded to <c>[<paramref name="lower"/>, <paramref name="upper"/>]</c>.
    /// Each partition collects into its own
    /// <see cref="TopRows{T}"/> — a bounded max-heap of
    /// <paramref name="upper"/> rows where that fits
    /// <see cref="TopRowsHeapMaxRows"/>, an ordinary buffer otherwise —
    /// so a row the bound can't reach is dropped as it is read, without being
    /// cloned, ranked or projected.
    /// <para>
    /// <b>Row identity and numbering are those of the unbounded path, exactly.</b>
    /// Up to <see cref="RunSort.MaxRows"/> rows are held and sorted as the
    /// unbounded path sorts them; more go by partition, both paths then ordering
    /// ties by the row's arrival, so that a heap selects the rows a full sort
    /// would number alike.
    /// </para>
    /// </summary>
    private static IEnumerable<SqlValue[]> ProjectBoundedRowNumberRows(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        WindowExpression window,
        int lower,
        int upper,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        if (TryScanInRowNumberOrder(sources, joins, window, excluders, Math.Min(lower - 1, upper), batch, outerResolver, out var inOrder, out var skipped))
        {
            foreach (var row in ProjectRowNumberWindowInOrder(inOrder, joins, expressions, excluders, window, lower, upper, skipped, batch, outerResolver))
                yield return row;
            yield break;
        }

        if (window.PartitionBy.Length == 0
            && TryDriveInOrder(sources, joins, expressions, [.. window.OrderBy], excluders, rowsWanted: upper, batch, outerResolver, onlyForLocks: true) is var (driven, drivenJoins, _))
        {
            foreach (var row in ProjectRowNumberWindowInOrder(driven, drivenJoins, expressions, excluders, window, lower, upper, skipped: 0, batch, outerResolver))
                yield return row;
            yield break;
        }

        var single = sources.Length == 1 && joins.Length == 0 ? sources[0] : null;
        sources = MaybeApplyIndexSeek(sources, joins, excluders, batch, outerResolver);
        if (single is not null && ReferenceEquals(sources[0], single))
            sources = [InWindowedIndexOrder(sources, [window], excluders, batch, outerResolver)];
        (sources, joins, excluders) = NarrowJoinSources(sources, joins, excluders, batch, outerResolver);

        // A window numbering in arrival order ranks nothing: the bound is a
        // row count over the input as it arrives, as real's Top is there.
        if (NumbersInArrivalOrder([window]))
        {
            foreach (var row in ProjectRowNumberWindowInOrder(sources, joins, expressions, excluders, window, lower, upper, 0, batch, outerResolver))
                yield return row;
            yield break;
        }

        // The hoisted per-row scaffolding the other executors use: one mutable
        // tuple slot, one cached self-referencing resolver, one RuntimeContext
        // for the whole enumeration. The same slot serves the scan below and the
        // projection loop at the end.
        var memo = new SourceColumnMemo();
        var currentTuple = default(byte[]?[])!;
        Func<MultiPartName, SqlValue> resolveSource = null!;
        resolveSource = name => ResolveAcrossTuple(sources, currentTuple, name, batch, outerResolver, memo);
        var rowRuntime = new RuntimeContext(resolveSource, batch);

        var orderByList = new List<OrderBySpec>(window.OrderBy);
        // A row of a single source is held as its bytes rather than a one-slot
        // copy of the tuple: past the heap's bound every row is held, and the
        // copy was a third of what holding one allocated.
        var singleSource = sources.Length == 1;
        var partitions = new Dictionary<SqlValue[], TopRows<object>>(RowEqualityComparer.Instance);
        // Partition and order keys go into reused scratch: a partition is keyed
        // by a copy only the first time it is seen, and a row's keys are copied
        // only if the collector admits it — so a row the bound rejects costs no
        // allocation at all, which is most of the win at 73k rows / 663
        // partitions.
        var partitionKeys = new SqlValue[window.PartitionBy.Length];
        var orderKeys = new SqlValue[window.OrderBy.Length];
        var sequence = 0;
        // Which of its ties a bound keeps follows from every row, so the first
        // rows are held whole, and only more of them than that go by partition.
        var held = new List<(object Row, SqlValue[] PartitionKeys, SqlValue[] OrderKeys, int Sequence)>();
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

            for (var p = 0; p < partitionKeys.Length; p++)
                partitionKeys[p] = window.PartitionBy[p].Run(rowRuntime);
            for (var o = 0; o < orderKeys.Length; o++)
                orderKeys[o] = window.OrderBy[o].Expr!.Run(rowRuntime);

            if (held is not null && held.Count < RunSort.MaxRows)
            {
                held.Add((singleSource ? tuple[0]! : (byte[]?[])[.. tuple], [.. partitionKeys], [.. orderKeys], held.Count));
                continue;
            }
            if (held is not null)
            {
                foreach (var (row, itsPartition, itsOrder, _) in held)
                    Collect(itsPartition, itsOrder, row);
                held = null;
            }
            Collect(partitionKeys, orderKeys, row: null);
        }

        void Collect(SqlValue[] partition, SqlValue[] order, object? row)
        {
            if (!partitions.TryGetValue(partition, out var collector))
            {
                collector = new TopRows<object>(
                    upper <= TopRowsHeapMaxRows ? Math.Max(upper, 1) : int.MaxValue, orderByList, arrivalTies: true);
                partitions[[.. partition]] = collector;
            }

            var admission = collector.Classify(order, sequence);
            if (admission != TopRowAdmission.Rejected)
                collector.Add(admission, row ?? (singleSource ? currentTuple[0]! : (byte[]?[])[.. currentTuple]), [.. order], sequence);
            sequence++;
        }

        // Rank each partition's retained rows and keep the ones inside the
        // bound, partition by partition in key order — the window sort's order,
        // which the unbounded path yields in too.
        var ordered = new List<KeyValuePair<SqlValue[], TopRows<object>>>(partitions);
        ordered.Sort(static (a, b) =>
        {
            for (var p = 0; p < a.Key.Length; p++)
            {
                var c = CompareSortValues(a.Key[p], b.Key[p]);
                if (c != 0)
                    return c;
            }
            return 0;
        });
        List<(object Row, long RowNumber)> kept = [];
        if (held is not null)
        {
            List<WindowSortEntry> entries = [];
            for (var p = 0; p < window.PartitionBy.Length; p++)
                entries.Add(new(GroupingKey(sources, Peel(window.PartitionBy[p])), 0, p, isPartition: true, descending: false));
            for (var o = 0; o < window.OrderBy.Length; o++)
                entries.Add(new(GroupingKey(sources, Peel(window.OrderBy[o].Expr!)), 0, o, isPartition: false, window.OrderBy[o].Descending));
            var direction = sources.Length == 1 && excluders.Count == 0 ? IndexInOrder(sources[0], [window], entries).Direction : 0;
            if (direction == 0)
                RunSort.Sort(held, CompareHeld);
            else
                held.Sort((a, b) => CompareHeld(a, b) is not 0 and var c ? c : direction * a.Sequence.CompareTo(b.Sequence));

            int CompareHeld((object Row, SqlValue[] PartitionKeys, SqlValue[] OrderKeys, int Sequence) a, (object Row, SqlValue[] PartitionKeys, SqlValue[] OrderKeys, int Sequence) b)
            {
                for (var p = 0; p < a.PartitionKeys.Length; p++)
                {
                    var c = CompareSortValues(a.PartitionKeys[p], b.PartitionKeys[p]);
                    if (c != 0)
                        return c;
                }
                return SortOrderKeys(a.OrderKeys, b.OrderKeys, orderByList);
            }
            var number = 0;
            for (var i = 0; i < held.Count; i++)
            {
                number = i > 0 && RowEqualityComparer.Instance.Equals(held[i - 1].PartitionKeys, held[i].PartitionKeys) ? number + 1 : 1;
                if (number >= lower && number <= upper)
                    kept.Add((held[i].Row, number));
            }
        }
        foreach (var (_, collector) in ordered)
        {
            var ranked = collector.Rank(lower - 1, upper);
            for (var i = 0; i < ranked.Count; i++)
                kept.Add((ranked[i].Payload, lower + i));
        }

        var singleRow = new byte[]?[1];
        foreach (var (row, rowNumber) in kept)
        {
            window.BindResult(batch, SqlValue.FromInt64(rowNumber));
            if (row is byte[] bytes)
            {
                singleRow[0] = bytes;
                currentTuple = singleRow;
            }
            else
            {
                currentTuple = (byte[]?[])row;
            }
            var projected = new SqlValue[expressions.Count];
            for (var j = 0; j < expressions.Count; j++)
                projected[j] = expressions[j].Run(rowRuntime);
            yield return projected;
        }
    }

    /// <summary>
    /// The ordered-scan route for a bound with no <c>PARTITION BY</c> over one
    /// base table: when the window's ORDER BY is a key order the table can be
    /// walked in (<see cref="TryApplyOrderedScan"/> — an index or key prefix,
    /// NOT NULL columns, one direction) and those columns, with any the body's
    /// WHERE pins to one value, hold a unique key, the rows arrive already
    /// numbered, so the bound is a row count: the scan passes the first
    /// <paramref name="skip"/> rows over unread where no residual WHERE stands
    /// between, and stops after the window's last row — real's Top over an
    /// ordered index scan. Without a unique key two rows could tie, and the
    /// order continues with the clustered key, as a non-unique index's own does
    /// on real.
    /// </summary>
    private static bool TryScanInRowNumberOrder(
        FromSource[] sources,
        JoinSpec[] joins,
        WindowExpression window,
        List<BooleanExpression> excluders,
        int skip,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        out FromSource[] ordered,
        out int skipped)
    {
        ordered = sources;
        skipped = 0;
        if (window.PartitionBy.Length != 0 || sources.Length != 1 || joins.Length != 0 || sources[0].BackingTable is not { } table)
            return false;
        if (excluders.Count == 0 && TryScanIndexInOrder(sources, joins, [.. window.OrderBy], excluders, skip, rowsWanted: long.MaxValue, batch, outerResolver, out ordered, out skipped))
        {
            WindowStrategyDiagnostics.Sink?.Add($"RowNumberOrderedScan({table.Name},skipped {skipped})");
            return true;
        }
        var unique = new HashSet<int>();
        foreach (var spec in window.OrderBy)
        {
            if (spec.Expr is not { } key || !TryIdentifyIndexableColumn(sources[0], key, out var ordinal))
                return false;
            _ = unique.Add(ordinal);
        }
        var conjuncts = new List<BooleanExpression>();
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        foreach (var (pinned, _) in CollectSingleValuePins(sources[0], conjuncts))
            _ = unique.Add(pinned);

        // An index gives its ties the table's own order, which is the clustered
        // key's where that is unique. A WHERE could seek the rows in some other
        // order, so only an unfiltered body takes it.
        (int[], bool[])? tiebreak = null;
        if (!HoldsUniqueKey(table, unique))
        {
            if (excluders.Count != 0 || ClusteredScan.Key(table) is not ({ } clustered, { } descending, true))
                return false;
            // Read backward, an index gives its ties the reverse of the table's order.
            List<int> columns = [];
            foreach (var spec in window.OrderBy)
            {
                if (TryIdentifyIndexableColumn(sources[0], spec.Expr!, out var column))
                    columns.Add(column);
            }
            var backward = DirectionOfIndex(table, read: null, [.. columns], [.. window.OrderBy.Select(static spec => spec.Descending)], rows: 0) < 0;
            tiebreak = (clustered, backward ? Array.ConvertAll(descending, static direction => !direction) : descending);
        }
        if (!TryApplyOrderedScan(sources, joins, [.. window.OrderBy], excluders, skip, batch, outerResolver, out ordered, out skipped, tiebreak, rowsWanted: long.MaxValue))
            return false;
        WindowStrategyDiagnostics.Sink?.Add($"RowNumberOrderedScan({table.Name},skipped {skipped})");
        return true;
    }

    /// <summary>
    /// Projects the rows numbered <c>[<paramref name="lower"/>,
    /// <paramref name="upper"/>]</c> off a source already in the window's
    /// order (<see cref="TryScanInRowNumberOrder"/>), whose first
    /// <paramref name="skipped"/> rows the scan passed over; reading stops at
    /// the window's last row.
    /// </summary>
    private static IEnumerable<SqlValue[]> ProjectRowNumberWindowInOrder(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        WindowExpression window,
        int lower,
        int upper,
        int skipped,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var memo = new SourceColumnMemo();
        var currentTuple = default(byte[]?[])!;
        Func<MultiPartName, SqlValue> resolveSource = null!;
        resolveSource = name => ResolveAcrossTuple(sources, currentTuple, name, batch, outerResolver, memo);
        var rowRuntime = new RuntimeContext(resolveSource, batch);

        long rowNumber = skipped;
        // Reads, and so locks, no row past the last it numbers.
        if (rowNumber >= upper)
            yield break;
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
            if (++rowNumber >= lower)
            {
                window.BindResult(batch, SqlValue.FromInt64(rowNumber));
                var projected = new SqlValue[expressions.Count];
                for (var j = 0; j < expressions.Count; j++)
                    projected[j] = expressions[j].Run(rowRuntime);
                yield return projected;
            }
            if (rowNumber >= upper)
                yield break;
        }
    }
}

/// <summary>
/// Opt-in, test-only capture of the window-execution strategy a query settles
/// on. Off by default (<see cref="Sink"/> is null) and imposes only a per-plan
/// null check — never a per-row cost. The writers sit at the exact points a
/// decision is taken, so the trace can't drift from it:
/// <c>Selection.BoundRowNumberBodies</c> binding a derived table's
/// <c>ROW_NUMBER()</c> body to an enclosing statement's row-number bound,
/// <c>Simulation.InvokeView</c> binding a view's, and
/// <c>Selection.TryScanInRowNumberOrder</c> walking a bounded body's key
/// order. Used by the
/// internal regression tests that guard against a silent loss of the bounded
/// per-partition selection (a perf regression the correctness suite wouldn't
/// catch, since the bound is result-transparent) and against it engaging for a
/// shape that must decline.
/// </summary>
internal static class WindowStrategyDiagnostics
{
    /// <summary>
    /// Per-thread decision log: <c>RowNumberBound(source,lower..upper)</c> when a
    /// windowed body is bound to a row-number window, and
    /// <c>RowNumberOrderedScan(table,skipped n)</c> when it walks a key order
    /// instead of ranking. A test assigns a fresh
    /// list, drives a query to completion on the same thread (execution is
    /// synchronous and in-process), then inspects the entries. Null disables
    /// capture.
    /// </summary>
    [ThreadStatic]
    internal static List<string>? Sink;
}
