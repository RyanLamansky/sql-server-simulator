using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a table refuses, fills in or keeps up holds by whichever route a row
/// is written: an alias, a view, a CTE, an <c>OUTPUT INTO</c>, a bulk load, a
/// cascade (each probed 2026-12-26 against SQL Server 2025).
/// </summary>
[TestClass]
public class WriteRouteRulesTests
{
    private const string History = """
        create table h (id int not null primary key, v int, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.hh));
        insert h (id, v) values (1, 1); update h set v = 2; create table t (id int)
        """;

    [TestMethod]
    [DataRow("delete hh", 13560)]
    [DataRow("delete x from hh x", 13560)]
    [DataRow("update x set v = 7 from hh x", 13561)]
    [DataRow("delete x from hh x join h on h.id = x.id", 13560)]
    [DataRow("delete w", 13560)]
    [DataRow("delete w where 1 = 0", 13560)]
    [DataRow("update w set v = 7", 13561)]
    [DataRow("merge w using (select 1 x) s on 1 = 1 when matched then delete;", 13562)]
    [DataRow("with c as (select * from hh) delete c", 13560)]
    [DataRow("merge jv using (select 1 a) x on jv.id = x.a when matched then update set v = 60;", 13562)]
    [DataRow("merge jv using (select 1 a) x on jv.id = x.a when matched then delete;", 13562)]
    [DataRow("insert w (id, v, s, e) values (5, 5, '2000-01-01', '2001-01-01')", 13559)]
    [DataRow("insert t output inserted.id, 1, '2000-01-01', '2001-01-01' into hh values (1)", 13559)]
    [DataRow("bulk insert hh from '/rows.txt'", 13559)]
    public void HistoryTable_TakesNoWrite(string statement, int number)
    {
        var simulation = new Simulation { OpenServerFile = static (_, _) => new MemoryStream("5\t5\t2000-01-01\t2001-01-01\n"u8.ToArray()) };
        _ = simulation.ExecuteNonQuery(History);
        _ = simulation.ExecuteNonQuery("create view w as select * from hh");
        _ = simulation.ExecuteNonQuery("create table j (id int, n int); insert j values (1, 1)");
        _ = simulation.ExecuteNonQuery("create view jv as select hh.id, hh.v, j.n from dbo.hh join dbo.j on j.id = hh.id");
        _ = simulation.ExecuteNonQuery("update jv set n = 2; merge jv using (select 1 a) x on jv.id = x.a when matched then update set n = 3;");
        _ = simulation.AssertSqlError(statement, number);
        AreEqual("1:1", simulation.ExecuteScalar("select string_agg(concat(id, ':', v), ',') from hh"));
    }

    [TestMethod]
    [DataRow("insert t output inserted.id, 1, '2000-01-01', '2001-01-01' into h (id, v, s, e) values (3)", 13536)]
    [DataRow("insert t output inserted.id, 1, '2000-01-01', '2001-01-01' into h values (3)", 13536)]
    [DataRow("insert t output inserted.id, 0x01 into rv (id, r) values (1)", 273)]
    [DataRow("insert t output inserted.id into rv values (1)", 213)]
    [DataRow("insert t output inserted.id, 2 into p values (1)", 33504)]
    public void OutputInto_RefusesWhatAnInsertDoes(string statement, int number)
    {
        var simulation = Targets();
        _ = simulation.AssertSqlError(statement, number);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    [DataRow("insert t output inserted.id, 1 into h (id, v) values (4)", "select count(*) from h where id = 4 and v = 1 and s > '2020' and e > '9999'")]
    [DataRow("insert t output inserted.id, 1 into hd values (4)", "select count(*) from hd where id = 4 and v = 1 and s > '2020' and e > '9999'")]
    [DataRow("insert t output inserted.id, null into rv values (4)", "select count(*) from rv where id = 4 and r > 0x00")]
    [DataRow("insert t output inserted.id into rv (id) values (4)", "select count(*) from rv where id = 4 and r > 0x00")]
    [DataRow("insert t output inserted.id into n (id) values (4)", "select count(*) from n where id = 4 and $node_id is not null")]
    [DataRow("insert t output inserted.id, 1 into p values (4)", "select count(*) from p where id = 4")]
    public void OutputInto_FillsInWhatAnInsertDoes(string statement, string check)
    {
        var simulation = Targets();
        _ = simulation.ExecuteNonQuery(statement);
        AreEqual(1, simulation.ExecuteScalar(check));
    }

    /// <summary>A list without names takes a sparse column set's value in place of its columns'.</summary>
    [TestMethod]
    public void OutputInto_FillsAColumnSet()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int); create table d (id int, a int sparse, b int sparse, cs xml column_set for all_sparse_columns)");
        _ = simulation.ExecuteNonQuery("insert t output inserted.id, '<a>5</a>' into d values (1); insert t output inserted.id, 7 into d (id, b) values (2)");
        AreEqual("1:5:,2::7", simulation.ExecuteScalar("select string_agg(concat(id, ':', a, ':', b), ',') from d"));
    }

    /// <summary>A block predicate judges what a MERGE through a join view changes, as it does an UPDATE's.</summary>
    [TestMethod]
    [DataRow("after update", "update set tenant = 2")]
    [DataRow("before update", "update set o = 2")]
    [DataRow("before delete", "delete")]
    public void JoinViewMerge_MeetsBlockPredicates(string operation, string action)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            $"create table p (id int, tenant int, o int); create table q (id int); insert p values (1, {(operation.StartsWith("before", StringComparison.Ordinal) ? 2 : 1)}, 1); insert q values (1)",
            "create view pv as select p.id, p.tenant, p.o, q.id as qid from dbo.p join dbo.q on q.id = p.id",
            "create function dbo.f (@t int) returns table with schemabinding as return select 1 as ok where @t = 1",
            $"create security policy sp add block predicate dbo.f(tenant) on dbo.p {operation} with (state = on)");
        _ = simulation.AssertSqlError($"merge pv using (select 1 a) s on pv.id = s.a when matched then {action};", 33504);
        AreEqual(1, simulation.ExecuteScalar("select count(*) from p where o = 1"));
    }

    private static Simulation Targets()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            History,
            "create table hd (id int not null primary key, v int, s datetime2 generated always as row start hidden not null, e datetime2 generated always as row end hidden not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.hdh))",
            "create table rv (id int not null, r rowversion); create table p (id int, tenant int)",
            "create table n (id int) as node",
            "create function dbo.f (@t int) returns table with schemabinding as return select 1 as ok where @t = 1",
            "create security policy sp add block predicate dbo.f(tenant) on dbo.p after insert with (state = on)");
        return simulation;
    }

    /// <summary>A unique index on a view judges the rows of every statement that feeds it, whatever wrote them.</summary>
    [TestMethod]
    [DataRow("insert t output inserted.id + 1, 5 into b values (1)")]
    [DataRow("update b set k = 5 output inserted.id + 10, 5 into b where id = 1")]
    [DataRow("delete t output 11, 5 into b")]
    [DataRow("delete g where id = 3")]
    [DataRow("delete x from g x where x.id = 3")]
    [DataRow("delete g output deleted.id where id = 3")]
    [DataRow("merge g using (values (3)) s (id) on g.id = s.id when matched then delete;")]
    [DataRow("delete gp where id = 3")]
    public void IndexedView_JudgesEveryRoute(string statement)
    {
        var simulation = Views();
        _ = simulation.AssertSqlError(statement, 2601);
        AreEqual("1,3,3,1", simulation.ExecuteScalar("select concat((select count(*) from b), ',', (select count(*) from g), ',', (select count(*) from gp), ',', (select count(*) from t))"));
        _ = simulation.ExecuteNonQuery("update b set k = k; update g set grp = grp");
    }

    /// <summary>It judges them before any trigger, which could commit them or take the duplicate away.</summary>
    [TestMethod]
    [DataRow("create trigger tr on g after delete as delete g where id = 2", "merge g using (values (3)) s (id) on g.id = s.id when matched then delete;")]
    [DataRow("create trigger tr on g after delete as delete g where id = 2", "delete g where id = 3")]
    [DataRow("create trigger tr on g after delete as commit", "merge g using (values (3)) s (id) on g.id = s.id when matched then delete;")]
    [DataRow("create trigger tr on t after update as delete b where id = 9", "update t set id = 2 output 9, 5 into b")]
    [DataRow("create trigger tr on t instead of delete as delete b where id = 9", "delete t output 9, 5 into b")]
    public void IndexedView_JudgesAheadOfTriggers(string trigger, string statement)
    {
        var simulation = Views();
        _ = simulation.ExecuteNonQuery(trigger);
        _ = simulation.AssertSqlError(statement, 2601);
        AreEqual("1,3", simulation.ExecuteScalar("select concat((select count(*) from b), ',', (select count(*) from g))"));
    }

    /// <summary>Another session's row of the same view key is waited for at any level, and one of another key never.</summary>
    [TestMethod]
    [DataRow("read committed", false)]
    [DataRow("read committed", true)]
    [DataRow("read uncommitted", false)]
    [DataRow("serializable", false)]
    [DataRow("snapshot", false)]
    public void IndexedView_WriterWaitsForItsOwnKeyAlone(string level, bool versions)
    {
        var simulation = Views();
        simulation.ExecuteBatches("alter database current set allow_snapshot_isolation on", $"alter database current set read_committed_snapshot {(versions ? "on" : "off")}");
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        _ = second.CreateCommand($"set lock_timeout 0; set transaction isolation level {level}; begin tran; select {(level == "snapshot" ? "count(*) from b" : "0")}").ExecuteScalar();
        _ = first.CreateCommand("begin tran; insert b values (10, 50)").ExecuteNonQuery();
        _ = second.CreateCommand("insert b values (11, 60)").ExecuteNonQuery();
        AreEqual(1222, Throws<SimulatedSqlException>(() => second.CreateCommand("insert b values (12, 50)").ExecuteNonQuery()).Number);
        _ = first.CreateCommand("insert b values (13, 70); commit").ExecuteNonQuery();
        AreEqual(2601, Throws<SimulatedSqlException>(() => second.CreateCommand("insert b values (12, 50)").ExecuteNonQuery()).Number);
        _ = second.CreateCommand("commit").ExecuteNonQuery();
        AreEqual("5,50,60,70", simulation.ExecuteScalar("select string_agg(k, ',') within group (order by k) from b"));
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE'"));
    }

    /// <summary>A cascade is judged by what it leaves, whichever child it reaches first.</summary>
    [TestMethod]
    [DataRow("c1", "c2")]
    [DataRow("c2", "c1")]
    public void IndexedView_JudgesACascadeOnceItIsDone(string firstChild, string secondChild)
    {
        var simulation = new Simulation();
        var children = new Dictionary<string, string>
        {
            ["c1"] = "create table c1 (id int not null primary key, pid int null references p (id) on delete cascade)",
            ["c2"] = "create table c2 (id int not null primary key, pid int null references p (id) on delete set null)",
        };
        simulation.ExecuteBatches(
            "create table p (id int not null primary key); insert p values (1), (2)",
            children[firstChild],
            children[secondChild],
            "insert c1 values (1, 1), (2, 2); insert c2 values (1, 1), (2, null)",
            "create view cv with schemabinding as select c1.id, c2.pid from dbo.c1 join dbo.c2 on c2.id = c1.id",
            "create unique clustered index ux on cv (pid)",
            "delete p where id = 1");
        AreEqual("1|", simulation.ExecuteScalar("select concat(count(*), '|', max(pid)) from cv"));
    }

    /// <summary>
    /// A cascade gives a join view its row from two tables at once, and waits
    /// for the row another session is writing in a third that it joins to: the
    /// two would each commit a row of one key.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void IndexedView_ACascadeWaitsForTheRowItJoins(bool versions)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            $"alter database current set read_committed_snapshot {(versions ? "on" : "off")}",
            "create table p (id int not null primary key); insert p values (1), (2)",
            "create table c (id int not null primary key, pid int not null references p (id) on update cascade); create index ic on c (pid); insert c values (1, 1), (2, 2)",
            "create table d (id int not null primary key, pid int not null, k int not null); create index id on d (pid); insert d values (1, 1, 100), (3, 7, 300)",
            "create view jv with schemabinding as select d.k from dbo.p join dbo.c on c.pid = p.id join dbo.d on d.pid = p.id",
            "create unique clustered index ux on jv (k)");
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        _ = second.CreateCommand("set lock_timeout 0").ExecuteNonQuery();
        _ = first.CreateCommand("begin tran; insert d values (10, 9, 100)").ExecuteNonQuery();
        AreEqual(1222, Throws<SimulatedSqlException>(() => second.CreateCommand("update p set id = 9 where id = 2").ExecuteNonQuery()).Number);
        _ = second.CreateCommand("update p set id = 8 where id = 2; update p set id = 2 where id = 8").ExecuteNonQuery();
        _ = first.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(2601, Throws<SimulatedSqlException>(() => second.CreateCommand("update p set id = 9 where id = 2").ExecuteNonQuery()).Number);
    }

    /// <summary>One only disabled judges none, and what was written meanwhile keeps it from being rebuilt.</summary>
    [TestMethod]
    [DataRow("alter index ux on iv rebuild")]
    [DataRow("alter index all on iv rebuild")]
    public void IndexedView_RebuildFindsDuplicates(string rebuild)
    {
        var simulation = Views();
        _ = simulation.ExecuteNonQuery("alter index ux on iv disable; insert b values (2, 5)");
        _ = simulation.AssertSqlError(rebuild, 1505);
        _ = simulation.ExecuteNonQuery("insert b values (3, 5); delete b where id > 1");
        _ = simulation.ExecuteNonQuery(rebuild);
        _ = simulation.AssertSqlError("insert b values (4, 5)", 2601);
    }

    private static Simulation Views()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int); insert t values (0); create table b (id int not null primary key, k int not null)",
            "create view iv with schemabinding as select id, k from dbo.b",
            "create unique clustered index ux on iv (k)",
            "insert b values (1, 5)",
            "create table gp (id int not null primary key); insert gp values (1), (2), (3)",
            "create table g (id int not null primary key references gp (id) on delete cascade, grp int not null); insert g values (1, 1), (2, 2), (3, 2)",
            "create view gv with schemabinding as select grp, count_big(*) as c from dbo.g group by grp",
            "create unique clustered index gx on gv (grp)",
            "create unique index gc on gv (c)");
        return simulation;
    }

    /// <summary>A history table is made, and looked for, in its versioned table's database, wherever the session is; one with triggers isn't taken.</summary>
    [TestMethod]
    public void HistoryTable_IsItsTablesNeighbor()
    {
        const string Columns = "(id int not null primary key, v int, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e))";
        var simulation = new Simulation();
        simulation.ExecuteBatches("create database d2", $"create table d2.dbo.h {Columns} with (system_versioning = on (history_table = dbo.hh))", "alter table d2.dbo.h set (system_versioning = off)");
        AreEqual("h,hh|0", simulation.ExecuteScalar("select concat((select string_agg(name, ',') within group (order by name) from d2.sys.tables), '|', (select count(*) from sys.tables))"));
        simulation.ExecuteBatches("alter table d2.dbo.h set (system_versioning = on (history_table = dbo.hh))", "alter table d2.dbo.h set (system_versioning = off)", "alter table d2.dbo.h set (system_versioning = on (history_table = dbo.h3))");
        AreEqual(3, simulation.ExecuteScalar("select count(*) from d2.sys.tables"));

        simulation.ExecuteBatches("create table ah (id int not null, v int, s datetime2 not null, e datetime2 not null)", "create trigger ta on ah after insert as select 1");
        _ = simulation.AssertSqlError($"create table am {Columns} with (system_versioning = on (history_table = dbo.ah))", 13522);
    }
}
