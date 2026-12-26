using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A child row written while its parent goes in another session: whichever is
/// looked for last finds the other, so no child is left without its parent
/// (each probed 2026-12-25 against SQL Server 2025; <c>tools/concurrency</c>
/// holds the captured answers).
/// </summary>
[TestClass]
public sealed class ForeignKeyConcurrencyTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Children = "select string_agg(concat(id, ':', p), ',') within group (order by id) from t";

    private static Simulation Family()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table p (k int not null primary key, v int not null default 0); insert p (k) values (1), (2);
            create table t (id int not null primary key, p int null references p (k)); insert t values (1, 2)
            """);
        return sim;
    }

    [TestMethod]
    [DataRow("insert t values (3, 1)")]
    [DataRow("insert t values (3, 1), (4, 1)")]
    [DataRow("insert t select 3, 1")]
    [DataRow("update t set p = 1 where id = 1")]
    [DataRow("merge t using (values (3, 1)) s (id, p) on t.id = s.id when not matched then insert values (s.id, s.p);")]
    [DataRow("merge t using (values (1, 1)) s (id, p) on t.id = s.id when matched then update set p = s.p;")]
    public async Task ParentDeletedWhileItsChildWaitsToBeWritten_FailsTheChild(string write)
    {
        var sim = Family();
        using var holder = sim.CreateOpenConnection();
        using var child = sim.CreateOpenConnection();
        _ = holder.CreateCommand(write.Contains("(1, 1)", StringComparison.Ordinal) || write.StartsWith("update", StringComparison.Ordinal)
            ? "begin tran; select id from t with (updlock) where id = 1"
            : "set transaction isolation level serializable; begin tran; select id from t where id > 1").ExecuteScalar();
        var blocked = await sim.StartBlocked(child, write, TestContext.CancellationToken);
        AreEqual(1, sim.ExecuteNonQuery("delete p where k = 1"));
        _ = holder.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(547, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        AreEqual("1:2", sim.ExecuteScalar(Children));
    }

    [TestMethod]
    [DataRow("commit", 547, "1:2")]
    [DataRow("rollback", 0, "1:2,3:1")]
    public async Task ChildOfAParentBeingDeleted_IsWrittenAheadOfTheCheckThatWaits(string end, int error, string left)
    {
        var sim = Family();
        using var parent = sim.CreateOpenConnection();
        using var child = sim.CreateOpenConnection();
        _ = parent.CreateCommand("begin tran; delete p where k = 1").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(child, "insert t values (3, 1)", TestContext.CancellationToken);
        AreEqual("1:2,3:1", sim.ExecuteScalar($"{Children} with (nolock)"));
        _ = parent.CreateCommand(end).ExecuteNonQuery();
        if (error == 0)
            _ = await blocked;
        else
            AreEqual(error, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        AreEqual(left, sim.ExecuteScalar(Children));
    }

    /// <summary>A key another transaction wrote since the snapshot is a conflict, not an answer, on either side of the foreign key.</summary>
    [TestMethod]
    [DataRow("delete p where k = 1", "insert t values (3, 1)")]
    [DataRow("delete p where k = 1; insert p values (1, 5)", "insert t values (3, 1)")]
    [DataRow("update p set v = 9 where k = 1", "insert t values (3, 1)")]
    [DataRow("update p set k = 9 where k = 1", "update t set p = 1 where id = 1")]
    [DataRow("insert p values (7, 0)", "insert t values (3, 7)")]
    [DataRow("insert t values (3, 1)", "delete p where k = 1")]
    [DataRow("insert t values (3, 1)", "update p set k = 8 where k = 1")]
    public void KeyWrittenSinceTheSnapshot_IsAnUpdateConflict(string since, string write)
    {
        var sim = Family();
        using var snapshot = sim.CreateOpenConnection();
        _ = snapshot.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from p").ExecuteScalar();
        _ = sim.ExecuteNonQuery(since);
        AreEqual(3960, ThrowsExactly<SimulatedSqlException>(() => snapshot.CreateCommand(write).ExecuteNonQuery()).Number);
        AreEqual(0, snapshot.CreateCommand("select @@trancount").ExecuteScalar());
    }

    /// <summary>
    /// A check through an index judges the index's entry: the key itself, and
    /// the clustered key it carries, but no other column.
    /// </summary>
    [TestMethod]
    [DataRow(", index ip (p)", "delete t where id = 1", 3960)]
    [DataRow(", index ip (p)", "update t set p = 1 where id = 1", 3960)]
    [DataRow(", index ip (p)", "update t set v = 1 where id = 1", 547)]
    [DataRow("", "delete t where id = 1", 3960)]
    [DataRow("", "update t set v = 1 where id = 1", 3960)]
    [DataRow("", "insert t values (9, 2, 0); delete t where id = 9", 547)]
    public void ChildWrittenSinceTheSnapshot_IsJudgedByTheIndexRead(string index, string since, int error)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"""
            alter database current set allow_snapshot_isolation on;
            create table p (k int not null primary key); insert p values (1), (2);
            create table t (id int not null primary key, p int null references p (k), v int not null{index}); insert t values (1, 2, 0)
            """);
        using var snapshot = sim.CreateOpenConnection();
        _ = snapshot.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from p").ExecuteScalar();
        _ = sim.ExecuteNonQuery(since);
        AreEqual(error, ThrowsExactly<SimulatedSqlException>(() => snapshot.CreateCommand("delete p where k = 2").ExecuteNonQuery()).Number);
    }

    [TestMethod]
    [DataRow("k int not null unique nonclustered, u int not null primary key clustered, v int not null", "update p set v = 1 where k = 1", 0)]
    [DataRow("k int not null unique nonclustered, u int not null primary key clustered, v int not null", "update p set u = 5 where k = 1", 3960)]
    [DataRow("k int not null unique nonclustered, u int not null, v int not null", "update p set u = 5 where k = 1", 0)]
    [DataRow("k int not null primary key, u int not null, v int not null", "update p set v = 1 where k = 1", 3960)]
    public void ParentWrittenSinceTheSnapshot_IsJudgedByTheIndexRead(string columns, string since, int error)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"alter database current set allow_snapshot_isolation on; create table p ({columns}); insert p values (1, 1, 0); create table t (id int not null primary key, p int null references p (k))");
        using var snapshot = sim.CreateOpenConnection();
        _ = snapshot.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from p").ExecuteScalar();
        _ = sim.ExecuteNonQuery(since);
        if (error == 0)
            AreEqual(1, snapshot.CreateCommand("insert t values (1, 1)").ExecuteNonQuery());
        else
            AreEqual(error, ThrowsExactly<SimulatedSqlException>(() => snapshot.CreateCommand("insert t values (1, 1)").ExecuteNonQuery()).Number);
    }

    [TestMethod]
    public void KeyUntouchedSinceTheSnapshot_IsNoConflict()
    {
        var sim = Family();
        using var snapshot = sim.CreateOpenConnection();
        _ = snapshot.CreateCommand("set transaction isolation level snapshot; begin tran; select count(*) from p").ExecuteScalar();
        _ = sim.ExecuteNonQuery("update p set v = 9 where k = 2; insert p values (3, 0)");
        _ = snapshot.CreateCommand("insert p values (4, 0); insert t values (3, 1), (4, 4); update p set v = 1 where k = 1; insert t values (5, 1); commit").ExecuteNonQuery();
        AreEqual("1:2,3:1,4:4,5:1", sim.ExecuteScalar(Children));
    }

    [TestMethod]
    [DataRow("commit", 547, "2")]
    [DataRow("rollback", 0, "1,2")]
    public async Task EdgeToANodeBeingDeleted_WaitsForIt(string end, int error, string left)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table n (id int not null primary key) as node; insert n values (1), (2), (3);
            create table e (w int not null primary key, constraint ce connection (n to n)) as edge;
            insert e ($from_id, $to_id, w) select a.$node_id, b.$node_id, 2 from n a, n b where a.id = 2 and b.id = 3
            """);
        using var node = sim.CreateOpenConnection();
        using var edge = sim.CreateOpenConnection();
        _ = edge.CreateCommand("declare @a nvarchar(1000) = (select $node_id from n where id = 1), @b nvarchar(1000) = (select $node_id from n where id = 2); exec sp_set_session_context 'a', @a; exec sp_set_session_context 'b', @b").ExecuteNonQuery();
        _ = node.CreateCommand("begin tran; delete n where id = 1").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(edge, "insert e ($from_id, $to_id, w) values (cast(session_context(N'a') as nvarchar(1000)), cast(session_context(N'b') as nvarchar(1000)), 1)", TestContext.CancellationToken);
        _ = node.CreateCommand(end).ExecuteNonQuery();
        if (error == 0)
            _ = await blocked;
        else
            AreEqual(error, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        AreEqual(left, sim.ExecuteScalar("select string_agg(w, ',') within group (order by w) from e"));
    }

    /// <summary>A node whose edge another session is deleting is still reached when that delete rolls back.</summary>
    [TestMethod]
    [DataRow("", "commit", 0)]
    [DataRow("", "rollback", 547)]
    [DataRow("on delete cascade", "commit", 0)]
    [DataRow("on delete cascade", "rollback", 0)]
    public async Task NodeWhoseEdgeIsBeingDeleted_WaitsForIt(string action, string end, int error)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"""
            create table n (id int not null primary key) as node; insert n values (1), (2);
            create table e (w int not null primary key, constraint ce connection (n to n) {action}) as edge;
            insert e ($from_id, $to_id, w) select a.$node_id, b.$node_id, 1 from n a, n b where a.id = 1 and b.id = 2
            """);
        using var edge = sim.CreateOpenConnection();
        using var node = sim.CreateOpenConnection();
        _ = edge.CreateCommand("begin tran; delete e").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(node, "delete n where id = 1", TestContext.CancellationToken);
        _ = edge.CreateCommand(end).ExecuteNonQuery();
        if (error == 0)
            _ = await blocked;
        else
            AreEqual(error, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        AreEqual(error == 0 ? 0 : 1, sim.ExecuteScalar("select count(*) from e"));
    }

    /// <summary>
    /// A foreign key made while the table it refers to is being written waits
    /// for that write, an ALTER and a CREATE TABLE alike, and is judged by what
    /// comes of it (probed 2026-12-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter table c add constraint fk foreign key (f) references p", true)]
    [DataRow("create table d (f int references p)", false)]
    public async Task ForeignKeyMadeAsItsParentIsWritten_Waits(string make, bool refused)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (k int primary key); create table c (f int); insert c values (5)");
        using var writer = sim.CreateOpenConnection();
        using var maker = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; insert p values (5)").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(maker, make, TestContext.CancellationToken);
        _ = writer.CreateCommand("rollback").ExecuteNonQuery();
        if (refused)
            AreEqual(547, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        else
            _ = await blocked;
    }

    /// <summary>
    /// Rows written under a lock on their whole table, which notes none of them,
    /// are waited for as well, on either side of the key (probed 2026-12-26
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("", "delete c with (tablockx) where pid = 1", "delete p where id = 1", 547)]
    [DataRow("", "delete c with (tablockx) where pid = 1", "delete p from p left join c with (nolock) on c.id < 0 where p.id = 1", 547)]
    [DataRow("on delete cascade", "delete c with (tablockx) where pid = 1", "delete p where id = 1", 0)]
    [DataRow("on delete cascade", "truncate table c", "delete p where id = 1", 0)]
    [DataRow("", "delete p with (tablockx) where id = 2", "insert c values (5, 2)", 0)]
    public async Task WriteUnderATableLock_IsWaitedFor(string action, string held, string write, int refusal)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table p (id int primary key); create table c (id int primary key, pid int references p {action}, index ip (pid)); insert p values (1), (2); insert c values (1, 1)");
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; " + held).ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, write, TestContext.CancellationToken);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
        if (refusal == 0)
            _ = await blocked;
        else
            AreEqual(refusal, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        AreEqual(0, sim.ExecuteScalar("select count(*) from c where pid not in (select id from p)"));
    }
}
