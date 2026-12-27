using System.Collections.Concurrent;

namespace SqlServerSimulator.Storage;

/// <summary>What a <see cref="SecurityLock"/> stands for.</summary>
internal enum SecurityThing : byte
{
    /// <summary>The making of principals, which goes one transaction at a time.</summary>
    NewPrincipal,

    /// <summary>The list of principals: held in IX by whoever changes it.</summary>
    Principals,

    /// <summary>The list of role memberships, likewise.</summary>
    Memberships,

    /// <summary>The permissions on the database or server itself (<see cref="SecurityLockKey.Id"/> 0), or on everything in it (1), likewise.</summary>
    Permissions,

    /// <summary>One principal, by its id.</summary>
    Principal,

    /// <summary>A name a principal took or gave up, which a lookup that finds nobody under it waits on.</summary>
    Name,

    /// <summary>The permissions on one securable, by its class and id, and its owner.</summary>
    Securable,

    /// <summary>The list of schemas: held in IX by whoever creates or drops one or changes its owner.</summary>
    Schemas,

    /// <summary>One schema, by its id: held in S by whoever creates an object in it.</summary>
    Schema,

    /// <summary>The name of a schema created or dropped.</summary>
    SchemaName,

    /// <summary>The list of a class's keys, certificates or credentials: held in IX by whoever makes or drops one, and of the symmetric keys by whoever changes what one is encrypted by.</summary>
    Keys,

    /// <summary>One key, certificate or credential, by its class and id: held in X by whoever changes it, and in S by whoever grants on it, opens it or encrypts another by it.</summary>
    Key,

    /// <summary>The name of a key, certificate or credential a statement makes or changes, by its class.</summary>
    KeyName,
}

/// <summary>Names one <see cref="SecurityLock"/> of a database or of the server.</summary>
internal readonly struct SecurityLockKey(SecurityThing thing, int id = 0, byte securableClass = 0, string? name = null) : IEquatable<SecurityLockKey>
{
    public SecurityLockKey(string name)
        : this(SecurityThing.Name, name: name)
    {
    }

    public readonly string? Name = name;
    public readonly SecurityThing Thing = thing;
    public readonly int Id = id;
    public readonly byte SecurableClass = securableClass;

    public bool Equals(SecurityLockKey other) => this.Thing == other.Thing && this.Id == other.Id && this.SecurableClass == other.SecurableClass && BuiltInToken.Comparer.Equals(this.Name, other.Name);

    public override bool Equals(object? obj) => obj is SecurityLockKey other && this.Equals(other);

    public override int GetHashCode() => HashCode.Combine(this.Thing, this.Id, this.SecurableClass, this.Name is null ? 0 : BuiltInToken.Comparer.GetHashCode(this.Name));
}

/// <summary>
/// A lock a change to principals, role memberships or permissions holds to its
/// transaction's end, so that another session's change to the same waits, as
/// does what reads them: real holds the catalog rows and metadata resources
/// each touches. Which waits for which was probed 2026-12-27 against SQL
/// Server 2025 (<c>principals.txt</c>, <c>owners.txt</c> and <c>keys.txt</c> under
/// <c>tools/concurrency/scenarios</c>); the few things here are what it takes
/// to answer as it does.
/// </summary>
/// <remarks>Registered only while held or awaited, as a <see cref="DefinitionLock"/> is.</remarks>
internal sealed class SecurityLock
{
    public readonly LockResource Resource;

    private readonly ConcurrentDictionary<SecurityLockKey, SecurityLock> registry;
    private readonly SecurityLockKey key;

    public SecurityLock(ConcurrentDictionary<SecurityLockKey, SecurityLock> registry, SecurityLockKey key)
    {
        this.registry = registry;
        this.key = key;
        this.Resource = new LockResource { Security = this };
    }

    /// <summary>Takes the lock out of its registry, under the lock manager's gate, once nothing holds or awaits it.</summary>
    public void Unregister() => _ = this.registry.TryRemove(new(this.key, this));
}
