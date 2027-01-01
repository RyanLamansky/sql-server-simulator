using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Session-principal identity: <c>EXECUTE AS</c> / <c>REVERT</c> impersonation
/// (database users, logins, the missing-target error path, the
/// nested-impersonation IMPERSONATE gate that <c>dbo</c> takes like any other
/// target), the identity scalars under
/// impersonation, <c>CREATE USER … FOR LOGIN</c> / <c>WITHOUT LOGIN</c> linkage,
/// module <c>WITH EXECUTE AS</c>, and the restricted-principal Msg 916 gate.
/// Stage 1 is identity only — no permission enforcement.
/// </summary>
[TestClass]
public sealed class ExecuteAsTests
{
    // Each EXECUTE AS + observation runs in one batch so it shares the single
    // connection the ExecuteScalar helper opens (impersonation is session state).

    [TestMethod]
    public void DefaultSession_IsDboEverywhere()
        => AreEqual("dbo|sa|sa", new Simulation().ExecuteScalar(
            "select current_user + '|' + system_user + '|' + original_login()"));

    [TestMethod]
    public void ExecuteAsUser_WithoutLogin_SetsCurrentUserAndSidLogin()
    {
        var value = (string)new Simulation().ExecuteScalar("""
            create user u without login;
            execute as user = 'u';
            select current_user + '|' + system_user + '|' + original_login()
            """)!;
        var parts = value.Split('|');
        AreEqual("u", parts[0]);
        StartsWith("S-1-9-3-", parts[1]);
        AreEqual("sa", parts[2]);
    }

    [TestMethod]
    public void ExecuteAsUser_ReflectsInUserIdAndDatabasePrincipalId()
        => AreEqual(1, new Simulation().ExecuteScalar<int>("""
            create user u without login;
            execute as user = 'u';
            select case when user_id() = database_principal_id() and user_id() = user_id('u') then 1 else 0 end
            """));

    /// <summary>A USE in a dynamic batch maps the user into that database for the batch alone (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("exec ('use master')")]
    [DataRow("exec sp_executesql N'use master'")]
    public void UseInADynamicBatch_LeavesTheCallersUser(string call)
        => AreEqual("dbo 1", new Simulation().ExecuteScalar($"""
            create table t (a int);
            execute as user = 'dbo';
            {call};
            select concat(user_name(), ' ', count(*)) from sys.tables
            """));

    /// <summary>As the user of a login, whose user in the other database may have the same id.</summary>
    [TestMethod]
    public void UseInADynamicBatch_LeavesALoginsUser()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create login lg with password = 'Aa1!aaaa'; create user um for login lg; create database d2",
            "use d2; create user ud for login lg");
        AreEqual("um simulated", simulation.ExecuteScalar("execute as login = 'lg'; exec ('use d2'); select concat(user_name(), ' ', db_name())"));
    }

    [TestMethod]
    public void Revert_PopsOneFrame()
        => AreEqual("dbo", new Simulation().ExecuteScalar("""
            create user u without login;
            execute as user = 'u';
            revert;
            select current_user
            """));

    [TestMethod]
    public void StrayRevert_AtBase_IsNoOp()
        => AreEqual("dbo", new Simulation().ExecuteScalar("revert; select current_user"));

    [TestMethod]
    public void NestedImpersonation_RevertsOneLevelAtATime()
        => AreEqual("a|b|a|dbo", new Simulation().ExecuteScalar("""
            create user a without login;
            create user b without login;
            grant impersonate on user::b to a;
            declare @out nvarchar(200) = '';
            execute as user = 'a';
            set @out = current_user;
            execute as user = 'b';
            set @out = @out + '|' + current_user;
            revert;
            set @out = @out + '|' + current_user;
            revert;
            set @out = @out + '|' + current_user;
            select @out
            """));

    [TestMethod]
    public void ExecuteAsUser_Missing_Raises15517()
        => new Simulation().AssertSqlError(
            "execute as user = 'ghost'; select 1", 15517,
            "Cannot execute as the database principal because the principal \"ghost\" does not exist, this type of principal cannot be impersonated, or you do not have permission.");

    // ---- EXECUTE AS USER = 'dbo' takes the ordinary IMPERSONATE gate ----
    // Probe-confirmed against SQL Server 2025 on two instances: a session that
    // holds IMPERSONATE on dbo — a sysadmin, a db_owner member, or an explicit
    // grantee — impersonates it successfully, and only a principal holding none
    // of that gets Msg 15517.

    // Impersonating dbo reports the database owner's login (probed 2026-09-27
    // against SQL Server 2025).
    [TestMethod]
    public void ExecuteAsUser_Dbo_FromDboSession_Succeeds()
        => AreEqual("dbo|sa", new Simulation().ExecuteScalar(
            "execute as user = 'dbo'; select current_user + '|' + system_user"));

    [TestMethod]
    public void ExecuteAsUser_Dbo_WithoutImpersonateGrant_Raises15517()
        => new Simulation().AssertSqlError("""
            create user a without login;
            execute as user = 'a';
            execute as user = 'dbo';
            select 1
            """, 15517,
            "Cannot execute as the database principal because the principal \"dbo\" does not exist, this type of principal cannot be impersonated, or you do not have permission.");

    [TestMethod]
    public void ExecuteAsUser_Dbo_WithImpersonateGrant_Succeeds()
        => AreEqual("a|dbo", new Simulation().ExecuteScalar("""
            create user a without login;
            grant impersonate on user::dbo to a;
            declare @out nvarchar(200);
            execute as user = 'a';
            set @out = current_user;
            execute as user = 'dbo';
            select @out + '|' + current_user
            """));

    [TestMethod]
    public void ExecuteAsUser_Dbo_ByDbOwnerMember_Succeeds()
        => AreEqual("dbo", new Simulation().ExecuteScalar("""
            create user a without login;
            alter role db_owner add member a;
            execute as user = 'a';
            execute as user = 'dbo';
            select current_user
            """));

    [TestMethod]
    public void ExecuteAsUser_Dbo_FrameIsDatabaseScoped_CrossDatabaseRaises916()
    {
        // The token carries no server principal, so it reaches another database
        // only out of a TRUSTWORTHY source — real narrows even an `sa` session
        // this way (probe-confirmed).
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create database other");
        _ = sim.ExecuteNonQuery("use other; create table dbo.t (id int not null); insert dbo.t values (1)");
        var ex = sim.AssertSqlError("execute as user = 'dbo'; select id from other.dbo.t", 916);
        AreEqual("The server principal \"sa\" is not able to access the database \"other\" under the current security context.", ex.Message);
    }

    [TestMethod]
    public void NestedImpersonation_ByNonDbo_WithoutImpersonateGrant_Raises15517()
        => new Simulation().AssertSqlError("""
            create user a without login;
            create user b without login;
            execute as user = 'a';
            execute as user = 'b';
            select 1
            """, 15517);

    [TestMethod]
    public void ExecuteAsLogin_Missing_Raises15406()
        => new Simulation().AssertSqlError(
            "execute as login = 'ghostlogin'; select 1", 15406,
            "Cannot execute as the server principal because the principal \"ghostlogin\" does not exist, this type of principal cannot be impersonated, or you do not have permission.");

    [TestMethod]
    public void ExecuteAsLogin_MapsToDatabaseUser()
        => AreEqual("u|app|sa", new Simulation().ExecuteScalar("""
            create login app with password = 'S3cret!Pass';
            create user u for login app;
            execute as login = 'app';
            select current_user + '|' + system_user + '|' + original_login()
            """));

    [TestMethod]
    public void Use_UnderImpersonation_Raises916()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create database other");
        _ = sim.AssertSqlError("""
            create user u without login;
            execute as user = 'u';
            use other
            """, 916);
    }

    [TestMethod]
    public void Use_UnderImpersonation_IntoAGuestDatabase_RunsAsGuest()
        => AreEqual("guest", new Simulation().ExecuteScalar("""
            create user u without login;
            execute as user = 'u';
            use master;
            select user_name()
            """));

    [TestMethod]
    public void Use_AsDbo_StillSwitches()
        => AreEqual("master", new Simulation().ExecuteScalar("use master; select db_name()"));

    // ---- CREATE USER source clauses ----

    [TestMethod]
    public void WithoutLoginSid_IsDeterministicAcrossSimulations()
    {
        static string SidOf(Simulation sim) => (string)sim.ExecuteScalar("""
            create user u without login;
            execute as user = 'u';
            select system_user
            """)!;
        AreEqual(SidOf(new Simulation()), SidOf(new Simulation()));
    }

    /// <summary>
    /// A user with no source clause maps to the login of its own name; with no
    /// such login it's Msg 15007 (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void CreateUser_BareMapsSameNamedLogin()
    {
        var sim = new Simulation();
        _ = sim.AssertSqlError("create user nobody", 15007);
        AreEqual("l", sim.ExecuteScalar("""
            create login l with password = 'P@ss1word';
            create user l;
            select suser_sname(sid) from sys.database_principals where name = 'l'
            """));
    }

    [TestMethod]
    public void CreateUser_BareAndForLogin_BothRegisterPrincipal()
        => AreEqual(2, new Simulation().ExecuteScalar<int>("""
            create login l with password = 'P@ss1word';
            create login bare with password = 'P@ss1word';
            create user bare;
            create user linked for login l;
            select case when user_id('bare') is not null then 1 else 0 end
                 + case when user_id('linked') is not null then 1 else 0 end
            """));

    // ---- Module WITH EXECUTE AS ----

    [TestMethod]
    public void Procedure_ExecuteAsOwner_RunsAsDbo()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create user u without login",
            "create procedure dbo.p_owner with execute as owner as select current_user");
        _ = sim.ExecuteNonQuery("grant execute on object::dbo.p_owner to u");
        AreEqual("dbo", sim.ExecuteScalar("execute as user = 'u'; exec dbo.p_owner"));
    }

    [TestMethod]
    public void Procedure_ExecuteAsSelf_RunsAsDbo()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure dbo.p_self with execute as self as select current_user");
        AreEqual("dbo", sim.ExecuteScalar("exec dbo.p_self"));
    }

    // SELF is the principal that ran the CREATE or the last ALTER, which an
    // ownership change leaves in place (probed 2026-09-27 against SQL Server 2025).
    private const string SelfCreatorSetup = """
        create user u without login; create user v without login; create user c without login;
        grant create procedure, create function to u, v; grant alter on schema::dbo to u, v;
        create table t (a int); insert t values (1);
        create table log (n sysname);
        """;

    [TestMethod]
    public void Procedure_ExecuteAsSelf_RunsAsTheCreator()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(SelfCreatorSetup + """
            execute as user = 'u';
            exec('create procedure p with execute as self as select current_user');
            revert;
            """);
        AreEqual("u", sim.ExecuteScalar("exec p"));
        _ = sim.ExecuteNonQuery("alter authorization on p to v");
        AreEqual("u", sim.ExecuteScalar("exec p"));
        AreEqual("u", sim.ExecuteScalar("select user_name(execute_as_principal_id) from sys.sql_modules where object_id = object_id('p')"));
    }

    [TestMethod]
    public void Procedure_ExecuteAsSelf_AlterRecordsTheAlteringPrincipal()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(SelfCreatorSetup + """
            execute as user = 'u';
            exec('create procedure p with execute as self as select current_user');
            revert;
            execute as user = 'v';
            exec('alter procedure p with execute as self as select current_user');
            revert;
            """);
        AreEqual("v", sim.ExecuteScalar("exec p"));
    }

    [TestMethod]
    public void FunctionAndTrigger_ExecuteAsSelf_RunAsTheCreator()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(SelfCreatorSetup + """
            grant alter on t to u;
            execute as user = 'u';
            exec('create function f() returns sysname with execute as self as begin return current_user end');
            exec('create trigger tr on t with execute as self after insert as insert log select current_user');
            revert;
            """);
        AreEqual("u", sim.ExecuteScalar("select dbo.f()"));
        AreEqual("u", sim.ExecuteScalar("insert t values (2); select n from log"));
    }

    [TestMethod]
    public void Procedure_ExecuteAsSelf_BrokenChainChecksTheCreator()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(SelfCreatorSetup + """
            alter authorization on t to v;
            execute as user = 'u';
            exec('create procedure p with execute as self as select count(*) from t');
            revert;
            grant execute on p to c;
            """);
        _ = sim.AssertSqlError("execute as user = 'c'; exec p", 229);
        _ = sim.ExecuteNonQuery("grant select on t to u");
        AreEqual(1, sim.ExecuteScalar("execute as user = 'c'; exec p"));
    }

    [TestMethod]
    public void Procedure_ExecuteAsSelf_DynamicSqlChecksTheCreator()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(SelfCreatorSetup + """
            execute as user = 'u';
            exec('create procedure p with execute as self as exec(''select count(*) from t'')');
            revert;
            grant execute on p to c;
            """);
        _ = sim.AssertSqlError("execute as user = 'c'; exec p", 229);
        _ = sim.ExecuteNonQuery("grant select on t to u");
        AreEqual(1, sim.ExecuteScalar("execute as user = 'c'; exec p"));
    }

    [TestMethod]
    public void DropUser_ModuleExecutionContext_Raises15136()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(SelfCreatorSetup + """
            execute as user = 'u';
            exec('create procedure p with execute as self as select 1');
            revert;
            """);
        sim.ExecuteBatches("create trigger tr on t with execute as 'v' after insert as select 1");
        sim.AssertSqlError("drop user u", 15136,
            "The database principal is set as the execution context of one or more procedures, functions, or event notifications and cannot be dropped.");
        _ = sim.AssertSqlError("drop user v", 15136);
        _ = sim.ExecuteNonQuery("drop procedure p; drop user u");
    }

    [TestMethod]
    public void DropUser_OwnershipRefusalPrecedes15136()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create user u without login; create table t (a int); alter authorization on t to u",
            "create procedure p with execute as 'u' as select 1");
        _ = sim.AssertSqlError("drop user u", 15183);
    }

    [TestMethod]
    public void Procedure_ExecuteAsNamedUser_RunsAsThatUser()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create user u without login",
            "create procedure dbo.p_user with execute as 'u' as select current_user");
        AreEqual("u", sim.ExecuteScalar("exec dbo.p_user"));
    }

    [TestMethod]
    public void Procedure_ExecuteAsCaller_RunsAsCaller()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create user u without login",
            "create procedure dbo.p_caller with execute as caller as select current_user");
        _ = sim.ExecuteNonQuery("grant execute on object::dbo.p_caller to u");
        AreEqual("u", sim.ExecuteScalar("execute as user = 'u'; exec dbo.p_caller"));
    }

    [TestMethod]
    public void Procedure_FrameReverts_OnExit()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create user u without login",
            "create procedure dbo.p_owner with execute as owner as select current_user");
        // After the proc's OWNER frame pops, the outer session is dbo again.
        AreEqual("dbo", sim.ExecuteScalar("exec dbo.p_owner; select current_user"));
    }

    [TestMethod]
    public void Procedure_ExecuteAsMissingUser_Raises15151AtCreate()
        => new Simulation().AssertSqlError(
            "create procedure dbo.p_ghost with execute as 'ghost' as select 1", 15151,
            "Cannot execute as the user 'ghost', because it does not exist or you do not have permission.");

    // A module's EXECUTE AS a user other than its creator's own needs
    // IMPERSONATE on that user — for OWNER, on the module's owner — or a
    // db_ddladmin could run a module of its own as dbo (probed 2026-10-25
    // against SQL Server 2025, for procedures, functions, triggers and ALTER).
    private static SimulatedDbConnection AsDdlAdmin(Simulation sim)
    {
        sim.ExecuteBatches(
            "create user pu without login; alter role db_ddladmin add member pu; create user other without login",
            "create schema s authorization pu",
            "create table s.t (id int)",
            "create procedure s.existing as select 1");
        var connection = (SimulatedDbConnection)sim.CreateOpenConnection();
        _ = connection.CreateCommand("execute as user = 'pu'").ExecuteNonQuery();
        return connection;
    }

    [TestMethod]
    [DataRow("create procedure s.p with execute as 'dbo' as select 1", "dbo")]
    [DataRow("create procedure s.p with execute as 'other' as select 1", "other")]
    [DataRow("create function s.f() returns int with execute as 'dbo' as begin return 1 end", "dbo")]
    [DataRow("create trigger s.tr on s.t with execute as 'dbo' after insert as select 1", "dbo")]
    [DataRow("create trigger s.tr on s.t with execute as 'ghost' after insert as select 1", "ghost")]
    [DataRow("create procedure dbo.p with execute as owner as select 1", "dbo")]
    [DataRow("alter procedure s.existing with execute as 'dbo' as select 1", "dbo")]
    public void Module_ExecuteAsAnotherUserWithoutImpersonate_Raises15151(string definition, string named)
    {
        using var connection = AsDdlAdmin(new Simulation());
        var refused = Throws<SimulatedSqlException>(() => connection.CreateCommand(definition).ExecuteNonQuery());
        AreEqual(15151, refused.Number);
        AreEqual($"Cannot execute as the user '{named}', because it does not exist or you do not have permission.", refused.Errors[0].Message);
    }

    [TestMethod]
    [DataRow("create procedure s.p with execute as self as select 1")]
    [DataRow("create procedure s.p with execute as 'pu' as select 1")]
    [DataRow("create procedure s.p with execute as owner as select 1")]
    [DataRow("create trigger s.tr on s.t with execute as owner after insert as select 1")]
    public void Module_ExecuteAsItselfOrItsOwnSchemasOwner_IsCreated(string definition)
    {
        using var connection = AsDdlAdmin(new Simulation());
        _ = connection.CreateCommand(definition).ExecuteNonQuery();
    }

    [TestMethod]
    public void Module_ExecuteAsAUserItMayImpersonate_IsCreated()
    {
        var sim = new Simulation();
        using var connection = AsDdlAdmin(sim);
        _ = sim.ExecuteNonQuery("grant impersonate on user::other to pu");
        _ = connection.CreateCommand("create procedure s.p with execute as 'other' as select current_user").ExecuteNonQuery();
        AreEqual("other", sim.ExecuteScalar("exec s.p"));
    }

    [TestMethod]
    public void DdlAdmin_CannotReachDbOwnerThroughAModuleExecutingAsDbo()
    {
        var sim = new Simulation();
        using var connection = AsDdlAdmin(sim);
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand("create procedure s.escalate with execute as 'dbo' as alter role db_owner add member pu").ExecuteNonQuery());
        AreEqual(0, sim.ExecuteScalar("select is_rolemember('db_owner', 'pu')"));
    }

    // ----- sys.sql_modules.execute_as_principal_id -----
    //
    // Real records the clause's resolved principal at CREATE: -2 for OWNER
    // (the owner is resolved per execution, so no id is pinned), the creating
    // session's principal for SELF, the named user's id for a user, and NULL
    // for CALLER and for no clause at all. Probe-confirmed across procedures,
    // scalar functions and triggers.

    private static object? ExecuteAsPrincipalId(Simulation simulation, string objectName)
        => simulation.ExecuteScalar($"select execute_as_principal_id from sys.sql_modules where object_id = object_id('{objectName}')");

    [TestMethod]
    public void SqlModules_ExecuteAsPrincipalId_NoClauseAndCaller_AreNull()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create procedure dbo.p_none as select 1",
            "create procedure dbo.p_caller with execute as caller as select 1");
        AreEqual(DBNull.Value, ExecuteAsPrincipalId(sim, "dbo.p_none"));
        AreEqual(DBNull.Value, ExecuteAsPrincipalId(sim, "dbo.p_caller"));
    }

    [TestMethod]
    public void SqlModules_ExecuteAsPrincipalId_Owner_IsMinusTwo()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure dbo.p_owner with execute as owner as select 1");
        AreEqual(-2, ExecuteAsPrincipalId(sim, "dbo.p_owner"));
    }

    [TestMethod]
    public void SqlModules_ExecuteAsPrincipalId_Self_IsTheCreatingPrincipal()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure dbo.p_self with execute as self as select 1");
        AreEqual(1, ExecuteAsPrincipalId(sim, "dbo.p_self"));
    }

    [TestMethod]
    public void SqlModules_ExecuteAsPrincipalId_NamedUser_IsThatUsersId()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create user u without login",
            "create procedure dbo.p_named with execute as 'u' as select 1");
        AreEqual(sim.ExecuteScalar("select principal_id from sys.database_principals where name = 'u'"),
            ExecuteAsPrincipalId(sim, "dbo.p_named"));
    }

    [TestMethod]
    public void SqlModules_ExecuteAsPrincipalId_ScalarFunction_ResolvesTheSameWay()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create function dbo.f_owner() returns int with execute as owner as begin return 1 end",
            "create function dbo.f_self() returns int with execute as self as begin return 1 end",
            "create function dbo.f_caller() returns int with execute as caller as begin return 1 end");
        AreEqual(-2, ExecuteAsPrincipalId(sim, "dbo.f_owner"));
        AreEqual(1, ExecuteAsPrincipalId(sim, "dbo.f_self"));
        AreEqual(DBNull.Value, ExecuteAsPrincipalId(sim, "dbo.f_caller"));
    }

    [TestMethod]
    public void SqlModules_ExecuteAsPrincipalId_Trigger_ResolvesTheSameWay()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (id int)",
            "create trigger dbo.tr_owner on dbo.t with execute as owner after insert as select 1",
            "create trigger dbo.tr_plain on dbo.t after update as select 1");
        AreEqual(-2, ExecuteAsPrincipalId(sim, "dbo.tr_owner"));
        AreEqual(DBNull.Value, ExecuteAsPrincipalId(sim, "dbo.tr_plain"));
    }

    /// <summary>A principal may impersonate itself without a grant, so a nested EXECUTE AS of the same user runs (probed 2026-09-27).</summary>
    [TestMethod]
    public void ExecuteAs_NestedSameUser_NeedsNoGrant()
        => AreEqual("u", new Simulation().ExecuteScalar("create user u without login; execute as user = 'u'; execute as user = 'u'; select user_name()"));

    /// <summary>An impersonation that fails ends the batch and rolls back, as under XACT_ABORT (probed 2026-09-27).</summary>
    [TestMethod]
    [DataRow("execute as user = 'nope'", 15517)]
    [DataRow("execute as login = 'nope'", 15406)]
    public void AFailedImpersonation_EndsTheBatchAndRollsBack(string statement, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        using var connection = sim.CreateOpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = $"begin tran; insert t values (1); {statement}; insert t values (2)";
        AreEqual(number, Throws<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        command.CommandText = "select concat(@@trancount, ':', (select count(*) from t))";
        AreEqual("0:0", command.ExecuteScalar());
    }

    // ---- Impersonation edges (probed 2026-10-04 against SQL Server 2025) ----

    [TestMethod]
    public void ExecuteAs_AUserThatMayNotConnect_Raises916State4()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create user u without login; deny connect to u");
        AreEqual((byte)4, sim.AssertSqlError("execute as user = 'u'", 916).State);
        _ = sim.AssertSqlError("execute as user = 'guest'", 916);
        _ = sim.AssertSqlError("execute as user = 'sys'", 15517);
        _ = sim.AssertSqlError("execute as user = 'INFORMATION_SCHEMA'", 15517);
    }

    [TestMethod]
    public void ExecuteAs_TakesAVariable_NoRevert_AndACookie()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create user u without login");
        AreEqual("u", sim.ExecuteScalar("declare @n sysname = 'u'; execute as user = @n; select user_name()"));
        var ex = sim.AssertSqlError("execute as user = 'u' with no revert; revert; select 1", 15196);
        AreEqual(1, ex.Errors.Count);
        AreEqual("u|50|dbo", sim.ExecuteScalar("""
            declare @c varbinary(100), @inside sysname, @length int;
            execute as user = 'u' with cookie into @c;
            select @inside = user_name(), @length = datalength(@c);
            revert with cookie = @c;
            select concat_ws('|', @inside, @length, user_name())
            """));
        _ = sim.AssertSqlError("declare @c varbinary(100); execute as user = 'u' with cookie into @c; revert", 15591);
        _ = sim.AssertSqlError("revert with cookie = 0x01", 15533);
    }

    /// <summary>
    /// What a REVERT's cookie must be, by whether the context has one and
    /// whether the REVERT is in a procedure or an EXEC('…'), which leave
    /// their caller's context alone, or in sp_executesql, which is no scope
    /// of its own (every row probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("", "revert", "dbo")]
    [DataRow("", "revert with cookie = @none", "15591 -1 u")]
    [DataRow("", "revert with cookie = @wrong", "15591 -1 u")]
    [DataRow("", "exec('revert')", "u")]
    [DataRow("", "exec p @wrong", "u")]
    [DataRow("", "exec sp_executesql N'revert'", "dbo")]
    [DataRow("", "exec sp_executesql N'exec(''revert'')'", "u")]
    [DataRow("", "exec('exec sp_executesql N''revert''')", "u")]
    [DataRow("", "declare @h int; exec sp_prepexec @h output, null, N'revert'", "dbo")]
    [DataRow("", "exec sp_executesql N'revert with cookie = @p', N'@p varbinary(60)', @wrong", "15591 -1 u")]
    [DataRow("with cookie into @c", "revert", "15591 -1 u")]
    [DataRow("with cookie into @c", "revert with cookie = @c", "dbo")]
    [DataRow("with cookie into @c", "revert with cookie = @none", "15589 -1 u")]
    [DataRow("with cookie into @c", "revert with cookie = @wrong", "15589 -1 u")]
    [DataRow("with cookie into @c", "exec('revert')", "u")]
    [DataRow("with cookie into @c", "exec p @c", "u")]
    [DataRow("with cookie into @c", "exec p @wrong", "u")]
    [DataRow("with cookie into @c", "exec sp_executesql N'revert'", "15591 -1 u")]
    [DataRow("with cookie into @c", "exec sp_executesql N'revert with cookie = @p', N'@p varbinary(60)', @c", "dbo")]
    [DataRow("with cookie into @c", "exec sp_executesql N'revert with cookie = @p', N'@p varbinary(60)', @wrong", "15589 -1 u")]
    [DataRow("with no revert", "revert", "15196 -1 u")]
    [DataRow("with no revert", "exec('revert')", "15196 -1 u")]
    public void Revert_AsksForTheCookieItsContextHas(string with, string revert, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create user u without login", "create procedure p @p varbinary(60) as revert with cookie = @p", "grant execute on p to u");
        AreEqual(expected, sim.ExecuteScalar($"""
            declare @c varbinary(8000), @none varbinary(100), @wrong varbinary(100) = 0x01, @outcome varchar(20) = '';
            execute as user = 'u' {with};
            begin tran;
            begin try {revert} end try
            begin catch set @outcome = concat(error_number(), ' ', xact_state(), ' ') end catch;
            if @@trancount > 0 rollback;
            select @outcome + user_name()
            """));
    }

    [TestMethod]
    [DataRow("varbinary(49)")]
    [DataRow("varbinary")]
    [DataRow("varbinary(max)")]
    [DataRow("binary(100)")]
    [DataRow("varchar(100)")]
    public void ACookieVariable_HoldsFiftyBytesOfVarbinary(string type)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create user u without login");
        AreEqual("Invalid data type is supplied in the 'Execute As' statement.",
            sim.AssertSqlError($"create table unmade (i int); declare @c {type}; if 1 = 0 execute as user = 'u' with cookie into @c", 15533).Message);
        AreEqual("Invalid data type is supplied in the 'Revert' statement.", sim.AssertSqlError($"declare @c {type}; revert with cookie = @c", 15533).Message);
        AreEqual(DBNull.Value, sim.ExecuteScalar("select object_id('unmade')"));
        // A module meets it when it runs.
        sim.ExecuteBatches($"create procedure p as declare @c {type}; execute as user = 'u' with cookie into @c");
        _ = sim.AssertSqlError("exec p", 15533);
    }

    /// <summary>A cookie and NO REVERT are for the batch a client sends as it is (probed 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("exec('execute as user = ''u'' with no revert')")]
    [DataRow("exec sp_executesql N'execute as user = ''u'' with no revert'")]
    [DataRow("exec p")]
    public void ExecuteAs_WithACookieOrNoRevert_BelowTheAdHocLevel_IsRefused(string statement)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create user u without login", "create procedure p as declare @c varbinary(100); if 1 = 0 execute as user = 'u' with no revert; execute as user = 'u' with cookie into @c");
        AreEqual("Can only use the 'No Revert' or 'Cookie' options with the 'Execute As' statement at the adhoc level.", sim.AssertSqlError(statement, 15590).Message);
        using var connection = sim.CreateOpenConnection();
        using var command = connection.CreateCommand("execute as user = 'u' with no revert");
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Value) = ("p", 1);
        _ = command.Parameters.Add(parameter);
        AreEqual(15590, Throws<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        command.Parameters.Clear();
        _ = command.ExecuteNonQuery();
        AreEqual("u", connection.CreateCommand("select user_name()").ExecuteScalar());
    }

    /// <summary>A REVERT in a module or an EXEC('…') pops what the module pushed and never its caller's context.</summary>
    [TestMethod]
    [DataRow("exec dbo.plain", "u u u")]
    [DataRow("exec dbo.nested", "v u u u")]
    [DataRow("exec dbo.dynamic", "v v v u")]
    [DataRow("insert t values (1)", "u u u")]
    [DataRow("exec sp_executesql N'execute as user = ''v''; insert seen select user_name()'", "v v")]
    [DataRow("exec('insert seen select user_name(); revert; insert seen select user_name()')", "u u u")]
    public void Revert_InANestedScope_LeavesItsCallersContext(string statement, string seen)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create user u without login; create user v without login; grant impersonate on user::v to u; create table seen (n int identity, who sysname); create table t (i int); grant insert, select on seen to public; grant insert on t to u",
            "create procedure dbo.plain as insert seen select user_name(); revert; insert seen select user_name()",
            "create procedure dbo.nested as execute as user = 'v'; insert seen select user_name(); revert; insert seen select user_name(); revert; insert seen select user_name()",
            "create procedure dbo.dynamic as execute as user = 'v'; exec('insert seen select user_name(); revert; insert seen select user_name()'); insert seen select user_name()",
            "create trigger tr on t after insert as insert seen select user_name(); revert; insert seen select user_name()",
            "grant execute on schema::dbo to u",
            $"execute as user = 'u'; {statement}; insert seen select user_name(); revert");
        AreEqual(seen, sim.ExecuteScalar("select string_agg(who, ' ') within group (order by n) from seen"));
    }

    [TestMethod]
    public void Revert_InsideAnExecuteAsOwnerModule_LeavesTheModulesFrame()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create user u without login", "create procedure dbo.p with execute as owner as begin revert; select user_name() end", "grant execute on dbo.p to u");
        AreEqual("dbo", sim.ExecuteScalar("execute as user = 'u'; exec dbo.p"));
    }

    [TestMethod]
    public void SetUser_ImpersonatesAndResets()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create user u without login");
        AreEqual("u|dbo", sim.ExecuteScalar("declare @a sysname; setuser 'u'; set @a = user_name(); setuser; select concat_ws('|', @a, user_name())"));
        AreEqual("The current security context was set by \"SetUser\". It cannot be reverted by statement \"Revert\".", sim.AssertSqlError("setuser 'u'; revert", 15357).Message);
        _ = sim.AssertSqlError("setuser 'u' with noreset; setuser", 262);
        _ = sim.AssertSqlError("execute as user = 'u'; setuser", 262);
        _ = sim.AssertSqlError("grant impersonate on user::dbo to u; execute as user = 'u'; setuser 'dbo'", 15157);
        _ = sim.AssertSqlError("setuser 'nobody'", 15157);
    }

    [TestMethod]
    public void ImpersonatedIdentity_HasNoServerRoleAndAnswersHasDbAccessByItsUser()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create user u without login");
        AreEqual("0|0|1|1|0", sim.ExecuteScalar("""
            execute as user = 'u';
            select concat_ws('|', is_srvrolemember('public'), is_srvrolemember('sysadmin'), has_dbaccess(db_name()), has_dbaccess('master'), has_dbaccess('model'))
            """));
    }

    [TestMethod]
    [Description("An EXECUTE AS USER frame reaches another database only as guest and is the user again once the session returns; REVERT elsewhere is Msg 15199 (probed 2026-10-07 against SQL Server 2025).")]
    public void ExecuteAsUser_UseElsewhereThenBackHome()
    {
        var sim = new Simulation();
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand("create user zu without login; execute as user = 'zu'; use master").ExecuteNonQuery();
        AreEqual("guest", connection.CreateCommand("select user_name()").ExecuteScalar());
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("revert").ExecuteNonQuery());
        AreEqual(15199, ex.Number);
        AreEqual("The current security context cannot be reverted. Please switch to the original database where 'Execute As' was called and try it again.", ex.Errors[0].Message);
        _ = connection.CreateCommand("use simulated").ExecuteNonQuery();
        AreEqual("zu", connection.CreateCommand("select user_name()").ExecuteScalar());
        AreEqual(262, Throws<SimulatedSqlException>(() => connection.CreateCommand("create table t (a int)").ExecuteNonQuery()).Number);
        _ = connection.CreateCommand("revert").ExecuteNonQuery();
        AreEqual("dbo", connection.CreateCommand("select user_name()").ExecuteScalar());
    }

    [TestMethod]
    [Description("A doomed transaction refuses EXECUTE AS and REVERT as it refuses a write (Msg 3930), a REVERT with no frame to pop included, the impersonation staying (probed 2026-10-20 against SQL Server 2025).")]
    public void ExecuteAsAndRevert_RefusedInADoomedTransaction()
        => AreEqual("3930|3930|3930|zu|-1", new Simulation().ExecuteScalar("""
            create user zu without login;
            declare @r varchar(100) = '', @x int;
            begin tran;
            set xact_abort on;
            begin try set @x = cast('x' as int); end try begin catch end catch
            set xact_abort off;
            begin try revert; end try begin catch set @r += cast(error_number() as varchar) + '|'; end catch
            begin try execute as user = 'zu'; end try begin catch set @r += cast(error_number() as varchar) + '|'; end catch
            rollback;
            execute as user = 'zu';
            begin tran;
            set xact_abort on;
            begin try set @x = cast('x' as int); end try begin catch end catch
            set xact_abort off;
            begin try revert; end try begin catch set @r += cast(error_number() as varchar) + '|'; end catch
            select @r + user_name() + '|' + cast(xact_state() as varchar);
            rollback;
            revert
            """));
}
