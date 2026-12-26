namespace SqlServerSimulator.Parser;

/// <summary>
/// Where an ordered read of an index stands: on the row it passed last, by its
/// key and, among rows sharing one, its address, the row locator real orders
/// them by.
/// </summary>
internal readonly struct KeyPosition(SqlValueKey key, (int Page, int Slot) address)
{
    /// <summary>The key over the ordinals of the <see cref="KeyRun"/> it was read from.</summary>
    public readonly SqlValueKey Key = key;

    /// <summary>The row's address.</summary>
    public readonly (int Page, int Slot) Address = address;

    /// <summary>How two positions compare in an index read forward, which runs down the columns <paramref name="descending"/> says.</summary>
    public int CompareTo(KeyPosition other, bool[]? descending = null) =>
        HeapSeekCache.CompareKeys(this.Key, other.Key, descending) is var compared and not 0 ? compared : this.Address.CompareTo(other.Address);
}

/// <summary>
/// The next rows an ordered read meets, in the order it reads them, as the
/// index held them at one generation of the heap
/// (<see cref="HeapSeekCache.RowsPast"/>). The lists may be the cache's own,
/// shared with other readers, and are never written.
/// </summary>
internal sealed class KeyRun(
    HeapSeekCache.CacheEntry entry, List<(int Page, int Slot)> addresses, List<SqlValueKey> keys, int start, int end, bool fromEnd, bool last)
{
    /// <summary>The cache entry the rows come from, which a read keeps to, so that rows sharing a key stay in one order.</summary>
    public readonly HeapSeekCache.CacheEntry Entry = entry;

    /// <summary>
    /// The heap's <see cref="Storage.Heap.MutationGeneration"/> the rows are
    /// of: while it stands, each is under its key and no other lies between.
    /// </summary>
    public readonly long Generation = entry.Generation;

    /// <summary>Whether nothing follows these rows.</summary>
    public readonly bool Last = last;

    public readonly int Count = end - start;

    /// <summary>The row at <paramref name="index"/>.</summary>
    public KeyPosition this[int index]
    {
        get
        {
            var at = fromEnd ? end - 1 - index : start + index;
            return new(keys[at], addresses[at]);
        }
    }
}
