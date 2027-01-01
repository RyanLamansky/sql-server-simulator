using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses <c>CREATE USER name [{FOR | FROM} LOGIN name | WITHOUT LOGIN |
    /// WITH PASSWORD = '…' | …] [WITH DEFAULT_SCHEMA = name …]</c>, adding
    /// the principal to <see cref="Database.Principals"/> with the login it
    /// maps to and its default schema.
    /// </summary>
    /// <remarks>
    /// Returns true on success so the dispatch loop's match-when-success
    /// pattern fires; a name already taken raises Msg 15023 verbatim.
    /// </remarks>
    internal static bool TryParseCreateUser(ParserContext context)
    {
        context.MoveNextRequired();
        if (context.Token is not Name nameToken)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var name = nameToken.Value;
        context.MoveNextOptional();
        // With no source clause at all, the user maps to the login of its own
        // name, which has to exist (Msg 15007, probed 2026-09-30 against SQL
        // Server 2025).
        var bare = context.Token is not ReservedKeyword { Keyword: Keyword.For or Keyword.From }
            && !(context.Token is Name { Value: var sourceWord } && sourceWord.Equals("WITHOUT", StringComparison.OrdinalIgnoreCase));
        var (loginLink, withoutLogin) = ParseCreateUserSource(context);
        if (bare)
            loginLink = name;
        var options = ParsePrincipalWithOptions(context, CreateUserOptions);
        if (context.Batch.IsSkipping)
            return true;
        context.CurrentDatabase.RejectWriteWhenReadOnly();
        // CREATE USER (under ALTER ANY USER, db_accessadmin's) — Msg 15247
        // without it, db_ddladmin included (probed 2026-10-04 against SQL
        // Server 2025).
        if (!PermissionEnforcement.HoldsDatabasePermission(context.Batch, context.CurrentDatabase, "CREATE USER"))
            throw SimulatedSqlException.UserDoesNotHavePermission();
        // A database that isn't contained holds no password user, and a user
        // with a login authenticates through it (probed 2026-10-21 against
        // SQL Server 2025).
        if (options.Password)
        {
            throw bare ? SimulatedSqlException.PasswordUserOutsideContainedDatabase()
                : withoutLogin ? SimulatedSqlException.PasswordForUserWithoutLogin()
                : SimulatedSqlException.ParameterForNonAuthenticatingUser("PASSWORD");
        }
        if (options.Sid && !withoutLogin)
            throw SimulatedSqlException.SidForLoginMappedUser();
        LockNewPrincipal(context.Batch, context.CurrentDatabase.SecurityLocks, name, PermissionChecker.ClassDatabase, connects: true);
        // guest can't be mapped (Msg 15062); a bare CREATE USER's missing
        // login is reported ahead of a taken name (probed 2026-10-04 against
        // SQL Server 2025).
        if (BuiltInToken.Comparer.Equals(name, "guest"))
            throw SimulatedSqlException.GuestCannotBeMapped();
        if (bare && loginLink is not null && !context.Simulation.TryResolveServerPrincipalId(loginLink, out _) && !context.Simulation.Logins.ContainsKey(loginLink))
            throw SimulatedSqlException.NotAValidLogin(loginLink);
        // The state says what already holds the name and how the statement
        // was written: dbo 1, a WITHOUT LOGIN user over any other principal 6,
        // a login-mapped one 5 (probed 2026-09-30 and 2026-10-04).
        if (context.CurrentDatabase.Principals.TryGetValue(name, out var taken))
            throw SimulatedSqlException.PrincipalAlreadyExists(name, state: taken.PrincipalId == Database.DboPrincipalId ? (byte)1 : taken.PrincipalId == 0 || withoutLogin ? (byte)6 : (byte)5);
        // sa is a login a user can't be made for.
        if (loginLink is not null && BuiltInToken.Comparer.Equals(loginLink, "sa"))
            throw SimulatedSqlException.CannotUseSpecialPrincipal(loginLink);
        // A login the server doesn't know can't be mapped (probed 2026-09-29
        // against SQL Server 2025).
        if (loginLink is not null
            && !context.Simulation.TryResolveServerPrincipalId(loginLink, out _)
            && !context.Simulation.Logins.ContainsKey(loginLink))
        {
            throw SimulatedSqlException.NotAValidLogin(loginLink);
        }
        // The database owner's login is already here as dbo (probed 2026-09-27).
        if (loginLink is not null && context.CurrentDatabase.Collation.Equals(loginLink, context.CurrentDatabase.OwnerLoginName))
            throw SimulatedSqlException.LoginAlreadyHasAccount("dbo");
        // One user per login in a database (probed 2026-09-30).
        if (loginLink is not null
            && context.CurrentDatabase.Principals.EnumerateValues().FirstOrDefault(other => other.LoginName is { } linked && context.CurrentDatabase.Collation.Equals(linked, loginLink)) is { } linkedUser)
        {
            throw SimulatedSqlException.LoginAlreadyHasAccount(linkedUser.Name);
        }
        // A user of a database that isn't contained authenticates through its
        // login, if any, so it takes no language (probed 2026-10-21 against
        // SQL Server 2025).
        if (options.DefaultLanguage)
            throw SimulatedSqlException.ParameterForNonAuthenticatingUser("DEFAULT_LANGUAGE");
        var id = LockNewId(context.Batch, context.CurrentDatabase.SecurityLocks, context.CurrentDatabase.AllocatePrincipalId());
        StoreLogged(context.Batch, context.CurrentDatabase.Principals, name, new DatabasePrincipal(
            id, name, "S", "SQL_USER", isFixedRole: false, context.Batch.CurrentStatement.UtcNow,
            loginName: loginLink,
            securityIdentifierString: withoutLogin ? DeriveSyntheticUserSid(name) : null)
        {
            DefaultSchemaName = options.DefaultSchema,
            LoginPrincipalId = loginLink is not null && context.Simulation.TryResolveServerPrincipalId(loginLink, out var linkedId) ? linkedId : 0,
            LoginSid = loginLink is null ? null : LoginSid(context.Simulation, loginLink),
        });
        // CREATE USER auto-seeds a CONNECT grant (class 0 DATABASE, grantor dbo,
        // state G) — probe-confirmed against sys.database_permissions.
        EditLogged(context.Batch, context.CurrentDatabase.Permissions.Rows, rows => rows.Add(new DatabasePermission(
            PermissionChecker.ClassDatabase, majorId: 0, minorId: 0,
            granteePrincipalId: id, grantorPrincipalId: Database.DboPrincipalId,
            permission: Permission.Connect, state: PermissionState.Grant)));
        // Real emits no SchemaName for a principal event; ObjectType names the
        // user kind (the simulator models only the SQL flavor).
        RecordDdlEvent(context, "CREATE_USER", null, name, "SQL USER", principalElements: PrincipalEventElements(context.CurrentDatabase, context.CurrentDatabase.Principals[name]));
        return true;
    }

    /// <summary>
    /// Reads the modeled <c>CREATE USER</c> source clauses — <c>{FOR | FROM}
    /// LOGIN login</c> (stores the login link) and <c>WITHOUT LOGIN</c> (stores
    /// the synthetic-SID marker). Every other source form
    /// (<c>FROM EXTERNAL PROVIDER</c>, <c>FROM CERTIFICATE</c>, …) is left
    /// unconsumed, the cursor restored to the clause start, for the statement's
    /// trailing-token check to refuse. Cursor on entry: the first token after the user name.
    /// </summary>
    private static (string? LoginLink, bool WithoutLogin) ParseCreateUserSource(ParserContext context)
    {
        if (context.Token is ReservedKeyword { Keyword: Keyword.For or Keyword.From })
        {
            var checkpoint = context.SaveCheckpoint();
            context.MoveNextOptional();
            if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Login })
            {
                context.MoveNextRequired();
                if (context.Token is Name loginNameToken)
                {
                    context.MoveNextOptional();
                    return (loginNameToken.Value, false);
                }
            }
            context.RestoreCheckpoint(checkpoint);
            return (null, false);
        }
        if (context.Token is Name { Value: var word } && word.Equals("WITHOUT", StringComparison.OrdinalIgnoreCase))
        {
            var checkpoint = context.SaveCheckpoint();
            context.MoveNextOptional();
            if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Login })
            {
                context.MoveNextOptional();
                return (null, true);
            }
            context.RestoreCheckpoint(checkpoint);
        }
        return (null, false);
    }

    /// <summary>The <c>WITH</c> options a user's or role's statement takes, as flags.</summary>
    [Flags]
    private enum PrincipalOption
    {
        None = 0,
        AllowEncryptedValueModifications = 1,
        DefaultLanguage = 2,
        DefaultSchema = 4,
        Login = 8,
        Name = 16,
        Password = 32,
        Sid = 64,
    }

    /// <summary>The options <c>CREATE USER</c> takes.</summary>
    private const PrincipalOption CreateUserOptions = PrincipalOption.AllowEncryptedValueModifications | PrincipalOption.DefaultLanguage
        | PrincipalOption.DefaultSchema | PrincipalOption.Password | PrincipalOption.Sid;

    /// <summary>The options <c>ALTER USER</c> takes.</summary>
    private const PrincipalOption AlterUserOptions = PrincipalOption.AllowEncryptedValueModifications | PrincipalOption.DefaultLanguage
        | PrincipalOption.DefaultSchema | PrincipalOption.Login | PrincipalOption.Name | PrincipalOption.Password;

    /// <summary>A user's or role's <c>WITH</c> list as written.</summary>
    private struct PrincipalOptions
    {
        public string? DefaultSchema;

        /// <summary>The <c>DEFAULT_SCHEMA</c> word as written when its value is <c>NULL</c>, which <c>ALTER USER</c> refuses only as it runs.</summary>
        public string? NullSchemaOption;

        public string? NewName;

        public string? Login;

        public bool Password;

        public bool DefaultLanguage;

        public bool Sid;
    }

    /// <summary>
    /// Reads a user's or role's <c>WITH option = value [, …]</c> list, each
    /// option one <paramref name="takes"/> names, once: an option the
    /// statement doesn't take, or one given twice, is Msg 102 near the option
    /// or the second value (probed 2026-10-21 against SQL Server 2025).
    /// <c>ALTER USER</c>'s <c>DEFAULT_SCHEMA = NULL</c> parses
    /// (<see cref="PrincipalOptions.NullSchemaOption"/>); elsewhere it is a
    /// syntax error near <c>NULL</c>. No-op when the cursor isn't on
    /// <c>WITH</c>; otherwise the cursor ends on the first token past the list.
    /// </summary>
    private static PrincipalOptions ParsePrincipalWithOptions(ParserContext context, PrincipalOption takes)
    {
        var options = default(PrincipalOptions);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            return options;
        var given = PrincipalOption.None;
        do
        {
            if (context.GetNextRequired() is not StringToken optionToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            var option = PrincipalOptionNamed(optionToken.Span);
            if ((option & takes) == 0)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (context.GetNextRequired() is not Operator { Character: '=' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            var value = context.GetNextRequired();
            if ((given & option) != 0)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            given |= option;
            switch (option)
            {
                case PrincipalOption.AllowEncryptedValueModifications:
                    if (value is not (StringToken or ReservedKeyword))
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    break;
                case PrincipalOption.DefaultLanguage:
                    if (value is not (Name or Numeric))
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    options.DefaultLanguage = true;
                    break;
                case PrincipalOption.DefaultSchema:
                    if (value is ReservedKeyword { Keyword: Keyword.Null } && takes == AlterUserOptions)
                        options.NullSchemaOption = optionToken.Source.ToString();
                    else
                        options.DefaultSchema = value is Name schemaName ? schemaName.Value : throw SimulatedSqlException.SyntaxErrorNear(context);
                    break;
                case PrincipalOption.Login:
                    // A value that names nothing is the syntax error at LOGIN.
                    options.Login = value is Name loginName ? loginName.Value : throw SimulatedSqlException.SyntaxErrorNear(optionToken);
                    break;
                case PrincipalOption.Name:
                    options.NewName = value is Name nameValue ? nameValue.Value : throw SimulatedSqlException.SyntaxErrorNear(context);
                    break;
                case PrincipalOption.Password:
                    if (value is not Literal { Value.Type.Category: SqlTypeCategory.String })
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    options.Password = true;
                    // ALTER USER's OLD_PASSWORD follows its PASSWORD with no comma.
                    if (takes == AlterUserOptions)
                    {
                        var afterPassword = context.SaveCheckpoint();
                        if (context.GetNextOptional() is StringToken { Span: var next } && next.Equals("OLD_PASSWORD", StringComparison.OrdinalIgnoreCase))
                        {
                            if (context.GetNextRequired() is not Operator { Character: '=' })
                                throw SimulatedSqlException.SyntaxErrorNear(context);
                            if (context.GetNextRequired() is not Literal { Value.Type.Category: SqlTypeCategory.String })
                                throw SimulatedSqlException.SyntaxErrorNear(context);
                        }
                        else
                        {
                            context.RestoreCheckpoint(afterPassword);
                        }
                    }
                    break;
                case PrincipalOption.Sid:
                    // A SID that isn't a binary literal is the syntax error at SID.
                    if (value is not Literal { Value.Type: VarbinarySqlType })
                        throw SimulatedSqlException.SyntaxErrorNear(optionToken);
                    options.Sid = true;
                    break;
                default:
                    break;
            }
        }
        while (context.GetNextOptional() is Operator { Character: ',' });
        return options;
    }

    /// <summary>The <see cref="PrincipalOption"/> <paramref name="word"/> names, case aside, or <see cref="PrincipalOption.None"/>.</summary>
    private static PrincipalOption PrincipalOptionNamed(ReadOnlySpan<char> word)
    {
        Span<char> folded = stackalloc char[36];
        if (word.Length > folded.Length)
            return PrincipalOption.None;
        folded = folded[..word.ToUpperInvariant(folded)];
        return folded switch
        {
            "ALLOW_ENCRYPTED_VALUE_MODIFICATIONS" => PrincipalOption.AllowEncryptedValueModifications,
            "DEFAULT_LANGUAGE" => PrincipalOption.DefaultLanguage,
            "DEFAULT_SCHEMA" => PrincipalOption.DefaultSchema,
            "LOGIN" => PrincipalOption.Login,
            "NAME" => PrincipalOption.Name,
            "PASSWORD" => PrincipalOption.Password,
            "SID" => PrincipalOption.Sid,
            _ => PrincipalOption.None,
        };
    }

    /// <summary>
    /// Parses <c>ALTER USER name WITH option = value [, …]</c>: <c>NAME</c>
    /// renames the user and <c>DEFAULT_SCHEMA</c> sets its default schema; the
    /// other options are read and discarded. A user that doesn't exist is Msg
    /// 15151, and a name already taken Msg 15023 (probed 2026-09-25 against
    /// SQL Server 2025). Cursor on entry: <c>USER</c>.
    /// </summary>
    internal static bool TryParseAlterUser(ParserContext context)
    {
        if (context.GetNextRequired() is not Name userNameToken)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var userName = userNameToken.Value;
        context.MoveNextRequired();
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var options = ParsePrincipalWithOptions(context, AlterUserOptions);
        if (context.Batch.IsSkipping)
            return true;

        var database = context.CurrentDatabase;
        database.RejectWriteWhenReadOnly();
        LockChangedPrincipal(context.Batch, database, userName, options.NewName);
        if (!database.Principals.TryGetValue(userName, out var user)
            || user.TypeCode == "R"
            || !MayAlterUser(context.Batch, database, user, renames: options.NewName is not null, remaps: options.Login is not null))
        {
            throw SimulatedSqlException.CannotAlterUser(userName);
        }
        // dbo and guest refuse every option — a new name, a login, a default
        // schema (probed 2026-10-06 against SQL Server 2025) — but for guest's
        // default schema where guest may come in, as master's does in the tests
        // of Kotlin's Exposed.
        if (user.PrincipalId == Database.DboPrincipalId
            || (user.PrincipalId == Database.GuestPrincipalId && !(options is { NewName: null, Login: null, DefaultSchema: not null } && IsGuestAccessible(database))))
        {
            throw SimulatedSqlException.CannotAlterDatabaseOwnerUser(user.Name);
        }
        // DEFAULT_SCHEMA = NULL parses, and is refused as the statement runs
        // with a severity-16 Msg 102 naming the option (probed 2026-10-06
        // against SQL Server 2025).
        if (options.NullSchemaOption is { } nullSchemaOption)
            throw SimulatedSqlException.NullDefaultSchemaRefused(nullSchemaOption);
        if (options.DefaultLanguage)
            throw SimulatedSqlException.ParameterForNonAuthenticatingUser("DEFAULT_LANGUAGE");
        if (options.Password)
            throw SimulatedSqlException.ParameterForNonAuthenticatingUser("PASSWORD");
        if (options.Login is { } login)
            RequireRemappableLogin(context, user, login);
        RecordPrincipalUndo(context.Batch, database, user);
        if (options.NewName is { } newName)
            RenamePrincipal(database, user, newName);
        if (options.DefaultSchema is { } defaultSchema)
            user.DefaultSchemaName = defaultSchema;
        if (options.Login is { } remapped)
        {
            user.LoginName = remapped;
            user.LoginPrincipalId = context.Simulation.TryResolveServerPrincipalId(remapped, out var loginId) ? loginId : 0;
            user.LoginSid = LoginSid(context.Simulation, remapped);
        }
        RecordDdlEvent(context, "ALTER_USER", null, user.Name, "SQL USER", principalElements: PrincipalEventElements(database, database.Principals[user.Name]));
        return true;
    }

    /// <summary>
    /// Whether the caller may alter <paramref name="user"/>, by Microsoft's
    /// account of <c>ALTER USER</c>: a new name takes <c>ALTER ANY USER</c>, and
    /// <c>CONTROL</c> of the database where the user has it, another login
    /// <c>CONTROL</c>, and the rest <c>ALTER</c> on the user, or being that user.
    /// </summary>
    private static bool MayAlterUser(BatchContext batch, Database database, DatabasePrincipal user, bool renames, bool remaps)
    {
        var controls = PermissionEnforcement.HasDatabasePermission(batch, database, Permission.Control);
        return controls
            || (!remaps && (renames
                ? PermissionEnforcement.HoldsDatabasePermission(batch, database, "ALTER ANY USER")
                    && !PermissionChecker.IsGranted(database, user.PrincipalId, Permission.Control, PermissionChecker.ClassDatabase, 0, 0)
                : batch.Connection.Security.Effective.DatabasePrincipalId == user.PrincipalId
                    || PermissionEnforcement.HoldsPermission(batch, database, Permission.Alter, PermissionChecker.ClassDatabasePrincipal, user.PrincipalId, 0)));
    }

    /// <summary>
    /// Refuses <c>ALTER USER … WITH LOGIN = <paramref name="login"/></c> where
    /// real does (probed 2026-10-21 against SQL Server 2025): <c>sa</c> is Msg
    /// 15150 naming it, a user no login maps Msg 33016, a login the server
    /// doesn't have Msg 15401, and one another user of the database maps Msg
    /// 33018; naming the user's own login changes nothing.
    /// </summary>
    private static void RequireRemappableLogin(ParserContext context, DatabasePrincipal user, string login)
    {
        if (BuiltInToken.Comparer.Equals(login, "sa"))
            throw SimulatedSqlException.CannotAlterDatabaseOwnerUser(login, state: 5);
        if (user.LoginName is null)
            throw SimulatedSqlException.UserCannotBeRemapped();
        if (!context.Simulation.TryResolveServerPrincipalId(login, out _) && !context.Simulation.Logins.ContainsKey(login))
            throw SimulatedSqlException.WindowsPrincipalNotFound(login, level: 16, state: 2);
        var database = context.CurrentDatabase;
        foreach (var other in database.Principals.EnumerateValues())
        {
            if (!ReferenceEquals(other, user) && other.LoginName is { } linked && database.Collation.Equals(linked, login))
                throw SimulatedSqlException.LoginAlreadyMappedInDatabase(login);
        }
    }

    /// <summary>
    /// Moves <paramref name="principal"/> to <paramref name="newName"/> in the
    /// database's principal map; memberships and permissions key on its id, so
    /// they follow. A taken name is Msg 15023, state 7 renaming a user and 10
    /// a role (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    private static void RenamePrincipal(Database database, DatabasePrincipal principal, string newName)
    {
        if (database.Principals.ContainsKey(newName))
            throw SimulatedSqlException.PrincipalAlreadyExists(newName, state: principal.TypeCode == "R" ? (byte)10 : (byte)7);
        _ = database.Principals.TryRemove(principal.Name, out _);
        principal.Name = newName;
        database.Principals[newName] = principal;
    }

    /// <summary>
    /// Derives the deterministic <c>S-1-9-3-…</c> security-identifier string a
    /// <c>WITHOUT LOGIN</c> user reports through <c>SYSTEM_USER</c> and Msg 916.
    /// Real SQL Server assigns these users a random SID in the S-1-9 (SQL
    /// Server) authority; the simulator fills the four sub-authorities with a
    /// per-position-salted FNV-1a hash of the name so the same name always maps
    /// to the same string (the synthetic-identity precedent
    /// <see cref="BuiltInResources.DeriveLoginSid"/> uses for logins).
    /// </summary>
    private static string DeriveSyntheticUserSid(string name)
    {
        Span<uint> parts = stackalloc uint[4];
        for (var i = 0; i < parts.Length; i++)
        {
            var hash = Fnv1a32.Initial;
            hash.Mix(name);
            hash.Mix((byte)i);
            parts[i] = hash.Value;
        }
        return $"S-1-9-3-{parts[0]}-{parts[1]}-{parts[2]}-{parts[3]}";
    }

    /// <summary>
    /// Parses <c>CREATE ROLE name [AUTHORIZATION owner]</c>. Like
    /// <see cref="TryParseCreateUser"/>, only the role name + id land in
    /// the catalog, plus the owner the AUTHORIZATION clause names
    /// (<c>sys.database_principals.owning_principal_id</c>; an unknown one is
    /// Msg 15151's user wording, probed 2026-09-27). The post-create role is empty (no members) until
    /// <see cref="TryParseAlterRole"/> adds them.
    /// </summary>
    internal static bool TryParseCreateRole(ParserContext context)
    {
        context.MoveNextRequired();
        if (context.Token is not Name nameToken)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var name = nameToken.Value;
        string? ownerName = null;
        if (context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Authorization })
        {
            if (context.GetNextRequired() is not Name ownerToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            ownerName = ownerToken.Value;
            context.MoveNextOptional();
        }
        if (context.Batch.IsSkipping)
            return true;
        context.CurrentDatabase.RejectWriteWhenReadOnly();
        // CREATE ROLE (under ALTER ANY ROLE, db_securityadmin's) — Msg 15247
        // without it (probed 2026-10-04 against SQL Server 2025).
        if (!PermissionEnforcement.HoldsDatabasePermission(context.Batch, context.CurrentDatabase, "CREATE ROLE"))
            throw SimulatedSqlException.UserDoesNotHavePermission();
        LockNewPrincipal(context.Batch, context.CurrentDatabase.SecurityLocks, name, PermissionChecker.ClassDatabase, connects: false,
            ownerName is null ? null : () => PrincipalsNamed(context.Batch, context.CurrentDatabase, ownerName));
        if (context.CurrentDatabase.Principals.ContainsKey(name))
            throw SimulatedSqlException.PrincipalAlreadyExists(name, state: 8);
        // A role belongs to the principal that creates it unless
        // AUTHORIZATION names another (probed 2026-10-04 against SQL Server
        // 2025).
        var owner = context.Connection.Security.Effective.DatabasePrincipalId;
        if (ownerName is not null)
        {
            owner = TryTakePrincipal(context.Batch, context.CurrentDatabase, ownerName, out var ownerPrincipal)
                ? ownerPrincipal.PrincipalId
                : throw SimulatedSqlException.CannotFindUser(ownerName);
        }
        var id = LockNewId(context.Batch, context.CurrentDatabase.SecurityLocks, context.CurrentDatabase.AllocatePrincipalId());
        StoreLogged(context.Batch, context.CurrentDatabase.Principals, name, new DatabasePrincipal(
            id, name, "R", "DATABASE_ROLE", isFixedRole: false, context.Batch.CurrentStatement.UtcNow)
        {
            OwningPrincipalId = owner,
        });
        RecordDdlEvent(context, "CREATE_ROLE", null, name, "ROLE", principalElements: PrincipalEventElements(context.CurrentDatabase, context.CurrentDatabase.Principals[name]));
        return true;
    }

    /// <summary>
    /// Adds <paramref name="memberName"/> to, or drops it from,
    /// <paramref name="roleName"/> — the whole of <c>ALTER ROLE … ADD | DROP
    /// MEMBER</c> and of <c>sp_addrolemember</c> / <c>sp_droprolemember</c>,
    /// which real runs as that statement. The procedure differs only in how it
    /// words a member it can't find to add (Msg 15410 rather than 15151), and
    /// both raise <c>ADD_ROLE_MEMBER</c> / <c>DROP_ROLE_MEMBER</c> naming the
    /// member as the object (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    private static void ChangeRoleMembership(ParserContext context, string roleName, string memberName, bool isAdd, bool viaProcedure)
    {
        var database = context.CurrentDatabase;
        database.RejectWriteWhenReadOnly();
        LockMembership(context.Batch, database, roleName, memberName);
        // sp_addrolemember looks the member up itself before its inner ALTER
        // ROLE reads the role, so a missing member outranks a missing role
        // there (probed 2026-09-26 against SQL Server 2025).
        if (isAdd && viaProcedure && !TryTakePrincipal(context.Batch, database, memberName, out _))
            throw SimulatedSqlException.UserOrRoleDoesNotExist(memberName);
        // Membership changes need ALTER ANY ROLE (or ALTER / CONTROL on the
        // role, which the covering walk folds in). db_ddladmin does NOT
        // carry it — probe-confirmed, which is why ALTER ANY ROLE isn't in
        // the DDL category. Msg 15151 at state 2 for the denial, state 1 for
        // a name that isn't a role.
        // A name that is no role is state 1 whoever asks; the denial is state
        // 2, and the role's owner needs no grant (probed 2026-10-04 against
        // SQL Server 2025).
        if (!TryTakePrincipal(context.Batch, database, roleName, out var role) || role.TypeCode != "R")
            throw SimulatedSqlException.CannotAlterRole(roleName, state: 1);
        if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.Alter, PermissionChecker.ClassDatabasePrincipal, role.PrincipalId, 0))
            throw SimulatedSqlException.CannotAlterRole(roleName);
        if (role.PrincipalId == 0)
            throw SimulatedSqlException.PublicRoleMembershipFixed();
        if (!TryTakePrincipal(context.Batch, database, memberName, out var member))
        {
            throw isAdd && viaProcedure
                ? SimulatedSqlException.UserOrRoleDoesNotExist(memberName)
                : SimulatedSqlException.CannotChangeMembershipOfPrincipal(isAdd ? "add" : "drop", memberName);
        }
        // A fixed role's membership is db_owner's to change — ALTER ANY ROLE,
        // db_securityadmin's, reaches custom roles only; a missing member is
        // reported first (probed 2026-10-04 against SQL Server 2025).
        if (role.IsFixedRole && !context.Batch.Connection.Security.EffectiveIsDbo && PermissionEnforcement.Applies(context.Batch, database)
            && !PermissionChecker.IsOwner(database, context.Batch.Connection.Security.Effective.DatabasePrincipalId))
        {
            throw SimulatedSqlException.CannotAlterRole(roleName);
        }
        // dbo can't be a member of any role, nor a role of itself (both
        // probed 2026-09-25 against SQL Server 2025).
        if (isAdd && member.PrincipalId == Database.DboPrincipalId)
            throw SimulatedSqlException.CannotUseSpecialPrincipal(member.Name);
        // Nor through a cycle: a role already holding this one as a member,
        // however deep (probed 2026-10-04 against SQL Server 2025).
        if (isAdd && (member.PrincipalId == role.PrincipalId || (member.TypeCode == "R" && PermissionChecker.BuildPrincipalClosure(database, role.PrincipalId).Contains(member.PrincipalId))))
            throw SimulatedSqlException.RoleMemberOfItself();
        EditLogged(context.Batch, database.RoleMembers, members => ChangeMembership(members, isAdd, (role.PrincipalId, member.PrincipalId)));
        // Through sp_addrolemember / sp_droprolemember the event reports the
        // ALTER ROLE the procedure runs (probed 2026-10-21 against SQL Server
        // 2025).
        RecordDdlEvent(context, isAdd ? "ADD_ROLE_MEMBER" : "DROP_ROLE_MEMBER", null, member.Name, member.TypeCode == "R" ? "ROLE" : "SQL USER", roleName: role.Name,
            principalElements: PrincipalEventElements(database, member, asMember: true),
            systemProcedureText: viaProcedure ? $"alter role {QuoteName(roleName)} {(isAdd ? "add" : "drop")} member {QuoteName(memberName)}" : null);
    }

    /// <summary>
    /// <c>sp_addrolemember</c> / <c>sp_droprolemember</c>: the legacy spelling of
    /// <c>ALTER ROLE … ADD | DROP MEMBER</c>, with real's own signature — a
    /// missing argument is Msg 201, a third Msg 8144, an unknown name Msg 8145
    /// and a NULL one Msg 15004 (probed 2026-09-25 against SQL Server 2025).
    /// The membership change is the <c>ALTER ROLE</c> real runs as dynamic SQL,
    /// so its refusals close as that statement's, at line 1 of no procedure;
    /// <c>sp_addrolemember</c> runs it in a transaction of its own, rolled back
    /// ahead of its own Msg 15410, and a failure inside the caller's rolls the
    /// caller's back (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpRoleMember(BatchContext batch, bool isAdd)
    {
        var procLabel = isAdd ? "sp_addrolemember" : "sp_droprolemember";
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        string[] parameters = ["rolename", "membername"];
        var values = new SqlValue?[parameters.Length];
        string? unknownParameter = null;
        for (var i = 0; i < arguments.Count; i++)
        {
            var arg = arguments[i];
            if (arg.Name is null && i >= parameters.Length)
                throw SimulatedSqlException.TooManyArgumentsToFunction(procLabel);
            var slot = Array.FindIndex(parameters, p => BuiltInToken.Equals(arg.Name ?? parameters[i], p));
            if (slot < 0)
                unknownParameter ??= arg.Name;
            else
                values[slot] = arg.Value;
        }
        for (var i = 0; i < parameters.Length; i++)
        {
            if (values[i] is null)
                throw SimulatedSqlException.ProcedureExpectsParameter(procLabel, parameters[i]);
        }
        if (unknownParameter is not null)
            throw SimulatedSqlException.NotAParameterForProcedure(unknownParameter, procLabel);
        if (values[0]!.Value.IsNull || values[1]!.Value.IsNull)
            throw SimulatedSqlException.NameCannotBeNull();

        var change = Changed(batch, values[0]!.Value.CoerceTo(SqlType.SystemName).AsString, values[1]!.Value.CoerceTo(SqlType.SystemName).AsString, isAdd);
        foreach (var outcome in isAdd ? InProcedureTransaction(batch, change, rollsBackCallerTransaction: true) : change)
            yield return outcome;

        static IEnumerable<SimulatedStatementOutcome> Changed(BatchContext batch, string role, string member, bool isAdd)
        {
            try
            {
                ChangeRoleMembership(batch.Parser, role, member, isAdd, viaProcedure: true);
            }
            catch (SimulatedSqlException error) when (error.Number == 15410)
            {
                // The procedure's own check of the member, its RAISERROR.
                error.RaisedBySystemProcedure = true;
                throw;
            }
            catch (SimulatedSqlException error)
            {
                throw ProcedureStatementError(error);
            }
            yield break;
        }
    }

    /// <summary>
    /// Parses <c>ALTER ROLE name { ADD MEMBER name | DROP MEMBER name |
    /// WITH NAME = newname }</c>. ADD/DROP MEMBER mutates
    /// <see cref="Database.RoleMembers"/>; WITH NAME parse-and-discards
    /// (the simulator's principal dict is keyed by name so a rename
    /// requires care that AW doesn't need).
    /// </summary>
    internal static bool TryParseAlterRole(ParserContext context)
    {
        // Cursor on ROLE (caller has already matched ALTER + ROLE).
        context.MoveNextRequired();
        // PUBLIC is a reserved word the role name takes only bracketed; real's
        // parser recovers past it and reports the MEMBER after ADD / DROP too
        // (probed 2026-10-06 against SQL Server 2025).
        if (context.Token is ReservedKeyword { Keyword: Keyword.Public } publicWord)
        {
            var nearPublic = SimulatedSqlException.SyntaxErrorNearKeyword(publicWord);
            throw context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Add or Keyword.Drop }
                && context.GetNextOptional() is UnquotedString { Span: var member } memberWord && member.Equals("MEMBER", StringComparison.OrdinalIgnoreCase)
                ? SimulatedSqlException.Aggregate([nearPublic, SimulatedSqlException.SyntaxErrorNear(memberWord)])
                : nearPublic;
        }
        if (context.Token is not Name roleNameToken)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var roleName = roleNameToken.Value;
        context.MoveNextRequired();

        // Action: ADD MEMBER / DROP MEMBER / WITH NAME = ... ADD and DROP
        // are reserved keywords; MEMBER is a bare identifier (UnquotedString).
        if (context.Token is ReservedKeyword { Keyword: Keyword.Add or Keyword.Drop } addOrDrop)
        {
            var isAdd = addOrDrop.Keyword == Keyword.Add;
            context.MoveNextRequired();
            if (context.Token is not UnquotedString { Value: var memberWord }
                || !memberWord.Equals("MEMBER", StringComparison.OrdinalIgnoreCase))
            {
                throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            context.MoveNextRequired();
            if (context.Token is not Name memberNameToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            var memberName = memberNameToken.Value;
            context.MoveNextOptional();

            if (context.Batch.IsSkipping)
                return true;
            ChangeRoleMembership(context, roleName, memberName, isAdd, viaProcedure: false);
            return true;
        }

        // WITH NAME = newname renames the role; a taken name is Msg 15023.
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            var newName = ParsePrincipalWithOptions(context, PrincipalOption.Name).NewName;
            if (context.Batch.IsSkipping || newName is null)
                return true;
            context.CurrentDatabase.RejectWriteWhenReadOnly();
            LockChangedPrincipal(context.Batch, context.CurrentDatabase, roleName, newName);
            if (!context.CurrentDatabase.Principals.TryGetValue(roleName, out var renamed)
                || renamed.TypeCode != "R"
                || !PermissionEnforcement.HoldsPermission(context.Batch, context.CurrentDatabase, Permission.Alter, PermissionChecker.ClassDatabasePrincipal, renamed.PrincipalId, 0))
            {
                throw SimulatedSqlException.CannotAlterRole(roleName);
            }
            // A fixed role keeps its name (Msg 15150).
            if (renamed.IsFixedRole)
                throw SimulatedSqlException.CannotAlterFixedRole(roleName);
            RecordPrincipalUndo(context.Batch, context.CurrentDatabase, renamed);
            RenamePrincipal(context.CurrentDatabase, renamed, newName);
            RecordDdlEvent(context, "ALTER_ROLE", null, newName, "ROLE", principalElements: PrincipalEventElements(context.CurrentDatabase, context.CurrentDatabase.Principals[newName]));
            return true;
        }
        throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>
    /// Parses <c>DROP USER [IF EXISTS] name</c>. Routes to the per-database
    /// principal dict (rather than the per-schema object dict that the
    /// generic <c>DROP &lt;target&gt;</c> path handles).
    /// </summary>
    internal static bool TryParseDropUser(ParserContext context, bool isRole = false)
    {
        context.MoveNextRequired();
        var ifExists = false;
        if (context.Token is ReservedKeyword { Keyword: Keyword.If })
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Exists })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            ifExists = true;
            context.MoveNextRequired();
        }
        if (context.Token is not Name nameToken)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var name = nameToken.Value;
        context.MoveNextOptional();
        if (context.Batch.IsSkipping)
            return true;
        context.CurrentDatabase.RejectWriteWhenReadOnly();
        // DROP USER takes ALTER ANY USER (db_accessadmin's), DROP ROLE ALTER
        // ANY ROLE (or ALTER / CONTROL on the role); a principal without it
        // gets the not-found Msg 15151 (probed 2026-10-04 against SQL Server
        // 2025), DROP ROLE's at state 1 rather than ALTER ROLE's state 2.
        if (isRole)
        {
            // CONTROL on the role — its owner's — admits a drop too (probed
            // 2026-10-04 against SQL Server 2025).
            if (!PermissionEnforcement.HasDatabasePermission(context.Batch, context.CurrentDatabase, Permission.AlterAnyRole)
                && !(context.CurrentDatabase.Principals.TryGetValue(name, out var dropped) && dropped.TypeCode == "R"
                    && PermissionEnforcement.HoldsPermission(context.Batch, context.CurrentDatabase, Permission.Control, PermissionChecker.ClassDatabasePrincipal, dropped.PrincipalId, 0)))
            {
                throw SimulatedSqlException.CannotDropRole(name);
            }
        }
        else if (!PermissionEnforcement.HoldsDatabasePermission(context.Batch, context.CurrentDatabase, "ALTER ANY USER"))
        {
            throw SimulatedSqlException.CannotDropUser(name);
        }
        LockDroppedPrincipal(context.Batch, context.CurrentDatabase, name);
        // DROP USER and DROP ROLE each see only their own kind: a role named to
        // DROP USER, or a user to DROP ROLE, is as missing as any other name
        // (probed 2026-09-29 against SQL Server 2025).
        if (!context.CurrentDatabase.Principals.TryGetValue(name, out var removed) || removed.TypeCode == "R" != isRole || removed.TypeCode == "A")
        {
            return ifExists ? true : throw (isRole ? SimulatedSqlException.CannotDropRole(name) : SimulatedSqlException.CannotDropUser(name));
        }
        // dbo and the fixed roles can't be dropped (Msg 15150), nor guest
        // (Msg 15539) — probed 2026-10-04 against SQL Server 2025.
        if (removed.PrincipalId == Database.DboPrincipalId || removed.IsFixedRole)
            throw isRole ? SimulatedSqlException.CannotDropFixedRole(removed.Name) : SimulatedSqlException.CannotDropDatabaseOwnerUser(removed.Name);
        if (removed.PrincipalId == Database.GuestPrincipalId)
            throw SimulatedSqlException.GuestCannotBeDropped();
        // A role that still has members can't go, which is checked ahead of
        // what it owns (probed 2026-10-04 against SQL Server 2025); a user in
        // roles can, its memberships going with it.
        if (isRole && context.CurrentDatabase.RoleMembers.Exists(rm => rm.RoleId == removed.PrincipalId))
            throw SimulatedSqlException.RoleHasMembers();
        // A principal that still owns anything can't be dropped; the refusals
        // name neither the principal nor what it owns (probe-confirmed).
        Ownership.RejectDropOfOwner(context.CurrentDatabase, removed.PrincipalId);
        RejectDropOfGrantor(context.CurrentDatabase, removed.PrincipalId);
        // Nor can one a module runs as — the OWNER sentinel names no principal.
        foreach (var (_, schema) in context.CurrentDatabase.Schemas)
        {
            foreach (var obj in schema.SchemaObjects())
            {
                if (obj.ExecuteAsPrincipalId == removed.PrincipalId)
                    throw SimulatedSqlException.PrincipalIsExecutionContext();
            }
        }
        RemovePrincipal(context.Batch, context.CurrentDatabase, removed);
        RecordDdlEvent(context, isRole ? "DROP_ROLE" : "DROP_USER", null, name, isRole ? "ROLE" : "SQL USER", principalElements: PrincipalEventElements(context.CurrentDatabase, removed, dropped: true));
        return true;
    }

    /// <summary>Removes <paramref name="principal"/>, its role memberships and the permissions it held or that were granted on it.</summary>
    private static void RemovePrincipal(BatchContext batch, Database database, DatabasePrincipal principal)
    {
        var id = principal.PrincipalId;
        StoreLogged(batch, database.Principals, principal.Name, null);
        EditLogged(batch, database.RoleMembers, members => members.RemoveAll(m => m.RoleId == id || m.MemberId == id));
        EditLogged(batch, database.Permissions.Rows, rows => rows.RemoveAll(p =>
            p.GranteePrincipalId == id || (p.Class == PermissionChecker.ClassDatabasePrincipal && p.MajorId == id)));
    }

    /// <summary>Adds <paramref name="membership"/> to a list that doesn't hold it, or removes it.</summary>
    private static void ChangeMembership(List<(int RoleId, int MemberId)> members, bool isAdd, (int RoleId, int MemberId) membership)
    {
        if (!isAdd)
            _ = members.Remove(membership);
        else if (!members.Contains(membership))
            members.Add(membership);
    }

    /// <summary>
    /// Refuses to drop a principal that granted or denied a permission, the
    /// ones recorded on itself included: a user or application role owns
    /// itself, so a grant on it records it as the grantor (probed 2026-10-04
    /// and 2026-10-17 against SQL Server 2025: <c>GRANT ALTER ON USER::u3 TO
    /// u</c> leaves <c>DROP USER u3</c> Msg 15284).
    /// </summary>
    internal static void RejectDropOfGrantor(Database database, int principalId)
    {
        if (database.Permissions.Exists(p => p.GrantorPrincipalId == principalId && p.GranteePrincipalId != principalId))
            throw SimulatedSqlException.PrincipalHasGrantedPermissions();
    }

    /// <summary>
    /// Parses <c>DROP ROLE [IF EXISTS] name</c>. Same shape as
    /// <see cref="TryParseDropUser"/>; the principal dict is shared.
    /// </summary>
    internal static bool TryParseDropRole(ParserContext context) => TryParseDropUser(context, isRole: true);
}
