using System.Collections.Concurrent;
using SqlServerSimulator.Schemas;

namespace SqlServerSimulator;

/// <summary>
/// Who owns a securable. An object, type or XML schema collection with no
/// explicit owner is owned by its schema's owner; a trigger or constraint is
/// owned through its parent. The answers feed <c>OBJECTPROPERTY(…, 'OwnerId')</c>,
/// the permission checker's owner path, ownership chaining and <c>WITH EXECUTE
/// AS OWNER</c>, so they must agree with each other.
/// </summary>
internal static class Ownership
{
    /// <summary>The principal that owns <paramref name="obj"/> — its explicit owner, else its schema's; a trigger answers for its parent.</summary>
    internal static int EffectiveOwnerId(Database database, SchemaObject obj) =>
        obj is Trigger trigger
            ? EffectiveOwnerId(database, trigger.Parent)
            : obj.OwnerPrincipalId ?? SchemaOwnerId(database, obj.SchemaId);

    /// <summary>
    /// <see cref="EffectiveOwnerId(Database, SchemaObject)"/> by object id, or
    /// null when <paramref name="objectId"/> names no user object in
    /// <paramref name="database"/>. A linear walk, which only the restricted-
    /// principal paths reach.
    /// </summary>
    internal static int? EffectiveOwnerId(Database database, int objectId) =>
        Parser.Expressions.ObjectProperty.FindObject(database, objectId) is { } obj
            ? EffectiveOwnerId(database, obj)
            : null;

    /// <summary>
    /// <see cref="EffectiveOwnerId(Database, int)"/> for an object already in
    /// hand: the same answer — null when <paramref name="obj"/> isn't one of
    /// <paramref name="database"/>'s schema objects, a table variable or a temp
    /// table among them — without walking every schema's objects to find it by
    /// id, a walk a restricted principal's checks otherwise repeat per object
    /// and per column of each statement.
    /// </summary>
    internal static int? RegisteredOwnerId(Database database, SchemaObject obj)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            if (schema.SchemaId == obj.SchemaId)
            {
                return !schema.Holds(obj) ? null
                    : obj is Trigger ? EffectiveOwnerId(database, obj)
                    : obj.OwnerPrincipalId ?? schema.PrincipalId;
            }
        }
        return null;
    }

    /// <summary>The principal that owns an alias type — its explicit owner, else its schema's.</summary>
    internal static int EffectiveOwnerId(AliasType type) =>
        type.OwnerPrincipalId ?? type.Schema.PrincipalId;

    /// <summary>The principal that owns the alias or table type with id <paramref name="userTypeId"/>, null when none has it.</summary>
    internal static int? TypeOwnerId(Database database, int userTypeId)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, type) in schema.AliasTypes)
            {
                if (type.UserTypeId == userTypeId)
                    return EffectiveOwnerId(type);
            }
            foreach (var (_, type) in schema.TableTypes)
            {
                if (type.UserTypeId == userTypeId)
                    return type.OwnerPrincipalId ?? schema.PrincipalId;
            }
        }
        return null;
    }

    /// <summary>
    /// The owner of the schema with id <paramref name="schemaId"/>: a
    /// materialized schema's own owner, a fixed-role schema's moved owner or
    /// the like-id role, and <c>dbo</c> for anything else.
    /// </summary>
    internal static int SchemaOwnerId(Database database, int schemaId)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            if (schema.SchemaId == schemaId)
                return schema.PrincipalId;
        }
        return database.FixedRoleSchemaOwners.TryGetValue(schemaId, out var moved) ? moved
            : schemaId is Database.GuestPrincipalId or >= 16384 ? schemaId
            : Database.DboPrincipalId;
    }

    /// <summary>
    /// Puts <paramref name="moved"/> under another name or in another schema's
    /// dictionary, or both, in one step for <see cref="RejectDropOfOwner"/>,
    /// which could find it in neither place on the way and drop its owner.
    /// </summary>
    internal static void MoveName<T>(Database database, ConcurrentDictionary<string, T> from, string name, ConcurrentDictionary<string, T> to, string newName, T moved)
    {
        lock (database.NameMoves)
        {
            _ = from.TryRemove(name, out _);
            to[newName] = moved;
        }
        switch (moved)
        {
            case AliasType alias:
                database.NoteFormerTypeName(alias.Schema.Name, name, alias.UserTypeId);
                break;
            case TableType tableType:
                database.NoteFormerTypeName(tableType.Schema.Name, name, tableType.UserTypeId);
                break;
        }
    }

    /// <summary>
    /// Refuses to drop a principal that still owns something, in real's order
    /// (probed 2026-09-27 and, from the assembly on, 2026-10-16 against SQL
    /// Server 2025): an object, then a type, a schema, a role (itself
    /// included), an assembly, a message type, a contract, a service, a
    /// remote service binding — then one naming it as its user — a route, an
    /// XML schema collection and a full-text catalog. Only an explicit object
    /// owner counts — an object owned through its schema answers to the
    /// schema.
    /// </summary>
    internal static void RejectDropOfOwner(Database database, int principalId)
    {
        lock (database.NameMoves)
        {
            foreach (var (_, schema) in database.Schemas)
            {
                foreach (var obj in schema.SchemaObjects())
                {
                    if (obj.OwnerPrincipalId == principalId)
                        throw SimulatedSqlException.PrincipalOwnsObjects();
                }
            }
            foreach (var (_, schema) in database.Schemas)
            {
                foreach (var (_, type) in schema.TableTypes)
                {
                    if (type.OwnerPrincipalId == principalId)
                        throw SimulatedSqlException.PrincipalOwnsTypes();
                }
                foreach (var (_, type) in schema.AliasTypes)
                {
                    if (type.OwnerPrincipalId == principalId)
                        throw SimulatedSqlException.PrincipalOwnsTypes();
                }
            }
        }
        foreach (var (_, schema) in database.Schemas)
        {
            if (schema.PrincipalId == principalId)
                throw SimulatedSqlException.PrincipalOwnsASchema();
        }
        foreach (var (_, owner) in database.FixedRoleSchemaOwners)
        {
            if (owner == principalId)
                throw SimulatedSqlException.PrincipalOwnsASchema();
        }
        foreach (var (_, principal) in database.Principals)
        {
            if (principal.TypeCode == "R" && principal.OwningPrincipalId == principalId)
                throw SimulatedSqlException.PrincipalOwnsRole();
        }
        foreach (var (_, assembly) in database.Assemblies)
        {
            if (assembly.PrincipalId == principalId)
                throw SimulatedSqlException.PrincipalOwnsAssembly();
        }
        var keys = database.EncryptionKeys;
        foreach (var (_, key) in keys.SymmetricKeys)
        {
            if (key.PrincipalId == principalId)
                throw SimulatedSqlException.PrincipalOwnsA("a symmetric key");
        }
        foreach (var (_, certificate) in keys.Certificates)
        {
            if (certificate.PrincipalId == principalId)
                throw SimulatedSqlException.PrincipalOwnsA("a certificate");
        }
        foreach (var (_, key) in keys.AsymmetricKeys)
        {
            if (key.PrincipalId == principalId)
                throw SimulatedSqlException.PrincipalOwnsAn("an asymmetric key");
        }
        foreach (var (_, credential) in keys.ScopedCredentials)
        {
            if (credential.PrincipalId == principalId)
                throw SimulatedSqlException.PrincipalOwnsAn("an database scoped credential");
        }
        if (database.ServiceBrokerIfUsed is { } broker)
        {
            foreach (var (_, messageType) in broker.MessageTypes)
            {
                if (messageType.PrincipalId == principalId)
                    throw SimulatedSqlException.PrincipalOwnsA("a message type");
            }
            foreach (var (_, contract) in broker.Contracts)
            {
                if (contract.PrincipalId == principalId)
                    throw SimulatedSqlException.PrincipalOwnsA("a contract");
            }
            foreach (var (_, service) in broker.Services)
            {
                if (service.PrincipalId == principalId)
                    throw SimulatedSqlException.PrincipalOwnsA("a service");
            }
            foreach (var (_, binding) in broker.RemoteServiceBindings)
            {
                if (binding.PrincipalId == principalId)
                    throw SimulatedSqlException.PrincipalOwnsA("a remote service binding");
            }
            foreach (var (_, binding) in broker.RemoteServiceBindings)
            {
                if (binding.RemotePrincipalId == principalId)
                    throw SimulatedSqlException.PrincipalIsRemoteServiceBindingUser();
            }
            foreach (var (_, route) in broker.Routes)
            {
                if (route.PrincipalId == principalId)
                    throw SimulatedSqlException.PrincipalOwnsA("a route");
            }
        }
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, collection) in schema.XmlSchemaCollections)
            {
                if (collection.PrincipalId == principalId)
                    throw SimulatedSqlException.PrincipalOwnsA("a XML namespace");
            }
        }
        foreach (var (_, catalog) in database.FullTextCatalogs)
        {
            if (catalog.PrincipalId == principalId)
                throw SimulatedSqlException.PrincipalOwnsA("a fulltext catalog");
        }
        foreach (var (_, stoplist) in database.FullTextStoplists)
        {
            if (stoplist.PrincipalId == principalId)
                throw SimulatedSqlException.PrincipalOwnsA("a fulltext stoplist");
        }
    }

    /// <summary>The <c>principal_id</c> a catalog view projects for an explicit owner — NULL when ownership follows the schema.</summary>
    internal static Storage.SqlValue PrincipalIdValue(int? explicitOwner) =>
        explicitOwner is int owner ? Storage.SqlValue.FromInt32(owner) : Storage.SqlValue.Null(Storage.SqlType.Int32);

    /// <summary>The name <paramref name="principalId"/> carries in <paramref name="database"/>, or null when no principal has it.</summary>
    internal static string? PrincipalName(Database database, int principalId)
    {
        foreach (var (_, principal) in database.Principals)
        {
            if (principal.PrincipalId == principalId)
                return principal.Name;
        }
        return null;
    }

    /// <summary>
    /// The server identity <paramref name="principal"/> stands for — what a
    /// token made from it reports through <c>SYSTEM_USER</c> and names in
    /// another database: <c>dbo</c> is the database owner's login (probed
    /// 2026-09-27 against SQL Server 2025), everyone else their own login or
    /// SID.
    /// </summary>
    internal static string LoginIdentity(Database database, DatabasePrincipal principal) =>
        principal.PrincipalId == Database.DboPrincipalId ? database.OwnerLoginName : principal.EffectiveLoginIdentity;

    /// <summary>
    /// The login <paramref name="principalId"/> maps to in
    /// <paramref name="database"/> — the database owner's for <c>dbo</c>, the
    /// mapped login for a <c>FOR LOGIN</c> user — or null for a principal with
    /// none, which therefore shares an owner with nothing across a database
    /// boundary.
    /// </summary>
    internal static string? OwnerLogin(Database database, int principalId)
    {
        if (principalId == Database.DboPrincipalId)
            return database.OwnerLoginName;
        foreach (var (_, principal) in database.Principals)
        {
            if (principal.PrincipalId == principalId)
                return principal.LoginName;
        }
        return null;
    }

    /// <summary>
    /// The SID <c>sys.databases.owner_sid</c> and <c>dbo</c>'s
    /// <c>sys.database_principals.sid</c> report: <c>sa</c>'s well-known
    /// <c>0x01</c>, or the owning login's derived SID.
    /// </summary>
    internal static byte[] OwnerSid(Database database) =>
        BuiltInToken.Comparer.Equals(database.OwnerLoginName, "sa")
            ? [0x01]
            : BuiltInResources.DeriveLoginSid(database.OwnerLoginName);
}
