using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The functions and procedures that take a table's name in a string read it
/// alike: delimited or not, and as a table's whatever it starts with (probed
/// 2026-12-27 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class NameInAStringTests
{
    private static Simulation WithTables()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table [t a] (id int identity(3, 2), v varchar(7)); create table [t]]b] (id int identity(4, 2), v varchar(8)); create table [@t] (id int identity(5, 2), v varchar(9)); create table [t.c] (id int identity(6, 2), v varchar(11))",
            "create synonym s for [t a]",
            "create view w as select id, v from [t a]");
        return simulation;
    }

    [TestMethod]
    [DataRow("t a", "7 3 3 2")]
    [DataRow("[t a]", "7 3 3 2")]
    [DataRow("[dbo].[t a]", "7 3 3 2")]
    [DataRow("dbo.[t a]", "7 3 3 2")]
    [DataRow("simulated.dbo.[t a]", "7 3 3 2")]
    [DataRow("simulated..[t a]", "7 3 3 2")]
    [DataRow("\"dbo\".\"t a\"", "7 3 3 2")]
    [DataRow("[t]]b]", "8 4 4 2")]
    [DataRow("@t", "9 5 5 2")]
    [DataRow("[dbo].[@t]", "9 5 5 2")]
    [DataRow("[t.c]", "11 6 6 2")]
    [DataRow("[dbo].[w]", "7 3 3 2")]
    [DataRow("t]b", "- - - -")]
    [DataRow("[t a", "- - - -")]
    [DataRow(" [t a]", "- - - -")]
    [DataRow("t.c", "- - - -")]
    [DataRow("s", "- - - -")]
    [DataRow("", "- - - -")]
    public void ColLengthAndIdentityFunctions(string name, string expected)
        => AreEqual(expected, WithTables().ExecuteScalar($"declare @n nvarchar(200) = N'{name}'; select concat_ws(' ', isnull(cast(col_length(@n, 'v') as varchar(9)), '-'), isnull(cast(ident_current(@n) as varchar(9)), '-'), isnull(cast(ident_seed(@n) as varchar(9)), '-'), isnull(cast(ident_incr(@n) as varchar(9)), '-'))"));

    /// <summary>The check migrations make before adding a column.</summary>
    [TestMethod]
    public void ColLength_GuardsAnAddedColumn()
    {
        const string Script = "if col_length('[dbo].[t]', 'c') is null alter table t add c int";
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int)");
        _ = simulation.ExecuteNonQuery(Script);
        _ = simulation.ExecuteNonQuery(Script);
        AreEqual(2, simulation.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t')"));
    }

    [TestMethod]
    public void Rename_OfATableNamedWithAnAt()
    {
        var simulation = WithTables();
        _ = simulation.ExecuteNonQuery("exec sp_rename '[@t].[v]', 'w', 'COLUMN'; exec sp_rename '[@t].id', 'k', 'COLUMN'");
        AreEqual("k w", simulation.ExecuteScalar("select string_agg(name, ' ') within group (order by column_id) from sys.columns where object_id = object_id('[@t]')"));
    }

    [TestMethod]
    public void TemporaryTable_AnswersUnderTempdb()
        => AreEqual("- 7 7 -", new Simulation().ExecuteScalar("create table #t (a varchar(7)); select concat_ws(' ', isnull(cast(col_length('#t', 'a') as varchar(9)), '-'), col_length('tempdb..#t', 'a'), col_length('tempdb..[#t]', 'a'), isnull(cast(col_length('master..#t', 'a') as varchar(9)), '-'))"));

    [TestMethod]
    public void TypeId_ReadsADelimitedName()
        => AreEqual("56 56 56", new Simulation().ExecuteScalar("select concat_ws(' ', type_id('[int]'), type_id('sys.[int]'), type_id('\"int\"'))"));
}
