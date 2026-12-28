using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>text</c> and <c>ntext</c> in collations other than the server's own
/// (probed 2026-12-28 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class LegacyLobCollationTests
{
    private static Simulation Seeded()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int, p text collate Polish_CI_AS, n ntext collate Polish_CI_AS, c text collate Cyrillic_General_CI_AS, d text, g varchar(9) collate Greek_CI_AS)",
            "insert t values (1, N'zażółć', N'zażółć', N'привет', N'zażółć', N'α')");
        return simulation;
    }

    /// <summary>A <c>text</c> column holds its collation's code page, and reads back by it whatever goes over it.</summary>
    [TestMethod]
    [DataRow("p", "zażółć")]
    [DataRow("n", "zażółć")]
    [DataRow("c", "привет")]
    [DataRow("d", "zazólc")]
    [DataRow("convert(varchar(9), c)", "привет")]
    [DataRow("substring(c, 2, 3)", "рив")]
    [DataRow("p collate Czech_CI_AS", "zażółć")]
    [DataRow("isnull(p, 'x')", "zażółć")]
    [DataRow("case when 1 = 1 then p else convert(varchar(9), p) end", "zażółć")]
    [DataRow("(select top 1 c from t)", "привет")]
    public void Text_KeepsItsLetters(string expression, string expected)
        => AreEqual(expected, Seeded().ExecuteScalar($"select {expression} from t"));

    [TestMethod]
    public void Text_IsWrittenInItsCodePage()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "update t set c = N'Мир и мир'",
            "declare @p varbinary(16); select @p = textptr(c) from t; updatetext t.c @p 0 3 N'Щит'");
        AreEqual("Щит и мир", simulation.ExecuteScalar("select c from t"));
        AreEqual("Щит", simulation.ExecuteScalar("declare @p varbinary(16); select @p = textptr(c) from t; readtext t.c @p 0 3"));
        AreEqual("1 0", simulation.ExecuteScalar("select concat(sum(iif(c like N'щит%' collate Cyrillic_General_CI_AS, 1, 0)), ' ', sum(iif(c like N'щит%' collate Cyrillic_General_CS_AS, 1, 0))) from t"));
        AreEqual("Cyrillic_General_CI_AS", simulation.ExecuteScalar("select c into u from t; select collation_name from sys.columns where object_id = object_id('u')"));
    }

    [TestMethod]
    [DataRow("select p from t union all select d from t", 457)]
    [DataRow("select p from t union all select g from t", 457)]
    [DataRow("select * from t where p like g", 468)]
    public void Text_ConflictsWithAnotherCollation(string sql, int number)
        => _ = Seeded().AssertSqlError(sql, number);

    [TestMethod]
    [DataRow("create table x (t text collate Latin1_General_100_CI_AS_SC_UTF8)", 4188)]
    [DataRow("create table x (t ntext collate Latin1_General_100_CI_AS_SC)", 4188)]
    [DataRow("declare @x table (t ntext collate Latin1_General_100_CI_AS_SC)", 4188)]
    [DataRow("alter table t alter column d text collate Latin1_General_100_CI_AS_SC", 4188)]
    [DataRow("alter table t add x text collate Latin1_General_100_CI_AS_SC", 4188)]
    [DataRow("select p collate Latin1_General_100_CI_AS_SC from t", 4189)]
    [DataRow("select cast('a' collate Latin1_General_100_CI_AS_SC as text)", 4189)]
    [DataRow("create table x (t text collate Indic_General_100_CI_AS)", 459)]
    public void Text_RefusesACollationItCannotHold(string sql, int number)
        => _ = Seeded().AssertSqlError(sql, number);

    /// <summary>UPDATETEXT's copy form moves the bytes, whatever they spell where they land (probed 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    public void Text_CopiedToAnotherCodePage_KeepsItsBytes()
        => AreEqual("0xC6F3EAB99CE6", new Simulation().ExecuteScalar("""
            create table t (ru text collate Cyrillic_General_CI_AS, pl text collate Polish_CI_AS); insert t values (N'Жук', N'ąść');
            declare @p varbinary(16), @s varbinary(16); select @p = textptr(pl), @s = textptr(ru) from t;
            updatetext t.pl @p 0 0 t.ru @s; select convert(varchar(30), cast(cast(pl as varchar(20)) as varbinary(20)), 1) from t
            """));

    [TestMethod]
    public void Text_InADatabaseWhoseCollationItCannotHold()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create database sc collate Latin1_General_100_CI_AS_SC");
        using var connection = simulation.CreateOpenConnection();
        _ = connection.CreateCommand("use sc").ExecuteNonQuery();
        AreEqual(
            "Column or parameter 't' has type 'text' and collation 'Latin1_General_100_CI_AS_SC'. The legacy LOB types do not support UTF-8 or UTF-16 encodings. Use types varchar(max), nvarchar(max) or a collation which does not have the _SC or _UTF8 flags.",
            Throws<SimulatedSqlException>(() => connection.CreateCommand("create table t (t text)").ExecuteNonQuery()).Message);
        AreEqual(4188, Throws<SimulatedSqlException>(() => connection.CreateCommand("create procedure p @t ntext as select 1").ExecuteNonQuery()).Number);
        AreEqual("é", connection.CreateCommand("create table t (t text collate Latin1_General_CI_AS); insert t values (N'é'); select t from t").ExecuteScalar());
    }
}
