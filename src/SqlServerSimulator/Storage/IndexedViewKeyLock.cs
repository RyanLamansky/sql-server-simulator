using System.Collections.Concurrent;
using SqlServerSimulator.Parser;

namespace SqlServerSimulator.Storage;

/// <summary>
/// The lock on one key of a unique index over a view, which a statement whose
/// rows give the view that key, or take it away, holds in X to its
/// transaction's end: the view stores no rows here to lock. Another writer of
/// the key waits, whatever its isolation level, and a writer of any other
/// doesn't (probed 2026-12-26 against SQL Server 2025).
/// </summary>
/// <remarks>Registered only while held or awaited, as a <see cref="DefinitionLock"/> is.</remarks>
internal sealed class IndexedViewKeyLock
{
    public readonly LockResource Resource;

    private readonly ConcurrentDictionary<(Index Index, SqlValueKey Key), IndexedViewKeyLock> registry;
    private readonly (Index Index, SqlValueKey Key) name;

    public IndexedViewKeyLock(ConcurrentDictionary<(Index Index, SqlValueKey Key), IndexedViewKeyLock> registry, (Index Index, SqlValueKey Key) name)
    {
        this.registry = registry;
        this.name = name;
        this.Resource = new LockResource { ViewKey = this, GuardsViewKeys = true };
    }

    /// <summary>Takes the lock out of its registry, under the lock manager's gate, once nothing holds or awaits it.</summary>
    public void Unregister() => _ = this.registry.TryRemove(new(this.name, this));
}
