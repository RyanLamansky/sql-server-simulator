using System.Globalization;
using System.Text;

namespace SqlServerSimulator.Parser;

/// <summary>
/// The compiled form of a SQL Server <c>LIKE</c> / <c>PATINDEX</c> pattern,
/// and the engine that matches it against a subject <strong>under the
/// resolved collation's full comparison semantics</strong> — not just its case
/// half. Single source of truth for the wildcard (<c>%</c>, <c>_</c>),
/// character-class (<c>[abc]</c>, <c>[^abc]</c>, <c>[a-z]</c>) and
/// escape-clause rules so a fix to one site fixes the other.
/// </summary>
/// <remarks>
/// <para>
/// The model real SQL Server implements, probe-confirmed against SQL Server
/// 2025 (the matrix is in <c>docs/collations.md</c>):
/// </para>
/// <list type="bullet">
/// <item><description><strong>The subject is a sequence of characters, not of
/// UTF-16 units.</strong> A base character carries its combining marks
/// (<c>N'e' + NCHAR(0x0301)</c> is one character: it matches <c>N'_'</c> and
/// not <c>N'__'</c>), and a surrogate pair reads per
/// <see cref="SurrogateMatching"/>. Every match boundary — a literal run's
/// end, a <c>%</c>'s resume point, a <c>PATINDEX</c> start — lands on a
/// character boundary, which is why <c>PATINDEX(N'%e%', N'Xe' + NCHAR(0x0301) + N'Y')</c>
/// answers 0 under an accent-sensitive collation: the base <c>e</c> alone is
/// not a character there.</description></item>
/// <item><description><strong>A literal run compares by weight.</strong>
/// Under <c>_CI_AI</c>, <c>N'café' LIKE N'cafe%'</c> matches; under
/// <c>_KS_</c> / <c>_WS_</c> the kana and width halves stop folding, exactly
/// as they do for <c>=</c>. The run is matched through
/// <see cref="Collation.IsPrefix"/>, whose match length is how much of the
/// subject the run consumed — the
/// accent-insensitive match of <c>cafe</c> against <c>cafe</c> + U+0301 eats
/// five UTF-16 units for a four-unit run.</description></item>
/// <item><description><strong>A character class is ordered by the
/// collation.</strong> <c>[a-c]</c> under <c>Latin1_General_CS_AS</c> matches
/// <c>A</c> and <c>B</c> but not <c>C</c>, because the collation interleaves
/// (<c>a</c> &lt; <c>A</c> &lt; <c>b</c> &lt; <c>B</c> &lt; <c>c</c> &lt;
/// <c>C</c>). Ranges test <see cref="Collation.Compare"/>, single members test
/// <see cref="Collation.Equals(string?, string?)"/>, and a reversed range
/// (<c>[c-a]</c>) matches nothing while the class's other members still
/// answer.</description></item>
/// <item><description><strong>Wildcards and the escape character are matched
/// by code point</strong>, never through the collation: a fullwidth
/// <c>％</c> is a literal, and <c>ESCAPE N'e'</c> doesn't make the pattern's
/// <c>E</c> — or its <c>é</c> under an accent-insensitive collation — an
/// escape.</description></item>
/// <item><description><strong>Trailing-space slack is the non-Unicode
/// family's</strong> and is decided by the caller (the
/// <c>trailingSpaceSlack</c> argument on <see cref="Find"/>): a subject may
/// carry U+0020 the pattern didn't consume only when neither operand is
/// <c>nvarchar</c> / <c>nchar</c>. The pattern's own trailing spaces are
/// significant either way.</description></item>
/// </list>
/// <para>
/// Cost: an all-printable-ASCII subject matched by an all-printable-ASCII
/// pattern takes an ordinal path that skips the weights
/// entirely — see <see cref="Collation.PrintableAsciiFoldsCaseOnly"/> for why
/// that gives the same answer.
/// </para>
/// </remarks>
internal sealed class LikeMatcher
{
    private readonly Segment[] segments;

    private readonly Collation collation;

    private readonly SurrogateMatching surrogates;

    /// <summary>The characters the collation gives no weight, which ride along with the character before them.</summary>
    private readonly WeightlessCharacters? weightless;

    private readonly bool caseSensitive;

    /// <summary>
    /// True when the pattern carries only printable ASCII and the collation
    /// folds nothing but ASCII case across that range, so an all-printable-
    /// ASCII subject can take the ordinal path.
    /// </summary>
    private readonly bool asciiEligible;

    /// <summary>
    /// True when the pattern holds a <c>%</c> with a literal right after it —
    /// the only shape whose matching wants to know whether the <em>whole</em>
    /// subject is printable ASCII, because that is what licenses skipping
    /// ahead with an ordinal <c>IndexOf</c> instead of walking character by
    /// character. Every other shape decides per literal run, over a window the
    /// length of the run, which is far less of the subject to look at.
    /// </summary>
    private readonly bool jumpsOverAny;

    /// <summary>False only for <c>PATINDEX</c> with a leading <c>%</c>: the reported position is where the rest of the pattern starts matching.</summary>
    private readonly bool anchorStart;

    /// <summary>Whether the pattern is a literal and one <c>%</c>, which may end inside a character (<see cref="Collation.PrefixPatternsSplitMarks"/>).</summary>
    private readonly bool splitsMarks;

    // Whether accents don't count in the collation.
    private readonly bool ignoresAccents;

    /// <summary>False only for <c>PATINDEX</c> with a trailing <c>%</c>.</summary>
    private readonly bool anchorEnd;

    /// <summary>
    /// True when one match can scan the same <c>%</c> more than once: two
    /// branch points, each a <c>%</c> with something after it or the start
    /// position <c>PATINDEX</c> searches for, nest, and every candidate of the
    /// outer one rescans the inner (see <see cref="Tried"/>).
    /// </summary>
    private readonly bool rescansAny;

    private LikeMatcher(Segment[] segments, Collation collation, bool asciiEligible, bool anchorStart, bool anchorEnd)
    {
        this.segments = segments;
        this.collation = collation;
        this.surrogates = collation.SurrogateMatching;
        this.weightless = collation.Weightless;
        this.ignoresAccents = collation.IgnoresAccents;
        this.splitsMarks = anchorStart && collation.PrefixPatternsSplitMarks
            && segments is [{ Kind: SegmentKind.Literal }, { Kind: SegmentKind.Any }] or [{ Kind: SegmentKind.Literal }]
            && (segments.Length == 2 || !anchorEnd);
        this.caseSensitive = collation.CaseSensitive;
        this.asciiEligible = asciiEligible;
        for (var i = 0; asciiEligible && i + 1 < segments.Length; i++)
        {
            if (segments[i].Kind == SegmentKind.Any && segments[i + 1].Kind == SegmentKind.Literal)
                this.jumpsOverAny = true;
        }

        this.anchorStart = anchorStart;
        this.anchorEnd = anchorEnd;
        var branchPoints = anchorStart ? 0 : 1;
        for (var i = 0; i + 1 < segments.Length; i++)
        {
            if (segments[i].Kind == SegmentKind.Any)
                branchPoints++;
        }
        this.rescansAny = branchPoints >= 2;
    }

    /// <summary>
    /// True when the whole subject matches — the <c>LIKE</c> answer.
    /// <paramref name="trailingSpaceSlack"/> lets the subject carry U+0020 the
    /// pattern didn't consume (the non-Unicode operand rule).
    /// </summary>
    public bool IsMatch(string subject, bool trailingSpaceSlack) =>
        this.Find(subject, trailingSpaceSlack) >= 0;

    /// <summary>
    /// The zero-based UTF-16 index where the pattern starts matching, or
    /// <c>-1</c> when it doesn't — <c>PATINDEX</c>'s answer, one off its
    /// one-based result. A pattern compiled for <c>LIKE</c> is anchored at
    /// both ends, so the answer is only ever 0 or -1.
    /// </summary>
    public int Find(string subject, bool trailingSpaceSlack)
    {
        var s = subject.AsSpan();
        // Only the `%`-then-literal skip needs the whole subject classified;
        // every other shape asks per literal run, over that run's own window.
        var ascii = this.jumpsOverAny && this.IsPlain(s);
        var tried = this.rescansAny ? new Tried(this.segments.Length) : null;
        if (this.anchorStart)
            return this.MatchFrom(s, 0, 0, ascii, trailingSpaceSlack, tried) ? 0 : -1;

        var pos = 0;
        while (true)
        {
            if (this.MatchFrom(s, 0, pos, ascii, trailingSpaceSlack, tried))
                return pos;
            if (pos >= s.Length)
                return -1;
            pos += this.AdvanceLength(s, pos, ascii);
        }
    }

    /// <summary>
    /// Matches <c>segments[segIndex..]</c> against the subject from
    /// <paramref name="pos"/>. Iterative for the deterministic segment kinds;
    /// <c>%</c> recurses once per candidate resume point, which is the only
    /// place the match branches.
    /// </summary>
    private bool MatchFrom(ReadOnlySpan<char> s, int segIndex, int pos, bool ascii, bool slack, Tried? tried)
    {
        while (segIndex < this.segments.Length)
        {
            var segment = this.segments[segIndex];

            // `%` accepts the whole remainder when nothing follows it, trailing
            // spaces and unmatchable code units included.
            if (segment.Kind == SegmentKind.Any)
            {
                return segIndex == this.segments.Length - 1
                    || this.MatchAfterAny(s, segIndex, pos, ascii, slack, tried);
            }

            var consumed = segment.Kind switch
            {
                SegmentKind.Literal => this.MatchLiteral(s, pos, segment.Text, ascii),
                SegmentKind.Single => NoneAsMiss(this.ElementLength(s, pos, ascii)),
                SegmentKind.Class => this.MatchClass(s, pos, segment.Class!, ascii),
                _ => -1, // Never — an empty class, or an unterminated one it isn't read in
            };

            if (consumed < 0)
                return false;
            pos += consumed;
            segIndex++;
        }

        return !this.anchorEnd || pos == s.Length || this.OnlyWeightlessFrom(s, pos) || (slack && IsAllSpaces(s[pos..]));
    }

    /// <summary>
    /// True when everything from <paramref name="pos"/> on is characters the
    /// collation gives no weight. Only a subject made of nothing else reaches
    /// here — anywhere else they ride with the character before them — and
    /// real reads it as empty: <c>NCHAR(0) LIKE N''</c> is true and
    /// <c>NCHAR(0) LIKE N'_'</c> false (probed 2026-09-30 against SQL Server
    /// 2025).
    /// </summary>
    private bool OnlyWeightlessFrom(ReadOnlySpan<char> s, int pos)
    {
        if (this.weightless is null)
            return false;
        for (var i = pos; i < s.Length; i++)
        {
            if (!this.IsWeightlessAt(s, i))
                return false;
        }
        return true;
    }

    /// <summary>
    /// The <c>%</c> branch: try the rest of the pattern at every character
    /// boundary from <paramref name="pos"/> on. When the next segment is a
    /// literal and the ordinal path is in force, the candidate positions come
    /// from a vectorized <c>IndexOf</c> instead of a step-by-step walk — the
    /// shape <c>LIKE '%needle%'</c> takes. A scan that fails is remembered in
    /// <paramref name="tried"/>, so a rescan stops where it would retrace one.
    /// </summary>
    private bool MatchAfterAny(ReadOnlySpan<char> s, int segIndex, int pos, bool ascii, bool slack, Tried? tried)
    {
        var next = this.segments[segIndex + 1];
        if (ascii && next.Kind == SegmentKind.Literal)
        {
            if (tried is not null && pos >= tried.FailedFrom[segIndex])
                return false;
            var comparison = this.caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            for (var p = pos; p <= s.Length;)
            {
                var found = s[p..].IndexOf(next.Text, comparison);
                if (found < 0)
                    break;
                p += found;
                if (this.MatchFrom(s, segIndex + 1, p, ascii, slack, tried))
                    return true;
                p++;
            }

            _ = tried?.FailedFrom[segIndex] = pos;
            return false;
        }

        var candidate = pos;
        while (true)
        {
            if (tried is not null && !tried.FirstTry(segIndex, candidate, s.Length))
                return false;
            if (this.MatchFrom(s, segIndex + 1, candidate, ascii, slack, tried))
                return true;
            if (candidate >= s.Length)
                return false;
            candidate += this.AdvanceLength(s, candidate, ascii);
        }
    }

    /// <summary>
    /// What the scans of one match have tried, for a pattern that
    /// <see cref="rescansAny"/>: without it a pattern of k nested <c>%</c>s
    /// rescans the subject's tail for every candidate of the one before, which
    /// is n^k steps where real answers at once (probed 2026-10-25 against SQL
    /// Server 2025: <c>REPLICATE('a', 2000) LIKE REPLICATE('%a', 64) + '%b'</c>).
    /// </summary>
    /// <remarks>
    /// A scan for a <c>%</c> can't begin while another for the same one runs —
    /// a candidate's match only reaches the <c>%</c>s after it — and a match
    /// ends at its first success, so every scan before this one failed at each
    /// candidate it tried and at each it stepped to after it. A scan reaching a
    /// tried candidate would step through the same ones, since a step depends
    /// only on where it starts.
    /// </remarks>
    private sealed class Tried(int segments)
    {
        /// <summary>
        /// Per <c>%</c> scanned by an ordinal <c>IndexOf</c>: where a scan
        /// failed, which fails every scan starting later too, since an
        /// all-ASCII subject has a character boundary at every position.
        /// </summary>
        public readonly int[] FailedFrom = CreateFailedFrom(segments);

        /// <summary>Per <c>%</c> scanned element by element: the candidates tried, one bit each.</summary>
        private readonly ulong[]?[] stepped = new ulong[]?[segments];

        private static int[] CreateFailedFrom(int segments)
        {
            var failedFrom = new int[segments];
            Array.Fill(failedFrom, int.MaxValue);
            return failedFrom;
        }

        /// <summary>Marks <paramref name="candidate"/> tried for the <c>%</c> at <paramref name="segIndex"/>; false when a scan already had.</summary>
        public bool FirstTry(int segIndex, int candidate, int subjectLength)
        {
            var bits = this.stepped[segIndex] ??= new ulong[(subjectLength >> 6) + 1];
            ref var word = ref bits[candidate >> 6];
            var mask = 1UL << candidate;
            if ((word & mask) != 0)
                return false;
            word |= mask;
            return true;
        }
    }

    /// <summary>
    /// Turns the end-of-subject reading (<c>0</c>) into a miss, so the
    /// one-character wildcard and the segment loop share one convention:
    /// negative means no match here.
    /// </summary>
    private static int NoneAsMiss(int length) => length == 0 ? -1 : length;

    /// <summary>
    /// How much of the subject at <paramref name="pos"/> the literal run
    /// consumes, or <c>-1</c> when it doesn't match there. The linguistic path
    /// takes the collation's own match length — which respects collation
    /// elements, so an accent-insensitive <c>e</c> swallows a following
    /// combining mark — and then requires that length to land on a character
    /// boundary, which is what keeps a bare <c>e</c> from matching the base of
    /// <c>e</c> + U+0301 under an accent-sensitive collation.
    /// </summary>
    private int MatchLiteral(ReadOnlySpan<char> s, int pos, string run, bool ascii)
    {
        var rest = s[pos..];
        // A pattern that weighs nothing before its one % is that % alone.
        if (pos == 0 && this.splitsMarks && !ascii && this.LastWeighing(run) < 0)
            return 0;
        if (pos == 0 && this.anchorStart && !ascii && this.weightless is not null && ReferenceEquals(run, this.segments[0].Text) && this.OpensWithOtherMarks(s, run))
            return -1;
        if (!ascii && !this.collation.MayMatchAt(rest, run))
            return -1;
        // The ordinal path is exact when the run and the stretch of subject it
        // could touch are printable ASCII and the collation folds nothing but
        // case there: no expansion crosses the boundary and no combining mark
        // attaches. What is right after the run is looked at too, so that a mark
        // there, or the rest of a letter of several characters, sends the match
        // down the linguistic path, where the character-boundary rule refuses it.
        var ordinalPath = this.weightless is null
            || ascii
            || (this.asciiEligible && this.IsPlain(rest[..Math.Min(run.Length + 3, rest.Length)]));
        return ordinalPath
            ? rest.StartsWith(run, this.caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)
                ? run.Length
                : -1
            : this.collation.IsPrefix(rest, run, out var matched) && IsCharacterBoundary(s, pos + matched)
                ? matched
                : pos == 0 && this.splitsMarks ? this.MatchAheadOfMark(rest, run) : -1;
    }

    /// <summary>
    /// The length of the text that is the whole of <paramref name="run"/>
    /// ahead of a mark on its last letter, or <c>-1</c> for none, as a pattern
    /// <see cref="Collation.PrefixPatternsSplitMarks"/> describes may end there.
    /// </summary>
    private int MatchAheadOfMark(ReadOnlySpan<char> s, string run)
    {
        // The run's own letters, each with a mark the text may spell apart.
        var limit = Math.Min(s.Length, (run.Length * 2) + 1);
        if (!s[..limit].ContainsAnyInRange('\u0300', '\uFFFF'))
            return -1;
        for (var i = 1; i < limit; i++)
        {
            if (IsCombiningMark(s[i], this.weightless) && !this.collation.IsLetterOfItsOwn(s.Slice(i - 1, 2)) && this.EndsOnLetter(run[Math.Max(0, this.LastWeighing(run))], s[i - 1])
                && this.collation.IsPrefix(s[..i], run, out var matched) && matched == i)
            {
                return i;
            }
        }
        return -1;
    }

    // Where the last character of a literal that weighs anything is: a mark
    // doesn't where accents don't count (probed 2026-12-30 against SQL Server
    // 2025: NCHAR(769) + N'a' LIKE NCHAR(770) + N'%' under a _CI_AI name).
    private int LastWeighing(string run)
    {
        var last = run.Length - 1;
        while (last >= 0 && (this.IsWeightlessAt(run, last) || (this.ignoresAccents && IsCombiningMark(run[last], this.weightless))))
            last--;
        return last;
    }

    // A mark parts from the letter it stands on alone, not from another mark,
    // and only for a pattern ending on that letter in the same case and width
    // (probed 2026-12-30 against SQL Server 2025: a decomposed `café` is LIKE
    // 'CAFe%' and not 'cafE%').
    private bool EndsOnLetter(char pattern, char subject) =>
        !IsCombiningMark(subject, this.weightless) && !IsCombiningMark(pattern, this.weightless)
            && (pattern == subject || !this.collation.DiffersByCaseOrWidth(pattern, subject));

    /// <summary>
    /// Whether the subject and the literal an anchored pattern opens with
    /// start with different marks: one with no letter before it is a character
    /// there, though a search passes over it (probed 2026-12-30 against SQL
    /// Server 2025: <c>NCHAR(3656) + N'a' LIKE N'a%'</c> is false).
    /// </summary>
    private bool OpensWithOtherMarks(ReadOnlySpan<char> s, string run)
    {
        var (inSubject, inRun) = (this.LeadingMarks(s), this.LeadingMarks(run));
        return !s[..inSubject].SequenceEqual(run.AsSpan(0, inRun));
    }

    private int LeadingMarks(ReadOnlySpan<char> s)
    {
        var count = 0;
        while (count < s.Length && s[count] >= '\u0300' && IsCombiningMark(s[count], this.weightless) && !this.IsWeightlessAt(s, count))
            count++;
        return count;
    }

    /// <summary>
    /// The one-character wildcard's reach at <paramref name="pos"/>: the
    /// UTF-16 length of the character there, <c>0</c> at the end of the
    /// subject, and <c>-1</c> for a surrogate the collation gives no character
    /// status (see <see cref="SurrogateMatching.Unmatchable"/>).
    /// </summary>
    private int ElementLength(ReadOnlySpan<char> s, int pos, bool ascii)
    {
        if (pos >= s.Length)
            return 0;
        if (ascii)
            return 1;

        // A run of characters real gives no weight isn't a character of its
        // own: at the start it rides with the character after it, anywhere
        // else with the one before (see TrailingMarks), and with no character
        // to ride with the subject reads as ended (see OnlyWeightlessFrom).
        var lead = 0;
        while (pos + lead < s.Length && this.IsWeightlessAt(s, pos + lead))
            lead++;
        if (lead > 0)
        {
            if (pos + lead == s.Length)
                return 0;
            var rest = this.ElementLength(s, pos + lead, ascii);
            return rest < 0 ? rest : lead + rest;
        }

        var c = s[pos];
        if (char.IsSurrogate(c))
        {
            var pairs = char.IsHighSurrogate(c) && pos + 1 < s.Length && char.IsLowSurrogate(s[pos + 1]);
            return this.surrogates switch
            {
                SurrogateMatching.Unmatchable => -1,
                SurrogateMatching.CodeUnits => 1,
                _ => pairs ? 2 + this.TrailingMarks(s, pos + 2) : 1,
            };
        }

        // A binary collation compares code units and groups nothing, which is
        // what its `_` does too (probe-confirmed on Latin1_General_BIN2:
        // `N'e' + NCHAR(0x0301) LIKE N'__'` answers yes).
        var letters = this.collation.LetterLengthAt(s, pos);
        return this.weightless is null ? 1 : letters + this.TrailingMarks(s, pos + letters);
    }

    /// <summary>
    /// The step <c>%</c> and <c>PATINDEX</c>'s start scan take — the character
    /// length, except that a surrogate pair no wildcard can match is still
    /// stepped over whole rather than being an impassable wall.
    /// </summary>
    private int AdvanceLength(ReadOnlySpan<char> s, int pos, bool ascii)
    {
        var length = this.ElementLength(s, pos, ascii);
        return length > 0 ? length
            : char.IsHighSurrogate(s[pos]) && pos + 1 < s.Length && char.IsLowSurrogate(s[pos + 1]) ? 2
            : 1;
    }

    private int MatchClass(ReadOnlySpan<char> s, int pos, CharClass characterClass, bool ascii)
    {
        var length = this.ElementLength(s, pos, ascii);
        if (length <= 0)
            return -1;

        var element = this.collation.DoublesAt(s, pos) ? s.Slice(pos + 1, this.collation.DigraphAt(s, pos + 1)) : s.Slice(pos, length);
        var member = element is [>= ' ' and <= '~']
            ? characterClass.ContainsPrintableAscii(element[0])
            : characterClass.ContainsGeneral(new string(element), this.collation);
        return member != characterClass.Negated ? length : -1;
    }

    private static bool IsAllSpaces(ReadOnlySpan<char> s) => s.IndexOfAnyExcept(' ') < 0;

    /// <summary>Whether the ordinal path reads <paramref name="s"/> right: printable ASCII with no letter of several characters.</summary>
    private bool IsPlain(ReadOnlySpan<char> s) => IsPrintableAscii(s) && !this.collation.HoldsDigraph(s);

    /// <summary>Vectorized: U+0020..U+007E, the range the ordinal path is proven over.</summary>
    private static bool IsPrintableAscii(ReadOnlySpan<char> s) => s.IndexOfAnyExceptInRange(' ', '~') < 0;

    /// <summary>
    /// True when <paramref name="i"/> starts a character: the end of the
    /// subject, or a code unit that neither continues the preceding one (a
    /// combining mark, a halfwidth voiced sound mark) nor is the low half of a
    /// surrogate pair whose high half is behind it, unless each half is a
    /// character to the collation.
    /// </summary>
    private bool IsCharacterBoundary(ReadOnlySpan<char> s, int i) =>
        i >= s.Length
        || !(this.collation.JoinsAt(s, i - 1) || IsCombiningMark(s[i], this.weightless) || (i > 0 && this.surrogates != SurrogateMatching.CodeUnits && char.IsHighSurrogate(s[i - 1]) && char.IsLowSurrogate(s[i])));

    private int TrailingMarks(ReadOnlySpan<char> s, int from)
    {
        var count = 0;
        while (from + count < s.Length && (IsCombiningMark(s[from + count], this.weightless) || this.IsWeightlessAt(s, from + count)))
            count++;
        return count;
    }

    // A surrogate pair a collation weighs keeps the rule of ElementLength, but
    // for a half that weighs nothing where each is a character.
    private bool IsWeightlessAt(ReadOnlySpan<char> s, int i) =>
        this.weightless is { } weightless && (s[i] != '\0' || !this.collation.WeightsNul)
            && (char.IsSurrogate(s[i]) && weightless.WeighsPairs
                ? this.surrogates == SurrogateMatching.CodeUnits && weightless.IsIgnored(s[i])
                : weightless.IsWeightlessAt(s, i));

    /// <summary>
    /// The code units that attach to the character before them. The Unicode
    /// mark categories, plus the halfwidth voiced sound marks (U+FF9E /
    /// U+FF9F), which are modifier letters by category but combine here —
    /// probe-confirmed: halfwidth <c>ｶﾞ</c> matches <c>N'_'</c> and the
    /// fullwidth <c>ガ</c> it folds onto under <c>Japanese_CI_AS</c> — and minus
    /// the marks real's version of the table holds apart
    /// (<see cref="WeightlessCharacters.IsStandingMark"/>).
    /// </summary>
    private static bool IsCombiningMark(char c, WeightlessCharacters? weights) =>
        c is '\uFF9E' or '\uFF9F'
        || (c >= '\u0300' && CharUnicodeInfo.GetUnicodeCategory(c)
            is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
            && weights?.IsStandingMark(c) != true);

    private enum SegmentKind : byte
    {
        Literal = 0,
        Single = 1,
        Any = 2,
        Class = 3,

        /// <summary>An empty class, or an unterminated one where that isn't read — SQL Server's silent never-match.</summary>
        Never = 4,
    }

    private readonly struct Segment(SegmentKind kind, string text, CharClass? characterClass)
    {
        public readonly SegmentKind Kind = kind;

        public readonly string Text = text;

        public readonly CharClass? Class = characterClass;
    }

    /// <summary>
    /// One <c>[...]</c> class. Membership for a printable-ASCII character is a
    /// bitmap lookup; the bitmap is filled at compile time by asking the
    /// collation about each of the 95 characters, so it is exact whatever the
    /// collation does (a fullwidth <c>Ａ</c> written into the class sets
    /// <c>a</c>'s bit under a width-insensitive collation). Everything else
    /// asks the collation per element.
    /// </summary>
    private sealed class CharClass
    {
        public readonly bool Negated;

        private readonly ulong asciiLow;

        private readonly ulong asciiHigh;

        private readonly string[] singles;

        /// <summary>Range bounds, low then high, two entries per range; an empty high bounds nothing.</summary>
        private readonly string[] rangeBounds;

        internal CharClass(bool negated, string[] singles, string[] rangeBounds, Collation collation)
        {
            this.Negated = negated;
            this.singles = singles;
            this.rangeBounds = rangeBounds;
            for (var c = ' '; c <= '~'; c++)
            {
                if (!this.ContainsGeneral(c.ToString(), collation))
                    continue;
                var bit = c - ' ';
                if (bit < 64)
                    this.asciiLow |= 1UL << bit;
                else
                    this.asciiHigh |= 1UL << (bit - 64);
            }
        }

        public bool ContainsPrintableAscii(char c)
        {
            var bit = c - ' ';
            return bit < 64 ? (this.asciiLow & (1UL << bit)) != 0 : (this.asciiHigh & (1UL << (bit - 64))) != 0;
        }

        public bool ContainsGeneral(string element, Collation collation)
        {
            // A ligature is a member as itself alone, its case included, though
            // not in a SQL_ name's varchar data (probed 2026-12-31 against SQL
            // Server 2025).
            var ligatures = collation.WeightsNul ? null : collation.Weightless;
            foreach (var single in this.singles)
            {
                if (ligatures is not null && (ligatures.HoldsLigature(element) || ligatures.HoldsLigature(single))
                    ? string.Equals(element, single, StringComparison.Ordinal)
                    : collation.Finds(single, element))
                {
                    return true;
                }
            }

            for (var i = 0; i < this.rangeBounds.Length; i += 2)
            {
                if (collation.IsInClassRange(element, this.rangeBounds[i], this.rangeBounds[i + 1]))
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Compiles <paramref name="pattern"/> against <paramref name="collation"/>.
    /// <paramref name="forPatIndex"/> consumes a leading / trailing <c>%</c>
    /// into the anchoring decision instead of into the segment list, because
    /// <c>PATINDEX</c> reports where the pattern's <em>content</em> starts:
    /// <c>PATINDEX('%abc', 'xabc')</c> is 2, not 1.
    /// </summary>
    public static LikeMatcher Compile(string pattern, char? escapeChar, Collation collation, bool forPatIndex)
    {
        var anchorStart = true;
        var anchorEnd = true;
        var body = pattern;
        if (forPatIndex)
        {
            anchorStart = !StartsWithUnescapedPercent(pattern, escapeChar);
            // A last % inside a class the pattern's end closes is a member of it.
            anchorEnd = !EndsWithUnescapedPercent(pattern, escapeChar) || (collation.EndsClassWithPattern && LeavesClassOpen(pattern));
            // A run of them is one: PATINDEX('%%b', 'aab') is 3 (probed
            // 2026-12-30 against SQL Server 2025).
            var start = anchorStart ? 0 : 1;
            while (start > 0 && start < pattern.Length && pattern[start] == '%' && escapeChar != '%')
                start++;
            var end = !anchorEnd && pattern.Length > start ? pattern.Length - 1 : pattern.Length;
            body = pattern[start..end];
        }

        var segments = new List<Segment>();
        var literal = new StringBuilder();
        var asciiEligible = collation.PrintableAsciiFoldsCaseOnly;
        var i = 0;
        while (i < body.Length)
        {
            var c = body[i];
            if (escapeChar.HasValue && c == escapeChar.Value)
            {
                // An escape with nothing after it makes the pattern match
                // nothing, itself included (probe-confirmed 2026-09-23:
                // `'a!' LIKE 'a!' ESCAPE '!'` is false).
                if (i + 1 == body.Length)
                {
                    FlushLiteral(segments, literal, collation, followsAny: !anchorStart);
                    segments.Add(new Segment(SegmentKind.Never, string.Empty, null));
                    break;
                }
                _ = literal.Append(body[i + 1]);
                i += 2;
                continue;
            }

            switch (c)
            {
                case '%':
                    FlushLiteral(segments, literal, collation, followsAny: !anchorStart);
                    // Consecutive `%` add nothing but branching.
                    if (segments.Count == 0 || segments[^1].Kind != SegmentKind.Any)
                        segments.Add(new Segment(SegmentKind.Any, string.Empty, null));
                    i++;
                    break;

                case '_':
                    FlushLiteral(segments, literal, collation, followsAny: !anchorStart);
                    segments.Add(new Segment(SegmentKind.Single, string.Empty, null));
                    i++;
                    break;

                case '[':
                    FlushLiteral(segments, literal, collation, followsAny: !anchorStart);
                    i = AppendClass(body, i, escapeChar, collation, segments);
                    break;

                default:
                    _ = literal.Append(c);
                    i++;
                    break;
            }
        }

        FlushLiteral(segments, literal, collation, followsAny: !anchorStart);
        asciiEligible &= IsPrintableAscii(body) && !collation.HoldsDigraph(body);

        return new LikeMatcher([.. segments], collation, asciiEligible, anchorStart, anchorEnd);
    }

    /// <summary>
    /// Appends the literal read so far. Marks that open one behind a <c>%</c>
    /// have no letter to ride on, and real matches the pattern without them:
    /// <c>LIKE N'%' + NCHAR(0x0301) + N'%'</c> is true of any string (probed
    /// 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static void FlushLiteral(List<Segment> segments, StringBuilder literal, Collation collation, bool followsAny)
    {
        var from = 0;
        if ((segments.Count == 0 ? followsAny : segments[^1].Kind == SegmentKind.Any) && collation.Weightless is { } weights)
        {
            while (from < literal.Length && IsCombiningMark(literal[from], weights))
                from++;
        }
        if (from < literal.Length)
            segments.Add(new Segment(SegmentKind.Literal, literal.ToString(from, literal.Length - from), null));
        _ = literal.Clear();
    }

    /// <summary>
    /// Appends the class starting at <paramref name="start"/> (the <c>[</c>)
    /// and returns the position after its <c>]</c>. An empty <c>[]</c>
    /// compiles to the never-match segment, real's silent failure, and
    /// <c>[^]</c> is the any-character form: a negated class with no members.
    /// One without its <c>]</c> ends with the pattern where text compares by
    /// its weights, so <c>N'%[ab%'</c> is true of what ends in <c>a</c>,
    /// <c>b</c> or <c>%</c>, and never matches under a binary name or as a
    /// <c>SQL_</c> name's <c>varchar</c> (probed 2026-12-31 against SQL Server
    /// 2025).
    /// </summary>
    /// <remarks>
    /// An escape makes the character after it an ordinary member, a <c>]</c>,
    /// a <c>-</c> or a <c>^</c> too, and is none itself: <c>[!%]</c> holds
    /// <c>%</c> alone, and one with nothing after it matches nothing. An
    /// escaped member may end a range, but begin one only where the class is
    /// not read by weights (probed 2026-12-31 against SQL Server 2025).
    /// </remarks>
    private static int AppendClass(string pattern, int start, char? escapeChar, Collation collation, List<Segment> segments)
    {
        var at = start + 1;
        var negated = at < pattern.Length && pattern[at] == '^' && escapeChar != '^';
        if (negated)
            at++;
        // Read by weights, every more `^` goes with the first: `[^^]` holds
        // all, itself too (probed 2026-12-31 against SQL Server 2025).
        while (negated && collation.EndsClassWithPattern && at < pattern.Length && pattern[at] == '^')
            at++;

        // Class members are characters, not code units: `[e + U+0301]` is one
        // member (probe-confirmed — it matches the composed é and neither the
        // bare e nor the bare mark). Where each half of a pair is a character,
        // each is a member, and to a binary collation everything is.
        var members = new List<(string Text, bool Escaped)>();
        var closed = false;
        while (at < pattern.Length && !closed)
        {
            var escaped = pattern[at] == escapeChar;
            if (!escaped && pattern[at] == ']')
            {
                closed = true;
                at++;
                continue;
            }
            if (escaped && ++at == pattern.Length)
                return Never();
            var length = 1;
            if (collation.SurrogateMatching != SurrogateMatching.CodeUnits && char.IsHighSurrogate(pattern[at]) && at + 1 < pattern.Length && char.IsLowSurrogate(pattern[at + 1]))
                length = 2;
            while (collation.Weightless is not null && at + length < pattern.Length && IsCombiningMark(pattern[at + length], collation.Weightless))
                length++;
            members.Add((pattern.Substring(at, length), escaped));
            at += length;
        }
        if ((!closed && !collation.EndsClassWithPattern) || (members.Count == 0 && !negated))
            return Never();

        var singles = new List<string>();
        var bounds = new List<string>();
        for (var i = 0; i < members.Count;)
        {
            // A `-` is a range only between two members; leading or trailing
            // it is an ordinary member (`[-a]` and `[a-]` both match it).
            if (i + 2 < members.Count && members[i + 1] is ("-", false) && !(members[i].Escaped && collation.EndsClassWithPattern))
            {
                if (!WeighsNothing(members[i].Text) && !WeighsNothing(members[i + 2].Text))
                {
                    bounds.Add(members[i].Text);
                    // Read by weights, a `-` for the upper bound is none where
                    // more follows: `[b--^]` holds b and all above it, and ^
                    // (probed 2026-12-31 against SQL Server 2025).
                    bounds.Add(members[i + 2] is ("-", false) && i + 3 < members.Count && collation.EndsClassWithPattern ? "" : members[i + 2].Text);
                }
                i += 3;
                // Read by weights, the `-` behind a range is a member only at
                // the class's end, and one more takes the character after it
                // along: `[a-b-z]` holds a, b and z, `[a-b--z]` a and b alone
                // (probed 2026-12-31 against SQL Server 2025).
                if (collation.EndsClassWithPattern && IsHyphen(i) && i + 1 < members.Count)
                {
                    i++;
                    if (IsHyphen(i) && i + 1 < members.Count)
                        i += 2;
                }
                continue;
            }

            if (i + 2 == members.Count && IsHyphen(i + 1) && collation.EndsRangeWithBracket)
            {
                bounds.Add(members[i].Text);
                bounds.Add("]");
                break;
            }

            if (!WeighsNothing(members[i].Text))
                singles.Add(members[i].Text);
            i++;
        }

        segments.Add(new Segment(SegmentKind.Class, string.Empty, new CharClass(negated, [.. singles], [.. bounds], collation)));
        return at;

        bool IsHyphen(int member) => member < members.Count && members[member] is ("-", false);

        int Never()
        {
            segments.Add(new Segment(SegmentKind.Never, string.Empty, null));
            return closed ? at : pattern.Length;
        }

        // What weighs nothing is no member and bounds no range: `[😀]` matches
        // nothing where the collation knows no emoji, the empty string and the
        // space it equals included (probed 2026-12-31 against SQL Server 2025).
        bool WeighsNothing(string member)
        {
            if (collation.Weightless is not { } weights)
                return false;
            for (var i = 0; i < member.Length; i++)
            {
                if (member[i] == '\0' || !weights.IsWeightlessAt(member, i))
                    return false;
            }
            return true;
        }
    }

    private static bool StartsWithUnescapedPercent(string pattern, char? escapeChar) =>
        pattern.Length > 0 && pattern[0] == '%' && !(escapeChar.HasValue && pattern.Length >= 2 && pattern[0] == escapeChar.Value);

    /// <summary>Whether a <c>[</c> of <paramref name="pattern"/> has no <c>]</c>.</summary>
    private static bool LeavesClassOpen(string pattern)
    {
        for (var open = pattern.AsSpan().IndexOf('['); open >= 0;)
        {
            var close = pattern.IndexOf(']', open + 1);
            if (close < 0)
                return true;
            open = pattern.IndexOf('[', close + 1);
        }
        return false;
    }

    /// <summary>
    /// True when the pattern's final character is <c>%</c> and isn't preceded
    /// by the escape character. Requires scanning from the start because an
    /// escape-char-then-<c>%</c> consumes the <c>%</c> as a literal, and the
    /// parity of consecutive escape chars decides whether the final one is
    /// itself escaped.
    /// </summary>
    private static bool EndsWithUnescapedPercent(string pattern, char? escapeChar)
    {
        if (pattern.Length == 0 || pattern[^1] != '%')
            return false;
        if (!escapeChar.HasValue)
            return true;
        var escape = escapeChar.Value;
        var escaped = false;
        for (var i = 0; i < pattern.Length - 1; i++)
            escaped = pattern[i] == escape && !escaped;
        return !escaped;
    }

    /// <summary>
    /// A one-entry memo over <see cref="Compile"/>, held by the expression node
    /// that does the matching. Compiling a pattern walks it, builds the segment
    /// list and fills each class's ASCII bitmap with 95 collation comparisons;
    /// a predicate evaluated once per row paid that per row, which dominated a
    /// scan (228k rows of <c>WHERE Description LIKE 'USB%'</c>: 285 ms and
    /// 782 MB allocated against 23 ms and 68 MB for the same scan reading the
    /// column and nothing else).
    /// <para>
    /// One entry is enough because a pattern is a literal or a parameter at
    /// essentially every call site, so it is the same string for every row of a
    /// statement; a genuinely per-row pattern misses and recompiles exactly as
    /// before. The key is the whole input — pattern text, escape character and
    /// resolved collation — so a cached entry can only ever be returned for
    /// inputs that would have compiled an identical matcher.
    /// </para>
    /// <para>
    /// A cached plan is shared across sessions, so the memo is read and written
    /// concurrently. <see cref="Volatile"/> publishes a fully-initialized entry
    /// and consumes it with acquire semantics; two threads racing to fill it
    /// simply compile equivalent matchers and one wins, which is why no lock is
    /// taken. <see cref="LikeMatcher"/> itself is immutable, so matching is
    /// thread-safe.
    /// </para>
    /// </summary>
    internal sealed class Cache(bool forPatIndex)
    {
        private readonly bool forPatIndex = forPatIndex;

        private Entry? memo;

        public LikeMatcher Get(string pattern, char? escapeChar, Collation collation)
        {
            var current = Volatile.Read(ref this.memo);
            if (current is not null
                && ReferenceEquals(current.Collation, collation)
                && current.EscapeChar == escapeChar
                && string.Equals(current.Pattern, pattern, StringComparison.Ordinal))
            {
                return current.Matcher;
            }

            var built = Compile(pattern, escapeChar, collation, this.forPatIndex);
            Volatile.Write(ref this.memo, new Entry(pattern, escapeChar, collation, built));
            return built;
        }

        private sealed class Entry(string pattern, char? escapeChar, Collation collation, LikeMatcher matcher)
        {
            public readonly Collation Collation = collation;

            public readonly char? EscapeChar = escapeChar;

            public readonly string Pattern = pattern;

            public readonly LikeMatcher Matcher = matcher;
        }
    }
}
