namespace SqlServerSimulator.Storage;

/// <summary>The order a <see cref="DateStyle"/> reads a numeric date's parts in.</summary>
internal enum DateStyleOrder
{
    /// <summary>The session's <c>SET DATEFORMAT</c>, with either width of year: what <c>CAST</c> and style 0 read.</summary>
    Session,

    /// <summary>The style reads no numeric date with separators.</summary>
    None,
    Mdy,
    Dmy,
    Ymd,

    /// <summary><c>yyyy-mm-dd</c> to the letter, which <c>datetime</c> reads under 126 and 127.</summary>
    Iso,
}

/// <summary>
/// What a <c>CONVERT</c> style changes of how a string reads as a date
/// (<see cref="DateTimeText.TryParse"/>): the order of a numeric date with
/// separators and the width of its year, and for a few styles whether a month
/// name, an ISO <c>T</c> or a <c>Z</c> is taken. Probed 2026-12-27 against SQL
/// Server 2025 over some four hundred spellings under every style;
/// <c>docs/casting.md</c> has the tables.
/// </summary>
internal readonly struct DateStyle(int number, DateStyleOrder order, int yearDigits)
{
    /// <summary>The style as written, 0 for a <c>CAST</c>.</summary>
    public readonly int Number = number;

    public readonly DateStyleOrder Order = order;

    /// <summary>The digits the year of a numeric date takes, 2 or 4; 0 for either.</summary>
    public readonly int YearDigits = yearDigits;

    /// <summary>Whether a date is one of the Hijri calendar.</summary>
    public bool IsHijri => this.Number is 130 or 131;

    /// <summary>Whether <paramref name="style"/> is a date style's number.</summary>
    public static bool Exists(int style) => style is (>= 0 and <= 14) or (>= 20 and <= 25) or (>= 100 and <= 114) or 120 or 121 or 126 or 127 or 130 or 131;

    /// <summary>What <paramref name="style"/> reads: for <c>datetime</c> and <c>smalldatetime</c> when <paramref name="legacy"/>, for the four newer types otherwise.</summary>
    public static DateStyle For(int style, bool legacy) => style switch
    {
        0 => default,
        1 or 10 => new(style, DateStyleOrder.Mdy, 2),
        2 or 11 => new(style, DateStyleOrder.Ymd, 2),
        3 or 4 or 5 => new(style, DateStyleOrder.Dmy, 2),
        103 or 104 or 105 or 131 => new(style, DateStyleOrder.Dmy, 4),
        // To datetime a style whose own layout puts the year first reads as 101
        // does, a year in front being taken by either.
        101 or 110 => new(style, DateStyleOrder.Mdy, 4),
        20 or 21 or 102 or 111 or 120 or 121 => new(style, legacy ? DateStyleOrder.Mdy : DateStyleOrder.Ymd, 4),
        126 or 127 => new(style, legacy ? DateStyleOrder.Iso : DateStyleOrder.Ymd, 4),
        22 when !legacy => new(style, DateStyleOrder.Mdy, 2),
        23 or 25 when !legacy => new(style, DateStyleOrder.Ymd, 4),
        130 when legacy => new(style, DateStyleOrder.Dmy, 4),
        _ => new(style, DateStyleOrder.None, 0),
    };
}
