using SqlServerSimulator.Parser;

namespace SqlServerSimulator.Storage;

/// <summary>
/// The keys a table's live rows carried, when a statement read them, in a
/// unique key naming a computed column that isn't stored, which no seek finds.
/// </summary>
internal sealed class ComputedKeySet(HashSet<SqlValueKey> keys, long keysPutBack)
{
    public readonly HashSet<SqlValueKey> Keys = keys;

    /// <summary><see cref="HeapTable.KeysPutBack"/> as of ahead of the read: a set from before a rollback lacks the keys it restored.</summary>
    public readonly long KeysPutBack = keysPutBack;
}
