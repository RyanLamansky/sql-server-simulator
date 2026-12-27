namespace SqlServerSimulator.Storage;

/// <summary>
/// What a session's uncommitted writes of one row took away
/// (<see cref="HeapTable.SupersededKeyImages"/>): the image it had before the
/// first of them, which a rollback brings back; the one before the last; and
/// between them each one that stood under
/// another key of some index, whose key real keeps locked
/// as a ghost (probed 2026-12-24 against SQL Server 2025: with a
/// key moved from 1 to 50 to 60, another session's read, write or insert of 1
/// or 50 waits), or that stood as the transaction set a savepoint, a rollback
/// to which brings it back. Enumerates them, the first image last.
/// </summary>
internal readonly struct SupersededRow(byte[] image, long uniquifier, LockResource rowLock, int savepoints)
{
    // How far back along the images between a key is looked for before it is
    // kept again: a row moved to and fro keeps each key once.
    private const int KeysCompared = 16;

    /// <summary>The row before the session's first write of it.</summary>
    public readonly byte[] Image = image;

    /// <summary>
    /// The row's <see cref="Heap.Uniquifiers"/> entry before the session's first
    /// write of it, and so where it stood among the rows sharing its clustered
    /// key: ahead of any place a write since has given it.
    /// </summary>
    public readonly long Uniquifier = uniquifier;

    /// <summary>The row's lock, which the session holds X on.</summary>
    public readonly LockResource Lock = rowLock;

    // How many savepoints the transaction had set as the session last wrote the
    // row (SimulatedDbTransaction.SavepointsSet).
    private readonly int savepoints = savepoints;

    // The row before the session's last write of it, when that isn't the first,
    // and the images between, newest first. Never changed once linked, so
    // another session walks them while the owner's next write puts a longer
    // chain in the registry.
    private readonly Moved? last;

    // Every key an image of the row has had, by its hash (HeapTable.AddKeyHashes),
    // once there are too many images to look through at each write. The owner's
    // alone, unlike the images.
    private readonly HashSet<int>? keysHad;

    private SupersededRow(byte[] image, long uniquifier, LockResource rowLock, int savepoints, Moved last, HashSet<int>? keysHad)
        : this(image, uniquifier, rowLock, savepoints)
    {
        this.last = last;
        this.keysHad = keysHad;
    }

    /// <summary>The row before the session's last write of it: as it was deleted, for a deleted one.</summary>
    public byte[] Latest => this.last?.Image ?? this.Image;

    /// <summary>
    /// This row with <paramref name="image"/>, which its session is about to
    /// rewrite or delete in turn, its transaction having set
    /// <paramref name="savepoints"/> savepoints by now.
    /// </summary>
    public SupersededRow Then(HeapTable table, byte[] image, int savepoints)
    {
        var between = this.last;
        // The image before the last write until now stays only for a savepoint
        // it stood at or for a key the others don't hold.
        if (between is { StoodAtSavepoint: false } && (!table.KeysDiffer(between.Image, image) || this.HoldsKeysOf(table, between)))
            between = between.Earlier;
        var moved = new Moved(image, between, savepoints != this.savepoints);
        var keysHad = this.keysHad;
        if (keysHad is null && moved.Count > KeysCompared)
        {
            keysHad = [];
            foreach (var had in this)
                table.AddKeyHashes(had, keysHad);
        }
        if (keysHad is not null)
            table.AddKeyHashes(image, keysHad);
        return new(this.Image, this.Uniquifier, this.Lock, savepoints, moved, keysHad);
    }

    /// <summary>Whether an image of the row had the <paramref name="ordinals"/> columns as <paramref name="after"/> does; for the owner to ask.</summary>
    public bool HadKey(HeapTable table, int[] ordinals, byte[] after)
    {
        if (this.keysHad is not null)
            return this.keysHad.Contains(table.KeyHash(ordinals, after));
        foreach (var image in this)
        {
            if (!table.KeyDiffers(ordinals, image, after))
                return true;
        }
        return false;
    }

    private bool HoldsKeysOf(HeapTable table, Moved candidate)
    {
        if (!table.KeysDiffer(this.Image, candidate.Image))
            return true;
        var compared = 0;
        for (var other = candidate.Earlier; other is not null && compared < KeysCompared; other = other.Earlier, compared++)
        {
            if (!table.KeysDiffer(other.Image, candidate.Image))
                return true;
        }
        return false;
    }

    public Enumerator GetEnumerator() => new(this);

    /// <summary>One later image of a row, whether a savepoint was set while it stood, and the ones before it.</summary>
    public sealed class Moved(byte[] image, Moved? earlier, bool stoodAtSavepoint)
    {
        public readonly bool StoodAtSavepoint = stoodAtSavepoint;
        public readonly byte[] Image = image;
        public readonly Moved? Earlier = earlier;
        public readonly int Count = (earlier?.Count ?? 0) + 1;
    }

    public struct Enumerator(SupersededRow row)
    {
        private readonly SupersededRow row = row;
        private Moved? at;
        private bool begun;
        private bool ended;

        public readonly byte[] Current => this.at is { } link ? link.Image : this.row.Image;

        public bool MoveNext()
        {
            this.at = this.begun ? this.at?.Earlier : this.row.last;
            this.begun = true;
            return this.at is not null || (!this.ended && (this.ended = true));
        }
    }
}
