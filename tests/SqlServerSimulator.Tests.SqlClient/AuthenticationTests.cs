using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Credential enforcement at the wire endpoint: an empty
/// <c>CREATE LOGIN</c> registry accepts any credentials (the
/// zero-configuration default every other test in this project relies on);
/// once a login exists, the LOGIN7 username/password must match or the
/// connection fails with the probe-confirmed Msg 18456 severity 14 state 1
/// shape and closes.
/// </summary>
[TestClass]
public sealed class AuthenticationTests
{
    public TestContext TestContext { get; set; } = null!;

    private static string CredentialConnectionString(SimulatedNetworkListener listener, string user, string password) =>
        $"Server=127.0.0.1,{listener.Port};User ID={user};Password='{password.Replace("'", "''", StringComparison.Ordinal)}';TrustServerCertificate=True;Pooling=False;Connect Timeout=15";

    private static async Task<SqlException> AssertLoginFails(SimulatedNetworkListener listener, string user, string password, CancellationToken cancellationToken)
    {
        var ex = await Assert.ThrowsAsync<SqlException>(async () =>
        {
            await using var connection = new SqlConnection(CredentialConnectionString(listener, user, password));
            await connection.OpenAsync(cancellationToken);
        });

        AreEqual(18456, ex.Number);
        AreEqual(14, ex.Class);
        AreEqual(1, ex.State);
        AreEqual($"Login failed for user '{user}'.", ex.Message);
        return ex;
    }

    private static async Task AssertLoginSucceeds(SimulatedNetworkListener listener, string user, string password, CancellationToken cancellationToken)
    {
        // These tests assert credential acceptance, not database authorization,
        // so they target master — where guest is accessible — and an
        // authenticated login with no FOR LOGIN user still opens (as guest). A
        // user database would refuse the unmapped login (Msg 4060).
        await using var connection = new SqlConnection(CredentialConnectionString(listener, user, password) + ";Database=master");
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("select 1", connection);
        AreEqual(1, await command.ExecuteScalarAsync(cancellationToken));
    }

    /// <summary>SqlClient's <c>ChangePassword</c>, which sends the new password along with the login it is for.</summary>
    [TestMethod]
    [DataRow("create login changer with password = 'Zc0v!Passw0rd'")]
    [DataRow("create login changer with password = 'Zc0v!Passw0rd' must_change, check_expiration = on")]
    public async Task ChangePassword_ReplacesTheLoginsOwn(string create)
    {
        const string Old = "Zc0v!Passw0rd", New = "An0ther!Passw0rd";
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, create);
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        var connectionString = CredentialConnectionString(listener, "changer", Old) + ";Database=master";

        AreEqual(18456, Throws<SqlException>(() => SqlConnection.ChangePassword(connectionString.Replace(Old, "wrong", StringComparison.Ordinal), New)).Number);
        AreEqual(18464, Throws<SqlException>(() => SqlConnection.ChangePassword(connectionString, "Sh0rt!")).Number);
        AreEqual(18466, Throws<SqlException>(() => SqlConnection.ChangePassword(connectionString, "simplepassword")).Number);
        if (create.Contains("must_change", StringComparison.Ordinal))
        {
            await using var refused = new SqlConnection(connectionString);
            AreEqual(18488, (await ThrowsAsync<SqlException>(() => refused.OpenAsync(TestContext.CancellationToken))).Number);
        }

        // One it has already is no change, and one whose login then fails
        // changes nothing (probed 2026-12-28 against SQL Server 2025).
        AreEqual(18463, Throws<SqlException>(() => SqlConnection.ChangePassword(connectionString, Old)).Number);
        AreEqual(4060, Throws<SqlException>(() => SqlConnection.ChangePassword($"{connectionString.Replace("Database=master", "Database=nosuch", StringComparison.Ordinal)};ConnectRetryCount=0", New)).Number);

        SqlConnection.ChangePassword(connectionString, New);
        await AssertLoginSucceeds(listener, "changer", New, TestContext.CancellationToken);
        _ = await AssertLoginFails(listener, "changer", Old, TestContext.CancellationToken);
    }

    /// <summary>A login that names no database opens its own default one, <c>master</c> where it was given none, or is refused (probed 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    public async Task NamingNoDatabase_OpensTheLoginsDefault()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create database d; create login l with password = 'Zc0v!Passw0rd'; create login m with password = 'Zc0v!Passw0rd', default_database = d; exec('use d; create user m for login m')");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        async Task<string> OpenedAsync(string login)
        {
            await using var connection = new SqlConnection(CredentialConnectionString(listener, login, "Zc0v!Passw0rd") + ";ConnectRetryCount=0");
            await connection.OpenAsync(TestContext.CancellationToken);
            await using var command = new SqlCommand("select concat(db_name(), '|', user_name(), '|', original_db_name())", connection);
            return $"{await command.ExecuteScalarAsync(TestContext.CancellationToken)}|{connection.Database}";
        }

        AreEqual("master|guest||master", await OpenedAsync("l"));
        AreEqual("d|m||d", await OpenedAsync("m"));
        Wire.ExecInProc(simulation, "alter login l with default_database = d");
        var refused = await ThrowsAsync<SqlException>(() => OpenedAsync("l"));
        AreEqual("4064,18456", string.Join(',', refused.Errors.Cast<SqlError>().Select(static error => error.Number)));
    }

    [TestMethod]
    public async Task EmptyRegistry_AcceptsAnyCredentials()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await AssertLoginSucceeds(listener, "whoever", "whatever", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task CorrectPassword_Connects()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await AssertLoginSucceeds(listener, "app", "S3cret!Pass", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task WrongPassword_Fails18456()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        _ = await AssertLoginFails(listener, "app", "wrong", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task UnknownUser_Fails18456()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        _ = await AssertLoginFails(listener, "nosuchuser", "S3cret!Pass", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task EmptyPassword_Fails18456()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        _ = await AssertLoginFails(listener, "app", "", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task NonAsciiPassword_RoundTripsObfuscation()
    {
        // Non-ASCII UTF-16 units (including a surrogate pair) exercise the
        // LOGIN7 nibble-swap/XOR de-obfuscation and the char-counted length.
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = N'pä£€🙂ß', CHECK_POLICY = OFF");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await AssertLoginSucceeds(listener, "app", "pä£€🙂ß", TestContext.CancellationToken);
        _ = await AssertLoginFails(listener, "app", "pä£€ß", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task UserNameLookup_IsCaseInsensitive()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await AssertLoginSucceeds(listener, "APP", "S3cret!Pass", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task AlterLogin_ChangesEnforcedPassword()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'OldPass1!'");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await AssertLoginSucceeds(listener, "app", "OldPass1!", TestContext.CancellationToken);

        Wire.ExecInProc(simulation, "ALTER LOGIN app WITH PASSWORD = 'NewPass2!'");
        _ = await AssertLoginFails(listener, "app", "OldPass1!", TestContext.CancellationToken);
        await AssertLoginSucceeds(listener, "app", "NewPass2!", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task DropLastLogin_RevertsToAcceptAnything()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        _ = await AssertLoginFails(listener, "other", "whatever", TestContext.CancellationToken);

        Wire.ExecInProc(simulation, "DROP LOGIN app");
        await AssertLoginSucceeds(listener, "other", "whatever", TestContext.CancellationToken);
    }

    // Probe-confirmed (2026-07-15): login naming a database that can't be
    // opened fails with a two-error sequence — Msg 4060 severity 11 (database
    // name in double quotes) then Msg 18456 severity 14 — and the connection
    // closes. Distinct from mid-session USE, which stays Msg 911.
    [TestMethod]
    public async Task LoginToMissingDatabase_Fails4060Then18456()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);

        var ex = await Assert.ThrowsAsync<SqlException>(async () =>
        {
            // ConnectRetryInterval=1, the minimum: SqlClient counts 4060 a
            // transient fault and retries the login once (ConnectRetryCount
            // defaults to 1), sleeping the interval first. The 10-second
            // default would pin this whole assembly's wall clock to one test's
            // wait. Shortening the interval rather than setting
            // ConnectRetryCount=0 keeps the retry itself exercised, so the
            // listener still has to serve a second login attempt after
            // rejecting the first; the surfaced error collection is identical
            // under either setting.
            await using var connection = new SqlConnection(
                $"Server=127.0.0.1,{listener.Port};User ID=sa;Password=anything;Database=no_such_db;TrustServerCertificate=True;Pooling=False;Connect Timeout=15;ConnectRetryInterval=1");
            await connection.OpenAsync(TestContext.CancellationToken);
        });

        AreEqual(4060, ex.Number);
        AreEqual(2, ex.Errors.Count);
        AreEqual("Cannot open database \"no_such_db\" requested by the login. The login failed.", ex.Errors[0].Message);
        AreEqual((byte)11, ex.Errors[0].Class);
        AreEqual((byte)1, ex.Errors[0].State);
        AreEqual(18456, ex.Errors[1].Number);
        AreEqual("Login failed for user 'sa'.", ex.Errors[1].Message);
        AreEqual((byte)14, ex.Errors[1].Class);
    }

    // An offline database refuses the login as a missing one does (probed
    // 2026-10-10 against SQL Server 2025).
    [TestMethod]
    public async Task LoginToOfflineDatabase_Fails4060Then18456()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create database zz; alter database zz set offline");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);

        var ex = await Assert.ThrowsAsync<SqlException>(async () =>
        {
            await using var connection = new SqlConnection(
                $"Server=127.0.0.1,{listener.Port};User ID=sa;Password=anything;Database=zz;TrustServerCertificate=True;Pooling=False;Connect Timeout=15;ConnectRetryInterval=1");
            await connection.OpenAsync(TestContext.CancellationToken);
        });

        AreEqual(4060, ex.Number);
        AreEqual("Cannot open database \"zz\" requested by the login. The login failed.", ex.Errors[0].Message);
        AreEqual(18456, ex.Errors[1].Number);
    }

    // The LOGIN7 requested database maps genuinely: Database=master lands in
    // the real master system database (every Simulation seeds one), no longer
    // aliased to the default. An empty requested database still maps to the
    // default user database.
    [TestMethod]
    public async Task LoginToMaster_LandsInMaster()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = new SqlConnection(
            $"Server=127.0.0.1,{listener.Port};User ID=sa;Password=anything;Database=master;TrustServerCertificate=True;Pooling=False;Connect Timeout=15");
        await connection.OpenAsync(TestContext.CancellationToken);
        await using var command = new SqlCommand("select db_name()", connection);
        AreEqual("master", await command.ExecuteScalarAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task LoginWithNoDatabase_LandsInDefault()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = new SqlConnection(Wire.ConnectionString(listener));
        await connection.OpenAsync(TestContext.CancellationToken);
        await using var command = new SqlCommand("select db_name()", connection);
        AreEqual("simulated", await command.ExecuteScalarAsync(TestContext.CancellationToken));
    }

    // A login added to the sysadmin fixed server role maps to dbo in every
    // database over the real client path — regardless of any FOR LOGIN user
    // mapping. Verified through Microsoft.Data.SqlClient's TDS
    // authentication, not just the in-process connection-string path.
    [TestMethod]
    public async Task SysadminLogin_MapsToDboOverTds()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN boss WITH PASSWORD = 'S3cret!Pass'");
        // An explicit non-dbo user mapping that sysadmin membership overrides.
        Wire.ExecInProc(simulation, "CREATE USER bossuser FOR LOGIN boss");
        Wire.ExecInProc(simulation, "ALTER SERVER ROLE sysadmin ADD MEMBER boss");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = new SqlConnection(CredentialConnectionString(listener, "boss", "S3cret!Pass"));
        await connection.OpenAsync(TestContext.CancellationToken);
        await using var command = new SqlCommand("select current_user", connection);
        AreEqual("dbo", await command.ExecuteScalarAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task SecondLogin_BothEnforced()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app1 WITH PASSWORD = 'Pass!One1'");
        Wire.ExecInProc(simulation, "CREATE LOGIN app2 WITH PASSWORD = 'Pass!Two2'");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await AssertLoginSucceeds(listener, "app1", "Pass!One1", TestContext.CancellationToken);
        await AssertLoginSucceeds(listener, "app2", "Pass!Two2", TestContext.CancellationToken);
        _ = await AssertLoginFails(listener, "app1", "Pass!Two2", TestContext.CancellationToken);
    }

    // ---- Server-permission gate at login (probed 2026-09-29 against SQL Server 2025) ----

    [TestMethod]
    public async Task DeniedConnectSql_Fails18456()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'; use master; DENY CONNECT SQL TO app");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        _ = await AssertLoginFails(listener, "app", "S3cret!Pass", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task RevokedConnectSql_Fails18456_UntilARoleGrantsIt()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'; use master; REVOKE CONNECT SQL FROM app");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        _ = await AssertLoginFails(listener, "app", "S3cret!Pass", TestContext.CancellationToken);
        Wire.ExecInProc(simulation, "use master; CREATE SERVER ROLE connectors; ALTER SERVER ROLE connectors ADD MEMBER app; GRANT CONNECT SQL TO connectors");
        await AssertLoginSucceeds(listener, "app", "S3cret!Pass", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task SysadminMember_ConnectsWhateverItIsDenied()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'; use master; ALTER SERVER ROLE sysadmin ADD MEMBER app; DENY CONNECT SQL TO app");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await AssertLoginSucceeds(listener, "app", "S3cret!Pass", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task DisabledLogin_Fails18470_OnlyForTheRightPassword()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'; ALTER LOGIN app DISABLE");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        var ex = await Assert.ThrowsAsync<SqlException>(async () =>
        {
            await using var connection = new SqlConnection(CredentialConnectionString(listener, "app", "S3cret!Pass"));
            await connection.OpenAsync(TestContext.CancellationToken);
        });
        AreEqual(18470, ex.Number);
        AreEqual(14, ex.Class);
        AreEqual(1, ex.State);
        AreEqual("Login failed for user 'app'. Reason: The account is disabled.", ex.Message);
        _ = await AssertLoginFails(listener, "app", "wrong", TestContext.CancellationToken);
        Wire.ExecInProc(simulation, "ALTER LOGIN app ENABLE");
        await AssertLoginSucceeds(listener, "app", "S3cret!Pass", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task ConnectAnyDatabase_OpensAUserDatabaseAsTheLoginsOwnName()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "CREATE DATABASE app_db; CREATE LOGIN app WITH PASSWORD = 'S3cret!Pass'; use master; GRANT CONNECT ANY DATABASE TO app");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = new SqlConnection(CredentialConnectionString(listener, "app", "S3cret!Pass") + ";Database=app_db");
        await connection.OpenAsync(TestContext.CancellationToken);
        await using var command = new SqlCommand("select user_name() + '/' + cast(user_id() as varchar(10))", connection);
        AreEqual("app/0", await command.ExecuteScalarAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task DropLoginAfterAStatement_ClosesTheBatch()
    {
        // DROP LOGIN sends two RETURNSTATUS tokens and no DONE of its own, so
        // the batch closes with a DONE of its own even after a statement that
        // sent one.
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var create = new SqlCommand("CREATE LOGIN gone WITH PASSWORD = 'S3cret!Pass'", connection);
        _ = await create.ExecuteNonQueryAsync(TestContext.CancellationToken);
        await using var command = new SqlCommand("select 1; DROP LOGIN gone", connection) { CommandTimeout = 10 };
        AreEqual(1, await command.ExecuteScalarAsync(TestContext.CancellationToken));
        AreEqual(0, Wire.ReadAllInProc(simulation, "select count(*) from sys.server_principals where name = 'gone'")[0][0]);
    }

    /// <summary>
    /// A pooled connection that made the first login administers the server
    /// after its reset too: a reset signs nobody in again.
    /// </summary>
    [TestMethod]
    public async Task ThePooledSessionThatMadeTheFirstLogin_GoesOnAfterItsReset()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        var pooled = new SqlConnectionStringBuilder(Wire.PooledConnectionString(listener)) { UserID = "whoever" }.ConnectionString;
        await using (var first = new SqlConnection(pooled))
        {
            await first.OpenAsync(TestContext.CancellationToken);
            await using var setup = new SqlCommand("create login app with password = 'S3cret!Pass'; create database d", first);
            _ = await setup.ExecuteNonQueryAsync(TestContext.CancellationToken);
        }

        await using var again = new SqlConnection(pooled);
        await again.OpenAsync(TestContext.CancellationToken);
        await using var after = new SqlCommand("use d; create user app for login app; select concat_ws('|', user_name(), system_user)", again);
        AreEqual("dbo|whoever", await after.ExecuteScalarAsync(TestContext.CancellationToken));
        SqlConnection.ClearPool(again);
    }
}
