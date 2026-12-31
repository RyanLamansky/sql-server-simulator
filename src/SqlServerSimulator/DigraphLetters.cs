using System.Buffers;

namespace SqlServerSimulator;

/// <summary>
/// The letters a language writes with two or three characters — Czech
/// <c>ch</c>, Hungarian <c>dzs</c>, Danish <c>aa</c> — each one character to a
/// search as well as to an order: <c>N'Chata' LIKE N'C%'</c> is false under
/// <c>Czech_CI_AS</c>, and <c>LIKE N'_ata'</c> true. They are taken from the
/// left, and one whose first half alone is small is two letters, <c>cH</c>
/// (probed 2026-12-31 against SQL Server 2025, 794 pairs under 141 names).
/// </summary>
internal sealed class DigraphLetters
{
    private readonly string[] letters;

    private readonly Order order;

    private readonly SearchValues<string> search;

    /// <summary>What the culture's own comparison makes of the pairs.</summary>
    private enum Order
    {
        /// <summary>One letter, in its place.</summary>
        Letters,

        /// <summary>Two letters, which are to be one after every pair with the first.</summary>
        AfterFirst,

        /// <summary>One letter where real has two.</summary>
        None,
    }

    private DigraphLetters(Order order, string letters)
    {
        this.order = order;
        this.letters = letters.Split(' ');
        this.search = SearchValues.Create(this.letters, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The letters of a collation's family (its name prefix), or null.</summary>
    public static DigraphLetters? Of(string family, int version) => (family, version) switch
    {
        ("Albanian", 100) => new(Order.Letters, "dh gj ll nj rr sh th xh zh"),
        ("Bosnian_Latin" or "Croatian" or "SQL_Croatian", _) => new(Order.Letters, "dž lj nj"),
        ("Breton", _) => new(Order.Letters, "c'h ch"),
        ("Czech" or "Slovak" or "SQL_Czech" or "SQL_Slovak" or "Upper_Sorbian", _) => new(Order.Letters, "ch"),
        ("Danish_Greenlandic" or "Danish_Norwegian" or "SQL_Danish_Pref", _) => new(Order.Letters, DoubleA),
        ("Hungarian" or "SQL_Hungarian", _) => new(Order.Letters, "cs dzs dz gy ly ny sz ty zs"),
        ("Hungarian_Technical", _) => new(Order.None, "cs dz gy ly ny sz ty zs"),
        ("Maori", _) => new(Order.AfterFirst, "ng wh"),
        ("Mapudungan", _) => new(Order.AfterFirst, "ch ll ng tr"),
        ("Norwegian", _) => new(Order.None, DoubleA),
        ("Serbian_Cyrillic" or "Serbian_Latin", _) => new(Order.AfterFirst, "dž lj nj"),
        ("Traditional_Spanish", _) => new(Order.AfterFirst, "ch ll"),
        ("Uighur", _) => new(Order.AfterFirst, "ch gh nh sh"),
        ("Vietnamese", _) => new(Order.AfterFirst, "ch gi kh ng nh ph qu th tr"),
        ("Welsh", _) => new(Order.Letters, "ch dd ff ll ng ph rh th"),
        _ => null,
    };

    // Danish has it with å in order and differing from it as by an accent.
    private const string DoubleA = "aa";

    /// <summary>Whether real has them for letters at all.</summary>
    public bool AreLetters => this.order != Order.None;

    /// <summary>Whether <paramref name="s"/> holds one of the pairs, in any case.</summary>
    public bool Holds(ReadOnlySpan<char> s) => s.ContainsAny(this.search);

    /// <summary>The code units of the letter that begins at <paramref name="i"/> where no letter reaches over it, 0 for none; <paramref name="anyCase"/> takes <c>cH</c> as well.</summary>
    private int At(ReadOnlySpan<char> s, int i, bool anyCase = false)
    {
        foreach (var letter in this.letters)
        {
            if (s[i..].StartsWith(letter, StringComparison.OrdinalIgnoreCase)
                && (anyCase || (char.IsUpper(s[i]) && !s[(i + 1)..(i + letter.Length)].ContainsAnyInRange('a', 'z')) || !HasUpper(s[(i + 1)..(i + letter.Length)])))
            {
                return letter.Length;
            }
        }
        return 0;

        static bool HasUpper(ReadOnlySpan<char> s)
        {
            foreach (var c in s)
            {
                if (char.IsUpper(c))
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// The code units of the letter <paramref name="s"/>[<paramref name="i"/>]
    /// is in, counted from the left, and how far into it that is; one and 0
    /// for a character that is its own.
    /// </summary>
    public (int Length, int Into) LetterAt(ReadOnlySpan<char> s, int i)
    {
        var start = i;
        while (start > 0 && (this.At(s, start - 1) > 1 || (start > 1 && this.At(s, start - 2) > 2)))
            start--;
        while (true)
        {
            var length = Math.Max(1, this.At(s, start));
            if (i < start + length)
                return (length, i - start);
            start += length;
        }
    }

    /// <summary>
    /// Writes what a comparison reads for the pair at <paramref name="i"/>, a
    /// letter or what the culture alone takes for one, and says how much it
    /// took; false where there is neither, or the culture has it right, as it
    /// has in <paramref name="search"/> what is only to be put in order.
    /// </summary>
    public bool TrySpell(ReadOnlySpan<char> s, int i, bool caseSensitive, bool accentSensitive, bool search, Span<char> room, out int read, out int written)
    {
        const char Joiner = '\u034F', LowMark = '\u0332', Last = '\uFDEF';
        (read, written) = (this.At(s, i), 0);
        if (read == 0 || this.order == Order.None)
        {
            if (this.order == Order.AfterFirst || this.At(s, i, anyCase: true) == 0)
                return false;
            // The joiner keeps the culture from reading the two as one.
            (read, written) = (1, 2);
            (room[0], room[1]) = (s[i], Joiner);
            return true;
        }
        if (this.order == Order.AfterFirst)
        {
            if (search)
                return false;
            var letter = s.Slice(i, read);
            var place = 0;
            for (var k = 0; k < this.letters.Length; k++)
            {
                if (letter.Equals(this.letters[k], StringComparison.OrdinalIgnoreCase))
                    place = this.letters.Length - 1 - k;
            }
            (room[0], room[1], room[2]) = (s[i], (char)(Last - place), LowMark);
            written = caseSensitive && char.IsUpper(s[i + 1]) ? 3 : 2;
            return true;
        }
        if (!accentSensitive || this.letters[0] != DoubleA)
            return false;
        (room[0], room[1], room[2]) = (s[i], s[i + 1], LowMark);
        written = 3;
        return true;
    }
}
