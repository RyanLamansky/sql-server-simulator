using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a statement needing a database to itself does about the other sessions
/// using it (probed 2026-12-28 against SQL Server 2025, where each of the first
/// kind gives up after twenty seconds).
/// </summary>
[TestClass]
public sealed class DatabaseInUseTests
{
    public TestContext TestContext { get; set; } = null!;

    private static object? Run(SimulatedDbConnection connection, string sql, int timeout = 30)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = timeout;
        return command.ExecuteScalar();
    }

    private static SimulatedDbConnection Open(Simulation simulation, string database)
    {
        var connection = simulation.CreateDbConnection();
        connection.Open();
        _ = Run(connection, $"use {database}");
        return connection;
    }

    private static Simulation WithDatabase(int waitMillis)
    {
        var simulation = new Simulation { ExclusiveAccessWaitMillis = waitMillis, RollbackSettleMillis = 0 };
        using var connection = Open(simulation, "master");
        _ = Run(connection, "create database d");
        _ = Run(connection, "create table d.dbo.t (a int)");
        return simulation;
    }

    private const string Failed = "ALTER DATABASE failed. The default collation of database 'd' cannot be set to Latin1_General_BIN.";

    [TestMethod]
    [DataRow("drop database d", "3702.4 Cannot drop database \"d\" because it is currently in use.")]
    [DataRow("drop database if exists nothing, d", "3702.4 Cannot drop database \"d\" because it is currently in use.")]
    [DataRow("alter database d modify name = e", "5030.2 The database d could not be exclusively locked to perform the operation.")]
    [DataRow("exec sp_renamedb 'd', 'e'", "5030.2 The database d could not be exclusively locked to perform the operation.")]
    [DataRow("alter database d collate Latin1_General_BIN", "5030.5 The database d could not be exclusively locked to perform the operation.|5072.1 " + Failed)]
    [DataRow("exec sp_detach_db 'd'", "3703.2 Cannot detach the database 'd' because it is currently in use.")]
    public void UsedByAnother_IsRefused_OnceTheWaitIsOver(string sql, string expected)
    {
        var simulation = WithDatabase(waitMillis: 100);
        using var other = Open(simulation, "d");
        using var connection = Open(simulation, "master");
        var error = Throws<SimulatedSqlException>(() => Run(connection, "set lock_timeout 0; " + sql));
        AreEqual(expected, string.Join('|', error.Errors.Select(static entry => $"{entry.Number}.{entry.State} {entry.Message}")));
        AreEqual("d", Run(other, "select name from sys.databases where database_id = db_id()"));
    }

    /// <summary>A session in <c>master</c> uses a database its transaction touched, and not one its earlier statement did.</summary>
    [TestMethod]
    public void UsedByATransaction_IsRefused_AndAUseThatEndedIsNone()
    {
        var simulation = WithDatabase(waitMillis: 100);
        using var other = Open(simulation, "master");
        using var connection = Open(simulation, "master");
        _ = Run(other, "begin tran; insert d.dbo.t values (1)");
        AreEqual(3702, Throws<SimulatedSqlException>(() => Run(connection, "drop database d")).Number);
        _ = Run(other, "commit; insert d.dbo.t values (2)");
        _ = Run(connection, "drop database d");
        AreEqual(0, Run(connection, "select count(*) from sys.databases where name = 'd'"));
    }

    [TestMethod]
    [DataRow("drop database d")]
    [DataRow("alter database d modify name = e")]
    [DataRow("alter database d collate Latin1_General_BIN")]
    [DataRow("exec sp_detach_db 'd'")]
    [DataRow("alter database d set read_only")]
    [DataRow("alter database d set read_committed_snapshot on")]
    [DataRow("alter database d set new_broker")]
    public async Task UsedByAnother_GoesAhead_AsItLeaves(string sql)
    {
        var simulation = WithDatabase(waitMillis: 20_000);
        using var other = Open(simulation, "d");
        using var connection = Open(simulation, "master");
        var waiting = Task.Run(() => Run(connection, sql), this.TestContext.CancellationToken);
        await Task.Delay(100, this.TestContext.CancellationToken);
        IsFalse(waiting.IsCompleted);
        _ = Run(other, "use master");
        _ = await waiting;
    }

    /// <summary>These options restart the database, so they wait for as long as it takes.</summary>
    [TestMethod]
    [DataRow("read_only")]
    [DataRow("read_committed_snapshot on")]
    [DataRow("recursive_triggers on, read_committed_snapshot on")]
    [DataRow("enable_broker")]
    [DataRow("disable_broker")]
    [DataRow("new_broker")]
    [DataRow("error_broker_conversations")]
    [DataRow("accelerated_database_recovery = off")]
    [DataRow("date_correlation_optimization on")]
    public void AnOptionRestartingTheDatabase_WaitsForTheOthers(string option)
    {
        var simulation = WithDatabase(waitMillis: 0);
        using var other = Open(simulation, "d");
        _ = Run(other, "create table #t (a int)");
        using var connection = Open(simulation, "master");
        AreEqual(-2, Throws<SimulatedSqlException>(() => Run(connection, $"alter database d set {option}", timeout: 1)).Number);
        AreEqual(5070, Throws<SimulatedSqlException>(() => Run(connection, $"alter database d set {option} with no_wait")).Number);
        AreEqual(0, Run(connection, "select iif(is_read_only = 1 or is_read_committed_snapshot_on = 1 or is_recursive_triggers_on = 1, 1, 0) from sys.databases where name = 'd'"));
        _ = Run(connection, $"alter database d set {option} with rollback immediate");
        _ = Throws<SimulatedSqlException>(() => Run(other, "select 1"));
    }

    [TestMethod]
    [DataRow("read_write")]
    [DataRow("read_committed_snapshot off")]
    [DataRow("allow_snapshot_isolation on")]
    [DataRow("recursive_triggers on")]
    [DataRow("recovery simple")]
    [DataRow("compatibility_level = 160")]
    [DataRow("trustworthy on")]
    [DataRow("page_verify none")]
    public void AnyOtherOption_AppliesBesideASession(string option)
    {
        var simulation = WithDatabase(waitMillis: 0);
        using var other = Open(simulation, "d");
        using var connection = Open(simulation, "master");
        _ = Run(connection, $"alter database d set {option}", timeout: 5);
        AreEqual(1, Run(other, "select 1"));
    }

    /// <summary>The session making the change may sit in the database itself.</summary>
    [TestMethod]
    public void TheSessionItself_IsNotInItsOwnWay()
    {
        var simulation = WithDatabase(waitMillis: 0);
        using var connection = Open(simulation, "d");
        _ = Run(connection, "alter database current set read_committed_snapshot on, disable_broker; alter database current set read_only", timeout: 5);
        AreEqual(1, Run(connection, "select cast(is_read_only as int) from sys.databases where name = 'd'"));
    }
}
