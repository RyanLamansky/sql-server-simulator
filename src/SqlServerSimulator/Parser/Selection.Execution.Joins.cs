using System.Diagnostics.CodeAnalysis;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Multi-source FROM enumeration: cross-product / join row stream and the
/// per-row column resolver. INNER / LEFT / CROSS / CROSS APPLY / OUTER
/// APPLY stream through the same operator pipeline; RIGHT / FULL
/// materialize the right source and track a matched bitmap to emit
/// unmatched-right rows after upstream is exhausted. A derived-table
/// right side for RIGHT / FULL executes once against the enclosing-scope
/// resolver (not the joined-tuple resolver), so outer correlation works
/// but lateral correlation to the left side fails at parse time.
/// </summary>
internal sealed partial class Selection
{
    /// <summary>
    /// Resolves a column reference against a row tuple of byte[] slots
    /// (one per FROM source). A null slot indicates a NULL-filled side
    /// of an outer join — LEFT-fill at <c>tuple[s]==null</c> when
    /// <c>s</c> is the right of a LEFT JOIN, RIGHT-fill / FULL-fill at
    /// any prior slot when emitting an unmatched-right row — and the
    /// reference reads as a typed NULL.
    /// Falls through to the outer-scope resolver when no local source matches.
    /// </summary>
    private static SqlValue ResolveAcrossTuple(
        FromSource[] sources,
        byte[]?[] tuple,
        MultiPartName name,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        SourceColumnMemo memo)
    {
        var (s, c) = memo.Find(sources, name);
        if (s < 0)
        {
            // Below -1 is a row locator (see RowLocator), which shares the
            // outer-scope branch so an ordinary column pays no test for it.
            if (s != -1)
                return RowLocator.Resolve(sources, tuple, s, c, batch);

            // The runtime counterpart of ResolveColumnTypeAcrossSources's split:
            // a name no scope binds is Msg 4104 when its qualifier names none of
            // them and Msg 207 otherwise. This is the site a deferred binding
            // reaches — an ORDER BY term resolved per row, most visibly.
            return outerResolver is not null
                ? outerResolver(name)
                : throw UnresolvedNameError(sources, name);
        }

        return ReadSourceColumn(sources, tuple, s, c, batch, outerResolver, memo);
    }

    /// <summary>
    /// Column <paramref name="column"/> of source <paramref name="slot"/> in
    /// <paramref name="tuple"/>: a typed NULL for a NULL-extended slot, a
    /// column the reader evaluates itself run over the slot's row
    /// (<see cref="FromSource.DeferredColumns"/>), and otherwise the stored or
    /// computed value.
    /// </summary>
    internal static SqlValue ReadSourceColumn(FromSource[] sources, byte[]?[] tuple, int slot, int column, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, SourceColumnMemo? memo)
    {
        var bytes = tuple[slot];
        var source = sources[slot];
        if (bytes is null)
            return SqlValue.Null(source.Columns[column].Type);
        return source.DeferredColumns is { } deferred && deferred[column] is { } evaluated
            ? evaluated.Evaluate(sources, tuple, slot, batch, outerResolver, memo)
            : DecodeOrCompute(source, column, bytes, batch);
    }

    /// <summary>
    /// Yields the cross-product / join row stream as a sequence of
    /// <c>byte[]?[]</c> tuples, one byte[] per source (null slots
    /// indicate NULL-filled outer-join sides). The same array instance
    /// is reused across yields for efficiency — consumers must finish
    /// reading each tuple (typically by projecting / encoding the row)
    /// before advancing the enumerator.
    /// </summary>
    /// <remarks>
    /// The driver is a fold over <paramref name="joins"/>: a leftmost
    /// rowset enumerator is constructed for <c>sources[0]</c>, then each
    /// join wraps the rowset in an operator that fills its slot per
    /// upstream tuple. INNER / LEFT / CROSS / CROSS APPLY / OUTER APPLY
    /// stream one upstream tuple at a time; RIGHT / FULL materialize
    /// <c>sources[level].Rows</c> (or, for a derived-table right side,
    /// the lateral plan executed once with the enclosing-scope
    /// <paramref name="outerResolver"/>) and track a matched bitmap
    /// across the entire upstream iteration so unmatched right rows can
    /// be emitted (with NULL-filled left slots) after upstream is
    /// exhausted.
    /// </remarks>
    internal static IEnumerable<byte[]?[]> EnumerateJoinedRows(
        FromSource[] sources,
        JoinSpec[] joins,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var tuple = new byte[]?[sources.Length];

        // A source-less SELECT reads one synthesized row — the row real's
        // `SELECT COUNT(*)` counts and its WHERE filters. The tuple carries no
        // slots, so every name in the query resolves through the outer scope
        // (or is Msg 207), exactly as the constant-row path resolves them.
        if (sources.Length == 0)
            return [tuple];

        var memo = new SourceColumnMemo();

        // One cached delegate per enumeration, NOT a local function converted
        // per call: the conversion allocates a fresh delegate every time, once
        // per column resolution per row, which was the single largest
        // allocation source of scan-bound queries (41% of bytes in the
        // allocation profile).
        SqlValue resolve(MultiPartName name) => ResolveAcrossTuple(sources, tuple, name, batch, outerResolver, memo);

        var rows = EnumerateFoldRange(sources, joins, 0, sources.Length, tuple, batch, resolve, outerResolver);
        if (sources.Length > 1)
        {
            foreach (var source in sources)
            {
                if (source.VolatileRefresh is not null)
                    return RedrawVolatileColumns(rows, sources, batch);
            }
        }
        return rows;
    }

    /// <summary>
    /// Draws each joined source's per-call-varying columns afresh for every
    /// output row, as real does for a body it merges into the reading query
    /// (see <see cref="VolatileProjection"/>): the row a source produced may
    /// pair with many rows of the others, and each pairing reads its own
    /// value. A single-source read is left alone, since there each body row is
    /// one output row already.
    /// </summary>
    private static IEnumerable<byte[]?[]> RedrawVolatileColumns(IEnumerable<byte[]?[]> rows, FromSource[] sources, BatchContext batch)
    {
        foreach (var tuple in rows)
        {
            for (var s = 0; s < sources.Length; s++)
            {
                if (sources[s].VolatileRefresh is { } drawn && tuple[s] is { } row)
                    tuple[s] = drawn.Refresh(row, sources[s].StoredSchema, batch);
            }
            yield return tuple;
        }
    }

    /// <summary>
    /// Folds a contiguous slot range <c>[start, start + count)</c> of the flat
    /// source array into a joined row stream — the whole FROM at the top level
    /// (<c>start = 0</c>, <c>count = sources.Length</c>), and each parenthesized
    /// join group's interior when materialized as a unit. The leftmost slot of
    /// the range drives; each subsequent level applies its join, and a level
    /// whose <see cref="JoinSpec.GroupCount"/> exceeds 1 recurses through
    /// <see cref="GroupJoin"/> over its own sub-range.
    /// </summary>
    private static IEnumerable<byte[]?[]> EnumerateFoldRange(
        FromSource[] sources,
        JoinSpec[] joins,
        int start,
        int count,
        byte[]?[] tuple,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var rowset = EnumerateLeftmost(sources[start], tuple, start, batch, outerResolver);
        var level = start + 1;
        var end = start + count;
        while (level < end)
        {
            var join = joins[level - 1];
            if (join.GroupCount > 1)
            {
                rowset = join.RunsPerLeftRow
                    ? GroupApply(rowset, sources, joins, join, tuple, start, level, batch, resolve, outerResolver)
                    : GroupJoin(rowset, sources, joins, join, tuple, start, level, batch, resolve, outerResolver);
                level += join.GroupCount;
            }
            else
            {
                rowset = ApplyJoin(rowset, sources, join, tuple, start, level, batch, resolve, outerResolver);
                level++;
            }
        }
        return rowset;
    }

    /// <summary>
    /// Drives the leftmost slot of a fold range (<paramref name="slot"/>): its
    /// rows directly for a base / view / system table, or its
    /// <see cref="FromSource.LateralPlan"/> executed once with the
    /// enclosing-scope <paramref name="outerResolver"/> (the only correlation
    /// available at a fold range's outermost level, the left rows of an applied
    /// group's among it). Writes the slot on each yield.
    /// </summary>
    private static IEnumerable<byte[]?[]> EnumerateLeftmost(
        FromSource source,
        byte[]?[] tuple,
        int slot,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var rows = source.LateralPlan is { } plan
            ? plan.Execute(batch, outerResolver).RowBytes
            : source.RowsFor(batch);
        foreach (var row in rows)
        {
            // Every row any statement reads passes through a fold's leftmost
            // slot, whatever produced it (a scan, a seek, a derived table, a
            // generator), so this one poll bounds how long a single-source
            // statement's row loop runs on after a cancel; the join operators
            // poll each row a level reads from its left.
            batch.PollCancellation();
            tuple[slot] = row;
            yield return tuple;
        }
        tuple[slot] = null;
    }

    /// <summary>
    /// Joins the accumulated <paramref name="left"/> spine against a
    /// parenthesized join group spanning the
    /// <see cref="JoinSpec.GroupCount"/> slots from <paramref name="start"/>
    /// as a unit. The group is materialized once
    /// (its interior fold is uncorrelated to the left, matching SQL Server's
    /// grammar-grouping semantics) into a list of per-slot-range snapshots,
    /// then nested-loop joined per <paramref name="join"/>'s kind. An outer-join
    /// miss NULL-fills every slot in the range (both group members read as
    /// typed NULL); RIGHT / FULL emit unmatched group rows with the whole left
    /// spine NULL-filled. The equi-join fast path is intentionally bypassed for
    /// group joins — correctness over a rare, typically tiny shape.
    /// </summary>
    private static IEnumerable<byte[]?[]> GroupJoin(
        IEnumerable<byte[]?[]> left,
        FromSource[] sources,
        JoinSpec[] joins,
        JoinSpec join,
        byte[]?[] tuple,
        int first,
        int start,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var count = join.GroupCount;

        // Materialize the group's interior rows up front, snapshotting the
        // group's slot range out of the shared tuple (the byte[] row values are
        // immutable; only the tuple container is reused).
        var groupRows = new List<byte[]?[]>();
        foreach (var _ in EnumerateFoldRange(sources, joins, start, count, tuple, batch, resolve, outerResolver))
        {
            var snapshot = new byte[]?[count];
            Array.Copy(tuple, start, snapshot, 0, count);
            groupRows.Add(snapshot);
        }
        for (var s = start; s < start + count; s++)
            tuple[s] = null;

        var predicate = join.OnPredicate;
        var runtime = new RuntimeContext(resolve, batch);
        var emitUnmatchedLeft = join.Kind is JoinKind.Left or JoinKind.Full or JoinKind.OuterApply;
        var emitUnmatchedRight = join.Kind is JoinKind.Right or JoinKind.Full;
        var matched = new bool[groupRows.Count];

        foreach (var _ in left)
        {
            batch.ThrowIfCancelled();
            var leftMatched = false;
            for (var i = 0; i < groupRows.Count; i++)
            {
                WriteGroupSlots(tuple, start, groupRows[i]);
                if (predicate is null || predicate.Run(runtime) == true)
                {
                    matched[i] = true;
                    leftMatched = true;
                    yield return tuple;
                }
            }
            for (var s = start; s < start + count; s++)
                tuple[s] = null;
            if (!leftMatched && emitUnmatchedLeft)
                yield return tuple;
        }

        if (emitUnmatchedRight)
        {
            for (var s = first; s < start; s++)
                tuple[s] = null;
            for (var i = 0; i < groupRows.Count; i++)
            {
                if (matched[i])
                    continue;
                WriteGroupSlots(tuple, start, groupRows[i]);
                yield return tuple;
            }
            for (var s = start; s < start + count; s++)
                tuple[s] = null;
        }
    }

    /// <summary>
    /// Applies a parenthesized join group to each row of the
    /// <paramref name="left"/> spine: <c>a CROSS APPLY (b JOIN c ON c.k = a.k)</c>,
    /// whose interior reads the row it is applied to in its <c>ON</c>s, its
    /// bodies and its functions' arguments, and so is joined anew for each, but
    /// for one that reads what an earlier row had
    /// (<see cref="UncorrelatedSubqueryCache"/>), a group within a group being
    /// asked for the same few values many times over. An <c>OUTER APPLY</c>
    /// keeps a left row the group has none for, every slot of the group NULL.
    /// </summary>
    private static IEnumerable<byte[]?[]> GroupApply(
        IEnumerable<byte[]?[]> left,
        FromSource[] sources,
        JoinSpec[] joins,
        JoinSpec join,
        byte[]?[] tuple,
        int first,
        int start,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        const int MaxKept = 10_000;
        var runtime = new RuntimeContext(OutsideResolver(sources, tuple, first, start, batch, resolve, outerResolver), batch);
        // Past the group's own sources, by way of what notes the names asked for.
        var past = runtime.ResolveColumn;
        SqlValue ReadOutside(MultiPartName name) => past(name);
        // One delegate of each: a conversion makes another.
        Func<MultiPartName, SqlValue> outside = ReadOutside;
        var group = sources[start..(start + join.GroupCount)];
        var (found, memo) = (new SourceColumnMemo(), new SourceColumnMemo());
        SqlValue ReadInside(MultiPartName name)
        {
            if (RowLocator.IsLocatorName(name))
                return resolve(name);
            var (s, c) = found.Find(group, name);
            return s < 0 ? past(name) : ReadSourceColumn(sources, tuple, start + s, c, batch, outside, memo);
        }

        Func<MultiPartName, SqlValue> inside = ReadInside;
        foreach (var _ in left)
        {
            batch.ThrowIfCancelled();
            var any = false;
            var earlier = UncorrelatedSubqueryCache.Open(runtime, join, replaysByKey: true);
            if (earlier.Result is List<byte[]?[]> kept)
            {
                foreach (var row in kept)
                {
                    WriteGroupSlots(tuple, start, row);
                    any = true;
                    yield return tuple;
                }
            }
            else
            {
                past = earlier.ResolverFor(runtime);
                var keeping = earlier.Probe is null ? null : new List<byte[]?[]>();
                foreach (var __ in EnumerateFoldRange(sources, joins, start, join.GroupCount, tuple, batch, inside, outside))
                {
                    if (keeping?.Count == MaxKept)
                        keeping = null;
                    keeping?.Add(tuple[start..(start + join.GroupCount)]);
                    any = true;
                    yield return tuple;
                }
                if (earlier.Probe is { } probe)
                {
                    if (keeping is null)
                        UncorrelatedSubqueryCache.RunPerRow(batch, join);
                    else
                        UncorrelatedSubqueryCache.Store(runtime, join, probe, keeping, (keeping.Count, 0));
                }
            }
            for (var s = start; s < start + join.GroupCount; s++)
                tuple[s] = null;
            if (!any && join.Kind == JoinKind.OuterApply)
                yield return tuple;
        }
    }

    private static void WriteGroupSlots(byte[]?[] tuple, int start, byte[]?[] snapshot)
    {
        for (var j = 0; j < snapshot.Length; j++)
            tuple[start + j] = snapshot[j];
    }

    /// <summary>
    /// True when any join's right operand is a parenthesized join group
    /// (<see cref="JoinSpec.GroupCount"/> &gt; 1). Such queries go through the
    /// group-aware nested-loop fold and bypass the flat left-deep optimizations
    /// (comma→equi rewrite, index-seek narrowing, ordered-scan elimination),
    /// which assume one source per join level.
    /// </summary>
    internal static bool ContainsJoinGroup(JoinSpec[] joins)
    {
        foreach (var join in joins)
        {
            if (join.GroupCount > 1)
                return true;
        }
        return false;
    }

    private static IEnumerable<byte[]?[]> ApplyJoin(
        IEnumerable<byte[]?[]> left,
        FromSource[] sources,
        JoinSpec join,
        byte[]?[] tuple,
        int first,
        int level,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var right = sources[level];
        if (join.Ahead is { } ahead)
            left = PassingAhead(left, ahead, batch, resolve);
        if (right.SeesFrom >= 0 && right.LateralPlan is not null)
            resolve = OutsideResolver(sources, tuple, first, level, batch, resolve, outerResolver);
        // Equi-join fast path: when the ON predicate carries at least one
        // `left.col = right.col` conjunct, hash the right source by the
        // equality keys and probe per left row — O(L + R) instead of the
        // nested loop's O(L × R). Falls back to the streaming nested-loop
        // operators for non-equi ON predicates, lateral / derived-table right
        // sides, and CROSS / APPLY (none of which can be hashed).
        var equiPlan = join.Kind is JoinKind.Inner or JoinKind.Left or JoinKind.Right or JoinKind.Full
            ? TryPlanEquiJoin(join, sources, level, batch)
            : null;
        // A key converted from the source's own text is one a test of that
        // source goes ahead of, where a seek would convert the whole column.
        if (join.Own is not null && equiPlan is { Keys: var keys } && Array.Exists(keys, key => SqlType.IsStringCategory(right.Columns[key.RightOrdinal].Type) && !SqlType.IsStringCategory(key.Common)))
        {
            JoinDiagnostics.Sink?.Add($"{join.Kind}:HashMatch(keys={keys.Length},residual={equiPlan.Residual.Length})");
            return HashEquiJoin(left, Passing(right, join.Own), equiPlan, tuple, level, batch, resolve, emitUnmatchedLeft: join.Kind is JoinKind.Left or JoinKind.Full, emitUnmatchedRight: join.Kind is JoinKind.Right or JoinKind.Full, first);
        }
        if (equiPlan is null && join.Kind is JoinKind.Inner or JoinKind.Left && TryPlanDisjunctiveJoin(join, sources, level, batch) is { } disjunctive)
        {
            JoinDiagnostics.Sink?.Add($"{join.Kind}:HashMatch(disjuncts={disjunctive.Length})");
            return CandidateHashJoin(left, Passing(right, join.Own), disjunctive, join, tuple, level, batch, resolve, emitUnmatchedLeft: join.Kind == JoinKind.Left);
        }
        if (equiPlan is null && join.Kind is JoinKind.Inner or JoinKind.Left && TryPlanComputedJoin(join, sources, level, batch) is { } computed)
        {
            JoinDiagnostics.Sink?.Add($"{join.Kind}:HashMatch(computed)");
            return CandidateHashJoin(left, Passing(right, join.Own), [[computed]], join, tuple, level, batch, resolve, emitUnmatchedLeft: join.Kind == JoinKind.Left);
        }
        if (equiPlan is null && join is { Kind: JoinKind.Inner or JoinKind.Left, OnPredicate: { } on } && BoundsALeadingKey(right, on, batch))
            return RangeSeekJoin(left, right, on, join.Kind, tuple, level, batch, resolve);
        // INNER / LEFT equi-joins decide hash-vs-seek dynamically inside
        // EquiJoinSeekOrHash (which logs its own strategy); only the other
        // paths' strategy is fixed here.
        if (equiPlan is null)
            JoinDiagnostics.Sink?.Add($"{join.Kind}:NestedLoops");
        else if (join.Kind is JoinKind.Right or JoinKind.Full)
            JoinDiagnostics.Sink?.Add($"{join.Kind}:HashMatch(keys={equiPlan.Keys.Length},residual={equiPlan.Residual.Length})");
        return (join.Kind, equiPlan) switch
        {
            (JoinKind.Inner, { } p) => EquiJoinSeekOrHash(left, right, p, join, tuple, level, batch, resolve, emitUnmatchedLeft: false, sources[0].DrivesPage),
            (JoinKind.Left, { } p) => EquiJoinSeekOrHash(left, right, p, join, tuple, level, batch, resolve, emitUnmatchedLeft: true, sources[0].DrivesPage),
            (JoinKind.Right, { } p) => HashEquiJoin(left, right, p, tuple, level, batch, resolve, emitUnmatchedLeft: false, emitUnmatchedRight: true, first),
            (JoinKind.Full, { } p) => HashEquiJoin(left, right, p, tuple, level, batch, resolve, emitUnmatchedLeft: true, emitUnmatchedRight: true, first),
            (JoinKind.Inner or JoinKind.Cross or JoinKind.CrossApply, _) => InnerOrCross(left, right, join, tuple, level, batch, resolve),
            (JoinKind.Left or JoinKind.OuterApply, _) => LeftOrOuterApply(left, right, join, tuple, level, batch, resolve),
            (JoinKind.Right, _) => RightOuterJoin(left, right, join, tuple, first, level, batch, resolve, outerResolver),
            (JoinKind.Full, _) => FullOuterJoin(left, right, join, tuple, first, level, batch, resolve, outerResolver),
            _ => throw new NotSupportedException($"Unknown JoinKind {join.Kind}"),
        };

        FromSource Passing(FromSource source, BooleanExpression[]? own) =>
            own is null ? source : source.WithFilteredRows(PrefilteredRows(source, own, batch, outerResolver, probeRows: int.MaxValue));
    }

    /// <summary>
    /// An <c>APPLY</c>'s right side over one enumeration of its join: its rows
    /// kept by the values it read of the left row, or for good when it read
    /// none, for a later left row that reads the same (see
    /// <see cref="UncorrelatedSubqueryCache"/>) — a multi-statement function
    /// called with three values over a thousand rows runs three times, as real's
    /// spool has it.
    /// </summary>
    private sealed class AppliedRows
    {
        /// <summary>The most rows one run's result keeps, and how many values a row counts as among what a site keeps.</summary>
        private const int MaxRows = 10_000, RowWeight = 4;

        private object? entry;

        /// <summary>The rows <paramref name="plan"/> gives for the left row <paramref name="runtime"/> reads.</summary>
        public IEnumerable<byte[]> For(Selection plan, RuntimeContext runtime)
        {
            var memo = UncorrelatedSubqueryCache.OpenEntry(runtime, this.entry, replaysByKey: true);
            return memo.Result is List<byte[]> kept ? kept
                : memo.Probe is { } probe ? this.Keeping(plan, runtime, probe)
                : plan.Execute(runtime.Batch, runtime.ResolveColumn).RowBytes;
        }

        // Filed only once the reader has taken every row.
        private IEnumerable<byte[]> Keeping(Selection plan, RuntimeContext runtime, OuterRowProbe probe)
        {
            List<byte[]>? kept = [];
            foreach (var row in plan.Execute(runtime.Batch, probe.Resolver).RowBytes)
            {
                if (kept?.Count == MaxRows)
                    kept = null;
                kept?.Add(row);
                yield return row;
            }
            this.entry = UncorrelatedSubqueryCache.Settle(runtime, this.entry, probe, kept, ((kept?.Count ?? 0) * RowWeight, 0));
        }
    }

    /// <summary>
    /// What the right side of the <c>APPLY</c> at <paramref name="level"/> finds
    /// a name through: the sources it sees, then the enclosing queries — never
    /// itself or a source written after it, which an enclosing query's may
    /// share its alias with, as in <c>u CROSS APPLY f(s.a) s</c> in a subquery
    /// over <c>s</c>. That is <paramref name="resolve"/> where no such source
    /// is before it. Those before <paramref name="first"/> are the left side of
    /// a group the <c>APPLY</c> stands in, which <paramref name="outerResolver"/>
    /// reads.
    /// </summary>
    private static Func<MultiPartName, SqlValue> OutsideResolver(
        FromSource[] sources,
        byte[]?[] tuple,
        int first,
        int level,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        if (outerResolver is null)
            return resolve;
        var (own, seesFrom) = (sources[level].WrittenPlace, sources[level].SeesFrom);
        var seen = new List<FromSource>(level);
        var places = new List<int>(level);
        for (var s = first; s < level; s++)
        {
            if (seesFrom < 0 || (sources[s].WrittenPlace >= seesFrom && sources[s].WrittenPlace < own))
            {
                seen.Add(sources[s]);
                places.Add(s);
            }
        }
        FromSource[] visible = [.. seen];
        var (found, memo) = (new SourceColumnMemo(), new SourceColumnMemo());
        return name =>
        {
            // A row locator says which source it is of itself.
            if (RowLocator.IsLocatorName(name))
                return resolve(name);
            var (s, c) = found.Find(visible, name);
            return s < 0 ? outerResolver(name) : ReadSourceColumn(sources, tuple, places[s], c, batch, outerResolver, memo);
        };
    }

    /// <summary>
    /// INNER JOIN (with ON), CROSS JOIN (no ON), and CROSS APPLY (no ON,
    /// lateral right): for each upstream tuple iterate right rows (or
    /// re-execute the lateral plan), check ON when present, yield matches.
    /// Upstream tuples with no match are silently dropped.
    /// </summary>
    private static IEnumerable<byte[]?[]> InnerOrCross(
        IEnumerable<byte[]?[]> left,
        FromSource right,
        JoinSpec join,
        byte[]?[] tuple,
        int level,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve)
    {
        var applied = join.Kind is JoinKind.CrossApply or JoinKind.OuterApply ? new AppliedRows() : null;
        foreach (var _ in left)
        {
            batch.ThrowIfCancelled();
            var rows = right.LateralPlan is not { } plan ? right.RowsFor(batch)
                : applied is null ? plan.Execute(batch, resolve).RowBytes
                : applied.For(plan, new RuntimeContext(resolve, batch));
            foreach (var row in rows)
            {
                tuple[level] = row;
                if (join.OnPredicate is null || join.OnPredicate.Run(new RuntimeContext(resolve, batch)) == true)
                    yield return tuple;
            }
            tuple[level] = null;
        }
    }

    /// <summary>
    /// LEFT JOIN (with ON; right side may be a base table or a deferred
    /// derived table) and OUTER APPLY (no ON, lateral right): for each
    /// upstream tuple iterate right rows, check ON when present, yield
    /// matches; if no row matched, NULL-fill the level slot and yield
    /// once with the unmatched upstream tuple.
    /// </summary>
    private static IEnumerable<byte[]?[]> LeftOrOuterApply(
        IEnumerable<byte[]?[]> left,
        FromSource right,
        JoinSpec join,
        byte[]?[] tuple,
        int level,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve)
    {
        var applied = join.Kind is JoinKind.CrossApply or JoinKind.OuterApply ? new AppliedRows() : null;
        foreach (var _ in left)
        {
            batch.ThrowIfCancelled();
            var rows = right.LateralPlan is not { } plan ? right.RowsFor(batch)
                : applied is null ? plan.Execute(batch, resolve).RowBytes
                : applied.For(plan, new RuntimeContext(resolve, batch));
            var matched = false;
            foreach (var row in rows)
            {
                tuple[level] = row;
                if (join.OnPredicate is null || join.OnPredicate.Run(new RuntimeContext(resolve, batch)) == true)
                {
                    matched = true;
                    yield return tuple;
                }
            }
            tuple[level] = null;
            if (!matched)
                yield return tuple;
        }
    }

    /// <summary>
    /// RIGHT [OUTER] JOIN: materializes the right source's rows up front
    /// and tracks a matched bitmap across the whole upstream iteration.
    /// For each upstream tuple, sweeps the right list, marks matches,
    /// yields matched pairs (upstream tuples without any matching right
    /// are silently dropped — that's the asymmetric flip of LEFT JOIN).
    /// After upstream is exhausted, walks the bitmap and emits each
    /// unmatched right row with all left-side slots NULL-filled. A
    /// derived-table right side (<see cref="FromSource.LateralPlan"/>)
    /// is executed once with the enclosing-scope
    /// <paramref name="outerResolver"/> — never with the joined-tuple
    /// resolver — so the inner plan can correlate to outer scope but
    /// not to the left side of the join. Real SQL Server rejects
    /// lateral correlation to the left of RIGHT/FULL with Msg 4104; the
    /// simulator's parser raises Msg 207 at parse time for the same
    /// shape because the derived-table parser doesn't see the
    /// left-source snapshot.
    /// </summary>
    private static IEnumerable<byte[]?[]> RightOuterJoin(
        IEnumerable<byte[]?[]> left,
        FromSource right,
        JoinSpec join,
        byte[]?[] tuple,
        int first,
        int level,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        List<byte[]> rightRows = right.LateralPlan is { } plan
            ? [.. plan.Execute(batch, outerResolver).RowBytes]
            : [.. right.RowsFor(batch)];
        var matched = new bool[rightRows.Count];

        foreach (var _ in left)
        {
            batch.ThrowIfCancelled();
            for (var i = 0; i < rightRows.Count; i++)
            {
                tuple[level] = rightRows[i];
                if (join.OnPredicate is null || join.OnPredicate.Run(new RuntimeContext(resolve, batch)) == true)
                {
                    matched[i] = true;
                    yield return tuple;
                }
            }
            tuple[level] = null;
        }

        for (var j = first; j < level; j++)
            tuple[j] = null;
        for (var i = 0; i < rightRows.Count; i++)
        {
            if (matched[i])
                continue;
            tuple[level] = rightRows[i];
            yield return tuple;
        }
        tuple[level] = null;
    }

    /// <summary>
    /// FULL [OUTER] JOIN: matched pairs emit normally; unmatched upstream
    /// tuples emit with the level slot NULL-filled; unmatched right rows
    /// (tracked across the whole upstream iteration) emit at the end with
    /// all left-side slots NULL-filled. A derived-table right side is
    /// executed once with <paramref name="outerResolver"/>; see
    /// <see cref="RightOuterJoin"/> for the parse-time / runtime split on
    /// lateral correlation.
    /// </summary>
    private static IEnumerable<byte[]?[]> FullOuterJoin(
        IEnumerable<byte[]?[]> left,
        FromSource right,
        JoinSpec join,
        byte[]?[] tuple,
        int first,
        int level,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        List<byte[]> rightRows = right.LateralPlan is { } plan
            ? [.. plan.Execute(batch, outerResolver).RowBytes]
            : [.. right.RowsFor(batch)];
        var matched = new bool[rightRows.Count];

        foreach (var _ in left)
        {
            batch.ThrowIfCancelled();
            var leftMatched = false;
            for (var i = 0; i < rightRows.Count; i++)
            {
                tuple[level] = rightRows[i];
                if (join.OnPredicate is null || join.OnPredicate.Run(new RuntimeContext(resolve, batch)) == true)
                {
                    matched[i] = true;
                    leftMatched = true;
                    yield return tuple;
                }
            }
            tuple[level] = null;
            if (!leftMatched)
                yield return tuple;
        }

        for (var j = first; j < level; j++)
            tuple[j] = null;
        for (var i = 0; i < rightRows.Count; i++)
        {
            if (matched[i])
                continue;
            tuple[level] = rightRows[i];
            yield return tuple;
        }
        tuple[level] = null;
    }

    /// <summary>
    /// One equality extracted from an ON predicate. <see cref="Left"/> is a
    /// column of a source left of the join level, or an expression computed
    /// over such columns (<see cref="TryExtractComputedEquiKey"/>), and
    /// <see cref="Right"/> a column of the level's own source, or an expression
    /// computed over its row alone (<see cref="TryPlanComputedJoin"/>, whose
    /// join judges the whole ON besides); both key values
    /// are coerced to <see cref="Common"/> (the operator's promotion target)
    /// before hashing so bucket equality matches the <c>=</c> operator's
    /// promote-then-compare semantics exactly.
    /// </summary>
    private sealed class EquiKey(Expression left, Expression right, SqlType common, int rightOrdinal)
    {
        public readonly Expression Left = left;
        public readonly Expression Right = right;
        public readonly SqlType Common = common;

        /// <summary>
        /// The column <see cref="Right"/> names within the level's own source —
        /// what a cached catalog rowset's index is keyed by; -1 for one computed.
        /// </summary>
        public readonly int RightOrdinal = rightOrdinal;
    }

    /// <summary>
    /// The hashable shape of an ON predicate: one or more equi-join
    /// <see cref="Keys"/> plus the leftover non-equality conjuncts in
    /// <see cref="Residual"/>, which are re-checked per probed candidate.
    /// </summary>
    private sealed class EquiJoinPlan(EquiKey[] keys, BooleanExpression[] residual, FromSource[] sources)
    {
        public readonly EquiKey[] Keys = keys;
        public readonly BooleanExpression[] Residual = residual;

        /// <summary>
        /// Whether a key or index of a table left of the join leads with a
        /// column joined as it is, which an inner join may then seek for each
        /// row of its right side instead — or may, in a view or query there.
        /// </summary>
        public bool MaySeekLeft()
        {
            foreach (var key in this.Keys)
            {
                if (key.Left is not Reference column || FindSourceColumn(sources, column.ReferencedName, reads: false) is not ( >= 0 and var source, var index) || sources[source].Columns[index].Type != key.Common)
                    continue;
                if (sources[source].BackingTable is not { } table || (TryIdentifyIndexableColumn(sources[source], column, out var ordinal) && LeadsSomeKeyOrIndex(table, ordinal)))
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Splits the join's ON predicate into <c>left = right</c> equality
    /// conjuncts (hashable keys) and a residual of everything else. Returns
    /// null — signalling the nested-loop fallback — when there's no usable
    /// equality, when the right side is a lateral / derived table (no
    /// re-enumerable <see cref="FromSource.Rows"/>), or when a key pair's
    /// types can't be promoted the way the runtime <c>=</c> would (LOB,
    /// collation conflict, cross-category), so those cases keep the exact
    /// per-row error behavior of the streaming operators.
    /// </summary>
    private static EquiJoinPlan? TryPlanEquiJoin(JoinSpec join, FromSource[] sources, int level, BatchContext batch) =>
        join.OnPredicate is null || sources[level].LateralPlan is not null ? null : TryPlanEquiKeys(join.OnPredicate, sources, level, batch);

    /// <summary>
    /// <see cref="TryPlanEquiJoin"/>'s split of <paramref name="predicate"/>
    /// into its equality keys and a residual, for a level that can be hashed.
    /// </summary>
    private static EquiJoinPlan? TryPlanEquiKeys(BooleanExpression predicate, FromSource[] sources, int level, BatchContext batch)
    {
        var conjuncts = new List<BooleanExpression>();
        predicate.CollectConjuncts(conjuncts);

        var keys = new List<EquiKey>();
        var residual = new List<BooleanExpression>();
        foreach (var conjunct in conjuncts)
        {
            if (TryExtractEquiKey(conjunct, sources, level, out var key) || TryExtractComputedEquiKey(conjunct, sources, level, batch, out key))
                keys.Add(key);
            else
                residual.Add(conjunct);
        }
        return keys.Count == 0 ? null : new EquiJoinPlan([.. keys], [.. residual], sources);
    }

    /// <summary>
    /// The equalities of an ON predicate that holds only through an OR of
    /// them — <c>b.id = a.id OR b.id = a.id + 1</c> — as one key set per
    /// disjunct, each disjunct holding at least one equality between the
    /// level's source and the sources left of it; null when a disjunct holds
    /// none, or the predicate has an equality conjunct of its own, which
    /// <see cref="TryPlanEquiJoin"/> plans instead.
    /// </summary>
    private static EquiKey[][]? TryPlanDisjunctiveJoin(JoinSpec join, FromSource[] sources, int level, BatchContext batch)
    {
        if (join.OnPredicate is null || sources[level].LateralPlan is not null)
            return null;
        var conjuncts = new List<BooleanExpression>();
        join.OnPredicate.CollectConjuncts(conjuncts);
        foreach (var conjunct in conjuncts)
        {
            var disjuncts = new List<BooleanExpression>();
            conjunct.CollectDisjuncts(disjuncts);
            if (disjuncts.Count >= 2 && KeysOfEvery(disjuncts, sources, level, batch) is { } branches)
                return branches;
        }
        return null;

        static EquiKey[][]? KeysOfEvery(List<BooleanExpression> disjuncts, FromSource[] sources, int level, BatchContext batch)
        {
            var branches = new EquiKey[disjuncts.Count][];
            for (var i = 0; i < disjuncts.Count; i++)
            {
                if (TryPlanEquiKeys(disjuncts[i], sources, level, batch) is not { } branch)
                    return null;
                branches[i] = branch.Keys;
            }
            return branches;
        }
    }

    /// <summary>
    /// Recognizes a conjunct of the form <c>leftColumn = rightColumn</c>
    /// where one bare column reference resolves to a source left of the join
    /// level and the other to the level's source. Only bare
    /// <see cref="Reference"/>s qualify — that keeps side classification a
    /// single exact <see cref="FindSourceColumn"/> lookup, so a more complex
    /// operand can never be misattributed to one side.
    /// </summary>
    private static bool TryExtractEquiKey(BooleanExpression conjunct, FromSource[] sources, int level, out EquiKey key)
    {
        key = null!;
        if (!conjunct.TryGetEqualityOperands(out var a, out var b)
            || a is not Reference refA || b is not Reference refB)
        {
            return false;
        }

        var sideA = SourceSide(refA, sources, level);
        var sideB = SourceSide(refB, sources, level);
        Reference leftRef, rightRef;
        if (sideA < 0 && sideB > 0) { leftRef = refA; rightRef = refB; }
        else if (sideA > 0 && sideB < 0) { leftRef = refB; rightRef = refA; }
        else { return false; }

        if (!TryPromoteEquiKeyTypes(sources, leftRef, rightRef, out var common))
        {
            return false;
        }

        key = new EquiKey(leftRef, rightRef, common, FindSourceColumn(sources, rightRef.ReferencedName).ColumnIndex);
        return true;
    }

    /// <summary>
    /// Recognizes a conjunct equating a column of the level's source with an
    /// expression computed over the sources left of it — <c>b.id = a.id + 1</c>,
    /// <c>b.day = DATEADD(day, 1, a.day)</c> — which the hash probes once per
    /// left row and the per-outer seek reads as its value, where the nested
    /// loop evaluated it for every pair. Kept apart from
    /// <see cref="TryExtractEquiKey"/>, whose bare-column pairs alone steer
    /// the join order.
    /// </summary>
    private static bool TryExtractComputedEquiKey(BooleanExpression conjunct, FromSource[] sources, int level, BatchContext batch, out EquiKey key)
    {
        key = null!;
        if (!conjunct.TryGetEqualityOperands(out var a, out var b))
            return false;
        var (rightRef, computed) = a is Reference refA && SourceSide(refA, sources, level) > 0 ? (refA, b)
            : b is Reference refB && SourceSide(refB, sources, level) > 0 ? (refB, a)
            : (null, a);
        if (rightRef is null || !ComputesOverLeftSources(computed, sources, level))
            return false;

        if (!TryPromoteComputedKeyTypes(computed, rightRef, sources, batch, out var common))
            return false;

        key = new EquiKey(computed, rightRef, common, FindSourceColumn(sources, rightRef.ReferencedName).ColumnIndex);
        return true;
    }

    /// <summary>
    /// The key of an ON predicate that equates an expression over the rows of
    /// the level's own source with one over the sources left of it —
    /// <c>CAST(o.d AS date) = n.d</c>, <c>o.id = CAST(s.value AS int)</c> —
    /// which a hash computes once per row of each side where the nested loop
    /// did for every pair; null where it has no such conjunct.
    /// </summary>
    private static EquiKey? TryPlanComputedJoin(JoinSpec join, FromSource[] sources, int level, BatchContext batch)
    {
        if (join.OnPredicate is null || sources[level].LateralPlan is not null)
            return null;
        var conjuncts = new List<BooleanExpression>();
        join.OnPredicate.CollectConjuncts(conjuncts);
        foreach (var conjunct in conjuncts)
        {
            if (!conjunct.TryGetEqualityOperands(out var a, out var b))
                continue;
            var (before, own) = ComputesOverLeftSources(a, sources, level) && ComputesOver(b, sources, level, level) ? (a, b)
                : ComputesOverLeftSources(b, sources, level) && ComputesOver(a, sources, level, level) ? (b, a)
                : (null, a);
            if (before is not null && TryPromoteComputedKeyTypes(before, own, sources, batch, out var common))
                return new EquiKey(before, own, common, -1);
        }
        return null;
    }

    // The type two computed sides of an equality compare as, where a hash may
    // key them by it.
    private static bool TryPromoteComputedKeyTypes(Expression a, Expression b, FromSource[] sources, BatchContext batch, [NotNullWhen(true)] out SqlType? common)
    {
        common = null;
        try
        {
            return TryPromoteComparableKeyTypes(
                a.GetSqlType(batch, name => ResolveColumnTypeAcrossSources(sources, name, null)), b.GetSqlType(batch, name => ResolveColumnTypeAcrossSources(sources, name, null)), out common);
        }
        catch (Exception e) when (e is SimulatedSqlException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether <paramref name="expression"/> reads a column of the sources
    /// left of <paramref name="level"/> and nothing else, through nodes that
    /// answer the same however often they are asked, a T-SQL function's call
    /// among them, which real runs once per left row as well (probed 2026-12-29
    /// against SQL Server 2025). A subquery or a node that draws anew declines,
    /// leaving the conjunct to the nested loop.
    /// </summary>
    private static bool ComputesOverLeftSources(Expression expression, FromSource[] sources, int level) => ComputesOver(expression, sources, 0, level - 1);

    // ComputesOverLeftSources of the sources from `first` to `last`.
    private static bool ComputesOver(Expression expression, FromSource[] sources, int first, int last)
    {
        var state = (Sources: sources, First: first, Last: last, ReadsOne: false, Qualifies: true);
        expression.Walk(ref state, static (node, shape, ref state) =>
        {
            if (node is Reference reference)
            {
                var (source, _) = FindSourceColumn(state.Sources, reference.ReferencedName);
                if (source < state.First || source > state.Last)
                    state.Qualifies = false;
                else
                    state.ReadsOne = true;
                return false;
            }
            state.Qualifies &= node is UserFunctionCall || Repeats(node, shape);
            return state.Qualifies;
        });
        return state.Qualifies && state.ReadsOne;
    }

    /// <summary>
    /// The promotion target two equated bare column references share, resolved
    /// against the join's sources. A declining pair keeps the streaming
    /// operators' exact per-row error behavior instead of being hashed or
    /// reordered around. A derived column of nothing but the <c>NULL</c>
    /// keyword takes its partner's type, so no key converts to meet it (probed
    /// 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static bool TryPromoteEquiKeyTypes(
        FromSource[] sources, Reference left, Reference right, [NotNullWhen(true)] out SqlType? common)
    {
        var leftType = ResolveColumnTypeAcrossSources(sources, left.ReferencedName, null);
        var rightType = ResolveColumnTypeAcrossSources(sources, right.ReferencedName, null);
        return ReadsUntypedNullColumn(sources, left) ? TryPromoteComparableKeyTypes(rightType, rightType, out common)
            : ReadsUntypedNullColumn(sources, right) ? TryPromoteComparableKeyTypes(leftType, leftType, out common)
            : TryPromoteComparableKeyTypes(leftType, rightType, out common);
    }

    /// <summary>
    /// The promotion target two equated operand types share, or false when the
    /// runtime <c>=</c> wouldn't reach one — a LOB operand, a collation conflict,
    /// a pair <see cref="SqlType.Promote"/> rejects outright, or one the <c>=</c>
    /// reads at its operands' own values
    /// (<see cref="BooleanExpression.ComparesExactly"/>). Shared by the
    /// join planner and the MERGE match planner, which both need a hashed key
    /// pair to mean exactly what evaluating the equality would have meant.
    /// </summary>
    internal static bool TryPromoteComparableKeyTypes(
        SqlType left, SqlType right, [NotNullWhen(true)] out SqlType? common)
    {
        common = null;
        if (left.IsIncomparable || right.IsIncomparable || BooleanExpression.ComparesExactly(left, right))
        {
            return false;
        }
        if (left.Category == SqlTypeCategory.String && right.Category == SqlTypeCategory.String
            && Collation.Resolve(left, right) is null)
        {
            return false;
        }

        try
        {
            common = SqlType.PromoteToCompare(left, right);
        }
        catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Classifies a bare column reference relative to the join level:
    /// negative = a source strictly left of the level, positive = the
    /// level's own source, zero = neither (outer scope, a not-yet-joined
    /// source, or unresolved). The sign-encoding keeps the
    /// <see cref="TryExtractEquiKey"/> test branch-light.
    /// </summary>
    private static int SourceSide(Reference reference, FromSource[] sources, int level)
    {
        var (source, _) = FindSourceColumn(sources, reference.ReferencedName);
        return source < 0 || source > level ? 0 : source < level ? -1 : 1;
    }

    private static readonly JoinSpec[] NoJoins = [];

    /// <summary>
    /// Rewrites a comma-join / explicit <c>CROSS JOIN</c> whose WHERE carries an
    /// equi-join predicate into an <c>INNER JOIN</c> with that predicate as its
    /// <c>ON</c>, so the equi-join hash / per-outer-seek machinery (which only
    /// fires for INNER / LEFT / RIGHT / FULL — a <see cref="JoinKind.Cross"/>
    /// always falls to the O(L×R) nested loop) accelerates it.
    /// <c>FROM a, b WHERE a.k = b.k</c> is the textbook equivalent of
    /// <c>a INNER JOIN b ON a.k = b.k</c>.
    /// <para>
    /// Run once at parse time (the join shape is value-independent), so the
    /// rewritten array is captured in the cached plan. Every pulled conjunct
    /// <b>stays</b> in <paramref name="excluders"/> as a residual filter — never
    /// removed — so flipping a Cross level to Inner can only drop rows the WHERE
    /// would drop anyway: the post-WHERE result is provably unchanged whatever
    /// outer joins sit elsewhere in the chain.
    /// </para>
    /// <para>
    /// An <c>INNER JOIN</c> whose own <c>ON</c> holds no equality takes one the
    /// same way, and a later inner join's <c>ON</c> gives one as the WHERE does:
    /// <c>a JOIN b ON b.p &gt; 0 JOIN c ON a.k = b.k</c> joins a and b by it,
    /// the later <c>ON</c> keeping it too. Only levels with a re-enumerable
    /// (non-lateral) right side are touched. Returns the same array when nothing
    /// rewrites — the common single-source / explicit-join case.
    /// </para>
    /// </summary>
    internal static JoinSpec[] RewriteCommaJoinsToEquiJoins(
        FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> excluders)
    {
        if (sources.Length < 2 || (excluders.Count == 0 && joins.Length < 2))
            return joins;

        List<BooleanExpression>? conjuncts = null;
        JoinSpec[]? rewritten = null;
        for (var level = 1; level < sources.Length; level++)
        {
            var join = joins[level - 1];
            // A lateral / derived right side has no re-enumerable Rows to hash
            // or seek, so leave it on the nested-loop path.
            if (join is not ({ Kind: JoinKind.Cross, OnPredicate: null } or { Kind: JoinKind.Inner, OnPredicate: not null }) || sources[level].LateralPlan is not null)
                continue;
            if (join.OnPredicate is { } own)
            {
                (conjuncts ??= []).Clear();
                own.CollectConjuncts(conjuncts);
                if (conjuncts.Exists(conjunct => TryExtractEquiKey(conjunct, sources, level, out _)))
                    continue;
            }

            (conjuncts ??= []).Clear();
            foreach (var excluder in excluders)
                excluder.CollectConjuncts(conjuncts);
            for (var later = level; later < joins.Length; later++)
            {
                if (joins[later] is { Kind: JoinKind.Inner, OnPredicate: { } laterOn })
                    laterOn.CollectConjuncts(conjuncts);
            }

            BooleanExpression? on = null;
            foreach (var conjunct in conjuncts)
            {
                if (TryExtractEquiKey(conjunct, sources, level, out _) && (join.ScopeStart == 0 || !ReadsBefore(conjunct, join.ScopeStart)))
                    on = on is null ? conjunct : BooleanExpression.And(on, conjunct);
            }

            if (on is null)
                continue;
            rewritten ??= (JoinSpec[])joins.Clone();
            rewritten[level - 1] = join.OnPredicate is null ? new JoinSpec(JoinKind.Inner, on) : join.On(BooleanExpression.And(on, join.OnPredicate));
        }

        return rewritten ?? joins;

        // An ON sees nothing across the comma ahead of its chain.
        bool ReadsBefore(BooleanExpression conjunct, int scopeStart) =>
            conjunct.TryGetEqualityOperands(out var left, out var right)
            && (ColumnOf(sources, left).Source < scopeStart || ColumnOf(sources, right).Source < scopeStart);
    }

    /// <summary>
    /// Joins each source a comma list or <c>CROSS JOIN</c> leaves a product
    /// with those before it by the comparisons the WHERE makes between them,
    /// where a hash of a computed key (<see cref="TryPlanComputedJoin"/>) or a
    /// seek of the range each row bounds (<see cref="RangeSeekJoin"/>) spares
    /// it: <c>FROM n, o WHERE o.d &gt;= n.d AND o.d &lt; DATEADD(day, 1, n.d)</c>.
    /// Done once the join order is settled, which reads a level with no
    /// <c>ON</c> as one it may connect better
    /// (<see cref="RewriteCommaJoinsToEquiJoins"/> takes the plain equalities
    /// ahead of it). The conjuncts stay in the WHERE as well.
    /// </summary>
    private static JoinSpec[] JoinCrossesByComparisons(FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> excluders, BatchContext batch)
    {
        if (excluders.Count == 0 || !Array.Exists(joins, static join => join is { Kind: JoinKind.Cross, OnPredicate: null }) || ContainsJoinGroup(joins))
            return joins;
        List<BooleanExpression> conjuncts = [];
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        JoinSpec[]? rewritten = null;
        for (var level = 1; level < sources.Length; level++)
        {
            if (joins[level - 1] is not { Kind: JoinKind.Cross, OnPredicate: null } || sources[level].LateralPlan is not null)
                continue;
            BooleanExpression? on = null;
            foreach (var conjunct in conjuncts)
            {
                if (ComparesWithSourcesBefore(conjunct, sources, level))
                    on = on is null ? conjunct : BooleanExpression.And(on, conjunct);
            }
            if (on is null)
                continue;
            var join = new JoinSpec(JoinKind.Inner, on);
            if (TryPlanComputedJoin(join, sources, level, batch) is not null || BoundsALeadingKey(sources[level], on, batch))
                (rewritten ??= (JoinSpec[])joins.Clone())[level - 1] = join;
        }
        return rewritten ?? joins;
    }

    /// <summary>
    /// <paramref name="joins"/> with every test that keeps a row from an
    /// <c>APPLY</c>, or from an <c>ON</c> that may raise, made before it:
    /// <c>JOIN n ON n.k = CAST(t.s AS int) WHERE ISNUMERIC(t.s) = 1</c> converts
    /// no <c>'x'</c>, and <c>CROSS APPLY OPENJSON(o.value) … WHERE o.type = 4</c>
    /// opens no scalar (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// A test of the <c>WHERE</c> that reads sources before a join is made of
    /// their rows (<see cref="JoinSpec.Ahead"/>), and one that reads a join's
    /// own source of that (<see cref="JoinSpec.Own"/>), where no later join
    /// makes rows of its own and none has made the source's, and otherwise once
    /// the last such join is made. It then answers for
    /// every row joined to the one it was made of, so it leaves the <c>WHERE</c>
    /// returned beside the joins. So does a test an inner join's <c>ON</c> makes
    /// of the sources before it, a later join's too, and one an <c>ON</c> makes
    /// of its own source; those made at one place are ordered as one filter's,
    /// an <c>ON</c>'s ahead of the <c>WHERE</c>'s that cost the same. A test
    /// that may raise stays behind an <c>ON</c> holding one that can't be moved,
    /// a function's or a subquery's, which may be its guard.
    /// </remarks>
    internal static (JoinSpec[] Joins, List<BooleanExpression> Excluders) TestAheadOfJoins(FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> excluders)
    {
        var lastRaising = Array.FindLastIndex(joins, static join => join.MayRaise);
        if (lastRaising < 0 || ContainsJoinGroup(joins))
            return (joins, excluders);
        List<BooleanExpression>?[]? ahead = null, own = null;
        List<BooleanExpression> tests = [];
        // The last join so far that makes rows of its own, which no test made
        // after it goes ahead of.
        var keepsRows = -1;
        // The last join whose ON holds a test that can't be moved.
        var fixedThrough = -1;
        for (var i = 0; i < joins.Length; i++)
        {
            if (joins[i] is { Kind: JoinKind.Inner or JoinKind.Left, OnPredicate: { } on })
            {
                tests.Clear();
                on.CollectConjuncts(tests);
                foreach (var test in tests)
                {
                    var (first, last) = SourcesReadRepeatably(test, sources);
                    if (first < 0)
                        fixedThrough = i;
                    if (last < 0)
                        continue;
                    if (first <= i && last <= i && joins[i].Kind == JoinKind.Inner)
                        _ = Place(test, first, last);
                    else if (first > i && joins[i].MayRaise)
                        Add(ref own, i, test);
                }
            }
            if (joins[i].Kind is JoinKind.Right or JoinKind.Full)
                keepsRows = i;
        }
        tests.Clear();
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(tests);
        List<BooleanExpression> left = [];
        foreach (var test in tests)
        {
            var (first, last) = SourcesReadRepeatably(test, sources);
            if (!Place(test, first, last))
                left.Add(test);
        }
        if (ahead is null && own is null)
            return (joins, excluders);
        var testing = (JoinSpec[])joins.Clone();
        for (var i = 0; i < joins.Length; i++)
        {
            var (before, of) = (ahead?[i], own?[i]);
            if (before is null && of is null)
                continue;
            if (before is not null)
                BooleanExpression.SortByCost(before);
            if (of is not null)
                BooleanExpression.SortByCost(of);
            testing[i] = joins[i].Testing(before, of);
        }
        return (testing, left);

        // Whether the test is made early of every row it is asked of. The join
        // at an index reads the source one past it.
        bool Place(BooleanExpression test, int first, int last)
        {
            var waits = test.MayFail ? fixedThrough : -1;
            if (last - 1 > waits && last > 0 && first == last && joins[last - 1] is { Kind: JoinKind.Inner or JoinKind.Right, MayRaise: true } && !IsNullExtended(joins, last))
            {
                Add(ref own, last - 1, test);
                if (joins[last - 1].Kind == JoinKind.Inner)
                    return true;
            }
            // Past the last join that makes rows of its own, if not ahead of it.
            var at = Math.Max(last, keepsRows + 1);
            if (last < 0 || at > lastRaising || at <= waits)
                return false;
            Add(ref ahead, at, test);
            return true;
        }

        void Add(ref List<BooleanExpression>?[]? to, int join, BooleanExpression test) => ((to ??= new List<BooleanExpression>?[joins.Length])[join] ??= []).Add(test);
    }

    /// <summary>Whether <paramref name="test"/> reads more than one of <paramref name="sources"/>, and so is made of joined rows.</summary>
    internal static bool ReadsSeveral(BooleanExpression test, FromSource[] sources)
    {
        var state = (Sources: sources, One: -1, Several: false);
        test.Walk(ref state, static (node, _, ref state) =>
        {
            if (node is Reference reference && ResolvesLocally(state.Sources, reference.ReferencedName) == true)
            {
                var source = FindSourceColumn(state.Sources, reference.ReferencedName, reads: false).SourceIndex;
                state.Several |= state.One >= 0 && state.One != source;
                state.One = source;
            }
            return !state.Several;
        });
        return state.Several;
    }

    // The first and last of the sources a test reads, the last -1 for one that
    // reads none of them and both for one that may answer otherwise when asked
    // again, or calls a function whose body would run twice.
    private static (int First, int Last) SourcesReadRepeatably(BooleanExpression test, FromSource[] sources)
    {
        var state = (Sources: sources, First: int.MaxValue, Last: -1, Qualifies: true);
        test.Walk(ref state, static (node, shape, ref state) =>
        {
            if (node is Reference reference)
            {
                switch (ResolvesLocally(state.Sources, reference.ReferencedName))
                {
                    case null:
                        state.Qualifies = false;
                        break;
                    case true:
                        var source = FindSourceColumn(state.Sources, reference.ReferencedName, reads: false).SourceIndex;
                        (state.First, state.Last) = (Math.Min(state.First, source), Math.Max(state.Last, source));
                        break;
                }
                return false;
            }
            state.Qualifies &= Repeats(node, shape);
            return state.Qualifies;
        });
        return state.Qualifies ? (state.First, state.Last) : (-1, -1);
    }

    // The tuples of the sources so far that every test is true of.
    private static IEnumerable<byte[]?[]> PassingAhead(IEnumerable<byte[]?[]> left, BooleanExpression[] ahead, BatchContext batch, Func<MultiPartName, SqlValue> resolve)
    {
        var runtime = new RuntimeContext(resolve, batch);
        foreach (var tuple in left)
        {
            if (Array.TrueForAll(ahead, test => test.Run(runtime) == true))
                yield return tuple;
        }
    }

    // Whether a WHERE conjunct is an equality, comparison or BETWEEN that reads
    // the level's source and one before it, and nothing else, repeatably.
    private static bool ComparesWithSourcesBefore(BooleanExpression conjunct, FromSource[] sources, int level)
    {
        if (!conjunct.TryGetEqualityOperands(out _, out _) && !conjunct.TryGetRangeOperands(out _, out _, out _) && !conjunct.TryGetBetweenOperands(out _, out _, out _))
            return false;
        var state = (Sources: sources, Level: level, Own: false, Before: false, Qualifies: true);
        conjunct.Walk(ref state, static (node, shape, ref state) =>
        {
            if (node is Reference reference)
            {
                var (source, _) = FindSourceColumn(state.Sources, reference.ReferencedName, reads: false);
                state.Qualifies &= source >= 0 && source <= state.Level;
                state.Own |= source == state.Level;
                state.Before |= source >= 0 && source < state.Level;
                return false;
            }
            state.Qualifies &= node is UserFunctionCall || Repeats(node, shape);
            return state.Qualifies;
        });
        return state is { Qualifies: true, Own: true, Before: true };
    }

    /// <summary>
    /// Outer-row count below which the per-outer index seek always wins. A small
    /// outer set joined to an indexed inner wins big from seeking the inner per
    /// outer row — the inner's per-<c>Heap</c> seek cache builds once and
    /// persists across outer rows and across query executions, whereas
    /// <see cref="HashEquiJoin"/> rebuilds its dictionary over the whole inner
    /// every execution.
    /// </summary>
    private const int SeekOuterRowCap = 128;

    /// <summary>
    /// How many outer rows <see cref="EquiJoinSeekOrHash"/> buffers before it
    /// stops asking and hashes. The buffer holds one left-slot snapshot per row,
    /// so this bounds the strategy choice's memory; past it the hash build's
    /// O(L + R) is the safe answer whatever the inner's size.
    /// </summary>
    private const int SeekOuterBufferCap = 4096;

    /// <summary>
    /// Between <see cref="SeekOuterRowCap"/> and <see cref="SeekOuterBufferCap"/>
    /// outer rows the seek still wins when the inner is this many times larger
    /// than the outer: a seek costs a per-outer-row call, a hash costs one build
    /// row per inner row, so the crossover is a ratio rather than an absolute
    /// outer size. Deliberately conservative — the seek has to be clearly ahead
    /// before a mid-sized outer takes it.
    /// </summary>
    private const int SeekInnerRowsPerOuterRow = 4;

    /// <summary>
    /// Whether seeking a source by the join's key for each of
    /// <paramref name="outerRows"/> rows is worth more than joining the
    /// <paramref name="listed"/> rows its own filter names, as it is on real
    /// wherever the key finds fewer (probed 2026-12-29 against SQL Server 2025).
    /// Past <see cref="SeekOuterRowCap"/> it has to be clearly ahead, as in
    /// <see cref="SeekInnerRowsPerOuterRow"/>.
    /// </summary>
    private static bool KeySeeksBeat(long outerRows, long listed) =>
        outerRows <= listed && (listed <= SeekOuterRowCap || outerRows * SeekInnerRowsPerOuterRow <= listed);

    /// <summary>
    /// A source as it was before a seek of its own filter listed
    /// <paramref name="rows"/> of its rows: <c>FROM c JOIN o ON o.customer =
    /// c.id WHERE c.id = 5 AND o.status = 0</c> joins one customer, whose
    /// orders are fewer than those of the status. The join asks the filter's
    /// <paramref name="conjuncts"/> of each row it finds, so that what it hands
    /// on is as narrow.
    /// </summary>
    internal sealed class NarrowedBySeek(FromSource whole, int rows, List<BooleanExpression> conjuncts, FromSource[] planSources, JoinSpec[] joins)
    {
        public readonly FromSource Whole = whole;
        public readonly int Rows = rows;

        /// <summary>
        /// The leading run of the WHERE that asks only this source's own
        /// columns, on the terms of <see cref="TryPrefilterSeekedSource"/>.
        /// </summary>
        public List<BooleanExpression> Filter()
        {
            var nullExtended = IsNullExtended(joins, Array.IndexOf(planSources, this.Whole));
            return [.. conjuncts.TakeWhile(conjunct => IsSourceLocalSargable(this.Whole, conjunct, planSources)
                || (!nullExtended && conjunct.TryGetNullTest(out var subject, out _) && TryIdentifyIndexableColumn(this.Whole, subject, out _)))];
        }
    }

    /// <summary>
    /// INNER / LEFT equi-join that adaptively chooses between a per-outer index
    /// seek on the inner and the hash build. Buffers the outer up to
    /// <see cref="SeekOuterBufferCap"/>; if the outer is small enough to be
    /// worth seeking (<see cref="SeekOuterRowCap"/> outright, or
    /// <see cref="SeekInnerRowsPerOuterRow"/>× smaller than the inner table)
    /// <b>and</b> the inner is a base table the equality keys can seek (probed
    /// once on the first outer row — the decline conditions are
    /// value-independent), it seeks the inner per outer row and re-checks the
    /// full ON predicate as a residual filter (result-transparent). Otherwise it
    /// replays the buffered outer rows (then the remainder) into
    /// <see cref="HashEquiJoin"/>, so a large outer or an unindexed inner never
    /// regresses. RIGHT / FULL stay on the hash path (their unmatched-right
    /// tracking needs the inner materialized regardless). An inner that a seek
    /// of its own filter narrowed (<see cref="FromSource.Narrowed"/>) is sought
    /// whole while that finds no more rows than the filter's seek listed, and
    /// those are hashed from there on.
    /// </summary>
    private static IEnumerable<byte[]?[]> EquiJoinSeekOrHash(
        IEnumerable<byte[]?[]> left,
        FromSource right,
        EquiJoinPlan plan,
        JoinSpec join,
        byte[]?[] tuple,
        int level,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        bool emitUnmatchedLeft,
        bool drivesPage)
    {
        void LogHash() => JoinDiagnostics.Sink?.Add($"{join.Kind}:HashMatch(keys={plan.Keys.Length},residual={plan.Residual.Length})");

        // Only a re-enumerable base table can be seeked per outer row.
        if (right.BackingTable is null || right.LateralPlan is not null)
        {
            LogHash();
            foreach (var t in HashEquiJoin(left, right, plan, tuple, level, batch, resolve, emitUnmatchedLeft, emitUnmatchedRight: false))
                yield return t;
            yield break;
        }

        var buffer = new List<byte[]?[]>();
        using var le = left.GetEnumerator();
        var overflow = false;
        // A page reads no outer row ahead of the one it joins: the rows come
        // as they are sought, and go on hashed once more have been than seeks
        // are worth.
        var soughtAsRead = drivesPage ? 0 : -1;
        while (le.MoveNext())
        {
            var snap = new byte[]?[level];
            Array.Copy(tuple, snap, level);
            buffer.Add(snap);
            if (drivesPage)
                break;
            if (buffer.Count > SeekOuterBufferCap)
            {
                overflow = true;
                break;
            }
        }

        // Large outer: hash, replaying the buffered rows then the remainder.
        // A mid-sized one hashes too unless the inner table is enough larger
        // that per-outer seeks still beat building over all of it.
        if (!overflow && buffer.Count > SeekOuterRowCap
            && (long)buffer.Count * SeekInnerRowsPerOuterRow > right.BackingTable.Heap.RowCount)
        {
            overflow = true;
        }

        if (overflow)
        {
            LogHash();
            foreach (var t in HashEquiJoin(ReplayThenContinue(buffer, le, tuple, level), right, plan, tuple, level, batch, resolve, emitUnmatchedLeft, emitUnmatchedRight: false))
                yield return t;
            yield break;
        }

        if (buffer.Count == 0)
            yield break;

        // Probe seekability on the first buffered outer row. NarrowedRows
        // returns no rows on decline; the decline is value-independent so this
        // one probe settles the strategy. What the ON offers the seek is
        // collected once, and each outer row evaluates only its probes.
        Array.Copy(buffer[0], tuple, level);
        List<BooleanExpression> on = [join.OnPredicate!];
        var shape = new SeekConjunctShape();
        var usage = new IndexUsageAccounting.SeekedIndexMemo();
        (int IndexId, bool Seeks)? charged = null;
        var narrowed = right.Narrowed is { } own && KeySeeksBeat(buffer.Count, own.Rows) ? own : null;
        var inner = narrowed?.Whole ?? right;
        var firstSeek = NarrowedRows(inner, on, batch, resolve, null, out var found, out _, shape: shape);
        if (firstSeek.Rows is null || (narrowed is not null && (found < 0 || (long)found * buffer.Count > narrowed.Rows)))
        {
            LogHash();
            foreach (var t in HashEquiJoin(ReplayThenContinue(buffer, le, tuple, level), right, plan, tuple, level, batch, resolve, emitUnmatchedLeft, emitUnmatchedRight: false))
                yield return t;
            yield break;
        }

        JoinDiagnostics.Sink?.Add($"{join.Kind}:NestedLoopIndexSeek(keys={plan.Keys.Length})");
        if (firstSeek.Seeks)
            charged = ChargedIndex(inner, ConjunctsOf(on), firstSeek.SeekOrdinals, seeks: true, batch);
        var runtime = new RuntimeContext(resolve, batch);
        var filter = narrowed?.Filter();
        var sought = 0L;
        var seekedAnew = false;
        for (var i = 0; i < buffer.Count; i++)
        {
            batch.ThrowIfCancelled();
            Array.Copy(buffer[i], tuple, level);
            var seeked = i == 0 && !seekedAnew ? firstSeek : NarrowedRows(inner, on, batch, resolve, null, out found, out _, shape: shape);
            if (narrowed is not null && (found < 0 || (sought += found) > narrowed.Rows))
            {
                buffer.RemoveRange(0, i);
                LogHash();
                foreach (var t in HashEquiJoin(ReplayThenContinue(buffer, le, tuple, level), right, plan, tuple, level, batch, resolve, emitUnmatchedLeft, emitUnmatchedRight: false))
                    yield return t;
                yield break;
            }
            var matched = false;
            if (seeked.Rows is not null)
                FromSource.NoteRead(right.BackingTable, seeked.SeekOrdinals, seeked.Seeks, seeked.Equality, batch, usage, charged);
            foreach (var row in seeked.Rows ?? inner.RowsFor(batch))
            {
                tuple[level] = row;
                if (join.OnPredicate!.Run(runtime) == true && (filter is null || !Rejects(filter, runtime)))
                {
                    matched = true;
                    yield return tuple;
                }
            }

            if (emitUnmatchedLeft && !matched)
            {
                tuple[level] = null;
                yield return tuple;
            }

            tuple[level] = null;

            if (soughtAsRead >= 0 && i == buffer.Count - 1 && le.MoveNext())
            {
                // The one row held makes way for the next.
                soughtAsRead++;
                Array.Copy(tuple, buffer[0], level);
                if (soughtAsRead > SeekOuterRowCap && (long)soughtAsRead * SeekInnerRowsPerOuterRow > right.BackingTable.Heap.RowCount)
                {
                    LogHash();
                    foreach (var t in HashEquiJoin(ReplayThenContinue(buffer, le, tuple, level), right, plan, tuple, level, batch, resolve, emitUnmatchedLeft, emitUnmatchedRight: false))
                        yield return t;
                    yield break;
                }
                i = -1;
                seekedAnew = true;
            }
        }
    }

    // Whether one of a source's own conjuncts is false of its row; one that
    // raises leaves the row to the WHERE.
    private static bool Rejects(List<BooleanExpression> filter, RuntimeContext runtime)
    {
        try
        {
            foreach (var conjunct in filter)
            {
                if (conjunct.Run(runtime) == false)
                    return true;
            }
        }
        catch (SimulatedSqlException error) when (error.MayBeAskedAgain)
        {
        }
        return false;
    }

    // Whether an ON predicate bounds a column that leads a key or index of the
    // joined table by what the rows left of it hold, over a table with more
    // rows than a seek could save reading. A SERIALIZABLE read goes on to scan
    // it, since fencing a range of the index per row, and then the rows, meets
    // a writer that has a row and wants its key: they deadlock, where real's
    // plan for a small table has them queue.
    private static bool BoundsALeadingKey(FromSource right, BooleanExpression on, BatchContext batch)
    {
        if (right is not { BackingTable: { } table, LateralPlan: null, HeapPlan: { } planned } || table.Heap.RowCount <= UnionSeekProbeCap
            || batch.PlanForRead(table, planned).SerializableRangeMode is not null)
        {
            return false;
        }
        List<BooleanExpression> conjuncts = [];
        on.CollectConjuncts(conjuncts);
        return FindRangeLeadingKey(table, CollectRangeBounds(right, conjuncts, allowCorrelatedColumnValue: true), out _) is not null;
    }

    /// <summary>
    /// INNER / LEFT join without an equality whose <c>ON</c> bounds an indexed
    /// column by the row before, <c>o.d &gt;= n.d AND o.d &lt; DATEADD(day, 1,
    /// n.d)</c> or <c>b.id BETWEEN a.id AND a.id + 2</c>: seeks the range each
    /// outer row names, as real's nested loop does, and checks the whole
    /// <c>ON</c> of what it finds. A row whose range spans too much of the
    /// table to seek scans it, and once the ranges sought so far have come to
    /// a quarter of the rows scanning would have read, so does every row on.
    /// </summary>
    private static IEnumerable<byte[]?[]> RangeSeekJoin(
        IEnumerable<byte[]?[]> left, FromSource right, BooleanExpression on, JoinKind kind, byte[]?[] tuple, int level, BatchContext batch, Func<MultiPartName, SqlValue> resolve)
    {
        JoinDiagnostics.Sink?.Add($"{kind}:NestedLoopRangeSeek");
        List<BooleanExpression> predicates = [on];
        var shape = new SeekConjunctShape();
        var usage = new IndexUsageAccounting.SeekedIndexMemo();
        (int IndexId, bool Seeks)? charged = null;
        var runtime = new RuntimeContext(resolve, batch);
        var table = right.BackingTable!;
        var (outerRows, sought) = (0L, 0L);
        foreach (var _ in left)
        {
            batch.ThrowIfCancelled();
            var candidates = -1;
            var seeked = outerRows < RangeSeeksBeforeJudging || sought * RangeSpanGateDivisor <= outerRows * table.Heap.RowCount
                ? NarrowedRows(right, predicates, batch, resolve, null, out candidates, out var _, shape: shape)
                : default;
            outerRows++;
            sought += candidates < 0 ? table.Heap.RowCount : candidates;
            if (seeked.Rows is not null)
            {
                if (seeked.Seeks)
                    charged ??= ChargedIndex(right, ConjunctsOf(predicates), seeked.SeekOrdinals, seeks: true, batch);
                FromSource.NoteRead(table, seeked.SeekOrdinals, seeked.Seeks, seeked.Equality, batch, usage, charged);
            }
            var matched = false;
            foreach (var row in seeked.Rows ?? right.RowsFor(batch))
            {
                tuple[level] = row;
                if (on.Run(runtime) == true)
                {
                    matched = true;
                    yield return tuple;
                }
            }
            tuple[level] = null;
            if (kind == JoinKind.Left && !matched)
                yield return tuple;
        }
    }

    // How many outer rows seek their ranges before what they found is judged.
    private const int RangeSeeksBeforeJudging = 16;

    // Replays buffered outer-slot snapshots into the shared tuple, one yield
    // each — the enumerable form HashEquiJoin's probe phase consumes.
    private static IEnumerable<byte[]?[]> Replay(List<byte[]?[]> buffer, byte[]?[] tuple, int level)
    {
        foreach (var snap in buffer)
        {
            Array.Copy(snap, tuple, level);
            yield return tuple;
        }
    }

    // Replay then drain the remaining outer enumerator (positioned just past the
    // last buffered row), so the hash path sees the full outer stream in order.
    private static IEnumerable<byte[]?[]> ReplayThenContinue(List<byte[]?[]> buffer, IEnumerator<byte[]?[]> rest, byte[]?[] tuple, int level)
    {
        foreach (var snap in buffer)
        {
            Array.Copy(snap, tuple, level);
            yield return tuple;
        }

        while (rest.MoveNext())
            yield return tuple;
    }

    /// <summary>
    /// Hash equi-join shared across INNER / LEFT / RIGHT / FULL: materialize
    /// and index the right source by the promoted equality keys, then probe
    /// once per upstream tuple. <paramref name="emitUnmatchedLeft"/> NULL-fills
    /// the right slot for an upstream row with no match (LEFT / FULL);
    /// <paramref name="emitUnmatchedRight"/> tracks a matched bitmap and, after
    /// upstream is exhausted, emits each unmatched right row with the left
    /// slots NULL-filled (RIGHT / FULL). NULL-keyed rows never match (NULL =
    /// NULL is UNKNOWN) but are retained for the unmatched-right tail.
    /// </summary>
    private static IEnumerable<byte[]?[]> HashEquiJoin(
        IEnumerable<byte[]?[]> left,
        FromSource right,
        EquiJoinPlan plan,
        byte[]?[] tuple,
        int level,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        bool emitUnmatchedLeft,
        bool emitUnmatchedRight,
        int first = 0)
    {
        // Real reads the left side first, and one without a row leaves every key
        // of the right uncomputed, where converting one might raise — except
        // that an inner join may seek the left's table by its key instead, for
        // rows of the right it reads first (probed 2027-01-01 against SQL Server
        // 2025: STRING_SPLIT's 'a' joined to an int column of an empty table is
        // no row over a heap, and Msg 245 over that column's primary key).
        using var lefts = left.GetEnumerator();
        var leftHasRow = lefts.MoveNext();
        if (!leftHasRow && !emitUnmatchedRight && (emitUnmatchedLeft || !plan.MaySeekLeft()))
            yield break;

        var runtime = new RuntimeContext(resolve, batch);

        // Bucket membership is a forward-linked chain over row ordinals —
        // buckets[key] holds the chain's (head, tail) and next[ordinal] links
        // to the same key's following row — rather than a List<int> per key:
        // one shared next list replaces the per-key list allocations and their
        // growth churn, which profiling showed as the hash build's dominant
        // cost on a 228k-row build side. Forward links keep probe emission in
        // build order, matching the per-key List's insertion order exactly.
        // Key computation writes into one reused scratch array per side —
        // per-row key arrays were the third-largest allocation source in the
        // profile. A scratch-backed SqlValueKey is safe for transient
        // dictionary lookups (equality reads the components, nothing retains
        // them); only the build side's first-occurrence insert stores the key,
        // and it hands the scratch itself over and takes a fresh one rather
        // than cloning — one allocation per distinct key either way, without
        // the clone helper's copy on top.
        //
        // The bucket chain is appended through a ref into the value slot, so a
        // build row costs ONE hash-and-probe: the earlier shape asked
        // TryGetValue and then wrote through the indexer, hashing every
        // repeated key twice, which profiling put at a third of a 228k-row
        // build's CPU. Both row lists are sized from the backing table's row
        // count where there is one, which retires the doubling copies.
        //
        // A join on one integer key buckets by the value itself
        // (IntegerKeyed): equal values of the one promoted type are equal
        // integers, so a long keys the chains exactly as the tuple key would,
        // without an array per distinct key or the tuple key's hashing and
        // equality per probe.
        var keyScratch = new SqlValue[plan.Keys.Length];
        List<byte[]> rightRows;
        List<int> next;
        Dictionary<SqlValueKey, (int Head, int Tail)>? buckets = null;
        Dictionary<long, (int Head, int Tail)>? integerBuckets = null;
        // A whole cached catalog view carries an index built once per
        // generation of its rowset, keyed exactly as this build would key it.
        // Real's plan for a RIGHT join keeps to that only over a lone table or
        // query on its left, and for a FULL one by its shape (probed
        // 2027-01-01), which computes its keys here.
        if (!leftHasRow && emitUnmatchedRight && !emitUnmatchedLeft && level == 1 && right.CatalogRows is null)
        {
            (rightRows, next) = ([.. right.RowsFor(batch)], []);
        }
        else if (right.CatalogRows is { } cachedCatalog)
        {
            var ordinals = new int[plan.Keys.Length];
            var keyTypes = new SqlType[plan.Keys.Length];
            for (var k = 0; k < plan.Keys.Length; k++)
            {
                ordinals[k] = plan.Keys[k].RightOrdinal;
                keyTypes[k] = plan.Keys[k].Common;
            }
            var index = cachedCatalog.IndexOn(ordinals, keyTypes);
            CatalogPushdownDiagnostics.Sink?.Add($"IndexJoin({cachedCatalog.View.Name})");
            rightRows = cachedCatalog.Rows;
            next = index.Next;
            buckets = index.Buckets;
        }
        else if (IntegerKeyed(plan))
        {
            (rightRows, next, integerBuckets) = BuildIntegerHashSide(right, plan.Keys[0], tuple, level, batch, runtime);
            if (!batch.CurrentStatement.WritesRows)
                batch.Connection.StatementIo?.UseWorktable(hashJoin: true);
        }
        else
        {
            (rightRows, next, buckets) = BuildHashSide(right, plan, tuple, level, batch, runtime);
            // Real's plan joins a write's sources by nested loops where it
            // hashes a query's.
            if (!batch.CurrentStatement.WritesRows)
                batch.Connection.StatementIo?.UseWorktable(hashJoin: true);
        }

        // Only RIGHT / FULL read the matched bitmap; INNER / LEFT would pay a
        // write per emitted row for something nothing looks at.
        var matchedRight = emitUnmatchedRight ? new bool[rightRows.Count] : [];

        // An empty build matches nothing, so no probe key is computed — a
        // computed key that would raise for some left row stays silent, as
        // it does under the nested loop and under real's hash join, which
        // doesn't read its probe side past an empty build.
        for (; leftHasRow; leftHasRow = lefts.MoveNext())
        {
            batch.ThrowIfCancelled();
            var matchedLeft = false;
            if (rightRows.Count > 0 && (integerBuckets is not null
                ? TryComputeIntegerKey(plan.Keys[0], plan.Keys[0].Left.Run(runtime), out var probeInteger) && integerBuckets.TryGetValue(probeInteger, out var probeChain)
                : TryComputeKeyInto(plan.Keys, runtime, rightSide: false, keyScratch, out var probeKey) && buckets!.TryGetValue(probeKey, out probeChain)))
            {
                for (var ordinal = probeChain.Head; ordinal != -1; ordinal = next[ordinal])
                {
                    tuple[level] = rightRows[ordinal];
                    if (ResidualMatches(plan.Residual, runtime))
                    {
                        matchedLeft = true;
                        if (emitUnmatchedRight)
                            matchedRight[ordinal] = true;
                        yield return tuple;
                    }
                }
                tuple[level] = null;
            }
            if (emitUnmatchedLeft && !matchedLeft)
                yield return tuple;
        }

        if (!emitUnmatchedRight)
            yield break;

        for (var j = first; j < level; j++)
            tuple[j] = null;
        for (var i = 0; i < rightRows.Count; i++)
        {
            if (matchedRight[i])
                continue;
            tuple[level] = rightRows[i];
            yield return tuple;
        }
        tuple[level] = null;
    }

    /// <summary>
    /// An INNER or LEFT join whose ON predicate holds only through an OR of
    /// equalities (<see cref="TryPlanDisjunctiveJoin"/>): the right rows are
    /// read once and bucketed by each disjunct's keys, and each left row
    /// judges the whole predicate over the rows its keys find in any bucket,
    /// in the right side's order — the rows the nested loop would pass, since
    /// a row no disjunct's equality holds for can't — where the nested loop
    /// judged it over every row. Or one whose one equality computes over the
    /// right row (<see cref="TryPlanComputedJoin"/>), a branch of its own.
    /// </summary>
    /// <remarks>
    /// A row whose key raises is judged against every row of the other side,
    /// so that the ON raises where the nested loop would have it raise, and not
    /// where another of its conjuncts rules the pair out first.
    /// </remarks>
    private static IEnumerable<byte[]?[]> CandidateHashJoin(
        IEnumerable<byte[]?[]> left,
        FromSource right,
        EquiKey[][] branches,
        JoinSpec join,
        byte[]?[] tuple,
        int level,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        bool emitUnmatchedLeft)
    {
        var runtime = new RuntimeContext(resolve, batch);
        var rightRows = new List<byte[]>(right.BackingTable?.Heap.RowCount ?? 0);
        foreach (var row in right.RowsFor(batch))
            rightRows.Add(row);
        var unkeyed = new List<int>();
        var buckets = new Dictionary<SqlValueKey, List<int>>[branches.Length];
        for (var b = 0; b < branches.Length; b++)
        {
            var keys = branches[b];
            var bucket = buckets[b] = [];
            var keyScratch = new SqlValue[keys.Length];
            for (var i = 0; i < rightRows.Count; i++)
            {
                tuple[level] = rightRows[i];
                if (Key(keys, rightSide: true, keyScratch) is not { } key)
                    continue;
                if (key.ComponentCount == 0)
                {
                    unkeyed.Add(i);
                    continue;
                }
                ref var rows = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(bucket, key, out var existed);
                if (!existed)
                {
                    rows = [];
                    keyScratch = new SqlValue[keys.Length];
                }
                rows!.Add(i);
            }
        }
        tuple[level] = null;
        if (!batch.CurrentStatement.WritesRows)
            batch.Connection.StatementIo?.UseWorktable(hashJoin: true);

        // As in HashEquiJoin, an empty build computes no probe key.
        var probeScratch = branches.Select(static keys => new SqlValue[keys.Length]).ToArray();
        var found = new List<int>();
        foreach (var _ in left)
        {
            batch.ThrowIfCancelled();
            found.Clear();
            found.AddRange(unkeyed);
            for (var b = 0; rightRows.Count > 0 && b < branches.Length; b++)
            {
                if (Key(branches[b], rightSide: false, probeScratch[b]) is not { } probe)
                    continue;
                if (probe.ComponentCount == 0)
                    found.AddRange(Enumerable.Range(0, rightRows.Count));
                else if (buckets[b].TryGetValue(probe, out var rows))
                    found.AddRange(rows);
            }
            found.Sort();
            var matched = false;
            for (var i = 0; i < found.Count; i++)
            {
                if (i > 0 && found[i] == found[i - 1])
                    continue;
                tuple[level] = rightRows[found[i]];
                if (join.OnPredicate!.Run(runtime) == true)
                {
                    matched = true;
                    yield return tuple;
                }
            }
            tuple[level] = null;
            if (emitUnmatchedLeft && !matched)
                yield return tuple;
        }

        // One side's key: null when a component is NULL, which matches
        // nothing, and one of no components when computing it raises.
        SqlValueKey? Key(EquiKey[] keys, bool rightSide, SqlValue[] scratch)
        {
            try
            {
                return TryComputeKeyInto(keys, runtime, rightSide, scratch, out var key) ? key : null;
            }
            catch (SimulatedSqlException error) when (error.MayBeAskedAgain)
            {
                return new SqlValueKey([]);
            }
        }
    }

    /// <summary>
    /// The build side of <see cref="HashEquiJoin"/>: every row of
    /// <paramref name="right"/> in order, and each key's rows as a forward
    /// chain over their ordinals.
    /// </summary>
    private static (List<byte[]> Rows, List<int> Next, Dictionary<SqlValueKey, (int Head, int Tail)> Buckets) BuildHashSide(
        FromSource right, EquiJoinPlan plan, byte[]?[] tuple, int level, BatchContext batch, RuntimeContext runtime)
    {
        var expectedRows = right.BackingTable?.Heap.RowCount ?? 0;
        var rightRows = expectedRows > 0 ? new List<byte[]>(expectedRows) : [];
        var next = expectedRows > 0 ? new List<int>(expectedRows) : [];
        var buckets = new Dictionary<SqlValueKey, (int Head, int Tail)>(plan.Keys.Length == 1 ? DistinctKeysExpected(right, plan.Keys[0]) : 0);
        var keyScratch = new SqlValue[plan.Keys.Length];
        foreach (var row in right.RowsFor(batch))
        {
            tuple[level] = row;
            var ordinal = rightRows.Count;
            rightRows.Add(row);
            next.Add(-1);
            if (TryComputeKeyInto(plan.Keys, runtime, rightSide: true, keyScratch, out var buildKey))
            {
                ref var chain = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(buckets, buildKey, out var existed);
                if (existed)
                {
                    next[chain.Tail] = ordinal;
                    chain.Tail = ordinal;
                }
                else
                {
                    // The dictionary now holds the scratch array as its key;
                    // take a fresh one so the next row doesn't overwrite it.
                    chain = (ordinal, ordinal);
                    keyScratch = new SqlValue[plan.Keys.Length];
                }
            }
        }
        tuple[level] = null;
        return (rightRows, next, buckets);
    }

    /// <summary>
    /// <see cref="BuildHashSide"/> for a join on one integer key
    /// (<see cref="IntegerKeyed"/>), bucketing by the promoted value. The key
    /// column is read straight off the row, as the tuple resolver would read
    /// it at the column <paramref name="key"/> names in its own source, unless
    /// the source evaluates that column itself.
    /// </summary>
    private static (List<byte[]> Rows, List<int> Next, Dictionary<long, (int Head, int Tail)> Buckets) BuildIntegerHashSide(
        FromSource right, EquiKey key, byte[]?[] tuple, int level, BatchContext batch, RuntimeContext runtime)
    {
        var expectedRows = right.BackingTable?.Heap.RowCount ?? 0;
        var rightRows = expectedRows > 0 ? new List<byte[]>(expectedRows) : [];
        var next = expectedRows > 0 ? new List<int>(expectedRows) : [];
        var buckets = new Dictionary<long, (int Head, int Tail)>(DistinctKeysExpected(right, key));
        var direct = right.DeferredColumns?[key.RightOrdinal] is null;
        foreach (var row in right.RowsFor(batch))
        {
            tuple[level] = row;
            var ordinal = rightRows.Count;
            rightRows.Add(row);
            next.Add(-1);
            var raw = direct ? DecodeOrCompute(right, key.RightOrdinal, row, batch) : key.Right.Run(runtime);
            if (TryComputeIntegerKey(key, raw, out var value))
            {
                ref var chain = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(buckets, value, out var existed);
                if (existed)
                {
                    next[chain.Tail] = ordinal;
                    chain.Tail = ordinal;
                }
                else
                {
                    chain = (ordinal, ordinal);
                }
            }
        }
        tuple[level] = null;
        return (rightRows, next, buckets);
    }

    /// <summary>
    /// Whether the join's one key promotes to an integer type, whose values
    /// are equal exactly when their integers are.
    /// </summary>
    private static bool IntegerKeyed(EquiJoinPlan plan) =>
        plan.Keys is [{ Common: var common }]
        && (ReferenceEquals(common, SqlType.Int32) || ReferenceEquals(common, SqlType.BigInt)
            || ReferenceEquals(common, SqlType.SmallInt) || ReferenceEquals(common, SqlType.TinyInt));

    /// <summary>
    /// <paramref name="raw"/>, one side's value of an integer key, promoted
    /// to the key's type as <see cref="TryComputeKeyInto"/> promotes it;
    /// false for a NULL, which no bucket holds.
    /// </summary>
    private static bool TryComputeIntegerKey(EquiKey key, SqlValue raw, out long value)
    {
        if (raw.IsNull)
        {
            value = 0;
            return false;
        }
        value = SqlValue.AsInt64Widened(raw.CoerceTo(key.Common));
        return true;
    }

    /// <summary>
    /// How many distinct values the build side's one key column is expected
    /// to hold, which sizes its buckets so the build doesn't regrow them: the
    /// table's rows where a key constraint or unique index makes the column
    /// unique on its own; else the reciprocal of the density a statistic
    /// leading with the column last measured, which compiling the join's
    /// <c>ON</c> loaded; else none, and the buckets grow as values arrive.
    /// Only a capacity — a stale or missing figure costs a regrowth, never a
    /// different answer.
    /// </summary>
    private static int DistinctKeysExpected(FromSource right, EquiKey key)
    {
        if (right.BackingTable is not { } table)
            return 0;
        var rows = table.Heap.RowCount;
        var column = right.StorageOrdinals is { } ordinals ? ordinals[key.RightOrdinal] : key.RightOrdinal;
        var measured = 0;
        foreach (var constraint in table.KeyConstraints)
        {
            if (!constraint.IsDisabled && constraint.StorageOrdinals is [var only] && only == column)
                return rows;
            if (constraint.FullOrdinals is [var leading, ..] && leading == key.RightOrdinal)
                measured = Math.Max(measured, FromDensity(constraint.Statistics, rows));
        }
        foreach (var index in table.Indexes)
        {
            if (index is { IsUnique: true, IsDisabled: false, Filter: null, KeyColumns: [var only] } && only.StorageOrdinal == column)
                return rows;
            if (index.KeyFullOrdinals is [var leading, ..] && leading == key.RightOrdinal)
                measured = Math.Max(measured, FromDensity(index.Statistics, rows));
        }
        foreach (var statistic in table.UserStatistics)
        {
            if (statistic.ColumnFullOrdinals is [var leading, ..] && leading == key.RightOrdinal)
                measured = Math.Max(measured, FromDensity(statistic.Statistics, rows));
        }
        return measured;

        static int FromDensity(StatisticsState state, int rows) =>
            state.Snapshot is { DensityVector: [{ AllDensity: > 0 and var density }, ..] } ? (int)Math.Min(rows, 1 / density) : 0;
    }

    /// <summary>
    /// Computes the composite bucket key for one side of the join, coercing
    /// each key value to its <see cref="EquiKey.Common"/> promotion type.
    /// Returns false (no bucket) the moment any key value is NULL.
    /// <para>
    /// The returned key wraps <paramref name="values"/>, so it is valid only
    /// until the buffer's next reuse — fine for a dictionary lookup, which
    /// reads the components without retaining them. A caller that stores the
    /// key must clone the buffer first.
    /// </para>
    /// </summary>
    private static bool TryComputeKeyInto(EquiKey[] keys, RuntimeContext runtime, bool rightSide, SqlValue[] values, out SqlValueKey key)
    {
        for (var i = 0; i < keys.Length; i++)
        {
            var raw = (rightSide ? keys[i].Right : keys[i].Left).Run(runtime);
            if (raw.IsNull)
            {
                key = default;
                return false;
            }
            values[i] = raw.CoerceTo(keys[i].Common);
        }
        key = new SqlValueKey(values);
        return true;
    }

    /// <summary>
    /// True when every residual (non-equi) conjunct evaluates to <c>true</c>
    /// for the current tuple — UNKNOWN and false both fail, matching the
    /// <c>== true</c> gate the streaming ON-predicate path applies.
    /// </summary>
    private static bool ResidualMatches(BooleanExpression[] residual, RuntimeContext runtime)
    {
        foreach (var conjunct in residual)
        {
            if (conjunct.Run(runtime) != true)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Resolves a single column reference at <paramref name="columnIndex"/>
    /// in <paramref name="source"/> for the row at <paramref name="bytes"/>.
    /// Stored columns (regular plus persisted-computed) decode directly via
    /// <see cref="RowDecoder.DecodeColumn(ReadOnlySpan{HeapColumn}, ReadOnlySpan{byte}, int, Heap?)"/>
    /// at their storage ordinal. Non-persisted computed columns evaluate
    /// their expression against the source's own row (see
    /// <see cref="ResolveWithinSource"/>), which is the whole scope Msg 1759
    /// leaves such an expression needing.
    /// </summary>
    internal static SqlValue DecodeOrCompute(FromSource source, int columnIndex, byte[] bytes, BatchContext batch)
    {
        if (source.StorageOrdinals is null)
        {
            // A column the reader evaluates itself, read here off its row
            // alone — a read with the whole tuple in hand takes ReadSourceColumn.
            if (source.DeferredColumns is not { } deferred || deferred[columnIndex] is not { } evaluated)
                return RowDecoder.DecodeColumn(source.StoredSchema, source.StoredLayout(), bytes, columnIndex, source.LobStore);
            return evaluated.ReadsOnlyItsRow
                ? evaluated.Evaluate([source], [bytes], 0, batch, outerResolver: null, memo: null)
                : throw new InvalidOperationException($"Column {columnIndex} of '{source.Qualifier}' reads outside its row and was read without the tuple holding it.");
        }

        var column = source.Columns[columnIndex];
        return column.Computed is not { } computedExpr || column.IsPersisted
            ? RowDecoder.DecodeColumn(source.StoredSchema, source.StoredLayout(), bytes, source.StorageOrdinals[columnIndex], source.LobStore)
            : Compute(source, computedExpr, bytes, batch);
    }

    /// <summary>
    /// <see cref="DecodeOrCompute"/>'s non-persisted computed column: its own
    /// method because the resolver's closure, captured from parameters, would
    /// otherwise be allocated on every call, a stored column's decode included
    /// (measured 2026-10-17 as 8 MB of a joined UPDATE's 46 MB over 200k rows).
    /// </summary>
    private static SqlValue Compute(FromSource source, Expression computedExpr, byte[] bytes, BatchContext batch)
    {
        // The expression reads its own table's database, as a module body does.
        var scope = source.BackingTable?.OwningDatabase is { } owner ? ModuleDatabaseScope.Enter(batch.Connection, owner, bindsIdentity: false) : default;
        try
        {
            return computedExpr.Run(new RuntimeContext(name => ResolveWithinSource(source, bytes, batch, name), batch));
        }
        finally
        {
            scope.Exit();
        }
    }

    /// <summary>
    /// Resolves one name inside a computed column's own expression, against the
    /// <em>source's own row</em> rather than the enclosing tuple.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A computed column may only name stored columns of its own table — Msg
    /// 1759 refuses a computed-of-computed at declaration — so the source's row
    /// is the whole scope its expression needs, and handing it the caller's
    /// tuple-wide resolver was actively wrong: under
    /// <c>deleted d JOIN inserted i</c> the two pseudo-tables expose the same
    /// column names, so evaluating <c>d.c</c>'s <c>a * 10</c> through the tuple
    /// reported Msg 209 on a statement real answers. The scan-prefilter path
    /// passed a <em>throwing</em> resolver for the same argument and so refused
    /// a computed column outright.
    /// </para>
    /// <para>
    /// Matched on the leaf name, as <c>EvaluateComputedColumns</c> matches it —
    /// a computed column's definition carries no qualifier. The recursive call
    /// costs nothing in practice for the same Msg 1759 reason: the column it
    /// lands on is always stored.
    /// </para>
    /// </remarks>
    private static SqlValue ResolveWithinSource(FromSource source, byte[] bytes, BatchContext batch, MultiPartName name)
    {
        for (var i = 0; i < source.ColumnNames.Length; i++)
        {
            if (source.IsColumn(i, name.Leaf))
                return DecodeOrCompute(source, i, bytes, batch);
        }

        throw SimulatedSqlException.InvalidColumnName(name);
    }
}
