using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// A SELECT's <c>TOP</c> / <c>OFFSET</c> / <c>FETCH</c> row limit, held
/// unresolved so the counts re-evaluate against the batch that OPENs the
/// cursor (the operands may be variables or parameters). Real SQL Server
/// converts a row-limited cursor to KEYSET rather than refusing to navigate
/// it: the limit picks the membership at OPEN, and the frozen key set is what
/// later FETCHes re-read (probe-confirmed via
/// <c>sys.dm_exec_cursors</c>, for <c>TOP n</c>, <c>TOP n PERCENT</c>,
/// <c>TOP n WITH TIES</c> and <c>OFFSET … FETCH</c> alike).
/// </summary>
internal sealed class CursorRowLimit(
    Expression? top,
    bool percent,
    bool withTies,
    Expression? offset,
    Expression? fetch)
{
    public readonly Expression? Top = top;
    public readonly bool Percent = percent;
    public readonly bool WithTies = withTies;
    public readonly Expression? Offset = offset;
    public readonly Expression? Fetch = fetch;
}

/// <summary>
/// A SELECT's parse-time cursor-navigability capture: the FROM sources and
/// their joins, the projection expressions, the WHERE excluders, and any
/// <c>TOP</c> / <c>OFFSET</c> / <c>FETCH</c> row limit. Held on
/// <see cref="Selection.CursorShape"/> and resolved into a
/// <see cref="CursorSourcePlan"/> by <c>Selection.TryBuildCursorPlan</c> at
/// DECLARE CURSOR time — the point at which a view body may be parsed, which
/// is too expensive to do for every SELECT.
/// </summary>
internal sealed class CursorShape(
    FromSource[] sources,
    JoinSpec[] joins,
    Expression[] projections,
    BooleanExpression[] excluders,
    CursorRowLimit? rowLimit,
    bool fastForwardOnly)
{
    /// <summary>
    /// Whether only a <c>FAST_FORWARD</c> cursor navigates this shape: one
    /// whose <c>DISTINCT</c> a projected key makes redundant, which real drops
    /// for such a cursor alone.
    /// </summary>
    public readonly bool FastForwardOnly = fastForwardOnly;
    public readonly FromSource[] Sources = sources;
    public readonly JoinSpec[] Joins = joins;
    public readonly Expression[] Projections = projections;
    public readonly BooleanExpression[] Excluders = excluders;
    public readonly CursorRowLimit? RowLimit = rowLimit;
}

/// <summary>
/// One FROM slot of a cursor-navigable SELECT: either a direct base-table
/// scan or a deferred body — a derived table, a CTE reference, an APPLY
/// right side, or a view — whose own nested <see cref="CursorSourcePlan"/>
/// carries the base tables underneath it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ThroughView"/> records the name a positioned <c>WHERE CURRENT
/// OF</c> must write to reach this slot. Real SQL Server resolves positioned
/// DML against the reference as written: a cursor reading a view is mutated
/// by naming the <em>view</em> (Msg 16933 for the base table under it), while
/// a derived table or CTE is transparent and the mutation names the base
/// table. A view therefore stamps its whole subtree — including a view it
/// reads in turn — with itself.
/// </para>
/// </remarks>
internal sealed class CursorSlot
{
    /// <summary>The base table this slot scans directly, or null when the
    /// slot is a deferred body (<see cref="Nested"/> is then set).</summary>
    public readonly HeapTable? Table;

    /// <summary>The deferred body's own plan, which drives this slot's rows;
    /// null for a direct base-table scan.</summary>
    public readonly CursorSourcePlan? Nested;

    /// <summary>The view this slot was written as, when the FROM reached it
    /// through one; null for a base table, derived table or CTE.</summary>
    public readonly View? ThroughView;

    private CursorSlot(HeapTable? table, CursorSourcePlan? nested, View? throughView)
    {
        this.Table = table;
        this.Nested = nested;
        this.ThroughView = throughView;
    }

    public static CursorSlot ForTable(HeapTable table) => new(table, null, null);

    public static CursorSlot ForNested(CursorSourcePlan nested, View? throughView) => new(null, nested, throughView);
}

/// <summary>
/// What a KEYSET cursor keys one base table's rows on, and the order a cursor
/// walks them in, resolved once per plan (probed 2026-09-29 against SQL Server
/// 2025). A table with a clustered index keys on that index's key, and one
/// whose clustered index isn't unique completes the key with a uniquifier —
/// so updating any key column, even to its own value, unmakes a KEYSET member.
/// A heap keys on its PRIMARY KEY, else the UNIQUE constraint or unique index
/// created first, and one carrying none of them keys on the row's address.
/// </summary>
internal sealed class CursorIdentityKey(int[]? ordinals, bool[]? clusteredDescending, bool uniquified)
{
    /// <summary>The key's storage ordinals, or null when the row's address is
    /// its whole identity.</summary>
    public readonly int[]? Ordinals = ordinals;

    /// <summary>The clustered key's column directions, which a cursor walks
    /// the table's rows in, or null for a heap, which a cursor walks in
    /// address order.</summary>
    public readonly bool[]? ClusteredDescending = clusteredDescending;

    /// <summary>True for a non-unique clustered key, where the row's address
    /// and <see cref="Heap.Uniquifiers"/> entry join the key values.</summary>
    public readonly bool Uniquified = uniquified;

    public static CursorIdentityKey For(HeapTable table)
    {
        if (ClusteredScan.Key(table) is var (ordinals, descending, unique))
            return new(ordinals, descending, !unique);

        // The PRIMARY KEY, else the unique key created first — a disabled
        // unique index counts, as it does for the row-locator gate.
        int[]? chosen = null;
        var chosenId = int.MaxValue;
        foreach (var key in table.KeyConstraints)
        {
            if (key.Kind == KeyConstraintKind.PrimaryKey)
                return new(key.StorageOrdinals, null, false);
            if (key.ObjectId < chosenId)
                (chosen, chosenId) = (key.StorageOrdinals, key.ObjectId);
        }
        foreach (var index in table.Indexes)
        {
            if (!index.IsUnique || index.Filter is not null || index.IsColumnstore || index.ObjectId >= chosenId)
                continue;
            chosen = new int[index.KeyColumns.Length];
            for (var i = 0; i < chosen.Length; i++)
                chosen[i] = index.KeyColumns[i].StorageOrdinal;
            chosenId = index.ObjectId;
        }

        return new(chosen, null, false);
    }
}

/// <summary>
/// The FROM-clause shape an updatable cursor navigates: the participating
/// sources and their joins, the projection expressions, and the WHERE
/// excluders. Resolved from a <see cref="CursorShape"/> by
/// <c>Selection.TryBuildCursorPlan</c> at DECLARE CURSOR time, and built only
/// when every source bottoms out in base-table scans — the only shape that
/// carries the stable <c>(page, slot)</c> addresses KEYSET membership, DYNAMIC
/// navigation and positioned <c>WHERE CURRENT OF</c> DML ride on. A single
/// source is just the one-slot case; a JOIN adds slots, and a deferred slot
/// (derived table, CTE, APPLY right side, view) contributes the addresses of
/// every base table its body reads.
/// </summary>
/// <remarks>
/// Cursor identity is the <em>flattened</em> tuple of those addresses:
/// <see cref="IdentityTables"/> lists one entry per base-table scan anywhere
/// in the tree, depth-first in slot order, and <see cref="SlotIdentityOffset"/>
/// / <see cref="SlotIdentityWidth"/> locate each slot's contiguous span.
/// <c>Cursor.CurrentRids</c> and <c>CursorRow.Rids</c> are arrays of that
/// width, so positioned DML reaches a base table nested arbitrarily deep
/// without the cursor knowing how it got there.
/// </remarks>
internal sealed class CursorSourcePlan
{
    public readonly FromSource[] Sources;

    /// <summary>The join between slot <c>i</c> and slot <c>i + 1</c>, so
    /// <c>Joins.Length == Sources.Length - 1</c>.</summary>
    public readonly JoinSpec[] Joins;

    /// <summary>What backs each slot of <see cref="Sources"/>.</summary>
    public readonly CursorSlot[] Slots;

    public readonly Expression[] Projections;
    public readonly BooleanExpression[] Excluders;

    /// <summary>The SELECT's ORDER BY items, so KEYSET / DYNAMIC navigation
    /// orders rows the same way a read would. A nested plan carries one only
    /// alongside a <see cref="RowLimit"/> — a deferred body's ORDER BY is Msg
    /// 1033 without the TOP / OFFSET it picks rows for — and it then decides
    /// which rows that limit admits.</summary>
    public readonly List<OrderBySpec> OrderBy;

    /// <summary>The SELECT's output column names, which ORDER BY items resolve
    /// against.</summary>
    public readonly string[] ColumnNames;

    /// <summary>Every base table the plan reads, flattened depth-first in slot
    /// order — one entry per address the cursor's identity tuple carries.</summary>
    public readonly HeapTable[] IdentityTables;

    /// <summary>The view a positioned <c>WHERE CURRENT OF</c> must name to
    /// reach the matching <see cref="IdentityTables"/> entry, or null when the
    /// statement must name the base table itself.</summary>
    public readonly View?[] IdentityViews;

    /// <summary>The surface columns of each identity entry — the view's output
    /// columns when one stamps it, else the base table's own. A
    /// <c>FOR UPDATE OF</c> list narrows the updatable entries to those owning
    /// a listed column.</summary>
    public readonly HeapColumn[][] IdentityColumns;

    /// <summary>What each <see cref="IdentityTables"/> entry's rows are keyed
    /// and ordered on.</summary>
    public readonly CursorIdentityKey[] IdentityKeys;

    /// <summary>Index into <see cref="IdentityTables"/> where slot <c>i</c>'s
    /// span begins.</summary>
    public readonly int[] SlotIdentityOffset;

    /// <summary>How many identity entries slot <c>i</c> contributes.</summary>
    public readonly int[] SlotIdentityWidth;

    /// <summary>This plan's own <c>TOP</c> / <c>OFFSET</c> / <c>FETCH</c> row
    /// limit, or null when it carries none.</summary>
    public readonly CursorRowLimit? RowLimit;

    /// <summary>True when this plan or anything below it limits rows, which
    /// caps the cursor's sensitivity at KEYSET — the limit chooses membership
    /// at OPEN, so there is no live set for DYNAMIC to walk.</summary>
    public readonly bool HasRowLimit;

    /// <summary>
    /// True when an index on the participating base tables delivers this plan's
    /// ORDER BY, so a DYNAMIC cursor can walk the order live. False caps the
    /// cursor's sensitivity at KEYSET: real SQL Server converts a dynamic
    /// cursor whose ordering its plan has to sort for, since a sorted result is
    /// a materialized one (probe-confirmed via <c>sys.dm_exec_cursors</c> —
    /// <c>ORDER BY</c> an unindexed column reports <c>Keyset</c> with a positive
    /// <c>@@CURSOR_ROWS</c>, and <c>TYPE_WARNING</c> reports Msg 16956 for it).
    /// A plan with no ORDER BY imposes no ordering, so this is true.
    /// </summary>
    public readonly bool OrderBySuppliedByIndex;

    /// <summary>
    /// True when every base table the plan reads carries a row locator real
    /// SQL Server's KEYSET cursor can key on. False converts the cursor to a
    /// read-only snapshot however KEYSET was reached — explicitly, through
    /// <c>SCROLL</c>, or through the row-limit / ORDER BY caps — matching
    /// real, which reports <c>Snapshot | Read Only</c> and refuses positioned
    /// DML there with Msg 16929. Every participating table must qualify: a
    /// join with one keyless side converts (probe-confirmed).
    /// </summary>
    public readonly bool SupportsKeyset;

    /// <summary>
    /// Whether the SELECT reads a <see cref="RowLocator"/> (a <c>TEXTPTR</c>),
    /// so each enumeration installs the statement's address map for the base
    /// rows it reads. Copied from <see cref="Selection.InstallsRowAddresses"/>.
    /// </summary>
    public bool InstallsRowAddresses;

    /// <summary>
    /// Which writes keep a DYNAMIC cursor's order over this plan, settled at
    /// its first fetch (<see cref="Selection.DynamicOrder"/>); null until then.
    /// </summary>
    public Selection.CursorOrderRules? OrderRules;

    public CursorSourcePlan(
        FromSource[] sources,
        JoinSpec[] joins,
        CursorSlot[] slots,
        Expression[] projections,
        BooleanExpression[] excluders,
        List<OrderBySpec> orderBy,
        string[] columnNames,
        CursorRowLimit? rowLimit)
    {
        this.RowLimit = rowLimit;
        this.HasRowLimit = rowLimit is not null;
        this.Sources = sources;
        this.Joins = joins;
        this.Slots = slots;
        this.Projections = projections;
        this.Excluders = excluders;
        this.OrderBy = orderBy;
        this.ColumnNames = columnNames;

        this.SlotIdentityOffset = new int[slots.Length];
        this.SlotIdentityWidth = new int[slots.Length];
        var tables = new List<HeapTable>();
        var views = new List<View?>();
        var columns = new List<HeapColumn[]>();
        var keys = new List<CursorIdentityKey>();
        for (var i = 0; i < slots.Length; i++)
        {
            this.SlotIdentityOffset[i] = tables.Count;
            var slot = slots[i];
            if (slot.Table is { } table)
            {
                tables.Add(table);
                views.Add(null);
                columns.Add(table.Columns);
                keys.Add(CursorIdentityKey.For(table));
            }
            else
            {
                var nested = slot.Nested!;
                this.HasRowLimit |= nested.HasRowLimit;
                for (var k = 0; k < nested.IdentityTables.Length; k++)
                {
                    tables.Add(nested.IdentityTables[k]);
                    // A view is opaque: everything under it is addressed by the
                    // view's own name, overriding whatever the body wrote.
                    views.Add(slot.ThroughView ?? nested.IdentityViews[k]);
                    columns.Add(slot.ThroughView is { } outer ? outer.OutputColumns : nested.IdentityColumns[k]);
                    keys.Add(nested.IdentityKeys[k]);
                }
            }
            this.SlotIdentityWidth[i] = tables.Count - this.SlotIdentityOffset[i];
        }
        this.IdentityTables = [.. tables];
        this.IdentityViews = [.. views];
        this.IdentityColumns = [.. columns];
        this.IdentityKeys = [.. keys];
        this.OrderBySuppliedByIndex = OrderIsIndexSupplied(sources, slots, projections, columnNames, orderBy);
        this.SupportsKeyset = Array.TrueForAll(this.IdentityTables, KeysetIdentifiable);
    }

    /// <summary>
    /// Whether a table carries the row locator real SQL Server's KEYSET cursor
    /// keys on. A PRIMARY KEY / UNIQUE constraint qualifies, and so does any
    /// unfiltered unique index — a <em>disabled</em> one included, which is
    /// metadata presence rather than usability (probe-confirmed: a cursor over
    /// a heap whose only unique index is disabled still reports <c>Keyset</c>
    /// and takes positioned DML). A clustered index qualifies whether or not
    /// it is unique, since a non-unique one gets a uniquifier and its key
    /// still fixes one row (probe-confirmed). A <em>filtered</em> unique index
    /// does not — it covers only part of the table — and neither does a
    /// non-unique nonclustered index, an IDENTITY column, or a
    /// <c>rowversion</c> column, all probe-confirmed to convert.
    /// </summary>
    private static bool KeysetIdentifiable(HeapTable table)
    {
        // PRIMARY KEY / UNIQUE are unique and unfiltered by construction, so
        // any one of them qualifies the table.
        if (table.KeyConstraints.Count > 0)
            return true;

        foreach (var index in table.Indexes)
        {
            if ((index.IsUnique || index.IsClustered) && index.Filter is null && !index.IsColumnstore)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether an index delivers the plan's ORDER BY without a sort. Each item
    /// is resolved down to the base-table column it reads — through a
    /// positional ordinal, an output alias, a view's or derived table's
    /// projection, however deep — and the resulting items are grouped into
    /// maximal consecutive runs per base table. A run is delivered when some
    /// key on its table matches it as a leading prefix in a consistent
    /// direction (all forward, or all reversed — the backward scan real does
    /// for <c>ORDER BY … DESC</c>); a run followed by items from another table
    /// must additionally be <em>unique</em>, since only a key that fixes one
    /// row leaves the next source free to decide the rest of the order.
    /// Items past a unique prefix of the same table are redundant and drop out.
    /// </summary>
    /// <remarks>
    /// An item that isn't a plain column reference doesn't qualify, except one
    /// reading no column at all (<c>ORDER BY (SELECT NULL)</c>) — a constant
    /// constrains no order, and real drops it. That is narrower than real,
    /// which also keeps an order-preserving expression over an indexed column
    /// (<c>ORDER BY v + 1</c>) dynamic; the simulator converts those, which is
    /// the direction the conversion already runs in.
    /// </remarks>
    private static bool OrderIsIndexSupplied(
        FromSource[] sources,
        CursorSlot[] slots,
        Expression[] projections,
        string[] columnNames,
        List<OrderBySpec> orderBy)
    {
        if (orderBy.Count == 0)
            return true;

        var items = new List<(HeapTable Table, int Ordinal, bool Descending)>(orderBy.Count);
        foreach (var spec in orderBy)
        {
            if (ResolveOrderColumn(sources, slots, projections, columnNames, spec) is not { } resolved)
                return false;
            if (resolved.Table is { } table)
                items.Add((table, resolved.Ordinal, spec.Descending));
        }

        for (var start = 0; start < items.Count;)
        {
            var table = items[start].Table;
            var end = start;
            while (end < items.Count && ReferenceEquals(items[end].Table, table))
                end++;

            // Delivered "closed" = the matched prefix is unique, so this
            // table's order is total and another source may follow; "open" =
            // the run's own items are all ordered but ties remain, which only
            // works when nothing follows.
            var closed = false;
            var open = false;
            foreach (var key in OrderingKeys(table))
            {
                var matched = MatchKeyPrefix(key, items, start, end);
                if (matched == 0)
                    continue;
                if (matched == key.Ordinals.Length && key.Unique)
                {
                    closed = true;
                    break;
                }
                open |= matched == end - start;
            }

            if (!closed && !(open && end == items.Count))
                return false;
            start = end;
        }

        return true;
    }

    /// <summary>
    /// The base-table column one ORDER BY item reads: <c>(table, storage
    /// ordinal)</c> for a plain column reference, <c>(null, …)</c> for an item
    /// reading no column at all, and null for anything else — a computed
    /// expression, or a reference the plan's own sources don't resolve.
    /// </summary>
    internal static (HeapTable? Table, int Ordinal)? ResolveOrderColumn(
        FromSource[] sources,
        CursorSlot[] slots,
        Expression[] projections,
        string[] columnNames,
        OrderBySpec spec)
    {
        if (spec.IsOrdinal)
        {
            return spec.Ordinal >= 1 && spec.Ordinal <= projections.Length
                ? ResolveProjectedColumn(sources, slots, projections, spec.Ordinal - 1)
                : null;
        }

        if (spec.Expr is not Expressions.Reference reference)
            return spec.Expr!.ReadsAnyColumn() ? null : (null, -1);

        var name = reference.ReferencedName;
        if (name.ImmediateQualifier is null)
        {
            // An unqualified item matches the select list first, exactly as
            // ComputeOrderKeys resolves it, so an aliased projection orders by
            // the column behind the alias.
            for (var i = 0; i < columnNames.Length; i++)
            {
                if (BuiltInToken.Equals(columnNames[i], name.Leaf))
                    return ResolveProjectedColumn(sources, slots, projections, i);
            }
        }

        return ResolveSourceColumn(sources, slots, name);
    }

    /// <summary>The base-table column projection <paramref name="index"/>
    /// reads, unwrapping an alias.</summary>
    private static (HeapTable? Table, int Ordinal)? ResolveProjectedColumn(
        FromSource[] sources,
        CursorSlot[] slots,
        Expression[] projections,
        int index)
    {
        var projection = projections[index] is Expressions.NamedExpression named ? named.Inner : projections[index];
        return projection is Expressions.Reference reference
            ? ResolveSourceColumn(sources, slots, reference.ReferencedName)
            : projection.ReadsAnyColumn() ? null : (null, -1);
    }

    /// <summary>
    /// Follows a column reference to the base table underneath it: a
    /// base-table slot answers directly, a deferred slot (view, derived table,
    /// CTE, APPLY body) re-enters on the matching projection of its own plan.
    /// </summary>
    private static (HeapTable? Table, int Ordinal)? ResolveSourceColumn(FromSource[] sources, CursorSlot[] slots, MultiPartName name)
    {
        var (sourceIndex, columnIndex) = Selection.FindSourceColumn(sources, name);
        if (sourceIndex < 0)
            return null;

        if (slots[sourceIndex].Table is { } table)
        {
            var columnName = sources[sourceIndex].ColumnNames[columnIndex];
            for (var i = 0; i < table.Columns.Length; i++)
            {
                if (!BuiltInToken.Equals(table.Columns[i].Name, columnName))
                    continue;
                // A non-persisted computed column has no storage slot, so no
                // key can be keyed on it.
                var ordinal = table.StorageOrdinals[i];
                return ordinal < 0 ? null : (table, ordinal);
            }
            return null;
        }

        var nested = slots[sourceIndex].Nested!;
        return columnIndex < nested.Projections.Length
            ? ResolveProjectedColumn(nested.Sources, nested.Slots, nested.Projections, columnIndex)
            : null;
    }

    /// <summary>
    /// How many leading items of the run <c>[start, end)</c> the key's leading
    /// columns deliver. The first matched column fixes whether the scan reads
    /// the key forward or backward, and every further column must agree —
    /// mixed directions need a sort, which is what converts the cursor.
    /// </summary>
    private static int MatchKeyPrefix(
        OrderingKey key,
        List<(HeapTable Table, int Ordinal, bool Descending)> items,
        int start,
        int end)
    {
        var reversed = false;
        var matched = 0;
        while (matched < key.Ordinals.Length && start + matched < end)
        {
            var (_, ordinal, descending) = items[start + matched];
            if (ordinal != key.Ordinals[matched])
                break;
            var flipped = descending != key.Descending[matched];
            if (matched == 0)
                reversed = flipped;
            else if (flipped != reversed)
                break;
            matched++;
        }
        return matched;
    }

    /// <summary>
    /// A key whose stored order a scan can read: the storage ordinals of its
    /// columns, their declared directions, and whether the whole list
    /// identifies one row.
    /// </summary>
    private readonly struct OrderingKey(int[] ordinals, bool[] descending, bool unique)
    {
        public readonly int[] Ordinals = ordinals;
        public readonly bool[] Descending = descending;

        /// <summary>Whether the full <see cref="Ordinals"/> list is unique. A
        /// shorter prefix never is: a key becomes unique only once its last
        /// column is read.</summary>
        public readonly bool Unique = unique;
    }

    /// <summary>
    /// The keys a scan of <paramref name="table"/> can deliver an order from:
    /// its PRIMARY KEY / UNIQUE constraints and its enabled unfiltered indexes.
    /// A non-unique index over a table with a clustered key carries that key's
    /// columns after its own — real appends the clustering key as the row
    /// locator, which is what makes <c>ORDER BY v, id</c> match an index on
    /// <c>v</c> alone (probe-confirmed) — and becomes unique with it. A
    /// filtered index orders only the rows its filter admits and a disabled one
    /// isn't read at all, so neither delivers an order.
    /// </summary>
    private static List<OrderingKey> OrderingKeys(HeapTable table)
    {
        var keys = new List<OrderingKey>(table.KeyConstraints.Count + table.Indexes.Count);
        foreach (var constraint in table.KeyConstraints)
        {
            var descending = new bool[constraint.StorageOrdinals.Length];
            for (var i = 0; i < descending.Length; i++)
                descending[i] = constraint.IsDescending(i);
            keys.Add(new OrderingKey(constraint.StorageOrdinals, descending, unique: true));
        }

        var clustering = ClusteringKey(table);
        foreach (var index in table.Indexes)
        {
            // A columnstore index has no key to order or locate rows by.
            if (index.IsDisabled || index.Filter is not null || index.IsColumnstore)
                continue;
            var ordinals = new List<int>(index.KeyColumns.Length);
            var descending = new List<bool>(index.KeyColumns.Length);
            foreach (var column in index.KeyColumns)
            {
                ordinals.Add(column.StorageOrdinal);
                descending.Add(column.IsDescending);
            }

            var unique = index.IsUnique;
            if (!unique && !index.IsClustered && clustering is { } locator)
            {
                for (var i = 0; i < locator.Ordinals.Length; i++)
                {
                    if (ordinals.Contains(locator.Ordinals[i]))
                        continue;
                    ordinals.Add(locator.Ordinals[i]);
                    descending.Add(locator.Descending[i]);
                }
                unique = locator.Unique;
            }

            keys.Add(new OrderingKey([.. ordinals], [.. descending], unique));
        }

        return keys;
    }

    /// <summary>The table's clustered key, whose columns a nonclustered index
    /// carries as its row locator; null for a heap, whose locator is the
    /// address rather than any column.</summary>
    private static OrderingKey? ClusteringKey(HeapTable table)
    {
        foreach (var constraint in table.KeyConstraints)
        {
            if (!constraint.IsClustered)
                continue;
            var descending = new bool[constraint.StorageOrdinals.Length];
            for (var i = 0; i < descending.Length; i++)
                descending[i] = constraint.IsDescending(i);
            return new OrderingKey(constraint.StorageOrdinals, descending, unique: true);
        }

        foreach (var index in table.Indexes)
        {
            if (!index.IsClustered || index.IsDisabled || index.Filter is not null || index.IsColumnstore)
                continue;
            var ordinals = new int[index.KeyColumns.Length];
            var descending = new bool[index.KeyColumns.Length];
            for (var i = 0; i < index.KeyColumns.Length; i++)
            {
                ordinals[i] = index.KeyColumns[i].StorageOrdinal;
                descending[i] = index.KeyColumns[i].IsDescending;
            }
            return new OrderingKey(ordinals, descending, index.IsUnique);
        }

        return null;
    }
}

/// <summary>
/// Cursor-side enumeration for updatable cursors (KEYSET / DYNAMIC and
/// positioned <c>WHERE CURRENT OF</c> DML). A cursor whose SELECT bottoms out
/// in base tables re-reads live rows here instead of snapshotting bytes
/// through <see cref="Execute"/>, so column changes (and, for DYNAMIC,
/// membership changes) made between <c>FETCH</c>es are visible — matching SQL
/// Server's sensitivity model. Each row carries its projected output values,
/// its ORDER BY key, and per base table the <see cref="CursorIdentityKey"/>
/// real's KEYSET keys on plus the row's stable <c>(page, slot)</c> address.
/// </summary>
internal sealed partial class Selection
{
    /// <summary>
    /// One row produced by <see cref="EnumerateForCursor"/>: the projected
    /// output values, the ORDER BY key, and — one slot per base table the plan
    /// reads, flattened through any deferred bodies — the base row's
    /// <see cref="CursorIdentityKey"/> values (null when the table keys on its
    /// address alone), its <see cref="Heap.Uniquifiers"/> entry, and its
    /// stable address (null on a NULL-extended outer-join side).
    /// </summary>
    internal sealed class CursorRow(SqlValue[] values, SqlValue[] orderKey, SqlValue[]?[] identityKeys, long[] uniquifiers, (int Page, int Slot)?[] rids, SimulatedSqlException? projectionError = null)
    {
        public readonly SqlValue[] Values = values;

        /// <summary>
        /// The error the row's select list raised, which real raises only when
        /// a fetch lands on the row: a keyset or dynamic cursor projects row by
        /// row as it fetches, so <c>SELECT 1 / (id - 2)</c> fetches row 1 and
        /// fails on row 2 (probed 2026-10-06 against SQL Server 2025). The
        /// <see cref="Values"/> it left unprojected are NULL.
        /// </summary>
        public readonly SimulatedSqlException? ProjectionError = projectionError;
        public readonly SqlValue[] OrderKey = orderKey;
        public readonly SqlValue[]?[] IdentityKeys = identityKeys;
        public readonly long[] Uniquifiers = uniquifiers;
        public readonly (int Page, int Slot)?[] Rids = rids;
    }

    /// <summary>
    /// The candidate rows of one FROM slot for a single enumeration: the bytes
    /// column resolution reads plus, per row, the slot's contiguous span of
    /// identity addresses and unique keys. The identity lists are flat — row
    /// <c>r</c> occupies <c>[r * IdentityWidth, (r + 1) * IdentityWidth)</c> —
    /// so a base-table slot (width 1) costs no per-row array, matching the
    /// pre-nesting layout on the path every simple cursor takes.
    /// </summary>
    private sealed class CursorSlotScan(int identityWidth)
    {
        public readonly int IdentityWidth = identityWidth;
        public readonly List<byte[]> Bytes = [];
        public readonly List<(int Page, int Slot)?> Rids = [];
        public readonly List<SqlValue[]?> IdentityKeys = [];
        public readonly List<long> Uniquifiers = [];
    }

    /// <summary>
    /// Resolves a SELECT's parse-time <see cref="CursorShape"/> into the plan a
    /// KEYSET / DYNAMIC cursor navigates, or null when some source doesn't
    /// bottom out in base tables and the cursor must fall back to a STATIC
    /// snapshot. Called at DECLARE CURSOR time because a view slot's body is
    /// parsed here (real captures the cursor's plan at DECLARE too), and
    /// recursively for every deferred slot — so a view over a view, or a
    /// derived table over a view, resolves through as many layers as it takes.
    /// </summary>
    /// <remarks>
    /// The returned plan is a fresh object per call and is never stored back on
    /// the <see cref="Selection"/>: a cached plan is shared across executions,
    /// and a view body parsed into it is not.
    /// </remarks>
    internal static CursorSourcePlan? TryBuildCursorPlan(Selection selection, BatchContext batch, bool fastForward, int depth = 0)
    {
        // A view that reads itself (creatable through deferred name resolution)
        // would recurse forever; real reports the nesting cap instead, and the
        // cursor falling back to STATIC surfaces that at OPEN.
        if (depth >= SimulatedDbConnection.MaxNestingLevel || selection.CursorShape is not { } shape || (shape.FastForwardOnly && !fastForward))
            return null;

        var slots = new CursorSlot[shape.Sources.Length];
        for (var i = 0; i < shape.Sources.Length; i++)
        {
            var source = shape.Sources[i];
            if (source is { BackingTable: { } table, LateralPlan: null, IsPlaceholder: false } && source.Rows is not TemporalRowSource)
            {
                slots[i] = CursorSlot.ForTable(table);
                continue;
            }
            if (TryBuildDeferredSlot(source, batch, fastForward, depth) is not { } deferred)
                return null;
            slots[i] = deferred;
        }

        return new CursorSourcePlan(
            shape.Sources, shape.Joins, slots, selection.ComputedProjection(shape.Projections), shape.Excluders,
            selection.CursorOrderBy ?? [], selection.ColumnNames, shape.RowLimit)
        {
            InstallsRowAddresses = selection.InstallsRowAddresses,
        };
    }

    /// <summary>
    /// Builds the slot for a source whose rows arrive through a
    /// <see cref="FromSource.LateralPlan"/>: a view (whose stored body is
    /// parsed here), or a derived table / CTE / APPLY right side (whose body
    /// plan the parser already holds). Returns null for every other deferred
    /// source — a TVF, a catalog view, <c>VALUES</c>, <c>OPENJSON</c>, PIVOT, a
    /// linked server — matching real SQL Server, which reports those cursors as
    /// read-only snapshots.
    /// </summary>
    private static CursorSlot? TryBuildDeferredSlot(FromSource source, BatchContext batch, bool fastForward, int depth)
    {
        if (source.IsPlaceholder || source.LateralPlan is null)
            return null;

        if (source.BackingView is { } view)
        {
            if (batch.Connection.Simulation.TryParseViewBodyPlan(batch, view, source.BodyLockHints) is not { } body)
                return null;
            // The columns the cursor's query never reads go uncomputed, as
            // they do when the view's rows are read in a statement.
            _ = body.AcceptDemand(source.LateralPlan.ReaderDemand);
            var viewPlan = TryBuildCursorPlan(body, batch, fastForward, depth + 1);
            // A body whose projection count drifted from the columns captured
            // at CREATE VIEW (a `SELECT *` over a table that gained or lost a
            // column) can't be re-encoded to the source's declared layout.
            return viewPlan is null || viewPlan.Projections.Length != source.StoredSchema.Length
                ? null
                : CursorSlot.ForNested(viewPlan, view);
        }

        if (!source.LateralIsQueryBody)
            return null;
        var bodyPlan = TryBuildCursorPlan(source.LateralPlan, batch, fastForward, depth + 1);
        return bodyPlan is null ? null : CursorSlot.ForNested(bodyPlan, null);
    }

    /// <summary>
    /// Enumerates the cursor's source rows live from the base heaps, folding
    /// the JOIN chain, applying the SELECT's WHERE and projection, and
    /// ordering by its ORDER BY (with the flattened stable addresses as a
    /// final tiebreak for a total order). Re-invoked per KEYSET / DYNAMIC
    /// <c>FETCH</c> so the latest committed values and (for DYNAMIC)
    /// membership are observed.
    /// </summary>
    /// <remarks>
    /// <c>applyRowLimit</c> is true at OPEN, where a <c>TOP</c> /
    /// <c>OFFSET</c> / <c>FETCH</c> written on the cursor's own statement (or
    /// on a derived table / CTE / APPLY body under it) chooses the KEYSET's
    /// membership. It is false per FETCH: membership is frozen, so a member
    /// that has since slid out of the window is still re-read live rather than
    /// reported deleted (probe-confirmed — a keyset member pushed out of a
    /// statement-level <c>TOP 3</c> by a mid-loop insert still fetches with
    /// status 0). A limit written inside a <em>view</em> body is the exception
    /// and re-applies on every FETCH, so a member the view no longer returns
    /// fetches as <c>@@FETCH_STATUS = -2</c> — also probe-confirmed, and the
    /// reason the flag is re-raised per view slot rather than threaded
    /// straight down.
    /// </remarks>
    internal static List<CursorRow> EnumerateForCursor(CursorSourcePlan plan, BatchContext batch, bool applyRowLimit = false) =>
        EnumerateCursorRows(plan, batch, outerResolver: null, applyRowLimit);

    /// <summary>
    /// KEYSET member <paramref name="member"/>'s row as a fetch reads it: each
    /// base row by its identity — at its address while the row there is still
    /// the member's, else wherever a delete and insert of its key put it — and
    /// the select list over them, the WHERE and ON predicates that chose the
    /// member left unjudged, save a view body's, which a fetch judges again
    /// over the view's rows; a side an outer join NULL-extended stays NULL,
    /// whatever it would join now (probed 2026-10-26 against SQL Server 2025).
    /// Null when a row is gone — deleted, its key changed, filtered out by
    /// row-level security, no longer one its view returns.
    /// </summary>
    internal static CursorRow? ReadKeysetMember(CursorSourcePlan plan, BatchContext batch, CursorRow member)
    {
        if (plan.InstallsRowAddresses)
            batch.CurrentStatement.RowAddresses ??= new();
        var row = ReadMemberRow(plan, batch, member, offset: 0, outerResolver: null);
        // The keyset's work table, which real lists ahead of the tables read.
        batch.Connection.StatementIo?.UseWorktable();
        return row;
    }

    /// <summary>
    /// <see cref="ReadKeysetMember"/> over <paramref name="plan"/>, whose
    /// identity entries begin at <paramref name="offset"/> of the member's;
    /// <paramref name="outerResolver"/> is the enclosing tuple's resolver, as
    /// <see cref="EnumerateCursorRows"/> takes it.
    /// </summary>
    private static CursorRow? ReadMemberRow(CursorSourcePlan plan, BatchContext batch, CursorRow member, int offset, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var sources = plan.Sources;
        var current = new byte[]?[sources.Length];
        var memo = new SourceColumnMemo();
        SqlValue resolve(MultiPartName name) => ResolveAcrossTuple(sources, current, name, batch, outerResolver, memo);
        var width = plan.IdentityTables.Length;
        var rids = new (int Page, int Slot)?[width];
        var identityKeys = new SqlValue[]?[width];
        var uniquifiers = new long[width];
        for (var i = 0; i < sources.Length; i++)
        {
            var start = plan.SlotIdentityOffset[i];
            var span = plan.SlotIdentityWidth[i];
            if (span > 0 && Array.FindIndex(member.Rids, offset + start, span, static rid => rid is not null) < 0)
                continue; // NULL-extended, as the member was
            var slot = plan.Slots[i];
            if (slot.Table is { } table)
            {
                if (ReadMemberBaseRow(table, plan.IdentityKeys[start], member, offset + start, batch) is not var (bytes, address))
                    return null;
                current[i] = bytes;
                rids[start] = address;
                identityKeys[start] = member.IdentityKeys[offset + start];
                uniquifiers[start] = member.Uniquifiers[offset + start];
                continue;
            }
            // An APPLY body reads the tuple left of it, as it does in the walk.
            var bodyResolver = IsApplySlot(plan, i) ? resolve : outerResolver;
            var body = slot.ThroughView is null
                ? ReadMemberRow(slot.Nested!, batch, member, offset + start, bodyResolver)
                : ReadViewMemberRow(slot.Nested!, batch, member, offset + start, bodyResolver);
            if (body is null)
                return null;
            if (body.ProjectionError is { } error)
                throw error;
            current[i] = EncodeDeferredRow(sources[i].StoredSchema, body.Values);
            Array.Copy(body.Rids, 0, rids, start, span);
            Array.Copy(body.IdentityKeys, 0, identityKeys, start, span);
            Array.Copy(body.Uniquifiers, 0, uniquifiers, start, span);
        }
        var values = ProjectCursorRow(plan, new RuntimeContext(resolve, batch), out var projectionError);
        return new CursorRow(values, [], identityKeys, uniquifiers, rids, projectionError);
    }

    /// <summary>
    /// <see cref="ReadMemberRow"/> under a view, whose body a fetch judges
    /// again: the body's row at the member's addresses, joining and passing
    /// its WHERE, or where a row moved, a NULL-extended side could join now or
    /// a row limit picks rows from all of them, the walk of the body's rows.
    /// </summary>
    private static CursorRow? ReadViewMemberRow(CursorSourcePlan body, BatchContext batch, CursorRow member, int offset, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var end = offset + body.IdentityTables.Length;
        var own = new CursorRow([], [], member.IdentityKeys[offset..end], member.Uniquifiers[offset..end], member.Rids[offset..end]);
        if (!body.HasRowLimit && Array.TrueForAll(own.Rids, static rid => rid is not null)
            && EnumerateCursorRows(body, batch, outerResolver, applyRowLimit: true, onlyAddresses: own.Rids) is [var read]
            && CursorIdentityMatches(body, read, own))
        {
            return read;
        }
        return EnumerateCursorRows(body, batch, outerResolver, applyRowLimit: true).Find(row => CursorIdentityMatches(body, row, own));
    }

    /// <summary>
    /// The live row of <paramref name="table"/> that is the member's at
    /// identity entry <paramref name="entry"/>, and its address: the row at
    /// the member's address while it is still the member's, else, for a key
    /// no address joins, the row a delete and insert of the key put
    /// elsewhere; null when there is none, or row-level security filters it.
    /// </summary>
    private static (byte[] Bytes, (int Page, int Slot) Address)? ReadMemberBaseRow(HeapTable table, CursorIdentityKey identity, CursorRow member, int entry, BatchContext batch)
    {
        if (member.Rids[entry] is not { } address)
            return null;
        var counts = batch.Connection.StatementIo?.Touch(table);
        var lastPage = -1;
        IEnumerable<(int Page, int Slot, byte[] Bytes)> rows;
        if (table.Heap.ReadLiveRow(address.Page, address.Slot) is { } atAddress && IsMembersRow(table, identity, atAddress, address, member, entry))
        {
            rows = [(address.Page, address.Slot, atAddress)];
        }
        else
        {
            // A uniquified key, and an address, name the address alone.
            if (identity is not { Ordinals: not null, Uniquified: false })
                return null;
            _ = counts?.ScanCount += 1;
            rows = table.Heap.EnumerateRowsWithAddress();
        }
        foreach (var (page, slot, bytes) in RowSecurity.FilterAddressedRows(table, rows, batch))
        {
            counts?.Enter(page, ref lastPage);
            if (!IsMembersRow(table, identity, bytes, (page, slot), member, entry))
                continue;
            batch.CurrentStatement.RowAddresses?.Record(bytes, page, slot);
            return (bytes, (page, slot));
        }
        return null;
    }

    /// <summary>
    /// Whether the row <paramref name="bytes"/> at <paramref name="address"/>
    /// is the member's at identity entry <paramref name="entry"/>, as
    /// <see cref="CursorIdentityMatches"/> matches one: by its key, completed
    /// by its uniquifier and address for a non-unique clustered key, or by
    /// its address alone.
    /// </summary>
    private static bool IsMembersRow(HeapTable table, CursorIdentityKey identity, byte[] bytes, (int Page, int Slot) address, CursorRow member, int entry)
    {
        var ordinals = identity.Ordinals;
        if (ordinals is null || identity.Uniquified)
        {
            if (!Nullable.Equals(member.Rids[entry], address)
                || (identity.Uniquified && table.Heap.UniquifierOf(address) != member.Uniquifiers[entry]))
            {
                return false;
            }
            if (ordinals is null)
                return true;
        }
        var live = new SqlValue[ordinals.Length];
        for (var k = 0; k < ordinals.Length; k++)
            live[k] = RowDecoder.DecodeColumn(table.StoredColumns, bytes, ordinals[k], table.Heap);
        return CompareKeyTuples(live, member.IdentityKeys[entry]!) == 0;
    }

    /// <summary>
    /// Whether a row of the plan's result can be read at its addresses alone,
    /// each source confined to the row at its own: no APPLY right side, whose
    /// rows the left row decides, and no row limit under it, which a view's
    /// body applies again over all its rows at every fetch.
    /// </summary>
    private static bool ReadsAtAddresses(CursorSourcePlan plan)
    {
        for (var i = 0; i < plan.Slots.Length; i++)
        {
            if (IsApplySlot(plan, i) || (plan.Slots[i].Nested is { } nested && (nested.HasRowLimit || !ReadsAtAddresses(nested))))
                return false;
        }
        return true;
    }

    /// <summary>
    /// A DYNAMIC cursor's joined rows in its order, by their ORDER BY key and
    /// identity alone — no WHERE, no select list — as of a generation of each
    /// base table's heap
    /// (<see cref="DynamicOrder"/>). A fetch searches it for the last row
    /// read and reads rows at their addresses from there until one joins and
    /// passes the WHERE, which is the row the walk of every live row
    /// (<see cref="EnumerateForCursor"/>) would find next, the two sharing
    /// <see cref="CompareCursorRows"/>.
    /// </summary>
    internal sealed class CursorOrder(CursorSourcePlan plan, long[] generations, CursorRow[] rows)
    {
        public int Count => rows.Length;

        /// <summary>
        /// The first position past <paramref name="last"/> in the order, or
        /// with <paramref name="before"/> the last position ahead of it.
        /// </summary>
        public int IndexAfter(CursorRow last, bool before = false)
        {
            var (lo, hi) = (0, rows.Length);
            while (lo < hi)
            {
                var mid = (lo + hi) >>> 1;
                var c = CompareCursorRows(plan, rows[mid], last);
                if (before ? c < 0 : c <= 0)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            return before ? lo - 1 : lo;
        }

        /// <summary>
        /// This order while no base table's heap has changed since it was
        /// read, or has changed only by writes keeping every row in its place
        /// (<see cref="CursorOrderRules.Keeps"/>), read on at the generations
        /// those writes reached; null when a write may have moved a row or
        /// joined a new one, or the journal no longer reaches back to the
        /// order.
        /// </summary>
        public CursorOrder? ReadOn(CursorOrderRules rules)
        {
            var tables = plan.IdentityTables;
            long[]? reached = null;
            for (var i = 0; i < tables.Length; i++)
            {
                var heap = tables[i].Heap;
                if (Volatile.Read(ref heap.MutationGeneration) == generations[i])
                    continue;
                if (heap.SnapshotSeekJournalSince(generations[i], out var current) is not { } writes)
                    return null;
                foreach (var write in writes)
                {
                    if (!rules.Keeps(write, i, plan))
                        return null;
                }
                (reached ??= (long[])generations.Clone())[i] = current;
            }
            return reached is null ? this : new(plan, reached, rows);
        }

        /// <summary>The first row from position <paramref name="from"/> on, stepping by <paramref name="step"/>, that joins and passes the cursor's WHERE where it stood, evaluated as the walk would.</summary>
        public CursorRow? FirstPassing(BatchContext batch, int from, int step)
        {
            for (var i = from; i >= 0 && i < rows.Length; i += step)
            {
                var read = EnumerateCursorRows(plan, batch, outerResolver: null, applyRowLimit: false, onlyAddresses: rows[i].Rids);
                if (read.Count == 1 && SameAddresses(read[0].Rids, rows[i].Rids))
                    return read[0];
            }
            return null;
        }

        private static bool SameAddresses((int Page, int Slot)?[] a, (int Page, int Slot)?[] b)
        {
            for (var i = 0; i < a.Length; i++)
            {
                if (!Nullable.Equals(a[i], b[i]))
                    return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Which writes to a DYNAMIC cursor's base tables leave every row of its
    /// order (<see cref="CursorOrder"/>) in its place, settled once per plan
    /// (<see cref="CursorSourcePlan.OrderRules"/>): an insert never, as it can
    /// take any place, an emptied address included; a delete unless an outer
    /// join NULL-extends its table's side, where the rows it matched can be
    /// left unmatched; and an update unless it changes the clustered key a
    /// clustered table's order follows, a column the ORDER BY reads, which an
    /// index delivers, or a column an ON predicate reads, which can join its
    /// row to others. A table under a view or derived
    /// table keeps the order through no write, its body's WHERE and select
    /// list deciding what its rows join.
    /// </summary>
    internal sealed class CursorOrderRules
    {
        /// <summary>The rules of a plan no order serves: one whose rows can't be read at their addresses, or whose joins read more than their rows.</summary>
        public static readonly CursorOrderRules Unordered = new([], []);

        /// <summary>Per identity table, the stored columns placing its rows in the order — those its ON predicates and the ORDER BY read — or null where any update may change what its rows join.</summary>
        private readonly int[]?[] placingColumns;

        /// <summary>Per identity table, whether a delete keeps the order.</summary>
        private readonly bool[] deleteKeeps;

        private CursorOrderRules(int[]?[] placingColumns, bool[] deleteKeeps)
        {
            this.placingColumns = placingColumns;
            this.deleteKeeps = deleteKeeps;
        }

        /// <summary>
        /// The rules for <paramref name="plan"/>, or <see cref="Unordered"/>
        /// when no order serves it: its rows can't be read at their addresses
        /// (<see cref="ReadsAtAddresses"/>), or an ON predicate, or a nested
        /// body's WHERE or select list, reads more than its rows, so a fetch
        /// could join rows the order was read without.
        /// </summary>
        public static CursorOrderRules For(CursorSourcePlan plan)
        {
            if (!plan.OrderBySuppliedByIndex || plan.HasRowLimit || !ReadsAtAddresses(plan) || !DecidedByRows(plan, nested: false))
                return Unordered;
            var width = plan.Slots.Length;
            var extended = new bool[width];
            for (var level = 1; level < width; level++)
            {
                switch (plan.Joins[level - 1].Kind)
                {
                    case JoinKind.Left:
                        extended[level] = true;
                        break;
                    case JoinKind.Right:
                        Array.Fill(extended, true, 0, level);
                        break;
                    case JoinKind.Full:
                        Array.Fill(extended, true, 0, level + 1);
                        break;
                }
            }
            var walk = (plan.Sources, Read: new List<int>?[width], Unresolved: false);
            for (var i = 0; i < width; i++)
                walk.Read[i] = plan.Slots[i].Table is null ? null : [];
            foreach (var join in plan.Joins)
            {
                join.OnPredicate?.Walk(ref walk, static (node, _, ref walk) =>
                {
                    if (node is not Reference reference)
                        return true;
                    var (source, column) = FindSourceColumn(walk.Sources, reference.ReferencedName, reads: false);
                    if (source < 0)
                    {
                        walk.Unresolved = true;
                    }
                    else if (walk.Read[source] is { } read)
                    {
                        var from = walk.Sources[source];
                        if (from.StorageOrdinals is { } ordinals && from.Columns[column] is not { Computed: not null, IsPersisted: false })
                            read.Add(ordinals[column]);
                        else
                            walk.Read[source] = null;
                    }
                    return false;
                });
            }
            if (walk.Unresolved)
                return Unordered;
            var placing = new List<int>?[plan.IdentityTables.Length];
            var deleteKeeps = new bool[plan.IdentityTables.Length];
            for (var i = 0; i < width; i++)
            {
                if (plan.Slots[i].Table is null)
                    continue;
                var entry = plan.SlotIdentityOffset[i];
                placing[entry] = walk.Read[i];
                deleteKeeps[entry] = !extended[i];
            }
            foreach (var spec in plan.OrderBy)
            {
                if (CursorSourcePlan.ResolveOrderColumn(plan.Sources, plan.Slots, plan.Projections, plan.ColumnNames, spec) is not var (table, ordinal))
                    return Unordered;
                for (var entry = 0; table is not null && entry < placing.Length; entry++)
                {
                    if (ReferenceEquals(plan.IdentityTables[entry], table))
                        placing[entry]?.Add(ordinal);
                }
            }
            return new(Array.ConvertAll(placing, static columns => columns?.ToArray()), deleteKeeps);
        }

        /// <summary>
        /// Whether what the plan's sources join is decided by their rows
        /// alone, so the same rows join the same way at every fetch: every ON
        /// predicate, and a nested body's WHERE and select list too, reads
        /// only its rows (<see cref="Expression.ParallelSafe"/>) — a variable
        /// among them, which the cursor reads as its DECLARE found it.
        /// </summary>
        private static bool DecidedByRows(CursorSourcePlan plan, bool nested)
        {
            foreach (var join in plan.Joins)
            {
                if (join.OnPredicate is { ParallelSafe: false })
                    return false;
            }
            if (nested && (!Array.TrueForAll(plan.Excluders, static excluder => excluder.ParallelSafe)
                || !Array.TrueForAll(plan.Projections, static projection => projection.ParallelSafe)))
            {
                return false;
            }
            foreach (var slot in plan.Slots)
            {
                if (slot.Nested is { } body && !DecidedByRows(body, nested: true))
                    return false;
            }
            return true;
        }

        /// <summary>Whether <paramref name="write"/> to identity table <paramref name="entry"/> of <paramref name="plan"/> keeps every row of the order in its place.</summary>
        public bool Keeps(Heap.SeekJournalEvent write, int entry, CursorSourcePlan plan)
        {
            switch (write.Kind)
            {
                case Heap.SeekJournalKind.Delete:
                    return this.deleteKeeps[entry];
                case Heap.SeekJournalKind.Update when this.placingColumns[entry] is { } columns:
                    var table = plan.IdentityTables[entry];
                    return (plan.IdentityKeys[entry] is not { ClusteredDescending: not null, Ordinals: { } key } || Unchanged(table, write, key))
                        && Unchanged(table, write, columns);
                default:
                    return false;
            }
        }

        private static bool Unchanged(HeapTable table, Heap.SeekJournalEvent write, int[] ordinals)
        {
            foreach (var ordinal in ordinals)
            {
                if (!RowDecoder.DecodeColumn(table.StoredColumns, write.OldImage!, ordinal, table.Heap)
                    .IsIdenticalTo(RowDecoder.DecodeColumn(table.StoredColumns, write.NewImage!, ordinal, table.Heap)))
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>
    /// <paramref name="cached"/> while no base table's heap has changed since
    /// it was read, or has changed only by writes keeping every row in its
    /// place (<see cref="CursorOrderRules"/>), else the joined rows read
    /// again, for a DYNAMIC cursor with no row limit or row-level security
    /// filter, an ORDER BY only an index delivers, and rows that can be read
    /// at their addresses; null for
    /// any other, and while a <c>STATISTICS IO</c> report counts the walk's
    /// reads.
    /// </summary>
    /// <remarks>
    /// The writes are read off the heaps' seek journals, which reading the
    /// order turns on, so a <c>WHERE CURRENT OF</c> update loop reads the
    /// order once rather than at every fetch after an update.
    /// </remarks>
    internal static CursorOrder? DynamicOrder(CursorSourcePlan plan, BatchContext batch, CursorOrder? cached)
    {
        var rules = plan.OrderRules ??= CursorOrderRules.For(plan);
        if (rules == CursorOrderRules.Unordered || batch.Connection.StatementIo is not null)
            return null;
        var tables = plan.IdentityTables;
        foreach (var table in tables)
        {
            if (RowSecurity.For(batch, table) is { Filter: not null })
                return null;
        }
        if (cached?.ReadOn(rules) is { } kept)
            return kept;
        // Read before the scan, so a write landing during it is journaled past
        // the order's generation for the next fetch to judge.
        var generations = Array.ConvertAll(tables, static table => table.Heap.ActivateSeekJournal());
        return new CursorOrder(plan, generations, [.. EnumerateCursorRows(plan, batch, outerResolver: null, applyRowLimit: false, identityOnly: true)]);
    }

    /// <summary>
    /// The recursive body of <see cref="EnumerateForCursor"/>. A deferred
    /// slot re-enters here on its own plan, so its rows carry the addresses of
    /// the base tables its body read; <paramref name="outerResolver"/> is the
    /// enclosing tuple's resolver, non-null when this plan is an APPLY right
    /// side (or sits under one). <paramref name="onlyAddresses"/>, one per
    /// identity table as a row's <see cref="CursorRow.Rids"/> holds them,
    /// confines each base table's scan to the row at its address, or to none
    /// where the address is null. <paramref name="identityOnly"/> leaves the
    /// rows' WHERE unjudged and their select list read only for their ORDER BY
    /// key, for the order a DYNAMIC cursor keeps (<see cref="DynamicOrder"/>).
    /// </summary>
    private static List<CursorRow> EnumerateCursorRows(
        CursorSourcePlan plan,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        bool applyRowLimit,
        (int Page, int Slot)?[]? onlyAddresses = null,
        bool identityOnly = false)
    {
        if (plan.InstallsRowAddresses)
            batch.CurrentStatement.RowAddresses ??= new();
        var sources = plan.Sources;
        var width = sources.Length;
        var identityWidth = plan.IdentityTables.Length;
        var orderBy = plan.OrderBy;

        // Hoisted per-row scaffolding: one mutable tuple, one cached
        // self-referencing resolver lambda (never a local function passed as
        // its own selfRecursive argument — that allocates a delegate per
        // resolution per row), one RuntimeContext. The join fold, the deferred
        // slots' correlation and the projection pass below share all three.
        var current = new byte[]?[width];
        var memo = new SourceColumnMemo();
        SqlValue resolve(MultiPartName name) => ResolveAcrossTuple(sources, current, name, batch, outerResolver, memo);
        var runtime = new RuntimeContext(resolve, batch);

        // Live per-slot candidates: a base-table slot snapshots its heap, a
        // deferred slot runs its nested plan. Taken once per call so the join
        // fold can revisit the inner sides without re-walking pages, and against
        // the *enclosing* scope — only APPLY makes a right side lateral, so a
        // plain derived table naming a sibling's column reports Msg 207 here
        // exactly as it does on the read path. An APPLY right side does
        // correlate, so its scan starts empty and the fold appends per left row
        // against the tuple resolver.
        var scans = new CursorSlotScan[width];
        for (var i = 0; i < width; i++)
        {
            scans[i] = new CursorSlotScan(plan.SlotIdentityWidth[i]);
            if (!IsApplySlot(plan, i))
                AppendCursorSlotRows(scans[i], plan, i, batch, outerResolver, applyRowLimit, onlyAddresses);
        }

        var tuples = FoldCursorTuples(plan, scans, current, runtime, batch, resolve, applyRowLimit);

        var rows = new List<CursorRow>(tuples.Count);
        foreach (var tuple in tuples)
        {
            var rids = new (int Page, int Slot)?[identityWidth];
            var identityKeys = new SqlValue[]?[identityWidth];
            var uniquifiers = new long[identityWidth];
            for (var i = 0; i < width; i++)
            {
                var scan = scans[i];
                var offset = plan.SlotIdentityOffset[i];
                if (tuple[i] < 0)
                {
                    current[i] = null;
                    continue; // NULL-extended: identity span stays null
                }
                current[i] = scan.Bytes[tuple[i]];
                var span = tuple[i] * scan.IdentityWidth;
                for (var k = 0; k < scan.IdentityWidth; k++)
                {
                    rids[offset + k] = scan.Rids[span + k];
                    identityKeys[offset + k] = scan.IdentityKeys[span + k];
                    uniquifiers[offset + k] = scan.Uniquifiers[span + k];
                }
            }
            if (identityOnly)
            {
                var placement = orderBy.Count == 0
                    ? []
                    : ComputeOrderKeys(orderBy, ProjectCursorRow(plan, runtime, out _), plan.ColumnNames, projectionSources: null, distinct: false, batch, resolve);
                rows.Add(new CursorRow([], placement, identityKeys, uniquifiers, rids));
                continue;
            }

            var keep = true;
            foreach (var excluder in plan.Excluders)
            {
                if (excluder.Run(runtime) != true)
                {
                    keep = false;
                    break;
                }
            }
            if (!keep)
                continue;

            var values = ProjectCursorRow(plan, runtime, out var projectionError);
            var orderKey = orderBy.Count == 0
                ? []
                : ComputeOrderKeys(orderBy, values, plan.ColumnNames, projectionSources: null, distinct: false, batch, resolve);

            rows.Add(new CursorRow(values, orderKey, identityKeys, uniquifiers, rids, projectionError));
        }

        rows.Sort((a, b) => CompareCursorRows(plan, a, b));
        return applyRowLimit && plan.RowLimit is { } limit ? ApplyCursorRowLimit(plan, rows, limit, batch) : rows;
    }

    /// <summary>
    /// The plan's select list over the tuple <paramref name="runtime"/> reads,
    /// and the error it raised, if any: the columns from the one that raised
    /// on read NULL, the error waiting for a fetch to land on the row.
    /// </summary>
    private static SqlValue[] ProjectCursorRow(CursorSourcePlan plan, RuntimeContext runtime, out SimulatedSqlException? projectionError)
    {
        var values = new SqlValue[plan.Projections.Length];
        projectionError = null;
        for (var i = 0; i < values.Length; i++)
        {
            if (projectionError is not null)
            {
                values[i] = SqlValue.Null(SqlType.Int32);
                continue;
            }
            try
            {
                values[i] = plan.Projections[i].Run(runtime);
            }
            catch (SimulatedSqlException error) when (!error.EndedLockWait)
            {
                projectionError = error;
                values[i] = SqlValue.Null(SqlType.Int32);
            }
        }
        return values;
    }

    /// <summary>
    /// Trims an ordered cursor row list to the plan's <c>TOP</c> /
    /// <c>OFFSET</c> / <c>FETCH</c> window, resolving the counts against the
    /// executing batch and honoring <c>PERCENT</c> / <c>WITH TIES</c> through
    /// the same <see cref="ComputeTopCap{T}"/> the read path uses — so the rows
    /// a KEYSET cursor admits at OPEN are exactly the rows the equivalent
    /// SELECT would return.
    /// </summary>
    private static List<CursorRow> ApplyCursorRowLimit(CursorSourcePlan plan, List<CursorRow> rows, CursorRowLimit limit, BatchContext batch)
    {
        var top = limit.Top is null
            ? default
            : limit.Percent
                ? new TopSpec(null, new TopPercent(() => ResolveTopPercentValue(limit.Top, batch)), limit.WithTies)
                : new TopSpec(ResolveRowCountLimit(limit.Top, RowLimitKind.Top, batch), null, limit.WithTies);
        var offset = ResolveRowCountLimit(limit.Offset, RowLimitKind.Offset, batch) ?? 0;
        var cap = ComputeTopCap(rows, row => row.OrderKey, plan.OrderBy, top, ResolveRowCountLimit(limit.Fetch, RowLimitKind.Fetch, batch));

        var start = Math.Min(offset, rows.Count);
        var length = rows.Count - start;
        if (cap is { } limited)
            length = Math.Min(length, Math.Max(limited, 0));
        return rows.GetRange(start, length);
    }

    /// <summary>The live row at <paramref name="address"/>, as the heap's walk would yield it there, or none.</summary>
    private static IEnumerable<(int PageIndex, int SlotIndex, byte[] Bytes)> RowAt(Heap heap, (int Page, int Slot) address)
    {
        if (heap.ReadLiveRow(address.Page, address.Slot) is { } bytes)
            yield return (address.Page, address.Slot, bytes);
    }

    /// <summary>True when slot <paramref name="index"/> is the right side of a
    /// <c>CROSS</c> / <c>OUTER APPLY</c>, whose rows depend on the left tuple
    /// and so can't be scanned once up front.</summary>
    private static bool IsApplySlot(CursorSourcePlan plan, int index) =>
        index > 0 && plan.Joins[index - 1].Kind is JoinKind.CrossApply or JoinKind.OuterApply;

    /// <summary>
    /// Appends slot <paramref name="index"/>'s current candidate rows to
    /// <paramref name="scan"/>. A base-table slot walks its heap, decoding the
    /// chosen unique key per row; a deferred slot re-enters
    /// <see cref="EnumerateCursorRows"/> on its body plan and re-encodes the
    /// body's projected values into the bytes the outer plan's column
    /// resolution decodes, carrying the body's own addresses through unchanged.
    /// A <em>view</em> slot re-raises <paramref name="applyRowLimit"/> for its
    /// subtree: real re-evaluates a view's own row limit on every FETCH, while
    /// a derived table's or CTE's limit only picks the KEYSET membership at
    /// OPEN (both probe-confirmed). <paramref name="onlyAddresses"/> confines
    /// the slot to its span of them, as <see cref="EnumerateCursorRows"/>
    /// takes them.
    /// </summary>
    private static void AppendCursorSlotRows(
        CursorSlotScan scan,
        CursorSourcePlan plan,
        int index,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        bool applyRowLimit,
        (int Page, int Slot)?[]? onlyAddresses = null)
    {
        if (plan.Slots[index].Table is { } table)
        {
            var identity = plan.IdentityKeys[plan.SlotIdentityOffset[index]];
            var ordinals = identity.Ordinals;
            var uniquified = identity.Uniquified;
            var storedColumns = table.StoredColumns;
            // A cursor's read lists its work table ahead of the table it reads.
            var io = batch.Connection.StatementIo;
            var counts = io?.Touch(table);
            _ = counts?.ScanCount += 1;
            var lastPage = -1;
            var addresses = batch.CurrentStatement.RowAddresses;
            var rows = onlyAddresses is null ? table.Heap.EnumerateRowsWithAddress()
                : onlyAddresses[plan.SlotIdentityOffset[index]] is { } address ? RowAt(table.Heap, address)
                : [];
            foreach (var (page, slot, bytes) in RowSecurity.FilterAddressedRows(table, rows, batch))
            {
                counts?.Enter(page, ref lastPage);
                addresses?.Record(bytes, page, slot);
                scan.Bytes.Add(bytes);
                scan.Rids.Add((page, slot));
                scan.Uniquifiers.Add(uniquified ? table.Heap.UniquifierOf((page, slot)) : 0);
                if (ordinals is not { } keyOrdinals)
                {
                    scan.IdentityKeys.Add(null);
                    continue;
                }
                var key = new SqlValue[keyOrdinals.Length];
                for (var k = 0; k < keyOrdinals.Length; k++)
                    key[k] = RowDecoder.DecodeColumn(storedColumns, bytes, keyOrdinals[k], table.Heap);
                scan.IdentityKeys.Add(key);
            }
            io?.UseWorktable();
            return;
        }

        // The outer plan resolves this slot's columns by decoding bytes laid
        // out per the source's declared schema, so the body's projected values
        // are re-encoded to it — the same schema the deferred source's row
        // stream carries on the ordinary read path.
        var deferred = plan.Slots[index];
        var storedSchema = plan.Sources[index].StoredSchema;
        var nestedAddresses = onlyAddresses?[plan.SlotIdentityOffset[index]..(plan.SlotIdentityOffset[index] + plan.SlotIdentityWidth[index])];
        foreach (var row in EnumerateCursorRows(deferred.Nested!, batch, outerResolver, applyRowLimit || deferred.ThroughView is not null, nestedAddresses))
        {
            if (row.ProjectionError is { } error)
                throw error;
            scan.Bytes.Add(EncodeDeferredRow(storedSchema, row.Values));
            scan.Rids.AddRange(row.Rids);
            scan.IdentityKeys.AddRange(row.IdentityKeys);
            scan.Uniquifiers.AddRange(row.Uniquifiers);
        }
    }

    /// <summary>
    /// A deferred body's projected <paramref name="values"/> encoded as the
    /// source's declared <paramref name="storedSchema"/> lays a row out, which
    /// the outer plan's column resolution decodes.
    /// </summary>
    private static byte[] EncodeDeferredRow(HeapColumn[] storedSchema, SqlValue[] values)
    {
        for (var c = 0; c < values.Length; c++)
        {
            if (values[c].Type != storedSchema[c].Type)
                values[c] = values[c].CoerceTo(storedSchema[c].Type);
        }
        return RowEncoder.EncodeRow(storedSchema, values);
    }

    /// <summary>
    /// Folds the cursor's JOIN chain into one row-index tuple per joined row:
    /// slot <c>i</c> holds the index into <c>scans[i]</c>, or <c>-1</c> for a
    /// NULL-extended outer-join side. A left-deep loop over index tuples,
    /// since every joined row keeps its per-source addresses; a level whose
    /// ON predicate equates its source with the sources left of it buckets
    /// its rows by those keys, as the read path's hash join does, and judges
    /// what remains of the predicate over the rows a left tuple's keys find,
    /// in scan order, where the nested loop judged it over every pair.
    /// </summary>
    /// <remarks>
    /// The ON predicate evaluates through the shared <paramref name="current"/>
    /// tuple, whose slots past the level being joined are cleared so a
    /// forward reference reads as NULL rather than a stale left-sibling row.
    /// RIGHT / FULL track a matched bitmap across the whole left iteration and
    /// emit the unmatched right rows afterwards with every prior slot
    /// NULL-filled, matching <c>EnumerateJoinedRows</c>'s semantics. An APPLY
    /// right side has no precomputed scan: its rows are appended to the shared
    /// slot scan per left tuple (so the indices stay stable) and consumed
    /// immediately, with <c>OUTER APPLY</c> null-filling an empty result.
    /// </remarks>
    private static List<int[]> FoldCursorTuples(
        CursorSourcePlan plan,
        CursorSlotScan[] scans,
        byte[]?[] current,
        RuntimeContext runtime,
        BatchContext batch,
        Func<MultiPartName, SqlValue> resolve,
        bool applyRowLimit)
    {
        var width = scans.Length;
        var accumulated = new List<int[]>(scans[0].Bytes.Count);
        for (var r = 0; r < scans[0].Bytes.Count; r++)
        {
            var seed = new int[width];
            Array.Fill(seed, -1);
            seed[0] = r;
            accumulated.Add(seed);
        }

        for (var level = 1; level < width; level++)
        {
            var join = plan.Joins[level - 1];
            var right = scans[level];
            var lateral = IsApplySlot(plan, level);
            // RIGHT / FULL need the unmatched-right tail, so track which right
            // rows a left row paired with across the whole left iteration.
            var keepUnmatchedRight = join.Kind is JoinKind.Right or JoinKind.Full;
            var matched = new bool[lateral ? 0 : right.Bytes.Count];
            var next = new List<int[]>();
            var hashed = lateral || join.OnPredicate is not { } predicate || TryPlanEquiKeys(predicate, plan.Sources, level, batch) is not { } equi
                ? null
                : new CursorLevelBuckets(equi, right, current, level, runtime);
            foreach (var left in accumulated)
            {
                for (var i = 0; i < width; i++)
                    current[i] = i < level && left[i] >= 0 ? scans[i].Bytes[left[i]] : null;

                var from = 0;
                var to = right.Bytes.Count;
                if (lateral)
                {
                    // The right side correlates with the left tuple `current`
                    // holds at this point; its rows append to the shared scan so
                    // the tuple indices below stay valid for the projection pass.
                    from = to;
                    AppendCursorSlotRows(right, plan, level, batch, resolve, applyRowLimit);
                    to = right.Bytes.Count;
                }

                var any = false;
                // A hashed level passes only the rows its keys find, judging
                // what remains of the predicate over them.
                for (var r = hashed?.First(runtime) ?? from; r >= 0 && r < to; r = hashed?.Next(r) ?? (r + 1))
                {
                    current[level] = right.Bytes[r];
                    if (hashed is null ? join.OnPredicate is { } on && on.Run(runtime) != true : !ResidualMatches(hashed.Residual, runtime))
                        continue;
                    var row = (int[])left.Clone();
                    row[level] = r;
                    next.Add(row);
                    any = true;
                    if (!lateral)
                        matched[r] = true;
                }

                if (!any && join.Kind is JoinKind.Left or JoinKind.Full or JoinKind.OuterApply)
                    next.Add((int[])left.Clone());
            }

            for (var r = 0; keepUnmatchedRight && r < matched.Length; r++)
            {
                if (matched[r])
                    continue;
                var row = new int[width];
                Array.Fill(row, -1);
                row[level] = r;
                next.Add(row);
            }

            accumulated = next;
        }

        return accumulated;
    }

    /// <summary>
    /// A join level's rows bucketed by the keys its ON predicate equates with
    /// the sources left of it (<see cref="TryPlanEquiKeys"/>), for
    /// <see cref="FoldCursorTuples"/>: the rows a left tuple's keys find, in
    /// scan order, are each key's first row and the chain from it. A row with
    /// a NULL key is in no bucket.
    /// </summary>
    private sealed class CursorLevelBuckets
    {
        /// <summary>What remains of the ON predicate past the keys, judged over the rows they find.</summary>
        public readonly BooleanExpression[] Residual;

        private readonly EquiKey[] keys;
        private readonly Dictionary<SqlValueKey, (int Head, int Tail)> buckets;

        /// <summary>Each row's successor with its key, or -1.</summary>
        private readonly int[] chains;

        private readonly SqlValue[] probe;

        /// <summary>Buckets <paramref name="scan"/>'s rows, each read in slot <paramref name="level"/> of <paramref name="current"/>.</summary>
        public CursorLevelBuckets(EquiJoinPlan plan, CursorSlotScan scan, byte[]?[] current, int level, RuntimeContext runtime)
        {
            this.Residual = plan.Residual;
            this.keys = plan.Keys;
            this.probe = new SqlValue[plan.Keys.Length];
            var count = scan.Bytes.Count;
            this.chains = new int[count];
            this.buckets = new(count);
            var scratch = new SqlValue[plan.Keys.Length];
            for (var r = 0; r < count; r++)
            {
                this.chains[r] = -1;
                current[level] = scan.Bytes[r];
                if (!TryComputeKeyInto(plan.Keys, runtime, rightSide: true, scratch, out var key))
                    continue;
                ref var chain = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(this.buckets, key, out var existed);
                if (existed)
                {
                    this.chains[chain.Tail] = r;
                    chain.Tail = r;
                }
                else
                {
                    // The dictionary holds the scratch array as its key.
                    chain = (r, r);
                    scratch = new SqlValue[plan.Keys.Length];
                }
            }
            current[level] = null;
        }

        /// <summary>
        /// The first row the keys of the left tuple <paramref name="runtime"/>
        /// reads find, or -1; as in the read path's hash join, an empty level
        /// computes no key.
        /// </summary>
        public int First(RuntimeContext runtime) =>
            this.chains.Length > 0 && TryComputeKeyInto(this.keys, runtime, rightSide: false, this.probe, out var key) && this.buckets.TryGetValue(key, out var chain)
                ? chain.Head
                : -1;

        /// <summary>The row after <paramref name="row"/> with its key, or -1.</summary>
        public int Next(int row) => this.chains[row];
    }

    /// <summary>
    /// Total-order comparison between two cursor rows: ORDER BY key first (per
    /// the SELECT's ASC/DESC flags), then each base table's rows in the order
    /// a scan walks them — a clustered table by its key, NULLs first under an
    /// ascending column, then by uniquifier; a heap by address — with the
    /// address as the final tiebreak, unique within a heap and so across the
    /// join. Drives both the sort in <see cref="EnumerateForCursor"/> and
    /// DYNAMIC next/prior navigation, so a DYNAMIC cursor meets a row whose
    /// clustered key an UPDATE moved ahead of it again, as real's does.
    /// </summary>
    internal static int CompareCursorRows(CursorSourcePlan plan, CursorRow a, CursorRow b)
    {
        var orderBy = plan.OrderBy;
        var c = orderBy.Count == 0 ? 0 : CompareOrderKeys(a.OrderKey, b.OrderKey, orderBy);
        for (var i = 0; c == 0 && i < a.Rids.Length; i++)
        {
            if (plan.IdentityKeys[i].ClusteredDescending is { } descending
                && a.IdentityKeys[i] is { } left
                && b.IdentityKeys[i] is { } right)
            {
                c = CompareKeyTuples(left, right, descending);
                if (c == 0)
                    c = a.Uniquifiers[i].CompareTo(b.Uniquifiers[i]);
            }
            if (c == 0)
                c = CompareRids(a.Rids[i], b.Rids[i]);
        }
        return c;
    }

    /// <summary>Ascending compare of two stable addresses, a missing one
    /// (NULL-extended outer-join side) sorting first.</summary>
    private static int CompareRids((int Page, int Slot)? a, (int Page, int Slot)? b)
    {
        if (a is not { } left)
            return b is null ? 0 : -1;
        if (b is not { } right)
            return 1;
        var c = left.Page.CompareTo(right.Page);
        return c != 0 ? c : left.Slot.CompareTo(right.Slot);
    }

    /// <summary>
    /// True when <paramref name="row"/> is the joined row KEYSET member
    /// <paramref name="member"/> snapshotted at OPEN: per base table, the
    /// <see cref="CursorIdentityKey"/> values when the table has a key — so an
    /// UPDATE to those columns unmakes the match, as on real SQL Server —
    /// joined by the address and uniquifier under a non-unique clustered key,
    /// else the address alone.
    /// </summary>
    internal static bool CursorIdentityMatches(CursorSourcePlan plan, CursorRow row, CursorRow member)
    {
        for (var i = 0; i < member.Rids.Length; i++)
        {
            bool same;
            if (member.IdentityKeys[i] is { } key)
            {
                same = row.IdentityKeys[i] is { } live && CompareKeyTuples(live, key) == 0;
                if (same && plan.IdentityKeys[i].Uniquified)
                    same = row.Uniquifiers[i] == member.Uniquifiers[i] && Nullable.Equals(row.Rids[i], member.Rids[i]);
            }
            else
            {
                same = row.IdentityKeys[i] is null && Nullable.Equals(row.Rids[i], member.Rids[i]);
            }
            if (!same)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Ascending lexicographic compare of two key tuples (NULL smallest,
    /// cross-type promoted). Used by the keyset's identity-match step when
    /// the base table has a unique key.
    /// </summary>
    internal static int CompareKeyTuples(SqlValue[] a, SqlValue[] b, bool[]? descending = null)
    {
        for (var i = 0; i < a.Length; i++)
        {
            var lk = a[i];
            var rk = b[i];
            int c;
            if (lk.IsNull && rk.IsNull)
            {
                c = 0;
            }
            else if (lk.IsNull)
            {
                c = -1;
            }
            else if (rk.IsNull)
            {
                c = 1;
            }
            else if (lk.Type == rk.Type)
            {
                c = lk.CompareTo(rk);
            }
            else
            {
                var common = SqlType.Promote(lk.Type, rk.Type);
                c = lk.CoerceTo(common).CompareTo(rk.CoerceTo(common));
            }
            if (c != 0)
                return descending is not null && descending[i] ? -c : c;
        }
        return 0;
    }
}
