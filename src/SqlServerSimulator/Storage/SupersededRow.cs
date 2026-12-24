namespace SqlServerSimulator.Storage;

/// <summary>
/// What a session's uncommitted writes of one row took away
/// (<see cref="HeapTable.SupersededKeyImages"/>): the image it had before the
/// first of them, which a rollback brings back, and each later image that
/// stood under another key of some index, which a rollback to a savepoint may
/// and whose key real keeps locked as a ghost all the same (probed 2026-12-24
/// against SQL Server 2025: with a key moved from 1 to 50 to 60, another
/// session's read, write or insert of 1 or 50 waits). Enumerates them, the
/// first image last.
/// </summary>
internal readonly struct SupersededRow(byte[] image, LockResource rowLock, SupersededRow.Moved? moved = null)
{
    /// <summary>The row before the session's first write of it.</summary>
    public readonly byte[] Image = image;

    /// <summary>The row's lock, which the session holds X on.</summary>
    public readonly LockResource Lock = rowLock;

    // Newest first, and never changed once linked, so another session walks it
    // while the owner's next write puts a longer chain in the registry.
    private readonly Moved? moved = moved;

    /// <summary>The last image kept: the row under the key it was deleted at, for a deleted one.</summary>
    public byte[] Latest => this.moved?.Image ?? this.Image;

    /// <summary>This row with <paramref name="image"/>, which its session is about to rewrite or delete in turn.</summary>
    public SupersededRow Then(byte[] image) => new(this.Image, this.Lock, new Moved(image, this.moved));

    public Enumerator GetEnumerator() => new(this);

    /// <summary>One later image of a row, and the ones before it.</summary>
    public sealed class Moved(byte[] image, Moved? earlier)
    {
        public readonly byte[] Image = image;
        public readonly Moved? Earlier = earlier;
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
            this.at = this.begun ? this.at?.Earlier : this.row.moved;
            this.begun = true;
            return this.at is not null || (!this.ended && (this.ended = true));
        }
    }
}
