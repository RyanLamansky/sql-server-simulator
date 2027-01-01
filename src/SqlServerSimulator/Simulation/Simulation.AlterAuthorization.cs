using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses <c>ALTER AUTHORIZATION ON [&lt;class&gt;::]&lt;entity&gt; TO
    /// {&lt;principal&gt; | SCHEMA OWNER}</c>; the cursor is on
    /// <c>AUTHORIZATION</c>. The modeled classes are <c>OBJECT</c> (the
    /// default), <c>SCHEMA</c>, <c>TYPE</c>, <c>XML SCHEMA COLLECTION</c>,
    /// <c>FULLTEXT CATALOG</c>, <c>ROLE</c>, <c>ASSEMBLY</c>, the three key
    /// classes, the five Service Broker classes and <c>DATABASE</c>;
    /// <c>USER</c>, <c>APPLICATION ROLE</c> and <c>LOGIN</c> carry no owner
    /// (Msg 15344), the classes with nothing to name here — a stoplist, a
    /// search property list, an availability group, a database scoped
    /// credential — are Msg 15151, and a class word real doesn't know is Msg
    /// 102 near it as the batch compiles.
    /// </summary>
    /// <remarks>
    /// Real's order, probed 2026-09-27 against SQL Server 2025: the entity
    /// resolves first (a missing one, or one the caller holds no
    /// <c>TAKE OWNERSHIP</c> on, is Msg 15151 naming it), then the new owner (an
    /// unknown name is the "user" wording, <c>sys</c> / <c>INFORMATION_SCHEMA</c>
    /// the "principal" wording at state 2, and one the caller may not
    /// impersonate the "principal" wording at state 1). A change of effective
    /// owner drops every permission granted on the securable; naming the owner
    /// it already has keeps them. Every change rolls back with the transaction.
    /// </remarks>
    private static bool TryParseAlterAuthorization(ParserContext context)
    {
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.On })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        var securableClass = ParseAuthorizationClass(context, AuthorizationClasses);
        var entityName = BatchContext.ParseObjectName(context);
        // Every class but an object, a type and an XML schema collection names
        // its entity in one part: a dotted name is never found, and the
        // refusal quotes it whole (probed 2026-10-16 against SQL Server 2025).
        var entity = entityName.Count == 1 ? entityName.Leaf : entityName.ToString();
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.To })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        string? ownerName;
        switch (context.GetNextRequired())
        {
            case ReservedKeyword { Keyword: Keyword.Schema }:
                if (context.GetNextRequired() is not Name { Value: var ownerWord } || !BuiltInToken.Equals(ownerWord, "OWNER"))
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                ownerName = null;
                break;
            case Name name:
                ownerName = name.Value;
                break;
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        context.MoveNextOptional();
        // One owner only: real stops at the comma (Msg 102 near ',').
        if (context.Token is Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        if (context.Batch.IsSkipping)
            return true;

        // The owner to be stays. The rest lock it with the owner so far, or for
        // a role with the role, and one of the server's things is the server's.
        if (securableClass is not ("ASYMMETRIC KEY" or "CERTIFICATE" or "DATABASE" or "DATABASE SCOPED CREDENTIAL" or "ENDPOINT"
            or "OBJECT" or "ROLE" or "SCHEMA" or "SERVER ROLE" or "SYMMETRIC KEY" or "TYPE"))
        {
            LockOwner(context.Batch, context.CurrentDatabase, ownerName);
        }
        switch (securableClass)
        {
            case "APPLICATION ROLE":
                throw SimulatedSqlException.OwnershipChangeNotSupported("application role");
            case "ASSEMBLY":
                ChangeAssemblyOwner(context, entity, ownerName);
                break;
            case "ASYMMETRIC KEY":
                ChangeKeyOwner(context, entityName.Leaf, ownerName, PermissionChecker.ClassAsymmetricKey);
                break;
            case "DATABASE SCOPED CREDENTIAL":
                ChangeScopedCredentialOwner(context, entityName.Leaf, ownerName);
                break;
            case "AVAILABILITY GROUP" or "SEARCH PROPERTY LIST":
                // Neither exists here, so every name is missing.
                throw SimulatedSqlException.CannotFindSecurable(ClassKind(securableClass), entity);
            case "CERTIFICATE":
                ChangeKeyOwner(context, entityName.Leaf, ownerName, PermissionChecker.ClassCertificate);
                break;
            case "CONTRACT" or "MESSAGE TYPE" or "REMOTE SERVICE BINDING" or "ROUTE" or "SERVICE":
                ChangeBrokerObjectOwner(context, securableClass, entity, ownerName);
                break;
            case "DATABASE":
                ChangeDatabaseOwner(context, entity, ownerName);
                break;
            case "ENDPOINT":
                ChangeEndpointOwner(context, entity, ownerName);
                break;
            case "FULLTEXT CATALOG":
                ChangeFullTextCatalogOwner(context, entity, ownerName);
                break;
            case "FULLTEXT STOPLIST":
                ChangeFullTextStoplistOwner(context, entity, ownerName);
                break;
            case "LOGIN":
                throw SimulatedSqlException.OwnershipChangeNotSupported("login");
            case "OBJECT":
                ChangeObjectOwner(context, entityName, ownerName);
                break;
            case "ROLE":
                ChangeRoleOwner(context, entity, ownerName);
                break;
            case "SCHEMA":
                ChangeSchemaOwner(context, entity, ownerName);
                break;
            case "SERVER ROLE":
                ChangeServerRoleOwner(context, entity, ownerName);
                break;
            case "SYMMETRIC KEY":
                ChangeKeyOwner(context, entityName.Leaf, ownerName, PermissionChecker.ClassSymmetricKey);
                break;
            case "TYPE":
                ChangeTypeOwner(context, entityName, ownerName);
                break;
            case "USER":
                throw SimulatedSqlException.OwnershipChangeNotSupported("user");
            case "XML SCHEMA COLLECTION":
                ChangeXmlSchemaCollectionOwner(context, entityName, ownerName);
                break;
        }
        return true;
    }

    /// <summary>
    /// Reads an optional <c>&lt;class&gt; ::</c> prefix — one to three words
    /// followed by two adjacent <c>:</c> operators — leaving the cursor on the
    /// entity name. Answers the upper-cased words joined by single spaces, or
    /// <c>OBJECT</c> when there's no prefix; a class outside
    /// <paramref name="accepted"/>, when the statement names its classes, is
    /// Msg 102 near its first word (probed 2026-10-16 against SQL Server 2025
    /// for <c>ALTER AUTHORIZATION</c>: <c>EXTERNAL DATA SOURCE::</c> is
    /// refused near <c>external</c>).
    /// </summary>
    private static string ParseAuthorizationClass(ParserContext context, string[]? accepted = null)
    {
        var checkpoint = context.SaveCheckpoint();
        var words = new List<string>(3);
        string? firstWord = null;
        while (words.Count < 3 && ClassWord(context.Token) is { } word)
        {
            firstWord ??= context.Token!.ToString();
            words.Add(word);
            if (!context.MoveNext())
                break;
            if (context.Token is Operator { Character: ':' })
            {
                if (context.GetNextRequired() is not Operator { Character: ':' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.MoveNextRequired();
                var securableClass = string.Join(' ', words);
                return accepted is null || Array.IndexOf(accepted, securableClass) >= 0
                    ? securableClass
                    : throw SimulatedSqlException.SyntaxErrorNearText(firstWord);
            }
        }
        context.RestoreCheckpoint(checkpoint);
        return "OBJECT";

        static string? ClassWord(Token? token) => token switch
        {
            ReservedKeyword keyword => keyword.Keyword.ToString().ToUpperInvariant(),
            UnquotedString word => word.Value.ToUpperInvariant(),
            _ => null,
        };
    }

    /// <summary>The class words <c>ALTER AUTHORIZATION</c>'s grammar takes before <c>::</c>.</summary>
    private static readonly string[] AuthorizationClasses =
    [
        "APPLICATION ROLE", "ASSEMBLY", "ASYMMETRIC KEY", "AVAILABILITY GROUP", "CERTIFICATE", "CONTRACT", "DATABASE",
        "DATABASE SCOPED CREDENTIAL", "ENDPOINT", "FULLTEXT CATALOG", "FULLTEXT STOPLIST", "LOGIN", "MESSAGE TYPE", "OBJECT",
        "REMOTE SERVICE BINDING", "ROLE", "ROUTE", "SCHEMA", "SEARCH PROPERTY LIST", "SERVER ROLE", "SERVICE", "SYMMETRIC KEY",
        "TYPE", "USER", "XML SCHEMA COLLECTION",
    ];

    /// <summary>The words a refusal names a class's entity by — its class words, lowercase.</summary>
    private static string ClassKind(string securableClass) => securableClass switch
    {
        "AVAILABILITY GROUP" => "availability group",
        "CONTRACT" => "contract",
        "DATABASE SCOPED CREDENTIAL" => "database scoped credential",
        "FULLTEXT STOPLIST" => "fulltext stoplist",
        "MESSAGE TYPE" => "message type",
        "REMOTE SERVICE BINDING" => "remote service binding",
        "ROUTE" => "route",
        "SEARCH PROPERTY LIST" => "search property list",
        _ => "service",
    };

    /// <summary>
    /// Resolves the new owner of a database-scoped securable to its principal
    /// id, or null for <c>SCHEMA OWNER</c> where <paramref name="acceptsSchemaOwner"/>
    /// allows it; checks the caller may name that owner.
    /// </summary>
    private static int? ResolveNewOwner(ParserContext context, Database database, string? ownerName, bool acceptsSchemaOwner)
    {
        if (ownerName is null)
        {
            return acceptsSchemaOwner ? null : throw SimulatedSqlException.CannotFindUser("SCHEMA OWNER");
        }
        if (!TryTakePrincipal(context.Batch, database, ownerName, out var owner))
            throw SimulatedSqlException.CannotFindUser(ownerName);
        if (owner.PrincipalId is Database.InformationSchemaPrincipalId or Database.SysPrincipalId)
            throw SimulatedSqlException.CannotFindSecurable("principal", ownerName, state: 2);
        if (!PermissionEnforcement.MayActAs(context.Batch, database, owner.PrincipalId))
            throw SimulatedSqlException.CannotFindSecurable("principal", ownerName);
        return owner.PrincipalId;
    }

    /// <summary>
    /// Msg 15151 for a new owner no principal answers to, which real reports
    /// once the securable resolves and ahead of the caller's missing
    /// <c>TAKE OWNERSHIP</c> on it (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    private static void RejectUnknownNewOwner(Database database, string? ownerName)
    {
        if (ownerName is not null && !database.Principals.ContainsKey(ownerName))
            throw SimulatedSqlException.CannotFindUser(ownerName);
    }

    /// <summary>
    /// Drops every permission row on the securable a completed ownership change
    /// moved to a new owner, or that is gone. Locked before it is seen that
    /// there are none: another session's uncommitted statement may have taken
    /// them, and give them back.
    /// </summary>
    private static void DropSecurablePermissions(ParserContext context, Database database, byte securableClass, int majorId)
    {
        LockSecurableOwner(context.Batch, database, securableClass, majorId);
        if (!database.Permissions.Exists(row => row.Class == securableClass && row.MajorId == majorId))
            return;
        LockSecurable(context.Batch, database.SecurityLocks, securableClass, majorId);
        EditLogged(context.Batch, database.Permissions.Rows, rows => rows.RemoveAll(row => row.Class == securableClass && row.MajorId == majorId));
    }

    private static void ChangeObjectOwner(ParserContext context, MultiPartName name, string? ownerName)
    {
        var batch = context.Batch;
        var database = context.CurrentDatabase;
        if (name.Leaf.StartsWith('#'))
        {
            if (batch.TryResolveTable(name, out _))
                throw SimulatedSqlException.OwnershipChangeNotSupported("object");
            throw SimulatedSqlException.CannotFindObject(name.Leaf);
        }
        // A three-part name is never found, even naming the current database.
        if (name.Count > 2 || !batch.TryResolveSchema(name, out var schema))
            throw SimulatedSqlException.CannotFindObject(name.Leaf);
        if (!schema.TryFindInSharedNamespace(name.Leaf, out var target))
        {
            throw schema.HasConstraintNamed(name.Leaf)
                ? SimulatedSqlException.OwnerFollowsParentObject()
                : SimulatedSqlException.CannotFindObject(name.Leaf);
        }
        if (target is Trigger)
            throw SimulatedSqlException.OwnerFollowsParentObject();
        LockHolders(batch, database, PermissionChecker.ClassObject, target.ObjectId, target.OwnerPrincipalId, ownerName);
        batch.HoldSchema(schema);
        RejectUnknownNewOwner(database, ownerName);
        if (!PermissionEnforcement.HoldsPermission(batch, database, Permission.TakeOwnership, PermissionChecker.ClassObject, target.ObjectId, target.SchemaId))
            throw SimulatedSqlException.CannotFindObject(name.Leaf);
        database.RejectWriteWhenReadOnly();
        var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: true);

        // Its owner is read with the object locked: another session's change of
        // it may have been waited for, and rolled back.
        int? previous;
        do
        {
            previous = target.OwnerPrincipalId;
            KeepOwner(batch, database, previous);
            batch.AcquireTransactionLock(target.SchemaLock, LockMode.SchemaModification);
        }
        while (target.OwnerPrincipalId != previous);
        if (!schema.TryFindInSharedNamespace(name.Leaf, out var standing) || !ReferenceEquals(standing, target))
            throw SimulatedSqlException.CannotFindObject(name.Leaf);
        var previousEffective = Ownership.EffectiveOwnerId(database, target);
        target.OwnerPrincipalId = newOwner;
        RecordDdlUndo(context, () => target.OwnerPrincipalId = previous);
        var effective = Ownership.EffectiveOwnerId(database, target);
        if (effective != previousEffective)
            DropSecurablePermissions(context, database, PermissionChecker.ClassObject, target.ObjectId);
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", schema.Name, target.Name, AuthorizationObjectType(target),
            ownerName: Ownership.PrincipalName(database, effective));
    }

    /// <summary>The <c>ObjectType</c> an <c>ALTER_AUTHORIZATION_DATABASE</c> event reports for an object.</summary>
    private static string AuthorizationObjectType(SchemaObject target) => target switch
    {
        HeapTable => "TABLE",
        View => "VIEW",
        Procedure => "PROCEDURE",
        UserDefinedFunction => "FUNCTION",
        Sequence => "SEQUENCE",
        Synonym => "SYNONYM",
        RuleObject => "RULE",
        SecurityPolicy => "SECURITY POLICY",
        // Probed 2026-10-16 against SQL Server 2025, for this event and GRANT_DATABASE alike.
        ServiceQueue => "SERVICE QUEUE",
        _ => "DEFAULT",
    };

    private static void ChangeSchemaOwner(ParserContext context, string schemaName, string? ownerName)
    {
        var database = context.CurrentDatabase;
        var fixedRoleSchemaId = 0;
        foreach (var (roleId, roleName) in Database.FixedDatabaseRoles)
        {
            if (database.Collation.Equals(roleName, schemaName))
                fixedRoleSchemaId = roleId;
        }
        Schema? schema = null;
        if (fixedRoleSchemaId == 0)
        {
            if (!LockSchema(context.Batch, database, schemaName, namesChange: false, out schema, ownerName))
                throw SimulatedSqlException.CannotFindSecurable("schema", schemaName);
            if (schema.SchemaId is Database.DboSchemaId or Database.GuestSchemaId or Database.InformationSchemaId or Database.SysSchemaId)
                throw SimulatedSqlException.CannotAlterFixedSchema(schema.Name);
        }
        // A fixed role's schema is made only once something is put in it.
        if (schema is null)
            LockHolders(context.Batch, database, PermissionChecker.ClassSchema, fixedRoleSchemaId, Ownership.SchemaOwnerId(database, fixedRoleSchemaId), ownerName);
        var schemaId = schema?.SchemaId ?? fixedRoleSchemaId;
        RejectUnknownNewOwner(database, ownerName);
        if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, PermissionChecker.ClassSchema, schemaId, 0))
            throw SimulatedSqlException.CannotFindSecurable("schema", schemaName);
        database.RejectWriteWhenReadOnly();
        var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: false)!.Value;

        var previous = Ownership.SchemaOwnerId(database, schemaId);
        if (schema is not null)
        {
            schema.PrincipalId = newOwner;
            RecordDdlUndo(context, () => schema.PrincipalId = previous);
        }
        else
        {
            var hadEntry = database.FixedRoleSchemaOwners.TryGetValue(schemaId, out var moved);
            database.FixedRoleSchemaOwners[schemaId] = newOwner;
            RecordDdlUndo(context, () =>
            {
                if (hadEntry)
                    database.FixedRoleSchemaOwners[schemaId] = moved;
                else
                    _ = database.FixedRoleSchemaOwners.TryRemove(schemaId, out _);
            });
        }
        if (previous != newOwner)
            DropSecurablePermissions(context, database, PermissionChecker.ClassSchema, schemaId);
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", "", schema?.Name ?? schemaName, "SCHEMA", ownerName: ownerName);
    }

    private static void ChangeTypeOwner(ParserContext context, MultiPartName name, string? ownerName)
    {
        var database = context.CurrentDatabase;
        if (name.Count == 1 && IsSystemTypeName(name.Leaf))
            throw SimulatedSqlException.UserDoesNotHavePermission();
        if (name.Count <= 2 && context.Batch.TryResolveSchemaToChange(name, types: true, out var changing))
        {
            while (true)
            {
                var (type, former) = OwnerOfType(changing, name.Leaf);
                LockHolders(context.Batch, database, PermissionChecker.ClassType, type, former, ownerName);
                context.Batch.LockDefinitionName(changing, name.Leaf, types: true);
                if (OwnerOfType(changing, name.Leaf) == (type, former))
                    break;
                context.Batch.ReleaseDefinitionName(changing, name.Leaf, types: true);
            }
        }
        if (name.Count > 2 || !context.Batch.TryResolveCallerTypeSchema(name, out var schema))
            throw SimulatedSqlException.CannotFindType(name.Leaf);
        _ = schema.TableTypes.TryGetValue(name.Leaf, out var tableType);
        _ = schema.AliasTypes.TryGetValue(name.Leaf, out var aliasType);
        if (tableType is null && aliasType is null)
            throw SimulatedSqlException.CannotFindType(name.Leaf);
        var typeId = tableType?.UserTypeId ?? aliasType!.UserTypeId;
        LockSecurableOwner(context.Batch, database, PermissionChecker.ClassType, typeId);
        RejectUnknownNewOwner(database, ownerName);
        if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, PermissionChecker.ClassType, typeId, schema.SchemaId))
            throw SimulatedSqlException.CannotFindType(name.Leaf);
        database.RejectWriteWhenReadOnly();
        var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: true);
        var schemaOwner = Ownership.SchemaOwnerId(database, schema.SchemaId);
        int? previousOwner;
        if (tableType is not null)
        {
            var previous = previousOwner = tableType.OwnerPrincipalId;
            tableType.OwnerPrincipalId = newOwner;
            RecordDdlUndo(context, () => tableType.OwnerPrincipalId = previous);
        }
        else
        {
            var previous = previousOwner = aliasType!.OwnerPrincipalId;
            aliasType.OwnerPrincipalId = newOwner;
            RecordDdlUndo(context, () => aliasType.OwnerPrincipalId = previous);
        }
        // A change of effective owner drops the grants on the type (probed
        // 2026-09-29 against SQL Server 2025, as for an object).
        if ((previousOwner ?? schemaOwner) != (newOwner ?? schemaOwner))
            DropSecurablePermissions(context, database, PermissionChecker.ClassType, typeId);
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", schema.Name, name.Leaf, "TYPE",
            ownerName: Ownership.PrincipalName(database, newOwner ?? schema.PrincipalId));
    }

    /// <summary>The id and explicit owner of the type <paramref name="name"/> names in <paramref name="schema"/>, 0 and null when it names none.</summary>
    private static (int Id, int? Owner) OwnerOfType(Schema schema, string name) =>
        schema.TableTypes.TryGetValue(name, out var tableType) ? (tableType.UserTypeId, tableType.OwnerPrincipalId)
            : schema.AliasTypes.TryGetValue(name, out var aliasType) ? (aliasType.UserTypeId, aliasType.OwnerPrincipalId)
            : (0, null);

    /// <summary>Whether <paramref name="name"/> is a system type's name — <c>ALTER AUTHORIZATION ON TYPE::int</c> is Msg 15247.</summary>
    private static bool IsSystemTypeName(string name)
    {
        foreach (var row in BuiltInResources.SystypesRowData)
        {
            if (BuiltInToken.Equals((string)row[0]!, name))
                return true;
        }
        return false;
    }

    private static void ChangeXmlSchemaCollectionOwner(ParserContext context, MultiPartName name, string? ownerName)
    {
        var database = context.CurrentDatabase;
        if (name.Count > 2 || !context.Batch.TryResolveXmlSchemaCollectionSchema(name, out var schema)
            || !schema.XmlSchemaCollections.TryGetValue(name.Leaf, out var collection))
        {
            throw SimulatedSqlException.CannotFindXmlSchemaCollection(name.Leaf);
        }
        RejectUnknownNewOwner(database, ownerName);
        if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, PermissionChecker.ClassXmlSchemaCollection, collection.Id, schema.SchemaId))
            throw SimulatedSqlException.CannotFindXmlSchemaCollection(name.Leaf);
        database.RejectWriteWhenReadOnly();
        var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: true);
        var previous = collection.PrincipalId;
        collection.PrincipalId = newOwner;
        RecordDdlUndo(context, () => collection.PrincipalId = previous);
        var collectionSchemaOwner = Ownership.SchemaOwnerId(database, schema.SchemaId);
        if ((previous ?? collectionSchemaOwner) != (newOwner ?? collectionSchemaOwner))
            DropSecurablePermissions(context, database, PermissionChecker.ClassXmlSchemaCollection, collection.Id);
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", schema.Name, collection.Name, "XML SCHEMA COLLECTION",
            ownerName: Ownership.PrincipalName(database, newOwner ?? schema.PrincipalId));
    }

    private static void ChangeRoleOwner(ParserContext context, string roleName, string? ownerName)
    {
        var database = context.CurrentDatabase;
        LockChangedPrincipal(context.Batch, database, roleName, owner: ownerName);
        if (!database.Principals.TryGetValue(roleName, out var role) || role.TypeCode != "R")
            throw SimulatedSqlException.CannotFindSecurable("role", roleName);
        RejectUnknownNewOwner(database, ownerName);
        if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, PermissionChecker.ClassDatabasePrincipal, role.PrincipalId, 0))
            throw SimulatedSqlException.CannotFindSecurable("role", roleName);
        database.RejectWriteWhenReadOnly();
        var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: false)!.Value;
        var previous = role.OwningPrincipalId;
        role.OwningPrincipalId = newOwner;
        RecordDdlUndo(context, () => role.OwningPrincipalId = previous);
        if (previous != newOwner)
            DropSecurablePermissions(context, database, PermissionChecker.ClassDatabasePrincipal, role.PrincipalId);
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", null, role.Name, "ROLE", ownerName: ownerName);
    }

    private static void ChangeFullTextStoplistOwner(ParserContext context, string stoplistName, string? ownerName)
    {
        var database = context.CurrentDatabase;
        if (!database.FullTextStoplists.TryGetValue(stoplistName, out var stoplist))
            throw SimulatedSqlException.CannotFindSecurable("fulltext stoplist", stoplistName);
        RejectUnknownNewOwner(database, ownerName);
        if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, PermissionChecker.ClassFulltextStoplist, stoplist.Id, 0))
            throw SimulatedSqlException.CannotFindSecurable("fulltext stoplist", stoplistName);
        database.RejectWriteWhenReadOnly();
        var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: false)!.Value;
        var previous = stoplist.PrincipalId;
        stoplist.PrincipalId = newOwner;
        RecordDdlUndo(context, () => stoplist.PrincipalId = previous);
        if (previous != newOwner)
            DropSecurablePermissions(context, database, PermissionChecker.ClassFulltextStoplist, stoplist.Id);
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", "", stoplist.Name, "FULLTEXT STOPLIST", ownerName: ownerName);
    }

    private static void ChangeFullTextCatalogOwner(ParserContext context, string catalogName, string? ownerName)
    {
        var database = context.CurrentDatabase;
        if (!database.FullTextCatalogs.TryGetValue(catalogName, out var catalog))
            throw SimulatedSqlException.CannotFindSecurable("fulltext catalog", catalogName);
        RejectUnknownNewOwner(database, ownerName);
        if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, PermissionChecker.ClassFulltextCatalog, catalog.Id, 0))
            throw SimulatedSqlException.CannotFindSecurable("fulltext catalog", catalogName);
        database.RejectWriteWhenReadOnly();
        var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: false)!.Value;
        var previous = catalog.PrincipalId;
        catalog.PrincipalId = newOwner;
        RecordDdlUndo(context, () => catalog.PrincipalId = previous);
        if (previous != newOwner)
            DropSecurablePermissions(context, database, PermissionChecker.ClassFulltextCatalog, catalog.Id);
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", "", catalog.Name, "FULLTEXT CATALOG", ownerName: ownerName);
    }

    /// <summary>
    /// <c>ALTER AUTHORIZATION ON SERVER ROLE::name</c>: the role and the new
    /// owner, a login or a role, are each Msg 15151 when missing, and the
    /// session needs <c>TAKE OWNERSHIP</c> of the role (probed 2026-10-21
    /// against SQL Server 2025). A fixed role's owner real can't change — the
    /// attempt ended the probing session — so it isn't modeled.
    /// </summary>
    private static void ChangeServerRoleOwner(ParserContext context, string name, string? ownerName)
    {
        var simulation = context.Connection.Simulation;
        if (!simulation.TryResolveServerRole(name, out var roleId, out var isFixed))
            throw SimulatedSqlException.CannotFindSecurable("server role", name);
        if (isFixed)
            throw new NotSupportedException("ALTER AUTHORIZATION on a fixed server role is not modeled: SQL Server 2025 ends the session.");
        if (ownerName is null || !simulation.TryResolveServerPrincipalId(ownerName, out var ownerId))
            throw SimulatedSqlException.CannotFindSecurable("principal", ownerName ?? "SCHEMA OWNER");
        var effective = context.Connection.Security.Effective;
        if (!simulation.SessionHoldsServerPermission(context.Connection, Permission.ControlServer)
            && (effective.IsDatabaseScoped || !simulation.HoldsServerPrincipalPermission(effective.LoginName, roleId, Permission.TakeOwnership, Permission.ControlServer)))
        {
            throw SimulatedSqlException.CannotFindSecurable("server role", name);
        }
        simulation.LockServerPrincipal(context.Batch, name, dropped: false, owner: ownerName);
        if (!simulation.ServerRoles.TryGetValue(name, out var owned))
            throw SimulatedSqlException.CannotFindSecurable("server role", name);
        if (!simulation.TryTakeServerPrincipal(context.Batch, ownerName, out ownerId))
            throw SimulatedSqlException.CannotFindSecurable("principal", ownerName);
        StoreLogged(context.Batch, simulation.ServerRoles, name, owned.WithOwner(ownerId));
        // What was granted on it goes with its owner, as a database role's does
        // (probed 2026-12-27 against SQL Server 2025).
        if (owned.OwnerId != ownerId)
            EditLogged(context.Batch, simulation.ServerPermissions, rows => rows.RemoveAll(row => row.Class == PermissionChecker.ClassServerPrincipal && row.MajorId == roleId));
    }

    /// <summary>
    /// <c>ALTER AUTHORIZATION ON DATABASE SCOPED CREDENTIAL::name</c>: a
    /// missing credential and one the session may not take ownership of are
    /// the same Msg 15151, a role may own one, and the permissions granted on
    /// it go with a change of owner; the event names no object type (probed
    /// 2026-10-21 against SQL Server 2025).
    /// </summary>
    private static void ChangeScopedCredentialOwner(ParserContext context, string name, string? ownerName)
    {
        var database = context.CurrentDatabase;
        LockKeyToChange(context.Batch, database, PermissionChecker.ClassScopedCredential, name, ownerName);
        var store = database.EncryptionKeys;
        lock (store.Gate)
        {
            if (!store.ScopedCredentials.TryGetValue(name, out var existing))
                throw SimulatedSqlException.CannotFindSecurable("database scoped credential", name);
            RejectUnknownNewOwner(database, ownerName);
            if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, PermissionChecker.ClassScopedCredential, existing.Id, 0))
                throw SimulatedSqlException.CannotFindSecurable("database scoped credential", name);
            database.RejectWriteWhenReadOnly();
            var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: false)!.Value;
            RecordSlotUndo(context, store.ScopedCredentials, name, existing);
            store.ScopedCredentials[name] = existing.WithOwner(newOwner);
            if (existing.PrincipalId != newOwner)
                DropSecurablePermissions(context, database, PermissionChecker.ClassScopedCredential, existing.Id);
        }
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", null, name, string.Empty, ownerName: ownerName);
    }

    /// <summary>
    /// <c>ALTER AUTHORIZATION ON SYMMETRIC KEY::</c>, <c>CERTIFICATE::</c> or
    /// <c>ASYMMETRIC KEY::</c> (<paramref name="securableClass"/>): one the
    /// caller can't take is Msg 15151 as a missing one is, and a certificate or
    /// asymmetric key can't go to a role (Msg 15345) where a symmetric key can
    /// (probed 2026-10-15 against SQL Server 2025).
    /// </summary>
    private static void ChangeKeyOwner(ParserContext context, string name, string? ownerName, byte securableClass)
    {
        var database = context.CurrentDatabase;
        var store = database.EncryptionKeys;
        var (kind, objectType) = securableClass switch
        {
            PermissionChecker.ClassCertificate => ("certificate", "CERTIFICATE"),
            PermissionChecker.ClassAsymmetricKey => ("asymmetric key", "ASYMMETRIC KEY"),
            _ => ("symmetric key", "SYMMETRIC KEY"),
        };
        LockKeyToChange(context.Batch, database, securableClass, name, ownerName);
        lock (store.Gate)
        {
            if (FindKey(database, securableClass, name) is not var (id, previous))
                throw SimulatedSqlException.CannotFindKey("find", kind, name);
            RejectUnknownNewOwner(database, ownerName);
            if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, securableClass, id, 0))
                throw SimulatedSqlException.CannotFindKey("find", kind, name);
            database.RejectWriteWhenReadOnly();
            var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: false)!.Value;
            if (securableClass != PermissionChecker.ClassSymmetricKey && database.Principals.TryGetValue(ownerName!, out var owner) && owner.TypeCode == "R")
                throw SimulatedSqlException.KeyPairOwnedByRole(kind);
            switch (securableClass)
            {
                case PermissionChecker.ClassCertificate:
                    var certificate = store.Certificates[name];
                    RecordSlotUndo(context, store.Certificates, name, certificate);
                    store.Certificates[name] = (Certificate)certificate.With(newOwner, certificate.Password, certificate.HasPrivateKey);
                    break;
                case PermissionChecker.ClassAsymmetricKey:
                    var asymmetricKey = store.AsymmetricKeys[name];
                    RecordSlotUndo(context, store.AsymmetricKeys, name, asymmetricKey);
                    store.AsymmetricKeys[name] = (AsymmetricKey)asymmetricKey.With(newOwner, asymmetricKey.Password, asymmetricKey.HasPrivateKey);
                    break;
                default:
                    var symmetricKey = store.SymmetricKeys[name];
                    RecordSlotUndo(context, store.SymmetricKeys, name, symmetricKey);
                    store.SymmetricKeys[name] = symmetricKey.WithOwner(newOwner);
                    break;
            }
            if (previous != newOwner)
                DropSecurablePermissions(context, database, securableClass, id);
        }
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", null, name, objectType, ownerName: ownerName);
    }

    /// <summary>
    /// <c>ALTER AUTHORIZATION ON ASSEMBLY::</c>: the caller needs
    /// <c>TAKE OWNERSHIP</c> on the assembly itself (<c>CONTROL</c> on it or
    /// on the database covers it), and a change of owner drops the grants on
    /// it (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static void ChangeAssemblyOwner(ParserContext context, string assemblyName, string? ownerName)
    {
        var database = context.CurrentDatabase;
        LockKeyToChange(context.Batch, database, PermissionChecker.ClassAssembly, assemblyName, ownerName);
        if (!database.Assemblies.TryGetValue(assemblyName, out var assembly))
            throw SimulatedSqlException.CannotFindSecurable("assembly", assemblyName);
        RejectUnknownNewOwner(database, ownerName);
        if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, PermissionChecker.ClassAssembly, assembly.AssemblyId, 0))
            throw SimulatedSqlException.CannotFindSecurable("assembly", assemblyName);
        database.RejectWriteWhenReadOnly();
        var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: false)!.Value;
        var previous = assembly.PrincipalId;
        assembly.PrincipalId = newOwner;
        RecordDdlUndo(context, () => assembly.PrincipalId = previous);
        if (previous != newOwner)
            DropSecurablePermissions(context, database, PermissionChecker.ClassAssembly, assembly.AssemblyId);
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", "", assembly.Name, "ASSEMBLY", ownerName: ownerName);
    }

    /// <summary>
    /// <c>ALTER AUTHORIZATION ON</c> a message type, contract, service, remote
    /// service binding or route (<paramref name="securableClass"/>, the class
    /// words): the gate, the owner checks and the dropped grants an object's
    /// change takes, a system object refused with Msg 9663 once the new owner
    /// is known to exist, and a service — alone of the five — refusing a role
    /// as its owner (Msg 15345). <c>AutoCreatedLocal</c> is no system route,
    /// and changes hands (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static void ChangeBrokerObjectOwner(ParserContext context, string securableClass, string name, string? ownerName)
    {
        var database = context.CurrentDatabase;
        var broker = database.ServiceBroker;
        var kind = ClassKind(securableClass);
        (byte Class, int Id, int Owner, bool IsSystem, Action<int> SetOwner)? found = securableClass switch
        {
            "CONTRACT" => broker.Contracts.TryGetValue(name, out var contract)
                ? (PermissionChecker.ClassContract, contract.Id, contract.PrincipalId, contract.IsSystem, owner => contract.PrincipalId = owner)
                : null,
            "MESSAGE TYPE" => broker.MessageTypes.TryGetValue(name, out var messageType)
                ? (PermissionChecker.ClassMessageType, messageType.Id, messageType.PrincipalId, messageType.IsSystem, owner => messageType.PrincipalId = owner)
                : null,
            "REMOTE SERVICE BINDING" => broker.RemoteServiceBindings.TryGetValue(name, out var binding)
                ? (PermissionChecker.ClassRemoteServiceBinding, binding.Id, binding.PrincipalId, false, owner => binding.PrincipalId = owner)
                : null,
            "ROUTE" => broker.Routes.TryGetValue(name, out var route)
                ? (PermissionChecker.ClassRoute, route.Id, route.PrincipalId, false, owner => route.PrincipalId = owner)
                : null,
            _ => broker.Services.TryGetValue(name, out var service)
                ? (PermissionChecker.ClassService, service.Id, service.PrincipalId, service.IsSystem, owner => service.PrincipalId = owner)
                : null,
        };
        if (found is not var (securable, id, previous, isSystem, setOwner))
            throw SimulatedSqlException.BrokerObjectNotFound("find", kind, name);
        RejectUnknownNewOwner(database, ownerName);
        if (!PermissionEnforcement.HoldsPermission(context.Batch, database, Permission.TakeOwnership, securable, id, 0))
            throw SimulatedSqlException.BrokerObjectNotFound("find", kind, name);
        if (isSystem)
            throw SimulatedSqlException.SystemBrokerObjectCannotBeModified(1);
        database.RejectWriteWhenReadOnly();
        var newOwner = ResolveNewOwner(context, database, ownerName, acceptsSchemaOwner: false)!.Value;
        if (securable == PermissionChecker.ClassService && database.Principals.TryGetValue(ownerName!, out var principal) && principal.TypeCode == "R")
            throw SimulatedSqlException.KeyPairOwnedByRole("service");
        setOwner(newOwner);
        RecordDdlUndo(context, () => setOwner(previous));
        if (previous != newOwner)
            DropSecurablePermissions(context, database, securable, id);
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", "", name, securableClass, ownerName: ownerName);
    }

    /// <summary>
    /// <c>ALTER AUTHORIZATION ON ENDPOINT::</c>: the system endpoints are all
    /// <c>sa</c>'s, and naming <c>sa</c> again changes nothing; an endpoint no
    /// name answers is Msg 15151, as is a new owner no login answers (probed
    /// 2026-10-16 against SQL Server 2025). Moving one to another login isn't
    /// modeled, since an endpoint's owner isn't carried.
    /// </summary>
    private static void ChangeEndpointOwner(ParserContext context, string endpointName, string? loginName)
    {
        if (Array.FindIndex(BuiltInResources.SystemEndpoints, endpoint => Collation.Baseline.Equals(endpoint.Name, endpointName)) < 0)
            throw SimulatedSqlException.CannotFindSecurable("endpoint", endpointName);
        if (loginName is null)
            throw SimulatedSqlException.CannotFindUser("SCHEMA OWNER");
        if (BuiltInToken.Equals(loginName, "sa"))
            return;
        if (!context.Connection.Simulation.Logins.ContainsKey(loginName))
            throw SimulatedSqlException.CannotFindSecurable("principal", loginName);
        throw new NotSupportedException("ALTER AUTHORIZATION on an endpoint is not modeled: an endpoint's owner isn't carried.");
    }

    /// <summary>
    /// <c>ALTER AUTHORIZATION ON DATABASE::</c>, shared with
    /// <c>sp_changedbowner</c>: the new owner is a login, which then connects
    /// to the database as <c>dbo</c>.
    /// </summary>
    private static void ChangeDatabaseOwner(ParserContext context, string databaseName, string? loginName)
    {
        var simulation = context.Connection.Simulation;
        if (!simulation.Databases.TryGetValue(databaseName, out var target) || !CanTakeDatabaseOwnership(context.Batch, target))
            throw SimulatedSqlException.CannotFindSecurable("database", databaseName);
        ChangeDatabaseOwner(context, target, loginName);
    }

    private static bool CanTakeDatabaseOwnership(BatchContext batch, Database target)
    {
        var connection = batch.Connection;
        if (PermissionEnforcement.Bypasses(connection, target))
            return true;
        if (!PermissionEnforcement.TryResolveCrossDatabasePrincipal(connection, target, out var principal))
            return false;
        return principal.PrincipalId == Database.DboPrincipalId
            || PermissionChecker.IsGranted(target, principal.PrincipalId, Permission.TakeOwnership, PermissionChecker.ClassDatabase, 0, 0);
    }

    private static void ChangeDatabaseOwner(ParserContext context, Database target, string? loginName)
    {
        var simulation = context.Connection.Simulation;
        if (loginName is null)
            throw SimulatedSqlException.CannotFindUser("SCHEMA OWNER");
        if (BuiltInToken.Equals(target.Name, "master") || BuiltInToken.Equals(target.Name, ModelDatabaseName) || BuiltInToken.Equals(target.Name, "tempdb"))
            throw SimulatedSqlException.CannotChangeSystemDatabaseOwner();
        string canonical;
        if (BuiltInToken.Equals(loginName, "sa"))
            canonical = "sa";
        else if (simulation.Logins.TryGetValue(loginName, out var login))
            canonical = login.Name;
        else if (BuiltInToken.Equals(loginName, "public") || simulation.TryResolveServerRole(loginName, out _, out _))
            throw SimulatedSqlException.DatabaseCannotBeOwnedByRole();
        else
            throw SimulatedSqlException.CannotFindSecurable("principal", loginName);
        // A caller short of sysadmin needs IMPERSONATE on the new owner's login —
        // a db_owner member included, sa included — and is refused as though
        // the login didn't exist, ahead of the Msg 15110 check (probed
        // 2026-09-27 against SQL Server 2025).
        var security = context.Connection.Security;
        if (!simulation.SessionIsSysadmin(context.Connection)
            && !(!security.Effective.IsDatabaseScoped && BuiltInToken.Equals(security.Effective.LoginName, canonical))
            && !(!security.Effective.IsDatabaseScoped
                && simulation.TryResolveServerPrincipalId(canonical, out var ownerId)
                && simulation.HoldsServerPrincipalPermission(security.Effective.LoginName, ownerId, Permission.Impersonate, Permission.ImpersonateAnyLogin)))
        {
            throw SimulatedSqlException.CannotFindSecurable("principal", loginName);
        }
        foreach (var (_, principal) in target.Principals)
        {
            if (principal.LoginName is { } mapped && target.Collation.Equals(mapped, canonical))
                throw SimulatedSqlException.ProposedDatabaseOwnerIsUser();
        }
        var previous = target.OwnerLoginName;
        target.OwnerLoginName = canonical;
        RecordDdlUndo(context, () => target.OwnerLoginName = previous);
        // The event fires in the session's database whichever database changed
        // hands, with an empty SchemaName (probed 2026-09-27 against SQL Server
        // 2025).
        RecordDdlEvent(context, "ALTER_AUTHORIZATION_DATABASE", "", target.Name, "DATABASE", ownerName: canonical);
    }

    /// <summary>
    /// <c>sp_changedbowner @loginame [, @map]</c>: <c>ALTER AUTHORIZATION ON
    /// DATABASE::</c> for the current database. A missing <c>@loginame</c> is
    /// Msg 201, a NULL one a silent no-op, and <c>@map</c> is read and ignored
    /// (probed 2026-09-27 against SQL Server 2025, where the proc's refusals
    /// carry line 1 and no procedure attribution). The change runs in a
    /// transaction of the procedure's own, which commits even after the
    /// statement fails (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpChangeDbOwner(BatchContext batch)
    {
        const string procLabel = "sp_changedbowner";
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;
        string[] parameters = ["loginame", "map"];
        var values = new SqlValue?[parameters.Length];
        for (var i = 0; i < arguments.Count; i++)
        {
            var arg = arguments[i];
            if (arg.Name is null && i >= parameters.Length)
                throw SimulatedSqlException.TooManyArgumentsToFunction(procLabel);
            var slot = Array.FindIndex(parameters, p => BuiltInToken.Equals(arg.Name ?? parameters[i], p));
            if (slot < 0)
                throw SimulatedSqlException.NotAParameterForProcedure(arg.Name!, procLabel);
            values[slot] = arg.Value;
        }
        if (values[0] is not { } login)
            throw SimulatedSqlException.ProcedureExpectsParameter(procLabel, parameters[0]);
        if (login.IsNull)
            yield break;
        if (!CanTakeDatabaseOwnership(batch, batch.CurrentDatabase))
            throw SimulatedSqlException.CannotFindSecurable("database", batch.CurrentDatabase.Name);
        foreach (var outcome in InProcedureTransaction(batch, Changed(batch, login.CoerceTo(SqlType.SystemName).AsString), commitsAfterFailedStatement: true))
            yield return outcome;

        static IEnumerable<SimulatedStatementOutcome> Changed(BatchContext batch, string login)
        {
            try
            {
                ChangeDatabaseOwner(batch.Parser, batch.CurrentDatabase, login);
            }
            catch (SimulatedSqlException refusal)
            {
                // The ALTER AUTHORIZATION the procedure runs refuses it.
                throw ProcedureStatementError(refusal);
            }
            yield break;
        }
    }
}
