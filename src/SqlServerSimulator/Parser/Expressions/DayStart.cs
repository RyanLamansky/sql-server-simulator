using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// The start of the day <paramref name="value"/> falls on, or of the one
/// <paramref name="daysAfter"/> it: what bounds the times whose date compares
/// with the value, for a seek of <c>CAST(d AS date) = @day</c>. Built by the
/// seek planner, never parsed.
/// </summary>
/// <remarks>
/// It raises where it can't say, the planner taking no bound then: past the
/// last date there is, for text that names no date, for a type compared
/// otherwise.
/// </remarks>
internal sealed class DayStart(Expression value, int daysAfter) : Expression
{
    public override SqlValue Run(RuntimeContext runtime)
    {
        var moment = value.Run(runtime);
        if (moment.IsNull)
            return SqlValue.Null(SqlType.Date);
        var day = moment.Type switch
        {
            // Compared as an instant, which a date is at midnight UTC.
            DateTimeOffsetSqlType => DateOnly.FromDateTime(moment.AsDateTimeOffset.UtcDateTime),
            { Category: SqlTypeCategory.DateTime or SqlTypeCategory.String } => moment.CoerceTo(SqlType.Date).AsDate,
            _ => throw SimulatedSqlException.ArithmeticOverflow("date"),
        };
        return DateOnly.MaxValue.DayNumber - day.DayNumber < daysAfter
            ? throw SimulatedSqlException.ArithmeticOverflow("date")
            : SqlValue.FromDate(day.AddDays(daysAfter));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => SqlType.Date;

    internal override string DebugDisplay() => $"day({value.DebugDisplay()}) + {daysAfter}";

    internal override void Describe(NodeShape shape) => shape.Local(daysAfter).Child(value);
}
