using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Aggregators;

/// <summary>
/// Backs <c>AVG</c>. SQL Server's documented behavior: integer types
/// truncate (<c>AVG(int)</c> → int via integer division); decimal types
/// promote to <c>decimal(38, max(s, 6))</c>; float passes through and real
/// widens to it; both money types report <c>money</c>.
/// Internally accumulates the same way <see cref="SumAggregator"/>
/// does, then divides by count at finalize time. Empty / all-NULL input
/// → NULL of result type.
/// </summary>
internal static class AverageAggregator
{
    public static Aggregator Create(SqlType resultType, bool distinct) => resultType switch
    {
        var t when t == SqlType.Int32 || t == SqlType.BigInt || t == SqlType.Money => new LongAvg(resultType, distinct),
        var t when t == SqlType.Float => new DoubleAvg(resultType, distinct),
        DecimalSqlType => new DecimalAvg(resultType, distinct),
        _ => throw new NotSupportedException($"AVG not supported for {resultType}."),
    };

    private sealed class LongAvg(SqlType resultType, bool distinct) : NumericAggregator<long>(resultType, distinct)
    {
        protected override long Extract(SqlValue value) =>
            this.ResultType == SqlType.Int32 ? value.AsInt32
            : this.ResultType == SqlType.BigInt ? value.AsInt64
            : value.AsMoneyScaledUnits;

        // A money mean is cut at its fourth digit as a decimal's is at its scale.
        protected override long Finalize(long total, long count) =>
            this.ResultType == SqlType.Int32 ? checked((int)total) / count : total / count;

        protected override SqlValue Wrap(long value, SqlType type) =>
            type == SqlType.Int32 ? SqlValue.FromInt32((int)value)
            : type == SqlType.BigInt ? SqlValue.FromInt64(value)
            : SqlValue.FromMoneyScaledUnits(type, value);
    }

    private sealed class DecimalAvg(SqlType resultType, bool distinct) : Decimal38Aggregator(resultType, distinct)
    {
        // Real computes AVG as SUM / COUNT and so inherits division's own
        // digit rule: the quotient truncates toward zero at the result scale
        // rather than rounding (probe-confirmed — seven values summing to
        // 4.00 average to 0.571428, and AVG(money) of $1.00 over seven rows
        // is 0.1428).
        //
        // That division always has the 38-digit cap cut its scale, since the
        // total is carried at precision 38, so under NUMERIC_ROUNDABORT a
        // decimal AVG over any row is Msg 8115 state 1 (probed 2026-09-25
        // against SQL Server 2025).
        protected override Decimal38 Finalize(in Decimal38 total, long count)
        {
            if (this.Batch?.Connection.NumericRoundabort == true)
                throw SimulatedSqlException.ArithmeticOverflowToTarget("numeric", 1);
            if (!Decimal38.TryDivide(total, Decimal38.FromInt64(count), Decimal38.MaxPrecision, this.Scale, out var mean))
                throw this.AccumulatorOverflow();
            return mean;
        }
    }

    private sealed class DoubleAvg(SqlType resultType, bool distinct) : NumericAggregator<double>(resultType, distinct)
    {
        protected override double Extract(SqlValue value) => value.AsDouble;

        protected override double Finalize(double total, long count) => total / count;

        protected override SqlValue Wrap(double value, SqlType type) => SqlValue.FromDouble(value);
    }
}
