using SqlServerSimulator.Parser;

namespace SqlServerSimulator.Storage;

/// <summary>
/// What a write's test of the keys other sessions lock looked at: per index a
/// key lock was held in, the key the write puts there and the one above it,
/// whose lock covers the gap it lands in, and the nonclustered key it takes
/// away, whose lock guards the gap below. The test can wait, so it runs before
/// the heap's latch is taken, where real holds <c>RangeI-N</c> until the key is
/// in the index; a SERIALIZABLE reader locking the range between the two would
/// read on without the row. The write therefore asks once more under the
/// latch (<see cref="StillOpen"/>), which waits for nothing, and is tested
/// again when the answer is no.
/// <para>
/// The reader's half is <see cref="Heap.AwaitWriteInProgress"/>: having locked
/// a key it waits out a write already past that second look, so it finds the
/// row, or the write finds its lock.
/// </para>
/// </summary>
internal sealed class KeyGapTest(HeapTable table)
{
    // Before the first key was looked up: a key written or taken away since
    // may have changed which key is the next.
    private readonly long generation = Volatile.Read(ref table.Heap.MutationGeneration);

    // Before the first lock was tested: one granted since may be on a key the
    // test found free.
    private readonly long granted = Volatile.Read(ref table.KeyLocksGranted);

    // Per group tested, the new key and the one above it, null past the last;
    // a group the write puts no key in is absent from `landing` alone.
    private List<(KeyLockGroup Group, SqlValueKey Key, SqlValueKey? Next)>? landing;
    private List<KeyLockGroup>? tested;

    // The keys of nonclustered indexes the write takes its row off. A reader
    // locking the clustered key waits for the row's own lock, which the write
    // holds; one locking these doesn't.
    private List<(KeyLockGroup Group, SqlValueKey Key)>? leaving;

    // Whether each new key still lands below the key it was found to: no write
    // since put a row between the two or took the upper one away. The journal
    // tells, or the test is made again.
    private bool GapsStand(Heap heap)
    {
        if (this.landing is null || heap.MutationGeneration == this.generation)
            return true;
        List<byte[]>? written = null;
        if (!heap.CollectImagesSince(this.generation, ref written))
            return false;
        foreach (var image in written ?? [])
        {
            foreach (var (group, key, next) in this.landing)
            {
                if (group.TryReadKey(image, out var moved) && HeapSeekCache.CompareKeys(moved, key) >= 0
                    && (next is not { } above || HeapSeekCache.CompareKeys(moved, above) <= 0))
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>Notes that <paramref name="group"/>'s locks were tested.</summary>
    public void Note(KeyLockGroup group) => (this.tested ??= new(1)).Add(group);

    /// <summary>Notes that the write's <paramref name="key"/> in <paramref name="group"/> lands below <paramref name="next"/>.</summary>
    public void NoteLanding(KeyLockGroup group, SqlValueKey key, SqlValueKey? next) => (this.landing ??= new(1)).Add((group, key, next));

    /// <summary>Notes that the write takes its row off <paramref name="key"/> in <paramref name="group"/>.</summary>
    public void NoteLeaving(KeyLockGroup group, SqlValueKey key) => (this.leaving ??= new(1)).Add((group, key));

    /// <summary>
    /// Under the heap's latch, before the write: whether <paramref name="test"/>
    /// still answers for the locks held on <paramref name="table"/>'s keys, a
    /// null one having found none.
    /// </summary>
    public static bool StillOpen(KeyGapTest? test, HeapTable table, LockManager manager, SessionToken session)
    {
        if (Volatile.Read(ref table.ActiveKeyRangeLocks) == 0)
            return true;
        if (test is null)
            return false;
        // No lock is new, so none covers the key: a range lock that did would be
        // on the key above it too, as that stood when it was tested, and a
        // session splitting its own range by a key locks that key.
        if (Volatile.Read(ref table.KeyLocksGranted) == test.granted)
            return true;
        if (!test.GapsStand(table.Heap))
            return false;
        foreach (var (_, group) in table.KeyLockGroups)
        {
            if (Volatile.Read(ref group.Holds) != 0 && test.tested?.Contains(group) != true)
                return false;
        }
        foreach (var (group, key, next) in test.landing ?? [])
        {
            if ((group.Find(key) is { } own && manager.HasIncompatibleHolderOtherThan(own, LockMode.Exclusive, session))
                || (group.Find(next) is { } above && manager.HasIncompatibleHolderOtherThan(above, LockMode.RangeInsertNull, session)))
            {
                return false;
            }
        }
        foreach (var (group, key) in test.leaving ?? [])
        {
            if (group.Find(key) is { } left && manager.HasIncompatibleHolderOtherThan(left, LockMode.Exclusive, session))
                return false;
        }
        return true;
    }
}
