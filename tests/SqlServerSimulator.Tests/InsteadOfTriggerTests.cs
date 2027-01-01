using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for DML INSTEAD OF triggers — the trigger body
/// replaces the firing DML's heap-write phase. INSTEAD OF attaches to
/// heap tables (any of INSERT / UPDATE / DELETE) and to views (the
/// primary real-world use case — makes a non-updatable view writable).
/// At most one INSTEAD OF trigger per action per target (Msg 2111
/// probe-confirmed). AFTER triggers don't fire when an INSTEAD OF
/// replaces the DML on the same action. All behaviors probe-confirmed
/// against SQL Server 2025 (2026-05-13).
/// </summary>
[TestClass]
public sealed class InsteadOfTriggerTests
{
    private static DbConnection Seeded()
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t (id int identity(1,1) primary key, v int);
            create table audit_log (action varchar(10), seen_id int null, seen_v int null);
            """).ExecuteNonQuery();
        return connection;
    }

    private static List<(string Action, int? SeenId, int? SeenV)> ReadAuditLog(DbConnection connection)
    {
        using var reader = connection.CreateCommand("select action, seen_id, seen_v from audit_log").ExecuteReader();
        var rows = new List<(string, int?, int?)>();
        while (reader.Read())
        {
            rows.Add((
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetInt32(2)));
        }
        rows.Sort((a, b) => (a.Item2 ?? -1).CompareTo(b.Item2 ?? -1));
        return rows;
    }

    // === INSTEAD OF INSERT on a table ===

    /// <summary>
    /// A positioned write through a view hands its INSTEAD OF trigger the rows
    /// a searched one does: a derived column computed from the row, and the
    /// new row the old one with only the SET list's columns replaced.
    /// </summary>
    [TestMethod]
    [DataRow("update v set v = 6 where current of c", "upd|1|6|11|20|10|11|20")]
    [DataRow("delete v where current of c", "del|1|10|11|20")]
    public void InsteadOfTrigger_OnAViewWrittenWhereCurrentOf(string write, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int primary key, v int, w as v + 1); insert t (id, v) values (1, 10), (2, 20)",
            "create view v as select id, v, w, v * 2 d from t",
            "create trigger tr on v instead of delete as select concat_ws('|', 'del', id, v, w, d) from deleted",
            "create trigger tr2 on v instead of update as select concat_ws('|', 'upd', i.id, i.v, i.w, i.d, d.v, d.w, d.d) from inserted i join deleted d on d.id = i.id");
        using var reader = sim.ExecuteReader($"declare c cursor for select id from v; open c; fetch c; {write}; close c; deallocate c");
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(expected, reader.GetString(0));
    }

    /// <summary>The trigger sees what a parenthesized query supplies, as it sees any other source (probed 2026-10-11 against SQL Server 2025).</summary>
    [TestMethod]
    public void InsteadOfInsert_FromAParenthesizedQuery_SeesTheRows()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table base (a int, b int); create table seen (a int, b int)",
            "create view v as select a, b from base",
            "create trigger tr on v instead of insert as insert seen select a, b from inserted");
        _ = sim.ExecuteNonQuery("insert v (a, b) (select 1, 2 union all select 3, 4)");
        AreEqual("1:2 3:4", sim.ExecuteScalar("select string_agg(concat(a, ':', b), ' ') within group (order by a) from seen"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from base"));
    }

    [TestMethod]
    public void InsteadOfInsert_SkipsHeapWrite_FiresTrigger()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t instead of insert
            as
                insert audit_log(action, seen_id, seen_v) select 'I', id, v from inserted;
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t (v) values (100), (200)").ExecuteNonQuery();

        // Heap not written — INSTEAD OF replaced the DML.
        AreEqual(0, CountRows(connection, "t"));

        // Trigger fired; INSERTED's identity column shows the typed
        // default (0 for int) because identity isn't allocated for
        // INSTEAD OF INSERT (probe-confirmed).
        var log = ReadAuditLog(connection);
        HasCount(2, log);
        AreEqual(0, log[0].SeenId);
        AreEqual(100, log[0].SeenV);
        AreEqual(0, log[1].SeenId);
        AreEqual(200, log[1].SeenV);
    }

    [TestMethod]
    public void InsteadOfInsert_IdentityCounterDoesNotAdvance()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t instead of insert as select 1;
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t (v) values (1), (2), (3)").ExecuteNonQuery();

        // Drop the trigger; a regular INSERT now allocates from seed 1
        // (identity wasn't burned by the prior INSTEAD OF INSERTs).
        _ = connection.CreateCommand("drop trigger tr_t; insert t (v) values (999)").ExecuteNonQuery();
        var firstId = (int)connection.CreateCommand("select max(id) from t").ExecuteScalar()!;
        AreEqual(1, firstId);
    }

    [TestMethod]
    public void InsteadOfInsert_DefaultsAndComputedRunForInserted()
    {
        // INSERTED carries DEFAULT-clause results and computed-column
        // values; only identity is skipped (probe-confirmed). Schema
        // has a default on v and a computed c = v * 2; the INSERT
        // supplies only id, so v picks up its DEFAULT (99) and c
        // computes as 198.
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t (id int primary key, v int default 99, c as v * 2);
            create table capture (cap_v int, cap_c int);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_t on t instead of insert
            as
                insert capture(cap_v, cap_c) select v, c from inserted
            """).ExecuteNonQuery();

        _ = connection.CreateCommand("insert t (id) values (1)").ExecuteNonQuery();

        using var reader = connection.CreateCommand("select cap_v, cap_c from capture").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(99, reader.GetInt32(0));     // DEFAULT ran
        AreEqual(198, reader.GetInt32(1));    // computed evaluated
    }

    [TestMethod]
    public void InsteadOfInsert_AfterInsertOnSameAction_DoesNotFire()
    {
        // INSTEAD OF replaces the DML; AFTER on the same action is bypassed.
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t_io on t instead of insert
            as insert audit_log(action) values ('IO')
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_t_after on t after insert
            as insert audit_log(action) values ('AFTER')
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t (v) values (1)").ExecuteNonQuery();

        var log = ReadAuditLog(connection);
        HasCount(1, log);
        AreEqual("IO", log[0].Action);
    }

    [TestMethod]
    public void InsteadOfInsert_BodyCanInsertIntoSameTarget_NoRecursion()
    {
        // Direct-recursion guard: the body's own INSERT against the same
        // target doesn't re-fire the INSTEAD OF trigger; the nested
        // INSERT reaches the heap.
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t instead of insert
            as
                insert audit_log(action, seen_v) select 'I', v from inserted;
                insert t (v) select v + 1000 from inserted;
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t (v) values (42)").ExecuteNonQuery();

        var heap = new List<int>();
        using var reader = connection.CreateCommand("select v from t").ExecuteReader();
        while (reader.Read()) heap.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 1042 }, heap);

        // Only one audit row — the nested INSERT didn't re-fire INSTEAD OF.
        var log = ReadAuditLog(connection);
        HasCount(1, log);
        AreEqual(42, log[0].SeenV);
    }

    [TestMethod]
    public void InsteadOfInsert_BodyThrow_PropagatesError()
    {
        // A throw from inside the INSTEAD OF body surfaces to the
        // caller. Note: per the documented multi-statement-body atomicity
        // gap (see docs/triggers.md), prior body statements'
        // writes don't roll back when a later body statement throws —
        // so this test asserts the throw propagates but doesn't rely on
        // the rolled-back audit_log invariant.
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t instead of insert
            as
                throw 50000, 'bail', 1
            """).ExecuteNonQuery();
        _ = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand("insert t (v) values (1)").ExecuteNonQuery());

        // Heap untouched (it would have been anyway with INSTEAD OF).
        AreEqual(0, CountRows(connection, "t"));
    }

    // === INSTEAD OF UPDATE on a table ===

    [TestMethod]
    public void InsteadOfUpdate_SkipsHeapWrite_FiresTrigger()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("insert t (v) values (10), (20), (30)").ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_t on t instead of update
            as
                insert audit_log(action, seen_id, seen_v)
                select 'U_NEW', i.id, i.v from inserted i;
                insert audit_log(action, seen_id, seen_v)
                select 'U_OLD', d.id, d.v from deleted d;
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("update t set v = v + 1000").ExecuteNonQuery();

        // Heap untouched.
        var heap = new List<(int, int)>();
        using var reader = connection.CreateCommand("select id, v from t order by id").ExecuteReader();
        while (reader.Read()) heap.Add((reader.GetInt32(0), reader.GetInt32(1)));
        CollectionAssert.AreEqual(new[] { (1, 10), (2, 20), (3, 30) }, heap);

        // INSERTED has new (v + 1000), DELETED has old (v).
        var log = new List<(string Action, int? Id, int? V)>();
        using var r2 = connection.CreateCommand("select action, seen_id, seen_v from audit_log order by seen_id, action").ExecuteReader();
        while (r2.Read())
            log.Add((r2.GetString(0), r2.IsDBNull(1) ? null : r2.GetInt32(1), r2.IsDBNull(2) ? null : r2.GetInt32(2)));
        HasCount(6, log);
        Assert.Contains(("U_NEW", 1, 1010), log);
        Assert.Contains(("U_OLD", 1, 10), log);
        Assert.Contains(("U_NEW", 2, 1020), log);
        Assert.Contains(("U_OLD", 2, 20), log);
    }

    // === INSTEAD OF DELETE on a table ===

    [TestMethod]
    public void InsteadOfDelete_SkipsHeapWrite_FiresTrigger()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("insert t (v) values (10), (20), (30)").ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_t on t instead of delete
            as
                insert audit_log(action, seen_id, seen_v)
                select 'D', id, v from deleted;
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("delete from t where v >= 20").ExecuteNonQuery();

        // Heap untouched.
        AreEqual(3, CountRows(connection, "t"));

        var log = ReadAuditLog(connection);
        HasCount(2, log);
        AreEqual(2, log[0].SeenId);
        AreEqual(20, log[0].SeenV);
        AreEqual(3, log[1].SeenId);
        AreEqual(30, log[1].SeenV);
    }

    // === Max-one-per-action enforcement (Msg 2111) ===

    [TestMethod]
    public void SecondInsteadOfInsertOnTable_Raises2111()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr_t1 on t instead of insert as select 1").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand("create trigger tr_t2 on t instead of insert as select 1").ExecuteNonQuery());
        AreEqual(2111, ex.Number);
        Assert.Contains("on table 't'", ex.Message);
        Assert.Contains("INSTEAD OF INSERT", ex.Message);
    }

    [TestMethod]
    public void SecondInsteadOfWithOverlappingAction_Raises2111()
    {
        // Per-action overlap: a (INSERT, UPDATE) trigger followed by an
        // INSERT-only trigger collides on INSERT.
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr_t1 on t instead of insert, update as select 1").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand("create trigger tr_t2 on t instead of insert as select 1").ExecuteNonQuery());
        AreEqual(2111, ex.Number);
    }

    [TestMethod]
    public void InsteadOfDifferentActions_BothCoexist()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr_t_io_ins on t instead of insert as select 1").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_t_io_del on t instead of delete as select 1").ExecuteNonQuery();
        // Both succeed — different actions, no overlap.
    }

    [TestMethod]
    public void AfterTriggerOnView_Raises8197()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create view v_t as select id, v from t").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand("create trigger tr_v on v_t after insert as select 1").ExecuteNonQuery());
        AreEqual(8197, ex.Number);
    }

    // === INSTEAD OF on a view ===

    [TestMethod]
    public void InsteadOfInsertOnView_FiresTrigger()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create view v_t as select id, v from t").ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_v on v_t instead of insert
            as
                insert audit_log(action, seen_id, seen_v)
                select 'V_INS', id, v from inserted;
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert v_t (id, v) values (99, 99)").ExecuteNonQuery();

        // Heap untouched; trigger fired with user-supplied values.
        AreEqual(0, CountRows(connection, "t"));
        var log = ReadAuditLog(connection);
        HasCount(1, log);
        AreEqual(99, log[0].SeenId);
        AreEqual(99, log[0].SeenV);
    }

    [TestMethod]
    public void InsteadOfInsertOnNonUpdatableView_Works()
    {
        // Join views are non-updatable without INSTEAD OF; with INSTEAD OF
        // INSERT they accept INSERT statements (the trigger body is
        // responsible for figuring out what to write to the bases).
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t1 (id int primary key, v int);
            create table t2 (id int primary key, label nvarchar(10));
            create table capture (v int, label nvarchar(10));
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("create view v_join as select t1.id, t1.v, t2.label from t1 join t2 on t1.id = t2.id").ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_vj on v_join instead of insert
            as insert capture(v, label) select v, label from inserted
            """).ExecuteNonQuery();

        _ = connection.CreateCommand("insert v_join (id, v, label) values (1, 100, 'one')").ExecuteNonQuery();

        using var reader = connection.CreateCommand("select v, label from capture").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(100, reader.GetInt32(0));
        AreEqual("one", reader.GetString(1));
    }

    [TestMethod]
    public void InsteadOfInsertOnView_SecondInsteadOfRaises2111()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create view v_t as select id, v from t").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_v1 on v_t instead of insert as select 1").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand("create trigger tr_v2 on v_t instead of insert as select 1").ExecuteNonQuery());
        AreEqual(2111, ex.Number);
        Assert.Contains("on view 'v_t'", ex.Message);
    }

    [TestMethod]
    public void InsteadOfUpdateOnJoinView_SpanningBothTables_RoutesToTheTrigger()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t1 (id int primary key, v int);
            create table t2 (id int primary key, label nvarchar(10));
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("create view v_join as select t1.id, t1.v, t2.label from t1 join t2 on t1.id = t2.id").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_vj on v_join instead of update as select i.v, i.label, d.v from inserted i join deleted d on d.id = i.id").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t1 values (1, 10); insert t2 values (1, 'a')").ExecuteNonQuery();
        using var reader = connection.CreateCommand("update v_join set v = 99, label = 'b'").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(99, reader.GetInt32(0));
        AreEqual("b", reader.GetString(1));
        AreEqual(10, reader.GetInt32(2));
    }

    // === MERGE routing through INSTEAD OF ===

    [TestMethod]
    public void Merge_NotMatchedInsert_RoutesThroughInsteadOf()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t instead of insert
            as
                insert audit_log(action, seen_id, seen_v)
                select 'M_INS', id, v from inserted;
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("""
            merge t using (values (1, 100), (2, 200)) as s(id, v) on 1 = 0
            when not matched then insert (v) values (s.v);
            """).ExecuteNonQuery();

        AreEqual(0, CountRows(connection, "t"));
        var log = ReadAuditLog(connection);
        HasCount(2, log);
        AreEqual(100, log[0].SeenV);
        AreEqual(200, log[1].SeenV);
    }

    [TestMethod]
    public void Merge_InsteadOfOnSomeActionsButNotAll_Msg5316()
    {
        // INSERT has INSTEAD OF, UPDATE doesn't: real refuses the MERGE while
        // compiling rather than routing each action its own way.
        using var connection = Seeded();
        _ = connection.CreateCommand("insert t (v) values (10)").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_t_io on t instead of insert as insert audit_log(action) values ('IO_INS')").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("""
            if 1 = 0
                merge t using (values (1, 999), (2, 888)) as s(id, v) on t.id = s.id
                when matched then update set v = s.v
                when not matched then insert (v) values (s.v);
            """).ExecuteNonQuery());
        AreEqual(5316, ex.Number);
        Assert.StartsWith("The target 't' of the MERGE statement has an INSTEAD OF trigger on some, but not all,", ex.Message);
        AreEqual(10, connection.CreateCommand("select v from t").ExecuteScalar());
    }

    [TestMethod]
    public void Merge_InsteadOfCoversOnlyActionsUsed_Runs()
        => AreEqual("ins", new Simulation().ExecuteBatchesScalar(
            "create table t (id int primary key, v int)",
            "create trigger tr on t instead of insert as select 'ins'",
            "merge t using (values (1, 5)) as s(id, v) on t.id = s.id when not matched then insert values (s.id, s.v);"));

    // === INSTEAD OF UPDATE / DELETE on views real can't write through ===

    [TestMethod]
    public void InsteadOfUpdateOnAggregateView_PseudoTablesAreTheViewsRows()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (g int, a int); insert t values (1, 1), (1, 2), (2, 5)",
            "create view v as select g, sum(a) as s, count(*) as c from t group by g",
            "create trigger tr on v instead of update as select d.s, i.s, i.c, @@rowcount from deleted d join inserted i on i.g = d.g");
        using var reader = sim.ExecuteReader("update v set s = s + 100 where g = 1");
        IsTrue(reader.Read());
        AreEqual(3, reader.GetInt32(0));
        AreEqual(103, reader.GetInt32(1));
        AreEqual(2, reader.GetInt32(2));
        AreEqual(1, reader.GetInt32(3));
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void InsteadOfUpdateOnAView_FiresWhenNoRowQualifies()
        => AreEqual(0, new Simulation().ExecuteBatchesScalar(
            "create table t (g int, a int); insert t values (1, 1)",
            "create view v as select g, sum(a) as s from t group by g",
            "create trigger tr on v instead of update as select count(*) from inserted",
            "update v set s = 0 where g = 99"));

    [TestMethod]
    public void InsteadOfUpdateOnADistinctView_UpdatesEachDistinctRow()
        => AreEqual(30, new Simulation().ExecuteBatchesScalar(
            "create table t (a int); insert t values (1), (1), (2)",
            "create view v as select distinct a from t",
            "create trigger tr on v instead of update as select sum(a) from inserted",
            "update v set a = a * 10"));

    [TestMethod]
    public void InsteadOfUpdate_VariableAssignmentInTheSetList()
        => AreEqual(8, new Simulation().ExecuteBatchesScalar(
            "create table t (g int, a int); insert t values (1, 1)",
            "create view v as select g, sum(a) as s from t group by g",
            "create trigger tr on v instead of update as declare @unused int",
            "declare @x int = 7; update v set @x = s = @x + 1; select @x"));

    [TestMethod]
    public void InsteadOfUpdate_UpdateFunctionReadsTheViewsColumns()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int primary key, a int); insert t values (1, 3)",
            "create view v as select id, a, a * 2 as dbl from t",
            "create trigger tr on v instead of update as select case when update(dbl) then 1 else 0 end, case when update(a) then 1 else 0 end, columns_updated()");
        using var reader = sim.ExecuteReader("update v set dbl = 100");
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        AreEqual(0, reader.GetInt32(1));
        CollectionAssert.AreEqual(new byte[] { 4 }, (byte[])reader.GetValue(2));
    }

    [TestMethod]
    public void InsteadOfUpdate_WhereAndSetMayNameADerivedColumn()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int primary key, a int); insert t values (1, 3), (2, 4)",
            "create view v as select id, a, a * 2 as dbl from t",
            "create trigger tr on v instead of update as select id, a, dbl from inserted");
        using var reader = sim.ExecuteReader("update v set dbl = 100 where dbl = 8");
        IsTrue(reader.Read());
        AreEqual(2, reader.GetInt32(0));
        AreEqual(4, reader.GetInt32(1));
        AreEqual(100, reader.GetInt32(2));
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void InsteadOfUpdate_SetLeavesADerivedColumnAtItsOldValue()
        => AreEqual(6, new Simulation().ExecuteBatchesScalar(
            "create table t (id int primary key, a int); insert t values (1, 3)",
            "create view v as select id, a, a * 2 as dbl from t",
            "create trigger tr on v instead of update as select dbl from inserted",
            "update v set a = 5"));

    [TestMethod]
    public void InsteadOfUpdate_JoinedFrom_Msg414()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (g int, a int); create table k (g int)",
            "create view v as select g, sum(a) as s from t group by g",
            "create trigger tr on v instead of update as select 1");
        sim.AssertSqlError("update v set s = 9 from v join k on v.g = k.g", 414,
            "UPDATE is not allowed because the statement updates view \"v\" which participates in a join and has an INSTEAD OF UPDATE trigger.");
    }

    [TestMethod]
    public void InsteadOfUpdate_UnknownSetColumn_Msg207()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (g int, a int)",
            "create view v as select g, sum(a) as s from t group by g",
            "create trigger tr on v instead of update as select 1");
        _ = sim.AssertSqlError("update v set zz = 1", 207);
    }

    [TestMethod]
    public void InsteadOfDeleteOnAggregateView_DeletedIsTheViewsRows()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (g int, a int); insert t values (1, 1), (1, 2), (2, 5)",
            "create view v as select g, sum(a) as s from t group by g",
            "create trigger tr on v instead of delete as delete t from t join deleted d on t.g = d.g");
        _ = sim.ExecuteNonQuery("delete v where s > 2");
        AreEqual(0, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public void InsteadOfDeleteOnAUnionView_OutputInto()
        => AreEqual(1, new Simulation().ExecuteBatchesScalar(
            "create table t (a int); create table u (a int); create table log (a int); insert t values (1); insert u values (2)",
            "create view v as select a from t union all select a from u",
            "create trigger tr on v instead of delete as declare @unused int",
            "delete v output deleted.a into log where a = 1; select a from log"));

    [TestMethod]
    public void InsteadOfDeleteOnAJoinView_DeletedCarriesBothTablesColumns()
        => AreEqual("one", new Simulation().ExecuteBatchesScalar(
            "create table a (id int primary key, n varchar(10)); create table b (id int primary key, aid int, q int); insert a values (1, 'one'); insert b values (10, 1, 5), (11, 1, 6)",
            "create view jv as select b.id, a.n, b.q from a join b on a.id = b.aid",
            "create trigger tr on jv instead of delete as select n from deleted where q = 6",
            "delete jv where q = 6"));

    // === DROP cascade ===

    [TestMethod]
    public void DropTable_CascadesTriggers()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr_t on t instead of insert as select 1").ExecuteNonQuery();
        _ = connection.CreateCommand("drop table t").ExecuteNonQuery();

        // Trigger removed from sys.triggers when its parent went away.
        var count = (int)connection.CreateCommand("select count(*) from sys.triggers where name = 'tr_t'").ExecuteScalar()!;
        AreEqual(0, count);
    }

    [TestMethod]
    public void DropView_CascadesTriggers()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create view v_t as select id, v from t").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_v on v_t instead of insert as select 1").ExecuteNonQuery();
        _ = connection.CreateCommand("drop view v_t").ExecuteNonQuery();

        var count = (int)connection.CreateCommand("select count(*) from sys.triggers where name = 'tr_v'").ExecuteScalar()!;
        AreEqual(0, count);
    }

    // === sys.triggers exposure ===

    [TestMethod]
    public void SysTriggers_IsInsteadOfTrigger_SetForInsteadOfOnly()
    {
        // Each CREATE TRIGGER goes in its own batch — the body parser
        // captures source to end-of-command, so multiple CREATE TRIGGERs
        // in one batch would nest inside the first trigger's body.
        using var connection = Seeded();
        _ = connection.CreateCommand("create view v_t as select id, v from t").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_after on t after insert as select 1").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_io_table on t instead of update as select 1").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_io_view on v_t instead of insert as select 1").ExecuteNonQuery();

        var rows = new Dictionary<string, bool>();
        using var reader = connection.CreateCommand(
            "select name, is_instead_of_trigger from sys.triggers order by name").ExecuteReader();
        while (reader.Read()) rows[reader.GetString(0)] = reader.GetBoolean(1);

        IsFalse(rows["tr_after"]);
        IsTrue(rows["tr_io_table"]);
        IsTrue(rows["tr_io_view"]);
    }

    /// <summary>
    /// An INSTEAD OF trigger's INSERTED reads every column but a computed or
    /// identity one as nullable, and a rowversion as NULL (probed 2026-10-01
    /// and 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void InsteadOf_InsertedColumnsAreNullable()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int identity, v int not null, rv rowversion, p as isnull(v, 0) persisted)",
            "create trigger tr on t instead of insert as select id, v, rv, p from inserted");
        AreEqual("False,True,True,False", string.Join(",", simulation.ColumnNullability("insert t (v) values (5)")));
        using var reader = simulation.ExecuteReader("insert t (v) values (5)");
        IsTrue(reader.Read());
        IsTrue(reader.IsDBNull(2));
    }

    /// <summary>A trigger body writing INSERTED or DELETED is Msg 286 (probed 2026-10-01).</summary>
    [TestMethod]
    public void TriggerBody_WritingInserted_RaisesMsg286()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (v int)");
        _ = simulation.AssertSqlError("create trigger tr on t after insert as update inserted set v = 1", 286);
    }

    [TestMethod]
    [Description("INSERT … DEFAULT VALUES through a view fires its INSTEAD OF INSERT trigger over one all-NULL row.")]
    public void DefaultValuesThroughAView_FiresTheTrigger()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table dbo.t (id int identity primary key, v int); create table dbo.log1 (n int, nv int)",
            "create view dbo.vw as select id, v from dbo.t",
            "create trigger tr on dbo.vw instead of insert as insert dbo.log1 select count(*), count(v) from inserted");
        _ = simulation.ExecuteNonQuery("insert dbo.vw default values");
        AreEqual("1:0", simulation.ExecuteScalar("select concat(n, ':', nv) from dbo.log1"));
    }

    [TestMethod]
    [Description("A FROM naming only other tables still joins the INSTEAD OF view: Msg 414.")]
    [DataRow("update v set a = 1 from t")]
    [DataRow("update v set a = 1 output deleted.a into t from t")]
    [DataRow("update v set a = 1 from v join t on 1 = 1")]
    public void InsteadOfUpdateView_WithFrom_Raises414(string sql)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (a int)", "create view v as select a from t", "create trigger tr on v instead of update as set nocount on");
        sim.AssertSqlError(sql, 414, "UPDATE is not allowed because the statement updates view \"v\" which participates in a join and has an INSTEAD OF UPDATE trigger.");
    }

    /// <summary>
    /// A table's INSTEAD OF trigger takes a write made through a view or CTE
    /// over it, whatever the body, as one that names the table, with neither
    /// NOT NULL nor a CHECK OPTION judged (probed 2026-12-26 against SQL Server
    /// 2025); it was passed by, and the rows themselves written.
    /// </summary>
    [TestMethod]
    [DataRow("delete v2 where k = 1", "delete 1 1")]
    [DataRow("with c as (select * from t) delete c where k = 1", "delete 1 1")]
    [DataRow("with c as (select *, row_number() over (order by k) n from t) delete c where n = 1", "delete 1 1")]
    [DataRow("with c as (select top (1) * from v2 order by k desc) delete c", "delete 2 2")]
    [DataRow("delete vv where k = 2", "delete 2 2")]
    [DataRow("delete t from v2 t join u on u.k = t.k", "delete 1 1")]
    [DataRow("update v2 set v = null where k = 1", "update 1 ~")]
    [DataRow("update vc set v = 9 where k = 1", "update 1 9")]
    [DataRow("with c as (select top (1) * from t order by k) update c set v = 9", "update 1 9")]
    [DataRow("update vj set v = 9 where k = 1", "update 1 9")]
    [DataRow("insert v2 (k, g) values (7, 1)", "insert 7 ~")]
    [DataRow("insert vc values (5, 9, 1)", "insert 5 9")]
    [DataRow("with c as (select k, v, g from t) insert into c select k + 60, 1, 1 from u", "insert 61 1")]
    [DataRow("merge v2 t using u on u.k = t.k when matched then update set v = 9;", "update 1 9")]
    [DataRow("merge vc t using (values (70)) u (k) on u.k = t.k when not matched then insert (k, v) values (u.k, 99);", "insert 70 99")]
    [DataRow("merge t using u on u.k = t.k when matched then update set v = null;", "update 1 ~")]
    [DataRow("merge vv t using u on u.k = t.k when matched then delete;", "delete 1 1")]
    public void TableTrigger_TakesAWriteThroughAViewOrCte(string write, string fired)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (k int primary key, v int not null, g int); insert t values (1, 1, 1), (2, 2, 1); create table u (k int primary key, w int); insert u values (1, 7); create table h (a varchar(9), k int, v int)",
            "create view v2 as select k, v, g, v * 10 vt from t",
            "create view vc as select k, v, g from t where v < 5 with check option",
            "create view vv as select k, v from v2 where k > 0",
            "create view vj as select t.k, t.v, u.w from t join u on u.k = t.k",
            "create trigger td on t instead of delete as insert h select 'delete', k, v from deleted",
            "create trigger tu on t instead of update as insert h select 'update', k, v from inserted",
            "create trigger ti on t instead of insert as insert h select 'insert', k, v from inserted",
            write);
        AreEqual(fired, sim.ExecuteScalar("select string_agg(concat(a, ' ', k, ' ', isnull(cast(v as varchar), '~')), ',') from h"));
        AreEqual("1:1,2:2", sim.ExecuteScalar("select string_agg(concat(k, ':', v), ',') within group (order by k) from t"));
    }

    /// <summary>A view's own trigger still comes first, its base table's then taking what the body writes; and a MERGE through a view meets Msg 5316 for the table's.</summary>
    [TestMethod]
    public void TableTrigger_BesideAViewsOwn()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (k int primary key, v int); insert t values (1, 1); create table h (a varchar(9), k int)",
            "create view w as select k, v from t",
            "create view x as select k, v from t",
            "create trigger td on t instead of delete as insert h select 'table', k from deleted",
            "create trigger wd on w instead of delete as begin insert h select 'view', k from deleted; delete t where k in (select k from deleted) end",
            "delete w where k = 1");
        AreEqual("table 1,view 1", sim.ExecuteScalar("select string_agg(concat(a, ' ', k), ',') within group (order by a) from h"));
        _ = sim.AssertSqlError("merge x using (values (1, 0)) s (k, n) on s.k = x.k when matched and s.n = 1 then delete when matched then update set v = 2;", 5316);
    }

    /// <summary>
    /// The outermost of a view, a view it reads and their table that has a
    /// trigger for the action takes the write, and the actions of one MERGE
    /// must all fall to the same of them (probed 2026-12-26 against SQL Server
    /// 2025, over every mix of triggers and actions).
    /// </summary>
    [TestMethod]
    [DataRow("update v2 set a = 5 where id = 1", "t1u v1u", "v1u")]
    [DataRow("update v2 set a = 5 where id = 1", "t1u v1u v2u", "v2u")]
    [DataRow("delete v2 where id = 1", "v1d v2d", "v2d")]
    [DataRow("insert v2 (id, a) values (7, 7)", "v1i v2i", "v2i")]
    [DataRow("insert v2 (id, a) values (7, 7)", "t1i v2u", "t1i")]
    [DataRow("merge v1 x using (values (1)) s (id) on s.id = x.id when matched then update set a = 5;", "t1u v1i", "t1u")]
    [DataRow("merge v1 x using (values (1)) s (id) on s.id = x.id when matched then delete;", "t1d v1u", "t1d")]
    [DataRow("merge v1 x using (values (7)) s (id) on s.id = x.id when not matched then insert (id, a) values (s.id, 7);", "t1i v1u v1d", "t1i")]
    [DataRow("merge v1 x using (values (1), (7)) s (id) on s.id = x.id when matched then update set a = 5 when not matched then insert (id, a) values (s.id, 7);", "t1u t1i v1d", "t1i,t1u")]
    [DataRow("merge v1 x using (values (1), (7)) s (id) on s.id = x.id when matched then update set a = 5 when not matched then insert (id, a) values (s.id, 7);", "t1u v1i", "5316")]
    [DataRow("merge v1 x using (values (1), (7)) s (id) on s.id = x.id when matched then update set a = 5 when not matched then insert (id, a) values (s.id, 7);", "v1u", "5316")]
    [DataRow("update x set a = 5 from v2 x join (values (1)) s (id) on s.id = x.id", "v1u", "414")]
    [DataRow("delete x from v2 x join (values (1)) s (id) on s.id = x.id", "v1d", "415")]
    public void OutermostTrigger_TakesTheWrite(string write, string triggers, string fired)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t1 (id int primary key, a int); insert t1 values (1, 1), (2, 2); create table h (who varchar(3))",
            "create view v1 as select id, a from t1",
            "create view v2 as select id, a from v1");
        foreach (var trigger in triggers.Split(' '))
            sim.ExecuteBatches($"create trigger {trigger} on {trigger[..2]} instead of {trigger[2] switch { 'i' => "insert", 'u' => "update", _ => "delete" }} as insert h values ('{trigger}')");
        if (int.TryParse(fired, out var error))
            _ = sim.AssertSqlError(write, error);
        else
            _ = sim.ExecuteNonQuery(write);
        AreEqual(error == 0 ? fired : "", sim.ExecuteScalar("select isnull(string_agg(who, ',') within group (order by who), '') from h"));
        AreEqual("1:1,2:2", sim.ExecuteScalar("select string_agg(concat(id, ':', a), ',') within group (order by id) from t1"));
    }

    /// <summary>Two shapes the simulator has no path for say so, where they wrote the rows or failed oddly.</summary>
    [TestMethod]
    [DataRow("merge v2 x using (values (1)) s (id) on s.id = x.id when matched then delete;")]
    [DataRow("with c as (select top (1) * from v1 order by id) delete c")]
    [DataRow("with c as (select *, row_number() over (order by id) n from v1) delete c where n = 1")]
    public void InnerViewsTrigger_WhereNotModeled_IsRefused(string write)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t1 (id int primary key, a int); insert t1 values (1, 1), (2, 2)",
            "create view v1 as select id, a from t1",
            "create view v2 as select id, a from v1",
            "create trigger v1d on v1 instead of delete as select 1");
        _ = ThrowsExactly<NotSupportedException>(() => sim.ExecuteNonQuery(write));
        AreEqual(1, sim.ExecuteScalar(write.StartsWith("merge", StringComparison.Ordinal) ? "if 1 = 0 " + write + " select 1" : "select 1"));
        AreEqual(2, sim.ExecuteScalar("select count(*) from t1"));
    }

    /// <summary>
    /// The trigger of a view a write couldn't go through, a join, a grouping
    /// or a union, takes one made through a view over it or a join of it; an
    /// UPDATE of such a join is Msg 414 (probed 2026-12-28 against SQL Server
    /// 2025). These wrote the table behind the trigger's back, or were refused.
    /// </summary>
    [TestMethod]
    [DataRow("insert into over_{0} (a, b) values (5, 'x')", "1 5/x")]
    [DataRow("insert into over_{0} (b) values ('x')", "1 /x")]
    [DataRow("insert into top_{0} (a, b) values (5, 'x')", "1 5/x")]
    [DataRow("insert into join_{0} (a, b) select 7, 'x' union all select 8, 'y'", "2 7/x;8/y")]
    [DataRow("with q as (select a, b from join_{0}) insert q values (5, 'x')", "1 5/x")]
    [DataRow("insert into overjoin_{0} (b) values ('x')", "1 /x")]
    [DataRow("update over_{0} set b = 'y' where a = 2", "1 2/y;2/b")]
    [DataRow("delete over_{0} where a = 2", "1 2/b")]
    [DataRow("update join_{0} set b = 'y'", "414")]
    [DataRow("update overjoin_{0} set b = 'y'", "414")]
    [DataRow("insert into join_{0} (a, d) values (5, 'x')", "4405")]
    [DataRow("insert into join_{0} (c, d) values (5, 'x')", "")]
    [DataRow("insert into join_{0} (a, e) values (5, 'x')", "4406")]
    public void NonUpdatableViewsTrigger_TakesAWriteThroughWhatReadsIt(string write, string fired)
    {
        foreach (var (kind, body) in new[]
        {
            ("joined", "select t.id, t.s from t join u on u.id = t.id"),
            ("grouped", "select max(id) id, s from t group by s"),
            ("unioned", "select id, s from t union select id, s from t where id < 2"),
            ("plain", "select id, s from t"),
        })
        {
            var sim = new Simulation();
            sim.ExecuteBatches(
                "create table t (id int primary key, s varchar(9)); create table u (id int primary key, s varchar(9)); insert t values (1, 'a'), (2, 'b'); insert u values (1, 'c'), (2, 'd'); create table h (what varchar(99))",
                $"create view {kind} as {body}",
                $"create trigger tr on {kind} instead of insert, update, delete as insert h select concat((select count(*) from inserted), (select '' from inserted having count(*) = 0), ' ', (select string_agg(concat(id, '/', s), ';') from inserted), iif(exists (select * from inserted) and exists (select * from deleted), ';', ''), (select string_agg(concat(id, '/', s), ';') from deleted))",
                $"create view over_{kind} as select id a, s b from {kind}",
                $"create view top_{kind} as select top (5) id a, s b from {kind}",
                $"create view join_{kind} as select k.id a, k.s b, u.id c, u.s d, upper(k.s) e from {kind} k join u on u.id = k.id",
                $"create view overjoin_{kind} as select a, b from join_{kind}");
            var statement = string.Format(System.Globalization.CultureInfo.InvariantCulture, write, kind);
            if (int.TryParse(fired, out var error))
                _ = sim.AssertSqlError(statement, error);
            else
                _ = sim.ExecuteNonQuery(statement);
            AreEqual(error == 0 ? write.StartsWith("delete", StringComparison.Ordinal) ? "0" + fired[1..] : fired : "", sim.ExecuteScalar("select isnull(string_agg(what, '|'), '') from h"), kind);
            AreEqual("1a,2b", sim.ExecuteScalar("select string_agg(concat(id, s), ',') within group (order by id) from t"), kind);
        }
    }

    /// <summary>A MERGE there has no path, and says so only when it runs.</summary>
    [TestMethod]
    [DataRow("merge o using (values (5)) x (a) on o.id = x.a when not matched then insert (id, s) values (x.a, 'x');")]
    [DataRow("merge j using (values (1)) x (a) on j.id = x.a when matched then update set s = 'x';")]
    [DataRow("merge j using (values (1)) x (a) on j.id = x.a when matched then delete;")]
    [DataRow("merge j using (values (5)) x (a) on j.id = x.a when not matched by source then delete;")]
    public void NonUpdatableViewsTrigger_UnderAMerge_IsRefused(string merge)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int primary key, s varchar(9)); insert t values (1, 'a')",
            "create view g as select max(id) id, s from t group by s",
            "create trigger tr on g instead of insert, update, delete as select 1",
            "create view o as select id, s from g",
            "create view j as select g.id, g.s from g join t on t.id = g.id");
        _ = ThrowsExactly<NotSupportedException>(() => sim.ExecuteNonQuery(merge));
        AreEqual(1, sim.ExecuteScalar("if 1 = 0 " + merge + " select 1"));
        AreEqual("1a", sim.ExecuteScalar("select string_agg(concat(id, s), ',') from t"));
        _ = sim.ExecuteNonQuery("alter trigger tr on g instead of insert, delete as select 1");
        _ = sim.AssertSqlError("merge j using (values (1)) x (a) on j.id = x.a when matched and x.a = 2 then delete when matched then update set s = 'x';", 5316);
    }

    /// <summary>
    /// What an INSERT leaves out reads NULL in a view's trigger, whatever the
    /// base column takes, but 0 for its table's identity column. A list left
    /// out fills every column of the view itself, and through another view, a
    /// CTE or a join over it has no value for the identity, as on a table
    /// (probed 2026-12-28 and 2027-01-01 against SQL Server 2025); and the rows
    /// may come from an EXEC.
    /// </summary>
    [TestMethod]
    [DataRow("insert w (v) values (7)", "0/7/~")]
    [DataRow("insert w (g) values (7)", "0/~/7")]
    [DataRow("insert w default values", "0/~/~")]
    [DataRow("insert w values (7, 8)", "213")]
    [DataRow("insert w (id, v) values (5, 7)", "5/7/~")]
    [DataRow("insert w values (5, 7, 8)", "5/7/8")]
    [DataRow("insert w values (default, 7, 8)", "/7/8")]
    [DataRow("insert w select 5, 7, 8", "5/7/8")]
    [DataRow("insert w exec('select 5, 7, 8')", "213")]
    [DataRow("insert w values (7)", "213")]
    [DataRow("insert o values (7)", "0/7/~")]
    [DataRow("insert o values (5, 7)", "8101")]
    [DataRow("insert j select 7", "0/7/~")]
    [DataRow("insert j values (5, 7)", "8101")]
    [DataRow("with q as (select id, v from w) insert q values (7)", "0/7/~")]
    [DataRow("insert o (id, v) exec('select 5, 7 union all select 6, 8')", "5/7/~;6/8/~")]
    [DataRow("insert o exec('select 7')", "0/7/~")]
    [DataRow("insert j (v) exec('select 7')", "0/7/~")]
    [DataRow("insert o exec('select 5, 7')", "213")]
    [DataRow("merge w using (values (7)) x (a) on 1 = 0 when not matched then insert (v) values (x.a);", "0/7/~")]
    public void InsteadOfInsert_ReadsWhatIsLeftOut(string insert, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int identity primary key, v int not null, g int not null default 3); create table h (what varchar(99))",
            "create view w as select id, v, g from t",
            "create view o as select id, v from w",
            "create view j as select w.id, w.v from w left join t on t.id = w.id",
            "create trigger tr on w instead of insert as insert h select string_agg(concat(id, '/', isnull(cast(v as varchar), '~'), '/', isnull(cast(g as varchar), '~')), ';') from inserted");
        if (int.TryParse(expected, out var error))
            _ = sim.AssertSqlError(insert, error);
        else
            _ = sim.ExecuteNonQuery(insert);
        AreEqual(error == 0 ? expected : "", sim.ExecuteScalar("select isnull(string_agg(what, '|'), '') from h"));
    }

    /// <summary>A view's row takes its columns' widths before the trigger sees it, as a table's does, though not their nullability (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("insert v (id, name) values (1, 'toolong')", "2628")]
    [DataRow("insert v (id, name, two) values (1, 'a', 'abc')", "2628")]
    [DataRow("insert v (id, name, bin) values (1, 'a', 0x010203)", "2628")]
    [DataRow("update v set name = 'toolong'", "2628")]
    [DataRow("merge v using (select 9 id) s on v.id = s.id when not matched then insert (id, name) values (s.id, 'toolong');", "2628")]
    [DataRow("set ansi_warnings off; insert v (id, name) values (1, 'toolong')", "1/tool")]
    [DataRow("set ansi_warnings off; update v set name = 'toolong'", "5/tool")]
    [DataRow("insert v (id, name) values (null, null)", "/")]
    [DataRow("insert v (id, name) values (1, 'ab  ')", "1/ab  ")]
    public void ViewsRow_TakesItsColumnsWidths(string write, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table b (id int not null primary key, name varchar(4) not null, bin binary(2) null); insert b values (5, 'five', null); create table h (what varchar(99))",
            "create view v as select id, name, bin, cast(name as varchar(2)) two from b",
            "create trigger tr on v instead of insert, update as insert h select concat(id, '/', name) from inserted");
        if (int.TryParse(expected, out var error))
            Assert.Contains("table 'simulated.dbo.v', column", sim.AssertSqlError(write, error).Message);
        else
            _ = sim.ExecuteNonQuery(write);
        AreEqual(error == 0 ? expected : "", sim.ExecuteScalar("select isnull(string_agg(what, '|'), '') from h"));
    }
}
