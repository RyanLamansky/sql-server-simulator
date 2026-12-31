using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.IO.Compression;

namespace SqlServerSimulator;

/// <summary>
/// What every character of the BMP weighs under the names of one collation
/// family and version, read off SQL Server 2025 (swept 2026-12-31 under all
/// 141 case-insensitive names; <c>docs/collations.md</c> has how). A family is
/// the table of its version with the letters its language places elsewhere,
/// which is all that tells French from Swedish.
/// </summary>
/// <remarks>
/// <para>The embedded resource has a section per table, a <c>#name</c> line and
/// raw DEFLATE in base64: the versions' own, <c>#=80</c> for the unversioned
/// names, then each family's changes to it, and the letters each ligature and
/// the like expands to. <c>tools/collation-weights</c> generates it.</para>
/// <para>An East Asian family without a section of its version takes the
/// unversioned one's or its nearest neighbor's order of ideographs, over its
/// version's table (<see cref="Neighbor"/>).</para>
/// </remarks>
internal sealed class CollationWeights
{
    /// <summary>What a character is to a comparison.</summary>
    internal enum Kind : byte
    {
        /// <summary>Weighs nothing at all.</summary>
        Nothing,

        /// <summary>A letter, which everything with a weight of its own is, a digit or a dollar sign.</summary>
        Letter,

        /// <summary>An accent on the letter before it.</summary>
        Mark,

        /// <summary>Weighs only where all else ties: hyphen, apostrophe, the controls.</summary>
        Minimal,

        /// <summary>Weighs as several letters (<see cref="ExpansionOf"/>).</summary>
        Expands,

        /// <summary>Weighs as the letter before it, or its vowel: <c>ー</c>, <c>ゝ</c>, <c>々</c>.</summary>
        Repeats,
    }

    // A weight's levels, the most significant first: the letter; its accent;
    // its case as a _CS name weighs it, a _WS name (with width), and one that is
    // both; small or large kana; hiragana or katakana; its width.
    internal const int PrimaryShift = 44, AccentShift = 34, CaseShift = 30, WidthShift = 26, CaseAndWidthShift = 22, SmallShift = 18, KanaShift = 16, KanaWidthShift = 14, FormShift = 8;

    internal const ulong AccentMask = 0x3FFUL << AccentShift, CaseMask = 0xFUL << CaseShift, WidthMask = 0xFUL << WidthShift, CaseAndWidthMask = 0xFUL << CaseAndWidthShift,
        SmallMask = 0xFUL << SmallShift, KanaMask = 3UL << KanaShift, KanaWidthMask = 3UL << KanaWidthShift, FormMask = 7UL << FormShift, PrimaryMask = ulong.MaxValue << PrimaryShift;

    // The form isn't a level: what a search alone tells a character by from
    // version 100, a superscript or a circled digit from the plain one.

    /// <summary>The bits of a weight that aren't its levels: its <see cref="Kind"/>, and the flags below.</summary>
    private const ulong KindMask = 7;

    /// <summary>
    /// A letter whose accent an accent-insensitive name weighs all the same, as
    /// version 100 has every one but the European alphabets'; and of a ligature,
    /// that its letters are never one the language writes with several, <c>ǳ</c>
    /// two letters in Hungarian where <c>dz</c> is one.
    /// </summary>
    internal const ulong KeepsAccent = 8;

    /// <summary>A letter that may begin one of several characters.</summary>
    internal const ulong Begins = 16;

    /// <summary>What any character but one that is a letter by itself has set.</summary>
    internal const ulong NotPlain = 32;

    private const string ResourceName = "SqlServerSimulator.Collation.Weights.txt";

    private static readonly ConcurrentDictionary<(string Family, int Version), CollationWeights> cache = new();

    private static readonly Lazy<FrozenDictionary<string, string>> sections = new(ReadSections);

    private static readonly Lazy<FrozenDictionary<char, string>> expansions = new(ReadExpansions);

    private static readonly Lazy<ulong[]> forms = new(ReadForms);

    private readonly ulong[][] pages;

    private readonly Dictionary<char, (string Letters, ulong Weight)[]> joined;

    private readonly Dictionary<uint, ulong> vowels = [];

    // What each letter is in a sort key, by its primary weight: one or two units
    // of two bytes, the first in the high half.
    private readonly uint[] units;

    /// <summary>The version of the collation: 80 for an unversioned name, 90, 100 or 140.</summary>
    internal readonly int Version;

    /// <summary>The weight of a space, which pads the shorter of two texts.</summary>
    internal readonly ulong Space;

    /// <summary>The highest primary weight of any letter.</summary>
    internal readonly uint HighestPrimary;

    /// <summary>
    /// Whether <c>ssz</c> is <c>szsz</c>, as Hungarian writes a letter of its
    /// several characters twice (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    private readonly bool doublesFirst;

    /// <summary>Whether this is the unversioned table as it is, no language's own.</summary>
    internal readonly bool IsUntailored;

    private CollationWeights(string family, int version)
    {
        this.Version = version;
        this.doublesFirst = family is "Hungarian";
        var table = Table.OfVersion(version);
        var pairs = new List<(string Letters, int Code)>();
        this.IsUntailored = version == 80 && !sections.Value.ContainsKey(family);
        if (sections.Value.TryGetValue(version == 80 ? family : $"{family}_{version}", out var own))
            table.Apply(own, null, pairs);
        else if (Neighbor(family) is { } neighbor)
            table.Apply(sections.Value[neighbor], neighbor.EndsWith("_100", StringComparison.Ordinal) ? Table.OfVersion(100) : Table.OfVersion(80), pairs, korean: neighbor == "Korean_Wansung");

        this.pages = table.Weigh(out var byCode, out this.units);
        this.HighestPrimary = (uint)this.units.Length - 1;
        this.joined = [];
        foreach (var group in pairs.GroupBy(static pair => pair.Letters[0]))
        {
            this.joined[group.Key] = [.. group.OrderByDescending(static pair => pair.Letters.Length).Select(pair => (pair.Letters, byCode(pair.Code)))];
            ref var first = ref this.pages[group.Key >> 8][group.Key & 0xFF];
            first |= Begins | NotPlain;
        }
        string[] digraphs = [.. pairs.Select(static pair => pair.Letters).Where(IsDigraph)];
        this.Digraphs = digraphs.Length == 0 ? null : SearchValues.Create(digraphs, StringComparison.Ordinal);
        if (family == "Thai")
        {
            for (var vowel = '\u0E40'; vowel <= '\u0E44'; vowel++)
                this.pages[vowel >> 8][vowel & 0xFF] |= NotPlain;
        }
        this.Space = this[' '];
        foreach (var row in (string[])["あかさたなはまやらわ", "いきしちにひみりゐ", "うくすつぬふむゆる", "えけせてねへめれゑ", "おこそとのほもよろを", "ん"])
        {
            foreach (var kana in row)
                this.vowels[PrimaryOf(this[kana])] = this[row[0]];
        }
    }

    /// <summary>The table of a collation's family, its name's prefix without <c>SQL_</c>'s own (<see cref="FamilyOf"/>), and version.</summary>
    internal static CollationWeights For(string family, int version) =>
        cache.GetOrAdd((family, version), static key => new(key.Family, key.Version));

    /// <summary>
    /// The Windows family a name's Unicode data is ordered as: its own prefix,
    /// or the one a <c>SQL_</c> name shares it with (probed 2026-12-31 against
    /// SQL Server 2025 by the ranks of 1,300 characters).
    /// </summary>
    internal static string FamilyOf(string prefix, int? codePage) => prefix switch
    {
        "SQL_Croatian" => "Croatian",
        "SQL_Czech" => "Czech",
        "SQL_Danish_Pref" or "SQL_EBCDIC277" or "SQL_EBCDIC277_2" => "Danish_Norwegian",
        "SQL_EBCDIC1141" or "SQL_EBCDIC273" => "German_PhoneBook",
        "SQL_EBCDIC278" or "SQL_Scandinavian" or "SQL_Scandinavian_Pref" or "SQL_SwedishPhone_Pref" or "SQL_SwedishStd_Pref" => "Finnish_Swedish",
        "SQL_EBCDIC284" => "Modern_Spanish",
        "SQL_EBCDIC297" => "French",
        "SQL_Estonian" => "Estonian",
        "SQL_Hungarian" => "Hungarian",
        "SQL_Icelandic_Pref" => "Icelandic",
        "SQL_Latvian" => "Latvian",
        "SQL_Lithuanian" => "Lithuanian",
        "SQL_Polish" => "Polish",
        "SQL_Romanian" => "Romanian",
        "SQL_Slovak" => "Slovak",
        "SQL_Slovenian" => "Slovenian",
        "SQL_Ukrainian" => "Ukrainian",
        "SQL_Latin1_General" when codePage == 1254 => "Turkish",
        _ => prefix,
    };

    private static string? Neighbor(string family) => family switch
    {
        "Chinese_Hong_Kong_Stroke" or "Chinese_Taiwan_Bopomofo" or "Chinese_Traditional_Bopomofo" => "Chinese_Taiwan_Stroke",
        "Chinese_PRC" or "Chinese_PRC_Stroke" or "Chinese_Taiwan_Stroke" or "Japanese" or "Japanese_Unicode" or "Korean_Wansung" => family,
        "Chinese_Simplified_Pinyin" or "Chinese_Traditional_Pinyin" => "Chinese_PRC",
        "Chinese_Simplified_Stroke_Order" => "Chinese_PRC_Stroke",
        "Chinese_Traditional_Stroke_Count" or "Chinese_Traditional_Stroke_Order" => "Chinese_Traditional_Stroke_Count_100",
        "Japanese_Bushu_Kakusu" => "Japanese_Bushu_Kakusu_100",
        "Japanese_XJIS" => "Japanese",
        "Korean" => "Korean_Wansung",
        _ => null,
    };

    /// <summary>What <paramref name="c"/> weighs: its levels, and its <see cref="Kind"/> and flags below them.</summary>
    internal ulong this[char c] => this.pages[c >> 8][c & 0xFF];

    internal static Kind KindOf(ulong weight) => (Kind)(weight & KindMask);

    internal static uint PrimaryOf(ulong weight) => (uint)(weight >> PrimaryShift);

    internal static int AccentOf(ulong weight) => (int)((weight & AccentMask) >> AccentShift);

    /// <summary>Whether marks reach the letter before them over what weighs nothing and out of an expansion's last one, as they do from version 100.</summary>
    internal bool MarksReachBack => this.Version >= 100;

    /// <summary>The letters <paramref name="c"/>, of <see cref="Kind.Expands"/>, weighs as.</summary>
    internal static string ExpansionOf(char c) => expansions.Value[c];

    /// <summary>The weight of the vowel <c>ー</c> prolongs after a letter, the letter itself where it isn't kana.</summary>
    internal ulong VowelOf(ulong letter) => this.vowels.GetValueOrDefault(PrimaryOf(letter), letter);

    /// <summary>The one or two units of two bytes a letter has in a sort key, the first in the high half, 0 where it has none.</summary>
    internal uint UnitsOf(ulong letter) => PrimaryOf(letter) is var primary && primary < this.units.Length ? this.units[primary] : 0;

    /// <summary>Whether <paramref name="letter"/> is kana.</summary>
    internal bool IsKana(ulong letter) => this.vowels.ContainsKey(PrimaryOf(letter));

    /// <summary>The letters of several characters without a mark among them, Czech <c>ch</c>; null where the family has none.</summary>
    internal readonly SearchValues<string>? Digraphs;

    private static bool IsDigraph(string letters) => letters[1] < '\u0300';

    /// <summary>
    /// The letter of several characters <paramref name="s"/>[<paramref name="i"/>]
    /// begins, how many it has, 0 for none, and how often it counts, twice in
    /// Hungarian <c>ssz</c> where <paramref name="doubled"/> says so.
    /// </summary>
    internal int LetterAt(ReadOnlySpan<char> s, int i, bool digraphsAlone, bool doubled, out ulong weight, out int times)
    {
        times = 1;
        weight = 0;
        var length = this.JoinedAt(s, i, digraphsAlone, ref weight);
        if (length == 0 && doubled && this.doublesFirst && i + 2 < s.Length && (s[i] | 0x20) == (s[i + 1] | 0x20) && this.JoinedAt(s, i + 1, digraphsAlone, ref weight) is > 0 and var single)
        {
            times = 2;
            return single + 1;
        }
        return length;
    }

    private int JoinedAt(ReadOnlySpan<char> s, int i, bool digraphsAlone, ref ulong weight)
    {
        if (this.joined.TryGetValue(s[i], out var letters))
        {
            var rest = s[i..];
            foreach (var (text, itsWeight) in letters)
            {
                if (rest.StartsWith(text, StringComparison.Ordinal) && (!digraphsAlone || IsDigraph(text)))
                {
                    weight = itsWeight;
                    return text.Length;
                }
            }
        }
        return 0;
    }

    /// <summary>Whether a letter of several characters may begin with <paramref name="c"/>.</summary>
    internal bool MayJoin(char c) => (this[c] & Begins) != 0;

    private static FrozenDictionary<string, string> ReadSections()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        using var stream = typeof(CollationWeights).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The collation weights resource is missing.");
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd().AsSpan();
        while (!text.IsEmpty)
        {
            var next = text[1..].IndexOf('#') + 1;
            var section = next == 0 ? text : text[..next];
            var name = section.IndexOf('\n');
            map[section[1..name].ToString()] = section[(name + 1)..].ToString();
            text = text[section.Length..];
        }
        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Opens the section of a <c>SQL_</c> name's sort order, for <see cref="Collation.SortOrderCollation"/>.</summary>
    internal static Reader OpenSortOrder(string name) => Open(sections.Value[name]);

    private static Reader Open(string base64)
    {
        // Convert.FromBase64String passes over the line ends.
        using var inflated = new DeflateStream(new MemoryStream(Convert.FromBase64String(base64)), CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        inflated.CopyTo(buffer);
        return new(buffer.ToArray());
    }

    private static FrozenDictionary<char, string> ReadExpansions()
    {
        var reader = Open(sections.Value["=expansions"]);
        var map = new Dictionary<char, string>();
        for (var count = reader.Next(); count > 0; count--)
        {
            var c = (char)reader.Next();
            map[c] = reader.NextText();
        }
        return map.ToFrozenDictionary();
    }

    // The levels below the accent, as the sections number them.
    private static ulong[] ReadForms()
    {
        var reader = Open(sections.Value["=forms"]);
        var all = new ulong[reader.Next()];
        for (var i = 0; i < all.Length; i++)
        {
            // Small kana leave a place above each for the mark repeating it.
            all[i] = ((ulong)reader.Next() << (SmallShift + 1)) | ((ulong)reader.Next() << CaseShift) | ((ulong)reader.Next() << WidthShift)
                | ((ulong)reader.Next() << CaseAndWidthShift) | ((ulong)reader.Next() << KanaShift) | ((ulong)reader.Next() << KanaWidthShift) | ((ulong)reader.Next() << FormShift);
        }
        return all;
    }

    /// <summary>Reads the numbers a section is made of.</summary>
    internal struct Reader(byte[] bytes)
    {
        private readonly byte[] bytes = bytes;

        private int position;

        public int Next()
        {
            var value = 0;
            for (var shift = 0; ; shift += 7)
            {
                var b = this.bytes[this.position++];
                value |= (b & 0x7F) << shift;
                if (b < 0x80)
                    return value;
            }
        }

        public int NextSigned()
        {
            var value = this.Next();
            return (value & 1) == 0 ? value >> 1 : -((value + 1) >> 1);
        }

        /// <summary>A letter's units, written as they differ from the last's.</summary>
        public uint NextUnits(uint last)
        {
            var first = this.NextSigned();
            var second = this.NextSigned() + (first == 0 ? (ushort)last : 0);
            return (uint)(((last >> 16) + first) << 16) | (uint)second;
        }

        public string NextText()
        {
            var letters = new char[this.Next()];
            for (var i = 0; i < letters.Length; i++)
                letters[i] = (char)this.Next();
            return new(letters);
        }
    }

    /// <summary>A table being put together: each character's letter by its place in the version's order, and what it is there.</summary>
    private sealed class Table
    {
        // The kinds as the sections number them.
        private static readonly Kind[] kinds = [Kind.Letter, Kind.Minimal, Kind.Mark, Kind.Expands, Kind.Repeats, Kind.Nothing];

        // A letter's place: that of the version's letter it is or follows, and
        // how many of the family's own lie between.
        private readonly long[] places;

        private readonly ulong[] low;

        // The units of each letter in a sort key, by its place.
        private readonly Dictionary<long, uint> units = [];

        // The digraphs of the family, whose codes are past the BMP.
        private readonly Dictionary<int, (long Place, ulong Low)> others = [];

        private readonly bool isUnversioned;

        private Table(long[] places, ulong[] low, bool isUnversioned) => (this.places, this.low, this.isUnversioned) = (places, low, isUnversioned);

        public static Table OfVersion(int version)
        {
            var table = new Table(new long[0x10000], new ulong[0x10000], version == 80);
            var reader = Open(sections.Value[version == 80 ? "=80" : version == 90 ? "=90" : "=100"]);
            var c = -1;
            var form = 0;
            var place = 0;
            for (var count = reader.Next(); count > 0; count--)
            {
                c += reader.Next() + 1;
                var head = reader.Next();
                var kind = kinds[head & 7];
                var accent = 0;
                if (kind is Kind.Letter or Kind.Repeats)
                {
                    place += reader.NextSigned() + 1;
                    accent = reader.Next();
                    if ((head & 16) == 0)
                        form = reader.Next();
                }
                else if (kind is Kind.Mark or Kind.Minimal)
                {
                    accent = reader.Next();
                }
                table.Set(c, kind, (head & 8) != 0, (long)place << 16, accent, form);
            }
            var units = 0u;
            var letters = reader.Next();
            for (var letter = 1; letter <= letters; letter++)
                table.units[(long)letter << 16] = units = reader.NextUnits(units);
            if (version == 140)
                table.Apply(sections.Value["=140"], null, []);
            return table;
        }

        private void Set(int c, Kind kind, bool keepsAccent, long place, int accent, int form)
        {
            var low = (ulong)kind | (keepsAccent ? KeepsAccent : 0) | (kind == Kind.Letter ? 0 : NotPlain) | ((ulong)accent << AccentShift);
            if (kind is Kind.Letter or Kind.Repeats)
                low |= forms.Value[form];
            else
                place = 0;
            if (c > char.MaxValue)
                this.others[c] = (place, low);
            else
                (this.places[c], this.low[c]) = (place, low);
        }

        /// <summary>
        /// Makes a section's changes, which name letters by their place in the
        /// version it was read under; <paramref name="written"/> is that
        /// version's table where it isn't this one's.
        /// </summary>
        public void Apply(string section, Table? written, List<(string Letters, int Code)> pairs, bool korean = false)
        {
            var reader = Open(section);
            var here = written is null ? null : this.PlacesHere(written);
            int c = 0, anchor = 0, after = 0;
            var units = 0u;
            for (var count = reader.Next(); count > 0; count--)
            {
                c += reader.NextSigned();
                var head = reader.Next();
                var kind = kinds[head & 7];
                int accent = 0, form = 0;
                var isNew = false;
                if (kind is Kind.Letter or Kind.Repeats)
                {
                    var (from, last) = (anchor, after);
                    anchor += reader.NextSigned();
                    after = reader.NextSigned() + (anchor == from ? after : 0);
                    accent = Math.Max(0, reader.NextSigned());
                    form = reader.Next();
                    // The first character of a letter of the family's own.
                    isNew = after > 0 && (anchor != from || after != last);
                    if (isNew)
                        units = reader.NextUnits(units);
                }
                else if (kind is Kind.Mark or Kind.Minimal)
                {
                    accent = reader.Next();
                }
                var place = here is null ? (long)anchor << 16 : here[anchor];
                if (here is not null && written!.isUnversioned && !korean)
                {
                    // From version 90 Hangul is where the version has it, and the
                    // ideographs an unversioned name has right after kana are
                    // after it (probed 2026-12-31 against SQL Server 2025).
                    if (c is >= '\uAC00' and <= '\uD7A3')
                        continue;
                    if (c >= '\u2E80' && place >= this.places['ん'] && place < this.places['\uAC00'])
                        place = this.places['\uD7A3'];
                }
                if (isNew)
                    this.units[place + after] = units;
                this.Set(c, kind, (head & 8) != 0, place + after, accent, form);
            }
            // The letters of the version that are other units in this family's sort
            // keys, Korean having those of most scripts elsewhere.
            anchor = 0;
            units = 0;
            for (var count = reader.Next(); count > 0; count--)
            {
                anchor += reader.Next();
                units = reader.NextUnits(units);
                this.units[here is null ? (long)anchor << 16 : here[anchor]] = units;
            }
            for (var count = reader.Next(); count > 0; count--)
            {
                var letters = reader.NextText();
                pairs.Add((letters, reader.Next()));
            }
        }

        // Where each of another version's letters is here, by a character that
        // is one: the place of the nearest before it for one this version has no
        // character of.
        private long[] PlacesHere(Table written)
        {
            var here = new long[1 + (written.places.Max() >> 16)];
            for (int c = char.MaxValue; c >= 0; c--)
                Note(c);
            // The ideographs before their annotation marks and circled forms.
            for (var c = 0x9FFF; c >= 0x4E00; c--)
                Note(c);
            for (var i = 1; i < here.Length; i++)
            {
                if (here[i] == 0)
                    here[i] = here[i - 1];
            }
            return here;

            void Note(int c)
            {
                if (written.places[c] != 0 && this.places[c] != 0)
                    here[written.places[c] >> 16] = this.places[c];
            }
        }

        /// <summary>The weights by character, their letters numbered in order; <paramref name="byCode"/> has those of the digraphs as well, and <paramref name="unitsByLetter"/> each letter's units.</summary>
        public ulong[][] Weigh(out Func<int, ulong> byCode, out uint[] unitsByLetter)
        {
            var order = new List<long>(this.places.Length + this.others.Count);
            foreach (var place in this.places)
            {
                if (place != 0)
                    order.Add(place);
            }
            foreach (var (_, (place, _)) in this.others)
                order.Add(place);
            order.Sort();
            var ranks = new Dictionary<long, ulong>(order.Count);
            foreach (var place in order)
                _ = ranks.TryAdd(place, (ulong)ranks.Count + 1);
            unitsByLetter = new uint[ranks.Count + 1];
            foreach (var (place, rank) in ranks)
                unitsByLetter[rank] = this.units.GetValueOrDefault(place);

            var pages = new ulong[256][];
            for (var page = 0; page < pages.Length; page++)
            {
                pages[page] = new ulong[256];
                for (var i = 0; i < 256; i++)
                    pages[page][i] = WeightOf(this.places[(page << 8) | i], this.low[(page << 8) | i]);
            }
            byCode = code => code > char.MaxValue ? WeightOf(this.others[code].Place, this.others[code].Low) : pages[code >> 8][code & 0xFF] & ~(Begins | NotPlain);
            return pages;

            // What no version knows weighs nothing.
            ulong WeightOf(long place, ulong low) => low == 0 ? NotPlain : (place == 0 ? 0 : ranks[place] << PrimaryShift) | low;
        }
    }
}
