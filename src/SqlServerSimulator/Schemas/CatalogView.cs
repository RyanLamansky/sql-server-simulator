using System.Collections.Concurrent;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// A virtual table in the <c>sys</c> schema — backs <c>sys.tables</c>,
/// <c>sys.objects</c>, <c>sys.schemas</c>, etc. Unlike a <see cref="HeapTable"/>,
/// a catalog view has no persistent storage: its rows are projected from
/// live <see cref="Database"/> / <see cref="Schema"/> / <see cref="HeapTable"/>
/// metadata at query time. A fresh row sequence materializes on every
/// SELECT, so changes made earlier in the same batch (CREATE TABLE,
/// CREATE SCHEMA, DROP TABLE, etc.) appear immediately in the next read.
/// </summary>
/// <remarks>
/// <para>
/// Registered process-wide in <see cref="Simulation.CatalogViews"/> and
/// looked up by leaf name when a FROM clause resolves a <c>sys.&lt;view&gt;</c>
/// reference. The simulator only recognizes the leaf names registered here;
/// other <c>sys.*</c> names raise Msg 208 — same as a missing user table.
/// </para>
/// <para>
/// The row generator produces <see cref="SqlValue"/> arrays in column order
/// (matching <see cref="Columns"/>). The FROM-source wiring encodes each
/// row into bytes via <see cref="RowEncoder"/> on iteration; the byte
/// representation is never cached, so the view stays in sync with live
/// metadata without bookkeeping.
/// </para>
/// </remarks>
internal sealed class CatalogView(
    string name,
    HeapColumn[] columns,
    Func<BatchContext, Database, IEnumerable<SqlValue[]>> rowGenerator,
    bool masterScoped = false,
    Func<BatchContext, Database, CatalogFilter, IEnumerable<SqlValue[]>>? filteredRowGenerator = null,
    string[]? pushdownColumns = null)
{
    public readonly string Name = name;

    /// <summary>
    /// When true, this view resolves only when the reference lands in the
    /// <c>master</c> database — the <c>master.dbo.spt_values</c> compatibility
    /// table lives solely in <c>master</c>, so unqualified / <c>dbo.</c>-qualified
    /// forms bind only while <c>master</c> is the current (or 3-part-qualified)
    /// database. Enforced in <see cref="Parser.BatchContext.TryResolveCatalogView"/>.
    /// Every <c>sys.*</c> / <c>INFORMATION_SCHEMA.*</c> view is server-wide, so
    /// this defaults false.
    /// </summary>
    public readonly bool MasterScoped = masterScoped;

    /// <summary>
    /// True for a view whose definition on real carries a join hint, so a
    /// statement reading it earns Msg 8625 as an inline join hint does —
    /// <c>sys.column_store_row_groups</c> and
    /// <c>sys.dm_db_xtp_table_memory_stats</c> among the views modeled here
    /// (a sweep of every <c>sys</c> view, 2026-10-06 against SQL Server 2025).
    /// </summary>
    public bool EnforcesJoinOrder;

    /// <summary>
    /// True for a table real ships in the <c>sys</c> schema rather than a
    /// view — <c>sys.trace_xe_action_map</c> and
    /// <c>sys.trace_xe_event_map</c>, type <c>U</c> with a clustered index
    /// (probed 2026-10-19 against SQL Server 2025) — which the catalog lists
    /// as a table while its rows are read as any catalog view's.
    /// </summary>
    public bool IsTable;

    /// <summary>
    /// The <c>object_id</c> <c>OBJECT_ID('sys.&lt;view&gt;')</c> surfaces: real's
    /// fixed id from <see cref="CatalogViewObjectIds"/>, assigned by key once the
    /// registry is built (<c>OBJECT_ID('sys.objects')</c> is −385). A view real
    /// lacks keeps a 32-bit FNV-1a hash of its leaf name forced negative,
    /// stable across runs and disjoint from the positive ids user objects
    /// allocate.
    /// </summary>
    public int ObjectId = ComputeObjectId(name);

    private static int ComputeObjectId(string leafName)
    {
        var hash = Simulation.Fnv1a32.Initial;
        hash.Mix(leafName);
        return (int)(hash.Value | 0x8000_0000);
    }

    public readonly HeapColumn[] Columns = Array.ConvertAll(columns, SizedColumn);

    /// <summary>
    /// Per column, whether real's definition of the view computes it, so a
    /// result reading it carries <c>fComputed</c> (from
    /// <c>CatalogViewComputedColumns.tsv</c>, captured 2026-10-17 against SQL
    /// Server 2025); null when none is.
    /// </summary>
    public bool[]? ComputedColumns;

    /// <summary>
    /// Per column, whether it takes the collation of the database the view is
    /// read in rather than the server's — a database-scoped view's name and
    /// text columns, where a server-scoped view's and a fixed-collation
    /// column keep theirs (from <c>CatalogViewDatabaseCollatedColumns.tsv</c>,
    /// captured 2026-10-18 against SQL Server 2025 in a
    /// <c>Latin1_General_CS_AS</c> database); null when none does.
    /// </summary>
    public bool[]? DatabaseCollatedColumns;

    /// <summary><see cref="Columns"/> as read in each database collation other than the declared one.</summary>
    private readonly ConcurrentDictionary<Collation, HeapColumn[]> collatedColumns = new();

    /// <summary>
    /// <see cref="Columns"/> as the view reads in <paramref name="database"/>:
    /// each of <see cref="DatabaseCollatedColumns"/> in the database's
    /// collation, at the column's own rank, so a comparison with a user
    /// column of the database's collation resolves and one with another
    /// collation is Msg 468, as on real.
    /// </summary>
    public HeapColumn[] ColumnsIn(Database database)
    {
        var collation = database.Collation;
        if (this.DatabaseCollatedColumns is not { } collated || ReferenceEquals(collation, Collation.Baseline))
            return this.Columns;
        return this.collatedColumns.GetOrAdd(collation, (collation, state) =>
        {
            var (columns, flags) = state;
            var result = (HeapColumn[])columns.Clone();
            for (var i = 0; i < result.Length; i++)
            {
                if (flags[i] && result[i].Type.Collation is not null)
                    result[i] = result[i].WithType(result[i].Type.WithCollation(collation, result[i].Type.Coercibility));
            }
            return result;
        }, (this.Columns, collated));
    }

    /// <summary>
    /// The ordinals declared <c>sysname</c> or another <c>nvarchar</c>, whose
    /// generators may produce either: real types each view's name columns
    /// one way or the other (probed 2026-09-26 against SQL Server 2025), and
    /// <see cref="Conform"/> settles the value on the declaration.
    /// </summary>
    private int[]? nameOrdinals;

    /// <summary>
    /// <paramref name="values"/> with every name column's value carrying its
    /// declared type — a <c>sysname</c> value in a column declared
    /// <c>nvarchar</c>, or the reverse, re-typed in place — so the row encoder,
    /// which refuses a type mismatch, takes it. <paramref name="columns"/> is
    /// what <see cref="ColumnsIn"/> answered for the database read.
    /// </summary>
    public SqlValue[] Conform(SqlValue[] values, HeapColumn[] columns)
    {
        this.nameOrdinals ??= [.. Enumerable.Range(0, this.Columns.Length)
            .Where(i => this.Columns[i].Type is SystemNameSqlType or NVarcharSqlType)];
        foreach (var ordinal in this.nameOrdinals)
        {
            var declared = columns[ordinal].Type;
            if (ordinal < values.Length
                && !ReferenceEquals(values[ordinal].Type, declared)
                && values[ordinal].Type is SystemNameSqlType or NVarcharSqlType
                && (values[ordinal].Type is SystemNameSqlType) != (declared is SystemNameSqlType))
            {
                values[ordinal] = values[ordinal].WithType(declared);
            }
        }
        return values;
    }

    /// <summary>
    /// Row generator. The <see cref="Database"/> parameter is the database
    /// the view was scoped to — for an unqualified or 2-part reference
    /// (<c>sys.tables</c>) it's the connection's
    /// <see cref="SimulatedDbConnection.CurrentDatabase"/>; for a 3-part
    /// reference (<c>WideWorldImporters.sys.tables</c>) it's whichever
    /// <see cref="Database"/> the qualifier resolved to in
    /// <see cref="Simulation.Databases"/>. Enumerators must read from this
    /// parameter rather than <c>batch.CurrentDatabase</c> so cross-database
    /// catalog inspection lands correctly.
    /// </summary>
    public readonly Func<BatchContext, Database, IEnumerable<SqlValue[]>> RowGenerator = rowGenerator;

    /// <summary>
    /// Predicate-pushdown row generator. Non-null only for pushdown-aware views;
    /// the extra <see cref="CatalogFilter"/> carries a resolved WHERE-equality key
    /// (<c>object_id</c> / <c>major_id</c>) so the generator can enumerate only
    /// the matching object(s) instead of materializing every row. Purely an
    /// optimization — the enclosing SELECT keeps applying the full WHERE as a
    /// residual filter, so this generator may over-produce but must never drop a
    /// row the predicate keeps. Null when the view can't exploit a pushed key, in
    /// which case <see cref="RowGenerator"/> always runs.
    /// </summary>
    public readonly Func<BatchContext, Database, CatalogFilter, IEnumerable<SqlValue[]>>? FilteredRowGenerator = filteredRowGenerator;

    /// <summary>
    /// The view-column names a WHERE equality can push into
    /// <see cref="FilteredRowGenerator"/> (e.g. <c>["object_id"]</c>); null when
    /// the view isn't pushdown-aware. The pushdown detector matches a top-level
    /// AND-conjunct <c>&lt;col&gt; = &lt;row-independent comparand&gt;</c> against
    /// this set. Non-null exactly when <see cref="FilteredRowGenerator"/> is.
    /// </summary>
    public readonly string[]? PushdownColumns = pushdownColumns;

    /// <summary>
    /// How a restricted principal's metadata-visibility filter reads this view's
    /// governing object per row; <see langword="null"/> for views that aren't
    /// object-scoped (always fully visible to everyone, e.g. <c>sys.schemas</c> /
    /// <c>sys.types</c> / the principal / permission views). Set once at
    /// registration by <c>BuiltInResources</c>. A <c>dbo</c> or full-visibility
    /// session never consults it — the filter short-circuits on the session
    /// principal first.
    /// </summary>
    internal MetadataVisibilityKey? MetadataKey;

    /// <summary>
    /// Whether this view lists the database's objects, their modules,
    /// columns or parameters — rows real reads from the catalog rows a
    /// definition change locks, so a read of one waits on another
    /// transaction's uncommitted change it meets (see
    /// <see cref="BatchContext.AwaitCatalogDefinitions"/>). Set once at
    /// registration by <c>BuiltInResources</c>, alongside
    /// <see cref="MetadataKey"/>.
    /// </summary>
    internal bool ListsObjects;

    /// <summary>
    /// The lists of principals, memberships or permissions this view reads,
    /// whose rows another transaction's uncommitted change to one holds as
    /// <see cref="ListsObjects"/>' does; empty for a view of anything else.
    /// Those of the server where <see cref="ListsServerSecurity"/> is set.
    /// </summary>
    internal SecurityLockKey[] ListsSecurity = [];

    internal bool ListsServerSecurity;

    /// <summary>
    /// How a restricted session's server-state gate treats this DMV;
    /// <see langword="null"/> for every non-DMV view and the three ungated DMVs
    /// (<c>sys.dm_os_host_info</c> / <c>sys.fn_helpcollations</c> /
    /// <c>sys.dm_db_xtp_table_memory_stats</c>). Set once at registration by
    /// <c>BuiltInResources</c>. A <c>dbo</c> / sysadmin session never consults it —
    /// the gate short-circuits on <see cref="SessionSecurityContext.EffectiveIsDbo"/>
    /// first, so existing in-process DMV reads pay one bool read.
    /// </summary>
    internal DmvGateKind? DmvGate;

    /// <summary>
    /// Whether this view's rows are fixed for the duration of one statement,
    /// which lets a correlated body that re-reads it be served one
    /// materialization instead of regenerating the whole view per outer row —
    /// see <c>Selection.ForCatalogView</c>. True for the metadata views, whose
    /// content is a pure function of schema and session identity, neither of
    /// which a statement can change while it runs. False for the dynamic
    /// management views, which report live runtime state — locks held,
    /// sessions connected, page counts — that a statement moves as it
    /// executes, so a read of one has to see the state as it stands.
    /// Keyed off the <c>dm_</c> prefix rather than <see cref="DmvGate"/>:
    /// that field is null for the three ungated DMVs too, and it is assigned
    /// after construction.
    /// </summary>
    public readonly bool StableWithinStatement = !name.StartsWith("dm_", StringComparison.Ordinal);

    /// <summary>
    /// Whether <see cref="CatalogRowCache"/> may keep this view's rows across
    /// statements — true only for views projecting nothing but schema metadata
    /// whose every change invalidates the cache. Set once at registration by
    /// <c>BuiltInResources</c>.
    /// </summary>
    internal bool Cacheable;

    /// <summary>
    /// For a <see cref="Cacheable"/> view, the columns a pushed-down equality
    /// may seek on, best first; null otherwise. Set alongside
    /// <see cref="Cacheable"/>.
    /// </summary>
    internal string[]? SeekColumns;

    /// <summary>
    /// For a <see cref="Cacheable"/> view with a column ordinary DML moves, the
    /// state that column projects, read cheaply from the database; a cached
    /// rowset stamped with a different value is regenerated. Null for a view
    /// whose rows only DDL changes.
    /// </summary>
    internal Func<Database, Int128[]>? LiveStamp;

    /// <summary>
    /// This view with <paramref name="extras"/> declared after its own
    /// columns, each carrying the same value on every row — the columns real
    /// lists that answer alike for every object the simulator can hold.
    /// </summary>
    public CatalogView WithConstantColumns((HeapColumn Column, SqlValue Value)[] extras)
    {
        HeapColumn[] columns = [.. this.Columns, .. extras.Select(extra => extra.Column)];
        var values = Array.ConvertAll(extras, extra => extra.Value);
        var generator = this.RowGenerator;
        var filtered = this.FilteredRowGenerator;
        return new CatalogView(
            this.Name,
            columns,
            (batch, database) => generator(batch, database).Select(row => (SqlValue[])[.. row, .. values]),
            this.MasterScoped,
            filtered is null ? null : (batch, database, filter) => filtered(batch, database, filter).Select(row => (SqlValue[])[.. row, .. values]),
            this.PushdownColumns);
    }

    /// <summary>
    /// This view with its columns presented in <paramref name="order"/>, each
    /// generated row permuted to match; a column the order doesn't name keeps
    /// its relative place after the named ones. Raises when the order names a
    /// column the view lacks, so a renamed declaration can't silently fall
    /// out of it.
    /// </summary>
    public CatalogView InColumnOrder(string[] order)
    {
        var positions = new int[this.Columns.Length];
        var used = new bool[this.Columns.Length];
        var next = 0;
        foreach (var name in order)
        {
            var ordinal = Array.FindIndex(this.Columns, column => BuiltInToken.Equals(column.Name, name));
            if (ordinal < 0)
                throw new InvalidOperationException($"Catalog view {this.Name} has no column {name}.");
            positions[next++] = ordinal;
            used[ordinal] = true;
        }
        for (var i = 0; i < used.Length; i++)
        {
            if (!used[i])
                positions[next++] = i;
        }

        var columns = Array.ConvertAll(positions, ordinal => this.Columns[ordinal]);
        var generator = this.RowGenerator;
        var filtered = this.FilteredRowGenerator;
        return new CatalogView(
            this.Name,
            columns,
            (batch, database) => generator(batch, database).Select(row => Permute(row, positions)),
            this.MasterScoped,
            filtered is null ? null : (batch, database, filter) => filtered(batch, database, filter).Select(row => Permute(row, positions)),
            this.PushdownColumns);
    }

    /// <summary>
    /// A column declared with an unsized string or binary type and a separate
    /// length, retyped to that length — the type every metadata surface
    /// (<c>sp_describe_first_result_set</c>, TDS COLMETADATA, the result type
    /// of an expression over the column) reads, as real types
    /// <c>INFORMATION_SCHEMA.COLUMNS.COLUMN_DEFAULT</c> <c>nvarchar(4000)</c>.
    /// </summary>
    private static HeapColumn SizedColumn(HeapColumn column)
    {
        if (column.Computed is not null)
            return column;
        var length = column.MaxLength is > 0 or SqlType.MaxLengthSentinel ? column.MaxLength.Value : 0;
        // A column's collation is its own, one declared with a type's default
        // among them, so it meets another column's as any column's does
        // (probed 2027-01-01 against SQL Server 2025 for the definition columns).
        var sized = column.Type switch
        {
            VarcharSqlType varchar when (varchar.length == 0 && length != 0) || varchar.Coercibility == Coercibility.CoercibleDefault =>
                (SqlType)VarcharSqlType.Get(varchar.length == 0 ? length : varchar.length, varchar.Collation, Ranked(varchar.Coercibility)),
            NVarcharSqlType nvarchar when (nvarchar.length == 0 && length != 0) || nvarchar.Coercibility == Coercibility.CoercibleDefault =>
                NVarcharSqlType.Get(nvarchar.length == 0 ? length : nvarchar.length, nvarchar.Collation, Ranked(nvarchar.Coercibility)),
            VarbinarySqlType { length: 0 } when length != 0 => VarbinarySqlType.Get(length),
            _ => null,
        };
        return sized is null
            ? column
            : new HeapColumn(column.Name, sized, column.MaxLength, column.Nullable, isHidden: column.IsHidden, collation: column.Collation);

        static Coercibility Ranked(Coercibility declared) => declared == Coercibility.CoercibleDefault ? Coercibility.Implicit : declared;
    }

    private static SqlValue[] Permute(SqlValue[] row, int[] positions)
    {
        var permuted = new SqlValue[positions.Length];
        for (var i = 0; i < positions.Length; i++)
            permuted[i] = row[positions[i]];
        return permuted;
    }
}

/// <summary>
/// The server-state gate a restricted session hits when reading a modeled DMV
/// (probe-confirmed against SQL Server 2025, 2026-07-21).
/// </summary>
internal enum DmvGateKind : byte
{
    /// <summary>Server-scope DMV — needs <c>VIEW SERVER PERFORMANCE STATE</c> (covered by <c>VIEW SERVER STATE</c>); denial raises Msg 300.</summary>
    ServerState,

    /// <summary>A server-scope DMV needing <c>VIEW SERVER SECURITY STATE</c> (covered by <c>VIEW SERVER STATE</c>); denial raises Msg 300.</summary>
    ServerSecurityState,

    /// <summary><c>sys.dm_server_services</c> — opened by <c>VIEW SERVER PERFORMANCE STATE</c> or <c>VIEW SERVER SECURITY STATE</c>; denial raises Msg 300 for each.</summary>
    ServerServices,

    /// <summary>A server-scope DMV gated as <see cref="ServerState"/> whose denial raises Msg 371 instead (<c>sys.dm_exec_connections</c>).</summary>
    ServerStatePolicy,

    /// <summary>Database-scope DMV — needs <c>VIEW DATABASE PERFORMANCE STATE</c> at database scope or a covering server permission; denial raises Msg 262.</summary>
    DatabaseState,

    /// <summary><c>sys.dm_exec_sessions</c> — a restricted session without <c>VIEW SERVER STATE</c> sees only its own session row (a row filter, not a hard denial).</summary>
    SessionSelfFilter,

    /// <summary><c>sys.dm_exec_session_wait_stats</c> — a self-filter like <see cref="SessionSelfFilter"/> that <c>VIEW SERVER PERFORMANCE STATE</c> opens.</summary>
    PerformanceSelfFilter,

    /// <summary><c>sysaltfiles</c> — needs <c>CONTROL SERVER</c>; denial raises Msg 229 naming the view in <c>mssqlsystemresource</c>.</summary>
    ControlServer,

    /// <summary>The running-session Extended Events views — need <c>VIEW SERVER PERFORMANCE STATE</c>; denial raises Msg 297 state 13 alone.</summary>
    ExtendedEventsState,

    /// <summary><c>sys.traces</c> — needs <c>ALTER TRACE</c>; denial raises Msg 8189.</summary>
    AlterTrace,
}

/// <summary>
/// Locates the object a catalog-view row's metadata visibility hinges on. Either
/// object-id-keyed (<see cref="ObjectIdOrdinal"/> ≥ 0 — the <c>sys.*</c> views,
/// whose row carries the governing <c>object_id</c> / <c>parent_object_id</c>) or
/// name-keyed (<see cref="ObjectIdOrdinal"/> &lt; 0 — the <c>INFORMATION_SCHEMA</c>
/// object views, whose row carries the owning schema + object name instead of an
/// id).
/// </summary>
internal readonly struct MetadataVisibilityKey(int objectIdOrdinal, int schemaNameOrdinal, int objectNameOrdinal, int definitionOrdinal = -1, MetadataVisibilityKind kind = MetadataVisibilityKind.Object)
{
    /// <summary>What the row's governing cells name; for the non-object kinds <see cref="ObjectIdOrdinal"/> holds the principal or type id and <see cref="SchemaNameOrdinal"/> a role member's.</summary>
    public readonly MetadataVisibilityKind Kind = kind;

    public readonly int ObjectIdOrdinal = objectIdOrdinal;

    public readonly int SchemaNameOrdinal = schemaNameOrdinal;

    public readonly int ObjectNameOrdinal = objectNameOrdinal;

    /// <summary>The column carrying the object's definition text, which reads NULL to a principal that sees the row but may not see the definition; -1 for a view with none.</summary>
    public readonly int DefinitionOrdinal = definitionOrdinal;

    public bool IsNameKeyed => this.ObjectIdOrdinal < 0;
}

/// <summary>The securables a filtered catalog view's rows are governed by.</summary>
internal enum MetadataVisibilityKind : byte
{
    /// <summary>A schema object, by id or by schema and name.</summary>
    Object,

    /// <summary>A database principal, by id.</summary>
    Principal,

    /// <summary>A role membership, shown when either its role or its member is.</summary>
    RoleMember,

    /// <summary>A type, by <c>user_type_id</c>; the built-in types always show.</summary>
    Type,

    /// <summary>A module's definition, by id: the row shows when the module's definition does.</summary>
    Definition,

    /// <summary>A permission row, by grantee: the row shows when the reader is, or belongs to, the grantee.</summary>
    Grantee,

    /// <summary>A full-text catalog, by id: the row shows to its owner and to a holder of any permission on it.</summary>
    FullTextCatalog,

    /// <summary>A full-text stoplist, by id, as a catalog is.</summary>
    FullTextStoplist,

    /// <summary>An XML schema collection, by <c>xml_collection_id</c>; the built-in <c>sys</c> collection always shows.</summary>
    XmlSchemaCollection,

    /// <summary>An XML schema component, by <c>xml_component_id</c>: the row shows when its collection does.</summary>
    XmlSchemaComponent,
}

/// <summary>
/// A resolved WHERE-equality key handed to a <see cref="CatalogView.FilteredRowGenerator"/>.
/// <see cref="Column"/> names the view column being equated (matched
/// case-insensitively) and <see cref="Value"/> is the comparand evaluated once at
/// execution start. A generator ignores the filter when <see cref="Column"/> is
/// null (<see cref="None"/>) or names a column it doesn't key on. A NULL
/// <see cref="Value"/> means the predicate is <c>col = NULL</c> — UNKNOWN for
/// every row — so the generator yields nothing.
/// </summary>
internal readonly struct CatalogFilter(string? column, SqlValue value)
{
    public readonly string? Column = column;

    public readonly SqlValue Value = value;

    /// <summary>The no-pushdown sentinel — the generator enumerates everything.</summary>
    public static CatalogFilter None => default;

    /// <summary>
    /// When this filter keys on <paramref name="columnName"/> and the comparand
    /// can drive an <c>int</c> key match, reports the key via <paramref name="id"/>
    /// or sets <paramref name="matchesNothing"/> (comparand is NULL, or an integer
    /// outside <c>int</c> range that no <c>object_id</c> / <c>major_id</c> can
    /// equal — both mean the generator yields no rows). Returns false — leaving
    /// the generator to enumerate normally, so the residual WHERE decides — when
    /// the filter targets a different column (or is <see cref="None"/>), or the
    /// comparand isn't an exact integer (a decimal / string / float comparand is
    /// left to the residual filter rather than lossily narrowed). Never coerces in
    /// a way that could raise, so a pathological comparand can't turn a query the
    /// residual filter would answer into an error.
    /// </summary>
    internal bool TargetsInt(string columnName, out int id, out bool matchesNothing)
    {
        id = 0;
        matchesNothing = false;
        if (this.Column is null || !BuiltInToken.Equals(this.Column, columnName))
            return false;

        if (this.Value.IsNull)
        {
            matchesNothing = true;
            return true;
        }

        // Only exact-integer comparands drive the key match; anything else
        // (decimal / string / float) is left to the residual WHERE — the key
        // columns are int, and over-producing is safe while a lossy narrowing
        // isn't. An in-range int keys the seek; an out-of-int-range integer
        // matches no row (int key), so the generator yields nothing.
        if (!SqlType.IsIntegerCategory(this.Value.Type))
            return false;

        // Widen any integer type (tinyint/smallint/int/bigint) to bigint — always
        // lossless, never overflows — then range-check against the int key.
        var wide = this.Value.CoerceTo(SqlType.BigInt).AsInt64;
        if (wide is < int.MinValue or > int.MaxValue)
        {
            matchesNothing = true;
            return true;
        }

        id = (int)wide;
        return true;
    }
}
