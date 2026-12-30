using SqlServerSimulator.Parser.Aggregators;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Per-group state for a single aggregate function. The Selection executor
/// creates one fresh instance per <see cref="AggregateExpression"/> per
/// group via <see cref="Create"/>, streams input rows through
/// <see cref="Add"/>, and reads the final result via <see cref="Result"/>.
/// </summary>
/// <remarks>
/// Aggregators are single-threaded by contract; they live for the duration
/// of one query's execution and are never shared across queries or threads.
/// Each implementation defines its own NULL semantics — most skip NULL on
/// <see cref="Add"/>, while <c>COUNT(*)</c> counts NULL rows. Empty-input
/// behavior is also per-aggregate (COUNT returns 0; everything else NULL).
/// </remarks>
internal abstract class Aggregator
{
    public abstract void Add(SqlValue value);

    public abstract SqlValue Result();

    /// <summary>
    /// Whether this instance supports <see cref="Remove"/> — i.e. can undo an
    /// earlier <see cref="Add"/> so a sliding window frame can be maintained
    /// incrementally. Defaults to <c>false</c>; the window executor only calls
    /// <see cref="Remove"/> after checking this, and a removable instance is
    /// requested via <see cref="Create"/>'s <c>removable</c> flag (some
    /// aggregators need a heavier removal-capable representation).
    /// </summary>
    public virtual bool CanRemove => false;

    /// <summary>
    /// Reverses one prior <see cref="Add"/> of <paramref name="value"/>. Only
    /// valid when <see cref="CanRemove"/>; the value must have been added
    /// before. NULL inputs are no-ops on the matching <see cref="Add"/>, so
    /// removing a NULL is likewise a no-op.
    /// </summary>
    public virtual void Remove(SqlValue value) =>
        throw new NotSupportedException($"{this.GetType().Name} does not support incremental removal.");

    /// <summary>
    /// Whether the answer is worked out from a running total, which a window
    /// reads for a frame through <see cref="Restart"/> or
    /// <see cref="ResultSince"/> rather than by removing rows: a value that
    /// left a <c>float</c> total would go on costing it digits.
    /// </summary>
    public virtual bool KeepsRunningTotal => false;

    /// <summary>Empties the total, for a frame added up afresh. Only valid when <see cref="KeepsRunningTotal"/>.</summary>
    public virtual void Restart() =>
        throw new NotSupportedException($"{this.GetType().Name} keeps no running total.");

    /// <summary>
    /// The answer for the rows this has that <paramref name="earlier"/> hasn't,
    /// from the difference of their totals: <paramref name="earlier"/> holds a
    /// leading part of the same rows. Only valid when
    /// <see cref="KeepsRunningTotal"/>.
    /// </summary>
    public virtual SqlValue ResultSince(Aggregator earlier) =>
        throw new NotSupportedException($"{this.GetType().Name} keeps no running total.");

    /// <summary>
    /// Folds <paramref name="other"/>'s accumulated state into this one, so a
    /// group whose rows were split across two accumulators reads as if one
    /// accumulator had seen them all. <paramref name="other"/> must be the same
    /// concrete kind, built from the same <see cref="AggregateExpression"/>;
    /// it is dead afterwards.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when the fold is <b>exact</b> — the merged state
    /// is the state a single serial pass over the concatenated rows would have
    /// reached, value for value. <see langword="false"/> when it isn't, which
    /// aborts the parallel attempt and re-runs the statement serially.
    /// </returns>
    /// <remarks>
    /// The default is <see langword="false"/>: a kind whose merge is inexact
    /// (the <c>double</c>-accumulating statistical family, where partial sums
    /// re-associate) or order-dependent (<c>STRING_AGG</c>, the JSON
    /// aggregates) declines by saying nothing. The engagement gate in
    /// <c>Selection.Execution.AggregateParallel.cs</c> refuses those kinds up
    /// front so the decline costs no work; this default is the second net.
    /// </remarks>
    public virtual bool TryMergeFrom(Aggregator other) => false;

    /// <summary>
    /// Builds a fresh aggregator for the given expression. Caller supplies
    /// the operand's resolved type (some aggregators use it to choose an
    /// accumulator) and the aggregate's overall result type (used to size
    /// the returned <see cref="SqlValue"/>). The Selection executor calls
    /// this once per group; aggregators don't outlive a single group.
    /// <para>
    /// <paramref name="removable"/> asks for a representation that supports
    /// <see cref="Remove"/> (set by the window executor for sliding frames
    /// whose start advances). It only changes the shape of aggregators that
    /// would otherwise be cheaper without removal support — notably MIN / MAX,
    /// which keeps a single running extreme unless asked to track a removable
    /// multiset. Aggregators that are intrinsically removable (or never) ignore
    /// it.
    /// </para>
    /// <para>
    /// <paramref name="batch"/> hands SUM and AVG the session settings a total
    /// answers to — an overflow NULL under <c>ANSI_WARNINGS OFF</c>, a decimal
    /// AVG refused under <c>NUMERIC_ROUNDABORT</c>; without one, both raise.
    /// </para>
    /// </summary>
    public static Aggregator Create(AggregateExpression aggregate, SqlType operandType, SqlType resultType, bool removable = false, BatchContext? batch = null)
    {
        var aggregator = CreateFor(aggregate, operandType, resultType, removable);
        if (aggregator is Aggregators.NumericAggregatorBase numeric)
            numeric.Batch = batch;
        else if (aggregator is ProductAggregator product)
            product.Batch = batch;
        else if (aggregator is StatisticalAggregator statistical)
            statistical.Batch = batch;
        return aggregator;
    }

    private static Aggregator CreateFor(AggregateExpression aggregate, SqlType operandType, SqlType resultType, bool removable) => aggregate.Kind switch
    {
        AggregateKind.Count => CountsUncountable(aggregate, operandType)
            ? throw SimulatedSqlException.OperandDataTypeInvalid(operandType, "count", CountState(aggregate))
            : new CountAggregator(isStar: aggregate.Operand is null || aggregate.CountsRowsOnly, isBigCount: false, distinct: aggregate.Distinct),
        AggregateKind.CountBig => CountsUncountable(aggregate, operandType)
            ? throw SimulatedSqlException.OperandDataTypeInvalid(operandType, "count_big", CountState(aggregate))
            : new CountAggregator(isStar: aggregate.Operand is null || aggregate.CountsRowsOnly, isBigCount: true, distinct: aggregate.Distinct),
        AggregateKind.ApproxCountDistinct => new CountAggregator(isStar: false, isBigCount: true, distinct: true),
        AggregateKind.Max => operandType.IsUnorderable || operandType is BitSqlType
            ? throw MinMaxRejection(operandType, "max", aggregate.Operand)
            : new MinMaxAggregator(resultType, isMax: true, removable),
        AggregateKind.Min => operandType.IsUnorderable || operandType is BitSqlType
            ? throw MinMaxRejection(operandType, "min", aggregate.Operand)
            : new MinMaxAggregator(resultType, isMax: false, removable),
        AggregateKind.Sum => SumAggregator.Create(resultType, aggregate.Distinct),
        AggregateKind.Avg => AverageAggregator.Create(resultType, aggregate.Distinct),
        AggregateKind.Stdev or AggregateKind.StdevP or AggregateKind.Var or AggregateKind.VarP => new StatisticalAggregator(aggregate.Kind, aggregate.Distinct),
        AggregateKind.StringAgg => new StringAggAggregator(resultType, aggregate.OrderBy),
        AggregateKind.JsonArrayAgg => new JsonArrayAggAggregator(resultType, aggregate.JsonNulls, SqlType.IsJsonText(operandType) || JsonValueRender.ProducesJson(aggregate.Operand!), aggregate.OrderBy),
        AggregateKind.JsonObjectAgg => new JsonObjectAggAggregator(resultType, aggregate.JsonNulls, SqlType.IsJsonText(operandType) || JsonValueRender.ProducesJson(aggregate.Operand!)),
        AggregateKind.ChecksumAgg => new ChecksumAggAggregator(aggregate.Distinct),
        AggregateKind.Product => new ProductAggregator(resultType, aggregate.Distinct),
        AggregateKind.ApproxPercentileCont or AggregateKind.ApproxPercentileDisc
            => new PercentileAggregator(resultType, aggregate.Kind == AggregateKind.ApproxPercentileCont, aggregate.OrderBy![0].Descending),
        AggregateKind.ClrAggregate => new ClrAggregator(aggregate.ClrFunction!, aggregate.Distinct),
        AggregateKind.SpatialAggregate => new SpatialAggregator(aggregate.SpatialMethod, aggregate.SpatialType!),
        _ => throw new NotSupportedException($"Aggregator for {aggregate.Kind} not implemented yet."),
    };

    /// <summary>
    /// MAX / MIN's Msg 8117, with the second error real puts <em>ahead</em> of
    /// it for a spatial operand: the CLR-type Msg 6210 leads the response, so a
    /// caller reading <c>Number</c> sees 6210 and the 8117 follows in
    /// <c>Errors</c>. Every other refused operand reports 8117 alone.
    /// </summary>
    internal static SimulatedSqlException MinMaxRejection(SqlType operandType, string operatorName, Expression? operand) =>
        operandType is EncryptedSqlType encrypted
            ? SimulatedSqlException.EncryptionSchemeMismatch([SqlType.NameRead(operand) ?? "?"], encrypted.SchemeText, "")
        : operandType is SpatialSqlType
            ? SimulatedSqlException.Aggregate([
                SimulatedSqlException.ClrTypeNotFullyComparable(operandType),
                SimulatedSqlException.OperandDataTypeInvalid(operandType, operatorName)])
            : SimulatedSqlException.OperandDataTypeInvalid(operandType, operatorName);

    /// <summary>
    /// COUNT and COUNT_BIG refuse the legacy <c>text</c> / <c>ntext</c> /
    /// <c>image</c> trio outright, even though counting never compares a
    /// value.
    /// <c>xml</c>, <c>json</c> and the spatial types they do count — until a
    /// DISTINCT asks them to fold duplicates, which needs the comparison none
    /// of those families have (<c>json</c> probed 2026-10-02 against SQL
    /// Server 2025). The star form carries no operand to refuse.
    /// </summary>
    private static bool CountsUncountable(AggregateExpression aggregate, SqlType operandType) =>
        aggregate.Operand is not null && !aggregate.CountsRowsOnly
        && (operandType.IsLegacyLob || (aggregate.Distinct && operandType.IsIncomparable));

    /// <summary>
    /// Real reports <c>COUNT(DISTINCT &lt;legacy LOB&gt;)</c> at state 2 and the
    /// undistinct form at state 1 — a split MAX / MIN don't make, where
    /// <c>MAX(DISTINCT …)</c> stays at state 1.
    /// </summary>
    private static byte CountState(AggregateExpression aggregate) =>
        aggregate.Distinct ? (byte)2 : (byte)1;

    /// <summary>Puts the rows of a <c>WITHIN GROUP</c> in order, those of equal keys as real's sort leaves them where there are few enough (<see cref="RunSort"/>).</summary>
    private protected static void SortAsReal<T>(List<T> rows, Comparison<T> keys)
    {
        if (rows.Count <= RunSort.MaxRows)
            RunSort.Sort(rows, keys);
        else
            rows.Sort(keys);
    }
}
