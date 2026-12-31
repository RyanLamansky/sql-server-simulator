namespace SqlServerSimulator;

internal abstract partial class Collation
{
    /// <summary>
    /// Which characters weigh nothing and which marks are characters of their
    /// own; <see langword="null"/> for a binary collation, to which every
    /// character is but itself.
    /// </summary>
    internal virtual WeightlessCharacters? Weightless => null;
}

/// <summary>
/// The characters <c>LIKE</c> and the searching functions treat otherwise than
/// as a letter: a code point the collation's version doesn't know weighs
/// nothing, <c>N'a' + NCHAR(0x0378) + N'b' = N'ab'</c> under every name that
/// isn't binary, and neither does an accent where the name folds accents. The
/// surrogates split by version: an unversioned name ignores every one, so a
/// whole supplementary character weighs nothing, while version 90 and later
/// weigh each half by itself and ignore the first halves of the planes 3 to 14
/// (probed 2026-09-29 against SQL Server 2025 under 31 names).
/// </summary>
internal sealed class WeightlessCharacters(CollationWeights weights, bool ignoresAccents)
{
    private readonly CollationWeights weights = weights;

    private readonly bool ignoresAccents = ignoresAccents;

    /// <summary>Version 90 and later weigh every surrogate pair; the unversioned names drop both halves.</summary>
    internal bool WeighsPairs => this.weights.Version >= 90;

    /// <summary>Whether these are the characters of version 140, whose names tell variation selectors.</summary>
    internal bool IsVersion140 => this.weights.Version >= 140;

    /// <summary>Whether these are the characters of version 100 or a later one.</summary>
    internal bool IsVersion100 => this.weights.Version >= 100;

    /// <summary>
    /// Whether <paramref name="c"/> goes with a match that ends right before it
    /// though it weighs nothing: <c>REPLACE(N'a' + NCHAR(0x0E4C), N'a', N'')</c>
    /// is empty, where any other character of no weight stays (probed
    /// 2026-12-31 against SQL Server 2025 by every BMP code unit under eight
    /// names).
    /// </summary>
    internal bool GoesWithMatch(char c) => c switch
    {
        '\u0B3C' or '\u0B3D' or '\u0DCA' => this.weights.Version == 100,
        '\u0B70' => this.IsVersion100,
        '\u0E4C' => true,
        _ => false,
    };

    /// <summary>
    /// Whether <paramref name="c"/> weighs nothing under any name of the
    /// version, an accent an accent-insensitive one folds not being such.
    /// </summary>
    internal bool IsIgnored(char c) => CollationWeights.KindOf(this.weights[c]) == CollationWeights.Kind.Nothing;

    /// <summary>Whether <paramref name="c"/> is an accent on the letter before it.</summary>
    internal bool IsMark(char c) => CollationWeights.KindOf(this.weights[c]) == CollationWeights.Kind.Mark;

    private bool IsWeightless(char c) =>
        CollationWeights.KindOf(this.weights[c]) is var kind && (kind == CollationWeights.Kind.Nothing || (this.ignoresAccents && kind == CollationWeights.Kind.Mark));

    /// <summary>Whether <paramref name="s"/> holds a ligature, or another character that weighs as several letters.</summary>
    internal bool HoldsLigature(ReadOnlySpan<char> s)
    {
        foreach (var c in s)
        {
            if (CollationWeights.KindOf(this.weights[c]) == CollationWeights.Kind.Expands)
                return true;
        }
        return false;
    }

    /// <summary><paramref name="s"/> without the characters that weigh nothing under any name of the version, and with each ligature as its letters.</summary>
    internal string ForChecksum(string s)
    {
        System.Text.StringBuilder? kept = null;
        for (var i = 0; i < s.Length; i++)
        {
            var kind = CollationWeights.KindOf(this.weights[s[i]]);
            if (kind is CollationWeights.Kind.Nothing or CollationWeights.Kind.Expands)
            {
                kept ??= new System.Text.StringBuilder(s.Length + 8).Append(s, 0, i);
                if (kind == CollationWeights.Kind.Expands)
                    _ = kept.Append(CollationWeights.ExpansionOf(s[i]));
            }
            else
            {
                _ = kept?.Append(s[i]);
            }
        }
        return kept?.ToString() ?? s;
    }

    /// <summary>
    /// Whether the code unit at <paramref name="i"/> weighs nothing on real —
    /// which <c>LIKE</c>'s <c>_</c> doesn't count as a character of its own
    /// (<c>N'a' + NCHAR(0x0378) + N'b' LIKE N'a_b'</c> is false and
    /// <c>LIKE N'ab'</c> true, and so for U+200D and NUL; probed 2026-09-29
    /// against SQL Server 2025). A surrogate pair real weighs is never.
    /// </summary>
    internal bool IsWeightlessAt(ReadOnlySpan<char> s, int i)
    {
        var c = s[i];
        if (c == '\0')
            return true;
        if (!this.IsWeightless(c))
            return false;
        return !this.WeighsPairs || !char.IsSurrogate(c)
            || (char.IsHighSurrogate(c) ? i + 1 >= s.Length || !char.IsLowSurrogate(s[i + 1]) : i == 0 || !char.IsHighSurrogate(s[i - 1]));
    }

    /// <summary>
    /// Whether <paramref name="mark"/>, a combining mark by its Unicode
    /// category, is a character of its own: the vowel signs of most Indic
    /// scripts and Thai, the Arabic ones in the unversioned names, by the
    /// collation's version alone (probed 2026-12-30 against SQL Server 2025 by
    /// testing <c>N'a' + NCHAR(n) LIKE N'__'</c> for every BMP mark under 13
    /// names). <c>N'ที่' LIKE N'ท%'</c> is true where <c>N'é'</c> written as
    /// two code units isn't <c>LIKE N'e%'</c>.
    /// </summary>
    internal bool IsStandingMark(char mark) =>
        CollationWeights.KindOf(this.weights[mark]) is not (CollationWeights.Kind.Nothing or CollationWeights.Kind.Mark)
            && System.Globalization.CharUnicodeInfo.GetUnicodeCategory(mark) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark or System.Globalization.UnicodeCategory.EnclosingMark;
}
