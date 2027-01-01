using System.Collections.Frozen;

namespace SqlServerSimulator.Parser.FullText;

/// <summary>
/// The words a stoplist drops of text in one language, as the word breaker
/// writes them: the system stoplist's (<see cref="FullTextLanguage.SystemNoise"/>)
/// or one of a database's own (<see cref="Schemas.FullTextStoplist.Noise"/>).
/// </summary>
internal sealed class FullTextNoiseWords(FrozenSet<string> words)
{
    /// <summary>
    /// True when real reports <paramref name="term"/> as a noise word: a
    /// stopword, or the <c>nn</c> companion of a number that is one
    /// (<c>nn5</c> beside a stopword <c>5</c>).
    /// </summary>
    public bool Contains(string term) =>
        words.Contains(term)
        || (term.Length == 3 && term[0] == 'n' && term[1] == 'n' && char.IsAsciiDigit(term[2]) && words.Contains(term[2..]));
}
