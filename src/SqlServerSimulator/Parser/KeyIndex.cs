using System.Runtime.CompilerServices;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// The rows of a <see cref="Heap"/> in the order of a key, those sharing one by
/// their addresses, as an index holds them: a B+tree of keys and addresses, the
/// rows' bytes staying in the heap. Not synchronized; <see cref="HeapSeekCache"/>
/// reads and changes it under its gate and hands out copies.
/// </summary>
/// <remarks>
/// A probe may be shorter than the keys, and then stands for every key it
/// begins. <paramref name="collation"/> is the first key column's, where that is
/// text, and <paramref name="descending"/> says which columns the order runs down,
/// null for none.
/// </remarks>
internal sealed class KeyIndex(Collation? collation, bool[]? descending = null)
{
    // How many entries a node holds: larger, an insert moves more, and smaller,
    // a search visits more nodes. A million keys make four levels.
    private const int NodeSize = 64;

    internal abstract class Node
    {
        public int Count;

        // What tells most keys apart by their first column (SqlValue.OrderHead),
        // so that a search compares few of them whole.
        public readonly long[] Heads = new long[NodeSize];
        public readonly SqlValueKey[] Keys = new SqlValueKey[NodeSize];
        public readonly (int Page, int Slot)[] Addresses = new (int, int)[NodeSize];

        /// <summary>How the entry at <paramref name="index"/> compares to another, or to every one of a key without an address.</summary>
        public int Compare(int index, long head, SqlValueKey key, (int Page, int Slot)? address, bool[]? descending) =>
            KeyIndex.Compare(this.Heads[index], this.Keys[index], this.Addresses[index], head, key, address, descending);

        /// <summary>Puts an entry at <paramref name="index"/>, ahead of the one there.</summary>
        public void Insert(int index, long head, SqlValueKey key, (int Page, int Slot) address)
        {
            var after = this.Count++ - index;
            if (after != 0)
            {
                Array.Copy(this.Heads, index, this.Heads, index + 1, after);
                Array.Copy(this.Keys, index, this.Keys, index + 1, after);
                Array.Copy(this.Addresses, index, this.Addresses, index + 1, after);
            }
            (this.Heads[index], this.Keys[index], this.Addresses[index]) = (head, key, address);
        }

        public void RemoveAt(int index)
        {
            var after = --this.Count - index;
            Array.Copy(this.Heads, index + 1, this.Heads, index, after);
            Array.Copy(this.Keys, index + 1, this.Keys, index, after);
            Array.Copy(this.Addresses, index + 1, this.Addresses, index, after);
            this.Keys[this.Count] = default;
        }

        /// <summary>Moves the entries from <paramref name="index"/> on to the empty <paramref name="next"/>.</summary>
        public void MoveTo(Node next, int index)
        {
            next.Count = this.Count - index;
            Array.Copy(this.Heads, index, next.Heads, 0, next.Count);
            Array.Copy(this.Keys, index, next.Keys, 0, next.Count);
            Array.Copy(this.Addresses, index, next.Addresses, 0, next.Count);
            Array.Clear(this.Keys, index, next.Count);
            this.Count = index;
        }
    }

    internal sealed class Leaf : Node
    {
        public Leaf? Next;
        public Leaf? Previous;
    }

    // Entry i is one that child i's all stand at or past and the children before
    // it all ahead of; entry 0 is never compared, child 0 having no lower end.
    private sealed class Branch : Node
    {
        public readonly Node[] Children = new Node[NodeSize];
    }

    private static int Compare(long head, SqlValueKey key, (int Page, int Slot) address, long otherHead, SqlValueKey other, (int Page, int Slot)? otherAddress, bool[]? descending)
    {
        if (head != otherHead && head != SqlValue.NoOrderHead && otherHead != SqlValue.NoOrderHead)
            return head < otherHead ? -1 : 1;
        var compared = descending is null ? HeapSeekCache.CompareKeys(key, other) : HeapSeekCache.CompareKeys(key, other, descending);
        return compared == 0 && otherAddress is { } at ? address.CompareTo(at) : compared;
    }

    private Node root = new Leaf();

    public int Count;

    /// <summary>
    /// A place an entry stands at or could, as of the index when it was found:
    /// ahead of the entry it names, or at the end.
    /// </summary>
    public readonly struct Place
    {
        private readonly Leaf leaf;
        private readonly int index;

        // Past a leaf's last entry is ahead of the next leaf's first.
        internal Place(Leaf leaf, int index) =>
            (this.leaf, this.index) = index == leaf.Count && leaf.Next is { } next ? (next, 0) : (leaf, index);

        /// <summary>Whether no entry stands past it.</summary>
        public bool IsEnd => this.index == this.leaf.Count;

        /// <summary>The key of the entry it is ahead of.</summary>
        public SqlValueKey Key => this.leaf.Keys[this.index];

        /// <summary>The address of the entry it is ahead of.</summary>
        public (int Page, int Slot) Address => this.leaf.Addresses[this.index];

        /// <summary>The place past the entry it is ahead of.</summary>
        public Place Next => new(this.leaf, this.index + 1);

        /// <summary>The place ahead of the entry before it, or null at the start.</summary>
        public Place? Previous =>
            this.index != 0 ? new(this.leaf, this.index - 1)
            : this.leaf.Previous is { } previous ? new(previous, previous.Count - 1)
            : null;

        /// <summary>Whether it is the place <paramref name="other"/> is.</summary>
        public bool Is(Place other) => this.index == other.index && ReferenceEquals(this.leaf, other.leaf);

        /// <summary>Whether an entry stands between it and <paramref name="other"/>, further on in an index of these directions.</summary>
        public bool IsBefore(Place other, bool[]? descending) =>
            ReferenceEquals(this.leaf, other.leaf) ? this.index < other.index
            : !this.IsEnd && (other.IsEnd || this.leaf.Compare(this.index, other.leaf.Heads[other.index], other.Key, other.Address, descending) < 0);

        /// <summary>How many entries stand between it and <paramref name="end"/>, not behind it: past <paramref name="cap"/>, some number that is too.</summary>
        public int CountTo(Place end, int cap = int.MaxValue)
        {
            var count = -(long)this.index;
            for (var leaf = this.leaf; count <= cap; leaf = leaf.Next!)
            {
                if (ReferenceEquals(leaf, end.leaf))
                    return (int)(count + end.index);
                count += leaf.Count;
            }
            return (int)count;
        }

        /// <summary>Appends the entries between it and <paramref name="end"/>, not behind it, up to <paramref name="limit"/>; whether that is all of them.</summary>
        public bool CopyTo(Place end, List<(int Page, int Slot)> addresses, List<SqlValueKey>? keys = null, int limit = int.MaxValue)
        {
            for (var (leaf, from) = (this.leaf, this.index); ; (leaf, from) = (leaf.Next!, 0))
            {
                var ends = ReferenceEquals(leaf, end.leaf);
                var here = (ends ? end.index : leaf.Count) - from;
                var taken = Math.Min(here, limit);
                addresses.AddRange(leaf.Addresses.AsSpan(from, taken));
                keys?.AddRange(leaf.Keys.AsSpan(from, taken));
                limit -= taken;
                if (ends || taken < here)
                    return taken == here;
            }
        }

        /// <summary>As <see cref="CopyTo"/>, the entries before it back to <paramref name="start"/>, not ahead of it, the nearest first.</summary>
        public bool CopyBackTo(Place start, List<(int Page, int Slot)> addresses, List<SqlValueKey> keys, int limit)
        {
            for (var (leaf, from) = (this.leaf, this.index); ; (leaf, from) = (leaf.Previous!, leaf.Previous!.Count))
            {
                var ends = ReferenceEquals(leaf, start.leaf);
                var until = ends ? start.index : 0;
                for (; from > until && limit != 0; limit--)
                {
                    addresses.Add(leaf.Addresses[--from]);
                    keys.Add(leaf.Keys[from]);
                }
                if (ends || from > until)
                    return from == until;
            }
        }
    }

    public Place Start
    {
        get
        {
            var node = this.root;
            while (node is Branch branch)
                node = branch.Children[0];
            return new((Leaf)node, 0);
        }
    }

    public Place End
    {
        get
        {
            var node = this.root;
            while (node is Branch branch)
                node = branch.Children[branch.Count - 1];
            return new((Leaf)node, node.Count);
        }
    }

    /// <summary>
    /// The place ahead of the first entry of <paramref name="key"/>, or of the
    /// one at <paramref name="address"/>, and with <paramref name="past"/> the
    /// place past the last of them, whether or not there are any.
    /// </summary>
    public Place Find(SqlValueKey key, bool past, (int Page, int Slot)? address = null)
    {
        var head = this.HeadOf(key);
        var node = this.root;
        while (node is Branch branch)
            node = branch.Children[this.Search(branch, 1, head, key, address, past) - 1];
        return new((Leaf)node, this.Search(node, 0, head, key, address, past));
    }

    private long HeadOf(SqlValueKey key)
    {
        var head = key.ComponentAt(0).OrderHead(collation);
        return descending is [true, ..] && head != SqlValue.NoOrderHead ? ~head : head;
    }

    // The first entry of the node, from `from` on, that is at the probe or past
    // it, or, `past`, the first past it.
    [MethodImpl(Tiering.OptimizeFirstCall)]
    private int Search(Node node, int from, long head, SqlValueKey key, (int Page, int Slot)? address, bool past)
    {
        // Keys of one text column are compared as texts, which skips what a
        // comparison of whole keys asks of each.
        var text = collation is not null && descending is null && head != SqlValue.NoOrderHead && key.ComponentCount == 1 ? key.ComponentAt(0).ComparedText : null;
        var (low, high) = (from, node.Count);
        while (low < high)
        {
            var middle = (low + high) >> 1;
            int compared;
            if (text is null || node.Heads[middle] != head)
            {
                compared = node.Compare(middle, head, key, address, descending);
            }
            else
            {
                compared = collation!.Compare(node.Keys[middle].ComponentAt(0).ComparedText, text);
                if (compared == 0 && address is { } at)
                    compared = node.Addresses[middle].CompareTo(at);
            }
            if (compared > 0 || (compared == 0 && !past))
                high = middle;
            else
                low = middle + 1;
        }
        return low;
    }

    /// <summary>Puts an entry in its place; one already there is left alone.</summary>
    public void Add(SqlValueKey key, (int Page, int Slot) address)
    {
        if (this.Add(this.root, this.HeadOf(key), key, address) is not { } split)
            return;
        var grown = new Branch();
        grown.Insert(0, 0, default, default);
        grown.Children[0] = this.root;
        InsertChild(grown, 1, split);
        this.root = grown;
    }

    // Adds the entry below the node, and answers the node split off after it
    // where that took one.
    [MethodImpl(Tiering.OptimizeFirstCall)]
    private Node? Add(Node node, long head, SqlValueKey key, (int Page, int Slot) address)
    {
        if (node is Branch branch)
        {
            var child = this.Search(branch, 1, head, key, address, past: true) - 1;
            if (this.Add(branch.Children[child], head, key, address) is not { } split)
                return null;
            child++;
            if (branch.Count < NodeSize)
            {
                InsertChild(branch, child, split);
                return null;
            }
            // Keys that come in order leave full nodes behind them.
            var next = new Branch();
            var kept = child == NodeSize ? NodeSize - 1 : NodeSize / 2;
            branch.MoveTo(next, kept);
            Array.Copy(branch.Children, kept, next.Children, 0, next.Count);
            Array.Clear(branch.Children, kept, next.Count);
            if (child > kept)
                InsertChild(next, child - kept, split);
            else
                InsertChild(branch, child, split);
            return next;
        }

        var leaf = (Leaf)node;
        var index = leaf.Count != 0 && leaf.Compare(leaf.Count - 1, head, key, address, descending) < 0
            ? leaf.Count
            : this.Search(leaf, 0, head, key, address, past: false);
        if (index < leaf.Count && leaf.Compare(index, head, key, address, descending) == 0)
            return null;
        this.Count++;
        if (leaf.Count < NodeSize)
        {
            leaf.Insert(index, head, key, address);
            return null;
        }
        var added = new Leaf { Previous = leaf, Next = leaf.Next };
        _ = leaf.Next?.Previous = added;
        leaf.Next = added;
        var half = index == NodeSize && added.Next is null ? NodeSize : NodeSize / 2;
        leaf.MoveTo(added, half);
        if (index > half || half == NodeSize)
            added.Insert(index - half, head, key, address);
        else
            leaf.Insert(index, head, key, address);
        return added;
    }

    // The child begins at its first entry, that of its first leaf.
    private static void InsertChild(Branch branch, int index, Node child)
    {
        var first = child;
        while (first is Branch inner)
            first = inner.Children[0];
        branch.Insert(index, first.Heads[0], first.Keys[0], first.Addresses[0]);
        Array.Copy(branch.Children, index, branch.Children, index + 1, branch.Count - 1 - index);
        branch.Children[index] = child;
    }

    /// <summary>Takes an entry out, if it is there.</summary>
    /// <remarks>
    /// A node goes only once it is empty, so an index much is deleted from keeps
    /// more of them than it needs, which costs memory until it is built again.
    /// </remarks>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    public void Remove(SqlValueKey key, (int Page, int Slot) address)
    {
        _ = this.Remove(this.root, this.HeadOf(key), key, address);
        if (this.root is Branch { Count: 0 })
            this.root = new Leaf();
    }

    // Takes the entry out below the node; whether that emptied it.
    private bool Remove(Node node, long head, SqlValueKey key, (int Page, int Slot) address)
    {
        if (node is Branch branch)
        {
            var child = this.Search(branch, 1, head, key, address, past: true) - 1;
            if (!this.Remove(branch.Children[child], head, key, address))
                return false;
            branch.RemoveAt(child);
            Array.Copy(branch.Children, child + 1, branch.Children, child, branch.Count - child);
            branch.Children[branch.Count] = null!;
            return branch.Count == 0;
        }

        var leaf = (Leaf)node;
        var index = this.Search(leaf, 0, head, key, address, past: false);
        if (index == leaf.Count || leaf.Compare(index, head, key, address, descending) != 0)
            return false;
        leaf.RemoveAt(index);
        this.Count--;
        if (leaf.Count != 0 || ReferenceEquals(leaf, this.root))
            return false;
        _ = leaf.Previous?.Next = leaf.Next;
        _ = leaf.Next?.Previous = leaf.Previous;
        return true;
    }
}
