using SqlServerSimulator.Parser;

namespace SqlServerSimulator.Storage;

/// <summary>
/// The keys someone looks for among the rows open transactions have taken away
/// (<see cref="HeapTable.SupersededRows"/>): some of one, or those from
/// <paramref name="lower"/> to <paramref name="upper"/>, null for no end, of
/// the columns at <paramref name="ordinals"/> read as <paramref name="commons"/>.
/// </summary>
internal readonly struct SoughtKeys(int[] ordinals, SqlType[] commons, SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive)
{
    public readonly int[] Ordinals = ordinals;
    public readonly SqlType[] Commons = commons;
    public readonly SqlValueKey? Lower = lower;
    public readonly bool LowerInclusive = lowerInclusive;
    public readonly SqlValueKey? Upper = upper;
    public readonly bool UpperInclusive = upperInclusive;

    /// <summary>The keys looked for one by one, or null for a range.</summary>
    public readonly SqlValueKey[]? Each;

    public SoughtKeys(int[] ordinals, SqlType[] commons, params SqlValueKey[] each)
        : this(ordinals, commons, null, false, null, false) => this.Each = each;
}

/// <summary>
/// Indexes of the rows open transactions have taken away from a table
/// (<see cref="HeapTable.SupersededKeyImages"/>), by the keys they are looked
/// for by: without one, each key a statement looked up, and each row it
/// inserted, read every image of a large delete still open.
/// </summary>
/// <remarks>
/// An index says only which addresses to look at, and the images there are what
/// answers, so an entry outliving its image costs a look and no more: a row's
/// release leaves the indexes alone, and they all go with the last of the
/// images, or once they have been given more than they were built with. What may
/// not happen is an image without its entry. A writer puts the image in the
/// registry and then looks for indexes, and an index is reachable before it
/// reads the registry, so one of the two sees the other.
/// </remarks>
internal sealed class SupersededKeys
{
    /// <summary>How many images a walk of them all reads before it counts as a long one.</summary>
    private const int LongWalk = 256;

    // The long walks it takes to have an index: building one costs several.
    private const int WalksBorne = 2;

    // Each costs every write of a row, so tables read by many keys do without the rest.
    private const int MostIndexes = 8;

    private const int FewestAdded = 1024;

    private sealed class ByKey(int[] ordinals, SqlType[] commons)
    {
        public readonly Lock Gate = new();
        public readonly int[] Ordinals = ordinals;
        public readonly SqlType[] Commons = commons;
        // Who last took a row away, the one session its images can be found under.
        private readonly Dictionary<(int Page, int Slot), SessionToken> owners = [];
        private readonly KeyIndex index = new(commons[0].Category == SqlTypeCategory.String ? commons[0].Collation : null);
        private int builtWith;
        private int added;

        public bool IsFor(in SoughtKeys sought)
        {
            if (!this.Ordinals.AsSpan().SequenceEqual(sought.Ordinals))
                return false;
            for (var i = 0; i < this.Commons.Length; i++)
            {
                if (!Selection.SameKeyType(this.Commons[i], sought.Commons[i]))
                    return false;
            }
            return true;
        }

        /// <summary>Reads every image there is, under the <see cref="Gate"/>.</summary>
        public void Fill(HeapTable table)
        {
            foreach (var (owner, images) in table.SupersededKeyImages)
            {
                foreach (var (address, superseded) in images)
                {
                    this.owners[address] = owner;
                    foreach (var image in superseded)
                        this.index.Add(HeapSeekCache.ComputeKey(image, this.Ordinals, this.Commons, table.StoredColumns, table.Heap), address);
                }
            }
            this.builtWith = this.index.Count;
        }

        /// <summary>Enters an image; false once the index has grown enough to be worth building again.</summary>
        public bool Add(HeapTable table, SessionToken owner, (int Page, int Slot) address, byte[] image)
        {
            var key = HeapSeekCache.ComputeKey(image, this.Ordinals, this.Commons, table.StoredColumns, table.Heap);
            lock (this.Gate)
            {
                this.index.Add(key, address);
                this.owners[address] = owner;
                return ++this.added <= Math.Max(FewestAdded, this.builtWith);
            }
        }

        /// <summary>Where the keys were, and whose rows they were: those of <paramref name="session"/> where it asks for its <paramref name="own"/>, or else the others'.</summary>
        public List<((int Page, int Slot) Address, SessionToken Owner)> Find(in SoughtKeys sought, SessionToken session, bool own)
        {
            var found = new List<(int Page, int Slot)>();
            var rows = new List<((int Page, int Slot) Address, SessionToken Owner)>();
            lock (this.Gate)
            {
                if (sought.Each is { } keys)
                {
                    foreach (var key in keys)
                        _ = this.index.Find(key, past: false).CopyTo(this.index.Find(key, past: true), found);
                }
                else
                {
                    var from = sought.Lower is { } lower ? this.index.Find(lower, past: !sought.LowerInclusive) : this.index.Start;
                    var to = sought.Upper is { } upper ? this.index.Find(upper, past: sought.UpperInclusive) : this.index.End;
                    if (from.IsBefore(to, null))
                        _ = from.CopyTo(to, found);
                }
                // A row that had two of the keys is one to look at.
                var met = found.Count > 1 ? new HashSet<(int Page, int Slot)>(found.Count) : null;
                foreach (var address in found)
                {
                    if (met?.Add(address) != false && this.owners.TryGetValue(address, out var owner) && ReferenceEquals(owner, session) == own)
                        rows.Add((address, owner));
                }
            }
            return rows;
        }
    }

    // Replaced whole under `gate`, and read by writers without it.
    private volatile ByKey[]? indexes;
    private readonly Lock gate = new();
    private int longWalks;

    /// <summary>Has an index built the first time a key is looked for, for tests of few rows.</summary>
    internal bool BuildsAtOnce;

    /// <summary>Notes that a walk of every image has read <paramref name="images"/> of them.</summary>
    public void NoteWalked(int images)
    {
        if (images == LongWalk)
            _ = Interlocked.Increment(ref this.longWalks);
    }

    /// <summary>All the rows with an image of a key <paramref name="sought"/>, others maybe among them, each with the session to look for its images under; null for the caller to read every image.</summary>
    public List<((int Page, int Slot) Address, SessionToken Owner)>? Find(HeapTable table, in SoughtKeys sought, SessionToken session, bool own)
    {
        if (this.indexes is { } indexes)
        {
            foreach (var index in indexes)
            {
                if (index.IsFor(sought))
                    return index.Find(sought, session, own);
            }
        }
        else if (Volatile.Read(ref this.longWalks) < WalksBorne && !this.BuildsAtOnce)
        {
            return null;
        }
        return this.Build(table, sought)?.Find(sought, session, own);
    }

    private ByKey? Build(HeapTable table, in SoughtKeys sought)
    {
        for (var i = 0; i < sought.Ordinals.Length; i++)
        {
            // An image that didn't convert would fail the statement writing it.
            if (sought.Ordinals[i] is not (>= 0 and var ordinal) || !Selection.ConvertsWithoutError(table.StoredColumns[ordinal].Type, sought.Commons[i]))
                return null;
        }
        var built = new ByKey(sought.Ordinals, sought.Commons);
        // Held from before the index can be found until it is whole.
        lock (built.Gate)
        {
            lock (this.gate)
            {
                foreach (var index in this.indexes ?? [])
                {
                    if (index.IsFor(sought))
                        return index;
                }
                if (this.indexes is { Length: MostIndexes })
                    return null;
                this.indexes = [.. this.indexes ?? [], built];
            }
            Interlocked.MemoryBarrier();
            try
            {
                built.Fill(table);
            }
            catch
            {
                this.Drop();
                throw;
            }
        }
        return built;
    }

    /// <summary>Enters an image its writer has just put in the registry.</summary>
    public void Note(HeapTable table, SessionToken owner, (int Page, int Slot) address, byte[] image)
    {
        Interlocked.MemoryBarrier();
        if (this.indexes is not { } indexes)
            return;
        var keep = true;
        foreach (var index in indexes)
            keep &= index.Add(table, owner, address, image);
        if (!keep)
            this.Drop();
    }

    /// <summary>Lets the indexes go, for whoever looks next to begin again.</summary>
    public void Drop()
    {
        if (this.indexes is null && Volatile.Read(ref this.longWalks) == 0)
            return;
        lock (this.gate)
        {
            this.indexes = null;
            Volatile.Write(ref this.longWalks, 0);
        }
    }
}
