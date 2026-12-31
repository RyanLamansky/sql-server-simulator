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
}
