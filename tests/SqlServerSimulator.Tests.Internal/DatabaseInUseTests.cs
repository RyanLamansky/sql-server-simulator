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

    /// <summary>The termination clause is the whole list's, whichever of its options needs the others gone.</summary>
    [TestMethod]
    [DataRow("read_only, offline")]
    [DataRow("offline, read_only")]
    [DataRow("read_committed_snapshot on, single_user")]
    [DataRow("single_user, read_committed_snapshot on")]
    public void AListWithATerminationClause_EndsTheOthersOnce(string options)
    {
        var simulation = WithDatabase(waitMillis: 0);
        using var other = Open(simulation, "d");
        var spid = Run(other, "select @@spid");
        using var connection = Open(simulation, "master");
        AreEqual(5070, Throws<SimulatedSqlException>(() => Run(connection, $"alter database d set {options} with no_wait")).Number);
        _ = Run(connection, $"alter database d set {options} with rollback immediate", timeout: 10);
        AreEqual(0, Run(connection, $"select count(*) from sys.dm_exec_sessions where session_id = {spid}"));
    }

    /// <summary>Two sessions sitting in the database that each want it alone, and one that holds what a session in it waits for.</summary>
    [TestMethod]
    [DataRow("alter database d set read_committed_snapshot on", "alter database d set read_only", "1205|5069")]
    [DataRow("alter database d collate Latin1_General_BIN", "alter database d collate Latin1_General_BIN", "1205|5072")]
    public async Task TwoInTheDatabase_AreADeadlock_OfWhichOneGoesOn(string first, string second, string expected)
    {
        var simulation = WithDatabase(waitMillis: 20_000);
        using var one = Open(simulation, "d");
        using var two = Open(simulation, "d");
        // The one refused leaves, as its client would, for the other to go on.
        static SimulatedSqlException? Try(SimulatedDbConnection connection, string sql)
        {
            try
            {
                _ = Run(connection, sql, timeout: 60);
                return null;
            }
            catch (SimulatedSqlException error)
            {
                _ = Run(connection, "use master");
                return error;
            }
        }
        var errors = await Task.WhenAll(
            Task.Run(() => Try(one, first), this.TestContext.CancellationToken),
            Task.Run(() => Try(two, second), this.TestContext.CancellationToken));
        var refused = ContainsSingle(errors.Where(static error => error is not null))!;
        AreEqual(expected, string.Join('|', refused.Errors.Select(static entry => entry.Number)));
    }

    [TestMethod]
    public async Task ASessionWaitingForTheWaiter_IsADeadlock()
    {
        var simulation = WithDatabase(waitMillis: 20_000);
        using var member = Open(simulation, "d");
        using var connection = Open(simulation, "master");
        _ = Run(connection, "create table ##held (a int); exec sp_getapplock 'a', 'Exclusive', 'Session', 0, 'public'");
        var waiting = Task.Run(() => Run(member, "exec master.sys.sp_getapplock 'a', 'Exclusive', 'Session', -1, 'public'", timeout: 60), this.TestContext.CancellationToken);
        while (member.WaitingOnResource is null)
            await Task.Delay(5, this.TestContext.CancellationToken);
        AreEqual(1205, Throws<SimulatedSqlException>(() => Run(connection, "drop database d")).Number);
        _ = Run(connection, "exec sp_releaseapplock 'a', 'Session', 'public'");
        _ = await waiting;
    }

    /// <summary>The lock the waiter waits for has two holders, of which the alterer is one, whichever took it first.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ASessionWaitingForTheWaiterBesideAnother_IsADeadlock(bool altererFirst)
    {
        var simulation = WithDatabase(waitMillis: 20_000);
        using var member = Open(simulation, "d");
        using var connection = Open(simulation, "master");
        using var idle = Open(simulation, "master");
        foreach (var holder in altererFirst ? [connection, idle] : new[] { idle, connection })
            _ = Run(holder, "exec sp_getapplock 'a', 'Shared', 'Session', 0, 'public'");
        var waiting = Task.Run(() => Run(member, "exec master.sys.sp_getapplock 'a', 'Exclusive', 'Session', -1, 'public'", timeout: 60), this.TestContext.CancellationToken);
        while (member.WaitingOnResource is null)
            await Task.Delay(5, this.TestContext.CancellationToken);
        AreEqual("1205,5069", string.Join(',', Throws<SimulatedSqlException>(() => Run(connection, "alter database d set read_committed_snapshot on")).Errors.Select(static error => error.Number)));
        _ = Run(connection, "exec sp_releaseapplock 'a', 'Session', 'public'");
        _ = Run(idle, "exec sp_releaseapplock 'a', 'Session', 'public'");
        _ = await waiting;
    }

    /// <summary>A statement of a session elsewhere uses the database while it runs, a reader's until it is read or closed.</summary>
    [TestMethod]
    public void AStatementReadingFromElsewhere_IsInTheWay_WhileItRuns()
    {
        var simulation = WithDatabase(waitMillis: 100);
        using var other = Open(simulation, "master");
        using var connection = Open(simulation, "master");
        _ = Run(connection, "insert d.dbo.t select value from generate_series(1, 5000)");
        using var command = other.CreateCommand();
        command.CommandText = "select a, replicate('x', 4000) from d.dbo.t";
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            AreEqual(3702, Throws<SimulatedSqlException>(() => Run(connection, "drop database d")).Number);
        }
        _ = Run(connection, "drop database d");
    }

    /// <summary>What a four-part name was read through sleeps in its provider's pool, holding nothing.</summary>
    [TestMethod]
    public void ALinkedServersIdleSession_IsNotInTheWay()
    {
        var simulation = WithDatabase(waitMillis: 100);
        simulation.AddRemoteSimulation("self", simulation);
        using var connection = Open(simulation, "master");
        _ = Run(connection, "exec sp_addlinkedserver @server = 'self', @srvproduct = '', @provider = 'MSOLEDBSQL', @datasrc = 'localhost'");
        AreEqual(0, Run(connection, "select count(*) from self.d.dbo.t"));
        _ = Run(connection, "drop database d");
    }

    [TestMethod]
    public void ItsOwnCollation_AsksNothingOfAnyone()
    {
        var simulation = WithDatabase(waitMillis: 0);
        using var other = Open(simulation, "d");
        _ = Run(other, "create table c (a int, b as a + 1)");
        using var connection = Open(simulation, "master");
        _ = Run(connection, "alter database d collate SQL_Latin1_General_CP1_CI_AS");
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
