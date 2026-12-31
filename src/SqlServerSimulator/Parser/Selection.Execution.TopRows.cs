using System.Numerics;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// Largest row count <see cref="TopRows{T}"/> keeps in a bounded heap
    /// rather than buffering every row. Below it a heap wins twice: most
    /// candidates are rejected on one compare against the root and never
    /// copied, and memory stays at the bound. Past it the sifts of the rows
    /// that do get in add up to more than buffering and selecting once.
    /// </summary>
    private const int TopRowsHeapMaxRows = 4096;

    /// <summary>What <see cref="TopRows{T}.Classify"/> decides for a candidate row.</summary>
    private enum TopRowAdmission
    {
        Rejected,
        Admitted,

        /// <summary>
        /// Outside the bound, but tying the boundary row's keys — kept for a
        /// <c>WITH TIES</c> selection.
        /// </summary>
        Tie,
    }

    /// <summary>
    /// The rows an ORDER BY ranks, each with its sort keys and arrival position,
    /// held so that any window of ranks can be read off without sorting the
    /// rest — the one selection behind a statement's <c>TOP</c> / <c>OFFSET</c>
    /// / <c>FETCH</c>, a grouped query's <c>TOP</c>, and a bounded
    /// <c>ROW_NUMBER()</c> partition.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Rows of equal keys leave as real's sort leaves them</b>
    /// (<see cref="RunSort"/>), which follows from every row's key, so up to
    /// <see cref="RunSort.MaxRows"/> rows are held whatever the capacity, save where
    /// they arrive in that order already (<paramref name="arrivalTies"/>). Real has a
    /// sort of its own for a <c>TOP</c> or <c>FETCH</c> of a few rows
    /// (<paramref name="topSort"/>): it sorts one row more than it returns,
    /// drops the last, and puts each later row that is smaller than the last
    /// one after its equals, the last falling out.
    /// </para>
    /// <para>
    /// Past those bounds the order is the keys', then the arrival position's,
    /// and every strategy answers with it. A finite capacity is then a bounded
    /// max-heap of the <c>n</c> smallest rows seen, its root the worst row
    /// admitted, so a candidate is rejected on a single compare — which lets a
    /// caller hand reused scratch to <see cref="Classify"/> and copy only what
    /// is admitted. An <see cref="int.MaxValue"/> capacity buffers every row
    /// instead, and <see cref="Rank"/> selects the window it is asked for in
    /// linear expected time before sorting only that window, so a deep page
    /// costs about three compares a row rather than a full sort's seventeen.
    /// </para>
    /// <para>
    /// Under <c>WITH TIES</c> the heap also keeps the rejected candidates that
    /// tie its root. The root only ever improves, so a tie list is either still
    /// the boundary's (the root's replacement ties the row it evicted, which
    /// joins the list) or wholly outside it (it doesn't, and the list clears).
    /// </para>
    /// </remarks>
    private sealed class TopRows<T>(int capacity, List<OrderBySpec> orderBy, bool withTies = false, bool topSort = false, bool arrivalTies = false)
    {
        // Whether the rows held are the heap's, and whether a top sort has the
        // rows it starts with in order.
        private bool heaped = arrivalTies && capacity != int.MaxValue, started;

        /// <summary>One ranked row: the caller's payload, its sort keys, and its arrival position.</summary>
        public readonly struct Entry(T payload, SqlValue[] keys, int sequence)
        {
            public readonly T Payload = payload;
            public readonly SqlValue[] Keys = keys;
            public readonly int Sequence = sequence;
        }

        private readonly EntryOrder order = new(orderBy);

        private readonly List<Entry> ties = [];

        private Entry[] entries = new Entry[Math.Min(capacity, 16)];

        /// <summary>The rows held inside the capacity, not counting a <c>WITH TIES</c> selection's rejected ties.</summary>
        public int Count;

        /// <summary>
        /// Whether a candidate with these keys, arriving at
        /// <paramref name="sequence"/>, gets in — decided before the caller has
        /// copied anything.
        /// </summary>
        public TopRowAdmission Classify(SqlValue[] keys, int sequence)
        {
            if (topSort)
                return !this.started || SortOrderKeys(keys, this.entries[capacity - 1].Keys, orderBy) < 0 ? TopRowAdmission.Admitted : TopRowAdmission.Rejected;
            if (!this.heaped || this.Count < capacity)
                return TopRowAdmission.Admitted;
            var root = this.entries[0];
            var comparison = SortOrderKeys(keys, root.Keys, orderBy);
            return comparison < 0 || (comparison == 0 && sequence < root.Sequence)
                ? TopRowAdmission.Admitted
                : withTies && comparison == 0 ? TopRowAdmission.Tie : TopRowAdmission.Rejected;
        }

        /// <summary>
        /// Takes a row <see cref="Classify"/> didn't reject; the payload and
        /// keys are owned from here on.
        /// </summary>
        public void Add(TopRowAdmission admission, T payload, SqlValue[] keys, int sequence)
        {
            var entry = new Entry(payload, keys, sequence);
            if (this.started)
            {
                this.InsertInTop(entry);
            }
            else if (this.heaped)
            {
                this.AddToHeap(admission, entry);
            }
            else
            {
                this.Append(entry);
                if (topSort && this.Count > capacity)
                {
                    RunSort.SortTop(this.entries.AsSpan(0, this.Count), new KeyOrder(orderBy));
                    this.Count = capacity;
                    this.started = true;
                }
                else if (capacity != int.MaxValue && this.Count > RunSort.MaxRows)
                {
                    var held = this.entries.AsSpan(0, this.Count).ToArray();
                    (this.Count, this.heaped) = (0, true);
                    foreach (var row in held)
                    {
                        var heldAdmission = this.Classify(row.Keys, row.Sequence);
                        if (heldAdmission != TopRowAdmission.Rejected)
                            this.AddToHeap(heldAdmission, row);
                    }
                }
            }
        }

        /// <summary>Takes every row of <paramref name="rows"/>, in the order they stand in.</summary>
        public void AddAll(List<(T Payload, SqlValue[] Keys)> rows)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var admission = this.Classify(rows[i].Keys, i);
                if (admission != TopRowAdmission.Rejected)
                    this.Add(admission, rows[i].Payload, rows[i].Keys, i);
            }
        }

        private void Append(Entry entry)
        {
            if (this.Count == this.entries.Length)
                Array.Resize(ref this.entries, (int)Math.Min((long)Math.Max(this.entries.Length, 8) * 2, Array.MaxLength));
            this.entries[this.Count++] = entry;
        }

        private void InsertInTop(Entry entry)
        {
            var (low, high) = (0, capacity - 1);
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (SortOrderKeys(this.entries[middle].Keys, entry.Keys, orderBy) <= 0)
                    low = middle + 1;
                else
                    high = middle;
            }
            Array.Copy(this.entries, low, this.entries, low + 1, capacity - 1 - low);
            this.entries[low] = entry;
        }

        private void AddToHeap(TopRowAdmission admission, Entry entry)
        {
            if (admission == TopRowAdmission.Tie)
            {
                this.ties.Add(entry);
                return;
            }

            if (this.Count < capacity)
            {
                this.Append(entry);
                this.SiftUp(this.Count - 1);
                return;
            }

            var evicted = this.entries[0];
            this.entries[0] = entry;
            this.SiftDown();
            if (withTies)
            {
                if (SortOrderKeys(this.entries[0].Keys, evicted.Keys, orderBy) == 0)
                    this.ties.Add(evicted);
                else
                    this.ties.Clear();
            }
        }

        /// <summary>
        /// The rows ranked <paramref name="start"/> up to (not including)
        /// <paramref name="end"/>, in order, both clamped to the rows held —
        /// followed, under <c>WITH TIES</c>, by every further row tying the
        /// last one. Reorders the storage, so it is read once.
        /// </summary>
        public ArraySegment<Entry> Rank(int start, int end)
        {
            end = Math.Min(end, this.Count);
            start = Math.Min(start, end);
            var span = this.entries.AsSpan(0, this.Count);
            if (topSort)
            {
                if (!this.started)
                    RunSort.SortTop(span, new KeyOrder(orderBy));
                return new(this.entries, start, end - start);
            }

            if (!this.heaped && !arrivalTies && this.Count <= RunSort.MaxRows)
            {
                if ((end - start) * 4 < this.Count && this.TryRankUntied(span, start, end, out var untied))
                    return untied;
                RunSort.Sort(span, new KeyOrder(orderBy));
                while (withTies && end > 0 && end < span.Length && SortOrderKeys(span[end].Keys, span[end - 1].Keys, orderBy) == 0)
                    end++;
                return new(this.entries, start, end - start);
            }

            if (this.heaped)
            {
                span.Sort(this.order);
                if (withTies && end > 0 && end == this.Count && this.ties.Count > 0)
                {
                    this.ties.Sort(this.order);
                    var withRest = new Entry[end + this.ties.Count];
                    span[..end].CopyTo(withRest);
                    this.ties.CopyTo(withRest, end);
                    return new(withRest, start, withRest.Length - start);
                }
                return new(this.entries, start, end - start);
            }

            SelectWindow(span, start, end, this.order);
            span[start..end].Sort(this.order);

            if (withTies && end > 0 && end < span.Length)
            {
                var boundary = span[end - 1].Keys;
                var tied = end;
                for (var i = end; i < span.Length; i++)
                {
                    if (SortOrderKeys(span[i].Keys, boundary, orderBy) == 0)
                    {
                        (span[i], span[tied]) = (span[tied], span[i]);
                        tied++;
                    }
                }
                span[end..tied].Sort(this.order);
                end = tied;
            }

            return new(this.entries, start, end - start);
        }

        /// <summary>
        /// The window of a few ranks, selected rather than sorted for, which
        /// is as good where no row in it ties another, in it or outside.
        /// </summary>
        private bool TryRankUntied(Span<Entry> span, int start, int end, out ArraySegment<Entry> window)
        {
            var copy = span.ToArray();
            window = new(copy, start, end - start);
            if (end == start)
                return true;
            SelectWindow(copy, start, end, this.order);
            copy.AsSpan(start, end - start).Sort(this.order);
            for (var i = start + 1; i < end; i++)
            {
                if (SortOrderKeys(copy[i - 1].Keys, copy[i].Keys, orderBy) == 0)
                    return false;
            }
            for (var i = 0; i < copy.Length; i++)
            {
                if (i < start ? SortOrderKeys(copy[i].Keys, copy[start].Keys, orderBy) == 0 : i >= end && SortOrderKeys(copy[i].Keys, copy[end - 1].Keys, orderBy) == 0)
                    return false;
            }
            return true;
        }

        private void SiftUp(int index)
        {
            while (index > 0)
            {
                var parent = (index - 1) / 2;
                if (this.order.Compare(this.entries[index], this.entries[parent]) <= 0)
                    return;
                (this.entries[parent], this.entries[index]) = (this.entries[index], this.entries[parent]);
                index = parent;
            }
        }

        private void SiftDown()
        {
            var index = 0;
            while (true)
            {
                var left = (index * 2) + 1;
                if (left >= this.Count)
                    return;
                var largest = this.order.Compare(this.entries[left], this.entries[index]) > 0 ? left : index;
                var right = left + 1;
                if (right < this.Count && this.order.Compare(this.entries[right], this.entries[largest]) > 0)
                    largest = right;
                if (largest == index)
                    return;
                (this.entries[largest], this.entries[index]) = (this.entries[index], this.entries[largest]);
                index = largest;
            }
        }

        /// <summary>
        /// Rearranges <paramref name="span"/> so the rows ranked
        /// <paramref name="start"/> up to (not including) <paramref name="end"/>
        /// sit at those indexes, in no particular order, with every smaller row
        /// before them and every larger one after: partitions narrow to
        /// whichever side holds the whole window, and once a pivot lands inside
        /// it each end is an <see cref="NthElement"/> of its own side.
        /// Selecting the window's end over the whole span and then its start
        /// over everything below the end read those rows twice: a 50-row window
        /// at rank 100,001 of 150k paid for 250k rows rather than 150k
        /// (measured 2026-10-17).
        /// </summary>
        private static void SelectWindow(Span<Entry> span, int start, int end, EntryOrder order)
        {
            var lo = 0;
            var hi = span.Length - 1;
            var passes = (2 * BitOperations.Log2((uint)Math.Max(span.Length, 1))) + 4;
            while (hi - lo > 16 && passes-- > 0)
            {
                if (start == lo)
                {
                    if (end <= hi)
                        NthElement(span[lo..(hi + 1)], end - lo, order);
                    return;
                }
                if (end == hi + 1)
                {
                    NthElement(span[lo..(hi + 1)], start - lo, order);
                    return;
                }

                var i = Partition(span, lo, hi, order);
                if (end <= i)
                {
                    hi = i - 1;
                }
                else if (start > i)
                {
                    lo = i + 1;
                }
                else
                {
                    if (start < i)
                        NthElement(span[lo..i], start - lo, order);
                    if (end <= hi)
                        NthElement(span[(i + 1)..(hi + 1)], end - (i + 1), order);
                    return;
                }
            }

            span[lo..(hi + 1)].Sort(order);
        }

        /// <summary>
        /// Rearranges <paramref name="span"/> so the row ranked
        /// <paramref name="nth"/> sits at that index with every smaller row
        /// before it and every larger one after — Hoare's selection, over a
        /// median-of-three pivot. The order is total, so there are no equal
        /// rows to degrade it; a pass count past twice the depth a balanced
        /// split needs sorts the remaining range instead, which caps the worst
        /// case at a sort's.
        /// </summary>
        private static void NthElement(Span<Entry> span, int nth, EntryOrder order)
        {
            var lo = 0;
            var hi = span.Length - 1;
            var passes = (2 * BitOperations.Log2((uint)span.Length)) + 4;
            while (hi - lo > 16)
            {
                if (passes-- == 0)
                    break;
                var i = Partition(span, lo, hi, order);
                if (i == nth)
                    return;
                if (nth < i)
                    hi = i - 1;
                else
                    lo = i + 1;
            }

            span[lo..(hi + 1)].Sort(order);
        }

        /// <summary>
        /// One Hoare partition of <c>[lo, hi]</c> around a median-of-three
        /// pivot, which lands at the index returned: every row before it is
        /// smaller, every row after it larger.
        /// </summary>
        private static int Partition(Span<Entry> span, int lo, int hi, EntryOrder order)
        {
            var mid = lo + ((hi - lo) / 2);
            if (order.Compare(span[mid], span[lo]) < 0)
                (span[mid], span[lo]) = (span[lo], span[mid]);
            if (order.Compare(span[hi], span[lo]) < 0)
                (span[hi], span[lo]) = (span[lo], span[hi]);
            if (order.Compare(span[hi], span[mid]) < 0)
                (span[hi], span[mid]) = (span[mid], span[hi]);

            // span[lo] <= pivot <= span[hi] now bound both scans.
            var pivot = span[mid];
            (span[mid], span[hi - 1]) = (span[hi - 1], span[mid]);
            var i = lo;
            var j = hi - 1;
            while (true)
            {
                while (order.Compare(span[++i], pivot) < 0)
                {
                }
                while (order.Compare(pivot, span[--j]) < 0)
                {
                }
                if (i >= j)
                    break;
                (span[i], span[j]) = (span[j], span[i]);
            }
            (span[i], span[hi - 1]) = (span[hi - 1], span[i]);
            return i;
        }

        private readonly struct KeyOrder(List<OrderBySpec> orderBy) : IComparer<Entry>
        {
            public int Compare(Entry x, Entry y) => SortOrderKeys(x.Keys, y.Keys, orderBy);
        }

        /// <summary>The total order: ORDER BY keys, then arrival.</summary>
        private readonly struct EntryOrder(List<OrderBySpec> orderBy) : IComparer<Entry>
        {
            public int Compare(Entry x, Entry y)
            {
                var comparison = SortOrderKeys(x.Keys, y.Keys, orderBy);
                return comparison != 0 ? comparison : x.Sequence.CompareTo(y.Sequence);
            }
        }
    }

    /// <summary>
    /// The select-list column each ORDER BY term reads its key from, or -1 for
    /// a term evaluated against the FROM sources: an ordinal names its column,
    /// and a bare unqualified name matching an output alias names that one —
    /// the binding <see cref="ComputeOrderKeys"/> gives a query without
    /// <c>DISTINCT</c>, settled once rather than per row.
    /// </summary>
    private static int[] OrderKeyProjectionColumns(List<OrderBySpec> orderBy, string[] outputColumnNames)
    {
        var columns = new int[orderBy.Count];
        for (var k = 0; k < orderBy.Count; k++)
        {
            var spec = orderBy[k];
            columns[k] = -1;
            if (spec.IsOrdinal)
            {
                columns[k] = spec.Ordinal - 1;
                continue;
            }
            if (!spec.MayNameAlias)
                continue;
            var term = spec.Expr;
            while (term is Parenthesized { Wrapped: var inner })
                term = inner;
            if (term is not Reference { ReferencedName: { ImmediateQualifier: null } name })
                continue;
            for (var j = 0; j < outputColumnNames.Length; j++)
            {
                if (name.LeafIs(outputColumnNames[j]))
                {
                    columns[k] = j;
                    break;
                }
            }
        }
        return columns;
    }

    /// <summary>
    /// <paramref name="orderBy"/> with the select list's expression in place of
    /// each term that is its ordinal or its alias, which a name means before it
    /// means a source's column.
    /// </summary>
    private static List<OrderBySpec> SortedExpressions(List<OrderBySpec> orderBy, List<Expression> expressions, string[] outputColumnNames)
    {
        var projected = OrderKeyProjectionColumns(orderBy, outputColumnNames);
        if (Array.TrueForAll(projected, static column => column < 0))
            return orderBy;
        var terms = new List<OrderBySpec>(orderBy);
        for (var i = 0; i < projected.Length; i++)
        {
            if (projected[i] >= 0)
                terms[i] = OrderBySpec.FromExpression(Peel(expressions[projected[i]]), orderBy[i].Descending);
        }
        return terms;
    }

    /// <summary>
    /// The rank one past the last row a sorted result returns, out of
    /// <paramref name="count"/> ranked rows: the offset plus the <c>TOP</c> or
    /// <c>FETCH</c> count, a <c>PERCENT</c> of the whole, or every row.
    /// </summary>
    private static int RankWindowEnd(TopSpec top, int? offsetCount, int? fetchCount, int count)
    {
        var end = top.Percent is { } percent ? (long)Math.Ceiling(count * percent.Value / 100.0)
            : (top.Count ?? fetchCount) is { } take ? (long)(offsetCount ?? 0) + take
            : count;
        return (int)Math.Min(end, count);
    }

    /// <summary>
    /// The ranking a sorted result's rows go through, all of them handed to it:
    /// real's <c>TOP</c> sort where a <c>TOP</c> or <c>OFFSET</c> and
    /// <c>FETCH</c> written as constants reach no further than
    /// <see cref="RunSort.MaxTopRows"/> rows, a sort of every row otherwise,
    /// which <c>TOP (@n)</c>, <c>WITH TIES</c> and <c>PERCENT</c> take too
    /// (probed 2026-12-26 against SQL Server 2025).
    /// </summary>
    /// <remarks>With <paramref name="arrivalTies"/> rows of equal keys keep the order they come in: one sort of real's has put them in it.</remarks>
    private static TopRows<T> RankingFor<T>(List<OrderBySpec> orderBy, TopSpec top, int? offsetCount, int? fetchCount, bool arrivalTies = false)
    {
        var bound = (top.Count ?? fetchCount) is { } take ? (long)(offsetCount ?? 0) + take : long.MaxValue;
        var topSort = !arrivalTies && top is { ConstantLimits: true, RequiresBuffering: false } && bound is > 0 and <= RunSort.MaxTopRows;
        return new(top.Percent is null && bound <= TopRowsHeapMaxRows ? (int)Math.Max(bound, 1) : int.MaxValue, orderBy, top.WithTies, topSort, arrivalTies);
    }

    /// <summary>Whether the WHERE leaves each of the ORDER BY's columns one value, which leaves real nothing to sort.</summary>
    private static bool OrdersByOneValue(FromSource source, List<OrderBySpec> orderBy, List<BooleanExpression> excluders)
    {
        if (excluders.Count == 0 || source.LateralPlan is not null || source.BackingTable is null)
            return false;
        var conjuncts = new List<BooleanExpression>();
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        var pins = CollectSingleValuePins(source, conjuncts);
        return pins.Count != 0 && orderBy.TrueForAll(spec => spec.Expr is { } key && TryIdentifyIndexableColumn(source, key, out var ordinal) && pins.ContainsKey(ordinal));
    }

    /// <summary>
    /// The index of the first source real reads for the ORDER BY's order,
    /// forward (1) or backward (-1), and so has nothing to sort in what the query
    /// joins to it; 0 for a sort.
    /// </summary>
    private static (ScannedIndex? Index, int Direction) IndexInOrder(FromSource[] sources, List<OrderBySpec> orderBy, long rowsWanted)
    {
        if (sources is [{ LateralPlan.SeekShape: { PassesRowsOn: true, Sources: [{ LateralPlan: null } read], Joins: [], Filters: [], Projections: { Length: > 0 } projections } }])
            return IndexBeneath(sources[0], read, projections, orderBy, rowsWanted);
        if (sources[0] is not { BackingTable: { } table, LateralPlan: null })
            return default;
        var columns = new int[orderBy.Count];
        for (var i = 0; i < columns.Length; i++)
        {
            if (orderBy[i].Expr is not Reference key || (sources.Length > 1 && FindSourceColumn(sources, key.ReferencedName).SourceIndex != 0) || !TryIdentifyIndexableColumn(sources[0], key, out columns[i]))
                return default;
        }
        return IndexInOrder(table, sources[0].ReadColumns, columns, orderBy.ConvertAll(static spec => spec.Descending), Math.Min(rowsWanted, table.Heap.RowCount));
    }

    /// <summary>
    /// <see cref="IndexInOrder(FromSource[], List{OrderBySpec}, long)"/> of a
    /// view, CTE or derived table that is no more than a select list over the
    /// one table it <paramref name="read"/>s, which real merges with the query
    /// around it: where the index is the one the body scans by itself
    /// (<see cref="CoveringIndex"/>), and its rows so arrive in that order.
    /// </summary>
    private static (ScannedIndex? Index, int Direction) IndexBeneath(FromSource body, FromSource read, Expression?[] projections, List<OrderBySpec> orderBy, long rowsWanted)
    {
        if (read is not { BackingTable: { } table, HeapPlan: not null, ReadColumns: not null } || NamesIndex(read, out _) || table.Heap.RowCount > RunSort.MaxRows)
            return default;
        var columns = new int[orderBy.Count];
        for (var i = 0; i < columns.Length; i++)
        {
            if (orderBy[i].Expr is not Reference key || FindSourceColumn([body], key.ReferencedName) is not (0, var column)
                || column >= projections.Length || projections[column] is not { } projected || !TryIdentifyIndexableColumn(read, Peel(projected), out columns[i]))
            {
                return default;
            }
        }
        var found = IndexInOrder(table, read.ReadColumns, columns, orderBy.ConvertAll(static spec => spec.Descending), Math.Min(rowsWanted, table.Heap.RowCount));
        return found.Index is { } index && CoveringIndex(read, table, []) is { } scanned
            && scanned.Ordinals.AsSpan().SequenceEqual(index.Ordinals) && scanned.Directions.AsSpan().SequenceEqual(index.Directions) ? found : default;
    }

    private static bool LimitsAreConstant(params ReadOnlySpan<Expression?> limits)
    {
        foreach (var limit in limits)
        {
            if (limit is { IsWrittenConstant: false })
                return false;
        }
        return true;
    }

    /// <summary>Whether <paramref name="expression"/> draws a <c>NEXT VALUE FOR</c> anywhere in it.</summary>
    private static bool DrawsNextValue(ExpressionNode expression)
    {
        var draws = false;
        expression.Walk(ref draws, static (visited, _, ref draws) =>
        {
            draws |= visited is NextValueFor;
            return !draws;
        });
        return draws;
    }

    /// <summary>
    /// A sorted projection without <c>DISTINCT</c>: ranks the rows the WHERE
    /// keeps by their ORDER BY keys alone, then projects only the rows the
    /// <c>TOP</c> / <c>OFFSET</c> / <c>FETCH</c> window returns — real's
    /// plan, whose select list is computed above its Sort and Top, so an
    /// expression that would raise on a row outside the window never runs
    /// (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A key naming a select-list column (by ordinal or alias) evaluates that
    /// column for every row, as real's sort key must, and the projection
    /// reuses the value — so a <c>NEWID()</c> the rows sort by is the one
    /// they return.
    /// </para>
    /// <para>
    /// The window bound, where it is known before the scan (anything but
    /// <c>PERCENT</c>, which reads the row count), sizes the
    /// <see cref="TopRows{T}"/>: within <see cref="TopRowsHeapMaxRows"/> it is a
    /// heap copying only the rows it admits, otherwise every row is buffered
    /// as its tuple and keys and the window is selected at the end.
    /// </para>
    /// </remarks>
    private static IEnumerable<SqlValue[]> ProjectSorted(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        string[] outputColumnNames,
        List<OrderBySpec> orderBy,
        TopSpec top,
        int? offsetCount,
        int? fetchCount,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var offset = offsetCount ?? 0;
        var sortedBy = SortedExpressions(orderBy, expressions, outputColumnNames);
        // Rows an index gives come as they are, or, read backward, ties in the
        // reverse of it.
        var direction = IndexInOrder(sources, sortedBy, excluders.Count == 0 && (top.Count ?? fetchCount) is { } wanted ? (long)offset + wanted : long.MaxValue).Direction;
        if (direction < 0 && sources.Length > 1)
            direction = 0;
        var selection = RankingFor<(byte[]?[]? Tuple, SqlValue[]? Projected)>(orderBy, top, offsetCount, fetchCount,
            arrivalTies: direction != 0 || sources is [{ LateralPlan.SortsDistinct: true }] || (sources.Length == 1 && OrdersByOneValue(sources[0], sortedBy, excluders)));

        var keyColumns = OrderKeyProjectionColumns(orderBy, outputColumnNames);
        var keyOfColumn = new int[expressions.Count];
        Array.Fill(keyOfColumn, -1);
        for (var k = keyColumns.Length - 1; k >= 0; k--)
        {
            if (keyColumns[k] >= 0)
                keyOfColumn[keyColumns[k]] = k;
        }

        // A NEXT VALUE FOR (legal here under its own OVER) draws once per row,
        // deduplicated across a row's references by the row stamp, so a
        // select list reading one is projected whole while its row is read.
        var projectEagerly = expressions.Exists(DrawsNextValue);

        // Hoisted per-row resolution scaffolding — see ProjectStreaming.
        var memo = new SourceColumnMemo();
        var currentTuple = default(byte[]?[])!;
        Func<MultiPartName, SqlValue> resolveSource = null!;
        resolveSource = name => ResolveAcrossTuple(sources, currentTuple, name, batch, outerResolver, memo);
        var rowRuntime = new RuntimeContext(resolveSource, batch);

        // Keys go into reused scratch, copied only for a row the selection takes.
        var keys = new SqlValue[orderBy.Count];
        var (sequence, read) = (0, 0);
        // The sort reads every row before the first leaves it, so an error any
        // row raises here precedes every INSERT identity draw.
        try
        {
            foreach (var tuple in EnumerateJoinedRows(sources, joins, batch, outerResolver))
            {
                currentTuple = tuple;
                read++;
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

                batch.BumpRowStamp();
                SqlValue[]? projected = null;
                if (projectEagerly)
                {
                    projected = new SqlValue[expressions.Count];
                    for (var i = 0; i < projected.Length; i++)
                        projected[i] = expressions[i].Run(rowRuntime);
                }
                for (var k = 0; k < keys.Length; k++)
                {
                    var column = keyColumns[k];
                    keys[k] = column < 0 ? orderBy[k].Expr!.Run(rowRuntime)
                        : projected is not null ? projected[column]
                        : keyOfColumn[column] < k ? keys[keyOfColumn[column]]
                        : expressions[column].Run(rowRuntime);
                }

                var admission = selection.Classify(keys, sequence);
                if (admission != TopRowAdmission.Rejected)
                    selection.Add(admission, (projected is null ? [.. tuple] : null, projected), [.. keys], sequence);
                sequence += direction < 0 ? -1 : 1;
            }
        }
        catch (SimulatedSqlException sortInputError)
        {
            sortInputError.RaisedInRowProjection = false;
            throw;
        }

        // The work table STATISTICS IO lists is a full sort's; a small TOP /
        // FETCH with no OFFSET is a Top N Sort, which lists none.
        if (TopNHeapCap(orderBy, distinct: false, top, offsetCount, fetchCount) is null)
            NoteSortWorktable(batch, sources, orderBy, expressions);

        // A body sorted within the statement isn't what assigns.
        if (batch.CurrentStatement.AssigningSort is { } assigning && ReferenceEquals(expressions[0], assigning.Assignments[0]))
            batch.CurrentStatement.AssignsAtEnd = assigning.Computes(read, selection.Count, narrowed: sources is not [{ LateralPlan: null, Seeks: false }]);

        foreach (var entry in selection.Rank(offset, RankWindowEnd(top, offsetCount, fetchCount, selection.Count)))
        {
            if (entry.Payload.Projected is { } eager)
            {
                yield return eager;
                continue;
            }

            currentTuple = entry.Payload.Tuple!;
            batch.BumpRowStamp();
            var projected = new SqlValue[expressions.Count];
            try
            {
                for (var i = 0; i < projected.Length; i++)
                    projected[i] = keyOfColumn[i] >= 0 ? entry.Keys[keyOfColumn[i]] : expressions[i].Run(rowRuntime);
            }
            catch (SimulatedSqlException projectionError)
            {
                // Above the sort, as real's projection is.
                projectionError.RaisedInRowProjection = true;
                batch.FailingRowIdentity?.Read(expressions, rowRuntime);
                throw;
            }
            yield return projected;
        }
    }
}
