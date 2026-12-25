using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The columns an XML method reads through <c>sql:column</c>, wherever the
/// method stands (probed 2026-12-25 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class XmlSqlColumnTests
{
    [TestMethod]
    [DataRow("select x.value('sql:column(\"b\")', 'int') from (select x, b + 1 b from t) d", "43,44")]
    [DataRow("select x.value('sql:column(\"d.b\")', 'int') from (select x, b + 1 b, c from t) d", "43,44")]
    [DataRow("select x.value('sql:column(\"b\")', 'int') from v", "43,44")]
    [DataRow("with n as (select x, b * 2 b from t) select x.value('sql:column(\"b\")', 'int') from n", "84,86")]
    [DataRow("select sum(x.value('sql:column(\"b\")', 'int')) from (select x, b + 1 b from t) d", "87")]
    [DataRow("select (select t.x.value('sql:column(\"t.b\")', 'int')) from t", "42,43")]
    [DataRow("select (select count(*) from t.x.nodes('/a[sql:column(\"t.b\") = 42]') z(n)) from t", "1,0")]
    [DataRow("select id from t order by x.value('sql:column(\"b\")', 'int') desc", "2,1")]
    [DataRow("update t set c = x.value('sql:column(\"b\")', 'int'); select c from t", "42,43")]
    [DataRow("update z set c = x.value('sql:column(\"z.b\")', 'int') from t z; select c from t", "42,43")]
    [DataRow("merge t using (select 1 id) s on s.id = t.id when matched then update set c = t.x.value('sql:column(\"t.b\")', 'int'); select c from t", "42,8")]
    [DataRow("update d set x.modify('replace value of (/a/text())[1] with sql:column(\"b\")') from (select x, b + 1 b from t) d; select x.value('/a[1]', 'int') from t", "43,44")]
    [DataRow("update v set x.modify('insert <z>{sql:column(\"b\")}</z> into (/a)[1]'); select x.value('(/a/z)[1]', 'int') from t", "43,44")]
    [DataRow("update t set x.modify('delete /a[sql:column(\"b\") = 42]'); select isnull(x.value('/a[1]', 'int'), 0) from t", "0,6")]
    public void SqlColumn_ReadsItsColumn(string statement, string expected)
        => AreEqual(expected, string.Join(',', Extensions.FirstColumn(Table().CreateOpenConnection(), statement)));

    /// <summary>A joined write through a view or derived table finds the rows of a table holding <c>xml</c>, which nothing compares.</summary>
    [TestMethod]
    [DataRow("update d set c = 1 from (select x, b, c from t) d; select sum(c) from t", 2)]
    [DataRow("update d set x = '<z/>' from (select x, b from t) d; select count(*) from t where x.exist('/z') = 1", 2)]
    [DataRow("update v set c = 9 from v join t on t.id = v.id; select sum(c) from t", 18)]
    [DataRow("delete d from (select x, b from t) d; select count(*) from t", 0)]
    public void JoinedWrite_OverAnXmlColumn(string statement, int expected)
        => AreEqual(expected, Table().ExecuteScalar(statement));

    private static Simulation Table()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int not null primary key, b int, c int, x xml); insert t values (1, 42, 7, '<a>5</a>'), (2, 43, 8, '<a>6</a>')",
            "create view v as select id, x, b + 1 b, c from t");
        return sim;
    }
}
