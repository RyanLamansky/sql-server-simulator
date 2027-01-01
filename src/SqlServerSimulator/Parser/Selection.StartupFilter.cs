using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// What of a query's or a write's WHERE reads no row of its sources: a
    /// comparison of variables or an enclosing query's columns, a call over
    /// them, an uncorrelated subquery. Real tests it once as the plan starts,
    /// its startup filter, and where it isn't true reads no table, so
    /// <c>WHERE @mode = 1 AND …</c> neither costs what the rest would nor waits
    /// for a row another session is writing (probed 2026-12-29 against SQL
    /// Server 2025, <c>tools/concurrency</c>, <c>startup-filters</c>).
    /// </summary>
    /// <remarks>
    /// Settled once per plan, which executions share, and tested by each, in the
    /// order written, a subquery after the rest. A query's rows aren't asked
    /// again what variables and calls have answered, so that <c>SELECT @m = @m +
    /// 1 FROM t WHERE @m &lt; 5</c> counts them all, as on real. One of
    /// variables and calls alone raises what it raises, if none ahead of it has
    /// settled the matter, though there may be no row: <c>1 / @z = 1 AND @z =
    /// 1</c>, and not the other way round (probed as above).
    /// </remarks>
    private sealed class StartupFilter
    {
        private readonly FromSource[] sources;
        private readonly bool never;
        private readonly BooleanExpression[] tests;

        /// <summary>Per test, whether it reads variables and calls alone.</summary>
        private readonly bool[] raises;

        /// <summary>What the WHERE has left to ask of the rows once each such test holds.</summary>
        private readonly List<BooleanExpression> rest;

        /// <summary>Per test, whether an execution found that a subquery in it reads a row after all.</summary>
        private readonly bool[] readsRow;

        private StartupFilter(FromSource[] sources, bool never, BooleanExpression[] tests, bool[] raises, List<BooleanExpression> rest)
        {
            this.sources = sources;
            this.never = never;
            this.tests = tests;
            this.raises = raises;
            this.rest = rest;
            this.readsRow = new bool[tests.Length];
        }

        /// <summary>The filter <paramref name="excluders"/> make of what they ask of <paramref name="sources"/>, or null when each reads their rows.</summary>
        public static StartupFilter? Of(FromSource[] sources, List<BooleanExpression> excluders)
        {
            if (sources.Length == 0 || excluders.Count == 0)
                return null;
            if (excluders.Exists(static excluder => excluder.IsNeverTrue))
                return new(sources, never: true, [], [], excluders);
            List<(BooleanExpression Test, bool Raises)>? plain = null, asking = null;
            var conjuncts = new List<BooleanExpression>();
            foreach (var excluder in excluders)
                excluder.CollectConjuncts(conjuncts);
            // A row found by the whole of a unique key is read, and locked,
            // ahead of a subquery beside it, as no other is (probed as above).
            var pinned = sources is [{ BackingTable: { } table, LateralPlan: null } only] && PinsUniqueKey(table, only, excluders, out _);
            foreach (var conjunct in conjuncts)
            {
                var state = (Sources: sources, Qualifies: true, Asks: false, ReadsOuter: false);
                conjunct.Walk(ref state, static (node, shape, ref state) =>
                {
                    if (node is Reference reference)
                    {
                        state.ReadsOuter = true;
                        state.Qualifies &= ResolvesLocally(state.Sources, reference.ReferencedName) == false;
                    }
                    else if (shape.Locals.Find(static local => local is Selection) is Selection inner)
                    {
                        state.Asks = true;
                        state.Qualifies &= !Correlates(inner, state.Sources);
                    }
                    else
                    {
                        state.Qualifies &= node is UserFunctionCall || Repeats(node, shape);
                    }
                    return state.Qualifies;
                });
                if (!state.Qualifies || (state.Asks && pinned))
                    continue;
                if (state.Asks)
                    (asking ??= []).Add((conjunct, false));
                else
                    (plain ??= []).Add((conjunct, !state.ReadsOuter));
            }
            if (plain is null && asking is null)
                return null;
            List<(BooleanExpression Test, bool Raises)> tests = [.. plain ?? [], .. asking ?? []];
            _ = conjuncts.RemoveAll(conjunct => tests.Exists(test => test.Raises && ReferenceEquals(test.Test, conjunct)));
            return new(sources, never: false, [.. tests.Select(static test => test.Test)], [.. tests.Select(static test => test.Raises)], conjuncts);
        }

        // Whether a subquery names a column of the sources. One a shape hides,
        // under an aggregate or a set operation, the first execution finds.
        private static bool Correlates(Selection inner, FromSource[] sources)
        {
            var correlates = inner.SemiJoin is not null;
            if (!correlates)
                VisitCorrelatedReferences(inner, static _ => false, static _ => false, (_, name) => correlates |= ResolvesLocally(sources, name) != false);
            return correlates;
        }

        /// <summary>Whether <paramref name="conjunct"/> is one the filter tests and raises for, whose constants aren't evaluated apart from it.</summary>
        public bool Raises(BooleanExpression conjunct) => Array.IndexOf(this.tests, conjunct) is >= 0 and var at && this.raises[at];

        /// <summary>Whether the sources are to be read: every predicate that reads none of their rows is true, or an enclosing row's or a subquery's raises, which is left to the row that meets it.</summary>
        public bool Passes(BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
        {
            if (this.never)
                return false;
            for (var i = 0; i < this.tests.Length; i++)
            {
                if (this.readsRow[i])
                    continue;
                var met = false;
                try
                {
                    var answer = this.tests[i].Run(new RuntimeContext(
                        name =>
                        {
                            if (outerResolver is not null && ResolvesLocally(this.sources, name) == false)
                                return outerResolver(name);
                            met = true;
                            throw SimulatedSqlException.InvalidColumnName(name);
                        },
                        batch));
                    if (answer != true)
                        return false;
                }
                catch (SimulatedSqlException) when (this.raises[i])
                {
                    // Its constant raises as any the plan evaluates as it
                    // starts, in the state of one.
                    var constants = new List<Expression>();
                    ConstantFolding.CollectStartupConstants(this.tests[i], batch.Parser, constants);
                    RunStartupConstants(constants, batch);
                    throw;
                }
                catch (Exception error) when (error is NotSupportedException or SimulatedSqlException { MayBeAskedAgain: true })
                {
                    this.readsRow[i] |= met;
                }
            }
            return true;
        }

        /// <summary>
        /// Begins an execution of a query over <paramref name="read"/> under
        /// <paramref name="excluders"/>: the sources, each without a row where
        /// the filter leaves them unread, and what of the WHERE their rows are
        /// asked, its variables' values in it where the statement is recompiled
        /// (<see cref="EmbedVariables"/>).
        /// </summary>
        public static (FromSource[] Sources, List<BooleanExpression> Excluders) Begin(
            StartupFilter? filter, FromSource[] read, List<BooleanExpression> excluders, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
        {
            if (filter?.Passes(batch, outerResolver) == false)
                return (Array.ConvertAll(read, static source => source.Emptied()), excluders);
            var asked = EmbedVariables(filter?.rest ?? excluders, batch);
            return batch.CurrentStatement.Recompiles && asked.Exists(static excluder => excluder.IsNeverTrue)
                ? (Array.ConvertAll(read, static source => source.Emptied()), asked)
                : (read, asked);
        }
    }

    /// <summary>What a cursor that reads its tables' rows as it is fetched evaluates as it opens; null for nothing.</summary>
    private (StartupFilter? Filter, List<Expression> Where, List<Expression> Projection)? cursorStartup;

    /// <summary>
    /// Evaluates what of the query reads no row, as the plan of a dynamic or
    /// fast-forward cursor does as it starts, for the error one raises: a WHERE
    /// of constants alone, then the select list's, a fast-forward one's
    /// comparands between the two. An API cursor's starts at its open and a
    /// T-SQL one's at its first <c>FETCH</c>; a keyset cursor leaves its select
    /// list to the rows it fetches (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    internal void StartCursor(BatchContext batch, bool fastForward)
    {
        if (this.cursorStartup is not var (filter, where, projection) || filter?.Passes(batch, outerResolver: null) == false)
            return;
        if (fastForward)
            RunStartupConstants(where, batch);
        RunStartupConstants(projection, batch);
    }

    /// <summary>
    /// The predicates of a write's <paramref name="where"/> whose constants its
    /// plan evaluates as it starts: those that aren't its startup filter's,
    /// which it evaluates one after the other.
    /// </summary>
    internal static List<BooleanExpression> BesidesStartupTests(FromSource[] sources, BooleanExpression where)
    {
        List<BooleanExpression> conjuncts = [];
        where.CollectConjuncts(conjuncts);
        if (StartupFilter.Of(sources, conjuncts) is { } filter)
            _ = conjuncts.RemoveAll(filter.Raises);
        return conjuncts;
    }

    /// <summary><see cref="BesidesStartupTests(FromSource[], BooleanExpression)"/> for a write of <paramref name="table"/> alone.</summary>
    internal static List<BooleanExpression> BesidesStartupTests(HeapTable table, BooleanExpression where) => BesidesStartupTests([BuildBaseTableSeekSource(table)], where);

    /// <summary>Whether a write of <paramref name="table"/> alone is to read none of its rows, its <paramref name="where"/> asking something of none that isn't so (<see cref="StartupFilter"/>).</summary>
    private static bool ReadsNoTarget(HeapTable table, BooleanExpression where, BatchContext batch) =>
        StartupFilter.Of([BuildBaseTableSeekSource(table)], [where])?.Passes(batch, outerResolver: null) == false
        || (batch.CurrentStatement.Recompiles && EmbedVariables([where], batch).Exists(static predicate => predicate.IsNeverTrue));
}
