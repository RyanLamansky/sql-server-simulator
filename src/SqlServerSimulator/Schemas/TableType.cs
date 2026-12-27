using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// One user-defined table type. Created via <c>CREATE TYPE schema.name AS
/// TABLE (column_list)</c>, dropped via <c>DROP TYPE [IF EXISTS] schema.name</c>,
/// consumed by <c>DECLARE @t schema.name</c> and as a <c>READONLY</c>
/// procedure parameter (the table-valued-parameter form). Lives in its
/// owning <see cref="Schema"/>'s <see cref="Schema.TableTypes"/> dict;
/// shares the object-name namespace with tables / views / functions / procs
/// (Msg 2714 on cross-kind collision) but the type-name namespace is
/// separate (Msg 219 on dup type name only).
/// </summary>
/// <remarks>
/// <para>
/// The class stores the column-list "template": the resolved
/// <see cref="HeapColumn"/>s plus the pending key / check / computed
/// specifications. Each consumer site (DECLARE @t / TVP-param binding /
/// ADO.NET Structured materialization) calls <see cref="Clone"/> to produce a
/// fresh <see cref="HeapTable"/> instance with a freshly-allocated
/// <c>object_id</c>. The constraint resolution runs per-clone so the
/// auto-generated constraint names embed the @t's name (matches probe:
/// <c>declare @t dbo.tvp_t_pk</c> produces constraint names like
/// <c>PK__#&lt;hex&gt;__&lt;cols&gt;__&lt;hash&gt;</c>, regenerated per
/// declaration).
/// </para>
/// <para>
/// Restrictions enforced at CREATE TYPE parse time (probe-confirmed against
/// SQL Server 2025): no named constraints (<c>CONSTRAINT name</c> → Msg 156),
/// no foreign keys (<c>REFERENCES</c> → Msg 156), no inline non-unique INDEX
/// clause (deferred — Msg 102 in v1; real SQL Server accepts it). All other
/// column features supported in <c>DECLARE @t TABLE</c> work identically here
/// (IDENTITY / inline + table-level PK / UNIQUE / CHECK / computed columns /
/// rowversion / DEFAULT).
/// </para>
/// <para>
/// References from procedures: <c>DROP TYPE</c> walks every procedure's
/// parameter list and raises Msg 3732 if any parameter references this type
/// (probe-confirmed wording: "Cannot drop type 'X' because it is being
/// referenced by object 'Y'").
/// </para>
/// </remarks>
internal sealed class TableType(
    Schema schema,
    string name,
    int typeTableObjectId,
    int userTypeId,
    DateTime createDate,
    HeapColumn[] columns,
    (KeyConstraintKind Kind, string? Name, int[] FullOrdinals, bool? Clustered, IndexOptions Options, bool[] Descending)[] pendingKeys,
    (string? Name, BooleanExpression Predicate, string? InlineColumn, string Definition, bool NotForReplication)[] pendingChecks,
    Simulation.PendingInlineIndex[] pendingIndexes)
    : SchemaObject(name, typeTableObjectId, schema.SchemaId, createDate)
{
    public Schema Schema = schema;

    public override string ObjectTypeCode => "TT";
    public override string ObjectTypeDescription => "TYPE_TABLE";

    /// <summary>
    /// The backing type table as the catalog describes it: the type's own
    /// PRIMARY KEY / UNIQUE / CHECK constraints and inline indexes, resolved
    /// once at CREATE TYPE under the type table's id and the <c>sys</c>
    /// schema. Each <see cref="Clone"/> resolves copies of its own; this one
    /// is never stored into.
    /// </summary>
    public HeapTable CatalogShape = null!;

    /// <summary>
    /// A memory-optimized table type (<c>WITH (MEMORY_OPTIMIZED = ON)</c>),
    /// whose variables are memory-optimized table variables: the catalog says
    /// so, and they otherwise behave as any table variable (probed 2026-10-02
    /// against SQL Server 2025: untouched by a rollback, readable under any
    /// isolation level).
    /// </summary>
    public bool IsMemoryOptimized;

    /// <summary>
    /// The backing type table's name — <c>TT_&lt;type&gt;_&lt;object_id:X8&gt;</c>,
    /// the convention real uses and <c>sys.objects</c> reports.
    /// </summary>
    public string BackingTableName => BackingTableNameOf(this.Name, this.ObjectId);

    /// <inheritdoc cref="BackingTableName"/>
    public static string BackingTableNameOf(string typeName, int objectId) => $"TT_{typeName}_{objectId:X8}";

    /// <summary>
    /// Per-database <c>user_type_id</c> (allocated via
    /// <see cref="Database.AllocateUserTypeId"/>, starting at 256 to avoid
    /// the system-type id range 0–255). Surfaces in
    /// <c>sys.types.user_type_id</c> and <c>sys.table_types.user_type_id</c>.
    /// Distinct from the inherited <see cref="SchemaObject.ObjectId"/>
    /// (which surfaces as <c>sys.table_types.type_table_object_id</c>).
    /// </summary>
    public readonly int UserTypeId = userTypeId;

    /// <summary>
    /// Resolved column shape captured at CREATE TYPE time.
    /// </summary>
    public readonly HeapColumn[] Columns = columns;

    /// <summary>
    /// Pending key (PRIMARY KEY / UNIQUE) specs captured at CREATE TYPE
    /// time. Resolved (via <c>ResolveKeyConstraints</c>) per <see cref="Clone"/>
    /// so each clone gets a fresh constraint-name hash embedding the target
    /// <c>@t</c> name — matching probe: declaring two <c>@t</c> variables of
    /// the same type produces two distinct constraint-name hashes.
    /// </summary>
    public readonly (KeyConstraintKind Kind, string? Name, int[] FullOrdinals, bool? Clustered, IndexOptions Options, bool[] Descending)[] PendingKeys = pendingKeys;

    /// <summary>
    /// Pending CHECK specs captured at CREATE TYPE time. Resolved per clone
    /// (same rationale as <see cref="PendingKeys"/>).
    /// </summary>
    public readonly (string? Name, BooleanExpression Predicate, string? InlineColumn, string Definition, bool NotForReplication)[] PendingChecks = pendingChecks;

    /// <summary>
    /// Inline <c>INDEX</c> clauses captured at CREATE TYPE time, built afresh
    /// on each <see cref="Clone"/> so a unique one holds per <c>@t</c>.
    /// </summary>
    public readonly Simulation.PendingInlineIndex[] PendingIndexes = pendingIndexes;

    /// <summary>
    /// Materializes a fresh <see cref="HeapTable"/> for one <c>DECLARE @t
    /// MyType</c> / TVP-parameter / Structured-ADO.NET binding. The resulting
    /// table carries <see cref="HeapTable.IsTableVariable"/> = true so DML
    /// routes through the non-transactional / per-statement undo log path
    /// (same as inline-form <c>@t TABLE</c>). Each call allocates a fresh
    /// <c>object_id</c> and regenerates constraint names embedding
    /// <paramref name="fullName"/>; the column shape is shared by reference
    /// (immutable post-CREATE TYPE), an identity column's apart.
    /// </summary>
    public HeapTable Clone(string fullName, BatchContext batch, bool isTableValuedParameter = false)
    {
        // Real names a typed table variable's constraints, and the table in
        // Msg 2628, by its name inside tempdb, as for DECLARE @t TABLE
        // (probed 2026-09-28 against SQL Server 2025).
        var (objectId, internalName) = batch.Connection.Simulation.AllocateTableVariableIdentity();
        // Each variable's identity counts from its seed.
        var columns = Array.Exists(this.Columns, static column => column.Identity is not null)
            ? Array.ConvertAll(this.Columns, static column => column.WithFreshIdentity())
            : this.Columns;
        var table = new HeapTable(
            fullName,
            columns,
            objectId,
            schemaId: Database.DboSchemaId,
            createDate: batch.CurrentStatement.UtcNow,
            keyConstraints: Simulation.ResolveKeyConstraints(internalName, columns, this.PendingKeys, batch.CurrentDatabase, batch.CurrentStatement.UtcNow),
            checkConstraints: Simulation.ResolveCheckConstraints(internalName, this.PendingChecks, batch.CurrentDatabase, batch.CurrentStatement.UtcNow, tempNamePadding: internalName.Length),
            isTableVariable: true,
            isTableValuedParameter: isTableValuedParameter)
        {
            InternalName = internalName,
            IsMemoryOptimized = this.IsMemoryOptimized,
            DeclaredTableType = this,
        };
        Simulation.AddInlineIndexes(batch, table, fullName, this.PendingIndexes);
        return table;
    }
}
