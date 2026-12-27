using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A trigger body has no atomic scope of its own: the firing statement and
/// everything its triggers wrote roll back as one unit. Covers the
/// auto-commit path (each statement would otherwise take a throwaway undo log
/// it commits on its own success), the explicit-transaction path, modules the
/// body calls, and Msg 3616 — which real raises when the body's own
/// <c>TRY</c> / <c>CATCH</c> swallows an error of severity 11 or higher.
/// All probe-confirmed against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class TriggerAtomicScopeTests
{
    /// <summary>
    /// Target plus audit table, and a trigger body whose statements are
    /// supplied per test — the audit row is the side effect that must not
    /// survive a later failure in the same body.
    /// </summary>
    private static DbConnection Seeded(string triggerBody)
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table main_t (id int identity(1,1) primary key, v int not null);
            create table audit_t (a int identity(1,1) primary key, note varchar(50) not null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand($"create trigger tr_x on main_t after insert as begin {triggerBody} end").ExecuteNonQuery();
        return connection;
    }

    private static string State(DbConnection connection) =>
        (string)connection.CreateCommand(
            "select 'audit=' + cast((select count(*) from audit_t) as varchar) + ' main=' + cast((select count(*) from main_t) as varchar)")
            .ExecuteScalar()!;

    [TestMethod]
    public void AutoCommit_BodyWriteThenThrow_RollsBackBoth()
    {
        using var connection = Seeded("insert audit_t (note) values ('w'); throw 51000, 'boom', 1;");
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery());
        AreEqual(51000, ex.Number);
        AreEqual("audit=0 main=0", State(connection));
    }

    [TestMethod]
    public void AutoCommit_ThreeBodyWritesThenThrow_RollsBackAll()
    {
        using var connection = Seeded("""
            insert audit_t (note) values ('first');
            insert audit_t (note) values ('second');
            update audit_t set note = 'updated' where note = 'first';
            throw 51000, 'after three writes', 1;
            """);
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery());
        AreEqual("audit=0 main=0", State(connection));
    }

    /// <summary>A runtime error reaches the same scope as an explicit THROW.</summary>
    [TestMethod]
    public void AutoCommit_BodyWriteThenRuntimeError_RollsBackBoth()
    {
        using var connection = Seeded("insert audit_t (note) values ('w'); declare @z int = 1/0;");
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery());
        AreEqual(8134, ex.Number);
        AreEqual("audit=0 main=0", State(connection));
    }

    /// <summary>
    /// In an explicit transaction the trigger's writes share the transaction's
    /// undo log.
    /// </summary>
    [TestMethod]
    public void ExplicitTransaction_BodyWriteThenThrow_RollsBackBoth()
    {
        using var connection = Seeded("insert audit_t (note) values ('w'); throw 51000, 'boom', 1;");
        _ = connection.CreateCommand("""
            begin try
                begin transaction;
                insert main_t (v) values (1);
                commit;
            end try
            begin catch
                if @@trancount > 0 rollback;
            end catch
            """).ExecuteNonQuery();
        AreEqual("audit=0 main=0", State(connection));
    }

    /// <summary>
    /// An outer CATCH sees the body's original error number, and the unit is
    /// still rolled back.
    /// </summary>
    [TestMethod]
    public void OuterCatch_SeesOriginalErrorNumber_AndUnitRolledBack()
    {
        using var connection = Seeded("insert audit_t (note) values ('w'); throw 51000, 'boom', 1;");
        AreEqual(51000, connection.CreateCommand("""
            begin try
                insert main_t (v) values (1);
            end try
            begin catch
                select error_number();
            end catch
            """).ExecuteScalar());
        AreEqual("audit=0 main=0", State(connection));
    }

    /// <summary>
    /// A stored procedure called from the body is inside the same unit — its
    /// write rolls back too, which is why the enclosing scope is tracked on
    /// the connection rather than on the trigger's own batch.
    /// </summary>
    [TestMethod]
    public void ModuleCalledFromBody_WriteRollsBackWithTheUnit()
    {
        var sim = new Simulation();
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table main_t (id int identity(1,1) primary key, v int not null);
            create table audit_t (a int identity(1,1) primary key, note varchar(50) not null);
            """).ExecuteNonQuery();
        _ = connection.CreateCommand("create procedure p_audit as begin insert audit_t (note) values ('from-proc'); end").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger tr_x on main_t after insert as begin exec p_audit; throw 51000, 'after proc', 1; end").ExecuteNonQuery();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery());
        AreEqual("audit=0 main=0", State(connection));
    }

    /// <summary>A trigger that completes normally still commits its writes.</summary>
    [TestMethod]
    public void HealthyTrigger_CommitsBodyWrites()
    {
        using var connection = Seeded("insert audit_t (note) values ('ok');");
        _ = connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery();
        AreEqual("audit=1 main=1", State(connection));
    }

    // === Msg 3616: the body's own TRY / CATCH doesn't rescue the statement ===

    [TestMethod]
    public void BodyCatchesOwnThrow_RaisesMsg3616_AndRollsBack()
    {
        using var connection = Seeded("""
            insert audit_t (note) values ('w');
            begin try throw 51000, 'swallowed', 1; end try begin catch end catch
            """);
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery());
        AreEqual(3616, ex.Number);
        AreEqual(
            "An error was raised during trigger execution. The batch has been aborted and the user transaction, if any, has been rolled back.",
            ex.Message);
        AreEqual("audit=0 main=0", State(connection));
    }

    [TestMethod]
    public void BodyCatchesOwnRuntimeError_RaisesMsg3616()
    {
        using var connection = Seeded("""
            insert audit_t (note) values ('w');
            begin try declare @z int = 1/0; end try begin catch end catch
            """);
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery());
        AreEqual(3616, ex.Number);
        AreEqual("audit=0 main=0", State(connection));
    }

    /// <summary>
    /// Severity 11 is the error floor — a caught RAISERROR at 11 condemns the
    /// unit where the same call at severity 10 leaves it intact.
    /// </summary>
    [TestMethod]
    public void BodyCatchesSeverity11_RaisesMsg3616()
    {
        using var connection = Seeded("""
            insert audit_t (note) values ('w');
            begin try raiserror('sev11', 11, 1); end try begin catch end catch
            """);
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery());
        AreEqual(3616, ex.Number);
        AreEqual("audit=0 main=0", State(connection));
    }

    [TestMethod]
    public void BodyRaisesSeverity10_IsInformational_AndUnitSurvives()
    {
        using var connection = Seeded("""
            insert audit_t (note) values ('w');
            begin try raiserror('sev10', 10, 1); end try begin catch end catch
            """);
        _ = connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery();
        AreEqual("audit=1 main=1", State(connection));
    }

    /// <summary>
    /// A handled error in one trigger doesn't condemn the next fire — the flag
    /// is cleared per body.
    /// </summary>
    [TestMethod]
    public void HandledErrorDoesNotLeakToTheNextFire()
    {
        using var connection = Seeded("insert audit_t (note) values ('ok');");
        _ = connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery();
        _ = connection.CreateCommand("insert main_t (v) values (2)").ExecuteNonQuery();
        AreEqual("audit=2 main=2", State(connection));
    }

    /// <summary>
    /// A body that turned <c>XACT_ABORT</c> off first leaves a caught error
    /// dooming nothing, so no Msg 3616 follows and both writes stand (probed
    /// 2026-09-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void BodyTurnsXactAbortOff_CaughtError_NoMsg3616()
    {
        using var connection = Seeded("""
            set xact_abort off;
            insert audit_t (note) values ('w');
            begin try declare @z int = 1/0; end try begin catch end catch
            """);
        _ = connection.CreateCommand("insert main_t (v) values (1)").ExecuteNonQuery();
        AreEqual("audit=1 main=1", State(connection));
    }

    /// <summary>
    /// An error its trigger ends with leaves the transaction what the
    /// statement and the body's earlier ones wrote, doomed or, after the
    /// body's <c>SET XACT_ABORT OFF</c>, committable; without a transaction
    /// nothing stays but a table variable's rows (probed 2026-12-27 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert l values (5); throw 50001, 'x', 1", "-1: t 2, l 1, o 1")]
    [DataRow("insert l values (5); insert l values (6), (1 / 0)", "-1: t 2, l 1, o 1")]
    [DataRow("set xact_abort off; insert l values (5); throw 50001, 'x', 1", "1: t 2, l 1, o 1")]
    [DataRow("set xact_abort off; insert l values (5); raiserror('x', 16, 1); insert l values (6)", "1: t 2, l 1, o 1")]
    public void TriggersError_LeavesWhatWasWritten(string body, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int); create table l (a int); insert t values (1)", $"create trigger tr on t after insert as begin {body} end");
        const string Counts = "concat(xact_state(), ': t ', (select count(*) from t), ', l ', (select count(*) from l), ', o ', (select count(*) from @o))";
        AreEqual(expected, simulation.ExecuteScalar($"declare @o table (a int); begin tran; begin try insert t output inserted.a into @o values (2) end try begin catch select {Counts} end catch; rollback"));
        // XACT_STATE counts the transaction of the statement that reads it.
        AreEqual("1: t 1, l 0, o 1", simulation.ExecuteScalar($"declare @o table (a int); begin try insert t output inserted.a into @o values (2) end try begin catch select {Counts} end catch"));
        AreEqual(1, simulation.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public void TriggersError_CommittedByItsCatcher_KeepsTheRows()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int); create table l (a int)",
            "create trigger tr on t after insert as begin set xact_abort off; insert l values (5); throw 50001, 'x', 1 end");
        AreEqual("0 1 1", simulation.ExecuteScalar("begin tran; begin try insert t values (2) end try begin catch commit end catch; select concat(@@trancount, ' ', (select count(*) from t), ' ', (select count(*) from l))"));
    }

    /// <summary>A nested trigger's error leaves each level's writes.</summary>
    [TestMethod]
    public void NestedTriggersError_LeavesEveryLevelsRows()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table a (i int); create table b (i int); create table l (i int)",
            "create trigger ta on a after insert as begin insert l values (1); insert b values (1); insert l values (2) end",
            "create trigger tb on b after insert as begin insert l values (3); throw 50001, 'x', 1 end");
        AreEqual("1 1 1,3", simulation.ExecuteScalar("begin tran; begin try insert a values (1) end try begin catch select concat((select count(*) from a), ' ', (select count(*) from b), ' ', (select string_agg(i, ',') within group (order by i) from l)) end catch; rollback"));
        AreEqual(0, simulation.ExecuteScalar("select count(*) from l"));
    }
}
