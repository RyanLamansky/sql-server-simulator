namespace SqlServerSimulator;

/// <summary>
/// Every schema-object <c>DROP</c> naming an object of another kind is
/// Msg 3705 naming both kinds, <c>IF EXISTS</c> or not. Probed 2026-09-26
/// against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class DropCrossKindTests
{
    private static readonly Simulation Objects = Build();

    private static Simulation Build()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (a int)",
            "create view v as select a from t",
            "create procedure p as select 1",
            "create function f() returns int as begin return 1 end",
            "create sequence s",
            "create trigger tr on t after insert as select 1");
        return sim;
    }

    [TestMethod]
    [DataRow("drop view t", "Cannot use DROP VIEW with 't' because 't' is a table. Use DROP TABLE.")]
    [DataRow("drop view if exists p", "Cannot use DROP VIEW with 'p' because 'p' is a procedure. Use DROP PROCEDURE.")]
    [DataRow("drop procedure v", "Cannot use DROP PROCEDURE with 'v' because 'v' is a view. Use DROP VIEW.")]
    [DataRow("drop function t", "Cannot use DROP FUNCTION with 't' because 't' is a table. Use DROP TABLE.")]
    [DataRow("drop sequence if exists v", "Cannot use DROP SEQUENCE with 'v' because 'v' is a view. Use DROP VIEW.")]
    [DataRow("drop trigger p", "Cannot use DROP TRIGGER with 'p' because 'p' is a procedure. Use DROP PROCEDURE.")]
    [DataRow("drop view tr", "Cannot use DROP VIEW with 'tr' because 'tr' is a trigger. Use DROP TRIGGER.")]
    [DataRow("drop procedure f", "Cannot use DROP PROCEDURE with 'f' because 'f' is a function. Use DROP FUNCTION.")]
    [DataRow("drop view s", "Cannot use DROP VIEW with 's' because 's' is a sequence. Use DROP SEQUENCE.")]
    public void ADropOfTheWrongKind_IsMsg3705(string statement, string message)
        => Objects.AssertSqlError(statement, 3705, message);

    /// <summary>
    /// A name of another kind, or one something is bound to, is passed over
    /// too; a DROP TYPE or SCHEMA takes one name (probed 2026-12-28 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("drop view t, v", 3705, "v", 0)]
    [DataRow("drop view if exists t, v", 3705, "v", 0)]
    [DataRow("drop table v, t", 3705, "t", 0)]
    [DataRow("drop default bound, free", 3716, "free", 0)]
    [DataRow("drop type ty, ty2", 102, "t", 1)]
    [DataRow("drop schema a, b", 102, "t", 1)]
    public void ADropListPastANameItRefuses(string statement, int number, string name, int left)
    {
        var sim = Build();
        sim.ExecuteBatches("create default bound as 1", "create default free as 1", "exec sp_bindefault 'bound', 't.a'", "create type ty from int");
        _ = sim.AssertSqlError(statement, number);
        Assert.AreEqual(left, sim.ExecuteScalar($"select count(*) from sys.objects where name = '{name}'"));
    }

    /// <summary>
    /// In a transaction one of another kind, or with something bound to it,
    /// ends the batch and the transaction, where a missing one doesn't (probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("drop view t, v", 3705, 0)]
    [DataRow("drop view nope, t, v", 3701, 0)]
    [DataRow("drop procedure t", 3705, 0)]
    [DataRow("drop default bound, free", 3716, 0)]
    [DataRow("drop view nope", 3701, 1)]
    public void ARefusedDrop_InATransaction(string statement, int number, int left)
    {
        var sim = Build();
        sim.ExecuteBatches("create default bound as 1", "create default free as 1", "exec sp_bindefault 'bound', 't.a'");
        using var session = sim.CreateOpenConnection();
        using var command = session.CreateCommand($"begin tran; {statement}");
        Assert.AreEqual(number, Assert.ThrowsExactly<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        command.CommandText = "select concat(@@trancount, '|', object_id('v') / object_id('v'), '|', object_id('free') / object_id('free'))";
        Assert.AreEqual($"{left}|1|1", command.ExecuteScalar());
    }

    /// <summary>
    /// A DROP TABLE refused for what the table is or what refers to it leaves
    /// a transaction whose TRY catches it committable, where a missing type
    /// dooms it (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("drop table parent", "3726|1")]
    [DataRow("drop table bound", "3729|1")]
    [DataRow("drop table v", "3705|1")]
    [DataRow("drop table nope", "3701|1")]
    [DataRow("drop type nope", "218|-1")]
    public void ARefusedDrop_CaughtInATransaction(string statement, string expected)
    {
        var sim = Build();
        sim.ExecuteBatches("create table parent (k int primary key); create table child (k int references parent (k)); create table bound (k int)", "create view sb with schemabinding as select k from dbo.bound");
        Assert.AreEqual(expected, sim.ExecuteScalar($"begin tran; begin try {statement} end try begin catch select concat(error_number(), '|', xact_state()) end catch; if @@trancount > 0 rollback"));
    }

    /// <summary>
    /// A list goes on past a name it can't drop, but inside a TRY the first
    /// ends it, whose CATCH takes over from the statement (probed 2026-12-28
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("drop table nope, t", 0)]
    [DataRow("begin try drop table nope, t end try begin catch end catch", 1)]
    [DataRow("begin try exec('drop table nope, t') end try begin catch end catch", 1)]
    [DataRow("begin try drop table t, nope end try begin catch end catch", 0)]
    [DataRow("drop view nope, v", 0, "v")]
    [DataRow("begin try drop view nope, v end try begin catch end catch", 1, "v")]
    [DataRow("begin try drop procedure nope, p end try begin catch end catch", 1, "p")]
    [DataRow("begin try drop function nope, f end try begin catch end catch", 1, "f")]
    [DataRow("begin try drop trigger nope, tr end try begin catch end catch", 1, "tr")]
    public void ADropListPastAMissingName(string statement, int left, string name = "t")
    {
        var sim = Build();
        if (statement.StartsWith("drop", StringComparison.Ordinal))
            _ = sim.AssertSqlError(statement, 3701);
        else
            _ = sim.ExecuteNonQuery(statement);
        Assert.AreEqual(left, sim.ExecuteScalar($"select count(*) from sys.objects where name = '{name}'"));
    }
}
