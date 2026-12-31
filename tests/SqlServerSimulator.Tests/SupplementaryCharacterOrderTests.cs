using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Where characters past the BMP, emoji above all, stand among others, and
/// where <c>PATINDEX</c> finds what follows a character weighing nothing.
/// Every expected value was read off SQL Server 2025 on 2026-12-31.
/// </summary>
[TestClass]
public sealed class SupplementaryCharacterOrderTests
{
    /// <summary>By code point, above every alphabet and below the ideographs; an unversioned name weighs none, so they come before all else.</summary>
    [TestMethod]
    [DataRow("Latin1_General_100_CI_AS", "- 1 a z я 𝒜 👍 👍🏽 😀 😁 🚀 한 日 𠀀")]
    [DataRow("Latin1_General_100_CI_AS_SC", "- 1 a z я 𝒜 👍 👍🏽 😀 😁 🚀 한 日 𠀀")]
    [DataRow("Latin1_General_100_CI_AS_SC_UTF8", "- 1 a z я 𝒜 👍 👍🏽 😀 😁 🚀 한 日 𠀀")]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "😀 😁 🚀 𠀀 𝒜 👍 👍🏽 - 1 a z я 한 日")]
    public void Order(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        "declare @c table (id int identity, u nvarchar(9)); insert @c values (N'a'), (N'1'), (N'😀'), (N'z'), (N'日'), (N'😁'), (N'-'), (N'🚀'), (N'𠀀'), (N'𝒜'), (N'я'), (N'👍'), (N'👍🏽'), (N'한'); "
        + $"select string_agg(u, N' ') within group (order by {(collation.EndsWith("UTF8", StringComparison.Ordinal) ? $"convert(varchar(20), u collate {collation})" : $"u collate {collation}")}, id) from @c"));

    [TestMethod]
    [DataRow("Finnish_Swedish_100_CI_AS")]
    [DataRow("French_100_CI_AS")]
    [DataRow("Latin1_General_100_CS_AS_KS_WS_SC")]
    public void Order_UnderANationalName(string collation) => AreEqual("- 1 a z я 𝒜 👍 😀 🚀", new Simulation().ExecuteScalar(
        "declare @c table (id int identity, u nvarchar(9)); insert @c values (N'a'), (N'1'), (N'😀'), (N'z'), (N'-'), (N'🚀'), (N'𝒜'), (N'я'), (N'👍'); "
        + $"select string_agg(u, N' ') within group (order by u collate {collation}, id) from @c"));

    /// <summary>One is equal to itself alone, whatever it is a form of, save under an unversioned name, which knows none.</summary>
    [TestMethod]
    [DataRow("Latin1_General_100_CI_AS", "0001")]
    [DataRow("Latin1_General_100_CI_AI_SC", "0001")]
    [DataRow("French_100_CI_AS", "0001")]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "0111")]
    public void Equality(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        $"select concat(iif(N'𝒜' = N'A' collate {collation}, 1, 0), iif(N'😀' = N'😁' collate {collation}, 1, 0), iif(N'x😀' = N'x' collate {collation}, 1, 0), iif(N'😀' = N'😀' collate {collation}, 1, 0))"));

    /// <summary>
    /// <c>REPLACE</c> leaves what weighs nothing after a match where it is, an
    /// emoji under the default collation above all, and takes an accent an
    /// accent-insensitive name folds.
    /// </summary>
    [TestMethod]
    [DataRow("replace(N'Zoë 😀 loves', N' ', N'_')", "Zoë_😀_loves")]
    [DataRow("replace(N'x, 🎉, y', N', ', N'|')", "x|🎉|y")]
    [DataRow("replace(N'a😀b😀c', N'b', N'x')", "a😀x😀c")]
    [DataRow("replace(N'😀a', N'a', N'x')", "😀x")]
    [DataRow("replace(N'Hi😀!' collate Latin1_General_CI_AS, N'i', N'o')", "Ho😀!")]
    [DataRow("replace(N'Hi😀!' collate Latin1_General_100_CI_AS_SC, N'i', N'o')", "Ho😀!")]
    [DataRow("replace(N'Hi😀!' collate Finnish_Swedish_CI_AS, N'i', N'o')", "Ho😀!")]
    [DataRow("cast(len(replace(N'❤' + nchar(0xFE0F) + N'b', N'❤', N'x')) as nvarchar)", "3")]
    [DataRow("cast(len(replace(N'❤' + nchar(0xFE0F) + N'b', N'❤' + nchar(0xFE0F), N'x')) as nvarchar)", "2")]
    [DataRow("cast(len(replace(N'a' + nchar(0x200D) + N'b' collate Latin1_General_100_CI_AS, N'a', N'x')) as nvarchar)", "3")]
    [DataRow("cast(len(replace(N'a' + nchar(0x301) + N'b' collate Latin1_General_100_CI_AI, N'a', N'x')) as nvarchar)", "2")]
    [DataRow("cast(len(replace(N'a' + nchar(0xDB40) + nchar(0xDC67) + N'z' collate Latin1_General_100_CI_AS_SC, N'a', N'x')) as nvarchar)", "2")]
    [DataRow("cast(len(replace(N'a' + nchar(0xDB40) + nchar(0xDC67) + N'z' collate Finnish_Swedish_100_CI_AS, N'a', N'x')) as nvarchar)", "4")]
    public void Replace_KeepsWhatFollowsAMatch(string expression, string expected) => AreEqual(expected, new Simulation().ExecuteScalar($"select {expression}"));

    /// <summary>Real weighs each half of a pair by itself, the first halves of the planes 3 to 14 not at all.</summary>
    [TestMethod]
    [DataRow("Latin1_General_100_CI_AS")]
    [DataRow("Finnish_Swedish_100_CI_AS")]
    public void AHalf_WeighsByItself(string collation)
    {
        var sim = new Simulation();
        AreEqual("z e000 10000 d83d 1f600 1ffff 30000 dc00 30001 dfff d840 20000 db80 f0000", sim.ExecuteScalar(
            "select string_agg(n, ' ') within group (order by s collate " + collation + ", i) from (values (1, '1ffff', nchar(0xD83F) + nchar(0xDFFF)), (2, '20000', nchar(0xD840) + nchar(0xDC00)), (3, '30000', nchar(0xD880) + nchar(0xDC00)), "
            + "(4, '30001', nchar(0xD880) + nchar(0xDC01)), (5, 'dc00', nchar(0xDC00)), (6, 'dfff', nchar(0xDFFF)), (7, 'd83d', nchar(0xD83D)), (8, 'd840', nchar(0xD840)), (9, 'db80', nchar(0xDB80)), (10, 'z', N'z'), "
            + "(11, '10000', nchar(0xD800) + nchar(0xDC00)), (12, '1f600', nchar(0xD83D) + nchar(0xDE00)), (13, 'e000', nchar(0xE000)), (14, 'f0000', nchar(0xDB80) + nchar(0xDC00))) v (i, n, s)"));
        AreEqual("1100", sim.ExecuteScalar(
            $"select concat(iif(nchar(0xD880) + nchar(0xDC00) = nchar(0xD8C0) + nchar(0xDC00) collate {collation}, 1, 0), iif(nchar(0xD880) + nchar(0xDC00) = nchar(0xDC00) collate {collation}, 1, 0), "
            + $"iif(nchar(0xD83D) = N'' collate {collation}, 1, 0), iif(nchar(0xD800) + nchar(0xDC00) = nchar(0xE000) + nchar(0xE400) collate {collation}, 1, 0))"));
    }

    /// <summary>An ideograph the collation's version doesn't know weighs nothing.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", 0x3400, "1")]
    [DataRow("Latin1_General_CI_AS", 0x3400, "1")]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", 0x65E5, "0")]
    [DataRow("Latin1_General_100_CI_AS", 0x3400, "0")]
    [DataRow("Latin1_General_100_CI_AS", 0xFA2E, "1")]
    public void AnUnknownIdeograph(string collation, int unit, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"select cast(iif(N'a' + nchar({unit}) = N'a' collate {collation}, 1, 0) as varchar)"));

    /// <summary>What weighs nothing matches with the character after it, whose position is the answer, save for a pattern that starts with a literal.</summary>
    [TestMethod]
    [DataRow("Latin1_General_CI_AS", "3 1 3 3 3 1")]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "3 1 3 3 3 1")]
    [DataRow("Latin1_General_100_CI_AS", "3 0 3 3 1 1")]
    [DataRow("Latin1_General_100_CI_AS_SC", "2 0 2 2 1 1")]
    [DataRow("Latin1_General_100_BIN2_UTF8", "2 0 2 2 1 1")]
    public void PatIndexPastAnEmoji(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        $"select concat_ws(' ', patindex(N'%b%', N'😀b' collate {collation}), patindex(N'b%', N'😀b' collate {collation}), patindex(N'%b', N'😀b' collate {collation}), patindex(N'%[b]%', N'😀b' collate {collation}), patindex(N'_%', N'😀b' collate {collation}), patindex(N'%', N'😀b' collate {collation}))"));

    [TestMethod]
    [DataRow("nchar(888) + N'b'", "%b%", 2)]
    [DataRow("nchar(888) + nchar(888) + N'b'", "%b%", 3)]
    [DataRow("N'a' + nchar(888) + N'b'", "%b%", 3)]
    [DataRow("nchar(888) + N'b'", "b%", 1)]
    [DataRow("nchar(888) + N'b'", "_%", 2)]
    [DataRow("nchar(0) + N'b'", "%b%", 2)]
    [DataRow("nchar(888)", "%", 1)]
    public void PatIndexPastWhatWeighsNothing(string subject, string pattern, int expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"select patindex(N'{pattern}', ({subject}) collate Latin1_General_100_CI_AS)"));

    /// <summary>UTF-8 data is counted in characters under a binary name too, and <c>ASCII</c> is its first byte.</summary>
    [TestMethod]
    public void Utf8Data_CountsCharacters() => AreEqual("2 5 240 2 5 240 128512 55357 1 0", new Simulation().ExecuteScalar("""
        declare @t table (a varchar(20) collate Latin1_General_100_CI_AS_SC_UTF8, b varchar(20) collate Latin1_General_100_BIN2_UTF8);
        insert @t values (N'😀x', N'😀x');
        select concat_ws(' ', len(a), datalength(a), ascii(a), len(b), datalength(b), ascii(b), unicode(a), unicode(b), iif(b like '_x', 1, 0), iif(b like '__x', 1, 0)) from @t
        """));

    /// <summary>National text beside UTF-8 data under a binary collation is read in code units.</summary>
    [TestMethod]
    public void Translate_CountsCharactersOfUtf8DataAlone() => AreEqual("ayzb xyz", new Simulation().ExecuteScalar("""
        declare @t table (v varchar(20) collate Latin1_General_100_BIN2_UTF8);
        insert @t values (N'a😀b');
        select concat(translate(v, N'😀', N'yz'), ' ', translate(v, v, 'xyz')) from @t
        """));

    /// <summary>Under a name that isn't supplementary-character-aware a search finds half of a pair, and a match begins where its needle first weighs something.</summary>
    [TestMethod]
    [DataRow("Latin1_General_100_CI_AS", "2 3 2 1 3 0 3 4 4")]
    [DataRow("Finnish_Swedish_100_CI_AS", "2 3 2 1 3 0 3 4 4")]
    [DataRow("Latin1_General_100_CI_AS_SC", "0 0 2 0 0 0 3 4 3")]
    [DataRow("Latin1_General_CI_AS", "0 0 0 1 4 0 3 4 4")]
    public void ASearch_ByHalves(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar($"""
        declare @h nchar(1) = nchar(0xD83D), @l nchar(1) = nchar(0xDE00), @w nchar(1) = nchar(888);
        select concat_ws(' ', charindex(@h, N'a😀b' collate {collation}), charindex(@l, N'a😀b' collate {collation}), charindex(N'😀', N'a😀b' collate {collation}), charindex(N'a' + @h, N'a😀b' collate {collation}), charindex(@l + N'b', N'a😀b' collate {collation}),
          charindex(@w, N'a' + @w + N'b' collate {collation}), charindex(@w + N'b', N'a' + @w + N'b' collate {collation}), charindex(@w + N'b', N'a' + @w + @w + N'b' collate {collation}), charindex(N'b', N'a' + nchar(0xDB40) + nchar(0xDC67) + N'b' collate {collation}))
        """));

    /// <summary>What weighs nothing goes with a needle that ends in such a character, and some of it with any.</summary>
    [TestMethod]
    [DataRow("N'ab' + nchar(888) + nchar(888) + N'c'", "N'b' + nchar(888)", 4)]
    [DataRow("N'ab' + nchar(888) + nchar(888) + N'c'", "N'b'", 8)]
    [DataRow("N'a' + nchar(0x0E4C) + N'c'", "N'a'", 2)]
    [DataRow("N'a' + nchar(0x0DCA) + N'c' collate Latin1_General_100_CI_AS", "N'a'", 2)]
    [DataRow("N'a' + nchar(0x0DCA) + N'c'", "N'a'", 4)]
    public void Replace_TakesWhatGoesAlong(string text, string pattern, int bytes) =>
        AreEqual(bytes, new Simulation().ExecuteScalar($"select datalength(replace({text}, {pattern}, N''))"));

    /// <summary>A class holds what the collation takes for a character: a pair, each of its halves, or nothing.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "0 0 0 0 1 1 0")]
    [DataRow("Latin1_General_100_CI_AS", "0 1 1 1 1 1 1")]
    [DataRow("Finnish_Swedish_100_CI_AS", "0 1 1 1 1 1 1")]
    [DataRow("Latin1_General_100_CI_AS_SC", "1 1 0 0 1 1 1")]
    [DataRow("Latin1_General_BIN2", "0 1 1 1 1 1 1")]
    public void ALikeClass_OfEmoji(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        "select concat_ws(' ', " + string.Join(", ", new[] { "N'😀' like N'[😀]'", "N'a😀b' like N'%[😀]%'", "N'a😁b' like N'%[😀]%'", "N'😀' like N'[😀][😀]'", "N'c' like N'[^😀]'", "N'😀 ' like N'%[ ]'", "N'😎' like N'%[😎-😏]%'" }
            .Select(test => $"iif({test} collate {collation}, 1, 0)")) + ")"));

    /// <summary>In UTF-8 data a variation selector is part of the character before it, and half of a pair becomes U+FFFD.</summary>
    [TestMethod]
    public void Utf8Data_JoinsSelectors() => AreEqual("5 E29DA4EFB88F 61E29DA4EFB88F 62F09F918D 3 3 F09F918D62E29DA4EFB88F61 61 78 78EFBFBD79 6", new Simulation().ExecuteScalar($"""
        declare @t table (u varchar(40) collate Latin1_General_100_CI_AS_SC_UTF8, n nvarchar(40) collate Latin1_General_100_CI_AS_SC);
        insert @t values (N'a❤️b👍!', N'a❤️b👍!');
        select concat_ws(' ', len(u), {Hex("substring(u, 2, 1)")}, {Hex("left(u, 2)")}, {Hex("substring(u, 3, 2)")}, charindex('b', u), patindex(N'%b%', u), {Hex("reverse(left(u, 4))")}, {Hex("cast(u as varchar(5))")},
          {Hex("replace(cast(cast(N'❤️' as nvarchar(9)) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)), cast(cast(N'❤' as nvarchar(9)) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)), 'x')")},
          {Hex("cast(N'x' + nchar(0xD83D) + N'y' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9))")}, len(n)) from @t
        """));

    private static string Hex(string expression) => $"convert(varchar(90), cast({expression} as varbinary(40)), 2)";

    /// <summary>A cast keeps the last character whole under an <c>_SC</c> name, a variable and a MAX string don't.</summary>
    [TestMethod]
    public void ACast_KeepsACharacterWhole() => AreEqual("2 2 4 2 4 4 4 7998 8000", new Simulation().ExecuteScalar("""
        declare @s nvarchar(9) = N'a😀', @v nvarchar(2);
        set @v = @s collate Latin1_General_100_CI_AS_SC;
        select concat_ws(' ', datalength(cast(@s collate Latin1_General_100_CI_AS_SC as nvarchar(2))), datalength(cast(@s collate Latin1_General_100_CI_AS_SC as nchar(2))), datalength(cast(@s as nvarchar(2))),
          datalength(try_convert(nvarchar(2), @s collate Latin1_General_100_CI_AS_SC)), datalength(cast(cast(@s as nvarchar(max)) collate Latin1_General_100_CI_AS_SC as nvarchar(2))), datalength(@v),
          datalength(isnull(cast(null as nvarchar(2)), @s collate Latin1_General_100_CI_AS_SC)), datalength(replicate(N'a', 3999) + N'😀' collate Latin1_General_100_CI_AS_SC), datalength(replicate(N'a', 3999) + N'😀'))
        """));

    /// <summary>The 8,000 a <c>varchar</c> result is cut to are bytes.</summary>
    [TestMethod]
    public void AUtf8Result_IsCutAtItsBytes() => AreEqual("8000 8000 7998", new Simulation().ExecuteScalar("""
        declare @t table (e varchar(9) collate Latin1_General_100_CI_AS_SC_UTF8, l varchar(8000) collate Latin1_General_100_CI_AS_SC_UTF8);
        insert @t values (N'é', replicate(N'é', 4000));
        select concat_ws(' ', datalength(replicate(e, 5000)), datalength(l + 'abc'), datalength(replace(l, e, cast(N'日' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9))))) from @t
        """));

    /// <summary>An explicit collation on the pattern decides as one on the subject does.</summary>
    [TestMethod]
    public void PatIndex_ReadsThePatternsCollation() => AreEqual("0 3 3 5", new Simulation().ExecuteScalar(
        "select concat_ws(' ', patindex(N'%E%' collate Latin1_General_CS_AS, N'abcde'), patindex(N'%e%' collate Latin1_General_CI_AI, N'abé'), patindex(N'%b%' collate Latin1_General_100_CI_AS_SC, N'a😀b'), patindex(N'%E%', N'abcde'))"));

    /// <summary>XQuery counts characters, whatever the collation, and <c>CHECKSUM</c> passes over what weighs nothing.</summary>
    [TestMethod]
    public void XQueryAndChecksum() => AreEqual("2 é😀 b 1", new Simulation().ExecuteScalar("""
        declare @x xml = N'<a>😀b</a>', @y xml = N'<a>é😀b</a>';
        select concat_ws(' ', @x.value('string-length((/a)[1])', 'int'), @y.value('substring((/a)[1], 1, 2)', 'nvarchar(9)'), @y.value('substring((/a)[1], 3)', 'nvarchar(9)'), iif(checksum(N'Hi 😀!') = checksum(N'Hi !'), 1, 0))
        """));

    /// <summary>A needle that weighs nothing is found where the search begins, if what stands there weighs nothing either.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS")]
    [DataRow("Finnish_Swedish_CI_AS")]
    public void AWeightlessNeedle(string collation) => AreEqual("1 0 4 x hi hi 👍 1 1 1", new Simulation().ExecuteScalar(
        $"select concat_ws(' ', charindex(N'😀', N'👍 hi' collate {collation}), charindex(N'😀', N'hi 👍' collate {collation}), charindex(N'😀', N'hi 👍' collate {collation}, 4), replace(N'👍 hi' collate {collation}, N'😀', N'x'), "
        + $"replace(N'hi 👍' collate {collation}, N'😀', N'x'), iif(N'hi' like N'%😀' collate {collation}, 1, 0), iif(N'' like N'😀' collate {collation}, 1, 0), iif(N'hi' like N'😀%' collate {collation}, 1, 0))"));

    /// <summary>A space with only what weighs nothing behind it pads the string, in a comparison and in a hash.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS")]
    [DataRow("Finnish_Swedish_CI_AS")]
    [DataRow("French_CI_AS")]
    public void ASpaceBeforeWhatWeighsNothing_Pads(string collation) => AreEqual("1 2 2", new Simulation().ExecuteScalar(
        $"declare @t table (s nvarchar(9) collate {collation}); insert @t values (N'hi'), (N'hi 😀'), (N'hi x'); "
        + "select concat_ws(' ', (select count(*) from @t where s = N'hi 👍' and s <> N'hix' and len(s) = 2), (select count(distinct s) from @t), (select count(*) from @t a where s = N'hi'))"));

    /// <summary>A version 140 name counts a variation selector with the character before it in <c>nvarchar</c> too.</summary>
    [TestMethod]
    [DataRow("Japanese_XJIS_140_CI_AS", "2 4 2 2 0")]
    [DataRow("Latin1_General_100_CI_AS_SC", "3 2 3 3 2")]
    public void ASelector_InNationalData(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        $"select concat_ws(' ', len(N'❤️x' collate {collation}), datalength(left(N'❤️x' collate {collation}, 1)), charindex(N'x', N'❤️x' collate {collation}), patindex(N'%x%', N'❤️x' collate {collation}), datalength(cast(N'❤️x' collate {collation} as nvarchar(1))))"));

    /// <summary>A double-byte code page has best fits of its own.</summary>
    [TestMethod]
    [DataRow("Japanese_CI_AS", "5A6F6520633F733F3F82A9814A")]
    [DataRow("Chinese_PRC_CI_AS", "5A6F3F203FA8A13F3F3FA4AB3F")]
    [DataRow("Korean_Wansung_CI_AS", "5A6F6520A8CF3FA9AC3F3FAAAB3F")]
    [DataRow("Chinese_Taiwan_Stroke_CI_AS", "5A6F6520633F733F3F3F3F")]
    public void ABestFit_OfADoubleBytePage(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        $"select convert(varchar(90), cast(cast(N'Zoë ©Āß😀か' + nchar(0x3099) collate {collation} as varchar(40)) as varbinary(40)), 2)"));
}
