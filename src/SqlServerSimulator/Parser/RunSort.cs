using System.Buffers;
using System.Numerics;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Sorts rows as real's Sort operator does, for the order it leaves rows of
/// equal keys in, which is neither the one they arrived in nor chance: it
/// follows from the keys alone.
/// </summary>
/// <remarks>
/// <para>
/// The rows are split into the ascending runs they arrive in. A finished run
/// that meets one of its own size class, its length to a power of two, merges
/// with it, and the result goes on to its own class; what is left at the end
/// merges from the smallest class up, the larger run on the left. A merge takes
/// the row of the left run first where the two begin with equal keys, and
/// after that stays with the run it took the last row from. So a hundred rows
/// of ten keys in turn leave each other key's rows in the order they arrived
/// and those between in reverse.
/// </para>
/// <para>
/// Inferred from what queries answer, and exact for each of some thirty
/// thousand inputs tried of up to 20,000 rows (probed 2026-12-26 against SQL
/// Server 2025, in serial plans). Real departs from it past about 350 KB of
/// rows, its sort then working in parts, so <see cref="MaxRows"/> is where a
/// caller stops asking for it.
/// </para>
/// </remarks>
internal static class RunSort
{
    /// <summary>The most rows a caller sorts so.</summary>
    public const int MaxRows = 20_000;

    /// <summary>The most rows a <c>TOP</c> or <c>FETCH</c> written as a constant returns through <see cref="SortTop"/>.</summary>
    public const int MaxTopRows = 100;

    /// <summary>Puts <paramref name="rows"/> in the order of <paramref name="keys"/>, equal ones as real leaves them.</summary>
    public static void Sort<T, TComparer>(Span<T> rows, TComparer keys)
        where TComparer : IComparer<T>
    {
        if (rows.Length < 2)
            return;
        // Each run is a list through `next`, whose length and ends its class keeps.
        var next = ArrayPool<int>.Shared.Rent(rows.Length);
        try
        {
            var head = Merged(rows, keys, next);
            if (head < 0)
                return;
            var sorted = ArrayPool<T>.Shared.Rent(rows.Length);
            for (var i = 0; i < rows.Length; i++)
            {
                sorted[i] = rows[head];
                head = next[head];
            }
            sorted.AsSpan(0, rows.Length).CopyTo(rows);
            ArrayPool<T>.Shared.Return(sorted, clearArray: true);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(next);
        }
    }

    /// <inheritdoc cref="Sort{T, TComparer}(Span{T}, TComparer)"/>
    public static void Sort<T>(List<T> rows, Comparison<T> keys) =>
        Sort(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(rows), new Comparing<T>(keys));

    /// <summary>
    /// Puts the first rows a <c>TOP</c> reads, one more than it returns, in the
    /// order its own sort does: the reverse of what sorting them descending gives.
    /// </summary>
    public static void SortTop<T, TComparer>(Span<T> rows, TComparer keys)
        where TComparer : IComparer<T>
    {
        Sort(rows, new Descending<T, TComparer>(keys));
        rows.Reverse();
    }

    // The first row of the merged list, or -1 where the rows are one run as they are.
    private static int Merged<T, TComparer>(ReadOnlySpan<T> rows, TComparer keys, int[] next)
        where TComparer : IComparer<T>
    {
        Span<int> heads = stackalloc int[33];
        Span<int> lengths = stackalloc int[33];
        lengths.Clear();
        for (var start = 0; start < rows.Length;)
        {
            var end = start + 1;
            while (end < rows.Length && keys.Compare(rows[end - 1], rows[end]) <= 0)
            {
                next[end - 1] = end;
                end++;
            }
            if (start == 0 && end == rows.Length)
                return -1;
            next[end - 1] = -1;

            var (head, length) = (start, end - start);
            var size = SizeClass(length);
            for (; lengths[size] != 0; size = SizeClass(length))
            {
                head = Merge(rows, keys, next, heads[size], head);
                length += lengths[size];
                lengths[size] = 0;
            }
            (heads[size], lengths[size]) = (head, length);
            start = end;
        }

        var merged = -1;
        for (var size = 0; size < lengths.Length; size++)
        {
            if (lengths[size] != 0)
                merged = merged < 0 ? heads[size] : Merge(rows, keys, next, heads[size], merged);
        }
        return merged;
    }

    private static int SizeClass(int length) => BitOperations.Log2((uint)length);

    private static int Merge<T, TComparer>(ReadOnlySpan<T> rows, TComparer keys, int[] next, int left, int right)
        where TComparer : IComparer<T>
    {
        var head = -1;
        var last = -1;
        var fromRight = false;
        while (left >= 0 && right >= 0)
        {
            var comparison = keys.Compare(rows[left], rows[right]);
            fromRight = comparison == 0 ? fromRight : comparison > 0;
            var taken = fromRight ? right : left;
            if (last < 0)
                head = taken;
            else
                next[last] = taken;
            last = taken;
            if (fromRight)
                right = next[right];
            else
                left = next[left];
        }
        next[last] = left >= 0 ? left : right;
        return head;
    }

    private readonly struct Comparing<T>(Comparison<T> keys) : IComparer<T>
    {
        public int Compare(T? x, T? y) => keys(x!, y!);
    }

    private readonly struct Descending<T, TComparer>(TComparer keys) : IComparer<T>
        where TComparer : IComparer<T>
    {
        public int Compare(T? x, T? y) => keys.Compare(y, x);
    }
}
