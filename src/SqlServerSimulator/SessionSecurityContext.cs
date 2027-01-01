namespace SqlServerSimulator;

/// <summary>
/// One layer of a session's identity: the database principal a statement runs
/// as, plus the server login that identity reports through
/// <c>SYSTEM_USER</c> / <c>SUSER_SNAME()</c>. The base frame is the connect-time
/// principal; <c>EXECUTE AS</c> and module <c>WITH EXECUTE AS</c> push additional
/// frames.
/// </summary>
internal readonly struct SecurityPrincipalFrame(int databasePrincipalId, string databasePrincipalName, string loginName, bool isDatabaseScoped = false, ExecuteAsGuard guard = default, string? homePrincipalName = null, bool administersServer = false)
{
    /// <summary>
    /// Whether the session signed in while no login was set up, when any
    /// credentials administer the server: it goes on doing so once it, or
    /// another, has set one up, or a setup script would shut itself out with
    /// its first <c>CREATE LOGIN</c>.
    /// </summary>
    public readonly bool AdministersServer = administersServer;

    /// <summary>
    /// The user a database-scoped frame stands for in the database it was
    /// minted in, which a <c>USE</c> elsewhere rebinds away from (to
    /// <c>guest</c>) and a <c>USE</c> back home restores (probed 2026-10-07
    /// against SQL Server 2025).
    /// </summary>
    public readonly string HomePrincipalName = homePrincipalName ?? databasePrincipalName;

    /// <summary>What a <c>REVERT</c> must satisfy to pop this frame.</summary>
    public readonly ExecuteAsGuard Guard = guard;

    /// <summary><c>sys.database_principals.principal_id</c> of the effective database user.</summary>
    public readonly int DatabasePrincipalId = databasePrincipalId;

    /// <summary>The effective database-user name (<c>CURRENT_USER</c> / <c>USER_NAME()</c>).</summary>
    public readonly string DatabasePrincipalName = databasePrincipalName;

    /// <summary>The login this frame reports through <c>SYSTEM_USER</c> / <c>SUSER_SNAME()</c> — a login name or a WITHOUT-LOGIN SID string.</summary>
    public readonly string LoginName = loginName;

    /// <summary>
    /// Whether this identity exists only inside one database — an
    /// <c>EXECUTE AS USER</c> frame, any of a module's <c>WITH EXECUTE AS</c>
    /// frames (<c>OWNER</c> / <c>SELF</c> included, though both resolve to
    /// <c>dbo</c>), or an activated application role. Such an identity carries no
    /// server principal, so out of an ordinary database it cannot reach another
    /// one at all: every cross-database reference raises Msg 916 naming
    /// <see cref="LoginName"/> (probe-confirmed against SQL Server 2025 — the
    /// refusal stands even when the session's own login is <c>sa</c>). Out of a
    /// <see cref="Database.Trustworthy"/> database the token is accepted and the
    /// frame's own login answers in the target, so a <c>WITHOUT LOGIN</c> user
    /// (whose <see cref="LoginName"/> is a SID) is still refused. A login-based
    /// frame (connect-time or <c>EXECUTE AS LOGIN</c>) is false and maps into
    /// the target database normally.
    /// </summary>
    public readonly bool IsDatabaseScoped = isDatabaseScoped;
}

/// <summary>
/// The conditions an <c>EXECUTE AS</c> statement attached to its frame:
/// the database it ran in (a <c>REVERT</c> elsewhere is Msg 15199), and
/// <c>WITH NO REVERT</c> (Msg 15196) or <c>WITH COOKIE INTO</c> (only a
/// <c>REVERT WITH COOKIE</c> presenting it pops the frame). A module's
/// <c>WITH EXECUTE AS</c> frame carries <see cref="Module"/>, which a
/// <c>REVERT</c> in its body leaves alone (probed 2026-10-04 against SQL
/// Server 2025), and an activated application role's
/// <see cref="ApplicationRole"/> or a <c>SETUSER</c>'s <see cref="SetUser"/>,
/// which no <c>REVERT</c> pops.
/// </summary>
internal readonly struct ExecuteAsGuard(string? databaseName = null, bool noRevert = false, byte[]? cookie = null, bool module = false, bool applicationRole = false, bool setUser = false, int scopeLevel = 0)
{
    public readonly string? DatabaseName = databaseName;
    public readonly bool NoRevert = noRevert;
    public readonly byte[]? Cookie = cookie;
    public readonly bool Module = module;
    public readonly bool ApplicationRole = applicationRole;
    public readonly bool SetUser = setUser;

    /// <summary>The <see cref="SimulatedDbConnection.SecurityScopeLevel"/> the frame was pushed at: a <c>REVERT</c> deeper than it is in a module or an <c>EXEC('…')</c> its caller's context reaches into.</summary>
    public readonly int ScopeLevel = scopeLevel;
}

/// <summary>
/// A connection's security identity: the original server login, the base
/// database principal, and an impersonation stack. Lives on
/// <see cref="SimulatedDbConnection"/> (session scope). An unauthenticated
/// in-process connection uses <see cref="CreateDefault"/> — <c>dbo</c> as
/// login, database user, and original login everywhere — so existing consumers
/// see identical identity-scalar output.
/// </summary>
/// <remarks>
/// This is the read every enforcement gate starts from: the identity scalars
/// (<c>CURRENT_USER</c> / <c>SYSTEM_USER</c> / <c>ORIGINAL_LOGIN()</c> /
/// <c>USER_ID()</c> / …) report the effective frame under <c>EXECUTE AS</c>,
/// and the permission checker, the catalog-view metadata filters and the DMV
/// gates all short-circuit on <see cref="EffectiveIsDbo"/> before allocating.
/// An <c>sp_setapprole</c> activation is the one mutation that replaces the
/// <em>base</em> frame rather than pushing onto the impersonation stack.
/// </remarks>
internal sealed class SessionSecurityContext(SecurityPrincipalFrame baseFrame, string originalLoginName, string? password = null)
{
    /// <summary>
    /// The base identity, then the impersonation frames above it. Replaced
    /// whole on each change, since other sessions' views of this one
    /// (<c>sys.dm_exec_sessions</c>, <c>sys.dm_exec_requests</c>) read whom it
    /// runs as while it changes.
    /// </summary>
    private volatile SecurityPrincipalFrame[] frames = [baseFrame];

    /// <summary>The session's original login, before any impersonation — the value <c>ORIGINAL_LOGIN()</c> reports.</summary>
    public readonly string OriginalLoginName = originalLoginName;

    /// <summary>The password the session signed in with, which a linked server that maps its login to itself is presented; null for a session that presented none.</summary>
    public readonly string? Password = password;

    /// <summary>
    /// The dbo-everywhere identity for an unauthenticated in-process
    /// connection: the <c>sa</c> login, which is what a default connection to
    /// a real server runs as and what <c>SUSER_SNAME()</c> /
    /// <c>SYSTEM_USER</c> / <c>ORIGINAL_LOGIN()</c> then report.
    /// </summary>
    public static SessionSecurityContext CreateDefault() =>
        new(new SecurityPrincipalFrame(Database.DboPrincipalId, "dbo", "sa"), "sa");

    /// <summary>Whether an impersonation stands above the session's own identity.</summary>
    public bool IsImpersonating => this.frames.Length > 1;

    /// <summary>The session's own identity, under any impersonation.</summary>
    public SecurityPrincipalFrame Base => this.frames[0];

    /// <summary>The frame every statement runs as: the top impersonation frame, or the base identity.</summary>
    public SecurityPrincipalFrame Effective
    {
        get
        {
#if DEBUG
            PlanCacheCaptureAudit.NotePrincipalRead(this);
#endif
            return this.frames[^1];
        }
    }

    /// <summary>
    /// Bumped by every change of the effective principal — an impersonation
    /// frame pushed or popped, an application role set or unset, the base frame
    /// rebound — so a cached derivation of it (a batch's default schema) can
    /// tell it is stale without reading <see cref="Effective"/>.
    /// </summary>
    public int Generation;

    /// <summary>
    /// The effective principal's default schema in <paramref name="database"/>:
    /// the schema an unqualified name searches before <c>dbo</c> and an
    /// unqualified <c>CREATE</c> lands in. <c>dbo</c>'s is always <c>dbo</c>,
    /// <c>guest</c>'s <c>guest</c>, and a user's or application role's its
    /// declared <c>DEFAULT_SCHEMA</c> as written — possibly naming no schema —
    /// or <c>dbo</c> when it declared none (probed 2026-10-04 against SQL
    /// Server 2025, a <c>db_owner</c> member keeping its own).
    /// </summary>
    public string EffectiveDefaultSchemaName(Database database)
    {
        var effective = this.Effective;
        return effective.DatabasePrincipalId switch
        {
            Database.DboPrincipalId => Database.DefaultSchemaName,
            Database.GuestPrincipalId => "guest",
            _ => database.Principals.TryGetValue(effective.DatabasePrincipalName, out var principal)
                && principal.PrincipalId == effective.DatabasePrincipalId
                && principal.DefaultSchemaName is { } declared
                    ? declared
                    : Database.DefaultSchemaName,
        };
    }

    /// <summary>True when the effective database principal is <c>dbo</c> — the same-database enforcement bypass. A reference that crosses a database boundary asks the boundary-aware form instead, since a <c>dbo</c> frame can be database-scoped.</summary>
    public bool EffectiveIsDbo => this.Effective.DatabasePrincipalId == Database.DboPrincipalId;

    /// <summary>Current impersonation-stack depth, captured on module entry so the matching exit can unwind exactly its own frames.</summary>
    public int ImpersonationDepth => this.frames.Length - 1;

    /// <summary>
    /// How many frames at the bottom of the stack a batch's own <c>EXECUTE
    /// AS</c> pushed outside any module: the session's context, which each
    /// of its MARS requests runs in, where the frames above it — a module's,
    /// or an <c>EXECUTE AS</c> a module body ran — belong to the request whose
    /// call pushed them (probed 2026-10-07 against SQL Server 2025).
    /// </summary>
    public int SessionFrames;

    /// <summary>
    /// Takes the frames above <see cref="SessionFrames"/> off the stack for a
    /// request stepping aside inside a module call, null when there are none.
    /// </summary>
    public SecurityPrincipalFrame[]? TakeRequestFrames()
    {
        var kept = this.SessionFrames + 1;
        var all = this.frames;
        if (all.Length <= kept)
            return null;
        this.frames = all[..kept];
        this.Generation++;
        return all[kept..];
    }

    /// <summary>Puts back the frames <see cref="TakeRequestFrames"/> took, for the request resuming.</summary>
    public void RestoreRequestFrames(SecurityPrincipalFrame[] frames)
    {
        this.frames = [.. this.frames, .. frames];
        this.Generation++;
    }

    /// <summary>
    /// True while an application role is the identity in effect, until
    /// <c>sp_unsetapprole</c> or an <c>EXECUTE AS</c> takes over. An
    /// <c>sp_setapprole</c> activation takes the place of the identity in
    /// effect (the login stays, so <c>SYSTEM_USER</c> /
    /// <c>ORIGINAL_LOGIN()</c> are unchanged) and pins the session to its
    /// database: <c>USE</c> raises Msg 505, and there is no cookie-less way
    /// back.
    /// </summary>
    public bool RunsAsApplicationRole => this.frames[^1].Guard.ApplicationRole;

    /// <summary>True while the identity in effect is one a <c>SETUSER</c> without <c>NORESET</c> took on, which a bare <c>SETUSER</c> ends.</summary>
    public bool RunsAsSetUser => this.frames[^1].Guard is { SetUser: true, NoRevert: false };

    /// <summary>
    /// Activates an application role over the identity in effect, an
    /// <c>EXECUTE AS</c>'s included (probed 2026-12-28 against SQL Server
    /// 2025), keeping its login and recording the cookie a later
    /// <c>sp_unsetapprole</c> must present.
    /// </summary>
    public void SetApplicationRole(string roleName, int rolePrincipalId, byte[]? cookie) =>
        this.Push(new SecurityPrincipalFrame(rolePrincipalId, roleName, this.Effective.LoginName, isDatabaseScoped: true, new ExecuteAsGuard(cookie: cookie, applicationRole: true)));

    /// <summary>
    /// Whether <paramref name="cookie"/> is the one the application role in
    /// effect was set with, so that <c>sp_unsetapprole</c> returns to the
    /// identity it replaced. False too when none is in effect: an
    /// <c>EXECUTE AS</c> since its activation hides it until reverted.
    /// </summary>
    public bool IsApplicationRoleCookie(byte[]? cookie) =>
        this.frames[^1].Guard is { ApplicationRole: true, Cookie: { } issued } && cookie is not null && issued.AsSpan().SequenceEqual(cookie);

    /// <summary>
    /// Reseats the base frame on the database user <paramref name="principal"/>
    /// after the session switched databases — a login's identity is per
    /// database, so <c>USE other</c> makes <c>CURRENT_USER</c> the login's user
    /// in <c>other</c> while <c>SYSTEM_USER</c> / <c>ORIGINAL_LOGIN()</c> stay
    /// put (probe-confirmed). An application role refuses the switch outright.
    /// </summary>
    public void RebindBaseFrameToDatabaseUser(DatabasePrincipal principal)
    {
        // An impersonating session rebinds the frame in effect, keeping its
        // login and the guard its REVERT answers to (probed 2026-10-04 against
        // SQL Server 2025: EXECUTE AS USER then USE master answers guest).
        var top = this.frames[^1];
        this.frames =
        [
            .. this.frames.AsSpan(..^1),
            this.ImpersonationDepth > 0
                ? new SecurityPrincipalFrame(principal.PrincipalId, principal.Name, top.LoginName, top.IsDatabaseScoped, top.Guard, top.HomePrincipalName)
                : new SecurityPrincipalFrame(principal.PrincipalId, principal.Name, top.LoginName, administersServer: top.AdministersServer),
        ];
        this.Generation++;
    }

    /// <summary>The frames as a dynamic batch begins, for <see cref="ReturnFrom"/>.</summary>
    public SecurityPrincipalFrame[] Mark() => this.frames;

    /// <summary>
    /// Gives the frame in effect at <paramref name="entered"/> back its user,
    /// as a dynamic batch whose <c>USE</c> rebound it ends and the session is
    /// in its caller's database again. Frames the batch popped stay popped.
    /// </summary>
    public void ReturnFrom(SecurityPrincipalFrame[] entered)
    {
        // A frame of another login is one the batch itself put there.
        var top = entered.Length - 1;
        if (ReferenceEquals(entered, this.frames) || top >= this.frames.Length || this.frames[top].LoginName != entered[top].LoginName)
            return;
        var returned = (SecurityPrincipalFrame[])this.frames.Clone();
        returned[top] = entered[top];
        this.frames = returned;
        this.Generation++;
    }

    /// <summary>Pushes one impersonation frame (<c>EXECUTE AS</c> or a module's <c>WITH EXECUTE AS</c>).</summary>
    public void Push(SecurityPrincipalFrame frame)
    {
        this.frames = [.. this.frames, frame];
        this.Generation++;
    }

    /// <summary>
    /// Whether a <c>REVERT</c> run in <paramref name="currentDatabase"/> at
    /// <paramref name="scopeLevel"/>, <paramref name="presents"/> saying
    /// whether it is <c>WITH COOKIE</c> and <paramref name="cookie"/> which,
    /// pops a frame, or the refusal its guard calls for. A stray one at the
    /// base identity, one reaching a module's own frame, and one a module or
    /// an <c>EXEC('…')</c> runs over its caller's context pass silently,
    /// whatever cookie they present (every combination probed 2026-12-28
    /// against SQL Server 2025).
    /// </summary>
    public bool RevertPops(string currentDatabase, int scopeLevel, bool presents, byte[]? cookie)
    {
        if (this.ImpersonationDepth == 0)
            return false;
        var guard = this.frames[^1].Guard;
        if (guard.Module)
            return false;
        if (guard.ApplicationRole || guard.SetUser)
            throw SimulatedSqlException.RevertOfOtherContext(guard.SetUser ? "SetUser" : "SetApprole");
        if (guard.DatabaseName is { } database && !BuiltInToken.Comparer.Equals(database, currentDatabase))
            throw SimulatedSqlException.RevertInAnotherDatabase();
        if (guard.NoRevert)
            throw SimulatedSqlException.RevertOfNonRevertibleContext();
        if (guard.ScopeLevel < scopeLevel)
            return false;
        if (presents != (guard.Cookie is not null))
            throw SimulatedSqlException.RevertCookieMismatched();
        if (guard.Cookie is { } issued && (cookie is null || !issued.AsSpan().SequenceEqual(cookie)))
            throw SimulatedSqlException.RevertCookieInvalid();
        return true;
    }

    /// <summary>Unwinds the stack back to <paramref name="depth"/> frames — the module-exit revert that survives a body that left frames pushed.</summary>
    public void RevertTo(int depth)
    {
        if (this.ImpersonationDepth > depth)
        {
            this.frames = this.frames[..(depth + 1)];
            this.Generation++;
        }
        this.SessionFrames = Math.Min(this.SessionFrames, this.ImpersonationDepth);
    }
}
