using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A cascade that waits for a child row writes the row as the session it waited
/// for left it: nothing when it was deleted or given another parent, and over
/// its new values otherwise. The other session holds the row in U as the
/// cascade finds it and writes it while the cascade waits.
/// </summary>
[TestClass]
public sealed class CascadeConcurrencyTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Children = "select string_agg(concat(id, ':', isnull(cast(p as varchar(9)), '-'), ':', v), ',') within group (order by id) from t";

    [TestMethod]
    [DataRow("on delete cascade", "delete p where k = 1", "delete t where id = 1", "2:2:0")]
    [DataRow("on delete cascade", "delete p where k = 1", "update t set p = 2 where id = 1", "1:2:0,2:2:0")]
    [DataRow("on delete cascade", "delete p where k = 1", "update t set v = 7 where id = 1", "2:2:0")]
    [DataRow("on delete set null", "delete p where k = 1", "delete t where id = 1", "2:2:0")]
    [DataRow("on delete set null", "delete p where k = 1", "update t set v = 7 where id = 1", "1:-:7,2:2:0")]
    [DataRow("on delete set default", "delete p where k = 1", "update t set v = 7 where id = 1", "1:2:7,2:2:0")]
    [DataRow("on update cascade", "update p set k = 5 where k = 1", "delete t where id = 1", "2:2:0")]
    [DataRow("on update cascade", "update p set k = 5 where k = 1", "update t set v = 7 where id = 1", "1:5:7,2:2:0")]
    [DataRow("on update cascade", "update p set k = 5 where k = 1", "update t set p = 2 where id = 1", "1:2:0,2:2:0")]
    public async Task ChildWrittenWhileACascadeWaitsForIt_IsCascadedAsItStands(string action, string parentWrite, string childWrite, string expected)
    {
        foreach (var end in (string[])["commit", "rollback"])
        {
            var sim = new Simulation();
            _ = sim.ExecuteNonQuery($"""
                create table p (k int not null primary key); insert p values (1), (2);
                create table t (id int not null primary key, p int null default 2 references p (k) {action}, v int not null, index ip (p));
                insert t values (1, 1, 0), (2, 2, 0)
                """);
            using var child = sim.CreateOpenConnection();
            using var parent = sim.CreateOpenConnection();
            _ = child.CreateCommand("begin tran; select id from t with (updlock) where id = 1").ExecuteScalar();
            var blocked = await sim.StartBlocked(parent, $"begin tran; {parentWrite}", TestContext.CancellationToken);
            _ = child.CreateCommand($"{childWrite}; commit").ExecuteNonQuery();
            _ = await blocked;
            if (end == "commit")
            {
                AreEqual(expected, parent.CreateCommand($"commit; {Children}").ExecuteScalar());
                continue;
            }
            // The rows a rollback leaves are the other session's, also once
            // new rows have taken the space of the ones it deleted.
            _ = parent.CreateCommand("rollback").ExecuteNonQuery();
            var left = childWrite.StartsWith("delete", StringComparison.Ordinal) ? "2:2:0" : childWrite.Contains("p = 2", StringComparison.Ordinal) ? "1:2:0,2:2:0" : "1:1:7,2:2:0";
            AreEqual(left, sim.ExecuteScalar(Children));
            _ = sim.ExecuteNonQuery("insert t select value, 2, 1 from generate_series(10, 2000)");
            AreEqual(left, sim.ExecuteScalar(Children.Replace("from t", "from t where v <> 1", StringComparison.Ordinal)));
        }
    }

    /// <summary>A cascade counts each child row's lock once toward escalation, whatever it writes to the row.</summary>
    [TestMethod]
    [DataRow("on update cascade", "update p set k = 5 where k = 1")]
    [DataRow("on delete set null", "delete p where k = 1")]
    [DataRow("on delete cascade", "delete p where k = 1")]
    public void CascadeOverFewerRowsThanEscalate_LeavesTheTableToOthers(string action, string write)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"""
            create table p (k int not null primary key); insert p values (1), (2);
            create table t (id int not null primary key, p int null references p (k) {action});
            insert t select value, 1 from generate_series(1, 4000)
            """);
        using var parent = sim.CreateOpenConnection();
        _ = parent.CreateCommand($"begin tran; {write}").ExecuteNonQuery();
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (5000, 2)"));
    }

    [TestMethod]
    public async Task EdgeDeletedWhileACascadeWaitsForIt_StaysDeleted()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table n (id int not null primary key) as node; insert n values (1), (2);
            create table e (w int not null primary key, constraint ce connection (n to n) on delete cascade) as edge;
            insert e ($from_id, $to_id, w) select a.$node_id, b.$node_id, a.id from n a cross join n b where a.id <> b.id
            """);
        using var edges = sim.CreateOpenConnection();
        using var nodes = sim.CreateOpenConnection();
        _ = edges.CreateCommand("begin tran; select w from e with (updlock) where w = 1").ExecuteScalar();
        var blocked = await sim.StartBlocked(nodes, "begin tran; delete n where id = 1", TestContext.CancellationToken);
        _ = edges.CreateCommand("delete e where w = 1; commit").ExecuteNonQuery();
        _ = await blocked;
        _ = nodes.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual("2", sim.ExecuteScalar("select string_agg(w, ',') from e"));
    }
}
