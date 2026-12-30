using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What the arguments of a FROM source may name: an APPLY's left side since the
/// last comma and the enclosing queries, settled as the batch compiles. Every
/// expectation was read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class FromArgumentBindingTests
{
    private static Simulation Create()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (k int, doc nvarchar(100), x xml, w int); create table b (k int, v int, y xml);
            insert a values (1, '[1]', '<r><i>1</i></r>', 5); insert b values (1, 100, '<r><i>7</i></r>')
            """);
        _ = sim.ExecuteNonQuery("create function dbo.multi (@a int) returns @t table (q int) as begin insert @t values (@a), (@a + 1); return end");
        _ = sim.ExecuteNonQuery("create function dbo.inlined (@a int) returns table as return select @a q");
        return sim;
    }

    [TestMethod]
    [DataRow("select a.k from a, b cross apply openjson(a.doc) o", 4104)]
    [DataRow("select a.k from a, b cross apply openjson(doc) o", 207)]
    [DataRow("select a.k from a, b cross apply openjson('[1]', a.doc) o", 4104)]
    [DataRow("select a.k from a, b cross apply dbo.multi(a.k) o", 4104)]
    [DataRow("select a.k from a, b cross apply dbo.inlined(a.k) o", 4104)]
    [DataRow("select a.k from a, b cross apply dbo.multi(w) o", 207)]
    [DataRow("select * from dbo.multi(nope) o", 207)]
    [DataRow("select * from openjson(a.nope) o", 4104)]
    [DataRow("if 1 = 0 select * from dbo.multi(a.nope) o", 4104)]
    [DataRow("select a.k from a where 1 = 0 and exists (select 1 from dbo.multi(a.nope) o)", 207)]
    [DataRow("create procedure p as select a.k from a cross apply openjson(a.nope) o", 207)]
    [DataRow("select a.k from a, b cross apply a.x.nodes('/r/i') n(i)", 107)]
    [DataRow("select a.k from a, b cross apply x.nodes('/r/i') n(i)", 207)]
    [DataRow("select a.k from a cross apply a.w.nodes('/r/i') n(i)", 9506)]
    public void AName_ItDoesntSee(string query, int number) =>
        AreEqual(number, ThrowsExactly<SimulatedSqlException>(() => Create().ExecuteNonQuery(query)).Number);

    [TestMethod]
    [DataRow("select count(*) from a, b cross apply dbo.multi(b.v) o", 2)]
    [DataRow("select count(*) from b, a cross apply openjson(a.doc) o", 1)]
    [DataRow("select count(*) from a, b cross apply b.y.nodes('/r/i') n(i)", 1)]
    [DataRow("select (select count(*) from b, b c cross apply dbo.multi(a.k) o) from a", 2)]
    [DataRow("select (select count(*) from b, b c cross apply a.x.nodes('/r/i') n(i)) from a", 1)]
    public void AName_ItSees(string query, int expected) => AreEqual(expected, Create().ExecuteScalar(query));
}
