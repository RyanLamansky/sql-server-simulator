using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A ligature weighs as its letters under every collation but where the
/// language has one of them for a letter of its own (probed 2026-12-31 against
/// SQL Server 2025).
/// </summary>
[TestClass]
public sealed class LigatureTests
{
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "1111110")]
    [DataRow("Latin1_General_100_CI_AS", "1111110")]
    [DataRow("French_CI_AS", "1111110")]
    [DataRow("French_100_CS_AS", "1111110")]
    [DataRow("German_PhoneBook_CI_AS", "1111111")]
    [DataRow("German_PhoneBook_100_CI_AI", "1111111")]
    [DataRow("Finnish_Swedish_CI_AS", "1111110")]
    [DataRow("Danish_Norwegian_CI_AS", "1101110")]
    [DataRow("Norwegian_100_CI_AS", "1101110")]
    [DataRow("Icelandic_CI_AS", "1101010")]
    [DataRow("Hungarian_CI_AS", "1111100")]
    [DataRow("Hungarian_100_CI_AS", "1111110")]
    [DataRow("Vietnamese_CI_AS", "1111010")]
    [DataRow("Welsh_100_CI_AS", "1111110")]
    [DataRow("Japanese_CI_AS", "1111110")]
    [DataRow("Turkish_100_CI_AS", "1111110")]
    [DataRow("Greek_CI_AS", "1111110")]
    public void ALigature_EqualsItsLetters(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        "select concat(" + string.Join(", ", new[] { "N'Straße' = N'Strasse'", "N'œuvre' = N'oeuvre'", "N'æ' = N'ae'", "N'ﬁn' = N'fin'", "N'þ' = N'th'", "N'ǳ' = N'dz'", "N'Müller' = N'Mueller'" }
            .Select(test => $"iif({test} collate {collation}, 1, 0)")) + ")"));

    /// <summary>A key, a join, a hash, an order, a seek and a <c>LIKE</c> all take the two for one.</summary>
    [TestMethod]
    [DataRow("French_CI_AS")]
    [DataRow("German_PhoneBook_CI_AS")]
    [DataRow("Finnish_Swedish_100_CI_AS")]
    public void ALigature_InATable(string collation)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (i int primary key, w nvarchar(20) collate {collation}, index x (w)); insert t values (1, N'Straße'), (2, N'Strasse'), (3, N'Maß'), (4, N'Mast'), (5, N'cœur'), (6, N'coex'), (7, N'coeur'), (8, N'Masr'), (9, N'STRASSE'); create table u (w nvarchar(20) collate {collation} primary key); insert u values (N'Maß')");
        AreEqual("1 2 9|1 2 9|1 2 3 9|5 6 7|5 7 6 8 3 4 1 2 9|6|1=2 1=9 2=9 5=7", sim.ExecuteScalar("""
            select concat_ws('|', (select string_agg(i, ' ') within group (order by i) from t where w = N'strasse'), (select string_agg(i, ' ') within group (order by i) from t where w like N'strass%'),
              (select string_agg(i, ' ') within group (order by i) from t where w like N'%ß%'), (select string_agg(i, ' ') within group (order by i) from t where w like N'coe%'),
              (select string_agg(i, ' ') within group (order by w, i) from t), (select count(distinct w) from t), (select string_agg(concat(a.i, '=', b.i), ' ') within group (order by a.i, b.i) from t a join t b on a.w = b.w and a.i < b.i))
            """));
        _ = sim.AssertSqlError("insert u values (N'Mass')", 2627);
    }

    /// <summary>A match neither begins nor ends inside a ligature.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS")]
    [DataRow("French_CI_AS")]
    [DataRow("German_PhoneBook_CI_AS")]
    [DataRow("Turkish_CI_AS")]
    [DataRow("Japanese_CI_AS")]
    public void ALigature_InASearch(string collation) => AreEqual("2 0 2 2 0 0 Straze Straze ztraße 12b a 2 0 0 1", new Simulation().ExecuteScalar($"""
        select concat_ws(' ', charindex(N'ss', N'aß' collate {collation}), charindex(N's', N'aß' collate {collation}), charindex(N'ß', N'ass' collate {collation}), charindex(N'sst', N'aßt' collate {collation}), charindex(N'ast', N'aßt' collate {collation}), charindex(N'st', N'aßt' collate {collation}),
          replace(N'Straße' collate {collation}, N'ss', N'z'), replace(N'Strasse' collate {collation}, N'ß', N'z'), replace(N'Straße' collate {collation}, N's', N'z'), translate(N'aßb' collate {collation}, N'ass', N'123'), trim(N'ß' from N'ßaß' collate {collation}),
          patindex(N'%ss%', N'aß' collate {collation}), patindex(N'%s%', N'aß' collate {collation}), iif(N'ß' like N'__' collate {collation}, 1, 0), iif(N'ß' like N'_' collate {collation}, 1, 0))
        """));

    /// <summary>In a character class a ligature is itself alone, its case included; an umlaut the phone book spells out is one.</summary>
    [TestMethod]
    [DataRow("N'Ære' like N'[æ]%'", 0)]
    [DataRow("N'ære' like N'[æ]%'", 1)]
    [DataRow("N'Æ' like N'[^æ]'", 1)]
    [DataRow("N'æ' like N'[a-b]'", 1)]
    [DataRow("'Ære' like '[æ]%'", 1)]
    [DataRow("N'Æ' like N'[æ]' collate French_CI_AS", 0)]
    [DataRow("N'Œ' like N'[œ]' collate French_CI_AS", 0)]
    [DataRow("N'Æ' like N'[æ]' collate Danish_Norwegian_CI_AS", 1)]
    [DataRow("N'Ä' like N'[ä]' collate French_CI_AS", 1)]
    [DataRow("N'Ä' like N'[ä]' collate German_PhoneBook_CI_AS", 0)]
    public void ALigature_InAClass(string test, int expected) => AreEqual(expected, new Simulation().ExecuteScalar($"select iif({test}, 1, 0)"));

    /// <summary>The phone book has <c>ä</c> as <c>ae</c>, though not one written as a letter and a mark.</summary>
    [TestMethod]
    public void ThePhoneBook() => AreEqual("1 0 1 0 0 2 2 0 Mxller 1 1 Grob Größe Grog Groß Ma Mad Mae Mä Maf Mob Mö Moe Moz Mud Müller Mueller MÜLLER Muffe", new Simulation().ExecuteScalar("""
        declare @t table (i int identity, w nvarchar(20) collate German_PhoneBook_CI_AS);
        insert @t (w) values (N'Mad'), (N'Mae'), (N'Mä'), (N'Maf'), (N'Ma'), (N'Müller'), (N'Mueller'), (N'Muffe'), (N'Mud'), (N'Mö'), (N'Moz'), (N'Moe'), (N'Mob'), (N'MÜLLER'), (N'Größe'), (N'Groß'), (N'Grob'), (N'Grog');
        select concat_ws(' ', iif(N'Ä' = N'AE' collate German_PhoneBook_CS_AS, 1, 0), iif(N'Ä' = N'Ae' collate German_PhoneBook_CS_AS, 1, 0), iif(N'ä' = N'ae' collate German_PhoneBook_CI_AI, 1, 0), iif(N'ä' = N'a' collate German_PhoneBook_CI_AI, 1, 0), iif(N'a' + nchar(0x308) = N'ae' collate German_PhoneBook_CI_AS, 1, 0),
          charindex(N'ue', N'Müller' collate German_PhoneBook_CI_AS), charindex(N'ü', N'Mueller' collate German_PhoneBook_CI_AS), charindex(N'u', N'Müller' collate German_PhoneBook_CI_AS), replace(N'Müller' collate German_PhoneBook_CI_AS, N'ue', N'x'),
          iif(N'Müller' like N'Mue%' collate German_PhoneBook_CI_AS, 1, 0), iif(N'Mueller' like N'Mü%' collate German_PhoneBook_CI_AS, 1, 0), (select string_agg(w, ' ') within group (order by w, i) from @t))
        """));

    /// <summary>Equal strings have one <c>CHECKSUM</c>, which a name's language leaves alone where it tailors no letter of them.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS")]
    [DataRow("French_CI_AS")]
    [DataRow("Turkish_CI_AS")]
    [DataRow("Chinese_PRC_CI_AS")]
    public void AChecksum(string collation) => AreEqual("-1861316338 -1861316338 -1619222756", new Simulation().ExecuteScalar(
        $"select concat_ws(' ', checksum(N'ß' collate {collation}), checksum(N'SS' collate {collation}), checksum(N'plain' collate {collation}))"));
}
