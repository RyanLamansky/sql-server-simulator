using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// An inline function whose <c>SELECT *</c> table changed since its CREATE
/// reads the names recorded then over the body's columns by position, as a
/// view does (probed 2026-12-25 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class InlineFunctionDriftTests
{
    private static Simulation Changed(params string[] changes)
    {
        var sim = new Simulation();
        sim.ExecuteBatches([
            "create table t (id int not null primary key, v int not null); insert t values (1, 10), (2, 20); create table u (k int not null primary key, w int not null); insert u values (1, 100)",
            "create type keys as table (k int)",
            "create function f() returns table as return (select * from t)",
            "create function crossed() returns table as return (select * from t cross join u)",
            "create function argued(@a int = 5) returns table as return (select *, @a a from t)",
            "create function keyed(@k keys readonly) returns table as return (select t.*, 1 one from t join @k k on k.k = t.id)",
            "create function nested() returns table as return (select * from f())",
            "create view over_f as select * from f()",
            .. changes]);
        return sim;
    }

    private static string Rows(Simulation sim, string query)
    {
        using var connection = sim.CreateOpenConnection();
        using var reader = connection.CreateCommand(query).ExecuteReader();
        var rows = new List<string>();
        do
        {
            rows.Add(string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)));
            while (reader.Read())
                rows.Add(string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(reader.GetValue)));
        }
        while (reader.NextResult());
        return string.Join(' ', rows);
    }

    private const string Added = "alter table t add z varchar(9) not null default 'zed'";

    [TestMethod]
    [DataRow("select * from f()", "id,v 1,10 2,20")]
    [DataRow("select v from f()", "v 10 20")]
    [DataRow("select v from f() where id = 2", "v 20")]
    [DataRow("select * from crossed()", "id,v,k,w 1,10,zed,1 2,20,zed,1")]
    [DataRow("select w from crossed()", "w 1 1")]
    [DataRow("select k from crossed() where k = 'zed' and id = 1", "k zed")]
    [DataRow("select * from argued(77)", "id,v,a 1,10,zed 2,20,zed")]
    [DataRow("select a from argued(default) order by id", "a zed zed")]
    [DataRow("declare @k keys; insert @k values (2); select * from keyed(@k)", "id,v,one 2,20,zed")]
    [DataRow("select * from nested()", "id,v 1,10 2,20")]
    [DataRow("select * from over_f", "id,v 1,10 2,20")]
    [DataRow("select u.k, x.v from u cross apply argued(u.k) x where x.id = u.k", "k,v 1,10")]
    [DataRow("select count(*) n, max(v) m from f()", "n,m 2,20")]
    public void ColumnAdded_ShiftsThoseAfterIt(string query, string expected)
    {
        var sim = Changed(Added);
        AreEqual(expected, Rows(sim, query));
        AreEqual(expected, Rows(sim, query));
    }

    [TestMethod]
    public void ChangeAfterACall_IsSeenByTheNext()
    {
        var sim = Changed();
        AreEqual("id,v,k,w 1,10,1,100 2,20,1,100", Rows(sim, "select * from crossed()"));
        _ = sim.ExecuteNonQuery(Added);
        AreEqual("id,v,k,w 1,10,zed,1 2,20,zed,1", Rows(sim, "select * from crossed()"));
        sim.ExecuteBatches("drop table t", "create table t (id bigint not null primary key, x varchar(5) null); insert t values (3, 'x')");
        AreEqual("id,v 3,x", Rows(sim, "select * from f()"));
        _ = sim.ExecuteNonQuery("exec sp_refreshsqlmodule 'f'");
        AreEqual("id,x 3,x", Rows(sim, "select * from f()"));
    }

    [TestMethod]
    public void Writes_ReachTheRecordedColumns()
    {
        var sim = Changed("alter table t drop column v", "alter table t add v varchar(5) null, y int not null default 4");
        AreEqual("id,v,y 1,abc,4 2,,4", Rows(sim, "update f() set v = 'abc' where id = 1; select * from t"));
        AreEqual("id,v,y 1,abc,4 2,j,4", Rows(sim, "update x set v = 'j' from f() x join t on t.id = x.id where x.id = 2; select * from t"));
        _ = sim.AssertSqlError("update f() set y = 3", 207);
        _ = sim.AssertSqlError("delete f() where y = 3", 207);
        _ = sim.AssertSqlError("select y from f()", 207);
        AreEqual("n 1", Rows(sim, "delete f() where v = 'j'; select count(*) n from t"));
    }

    [TestMethod]
    [DataRow("update f() set id = 5")]
    [DataRow("select t.id from t cross apply f() x")]
    [DataRow("select * from nested()")]
    public void ColumnsMissing_IsMsg4502(string statement)
        => _ = Changed("alter table t drop column v").AssertSqlError(statement, 4502);

    /// <summary>A function binds, reads and writes in its own database, whatever the caller's holds under the same names, and what one caller's bind keeps serves the next.</summary>
    [TestMethod]
    public void CalledFromAnotherDatabase_BindsInItsOwn()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create database other",
            "use other; create table t (a int not null, s varchar(9) masked with (function = 'default()') null); insert t values (1, 'secret')",
            "use other; exec('create function f() returns table as return (select * from t)')",
            "use other; create user low without login; grant select on f to low",
            "use simulated; create table t (a bigint not null); insert t values (100)");
        AreEqual("a,s 1,secret", Rows(sim, "select * from other.dbo.f()"));
        AreEqual("a,s 1,xxxx", Rows(sim, "use other; execute as user = 'low'; select * from f()"));
        AreEqual("a,s 5,secret", Rows(sim, "update other.dbo.f() set a = 5; select * from other.dbo.t"));
        AreEqual("a 100", Rows(sim, "select * from t"));
        _ = sim.ExecuteNonQuery("drop table t");
        AreEqual("a,s 5,secret", Rows(sim, "select * from other.dbo.f()"));
    }

    /// <summary>A parameter with no value yet settles from its type wherever a body reads one, so the columns bind and take the masks and changes their table has.</summary>
    [TestMethod]
    [DataRow("select top (@n) * from t")]
    [DataRow("select top (@n) percent * from t order by id")]
    [DataRow("select * from t order by id offset @n - 5 rows")]
    [DataRow("select * from t order by id offset 0 rows fetch next @n rows only")]
    [DataRow("select * from t where id <= 10 / @n")]
    public void ParameterInARowLimit_BindsTheColumns(string body)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int not null, v int null, s varchar(9) null); insert t values (1, 10, 'secret')",
            $"create function f(@n int) returns table as return ({body})",
            "create user u without login; grant select on f to u",
            "alter table t alter column s add masked with (function = 'default()'); alter table t add z varchar(9) null");
        AreEqual("id,v,s 1,10,xxxx", Rows(sim, "execute as user = 'u'; select * from f(5)"));
        AreEqual("id,v,s 1,10,secret", Rows(sim, "select * from f(5)"));
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void FunctionsNamingEachOther_AreRefused()
    {
        // Defined one after the other they stand, and reading either is refused.
        var sim = Changed(
            "create function g() returns table as return (select * from f())",
            "alter function f() returns table as return (select * from g())",
            "create view a as select * from t",
            "create view b as select * from a",
            "alter view a as select * from b");
        foreach (var (read, named) in ((string, string)[])[("f()", "f"), ("g()", "g"), ("dbo.g()", "g"), ("a", "a"), ("b", "b")])
        {
            var refused = sim.AssertSqlError($"select * from {read}", 4429);
            AreEqual($"View or function '{named}' contains a self-reference. Views or functions cannot reference themselves directly or indirectly.", refused.Errors[0].Message);
            AreEqual(4413, refused.Errors[1].Number);
        }
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void ChainOverAMissingTable_IsLookedForOnce()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(["create table q (id int)", "create function c0() returns table as return (select * from q)", .. Enumerable.Range(1, 24).Select(static i => $"create function c{i}() returns table as return (select * from c{i - 1}())"), "create view v0 as select * from q", .. Enumerable.Range(1, 24).Select(static i => $"create view v{i} as select * from v{i - 1}"), "drop table q"]);
        _ = sim.AssertSqlError("select * from c24()", 208);
        _ = sim.AssertSqlError("select * from v24", 208);
    }
}
