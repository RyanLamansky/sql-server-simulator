using System.Diagnostics.CodeAnalysis;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

internal sealed partial class Selection
{
    /// <summary>
    /// Narrows a single-base-table scan to an index seek when WHERE carries
    /// top-level conjuncts of the shape <c>indexedColumn = &lt;stable value&gt;</c>
    /// — a literal, a variable, or an outer/correlated column reference. This
    /// is what collapses a correlated <c>EXISTS</c> / <c>IN</c> / scalar
    /// subquery (and an unindexed-inner <c>APPLY</c>) from O(outer × inner) to
    /// one cache build plus O(outer) seeks: the inner re-executes per outer row
    /// but the per-table cache persists across those calls.
    /// <para>
    /// When several equality conjuncts line up with the <b>leading prefix</b> of
    /// one index's key columns (<c>a = x AND b = y</c> against an index on
    /// <c>(a, b, …)</c>), the seek keys on the whole matched prefix — so a
    /// non-selective leading column (a flag, a low-cardinality FK) no longer
    /// drags the whole bucket through the residual filter. The longest usable
    /// prefix across all keys / indexes wins. A stable range bound on the key
    /// column immediately after the prefix extends the seek predicate one
    /// column further (<c>a = x AND b &gt; 5</c> seeks the in-range slice of
    /// <c>a</c>'s group) — mirroring a real index seek predicate: an equality
    /// prefix plus at most one range column, everything deeper residual.
    /// </para>
    /// <para>
    /// Returns the same array when no seek applies. Every matched conjunct is
    /// <b>kept</b> in <paramref name="excluders"/> as a residual filter, so the
    /// seek can only narrow the row source — never change results. The value
    /// side is restricted to side-effect-free, row-invariant shapes precisely
    /// so evaluating it once here and again in the residual WHERE is harmless.
    /// </para>
    /// <para>
    /// <paramref name="planSources"/> names the FROM the narrowed source belongs
    /// to, so that a column reference on the value side can be classified as a
    /// sibling of that FROM (declines) or an escape to the enclosing scope
    /// (accepts) — see <see cref="IsEnclosingScopeReference"/>. Null means the
    /// narrowed source is the whole FROM, which is every caller but
    /// <see cref="NarrowJoinSources"/>.
    /// </para>
    /// <para>
    /// <c>where</c> says <c>excluders</c> is the query's own <c>WHERE</c> over
    /// the one source, all of whose repeatable conjuncts then decide which row
    /// locks a locking read keeps (see <see cref="RowLockQualifier"/>).
    /// </para>
    /// </summary>
    private static FromSource[] MaybeApplyIndexSeek(
        FromSource[] sources,
        JoinSpec[] joins,
        List<BooleanExpression> excluders,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        FromSource[]? planSources = null,
        bool where = false)
        => MaybeApplyIndexSeek(sources, joins, excluders, batch, outerResolver, planSources, out _, out _, where);

    /// <summary>
    /// What the index-seek narrowing (<c>MaybeApplyIndexSeek</c>)
    /// reads off a source's conjuncts before it evaluates anything: the
    /// conjuncts themselves, the columns they equate with a stable value and
    /// the columns they bound. None of it depends on the values the value
    /// sides take, so a read seeking the same source by the same conjuncts
    /// once per outer row — a join's inner — collects it on the first row and
    /// only evaluates the probes on the rest.
    /// </summary>
    private sealed class SeekConjunctShape
    {
        public List<BooleanExpression>? Conjuncts;
        public Dictionary<int, Expression[]>? Equalities;
        public Dictionary<int, RangeBoundExprs>? Bounds;
        public Dictionary<int, RangeBoundExprs>? LikeBounds;
    }

    /// <summary>
    /// The narrowing above, additionally reporting how many candidate row
    /// addresses the seek selected (<c>-1</c> when it declined and the source
    /// keeps its full scan). The count is the seek's own pre-materialization
    /// address list, so it costs nothing to report and bounds the row count
    /// from above — the lock / snapshot materializer can still drop a
    /// tombstoned or invisible candidate. <c>NarrowJoinSources</c> reads it to
    /// pick which narrowed source drives a reordered join chain.
    /// <paramref name="keyedOrdinals"/> names the storage ordinals of the
    /// columns the seek positioned on, every candidate already answering the
    /// conjuncts on them; null when the seek can't say (a union of seeks, a
    /// fenced key walk) or declined. <paramref name="planJoins"/>, the joins
    /// among <paramref name="planSources"/>, lets an <c>IS NULL</c> seek a
    /// source none of them fills with NULLs.
    /// </summary>
    private static FromSource[] MaybeApplyIndexSeek(
        FromSource[] sources,
        JoinSpec[] joins,
        List<BooleanExpression> excluders,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        FromSource[]? planSources,
        out int seekedCandidates,
        out int[]? keyedOrdinals,
        bool where = false,
        JoinSpec[]? planJoins = null)
    {
        seekedCandidates = -1;
        keyedOrdinals = null;
        if (sources.Length != 1 || joins.Length != 0)
            return sources;
        var outcome = NarrowedRows(sources[0], excluders, batch, outerResolver, planSources, out seekedCandidates, out keyedOrdinals, where, planJoins: planJoins);
        if (outcome.Rows is not { } rows)
            return sources;
        var seeked = SeekedSource(sources[0], rows, outcome.SeekOrdinals, outcome.Seeks, outcome.Equality);
        if (outcome.Seeks)
            seeked[0].Charged = ChargedIndex(sources[0], ConjunctsOf(excluders), outcome.SeekOrdinals, seeks: true, batch, planSources);
        return seeked;
    }

    /// <summary>
    /// The rows a narrowed read of a source produces, and how
    /// the index usage counters see it (<see cref="SeekedSource"/>); no rows
    /// when the read keeps its full scan.
    /// </summary>
    private readonly struct SeekOutcome(IEnumerable<byte[]> rows, int[]? seekOrdinals = null, bool seeks = true, bool equality = false)
    {
        public readonly IEnumerable<byte[]>? Rows = rows;
        public readonly int[]? SeekOrdinals = seekOrdinals;
        public readonly bool Seeks = seeks;
        public readonly bool Equality = equality;
    }

    /// <summary>
    /// The narrowing of <c>MaybeApplyIndexSeek</c> over its one source, without wrapping the rows in a source of their
    /// own: a join seeking its inner once per outer row reads them directly.
    /// <paramref name="shape"/>, when given, holds what the conjuncts offer
    /// the seek from the first call to the next (see <see cref="SeekConjunctShape"/>).
    /// </summary>
    private static SeekOutcome NarrowedRows(
        FromSource source,
        List<BooleanExpression> excluders,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        FromSource[]? planSources,
        out int seekedCandidates,
        out int[]? keyedOrdinals,
        bool where = false,
        SeekConjunctShape? shape = null,
        JoinSpec[]? planJoins = null)
    {
        seekedCandidates = -1;
        keyedOrdinals = null;
        if (excluders.Count == 0 || source.BackingTable is not { } table || source.LateralPlan is not null)
            return default;

        if (source.HeapPlan is not { } planned)
        {
            IndexSeekDiagnostics.Sink?.Add($"Scan({table.Name})");
            return default;
        }
        var plan = batch.PlanForRead(table, planned);

        List<BooleanExpression> conjuncts;
        Dictionary<int, Expression[]> equalities;
        Dictionary<int, RangeBoundExprs> bounds;
        if (shape is { Conjuncts: { } shapeConjuncts, Equalities: { } shapeEqualities, Bounds: { } shapeBounds })
        {
            (conjuncts, equalities, bounds) = (shapeConjuncts, shapeEqualities, shapeBounds);
        }
        else
        {
            conjuncts = [];
            foreach (var excluder in excluders)
                excluder.CollectConjuncts(conjuncts);
            equalities = CollectColumnEqualities(
                source, conjuncts, allowCorrelatedColumnValue: true, planSources, table, batch, outerResolver);
            bounds = CollectRangeBounds(source, conjuncts, allowCorrelatedColumnValue: true, planSources, table, batch, outerResolver);
            RecordSemiJoinKeys(source, table, batch, outerResolver, conjuncts, equalities, bounds);
            if (shape is not null)
                (shape.Conjuncts, shape.Equalities, shape.Bounds) = (conjuncts, equalities, bounds);
        }

        // A SERIALIZABLE / HOLDLOCK reader's phantom fence is settled here,
        // before any candidate address is read: the conjuncts that bound the
        // seek are exactly the ones that bound the range, and locking after
        // the read would leave a window in which a concurrent insert lands
        // unseen yet unfenced. Settling it before the seek is even known to
        // apply costs at worst the whole-table fallback the scan path would
        // have taken anyway.
        // A read offering no interval to fence scans the table, which locks
        // each key as it reaches it (BatchContext.EnsureSerializableTableLock)
        // and settles its fence itself; a path reading through a seek instead
        // takes the whole key space first.
        KeyFence? keyFence = null;
        var scanFences = plan.SerializableRangeMode is not null
            && ((equalities.Count == 0 && bounds.Count == 0) || (keyFence = ComputeKeyFence(source, table, batch, outerResolver, equalities, bounds)) is null);
        // A SERIALIZABLE read locking the whole key space for want of an
        // interval waits first for the keys others have deleted, whose
        // reinsert it would hold up otherwise; a fenced read waits for them as
        // it locks its keys (AcquireKeyFence), and any other as it reaches them
        // (ReadSeek).
        if (keyFence is null && plan.SerializableRangeMode is not null)
            _ = AwaitDeletes();
        if (keyFence is not null)
        {
            // An interval of the clustered key is read by walking its keys,
            // each locked as the read reaches it, as real's seek does.
            if (WalksKeyFence(table, plan, keyFence.Group) && batch.ResolveSnapshotXidForRead(table, plan) is null)
            {
                plan.Fence!.Settled = true;
                IndexSeekDiagnostics.Sink?.Add($"Seek({table.Name})");
                if (planSources is not null)
                    seekedCandidates = CountFencedRows(table, keyFence);
                return new SeekOutcome(RowSecurity.FilterRows(table,
                    WalkKeyFence(table, batch, plan, keyFence.Group, keyFence.Commons, keyFence.Intervals, descending: false, AnsweredBy(source, table, batch, keyFence.Group)), batch));
            }
            SettleSerializablePhantomFence(table, plan, batch, keyFence);
        }

        // A hint that has real scan the table has the read meet its every row,
        // and wait on those another session is writing.
        var scansByHint = planSources is null && outerResolver is null && plan is { NoLockReader: false, SerializableRangeMode: null } && ScansByHint(source)
            && batch.ResolveSnapshotXidForRead(table, plan) is null;
        if (scansByHint && !plan.RowTxScoped)
        {
            IndexSeekDiagnostics.Sink?.Add($"Scan({table.Name})");
            return default;
        }

        // The seek narrows the row source, then routes each candidate through
        // the SAME per-row lock / conflict pipeline the full scan uses — so it
        // touches (and locks) only the seeked rows, matching a real index seek.
        // A tx-scoped row lock (REPEATABLE READ / UPDLOCK / XLOCK) is let go
        // again on a row the qualifying conjuncts reject, as real's is, so what
        // the transaction keeps is the rows it read that qualify, whether the
        // read seeks or scans (probed 2026-09-28 against SQL Server 2025).
        // A read with nothing sargable to judge its rows by scans as it always
        // has, its own WHERE's repeatable conjuncts qualifying the rows there.
        // One comparing a sought column with a subquery's one value, which the
        // statement has read already, judges them too: real seeks by it.
        RowLockQualifier? qualifier = null;
        // A join's IS NULL may be asked of a side the join fills with NULLs,
        // and a range fence has no interval for one.
        var nulls = !scansByHint && (planSources is null || (planJoins is not null && !IsNullExtended(planJoins, Array.IndexOf(planSources, source)))) && plan is { SerializableRangeMode: null, Pages: null, WriteTargetSnapshot: null }
            ? NullSeek.Find(source, table, conjuncts, batch, outerResolver, equalities)
            : null;
        if (nulls is not null && !plan.RowTxScoped && nulls.SpansTooMuch())
            nulls = null;
        if (plan.RowTxScoped)
        {
            if (batch.ResolveSnapshotXidForRead(table, plan) is not null
                || (qualifier = RowLockQualifier.For(source, conjuncts, outerResolver, where, ComparingSought(source, equalities, bounds, nulls))) is null)
            {
                IndexSeekDiagnostics.Sink?.Add($"Scan({table.Name})");
                return default;
            }
            if (scansByHint || RowLockQualifier.For(source, conjuncts, outerResolver, sought: ComparingSought(source, equalities, bounds, nulls)) is null)
                return QualifiedScan(table, plan, batch, scanFences, qualifier);
        }

        // A snapshot / RCSI reader sees the version visible at its snapshot, not
        // necessarily the live heap row. ResolveSnapshotXidForRead returns that
        // snapshot xid (and pins the statement / tx snapshot as a side effect the
        // row-touch path relies on whether the read seeks or scans). When it's
        // non-null the seek still runs, but materializes each candidate through
        // the version store and additionally sweeps the rows carrying a version
        // chain — those are the only rows whose snapshot-visible key can differ
        // from their live key, so a live-key-only seek could miss them. With an
        // empty version store the sweep is empty and every candidate resolves to
        // its live bytes. See MaterializeSnapshotCandidates.
        var snapshotXid = batch.ResolveSnapshotXidForRead(table, plan);

        // A bucket holding most of the table is read faster by the scan (see
        // EqualitySpanGateNumerator), which a lone source takes where nothing
        // changes but the access path. The read must take no lock of its own
        // on the rows it reads, so the scan changes which rows it waits on at
        // most, never which it locks or fences, and a snapshot read's scan
        // keeps the version sweep's order, which isn't the seek's. A joined
        // source keeps its seek, its rows reaching the join's ON before any
        // WHERE. The rest is settled only for a bucket that large
        // (TryComputeEqualityCandidates' GivesWay).
        if (nulls?.Read(batch, plan, qualifier) is { } nullRows)
        {
            IndexSeekDiagnostics.Sink?.Add($"Seek({table.Name})");
            IndexSeekDiagnostics.Sink?.Add($"NullSeek({table.Name},{nulls.Sought.Length})");
            if (planSources is not null)
                (seekedCandidates, keyedOrdinals) = (nulls.Count(int.MaxValue), nulls.Sought);
            return new SeekOutcome(RowSecurity.FilterRows(table, nullRows, batch), nulls.Sought, equality: true);
        }
        var spanGate = planSources is null && snapshotXid is null && qualifier is null
            && plan is { RowMode: null, SerializableRangeMode: null, Pages: null, WriteTargetAddresses: null }
                ? conjuncts
                : null;
        var width = 0;
        if (equalities.Count != 0
            && TrySeekByLongestPrefix(source, table, plan, batch, snapshotXid, outerResolver, equalities, bounds, qualifier, spanGate, out var seekRows, out width, out var rangeExtended, out var equalityCandidates, out var equalityKeyed))
        {
            // A seek no interval stands for, its comparison one that more keys
            // than its value satisfy: the whole key space is locked, and the
            // candidates read again under it.
            if (scanFences)
            {
                batch.EnsureSerializableTableLock(table, plan);
                if (!TrySeekByLongestPrefix(source, table, plan, batch, snapshotXid, outerResolver, equalities, bounds, qualifier, spanGate, out seekRows, out width, out rangeExtended, out equalityCandidates, out equalityKeyed))
                    return default;
            }
            IndexSeekDiagnostics.Sink?.Add($"Seek({table.Name})");
            IndexSeekDiagnostics.Sink?.Add($"SeekWidth({table.Name},{width})");
            if (rangeExtended)
                IndexSeekDiagnostics.Sink?.Add($"PrefixRangeSeek({table.Name})");
            seekedCandidates = equalityCandidates;
            keyedOrdinals = equalityKeyed;
            return new SeekOutcome(RowSecurity.FilterRows(table, seekRows, batch), equalityKeyed, equality: !rangeExtended);
        }
        // The equality's bucket held too much of the table to seek: the read
        // scans, as it does with nothing to seek on, rather than trying the
        // narrower access paths below, which would read its rows in another
        // index's order.
        if (width < 0)
        {
            IndexSeekDiagnostics.Sink?.Add($"Scan({table.Name})");
            return default;
        }

        // No equality seek on the conjunction — try the union of seeks a
        // cross-column OR conjunct offers (`a = 1 OR b = 2`, whose disjuncts
        // seek separately and dedupe by row address). Ordered after the
        // equality prefix so a conjunction that seeks on its own keeps its
        // single access path, and before the range seek because equality
        // probes are the narrower predicate: a read whose WHERE offers both
        // takes the OR's point probes and leaves the bound residual.
        if (TryComputeUnionCandidates(
            source, table, batch, outerResolver, conjuncts, allowCorrelatedColumnValue: true, planSources,
            out var unionCandidates, out var unionDisjuncts))
        {
            // Fenced before its candidates are read again, so an insert landing
            // between can't be missed.
            if (AwaitDeletes() || scanFences)
            {
                if (scanFences)
                    batch.EnsureSerializableTableLock(table, plan);
                if (!TryComputeUnionCandidates(source, table, batch, outerResolver, conjuncts, allowCorrelatedColumnValue: true, planSources, out unionCandidates, out unionDisjuncts))
                    return default;
            }
            IndexSeekDiagnostics.Sink?.Add($"Seek({table.Name})");
            IndexSeekDiagnostics.Sink?.Add($"UnionSeek({table.Name},{unionDisjuncts})");
            IndexSeekDiagnostics.Sink?.Add($"UnionSeekCandidates({table.Name},{unionCandidates.Count})");
            seekedCandidates = unionCandidates.Count;
            return new SeekOutcome(RowSecurity.FilterRows(table, snapshotXid is { } unionSx
                ? MaterializeSnapshotCandidates(table, batch, unionSx, unionCandidates, ulong.MaxValue, writeTargetAddresses: plan.WriteTargetAddresses)
                : MaterializeWithLockChecks(table, batch, plan, unionCandidates, qualifier), batch));
        }

        // No equality seek — try a range seek on a leading key column
        // (col > v / col BETWEEN lo AND hi / a one-sided bound). The matched
        // bound conjunct(s) stay in the residual WHERE, so the range only
        // narrows the candidate set.
        if (TrySeekByRange(source, table, plan, batch, snapshotXid, outerResolver, bounds, qualifier, out var rangeRows, out var rangeCandidates))
        {
            if (scanFences)
            {
                batch.EnsureSerializableTableLock(table, plan);
                if (!TrySeekByRange(source, table, plan, batch, snapshotXid, outerResolver, bounds, qualifier, out rangeRows, out rangeCandidates))
                    return default;
            }
            IndexSeekDiagnostics.Sink?.Add($"Seek({table.Name})");
            IndexSeekDiagnostics.Sink?.Add($"RangeSeek({table.Name})");
            IndexSeekDiagnostics.Sink?.Add($"SeekWidth({table.Name},1)");
            seekedCandidates = rangeCandidates;
            keyedOrdinals = FindRangeLeadingKey(table, bounds, out _) is { } rangeKey ? [rangeKey[0]] : null;
            return new SeekOutcome(RowSecurity.FilterRows(table, rangeRows, batch), keyedOrdinals);
        }

        // Nor a comparison range — a LIKE on a leading key column seeks the
        // range its literal prefix confines its matches to, as real's plan
        // seeks one dynamically. Its candidates over-approximate the LIKE, so
        // they name no keyed column. A read locking rows for its transaction
        // or fencing a range keeps the scan whose locks it was settled for.
        if (!scanFences && keyFence is null && qualifier is null && !plan.RowTxScoped)
        {
            var likeBounds = shape?.LikeBounds;
            if (likeBounds is null)
            {
                likeBounds = CollectLikeBounds(source, conjuncts, planSources);
                _ = shape?.LikeBounds = likeBounds;
            }
            if (likeBounds.Count != 0
                && TrySeekByRange(source, table, plan, batch, snapshotXid, outerResolver, likeBounds, qualifier: null, out var likeRows, out var likeCandidates))
            {
                IndexSeekDiagnostics.Sink?.Add($"Seek({table.Name})");
                IndexSeekDiagnostics.Sink?.Add($"LikeSeek({table.Name})");
                seekedCandidates = likeCandidates;
                return new SeekOutcome(RowSecurity.FilterRows(table, likeRows, batch));
            }
        }

        if (qualifier is not null)
            return QualifiedScan(table, plan, batch, scanFences, qualifier);
        // A join probing its inner per outer row (shape given) hashes it instead.
        if (outerResolver is not null && shape is null && !scanFences && keyFence is null
            && plan is { RowMode: null, SerializableRangeMode: null, Pages: null, WriteTargetAddresses: null }
            && TryReadCorrelatedPartition(source, table, batch, outerResolver, equalities) is { } partitioned)
        {
            IndexSeekDiagnostics.Sink?.Add($"PartitionLookup({table.Name})");
            return new SeekOutcome(partitioned, seeks: false);
        }
        IndexSeekDiagnostics.Sink?.Add($"Scan({table.Name})");
        return default;

        // Waits out the deletes others have in flight of the keys sought, one
        // after which a SERIALIZABLE UPDLOCK seek reads the row put back
        // (probed 2026-10-03 against SQL Server 2025); true when there was one.
        bool AwaitDeletes() =>
            !plan.NoLockReader && !plan.SkipBlockedRows && table.HoldsSupersededRows && batch.ResolveSnapshotXidForRead(table, plan) is null
            && (equalities.Count != 0 ? AwaitUncommittedDeletesMatching(source, table, batch, outerResolver, equalities)
                : bounds.Count != 0 && AwaitUncommittedDeletesInRange(source, table, batch, outerResolver, bounds));
    }

    // Apart from its one caller, whose every seek would otherwise put on the
    // heap what the lambda captures.
    private static Predicate<BooleanExpression> ComparingSought(FromSource source, Dictionary<int, Expression[]> equalities, Dictionary<int, RangeBoundExprs> bounds, NullSeek? nulls) =>
        conjunct => ComparesSoughtColumn(source, conjunct, equalities, bounds) || nulls?.Asks(source, conjunct) == true;

    /// <summary>
    /// The rows of <paramref name="source"/>'s scan a correlated plan reads
    /// once per outer row that an equality pinning one of its columns to a
    /// value fixed for the execution can match, read from a partition of the
    /// scan's rows by that column (<see cref="CorrelatedScanPartition"/>),
    /// where each execution scanned the whole table for them; null, for the
    /// execution to scan, the first time a statement reads the source this
    /// way with a probe fixed for the statement, after a write to its table
    /// since the last, and wherever the partition can't stand for the scan.
    /// Real reads such a table once too, into a hash or spool its plan probes
    /// per outer row (probed 2026-10-26 against SQL Server 2025:
    /// <c>STATISTICS IO</c> scans the table twice for a correlated aggregate
    /// grouped over it, once for the outer query).
    /// </summary>
    /// <remarks>
    /// The partition is built from the scan's own rows — its locks, snapshot,
    /// row-level security and <c>STATISTICS IO</c> — by the first execution
    /// whose probe reads the outer row, else by a second execution no write to
    /// the table has come between, and every conjunct stays in the residual
    /// WHERE. One equality of one value keeps a bucket's rows in the scan's
    /// order, which a query without ORDER BY reads, and a column whose every
    /// value converts to the probes' type without error keys every row the
    /// equality could match; a row outside the bucket is one the equality
    /// rejects, which the residual WHERE asks of it as an equality seek leaves
    /// it unasked.
    /// </remarks>
    private static List<byte[]>? TryReadCorrelatedPartition(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue> outerResolver, Dictionary<int, Expression[]> equalities)
    {
        var ordinal = -1;
        Expression[]? valueSides = null;
        foreach (var (column, sides) in equalities)
        {
            if (sides.Length == 1)
            {
                (ordinal, valueSides) = (column, sides);
                break;
            }
        }
        if (valueSides is null)
            return null;
        var generation = Volatile.Read(ref table.Heap.MutationGeneration);
        var partitions = batch.CurrentStatement.CorrelatedScanPartitions ??= new(ReferenceEqualityComparer.Instance);
        (SqlType Common, SqlValue[] Probes)? component;
        if (partitions.TryGetValue(source, out var partition) && partition.Ordinal == ordinal)
        {
            component = EvaluateProbeComponent(source, ordinal, valueSides, batch, outerResolver);
        }
        else
        {
            partitions[source] = partition = new CorrelatedScanPartition(ordinal, generation);
            // A probe reading the outer row is asked once per outer row, which
            // the partition serves from the first; one fixed for the statement
            // waits for a second execution to show the plan runs again.
            component = EvaluateProbeComponentReadingOuter(source, ordinal, valueSides, batch, outerResolver, out var readsOuter);
            if (!readsOuter)
                return null;
        }
        if (component is not var (common, probes) || !ConvertsWithoutError(source.StoredSchema[ordinal].Type, common))
            return null;
        if (partition.Buckets is null || partition.Generation != generation || !SameKeyType(partition.Common!, common))
        {
            if (partition.Generation != generation)
            {
                (partition.Generation, partition.Buckets) = (generation, null);
                return null;
            }
            var buckets = new Dictionary<SqlValueKey, List<byte[]>>();
            foreach (var bytes in source.UnchargedRowsFor(batch))
            {
                var value = RowDecoder.DecodeColumn(source.StoredSchema, source.StoredLayout(), bytes, ordinal, source.LobStore);
                if (!value.IsNull)
                    (System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(buckets, new SqlValueKey([value.CoerceTo(common)]), out _) ??= []).Add(bytes);
            }
            (partition.Buckets, partition.Common) = (buckets, common);
        }
        return partition.Buckets.TryGetValue(new SqlValueKey([probes[0]]), out var bucket) ? bucket : [];
    }

    /// <summary>
    /// <c>EvaluateProbeComponent</c>, noting in
    /// <paramref name="readsOuter"/> whether the probe read the outer row.
    /// </summary>
    private static (SqlType Common, SqlValue[] Probes)? EvaluateProbeComponentReadingOuter(
        FromSource source, int ordinal, Expression[] valueSides, BatchContext batch, Func<MultiPartName, SqlValue> outerResolver, out bool readsOuter)
    {
        var consulted = false;
        var component = EvaluateProbeComponent(source, ordinal, valueSides, batch, name =>
        {
            consulted = true;
            return outerResolver(name);
        });
        readsOuter = consulted;
        return component;
    }

    /// <summary>
    /// Whether values converted to <paramref name="a"/> and to <paramref name="b"/>
    /// key alike: one type, as its name and collation spell it, which a
    /// promotion can hand back as a new instance at every call.
    /// </summary>
    internal static bool SameKeyType(SqlType a, SqlType b) =>
        ReferenceEquals(a, b)
        || (a.GetType() == b.GetType() && a.ToString() == b.ToString() && a.Collation?.Name == b.Collation?.Name);

    /// <summary>
    /// One base-table source's scan rows as <see cref="TryReadCorrelatedPartition"/>
    /// keeps them for a statement: bucketed by the column at storage ordinal
    /// <see cref="Ordinal"/>, each value converted to <see cref="Common"/>,
    /// as of the table's <see cref="Generation"/>; no buckets until an
    /// execution builds them.
    /// </summary>
    internal sealed class CorrelatedScanPartition(int ordinal, long generation)
    {
        public readonly int Ordinal = ordinal;
        public long Generation = generation;
        public Dictionary<SqlValueKey, List<byte[]>>? Buckets;
        public SqlType? Common;
    }

    /// <summary>
    /// A tx-scoped row-lock read with no seek to take: every row in scan order,
    /// each lock let go where <paramref name="qualifier"/> rejects the row — a
    /// <c>SERIALIZABLE</c> one walking its keys as it reaches them.
    /// </summary>
    private static SeekOutcome QualifiedScan(HeapTable table, DataLockPlan plan, BatchContext batch, bool scanFences, RowLockQualifier qualifier)
    {
        IndexSeekDiagnostics.Sink?.Add($"Scan({table.Name})");
        if (scanFences && KeyLockGroup.RowGroupOf(table) is { } scanned && WalksKeyFence(table, plan, scanned))
        {
            batch.AwaitUncommittedDeletes(table);
            plan.Fence!.Settled = true;
            return new SeekOutcome(RowSecurity.FilterRows(table,
                WalkKeyFence(table, batch, plan, scanned, scanned.Commons, [KeyFenceInterval.Everything], descending: false), batch), seeks: false);
        }
        if (scanFences)
            batch.EnsureSerializableTableLock(table, plan);
        return new SeekOutcome(RowSecurity.FilterRows(table, QualifiedLockScan(table, batch, plan, qualifier), batch), seeks: false);
    }

    /// <summary>
    /// The conjuncts of a tx-scoped row-lock read that decide whether the lock
    /// a row just took is kept: real takes the lock to read the row and lets it
    /// go again when the row doesn't qualify, so a REPEATABLE READ or
    /// <c>UPDLOCK</c> scan holds only the rows it returns. Each is asked again
    /// by the residual WHERE of the rows it keeps, so it must answer alike
    /// however often it is asked, a row they reject being one the residual
    /// WHERE rejects too; a row failing only a conjunct outside them keeps its
    /// lock, erring toward real's stricter footprint rather than dropping a
    /// row it would have returned. Otherwise only the sargable shapes, which
    /// are deterministic over the row and fixed values, decide.
    /// </summary>
    /// <remarks>
    /// Reading a statement's own <c>WHERE</c> over the one source
    /// (<paramref name="conjuncts"/> with <c>where</c> set in
    /// <see cref="For"/>), every conjunct real pushes into its scan decides
    /// too — any reading only the source's columns and fixed values, however
    /// it reads them — save one a second evaluation could answer differently
    /// (<see cref="IsRepeatableScanPredicate"/>). Real's scan applies such a
    /// predicate itself and lets go the lock of a row it rejects, while one
    /// reached through a subquery or a join's <c>ON</c> is a filter above the
    /// scan, which keeps every lock the scan took (probed 2026-10-09 against
    /// SQL Server 2025: <c>UPDLOCK … WHERE v % 3 = 0</c> held twenty keys two
    /// rows in and 666 at its end, as did <c>XLOCK</c>, a <c>REPEATABLE
    /// READ</c> read and the predicate beside <c>NEWID() IS NOT NULL</c> or
    /// under an <c>OR</c>; through a correlated subquery or an <c>ON</c>, sixty
    /// and 2,000).
    /// </remarks>
    private sealed class RowLockQualifier(FromSource source, BooleanExpression[] conjuncts, Func<MultiPartName, SqlValue>? outerResolver)
    {
        public readonly FromSource Source = source;
        public readonly BooleanExpression[] Conjuncts = conjuncts;
        public readonly Func<MultiPartName, SqlValue>? OuterResolver = outerResolver;

        public static RowLockQualifier? For(
            FromSource source, List<BooleanExpression> conjuncts, Func<MultiPartName, SqlValue>? outerResolver, bool where = false, Predicate<BooleanExpression>? sought = null)
        {
            List<BooleanExpression>? sargable = null;
            FromSource[] one = [source];
            foreach (var conjunct in conjuncts)
            {
                if (IsSourceLocalSargable(source, conjunct, one) || (where && IsRepeatableScanPredicate(conjunct)) || sought?.Invoke(conjunct) == true)
                    (sargable ??= []).Add(conjunct);
            }
            return sargable is null ? null : new RowLockQualifier(source, [.. sargable], outerResolver);
        }

        /// <summary>
        /// Whether <paramref name="conjunct"/>, of a one-source query's
        /// <c>WHERE</c>, answers the same for a row however often it is asked:
        /// it reaches no subquery, draws nothing (<c>NEWID</c>,
        /// <c>NEWSEQUENTIALID</c>, <c>RAND</c>, <c>CRYPT_GEN_RANDOM</c>,
        /// <c>NEXT VALUE FOR</c>) and calls no user or CLR function, whose body
        /// could. The residual <c>WHERE</c> asks it again of each row the scan
        /// keeps.
        /// </summary>
        private static bool IsRepeatableScanPredicate(BooleanExpression conjunct)
        {
            var repeatable = true;
            conjunct.Walk(ref repeatable, static (node, shape, ref repeatable) => repeatable &= Repeats(node, shape));
            return repeatable;
        }
    }

    // Whether the conjunct is a comparison `equalities` or `bounds` took its
    // seek's value from.
    private static bool ComparesSoughtColumn(
        FromSource source, BooleanExpression conjunct, Dictionary<int, Expression[]> equalities, Dictionary<int, RangeBoundExprs> bounds)
    {
        if (conjunct.TryGetEqualityOperands(out var left, out var right))
            return IsKey(left, right) || IsKey(right, left);
        if (conjunct.TryGetRangeOperands(out left, out _, out right))
            return IsBound(left, right) || IsBound(right, left);
        return conjunct.TryGetBetweenOperands(out var value, out var lower, out var upper) && IsBound(value, lower) && IsBound(value, upper);

        bool IsKey(Expression column, Expression value) =>
            TryIdentifyIndexableColumn(source, column, out var ordinal) && equalities.TryGetValue(ordinal, out var keys)
                && keys is [{ } key] && ReferenceEquals(key, value);

        bool IsBound(Expression column, Expression value) =>
            TryIdentifyIndexableColumn(source, column, out var ordinal) && bounds.TryGetValue(ordinal, out var bound)
                && (ReferenceEquals(bound.Lower, value) || ReferenceEquals(bound.Upper, value));
    }

    // Whether the node itself, whatever its children do, answers the same
    // however often it is asked.
    private static bool Repeats(ExpressionNode node, NodeShape shape) =>
        node is not (NewId or NewSequentialId or Rand or CryptGenRandom or NextValueFor or UserFunctionCall or ClrFunctionCall or ClrTypeMemberCall or ClrTypeMutation or AssignmentExpression)
        && !shape.Locals.Exists(static local => local is Selection);

    // A tx-scoped row-lock read with nothing to seek on: every row in scan
    // order, through the qualifying lock pipeline.
    private static IEnumerable<byte[]> QualifiedLockScan(HeapTable table, BatchContext batch, DataLockPlan plan, RowLockQualifier qualifier)
    {
        if (!plan.SkipBlockedRows && ClusteredScan.KeyOrdinals(table) is not null)
        {
            var listing = SeekListing.OfScan(table);
            foreach (var row in ReadSeek(table, batch, plan, ClusteredScan.Addresses(table), qualifier, seeks: 1, listing))
                yield return row;
            yield break;
        }
        var firstPage = BatchContext.FirstPageToRead(table);
        if (!plan.SkipBlockedRows)
            batch.AwaitUncommittedDeletes(table);
        var addresses = batch.LockingScanOrder(table, out var keys, out _, follow: !plan.SkipBlockedRows
            && (Volatile.Read(ref table.ActiveDataWriters) != 0 || Volatile.Read(ref table.ActiveUpdateLocks) != 0 || table.HoldsSupersededRows));
        if (addresses is null)
        {
            addresses = [];
            foreach (var (page, slot, bytes) in table.Heap.EnumerateRowsAndDeletes(firstPage))
            {
                // A delete begun since the wait above is the materializer's to
                // wait out.
                if (bytes is not null || (!plan.SkipBlockedRows && batch.MayComeBack(table, (page, slot))))
                    addresses.Add((page, slot));
            }
        }
        // In key order, a statement waiting on its client mid-result reads on
        // from where it stopped as the table stands then (see SuspendedScanRest).
        var rest = ClusteredScan.ServesKeyedOrder(table) && KeyLockGroup.RowGroupOf(table) is { } rowGroup
            ? new SuspendedScanRest(table, rowGroup)
            : null;
        foreach (var row in MaterializeWithLockChecks(table, batch, plan, addresses, qualifier, keys: keys?.Count == addresses.Count ? keys : null, rest: rest))
            yield return row;
    }

    /// <summary>
    /// Takes the phantom protection a SERIALIZABLE / <c>HOLDLOCK</c> reader is
    /// owed over <paramref name="table"/> up front: the key locks of the
    /// intervals the sargable conjuncts pin on the leading columns of an index
    /// the read can't walk (<see cref="WalksKeyFence"/>). The mode comes off
    /// the plan, so an <c>UPDLOCK</c> / <c>XLOCK</c> reader locks the same keys
    /// in <c>RangeS-U</c> / <c>RangeX-X</c>.
    /// </summary>
    /// <remarks>
    /// Deliberately not short-circuited on an already-settled fence: a
    /// correlated inner re-plans per outer row, and each outer value names
    /// keys of its own that have to be locked too.
    /// </remarks>
    private static void SettleSerializablePhantomFence(HeapTable table, DataLockPlan plan, BatchContext batch, KeyFence fence)
    {
        var mode = plan.SerializableRangeMode!.Value;
        if (plan.Fence is { } settled)
        {
            settled.Settled = true;
            settled.NoteKeysFenced(table, fence.Group, fence.Intervals, lookupRows: true);
        }
        // The rows are locked with their keys, whatever the mode: the read may
        // go by another index, and never meet one the fence's key has it reject.
        batch.AcquireKeyFence(table, fence.Group, fence.Commons, fence.Intervals, mode, KeyFenceKind.Read, lookupRows: true);
    }

    /// <summary>
    /// Whether a SERIALIZABLE read of <paramref name="group"/>'s keys produces
    /// its rows by walking them (<see cref="WalkKeyFence"/>), by a read that
    /// waits on what it meets: an index whose order the seek cache's ordered
    /// view is — every column ascending, and for the clustered key NOT NULL,
    /// since the view holds no NULL key a scan would read; a nonclustered
    /// index unfiltered.
    /// </summary>
    private static bool WalksKeyFence(HeapTable table, DataLockPlan plan, KeyLockGroup group)
    {
        if (plan.SkipBlockedRows || plan.NoLockReader)
            return false;
        if (group.IsRowGroup)
            return ClusteredScan.ServesKeyedOrder(table);
        switch (group.Owner)
        {
            case KeyConstraint key:
                for (var i = 0; i < key.StorageOrdinals.Length; i++)
                {
                    if (key.IsDescending(i))
                        return false;
                }
                return true;
            case Storage.Index { Filter: null } index:
                foreach (var column in index.KeyColumns)
                {
                    if (column.IsDescending)
                        return false;
                }
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// How many rows <paramref name="fence"/>'s intervals hold now: a walked
    /// read's candidate count, which picks the source a joined read drives
    /// from as a seek's does.
    /// </summary>
    private static int CountFencedRows(HeapTable table, KeyFence fence)
    {
        var heap = table.Heap;
        var cache = HeapSeekCache.For(heap);
        var count = 0;
        foreach (var interval in fence.Intervals)
        {
            var anchors = cache.KeyLockAnchors(heap, table.StoredColumns, heap, fence.Group.Ordinals, fence.Commons,
                interval.Lower, interval.LowerInclusive, interval.Upper, interval.UpperInclusive, int.MaxValue)!;
            for (var i = 0; i < anchors.Count - 1; i++)
                count += anchors[i].Rids.Length;
        }
        return count;
    }

    /// <summary>
    /// The index and the intervals of its key space a SERIALIZABLE access
    /// reads, as <see cref="ComputeKeyFence"/> settles them.
    /// </summary>
    internal sealed class KeyFence(KeyLockGroup group, SqlType[] commons, List<KeyFenceInterval> intervals)
    {
        public readonly KeyLockGroup Group = group;

        /// <summary>Per anchor ordinal, the type the bounds compare in.</summary>
        public readonly SqlType[] Commons = commons;

        public readonly List<KeyFenceInterval> Intervals = intervals;

        /// <summary>Whether <paramref name="image"/>, a row of <paramref name="table"/>, is under one of the keys, as the seek cache files it.</summary>
        public bool Holds(HeapTable table, byte[] image) =>
            HeapSeekCache.TryComputeEntryKey(image, this.Group.Ordinals, this.Commons, table.StoredColumns, table.Heap, out var key)
            && this.Intervals.Exists(interval => Inside(interval, key));

        /// <summary>Whether <paramref name="other"/> is the same keys of the same index.</summary>
        public bool IsSameAs(KeyFence other)
        {
            if (!ReferenceEquals(this.Group, other.Group) || this.Intervals.Count != other.Intervals.Count || !this.Commons.AsSpan().SequenceEqual(other.Commons))
                return false;
            for (var i = 0; i < this.Intervals.Count; i++)
            {
                var (mine, theirs) = (this.Intervals[i], other.Intervals[i]);
                if (mine.LowerInclusive != theirs.LowerInclusive || mine.UpperInclusive != theirs.UpperInclusive
                    || !SameBound(mine.Lower, theirs.Lower) || !SameBound(mine.Upper, theirs.Upper))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool SameBound(SqlValueKey? mine, SqlValueKey? theirs) =>
            mine is { } a && theirs is { } b ? a.ComponentCount == b.ComponentCount && HeapSeekCache.CompareKeys(a, b) == 0 : mine is null && theirs is null;
    }

    /// <summary>
    /// Most probe tuples an <c>IN</c> list's cartesian product fences one by
    /// one; past it the fence takes the hull of each column's values instead.
    /// </summary>
    private const int KeyFenceProbeCap = 256;

    /// <summary>
    /// The index and key intervals a SERIALIZABLE access reads instead of the
    /// whole table, or <c>null</c> when no conjunct offers one.
    /// <para>
    /// Soundness rests on the same property the seek does: every conjunct here
    /// is a top-level <c>AND</c> factor of the predicate, so every row the
    /// query can ever return satisfies it, so every row that could become a
    /// phantom carries a key inside one of the intervals. Only a <b>leading
    /// prefix</b> of some key / index qualifies — mirroring real, which
    /// range-locks along an index and locks the whole key space when there is
    /// none to walk.
    /// </para>
    /// <para>
    /// The fence follows the equality prefix as deep as the conjuncts pin it
    /// (<c>a = 1 AND b = 2</c> against a key on <c>(a, b)</c> reads the single
    /// tuple), and extends one column further when a range bound lands on the
    /// key column right after the prefix (<c>a = 1 AND b BETWEEN 2 AND 5</c>).
    /// A prefix the predicate stops short of stays open, so <c>a = 1</c> alone
    /// reads every <c>b</c> under <c>a = 1</c>. A unique key pinned whole wins,
    /// else the longest prefix across all
    /// keys / indexes, keys walked before indexes so a tie doesn't ride
    /// on dictionary enumeration order, and a bound continuation breaks a tie
    /// between equal prefixes; another index leaving far fewer rows is read
    /// instead (<see cref="NarrowestSeek"/>), as a seek is.
    /// </para>
    /// <para>
    /// An <c>IN</c> list reads one interval per value — per tuple of the
    /// cartesian product across a multi-column prefix — as real's seek does,
    /// so the gaps between the listed values stay free (probed 2026-09-28
    /// against SQL Server 2025). Past <see cref="KeyFenceProbeCap"/> tuples it
    /// reads the hull of each column's values instead.
    /// </para>
    /// </summary>
    private static KeyFence? ComputeKeyFence(
        FromSource source,
        HeapTable table,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        Dictionary<int, Expression[]> equalities,
        Dictionary<int, RangeBoundExprs> bounds)
    {
        if (equalities.Count == 0 && bounds.Count == 0)
            return null;

        var resolved = new Dictionary<int, (SqlType Common, SqlValue[] Probes)?>();
        List<(KeyLockGroup Group, SoughtKey Key)>? sought = null;
        KeyLockGroup? best = null;
        var bestLength = 0;
        var bestContinues = false;
        foreach (var owner in EnumerateKeyOwners(table))
        {
            if (KeyLockGroup.For(table, owner) is not { } group)
                continue;
            var ordinals = group.Ordinals;
            var keyLength = group.KeyLength;
            var length = 0;
            while (length < keyLength && ResolveComponent(ordinals[length]) is not null)
                length++;
            var continues = length < keyLength && bounds.ContainsKey(ordinals[length]);
            if (length == 0 && !continues)
                continue;
            // One whole unique key is the narrowest interval there is, as in
            // TryComputeEqualityCandidates.
            var whole = group is { IsUnique: true, Owner: not Storage.Index { Filter: not null } } && length == keyLength;
            if (best is null || whole || length > bestLength || (length == bestLength && continues && !bestContinues))
                (best, bestLength, bestContinues) = (group, length, continues);
            if (whole)
                break;
            (sought ??= []).Add((group, new(ordinals, length, continues)));
        }

        if (best is null)
            return null;
        if (sought is { Count: > 1 } && bestLength > 0 && !NamesIndex(source, out _))
        {
            var chosen = sought.Find(one => ReferenceEquals(one.Group, best)).Key;
            var others = sought.FindAll(one => !ReferenceEquals(one.Group, best)).ConvertAll(static one => one.Key);
            if (NarrowestSeek(source, table, batch, outerResolver, bounds, chosen, others, ResolveComponent) is { } narrowest)
            {
                best = sought.Find(one => ReferenceEquals(one.Key.Ordinals, narrowest.Ordinals)).Group;
                (bestLength, bestContinues) = (narrowest.Length, narrowest.Continues);
            }
        }

        var commons = (SqlType[])best.Commons.Clone();
        var probeSets = new SqlValue[bestLength][];
        var tuples = 1L;
        for (var i = 0; i < bestLength; i++)
        {
            var (common, probes) = resolved[best.Ordinals[i]]!.Value;
            commons[i] = common;
            probeSets[i] = probes;
            tuples *= probes.Length;
        }

        var hasLower = false;
        var hasUpper = false;
        SqlValue lowerValue = default;
        SqlValue upperValue = default;
        var lowerInclusive = true;
        var upperInclusive = true;
        if (bestContinues)
        {
            var boundOrdinal = best.Ordinals[bestLength];
            var bound = bounds[boundOrdinal];
            // A NULL bound makes the conjunct UNKNOWN for every row present or
            // future, so the query's result is permanently empty and no insert
            // can phantom into it; an unevaluatable one can't narrow anything.
            // Either way the equality prefix behind it is still a sound fence,
            // so keep that and drop the continuation.
            var boundEval = EvaluateRangeBounds(bound, source.StoredSchema[boundOrdinal].Type, batch, outerResolver,
                out var boundCommon, out hasLower, out lowerValue, out hasUpper, out upperValue);
            if (boundEval == BoundEval.Value && SqlType.KeepsKeyOrder(source.StoredSchema[boundOrdinal].Type, boundCommon))
            {
                commons[bestLength] = boundCommon;
                lowerInclusive = !hasLower || bound.LowerInclusive;
                upperInclusive = !hasUpper || bound.UpperInclusive;
            }
            else if (bestLength == 0)
            {
                return boundEval == BoundEval.Null ? new KeyFence(best, commons, []) : null;
            }
            else
            {
                hasLower = hasUpper = false;
            }
        }

        var uniquePoint = best.IsUnique && bestLength == best.KeyLength;
        var intervals = new List<KeyFenceInterval>();
        if (tuples > KeyFenceProbeCap)
        {
            var low = new SqlValue[bestLength];
            var high = new SqlValue[bestLength];
            for (var i = 0; i < bestLength; i++)
            {
                low[i] = high[i] = probeSets[i][0];
                foreach (var probe in probeSets[i])
                {
                    if (probe.CompareTo(low[i]) < 0)
                        low[i] = probe;
                    if (probe.CompareTo(high[i]) > 0)
                        high[i] = probe;
                }
            }
            intervals.Add(Interval(low, high, uniquePoint: false));
            return new KeyFence(best, commons, intervals);
        }

        var tuple = new SqlValue[bestLength];
        AddTuples(0);
        return new KeyFence(best, commons, intervals);

        void AddTuples(int column)
        {
            if (column == bestLength)
            {
                intervals.Add(Interval(tuple, tuple, uniquePoint));
                return;
            }
            foreach (var probe in probeSets[column])
            {
                tuple[column] = probe;
                AddTuples(column + 1);
            }
        }

        // The interval a prefix tuple pins, continued by the range bound when
        // there is one. A side with nothing to bound it stays open.
        KeyFenceInterval Interval(SqlValue[] lowPrefix, SqlValue[] highPrefix, bool uniquePoint)
        {
            SqlValueKey? lower = hasLower ? new SqlValueKey([.. lowPrefix, lowerValue]) : lowPrefix.Length == 0 ? null : new SqlValueKey([.. lowPrefix]);
            SqlValueKey? upper = hasUpper ? new SqlValueKey([.. highPrefix, upperValue]) : highPrefix.Length == 0 ? null : new SqlValueKey([.. highPrefix]);
            return new KeyFenceInterval(lower, lowerInclusive, upper, upperInclusive, uniquePoint);
        }

        // Resolves (and memoizes) the probe components for one column, null for
        // a column that can't anchor the fence — no stable-value equality, or a
        // dropped probe (cross-collation, unpromotable) whose value the
        // residual predicate might still admit through some other path, or a
        // comparison that more keys than the one it names can satisfy. Each
        // bounds the prefix there rather than under-fencing.
        (SqlType Common, SqlValue[] Probes)? ResolveComponent(int storageOrdinal)
        {
            if (resolved.TryGetValue(storageOrdinal, out var cached))
                return cached;
            (SqlType Common, SqlValue[] Probes)? component = null;
            if (equalities.TryGetValue(storageOrdinal, out var valueSides))
            {
                var columnType = source.StoredSchema[storageOrdinal].Type;
                var evaluated = EvaluateProbeComponent(source, storageOrdinal, valueSides, batch, outerResolver, out var complete);
                if (complete && (evaluated is not { } probed || SqlType.KeepsKeyOrder(columnType, probed.Common)))
                    component = evaluated ?? (columnType, []);
            }

            resolved[storageOrdinal] = component;
            return component;
        }
    }

    // Every key constraint then every rowstore index of the table, the
    // objects a key fence can walk.
    private static IEnumerable<object> EnumerateKeyOwners(HeapTable table)
    {
        foreach (var key in table.KeyConstraints)
            yield return key;
        foreach (var index in table.Indexes)
        {
            if (!index.IsColumnstore && index.KeyColumns.Length != 0)
                yield return index;
        }
    }

    // Maps each indexable column of THIS source carrying a stable-value
    // equality conjunct (or IN-list / OR-of-equalities on the same column) to
    // its value side(s). First writer wins per column; a redundant later
    // conjunct just stays as a residual filter.
    // <paramref name="probeTable"/> / <paramref name="probeBatch"/> opt the
    // source into the drive-side transform for a small uncorrelated
    // `col IN (SELECT …)`: its values become one more equality family. Passing
    // neither (every caller but the query path) leaves such a conjunct alone.
    private static Dictionary<int, Expression[]> CollectColumnEqualities(
        FromSource source,
        List<BooleanExpression> conjuncts,
        bool allowCorrelatedColumnValue,
        FromSource[]? planSources = null,
        HeapTable? probeTable = null,
        BatchContext? probeBatch = null,
        Func<MultiPartName, SqlValue>? outerResolver = null)
    {
        var equalities = new Dictionary<int, Expression[]>();
        List<BooleanExpression>? asking = null;
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetEqualityOperands(out var left, out var right))
            {
                _ = TryRecordColumnEquality(source, left, right, equalities, allowCorrelatedColumnValue, planSources)
                    || TryRecordColumnEquality(source, right, left, equalities, allowCorrelatedColumnValue, planSources)
                    || (probeTable is not null && probeBatch is not null
                        && (TryRecordSubqueryValue(source, probeTable, probeBatch, outerResolver, left, right, equalities, allowCorrelatedColumnValue, planSources)
                            || TryRecordSubqueryValue(source, probeTable, probeBatch, outerResolver, right, left, equalities, allowCorrelatedColumnValue, planSources)));
                continue;
            }
            if (conjunct.TryGetEqualityFamily(out var family))
            {
                _ = TryRecordEqualityFamily(source, family, equalities, allowCorrelatedColumnValue, planSources);
                continue;
            }
            if (probeTable is not null && probeBatch is not null && conjunct.AsksASubquery)
                (asking ??= []).Add(conjunct);
        }

        // Once every other is known: a seek of few rows asks a large body of each
        // sooner than it is listed.
        foreach (var conjunct in asking ?? [])
        {
            if (!conjunct.LooksUpEachRow || !HasSeekableLeadingPrefix(probeTable!, equalities)
                || SeeksMoreThan(source, probeTable!, probeBatch!, outerResolver, equalities, [], SemiJoinProbe.PerRowEvaluationsBeforeBuild))
            {
                if (TryRecordSubqueryProbeFamily(source, planSources ?? [source], probeTable!, probeBatch!, outerResolver, conjunct, equalities) && NamesNoRow(equalities))
                    RunScalarSubqueries(conjuncts, planSources ?? [source], probeBatch!, outerResolver);
            }
        }

        return equalities;
    }

    // Whether a column equals nothing, as one IN a subquery of no rows does.
    private static bool NamesNoRow(Dictionary<int, Expression[]> equalities)
    {
        foreach (var (_, values) in equalities)
        {
            if (values is [Value { Constant.IsNull: true }])
                return true;
        }
        return false;
    }

    // Whether a scalar subquery's rows are of one key at most, or cut short,
    // which real joins to the rows that ask for its value as it does a table.
    private static bool ReadsOneRowAtMost(Selection inner) => !inner.IsGrouped
        && (inner.HasTopOrOffsetOrFetch
            || (inner.BranchFromSources is [{ BackingTable: { } table, LateralPlan: null } only]
                && PinsUniqueKey(table, only, [.. (inner.ClauseExpressions ?? []).OfType<BooleanExpression>()], out _)));

    // Runs, for a read a subquery leaves no row to, what the others' rows would
    // have raised: real has the value of each uncorrelated scalar subquery ahead
    // of any row, save in a CASE's arm or where it is of one row, though not what
    // an IN or EXISTS asks (probed 2026-12-29 against SQL Server 2025).
    private static void RunScalarSubqueries(List<BooleanExpression> conjuncts, FromSource[] sources, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var state = (Sources: sources, Batch: batch, Resolver: outerResolver ?? ThrowOnColumnReference);
        foreach (var conjunct in conjuncts)
        {
            conjunct.Walk(ref state, static (node, shape, ref state) =>
            {
                if (node is ScalarSubqueryExpression subquery && !ReadsOneRowAtMost(subquery.Inner) && !ReadsRowsIn(subquery, state.Sources))
                    _ = subquery.HasOneValue(state.Batch, state.Resolver, raises: true);
                return node is not (CaseExpression or Iif);
            });
        }
    }

    /// <summary>
    /// Records a small <b>uncorrelated</b> <c>col IN (SELECT …)</c>'s values as
    /// this column's equality family, which is what makes the read drive from
    /// the values (one seek each) rather than scan every row and probe it
    /// against them. The subject has to be an indexable column that <b>leads</b>
    /// some key / index — the structural precondition for a seek — and that is
    /// asked <em>before</em> the body is materialized, so a body that could
    /// never drive one is never executed on this account. The materialization
    /// itself goes through the statement's subquery memo, so the per-row
    /// evaluation reads the same values rather than running the body again, and
    /// a correlated body simply records itself as per-row there and declines.
    /// The <c>IN</c> conjunct stays in the residual WHERE like every other
    /// matched conjunct, so a NULL among the inner values — left out of the
    /// probes, since it equi-matches nothing — still reaches its three-valued
    /// answer for the rows the seek did select, and the rows it didn't select
    /// were ones the predicate answered FALSE or UNKNOWN for anyway.
    /// A body naming a column of <paramref name="planSources"/> isn't run at
    /// all: beside an enclosing query it would find the name there, where one
    /// of its tables goes by the same alias.
    /// </summary>
    private static bool TryRecordSubqueryProbeFamily(
        FromSource source,
        FromSource[] planSources,
        HeapTable table,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        BooleanExpression conjunct,
        Dictionary<int, Expression[]> equalities)
    {
        return (outerResolver is null || !ReadsRowsIn(conjunct, planSources))
            && conjunct.TryMaterializeProbeFamily(
                batch,
                outerResolver ?? ThrowOnColumnReference,
                subject => ProbeSubjectType(source, table, subject, equalities),
                DrivingValueCap(table),
                out var family)
            && TryRecordEqualityFamily(source, family, equalities, allowCorrelatedColumnValue: false);
    }

    // Whether a subquery in the node names a column of these sources, whose rows
    // it then waits for.
    private static bool ReadsRowsIn(ExpressionNode node, FromSource[] sources)
    {
        var state = (Sources: sources, Reads: false);
        node.Walk(ref state, static (_, shape, ref state) =>
        {
            var sources = state.Sources;
            foreach (var local in shape.Locals)
            {
                state.Reads |= local is Selection body && ReachOf(body) is { } names
                    && Array.Exists(names, name => TryBindSourceColumn(sources, name) is not null);
            }
            return !state.Reads;
        });
        return state.Reads;
    }

    // Where nothing else gives a seek of few rows, an EXISTS correlating on one
    // equality with a column that leads a key or index gives it the keys its body
    // names, as real's plan drives from them, over a table holding more rows than
    // the seeks could save reading.
    private static void RecordSemiJoinKeys(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, List<BooleanExpression> conjuncts,
        Dictionary<int, Expression[]> equalities, Dictionary<int, RangeBoundExprs> bounds)
    {
        var rows = table.Heap.RowCount;
        if (rows <= UnionSeekProbeCap)
            return;
        var cap = DrivingValueCap(table);
        bool? narrow = null;
        foreach (var conjunct in conjuncts)
        {
            if (!conjunct.CorrelatesOnOneKey)
                continue;
            narrow ??= (HasSeekableLeadingPrefix(table, equalities) || FindRangeLeadingKey(table, bounds, out _) is not null)
                && !SeeksMoreThan(source, table, batch, outerResolver, equalities, bounds, cap);
            if (narrow == true)
                return;
            if (conjunct.TryMaterializeSemiJoinFamily(
                    batch, subject => ProbeSubjectType(source, table, subject, equalities), cap, rows, alone: conjuncts.Count == 1, out var family)
                && TryRecordEqualityFamily(source, family, equalities, allowCorrelatedColumnValue: false))
            {
                if (NamesNoRow(equalities))
                    RunScalarSubqueries(conjuncts, [source], batch, outerResolver);
                return;
            }
        }
    }

    // Whether the seek the equalities and bounds give finds more rows than `cap`.
    private static bool SeeksMoreThan(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver,
        Dictionary<int, Expression[]> equalities, Dictionary<int, RangeBoundExprs> bounds, int cap)
    {
        if (ComputeKeyFence(source, table, batch, outerResolver, equalities, bounds) is not { } sought)
            return false;
        var found = 0;
        foreach (var interval in sought.Intervals)
        {
            found += HeapSeekCache.For(table.Heap).Count(
                table.Heap, table.StoredColumns, table.Heap, sought.Group.Ordinals, sought.Commons,
                interval.Lower, interval.LowerInclusive, interval.Upper, interval.UpperInclusive, cap);
            if (found > cap)
                return true;
        }
        return false;
    }

    // Records `column = <value>` where the value is computed from uncorrelated
    // subqueries.
    private static bool TryRecordSubqueryValue(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver,
        Expression columnSide, Expression valueSide, Dictionary<int, Expression[]> equalities, bool allowCorrelatedColumnValue, FromSource[]? planSources) =>
        TryIdentifyIndexableColumn(source, columnSide, out var ordinal)
        && !equalities.ContainsKey(ordinal)
        && IsSubqueryValue(source, ordinal, valueSide, table, batch, outerResolver, allowCorrelatedColumnValue, planSources)
        && equalities.TryAdd(ordinal, [valueSide]);

    // Whether a subquery of the predicate reads the table, as far as its shape
    // tells: one that doesn't say what it reads may.
    private static bool ReadsInSubquery(ExpressionNode predicate, HeapTable table)
    {
        var state = (Table: table, Reads: false);
        predicate.Walk(ref state, static (_, shape, ref state) =>
        {
            foreach (var local in shape.Locals)
                state.Reads |= local is Selection inner && Reads(inner, state.Table);
            return !state.Reads;
        });
        return state.Reads;

        static bool Reads(Selection plan, HeapTable table) =>
            plan.BranchFromSources is not { } sources
            || Array.Exists(sources, source => ReferenceEquals(source.BackingTable, table) || source.BackingView is not null || (source.LateralPlan is { } body && Reads(body, table)))
            || Array.Exists(plan.ProjectionExpressions ?? [], projection => ReadsInSubquery(projection, table))
            || Array.Exists(plan.ClauseExpressions ?? [], clause => ReadsInSubquery(clause, table));
    }

    // Whether `valueSide`, compared with the column at `ordinal`, is computed
    // from uncorrelated subqueries and fixed values alone: `id = (SELECT MAX(…)
    // …)`, `id > (SELECT MAX(…) …) - 10`, whose value real's plan has before it
    // seeks by it (probed 2026-12-29 against SQL Server 2025). Each is run once
    // for the statement here, for the residual WHERE to read again, so the
    // column has to lead a key or index. A small table is sought too: a scan
    // would wait for, and lock, rows the seek never meets.
    private static bool IsSubqueryValue(
        FromSource source, int ordinal, Expression valueSide, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver,
        bool allowCorrelatedColumnValue, FromSource[]? planSources)
    {
        if (table.Heap.RowCount == 0 || !LeadsSomeKeyOrIndex(table, ordinal))
            return false;
        List<ScalarSubqueryExpression> subqueries = [];
        if (!ComputesFromStableValues(valueSide, source, allowCorrelatedColumnValue, planSources, subqueries) || subqueries.Count == 0
            || (outerResolver is not null && ReadsRowsIn(valueSide, planSources ?? [source])))
        {
            return false;
        }
        foreach (var subquery in subqueries)
        {
            if (!subquery.HasOneValue(batch, outerResolver ?? ThrowOnColumnReference))
                return false;
        }
        return true;
    }

    // The type of the column a materialized probe family would seek on: an
    // indexable column of `source` leading some key or index of `table` that no
    // equality pins yet; null for any other subject.
    private static SqlType? ProbeSubjectType(FromSource source, HeapTable table, Expression subject, Dictionary<int, Expression[]> equalities) =>
        TryIdentifyIndexableColumn(source, subject, out var ordinal)
        && !equalities.ContainsKey(ordinal)
        && LeadsSomeKeyOrIndex(table, ordinal)
            ? source.StoredSchema[ordinal].Type
            : null;

    // Whether a storage ordinal is the leading key column of some key / index —
    // the structural precondition a probe family needs to seek at all.
    private static bool LeadsSomeKeyOrIndex(HeapTable table, int storageOrdinal)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (key.StorageOrdinals.Length > 0 && key.StorageOrdinals[0] == storageOrdinal)
                return true;
        }
        foreach (var index in table.Indexes)
        {
            if (index.KeyColumns.Length > 0 && index.KeyColumns[0].StorageOrdinal == storageOrdinal)
                return true;
        }
        return false;
    }

    // Wraps a narrowed row stream back into a single-source array, preserving the
    // original source's column / storage / view metadata, and recording for the
    // index usage counters whether it seeks and on which storage ordinals (null:
    // the base index) — a locking read narrowed without a seek scans.
    private static FromSource[] SeekedSource(FromSource source, IEnumerable<byte[]> rows, int[]? seekOrdinals = null, bool seeks = true, bool equality = false) =>
    [
        new FromSource(
            source.Qualifier, source.ColumnNames, source.Columns, source.StoredSchema,
            source.StorageOrdinals, source.LobStore, rows, source.LateralPlan,
            source.BackingTable, source.BackingView, unaliasedName: source.UnaliasedName)
        {
            ColumnNaming = source.ColumnNaming,
            WrittenPlace = source.WrittenPlace,
            SeesFrom = source.SeesFrom,
            Seeks = seeks,
            SeekOrdinals = seekOrdinals,
            SeekIsEquality = equality,
        },
    ];

    // The lower / upper bound expressions collected for one column from range
    // conjuncts. First writer wins per side: a redundant second bound (e.g. a
    // looser `col > 0` alongside `col > 5`) stays as a residual filter. A
    // column bounded by a LIKE instead carries its pattern and escape, whose
    // range is settled per execution from their values (EvaluateLikeBounds).
    internal sealed class RangeBoundExprs
    {
        public Expression? Lower;
        public bool LowerInclusive;
        public Expression? Upper;
        public bool UpperInclusive;
        public Expression? LikePattern;
        public Expression? LikeEscape;
    }

    /// <summary>
    /// Narrows a single-base-table scan to a range seek when WHERE carries a
    /// range bound (<c>col &gt; v</c> / <c>col &lt;= v</c> / <c>col BETWEEN lo AND
    /// hi</c>, either operand order) on the <b>leading</b> key column of some
    /// index or key, and the bound value(s) are stable. This is the no-equality
    /// fallback: an equality-prefix continued by a range is narrowed by the
    /// equality path instead (its seek predicate extends one range column past
    /// the prefix), and a range on a non-leading, non-continuation column stays
    /// residual. The bound conjuncts remain in the residual WHERE, so the seek
    /// only narrows the candidate set.
    /// </summary>
    private static bool TrySeekByRange(
        FromSource source,
        HeapTable table,
        DataLockPlan plan,
        BatchContext batch,
        long? snapshotXid,
        Func<MultiPartName, SqlValue>? outerResolver,
        Dictionary<int, RangeBoundExprs> bounds,
        RowLockQualifier? qualifier,
        out IEnumerable<byte[]> seekRows,
        out int candidateCount)
    {
        var listedAt = Volatile.Read(ref table.Heap.MutationGeneration);
        if (!TryComputeRangeCandidates(source, table, batch, outerResolver, bounds, out var candidates, out var order, judgeCover: true, scanLocks: snapshotXid is null && ScanShowsInLocks(table, plan) && !ScansByHint(source)))
        {
            seekRows = [];
            candidateCount = -1;
            return false;
        }

        candidateCount = candidates.Count;
        seekRows = snapshotXid is { } sx
            ? MaterializeSnapshotCandidates(table, batch, sx, candidates, ColumnsSoughtBy(null, bounds), writeTargetAddresses: plan.WriteTargetAddresses)
            : ReadSeek(table, batch, plan, candidates, qualifier, seeks: 1, new SeekListing(source, outerResolver, equalities: null, bounds, order, listedAt));
        if (snapshotXid is null && (plan is { RowTxScoped: true, RowMode: not null } or { Pages.Held: true })
            && RangeSeekBounds(source, table, batch, outerResolver, bounds) is var (group, lower, lowerInclusive, upper, upperInclusive))
        {
            if (lower is { } landing)
                NoteSeekPage(table, plan, batch, group, landing, lowerInclusive, upper: false);
            if (upper is { } end)
                seekRows = ThenNoteSeekEnd(seekRows, table, plan, batch, group, end, upperInclusive);
        }
        return true;
    }

    // A row-locking range seek of the clustered key reads the page it lands on
    // and, once it has read its rows, the entry past its range, whose pages
    // keep its intent (BatchContext.NoteSeekLanding) — or, under PAGLOCK, the
    // pages' own lock (BatchContext.LockSeekPage). Null for a seek of any
    // other index, or bounds that don't evaluate.
    private static (KeyLockGroup Group, SqlValueKey? Lower, bool LowerInclusive, SqlValueKey? Upper, bool UpperInclusive)? RangeSeekBounds(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, RangeBoundExprs> bounds)
    {
        if (FindRangeLeadingKey(table, bounds, out var clustered) is not { } key || !clustered
            || KeyLockGroup.RowGroupOf(table) is not { } group || group.Ordinals[0] != key[0])
        {
            return null;
        }
        var bound = bounds[key[0]];
        return EvaluateRangeBounds(bound, source.StoredSchema[key[0]].Type, batch, outerResolver,
            out _, out var hasLower, out var lower, out var hasUpper, out var upper) != BoundEval.Value
            ? null
            : (group, hasLower ? new SqlValueKey([lower]) : null, bound.LowerInclusive, hasUpper ? new SqlValueKey([upper]) : null, bound.UpperInclusive);
    }

    private static void NoteSeekPage(HeapTable table, DataLockPlan plan, BatchContext batch, KeyLockGroup group, SqlValueKey bound, bool inclusive, bool upper)
    {
        if (plan.RowMode is { } rowMode && plan.RowTxScoped)
        {
            if (upper)
                batch.NoteSeekEnd(table, group, bound, inclusive, rowMode);
            else
                batch.NoteSeekLanding(table, group, bound, inclusive, rowMode);
        }
        else
        {
            batch.LockSeekPage(table, plan, group, bound, inclusive, upper);
        }
    }

    // The seek's rows, then the page of the entry past its range, which the
    // seek reads only once it has read them all: one a TOP or a reader
    // stopping early never reaches.
    private static IEnumerable<byte[]> ThenNoteSeekEnd(IEnumerable<byte[]> rows, HeapTable table, DataLockPlan plan, BatchContext batch, KeyLockGroup group, SqlValueKey upper, bool inclusive)
    {
        foreach (var row in rows)
            yield return row;
        NoteSeekPage(table, plan, batch, group, upper, inclusive, upper: true);
    }

    // The range seek's counterpart of AwaitUncommittedDeletesMatching: waits
    // out another session's uncommitted delete of a row whose pre-image lies
    // inside every bounded column's range.
    private static bool AwaitUncommittedDeletesInRange(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, RangeBoundExprs> bounds)
    {
        if (OtherSessionsDeletedRows(table, batch, SoughtBy(source, batch, outerResolver, equalities: null, bounds)) is not { } deleted)
            return false;
        var matched = false;
        var finds = RangeMatcher(table, batch, outerResolver, bounds);
        foreach (var (image, resource) in deleted)
        {
            if (finds(image))
            {
                _ = batch.AwaitRowWritersOf(table, resource);
                matched = true;
            }
        }
        return matched;
    }

    private static Func<byte[], bool> RangeMatcher(HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, RangeBoundExprs> bounds)
    {
        var evaluated = new List<(int Ordinal, bool HasLower, SqlValue Lower, bool LowerInclusive, bool HasUpper, SqlValue Upper, bool UpperInclusive)>();
        foreach (var (ordinal, bound) in bounds)
        {
            if (EvaluateRangeBounds(bound, table.StoredColumns[ordinal].Type, batch, outerResolver,
                out _, out var hasLower, out var lower, out var hasUpper, out var upper) == BoundEval.Value)
            {
                evaluated.Add((ordinal, hasLower, lower, bound.LowerInclusive, hasUpper, upper, bound.UpperInclusive));
            }
        }
        return image => evaluated.TrueForAll(bound =>
        {
            var stored = RowDecoder.DecodeColumn(table.StoredColumns, image, bound.Ordinal, table.Heap);
            return !stored.IsNull
                && !(bound.HasLower && ProbeCompare(stored, bound.Lower) is var low && (low < 0 || (low == 0 && !bound.LowerInclusive)))
                && !(bound.HasUpper && ProbeCompare(stored, bound.Upper) is var high && (high > 0 || (high == 0 && !bound.UpperInclusive)));
        });
    }

    // Another session's uncommitted deletes and rewrites on the table, as
    // (pre-image, row lock) pairs, or null when there are none. A rewrite
    // counts too: one moving a row's key away leaves the old key under the
    // writer's lock as a delete does, and a rolling-back delete has restored
    // its row before the entry retires — counting only tombstoned slots let a
    // seek read the key absent between the two and wait for nothing.
    // Given the keys sought, it may leave out those that had none of them.
    private static List<(byte[] Image, LockResource Lock)>? OtherSessionsDeletedRows(HeapTable table, BatchContext batch, SoughtKeys? sought)
    {
        if (!table.HoldsSupersededRows)
            return null;
        List<(byte[] Image, LockResource Lock)>? deleted = null;
        foreach (var (_, superseded) in table.SupersededRows(batch.Connection.LockOwner, sought))
        {
            foreach (var image in superseded)
                (deleted ??= []).Add((image, superseded.Lock));
        }
        return deleted;
    }

    /// <summary>
    /// The keys among which are all a seek by <paramref name="equalities"/>, or
    /// where there are none by <paramref name="bounds"/>, looks for: those of
    /// the columns equated with one value each, else of one equated with
    /// several, else of one bounded; null where no column's values are sure to
    /// be all it matches.
    /// </summary>
    private static SoughtKeys? SoughtBy(
        FromSource source, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, Expression[]>? equalities, Dictionary<int, RangeBoundExprs>? bounds)
    {
        if (equalities is { Count: not 0 })
        {
            List<(int Ordinal, SqlType Common, SqlValue Value)>? single = null;
            (int Ordinal, SqlType Common, SqlValue[] Values)? several = null;
            foreach (var (ordinal, valueSides) in equalities)
            {
                if (EvaluateProbeComponent(source, ordinal, valueSides, batch, outerResolver, out var complete) is not var (common, probes) || !complete)
                    continue;
                if (probes.Length == 1)
                    (single ??= []).Add((ordinal, common, probes[0]));
                else
                    several ??= (ordinal, common, probes);
            }
            if (single is not null)
            {
                single.Sort(static (x, y) => x.Ordinal.CompareTo(y.Ordinal));
                return new([.. single.Select(static column => column.Ordinal)], [.. single.Select(static column => column.Common)],
                    new SqlValueKey([.. single.Select(static column => column.Value)]));
            }
            return several is var (at, type, values) ? new([at], [type], Array.ConvertAll(values, static value => new SqlValueKey([value]))) : null;
        }
        foreach (var (ordinal, bound) in bounds ?? [])
        {
            if (EvaluateRangeBounds(bound, source.StoredSchema[ordinal].Type, batch, outerResolver, out var common, out var hasLower, out var lower, out var hasUpper, out var upper) == BoundEval.Value
                && (hasLower || hasUpper))
            {
                return new([ordinal], [common], hasLower ? new SqlValueKey([lower]) : null, bound.LowerInclusive, hasUpper ? new SqlValueKey([upper]) : null, bound.UpperInclusive);
            }
        }
        return null;
    }

    // Orders a stored value against a probe, both brought to the type the
    // comparison promotes them to — a probe arrives as written, so an
    // nvarchar(5) literal meets an nvarchar(8) column — and a pair that
    // doesn't compare cleanly reads as equal, so the wait errs toward waiting.
    private static int ProbeCompare(SqlValue stored, SqlValue probe)
    {
        try
        {
            if (stored.Type == probe.Type)
                return stored.CompareTo(probe);
            var common = SqlType.PromoteToCompare(stored.Type, probe.Type);
            return stored.CoerceTo(common).CompareTo(probe.CoerceTo(common));
        }
        catch (Exception e) when (e is SimulatedSqlException or InvalidOperationException or InvalidCastException or NotSupportedException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Row count below which the range seek's span gate (see
    /// <see cref="RangeSpanGateDivisor"/>) never engages. Under it the candidate
    /// list is small however wide the interval, so the seek's random-address
    /// materialization can't lose to the sequential scan by enough to matter, and
    /// leaving the gate off keeps the access path predictable for the small
    /// tables a seek is easiest to reason about.
    /// </summary>
    private const int RangeSpanGateMinRows = 1024;

    /// <summary>
    /// The reciprocal of the share of a table's rows a range may select before
    /// the seek stops paying for itself — 4, so an interval selecting more than a
    /// quarter of the rows falls back to the scan. A range seek trades a
    /// sequential page walk for a per-address <c>ReadSlotBytes</c> plus an
    /// ordered-view walk whose per-key comparer calls the scan doesn't pay; at a
    /// wide span those costs dominate (measured 3× SLOWER than the scan for a
    /// 99%-selecting <c>&gt;</c> on a 231k-row table, and 16 MB more allocated).
    /// The bounds are searched first and the span compared afterwards, so the
    /// cache is already built when the gate declines — which is fine: the build
    /// is shared with every other seek against that column and is what makes the
    /// <em>next</em> narrow range on it free.
    /// </summary>
    private const int RangeSpanGateDivisor = 4;

    /// <summary>
    /// The share of a table's rows, as a fraction of <see cref="EqualitySpanGateDenominator"/>,
    /// past which an equality seek's bucket stops paying for itself and the
    /// read scans instead — three quarters. The addresses of one key come back
    /// ascending, where a range's go by its keys, so
    /// the seek holds level with the sequential scan far longer than a range
    /// does: over 200k rows, a bucket of 50–70% of the table read as fast
    /// seeked as scanned, and one of 80% / 90% / 100% 6–13% / 13–17% / 16–24%
    /// faster scanned (measured 2026-10-11, the crossover the same over a heap
    /// and a clustered table). The floor is the range gate's,
    /// <see cref="RangeSpanGateMinRows"/>.
    /// </summary>
    private const int EqualitySpanGateNumerator = 3;

    /// <summary>
    /// The most rows a seek finds without the other indexes its equalities
    /// lead being asked whether they leave fewer.
    /// </summary>
    private const int WeighedBucketRows = 64;

    /// <summary>The share of the table, one in so many rows, up to which likewise.</summary>
    private const int WeighedBucketFraction = 256;

    /// <summary>See <see cref="EqualitySpanGateNumerator"/>.</summary>
    private const int EqualitySpanGateDenominator = 4;

    // The index over the same columns as `key` that a hint names, which may run
    // the other way, or `key` itself.
    private static int[] HintedTwin(FromSource source, HeapTable table, int[] key, BatchContext batch) =>
        NamesIndex(source, out var hints) && HintedIndex(table, hints, source.ReadColumns, batch) is { } index && index.Key.AsSpan().SequenceEqual(key) ? index.Key : key;

    // Whether a hint has real scan the table: FORCESCAN alone, or INDEX(0).
    private static bool ScansByHint(FromSource source) =>
        (source.ForcedAccessPath ?? source.OptionHints ?? source.WrittenHints) is { ForceSeek: false } hints
        && (hints.IndexArguments is not { Count: > 0 } ? hints.ForceScan : hints.IndexArguments is [{ Name: null, Id: 0 }]);

    // Whether a hint has real seek by an index leading on the column.
    private static bool SeeksByHint(FromSource source, HeapTable table, int ordinal, BatchContext batch) =>
        source.ForcedAccessPath is { ForceSeek: true }
        || (NamesIndex(source, out var hints) && HintedIndex(table, hints, source.ReadColumns, batch) is { } index && index.Key[0] == ordinal);

    // Whether a scan of the table in place of a seek would show in more than
    // its speed: the read holds locks on what it reads, or may have to wait on
    // a row another session is writing.
    private static bool ScanShowsInLocks(HeapTable table, DataLockPlan plan) =>
        !plan.NoLockReader && (plan is not { RowMode: null, SerializableRangeMode: null, Pages: null, RowTxScoped: false } || BatchContext.HasWriters(table));

    // Address-only core of the single-column leading range seek, shared by the
    // query path (TrySeekByRange) and the mutation path. Returns true with the
    // in-range (page, slot) candidates (possibly empty — a NULL bound seeks to
    // nothing), or false when no range bound lands on a leading key column or
    // the interval spans too much of the table to be worth seeking. With
    // judgeCover, a query's seek reads the order of an index covering what it
    // reads, or the scan's when none does (CoveringRangeKey); without judgeSpan,
    // for a read already begun, no interval is too wide. Nor is one of the
    // clustered key, a covering index or one a hint names, where scanLocks says
    // that a scan would lock rows, or wait on some another session is writing:
    // real's plan seeks those however wide the range, and never meets a row
    // outside it (probed 2026-12-26 against SQL Server 2025).
    private static bool TryComputeRangeCandidates(
        FromSource source,
        HeapTable table,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        Dictionary<int, RangeBoundExprs> bounds,
        out List<(int Page, int Slot)> candidates,
        out ClusteredScan.SeekOrder order,
        bool judgeCover = false,
        bool judgeSpan = true,
        bool scanLocks = false)
    {
        candidates = [];
        order = default;

        if (bounds.Count == 0 || FindRangeLeadingKey(table, bounds, out var clustered) is not { } key)
            return false;
        var ordinal = key[0];
        var asScanned = false;
        if (judgeCover && !clustered)
        {
            if (CoveringRangeKey(table, ordinal, source.ReadColumns) is { } covering)
                key = covering;
            else
                asScanned = true;
        }

        if (!clustered && !asScanned)
            key = HintedTwin(source, table, key, batch);

        var bound = bounds[ordinal];
        switch (EvaluateRangeBounds(bound, source.StoredSchema[ordinal].Type, batch, outerResolver,
            out var common, out var hasLower, out var lowerValue, out var hasUpper, out var upperValue))
        {
            case BoundEval.Decline: return false;
            case BoundEval.Null: return true;
        }

        var rowCount = table.Heap.RowCount;
        var cache = HeapSeekCache.For(table.Heap);
        var keys = !asScanned && ClusteredScan.TurnsByRuns(table, key, pinned: 0) ? new List<SqlValueKey>() : null;
        var found = cache.RangeScan(
            table.Heap, source.StoredSchema, source.LobStore, ordinal, common,
            hasLower, lowerValue, bound.LowerInclusive, hasUpper, upperValue, bound.UpperInclusive,
            judgeSpan && rowCount >= RangeSpanGateMinRows && !(scanLocks && (clustered || (judgeCover && !asScanned) || SeeksByHint(source, table, ordinal, batch))) ? rowCount / RangeSpanGateDivisor : int.MaxValue,
            asScanned || Array.IndexOf(key, -1) >= 0 ? null : key,
            keys);

        if (found is null)
        {
            IndexSeekDiagnostics.Sink?.Add($"RangeSpanTooWide({table.Name})");
            return false;
        }

        var sorted = false;
        var unplaced = asScanned ? ClusteredScan.OrderAsScanned(table, found)
            : clustered ? 0
            : ClusteredScan.OrderSeekCandidates(table, key, found, out sorted);
        candidates = found;
        order = new(asScanned ? [] : key, thenClustered: asScanned || !clustered, unplaced);
        if (!asScanned && !SqlType.KeepsKeyOrder(source.StoredSchema[ordinal].Type, common))
            order = new(key, thenClustered: !clustered, ClusteredScan.Sort(table, order, found));
        else if (!asScanned)
            order = ClusteredScan.TurnDescending(table, key, thenClustered: !clustered, pinned: 0, order, found, keys, sorted);
        return true;
    }

    /// <summary>
    /// The key of the first nonclustered index or key leading on
    /// <paramref name="ordinal"/> whose leaf carries every column
    /// <paramref name="read"/> names (null: every column) — its key and
    /// <c>INCLUDE</c> columns and the clustered key it locates rows by — which
    /// real's plan seeks alone and so reads in its order; null when none does.
    /// Real's plan then scans the table rather than look each row up, unless it
    /// expects very few: a <c>LIKE</c> prefix, a comparison range or an
    /// <c>IN</c> list over Northwind's <c>Orders.CustomerID</c> read in
    /// <c>OrderID</c> order from 13 matching rows up and in the index's from 4
    /// down, and every one of them over a one-page table in the scan's (probed
    /// 2026-10-25 against SQL Server 2025).
    /// </summary>
    private static int[]? CoveringRangeKey(HeapTable table, int ordinal, bool[]? read)
    {
        int[] locator = [];
        foreach (var constraint in table.KeyConstraints)
        {
            if (constraint.IsClustered)
                locator = constraint.FullOrdinals;
        }
        foreach (var index in table.Indexes)
        {
            if (index.IsClustered)
                locator = index.KeyFullOrdinals;
        }
        foreach (var constraint in table.KeyConstraints)
        {
            if (constraint is { IsClustered: false, IsDisabled: false, StorageOrdinals: [var lead, ..] } && lead == ordinal
                && LeafCovers(table, constraint.FullOrdinals, [], locator, read))
            {
                return constraint.StorageOrdinals;
            }
        }
        foreach (var index in table.Indexes)
        {
            if (index is { IsClustered: false, IsDisabled: false, Filter: null, IsColumnstore: false, KeyStorageOrdinals: [var lead, ..] } && lead == ordinal
                && LeafCovers(table, index.KeyFullOrdinals, index.IncludedColumnOrdinals, locator, read))
            {
                return index.KeyStorageOrdinals;
            }
        }
        return null;
    }

    // Whether a conjunct confines the column to a range or to its values, which a seek would.
    private static bool BoundsColumn(FromSource source, BooleanExpression conjunct, int ordinal)
    {
        var bounds = false;
        conjunct.VisitOperandExpressions(operand => bounds |= TryIdentifyIndexableColumn(source, operand, out var column) && column == ordinal);
        return bounds;
    }

    private static bool LeafCovers(HeapTable table, int[] key, int[] included, int[] locator, bool[]? read)
    {
        for (var c = 0; c < table.Columns.Length; c++)
        {
            if ((read is null || (c < read.Length && read[c]))
                && Array.IndexOf(key, c) < 0 && Array.IndexOf(included, c) < 0 && Array.IndexOf(locator, c) < 0)
            {
                return false;
            }
        }
        return true;
    }

    // Collects, per indexable column of THIS source, the stable-value range
    // bounds among the top-level conjuncts (`col > v` / `col <= v` / `col
    // BETWEEN lo AND hi`, either operand order). First writer wins per side; a
    // redundant looser bound stays a residual filter. `probeTable` and
    // `probeBatch` take an uncorrelated subquery's value too, as for an equality.
    private static Dictionary<int, RangeBoundExprs> CollectRangeBounds(
        FromSource source, List<BooleanExpression> conjuncts, bool allowCorrelatedColumnValue, FromSource[]? planSources = null,
        HeapTable? probeTable = null, BatchContext? probeBatch = null, Func<MultiPartName, SqlValue>? outerResolver = null)
    {
        bool Bounds(int ordinal, Expression value) =>
            IsStableValueSide(value, source, allowCorrelatedColumnValue, planSources)
            || (probeTable is not null && probeBatch is not null
                && IsSubqueryValue(source, ordinal, value, probeTable, probeBatch, outerResolver, allowCorrelatedColumnValue, planSources));

        var bounds = new Dictionary<int, RangeBoundExprs>();
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetRangeOperands(out var left, out var op, out var right))
            {
                if (TryIdentifyIndexableColumn(source, left, out var leftOrd) && Bounds(leftOrd, right))
                    RecordBound(bounds, leftOrd, op, right);
                else if (TryIdentifyIndexableColumn(source, right, out var rightOrd) && Bounds(rightOrd, left))
                    RecordBound(bounds, rightOrd, FlipComparison(op), left);
                else if (TryIdentifyDatedColumn(source, left, out leftOrd) && Bounds(leftOrd, right))
                    RecordDayBound(bounds, leftOrd, op, right);
                else if (TryIdentifyDatedColumn(source, right, out rightOrd) && Bounds(rightOrd, left))
                    RecordDayBound(bounds, rightOrd, FlipComparison(op), left);
                continue;
            }

            if (conjunct.TryGetEqualityOperands(out left, out right))
            {
                var dated = TryIdentifyDatedColumn(source, left, out var ordinal) && Bounds(ordinal, right) ? right
                    : TryIdentifyDatedColumn(source, right, out ordinal) && Bounds(ordinal, left) ? left
                    : null;
                if (dated is not null)
                {
                    RecordDayBound(bounds, ordinal, RangeComparison.GreaterOrEqual, dated);
                    RecordDayBound(bounds, ordinal, RangeComparison.LessOrEqual, dated);
                }
                continue;
            }

            if (conjunct.TryGetBetweenOperands(out var value, out var lower, out var upper)
                && TryIdentifyDatedColumn(source, value, out var betweenDays)
                && Bounds(betweenDays, lower)
                && Bounds(betweenDays, upper))
            {
                RecordDayBound(bounds, betweenDays, RangeComparison.GreaterOrEqual, lower);
                RecordDayBound(bounds, betweenDays, RangeComparison.LessOrEqual, upper);
                continue;
            }

            if (conjunct.TryGetBetweenOperands(out value, out lower, out upper)
                && TryIdentifyIndexableColumn(source, value, out var betweenOrd)
                && Bounds(betweenOrd, lower)
                && Bounds(betweenOrd, upper))
            {
                RecordBound(bounds, betweenOrd, RangeComparison.GreaterOrEqual, lower);
                RecordBound(bounds, betweenOrd, RangeComparison.LessOrEqual, upper);
            }
        }

        return bounds;
    }

    // Whether `candidate` is an indexable column's date, `CAST(d AS date)` or
    // `CONVERT(date, d)`, over a type whose times lie in the order of their
    // dates: real seeks such a comparison as the range of times it admits
    // (probed 2026-12-29 against SQL Server 2025), but not over a
    // datetimeoffset, whose dates are each its own zone's.
    private static bool TryIdentifyDatedColumn(FromSource source, Expression candidate, out int storageOrdinal)
    {
        storageOrdinal = -1;
        return candidate is { ConversionTarget: DateSqlType, PureConversionOperand: { } converted }
            && TryIdentifyIndexableColumn(source, converted, out storageOrdinal)
            && source.StoredSchema[storageOrdinal].Type is DateTime2SqlType or DateTimeSqlType or SmallDateTimeSqlType;
    }

    // Records the times whose date compares so with `value`, a value past
    // midnight taking in the whole of its day: the bounds may let in more than
    // the comparison, which stays in the WHERE.
    private static void RecordDayBound(Dictionary<int, RangeBoundExprs> bounds, int ordinal, RangeComparison op, Expression value)
    {
        if (op is RangeComparison.Greater or RangeComparison.GreaterOrEqual)
            RecordBound(bounds, ordinal, RangeComparison.GreaterOrEqual, new DayStart(value, op == RangeComparison.Greater ? 1 : 0));
        else
            RecordBound(bounds, ordinal, RangeComparison.Less, new DayStart(value, 1));
    }

    // Evaluates a column's collected range bound(s) against the column type,
    // unifying their promoted type with the column's and coercing both to it, or
    // leaving out the upper where one type would change what a comparison says.
    // Decline → no usable range (promotion / collation failure — fall back);
    // Null → a NULL bound makes every comparison UNKNOWN, so the range matches
    // nothing (a valid empty seek); Value → the present bound value(s) are
    // coerced to <paramref name="common"/> and usable.
    private static BoundEval EvaluateRangeBounds(
        RangeBoundExprs bound, SqlType columnType, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver,
        out SqlType common, out bool hasLower, out SqlValue lowerValue, out bool hasUpper, out SqlValue upperValue) =>
        bound.LikePattern is { } pattern
            ? EvaluateLikeBounds(pattern, bound.LikeEscape, columnType, batch, outerResolver, out common, out hasLower, out lowerValue, out hasUpper, out upperValue)
            : EvaluateComparedBounds(bound, columnType, batch, outerResolver, out common, out hasLower, out lowerValue, out hasUpper, out upperValue);

    // EvaluateRangeBounds of the bounds that comparisons place, whether or not
    // a LIKE places others.
    private static BoundEval EvaluateComparedBounds(
        RangeBoundExprs bound, SqlType columnType, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver,
        out SqlType common, out bool hasLower, out SqlValue lowerValue, out bool hasUpper, out SqlValue upperValue)
    {
        common = columnType;
        hasLower = bound.Lower is not null;
        hasUpper = bound.Upper is not null;
        lowerValue = default;
        upperValue = default;

        SqlType? unified = null;
        if (bound.Lower is { } lowerExpr)
        {
            switch (EvaluateBound(lowerExpr, columnType, batch, outerResolver, out lowerValue, out var lowerCommon, LowerRounding(bound.LowerInclusive)))
            {
                case BoundEval.Decline: return BoundEval.Decline;
                case BoundEval.Null: return BoundEval.Null;
                default: unified = lowerCommon; break;
            }
        }
        if (bound.Upper is { } upperExpr)
        {
            switch (EvaluateBound(upperExpr, columnType, batch, outerResolver, out upperValue, out var upperCommon, UpperRounding(bound.UpperInclusive)))
            {
                case BoundEval.Decline: return BoundEval.Decline;
                case BoundEval.Null: return BoundEval.Null;
            }
            // One type reads both bounds where it keeps what either comparison
            // reads. A bigint column's comparison to a float doesn't tell all of
            // its values apart, which one to another bigint does, and a binary
            // one's int isn't its money, so the range is then open above and the
            // WHERE has the upper bound to itself.
            var both = unified is null ? upperCommon : SqlType.Promote(unified, upperCommon);
            if (unified is null || ReadsAlike(unified, upperCommon)
                || (SqlType.KeepsKeyOrder(columnType, unified) && SqlType.KeepsKeyOrder(columnType, upperCommon)
                    && SqlType.KeepsKeyOrder(unified, both) && SqlType.KeepsKeyOrder(upperCommon, both)))
            {
                unified = both;
            }
            else
            {
                hasUpper = false;
            }
        }

        if (unified is null)
            return BoundEval.Decline;

        common = unified;
        if (hasLower)
            lowerValue = lowerValue.CoerceTo(common);
        if (hasUpper)
            upperValue = upperValue.CoerceTo(common);
        return BoundEval.Value;
    }

    // The range a LIKE's literal prefix confines its matches to
    // (LikePrefixRange), read under the column's own collation. A pattern
    // matched under another (an explicit COLLATE), one offering no letter or
    // digit to seek on, one compared as Unicode over a varchar column whose
    // index is in a SQL sort order (which real scans too, probed 2026-12-31
    // against SQL Server 2025), and a pattern or escape the LIKE would raise on
    // all decline to the scan, which matches or raises as the LIKE does; a NULL
    // pattern matches nothing.
    private static BoundEval EvaluateLikeBounds(
        Expression patternExpr, Expression? escapeExpr, SqlType columnType, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver,
        out SqlType common, out bool hasLower, out SqlValue lowerValue, out bool hasUpper, out SqlValue upperValue)
    {
        common = columnType;
        hasLower = hasUpper = false;
        lowerValue = upperValue = default;
        if (columnType.Category != SqlTypeCategory.String || columnType.IsLob || columnType.Collation is not { SortsAsciiPrefixesTogether: true } collation)
            return BoundEval.Decline;
        SqlValue pattern, escape;
        try
        {
            var runtime = new RuntimeContext(name => outerResolver is { } resolve ? resolve(name) : SqlValue.Null(SqlType.Int32), batch);
            pattern = patternExpr.Run(runtime);
            escape = escapeExpr?.Run(runtime) ?? SqlValue.Null(SqlType.Varchar);
        }
        catch (SimulatedSqlException error) when (error.MayBeAskedAgain)
        {
            return BoundEval.Decline;
        }
        if (pattern.IsNull)
            return BoundEval.Null;
        if (pattern.Type.Category != SqlTypeCategory.String
            || Collation.Resolve(columnType, pattern.Type) is not { } resolved || !ReferenceEquals(resolved.Collation, collation)
            || (SqlType.IsNationalStringCategory(pattern.Type) && !ReferenceEquals(collation.ForUnicodeStorage(), collation))
            || (!escape.IsNull && (escape.Type.Category != SqlTypeCategory.String || escape.AsString.Length != 1))
            || !LikePrefixRange.TryGet(pattern.AsString, escape.IsNull ? null : escape.AsString[0], collation.SortsPrintableAsciiPrefixesTogether, out var lower, out var upper))
        {
            return BoundEval.Decline;
        }
        // Bounds in the column's own type read the ordered view every other
        // seek of the column shares. A prefix longer than the column holds
        // nothing the pattern can match, however its bounds convert.
        try
        {
            lowerValue = SqlValue.FromNVarchar(lower).CoerceTo(columnType);
            if (upper is not null)
                upperValue = SqlValue.FromNVarchar(upper).CoerceTo(columnType);
        }
        catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
        {
            return BoundEval.Decline;
        }
        hasLower = true;
        hasUpper = upper is not null;
        return BoundEval.Value;
    }

    // Per indexable string column of THIS source, the first LIKE conjunct over
    // it whose pattern and escape are stable, as a bound LikePrefixRange
    // settles from their values per execution. NOT LIKE bounds nothing.
    private static Dictionary<int, RangeBoundExprs> CollectLikeBounds(FromSource source, List<BooleanExpression> conjuncts, FromSource[]? planSources)
    {
        var bounds = new Dictionary<int, RangeBoundExprs>();
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetLikeOperands(out var subject, out var pattern, out var escape, out var negated) && !negated
                && TryIdentifyIndexableColumn(source, subject, out var ordinal) && !bounds.ContainsKey(ordinal)
                && IsStableValueSide(pattern, source, allowCorrelatedColumnValue: true, planSources)
                && (escape is null || IsStableValueSide(escape, source, allowCorrelatedColumnValue: true, planSources)))
            {
                bounds[ordinal] = new RangeBoundExprs { LikePattern = pattern, LikeEscape = escape, LowerInclusive = true };
            }
        }
        return bounds;
    }

    // Records one bound for a column, first-writer-wins per side.
    private static void RecordBound(Dictionary<int, RangeBoundExprs> bounds, int ordinal, RangeComparison op, Expression valueSide)
    {
        if (!bounds.TryGetValue(ordinal, out var bound))
            bounds[ordinal] = bound = new RangeBoundExprs();
        RecordBound(bound, op, valueSide);
    }

    private static void RecordBound(RangeBoundExprs bound, RangeComparison op, Expression valueSide)
    {
        switch (op)
        {
            case RangeComparison.Greater when bound.Lower is null:
                (bound.Lower, bound.LowerInclusive) = (valueSide, false);
                break;
            case RangeComparison.GreaterOrEqual when bound.Lower is null:
                (bound.Lower, bound.LowerInclusive) = (valueSide, true);
                break;
            case RangeComparison.Less when bound.Upper is null:
                (bound.Upper, bound.UpperInclusive) = (valueSide, false);
                break;
            case RangeComparison.LessOrEqual when bound.Upper is null:
                (bound.Upper, bound.UpperInclusive) = (valueSide, true);
                break;
        }
    }

    // Normalizes a range conjunct to (column ordinal, operator, value): the column
    // may be on either side (the operator flips when it's on the right). Returns
    // false when neither side is an indexable column of this source with a stable
    // value on the other.
    private static bool TryNormalizeRangeBound(
        FromSource source, Expression left, RangeComparison op, Expression right,
        out int ordinal, out RangeComparison normalizedOp, out Expression value)
    {
        if (TryIdentifyIndexableColumn(source, left, out ordinal) && IsStableValueSide(right, source))
        {
            (normalizedOp, value) = (op, right);
            return true;
        }
        if (TryIdentifyIndexableColumn(source, right, out ordinal) && IsStableValueSide(left, source))
        {
            (normalizedOp, value) = (FlipComparison(op), left);
            return true;
        }
        (normalizedOp, value) = (op, left);
        return false;
    }

    // Flips a comparison whose column is on the right (`v < col` ≡ `col > v`).
    private static RangeComparison FlipComparison(RangeComparison op) => op switch
    {
        RangeComparison.Greater => RangeComparison.Less,
        RangeComparison.GreaterOrEqual => RangeComparison.LessOrEqual,
        RangeComparison.Less => RangeComparison.Greater,
        _ => RangeComparison.GreaterOrEqual,
    };

    // The storage ordinals of the first key / index whose lead column carries
    // a bound, and whether it is the clustered one — the whole key, for the
    // order the seek lists its rows in — or null if none does. Keys (PK /
    // UNIQUE) are preferred over CREATE INDEX entries, matching the equality
    // path's order.
    private static int[]? FindRangeLeadingKey(HeapTable table, Dictionary<int, RangeBoundExprs> bounds, out bool clustered)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (key.StorageOrdinals.Length > 0 && bounds.ContainsKey(key.StorageOrdinals[0]))
            {
                clustered = key.IsClustered;
                return key.StorageOrdinals;
            }
        }
        foreach (var index in table.Indexes)
        {
            if (index.KeyColumns.Length > 0 && bounds.ContainsKey(index.KeyColumns[0].StorageOrdinal))
            {
                clustered = index.IsClustered;
                return index.KeyStorageOrdinals;
            }
        }
        clustered = false;
        return null;
    }

    private enum BoundEval
    {
        Decline,
        Null,
        Value,
    }

    /// <summary>
    /// Where a bound the comparison reads at a <c>datetime</c>'s exact value
    /// lands among the column's own values (<see cref="ExactDateTimeBound"/>):
    /// an equality's on the one value equal to it, a range bound's on the
    /// nearest value its comparison keeps; a site with neither declines.
    /// </summary>
    private enum ExactRounding
    {
        Decline,
        Equal,
        Down,
        Up,
    }

    private static ExactRounding LowerRounding(bool inclusive) => inclusive ? ExactRounding.Up : ExactRounding.Down;

    private static ExactRounding UpperRounding(bool inclusive) => inclusive ? ExactRounding.Down : ExactRounding.Up;

    // Evaluates a bound expression and promotes it against the column type.
    // Decline → fall back to the scan (collation / promotion failure, a
    // SimulatedSqlException while evaluating, or a datetime the comparison
    // reads at its exact value where `rounding` places no bound). Null → the
    // bound is NULL, so the range matches nothing. Value → `value` (coerced to
    // `common`) is usable.
    private static BoundEval EvaluateBound(
        Expression expr, SqlType columnType, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, out SqlValue value, out SqlType common,
        ExactRounding rounding = ExactRounding.Decline)
    {
        value = default;
        common = columnType;
        SqlValue evaluated;
        try
        {
            evaluated = expr.Run(new RuntimeContext(
                name => outerResolver is { } resolve ? resolve(name) : SqlValue.Null(SqlType.Int32),
                batch));
        }
        catch (SimulatedSqlException error) when (error.MayBeAskedAgain)
        {
            return BoundEval.Decline;
        }

        if (evaluated.IsNull)
            return BoundEval.Null;
        if (ComparesAsVariant(columnType, evaluated.Type))
            return BoundEval.Decline;

        if (SqlType.OutgrowDecimal(columnType, evaluated.Type))
            return BoundEval.Decline;
        if (BooleanExpression.ComparesAtExactDateTime(columnType, evaluated.Type))
            return rounding == ExactRounding.Decline ? BoundEval.Decline : ExactDateTimeBound(evaluated, columnType, rounding, out value);

        if (columnType.Category == SqlTypeCategory.String
            && evaluated.Type.Category == SqlTypeCategory.String
            && Collation.Resolve(columnType, evaluated.Type) is null)
        {
            return BoundEval.Decline;
        }

        try
        {
            common = BooleanExpression.ComparisonTypeOfSeek(columnType, evaluated.Type, expr);
            value = evaluated.CoerceTo(common);
        }
        catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
        {
            return BoundEval.Decline;
        }

        return BoundEval.Value;
    }

    /// <summary>
    /// A bound read at a <c>datetime</c>'s exact value
    /// (<see cref="BooleanExpression.ComparesAtExactDateTime"/>), placed on the
    /// column's own values in its own type: <c>col &gt;= X</c> holds exactly
    /// where <c>col</c> reaches the first column value at or above <c>X</c>,
    /// <c>col &gt; X</c> where it passes the last at or below it, and the upper
    /// bounds alike, so the seek reads exactly the rows the comparison keeps,
    /// and an equality with no column value at <c>X</c> keeps none. A bound
    /// past the column type's range declines.
    /// </summary>
    private static BoundEval ExactDateTimeBound(SqlValue bound, SqlType columnType, ExactRounding rounding, out SqlValue value)
    {
        value = default;
        // Thirds of a tick, which divide a datetime's 1/300 second and every
        // datetime2 / datetimeoffset precision alike; a day is a whole number
        // of either.
        var instant = BooleanExpression.ThirdTicks(bound);
        Int128 step = columnType switch
        {
            DateTimeSqlType => 100_000,
            DateTime2SqlType dateTime2 => dateTime2.ticksPerUnit * 3,
            _ => ((DateTimeOffsetSqlType)columnType).ticksPerUnit * 3,
        };
        var below = instant - (instant % step);
        Int128 onColumn;
        if (below == instant)
            onColumn = instant;
        else if (rounding == ExactRounding.Equal)
            return BoundEval.Null;
        else
            onColumn = rounding == ExactRounding.Down ? below : below + step;
        if (columnType is DateTimeSqlType)
        {
            var perDay = (Int128)TimeSpan.TicksPerDay * 3;
            var dayCount = (long)(onColumn / perDay) - (DateTimeSqlType.BaseDate.Ticks / TimeSpan.TicksPerDay);
            if (dayCount is < DateTimeSqlType.MinDayCount or > DateTimeSqlType.MaxDayCount)
                return BoundEval.Decline;
            value = SqlValue.FromDateTime(DateTimeSqlType.FromParts((int)dayCount, (long)(onColumn % perDay / 100_000)));
            return BoundEval.Value;
        }
        if (onColumn / 3 > DateTime.MaxValue.Ticks)
            return BoundEval.Decline;
        var ticks = (long)(onColumn / 3);
        value = columnType is DateTime2SqlType
            ? SqlValue.FromDateTime2(columnType, new DateTime(ticks))
            : SqlValue.FromDateTimeOffset(columnType, new DateTimeOffset(ticks, TimeSpan.Zero));
        return BoundEval.Value;
    }

    /// <summary>
    /// Eliminates the ORDER BY sort when the requested order matches the key order
    /// of some index / key — streaming the source in key order instead of
    /// buffering and sorting. Covers three shapes, all reusing the same
    /// incrementally-maintained ordered view:
    /// <list type="bullet">
    /// <item>a single NOT NULL leading key column (<c>ORDER BY id</c>), optionally
    /// range-narrowed on that same column (<c>… WHERE id &gt; 100 ORDER BY id</c>);</item>
    /// <item>a multi-column leading prefix (<c>ORDER BY a, b</c> against a key on
    /// <c>(a, b, …)</c>), every order column NOT NULL;</item>
    /// <item>an equality prefix continued by the order columns (<c>WHERE a = @x
    /// ORDER BY b</c> against <c>(a, b)</c>) — the seek positions on <c>a = @x</c>
    /// and the trailing key columns emerge already ordered, so the sort vanishes
    /// and the scan touches only the matching group; a folded range on the first
    /// order column narrows it further (<c>WHERE a = @x AND b &gt; 5 ORDER BY b</c>).</item>
    /// </list>
    /// <para>
    /// All order directions must agree (all ASC → forward, all DESC → reversed) —
    /// a mixed-direction sort declines, since the value-ordered view can't serve
    /// it. Also declines for an ordinal / expression sort key, a nullable order
    /// column (its NULL-key rows aren't in the view), DISTINCT, a SNAPSHOT / RCSI
    /// read (the version-chain sweep can't stay ordered), a tx-scoped row-lock
    /// plan, or a competing equality / range seek on a leading key column the
    /// chosen prefix doesn't consume (the narrower seek + a small sort wins).
    /// Every matched conjunct stays in <paramref name="excluders"/> as a residual
    /// filter, so the ordered scan can only narrow the row source — never reorder
    /// or drop a row. ORDER BY elimination is the one optimization observable if
    /// wrong, so the bar to apply it is deliberately high.
    /// </para>
    /// <para>
    /// <paramref name="skip"/> is the statement's OFFSET; when no residual WHERE
    /// stands between the scan and the page, the scan passes that many rows over
    /// unread and reports it in <paramref name="skipped"/>, leaving the caller
    /// the rest of the OFFSET to apply.
    /// </para>
    /// <para>
    /// <paramref name="tiebreak"/> continues the order with key columns (storage
    /// ordinals, each with its own direction) the ORDER BY doesn't name, for a
    /// caller that needs ties in that key's order; a direction differing from
    /// the ORDER BY's declines like any mixed-direction sort.
    /// </para>
    /// <para>
    /// <paramref name="skipsNullKeys"/> takes a nullable order column for a
    /// caller passing over the rows it holds NULL in, which the ordered view
    /// may leave out (<see cref="TryReadIndexEnds"/>).
    /// </para>
    /// <para>
    /// <paramref name="rowsWanted"/> is how many rows the caller goes on to
    /// read, by which real sorts a small table rather than read an index that
    /// lacks a column the query reads (<see cref="DirectionOfIndex(HeapTable, bool[], int[], List{bool}, long)"/>),
    /// and orders ties as its sort does.
    /// </para>
    /// </summary>
    private static bool TryApplyOrderedScan(
        FromSource[] sources,
        JoinSpec[] joins,
        List<OrderBySpec> orderBy,
        List<BooleanExpression> excluders,
        int skip,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        out FromSource[] orderedSources,
        out int skipped,
        (int[] Ordinals, bool[] Descending)? tiebreak = null,
        bool skipsNullKeys = false,
        long rowsWanted = 1)
    {
        orderedSources = sources;
        skipped = 0;
        if (sources.Length != 1 || joins.Length != 0 || orderBy.Count == 0)
            return false;
        var source = sources[0];
        if (source.BackingTable is not { } table || source.LateralPlan is not null)
            return false;
        if (source.HeapPlan is not { } planned)
            return false;
        var plan = batch.PlanForRead(table, planned);
        // The scan counts the rows an OFFSET skips before any reaches the
        // filter predicate, which would skip rows it hides.
        if (RowSecurity.For(batch, table) is { Filter: not null })
            return false;
        // A SNAPSHOT / RCSI read sees each row as the version store resolves
        // it. Where no row has changed under a version, but only been
        // inserted, each row's visible version is under its live key, so the
        // ordered walk reads the snapshot in order; a changed row's can carry
        // an older key, or a row the live index no longer holds, so a table
        // with one sorts.
        // Settled again once the walk's order is read, against any write
        // landing or rolling back meanwhile (see SnapshotOrderHolds).
        var snapshotXid = batch.ResolveSnapshotXidForRead(table, plan);
        var generation = Volatile.Read(ref table.Heap.MutationGeneration);
        if (snapshotXid is not null && (plan.RowTxScoped || Volatile.Read(ref table.Heap.VersionsChangedColumns) != 0))
            return false;

        // Parse ORDER BY into a column-ordinal list under one shared direction.
        // Any ordinal / expression key, LOB column, or mixed direction declines.
        var descending = orderBy[0].Descending;
        var orderOrds = new int[orderBy.Count];
        for (var i = 0; i < orderBy.Count; i++)
        {
            var spec = orderBy[i];
            if (spec.IsOrdinal || spec.Descending != descending || spec.Expr is not { } orderExpr
                || !TryIdentifyIndexableColumn(source, orderExpr, out orderOrds[i]))
            {
                return false;
            }
        }
        if (tiebreak is var (tiebreakOrdinals, tiebreakDescending))
        {
            List<int> continued = [.. orderOrds];
            for (var i = 0; i < tiebreakOrdinals.Length; i++)
            {
                if (continued.Contains(tiebreakOrdinals[i]))
                    continue;
                if (tiebreakDescending[i] != descending)
                    return false;
                continued.Add(tiebreakOrdinals[i]);
            }
            orderOrds = [.. continued];
        }

        var conjuncts = new List<BooleanExpression>();
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);

        // Columns pinned to a single stable equality value can both anchor the
        // seek prefix and drop out of the sort (they're constant within the
        // result), so strip them from the order list. The surviving order columns
        // must be NOT NULL, or the WHERE keep no row holding a NULL there — a
        // NULL-key row isn't in the ordered view, so an eliminated sort would
        // lose it.
        var pins = CollectSingleValuePins(source, conjuncts);
        // The rows holding a NULL the WHERE asks for, a queue's (TOP (10) …
        // WHERE done IS NULL ORDER BY id), are read off the index where it goes
        // on in the order.
        var nulls = plan is { SerializableRangeMode: null, Pages: null, WriteTargetAddresses: null } && conjuncts.Exists(static conjunct => conjunct.TryGetNullTest(out _, out var negated) && !negated)
            ? NullSeek.Find(source, table, conjuncts, batch, outerResolver, CollectColumnEqualities(source, conjuncts, allowCorrelatedColumnValue: true))
            : null;
        if (nulls is not null && tiebreak is null
            && nulls.GivesOrder(Array.FindAll(orderOrds, ordinal => !pins.ContainsKey(ordinal)), descending, out var backward)
            && nulls.Read(batch, plan, plan.RowTxScoped ? RowLockQualifier.For(source, conjuncts, outerResolver, where: true, conjunct => nulls.Asks(source, conjunct)) : null, backward) is { } inOrder)
        {
            IndexSeekDiagnostics.Sink?.Add($"OrderedScan({table.Name})");
            IndexSeekDiagnostics.Sink?.Add($"NullSeek({table.Name},{nulls.Sought.Length})");
            orderedSources = SeekedSource(source, inOrder, nulls.Sought, equality: true);
            return true;
        }
        var effective = new List<int>(orderOrds.Length);
        foreach (var ord in orderOrds)
        {
            if (!pins.ContainsKey(ord))
                effective.Add(ord);
        }

        if (effective.Count == 0)
            return false;
        foreach (var ord in effective)
        {
            if (source.StoredSchema[ord].Nullable && !skipsNullKeys
                && !conjuncts.Exists(conjunct => conjunct.RejectsNull((operand, _) => TryIdentifyIndexableColumn(source, operand, out var tested) && tested == ord, negate: false)))
            {
                return false;
            }
        }

        // Pick the index / key whose leading prefix is a pinned run followed by
        // exactly the effective order columns. Largest pinned run wins (narrowest
        // seek); keys before indexes.
        if (!TryFindOrderedSeekPrefix(table, pins, [.. effective], out var fullPrefix, out var pinnedLength, out var continuedByKey))
            return false;
        // A correlated read pinning no prefix would walk the whole order once
        // per outer row; its pin on an unindexed column reads a partition of
        // the scan's rows instead (TryReadCorrelatedPartition), which the sort
        // orders as the walk would — ascending, ties falling in the scan's order.
        if (pinnedLength == 0 && pins.Count != 0 && outerResolver is not null && !descending
            && plan is { RowMode: null, SerializableRangeMode: null, Pages: null, WriteTargetAddresses: null })
        {
            return false;
        }
        if (pinnedLength == 0 && rowsWanted > 1 && table.Heap.RowCount <= RunSort.MaxRows && (excluders.Count == 0 || rowsWanted == long.MaxValue)
            && plan is { RowMode: null, SerializableRangeMode: null, Pages: null, WriteTargetAddresses: null }
            && !HoldsUniqueKey(table, [.. effective.FindAll(ordinal => Array.IndexOf(orderOrds, ordinal) < orderBy.Count)])
            && !conjuncts.Exists(conjunct => BoundsColumn(source, conjunct, fullPrefix[0]))
            && DirectionOfIndex(table, source.ReadColumns, [.. effective.FindAll(ordinal => Array.IndexOf(orderOrds, ordinal) < orderBy.Count)], effective.ConvertAll(_ => descending), Math.Min(rowsWanted, table.Heap.RowCount)) == 0)
        {
            return false;
        }
        // A heap's index continued by a unique key reads a cache of its own,
        // so the index's own seeks keep listing a group by row address; the
        // usage counters see the index the prefix seeks.
        var seekOrdinals = continuedByKey ? fullPrefix[..pinnedLength] : fullPrefix;

        // Scan the conjuncts: decline if a competing seek (equality / IN / range)
        // sits on a leading key column the chosen prefix doesn't consume, and fold
        // a range on the first order column into the scan bounds. Pinned columns
        // are consumed; everything else stays residual.
        var firstOrderOrdinal = fullPrefix[pinnedLength];
        // A SERIALIZABLE read in an index's order walks the keys it
        // reads, each locked as it reaches it (WalkKeyFence) — an IN list on
        // the order column too, whose keys the walk reads in order.
        var serializableWalk = SerializableWalkGroup(source, table, batch, plan, fullPrefix);
        var walkFamily = false;
        var consumed = new HashSet<int>();
        for (var i = 0; i < pinnedLength; i++)
            _ = consumed.Add(fullPrefix[i]);
        // Few of them are sought and sorted sooner than the order is walked for
        // as many rows as the query wants.
        if (nulls is not null)
        {
            var rows = table.Heap.RowCount;
            var few = (int)Math.Min(rows / 4, Math.Sqrt((double)Math.Min(rowsWanted, rows) * rows));
            if (nulls.Count(few + 1) <= few)
                return false;
        }
        var orderColumnBounds = new RangeBoundExprs();
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetEqualityOperands(out var eqLeft, out var eqRight))
            {
                if ((IsUnconsumedLeadingSeek(source, table, eqLeft, eqRight, consumed)
                    || IsUnconsumedLeadingSeek(source, table, eqRight, eqLeft, consumed))
                    && !MeetsRowsSoonerInOrder(source, table, batch, outerResolver, plan, conjuncts, conjunct, consumed, firstOrderOrdinal, rowsWanted))
                {
                    return false;
                }

                continue;
            }

            if (conjunct.TryGetEqualityFamily(out var family))
            {
                // An IN-list / OR-family on the first order column lets the
                // composite equality seek pin one column past this ordered
                // prefix (a = @x AND b IN (…) ORDER BY b → a width-2 (a, b)
                // seek), narrower than scanning the whole pinned group, so
                // prefer it. A family on a leading key column is likewise a
                // competing seek.
                if (serializableWalk is not null && IsFamilyOnColumn(source, family, firstOrderOrdinal))
                {
                    walkFamily = true;
                    continue;
                }
                if (IsFamilyOnColumn(source, family, firstOrderOrdinal) || IsLeadingKeyFamily(source, table, family))
                    return false;
                continue;
            }

            if (conjunct.TryGetRangeOperands(out var rangeLeft, out var rangeOp, out var rangeRight)
                && TryNormalizeRangeBound(source, rangeLeft, rangeOp, rangeRight, out var boundOrd, out var boundOp, out var boundValue))
            {
                if (boundOrd == firstOrderOrdinal)
                    RecordBound(orderColumnBounds, boundOp, boundValue);
                else if (!consumed.Contains(boundOrd) && IsLeadingKeyColumn(table, boundOrd))
                    return false;
                continue;
            }

            // A LIKE on the first order column narrows the walk to the range
            // its prefix confines its matches to, a SERIALIZABLE reader's key
            // walk aside.
            if (conjunct.TryGetLikeOperands(out var likeSubject, out var likePattern, out var likeEscape, out var likeNegated))
            {
                if (!likeNegated && plan.SerializableRangeMode is null && orderColumnBounds.LikePattern is null
                    && TryIdentifyIndexableColumn(source, likeSubject, out var likeOrd) && likeOrd == firstOrderOrdinal
                    && IsStableValueSide(likePattern, source) && (likeEscape is null || IsStableValueSide(likeEscape, source)))
                {
                    (orderColumnBounds.LikePattern, orderColumnBounds.LikeEscape) = (likePattern, likeEscape);
                }
                continue;
            }

            if (conjunct.TryGetBetweenOperands(out var value, out var lower, out var upper)
                && TryIdentifyIndexableColumn(source, value, out var betweenOrd))
            {
                if (betweenOrd == firstOrderOrdinal && IsStableValueSide(lower, source) && IsStableValueSide(upper, source))
                {
                    RecordBound(orderColumnBounds, RangeComparison.GreaterOrEqual, lower);
                    RecordBound(orderColumnBounds, RangeComparison.LessOrEqual, upper);
                }
                else if (betweenOrd != firstOrderOrdinal && !consumed.Contains(betweenOrd) && IsLeadingKeyColumn(table, betweenOrd))
                {
                    return false;
                }
            }
        }

        // Resolve per-column promoted types and the pinned probe values: pinned
        // columns promote against their equality value (matching the equality
        // seek), order columns use their own type, and the first order column
        // additionally promotes against a folded range bound. A NULL pinned probe
        // or range bound seeks to empty; a collation / promotion failure declines.
        var commons = new SqlType[fullPrefix.Length];
        var prefixValues = new SqlValue[pinnedLength];
        for (var i = 0; i < pinnedLength; i++)
        {
            var ord = fullPrefix[i];
            switch (EvaluateBound(pins[ord], source.StoredSchema[ord].Type, batch, outerResolver, out var pinnedValue, out var pinnedCommon, ExactRounding.Equal))
            {
                case BoundEval.Decline: return false;
                case BoundEval.Null: orderedSources = SeekedSource(source, [], seekOrdinals); return true;
                default: commons[i] = pinnedCommon; prefixValues[i] = pinnedValue; break;
            }
            // Two values of the column can both equal the probe, so it is no
            // constant for the sort to leave out.
            if (!SqlType.KeepsKeyOrder(source.StoredSchema[ord].Type, commons[i]) && Array.IndexOf(orderOrds, ord) >= 0)
                return false;
        }

        for (var i = pinnedLength; i < fullPrefix.Length; i++)
            commons[i] = source.StoredSchema[fullPrefix[i]].Type;

        var orderColumnType = commons[pinnedLength];
        bool hasLower = false, hasUpper = false, lowerInclusive = false, upperInclusive = false;
        SqlValue lowerValue = default, upperValue = default;
        if (orderColumnBounds.Lower is not null || orderColumnBounds.Upper is not null)
        {
            switch (EvaluateComparedBounds(orderColumnBounds, orderColumnType, batch, outerResolver, out var boundsCommon, out hasLower, out lowerValue, out hasUpper, out upperValue))
            {
                case BoundEval.Decline: return false;
                case BoundEval.Null: orderedSources = SeekedSource(source, [], seekOrdinals); return true;
                default: (commons[pinnedLength], lowerInclusive, upperInclusive) = (boundsCommon, orderColumnBounds.LowerInclusive, orderColumnBounds.UpperInclusive); break;
            }
        }
        if (!hasLower && !hasUpper && orderColumnBounds.LikePattern is { } likeFold)
        {
            switch (EvaluateLikeBounds(likeFold, orderColumnBounds.LikeEscape, orderColumnType, batch, outerResolver,
                out _, out var likeHasLower, out var likeLower, out var likeHasUpper, out var likeUpper))
            {
                // A pattern with no prefix to seek on leaves the walk whole.
                case BoundEval.Decline:
                    break;
                case BoundEval.Null:
                    orderedSources = SeekedSource(source, [], seekOrdinals);
                    return true;
                default:
                    (hasLower, lowerValue, lowerInclusive) = (likeHasLower, likeLower, true);
                    (hasUpper, upperValue, upperInclusive) = (likeHasUpper, likeUpper, false);
                    break;
            }
        }
        // A bound comparing the column in a type that doesn't keep its order
        // can't place the walk, which is ordered by the column itself; the
        // WHERE applies it. Where the bounds leave few rows, seeking them by
        // that type and sorting them beats walking the index for them.
        if (!SqlType.KeepsKeyOrder(orderColumnType, commons[pinnedLength]))
        {
            if (pinnedLength == 0 && (hasLower || hasUpper) && !continuedByKey
                && HeapSeekCache.For(table.Heap).RangeScan(
                    table.Heap, source.StoredSchema, source.LobStore, fullPrefix[0], commons[0],
                    hasLower, lowerValue, lowerInclusive, hasUpper, upperValue, upperInclusive,
                    table.Heap.RowCount >= RangeSpanGateMinRows ? table.Heap.RowCount / RangeSpanGateDivisor : int.MaxValue) is not null)
            {
                return false;
            }
            commons[pinnedLength] = orderColumnType;
            hasLower = hasUpper = false;
        }
        if (hasLower)
            lowerValue = lowerValue.CoerceTo(commons[pinnedLength]);
        if (hasUpper)
            upperValue = upperValue.CoerceTo(commons[pinnedLength]);

        // Build the composite bounds. A keyset cursor (a > @x OR
        // (a = @x AND b > @y) ORDER BY a, b) — only without a pinned prefix or a
        // same-column range fold, the other ways to bound the leading column —
        // contributes one exclusive lexicographic bound: the lower for an
        // ascending order, the upper for a descending one. Otherwise the
        // pinned prefix plus the optional single-column range form the bounds.
        SqlValueKey? lowerKey, upperKey;
        bool lowerKeyInclusive, upperKeyInclusive;
        // A pinned prefix, a bound or a keyset cursor makes the ordered read a
        // seek of the index; without one it scans.
        var orderedSeeks = pinnedLength > 0 || hasLower || hasUpper;
        if (pinnedLength == 0 && !hasLower && !hasUpper
            && TryMatchKeyset(conjuncts, source, fullPrefix, descending, batch, outerResolver, commons, out var cursor))
        {
            orderedSeeks = true;
            IndexSeekDiagnostics.Sink?.Add($"KeysetSeek({table.Name})");
            if (descending)
                (lowerKey, lowerKeyInclusive, upperKey, upperKeyInclusive) = (null, true, cursor, false);
            else
                (lowerKey, lowerKeyInclusive, upperKey, upperKeyInclusive) = (cursor, false, null, true);
        }
        else
        {
            lowerKey = ComposeBound(prefixValues, hasLower, lowerValue);
            lowerKeyInclusive = !hasLower || lowerInclusive;
            upperKey = ComposeBound(prefixValues, hasUpper, upperValue);
            upperKeyInclusive = !hasUpper || upperInclusive;
        }

        // A plain SERIALIZABLE read of the whole table in clustered-key order
        // is the table's own scan, which locks each key as it reaches it (see
        // BatchContext.EnsureSerializableTableLock) and reads in that order.
        if (plan is { SerializableRangeMode: not null, RowMode: null } && !descending && pinnedLength == 0 && !hasLower && !hasUpper
            && excluders.Count == 0 && ClusteredScan.OrdersAscendingBy(table, orderOrds))
        {
            IndexSeekDiagnostics.Sink?.Add($"Scan({table.Name})");
            return true;
        }
        // Any other SERIALIZABLE read in an index's order — a range, a pinned
        // prefix, an IN list, a descending scan — walks its keys.
        if (serializableWalk is { } walkedGroup)
        {
            SqlType[] walkCommons;
            List<KeyFenceInterval> walked;
            if (walkFamily)
            {
                if (ComputeKeyFence(source, table, batch, outerResolver,
                    CollectColumnEqualities(source, conjuncts, allowCorrelatedColumnValue: true, null, table, batch, outerResolver),
                    CollectRangeBounds(source, conjuncts, allowCorrelatedColumnValue: true, null, table, batch, outerResolver)) is not { } fence
                    || !ReferenceEquals(fence.Group, walkedGroup))
                {
                    return false;
                }
                (walkCommons, walked) = (fence.Commons, fence.Intervals);
            }
            else
            {
                walkCommons = (SqlType[])walkedGroup.Commons.Clone();
                Array.Copy(commons, walkCommons, commons.Length);
                walked = [new KeyFenceInterval(lowerKey, lowerKeyInclusive, upperKey, upperKeyInclusive, uniquePoint: false)];
            }
            plan.Fence!.Settled = true;
            skipped = 0;
            IndexSeekDiagnostics.Sink?.Add($"OrderedScan({table.Name})");
            orderedSources = SeekedSource(source, WalkKeyFence(table, batch, plan, walkedGroup, walkCommons, walked, descending, AnsweredBy(source, table, batch, walkedGroup)), seekOrdinals, orderedSeeks);
            return true;
        }
        var cache = continuedByKey ? HeapSeekCache.ContinuationsFor(table.Heap) : HeapSeekCache.For(table.Heap);
        if (snapshotXid is { } snapshot)
        {
            var order = cache.RowsPast(
                table.Heap, source.StoredSchema, source.LobStore, fullPrefix, commons,
                lowerKey, lowerKeyInclusive, upperKey, upperKeyInclusive, descending);
            if (!SnapshotOrderHolds(table, generation))
                return false;
            IndexSeekDiagnostics.Sink?.Add($"OrderedScan({table.Name})");
            skipped = excluders.Count == 0 ? skip : 0;
            orderedSources = SeekedSource(source, MaterializeOrderedSnapshot(table, batch, snapshot, order, skipped), seekOrdinals, orderedSeeks);
            return true;
        }

        IndexSeekDiagnostics.Sink?.Add($"OrderedScan({table.Name})");
        // The ordered scan replaces the source's own enumerable, so a
        // SERIALIZABLE reader's phantom fence has to be taken here: the
        // interval its conjuncts bound, as a seek's, or the whole table where
        // they bound none. The empty-result returns above skip it: a NULL
        // pin or bound makes the predicate UNKNOWN for every row present and
        // future, so nothing can phantom into it.
        if (plan.SerializableRangeMode is not null && orderedSeeks
            && ComputeKeyFence(source, table, batch, outerResolver,
                CollectColumnEqualities(source, conjuncts, allowCorrelatedColumnValue: true, null, table, batch, outerResolver),
                CollectRangeBounds(source, conjuncts, allowCorrelatedColumnValue: true, null, table, batch, outerResolver)) is { } interval)
        {
            SettleSerializablePhantomFence(table, plan, batch, interval);
        }
        else
        {
            batch.EnsureSerializableTableLock(table, plan);
        }
        // With no residual WHERE every row the scan yields is a result row, so
        // the OFFSET's rows can be passed over where the scan reads them, as
        // real's Top over the ordered scan does.
        skipped = excluders.Count == 0 ? skip : 0;
        // A read keeping its row locks — REPEATABLE READ, UPDLOCK, XLOCK —
        // locks each row as the ordered scan reaches it, as real's does, rather
        // than sorting a scan that locked them all first (probed 2026-10-08
        // against SQL Server 2025: a REPEATABLE READ `ORDER BY` the clustered
        // key suspended two rows in held the keys produced so far), and lets
        // go a row its WHERE rejects (RowLockQualifier).
        var qualifier = plan.RowTxScoped ? RowLockQualifier.For(source, conjuncts, outerResolver, where: true) : null;
        if (plan.RowTxScoped)
            skipped = 0;
        orderedSources = SeekedSource(source, ReadInKeyOrder(table, batch, plan, new KeyOrderScan(cache, table, source.StoredSchema, source.LobStore, fullPrefix, commons,
            lowerKey, lowerKeyInclusive, upperKey, upperKeyInclusive, descending), skipped, qualifier), seekOrdinals, orderedSeeks);
        return true;
    }

    /// <summary>
    /// The clustered key or the index a SERIALIZABLE read in the order of
    /// <paramref name="ordinals"/> walks (<see cref="WalkKeyFence"/>), or null
    /// for any other read: they lead the key, which the walk can read. Of
    /// several indexes, one that answers the query alone.
    /// </summary>
    private static KeyLockGroup? SerializableWalkGroup(FromSource source, HeapTable table, BatchContext batch, DataLockPlan plan, int[] ordinals)
    {
        if (plan.SerializableRangeMode is null || batch.ResolveSnapshotXidForRead(table, plan) is not null)
            return null;
        if (KeyLockGroup.RowGroupOf(table) is { } clustered && Leads(clustered))
            return clustered;
        KeyLockGroup? walked = null;
        foreach (var owner in EnumerateKeyOwners(table))
        {
            if (KeyLockGroup.For(table, owner) is not { } group || !Leads(group))
                continue;
            if (AnsweredBy(source, table, batch, group))
                return group;
            walked ??= group;
        }
        return walked;

        bool Leads(KeyLockGroup group) =>
            ordinals.Length <= group.Ordinals.Length && ordinals.AsSpan().SequenceEqual(group.Ordinals.AsSpan(0, ordinals.Length)) && WalksKeyFence(table, plan, group);
    }

    /// <summary>
    /// The ORDER BY elimination above for a join whose sort reads only its
    /// leftmost source: <c>TOP (1) … FROM c CROSS JOIN o ORDER BY c.id</c> scans
    /// <c>c</c> in key order and streams, where a sort would buffer every joined
    /// tuple to keep one. Returns the sources with the leftmost replaced by its
    /// ordered scan, or null to sort as before.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The fold drives from the leftmost source and every join kind admitted
    /// here — INNER, CROSS, LEFT and the two APPLYs — emits a left row's
    /// tuples together, before the next left row's, so the joined stream is in
    /// the leftmost source's order. The sort columns must hold a unique key of
    /// that source: two of its rows then never tie, so the stable sort the
    /// stream replaces kept each left row's tuples in exactly the order the
    /// fold emits them, and the streamed rows are the sorted rows, ties and
    /// all. A WHERE declines, since its narrowing may reorder the chain to
    /// drive from another source, as does a select list drawing
    /// <c>NEXT VALUE FOR</c>, which the sort draws for every row it ranks.
    /// </para>
    /// </remarks>
    private static FromSource[]? TryApplyLeftmostOrderedScan(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<OrderBySpec> orderBy,
        List<BooleanExpression> excluders,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        if (sources.Length < 2 || excluders.Count != 0 || sources[0].BackingTable is not { } table)
            return null;
        foreach (var join in joins)
        {
            if (join.Kind is not (JoinKind.Inner or JoinKind.Cross or JoinKind.Left or JoinKind.CrossApply or JoinKind.OuterApply))
                return null;
        }

        var orderOrdinals = new HashSet<int>();
        foreach (var spec in orderBy)
        {
            if (spec.Expr is not Reference { ReferencedName: { ImmediateQualifier: not null } name } column
                || FindSourceColumn(sources, name).SourceIndex != 0
                || !TryIdentifyIndexableColumn(sources[0], column, out var ordinal))
            {
                return null;
            }
            _ = orderOrdinals.Add(ordinal);
        }
        if (!HoldsUniqueKey(table, orderOrdinals))
            return null;

        if (expressions.Exists(DrawsNextValue))
            return null;

        if (!TryApplyOrderedScan([sources[0]], NoJoins, orderBy, excluders, 0, batch, outerResolver, out var ordered, out _))
            return null;
        var rewritten = (FromSource[])sources.Clone();
        rewritten[0] = ordered[0];
        return rewritten;
    }

    /// <summary>
    /// The sort under an <c>APPLY</c> chain whose <c>ORDER BY</c> reads only its
    /// leftmost source: real sorts that source's rows and runs each body as its
    /// row comes out, so the rows of the outer rows ahead of a body's error
    /// reach the client before it — <c>FROM h CROSS APPLY (SELECT TOP (h.g)
    /// …) x ORDER BY h.k</c> over a heap sends the rows of every <c>h</c> row
    /// ranked before the first NULL <c>g</c>, then Msg 1014 (probed 2026-10-04
    /// against SQL Server 2025). Returns the sources with the leftmost replaced
    /// by its rows in that order, or null to sort as before.
    /// </summary>
    /// <remarks>
    /// A stable sort of the leftmost rows, each followed by its bodies' rows,
    /// is the stable sort of the joined rows by the same keys, ties included,
    /// so the rows come out exactly as the full sort put them. A WHERE
    /// declines, as for <see cref="TryApplyLeftmostOrderedScan"/>, and so does a
    /// select list drawing <c>NEXT VALUE FOR</c>.
    /// </remarks>
    private static FromSource[]? TrySortLeftmostSource(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<OrderBySpec> orderBy,
        List<BooleanExpression> excluders,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var source = sources[0];
        if (sources.Length < 2 || excluders.Count != 0 || source.BackingTable is null || source.LateralPlan is not null || source.IsPlaceholder)
            return null;
        foreach (var join in joins)
        {
            if (join.Kind is not (JoinKind.CrossApply or JoinKind.OuterApply))
                return null;
        }
        foreach (var spec in orderBy)
        {
            if (spec.Expr is not Reference { ReferencedName: { ImmediateQualifier: not null } name }
                || FindSourceColumn(sources, name).SourceIndex != 0)
            {
                return null;
            }
        }
        if (expressions.Exists(DrawsNextValue))
            return null;

        FromSource[] one = [source];
        var tuple = new byte[]?[1];
        var memo = new SourceColumnMemo();
        SqlValue resolve(MultiPartName name) => ResolveAcrossTuple(one, tuple, name, batch, outerResolver, memo);
        var runtime = new RuntimeContext(resolve, batch);
        var sorted = new TopRows<byte[]>(int.MaxValue, orderBy);
        var sequence = 0;
        foreach (var row in source.RowsFor(batch))
        {
            tuple[0] = row;
            var keys = new SqlValue[orderBy.Count];
            for (var k = 0; k < keys.Length; k++)
                keys[k] = orderBy[k].Expr!.Run(runtime);
            sorted.Add(TopRowAdmission.Admitted, row, keys, sequence++);
        }

        var rows = new List<byte[]>(sorted.Count);
        foreach (var entry in sorted.Rank(0, sorted.Count))
            rows.Add(entry.Payload);
        var rewritten = (FromSource[])sources.Clone();
        rewritten[0] = source.WithFilteredRows(rows);
        return rewritten;
    }

    // Whether a snapshot's ordered walk may read the order just taken:
    // still no row changed under a version, and no write since the walk first
    // looked. One appearing has changed since the snapshot, which its live
    // key could misplace; a write and its rollback both inside the span leave
    // no version but may have moved a key the order was read under.
    // A write after this point reaches the walk only through the version
    // store, which hands each row back as the snapshot found it, at the place
    // the order holds for it.
    private static bool SnapshotOrderHolds(HeapTable table, long generation) =>
        Volatile.Read(ref table.Heap.VersionsChangedColumns) == 0 && Volatile.Read(ref table.Heap.MutationGeneration) == generation;

    // The ordered walk of a SNAPSHOT / RCSI read (TryApplyOrderedScan): each
    // address resolves to the version its snapshot sees, a row inserted since
    // the snapshot dropping out and one deleted since reading as it was. The
    // order holds every row the snapshot sees, so a statement waiting on its
    // client reads on from it as it stands.
    private static IEnumerable<byte[]> MaterializeOrderedSnapshot(
        HeapTable table, BatchContext batch, long snapshotXid, KeyRun order, int skip, int rowsPerPage = 0)
    {
        var io = batch.Connection.StatementIo?.Touch(table);
        _ = io?.ScanCount += 1;
        var lastPage = -1;
        var reader = batch.Connection.LockOwner;
        var addresses = batch.CurrentStatement.RowAddresses;
        var ownWrites = new BatchContext.OwnWriteView(batch, table);
        for (var i = 0; i < order.Count; i++)
        {
            var (page, slot) = order[i].Address;
            _ = table.Heap.TryReadSlot(page, slot, out var current, out var sequence);
            if ((ownWrites.TryRead(batch, table, (page, slot), out var found) ? found : Storage.VersionStore.ReadSnapshotSlot(table, (page, slot), current, sequence, snapshotXid, reader)) is not { } bytes)
                continue;
            io?.Enter(rowsPerPage == 0 ? page : i / rowsPerPage, ref lastPage);
            if (skip > 0)
            {
                skip--;
                batch.PollCancellation();
                continue;
            }
            addresses?.Record(bytes, page, slot);
            yield return bytes;
        }
    }

    // Builds a bound of a read in key order: the pinned prefix with the bound value
    // appended (arity prefix+1) when a bound is present; the prefix alone (arity
    // prefix) when not but the prefix is non-empty — under the ragged-arity
    // comparer that sorts equal to every key sharing the prefix, selecting the
    // whole equality run; null (no bound) when neither prefix nor
    // bound constrains that side.
    private static SqlValueKey? ComposeBound(SqlValue[] prefix, bool hasBound, SqlValue bound)
    {
        if (hasBound)
        {
            var components = new SqlValue[prefix.Length + 1];
            Array.Copy(prefix, components, prefix.Length);
            components[prefix.Length] = bound;
            return new SqlValueKey(components);
        }

        return prefix.Length > 0 ? new SqlValueKey(prefix) : null;
    }

    // This source's columns pinned to a single stable equality value (column =
    // literal / variable / outer-ref). IN-list / OR families and the second of
    // two equalities on one column are excluded — only a single value can anchor
    // the ordered seek's prefix (a multi-value IN fans into several ordered runs
    // that would need merging, deferred). The value expression is captured, not
    // evaluated.
    private static Dictionary<int, Expression> CollectSingleValuePins(FromSource source, List<BooleanExpression> conjuncts)
    {
        var pins = new Dictionary<int, Expression>();
        foreach (var conjunct in conjuncts)
        {
            if (!conjunct.TryGetEqualityOperands(out var left, out var right))
                continue;
            if (TryIdentifyIndexableColumn(source, left, out var leftOrd) && IsStableValueSide(right, source))
                _ = pins.TryAdd(leftOrd, right);
            else if (TryIdentifyIndexableColumn(source, right, out var rightOrd) && IsStableValueSide(left, source))
                _ = pins.TryAdd(rightOrd, left);
        }

        return pins;
    }

    // The storage-ordinal sequence of every key / index, keys first. Used to
    // match an ORDER BY (after pinned-column stripping) against a leading prefix.
    // A non-unique index over a table with a unique clustered key continues
    // with that key's columns, the row locator real orders such an index by.
    private static IEnumerable<int[]> EnumerateKeyOrdinals(HeapTable table)
    {
        foreach (var key in table.KeyConstraints)
            yield return key.StorageOrdinals;
        var locator = ClusteredScan.Key(table) is { Unique: true } clustered ? clustered.Ordinals : [];
        foreach (var index in table.Indexes)
        {
            List<int> ordinals = new(index.KeyColumns.Length + locator.Length);
            foreach (var column in index.KeyColumns)
                ordinals.Add(column.StorageOrdinal);
            if (!index.IsUnique && !index.IsClustered)
            {
                foreach (var ordinal in locator)
                {
                    if (!ordinals.Contains(ordinal))
                        ordinals.Add(ordinal);
                }
            }
            yield return [.. ordinals];
        }
    }

    // Finds the key / index whose leading prefix is a run of pinned columns
    // followed by exactly the effective order columns (in order). Returns that
    // full prefix (pinned ++ order) and the pinned-run length. The pinned run is
    // taken greedily from the front; the largest pinned run across all keys wins
    // (narrowest seek), keys preferred over indexes on a tie.
    //
    // Failing a pinned one, a heap's non-unique index whose whole key is pinned,
    // ordered by exactly the columns of a unique key, is `continued`: the
    // index lists a group by row address, which real sorts, but no two of the
    // group's rows tie on a unique key, so the group read in that key's order
    // is the sort's own answer, and the prefix names the index's key followed
    // by the unique key's (see HeapSeekCache.ContinuationsFor).
    private static bool TryFindOrderedSeekPrefix(
        HeapTable table, Dictionary<int, Expression> pins, int[] effective, out int[] fullPrefix, out int pinnedLength, out bool continued)
    {
        fullPrefix = [];
        pinnedLength = 0;
        continued = false;
        var bestPinned = -1;
        foreach (var ordinals in EnumerateKeyOrdinals(table))
        {
            var pinned = 0;
            while (pinned < ordinals.Length && pins.ContainsKey(ordinals[pinned]))
                pinned++;
            if (pinned + effective.Length > ordinals.Length)
                continue;

            var matches = true;
            for (var i = 0; i < effective.Length; i++)
            {
                if (ordinals[pinned + i] != effective[i])
                {
                    matches = false;
                    break;
                }
            }

            if (matches && pinned > bestPinned)
            {
                bestPinned = pinned;
                pinnedLength = pinned;
                fullPrefix = ordinals[..(pinned + effective.Length)];
            }
        }

        if (bestPinned > 0 || ClusteredScan.Key(table) is not null || !IsUniqueKey(table, effective))
            return bestPinned >= 0;
        foreach (var index in table.Indexes)
        {
            if (index.IsUnique || index.KeyColumns.Length == 0)
                continue;
            var allPinned = true;
            foreach (var column in index.KeyColumns)
            {
                if (!pins.ContainsKey(column.StorageOrdinal) || Array.IndexOf(effective, column.StorageOrdinal) >= 0)
                {
                    allPinned = false;
                    break;
                }
            }
            if (!allPinned)
                continue;
            List<int> prefix = new(index.KeyColumns.Length + effective.Length);
            foreach (var column in index.KeyColumns)
                prefix.Add(column.StorageOrdinal);
            prefix.AddRange(effective);
            fullPrefix = [.. prefix];
            pinnedLength = index.KeyColumns.Length;
            continued = true;
            break;
        }

        return continued || bestPinned >= 0;
    }

    // Whether `ordinals` are exactly the columns, in order, of a PRIMARY KEY /
    // UNIQUE constraint or an unfiltered unique index.
    private static bool IsUniqueKey(HeapTable table, int[] ordinals)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (key.StorageOrdinals.AsSpan().SequenceEqual(ordinals))
                return true;
        }
        foreach (var index in table.Indexes)
        {
            if (!index.IsUnique || index.KeyColumns.Length != ordinals.Length || index.Filter is not null)
                continue;
            var same = true;
            for (var i = 0; i < ordinals.Length && same; i++)
                same = index.KeyColumns[i].StorageOrdinal == ordinals[i];
            if (same)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Whether walking an index in the order asked for comes to the rows wanted
    /// sooner than seeking <paramref name="competing"/> and sorting what that
    /// finds: <c>SELECT TOP (1) … WHERE status = 3 ORDER BY created DESC</c>,
    /// where one row in five has the status, passes five. Real walks where the
    /// rows it expects to pass are few beside the table's pages, each a lookup
    /// (probed 2026-12-29 against SQL Server 2025: 50 of them over 200 pages and
    /// 350 over 1,000 but not over 50 and 500 over 1,000, and five over any
    /// table). A <c>WHERE</c> asking anything else that no index counts sorts.
    /// </summary>
    private static bool MeetsRowsSoonerInOrder(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, DataLockPlan plan,
        List<BooleanExpression> conjuncts, BooleanExpression competing, HashSet<int> consumed, int firstOrderOrdinal, long rowsWanted)
    {
        const int AlwaysPassed = 8;
        var rows = table.Heap.RowCount;
        if (rowsWanted >= rows || plan is not { RowMode: null, SerializableRangeMode: null, Pages: null, WriteTargetAddresses: null })
            return false;
        foreach (var conjunct in conjuncts)
        {
            if (ReferenceEquals(conjunct, competing) || BoundsColumn(source, conjunct, firstOrderOrdinal))
                continue;
            if (!conjunct.TryGetEqualityOperands(out var left, out var right)
                || !((TryIdentifyIndexableColumn(source, left, out var pinned) || TryIdentifyIndexableColumn(source, right, out pinned)) && consumed.Contains(pinned)))
            {
                return false;
            }
        }
        if (ComputeKeyFence(source, table, batch, outerResolver, CollectColumnEqualities(source, [competing], allowCorrelatedColumnValue: true), []) is not { Intervals: [var sought] } fence)
            return false;
        var found = HeapSeekCache.For(table.Heap).Count(
            table.Heap, table.StoredColumns, table.Heap, fence.Group.Ordinals, fence.Commons, sought.Lower, sought.LowerInclusive, sought.Upper, sought.UpperInclusive, rows);
        if (found == 0)
            return false;
        var passed = rowsWanted * rows / found;
        return passed <= AlwaysPassed || passed * 5 < (long)table.Heap.Pages.Count * 2;
    }

    // True when `columnSide` is a leading key column of THIS source carrying a
    // stable-value equality whose ordinal the chosen seek prefix doesn't consume
    // — a competing seek that should win over an ordered scan.
    private static bool IsUnconsumedLeadingSeek(
        FromSource source, HeapTable table, Expression columnSide, Expression valueSide, HashSet<int> consumed) =>
        TryIdentifyIndexableColumn(source, columnSide, out var ord)
        && !consumed.Contains(ord)
        && IsLeadingKeyColumn(table, ord)
        && IsStableValueSide(valueSide, source);

    // True when an IN-list / OR-equality family targets the given column ordinal
    // of THIS source with a stable value on the other side.
    private static bool IsFamilyOnColumn(FromSource source, List<(Expression Left, Expression Right)> family, int ordinal)
    {
        foreach (var (left, right) in family)
        {
            if (TryIdentifyIndexableColumn(source, left, out var leftOrd) && leftOrd == ordinal && IsStableValueSide(right, source))
                return true;
            if (TryIdentifyIndexableColumn(source, right, out var rightOrd) && rightOrd == ordinal && IsStableValueSide(left, source))
                return true;
        }

        return false;
    }

    // True when an IN-list / OR-equality family targets a leading key column of
    // THIS source — a competing seek (single-value pins are consumed as the
    // prefix, so a family ordinal is never already consumed).
    private static bool IsLeadingKeyFamily(FromSource source, HeapTable table, List<(Expression Left, Expression Right)> family)
    {
        foreach (var (left, right) in family)
        {
            if (TryIdentifyIndexableColumn(source, left, out var leftOrd) && IsLeadingKeyColumn(table, leftOrd) && IsStableValueSide(right, source))
                return true;
            if (TryIdentifyIndexableColumn(source, right, out var rightOrd) && IsLeadingKeyColumn(table, rightOrd) && IsStableValueSide(left, source))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Recognizes a keyset-pagination cursor among the WHERE conjuncts: a single
    /// disjunction matching the lexicographic staircase
    /// <c>e0 &gt;op v0 OR (e0 = v0 AND e1 &gt;op v1) OR …</c> over a leading run of
    /// the order columns <paramref name="orderColumns"/>, where <c>&gt;op</c> is
    /// <c>&gt;</c> for an ascending order and <c>&lt;</c> for a descending one.
    /// Returns the composite cursor tuple <c>(v0, …)</c> coerced to the per-column
    /// promoted types (written into <paramref name="commons"/> for those columns),
    /// so the ordered seek positions just past it. The matched OR stays in the
    /// residual WHERE, so the bound is only an accelerator; recognition therefore
    /// reconciles every term's value for a column (equality and strict factors
    /// alike) to one agreed value and bails on any mismatch / NULL / non-stable
    /// operand, guaranteeing the staircase is exactly <c>(e…) &gt;op (v…)</c> with
    /// no row excluded that the predicate would keep.
    /// </summary>
    private static bool TryMatchKeyset(
        List<BooleanExpression> conjuncts, FromSource source, int[] orderColumns, bool descending,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, SqlType[] commons, out SqlValueKey cursor)
    {
        cursor = default;
        foreach (var conjunct in conjuncts)
        {
            var terms = new List<BooleanExpression>();
            conjunct.CollectDisjuncts(terms);

            // A single term is just a range / equality (handled elsewhere); the
            // staircase needs one term per cursor component, so ≥ 2.
            if (terms.Count >= 2
                && TryBuildKeysetCursor(terms, source, orderColumns, descending, batch, outerResolver, commons, out cursor))
            {
                return true;
            }
        }

        return false;
    }

    // Validates the staircase structure of one disjunction's terms and, if it
    // holds over the leading order columns, evaluates + reconciles the cursor
    // components. Term at depth j must be exactly (e0 = v0 AND … AND e_{j-1} =
    // v_{j-1} AND e_j >op v_j); depths 0..k-1 must each appear once.
    private static bool TryBuildKeysetCursor(
        List<BooleanExpression> terms, FromSource source, int[] orderColumns, bool descending,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, SqlType[] commons, out SqlValueKey cursor)
    {
        cursor = default;
        var depth = terms.Count;
        if (depth > orderColumns.Length)
            return false;

        var valueExprs = new List<Expression>[depth];
        for (var i = 0; i < depth; i++)
            valueExprs[i] = [];
        var coveredDepth = new bool[depth];
        var wantStrict = descending ? RangeComparison.Less : RangeComparison.Greater;

        foreach (var term in terms)
        {
            var factors = new List<BooleanExpression>();
            term.CollectConjuncts(factors);

            var equalities = new Dictionary<int, Expression>();
            var strictOrdinal = -1;
            Expression? strictValue = null;
            var strictCount = 0;
            foreach (var factor in factors)
            {
                if (factor.TryGetRangeOperands(out var rangeLeft, out var rangeOp, out var rangeRight))
                {
                    if (!TryNormalizeRangeBound(source, rangeLeft, rangeOp, rangeRight, out var ord, out var op, out var value) || op != wantStrict)
                        return false;
                    (strictOrdinal, strictValue) = (ord, value);
                    strictCount++;
                }
                else if (factor.TryGetEqualityOperands(out var eqLeft, out var eqRight))
                {
                    if (TryIdentifyIndexableColumn(source, eqLeft, out var leftOrd) && IsStableValueSide(eqRight, source))
                        equalities[leftOrd] = eqRight;
                    else if (TryIdentifyIndexableColumn(source, eqRight, out var rightOrd) && IsStableValueSide(eqLeft, source))
                        equalities[rightOrd] = eqLeft;
                    else
                        return false;
                }
                else
                {
                    return false;
                }
            }

            var j = equalities.Count;
            if (strictCount != 1 || j >= depth || orderColumns[j] != strictOrdinal || coveredDepth[j])
                return false;

            // The j equality factors must be exactly e0..e_{j-1}; finding all of
            // them among `equalities` (which has exactly j entries) proves the set.
            for (var i = 0; i < j; i++)
            {
                if (!equalities.TryGetValue(orderColumns[i], out var equalityValue))
                    return false;
                valueExprs[i].Add(equalityValue);
            }

            valueExprs[j].Add(strictValue!);
            coveredDepth[j] = true;
        }

        for (var i = 0; i < depth; i++)
        {
            if (!coveredDepth[i])
                return false;
        }

        var components = new SqlValue[depth];
        for (var i = 0; i < depth; i++)
        {
            if (!TryReconcileCursorComponent(source, orderColumns[i], valueExprs[i], batch, outerResolver, out commons[i], out components[i]))
                return false;
        }

        cursor = new SqlValueKey(components);
        return true;
    }

    // Evaluates every value expression pinned to one cursor column, promotes them
    // to a single common type, and requires they all agree (a clean keyset uses
    // the same value for a column's equality and strict factors). Declines on a
    // NULL / non-promotable / disagreeing value — the residual OR then filters the
    // unaccelerated scan.
    private static bool TryReconcileCursorComponent(
        FromSource source, int ordinal, List<Expression> valueExprs,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, out SqlType common, out SqlValue value)
    {
        var columnType = source.StoredSchema[ordinal].Type;
        common = columnType;
        value = default;

        var raw = new List<SqlValue>(valueExprs.Count);
        foreach (var expr in valueExprs)
        {
            if (EvaluateBound(expr, columnType, batch, outerResolver, out var evaluated, out var evaluatedCommon) != BoundEval.Value || !SqlType.KeepsKeyOrder(columnType, evaluatedCommon))
                return false;
            try
            {
                common = SqlType.Promote(common, evaluatedCommon);
            }
            catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
            {
                return false;
            }

            raw.Add(evaluated);
        }
        if (!SqlType.KeepsKeyOrder(columnType, common))
            return false;

        var have = false;
        foreach (var v in raw)
        {
            SqlValue coerced;
            try
            {
                coerced = v.CoerceTo(common);
            }
            catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
            {
                return false;
            }

            if (!have)
            {
                (value, have) = (coerced, true);
            }
            else if (!value.Equals(coerced))
            {
                return false;
            }
        }

        return have;
    }

    private static bool IsLeadingKeyColumn(HeapTable table, int storageOrdinal)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (key.StorageOrdinals.Length > 0 && key.StorageOrdinals[0] == storageOrdinal)
                return true;
        }
        foreach (var index in table.Indexes)
        {
            if (index.KeyColumns.Length > 0 && index.KeyColumns[0].StorageOrdinal == storageOrdinal)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Pushes single-source WHERE equality / range predicates (<c>col = literal
    /// / variable</c>, <c>col &gt; literal</c>, …) down onto <b>every</b>
    /// base-table FROM source of a multi-source query, seeking each before the
    /// join runs, and hands the result to <see cref="ReorderJoinChain"/>,
    /// which drives from a narrowing that landed somewhere the written order
    /// doesn't drive from and connects a comma list the written order leaves
    /// as a cross product.
    /// <para>
    /// Narrowing one source is semantics-preserving for every join kind because
    /// the matched conjuncts <b>stay</b> in the residual WHERE: a NULL-extended
    /// tuple an outer join would emit because the narrowed side lost its match
    /// is excluded by the very conjunct that justified the narrowing (a column
    /// of a NULL-filled slot reads as NULL, so the conjunct is UNKNOWN) — the
    /// same conjunct that excluded the matched-but-failing tuple before.
    /// </para>
    /// <para>
    /// The whole FROM is handed to the stability test (<c>planSources</c>) so a
    /// probe value naming a column is classified rather than refused outright: a
    /// <b>sibling</b> source's column declines (it isn't resolvable pre-join),
    /// while one escaping to the enclosing scope anchors the seek like a
    /// variable — it is fixed for this execution, since a correlated plan
    /// re-executes per enclosing row. That is what seeks the inner side of a
    /// correlated subquery whose own FROM is a join, instead of hash-building it
    /// per outer row. Shrinking a driving rowset also lets
    /// <see cref="EquiJoinSeekOrHash"/> seek the inner per outer row for the
    /// common filter-then-join shape; a narrowed source that stays on the inner
    /// side becomes a small hash build instead.
    /// </para>
    /// <para>
    /// A source carrying a SERIALIZABLE / <c>HOLDLOCK</c> phantom fence is left
    /// alone past the leftmost slot: the fence is settled inside the seek
    /// attempt, so probing every source would change which key ranges a
    /// SERIALIZABLE reader locks and when. The leftmost slot keeps its
    /// long-standing unconditional attempt.
    /// </para>
    /// <para>
    /// A source no key or index lets the seek narrow falls back to
    /// <see cref="TryPrefilterJoinSource"/>, which filters its row stream by the
    /// same conjuncts rather than seeking on them — the access path a range on an
    /// unindexed column gets, where the predicate can still shrink the join's
    /// input even though nothing can position on it.
    /// </para>
    /// </summary>
    private static (FromSource[] Sources, JoinSpec[] Joins, List<BooleanExpression> Excluders) NarrowJoinSources(
        FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> excluders, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        if (sources.Length < 2)
            return (sources, joins, excluders);
        var (ordered, orderedJoins) = NarrowAndOrderJoinSources(sources, joins, excluders, batch, outerResolver);
        (joins, excluders) = TestAheadOfJoins(ordered, JoinCrossesByComparisons(ordered, orderedJoins, excluders, batch), excluders);
        return (ordered, joins, excluders);
    }

    // NarrowJoinSources, but for the cross products the order it settles on leaves.
    private static (FromSource[] Sources, JoinSpec[] Joins) NarrowAndOrderJoinSources(
        FromSource[] sources,
        JoinSpec[] joins,
        List<BooleanExpression> excluders,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var conjuncts = new List<BooleanExpression>();
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        joins = InnerWhereUnmatchedRowsFail(sources, joins, conjuncts);
        if (excluders.Count == 0)
        {
            // Nothing to narrow, but a small source written after a large one
            // may still drive.
            if (!IsSeekNarrowingTarget(sources[0]))
                return (sources, joins);
            int[]? small = null;
            long driverRows = sources[0].BackingTable!.Heap.RowCount;
            CountSmallSources(sources, sources, joins, [], ref small, driverRows, batch);
            return small is not null && ReorderJoinChain(sources, joins, [], small, driverRows, batch) is { } smallDriven
                ? smallDriven
                : (sources, joins);
        }

        FromSource[]? narrowed = null;
        int[]? seekedCandidates = null;
        // The slots whose rows reach the join through a lazy filter.
        bool[]? filtered = null;
        for (var i = 0; i < sources.Length; i++)
        {
            if (TryNarrowMaterializedSource(sources[i], conjuncts, sources, joins, batch, outerResolver) is { } kept)
            {
                narrowed ??= (FromSource[])sources.Clone();
                if (seekedCandidates is null)
                {
                    seekedCandidates = new int[sources.Length];
                    Array.Fill(seekedCandidates, -1);
                }

                narrowed[i] = sources[i].WithFilteredRows(kept);
                seekedCandidates[i] = kept.Count;
                continue;
            }

            if (i > 0 && !IsSeekNarrowingTarget(sources[i]))
                continue;
            var narrowing = excluders;
            if (seekedCandidates is not null && sources[i].BackingTable!.Heap.RowCount >= ReducibleBodyRows
                && conjuncts.Exists(conjunct => BoundsLeadingColumn(sources[i], sources[i].BackingTable!, conjunct))
                && KeysOfSmallPartner(i, sources, narrowed!, joins, excluders, seekedCandidates, batch) is { } keys)
            {
                narrowing = [.. excluders, .. keys];
            }
            var seeked = MaybeApplyIndexSeek(
                [sources[i]], NoJoins, narrowing, batch, outerResolver, planSources: sources, out var candidates, out var keyed, planJoins: joins);
            if (ReferenceEquals(seeked[0], sources[i]))
            {
                if (TryPrefilterJoinSource(sources[i], conjuncts, sources, joins, batch, outerResolver) is { } prefiltered)
                {
                    narrowed ??= (FromSource[])sources.Clone();
                    narrowed[i] = prefiltered;
                    (filtered ??= new bool[sources.Length])[i] = true;
                }

                continue;
            }

            narrowed ??= (FromSource[])sources.Clone();
            if (seekedCandidates is null)
            {
                seekedCandidates = new int[sources.Length];
                Array.Fill(seekedCandidates, -1);
            }

            seekedCandidates[i] = candidates;
            // A seek leaving at most SeekOuterRowCap rows already lets the join
            // seek their partners row by row, where a filter would cost every
            // execution of a correlated body its setup for a few rows' work.
            if (candidates > SeekOuterRowCap && TryPrefilterSeekedSource(sources[i], seeked[0], keyed, conjuncts, sources, batch, outerResolver) is { } seekFiltered)
            {
                narrowed[i] = seekFiltered;
                (filtered ??= new bool[sources.Length])[i] = true;
            }
            else
            {
                narrowed[i] = seeked[0];
            }
            narrowed[i].Narrowed = NarrowedFrom(sources[i], candidates, conjuncts, sources, joins, batch);
        }

        if (seekedCandidates is not null)
            ReduceWideSeeks(sources, narrowed!, joins, excluders, seekedCandidates, filtered, batch, outerResolver);

        // The reorder picks its driver by candidate count. The written
        // driver's is known when the seek narrowed it or nothing did; a
        // prefiltered one could yield anything up to its table. With nothing
        // counted, only a chain whose written order leaves a CROSS level the
        // WHERE could connect reorders.
        var current = narrowed ?? sources;
        var writtenDriverRows = seekedCandidates is { } counts && counts[0] >= 0 ? counts[0]
            : ReferenceEquals(current[0], sources[0]) && IsSeekNarrowingTarget(sources[0]) ? sources[0].BackingTable!.Heap.RowCount
            : -1;
        if (filtered is not null && RowsReadToDrive(sources[0], writtenDriverRows) > SeekOuterRowCap && !batch.IsSkipping)
            SampleFilteredCounts(current, joins, conjuncts, filtered, ref seekedCandidates, RowsReadToDrive(sources[0], writtenDriverRows), batch);
        if (DriveIntoWideSeek(current, sources, joins, conjuncts, seekedCandidates, writtenDriverRows, batch) is var (driven, drivenJoins, _))
            return (driven, drivenJoins);
        CountSmallSources(current, sources, joins, conjuncts, ref seekedCandidates, RowsReadToDrive(sources[0], writtenDriverRows), batch);
        return ReorderJoinChain(current, joins, conjuncts, seekedCandidates, writtenDriverRows, batch) ?? (current, joins);
    }

    /// <summary>
    /// <paramref name="joins"/> with each outer join making only the unmatched
    /// rows one of the statement's might come of, an inner one where that is none: the
    /// WHERE's <paramref name="conjuncts"/>, or the <c>ON</c> of an inner join
    /// after it, ask something of a column it would have filled with NULL that
    /// a NULL doesn't answer. So <c>o LEFT JOIN x ON x.k = o.id WHERE x.v = 1</c> is
    /// read from the one row of <c>x</c>, as real reads it.
    /// </summary>
    private static JoinSpec[] InnerWhereUnmatchedRowsFail(FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> conjuncts)
    {
        if (!Array.Exists(joins, static join => join.Kind is JoinKind.Left or JoinKind.Right or JoinKind.Full) || ContainsJoinGroup(joins))
            return joins;
        var asked = new bool[sources.Length];
        foreach (var conjunct in conjuncts)
        {
            NoteEdge(conjunct);
            for (var i = 0; i < sources.Length; i++)
            {
                var source = i;
                asked[i] = asked[i] || IsSourceLocalSargable(sources[i], conjunct, sources)
                    || (conjunct.TryGetNullTest(out var subject, out var negated) && negated && TryIdentifyIndexableColumn(sources[i], subject, out _))
                    || conjunct.RejectsNull((operand, _) => operand.IsNullWith(column => IsColumnOf(column, source)), negate: false);
            }
        }
        JoinSpec[]? rewritten = null;
        for (var level = joins.Length - 1; level >= 0; level--)
        {
            var join = joins[level];
            if (join.Kind is JoinKind.Left or JoinKind.Right or JoinKind.Full)
            {
                // Which side's unmatched rows the join still makes.
                var left = join.Kind != JoinKind.Right && !asked[level + 1];
                var right = join.Kind != JoinKind.Left && Array.IndexOf(asked, true, 0, level + 1) < 0;
                var kind = left ? right ? JoinKind.Full : JoinKind.Left : right ? JoinKind.Right : JoinKind.Inner;
                if (kind != join.Kind)
                    (rewritten ??= (JoinSpec[])joins.Clone())[level] = join = new(kind, join.OnPredicate);
            }
            if (join is not { Kind: JoinKind.Inner, OnPredicate: { } on })
                continue;
            var joined = new List<BooleanExpression>();
            on.CollectConjuncts(joined);
            joined.ForEach(NoteEdge);
        }
        // An inner join may now take the equality that made it one.
        return rewritten is null ? joins : RewriteCommaJoinsToEquiJoins(sources, rewritten, conjuncts);

        bool IsColumnOf(Reference column, int source) =>
            ResolvesLocally(sources, column.ReferencedName) == true && FindSourceColumn(sources, column.ReferencedName, reads: false).SourceIndex == source;

        void NoteEdge(BooleanExpression conjunct)
        {
            if (TryExtractEquiEdge(conjunct, sources, out var edge))
                asked[edge.LeftSource] = asked[edge.RightSource] = true;
        }
    }

    // What a seek narrowed, for a join to seek by its key instead: a base table
    // whose range no SERIALIZABLE read owes, which that seek has fenced.
    private static NarrowedBySeek? NarrowedFrom(
        FromSource whole, int candidates, List<BooleanExpression> conjuncts, FromSource[] planSources, JoinSpec[] joins, BatchContext batch) =>
        candidates > 0 && IsSeekNarrowingTarget(whole) && whole.HeapPlan is { } planned && batch.PlanForRead(whole.BackingTable!, planned).SerializableRangeMode is null
            ? new(whole, candidates, conjuncts, planSources, joins)
            : null;

    /// <summary>
    /// Counts a lazily filtered source of the reorder's commuting prefix — one
    /// the scan prefilter or a seek's own prefilter reads through — by reading
    /// its first <see cref="SeekOuterRowCap"/> + 1 rows ahead, so one the
    /// filter cuts to a few rows can drive the chain as a seeked source does.
    /// Only a source the written order would read whole is sampled: the written
    /// driver reads more than <see cref="SeekOuterRowCap"/> rows and is too
    /// many for <see cref="EquiJoinSeekOrHash"/> to seek the source per row, so
    /// its join hashes over it. And only a source the join from it would seek a
    /// partner of per row is sampled (<see cref="SeeksAPartner"/>): driving
    /// from it otherwise trades the written hash for one built over the
    /// filtered rows and probed by the partner's, which buys little and reads
    /// the rows in the filtered source's order where real, hashing the same
    /// way, reads them in the partner's (probed 2026-10-11 against SQL Server
    /// 2025). The sample is the start of the join's own read (see
    /// <see cref="SampleFilteredSource"/>), so a source that doesn't drive
    /// reads no row twice.
    /// </summary>
    private static void SampleFilteredCounts(
        FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> whereConjuncts, bool[] filtered, ref int[]? seekedCandidates, long writtenDriverRows, BatchContext batch)
    {
        var count = CommutingPrefixLength(joins, out var hasCross);
        List<JoinEdge>? edges = null;
        for (var i = 1; i < count; i++)
        {
            if (!filtered[i] || sources[i].BackingTable is not { } table
                || (writtenDriverRows <= SeekOuterBufferCap && writtenDriverRows * SeekInnerRowsPerOuterRow <= table.Heap.RowCount)
                || !SeeksAPartner(i, edges ??= PrefixEdges(sources[..count], joins, whereConjuncts, hasCross, batch), sources))
            {
                continue;
            }

            sources[i] = SampleFilteredSource(sources[i], batch, out var sampled);
            if (sampled < 0)
                continue;
            if (seekedCandidates is null)
            {
                seekedCandidates = new int[sources.Length];
                Array.Fill(seekedCandidates, -1);
            }
            seekedCandidates[i] = sampled;
        }
    }

    /// <summary>
    /// Seeks a source its own conjuncts left many rows of by the join keys of
    /// a partner written after it that they leave few of
    /// (<see cref="KeysOfSmallPartner"/>).
    /// </summary>
    private static void ReduceWideSeeks(
        FromSource[] written, FromSource[] current, JoinSpec[] joins, List<BooleanExpression> excluders, int[] seekedCandidates, bool[]? filtered,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        for (var i = 0; i < current.Length; i++)
        {
            if (seekedCandidates[i] <= SeekOuterRowCap || KeysOfSmallPartner(i, written, current, joins, excluders, seekedCandidates, batch) is not { } keys)
                continue;
            var seeked = MaybeApplyIndexSeek([written[i]], NoJoins, [.. excluders, .. keys], batch, outerResolver, planSources: written, out var candidates, out _);
            if (ReferenceEquals(seeked[0], written[i]) || candidates < 0 || candidates >= seekedCandidates[i])
                continue;
            (current[i], seekedCandidates[i]) = (seeked[0], candidates);
            _ = filtered?[i] = false;
        }
    }

    /// <summary>
    /// The join keys of a partner of the source at <paramref name="index"/> that
    /// the WHERE leaves few rows of, one set for each column they are joined on,
    /// for the source to be sought by beside its own conjuncts, as <see cref="ReduceBodiesByJoinKeys"/> reduces a body:
    /// <c>FROM o JOIN l ON l.o = o.id WHERE o.id = 5 AND l.tenant = 1</c> reads
    /// one order's lines rather than hash the tenant's. The partner's rows are
    /// read here, once, and joined as read. Null without such a partner, where
    /// no index leads on the joined column, for a source an outer join
    /// preserves, and for one whose read holds locks, or whose partner's does.
    /// </summary>
    private static List<BooleanExpression>? KeysOfSmallPartner(
        int index, FromSource[] written, FromSource[] current, JoinSpec[] joins, List<BooleanExpression> excluders, int[] seekedCandidates, BatchContext batch)
    {
        var source = written[index];
        if (!Array.Exists(seekedCandidates, static rows => rows is >= 0 and <= SeekOuterRowCap) || !ReadsWithoutHolding(source, batch) || !BodyIsReducible(joins, index))
            return null;
        List<BooleanExpression>? sets = null;
        var leads = false;
        foreach (var conjunct in CollectJoinAndWhereConjuncts(joins, excluders))
        {
            if (!TryExtractEquiEdge(conjunct, written, out var edge) || (edge.LeftSource != index && edge.RightSource != index))
                continue;
            var (column, partner, partnerColumn) = edge.LeftSource == index
                ? (edge.LeftColumn, edge.RightSource, edge.RightColumn)
                : (edge.RightColumn, edge.LeftSource, edge.LeftColumn);
            if (seekedCandidates[partner] is < 0 or > SeekOuterRowCap || !ReadsWithoutHolding(written[partner], batch)
                || !TryIdentifyIndexableColumn(source, column, out var ordinal)
                || !TryPromoteEquiKeyTypes(written, edge.LeftColumn, edge.RightColumn, out var common))
            {
                continue;
            }

            var (_, partnerOrdinal) = FindSourceColumn(written, partnerColumn.ReferencedName);
            if (written[partner].Columns[partnerOrdinal] is { Computed: not null, IsPersisted: false } || written[partner].ReadsBeyondItsRow(partnerOrdinal))
                continue;
            if (current[partner].Rows is not List<byte[]> rows)
            {
                rows = [.. current[partner].UnchargedRowsFor(batch)];
                current[partner] = current[partner].WithFilteredRows(rows);
                seekedCandidates[partner] = rows.Count;
            }
            var keys = new HashSet<SqlValue>();
            foreach (var row in rows)
            {
                if (DecodeOrCompute(written[partner], partnerOrdinal, row, batch) is { IsNull: false } key)
                    _ = keys.Add(key.CoerceTo(common));
            }
            JoinDiagnostics.Sink?.Add($"KeyReduction({source.Qualifier},keys={keys.Count})");
            leads |= IsLeadingKeyColumn(source.BackingTable!, ordinal);
            (sets ??= []).Add(new KeySetMembership(column, common, [.. keys]));
        }
        return leads ? sets : null;
    }

    // A base table read whose rows' locks, if it takes any, are let go as each
    // is read, skipping none.
    private static bool ReadsWithoutHolding(FromSource source, BatchContext batch) =>
        source is { BackingTable: { } table, HeapPlan: { } planned, LateralPlan: null }
        && batch.PlanForRead(table, planned) is { SerializableRangeMode: null, RowTxScoped: false, SkipBlockedRows: false, WriteTargetAddresses: null };

    /// <summary>
    /// How many times larger than a small source the written driver has to be
    /// for the small one to drive the chain on its size alone (see
    /// <see cref="CountSmallSources"/>): fitted to SQL Server 2025's own
    /// choice, which joining a 3,000-row clustered table to a heap on its key
    /// looped over the heap's 40 rows and seeked the table, but merged at 50,
    /// and over 30,000 rows looped at 100 and hashed at 200 (probed
    /// 2026-10-17).
    /// </summary>
    private const int SmallSourceDriverRatio = 64;

    /// <summary>
    /// Counts the sources of the reorder's commuting prefix that nothing
    /// narrowed but that are small on their own — a table variable or a
    /// <c>#temp</c> of a few ids, written after the table it picks rows of —
    /// so one can drive the chain as a narrowed source does: a base table
    /// (one the pushdown could seek, or a table variable, which takes no
    /// locks), or a derived table, CTE or generator whose rows are in hand, of
    /// at most <see cref="SeekOuterRowCap"/> rows, the written driver at least
    /// <see cref="SmallSourceDriverRatio"/> times larger, joined to a partner
    /// the join from it can seek per row (<see cref="SeeksAPartner"/>).
    /// Written second, its join would hash over it and probe with every row
    /// of the written driver; driving, it seeks the few partners its rows
    /// name, the nested loop real runs, in the small source's order. The rows
    /// an indexed view is judged by drive however small the others are, as
    /// they do in real's plan, which would lock rows of those by a scan.
    /// </summary>
    private static void CountSmallSources(
        FromSource[] current, FromSource[] written, JoinSpec[] joins, List<BooleanExpression> whereConjuncts, ref int[]? seekedCandidates, long writtenDriverRows, BatchContext batch)
    {
        var ratio = batch.IndexedViewReads is null ? SmallSourceDriverRatio : 0;
        if (writtenDriverRows < ratio)
            return;
        var count = CommutingPrefixLength(joins, out var hasCross);
        List<JoinEdge>? edges = null;
        for (var i = 1; i < count; i++)
        {
            if ((seekedCandidates is not null && seekedCandidates[i] >= 0)
                || !ReferenceEquals(current[i], written[i])
                || RowsInAll(current[i]) is not { } rows || rows > SeekOuterRowCap || (long)rows * ratio > writtenDriverRows
                || !SeeksAPartner(i, edges ??= PrefixEdges(current[..count], joins, whereConjuncts, hasCross, batch), current))
            {
                continue;
            }

            if (seekedCandidates is null)
            {
                seekedCandidates = new int[current.Length];
                Array.Fill(seekedCandidates, -1);
            }
            seekedCandidates[i] = rows;
        }

    }

    /// <summary>The rows of a source small enough to count whole: a base table, or a derived table, CTE or generator in hand. Null for any other.</summary>
    private static int? RowsInAll(FromSource source) =>
        source is { MaterializedRows: { } inHand, LateralPlan: null } ? inHand.Count
        : IsSeekNarrowingTarget(source) || source is { BackingTable.IsTableVariable: true, LateralPlan: null } ? source.BackingTable!.Heap.RowCount
        : null;

    /// <summary>
    /// The chain driven from a source small on its own whose partner by a
    /// unique key a seek of the partner's own has listed more rows of
    /// (<see cref="KeySeeksBeat"/>), the partner given back whole to be sought by that key instead:
    /// <c>WHERE o.status = 1</c> of half the table says little beside the three
    /// ids it is joined to. Null, with nothing given back, where the chain can't
    /// be driven from the one straight into the other. <c>From</c> is the
    /// written slots' sources as they then are.
    /// </summary>
    private static (FromSource[] Sources, JoinSpec[] Joins, FromSource[] From)? DriveIntoWideSeek(
        FromSource[] current, FromSource[] written, JoinSpec[] joins, List<BooleanExpression> whereConjuncts, int[]? seekedCandidates, long writtenDriverRows, BatchContext batch)
    {
        // Of one row or more, the smallest source that drives anything.
        if (seekedCandidates is null || batch.IndexedViewReads is not null || !Array.Exists(seekedCandidates, static listed => KeySeeksBeat(1, listed)))
            return null;
        var count = CommutingPrefixLength(joins, out var hasCross);
        List<JoinEdge>? edges = null;
        for (var small = 0; small < count; small++)
        {
            if (!ReferenceEquals(current[small], written[small]) || RowsInAll(current[small]) is not { } rows || rows > SeekOuterRowCap)
                continue;
            foreach (var edge in edges ??= PrefixEdges(current[..count], joins, whereConjuncts, hasCross, batch))
            {
                var (partner, column) = edge.LeftSource == small ? (edge.RightSource, edge.RightColumn)
                    : edge.RightSource == small ? (edge.LeftSource, edge.LeftColumn)
                    : (-1, null!);
                // A key compared as another type than its own may have no seek
                // by it, where the whole table would be read; and a range a
                // SERIALIZABLE read owes was fenced by the seek given back.
                if (partner < 0 || edge.Computed || !KeySeeksBeat(rows, seekedCandidates[partner])
                    || written[partner] is not { BackingTable: { } table, LateralPlan: null, HeapPlan.SerializableRangeMode: null } whole
                    || !TryIdentifyIndexableColumn(whole, column, out var ordinal) || !HoldsUniqueKey(table, [ordinal])
                    || !TryPromoteEquiKeyTypes(current, edge.LeftColumn, edge.RightColumn, out var compared)
                    || !SqlType.KeepsKeyOrder(whole.StoredSchema[ordinal].Type, compared))
                {
                    continue;
                }

                var given = (FromSource[])current.Clone();
                given[partner] = whole;
                var counts = (int[])seekedCandidates.Clone();
                (counts[partner], counts[small]) = (-1, rows);
                if (small == 0 && partner == 1 && DrivesAsWritten(given, joins, counts, count))
                    return (given, joins, given);
                if (ReorderJoinChain(given, joins, whereConjuncts, counts, writtenDriverRows, batch) is var (sources, reordered)
                    && ReferenceEquals(sources[0], given[small]) && ReferenceEquals(sources[1], whole))
                {
                    return (sources, reordered, given);
                }
            }
        }
        return null;
    }

    // Whether the first two sources join as they are written by an equality
    // the seek can read, nothing narrower waiting to drive.
    private static bool DrivesAsWritten(FromSource[] sources, JoinSpec[] joins, int[] counts, int count)
    {
        for (var i = 2; i < count; i++)
        {
            if (counts[i] >= 0 && counts[i] < counts[0])
                return false;
        }
        if (joins[0].OnPredicate is not { } on)
            return false;
        var conjuncts = new List<BooleanExpression>();
        on.CollectConjuncts(conjuncts);
        var pair = sources[..2];
        return conjuncts.Exists(conjunct => TryExtractEquiEdge(conjunct, pair, out _))
            && conjuncts.TrueForAll(conjunct => TryExtractEquiEdge(conjunct, pair, out _) || SourcesReadByMovableConjunct(conjunct, pair) is not null);
    }

    /// <summary>
    /// The rows the written order reads to drive the chain:
    /// <paramref name="known"/>, or the whole of a table whose filter is applied
    /// to each row as it is read, however few it then keeps.
    /// </summary>
    private static long RowsReadToDrive(FromSource driver, long known) =>
        known < 0 && IsSeekNarrowingTarget(driver) ? driver.BackingTable!.Heap.RowCount : known;

    /// <summary>
    /// The equi-join edges of a commuting <paramref name="prefix"/>: its ON
    /// conjuncts', and the WHERE's too where a CROSS level lets the reorder
    /// read them as edges.
    /// </summary>
    private static List<JoinEdge> PrefixEdges(FromSource[] prefix, JoinSpec[] joins, List<BooleanExpression> whereConjuncts, bool hasCross, BatchContext batch)
    {
        var edges = new List<JoinEdge>();
        var conjuncts = new List<BooleanExpression>();
        for (var level = 0; level < prefix.Length - 1; level++)
            joins[level].OnPredicate?.CollectConjuncts(conjuncts);
        if (hasCross)
            conjuncts.AddRange(whereConjuncts);
        foreach (var conjunct in conjuncts)
        {
            if (TryExtractEquiEdge(conjunct, prefix, out var edge) || TryExtractComputedEdge(conjunct, prefix, batch, out edge))
                edges.Add(edge);
        }
        return edges;
    }

    /// <summary>
    /// Whether some source joined to <paramref name="source"/> by an
    /// equi-join edge is one <see cref="EquiJoinSeekOrHash"/> could seek per
    /// row of it: a base table still read by its own plan, a key or index
    /// leading on its side of the edge.
    /// </summary>
    private static bool SeeksAPartner(int source, List<JoinEdge> edges, FromSource[] sources)
    {
        foreach (var edge in edges)
        {
            var (partner, column) = edge.LeftSource == source && !edge.Computed ? (edge.RightSource, edge.RightColumn)
                : edge.RightSource == source ? (edge.LeftSource, edge.LeftColumn)
                : (-1, null!);
            if (partner >= 0 && sources[partner] is { BackingTable: { } table, LateralPlan: null, HeapPlan: not null } candidate
                && TryIdentifyIndexableColumn(candidate, column, out var ordinal) && LeadsSomeKeyOrIndex(table, ordinal))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The length of a chain's commuting prefix: the leading run of INNER
    /// joins with an <c>ON</c> and CROSS joins without one, counted in sources,
    /// <paramref name="hasCross"/> saying whether a CROSS level is among them.
    /// Whatever joins after it — an outer join, an APPLY, a parenthesized
    /// group — joins the prefix's rows as a whole, a set no order inside the
    /// prefix changes.
    /// </summary>
    private static int CommutingPrefixLength(JoinSpec[] joins, out bool hasCross)
    {
        var count = 1;
        hasCross = false;
        foreach (var join in joins)
        {
            if (join.GroupCount != 1)
                break;
            if (join.Kind == JoinKind.Cross && join.OnPredicate is null)
                hasCross = true;
            else if (join.Kind != JoinKind.Inner || join.OnPredicate is null)
                break;
            count++;
        }
        return count;
    }

    /// <summary>
    /// The pushdown above for a joined UPDATE / DELETE, whose write re-runs its
    /// whole WHERE per join tuple, so a seek or a prefilter on a matched
    /// conjunct is the same pure narrowing it is in a SELECT. The target
    /// narrows with the rest, its write-target plan recording the addresses of
    /// whatever rows the narrowed read yields. Returns the sources, the joins
    /// (rewritten only by a reorder) and the source standing for
    /// <paramref name="target"/> among them.
    /// <para>
    /// Every source is gated by <see cref="IsSeekNarrowingTarget"/>, the
    /// leftmost included — the read path's unconditional leftmost attempt is a
    /// long-standing behavior of that path, and extending it to a mutation would
    /// change which key ranges a SERIALIZABLE reader locks around a write.
    /// </para>
    /// <para>
    /// The target's prefilter is what keeps EF Core's <c>ExecuteDelete</c> /
    /// <c>ExecuteUpdate</c> over a navigation affordable — the filter on the
    /// target, a join or <c>APPLY</c> to what it navigates: its
    /// <c>NorthwindBulkUpdatesSqlServerTest</c> deletes from <c>[Order
    /// Details]</c> under <c>WHERE o.OrderID &lt; 10276</c> with a
    /// <c>CROSS APPLY</c> body per row, which runs for all 2,155 target rows
    /// unfiltered (~120 ms per statement) and for the 74 the filter keeps
    /// (~1 ms). A rejected row's partners go unevaluated, so an error only
    /// they would raise — an <c>APPLY</c> body dividing by the row's zero —
    /// doesn't surface, which is real's answer: SQL Server 2025 deletes and
    /// updates the qualifying rows of that shape without Msg 8134 (probed
    /// 2026-10-02).
    /// </para>
    /// </summary>
    private static (FromSource[] Sources, JoinSpec[] Joins, FromSource Target) NarrowMutationJoinSources(
        FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> narrowing, FromSource target, bool reorder, BatchContext batch)
    {
        // A lone target narrows too: EF Core's ExecuteUpdate / ExecuteDelete
        // write `UPDATE [b] … FROM [Blogs] AS [b] WHERE [b].[Id] = @p`, which
        // otherwise read the whole table to write one row.
        if (narrowing.Count == 0 && !reorder)
            return (sources, joins, target);

        var conjuncts = new List<BooleanExpression>();
        foreach (var predicate in narrowing)
            predicate.CollectConjuncts(conjuncts);
        joins = InnerWhereUnmatchedRowsFail(sources, joins, conjuncts);
        FromSource[]? narrowed = null;
        int[]? seekedCandidates = null;
        // The slots whose rows reach the join through a lazy filter.
        bool[]? filtered = null;
        for (var i = 0; i < sources.Length; i++)
        {
            if (!IsSeekNarrowingTarget(sources[i]))
                continue;
            var seeked = MaybeApplyIndexSeek(
                [sources[i]], NoJoins, narrowing, batch, outerResolver: null, planSources: sources, out var candidates, out _, planJoins: joins);
            var replacement = ReferenceEquals(seeked[0], sources[i])
                ? TryPrefilterJoinSource(sources[i], conjuncts, sources, joins, batch, outerResolver: null)
                : seeked[0];
            if (replacement is null)
                continue;
            if (ReferenceEquals(sources[i], target))
                target = replacement;
            narrowed ??= (FromSource[])sources.Clone();
            narrowed[i] = replacement;
            if (candidates < 0)
            {
                // The target is read by the walk alone, which settles its rows.
                if (!ReferenceEquals(replacement, target))
                    (filtered ??= new bool[sources.Length])[i] = true;
                continue;
            }
            if (seekedCandidates is null)
            {
                seekedCandidates = new int[sources.Length];
                Array.Fill(seekedCandidates, -1);
            }
            seekedCandidates[i] = candidates;
            replacement.Narrowed = NarrowedFrom(sources[i], candidates, conjuncts, sources, joins, batch);
        }

        var current = narrowed ?? sources;
        if (!reorder)
            return (current, joins, target);
        // As the read path's: the written driver's row count is known when the
        // seek narrowed it or nothing did.
        var writtenDriverRows = seekedCandidates is { } counts && counts[0] >= 0 ? counts[0]
            : ReferenceEquals(current[0], sources[0]) && IsSeekNarrowingTarget(sources[0]) ? sources[0].BackingTable!.Heap.RowCount
            : -1;
        if (filtered is not null && RowsReadToDrive(sources[0], writtenDriverRows) > SeekOuterRowCap)
            SampleFilteredCounts(current, joins, conjuncts, filtered, ref seekedCandidates, RowsReadToDrive(sources[0], writtenDriverRows), batch);
        if (DriveIntoWideSeek(current, sources, joins, conjuncts, seekedCandidates, writtenDriverRows, batch) is var (driven, drivenJoins, from))
            return (driven, drivenJoins, from[Array.IndexOf(current, target)]);
        CountSmallSources(current, sources, joins, conjuncts, ref seekedCandidates, RowsReadToDrive(sources[0], writtenDriverRows), batch);
        return ReorderJoinChain(current, joins, conjuncts, seekedCandidates, writtenDriverRows, batch) is var (reorderedSources, reorderedJoins)
            ? (reorderedSources, reorderedJoins, target)
            : (current, joins, target);
    }

    /// <summary>
    /// Whether a non-leftmost source is eligible for the WHERE pushdown: a plain
    /// base-table scan (a deferred / generated source has no heap to seek) whose
    /// lock plan owes no SERIALIZABLE phantom fence and holds no tx-scoped row
    /// lock (where the whole-table scan's locking is load-bearing and the seek
    /// would decline anyway).
    /// </summary>
    private static bool IsSeekNarrowingTarget(FromSource source) =>
        source.BackingTable is not null
        && source.LateralPlan is null
        && source.HeapPlan is { SerializableRangeMode: null, RowTxScoped: false };

    /// <summary>
    /// Reorders the leading run of a chain's <b>INNER and <c>CROSS</c> / comma
    /// levels</b> so it drives from the source the WHERE narrowed hardest and
    /// joins every later source on an equality, instead of folding in whatever
    /// order the query happens to name its sources. Returns <c>null</c> —
    /// leaving the written order — for anything outside that shape, and when
    /// the written order is already the one the rules below pick. The joins
    /// after that run — an outer join, an APPLY, a parenthesized group — keep
    /// their slots: they read the run's rows as a whole, a set its order
    /// doesn't change.
    /// <para>
    /// INNER and CROSS joins commute and their ON conjuncts are WHERE-equivalent,
    /// so the conjunction of every ON conjunct applied over the cross product is
    /// the result whatever order the sources fold in: any permutation that
    /// keeps every source a conjunct reads placed by the step it attaches to
    /// produces the same rows. Row <em>order</em> can change, which is legal
    /// without an ORDER BY. Column resolution is name-based and rejects an
    /// ambiguous unqualified name outright (Msg 209), so it is order-independent
    /// too — the duplicate-qualifier guard below covers the one case where it
    /// wouldn't be.
    /// </para>
    /// <para>
    /// A chain with a CROSS level also reads its WHERE's equi-conjuncts as join
    /// graph edges, which is what connects a comma list: the parse-time
    /// <see cref="RewriteCommaJoinsToEquiJoins"/> can only attach a WHERE
    /// equality to a level whose partner is written to its left, so a comma list
    /// written out of join order keeps CROSS levels that multiply the rowset by a
    /// whole table each. A WHERE conjunct attached here as an ON conjunct
    /// <b>stays</b> in the WHERE, the same residual invariant that rewrite rests
    /// on, so the attachment can only drop tuples the WHERE drops anyway.
    /// </para>
    /// <para>
    /// The driver is a <em>non-leftmost</em> narrowed source <see cref="CanDrive"/>
    /// admits — the regime where <see cref="EquiJoinSeekOrHash"/> keeps seeking
    /// the next link per outer row, which is what collapses a deep chain
    /// filtered in the middle. A wider narrowing leaves the leftmost source
    /// driving rather than trading a small outer's per-outer seeks for a large
    /// one's hash probes, and a pure INNER chain with no such driver keeps its
    /// written order outright.
    /// </para>
    /// <para>
    /// Placement is greedy from the driver: at each step the sources connected
    /// to the placed set by an equi-conjunct are the candidates, and a
    /// candidate whose connecting columns cover one of its own unique keys wins
    /// (that join can't multiply the driving set, so the outer stays inside the
    /// seek cap for the next link); ties break on the written order. When no
    /// candidate connects, a pure INNER chain declines, while a chain with a
    /// CROSS level starts the next connected component as a CROSS step — from
    /// its hardest-narrowed source, else its first-written one — so a genuine
    /// cross product is taken between whole components rather than inside one.
    /// </para>
    /// </summary>
    private static (FromSource[] Sources, JoinSpec[] Joins)? ReorderJoinChain(
        FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> whereConjuncts, int[]? seekedCandidates, long writtenDriverRows, BatchContext batch)
    {
        var count = CommutingPrefixLength(joins, out var hasCross);
        if (count < 2)
            return null;

        var driver = -1;
        if (seekedCandidates is not null)
        {
            for (var i = 1; i < count; i++)
            {
                if (!CanDrive(seekedCandidates[i], writtenDriverRows))
                    continue;
                if (driver < 0 || seekedCandidates[i] < seekedCandidates[driver])
                    driver = i;
            }

            // The leftmost narrowed at least as hard and already drives.
            if (driver >= 0 && seekedCandidates[0] >= 0 && seekedCandidates[0] <= seekedCandidates[driver])
                driver = -1;
        }

        if (driver < 0)
        {
            if (!hasCross)
                return null;
            driver = 0;
        }

        for (var i = 0; i < sources.Length; i++)
        {
            // A deferred plan's rows are produced per left-side row, so moving
            // it would change how often it runs; a placeholder belongs to a
            // skipped statement. Two sources sharing an exposed name would make
            // a qualified reference bind to whichever comes first.
            if ((i < count && sources[i].LateralPlan is not null) || sources[i].IsPlaceholder || sources[i].Qualifier is null)
                return null;
            for (var j = i + 1; j < sources.Length; j++)
            {
                if (BuiltInToken.Equals(sources[i].Qualifier, sources[j].Qualifier))
                    return null;
            }
        }

        // Every ON conjunct of an INNER chain is WHERE-equivalent. An equality
        // between two sources' columns is an edge of the join graph; any other
        // conjunct — a filter on one source, a non-equality between two —
        // rides along to the step that places the last source it reads.
        var prefix = sources[..count];
        var edges = new List<JoinEdge>();
        var residuals = new List<(BooleanExpression Conjunct, List<int> Sources)>();
        var conjuncts = new List<BooleanExpression>();
        for (var level = 0; level < count - 1; level++)
        {
            if (joins[level].OnPredicate is not { } on)
                continue;
            conjuncts.Clear();
            on.CollectConjuncts(conjuncts);
            foreach (var conjunct in conjuncts)
            {
                // An earlier join may have taken a later one's equality too.
                if (edges.Exists(known => ReferenceEquals(known.Conjunct, conjunct)))
                    continue;
                if (TryExtractEquiEdge(conjunct, prefix, out var edge) || TryExtractComputedEdge(conjunct, prefix, batch, out edge))
                    edges.Add(edge);
                else if (SourcesReadByMovableConjunct(conjunct, prefix) is { } read)
                    residuals.Add((conjunct, read));
                else
                    return null;
            }
        }

        if (hasCross)
        {
            // The comma rewrite already moved some of these into an ON; each
            // conjunct becomes one edge however many places carry it.
            foreach (var conjunct in whereConjuncts)
            {
                if (!edges.Exists(edge => ReferenceEquals(edge.Conjunct, conjunct))
                    && (TryExtractEquiEdge(conjunct, prefix, out var edge) || TryExtractComputedEdge(conjunct, prefix, batch, out edge)))
                {
                    edges.Add(edge);
                }
            }
        }

        var order = new int[count];
        var placedAt = new int[count];
        Array.Fill(placedAt, -1);
        order[0] = driver;
        placedAt[driver] = 0;
        var reordered = driver != 0;
        for (var step = 1; step < count; step++)
        {
            var best = -1;
            var bestPreservesRows = false;
            for (var candidate = 0; candidate < count; candidate++)
            {
                if (placedAt[candidate] >= 0 || !ConnectsToPlacedSources(edges, placedAt, candidate))
                    continue;
                var preservesRows = JoinPreservesRowCount(prefix, edges, placedAt, candidate);
                if (best < 0 || (preservesRows && !bestPreservesRows))
                    (best, bestPreservesRows) = (candidate, preservesRows);
            }

            if (best < 0)
            {
                if (!hasCross)
                    return null;
                best = NextComponentStart(placedAt, seekedCandidates);
            }

            order[step] = best;
            placedAt[best] = step;
            reordered |= best != step;
        }

        // The written order already is the one chosen: the comma rewrite gave
        // each of its levels every equality its left side could supply.
        if (!reordered)
            return null;

        // Each conjunct attaches at the step that places the later of its two
        // sources — which is the step that first makes both readable, whether
        // that step's own source is one of them or the pair was completed
        // earlier in the written order. A conjunct reading only the driver, or
        // no source at all, attaches at the first join.
        var stepPredicates = new BooleanExpression?[count];
        void Attach(int step, BooleanExpression conjunct) =>
            stepPredicates[step] = stepPredicates[step] is { } existing ? BooleanExpression.And(existing, conjunct) : conjunct;
        foreach (var edge in edges)
            Attach(Math.Max(placedAt[edge.LeftSource], placedAt[edge.RightSource]), edge.Conjunct);
        foreach (var (conjunct, read) in residuals)
        {
            var step = 1;
            foreach (var source in read)
                step = Math.Max(step, placedAt[source]);
            Attach(step, conjunct);
        }

        var reorderedSources = (FromSource[])sources.Clone();
        var reorderedJoins = (JoinSpec[])joins.Clone();
        reorderedSources[0] = sources[order[0]];
        for (var step = 1; step < count; step++)
        {
            reorderedSources[step] = sources[order[step]];
            reorderedJoins[step - 1] = stepPredicates[step] is { } on
                ? new JoinSpec(JoinKind.Inner, on)
                : new JoinSpec(JoinKind.Cross, null);
        }

        JoinDiagnostics.Sink?.Add($"Reorder({string.Join(",", order)})");
        return (reorderedSources, reorderedJoins);
    }

    /// <summary>
    /// Whether a source the seek narrowed to <paramref name="candidates"/> rows
    /// may drive the chain in place of a written driver reading
    /// <paramref name="writtenDriverRows"/> (−1 when unknown): always within
    /// <see cref="SeekOuterRowCap"/>, and up to <see cref="SeekOuterBufferCap"/>
    /// where the written driver is <see cref="SeekInnerRowsPerOuterRow"/> times
    /// larger — the ratio <see cref="EquiJoinSeekOrHash"/> keeps seeking the
    /// next link at, so the narrowed outer still seeks where the written one
    /// would have scanned.
    /// </summary>
    private static bool CanDrive(int candidates, long writtenDriverRows) =>
        candidates >= 0
        && (candidates <= SeekOuterRowCap
            || (candidates <= SeekOuterBufferCap && writtenDriverRows >= 0 && (long)candidates * SeekInnerRowsPerOuterRow <= writtenDriverRows));

    /// <summary>
    /// The prefix sources an ON conjunct that isn't a join-graph edge reads,
    /// when it can move to another step of an INNER chain: its value depends
    /// on nothing but the row it is handed (<see cref="BooleanExpression.ParallelSafe"/>
    /// — no subquery, which could read a source by a name this walk doesn't
    /// see, and no module or sequence call), and every column it names binds to
    /// one of <paramref name="prefix"/> or to an enclosing query. Null when it
    /// can't move, which keeps the written order.
    /// </summary>
    private static List<int>? SourcesReadByMovableConjunct(BooleanExpression conjunct, FromSource[] prefix)
    {
        if (!conjunct.ParallelSafe)
            return null;
        List<int> read = [];
        var movable = true;
        conjunct.VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
        {
            if (!movable)
                return;
            switch (ResolvesLocally(prefix, name))
            {
                case null:
                    movable = false;
                    break;
                case true:
                    var source = FindSourceColumn(prefix, name).SourceIndex;
                    if (!read.Contains(source))
                        read.Add(source);
                    break;
            }
        }));
        return movable ? read : null;
    }

    /// <summary>
    /// The source a CROSS step starts the next connected component from: the
    /// unplaced one the seek narrowed hardest, else the first-written unplaced
    /// one.
    /// </summary>
    private static int NextComponentStart(int[] placedAt, int[]? seekedCandidates)
    {
        var start = -1;
        for (var i = 0; i < placedAt.Length; i++)
        {
            if (placedAt[i] >= 0)
                continue;
            if (start < 0)
                start = i;
            if (seekedCandidates is not null && seekedCandidates[i] >= 0
                && (seekedCandidates[start] < 0 || seekedCandidates[i] < seekedCandidates[start]))
            {
                start = i;
            }
        }

        return start;
    }

    /// <summary>
    /// One ON equi-conjunct read as an undirected edge of the join graph: the
    /// two <b>distinct</b> FROM sources it equates and the bare column reference
    /// it reads from each. The conjunct rides along so the reorder can re-attach
    /// it to whichever step completes the pair.
    /// </summary>
    private sealed class JoinEdge(
        int leftSource, Reference leftColumn, int rightSource, Reference rightColumn, BooleanExpression conjunct, bool computed = false)
    {
        public readonly int LeftSource = leftSource;
        public readonly Reference LeftColumn = leftColumn;
        public readonly int RightSource = rightSource;

        /// <summary>Whether the right side is an expression (<see cref="TryExtractComputedEdge"/>), <see cref="RightColumn"/> then only one it reads.</summary>
        public readonly bool Computed = computed;

        public readonly Reference RightColumn = rightColumn;
        public readonly BooleanExpression Conjunct = conjunct;
    }

    /// <summary>
    /// Recognizes an ON conjunct of the form <c>sourceA.col = sourceB.col</c>
    /// between two different FROM sources — the level-independent counterpart of
    /// <see cref="TryExtractEquiKey"/>, which classifies relative to one join
    /// level. Anything else (a single-source filter, a non-equality, a
    /// computed operand, a key pair the runtime <c>=</c> couldn't promote) is no
    /// edge, and rides along only if <see cref="SourcesReadByMovableConjunct"/>
    /// lets it move.
    /// </summary>
    private static bool TryExtractEquiEdge(BooleanExpression conjunct, FromSource[] sources, [NotNullWhen(true)] out JoinEdge? edge)
    {
        edge = null;
        if (!conjunct.TryGetEqualityOperands(out var a, out var b)
            || a is not Reference refA || b is not Reference refB)
        {
            return false;
        }

        var (sourceA, _) = FindSourceColumn(sources, refA.ReferencedName);
        var (sourceB, _) = FindSourceColumn(sources, refB.ReferencedName);
        if (sourceA < 0 || sourceB < 0 || sourceA == sourceB || !TryPromoteEquiKeyTypes(sources, refA, refB, out _))
            return false;

        edge = new JoinEdge(sourceA, refA, sourceB, refB, conjunct);
        return true;
    }

    /// <summary>
    /// <see cref="TryExtractEquiEdge"/> for a column equated with an expression
    /// over another source's row, <c>o.id = CAST(s.value AS int)</c>, which
    /// connects the two for the join order as a pair of columns does: a join
    /// from the computed side seeks the other by it.
    /// </summary>
    private static bool TryExtractComputedEdge(BooleanExpression conjunct, FromSource[] sources, BatchContext batch, [NotNullWhen(true)] out JoinEdge? edge)
    {
        edge = null;
        if (!conjunct.TryGetEqualityOperands(out var a, out var b) || SourcesReadByMovableConjunct(conjunct, sources) is not { Count: 2 })
            return false;
        var (column, computed) = a is Reference refA ? (refA, b) : (b as Reference, a);
        if (column is null || computed is Reference)
            return false;
        var own = FindSourceColumn(sources, column.ReferencedName).SourceIndex;
        List<(int Source, MultiPartName Name)> read = [];
        computed.VisitColumnReferences(name => read.Add((FindSourceColumn(sources, name).SourceIndex, name)));
        if (own < 0 || read.Count == 0 || read[0].Source < 0 || read[0].Source == own || read.Exists(one => one.Source != read[0].Source)
            || !TryPromoteComputedKeyTypes(computed, column, sources, batch, out _))
        {
            return false;
        }
        edge = new JoinEdge(own, column, read[0].Source, new Reference(read[0].Name), conjunct, computed: true);
        return true;
    }

    private static bool ConnectsToPlacedSources(List<JoinEdge> edges, int[] placedAt, int candidate)
    {
        foreach (var edge in edges)
        {
            if ((edge.LeftSource == candidate && placedAt[edge.RightSource] >= 0)
                || (edge.RightSource == candidate && placedAt[edge.LeftSource] >= 0))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether joining <paramref name="candidate"/> to the already-placed
    /// sources can only match each driving row at most once — true when the
    /// candidate's own columns in the connecting equi-conjuncts cover every key
    /// column of one of its unique keys (a PRIMARY KEY / UNIQUE constraint, or
    /// an enabled unfiltered unique index). Such a step leaves the driving row
    /// count unchanged, which is what keeps a deep chain inside
    /// <see cref="SeekOuterRowCap"/> long enough to seek every link.
    /// </summary>
    private static bool JoinPreservesRowCount(FromSource[] sources, List<JoinEdge> edges, int[] placedAt, int candidate)
    {
        var source = sources[candidate];
        if (source.BackingTable is not { } table)
            return false;

        var ordinals = new HashSet<int>();
        foreach (var edge in edges)
        {
            var own = edge.LeftSource == candidate && placedAt[edge.RightSource] >= 0 ? edge.LeftColumn
                : edge.RightSource == candidate && placedAt[edge.LeftSource] >= 0 && !edge.Computed ? edge.RightColumn
                : null;
            if (own is not null && TryIdentifyIndexableColumn(source, own, out var ordinal))
                _ = ordinals.Add(ordinal);
        }

        if (ordinals.Count == 0)
            return false;
        foreach (var key in table.KeyConstraints)
        {
            if (KeyColumnsCovered(key.StorageOrdinals, ordinals))
                return true;
        }

        foreach (var index in table.Indexes)
        {
            if (index.IsUnique && !index.IsDisabled && index.Filter is null && KeyColumnsCovered(index.KeyStorageOrdinals, ordinals))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the WHERE conjuncts pin every key column of one of
    /// <paramref name="table"/>'s unique keys, read through
    /// <paramref name="source"/>, to a single row-independent
    /// value — the singleton lookup real answers without starting the rest
    /// of its plan, so a startup constant (see
    /// <see cref="ConstantFolding.CollectStartupConstants"/>) raises there
    /// only once the lookup finds its row: <c>SELECT 1/0 FROM t WHERE pk =
    /// 99</c> answers no rows where <c>pk IN (98, 99)</c> raises (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// <paramref name="keyEqualities"/> is each key column's first equality,
    /// whose value the lookup converts to seek with: <c>id = 'x'</c> over an
    /// empty table is Msg 245, <c>id = 9 AND v = 'x'</c> no row (probed
    /// 2026-12-30 against SQL Server 2025). With <paramref name="byOuterRow"/>
    /// an enclosing query's column pins a key too, as in <c>NOT EXISTS (SELECT
    /// 1 FROM e WHERE e.id = h.id AND e.st = 'x')</c>. Given
    /// <paramref name="types"/>, an equality counts only where it compares the
    /// column as the key does (<see cref="ComparesAsKeyed"/>).
    /// </remarks>
    private static bool PinsUniqueKey(HeapTable table, FromSource source, List<BooleanExpression> excluders, out List<BooleanExpression> keyEqualities, bool byOuterRow = false, (BatchContext Batch, Func<MultiPartName, SqlType> Resolve)? types = null)
    {
        keyEqualities = [];
        var conjuncts = new List<BooleanExpression>();
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        var ordinals = new HashSet<int>();
        var equalities = new List<(int Ordinal, BooleanExpression Equality)>();
        foreach (var excluder in conjuncts)
        {
            if (excluder.TryGetEqualityOperands(out var left, out var right)
                && (TryExtractColumnAndValue(source, left, right, allowCorrelatedColumnValue: byOuterRow, planSources: null, out var ordinal, out var value)
                    || TryExtractColumnAndValue(source, right, left, allowCorrelatedColumnValue: byOuterRow, planSources: null, out ordinal, out value))
                && (types is not var (batch, resolve) || ComparesAsKeyed(source.StoredSchema[ordinal].Type, value, batch, resolve))
                && ordinals.Add(ordinal))
            {
                equalities.Add((ordinal, excluder));
            }
        }

        if (ordinals.Count == 0)
            return false;
        int[]? pinned = null;
        foreach (var key in table.KeyConstraints)
        {
            if (pinned is null && !key.IsDisabled && KeyColumnsCovered(key.StorageOrdinals, ordinals))
                pinned = key.StorageOrdinals;
        }

        foreach (var index in table.Indexes)
        {
            if (pinned is null && index.IsUnique && !index.IsDisabled && index.Filter is null && KeyColumnsCovered(index.KeyStorageOrdinals, ordinals))
                pinned = index.KeyStorageOrdinals;
        }

        if (pinned is null)
            return false;
        foreach (var (ordinal, equality) in equalities)
        {
            if (pinned.Contains(ordinal))
                keyEqualities.Add(equality);
        }
        return true;
    }

    /// <summary>
    /// Whether a single-table UPDATE / DELETE over <paramref name="table"/>
    /// starts its plan the way a table-reading SELECT does, evaluating its
    /// runtime constants before any row: not under a WHERE settled
    /// never-TRUE, and not for a unique-key singleton lookup (see
    /// <see cref="PinsUniqueKey"/>) — probed 2026-09-26 against SQL Server
    /// 2025, where <c>UPDATE t SET v = 1/0 WHERE pk = 99</c> affects nothing
    /// and <c>… WHERE id = 99</c> over a heap raises.
    /// </summary>
    internal static bool MutationPlanStarts(HeapTable table, BooleanExpression? where) =>
        where is null || (!where.IsNeverTrue && BuildBaseTableSeekSource(table) is var source
            && !PinsUniqueKey(table, source, [where], out _) && !ContradictsItself([source], [], [where]));

    private static bool KeyColumnsCovered(int[] keyOrdinals, HashSet<int> available)
    {
        if (keyOrdinals.Length == 0)
            return false;
        foreach (var ordinal in keyOrdinals)
        {
            if (!available.Contains(ordinal))
                return false;
        }

        return true;
    }

    // Records `column = stableValue` for an indexable, non-LOB column of THIS
    // source. No evaluation happens here — only the value-side expression is
    // captured; it's run lazily (and once) when a prefix actually selects it.
    private static bool TryRecordColumnEquality(
        FromSource source, Expression columnSide, Expression valueSide, Dictionary<int, Expression[]> equalities,
        bool allowCorrelatedColumnValue, FromSource[]? planSources = null)
        => TryIdentifyIndexableColumn(source, columnSide, out var storageOrdinal)
            && IsStableValueSide(valueSide, source, allowCorrelatedColumnValue, planSources)
            && equalities.TryAdd(storageOrdinal, [valueSide]);

    // Records `column IN (v1, v2, ...)` (or the equivalent OR-of-equalities)
    // for one indexable, non-LOB column of THIS source — every pair in the
    // family must put the column on one side and a stable value on the other,
    // and they must all agree on the column. Order within the family is
    // preserved; duplicates aren't deduplicated (a row matches at most one
    // probe per column anyway, so duplicate probes just waste a hash lookup).
    private static bool TryRecordEqualityFamily(
        FromSource source,
        List<(Expression Left, Expression Right)> family,
        Dictionary<int, Expression[]> equalities,
        bool allowCorrelatedColumnValue,
        FromSource[]? planSources = null)
    {
        if (family.Count == 0)
            return false;

        int? targetStorageOrdinal = null;
        var values = new Expression[family.Count];
        for (var i = 0; i < family.Count; i++)
        {
            var (left, right) = family[i];
            if (!TryExtractColumnAndValue(source, left, right, allowCorrelatedColumnValue, planSources, out var ord, out var value)
                && !TryExtractColumnAndValue(source, right, left, allowCorrelatedColumnValue, planSources, out ord, out value))
            {
                return false;
            }
            if (targetStorageOrdinal is { } existing && existing != ord)
                return false;
            targetStorageOrdinal = ord;
            values[i] = value;
        }

        return equalities.TryAdd(targetStorageOrdinal!.Value, values);
    }

    private static bool TryExtractColumnAndValue(
        FromSource source,
        Expression columnSide,
        Expression valueSide,
        bool allowCorrelatedColumnValue,
        FromSource[]? planSources,
        out int storageOrdinal,
        [NotNullWhen(true)] out Expression? value)
    {
        if (TryIdentifyIndexableColumn(source, columnSide, out storageOrdinal)
            && IsStableValueSide(valueSide, source, allowCorrelatedColumnValue, planSources))
        {
            value = valueSide;
            return true;
        }
        value = null;
        return false;
    }

    private static bool TryIdentifyIndexableColumn(FromSource source, Expression candidate, out int storageOrdinal)
    {
        storageOrdinal = -1;
        if (candidate is not Reference columnRef)
            return false;
        var (columnSource, columnIndex) = FindSourceColumn([source], columnRef.ReferencedName);
        if (columnSource != 0)
            return false;
        var ord = source.StorageOrdinals is { } ordinals ? ordinals[columnIndex] : columnIndex;
        if (ord < 0 || source.StoredSchema[ord].Type.IsLob)
            return false;
        storageOrdinal = ord;
        return true;
    }

    // Picks the index / key whose leading key-column prefix is the longest run
    // of equality columns with usable (non-NULL, collation-compatible, cleanly
    // promoting) probe values, and seeks on that whole prefix. Probe components
    // are evaluated at most once per column via the local memo. When a column
    // is bound to an IN-list / OR-equality family, every probe expands across
    // the cartesian product of selected columns — `a IN (1,2) AND b = 3` fires
    // two probes against the (a,b) composite cache, `a IN (1,2) AND b IN (3,4)`
    // fires four. A single per-column NULL is skipped silently (never equal
    // under <c>=</c>); if EVERY probe in a column collapses to NULL the column
    // declines and the prefix stops there.
    private static bool TrySeekByLongestPrefix(
        FromSource source,
        HeapTable table,
        DataLockPlan plan,
        BatchContext batch,
        long? snapshotXid,
        Func<MultiPartName, SqlValue>? outerResolver,
        Dictionary<int, Expression[]> equalities,
        Dictionary<int, RangeBoundExprs> bounds,
        RowLockQualifier? qualifier,
        List<BooleanExpression>? spanGate,
        out IEnumerable<byte[]> seekRows,
        out int width,
        out bool rangeExtended,
        out int candidateCount,
        out int[]? keyed)
    {
        var listedAt = Volatile.Read(ref table.Heap.MutationGeneration);
        if (!TryComputeEqualityCandidates(source, table, batch, outerResolver, equalities, bounds, out var candidates, out width, out rangeExtended, out var seeks, out keyed, out var order, spanGate, orRange: true))
        {
            seekRows = [];
            candidateCount = -1;
            return false;
        }

        candidateCount = candidates.Count;
        seekRows = snapshotXid is { } sx
            ? MaterializeSnapshotCandidates(table, batch, sx, candidates, ColumnsSoughtBy(equalities, bounds), seeks, plan.WriteTargetAddresses)
            : ReadSeek(table, batch, plan, candidates, qualifier, seeks, new SeekListing(source, outerResolver, equalities, bounds, order, listedAt));
        return true;
    }

    /// <summary>
    /// How a locking seek listed its rows, for it to go by once something
    /// writes them (<see cref="SeekRest"/>): the equalities and bounds it
    /// probed, the bounds alone for a range seek, or none for a scan. A value rather than the
    /// closures it stands for, which every seek allocated to cover a read
    /// almost none of them makes.
    /// </summary>
    private readonly struct SeekListing(
        FromSource? source, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, Expression[]>? equalities, Dictionary<int, RangeBoundExprs>? bounds,
        ClusteredScan.SeekOrder order, long listedAt, List<BooleanExpression>? conjuncts = null, NullSeek? nulls = null)
    {
        private readonly FromSource? source = source;
        private readonly Func<MultiPartName, SqlValue>? outerResolver = outerResolver;
        private readonly Dictionary<int, Expression[]>? equalities = equalities;
        private readonly Dictionary<int, RangeBoundExprs>? bounds = bounds;

        /// <summary>The order the rows are listed in.</summary>
        public readonly ClusteredScan.SeekOrder Order = order;

        /// <summary>The heap's <see cref="Heap.MutationGeneration"/> ahead of the listing.</summary>
        public readonly long ListedAt = listedAt;

        /// <summary>The nonclustered index the rows were listed by, when it carries every column the query reads (<see cref="AnsweredBy"/>); null otherwise.</summary>
        public KeyLockGroup? IndexAlone(HeapTable table, BatchContext batch) =>
            this.source is { } read && this.Order.NonclusteredLocks(table) is { } index && AnsweredBy(read, table, batch, index) ? index : null;

        /// <summary>The columns the rows were listed by (<see cref="ColumnsSoughtBy"/>), or every one for a union of seeks.</summary>
        public ulong SoughtBy => conjuncts is not null || this.bounds is null ? ulong.MaxValue : ColumnsSoughtBy(this.equalities, this.bounds);

        /// <summary>The listing of a scan of <paramref name="table"/>, every row of it in its clustered key's order.</summary>
        public static SeekListing OfScan(HeapTable table) =>
            new(null, null, null, null, new([], thenClustered: true, unplaced: 0), table.Heap.JournaledGeneration());

        /// <summary>The rows listed again, as they stand, in a list of the caller's own.</summary>
        public List<(int Page, int Slot)> Again(HeapTable table, BatchContext batch)
        {
            if (nulls is not null)
            {
                var standing = nulls.Addresses();
                var unplaced = ClusteredScan.OrderAsScanned(table, standing);
                return unplaced == 0 ? standing : standing[..^unplaced];
            }
            if (conjuncts is not null)
            {
                if (TryComputeUnionCandidates(this.source!, table, batch, this.outerResolver, conjuncts, allowCorrelatedColumnValue: false, planSources: null, out var united, out _))
                {
                    var unplaced = ClusteredScan.OrderAsScanned(table, united);
                    return unplaced == 0 ? united : united[..^unplaced];
                }
                return ClusteredScan.InPlace(table, this.Order.PlacesIn(table), this.Finds(table, batch));
            }
            if (this.source is null || this.bounds is null)
                return [.. ClusteredScan.Addresses(table)];
            if (this.equalities is { } equalities)
            {
                if (TryComputeEqualityCandidates(this.source, table, batch, this.outerResolver, equalities, this.bounds, out var found, out _, out _, out _, out _, out var read, byKey: this.Order.IndexOrdinals))
                    return read.Placed(found);
            }
            else if (TryComputeRangeCandidates(this.source, table, batch, this.outerResolver, this.bounds, out var inRange, out var order, judgeCover: true, judgeSpan: false))
            {
                return order.Placed(inRange);
            }
            // No seek to list them by any more, which isn't to say no rows.
            return ClusteredScan.InPlace(table, this.Order.PlacesIn(table), this.Finds(table, batch));
        }

        /// <summary>The keys among which are all the seek lists, where they are known (<see cref="SoughtBy"/>).</summary>
        public SoughtKeys? Sought(BatchContext batch) =>
            conjuncts is not null || this.bounds is null ? null : SoughtBy(this.source!, batch, this.outerResolver, this.equalities, this.bounds);

        /// <summary>What a row's image has to hold for the seek to list it.</summary>
        public Func<byte[], bool> Finds(HeapTable table, BatchContext batch) =>
            nulls is not null ? nulls.Finds
            : conjuncts is not null ? UnionMatcher(this.source!, table, batch, this.outerResolver, conjuncts)
            : this.bounds is null ? static _ => true
            : this.equalities is { } equalities ? EqualityMatcher(table, batch, this.outerResolver, equalities)
            : RangeMatcher(table, batch, this.outerResolver, this.bounds);
    }

    /// <summary>An <see cref="BatchContext.OwnWriteView"/> to hold in a field that is read alone.</summary>
    private sealed class OwnWriteReader(HeapTable table, BatchContext batch)
    {
        private BatchContext.OwnWriteView view = new(batch, table);

        /// <summary>Whether another request of the statement's transaction has written the row since the statement began, and how that found it: null where it wasn't there.</summary>
        public bool TryRead((int Page, int Slot) address, out byte[]? found) => this.view.TryRead(batch, table, address, out found);
    }

    /// <summary>
    /// What a locking seek goes by, beside the rows it listed, once others
    /// write the table: real's reads the index as it goes, so it meets a key
    /// deleted under a transaction still open where it stood, and waits there,
    /// and a row inserted ahead of it, while nothing at or behind its position
    /// is read again. Kept apart from the listing, and merged with it by place:
    /// the keys such transactions had taken away as the rows were listed, and
    /// the rows inserted since, off the heap's seek journal, a key put back
    /// among them wherever its row went.
    /// </summary>
    private sealed class SeekRest(HeapTable table, BatchContext batch, SeekListing listing, bool waits, (Heap.WalkReach Reach, (int Page, int Slot) To)? walked = null)
    {
        private readonly ClusteredScan.SeekPlaces places = listing.Order.PlacesIn(table);
        private readonly Func<byte[], bool> finds = listing.Finds(table, batch);
        private readonly (int[] Ordinals, SqlType[] Commons)? identity = BatchContext.RowIdentityKey(table) is { } key && HoldsUniqueKey(table, [.. key.Ordinals]) ? key : null;
        private SortedSet<(SqlValue[] Place, (int Page, int Slot) Address)>? apart;
        private readonly HashSet<(int Page, int Slot)> moved = [];

        // The keys of rows read whose place no longer says so: one read where
        // it wasn't listed, and one deleted since.
        private readonly HashSet<SqlValueKey> read = [];
        private readonly OwnWriteReader own = new(table, batch);
        private bool? onePerPlace;
        private bool gathered;
        private long changed;
        private bool keepsJournal;
        private int listings;

        /// <summary>Lets go of the journal it had the heap keep.</summary>
        public void End()
        {
            if (this.keepsJournal)
                table.Heap.EndSeekJournalWindow();
        }

        /// <summary>Notes a row read, the listings since the last having led to it.</summary>
        public void NoteProgress() => this.listings = 0;

        /// <summary>The heap's generation it has taken the writes in through.</summary>
        public long Known = listing.ListedAt;

        /// <summary>Whether the rows are to be listed again: the journal no longer holds every write since they were.</summary>
        public bool ListsAgain;

        /// <summary>
        /// Takes in what was written since it last did, for a seek that has
        /// read <paramref name="seen"/>, <paramref name="last"/> the last of
        /// them in its place.
        /// </summary>
        /// <remarks>
        /// The keys in flight are gathered ahead of the journal: a transaction
        /// that ends between the two has journaled all it wrote by then.
        /// </remarks>
        public void CatchUp(HashSet<(int, int)> seen, (byte[] Image, (int Page, int Slot) Address)? last)
        {
            // Ahead of the journal, which then holds every change counted.
            this.changed = Volatile.Read(ref table.Heap.RowsChanged);
            if (waits && !this.gathered)
            {
                this.gathered = true;
                if (table.HoldsSupersededRows)
                {
                    foreach (var (address, superseded) in table.SupersededRows(batch.Connection.LockOwner, listing.Sought(batch)))
                    {
                        foreach (var image in superseded)
                            this.SetApart(image, address, seen, last);
                    }
                }
            }
            if (this.ListsAgain || table.Heap.SettledGeneration() == this.Known)
                return;
            table.Heap.KeepSeekJournalAWhile(ref this.keepsJournal);
            if (table.Heap.SnapshotSeekJournalSince(this.Known, out var current) is not { } writes)
            {
                // Listed again time after time without a row read, it reads the
                // next as last listed, and then asks again.
                this.ListsAgain = ++this.listings <= Simulation.MaxTargetWalks;
                return;
            }
            this.Known = current;
            foreach (var write in writes)
            {
                var address = (write.Page, write.Slot);
                // Another request's of the seek's own transaction: the row reads
                // as the statement found it, where it was listed, if at all.
                if (this.own.TryRead(address, out _))
                    continue;
                switch (write.Kind)
                {
                    case Heap.SeekJournalKind.Insert:
                        this.SetApart(write.NewImage!, address, seen, last);
                        break;
                    case Heap.SeekJournalKind.Delete when seen.Contains(address):
                        this.NoteRead(write.OldImage!);
                        break;
                    case Heap.SeekJournalKind.Update when this.places.Compare(this.places.Of(write.OldImage!), this.places.Of(write.NewImage!)) != 0:
                        _ = this.moved.Add(address);
                        this.SetApart(write.NewImage!, address, seen, last);
                        break;
                    // Come into what the seek looks for with its place unchanged,
                    // the places going by another key: listed with an open
                    // change that had it out of there, it was left out.
                    case Heap.SeekJournalKind.Update when !this.finds(write.OldImage!):
                        this.SetApart(write.NewImage!, address, seen, last);
                        break;
                }
            }
        }

        private void SetApart(byte[] image, (int Page, int Slot) address, HashSet<(int, int)> seen, (byte[] Image, (int Page, int Slot) Address)? last)
        {
            if (!seen.Contains(address) && this.finds(image) && this.IsAhead(image, address, last))
            {
                var added = (Place: this.places.Of(image), Address: address);
                this.apart ??= new(Comparer<(SqlValue[] Place, (int Page, int Slot) Address)>.Create(this.Compare));
                if (this.apart.Add(added) && (this.next is not var (place, at) || this.Compare(added, (place, at)) < 0))
                    this.next = null;
            }
        }

        // The first of the rows set apart, while known, and how far into the
        // list the rows all come ahead of that one.
        private (SqlValue[] Place, (int Page, int Slot) Address)? next;
        private (List<(int Page, int Slot)>? List, int Through) ahead;

        private int Compare((SqlValue[] Place, (int Page, int Slot) Address) x, (SqlValue[] Place, (int Page, int Slot) Address) y) =>
            this.places.Compare(x.Place, y.Place) is var compared && compared != 0 ? compared : x.Address.CompareTo(y.Address);

        // Whether the walk of the heap this read goes on from passed the row, one
        // that came in since behind it having a slot the walk never saw.
        private bool WasWalked((int Page, int Slot) address) => walked is var (reach, to) && address.CompareTo(to) <= 0 && reach.Covers(address);

        // Whether the seek has yet to come to a row standing so. Of the rows
        // sharing a clustered key, any it hasn't read counts as such till it has
        // left the key: real gives a row that comes to a key, or has its key
        // assigned, the last place there, and the list has them by an order
        // (Heap.Uniquifiers) that neither an image nor an address tells.
        private bool IsAhead(byte[] image, (int Page, int Slot) address, (byte[] Image, (int Page, int Slot) Address)? last)
        {
            return !this.WasRead(image) && this.IsAhead(this.places.Of(image), address, last);
        }

        private bool IsAhead(SqlValue[] place, (int Page, int Slot) address, (byte[] Image, (int Page, int Slot) Address)? last)
        {
            if (last is not var (image, at))
                return true;
            if (!ReferenceEquals(this.reached.Image, image))
                this.reached = (image, this.places.Of(image));
            var compared = this.places.Compare(place, this.reached.Place);
            return compared > 0 || (compared == 0 && !this.OnePerPlace && (this.places.TiesByAddress ? address.CompareTo(at) > 0 : !this.WasWalked(address)));
        }

        // The last row read, and its place.
        private (byte[]? Image, SqlValue[] Place) reached = (null, []);

        /// <summary>Whether <paramref name="image"/> carries the key of a row <see cref="NoteRead">read</see>.</summary>
        public bool WasRead(byte[] image) => this.read.Count != 0 && this.TryReadIdentity(image, out var key) && this.read.Contains(key);

        // Whether no two rows have one place, whatever their addresses.
        private bool OnePerPlace => this.onePerPlace ??= HoldsUniqueKey(table, [.. this.places.Ordinals]);

        private bool TryReadIdentity(byte[] image, out SqlValueKey key)
        {
            key = default;
            return this.identity is var (ordinals, commons) && HeapSeekCache.TryComputeKey(image, ordinals, commons, table.StoredColumns, table.Heap, out key);
        }

        /// <summary>Notes the key of <paramref name="image"/>, read, as one not to be met again.</summary>
        public void NoteRead(byte[] image)
        {
            if (this.TryReadIdentity(image, out var key))
                _ = this.read.Add(key);
        }

        /// <summary>Takes back <see cref="NoteRead"/> of a row that was lost to the statement reading it.</summary>
        public void Forget(byte[] image)
        {
            if (this.TryReadIdentity(image, out var key))
                _ = this.read.Remove(key);
        }

        /// <summary>
        /// Whether the row read of <paramref name="address"/> as
        /// <paramref name="image"/> stands where the seek came to it: where it
        /// was listed, or, <paramref name="takenApart"/>, set apart. One moved
        /// since is met in its new place, set apart there unless that is behind.
        /// </summary>
        public bool StandsWhereMet((int Page, int Slot) address, byte[] image, bool takenApart, HashSet<(int, int)> seen, (byte[] Image, (int Page, int Slot) Address)? last)
        {
            if (takenApart ? this.places.Compare(this.places.Of(image), this.taken) == 0 : !this.moved.Contains(address))
                return true;
            _ = seen.Remove(address);
            this.SetApart(image, address, seen, last);
            return false;
        }

        // How often two rows are compared again for a write meanwhile.
        private const int MostLooks = 1000;

        // The place of the row taken last.
        private SqlValue[] taken = [];

        /// <summary>
        /// Whether the listed row goes first only for being gone when it was
        /// looked at: its delete undone since, it is to wait for its turn.
        /// </summary>
        public bool WasGone;

        /// <summary>
        /// Takes the next of the rows set apart that comes ahead of the one
        /// listed at <paramref name="position"/>, if any does. A listed one gone
        /// or moved from its place goes first, whatever its place was, and so
        /// does one while others write too fast to tell.
        /// </summary>
        public bool TryTake(
            List<(int Page, int Slot)> listed, int position, HashSet<(int, int)> seen, (byte[] Image, (int Page, int Slot) Address)? last, out (int Page, int Slot) address)
        {
            address = default;
            this.WasGone = false;
            if (this.next is not null && ReferenceEquals(this.ahead.List, listed) && position < this.ahead.Through)
                return false;
            var tries = 0;
            while (this.apart is { Count: > 0 } rows)
            {
                if (this.next is null)
                    (this.next, this.ahead) = (rows.Min, default);
                var next = this.next.Value;
                if (position < listed.Count && !seen.Contains(next.Address))
                {
                    var at = listed[position];
                    if (!this.own.TryRead(at, out var image))
                        image = table.Heap.ReadLiveRow(at.Page, at.Slot);
                    // The image may be of a write since, place and all, which
                    // may yet be undone.
                    if (this.MayHaveMoved && ++tries < MostLooks)
                    {
                        this.CatchUp(seen, last);
                        if (this.ListsAgain)
                            break;
                        continue;
                    }
                    this.WasGone = image is null;
                    if (tries == MostLooks || image is null || this.moved.Contains(at))
                        break;
                    if (this.Compare((this.places.Of(image), at), next) <= 0)
                    {
                        this.ahead = (listed, this.Through(listed, position, next));
                        break;
                    }
                }
                _ = rows.Remove(next);
                this.next = null;
                if (seen.Contains(next.Address) || !this.IsAhead(next.Place, next.Address, last))
                    continue;
                (this.taken, address) = next;
                return true;
            }
            return false;
        }

        // Whether a row looked at just now may be another than at the last catch-up.
        private bool MayHaveMoved => Volatile.Read(ref table.Heap.RowsChanged) != this.changed;

        // How far into the list, sorted as it is, the rows from the one at
        // `position` on come ahead of `next`: to the first that doesn't, or
        // can't be said to for being gone or moved, looked for in steps
        // twice as long each time and then between the last two.
        private int Through(List<(int Page, int Slot)> listed, int position, (SqlValue[] Place, (int Page, int Slot) Address) next)
        {
            var (low, step) = (position, 1);
            while (low + step < listed.Count && ComesAhead(listed[low + step]))
            {
                low += step;
                step *= 2;
            }
            var high = Math.Min(low + step, listed.Count);
            while (high - low > 1)
            {
                var middle = low + ((high - low) / 2);
                if (ComesAhead(listed[middle]))
                    low = middle;
                else
                    high = middle;
            }
            // Unless a write since may have moved one looked at.
            return this.MayHaveMoved ? position : low + 1;

            bool ComesAhead((int Page, int Slot) at) =>
                !this.moved.Contains(at) && (this.own.TryRead(at, out var image) ? image : table.Heap.ReadLiveRow(at.Page, at.Slot)) is { } row
                && this.Compare((this.places.Of(row), at), next) <= 0;
        }

        /// <summary>
        /// <see cref="BatchContext.TouchRowForRead"/> of the row at
        /// <paramref name="address"/>, met and not yet read, whose writer may
        /// write more rows before it ends than the journal keeps by itself.
        /// </summary>
        public bool Touch((int Page, int Slot) address, in DataLockPlan plan, HashSet<(int, int)> seen, (byte[] Image, (int Page, int Slot) Address)? last)
        {
            table.Heap.KeepSeekJournal();
            try
            {
                var waits = batch.Connection.LockOwner.LockWaits;
                if (!batch.TouchRowForRead(table, address.Page, address.Slot, plan))
                    return false;
                if (batch.Connection.LockOwner.LockWaits != waits)
                {
                    _ = seen.Remove(address);
                    this.CatchUp(seen, last);
                    _ = seen.Add(address);
                }
                return true;
            }
            finally
            {
                table.Heap.LetGoOfSeekJournal();
            }
        }

        /// <summary>Waits for whoever deleted the row at <paramref name="address"/>, as <see cref="Touch"/> does; false when it is gone for good.</summary>
        public bool AwaitDelete((int Page, int Slot) address, in DataLockPlan plan, HashSet<(int, int)> seen, (byte[] Image, (int Page, int Slot) Address)? last)
        {
            table.Heap.KeepSeekJournal();
            try
            {
                if (!batch.AwaitRowRewriter(table, address, plan) && !batch.MayComeBack(table, address))
                    return false;
                this.CatchUp(seen, last);
                return true;
            }
            finally
            {
                table.Heap.LetGoOfSeekJournal();
            }
        }

        /// <summary>
        /// The rows as they stand, listed again: those the seek has yet to come
        /// to, a row not among them for being moved behind it since it was
        /// listed. The journal is kept meanwhile, for the writes that land to be
        /// taken in after, or beside a steady writer the next listing would be
        /// due at once.
        /// </summary>
        public List<(int Page, int Slot)> ListAgain(HashSet<(int, int)> seen, (byte[] Image, (int Page, int Slot) Address)? last)
        {
            var heap = table.Heap;
            this.ListsAgain = this.gathered = false;
            this.apart = null;
            this.next = null;
            this.moved.Clear();
            heap.KeepSeekJournal();
            try
            {
                this.Known = heap.JournaledGeneration();
                var rows = listing.Again(table, batch);
                // What another request of the seek's own transaction has written
                // stands where the statement found it, if it did.
                if (batch.OwnWritesOf(table) is { } written)
                {
                    _ = rows.RemoveAll(address => this.own.TryRead(address, out _));
                    foreach (var (address, found) in written.Found(heap))
                        this.SetApart(found, address, seen, last);
                }
                // One gone by now has no place to be judged by, and is met by the
                // place it had, or not at all: gathered while its delete is open,
                // and journaled once that is undone.
                _ = rows.RemoveAll(address => seen.Contains(address)
                    || heap.ReadLiveRow(address.Page, address.Slot) is not { } image || !this.IsAhead(image, address, last));
                heap.KeepSeekJournalAWhile(ref this.keepsJournal);
                batch.ThrowIfCancelled();
                return rows;
            }
            finally
            {
                heap.LetGoOfSeekJournal();
            }
        }
    }

    // The seek's counterpart of BatchContext.AwaitUncommittedDeletes: waits out
    // another session's uncommitted delete of a row the seek's equalities would
    // have found, which the cache no longer lists — real's seek lands on that
    // key's lock and waits (probed 2026-09-26 against SQL Server 2025). A row
    // matches when every equality column's value in its pre-delete image equals
    // one of that column's probes (EqualityMatcher).
    private static bool AwaitUncommittedDeletesMatching(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, Expression[]> equalities) =>
        OtherSessionsDeletedRows(table, batch, SoughtBy(source, batch, outerResolver, equalities, bounds: null)) is { } deleted && AwaitDeletesMatching(table, batch, outerResolver, equalities, deleted);

    // The waits of AwaitUncommittedDeletesMatching once there are deletes to
    // match, apart so the closure its resolver builds is allocated only then.
    private static bool AwaitDeletesMatching(
        HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, Expression[]> equalities,
        List<(byte[] Image, LockResource Lock)> deleted)
    {
        var matched = false;
        var finds = EqualityMatcher(table, batch, outerResolver, equalities);
        foreach (var (image, resource) in deleted)
        {
            if (finds(image))
            {
                _ = batch.AwaitRowWritersOf(table, resource);
                matched = true;
            }
        }
        return matched;
    }

    private static Func<byte[], bool> EqualityMatcher(HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, Expression[]> equalities)
    {
        var runtime = new RuntimeContext(name => outerResolver is not null ? outerResolver(name) : throw SimulatedSqlException.InvalidColumnName(name), batch);
        var probes = new List<(int Ordinal, SqlValue[] Values)>(equalities.Count);
        foreach (var (ordinal, expressions) in equalities)
            probes.Add((ordinal, Array.ConvertAll(expressions, expression => expression.Run(runtime))));
        return image => probes.TrueForAll(probe =>
        {
            var stored = RowDecoder.DecodeColumn(table.StoredColumns, image, probe.Ordinal, table.Heap);
            return Array.Exists(probe.Values, value => ProbeEquals(value, stored));
        });
    }

    private static bool ProbeEquals(SqlValue probe, SqlValue stored) =>
        !probe.IsNull && !stored.IsNull && ProbeCompare(stored, probe) == 0;

    /// <summary>
    /// A key or index as a seek reads it: by its first <paramref name="length"/>
    /// columns, each equated, and by a range on the next where it
    /// <paramref name="continues"/>.
    /// </summary>
    private readonly struct SoughtKey(int[] ordinals, int length, bool continues)
    {
        public readonly int[] Ordinals = ordinals;
        public readonly int Length = length;
        public readonly bool Continues = continues;
    }

    /// <summary>
    /// The one of <paramref name="others"/> a seek reads in place of
    /// <paramref name="chosen"/>, as real's statistics would tell it to: where
    /// that leaves many rows — the longest prefix may be a tenant and a flag
    /// most of the table shares — the one leaving fewest, if half as many or
    /// fewer, else null.
    /// </summary>
    /// <remarks>
    /// All are counted together, a little further each time, so that the
    /// narrowest is found for about what its own rows cost. An index no seek
    /// has read is laid out in the cache to be counted, which the floor keeps to
    /// what reading the rows a few hundred times costs. Nothing but the rows
    /// decides, so that a query run again over the same ones reads them the
    /// same way.
    /// </remarks>
    private static SoughtKey? NarrowestSeek(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, RangeBoundExprs> bounds,
        SoughtKey chosen, List<SoughtKey> others, Func<int, (SqlType Common, SqlValue[] Probes)?> resolve)
    {
        var cap = Math.Max(WeighedBucketRows, table.Heap.RowCount / WeighedBucketFraction);
        if (Count(chosen, cap) <= cap)
            return null;
        for (; cap < table.Heap.RowCount; cap *= 4)
        {
            SoughtKey? narrowest = null;
            var fewest = cap + 1;
            foreach (var other in others)
            {
                // The range seek gives way to the scan past its own share.
                var limit = other.Length == 0 && table.Heap.RowCount >= RangeSpanGateMinRows
                    ? Math.Min(fewest - 1, table.Heap.RowCount / RangeSpanGateDivisor)
                    : fewest - 1;
                if (limit >= 0 && Count(other, limit) is var rows && rows <= limit)
                    (narrowest, fewest) = (other, rows);
            }
            if (narrowest is not null)
                return Count(chosen, 2 * fewest) >= 2 * fewest ? narrowest : null;
            if (Count(chosen, cap) <= cap)
                return null;
        }
        return null;

        // The rows found, counted no further than one past the cap.
        int Count(SoughtKey key, int cap)
        {
            var (length, ordinals) = (key.Length, key.Ordinals[..(key.Continues ? key.Length + 1 : key.Length)]);
            var commons = new SqlType[ordinals.Length];
            var probes = new SqlValue[length][];
            for (var i = 0; i < length; i++)
                (commons[i], probes[i]) = resolve(ordinals[i])!.Value;
            var (hasLower, hasUpper, lowerInclusive, upperInclusive) = (false, false, true, true);
            SqlValue lower = default, upper = default;
            if (key.Continues)
            {
                var bound = bounds[ordinals[length]];
                switch (EvaluateRangeBounds(bound, source.StoredSchema[ordinals[length]].Type, batch, outerResolver, out commons[length], out hasLower, out lower, out hasUpper, out upper))
                {
                    case BoundEval.Null:
                        return 0;
                    case BoundEval.Decline when length == 0:
                        return int.MaxValue;
                    case BoundEval.Decline:
                        (ordinals, commons, hasLower, hasUpper) = (ordinals[..length], commons[..length], false, false);
                        break;
                    default:
                        (lowerInclusive, upperInclusive) = (!hasLower || bound.LowerInclusive, !hasUpper || bound.UpperInclusive);
                        break;
                }
            }
            var rows = 0;
            foreach (var tuple in length == 0 ? [[]] : CartesianProduct(probes))
            {
                rows += HeapSeekCache.For(table.Heap).Count(
                    table.Heap, source.StoredSchema, source.LobStore, ordinals, commons,
                    ComposeBound(tuple, hasLower, lower), lowerInclusive, ComposeBound(tuple, hasUpper, upper), upperInclusive, cap - rows,
                    Array.IndexOf(key.Ordinals, -1) < 0 ? key.Ordinals : null);
                if (rows > cap)
                    break;
            }
            return rows;
        }
    }

    // Computes the seek-narrowed (page, slot) candidate addresses for the longest
    // usable equality prefix across this table's keys / indexes — the address-only
    // core shared by the query path (TrySeekByLongestPrefix wraps it in the lock /
    // snapshot read materializer) and the mutation path (which materializes them as
    // live rewrite targets). Probe components evaluate at most once per column; see
    // TrySeekByLongestPrefix's doc for the prefix / cartesian rules. Returns false
    // (prefix length 0) when no column carries a usable probe.
    //
    // A stable range bound on the key column immediately after the equality
    // prefix EXTENDS the seek predicate one column further (`a = 1 AND b > 5`
    // against (a, b) seeks the (a, 5..] slice of the ordered view instead of
    // dragging a's whole bucket through the residual filter) — mirroring a real
    // index seek's predicate, which is an equality prefix plus at most one range
    // column, everything deeper residual. A whole unique key wins the index
    // choice, holding one row a probe at most, and the longest equality prefix
    // where none is equated, unless another index leaves far fewer rows
    // (NarrowestSeek); a range continuation only breaks ties. A bound
    // that fails to evaluate falls back to the pure equality seek; a NULL bound
    // seeks to empty (the range conjunct is UNKNOWN for every row, and it stays
    // in the residual WHERE).
    private static bool TryComputeEqualityCandidates(
        FromSource source,
        HeapTable table,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        Dictionary<int, Expression[]> equalities,
        Dictionary<int, RangeBoundExprs> bounds,
        out List<(int Page, int Slot)> candidates,
        out int width,
        out bool rangeExtended,
        out int seeks,
        out int[]? keyed,
        out ClusteredScan.SeekOrder order,
        List<BooleanExpression>? spanGate = null,
        int[]? byKey = null,
        bool orRange = false)
    {
        // With byKey, a read already begun is listed again by the index it
        // began by. With orRange, for a caller that goes on to a range seek,
        // a range leaving far fewer rows has it return false.
        // With spanGate holding the conjuncts of a read that may give way to
        // the scan, a bucket holding too much of the table to be worth
        // seeking returns false with width -1, which the caller reads as "scan".
        candidates = [];
        width = 0;
        rangeExtended = false;
        seeks = 0;
        keyed = null;
        order = default;

        // A column's probes once evaluated, by storage ordinal: a handful at
        // most, which a list scans faster than a dictionary is built.
        var resolved = new List<(int Ordinal, (SqlType Common, SqlValue[] Probes)? Component)>(equalities.Count);
        // A key column equated to NULL alone, which no row satisfies: an empty
        // seek, where nothing sought it and the whole table was read, once for
        // each NULL among the outer rows of a join or a correlated body.
        var nullSought = -1;

        var bestLen = 0;
        var bestContinues = false;
        var bestWhole = false;
        int[]? bestKey = null;
        Storage.Index? bestIndex = null;
        var bestClustered = false;

        // How many keys and indexes the equalities lead.
        var usable = 0;
        foreach (var key in table.KeyConstraints)
            Consider(key.StorageOrdinals, null, key.IsClustered, whole: true);
        foreach (var index in table.Indexes)
            Consider(index.KeyStorageOrdinals, index, index.IsClustered, whole: index is { IsUnique: true, Filter: null });
        if (nullSought >= 0)
        {
            // Its rows, none, still have an order, which the read asks for as
            // it looks over what others have written since.
            (width, seeks, keyed, order) = (1, 1, [nullSought], new([], thenClustered: true, unplaced: 0));
            return true;
        }

        if (bestLen == 0)
            return false;
        if (!bestWhole && byKey is null)
        {
            var ranged = orRange && bounds.Count != 0 ? FindRangeLeadingKey(table, bounds, out _) : null;
            if ((usable > 1 || ranged is not null) && !NamesIndex(source, out _) && !TakeNarrowest(ranged))
                return false;
        }

        var prefix = new int[bestLen];
        var commons = new SqlType[bestLen];
        var probesPerColumn = new SqlValue[bestLen][];
        for (var i = 0; i < bestLen; i++)
        {
            prefix[i] = bestKey![i];
            var (common, probes) = ResolveComponent(prefix[i])!.Value;
            commons[i] = common;
            probesPerColumn[i] = probes;
        }

        keyed = prefix;

        // What STATISTICS IO counts as scans: one per probed key, none for the
        // single lookup of a whole unique key or index, as real counts it.
        seeks = 1;
        foreach (var probes in probesPerColumn)
            seeks *= probes.Length;
        if (seeks == 1 && !bestContinues && bestKey!.Length == bestLen && bestIndex is null or { IsUnique: true })
            seeks = 0;

        // The chosen key in full: the seek lists its rows in that key's order.
        var chosenKey = bestKey!;
        if (!bestClustered)
            chosenKey = HintedTwin(source, table, chosenKey, batch);
        var widenTo = Array.IndexOf(chosenKey, -1) < 0 ? chosenKey : null;
        var oneProbe = Array.TrueForAll(probesPerColumn, static probes => probes.Length == 1);
        var keys = oneProbe && ClusteredScan.TurnsByRuns(table, chosenKey, pinned: bestLen) ? new List<SqlValueKey>() : null;
        var cache = HeapSeekCache.For(table.Heap);
        if (bestContinues)
        {
            var rangeOrdinal = bestKey![bestLen];
            var bound = bounds[rangeOrdinal];
            switch (EvaluateRangeBounds(bound, source.StoredSchema[rangeOrdinal].Type, batch, outerResolver,
                out var rangeCommon, out var hasLower, out var lowerValue, out var hasUpper, out var upperValue))
            {
                case BoundEval.Null:
                    // The range conjunct is UNKNOWN for every row — a valid
                    // empty seek, narrower than probing the equality prefix.
                    width = bestLen;
                    rangeExtended = true;
                    return true;
                case BoundEval.Value:
                    var extendedPrefix = new int[bestLen + 1];
                    Array.Copy(prefix, extendedPrefix, bestLen);
                    extendedPrefix[bestLen] = rangeOrdinal;
                    var extendedCommons = new SqlType[bestLen + 1];
                    Array.Copy(commons, extendedCommons, bestLen);
                    extendedCommons[bestLen] = rangeCommon;
                    foreach (var tuple in CartesianProduct(probesPerColumn))
                    {
                        candidates.AddRange(cache.PrefixRangeSeek(
                            table.Heap, source.StoredSchema, source.LobStore, extendedPrefix, extendedCommons,
                            ComposeBound(tuple, hasLower, lowerValue), !hasLower || bound.LowerInclusive,
                            ComposeBound(tuple, hasUpper, upperValue), !hasUpper || bound.UpperInclusive, widenTo, keys));
                    }

                    order = OrderByLocator(candidates);
                    if (!SqlType.KeepsKeyOrder(source.StoredSchema[rangeOrdinal].Type, rangeCommon))
                        order = new(chosenKey, thenClustered: !bestClustered, ClusteredScan.Sort(table, order, candidates));
                    width = bestLen;
                    rangeExtended = true;
                    keyed = extendedPrefix;
                    return true;
            }

            // BoundEval.Decline: the bound can't anchor a seek — fall through
            // to the pure equality seek on the same prefix.
        }

        // The span gate (EqualitySpanGateNumerator) applies only where the scan
        // returns the rows in the seek's own order: one probe, and either the
        // clustered key's prefix or a whole index key, whose equal keys read
        // by the row locator — the clustered key's order, or a heap's
        // addresses, which are its scan's.
        // One another session is writing is left to the seek where real's plan
        // seeks too, as a scan waits on rows the seek never meets.
        var gateRows = spanGate is not null && seeks == 1 && (bestClustered || bestLen == chosenKey.Length)
            && table.Heap.RowCount >= RangeSpanGateMinRows
            && !(BatchContext.HasWriters(table) && !ScansByHint(source) && (bestClustered || CoveringRangeKey(table, prefix[0], source.ReadColumns) is not null))
                ? (long)table.Heap.RowCount * EqualitySpanGateNumerator / EqualitySpanGateDenominator
                : long.MaxValue;
        foreach (var tuple in CartesianProduct(probesPerColumn))
        {
            var found = cache.Seek(table.Heap, source.StoredSchema, source.LobStore, prefix, commons, new SqlValueKey(tuple), candidates, widenTo, keys);
            if (found > gateRows && GivesWay())
            {
                IndexSeekDiagnostics.Sink?.Add($"EqualitySpanTooWide({table.Name})");
                candidates.RemoveRange(candidates.Count - found, found);
                width = -1;
                return false;
            }
        }

        order = OrderByLocator(candidates);
        width = bestLen;
        return true;

        // The scan hands the rows outside the bucket to the residual WHERE,
        // which must reject each before it asks anything that could raise: the
        // WHERE opens with the keyed equalities and nothing else
        // (KeyedEqualityColumn), each reading its column without a conversion
        // that could fail. A row-level security filter would run over those
        // rows too.
        bool GivesWay()
        {
            if (RowSecurity.For(batch, table) is { Filter: not null })
                return false;
            for (var i = 0; i < bestLen; i++)
            {
                if (!ConvertsWithoutError(source.StoredSchema[prefix[i]].Type, commons[i]))
                    return false;
            }
            var led = new bool[bestLen];
            var leading = 0;
            foreach (var conjunct in spanGate!)
            {
                var at = Array.IndexOf(prefix, KeyedEqualityColumn(source, conjunct));
                if (at < 0)
                    return false;
                if (!led[at])
                {
                    led[at] = true;
                    if (++leading == bestLen)
                        return true;
                }
            }
            return false;
        }

        // A clustered index's own seek reads its key order, which the cache
        // serves; any other reads its equal keys by the clustered key.
        ClusteredScan.SeekOrder OrderByLocator(List<(int Page, int Slot)> seeked)
        {
            var sorted = false;
            ClusteredScan.SeekOrder reads = new(chosenKey, thenClustered: !bestClustered, bestClustered ? 0 : ClusteredScan.OrderSeekCandidates(table, chosenKey, seeked, out sorted));
            for (var i = 0; i < bestLen; i++)
            {
                if (!SqlType.KeepsKeyOrder(source.StoredSchema[prefix[i]].Type, commons[i]))
                    return new(chosenKey, thenClustered: !bestClustered, ClusteredScan.Sort(table, reads, seeked));
            }
            return ClusteredScan.TurnDescending(table, chosenKey, thenClustered: !bestClustered, pinned: oneProbe ? bestLen : 0, reads, seeked, keys, sorted);
        }

        void Consider(int[] ordinals, Storage.Index? index, bool clustered, bool whole)
        {
            if (byKey is not null && !byKey.AsSpan().SequenceEqual(ordinals))
                return;
            var (len, continues) = Reach(ordinals);
            if (len == 0)
                return;
            usable++;
            whole &= len == ordinals.Length;
            if (!bestWhole && (whole || len > bestLen || (len == bestLen && continues && !bestContinues)))
                (bestLen, bestContinues, bestWhole, bestKey, bestIndex, bestClustered) = (len, continues, whole, ordinals, index, clustered);
        }

        // How many leading columns of a key the equalities bind, and whether a
        // range bounds the next.
        (int Length, bool Continues) Reach(int[] ordinals)
        {
            var len = 0;
            while (len < ordinals.Length && ResolveComponent(ordinals[len]) is not null)
                len++;
            return (len, len > 0 && len < ordinals.Length && bounds.ContainsKey(ordinals[len]));
        }

        // Takes the index NarrowestSeek finds in the chosen one's place, false
        // where that is the range seek the caller tries next.
        bool TakeNarrowest(int[]? ranged)
        {
            var chosen = new SoughtKey(bestKey!, bestLen, bestContinues);
            var others = new List<SoughtKey>();
            foreach (var key in table.KeyConstraints)
                Add(key.StorageOrdinals);
            foreach (var index in table.Indexes)
                Add(index.KeyStorageOrdinals);
            if (ranged is not null)
                others.Add(new(ranged, 0, continues: true));
            if (NarrowestSeek(source, table, batch, outerResolver, bounds, chosen, others, Components(source, batch, outerResolver, equalities, resolved)) is not { } narrowest)
                return true;
            if (narrowest.Length == 0)
                return false;
            (bestLen, bestContinues, bestKey, bestIndex, bestClustered) = (narrowest.Length, narrowest.Continues, narrowest.Ordinals, null, false);
            foreach (var key in table.KeyConstraints)
            {
                if (ReferenceEquals(key.StorageOrdinals, bestKey))
                    bestClustered = key.IsClustered;
            }
            foreach (var index in table.Indexes)
            {
                if (ReferenceEquals(index.KeyStorageOrdinals, bestKey))
                    (bestIndex, bestClustered) = (index, index.IsClustered);
            }
            return true;

            void Add(int[] ordinals)
            {
                if (!ReferenceEquals(ordinals, bestKey) && Reach(ordinals) is ( > 0 and var len, var continues))
                    others.Add(new(ordinals, len, continues));
            }
        }

        // Resolves (and memoizes) the probe components for one column, but only
        // for columns that carry a stable-value equality conjunct (or IN-list /
        // OR family). Others can't anchor a seek and report as unusable,
        // bounding the prefix there.
        (SqlType Common, SqlValue[] Probes)? ResolveComponent(int storageOrdinal)
        {
            var component = ComponentOf(source, batch, outerResolver, equalities, resolved, storageOrdinal, out var soughtNull);
            if (soughtNull)
                nullSought = storageOrdinal;
            return component;
        }
    }

    private static (SqlType Common, SqlValue[] Probes)? ComponentOf(
        FromSource source, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, Expression[]> equalities,
        List<(int Ordinal, (SqlType Common, SqlValue[] Probes)? Component)> resolved, int storageOrdinal, out bool soughtNull)
    {
        soughtNull = false;
        if (!equalities.TryGetValue(storageOrdinal, out var valueSides))
            return null;
        foreach (var (ordinal, cached) in resolved)
        {
            if (ordinal == storageOrdinal)
                return cached;
        }
        var component = EvaluateProbeComponent(source, storageOrdinal, valueSides, batch, outerResolver, out var complete);
        soughtNull = component is null && complete;
        resolved.Add((storageOrdinal, component));
        return component;
    }

    // Apart from its one caller for what ComparingSought is.
    private static Func<int, (SqlType Common, SqlValue[] Probes)?> Components(
        FromSource source, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, Dictionary<int, Expression[]> equalities,
        List<(int Ordinal, (SqlType Common, SqlValue[] Probes)? Component)> resolved) =>
        ordinal => ComponentOf(source, batch, outerResolver, equalities, resolved, ordinal, out _);

    /// <summary>
    /// The storage ordinal of the column <paramref name="conjunct"/> equates
    /// with a value fixed for the execution, when that column is a bare,
    /// non-nullable column of <paramref name="source"/> — so the conjunct
    /// answers TRUE or FALSE for every row, never UNKNOWN — or -1.
    /// </summary>
    private static int KeyedEqualityColumn(FromSource source, BooleanExpression conjunct) =>
        conjunct.TryGetEqualityOperands(out var left, out var right)
        && ((TryIdentifyIndexableColumn(source, left, out var ordinal) && IsStableValueSide(right, source))
            || (TryIdentifyIndexableColumn(source, right, out ordinal) && IsStableValueSide(left, source)))
        && !source.StoredSchema[ordinal].Nullable
            ? ordinal
            : -1;

    /// <summary>
    /// Whether every value of <paramref name="from"/> converts to
    /// <paramref name="to"/>, the type an equality promotes it to, without
    /// raising: the same type, or a promotion within the integers, the
    /// strings or <c>uniqueidentifier</c>.
    /// </summary>
    internal static bool ConvertsWithoutError(SqlType from, SqlType to) =>
        ReferenceEquals(from, to)
        || (from.Category == to.Category && from.Category is SqlTypeCategory.Integer or SqlTypeCategory.String or SqlTypeCategory.UniqueIdentifier);

    // Every cartesian-product tuple across the per-column probe arrays, the
    // last column varying fastest. For an N-column prefix where the i-th column
    // has c_i probe values, the total tuple count is the product of the c_i;
    // for the common single-value case (all c_i == 1) this is exactly one
    // tuple, and a one-column prefix's one tuple is its probe array itself —
    // a seek per outer row otherwise paid an enumerator, its index array and
    // the tuple.
    private static SqlValue[][] CartesianProduct(SqlValue[][] perColumn)
    {
        var count = 1;
        foreach (var probes in perColumn)
            count *= probes.Length;
        if (count == 1 && perColumn.Length == 1)
            return perColumn;

        var tuples = new SqlValue[count][];
        var indices = new int[perColumn.Length];
        for (var t = 0; t < count; t++)
        {
            var tuple = new SqlValue[perColumn.Length];
            for (var i = 0; i < perColumn.Length; i++)
                tuple[i] = perColumn[i][indices[i]];
            tuples[t] = tuple;

            for (var carry = perColumn.Length - 1; carry >= 0; carry--)
            {
                if (++indices[carry] < perColumn[carry].Length)
                    break;
                indices[carry] = 0;
            }
        }
        return tuples;
    }

    // The most probe tuples a union seek fires across all its disjuncts before
    // declining. A wider OR is a different shape from the one the union serves
    // (a handful of point predicates across a few columns), and the scan it
    // falls back to is one pass rather than dozens of bucket lookups plus a
    // dedup set. The count is an upper bound taken structurally — the product
    // of a disjunct's per-column probe counts over EVERY column it records,
    // rather than only the ones the chosen prefix ends up using — so the cap is
    // settled before any probe evaluates.
    private const int UnionSeekProbeCap = 64;

    /// <summary>
    /// The most values an <c>IN</c> or <c>EXISTS</c> body may hand a seek of
    /// <paramref name="table"/> to probe one by one: one for every
    /// <see cref="RowsPerDrivingValue"/> of its rows, so that a page of ids read
    /// from a large table seeks each, and a set naming much of a table scans it.
    /// </summary>
    private static int DrivingValueCap(HeapTable table) => Math.Clamp(table.Heap.RowCount / RowsPerDrivingValue, UnionSeekProbeCap, MaxDrivingValues);

    private const int RowsPerDrivingValue = 64;
    private const int MaxDrivingValues = 1024;

    /// <summary>
    /// Narrows a single-base-table scan to a <b>union of seeks</b> when a
    /// top-level AND-conjunct is an <c>OR</c> whose every disjunct seeks on its
    /// own: the cross-column disjunction (<c>WHERE a = 1 OR b = 2</c>) a
    /// single-column equality family can't express, and which otherwise
    /// full-scans however well indexed both columns are. Each disjunct fires its
    /// own probe set through the same per-<c>Heap</c> cache a lone equality
    /// would, and the candidates union by <b>row address</b> — the (page, slot)
    /// pair every seek path already carries — so a row several disjuncts match
    /// is read (and locked) once. Real unions two index seeks and dedupes the
    /// same way.
    /// <para>
    /// Semantics are exact by construction: the whole original WHERE, the OR
    /// included, stays in <c>excluders</c> as the residual filter, and each
    /// disjunct's probe set selects a <b>superset</b> of the rows that disjunct
    /// can match — so their union is a superset of the OR's match set, and the
    /// residual drops the rest. NULLs need no special handling: a NULL probe
    /// value is skipped as it is anywhere else, and a row whose columns are all
    /// NULL matches no probe and reads UNKNOWN in the residual.
    /// </para>
    /// <para>
    /// Declines, silently, to whatever the caller does next (a scan, or the
    /// range seek): any disjunct with no stable-value equality on a seekable
    /// non-LOB column of THIS source — an expression-wrapped column, a
    /// non-indexed one, a bare range or <c>NOT</c> / <c>IS NULL</c> disjunct, a
    /// column of another source, a sibling-referencing value side — or a total
    /// probe count over <see cref="UnionSeekProbeCap"/>. A disjunct that is
    /// itself an <c>AND</c> group is <em>not</em> a decline: its conjuncts
    /// collect exactly as a WHERE's do, so the group seeks on whatever prefix
    /// they cover and the rest of the group stays residual like everything else.
    /// </para>
    /// <para>
    /// The claim is settled <b>structurally</b> and takes the first eligible OR
    /// conjunct in written order, so which conjunct anchors the union can't ride
    /// on runtime values (a correlated inner re-planned per outer row keeps one
    /// access path). If that conjunct's probes then fail to anchor — a NULL or
    /// cross-collation value side collapsing some disjunct's prefix — the read
    /// scans rather than passing the claim on: a declined <em>probe</em> doesn't
    /// mean the disjunct matches nothing, so its contribution can't be treated
    /// as empty.
    /// </para>
    /// </summary>
    private static bool TryComputeUnionCandidates(
        FromSource source,
        HeapTable table,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        List<BooleanExpression> conjuncts,
        bool allowCorrelatedColumnValue,
        FromSource[]? planSources,
        [NotNullWhen(true)] out List<(int Page, int Slot)>? candidates,
        out int disjunctCount)
    {
        candidates = null;
        disjunctCount = 0;

        var disjuncts = new List<BooleanExpression>();
        foreach (var conjunct in conjuncts)
        {
            disjuncts.Clear();
            conjunct.CollectDisjuncts(disjuncts);
            if (disjuncts.Count < 2
                || IsSingleColumnEqualityFamily(source, conjunct, allowCorrelatedColumnValue, planSources)
                || !TryPlanUnionDisjuncts(source, table, batch, outerResolver, disjuncts, allowCorrelatedColumnValue, planSources, out var planned))
            {
                continue;
            }

            disjunctCount = disjuncts.Count;
            return TrySeekUnionDisjuncts(source, table, batch, outerResolver, planned, out candidates);
        }

        return false;
    }

    // Whether a row's image is one the union of seeks over conjuncts lists: one
    // some disjunct's equalities find, every row where no OR is planned.
    private static Func<byte[], bool> UnionMatcher(
        FromSource source, HeapTable table, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, List<BooleanExpression> conjuncts)
    {
        var disjuncts = new List<BooleanExpression>();
        foreach (var conjunct in conjuncts)
        {
            disjuncts.Clear();
            conjunct.CollectDisjuncts(disjuncts);
            if (disjuncts.Count < 2
                || IsSingleColumnEqualityFamily(source, conjunct, allowCorrelatedColumnValue: false, planSources: null)
                || !TryPlanUnionDisjuncts(source, table, batch, outerResolver, disjuncts, allowCorrelatedColumnValue: false, planSources: null, out var planned))
            {
                continue;
            }
            var matchers = planned.ConvertAll(disjunct => EqualityMatcher(table, batch, outerResolver, disjunct.Equalities));
            return image => matchers.Exists(matches => matches(image));
        }
        return static _ => true;
    }

    // True when this OR is the same-column equality family the IN-list path
    // already claims (`a = 1 OR a = 2`, which CollectColumnEqualities records as
    // one multi-value equality). It is the whole of the exclusivity between the
    // two claim sites, and it is structural — so the answer doesn't ride on
    // which seek the read actually took. A family spanning two columns
    // (`a = 1 OR a = 2 OR b = 3`) is not one the IN path can record, and stays
    // the union's.
    private static bool IsSingleColumnEqualityFamily(
        FromSource source, BooleanExpression conjunct, bool allowCorrelatedColumnValue, FromSource[]? planSources)
        => conjunct.TryGetEqualityFamily(out var family)
            && TryRecordEqualityFamily(source, family, [], allowCorrelatedColumnValue, planSources);

    // The structural half of the union seek: every disjunct has to record an
    // equality on some key / index leading column of this source, and the whole
    // disjunction has to fit the probe cap. Collects each disjunct's own
    // equality / bound maps (its conjuncts collected exactly as a WHERE's are,
    // so an AND group inside the OR contributes all of its terms) for the seek
    // half to run. No probe evaluates here, but a subquery a disjunct asks,
    // `id = 5 OR id IN (SELECT …)`, is run for its values, as one a lone
    // conjunct asks is, once each other disjunct is seen to seek.
    private static bool TryPlanUnionDisjuncts(
        FromSource source,
        HeapTable table,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        List<BooleanExpression> disjuncts,
        bool allowCorrelatedColumnValue,
        FromSource[]? planSources,
        [NotNullWhen(true)] out List<(Dictionary<int, Expression[]> Equalities, Dictionary<int, RangeBoundExprs> Bounds)>? planned)
    {
        planned = null;
        var totalProbes = 0;
        var terms = new List<BooleanExpression>();
        var perDisjunct = new List<(Dictionary<int, Expression[]> Equalities, Dictionary<int, RangeBoundExprs> Bounds)>(disjuncts.Count);
        List<BooleanExpression>? asking = null;
        foreach (var disjunct in disjuncts)
        {
            terms.Clear();
            disjunct.CollectConjuncts(terms);
            var equalities = CollectColumnEqualities(source, terms, allowCorrelatedColumnValue, planSources);
            if (!HasSeekableLeadingPrefix(table, equalities))
            {
                if (table.Heap.RowCount <= UnionSeekProbeCap || !terms.Exists(static term => term.AsksASubquery))
                    return false;
                (asking ??= []).Add(disjunct);
                continue;
            }

            var probes = 1;
            foreach (var values in equalities.Values)
            {
                if (values.Length > UnionSeekProbeCap)
                    return false;
                probes *= values.Length;
                if (probes > UnionSeekProbeCap)
                    return false;
            }

            totalProbes += probes;
            if (totalProbes > UnionSeekProbeCap)
                return false;
            perDisjunct.Add((equalities, CollectRangeBounds(source, terms, allowCorrelatedColumnValue, planSources)));
        }

        foreach (var disjunct in asking ?? [])
        {
            terms.Clear();
            disjunct.CollectConjuncts(terms);
            var equalities = CollectColumnEqualities(source, terms, allowCorrelatedColumnValue, planSources, table, batch, outerResolver);
            var bounds = CollectRangeBounds(source, terms, allowCorrelatedColumnValue, planSources, table, batch, outerResolver);
            RecordSemiJoinKeys(source, table, batch, outerResolver, terms, equalities, bounds);
            if (!HasSeekableLeadingPrefix(table, equalities))
                return false;
            perDisjunct.Add((equalities, bounds));
        }

        planned = perDisjunct;
        return true;
    }

    // The seek half: each planned disjunct runs through the same candidate core
    // a lone equality conjunct does (prefix choice, cartesian probes, an
    // optional range continuation), and the addresses union deduplicated by
    // physical row — not by value, which a row matching two disjuncts on two
    // columns would defeat. One disjunct that can't anchor its probes declines
    // the whole union.
    private static bool TrySeekUnionDisjuncts(
        FromSource source,
        HeapTable table,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        List<(Dictionary<int, Expression[]> Equalities, Dictionary<int, RangeBoundExprs> Bounds)> planned,
        [NotNullWhen(true)] out List<(int Page, int Slot)>? candidates)
    {
        candidates = null;
        var union = new List<(int Page, int Slot)>();
        var seen = new HashSet<(int, int)>();
        foreach (var (equalities, bounds) in planned)
        {
            if (!TryComputeEqualityCandidates(source, table, batch, outerResolver, equalities, bounds, out var part, out _, out _, out _, out _, out _))
                return false;
            foreach (var address in part)
            {
                if (seen.Add(address))
                    union.Add(address);
            }
        }

        // Real's plan sorts what its seeks find by the table's own key, to tell
        // a row found twice (compared 2026-12-29 with SQL Server 2025).
        if (planned.Count > 1 && union.Count > 1)
            _ = ClusteredScan.OrderAsScanned(table, union);
        candidates = union;
        return true;
    }

    // Evaluates a column's equality value side(s) into promoted probe components,
    // or null when none can anchor a seek: NULL values are skipped (never equal
    // under = ) and an empty result drops the column; cross-collation string
    // compares or promotion failures also drop the individual probe. A single
    // unified promoted type is chosen by promoting pairwise across all surviving
    // probes — pinning the bucket key to one type. Each value of an IN list
    // compares with the column under its own promotion, so values the column
    // compares with as two kinds of type — a varbinary column's `0x01`
    // padded byte for byte and its `2` converted to int (probed 2026-10-25
    // against SQL Server 2025) — or in several of which one doesn't tell all of
    // its values apart leave the column to the scan. The
    // value side is row-invariant (IsStableValueSide), so this runs once per
    // column per inner execution. Duplicates aren't deduplicated.
    // The resolver of a probe evaluated with no enclosing scope: a name reads NULL.
    private static readonly Func<MultiPartName, SqlValue> NullForEveryName = static _ => SqlValue.Null(SqlType.Int32);

    // Whether a column meets the value as a sql_variant, which compares strings
    // under the value's collation, not the one the column's index is sorted by.
    private static bool ComparesAsVariant(SqlType column, SqlType value) => value is SqlVariantSqlType && column is not SqlVariantSqlType;

    // Whether two types read any value alike, as a parameter's nvarchar(10) and
    // nvarchar(12) do.
    private static bool ReadsAlike(SqlType a, SqlType b) =>
        ReferenceEquals(a, b) || (a.Category == SqlTypeCategory.String && b.Category == SqlTypeCategory.String && ReferenceEquals(a.Collation, b.Collation));

    // Whether a column compared as `a` and as `b` compares by one rule, so one
    // probe type may stand for both: any two numeric types, and any other two
    // only when they're the same kind of type.
    private static bool ComparesAlike(SqlType a, SqlType b) =>
        a.Category == b.Category
            ? a.Category != SqlTypeCategory.Other || a.GetType() == b.GetType()
            : a.Category is SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money or SqlTypeCategory.Approximate
                && b.Category is SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money or SqlTypeCategory.Approximate;

    private static (SqlType Common, SqlValue[] Probes)? EvaluateProbeComponent(
        FromSource source, int storageOrdinal, Expression[] valueSides, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver) =>
        EvaluateProbeComponent(source, storageOrdinal, valueSides, batch, outerResolver, out _);

    // `complete` says the probes are every value a row could match: one left
    // out is NULL, which no row does.
    private static (SqlType Common, SqlValue[] Probes)? EvaluateProbeComponent(
        FromSource source, int storageOrdinal, Expression[] valueSides, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, out bool complete)
    {
        complete = false;
        var unusable = false;
        var columnType = source.StoredSchema[storageOrdinal].Type;
        // The values kept, coerced in place below into the probes themselves
        // when every value side kept one — the one array a seek per outer row
        // allocates here.
        var raw = new SqlValue[valueSides.Length];
        var kept = 0;
        SqlType? common = null;
        var (loose, mixed) = (false, false);

        foreach (var valueSide in valueSides)
        {
            SqlValue value;
            try
            {
                value = valueSide.Run(new RuntimeContext(outerResolver ?? NullForEveryName, batch));
            }
            catch (SimulatedSqlException error) when (error.MayBeAskedAgain)
            {
                unusable = true;
                continue;
            }

            if (value.IsNull)
                continue;

            if (ComparesAsVariant(columnType, value.Type) || SqlType.OutgrowDecimal(columnType, value.Type))
                return null;

            if (columnType.Category == SqlTypeCategory.String
                && value.Type.Category == SqlTypeCategory.String
                && Collation.Resolve(columnType, value.Type) is null)
            {
                unusable = true;
                continue;
            }

            SqlType promoted;
            try
            {
                promoted = BooleanExpression.ComparisonTypeOfSeek(columnType, value.Type, valueSide);
            }
            catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
            {
                unusable = true;
                continue;
            }

            if (common is not null && !ComparesAlike(common, promoted))
                return null;
            mixed |= common is not null && !ReadsAlike(common, promoted);
            try
            {
                common = common is null ? promoted : SqlType.Promote(common, promoted);
            }
            catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
            {
                return null;
            }

            // Read as its own comparison reads it, and in the common type from
            // there: a real column's `0.1` is a real, which isn't the float 0.1.
            try
            {
                raw[kept] = value.CoerceTo(promoted);
            }
            catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
            {
                return null;
            }
            // One that tells the column's values apart otherwise than they are
            // finds rows no other type does: an int column's 16777217 is the
            // real 16777216, and isn't the float.
            loose |= !SqlType.KeepsKeyOrder(columnType, promoted);
            kept++;
        }

        if (common is null || kept == 0)
        {
            complete = !unusable;
            return null;
        }
        if (loose && mixed)
            return null;

        var probes = kept == raw.Length ? raw : raw[..kept];
        for (var i = 0; i < kept; i++)
        {
            try
            {
                probes[i] = probes[i].CoerceTo(common);
            }
            catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
            {
                return null;
            }
        }

        // Real seeks an IN list's values in ascending order, written as
        // constants or as variables (probed 2026-10-10 against SQL Server
        // 2025: `a IN (3, 1)` over ix(a) reads a = 1's rows first).
        if (probes.Length > 1)
            Array.Sort(probes, static (x, y) => x.CompareTo(y));

        complete = !unusable;
        return (common, probes);
    }

    // Yields each candidate row's bytes after running it through the reader's
    // per-row lock / conflict check (RC probe, READPAST skip, NOLOCK pass-through
    // — exactly what the full scan applies, but only to the seeked rows). With a
    // qualifier, a tx-scoped row lock taken on a row it rejects is let go and
    // the row skipped (see RowLockQualifier).
    /// <remarks>
    /// A candidate deleted since the list was taken, or by the writer its lock
    /// waited out, is the key's to read, as real's read meets the deleted key
    /// and waits on it (<see cref="BatchContext.RowsOfDeletedKey"/>):
    /// <paramref name="keys"/>, when given, names each candidate's key at the
    /// same index. A seek of one interval or one set of keys has a reader of its own
    /// (<see cref="ReadSeek"/>).
    /// </remarks>
    private static IEnumerable<byte[]> MaterializeWithLockChecks(
        HeapTable table, BatchContext batch, DataLockPlan plan, List<(int Page, int Slot)> candidates, RowLockQualifier? qualifier = null, int seeks = 1,
        List<SqlValueKey>? keys = null, SuspendedScanRest? rest = null)
    {
        var io = batch.Connection.StatementIo?.Touch(table);
        _ = io?.ScanCount += seeks;
        var lastPage = -1;
        // Hoisted per-row scaffolding for the qualifier, as the prefilter's.
        // A SERIALIZABLE read keeps the rows its WHERE rejects too, since one
        // changed so that it passes would be a phantom.
        var qualifying = qualifier is not null && plan.RowMode is not null && plan.SerializableRangeMode is null;
        var tuple = qualifying ? new byte[]?[1] : [];
        LockResource? rejected = null;
        var runtime = qualifying ? QualifierRuntime(qualifier!, tuple, batch) : default;

        // Dedup + tombstone-skip mirror the full scan's EnumerateRowsWithAddress
        // (which skips tombstoned / forward-target slots and yields each row once)
        // and neutralize the incrementally-maintained cache's only imprecision: a
        // not-yet-applied or mis-keyed Delete can leave a tombstoned address in a
        // bucket, and a double-applied Insert can list one twice.
        // A short list read in one pass as listed has read exactly the
        // addresses ahead of the one in hand, which looking back answers, so
        // the set is built only when the read leaves that pass — a seek of a
        // few rows per outer row built one per seek, a tenth of the bytes a
        // seek-driven join allocated.
        var seen = candidates.Count > LookBackDedupCap ? new HashSet<(int, int)>(candidates.Count) : null;
        var addresses = plan.WriteTargetAddresses ?? batch.CurrentStatement.RowAddresses;
        var heap = table.Heap;
        var work = candidates;
        // The key each row read in a deleted row's place was found by, which
        // names its rows again should it be deleted in turn.
        Dictionary<(int, int), SqlValueKey>? followedKeys = null;
        var ownWrites = new BatchContext.OwnWriteView(batch, table);
        // An ordered scan reads on from where it stopped after its statement
        // waited on its client while the table changed (see SuspendedScanRest).
        rest?.Begin(batch);
        for (var position = 0; position < work.Count; position++)
        {
            if (rest is not null && rest.Moved())
            {
                seen ??= ReadAhead(work, position);
                work = rest.InKeyOrder(batch);
                position = -1;
                continue;
            }
            var (page, slot) = work[position];
            if (seen is not null ? !seen.Add((page, slot)) : ListedAhead(work, position))
                continue;
            // A row another request of the statement's transaction wrote
            // since the statement began reads as the statement found it.
            var noted = ownWrites.TryRead(batch, table, (page, slot), out var found);
            // The image before the row's lock is taken names its key should
            // the wait end with the row deleted; the sequence says whether
            // the image read after the lock still is it.
            var sequence = heap.WriteSequence;
            var prior = noted ? found : heap.ReadLiveRow(page, slot);
            byte[]? bytes = null;
            if (prior is not null)
            {
                if (!batch.TouchRowForRead(table, page, slot, plan))
                    continue;
                bytes = noted || heap.WriteSequence == sequence ? prior
                    : heap.ReadLiveRow(page, slot) is { } read ? batch.SettleReadCommitted(table, page, slot, plan, read, sequence)
                    : null;
            }
            if (bytes is null)
            {
                if (noted)
                    continue;
                SqlValueKey? key = keys is not null && position < keys.Count && work[position] == candidates[position] ? keys[position]
                    : followedKeys is not null && followedKeys.TryGetValue((page, slot), out var followedKey) ? followedKey
                    : null;
                if (batch.RowsOfDeletedKey(table, page, slot, plan, key, prior, out var movedKey) is { } moved)
                {
                    if (ReferenceEquals(work, candidates))
                        work = [.. candidates];
                    work.AddRange(moved);
                    if (movedKey is { } named)
                    {
                        followedKeys ??= [];
                        foreach (var address in moved)
                            followedKeys[address] = named;
                    }
                    // A delete the wait saw roll back put the row back at
                    // this very address.
                    seen ??= ReadAhead(work, position + 1);
                    _ = seen.Remove((page, slot));
                }
                continue;
            }
            if (addresses is { Settling: { NothingWritten: false } settling } && !batch.SettleTargetRow((page, slot), settling, ref bytes))
                continue;
            addresses?.Record(bytes, page, slot);
            io?.Enter(page, ref lastPage);
            _ = rest?.LastRead = bytes;
            if (qualifying)
            {
                tuple[0] = bytes;
                if (!Qualifies(qualifier!.Conjuncts, runtime))
                {
                    batch.ReleaseRejectedRow(table, page, slot, plan.RowMode!.Value, ref rejected);
                    continue;
                }
            }
            yield return bytes;
        }
        if (qualifying)
            tuple[0] = null;
    }

    /// <summary>
    /// The rows of a locking scan of <paramref name="table"/> in its clustered
    /// key's order, read as a seek of them all: from
    /// <paramref name="last"/> on, when a walk of the heap in that order gives
    /// way to it there, having passed what <paramref name="walked"/> covers and
    /// kept the rows <paramref name="kept"/>, wherever they stand since.
    /// </summary>
    /// <remarks>Its caller counts the scan.</remarks>
    internal static IEnumerable<byte[]> ReadScan(
        HeapTable table, BatchContext batch, DataLockPlan plan, (byte[] Image, (int Page, int Slot) Address)? last = null, Heap.WalkReach? walked = null, List<(int Page, int Slot)>? kept = null)
    {
        var listing = SeekListing.OfScan(table);
        return ReadSeek(table, batch, plan, last is null ? ClusteredScan.Addresses(table) : [], qualifier: null, seeks: 0, listing, last, walked, kept);
    }

    /// <summary>
    /// The rows a locking seek <paramref name="listed"/>, in that order, each
    /// with the checks <see cref="MaterializeWithLockChecks"/> makes, merged,
    /// once others write the table, with what has changed since
    /// (<see cref="SeekRest"/>). While nobody does, it reads the list and
    /// compares the heap's generation once a row. With
    /// <paramref name="last"/>, the rows are those past it, for the read to list
    /// itself.
    /// </summary>
    private static IEnumerable<byte[]> ReadSeek(
        HeapTable table, BatchContext batch, DataLockPlan plan, List<(int Page, int Slot)> listed, RowLockQualifier? qualifier, int seeks, SeekListing listing,
        (byte[] Image, (int Page, int Slot) Address)? last = null, Heap.WalkReach? walked = null, List<(int Page, int Slot)>? kept = null)
    {
        // NOLOCK reads whatever stands, and READPAST passes what is locked,
        // neither waiting for a key in flight.
        var waits = !plan.NoLockReader && !plan.SkipBlockedRows;
        var io = batch.Connection.StatementIo?.Touch(table);
        _ = io?.ScanCount += seeks;
        var lastPage = -1;
        // A SERIALIZABLE read keeps the rows its WHERE rejects too, since one
        // changed so that it passes would be a phantom.
        var qualifying = qualifier is not null && plan.RowMode is not null && plan.SerializableRangeMode is null;
        var tuple = qualifying ? new byte[]?[1] : [];
        LockResource? rejected = null;
        var runtime = qualifying ? QualifierRuntime(qualifier!, tuple, batch) : default;
        listed = listing.Order.Placed(listed);
        // Made once more rows are read than are looked back over: an EXISTS or a
        // TOP may read the first alone of a list of thousands.
        HashSet<(int, int)>? seen = kept is null ? null : [.. kept];
        var addresses = plan.WriteTargetAddresses ?? batch.CurrentStatement.RowAddresses;
        var heap = table.Heap;
        var ownWrites = new BatchContext.OwnWriteView(batch, table);
        // What it goes by once others write the table; `last` is the last row
        // read in its place, which the read has come to.
        var rest = last is null ? null : new SeekRest(table, batch, listing, waits, walked is null ? null : (walked, last.Value.Address)) { ListsAgain = true };
        var through = plan.RowMode is LockMode.Update or LockMode.Exclusive ? listing.Order.NonclusteredLocks(table) : null;
        var judgesCover = plan is { RowMode: null, NoLockReader: false, SerializableRangeMode: null, Target: null, WriteTargetAddresses: null, LockingRead: false };
        try
        {
            for (var position = 0; ;)
            {
                // In that order: a writer ending between the two has moved the heap on.
                if (rest is null && ((position == 0 && BatchContext.HasWriters(table)) || Volatile.Read(ref heap.MutationGeneration) != listing.ListedAt))
                    rest = new(table, batch, listing, waits);
                var apart = false;
                var address = (Page: 0, Slot: 0);
                if (rest is not null)
                {
                    seen ??= ReadAhead(listed, position);
                    rest.CatchUp(seen, last);
                    if (rest.ListsAgain)
                    {
                        (listed, position) = (rest.ListAgain(seen, last), 0);
                        continue;
                    }
                    apart = rest.TryTake(listed, position, seen, last, out address);
                    if (rest.ListsAgain)
                        continue;
                }
                if (!apart)
                {
                    if (position == listed.Count)
                        break;
                    address = listed[position++];
                }
                if (seen is null && position > LookBackDedupCap)
                    seen = ReadAhead(listed, position - 1, capacity: listed.Count);
                if (seen is not null ? !seen.Add(address) : ListedAhead(listed, position - 1))
                    continue;
                var (page, slot) = address;
                // A row another request of the statement's transaction wrote
                // since the statement began reads as the statement found it.
                var noted = ownWrites.TryRead(batch, table, address, out var found);
                if (judgesCover && BatchContext.HasWriters(table))
                {
                    judgesCover = false;
                    if (listing.IndexAlone(table, batch) is { } index)
                        plan = plan.OfIndex(index);
                }
                // The sequence says whether the image read before the row's lock
                // was had is still it.
                var sequence = heap.WriteSequence;
                var prior = noted ? found : heap.ReadLiveRow(page, slot);
                byte[]? bytes = null;
                if (prior is not null)
                {
                    if (through is not null)
                        batch.Connection.LockOwner.SeekThrough = through;
                    try
                    {
                        if (!(rest?.Touch(address, plan, seen!, last) ?? batch.TouchRowForRead(table, page, slot, plan)))
                            continue;
                    }
                    finally
                    {
                        if (through is not null)
                            batch.Connection.LockOwner.SeekThrough = null;
                    }
                    bytes = noted || heap.WriteSequence == sequence ? prior
                        : heap.ReadLiveRow(page, slot) is { } read ? batch.SettleReadCommitted(table, page, slot, plan, read, sequence)
                        : null;
                }
                if (bytes is null)
                {
                    // Its delete waited for, or already taken back, it may be there
                    // after all; its key inserted elsewhere, that row is set apart.
                    if (noted)
                        continue;
                    seen ??= ReadAhead(listed, position);
                    _ = seen.Remove(address);
                    if (waits && (rest?.AwaitDelete(address, plan, seen, last) ?? (batch.AwaitRowRewriter(table, address, plan) || batch.MayComeBack(table, address))))
                    {
                        batch.ThrowIfCancelled();
                        if (apart)
                            (listed, position) = ([address, .. listed[position..]], 0);
                        else
                            position--;
                    }
                    continue;
                }
                if (!apart && rest is { WasGone: true })
                {
                    _ = seen!.Remove(address);
                    position--;
                    if (plan.RowMode is { } held)
                        batch.ReleaseRejectedRow(table, page, slot, held, ref rejected);
                    continue;
                }
                // Ahead of the judging below, which places the row as its wait leaves it.
                if (addresses is { Settling: { NothingWritten: false } settling } && !batch.SettleTargetRow(address, settling, ref bytes))
                    continue;
                // What was written since is judged before the row counts as read.
                var overtaken = Volatile.Read(ref heap.MutationGeneration) != (rest?.Known ?? listing.ListedAt);
                if (overtaken)
                {
                    seen ??= ReadAhead(listed, position);
                    _ = seen.Remove(address);
                    (rest ??= new(table, batch, listing, waits)).CatchUp(seen, last);
                    _ = seen.Add(address);
                }
                if (rest is not null && !noted)
                {
                    if (!rest.StandsWhereMet(address, bytes, apart, seen!, last) || (apart && rest.WasRead(bytes)))
                    {
                        if (plan.RowMode is { } taken)
                            batch.ReleaseRejectedRow(table, page, slot, taken, ref rejected);
                        continue;
                    }
                    if (overtaken)
                        rest.NoteRead(bytes);
                }
                var before = last;
                last = (bytes, address);
                rest?.NoteProgress();
                addresses?.Record(bytes, page, slot);
                io?.Enter(page, ref lastPage);
                if (qualifying)
                {
                    tuple[0] = bytes;
                    if (!Qualifies(qualifier!.Conjuncts, runtime))
                    {
                        batch.ReleaseRejectedRow(table, page, slot, plan.RowMode!.Value, ref rejected);
                        continue;
                    }
                }
                yield return bytes;
                if (plan.Target is { Lost: true } target)
                {
                    target.Lost = false;
                    seen ??= ReadAhead(listed, position);
                    _ = seen.Remove(address);
                    (rest ??= new(table, batch, listing, waits)).Forget(bytes);
                    last = before;
                }
            }
        }
        finally
        {
            rest?.End();
        }
        if (qualifying)
            tuple[0] = null;
    }

    // The most candidates MaterializeWithLockChecks dedups by looking back
    // over the list rather than through a set.
    private const int LookBackDedupCap = 8;

    // Whether the address at `position` was listed ahead of it.
    private static bool ListedAhead(List<(int Page, int Slot)> work, int position)
    {
        var address = work[position];
        for (var i = 0; i < position; i++)
        {
            if (work[i] == address)
                return true;
        }
        return false;
    }

    // The set of the addresses a pass has read: the first `count` listed.
    private static HashSet<(int, int)> ReadAhead(List<(int Page, int Slot)> work, int count, int capacity = 0)
    {
        var read = new HashSet<(int, int)>(Math.Max(count, capacity));
        for (var i = 0; i < count; i++)
            _ = read.Add(work[i]);
        return read;
    }

    // The qualifier's resolver over the one-slot tuple, apart so the closure
    // it captures is allocated only by a read that qualifies its rows.
    private static RuntimeContext QualifierRuntime(RowLockQualifier qualifier, byte[]?[] tuple, BatchContext batch)
    {
        FromSource[] one = [qualifier.Source];
        var memo = new SourceColumnMemo();
        var outer = qualifier.OuterResolver;
        return new RuntimeContext(name => ResolveAcrossTuple(one, tuple, name, batch, outer, memo), batch);
    }

    // Whether every conjunct answers TRUE for the row the runtime reads; one
    // that raises leaves the decision to the residual WHERE, so the row stays.
    private static bool Qualifies(BooleanExpression[] conjuncts, RuntimeContext runtime)
    {
        foreach (var conjunct in conjuncts)
        {
            try
            {
                if (conjunct.Run(runtime) != true)
                    return false;
            }
            catch (SimulatedSqlException error) when (error.MayBeAskedAgain)
            {
                return true;
            }
        }
        return true;
    }

    /// <summary>
    /// Settles a SERIALIZABLE UPDATE / DELETE's phantom fence over its target,
    /// the writer's counterpart of <see cref="SettleSerializablePhantomFence"/>:
    /// the interval the WHERE pins on a key or index in <c>RangeX-X</c>; else,
    /// on a table with a key or index to walk, a table S — real takes
    /// <c>RangeS-U</c> on every key and the infinity range there, which admits
    /// the same readers and refuses the same writers; else, over a keyless
    /// heap, a table X, as real takes an object X (probed 2026-09-26 against
    /// SQL Server 2025). A <c>HOLDLOCK</c> / <c>SERIALIZABLE</c> hint on the
    /// target does the same under any isolation level, and one naming a lower
    /// level takes no fence under SERIALIZABLE
    /// (<see cref="TableHintInfo.SerializesWrite"/>).
    /// </summary>
    internal static void SettleSerializableWriteFence(HeapTable table, BooleanExpression? where, bool? serializableHint, BatchContext batch, string? qualifier = null)
    {
        if (!batch.IsSkipping && FindsByOwnKeyEnd(table, qualifier, where))
            batch.CurrentStatement.KeyEndRead = table;
        if (!WriterFences(table, serializableHint, batch) || (where is not null && ReadsNoTarget(table, where, batch)))
            return;
        if (where is null || !TryFenceWriterInterval(table, where, qualifier, outerResolver: null, LockMode.RangeExclusiveExclusive, batch))
            FenceWriterTable(table, batch);
    }

    /// <summary>
    /// The MERGE counterpart of <see cref="SettleSerializableWriteFence"/>,
    /// settled once per source row: the interval the ON clause pins on the
    /// target for that row's values, in <c>RangeS-U</c> — the mode real's
    /// <c>MERGE … WITH (HOLDLOCK)</c> probe takes, which is what serializes two
    /// concurrent upserts of one key rather than letting both insert (probed
    /// 2026-09-26 against SQL Server 2025). A MERGE that has to visit every
    /// target row — one with <c>WHEN NOT MATCHED BY SOURCE</c> — or whose ON
    /// pins no interval fences the whole table instead.
    /// </summary>
    internal static void SettleSerializableMergeFence(
        HeapTable table, string targetAlias, BooleanExpression on, bool visitsEveryTarget, List<SqlValue[]> sourceRows,
        Func<SqlValue[], Func<MultiPartName, SqlValue>> sourceResolver, bool? serializableHint, BatchContext batch)
    {
        if (!WriterFences(table, serializableHint, batch))
            return;
        if (!visitsEveryTarget)
        {
            var fenced = true;
            foreach (var sourceRow in sourceRows)
            {
                fenced = TryFenceWriterInterval(table, on, targetAlias, sourceResolver(sourceRow), LockMode.RangeSharedUpdate, batch);
                if (!fenced)
                    break;
            }
            if (fenced)
                return;
        }
        FenceWriterTable(table, batch);
    }

    private static bool WriterFences(HeapTable table, bool? serializableHint, BatchContext batch) =>
        !batch.IsSkipping && (serializableHint ?? (batch.Connection.SessionIsolationLevel == System.Data.IsolationLevel.Serializable))
            && !table.IsTableVariable && !BatchContext.IsLocalTempName(table.Name);

    // A clustered table's fallback is RangeS-U on every key and the infinity
    // anchor, real's own for a SERIALIZABLE UPDATE / DELETE that scans; a
    // heap's is the table X real takes (probed 2026-09-28 against SQL Server
    // 2025).
    private static void FenceWriterTable(HeapTable table, BatchContext batch)
    {
        if (KeyLockGroup.RowGroupOf(table) is { } group)
            batch.AcquireKeyFence(table, group, group.Commons, [KeyFenceInterval.Everything], LockMode.RangeSharedUpdate, KeyFenceKind.Write, lookupRows: false);
        else
            batch.AcquireTransactionLock(table.TableDataLock, LockMode.Exclusive);
    }

    // Takes `mode` over the interval `predicate`'s top-level conjuncts pin on
    // one of the table's keys, reading a value side through `outerResolver`
    // when one is given; false when they pin none.
    private static bool TryFenceWriterInterval(
        HeapTable table, BooleanExpression predicate, string? qualifier, Func<MultiPartName, SqlValue>? outerResolver, LockMode mode, BatchContext batch)
    {
        // A subquery over the table itself, a queue's `k = (SELECT MIN(k) …)`,
        // is asked only once the whole of it is fenced: two sessions that had
        // each read the least key first, sharing its lock, would deadlock over
        // writing it. One read for update has them queue there instead.
        if (batch.CurrentStatement.KeyEndRead is null && ReadsInSubquery(predicate, table))
            return false;
        var source = BuildBaseTableSeekSource(table, qualifier);
        var conjuncts = new List<BooleanExpression>();
        foreach (var embedded in EmbedVariables([predicate], batch))
            embedded.CollectConjuncts(conjuncts);
        var correlated = outerResolver is not null;
        var equalities = CollectColumnEqualities(source, conjuncts, correlated, null, table, batch, outerResolver);
        var bounds = CollectRangeBounds(source, conjuncts, correlated, null, table, batch, outerResolver);
        RecordSemiJoinKeys(source, table, batch, outerResolver, conjuncts, equalities, bounds);
        if (ComputeKeyFence(source, table, batch, outerResolver, equalities, bounds) is not { } fence)
            return false;
        batch.AcquireKeyFence(table, fence.Group, fence.Commons, fence.Intervals, mode, KeyFenceKind.Write, lookupRows: true);
        return true;
    }

    /// <summary>
    /// Seek-narrowed live <c>(page, slot, bytes)</c> rows for a single-table
    /// UPDATE / DELETE target whose WHERE carries an indexable equality (literal /
    /// variable / arithmetic value — never a correlated column, since a single-
    /// table mutation has no outer row), IN-list / OR family, composite leading
    /// prefix (optionally extended by a range bound on the next key column), or
    /// single leading-column range. Returns <c>null</c> when nothing
    /// seekable is present, so the caller keeps its full
    /// <see cref="Heap.EnumerateRowsWithAddress"/> scan. The result is an exact
    /// match set for the seekable conjuncts only; the mutation loop re-runs the
    /// full predicate per row (its residual filter), so a partly-seekable WHERE
    /// stays correct and a stale cache entry is discarded there — the same
    /// residual-filter contract as the query path. No lock / snapshot wrapper: the
    /// mutation reads live addresses (exactly what the scan it replaces does) and
    /// X-locks only the rows it commits, so narrowing the candidate set never
    /// changes the lock footprint.
    /// </summary>
    internal static IEnumerable<(int Page, int Slot, byte[] Bytes)>? SeekMutationTarget(HeapTable table, BooleanExpression where, BatchContext batch) =>
        ReadsNoTarget(table, where, batch) ? []
        : TryListMutationSeek(table, where, batch, out var candidates, out var seeks, out _) ? MaterializeMutationCandidates(table, candidates, batch, seeks) : null;

    /// <summary>
    /// The rows an <c>UPDATE</c> or <c>DELETE</c> of <paramref name="table"/>
    /// alone judges, sought by its <paramref name="where"/> as
    /// <see cref="SeekMutationTarget"/> does or scanned, read as a locking
    /// <c>SELECT</c> reads them — each where it stands in the order, waited for
    /// there while another session writes it, what others move or insert past
    /// the place reached met in its turn and what lands behind it not at all —
    /// in the locks <paramref name="target"/> says (probed 2026-12-25 against
    /// SQL Server 2025, a write held up on one row beside changes before and
    /// behind it), or as of its transaction's snapshot
    /// (<see cref="TargetRead.Snapshot"/>).
    /// </summary>
    internal static IEnumerable<byte[]> ReadTarget(HeapTable table, BooleanExpression? where, BatchContext batch, TargetRead target)
    {
        if (where is not null && ReadsNoTarget(table, where, batch))
            return [];
        var plan = DataLockPlan.ForTargetRead(target, batch.WritesPastLocks(table));
        if (where is not null && TryListMutationSeek(table, where, batch, out var candidates, out var seeks, out var listing))
        {
            return target.Snapshot is { } sought
                ? AsTheTargetsRows(table, target, MaterializeSnapshotCandidates(table, batch, sought, candidates, listing.SoughtBy, seeks, target.Rows), listing.Order)
                : ReadSeek(table, batch, plan, candidates, qualifier: null, seeks, listing);
        }
        IndexUsageAccounting.NoteRead(batch, table, null, seek: false,
            charged: where is null ? null : ChargedIndex(BuildBaseTableSeekSource(table), ConjunctsOf([where]), keyed: null, seeks: false, batch));
        if (target.Snapshot is not { } scanned)
            return BatchContext.WrapWithRowConflictChecks(table, batch, plan);
        var io = batch.Connection.StatementIo?.Touch(table);
        _ = io?.ScanCount += 1;
        return AsTheTargetsRows(table, target, BatchContext.SnapshotRows(table, batch, scanned, io, target.Rows).Select(static row => row.Bytes), new([], thenClustered: true, unplaced: 0));
    }

    /// <summary>
    /// A snapshot's <paramref name="rows"/>, which come in the heap's order and
    /// then the version chains', in the <paramref name="order"/> of the read
    /// that finds them, each where <paramref name="target"/> looks for the row
    /// it was handed last.
    /// </summary>
    private static IEnumerable<byte[]> AsTheTargetsRows(HeapTable table, TargetRead target, IEnumerable<byte[]> rows, ClusteredScan.SeekOrder order)
    {
        var places = order.PlacesIn(table);
        var found = new List<(SqlValue[] Place, (int Page, int Slot) Address, byte[] Row)>();
        foreach (var row in rows)
            found.Add((places.Of(row), target.Rows.Newest, row));
        foreach (var (_, address, row) in found.OrderBy(static row => row.Place, Comparer<SqlValue[]>.Create(places.Compare)).ThenBy(static row => row.Address))
        {
            target.Met = address;
            target.Rows.Record(row, address.Page, address.Slot);
            yield return row;
        }
    }

    /// <summary>The rows a <paramref name="snapshot"/> of <paramref name="table"/> sees, in its clustered key's order as a scan of what stands reads them, or the heap's without one.</summary>
    internal static IEnumerable<(int Page, int Slot, byte[] Bytes)> SnapshotRowsInKeyOrder(HeapTable table, BatchContext batch, long snapshot, IoTableCounts? io)
    {
        var places = new ClusteredScan.SeekOrder([], thenClustered: true, unplaced: 0).PlacesIn(table);
        return BatchContext.SnapshotRows(table, batch, snapshot, io)
            .Select(row => (Place: places.Of(row.Bytes), Row: row))
            .OrderBy(static row => row.Place, Comparer<SqlValue[]>.Create(places.Compare))
            .ThenBy(static row => (row.Row.Page, row.Row.Slot))
            .Select(static row => row.Row);
    }

    // The rows SeekMutationTarget finds, and how; false where it finds no seek.
    private static bool TryListMutationSeek(
        HeapTable table, BooleanExpression where, BatchContext batch, [NotNullWhen(true)] out List<(int Page, int Slot)>? candidates, out int seeks, out SeekListing listing)
    {
        var listedAt = Volatile.Read(ref table.Heap.MutationGeneration);
        var source = BuildBaseTableSeekSource(table);
        seeks = 1;

        var conjuncts = new List<BooleanExpression>();
        foreach (var predicate in EmbedVariables([where], batch))
            predicate.CollectConjuncts(conjuncts);

        // A small uncorrelated `col IN (SELECT …)`, or a subquery's one value,
        // drives the write from its values as it drives a read, so that it
        // waits for no row the seek never meets — over a target holding any
        // (measured 2026-10-08: a DELETE over an empty table, 3.8 → 4.7 µs).
        var drivesFromSubqueries = table.Heap.RowCount != 0;
        var equalities = CollectColumnEqualities(source, conjuncts, allowCorrelatedColumnValue: false, probeTable: drivesFromSubqueries ? table : null, probeBatch: batch);
        var bounds = CollectRangeBounds(source, conjuncts, allowCorrelatedColumnValue: false, probeTable: drivesFromSubqueries ? table : null, probeBatch: batch);
        RecordSemiJoinKeys(source, table, batch, outerResolver: null, conjuncts, equalities, bounds);

        if (NullSeek.Find(source, table, conjuncts, batch, outerResolver: null, equalities) is { } nulls && !nulls.SpansTooMuch())
        {
            candidates = nulls.ListForWrite(source, out listing);
            IndexUsageAccounting.NoteRead(batch, table, nulls.Sought, seek: true, equality: true);
            return true;
        }

        if (equalities.Count != 0
            && TryComputeEqualityCandidates(source, table, batch, outerResolver: null, equalities, bounds, out candidates, out _, out _, out seeks, out var eqKeyed, out var order, orRange: true))
        {
            IndexUsageAccounting.NoteRead(batch, table, eqKeyed, seek: true, equality: true, charged: ChargedIndex(source, conjuncts, eqKeyed, seeks: true, batch));
            listing = new(source, null, equalities, bounds, order, listedAt);
            return true;
        }

        if (TryComputeUnionCandidates(
            source, table, batch, outerResolver: null, conjuncts, allowCorrelatedColumnValue: false, planSources: null,
            out candidates, out _))
        {
            IndexUsageAccounting.NoteRead(batch, table, null, seek: true);
            listing = new(source, null, null, null, new([], thenClustered: true, ClusteredScan.OrderAsScanned(table, candidates)), listedAt, conjuncts);
            return true;
        }

        if (TryComputeRangeCandidates(source, table, batch, outerResolver: null, bounds, out candidates, out order, scanLocks: true))
        {
            int[]? ranged = FindRangeLeadingKey(table, bounds, out _) is { } rangeKey ? [rangeKey[0]] : null;
            IndexUsageAccounting.NoteRead(batch, table, ranged, seek: true, charged: ChargedIndex(source, conjuncts, ranged, seeks: true, batch));
            listing = new(source, null, null, bounds, order, listedAt);
            return true;
        }

        // No seekable equality or range conjunct: caller keeps its full scan.
        candidates = null;
        listing = default;
        return false;
    }

    /// <summary>
    /// Whether <paramref name="where"/> is wholly a seek of
    /// <paramref name="table"/>'s clustered key — equalities on a leading run
    /// of its columns, then at most one more column bounded by a range, each
    /// against a value the row doesn't supply, and nothing else — the shape
    /// real's plan writes through the seek itself rather than reading the row
    /// first, so a single-table UPDATE or DELETE of it waits on another
    /// session's row in X rather than U (probed 2026-10-07 against SQL Server
    /// 2025: <c>WHERE k = 5</c>, <c>k &gt;= 5</c> and <c>a = 1 AND b &gt;= 2</c>
    /// wait <c>LCK_M_X</c>; a residual predicate, a range ahead of another
    /// column, <c>k IN (1, 5)</c> and a scan wait <c>LCK_M_U</c>). A
    /// <paramref name="top"/> stands between the read and the write, which are
    /// then apart, unless it limits nothing (<see cref="ReadsAheadOfTop"/>).
    /// </summary>
    internal static bool WhereIsClusteredKeySeek(HeapTable table, BooleanExpression where, DmlTopLimit? top = null)
    {
        var source = BuildBaseTableSeekSource(table);
        var conjuncts = new List<BooleanExpression>();
        where.CollectConjuncts(conjuncts);
        return IsClusteredKeySeek(table, source, conjuncts, value => IsStableValueSide(value, source, allowCorrelatedColumnValue: false, planSources: null), top);
    }

    /// <summary>
    /// <see cref="WhereIsClusteredKeySeek"/> for a joined UPDATE or DELETE,
    /// whose plan real folds the same way when every source beside the target
    /// is one row of constants — a one-row <c>VALUES</c>, a FROM-less
    /// <c>SELECT</c>, a CTE or <c>APPLY</c> body of one, and any query reading
    /// only such rows (<see cref="FoldsToConstants"/>) — so that a column of
    /// theirs is a constant too: the target's predicates, its inner joins'
    /// <c>ON</c> conditions with the <c>WHERE</c>, then seek the clustered key
    /// and the write waits in X (probed 2026-10-08 and 2026-10-17 against SQL
    /// Server 2025).
    /// A table, a table variable, a derived table reading one, two
    /// <c>VALUES</c> rows, an outer join's <c>ON</c> and an <c>IN</c> or
    /// <c>EXISTS</c> over the constants keep the read, which waits in U.
    /// </summary>
    internal static bool JoinedWriteIsClusteredKeySeek(HeapTable table, FromSource[] sources, int targetIndex, JoinSpec[] joins, BooleanExpression? where, DmlTopLimit? top)
    {
        for (var i = 0; i < sources.Length; i++)
        {
            if (i != targetIndex && !(sources[i].LateralPlan is { } plan && FoldsToConstants(plan)))
                return false;
        }
        var target = sources[targetIndex];
        var conjuncts = new List<BooleanExpression>();
        foreach (var join in joins)
        {
            if (join is { Kind: JoinKind.Inner, OnPredicate: { } on })
                on.CollectConjuncts(conjuncts);
        }
        where?.CollectConjuncts(conjuncts);
        // A comparison of the constants alone folds away.
        _ = conjuncts.RemoveAll(conjunct =>
            (conjunct.TryGetEqualityOperands(out var left, out var right) || conjunct.TryGetRangeOperands(out left, out _, out right))
            && IsConstantAcrossJoin(left, sources, targetIndex) && IsConstantAcrossJoin(right, sources, targetIndex));
        return IsClusteredKeySeek(table, target, conjuncts, value => IsConstantAcrossJoin(value, sources, targetIndex), top);
    }

    /// <summary>
    /// Whether <paramref name="plan"/> yields at most one row computed from
    /// constants alone: one row of constants, or a query whose every source is
    /// one, however nested — a CTE or derived table over a <c>VALUES</c> row,
    /// with a <c>TOP</c>, a <c>WHERE</c> or a projection of its own — which
    /// real folds as it folds the row itself (probed 2026-10-17 against SQL
    /// Server 2025); grouping, a window or a set operation keeps it a query.
    /// </summary>
    private static bool FoldsToConstants(Selection plan) =>
        plan.IsSingleConstantRow
        || (plan is { IsSetOperationResult: false, UnionAllBranches: null, IsGrouped: false, HasWindows: false, BranchFromSources: { Length: > 0 } sources }
            && Array.TrueForAll(sources, static source => source.LateralPlan is { } inner && FoldsToConstants(inner)));

    /// <summary>Whether <paramref name="value"/> is fixed across a joined write's walk: constants, variables and the one-row constant sources' columns.</summary>
    private static bool IsConstantAcrossJoin(Expression value, FromSource[] sources, int targetIndex)
    {
        while (value.PureConversionOperand is { } inner)
            value = inner;
        return value switch
        {
            Value => true,
            VariableReference => true,
            Reference reference => FindSourceColumn(sources, reference.ReferencedName).SourceIndex is var at && at >= 0 && at != targetIndex,
            TwoSidedExpression arithmetic => arithmetic.BothOperandsMatch(operand => IsConstantAcrossJoin(operand, sources, targetIndex)),
            Negate negate => IsConstantAcrossJoin(negate.Operand, sources, targetIndex),
            _ => false,
        };
    }

    /// <summary>
    /// Whether real's plan keeps <paramref name="top"/>, reading the rows ahead
    /// of it apart from writing them: any but <c>TOP (100) PERCENT</c> and,
    /// where the seek finds <paramref name="oneRow"/> at most, <c>TOP (1)</c>,
    /// each written as a constant; a <c>SET ROWCOUNT</c> is none (probed
    /// 2026-12-28 against SQL Server 2025, <c>tools/concurrency</c>,
    /// <c>top-writes</c>).
    /// </summary>
    private static bool ReadsAheadOfTop(DmlTopLimit? top, bool oneRow) =>
        top is { } limit && !(limit.Percent ? limit.Written == 100 : oneRow && limit.Written == 1);

    /// <summary>
    /// The shape <see cref="WhereIsClusteredKeySeek"/> describes, over
    /// <paramref name="conjuncts"/> read against <paramref name="source"/>,
    /// each column's value side judged by <paramref name="stable"/>, under a
    /// <paramref name="top"/> that leaves the read with the write.
    /// </summary>
    private static bool IsClusteredKeySeek(HeapTable table, FromSource source, List<BooleanExpression> conjuncts, Func<Expression, bool> stable, DmlTopLimit? top)
    {
        if (KeyLockGroup.RowGroupOf(table) is not { } clustered)
            return false;
        var equal = new HashSet<int>();
        var ranged = new HashSet<int>();
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetEqualityOperands(out var left, out var right))
            {
                if (!SeeksColumn(source, left, right, stable, out var ordinal) && !SeeksColumn(source, right, left, stable, out ordinal))
                    return false;
                _ = equal.Add(ordinal);
            }
            else if (conjunct.TryGetRangeOperands(out left, out _, out right))
            {
                if (!SeeksColumn(source, left, right, stable, out var ordinal) && !SeeksColumn(source, right, left, stable, out ordinal))
                    return false;
                _ = ranged.Add(ordinal);
            }
            else if (conjunct.TryGetBetweenOperands(out var value, out var lower, out var upper)
                && TryIdentifyIndexableColumn(source, value, out var betweenOrdinal)
                && stable(lower)
                && stable(upper))
            {
                _ = ranged.Add(betweenOrdinal);
            }
            else
            {
                return false;
            }
        }

        var keys = clustered.Ordinals;
        var prefix = 0;
        while (prefix < keys.Length && equal.Contains(keys[prefix]))
            prefix++;
        var seeked = keys.AsSpan(0, prefix);
        foreach (var ordinal in equal)
        {
            if (!seeked.Contains(ordinal))
                return false;
        }
        foreach (var ordinal in ranged)
        {
            if (!seeked.Contains(ordinal) && (prefix == keys.Length || keys[prefix] != ordinal))
                return false;
        }
        return (prefix != 0 || ranged.Contains(keys[0])) && !ReadsAheadOfTop(top, oneRow: prefix == keys.Length && clustered.IsUnique);

        static bool SeeksColumn(FromSource source, Expression columnSide, Expression valueSide, Func<Expression, bool> stable, out int ordinal) =>
            TryIdentifyIndexableColumn(source, columnSide, out ordinal) && stable(valueSide);
    }

    /// <summary>
    /// The key lock group of the nonclustered index or key a single-table
    /// write's seek (<see cref="SeekMutationTarget"/>) reaches its rows
    /// through — chosen as that seek chooses, the longest equality prefix and
    /// then a leading range — or null when it seeks the clustered key, unions
    /// seeks or scans. Real reads such a row's index key under U before it
    /// waits on the row (probed 2026-10-07 against SQL Server 2025).
    /// </summary>
    internal static KeyLockGroup? MutationSeekIndex(HeapTable table, BooleanExpression where)
    {
        var source = BuildBaseTableSeekSource(table);
        var conjuncts = new List<BooleanExpression>();
        where.CollectConjuncts(conjuncts);
        var equalities = new Dictionary<int, Expression[]>();
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetEqualityOperands(out var left, out var right))
            {
                _ = TryRecordColumnEquality(source, left, right, equalities, allowCorrelatedColumnValue: false)
                    || TryRecordColumnEquality(source, right, left, equalities, allowCorrelatedColumnValue: false);
                continue;
            }
            if (conjunct.TryGetEqualityFamily(out var family))
                _ = TryRecordEqualityFamily(source, family, equalities, allowCorrelatedColumnValue: false);
        }
        var bounds = CollectRangeBounds(source, conjuncts, allowCorrelatedColumnValue: false);

        object? owner = null;
        if (equalities.Count != 0)
        {
            var bestLen = 0;
            var bestContinues = false;
            foreach (var key in table.KeyConstraints)
                Consider(key, key.StorageOrdinals);
            foreach (var index in table.Indexes)
                Consider(index, [.. index.KeyColumns.Select(static column => column.StorageOrdinal)]);

            void Consider(object candidate, int[] ordinals)
            {
                var len = 0;
                while (len < ordinals.Length && equalities.ContainsKey(ordinals[len]))
                    len++;
                var continues = len > 0 && len < ordinals.Length && bounds.ContainsKey(ordinals[len]);
                if (len > bestLen || (len == bestLen && len > 0 && continues && !bestContinues))
                    (bestLen, bestContinues, owner) = (len, continues, candidate);
            }
        }
        else if (FindRangeLeadingKey(table, bounds, out _) is [var ordinal, ..])
        {
            owner = table.KeyConstraints.Find(key => key.StorageOrdinals is [var first, ..] && first == ordinal)
                ?? (object?)table.Indexes.Find(index => index.KeyColumns is [var first, ..] && first.StorageOrdinal == ordinal);
        }
        return owner switch
        {
            KeyConstraint { IsClustered: false } or Storage.Index { IsClustered: false } => KeyLockGroup.For(table, owner),
            _ => null,
        };
    }

    /// <summary>
    /// A per-source-row target seeker for a MERGE whose <c>ON</c> carries a
    /// seekable equality on the target's leading key / index prefix — returns
    /// <c>null</c> when no such equality exists (caller keeps its
    /// <c>target × source</c> scan). The <c>ON</c> conjunct <c>t.k = s.k</c> is
    /// the correlated-seek shape: <c>t.k</c> resolves to the (single-source)
    /// target so it's the column side, <c>s.k</c> doesn't so it's a stable outer
    /// value — exactly what the SELECT path's correlated subquery seek already
    /// recognizes (<c>allowCorrelatedColumnValue: true</c>). The returned delegate
    /// takes one source row's resolver and yields the matching target rows; a NULL
    /// or non-matching probe yields nothing (a valid empty match for that source).
    /// The structural test (does some key's lead column carry an equality?) is run
    /// once here, so per-source the delegate only evaluates probes and seeks. The
    /// caller still re-runs the full <c>ON</c> predicate per candidate — the seek
    /// keys on the equality prefix only, so a residual <c>ON</c> term
    /// (<c>… AND t.active = 1</c>) and a stale cache entry are both filtered there.
    /// </summary>
    internal static Func<Func<MultiPartName, SqlValue>, IEnumerable<(int Page, int Slot, byte[] Bytes)>>? TryPrepareMergeTargetSeek(
        HeapTable table, string? targetQualifier, BooleanExpression on, BatchContext batch, long? snapshot)
    {
        var source = BuildBaseTableSeekSource(table, targetQualifier);

        var conjuncts = new List<BooleanExpression>();
        on.CollectConjuncts(conjuncts);

        var equalities = new Dictionary<int, Expression[]>();
        foreach (var conjunct in conjuncts)
        {
            if (conjunct.TryGetEqualityOperands(out var left, out var right))
            {
                _ = TryRecordColumnEquality(source, left, right, equalities, allowCorrelatedColumnValue: true)
                    || TryRecordColumnEquality(source, right, left, equalities, allowCorrelatedColumnValue: true);
                continue;
            }
            if (conjunct.TryGetEqualityFamily(out var family))
                _ = TryRecordEqualityFamily(source, family, equalities, allowCorrelatedColumnValue: true);
        }

        var bounds = CollectRangeBounds(source, conjuncts, allowCorrelatedColumnValue: true);
        return HasSeekableLeadingPrefix(table, equalities) ? Seek : null;

        IEnumerable<(int Page, int Slot, byte[] Bytes)> Seek(Func<MultiPartName, SqlValue> outerResolver) =>
            TryComputeEqualityCandidates(source, table, batch, outerResolver, equalities, bounds, out var candidates, out _, out _, out var seeks, out _, out _)
                ? snapshot is { } at ? AtSnapshot(at, candidates, seeks) : MaterializeMutationCandidates(table, candidates, batch, seeks)
                : [];

        IEnumerable<(int Page, int Slot, byte[] Bytes)> AtSnapshot(long at, List<(int Page, int Slot)> candidates, int seeks)
        {
            var addresses = new RowAddressMap(newestOnly: true);
            foreach (var bytes in MaterializeSnapshotCandidates(table, batch, at, candidates, ColumnsSoughtBy(equalities, bounds), seeks, addresses))
                yield return (addresses.Newest.Page, addresses.Newest.Slot, bytes);
        }
    }

    // True when some key / index's leading column carries a recorded equality —
    // the structural precondition for a seek (independent of probe values, so a
    // per-source NULL probe later reads as an empty match, not "unseekable").
    private static bool HasSeekableLeadingPrefix(HeapTable table, Dictionary<int, Expression[]> equalities)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (key.StorageOrdinals.Length > 0 && equalities.ContainsKey(key.StorageOrdinals[0]))
                return true;
        }
        foreach (var index in table.Indexes)
        {
            if (index.KeyColumns.Length > 0 && equalities.ContainsKey(index.KeyColumns[0].StorageOrdinal))
                return true;
        }
        return false;
    }

    // Minimal single-source view of a base table for a seek: real column names +
    // storage metadata so TryIdentifyIndexableColumn resolves the predicate's
    // column references, under the given qualifier (the target alias of a MERGE or
    // a joined write, or the table's own name), or however they are written for a
    // single-table UPDATE / DELETE, which gives none. The Rows stream
    // is unused — the seek reads addresses straight from the heap's cache.
    private static FromSource BuildBaseTableSeekSource(HeapTable table, string? qualifier = null)
    {
        var alone = qualifier is null;
        var columnNames = new string[table.Columns.Length];
        for (var i = 0; i < columnNames.Length; i++)
            columnNames[i] = table.Columns[i].Name;
        return new FromSource(
            qualifier: qualifier ?? table.Name,
            columnNames: columnNames,
            columns: table.Columns,
            storedSchema: table.StoredColumns,
            storageOrdinals: table.StorageOrdinals,
            lobStore: table.Heap,
            rows: [],
            unaliasedName: !alone && table.OwningDatabase is { } database && table.Names.Equals(qualifier, table.Name)
                ? new MultiPartName(database.Name).WithAddedPart(PermissionEnforcement.SchemaNameFor(database, table.SchemaId)).WithAddedPart(table.Name)
                : null)
        {
            ColumnNaming = table.Naming,
            IsAlone = alone,
        };
    }

    // The mutation analogue of MaterializeWithLockChecks: dedup + tombstone-skip
    // over the seeked candidates, yielding each live row's address and bytes. No
    // per-row lock touch (the mutation path X-locks only what it commits) and no
    // live-key verify (the mutation loop's full-predicate re-check is the residual
    // filter, exactly as the query path leans on its residual WHERE).
    private static IEnumerable<(int Page, int Slot, byte[] Bytes)> MaterializeMutationCandidates(
        HeapTable table, List<(int Page, int Slot)> candidates, BatchContext batch, int seeks)
    {
        var io = batch.Connection.StatementIo?.Touch(table);
        _ = io?.ScanCount += seeks;
        var lastPage = -1;
        var seen = new HashSet<(int, int)>();
        foreach (var (page, slot) in candidates)
        {
            if (!seen.Add((page, slot)))
                continue;
            if (table.Heap.ReadLiveRow(page, slot) is { } bytes)
            {
                io?.Enter(page, ref lastPage);
                yield return (page, slot, bytes);
            }
        }
    }

    // The columns a seek lists its rows by, as RowVersionChain.ChangedColumns has them.
    private static ulong ColumnsSoughtBy(Dictionary<int, Expression[]>? equalities, Dictionary<int, RangeBoundExprs>? bounds)
    {
        var columns = 0UL;
        if (equalities is not null)
        {
            foreach (var (ordinal, _) in equalities)
                columns |= RowDecoder.ColumnBit(ordinal);
        }
        if (bounds is not null)
        {
            foreach (var (ordinal, _) in bounds)
                columns |= RowDecoder.ColumnBit(ordinal);
        }
        return columns;
    }

    // Snapshot / RCSI candidate materialization. Mirrors the snapshot branch of
    // BatchContext.WrapWithRowConflictChecks, but over the seeked candidate set
    // rather than the whole heap. Two sources, deduplicated by slot:
    //   1. Bucket candidates — live rows whose CURRENT key matched the probe.
    //      Each resolves to the version visible at the snapshot (live bytes when
    //      the row carries no chain), or drops out when not visible.
    //   2. Version-chain sweep — the slots in RowVersions changed in a column
    //      of `soughtBy`, those the candidates were listed by, or deleted.
    //      These are the only rows whose snapshot-visible key can differ from
    //      their live key (so a live-key-only bucket lookup could miss them)
    //      plus tombstoned slots whose pre-delete version a pre-delete snapshot
    //      still sees. The rows a session is inserting, or updating in other
    //      columns, however many, are none of them. The whole-table scan this
    //      replaces reads every slot, each of these among them, so the seek is
    //      never more expensive than the scan it supplants.
    // Each slot resolves once, against its chain as it stood with the slot
    // (VersionStore.ReadSnapshotSlot), as the scan's do.
    // The matched equality conjuncts stay in the residual WHERE, so any candidate
    // whose resolved version doesn't actually match the probe is filtered there.
    private static IEnumerable<byte[]> MaterializeSnapshotCandidates(
        HeapTable table, BatchContext batch, long snapshotXid, List<(int Page, int Slot)> bucketCandidates, ulong soughtBy, int seeks = 1, RowAddressMap? writeTargetAddresses = null)
    {
        var io = batch.Connection.StatementIo?.Touch(table);
        _ = io?.ScanCount += seeks;
        var lastPage = -1;
        var reader = batch.Connection.LockOwner;
        // A point seek's one candidate needs no set to tell it from the
        // chains' slots.
        var seen = bucketCandidates.Count > 1 ? new HashSet<(int, int)>() : null;
        var addresses = writeTargetAddresses ?? batch.CurrentStatement.RowAddresses;
        // A row another request of the transaction wrote while the statement
        // waited on its client reads as the statement found it.
        var ownWrites = new BatchContext.OwnWriteView(batch, table);

        foreach (var (page, slot) in bucketCandidates)
        {
            if (seen is not null && !seen.Add((page, slot)))
                continue;
            _ = table.Heap.TryReadSlot(page, slot, out var current, out var sequence);
            if ((ownWrites.TryRead(batch, table, (page, slot), out var found) ? found : Storage.VersionStore.ReadSnapshotSlot(table, (page, slot), current, sequence, snapshotXid, reader)) is { } resolved)
            {
                io?.Enter(page, ref lastPage);
                addresses?.Record(resolved, page, slot);
                yield return resolved;
            }
        }

        if ((Volatile.Read(ref table.Heap.VersionsChangedColumns) & soughtBy) == 0)
            yield break;
        foreach (var (address, chain) in table.Heap.RowVersions)
        {
            if ((Volatile.Read(ref chain.ChangedColumns) & soughtBy) == 0)
                continue;
            var (page, slot) = address;
            if (seen is null ? bucketCandidates.Count == 1 && bucketCandidates[0] == address : !seen.Add((page, slot)))
                continue;
            _ = table.Heap.TryReadSlot(page, slot, out var current, out var sequence);
            if ((ownWrites.TryRead(batch, table, (page, slot), out var found) ? found : Storage.VersionStore.ReadSnapshotSlot(table, (page, slot), current, sequence, snapshotXid, reader)) is { } bytes)
            {
                addresses?.Record(bytes, page, slot);
                yield return bytes;
            }
        }
    }

    // A value side that is constant across the source's rows and free of side
    // effects, so evaluating it once for the seek and again in the residual WHERE
    // is harmless. Pure conversion wrappers (CAST / CONVERT / parens) are peeled
    // first — `id = CAST(@v AS bigint)` is as stable as `id = @v`, matching real
    // SQL Server keeping the cast sargable. The stable leaves are a literal, a
    // session variable, a column reference that escapes to the enclosing
    // scope (see IsEnclosingScopeReference), or a node that reads no row
    // (Expression.IsRowIndependent — the statement's frozen clock, a DATEADD
    // over it), so `d > DATEADD(day, -7, GETDATE())` seeks as real's runtime
    // constant does. An arithmetic node (which is how the parser represents a
    // negative literal: `-1` is `0 - 1`) is stable when both its operands are —
    // a deterministic operator over row-invariant operands is itself
    // row-invariant, so `id = -1` / `id = @v + 1` seek too, and the recursion
    // still excludes a column of the plan's own FROM or a non-deterministic /
    // side-effecting function / subquery leaf (those decline). Any other call or
    // CASE is stable when all it computes from is: `code = UPPER(@c)`,
    // `id = COALESCE(@p, 0)` and `id = dbo.f(@p)`, whether real inlines the
    // function or runs it, seek on real, a write waiting in X as by a constant
    // (probed 2026-12-29 against SQL Server 2025).
    // <paramref name="allowCorrelatedColumnValue"/> is false at a site with no
    // enclosing scope to read a column from (a single-table mutation), where no
    // column reference can be a probe value at all.
    // <paramref name="planSources"/> is the whole FROM of the plan being
    // narrowed, passed when narrowing ONE source of a multi-source FROM so a
    // sibling's column is recognized as such; null means the narrowed source is
    // the whole FROM.
    private static bool IsStableValueSide(
        Expression expression, FromSource source, bool allowCorrelatedColumnValue = true, FromSource[]? planSources = null)
    {
        while (expression.PureConversionOperand is { } inner)
            expression = inner;
        return expression switch
        {
            Value => true,
            VariableReference => true,
            Reference reference => allowCorrelatedColumnValue && IsEnclosingScopeReference(reference, source, planSources),
            TwoSidedExpression arithmetic => arithmetic.BothOperandsMatch(
                operand => IsStableValueSide(operand, source, allowCorrelatedColumnValue, planSources)),
            Negate negate => IsStableValueSide(negate.Operand, source, allowCorrelatedColumnValue, planSources),
            // A function reading no row — the statement's clock, a DATEADD
            // over it — is a bound as fixed as a variable.
            _ => expression.IsRowIndependent || ComputesFromStableValues(expression, source, allowCorrelatedColumnValue, planSources),
        };
    }

    // Whether every column the expression reads is an enclosing query's, and
    // nothing in it draws anew. With `subqueries`, a scalar subquery is taken
    // for a value and listed there, for the caller to judge.
    private static bool ComputesFromStableValues(
        Expression expression, FromSource source, bool allowCorrelatedColumnValue, FromSource[]? planSources, List<ScalarSubqueryExpression>? subqueries = null)
    {
        var state = (Stable: true, source, allowCorrelatedColumnValue, planSources, subqueries);
        expression.Walk(ref state, static (node, shape, ref state) =>
        {
            if (state.subqueries is { } listed && node is ScalarSubqueryExpression subquery)
            {
                listed.Add(subquery);
                return true;
            }
            state.Stable &= (node is UserFunctionCall || Repeats(node, shape))
                && (node is not Reference reference || (state.allowCorrelatedColumnValue && IsEnclosingScopeReference(reference, state.source, state.planSources)));
            return state.Stable;
        });
        return state.Stable;
    }

    /// <summary>
    /// Classifies a column reference on a seek's value side, which is what
    /// decides whether that value is fixed for the whole narrowing.
    /// <list type="bullet">
    /// <item>It resolves in the plan's own FROM — the narrowed source itself or
    /// a <b>sibling</b> of the same query — so it varies row by row and (for a
    /// sibling) isn't even readable before the join runs. Declines.</item>
    /// <item>It resolves in none of them, so at runtime
    /// <see cref="ResolveAcrossTuple"/> hands it to the <b>enclosing scope's</b>
    /// resolver — a correlated outer row, or the left row a join / <c>APPLY</c>
    /// already buffered. That value is fixed for the duration of one execution
    /// of this plan (the plan is what re-executes per enclosing row), so it can
    /// anchor the seek exactly as a variable does. Accepts.</item>
    /// </list>
    /// The resolution runs against the same <see cref="FindSourceColumn"/> the
    /// per-row resolver uses, so the two agree on which names are local by
    /// construction. Whether an enclosing resolver is actually installed doesn't
    /// enter into it: a name resolving nowhere would have failed to bind, and a
    /// probe evaluated without a resolver reads NULL and simply declines the
    /// seek.
    /// </summary>
    private static bool IsEnclosingScopeReference(Reference reference, FromSource source, FromSource[]? planSources)
        => FindSourceColumn(planSources ?? [source], reference.ReferencedName).SourceIndex < 0;
}
