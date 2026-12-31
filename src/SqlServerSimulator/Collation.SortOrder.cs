using System.Numerics;
using System.Text;

namespace SqlServerSimulator;

internal abstract partial class Collation
{
    /// <summary>
    /// The body of a <c>SQL_</c> name's <c>varchar</c> data, the default
    /// collation's among it: a SQL sort order, which weighs each character of its
    /// code page by itself where the name's <c>nvarchar</c> data weighs as a
    /// Windows name's (<see cref="WindowsCollation"/>).
    /// </summary>
    /// <remarks>
    /// <para>Two texts compare by their letters, end to end, and then by what else
    /// the sort order weighs, the accents or, in a case-sensitive one, the case
    /// with them: <c>'AÉ'</c> &lt; <c>'ae'</c>. A hyphen is a character like any
    /// other (<c>'coop'</c> &gt; <c>'co-op'</c>), CHAR(0) the lowest of them, and
    /// <c>æ</c>, <c>œ</c> and <c>ß</c> are two letters where the sort order has
    /// them so, the last of them with an accent of its own: <c>'ss'</c> &lt;
    /// <c>'ß'</c>. The Czech, Slovak, Croatian and Hungarian ones have their
    /// letters of two characters.</para>
    /// <para>The weights are those <c>CHECKSUM</c> folds, which is how
    /// <c>tools/collation-weights</c> reads them, for each of the 73 names that
    /// aren't binary (probed 2026-12-31 against SQL Server 2025, where they put
    /// some 500 strings of random bytes in the order the server has for each
    /// name).</para>
    /// </remarks>
    internal sealed class SortOrderCollation : Collation
    {
        private readonly WindowsCollation unicode;

        // Whether a sort's final tiebreak has capitals first.
        private readonly bool prefersUppercase;

        internal SortOrderCollation(WindowsCollation unicode)
        {
            this.unicode = unicode;
            this.prefersUppercase = unicode.Name.Contains("_Pref_", StringComparison.OrdinalIgnoreCase) && !unicode.CaseSensitive;
        }

        /// <summary>The name's sort order, read when it first compares.</summary>
        private SortOrder Order => field ??= SortOrder.For(this.Name);

        public override string Name => this.unicode.Name;

        public override string Description => this.unicode.Description;

        public override bool CaseSensitive => this.unicode.CaseSensitive;

        internal override bool IgnoresAccents => this.unicode.IgnoresAccents;

        internal override int AnsiCodePage => this.unicode.AnsiCodePage;

        internal override bool IsSupplementaryCharacterAware => this.unicode.IsSupplementaryCharacterAware;

        internal override SurrogateMatching SurrogateMatching => this.unicode.SurrogateMatching;

        internal override WeightlessCharacters? Weightless => this.unicode.Weightless;

        internal override Encoding StorageEncoding => this.unicode.StorageEncoding;

        internal override bool WeightsNul => true;

        internal override bool SortsAsciiPrefixesTogether => this.Order.IsAlphabetical;

        internal override bool SortsPrintableAsciiPrefixesTogether => this.Order.IsAlphabetical;

        // The Pref names' data is equal in both cases and yet ordered, capital
        // first where two texts first differ.
        internal override int PreferenceCompare(string x, string y)
        {
            if (!this.prefersUppercase)
                return 0;
            for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
            {
                if (x[i] == y[i])
                    continue;
                var xUpper = char.IsUpper(x[i]);
                if (xUpper != char.IsUpper(y[i]))
                    return xUpper ? -1 : 1;
            }
            return 0;
        }

        public override int Compare(string? x, string? y) =>
            x is null ? (y is null ? 0 : -1)
            : y is null ? 1
            : this.CompareWeights(x, y);

        public override bool Equals(string? x, string? y) =>
            x is null
                ? y is null
                : y is not null && (string.Equals(x, y, StringComparison.Ordinal) || this.CompareWeights(x, y) == 0);

        private int CompareWeights(string x, string y)
        {
            var order = this.Order;
            var index = 0;
            if (order.Pairs is null)
                index = x.AsSpan().CommonPrefixLength(y);

            // As long as each character of both is a letter by itself.
            var rest = 0;
            var longest = Math.Max(x.Length, y.Length);
            for (; index < longest; index++)
            {
                var a = index < x.Length ? order[x[index]] : order.Space;
                var b = index < y.Length ? order[y[index]] : order.Space;
                if (a == b && a <= SortOrder.WeightMask)
                    continue;
                if ((a | b) > SortOrder.WeightMask)
                    break;
                if ((a & SortOrder.LetterMask) != (b & SortOrder.LetterMask))
                    return (a & SortOrder.LetterMask) < (b & SortOrder.LetterMask) ? -1 : 1;
                if (rest == 0)
                    rest = a < b ? -1 : 1;
            }
            if (index == longest)
                return rest;

            var first = new Cursor(x, order, Math.Min(index, x.Length), joins: true);
            var second = new Cursor(y, order, Math.Min(index, y.Length), joins: true);
            while (true)
            {
                var (hasX, hasY) = (first.MoveNext(), second.MoveNext());
                if (!hasX && !hasY)
                    return rest;
                var a = hasX ? first.Weight : order.Space;
                var b = hasY ? second.Weight : order.Space;
                if ((a & SortOrder.LetterMask) != (b & SortOrder.LetterMask))
                    return (a & SortOrder.LetterMask) < (b & SortOrder.LetterMask) ? -1 : 1;
                if (rest == 0 && a != b)
                    rest = a < b ? -1 : 1;
            }
        }

        public override int GetHashCode(string obj)
        {
            var order = this.Order;
            var cursor = new Cursor(obj, order, 0, joins: true);
            var hash = 0U;
            var spaces = 0;
            while (cursor.MoveNext())
            {
                if (cursor.Weight == order.Space)
                {
                    spaces++;
                    continue;
                }
                for (; spaces > 0; spaces--)
                    hash = (hash ^ order.Space) * 0x9E3779B1;
                hash = (hash ^ cursor.Weight) * 0x9E3779B1;
                hash ^= hash >> 15;
            }
            return (int)hash;
        }

        /// <summary>What <c>CHECKSUM</c> makes of <paramref name="text"/>: each letter's weight onto the last turned left by four.</summary>
        internal uint Checksum(string text)
        {
            var cursor = new Cursor(text.AsSpan().TrimEnd(' '), this.Order, 0, joins: true);
            var hash = 0U;
            while (cursor.MoveNext())
                hash = BitOperations.RotateLeft(hash, 4) ^ cursor.Weight;
            return hash;
        }

        internal override long OrderHead(string text)
        {
            const int Weighed = 7;
            var order = this.Order;
            var head = 0L;
            for (var i = 0; i < Weighed; i++)
            {
                var weight = i < text.Length ? order[text[i]] : order.Space;
                if (weight > SortOrder.WeightMask)
                    return Storage.SqlValue.NoOrderHead;
                head = (head << 8) | (weight & SortOrder.LetterMask);
            }
            return head;
        }

        // Letters of two characters are only of the order (probed 2026-12-31
        // against SQL Server 2025).
        internal override int TableMatch(ReadOnlySpan<char> subject, ReadOnlySpan<char> run, bool anchored)
        {
            var target = new Cursor(run, this.Order, 0, joins: false);
            var have = new Cursor(subject, this.Order, 0, joins: false);
            while (target.MoveNext())
            {
                if (!have.MoveNext() || target.Weight != have.Weight)
                    return -1;
            }
            return have.IsInside ? -1 : have.Index;
        }

        internal override bool MayMatchAt(ReadOnlySpan<char> subject, ReadOnlySpan<char> run) =>
            subject.IsEmpty || run.IsEmpty || (this.Order[subject[0]] | this.Order[run[0]]) > SortOrder.WeightMask || this.Order[subject[0]] == this.Order[run[0]];

        internal override bool DiffersByCaseOrWidth(char a, char b) => this.unicode.DiffersByCaseOrWidth(a, b);

        /// <summary>A sort order: what each character of its code page weighs, the letter in the low byte and the rest in the next.</summary>
        internal sealed class SortOrder
        {
            internal const uint LetterMask = 0xFF, WeightMask = 0xFFFF;

            // Set of a character that is two letters, and of one that may begin a
            // letter of two characters; a character the code page doesn't have is
            // in no such data, and above every other.
            private const uint IsLigature = 0x1_0000, Begins = 0x2_0000, Unknown = 0x4_00FF;

            private readonly uint[] weights;

            private readonly Dictionary<char, (uint First, uint Second)> ligatures = [];

            /// <summary>The letters of two characters and what each weighs, null where the sort order has none.</summary>
            internal readonly (string Letters, uint Weight)[]? Pairs;

            internal readonly uint Space;

            /// <summary>Whether each ASCII letter and digit comes after the one before it in the alphabet, and no two make a letter.</summary>
            internal readonly bool IsAlphabetical;

            private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SortOrder> cache = new(StringComparer.OrdinalIgnoreCase);

            internal static SortOrder For(string name) => cache.GetOrAdd(name, static name => new(name));

            private SortOrder(string name)
            {
                var reader = CollationWeights.OpenSortOrder(name);
                var encoding = Get(name).StorageEncoding;
                var characters = new char[256];
                Span<byte> one = stackalloc byte[1];
                for (var b = 0; b < characters.Length; b++)
                {
                    one[0] = (byte)b;
                    characters[b] = encoding.GetString(one)[0];
                }
                this.weights = new uint[characters.Max() + 1];
                Array.Fill(this.weights, Unknown);
                foreach (var c in characters)
                    this.weights[c] = (uint)reader.Next();
                for (var count = reader.Next(); count > 0; count--)
                {
                    var c = characters[reader.Next()];
                    this.ligatures[c] = ((uint)reader.Next(), (uint)reader.Next());
                    this.weights[c] = IsLigature;
                }
                this.Space = this.weights[' '];
                this.IsAlphabetical = true;
                for (var c = '0'; c <= 'z'; c++)
                    this.IsAlphabetical &= !char.IsAsciiLetterOrDigit(c) || (this.weights[c] & LetterMask) > (this.weights[c - 1] & LetterMask);
                var pairs = reader.Next();
                if (pairs == 0)
                    return;
                this.IsAlphabetical = false;
                this.Pairs = new (string, uint)[pairs];
                for (var i = 0; i < pairs; i++)
                {
                    this.Pairs[i] = (reader.NextText(), (uint)reader.Next());
                    this.weights[this.Pairs[i].Letters[0]] |= Begins;
                }
            }

            /// <summary>What <paramref name="c"/> weighs, above <see cref="WeightMask"/> where it is more or less than a letter.</summary>
            internal uint this[char c] => c < this.weights.Length ? this.weights[c] : Unknown;

            internal (uint First, uint Second) LigatureAt(char c) => this.ligatures[c];

            internal static bool IsTwoLetters(uint weight) => (weight & IsLigature) != 0;
        }

        private ref struct Cursor(ReadOnlySpan<char> text, SortOrder order, int index, bool joins)
        {
            private readonly ReadOnlySpan<char> text = text;

            private readonly SortOrder order = order;

            private readonly bool joins = joins && order.Pairs is not null;

            private uint second;

            /// <summary>Where the text goes on past the character the last letter was of.</summary>
            internal int Index = index;

            /// <summary>Whether that character has another letter to give.</summary>
            internal bool IsInside;

            internal uint Weight;

            internal bool MoveNext()
            {
                if (this.IsInside)
                {
                    this.Weight = this.second;
                    this.IsInside = false;
                    return true;
                }
                if (this.Index == this.text.Length)
                    return false;
                var c = this.text[this.Index++];
                this.Weight = this.order[c];
                if (this.Weight <= SortOrder.WeightMask)
                    return true;
                if (SortOrder.IsTwoLetters(this.Weight))
                {
                    (this.Weight, this.second) = this.order.LigatureAt(c);
                    this.IsInside = true;
                    return true;
                }
                if (this.joins && this.Index < this.text.Length)
                {
                    foreach (var (letters, weight) in this.order.Pairs!)
                    {
                        if (letters[0] == c && letters[1] == this.text[this.Index])
                        {
                            this.Index++;
                            this.Weight = weight;
                            return true;
                        }
                    }
                }
                this.Weight &= SortOrder.WeightMask;
                return true;
            }
        }
    }
}
