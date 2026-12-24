using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>&lt;date-time-expr&gt; AT TIME ZONE &lt;tz-expr&gt;</c>: converts
/// the LHS to <c>datetimeoffset</c> in the supplied time zone. Result type is
/// <c>datetimeoffset</c> with the LHS's fractional precision preserved
/// (<c>datetime2(N)</c> / <c>datetimeoffset(N)</c> stay at precision <c>N</c>;
/// <c>datetime</c> lands at <c>datetimeoffset(3)</c> and <c>smalldatetime</c>
/// at <c>datetimeoffset(0)</c>). <c>date</c> and <c>time</c> LHS raise
/// <c>Msg 8116</c>; unrecognized zone names raise <c>Msg 9820</c>. NULL on
/// either side propagates to NULL of the result type.
/// </summary>
/// <remarks>
/// <para>Two zone-conversion semantics, distinguished by LHS type:</para>
/// <list type="bullet">
/// <item><c>datetime2 / datetime / smalldatetime AT TIME ZONE 'X'</c>: treats
/// the LHS wall-clock as already in zone X, returning that wall-clock with
/// X's offset attached. Skipped (spring-forward) wall-clocks shift forward by
/// the DST delta; ambiguous (fall-back) wall-clocks pick the earlier instant
/// (<see cref="WindowsTimeZone.LocalToUtc"/>).</item>
/// <item><c>datetimeoffset AT TIME ZONE 'X'</c>: preserves the UTC instant
/// and re-expresses it in zone X (offset and wall-clock both change to match).</item>
/// </list>
/// <para>A zone name must be one of the Windows ids <c>sys.time_zone_info</c>
/// lists (<see cref="WindowsTimeZone.Find"/>), whose embedded Windows rules
/// convert independently of the host's time-zone database.</para>
/// <para>Zone-name binding is tighter than <c>+</c> (probe-confirmed: <c>expr AT
/// TIME ZONE 'UT' + 'C'</c> raises Msg 402 because real SQL Server parses it as
/// <c>(expr AT TIME ZONE 'UT') + 'C'</c>, not <c>expr AT TIME ZONE 'UTC'</c>).
/// The slot takes any operand short of that: a dotted column, a call, a
/// <c>CASE</c>, a subquery, a <c>COLLATE</c> of one (probed 2026-12-24 against
/// SQL Server 2025).</para>
/// </remarks>
internal sealed class AtTimeZone(Expression source, Expression zoneNameExpression) : Expression
{
    private readonly Expression source = source;
    private readonly Expression zoneNameExpression = zoneNameExpression;

    /// <summary>
    /// The operand's type is judged as the statement compiles: anything but
    /// <c>datetime</c>, <c>smalldatetime</c>, <c>datetime2</c> or
    /// <c>datetimeoffset</c> is Msg 8116 there, a column of an empty table and
    /// a variable included (probed 2026-10-19 against SQL Server 2025). The
    /// zone name's type is judged after it, and is a character string's other
    /// than <c>text</c> and <c>ntext</c> (probed 2026-12-24).
    /// </summary>
    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var lhs = this.source.GetSqlType(batch, resolveColumnType);
        if (lhs is not (DateTimeOffsetSqlType or DateTime2SqlType) && lhs != SqlType.DateTime && lhs != SqlType.SmallDateTime && !IsUntypedNullLiteral(this.source))
            throw SimulatedSqlException.AtTimeZoneInvalidArgument(SimulatedSqlException.FamilyRootName(lhs));
        var zone = this.zoneNameExpression.GetSqlType(batch, resolveColumnType);
        if ((!SqlType.IsStringCategory(zone) || zone.IsLegacyLob || zone is XmlSqlType) && !IsUntypedNullLiteral(this.zoneNameExpression))
            throw SimulatedSqlException.AtTimeZoneInvalidArgument(SimulatedSqlException.FamilyRootName(zone), argument: 2);
        return ResolveResultType(lhs);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var input = this.source.Run(runtime);
        var resultType = ResolveResultType(input.Type);
        var zoneName = this.zoneNameExpression.Run(runtime);

        // NULL on either side → NULL datetimeoffset (probe-confirmed).
        if (input.IsNull || zoneName.IsNull)
            return SqlValue.Null(resultType);

        // GetSqlType refuses these while compiling; a value reaching here
        // untyped keeps the same refusal.
        if (input.Type == SqlType.Date)
            throw SimulatedSqlException.AtTimeZoneInvalidArgument("date");
        if (input.Type is TimeSqlType)
            throw SimulatedSqlException.AtTimeZoneInvalidArgument("time");

        var zone = WindowsTimeZone.Find(zoneName.AsString) ?? throw SimulatedSqlException.InvalidTimeZoneParameter(zoneName.AsString);

        long utcTicks;
        if (input.Type is DateTimeOffsetSqlType)
        {
            // datetimeoffset: keep the UTC instant, re-express it in the zone.
            utcTicks = input.AsDateTimeOffset.UtcTicks;
        }
        else
        {
            // datetime2 / datetime / smalldatetime: the wall clock is already
            // in the zone; an instant it names outside the type's UTC range is
            // Msg 9813 (probed 2026-10-16 against SQL Server 2025).
            var wall = input.Type == SqlType.DateTime ? input.AsDateTime
                : input.Type == SqlType.SmallDateTime ? input.AsSmallDateTime
                : input.Type is DateTime2SqlType ? input.AsDateTime2
                : throw SimulatedSqlException.AtTimeZoneInvalidArgument(SimulatedSqlException.FamilyRootName(input.Type));
            utcTicks = zone.LocalToUtc(wall.Ticks);
            if (utcTicks < 0 || utcTicks > DateTime.MaxValue.Ticks)
                throw SimulatedSqlException.TimeZoneOverflowsDateTimeOffset("AT TIME ZONE", 1);
        }

        var offset = zone.OffsetMinutesAt(utcTicks);
        var localTicks = utcTicks + (offset * TimeSpan.TicksPerMinute);
        // A local time past either end of the range clamps to that end at
        // +00:00 rather than raising (probed 2026-10-16 against SQL Server
        // 2025): '0001-01-01 07:59 +00:00' AT TIME ZONE 'Pacific Standard
        // Time' is 0001-01-01 00:00 +00:00.
        var zoned = localTicks < 0 ? DateTimeOffset.MinValue
            : localTicks > DateTime.MaxValue.Ticks ? DateTimeOffset.MaxValue
            : new DateTimeOffset(localTicks, TimeSpan.FromMinutes(offset));
        return SqlValue.FromDateTimeOffset(resultType, zoned);
    }

    // An untyped NULL operand types as datetimeoffset(7).
    private static SqlType ResolveResultType(SqlType lhs) => SwitchOffset.ResultTypeFor(lhs);

    /// <summary>Whether the <c>AT</c> at the cursor opens <c>AT TIME</c> rather than being an alias.</summary>
    public static bool IsAhead(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        var ahead = context.GetNextOptional() is UnquotedString { ContextualKeyword: ContextualKeyword.Time };
        context.RestoreCheckpoint(checkpoint);
        return ahead;
    }

    /// <summary>
    /// Parses the <c>AT TIME ZONE &lt;tz-expr&gt;</c> postfix when invoked
    /// from <see cref="Expression.Parse"/>'s binary-operator loop. The current
    /// token is the <c>AT</c> contextual keyword; this method consumes
    /// <c>TIME</c>, <c>ZONE</c>, and a primary zone-name expression, then
    /// leaves the cursor on the first token past the zone name, as
    /// <see cref="Expression.ParsePrimary"/> does.
    /// </summary>
    public static AtTimeZone ParsePostfix(Expression source, ParserContext context)
    {
        // Cursor is on AT.
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.At })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Time })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Zone })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();

        return new AtTimeZone(source, Expression.ParsePrimary(context, zoneName: true));
    }

    internal override string DebugDisplay() =>
        $"{this.source.DebugDisplay()} AT TIME ZONE {this.zoneNameExpression.DebugDisplay()}";

    internal override void Describe(NodeShape shape) => shape.Child(this.source).Child(this.zoneNameExpression);
}
