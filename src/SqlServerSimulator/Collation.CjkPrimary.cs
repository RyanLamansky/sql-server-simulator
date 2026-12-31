using System.Collections.Concurrent;
using System.IO.Compression;

namespace SqlServerSimulator;

/// <summary>
/// Real's primary order over the BMP for an East Asian collation family, which
/// <see cref="System.Globalization.CompareInfo"/> doesn't reproduce: SQL
/// Server's Chinese collations rank Latin ahead of Han where ICU's
/// <c>zh-CN</c> ranks it after, read polyphonic ideographs their own way
/// (重 as <i>zhòng</i>, 长 as <i>cháng</i>), and every family interleaves Han
/// with Hangul, kana and the compatibility blocks in an order of its own.
/// </summary>
/// <remarks>
/// <para>Each table is the dense rank of every BMP code unit under the family's
/// <c>_CI_AI</c> name — <c>DENSE_RANK() OVER (ORDER BY NCHAR(n) COLLATE
/// Chinese_PRC_CI_AI)</c> over <c>generate_series(0, 65535)</c>, probed
/// 2026-09-29 against SQL Server 2025 — so case, accent, kana and width fold
/// into one primary, and a code unit ranked with <c>NCHAR(0)</c> weighs
/// nothing.</para>
/// <para>The embedded resource carries one table per family as raw DEFLATE in
/// base64 under a <c>#Family</c> line. Decompressed, it lists every weighted
/// code unit in code-point order as two varints: the gap from the previous one
/// listed, then the change in its <em>run</em> (zig-zag, shifted left once)
/// with a low bit set when it ties the code unit before it in sort order. A
/// run is an ascending stretch of the sort order, so sorting by (run, code
/// unit) recovers it.</para>
/// </remarks>
internal sealed class CjkPrimaryOrder
{
    private static readonly ConcurrentDictionary<string, CjkPrimaryOrder?> cache = new(StringComparer.Ordinal);

    private static Dictionary<string, string>? sources;

    private readonly ushort[] ranks;

    /// <summary>The places between two ranks, for the halves of supplementary characters.</summary>
    private const int RoomForHalves = 11;

    /// <summary>
    /// Where most halves begin to weigh: right below Hangul and the
    /// ideographs, or above everything where those come ahead of the alphabet
    /// (probed 2026-12-31 against SQL Server 2025, eight names).
    /// </summary>
    private readonly int belowIdeographs;

    private CjkPrimaryOrder(ushort[] ranks)
    {
        this.ranks = ranks;
        var lowest = Math.Min(LowestOf(ranks.AsSpan(0x4E00, 0x5200)), LowestOf(ranks.AsSpan(0xAC00, 0x2BA4)));
        this.belowIdeographs = lowest > ranks['z'] ? (lowest - 1) << RoomForHalves : ushort.MaxValue << RoomForHalves;

        static ushort LowestOf(ReadOnlySpan<ushort> ranks)
        {
            var lowest = ushort.MaxValue;
            foreach (var rank in ranks)
            {
                if (rank != 0 && rank < lowest)
                    lowest = rank;
            }
            return lowest;
        }
    }

    /// <summary>
    /// The table for a collation's family (its name prefix) and version (null
    /// for an unversioned name), or <see langword="null"/> when none ships.
    /// </summary>
    internal static CjkPrimaryOrder? For(string prefix, int? version) =>
        cache.GetOrAdd(version is null ? prefix : $"{prefix}_{version}", static key => Load(key))
        ?? cache.GetOrAdd(Family(prefix), static key => Load(key));

    // A family without a table of its own borrows the unversioned one its
    // ideograph order is closest to, which still places the scripts right.
    private static string Family(string prefix) => prefix switch
    {
        "Chinese_Hong_Kong_Stroke" or "Chinese_Taiwan_Bopomofo" or "Chinese_Traditional_Bopomofo" or "Chinese_Traditional_Stroke_Count" or "Chinese_Traditional_Stroke_Order" => "Chinese_Taiwan_Stroke",
        "Chinese_Simplified_Pinyin" or "Chinese_Traditional_Pinyin" => "Chinese_PRC",
        "Chinese_Simplified_Stroke_Order" => "Chinese_PRC_Stroke",
        "Japanese_Bushu_Kakusu" or "Japanese_XJIS" => "Japanese",
        "Korean" => "Korean_Wansung",
        _ => prefix,
    };

    /// <summary>Whether <paramref name="s"/> is letters, digits and spaces alone, which <c>CompareInfo</c> orders as the table does.</summary>
    internal static bool IsPlain(ReadOnlySpan<char> s) => !s.ContainsAnyExcept(plain);

    private static readonly System.Buffers.SearchValues<char> plain = System.Buffers.SearchValues.Create(" 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    /// <summary>
    /// What each character weighs at the primary level beside a name's other
    /// rules, 0 for nothing; a character only a later version than the table's
    /// knows is above the rest, by its code.
    /// </summary>
    private int[] WeightsFor(WeightlessCharacters weightless) => this.weights.GetOrAdd(weightless, static (weightless, self) =>
    {
        var weights = new int[0x10000];
        for (var i = 0; i < weights.Length; i++)
        {
            var c = (char)i;
            if (weightless.IsIgnored(c) || weightless.IsMinimal(c) || weightless.IsMark(c))
                continue;
            weights[i] = char.IsSurrogate(c)
                ? WeightlessCharacters.HalfWeight(c) is < WeightlessCharacters.HalvesAboveIdeographs and var half ? self.belowIdeographs + half : (0x10001 << RoomForHalves) + 0x10000 + WeightlessCharacters.HalfWeight(c)
                : self.ranks[i] is > 0 and var rank ? rank << RoomForHalves : (0x10000 << RoomForHalves) + i;
        }
        return weights;
    }, this);

    private readonly ConcurrentDictionary<WeightlessCharacters, int[]> weights = new();

    /// <summary>
    /// Compares the primary weights of two strings code unit by code unit,
    /// skipping what weighs nothing there and the spaces at their ends;
    /// <c>0</c> when they tie.
    /// </summary>
    internal int ComparePrimary(ReadOnlySpan<char> x, ReadOnlySpan<char> y, WeightlessCharacters weightless)
    {
        var weights = this.WeightsFor(weightless);
        x = WithoutPadding(x, weights);
        y = WithoutPadding(y, weights);
        int i = 0, j = 0;
        while (true)
        {
            int a = 0, b = 0;
            while (a == 0 && i < x.Length)
                a = weights[x[i++]];
            while (b == 0 && j < y.Length)
                b = weights[y[j++]];
            if (a != b)
                return a < b ? -1 : 1;
            if (a == 0)
                return 0;
        }

        static ReadOnlySpan<char> WithoutPadding(ReadOnlySpan<char> s, int[] weights)
        {
            var end = s.Length;
            while (end > 0 && (s[end - 1] == ' ' || weights[s[end - 1]] == 0))
                end--;
            return s[..end];
        }
    }

    private static CjkPrimaryOrder? Load(string key)
    {
        if (sources is null)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            using var stream = typeof(CjkPrimaryOrder).Assembly.GetManifestResourceStream("SqlServerSimulator.Collation.CjkPrimary.txt")
                ?? throw new InvalidOperationException("The CJK primary-order resource is missing.");
            using var reader = new StreamReader(stream);
            string? name = null;
            var body = new System.Text.StringBuilder();
            while (reader.ReadLine() is { } line)
            {
                if (line.StartsWith('#'))
                {
                    if (name is not null)
                        map[name] = body.ToString();
                    name = line[1..];
                    _ = body.Clear();
                }
                else
                {
                    _ = body.Append(line);
                }
            }

            if (name is not null)
                map[name] = body.ToString();
            sources = map;
        }

        if (!sources.TryGetValue(key, out var encoded))
            return null;

        using var inflated = new DeflateStream(new MemoryStream(Convert.FromBase64String(encoded)), CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        inflated.CopyTo(buffer);
        var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);

        var codeUnits = new List<(int Run, int CodeUnit, bool Tie)>();
        var position = 0;
        var codeUnit = -1;
        var run = 0;
        while (position < bytes.Length)
        {
            codeUnit += ReadVarint(bytes, ref position) + 1;
            var packed = ReadVarint(bytes, ref position);
            var zigzag = packed >> 1;
            run += (zigzag & 1) == 0 ? zigzag >> 1 : -((zigzag + 1) >> 1);
            codeUnits.Add((run, codeUnit, (packed & 1) != 0));
        }

        codeUnits.Sort(static (a, b) => a.Run != b.Run ? a.Run.CompareTo(b.Run) : a.CodeUnit.CompareTo(b.CodeUnit));
        var ranks = new ushort[0x10000];
        ushort rank = 0;
        foreach (var (_, unit, tie) in codeUnits)
        {
            if (!tie)
                rank++;
            ranks[unit] = rank;
        }

        return new CjkPrimaryOrder(ranks);
    }

    private static int ReadVarint(ReadOnlySpan<byte> bytes, ref int position)
    {
        var value = 0;
        var shift = 0;
        while (true)
        {
            var b = bytes[position++];
            value |= (b & 0x7F) << shift;
            if (b < 0x80)
                return value;
            shift += 7;
        }
    }
}
