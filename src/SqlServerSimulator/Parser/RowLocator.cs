using System.Globalization;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Reads the base row a FROM source's current row came from — its stable
/// <c>(page, slot)</c> heap address — from inside an expression, which only
/// ever sees a row through its column resolver.
/// </summary>
/// <remarks>
/// <para>
/// A locator is asked for by name: a column reference whose leaf carries a
/// marker character no identifier can spell. <see cref="TextPointerMarker"/>
/// in front of a column's leaf asks for that column's <c>TEXTPTR</c>, which
/// needs the row's address and the cell together;
/// <see cref="AddressMarker"/> followed by a source index asks for the
/// address alone, packed into a <c>bigint</c>. The name travels through the
/// ordinary resolver chain, so a locator correlates to an enclosing query's
/// source exactly as a column does, and the per-enumeration
/// <see cref="SourceColumnMemo"/> binds it once, on its miss path, as
/// <c>(-2 - source, column)</c>. The tuple resolver already branches on a
/// negative source for the outer-scope fallthrough, so an ordinary column
/// resolution pays nothing for the locator's existence.
/// </para>
/// <para>
/// The address itself comes from <see cref="RowAddressMap"/>: a heap source
/// hands out a fresh <c>byte[]</c> per row, and every producer of those
/// arrays (the scan, the clustered-order walk, the index-seek and snapshot
/// materializations) records the array it yields against the address it read
/// it from, but only while the executing statement has installed a map —
/// which a plan whose query reads a locator does as it starts, and a consumer
/// that wants the addresses of a body's rows does around its run. With no map
/// installed each producer tests one hoisted local per row.
/// </para>
/// <para>
/// Because the locator is a value, it rides through every stage that carries
/// projected values — <c>TOP</c>, a sort, a window function — which is what
/// lets a write through a row-limited or windowed body (see
/// <see cref="Selection.ExecuteWithRowAddresses"/>) find the base row behind
/// each row the body yields.
/// </para>
/// </remarks>
internal static class RowLocator
{
    public const char TextPointerMarker = '\u001E';
    public const char AddressMarker = '\u001F';

    /// <summary>The name <c>TEXTPTR(<paramref name="column"/>)</c> resolves.</summary>
    public static MultiPartName TextPointerName(MultiPartName column) =>
        column.WithLeaf(TextPointerMarker + column.Leaf);

    /// <summary>The name the address of the current row of the FROM source written at <paramref name="place"/> resolves as.</summary>
    public static MultiPartName AddressName(int place) =>
        new(AddressMarker + place.ToString(CultureInfo.InvariantCulture));

    public static bool IsLocatorName(MultiPartName name) =>
        name.Leaf is [TextPointerMarker or AddressMarker, ..];

    /// <summary>
    /// Binds a locator name across <paramref name="sources"/>: <c>(-2 - s, c)</c>
    /// for a text pointer of source <c>s</c>'s column <c>c</c>, <c>(-2 - s, -1)</c>
    /// for source <c>s</c>'s address, or <c>(-1, -1)</c> when the column is
    /// the enclosing scope's. An address is asked for by the source's
    /// <see cref="FromSource.WrittenPlace"/>, since a join runs its sources in
    /// an order of its own.
    /// </summary>
    public static (int SourceIndex, int ColumnIndex) Find(FromSource[] sources, MultiPartName name)
    {
        var leaf = name.Leaf;
        if (leaf[0] == AddressMarker)
        {
            var place = int.Parse(leaf.AsSpan(1), CultureInfo.InvariantCulture);
            var index = sources.Length == 1 ? 0 : Array.FindIndex(sources, source => source.WrittenPlace == place);
            return index >= 0 ? (-2 - index, -1) : (-1, -1);
        }
        var (s, c) = Selection.FindSourceColumn(sources, name.WithLeaf(leaf[1..]));
        return s < 0 ? (-1, -1) : (-2 - s, c);
    }

    /// <summary>
    /// The value a locator bound by <see cref="Find"/> reads off the current
    /// row: NULL for a NULL-extended outer-join side.
    /// </summary>
    public static SqlValue Resolve(FromSource[] sources, byte[]?[] tuple, int boundSource, int column, BatchContext batch)
    {
        var s = -2 - boundSource;
        var bytes = tuple[s];
        if (column < 0)
        {
            return bytes is not null && batch.CurrentStatement.RowAddresses is { } map && map.TryGet(bytes, out var address)
                ? SqlValue.FromInt64(Pack(address))
                : SqlValue.Null(SqlType.BigInt);
        }

        var source = sources[s];
        if (source.BackingTable is not { } table || source.LateralPlan is not null)
            throw SimulatedSqlException.OnlyBaseTableColumnsInTextPtr();
        if (bytes is null)
            return SqlValue.Null(VarbinarySqlType.Get(LegacyTextPointer.Width));
        if (batch.CurrentStatement.RowAddresses is not { } addresses || !addresses.TryGet(bytes, out var rowAddress))
            throw new NotSupportedException($"TEXTPTR over '{source.Qualifier}' isn't modeled for this row source: its rows don't carry the address a text pointer names.");
        return LegacyTextPointer.For(table, column, rowAddress, Selection.DecodeOrCompute(source, column, bytes, batch));
    }

    public static long Pack((int Page, int Slot) address) => ((long)address.Page << 32) | (uint)address.Slot;

    public static (int Page, int Slot) Unpack(long packed) => ((int)(packed >> 32), (int)(uint)packed);
}

/// <summary>
/// What a write reading its target without locks asks of a row another session
/// is writing (<see cref="BatchContext.SettleTargetRow"/>): made before the
/// read, whose rows are as they were committed for as long as the heap stands
/// at <see cref="Generation"/> with nobody writing it.
/// </summary>
/// <param name="table">The target.</param>
/// <param name="qualifies">Whether the statement would write the row at an address were it an image.</param>
/// <param name="mode">The lock its write is waited for in.</param>
/// <param name="keysPutBack">See <see cref="KeysPutBack"/>, for a read begun already.</param>
internal sealed class TargetSettling(HeapTable table, Func<(int Page, int Slot), byte[], bool> qualifies, LockMode mode = LockMode.Update, long? keysPutBack = null)
{
    public readonly HeapTable Table = table;

    public readonly LockMode Mode = mode;

    /// <summary><see cref="HeapTable.KeysPutBack"/> as the read began, noted ahead of its first look at the table.</summary>
    public readonly long KeysPutBack = keysPutBack ?? Volatile.Read(ref table.KeysPutBack);

    public readonly long Generation = Volatile.Read(ref table.Heap.MutationGeneration);

    /// <summary>Whether whatever has been read of the table is as it was committed: nobody writes it, and in that order nobody has since the read began.</summary>
    public bool NothingWritten => Volatile.Read(ref this.Table.ActiveDataWriters) == 0 && Volatile.Read(ref this.Table.Heap.MutationGeneration) == this.Generation;

    public bool Qualifies((int Page, int Slot) address, byte[] image)
    {
        try
        {
            return qualifies(address, image);
        }
        catch (SimulatedSqlException)
        {
            // An image the statement never judges can't raise for it; whether
            // the row qualifies is the settled row's to say. That goes for a
            // lock wait of the join's that times out or deadlocks too: real
            // waits for the target's row first, and what stands in the join's
            // way then ends the statement as its own read meets it.
            return true;
        }
    }
}

/// <summary>
/// The addresses of the heap rows a statement has read, keyed by the
/// <c>byte[]</c> instance each producer yielded (reference identity — heap
/// producers copy every row out of its page, so an instance names one read of
/// one row). Installed on <see cref="StatementContext.RowAddresses"/> only
/// while something will ask; see <see cref="RowLocator"/>.
/// </summary>
/// <remarks>
/// A record is an append, and the dictionary over the instances is built only
/// as far as a lookup that misses the newest record needs it. A consumer
/// streaming a producer asks for the row just yielded — a joined write's
/// target scanned as the probe side asks only for that — where a dictionary
/// insert per scanned row, with the identity hash it stamps on each array,
/// measured about a third of a joined UPDATE scanning 200k target rows to
/// rewrite 11k (2026-10-17). A later record of one instance wins: the newest
/// record is the last, and the dictionary takes the records in order.
/// </remarks>
internal sealed class RowAddressMap(bool newestOnly = false)
{
    /// <summary>What settles each row of a joined write's target before it is recorded; null for any other read.</summary>
    public TargetSettling? Settling;

    /// <summary>A segment's length: a power of two, and its array below the large-object heap's threshold.</summary>
    private const int SegmentLength = 4096;

    private readonly List<(byte[] Row, int Page, int Slot)[]> segments = [];
    private (byte[] Row, int Page, int Slot)[] tail = [];
    private int count;

    /// <summary>The records <see cref="indexed"/> covers, built on the first lookup missing the newest record.</summary>
    private Dictionary<byte[], (int Page, int Slot)>? byRow;
    private int indexed;

    public void Record(byte[] row, int page, int slot)
    {
        if (newestOnly)
            this.count = 0;
        var at = this.count & (SegmentLength - 1);
        if (at == 0 && !(newestOnly && this.tail.Length != 0))
            this.segments.Add(this.tail = new (byte[], int, int)[newestOnly ? 1 : SegmentLength]);
        this.tail[at] = (row, page, slot);
        this.count++;
    }

    /// <summary>The address of the row recorded last.</summary>
    public (int Page, int Slot) Newest => this.tail[(this.count - 1) & (SegmentLength - 1)] is var (_, page, slot) ? (page, slot) : default;

    public bool TryGet(byte[] row, out (int Page, int Slot) address)
    {
        if (this.count != 0)
        {
            ref var newest = ref this.tail[(this.count - 1) & (SegmentLength - 1)];
            if (ReferenceEquals(newest.Row, row))
            {
                address = (newest.Page, newest.Slot);
                return true;
            }
        }

        var byRow = this.byRow ??= new(ReferenceEqualityComparer.Instance);
        for (; this.indexed < this.count; this.indexed++)
        {
            var (recorded, page, slot) = this.segments[this.indexed / SegmentLength][this.indexed & (SegmentLength - 1)];
            byRow[recorded] = (page, slot);
        }
        return byRow.TryGetValue(row, out address);
    }
}

/// <summary>
/// The address of the current row of the FROM source written at
/// <paramref name="place"/>, as a <c>bigint</c> <see cref="RowLocator.Pack"/> reads back — the column
/// <see cref="Selection.ExecuteWithRowAddresses"/> appends to a body's
/// projection. Never parsed from text.
/// </summary>
internal sealed class RowAddress(int place) : Expression
{
    private readonly MultiPartName name = RowLocator.AddressName(place);

    public override SqlValue Run(RuntimeContext runtime) => runtime.ResolveColumn(this.name);

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => SqlType.BigInt;

    internal override string DebugDisplay() => $"ROW_ADDRESS({this.name.Leaf[1..]})";

    internal override void Describe(NodeShape shape) => shape.Local(this.name.Leaf);
}

/// <summary>
/// Passes the first joined row that shows each row of the FROM source written
/// at <paramref name="place"/>, and none that shows no row of it — a filter for
/// one run, which it keeps the rows met in, so it goes last of the filters.
/// Never parsed from text.
/// </summary>
internal sealed class FirstOfEachRow(int place) : BooleanExpression
{
    private readonly RowAddress address = new(place);
    private readonly HashSet<long> met = [];

    public override bool? Run(RuntimeContext runtime) => this.address.Run(runtime) is { IsNull: false } row && this.met.Add(row.AsInt64);

    internal override string DebugDisplay() => $"FIRST_OF_EACH({this.address.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Local(this.met).Child(this.address);

    internal override bool ParallelSafe => false;

    internal override void VisitOperandExpressions(Action<Expression> visitor) => visitor(this.address);
}
