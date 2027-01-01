using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

internal sealed partial class Selection
{
    /// <summary>
    /// The ORDER BY elimination of <see cref="TryApplyOrderedScan"/> for a join
    /// whose sort reads one source alone: <c>TOP (1) … FROM c CROSS JOIN o
    /// ORDER BY c.id</c> scans <c>c</c> in key order and streams, where a sort
    /// would buffer every joined tuple to keep one. Returns the chain driven
    /// from that source's ordered scan, or null to sort as before.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The fold drives from the leftmost source and every join kind admitted
    /// here — INNER, CROSS, LEFT and the two APPLYs — emits a left row's
    /// tuples together, before the next left row's, so the joined stream is in
    /// the leftmost source's order. Where the sort columns hold a unique key of
    /// that source two of its rows never tie, so the stable sort the stream
    /// replaces kept each left row's tuples in exactly the order the fold emits
    /// them, and the streamed rows are the sorted rows, ties and all; a page
    /// takes any index's order, whose ties come in the clustered key's as a
    /// lone table's do. A select list drawing <c>NEXT VALUE FOR</c> declines, as the sort
    /// draws for every row it ranks.
    /// </para>
    /// <para>
    /// For a page alone (<paramref name="rowsWanted"/>) the WHERE may test that
    /// source, ahead of the first join, and the others, which leaves it to be
    /// seen whether the page fills soon (<see cref="PageOrElse"/>). One that
    /// tests a column of another that a key or index leads with declines, since
    /// a seek may find its few rows sooner — but not for a read that keeps
    /// the locks it takes, or passes over others', as a worker claiming its next
    /// job does: <c>SELECT TOP (1) … FROM job WITH (UPDLOCK, READPAST) JOIN
    /// queue … ORDER BY job.id</c> locks the rows it reads, so that sorting
    /// them all leaves a second worker none where real reads and locks one
    /// (probed 2027-01-01 against SQL Server 2025). Such a read takes a source
    /// further right too, the joins reordered to drive from it, and is what <paramref name="onlyForLocks"/> asks for
    /// alone: the rows a <c>ROW_NUMBER()</c> bound keeps.
    /// </para>
    /// </remarks>
    private static (FromSource[] Sources, JoinSpec[] Joins, bool Tentative)? TryDriveInOrder(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<OrderBySpec> orderBy,
        List<BooleanExpression> excluders,
        long rowsWanted,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver,
        bool onlyForLocks = false)
    {
        if (sources.Length < 2 || ContainsJoinGroup(joins))
            return null;
        foreach (var join in joins)
        {
            if (join.Kind is not (JoinKind.Inner or JoinKind.Cross or JoinKind.Left or JoinKind.CrossApply or JoinKind.OuterApply))
                return null;
        }

        var driver = -1;
        var orderOrdinals = new HashSet<int>();
        foreach (var spec in orderBy)
        {
            if (spec.Expr is not Reference { ReferencedName: { ImmediateQualifier: not null } name } column
                || FindSourceColumn(sources, name).SourceIndex is not (>= 0 and var source)
                || (driver >= 0 && source != driver)
                || !TryIdentifyIndexableColumn(sources[source], column, out var ordinal))
            {
                return null;
            }
            driver = source;
            _ = orderOrdinals.Add(ordinal);
        }
        if (sources[driver] is not { BackingTable: { } table, HeapPlan: { } planned })
            return null;

        var paged = rowsWanted != long.MaxValue;
        var plan = batch.PlanForRead(table, planned);
        var locks = paged && (plan.RowTxScoped || plan.SkipBlockedRows);
        if (!locks && (onlyForLocks || driver != 0 || !(paged || HoldsUniqueKey(table, orderOrdinals))))
            return null;

        List<BooleanExpression> own = [], conjuncts = [];
        var tentative = false;
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        foreach (var conjunct in conjuncts)
        {
            var (first, last) = SourcesReadRepeatably(conjunct, sources);
            if (first == driver && last == driver)
                own.Add(conjunct);
            else if (!locks && (first < 0 || (first == last && ReadsALeadingKey(sources[first], conjunct))))
                return null;
            else
                tentative = !locks;
        }
        if ((conjuncts.Count != 0 && !paged) || expressions.Exists(DrawsNextValue)
            || (tentative && expressions.Exists(static expression => expression is AssignmentExpression)))
        {
            return null;
        }

        if (driver != 0)
        {
            var drives = new int[sources.Length];
            Array.Fill(drives, -1);
            drives[driver] = 1;
            if (ReorderJoinChain(sources, joins, conjuncts, drives, int.MaxValue, batch) is not { } reordered || !ReferenceEquals(reordered.Sources[0], sources[driver]))
                return null;
            (sources, joins) = reordered;
        }

        if (!(paged && TryScanIndexInOrder([sources[0]], NoJoins, orderBy, own, 0, conjuncts.Count == 0 ? rowsWanted : long.MaxValue, batch, outerResolver, out var ordered, out _))
            && !TryApplyOrderedScan([sources[0]], NoJoins, orderBy, own, 0, batch, outerResolver, out ordered, out _, rowsWanted: paged ? rowsWanted : 1))
        {
            return null;
        }
        sources = (FromSource[])sources.Clone();
        sources[0] = ordered[0];
        sources[0].DrivesPage = paged;
        // One that may fail waits for the joins and tests it was written beside,
        // which may be its guard.
        _ = own.RemoveAll(static test => test.MayFail);
        if (own.Count != 0)
        {
            BooleanExpression.SortByCost(own);
            joins = (JoinSpec[])joins.Clone();
            joins[0] = joins[0].Testing(own, own: null);
        }
        return (sources, joins, tentative);

        // Whether the test reads a column of its source some key or index
        // leads with, by which a seek may find its few rows.
        static bool ReadsALeadingKey(FromSource source, BooleanExpression test)
        {
            // A view's or derived table's rows are found by what its own query
            // takes the test for.
            if (source.BackingTable is not { } table)
                return true;
            var leads = false;
            test.VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
                leads |= TryIdentifyIndexableColumn(source, new Reference(name), out var ordinal) && LeadsSomeKeyOrIndex(table, ordinal)));
            return leads;
        }
    }

    /// <summary>The most rows a page's source is read for each it wants before the page is given up, and for any page.</summary>
    private const int RowsReadPerRowWanted = 16, RowsReadForAPage = 64;

    /// <summary>
    /// The page a chain driven in order (<see cref="TryDriveInOrder"/>) comes
    /// to, where it fills within a few of its source's rows, and otherwise what
    /// <paramref name="sorted"/> answers: a filter on another table that keeps
    /// few rows or none would have the source read to its end. A page given up
    /// leaves nothing behind: a select list that assigns variables isn't tried,
    /// and <c>SET STATISTICS IO</c> reports the sort's reads alone.
    /// </summary>
    private static IEnumerable<SqlValue[]> PageOrElse(
        FromSource[] sources, long rowsWanted, BatchContext batch, Func<FromSource[], IEnumerable<SqlValue[]>> page, Func<IEnumerable<SqlValue[]>> sorted)
    {
        var budget = Math.Max(rowsWanted * RowsReadPerRowWanted, RowsReadForAPage);
        var gaveUp = false;
        var read = batch.Connection.StatementIo?.Mark();
        IEnumerable<byte[]> Within(IEnumerable<byte[]> rows)
        {
            foreach (var row in rows)
            {
                if (--budget < 0)
                {
                    gaveUp = true;
                    yield break;
                }
                yield return row;
            }
        }

        // A row another session holds ends the attempt rather than being
        // waited for: the sort's plan may read none of them (probed 2027-01-01
        // against SQL Server 2025, where a filter on the other table keeping no
        // row answers at once beside a locked one).
        List<SqlValue[]>? filled;
        var connection = batch.Connection;
        var (timeout, behind) = (connection.LockTimeoutMillis, connection.LockTimeoutBehindAttempt);
        (connection.LockTimeoutMillis, connection.LockTimeoutBehindAttempt) = (0, behind ?? timeout);
        try
        {
            sources = (FromSource[])sources.Clone();
            sources[0] = sources[0].WithFilteredRows(Within(sources[0].RowsFor(batch)));
            sources[0].DrivesPage = true;
            filled = [.. page(sources)];
        }
        catch (SimulatedSqlException error) when (error.MayBeAskedAgain || error.Number == 1222)
        {
            // Raised, or not, in the order the sort's plan meets it.
            filled = null;
        }
        finally
        {
            (connection.LockTimeoutMillis, connection.LockTimeoutBehindAttempt) = (timeout, behind);
        }
        if (filled is not null && !gaveUp)
        {
            foreach (var row in filled)
                yield return row;
            yield break;
        }
        batch.Connection.StatementIo?.ReturnTo(read);
        foreach (var row in sorted())
            yield return row;
    }
}
