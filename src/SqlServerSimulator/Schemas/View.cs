using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// One user-defined view. Created via <c>CREATE VIEW schema.name [(col_list)]
/// [WITH SCHEMABINDING|ENCRYPTION] AS SELECT ... [WITH CHECK OPTION]</c>,
/// dropped via <c>DROP VIEW</c>, and referenced from a FROM clause
/// (<c>FROM schema.view [alias]</c>) the same way tables are. Lives in its
/// owning <see cref="Schema"/>'s <see cref="Schema.Views"/> dict alongside
/// (but in a separate dict from) heap tables; the name namespace is shared
/// across both for collision detection.
/// </summary>
/// <remarks>
/// <para>
/// The body source is captured at CREATE time as the raw <see cref="string"/>
/// between <c>AS</c> and end-of-statement, and re-parsed per call. Re-
/// parsing cost is negligible at the simulator's scale; a parse-once cache
/// is a perf optimization for later if a real workload needs it.
/// </para>
/// <para>
/// At CREATE time the body is parsed once to derive <see cref="OutputColumns"/>
/// (column names + types) and, again once the schema has changed since
/// (<see cref="BoundAt"/>), the updatable-DML metadata
/// (<see cref="BaseTable"/>, <see cref="BaseColumnOrdinals"/>,
/// <see cref="RejectionReason"/>, <see cref="VisibilityCheck"/>,
/// <see cref="CheckOptionCheck"/>). INSERT/UPDATE/DELETE through the view
/// route to <see cref="BaseTable"/> with the projection's column-to-base
/// mapping; non-updatable shapes surface <strong>Msg 4403</strong> /
/// <strong>Msg 4405</strong> / <strong>Msg 4406</strong> at the DML site.
/// </para>
/// </remarks>
internal sealed class View(
    Schema schema,
    string name,
    int objectId,
    HeapColumn[] outputColumns,
    string bodyText,
    bool withCheckOption,
    bool isSchemaBound,
    DateTime createDate,
    HeapTable? baseTable,
    int[] baseColumnOrdinals,
    ViewUpdatabilityRejection rejectionReason,
    Func<SqlValue[], BatchContext, bool>? visibilityCheck,
    Func<SqlValue[], BatchContext, bool>? checkOptionCheck,
    bool isJoinUpdatable)
    : SchemaObject(name, objectId, schema.SchemaId, createDate)
{
    public Schema Schema = schema;

    /// <summary>
    /// The <see cref="Simulation.SchemaVersion"/> at which what a write through
    /// the view needs to know of its body — the base table, its columns, the
    /// filters, the view beneath — was last worked out
    /// (<c>Simulation.BindForWrites</c>). Any of it may be another by now, or
    /// gone, once the version has moved: a table dropped and made again is a
    /// table a write must reach, where the old one takes it without a word.
    /// A view the server ships never changes and is never bound again.
    /// </summary>
    public long BoundAt = long.MaxValue;

    /// <summary>Held while <see cref="BoundAt"/> and what goes with it change, across no wait.</summary>
    public readonly Lock BindingGate = new();

    public override string ObjectTypeCode => "V ";
    public override string ObjectTypeDescription => "VIEW";

    /// <summary>
    /// One <see cref="HeapColumn"/> per projection column of the body's
    /// SELECT, derived at <c>CREATE VIEW</c> time. Column names come from
    /// the explicit rename list (<c>CREATE VIEW v(a, b) AS …</c>) when one
    /// was supplied, otherwise from the SELECT projection's aliases (or
    /// the underlying column name for direct refs). Nullability is
    /// the body's own projection inference
    /// (<see cref="Selection.ColumnNullability"/>).
    /// </summary>
    public HeapColumn[] OutputColumns = outputColumns;

    /// <summary>
    /// The columns under the names the definition gives them, once
    /// <c>sp_rename</c> has given one another: null until then. The definition
    /// keeps them, so an <c>ALTER VIEW</c> or a refresh, each of which makes
    /// the view again, brings them back, and a trigger's <c>inserted</c> and
    /// <c>deleted</c> never lose them (probed 2027-01-01 against SQL Server
    /// 2025).
    /// </summary>
    public HeapColumn[]? DefinedColumns;

    /// <summary>The collation its columns' names compare under: its own database's (see <see cref="HeapTable.Names"/>).</summary>
    public Collation Names => this.Schema.Database.Collation;

    /// <summary>The ordinal of the output column <paramref name="name"/>'s last part names, by its name or as the identity or <c>ROWGUIDCOL</c> it passes through; -1 for none.</summary>
    public int OrdinalOf(MultiPartName name)
    {
        for (var i = 0; i < this.OutputColumns.Length; i++)
        {
            if (this.Names.Equals(this.OutputColumns[i].Name, name.Leaf))
                return i;
        }
        return HeapColumn.FindKeyPseudoColumn(this.OutputColumns, name, passedThrough: true);
    }

    /// <summary>
    /// Raw source text of the body's SELECT statement (between <c>AS</c>
    /// and the end of the statement). Re-parsed per FROM-clause reference.
    /// Surfaces verbatim in <c>INFORMATION_SCHEMA.VIEWS.VIEW_DEFINITION</c>
    /// when the view wasn't created with <c>WITH ENCRYPTION</c>.
    /// </summary>
    public string BodyText = bodyText;

    /// <summary>
    /// Newlines between the start of the batch that created the view and its
    /// body, which places a body error's line in that batch's text.
    /// </summary>
    public int BodyLineOffset;

    /// <summary>
    /// True when the view was declared with a trailing <c>WITH CHECK
    /// OPTION</c>. Parsed and surfaced through
    /// <c>sys.views.with_check_option</c> /
    /// <c>INFORMATION_SCHEMA.VIEWS.CHECK_OPTION</c>; enforced at INSERT /
    /// UPDATE time via <see cref="CheckOptionCheck"/> (Msg 550 on
    /// violation).
    /// </summary>
    public readonly bool WithCheckOption = withCheckOption;

    /// <summary>
    /// True when the view was declared <c>WITH SCHEMABINDING</c>. Surfaced
    /// through <c>sys.sql_modules.is_schema_bound</c> and
    /// <c>OBJECTPROPERTY(id, 'IsSchemaBound')</c>, and required before a view
    /// can carry an index (a non-schema-bound view raises Msg 1939 at
    /// CREATE INDEX). Set, it also enrolls the body's references in the
    /// dependency gate — dropping or altering anything the body names is
    /// refused (see <see cref="SchemaBinding"/>).
    /// </summary>
    public readonly bool IsSchemaBound = isSchemaBound;

    /// <summary>
    /// True when the view was declared <c>WITH VIEW_METADATA</c>, surfaced as
    /// <c>sys.views.has_opaque_metadata</c> (probed 2026-10-04 against SQL
    /// Server 2025).
    /// </summary>
    public bool HasViewMetadata;

    /// <summary>
    /// Unique-clustered (and any secondary) indexes declared on this view via
    /// <c>CREATE INDEX ON &lt;view&gt;</c> — an indexed (materialized) view.
    /// Reuses <see cref="Storage.Index"/>: a view index's key / include
    /// ordinals are <b>view OUTPUT-column</b> ordinals (the view row bytes are
    /// encoded in <see cref="OutputColumns"/> order, so
    /// <see cref="Storage.IndexKeyColumn.StorageOrdinal"/> ==
    /// <see cref="Storage.IndexKeyColumn.ColumnOrdinal"/> == the output
    /// ordinal). Empty for an ordinary view. Surfaced through
    /// <c>sys.indexes</c> / <c>sys.index_columns</c> / <c>sys.stats</c>;
    /// UNIQUE entries drive live DML uniqueness enforcement (Msg 2601) as base
    /// rows change under the view.
    /// </summary>
    public readonly CopyOnWriteList<Storage.Index> Indexes = [];

    /// <summary>
    /// Base <see cref="HeapTable"/>s the body references, collected the first
    /// time an index is created on this view. Used only to wire each base
    /// table's <see cref="HeapTable.DependentIndexedViews"/> so a base-table
    /// INSERT / UPDATE re-validates this view's unique indexes. Empty for an
    /// ordinary (unindexed) view.
    /// </summary>
    public HeapTable[] ReferencedBaseTables = [];

    /// <summary>
    /// The names of each base table's columns the body of an indexed view
    /// reads, wherever in it, none a schema-bound body lets go of: a write that
    /// touches no other leaves the view alone.
    /// </summary>
    public readonly Dictionary<HeapTable, string[]> ReadBaseColumns = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether the body of an indexed view groups its rows, so that taking one from a base table can change another's values rather than only take rows out.</summary>
    public bool GroupsRows;

    /// <summary>The keys of the view's unique indexes that open transactions have given it or taken away.</summary>
    public readonly System.Collections.Concurrent.ConcurrentDictionary<(Storage.Index Index, Parser.SqlValueKey Key), IndexedViewKeyLock> KeyLocks = new();

    /// <summary>Held in IX by whoever holds a key of <see cref="KeyLocks"/>, and in X by a statement in place of very many.</summary>
    public readonly LockResource KeysLock = new() { GuardsViewKeys = true };

    /// <summary>
    /// The <c>(index_id, type, name, index)</c> rows this indexed view projects
    /// into <c>sys.indexes</c> — the view analog of
    /// <see cref="HeapTable.IndexIdentities"/>. A view is never a heap (no
    /// synthetic index_id-0 row): the clustered index takes index_id 1, every
    /// other index takes 2..N in object-id (creation) order. Empty for an
    /// ordinary view (ordinary views carry no <c>sys.indexes</c> rows —
    /// probe-confirmed).
    /// </summary>
    public List<IndexIdentity> IndexIdentities()
    {
        if (this.Indexes.IsEmpty)
            return [];
        var ordered = new List<Storage.Index>(this.Indexes);
        ordered.Sort(static (a, b) => a.ObjectId.CompareTo(b.ObjectId));
        var clusteredIndex = ordered.FindIndex(static ix => ix.IsClustered);
        var result = new List<IndexIdentity>(ordered.Count);
        if (clusteredIndex >= 0)
            result.Add(new IndexIdentity(1, 1, ordered[clusteredIndex].Name, null, ordered[clusteredIndex]));
        var nextId = 2;
        for (var i = 0; i < ordered.Count; i++)
        {
            if (i == clusteredIndex)
                continue;
            result.Add(new IndexIdentity(nextId++, 2, ordered[i].Name, null, ordered[i]));
        }
        return result;
    }

    /// <summary>
    /// Resolved underlying heap table that DML through this view writes to,
    /// or null when the view is not updatable. Updatable shapes: single FROM
    /// source (a heap table OR another updatable view, walked transitively
    /// to a heap), no DISTINCT / aggregates / GROUP BY / HAVING / JOIN /
    /// set-op / window functions. A non-null value here means DML can
    /// proceed at the column-modifiability level
    /// (<see cref="BaseColumnOrdinals"/>); null routes to
    /// <see cref="RejectionReason"/> → Msg 4403 / 4405.
    /// </summary>
    public HeapTable? BaseTable = baseTable;

    /// <summary>
    /// For a join view standing for the one table a statement writes
    /// (<see cref="WritingOnly"/>), the source of each unstored join body its
    /// rows come from that the write goes through; null for any other view.
    /// </summary>
    public HashSet<Parser.FromSource>? WrittenSources;

    /// <summary><see cref="WrittenSources"/> of the stored join views under it, each by its place in the body's <c>FROM</c>.</summary>
    public Dictionary<View, int>? WrittenViews;

    /// <summary>
    /// Per-output-column mapping to <see cref="BaseTable"/>'s
    /// <see cref="HeapTable.Columns"/> ordinal, or <c>-1</c> when the view
    /// projection at that index is a derived expression (arithmetic /
    /// function / literal, etc.). Touching a <c>-1</c> column in an INSERT
    /// or UPDATE SET list raises <strong>Msg 4406</strong>. Empty when
    /// <see cref="BaseTable"/> is null. Computed by composing per-level
    /// projection maps up the view-on-view chain.
    /// </summary>
    public int[] BaseColumnOrdinals = baseColumnOrdinals;

    /// <summary>
    /// Non-<see cref="ViewUpdatabilityRejection.None"/> reason explaining
    /// why <see cref="BaseTable"/> is null. Drives error number selection
    /// at the DML site: <c>Aggregate</c> / <c>Distinct</c> / <c>GroupBy</c>
    /// → Msg 4403; <c>MultipleSources</c> → Msg 4405; <c>UnsupportedShape</c>
    /// → Msg 4403 (closest available message).
    /// </summary>
    public ViewUpdatabilityRejection RejectionReason = rejectionReason;

    /// <summary>
    /// For a view refused as an aggregate / DISTINCT / GROUP BY shape (or one
    /// over such a view), which output columns are derived — anything but a
    /// bare column reference, or a reference to an underlying view's derived
    /// column. Real refuses a write naming one of these with Msg 4406 and a
    /// write naming only plain columns with Msg 4403 (probed 2026-09-25 against
    /// SQL Server 2025). Null for every other view.
    /// </summary>
    public bool[]? DerivedOutputColumns;

    /// <summary>
    /// For a view whose columns a <c>UNION</c> in a view it reads derives, the
    /// stored view whose body that <c>UNION</c> is, which real's Msg 4406 names
    /// bare in place of the view written (probed 2026-10-01 against SQL Server
    /// 2025: an UPDATE through <c>SELECT * FROM vun</c> names <c>vun</c>); null
    /// when the <c>UNION</c> is the view's own body, or a CTE's, which names
    /// the target as written.
    /// </summary>
    public string? UnionOwnerName;

    /// <summary>
    /// For a view whose body is a <c>UNION</c>, or reads one through a view,
    /// whether the union's first branch reads several sources: a <c>DELETE</c>
    /// through it is then Msg 4405 rather than 4426, as through a join view
    /// (probed 2026-10-01 against SQL Server 2025; a later branch's join, and
    /// a <c>MERGE</c>'s delete, leave it 4426).
    /// </summary>
    public bool UnionLeadsWithJoin;

    /// <summary>
    /// The body (or a view it reads) limits its rows with <c>TOP</c> /
    /// <c>OFFSET</c>. Real writes through such a view to the rows the limit
    /// yields, so an <c>UPDATE</c> / <c>DELETE</c> / <c>MERGE</c> through it
    /// runs the body once and writes the base rows its output rows came from;
    /// a positioned write (<c>WHERE CURRENT OF</c>) names its row, and an
    /// <c>INSERT</c>, which the limit doesn't reach, goes through.
    /// </summary>
    public bool IsRowLimited;

    /// <summary>
    /// The hidden graph columns the catalog lists after <see cref="OutputColumns"/>
    /// for a view over one node or edge table; empty for every other view.
    /// </summary>
    public HeapColumn[] HiddenGraphColumns = [];

    /// <summary>The columns the catalog lists for the view: its own, then its hidden graph ones.</summary>
    public HeapColumn[] CatalogColumns() =>
        this.HiddenGraphColumns.Length == 0 ? this.OutputColumns : [.. this.OutputColumns, .. this.HiddenGraphColumns];

    /// <summary>
    /// The body (or a view it reads) projects a window function. An
    /// <c>UPDATE</c> / <c>DELETE</c> / <c>MERGE</c> through it runs the body
    /// once and writes to the base rows its output rows came from, reading the
    /// window columns off them.
    /// </summary>
    public bool IsWindowed;

    /// <summary>
    /// The body's per-call-varying projection columns
    /// (<see cref="Parser.Selection.VolatileColumns"/>), settled at CREATE —
    /// the body itself isn't parsed until a reference executes, and a reader
    /// joining to the view re-draws them per output row.
    /// </summary>
    public Parser.VolatileProjection? VolatileColumns;

    /// <summary>
    /// The view this single-source updatable view reads, when its one source is
    /// a view rather than a table; the ownership chain compares owners one
    /// link at a time down this list.
    /// </summary>
    public View? UpstreamView;

    /// <summary>
    /// The view this view reads as its one source, whether a write could go
    /// through that one or not: the way down to an <c>INSTEAD OF</c> trigger,
    /// which stands most often on a view that isn't updatable.
    /// </summary>
    public View? SourceView;

    /// <summary>Each output column's ordinal (0-based) in <see cref="UpstreamView"/>'s output, or <c>-1</c> for a derived column.</summary>
    public int[] UpstreamColumnOrdinals = [];

    /// <summary>
    /// Whether the body reads towards <see cref="BaseTable"/> with a
    /// <c>READPAST</c> hint, at this level or one below, so that a write through
    /// it passes rows other sessions have locked.
    /// </summary>
    public bool ReadsPastLocks;

    /// <summary>
    /// The lock hints the body reads towards <see cref="BaseTable"/> under, at
    /// this level and those below, which count beside a write's own on the
    /// level it is made at (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    public Selection.TableHintInfo TargetHints;

    /// <summary>The inline function a write names as its target, on the unstored view its call is; null for any other.</summary>
    public UserDefinedFunction? CalledFunction;

    /// <summary>Whether that hint is on the source that reads <see cref="BaseTable"/> itself.</summary>
    public bool BodyReadsPast;

    /// <summary>The parsed body of a CTE or derived table, which has no stored text to re-parse; null for a stored view.</summary>
    public Parser.Selection? UnstoredBody;

    /// <summary>For a join view standing for one table (<see cref="WritingOnly"/>), the body the write runs, whether the view is stored or not.</summary>
    public Parser.Selection? WrittenBody;

    /// <summary>
    /// The <c>WHERE</c> conjuncts of <see cref="UnstoredBody"/> when it reads
    /// <see cref="BaseTable"/> directly, row by row (no <c>TOP</c>, window or
    /// correlation): a write through it seeks the table on them beside its
    /// own <c>WHERE</c>, as every row it reaches passes them. Null otherwise.
    /// </summary>
    public Parser.BooleanExpression[]? SeekExcluders;

    /// <summary>
    /// The partitioned view a write through this view reaches — the view
    /// itself when it is one: a stored <c>UNION ALL</c> view each of whose
    /// branches reads one table plainly, or a single-source level over one,
    /// whose <see cref="BaseColumnOrdinals"/>, <see cref="VisibilityCheck"/>
    /// and <see cref="CheckOptionCheck"/> then index that view's columns.
    /// Whether the members qualify is settled at each write, since their
    /// constraints may change; see <c>Simulation.PartitionedView.cs</c>.
    /// </summary>
    public View? PartitionedBase;

    /// <summary>
    /// The unstored view a derived table is to a write: as a joined write's
    /// target it is refused with real's derived-table messages (Msg 4417 /
    /// 4418 / 4420 / 4421) where a view or CTE takes Msg 4426 / 4403 / 4405 /
    /// 4406 — save a <c>DELETE</c> through one over a join, which is Msg 4405
    /// either way (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    public bool IsDerivedTable;

    /// <summary>
    /// An <c>APPLY</c>'s correlated body as a joined write's target: its rows
    /// change with the left side's row, so the write reads them as the join
    /// runs the body rather than once up front.
    /// </summary>
    public bool IsCorrelated;

    /// <summary>
    /// True when the body reads several FROM sources but is otherwise
    /// DML-eligible (no DISTINCT / aggregate / GROUP BY / HAVING / window /
    /// set op). <see cref="BaseTable"/> is null and
    /// <see cref="RejectionReason"/> is
    /// <see cref="ViewUpdatabilityRejection.MultipleSources"/> either way —
    /// real refuses INSERT and DELETE through such a view whatever they
    /// touch — but an UPDATE whose SET list lands entirely in one of the
    /// sources is accepted, and this flag is what routes it to the
    /// join-view path instead of Msg 4405.
    /// </summary>
    public bool IsJoinUpdatable = isJoinUpdatable;

    /// <summary>
    /// Pre-bound closure that evaluates the AND of every WHERE clause up
    /// the view-on-view chain against a base-table row's
    /// <see cref="SqlValue"/> array (indexed by
    /// <see cref="HeapTable.Columns"/> ordinal). Returns <c>true</c> iff
    /// the row is visible through this view. Null when the view isn't
    /// updatable. UPDATE / DELETE call this to filter the heap scan;
    /// INSERT doesn't (real SQL Server passes through the view's WHERE
    /// unless <c>WITH CHECK OPTION</c> is set — that's
    /// <see cref="CheckOptionCheck"/>).
    /// </summary>
    public Func<SqlValue[], BatchContext, bool>? VisibilityCheck = visibilityCheck;

    /// <summary>
    /// Pre-bound closure that returns <c>true</c> iff a base-table row
    /// satisfies every <c>WITH CHECK OPTION</c>-bearing WHERE up the chain.
    /// Null when no level in the chain has <c>WITH CHECK OPTION</c> set.
    /// INSERT and UPDATE through the view call this on each post-mutation
    /// row; a <c>false</c> raises <strong>Msg 550</strong>. Distinct from
    /// <see cref="VisibilityCheck"/> because real SQL Server only enforces
    /// CHECK OPTION post-write: a view with WHERE but without WITH CHECK
    /// OPTION freely accepts INSERTs that produce rows outside its WHERE,
    /// and UPDATEs that move rows out of view (probe-confirmed).
    /// </summary>
    public Func<SqlValue[], BatchContext, bool>? CheckOptionCheck = checkOptionCheck;

    /// <summary>
    /// This join view as the one table a statement writes through it,
    /// <paramref name="table"/>, whose columns <paramref name="ordinals"/>
    /// gives its own by: each other column is the row's that
    /// <paramref name="body"/> yielded.
    /// </summary>
    public View WritingOnly(HeapTable table, int[] ordinals, Parser.Selection body, HeapColumn[] outputColumns)
    {
        var target = (View)this.MemberwiseClone();
        target.BaseTable = table;
        target.BaseColumnOrdinals = ordinals;
        target.OutputColumns = outputColumns;
        target.WrittenBody = body;
        target.RejectionReason = ViewUpdatabilityRejection.None;
        target.IsJoinUpdatable = false;
        target.VisibilityCheck = null;
        target.CheckOptionCheck = null;
        target.DerivedOutputColumns = Array.ConvertAll(ordinals, static ordinal => ordinal < 0);
        target.UpstreamView = null;
        target.SourceView = null;
        target.SeekExcluders = null;
        target.WrittenSources = new(ReferenceEqualityComparer.Instance);
        target.WrittenViews = new(ReferenceEqualityComparer.Instance);
        return target;
    }
}
