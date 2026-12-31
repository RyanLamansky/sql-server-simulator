using System.Globalization;

namespace SqlServerSimulator;

/// <summary>
/// The collation's substring search — the primitive every character-matching
/// string scalar reads (<c>CHARINDEX</c>, <c>REPLACE</c>, <c>TRANSLATE</c>,
/// <c>STRING_SPLIT</c>, the <c>TRIM</c> family), so one collation decides them
/// the way it decides <c>=</c> and <c>LIKE</c>.
/// </summary>
/// <remarks>
/// <para>
/// The model, probe-confirmed against SQL Server 2025 (matrix in
/// <c>docs/collations.md</c>): a search folds exactly the halves the
/// collation's name declares — case, accent, kanatype and width — so
/// <c>CHARINDEX(N'e', N'café')</c> answers 4 under an <c>_AI</c> collation and
/// 0 under an <c>_AS</c> one, and a binary collation folds nothing.
/// </para>
/// <para>
/// <strong>How much of the subject a match consumes is not the needle's
/// length.</strong> Under <c>_AI</c> a one-character <c>e</c> matches a
/// decomposed <c>e</c> + U+0301 and eats both code units, which is why
/// <c>REPLACE</c> over a decomposed <c>café</c> comes back four characters
/// long. <see cref="IndexOf"/> reports that length so each caller can apply its
/// own rule: <c>REPLACE</c> resumes past the whole match, while
/// <c>STRING_SPLIT</c> resumes one character past the separator's start
/// (probe-confirmed — splitting <c>N'assb'</c> on <c>ß</c> on real yields
/// <c>a</c> and <c>sb</c>, not <c>a</c> and <c>b</c>).
/// </para>
/// <para>
/// <strong>A zero-length match is not a match.</strong> A needle the collation
/// gives no weight — an empty string, or a bare combining mark under an
/// accent-insensitive collation — matches at every position with a length of
/// zero as far as <see cref="System.Globalization.CompareInfo"/> is concerned;
/// real reports "not found" for both (<c>CHARINDEX(N'', N'abc')</c> and
/// <c>CHARINDEX(NCHAR(0x0301), N'abc')</c> under <c>_CI_AI</c> are each 0), so
/// the length is what the miss is keyed on rather than a special case per
/// caller.
/// </para>
/// </remarks>
internal abstract partial class Collation
{
    /// <summary>
    /// Whether this collation matches <paramref name="text"/> through its own
    /// weight table rather than <see cref="CompareInfo"/> — true only for a
    /// table-driven body over text its table weighs.
    /// </summary>
    internal virtual bool MatchesByTable(ReadOnlySpan<char> text) => false;

    /// <summary>
    /// How many code units of <paramref name="subject"/> the run matches from
    /// its start under the weight table, or <c>-1</c>; consulted only where
    /// <see cref="MatchesByTable"/> holds for both. A run weighing nothing
    /// matches no code units, or, <paramref name="anchored"/> to the subject's
    /// start as a <c>LIKE</c> run is, the subject's leading ones weighing
    /// nothing.
    /// </summary>
    internal virtual int TableMatch(ReadOnlySpan<char> subject, ReadOnlySpan<char> run, bool anchored) => -1;

    /// <summary>
    /// Whether a match under the weight table may begin at
    /// <paramref name="s"/>[<paramref name="index"/>]: never at a character
    /// weighing nothing or one riding on the character before it, which
    /// <see cref="CompareInfo"/>'s search begins past too —
    /// <c>CHARINDEX(N'b', N'a' + NCHAR(888) + N'b')</c> is 3.
    /// </summary>
    internal virtual bool BeginsTableMatch(ReadOnlySpan<char> s, int index) => true;

    /// <summary>
    /// False where the first letters of <paramref name="subject"/> and
    /// <paramref name="run"/> alone keep the run from matching there, which
    /// spares a search the comparison at nearly every place it looks.
    /// </summary>
    internal virtual bool MayMatchAt(ReadOnlySpan<char> subject, ReadOnlySpan<char> run) => true;

    /// <summary>
    /// Whether <paramref name="s"/>[<paramref name="i"/>] and the character
    /// after it are one character to every search: a letter and a mark that
    /// make a letter of the collation's own language, Vietnamese <c>é</c> or a
    /// Hindi consonant and its anusvara (probed 2026-12-30 against SQL Server
    /// 2025 over every BMP mark). The languages <see cref="CompareInfo"/> knows
    /// the letters of are <see cref="IsLetterOfItsOwn"/>'s.
    /// </summary>
    internal virtual bool JoinsAt(ReadOnlySpan<char> s, int i)
    {
        if (i < 0 || i + 1 >= s.Length)
            return false;
        if (this.LettersOfSeveral is { } digraphs && digraphs.LetterAt(s, i) is var (length, into) && into + 1 < length)
            return true;
        if (s[i + 1] < '\u0300')
            return false;
        var mark = s[i + 1];
        return (this.markedLetters ??= this.Weightless is { IsVersion100: true } ? MarkedLettersOf(this.Name) : MarkedLetters.None) switch
        {
            MarkedLetters.Vietnamese => "aeiouyâêôăơư".Contains(char.ToLowerInvariant(s[i]), StringComparison.Ordinal) && mark is '\u0300' or '\u0301' or '\u0302' or '\u0303' or '\u0306' or '\u0309' or '\u031B' or '\u0323',
            MarkedLetters.Indic => IsOfOneScript(s[i], mark) && (mark is (>= '\u0901' and <= '\u0903') or '\u093C' or (>= '\u0981' and <= '\u0983') or '\u09BC' or '\u09CD' or '\u0A3C'
                or '\u0BCD' or (>= '\u0C01' and <= '\u0C03') or '\u0C82' or '\u0C83' or '\u0D02' or '\u0D03' or '\u0D4D'
                || (s[i] == '\u0A05' && mark is '\u0A3E' or '\u0A3F' or '\u0A4C')),
            MarkedLetters.Assamese => IsOfOneScript(s[i], mark) && mark is (>= '\u0901' and <= '\u0903') or '\u093C' or (>= '\u0981' and <= '\u0983') or '\u09CD',
            MarkedLetters.Nepali => IsOfOneScript(s[i], mark) && mark == '\u093C',
            _ => false,
        };

        // Each Indic script has a block of 128 characters.
        static bool IsOfOneScript(char letter, char mark) => letter >> 7 == mark >> 7;
    }

    /// <summary>The letters of several characters a search takes for one, which a <c>SQL_</c> name's <c>varchar</c> data has none of.</summary>
    internal DigraphLetters? LettersOfSeveral => !this.WeightsNul && this.Weightless?.Digraphs is { AreLetters: true } digraphs ? digraphs : null;

    /// <summary>The code units of the letter at <paramref name="i"/>, more than one where <see cref="JoinsAt"/> joins them.</summary>
    internal int LetterLengthAt(ReadOnlySpan<char> s, int i)
    {
        var length = 1;
        while (this.JoinsAt(s, i + length - 1))
            length++;
        return length;
    }

    private MarkedLetters? markedLetters;

    private enum MarkedLetters : byte
    {
        None,
        Vietnamese,
        Indic,
        Assamese,
        Nepali,
    }

    private static MarkedLetters MarkedLettersOf(string name) =>
        name.StartsWith("Vietnamese_", StringComparison.OrdinalIgnoreCase) ? MarkedLetters.Vietnamese
        : name.StartsWith("Indic_General_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Bengali_", StringComparison.OrdinalIgnoreCase) ? MarkedLetters.Indic
        : name.StartsWith("Assamese_", StringComparison.OrdinalIgnoreCase) ? MarkedLetters.Assamese
        : name.StartsWith("Nepali_", StringComparison.OrdinalIgnoreCase) ? MarkedLetters.Nepali
        : MarkedLetters.None;

    /// <summary>
    /// Whether <paramref name="letterAndMark"/> spells a letter the collation's
    /// language tells from the plain one by more than its accent — Hungarian
    /// <c>ű</c>, Spanish <c>ñ</c>, Swedish <c>å</c>.
    /// </summary>
    internal bool IsLetterOfItsOwn(ReadOnlySpan<char> letterAndMark) =>
        this.JoinsAt(letterAndMark, 0)
            || (letterAndMark[1] <= '\u036F' && this.LinguisticMatching is { Info: var info } && info.Compare(letterAndMark, letterAndMark[..1], CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreCase) != 0);

    /// <summary>
    /// Whether two characters are one letter written in another case or width;
    /// <c>ß</c> is not <c>s</c> so written, nor a katakana its hiragana.
    /// </summary>
    internal bool DiffersByCaseOrWidth(char a, char b)
    {
        const CompareOptions Folded = CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;
        return this.LinguisticMatching is { Info: var info }
            && info.Compare([a], [b], Folded) == 0
            && info.Compare([a], [b], CompareOptions.IgnoreKanaType) != 0;
    }

    /// <summary>
    /// Whether <c>LIKE N'e%'</c>, a literal and one <c>%</c>, is true of text
    /// whose next character is a mark on the literal's last letter, as it is
    /// from version 100, unless the two are a letter of their own
    /// (<see cref="IsLetterOfItsOwn"/>), and in no other pattern (probed
    /// 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal bool PrefixPatternsSplitMarks => this.Weightless is { IsVersion100: true };

    /// <summary>
    /// The index in <paramref name="subject"/> at or after
    /// <paramref name="start"/> where <paramref name="needle"/> first matches
    /// under this collation, or <c>-1</c> when it doesn't;
    /// <paramref name="matchLength"/> receives how many of the subject's code
    /// units the match consumed (never zero on a hit).
    /// <paramref name="selectors"/> says both are UTF-8 data, where a variation
    /// selector is part of the character before it.
    /// </summary>
    internal int IndexOf(string subject, string needle, int start, out int matchLength, bool selectors = false)
    {
        var from = Math.Clamp(start, 0, subject.Length);
        // A needle that weighs nothing is found where the search begins, if
        // what is there weighs nothing either, all of it that does: under the
        // default collation CHARINDEX(N'😀', N'👍 hi') is 1 and
        // CHARINDEX(N'😀', N'hi 👍') is 0 (probed 2026-12-31 against SQL Server
        // 2025).
        if (this.WeighsNothing(needle))
        {
            matchLength = this.WeightlessFrom(subject.AsSpan(from));
            return matchLength > 0 ? from : -1;
        }
        var found = this.IndexOfCore(subject.AsSpan(from), needle, out matchLength);
        // A weightless needle "matches" everywhere with no length at all; real
        // reports not-found for the searching scalars, so the length is what the
        // miss is keyed on.
        if (found < 0 || matchLength == 0)
        {
            matchLength = 0;
            return -1;
        }

        // A NUL past the last matched character isn't the match's, though one
        // inside it is (probed 2026-12-30 against SQL Server 2025).
        while (matchLength > 1 && subject[from + found + matchLength - 1] == '\0' && needle[^1] != '\0')
            matchLength--;
        if (this.Weightless is { } weights)
            matchLength = this.WithoutWhatFollows(subject.AsSpan(from + found), needle, matchLength, weights, selectors);
        return from + found;
    }

    private bool WeighsNothing(ReadOnlySpan<char> s) => !s.IsEmpty && this.WeightlessFrom(s) == s.Length;

    /// <summary>The code units <paramref name="s"/> starts with that weigh nothing under any name of the version.</summary>
    private int WeightlessFrom(ReadOnlySpan<char> s)
    {
        var count = 0;
        while (this.Weightless is { } weights && count < s.Length && this.IsIgnored(weights, s[count]))
            count++;
        return count;
    }

    private bool IsIgnored(WeightlessCharacters weights, char c) => weights.IsIgnored(c) && (c != '\0' || !this.WeightsNul);

    /// <summary>
    /// The length of a match at the start of <paramref name="subject"/> less
    /// what weighs nothing behind it: an emoji under a name that knows none
    /// stays where it is, <c>REPLACE(N'a 😀', N' ', N'_')</c> being
    /// <c>N'a_😀'</c>. It all goes with a needle that is but marks or ends
    /// with such itself, and some of it with any
    /// (<see cref="WeightlessCharacters.GoesWithMatch"/>; probed
    /// 2026-12-31 against SQL Server 2025 by every BMP code unit under eight
    /// names).
    /// </summary>
    private int WithoutWhatFollows(ReadOnlySpan<char> subject, string needle, int matchLength, WeightlessCharacters weights, bool selectors)
    {
        var takesAll = this.IsIgnored(weights, needle[^1]);
        if (!takesAll && needle[^1] >= '\u0300')
        {
            takesAll = true;
            for (var i = 0; i < needle.Length && takesAll; i++)
                takesAll = needle[i] >= '\u0300' && CharUnicodeInfo.GetUnicodeCategory(needle[i]) == UnicodeCategory.NonSpacingMark;
        }
        if (takesAll)
        {
            while (matchLength < subject.Length && this.IsIgnored(weights, subject[matchLength]))
                matchLength++;
            return matchLength;
        }

        var end = matchLength;
        while (end > 1 && this.IsIgnored(weights, subject[end - 1]))
            end--;
        while (end < subject.Length && weights.GoesWithMatch(subject[end]))
            end++;
        if (selectors)
        {
            while (SelectorAt(subject, end) is > 0 and var selector)
                end += selector;
        }

        return this.PastWeightlessPairs(subject, end);
    }

    /// <summary>
    /// Past the characters of the planes 3 to 14 at <paramref name="end"/>, or
    /// parted by it, whose first half weighs nothing: they go along with a
    /// match where characters are matched whole (probed 2026-12-31 against SQL
    /// Server 2025).
    /// </summary>
    private int PastWeightlessPairs(ReadOnlySpan<char> s, int end)
    {
        if (!this.IsSupplementaryCharacterAware || this.Weightless is not { WeighsPairs: true })
            return end;
        if (this.SplitsCharacter(s, end) && WeightlessCharacters.HalfWeight(s[end - 1]) < 0)
            end++;
        while (end < s.Length && char.IsHighSurrogate(s[end]) && WeightlessCharacters.HalfWeight(s[end]) < 0 && (end + 1 == s.Length || char.IsLowSurrogate(s[end + 1])))
            end += Math.Min(2, s.Length - end);
        return end;
    }

    /// <summary>The code units of the variation selector at <paramref name="i"/>, 0 where there is none; it is part of the character before it in UTF-8 data.</summary>
    internal static int SelectorAt(ReadOnlySpan<char> s, int i) =>
        i >= s.Length ? 0
        : s[i] is (>= '\uFE00' and <= '\uFE0F') or (>= '\u180B' and <= '\u180D') ? 1
        : s[i] == '\uDB40' && i + 1 < s.Length && s[i + 1] is >= '\uDD00' and <= '\uDDEF' ? 2
        : 0;

    /// <summary>Whether <paramref name="i"/> parts the halves of a character where this name matches whole ones.</summary>
    private bool SplitsCharacter(ReadOnlySpan<char> s, int i) =>
        this.IsSupplementaryCharacterAware && i > 0 && i < s.Length && char.IsHighSurrogate(s[i - 1]) && char.IsLowSurrogate(s[i]);

    /// <summary>
    /// The 0-based index in <paramref name="set"/> where
    /// <paramref name="element"/> — one character taken from an input — first
    /// matches, or <c>-1</c>. This is the shape <c>TRANSLATE</c> and the
    /// <c>TRIM</c> family need: they walk their input one character at a time
    /// and ask whether the character set holds it, and <c>TRANSLATE</c>
    /// substitutes by the <em>position</em> the search reports (probed:
    /// <c>TRANSLATE(N'aßb', N'ass', N'123')</c> on real is <c>12b</c>, the
    /// ligature answering at the second character's position).
    /// </summary>
    /// <remarks>
    /// <para>An element the collation gives no weight — a bare combining mark
    /// under an accent-insensitive collation, a lone surrogate half — falls back
    /// to an ordinal reading, so it matches itself and nothing else. That is
    /// real's own split: <c>TRIM(NCHAR(0x0301) FROM N'abc')</c> under
    /// <c>_CI_AI</c> strips nothing, while the same call over
    /// <c>N'cafe' + NCHAR(0x0301)</c> strips the mark.</para>
    /// <para>Real goes further and equates a standalone mark with <em>any</em>
    /// other standalone mark, which <c>CompareInfo</c> does not — see the
    /// standalone-combining-mark entry in <c>docs/collations.md</c>.</para>
    /// </remarks>
    internal int IndexOfElement(string set, ReadOnlySpan<char> element)
    {
        if (element.Length == 1 && char.IsSurrogate(element[0]))
            return set.AsSpan().IndexOf(element[0]);
        var found = this.IndexOfCore(set, element, out var matchLength);
        // The ordinal reading is consulted only for a *weightless* element,
        // which the zero match length is the tell for: a plain miss can't hide
        // an ordinal hit, since a string always matches itself linguistically.
        // Keeping it off the miss path is what stops a `TRANSLATE` — which asks
        // this per input character, and mostly misses — from paying two
        // searches per character.
        return found >= 0 && matchLength == 0
            ? set.AsSpan().IndexOf(element, StringComparison.Ordinal)
            : found;
    }

    /// <summary>
    /// <see cref="IndexOfElement"/> with the character set bound once. The
    /// callers that need it — <c>TRANSLATE</c> and the <c>TRIM</c> family — ask
    /// the same set about every character of their input, and the eligibility
    /// test for the ordinal path (does the collation fold nothing but ASCII case
    /// across the printable range, and is the set printable ASCII?) is a
    /// property of the set, not of the character. Hoisting it turns the common
    /// call into one vectorized scan of a short span.
    /// </summary>
    internal readonly struct ElementMatcher
    {
        private readonly Collation collation;

        private readonly string set;

        private readonly bool asciiFast;

        private readonly bool caseSensitive;

        internal ElementMatcher(Collation collation, string set)
        {
            this.collation = collation;
            this.set = set;
            this.caseSensitive = collation.CaseSensitive;
            this.asciiFast = collation.PrintableAsciiFoldsCaseOnly && IsPrintableAscii(set);
        }

        /// <summary>The 0-based index in the set where <paramref name="element"/> matches, or <c>-1</c>.</summary>
        internal int IndexOf(ReadOnlySpan<char> element)
        {
            if (!this.asciiFast || element.Length != 1 || element[0] is < ' ' or > '~')
                return this.collation.IndexOfElement(this.set, element);
            var c = element[0];
            return !this.caseSensitive && char.IsAsciiLetter(c)
                ? this.set.AsSpan().IndexOfAny(char.ToLowerInvariant(c), char.ToUpperInvariant(c))
                : this.set.AsSpan().IndexOf(c);
        }
    }

    /// <summary>
    /// True when <paramref name="run"/> matches at the start of
    /// <paramref name="subject"/> under this collation, with
    /// <paramref name="matchLength"/> receiving how much of the subject it
    /// consumed. <c>LIKE</c>'s literal runs read this; the caller adds its own
    /// character-boundary rule.
    /// </summary>
    internal bool IsPrefix(ReadOnlySpan<char> subject, ReadOnlySpan<char> run, out int matchLength)
    {
        matchLength = 0;
        if (this.MatchesByTable(subject) && this.MatchesByTable(run))
        {
            var consumed = this.TableMatch(subject, run, anchored: true);
            if (consumed < 0)
                return false;
            matchLength = this.PastWeightlessPairs(subject, consumed);
            return !this.SplitsCharacter(subject, matchLength);
        }
        if (this.LinguisticMatching is not { } linguistic)
            return false;
        // A run that weighs nothing is anywhere, the empty string included.
        if (this.WeighsNothing(run))
        {
            matchLength = this.WeightlessFrom(subject);
            return true;
        }
        if (this.Weightless is not { } ligatures || (!ligatures.IsSpelledInSearch(subject) && !ligatures.IsSpelledInSearch(run)))
            return this.IsPrefixByCompareInfo(subject, run, linguistic, out matchLength);

        var (text, origins) = ligatures.SpelledOut(subject, asText: true);
        if (!this.IsPrefixByCompareInfo(text, ligatures.SpelledOut(run, asText: false).Text, linguistic, out var length) || origins[length] < 0)
            return false;
        matchLength = origins[length];
        return true;
    }

    private bool IsPrefixByCompareInfo(ReadOnlySpan<char> subject, ReadOnlySpan<char> run, (CompareInfo Info, CompareOptions Options) linguistic, out int matchLength)
    {
        matchLength = 0;
        // A character real gives no weight stands aside as one CompareInfo
        // ignores too, keeping every position.
        var weightless = this.Weightless;
        var original = subject;
        if (weightless is not null)
        {
            subject = weightless.ForSearch(subject);
            run = weightless.ForSearch(run);
        }
        if (!linguistic.Info.IsPrefix(subject, run, linguistic.Options, out var length))
            return false;
        // What real gives no weight right after the run rides with its last
        // character (`N'a' + NCHAR(0x0378) LIKE N'a'` is true).
        if (weightless is not null)
        {
            while (length < original.Length && (original[length] != '\0' || !this.WeightsNul)
                && (weightless.IsWeightlessAt(original, length) || (!this.IsSupplementaryCharacterAware && weightless.IsIgnored(original[length]))))
            {
                length++;
            }
            length = this.PastWeightlessPairs(original, length);
        }
        // CompareInfo swallows a trailing CHAR(0) it gives no weight; where the
        // collation weights it, the run stops short of it — or, for a run that
        // ends in NULs of its own, reaches exactly as many of them, which
        // CompareInfo may have left outside the match.
        if (this.WeightsNul)
        {
            var runNuls = run.Length - run.TrimEnd('\0').Length;
            while (length > 0 && subject[length - 1] == '\0')
                length--;
            for (var taken = 0; taken < runNuls && length < subject.Length && subject[length] == '\0'; taken++)
                length++;
        }
        if (!this.MatchIsExact(subject[..length], run, linguistic) || this.JoinsAt(original, length - 1))
            return false;

        matchLength = length;
        return true;
    }

    /// <summary>
    /// The raw search. <paramref name="matchLength"/> can come back <c>0</c> for
    /// a weightless needle, and the two entry points above read that
    /// differently — see their own remarks.
    /// </summary>
    private int IndexOfCore(ReadOnlySpan<char> window, ReadOnlySpan<char> needle, out int matchLength)
    {
        matchLength = 0;
        if (needle.IsEmpty)
            return -1;

        // A needle holding CHAR(0) where the collation weights it: CompareInfo
        // would read the NUL as nothing, so the search goes by code units.
        if (this.WeightsNul && needle.Contains('\0'))
        {
            var exact = window.IndexOf(needle, this.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            if (exact < 0)
                return -1;
            matchLength = needle.Length;
            return exact;
        }

        if (this.LinguisticMatching is not { } linguistic)
        {
            var ordinal = window.IndexOf(needle, StringComparison.Ordinal);
            if (ordinal < 0)
                return -1;
            matchLength = needle.Length;
            return ordinal;
        }

        // The same proof the LIKE matcher's fast path rests on: across
        // U+0020..U+007E this collation folds nothing but ASCII case, and an
        // all-printable-ASCII pair admits no expansion and no combining mark
        // that could reach across a match boundary — so an ordinal search gives
        // the linguistic answer with a vectorized scan.
        if (this.PrintableAsciiFoldsCaseOnly && IsPrintableAscii(needle) && IsPrintableAscii(window) && this.LettersOfSeveral?.Holds(window) != true)
        {
            // A one-character needle is the shape `TRANSLATE` and the `TRIM`
            // family ask in, once per input character; a single-value
            // `IndexOfAny` beats routing a length-1 span through the
            // string-comparison machinery there.
            var fast = needle.Length == 1
                ? this.CaseSensitive || !char.IsAsciiLetter(needle[0])
                    ? window.IndexOf(needle[0])
                    : window.IndexOfAny(char.ToLowerInvariant(needle[0]), char.ToUpperInvariant(needle[0]))
                : window.IndexOf(needle, this.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            if (fast < 0)
                return -1;
            matchLength = needle.Length;
            return fast;
        }

        if (this.MatchesByTable(window) && this.MatchesByTable(needle))
        {
            // A needle weighing nothing matches anywhere with no length, which
            // the callers read; one weighing something begins where a match can,
            // at the first character of it that does (probed 2026-12-31
            // against SQL Server 2025).
            var first = 0;
            while (first < needle.Length - 1 && this.Weightless is { } weights && weights.IsIgnored(needle[first]))
                first++;
            var weighed = this.BeginsTableMatch(needle, first);
            for (var start = 0; start < window.Length; start++)
            {
                var splits = this.SplitsCharacter(window, start);
                if ((splits && (WeightlessCharacters.HalfWeight(window[start - 1]) >= 0 || !this.SplitsCharacter(needle, first))) || (weighed && !this.BeginsTableMatch(window, start)))
                    continue;
                var consumed = this.TableMatch(window[start..], needle, anchored: false);
                if (consumed > 0 && this.SplitsCharacter(window, start + consumed))
                    consumed = WeightlessCharacters.HalfWeight(window[start + consumed - 1]) < 0 ? consumed - 1 : -1;
                if (consumed >= 0)
                {
                    matchLength = splits ? consumed + 1 : consumed;
                    return splits ? start - 1 : start;
                }
            }
            return -1;
        }

        if (this.Weightless is not { } ligatures || (!ligatures.IsSpelledInSearch(window) && !ligatures.IsSpelledInSearch(needle)))
            return this.IndexOfByCompareInfo(window, needle, linguistic, out matchLength);

        var (text, origins) = ligatures.SpelledOut(window, asText: true);
        var spelledNeedle = ligatures.SpelledOut(needle, asText: false).Text;
        for (var from = 0; from <= text.Length;)
        {
            var found = this.IndexOfByCompareInfo(text.AsSpan(from), spelledNeedle, linguistic, out var length);
            if (found < 0)
                return -1;
            found += from;
            if (origins[found] >= 0 && origins[found + length] >= 0)
            {
                matchLength = origins[found + length] - origins[found];
                return origins[found];
            }
            from = found + 1;
        }
        return -1;
    }

    // The first character of a needle made ready for CompareInfo that weighs.
    private int FirstOf(ReadOnlySpan<char> needle)
    {
        var first = 0;
        while (this.Weightless is { } weights && first < needle.Length && needle[first] == weights.Filler)
            first++;
        return first;
    }

    private int IndexOfByCompareInfo(ReadOnlySpan<char> window, ReadOnlySpan<char> needle, (CompareInfo Info, CompareOptions Options) linguistic, out int matchLength)
    {
        matchLength = 0;
        var original = window;
        var needleAsGiven = needle;
        if (this.Weightless is { } weightless)
        {
            window = weightless.ForSearch(window);
            needle = weightless.ForSearch(needle);
        }

        var offset = 0;
        while (offset <= window.Length)
        {
            var found = linguistic.Info.IndexOf(window[offset..], needle, linguistic.Options, out var length);
            if (found < 0)
                return -1;
            found += offset;
            // A half that weighs nothing is outside the match CompareInfo gives,
            // and in it where the needle begins with one.
            if (found > 0 && this.SplitsCharacter(original, found) && WeightlessCharacters.HalfWeight(original[found - 1]) < 0 && this.SplitsCharacter(needleAsGiven, FirstOf(needle)))
                (found, length) = (found - 1, length + 1);
            if (this.MatchIsExact(window.Slice(found, length), needle, linguistic)
                && !this.SplitsCharacter(original, found) && !this.SplitsCharacter(original, found + length)
                && !this.JoinsAt(original, found - 1) && !this.JoinsAt(original, found + length - 1))
            {
                matchLength = length;
                return found;
            }

            offset = found + 1;
        }

        return -1;
    }

    /// <summary>
    /// Re-reads a hit through <c>CompareInfo.Compare</c>, which is the only one
    /// of the three APIs that keeps every half of the options. <c>IndexOf</c>
    /// and <c>IsPrefix</c> silently drop the case level once
    /// <c>CompareOptions.IgnoreNonSpace</c> is set, so under a <c>_CS_AI</c>
    /// collation they report <c>N'E'</c> as matching <c>N'é'</c> where
    /// <c>Compare</c> — and real — hold the two apart
    /// (<c>CHARINDEX(N'E', N'café' COLLATE Latin1_General_CS_AI)</c> is 0 on
    /// SQL Server 2025). Only a case-sensitive collation pays the extra read.
    /// </summary>
    /// <remarks>
    /// Where the collation weights <c>CHAR(0)</c> (<see cref="WeightsNul"/>),
    /// a hit that reached across one the needle doesn't hold — or skipped one
    /// it does — isn't a match either.
    /// </remarks>
    private bool MatchIsExact(ReadOnlySpan<char> matched, ReadOnlySpan<char> needle, (CompareInfo Info, CompareOptions Options) linguistic)
    {
        if (this.WeightsNul && (matched.Contains('\0') || needle.Contains('\0')))
        {
            var info = linguistic.Info;
            var options = linguistic.Options;
            return CompareNulWeighted(matched, needle, (a, b) => info.Compare(a, b, options)) == 0;
        }
        return !this.CaseSensitive || linguistic.Info.Compare(matched, needle, linguistic.Options) == 0;
    }

    /// <summary>Vectorized: U+0020..U+007E, the range the ordinal path is proven over.</summary>
    private static bool IsPrintableAscii(ReadOnlySpan<char> s) => s.IndexOfAnyExceptInRange(' ', '~') < 0;
}
