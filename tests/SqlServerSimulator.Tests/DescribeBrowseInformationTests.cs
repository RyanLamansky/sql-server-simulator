using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The browse information <c>sp_describe_first_result_set</c> and
/// <c>sys.dm_exec_describe_first_result_set</c> give, and what a described
/// column of a table reports. Every expectation probed 2026-12-30 against SQL
/// Server 2025.
/// </summary>
[TestClass]
public sealed class DescribeBrowseInformationTests
{
    private static Simulation WithTables()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create schema s2",
            """
            create table p (id int primary key, x int unique, y int);
            create table s2.k (k1 int not null, k2 int not null, v int, primary key (k1, k2))
            """,
            "create view v as select id, y, x + 1 z from p");
        return sim;
    }

    [TestMethod]
    [DataRow("select y from p", 1, "y=dbo.p.y,id=dbo.p.id*#")]
    [DataRow("select y from p", 2, "y=dbo.p.y,ROWSTAT =#")]
    [DataRow("select id, y as q, y + 1 as z from p", 1, "id=dbo.p.id*,q=dbo.p.y,z=")]
    [DataRow("select v, k2 from s2.k", 1, "v=s2.k.v,k2=s2.k.k2*,k1=s2.k.k1*#")]
    [DataRow("select y, z from v", 1, "y=dbo.p.y,z=,id=dbo.p.id*#")]
    [DataRow("select y, z from v", 2, "y=dbo.v.y,z=dbo.v.z,ROWSTAT =#")]
    [DataRow("select count(*) c, y from p group by y", 1, "c=,y=dbo.p.y")]
    [DataRow("select y from p union all select v from s2.k", 1, "y=")]
    [DataRow("select 1 a", 2, "a=,ROWSTAT =#")]
    [DataRow("select y from p", 0, "y=")]
    public void DescribedColumns_NameTheirSource(string query, int mode, string expected)
        => AreEqual(expected, WithTables().ExecuteScalar($"""
            select string_agg(concat(name, '=', source_schema + '.' + source_table + '.' + source_column, iif(is_part_of_unique_key = 1, '*', ''), iif(is_hidden = 1, '#', '')), ',') within group (order by column_ordinal)
            from sys.dm_exec_describe_first_result_set(N'{query}', null, {mode})
            """));

    /// <summary>The key is a unique clustered index's, else the primary key's, else the unique index's with the lowest id, however they were declared.</summary>
    [TestMethod]
    [DataRow("x int not null, y int not null, constraint a unique (y), constraint b unique (x)", "x")]
    [DataRow("x int not null, y int not null, constraint a primary key nonclustered (y), constraint b unique (x)", "y")]
    [DataRow("x int not null, y int not null, constraint a primary key nonclustered (y), constraint b unique clustered (x)", "x")]
    [DataRow("x int not null, y int not null, index i1 clustered (x), constraint b unique (y)", "y")]
    [DataRow("x int null, y int null, constraint a unique (x)", "x")]
    [DataRow("x int not null, y int not null, w int not null, constraint a unique (x, y), constraint b unique (w)", "w")]
    public void TheDescribedKey_IsTheBestUniqueIndex(string columns, string key)
        => AreEqual(key, new Simulation().ExecuteScalar($"""
            create table t ({columns});
            select string_agg(name, ',') from sys.dm_exec_describe_first_result_set(N'select * from t', null, 1) where is_part_of_unique_key = 1
            """));

    /// <summary>A computed column is as nullable as its expression, whatever it declares.</summary>
    [TestMethod]
    [DataRow("a + 1 persisted not null", true)]
    [DataRow("n + 1 persisted not null", true)]
    [DataRow("isnull(a, 0) persisted not null", false)]
    [DataRow("concat(a, 'x') persisted not null", false)]
    [DataRow("n", false)]
    public void AComputedColumn_ReadsAsItsExpression(string expression, bool nullable)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (a int, n int not null, c as {expression}); select c into x from t");
        AreEqual(nullable, sim.ExecuteScalar("select is_nullable from sys.dm_exec_describe_first_result_set(N'select c from t', null, 0)"));
        AreEqual(nullable, sim.ExecuteScalar("select is_nullable from sys.columns where object_id = object_id('x')"));
        IsFalse((bool)sim.ExecuteScalar("select is_nullable from sys.columns where object_id = object_id('t') and name = 'c'")!);
    }

    /// <summary>A CHECK is named, and its column reported, as the table spells it, and a column may be qualified by its table.</summary>
    [TestMethod]
    public void ACheck_NamesItsColumnAsDeclared()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (Amount int, Other int, check (AMOUNT > 0), check (t.other > 1)); alter table t add check (amount < 9)");
        AreEqual("CK__t__Amount__,CK__t__Amount__,CK__t__Other__", sim.ExecuteScalar("select string_agg(left(name, len(name) - 8), ',') within group (order by name) from sys.check_constraints"));
        AreEqual("Amount,Amount,Other", sim.ExecuteScalar("select string_agg(cast(column_name as varchar(max)), ',') within group (order by column_name) from information_schema.constraint_column_usage"));
        AreEqual(3, sim.ExecuteScalar("select count(*) from sys.sql_expression_dependencies where referenced_entity_name = 't'"));
    }
}
