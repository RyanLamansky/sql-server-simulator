using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>SET LANGUAGE</c>, the session state it carries (<c>@@LANGUAGE</c> /
/// <c>@@LANGID</c>) and the <c>@@DATEFIRST</c> it implicitly moves. Every
/// value below was probed against SQL Server 2025 (2026-08-08), including the
/// full <c>sys.syslanguages</c> table. See <c>docs/scalars.md</c>.
/// </summary>
[TestClass]
public sealed class SetLanguageTests
{
    private static object? Scalar(string commandText) => new Simulation().ExecuteScalar(commandText);

    /// <summary>A fresh session is us_english, langid 0, DATEFIRST 7.</summary>
    [TestMethod]
    public void DefaultsToUsEnglish()
    {
        AreEqual("us_english", Scalar("select @@language"));
        AreEqual((short)0, Scalar("select @@langid"));
        AreEqual((byte)7, Scalar("select @@datefirst"));
    }

    /// <summary>
    /// The statement takes an official name or an alias, bare or quoted, and
    /// <c>@@LANGUAGE</c> always reads back the official name — so
    /// <c>SET LANGUAGE German</c> answers <c>Deutsch</c>.
    /// </summary>
    [TestMethod]
    [DataRow("German", "Deutsch", (short)1)]
    [DataRow("Deutsch", "Deutsch", (short)1)]
    [DataRow("'German'", "Deutsch", (short)1)]
    [DataRow("[German]", "Deutsch", (short)1)]
    [DataRow("Japanese", "日本語", (short)3)]
    [DataRow("N'Français'", "Français", (short)2)]
    [DataRow("British", "British", (short)23)]
    [DataRow("[British English]", "British", (short)23)]
    [DataRow("Brazilian", "Português (Brasil)", (short)27)]
    [DataRow("us_english", "us_english", (short)0)]
    public void NameOrAlias_SetsTheSessionLanguage(string written, string expectedName, short expectedLangId)
    {
        AreEqual(expectedName, Scalar($"set language {written}; select @@language"));
        AreEqual(expectedLangId, Scalar($"set language {written}; select @@langid"));
    }

    /// <summary>The variable form is legal wherever the bare identifier is.</summary>
    [TestMethod]
    public void VariableForm_SetsTheSessionLanguage()
        => AreEqual("Deutsch", Scalar("declare @l nvarchar(50) = N'German'; set language @l; select @@language"));

    /// <summary>
    /// The point of the coupling: a language's own <c>datefirst</c> becomes the
    /// session's. German is 1, Japanese 7, Swedish 1, Thai 7.
    /// </summary>
    [TestMethod]
    [DataRow("German", (byte)1)]
    [DataRow("Japanese", (byte)7)]
    [DataRow("Swedish", (byte)1)]
    [DataRow("Thai", (byte)7)]
    [DataRow("Brazilian", (byte)7)]
    [DataRow("Arabic", (byte)1)]
    public void SetLanguage_MovesDateFirst(string language, byte expected)
        => AreEqual(expected, Scalar($"set language {language}; select @@datefirst"));

    /// <summary>
    /// An explicit <c>SET DATEFIRST</c> earlier in the <em>same batch</em> wins
    /// over the language's implicit one; the same pair split across two batches
    /// ends on the language's value, since real scopes that precedence to the
    /// batch rather than the session.
    /// </summary>
    [TestMethod]
    public void ExplicitDateFirst_WinsWithinTheBatchOnly()
    {
        AreEqual((byte)3, Scalar("set datefirst 3; set language German; select @@datefirst"));

        using var connection = new Simulation().CreateOpenConnection();
        using (var command = connection.CreateCommand("set datefirst 3"))
        {
            _ = command.ExecuteNonQuery();
        }
        using (var command = connection.CreateCommand("set language German; select @@datefirst"))
        {
            AreEqual((byte)1, command.ExecuteScalar());
        }
    }

    /// <summary>
    /// A <c>SET DATEFIRST</c> <em>after</em> the language still wins — it is
    /// simply the later write.
    /// </summary>
    [TestMethod]
    public void DateFirstAfterLanguage_TakesEffect()
        => AreEqual((byte)3, Scalar("set language German; set datefirst 3; select @@datefirst"));

    /// <summary>The setting rides the session, not the batch.</summary>
    [TestMethod]
    public void LanguageSurvivesTheBatch()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using (var command = connection.CreateCommand("set language German"))
        {
            _ = command.ExecuteNonQuery();
        }
        using (var command = connection.CreateCommand("select @@language"))
        {
            AreEqual("Deutsch", command.ExecuteScalar());
        }
    }

    /// <summary>
    /// An unrecognized name is <strong>Msg 2740</strong>, and the batch carries
    /// on past it — a statement-terminating error, not a batch-aborting one.
    /// </summary>
    [TestMethod]
    public void UnknownLanguage_RaisesMsg2740()
    {
        var ex = new Simulation().AssertSqlError("set language nosuchlang", 2740);
        AreEqual("SET LANGUAGE failed because 'nosuchlang' is not an official language name or a language alias on this SQL Server.", ex.Message);
        AreEqual(16, ex.Class);
        AreEqual(1, ex.State);
    }

    /// <summary>
    /// Inside a <c>TRY</c> block real swallows the failure outright: nothing is
    /// raised, no <c>CATCH</c> runs, the statement no-ops and the body carries
    /// on — probe-confirmed, dynamic SQL included.
    /// </summary>
    [TestMethod]
    public void UnknownLanguage_InsideATryBlock_IsASilentNoOp()
    {
        AreEqual("inside-after", Scalar("""
            begin try set language nosuchlang; select 'inside-after'; end try
            begin catch select 'caught'; end catch
            """));
        AreEqual("us_english", Scalar("""
            begin try set language nosuchlang; end try begin catch select 'caught'; end catch;
            select @@language
            """));
    }

    /// <summary>
    /// But an <c>IF</c> / <c>BEGIN … END</c> / <c>WHILE</c> body is not a TRY
    /// frame, so the refusal still fires there (probe-confirmed).
    /// </summary>
    [TestMethod]
    [DataRow("if 1 = 1 set language nosuchlang")]
    [DataRow("begin set language nosuchlang end")]
    [DataRow("declare @i int = 0; while @i < 1 begin set language nosuchlang; set @i = 1; end")]
    public void UnknownLanguage_OutsideATryBlock_StillRaises(string commandText)
        => _ = new Simulation().AssertSqlError(commandText, 2740);

    /// <summary>
    /// <c>sys.syslanguages</c> projects the whole installed set, in langid
    /// order, with the columns real declares.
    /// </summary>
    [TestMethod]
    public void SysLanguages_ProjectsEveryInstalledLanguage()
    {
        AreEqual(34, Scalar("select count(*) from sys.syslanguages"));
        AreEqual("us_english", Scalar("select name from sys.syslanguages where langid = 0"));
        AreEqual("English", Scalar("select alias from sys.syslanguages where langid = 0"));
        AreEqual((byte)1, Scalar("select datefirst from sys.syslanguages where alias = 'German'"));
        AreEqual("dmy", Scalar("select dateformat from sys.syslanguages where alias = 'German'"));
        AreEqual(2057, Scalar("select lcid from sys.syslanguages where alias = 'British English'"));
        // British English's messages come from us_english, so the two ids split.
        AreEqual((short)1033, Scalar("select msglangid from sys.syslanguages where alias = 'British English'"));
        AreEqual(8, Scalar("select count(*) from sys.syslanguages where datefirst = 7"));
    }

    /// <summary>
    /// A date string reads the session language's month names, full or short,
    /// in any case but with their accents and without a trailing period, and
    /// no English one (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("Français", "12 janv 2024", "2024-01-12")]
    [DataRow("Français", "12 FÉVRIER 2024", "2024-02-12")]
    [DataRow("Français", "12 fevrier 2024", null)]
    [DataRow("Français", "12 févr. 2024", null)]
    [DataRow("Français", "12 January 2024", null)]
    [DataRow("Deutsch", "Oktober 3, 2024", "2024-10-03")]
    [DataRow("Deutsch", "Dez 2024", "2024-12-01")]
    [DataRow("Português", "12 fevereiro 2024", "2024-02-12")]
    public void ADateString_ReadsTheLanguagesMonthNames(string language, string text, string? expected)
        => AreEqual((object?)expected ?? DBNull.Value, Scalar($"set language N'{language}'; select convert(varchar(10), try_cast(N'{text}' as date), 120)"));

    /// <summary>
    /// DATENAME's month and weekday names, a month name in a date string, and
    /// FORMAT's culture follow the session language, and Msg 5703 speaks it
    /// (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void NamesFollowTheLanguage()
    {
        AreEqual("März|Sonntag", Scalar("set language Deutsch; select concat(datename(month, '2020-03-01'), '|', datename(weekday, '20200301'))"));
        AreEqual("02|土曜日", Scalar("set language Japanese; select concat(datename(month, '2020-02-01'), '|', datename(weekday, '2020-02-01'))"));
        AreEqual(new DateTime(2020, 3, 1), Scalar("set language Deutsch; select cast('1 März 2020' as datetime)"));
        AreEqual(DBNull.Value, Scalar("set language Deutsch; select try_cast('1 March 2020' as datetime)"));
        AreEqual("février", Scalar("set language French; select format(cast('2020-02-01' as date), 'MMMM')"));
        var sim = new Simulation();
        using var connection = sim.CreateDbConnection();
        connection.Open();
        var messages = new List<string>();
        connection.InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Message));
        using var command = connection.CreateCommand();
        command.CommandText = "set language Deutsch; set language us_english";
        _ = command.ExecuteNonQuery();
        CollectionAssert.AreEqual(new[] { "Die Spracheneinstellung wurde in Deutsch geändert.", "Changed language setting to us_english." }, messages);
    }

    /// <summary>
    /// Every style naming a month writes the session language's short name,
    /// as a <c>CAST</c>, a <c>PRINT</c> and a concatenation do (probed
    /// 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("dutch", "convert(varchar(30), @d, 0)", "mei 12 2011  3:16PM")]
    [DataRow("dutch", "convert(varchar(30), @d, 6)", "12 mei 11")]
    [DataRow("dutch", "convert(varchar(30), @d, 7)", "mei 12, 11")]
    [DataRow("dutch", "convert(varchar(30), @d, 106)", "12 mei 2011")]
    [DataRow("dutch", "convert(varchar(30), @d, 107)", "mei 12, 2011")]
    [DataRow("dutch", "convert(varchar(40), @d, 109)", "mei 12 2011  3:16:17:123PM")]
    [DataRow("dutch", "convert(varchar(40), @d, 113)", "12 mei 2011 15:16:17:123")]
    [DataRow("dutch", "convert(varchar(40), cast(@d as datetime2(0)), 113)", "12 mei 2011 15:16:17")]
    [DataRow("dutch", "convert(varchar(40), cast(@d as datetimeoffset(0)), 113)", "12 mei 2011 15:16:17 +00:00")]
    [DataRow("dutch", "convert(varchar(40), cast(@d as date), 113)", "12 mei 2011")]
    [DataRow("dutch", "cast(@d as varchar(30))", "mei 12 2011  3:16PM")]
    [DataRow("dutch", "concat('x', @d)", "xmei 12 2011  3:16PM")]
    [DataRow("german", "convert(varchar(30), cast('20110302' as date), 106)", "02 Mär 2011")]
    [DataRow("russian", "convert(nvarchar(30), @d, 106)", "12 май 2011")]
    [DataRow("russian", "convert(varchar(30), @d, 106)", "12 ??? 2011")]
    [DataRow("japanese", "convert(varchar(30), @d, 106)", "12 05 2011")]
    [DataRow("us_english", "convert(varchar(30), @d, 106)", "12 May 2011")]
    public void AMonthIsWrittenInTheLanguage(string language, string expression, string expected)
        => AreEqual(expected, Scalar($"declare @d datetime = '20110512 15:16:17.123'; set language {language}; select {expression}"));

    /// <summary>A computed column over a month's name follows the session that reads it.</summary>
    [TestMethod]
    public void AComputedMonthFollowsTheReader()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (d datetime, c as convert(varchar(30), d, 106)); insert t values ('20110512')");
        AreEqual("12 May 2011", sim.ExecuteScalar("select c from t"));
        AreEqual("12 mai 2011", sim.ExecuteScalar("set language french; select c from t where convert(varchar(30), d, 106) = '12 mai 2011'"));
    }

    /// <summary>
    /// The date text a language writes reads back in it, months named by
    /// number or by more than letters among them, whatever the date order
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("japanese")]
    [DataRow("korean")]
    [DataRow("simplified chinese")]
    [DataRow("traditional chinese")]
    [DataRow("thai")]
    [DataRow("german")]
    public void DateTextReadsBack(string language)
        => AreEqual(20, Scalar($"""
            set language '{language}'; set dateformat dmy;
            select count(*) from (values (0), (6), (7), (9), (13), (100), (106), (107), (109), (113)) s (style)
                cross join (values (cast('20200301' as datetime)), ('20201213')) v (d)
                where try_convert(datetime, convert(nvarchar(60), d, style), style) = d
            """));

    [TestMethod]
    [DataRow("03 01 2020", "2020-03-01")]
    [DataRow("3 1 2020", "2020-03-01")]
    [DataRow("2020 01 03", "2020-01-03")]
    [DataRow("03 2020 01", "2020-03-01")]
    [DataRow("01 03 20 10:00", "2020-01-03")]
    [DataRow("13 02 2020", null)]
    [DataRow("3 2020", null)]
    [DataRow("03/01/2020", "2020-01-03")]
    public void ANumberedMonthIsTheFirstNumber(string text, string? expected)
        => AreEqual(expected ?? (object)DBNull.Value, Scalar($"set language japanese; set dateformat dmy; select convert(varchar(10), try_cast('{text}' as datetime), 23)"));

    /// <summary>To the newer types spaces part a numeric date there, its order the session's or the style's (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("try_cast('5 03 20' as datetime2)", "2005-03-20")]
    [DataRow("try_cast('5 3 99' as date)", null)]
    [DataRow("try_cast('12 11 1999' as date)", "1999-12-11")]
    [DataRow("try_cast('12 11, 1999' as date)", "1999-12-11")]
    [DataRow("try_convert(date, '12 11 1999', 103)", "1999-11-12")]
    [DataRow("try_convert(datetime, '12 11 1999', 103)", null)]
    [DataRow("try_convert(datetime, '12 11 1999', 113)", "1999-11-12")]
    public void NumberedMonths_ToTheNewerTypes(string expression, string? expected)
        => AreEqual(expected ?? (object)DBNull.Value, Scalar($"set language japanese; select convert(varchar(10), {expression}, 23)"));
}
