using System.Globalization;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>DATENAME(&lt;datepart&gt;, &lt;date-expr&gt;)</c>: returns the
/// localized string form of the date/time part identified by the bare
/// <c>datepart</c> keyword. Result is always <see cref="SqlType.NVarchar"/>.
/// Two parts surface as names rather than digit strings — <c>month</c> and
/// <c>weekday</c>, in the session language's own names (<c>sys.syslanguages</c>'
/// months and days: <c>März</c> under <c>SET LANGUAGE Deutsch</c>, probed
/// 2026-10-04 against SQL Server 2025). Every other part is the same integer
/// <see cref="DatePart.Run"/> would compute, formatted via
/// <see cref="CultureInfo.InvariantCulture"/>. The projected result type is
/// a fixed <c>nvarchar(30)</c> — probe-confirmed against SQL Server 2025
/// (2026-07-22): <c>DATENAME(month, …)</c> describes as <c>nvarchar(30)</c>
/// regardless of the part.
/// </summary>
/// <remarks>
/// Probe-confirmed against SQL Server 2025 (2026-05-22):
/// <c>DATENAME(month, '2024-01-15')</c> → <c>'January'</c>;
/// <c>DATENAME(weekday, '2024-01-15')</c> → <c>'Monday'</c>;
/// <c>DATENAME(year, '2024-01-15')</c> → <c>'2024'</c>;
/// <c>DATENAME(part, NULL)</c> → NULL.
/// </remarks>
internal sealed class DateName : Expression
{
    private static readonly NVarcharSqlType ResultType = NVarcharSqlType.Get(30, Collation.Baseline, Coercibility.CoercibleDefault);

    private readonly DatePartKind kind;
    private readonly string keywordText;
    private readonly Expression source;

    public DateName(ParserContext context)
    {
        this.kind = DatePartKinds.Read(context, "datename", out this.keywordText);
        if (context.GetNextRequired() is not Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.source = Parse(context.MoveNextRequiredReturnSelf());
    }

    /// <summary>
    /// Constructs the single-argument form ODBC's <c>{fn DAYNAME(x)}</c> /
    /// <c>{fn MONTHNAME(x)}</c> rewrites to — kind supplied by the caller,
    /// argument parsed from the open-paren-advanced position.
    /// </summary>
    public DateName(ParserContext context, DatePartKind fixedKind, string fixedKeywordText)
    {
        this.kind = fixedKind;
        this.keywordText = fixedKeywordText;
        this.source = Parse(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var value = DatePartKinds.CoerceDateArgumentImplicit(this.source.Run(runtime), this.kind);
        if (value.IsNull)
            return SqlValue.Null(ResultType);
        DatePartKinds.RequireCompatible(this.kind, value.Type, "datename");
        return this.kind switch
        {
            DatePartKind.Month => SqlValue.FromNVarchar(ResultType, runtime.Batch.Connection.Language.MonthNames[DatePartKinds.Extract(this.kind, value) - 1]),
            // The weekday NAME is the calendar day's own, so it ignores
            // DATEFIRST — probe-confirmed that DATENAME(dw, <a Friday>) reads
            // 'Friday' under DATEFIRST 5, where DATEPART(dw, …) reads 1. Every
            // other unit reads the number DATEPART would, DATEFIRST included
            // (week moves with it).
            DatePartKind.Weekday => SqlValue.FromNVarchar(ResultType, runtime.Batch.Connection.Language.DayNames[DatePartKinds.Extract(this.kind, value) - 1]),
            // The offset reads as real writes it, ±hh:mm (probed 2026-09-24).
            DatePartKind.TzOffset => SqlValue.FromNVarchar(ResultType, FormatOffset(DatePartKinds.Extract(this.kind, value))),
            _ => SqlValue.FromNVarchar(ResultType, DatePartKinds.Extract(this.kind, value, runtime.Batch.Connection.DateFirst).ToString(CultureInfo.InvariantCulture)),
        };
    }

    private static string FormatOffset(int minutes) =>
        $"{(minutes < 0 ? '-' : '+')}{Math.Abs(minutes) / 60:00}:{Math.Abs(minutes) % 60:00}";

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.source, SqlType.DateTime, batch, resolveColumnType);
        return ResultType;
    }

    internal override string DebugDisplay() => $"DATENAME({this.keywordText}, {this.source.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Local(this.kind).Child(this.source);
}
