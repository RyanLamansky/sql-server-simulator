using SqlServerSimulator.Parser;

namespace SqlServerSimulator.Storage;

/// <summary>
/// The keys a table's live rows carried, when a statement read them, in a
/// unique key naming a computed column that isn't stored, which no seek finds.
/// </summary>
internal sealed class ComputedKeySet(long keysPutBack)
{
    /// <summary>The keys, each with a row that carries it, or null for one the statement has added since.</summary>
    public readonly Dictionary<SqlValueKey, (int Page, int Slot)?> Keys = [];

    /// <summary><see cref="HeapTable.KeysPutBack"/> as of ahead of the read: a set from before a rollback lacks the keys it restored.</summary>
    public readonly long KeysPutBack = keysPutBack;
}
