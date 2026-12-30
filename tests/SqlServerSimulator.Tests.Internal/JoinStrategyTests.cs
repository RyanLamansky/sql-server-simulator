using SqlServerSimulator.Parser;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Perf-regression guard for the join executor's strategy choice
/// (<c>Selection.Execution.Joins.cs</c>): an equi-join <c>a.col = b.col</c> must
/// take the O(L+R) hash path, while a non-equi / CROSS predicate must fall back
/// to the nested loop. The correctness suite passes under either strategy, so a
/// silent revert to the O(L×R) loop would otherwise go unnoticed until a real
/// workload hung. Reads the opt-in <see cref="JoinDiagnostics"/> trace (recorded
/// at the single dispatch point) rather than timing, so the guard is exact and
/// non-flaky.
/// </summary>
[TestClass]
public sealed class JoinStrategyTests
{
    private const string DefaultSetup = """
        create table a (id int, name varchar(20));
        create table b (id int, a_id int);
        insert a values (1, 'one'), (2, 'two');
        insert b values (10, 1), (11, 2)
        """;

    private static List<string> CaptureStrategies(string joinQuery) => CaptureStrategies(DefaultSetup, joinQuery);

    private static List<string> CaptureStrategies(string setup, string joinQuery) =>
        CaptureStrategies([setup], joinQuery);

    // Batch-list form: CREATE VIEW has to be the first statement of its own
    // batch (Msg 111), so a setup that ends in one can't be a single command.
    private static List<string> CaptureStrategies(string[] setupBatches, string joinQuery)
    {
        var sim = new Simulation();
        var connection = sim.CreateDbConnection();
        connection.Open();
        foreach (var setup in setupBatches)
        {
            using var setupCmd = connection.CreateCommand();
            setupCmd.CommandText = setup;
            _ = setupCmd.ExecuteNonQuery();
        }

        JoinDiagnostics.Sink = [];
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = joinQuery;
            using var reader = command.ExecuteReader();
            while (reader.Read()) { }
            return JoinDiagnostics.Sink;
        }
        finally
        {
            JoinDiagnostics.Sink = null;
        }
    }

    // Parent p (PK id) + child c with a nonclustered index on the join key (pid);
    // 200 parents so an unfiltered outer exceeds the per-outer-seek row cap.
    private const string IndexedSetup = """
        create table p (id int not null primary key, label varchar(20));
        create table c (cid int not null primary key, pid int, amt int);
        create index ix_c_pid on c (pid);
        declare @i int = 1;
        while @i <= 200 begin insert p values (@i, 'p'); insert c values (@i, @i, @i * 10); set @i += 1; end
        """;

    [TestMethod]
    public void EquiJoin_TakesHashPath()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id from a join b on a.id = b.a_id"));

    [TestMethod]
    public void EquiJoinWithExtraPredicate_HashesKeyKeepsRestAsResidual()
        => Contains("Inner:HashMatch(keys=1,residual=1)",
            CaptureStrategies("select a.id from a join b on a.id = b.a_id and b.id > 10"));

    [TestMethod]
    public void LeftJoin_TakesHashPath()
        => Contains("Left:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id from a left join b on a.id = b.a_id"));

    // A key computed over the left sources' columns, equated with a column of
    // the joined table, hashes as a bare pair does.
    [TestMethod]
    [DataRow("a.id + 9 = b.id")]
    [DataRow("b.id = a.id + 9")]
    [DataRow("b.a_id = abs(a.id)")]
    [DataRow("b.a_id = len(concat(a.id, '-', a.id))")]
    [DataRow("b.id = case when a.id > 1 then a.id else 9 end")]
    public void ComputedKeyOverTheLeftSources_TakesHashPath(string on)
        => Contains("Inner:HashMatch(keys=1,residual=0)", CaptureStrategies($"select a.id from a join b on {on}"));

    // One computed over the joined table's own columns hashes too, the whole
    // ON judging what it finds.
    [TestMethod]
    [DataRow("a.id = b.id - 9")]
    [DataRow("a.id + 1 = abs(b.a_id) and a.id < b.id")]
    [DataRow("left(cast(a.id as varchar(9)), 1) = left(cast(b.id as varchar(9)), 1)")]
    public void KeyComputedOverTheJoinedRow_TakesHashPath(string on)
    {
        Contains("Inner:HashMatch(computed)", CaptureStrategies($"select a.id from a join b on {on}"));
        Contains("Left:HashMatch(computed)", CaptureStrategies($"select a.id from a left join b on {on}"));
        Contains("Inner:HashMatch(computed)", CaptureStrategies($"select a.id from a, b where {on}"));
    }

    // A key through a node the computed key doesn't take stays a residual of
    // the nested loop, as one over both sides does.
    [TestMethod]
    [DataRow("a.id + b.id = 9")]
    [DataRow("b.id = a.id + rand()")]
    [DataRow("b.id = a.id + abs(checksum(newid())) % 2")]
    public void KeyTheHashCantTake_StaysNestedLoops(string on)
        => Contains("Inner:NestedLoops", CaptureStrategies($"select a.id from a join b on {on}"));

    // An OR of equalities hashes each disjunct's keys; one disjunct with no
    // key leaves the whole predicate to the nested loop.
    [TestMethod]
    [DataRow("b.a_id = a.id or b.id = a.id + 1", "Inner:HashMatch(disjuncts=2)")]
    [DataRow("(b.a_id = a.id or b.id = a.id) and b.id > 0", "Inner:HashMatch(disjuncts=2)")]
    [DataRow("b.a_id = a.id or b.id > a.id", "Inner:NestedLoops")]
    public void DisjunctionOfEqualities_HashesEachDisjunct(string on, string strategy)
        => Contains(strategy, CaptureStrategies($"select a.id from a join b on {on}"));

    /// <summary>
    /// A row whose key can't be computed raises where the ON reaches it, and
    /// not where another of its conjuncts, or a side without rows, spares it.
    /// </summary>
    [TestMethod]
    [DataRow("from (values (1), (2)) a (k) join (values ('1'), ('x')) b (s) on b.s <> 'x' and cast(b.s as int) = a.k", 1)]
    [DataRow("from (values (1), (2)) a (k) join (values ('1'), ('x')) b (s) on cast(b.s as int) = a.k", null)]
    [DataRow("from (select 1 k where 1 = 0) a join (values ('1'), ('x')) b (s) on cast(b.s as int) = a.k", 0)]
    [DataRow("from (values ('1'), ('x')) a (s) join (values (1), (2)) b (k) on a.s <> 'x' and b.k * 1 = cast(a.s as int)", 1)]
    [DataRow("from (values ('1'), ('x')) a (s) left join (values (1), (2)) b (k) on b.k * 1 = cast(a.s as int)", null)]
    public void KeyThatRaises_RaisesAsTheNestedLoopDoes(string from, int? rows)
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"select count(*) {from}";
        if (rows is null)
            AreEqual(245, Throws<SimulatedSqlException>(command.ExecuteScalar).Number);
        else
            AreEqual(rows, command.ExecuteScalar());
    }

    private const string Spans = """
        create table o (id int not null primary key, d datetime2(0) not null, n int not null);
        create index ix_o_d on o (d);
        insert o select value, dateadd(hour, value, '2020-01-01'), value from generate_series(1, 5000);
        create table s (i int not null, d date not null);
        insert s select value, dateadd(day, value, '2020-01-01') from generate_series(1, 20)
        """;

    /// <summary>A range the row before bounds is sought for each, whether an ON or a WHERE says it.</summary>
    [TestMethod]
    [DataRow("from s join o on o.d >= s.d and o.d < dateadd(day, 1, s.d)", "Inner", 480)]
    [DataRow("from s left join o on o.d >= s.d and o.d < dateadd(day, 1, s.d)", "Left", 480)]
    [DataRow("from s, o where o.d >= s.d and o.d < dateadd(day, 1, s.d)", "Inner", 480)]
    [DataRow("from s join o on o.id between s.i and s.i + 2", "Inner", 60)]
    public void RangeBoundedByTheRowBefore_IsSought(string from, string kind, int rows)
    {
        var strategies = CaptureStrategies(Spans, $"select o.id {from}");
        Contains($"{kind}:NestedLoopRangeSeek", strategies, string.Join(' ', strategies));
        AreEqual(rows, Count(Spans, from));
    }

    /// <summary>The rows come out the same once the ranges have grown too wide to go on seeking.</summary>
    [TestMethod]
    public void RangesOfMostOfTheTable_AreScannedInTheEnd() =>
        AreEqual((20 * 5000) - 210, Count(Spans, "from s join o on o.id > s.i"));

    /// <summary>A range over a column no index leads with, or a table of few rows, is left to the nested loop.</summary>
    [TestMethod]
    [DataRow("from s join o on o.n between s.i and s.i + 2")]
    [DataRow("from o join s on s.i > o.id")]
    public void RangeWithNothingToSeek_StaysNestedLoops(string from) => Contains("Inner:NestedLoops", CaptureStrategies(Spans, $"select o.id {from}"));

    private static int Count(string setup, string from)
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"{setup}; select count(o.id) {from}";
        return (int)command.ExecuteScalar()!;
    }

    [TestMethod]
    public void NonEquiJoin_FallsBackToNestedLoops()
        => Contains("Inner:NestedLoops",
            CaptureStrategies("select a.id from a join b on a.id <> b.a_id"));

    [TestMethod]
    public void CrossJoin_UsesNestedLoops()
        => Contains("Cross:NestedLoops",
            CaptureStrategies("select a.id from a cross join b"));

    /// <summary>
    /// ANSI-89 comma join with an equi-predicate in WHERE: the parser rewrites
    /// `FROM a, b WHERE a.id = b.a_id` into `a INNER JOIN b ON a.id = b.a_id`,
    /// so it hashes instead of nested-looping the cross product.
    /// </summary>
    [TestMethod]
    public void CommaJoin_WithEquiPredicate_TakesHashPath()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id from a, b where a.id = b.a_id"));

    /// <summary>
    /// A derived table or CTE a comma list or CROSS JOIN names second has no
    /// rows to hash until it has run, and joins by the WHERE's equality then.
    /// </summary>
    [TestMethod]
    [DataRow("select a.id from a, (select a_id, count(*) n from b group by a_id) d where d.a_id = a.id")]
    [DataRow("select count(*) from a cross join (select distinct a_id from b) d where a.id = d.a_id")]
    [DataRow("with d as (select a_id, max(id) m from b group by a_id) select a.id, row_number() over (order by d.m) from a, d where d.a_id = a.id")]
    [DataRow("select x.id from (select a.id, d.n from a, (select a_id, count(*) n from b group by a_id) d where d.a_id = a.id) x where x.n > 0")]
    public void CommaJoinedDerivedTable_TakesHashPath(string query)
    {
        var strategies = CaptureStrategies(query);
        Contains("Inner:HashMatch(keys=1,residual=0)", strategies, string.Join(' ', strategies));
        DoesNotContain("Cross:NestedLoops", strategies);
    }

    /// <summary>
    /// Each level of a recursion drives the join to the next from its own few
    /// rows, wherever the FROM names them.
    /// </summary>
    [TestMethod]
    [DataRow("from o join c on o.id = c.pid")]
    [DataRow("from c join o on o.id = c.pid")]
    [DataRow("from o, c where o.id = c.pid")]
    [DataRow("from o join c on o.id = c.pid where o.id > 0")]
    public void RecursiveMember_DrivesFromItsLevel(string from)
    {
        var strategies = CaptureStrategies(
            "create table o (id int not null primary key, pid int null); insert o select value, nullif(value / 10, 0) from generate_series(1, 9000)",
            $"with c as (select id, pid from o where id = 8765 union all select o.id, o.pid {from}) select id from c");
        Contains("Inner:NestedLoopIndexSeek(keys=1)", strategies, string.Join(' ', strategies));
        DoesNotContain("Inner:HashMatch(keys=1,residual=0)", strategies);
    }

    /// <summary>
    /// Explicit CROSS JOIN carrying an equi-predicate in WHERE is the same shape
    /// post-parse (JoinKind.Cross, null ON) and rewrites identically.
    /// </summary>
    [TestMethod]
    public void ExplicitCrossJoin_WithEquiPredicate_TakesHashPath()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id from a cross join b where a.id = b.a_id"));

    /// <summary>
    /// A non-equi WHERE term alongside the equi-key isn't pulled into the
    /// synthesized ON (only equi-keys are) — it stays a post-join WHERE filter,
    /// so the join's residual count is 0, not 1.
    /// </summary>
    [TestMethod]
    public void CommaJoin_NonEquiTermStaysInWhere_NotPulledToOn()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id from a, b where a.id = b.a_id and b.id > 10"));

    /// <summary>
    /// No equi-key connects the two comma sources, so there's nothing to pull
    /// into an ON — the join stays a Cross nested loop (the cross product is
    /// genuinely required).
    /// </summary>
    [TestMethod]
    public void CommaJoin_NoEquiPredicate_StaysNestedLoops()
        => Contains("Cross:NestedLoops",
            CaptureStrategies("select a.id from a, b where a.id <> b.a_id"));

    /// <summary>
    /// Comma join + WHERE filter on the small outer: after the Cross→Inner
    /// rewrite the leftmost is seeked to one row and the indexed inner is seeked
    /// per outer row — same acceleration the explicit-JOIN form already got.
    /// </summary>
    [TestMethod]
    public void CommaJoin_SmallOuter_IndexedInner_SeeksPerOuter()
        => Contains("Inner:NestedLoopIndexSeek(keys=1)",
            CaptureStrategies(IndexedSetup, "select p.label, c.amt from p, c where c.pid = p.id and p.id = 5"));

    /// <summary>
    /// WHERE p.id = 5 pushes down to seek the leftmost to one row, then the
    /// inner (indexed on pid) is seeked per outer row instead of hash-built.
    /// </summary>
    [TestMethod]
    public void FilterThenJoin_SmallOuter_IndexedInner_SeeksPerOuter()
        => Contains("Inner:NestedLoopIndexSeek(keys=1)",
            CaptureStrategies(IndexedSetup, "select p.label, c.amt from p join c on c.pid = p.id where p.id = 5"));

    [TestMethod]
    public void LeftFilterThenJoin_SmallOuter_IndexedInner_SeeksPerOuter()
        => Contains("Left:NestedLoopIndexSeek(keys=1)",
            CaptureStrategies(IndexedSetup, "select p.label, c.amt from p left join c on c.pid = p.id where p.id = 5"));

    /// <summary>
    /// No WHERE filter: 200 outer rows exceed the seek cap, so the join keeps
    /// the O(L+R) hash build rather than 200 per-outer seeks.
    /// </summary>
    [TestMethod]
    public void LargeOuter_IndexedInner_FallsBackToHash()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies(IndexedSetup, "select p.label, c.amt from p join c on c.pid = p.id"));

    /// <summary>
    /// a/b are unindexed, so the inner can't seek on the join key — hash.
    /// </summary>
    [TestMethod]
    public void SmallOuter_UnindexedInner_FallsBackToHash()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id from a join b on a.id = b.a_id where a.id = 1"));

    /// <summary>
    /// A catalog view on the right of an equi-join must take the hash path, not
    /// a nested loop. <c>sys.*</c> sources are deferred lateral plans, but the
    /// uncorrelated ones are materialized once per query
    /// (<c>MaterializeUncorrelatedDeferredSources</c>) into a re-enumerable row
    /// list, which makes them eligible for <c>TryPlanEquiJoin</c>'s O(L+R) hash
    /// build. Without materialization the lateral plan blocks the equi-plan and
    /// the join re-generates the whole view per outer row — the SMO per-column
    /// property-bag query's O(outer × Σ view-sizes) blowup this guard pins down.
    /// </summary>
    [TestMethod]
    public void CatalogView_EquiJoin_TakesHashPath()
        => Contains("Left:HashMatch(keys=1,residual=0)",
            CaptureStrategies("create table t (id int)",
                "select col.name from sys.all_columns col left join sys.types st on st.user_type_id = col.user_type_id"));

    /// <summary>
    /// A derived table on the right of an equi-join must take the hash path.
    /// Its plan is deferred, which blocks <c>TryPlanEquiJoin</c> outright, so
    /// without <c>MaterializeUncorrelatedDeferredSources</c> hoisting it out of
    /// the per-left-row loop the join re-executes the whole body per outer row —
    /// the O(outer × body) blowup this guard pins down.
    /// </summary>
    [TestMethod]
    public void DerivedTable_EquiJoin_TakesHashPath()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id from a join (select id, a_id from b) d on d.a_id = a.id"));

    /// <summary>A grouped body is the same shape post-materialization.</summary>
    [TestMethod]
    public void GroupedDerivedTable_LeftEquiJoin_TakesHashPath()
        => Contains("Left:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id, d.n from a left join (select a_id, count(*) as n from b group by a_id) d on d.a_id = a.id"));

    /// <summary>A CTE reference carries the same deferred plan a derived table does.</summary>
    [TestMethod]
    public void CteReference_EquiJoin_TakesHashPath()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies("with d as (select id, a_id from b) select a.id from a join d on d.a_id = a.id"));

    /// <summary>A view's body is isolated from caller scope, so it materializes too.</summary>
    [TestMethod]
    public void View_EquiJoin_TakesHashPath()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies([DefaultSetup, "create view bv as select id, a_id from b"],
                "select a.id from a join bv on bv.a_id = a.id"));

    /// <summary>
    /// CROSS APPLY's body reads the left row, so it is never materialized and
    /// never hashed — the laterality gate, asserted at the dispatch point.
    /// </summary>
    [TestMethod]
    public void CrossApplyDerivedTable_StaysNestedLoops()
        => Contains("CrossApply:NestedLoops",
            CaptureStrategies("select a.id from a cross apply (select id from b where b.a_id = a.id) d"));

    /// <summary>
    /// A <c>NEWID()</c> column the reader re-draws per output row leaves the
    /// body's own rows fixed for the enumeration, so the source still
    /// materializes and hashes.
    /// </summary>
    [TestMethod]
    public void RedrawnNewIdInDerivedTable_MaterializesAndHashes()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id, d.g from a join (select top 1 a_id, newid() as g from b) d on d.a_id = a.id"));

    /// <summary>
    /// A draw whose expression reads a body column can't be re-drawn by the
    /// reader, so that body declines the reuse (real re-draws per row) and the
    /// join stays on the nested loop rather than freezing one draw into a hash
    /// build.
    /// </summary>
    [TestMethod]
    public void RowReadingNewIdInDerivedTable_StaysNestedLoops()
        => Contains("Inner:NestedLoops",
            CaptureStrategies("select a.id, d.g from a join (select top 1 a_id, concat(a_id, newid()) as g from b) d on d.a_id = a.id"));

    /// <summary>
    /// A rowset function under a plain JOIN can no longer read a sibling (that
    /// is Msg 4104, probed), so its arguments are fixed for the enumeration and
    /// the source materializes once — which is what promotes the level from the
    /// O(L × R) nested loop to the equi-join hash.
    /// </summary>
    [TestMethod]
    public void UncorrelatedRowsetFunction_MaterializesAndHashes()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies("select a.id from a join string_split('x,y', ',') s on s.value = a.name"));

    // ---- narrowed-source-first reorder ---------------------------------------

    /// <summary>
    /// A three-table INNER chain: <c>r</c> (200 leaf rows) → <c>q</c> → <c>p</c>,
    /// every join column a primary key on one side and indexed on the other, so
    /// a filter anywhere in the chain can seek.
    /// </summary>
    private const string ChainSetup = """
        create table p (id int not null primary key, label varchar(20));
        create table q (id int not null primary key, p_id int not null);
        create table r (id int not null primary key, q_id int not null);
        create index ix_q_p on q (p_id);
        create index ix_r_q on r (q_id);
        declare @i int = 1;
        while @i <= 200 begin
          insert p values (@i, 'p'); insert q values (@i, @i); insert r values (@i, @i);
          set @i += 1;
        end
        """;

    /// <summary>
    /// The reorder entry, or null when the chain kept its written order. The
    /// payload is the placement order in <em>written</em> source indices, so
    /// <c>Reorder(2,1,0)</c> reads "drive from the third-written source".
    /// </summary>
    private static string? ReorderOf(List<string> trace)
        => trace.Find(entry => entry.StartsWith("Reorder(", StringComparison.Ordinal));

    /// <summary>
    /// The filter sits on the last-written source, so the chain reverses to drive
    /// from it — and every link then seeks per outer row instead of hash-building
    /// the tables ahead of the filter.
    /// </summary>
    [TestMethod]
    public void MidChainFilter_ReordersToDriveFromTheNarrowedSource()
    {
        var trace = CaptureStrategies(ChainSetup,
            "select r.id from r join q on q.id = r.q_id join p on p.id = q.p_id where p.id = 5");
        AreEqual("Reorder(2,1,0)", ReorderOf(trace));
        Contains("Inner:NestedLoopIndexSeek(keys=1)", trace);
    }

    /// <summary>
    /// A filter on the leftmost source is already driving, so the chain keeps its
    /// written order — the long-standing leftmost pushdown, unchanged.
    /// </summary>
    [TestMethod]
    public void LeftmostFilter_KeepsTheWrittenOrder()
        => IsNull(ReorderOf(CaptureStrategies(ChainSetup,
            "select r.id from p join q on q.p_id = p.id join r on r.q_id = q.id where p.id = 5")));

    /// <summary>
    /// Two narrowed sources: the reorder drives from the one the seek narrowed
    /// hardest (one <c>p</c> row against forty <c>q</c> rows), not the one
    /// written first.
    /// </summary>
    [TestMethod]
    public void TwoNarrowedSources_DrivesFromTheSmallerSeek()
        => AreEqual("Reorder(2,1,0)", ReorderOf(CaptureStrategies(ChainSetup,
            "select r.id from r join q on q.id = r.q_id join p on p.id = q.p_id where p.id = 5 and q.p_id < 40")));

    /// <summary>
    /// An outer join whose unmatched rows may stay declines the reorder of what
    /// it joins — its rows depend on which side is preserved, which commuting
    /// would change.
    /// </summary>
    [TestMethod]
    public void OuterJoinInTheChain_DeclinesTheReorder()
        => IsNull(ReorderOf(CaptureStrategies(ChainSetup,
            "select r.id, q.id from r left join q on q.id = r.q_id join p on p.id = r.id where p.id = 5")));

    /// <summary>
    /// A non-equi ON conjunct isn't a join-graph edge, so the reorder has nothing
    /// to rebuild the chain from and declines.
    /// </summary>
    [TestMethod]
    public void NonEquiOnPredicate_DeclinesTheReorder()
        => IsNull(ReorderOf(CaptureStrategies(ChainSetup,
            "select r.id from r join q on q.id > r.q_id join p on p.id = q.p_id where p.id = 5")));

    /// <summary>
    /// A single-source conjunct in an ON clause isn't an edge, but over an
    /// INNER chain it is WHERE-equivalent: it rides along to the step that
    /// places its source, and the chain still drives from the narrowed one.
    /// </summary>
    [TestMethod]
    public void SingleSourceOnConjunct_RidesToItsSourcesStep()
        => AreEqual("Reorder(2,1,0)", ReorderOf(CaptureStrategies(ChainSetup,
            "select r.id from r join q on q.id = r.q_id and q.id % 2 = 0 join p on p.id = q.p_id and p.id > 0 where p.id = 5")));

    /// <summary>
    /// A conjunct holding a subquery can't move: a name inside the subquery
    /// isn't one the reorder sees, so it could land at a step whose tuple
    /// lacks the source it reads.
    /// </summary>
    [TestMethod]
    public void SubqueryOnConjunct_DeclinesTheReorder()
        => IsNull(ReorderOf(CaptureStrategies(ChainSetup,
            "select r.id from r join q on q.id = r.q_id and exists (select 1 from p p2 where p2.id = r.q_id) join p on p.id = q.p_id where p.id = 5")));

    /// <summary>
    /// The INNER prefix ahead of an outer join commutes on its own: the outer
    /// join reads the prefix's rows as a whole, which no order inside it
    /// changes.
    /// </summary>
    [TestMethod]
    public void InnerPrefixBeforeAnOuterJoin_Reorders()
        => AreEqual("Reorder(2,1,0)", ReorderOf(CaptureStrategies(ChainSetup,
            "select r.id from r join q on q.id = r.q_id join p on p.id = q.p_id left join q q2 on q2.id = r.q_id where p.id = 5")));

    /// <summary>
    /// An ON clause naming none of its own level's columns leaves that source
    /// unreachable in the join graph; the reorder declines whole rather than
    /// placing it arbitrarily.
    /// </summary>
    [TestMethod]
    public void DisconnectedJoinGraph_DeclinesTheReorder()
        => IsNull(ReorderOf(CaptureStrategies(ChainSetup,
            "select r.id from r join q on q.id = r.q_id join p on q.id = r.q_id where q.id = 5")));

    /// <summary>
    /// A CROSS level with no ON is a cross product whichever order the chain
    /// folds in, so it no longer declines the reorder: the chain drives from the
    /// narrowed <c>p</c>, seeks <c>q</c>, and takes the cross product last,
    /// against the one surviving row.
    /// </summary>
    [TestMethod]
    public void CrossJoinInTheChain_CrossesTheDisconnectedSourceLast()
    {
        var trace = CaptureStrategies(ChainSetup,
            "select r.id from r cross join q join p on p.id = q.p_id where p.id = 5");
        AreEqual("Reorder(2,1,0)", ReorderOf(trace));
        Contains("Cross:NestedLoops", trace);
    }

    /// <summary>
    /// A comma list written out of join order — <c>r</c> then <c>p</c>, which
    /// only meet through <c>q</c> — reads its WHERE equalities as edges and
    /// folds in a connected order even with nothing narrowed, so no level is
    /// left a cross product.
    /// </summary>
    [TestMethod]
    public void CommaListOutOfJoinOrder_ConnectsEveryLevel()
    {
        var trace = CaptureStrategies(ChainSetup,
            "select r.id from r, p, q where q.id = r.q_id and p.id = q.p_id");
        AreEqual("Reorder(0,2,1)", ReorderOf(trace));
        DoesNotContain("Cross:NestedLoops", trace);
    }

    /// <summary>
    /// A comma list already written in join order is what the parse-time comma
    /// rewrite fully connects, so the per-execution reorder leaves it alone.
    /// </summary>
    [TestMethod]
    public void CommaListInJoinOrder_KeepsTheWrittenOrder()
    {
        var trace = CaptureStrategies(ChainSetup,
            "select r.id from r, q, p where q.id = r.q_id and p.id = q.p_id");
        IsNull(ReorderOf(trace));
        DoesNotContain("Cross:NestedLoops", trace);
    }

    /// <summary>
    /// A wide narrowing declines: driving from 150 seeked rows would trade the
    /// per-outer seek chain for hash probes, so the written order stands.
    /// </summary>
    [TestMethod]
    public void WideNarrowing_DeclinesTheReorder()
        => IsNull(ReorderOf(CaptureStrategies(ChainSetup,
            "select r.id from r join q on q.id = r.q_id join p on p.id = q.p_id where p.id <= 150")));

    /// <summary>
    /// The seek-vs-hash choice is a ratio, not an absolute outer size: 200 outer
    /// rows against a 200-row inner hashes, since a build row costs less than a
    /// seek call.
    /// </summary>
    [TestMethod]
    public void MidSizedOuter_AgainstAnEquallySizedInner_Hashes()
        => Contains("Inner:HashMatch(keys=1,residual=0)",
            CaptureStrategies(IndexedSetup, "select p.label, c.amt from p join c on c.pid = p.id"));

    /// <summary>
    /// …and the same 200-row outer against an inner twenty times larger seeks per
    /// outer row instead, which is what lets a reordered chain keep seeking past
    /// the first link.
    /// </summary>
    [TestMethod]
    public void MidSizedOuter_AgainstAMuchLargerInner_SeeksPerOuter()
        => Contains("Inner:NestedLoopIndexSeek(keys=1)",
            CaptureStrategies("""
                create table p (id int not null primary key, label varchar(20));
                create table c (cid int not null primary key, pid int, amt int);
                create index ix_c_pid on c (pid);
                declare @i int = 1;
                while @i <= 200 begin insert p values (@i, 'p'); set @i += 1; end
                set @i = 1;
                while @i <= 4000 begin insert c values (@i, @i % 200 + 1, @i); set @i += 1; end
                """,
                "select p.label, c.amt from p join c on c.pid = p.id"));

    // A 3,000-row clustered table and a few ids to pick from it, written
    // second.
    private const string SmallSecondSetup = """
        create table o (id int not null primary key, amt int);
        insert o select value, value from generate_series(1, 3000);
        create table #ids (id int not null);
        insert #ids values (2999), (17), (1234);
        """;

    /// <summary>
    /// A small source written after a large one drives on its size alone and
    /// seeks the large one per row, where its join hashed over it and probed
    /// with every row of the large one.
    /// </summary>
    [TestMethod]
    public void SmallSourceWrittenSecond_DrivesAndSeeksTheLargeOne()
    {
        var trace = CaptureStrategies(SmallSecondSetup, "select o.amt from o join #ids i on i.id = o.id");
        AreEqual("Reorder(1,0)", ReorderOf(trace));
        Contains("Inner:NestedLoopIndexSeek(keys=1)", trace);
    }

    /// <summary>
    /// A table variable drives the same way.
    /// </summary>
    [TestMethod]
    public void SmallTableVariableWrittenSecond_Drives()
        => AreEqual("Reorder(1,0)", ReorderOf(CaptureStrategies(
            "create table o (id int not null primary key, amt int); insert o select value, value from generate_series(1, 3000);",
            "declare @ids table (id int not null); insert @ids values (2999), (17), (1234); select o.amt from o join @ids i on i.id = o.id")));

    /// <summary>
    /// So do rows already in hand, a <c>VALUES</c>' or a derived table's, and
    /// a joined write's partner, whose target is then sought by the few rows
    /// it names rather than read whole.
    /// </summary>
    [TestMethod]
    [DataRow("select o.amt from o join (values (3), (7)) i (id) on i.id = o.id")]
    [DataRow("select o.amt from o join (select top 2 id from #ids order by id) i on i.id = o.id")]
    [DataRow("with i as (select distinct id from #ids) select o.amt from o join i on i.id = o.id")]
    [DataRow("select o.amt from o join openjson('[3,7]') with (id int '$') i on i.id = o.id")]
    [DataRow("select o.amt from o join #ids i on i.id = o.id where o.amt >= 0")]
    [DataRow("select o.amt from o join (values (3), (7)) i (id) on i.id = o.id where o.amt >= 0")]
    [DataRow("update o set amt = 0 from o join #ids i on i.id = o.id")]
    [DataRow("update o set amt = 0 from o join (values (3), (7)) i (id) on i.id = o.id where o.amt >= 0")]
    [DataRow("update o set amt = 0 from o join #ids i on i.id = o.id where i.id % 2 = 1")]
    [DataRow("delete o from o join #ids i on i.id = o.id")]
    public void SmallSourceOfAnyKindWrittenSecond_DrivesReadsAndWrites(string statement)
    {
        var trace = CaptureStrategies(SmallSecondSetup, statement);
        Contains("Reorder(1,0)", trace);
        Contains("Inner:NestedLoopIndexSeek(keys=1)", trace);
    }

    /// <summary>
    /// A seek of the large source's own that leaves as many rows as the small
    /// one has gives way to it, on whichever side it is written, as in real's
    /// plan (compared 2026-12-29 with SQL Server 2025), and one that leaves
    /// fewer drives itself. It stays where the order can't change, as with a
    /// subquery in the ON.
    /// </summary>
    [TestMethod]
    [DataRow("select o.amt from o join #ids i on i.id = o.id where o.amt = 1", true, "Reorder(1,0)")]
    [DataRow("select o.amt from #ids i join o on i.id = o.id where o.amt = 1", true, null)]
    [DataRow("select o.amt from #ids i, o where i.id = o.id and o.amt = 1", true, null)]
    [DataRow("select o.amt from #ids i join o on i.id = o.id and o.c > i.id - 5 where o.amt = 1", true, null)]
    [DataRow("update o set c = 0 from o join #ids i on i.id = o.id where o.amt = 1", true, "Reorder(1,0)")]
    [DataRow("update o set c = 0 from #ids i join o on i.id = o.id where o.amt = 1", true, null)]
    [DataRow("select o.amt from o join #ids i on i.id = o.id where o.c between 10 and 12", true, "Reorder(1,0)")]
    [DataRow("select o.amt from o join #ids i on i.id = o.id where o.c between 10 and 11", false, null)]
    [DataRow("select o.amt from o join #ids i on i.id = o.id and exists (select * from #ids j where j.id = i.id) where o.amt = 1", false, null)]
    [DataRow("select o.amt from #ids i join o on i.id = o.id and exists (select * from #ids j where j.id = i.id) where o.amt = 1", true, null)]
    public void SmallSourceBesideASeek(string statement, bool byKey, string? reorder)
    {
        var trace = CaptureStrategies(
            "create table o (id int not null primary key, amt int, c int, index ia (amt), index ic (c)); insert o select value, value % 2, value from generate_series(1, 3000); create table #ids (id int not null); insert #ids values (2999), (17), (1233);",
            statement);
        AreEqual(reorder, ReorderOf(trace));
        AreEqual(byKey, trace.Contains("Inner:NestedLoopIndexSeek(keys=1)"));
    }

    /// <summary>
    /// So does one the large source's key is equated with an expression over,
    /// whichever is written first (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select o.amt from o join string_split('3,7', ',') s on o.id = cast(s.value as int)")]
    [DataRow("select o.amt from o join #ids i on o.id = i.id + 1")]
    [DataRow("select o.amt from o, #ids i where o.id = i.id + 1")]
    [DataRow("select o.amt from o join #ids i on abs(i.id) = o.id where o.amt >= 0")]
    [DataRow("update o set amt = 0 from o join #ids i on o.id = i.id + 1")]
    [DataRow("delete o from o join string_split('3,7', ',') s on o.id = cast(s.value as int)")]
    public void SmallSourceJoinedByAnExpression_Drives(string statement)
    {
        var trace = CaptureStrategies(SmallSecondSetup, statement);
        Contains("Reorder(1,0)", trace);
        Contains("Inner:NestedLoopIndexSeek(keys=1)", trace);
    }

    /// <summary>
    /// An outer join whose unmatched rows the WHERE turns away, or the ON of an
    /// inner join after it, reads as an inner one and starts from its small
    /// side; one whose unmatched rows may stay doesn't.
    /// </summary>
    [TestMethod]
    [DataRow("o left join #ids i on i.id = o.id where i.id > 0", "Inner", "3")]
    [DataRow("o left join #ids i on i.id = o.id where i.id is not null", "Inner", "3")]
    [DataRow("#ids i right join o on i.id = o.id where i.id between 1 and 5000", "Inner", "3")]
    [DataRow("o left join #ids i on i.id = o.id join #ids j on j.id = i.id", "Inner", "3")]
    [DataRow("o left join #ids i on i.id = o.id left join #ids j on j.id = i.id where j.id = 7", "Inner", "1")]
    [DataRow("o left join #ids i on i.id = o.id where i.id is null", "Left", "2997")]
    [DataRow("o left join #ids i on i.id = o.id where isnull(i.id, 1) > 0", "Left", "3000")]
    [DataRow("o left join #ids i on i.id = o.id where o.amt >= 0", "Left", "3000")]
    [DataRow("o full join #ids i on i.id = o.id where i.id > 0", "Full", "3")]
    // The inner join before it says nothing of the rows the RIGHT join leaves unmatched.
    [DataRow("#ids i join #ids j on j.id = i.id right join o on o.id = i.id where o.id between 1 and 10", "Right", "10")]
    public void OuterJoin_IsAnInnerOneWhereItsUnmatchedRowsFail(string from, string kind, string rows)
    {
        const string setup = "create table o (id int not null primary key, amt int not null); insert o select value, value from generate_series(1, 3000); create table #ids (id int not null); insert #ids values (3), (7), (2000);";
        var trace = CaptureStrategies(setup, $"select o.id from {from}");
        AreEqual(kind != "Inner", trace.Exists(step => !step.StartsWith("Inner:", StringComparison.Ordinal) && step.Contains(':', StringComparison.Ordinal)), string.Join(' ', trace));
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"{setup} select count(*) from {from}";
        AreEqual(rows, command.ExecuteScalar()!.ToString());
    }

    /// <summary>
    /// A few rows of any source seek a partner by the join's key, unique or not,
    /// though a seek of the partner's own filter names it, as long as that finds
    /// no more rows; what it finds is still as the filter has it.
    /// </summary>
    [TestMethod]
    [DataRow("from c join @o o on o.cust = c.id where c.id = 12 and o.status = 0", true, false)]
    [DataRow("from c join @o o on o.cust = c.id where c.id = 12 and o.shipped is null", true, false)]
    [DataRow("from c join @o o on o.cust = c.id where c.id = 12 and o.shipped is null and o.status = 0 and o.id > 50", true, false)]
    [DataRow("from (values (12), (900)) v (k) join @o o on o.id = v.k where o.status = 0", true, false)]
    [DataRow("from (values (12), (900)) v (k) join @o o on o.id = v.k where o.shipped is null", true, false)]
    [DataRow("from c join @o o on o.cust = c.id join c d on d.id = o.kind + 1 where c.id = 12 and o.status = 0", true, false)]
    [DataRow("from c left join @o o on o.cust = c.id where c.id between 12 and 13 and o.status = 0", true, false)]
    // A key that finds more than the filter does, from the first row or a later one.
    [DataRow("from c join @o o on o.kind = c.id where c.id = 1 and o.id < 200", false, true)]
    [DataRow("from (values (12), (7)) v (k) join @o o on o.cust = v.k where o.id between 700 and 900", true, true)]
    [DataRow("from (values (7), (12)) v (k) join @o o on o.cust = v.k where o.id between 700 and 900", false, true)]
    [DataRow("from (values (12), (7), (13)) v (k) left join @o o on o.cust = v.k where o.id between 700 and 900", true, true)]
    public void FewRowsBesideAWideFilter(string from, bool byKey, bool hashed)
    {
        const string setup = """
            create table c (id int not null primary key, name varchar(20) not null);
            insert c select value, 'n' from generate_series(1, 200);
            create table o (id int not null primary key, cust int not null, kind int not null, status int not null, shipped date, index ic (cust), index ik (kind), index ia (status), index ip (shipped));
            insert o select value, case when value between 500 and 1500 then 7 else value % 200 end, value % 3, value / 3 % 2, case when value / 200 % 2 = 1 then '20240101' end from generate_series(1, 3000);
            select * into h from o
            """;
        string Rows(string table) => $"select string_agg(concat(o.id, ':', o.cust), ',') within group (order by o.id) {from.Replace("@o", table, StringComparison.Ordinal)}";
        var trace = CaptureStrategies(setup, Rows("o"));
        AreEqual((byKey, hashed), (trace.Exists(static step => step.Contains(":NestedLoopIndexSeek", StringComparison.Ordinal)), trace.Exists(static step => step.Contains(":HashMatch", StringComparison.Ordinal))), string.Join(' ', trace));

        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"{setup}; select iif(({Rows("o")}) = ({Rows("h")}), 'same', 'other')";
        AreEqual("same", command.ExecuteScalar());
        foreach (var write in (string[])["update o set kind = 9 output inserted.id", "delete o output deleted.id"])
        {
            command.CommandText = $"declare @w table (id int); begin tran; {write} into @w {from.Replace("@o", "o", StringComparison.Ordinal)}; select iif(isnull((select string_agg(id, ',') within group (order by id) from @w), '') = isnull((select string_agg(id, ',') within group (order by id) from (select distinct o.id {from.Replace("@o", "h", StringComparison.Ordinal)}) x), ''), 'same', 'other'); rollback";
            AreEqual("same", command.ExecuteScalar(), write);
        }
    }

    /// <summary>
    /// A seek stays where the small source's values can't seek the key in its
    /// place, compared as another type than the key's own.
    /// </summary>
    [TestMethod]
    [DataRow("varchar(10)", "varchar(10)", true)]
    [DataRow("int", "bigint", true)]
    [DataRow("int", "varchar(10)", true)]
    [DataRow("varchar(10)", "int", false)]
    [DataRow("int", "sql_variant", false)]
    public void SmallSourceOfAnotherType_BesideASeek(string key, string small, bool byKey)
    {
        var trace = CaptureStrategies(
            $"create table o (id {key} not null primary key, amt int, index ia (amt)); insert o select value, value % 2 from generate_series(1, 3000); create table #ids (id {small} not null); insert #ids values (17);",
            "select o.amt from o join #ids i on i.id = o.id where o.amt = 1");
        AreEqual(byKey, trace.Contains("Inner:NestedLoopIndexSeek(keys=1)"), string.Join(' ', trace));
    }

    /// <summary>
    /// A large source no key or index on the joined column lets the small one
    /// seek keeps the written order: driving would only trade one hash for
    /// another.
    /// </summary>
    [TestMethod]
    public void SmallSourceWrittenSecond_UnindexedPartner_KeepsTheWrittenOrder()
        => IsNull(ReorderOf(CaptureStrategies(
            "create table o (id int not null, amt int); insert o select value, value from generate_series(1, 3000); create table #ids (id int not null); insert #ids values (17);",
            "select o.amt from o join #ids i on i.id = o.id")));

    /// <summary>
    /// A source small in absolute terms but not against the written driver —
    /// 50 rows against 3,000, where real merges — keeps the written order.
    /// </summary>
    [TestMethod]
    public void SourceNotSmallEnoughAgainstTheDriver_KeepsTheWrittenOrder()
        => IsNull(ReorderOf(CaptureStrategies(
            "create table o (id int not null primary key, amt int); insert o select value, value from generate_series(1, 3000); create table #ids (id int not null); insert #ids select value * 7 from generate_series(1, 50);",
            "select o.amt from o join #ids i on i.id = o.id")));
}
