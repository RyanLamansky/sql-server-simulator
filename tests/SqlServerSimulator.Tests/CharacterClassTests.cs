using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Which text ISNUMERIC takes for a number, and which characters make a name
/// or mark money (all probed 2026-12-31 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class CharacterClassTests
{
    [TestMethod]
    [DataRow("'1.2.3'", 0)]
    [DataRow("'1.2.3.4'", 0)]
    [DataRow("'- 5'", 1)]
    [DataRow("'$ 5'", 1)]
    [DataRow("'$ - 5'", 1)]
    [DataRow("'-$-5'", 0)]
    [DataRow("', 5'", 0)]
    [DataRow("'1,2,3'", 1)]
    [DataRow("'$1.23456789'", 1)]
    [DataRow("'1e400'", 0)]
    [DataRow("'1e308'", 1)]
    [DataRow("replicate('9', 40)", 1)]
    [DataRow("replicate('9', 400)", 0)]
    [DataRow("'999,999,999,999,999,999,999'", 0)]
    [DataRow("'$922337203685477.5807'", 1)]
    [DataRow("'$922337203685477.5808'", 0)]
    [DataRow("'5' + char(9)", 0)]
    [DataRow("char(9) + '5'", 1)]
    [DataRow("char(9)", 1)]
    [DataRow("' '", 0)]
    [DataRow("'5' + char(160)", 1)]
    [DataRow("char(160) + '5'", 0)]
    [DataRow("'5' + char(0) + 'x'", 1)]
    [DataRow("'5e5 '", 1)]
    [DataRow("'5 e5'", 0)]
    [DataRow("'\\5'", 1)]
    [DataRow("N'２'", 1)]
    [DataRow("N'─'", 1)]
    [DataRow("N'−5'", 1)]
    [DataRow("N'₹5'", 0)]
    [DataRow("N'٣'", 0)]
    [DataRow("cast('1.2.3' as char(20))", 0)]
    [DataRow("cast('- ' as char(5))", 1)]
    public void IsNumeric_AsksFloatOfAPlainNumberAndMoneyOfTheRest(string argument, int expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"select isnumeric({argument})"));

    [TestMethod]
    [DataRow("'-$-5'", null)]
    [DataRow("'$-5'", "-5.00")]
    [DataRow("'- $ 5'", "-5.00")]
    [DataRow("', 5'", null)]
    [DataRow("'5' + nchar(6158)", "5.00")]
    [DataRow("N'￥5'", "5.00")]
    [DataRow("N'¤5'", "5.00")]
    [DataRow("'\\5'", "5.00")]
    [DataRow("N'₹5'", null)]
    public void Money_ReadsOneSignAndTheOldCurrencySigns(string text, string? expected) =>
        AreEqual((object?)expected ?? DBNull.Value, new Simulation().ExecuteScalar($"select convert(varchar(20), try_cast({text} as money))"));

    [TestMethod]
    [DataRow("'5' + char(0) + 'x'", 5.0)]
    [DataRow("char(0)", 0.0)]
    [DataRow("char(9) + char(0)", null)]
    [DataRow("'x' + char(0)", null)]
    public void Float_StopsAtANul(string text, double? expected) =>
        AreEqual((object?)expected ?? DBNull.Value, new Simulation().ExecuteScalar($"select try_cast({text} as float)"));

    /// <summary>An unquoted name is of Unicode 3.2's letters, marks and digits.</summary>
    [TestMethod]
    [DataRow("नाम")]
    [DataRow("பெயர்")]
    [DataRow("ユーザー・ID")]
    [DataRow("Ⅷ")]
    [DataRow("＿a＿")]
    [DataRow("a\u200Db")]
    [DataRow("e\u0301")]
    [DataRow("名前１")]
    public void ANameOfAnyScript_NeedsNoBrackets(string name)
    {
        AreEqual(1, new Simulation().ExecuteScalar($"select x.{name} from (select 1 as {name}) x"));
        AreEqual(2, new Simulation().ExecuteScalar($"declare @{name} int = 2; create table #{name} ({name} int); insert #{name} values (@{name}); select {name} from #{name}"));
    }

    [TestMethod]
    [DataRow("\uA7B5a")]
    [DataRow("ʹa\u0378")]
    [DataRow("𠮷")]
    [DataRow("a😀")]
    [DataRow("·a")]
    [DataRow("\u093Ea")]
    public void ALaterLetterOrASupplementaryOne_DoesNotMakeAName(string name) =>
        new Simulation().AssertSqlError($"select 1 as {name}", 102);

    [TestMethod]
    [DataRow("\\5")]
    [DataRow("￥5")]
    [DataRow("¤5")]
    [DataRow("৳5")]
    [DataRow("-\\-5")]
    public void ACurrencySign_OpensAMoneyLiteral(string literal) =>
        AreEqual("money 5.0000", new Simulation().ExecuteScalar($"declare @v sql_variant = {literal}; select concat(convert(sysname, sql_variant_property(@v, 'BaseType')), ' ', convert(varchar(20), convert(money, @v), 2))"));

    [TestMethod]
    [DataRow("N'int' + char(9)", null)]
    [DataRow("N' int'", null)]
    [DataRow("N'int '", 56)]
    [DataRow("N'.int'", 56)]
    [DataRow("N'..int'", 56)]
    [DataRow("N'sys .int'", 56)]
    public void TypeId_ReadsItsNameAsWritten(string name, int? expected) =>
        AreEqual((object?)expected ?? DBNull.Value, new Simulation().ExecuteScalar($"select type_id({name})"));

    /// <summary>
    /// Spaces stand between a currency sign and what follows, never between a
    /// sign and its digits, and the sign is the literal's with or without them
    /// (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("$ 5", "5.00")]
    [DataRow("$ -5.5", "-5.50")]
    [DataRow("$ +", "0.00")]
    [DataRow("-$-5", "5.00")]
    [DataRow("$ 5 + 1", "6.00")]
    [DataRow("$*2", "0.00")]
    [DataRow("$ + 1", null)]
    [DataRow("$- 5", null)]
    [DataRow("$ - $5", null)]
    [DataRow("$\t5", null)]
    public void ACurrencySign_AndItsSpaces(string literal, string? expected)
    {
        if (expected is null)
            _ = new Simulation().AssertSqlError($"select {literal}", 102);
        else
            AreEqual(expected, new Simulation().ExecuteScalar($"select convert(varchar(20), {literal})"));
    }

    [TestMethod]
    [DataRow("select datalength(0x01\\\n02)", 2)]
    [DataRow("select datalength(0x01\\\r)", 1)]
    public void ABackslashEndsALineOfBinary(string sql, int expected) => AreEqual(expected, new Simulation().ExecuteScalar(sql));

    [TestMethod]
    public void BinaryBrokenByACarriageReturnAlone_Ends() => _ = new Simulation().AssertSqlError("select datalength(0x01\\\r02)", 102);
}
