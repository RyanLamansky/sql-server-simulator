using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Which characters equal the plain text they are a form of goes by the
/// collation's version and sensitivity alone, and most don't (probed
/// 2026-12-31 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class CompatibilityFormTests
{
    private static readonly string[] forms =
    [
        "N'①' = N'1'", "N'²' = N'2'", "N'1º' = N'1o'", "N'Ⅴ' = N'V'", "N'℃' = N'°C'", "N'№' = N'No'", "N'㈱' = N'(株)'", "N'½' = N'1⁄2'", "N'a' + nchar(160) + N'b' = N'a b'", "N'™' = N'TM'",
        "nchar(0xFA19) = nchar(0x795E)", "N'Ａ' = N'A'", "N'ｶ' = N'カ'", "nchar(0x212B) = N'Å'", "nchar(0x212A) = N'K'", "N'Ⓥ' = N'Ⅴ'", "N'ⓥ' = N'Ⓥ'",
    ];

    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "01000000000111001")]
    [DataRow("Latin1_General_CI_AS", "01000000000111001")]
    [DataRow("Latin1_General_100_CI_AS", "11000000001111001")]
    [DataRow("Latin1_General_100_CI_AI", "11100000001111001")]
    [DataRow("Latin1_General_100_CS_AS", "00000000001110000")]
    [DataRow("Modern_Spanish_CI_AS", "01000000000111001")]
    [DataRow("French_100_CI_AS", "11000000001111001")]
    [DataRow("French_CI_AI", "11100000000111001")]
    [DataRow("Japanese_CI_AS", "01000000000111001")]
    [DataRow("Japanese_XJIS_140_CI_AS", "11000000000111101")]
    [DataRow("Chinese_PRC_90_CI_AS", "01000000000111001")]
    public void AForm_AgainstItsText(string collation, string expected) => AreEqual(expected, new Simulation().ExecuteScalar(
        "select concat(" + string.Join(", ", forms.Select(test => $"iif({test} collate {collation}, 1, 0)")) + ")"));

    /// <summary>One that differs as an accent does sorts right after its text, and a key holds the two.</summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS")]
    [DataRow("Modern_Spanish_CI_AS")]
    public void AForm_InATable(string collation) => AreEqual("1 2 4 3 7 8 5 6|0 0|1", new Simulation().ExecuteScalar($"""
        create table t (i int, s nvarchar(9) collate {collation} primary key); insert t values (1, N'1'), (2, N'①'), (3, N'1a'), (4, N'10'), (5, N'no'), (6, N'nº'), (7, N'N'), (8, N'nn');
        select concat_ws('|', (select string_agg(i, ' ') within group (order by s) from t), concat(charindex(N'1', N'①' collate {collation}), ' ', charindex(N'o', N'nº' collate {collation})), (select count(*) from t where s = N'①'))
        """));

    /// <summary>A Turkish capital under a mark is the dotted one's.</summary>
    [TestMethod]
    public void ATurkishCapital() => AreEqual("1 0 0 1 2 2 x-x h ı I ıa ız i İ î Î ia îa iz Îz j", new Simulation().ExecuteScalar("""
        select concat_ws(' ', iif(N'Î' = N'î' collate Turkish_CI_AS, 1, 0), iif(N'Î' = N'ı' collate Turkish_CI_AI, 1, 0), iif(N'Î' = N'î' collate Turkish_CS_AS, 1, 0), iif(N'Î' like N'[î]' collate Turkish_CI_AS, 1, 0),
          charindex(N'î', N'xÎ' collate Turkish_CI_AS), charindex(N'Î', N'xî' collate Turkish_100_CI_AS), replace(N'xÎx' collate Turkish_CI_AS, N'î', N'-'),
          (select string_agg(v, ' ') within group (order by v collate Turkish_CI_AS, i) from (values (1, N'i'), (2, N'ı'), (3, N'I'), (4, N'İ'), (5, N'î'), (6, N'Î'), (7, N'h'), (8, N'j'), (9, N'ia'), (10, N'ıa'), (11, N'îa'), (12, N'Îz'), (13, N'iz'), (14, N'ız')) q (i, v)))
        """));
}
