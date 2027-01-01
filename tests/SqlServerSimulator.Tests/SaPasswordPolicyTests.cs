using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>sa</c>'s password: refused where the policy it carries refuses it (probed
/// 2026-09-30 against SQL Server 2025 with a too-short one), and once it has one
/// needed to sign in.
/// </summary>
[TestClass]
public sealed class SaPasswordPolicyTests
{
    [TestMethod]
    public void ATooShortPassword_Is33062_ForBothForms()
    {
        var simulation = new Simulation();
        _ = simulation.AssertSqlError("alter login sa with password = 'abc'", 33062);
        _ = simulation.AssertSqlError("exec sp_password NULL, 'abc', 'sa'", 33062);
    }

    [TestMethod]
    [DataRow("alter login sa with password = 'Str0ng!Passw0rd'")]
    [DataRow("exec sp_password NULL, 'Str0ng!Passw0rd', 'sa'")]
    public void AnAcceptablePassword_IsNeededFromThenOn(string statement)
    {
        var simulation = new Simulation();
        Open(simulation, "sa", "anything");
        Open(simulation, "whoever", "anything");
        _ = simulation.ExecuteNonQuery(statement);
        Open(simulation, "sa", "Str0ng!Passw0rd");
        AreEqual(18456, Throws<SimulatedSqlException>(() => Open(simulation, "sa", "anything")).Number);
        AreEqual(18456, Throws<SimulatedSqlException>(() => Open(simulation, "whoever", "anything")).Number);
        _ = simulation.ExecuteNonQuery("alter login sa disable");
        AreEqual(18470, Throws<SimulatedSqlException>(() => Open(simulation, "sa", "Str0ng!Passw0rd")).Number);
    }

    /// <summary>With another login set up, sa signs in with no password until it has one.</summary>
    [TestMethod]
    public void BesideAnotherLogin_SaNeedsAPassword()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create login app with password = 'S3cret!Pass'");
        AreEqual(18456, Throws<SimulatedSqlException>(() => Open(simulation, "sa", "")).Number);
        _ = simulation.ExecuteNonQuery("alter login sa with password = 'Str0ng!Passw0rd'");
        Open(simulation, "sa", "Str0ng!Passw0rd");
    }

    private static void Open(Simulation simulation, string user, string password)
    {
        using var connection = simulation.CreateDbConnection();
        connection.ConnectionString = $"User ID={user};Password={password}";
        connection.Open();
        AreEqual($"dbo|{user}", connection.CreateCommand("select concat_ws('|', user_name(), system_user)").ExecuteScalar());
    }
}
