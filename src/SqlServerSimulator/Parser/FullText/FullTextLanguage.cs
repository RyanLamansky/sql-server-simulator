using System.Collections.Frozen;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.FullText;

/// <summary>
/// One full-text language as the query pipeline uses it: which words its
/// system stoplist ignores, and whether its inflectional forms are modeled.
/// Every language breaks words with the English (LCID 1033) rules, which the
/// neutral (0) and British English (2057) breakers match term for term on
/// real; the other languages' breakers differ in details — their date, time and
/// number companions — that <c>docs/full-text.md</c> records.
/// </summary>
internal sealed class FullTextLanguage
{
    public readonly int Lcid;

    /// <summary>
    /// True for the languages whose inflectional forms the simulator models:
    /// English and the two that share its breaker and stemmer on real, neutral
    /// and British English. Real's other languages carry their own
    /// morphologies (German <c>Haus</c> reaches <c>Häuser</c>, Spanish
    /// <c>hablar</c> some 270 conjugated and enclitic forms), which aren't
    /// built, so their inflectional searches match the written form only.
    /// </summary>
    public bool EnglishMorphology => this.Lcid is 0 or 1033 or 2057;

    /// <summary>What the system stoplist drops of this language, folded to lower case.</summary>
    public readonly FullTextNoiseWords SystemNoise;

    private FullTextLanguage(int lcid, FrozenSet<string> stopwords)
    {
        this.Lcid = lcid;
        this.SystemNoise = new(stopwords);
    }

    /// <summary>
    /// The system stoplist rows, verbatim from real's
    /// <c>sys.fulltext_system_stopwords</c> (probed 2026-09-29 against SQL
    /// Server 2025): 15,829 words across the 46 languages that have any, kept
    /// in the embedded <c>SystemStopwords.tsv</c> as <c>lcid</c>, tab, word.
    /// </summary>
    public static readonly (int Lcid, string Stopword)[] SystemStopwords = LoadSystemStopwords();

    private static readonly FrozenDictionary<int, FullTextLanguage> ByLcid = BuildLanguages();

    /// <summary>English, the language every unknown LCID falls back to.</summary>
    public static readonly FullTextLanguage English = ByLcid[1033];

    /// <summary>The language for <paramref name="lcid"/>, English when real ships no such language.</summary>
    public static FullTextLanguage For(int lcid) => ByLcid.TryGetValue(lcid, out var language) ? language : English;

    /// <summary>True when <paramref name="lcid"/> is one of the languages <c>sys.fulltext_languages</c> lists.</summary>
    public static bool IsKnown(int lcid) => ByLcid.ContainsKey(lcid);

    /// <summary>
    /// Resolves a <c>LANGUAGE</c> argument: an LCID (an integer, or a binary
    /// such as <c>0x407</c>), or a name <c>sys.fulltext_languages</c> lists
    /// (<c>'German'</c>, <c>'Neutral'</c>, <c>'British English'</c>) — not a
    /// <c>sys.syslanguages</c> name such as <c>'Deutsch'</c> or
    /// <c>'us_english'</c>, despite the wording of the Msg 7678 those raise
    /// (probed 2026-10-05 against SQL Server 2025). An LCID real ships no
    /// full-text language for is Msg 7696, and so is NULL.
    /// </summary>
    public static FullTextLanguage Resolve(SqlValue value) =>
        value.IsNull ? throw SimulatedSqlException.FullTextInvalidLocale(15)
        : SqlType.IsStringCategory(value.Type)
            ? For(ResolveName(value.AsString))
            : IsKnown(value.CoerceTo(SqlType.Int32).AsInt32) ? For(value.CoerceTo(SqlType.Int32).AsInt32)
            : throw SimulatedSqlException.FullTextInvalidLocale();

    /// <summary>
    /// <see cref="Resolve"/> as a search runs: of a variable, or for
    /// <c>sys.dm_fts_parser</c>. What it refuses ends the transaction then,
    /// where a language <paramref name="written"/> in the text, settled as the
    /// batch compiles or a view's or function's body is read, leaves it
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    public static FullTextLanguage ResolveRunning(SqlValue value, bool written = false)
    {
        try
        {
            return Resolve(value);
        }
        catch (SimulatedSqlException refusal) when (!written)
        {
            refusal.AbortsAsUnderXactAbort = true;
            throw;
        }
    }

    /// <summary>The LCID a language name or alias names; see <see cref="Resolve"/>.</summary>
    public static int ResolveName(string name)
    {
        return int.TryParse(name.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var lcid)
            ? IsKnown(lcid) ? lcid : throw SimulatedSqlException.FullTextInvalidLocale()
            : NamedLcid(name);
    }

    /// <summary>The LCID of the language named <paramref name="name"/>, where a number in quotes names none: a stoplist's <c>LANGUAGE</c>.</summary>
    public static int NamedLcid(string name)
    {
        var trimmed = name.Trim();
        foreach (var (known, knownName, _, _) in BuiltInResources.FullTextLanguages)
        {
            if (string.Equals(knownName, trimmed, StringComparison.OrdinalIgnoreCase))
                return known;
        }
        throw SimulatedSqlException.FullTextLanguageAliasUnknown(trimmed);
    }

    private static (int Lcid, string Stopword)[] LoadSystemStopwords()
    {
        using var stream = typeof(FullTextLanguage).Assembly.GetManifestResourceStream("SqlServerSimulator.FullText.SystemStopwords.tsv")
            ?? throw new InvalidOperationException("The full-text stopword resource is missing.");
        using var reader = new StreamReader(stream);
        List<(int, string)> rows = [];
        while (reader.ReadLine() is { } line)
        {
            var tab = line.IndexOf('\t', StringComparison.Ordinal);
            rows.Add((int.Parse(line.AsSpan(0, tab), System.Globalization.CultureInfo.InvariantCulture), line[(tab + 1)..]));
        }
        return [.. rows];
    }

    private static FrozenDictionary<int, FullTextLanguage> BuildLanguages()
    {
        var words = new Dictionary<int, HashSet<string>>();
        foreach (var (lcid, _, _, _) in BuiltInResources.FullTextLanguages)
            words[lcid] = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (lcid, stopword) in SystemStopwords)
        {
            // Stored folded to lower case, because every lookup arrives
            // case-folded by the word breaker; real lists some capitals
            // (English's single letters) that match either way.
#pragma warning disable CA1308
            _ = words[lcid].Add(stopword.ToLowerInvariant());
#pragma warning restore CA1308
        }
        var languages = new Dictionary<int, FullTextLanguage>();
        foreach (var (lcid, set) in words)
            languages[lcid] = new FullTextLanguage(lcid, set.ToFrozenSet(StringComparer.Ordinal));
        return languages.ToFrozenDictionary();
    }
}
