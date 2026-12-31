using System.Text;

namespace SqlServerSimulator;

internal abstract partial class Collation
{
    /// <summary>
    /// The body of every name that isn't binary, over the weights its family
    /// and version have on SQL Server (<see cref="CollationWeights"/>); a
    /// <c>SQL_</c> name's <c>varchar</c> data has one of its own
    /// (<see cref="ForVarcharStorage"/>).
    /// </summary>
    /// <remarks>
    /// <para>Two texts compare by their letters first, end to end, then by the
    /// first difference in accents, then in case, in small and large kana, in
    /// hiragana and katakana, in the width of kana, and last by their hyphens,
    /// apostrophes and controls, each only where the name weighs it:
    /// <c>N'à'</c> &lt; <c>N'Ao'</c>, <c>N'coop'</c> &lt; <c>N'co-op'</c>
    /// (probed 2026-12-31 against SQL Server 2025). French takes the last
    /// difference in accents. The shorter text is padded with spaces.</para>
    /// <para>A letter's accents add up: <c>é</c> is <c>e</c> and an acute, and so
    /// is a text that has the two. A mark with no letter to be on is an accent
    /// above any letter's.</para>
    /// </remarks>
    internal sealed class WindowsCollation : Collation
    {
        private readonly string name;

        private readonly string description;

        private readonly string family;

        private readonly int version;

        private readonly bool caseSensitive;

        private readonly bool accentSensitive;

        private readonly Encoding storageEncoding;

        private readonly int ansiCodePage;

        private readonly bool isSupplementaryCharacterAware;

        private readonly SurrogateMatching surrogateMatching;

        // French compares accents from the end of the text.
        private readonly bool lastAccentFirst;

        // Under a Thai name a vowel written ahead of its consonant is one
        // character with it, the consonant weighing first and the vowel above
        // every one written behind: the dictionary's order, ก กา เก แก ไก ขา.
        // Under every other name it is a letter of its own ahead of the
        // consonants (probed 2026-12-30 against SQL Server 2025).
        private readonly bool joinsLeadingVowels;

        // Every bit of a weight this name may tell two characters apart by, and
        // those of them that are the case, with or without the width.
        private readonly ulong weighed;

        private readonly ulong caseBits;

        private readonly bool weighsWidth;

        private readonly Collation? varcharBody;

        private WeightlessCharacters? weightless;

        internal WindowsCollation(string name, string description, string family, int version, NameSensitivity sensitivity, Encoding storageEncoding, int ansiCodePage, bool isSupplementaryCharacterAware, SurrogateMatching surrogateMatching)
        {
            this.name = name;
            this.description = description;
            this.family = family;
            this.version = version;
            this.caseSensitive = sensitivity.Case;
            this.accentSensitive = sensitivity.Accent;
            this.storageEncoding = storageEncoding;
            this.ansiCodePage = ansiCodePage;
            this.isSupplementaryCharacterAware = isSupplementaryCharacterAware;
            this.surrogateMatching = surrogateMatching;
            this.lastAccentFirst = family == "French";
            this.joinsLeadingVowels = family == "Thai";
            this.weighsWidth = sensitivity.Width;
            this.caseBits = (sensitivity.Case, sensitivity.Width) switch
            {
                (true, true) => CollationWeights.CaseAndWidthMask,
                (true, false) => CollationWeights.CaseMask,
                (false, true) => CollationWeights.WidthMask,
                _ => 0,
            };
            this.weighed = CollationWeights.PrimaryMask | this.caseBits
                | (sensitivity.Accent || version >= 100 ? CollationWeights.AccentMask | CollationWeights.SmallMask : 0)
                | (sensitivity.Kana ? CollationWeights.KanaMask : 0)
                | (sensitivity.Width ? CollationWeights.KanaWidthMask : 0);
            if (name.StartsWith("SQL_", StringComparison.OrdinalIgnoreCase))
                this.varcharBody = new SortOrderCollation(this);
        }

        /// <summary>What a name says it is sensitive to.</summary>
        internal readonly struct NameSensitivity(bool letterCase, bool accent, bool kana, bool width)
        {
            public readonly bool Case = letterCase;
            public readonly bool Accent = accent;
            public readonly bool Kana = kana;
            public readonly bool Width = width;
        }

        public override string Name => this.name;

        public override string Description => this.description;

        public override bool CaseSensitive => this.caseSensitive;

        internal override bool IgnoresAccents => !this.accentSensitive;

        internal override Encoding StorageEncoding => this.storageEncoding;

        internal override int AnsiCodePage => this.ansiCodePage;

        internal override bool IsSupplementaryCharacterAware => this.isSupplementaryCharacterAware;

        internal override SurrogateMatching SurrogateMatching => this.surrogateMatching;

        internal override bool ReadsNamesByCharacter => this.Table.Digraphs is null;

        internal override bool NamesPlainly => this.weighed == (CollationWeights.PrimaryMask | CollationWeights.AccentMask | CollationWeights.SmallMask) && this.accentSensitive && this.Table.IsUntailored;

        internal override Collation ForVarcharStorage() => this.varcharBody ?? this;

        /// <summary>The name's weights, read when it first compares.</summary>
        private CollationWeights Table => field ??= CollationWeights.For(this.family, this.version);

        internal override bool EndsClassWithPattern => true;

        internal override WeightlessCharacters Weightless => this.weightless ??= new(this.Table, !this.accentSensitive);

        internal override bool SortsAsciiPrefixesTogether => this.sortsAlphabetically ??= this.ComputeSortsAlphabetically();

        internal override bool SortsPrintableAsciiPrefixesTogether => this.SortsAsciiPrefixesTogether;

        private bool? sortsAlphabetically;

        // Whether no two ASCII characters make a letter, and each letter and
        // digit is one of its own right after the one before it in the alphabet:
        // Lithuanian has y behind i, and Swedish w is v with an accent.
        private bool ComputeSortsAlphabetically()
        {
            for (var c = '0'; c <= 'z'; c++)
            {
                if (char.IsAsciiLetterOrDigit(c) && CollationWeights.PrimaryOf(this.Table[c]) <= CollationWeights.PrimaryOf(this.Table[(char)(c - 1)]))
                    return false;
            }
            return this.Table.Digraphs is null;
        }

        public override int Compare(string? x, string? y) =>
            x is null ? (y is null ? 0 : -1)
            : y is null ? 1
            : this.CompareWeights(x, y);

        // Identical text is equal under any collation, which settles the common
        // match of a name spelled as declared.
        public override bool Equals(string? x, string? y) =>
            x is null
                ? y is null
                : y is not null && (string.Equals(x, y, StringComparison.Ordinal) || this.CompareWeights(x, y) == 0);

        /// <summary>The first difference at each level below the letters, as far as two texts are read.</summary>
        private struct Differences
        {
            private sbyte accent, letterCase, small, kana, kanaWidth;

            public void NoteAccent(bool below, bool last)
            {
                if (last || this.accent == 0)
                    this.accent = below ? (sbyte)-1 : (sbyte)1;
            }

            /// <summary>Notes how <paramref name="x"/> and <paramref name="y"/>, one letter, differ.</summary>
            public void Note(ulong x, ulong y, WindowsCollation owner)
            {
                var among = (x ^ y) & owner.weighed;
                if (!owner.accentSensitive && ((x | y) & CollationWeights.KeepsAccent) == 0)
                    among &= ~(CollationWeights.AccentMask | CollationWeights.SmallMask);
                if (among == 0)
                    return;
                if ((among & CollationWeights.AccentMask) != 0)
                    this.NoteAccent((x & CollationWeights.AccentMask) < (y & CollationWeights.AccentMask), owner.lastAccentFirst);
                First(ref this.letterCase, x, y, among & owner.caseBits);
                First(ref this.small, x, y, among & CollationWeights.SmallMask);
                First(ref this.kana, x, y, among & CollationWeights.KanaMask);
                First(ref this.kanaWidth, x, y, among & CollationWeights.KanaWidthMask);
            }

            private static void First(ref sbyte level, ulong x, ulong y, ulong bits)
            {
                if (level == 0 && bits != 0)
                    level = (x & bits) < (y & bits) ? (sbyte)-1 : (sbyte)1;
            }

            public readonly int Outcome =>
                this.accent != 0 ? this.accent
                : this.letterCase != 0 ? this.letterCase
                : this.small != 0 ? this.small
                : this.kana != 0 ? this.kana
                : this.kanaWidth;
        }

        private int CompareWeights(ReadOnlySpan<char> x, ReadOnlySpan<char> y)
        {
            var weights = this.Table;
            var index = x.CommonPrefixLength(y);
            // What both begin with weighs alike, but for a last letter that
            // what follows is an accent on or part of.
            if (index > 0 && index < Math.Max(x.Length, y.Length))
            {
                if ((index < x.Length && !IsPlain(x[index])) || (index < y.Length && !IsPlain(y[index])) || !IsPlain(x[index - 1]))
                {
                    do
                        index--;
                    while (index > 0 && (!IsPlain(x[index]) || !IsPlain(x[index - 1])));
                }
            }

            // As long as each character of both is a letter by itself, one look
            // at each settles it.
            var differences = default(Differences);
            var before = differences;
            var longest = Math.Max(x.Length, y.Length);
            for (; index < longest; index++)
            {
                var a = index < x.Length ? weights[x[index]] : weights.Space;
                var b = index < y.Length ? weights[y[index]] : weights.Space;
                if (((a | b) & CollationWeights.NotPlain) != 0)
                {
                    // An accent goes on the letter before it.
                    return index == 0
                        ? this.CompareElements(x, y, 0, default)
                        : this.CompareElements(x, y, index - 1, before);
                }
                before = differences;
                if (((a ^ b) & this.weighed) == 0)
                    continue;
                if ((a & CollationWeights.PrimaryMask) != (b & CollationWeights.PrimaryMask))
                    return a < b ? -1 : 1;
                differences.Note(a, b, this);
            }
            return differences.Outcome;

            bool IsPlain(char c) => (weights[c] & CollationWeights.NotPlain) == 0;
        }

        /// <summary>The comparison as the elements make it, which <see cref="Compare"/>'s shorter way for plain text answers as.</summary>
        internal int CompareElements(string x, string y) => this.CompareElements(x, y, 0, default);

        // The two from start on, letter by letter, where some character is more
        // or less than a letter.
        private int CompareElements(ReadOnlySpan<char> x, ReadOnlySpan<char> y, int start, Differences differences)
        {
            var first = new Cursor(x, this, start);
            var second = new Cursor(y, this, start);
            var a = first.MoveNext();
            var b = second.MoveNext();
            // The first difference in what weighs least: 1 or -1 while only the
            // one text has had such a character where the other had none, which
            // makes it the greater unless the other has one further on.
            int minimal = 0, ahead = 0;
            while (a != Element.End || b != Element.End)
            {
                if (a == Element.Minimal || b == Element.Minimal)
                {
                    if (minimal == 0 && ahead == 0 && a == b)
                        minimal = first.Weight.CompareTo(second.Weight);
                    else if (minimal == 0 && ahead == 0)
                        ahead = a == Element.Minimal ? 1 : -1;
                    else if (minimal == 0 && (ahead > 0 ? b : a) == Element.Minimal)
                        minimal = -ahead;
                    var both = a == b;
                    if (both || a == Element.Minimal)
                        a = first.MoveNext();
                    if (both || b == Element.Minimal)
                        b = second.MoveNext();
                }
                else if (a == Element.LoneMark || b == Element.LoneMark)
                {
                    if (a != b)
                        differences.NoteAccent(b == Element.LoneMark, this.lastAccentFirst);
                    else if (first.Weight != second.Weight)
                        differences.NoteAccent(first.Weight < second.Weight, this.lastAccentFirst);
                    var both = a == b;
                    if (both || a == Element.LoneMark)
                        a = first.MoveNext();
                    if (both || b == Element.LoneMark)
                        b = second.MoveNext();
                }
                else
                {
                    var one = a == Element.End ? this.Table.Space : first.Weight;
                    var other = b == Element.End ? this.Table.Space : second.Weight;
                    if ((one & CollationWeights.PrimaryMask) != (other & CollationWeights.PrimaryMask))
                        return one < other ? -1 : 1;
                    differences.Note(one, other, this);
                    if (a != Element.End)
                        a = first.MoveNext();
                    if (b != Element.End)
                        b = second.MoveNext();
                }
            }
            return differences.Outcome is not 0 and var outcome ? outcome : minimal != 0 ? minimal : ahead;
        }

        // Letters, and accents where the name weighs them; the spaces at the end,
        // and all that a comparison looks at last, are left out, which equal
        // texts may differ in or are told apart by later.
        public override int GetHashCode(string obj)
        {
            var weights = this.Table;
            var hash = new WeightHash(weights.Space & this.HashedBits);
            foreach (var c in obj)
            {
                var weight = weights[c];
                if ((weight & CollationWeights.NotPlain) != 0)
                    return this.HashElements(obj);
                hash.Add(weight & this.HashedBits);
            }
            return hash.Result;
        }

        /// <summary>The hash as the elements make it, which <see cref="GetHashCode(string)"/>'s shorter way for plain text answers as.</summary>
        internal int HashElements(string text)
        {
            var hash = new WeightHash(this.Table.Space & this.HashedBits);
            var cursor = new Cursor(text, this, 0);
            while (cursor.MoveNext() is not Element.End and var element)
            {
                if (element == Element.Letter)
                    hash.Add(cursor.Weight & this.HashedBits);
            }
            return hash.Result;
        }

        /// <summary>
        /// In a range a mark by itself is below what else weighs least, a hyphen
        /// or an apostrophe, that is below the space, which as text is nothing, and the space
        /// below the rest; what repeats the letter before it is above every
        /// other bound but outside a range without one (every character of the
        /// basic plane probed 2026-12-31 against SQL Server 2025).
        /// </summary>
        internal override bool IsInClassRange(string element, string low, string high) =>
            this.CompareInClass(element, low) >= 0
                && (high.Length == 0 ? CollationWeights.KindOf(this.Table[element[0]]) != CollationWeights.Kind.Repeats : this.CompareInClass(element, high) <= 0);

        private int CompareInClass(string element, string bound) =>
            this.IsLigature(element)
                ? this.IsLigature(bound) ? element[0].CompareTo(bound[0]) : -this.CompareWithLigature(bound, element[0])
            : this.IsLigature(bound) ? this.CompareWithLigature(element, bound[0])
            : this.RankInClass(element) is var rank && rank.CompareTo(this.RankInClass(bound)) is not 0 and var order ? order
            : rank == 2 ? 0
            : this.Compare(element, bound);

        private bool IsLigature(string text) => text.Length == 1 && CollationWeights.KindOf(this.Table[text[0]]) == CollationWeights.Kind.Expands;

        /// <summary>
        /// Where <paramref name="text"/> stands by a ligature in a range, which
        /// is right behind its first letter written plain and before that
        /// letter with an accent: <c>[a-ß]</c> holds <c>s</c> and not
        /// <c>ś</c>, which <c>[ß-z]</c> does. Two ligatures stand by their
        /// codes (every character of the basic plane probed 2026-12-31 against
        /// SQL Server 2025).
        /// </summary>
        private int CompareWithLigature(string text, char ligature)
        {
            var rank = this.RankInClass(text);
            if (rank < 3)
                return -1;
            var cursor = new Cursor(text, this, 0);
            _ = cursor.MoveNext();
            var first = this.Table[CollationWeights.ExpansionOf(ligature)[0]];
            var order = (cursor.Weight & CollationWeights.PrimaryMask).CompareTo(first & CollationWeights.PrimaryMask);
            return order != 0 ? order : (cursor.Weight & CollationWeights.AccentMask) <= (first & CollationWeights.AccentMask) ? -1 : 1;
        }

        /// <summary>0 for a mark by itself, 1 for what else weighs least, 2 for a space, 3 for the rest.</summary>
        private int RankInClass(string text)
        {
            var cursor = new Cursor(text, this, 0);
            return cursor.MoveNext() switch
            {
                Element.Letter => (cursor.Weight & CollationWeights.PrimaryMask) == (this.Table.Space & CollationWeights.PrimaryMask) ? 2 : 3,
                Element.Minimal => 1,
                _ => 0,
            };
        }

        internal override ulong[] ElementsOf(string text)
        {
            var elements = new List<ulong>(text.Length);
            var cursor = new Cursor(text, this, 0);
            var space = this.Weighed(this.Table.Space);
            var afterLigature = false;
            var kept = 0;
            while (cursor.MoveNext() is not Element.End and var element)
            {
                // An accent behind a ligature is its last letter's here.
                if (element == Element.LoneMark && afterLigature)
                {
                    elements[^1] ^= cursor.Weight & CollationWeights.AccentMask;
                    continue;
                }
                afterLigature = element == Element.Letter && cursor.Ligature != '\0';
                var weight = element == Element.Letter ? this.Weighed(cursor.Weight) : cursor.Weight;
                elements.Add(weight);
                if (weight != space)
                    kept = elements.Count;
            }
            return [.. elements[..kept]];
        }

        /// <summary>What of a letter's weight tells it from another.</summary>
        private ulong Weighed(ulong letter) =>
            letter & this.weighed & (this.accentSensitive || (letter & CollationWeights.KeepsAccent) != 0 ? ulong.MaxValue : ~(CollationWeights.AccentMask | CollationWeights.SmallMask));

        private ulong HashedBits => this.accentSensitive ? CollationWeights.PrimaryMask | CollationWeights.AccentMask : CollationWeights.PrimaryMask;

        private struct WeightHash(ulong space)
        {
            private readonly ulong space = space;

            private ulong hash;

            private int spaces;

            public void Add(ulong weight)
            {
                if (weight == this.space)
                {
                    this.spaces++;
                    return;
                }
                for (; this.spaces > 0; this.spaces--)
                    this.Mix(this.space);
                this.Mix(weight);
            }

            private void Mix(ulong weight)
            {
                this.hash = (this.hash ^ weight) * 0x9E3779B97F4A7C15;
                this.hash ^= this.hash >> 29;
            }

            public readonly int Result => (int)(this.hash ^ (this.hash >> 32));
        }

        /// <summary>
        /// The letters of <paramref name="text"/> as a sort key has them, two
        /// bytes to a unit, but for the spaces at its end, into
        /// <paramref name="units"/>, with two places to a character; says how many
        /// there are.
        /// </summary>
        internal int SortKeyUnits(ReadOnlySpan<char> text, Span<ushort> units)
        {
            var weights = this.Table;
            var space = weights.UnitsOf(weights.Space);
            var cursor = new Cursor(text, this, 0);
            int count = 0, kept = 0;
            while (cursor.MoveNext() is not Element.End and var element)
            {
                if (element != Element.Letter || weights.UnitsOf(cursor.Weight) is not (> 0 and var letter))
                    continue;
                units[count++] = (ushort)(letter >> 16);
                if ((ushort)letter is > 0 and var second)
                    units[count++] = second;
                if (letter != space)
                    kept = count;
            }
            return kept;
        }

        // The weights of the first letters, the padding standing for those past
        // the end.
        internal override long OrderHead(string text)
        {
            const int Weighed = 4, Bits = 15;
            var weights = this.Table;
            var head = 0L;
            for (var i = 0; i < Weighed; i++)
            {
                var weight = weights.Space;
                if (i < text.Length)
                {
                    weight = weights[text[i]];
                    if ((weight & CollationWeights.NotPlain) != 0)
                        return Storage.SqlValue.NoOrderHead;
                }
                var letter = CollationWeights.PrimaryOf(weight);
                if (letter >= 1 << Bits)
                    return Storage.SqlValue.NoOrderHead;
                head = (head << Bits) | letter;
            }
            return head;
        }

        /// <summary>What <see cref="Cursor.MoveNext"/> came to.</summary>
        private enum Element : byte
        {
            End,

            /// <summary>A letter, with its accents.</summary>
            Letter,

            /// <summary>A hyphen or the like.</summary>
            Minimal,

            /// <summary>Accents with no letter to be on.</summary>
            LoneMark,
        }

        /// <summary>Reads a text as the elements it is compared by.</summary>
        private ref struct Cursor(ReadOnlySpan<char> text, WindowsCollation owner, int index)
        {
            private readonly ReadOnlySpan<char> text = text;

            private readonly WindowsCollation owner = owner;

            private readonly CollationWeights weights = owner.Table;

            private int index = index;

            // The letters a ligature has yet to give.
            private string? expansion;

            private int expanded;

            private bool apart;

            // The last letter read, 0 for none, which ー and the like repeat, and
            // whether what weighs least came after it.
            private ulong last;

            private bool afterMinimal;

            // The weight of a Thai vowel whose consonant went out, or of a
            // letter written double.
            private ulong pending;

            private int pendingLength;

            /// <summary>The element's weight: a letter's, or the rank of what it is among its like.</summary>
            internal ulong Weight;

            /// <summary>The characters of the text the element is of.</summary>
            internal int Start, End;

            /// <summary>The character of the text the element began with.</summary>
            internal readonly char Character => this.text[this.Start];

            /// <summary>The character of a ligature the element is a letter of, or NUL.</summary>
            internal char Ligature;

            /// <summary>Whether the letter has accents written behind it.</summary>
            internal bool HasMarks;

            internal Element MoveNext()
            {
                if (this.pending != 0)
                {
                    if (this.pendingLength != 0)
                        (this.Start, this.index) = (this.index, this.index + this.pendingLength);
                    (this.Weight, this.pending, this.pendingLength, this.End) = (this.pending, 0, 0, this.index);
                    return Element.Letter;
                }
                if (this.expansion is not null)
                    return this.Expanded();
                this.Ligature = '\0';
                while (this.index < this.text.Length)
                {
                    this.Start = this.index;
                    var c = this.text[this.index];
                    var weight = this.weights[c];
                    switch (CollationWeights.KindOf(weight))
                    {
                        case CollationWeights.Kind.Letter:
                            this.Weight = this.Letter(this.text, ref this.index, weight, joins: true);
                            this.End = this.index;
                            return Element.Letter;
                        case CollationWeights.Kind.Expands:
                            this.index++;
                            this.End = this.index;
                            (this.expansion, this.expanded, this.Ligature, this.apart) = (CollationWeights.ExpansionOf(c), 0, c, (weight & CollationWeights.KeepsAccent) != 0);
                            return this.Expanded();
                        case CollationWeights.Kind.Repeats:
                            this.index++;
                            this.Weight = this.last = this.WithMarks(this.text, ref this.index, this.Repeated(c, weight));
                            this.End = this.index;
                            this.afterMinimal = false;
                            return Element.Letter;
                        case CollationWeights.Kind.Minimal:
                            this.index++;
                            this.End = this.index;
                            // Its last bit tells the wide of two forms.
                            this.Weight = weight & CollationWeights.AccentMask & ~(this.owner.weighsWidth ? 0 : 1UL << CollationWeights.AccentShift);
                            this.afterMinimal = true;
                            return Element.Minimal;
                        case CollationWeights.Kind.Mark:
                            var marks = this.WithMarks(this.text, ref this.index, CollationWeights.KeepsAccent);
                            if (!this.owner.accentSensitive)
                                continue;
                            // One after a hyphen is below one with nothing before it.
                            this.Weight = (marks & CollationWeights.AccentMask) | (this.afterMinimal ? 0 : 1UL << CollationWeights.PrimaryShift);
                            this.End = this.index;
                            return Element.LoneMark;
                        default:
                            this.index++;
                            continue;
                    }
                }
                return Element.End;
            }

            private Element Expanded()
            {
                var letters = this.expansion.AsSpan();
                this.Weight = this.Letter(letters, ref this.expanded, this.weights[letters[this.expanded]], !this.apart);
                if (this.expanded == letters.Length)
                {
                    this.expansion = null;
                    if (this.weights.MarksReachBack)
                    {
                        this.Weight = this.WithMarks(this.text, ref this.index, this.Weight);
                        this.End = this.index;
                    }
                }
                return Element.Letter;
            }

            // The letter at at, which may be of several characters, and the
            // accents on it, moving past them.
            private ulong Letter(ReadOnlySpan<char> text, ref int at, ulong weight, bool joins)
            {
                var length = 1;
                if (joins && (weight & CollationWeights.Begins) != 0 && this.weights.LetterAt(text, at, digraphsAlone: false, this.owner.DoublesLetters, out var joined, out var times) is > 0 and var several)
                {
                    (weight, length) = (joined, several);
                    if (times == 2)
                        (this.pending, this.pendingLength, length) = (joined, several - 1, 1);
                }
                else if (this.owner.JoinsLeadingVowelAt(text, at))
                {
                    this.pending = (ulong)(this.weights.HighestPrimary + 1 + text[at] - '\u0E40') << CollationWeights.PrimaryShift;
                    weight = this.weights[text[at + 1]];
                    length = 2;
                }
                at += length;
                this.afterMinimal = false;
                var end = at;
                this.last = this.WithMarks(text, ref at, weight);
                this.HasMarks = at != end;
                return this.last;
            }

            // The letter with the accents right behind it added to its own.
            private readonly ulong WithMarks(ReadOnlySpan<char> text, ref int at, ulong letter)
            {
                var accents = 0;
                for (var i = at; i < text.Length; i++)
                {
                    var next = this.weights[text[i]];
                    if ((next & CollationWeights.NotPlain) == 0)
                        break;
                    var kind = CollationWeights.KindOf(next);
                    if (kind == CollationWeights.Kind.Mark)
                    {
                        accents += CollationWeights.AccentOf(next);
                        at = i + 1;
                    }
                    else if (kind != CollationWeights.Kind.Nothing || !this.weights.MarksReachBack)
                    {
                        break;
                    }
                }
                if (accents == 0 || (!this.owner.accentSensitive && (letter & CollationWeights.KeepsAccent) == 0))
                    return letter;
                const int Most = (int)(CollationWeights.AccentMask >> CollationWeights.AccentShift);
                return (letter & ~CollationWeights.AccentMask) | ((ulong)Math.Min(CollationWeights.AccentOf(letter) + accents, Most) << CollationWeights.AccentShift);
            }

            // What a mark for the letter before it weighs: as itself where none
            // is, and else as the letter without its accent, the vowel of it for
            // ー, half a step above it as a kana is large or small; the horizontal bar is one
            // of them to the Japanese names (probed
            // 2026-12-31 against SQL Server 2025).
            private readonly ulong Repeated(char c, ulong own)
            {
                // Behind a hyphen it is below everything.
                if (this.afterMinimal)
                    return own & ~CollationWeights.PrimaryMask;
                if (this.last == 0)
                    return (own & ~(CollationWeights.KeepsAccent | CollationWeights.KanaWidthMask)) | (2UL << CollationWeights.KanaWidthShift);
                var letter = c is 'ー' or 'ｰ' or '―' ? this.weights.VowelOf(this.last) : this.last;
                var kana = this.weights.IsKana(this.last);
                var accent = c switch
                {
                    'ゞ' or 'ヾ' or '〲' => 1UL,
                    '々' or '〻' => 3UL,
                    _ => 0UL,
                };
                return (letter & CollationWeights.PrimaryMask) | (accent << CollationWeights.AccentShift)
                    | (own & (CollationWeights.CaseMask | CollationWeights.WidthMask | CollationWeights.CaseAndWidthMask | CollationWeights.KanaWidthMask))
                    | (this.last & (CollationWeights.SmallMask | CollationWeights.KanaMask | CollationWeights.KeepsAccent))
                    // Which a search doesn't take for the letter itself.
                    | CollationWeights.FormMask
                    | (kana ? 1UL << CollationWeights.SmallShift : 0)
                    | (ulong)CollationWeights.Kind.Letter;
            }
        }

        // Hungarian ssz is szsz, but for the unversioned accent-insensitive names.
        private bool DoublesLetters => this.accentSensitive || this.version >= 100;

        private bool JoinsLeadingVowelAt(ReadOnlySpan<char> s, int i) =>
            this.joinsLeadingVowels && i >= 0 && i + 1 < s.Length && s[i] is >= '\u0E40' and <= '\u0E44' && s[i + 1] is >= '\u0E01' and <= '\u0E2E';

        internal override bool JoinsAt(ReadOnlySpan<char> s, int i) => this.JoinsLeadingVowelAt(s, i) || base.JoinsAt(s, i);

        internal override bool HasDigraphs => this.Table.Digraphs is not null;

        internal override bool HoldsDigraph(ReadOnlySpan<char> s) => this.Table.Digraphs is { } digraphs && s.ContainsAny(digraphs);

        internal override int DigraphAt(ReadOnlySpan<char> s, int i) =>
            this.Table.MayJoin(s[i]) ? this.Table.LetterAt(s, i, digraphsAlone: true, this.DoublesLetters, out _, out var times) is > 0 and var length ? times == 2 ? 1 : length : 0 : 0;

        internal override bool DoublesAt(ReadOnlySpan<char> s, int i) =>
            this.Table.MayJoin(s[i]) && this.Table.LetterAt(s, i, digraphsAlone: true, this.DoublesLetters, out _, out var times) > 0 && times == 2;

        internal override bool IsLetterOfItsOwn(ReadOnlySpan<char> letterAndMark) =>
            this.JoinsAt(letterAndMark, 0) || (this.Table.MayJoin(letterAndMark[0]) && this.Table.LetterAt(letterAndMark, 0, digraphsAlone: false, doubled: false, out _, out _) == 2);

        internal override bool DiffersByCaseOrWidth(char a, char b)
        {
            const ulong Forms = CollationWeights.CaseMask | CollationWeights.WidthMask | CollationWeights.CaseAndWidthMask | CollationWeights.KanaWidthMask | CollationWeights.FormMask;
            var (x, y) = (this.Table[a], this.Table[b]);
            return CollationWeights.KindOf(x) == CollationWeights.Kind.Letter && CollationWeights.KindOf(y) == CollationWeights.Kind.Letter
                && ((x ^ y) & ~Forms & ~CollationWeights.KanaMask & ~(CollationWeights.Begins | CollationWeights.NotPlain | CollationWeights.KeepsAccent)) == 0
                && ((x ^ y) & Forms) != 0;
        }

        // A run matches where its elements equal the subject's at the name's
        // strengths and end on a character's end, so a ligature matches its
        // letters and half of one matches nothing — N'ß' LIKE N'ss' and
        // CHARINDEX(N'ss', N'aßb') find it, N'ß' LIKE N's%' doesn't — and
        // what weighs nothing right after it rides along (probed 2026-10-02
        // against SQL Server 2025), after an anchored run weighing nothing too,
        // so an emoji the unversioned names don't know is LIKE itself.
        internal override int TableMatch(ReadOnlySpan<char> subject, ReadOnlySpan<char> run, bool anchored)
        {
            var target = new Cursor(run, this, 0);
            var have = new Cursor(subject, this, 0);
            var matchedEnd = -1;
            var element = target.MoveNext();
            for (; element != Element.End; element = target.MoveNext())
            {
                if (have.MoveNext() != element || !this.IsSame(element, ref target, ref have))
                    return -1;
                matchedEnd = have.End;
            }
            if (matchedEnd < 0)
            {
                if (!anchored)
                    return 0;
                matchedEnd = 0;
            }
            else if (have.MoveNext() != Element.End && have.Start < matchedEnd)
            {
                return -1;
            }
            while (matchedEnd < subject.Length && this.WeighsNothing(subject[matchedEnd]))
                matchedEnd++;
            return matchedEnd;
        }

        private bool IsSame(Element element, ref Cursor run, ref Cursor text)
        {
            if (element == Element.Minimal)
                return run.Weight == text.Weight || this.IsNarrow(run.Character, text.Character);
            if (element == Element.LoneMark)
                return run.Weight == text.Weight;
            // A search finds some ligatures in no text.
            if (text.Ligature != '\0' && (text.Ligature is 'ゟ' or 'ヿ' || UnseenLigatures(this.family, this.version).Contains(text.Ligature, StringComparison.Ordinal)))
                return false;
            // None is found by a letter with its accent written apart.
            if (text.Ligature != '\0' && run.HasMarks && this.accentSensitive)
                return false;
            if (((run.Weight ^ text.Weight) & (CollationWeights.PrimaryMask | CollationWeights.FormMask)) != 0)
                return false;
            var differences = default(Differences);
            differences.Note(run.Weight, text.Weight, this);
            return differences.Outcome == 0;
        }

        // A search takes a hyphen or apostrophe wide and narrow for one, though
        // from version 100 a comparison tells them apart whatever the name says of
        // width; the small ones only where case doesn't count (probed 2026-12-31
        // against SQL Server 2025).
        private bool IsNarrow(char a, char b)
        {
            return this.version >= 100 && !this.weighsWidth && this.Narrow(a) == this.Narrow(b);
        }

        private char Narrow(char c) => c switch
        {
            '\uFE58' when !this.caseSensitive => '\u2014',
            '\uFE63' when !this.caseSensitive => '-',
            '\uFF0D' => '-',
            '\uFF07' => '\'',
            _ => c,
        };

        private bool WeighsNothing(char c) =>
            CollationWeights.KindOf(this.Table[c]) == CollationWeights.Kind.Nothing;

        // Two characters each a letter by itself match only where they are one.
        internal override bool MayMatchAt(ReadOnlySpan<char> subject, ReadOnlySpan<char> run)
        {
            if (subject.IsEmpty || run.IsEmpty)
                return true;
            var (x, y) = (this.Table[subject[0]], this.Table[run[0]]);
            return ((x | y) & CollationWeights.NotPlain) != 0 || (x & CollationWeights.PrimaryMask) == (y & CollationWeights.PrimaryMask);
        }

        internal override bool BeginsTableMatch(ReadOnlySpan<char> s, int index) =>
            !this.JoinsAt(s, index - 1)
            && CollationWeights.KindOf(this.Table[s[index]]) is not (CollationWeights.Kind.Nothing or CollationWeights.Kind.Mark);

        /// <summary>
        /// The ligatures a version 100 name's searches find in no text, neither by
        /// their letters nor by themselves, though a comparison has them equal: the
        /// ones with a letter the language tailors, <c>ß</c> where it has <c>ş</c>
        /// or <c>š</c> (probed 2026-12-31 against SQL Server 2025 under 141 names).
        /// </summary>
        private static string UnseenLigatures(string family, int version) => version != 100 ? string.Empty : family switch
        {
            "Albanian" => "ßǄǅǆǇǈǉǱǲǳﬆ",
            "Azeri_Cyrillic" or "Azeri_Latin" or "Slovenian" or "Turkish" => "ßﬆ",
            "Bosnian_Latin" or "Croatian" or "Serbian_Cyrillic" or "Serbian_Latin" => "ßǱǲǳﬆ",
            "Czech" => "ÆæßĲĳǇǈǉﬆ",
            "Estonian" => "Ææßﬆ",
            "Finnish_Swedish" => "Ææ",
            "Hungarian" => "ÞþßǄǅǆǇǈǉǊǋǌﬆ",
            "Hungarian_Technical" => "ÆæÞþĲĳŒœǄǅǆǇǈǉǊǋǌǱǲǳﬆ",
            "Icelandic" => "Ĳĳ",
            "Latvian" => "ÆæßĲĳǇǈǉǊǋǌﬆ",
            "Lithuanian" => "ÆæßĲĳﬆ",
            "Maori" or "Mohawk" or "Vietnamese" => "ÆæĲĳŒœǊǋǌ",
            "Mapudungan" => "ÞþǄǅǆǇǈǉǊǋǌǱǲǳ",
            "Modern_Spanish" => "Ǌǋǌ",
            "Polish" => "ÆæßǇǈǉﬆ",
            "Romanian" => "ÆæÞþßĲĳﬆ",
            "Romansh" => "ÆæĲĳŒœ",
            "Sami_Norway" or "Sami_Sweden_Finland" => "ßŒœǊǋǌﬆ",
            "Slovak" => "ÆæßĲĳŒœǇǈǉﬆ",
            "Tamazight" => "ÞþßǄǅǆǱǲǳﬆ",
            "Traditional_Spanish" => "ǇǈǉǊǋǌ",
            "Turkmen" => "ÆæßŒœǊǋǌﬆ",
            "Uighur" => "ßŒœǊǋǌﬆ",
            "Upper_Sorbian" => "ßǄǅǆǱǲǳﬆ",
            "Welsh" => "ÞǄǅǆǇǈǉǊǋǌǱǲǳﬁﬂ",
            _ => string.Empty,
        };
    }
}
