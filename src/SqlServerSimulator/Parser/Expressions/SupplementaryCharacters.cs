using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// How a string function counts a text's characters: by code unit, save under
/// a supplementary-character-aware collation (an <c>_SC</c> name, version 140
/// and a UTF-8 one), where a surrogate pair is one — <c>LEN(N'😀')</c> is 1 and
/// <c>SUBSTRING(N'😀X', 1, 1)</c> the whole emoji. In UTF-8 data a variation
/// selector belongs to the character before it as well, and in all data under
/// a version 140 name: <c>LEN</c> of <c>'❤️'</c> is 1 there and 2 in
/// <c>nvarchar</c> under another. Half of a pair
/// standing alone takes whatever code unit follows it (probed 2026-12-31
/// against SQL Server 2025).
/// </summary>
internal readonly struct SupplementaryCharacters
{
    private readonly bool wholePairs;

    private readonly bool withSelectors;

    private SupplementaryCharacters(bool wholePairs, bool withSelectors) => (this.wholePairs, this.withSelectors) = (wholePairs, withSelectors);

    /// <summary>The count over a value of <paramref name="type"/>.</summary>
    public static SupplementaryCharacters Of(SqlType type) =>
        type.Collation is { } collation ? Of(collation, SqlType.IsNationalStringCategory(type)) : default;

    /// <summary>The count over text matched under <paramref name="collation"/>, <paramref name="national"/> or in its code page.</summary>
    public static SupplementaryCharacters Of(Collation collation, bool national) =>
        new(national ? collation.ReadsWholeCharacters : collation.IsSupplementaryCharacterAware, JoinSelectors(collation, national));

    /// <summary>
    /// The count <c>PATINDEX</c> gives a position in: a binary UTF-8 name's
    /// national text goes by characters too, and only the subject's type says
    /// whether a selector is part of one.
    /// </summary>
    public static SupplementaryCharacters OfPattern(Collation collation, bool nationalSubject) =>
        new(collation.IsSupplementaryCharacterAware || collation.StorageEncoding.CodePage == 65001, JoinSelectors(collation, nationalSubject));

    /// <summary>Whether a variation selector is part of the character before it.</summary>
    private static bool JoinSelectors(Collation collation, bool national) => (!national && collation.AnsiCodePage == 65001) || collation.Weightless is { IsVersion140: true };

    private int LengthAt(ReadOnlySpan<char> s, int i)
    {
        if (!this.wholePairs)
            return 1;
        var length = char.IsSurrogate(s[i]) && i + 1 < s.Length ? 2 : 1;
        return this.withSelectors ? length + Collation.SelectorAt(s, i + length) : length;
    }

    /// <summary>The characters of <paramref name="s"/>.</summary>
    public int Count(ReadOnlySpan<char> s) => this.wholePairs ? this.CountTo(s, s.Length) : s.Length;

    /// <summary>The characters that begin ahead of code unit <paramref name="unit"/>.</summary>
    public int CountTo(ReadOnlySpan<char> s, int unit)
    {
        if (!this.wholePairs)
            return Math.Min(unit, s.Length);
        var count = 0;
        for (var i = 0; i < unit && i < s.Length; count++)
            i += this.LengthAt(s, i);
        return count;
    }

    /// <summary>The code unit character <paramref name="count"/>, from 0, begins at, the text's length past its last.</summary>
    public int UnitOf(ReadOnlySpan<char> s, int count)
    {
        if (!this.wholePairs)
            return Math.Clamp(count, 0, s.Length);
        var i = 0;
        for (var seen = 0; i < s.Length && seen < count; seen++)
            i += this.LengthAt(s, i);
        return i;
    }

    /// <summary>
    /// <paramref name="count"/> characters from <paramref name="start"/>, from
    /// 0. The start is found an ASCII character at a time without its selector,
    /// so the second character of a keycap <c>'1️⃣'</c> is the selector itself.
    /// </summary>
    public string Substring(string s, int start, int count)
    {
        var from = 0;
        if (!this.withSelectors)
        {
            from = this.UnitOf(s, start);
        }
        else
        {
            for (var seen = 0; from < s.Length && seen < start; seen++)
                from += char.IsAscii(s[from]) ? 1 : this.LengthAt(s, from);
        }
        return s.Substring(from, this.UnitOf(s.AsSpan(from), count));
    }

    /// <summary>The characters that fit in <paramref name="units"/> code units, half of one filling the last where halves count.</summary>
    public string Fitting(string s, int units)
    {
        if (units >= s.Length || !this.wholePairs)
            return units >= s.Length ? s : s[..units];
        var end = 0;
        while (end + this.LengthAt(s, end) is var next && next <= units)
            end = next;
        return s[..end];
    }

    /// <summary>The first <paramref name="count"/> characters.</summary>
    public string Left(string s, int count) => count >= s.Length ? s : s[..this.UnitOf(s, count)];

    /// <summary>The last <paramref name="count"/> characters.</summary>
    public string Right(string s, int count) => count >= s.Length ? s : s[this.UnitOf(s, this.Count(s) - count)..];

    /// <summary>The characters in reverse.</summary>
    public string Reverse(string s)
    {
        var reversed = new char[s.Length];
        for (int i = 0, end = s.Length; i < s.Length;)
        {
            var length = this.LengthAt(s, i);
            end -= length;
            s.AsSpan(i, length).CopyTo(reversed.AsSpan(end));
            i += length;
        }
        return new string(reversed);
    }

    /// <summary>
    /// The code point at the start of <paramref name="s"/>, which holds
    /// something; what follows a first half is read as the second, whatever it
    /// is.
    /// </summary>
    public static int LeadingCodepoint(string s) =>
        char.IsHighSurrogate(s[0]) && s.Length > 1
            ? 0x10000 + ((s[0] - 0xD800) << 10) + (s[1] & 0x3FF)
            : s[0];
}
