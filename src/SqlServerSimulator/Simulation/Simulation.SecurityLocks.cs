using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    // What each security statement locks to its transaction's end, before it
    // looks at what it changes (see SecurityLock). A server role or login is to
    // the server what a user or role is to its database, by analogy: the
    // server's own matrix wasn't probed.

    /// <summary>The locks changes to logins, server roles and server permissions hold.</summary>
    internal readonly ConcurrentDictionary<SecurityLockKey, SecurityLock> SecurityLocks = [];

    private static SecurityLockKey PermissionsKey(byte securableClass) =>
        new(SecurityThing.Permissions, securableClass is PermissionChecker.ClassDatabase or PermissionChecker.ClassServer ? 0 : 1);

    /// <summary>
    /// For a new principal: one is made at a time, once no other transaction
    /// has principals or permissions changed. One that
    /// <paramref name="connects"/> is granted that on the database or server
    /// <paramref name="scope"/> names, and the principals
    /// <paramref name="owner"/> answers, of whom it belongs to one, stay.
    /// </summary>
    private static void LockNewPrincipal(
        BatchContext batch, ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, string name, byte scope, bool connects, Func<IEnumerable<int>>? owner = null)
    {
        batch.LockSecurity(locks, new(SecurityThing.NewPrincipal), LockMode.Exclusive);
        if (owner is not null)
            LockPrincipals(batch, locks, () => Each(owner(), LockMode.Shared));
        _ = batch.AwaitSecurity(locks, new(SecurityThing.Principals));
        AwaitPermissionChanges(batch, locks);
        batch.LockSecurity(locks, new(SecurityThing.Principals), LockMode.IntentExclusive);
        batch.LockSecurity(locks, new(name), LockMode.Exclusive);
        if (connects)
            LockSecurable(batch, locks, scope, 0);
    }

    /// <summary>Locks the id a new principal is about to appear under, which nothing else can be waiting for, and answers it.</summary>
    private static int LockNewId(BatchContext batch, ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, int id)
    {
        batch.LockSecurity(locks, new(SecurityThing.Principal, id), LockMode.Exclusive);
        return id;
    }

    private static void AwaitPermissionChanges(BatchContext batch, ConcurrentDictionary<SecurityLockKey, SecurityLock> locks)
    {
        _ = batch.AwaitSecurity(locks, new(SecurityThing.Permissions, 0));
        _ = batch.AwaitSecurity(locks, new(SecurityThing.Permissions, 1));
    }

    private static void LockSecurable(BatchContext batch, ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, byte securableClass, int majorId)
    {
        batch.LockSecurity(locks, PermissionsKey(securableClass), LockMode.IntentExclusive);
        batch.LockSecurity(locks, new(SecurityThing.Securable, majorId, securableClass), LockMode.Exclusive);
    }

    private static IEnumerable<(int Id, LockMode? Mode)> Each(IEnumerable<int> ids, LockMode? mode) => ids.Select(id => (id, mode));

    /// <summary>
    /// Locks the principals <paramref name="find"/> answers, each in its mode
    /// or, without one, only waited for, and asks again until it says the same
    /// with them locked: a change waited for may have dropped or renamed one.
    /// They are taken in the order of their ids, whatever each is to the
    /// statement, so that no two statements wait for one another here.
    /// </summary>
    private static void LockPrincipals(BatchContext batch, ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, Func<IEnumerable<(int Id, LockMode? Mode)>> find)
    {
        var found = Ordered();
        while (true)
        {
            foreach (var (id, mode) in found)
            {
                if (mode is { } held)
                    batch.LockSecurity(locks, new(SecurityThing.Principal, id), held);
                else
                    _ = batch.AwaitSecurity(locks, new(SecurityThing.Principal, id));
            }
            var again = Ordered();
            if (again.AsSpan().SequenceEqual(found))
                return;
            found = again;
        }

        // Each once, in the strongest mode it is asked for.
        (int Id, LockMode? Mode)[] Ordered() =>
            [.. find().GroupBy(static asked => asked.Id).OrderBy(static asked => asked.Key)
                .Select(static asked => (asked.Key, asked.Any(static each => each.Mode == LockMode.Exclusive) ? LockMode.Exclusive : asked.Max(static each => each.Mode)))];
    }

    /// <summary>The roles any of <paramref name="members"/> belongs to.</summary>
    private static IEnumerable<int> RolesOf(int[] members, CopyOnWriteList<(int RoleId, int MemberId)> memberships)
    {
        foreach (var (roleId, memberId) in memberships)
        {
            if (Array.IndexOf(members, memberId) >= 0)
                yield return roleId;
        }
    }

    /// <summary>
    /// Finds the principal <paramref name="name"/> names, or waits for the
    /// transaction whose uncommitted change took the name away or gave it to
    /// one, and looks again.
    /// </summary>
    internal static bool TryFindPrincipal(BatchContext batch, Database database, string name, [NotNullWhen(true)] out DatabasePrincipal? principal) =>
        database.Principals.TryGetValue(name, out principal)
        || (batch.AwaitSecurity(database.SecurityLocks, new(name)) && database.Principals.TryGetValue(name, out principal));

    /// <summary>
    /// Finds the principal <paramref name="name"/> names among those the
    /// statement has locked. One made since it looked is still another
    /// session's to take back, and comes too late for this statement.
    /// </summary>
    private static bool TryTakePrincipal(BatchContext batch, Database database, string name, [NotNullWhen(true)] out DatabasePrincipal? principal) =>
        database.Principals.TryGetValue(name, out principal) && batch.HoldsSecurity(database.SecurityLocks, new(SecurityThing.Principal, principal.PrincipalId));

    /// <summary><see cref="TryTakePrincipal"/> for a login or server role.</summary>
    private bool TryTakeServerPrincipal(BatchContext batch, string name, out int id) =>
        this.TryResolveServerPrincipalId(name, out id) && batch.HoldsSecurity(this.SecurityLocks, new(SecurityThing.Principal, id));

    /// <summary><see cref="TryFindPrincipal"/> for a session about to act as the principal, which waits for a change to it as well.</summary>
    private static bool TryFindSettledPrincipal(BatchContext batch, Database database, string name, [NotNullWhen(true)] out DatabasePrincipal? principal) =>
        TryFindPrincipal(batch, database, name, out principal)
        && (!batch.AwaitSecurity(database.SecurityLocks, new(SecurityThing.Principal, principal.PrincipalId)) || TryFindPrincipal(batch, database, name, out principal));

    private static IEnumerable<int> PrincipalsNamed(BatchContext batch, Database database, params string[] names)
    {
        foreach (var name in names)
        {
            if (TryFindPrincipal(batch, database, name, out var principal))
                yield return principal.PrincipalId;
        }
    }

    /// <summary>
    /// For a principal given another name, schema, login, password or, for a
    /// role, <paramref name="owner"/>, its owner so far staying too; what it
    /// belongs to is waited for, as is,
    /// for a new name, a permission on the database, which every new and
    /// dropped user has one of.
    /// </summary>
    private static void LockChangedPrincipal(BatchContext batch, Database database, string name, string? newName = null, string? owner = null)
    {
        LockPrincipals(batch, database.SecurityLocks, () =>
        {
            int[] changed = [.. PrincipalsNamed(batch, database, name)];
            return Each(changed, LockMode.Exclusive).Concat(Each(RolesOf(changed, database.RoleMembers), null))
                .Concat(owner is null ? [] : Each(PrincipalsNamed(batch, database, owner).Concat(OwnersOf(database, changed)).Concat(GranteesOnAny(database, changed)), LockMode.Shared));
        });
        if (newName is not null)
            _ = batch.AwaitSecurity(database.SecurityLocks, new(SecurityThing.Permissions, 0));
        batch.LockSecurity(database.SecurityLocks, new(SecurityThing.Principals), LockMode.IntentExclusive);
        if (newName is not null)
            LockNames(batch, database.SecurityLocks, name, newName);
    }

    // The owners of those of these principals that are roles of somebody's.
    private static IEnumerable<int> OwnersOf(Database database, int[] principals)
    {
        foreach (var (_, principal) in database.Principals)
        {
            if (principal.TypeCode == "R" && principal.OwningPrincipalId > Database.DboPrincipalId && Array.IndexOf(principals, principal.PrincipalId) >= 0)
                yield return principal.OwningPrincipalId;
        }
    }

    // Those granted something on any of these principals.
    private static IEnumerable<int> GranteesOnAny(Database database, int[] principals) =>
        principals.SelectMany(id => GranteesOn(database, PermissionChecker.ClassDatabasePrincipal, id));

    /// <summary>
    /// For something dropped or taken from <paramref name="owner"/>, who stays
    /// until that settles, since a rollback gives it back. Taken before the
    /// thing's own permissions are locked, as a dropped principal's are after
    /// the principal.
    /// </summary>
    internal static void KeepOwner(BatchContext batch, Database database, int? owner)
    {
        if (owner is > Database.DboPrincipalId and int id)
            batch.LockSecurity(database.SecurityLocks, new(SecurityThing.Principal, id), LockMode.Shared);
    }

    /// <summary>For something about to belong to <paramref name="owner"/>, who isn't dropped or renamed meanwhile.</summary>
    private static void LockOwner(BatchContext batch, Database database, string? owner)
    {
        if (owner is not null)
            LockPrincipals(batch, database.SecurityLocks, () => Each(PrincipalsNamed(batch, database, owner), LockMode.Shared));
    }

    /// <summary>
    /// For something dropped or taken from <paramref name="former"/>, and
    /// given to <paramref name="owner"/> if anyone: both stay, and so does
    /// everyone granted something on it, whose grants go with it and come back
    /// with a rollback. Ahead of the lock on what is granted.
    /// </summary>
    private static void LockHolders(BatchContext batch, Database database, byte securableClass, int majorId, int? former, string? owner = null)
    {
        LockPrincipals(batch, database.SecurityLocks, () =>
        {
            var holders = GranteesOn(database, securableClass, majorId);
            if (former is > Database.DboPrincipalId and int id)
                holders = holders.Append(id);
            return Each(owner is null ? holders : holders.Concat(PrincipalsNamed(batch, database, owner)), LockMode.Shared);
        });
    }

    // Those granted something on it who can be dropped at all.
    private static IEnumerable<int> GranteesOn(Database database, byte securableClass, int majorId) =>
        database.Permissions.FindAll(row => row.Class == securableClass && row.MajorId == majorId && row.GranteePrincipalId is > Database.SysPrincipalId and < 16384)
            .Select(static row => row.GranteePrincipalId);

    /// <summary>
    /// For a schema created, dropped or given <paramref name="owner"/>, before
    /// it is looked up; false when no schema answers to the name.
    /// </summary>
    private static bool LockSchema(BatchContext batch, Database database, string name, bool namesChange, [NotNullWhen(true)] out Schema? schema, string? owner = null)
    {
        var locks = database.SecurityLocks;
        if (namesChange)
            batch.LockSecurity(locks, new(SecurityThing.SchemaName, name: name), LockMode.Exclusive);
        while (batch.TryFindSchema(database, name, out schema))
        {
            var former = schema.PrincipalId;
            LockHolders(batch, database, PermissionChecker.ClassSchema, schema.SchemaId, former, owner);
            batch.LockSecurity(locks, new(SecurityThing.Schema, schema.SchemaId), LockMode.Exclusive);
            LockSecurableOwner(batch, database, PermissionChecker.ClassSchema, schema.SchemaId);
            if (schema.PrincipalId == former && database.Schemas.TryGetValue(name, out var standing) && ReferenceEquals(standing, schema))
                break;
            // Its principals come ahead of it, so it starts over.
            batch.ReleaseSecurity(locks, new(SecurityThing.Securable, schema.SchemaId, PermissionChecker.ClassSchema), LockMode.Exclusive);
            batch.ReleaseSecurity(locks, new(SecurityThing.Schema, schema.SchemaId), LockMode.Exclusive);
        }
        // Who owns a schema decides what its tables' readers and writers may
        // do, so a new owner waits for them (probed 2026-12-27 against SQL
        // Server 2025: an open INSERT into one).
        if (!namesChange && schema is not null)
        {
            foreach (var table in schema.HeapTables.EnumerateValues().OrderBy(static table => table.ObjectId))
                batch.AcquireTableRedefinitionLock(table);
        }
        if (schema is not null || namesChange)
            batch.LockSecurity(locks, new(SecurityThing.Schemas), LockMode.IntentExclusive);
        return schema is not null;
    }

    /// <summary>
    /// Locks what may be granted on something about to be made, by the
    /// <paramref name="id"/> nothing knows yet, and answers the id: a grant on
    /// it waits until it is there to stay.
    /// </summary>
    private static int LockNewSecurable(BatchContext batch, Database database, byte securableClass, int id)
    {
        LockSecurableOwner(batch, database, securableClass, id);
        if (IsKeyClass(securableClass))
            batch.LockSecurity(database.SecurityLocks, new(SecurityThing.Key, id, securableClass), LockMode.Exclusive);
        return id;
    }

    /// <summary>
    /// For a key, certificate, credential or assembly dropped, given
    /// <paramref name="owner"/> or, with <paramref name="alters"/>, altered,
    /// ahead of the store's gate: a session waiting for a lock while it holds
    /// the gate would stop every other's keys, the one it waits for among
    /// them. Its name is locked too, so that one missing here is still missing
    /// inside the gate.
    /// </summary>
    private static void LockKeyToChange(BatchContext batch, Database database, byte securableClass, string name, string? owner = null, bool alters = false)
    {
        var locks = database.SecurityLocks;
        var nameKey = new SecurityLockKey(SecurityThing.KeyName, securableClass: securableClass, name: name);
        while (true)
        {
            var found = FindKey(database, securableClass, name);
            if (found is var (sought, former) && !alters)
                LockHolders(batch, database, securableClass, sought, former, owner);
            batch.LockSecurity(locks, nameKey, LockMode.Exclusive);
            if (FindKey(database, securableClass, name) == found)
            {
                if (found is var (id, _))
                {
                    batch.LockSecurity(locks, new(SecurityThing.Key, id, securableClass), LockMode.Exclusive);
                    if (!alters)
                        LockSecurableOwner(batch, database, securableClass, id);
                }
                break;
            }
            batch.ReleaseSecurity(locks, nameKey, LockMode.Exclusive);
        }
        // One that encrypts a symmetric key isn't dropped, nor loses its
        // private key, so an open change to what does is waited for.
        if (owner is null && securableClass is not (PermissionChecker.ClassScopedCredential or PermissionChecker.ClassAssembly))
            _ = batch.AwaitSecurity(locks, new(SecurityThing.Keys, securableClass: PermissionChecker.ClassSymmetricKey));
        // The list of assemblies shows whose each is.
        if (!alters && (owner is null || securableClass == PermissionChecker.ClassAssembly))
            batch.LockSecurity(locks, new(SecurityThing.Keys, securableClass: securableClass), LockMode.IntentExclusive);
    }

    /// <summary>
    /// For a key, certificate, credential or assembly about to be made, or a symmetric
    /// key encrypted differently, ahead of the store's gate: its name, what it
    /// is encrypted by, which stays, and the list it is on.
    /// </summary>
    private static void LockKeyToMake(BatchContext batch, Database database, byte securableClass, string name, List<KeyProtector>? protectors = null, bool byMasterKey = false)
    {
        var locks = database.SecurityLocks;
        batch.LockSecurity(locks, new(SecurityThing.KeyName, securableClass: securableClass, name: name), LockMode.Exclusive);
        if (byMasterKey)
            batch.LockSecurity(locks, MasterKeyName, LockMode.Shared);
        foreach (var protector in protectors ?? [])
        {
            if (protector.Name is { } by)
                HoldKey(batch, database, protector.Kind == KeyEncryptionKind.SymmetricKey ? PermissionChecker.ClassSymmetricKey : protector.IsAsymmetricKey ? PermissionChecker.ClassAsymmetricKey : PermissionChecker.ClassCertificate, by);
        }
        batch.LockSecurity(locks, new(SecurityThing.Keys, securableClass: securableClass), LockMode.IntentExclusive);
    }

    private static bool IsKeyClass(byte securableClass) =>
        securableClass is PermissionChecker.ClassCertificate or PermissionChecker.ClassAsymmetricKey or PermissionChecker.ClassSymmetricKey or PermissionChecker.ClassScopedCredential or PermissionChecker.ClassAssembly;

    // sys.symmetric_keys lists the master key under this name.
    private static readonly SecurityLockKey MasterKeyName = new(SecurityThing.KeyName, securableClass: PermissionChecker.ClassSymmetricKey, name: "##MS_DatabaseMasterKey##");

    /// <summary>For the master key made, changed or dropped, ahead of the store's gate.</summary>
    private static void LockMasterKey(BatchContext batch, Database database)
    {
        batch.LockSecurity(database.SecurityLocks, MasterKeyName, LockMode.Exclusive);
        batch.LockSecurity(database.SecurityLocks, new(SecurityThing.Keys, securableClass: PermissionChecker.ClassSymmetricKey), LockMode.IntentExclusive);
    }

    /// <summary>
    /// Keeps the key, certificate, credential or assembly <paramref name="name"/> names
    /// as it is to the transaction's end, once any change to it has settled;
    /// nothing when no key answers to the name. A module made from an assembly
    /// holds it alone, <paramref name="mode"/> exclusive.
    /// </summary>
    private static void HoldKey(BatchContext batch, Database database, byte securableClass, string name, LockMode mode = LockMode.Shared)
    {
        while (FindSettledKey(batch, database, securableClass, name) is var (id, _))
        {
            var key = new SecurityLockKey(SecurityThing.Key, id, securableClass);
            batch.LockSecurity(database.SecurityLocks, key, mode);
            if (FindKey(database, securableClass, name) is var (standing, _) && standing == id)
                return;
            batch.ReleaseSecurity(database.SecurityLocks, key, mode);
        }
    }

    /// <summary>
    /// For an assembly made or dropped, ahead of its own locks: either looks
    /// at the others, for the same content or a reference, so they go one at a
    /// time (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    private static void LockAssemblies(BatchContext batch, Database database) =>
        batch.LockSecurity(database.SecurityLocks, new(SecurityThing.KeyName, securableClass: PermissionChecker.ClassAssembly, name: ""), LockMode.Exclusive);

    /// <summary>
    /// <see cref="FindKey"/>, once another session's open change to the key,
    /// or to its name when it names none, has settled.
    /// </summary>
    internal static (int Id, int PrincipalId)? FindSettledKey(BatchContext batch, Database database, byte securableClass, string name)
    {
        var found = FindKey(database, securableClass, name);
        return batch.AwaitSecurity(database.SecurityLocks, found is var (id, _)
            ? new(SecurityThing.Key, id, securableClass)
            : new(SecurityThing.KeyName, securableClass: securableClass, name: name))
            ? FindKey(database, securableClass, name)
            : found;
    }

    /// <summary>The id and owner of the key, certificate, database scoped credential or assembly <paramref name="name"/> names.</summary>
    private static (int Id, int PrincipalId)? FindKey(Database database, byte securableClass, string name)
    {
        if (securableClass == PermissionChecker.ClassAssembly)
            return database.Assemblies.TryGetValue(name, out var assembly) ? (assembly.AssemblyId, assembly.PrincipalId) : null;
        var store = database.EncryptionKeys;
        lock (store.Gate)
        {
            return securableClass switch
            {
                PermissionChecker.ClassCertificate => store.Certificates.TryGetValue(name, out var certificate) ? (certificate.Id, certificate.PrincipalId) : null,
                PermissionChecker.ClassAsymmetricKey => store.AsymmetricKeys.TryGetValue(name, out var asymmetricKey) ? (asymmetricKey.Id, asymmetricKey.PrincipalId) : null,
                PermissionChecker.ClassScopedCredential => store.ScopedCredentials.TryGetValue(name, out var credential) ? (credential.Id, credential.PrincipalId) : null,
                _ => store.SymmetricKeys.TryGetValue(name, out var symmetricKey) ? (symmetricKey.Id, symmetricKey.PrincipalId) : null,
            };
        }
    }

    /// <summary>
    /// For a securable dropped or given another owner: a permission on it, and
    /// another change of its owner, waits, and those granted something on it
    /// stay (see <see cref="LockHolders"/>).
    /// </summary>
    private static void LockSecurableOwner(BatchContext batch, Database database, byte securableClass, int majorId)
    {
        var key = new SecurityLockKey(SecurityThing.Securable, majorId, securableClass);
        while (true)
        {
            LockHolders(batch, database, securableClass, majorId, former: null);
            batch.LockSecurity(database.SecurityLocks, key, LockMode.Exclusive);
            if (GranteesOn(database, securableClass, majorId).All(id => batch.HoldsSecurity(database.SecurityLocks, new(SecurityThing.Principal, id))))
                return;
            // Somebody was granted something on it while this waited, and is
            // locked ahead of it like the rest.
            batch.ReleaseSecurity(database.SecurityLocks, key, LockMode.Exclusive);
        }
    }

    // In one order whichever way they go.
    private static void LockNames(BatchContext batch, ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, params string[] names)
    {
        foreach (var name in names.Order(StringComparer.OrdinalIgnoreCase))
            batch.LockSecurity(locks, new(name), LockMode.Exclusive);
    }

    /// <summary>For a principal dropped, with it the roles it is a member of and all it holds permissions on.</summary>
    private static void LockDroppedPrincipal(BatchContext batch, Database database, string name)
    {
        var locks = database.SecurityLocks;
        var member = false;
        LockPrincipals(batch, locks, () =>
        {
            int[] dropping = [.. PrincipalsNamed(batch, database, name)];
            int[] roles = [.. RolesOf(dropping, database.RoleMembers)];
            member = roles.Length != 0;
            return Each(dropping.Concat(roles), LockMode.Exclusive).Concat(Each(OwnersOf(database, dropping).Concat(GranteesOnAny(database, dropping)), LockMode.Shared));
        });
        // A role with members isn't dropped, whatever else goes on.
        if (!database.Principals.TryGetValue(name, out var dropped) || database.RoleMembers.Exists(held => held.RoleId == dropped.PrincipalId))
            return;
        if (member)
            batch.LockSecurity(locks, new(SecurityThing.Memberships), LockMode.IntentExclusive);
        AwaitPermissionChanges(batch, locks);
        batch.LockSecurity(locks, new(SecurityThing.Principals), LockMode.IntentExclusive);
        batch.LockSecurity(locks, new(name), LockMode.Exclusive);
        foreach (var id in PrincipalsNamed(batch, database, name))
        {
            // Whatever is granted on it, what another session is taking back
            // included.
            LockSecurableOwner(batch, database, PermissionChecker.ClassDatabasePrincipal, id);
            foreach (var held in database.Permissions.FindAll(row => row.GranteePrincipalId == id).DistinctBy(static row => (row.Class, row.MajorId)))
                LockSecurable(batch, locks, held.Class, held.MajorId);
        }
    }

    /// <summary>For a member added to a role or taken out of it.</summary>
    private static void LockMembership(BatchContext batch, Database database, string roleName, string memberName)
    {
        LockPrincipals(batch, database.SecurityLocks, () => Each(PrincipalsNamed(batch, database, roleName, memberName), LockMode.Exclusive));
        batch.LockSecurity(database.SecurityLocks, new(SecurityThing.Memberships), LockMode.IntentExclusive);
    }

    private IEnumerable<int> ServerPrincipalsNamed(BatchContext batch, params string[] names)
    {
        foreach (var name in names)
        {
            if (this.TryResolveServerPrincipalId(name, out var id) || (batch.AwaitSecurity(this.SecurityLocks, new(name)) && this.TryResolveServerPrincipalId(name, out id)))
                yield return id;
        }
    }

    /// <summary><see cref="LockChangedPrincipal"/> for a login or server role, or with <paramref name="dropped"/> <see cref="LockDroppedPrincipal"/>.</summary>
    private void LockServerPrincipal(BatchContext batch, string name, bool dropped, string? newName = null, string? owner = null)
    {
        int[] ids = [];
        var member = false;
        LockPrincipals(batch, this.SecurityLocks, () =>
        {
            ids = [.. this.ServerPrincipalsNamed(batch, name)];
            int[] roles = [.. RolesOf(ids, this.ServerRoleMembers)];
            member = roles.Length != 0;
            var owners = new List<int>();
            if (owner is not null)
                owners.AddRange(this.ServerPrincipalsNamed(batch, owner));
            if (dropped || owner is not null)
            {
                owners.AddRange(ids.Select(this.ServerRoleOwnerId).OfType<int>());
                // Those granted something on it, whose grants go with it.
                owners.AddRange(this.ServerPermissions.FindAll(row => row.Class == PermissionChecker.ClassServerPrincipal && Array.IndexOf(ids, row.MajorId) >= 0).Select(static row => row.GranteeId));
            }
            return Each(ids, LockMode.Exclusive).Concat(Each(roles, dropped ? LockMode.Exclusive : null)).Concat(Each(owners, LockMode.Shared));
        });
        if (dropped)
        {
            if (member)
                batch.LockSecurity(this.SecurityLocks, new(SecurityThing.Memberships), LockMode.IntentExclusive);
            AwaitPermissionChanges(batch, this.SecurityLocks);
        }
        batch.LockSecurity(this.SecurityLocks, new(SecurityThing.Principals), LockMode.IntentExclusive);
        if (newName is not null)
            LockNames(batch, this.SecurityLocks, name, newName);
        if (!dropped)
            return;
        batch.LockSecurity(this.SecurityLocks, new(name), LockMode.Exclusive);
        foreach (var id in ids)
            LockSecurable(batch, this.SecurityLocks, PermissionChecker.ClassServerPrincipal, id);
        foreach (var held in this.ServerPermissions.FindAll(row => Array.IndexOf(ids, row.GranteeId) >= 0).DistinctBy(static row => (row.Class, row.MajorId)))
            LockSecurable(batch, this.SecurityLocks, held.Class, held.MajorId);
    }

    /// <summary><see cref="LockMembership"/> for a server role.</summary>
    private void LockServerMembership(BatchContext batch, string roleName, string memberName)
    {
        LockPrincipals(batch, this.SecurityLocks, () => Each(this.ServerPrincipalsNamed(batch, roleName, memberName), LockMode.Exclusive));
        batch.LockSecurity(this.SecurityLocks, new(SecurityThing.Memberships), LockMode.IntentExclusive);
    }

    /// <summary>
    /// For a <c>GRANT</c>, <c>DENY</c> or <c>REVOKE</c>: each grantee stays, as
    /// does a principal granted on, and what is granted on the securable is
    /// this transaction's alone to change. One that cascades says in
    /// <paramref name="grantees"/> who else may lose something by it.
    /// </summary>
    private static void LockGrant(BatchContext batch, ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, Func<IEnumerable<int>> grantees, byte securableClass, int majorId)
    {
        var ofPrincipal = securableClass is PermissionChecker.ClassDatabasePrincipal or PermissionChecker.ClassServerPrincipal;
        LockPrincipals(batch, locks, () => Each(ofPrincipal ? grantees().Append(majorId) : grantees(), LockMode.Shared));
        if (IsKeyClass(securableClass))
            batch.LockSecurity(locks, new(SecurityThing.Key, majorId, securableClass), LockMode.Shared);
        LockSecurable(batch, locks, securableClass, majorId);
    }
}
