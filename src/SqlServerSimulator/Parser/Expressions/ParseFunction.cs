using System.Globalization;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>PARSE(string AS type [USING culture])</c> and <c>TRY_PARSE(...)</c>:
/// culture-aware string-to-typed conversion. Sibling of <see cref="Cast"/>
/// but routed through .NET <see cref="Convert.ChangeType(object?, Type, IFormatProvider?)"/>
/// with the optional culture so locale-specific decimal/thousands separators
/// and date formats work. <c>TRY_PARSE</c> returns NULL on parse failure
/// instead of raising Msg 9819.
/// </summary>
/// <remarks>
/// Grammar parsed inline rather than via <see cref="Cast"/> because the
/// optional <c>USING 'culture'</c> trailer needs to be consumed before
/// the closing paren. Target types match the SQL Server <c>PARSE</c>
/// surface — integer / decimal / float / date / time / datetime
/// families — and fall back to <c>CoerceTo</c> for anything else.
/// </remarks>
internal sealed class ParseFunction : Expression
{
    private readonly bool tryMode;
    private readonly Expression source;
    private readonly SqlType targetType;
    private readonly string? culture;

    public ParseFunction(ParserContext context, bool tryMode)
    {
        this.tryMode = tryMode;
        this.source = Parse(Cast.RequireSourceBeforeAs(context, tryMode ? "try_parse" : "parse"));
        Cast.RequireAs(context, tryMode ? "try_parse" : "parse");
        var typeName = context.GetNextRequired<Tokens.Name>();
        // No qualified type is one it takes, a system type's sys included
        // (probed 2026-12-27 against SQL Server 2025).
        var checkpoint = context.SaveCheckpoint();
        if (context.GetNextRequired() is Tokens.Operator { Character: '.' })
            throw SimulatedSqlException.InvalidParseTargetType($"{typeName.Value}.{context.GetNextRequired<Tokens.Name>().Value}", tryMode ? "TRY_PARSE" : "PARSE");
        context.RestoreCheckpoint(checkpoint);
        try
        {
            (this.targetType, _) = Cast.ParseTargetTypeSpec(context, typeName);
        }
        catch (SimulatedSqlException unknown) when (unknown.Number == 243)
        {
            throw SimulatedSqlException.InvalidParseTargetType(typeName.Value, tryMode ? "TRY_PARSE" : "PARSE");
        }
        if (!IsParseTarget(this.targetType))
            throw SimulatedSqlException.InvalidParseTargetType(this.targetType.SqlServerName ?? this.targetType.ToString()!, tryMode ? "TRY_PARSE" : "PARSE");
        // Optional USING 'culture'
        if (context.Token is Tokens.UnquotedString { ContextualKeyword: ContextualKeyword.Using })
        {
            context.MoveNextRequired();
            if (context.Token is not Tokens.Literal lit)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            this.culture = lit.Value.CoerceTo(SqlType.NVarchar).AsString;
            context.MoveNextRequired();
        }
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var src = this.source.Run(runtime);
        // The culture is checked as the call runs, a NULL value's included,
        // and TRY_PARSE's too: a name Windows doesn't take as one is Msg 9818,
        // as for FORMAT (probed 2026-10-25 against SQL Server 2025).
        var cultureInfo = this.culture is null ? CultureInfo.InvariantCulture : ResolveCulture(this.culture);
        if (src.IsNull)
            return SqlValue.Null(this.targetType);
        if (src.OutgrowsScalar(this.targetType))
            throw SimulatedSqlException.StringOrBinaryWouldBeTruncatedLegacy(state: 10);
        var input = src.CoerceTo(SqlType.NVarchar).AsString;
        try
        {
            return ParseInto(input, this.targetType, cultureInfo);
        }
        catch
        {
            // Real names the target's family, and an exact-numeric target is
            // "numeric" however the statement spelled it.
            return this.tryMode
                ? SqlValue.Null(this.targetType)
                : throw SimulatedSqlException.ParseConversionFailed(
                    input,
                    this.targetType is DecimalSqlType ? "numeric" : this.targetType.SqlServerName ?? this.targetType.ToString()!,
                    this.culture ?? "");
        }
    }

    /// <summary>
    /// The culture <paramref name="name"/> parses under: the runtime's own
    /// data, or for a name it doesn't know, what Windows synthesizes for it
    /// (<see cref="FormatCulture"/>).
    /// </summary>
    private static CultureInfo ResolveCulture(string name)
    {
        if (!Format.IsCultureName(name))
            throw SimulatedSqlException.CultureNotSupported(name);
        // A private-use tag (`x-…`, `i-…`) is one no runtime knows, and the
        // runtime's lookup fails on one with a NullReferenceException rather
        // than a CultureNotFoundException (.NET 10 over ICU, seen 2026-10-25),
        // so it reads as Windows synthesizes it without asking.
        if (name.Length > 1 && name[1] is '-' or '_')
            return FormatCulture.Resolve(name).Culture;
        try
        {
            return CultureInfo.GetCultureInfo(name.Replace('_', '-'));
        }
        catch (CultureNotFoundException)
        {
            return FormatCulture.Resolve(name).Culture;
        }
    }

    /// <summary>A bare NULL has no type to accept (Msg 8116, probed 2026-09-24).</summary>
    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
        IsUntypedNullLiteral(this.source) ? throw SimulatedSqlException.InvalidArgumentDataType("NULL", 1, "parse") : this.targetType;

    internal override string DebugDisplay() => $"{(this.tryMode ? "TRY_PARSE" : "PARSE")}({this.source.DebugDisplay()} AS {this.targetType.SqlServerName})";

    internal override void Describe(NodeShape shape) => shape.Local(this.tryMode).Local(this.targetType).Local(this.culture).Child(this.source);

    private static SqlValue ParseInto(string input, SqlType target, CultureInfo culture)
    {
        if (target == SqlType.Int32) return SqlValue.FromInt32(int.Parse(input, NumberStyles.Number, culture));
        if (target == SqlType.BigInt) return SqlValue.FromInt64(long.Parse(input, NumberStyles.Number, culture));
        if (target == SqlType.SmallInt) return SqlValue.FromInt16(short.Parse(input, NumberStyles.Number, culture));
        if (target == SqlType.TinyInt) return SqlValue.FromByte(byte.Parse(input, NumberStyles.Number, culture));
        if (target == SqlType.Float) return SqlValue.FromDouble(double.Parse(input, NumberStyles.Float | NumberStyles.AllowThousands, culture));
        if (target == SqlType.Real) return SqlValue.FromSingle(float.Parse(input, NumberStyles.Float | NumberStyles.AllowThousands, culture));
        if (target is DecimalSqlType d) return SqlValue.FromDecimal(d, ParseExactNumeric(input, d, culture));
        if (target == SqlType.Money || target == SqlType.SmallMoney) return SqlValue.FromMoney(target, decimal.Parse(input, NumberStyles.Currency | NumberStyles.Number, culture));
        if (NamesHour24(input, culture.DateTimeFormat.TimeSeparator))
            throw new FormatException($"'{input}' names hour 24.");
        if (target == SqlType.Date) return SqlValue.FromDate(DateOnly.Parse(input, culture));
        if (target == SqlType.DateTime) return SqlValue.FromDateTime(DateTime.Parse(input, culture));
        if (target == SqlType.SmallDateTime) return SqlValue.FromSmallDateTime(DateTime.Parse(input, culture));
        if (target is DateTime2SqlType) return SqlValue.FromDateTime2(target, DateTime.Parse(input, culture));
        // A time reads the way a date-time does, so '1:30 PM' is 13:30 (probed
        // 2026-10-01 against SQL Server 2025).
        if (target is TimeSqlType) return SqlValue.FromTime(target, DateTime.Parse(input, culture).TimeOfDay);
        return target is DateTimeOffsetSqlType
            ? SqlValue.FromDateTimeOffset(target, DateTimeOffset.Parse(input, culture))
            : throw new InvalidOperationException($"PARSE admits no {target} target.");
    }

    /// <summary>
    /// Whether <paramref name="input"/> holds a <c>24:00</c> clock reading —
    /// the number 24, a time separator (<c>:</c> or the culture's own) and
    /// zeros. Real's .NET Framework parse refuses it in every culture (Msg 9819,
    /// probed 2026-10-16 against SQL Server 2025), as .NET 10's does, while
    /// .NET 11's reads it as the next day's midnight, so it is refused here
    /// before the runtime's parse sees it. Any other hour past 23 every runtime
    /// refuses on its own.
    /// </summary>
    private static bool NamesHour24(ReadOnlySpan<char> input, string timeSeparator)
    {
        for (var at = input.IndexOf("24", StringComparison.Ordinal); at >= 0; at = NextAt(input, at))
        {
            if (at > 0 && char.IsAsciiDigit(input[at - 1]))
                continue;
            var rest = input[(at + 2)..].TrimStart();
            if (rest.StartsWith(":", StringComparison.Ordinal))
                rest = rest[1..];
            else if (timeSeparator.Length > 0 && rest.StartsWith(timeSeparator, StringComparison.Ordinal))
                rest = rest[timeSeparator.Length..];
            else
                continue;
            rest = rest.TrimStart();
            var zeros = rest.IndexOfAnyExcept('0');
            if (zeros != 0 && (zeros < 0 || !char.IsAsciiDigit(rest[zeros])))
                return true;
        }
        return false;

        static int NextAt(ReadOnlySpan<char> input, int at)
        {
            var next = input[(at + 1)..].IndexOf("24", StringComparison.Ordinal);
            return next < 0 ? -1 : at + 1 + next;
        }
    }

    /// <summary>
    /// The targets <c>PARSE</c> converts to: the numbers other than
    /// <c>bit</c>, and the date and time types; anything else is Msg 10761
    /// while compiling (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    private static bool IsParseTarget(SqlType target) => target.Category switch
    {
        SqlTypeCategory.Integer => target != SqlType.Bit,
        SqlTypeCategory.Decimal or SqlTypeCategory.Money or SqlTypeCategory.Approximate or SqlTypeCategory.DateTime => true,
        _ => false,
    };

    /// <summary>
    /// The exact-numeric target, at the full 38 digits real reads there
    /// (<c>PARSE('12345678901234567890123456789012345678' AS decimal(38, 0))</c>
    /// answers). The culture's separators come off and the digits go through
    /// <see cref="Decimal38"/>, with .NET's own parse kept as the grammar gate
    /// for anything a <see cref="decimal"/> could have held — so a rejection
    /// there is the culture refusing the text rather than the value being too
    /// wide. Excess fractional digits round, as they do for <c>CAST</c>, but
    /// text carrying more than 38 digits is refused outright rather than
    /// rounded into range (<c>PARSE('1.0000000000000000000000000000000000000005'
    /// AS decimal(38, 2))</c> raises Msg 9819 where the <c>CAST</c> answers
    /// <c>1.00</c>).
    /// </summary>
    private static Decimal38 ParseExactNumeric(string input, DecimalSqlType target, CultureInfo culture)
    {
        var text = StripGrouping(input, culture.NumberFormat);
        if (NaturalPrecision(text) > Decimal38.MaxPrecision
            || Decimal38.TryParse(text, target.precision, target.scale, out var parsed) != Decimal38ParseOutcome.Success)
        {
            throw new FormatException($"'{input}' is not a {target}.");
        }

        return Decimal38.TryToDotNetDecimal(parsed, out _) && !decimal.TryParse(input, NumberStyles.Number, culture, out _)
            ? throw new FormatException($"'{input}' is not a number in {culture.Name}.")
            : parsed;
    }

    /// <summary>
    /// The digit count the text itself carries — its integer digits past any
    /// leading zeros plus every written fractional digit — which is what real
    /// measures against <c>numeric</c>'s 38-digit domain here.
    /// </summary>
    private static int NaturalPrecision(string text)
    {
        var digits = 0;
        var counting = false;
        foreach (var c in text)
        {
            if (c == '.')
            {
                counting = true;
            }
            else if (char.IsAsciiDigit(c) && (counting || c != '0'))
            {
                counting = true;
                digits++;
            }
        }

        return digits;
    }

    /// <summary>
    /// The culture's number text reduced to the digits-and-point form
    /// <see cref="Decimal38.TryParse"/> reads: group separators dropped, the
    /// decimal separator restated, and a leading or trailing sign moved to the
    /// front — the shape <see cref="NumberStyles.Number"/> accepts.
    /// </summary>
    private static string StripGrouping(string input, NumberFormatInfo info)
    {
        var text = input.Trim();
        var negative = text.StartsWith(info.NegativeSign, StringComparison.Ordinal)
            || text.EndsWith(info.NegativeSign, StringComparison.Ordinal);
        foreach (var token in new[] { info.NegativeSign, info.PositiveSign, info.NumberGroupSeparator })
            text = text.Replace(token, "", StringComparison.Ordinal);
        return (negative ? "-" : "") + text.Replace(info.NumberDecimalSeparator, ".", StringComparison.Ordinal).Trim();
    }
}
