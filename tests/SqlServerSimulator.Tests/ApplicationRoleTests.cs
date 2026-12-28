using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Application roles: <c>CREATE / ALTER / DROP APPLICATION ROLE</c>, the
/// <c>sys.database_principals</c> type-<c>A</c> projection, and the
/// <c>sp_setapprole</c> / <c>sp_unsetapprole</c> security-context swap — the
/// role replaces the session's database principal (the login is untouched),
/// pins the session to its database (Msg 505), and can only be unset with the
/// cookie the activation issued. Probe-confirmed against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class ApplicationRoleTests
{
    private static Simulation Seeded()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table dbo.t (id int not null primary key);
            insert dbo.t values (1), (2);
            create application role app1 with password = 'App!Pass123';
            grant select on object::dbo.t to app1
            """);
        return sim;
    }

    // ---- DDL + catalog projection ----

    [TestMethod]
    public void CreateApplicationRole_ProjectsTypeA()
    {
        var sim = Seeded();
        // No Trim: sys.database_principals.type is char(1) on real, so the
        // value arrives unpadded — see TypeColumn_IsCharOne.
        AreEqual("A", sim.ExecuteScalar("select type from sys.database_principals where name = 'app1'"));
        AreEqual("APPLICATION_ROLE", sim.ExecuteScalar("select type_desc from sys.database_principals where name = 'app1'"));
        AreEqual("dbo", sim.ExecuteScalar("select default_schema_name from sys.database_principals where name = 'app1'"));
        IsFalse((bool)sim.ExecuteScalar("select is_fixed_role from sys.database_principals where name = 'app1'")!);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.database_principals where name = 'app1' and owning_principal_id is null"));
    }

    [TestMethod]
    public void CreateApplicationRole_DefaultSchemaOption()
        => AreEqual("aps", new Simulation().WithSchemas("aps").ExecuteScalar("""
            create application role app2 with password = 'App!Pass123', default_schema = aps;
            select default_schema_name from sys.database_principals where name = 'app2'
            """));

    /// <summary>
    /// A user without an explicit DEFAULT_SCHEMA lands on dbo, the way real
    /// reports it; a database role keeps the NULL (probe-confirmed).
    /// </summary>
    [TestMethod]
    public void OtherPrincipals_DefaultSchemaFollowsPrincipalKind()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create user u without login; create role r");
        AreEqual("dbo", sim.ExecuteScalar("select default_schema_name from sys.database_principals where name = 'u'"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.database_principals where name = 'r' and default_schema_name is null"));
    }

    [TestMethod]
    public void AlterApplicationRole_RenameAndDefaultSchema()
    {
        var sim = Seeded();
        var id = sim.ExecuteScalar("select principal_id from sys.database_principals where name = 'app1'");
        _ = sim.WithSchemas("aps").ExecuteNonQuery("alter application role app1 with name = app1b, default_schema = aps");
        AreEqual("aps", sim.ExecuteScalar("select default_schema_name from sys.database_principals where name = 'app1b'"));
        // The principal_id survives the rename, so grants follow the role.
        AreEqual(id, sim.ExecuteScalar("select principal_id from sys.database_principals where name = 'app1b'"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.database_principals where name = 'app1'"));
    }

    [TestMethod]
    public void AlterApplicationRole_PasswordChange_OldPasswordStopsWorking()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("alter application role app1 with password = 'New!Pass456'");
        _ = sim.AssertSqlError("exec sp_setapprole 'app1', 'App!Pass123'", 15161);
        AreEqual("app1", sim.ExecuteScalar("exec sp_setapprole 'app1', 'New!Pass456'; select user_name()"));
    }

    [TestMethod]
    public void DropApplicationRole_RemovesPrincipal()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("drop application role app1");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.database_principals where name = 'app1'"));
    }

    [TestMethod]
    public void DuplicateApplicationRole_Raises15023()
        => _ = Seeded().AssertSqlError("create application role app1 with password = 'App!Pass123'", 15023);

    [TestMethod]
    public void AlterUnknownApplicationRole_Raises15151()
        => _ = new Simulation().AssertSqlError("alter application role ghost with name = other", 15151);

    // ---- sp_setapprole: the context swap ----

    [TestMethod]
    public void SetAppRole_SwapsDatabasePrincipal_LoginUnchanged()
    {
        var sim = Seeded();
        AreEqual("app1", sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; select user_name()"));
        AreEqual("app1", sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; select current_user"));
        // SYSTEM_USER / ORIGINAL_LOGIN() keep reporting the login (probe-confirmed).
        AreEqual("sa", sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; select suser_name()"));
        AreEqual("sa", sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; select original_login()"));
    }

    [TestMethod]
    public void SetAppRole_UserIdFollowsTheRole()
    {
        var sim = Seeded();
        var roleId = sim.ExecuteScalar("select principal_id from sys.database_principals where name = 'app1'");
        AreEqual(roleId, sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; select cast(user_id() as int)"));
    }

    [TestMethod]
    public void SetAppRole_WrongPassword_Raises15161()
    {
        var ex = Seeded().AssertSqlError("exec sp_setapprole 'app1', 'Wrong!Pass'", 15161);
        AreEqual("Cannot set application role 'app1' because it does not exist or the password is incorrect.", ex.Message);
    }

    [TestMethod]
    public void SetAppRole_UnknownRole_Raises15161_SameWording()
    {
        // Real leaks no distinction between a missing role and a bad password.
        var ex = Seeded().AssertSqlError("exec sp_setapprole 'ghost', 'App!Pass123'", 15161);
        AreEqual("Cannot set application role 'ghost' because it does not exist or the password is incorrect.", ex.Message);
    }

    [TestMethod]
    public void SetAppRole_OnAPlainRole_Raises15161()
        => _ = new Simulation().AssertSqlError(
            "create role r; exec sp_setapprole 'r', 'App!Pass123'", 15161);

    [TestMethod]
    public void SetAppRole_Twice_Raises2762()
    {
        var ex = Seeded().AssertSqlError("""
            exec sp_setapprole 'app1', 'App!Pass123';
            exec sp_setapprole 'app1', 'App!Pass123'
            """, 2762);
        AreEqual("sp_setapprole was not invoked correctly. Refer to the documentation for more information.", ex.Message);
    }

    [TestMethod]
    public void SetAppRole_NamedParameters()
        => AreEqual("app1", Seeded().ExecuteScalar(
            "exec sp_setapprole @rolename = 'app1', @password = 'App!Pass123'; select user_name()"));

    // ---- Enforcement under the role ----

    [TestMethod]
    public void AfterActivation_RoleGrantsApply()
        => AreEqual(2, Seeded().ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; select count(*) from dbo.t"));

    [TestMethod]
    public void AfterActivation_PreActivationUserGrantsAreGone()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("""
            create table dbo.only_u (id int not null);
            create user u without login;
            grant select on object::dbo.only_u to u
            """);
        // u can read its own table; the application role cannot.
        AreEqual(0, sim.ExecuteScalar("execute as user = 'u'; select count(*) from dbo.only_u"));
        _ = sim.AssertSqlError("exec sp_setapprole 'app1', 'App!Pass123'; select count(*) from dbo.only_u", 229);
    }

    [TestMethod]
    public void AfterActivation_PublicGrantsStillApply()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("""
            create table dbo.pub (id int not null);
            insert dbo.pub values (7);
            grant select on object::dbo.pub to public
            """);
        AreEqual(1, sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; select count(*) from dbo.pub"));
    }

    [TestMethod]
    public void AfterActivation_UngrantedTableIsDenied()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("create table dbo.other (id int not null)");
        _ = sim.AssertSqlError("exec sp_setapprole 'app1', 'App!Pass123'; select count(*) from dbo.other", 229);
    }

    // ---- The database pin (Msg 505) ----

    [TestMethod]
    public void UseAfterActivation_Raises505()
    {
        var sim = Seeded();
        var ex = sim.AssertSqlError("exec sp_setapprole 'app1', 'App!Pass123'; use master", 505);
        AreEqual("The current user account was invoked with SETUSER or SP_SETAPPROLE. Changing databases is not allowed.", ex.Message);
    }

    [TestMethod]
    public void ChangeDatabaseAfterActivation_Raises505()
    {
        var sim = Seeded();
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand("exec sp_setapprole 'app1', 'App!Pass123'").ExecuteNonQuery();
        var ex = Throws<SimulatedSqlException>(() => connection.ChangeDatabase("master"));
        AreEqual(505, ex.Number);
    }

    // ---- The cookie round trip ----

    [TestMethod]
    public void UnsetAppRole_WithCookie_RestoresThePriorPrincipal()
    {
        var sim = Seeded();
        AreEqual("dbo", sim.ExecuteScalar("""
            declare @c varbinary(8000);
            exec sp_setapprole 'app1', 'App!Pass123', @fCreateCookie = 1, @cookie = @c output;
            exec sp_unsetapprole @c;
            select user_name()
            """));
    }

    [TestMethod]
    public void CookieIsFiftyBytes()
        => AreEqual(50, Seeded().ExecuteScalar("""
            declare @c varbinary(8000);
            exec sp_setapprole 'app1', 'App!Pass123', @fCreateCookie = 1, @cookie = @c output;
            select datalength(@c)
            """));

    [TestMethod]
    public void AfterUnset_TheDatabasePinIsReleased()
        => AreEqual("master", Seeded().ExecuteScalar("""
            declare @c varbinary(8000);
            exec sp_setapprole 'app1', 'App!Pass123', @fCreateCookie = 1, @cookie = @c output;
            exec sp_unsetapprole @c;
            use master;
            select db_name()
            """));

    [TestMethod]
    public void UnsetAppRole_WrongCookie_Raises15592()
    {
        var ex = Seeded().AssertSqlError("""
            declare @c varbinary(8000);
            exec sp_setapprole 'app1', 'App!Pass123', @fCreateCookie = 1, @cookie = @c output;
            exec sp_unsetapprole 0x00
            """, 15592);
        AreEqual("Cannot unset application role because none was set or the cookie is invalid.", ex.Message);
    }

    [TestMethod]
    public void UnsetAppRole_WithNoRoleSet_Raises15592()
        => _ = new Simulation().AssertSqlError("exec sp_unsetapprole 0x00", 15592);

    [TestMethod]
    public void UnsetAppRole_WithoutACookieHavingBeenIssued_Raises15592()
        => _ = Seeded().AssertSqlError("""
            exec sp_setapprole 'app1', 'App!Pass123';
            exec sp_unsetapprole 0x00
            """, 15592);

    // ---- Beside EXECUTE AS ----

    /// <summary>The role takes the place of the identity in effect, which unsetting it returns to (probed 2026-12-28 against SQL Server 2025, as the tests below).</summary>
    [TestMethod]
    public void SetUnderExecuteAs_ReplacesThatIdentity_UntilUnset()
        => AreEqual("u app1 u dbo", Seeded().ExecuteScalar("""
            create user u without login;
            declare @c varbinary(8000), @seen varchar(100);
            execute as user = 'u';
            set @seen = user_name();
            exec sp_setapprole 'app1', 'App!Pass123', @fCreateCookie = 1, @cookie = @c output;
            set @seen += ' ' + user_name();
            exec sp_unsetapprole @c;
            set @seen += ' ' + user_name();
            revert;
            select @seen + ' ' + user_name()
            """));

    [TestMethod]
    [DataRow("revert")]
    [DataRow("exec('revert')")]
    [DataRow("declare @c varbinary(100); revert with cookie = @c")]
    public void Revert_OfAnApplicationRole_Raises15357(string revert)
        => AreEqual("The current security context was set by \"SetApprole\". It cannot be reverted by statement \"Revert\".",
            Seeded().AssertSqlError($"exec sp_setapprole 'app1', 'App!Pass123'; {revert}; select 1", 15357).Message);

    [TestMethod]
    public void ARoleAnExecuteAsHides_CannotBeUnset()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("create user u without login; grant impersonate on user::u to app1");
        AreEqual("15592 u app1 dbo", sim.ExecuteScalar("""
            declare @c varbinary(8000), @seen varchar(100);
            exec sp_setapprole 'app1', 'App!Pass123', @fCreateCookie = 1, @cookie = @c output;
            execute as user = 'u';
            begin try exec sp_unsetapprole @c end try begin catch set @seen = error_number() end catch;
            set @seen += ' ' + user_name();
            revert;
            set @seen += ' ' + user_name();
            exec sp_unsetapprole @c;
            select @seen + ' ' + user_name()
            """));
        _ = sim.AssertSqlError("exec sp_setapprole 'app1', 'App!Pass123'; execute as user = 'u'; exec sp_setapprole 'app1', 'App!Pass123'; use master", 505);
        AreEqual("master guest", sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; execute as user = 'u'; use master; select concat(db_name(), ' ', user_name())"));
    }

    [TestMethod]
    public void UnsetAppRole_WorksAtTheAdHocLevelOnly()
    {
        var sim = Seeded();
        sim.ExecuteBatches("create procedure p @c varbinary(8000) as exec sp_unsetapprole @c", "grant execute on p to app1");
        const string set = "declare @c varbinary(8000); exec sp_setapprole 'app1', 'App!Pass123', @fCreateCookie = 1, @cookie = @c output; ";
        _ = sim.AssertSqlError(set + "exec p @c", 15422);
        _ = sim.AssertSqlError(set + "exec sp_executesql N'exec sp_unsetapprole @c', N'@c varbinary(8000)', @c", 15422);
        _ = sim.AssertSqlError(set + "begin tran; exec sp_unsetapprole @c", 15002);
    }

    [TestMethod]
    public void SetUser_UnderAnApplicationRole_IsRefused()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("create user u without login; grant impersonate on user::u to app1");
        _ = sim.AssertSqlError("exec sp_setapprole 'app1', 'App!Pass123'; setuser 'u'", 15157);
        _ = sim.AssertSqlError("exec sp_setapprole 'app1', 'App!Pass123'; setuser", 262);
    }

    // ---- Role membership ----

    [TestMethod]
    public void ApplicationRole_CanBeADatabaseRoleMember()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("""
            create table dbo.readable (id int not null);
            insert dbo.readable values (5);
            alter role db_datareader add member app1
            """);
        AreEqual(1, sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; select count(*) from dbo.readable"));
    }

    [TestMethod]
    public void DropApplicationRole_CascadesRoleMembership()
    {
        var sim = Seeded();
        _ = sim.ExecuteNonQuery("alter role db_datareader add member app1; drop application role app1");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.database_role_members where member_principal_id not in (select principal_id from sys.database_principals)"));
    }

    // ---- sp_setapprole's own preamble (probed 2026-10-04 against SQL Server 2025) ----

    [TestMethod]
    public void SetAppRole_RefusesOutsideTheAdHocLevel_AndInATransaction()
    {
        var sim = Seeded();
        var nested = sim.AssertSqlError("exec('exec sp_setapprole ''app1'', ''App!Pass123''')", 15422);
        AreEqual("sp_setapprole", nested.Errors[0].Procedure);
        AreEqual(38, nested.Errors[0].LineNumber);
        _ = sim.AssertSqlError("begin tran; exec sp_setapprole 'app1', 'App!Pass123'", 15002);
        _ = sim.AssertSqlError("exec sp_setapprole null, 'x'", 15431);
        _ = sim.AssertSqlError("exec sp_setapprole 'app1', 'App!Pass123', 'bogus'", 15600);
        AreEqual("app1", sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123', 'none'; select user_name()"));
        AreEqual(46, sim.AssertSqlError("exec sp_setapprole 'app1', 'wrong'", 15161).Errors[0].LineNumber);
    }

    [TestMethod]
    public void UnsetAppRole_AWrongCookieIsState4()
    {
        var sim = Seeded();
        AreEqual((byte)4, sim.AssertSqlError("""
            declare @c varbinary(8000);
            exec sp_setapprole 'app1', 'App!Pass123', @fCreateCookie = true, @cookie = @c output;
            exec sp_unsetapprole 0x0102
            """, 15592).State);
        AreEqual((byte)1, sim.AssertSqlError("exec sp_unsetapprole 0x0102", 15592).State);
    }

    [TestMethod]
    public void AppRolePasswords_MeetThePolicy_AndAppRolesAreNoUsers()
    {
        var sim = Seeded();
        _ = sim.AssertSqlError("create application role app9 with password = 'x'", 33062);
        AreEqual((byte)11, sim.AssertSqlError("create application role app1 with password = 'App!Pass123'", 15023).State);
        _ = sim.AssertSqlError("drop user app1", 15151);
        AreEqual(1, sim.ExecuteScalar("exec sp_setapprole 'app1', 'App!Pass123'; select has_dbaccess(db_name())"));
    }
}
