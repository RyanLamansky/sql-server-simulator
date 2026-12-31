using System.Buffers;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// The text a <c>REGEXP_*</c> member searches, one code unit to a character:
/// RE2 reads code points, whatever the collation, so an emoji is one <c>.</c>
/// and one position (probed 2026-12-31 against SQL Server 2025). Each
/// supplementary character is written as a private-use character the text has
/// no other use for, in the order of their code points, and half of one
/// standing alone as U+FFFD, which is what comes back of it.
/// </summary>
internal readonly struct RegexText
{
    private const char FirstUnit = '\uE000';

    private const char LastUnit = '\uF8FF';

    private static readonly SearchValues<char> Surrogates = SearchValues.Create(Enumerable.Range(0xD800, 0x800).Select(static c => (char)c).ToArray());

    /// <summary>What the pattern is matched against.</summary>
    public readonly string Units;

    /// <summary>The supplementary characters of the text, ascending.</summary>
    public readonly int[] Characters;

    /// <summary>What stands for each of <see cref="Characters"/>.</summary>
    public readonly char[] Stand;

    private RegexText(string units, int[] characters, char[] stand) => (this.Units, this.Characters, this.Stand) = (units, characters, stand);

    public static RegexText Of(string text)
    {
        if (!text.AsSpan().ContainsAny(Surrogates))
            return new(text, [], []);

        var found = new SortedSet<int>();
        var units = new char[text.Length];
        foreach (var rune in text.EnumerateRunes())
        {
            if (!rune.IsBmp)
                _ = found.Add(rune.Value);
        }

        int[] characters = [.. found];
        var stand = new char[characters.Length];
        var next = FirstUnit;
        for (var i = 0; i < stand.Length; i++)
        {
            while (next <= LastUnit && text.AsSpan().Contains(next))
                next++;
            if (next > LastUnit)
                throw new NotSupportedException("A REGEXP_* function over a text of more different supplementary characters than there are private-use ones is not modeled.");
            stand[i] = next++;
        }

        var count = 0;
        foreach (var rune in text.EnumerateRunes())
            units[count++] = rune.IsBmp ? (char)rune.Value : stand[Array.BinarySearch(characters, rune.Value)];
        return new(new string(units, 0, count), characters, stand);
    }

    /// <summary>Part of <see cref="Units"/> as the text had it.</summary>
    public string Original(string part)
    {
        if (this.Characters.Length == 0 || !part.AsSpan().ContainsAnyInRange(FirstUnit, LastUnit))
            return part;
        var original = new System.Text.StringBuilder(part.Length + 8);
        foreach (var c in part)
        {
            _ = Array.BinarySearch(this.Stand, c) is >= 0 and var at
                ? original.Append(char.ConvertFromUtf32(this.Characters[at]))
                : original.Append(c);
        }
        return original.ToString();
    }
}
