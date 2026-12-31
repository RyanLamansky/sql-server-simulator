using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// When a variable-assigning SELECT assigns, against its DISTINCT and ORDER BY.
partial class Selection
{
    /// <summary>
    /// Settles which of a variable-assigning query's assignments are computed
    /// for every row with the variables as the statement found them and
    /// assigned once every row is in (<see cref="AssignedAtEnd"/>), where the
    /// last row's values stand; the rest run row by row in the query's order,
    /// each reading what the row before left. The terms of
    /// <paramref name="orderBy"/> that name an item by its place become the
    /// item's own expression, so that no row's order is read from what it
    /// assigned.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Real computes a sort's terms ahead of the sort, and with them, over one
    /// source, everything the query computes: <c>SELECT @s = @s + name FROM t
    /// ORDER BY LEN(name)</c> leaves the last row's name alone, where
    /// <c>ORDER BY name</c> joins every row's. A row limit has only a term's
    /// own expression computed ahead, <c>SELECT TOP 3 @s = @s + name … ORDER BY
    /// LEN(name)</c> joining three (probed 2026-12-31 against SQL Server 2025,
    /// some 500 queries).
    /// </para>
    /// <para>
    /// A term is computed unless it is a column, an aggregate, a window
    /// function, a subquery or what the rows are grouped by, the same for every
    /// row, or one step from one of those (<see cref="SortTerms"/>). A window
    /// function has what is computed ahead of a sort other than its own weighed
    /// as a filter does, and so has an aggregate assigned ahead of a sort by
    /// another. Terms behind columns that tell every row apart order nothing, so
    /// aren't computed.
    /// </para>
    /// <para>
    /// With a filter just beneath the sort real weighs what it would carry
    /// through it, and leaves values wider than what they are made of to the
    /// rows sorted (<see cref="WidensRows"/>): <c>… WHERE id > 0 ORDER BY
    /// LEN(name)</c> joins every name again. The same weighing has a narrow
    /// one computed ahead of a sort by plain columns, <c>SELECT @n = @n + v …
    /// WHERE v > 10 ORDER BY name</c>, where there is one
    /// (<see cref="AssigningSort"/>). A filter that keeps every row real can
    /// sort ahead of, and then weighs the plain columns the query reads instead
    /// (<see cref="AssigningSort.Computes"/>). It never leaves them where a term reads
    /// a variable or an aggregate or draws a <c>NEWID()</c>.
    /// </para>
    /// </remarks>
    private static AssignmentExpression?[]? SettleAssignments(
        BatchContext batch, FromSource[] sources, JoinSpec[] joins, FromClause fromClause, List<Expression> expressions,
        List<OrderBySpec> orderBy, bool aggregates, List<WindowExpression> windows, bool limited, Func<MultiPartName, SqlType> resolveColumnType, ref bool distinct, out AssigningSort? sortDecides)
    {
        sortDecides = null;
        var assignments = expressions.ConvertAll(static expression => (AssignmentExpression)expression);
        if (distinct)
        {
            var values = assignments.ConvertAll(static assignment => assignment.Source);
            if (DeriveOutputKeys(sources, joins, fromClause, values, distinct: false, aggregates, batch, resolveColumnType) is null)
                return AtEnd(assignments, static _ => true);
            // Real drops a DISTINCT over rows that are distinct already.
            distinct = false;
        }

        for (var i = 0; i < orderBy.Count; i++)
        {
            if (orderBy[i] is { IsOrdinal: true } ordinal)
                orderBy[i] = OrderBySpec.FromExpression(assignments[ordinal.Ordinal - 1].Source, ordinal.Descending);
        }

        var ahead = new HashSet<AssignmentExpression>(ReferenceEqualityComparer.Instance);
        var (hasComputedTerm, settlesFirst) = (false, false);
        var grouped = aggregates || fromClause.GroupingSets.Count > 0;
        var terms = new SortTerms(batch, sources, grouped, fromClause, resolveColumnType);
        var sorting = new List<(Expression Term, bool Descending)>();
        // The terms as written, and what they come to (SortTerms.PartOf), with
        // how much wider the first are.
        var (written, parts, widened) = (new HashSet<ShapeKey>(), new HashSet<ShapeKey>(), 0);
        var ordered = new HashSet<(int Source, int Column)>();
        for (var i = 0; i < orderBy.Count && !TellsRowsApart(sources, fromClause, grouped, ordered, parts); i++)
        {
            var term = orderBy[i].Expr!;
            var key = GroupingKey(sources, Peel(term));
            if (Varies(term) && written.Add(key))
            {
                var part = terms.PartOf(term);
                widened += SortedWidth(term.GetSqlType(batch, resolveColumnType), maxLength: null);
                if (parts.Add(GroupingKey(sources, part)))
                {
                    sorting.Add((part, orderBy[i].Descending));
                    widened -= SortedWidth(part.GetSqlType(batch, resolveColumnType), maxLength: null);
                }
            }
            if (Peel(term) is Reference reference && FindSourceColumnOfAnyKind(sources, reference.ReferencedName) is ( >= 0, >= 0) column)
                _ = ordered.Add(column);
            if (terms.FormOf(term) != SortForm.Computed)
                continue;
            hasComputedTerm = true;
            term.Walk(ref settlesFirst, static (node, _, ref reads) => !(reads |= node is VariableReference or NewId or NewSequentialId or AggregateExpression));
            foreach (var assignment in assignments)
            {
                if (key.Equals(GroupingKey(sources, Peel(assignment.Source))))
                    _ = ahead.Add(assignment);
            }
        }
        // A subquery over rows makes the query a join to real.
        var joined = sources is not [{ BackingCatalogView: null }] || expressions.Exists(ReadsRows) || orderBy.Exists(static term => ReadsRows(term.Expr!));
        var filters = FiltersBeneath(sources, fromClause, grouped);
        if (!hasComputedTerm)
        {
            if (limited || joined || sorting.Count == 0)
                return null;
            var weighs = grouped ? sorting.Exists(term => !terms.IsGroupKey(term.Term))
                : windows.Count != 0 ? windows.Exists(static window => window.PartitionBy.Length + window.OrderBy.Length != 0) && !SortsAsAWindow(sources, windows, sorting)
                : filters;
            if (!weighs || WidensRows(batch, sources, assignments, grouped ? parts : written, grouped ? widened : 0, resolveColumnType))
                return null;
            var unfiltered = new SortedParts(batch, sources, assignments, parts, resolveColumnType);
            if (!grouped && windows.Count == 0)
                unfiltered.AddFilters(fromClause.Excluders);
            foreach (var assignment in assignments)
                unfiltered.AddRead(assignment.Source);
            if (grouped || windows.Count != 0)
            {
                // A HAVING counts only where no aggregate is assigned, and then
                // as a filter does, which how many groups it keeps decides.
                var filtersGroups = windows.Count == 0 && filters && !assignments.Exists(static assignment => ReadsAggregate(assignment.Source));
                if (filtersGroups)
                    unfiltered.AddRead(fromClause.Having!);
                if (unfiltered.Assigned + widened <= unfiltered.Width || (filtersGroups && fromClause.GroupingSetsWritten))
                    return AtEnd(assignments, static _ => true);
                if (filtersGroups)
                    sortDecides = new AssigningSort([.. assignments], fromClause.Having!);
                return null;
            }
            // Whether there is anything to sort is known as the statement runs.
            sortDecides = new AssigningSort(sources[0], sorting, fromClause.Excluders, [.. assignments], unfiltered.Texts, unfiltered.Assigned + widened - unfiltered.Width,
                variesInLength: assignments.Exists(static assignment => !assignment.DeclaredType.IsFixedLength) || sorting.Exists(term => !term.Term.GetSqlType(batch, resolveColumnType).IsFixedLength));
            return null;
        }
        var rowByRow = limited || joined || (!settlesFirst && filters && WidensRows(batch, sources, assignments, written, widened: 0, resolveColumnType, asRead: grouped && !fromClause.GroupingSetsWritten && assignments.Exists(static assignment => ReadsAggregate(assignment.Source))));
        return AtEnd(assignments, rowByRow ? ahead.Contains : static _ => true);
    }

    /// <summary>
    /// A filtered assigning query sorted by plain columns, whose assignments
    /// are made from the last row alone if real sorts the rows, which how many
    /// there are and which index gives their order decide as it runs.
    /// </summary>
    internal sealed class AssigningSort
    {
        public readonly AssignmentExpression[] Assignments;

        /// <summary>Whether real may sort the rows ahead of filtering them, to be assigned from as they are, if only the filter dropped none (<see cref="Computes"/>).</summary>
        public readonly bool SortsAheadOfFilter;

        // The table the rows are read from, null where they aren't a table's as
        // they stand; the text columns the filter reads, null for one that isn't
        // the table's; and what those may take, short of which sorting ahead is
        // the wider way.
        private readonly HeapTable? rowsOf;
        private readonly List<int?> texts = [];
        private readonly int room;
        private readonly bool variesInLength;

        // The table the sorted columns come from, null where no index can give
        // their order; the source that tells which columns are read, null
        // through a view; and the columns, less those an equality leaves one
        // value, which an index may lead with.
        private readonly HeapTable? table;
        private readonly FromSource? source;
        private readonly List<int> ordinals = [];
        private readonly List<bool> descending = [];
        private readonly List<int> pinned = [];

        /// <summary>Whether the rows come of a body that sorts them so itself.</summary>
        private readonly bool givenInOrder;

        // The COUNT(*) a grouped query's HAVING compares, null for none, with
        // the most it has to be above; and whether it asks anything else.
        private readonly AggregateExpression? counted;
        private readonly double above;
        private readonly bool asksMore, keepsFew;

        /// <summary>Whether this is of a grouped query, which <see cref="ComputesGroups"/> settles.</summary>
        public readonly bool OfGroups;

        public AssigningSort(AssignmentExpression[] assignments, BooleanExpression having)
        {
            (this.Assignments, this.OfGroups, this.SortsAheadOfFilter) = (assignments, true, true);
            foreach (var conjunct in ConjunctsOf([having]))
            {
                if (conjunct.TryGetRangeOperands(out var left, out var op, out var right) && left is AggregateExpression { Kind: AggregateKind.Count or AggregateKind.CountBig, Distinct: false } count
                    && op is RangeComparison.Greater or RangeComparison.GreaterOrEqual && right is Value { Constant: { IsNull: false, Type.Category: SqlTypeCategory.Integer } least })
                {
                    (this.counted, this.above) = (count, Math.Max(this.above, least.CoerceTo(SqlType.BigInt).AsInt64 - (op == RangeComparison.Greater ? 0 : 1)));
                }
                else
                {
                    this.asksMore = true;
                    this.keepsFew |= conjunct.TryGetEqualityOperands(out _, out _);
                }
            }
        }

        /// <summary>The place of the <c>COUNT(*)</c> <see cref="ComputesGroups"/> adds up among <paramref name="aggregates"/>, -1 for none.</summary>
        public int PlaceOfCount(List<AggregateExpression> aggregates) => this.counted is null ? -1 : aggregates.IndexOf(this.counted);

        /// <summary>
        /// <see cref="Computes"/> of a grouped query's <paramref name="kept"/>
        /// of <paramref name="groups"/>, over <paramref name="rows"/> rows. What a
        /// <c>HAVING COUNT(*) > n</c> keeps real reckons from the average alone,
        /// as if the groups' sizes were spread about it as counts are, and the
        /// sort goes first once the groups it takes to be missed would save it
        /// enough work (probed 2026-12-31 against SQL Server 2025, 58 tables of 1
        /// to 100 groups under each n; within a row or two of where it turns, not
        /// always).
        /// </summary>
        public bool ComputesGroups(int groups, int kept, long rows)
        {
            if (this.keepsFew || (this.asksMore && kept != groups))
                return true;
            // No group is of none.
            if (this.counted is null || this.above < 1 || groups == 0)
                return false;
            var average = (double)rows / groups;
            var spread = (this.above + 0.25 - average) / Math.Sqrt(average);
            // The normal distribution's share below it, by a logistic curve.
            var missed = groups / (1 + Math.Exp(-((0.07056 * spread * spread * spread) + (1.5976 * spread))));
            return WorkOfSorting(groups) - WorkOfSorting(groups - missed) > 2;

            static double WorkOfSorting(double count) => count <= 1 ? 0 : count * Math.Log(count);
        }

        // `texts` are the columns of variable length the filter reads, and
        // `room` the bytes they may take of a row before sorting ahead of the
        // filter is the wider way; `variesInLength` says whether the other way
        // carries anything of variable length too.
        public AssigningSort(
            FromSource source, List<(Expression Term, bool Descending)> terms, List<BooleanExpression> filters, AssignmentExpression[] assignments, List<Reference> texts, int room, bool variesInLength)
        {
            (this.Assignments, this.room, this.variesInLength) = (assignments, room, variesInLength);
            var columns = terms.ConvertAll(static term => term.Term as Reference);
            var filtered = texts.ConvertAll(static text => (Reference?)text);
            var tests = new List<List<Reference?>>();
            var sortsAhead = AddTests(filters);
            var throughView = false;
            while (source.LateralPlan is { } plan)
            {
                // Rows that come of a body as it stands aren't told apart from
                // those its reader's filter kept.
                if ((plan.SeekShape ?? source.BodySeekShape) is not { PassesRowsOn: true, Sources: [var beneath], Joins: [] } body)
                {
                    this.SortsAheadOfFilter = sortsAhead && texts.Count == 0 && room > 0 && plan.SeekShape is null && source.BodySeekShape is null;
                    this.givenInOrder = plan.SortedOutputs is { } given && given.Length >= columns.Count;
                    for (var i = 0; i < columns.Count && this.givenInOrder; i++)
                    {
                        this.givenInOrder = columns[i] is { } sorted && FindSourceColumnOfAnyKind([source], sorted.ReferencedName) is (0, var column)
                            && plan.SortedOutputs![i] == (column, terms[i].Descending);
                    }
                    return;
                }
                throughView |= plan.SeekShape is null;
                foreach (var read in (List<List<Reference?>>)[columns, filtered, .. tests])
                {
                    for (var i = 0; i < read.Count; i++)
                    {
                        read[i] = read[i] is { } outer && FindSourceColumnOfAnyKind([source], outer.ReferencedName) is (0, >= 0 and var column)
                            && column < body.Projections.Length && body.Projections[column] is { } projected ? Peel(projected) as Reference : null;
                    }
                }
                (source, filters) = (beneath, body.Filters);
                sortsAhead &= AddTests(filters);
            }
            if (source.BackingTable is not { } backing)
                return;
            // Rows sought by the clustered key are filtered already.
            var key = ClusteredScan.KeyOrdinals(backing) is [var first, ..] ? first : -1;
            this.SortsAheadOfFilter = sortsAhead && room > texts.Count * TextOverhead && !backing.IsTableVariable && !tests.TrueForAll(read => read.Exists(column => OrdinalOf(column) == key));
            this.rowsOf = backing;
            foreach (var text in filtered)
                this.texts.Add(OrdinalOf(text));
            if (columns.Contains(null))
                return;
            var conjuncts = ConjunctsOf(filters);
            this.pinned.AddRange(CollectSingleValuePins(source, conjuncts).Keys);
            for (var i = 0; i < columns.Count; i++)
            {
                if (columns[i] is not { } read || !TryIdentifyIndexableColumn(source, read, out var ordinal))
                    return;
                if (this.pinned.Contains(ordinal))
                    continue;
                this.ordinals.Add(ordinal);
                this.descending.Add(terms[i].Descending);
                // What follows a key orders nothing.
                if (HoldsUniqueKey(source.BackingTable, [.. this.ordinals]))
                    break;
            }
            (this.table, this.source) = (source.BackingTable, throughView ? null : source);

            int? OrdinalOf(Reference? column) => column is not null && TryIdentifyIndexableColumn(source, column, out var ordinal) ? ordinal : null;

            // Notes the columns each condition reads; whether real has
            // statistics for all of them: of what a function makes of a column
            // it has none, and reckons that some rows go.
            bool AddTests(List<BooleanExpression> filters)
            {
                var guesses = false;
                foreach (var conjunct in ConjunctsOf(filters))
                {
                    var state = (Read: new List<Reference?>(), Guesses: false);
                    conjunct.Walk(ref state, static (node, _, ref state) =>
                    {
                        if (node is Reference read)
                            state.Read.Add(read);
                        state.Guesses |= node is Expression and not (Reference or Parenthesized or TwoSidedExpression or Expressions.Negate or IsNullExpression or Coalesce or CaseExpression or Cast or ConvertExpression)
                            && Varies(node);
                        return true;
                    });
                    tests.Add(state.Read);
                    guesses |= state.Guesses;
                }
                return !guesses;
            }
        }

        /// <summary>
        /// Whether the assignments are made from the last of the
        /// <paramref name="sorted"/> rows alone: the filter dropped some of
        /// those <paramref name="read"/>, or of the table's where a seek or a
        /// body read them (<paramref name="narrowed"/>), or sorting ahead of it
        /// is the wider way. Real goes by its statistics, where a filter that
        /// keeps every row, <c>active = 1</c> of a table all active, is one to
        /// sort ahead of (one row of 2,000 dropped being enough to tell), and a
        /// text column the filter reads takes its average length and two bytes,
        /// two more where nothing else carried is of variable length (probed
        /// 2026-12-31 against SQL Server 2025).
        /// </summary>
        public bool Computes(int read, int sorted, bool narrowed)
        {
            if (sorted != read || (narrowed && this.rowsOf is { } whole && sorted < whole.Heap.CountLiveRows()))
                return true;
            if (this.texts.Count == 0)
                return false;
            var taken = this.variesInLength ? 0.0 : TextOverhead;
            foreach (var text in this.texts)
                taken += TextOverhead + (text is { } ordinal ? this.AverageLength(ordinal) : 0);
            return taken >= this.room;
        }

        // The average bytes of a column over the first rows, a NULL taking none.
        private double AverageLength(int ordinal)
        {
            var (bytes, rows) = (0L, 0);
            foreach (var (_, _, row) in this.rowsOf!.Heap.EnumerateRowsWithAddress())
            {
                var value = RowDecoder.DecodeColumn(this.rowsOf.StoredColumns, row, ordinal, this.rowsOf.Heap);
                bytes += value.IsNull ? 0 : DataLength.ByteCount(value);
                if (++rows == RowsSampled)
                    break;
            }
            return rows == 0 ? 0 : (double)bytes / rows;
        }

        private const int TextOverhead = 2, RowsSampled = 1000;

        /// <summary>
        /// Whether real sorts the rows and weighs what to sort: not over a heap
        /// without an index, and not where an index gives the order (probed
        /// 2026-12-31 against SQL Server 2025).
        /// </summary>
        public bool Sorts()
        {
            if (this.table is null)
                return !this.givenInOrder;
            if ((this.table.KeyConstraints.IsEmpty && this.table.Indexes.IsEmpty) || this.ordinals.Count == 0 || InOrder([], []))
                return false;
            foreach (var ordinal in this.pinned)
            {
                if (InOrder([ordinal], [false]) || InOrder([ordinal], [true]))
                    return false;
            }
            return true;

            bool InOrder(int[] leading, bool[] leadingDescending) =>
                IndexInOrder(this.table, this.source?.ReadColumns, [.. leading, .. this.ordinals], [.. leadingDescending, .. this.descending], (int)this.table.Heap.CountLiveRows()).Direction != 0;
        }
    }

    /// <summary>
    /// The assignments <paramref name="batch"/>'s statement makes from the last
    /// row alone (<see cref="AssignedAtEnd"/>), once it is known whether the
    /// rows are sorted, or may make so (<see cref="StatementContext.AssigningSort"/>).
    /// </summary>
    internal AssignmentExpression?[]? AssignmentsAtEnd(BatchContext batch)
    {
        if (this.AssignedAtEnd is { } settled)
            return settled;
        if (this.SortDecidesAssignments is not { } sort || !sort.Sorts())
            return null;
        if (sort.SortsAheadOfFilter)
            batch.CurrentStatement.AssigningSort = sort;
        else
            batch.CurrentStatement.AssignsAtEnd = true;
        return sort.Assignments;
    }

    /// <summary>
    /// Whether one of <paramref name="windows"/> is sorted as
    /// <paramref name="sorting"/> asks, by its partitions and then its own
    /// order, either going on past the other, or numbers the rows in its order,
    /// so that its sort serves (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    private static bool SortsAsAWindow(FromSource[] sources, List<WindowExpression> windows, List<(Expression Term, bool Descending)> sorting)
    {
        if (sorting[0].Term is WindowExpression { PartitionBy: [], Kind: WindowKind.RowNumber or WindowKind.Rank or WindowKind.DenseRank or WindowKind.NTile })
            return true;
        foreach (var window in windows)
        {
            var partitions = window.PartitionBy.Length;
            var shared = Math.Min(partitions + window.OrderBy.Length, sorting.Count);
            var same = shared != 0;
            for (var i = 0; i < shared && same; i++)
            {
                // A partition's own rows may come either way.
                var own = i < partitions ? window.PartitionBy[i] : window.OrderBy[i - partitions].Expr;
                same = own is not null && (i < partitions || window.OrderBy[i - partitions].Descending == sorting[i].Descending)
                    && GroupingKey(sources, Peel(own)).Equals(GroupingKey(sources, sorting[i].Term));
            }
            if (same)
                return true;
        }
        return false;
    }

    // Whether the columns ordered by so far hold a key of the rows sorted, a
    // group being told apart by what its keys' terms come to.
    private static bool TellsRowsApart(FromSource[] sources, FromClause fromClause, bool grouped, HashSet<(int Source, int Column)> ordered, HashSet<ShapeKey> parts)
    {
        if (grouped)
        {
            return fromClause is { GroupingSets: [{ Length: > 0 } groupingSet], GroupingSetsWritten: false, GroupByAll: false }
                && Array.TrueForAll(groupingSet, expression => parts.Contains(GroupingKey(sources, expression)));
        }
        return ordered.Count != 0 && sources is [var source] && SourceKeys(source).Any(key => Array.TrueForAll(key, column => ordered.Contains((0, column))));
    }

    /// <summary>
    /// Whether rows are filtered just beneath the sort: by a <c>HAVING</c> on an
    /// aggregate, by the <c>WHERE</c> of an ungrouped query, or by its one
    /// source's body or that body's row limit (<see cref="FiltersRows"/>). A
    /// condition real drops while compiling filters nothing.
    /// </summary>
    private static bool FiltersBeneath(FromSource[] sources, FromClause fromClause, bool grouped)
    {
        if (grouped)
        {
            var aggregated = false;
            fromClause.Having?.Walk(ref aggregated, static (node, _, ref found) => !(found |= node is AggregateExpression));
            return aggregated;
        }
        foreach (var predicate in fromClause.Excluders)
        {
            if (predicate is BooleanExpression.IsNullExpression { TestsNotNull: Reference tested }
                && FindSourceColumnOfAnyKind(sources, tested.ReferencedName) is ( >= 0 and var source, >= 0 and var column) && !sources[source].Columns[column].Nullable)
            {
                continue;
            }
            var reads = false;
            predicate.Walk(ref reads, static (node, shape, ref found) => !(found |= node is Reference or VariableReference || shape.Locals.Exists(static local => local is Selection)));
            if (reads)
                return true;
        }
        return sources is [{ LateralPlan.FiltersRows: true }];
    }

    /// <summary>
    /// Whether <paramref name="assignments"/> come to more bytes than what they
    /// are made of, which real then carries through the sort instead: each part
    /// that reads no assigned variable, at the width of its own type (so
    /// <c>LEFT(b, 2)</c> is 3 and <c>REPLACE(s, 'x', 'y')</c> 4,002, whatever
    /// column it reads), a number in the type the arithmetic beside it converts
    /// it to, and nothing for what a sort by <paramref name="carried"/> carries
    /// anyway; <paramref name="widened"/> is what the sort's own terms take past
    /// those. An aggregate a grouped query hands on is one part
    /// <paramref name="asRead"/>, whatever is made of it. Drawn from what some
    /// 3,000 queries assigned (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    private static bool WidensRows(
        BatchContext batch, FromSource[] sources, List<AssignmentExpression> assignments, HashSet<ShapeKey> carried, int widened, Func<MultiPartName, SqlType> resolveColumnType, bool asRead = false)
    {
        var parts = new SortedParts(batch, sources, assignments, carried, resolveColumnType);
        foreach (var assignment in assignments)
        {
            if (asRead)
                parts.AddRead(assignment.Source);
            else
                parts.AddAssigned(assignment);
        }
        return parts.Assigned + widened > parts.Width;
    }

    /// <summary>The parts of a query's assignments a sort would carry for them, each once (<see cref="WidensRows"/>).</summary>
    private sealed class SortedParts
    {
        private readonly BatchContext batch;
        private readonly FromSource[] sources;
        private readonly Func<MultiPartName, SqlType> resolveColumnType;
        private readonly HashSet<string> assigned = new(BatchContext.VariableNameComparer);
        private readonly HashSet<ShapeKey> carried;
        private readonly HashSet<ShapeKey> asItStands = [];
        private readonly Dictionary<ShapeKey, int> converted = [];

        /// <summary>What the variables take, and what the parts do, save the <see cref="Texts"/>.</summary>
        public int Assigned, Width;

        /// <summary>The columns of variable length a filter reads, whose width real has from its statistics.</summary>
        public readonly List<Reference> Texts = [];

        public SortedParts(
            BatchContext batch, FromSource[] sources, List<AssignmentExpression> assignments, HashSet<ShapeKey> carried, Func<MultiPartName, SqlType> resolveColumnType)
        {
            (this.batch, this.sources, this.resolveColumnType) = (batch, sources, resolveColumnType);
            this.carried = [.. carried];
            foreach (var assignment in assignments)
            {
                _ = this.assigned.Add(assignment.VariableName);
                this.Assigned += SortedWidth(assignment.DeclaredType, assignment.DeclaredMaxLength);
            }
        }

        /// <summary>Adds what <paramref name="assignment"/> is made of. A value that reads no assigned variable is a part whole, converted to the variable's type.</summary>
        public void AddAssigned(AssignmentExpression assignment) =>
            this.Add(assignment.Source, this.ReadsAssigned(assignment.Source) ? null : SortedWidth(assignment.DeclaredType, assignment.DeclaredMaxLength));

        private bool ReadsAssigned(ExpressionNode node)
        {
            var state = (Assigned: this.assigned, Reads: false);
            node.Walk(ref state, static (node, _, ref state) => !(state.Reads |= node is VariableReference variable && state.Assigned.Contains(variable.VariableName)));
            return state.Reads;
        }

        /// <summary>Adds the columns, aggregates and window functions <paramref name="value"/> reads.</summary>
        public void AddRead(ExpressionNode value)
        {
            var read = new List<Expression>();
            value.Walk(ref read, static (node, _, ref read) =>
            {
                if (node is not (Reference or AggregateExpression or WindowExpression))
                    return true;
                read.Add((Expression)node);
                return false;
            });
            foreach (var part in read)
                this.Add(part, convertedTo: null);
        }

        /// <summary>Adds the columns that <paramref name="filters"/>, and those of the source's own body, read.</summary>
        public void AddFilters(List<BooleanExpression> filters)
        {
            foreach (var filter in ConjunctsOf(filters))
            {
                // A LIKE and two columns compared read no average length.
                if (filter.TryGetLikeOperands(out _, out _, out _, out _)
                    || ((filter.TryGetEqualityOperands(out var left, out var right) || filter.TryGetRangeOperands(out left, out _, out right)) && left.ReadsAnyColumn() && right.ReadsAnyColumn()))
                {
                    continue;
                }
                var self = this;
                filter.Walk(ref self, static (node, _, ref parts) =>
                {
                    if (node is Reference column && column.GetSqlType(parts.batch, parts.resolveColumnType) is { IsFixedLength: false } type && !SqlType.IsMaxLength(type)
                        && parts.carried.Add(GroupingKey(parts.sources, column)))
                    {
                        parts.Texts.Add(column);
                    }
                    return true;
                });
            }
            foreach (var filter in filters)
                this.AddRead(filter);
            if (this.sources is [{ LateralPlan: { } plan } source] && (plan.SeekShape ?? source.BodySeekShape) is { Sources: [var beneath] } body)
            {
                foreach (var filter in body.Filters)
                    this.AddReadBeneath(filter, beneath, body.Projections);
            }
        }

        // Adds the columns of `beneath` that a body's `filter` reads, one it
        // hands on as the column its reader knows.
        private void AddReadBeneath(BooleanExpression filter, FromSource beneath, Expression?[] projections)
        {
            var read = new HashSet<int>();
            var state = (Beneath: beneath, Read: read);
            filter.Walk(ref state, static (node, shape, ref state) =>
            {
                if (node is Reference reference && FindSourceColumnOfAnyKind([state.Beneath], reference.ReferencedName) is (0, >= 0 and var column))
                    _ = state.Read.Add(column);
                return true;
            });
            foreach (var column in read)
            {
                var handedOn = Array.FindIndex(projections, projection => projection is not null && Peel(projection) is Reference reference
                    && FindSourceColumnOfAnyKind([beneath], reference.ReferencedName) is (0, var projected) && projected == column);
                if (handedOn >= 0 && handedOn < this.sources[0].ColumnNames.Length)
                    this.Add(new Reference(this.sources[0].ColumnNames[handedOn]), convertedTo: null);
                else
                    this.Width += SortedWidth(beneath.Columns[column].Type, beneath.Columns[column].MaxLength);
            }
        }

        private void Add(ExpressionNode node, int? convertedTo)
        {
            if (node is Expression expression)
                node = Peel(expression);
            if (!Varies(node))
                return;
            if (!this.ReadsAssigned(node) && node is Expression part)
            {
                var own = SortedWidth(part.GetSqlType(this.batch, this.resolveColumnType),
                    part is Reference reference && FindSourceColumnOfAnyKind(this.sources, reference.ReferencedName) is ( >= 0 and var source, >= 0 and var column)
                        ? this.sources[source].Columns[column].MaxLength : null);
                // One the sort carries is carried as it stands, not converted,
                // and one of ours that is used so elsewhere isn't converted.
                var key = GroupingKey(this.sources, part);
                if (convertedTo is { } converted && converted != own)
                {
                    if (!this.asItStands.Contains(key) && this.converted.TryAdd(key, converted))
                        this.Width += converted;
                }
                else if (this.carried.Add(key))
                {
                    _ = this.asItStands.Add(key);
                    this.Width += own - (this.converted.Remove(key, out var before) ? before : 0);
                }
                return;
            }
            var shape = new NodeShape();
            node.Describe(shape);
            var types = node is TwoSidedExpression or StringConcat
                ? shape.ChildNodes.ConvertAll(child => ((Expression)child!).GetSqlType(this.batch, this.resolveColumnType))
                : null;
            for (var i = 0; i < shape.ChildNodes.Count; i++)
            {
                if (shape.ChildNodes[i] is { } child)
                {
                    this.Add(child, node switch
                    {
                        TwoSidedExpression => ConvertedWidth(types![i], types[1 - i]),
                        // CONCAT to MAX makes each argument one.
                        StringConcat when types!.Exists(SqlType.IsMaxLength) => MaxWidth,
                        StringConcat when types.Find(SqlType.IsNationalStringCategory) is { } national => ConvertedWidth(types[i], national),
                        DateAdd when i == 0 => 8,
                        _ => null,
                    });
                }
            }
        }

        // What arithmetic makes of a number beside one of another type, null
        // where it takes it as it is.
        private static int? ConvertedWidth(SqlType type, SqlType other) => (type.Category, other.Category) switch
        {
            (SqlTypeCategory.Integer, SqlTypeCategory.Integer) or (SqlTypeCategory.Approximate, SqlTypeCategory.Approximate) when other.FixedLength > type.FixedLength => other.FixedLength,
            (SqlTypeCategory.String, SqlTypeCategory.String) when SqlType.IsNationalStringCategory(other) && !SqlType.IsNationalStringCategory(type) && !SqlType.IsMaxLength(type) =>
                2 + Math.Min(Cast.DeclaredLength(type) ?? 8000, 4000),
            (SqlTypeCategory.Integer, SqlTypeCategory.Decimal) => type.FixedLength > 2 ? 9 : 5,
            (SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money, SqlTypeCategory.Approximate) => other.FixedLength,
            (SqlTypeCategory.Integer, SqlTypeCategory.Money) => other.FixedLength,
            (SqlTypeCategory.Money, SqlTypeCategory.Decimal) => 9,
            _ => null,
        };
    }

    // What real reckons a MAX value to take in a row it sorts.
    private const int MaxWidth = 4037;

    /// <summary>What a value of <paramref name="type"/> is reckoned to take in a row real sorts: one of variable length two bytes and half of what it may hold.</summary>
    private static int SortedWidth(SqlType type, int? maxLength)
    {
        if (type.IsFixedLength)
            return type.FixedLength;
        if (SqlType.IsMaxLength(type) || maxLength == SqlType.MaxLengthSentinel)
            return MaxWidth;
        var characters = Cast.DeclaredLength(type) ?? maxLength ?? 8000;
        return 2 + (Math.Min(SqlType.IsNationalStringCategory(type) ? characters * 2 : characters, 8000) / 2);
    }

    /// <summary>Whether <paramref name="expressions"/> assign row by row in the order <paramref name="orderBy"/> puts the rows, so they are to run once the rows are sorted.</summary>
    private static bool AssignsInOrder(List<Expression> expressions, List<OrderBySpec> orderBy) =>
        orderBy.Count > 0 && expressions.Exists(static expression => expression is AssignmentExpression { OnlyComputes: false });

    /// <summary><see cref="OutputForms"/> of a nested query projecting <paramref name="expressions"/> from <paramref name="sources"/>.</summary>
    private static SortForm[]? OutputFormsOf(
        BatchContext batch, FromSource[] sources, FromClause fromClause, bool aggregates, List<Expression> expressions, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (sources is not [{ BackingCatalogView: null }])
            return null;
        var terms = new SortTerms(batch, sources, aggregates || fromClause.GroupingSets.Count > 0, fromClause, resolveColumnType);
        SortForm[]? forms = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (terms.FormOf(expressions[i]) is var form and not SortForm.Column)
                (forms ??= new SortForm[expressions.Count])[i] = form;
        }
        return forms;
    }

    /// <summary><see cref="SortedOutputs"/> of a nested query.</summary>
    private static (int Column, bool Descending)[]? SortedOutputsOf(FromSource[] sources, List<OrderBySpec> orderBy, List<Expression> expressions)
    {
        if (orderBy.Count == 0)
            return null;
        var sorted = new (int Column, bool Descending)[orderBy.Count];
        for (var i = 0; i < sorted.Length; i++)
        {
            var column = orderBy[i].IsOrdinal ? orderBy[i].Ordinal - 1
                : expressions.FindIndex(expression => GroupingKey(sources, Peel(expression)).Equals(GroupingKey(sources, Peel(orderBy[i].Expr!))));
            if (column < 0)
                return null;
            sorted[i] = (column, orderBy[i].Descending);
        }
        return sorted;
    }

    // The assignments made once every row is in, which is all of them or none:
    // where a row limit has some computed ahead of the sort, those take what
    // they came to as their row is assigned.
    private static AssignmentExpression?[]? AtEnd(List<AssignmentExpression> assignments, Predicate<AssignmentExpression> computedAhead)
    {
        if (!assignments.TrueForAll(computedAhead))
        {
            foreach (var assignment in assignments)
                assignment.ComputedAhead = computedAhead(assignment);
            return null;
        }
        assignments.ForEach(static assignment => assignment.OnlyComputes = true);
        return [.. assignments];
    }

    private static bool ReadsAggregate(Expression expression)
    {
        var found = false;
        expression.Walk(ref found, static (node, _, ref found) => !(found |= node is AggregateExpression));
        return found;
    }

    /// <summary>Whether <paramref name="term"/> may differ from row to row.</summary>
    private static bool Varies(ExpressionNode term)
    {
        var varies = false;
        term.Walk(ref varies, static (node, shape, ref varies) =>
            !(varies |= node is Reference or AggregateExpression or WindowExpression or NewId or NewSequentialId or CryptGenRandom or NextValueFor
                || shape.Locals.Exists(static local => local is Selection { BranchFromSources: not [] })));
        return varies;
    }

    private static bool ReadsRows(Expression expression)
    {
        var found = false;
        expression.Walk(ref found, static (_, shape, ref found) => !(found |= shape.Locals.Exists(static local => local is Selection { BranchFromSources: not [] })));
        return found;
    }

    /// <summary>What a term, or a nested query's column, is to the sort it orders.</summary>
    internal enum SortForm : byte
    {
        /// <summary>A column, an aggregate, a window function, a subquery, a group's key or the same for every row.</summary>
        Column,

        /// <summary>One step from a column that keeps its values apart and in order, which real sorts by in its place.</summary>
        Increasing,

        /// <summary>Anything else, which real computes for each row ahead of the sort.</summary>
        Computed,
    }

    /// <summary>
    /// Tells the terms of a query real sorts by as they stand from those it
    /// computes first. One step it looks through: a constant added, or a
    /// positive one multiplied by, that leaves the column its type, money not
    /// multiplied (<c>x + 1</c> of an <c>int</c>, not of a <c>smallint</c>), or a
    /// cast that holds every value (<see cref="SqlType.HoldsEveryValueOf"/>); a
    /// second step makes the term a computed one. Probed 2026-12-31 against
    /// SQL Server 2025, some 200 terms.
    /// </summary>
    private sealed class SortTerms(
        BatchContext batch, FromSource[] sources, bool grouped, FromClause fromClause, Func<MultiPartName, SqlType> resolveColumnType)
    {
        private readonly BatchContext batch = batch;
        private readonly FromSource[] sources = sources;
        private readonly bool grouped = grouped;
        private readonly FromClause fromClause = fromClause;
        private readonly Func<MultiPartName, SqlType> resolveColumnType = resolveColumnType;
        private HashSet<ShapeKey>? groupKeys;

        public SortForm FormOf(Expression term)
        {
            term = this.Bare(term);
            return this.ColumnForm(term)
                ?? (!ReferenceEquals(this.PartOf(term), term) ? SortForm.Increasing : Varies(term) ? SortForm.Computed : SortForm.Column);
        }

        /// <summary>The column <paramref name="term"/> is one step from, or else the term itself.</summary>
        public Expression PartOf(Expression term)
        {
            term = this.Bare(term);
            if (this.ColumnForm(term) is not null)
                return term;
            var operand = term switch
            {
                Cast cast => cast.Source,
                ConvertExpression { Style: null } convert => convert.Source,
                TwoSidedExpression arithmetic => arithmetic.IncreasesWith(),
                _ => null,
            };
            if (operand is null || this.ColumnForm(operand = this.Bare(operand)) != SortForm.Column)
                return term;
            var (from, to) = (operand.GetSqlType(this.batch, this.resolveColumnType), term.GetSqlType(this.batch, this.resolveColumnType));
            var keeps = term switch
            {
                Multiply when to.Category == SqlTypeCategory.Money => false,
                TwoSidedExpression => from == to || (from.Category == SqlTypeCategory.Decimal && to.Category == SqlTypeCategory.Decimal),
                _ => SqlType.HoldsEveryValueOf(to, from) && this.FitsLength(operand, from, term, to),
            };
            return keeps ? operand : term;
        }

        /// <summary>Whether <paramref name="term"/> is what the rows are grouped by.</summary>
        public bool IsGroupKey(Expression term)
        {
            if (!this.grouped)
                return false;
            if (term is Reference)
                return true;
            if (this.groupKeys is null)
            {
                this.groupKeys = [];
                foreach (var groupingSet in this.fromClause.GroupingSets)
                {
                    foreach (var expression in groupingSet)
                        _ = this.groupKeys.Add(GroupingKey(this.sources, expression));
                }
            }
            return this.groupKeys.Count != 0 && this.groupKeys.Contains(GroupingKey(this.sources, term));
        }

        private SortForm? ColumnForm(Expression term) => term switch
        {
            _ when this.IsGroupKey(term) => SortForm.Column,
            // A column a view's or derived table's body computes is computed
            // here, the two being one query to real.
            Reference reference => this.sources is [{ LateralPlan.OutputForms: { } forms }]
                && FindSourceColumnOfAnyKind(this.sources, reference.ReferencedName) is (0, >= 0 and var column) && column < forms.Length ? forms[column] : SortForm.Column,
            AggregateExpression or WindowExpression or ScalarSubqueryExpression => SortForm.Column,
            _ => null,
        };

        // Without what real drops as it compiles: a name, parentheses, and the
        // ISNULL of a column that holds no NULL, or of a group's key where the
        // groups have none.
        private Expression Bare(Expression term)
        {
            while (true)
            {
                term = Peel(term);
                if (term is not IsNullExpression { Check: var check } || Peel(check) is not Reference reference || this.sources is not [var source]
                    || FindSourceColumnOfAnyKind(this.sources, reference.ReferencedName) is not (0, >= 0 and var column) || (source.Columns[column].Nullable && !this.GroupsWithoutNull(column)))
                {
                    return term;
                }
                term = check;
            }
        }

        private bool GroupsWithoutNull(int column)
        {
            return this.grouped && (this.fromClause.Excluders.Exists(Rejects) || (this.fromClause.Having is { } having && Rejects(having)));

            bool Rejects(BooleanExpression filter) => filter.RejectsNull(
                (operand, _) => operand is Reference read && FindSourceColumnOfAnyKind(this.sources, read.ReferencedName) == (0, column), negate: false);
        }

        // Whether text or bytes are converted to a type as long as their own.
        private bool FitsLength(Expression operand, SqlType from, Expression term, SqlType to)
        {
            if (from.IsFixedLength && to.IsFixedLength && Cast.DeclaredLength(from) is null)
                return true;
            var target = (term as Cast)?.TargetMaxLength ?? (term as ConvertExpression)?.TargetMaxLength ?? Cast.DeclaredLength(to);
            if (SqlType.IsMaxLength(to) || target == SqlType.MaxLengthSentinel)
                return true;
            var length = Cast.DeclaredLength(from) ?? (operand is Reference reference
                && FindSourceColumnOfAnyKind(this.sources, reference.ReferencedName) is ( >= 0 and var source, >= 0 and var column) ? this.sources[source].Columns[column].MaxLength : null);
            return (length, target) switch
            {
                (null, null) => from.Category != SqlTypeCategory.String && from.PairClass != TypePairClass.Binary,
                ( > 0 and var own, { } given) => own <= given,
                _ => false,
            };
        }
    }
}
