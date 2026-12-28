using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>KILL &lt;session id&gt;</c> against the simulation's own sessions, every
/// refusal and effect probed 2026-09-30 against SQL Server 2025 except where a
/// test says otherwise.
/// </summary>
[TestClass]
public sealed class KillTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("kill 0", 6101)]
    [DataRow("kill -1", 6101)]
    [DataRow("kill 32768", 6101)]
    [DataRow("kill 2147483647", 6101)]
    [DataRow("kill 9999", 6106)]
    [DataRow("kill 32767", 6106)]
    [DataRow("kill 7", 6107)]
    [DataRow("kill 9999 with commit", 6108)]
    [DataRow("kill 32768 with rollback", 6108)]
    [DataRow("kill 'D0F1B6C4-0000-0000-0000-000000000000'", 6110)]
    [DataRow("kill 'abc'", 8169)]
    [DataRow("kill 1.5", 1080)]
    [DataRow("kill 2147483648", 1080)]
    [DataRow("kill", 102)]
    [DataRow("kill @@spid", 102)]
    [DataRow("declare @s int = 9999; kill @s", 102)]
    [DataRow("kill 9999 statusonly", 102)]
    [DataRow("kill 9999 with statusonly, commit", 102)]
    [DataRow("kill 1e3", 102)]
    [DataRow("kill null", 156)]
    public void Refusal_CarriesRealsNumber(string statement, int number)
        => _ = new Simulation().AssertSqlError(statement, number);

    [TestMethod]
    public void OwnSession_Is6104_WithOrWithoutStatusOnly()
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        var spid = connection.CreateCommand("select @@spid").ExecuteScalar();
        foreach (var statement in new[] { $"kill {spid}", $"kill {spid} with statusonly" })
        {
            var error = Throws<SimulatedSqlException>(() => connection.CreateCommand(statement).ExecuteNonQuery());
            AreEqual(6104, error.Number);
        }
    }

    [TestMethod]
    public void OpenTransaction_Is6115_AheadOfTheTargetsOwnErrors()
    {
        var simulation = new Simulation();
        var error = simulation.AssertSqlError("begin tran; kill 9999", 6115);
        AreEqual("KILL command cannot be used inside user transactions.", error.Errors[0].Message);
        _ = simulation.AssertSqlError("begin tran; kill 32768", 6115);
        _ = simulation.AssertSqlError("begin tran; kill 'D0F1B6C4-0000-0000-0000-000000000000'", 6115);
        _ = simulation.AssertSqlError("begin tran; kill 'abc'", 8169);
        _ = simulation.AssertSqlError("begin tran; kill 9999 with commit", 6108);
    }

    [TestMethod]
    public void ErrorContinuesTheBatch_AndTryCatchSeesIt()
    {
        var simulation = new Simulation();
        AreEqual("6106|16|2", simulation.ExecuteScalar("""
            begin try kill 9999 end try
            begin catch select concat(error_number(), '|', error_severity(), '|', error_state()) end catch
            """));
        AreEqual(6106, simulation.AssertSqlError("exec('kill 9999'); select 'after'", 6106).Number);
    }

    [TestMethod]
    public void StatusOnly_OfALiveSession_Is6120()
    {
        var simulation = new Simulation();
        using var victim = simulation.CreateOpenConnection();
        var spid = victim.CreateCommand("select @@spid").ExecuteScalar();
        var error = simulation.AssertSqlError($"kill {spid} with statusonly", 6120);
        AreEqual($"Status report cannot be obtained. Rollback operation for Process ID {spid} is not in progress.", error.Errors[0].Message);
    }

    [TestMethod]
    public void IdleVictim_RollsBackAtOnce_LeavesTheSessionList_AndItsNextCommandFindsTheConnectionBroken()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int)");
        using var victim = simulation.CreateOpenConnection();
        var spid = victim.CreateCommand("select @@spid").ExecuteScalar();
        _ = victim.CreateCommand("begin tran; insert t values (1)").ExecuteNonQuery();

        _ = simulation.ExecuteNonQuery($"kill {spid}");

        // The killed session's locks are gone with its transaction, so this doesn't block.
        AreEqual(0, simulation.ExecuteScalar("select count(*) from t"));
        AreEqual(0, simulation.ExecuteScalar($"select count(*) from sys.dm_exec_sessions where session_id = {spid}"));
        var broken = Throws<SimulatedSqlException>(() => victim.CreateCommand("select 1").ExecuteScalar());
        AreEqual(0, broken.Number);
        AreEqual(20, broken.Class);
        Contains("recovery is not possible", broken.Message);
        _ = Throws<InvalidOperationException>(() => victim.CreateCommand("select 1").ExecuteScalar());
        AreEqual(6106, simulation.AssertSqlError($"kill {spid}", 6106).Number);
    }

    private static object?[] Row(System.Data.Common.DbConnection connection, string sql)
    {
        using var reader = connection.CreateCommand(sql).ExecuteReader();
        IsTrue(reader.Read());
        var values = new object[reader.FieldCount];
        _ = reader.GetValues(values);
        return values;
    }

    /// <summary>
    /// SqlClient logs in again for an idle session that holds nothing of its
    /// own, giving the new one the database, the language and the options of
    /// the old, but not its <c>SESSION_CONTEXT</c> (probed 2026-12-28 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void IdleVictim_HoldingNothing_IsRecovered()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create database other");
        using var victim = simulation.CreateOpenConnection();
        _ = victim.CreateCommand("""
            use other; set language french; set dateformat ydm; set datefirst 3; set lock_timeout 1234; set deadlock_priority 5; set rowcount 7; set textsize 100
            set transaction isolation level serializable; set xact_abort on; set ansi_nulls off; set arithabort on; set ansi_null_dflt_off on; set context_info 0x0102
            exec sp_set_session_context 'k', 1; create table #t (a int); drop table #t
            """).ExecuteNonQuery();
        const string Settings = """
            select db_name(), @@language, @@datefirst, @@lock_timeout, @@textsize, @@options, date_format, transaction_isolation_level, deadlock_priority, row_count, convert(varchar(10), context_info(), 1)
            from sys.dm_exec_sessions where session_id = @@spid
            """;
        var before = Row(victim, Settings);
        AreEqual("other", before[0]);
        var states = new List<System.Data.ConnectionState>();
        victim.StateChange += (_, change) => states.Add(change.CurrentState);

        _ = simulation.ExecuteNonQuery($"kill {victim.CreateCommand("select @@spid").ExecuteScalar()}");

        CollectionAssert.AreEqual(before, Row(victim, Settings));
        AreEqual(DBNull.Value, victim.CreateCommand("select session_context(N'k')").ExecuteScalar());
        IsEmpty(states);
        AreEqual(System.Data.ConnectionState.Open, victim.State);
    }

    [TestMethod]
    [DataRow("begin tran")]
    [DataRow("create table #t (a int)")]
    [DataRow("create table ##killed (a int)")]
    [DataRow("exec('create procedure #p as select 1')")]
    [DataRow("dbcc traceon(3604); dbcc traceoff(3604)")]
    [DataRow("declare c cursor global for select 1")]
    [DataRow("declare @h int; exec sp_xml_preparedocument @h output, '<a/>'; exec sp_xml_removedocument @h")]
    [DataRow("exec sp_getapplock 'a', 'Exclusive', 'Session'")]
    [DataRow("create user u without login; execute as user = 'u'")]
    public void IdleVictim_HoldingWhatNoOtherSessionCanBeGiven_IsNot(string hold)
    {
        var simulation = new Simulation();
        using var victim = simulation.CreateOpenConnection();
        var spid = victim.CreateCommand("select @@spid").ExecuteScalar();
        _ = victim.CreateCommand(hold).ExecuteNonQuery();
        _ = simulation.ExecuteNonQuery($"kill {spid}");
        Contains("marked by the server as unrecoverable", Throws<SimulatedSqlException>(() => victim.CreateCommand("select 1").ExecuteScalar()).Message);
        AreEqual(System.Data.ConnectionState.Closed, victim.State);
    }

    [TestMethod]
    public void IdleVictim_WhoseLoginIsRefused_IsClosed()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create database other");
        using var victim = simulation.CreateOpenConnection();
        _ = victim.CreateCommand("use other").ExecuteNonQuery();
        _ = simulation.ExecuteNonQuery($"kill {victim.CreateCommand("select @@spid").ExecuteScalar()}; drop database other");
        var broken = Throws<SimulatedSqlException>(() => victim.CreateCommand("select 1").ExecuteScalar());
        AreEqual((0, (byte)20), (broken.Number, broken.Class));
        Contains("all attempts failed", broken.Message);
        AreEqual(System.Data.ConnectionState.Closed, victim.State);
        victim.Open();
        AreEqual(1, victim.CreateCommand("select 1").ExecuteScalar());
    }

    [TestMethod]
    public void IdleVictim_IsRecoveredByATransactionAndADatabaseChange_AsByACommand()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create database other");
        using var victim = simulation.CreateOpenConnection();
        _ = simulation.ExecuteNonQuery($"kill {victim.CreateCommand("select @@spid").ExecuteScalar()}");
        using (var transaction = victim.BeginTransaction())
            transaction.Commit();
        _ = simulation.ExecuteNonQuery($"kill {victim.CreateCommand("select @@spid").ExecuteScalar()}");
        victim.ChangeDatabase("other");
        AreEqual("other", victim.CreateCommand("select db_name()").ExecuteScalar());
    }

    /// <summary>A recovery opens the database the session was in alone, whatever has become of the one it logged in to (probed 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("home", "", true)]
    [DataRow("home", "Initial Catalog=home;", true)]
    [DataRow("other", "", false)]
    public void IdleVictim_IsRecoveredWhereItWas(string offline, string catalog, bool recovered)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create database home; create database other",
            "create login l with password = 'S3cret!Pass', default_database = home",
            "use home; create user l for login l",
            "use other; create user l for login l");
        using var victim = simulation.CreateDbConnection();
        victim.ConnectionString = $"User ID=l;Password=S3cret!Pass;{catalog}";
        victim.Open();
        var killed = victim.CreateCommand("use other; select @@spid").ExecuteScalar();
        _ = simulation.ExecuteNonQuery($"alter database {offline} set offline with rollback immediate");
        _ = simulation.ExecuteNonQuery($"if exists (select * from sys.dm_exec_sessions where session_id = {killed}) kill {killed}");
        if (recovered)
            AreEqual("other", victim.CreateCommand("select db_name()").ExecuteScalar());
        else
            _ = Throws<SimulatedSqlException>(() => victim.CreateCommand("select db_name()").ExecuteScalar());
        AreEqual(recovered ? System.Data.ConnectionState.Open : System.Data.ConnectionState.Closed, victim.State);
    }

    /// <summary>SqlClient recovers no connection with a reader left open on it, read out or not.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void IdleVictim_WithAnOpenReader_IsNotRecovered(bool readOut)
    {
        var simulation = new Simulation();
        using var victim = simulation.CreateOpenConnection();
        var spid = victim.CreateCommand("select @@spid").ExecuteScalar();
        using var reader = victim.CreateCommand("select 1 union all select 2").ExecuteReader();
        IsTrue(reader.Read());
        while (readOut && reader.Read())
        {
        }
        _ = simulation.ExecuteNonQuery($"kill {spid}");
        Contains("marked by the client driver as unrecoverable", Throws<SimulatedSqlException>(() => victim.CreateCommand("select 1").ExecuteScalar()).Message);
        AreEqual(System.Data.ConnectionState.Closed, victim.State);
    }

    /// <summary>Nor one whose statement was still sending a reader its rows.</summary>
    [TestMethod]
    public void SuspendedVictim_IsNotRecovered()
    {
        var simulation = new Simulation();
        using var victim = simulation.CreateOpenConnection();
        var spid = victim.CreateCommand("select @@spid").ExecuteScalar();
        using var reader = victim.CreateCommand("select value, replicate('x', 4000) from generate_series(1, 20000)").ExecuteReader();
        IsTrue(reader.Read());
        _ = simulation.ExecuteNonQuery($"kill {spid}");
        AreEqual(20, Throws<SimulatedSqlException>(() => victim.CreateCommand("select 1").ExecuteScalar()).Class);
        AreEqual(System.Data.ConnectionState.Closed, victim.State);
    }

    /// <summary>A transaction begun and a change of database are requests of their own, after which a batch has its row counts.</summary>
    [TestMethod]
    public void IdleVictim_RecoveredByATransactionOrADatabaseChange_HasRowCounts()
    {
        var simulation = new Simulation();
        using var victim = simulation.CreateOpenConnection();
        _ = simulation.ExecuteNonQuery($"kill {victim.CreateCommand("select @@spid").ExecuteScalar()}");
        using (var transaction = victim.BeginTransaction())
        {
            var command = victim.CreateCommand("select @@rowcount");
            command.Transaction = transaction;
            AreEqual(0, command.ExecuteScalar());
        }
        _ = simulation.ExecuteNonQuery($"kill {victim.CreateCommand("select @@spid").ExecuteScalar()}");
        victim.ChangeDatabase("master");
        AreEqual(0, victim.CreateCommand("select @@rowcount").ExecuteScalar());
    }

    /// <summary>Nothing in a recovered session's first batch reads a row count, its own statements' included (probed 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select @@rowcount", true)]
    [DataRow("select 1; select rowcount_big()", true)]
    [DataRow("exec('declare @n int = @@rowcount')", true)]
    [DataRow("if @@rowcount = 0 print 'x'", true)]
    [DataRow("begin try declare @n int = @@rowcount end try begin catch if error_number() <> 4083 throw end catch", false)]
    [DataRow("print 'x'", false)]
    public void IdleVictim_Recovered_HasNoRowCountInItsFirstBatch(string first, bool refused)
    {
        var simulation = new Simulation();
        using var victim = simulation.CreateOpenConnection();
        _ = simulation.ExecuteNonQuery($"kill {victim.CreateCommand("select @@spid").ExecuteScalar()}");
        if (refused)
            AreEqual(4083, Throws<SimulatedSqlException>(() => victim.CreateCommand(first).ExecuteNonQuery()).Number);
        else
            _ = victim.CreateCommand(first).ExecuteNonQuery();
        AreEqual(2, victim.CreateCommand("declare @a int; select @a = v from (values (1), (2)) x(v); select @@rowcount").ExecuteScalar());
    }

    [TestMethod]
    public void IdleVictim_OfAConnectionThatRetriesNone_IsNotRecovered()
    {
        var simulation = new Simulation();
        using var victim = simulation.CreateDbConnection();
        victim.ConnectionString = "ConnectRetryCount=0";
        victim.Open();
        _ = simulation.ExecuteNonQuery($"kill {victim.CreateCommand("select @@spid").ExecuteScalar()}");
        AreEqual(20, Throws<SimulatedSqlException>(() => victim.CreateCommand("select 1").ExecuteScalar()).Class);
    }

    [TestMethod]
    public void RunningVictim_AnswersMsg596_AndItsTransactionRollsBack()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int)");
        using var victim = simulation.CreateOpenConnection();
        var spid = victim.CreateCommand("select @@spid").ExecuteScalar();
        var running = Task.Run(() => victim.CreateCommand("begin tran; insert t values (1); waitfor delay '00:00:30'").ExecuteNonQuery(), TestContext.CancellationToken);

        IsTrue(SpinWait.SpinUntil(() => (int)simulation.ExecuteScalar($"select count(*) from sys.dm_exec_requests where session_id = {spid}")! == 1, TimeSpan.FromSeconds(10)));
        _ = simulation.ExecuteNonQuery($"kill {spid}");

        var error = Throws<SimulatedSqlException>(() => running.GetAwaiter().GetResult());
        AreEqual(596, error.Number);
        AreEqual(21, error.Class);
        AreEqual(2, error.Errors.Count);
        AreEqual(0, error.Errors[1].Number);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from t"));
        AreEqual(0, simulation.ExecuteScalar($"select count(*) from sys.dm_exec_sessions where session_id = {spid}"));
    }

    [TestMethod]
    public void RunningVictim_InTryCatch_IsNotCaught()
    {
        var simulation = new Simulation();
        using var victim = simulation.CreateOpenConnection();
        var spid = victim.CreateCommand("select @@spid").ExecuteScalar();
        var running = Task.Run(() => victim.CreateCommand("begin try waitfor delay '00:00:30' end try begin catch select 'caught' end catch").ExecuteScalar(), TestContext.CancellationToken);

        IsTrue(SpinWait.SpinUntil(() => (int)simulation.ExecuteScalar($"select count(*) from sys.dm_exec_requests where session_id = {spid}")! == 1, TimeSpan.FromSeconds(10)));
        _ = simulation.ExecuteNonQuery($"kill {spid}");

        AreEqual(596, Throws<SimulatedSqlException>(() => running.GetAwaiter().GetResult()).Number);
    }

    /// <summary>
    /// A login without ALTER ANY CONNECTION meets Msg 6102 for a session that
    /// exists — an id nothing holds still answers Msg 6106 first — and one
    /// holding it kills the session, sysadmin's included (probed 2026-09-30).
    /// </summary>
    [TestMethod]
    public void Permission_AlterAnyConnection_GatesTheKill()
    {
        var simulation = new Simulation();
        using var victim = simulation.CreateOpenConnection();
        var spid = victim.CreateCommand("select @@spid").ExecuteScalar();
        _ = simulation.ExecuteNonQuery("create login zk with password = 'S3cret!Pass', check_policy = off");

        using var killer = simulation.CreateDbConnection();
        killer.ConnectionString = "User ID=zk;Password=S3cret!Pass;Initial Catalog=master";
        killer.Open();
        AreEqual(6102, Throws<SimulatedSqlException>(() => killer.CreateCommand($"kill {spid}").ExecuteNonQuery()).Number);
        AreEqual(6102, Throws<SimulatedSqlException>(() => killer.CreateCommand($"kill {spid} with statusonly").ExecuteNonQuery()).Number);
        AreEqual(6106, Throws<SimulatedSqlException>(() => killer.CreateCommand("kill 9999").ExecuteNonQuery()).Number);

        _ = simulation.ExecuteNonQuery("use master; grant alter any connection to zk");
        _ = killer.CreateCommand($"kill {spid}").ExecuteNonQuery();
        AreEqual(0, simulation.ExecuteScalar($"select count(*) from sys.dm_exec_sessions where session_id = {spid}"));
    }
}
