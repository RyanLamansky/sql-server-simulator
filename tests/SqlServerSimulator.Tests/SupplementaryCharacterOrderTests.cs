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
    public void Utf8Data_CountsCharacters() => AreEqual("2 5 240 2 5 240", new Simulation().ExecuteScalar("""
        declare @t table (a varchar(20) collate Latin1_General_100_CI_AS_SC_UTF8, b varchar(20) collate Latin1_General_100_BIN2_UTF8);
        insert @t values (N'😀x', N'😀x');
        select concat_ws(' ', len(a), datalength(a), ascii(a), len(b), datalength(b), ascii(b)) from @t
        """));
}
