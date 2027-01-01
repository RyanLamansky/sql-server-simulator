namespace SqlServerSimulator.Storage;

/// <summary>
/// How a date-time string failed to parse. The legacy <c>datetime</c> /
/// <c>smalldatetime</c> pair reports the two differently — Msg 241 (or 295)
/// for a string it can't read, Msg 242 for one it reads into a value that
/// doesn't exist — where the four newer types report Msg 241 for both.
/// </summary>
internal enum DateTimeTextError
{
    None,
    Syntax,
    Range,

    /// <summary>A numeric date under a style that reads none, which the newer types report as Msg 9807.</summary>
    StyleMismatch,
}

/// <summary>
/// A date-time string read the way SQL Server's CAST and CONVERT
/// read one: a date, a time, or both, and an optional offset. The date is
/// null when the string named none (the target supplies 1900-01-01), and
/// <see cref="TimeTicks"/> can reach a whole day when more than seven
/// fractional digits rounded up past midnight — which <c>time</c> clamps
/// and the date-bearing types carry into the next day.
/// </summary>
internal readonly struct DateTimeText(DateOnly? date, long timeTicks, TimeSpan? offset)
{
    public readonly DateOnly? Date = date;
    public readonly long TimeTicks = timeTicks;
    public readonly TimeSpan? Offset = offset;

    /// <summary>The date, or the 1900-01-01 base a time-only string implies.</summary>
    public DateOnly DateOrBase => this.Date ?? new DateOnly(1900, 1, 1);

    /// <summary>The instant, with a rounded-up midnight carried into the next day.</summary>
    public DateTime DateTime => this.DateOrBase.ToDateTime(TimeOnly.MinValue).AddTicks(this.TimeTicks);

    /// <summary>
    /// Reads <paramref name="text"/> for one of the date-time types, probed
    /// 2026-09-24 and, under every <paramref name="style"/>, 2026-12-27 against
    /// SQL Server 2025. <paramref name="legacy"/> selects <c>datetime</c> /
    /// <c>smalldatetime</c>'s rules, which differ from the newer types' in
    /// both directions:
    /// <list type="bullet">
    /// <item>Only the legacy pair takes a time before the date
    /// (<c>'10:00 2024-01-01'</c>), mixed date separators
    /// (<c>'2024-12/31'</c>), a part padded to three digits, a fraction written
    /// after the minutes (<c>'10:00.5'</c>), AM / PM after an ISO <c>T</c>
    /// time, or a <c>Z</c> spaced from an ISO date, a bare year or an ISO
    /// <c>T</c> time; and it reads a string holding nothing but a
    /// marker (<c>'Z'</c>, <c>'T'</c>, <c>'-'</c>, <c>'.'</c>, <c>'am'</c>) as out
    /// of range.</item>
    /// <item>Only the newer types take more than three fractional digits (a
    /// digit past the seventh rounds), an offset (at most fourteen hours, after
    /// a time or attached to an ISO date), a <c>Z</c> after a time that follows
    /// a date, a space before the ISO <c>T</c>, or one-digit parts around
    /// it.</item>
    /// </list>
    /// Both take a <c>Z</c> attached to an ISO date and after a time standing
    /// alone, and neither takes a lower-case <c>z</c> or <c>t</c>.
    /// Everything else is shared: numeric dates in the order of the style, or
    /// the session's <c>SET DATEFORMAT</c> without one (see
    /// <c>OrderNumericDate</c>), with a one- or two-digit year read through the
    /// <see cref="TwoDigitYearCutoff"/>; year-first ISO forms; the six-
    /// and eight-digit unseparated forms; a bare four-digit year; English month
    /// names, three-letter or in full, around a day and year in the orders real
    /// takes; times of <c>h[:m[:s[.fraction | :milliseconds]]]</c> with an
    /// optional <c>AM</c> / <c>PM</c>, the hour alone allowed only beside one;
    /// spaces around every separator but those of an ISO <c>T</c> form; and an
    /// empty string as 1900-01-01.
    /// </summary>
    public static DateTimeTextError TryParse(ReadOnlySpan<char> text, bool legacy, DateStyle style, out DateTimeText value)
    {
        value = default;
        // The newer types take a tab wherever they take a space; to the legacy
        // pair a tab is text it can't read (probed 2026-09-24).
        var trimmed = legacy ? text.Trim(' ') : text.Trim(" \t");
        // To the newer types only a date nothing leads takes a T, a Z or an
        // offset (probed 2026-12-31).
        var led = !legacy && trimmed.Length > 0 && text[0] is ' ' or '\t';
        var scanner = new Scanner(trimmed, legacy, style);
        // 1900-01-01 is that day of the Hijri calendar to the newer types.
        DateOnly? noDate = style.IsHijri && !legacy ? DateOnly.FromDateTime(SqlValue.HijriCal.ToDateTime(1900, 1, 1, 0, 0, 0, 0)) : null;
        if (scanner.AtEnd)
        {
            value = new DateTimeText(noDate, 0, null);
            return DateTimeTextError.None;
        }
        if (legacy && scanner.IsLoneMarker())
            return DateTimeTextError.Range;

        DateOnly? date = null;
        var time = default(TimeValue);
        var hasTime = false;
        var isoT = false;
        TimeSpan? offset = null;
        // The legacy pair takes a Z with no style, and with the one that writes it.
        var takesZ = !legacy || style.Number is 0 or 127;

        if (scanner.StartsTime())
        {
            var timeError = scanner.ParseTime(out time);
            if (timeError != DateTimeTextError.None)
                return timeError;
            hasTime = true;
            _ = scanner.SkipSpaces();
            if (!scanner.AtEnd && scanner.Peek != '+' && (scanner.Peek != '-' || (legacy && scanner.MonthNameFollows())) && !scanner.PeekZ())
            {
                // A date after the time: the legacy pair's alone.
                if (!legacy)
                    return DateTimeTextError.Syntax;
                var dateError = scanner.ParseDate(out var dateAfter);
                if (dateError != DateTimeTextError.None)
                    return dateError;
                if (scanner.WantsIsoTime)
                    return DateTimeTextError.Syntax;
                date = dateAfter;
            }
        }
        else if (scanner.Peek is 'T' or 't' && scanner.DigitFollows())
        {
            // A T with no date before it reads as a date the legacy pair can't
            // make sense of.
            return legacy ? DateTimeTextError.Range : DateTimeTextError.Syntax;
        }
        else
        {
            var dateStart = scanner.Position;
            var dateError = scanner.ParseDate(out var parsed);
            if (dateError != DateTimeTextError.None)
                return dateError;
            date = parsed;
            var bareYear = scanner.IsBareYearFrom(dateStart);
            // The legacy pair wants an ISO date's month and day in two digits
            // before a T or a Z.
            var iso = legacy ? scanner.IsPaddedIso : scanner.IsIso && !led;

            var beforeSeparator = scanner.Position;
            var spaced = scanner.SkipSpaces();
            if (scanner.Peek == 'T')
            {
                // The ISO T: after a year-first dashed date, and followed by a
                // time with seconds. The newer types also take a space before
                // it. To the legacy pair it is one of three styles' own, a date
                // it can't place under the others.
                if (legacy && (bareYear || (style.Number is not (0 or 126 or 127) && !scanner.HoldsZone())))
                    return DateTimeTextError.Range;
                if (!iso || (spaced && legacy))
                    return DateTimeTextError.Syntax;
                scanner.Advance();
                var timeError = scanner.ParseIsoTime(out time);
                if (timeError != DateTimeTextError.None)
                    return timeError;
                hasTime = true;
                isoT = true;
            }
            else if (scanner.PeekZ())
            {
                if (!takesZ || !(iso || (legacy && bareYear)) || (spaced && !legacy))
                    return DateTimeTextError.Syntax;
                scanner.Advance();
                offset = TimeSpan.Zero;
            }
            else if (!legacy && !spaced && iso && scanner.Peek is '+' or '-')
            {
                // The newer types take an offset attached to an ISO date as they
                // take its Z: '2024-01-05+05:00' (probed 2026-10-01 against SQL
                // Server 2025).
                var offsetError = scanner.ParseOffset(padded: true, out var parsedOffset);
                if (offsetError != DateTimeTextError.None)
                    return offsetError;
                offset = parsedOffset;
            }
            else if (!scanner.AtEnd)
            {
                if (!spaced && scanner.Position == beforeSeparator && !scanner.StartsTime())
                    return DateTimeTextError.Syntax;
                if (!scanner.StartsTime())
                {
                    // A bare hour, or AM / PM with no hour, ending the string: a
                    // time the legacy pair reads as out of range.
                    return legacy && !scanner.WantsIsoTime && scanner.IsLegacyRangeTail() ? DateTimeTextError.Range : DateTimeTextError.Syntax;
                }
                var timeError = scanner.ParseTime(out time);
                if (timeError != DateTimeTextError.None)
                    return timeError;
                if (scanner.WantsIsoTime)
                    return DateTimeTextError.Syntax;
                hasTime = true;
            }
        }

        if (hasTime && offset is null)
        {
            // The newer types take an ISO T time's Z or offset attached; the
            // legacy pair takes a Z after a T time either way, and after a time
            // standing alone, but not after a date and a spaced time.
            var spaced = scanner.SkipSpaces();
            if (scanner.PeekZ())
            {
                if (!takesZ || (legacy ? date is not null && !isoT : spaced && isoT))
                    return DateTimeTextError.Syntax;
                scanner.Advance();
                offset = TimeSpan.Zero;
            }
            else if (scanner.Peek is '+' or '-')
            {
                if (spaced && isoT)
                    return DateTimeTextError.Syntax;
                // The legacy pair reads a minus behind a date and a spaced time
                // as a range it can't place, and any other offset as nothing.
                if (legacy)
                    return scanner.Peek == '-' && date is not null && !isoT ? DateTimeTextError.Range : DateTimeTextError.Syntax;
                var offsetError = scanner.ParseOffset(padded: isoT, out var parsedOffset);
                if (offsetError != DateTimeTextError.None)
                    return offsetError;
                offset = parsedOffset;
            }
        }

        _ = scanner.SkipSpaces();
        if (!scanner.AtEnd)
            return legacy && offset is null && scanner.IsLegacyRangeTail() ? DateTimeTextError.Range : DateTimeTextError.Syntax;

        value = new DateTimeText(date ?? noDate, hasTime ? time.Ticks : 0, offset);
        return DateTimeTextError.None;
    }

    private readonly struct TimeValue(long ticks)
    {
        public readonly long Ticks = ticks;
    }

    private ref struct Scanner(ReadOnlySpan<char> text, bool legacy, DateStyle style)
    {
        private readonly ReadOnlySpan<char> text = text;
        private readonly bool legacy = legacy;
        private readonly DateStyle style = style;
        public int Position;

        /// <summary>Set once the date read is <c>y-m-d</c> with a four-digit year and nothing spaced, which a <c>T</c>, a <c>Z</c> or an offset may follow.</summary>
        public bool IsIso;

        /// <summary>Set beside <see cref="IsIso"/> when the month and day have two digits each.</summary>
        public bool IsPaddedIso;

        /// <summary>Set once the date read is a numeric one under 126 or 127, whose time <c>datetime</c> takes behind a <c>T</c> alone.</summary>
        public bool WantsIsoTime;

        public readonly bool AtEnd => this.Position >= this.text.Length;

        public readonly char Peek => this.AtEnd ? '\0' : this.text[this.Position];

        public void Advance() => this.Position++;

        public readonly bool PeekZ() => this.Peek == 'Z' && !IsLetterAt(this.text, this.Position + 1);

        /// <summary>Whether the text from <paramref name="start"/> to here is a year written alone.</summary>
        public readonly bool IsBareYearFrom(int start) =>
            this.Position - start == 4 && char.IsAsciiDigit(this.text[start]) && char.IsAsciiDigit(this.text[start + 3]);

        /// <summary>
        /// Whether the whole text is one marker the legacy pair reads as an
        /// out-of-range value — a <c>Z</c>, <c>T</c>, <c>-</c> or <c>.</c>
        /// alone, <c>AM</c> / <c>PM</c> alone, or a <c>Z</c> before a time.
        /// </summary>
        public readonly bool IsLoneMarker() =>
            this.text is "Z" or "T" or "-" or "."
            || this.text.Equals("AM", StringComparison.OrdinalIgnoreCase)
            || this.text.Equals("PM", StringComparison.OrdinalIgnoreCase)
            || (this.text.Length > 1 && this.text[0] == 'Z' && new Scanner(this.text[1..], this.legacy, this.style).StartsTime());

        /// <summary>Skips spaces, reporting whether there were any.</summary>
        public bool SkipSpaces()
        {
            var start = this.Position;
            while (!this.AtEnd && this.IsSpace(this.text[this.Position]))
                this.Position++;
            return this.Position > start;
        }

        private readonly bool IsSpace(char c) => c == ' ' || (c == '\t' && !this.legacy);

        /// <summary>Consumes <paramref name="c"/> if it is next.</summary>
        private bool TryConsume(char c)
        {
            if (this.Peek != c)
                return false;
            this.Position++;
            return true;
        }

        /// <summary>Whether a <c>Z</c> or a plus sign stands anywhere ahead.</summary>
        public readonly bool HoldsZone() => this.text[this.Position..].IndexOfAny('Z', '+') >= 0;

        /// <summary>The digits the legacy pair takes of a day, month, hour, minute or second at most, one of three being a number it may not be able to place.</summary>
        private readonly int MostPartDigits => this.legacy ? 3 : 2;

        public readonly bool StartsNumber() => !this.AtEnd && char.IsAsciiDigit(this.text[this.Position]);

        public readonly bool DigitFollows() =>
            this.Position + 1 < this.text.Length && char.IsAsciiDigit(this.text[this.Position + 1]);

        /// <summary>
        /// Whether all that's left is one number or one AM / PM, after any
        /// spaces, periods, commas and minus signs — which the legacy pair
        /// reads as a value it can't place, where other leftovers are text it
        /// can't read (<c>'2024-12-31 23'</c>, <c>'2024-12-31 .5'</c>,
        /// <c>'2024-06-15 -5'</c> and <c>'10:00:00,5'</c> are Msg 242;
        /// <c>'2024-01-01x'</c> is 241).
        /// </summary>
        public readonly bool IsLegacyRangeTail()
        {
            var i = this.Position;
            while (i < this.text.Length && (this.text[i] is '.' or ',' or '-' || this.IsSpace(this.text[i])))
                i++;
            if (MeridiemAt(this.text, i, out var length) != 0)
            {
                i += length;
            }
            else
            {
                var start = i;
                while (i < this.text.Length && char.IsAsciiDigit(this.text[i]))
                    i++;
                if (i == start)
                    return false;
            }
            while (i < this.text.Length && this.IsSpace(this.text[i]))
                i++;
            return i == this.text.Length;
        }

        /// <summary>
        /// Whether a time starts here: a number followed, past any spaces, by
        /// a colon or by AM / PM.
        /// </summary>
        public readonly bool StartsTime()
        {
            var i = this.Position;
            var digits = 0;
            while (i < this.text.Length && char.IsAsciiDigit(this.text[i]))
            {
                i++;
                digits++;
            }
            if (digits == 0 || digits > this.MostPartDigits)
                return false;
            while (i < this.text.Length && this.IsSpace(this.text[i]))
                i++;
            return (i < this.text.Length && this.text[i] == ':') || MeridiemAt(this.text, i, out _) != 0;
        }

        private int ReadNumber(out int digits)
        {
            var value = 0;
            digits = 0;
            while (!this.AtEnd && char.IsAsciiDigit(this.text[this.Position]))
            {
                if (digits < 9)
                    value = (value * 10) + (this.text[this.Position] - '0');
                this.Position++;
                digits++;
            }
            return value;
        }

        /// <summary>Consumes a separator with optional spaces around it, returning it or <c>'\0'</c>.</summary>
        private char ReadDateSeparator()
        {
            var start = this.Position;
            _ = this.SkipSpaces();
            if (this.Peek is '-' or '/' or '.')
            {
                var separator = this.Peek;
                this.Position++;
                _ = this.SkipSpaces();
                return separator;
            }
            // Where months go by number, spaces alone part a numeric date to the
            // newer types, its order the style's or session's (probed
            // 2027-01-01 against SQL Server 2025).
            if (!this.legacy && this.Position > start && this.StartsNumber() && !this.StartsTime() && DateTextSettings.Current.Language.NumbersMonths)
                return ' ';
            this.Position = start;
            return '\0';
        }

        /// <summary>
        /// How many numbers have to follow one for it to be a month's name
        /// here, in a language that names its months by number
        /// (<see cref="Language.NumbersMonths"/>); 0 where none is. It is the
        /// first number of a date parted by spaces, or the one after a year of
        /// four digits, whatever the session's date order, and the second under
        /// a style that writes the day first — without a style or under one that
        /// names a month, and to the newer types only ahead of a comma (probed
        /// 2027-01-01 against SQL Server 2025).
        /// </summary>
        private int numbersPastNumberedMonth;

        private readonly bool StyleWritesDayFirst => this.style.Number is 6 or 13 or 106 or 113;

        /// <summary>Reads a month name in the session's language, returning 1–12 or 0.</summary>
        private int ReadMonthName()
        {
            var month = this.MonthNameHere(out var length);
            this.Position += length;
            return month;
        }

        public readonly bool StartsMonthName() => this.MonthNameHere(out _) != 0;

        private readonly int MonthNameHere(out int length)
        {
            if (this.numbersPastNumberedMonth > 0 && this.StartsNumber())
                return this.NumberedMonthHere(out length);
            var i = this.Position;
            while (i < this.text.Length && char.IsLetter(this.text[i]))
                i++;
            length = i - this.Position;
            if (length == 0)
                return 0;
            var month = MonthNumber(this.text[this.Position..i]);
            var language = DateTextSettings.Current.Language;
            if (month != 0 || language == Language.Default)
            {
                length = month == 0 ? 0 : length;
                return month;
            }
            // A name can hold more than letters: Thai's มี.ค.
            for (var named = 0; named < language.MonthNames.Length; named++)
            {
                foreach (var name in (ReadOnlySpan<string>)[language.MonthNames[named], language.ShortMonthNames[named]])
                {
                    if (name.Length > length && this.text[this.Position..].StartsWith(name, StringComparison.OrdinalIgnoreCase) && !IsLetterAt(this.text, this.Position + name.Length))
                    {
                        length = name.Length;
                        return named + 1;
                    }
                }
            }
            length = 0;
            return 0;
        }

        private readonly int NumberedMonthHere(out int length)
        {
            length = 0;
            var ahead = this;
            var month = ahead.ReadNumber(out var digits);
            var end = ahead.Position;
            if (digits > 2 || month is < 1 or > 12)
                return 0;
            var commas = 0;
            for (var left = this.numbersPastNumberedMonth; left > 0; left--)
            {
                var spaced = ahead.SkipSpaces();
                if (ahead.TryConsume(','))
                {
                    spaced |= ahead.SkipSpaces();
                    commas++;
                }
                if (!spaced || !ahead.StartsNumber() || ahead.StartsTime())
                    return 0;
                _ = ahead.ReadNumber(out _);
            }
            if (!this.legacy && commas == 0)
                return 0;
            length = end - this.Position;
            return month;
        }

        /// <summary>Whether a month's name follows the character here and any spaces.</summary>
        public readonly bool MonthNameFollows()
        {
            var ahead = this;
            ahead.Position++;
            _ = ahead.SkipSpaces();
            return ahead.StartsMonthName();
        }

        /// <summary>Reads the date part.</summary>
        public DateTimeTextError ParseDate(out DateOnly date)
        {
            date = default;
            // Styles 130 and 131 have months of their own, and 127 reads what it
            // writes and little else to the legacy pair.
            var takesNames = !this.style.IsHijri && !(this.legacy && this.style.Number == 127);

            // A separator may lead a month's name to the legacy pair (probed
            // 2026-12-31).
            if (this.legacy && this.Peek is '-' or '.' or '/' && this.MonthNameFollows())
            {
                this.Position++;
                _ = this.SkipSpaces();
            }
            var numbersMonths = this.style.Number is 0 or 6 or 7 or 9 or 13 or 100 or 106 or 107 or 109 or 113 && DateTextSettings.Current.Language.NumbersMonths;
            this.numbersPastNumberedMonth = numbersMonths && !this.StyleWritesDayFirst ? 2 : 0;
            if (this.StartsMonthName())
                return takesNames ? this.ParseMonthFirst(out date) : DateTimeTextError.Syntax;
            if (!this.StartsNumber())
                return DateTimeTextError.Syntax;

            var start = this.Position;
            var first = this.ReadNumber(out var firstDigits);
            this.numbersPastNumberedMonth = numbersMonths && (this.StyleWritesDayFirst || firstDigits == 4) ? 1 : 0;
            var afterFirst = this.Position;
            _ = this.SkipSpaces();

            // A number then a month name: day-month-year or year-month-day.
            if (this.StartsMonthName())
            {
                if (!takesNames)
                    return DateTimeTextError.Syntax;
                var month = this.ReadMonthName();
                var afterMonth = this.Position;
                _ = this.SkipSpaces();
                if (this.Peek == ',' && (this.legacy || firstDigits != 4))
                {
                    this.Position++;
                    _ = this.SkipSpaces();
                }
                if (!this.StartsNumber() || this.StartsTime())
                {
                    // A year and a month alone: the first of the month, a year
                    // of two digits to the newer types where a time follows
                    // (probed 2026-12-31).
                    var beforeTime = !this.legacy && this.StartsTime();
                    this.Position = afterMonth;
                    return firstDigits == 4 || (beforeTime && firstDigits <= 2) ? this.Build(Year(first, firstDigits), month, 1, out date) : DateTimeTextError.Syntax;
                }
                var last = this.ReadNumber(out var lastDigits);
                return firstDigits == 4 && lastDigits <= 2 ? this.Build(first, month, last, out date)
                    : firstDigits <= 2 && lastDigits is not (3 or > 4) ? this.Build(Year(last, lastDigits), month, first, out date)
                    : DateTimeTextError.Syntax;
            }

            // A day and a year ahead of the month's name, in either order: 5 2024
            // January, 2024 5 January; a comma may part them to the legacy pair
            // (probed 2026-12-31).
            if (this.legacy && firstDigits <= 2 && this.Peek == ',')
            {
                this.Position++;
                _ = this.SkipSpaces();
            }
            if (takesNames && this.StartsNumber())
            {
                var other = this.ReadNumber(out var otherDigits);
                _ = this.SkipSpaces();
                if (this.StartsMonthName())
                {
                    var month = this.ReadMonthName();
                    return firstDigits == 4 && otherDigits <= 2 ? this.Build(first, month, other, out date)
                        : firstDigits <= 2 && otherDigits is not (3 or > 4) ? this.Build(Year(other, otherDigits), month, first, out date)
                        : DateTimeTextError.Syntax;
                }
            }
            else if (takesNames && this.StartsMonthName())
            {
                var month = this.ReadMonthName();
                _ = this.SkipSpaces();
                // 5,Jan,2024 to the legacy pair.
                if (this.legacy && this.TryConsume(','))
                    _ = this.SkipSpaces();
                if (!this.StartsNumber() || this.StartsTime())
                    return DateTimeTextError.Syntax;
                var last = this.ReadNumber(out var lastDigits);
                return firstDigits == 4 && lastDigits <= 2 ? this.Build(first, month, last, out date)
                    : firstDigits <= 2 && lastDigits is not (3 or > 4) ? this.Build(Year(last, lastDigits), month, first, out date)
                    : DateTimeTextError.Syntax;
            }

            this.Position = afterFirst;
            var separator = this.ReadDateSeparator();
            if (separator == '\0')
            {
                // Unseparated: yyyymmdd, yymmdd, or a year alone.
                return firstDigits switch
                {
                    4 => this.Build(first, 1, 1, out date),
                    _ when this.legacy && this.style.Number == 127 => DateTimeTextError.Syntax,
                    6 => this.Build(Year(first / 10000, 2), first / 100 % 100, first % 100, out date),
                    8 => this.Build(first / 10000, first / 100 % 100, first % 100, out date),
                    _ => DateTimeTextError.Syntax,
                };
            }

            // A number, a separator, then a month name: 5-Jan-2024 or 2024-Jan-05.
            if (this.StartsMonthName())
            {
                if (!takesNames)
                    return DateTimeTextError.Syntax;
                var month = this.ReadMonthName();
                var afterMonth = this.Position;
                var after = this.ReadDateSeparator();
                if (after == '\0' && this.legacy)
                {
                    _ = this.SkipSpaces();
                    if (this.TryConsume(','))
                        _ = this.SkipSpaces();
                }
                if ((after != separator && (after != '\0' || !this.legacy)) || !this.StartsNumber() || (after == '\0' && this.StartsTime()))
                {
                    // 2024-Jun, the first of the month to the legacy pair alone.
                    this.Position = afterMonth;
                    return this.legacy && firstDigits == 4 ? this.Build(first, month, 1, out date) : DateTimeTextError.Syntax;
                }
                var last = this.ReadNumber(out var lastDigits);
                return firstDigits == 4 && lastDigits <= 2 ? this.Build(first, month, last, out date)
                    : firstDigits <= 2 && lastDigits is not (3 or > 4) ? this.Build(Year(last, lastDigits), month, first, out date)
                    : DateTimeTextError.Syntax;
            }

            if (!this.StartsNumber())
                return DateTimeTextError.Syntax;
            var second = this.ReadNumber(out var secondDigits);
            var secondSeparator = this.ReadDateSeparator();
            if (secondSeparator == '\0' || !this.StartsNumber())
                return DateTimeTextError.Syntax;
            // The newer types want one separator throughout.
            if (secondSeparator != separator && !this.legacy)
                return DateTimeTextError.Syntax;
            var third = this.ReadNumber(out var thirdDigits);
            this.IsIso = firstDigits == 4 && secondDigits <= 2 && thirdDigits <= 2 && separator == '-' && secondSeparator == '-'
                && this.Position - start == 4 + secondDigits + thirdDigits + 2;
            this.IsPaddedIso = this.IsIso && secondDigits == 2 && thirdDigits == 2;
            return this.OrderNumericDate(first, firstDigits, second, secondDigits, third, thirdDigits, out date);
        }

        /// <summary>
        /// Maps a three-part numeric date to year, month and day, in the order
        /// of the style or, without one, of the session's <c>SET DATEFORMAT</c>
        /// (<see cref="DateTextSettings"/>), probed against SQL Server 2025
        /// 2026-09-24 for all six orders and 2026-12-27 for every style:
        /// <list type="bullet">
        /// <item>An ISO date with a <c>T</c>, a <c>Z</c> or an offset behind it
        /// is year-month-day to the newer types whatever the style, and to the
        /// legacy pair without one.</item>
        /// <item>To the legacy pair a four-digit part is the year wherever it
        /// stands, and the other two follow the order's month / day sequence
        /// (so <c>'2024-11-12'</c> is 11 December to a <c>datetime</c> under
        /// <c>dmy</c> and under style 103).</item>
        /// <item>The newer types take a four-digit year only where the style
        /// writes it. Without a style they read a year-first date as
        /// year-month-day under every order, a year-last one only under
        /// <c>mdy</c>, <c>dmy</c> and <c>ymd</c>, a year-middle one only under
        /// <c>myd</c> and <c>dym</c>, and none of the two-digit-year forms
        /// under <c>ydm</c>.</item>
        /// <item>With no four-digit part the parts fill the order's positions.</item>
        /// </list>
        /// </summary>
        private DateTimeTextError OrderNumericDate(int first, int firstDigits, int second, int secondDigits, int third, int thirdDigits, out DateOnly date)
        {
            date = default;
            var session = this.style.Order == DateStyleOrder.Session;
            if (this.IsIso && (session || !this.legacy) && this.IsoSuffixFollows())
                return this.Build(first, second, third, out date);
            var most = this.MostPartDigits;
            var yearAt = firstDigits == 4 ? 0 : secondDigits == 4 ? 1 : thirdDigits == 4 ? 2 : -1;
            if ((yearAt != 0 && firstDigits > most) || (yearAt != 1 && secondDigits > most) || (yearAt != 2 && thirdDigits > most))
                return this.style.Order == DateStyleOrder.None && !this.legacy ? DateTimeTextError.StyleMismatch : DateTimeTextError.Syntax;

            DateOrder order;
            switch (this.style.Order)
            {
                case DateStyleOrder.None:
                    return this.legacy ? DateTimeTextError.Syntax : DateTimeTextError.StyleMismatch;
                case DateStyleOrder.Iso:
                    this.WantsIsoTime = true;
                    return this.IsPaddedIso ? this.Build(first, second, third, out date) : DateTimeTextError.Syntax;
                case DateStyleOrder.Mdy:
                    order = DateOrder.Mdy;
                    break;
                case DateStyleOrder.Dmy:
                    order = DateOrder.Dmy;
                    break;
                case DateStyleOrder.Ymd:
                    order = DateOrder.Ymd;
                    break;
                default:
                    order = DateTextSettings.Current.Order;
                    break;
            }

            if (yearAt < 0 ? this.style.YearDigits == 4 : this.style.YearDigits == 2)
                return this.legacy && !this.AtEnd && this.IsLegacyRangeTail() ? DateTimeTextError.Range : DateTimeTextError.Syntax;
            if (yearAt < 0)
            {
                if (!this.legacy && order == DateOrder.Ydm)
                    return DateTimeTextError.Syntax;
                yearAt = order.YearPosition;
            }
            else if (!this.legacy)
            {
                var taken = yearAt switch
                {
                    0 => session || order == DateOrder.Ymd,
                    1 => session && order.YearPosition == 1,
                    _ => session ? order == DateOrder.Mdy || order == DateOrder.Dmy || order == DateOrder.Ymd : order != DateOrder.Ymd,
                };
                if (!taken)
                    return DateTimeTextError.Syntax;
            }

            var (year, yearDigits) = yearAt == 0 ? (first, firstDigits) : yearAt == 1 ? (second, secondDigits) : (third, thirdDigits);
            var earlier = yearAt == 0 ? second : first;
            var later = yearAt == 2 ? second : third;
            return order.MonthBeforeDay || (yearAt == 0 && yearDigits == 4 && !this.legacy)
                ? this.Build(Year(year, yearDigits), earlier, later, out date)
                : this.Build(Year(year, yearDigits), later, earlier, out date);
        }

        /// <summary>Whether what makes a dashed date an ISO one follows: a <c>T</c>, a <c>Z</c> or, to the newer types, an offset.</summary>
        private readonly bool IsoSuffixFollows()
        {
            var ahead = this;
            var spaced = ahead.SkipSpaces();
            return this.legacy ? (!spaced && ahead.Peek == 'T') || ahead.PeekZ() : ahead.Peek == 'T' || (!spaced && (ahead.PeekZ() || ahead.Peek is '+' or '-'));
        }

        /// <summary>Jan 5 2024, Jan 5, 2024, Jan 5 24, January 2024.</summary>
        private DateTimeTextError ParseMonthFirst(out DateOnly date)
        {
            date = default;
            var month = this.ReadMonthName();
            if (this.Peek is '-' or '.')
            {
                // Jan-05-2024 and Jun. 15 2024 read to the legacy pair as a value
                // it can't place.
                return this.legacy ? DateTimeTextError.Range : DateTimeTextError.Syntax;
            }
            _ = this.SkipSpaces();
            // January, 2024: the newer types' alone.
            if (this.Peek == ',' && !this.legacy)
            {
                this.Position++;
                _ = this.SkipSpaces();
                if (!this.StartsNumber() || this.StartsTime())
                    return DateTimeTextError.Syntax;
                var alone = this.ReadNumber(out var aloneDigits);
                return aloneDigits == 4 ? this.Build(alone, month, 1, out date) : DateTimeTextError.Syntax;
            }
            // feb,24,2024 and feb,2024: the legacy pair's.
            var comma = this.TryConsume(',');
            if (comma)
                _ = this.SkipSpaces();
            if (!this.StartsNumber())
                return DateTimeTextError.Syntax;
            var first = this.ReadNumber(out var firstDigits);
            if (firstDigits == 4)
            {
                // Month then year, then perhaps the day: Jan 2024, Jun 2024 15.
                var afterYear = this.Position;
                _ = this.SkipSpaces();
                if (this.StartsNumber() && !this.StartsTime())
                {
                    var day = this.ReadNumber(out var dayDigits);
                    return dayDigits <= 2 ? this.Build(first, month, day, out date) : DateTimeTextError.Syntax;
                }
                this.Position = afterYear;
                return this.Build(first, month, 1, out date);
            }
            var afterFirst = this.Position;
            _ = this.SkipSpaces();
            if (!this.legacy && firstDigits <= 2 && this.StartsTime())
            {
                // Jan 24 10:20: the number is a year of two digits.
                this.Position = afterFirst;
                return this.Build(Year(first, firstDigits), month, 1, out date);
            }
            if (this.Peek == ',')
            {
                this.Position++;
                _ = this.SkipSpaces();
            }
            if (!this.StartsNumber() || firstDigits > 2)
                return DateTimeTextError.Syntax;
            var year = this.ReadNumber(out var yearDigits);
            return yearDigits is 3 or > 4 ? DateTimeTextError.Syntax : this.Build(Year(year, yearDigits), month, first, out date);
        }

        /// <summary>
        /// Reads <c>h[:m[:s[.fraction | :milliseconds]]] [AM | PM]</c>, the hour
        /// alone only beside AM / PM.
        /// </summary>
        public DateTimeTextError ParseTime(out TimeValue time)
        {
            time = default;
            var most = this.MostPartDigits;
            var hour = this.ReadNumber(out var hourDigits);
            if (hourDigits == 0 || hourDigits > most)
                return DateTimeTextError.Syntax;
            int minute = 0, second = 0;
            long fraction = 0;
            var hasMinute = false;

            var end = this.Position;
            _ = this.SkipSpaces();
            if (this.TryConsume(':'))
            {
                _ = this.SkipSpaces();
                minute = this.ReadNumber(out var minuteDigits);
                if (minuteDigits == 0 || minuteDigits > most)
                    return DateTimeTextError.Syntax;
                hasMinute = true;

                end = this.Position;
                _ = this.SkipSpaces();
                var hasFraction = false;
                if (this.TryConsume(':'))
                {
                    _ = this.SkipSpaces();
                    second = this.ReadNumber(out var secondDigits);
                    if (secondDigits == 0 || secondDigits > most)
                        return DateTimeTextError.Syntax;

                    end = this.Position;
                    _ = this.SkipSpaces();
                    if (this.TryConsume(':'))
                    {
                        // Milliseconds after a colon: a count, not a fraction.
                        _ = this.SkipSpaces();
                        var milliseconds = this.ReadNumber(out var millisecondDigits);
                        if (millisecondDigits is 0 or > 3)
                            return DateTimeTextError.Syntax;
                        fraction = milliseconds * TimeSpan.TicksPerMillisecond;
                        end = this.Position;
                    }
                    else
                    {
                        hasFraction = this.TryConsume('.');
                    }
                }
                else
                {
                    // A fraction straight after the minutes: the legacy pair
                    // reads it as the seconds' fraction.
                    hasFraction = this.legacy && this.TryConsume('.');
                }
                if (hasFraction)
                {
                    _ = this.SkipSpaces();
                    var fractionError = this.ReadFraction(out fraction);
                    if (fractionError != DateTimeTextError.None)
                        return fractionError;
                    end = this.Position;
                }
            }

            this.Position = end;
            var meridiem = this.ReadMeridiem();
            return meridiem == 0 && !hasMinute ? DateTimeTextError.Syntax : Settle(hour, minute, second, fraction, meridiem, out time);
        }

        /// <summary>
        /// Reads the time behind an ISO <c>T</c>, <c>hh:mm:ss[.fraction]</c>:
        /// the hour in two digits, and to the legacy pair the minutes and
        /// seconds too; the legacy pair alone takes a space before the seconds
        /// or a fraction's digits, and AM / PM after them, under the styles that
        /// take a <c>Z</c>.
        /// </summary>
        public DateTimeTextError ParseIsoTime(out TimeValue time)
        {
            time = default;
            var hour = this.ReadNumber(out var hourDigits);
            if (hourDigits != 2 || !this.TryConsume(':'))
                return DateTimeTextError.Syntax;
            var minute = this.ReadNumber(out var minuteDigits);
            if (!this.IsIsoPart(minuteDigits))
                return DateTimeTextError.Syntax;
            // The legacy pair weighs the values before the missing seconds:
            // T24:00 is out of range, T23:59 unreadable.
            if (!this.TryConsume(':'))
                return this.legacy && (hour > 23 || minute > 59) ? DateTimeTextError.Range : DateTimeTextError.Syntax;
            if (this.legacy)
                _ = this.SkipSpaces();
            var second = this.ReadNumber(out var secondDigits);
            if (!this.IsIsoPart(secondDigits))
                return DateTimeTextError.Syntax;
            long fraction = 0;
            if (this.TryConsume('.'))
            {
                if (this.legacy)
                    _ = this.SkipSpaces();
                var fractionError = this.ReadFraction(out fraction);
                if (fractionError != DateTimeTextError.None)
                    return fractionError;
            }
            return Settle(hour, minute, second, fraction, this.legacy && this.style.Number is 0 or 127 ? this.ReadMeridiem() : '\0', out time);
        }

        private readonly bool IsIsoPart(int digits) => digits == 2 || (digits == 1 && !this.legacy);

        /// <summary>Reads an AM / PM with any spaces before it, as <c>'A'</c> or <c>'P'</c>, or nothing.</summary>
        private char ReadMeridiem()
        {
            var start = this.Position;
            _ = this.SkipSpaces();
            var meridiem = MeridiemAt(this.text, this.Position, out var length);
            this.Position = meridiem != 0 ? this.Position + length : start;
            return meridiem;
        }

        /// <summary>The time of the parts read, or that no such time exists.</summary>
        private static DateTimeTextError Settle(int hour, int minute, int second, long fraction, char meridiem, out TimeValue time)
        {
            time = default;
            if (minute > 59 || second > 59)
                return DateTimeTextError.Range;
            switch (meridiem)
            {
                case 'A':
                    if (hour > 12)
                        return DateTimeTextError.Range;
                    if (hour == 12)
                        hour = 0;
                    break;
                case 'P':
                    if (hour is 0 or > 23)
                        return DateTimeTextError.Range;
                    if (hour < 12)
                        hour += 12;
                    break;
                default:
                    if (hour > 23)
                        return DateTimeTextError.Range;
                    break;
            }

            time = new TimeValue((hour * TimeSpan.TicksPerHour) + (minute * TimeSpan.TicksPerMinute) + (second * TimeSpan.TicksPerSecond) + fraction);
            return DateTimeTextError.None;
        }

        /// <summary>
        /// Reads fractional-second digits into ticks. The legacy pair takes at
        /// most three; the newer types nine, rounding half up at the seventh.
        /// </summary>
        private DateTimeTextError ReadFraction(out long ticks)
        {
            ticks = 0;
            var roundsUp = false;
            var digits = 0;
            while (!this.AtEnd && char.IsAsciiDigit(this.text[this.Position]))
            {
                var digit = this.text[this.Position] - '0';
                if (digits < 7)
                    ticks = (ticks * 10) + digit;
                else if (digits == 7)
                    roundsUp = digit >= 5;
                digits++;
                this.Position++;
            }
            if (digits == 0 || digits > (this.legacy ? 3 : 9))
                return DateTimeTextError.Syntax;
            for (var i = Math.Min(digits, 7); i < 7; i++)
                ticks *= 10;
            if (roundsUp)
                ticks++;
            return DateTimeTextError.None;
        }

        /// <summary>
        /// Reads an offset, at most fourteen hours either way: <c>±hh:mm</c> to
        /// the letter when <paramref name="padded"/>, as an ISO date or an ISO
        /// <c>T</c> time takes it, and otherwise with one digit or two and
        /// spaces around them.
        /// </summary>
        public DateTimeTextError ParseOffset(bool padded, out TimeSpan offset)
        {
            offset = default;
            var negative = this.Peek == '-';
            this.Position++;
            if (!padded)
                _ = this.SkipSpaces();
            var hours = this.ReadNumber(out var hourDigits);
            if (!padded)
                _ = this.SkipSpaces();
            if (!this.TryConsume(':'))
                return DateTimeTextError.Syntax;
            if (!padded)
                _ = this.SkipSpaces();
            var minutes = this.ReadNumber(out var minuteDigits);
            if (hourDigits is 0 or > 2 || minuteDigits is 0 or > 2 || (padded && (hourDigits != 2 || minuteDigits != 2)))
                return DateTimeTextError.Syntax;
            if (minutes > 59 || (hours * 60) + minutes > 14 * 60)
                return DateTimeTextError.Syntax;
            offset = new TimeSpan(negative ? -hours : hours, negative ? -minutes : minutes, 0);
            return DateTimeTextError.None;
        }

        /// <summary>The date of the parts read, in the style's calendar, or that no such date exists.</summary>
        private readonly DateTimeTextError Build(int year, int month, int day, out DateOnly date)
        {
            date = default;
            if (month is < 1 or > 12 || day < 1)
                return DateTimeTextError.Range;
            if (this.style.IsHijri)
            {
                // The calendar ends with 9999-12-31, the third day of the
                // fourth month of 9666.
                if (year is < 1 or > 9666 || (year == 9666 && (month, day).CompareTo((4, 3)) > 0) || day > SqlValue.HijriCal.GetDaysInMonth(year, month))
                    return DateTimeTextError.Range;
                date = DateOnly.FromDateTime(SqlValue.HijriCal.ToDateTime(year, month, day, 0, 0, 0, 0));
                return DateTimeTextError.None;
            }
            if (year is < 1 or > 9999 || day > DateTime.DaysInMonth(year, month))
                return DateTimeTextError.Range;
            date = new DateOnly(year, month, day);
            return DateTimeTextError.None;
        }
    }

    private static bool IsLetterAt(ReadOnlySpan<char> text, int index) =>
        index < text.Length && char.IsAsciiLetter(text[index]);

    /// <summary>Returns <c>'A'</c> or <c>'P'</c> for an AM / PM at <paramref name="index"/>, else 0.</summary>
    private static char MeridiemAt(ReadOnlySpan<char> text, int index, out int length)
    {
        length = 2;
        if (index + 1 >= text.Length || text[index + 1] is not ('M' or 'm') || IsLetterAt(text, index + 2))
            return '\0';
        return text[index] switch
        {
            'A' or 'a' => 'A',
            'P' or 'p' => 'P',
            _ => '\0',
        };
    }

    private static readonly string[] MonthNames =
    [
        "JANUARY", "FEBRUARY", "MARCH", "APRIL", "MAY", "JUNE",
        "JULY", "AUGUST", "SEPTEMBER", "OCTOBER", "NOVEMBER", "DECEMBER",
    ];

    /// <summary>
    /// 1–12 for a month name in the session's language (case aside); 0
    /// otherwise. us_english takes a name in full or its first three letters;
    /// another language its own full or abbreviated names from
    /// <c>sys.syslanguages</c>, and no English one (probed 2026-10-04 against
    /// SQL Server 2025: '1 März 2020' reads under Deutsch, '1 March 2020'
    /// doesn't).
    /// </summary>
    private static int MonthNumber(ReadOnlySpan<char> word)
    {
        var language = DateTextSettings.Current.Language;
        if (language != Language.Default)
        {
            var months = language.MonthNames;
            var shortMonths = language.ShortMonthNames;
            for (var i = 0; i < months.Length; i++)
            {
                if (word.Equals(months[i], StringComparison.OrdinalIgnoreCase) || word.Equals(shortMonths[i], StringComparison.OrdinalIgnoreCase))
                    return i + 1;
            }
            return 0;
        }
        for (var i = 0; i < MonthNames.Length; i++)
        {
            var name = MonthNames[i].AsSpan();
            if ((word.Length == 3 || word.Length == name.Length) && word.Equals(name[..word.Length], StringComparison.OrdinalIgnoreCase))
                return i + 1;
        }
        return 0;
    }

    /// <summary>A written year: anything short of four digits below 100 is read through the request's <see cref="TwoDigitYearCutoff"/>.</summary>
    private static int Year(int value, int digits) =>
        digits > 3 || value > 99 ? value : DateTextSettings.Current.Cutoff.Expand(value);
}
