using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// What an equi-correlated <c>EXISTS</c> / <c>[NOT] IN (SELECT …)</c> subquery
/// needs to be answered from one execution of its inner plan instead of one per
/// outer row: the <b>decorrelated key plan</b> — the same query with its
/// correlation equalities removed and its projection replaced by the inner
/// columns those equalities compared — plus the enclosing-scope expressions
/// whose per-row values probe it.
/// </summary>
/// <remarks>
/// <para>
/// Built once at parse time (<c>Selection.TryBuildSemiJoinShape</c>) and
/// captured in the plan, so the classification is value-independent and a
/// plan-cached <c>Selection</c> carries it across executions. Everything that
/// varies per execution — the built index, the evaluation count — lives on
/// <see cref="StatementContext"/> per the shared-plan contract in
/// <c>docs/plan-cache.md</c>.
/// </para>
/// <para>
/// The key plan projects the correlation key columns first, then — when the
/// inner projects exactly one non-LOB column — that column, which is what an
/// <c>IN</c> compares its left side against. <c>EXISTS</c> ignores it.
/// </para>
/// </remarks>
internal sealed class SemiJoinShape(Selection keyPlan, Expression[] outerKeys, SqlType[] keyTypes, bool[] nullMatches, HeapTable? seekableInner, HeapTable[]? innerTables, bool narrows)
{
    /// <summary>The inner plan with its correlation equalities stripped, projecting the key columns (and the IN value column when there is one).</summary>
    internal readonly Selection KeyPlan = keyPlan;

    /// <summary>
    /// The single base table the per-row path <b>seeks</b> on a correlation
    /// column, or null when it can't (several sources, a query body, or no key
    /// / index leading on one of those columns). A seekable inner makes the
    /// per-row path cheap enough that the build has to wait for the outer to
    /// grow to a fraction of the inner's size; an unseekable one is a scan per
    /// outer row, which the build beats as soon as the threshold is passed.
    /// </summary>
    internal readonly HeapTable? SeekableInner = seekableInner;

    /// <summary>The base tables the key plan reads, whose rows bound what building costs; null when it reads anything else.</summary>
    internal readonly HeapTable[]? InnerTables = innerTables;

    /// <summary>Whether the body has a filter or a join of its own, which may leave a large table few keys.</summary>
    internal readonly bool Narrows = narrows;

    /// <summary>The enclosing-scope side of each correlation equality, evaluated once per outer row against the outer row's own resolver.</summary>
    internal readonly Expression[] OuterKeys = outerKeys;

    /// <summary>The type each correlation pair compares under — <c>SqlType.Promote</c>'s target, so a hash bucket means what evaluating the <c>=</c> meant.</summary>
    internal readonly SqlType[] KeyTypes = keyTypes;

    /// <summary>
    /// Per correlation pair, whether a NULL on both sides matches — the
    /// <c>i = o OR (i IS NULL AND o IS NULL)</c> form — rather than matching
    /// nothing as a plain <c>=</c>'s NULL does. Such a component keeps a NULL
    /// in the key on both the build and the probe side.
    /// </summary>
    internal readonly bool[] NullMatches = nullMatches;

    /// <summary>Whether <see cref="KeyPlan"/> projects the inner <c>IN</c> column after its key columns; an <c>IN</c> site declines the transform without it.</summary>
    internal bool ProjectsValue => this.KeyPlan.Schema.Length > this.KeyTypes.Length;
}

/// <summary>
/// The inner rows carrying one correlation key: the non-NULL values of the
/// inner <c>IN</c> projection, plus whether any of them was NULL. The NULL flag
/// is <b>per key</b> rather than global — a NULL projection under key
/// <c>k</c> turns a miss into UNKNOWN only for the outer rows whose key is
/// <c>k</c>, exactly as the per-row execution of that key's inner result would.
/// </summary>
internal sealed class SemiJoinGroup
{
    /// <summary>Every non-NULL inner value under this key, in the order the plan produced them.</summary>
    internal readonly List<SqlValue> Values = [];

    /// <summary>Whether any inner row under this key projected NULL.</summary>
    internal bool SawNull;

    /// <summary>The values hashed, once a second outer row has asked (<see cref="Asked"/>); null while they are walked.</summary>
    internal MembershipProbe? Probe;

    /// <summary>Whether an outer row has asked for a value, and whether the values can't be hashed for it.</summary>
    internal bool Asked, Unhashable;
}

/// <summary>
/// A list's distinct non-NULL values, hashed at the type an <c>=</c> between
/// them and a value of type <see cref="For"/> compares in.
/// </summary>
internal sealed class MembershipProbe(HashSet<SqlValue> set, SqlType promoted, SqlType forType)
{
    public readonly HashSet<SqlValue> Set = set;
    public readonly SqlType Promoted = promoted;
    public readonly SqlType For = forType;

    /// <summary>Whether <paramref name="value"/>, of type <see cref="For"/> and not NULL, equals one of them.</summary>
    public bool Contains(SqlValue value) => this.Set.Contains(value.Type == this.Promoted ? value : value.CoerceTo(this.Promoted));
}

/// <summary>
/// The hash semi / anti-join structure one execution of a
/// <see cref="SemiJoinShape.KeyPlan"/> builds: the key tuples the inner
/// produced, each carrying its own <see cref="SemiJoinGroup"/> when the plan
/// projects an <c>IN</c> value column. A row whose key has a NULL component
/// is dropped while building — <c>NULL = NULL</c> is UNKNOWN, so such a row can
/// equi-match no outer key, including a NULL one — unless the component
/// matches NULLs (<see cref="SemiJoinShape.NullMatches"/>), where the NULL is
/// the key value a NULL outer probes for.
/// </summary>
internal sealed class SemiJoinIndex
{
    private readonly Dictionary<SqlValueKey, SemiJoinGroup?> groups = [];

    /// <summary>
    /// The array every probe writes its key components into. A lookup never
    /// hands its key to the dictionary — only the build does, and the build
    /// takes a fresh array per row it keeps — so one scratch array serves every
    /// outer row instead of one allocation each. Execution-scoped like the
    /// index itself, so it never crosses two executions of a shared plan.
    /// </summary>
    private SqlValue[]? probeScratch;

    /// <summary>How many distinct correlation keys the inner produced.</summary>
    internal int KeyCount => this.groups.Count;

    /// <summary>The distinct correlation keys the inner produced.</summary>
    internal Dictionary<SqlValueKey, SemiJoinGroup?>.KeyCollection Keys => this.groups.Keys;

    /// <summary>Records a key with no value column — the <c>EXISTS</c> shape.</summary>
    internal void AddKey(SqlValueKey key) => _ = this.groups.TryAdd(key, null);

    /// <summary>Records one inner value under <paramref name="key"/>, folding a NULL into the key's own <see cref="SemiJoinGroup.SawNull"/>.</summary>
    internal void AddValue(SqlValueKey key, SqlValue value)
    {
        ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(this.groups, key, out _);
        slot ??= new SemiJoinGroup();
        if (value.IsNull)
            slot.SawNull = true;
        else
            slot.Values.Add(value);
    }

    /// <summary>Whether the inner produced any row under <paramref name="key"/> — the <c>EXISTS</c> answer.</summary>
    internal bool ContainsKey(SqlValueKey key) => this.groups.ContainsKey(key);

    /// <summary>The rows under <paramref name="key"/>, or false when the inner produced none (an empty inner result for that outer row).</summary>
    internal bool TryGetGroup(SqlValueKey key, [NotNullWhen(true)] out SemiJoinGroup? group)
    {
        group = this.groups.TryGetValue(key, out var found) ? found : null;
        return group is not null;
    }

    /// <summary>
    /// Evaluates this outer row's correlation key against the type the index was
    /// built under. False means a component wouldn't settle there, so this row
    /// takes the per-row path — the comparison the key stands for is what should
    /// raise, in its own row order. <paramref name="hasNull"/> reports a NULL
    /// component, which equi-matches nothing.
    /// </summary>
    internal bool TryProbeKey(RuntimeContext runtime, SemiJoinShape shape, out SqlValueKey key, out bool hasNull)
    {
        var outerKeys = shape.OuterKeys;
        var values = this.probeScratch ??= new SqlValue[outerKeys.Length];
        hasNull = false;
        key = SqlValueKey.Empty;
        for (var i = 0; i < outerKeys.Length; i++)
        {
            var value = outerKeys[i].Run(runtime);
            if (value.IsNull)
            {
                if (shape.NullMatches[i])
                {
                    values[i] = value;
                    continue;
                }
                hasNull = true;
                return true;
            }

            var target = shape.KeyTypes[i];
            try
            {
                values[i] = value.Type == target ? value : value.CoerceTo(target);
            }
            catch (SimulatedSqlException)
            {
                return false;
            }
        }

        key = new SqlValueKey(values);
        return true;
    }
}

/// <summary>
/// One site's adaptive state within one statement: how many outer rows have
/// evaluated it, and the index once the switch has been taken.
/// </summary>
internal sealed class SemiJoinSite
{
    /// <summary>Outer-row evaluations so far; the switch is taken once this passes <see cref="SemiJoinProbe.PerRowEvaluationsBeforeBuild"/>.</summary>
    internal int Evaluations;

    /// <summary>The built structure, or null while the site is still running per row.</summary>
    internal SemiJoinIndex? Index;

    /// <summary>Set once this site is known to need per-row execution for the rest of the statement.</summary>
    internal bool Declined;

    /// <summary>
    /// Rows in the seekable inner's table, read once when the threshold is
    /// passed rather than per row (the heap answers from a maintained count).
    /// <c>-1</c> until then; unused when the inner isn't seekable.
    /// </summary>
    internal int InnerRowCount = -1;
}

/// <summary>
/// The adaptive switch between a correlated subquery's per-outer-row execution
/// and the hash semi / anti-join its decorrelated key plan supports.
/// </summary>
/// <remarks>
/// <para>
/// The first <see cref="PerRowEvaluationsBeforeBuild"/> evaluations of a site
/// within one statement run the per-row path unchanged, so a small outer never
/// pays a build it can't amortize — the same philosophy as the join planner's
/// <c>SeekOuterRowCap</c>. The next evaluation executes the key plan once and
/// every later row probes the result.
/// </para>
/// <para>
/// The one-shot execution runs under the same correlation latch the
/// outer-independence probe uses (<see cref="OuterRowProbe"/>): a key plan that
/// consulted the outer row — a residual conjunct or projection correlating
/// through a nested subquery, which the parse-time classification can't see
/// into — or that drew a per-call-varying built-in declines the site for the
/// rest of the statement, and the row that triggered the build falls back to
/// its own per-row execution. An error raised while building past the threshold
/// surfaces, as it does on real, which filters the table as it joins it; one
/// raised while building ahead of the outer rows leaves the question to them.
/// </para>
/// </remarks>
internal static class SemiJoinProbe
{
    /// <summary>
    /// Outer-row evaluations a site runs per row before the hash build is worth
    /// taking. A correlated inner over an indexed key is a seek per row whose
    /// per-<c>Heap</c> cache persists across executions, so a small outer beats
    /// a build that re-runs every statement; past this many rows the build's one
    /// pass wins. Mirrors the join planner's own outer-row cap.
    /// </summary>
    internal const int PerRowEvaluationsBeforeBuild = 128;

    /// <summary>
    /// Past the threshold, a <b>seekable</b> inner keeps its per-row execution
    /// until the outer has grown to this fraction of the inner table: the build
    /// costs one pass over the whole table while the per-row path pays only for
    /// the rows each outer key selects, so the crossover is a ratio rather than
    /// an absolute outer size — the same reasoning, and the same deliberately
    /// conservative constant, the join planner's seek-vs-hash choice rests on
    /// (<c>SeekInnerRowsPerOuterRow</c>). An inner with no key / index on the
    /// correlation column is a scan per outer row and takes no such delay.
    /// <para>
    /// Measured on WideWorldImporters (the 73k-row <c>Sales.Orders</c> as the
    /// inner): a 73k-row outer over a 663-row inner goes 115 ms → 31 ms, the
    /// same-size self-correlated shape 104 ms → 59 ms, and the 663-row outer
    /// whose inner is 111× larger stays on the per-row path, where it is 1.4×
    /// ahead of the build it would otherwise pay for.
    /// </para>
    /// </summary>
    private const int InnerRowsPerOuterRow = 4;

    /// <summary>
    /// Whether <paramref name="inner"/>'s site seeks its rows for each outer one
    /// until it may be answered from a structure: an eligible shape that hasn't
    /// declined, a seek being cheaper than looking up what an earlier row came
    /// to. Any other may keep its results by what it read, whether it comes to
    /// a structure or not.
    /// </summary>
    internal static bool SeeksUntilBuilt(RuntimeContext runtime, Selection inner) =>
        inner.SemiJoin is { SeekableInner: not null }
        && !(runtime.Batch.CurrentStatement.SubqueryResults is { } memo && memo.TryGetValue(inner, out var site) && ((SemiJoinSite)site).Declined);

    /// <summary>
    /// The structure to probe for this outer row, or null when the site runs its
    /// plan per row (ineligible shape, still under the threshold, or declined).
    /// </summary>
    internal static SemiJoinIndex? Open(RuntimeContext runtime, Selection inner)
    {
        // Ineligible plans — the common case — never touch the memo.
        if (inner.SemiJoin is not { } shape)
            return null;

        var frame = runtime.Batch.CurrentStatement;
        var memo = frame.SubqueryResults ??= new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
        if (!memo.TryGetValue(inner, out var entry))
            memo[inner] = entry = new SemiJoinSite();

        var site = (SemiJoinSite)entry;
        return site.Index is { } built ? built
            : site.Declined || ++site.Evaluations <= PerRowEvaluationsBeforeBuild || StillWorthSeeking(shape, site) ? null
            : Build(runtime, shape, site, surfacesErrors: true);
    }

    /// <summary>
    /// The structure for <paramref name="inner"/>'s site, built before any of
    /// the <paramref name="outerRows"/> is read, which are then narrowed to the
    /// keys it holds (<see cref="BooleanExpression.TryMaterializeSemiJoinFamily"/>)
    /// and probe it as they are judged; null when the plan is ineligible, its
    /// site declined, now or before, or a scan would do better without it.
    /// </summary>
    /// <remarks>
    /// The keys narrow anything only while there are at most
    /// <paramref name="cap"/> of them, which a body of no more rows has, and
    /// one that filters or joins a larger table may have. A scan asking the
    /// site alone of every row (<paramref name="alone"/>) comes to build that
    /// one in the end, unless its seeks stay ahead; beside other predicates it
    /// may ask it of few rows, so the build then has to cost no more than the
    /// scan it may save.
    /// </remarks>
    internal static SemiJoinIndex? BuildFirst(RuntimeContext runtime, Selection inner, int cap, long outerRows, bool alone)
    {
        if (inner.SemiJoin is not { } shape)
            return null;
        var innerRows = 0L;
        foreach (var table in shape.InnerTables ?? [])
            innerRows += table.Heap.RowCount;
        var worthIt = shape.InnerTables is null ? alone
            : innerRows <= cap || (shape.Narrows && (alone
                ? shape.SeekableInner is null || innerRows < outerRows * InnerRowsPerOuterRow
                : innerRows <= outerRows));
        if (!worthIt)
            return null;

        var frame = runtime.Batch.CurrentStatement;
        var memo = frame.SubqueryResults ??= new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
        if (!memo.TryGetValue(inner, out var entry))
            memo[inner] = entry = new SemiJoinSite();

        var site = (SemiJoinSite)entry;
        return site.Index ?? (site.Declined ? null : Build(runtime, shape, site, surfacesErrors: false));
    }

    // Whether the per-row seek is still ahead of the build for an outer this
    // size. The inner's row count is read once and held for the rest of the
    // statement — a heuristic doesn't need it fresh.
    private static bool StillWorthSeeking(SemiJoinShape shape, SemiJoinSite site)
    {
        if (shape.SeekableInner is not { } table)
            return false;
        if (site.InnerRowCount < 0)
            site.InnerRowCount = table.Heap.RowCount;
        return (long)site.Evaluations * InnerRowsPerOuterRow <= site.InnerRowCount;
    }

    private static SemiJoinIndex? Build(RuntimeContext runtime, SemiJoinShape shape, SemiJoinSite site, bool surfacesErrors)
    {
        var probe = new OuterRowProbe(runtime);
        SemiJoinIndex? index;
        try
        {
            index = Materialize(runtime.Batch, shape, probe.Resolver);
        }
        catch (NotSupportedException)
        {
            return Decline(site, "error");
        }
        catch (SimulatedSqlException ex) when (ex.MayBeAskedAgain && !(surfacesErrors && probe.ConsultedNothing))
        {
            // The key plan reads rows no outer row may come to. Real reads them
            // too once so many ask that it joins the two, and fails for one; of
            // few outer rows, each asks for itself.
            return surfacesErrors ? Decline(site, "error") : null;
        }

        if (index is null)
            return Decline(site, "error");
        if (!probe.CanReplay(runtime))
            return Decline(site, "correlated");

        SemiJoinDiagnostics.Sink?.Add($"SemiJoin:Build(keys={shape.OuterKeys.Length},groups={index.KeyCount})");
        site.Index = index;
        return index;
    }

    private static SemiJoinIndex? Decline(SemiJoinSite site, string reason)
    {
        SemiJoinDiagnostics.Sink?.Add($"SemiJoin:Decline({reason})");
        site.Declined = true;
        return null;
    }

    // Null where a key doesn't convert to the type it is compared in, which the
    // rows' own comparisons are to settle.
    private static SemiJoinIndex? Materialize(BatchContext batch, SemiJoinShape shape, Func<MultiPartName, SqlValue> resolver)
    {
        var resultSet = shape.KeyPlan.Execute(batch, resolver);
        var columns = RowDecoder.ColumnsFor(resultSet.Schema);
        var keyTypes = shape.KeyTypes;
        var nullMatches = shape.NullMatches;
        var projectsValue = shape.ProjectsValue;
        var index = new SemiJoinIndex();
        foreach (var rowBytes in resultSet.RowBytes)
        {
            var values = new SqlValue[keyTypes.Length];
            var nullComponent = false;
            for (var i = 0; i < keyTypes.Length; i++)
            {
                var value = RowDecoder.DecodeColumn(columns, rowBytes, i);
                if (value.IsNull)
                {
                    // A NULL-matching component keys the NULL itself; a plain
                    // equality's NULL never matches, so the row belongs to no key.
                    if (nullMatches[i])
                    {
                        values[i] = value;
                        continue;
                    }
                    nullComponent = true;
                    break;
                }
                try
                {
                    values[i] = value.Type == keyTypes[i] ? value : value.CoerceTo(keyTypes[i]);
                }
                catch (SimulatedSqlException)
                {
                    return null;
                }
            }
            if (nullComponent)
                continue;

            var key = new SqlValueKey(values);
            if (projectsValue)
                index.AddValue(key, RowDecoder.DecodeColumn(columns, rowBytes, keyTypes.Length));
            else
                index.AddKey(key);
        }
        return index;
    }
}

/// <summary>
/// Opt-in, test-only capture of the semi-join switch's decisions — the build
/// that took it and each reason a site declined. Off by default
/// (<see cref="Sink"/> is null); an ineligible plan writes nothing at all,
/// since it never reaches the switch. Mirrors <see cref="JoinDiagnostics"/>.
/// </summary>
internal static class SemiJoinDiagnostics
{
    /// <summary>Per-thread decision log. A test assigns a fresh list, drives a query to completion on the same thread, then inspects the entries. Null disables capture.</summary>
    [ThreadStatic]
    internal static List<string>? Sink;
}
