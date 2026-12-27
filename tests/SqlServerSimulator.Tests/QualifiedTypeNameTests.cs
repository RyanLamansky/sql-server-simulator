using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A system type written with its schema — <c>sys.int</c>, <c>[sys].[numeric](9, 2)</c>
/// — wherever a type may stand, as scripts generated from <c>sys.types</c>
/// write it (probed 2026-12-27 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class QualifiedTypeNameTests
{
    [TestMethod]
    [DataRow("declare @i sys.int = 4, @s sys.varchar(3) = 'abcd', @d [sys].[decimal](5, 1) = 1.25; select concat(@i, @s, @d)", "4abc1.3")]
    [DataRow("declare @v sys.sql_variant = 1, @m sys.nvarchar(max) = 'x', @n sys.sysname = 'q'; select concat(cast(@v as int), @m, @n)", "1xq")]
    [DataRow("declare @h sys.hierarchyid = '/1/', @x sys.xml = '<a/>'; select concat(@h.ToString(), cast(@x as varchar(9)))", "/1/<a/>")]
    [DataRow("declare @t table (a sys.int, b sys.varchar(3)); insert @t values (1, 'x'); select concat(a, b) from @t", "1x")]
    [DataRow("exec sp_executesql N'select concat(@a, @b)', N'@a sys.int, @b sys.varchar(9)', 1, 'x'", "1x")]
    [DataRow("select concat(try_cast('1' as sys.int), convert(sys.varchar(3), 'abcd'), cast(1 as sys.numeric(3, 1)))", "1abc1.0")]
    [DataRow("select concat(a, b) from openjson('{\"a\":1}') with (a sys.int, b sys.varchar(3) '$.a')", "11")]
    [DataRow("select cast(cast('<a>1</a>' as xml).value('/a[1]', 'sys.int') + 1 as varchar(9))", "2")]
    public void QualifiedSystemType_IsRead(string sql, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar(sql));

    /// <summary>The spelling <c>numeric</c> survives the qualifier, in the catalog and in a variant's base type.</summary>
    [TestMethod]
    public void QualifiedNumeric_StaysNumeric()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create procedure p @a sys.numeric(9, 2), @b [sys].[decimal](5, 2) as select 1",
            "create function f(@a sys.numeric(9, 2)) returns sys.numeric(9, 3) as begin return @a end");
        AreEqual("108,106,108,108", simulation.ExecuteScalar("select string_agg(system_type_id, ',') within group (order by object_name(object_id) desc, parameter_id) from sys.parameters"));
        AreEqual("numeric numeric", simulation.ExecuteScalar("declare @d sys.numeric(9, 2) = 1; select concat(cast(sql_variant_property(@d, 'basetype') as sysname), ' ', cast(sql_variant_property(cast(1 as sys.numeric(5)), 'basetype') as sysname))"));
    }

    /// <summary>Real refuses the qualifier in <c>PARSE</c>, and any other schema everywhere; a vector it names needs no dimension count in a <c>CAST</c>.</summary>
    [TestMethod]
    public void QualifiedSystemType_WhereItIsRefusedOrDefaults()
    {
        new Simulation().AssertSqlError("select parse('3' as sys.int)", 10761, "Invalid data type sys.int in function PARSE.");
        _ = new Simulation().AssertSqlError("declare @i dbo.int", 2715);
        _ = new Simulation().AssertSqlError("declare @i sys.nosuch", 2715);
        AreEqual("vector 128", new Simulation().ExecuteScalar("select top (0) cast(null as sys.vector) a into v; select concat(type_name(user_type_id), ' ', max_length) from sys.columns where object_id = object_id('v')"));
    }

    /// <summary>A delimited name starting with <c>@</c> is a table's or a procedure's, no variable's (tSQLt names its annotations so).</summary>
    [TestMethod]
    public void DelimitedNameStartingWithAt_IsAnOrdinaryName()
    {
        var simulation = new Simulation();
        AreEqual("2,6,7", simulation.ExecuteScalar("""
            create table [@t] (i int);
            insert [@t] values (1), (2);
            insert into dbo.[@t] select 3;
            update [@t] set i = 4 where i = 3;
            update x set i = 5 from [@t] x where i = 4;
            delete [@t] where [@t].i = 1;
            merge [@t] t using (select 5 i) s on t.i = s.i when matched then update set i = 6;
            declare @t table (i int); insert @t output inserted.i into [@t] values (7);
            select string_agg(i, ',') within group (order by i) from [@t]
            """));
        AreEqual(1, simulation.ExecuteScalar("declare @t table (i int); insert @t values (1); select count(*) from @t"));
        _ = simulation.ExecuteNonQuery("truncate table [@t]; alter table [@t] add j int; drop table [@t]");
        simulation.ExecuteBatches("create procedure [@p] as select 5");
        AreEqual(5, simulation.ExecuteScalar("exec [@p]"));
    }

    /// <summary><c>DEFAULT</c> for a parameter that declares none is NULL, a table-valued function's as a scalar one's.</summary>
    [TestMethod]
    [DataRow("select concat(a, b) from f(1, default)", "1-2")]
    [DataRow("select concat(a, b) from m(default, 3)", "-13")]
    [DataRow("select string_agg(concat(v.i, r.a, r.b), ',') within group (order by v.i) from (values (1), (2)) v(i) cross apply f(v.i, default) r", "11-2,22-2")]
    [DataRow("select cast(dbo.s(default) as varchar(9))", "-1")]
    public void DefaultForAParameterWithoutOne_IsNull(string query, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create function f(@a int, @b int) returns table as return select isnull(@a, -1) a, isnull(@b, -2) b",
            "create function m(@a int, @b int) returns @r table (a int, b int) as begin insert @r values (isnull(@a, -1), isnull(@b, -2)); return end",
            "create function s(@a int) returns int as begin return isnull(@a, -1) end");
        AreEqual(expected, simulation.ExecuteScalar(query));
    }

    /// <summary>A procedure may pass a table variable to a function that isn't there yet.</summary>
    [TestMethod]
    public void TableVariablePassedToAMissingFunction_DefersTheProcedure()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create type tt as table (i int)",
            "create procedure p as declare @x tt; insert @x values (4), (5); select dbo.later(1, @x)",
            "create function later(@a int, @x tt readonly) returns int as begin return @a + (select sum(i) from @x) end");
        AreEqual(10, simulation.ExecuteScalar("exec p"));
    }

    [TestMethod]
    public void IdentityInsertOff_AsksForAnIdentityToo()
        => _ = new Simulation().AssertSqlError("create table t (i int); set identity_insert t off", 8106);

    /// <summary>Text without a schema document is an empty collection, which types nothing and may be added to.</summary>
    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    [DataRow("<!-- c --><?pi x?>")]
    public void EmptyXmlSchemaCollection_IsMade(string text)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery($"create xml schema collection x as N'{text}'; alter xml schema collection x add N''");
        _ = simulation.AssertSqlError("declare @x xml(x) = '<a/>'", 6913);
        _ = simulation.AssertSqlError("alter xml schema collection x add N'text'", 2378);
        _ = simulation.ExecuteNonQuery("""alter xml schema collection x add N'<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="a"/></xsd:schema>'""");
        AreEqual("<a/>", simulation.ExecuteScalar("declare @x xml(x) = '<a/>'; select cast(@x as varchar(9))"));
    }
}
