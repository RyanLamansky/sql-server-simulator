using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A letter a language writes with two characters is one character to every
/// search (probed 2026-12-31 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class DigraphLetterTests
{
    /// <summary>The first half found alone, the second, the two, <c>_</c> and <c>__</c> for them, a prefix and a class of the first, and whether they sort after every pair with it.</summary>
    [TestMethod]
    [DataRow("Czech_CI_AS", "ch", "0 0 2 1 0 0 0 1")]
    [DataRow("Slovak_100_CS_AS", "ch", "0 0 2 1 0 0 0 1")]
    [DataRow("Danish_Norwegian_CI_AS", "aa", "0 0 2 1 0 0 0 1")]
    [DataRow("Danish_Norwegian_CI_AI", "aa", "0 0 2 1 0 0 0 1")]
    [DataRow("Norwegian_100_CI_AS", "aa", "2 2 2 0 1 1 1 0")]
    [DataRow("Traditional_Spanish_CI_AS", "ll", "0 0 2 1 0 0 0 1")]
    [DataRow("Modern_Spanish_CI_AS", "ll", "2 2 2 0 1 1 1 0")]
    [DataRow("Hungarian_CI_AS", "cs", "0 0 2 1 0 0 0 1")]
    [DataRow("Hungarian_CI_AS", "dzs", "0 0 2 1 0 0 0 1")]
    [DataRow("Croatian_CI_AS", "lj", "0 0 2 1 0 0 0 1")]
    [DataRow("Serbian_Latin_100_CI_AS", "lj", "0 0 2 1 0 0 0 1")]
    [DataRow("Vietnamese_CI_AS", "ng", "4 0 2 1 0 0 0 1")]
    [DataRow("Albanian_100_CI_AS", "sh", "0 0 2 1 0 0 0 1")]
    [DataRow("Albanian_CI_AS", "sh", "2 3 2 0 1 1 1 0")]
    [DataRow("Latin1_General_CI_AS", "ch", "2 3 2 0 1 1 1 0")]
    public void ADigraph_IsOneCharacter(string collation, string letter, string expected)
    {
        var (first, last) = (letter[..1], letter[^1..]);
        AreEqual(expected, new Simulation().ExecuteScalar($"""
            declare @t table (s nvarchar(20) collate {collation}, index x (s)); insert @t values (N'B{letter}nx');
            select concat_ws(' ', charindex(N'{first}', s), charindex(N'{last}', s), charindex(N'{letter}', s), iif(s like N'B_nx', 1, 0), iif(s like N'B{new string('_', letter.Length)}nx', 1, 0), iif(s like N'B{first}%', 1, 0), iif(s like N'B[{first}]%', 1, 0), iif(s > N'B{first}z', 1, 0)) from @t
            """));
    }

    /// <summary>They are taken from the left, whatever their case but for a small letter before a capital.</summary>
    [TestMethod]
    public void ADigraph_ByCaseAndPlace() => AreEqual("1 1 1 0 1 0 1 4 Chata CHATA cHata 1", new Simulation().ExecuteScalar("""
        select concat_ws(' ', iif(N'Bchx' like N'B_x' collate Czech_CS_AS, 1, 0), iif(N'BChx' like N'B_x' collate Czech_CS_AS, 1, 0), iif(N'BCHx' like N'B_x' collate Czech_CI_AS, 1, 0), iif(N'BcHx' like N'B_x' collate Czech_CI_AS, 1, 0), iif(N'BcHx' like N'B__x' collate Czech_CI_AS, 1, 0),
          iif(N'cH' = N'Ch' collate Czech_CI_AS, 1, 0), iif(N'Blllx' like N'B__x' collate Traditional_Spanish_CI_AS, 1, 0), charindex(N'l', N'Blllx' collate Traditional_Spanish_CI_AS),
          replace(N'Chata' collate Czech_CI_AS, N'c', N'-'), replace(N'CHATA' collate Czech_CI_AS, N'h', N'-'), replace(N'cHata' collate Czech_CI_AS, N'ch', N'-'), iif('Chata' collate Czech_CI_AS like '_ata', 1, 0))
        """));

    /// <summary>Danish has <c>aa</c> with <c>å</c>, after it and not equal.</summary>
    [TestMethod]
    public void TheDanishDoubleA() => AreEqual("aA ab z zz æ ø å Å aa Aa AA åa aaa åb aab Ålborg Aalborg Århus Aarhus|0 0 0 0 1", new Simulation().ExecuteScalar("""
        select concat_ws('|', (select string_agg(v, ' ') within group (order by v collate Danish_Norwegian_CI_AS, i) from (values (1, N'aa'), (2, N'å'), (3, N'Aa'), (4, N'AA'), (5, N'Å'), (6, N'z'), (7, N'ø'), (8, N'ab'), (9, N'aab'), (10, N'åb'), (11, N'aaa'), (12, N'åa'), (13, N'Aalborg'), (14, N'Ålborg'), (15, N'Århus'), (16, N'Aarhus'), (17, N'aA'), (18, N'zz'), (21, N'æ')) q (i, v)),
          concat_ws(' ', iif(N'Århus' = N'Aarhus' collate Danish_Norwegian_CI_AS, 1, 0), charindex(N'å', N'Aarhus' collate Danish_Norwegian_CI_AS), iif(N'Aarhus' like N'Å%' collate Danish_Norwegian_CI_AS, 1, 0), iif(N'Aarhus' like N'A%' collate Danish_Norwegian_CI_AS, 1, 0), iif(N'aa' = N'å' collate Danish_Norwegian_CI_AI, 1, 0)))
        """));

    /// <summary>A ligature with a letter a version 100 name's language tailors equals its letters, and no search finds it.</summary>
    [TestMethod]
    [DataRow("Polish_100_CI_AS", "1 0 0 0 5")]
    [DataRow("Polish_CI_AS", "1 5 5 1 5")]
    [DataRow("French_100_CI_AS", "1 5 5 1 5")]
    [DataRow("Turkish_100_CI_AS", "1 0 0 0 5")]
    public void ALigature_UnseenByASearch(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        $"select concat_ws(' ', iif(N'Straße' = N'Strasse' collate {collation}, 1, 0), charindex(N'ss', N'Straße' collate {collation}), charindex(N'ß', N'Straße' collate {collation}), iif(N'Straße' like N'%ss%' collate {collation}, 1, 0), charindex(N'ß', N'Strasse' collate {collation}))"));
}
