using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The order of text under the collations that aren't binary, by the weights
/// read off a real server: symbols, scripts and each language's own letters.
/// Every expectation is SQL Server 2025's answer (probed 2026-12-31).
/// </summary>
[TestClass]
public sealed class CollationOrderTests
{
    /// <summary>Words in order, those the collation has equal joined by an equals sign.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "😀 #5 $5 _a → § °C °D ★ € 1 ① Ⅴ A=a -a ℃ ™ Z α я あ 가 株 ㈱ 漢")]
    [DataRow("Latin1_General_100_CS_AS", "#5 $5 € → °C 1 ① 2 ² Ⅴ b ʙ ℃ coop co-op Coop CO-OP f ƒ α я あ 가 漢")]
    [DataRow("French_CI_AS", "a!b a#b a,b a.b a_b a1b a–b cote côte coté côté cotes")]
    [DataRow("French_100_CI_AS", "peche pèche pêche péché Pêché=pêché")]
    [DataRow("Finnish_Swedish_CI_AS", "#z vag wag Vz våg y ü zebra ål ål. äl ø öl")]
    [DataRow("Finnish_Swedish_100_CI_AS", "a V=v W=w vz wz z a\u030A=å a\u0308=ä ö")]
    [DataRow("Danish_Norwegian_CI_AS", "a aA ab b z æ ä ø ö å AA=Aa=aa")]
    [DataRow("Czech_CI_AS", "c cH cz č d h CH=Ch=ch i r ř s š z ž")]
    [DataRow("Croatian_CI_AS", "c č ć d dz dž=ǆ đ l lz lj=ǉ n nz nj")]
    [DataRow("Hungarian_CI_AS", "cz cs d dz dzs o ö ő s sy sz sza ssz=szsz szt t u ü ű")]
    [DataRow("Traditional_Spanish_CI_AS", "c cz ch d l lz ll m n nz ñ o")]
    [DataRow("Turkish_CI_AS", "c ç g ğ h I=ı i=İ j o ö s ş u ü")]
    [DataRow("German_PhoneBook_CI_AS", "a ad ae=ä af Mueller=Müller Mufti Muller ss=ß")]
    [DataRow("Ukrainian_CI_AS", "а г ґ и і ї щ ю я ь")]
    [DataRow("Lithuanian_CI_AS", "c č i į y j k z ž")]
    [DataRow("Vietnamese_CI_AS", "a â ă c cu ch d đ n ny ng nh o ô ơ t tu th tr")]
    [DataRow("Estonian_CI_AS", "s š z ž t u v w õ ä ö ü x y")]
    [DataRow("Japanese_CI_AS", "a ァ あ=ア=ｱ カート カァド カアド カード かか かゝ かが かゞ がが 亜 人人 人々 々=ー")]
    [DataRow("Japanese_CS_AS_KS_WS", "a ａ A Ａ aア aあ Aア ｧ ァ ぁ ｱ ア あ")]
    [DataRow("Thai_CI_AS", "ก กา เก แก ไก ข ขา เข")]
    [DataRow("Korean_Wansung_CI_AS", "1 가 하 漢 a z あ")]
    [DataRow("Chinese_PRC_CI_AS", "az a中 zebra 啊 安徽 长 中 重")]
    public void Words_AreInTheCollationsOrder(string collation, string expected) => AssertOrder("nvarchar(20)", collation, expected);

    /// <summary>The varchar data of a SQL_ name is in the order of its own SQL sort order.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "…s –s ½ 1 2 A=a ae aë æ co-op coop e é ss ß st")]
    [DataRow("SQL_Latin1_General_CP1_CS_AS", "A a Á á AE Æ æ B b ss ß")]
    [DataRow("SQL_Latin1_General_CP1250_CI_AS", "–s a b s š ss ß z ž")]
    [DataRow("SQL_Czech_CP1250_CI_AS", "c cH cz č d h CH=ch i")]
    [DataRow("SQL_Hungarian_CP1250_CS_AS", "cS cz cs CS d dz dzs s sz szs t")]
    [DataRow("SQL_Croatian_CP1250_CI_AS", "dz đ dž l lJ ll lz lj n nz nj")]
    [DataRow("SQL_Estonian_CP1257_CI_AS", "–s a b s z t õ ä")]
    [DataRow("SQL_Scandinavian_CP850_CS_AS", "A a v w z æ å ä ö")]
    [DataRow("SQL_Danish_Pref_CP1_CI_AS", "a aa b z æ ø å")]
    [DataRow("SQL_AltDiction_CP850_CS_AS", "A a á aE æ B b")]
    [DataRow("SQL_Latin1_General_CP1251_CI_AS", "z А=а б е ё я")]
    [DataRow("SQL_EBCDIC277_CP1_CS_AS", "- ø a b z æ A å 1")]
    public void VarcharWords_AreInTheSqlSortOrder(string collation, string expected) => AssertOrder("varchar(20)", collation, expected);

    private static void AssertOrder(string type, string collation, string expected)
    {
        var words = expected.Split(' ', '=');
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand($"create table t (s {type} collate {collation} not null)").ExecuteNonQuery();
        foreach (var word in words.Order(StringComparer.Ordinal))
            _ = connection.CreateCommand("insert t values (@word)", ("@word", word)).ExecuteNonQuery();

        var ranks = new SortedDictionary<long, List<string>>();
        using (var reader = connection.CreateCommand("select s, dense_rank() over (order by s) from t").ExecuteReader())
        {
            while (reader.Read())
            {
                if (!ranks.TryGetValue(reader.GetInt64(1), out var equal))
                    ranks[reader.GetInt64(1)] = equal = [];
                equal.Add(reader.GetString(0));
            }
        }
        AreEqual(expected, string.Join(' ', ranks.Values.Select(equal => string.Join('=', equal.Order(StringComparer.Ordinal)))));

        // An index is in the same order, and a seek finds each word in it.
        _ = connection.CreateCommand("create index ix on t (s)").ExecuteNonQuery();
        foreach (var word in words)
        {
            var equal = ranks.Values.Single(equal => equal.Contains(word)).Count;
            AreEqual(equal, connection.CreateCommand($"declare @w table (w {type} collate {collation}); insert @w values (@word); select count(*) from @w join t with (index(ix)) on s = w", ("@word", word)).ExecuteScalar(), word);
        }
    }

    /// <summary>
    /// Where a search and a comparison find characters the same: a search goes
    /// by the same weights but tells a superscript from its digit, takes a wide
    /// hyphen for the narrow one, and has a language's letter of several
    /// characters for one.
    /// </summary>
    [TestMethod]
    [DataRow("charindex(N'2', N'x²' collate Latin1_General_CI_AS)", 2)]
    [DataRow("charindex(N'2', N'x²' collate Latin1_General_100_CI_AS)", 0)]
    [DataRow("charindex(N'²', N'x②' collate Latin1_General_100_CI_AS)", 2)]
    [DataRow("charindex(N'a', N'xᵃ' collate Latin1_General_100_CI_AS)", 0)]
    [DataRow("charindex(N'Ⓐ', N'xⓐ' collate Latin1_General_100_CI_AS)", 2)]
    [DataRow("charindex(N'm²', N'x㎡' collate Latin1_General_100_CI_AS)", 2)]
    [DataRow("charindex(N'm2', N'x㎡' collate Latin1_General_100_CI_AS)", 0)]
    [DataRow("charindex(N'2', N'x２' collate Latin1_General_100_CI_AS)", 2)]
    [DataRow("charindex(N'2', N'x２' collate Latin1_General_100_CI_AS_WS)", 0)]
    [DataRow("charindex(N'-', N'a－' collate Latin1_General_CI_AS)", 2)]
    [DataRow("charindex(N'-', N'a－' collate Latin1_General_100_CI_AS)", 2)]
    [DataRow("charindex(N'-', N'a－' collate Latin1_General_100_CI_AS_WS)", 0)]
    [DataRow("charindex(N'''', N'a＇' collate Latin1_General_100_CI_AS)", 2)]
    [DataRow("charindex(N'-', N'a﹣' collate Latin1_General_CI_AS)", 0)]
    [DataRow("charindex(N'-', N'a﹣' collate Latin1_General_100_CI_AS)", 2)]
    [DataRow("charindex(N'-', N'a﹣' collate Latin1_General_100_CS_AS)", 0)]
    [DataRow("charindex(N'-', N'a‐' collate Latin1_General_100_CI_AS)", 0)]
    [DataRow("charindex(N'より', N'ゟ' collate Latin1_General_100_CI_AS)", 0)]
    [DataRow("charindex(N'ゟ', N'より' collate Latin1_General_100_CI_AS)", 1)]
    [DataRow("charindex(N'áé', N'ǽ' collate Latin1_General_CI_AS)", 1)]
    [DataRow("charindex(N'ss', N'aßb' collate Polish_CI_AS)", 2)]
    [DataRow("charindex(N'ss', N'aßb' collate Polish_100_CI_AS)", 0)]
    [DataRow("charindex(N's', N'ssz' collate Hungarian_CI_AS)", 0)]
    [DataRow("charindex(N'sz', N'ssz' collate Hungarian_CI_AS)", 1)]
    [DataRow("charindex(N'szsz', N'assz' collate Hungarian_CI_AS)", 2)]
    [DataRow("charindex(N'g', N'aggy' collate Hungarian_CI_AS)", 0)]
    [DataRow("iif(N'ssz' collate Hungarian_CI_AS like N's%', 1, 0)", 0)]
    [DataRow("iif(N'ssz' collate Hungarian_CI_AS like N'sz%', 1, 0)", 1)]
    [DataRow("iif(N'ssz' collate Hungarian_CI_AS like N'szsz', 1, 0)", 1)]
    [DataRow("iif(N'ssz' collate Hungarian_CI_AS like N'__', 1, 0)", 1)]
    [DataRow("iif(N'ssz' collate Hungarian_CI_AS like N'[s]%', 1, 0)", 0)]
    [DataRow("iif(N'ddzs' collate Hungarian_CI_AS like N'dzs%', 1, 0)", 1)]
    [DataRow("iif(N'sSz' collate Hungarian_CI_AS like N'S%', 1, 0)", 0)]
    [DataRow("charindex(N'c', N'chata' collate Czech_CI_AS)", 0)]
    [DataRow("charindex(N'ch', N'cHata' collate Czech_CI_AS)", 0)]
    [DataRow("iif(N'Chata' collate Czech_CI_AS like N'C%', 1, 0)", 0)]
    [DataRow("iif(N'Chata' collate Czech_CI_AS like N'_ata', 1, 0)", 1)]
    [DataRow("iif(N'aå' collate Danish_Norwegian_CI_AS like N'a%', 1, 0)", 1)]
    [DataRow("iif(N'x²' collate Latin1_General_CI_AS like N'x2', 1, 0)", 1)]
    [DataRow("iif(N'x²' collate Latin1_General_100_CI_AS like N'x2', 1, 0)", 0)]
    [DataRow("iif(N'x²' collate Latin1_General_CI_AS like N'x[2]', 1, 0)", 1)]
    [DataRow("iif(N'x²' collate Latin1_General_100_CI_AS like N'x[2]', 1, 0)", 0)]
    [DataRow("iif(N'x²' collate Latin1_General_100_CI_AS like N'x[1-3]', 1, 0)", 1)]
    [DataRow("iif(N'a－b' collate Latin1_General_100_CI_AS like N'a[-]b', 1, 0)", 1)]
    [DataRow("iif(N'カー' collate Japanese_CI_AI like N'カア', 1, 0)", 0)]
    [DataRow("iif(N'カー' collate Japanese_CI_AS like N'カア', 1, 0)", 0)]
    [DataRow("charindex(nchar(769), N'x' + nchar(769) collate Latin1_General_100_CI_AS)", 1)]
    [DataRow("charindex(nchar(768), N'x' + nchar(769) + N'y' collate Latin1_General_100_CI_AS)", 1)]
    [DataRow("charindex(nchar(769), N'xy' + nchar(769) collate Latin1_General_100_CI_AS)", 0)]
    [DataRow("charindex(nchar(769), N'abc' collate Latin1_General_100_CI_AS)", 0)]
    [DataRow("charindex(nchar(769) + N'b', N'a' + nchar(769) + N'b' collate Latin1_General_100_CI_AS)", 3)]
    [DataRow("charindex(nchar(769), N'-' + nchar(769) collate Latin1_General_100_CI_AS)", 1)]
    [DataRow("iif(N'²' = N'2' collate Latin1_General_100_CI_AS, 1, 0)", 1)]
    [DataRow("iif(N'-' = N'－' collate Latin1_General_100_CI_AS, 1, 0)", 0)]
    [DataRow("iif(N'-' = N'－' collate Latin1_General_CI_AS, 1, 0)", 1)]
    [DataRow("iif(N'カー' = N'カア' collate Japanese_CI_AI, 1, 0)", 1)]
    [DataRow("iif(N'aー' = N'aa' collate Latin1_General_CI_AS, 1, 0)", 1)]
    [DataRow("iif(N'か' = N'か' + nchar(12441) collate Japanese_CI_AI, 1, 0)", 1)]
    [DataRow("iif(N'か' = N'か' + nchar(12441) collate Japanese_XJIS_100_CI_AI, 1, 0)", 0)]
    [DataRow("iif(N'ǽ' = N'áé' collate Latin1_General_CS_AS, 1, 0)", 1)]
    [DataRow("iif(N'Ơ' = N'O' + nchar(795) collate Latin1_General_CI_AS, 1, 0)", 0)]
    [DataRow("iif(N'ä' = N'a' + nchar(776) collate Finnish_Swedish_100_CI_AS, 1, 0)", 1)]
    [DataRow("iif(N'Ä' = N'AE' collate German_PhoneBook_CS_AS, 1, 0)", 1)]
    [DataRow("iif(N'ｱ' = N'ア' collate Japanese_CI_AS_WS, 1, 0)", 0)]
    [DataRow("iif(N'あ' = N'ア' collate Japanese_CI_AS_KS, 1, 0)", 0)]
    [DataRow("iif(N'カァ' = N'カア' collate Japanese_CI_AS, 1, 0)", 0)]
    public void Characters_AreFoundAsTheCollationHasThem(string expression, int expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"select {expression}"));

    /// <summary>CHECKSUM folds the letters of the collation's sort key, in varchar data its sort order's weights, and under a binary name the bytes.</summary>
    [TestMethod]
    [DataRow("N'Привет'", "SQL_Latin1_General_CP1_CI_AS", -1333533565)]
    [DataRow("N'Ελλάδα'", "Greek_CI_AS", 297199284)]
    [DataRow("N'漢字かな'", "Japanese_CI_AS", -1912095185)]
    [DataRow("N'カード'", "Japanese_CI_AS", -2004711026)]
    [DataRow("N'한국어'", "Korean_Wansung_CI_AS", -2082648105)]
    [DataRow("N'Åsa Öberg'", "Finnish_Swedish_CI_AS", -1202718910)]
    [DataRow("N'Chata'", "Czech_100_CI_AS", 310372734)]
    [DataRow("N'Straße'", "Latin1_General_100_CI_AS", -1214204319)]
    [DataRow("N'naïve co-op '", "French_CI_AS", -455961959)]
    [DataRow("N'😀 ok'", "Latin1_General_100_CI_AS_SC", 1879040096)]
    [DataRow("'Straße'", "SQL_Latin1_General_CP1250_CI_AS", -2074266434)]
    [DataRow("'chata'", "SQL_Czech_CP1250_CS_AS", 541546)]
    [DataRow("'Éa'", "SQL_Latin1_General_CP1_CS_AS", 27566)]
    [DataRow("'é'", "Latin1_General_BIN2", -23)]
    [DataRow("'æ'", "SQL_Danish_Pref_CP1_CI_AS", 163)]
    public void Checksum_IsOfTheCollationsWeights(string text, string collation, int expected)
    {
        var type = text.StartsWith('N') ? "nvarchar(20)" : "varchar(20)";
        AreEqual(expected, new Simulation().ExecuteScalar($"declare @t table (s {type} collate {collation}); insert @t values (N{text.TrimStart('N')}); select checksum(s) from @t"));
    }

    /// <summary>Text in a <c>sql_variant</c> is hashed as Unicode, whatever its type (probed 2026-12-31 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("'a'", 113)]
    [DataRow("N'a'", 113)]
    [DataRow("'abc'", 1132495867)]
    [DataRow("cast(N'½' as varchar(5)) collate Latin1_General_BIN2", 190)]
    [DataRow("cast('10:20' as time)", -1662154672)]
    public void Checksum_OfAVariant(string value, int expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"select checksum(cast({value} as sql_variant))"));

    /// <summary>ß isn't ss to a SQL sort order, so a unique column takes both.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS")]
    [DataRow("SQL_Latin1_General_CP1250_CI_AS")]
    [DataRow("SQL_Icelandic_Pref_CP1_CI_AS")]
    public void ALigature_IsNotItsLettersInAVarcharKey(string collation) =>
        AreEqual(2, new Simulation().ExecuteScalar($"create table t (v varchar(9) collate {collation} primary key); insert t values (N'ss'), (N'ß'); select count(*) from t where v in ('ss', cast(N'ß' as varchar(9)) collate {collation})"));

    /// <summary>
    /// An nvarchar pattern has varchar data compared as Unicode, where œ is oe
    /// and CHAR(0) nothing, by an index or not.
    /// </summary>
    [TestMethod]
    public void ANationalPattern_ComparesVarcharAsUnicode()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t (id int identity primary key, v varchar(30) collate SQL_Latin1_General_CP1_CI_AS not null, index ix (v));
            insert t values ('Sœmore'), ('S' + char(0) + 'mith'), ('Smith'), ('Soap');
            """).ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand("select count(*) from t where v like N'Soe%'").ExecuteScalar());
        AreEqual(0, connection.CreateCommand("select count(*) from t where v like 'Soe%'").ExecuteScalar());
        AreEqual(2, connection.CreateCommand("select count(*) from t where v like N'Sm%'").ExecuteScalar());
        AreEqual(1, connection.CreateCommand("select count(*) from t where v like 'Sm%'").ExecuteScalar());
        AreEqual(1, connection.CreateCommand("select count(*) from t where charindex(N'oe', v) > 0").ExecuteScalar());
        AreEqual(0, connection.CreateCommand("select count(*) from t where charindex('oe', v) > 0").ExecuteScalar());
    }
}
