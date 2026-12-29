using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for DML AFTER triggers — <c>CREATE TRIGGER</c>,
/// <c>DROP TRIGGER</c>, <c>DISABLE / ENABLE TRIGGER</c>, <c>ALTER TRIGGER</c>,
/// <c>CREATE OR ALTER TRIGGER</c>, the <c>INSERTED</c> / <c>DELETED</c>
/// pseudo-tables, multi-action triggers, multiple triggers per table,
/// trigger-error rollback, recursion suppression,
/// <c>TRIGGER_NESTLEVEL()</c>, and the joined shapes a production body is
/// built out of — an aliased <c>UPDATE ... FROM ... JOIN INSERTED</c>, an OR
/// in that join's ON clause, and a set-based <c>INSERT ... SELECT</c> out of
/// the pseudo-table. INSTEAD OF triggers have
/// <see cref="InsteadOfTriggerTests"/>. All behaviors probe-confirmed against
/// SQL Server 2025.
/// </summary>
[TestClass]
public sealed class TriggerTests
{
    private static DbConnection Seeded()
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t_target (id int primary key, v int);
            create table audit_log (action varchar(10), id int, oldv int, newv int);
            """).ExecuteNonQuery();
        return connection;
    }

    private static List<(string Action, int Id, int? OldV, int? NewV)> ReadAuditLog(DbConnection connection)
    {
        using var reader = connection.CreateCommand("select action, id, oldv, newv from audit_log order by id, action").ExecuteReader();
        var rows = new List<(string, int, int?, int?)>();
        while (reader.Read())
        {
            rows.Add((
                reader.GetString(0),
                reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetInt32(2),
                reader.IsDBNull(3) ? null : reader.GetInt32(3)));
        }
        return rows;
    }

    // === Trigger-body result sets ===

    /// <summary>
    /// A body <c>SELECT</c> is the firing statement's result set on real, so
    /// it reaches the client rather than being drained at the call site.
    /// </summary>
    [TestMethod]
    public void BodySelect_SurfacesAsTheStatementsResultSet()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr on t_target after insert as begin select 'from-trigger' as src, id from inserted; end").ExecuteNonQuery();
        using var reader = connection.CreateCommand("insert t_target values (1, 10)").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("from-trigger", reader.GetString(0));
        AreEqual(1, reader.GetInt32(1));
        IsFalse(reader.Read());
    }

    /// <summary>Several body SELECTs arrive in body order.</summary>
    [TestMethod]
    public void SeveralBodySelects_ArriveInOrder()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr on t_target after insert as begin select 'one' as a; select 'two' as b; end").ExecuteNonQuery();
        using var reader = connection.CreateCommand("insert t_target values (1, 10)").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("one", reader.GetString(0));
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual("two", reader.GetString(0));
        IsFalse(reader.NextResult());
    }

    /// <summary>
    /// Every firing trigger contributes its result sets. Which one goes first
    /// is deliberately not asserted — SQL Server leaves multi-trigger order
    /// unspecified without <c>sp_settriggerorder</c>.
    /// </summary>
    [TestMethod]
    public void SeveralTriggers_EachContributeAResultSet()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr_a on t_target after insert as begin select 'first' as a; end").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_b on t_target after insert as begin select 'second' as a; end").ExecuteNonQuery();
        using var reader = connection.CreateCommand("insert t_target values (1, 10)").ExecuteReader();
        var seen = new List<string>();
        do
        {
            while (reader.Read())
                seen.Add(reader.GetString(0));
        } while (reader.NextResult());
        seen.Sort(StringComparer.Ordinal);
        CollectionAssert.AreEqual(new[] { "first", "second" }, seen);
    }

    /// <summary>An INSTEAD OF body's SELECT surfaces the same way.</summary>
    [TestMethod]
    public void InsteadOfBodySelect_Surfaces()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr on t_target instead of insert as begin select 'instead' as a; end").ExecuteNonQuery();
        using var reader = connection.CreateCommand("insert t_target values (1, 10)").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("instead", reader.GetString(0));
    }

    /// <summary>
    /// The body's own DML contributes no result set, but its row count does
    /// count: real sends it ahead of the firing statement's, so the total an
    /// ExecuteNonQuery returns includes it — unless the body sets NOCOUNT, as
    /// EF Core's trigger-safe shape does (probed 2026-09-26 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("", 2)]
    [DataRow("set nocount on; ", 1)]
    public void BodyDml_CountsTowardTheTotal(string bodyPrefix, int total)
    {
        using var connection = Seeded();
        _ = connection.CreateCommand($"create trigger tr on t_target after insert as begin {bodyPrefix}insert audit_log values ('ins', 1, null, null); end").ExecuteNonQuery();
        AreEqual(total, connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery());
        HasCount(1, ReadAuditLog(connection));
    }

    // === Msg 334: a client-returning OUTPUT on a triggered target ===

    private const string Msg334 =
        "The target table 't_target' of the DML statement cannot have any enabled triggers if the statement contains an OUTPUT clause without INTO clause.";

    private static DbConnection SeededWithTrigger()
    {
        var connection = Seeded();
        _ = connection.CreateCommand("insert t_target values (1, 10), (2, 20)").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr on t_target after insert, update, delete as begin set nocount on; end").ExecuteNonQuery();
        return connection;
    }

    private static void AssertMsg334(DbConnection connection, string commandText)
    {
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(commandText).ExecuteNonQuery());
        AreEqual(334, ex.Number);
        AreEqual(Msg334, ex.Message);
    }

    /// <summary>
    /// Both the OUTPUT rows and the trigger's own result sets would be the
    /// statement's output, so real refuses the combination outright.
    /// </summary>
    [TestMethod]
    public void ClientReturningOutput_OnTriggeredTarget_RaisesMsg334()
    {
        using var connection = SeededWithTrigger();
        AssertMsg334(connection, "insert t_target output inserted.id values (3, 30)");
        AssertMsg334(connection, "update t_target set v = 5 output inserted.id where id = 1");
        AssertMsg334(connection, "delete t_target output deleted.id where id = 2");
        AssertMsg334(connection, "merge t_target using (values (1, 1)) as s (id, v) on t_target.id = s.id when matched then update set v = 9 output inserted.id;");
    }

    /// <summary>Sending OUTPUT to a destination instead is fine.</summary>
    [TestMethod]
    public void OutputIntoDestination_OnTriggeredTarget_IsAllowed()
    {
        using var connection = SeededWithTrigger();
        _ = connection.CreateCommand("create table sink (id int)").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target output inserted.id into sink values (3, 30)").ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand("select count(*) from sink").ExecuteScalar());
    }

    /// <summary>A plain DML on the same table is unaffected.</summary>
    [TestMethod]
    public void NoOutputClause_OnTriggeredTarget_IsAllowed()
    {
        using var connection = SeededWithTrigger();
        AreEqual(1, connection.CreateCommand("insert t_target values (3, 30)").ExecuteNonQuery());
    }

    /// <summary>
    /// The gate is a trigger for the statement's own action, despite the
    /// message's "any enabled triggers" wording (probe-confirmed).
    /// </summary>
    [TestMethod]
    public void OnlyATriggerForTheStatementsOwnAction_Blocks()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr on t_target after insert as begin set nocount on; end").ExecuteNonQuery();
        // UPDATE and DELETE have no trigger of their own, so their OUTPUT passes.
        _ = connection.CreateCommand("update t_target set v = 5 output inserted.id where id = 1").ExecuteNonQuery();
        _ = connection.CreateCommand("delete t_target output deleted.id where id = 1").ExecuteNonQuery();
        AssertMsg334(connection, "insert t_target output inserted.id values (2, 20)");
    }

    [TestMethod]
    public void DisabledTrigger_DoesNotBlockOutput()
    {
        using var connection = SeededWithTrigger();
        _ = connection.CreateCommand("disable trigger tr on t_target").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target output inserted.id values (3, 30)").ExecuteNonQuery();
    }

    /// <summary>An INSTEAD OF trigger counts the same as an AFTER one.</summary>
    [TestMethod]
    public void InsteadOfTrigger_BlocksOutputToo()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr on t_target instead of insert as begin set nocount on; end").ExecuteNonQuery();
        AssertMsg334(connection, "insert t_target output inserted.id values (1, 10)");
    }

    /// <summary>
    /// MERGE is gated per WHEN branch, not on the statement as a whole: only
    /// the actions it actually performs consult the trigger set, so an
    /// INSERT-only MERGE is unaffected by an UPDATE trigger and vice versa
    /// (probe-confirmed across the six trigger-action / branch combinations).
    /// </summary>
    [TestMethod]
    [DataRow("update", "when not matched then insert (id, v) values (s.id, s.v)", false)]
    [DataRow("update", "when matched then update set v = s.v", true)]
    [DataRow("insert", "when matched then update set v = s.v", false)]
    [DataRow("insert", "when not matched then insert (id, v) values (s.id, s.v)", true)]
    [DataRow("delete", "when matched then update set v = s.v", false)]
    public void Merge_IsGatedPerWhenBranch(string triggerAction, string whenClause, bool blocked)
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        _ = connection.CreateCommand($"create trigger tr on t_target after {triggerAction} as begin set nocount on; end").ExecuteNonQuery();
        var merge = $"merge t_target using (values (1, 99)) as s (id, v) on t_target.id = s.id {whenClause} output inserted.id;";
        if (blocked)
        {
            AssertMsg334(connection, merge);
        }
        else
        {
            _ = connection.CreateCommand(merge).ExecuteNonQuery();
        }
    }

    /// <summary>A MERGE performing both actions is blocked by either trigger.</summary>
    [TestMethod]
    public void Merge_WithBothBranches_IsBlockedByEitherTrigger()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr on t_target after update as begin set nocount on; end").ExecuteNonQuery();
        AssertMsg334(connection, """
            merge t_target using (values (1, 99)) as s (id, v) on t_target.id = s.id
            when matched then update set v = s.v
            when not matched then insert (id, v) values (s.id, s.v)
            output inserted.id;
            """);
    }

    /// <summary>
    /// It's a compile-time rule: real raises it from a branch that never runs.
    /// </summary>
    [TestMethod]
    public void UnTakenBranch_StillRaisesMsg334()
    {
        using var connection = SeededWithTrigger();
        AssertMsg334(connection, "if 1 = 0 insert t_target output inserted.id values (3, 30)");
    }

    // === sp_settriggerorder ===

    private static DbConnection SeededWithThreeTriggers()
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t_target (id int primary key, v int);
            create table fire_log (seq int identity(1,1), who varchar(10));
            """).ExecuteNonQuery();
        foreach (var name in new[] { "a", "b", "c" })
            _ = connection.CreateCommand($"create trigger tr_{name} on t_target after insert as insert fire_log(who) values ('{name}')").ExecuteNonQuery();
        return connection;
    }

    private static string FiringOrder(DbConnection connection)
    {
        _ = connection.CreateCommand("delete fire_log").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        _ = connection.CreateCommand("delete t_target").ExecuteNonQuery();
        return (string)connection.CreateCommand("select string_agg(who, '') within group (order by seq) from fire_log").ExecuteScalar()!;
    }

    /// <summary>
    /// First runs first and Last runs last. Only those two positions are
    /// asserted — the middle is unordered on real too, without further
    /// sp_settriggerorder calls.
    /// </summary>
    [TestMethod]
    public void SetTriggerOrder_PinsFirstAndLast()
    {
        using var connection = SeededWithThreeTriggers();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_c', @order='First', @stmttype='INSERT'").ExecuteNonQuery();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_a', @order='Last', @stmttype='INSERT'").ExecuteNonQuery();
        var order = FiringOrder(connection);
        StartsWith("c", order);
        EndsWith("a", order);
        AreEqual(3, order.Length);
    }

    /// <summary>The OBJECTPROPERTY read-backs are how the setting is observed.</summary>
    [TestMethod]
    public void SetTriggerOrder_SurfacesThroughObjectProperty()
    {
        using var connection = SeededWithThreeTriggers();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_c', @order='First', @stmttype='INSERT'").ExecuteNonQuery();
        object? Prop(string trigger, string property) =>
            connection.CreateCommand($"select objectproperty(object_id('{trigger}'), '{property}')").ExecuteScalar();
        AreEqual(1, Prop("tr_c", "ExecIsFirstInsertTrigger"));
        AreEqual(0, Prop("tr_c", "ExecIsLastInsertTrigger"));
        AreEqual(0, Prop("tr_b", "ExecIsFirstInsertTrigger"));
        // Ordering is per action: pinning INSERT leaves UPDATE alone.
        AreEqual(0, Prop("tr_c", "ExecIsFirstUpdateTrigger"));
        // NULL for anything that isn't a trigger.
        AreEqual(DBNull.Value, Prop("t_target", "ExecIsFirstInsertTrigger"));
    }

    [TestMethod]
    public void SetTriggerOrder_NoneClearsTheSlot()
    {
        using var connection = SeededWithThreeTriggers();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_c', @order='First', @stmttype='INSERT'").ExecuteNonQuery();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_c', @order='None', @stmttype='INSERT'").ExecuteNonQuery();
        AreEqual(0, connection.CreateCommand("select objectproperty(object_id('tr_c'), 'ExecIsFirstInsertTrigger')").ExecuteScalar());
    }

    /// <summary>
    /// A second claimant for an occupied slot is refused; re-pinning the
    /// trigger that already holds it is not a conflict.
    /// </summary>
    [TestMethod]
    public void SetTriggerOrder_DuplicateSlot_RaisesMsg15130()
    {
        using var connection = SeededWithThreeTriggers();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_c', @order='First', @stmttype='INSERT'").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand("exec sp_settriggerorder @triggername='tr_b', @order='First', @stmttype='INSERT'").ExecuteNonQuery());
        AreEqual(15130, ex.Number);
        AreEqual("There already exists a 'First' trigger for 'INSERT'.", ex.Message);
        // The incumbent may be re-pinned.
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_c', @order='First', @stmttype='INSERT'").ExecuteNonQuery();
    }

    /// <summary>Msg 15130 echoes both words as the caller wrote them.</summary>
    [TestMethod]
    public void SetTriggerOrder_Msg15130_EchoesCallerCasing()
    {
        using var connection = SeededWithThreeTriggers();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_c', @order='last', @stmttype='insert'").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand("exec sp_settriggerorder @triggername='tr_b', @order='last', @stmttype='insert'").ExecuteNonQuery());
        AreEqual("There already exists a 'last' trigger for 'insert'.", ex.Message);
    }

    /// <summary>Msg 15125, by contrast, lowercases the action.</summary>
    [TestMethod]
    public void SetTriggerOrder_ActionTheTriggerLacks_RaisesMsg15125()
    {
        using var connection = SeededWithThreeTriggers();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand("exec sp_settriggerorder @triggername='tr_a', @order='First', @stmttype='UPDATE'").ExecuteNonQuery());
        AreEqual(15125, ex.Number);
        AreEqual("Trigger 'tr_a' is not a trigger for 'update'.", ex.Message);
    }

    [TestMethod]
    public void SetTriggerOrder_InsteadOfTrigger_RaisesMsg15133()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t (id int primary key)").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_io on t instead of update as set nocount on").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand("exec sp_settriggerorder @triggername='tr_io', @order='First', @stmttype='UPDATE'").ExecuteNonQuery());
        AreEqual(15133, ex.Number);
        AreEqual("INSTEAD OF trigger 'tr_io' cannot be associated with an order.", ex.Message);
    }

    [TestMethod]
    public void SetTriggerOrder_UnknownTrigger_RaisesMsg15165()
    {
        using var connection = SeededWithThreeTriggers();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand("exec sp_settriggerorder @triggername='dbo.nope', @order='First', @stmttype='INSERT'").ExecuteNonQuery());
        AreEqual(15165, ex.Number);
        AreEqual("Could not find object 'dbo.nope' or you do not have permission.", ex.Message);
    }

    [TestMethod]
    [DataRow("@order='Middle', @stmttype='INSERT'")]
    [DataRow("@order='First', @stmttype='MERGE'")]
    public void SetTriggerOrder_InvalidArgument_RaisesMsg15600(string args)
    {
        using var connection = SeededWithThreeTriggers();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand($"exec sp_settriggerorder @triggername='tr_a', {args}").ExecuteNonQuery());
        AreEqual(15600, ex.Number);
        AreEqual("An invalid parameter or option was specified for procedure 'sys.sp_settriggerorder'.", ex.Message);
    }

    /// <summary>
    /// Msg 15600 is the procedure's own class 15 refusal: it ends the call and
    /// the caller's batch runs on — the order, the statement type's presence
    /// and the namespace from line 56, an unknown DML statement type from line
    /// 113 (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("@order='Middle', @stmttype='bogus'", 56)]
    [DataRow("@order='First', @stmttype=NULL", 56)]
    [DataRow("@order='First', @stmttype='INSERT', @namespace='bogus'", 56)]
    [DataRow("@order='First', @stmttype='CREATE_TABLE'", 113)]
    public void SetTriggerOrder_Msg15600_LeavesTheBatchRunning(string args, int line)
    {
        using var connection = SeededWithThreeTriggers();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand($"exec sp_settriggerorder @triggername='tr_a', {args}; insert fire_log(who) values ('after')").ExecuteNonQuery());
        AreEqual(15600, ex.Number);
        AreEqual(line, ex.LineNumber);
        AreEqual(1, connection.CreateCommand("select count(*) from fire_log where who = 'after'").ExecuteScalar());
    }

    /// <summary>A NULL trigger name is Msg 15165 naming <c>(null)</c>.</summary>
    [TestMethod]
    public void SetTriggerOrder_NullName_RaisesMsg15165()
    {
        using var connection = SeededWithThreeTriggers();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand("exec sp_settriggerorder NULL, 'First', 'INSERT'").ExecuteNonQuery());
        AreEqual("Could not find object '(null)' or you do not have permission.", ex.Message);
    }

    /// <summary>
    /// A namespace sends the name to a database-scope trigger whatever the
    /// statement type, and the order is set by a statement of the procedure,
    /// whose refusal — an event group, an event the trigger doesn't fire on,
    /// a DML action — ends the batch and rolls its transaction back (probed
    /// 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("'DDL_TABLE_EVENTS'", 15600)]
    [DataRow("'DROP_TABLE'", 15125)]
    [DataRow("'INSERT'", 15125)]
    public void SetTriggerOrder_ScopedRefusal_EndsTheBatch(string statementType, int number)
    {
        using var connection = SeededWithThreeTriggers();
        _ = connection.CreateCommand("create trigger tr_d on database for create_table as return").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            connection.CreateCommand($"begin tran; exec sp_settriggerorder 'tr_d', 'First', {statementType}, 'DATABASE'; insert fire_log(who) values ('after')").ExecuteNonQuery());
        AreEqual(number, ex.Number);
        AreEqual(135, ex.LineNumber);
        AreEqual(0, connection.CreateCommand("select @@trancount + (select count(*) from fire_log where who = 'after')").ExecuteScalar());
    }

    /// <summary>
    /// Inside the caller's transaction the procedure's own nests, so a
    /// refusal a TRY catches leaves <c>@@TRANCOUNT</c> one higher (probed
    /// 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void SetTriggerOrder_CaughtInsideACallersTransaction_LeavesItsLevelOpen()
    {
        using var connection = SeededWithThreeTriggers();
        AreEqual(2, connection.CreateCommand("""
            begin tran;
            begin try exec sp_settriggerorder 'nope', 'First', 'INSERT' end try begin catch end catch;
            select @@trancount
            """).ExecuteScalar());
    }

    /// <summary>Positional, schema-qualified and lowercase forms all bind.</summary>
    [TestMethod]
    public void SetTriggerOrder_AcceptsPositionalQualifiedAndLowercaseForms()
    {
        using var connection = SeededWithThreeTriggers();
        _ = connection.CreateCommand("exec sp_settriggerorder 'dbo.tr_a', 'First', 'INSERT'").ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand("select objectproperty(object_id('tr_a'), 'ExecIsFirstInsertTrigger')").ExecuteScalar());
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_a', @order='none', @stmttype='insert', @namespace=NULL").ExecuteNonQuery();
        AreEqual(0, connection.CreateCommand("select objectproperty(object_id('tr_a'), 'ExecIsFirstInsertTrigger')").ExecuteScalar());
    }

    /// <summary>ALTER TRIGGER replaces the object, so the order goes with it.</summary>
    [TestMethod]
    public void AlterTrigger_ResetsTheOrder()
    {
        using var connection = SeededWithThreeTriggers();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_a', @order='Last', @stmttype='INSERT'").ExecuteNonQuery();
        _ = connection.CreateCommand("alter trigger tr_a on t_target after insert as insert fire_log(who) values ('a')").ExecuteNonQuery();
        AreEqual(0, connection.CreateCommand("select objectproperty(object_id('tr_a'), 'ExecIsLastInsertTrigger')").ExecuteScalar());
    }

    /// <summary>
    /// <c>sys.trigger_events.is_first</c> / <c>is_last</c> report the same
    /// per-action slots OBJECTPROPERTY does — pinning INSERT leaves the same
    /// trigger's UPDATE row at 0 (probe-confirmed).
    /// </summary>
    [TestMethod]
    public void SysTriggerEvents_IsFirstIsLast_FollowSetTriggerOrder()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t_target (id int primary key, v int)").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_1 on t_target after insert, update as set nocount on").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_2 on t_target after insert as set nocount on").ExecuteNonQuery();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_1', @order='First', @stmttype='INSERT'").ExecuteNonQuery();
        _ = connection.CreateCommand("exec sp_settriggerorder @triggername='tr_2', @order='Last', @stmttype='INSERT'").ExecuteNonQuery();

        using var reader = connection.CreateCommand("""
            select object_name(object_id), type_desc, cast(is_first as int), cast(is_last as int)
            from sys.trigger_events
            order by object_name(object_id), type
            """).ExecuteReader();
        var rows = new List<(string, string, int, int)>();
        while (reader.Read())
            rows.Add((reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3)));
        CollectionAssert.AreEqual(
            new[] { ("tr_1", "INSERT", 1, 0), ("tr_1", "UPDATE", 0, 0), ("tr_2", "INSERT", 0, 1) },
            rows);
    }

    /// <summary>
    /// <c>sys.triggers.modify_date</c> advances on ALTER TRIGGER while
    /// create_date stands still.
    /// </summary>
    [TestMethod]
    public void SysTriggers_ModifyDate_AdvancesOnAlter()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t_target (id int primary key, v int)").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr on t_target after insert as set nocount on").ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand(
            "select count(*) from sys.triggers where name = 'tr' and modify_date = create_date").ExecuteScalar());
        var created = (DateTime)connection.CreateCommand("select create_date from sys.triggers where name = 'tr'").ExecuteScalar()!;
        // datetime rounds to 1/300 s, so put the ALTER in a later tick.
        _ = connection.CreateCommand("waitfor delay '00:00:00.020'").ExecuteNonQuery();
        _ = connection.CreateCommand("alter trigger tr on t_target after insert as select 1 as x").ExecuteNonQuery();
        using var reader = connection.CreateCommand("""
            select t.create_date, t.modify_date, o.modify_date
            from sys.triggers t join sys.objects o on o.object_id = t.object_id
            where t.name = 'tr'
            """).ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(created, reader.GetDateTime(0));
        IsGreaterThan(created, reader.GetDateTime(1));
        // sys.objects already projected the advanced date; the two agree.
        AreEqual(reader.GetDateTime(2), reader.GetDateTime(1));
    }

    // === AFTER INSERT ===

    [TestMethod]
    public void AfterInsert_FiresAndSeesInserted()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after insert
            as
                insert audit_log(action, id, oldv, newv)
                select 'I', id, null, v from inserted
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 100), (2, 200)").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        HasCount(2, log);
        AssertRow(("I", 1, null, 100), log[0]);
        AssertRow(("I", 2, null, 200), log[1]);
    }

    private static void AssertRow((string Action, int Id, int? OldV, int? NewV) expected, (string Action, int Id, int? OldV, int? NewV) actual)
    {
        AreEqual(expected.Action, actual.Action);
        AreEqual(expected.Id, actual.Id);
        AreEqual(expected.OldV, actual.OldV);
        AreEqual(expected.NewV, actual.NewV);
    }

    [TestMethod]
    public void For_IsSynonymForAfter()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target for insert
            as
                insert audit_log(action, id, oldv, newv)
                select 'F', id, null, v from inserted
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (5, 50)").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        HasCount(1, log);
        AreEqual("F", log[0].Action);
    }

    // === AFTER UPDATE ===

    [TestMethod]
    public void AfterUpdate_SeesBothInsertedAndDeleted()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("insert t_target values (1, 10), (2, 20)").ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after update
            as
                insert audit_log(action, id, oldv, newv)
                select 'U', i.id, d.v, i.v
                from inserted i join deleted d on i.id = d.id
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("update t_target set v = v + 1").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        HasCount(2, log);
        AssertRow(("U", 1, 10, 11), log[0]);
        AssertRow(("U", 2, 20, 21), log[1]);
    }

    // === AFTER DELETE ===

    [TestMethod]
    public void AfterDelete_SeesDeleted()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("insert t_target values (1, 10), (2, 20)").ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after delete
            as
                insert audit_log(action, id, oldv, newv)
                select 'D', id, v, null from deleted
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("delete from t_target where id = 1").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        HasCount(1, log);
        AssertRow(("D", 1, 10, null), log[0]);
    }

    // === Multi-action trigger ===

    [TestMethod]
    public void MultiAction_TriggerHandlesInsertAndUpdate()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after insert, update
            as
                insert audit_log(action, id, oldv, newv)
                select case when d.id is null then 'I' else 'U' end, i.id, d.v, i.v
                from inserted i left join deleted d on i.id = d.id
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10); update t_target set v = 99 where id = 1").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        HasCount(2, log);
        AssertRow(("I", 1, null, 10), log[0]);
        AssertRow(("U", 1, 10, 99), log[1]);
    }

    // === Multiple triggers, all fire ===

    [TestMethod]
    public void MultipleTriggers_AllFire()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_a on t_target after insert
            as insert audit_log values('A', 0, null, null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_b on t_target after insert
            as insert audit_log values('B', 0, null, null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select action from audit_log order by action").ExecuteReader();
        var actions = new List<string>();
        while (reader.Read())
            actions.Add(reader.GetString(0));
        CollectionAssert.AreEqual(new[] { "A", "B" }, actions);
    }

    // === Trigger-error rollback ===

    [TestMethod]
    public void TriggerThrow_RollsBackDml()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after insert
            as
            begin
                if exists (select 1 from inserted where v < 0)
                    throw 50001, 'negative not allowed', 1;
            end
            """).ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand("insert t_target values (5, -1)").ExecuteNonQuery());
        AreEqual(50001, ex.Number);
        // Row must NOT exist — trigger throw rolls back the DML.
        using var reader = connection.CreateCommand("select count(*) from t_target where id = 5").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(0, reader.GetInt32(0));
    }

    // === DISABLE / ENABLE TRIGGER ===

    [TestMethod]
    public void DisableTrigger_SuppressesFiring()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after insert
            as insert audit_log values('I', 0, null, null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("disable trigger tr_t on t_target").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        IsEmpty(log);

        _ = connection.CreateCommand("enable trigger tr_t on t_target").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (2, 20)").ExecuteNonQuery();
        log = ReadAuditLog(connection);
        HasCount(1, log);
    }

    [TestMethod]
    public void DisableTriggerAll_SuppressesEveryTriggerOnTable()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_a on t_target after insert as insert audit_log values('A', 0, null, null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_b on t_target after insert as insert audit_log values('B', 0, null, null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("disable trigger all on t_target").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        IsEmpty(ReadAuditLog(connection));
    }

    // === DROP TRIGGER ===

    [TestMethod]
    public void DropTrigger_RemovesIt()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after insert
            as insert audit_log values('I', 0, null, null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("drop trigger tr_t").ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        IsEmpty(ReadAuditLog(connection));
    }

    [TestMethod]
    public void DropTrigger_Missing_Raises3701()
    {
        using var connection = Seeded();
        var ex = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand("drop trigger tr_nonexistent").ExecuteNonQuery());
        AreEqual(3701, ex.Number);
    }

    [TestMethod]
    public void DropTriggerIfExists_Missing_Silent()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("drop trigger if exists tr_nonexistent").ExecuteNonQuery();
    }

    // === CREATE TRIGGER errors ===

    [TestMethod]
    public void CreateTrigger_OnMissingTable_Raises8197()
    {
        using var connection = Seeded();
        var ex = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand(
                "create trigger tr_missing on no_such_table after insert as select 1").ExecuteNonQuery());
        AreEqual(8197, ex.Number);
    }

    /// <summary>
    /// Real parses a trigger's body before it resolves the parent, so a syntax
    /// error there outranks the missing parent, while a binder error, or a
    /// view an AFTER trigger names, doesn't; a temporary parent is Msg 167
    /// ahead of the body's syntax errors, and a word leading the action list
    /// is an invalid event type (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create trigger tr on missing after insert as select 1 from ; select", "102/1@1")]
    [DataRow("create trigger tr on missing after insert as\nselect 1\nselect 2\nselect 3 from", "102/1@4")]
    [DataRow("create trigger tr on missing instead of insert as select 1 from ;", "102/1@1")]
    [DataRow("create trigger tr on dbo.missing after insert as select 1 from ; select 2 +;", "102/1@1 102/1@1")]
    [DataRow("create trigger tr on missing after insert as if 1 select 2", "4145/1@1")]
    [DataRow("create trigger tr on missing with encryption after insert as select 1 from ;", "102/1@1")]
    [DataRow("create trigger tr on missing after insert as select @nope", "137/2@1")]
    [DataRow("create trigger tr on missing after insert as select 1", "8197/4@1")]
    [DataRow("create trigger tr on missing instead of insert as select nosuch from inserted", "8197/4@1")]
    [DataRow("create trigger tr on v_plain after insert as select 1", "8197/6@1")]
    [DataRow("create trigger tr on v_plain after insert as select 1 from ;", "102/1@1")]
    [DataRow("create trigger tr on #tmp after insert as select 1 from ;", "167/1@1 102/1@1")]
    [DataRow("create trigger tr on ##g after insert as select 1", "167/1@1")]
    [DataRow("create trigger tr on missing after bogus as select 1", "1084/1@1")]
    [DataRow("create trigger tr on missing after insert, bogus as select 1", "102/1@1")]
    public void CreateTrigger_BodySyntaxBeforeTheParent(string sql, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create view v_plain as select 1 a");
        var error = ThrowsExactly<SimulatedSqlException>(() => simulation.ExecuteNonQuery(sql));
        AreEqual(expected, string.Join(" ", error.Errors.Select(entry => $"{entry.Number}/{entry.State}@{entry.LineNumber}")));
        foreach (var entry in error.Errors)
            AreEqual("tr", entry.Procedure);
    }

    [TestMethod]
    public void CreateTrigger_DuplicateName_Raises2714()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr_t on t_target after insert as select 1").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand("create trigger tr_t on t_target after insert as select 1").ExecuteNonQuery());
        AreEqual(2714, ex.Number);
    }

    // === ALTER TRIGGER ===

    [TestMethod]
    public void AlterTrigger_ReplacesBody()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after insert
            as insert audit_log values('OLD', 0, null, null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("""
            alter trigger tr_t on t_target after insert
            as insert audit_log values('NEW', 0, null, null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        HasCount(1, log);
        AreEqual("NEW", log[0].Action);
    }

    [TestMethod]
    public void CreateOrAlterTrigger_UpsertsBody()
    {
        using var connection = Seeded();
        // First time: creates.
        _ = connection.CreateCommand("""
            create or alter trigger tr_t on t_target after insert
            as insert audit_log values('V1', 0, null, null);
            """).ExecuteNonQuery();
        // Second time: replaces.
        _ = connection.CreateCommand("""
            create or alter trigger tr_t on t_target after insert
            as insert audit_log values('V2', 0, null, null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        HasCount(1, log);
        AreEqual("V2", log[0].Action);
    }

    // === Recursion guard ===

    [TestMethod]
    public void DirectRecursion_Suppressed()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        // Trigger updates self → without recursion-guard would infinite-loop.
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after update
            as
                update t_target set v = v + 100 where id = (select top 1 id from inserted)
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("update t_target set v = v + 1 where id = 1").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select v from t_target where id = 1").ExecuteReader();
        IsTrue(reader.Read());
        // Initial 10 → updated to 11 → trigger fires once, adds 100 → 111.
        // Trigger's own update does NOT re-fire the trigger.
        AreEqual(111, reader.GetInt32(0));
    }

    // === TRIGGER_NESTLEVEL() ===

    [TestMethod]
    public void TriggerNestLevel_IsOneAtTopLevelTrigger()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after insert
            as
                insert audit_log(action, id, oldv, newv)
                values ('N', trigger_nestlevel(), null, null)
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10)").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        HasCount(1, log);
        AssertRow(("N", 1, null, null), log[0]);
    }

    [TestMethod]
    public void TriggerNestLevel_IsZeroOutsideTrigger()
    {
        using var connection = Seeded();
        using var reader = connection.CreateCommand("select trigger_nestlevel()").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(0, reader.GetInt32(0));
    }

    [TestMethod]
    public void TriggerNestLevel_ByObjectAndKind_CountsTheMatchingFrames()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table u (a int); create table log (w varchar(40))",
            """
            create trigger tr on t after insert as
            begin
                insert log values (concat('tr ', trigger_nestlevel(), ' ', trigger_nestlevel(object_id('tr')), ' ', trigger_nestlevel(object_id('tu')), ' ',
                    trigger_nestlevel(0, 'AFTER', 'DML'), ' ', trigger_nestlevel(0, 'IOT', 'DML'), ' ', trigger_nestlevel(object_id('tr'), 'IOT', 'DML')));
                if trigger_nestlevel(object_id('tr')) < 2 insert u values (1);
            end
            """,
            "create trigger tu on u after insert as insert t values (2)",
            "insert t values (1)");
        AreEqual("tr 1 1 0 1 0 0|tr 3 2 1 3 0 0", simulation.ExecuteScalar("select string_agg(w, '|') within group (order by w) from log"));
    }

    [TestMethod]
    public void TriggerNestLevel_CountsAnInsteadOfTriggerAsIot()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table log (w varchar(40))",
            "create view v as select a from t",
            "create trigger tv on v instead of insert as insert log values (concat(trigger_nestlevel(0, 'IOT', 'DML'), ' ', trigger_nestlevel(0, 'AFTER', 'DML')))",
            "insert v values (1)");
        AreEqual("1 0", simulation.ExecuteScalar("select w from log"));
    }

    [TestMethod]
    [DataRow("select trigger_nestlevel(1)", 0)]
    [DataRow("select trigger_nestlevel(1.5, 'after', N'dml')", 0)]
    public void TriggerNestLevel_OutsideATrigger_IsZero(string sql, int expected)
        => AreEqual(expected, new Simulation().ExecuteScalar(sql));

    [TestMethod]
    [DataRow("select trigger_nestlevel(null)")]
    [DataRow("select trigger_nestlevel(1, null, 'DML')")]
    public void TriggerNestLevel_NullArgument_IsNull(string sql)
        => AreEqual(DBNull.Value, new Simulation().ExecuteScalar(sql));

    [TestMethod]
    [DataRow("select trigger_nestlevel(1, 'x', 'DML')")]
    [DataRow("select trigger_nestlevel(1, 'AFTER')")]
    [DataRow("select trigger_nestlevel(1, 'AFTER', 'x')")]
    [DataRow("select trigger_nestlevel(1, 'IOT', 'DDL')")]
    [DataRow("declare @t varchar(5) = 'x'; select trigger_nestlevel(1, @t, 'DML')")]
    public void TriggerNestLevel_BadKind_RaisesMsg225(string sql)
        => new Simulation().AssertSqlError(sql, 225, "The parameters supplied for the built-in function \"Trigger_NestLevel\" are not valid.");

    // === Inserted/Deleted resolution outside trigger ===

    [TestMethod]
    public void Inserted_OutsideTrigger_Raises208()
    {
        using var connection = Seeded();
        var ex = Throws<SimulatedSqlException>(() =>
            _ = connection.CreateCommand("select * from inserted").ExecuteScalar());
        AreEqual(208, ex.Number);
    }

    // === MERGE INSERT branch fires AFTER INSERT trigger ===

    [TestMethod]
    public void Merge_InsertBranch_FiresAfterInsertTrigger()
    {
        // EF Core 10's batched-SaveChanges emit shape is MERGE…USING (VALUES …)
        // ON 1=0 WHEN NOT MATCHED THEN INSERT … OUTPUT INSERTED. Verify the
        // trigger dispatch wired into Simulation.Merge.Execution.cs fires under that
        // shape (the regular-INSERT path is covered separately).
        //
        // The OUTPUT is dropped from the shape here: real refuses a
        // client-returning OUTPUT on a table with an enabled trigger
        // (Msg 334), which is exactly why EF switches emit shape once
        // HasTrigger is declared. What this test is for — the INSERT
        // branch reaching trigger dispatch — doesn't depend on OUTPUT.
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after insert
            as
                insert audit_log(action, id, oldv, newv)
                select 'M', id, null, v from inserted
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("""
            merge t_target using (values (1, 100), (2, 200)) as src (id, v) on 1 = 0
            when not matched then insert (id, v) values (src.id, src.v);
            """).ExecuteNonQuery();

        var log = ReadAuditLog(connection);
        HasCount(2, log);
        AssertRow(("M", 1, null, 100), log[0]);
        AssertRow(("M", 2, null, 200), log[1]);
    }

    // === sys.triggers / sys.objects integration ===

    [TestMethod]
    public void SysTriggers_ListsTrigger()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr_t on t_target after insert as select 1").ExecuteNonQuery();
        using var reader = connection.CreateCommand(
            "select name, type, type_desc, is_disabled, is_instead_of_trigger from sys.triggers where name = 'tr_t'").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("tr_t", reader.GetString(0));
        AreEqual("TR", reader.GetString(1));
        AreEqual("SQL_TRIGGER", reader.GetString(2));
        IsFalse(reader.GetBoolean(3));
        IsFalse(reader.GetBoolean(4));
    }

    [TestMethod]
    public void SysObjects_TriggerType_IsTR()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr_t on t_target after insert as select 1").ExecuteNonQuery();
        using var reader = connection.CreateCommand(
            "select type, type_desc from sys.objects where name = 'tr_t'").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("TR", reader.GetString(0));
        AreEqual("SQL_TRIGGER", reader.GetString(1));
    }

    [TestMethod]
    public void SysTriggers_Disabled_ReportsTrue()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("create trigger tr_t on t_target after insert as select 1").ExecuteNonQuery();
        _ = connection.CreateCommand("disable trigger tr_t on t_target").ExecuteNonQuery();
        using var reader = connection.CreateCommand("select is_disabled from sys.triggers where name = 'tr_t'").ExecuteReader();
        IsTrue(reader.Read());
        IsTrue(reader.GetBoolean(0));
    }

    // === @@ROWCOUNT inside trigger ===

    [TestMethod]
    public void Rowcount_InsideTrigger_ReflectsFiringDml()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("""
            create trigger tr_t on t_target after insert
            as
                insert audit_log(action, id, oldv, newv) values ('R', @@rowcount, null, null)
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_target values (1, 10), (2, 20)").ExecuteNonQuery();
        var log = ReadAuditLog(connection);
        HasCount(1, log);
        AreEqual(2, log[0].Id);  // @@ROWCOUNT was 2 (matched the INSERT's count).
    }

    // === Joined UPDATE through INSERTED ===
    //
    // A production AFTER INSERT body rarely reads one row. It reaches its own
    // table through an alias and joins the pseudo-table:
    //
    //     update n set n.tag = ... from t_node n join inserted i on n.id = i.id
    //
    // which is the same family as the aliased `delete <alias> from ...` form —
    // a form that enforced no parent-side referential action at all until it
    // was probed. The shapes below are what such bodies are built out of: an
    // OR in that join's ON clause, a scalar UDF in the SET, a set-based
    // INSERT..SELECT out of INSERTED, and the nested dispatch the body's own
    // updates cause. Every value is probe-confirmed against SQL Server 2025.

    private static DbConnection SeededNodes()
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t_node (
                id int primary key,
                parent_id int null,
                tag nvarchar(50) not null,
                state int not null);
            create table t_node_log (node_id int not null, tag nvarchar(50) not null);
            create table t_gate (name nvarchar(50) not null, value nvarchar(50) not null);
            insert t_node values (1, null, 'root', 9), (2, null, 'other', 9);
            """).ExecuteNonQuery();
        return connection;
    }

    private static List<(int Id, int? ParentId, string Tag, int State)> ReadNodes(DbConnection connection)
    {
        using var reader = connection.CreateCommand(
            "select id, parent_id, tag, state from t_node order by id").ExecuteReader();
        var rows = new List<(int, int?, string, int)>();
        while (reader.Read())
        {
            rows.Add((
                reader.GetInt32(0),
                reader.IsDBNull(1) ? null : reader.GetInt32(1),
                reader.GetString(2),
                reader.GetInt32(3)));
        }
        return rows;
    }

    private static List<(int NodeId, string Tag)> ReadNodeLog(DbConnection connection)
    {
        using var reader = connection.CreateCommand(
            "select node_id, tag from t_node_log order by node_id, tag").ExecuteReader();
        var rows = new List<(int, string)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetString(1)));
        return rows;
    }

    [TestMethod]
    public void JoinedUpdateThroughInserted_RewritesEveryInsertedRow()
    {
        using var connection = SeededNodes();
        // Two character classes, like the production functions this mirrors:
        // the first turns separators into a dash, the second drops what is
        // left. The dash has to sit inside the second class's keep set or the
        // loop replaces its own output forever.
        _ = connection.CreateCommand("""
            create function dbo.t_norm(@s nvarchar(50)) returns nvarchar(50)
            as
            begin
                while patindex('%[ _.]%', @s) > 0
                    set @s = stuff(@s, patindex('%[ _.]%', @s), 1, '-');
                while patindex('%[^a-z0-9-]%', @s) > 0
                    set @s = stuff(@s, patindex('%[^a-z0-9-]%', @s), 1, '');
                return @s;
            end
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_node on t_node after insert
            as
                update n set n.tag = dbo.t_norm(n.tag) from t_node n join inserted i on n.id = i.id
            """).ExecuteNonQuery();
        _ = connection.CreateCommand(
            "insert t_node values (10, 1, 'New Tag #1', 0), (11, 2, 'New Tag #2', 0)").ExecuteNonQuery();
        var nodes = ReadNodes(connection);
        HasCount(4, nodes);
        // The join confines the rewrite to INSERTED, so the seeded rows keep
        // their tags. Case survives the `[^a-z0-9-]` filter: under a
        // case-insensitive collation that range already covers A-Z, so the
        // class matches neither case and the filter strips neither.
        AreEqual((1, null, "root", 9), nodes[0]);
        AreEqual((2, null, "other", 9), nodes[1]);
        AreEqual((10, 1, "New-Tag-1", 0), nodes[2]);
        AreEqual((11, 2, "New-Tag-2", 0), nodes[3]);
    }

    [TestMethod]
    public void JoinedUpdateThroughInserted_OrInTheOnClause_AlsoReachesTheParents()
    {
        using var connection = SeededNodes();
        _ = connection.CreateCommand("""
            create trigger tr_node on t_node after insert
            as
                update n set n.state = 1 from t_node n join inserted i
                    on n.id = i.id or n.id = i.parent_id
                where i.state = 0
            """).ExecuteNonQuery();
        _ = connection.CreateCommand(
            "insert t_node values (10, 1, 'a', 0), (11, 2, 'b', 0)").ExecuteNonQuery();
        // Both arms fire: the inserted rows by id, and rows 1 and 2 because
        // the inserted rows name them as parents. A hash join can't answer an
        // OR, so this is the nested-loop path.
        var states = ReadNodes(connection).Select(n => (n.Id, n.State)).ToList();
        HasCount(4, states);
        AreEqual((1, 1), states[0]);
        AreEqual((2, 1), states[1]);
        AreEqual((10, 1), states[2]);
        AreEqual((11, 1), states[3]);
    }

    [TestMethod]
    public void JoinedUpdateThroughInserted_OrInTheOnClause_DrivesOnlyFromQualifyingInsertedRows()
    {
        using var connection = SeededNodes();
        _ = connection.CreateCommand("""
            create trigger tr_node on t_node after insert
            as
                update n set n.state = 1 from t_node n join inserted i
                    on n.id = i.id or n.id = i.parent_id
                where i.state = 0
            """).ExecuteNonQuery();
        // Row 12 names parent 1 but the WHERE eliminates it; row 13 names
        // parent 2 and survives. Asserting the discrimination rather than a
        // bare absence is what makes this fail if the body never ran at all:
        // parent 2 has to move and parent 1 has to stay.
        _ = connection.CreateCommand(
            "insert t_node values (12, 1, 'c', 5), (13, 2, 'd', 0)").ExecuteNonQuery();
        var states = ReadNodes(connection).Select(n => (n.Id, n.State)).ToList();
        HasCount(4, states);
        AreEqual((1, 9), states[0]);
        AreEqual((2, 1), states[1]);
        AreEqual((12, 5), states[2]);
        AreEqual((13, 1), states[3]);
    }

    [TestMethod]
    public void SetBasedInsertFromInserted_GatedOnAnotherTable()
    {
        using var connection = SeededNodes();
        _ = connection.CreateCommand("""
            create trigger tr_node on t_node after insert
            as
                insert t_node_log select i.id, i.tag from inserted i
                    inner join t_gate g on g.name = 'enabled' and g.value = 'true'
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("insert t_node values (10, 1, 'Gate Closed', 0)").ExecuteNonQuery();
        IsEmpty(ReadNodeLog(connection));

        _ = connection.CreateCommand("insert t_gate values ('enabled', 'true')").ExecuteNonQuery();
        _ = connection.CreateCommand(
            "insert t_node values (11, 1, 'Gate Open', 0), (12, 2, 'Gate Open 2', 0)").ExecuteNonQuery();
        // One log row per inserted row, from the one gate row — and the tag is
        // INSERTED's, which is the row as written rather than as any later
        // statement leaves it.
        var log = ReadNodeLog(connection);
        HasCount(2, log);
        AreEqual((11, "Gate Open"), log[0]);
        AreEqual((12, "Gate Open 2"), log[1]);
    }

    [TestMethod]
    public void AfterInsertBodyUpdates_EachFireTheAfterUpdateTrigger()
    {
        using var connection = SeededNodes();
        _ = connection.CreateCommand("""
            create trigger tr_node_au on t_node after update
            as
                insert t_node_log select d.id, 'au' from deleted d
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("""
            create trigger tr_node_ai on t_node after insert
            as
            begin
                update n set n.tag = n.tag from t_node n join inserted i on n.id = i.id;
                update n set n.state = 1 from t_node n join inserted i
                    on n.id = i.id or n.id = i.parent_id
                where i.state = 0;
            end
            """).ExecuteNonQuery();
        _ = connection.CreateCommand(
            "insert t_node values (10, 1, 'a', 0), (11, 2, 'b', 0)").ExecuteNonQuery();
        // Six, not two: the AFTER UPDATE trigger fires once per statement in
        // the AFTER INSERT body, over that statement's own DELETED set — the
        // first update reaches the two inserted rows, the second reaches those
        // two plus both parents. A no-op self-assignment still counts.
        var log = ReadNodeLog(connection);
        HasCount(6, log);
        AreEqual((1, "au"), log[0]);
        AreEqual((2, "au"), log[1]);
        AreEqual((10, "au"), log[2]);
        AreEqual((10, "au"), log[3]);
        AreEqual((11, "au"), log[4]);
        AreEqual((11, "au"), log[5]);
    }

    /// <summary>
    /// <c>ALTER TABLE … { ENABLE | DISABLE } TRIGGER</c> toggles the table's
    /// triggers by name or all at once; a name the table lacks is Msg 4920 and
    /// toggles none (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void AlterTable_DisableAndEnableTrigger()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int); create table log (n int)",
            "create trigger tr on t after insert as insert log values (1)");
        _ = sim.ExecuteNonQuery("alter table t disable trigger tr; insert t values (1)");
        AreEqual(0, sim.ExecuteScalar("select count(*) from log"));
        _ = sim.ExecuteNonQuery("alter table t enable trigger all; insert t values (2)");
        AreEqual(1, sim.ExecuteScalar("select count(*) from log"));
        sim.AssertSqlError("alter table t disable trigger tr, nosuch", 4920, "ALTER TABLE failed because trigger 'nosuch' on table 't' does not exist.");
        IsFalse((bool)sim.ExecuteScalar("select is_disabled from sys.triggers where name = 'tr'")!);
    }

    /// <summary>
    /// A body ROLLBACK ends the firing statement's own transaction (or the
    /// user's): the statement's rows are undone, what the body writes after it
    /// stands, and the batch ends with Msg 3609 when the body returns (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("")]
    [DataRow("begin tran; ")]
    public void BodyRollback_EndsTheTransactionAndTheBatch(string prefix)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table rt (a int); create table note (n int)",
            "create trigger rttr on rt after insert as begin insert note values (@@trancount); rollback; insert note values (@@trancount); end");
        var error = simulation.AssertSqlError($"{prefix}insert rt values (1); insert note values (7)", 3609);
        AreEqual("The transaction ended in the trigger. The batch has been aborted.", error.Errors[^1].Message);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from rt"));
        // The note written before the ROLLBACK is undone with the unit; the one
        // after it stands, reading 2 — an INSERT's own transaction on top of
        // none, as it does outside any trigger.
        AreEqual("2", simulation.ExecuteScalar("select string_agg(cast(n as varchar), ',') from note"));
        AreEqual(0, simulation.ExecuteScalar("select @@trancount"));
    }

    [TestMethod]
    [Description("An INSERT … SELECT producing no rows still fires the AFTER trigger, over an empty INSERTED.")]
    public void AfterInsert_ZeroRowInsertSelect_Fires()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table note (n int)",
            "create trigger tr on t after insert as insert note select count(*) from inserted");
        _ = simulation.ExecuteNonQuery("insert t select a from t where a = 99");
        AreEqual("0", simulation.ExecuteScalar("select string_agg(cast(n as varchar), ',') from note"));
    }

    [TestMethod]
    [Description("Unpinned AFTER triggers fire in creation order, whatever their names.")]
    public void AfterTriggers_Unpinned_FireInCreationOrder()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table note (id int identity, n varchar(10))",
            "create trigger zz on t after insert as insert note (n) values ('zz')",
            "create trigger aa on t after insert as insert note (n) values ('aa')",
            "create trigger mm on t after insert as insert note (n) values ('mm')");
        _ = simulation.ExecuteNonQuery("insert t values (1)");
        AreEqual("zz,aa,mm", simulation.ExecuteScalar("select string_agg(n, ',') within group (order by id) from note"));
    }

    // === The pseudo-tables, the change-detection intrinsics and the trigger's unit ===

    [TestMethod]
    [Description("An INSTEAD OF UPDATE trigger on a table reads the SET list through UPDATE(col) / COLUMNS_UPDATED(), and INSERTED keeps the row's rowversion.")]
    public void InsteadOfUpdate_OnATable_ReadsTheSetListAndTheRowversion()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int primary key, a int, b int, rv rowversion); create table note (n varchar(20))",
            "insert t (id, a, b) values (1, 1, 1)",
            "create trigger tr on t instead of update as insert note select concat(case when update(b) then 'b' end, case when update(a) then 'a' end, ':', convert(varchar(10), columns_updated(), 1), ':', case when rv is null then 'null' else 'set' end) from inserted");
        _ = simulation.ExecuteNonQuery("update t set b = 2");
        AreEqual("b:0x04:set", simulation.ExecuteScalar("select n from note"));
    }

    [TestMethod]
    [Description("UPDATE(col) on a computed column is Msg 2114 at CREATE TRIGGER, and in a DDL trigger Msg 1097.")]
    public void UpdateOfAComputedColumn_IsMsg2114_AndInADdlTrigger_Msg1097()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int, c as a + 1 persisted)");
        simulation.AssertSqlError("create trigger tr on t after update as if update(c) select 1", 2114,
            "Column 'c' cannot be used in an IF UPDATE clause because it is a computed column.");
        simulation.AssertSqlError("create trigger trd on database for create_table as if update(a) select 1", 1097,
            "Cannot use If UPDATE within this CREATE TRIGGER statement.");
    }

    [TestMethod]
    [Description("An UPDATE whose SET list assigns only variables changes no column, and its trigger reads empty INSERTED / DELETED.")]
    public void VariableOnlyUpdate_FiresOverEmptyPseudoTables()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table note (i int, d int)",
            "insert t values (1), (2)",
            "create trigger tr on t after update as insert note select (select count(*) from inserted), (select count(*) from deleted)");
        _ = simulation.ExecuteNonQuery("declare @v int; update t set @v = a");
        AreEqual("0,0", simulation.ExecuteScalar("select concat(i, ',', d) from note"));
    }

    [TestMethod]
    [Description("A body fired by an auto-commit statement sets and rolls back to a savepoint of the statement's own unit.")]
    public void SavepointInTheAutoCommitUnit_RollsBackToIt()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table note (n int)",
            "create trigger tr on t after insert as begin save tran s1; insert note values (1); rollback tran s1; insert note values (2); end");
        _ = simulation.ExecuteNonQuery("insert t values (5)");
        AreEqual("2", simulation.ExecuteScalar("select string_agg(cast(n as varchar), ',') from note"));
        AreEqual(1, simulation.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    [Description("An error a body's TRY catches under XACT_ABORT ON dooms the auto-commit unit: XACT_STATE() reads -1 and a write is Msg 3930, followed by Msg 3621 at line 1.")]
    public void CaughtErrorInTheBody_DoomsTheUnit()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table note (n int)",
            "create trigger tr on t after insert as begin try select 1 / 0 end try begin catch insert note values (xact_state()) end catch");
        var error = simulation.AssertSqlError("select 1\ninsert t values (5)", 3930);
        AreEqual("tr", error.Errors[0].Procedure);
        AreEqual(3621, error.Errors[^1].Number);
        AreEqual(1, error.Errors[^1].LineNumber);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from t"));
        AreEqual(0, simulation.ExecuteScalar("select count(*) from note"));
    }

    [TestMethod]
    [Description("An error ending a trigger body is followed by Msg 3621 at line 1, whatever line the firing statement is on.")]
    public void ErrorEndingTheBody_IsFollowedByMsg3621AtLine1()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int primary key)",
            "insert t values (1)",
            "create trigger tr on t after insert as insert t values (1)");
        var error = simulation.AssertSqlError("select 1\n\ninsert t values (2)", 2627);
        AreEqual(3621, error.Errors[^1].Number);
        AreEqual(1, error.Errors[^1].LineNumber);
    }

    [TestMethod]
    [Description("An AFTER trigger's body reading a text / ntext / image column of INSERTED or DELETED is Msg 311 at CREATE; an INSTEAD OF trigger's may.")]
    public void LegacyLobColumnOfThePseudoTables_IsMsg311()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (id int primary key, x text)");
        simulation.AssertSqlError("create trigger tr on t after insert as select x from inserted", 311,
            "Cannot use text, ntext, or image columns in the 'inserted' and 'deleted' tables.");
        _ = simulation.AssertSqlError("create trigger tr on t after delete as select * into dbo.cap from deleted", 311);
        simulation.ExecuteBatches(
            "create trigger tr on t after insert as select id from inserted",
            "create trigger ti on t instead of update as select datalength(x) from inserted");
        AreEqual(2, simulation.ExecuteScalar("select count(*) from sys.triggers"));
    }

    // === DISABLE / ENABLE TRIGGER ===

    [TestMethod]
    [Description("DISABLE TRIGGER takes a list, a name the table doesn't carry is Msg 1088 state 119 toggling none, a rollback undoes it, and ALTER TRIGGER keeps a disabled trigger disabled.")]
    public void DisableTrigger_ListMissingNameRollbackAndAlter()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int)",
            "create trigger ta on t after insert as select 1",
            "create trigger tb on t after insert as select 2",
            "disable trigger dbo.ta, dbo.tb on dbo.t");
        AreEqual(2, simulation.ExecuteScalar("select count(*) from sys.triggers where is_disabled = 1"));
        simulation.AssertSqlError("enable trigger ta, dbo.nosuch on t", 1088,
            "Cannot find the object \"dbo.nosuch\" because it does not exist or you do not have permissions.");
        AreEqual(2, simulation.ExecuteScalar("select count(*) from sys.triggers where is_disabled = 1"));
        _ = simulation.ExecuteNonQuery("begin tran; enable trigger ta on t; rollback");
        AreEqual(2, simulation.ExecuteScalar("select count(*) from sys.triggers where is_disabled = 1"));
        simulation.ExecuteBatches("alter trigger ta on t after insert as select 3");
        IsTrue((bool)simulation.ExecuteScalar("select is_disabled from sys.triggers where name = 'ta'")!);
    }

    // === CREATE / ALTER / DROP TRIGGER refusals ===

    [TestMethod]
    [Description("A trigger lives in its parent's schema: an unqualified name lands there, another schema is Msg 2103.")]
    public void TriggerSchema_FollowsItsParent()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create schema s",
            "create table s.u (a int); create table dbo.t (a int)",
            "create trigger tx on s.u after insert as select 1");
        AreEqual("s", simulation.ExecuteScalar("select schema_name(schema_id) from sys.objects where name = 'tx'"));
        simulation.AssertSqlError("create trigger s.ty on dbo.t after insert as select 1", 2103,
            "Cannot create trigger 's.ty' because its schema is different from the schema of the target table or view.");
    }

    [TestMethod]
    [DataRow("create trigger tr on t after insert, insert as select 1", 1034)]
    [DataRow("create trigger tr on t for insert with append as select 1", 195)]
    [DataRow("alter trigger nosuch on t after insert as select 1", 208)]
    [DataRow("drop trigger dbo.tr0 on dbo.t", 102)]
    [DataRow("create trigger tv on vc instead of insert as select 1", 2112)]
    [Description("The trigger statement refusals: a repeated action, a legacy WITH APPEND, a missing ALTER target (state 6), a table after DROP's ON, and an INSTEAD OF trigger on a CHECK OPTION view.")]
    public void TriggerStatementRefusals(string sql, int number)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int)",
            "create trigger tr0 on t after insert as select 1",
            "create view vc as select a from t where a > 0 with check option");
        var error = simulation.AssertSqlError(sql, number);
        if (number == 208)
            AreEqual((byte)6, error.State);
    }

    [TestMethod]
    [Description("A database-qualified module name is Msg 166 at line 12 naming no procedure, and a four-part one Msg 117 naming none.")]
    public void QualifiedModuleNames_AreAttributedToNoModule()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int)");
        var error = simulation.AssertSqlError("create trigger simulated.dbo.tr on t after insert as select 1", 166);
        AreEqual(12, error.Errors[0].LineNumber);
        AreEqual("", error.Errors[0].Procedure);
        error = simulation.AssertSqlError("create view a.b.c.v as select 1 x", 117);
        AreEqual("", error.Errors[0].Procedure);
    }

    [TestMethod]
    [Description("sp_settriggerorder's refusals come from its own lines, attributed to it; a NULL name is Msg 15165 naming '(null)'.")]
    public void SetTriggerOrderRefusals_AreAttributedToTheProcedure()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int)",
            "create trigger ta on t after insert as select 1",
            "create trigger tb on t after insert as select 2",
            "exec sp_settriggerorder 'dbo.ta', 'First', 'INSERT'");
        var error = simulation.AssertSqlError("exec sp_settriggerorder 'dbo.tb', 'First', 'INSERT'", 15130);
        AreEqual("sp_settriggerorder", error.Errors[0].Procedure);
        AreEqual(163, error.Errors[0].LineNumber);
        simulation.AssertSqlError("exec sp_settriggerorder null, 'First', 'INSERT'", 15165, "Could not find object '(null)' or you do not have permission.");
        _ = simulation.AssertSqlError("exec sp_settriggerorder 'dbo.ta', 'First', 'INSERT', 'DATABASE'", 1094);
    }

    [TestMethod]
    [Description("A procedure calling itself by its schema-qualified name earns no Msg 2007 note of a missing object.")]
    public void SelfCallByQualifiedName_NotesNoMissingObject()
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        var messages = new List<int>();
        ((SimulatedDbConnection)connection).InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Number));
        _ = connection.CreateCommand("create procedure dbo.p @d int as if @d < 3 exec dbo.p 1").ExecuteNonQuery();
        IsEmpty(messages);
    }

    [TestMethod]
    [Description("A MERGE fires the triggers of each action its WHEN clauses name, one that reached no row over empty pseudo-tables, each reading the whole count (compared 2026-12-29 with SQL Server 2025).")]
    [DataRow("merge t using (values (1), (9)) s (k) on t.a = s.k when not matched by source then delete when matched then update set b = 5 when not matched then insert values (s.k, 0);", "ins 1/0/3,upd 1/1/3,del 0/1/3")]
    [DataRow("merge t using (values (1)) s (k) on t.a = s.k when matched then update set b = 5 when not matched then insert values (s.k, 0);", "ins 0/0/1,upd 1/1/1")]
    [DataRow("merge t using (values (1)) s (k) on t.a = s.k when matched and t.b > 90 then delete;", "del 0/0/0")]
    [DataRow("merge top (0) t using (values (1)) s (k) on t.a = s.k when matched then delete when not matched then insert values (s.k, 0);", "ins 0/0/0,del 0/0/0")]
    public void Merge_FiresEachNamedActionsTriggers(string merge, string expected)
    {
        foreach (var (timing, target) in new[] { ("after", "t"), ("instead of", "t"), ("instead of", "v") })
        {
            var simulation = new Simulation();
            simulation.ExecuteBatches(
                "create table t (a int primary key, b int); insert t values (1, 1), (2, 2); create table note (id int identity, n varchar(20))",
                "create view v as select a, b from t",
                $"create trigger ti on {target} {timing} insert as declare @r int; select @r = @@rowcount; insert note select concat('ins ', (select count(*) from inserted), '/', (select count(*) from deleted), '/', @r)",
                $"create trigger tu on {target} {timing} update as declare @r int; select @r = @@rowcount; insert note select concat('upd ', (select count(*) from inserted), '/', (select count(*) from deleted), '/', @r)",
                $"create trigger td on {target} {timing} delete as declare @r int; select @r = @@rowcount; insert note select concat('del ', (select count(*) from inserted), '/', (select count(*) from deleted), '/', @r)");
            _ = simulation.ExecuteNonQuery(target == "t" ? merge : merge.Replace("merge t ", "merge v t ", StringComparison.Ordinal).Replace("(0) t ", "(0) v t ", StringComparison.Ordinal));
            AreEqual(expected, simulation.ExecuteScalar("select string_agg(n, ',') within group (order by id) from note"), $"{timing} on {target}");
        }
    }

    [TestMethod]
    [Description("Msg 3616, for an error the body's own CATCH took, ends every caller's batch and its transaction, and a caller's TRY takes it (compared 2026-12-29 with SQL Server 2025).")]
    [DataRow("begin tran; insert t values (1); insert note values ('on')", "")]
    [DataRow("begin tran; exec ('insert t values (1); insert note values (''on'')'); insert note values ('on2')", "")]
    [DataRow("begin tran; exec p; insert note values ('on2')", "")]
    [DataRow("begin try insert t values (1); insert note values ('on') end try begin catch insert note values (concat('caught ', error_number())) end catch; insert note values ('on2')", "caught 3616,on2")]
    public void Msg3616_EndsTheCallersBatch(string script, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table note (n varchar(20))",
            "create trigger tr on t after insert as begin try select 1 / 0 end try begin catch declare @x int end catch",
            "create proc p as insert t values (1); insert note values ('on')");
        using var connection = simulation.CreateOpenConnection();
        if (expected.Length == 0)
        {
            var error = Assert.ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand(script).ExecuteNonQuery());
            AreEqual("3616", string.Join(',', error.Errors.Select(static entry => entry.Number)));
        }
        else
        {
            _ = connection.CreateCommand(script).ExecuteNonQuery();
        }
        AreEqual("0|" + expected, connection.CreateCommand("select concat(@@trancount, '|', (select string_agg(n, ',') from note))").ExecuteScalar());
    }

    [TestMethod]
    [Description("The statement that fired a trigger leaves @@ERROR as the body's last statement did (compared 2026-12-29 with SQL Server 2025).")]
    [DataRow("raiserror('z', 16, 1)", 50000)]
    [DataRow("if exists (select 1 from inserted) raiserror('z', 16, 1)", 50000)]
    [DataRow("raiserror('z', 5, 1) with seterror", 50000)]
    [DataRow("raiserror('z', 16, 1); declare @x int", 50000)]
    [DataRow("raiserror('z', 16, 1); lbl:", 50000)]
    [DataRow("raiserror('z', 16, 1); print 'more'", 0)]
    [DataRow("set xact_abort off; insert t values (1)", 2627)]
    [DataRow("exec ('raiserror(''z'', 16, 1)')", 50000)]
    [DataRow("return", 0)]
    public void AtAtErrorPastATrigger_IsTheBodysLast(string body, int expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int primary key); create table note (n int)", $"create trigger tr on t after insert as {body}");
        using var connection = simulation.CreateOpenConnection();
        try
        {
            _ = connection.CreateCommand("raiserror('before', 16, 1); insert t values (1); insert note values (@@error)").ExecuteNonQuery();
        }
        catch (SimulatedSqlException)
        {
        }
        AreEqual(expected, connection.CreateCommand("select n from note").ExecuteScalar());
    }

    [TestMethod]
    [Description("An error a trigger body throws again brings no Msg 3621 for the firing statement, where the error itself does (compared 2026-12-29 with SQL Server 2025).")]
    [DataRow("begin try select 1 / 0 end try begin catch throw end catch", "8134")]
    [DataRow("select 1 / 0", "8134,3621")]
    public void ErrorThrownAgainInABody_EndsNoStatement(string body, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int)", $"create trigger tr on t after insert as {body}");
        var error = simulation.AssertSqlError("insert t values (1)", 8134);
        AreEqual(expected, string.Join(',', error.Errors.Select(static entry => entry.Number)));
    }

    [TestMethod]
    [Description("An INSERT an INSTEAD OF trigger takes from a view draws each NEXT VALUE FOR of its VALUES once, and computes nothing where a branch skips it (compared 2026-12-29 with SQL Server 2025).")]
    [DataRow("insert v (id, n) values (1, next value for s)", "1:1")]
    [DataRow("insert v (id, n) values (1, next value for s), (2, next value for s)", "1:1,2:2")]
    [DataRow("insert v select 1, next value for s", "1:1")]
    [DataRow("if 1 = 0 insert v (id, n) values (1, 1 / 0); insert v (id, n) values (2, next value for s)", "2:1")]
    [DataRow("insert v (id, n) values (1, default), (2, 5)", "1:,2:5")]
    [DataRow("if 1 = 0 insert v (id, n) values (1, default); insert v values (3, default)", "3:")]
    public void InsteadOfInsertThroughAView_ComputesItsValuesOnce(string insert, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int primary key, n int); create sequence s as int start with 1",
            "create view v as select id, n from t",
            "create trigger tr on v instead of insert as insert t select id, n from inserted",
            insert);
        AreEqual(expected, simulation.ExecuteScalar("select string_agg(concat(id, ':', n), ',') within group (order by id) from t"));
    }
}
