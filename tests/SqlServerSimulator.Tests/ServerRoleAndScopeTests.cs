using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Server roles and server-scope grants: fixed-role seeding, the 262+ user id
/// space, CREATE / ALTER / DROP SERVER ROLE, IS_SRVROLEMEMBER truth, the
/// sysadmin → dbo mapping (incl. DENY bypass), server-scope GRANT / DENY /
/// REVOKE (master-only, CONNECT SQL auto-seed). Probe-confirmed against SQL
/// Server 2025.
/// </summary>
[TestClass]
public sealed class ServerRoleAndScopeTests
{
    // ---- Fixed roles + id space ----

    [TestMethod]
    public void FixedServerRoles_SeededAtRealIds()
    {
        var sim = new Simulation();
        AreEqual("sysadmin", sim.ExecuteScalar("select name from sys.server_principals where principal_id = 3"));
        AreEqual("bulkadmin", sim.ExecuteScalar("select name from sys.server_principals where principal_id = 10"));
        AreEqual("##MS_ServerPerformanceStateReader##", sim.ExecuteScalar("select name from sys.server_principals where principal_id = 20"));
        AreEqual(18, sim.ExecuteScalar("select count(*) from sys.server_principals where is_fixed_role = 1"));
    }

    [TestMethod]
    public void CustomServerRole_GetsUserRangeId()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create server role customsrv");
        AreEqual(262, sim.ExecuteScalar("select principal_id from sys.server_principals where name = 'customsrv'"));
        AreEqual("R", ((string)sim.ExecuteScalar("select type from sys.server_principals where name = 'customsrv'")!).Trim());
        IsFalse((bool)sim.ExecuteScalar("select is_fixed_role from sys.server_principals where name = 'customsrv'")!);
    }

    // ---- Membership + DDL ----

    [TestMethod]
    public void AlterServerRole_AddMember_ProjectsToServerRoleMembers()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login srvlogin with password = 'P@ss1word'");
        _ = sim.ExecuteNonQuery("alter server role sysadmin add member srvlogin");
        AreEqual(1, sim.ExecuteScalar(
            "select count(*) from sys.server_role_members where role_principal_id = 3 and member_principal_id = 262"));
        _ = sim.ExecuteNonQuery("alter server role sysadmin drop member srvlogin");
        // The sysadmin memberships every instance lists — sa's and two
        // installed Windows logins' — remain.
        AreEqual(3, sim.ExecuteScalar("select count(*) from sys.server_role_members"));
    }

    [TestMethod]
    public void CustomServerRole_MembershipAndDrop()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login m with password = 'P@ss1word'; create server role customsrv");
        _ = sim.ExecuteNonQuery("alter server role customsrv add member m");
        AreEqual(1, sim.ExecuteScalar("select is_srvrolemember('customsrv', 'm')"));
        _ = sim.ExecuteNonQuery("alter server role customsrv drop member m; drop server role customsrv");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.server_principals where name = 'customsrv'"));
    }

    [TestMethod]
    public void DropFixedServerRole_Raises15150()
    {
        var ex = new Simulation().AssertSqlError("drop server role sysadmin", 15150);
        AreEqual("Cannot drop the server role 'sysadmin'.", ex.Message);
    }

    [TestMethod]
    public void AlterServerRole_UnknownRole_Raises15151()
    {
        var ex = new Simulation().AssertSqlError("alter server role nosuchrole add member sa", 15151);
        Contains("Cannot alter the server role 'nosuchrole'", ex.Message);
    }

    [TestMethod]
    public void AlterServerRole_UnknownMember_Raises15151()
    {
        var ex = new Simulation().AssertSqlError("alter server role sysadmin add member nosuchlogin", 15151);
        Contains("Cannot add the server principal 'nosuchlogin'", ex.Message);
    }

    // ---- IS_SRVROLEMEMBER truth ----

    [TestMethod]
    public void IsSrvRoleMember_TruthTable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login srvlogin with password = 'P@ss1word'");
        _ = sim.ExecuteNonQuery("alter server role sysadmin add member srvlogin");
        // A sysadmin member reports 1 for every fixed server role.
        AreEqual(1, sim.ExecuteScalar("select is_srvrolemember('sysadmin', 'srvlogin')"));
        AreEqual(1, sim.ExecuteScalar("select is_srvrolemember('serveradmin', 'srvlogin')"));
        // public is always 1; a non-member reports 0; a non-role name is NULL.
        AreEqual(1, sim.ExecuteScalar("select is_srvrolemember('public', 'srvlogin')"));
        _ = sim.ExecuteNonQuery("create login plain with password = 'P@ss1word'");
        AreEqual(0, sim.ExecuteScalar("select is_srvrolemember('sysadmin', 'plain')"));
        IsTrue(sim.ExecuteScalar("select is_srvrolemember('notarole', 'plain')") is DBNull);
        IsTrue(sim.ExecuteScalar("select is_srvrolemember('sysadmin', 'nosuchlogin')") is DBNull);
    }

    // ---- sysadmin → dbo mapping ----

    [TestMethod]
    public void SysadminLogin_MapsToDbo_OverridingUserMapping_AndBypassesDeny()
    {
        var simulation = new Simulation();
        // A login with an explicit non-dbo user mapping AND a DENY on that user;
        // adding it to sysadmin resolves it to dbo everywhere, bypassing DENY.
        simulation.ExecuteBatches(
            "create table dbo.t (id int)",
            "create login boss with password = 'P@ss1word'",
            "create user bossuser for login boss",
            "deny select on object::dbo.t to bossuser",
            "alter server role sysadmin add member boss");

        var connection = simulation.CreateDbConnection();
        connection.ConnectionString = "User ID=boss;Password=P@ss1word";
        connection.Open();
        using (connection)
        {
            AreEqual("dbo", connection.CreateCommand("select current_user").ExecuteScalar());
            // DENY on bossuser is bypassed because the session runs as dbo.
            AreEqual(0, connection.CreateCommand("select count(*) from dbo.t").ExecuteScalar());
        }
    }

    // ---- Server-scope grants ----

    [TestMethod]
    public void CreateLogin_AutoSeedsConnectSql()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login app with password = 'P@ss1word'");
        AreEqual(1, sim.ExecuteScalar(
            "select count(*) from sys.server_permissions where grantee_principal_id = 262 and type = 'COSQ' and state = 'G'"));
        AreEqual("SERVER", ((string)sim.ExecuteScalar(
            "select class_desc from sys.server_permissions where grantee_principal_id = 262")!).Trim());
    }

    [TestMethod]
    public void ServerScopeGrant_InMaster_ProjectsRow()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login app with password = 'P@ss1word'");
        _ = sim.ExecuteNonQuery("use master; grant view server state to app");
        AreEqual(1, sim.ExecuteScalar(
            "select count(*) from sys.server_permissions where grantee_principal_id = 262 and type = 'VWSS' and state = 'G'"));
    }

    [TestMethod]
    public void ServerScopeGrant_OutsideMaster_Raises4621()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login app with password = 'P@ss1word'");
        var ex = sim.AssertSqlError("grant view server state to app", 4621);
        AreEqual("Permissions at the server scope can only be granted when the current database is master", ex.Message);
    }

    [TestMethod]
    public void ServerScopeDeny_ReplacesGrant()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login app with password = 'P@ss1word'");
        _ = sim.ExecuteNonQuery("use master; grant view server state to app");
        _ = sim.ExecuteNonQuery("use master; deny view server state to app");
        // Server-scope DENY replaces the prior G row (no coexisting G + D).
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.server_permissions where type = 'VWSS' and grantee_principal_id = 262"));
        AreEqual("D", ((string)sim.ExecuteScalar("select state from sys.server_permissions where type = 'VWSS' and grantee_principal_id = 262")!).Trim());
    }

    [TestMethod]
    public void ServerScopeRevoke_RemovesRow()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login app with password = 'P@ss1word'");
        _ = sim.ExecuteNonQuery("use master; grant view server state to app");
        _ = sim.ExecuteNonQuery("use master; revoke view server state from app");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.server_permissions where type = 'VWSS' and grantee_principal_id = 262"));
        // The auto-seeded CONNECT SQL row survives an unrelated revoke.
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.server_permissions where grantee_principal_id = 262 and type = 'COSQ'"));
    }

    [TestMethod]
    public void ServerScopeGrant_UnknownLogin_Raises15151()
    {
        var ex = new Simulation().AssertSqlError("use master; grant view server state to nosuchlogin", 15151);
        Contains("Cannot find the login 'nosuchlogin'", ex.Message);
    }

    // ---- ON SERVER:: / ON LOGIN:: securables ----

    [TestMethod]
    public void OnServerSecurable_IsAnAliasOfTheOnLessForm()
    {
        // Real accepts any name after SERVER:: and stores the ordinary
        // class-100 row (probe-confirmed — the name is ignored).
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login app with password = 'P@ss1word'");
        _ = sim.ExecuteNonQuery("use master; grant view server state on server::anything to app");
        AreEqual(1, sim.ExecuteScalar(
            "select count(*) from sys.server_permissions where class = 100 and major_id = 0 and type = 'VWSS' and state = 'G' and grantee_principal_id = 262"));
    }

    [TestMethod]
    public void OnLoginSecurable_ProjectsClass101()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login target with password = 'P@ss1word'; create login grantee with password = 'P@ss1word'");
        _ = sim.ExecuteNonQuery("use master; grant impersonate on login::target to grantee");
        AreEqual((byte)101, sim.ExecuteScalar("select class from sys.server_permissions where type = 'IM'"));
        AreEqual("SERVER_PRINCIPAL", ((string)sim.ExecuteScalar(
            "select class_desc from sys.server_permissions where type = 'IM'")!).Trim());
        // major_id is the target login's principal_id, not the grantee's.
        AreEqual(sim.ExecuteScalar("select principal_id from sys.server_principals where name = 'target'"),
            sim.ExecuteScalar("select major_id from sys.server_permissions where type = 'IM'"));
        AreEqual(sim.ExecuteScalar("select principal_id from sys.server_principals where name = 'grantee'"),
            sim.ExecuteScalar("select grantee_principal_id from sys.server_permissions where type = 'IM'"));
    }

    [TestMethod]
    public void OnLoginSecurable_TypeCodesMatchTheCatalog()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login target with password = 'P@ss1word'; create login grantee with password = 'P@ss1word'");
        _ = sim.ExecuteNonQuery("""
            use master;
            grant alter on login::target to grantee;
            grant view definition on login::target to grantee
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.server_permissions where class = 101 and type = 'AL'"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.server_permissions where class = 101 and type = 'VW'"));
        AreEqual("VIEW DEFINITION", sim.ExecuteScalar("select permission_name from sys.server_permissions where type = 'VW'"));
    }

    [TestMethod]
    public void OnLoginSecurable_UnknownLogin_Raises15151()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login grantee with password = 'P@ss1word'");
        var ex = sim.AssertSqlError("use master; grant impersonate on login::ghost to grantee", 15151);
        Contains("Cannot find the login 'ghost'", ex.Message);
    }

    [TestMethod]
    public void OnLoginSecurable_OutsideMaster_Raises4621()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login target with password = 'P@ss1word'; create login grantee with password = 'P@ss1word'");
        _ = sim.AssertSqlError("grant impersonate on login::target to grantee", 4621);
    }

    [TestMethod]
    public void OnLoginSecurable_Revoke_RemovesOnlyItsOwnRow()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create login a with password = 'P@ss1word';
            create login b with password = 'P@ss1word';
            create login grantee with password = 'P@ss1word'
            """);
        _ = sim.ExecuteNonQuery("""
            use master;
            grant impersonate on login::a to grantee;
            grant impersonate on login::b to grantee;
            revoke impersonate on login::a from grantee
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.server_permissions where class = 101 and type = 'IM'"));
        AreEqual(sim.ExecuteScalar("select principal_id from sys.server_principals where name = 'b'"),
            sim.ExecuteScalar("select major_id from sys.server_permissions where class = 101 and type = 'IM'"));
    }

    // ---- EXECUTE AS LOGIN enforcement ----

    /// <summary>Two logins, each with a database user, so EXECUTE AS LOGIN can map either way.</summary>
    private static Simulation TwoMappedLogins()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create login caller with password = 'P@ss1word';
            create login target with password = 'P@ss1word';
            create user ucaller for login caller;
            create user utarget for login target
            """);
        return sim;
    }

    [TestMethod]
    public void ExecuteAsLogin_WithoutImpersonate_Raises15406()
    {
        var ex = TwoMappedLogins().AssertSqlError(
            "execute as login = 'caller'; execute as login = 'target'", 15406);
        Contains("Cannot execute as the server principal", ex.Message);
    }

    [TestMethod]
    public void ExecuteAsLogin_WithImpersonateOnLogin_Succeeds()
    {
        var sim = TwoMappedLogins();
        _ = sim.ExecuteNonQuery("use master; grant impersonate on login::target to caller");
        AreEqual("target", sim.ExecuteScalar(
            "execute as login = 'caller'; execute as login = 'target'; select suser_name()"));
    }

    [TestMethod]
    public void ExecuteAsLogin_WithImpersonateAnyLogin_Succeeds()
    {
        var sim = TwoMappedLogins();
        _ = sim.ExecuteNonQuery("use master; grant impersonate any login to caller");
        AreEqual("target", sim.ExecuteScalar(
            "execute as login = 'caller'; execute as login = 'target'; select suser_name()"));
    }

    [TestMethod]
    public void ExecuteAsLogin_DenyOnLogin_BeatsImpersonateAnyLogin()
    {
        // Probe-confirmed: a class-101 DENY overrides the class-100 blanket grant.
        var sim = TwoMappedLogins();
        _ = sim.ExecuteNonQuery("""
            use master;
            grant impersonate any login to caller;
            deny impersonate on login::target to caller
            """);
        _ = sim.AssertSqlError("execute as login = 'caller'; execute as login = 'target'", 15406);
    }

    [TestMethod]
    public void ExecuteAsLogin_ImpersonateViaServerRole_Succeeds()
    {
        var sim = TwoMappedLogins();
        _ = sim.ExecuteNonQuery("""
            use master;
            create server role impersonators;
            alter server role impersonators add member caller;
            grant impersonate on login::target to impersonators
            """);
        AreEqual("target", sim.ExecuteScalar(
            "execute as login = 'caller'; execute as login = 'target'; select suser_name()"));
    }

    [TestMethod]
    public void ExecuteAsLogin_ControlOnLogin_CoversImpersonate()
    {
        var sim = TwoMappedLogins();
        _ = sim.ExecuteNonQuery("use master; grant control on login::target to caller");
        AreEqual("target", sim.ExecuteScalar(
            "execute as login = 'caller'; execute as login = 'target'; select suser_name()"));
    }

    // ---- Server-principal metadata visibility ----

    /// <summary>Three logins; only <c>caller</c> has a database user, so it is the session principal under test.</summary>
    private static Simulation ThreeLogins()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create login caller with password = 'P@ss1word';
            create login other1 with password = 'P@ss1word';
            create login other2 with password = 'P@ss1word';
            create user ucaller for login caller
            """);
        return sim;
    }

    [TestMethod]
    public void RestrictedSession_SeesOnlyItsOwnLoginRow()
    {
        var sim = ThreeLogins();
        AreEqual("caller", sim.ExecuteScalar(
            "execute as login = 'caller'; select name from sys.server_principals where principal_id > 20"));
        AreEqual(1, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where principal_id > 20"));
    }

    [TestMethod]
    public void RestrictedSession_StillSeesTheFixedBlock()
        // sa (1) + public (2) + the 18 fixed server roles (3-20).
        => AreEqual(20, ThreeLogins().ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where principal_id <= 20"));

    [TestMethod]
    public void ViewDefinitionOnLogin_RevealsThatRow()
    {
        var sim = ThreeLogins();
        _ = sim.ExecuteNonQuery("use master; grant view definition on login::other1 to caller");
        AreEqual(2, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where principal_id > 20"));
        AreEqual(1, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where name = 'other1'"));
        AreEqual(0, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where name = 'other2'"));
    }

    [TestMethod]
    public void AlterOnLogin_AlsoRevealsThatRow()
    {
        var sim = ThreeLogins();
        _ = sim.ExecuteNonQuery("use master; grant alter on login::other1 to caller");
        AreEqual(1, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where name = 'other1'"));
    }

    [TestMethod]
    public void ViewAnyDefinition_RevealsEveryLogin()
    {
        var sim = ThreeLogins();
        _ = sim.ExecuteNonQuery("use master; grant view any definition to caller");
        AreEqual(3, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where principal_id > 261"));
    }

    [TestMethod]
    public void DenyOnLogin_ReHidesUnderABlanketGrant()
    {
        // Probe-confirmed: the class-101 DENY nullifies the class-100 reveal.
        var sim = ThreeLogins();
        _ = sim.ExecuteNonQuery("""
            use master;
            grant view any definition to caller;
            deny view definition on login::other1 to caller
            """);
        AreEqual(0, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where name = 'other1'"));
        AreEqual(1, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where name = 'other2'"));
    }

    [TestMethod]
    public void SqlLogins_IsFilteredTheSameWay()
    {
        var sim = ThreeLogins();
        AreEqual(1, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.sql_logins where principal_id > 20"));
        _ = sim.ExecuteNonQuery("use master; grant view definition on login::other1 to caller");
        AreEqual(2, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.sql_logins where principal_id > 20"));
    }

    [TestMethod]
    public void ServerRoleMembership_RevealsTheRole()
    {
        var sim = ThreeLogins();
        _ = sim.ExecuteNonQuery("use master; create server role srv1; alter server role srv1 add member caller");
        AreEqual(1, sim.ExecuteScalar(
            "execute as login = 'caller'; select count(*) from sys.server_principals where name = 'srv1'"));
    }

    [TestMethod]
    public void DboSession_SeesEveryServerPrincipal()
        => AreEqual(3, ThreeLogins().ExecuteScalar("select count(*) from sys.server_principals where principal_id > 261"));

    // ---- Login DDL gating ----

    [TestMethod]
    public void CreateLogin_ByRestrictedPrincipal_Raises15247()
    {
        var ex = ThreeLogins().AssertSqlError(
            "execute as login = 'caller'; create login zz with password = 'P@ss1word'", 15247);
        AreEqual("User does not have permission to perform this action.", ex.Message);
    }

    [TestMethod]
    public void CreateLogin_WithAlterAnyLogin_Succeeds()
    {
        var sim = ThreeLogins();
        _ = sim.ExecuteNonQuery("use master; grant alter any login to caller");
        AreEqual(1, sim.ExecuteScalar("""
            execute as login = 'caller';
            create login zz with password = 'P@ss1word';
            revert;
            select count(*) from sys.server_principals where name = 'zz'
            """));
    }

    [TestMethod]
    public void AlterLogin_ByRestrictedPrincipal_Raises15151()
    {
        var ex = ThreeLogins().AssertSqlError(
            "execute as login = 'caller'; alter login other1 with password = 'P@ss2word'", 15151);
        Contains("Cannot alter the login 'other1'", ex.Message);
    }

    [TestMethod]
    public void DropLogin_ByRestrictedPrincipal_Raises15151()
    {
        var ex = ThreeLogins().AssertSqlError(
            "execute as login = 'caller'; drop login other1", 15151);
        Contains("Cannot drop the login 'other1'", ex.Message);
    }

    [TestMethod]
    public void AlterLogin_WithAlterOnThatLogin_Succeeds()
    {
        var sim = ThreeLogins();
        _ = sim.ExecuteNonQuery("use master; grant alter on login::other1 to caller");
        _ = sim.ExecuteNonQuery("execute as login = 'caller'; alter login other1 with password = 'P@ss2word'");
        // The unrelated login stays out of reach.
        _ = sim.AssertSqlError("execute as login = 'caller'; alter login other2 with password = 'P@ss2word'", 15151);
    }

    [TestMethod]
    public void DropLogin_WithAlterAnyLogin_Succeeds()
    {
        var sim = ThreeLogins();
        _ = sim.ExecuteNonQuery("use master; grant alter any login to caller");
        _ = sim.ExecuteNonQuery("execute as login = 'caller'; drop login other1");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.server_principals where name = 'other1'"));
    }

    [TestMethod]
    public void DboLoginDdl_IsUngated()
    {
        var sim = ThreeLogins();
        _ = sim.ExecuteNonQuery("alter login other1 with password = 'P@ss2word'; drop login other2");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.server_principals where name = 'other2'"));
    }

    [TestMethod]
    public void DropServerRole_Missing_IsMsg15151()
        => new Simulation().AssertSqlError("drop server role nosuchrole", 15151, "Cannot drop the server role 'nosuchrole', because it does not exist or you do not have permission.");

    [TestMethod]
    public void OnServerRoleSecurable_GrantsClass101_AndHasPermsByNameReadsIt()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login l with password = 'P@ss1word'; create server role r");
        _ = sim.ExecuteNonQuery("use master; grant view definition on server role::r to l");
        AreEqual("SERVER_PRINCIPAL:VIEW DEFINITION", sim.ExecuteScalar(
            "select class_desc + ':' + permission_name from sys.server_permissions where class = 101 and major_id = suser_id('r')"));
        AreEqual("1|0|0", sim.ExecuteScalar("""
            use master;
            execute as login = 'l';
            declare @r varchar(20) = concat(has_perms_by_name('r', 'SERVER ROLE', 'VIEW DEFINITION'), '|', has_perms_by_name('r', 'SERVER ROLE', 'ALTER'), '|', has_perms_by_name('nosuch', 'SERVER ROLE', 'ALTER'));
            revert;
            select @r;
            """));
        _ = sim.ExecuteNonQuery("use master; drop server role r");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.server_permissions where class = 101"));
    }

    [TestMethod]
    [DataRow("grant view definition on server role::nosuch to l", "Cannot find the server role 'nosuch', because it does not exist or you do not have permission.")]
    [DataRow("grant view definition on server role::sysadmin to l", "Cannot find the object 'sysadmin', because it does not exist or you do not have permission.")]
    [DataRow("grant control on login::r to l", "Cannot find the login 'r', because it does not exist or you do not have permission.")]
    public void ServerPrincipalSecurables_FindOnlyTheirOwnKind(string grant, string message)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login l with password = 'P@ss1word'; create server role r");
        sim.AssertSqlError("use master; " + grant, 15151, message);
    }

    [TestMethod]
    public void AServerRolesOwner_IsItsAuthorization_AndHoldsEveryPermissionOnIt()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login l with password = 'P@ss1word'; create login m with password = 'P@ss1word'; create server role r authorization l; create server role q authorization r");
        AreEqual("q:r,r:l", sim.ExecuteScalar("""
            select string_agg(p.name + ':' + o.name, ',') within group (order by p.name)
            from sys.server_principals p join sys.server_principals o on o.principal_id = p.owning_principal_id where p.name in ('q', 'r')
            """));
        AreEqual("1|1|1|1|added", sim.ExecuteScalar("""
            use master;
            execute as login = 'l';
            declare @r varchar(40) = concat(has_perms_by_name('r', 'SERVER ROLE', 'ALTER'), '|', has_perms_by_name('r', 'SERVER ROLE', 'CONTROL'), '|',
                has_perms_by_name('r', 'SERVER ROLE', 'VIEW DEFINITION'), '|', has_perms_by_name('r', 'SERVER ROLE', 'TAKE OWNERSHIP'));
            begin try alter server role r add member m; set @r += '|added'; end try begin catch set @r += concat('|', error_number()); end catch;
            revert;
            select @r;
            """));
        sim.AssertSqlError("drop login l", 15141, "The server principal owns one or more server role(s) and cannot be dropped.");
        _ = sim.ExecuteNonQuery("alter authorization on server role::r to m");
        AreEqual("m", sim.ExecuteScalar("select suser_name(owning_principal_id) from sys.server_principals where name = 'r'"));
    }

    [TestMethod]
    [DataRow("create server role x authorization nosuch", "Cannot find the server principal 'nosuch', because it does not exist or you do not have permission.")]
    [DataRow("alter authorization on server role::nosuch to l", "Cannot find the server role 'nosuch', because it does not exist or you do not have permission.")]
    [DataRow("alter authorization on server role::r to nosuch", "Cannot find the principal 'nosuch', because it does not exist or you do not have permission.")]
    [DataRow("alter server role nosuch with name = x", "Cannot alter the server role 'nosuch', because it does not exist or you do not have permission.")]
    public void ServerRoleOwnershipAndRename_RefuseAsRealDoes(string statement, string message)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login l with password = 'P@ss1word'; create server role r");
        sim.AssertSqlError(statement, 15151, message);
    }

    [TestMethod]
    public void AServerRole_RenamesWithName_AndTakesNoIfExistsToDrop()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login l with password = 'P@ss1word'; create server role r; create server role q");
        _ = sim.ExecuteNonQuery("alter server role r with name = r2");
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.server_principals where name = 'r2'"));
        sim.AssertSqlError("alter server role r2 with name = l", 15023, "User, group, or role 'l' already exists in the current database.");
        _ = sim.AssertSqlError("drop server role if exists q", 156);
    }

    /// <summary>
    /// A dropped login takes its memberships and permissions along, and one
    /// that granted something isn't dropped: what is granted on a login is its
    /// own grant, and on a server role its owner's, until the role goes to
    /// another (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ADroppedLogin_LeavesNothing_AndMayNotHaveGranted()
    {
        const string Password = " with password = 'P@ss1word', check_policy = off";
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create login l{Password}; create login m{Password}; create server role r authorization l");
        _ = sim.ExecuteNonQuery("use master; alter server role dbcreator add member l; grant view server state to l; grant view definition on login::l to m; grant view definition on server role::r to m");
        AreEqual("l", sim.ExecuteScalar("select string_agg(name, ',') from (select distinct suser_name(grantor_principal_id) name from sys.server_permissions where class = 101) g"));
        sim.AssertSqlError("drop login l", 15173, "Server principal 'l' has granted one or more permission(s). Revoke the permission(s) before dropping the server principal.");
        _ = sim.ExecuteNonQuery("use master; revoke view definition on login::l from m; alter authorization on server role::r to m");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.server_permissions where class = 101"));

        _ = sim.ExecuteNonQuery("begin tran; drop login l; rollback");
        AreEqual("2 1", sim.ExecuteScalar("select concat((select count(*) from sys.server_permissions where grantee_principal_id = suser_id('l')), ' ', (select count(*) from sys.server_role_members where member_principal_id = suser_id('l')))"));
        _ = sim.ExecuteNonQuery("drop login l");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.server_permissions where suser_name(grantee_principal_id) is null"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.server_role_members where suser_name(member_principal_id) is null"));
    }

    [TestMethod]
    public void AServerRole_WithMembers_IsNotDropped()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login l with password = 'P@ss1word'; create server role r; alter server role r add member l");
        sim.AssertSqlError("drop server role r", 15144, "The role has members. It must be empty before it can be dropped.");
        _ = sim.ExecuteNonQuery("alter server role r drop member l; drop server role r");
    }

    // ---- Who holds the server ----

    /// <summary>
    /// A login is dbo of the database it owns and holds nothing on the server
    /// for it, and an identity minted inside a database has no login to hold
    /// anything: neither does what a sysadmin's session does.
    /// </summary>
    [TestMethod]
    [DataRow("create login zz with password = 'P@ss1word'", 15247)]
    [DataRow("alter login boss with password = 'P@ss2word'", 15151)]
    [DataRow("alter login boss disable", 15151)]
    [DataRow("drop login boss", 15151)]
    [DataRow("execute as login = 'sa'", 15406)]
    [DataRow("execute as login = 'boss'", 15406)]
    [DataRow("alter authorization on database::owned to sa", 15151)]
    [DataRow("raiserror('x', 10, 1) with log", 2778)]
    [DataRow("exec xp_logininfo", 229)]
    [DataRow("exec sp_denylogin 'NT AUTHORITY\\SYSTEM'", 15247)]
    [DataRow("dbcc inputbuffer(1)", 2571)]
    [DataRow("select * from sys.dm_os_wait_stats", 300)]
    public void ADatabaseOwner_HoldsNothingOnTheServer(string statement, int error)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create login boss with password = 'P@ss1word'; alter server role sysadmin add member boss; create login lo with password = 'P@ss1word'; create database owned",
            "alter authorization on database::owned to lo");
        AreEqual("dbo", sim.ExecuteScalar("use owned; execute as login = 'lo'; select user_name()"));
        _ = sim.AssertSqlError($"use owned; execute as login = 'lo'; exec('{statement.Replace("'", "''", StringComparison.Ordinal)}')", error);
        // dbo by EXECUTE AS USER is refused too, by another message where the
        // database isn't trusted.
        _ = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery($"use owned; execute as user = 'dbo'; exec('{statement.Replace("'", "''", StringComparison.Ordinal)}')"));
    }

    /// <summary>The login that owns a database is dbo there, and another database answers it as it answers any login.</summary>
    [TestMethod]
    [DataRow("select * from other.dbo.t", 916)]
    [DataRow("use other", 916)]
    [DataRow("insert other.dbo.t values (1)", 916)]
    [DataRow("create database made", 262)]
    [DataRow("drop database other", 3701)]
    [DataRow("alter database other set recovery simple", 5011)]
    [DataRow("alter database other modify name = mine", 5011)]
    [DataRow("alter authorization on database::other to lo", 15151)]
    [DataRow("exec msdb.dbo.sp_add_job 'j'", 229)]
    [DataRow("exec sp_helplogins", 15247)]
    [DataRow("exec sp_monitor", 15247)]
    [DataRow("exec sp_lock", 300)]
    public void ADatabaseOwner_IsNobodyElsewhere(string statement, int error)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create login lo with password = 'P@ss1word'; create database owned; create database other", "use other; create table t (a int)", "alter authorization on database::owned to lo");
        _ = sim.AssertSqlError($"use owned; execute as login = 'lo'; {statement}", error);
        // A body it owns is no way round.
        var body = $"create procedure p as exec('{statement.Replace("'", "''", StringComparison.Ordinal)}')";
        _ = sim.ExecuteNonQuery($"use owned; exec('{body.Replace("'", "''", StringComparison.Ordinal)}')");
        _ = sim.AssertSqlError("use owned; execute as login = 'lo'; exec p", error);
        AreEqual(0, sim.ExecuteScalar("use owned; execute as login = 'lo'; select count(*) from sys.master_files"));
    }

    [TestMethod]
    public void ADatabaseOwner_DropsItsOwn()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create login lo with password = 'P@ss1word'; create database owned", "alter authorization on database::owned to lo");
        AreEqual(DBNull.Value, sim.ExecuteScalar("use master; execute as login = 'lo'; drop database owned; select db_id('owned')"));
    }

    /// <summary>
    /// What would carry rights held in one database into others is the server's
    /// to give, as Microsoft documents: a db_owner who could trust its database
    /// would be whoever owns it, everywhere.
    /// </summary>
    [TestMethod]
    [DataRow("trustworthy", "control server")]
    [DataRow("db_chaining", "alter any database")]
    public void TrustingADatabase_TakesAServerPermission(string option, string permission)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create login lo with password = 'P@ss1word'; create database d", "use d; create user lo for login lo; alter role db_owner add member lo");
        _ = sim.AssertSqlError($"use d; execute as login = 'lo'; alter database d set {option} on", 15247);
        _ = sim.ExecuteNonQuery($"use master; grant {permission} to lo");
        _ = sim.ExecuteNonQuery($"use d; execute as login = 'lo'; alter database d set {option} on");
    }

    /// <summary>
    /// A session let in while no login was set up administers the server still
    /// after it makes the first, as a setup script sent over the network does;
    /// the next one of its name is refused.
    /// </summary>
    [TestMethod]
    public void TheSessionThatMakesTheFirstLogin_GoesOn()
    {
        var sim = new Simulation();
        using var setup = sim.CreateDbConnection();
        setup.ConnectionString = "User ID=whoever;Password=whatever";
        setup.Open();
        _ = setup.CreateCommand("create login app with password = 'P@ss1word'; create database d").ExecuteNonQuery();
        _ = setup.CreateCommand("use d; create user app for login app; create login other with password = 'P@ss1word'; use master; grant view server state to app").ExecuteNonQuery();
        AreEqual("dbo|whoever", setup.CreateCommand("use d; select concat_ws('|', user_name(), system_user)").ExecuteScalar());
        AreEqual(1, setup.CreateCommand("execute as login = 'app'; revert; select count(*) from sys.sql_logins where name = 'other'").ExecuteScalar());

        using var next = sim.CreateDbConnection();
        next.ConnectionString = "User ID=whoever;Password=whatever";
        AreEqual(18456, Throws<SimulatedSqlException>(next.Open).Number);
    }

    [TestMethod]
    public void ADatabaseOwner_SeesItsOwnSessionAndLogin()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create login other with password = 'P@ss1word'; create login lo with password = 'P@ss1word'; create database owned", "alter authorization on database::owned to lo");
        using var beside = sim.CreateOpenConnection();
        AreEqual(1, sim.ExecuteScalar("use owned; execute as login = 'lo'; select count(*) from sys.dm_exec_sessions where is_user_process = 1"));
        AreEqual("lo", sim.ExecuteScalar("use owned; execute as login = 'lo'; select string_agg(name, ',') from sys.sql_logins where principal_id > 1"));
        // Its database's own state is the owner's to read.
        _ = sim.ExecuteScalar("use owned; execute as login = 'lo'; select count(*) from sys.dm_db_partition_stats");
    }

    /// <summary>
    /// What a login may grant on the server, as Microsoft documents it: what
    /// it holds WITH GRANT OPTION, on a login what ALTER ANY LOGIN or CONTROL
    /// of it lets it, and anything with CONTROL SERVER or as a securityadmin.
    /// </summary>
    [TestMethod]
    [DataRow("", "grant control server to public", 4613)]
    [DataRow("", "deny connect sql to other", 4613)]
    [DataRow("", "revoke connect sql from other", 4613)]
    [DataRow("", "grant impersonate on login::boss to public", 15151)]
    [DataRow("", "grant control on server role::sr to other", 15151)]
    [DataRow("grant view server state to lo", "grant view server state to other", 4613)]
    [DataRow("grant view server state to lo with grant option", "grant view server state to other", 0)]
    [DataRow("grant view server state to lo with grant option", "grant view server performance state to other", 0)]
    [DataRow("grant view server state to lo with grant option", "deny view server state to other", 4613)]
    [DataRow("grant view server state to lo with grant option", "grant alter trace to other", 4613)]
    [DataRow("grant view server state to lo with grant option; revoke grant option for view server state from lo", "grant view server state to other", 4613)]
    [DataRow("grant alter any login to lo", "grant impersonate on login::plain to other", 0)]
    [DataRow("grant alter any login to lo", "grant impersonate on login::boss to other", 15151)]
    [DataRow("grant alter any login to lo", "grant control server to other", 4613)]
    [DataRow("grant control on login::plain to lo", "grant alter on login::plain to other", 0)]
    [DataRow("grant alter any server role to lo", "grant control on server role::sr to other", 0)]
    [DataRow("grant control server to lo", "grant control server to other", 0)]
    [DataRow("alter server role securityadmin add member lo", "grant view server state to other", 0)]
    public void GrantingOnTheServer_TakesTheRightTo(string given, string statement, int error)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            use master; create login lo with password = 'P@ss1word'; create login other with password = 'P@ss1word'; create login plain with password = 'P@ss1word';
            create login boss with password = 'P@ss1word'; alter server role sysadmin add member boss; create server role sr
            """);
        if (given.Length != 0)
            _ = sim.ExecuteNonQuery("use master; " + given);
        var before = sim.ExecuteScalar("select count(*) from sys.server_permissions");
        if (error == 0)
            _ = sim.ExecuteNonQuery($"use master; execute as login = 'lo'; {statement}");
        else
            _ = sim.AssertSqlError($"use master; execute as login = 'lo'; {statement}", error);
        AreEqual((int)before! + (error == 0 ? 1 : 0), sim.ExecuteScalar("select count(*) from sys.server_permissions"));
    }

    /// <summary>An identity minted inside a database holds what its login does on the server only where the server trusts the database.</summary>
    [TestMethod]
    [DataRow("sys.sysaltfiles", 229)]
    [DataRow("sys.traces", 8189)]
    [DataRow("sys.dm_exec_connections", 371)]
    [DataRow("sys.dm_os_wait_stats", 15562)]
    public void ADboInsideADatabase_ReadsNoServerState(string view, int error)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create database d", $"use d; exec('create procedure p with execute as owner as select count(*) from {view}')");
        _ = sim.AssertSqlError("use d; exec p", error);
        _ = sim.AssertSqlError($"use d; execute as user = 'dbo'; select count(*) from {view}", error);
        _ = sim.ExecuteNonQuery("alter database d set trustworthy on");
        IsGreaterThanOrEqualTo(0, (int)sim.ExecuteScalar("use d; exec p")!);
    }

    /// <summary>
    /// ALTER ANY LOGIN changes a sysadmin's defaults and no more: what would
    /// let its holder in as one takes CONTROL SERVER, as Microsoft documents.
    /// </summary>
    [TestMethod]
    [DataRow("with password = 'P@ss2word'", false)]
    [DataRow("disable", false)]
    [DataRow("with check_policy = on", false)]
    [DataRow("with default_language = french", true)]
    [DataRow("with password = 'P@ss2word' old_password = 'P@ss1word'", true)]
    public void ASysadminsLogin_TakesControlServerToChange(string change, bool allowed)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create login boss with password = 'P@ss1word'; alter server role sysadmin add member boss; create login sec with password = 'P@ss1word'; create login plain with password = 'P@ss1word'; alter server role securityadmin add member sec; create user sec for login sec");
        if (!allowed)
        {
            _ = sim.AssertSqlError($"execute as login = 'sec'; alter login boss {change}", 15151);
            _ = sim.ExecuteNonQuery("use master; grant control server to sec");
        }
        _ = sim.ExecuteNonQuery($"execute as login = 'sec'; alter login boss {change}; alter login plain {change}");
    }

    /// <summary>
    /// A synonym lends no way into another database: past it the caller needs a
    /// user there and, with no ownership chain across, the permission on the
    /// object itself.
    /// </summary>
    [TestMethod]
    [DataRow("select a from sy")]
    [DataRow("insert sy values (1)")]
    [DataRow("update sy set a = 1")]
    [DataRow("delete sy")]
    [DataRow("merge sy using (select 1 b) s on a = b when matched then delete;")]
    [DataRow("select a into #t from sy")]
    [DataRow("update x set a = 1 from sy x")]
    [DataRow("declare @i int = (select max(a) from sy)")]
    [DataRow("if exists (select 1 from sy) select 1")]
    [DataRow("select next value for other.dbo.s")]
    [DataRow("exec p")]
    [DataRow("select a from v")]
    [DataRow("select a from f()")]
    [DataRow("select * from (select a from v) q")]
    [DataRow("exec pv")]
    public void ASynonymToAnotherDatabase_TakesAUserThere(string statement)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create login lo with password = 'P@ss1word'; create login reader with password = 'P@ss1word'; create database owned; create database other",
            "use other; create table t (a int); insert t values (7); create sequence s",
            "use owned; create synonym sy for other.dbo.t; exec('create procedure p as select a from sy'); exec('create view v as select a from sy'); exec('create function f() returns table as return select a from sy'); exec('create procedure pv as select a from v'); create user reader for login reader; grant select, insert, update, delete, execute on schema::dbo to reader",
            "alter authorization on database::owned to lo");
        foreach (var login in new[] { "lo", "reader" })
            _ = sim.AssertSqlError($"use owned; execute as login = '{login}'; {statement}", 916);
        _ = sim.ExecuteNonQuery("use other; create user lo for login lo; create user reader for login reader");
        foreach (var login in new[] { "lo", "reader" })
            _ = sim.AssertSqlError($"use owned; execute as login = '{login}'; {statement}", 229);
        _ = sim.ExecuteNonQuery("use other; grant select, insert, update, delete on t to lo; grant select, insert, update, delete on t to reader; grant update on s to lo; grant update on s to reader");
        foreach (var login in new[] { "lo", "reader" })
            _ = sim.ExecuteNonQuery($"use owned; execute as login = '{login}'; {statement}");
    }

    /// <summary>The session that made the first login goes on to do all its administrator would.</summary>
    [TestMethod]
    [DataRow("alter server role sysadmin add member app; select is_srvrolemember('sysadmin', 'app')", 1)]
    [DataRow("exec sp_addmessage 50001, 16, 'x'; select count(*) from sys.messages where message_id = 50001", 1)]
    [DataRow("select is_srvrolemember('sysadmin')", 1)]
    [DataRow("select has_perms_by_name('app', 'LOGIN', 'ALTER')", 1)]
    [DataRow("declare @t table (sid varbinary(85), login sysname); insert @t exec sp_validatelogins; select count(*) from @t where login = 'app'", 0)]
    public void TheSessionThatMakesTheFirstLogin_Administers(string sql, int expected)
    {
        using var setup = new Simulation().CreateDbConnection();
        setup.ConnectionString = "User ID=whoever;Password=whatever";
        setup.Open();
        _ = setup.CreateCommand("create login app with password = 'P@ss1word'").ExecuteNonQuery();
        AreEqual(expected, setup.CreateCommand(sql).ExecuteScalar());
    }

    [TestMethod]
    public void AnyLogin_ReadsTheBackupHistory()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create login p with password = 'Zz!12345'");
        AreEqual(0, sim.ExecuteScalar("use master; execute as login = 'p'; select count(*) from msdb.dbo.backupset"));
        _ = sim.AssertSqlError("use master; execute as login = 'p'; select count(*) from msdb.dbo.sysjobs", 229);
    }

    /// <summary>
    /// A synonym in a module's body is passed through: the ownership chain runs
    /// from the module to the object it stands for (probed 2026-10-04 against
    /// SQL Server 2025); outside one it runs from the synonym.
    /// </summary>
    [TestMethod]
    [DataRow("select a from z", false)]
    [DataRow("insert z values (1)", false)]
    [DataRow("exec zp", false)]
    [DataRow("exec s.reads", true)]
    [DataRow("exec s.writes", true)]
    [DataRow("select count(*) from s.f()", true)]
    [DataRow("select count(*) from s.v", true)]
    [DataRow("exec p_other", false)]
    [DataRow("select a from v_other", false)]
    [DataRow("exec p_own", true)]
    [DataRow("select a from v_own", true)]
    public void ASynonymsChain_RunsFromTheModule(string statement, bool allowed)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create user own without login; create user r without login; exec('create schema s authorization own'); create table s.t (a int); create table t (a int)",
            "create procedure s.p as select 1 a",
            "create synonym z for s.t; create synonym zp for s.p; create synonym s.y for dbo.t; grant select, insert on z to r; grant execute on zp to r",
            "create procedure s.reads as select a from dbo.z",
            "create procedure s.writes as insert dbo.z values (1); update dbo.z set a = 2; delete dbo.z",
            "create function s.f() returns table as return select a from dbo.z",
            "create view s.v as select a from dbo.z",
            "create procedure p_other as select a from z",
            "create view v_other as select a from z",
            "create procedure p_own as select a from s.y; insert s.y values (1)",
            "create view v_own as select a from s.y",
            "grant execute on s.reads to r; grant execute on s.writes to r; grant select on s.f to r; grant select on s.v to r; grant execute on p_other to r; grant select on v_other to r; grant execute on p_own to r; grant select on v_own to r");
        if (allowed)
            _ = sim.ExecuteNonQuery("execute as user = 'r'; " + statement);
        else
            _ = sim.AssertSqlError("execute as user = 'r'; " + statement, 229);
    }

    /// <summary>
    /// What a body reads through a synonym is asked for by its columns, apart
    /// from what it reads of the same object by name.
    /// </summary>
    [TestMethod]
    [DataRow("select a from v_syn", 0)]
    [DataRow("select * from v_both", 230)]
    [DataRow("select * from f_both()", 230)]
    [DataRow("select * from v_sub", 230)]
    [DataRow("exec p_syn", 0)]
    [DataRow("exec p_secret", 230)]
    [DataRow("select a from z", 0)]
    [DataRow("select secret from z", 230)]
    public void AColumnReadThroughASynonym_IsAskedForByItself(string statement, int error)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create user own without login; create user r without login; exec('create schema s authorization own'); create table s.t (a int, secret int); insert s.t values (1, 999); create synonym z for s.t",
            "create view v_syn as select a from z",
            "create view v_both as select x.a, y.secret from s.t x cross join z y",
            "create function f_both() returns table as return select x.a, y.secret from s.t x cross join z y",
            "create view v_sub as select a, (select max(secret) from z) m from s.t",
            "create procedure p_syn as select a from z",
            "create procedure p_secret as select secret from z",
            "grant select on s.t(a) to r; grant select on z to r; grant select on v_syn to r; grant select on v_both to r; grant select on f_both to r; grant select on v_sub to r; grant execute on p_syn to r; grant execute on p_secret to r");
        if (error == 0)
            _ = sim.ExecuteNonQuery("execute as user = 'r'; " + statement);
        else
            _ = sim.AssertSqlError("execute as user = 'r'; " + statement, error);
    }

    /// <summary>The first tables of two databases have one object id: each answers for its own columns.</summary>
    [TestMethod]
    public void TablesOfOneIdInTwoDatabases_AnswerForTheirOwnColumns()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create login p with password = 'Zz!12345'; create database one; create database two",
            "use one; create table local (a int); insert local values (1); create user p for login p; grant select on local to p",
            "use two; create table remote (a int, b int, c int); insert remote values (1, 2, 3); create user p for login p; grant select on remote(a, b) to p");
        AreEqual(sim.ExecuteScalar("select object_id('one.dbo.local')"), sim.ExecuteScalar("select object_id('two.dbo.remote')"));
        AreEqual(2, sim.ExecuteScalar("use one; execute as login = 'p'; select y.b, x.a from local x cross join two.dbo.remote y"));
        Contains("'remote'", sim.AssertSqlError("use one; execute as login = 'p'; select y.c, x.a from local x cross join two.dbo.remote y", 230).Message);
    }

    [TestMethod]
    [DataRow("alter server role dbcreator add member lo", true)]
    [DataRow("alter server role ##MS_DatabaseManager## add member lo", true)]
    [DataRow("grant alter any database to lo", true)]
    [DataRow("grant create any database to lo", false)]
    [DataRow("alter server role serveradmin add member lo", false)]
    public void AnyDatabase_IsAlteredByWhoMayAlterAny(string given, bool allowed)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create login lo with password = 'P@ss1word'; create database d", "use master; " + given);
        foreach (var statement in new[] { "alter database d set recovery simple", "alter database d modify name = d2", "exec sp_renamedb 'd2', 'd'" })
        {
            if (allowed)
                _ = sim.ExecuteNonQuery("use master; execute as login = 'lo'; " + statement);
            else if (!statement.Contains("d2'", StringComparison.Ordinal))
                _ = sim.AssertSqlError("use master; execute as login = 'lo'; " + statement, 5011);
        }
    }
}
