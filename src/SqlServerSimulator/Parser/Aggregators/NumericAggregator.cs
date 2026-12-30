using System.Numerics;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Aggregators;

/// <summary>
/// The DISTINCT / row-count / merge plumbing SUM and AVG share whatever they
/// accumulate in. The accumulator itself lives in a subclass — generic math
/// over a .NET primitive for the integer and float families
/// (<see cref="NumericAggregator{TAccumulator}"/>),
/// <see cref="Decimal38"/> at the promoted result type for the exact-numeric
/// one (<see cref="Decimal38Aggregator"/>).
/// </summary>
internal abstract class NumericAggregatorBase : Aggregator
{
    private readonly bool distinct;
    private readonly HashSet<SqlValue>? seen;

    protected readonly SqlType ResultType;
    protected long Count;

    /// <summary>
    /// The batch the aggregate runs in, whose session decides whether a total
    /// that overflows answers NULL (<see cref="BatchContext.AbsorbsArithmeticFault"/>);
    /// null leaves every overflow an error.
    /// </summary>
    public BatchContext? Batch;

    /// <summary>
    /// A total overflowed under a session that answers NULL for it: the group
    /// reads NULL and takes no further rows, where the other groups and a
    /// <c>COUNT(*)</c> beside it are unaffected (probed 2026-09-25 against SQL
    /// Server 2025).
    /// </summary>
    public bool Overflowed;

    /// <summary>
    /// Lets an <c>int</c> total run past <c>int</c>'s range between answers, as
    /// real's running totals of a wide window frame do (probed 2026-12-30
    /// against SQL Server 2025). A DISTINCT total does too: real adds its
    /// values in ascending order, so one that comes back into range mostly
    /// never left it.
    /// </summary>
    public bool CarriesWideTotals;

    protected NumericAggregatorBase(SqlType resultType, bool distinct)
    {
        this.ResultType = resultType;
        this.distinct = distinct;
        this.CarriesWideTotals = distinct;
        if (distinct)
            this.seen = [];
    }

    public sealed override void Add(SqlValue value)
    {
        if (value.IsNull || this.Overflowed)
            return;
        if (this.distinct && !this.seen!.Add(value))
            return;
        try
        {
            Accumulate(value);
        }
        catch (SimulatedSqlException error) when (this.Absorbs(error))
        {
            return;
        }
        this.Count++;
    }

    public sealed override SqlValue Result() => this.ResultPast(null);

    public sealed override SqlValue ResultSince(Aggregator earlier) => this.ResultPast((NumericAggregatorBase)earlier);

    private SqlValue ResultPast(NumericAggregatorBase? earlier)
    {
        var count = this.Count - (earlier?.Count ?? 0);
        if (this.Overflowed || count == 0)
            return SqlValue.Null(this.ResultType);
        try
        {
            return Finish(count, earlier);
        }
        catch (SimulatedSqlException error) when (this.Absorbs(error))
        {
            // One frame's difference that doesn't fit leaves the totals whole.
            this.Overflowed = earlier is null;
            return SqlValue.Null(this.ResultType);
        }
    }

    /// <summary>
    /// The answer for <paramref name="count"/> rows, at least one, from the
    /// accumulated total, less what <paramref name="earlier"/> had accumulated
    /// where one is given.
    /// </summary>
    protected abstract SqlValue Finish(long count, NumericAggregatorBase? earlier);

    private bool Absorbs(SimulatedSqlException error) =>
        this.Overflowed = this.Batch?.AbsorbsArithmeticFault(error) == true;

    // OVER takes no DISTINCT, whose totals two sets of rows don't share.
    public sealed override bool KeepsRunningTotal => !this.distinct;

    public sealed override void Restart()
    {
        this.Count = 0;
        this.Overflowed = false;
        ClearTotal();
    }

    /// <summary>
    /// Exact for the <see cref="long"/> and <see cref="Decimal38"/>
    /// accumulators the parallel gate admits — integer and decimal addition is
    /// associative, so a partitioned total is the serial total. A DISTINCT
    /// accumulator replays the other side's members through
    /// <see cref="Add"/> rather than adding totals, since a value present on
    /// both sides must be counted once.
    /// <para>
    /// The <see cref="double"/> accumulator is <b>not</b> exact under
    /// re-association and the gate never admits it; the overflow guard in the
    /// subclass is what catches a partitioned total that overflows where the
    /// serial one would have — the serial re-run then reports whatever real
    /// reports.
    /// </para>
    /// </summary>
    public sealed override bool TryMergeFrom(Aggregator other)
    {
        var source = (NumericAggregatorBase)other;
        if (this.Overflowed || source.Overflowed)
            return false;
        if (this.distinct)
        {
            foreach (var value in source.seen!)
                this.Add(value);
            return true;
        }

        if (!TryMergeTotals(source))
            return false;
        this.Count += source.Count;
        return true;
    }

    /// <summary>
    /// A running total that outgrew the result type. Real names the family
    /// rather than the declared type — a decimal / numeric total reports
    /// <c>numeric</c> — at Msg 8115 state 2, the same shape a <c>+</c> of the
    /// same two values raises (probe-confirmed).
    /// </summary>
    protected Exception AccumulatorOverflow() =>
        SimulatedSqlException.ArithmeticOverflow(this.ResultType is DecimalSqlType ? "numeric" : this.ResultType.ToString()!);

    /// <summary>Folds one non-NULL, non-duplicate operand into the running total.</summary>
    protected abstract void Accumulate(SqlValue value);

    /// <summary>Puts the running total back to zero.</summary>
    protected abstract void ClearTotal();

    /// <summary>Adds another partition's total to this one, false when it doesn't fit.</summary>
    protected abstract bool TryMergeTotals(NumericAggregatorBase other);
}

/// <summary>
/// Shared accumulation core for the numeric aggregates SUM and AVG whose
/// running total is a .NET primitive: <see cref="long"/> for the integer types
/// and for money's scaled units, <see cref="double"/> for float / real ones.
/// Generic-math constraints (<see cref="INumber{TSelf}"/>) let one Add/Sum
/// implementation cover both families without per-type switches; concrete
/// subclasses provide only the SqlValue ↔ TAccumulator extract / wrap and the
/// result-type metadata.
/// </summary>
/// <remarks>
/// The total is the result type's own, so rows that take an <c>int</c> or
/// <c>money</c> one past its range and back are Msg 8115 (probed 2026-12-30
/// against SQL Server 2025: <c>SUM</c> and <c>AVG</c>, grouped or not, over
/// 2147483647, 10 and -2147483647).
/// </remarks>
internal abstract class NumericAggregator<TAccumulator>(SqlType resultType, bool distinct)
    : NumericAggregatorBase(resultType, distinct)
    where TAccumulator : struct, INumber<TAccumulator>
{
    protected TAccumulator Accumulator;

    // The furthest the total has been either side of zero, which says whether a
    // partition of the rows would have overflowed following on from another.
    private TAccumulator highest;
    private TAccumulator lowest;

    protected sealed override void Accumulate(SqlValue value)
    {
        TAccumulator total;
        try
        {
            total = checked(this.Accumulator + this.ExtractCoerced(value));
        }
        catch (OverflowException)
        {
            throw this.AccumulatorOverflow();
        }
        // A float total past the type's range is real's Msg 8115 at the row
        // that took it there (probed 2026-10-26 against SQL Server 2025),
        // where double arithmetic answers an infinity rather than throwing.
        if (!TAccumulator.IsFinite(total))
            throw this.AccumulatorOverflow();
        if (typeof(TAccumulator) == typeof(long))
        {
            if (total > this.highest)
            {
                if (!this.Fits(total))
                    throw this.AccumulatorOverflow();
                this.highest = total;
            }
            else if (total < this.lowest)
            {
                if (!this.Fits(total))
                    throw this.AccumulatorOverflow();
                this.lowest = total;
            }
        }
        this.Accumulator = total;
    }

    private bool Fits(TAccumulator total) =>
        this.ResultType != SqlType.Int32 || this.CarriesWideTotals
        || (total <= TAccumulator.CreateTruncating(int.MaxValue) && total >= TAccumulator.CreateTruncating(int.MinValue));

    protected sealed override void ClearTotal() => this.Accumulator = this.highest = this.lowest = TAccumulator.Zero;

    protected sealed override bool TryMergeTotals(NumericAggregatorBase other)
    {
        var source = (NumericAggregator<TAccumulator>)other;
        TAccumulator total, high, low;
        try
        {
            total = checked(this.Accumulator + source.Accumulator);
            high = checked(this.Accumulator + source.highest);
            low = checked(this.Accumulator + source.lowest);
        }
        catch (OverflowException)
        {
            return false;
        }

        if (!TAccumulator.IsFinite(total) || !this.Fits(high) || !this.Fits(low))
            return false;
        this.Accumulator = total;
        this.highest = TAccumulator.Max(this.highest, high);
        this.lowest = TAccumulator.Min(this.lowest, low);
        return true;
    }

    /// <summary>
    /// The accumulator-typed value of one operand, coerced to the result type
    /// first. Overridable so a family whose coercion is a per-row allocation
    /// can skip it where the crossing provably changes nothing.
    /// </summary>
    protected virtual TAccumulator ExtractCoerced(SqlValue value) => Extract(value.CoerceTo(this.ResultType));

    protected sealed override SqlValue Finish(long count, NumericAggregatorBase? earlier)
    {
        try
        {
            var total = earlier is null ? this.Accumulator : checked(this.Accumulator - ((NumericAggregator<TAccumulator>)earlier).Accumulator);
            return Wrap(Finalize(total, count), this.ResultType);
        }
        catch (OverflowException)
        {
            throw this.AccumulatorOverflow();
        }
    }

    /// <summary>Pulls the accumulator-typed value out of a coerced <see cref="SqlValue"/>.</summary>
    protected abstract TAccumulator Extract(SqlValue value);

    /// <summary>
    /// Computes the per-aggregate finalize step from the accumulated total
    /// and the row count: SUM returns the total unchanged; AVG divides by
    /// count.
    /// </summary>
    protected abstract TAccumulator Finalize(TAccumulator total, long count);

    /// <summary>Wraps the finalized accumulator value as a typed <see cref="SqlValue"/>.</summary>
    protected abstract SqlValue Wrap(TAccumulator value, SqlType resultType);
}

/// <summary>
/// The <c>decimal</c> accumulation core: a <see cref="Decimal38"/> running total
/// carried at <c>decimal(38, s)</c>, the type real promotes SUM and AVG to, so
/// an overflow is real's own Msg 8115 rather than a backing-type limit.
/// </summary>
internal abstract class Decimal38Aggregator : NumericAggregatorBase
{
    /// <summary>The width the running total is carried at.</summary>
    protected readonly int Precision;

    /// <summary>The result type's scale, which the finalize step divides at.</summary>
    protected readonly int Scale;

    protected Decimal38 Accumulator;

    protected Decimal38Aggregator(SqlType resultType, bool distinct) : base(resultType, distinct)
    {
        var declared = (DecimalSqlType)resultType;
        (this.Precision, this.Scale) = (declared.precision, declared.scale);
        this.ClearTotal();
    }

    protected sealed override void ClearTotal() => this.Accumulator = Decimal38.FromParts(UInt128.Zero, isNegative: false, this.Scale);

    protected sealed override void Accumulate(SqlValue value)
    {
        if (!Decimal38.TryAdd(this.Accumulator, Extract(value), this.Precision, this.Scale, out var total))
            throw this.AccumulatorOverflow();
        this.Accumulator = total;
    }

    protected sealed override bool TryMergeTotals(NumericAggregatorBase other)
    {
        if (!Decimal38.TryAdd(this.Accumulator, ((Decimal38Aggregator)other).Accumulator, this.Precision, this.Scale, out var total))
            return false;
        this.Accumulator = total;
        return true;
    }

    protected sealed override SqlValue Finish(long count, NumericAggregatorBase? earlier)
    {
        var total = this.Accumulator;
        if (earlier is not null && !Decimal38.TrySubtract(total, ((Decimal38Aggregator)earlier).Accumulator, this.Precision, this.Scale, out total))
            throw this.AccumulatorOverflow();
        return SqlValue.FromDecimal(this.ResultType, Finalize(total, count));
    }

    /// <summary>
    /// The operand as an exact number, a <c>decimal</c> one read as it stands:
    /// the running total carries the result type's own scale and the addition
    /// aligns the operands itself.
    /// </summary>
    private static Decimal38 Extract(SqlValue value) =>
        value.Type is DecimalSqlType ? value.AsDecimal38
        : SqlType.IsMoneyCategory(value.Type) ? value.AsMoneyDecimal38
        : Decimal38.FromInt64(SqlValue.AsInt64Widened(value));

    /// <summary>SUM hands the total back unchanged; AVG divides it by the row count.</summary>
    protected abstract Decimal38 Finalize(in Decimal38 total, long count);
}
