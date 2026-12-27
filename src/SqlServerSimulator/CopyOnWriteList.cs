using System.Collections;
using System.Runtime.CompilerServices;

namespace SqlServerSimulator;

/// <summary>
/// A list of what a shared object holds — a table's constraints, a database's
/// role members — which one session changes while others walk it: metadata
/// views read a table no lock of theirs keeps still, and a grant and a grant
/// meet in one list. Every change publishes a new array, so a walk sees the
/// list as it stood when the walk began, and no change is lost to another made
/// at the same time.
/// </summary>
/// <remarks>
/// A plain <see cref="List{T}"/> in one of these places fails its walkers with
/// "Collection was modified" and, filled by two sessions at once, drops an
/// entry or holds a null one. There is no indexer and no count, each of which
/// would have its user read the list more than once — a spread of a type with
/// a <c>Count</c> sizes its array from it and then enumerates — so a loop by
/// position takes <see cref="Items"/>.
/// </remarks>
[CollectionBuilder(typeof(CopyOnWriteList), nameof(CopyOnWriteList.Create))]
internal sealed class CopyOnWriteList<T>(T[] items) : IEnumerable<T>
{
    private T[] items = items;

    /// <summary>The list as it stands, never changed afterwards.</summary>
    public T[] Items => Volatile.Read(ref this.items);

    public bool IsEmpty => this.Items.Length == 0;

    public Enumerator GetEnumerator() => new(this.Items);

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<T>)this.Items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => this.Items.GetEnumerator();

    public bool Contains(T item) => Array.IndexOf(this.Items, item) >= 0;

    public int IndexOf(T item) => Array.IndexOf(this.Items, item);

    public bool Exists(Predicate<T> match) => Array.Exists(this.Items, match);

    public T? Find(Predicate<T> match) => Array.Find(this.Items, match);

    public T[] FindAll(Predicate<T> match) => Array.FindAll(this.Items, match);

    public int FindIndex(Predicate<T> match) => Array.FindIndex(this.Items, match);

    public void Add(T item) => _ = this.Change(item, static (items, item) => [.. items, item]);

    public void AddRange(T[] added) => _ = this.Change(added, static (items, added) => [.. items, .. added]);

    public void Insert(int index, T item) => _ = this.Change((index, item), static (items, at) => [.. items.AsSpan(0, at.index), at.item, .. items.AsSpan(at.index)]);

    /// <summary>Removes the first entry equal to <paramref name="item"/>, answering whether there was one.</summary>
    public bool Remove(T item) => this.Change(item, static (items, item) =>
        Array.IndexOf(items, item) is >= 0 and var at ? [.. items.AsSpan(0, at), .. items.AsSpan(at + 1)] : items) > 0;

    public void RemoveAt(int index) => _ = this.Change(index, static (items, at) => [.. items.AsSpan(0, at), .. items.AsSpan(at + 1)]);

    /// <summary>Removes the entries <paramref name="match"/> takes, answering how many there were.</summary>
    public int RemoveAll(Predicate<T> match) => this.Change(match, static (items, match) =>
        Array.Exists(items, match) ? Array.FindAll(items, item => !match(item)) : items);

    /// <summary>Puts <paramref name="replacement"/> in the place of <paramref name="replaced"/>, which the list holds.</summary>
    public void Replace(T replaced, T replacement) => _ = this.Change((replaced, replacement), static (items, by) =>
    {
        T[] changed = [.. items];
        changed[Array.IndexOf(items, by.replaced)] = by.replacement;
        return changed;
    });

    /// <summary>
    /// Publishes what <paramref name="edit"/> makes of a draft of the list, in
    /// one step, answering what it changed. It may remove entries and add some
    /// at the end; it runs again on a fresh draft where another change came
    /// between, so it changes nothing but its draft, and one that throws
    /// publishes nothing.
    /// </summary>
    public Edited Edit(Action<List<T>> edit)
    {
        while (true)
        {
            var before = this.Items;
            var draft = new List<T>(before);
            edit(draft);
            T[] after = [.. draft];
            if (ReferenceEquals(Interlocked.CompareExchange(ref this.items, after, before), before))
                return new(before, after);
        }
    }

    /// <summary>What an <see cref="Edit"/> removed, with the place of each, and what it added.</summary>
    internal readonly struct Edited
    {
        public readonly (int Index, T Item)[] Removed;
        public readonly T[] Added;

        public Edited(T[] before, T[] after)
        {
            List<(int, T)> removed = [];
            var kept = 0;
            for (var i = 0; i < before.Length; i++)
            {
                if (kept < after.Length && EqualityComparer<T>.Default.Equals(before[i], after[kept]))
                    kept++;
                else
                    removed.Add((i, before[i]));
            }
            (this.Removed, this.Added) = ([.. removed], after[kept..]);
        }
    }

    /// <summary>Takes back <paramref name="edited"/>, leaving every other change made since: what it added goes, and what it removed returns to about its place.</summary>
    public void TakeBack(Edited edited) => _ = this.Change(edited, static (items, edited) =>
    {
        var kept = new List<T>(items);
        foreach (var added in edited.Added)
            _ = kept.Remove(added);
        foreach (var (index, item) in edited.Removed)
            kept.Insert(Math.Min(index, kept.Count), item);
        return [.. kept];
    });

    /// <summary>Holds <paramref name="replacement"/> alone, with no moment between when the list is empty.</summary>
    public void Refill(T[] replacement) => Volatile.Write(ref this.items, replacement);

    public void Clear() => this.Refill([]);

    // Answers by how many entries the list shrank.
    private int Change<TBy>(TBy by, Func<T[], TBy, T[]> change)
    {
        while (true)
        {
            var before = this.Items;
            var after = change(before, by);
            if (ReferenceEquals(Interlocked.CompareExchange(ref this.items, after, before), before))
                return before.Length - after.Length;
        }
    }

    internal struct Enumerator(T[] items)
    {
        private int position = -1;

        public readonly T Current => items[this.position];

        public bool MoveNext() => ++this.position < items.Length;
    }
}

/// <summary>Builds a <see cref="CopyOnWriteList{T}"/> from a collection expression.</summary>
internal static class CopyOnWriteList
{
    public static CopyOnWriteList<T> Create<T>(ReadOnlySpan<T> items) => new([.. items]);
}
