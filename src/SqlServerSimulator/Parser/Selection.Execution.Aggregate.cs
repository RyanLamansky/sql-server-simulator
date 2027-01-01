using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Aggregate-mode executor for SELECTs that carry aggregates, GROUP BY, or
/// HAVING. Streams every input tuple through each projection aggregate's
/// accumulator (per group when GROUP BY is in play), then projects one
/// output row per group.
/// </summary>
internal sealed partial class Selection
{
    /// <summary>
    /// Aggregate-mode executor. Buffers WHERE-filtered input rows once, then
    /// iterates each grouping set (or a single synthesized empty set when
    /// GROUP BY is absent) and partitions the buffer by that set's column
    /// values, accumulating aggregates per partition. Projection runs once
    /// per group with a grouped-away resolver: references to GROUP BY
    /// columns not in the current set return typed NULL (matching SQL
    /// Server's subtotal/total-row semantics), references to other columns
    /// in the parent scope chain through <paramref name="outerResolver"/>.
    /// HAVING runs per group after finalization; any window, then TOP /
    /// OFFSET / FETCH, apply to the concatenated stream across all grouping
    /// sets. Without GROUP BY the output is exactly one row even for empty
    /// input (SQL Server's implicit-empty-GROUP-BY rule).
    /// </summary>
    private static List<SqlValue[]> BuildAggregateProjectionRows(
        FromSource[] sources,
        JoinSpec[] joins,
        Func<MultiPartName, SqlType> resolveColumnType,
        List<Expression> expressions,
        FromClause fromClause,
        string[] outputColumnNames,
        List<OrderBySpec> orderByItems,
        List<AggregateExpression> aggregates,
        List<WindowExpression> windows,
        SqlType[] windowOperandTypes,
        SqlType[] windowResultTypes,
        TopSpec top,
        int? offsetCount,
        int? fetchCount,
        bool distinct,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
        => BuildAggregateProjectionRowsCore(
               sources, joins, resolveColumnType, expressions, fromClause, outputColumnNames, orderByItems,
               aggregates, windows, windowOperandTypes, windowResultTypes, top, offsetCount, fetchCount,
               distinct, batch, outerResolver, allowParallel: true)
           ?? BuildAggregateProjectionRowsCore(
               sources, joins, resolveColumnType, expressions, fromClause, outputColumnNames, orderByItems,
               aggregates, windows, windowOperandTypes, windowResultTypes, top, offsetCount, fetchCount,
               distinct, batch, outerResolver, allowParallel: false)!;

    /// <summary>
    /// The executor proper. Returns <see langword="null"/> — and only when
    /// <paramref name="allowParallel"/> was set — to say that the parallel
    /// accumulation was abandoned and the statement has to run again serially:
    /// a worker raised, a merge proved inexact, or the producer raised once
    /// workers existed. The re-run is the canonical row order, so whatever the
    /// abandoned attempt saw is discarded rather than reported. See
    /// <c>Selection.Execution.AggregateParallel.cs</c>.
    /// </summary>
    private static List<SqlValue[]>? BuildAggregateProjectionRowsCore(
        FromSource[] sources,
        JoinSpec[] joins,
        Func<MultiPartName, SqlType> resolveColumnType,
        List<Expression> expressions,
        FromClause fromClause,
        string[] outputColumnNames,
        List<OrderBySpec> orderByItems,
        List<AggregateExpression> aggregates,
        List<WindowExpression> windows,
        SqlType[] windowOperandTypes,
        SqlType[] windowResultTypes,
        TopSpec top,
        int? offsetCount,
        int? fetchCount,
        bool distinct,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        bool allowParallel)
    {
        if (top.Count == 0 && top.Percent is null)
            return [];
        var memo = new SourceColumnMemo();

        var aggregateOperandTypes = new SqlType[aggregates.Count];
        var aggregateResultTypes = new SqlType[aggregates.Count];
        for (var i = 0; i < aggregates.Count; i++)
        {
            aggregateOperandTypes[i] = aggregates[i].Operand?.GetSqlType(batch, resolveColumnType) ?? SqlType.Int32;
            aggregateResultTypes[i] = aggregates[i].GetSqlType(batch, resolveColumnType);
        }

        GroupState NewGroup(SqlValue[] keyValues)
        {
            var freshAggregators = new Aggregator[aggregates.Count];
            for (var i = 0; i < aggregates.Count; i++)
                freshAggregators[i] = Aggregator.Create(aggregates[i], aggregateOperandTypes[i], aggregateResultTypes[i], batch: batch);
            return new(keyValues, freshAggregators);
        }

        // How real sorts what it groups, and whether that is the ORDER BY's order too.
        var groupsSatisfyOrderBy = false;
        var groupSort = fromClause.GroupingSets.Count == 1
            ? GroupSortOrder(sources, joins, fromClause.GroupingSets[0], orderByItems, expressions, outputColumnNames, aggregates: aggregates.Count > 0, out groupsSatisfyOrderBy)
            : null;

        // Narrow a single-base-table source by an equality seek when WHERE
        // carries an indexable conjunct — the same acceleration the
        // non-aggregate projector applies. The matched conjuncts stay in
        // Excluders as residual filters below, so the aggregate sees exactly
        // the WHERE-passing rows (e.g. SELECT SUM(x) ... WHERE indexedcol = @v
        // seeks instead of scanning the whole heap).
        var projectionGroupingKeys = fromClause.GroupingSetsWritten ? ProjectionGroupingKeys(sources, expressions, fromClause) : null;
        ShapeKey[] currentSetKeys = [];

        // MIN / MAX read off an index's ends answer the one implicit group
        // without the rows being read at all (TryReadIndexEnds).
        var indexEnds = fromClause.GroupingSets.Count == 0 && fromClause.GroupByAllFilter is null && windows.Count == 0
            ? TryReadIndexEnds(sources, joins, fromClause.Excluders, aggregates, batch, outerResolver)
            : null;
        // One whose result tells the order its rows come in, WITHIN GROUP's first.
        var inputOrdered = aggregates.Find(static aggregate => aggregate is { OrderBy.Count: > 0, OperandUnreachable: false, ResultUnread: false })
            ?? aggregates.Find(static aggregate => aggregate is
            {
                Kind: AggregateKind.StringAgg or AggregateKind.JsonArrayAgg or AggregateKind.JsonObjectAgg or AggregateKind.ClrAggregate, OperandUnreachable: false, ResultUnread: false,
            });
        var arrivesGrouped = false;
        var where = fromClause.Excluders;
        if (indexEnds is null)
        {
            var single = sources.Length == 1 && joins.Length == 0 ? sources[0] : null;
            sources = MaybeApplyIndexSeek(sources, joins, fromClause.Excluders, batch, outerResolver, where: true);
            // The rows' order shows in an aggregate that keeps it, and in the
            // groups themselves where a unique key leaves nothing to group.
            if (single is not null && ReferenceEquals(sources[0], single) && fromClause.GroupingSets.Count <= 1
                && (inputOrdered is not null || (fromClause.GroupingSets.Count == 1 && groupSort is null)))
            {
                var grouping = fromClause.GroupingSets.Count == 1 ? fromClause.GroupingSets[0] : [];
                var (index, direction) = IndexInOrder(single, grouping, groupSort, inputOrdered?.OrderBy);
                sources = [InScannedIndexOrder(single, fromClause.Excluders, batch, outerResolver, index, direction < 0)];
                arrivesGrouped = index is not null && !ReferenceEquals(sources[0], single);
            }
            sources = ChargedToFilteredIndex(sources, fromClause.Excluders, batch);
            (sources, joins, where) = NarrowJoinSources(sources, joins, where, batch, outerResolver);
        }

        // Effective grouping sets: parser-built list, or a single synthesized
        // empty set when GROUP BY is absent (the implicit "all rows are one
        // group" case for queries that have aggregates but no GROUP BY).
        var effectiveSets = fromClause.GroupingSets;
        if (effectiveSets.Count == 0)
            effectiveSets = [[]];

        // Row-invariant resolution scaffolding is hoisted out of every per-row
        // loop below: `currentTuple` is a mutable capture rewritten per row,
        // and the resolver is a cached delegate (see
        // EnumerateJoinedRows), so each loop allocates one closure + one
        // delegate + one RuntimeContext TOTAL instead of several per row —
        // per-row delegate churn dominated the allocation profile.
        // `keyScratch` is the same idea for the grouping key, and
        // `ungroupedState` the implicit whole-input group (see Accumulate).
        var keyScratch = Array.Empty<SqlValue>();
        var ungroupedState = default(GroupState);
        var currentTuple = default(byte[]?[])!;
        SqlValue resolveColumn(MultiPartName name) => ResolveAcrossTuple(sources, currentTuple, name, batch, outerResolver, memo);
        var rowRuntime = new RuntimeContext(resolveColumn, batch);

        // The groups are built straight off the enumeration and nothing is
        // buffered. One grouping set — no GROUP BY at all, or a plain GROUP BY
        // — keeps one group map; ROLLUP / CUBE / GROUPING SETS keep one per
        // set and hand each row to every one in turn, so each set still sees
        // the rows in input order.
        //
        // Streaming is also what real does: its plan pipelines Filter into
        // Stream/Hash Aggregate, so an aggregate operand that raises on an
        // early row preempts a WHERE that would have raised on a later one
        // (probe-confirmed — `SELECT SUM(1/a) … WHERE CAST(s AS int) > 0` over
        // a table whose first row zeroes `a` and whose last row's `s` isn't
        // numeric reports Msg 8134, not the conversion error).
        var streaming = effectiveSets.Count == 1;
        var streamedGroups = streaming ? NewGroupMap(effectiveSets[0]) : null;
        Dictionary<SqlValueKey, GroupState>[]? setGroups = null;
        GroupState?[]? setWholeInputs = null;
        if (!streaming)
        {
            setGroups = new Dictionary<SqlValueKey, GroupState>[effectiveSets.Count];
            setWholeInputs = new GroupState?[effectiveSets.Count];
            for (var s = 0; s < setGroups.Length; s++)
            {
                setGroups[s] = NewGroupMap(effectiveSets[s]);
                setWholeInputs[s] = ungroupedState;
            }
        }

        // Past ParallelRowThreshold rows the per-row consumer work — WHERE,
        // grouping key, aggregate operands, and the decoding all three trigger
        // — forks across worker threads while this thread keeps producing the
        // stream. Deciding mid-stream needs no cardinality estimate and leaves
        // a small query paying nothing; the prefix's groups are already in
        // `streamedGroups` and take part in the merge. See
        // Selection.Execution.AggregateParallel.cs for the gates, the
        // merge contract and the error rule.
        ParallelGroupedAccumulation? parallel = null;
        var groupAllFilter = fromClause.GroupByAllFilter;
        var withinGroup = inputOrdered is not null && groupAllFilter is null && !arrivesGrouped && fromClause.GroupingSets is [{ Length: > 0 }] && (groupSort is not null || inputOrdered.OrderBy is { Count: > 0 })
            ? inputOrdered.OrderBy ?? []
            : null;
        // An array, which a loop for every row reads without an enumerator.
        BooleanExpression[] excluders = withinGroup is null ? [.. where] : [];
        var parallelConsidered = !allowParallel || !streaming || windows.Count > 0 || groupAllFilter is not null || withinGroup is not null;
        var enumeratedRows = 0L;
        var groupedAnyRow = false;
        try
        {
            foreach (var tuple in indexEnds is not null ? []
                : withinGroup is null ? EnumerateJoinedRows(sources, joins, batch, outerResolver)
                : SortedByGroup(withinGroup))
            {
                var rowOrdinal = enumeratedRows++;
                if (parallel is not null)
                {
                    parallel.Offer(tuple, rowOrdinal);
                    continue;
                }

                // Judged on rows *enumerated*, not on rows the WHERE kept: a
                // filter that keeps almost nothing still costs a full read, and
                // that read is exactly what the fork is meant to share.
                if (!parallelConsidered && enumeratedRows >= ParallelRowThreshold)
                {
                    parallelConsidered = true;
                    parallel = ParallelGroupedAccumulation.TryEngage(
                        sources, effectiveSets[0], where, aggregates, aggregateResultTypes,
                        batch, NewGroup, outerResolver, (int)enumeratedRows, streamedGroups!.Count);
                    if (parallel is not null)
                    {
                        parallel.Offer(tuple, rowOrdinal);
                        continue;
                    }
                }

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

                // GROUP BY ALL: the row forms its group whatever its WHERE
                // says, and feeds the aggregates only when the WHERE keeps it.
                var feedsAggregates = true;
                if (groupAllFilter is not null)
                {
                    groupedAnyRow = true;
                    foreach (var conjunct in groupAllFilter)
                    {
                        if (conjunct.Run(rowRuntime) != true)
                        {
                            feedsAggregates = false;
                            break;
                        }
                    }
                }

                if (streamedGroups is not null)
                {
                    Accumulate(streamedGroups, effectiveSets[0], tuple, tupleIsShared: true, feedsAggregates);
                    continue;
                }

                for (var s = 0; s < setGroups!.Length; s++)
                {
                    ungroupedState = setWholeInputs![s];
                    Accumulate(setGroups[s], effectiveSets[s], tuple, tupleIsShared: true, feedsAggregates);
                }
            }

            if (parallel is not null && !parallel.TryComplete(streamedGroups!, out var workerFaulted))
            {
                AggregateDiagnostics.Sink?.Add(workerFaulted ? "Aggregate:SerialRerun(error)" : "Aggregate:SerialRerun(merge)");
                return null;
            }

            if (groupedAnyRow && GroupByAllWarns(aggregates, sources, groupAllFilter!))
                batch.CurrentStatement.NullEliminated = true;
            for (var i = 0; indexEnds is not null && i < indexEnds.Length; i++)
            {
                if (indexEnds[i] is { } end)
                    ungroupedState!.Aggregators[i].Add(end);
            }
        }
        catch (SimulatedSqlException accumulationError) when (parallel is null)
        {
            // Every input row is read before the first group leaves, so no
            // INSERT draw precedes an error raised reading them — a derived
            // table's select list included.
            accumulationError.RaisedInRowProjection = false;
            accumulationError.HeldRowsDrawn = null;
            throw;
        }
#pragma warning disable CA1031 // Deliberate: the catch is the parallel path's whole error contract — every kind is discarded and re-raised, in order, by the serial re-run below.
        catch (Exception) when (parallel is not null)
        {
            // Whatever raised — a worker's row, or this thread's own — the
            // serial re-run is the canonical order and reports the canonical
            // error, so this attempt is discarded whole.
            parallel.Cancel();
            AggregateDiagnostics.Sink?.Add("Aggregate:SerialRerun(error)");
            return null;
        }
#pragma warning restore CA1031
        finally
        {
            parallel?.Dispose();
        }

        var output = new List<(SqlValue[] OrderKeys, SqlValue[] Row)>();

        // A small `TOP (n)` / `FETCH` over the sorted group stream keeps only
        // the n best groups in a bounded heap instead of sorting every group —
        // the same path the row-level projection takes, applied to the grouped
        // stream. Ineligible shapes (PERCENT, WITH TIES, OFFSET, DISTINCT) fall
        // back to the full sort below.
        var topNGroups = TopNHeapCap(orderByItems, distinct, top, offsetCount, fetchCount) is { } topNCap
            ? RankingFor<SqlValue[]>(orderByItems, top, offsetCount, fetchCount, arrivalTies: groupsSatisfyOrderBy)
            : null;
        // An assigning query's groups are assigned from in the order the sort
        // leaves them, so what is sorted is each one's place here.
        List<(Expression[] GroupingSet, GroupState State, SqlValue[] AggregateValues, SqlValue[] WindowValues)>? assignedGroups = AssignsInOrder(expressions, orderByItems) ? [] : null;
        // Whether that is row by row, how many of its groups the HAVING keeps may decide.
        var settling = assignedGroups is not null && batch.CurrentStatement.AssigningSort is { OfGroups: true } assigning && ReferenceEquals(expressions[0], assigning.Assignments[0]) ? assigning : null;
        var placeOfCount = settling?.PlaceOfCount(aggregates) ?? -1;
        var (groupsAsked, rowsGrouped) = (0, 0L);
        var projectionScratch = topNGroups is null ? [] : new SqlValue[expressions.Count];
        var orderKeyScratch = topNGroups is null ? [] : new SqlValue[orderByItems.Count];
        var groupSequence = 0;

        // Window pass input. A window in a grouped SELECT spans the query's
        // *whole* grouped result — with ROLLUP / CUBE / GROUPING SETS that
        // means every set's groups as one row set, subtotal and grand-total
        // rows included (probe-confirmed: `SUM(SUM(x)) OVER ()` over
        // `ROLLUP(a)` totals the leaf rows *and* the grand-total row). So the
        // set loop below only buffers survivors, and the single window pass
        // runs after it over the concatenation. Each survivor carries its own
        // grouping set, since GROUPING() / GROUPING_ID() inside a PARTITION BY
        // or window operand reads the group's set, not the loop's.
        var windowSurvivors = windows.Count > 0
            ? new List<(Expression[] GroupingSet, GroupState State, SqlValue[] AggregateValues)>()
            : null;

        // Per-group resolution scaffolding, hoisted out of the grouping-set
        // loop like the per-row loops above: `currentGroupingSet` /
        // `currentState` / `currentProjected` are mutable captures rewritten
        // per set and per group, and each resolver is converted to a delegate
        // once — a large-group-count GROUP BY (one group per customer)
        // evaluated several expressions per group through fresh delegates
        // otherwise.
        Expression[] currentGroupingSet = [];
        var currentState = default(GroupState)!;
        var currentProjected = default(SqlValue[])!;
        SqlValue resolveByGroupKey(MultiPartName name)
        {
            for (var i = 0; i < currentGroupingSet.Length; i++)
            {
                // Qualifier-aware: matching on the leaf alone made a
                // projected `p.name` bind to a `b.name` grouping key
                // whenever a join brought both into scope.
                if (currentGroupingSet[i] is Reference r
                    && SourceReferenceMatches(r.ReferencedName, name))
                {
                    return currentState.KeyValues[i];
                }
            }
            // Column appears in another grouping set but not this one
            // — return typed NULL to surface the subtotal/total-row
            // semantic. The type comes from the column-type resolver.
            foreach (var expr in fromClause.AllGroupingExpressions)
            {
                if (expr is Reference r
                    && SourceReferenceMatches(r.ReferencedName, name))
                {
                    return SqlValue.Null(expr.GetSqlType(batch, resolveColumnType));
                }
            }

            // A column named only inside grouping expressions this set groups
            // away reads as NULL, which makes the grouped-away expression over
            // it NULL in a subtotal or total row — `SELECT a + 1 … GROUP BY
            // ROLLUP(a + 1)` answers NULL in its total row (probe-confirmed
            // 2026-09-23). Real matches the whole expression; reading the
            // column instead differs only for a column shared between a kept
            // and a grouped-away expression.
            if (!NamedIn(currentGroupingSet, name) && NamedIn(fromClause.AllGroupingExpressions, name))
                return SqlValue.Null(resolveColumnType(name));

            // Column referenced inside one of this (non-empty) set's
            // grouping expressions: resolve against the group's
            // representative row. ResolveAcrossTuple itself falls back
            // to the outer resolver / Msg 207 when the name isn't a
            // source column, so this subsumes the outer-or-throw tail.
            return currentGroupingSet.Length > 0 && currentState.Representative is { } rep
                ? ResolveAcrossTuple(sources, rep, name, batch, outerResolver, memo)
                : outerResolver is not null
                    ? outerResolver(name)
                    : throw SimulatedSqlException.InvalidColumnName(name);
        }

        // The current group's value of a grouping expression a clause reads
        // within another (Parenthesized.GroupingKey).
        Dictionary<Expression[], ShapeKey[]>? shapesOfSets = null;
        SqlValue ReadGroupingKey(int place)
        {
            shapesOfSets ??= new(ReferenceEqualityComparer.Instance);
            if (!shapesOfSets.TryGetValue(currentGroupingSet, out var shapes))
                shapesOfSets[currentGroupingSet] = shapes = Array.ConvertAll(currentGroupingSet, grouping => GroupingKey(sources, Peel(grouping)));
            var (shape, expression) = fromClause.ReadGroupingKeys[place];
            return Array.IndexOf(shapes, shape) is >= 0 and var position
                ? currentState.KeyValues[position]
                : SqlValue.Null(expression.GetSqlType(batch, resolveColumnType));
        }

        // What GROUPING asks of a group, one for each grouping set.
        Dictionary<Expression[], GroupingScope>? scopesOfSets = null;
        GroupingScope ScopeOf(Expression[] groupingSet)
        {
            scopesOfSets ??= new(ReferenceEqualityComparer.Instance);
            if (!scopesOfSets.TryGetValue(groupingSet, out var scope))
                scopesOfSets[groupingSet] = scope = new(groupingSet, fromClause.AllGroupingExpressions, sources, ReadGroupingKey);
            return scope;
        }

        static bool NamedIn(IEnumerable<Expression> groupingExpressions, MultiPartName name)
        {
            var found = false;
            foreach (var expression in groupingExpressions)
                expression.VisitColumnReferences(named => found |= SourceReferenceMatches(named, name));
            return found;
        }

        var groupRuntime = new RuntimeContext(resolveByGroupKey, batch);

        // Resolves an ORDER BY item's column references against this
        // group's output (alias / select-list name first), then through
        // the grouped-key resolver — so ORDER BY can reference a select
        // alias, a grouped column, or a grouping expression.
        var orderTermMayNameAlias = false;
        SqlValue ResolveOrderName(MultiPartName name)
        {
            // A qualified term names a source column, never an output
            // alias — the same rule the non-grouped ORDER BY follows.
            // Matching on the leaf alone made `ORDER BY publisher.name`
            // bind to a projected `book.name` across a join.
            if (name.ImmediateQualifier is null && orderTermMayNameAlias)
            {
                for (var j = 0; j < outputColumnNames.Length; j++)
                {
                    if (name.LeafIs(outputColumnNames[j]))
                        return currentProjected[j];
                }
            }

            return resolveByGroupKey(name);
        }

        var orderRuntime = new RuntimeContext(ResolveOrderName, batch);

        // How many of one grouping set's groups real's plan passes on ahead of
        // `failing`: those HAVING keeps that come before it in the output
        // order — the ORDER BY's, or the implicit key order, or arrival. Null
        // when that order needs the select list (an ordinal or an alias term,
        // which real sorts on after computing it, so nothing leaves first) or
        // when settling it raises.
        int? GroupsAheadOf(Dictionary<SqlValueKey, GroupState> groups, GroupState failing, (int[] Positions, bool[] Descending)? implicitOrder)
        {
            foreach (var item in orderByItems)
            {
                if (item.IsOrdinal
                    || (item is { MayNameAlias: true, Expr: { } written } && UnwrapParentheses(written) is Reference { ReferencedName: { ImmediateQualifier: null } name }
                        && Array.Exists(outputColumnNames, output => name.LeafIs(output))))
                {
                    return null;
                }
            }

            SqlValue[] OrderKeysOf(GroupState group)
            {
                currentState = group;
                for (var i = 0; i < aggregates.Count; i++)
                    aggregates[i].BindResult(batch, group.Aggregators[i].Result());
                var keys = new SqlValue[orderByItems.Count];
                for (var k = 0; k < orderByItems.Count; k++)
                {
                    orderTermMayNameAlias = false;
                    keys[k] = orderByItems[k].Expr!.Run(orderRuntime);
                }
                return keys;
            }

            try
            {
                var failingKeys = orderByItems.Count == 0 ? [] : OrderKeysOf(failing);
                var ahead = 0;
                var arrivedBefore = true;
                foreach (var (_, group) in groups)
                {
                    if (ReferenceEquals(group, failing))
                    {
                        arrivedBefore = false;
                        continue;
                    }
                    var keys = OrderKeysOf(group);
                    if (fromClause.Having is { } having && having.Run(groupRuntime) != true)
                        continue;
                    var order = orderByItems.Count > 0 ? CompareOrderKeys(keys, failingKeys, orderByItems)
                        : implicitOrder is var (positions, descending) ? CompareGroupKeys(group.KeyValues, failing.KeyValues, positions, descending)
                        : 0;
                    if (order < 0 || (order == 0 && arrivedBefore))
                        ahead++;
                }
                return ahead;
            }
            catch (SimulatedSqlException)
            {
                return null;
            }
        }

        // The group map one grouping set accumulates into. An empty set is the
        // implicit whole-input group, which exists even over no rows — and is
        // held aside so the accumulation loop reaches it directly instead of
        // hashing the empty key once per input row (a sixth of an ungrouped
        // aggregate's whole-table scan).
        Dictionary<SqlValueKey, GroupState> NewGroupMap(Expression[] groupingSet)
        {
            var groups = new Dictionary<SqlValueKey, GroupState>();
            ungroupedState = null;
            if (groupingSet.Length == 0)
                groups[SqlValueKey.Empty] = ungroupedState = NewGroup([]);
            return groups;
        }

        // One input row into its group under one grouping set. The key tuple is
        // computed into a reused scratch buffer, which a group's first row
        // hands over to the dictionary and the group state, taking a fresh one
        // — a per-row key array was one allocation per input row where the
        // group count is what actually needs one. The group's slot is found
        // with one hash and probe whether or not the group exists: asking
        // TryGetValue and then inserting hashed every new group's key twice,
        // a GROUP BY of mostly distinct keys nearly every row's.
        //
        // `tupleIsShared` says the caller is handing over the join driver's own
        // mutable tuple, so a retained representative has to be snapshotted.
        void Accumulate(Dictionary<SqlValueKey, GroupState> groups, Expression[] groupingSet, byte[]?[] tuple, bool tupleIsShared, bool feedsAggregates = true)
        {
            GroupState state;
            if (ungroupedState is { } wholeInput)
            {
                state = wholeInput;
            }
            else
            {
                if (keyScratch.Length != groupingSet.Length)
                    keyScratch = new SqlValue[groupingSet.Length];
                for (var i = 0; i < groupingSet.Length; i++)
                    keyScratch[i] = groupingSet[i].Run(rowRuntime);
                ref var slot = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(groups, new SqlValueKey(keyScratch), out var exists);
                if (!exists)
                {
                    slot = NewGroup(keyScratch);
                    keyScratch = new SqlValue[groupingSet.Length];
                }
                state = slot!;
            }

            // Keep the first row that lands in each group as a
            // representative. Within a group every grouping expression is
            // constant, so any projection / HAVING / ORDER BY column buried
            // inside a grouping expression (e.g. OrderDate under
            // GROUP BY MONTH(OrderDate)) resolves correctly against it.
            if (state.Representative is null)
            {
                if (tupleIsShared)
                {
                    var representative = new byte[]?[tuple.Length];
                    Array.Copy(tuple, representative, tuple.Length);
                    state.Representative = representative;
                }
                else
                {
                    state.Representative = tuple;
                }
            }

            if (!feedsAggregates)
                return;

            for (var i = 0; i < aggregates.Count; i++)
            {
                var aggregate = aggregates[i];
                // An arm real settled as unreachable while compiling never
                // supplies a value, so its operand isn't evaluated and the
                // aggregator stays at its empty result — which nothing
                // reads, the arm holding it being unreachable.
                if (aggregate.OperandUnreachable || aggregate.ResultUnread)
                    continue;
                if (state.Aggregators[i] is Aggregators.ClrAggregator clrAggregator)
                {
                    clrAggregator.AccumulateRow(aggregate, rowRuntime);
                    continue;
                }
                if (aggregate.Kind == AggregateKind.StringAgg && state.Aggregators[i] is Aggregators.StringAggAggregator stringAgg)
                {
                    var separatorValue = aggregate.Separator!.Run(rowRuntime);
                    Expressions.StringScalars.RejectLegacyLob(separatorValue, "string_agg", argumentIndex: 2);
                    stringAgg.SetSeparator(separatorValue.IsNull ? string.Empty : separatorValue.AsString);

                    if (aggregate.OrderBy is { } orderBy)
                    {
                        var orderKeys = new SqlValue[orderBy.Count];
                        for (var k = 0; k < orderBy.Count; k++)
                            orderKeys[k] = orderBy[k].Expr!.Run(rowRuntime);
                        stringAgg.AddOrdered(aggregate.Operand!.Run(rowRuntime), orderKeys);
                        continue;
                    }
                }

                // JSON_ARRAYAGG with an in-parens ORDER BY buffers each
                // value + ORDER BY tuple; the aggregator sorts at Result.
                if (aggregate.Kind == AggregateKind.JsonArrayAgg && aggregate.OrderBy is { } jsonOrderBy
                    && state.Aggregators[i] is Aggregators.JsonArrayAggAggregator arrayAgg)
                {
                    var orderKeys = new SqlValue[jsonOrderBy.Count];
                    for (var k = 0; k < jsonOrderBy.Count; k++)
                        orderKeys[k] = jsonOrderBy[k].Expr!.Run(rowRuntime);
                    arrayAgg.AddOrdered(aggregate.Operand!.Run(rowRuntime), orderKeys);
                    continue;
                }

                // The percentile fraction is the statement's, read from the
                // group's first row; the value flows through the generic Add.
                if (state.Aggregators[i] is Aggregators.PercentileAggregator percentile)
                    percentile.SetFraction(aggregate.Separator!.Run(rowRuntime));

                // JSON_OBJECTAGG needs the per-row key set before the value
                // is streamed; the value flows through the generic Add below.
                if (aggregate.Kind == AggregateKind.JsonObjectAgg
                    && state.Aggregators[i] is Aggregators.JsonObjectAggAggregator objectAgg)
                {
                    objectAgg.SetKey(aggregate.KeyExpression!.Run(rowRuntime));
                }

                var operand = aggregate.CountsRowsOnly ? null : aggregate.Operand;
                state.Aggregators[i].Add(operand is null ? SqlValue.Null(SqlType.Int32) : aggregate.ObserveInput(operand.Run(rowRuntime), rowRuntime));
            }
        }

        // The rows the WHERE keeps in the order real feeds the groups of a
        // WITHIN GROUP: one sort, by the group's keys and then by its own, which
        // shows in what it leaves tied. More rows than a sort of real's takes
        // whole go on as they come, each group then sorting its own.
        IEnumerable<byte[]?[]> SortedByGroup(IReadOnlyList<OrderBySpec> withinGroup)
        {
            var grouping = fromClause.GroupingSets[0];
            var (positions, descending) = groupSort ?? ([.. Enumerable.Range(0, grouping.Length)], new bool[grouping.Length]);
            List<(byte[]?[] Tuple, SqlValue[] Keys)>? held = [];
            foreach (var tuple in EnumerateJoinedRows(sources, joins, batch, outerResolver))
            {
                currentTuple = tuple;
                if (!where.TrueForAll(excluder => excluder.Run(rowRuntime) == true))
                    continue;
                if (held?.Count == RunSort.MaxRows)
                {
                    foreach (var (row, _) in held)
                        yield return row;
                    held = null;
                    currentTuple = tuple;
                }
                if (held is null)
                {
                    yield return tuple;
                    continue;
                }
                var keys = new SqlValue[positions.Length + withinGroup.Count];
                for (var i = 0; i < keys.Length; i++)
                    keys[i] = (i < positions.Length ? grouping[positions[i]] : withinGroup[i - positions.Length].Expr!).Run(rowRuntime);
                held.Add(([.. tuple], keys));
            }

            if (held is null)
                yield break;
            RunSort.Sort(held, (a, b) =>
            {
                for (var i = 0; i < a.Keys.Length; i++)
                {
                    var c = CompareSortValues(a.Keys[i], b.Keys[i]);
                    if (c != 0)
                        return (i < positions.Length ? descending[i] : withinGroup[i - positions.Length].Descending) ? -c : c;
                }
                return 0;
            });
            foreach (var (row, _) in held)
                yield return row;
        }

        // With no ORDER BY, the groups leave in the order real's sort-fed Stream
        // Aggregates produce them — see ImplicitKeyOrder and GroupingSetsOrder.
        // The key tuples ride in each output entry's otherwise empty order-key
        // slot, behind the set's index and the group's arrival under several sets.
        // An ORDER BY sorts them from there, which its ties show.
        (int[] Positions, bool[] Descending)? groupOrder = null;
        GroupingSetsOrder? setsOrder = null;
        var sortedFrom = orderByItems.Count != 0 ? groupSort : null;
        if (orderByItems.Count == 0)
        {
            if (fromClause.GroupingSets.Count == 1)
                groupOrder = groupSort;
            else if (fromClause.GroupingSets.Count > 1)
                setsOrder = GroupingSetsOrder.Of(sources, joins, fromClause.GroupingSets, aggregates: aggregates.Count > 0);
        }

        IEnumerable<GroupState> InOrder(Dictionary<SqlValueKey, GroupState> groups)
        {
            if (sortedFrom is not var (positions, descending) || groups.Count is < 2 or > ImplicitOrderSortCap)
                return groups.Values;
            var states = new List<GroupState>(groups.Values);
            states.Sort((a, b) => CompareGroupKeys(a.KeyValues, b.KeyValues, positions, descending));
            return states;
        }

        for (var setIndex = 0; setIndex < effectiveSets.Count; setIndex++)
        {
            var groupingSet = effectiveSets[setIndex];
            currentGroupingSet = groupingSet;
            if (projectionGroupingKeys is not null)
                currentSetKeys = Array.ConvertAll(groupingSet, grouping => GroupingKey(sources, Peel(grouping)));
            var groups = streamedGroups ?? setGroups![setIndex];

            // The whole-input group exists over no rows only when GROUP BY is
            // absent: a written empty set — `GROUP BY ()`, or the grand total
            // of ROLLUP / CUBE / GROUPING SETS — yields no row from empty input
            // (probe-confirmed 2026-09-23 against SQL Server 2025).
            if (fromClause.GroupingSets.Count > 0 && groupingSet.Length == 0
                && groups.TryGetValue(SqlValueKey.Empty, out var wholeInputGroup) && wholeInputGroup.Representative is null)
            {
                _ = groups.Remove(SqlValueKey.Empty);
            }

            // Windowed grouped query: the windows run over this query's
            // *groups*, not its base rows, so the group stream has to be
            // materialized (post-HAVING — probe-confirmed that a window sees
            // only surviving groups) before any window value can be computed.
            // This set's survivors join the cross-set buffer; projection waits
            // for the window pass after the loop. Each survivor caches its
            // aggregate results so re-binding them for the window pass and
            // again for projection doesn't re-run Aggregator.Result() (which
            // sorts, for STRING_AGG / JSON_ARRAYAGG).
            if (windowSurvivors is not null)
            {
                var savedForWindows = batch.Grouping;
                batch.Grouping = ScopeOf(groupingSet);
                try
                {
                    foreach (var state in InOrder(groups))
                    {
                        currentState = state;
                        var aggregateValues = new SqlValue[aggregates.Count];
                        for (var i = 0; i < aggregates.Count; i++)
                        {
                            aggregateValues[i] = state.Aggregators[i].Result();
                            aggregates[i].BindResult(batch, aggregateValues[i]);
                        }

                        if (fromClause.Having is { } havingFilter && havingFilter.Run(groupRuntime) != true)
                            continue;

                        windowSurvivors.Add((groupingSet, state, aggregateValues));
                    }
                }
                finally
                {
                    batch.Grouping = savedForWindows;
                }

                continue;
            }

            foreach (var state in InOrder(groups))
            {
                currentState = state;
                for (var i = 0; i < aggregates.Count; i++)
                    aggregates[i].BindResult(batch, state.Aggregators[i].Result());
                if (settling is not null)
                {
                    groupsAsked++;
                    if (placeOfCount >= 0)
                        rowsGrouped += state.Aggregators[placeOfCount].Result().CoerceTo(SqlType.BigInt).AsInt64;
                }

                // Publish current grouping-set context so GROUPING() /
                // GROUPING_ID() in projection / HAVING expressions can read
                // it. Save & restore around this group's evaluation to keep
                // nested aggregate queries (correlated subqueries) clean.
                var savedGrouping = batch.Grouping;
                batch.Grouping = ScopeOf(groupingSet);

                try
                {
                    if (fromClause.Having is { } having && having.Run(groupRuntime) != true)
                        continue;

                    // Under the bounded heap all but n of these groups are
                    // dropped, so the projection and key tuple are computed into
                    // reused scratch and only copied out on admission.
                    var projected = assignedGroups is not null ? [SqlValue.FromInt32(assignedGroups.Count)]
                        : topNGroups is null ? new SqlValue[expressions.Count] : projectionScratch;
                    assignedGroups?.Add((groupingSet, state, Array.ConvertAll(state.Aggregators, static aggregator => aggregator.Result()), []));
                    try
                    {
                        for (var i = 0; assignedGroups is null && i < expressions.Count; i++)
                        {
                            projected[i] = projectionGroupingKeys?[i] is { } matched
                                ? Array.IndexOf(currentSetKeys, matched) is >= 0 and var position
                                    ? currentState.KeyValues[position]
                                    : SqlValue.Null(expressions[i].GetSqlType(batch, resolveColumnType))
                                : expressions[i].Run(groupRuntime);
                        }
                    }
                    catch (SimulatedSqlException projectionError) when (topNGroups is null && effectiveSets.Count == 1)
                    {
                        // Real computes the select list over each group as the
                        // group leaves its aggregate, so an INSERT has drawn for
                        // the groups ahead of the failing one and for it (probed
                        // 2026-10-17 against SQL Server 2025).
                        batch.FailingRowIdentity?.Read(expressions, groupRuntime);
                        if (GroupsAheadOf(groups, state, groupOrder) is int ahead)
                        {
                            projectionError.RaisedInRowProjection = true;
                            projectionError.HeldRowsDrawn = ahead;
                        }
                        throw;
                    }

                    // Aggregate-query ORDER BY: keys are computed here, where
                    // each aggregate is bound and the grouping context is
                    // published, then the whole stream is sorted before TOP /
                    // OFFSET / FETCH apply. Ordinal items index the output row;
                    // expression items (aggregates, grouped columns, aliases,
                    // grouping expressions) resolve through ResolveOrderName.
                    currentProjected = projected;
                    var orderKeys = topNGroups is null ? new SqlValue[orderByItems.Count] : orderKeyScratch;
                    for (var k = 0; k < orderByItems.Count; k++)
                    {
                        orderTermMayNameAlias = orderByItems[k].MayNameAlias;
                        orderKeys[k] = fromClause.OrderGroupingKeys?[k] is > 0 and var place ? ReadGroupingKey(place - 1)
                            : orderByItems[k].IsOrdinal ? projected[orderByItems[k].Ordinal - 1]
                            : orderByItems[k].Expr!.Run(orderRuntime);
                    }

                    if (topNGroups is null)
                    {
                        output.Add((
                            setsOrder is not null ? GroupingSetsOrder.Entry(setIndex, output.Count, currentState.KeyValues)
                            : groupOrder is null ? orderKeys
                            : currentState.KeyValues,
                            projected));
                    }
                    else
                    {
                        var admission = topNGroups.Classify(orderKeys, groupSequence);
                        if (admission != TopRowAdmission.Rejected)
                            topNGroups.Add(admission, [.. projected], [.. orderKeys], groupSequence);
                        groupSequence++;
                    }
                }
                finally
                {
                    batch.Grouping = savedGrouping;
                }
            }
        }

        // Single window pass over the concatenated group stream, then
        // projection. One grouping set or many, the windows see one row set.
        if (windowSurvivors is not null)
        {
            var savedForWindows = batch.Grouping;
            try
            {
                // Re-points the group slot, restores that group's own grouping
                // set (so GROUPING() / GROUPING_ID() read the row's set rather
                // than whichever ran last), and re-binds its aggregate results
                // so a window operand's inner aggregate (`SUM(SUM(b))`) reads
                // the group's value.
                RuntimeContext RuntimeAtGroup(int index)
                {
                    var (groupingSet, state, aggregateValues) = windowSurvivors[index];
                    currentGroupingSet = groupingSet;
                    batch.Grouping = ScopeOf(groupingSet);
                    currentState = state;
                    for (var i = 0; i < aggregates.Count; i++)
                        aggregates[i].BindResult(batch, aggregateValues[i]);
                    return groupRuntime;
                }

                if (groupOrder is var (groupPositions, groupDescending) && windowSurvivors.Count is > 1 and <= ImplicitOrderSortCap)
                {
                    windowSurvivors.Sort((a, b) => CompareGroupKeys(a.State.KeyValues, b.State.KeyValues, groupPositions, groupDescending));
                }
                else if (setsOrder is not null && windowSurvivors.Count is > 1 and <= ImplicitOrderSortCap)
                {
                    var survivors = windowSurvivors.Select((survivor, arrival) => (Entry: GroupingSetsOrder.Entry(effectiveSets.IndexOf(survivor.GroupingSet), arrival, survivor.State.KeyValues), Survivor: survivor)).ToList();
                    survivors.Sort((a, b) => setsOrder.Compare(a.Entry, b.Entry));
                    windowSurvivors.Clear();
                    windowSurvivors.AddRange(survivors.Select(static entry => entry.Survivor));
                }

                var perWindowKeys = new List<(SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[]>(windowSurvivors.Count);
                for (var g = 0; g < windowSurvivors.Count; g++)
                {
                    var groupContext = RuntimeAtGroup(g);
                    var keys = new (SqlValue[] PartitionKeys, SqlValue[] OrderKeys)[windows.Count];
                    for (var w = 0; w < windows.Count; w++)
                    {
                        var win = windows[w];
                        var partitionKeys = new SqlValue[win.PartitionBy.Length];
                        for (var p = 0; p < win.PartitionBy.Length; p++)
                            partitionKeys[p] = win.PartitionBy[p].Run(groupContext);
                        var orderKeys = new SqlValue[win.OrderBy.Length];
                        for (var o = 0; o < win.OrderBy.Length; o++)
                            orderKeys[o] = win.OrderBy[o].Expr!.Run(groupContext);
                        keys[w] = (partitionKeys, orderKeys);
                    }
                    perWindowKeys.Add(keys);
                }

                var windowOrders = SortForWindows(sources, windows, perWindowKeys, windowSurvivors.Count, readsTableWhole: false, emits: orderByItems.Count == 0);
                var groupWindowResults = ComputeWindowResults(
                    windows, perWindowKeys, windowSurvivors.Count, RuntimeAtGroup, windowOperandTypes, windowResultTypes, batch, windowOrders?.OfWindow);

                var emitOrder = windowOrders?.Emitted;
                for (var position = 0; position < windowSurvivors.Count; position++)
                {
                    var g = emitOrder is null ? position : emitOrder[position];
                    var groupContext = RuntimeAtGroup(g);
                    for (var w = 0; w < windows.Count; w++)
                        windows[w].BindResult(batch, groupWindowResults[w][g]);

                    var projectedGroup = assignedGroups is not null ? [SqlValue.FromInt32(assignedGroups.Count)] : new SqlValue[expressions.Count];
                    assignedGroups?.Add((windowSurvivors[g].GroupingSet, windowSurvivors[g].State, windowSurvivors[g].AggregateValues, Array.ConvertAll(groupWindowResults, results => results[g])));
                    for (var i = 0; assignedGroups is null && i < expressions.Count; i++)
                        projectedGroup[i] = expressions[i].Run(groupContext);

                    currentProjected = projectedGroup;
                    var groupOrderKeys = new SqlValue[orderByItems.Count];
                    for (var k = 0; k < orderByItems.Count; k++)
                    {
                        orderTermMayNameAlias = orderByItems[k].MayNameAlias;
                        groupOrderKeys[k] = fromClause.OrderGroupingKeys?[k] is > 0 and var place ? ReadGroupingKey(place - 1)
                            : orderByItems[k].IsOrdinal ? projectedGroup[orderByItems[k].Ordinal - 1]
                            : orderByItems[k].Expr!.Run(orderRuntime);
                    }

                    if (topNGroups is null)
                    {
                        output.Add((groupOrderKeys, projectedGroup));
                    }
                    else
                    {
                        var admission = topNGroups.Classify(groupOrderKeys, groupSequence);
                        if (admission != TopRowAdmission.Rejected)
                            topNGroups.Add(admission, projectedGroup, groupOrderKeys, groupSequence);
                        groupSequence++;
                    }
                }
            }
            finally
            {
                batch.Grouping = savedForWindows;
            }
        }

        if (fromClause.GroupingSets.Count > 1)
            batch.Connection.StatementIo?.UseWorktable();
        else if (fromClause.GroupingSets.Count == 1)
            NoteGroupingWorktable(batch, sources, fromClause.GroupingSets[0]);

        // The bounded rows are those the sort-then-cap below would have kept
        // and, where the limit isn't written as a constant, more: it is
        // reached for only once there are many.
        if (topNGroups is not null)
            return Assigned([.. topNGroups.Rank(0, RankWindowEnd(top, offsetCount, fetchCount, topNGroups.Count)).Select(static entry => entry.Payload)]);

        // DISTINCT dedupes the *grouped* projection, and does so before ORDER
        // BY and any row limiting: `SELECT DISTINCT YEAR(pubdate) … GROUP BY id,
        // pubdate` collapses one row per group to one row per distinct year
        // (probe-confirmed). Grouping alone doesn't imply distinct output —
        // the projection can be narrower than the grouping key.
        if (windowSurvivors is null && output.Count is > 1 and <= ImplicitOrderSortCap)
        {
            if (groupOrder is var (outputPositions, outputDescending))
            {
                output.Sort((a, b) => CompareGroupKeys(a.OrderKeys, b.OrderKeys, outputPositions, outputDescending));
            }
            else if (setsOrder is not null)
            {
                output.Sort((a, b) => setsOrder.Compare(a.OrderKeys, b.OrderKeys));
            }
        }

        if (distinct && output.Count > 1)
        {
            var seen = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
            _ = output.RemoveAll(o => !seen.Add(o.Row));
            if (orderByItems.Count == 0)
                SortDistinctRows(output, static o => o.Row, sources, joins, expressions);
            else
                output.Sort((a, b) => CompareDistinctRows(a.Row, a.OrderKeys, b.Row, b.OrderKeys, orderByItems));
        }

        // ORDER BY sorts the full grouped stream (across all grouping sets)
        // before any row-count limiting — so TOP / FETCH select the correct
        // rows rather than an arbitrary prefix.
        if (orderByItems.Count > 0)
        {
            NoteSortWorktable(batch, sources, orderByItems, expressions);
            var ranked = RankingFor<SqlValue[]>(orderByItems, top, offsetCount, fetchCount, arrivalTies: distinct || groupsSatisfyOrderBy);
            ranked.AddAll(output.ConvertAll(static row => (row.Row, row.OrderKeys)));
            var window = ranked.Rank(offsetCount ?? 0, RankWindowEnd(top, offsetCount, fetchCount, ranked.Count));
            return Assigned([.. window.Select(static entry => entry.Payload)]);
        }

        // Runs the select list over each group a sorted row stands for.
        List<SqlValue[]> Assigned(List<SqlValue[]> sorted)
        {
            if (assignedGroups is null)
                return sorted;
            if (settling is not null)
                batch.CurrentStatement.AssignsAtEnd = settling.ComputesGroups(groupsAsked, assignedGroups.Count, rowsGrouped);
            var savedGrouping = batch.Grouping;
            try
            {
                return sorted.ConvertAll(row =>
                {
                    var (groupingSet, state, aggregateValues, windowValues) = assignedGroups[row[0].AsInt32];
                    currentGroupingSet = groupingSet;
                    if (projectionGroupingKeys is not null)
                        currentSetKeys = Array.ConvertAll(groupingSet, grouping => GroupingKey(sources, Peel(grouping)));
                    batch.Grouping = ScopeOf(groupingSet);
                    currentState = state;
                    for (var i = 0; i < aggregates.Count; i++)
                        aggregates[i].BindResult(batch, aggregateValues[i]);
                    for (var w = 0; w < windowValues.Length; w++)
                        windows[w].BindResult(batch, windowValues[w]);
                    return expressions.ConvertAll(expression => expression.Run(groupRuntime)).ToArray();
                });
            }
            finally
            {
                batch.Grouping = savedGrouping;
            }
        }

        IEnumerable<(SqlValue[] OrderKeys, SqlValue[] Row)> limited = output;
        if (ComputeTopCap(output, o => o.OrderKeys, orderByItems, top, fetchCount: null) is { } topLimit)
            limited = limited.Take(topLimit);
        if (offsetCount is { } offset && offset > 0)
            limited = limited.Skip(offset);
        if (fetchCount is { } fetchLimit)
            limited = limited.Take(fetchLimit);

        return [.. limited.Select(o => o.Row)];
    }

    /// <summary>
    /// Under a grouping-set form, the grouping expression each projection
    /// takes its value from, or null where it computes: a projection that
    /// reads only bare grouping columns computes from them (NULL where its set
    /// groups one away), while any other one matching a grouping expression by
    /// shape reads that expression's key — NULL in a set that groups it away,
    /// though a column it shares with a kept expression is live. Probed
    /// 2026-09-24: over GROUPING SETS ((a + 1), (a + 2)) each set NULLs the
    /// other's expression, and over ((a + b), (a)) `a + b` keeps its value in
    /// its own set though `a` is grouped away there.
    /// </summary>
    private static ShapeKey?[]? ProjectionGroupingKeys(FromSource[] sources, List<Expression> expressions, FromClause fromClause)
    {
        var bareGrouped = new HashSet<(int Source, int Column)>();
        var expressionKeys = new HashSet<ShapeKey>();
        foreach (var grouping in fromClause.AllGroupingExpressions)
        {
            var peeled = Peel(grouping);
            if (peeled is Reference bare)
            {
                if (TryResolveSourceColumn(sources, bare.ReferencedName) is { } id)
                    _ = bareGrouped.Add(id);
            }
            else
            {
                _ = expressionKeys.Add(GroupingKey(sources, peeled));
            }
        }
        if (expressionKeys.Count == 0)
            return null;

        ShapeKey?[]? keys = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            var projection = Peel(expressions[i]);
            if (projection is Reference or AggregateExpression)
                continue;
            var readsOnlyBareKeys = true;
            projection.VisitColumnReferences(name => readsOnlyBareKeys &= TryResolveSourceColumn(sources, name) is { } id && bareGrouped.Contains(id));
            if (readsOnlyBareKeys)
                continue;
            var key = GroupingKey(sources, projection);
            if (expressionKeys.Contains(key) && !ComputesFromKeysWithin(sources, projection, bareGrouped, expressionKeys.Contains))
                (keys ??= new ShapeKey?[expressions.Count])[i] = key;
        }
        return keys;
    }

    /// <summary>
    /// The expressions the query groups by that one of its clauses reads
    /// within another, each node reading one marked with its place in the
    /// result (<see cref="Parenthesized.GroupingKey"/>); none that reads bare
    /// grouping columns alone, which computes from them as a projection does
    /// (<see cref="ProjectionGroupingKeys"/>), nor one that computes from other
    /// keys within it (<see cref="ComputesFromKeysWithin"/>).
    /// </summary>
    /// <remarks>
    /// An <c>ORDER BY</c> term that is a grouping expression itself — written
    /// out, or a select item by its alias or number — sorts by the key even
    /// where the item is computed from others, NULL in a set that groups it
    /// away though a value is shown (probed 2026-12-29 against SQL Server
    /// 2025); <c>DISTINCT</c> sorts what it shows. <paramref name="orderKeys"/>
    /// has each such term's place in the result, and one more.
    /// </remarks>
    private static (ShapeKey Shape, Expression Expression)[] GroupingKeysReadWithin(
        FromSource[] sources, List<Expression> expressions, FromClause fromClause, List<OrderBySpec> orderBy, List<WindowExpression> windows,
        string[] outputColumnNames, bool distinct, out int[]? orderKeys)
    {
        orderKeys = null;
        var bareGrouped = new HashSet<(int Source, int Column)>();
        List<(ShapeKey Shape, Expression Expression)>? keys = null;
        foreach (var grouping in fromClause.AllGroupingExpressions)
        {
            if (Peel(grouping) is not Reference bare)
                (keys ??= []).Add((GroupingKey(sources, Peel(grouping)), grouping));
            else if (TryResolveSourceColumn(sources, bare.ReferencedName) is { } id)
                _ = bareGrouped.Add(id);
        }
        if (keys is null)
            return [];

        var read = false;
        void Mark(ExpressionNode? root) => root?.Walk((node, _) =>
        {
            if (node is AggregateExpression or Grouping or GroupingId)
                return false;
            if (node is not Parenthesized wrapper)
                return true;
            var readsOnlyBareKeys = true;
            wrapper.VisitColumnReferences(name => readsOnlyBareKeys &= TryResolveSourceColumn(sources, name) is { } id && bareGrouped.Contains(id));
            if (readsOnlyBareKeys)
                return false;
            var shape = GroupingKey(sources, Peel(wrapper));
            if (keys.FindIndex(key => key.Shape.Equals(shape)) is not (>= 0 and var place)
                || ComputesFromKeysWithin(sources, Peel(wrapper), bareGrouped, key => keys.Exists(entry => entry.Shape.Equals(key))))
            {
                return true;
            }
            wrapper.GroupingKey = place + 1;
            read = true;
            return false;
        });
        foreach (var expression in expressions)
            Mark(expression);
        foreach (var window in windows)
            Mark(window);
        foreach (var term in orderBy)
            Mark(term.Expr);
        Mark(fromClause.Having);
        for (var i = 0; i < orderBy.Count && !distinct; i++)
        {
            var sortedBy = orderBy[i] switch
            {
                { IsOrdinal: true } item => expressions[item.Ordinal - 1],
                { MayNameAlias: true, Expr: { } named } when Peel(named) is Reference { ReferencedName: { ImmediateQualifier: null } name }
                    && Array.FindIndex(outputColumnNames, output => name.LeafIs(output)) is >= 0 and var shown => expressions[shown],
                { Expr: var written } => written!,
            };
            if (Peel(sortedBy) is Reference or AggregateExpression)
                continue;
            var shape = GroupingKey(sources, Peel(sortedBy));
            if (keys.FindIndex(key => key.Shape.Equals(shape)) is >= 0 and var place)
                (orderKeys ??= new int[orderBy.Count])[i] = place + 1;
        }
        return read || orderKeys is not null ? [.. keys] : [];
    }

    /// <summary>
    /// Whether every column <paramref name="expression"/>, one the query
    /// groups by, reads is within a smaller one it groups by too: real then
    /// computes it from those, in a set that groups it away as well
    /// (<c>ISNULL(a % 2, 7)</c> under <c>CUBE (a % 2, ISNULL(a % 2, 7))</c> is
    /// 7 in the grand total, probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    private static bool ComputesFromKeysWithin(FromSource[] sources, Expression expression, HashSet<(int Source, int Column)> bareGrouped, Func<ShapeKey, bool> isKey)
    {
        var (read, within) = (0, 0);
        expression.VisitColumnReferences(_ => read++);
        expression.Walk((node, _) =>
        {
            switch (node)
            {
                case Reference column when TryResolveSourceColumn(sources, column.ReferencedName) is { } id && bareGrouped.Contains(id):
                    within++;
                    return false;
                case Parenthesized wrapper when isKey(GroupingKey(sources, Peel(wrapper))):
                    wrapper.VisitColumnReferences(_ => within++);
                    return false;
                default:
                    return true;
            }
        });
        return read > 0 && within == read;
    }

    // Marks the ordered aggregates real computes twice (AggregateExpression.WrittenTwice).
    private static void NoteAggregatesWrittenTwice(List<AggregateExpression> aggregates, List<Expression> expressions, List<OrderBySpec> orderBy, BooleanExpression? having)
    {
        if (!aggregates.Exists(static aggregate => aggregate.OrderBy is { Count: > 0 }))
            return;
        foreach (var expression in expressions)
            Note(expression);
        foreach (var term in orderBy)
            Note(term.Expr);
        Note(having);

        static void Note(ExpressionNode? root) => root?.Walk(static (node, _) =>
        {
            switch (node)
            {
                case Coalesce coalesce:
                    foreach (var argument in coalesce.Arguments.AsSpan(0, coalesce.Arguments.Length - 1))
                        Mark(argument);
                    break;
                case NullIf nullIf:
                    Mark(nullIf.First);
                    break;
            }
            return true;
        });

        static void Mark(Expression argument) => argument.Walk(static (node, _) =>
        {
            if (node is AggregateExpression aggregate)
                aggregate.WrittenTwice = true;
            return true;
        });
    }

    /// <summary>
    /// The error by which real refuses to compute <paramref name="aggregates"/>
    /// together, judged over those something reads; null when it does. Under
    /// more than one grouping set a <c>STRING_AGG</c> or <c>CHECKSUM_AGG</c>
    /// has no partial state a subtotal could merge (Msg 8710), save beside a
    /// <c>DISTINCT</c> one, which has real aggregate each set by itself. And
    /// the <c>WITHIN GROUP</c> orders of one query are each the beginning of
    /// the longest (Msg 8711), where a computed term is the same as no other,
    /// itself written again included, by <c>COALESCE</c> or <c>NULLIF</c> too
    /// (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    private static SimulatedSqlException? AggregatesRefused(List<AggregateExpression> aggregates, FromSource[] sources, int groupingSets, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (groupingSets > 1
            && aggregates.Exists(static aggregate => !aggregate.ResultUnread && !aggregate.Distinct && aggregate.Kind is AggregateKind.StringAgg or AggregateKind.ChecksumAgg)
            && !aggregates.Exists(static aggregate => !aggregate.ResultUnread && aggregate.Distinct && aggregate.Kind is not (AggregateKind.Min or AggregateKind.Max)))
        {
            return SimulatedSqlException.SubaggregatesNotMergeable();
        }

        List<(object Term, bool Descending)>? longest = null;
        foreach (var aggregate in aggregates)
        {
            if (aggregate is not { ResultUnread: false, Kind: AggregateKind.StringAgg or AggregateKind.JsonArrayAgg, OrderBy: { } written })
                continue;
            var order = new List<(object Term, bool Descending)>(written.Count);
            foreach (var term in written)
            {
                if (term.Expr is not { } expression)
                    return null;
                var peeled = Peel(expression);
                // A conversion to the column's own type is the column to real.
                while (peeled.PureConversionOperand is { } converted && peeled.GetSqlType(batch, resolveColumnType) == converted.GetSqlType(batch, resolveColumnType))
                    peeled = Peel(converted);
                var key = peeled is not Reference reference ? peeled
                    : TryResolveSourceColumn(sources, reference.ReferencedName) is { } column ? column
                    : (object?)null;
                if (key is null)
                    return null;
                if (!order.Exists(earlier => earlier.Term.Equals(key)))
                    order.Add((key, term.Descending));
            }
            if (aggregate.WrittenTwice && order.Exists(static term => term.Term is Expression))
                return SimulatedSqlException.IncompatibleAggregateOrders();
            if (longest is null)
            {
                longest = order;
                continue;
            }
            for (var i = 0; i < Math.Min(order.Count, longest.Count); i++)
            {
                if (order[i].Descending != longest[i].Descending || order[i].Term is Expression || !order[i].Term.Equals(longest[i].Term))
                    return SimulatedSqlException.IncompatibleAggregateOrders();
            }
            if (order.Count > longest.Count)
                longest = order;
        }
        return null;
    }

    private static Expression Peel(Expression expression)
    {
        while (expression is NamedExpression or Parenthesized)
            expression = expression is NamedExpression named ? named.Inner : ((Parenthesized)expression).Wrapped;
        return expression;
    }

    /// <summary>
    /// Per-group state inside <c>BuildAggregateProjectionRows</c>: the
    /// resolved key tuple (used to populate non-aggregate projection slots
    /// from the GROUP BY's column references) plus one aggregator per
    /// <see cref="AggregateExpression"/> in the projection.
    /// </summary>
    private sealed class GroupState(SqlValue[] keyValues, Aggregator[] aggregators)
    {
        public readonly SqlValue[] KeyValues = keyValues;
        public readonly Aggregator[] Aggregators = aggregators;

        /// <summary>
        /// First input row that landed in this group, used to resolve columns
        /// buried inside a grouping expression (constant within the group).
        /// </summary>
        public byte[]?[]? Representative;

        /// <summary>
        /// Ordinal of the input row that created this group, counted from the
        /// start of the enumeration. Written only by the parallel accumulation
        /// (<c>Selection.Execution.AggregateParallel.cs</c>), whose merge uses
        /// it to keep the lower-ordinal group's <see cref="KeyValues"/> and
        /// <see cref="Representative"/> — both of which are the creating row's
        /// and are observable when the key's equality is coarser than its
        /// rendering (a case-insensitive collation groups <c>'abc'</c> with
        /// <c>'ABC'</c> and projects whichever row arrived first). The serial
        /// path leaves it at zero and never reads it, its scan order being
        /// the answer by construction.
        /// </summary>
        public long FirstRowOrdinal;
    }

    /// <summary>
    /// Whether a <c>GROUP BY ALL</c> over a <c>WHERE</c> that grouped at least
    /// one row sends Msg 8153. Real does whenever the query holds an aggregate
    /// that reports a skipped NULL — <c>COUNT(*)</c> included, and whether or
    /// not any row failed the WHERE — as though every group took one extra row
    /// that feeds each aggregate a NULL; <c>STRING_AGG</c> doesn't. A FROM-less
    /// query whose WHERE is a constant false reads no row at all there, so it
    /// doesn't warn either (probed 2026-09-30 against SQL Server 2025). The
    /// JSON, CLR and spatial aggregates, which never report a skipped NULL
    /// elsewhere, are taken not to here.
    /// </summary>
    private static bool GroupByAllWarns(List<AggregateExpression> aggregates, FromSource[] sources, List<BooleanExpression> filter)
    {
        if (sources.Length == 0 && filter.Exists(static conjunct => conjunct.IsNeverTrue))
            return false;
        foreach (var aggregate in aggregates)
        {
            if (aggregate.Kind is not (AggregateKind.StringAgg or AggregateKind.JsonArrayAgg or AggregateKind.JsonObjectAgg or AggregateKind.ClrAggregate or AggregateKind.SpatialAggregate))
                return true;
        }
        return false;
    }
}
