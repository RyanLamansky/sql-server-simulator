using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// SqlClient's idle connection resiliency against the endpoint, which hands it
/// a session's states and takes them back from it as it logs in again, and the
/// pooled connection's reset that shares them (probed 2026-12-28 against SQL
/// Server 2025).
/// </summary>
[TestClass]
public sealed class SessionRecoveryTests
{
    public TestContext TestContext { get; set; } = null!;

    private async Task<object?> ScalarAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(this.TestContext.CancellationToken);
    }

    private async Task KillAsync(SqlConnection killer, SqlConnection victim)
    {
        _ = await this.ScalarAsync(killer, $"kill {await this.ScalarAsync(victim, "select @@spid")}");
        // SqlClient takes a connection used a moment ago for a live one.
        await Task.Delay(50, this.TestContext.CancellationToken);
    }

    private const string Settings = """
        select concat_ws('|', db_name(), @@language, @@datefirst, @@lock_timeout, @@textsize, @@options, date_format, transaction_isolation_level, deadlock_priority, row_count, convert(varchar(10), context_info(), 1))
        from sys.dm_exec_sessions where session_id = @@spid
        """;

    [TestMethod]
    [DataRow("")]
    [DataRow(";MultipleActiveResultSets=True")]
    public async Task KilledSession_ComesBackAsItWas(string extra)
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, this.TestContext.CancellationToken);
        await using (var untouched = await Wire.OpenAsync(listener, this.TestContext.CancellationToken, extra))
            AreEqual(0, await this.ScalarAsync(untouched, "select @@rowcount"));
        await using var killer = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        await using var victim = await Wire.OpenAsync(listener, this.TestContext.CancellationToken, extra);
        _ = await this.ScalarAsync(killer, "create database other; exec('use other; create table t (a int identity)')");
        _ = await this.ScalarAsync(victim, """
            use other; set language french; set dateformat ydm; set datefirst 3; set lock_timeout 1234; set deadlock_priority 5; set rowcount 7; set textsize 100; set identity_insert t on
            set transaction isolation level serializable; set xact_abort on; set ansi_nulls off; set arithabort on; set ansi_null_dflt_off on; set context_info 0x0102
            """);
        var before = await this.ScalarAsync(victim, Settings);
        StartsWith("other|Français|3|1234|100|", (string)before!);

        // Twice, the second on a session that was itself recovered.
        for (var i = 0; i < 2; i++)
        {
            await this.KillAsync(killer, victim);
            AreEqual(4083, (await ThrowsAsync<SqlException>(() => this.ScalarAsync(victim, "select @@rowcount"))).Number);
            await this.KillAsync(killer, victim);
            AreEqual(before, await this.ScalarAsync(victim, Settings));
            _ = await this.ScalarAsync(victim, $"insert t (a) values ({i + 5})");
        }
        AreEqual("5,6", await this.ScalarAsync(killer, "select string_agg(a, ',') from other.dbo.t"));
        AreEqual("other", victim.Database);
        AreEqual(System.Data.ConnectionState.Open, victim.State);
    }

    [TestMethod]
    [DataRow("begin tran")]
    [DataRow("create table #t (a int)")]
    [DataRow("exec sp_getapplock 'a', 'Exclusive', 'Session'")]
    public async Task KilledSession_HoldingWhatNoOtherCanBeGiven_IsLost_UntilItLetsGo(string hold)
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, this.TestContext.CancellationToken);
        await using var killer = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        await using var victim = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        _ = await this.ScalarAsync(victim, hold);
        _ = await this.ScalarAsync(victim, "if @@trancount > 0 rollback; drop table if exists #t; if applock_mode('public', 'a', 'Session') <> 'NoLock' exec sp_releaseapplock 'a', 'Session'");
        await this.KillAsync(killer, victim);
        AreEqual(1, await this.ScalarAsync(victim, "select 1"));

        _ = await this.ScalarAsync(victim, hold);
        await this.KillAsync(killer, victim);
        Contains("marked by the server as unrecoverable", (await ThrowsAsync<SqlException>(() => this.ScalarAsync(victim, "select 1"))).Message);
    }

    [TestMethod]
    public async Task KilledSession_WhoseDatabaseIsGone_IsLost()
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, this.TestContext.CancellationToken);
        await using var killer = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        await using var victim = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        _ = await this.ScalarAsync(killer, "create database other");
        _ = await this.ScalarAsync(victim, "use other");
        await this.KillAsync(killer, victim);
        _ = await this.ScalarAsync(killer, "drop database other");
        Contains("all attempts failed", (await ThrowsAsync<SqlException>(() => this.ScalarAsync(victim, "select 1"))).Message);
    }

    /// <summary>A pooled connection is given back its login's settings, and those are what a later recovery starts from.</summary>
    [TestMethod]
    public async Task ResetSession_IsRecoveredAsItsLoginLeftIt()
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, this.TestContext.CancellationToken);
        await using var killer = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        await using var pooled = new SqlConnection(Wire.PooledConnectionString(listener));
        await pooled.OpenAsync(this.TestContext.CancellationToken);
        var before = await this.ScalarAsync(pooled, Settings);
        _ = await this.ScalarAsync(pooled, "use master; set language french; set lock_timeout 5; set context_info 0x01; create table #t (a int)");
        await pooled.CloseAsync();
        await pooled.OpenAsync(this.TestContext.CancellationToken);
        AreEqual(before, await this.ScalarAsync(pooled, Settings));
        await this.KillAsync(killer, pooled);
        AreEqual(before, await this.ScalarAsync(pooled, Settings));
    }

    /// <summary>Real ends a session reset under another identity than its login's, which the pool's next user finds out.</summary>
    [TestMethod]
    [DataRow("execute as user = 'u'")]
    [DataRow("setuser 'u'")]
    [DataRow("exec sp_setapprole 'ar', 'S3cret!Password'")]
    public async Task ResetSession_StillImpersonating_IsEnded(string impersonate)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, this.TestContext.CancellationToken);
        _ = simulation.ExecuteNonQuery("create user u without login; create application role ar with password = 'S3cret!Password'");
        await using var pooled = new SqlConnection(Wire.PooledConnectionString(listener));
        await pooled.OpenAsync(this.TestContext.CancellationToken);
        _ = await this.ScalarAsync(pooled, impersonate);
        await pooled.CloseAsync();
        await pooled.OpenAsync(this.TestContext.CancellationToken);
        var ended = await ThrowsAsync<SqlException>(() => this.ScalarAsync(pooled, "select 1"));
        AreEqual((596, (byte)21), (ended.Errors[0].Number, ended.Errors[0].Class));
        await pooled.CloseAsync();
        await pooled.OpenAsync(this.TestContext.CancellationToken);
        AreEqual("dbo", await this.ScalarAsync(pooled, "select user_name()"));
        AreEqual(1, simulation.ExecuteScalar("create table #l (d datetime, p nvarchar(50), t nvarchar(max)); insert #l exec sp_readerrorlog 0, 1, 'Error: 18059'; select count(*) from #l"));
    }
}
