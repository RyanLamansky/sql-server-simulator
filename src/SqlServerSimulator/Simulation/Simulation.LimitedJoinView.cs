using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// A write through a join view, CTE or derived table that limits or
    /// numbers its rows, or reads one that does on the way to the table
    /// written: real writes the rows its body yields and no other (probed
    /// 2027-01-01 against SQL Server 2025: <c>WITH d AS (SELECT TOP (1) a.id,
    /// a.v FROM a JOIN b ON … ORDER BY a.due) UPDATE d SET v = 1</c> writes one
    /// row of <c>a</c>). Once the statement's columns have named the table, the
    /// view is as one over that table alone
    /// (<see cref="View.WritingOnly"/>), whose body is run once for its rows,
    /// each with the address of the base row it shows, as a single table's
    /// limited view is (<see cref="MaterializeRowSelectiveViewRows"/>); the
    /// other tables' columns are what those rows hold. Null where nothing on
    /// the way limits or numbers the rows, which the walk of the join itself
    /// serves (<c>RunJoinViewUpdate</c>).
    /// </summary>
    /// <exception cref="SimulatedSqlException">Msg 4405 / 4406, as <see cref="ResolveJoinViewSetTargets"/> raises them.</exception>
    private static View? LimitedJoinTarget(BatchContext batch, View view, MultiPartName written, List<(string? ColumnName, Expression Expr)> rawAssignments)
    {
        if (view.IsCorrelated)
            return null;
        var chain = BuildJoinViewChain(batch, view, written.ToString());
        chain.TargetIsDerivedTable = view.IsDerivedTable;
        var (path, assignments) = ResolveJoinViewSetTargets(batch, chain, rawAssignments, written.ToString());
        if (LimitedJoinTarget(batch, view, chain, path, written) is not { } target)
            return null;
        CheckJoinViewBrokenChains(batch, chain, target.BaseTable!, [.. view.OutputColumns.Select(static column => column.Name)], assignments);
        return target;
    }

    /// <summary><see cref="LimitedJoinTarget(BatchContext, View, MultiPartName, List{ValueTuple{string, Expression}})"/> of a write settled to go down <paramref name="chain"/> by <paramref name="path"/>.</summary>
    private static View? LimitedJoinTarget(BatchContext batch, View view, JoinViewChain chain, int[] path, MultiPartName written, bool always = false)
    {
        var (limited, windowed) = (false, false);
        var level = chain;
        for (var depth = 0; ; depth++)
        {
            foreach (var passed in level.Views)
            {
                limited |= passed.IsRowLimited;
                windowed |= passed.IsWindowed;
            }
            if (depth == path.Length - 1)
                break;
            level = level.Nested[path[depth]]!;
        }
        // A single table's limited view, which a join may read as a source.
        var source = level.Sources[path[^1]];
        if (source.UpdatableView() is { } last)
        {
            limited |= last.IsRowLimited;
            windowed |= last.IsWindowed;
        }
        if (!(limited || windowed || always) || chain.TableAt(path) is not { } table)
            return null;
        var simulation = batch.Connection.Simulation;
        var body = simulation.ParseViewBodyPlan(batch, view);
        var ordinals = new int[view.OutputColumns.Length];
        for (var i = 0; i < ordinals.Length; i++)
            ordinals[i] = WrittenOrdinal(chain, path, i);
        var target = view.WritingOnly(table, ordinals, body, ViewColumnsFor(batch, view, written));
        if (chain.HasCheckOptionAlong(path))
            target.CheckOptionCheck = (written, running) => PathRowRemainsVisible(running, chain, path, table, written);
        target.IsRowLimited = limited;
        target.IsWindowed = windowed;
        target.ReadsPastLocks = source.WrittenHints is { ReadPast: true } || source.ReadsPastLocks;
        target.BodyReadsPast = source.WrittenHints is { ReadPast: true };
        target.TargetHints = source.WrittenHints ?? source.ReferenceLockHints;
        level = chain;
        for (var depth = 0; depth < path.Length; level = level.Nested[path[depth]]!, depth++)
        {
            var bottom = level.Views[0];
            if ((ReferenceEquals(bottom, view) ? body : bottom.UnstoredBody) is { } unstored)
                _ = target.WrittenSources!.Add(unstored.UpdatabilityProfile!.Sources[path[depth]]);
            else
                target.WrittenViews![bottom] = path[depth];
        }
        return target;
    }

    /// <summary>Keeps the row the body of <paramref name="view"/> yielded for <paramref name="baseRow"/>, where <c>OUTPUT</c> may read it (<see cref="StatementContext.YieldedRows"/>).</summary>
    private static void NoteYieldedRow(BatchContext batch, View? view, SqlValue[]? baseRow, SqlValue[]? yielded)
    {
        if (view is not null && baseRow is not null && yielded is not null && ReadsYieldedRows(view))
            (batch.CurrentStatement.YieldedRows ??= new(ReferenceEqualityComparer.Instance))[baseRow] = yielded;
    }

    /// <summary>
    /// The OUTPUT shape of a write through a body numbering its rows or joining
    /// them: <c>DELETED</c> reads the row it yielded, and <c>INSERTED</c> only a
    /// column the written row alone computes, any other being Msg 404 (probed
    /// 2027-01-01 against SQL Server 2025).
    /// </summary>
    private static ViewOutputShape YieldedRowOutputShape(BatchContext batch, View view, MultiPartName writtenName, HeapTable table)
    {
        var body = YieldingBody.Of(batch, view, view);
        return new(ViewColumnsFor(batch, view, writtenName), ReadingYieldedRows(view.BaseColumnOrdinals, body, table), ordinal => !body.ReadsWrittenRowAlone(ordinal));
    }

    /// <summary>
    /// Has <c>OUTPUT</c> read a window's column as real computes it there: over
    /// the rows written alone, so that <c>DELETE d OUTPUT deleted.rn WHERE rn =
    /// 4</c> answers 1, and not as the <c>WHERE</c> and <c>SET</c> read it
    /// (probed 2027-01-01 against SQL Server 2025). Asked with the rows to be
    /// written settled and none written.
    /// </summary>
    private static void NumberWrittenRows(BatchContext batch, View? view, HeapTable table, OutputProjection? output, IEnumerable<(int Page, int Slot, SqlValue[]? Old)> written)
    {
        if (view is not { IsWindowed: true } || output is null || batch.CurrentStatement.YieldedRows is not { } yielded)
            return;
        var body = YieldingBody.Of(batch, view, view);
        var numbered = new HashSet<int>();
        output.VisitTargetReads(name =>
        {
            if (view.OrdinalOf(name) is >= 0 and var ordinal && body.ReadsWindow(ordinal))
                _ = numbered.Add(ordinal);
        });
        if (numbered.Count == 0)
            return;
        if (body.OverRows(batch, view) is not { } over)
            throw new NotSupportedException($"OUTPUT reading a window function's column of '{view.Name}' through another view, common table expression or derived table isn't modeled.");

        var addresses = batch.CurrentStatement.RowAddresses ??= new();
        var images = new List<byte[]>();
        var olds = new Dictionary<(int Page, int Slot), SqlValue[]>();
        foreach (var (page, slot, old) in written)
        {
            if (old is null || table.Heap.ReadSlotBytes(page, slot) is not { } image)
                continue;
            addresses.Record(image, page, slot);
            images.Add(image);
            olds[(page, slot)] = old;
        }
        foreach (var row in over(images))
        {
            if (row[^1].IsNull || !olds.Remove(RowLocator.Unpack(row[^1].AsInt64), out var old))
                continue;
            var shown = (SqlValue[])yielded[old].Clone();
            foreach (var ordinal in numbered)
                shown[ordinal] = row[ordinal];
            yielded[old] = shown;
        }
    }

    // Apart from the parse, whose state a plan the cache keeps may not reach.
    private static Func<SqlValue[], int, BatchContext, SqlValue> ReadingYieldedRows(int[] ordinals, YieldingBody body, HeapTable table) =>
        (row, ordinal, batch) => ordinals[ordinal] is >= 0 and var direct ? ReadStored(table, row, direct, batch)
            : batch.CurrentStatement.YieldedRows is { } yielded && yielded.TryGetValue(row, out var shown) ? shown[ordinal]
            : body.Read(table, row, ordinal, batch);

    private static SqlValue ReadStored(HeapTable table, SqlValue[] row, int ordinal, BatchContext batch) =>
        table.Columns[ordinal] is { Computed: not null, IsPersisted: false } ? EvaluateComputedColumn(table, row, ordinal, batch) : row[ordinal];

    /// <summary>A body a write goes through, with the one of its sources leading to the table written and the body that is, where it is no table.</summary>
    private sealed class YieldingBody(ViewUpdatabilityProfile profile, int written, YieldingBody? below)
    {
        /// <summary>Whether column <paramref name="ordinal"/> reads the rows beside its own, here or in a body below.</summary>
        public bool ReadsWindow(int ordinal)
        {
            var windowed = false;
            profile.Projections[ordinal].Walk(ref windowed, static (node, _, ref windowed) => !(windowed |= node is WindowExpression));
            if (windowed || below is null)
                return windowed;
            profile.Projections[ordinal].VisitColumnReferences(name =>
            {
                var (source, column) = Selection.FindSourceColumn(profile.Sources, name, reads: false);
                windowed |= source == written && below.ReadsWindow(column);
            });
            return windowed;
        }

        /// <summary>The body's rows over given rows of the table written; null where that table, or the window, is another body's.</summary>
        public Func<List<byte[]>, IEnumerable<SqlValue[]>>? OverRows(BatchContext batch, View view) =>
            below is null && batch.Connection.Simulation.ParseViewBodyPlan(batch, view).WindowsOver is { } over
                ? images => over(batch, written, RowsSource(profile.Sources[written], images, profile.Sources[written].LobStore))
                : null;

        /// <summary>The body of <paramref name="level"/>, on the way <paramref name="target"/> takes to its table.</summary>
        public static YieldingBody Of(BatchContext batch, View level, View target)
        {
            var profile = batch.Connection.Simulation.ParseViewBodyPlan(batch, level).UpdatabilityProfile!;
            var written = profile.Sources.Length == 1 ? 0
                : target.WrittenViews!.TryGetValue(level, out var place) ? place
                : Array.FindIndex(profile.Sources, target.WrittenSources!.Contains);
            return new(profile, written, profile.Sources[written] is { BackingTable: null } source ? Of(batch, source.UpdatableView()!, target) : null);
        }

        /// <summary>Whether column <paramref name="ordinal"/> reads nothing but the written table's row: no other table's, and no row beside it, as a window does.</summary>
        public bool ReadsWrittenRowAlone(int ordinal)
        {
            var windowed = false;
            profile.Projections[ordinal].Walk(ref windowed, static (node, _, ref windowed) => !(windowed |= node is WindowExpression));
            var alone = !windowed;
            profile.Projections[ordinal].VisitColumnReferences(name =>
            {
                var (source, column) = Selection.FindSourceColumn(profile.Sources, name, reads: false);
                alone = alone && source == written && below?.ReadsWrittenRowAlone(column) != false;
            });
            return alone;
        }

        /// <summary>Column <paramref name="ordinal"/>, one of those, computed from <paramref name="row"/> of <paramref name="table"/>.</summary>
        public SqlValue Read(HeapTable table, SqlValue[] row, int ordinal, BatchContext batch) =>
            profile.Projections[ordinal].Run(new RuntimeContext(
                name =>
                {
                    var column = Selection.FindSourceColumn(profile.Sources, name, reads: false).ColumnIndex;
                    return below is null ? ReadStored(table, row, column, batch) : below.Read(table, row, column, batch);
                },
                batch));
    }

    /// <summary>
    /// The join <paramref name="view"/> as one over the only table it reads,
    /// beside sources building their rows out of none (<c>VALUES</c>, a
    /// <c>SELECT</c> without a <c>FROM</c>, one a <c>CROSS APPLY</c> computes
    /// with), which is what a <c>DELETE</c> through it removes rows of; null
    /// where it reads several, Msg 4405 to one (probed 2027-01-01 against SQL
    /// Server 2025).
    /// </summary>
    private static View? LoneTableTarget(BatchContext batch, View view, MultiPartName written)
    {
        if (!view.IsJoinUpdatable || view.IsCorrelated)
            return null;
        var chain = BuildJoinViewChain(batch, view, written.ToString());
        List<int> path = [];
        for (var level = chain; ;)
        {
            var read = Array.FindIndex(level.Sources, static source => !BuildsItsRows(source));
            if (read < 0 || Array.FindIndex(level.Sources, read + 1, static source => !BuildsItsRows(source)) >= 0)
                return null;
            path.Add(read);
            if (level.Sources[read] is not { BackingTable: null } source)
                break;
            if (source.UpdatableView() is not { } inner || !ReadsThroughChain(inner))
                return null;
            level = level.Nested[read] ??= BuildJoinViewChain(batch, inner, nested: true);
        }
        var target = LimitedJoinTarget(batch, view, chain, [.. path], written, always: true);
        if (target is not null)
            CheckJoinViewBrokenChains(batch, chain, target.BaseTable!, [.. view.OutputColumns.Select(static column => column.Name)], [], ["DELETE"]);
        return target;

        static bool BuildsItsRows(FromSource source) => source.ConstructsRows || source.DerivedTable is { Body.BranchFromSources: [] };
    }

    // The column of the table path leads to that column `ordinal` of the
    // chain's topmost view shows as it is; -1 for any other.
    private static int WrittenOrdinal(JoinViewChain chain, int[] path, int ordinal)
    {
        for (var depth = 0; ; depth++)
        {
            if (BottomColumn(chain, chain.Views.Length - 1, ordinal) is not { } read)
                return -1;
            (var source, ordinal) = Selection.FindSourceColumn(chain.Sources, read.ReferencedName, reads: false);
            if (source != path[depth])
                return -1;
            if (depth == path.Length - 1)
                return ordinal;
            chain = chain.Nested[path[depth]]!;
        }
    }
}
