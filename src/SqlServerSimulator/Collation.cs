using System.Globalization;
using System.Text;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

/// <summary>
/// SQL Server's collation-precedence rank. Used by the expression layer to
/// decide which collation wins when two string operands meet; mismatched
/// peers raise <c>Msg 468</c> / <c>Msg 457</c>.
/// </summary>
/// <remarks>
/// Real SQL Server's per-collation ranks (<c>Implicit X</c> vs
/// <c>Implicit Y</c>) collapse here to one rank apiece, since the collation
/// itself rides alongside. Hierarchy: <see cref="NoCollation"/> absorbs
/// everything, then <see cref="Explicit"/> beats <see cref="Implicit"/> beats
/// <see cref="CoercibleDefault"/>; peers with the same rank but different
/// collations raise the conflict error or produce
/// <see cref="NoCollation"/>.
/// </remarks>
internal enum Coercibility : byte
{
    /// <summary>Literal, parameter, system-function result, CAST of a coercible-default source. Yields to <see cref="Implicit"/> / <see cref="Explicit"/> peers.</summary>
    CoercibleDefault = 0,

    /// <summary>Column reference, CAST of a column, computed-column expression. Two implicits with different collations raise Msg 468 / 457.</summary>
    Implicit = 1,

    /// <summary>Explicit <c>COLLATE</c> postfix. Beats both lower ranks; two explicits with different collations raise Msg 468 / 457.</summary>
    Explicit = 2,

    /// <summary>
    /// SQL Server's fourth coercibility label: the expression carries
    /// <em>no</em> collation because a producing operator couldn't settle one.
    /// Ranks above every other label so it wins every
    /// <c>Collation.Resolve</c> pairing and propagates outward, which is
    /// exactly real's rule — the conflict travels until an operation demands a
    /// definite collation and reports it (Msg 4191 / 451 / 446 / 456). The
    /// collation instance riding alongside it is an
    /// <see cref="UnresolvedCollation"/> carrying the conflicting pair and the
    /// operator that produced it.
    /// </summary>
    NoCollation = 3,
}

/// <summary>
/// How a surrogate pair participates in the single-character wildcard of
/// <c>LIKE</c> / <c>PATINDEX</c>. Probe-confirmed against SQL Server 2025 —
/// the three modes are what the collation's own vintage decides, and the
/// answers differ for every one of them (over the emoji U+1F600):
/// <list type="bullet">
/// <item><see cref="Unmatchable"/> — an unversioned name (the <c>SQL_*</c>
/// family and the pre-100 Windows names): <c>LIKE N'_'</c> and
/// <c>LIKE N'__'</c> both answer no, so the pair matches no number of
/// wildcards at all. A literal still matches it.</item>
/// <item><see cref="CodeUnits"/> — a versioned name (<c>_90_</c> / <c>_100_</c>)
/// and every binary collation: each half is its own character, so
/// <c>LIKE N'__'</c> answers yes.</item>
/// <item><see cref="CodePoint"/> — a supplementary-character-aware name: the
/// pair is one character, so <c>LIKE N'_'</c> answers yes.</item>
/// </list>
/// </summary>
internal enum SurrogateMatching : byte
{
    /// <summary>Neither half nor the pair matches <c>_</c> or a character class.</summary>
    Unmatchable = 0,

    /// <summary>Each UTF-16 code unit is its own matchable character.</summary>
    CodeUnits = 1,

    /// <summary>The pair is one matchable character.</summary>
    CodePoint = 2,
}

/// <summary>
/// The SQL Server equivalent to .NET's <see cref="IComparer{T}"/> for strings.
/// Concrete subclasses are constructed by the parser
/// (<see cref="TryParse(string, out Collation?)"/>) from the grammatical
/// shape of the collation name. The names whose sort diverges from the
/// grammar-derived default get a hand-tuned body: the parser wraps the
/// Latin1-General names' comparers — the default
/// <c>SQL_Latin1_General_CP1_CI_AS</c> among them — in the byte-exact
/// <see cref="Latin1GeneralTableCollation"/>. See
/// <c>docs/collations.md</c> for the catalog and parser details.
/// </summary>
internal abstract partial class Collation : IComparer<string>, IEqualityComparer<string>
{
    private protected Collation()
    {
    }

    /// <summary>
    /// Lazily-built set of the system procedure names EXEC routes to
    /// built-in handlers, using this collation as the comparer. Owned and
    /// populated by <see cref="Simulation"/>'s EXEC parser (see
    /// <c>Simulation.Exec.cs::ResolveSystemProcedureName</c>, including its
    /// note on the benign first-touch race); held here so the cache follows
    /// the interned collation instance's lifetime. Contents are fixed
    /// literals, so sharing across simulations is safe.
    /// </summary>
    internal HashSet<string>? SystemProcedureLookup;

    private CaseMap? caseMap;

    /// <summary>
    /// This collation as the comparer of a dictionary keyed by object names,
    /// with its hash memoized by text (see <see cref="MemoizedHashComparer"/>).
    /// Built on first use and held on the interned instance; a first-touch race
    /// builds two equivalent comparers, which only splits the memo.
    /// </summary>
    internal MemoizedHashComparer NameKeys => field ??= new(this);

    /// <summary>The <c>UPPER</c> / <c>LOWER</c> mapping this collation applies; see <see cref="CaseMap"/>.</summary>
    internal CaseMap CaseMapping() => this.caseMap ??= CaseMap.For(this);

    public abstract string Name { get; }

    /// <summary>
    /// Human-readable description of this collation — matches the format
    /// emitted by <c>sys.fn_helpcollations()</c>. Generated by
    /// <see cref="BuildDescription"/> for parser-derived instances; the
    /// byte-exact <see cref="Latin1GeneralTableCollation"/> delegates to the
    /// inner parser-built body for its text.
    /// </summary>
    public abstract string Description { get; }

    /// <summary>
    /// True when the collation name carries the <c>_CS_</c> or <c>_BIN</c>
    /// marker — i.e. case differences are significant. Read by the ordinal
    /// half of <c>LIKE</c>'s matcher (binary collations, and the printable-
    /// ASCII fast path) to pick between an ordinal and an ordinal-ignore-case
    /// comparison. Other string ops (sort, equality, hash) honor the collation
    /// directly through <see cref="Compare"/> / <see cref="Equals"/> /
    /// <see cref="GetHashCode"/> via the column type's pinned collation.
    /// </summary>
    public abstract bool CaseSensitive { get; }

    /// <summary>
    /// The <see cref="CompareInfo"/> and <see cref="CompareOptions"/> that
    /// carry this collation's comparison semantics, or <see langword="null"/>
    /// for a collation that compares by code unit / byte rather than
    /// linguistically. Read by <see cref="Parser.LikeMatcher"/>, which needs a
    /// <em>positional</em> comparison (how much of the subject a pattern run
    /// consumes) that <see cref="Equals"/> can't express — the halves the
    /// options encode are the same ones equality reads, so LIKE and <c>=</c>
    /// answer alike on the same pair.
    /// </summary>
    internal virtual (CompareInfo Info, CompareOptions Options)? LinguisticMatching => null;

    /// <summary>
    /// How <c>LIKE</c>'s <c>_</c> and character classes treat a surrogate
    /// pair under this collation. Every binary collation reports
    /// <see cref="SurrogateMatching.CodeUnits"/> (probe-confirmed on
    /// <c>Latin1_General_BIN2</c>), which is also the default here.
    /// </summary>
    internal virtual SurrogateMatching SurrogateMatching => SurrogateMatching.CodeUnits;

    /// <summary>
    /// True when, across the printable-ASCII range (U+0020..U+007E), this
    /// collation's equality relation is exactly ordinal equality plus — for a
    /// case-insensitive collation — the 26 ASCII letter-case pairs. That is
    /// the eligibility proof for <see cref="Parser.LikeMatcher"/>'s ordinal
    /// fast path: with an all-printable-ASCII subject and pattern, an
    /// ordinal (ignore-case) comparison then gives the same answer as the
    /// linguistic one, at a fraction of the cost.
    /// <para>Computed once per collation instance by grouping the 95
    /// printable characters through <see cref="GetHashCode"/> (equal strings
    /// must hash equally, so only same-bucket pairs can be equal) and
    /// checking every collision. <c>Turkish_CI_AS</c> is what makes the check
    /// necessary rather than assumed: it holds <c>'I'</c> and <c>'i'</c>
    /// apart, so an ordinal-ignore-case match there would over-match.</para>
    /// </summary>
    internal bool PrintableAsciiFoldsCaseOnly
    {
        get
        {
            // 0 = not computed, 1 = yes, 2 = no. Racing threads compute the
            // same answer from immutable state, so no lock is taken.
            if (this.printableAsciiFoldsCaseOnly == 0)
                this.printableAsciiFoldsCaseOnly = (byte)(this.ComputePrintableAsciiFoldsCaseOnly() ? 1 : 2);
            return this.printableAsciiFoldsCaseOnly == 1;
        }
    }

    private volatile byte printableAsciiFoldsCaseOnly;

    private bool ComputePrintableAsciiFoldsCaseOnly()
    {
        var buckets = new Dictionary<int, List<char>>();
        for (var c = ' '; c <= '~'; c++)
        {
            var s = c.ToString();
            // A character the collation gives no weight at all would let a
            // literal run swallow it, which ordinal comparison never does.
            // Asked with a letter after it, since alone a space equals the
            // empty string by the trailing-space rule and not for want of a
            // weight.
            if (this.Equals(s + "a", "a"))
                return false;
            var hash = this.GetHashCode(s);
            if (!buckets.TryGetValue(hash, out var bucket))
                buckets[hash] = bucket = [];
            bucket.Add(c);
        }

        foreach (var bucket in buckets.Values)
        {
            for (var i = 0; i < bucket.Count; i++)
            {
                for (var j = i + 1; j < bucket.Count; j++)
                {
                    var equal = this.Equals(bucket[i].ToString(), bucket[j].ToString());
                    if (equal != (!this.CaseSensitive && IsAsciiCasePair(bucket[i], bucket[j])))
                        return false;
                }
            }
        }

        // The case pairs themselves have to fold (a bucket collision is only
        // evidence for the pairs that landed together).
        for (var c = 'a'; c <= 'z'; c++)
        {
            if (this.Equals(c.ToString(), char.ToUpperInvariant(c).ToString()) == this.CaseSensitive)
                return false;
        }

        return true;
    }

    private static bool IsAsciiCasePair(char a, char b) =>
        char.IsAsciiLetter(a) && char.IsAsciiLetter(b) && (a ^ b) == 0x20;

    /// <summary>
    /// The simulator's hardcoded baseline collation —
    /// <c>SQL_Latin1_General_CP1_CI_AS</c>. Resolved once via
    /// <see cref="Get"/>. Two consumers:
    /// <list type="bullet">
    /// <item>The initial value of
    /// <see cref="Simulation.ServerCollation"/>, which in turn seeds every
    /// freshly-created <see cref="Database.Collation"/>. Apps that want a
    /// non-baseline identifier collation set <see cref="Simulation.ServerCollation"/>
    /// before the first <c>CreateDbConnection</c> / <c>ImportBacpac</c>;
    /// per-database divergence happens via <c>ALTER DATABASE COLLATE</c>.</item>
    /// <item>The storage-layer baseline for the
    /// <see cref="VarcharSqlType"/> / <see cref="NVarcharSqlType"/> /
    /// <see cref="CharSqlType"/> / <see cref="NCharSqlType"/> singletons. Those
    /// caches are process-global and can't be per-simulation, so literal /
    /// parameter / CAST result types carry this collation regardless of
    /// the active database; per-column declared collation overrides at
    /// compare and sort time.</item>
    /// </list>
    /// <para>
    /// Real SQL Server has no analog of a "default collation" — every
    /// collation-bearing surface is either an installation-time choice
    /// (server collation), a database property, or a column property. This
    /// property's name describes what it actually is in the simulator
    /// (the startup-baked seed) rather than borrowing a SQL Server term
    /// that doesn't exist.
    /// </para>
    /// </summary>
    internal static Collation Baseline => baselineLazy.Value;

    /// <summary>
    /// The fixed catalog collation applied to system-metadata columns in
    /// the simulator's catalog views (<c>sys.objects.type_desc</c>,
    /// <c>sys.database_permissions.permission_name</c>, the various
    /// <c>type</c> / <c>state</c> char(1) / char(2) enum codes, etc.).
    /// Resolved once via <see cref="Get"/> to
    /// <c>Latin1_General_CI_AS_KS_WS</c>, what SQL Server 2025 reports for
    /// every catalog column that carries a collation (probed 2026-09-25) —
    /// not the contained-database catalog collation
    /// <c>Latin1_General_100_CI_AS_KS_WS_SC</c> Microsoft documents, which
    /// a non-contained instance never reports.
    /// </summary>
    internal static Collation Catalog => catalogLazy.Value;

    // <see cref="Lazy{T}"/> wrappers defer the <see cref="TryGet"/> call
    // until first access — the alternative (eager field initialization)
    // races the parser-state fields across partial-class file boundaries
    // and the textual-order guarantee for static-field initializers
    // doesn't cross those.
    private static readonly Lazy<Collation> baselineLazy =
        new(() => Get("SQL_Latin1_General_CP1_CI_AS"));

    private static readonly Lazy<Collation> catalogLazy =
        new(() => Get("Latin1_General_CI_AS_KS_WS"));

    /// <summary>
    /// SQL Server's collation-coercibility resolution for two operands.
    /// Returns the winning <see cref="Collation"/> and <see cref="Coercibility"/>
    /// when the pair is resolvable; <see langword="null"/> when both
    /// operands have the same rank but different collations (the caller is
    /// expected to raise Msg 468 / Msg 457 with operator context).
    /// </summary>
    /// <remarks>
    /// <para>Hierarchy: <see cref="Coercibility.Explicit"/> beats
    /// <see cref="Coercibility.Implicit"/> beats
    /// <see cref="Coercibility.CoercibleDefault"/>. Mismatched higher rank
    /// wins regardless of the lower-rank operand's collation. Equal-rank
    /// peers must share a collation; different collations at the same rank
    /// are unresolvable.</para>
    /// <para>Non-string operands return <see langword="null"/> for
    /// <c>Collation</c> on the SqlType, which collapses to the default
    /// collation under this resolution (a non-string operand is
    /// coercible-default by definition, and there's nothing to conflict
    /// with).</para>
    /// </remarks>
    internal static (Collation Collation, Coercibility Coercibility)? Resolve(SqlType a, SqlType b) =>
        Resolve(a.Collation ?? Baseline, a.Coercibility, b);

    /// <summary>
    /// The same resolution with the left side given as an already-resolved
    /// <paramref name="collation"/> / <paramref name="coercibility"/> pair
    /// rather than a <see cref="SqlType"/>. Folding a multi-operand call
    /// (a string scalar's argument list) otherwise has to synthesize a
    /// throwaway <see cref="SqlType"/> per step just to carry the accumulator,
    /// which costs an intern-cache lookup per argument per row.
    /// </summary>
    /// <remarks>
    /// Pass <see cref="Baseline"/> for an operand that carries no collation of
    /// its own — the tie-break below distinguishes it by reference, exactly as
    /// the <see cref="SqlType"/> overload's <c>?? Baseline</c> fallback does.
    /// </remarks>
    internal static (Collation Collation, Coercibility Coercibility)? Resolve(Collation collation, Coercibility coercibility, SqlType b)
    {
        var cb = b.Coercibility;
        // An unresolved collation absorbs whatever it meets, including a second
        // unresolved one — real keeps the conflict alive until an operation
        // demands a definite collation, and the first-seen pair is what that
        // operation ends up naming.
        if (coercibility == Coercibility.NoCollation)
            return (collation, Coercibility.NoCollation);
        if (cb == Coercibility.NoCollation)
            return (b.Collation!, Coercibility.NoCollation);
        if (coercibility > cb)
            return (collation, coercibility);
        if (cb > coercibility)
            return (b.Collation ?? Baseline, cb);
        var bCol = b.Collation ?? Baseline;
        if (StringComparer.OrdinalIgnoreCase.Equals(collation.Name, bCol.Name))
            return (collation, coercibility);
        // Two same-rank operands with different collations are unresolvable at
        // Implicit / Explicit rank (Msg 468 / 457), but NOT at
        // CoercibleDefault: SQL Server's coercibility rules make two
        // coercible-default operands always resolve to the current database's
        // default collation — they never conflict. The simulator doesn't thread
        // the active database collation into this static resolver, so it picks
        // the operand carrying a concrete (non-Baseline) collation over the
        // Baseline fallback that unpinned system-function results use; for the
        // ASCII identifiers these comparisons overwhelmingly involve, the
        // choice is equality-neutral.
        return coercibility == Coercibility.CoercibleDefault
            ? (ReferenceEquals(collation, Baseline) ? bCol : collation, Coercibility.CoercibleDefault)
            : null;
    }

    public abstract int Compare(string? x, string? y);

    /// <summary>
    /// A number that orders <paramref name="text"/> against another as
    /// <see cref="Compare"/> does wherever the two numbers differ, or
    /// <see cref="Storage.SqlValue.NoOrderHead"/>.
    /// </summary>
    internal virtual long OrderHead(string text) => Storage.SqlValue.NoOrderHead;

    public abstract bool Equals(string? x, string? y);

    public abstract int GetHashCode(string obj);

    /// <summary>
    /// Returns the comparer body to use when this collation is pinned on
    /// a varchar / char column. The base implementation returns
    /// <see langword="this"/>; binary collations override to return a
    /// CP1252- or UTF-8-byte-aware sibling because varchar BIN/BIN2 in
    /// real SQL Server byte-compares the stored encoding rather than
    /// UTF-16 code points. Called by <see cref="VarcharSqlType.WithCollation"/>
    /// and <see cref="CharSqlType.WithCollation"/>; nvarchar / nchar
    /// don't substitute (UTF-16 storage already matches the UTF-16
    /// code-unit-order body).
    /// </summary>
    internal virtual Collation ForVarcharStorage() => this;

    // The body this one is the varchar sibling of, set as the pair is made.
    private Collation? unicodeBody;

    /// <summary>
    /// The way back from <see cref="ForVarcharStorage"/>, for an nvarchar type
    /// that takes its collation from a varchar operand: a <c>varchar</c>
    /// <c>'æ'</c> equals <c>N'ae'</c> on either side of the <c>=</c>, though no
    /// <c>varchar</c> <c>'ae'</c> (probed 2026-12-26 against SQL Server 2025).
    /// </summary>
    internal Collation ForUnicodeStorage() => this.unicodeBody ?? this;

    /// <summary>
    /// How a sort orders two values this collation ties — nonzero only for the
    /// <c>Pref</c> names' <c>varchar</c> data, which puts an uppercase spelling
    /// ahead of a lowercase one at the first character they differ in while
    /// still treating the two as equal everywhere else (probed 2026-09-29
    /// against SQL Server 2025: <c>ORDER BY</c> over <c>a, A</c> is <c>A a</c>,
    /// <c>=</c>, <c>DISTINCT</c> and <c>MIN</c> see one value).
    /// </summary>
    internal virtual int PreferenceCompare(string x, string y) => 0;

    /// <summary>
    /// Whether every string starting with a run of ASCII letters and digits,
    /// under this collation's comparison and its <c>LIKE</c> matching alike,
    /// sorts at or after the run and before the run's successor — the run
    /// with its last letter or digit stepped on, a <c>z</c>, <c>Z</c> or
    /// <c>9</c> dropped and the one before it stepped instead (<c>Sm</c> →
    /// <c>Sn</c>, <c>Az</c> → <c>B</c>). That is what lets an index seek
    /// confine a <c>LIKE</c> to its literal prefix. It holds where those
    /// characters order alphabetically, digits apart, and no two of them weigh
    /// as one: the binary collations and the invariant-culture order the Latin1
    /// General and <c>SQL_</c> names share, and in no culture's own order,
    /// which may contract a pair (Danish <c>aa</c>, Hungarian <c>cs</c>, Czech
    /// <c>ch</c>).
    /// </summary>
    internal virtual bool SortsAsciiPrefixesTogether => false;

    /// <summary>
    /// Whether <see cref="SortsAsciiPrefixesTogether"/> reaches past a run's
    /// spaces and punctuation: every string starting with a run of printable
    /// ASCII that ends in a letter or digit, under this collation's comparison
    /// and its <c>LIKE</c> matching alike, sorts after the run with that last
    /// letter or digit stepped back and before it stepped on — the letter or
    /// digit before it stepped instead past a <c>z</c>, <c>Z</c> or <c>9</c>,
    /// whatever lies between dropped (<c>Smith, J</c> → <c>Smith, I</c> and
    /// <c>Smith, K</c>, <c>A-9</c> → <c>B</c>). It holds where whatever
    /// <c>LIKE</c> matches to a character of the run weighs as that character
    /// does in the order keys are sorted by: the binary collations, which
    /// match and order by code unit or byte, and the Latin1-General tables,
    /// which weigh every text by the table — never the invariant-culture
    /// order, which weighs an ASCII hyphen or apostrophe at the final level
    /// only and a fullwidth one, which <c>LIKE</c> matches to it, at the
    /// primary level.
    /// </summary>
    internal virtual bool SortsPrintableAsciiPrefixesTogether => false;

    /// <summary>
    /// Whether <c>CHAR(0)</c> is a character of its own here — the lowest
    /// weight, never ignored — as it is in <c>varchar</c> data under every
    /// non-binary <c>SQL_</c> collation, where a Windows collation and all
    /// Unicode data ignore it: <c>'a' + CHAR(0) + 'b'</c> sorts before
    /// <c>'ab'</c>, isn't <c>LIKE 'ab'</c>, and <c>CHARINDEX</c> /
    /// <c>REPLACE</c> find it (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal virtual bool WeightsNul => false;

    /// <summary>
    /// A comparison that weights <c>CHAR(0)</c> below every other character
    /// over one, <paramref name="compare"/>, that ignores it: the text between
    /// NULs compares piece by piece, and where one side runs out of pieces
    /// first it is the lower.
    /// </summary>
    private protected static int CompareNulWeighted(ReadOnlySpan<char> x, ReadOnlySpan<char> y, Func<string, string, int> compare)
    {
        while (true)
        {
            var xEnd = x.IndexOf('\0');
            var yEnd = y.IndexOf('\0');
            var piece = compare(new string(xEnd < 0 ? x : x[..xEnd]), new string(yEnd < 0 ? y : y[..yEnd]));
            if (piece != 0)
                return piece;
            if (xEnd < 0 || yEnd < 0)
                return xEnd < 0 ? (yEnd < 0 ? 0 : -1) : 1;
            x = x[(xEnd + 1)..];
            y = y[(yEnd + 1)..];
        }
    }

    /// <summary>
    /// True for collations whose name carries the <c>_SC_</c>
    /// (supplementary-character-aware) flag, or whose version implicitly
    /// implies it (v140+). Real SQL Server's text functions — <c>LEN</c>,
    /// <c>SUBSTRING</c>, <c>LEFT</c>, <c>RIGHT</c>, <c>CHARINDEX</c>,
    /// <c>PATINDEX</c>, <c>STUFF</c>, <c>REVERSE</c>, <c>UNICODE</c> —
    /// switch from UTF-16 code-unit semantics to Unicode-codepoint
    /// semantics when this flag is set.
    /// </summary>
    internal virtual bool IsSupplementaryCharacterAware => false;

    /// <summary>
    /// Whether <c>UNICODE</c> answers the whole of a supplementary character
    /// rather than its first half, and <c>TRANSLATE</c> of national text counts
    /// it once.
    /// </summary>
    internal virtual bool ReadsWholeCharacters => this.IsSupplementaryCharacterAware;

    /// <summary>
    /// Whether <c>CHECKSUM</c> folds national text by the version 100 table of
    /// weights rather than the unversioned one, null where it goes by neither.
    /// </summary>
    internal virtual bool? ChecksumsByVersion100 => null;

    /// <summary>
    /// The byte encoding the storage layer uses when this collation is
    /// pinned on a <c>varchar</c> / <c>char</c> column: the collation's own
    /// ANSI code page (CP1252 for the Latin1 families, CP1254 for Turkish,
    /// CP932 for Japanese, …), or UTF-8 for the <c>*_UTF8</c> names. Read by
    /// <see cref="VarcharSqlType.Encode"/> / <see cref="VarcharSqlType.Decode"/>
    /// / <see cref="VarcharSqlType.GetVariableByteCount"/> and the equivalent
    /// <see cref="CharSqlType"/> entry points; not consulted by nvarchar /
    /// nchar (UTF-16 storage is fixed).
    /// <para>Only meaningful when <see cref="AnsiCodePage"/> is non-zero — a
    /// Unicode-only collation never reaches a char-family type, because
    /// <see cref="RejectIfUnicodeOnly"/> gates every such construction with
    /// Msg 459.</para>
    /// </summary>
    internal abstract Encoding StorageEncoding { get; }

    /// <summary>
    /// The collation's ANSI code page — what <c>COLLATIONPROPERTY(name,
    /// 'CodePage')</c> reports — or <c>0</c> for the Windows collations that
    /// real SQL Server supports on Unicode data types only (Assamese, Bengali,
    /// Divehi, Indic_General, Khmer, Lao, Maltese, Maori, Nepali, Pashto,
    /// Syriac, Tibetan). <c>*_UTF8</c> names report 65001.
    /// </summary>
    internal abstract int AnsiCodePage { get; }

    /// <summary>
    /// Raises Msg 459 when a collation with no ANSI code page is applied to
    /// <c>char</c> / <c>varchar</c> / <c>text</c>, matching real SQL Server's
    /// batch-aborting rejection. Called from the char-family type factories,
    /// which is the one chokepoint every such pairing passes through, so
    /// <see cref="StorageEncoding"/> downstream is always code-page-bearing.
    /// </summary>
    internal void RejectIfUnicodeOnly()
    {
        if (this.AnsiCodePage == 0)
            throw SimulatedSqlException.CollationIsUnicodeOnly(this.Name);
    }

    /// <summary>
    /// Returns the encoder for <paramref name="codePage"/>, configured to match
    /// SQL Server's lossy narrowing: a character the code page
    /// lacks takes Windows' best-fit mapping where it has one (<c>Ā</c> →
    /// <c>A</c>, <c>ł</c> → <c>l</c>, probe-confirmed 2026-09-23) — the
    /// code-page encodings' own default fallback carries the same tables — and
    /// otherwise becomes <c>?</c> rather than throwing, the double-byte code
    /// pages with fewer fits than the others. UTF-8 lacks only half of a pair standing
    /// alone, which becomes U+FFFD (probed 2026-12-31). Instances are interned per code page
    /// because <see cref="Encoding.GetEncoding(int, EncoderFallback, DecoderFallback)"/>
    /// allocates a fresh wrapper per call and the encoder sits on the row
    /// encode/decode path.
    /// </summary>
    internal static Encoding AnsiEncoding(int codePage) =>
        codePage == 1252
            ? CharSqlType.Cp1252Encoder
            : codePage == 65001
            ? Encoding.UTF8
            : ansiEncodings.GetOrAdd(codePage, static cp => WindowsBestFitFallback.Wrap(Encoding.GetEncoding(cp)));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, Encoding> ansiEncodings = new();

    /// <summary>
    /// Clips <paramref name="value"/> to the longest prefix whose encoded form
    /// fits <paramref name="maxBytes"/>, never splitting a character. This is
    /// what a <c>varchar(N)</c> budget means: <c>N</c> counts bytes, so under a
    /// multi-byte code page fewer characters fit than <c>N</c> (probe-confirmed
    /// real: <c>CAST</c> of five CP932 kana to <c>varchar(5)</c> yields two
    /// kana / four bytes, and the same overflow into a column reports
    /// <c>'こん'</c> as Msg 2628's truncated value).
    /// <para>Single-byte code pages take the <c>value.Length</c> fast path,
    /// which is every call under the default collation.</para>
    /// </summary>
    internal static string ClipToByteBudget(string value, int maxBytes, Encoding encoding)
    {
        if (encoding.GetByteCount(value) <= maxBytes)
            return value;
        if (encoding.IsSingleByte)
            return value[..maxBytes];

        // Walk characters, accumulating encoded width, so the cut lands on a
        // character boundary. Surrogate pairs advance two code units at once —
        // splitting one would encode the halves as replacement characters —
        // and a variation selector goes with the character before it.
        var selectors = encoding.CodePage == 65001;
        var used = 0;
        var i = 0;
        while (i < value.Length)
        {
            var step = char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]) ? 2 : 1;
            if (selectors)
                step += SelectorAt(value, i + step);
            var width = encoding.GetByteCount(value.AsSpan(i, step));
            if (used + width > maxBytes)
                break;
            used += width;
            i += step;
        }

        return value[..i];
    }

    /// <summary>
    /// Reads the Unicode scalar at <paramref name="i"/>: a surrogate pair
    /// combines into one 32-bit code point (<paramref name="advance"/> = 2),
    /// otherwise the bare code unit (<paramref name="advance"/> = 1). Shared by
    /// the code-point-ordered binary bodies (pre-Bin2 positions 1+ and the
    /// UTF-8 body).
    /// </summary>
    private static int ScalarAt(string s, int i, out int advance)
    {
        var c = s[i];
        if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
        {
            advance = 2;
            return char.ConvertToUtf32(c, s[i + 1]);
        }

        advance = 1;
        return c;
    }

    /// <summary>
    /// Generic culture-driven collation. Pins a
    /// <see cref="CompareInfo"/> and a flag-derived
    /// <see cref="CompareOptions"/> set; routes <see cref="Compare"/> /
    /// <see cref="Equals"/> / <see cref="GetHashCode"/> through them.
    /// Hyphen and apostrophe get the two-pass minimal-weight treatment in
    /// <see cref="Compare"/> (sort as if absent at the primary level, break
    /// ties only against an otherwise-identical neighbor); every other symbol
    /// keeps its real primary weight and sorts ahead of digits and letters.
    /// Probe-confirmed identical across the SQL_*, Windows, and locale
    /// families on SQL Server 2025 — see <c>docs/collations.md</c>.
    /// </summary>
    internal sealed class CultureCollation : Collation
    {
        private readonly string name;

        private readonly string description;

        private readonly bool caseSensitive;

        private readonly CompareInfo compareInfo;

        private readonly CompareOptions equalityOptions;

        private readonly Encoding storageEncoding;

        private readonly int ansiCodePage;

        private readonly bool isSupplementaryCharacterAware;

        private readonly SurrogateMatching surrogateMatching;

        private readonly bool weightsNul;

        // The Pref names' varchar data: equal under the collation, ordered
        // uppercase first by a sort's final tiebreak (see PreferenceCompare).
        private readonly bool prefersUppercase;

        private readonly CultureCollation? varcharBody;

        // The name's version (80 for an unversioned one), which decides the
        // characters real gives no weight.
        private readonly int version;

        private WeightlessCharacters? weightless;

        // The name's prefix, whose digraph letters it has.
        private readonly string family;

        // The family whose primary order ships as a table (see CjkPrimaryOrder),
        // resolved on first comparison.
        private readonly string? primaryFamily;

        private readonly int? primaryVersion;

        private CjkPrimaryOrder? primaryOrder;

        private volatile bool primaryResolved;

        // weightsNul builds the sibling a SQL_ name's varchar data takes,
        // which weights CHAR(0) (see WeightsNul).
        internal CultureCollation(string name, string description, string cultureName, bool caseSensitive, bool accentInsensitive, bool kanaTypeSensitive, bool widthSensitive, Encoding storageEncoding, int ansiCodePage, bool isSupplementaryCharacterAware, SurrogateMatching surrogateMatching, int version, bool weightsNul = false, string? primaryFamily = null, int? primaryVersion = null, string family = "")
        {
            this.family = family;
            this.prefersUppercase = weightsNul && !caseSensitive && name.Contains("_Pref_", StringComparison.OrdinalIgnoreCase);
            this.primaryFamily = primaryFamily;
            this.primaryVersion = primaryVersion;
            this.name = name;
            this.weightsNul = weightsNul;
            if (!weightsNul && name.StartsWith("SQL_", StringComparison.OrdinalIgnoreCase))
                this.varcharBody = new CultureCollation(name, description, cultureName, caseSensitive, accentInsensitive, kanaTypeSensitive, widthSensitive, storageEncoding, ansiCodePage, isSupplementaryCharacterAware, surrogateMatching, version, weightsNul: true, primaryFamily, primaryVersion, family);
            this.version = version;
            this.surrogateMatching = surrogateMatching;
            this.description = description;
            this.caseSensitive = caseSensitive;
            this.compareInfo = CultureInfo.GetCultureInfo(cultureName).CompareInfo;
            this.storageEncoding = storageEncoding;
            this.ansiCodePage = ansiCodePage;
            this.isSupplementaryCharacterAware = isSupplementaryCharacterAware;
            var baseOpts = caseSensitive
                ? CompareOptions.None
                : CompareOptions.IgnoreCase;
            // The _KS_ / _WS_ suffixes flip kanatype / width to *sensitive*.
            // Without them, SQL Server's "*_CI_AS" / "*_CS_AS" semantics
            // ignore both — full-width katakana / hiragana / half-width
            // katakana of the same logical character compare equal.
            if (!kanaTypeSensitive) baseOpts |= CompareOptions.IgnoreKanaType;
            if (!widthSensitive) baseOpts |= CompareOptions.IgnoreWidth;
            // The _AI_ suffix folds diacritics: `N'café' = N'cafe'` is true
            // under Latin1_General_CI_AI on real, and so are its DISTINCT
            // grouping, its ORDER BY tie and its LIKE match.
            if (accentInsensitive) baseOpts |= CompareOptions.IgnoreNonSpace;
            this.equalityOptions = baseOpts;
        }

        public override string Name => this.name;

        public override string Description => this.description;

        public override bool CaseSensitive => this.caseSensitive;

        /// <summary>Whether the name weighs diacritics — an <c>_AS</c> name, not an <c>_AI</c> one.</summary>
        internal bool AccentSensitive => (this.equalityOptions & CompareOptions.IgnoreNonSpace) == 0;

        internal override Encoding StorageEncoding => this.storageEncoding;

        internal override int AnsiCodePage => this.ansiCodePage;

        internal override bool IsSupplementaryCharacterAware => this.isSupplementaryCharacterAware;

        internal override (CompareInfo Info, CompareOptions Options)? LinguisticMatching =>
            (this.compareInfo, this.equalityOptions);

        internal override SurrogateMatching SurrogateMatching => this.surrogateMatching;

        internal override bool WeightsNul => this.weightsNul;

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

        internal override Collation ForVarcharStorage() => this.varcharBody ?? this;

        internal override bool SortsAsciiPrefixesTogether => this.compareInfo.Name.Length == 0 && this.primaryFamily is null;

        // Every name weighs what its language doesn't tailor by one table
        // (probed 2026-12-31 against SQL Server 2025, 22 words under 131 names).
        internal override bool? ChecksumsByVersion100 => this.version >= 100;

        internal override WeightlessCharacters Weightless =>
            this.weightless ??= WeightlessCharacters.For(this.version, this.compareInfo, this.equalityOptions, this.family);

        public override int Compare(string? x, string? y)
        {
            if (x is null)
                return y is null ? 0 : -1;
            if (y is null)
                return 1;
            if (this.weightsNul && (x.Contains('\0', StringComparison.Ordinal) || y.Contains('\0', StringComparison.Ordinal)))
                return CompareNulWeighted(x, y, this.CompareIgnoringNul);
            return this.CompareIgnoringNul(x, y);
        }

        private int CompareIgnoringNul(string x, string y)
        {
            // Hyphen and apostrophe are the two marks SQL Server's collations
            // weight only at a final level: at the primary level they sort as
            // if absent (so "co-op" ranks beside "coop", "'Aiea" beside
            // "Aiea"), while every other symbol keeps a real primary weight
            // that sorts ahead of digits and letters. .NET exposes neither
            // knob granularly — IgnoreSymbols drops *all* punctuation, the
            // default keeps it all — so the minimal marks are stripped for the
            // primary pass and consulted only to break an otherwise-exact tie.
            // The characters CompareInfo ignores where real weighs them join
            // the two, and the ones real ignores where CompareInfo weighs them
            // are removed first (see WeightlessCharacters).
            var weightless = this.Weightless;
            int result;
            if (!weightless.IsSpecial(x) && !weightless.IsSpecial(y))
            {
                result = this.compareInfo.Compare(x, y, this.equalityOptions);
            }
            else
            {
                const int OnStack = 64, Room = WeightlessCharacters.RoomPerCharacter;
                var roomForX = x.Length <= OnStack ? stackalloc char[x.Length * 2 * Room] : new char[x.Length * 2 * Room];
                var roomForY = y.Length <= OnStack ? stackalloc char[y.Length * 2 * Room] : new char[y.Length * 2 * Room];
                // A space with only weightless characters behind it pads.
                var weighedX = weightless.AsWeighed(x, roomForX[(x.Length * Room)..]).TrimEnd(' ');
                var weighedY = weightless.AsWeighed(y, roomForY[(y.Length * Room)..]).TrimEnd(' ');
                var primary = this.compareInfo.Compare(weightless.StripMinimal(weighedX, roomForX), weightless.StripMinimal(weighedY, roomForY), this.equalityOptions);
                result = primary != 0 ? primary : weightless.MinimalTiebreak(weighedX, weighedY);
            }

            // An East Asian family orders by real's own primary table, whatever
            // the text is, or the two orders would disagree over what lies
            // between; CompareInfo keeps equality and breaks the ties below the
            // primary level.
            if (result == 0 || this.primaryFamily is null || (CjkPrimaryOrder.IsPlain(x) && CjkPrimaryOrder.IsPlain(y)))
                return result;
            if (!this.primaryResolved)
            {
                this.primaryOrder = CjkPrimaryOrder.For(this.primaryFamily, this.primaryVersion);
                this.primaryResolved = true;
            }

            var table = this.primaryOrder?.ComparePrimary(weightless.WithLigaturesSpelled(x), weightless.WithLigaturesSpelled(y), weightless) ?? 0;
            return table != 0 ? table : result;
        }

        public override bool Equals(string? x, string? y)
        {
            if (x is null)
                return y is null;
            if (y is null)
                return false;
            // Identical text is equal under any collation; the common
            // identifier match skips the ICU compare.
            if (string.Equals(x, y, StringComparison.Ordinal))
                return true;
            if (this.weightsNul && (x.Contains('\0', StringComparison.Ordinal) || y.Contains('\0', StringComparison.Ordinal)))
                return CompareNulWeighted(x, y, this.CompareIgnoringNul) == 0;
            var weightless = this.Weightless;
            return !weightless.IsSpecial(x) && !weightless.IsSpecial(y)
                ? this.compareInfo.Compare(x, y, this.equalityOptions) == 0
                : this.CompareIgnoringNul(x, y) == 0;
        }

        // A minimal-weight character CompareInfo ignores is left in: two
        // strings differing only there hash alike and compare unequal, which
        // the contract allows.
        public override int GetHashCode(string obj)
        {
            var weighed = this.Weightless.AsWeighed(obj, obj.Length <= 128 ? stackalloc char[obj.Length * WeightlessCharacters.RoomPerCharacter] : new char[obj.Length * WeightlessCharacters.RoomPerCharacter]).TrimEnd(' ');
            if (!this.weightsNul || !weighed.Contains('\0'))
                return this.compareInfo.GetHashCode(weighed, this.equalityOptions);
            var hash = new HashCode();
            foreach (var range in weighed.Split('\0'))
                hash.Add(this.compareInfo.GetHashCode(weighed[range], this.equalityOptions));
            return hash.ToHashCode();
        }
    }

    /// <summary>
    /// Orders two code-unit or byte runs the way a binary collation compares
    /// strings: unit by unit, the shorter padded with spaces — 'a' + CHAR(31)
    /// sorts before 'a' under every binary collation's varchar data (probed
    /// 2026-10-02 against SQL Server 2025).
    /// </summary>
    private static int PaddedCompare<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, T space)
        where T : IComparable<T>
    {
        var shared = Math.Min(x.Length, y.Length);
        var prefix = x[..shared].SequenceCompareTo(y[..shared]);
        if (prefix != 0 || x.Length == y.Length)
            return prefix;
        var longer = x.Length > y.Length ? x[shared..] : y[shared..];
        foreach (var unit in longer)
        {
            var order = unit.CompareTo(space);
            if (order != 0)
                return x.Length > y.Length ? order : -order;
        }
        return 0;
    }

    /// <summary>
    /// Generic binary collation. Models both the pre-2005 <c>_BIN</c> form
    /// (position-0 code-unit, position-1+ code-point) and the modern
    /// <c>_BIN2</c> form (pure UTF-16 code-unit ordinal). Substitutes a
    /// CP1252- or UTF-8-byte-aware sibling on varchar / char columns so the
    /// storage-encoding-specific byte order drives compare instead of
    /// UTF-16 code points.
    /// </summary>
    internal sealed class BinaryCollationBody : Collation
    {
        private readonly string name;

        private readonly string description;

        private readonly bool preBin2;

        private readonly Encoding storageEncoding;

        private readonly int ansiCodePage;

        private readonly Collation varcharBody;

        internal BinaryCollationBody(string name, string description, bool preBin2, Encoding storageEncoding, int ansiCodePage, Collation varcharBody)
        {
            this.name = name;
            this.description = description;
            this.preBin2 = preBin2;
            this.storageEncoding = storageEncoding;
            this.ansiCodePage = ansiCodePage;
            this.varcharBody = varcharBody;
        }

        public override string Name => this.name;

        public override string Description => this.description;

        public override bool CaseSensitive => true;

        internal override Encoding StorageEncoding => this.storageEncoding;

        internal override int AnsiCodePage => this.ansiCodePage;

        internal override Collation ForVarcharStorage() => this.varcharBody;

        internal override bool SortsAsciiPrefixesTogether => true;

        internal override bool SortsPrintableAsciiPrefixesTogether => true;

        // _BIN2 pads the shorter operand with spaces, so 'a' sorts after 'a' +
        // CHAR(31); the pre-BIN2 form doesn't for Unicode data (probed
        // 2026-10-02 against SQL Server 2025).
        public override int Compare(string? x, string? y) =>
            x is null
                ? (y is null ? 0 : -1)
                : y is null ? 1 : this.preBin2 ? ComparePreBin2(x, y) : PaddedCompare<char>(x, y, ' ');

        public override bool Equals(string? x, string? y) =>
            StringComparer.Ordinal.Equals(x, y);

        public override int GetHashCode(string obj) =>
            StringComparer.Ordinal.GetHashCode(obj);

        /// <summary>
        /// Pre-Bin2 (Latin1_General_BIN era) compare: position 0 reads as a
        /// 16-bit code unit (matches Bin2 at that position); the rest compares
        /// byte by byte in storage order, little-endian, so the low byte of a
        /// unit outranks its high byte — N'aĀ' &lt; N'aA' and N'aŒ' &lt; N'aÉ',
        /// while N'Œ' &gt; N'É' (probed 2026-10-02 against SQL Server 2025).
        /// Applies uniformly to every <c>_BIN</c>-suffixed name regardless of
        /// locale or version.
        /// </summary>
        private static int ComparePreBin2(string x, string y)
        {
            if (x.Length == 0 || y.Length == 0)
                return x.Length.CompareTo(y.Length);
            if (x[0] != y[0])
                return x[0].CompareTo(y[0]);
            var shared = Math.Min(x.Length, y.Length);
            for (var i = 1; i < shared; i++)
            {
                var swappedX = (ushort)((x[i] << 8) | (x[i] >> 8));
                var swappedY = (ushort)((y[i] << 8) | (y[i] >> 8));
                if (swappedX != swappedY)
                    return swappedX.CompareTo(swappedY);
            }
            return x.Length.CompareTo(y.Length);
        }
    }

    /// <summary>
    /// ANSI-byte body for binary collations when pinned on a varchar /
    /// char column (non-UTF8 family). Encodes each operand to the collation's
    /// own code page then byte-compares — matches real SQL Server's BIN /
    /// BIN2 varchar sort and equality, where the ordering is over stored
    /// bytes and so follows the code page (CP1252 for Latin1_General_BIN2,
    /// CP932 for Japanese_BIN2, …). <see cref="Name"/> is shared with the
    /// nvarchar-bodied sibling so catalog views report one collation name;
    /// <see cref="Resolve(SqlType, SqlType)"/> treats them as the same
    /// collation for cross-operand coercibility.
    /// </summary>
    internal sealed class AnsiBinaryCollation : Collation
    {
        private readonly string name;

        private readonly string description;

        private readonly Encoding encoding;

        private readonly int ansiCodePage;

        internal AnsiBinaryCollation(string name, string description, Encoding encoding, int ansiCodePage)
        {
            this.name = name;
            this.description = description;
            this.encoding = encoding;
            this.ansiCodePage = ansiCodePage;
        }

        public override string Name => this.name;

        public override string Description => this.description;

        public override bool CaseSensitive => true;

        internal override Encoding StorageEncoding => this.encoding;

        internal override int AnsiCodePage => this.ansiCodePage;

        internal override bool SortsAsciiPrefixesTogether => true;

        internal override bool SortsPrintableAsciiPrefixesTogether => true;

        public override int Compare(string? x, string? y) =>
            x is null
                ? (y is null ? 0 : -1)
                : y is null ? 1 : this.CompareBytes(x, y);

        public override bool Equals(string? x, string? y) =>
            x is null
                ? y is null
                : y is not null && this.EncodedEqual(x, y);

        private bool EncodedEqual(string x, string y)
        {
            var xCount = this.encoding.GetByteCount(x);
            var yCount = this.encoding.GetByteCount(y);
            if (xCount != yCount)
                return false;
            var xBuffer = xCount <= 256 ? stackalloc byte[xCount] : new byte[xCount];
            var yBuffer = yCount <= 256 ? stackalloc byte[yCount] : new byte[yCount];
            return xBuffer[..this.encoding.GetBytes(x, xBuffer)].SequenceEqual(yBuffer[..this.encoding.GetBytes(y, yBuffer)]);
        }

        public override int GetHashCode(string obj)
        {
            // Sized by GetByteCount rather than char count: the DBCS code
            // pages (932 / 936 / 949 / 950) emit two bytes for most of their
            // repertoire, so a char-sized buffer would overflow.
            var byteCount = this.encoding.GetByteCount(obj);
            var buffer = byteCount <= 256 ? stackalloc byte[byteCount] : new byte[byteCount];
            var length = this.encoding.GetBytes(obj, buffer);
            var hash = default(HashCode);
            hash.AddBytes(buffer[..length]);
            return hash.ToHashCode();
        }

        private int CompareBytes(string x, string y)
        {
            var xCount = this.encoding.GetByteCount(x);
            var yCount = this.encoding.GetByteCount(y);
            var xBuffer = xCount <= 256 ? stackalloc byte[xCount] : new byte[xCount];
            var yBuffer = yCount <= 256 ? stackalloc byte[yCount] : new byte[yCount];
            var xLength = this.encoding.GetBytes(x, xBuffer);
            var yLength = this.encoding.GetBytes(y, yBuffer);
            return PaddedCompare<byte>(xBuffer[..xLength], yBuffer[..yLength], (byte)' ');
        }
    }

    /// <summary>
    /// Codepoint-order body for <c>_BIN2_UTF8</c>-suffixed binary collations
    /// when pinned on a varchar / char column. Walks both operands as
    /// Unicode scalars (surrogate pairs combine into 32-bit codepoints
    /// before comparing), which equals UTF-8 byte order. <see cref="Name"/>
    /// is shared with the nvarchar-bodied sibling so catalog views report
    /// one collation name.
    /// </summary>
    internal sealed class Utf8CodepointBinaryCollation : Collation
    {
        private readonly string name;

        private readonly string description;

        internal Utf8CodepointBinaryCollation(string name, string description)
        {
            this.name = name;
            this.description = description;
        }

        public override string Name => this.name;

        public override string Description => this.description;

        public override bool CaseSensitive => true;

        internal override Encoding StorageEncoding => Encoding.UTF8;

        internal override int AnsiCodePage => 65001;

        // Its data is counted in characters, though the same name's nvarchar
        // data is in code units, and UNICODE reads half of one (probed
        // 2026-12-31 against SQL Server 2025).
        internal override bool IsSupplementaryCharacterAware => true;

        internal override bool ReadsWholeCharacters => false;

        internal override SurrogateMatching SurrogateMatching => SurrogateMatching.CodePoint;

        public override int Compare(string? x, string? y)
        {
            if (x is null) return y is null ? 0 : -1;
            if (y is null) return 1;
            var xIdx = 0;
            var yIdx = 0;
            while (xIdx < x.Length && yIdx < y.Length)
            {
                var xCp = ScalarAt(x, xIdx, out var xAdv);
                var yCp = ScalarAt(y, yIdx, out var yAdv);
                if (xCp != yCp) return xCp.CompareTo(yCp);
                xIdx += xAdv;
                yIdx += yAdv;
            }
            // The shorter operand is padded with spaces, so a control
            // character after a shared prefix sorts first (code points
            // below the space order as the units do).
            return PaddedCompare<char>(x.AsSpan(xIdx), y.AsSpan(yIdx), ' ');
        }

        public override bool Equals(string? x, string? y) =>
            string.Equals(x, y, StringComparison.Ordinal);

        public override int GetHashCode(string obj)
        {
            var bytes = Encoding.UTF8.GetBytes(obj);
            var hash = default(HashCode);
            hash.AddBytes(bytes);
            return hash.ToHashCode();
        }
    }
}
