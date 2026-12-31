using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Recursive CTE execution: anchor rows feed the first iteration; each
/// subsequent iteration runs the recursive branches against the previous
/// iteration's output until the recursion produces zero rows or
/// <see cref="CteBinding.Recursion"/> trips. The
/// recursive branches arrive apart so each one's parsed plan re-runs
/// unchanged per iteration.
/// </summary>
internal sealed partial class Selection
{
    /// <summary>
    /// Builds a Selection that, when executed, runs the recursive-CTE
    /// fixed-point loop: anchor rows then iteration-bound recursive rows
    /// until empty (or <see cref="CteBinding.Recursion"/> trips Msg 530).
    /// The schema and column names are the anchor's — the recursive-CTE body
    /// parser has already enforced strict per-column type equality (Msg 240)
    /// across the recursive branches.
    /// </summary>
    public static Selection FromRecursiveCte(
        Selection anchor,
        Selection[] recursiveBranches,
        CteBinding binding)
    {
        var schema = anchor.Schema;
        var columnNames = anchor.ColumnNames;
        return new Selection(schema, columnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            (batch, outerResolver) => RunRecursiveCte(anchor, recursiveBranches, binding, batch, outerResolver))
        {
            ColumnMasks = RecursiveMasks(binding.Masks, recursiveBranches, schema.Length),
        };
    }

    /// <summary>
    /// The masks of a recursive CTE's columns: its branches' combined, as a
    /// set operation's are. A mask only a recursive branch brings reaches that
    /// branch again through the self-reference, whose columns were bound before
    /// it was known and may feed any other: one on a column the anchor leaves
    /// clear masks them all, and one that adds to a column's own mask masks
    /// every masked one alike, an unmasked one having read none of them. A
    /// column's classifications are the ones its branches read from elsewhere
    /// than the CTE (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    private static DataMask?[]? RecursiveMasks(DataMask?[]? anchors, Selection[] recursiveBranches, int width)
    {
        var masks = anchors;
        foreach (var branch in recursiveBranches)
            masks = CombinedMasks(masks, branch.ColumnMasks, width);
        if (masks is null)
            return null;
        DataMask? every = null;
        var (spreads, reachesClear, masked) = (false, false, 0);
        for (var i = 0; i < width; i++)
        {
            if (masks[i] is not { Masks: true } mask)
                continue;
            masked++;
            every = DataMask.Merge(every, mask);
            reachesClear |= anchors?[i] is not { Masks: true };
            spreads |= anchors?[i] is not { Masks: true } anchor || !anchor.Covers(mask);
        }
        // One masked column alone that no clear one feeds has only itself to
        // pass its mask on to.
        if (!spreads || (masked == 1 && !reachesClear))
            return masks;
        var spread = every!.AsDefault();
        return Array.ConvertAll(masks, mask => mask is not { Masks: true } && !reachesClear ? mask : DataMask.WithClassified(spread, mask?.Classified ?? []));
    }

    private static IEnumerable<byte[]> RunRecursiveCte(
        Selection anchor,
        Selection[] recursiveBranches,
        CteBinding binding,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        // Phase 1: the anchor's rows are the seed.
        var seed = new List<byte[]>();
        foreach (var rowBytes in anchor.Execute(batch, outerResolver).RowBytes)
            seed.Add(rowBytes);
        foreach (var rowBytes in seed)
            yield return rowBytes;

        // Phase 2: iterate. Each iteration binds CurrentIterationRows to
        // the previous iteration's output, runs all recursive branches,
        // unions their outputs, yields them, and feeds them as the next
        // iteration's input. Stops when an iteration produces no rows.
        var maxRecursion = (batch.InheritedRecursion ?? binding.Recursion).Levels;
        var iteration = 0;
        var current = seed;
        while (current.Count > 0)
        {
            iteration++;
            // MAXRECURSION 0 lets a recursion run without end, which a
            // cancel is the one way out of; an iteration's rows are few, so
            // each one looks rather than riding the row poll's stride.
            batch.ThrowIfCancelled();

            binding.CurrentIterationRows = current;
            batch.RecursiveIterations++;
            var next = new List<byte[]>();
            try
            {
                foreach (var rec in recursiveBranches)
                {
                    var converts = rec.ColumnIsUntypedNull is not null && !rec.Schema.AsSpan().SequenceEqual(anchor.Schema);
                    foreach (var rowBytes in rec.Execute(batch, outerResolver).RowBytes)
                        next.Add(converts ? WithTypedNulls(rowBytes, rec, anchor.Schema) : rowBytes);
                }
            }
            finally
            {
                batch.RecursiveIterations--;
                binding.CurrentIterationRows = null;
            }

            // A level past the limit is Msg 530 only once it produces rows,
            // the levels within it sent: one that comes back empty ends the
            // recursion (probed 2026-10-26 against SQL Server 2025).
            if (next.Count > 0 && maxRecursion > 0 && iteration > maxRecursion)
                throw SimulatedSqlException.MaxRecursionExceeded(maxRecursion);
            foreach (var rowBytes in next)
                yield return rowBytes;

            current = next;
        }
    }

    /// <summary><paramref name="row"/> of a recursive branch, its untyped NULLs in the anchor's types.</summary>
    private static byte[] WithTypedNulls(byte[] row, Selection branch, SqlType[] schema)
    {
        var values = RowDecoder.DecodeRow(branch.Schema, row);
        for (var i = 0; i < values.Length; i++)
        {
            if (branch.ColumnIsUntypedNull![i])
                values[i] = SqlValue.Null(schema[i]);
            else if (values[i].Type != schema[i])
                values[i] = values[i].CoerceTo(schema[i]);
        }
        return RowEncoder.EncodeRow(schema, values);
    }
}
