using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// A DML statement whose client reads its OUTPUT rows as they come writes each
// row as it sends it (WritesAsItSends): the shapes real's plans give that
// pipeline, and the target walk it reads its rows through.
partial class Simulation
{
    /// <summary>
    /// When a DML statement writing as it sends (<see cref="WritesAsItSends"/>)
    /// writes its rows, which is the shape of real's plan for it (probed
    /// 2026-10-09 against SQL Server 2025, an <c>UPDATE</c> or <c>DELETE</c> of
    /// 2,000 rows a reader is two rows into).
    /// </summary>
    private enum WriteOrder : byte
    {
        /// <summary>
        /// Every row before the first goes out: an <c>UPDATE</c> of a
        /// clustered or unique key, which real sorts and collapses whole; a
        /// system-versioned target, whose current rows real writes whole
        /// before the history rows go out with the rows; a cascading foreign
        /// key's parent; an indexed view over the target.
        /// </summary>
        WholeFirst,

        /// <summary>
        /// Every qualifying row read first, held in U, and each written as it
        /// goes out: real's spool between the read and the write when the
        /// write could meet its own rows again — an <c>UPDATE</c> of a
        /// nonclustered index's column, a subquery in the statement — the
        /// rows ahead holding U and reading as they were read.
        /// </summary>
        ReadsFirst,

        /// <summary>
        /// Each row read, locked and written as it goes out, the rows ahead
        /// untouched: another session's write to one goes in, and is read as
        /// written when the statement reaches it.
        /// </summary>
        AsRead,
    }

    /// <summary>
    /// The <see cref="WriteOrder"/> of a single-table <c>UPDATE</c> setting
    /// <paramref name="setOrdinals"/> of <paramref name="table"/>, whose
    /// <c>WHERE</c> or <c>SET</c> list holds a subquery when
    /// <paramref name="readsSubquery"/> says so (<see cref="ReadsSubquery"/>).
    /// </summary>
    private static WriteOrder UpdateWriteOrder(BatchContext batch, HeapTable table, IReadOnlyList<int> setOrdinals, bool readsSubquery, Selection.DmlTopLimit? top)
    {
        if (table.SystemVersioning is not null
            || !table.DependentIndexedViews.IsEmpty
            || table.IsMemoryOptimized
            || HasAfterTrigger(batch, table, TriggerActions.Update)
            || HasInsteadOfTrigger(batch, table, TriggerActions.Update))
        {
            return WriteOrder.WholeFirst;
        }
        foreach (var key in table.KeyConstraints)
        {
            if (SetsAnyOf(table, setOrdinals, key.FullOrdinals))
                return WriteOrder.WholeFirst;
        }
        var order = WriteOrder.AsRead;
        foreach (var index in table.Indexes)
        {
            if (index.IsDisabled)
                continue;
            if (SetsAnyOf(table, setOrdinals, index.KeyFullOrdinals))
            {
                if (index.IsClustered || index.IsUnique)
                    return WriteOrder.WholeFirst;
                order = WriteOrder.ReadsFirst;
            }
            else if (SetsAnyOf(table, setOrdinals, index.IncludedColumnOrdinals))
            {
                order = WriteOrder.ReadsFirst;
            }
        }
        if (!table.XmlIndexes.IsEmpty || !table.SpatialIndexes.IsEmpty || !table.JsonIndexes.IsEmpty || !table.VectorIndexes.IsEmpty)
            return WriteOrder.WholeFirst;
        return order == WriteOrder.AsRead && (top is { Percent: true } || readsSubquery) ? WriteOrder.ReadsFirst : order;
    }

    /// <summary>
    /// The <see cref="WriteOrder"/> of a joined <c>UPDATE</c> or
    /// <c>DELETE</c> whose single-table form writes in <paramref name="single"/>
    /// order: its join is read whole here before the first row is written,
    /// each row's U held until its write when real's plan spools the read —
    /// the single-table form's reasons, or another source reading the target
    /// table — and left free otherwise, as real's unspooled join leaves the
    /// rows ahead of it (probed 2026-10-09 against SQL Server 2025: a self-join
    /// two rows into its 2,000 rows held U on the 1,980 ahead, a join to
    /// another table nothing ahead).
    /// </summary>
    private static WriteOrder JoinedWriteOrder(WriteOrder single, FromSource[] sources, int targetIndex, HeapTable table)
    {
        if (single != WriteOrder.AsRead)
            return single;
        for (var i = 0; i < sources.Length; i++)
        {
            if (i != targetIndex && ReferenceEquals(sources[i].BackingTable, table))
                return WriteOrder.ReadsFirst;
        }
        return WriteOrder.AsRead;
    }

    /// <summary>
    /// The <see cref="WriteOrder"/> of a single-table <c>DELETE</c> from
    /// <paramref name="table"/>, whose <c>WHERE</c> holds a subquery when
    /// <paramref name="readsSubquery"/> says so.
    /// </summary>
    private static WriteOrder DeleteWriteOrder(BatchContext batch, HeapTable table, bool readsSubquery, Selection.DmlTopLimit? top)
    {
        if (table.SystemVersioning is not null
            || !table.DependentIndexedViews.IsEmpty
            || table.IsMemoryOptimized
            || table.GraphKind == GraphTableKind.Node
            || HasAfterTrigger(batch, table, TriggerActions.Delete)
            || HasInsteadOfTrigger(batch, table, TriggerActions.Delete))
        {
            return WriteOrder.WholeFirst;
        }
        foreach (var key in table.IncomingForeignKeys)
        {
            if (key is { IsDisabled: false, DeleteAction: not ReferentialAction.NoAction })
                return WriteOrder.WholeFirst;
        }
        return top is { Percent: true } || readsSubquery ? WriteOrder.ReadsFirst : WriteOrder.AsRead;
    }

    /// <summary>
    /// Whether a <c>DELETE</c> writing as it sends sends each row before it
    /// deletes it, as real's plan does for a table with no nonclustered index
    /// (probed 2026-10-09 against SQL Server 2025, a foreign key referencing
    /// the table or none: a reader two rows into 2,000 deleted rows of 2,010
    /// bytes leaves 20 held in X and 19 gone, as a heap's do; with a
    /// nonclustered index, 20 gone). A row a foreign key's child still
    /// references is refused before it is sent (<see cref="CheckBeforeSending"/>),
    /// as real's is; a table referencing itself, or with a block predicate
    /// to judge the row first, deletes it before sending it.
    /// </summary>
    private static bool SendsBeforeDeleting(BatchContext batch, HeapTable table)
    {
        if (ReferencesItself(table) || RowSecurity.For(batch, table)?.BlockFor(BlockOperation.BeforeDelete) is not null)
            return false;
        foreach (var key in table.KeyConstraints)
        {
            if (!key.IsClustered)
                return false;
        }
        foreach (var index in table.Indexes)
        {
            if (!index.IsClustered && !index.IsDisabled)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Refuses, ahead of sending it, a row a <c>DELETE</c> sends before
    /// deleting (<see cref="SendsBeforeDeleting"/>) that a foreign key's child
    /// still references, as real's plan checks the key before the row goes
    /// out (probed 2026-10-09 against SQL Server 2025: a delete of 2,000 rows
    /// whose 1,500th is referenced sends 1,499, then Msg 547).
    /// </summary>
    private static void CheckBeforeSending(ParserContext context, HeapTable table, SqlValue[]? fullOld)
    {
        if (!table.IncomingForeignKeys.IsEmpty && fullOld is not null)
            EnforceIncomingForeignKeysOnDelete(table, [fullOld], context, "DELETE", depth: 0);
    }

    /// <summary>
    /// Whether <paramref name="setOrdinals"/> sets a column of
    /// <paramref name="ordinals"/>, a computed one among them taken as set
    /// whenever anything is.
    /// </summary>
    private static bool SetsAnyOf(HeapTable table, IReadOnlyList<int> setOrdinals, int[] ordinals)
    {
        foreach (var ordinal in ordinals)
        {
            if (setOrdinals.Count != 0 && table.Columns[ordinal].Computed is not null)
                return true;
            for (var i = 0; i < setOrdinals.Count; i++)
            {
                if (setOrdinals[i] == ordinal)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether any of <paramref name="nodes"/> holds a subquery or calls a
    /// function whose body does, which real's
    /// plan spools the write's read ahead of (probed 2026-10-09 against SQL
    /// Server 2025 for one reading the target; one reading only another table
    /// is taken the same way here). A plan asks once and keeps the answer.
    /// </summary>
    private static bool ReadsSubquery(IEnumerable<ExpressionNode?> nodes)
    {
        foreach (var node in nodes)
        {
            if (node is null)
                continue;
            var found = false;
            node.Walk(ref found, static (node, shape, ref found) =>
            {
                found |= CallsAFunction(node);
                foreach (var local in shape.Locals)
                {
                    if (local is Selection)
                        found = true;
                }
                return !found;
            });
            if (found)
                return true;
        }
        return false;
    }

    /// <summary>Whether <paramref name="expression"/> calls a user or CLR function, whatever its body does.</summary>
    private static bool CallsAnyFunction(Expression expression)
    {
        var found = false;
        expression.Walk(ref found, static (node, _, ref found) => !(found |= node is Parser.Expressions.ClrFunctionCall or Parser.Expressions.UserFunctionCall));
        return found;
    }

    // Whether a node calls a function that may read data.
    private static bool CallsAFunction(ExpressionNode node) =>
        node is Parser.Expressions.ClrFunctionCall || (node is Parser.Expressions.UserFunctionCall { Function: var called } && Schemas.SchemaBinding.MayReadData(called));

    /// <summary>
    /// Whether any of <paramref name="nodes"/> holds a subquery that may read
    /// <paramref name="target"/> — any but one over plain base tables, none of
    /// them the target, however nested — or calls a function that reads data.
    /// </summary>
    private static bool MayReadTarget(HeapTable target, IEnumerable<ExpressionNode?> nodes)
    {
        foreach (var node in nodes)
        {
            if (node is null)
                continue;
            var state = (Target: target, Found: false);
            node.Walk(ref state, static (node, shape, ref state) =>
            {
                state.Found |= CallsAFunction(node);
                foreach (var local in shape.Locals)
                {
                    if (local is Selection body && !ReadsOthersAlone(body, state.Target))
                        state.Found = true;
                }
                return !state.Found;
            });
            if (state.Found)
                return true;
        }
        return false;
    }

    private static bool ReadsOthersAlone(Selection body, HeapTable target) =>
        !body.IsSetOperationResult
        && body.BranchFromSources is { } sources
        && body.ProjectionExpressions is { } projections
        && body.ClauseExpressions is { } clauses
        && Array.TrueForAll(sources, source => source is { BackingTable: { } table, LateralPlan: null, BackingView: null, BackingCatalogView: null } && !ReferenceEquals(table, target))
        && !MayReadTarget(target, projections)
        && !MayReadTarget(target, clauses);

    /// <summary>
    /// The lock the walk of an <c>UPDATE</c> setting
    /// <paramref name="setOrdinals"/>, or of a <c>DELETE</c> setting none,
    /// keeps each qualifying row in until the statement writes it: U where
    /// real's plan reads every row before it writes any — the clustered key
    /// set, a subquery reading the target, a <c>PERCENT</c> — and X otherwise,
    /// a nonclustered index's column set or not (probed 2026-12-25 against SQL
    /// Server 2025: seventeen shapes held up on one row, over nine rows and over
    /// 3,000, a reader of a row they had passed waiting on all but those).
    /// </summary>
    private static LockMode WalkHold(HeapTable table, int[] setOrdinals, bool mayReadTarget, Selection.DmlTopLimit? top)
    {
        if (mayReadTarget || top is { Percent: true })
            return LockMode.Update;
        foreach (var key in table.KeyConstraints)
        {
            if (key.IsClustered)
                return SetsAnyOf(table, setOrdinals, key.FullOrdinals) ? LockMode.Update : LockMode.Exclusive;
        }
        foreach (var index in table.Indexes)
        {
            if (index is { IsClustered: true, IsDisabled: false })
                return SetsAnyOf(table, setOrdinals, index.KeyFullOrdinals) ? LockMode.Update : LockMode.Exclusive;
        }
        return LockMode.Exclusive;
    }

    /// <summary>
    /// The rows a write finds by something other than its own walk of the
    /// table — a cursor's row, those a view numbers or limits — each waited for
    /// and handed over as <see cref="Selection.ReadTarget"/> hands its own.
    /// </summary>
    private static IEnumerable<byte[]> ListedTargetRows(BatchContext batch, HeapTable table, IEnumerable<(int Page, int Slot)> listed, TargetRead target)
    {
        foreach (var (page, slot) in listed)
        {
            var read = target.Snapshot is { } snapshot ? Storage.VersionStore.RowAt(table, (page, slot), snapshot, batch.Connection.LockOwner) : table.Heap.ReadLiveRow(page, slot);
            if (read is not { } bytes || !batch.AwaitListedTargetRow(table, page, slot, ref bytes, target))
                continue;
            target.Rows.Record(bytes, page, slot);
            yield return bytes;
        }
    }

    /// <summary>
    /// Takes and keeps U on each row a walk read whole before writing
    /// (<see cref="WriteOrder.ReadsFirst"/>), as real's spooled read holds
    /// them until the write converts each to X.
    /// </summary>
    private static void HoldReadRows(BatchContext batch, HeapTable table, List<(int PageIndex, int SlotIndex, byte[] Bytes)> rows)
    {
        if (!IsLockableTable(table))
            return;
        foreach (var (page, slot, _) in rows)
            _ = batch.HoldTargetRowForUpdate(table, page, slot);
    }

    /// <summary>Lets go of the rows of <paramref name="read"/>, held in U by the walk, past the first <paramref name="from"/>.</summary>
    private static void LetGoOfReadRows(BatchContext batch, HeapTable table, List<(int PageIndex, int SlotIndex, byte[] Bytes)>? read, int from)
    {
        if (read is null || read.Count == from)
            return;
        for (var i = from; i < read.Count; i++)
            batch.LetGoOfKeptRow(table, (read[i].PageIndex, read[i].SlotIndex), LockMode.Update);
        read.RemoveRange(from, read.Count - from);
    }

    /// <summary>The one <c>OUTPUT</c> row a write of one row produced.</summary>
    private static byte[] OutputRowOf(SimulatedStatementOutcome outcome) => ((List<byte[]>)((SimulatedSqlResultSet)outcome).RowBytes)[0];

    /// <summary>The result set of <paramref name="output"/>'s rows, written as they go out (see <see cref="SendAsWritten"/>).</summary>
    private static SimulatedSqlResultSet SentAsWritten(OutputProjection output, IEnumerable<byte[]> rows) =>
        new(output.Schema, output.ColumnNames, rows, recordsAffected: 0)
        {
            ColumnNullability = output.Nullability,
            ColumnWireFlags = output.WireFlags,
            ColumnMasks = output.Masks,
            WritesAsItSends = true,
        };
}
