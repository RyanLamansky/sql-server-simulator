using System.Collections.Concurrent;
using System.Collections.Frozen;
using SqlServerSimulator.Parser.FullText;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// A stoplist of a database's own, made by <c>CREATE FULLTEXT STOPLIST</c>:
/// the words, each of one language, that the full-text indexes naming it drop
/// in place of the system stoplist's. Stored on
/// <see cref="Database.FullTextStoplists"/>; surfaced through
/// <c>sys.fulltext_stoplists</c> and <c>sys.fulltext_stopwords</c>.
/// </summary>
internal sealed class FullTextStoplist(int id, string name, int principalId, DateTime createDate, (int Lcid, string Stopword)[] words)
{
    public readonly int Id = id;
    public readonly string Name = name;
    public readonly DateTime CreateDate = createDate;
    public DateTime ModifyDate = createDate;

    /// <summary>The owner, its creator unless <c>AUTHORIZATION</c> named another or <c>ALTER AUTHORIZATION</c> moved it.</summary>
    public int PrincipalId = principalId;

    /// <summary>The words as written and what a search makes of them, replaced whole by a change so a search under way keeps its own.</summary>
    private volatile Content content = new(words);

    /// <summary>The words as written, in the order added.</summary>
    public (int Lcid, string Stopword)[] Words => this.content.Words;

    public void Replace((int Lcid, string Stopword)[] changed, DateTime now)
    {
        this.content = new(changed);
        this.ModifyDate = now;
    }

    /// <summary>The words dropped of text in the language <paramref name="lcid"/>.</summary>
    public FullTextNoiseWords Noise(int lcid, bool accentSensitive) => this.content.Noise(lcid, accentSensitive);

    private sealed class Content((int Lcid, string Stopword)[] words)
    {
        public readonly (int Lcid, string Stopword)[] Words = words;
        private readonly ConcurrentDictionary<(int Lcid, bool AccentSensitive), FullTextNoiseWords> noise = [];

        public FullTextNoiseWords Noise(int lcid, bool accentSensitive) => this.noise.GetOrAdd((lcid, accentSensitive), static (key, words) =>
        {
            // An entry is itself broken into words, every one of which is then
            // dropped: 'two words' drops both, '25' its companion nn25 too
            // (probed 2027-01-01 against SQL Server 2025).
            var dropped = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (language, word) in words)
            {
                if (language != key.Lcid)
                    continue;
                foreach (var term in FullTextWordBreaker.Break(word, key.AccentSensitive))
                    _ = dropped.Add(term.Text);
            }
            return new FullTextNoiseWords(dropped.ToFrozenSet(StringComparer.Ordinal));
        }, this.Words);
    }
}
