using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A lock hint on a reference to a view or CTE reaches every table beneath it,
/// at any depth (probed 2026-12-25 against SQL Server 2025; <c>tools/concurrency</c>
/// holds the captured answers).
/// </summary>
[TestClass]
public sealed class ViewLockHintTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Simulation Views()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table q (id int not null primary key, v int not null); insert q values (1, 0), (2, 0); create table r (id int not null primary key, v int not null); insert r values (1, 0), (2, 0)",
            "create view w as select * from q",
            "create view nested as select id, v from w",
            "create view joined as select r.id, q.v from r join q on q.id = r.id",
            "create view asked as select id, (select max(v) from q where q.id = r.id) v from r",
            "create view united as select * from q where id = 1 union all select * from q where id = 2",
            "create view committed as select * from q with (readcommittedlock)",
            "create function f() returns table as return (select * from w)",
            "create view called as select * from f()",
            "create view inner_cte as with n as (select * from q) select * from n",
            "create synonym s for w");
        return sim;
    }

    [TestMethod]
    [DataRow("w with (nolock)", "")]
    [DataRow("w x (nolock)", "")]
    [DataRow("w with (readuncommitted)", "")]
    [DataRow("nested with (nolock)", "")]
    [DataRow("joined with (nolock)", "")]
    [DataRow("asked with (nolock)", "")]
    [DataRow("united with (nolock)", "")]
    [DataRow("called with (nolock)", "")]
    [DataRow("inner_cte with (nolock)", "")]
    [DataRow("s with (nolock)", "")]
    [DataRow("(select v, id from w with (nolock)) d", "")]
    [DataRow("n with (nolock)", "with n as (select * from q)")]
    [DataRow("n with (nolock)", "with n (v, id) as (select v, id from q)")]
    [DataRow("n with (nolock)", "with m as (select * from q), n as (select * from m)")]
    [DataRow("n with (nolock)", "with n as (select * from nested)")]
    public void Nolock_ReadsWhatIsUncommittedBeneath(string source, string prefix)
    {
        var sim = Views();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update q set v = 5 where id = 1").ExecuteNonQuery();
        var read = $"{prefix} select v from {source} where id = 1";
        // Twice, the second time from a cached plan.
        AreEqual(5, sim.ExecuteScalar(read));
        AreEqual(5, sim.ExecuteScalar(read));
        AreEqual(5, sim.ExecuteScalar($"{prefix} select (select max(v) from {source})"));
        var waits = read.Replace("nolock", "nowait", StringComparison.Ordinal).Replace("readuncommitted", "nowait", StringComparison.Ordinal);
        _ = sim.AssertSqlError(waits, 1222);
    }

    [TestMethod]
    [DataRow("w with (readpast)", 1)]
    [DataRow("joined with (readpast)", 1)]
    [DataRow("w with (nowait)", 1222)]
    [DataRow("nested with (nowait)", 1222)]
    public void OtherHints_ReachTheTableToo(string source, int outcome)
    {
        var sim = Views();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update q set v = 5 where id = 1").ExecuteNonQuery();
        if (outcome == 1222)
            _ = sim.AssertSqlError($"select count(*) from {source}", outcome);
        else
            AreEqual(outcome, sim.ExecuteScalar($"set lock_timeout 0; select count(*) from {source}"));
    }

    [TestMethod]
    [DataRow("select * from w with (updlock)", "KEY U")]
    [DataRow("select * from nested with (repeatableread)", "KEY S")]
    [DataRow("select * from called with (xlock)", "KEY X")]
    [DataRow("select * from w with (holdlock)", "KEY RangeS-S")]
    [DataRow("with n as (select * from q) select * from n with (updlock)", "KEY U")]
    [DataRow("with n as (select * from q) select a.id from n a with (updlock) join n b on b.id = a.id", "KEY U")]
    [DataRow("insert r select id + 10, v from w with (updlock)", "KEY U")]
    [DataRow("update r set v = w.v from r join w with (updlock) on w.id = r.id", "KEY U")]
    [DataRow("merge r using w with (updlock) on w.id = r.id when matched then update set v = w.v;", "KEY U")]
    [DataRow("with n as (select * from q) merge r using n with (updlock) on n.id = r.id when matched then update set v = n.v;", "KEY U")]
    public void LocksAskedForAbove_AreHeldBeneath(string statement, string held)
    {
        var sim = Views();
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand($"begin tran; {statement}").ExecuteNonQuery();
        AreEqual(held, connection.CreateCommand("""
            select distinct concat(l.resource_type, ' ', l.request_mode) from sys.dm_tran_locks l join sys.partitions p on p.hobt_id = l.resource_associated_entity_id
            where l.resource_type = 'KEY' and p.object_id = object_id('q')
            """).ExecuteScalar());
    }

    /// <summary>A hint is its own reference's: the table named beside the view, and the CTE's other reference, are read as they were.</summary>
    [TestMethod]
    [DataRow("select a.id from w a with (nolock) join q b on b.id = a.id")]
    [DataRow("with n as (select * from q) select a.id from n a with (nolock) join n b on b.id = a.id")]
    public void ReferenceWithoutTheHint_Waits(string read)
    {
        var sim = Views();
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update q set v = 5 where id = 1").ExecuteNonQuery();
        _ = sim.AssertSqlError($"set lock_timeout 0; {read}", 1222);
        AreEqual(1, sim.ExecuteScalar($"set lock_timeout 0; {read.Replace("on b.id", "with (nolock) on b.id", StringComparison.Ordinal)}"));
    }

    /// <summary>What one list can't hold together conflicts between the view and its table too, as the batch compiles.</summary>
    [TestMethod]
    [DataRow("nolock", "nolock", 0)]
    [DataRow("nolock", "rowlock", 4138)]
    [DataRow("nolock", "holdlock", 4138)]
    [DataRow("nolock", "readpast", 650)]
    [DataRow("readpast", "holdlock", 650)]
    [DataRow("updlock", "xlock", 4138)]
    [DataRow("updlock", "rowlock", 0)]
    [DataRow("updlock", "readcommittedlock", 0)]
    [DataRow("tablock", "tablockx", 4138)]
    [DataRow("rowlock", "paglock", 4138)]
    [DataRow("readcommitted", "readcommittedlock", 4138)]
    [DataRow("nowait", "nolock", 0)]
    public void HintsAboveAndBeneath_ConflictAsInOneList(string above, string beneath, int error)
    {
        foreach (var (one, two) in ((string, string)[])[(above, beneath), (beneath, above)])
        {
            var sim = Views();
            sim.ExecuteBatches($"create view hinted as select * from q with ({two})", "create view over_hinted as select * from hinted");
            foreach (var read in (string[])[$"select count(*) from hinted with ({one})", $"select count(*) from over_hinted with ({one})", $"with n as (select * from q with ({two})) select count(*) from n with ({one})"])
            {
                if (error == 0)
                {
                    AreEqual(2, sim.ExecuteScalar(read));
                    continue;
                }
                _ = sim.AssertSqlError(read, error);
                // Msg 650 waits for the statement to run, which a RETURN ahead
                // of it keeps from happening.
                if (error == 4138)
                    sim.AssertSqlError($"return; {read}", error, "Conflicting locking hints are specified for table \"q\". This may be caused by a conflicting hint specified for a view.");
            }
        }
    }

    /// <summary>A cursor plans a view's body itself, whose subqueries wait and take hints as its rows do.</summary>
    [TestMethod]
    [DataRow("")]
    [DataRow("static")]
    [DataRow("keyset")]
    [DataRow("dynamic")]
    [DataRow("fast_forward")]
    public void CursorOverAViewsSubquery_ReadsAsItsStatementWould(string kind)
    {
        var sim = Views();
        sim.ExecuteBatches("create view over_asked as select * from asked");
        using var writer = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update q set v = 5 where id = 1").ExecuteNonQuery();
        foreach (var source in (string[])["asked", "over_asked", "(select * from asked) d"])
            _ = sim.AssertSqlError($"set lock_timeout 0; declare c cursor local {kind} for select v from {source}; open c; fetch c", 1222);
        AreEqual(5, sim.ExecuteScalar($"declare c cursor local {kind} for select v from asked with (nolock); open c; fetch c"));
        AreEqual(5, sim.ExecuteScalar($"declare c cursor local {kind} for select v from over_asked with (nolock); open c; fetch c"));
    }

    /// <summary>A query locks the tables it names as it starts, those its views' and functions' bodies name among them, whether or not it reads their rows, and from a kept plan as from a new one.</summary>
    [TestMethod]
    [DataRow("select * from held where 1 = 0")]
    [DataRow("select * from over_held where 1 = 0")]
    [DataRow("select * from w with (tablockx) where 1 = 0")]
    [DataRow("select * from held_by(1) where 1 = 0")]
    [DataRow("select top 0 * from held")]
    [DataRow("select e.id from e cross apply (select top 1 * from held where held.id >= e.id) x")]
    [DataRow("select case when id < 0 then (select max(v) from held) end from r")]
    [DataRow("insert e select id from held where 1 = 0")]
    [DataRow("merge e using held on held.id = e.id when matched then delete;")]
    public void HintBeneathRowsNotRead_LocksItsTable(string statement)
    {
        var sim = Views();
        sim.ExecuteBatches(
            "create table e (id int not null primary key)",
            "create view held as select * from q with (tablockx)",
            "create view over_held as select * from held",
            "create function held_by(@least int) returns table as return (select * from q with (tablockx) where id >= @least)");
        using var connection = sim.CreateOpenConnection();
        for (var run = 0; run < 3; run++)
        {
            _ = connection.CreateCommand("begin tran").ExecuteNonQuery();
            _ = connection.CreateCommand(statement).ExecuteNonQuery();
            AreEqual("X", connection.CreateCommand("select request_mode from sys.dm_tran_locks where resource_type = 'OBJECT' and resource_associated_entity_id = object_id('q')").ExecuteScalar(), $"run {run}");
            _ = connection.CreateCommand("rollback").ExecuteNonQuery();
        }
    }

    /// <summary>Each level parses once, where parsing it for its columns and again for its hints would double the work at every one.</summary>
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void ViewsNestedUnderHints_ParseOnceALevel()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(["create table q (id int not null primary key); insert q values (1), (2)", "create view v0 as select * from q", .. Enumerable.Range(1, 28).Select(static i => $"create view v{i} as select * from v{i - 1} with (nolock)")]);
        AreEqual(2, sim.ExecuteScalar("select count(*) from v28 with (nolock)"));
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void FunctionsNested_BindOnceALevel()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(["create table q (id int not null primary key); insert q values (1), (2)", "create function f0() returns table as return (select * from q)", .. Enumerable.Range(1, 28).Select(static i => $"create function f{i}() returns table as return (select * from f{i - 1}())")]);
        AreEqual(2, sim.ExecuteScalar("select count(*) from f28()"));
        AreEqual(2, sim.ExecuteScalar("select count(*) from f28()"));
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow("", " with (nolock)", 600)]
    [DataRow(" with (nolock)", " with (nolock)", 600)]
    [DataRow(" with (nolock)", "", 600)]
    public void CtesReadingOneAnother_ParseOnceForAHint(string between, string last, int depth)
        => AreEqual(2, Views().ExecuteScalar($"with n0 as (select * from q), {string.Join(", ", Enumerable.Range(1, depth).Select(i => $"n{i} as (select * from n{i - 1}{between})"))} select count(*) from n{depth}{last}"));

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void CtesReadTwiceUnderAHint_ParseOnce()
        => AreEqual(0, Views().ExecuteScalar($"with n0 as (select * from q where id < 0), {string.Join(", ", Enumerable.Range(1, 14).Select(static i => $"n{i} as (select a.id from n{i - 1} a with (nolock) join n{i - 1} b with (nolock) on b.id = a.id)"))} select count(*) from n14 with (nolock)"));

    [TestMethod]
    public void RecursiveCte_TakesTheHint()
        => AreEqual(5, new Simulation().ExecuteScalar("with n as (select 1 i union all select i + 1 from n where i < 5) select max(i) from n with (nolock)"));
}
