using SqlServerSimulator.Parser.Expressions;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// The refusal a SQL-authentication login meets at either front door, or
    /// <see langword="null"/> when it may connect. A registry with no SQL login accepts
    /// anything (the zero-configuration default the TDS endpoint and the whole
    /// test corpus rely on); once <c>CREATE LOGIN</c> has populated it, or
    /// <c>ALTER LOGIN</c> given <c>sa</c> a password, the name must resolve and the password verify (Msg 18456), the login must
    /// be enabled (Msg 18470, reported only for the right password) and it
    /// must hold <c>CONNECT SQL</c> — from its own grant, a server role's, or
    /// <c>CONTROL SERVER</c>; a <c>sysadmin</c> member connects whatever it
    /// is denied (all probed 2026-09-29 against SQL Server 2025, whose client
    /// sees state 1 for every 18456 cause). Each refusal writes the error log
    /// with the state and reason the client doesn't see — 5 for an unknown
    /// login, 8 for a wrong password, 147 for a missing <c>CONNECT SQL</c> —
    /// naming <paramref name="client"/> (<see cref="LogLoginFailure"/>).
    /// A login let in with a <paramref name="newPassword"/> has it from then on,
    /// where the policy takes it; one that must change its password is let in
    /// no other way (Msg 18488).
    /// </summary>
    internal SimulatedSqlException? RefuseLogin(string userName, string password, string client, string? newPassword = null)
    {
        if (this.HasNoSqlLogins())
            return null;
        if (!this.TryFindLogin(userName, out var login))
            return this.LoggedLoginFailure(userName, 5, "Could not find a login matching the name provided.", client);
        // A Windows login's name can't sign in with a password (probed
        // 2026-10-17 against SQL Server 2025).
        if (login.IsWindows)
            return this.LoggedLoginFailure(userName, 6, "Attempting to use an NT account name with SQL Server Authentication.", client);
        if (!PasswordHash.Verify(password, login.PasswordHash))
            return this.LoggedLoginFailure(userName, 8, "Password did not match that for the login provided.", client);
        if (login.IsDisabled)
        {
            this.LogLoginFailure(userName, 18470, 1, "", client);
            return SimulatedSqlException.LoginDisabled(userName);
        }
        if (this.HoldsServerPermission(userName, Permission.ConnectSql))
            return newPassword is null ? login.MustChangePassword ? this.RefuseUnchangedPassword(userName, client) : null : this.RefuseNewPassword(login, password, newPassword, client);
        return this.LoggedLoginFailure(userName, 147, "Login-based server access validation failed with an infrastructure error. Login lacks Connect SQL permission.", client);
    }

    private SimulatedSqlException RefuseUnchangedPassword(string userName, string client)
    {
        this.LogLoginFailure(userName, 18488, 1, "", client);
        return SimulatedSqlException.LoginMustChangePassword(userName);
    }

    /// <summary>
    /// Why <paramref name="login"/>, which <paramref name="password"/> has let
    /// in, can't have <paramref name="replacement"/> for it, null where it can:
    /// under the password policy one it has already is no change (probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    private SimulatedSqlException? RefuseNewPassword(ServerLogin login, string password, string replacement, string client)
    {
        if (!login.IsPolicyChecked)
            return null;
        var refused = string.Equals(password, replacement, StringComparison.Ordinal) ? SimulatedSqlException.NewPasswordUsedAlready(login.Name)
            : PasswordPolicyRefusal(login.Name, replacement) is { } refusal ? SimulatedSqlException.NewPasswordRefused(login.Name, tooShort: refusal == PasswordRefusal.TooShort)
            : null;
        if (refused is not null)
            this.LogLoginFailure(login.Name, refused.Number, 1, "", client);
        return refused;
    }

    /// <summary>
    /// Gives a login the password it connected to change to, once it is in:
    /// one whose database can't be opened keeps its old one (probed 2026-12-28
    /// against SQL Server 2025).
    /// </summary>
    internal void ChangePassword(string userName, string password)
    {
        if (BuiltInToken.Comparer.Equals(userName, "sa"))
        {
            ServerLogin administrator;
            do
            {
                administrator = this.SystemAdministrator;
            }
            while (Interlocked.CompareExchange(ref this.SystemAdministrator, administrator.With(passwordHash: PasswordHash.EncryptLegacy(password), passwordLastSetTime: DateTime.UtcNow, mustChangePassword: false), administrator) != administrator);
            return;
        }
        while (this.Logins.TryGetValue(userName, out var login)
            && !this.Logins.TryUpdate(userName, login.With(passwordHash: PasswordHash.EncryptLegacy(password), passwordLastSetTime: DateTime.UtcNow, mustChangePassword: false), login))
        {
        }
    }

    /// <summary>
    /// The database a login that names none is to open: the default database
    /// <c>CREATE LOGIN</c> or <c>ALTER LOGIN</c> gave it, false where that
    /// can't be opened (probed 2026-12-28 against SQL Server 2025); for one
    /// that has <c>master</c>, as a login given none does,
    /// <paramref name="session"/>'s own where the login has a user, else
    /// <c>master</c>, which <c>guest</c> opens to any.
    /// </summary>
    internal bool TryFindDefaultDatabase(SimulatedDbConnection session, string userName, out Database found)
    {
        found = session.CurrentDatabase;
        if (this.TryFindLogin(userName, out var login) && !BuiltInToken.Equals(login.DefaultDatabase, MasterDatabaseName))
        {
            if (!this.Databases.TryGetValue(login.DefaultDatabase, out var own) || own.State is DatabaseState.Offline or DatabaseState.Restoring
                || own.IsInTransitionFor(session) || !own.WaitForSingleUserSlot(session) || !TryMapLoginToDatabaseUser(this, own, userName, out _))
            {
                return false;
            }
            found = own;
        }
        else if (this.HasNoSqlLogins())
        {
            return true;
        }
        else if (!TryMapLoginToDatabaseUser(this, found, userName, out _))
        {
            found = this.Databases[MasterDatabaseName];
        }
        return true;
    }

    /// <summary>Real's error-log reason for a login refused its own default database (state 40).</summary>
    internal string DefaultDatabaseReason(string userName) =>
        $"Failed to open the database '{(this.TryFindLogin(userName, out var login) ? login.DefaultDatabase : MasterDatabaseName)}' specified in the login properties.";

    /// <summary>Logs a Msg 18456 refusal at <paramref name="state"/> and returns the error the client sees, at state 1.</summary>
    internal SimulatedSqlException LoggedLoginFailure(string userName, byte state, string reason, string client)
    {
        this.LogLoginFailure(userName, 18456, state, reason, client);
        return SimulatedSqlException.LoginFailed(userName);
    }

    /// <summary>Real's error-log name for an in-process client, the one it gives a shared-memory connection.</summary>
    internal const string LocalMachineClient = "<local machine>";

    /// <summary>Real's error-log reason for a login refused the database its connection string names (state 38).</summary>
    internal static string ExplicitDatabaseReason(string databaseName) => $"Failed to open the explicitly specified database '{databaseName}'.";

    /// <summary>
    /// Resolves the database user a login runs as in <paramref name="target"/>,
    /// returning <see langword="false"/> (a Msg 4060 connect refusal, Msg 916 on
    /// a mid-session <c>USE</c>) when the login has no access. Resolution order
    /// (probe-confirmed against SQL Server 2025):
    /// <list type="number">
    /// <item>A <b>login registry with no SQL login</b> is the zero-configuration dev mode:
    /// any credentials map to <c>dbo</c> everywhere. This is the honest
    /// "no authentication configured ⇒ open" default and the back-compat
    /// invariant the whole no-login test corpus rides on.</item>
    /// <item>A <b>sysadmin-member login</b> (<c>sa</c>, or any login added to the
    /// <c>sysadmin</c> fixed server role) → <c>dbo</c> in every database,
    /// overriding any explicit <c>FOR LOGIN</c> mapping. The dbo
    /// effective principal then bypasses every check, including explicit
    /// DENY.</item>
    /// <item>The login that <b>owns</b> the database
    /// (<see cref="Database.OwnerLoginName"/>) → <c>dbo</c> there.</item>
    /// <item>An explicit mapped user (<c>CREATE USER … FOR LOGIN</c>) in the
    /// target database → that (restricted) user.</item>
    /// <item>A login holding <c>CONNECT ANY DATABASE</c> → a user of its own
    /// name at principal id 0, carrying only <c>public</c>'s grants and what
    /// its server permissions imply.</item>
    /// <item><c>guest</c> where it is accessible (<c>master</c> / <c>tempdb</c> /
    /// <c>msdb</c>, aligned with <c>HAS_DBACCESS</c>; not <c>model</c>, not user
    /// databases) → the <c>guest</c> principal (id 2, a genuinely restricted
    /// principal whose effective rights flow through the normal checker).</item>
    /// <item>Otherwise <b>refuse</b> — the login cannot open this database.</item>
    /// </list>
    /// There is no permissive <c>dbo</c> fallback for an authenticated login once
    /// the registry is non-empty: an unmapped login lands on <c>guest</c> where
    /// accessible or is refused, matching real SQL Server. A
    /// <c>RESTRICTED_USER</c> database refuses besides every login but its
    /// <c>dbo</c>, a <c>db_owner</c> member and a <c>dbcreator</c> one, as
    /// Microsoft documents it.
    /// </summary>
    internal static bool TryMapLoginToDatabaseUser(Simulation simulation, Database target, string loginName, out DatabasePrincipal principal) =>
        TryFindUserOfLogin(simulation, target, loginName, out principal)
        && (target.UserAccess != Database.RestrictedUserAccess
            || principal.PrincipalId == Database.DboPrincipalId
            || PermissionChecker.IsOwner(target, principal.PrincipalId)
            || simulation.IsLoginInServerRole(loginName, DbCreatorRoleId));

    /// <summary>The user <see cref="TryMapLoginToDatabaseUser"/> resolves, before the database's access mode has its say.</summary>
    private static bool TryFindUserOfLogin(Simulation simulation, Database target, string loginName, out DatabasePrincipal principal)
    {
        // No SQL login => open dev mode: any credentials, dbo everywhere
        // (the zero-configuration back-compat invariant).
        if (simulation.HasNoSqlLogins())
        {
            principal = target.Principals["dbo"];
            return true;
        }

        // The login that owns the database is its dbo (probed 2026-09-27).
        if (simulation.IsLoginSysadmin(loginName) || target.Collation.Equals(target.OwnerLoginName, loginName))
        {
            principal = target.Principals["dbo"];
            return true;
        }

        foreach (var (_, candidate) in target.Principals)
        {
            if (candidate.LoginName is { } linked && target.Collation.Equals(linked, loginName))
            {
                principal = candidate;
                return true;
            }
        }

        // CONNECT ANY DATABASE (CONTROL SERVER covers it) opens every database
        // to a login with no user there, even master where guest would do:
        // it runs as a user named for the login with principal id 0, which
        // USER_ID() reports and whose grants are public's (probed 2026-09-29
        // against SQL Server 2025).
        if (simulation.HoldsServerPermission(loginName, Permission.ConnectAnyDatabase))
        {
            principal = new DatabasePrincipal(Database.PublicPrincipalId, loginName, "S", "SQL_USER", isFixedRole: false, target.Principals["public"].CreateDate, loginName);
            return true;
        }

        // An unmapped login runs as guest where guest is accessible, else the
        // database refuses the connection (Msg 4060 / 916). No dbo fallback.
        if (IsGuestAccessible(target))
        {
            principal = target.Principals["guest"];
            return true;
        }

        principal = null!;
        return false;
    }

    /// <summary>
    /// Whether the seeded <c>guest</c> principal is accessible in
    /// <paramref name="target"/>: whether it holds <c>CONNECT</c> there, which
    /// <c>master</c>, <c>tempdb</c> and <c>msdb</c> grant it from the start and
    /// <c>model</c> and a user database don't until <c>GRANT CONNECT TO
    /// guest</c> enables it (probed 2026-09-28 against SQL Server 2025: a login
    /// with no user then runs a procedure reached by a three-part name as
    /// <c>guest</c>), so an unmapped login is refused there.
    /// </summary>
    internal static bool IsGuestAccessible(Database target) =>
        PermissionChecker.IsGranted(target, Database.GuestPrincipalId, Permission.Connect, PermissionChecker.ClassDatabase, 0, 0);

    /// <summary>
    /// Builds the connect-time <see cref="SessionSecurityContext"/> for an
    /// authenticated login: the base frame runs as the resolved database user
    /// (<c>CURRENT_USER</c>) while <c>SYSTEM_USER</c> / <c>ORIGINAL_LOGIN()</c>
    /// report the login name. One let in while no login was set up administers
    /// the server for as long as it lasts
    /// (<see cref="SecurityPrincipalFrame.AdministersServer"/>).
    /// </summary>
    internal SessionSecurityContext BuildAuthenticatedSecurityContext(DatabasePrincipal principal, string loginName, string? password) =>
        new(new SecurityPrincipalFrame(principal.PrincipalId, principal.Name, loginName, administersServer: this.HasNoSqlLogins()), loginName, password);
}
