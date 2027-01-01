namespace SqlServerSimulator.Storage;

/// <summary>
/// Discriminator for <see cref="KeyConstraint"/>: <c>PRIMARY KEY</c> or
/// <c>UNIQUE</c>. Drives both the violation-message wording (Msg 2627
/// prints <c>"PRIMARY KEY"</c> vs <c>"UNIQUE KEY"</c>) and the auto-name
/// prefix (<c>PK__</c> vs <c>UQ__</c>).
/// </summary>
internal enum KeyConstraintKind
{
    PrimaryKey,
    Unique,
}

/// <summary>
/// One entry in <see cref="HeapTable.KeyConstraints"/>. Stores the constraint's
/// kind, its name (user-supplied or auto-generated), and the storage-ordinal
/// list of the columns participating in the key. Storage ordinals (not
/// declaration ordinals) so the enforcement loop can decode key columns
/// directly from row bytes via <see cref="RowDecoder"/>.
/// </summary>
internal sealed class KeyConstraint(KeyConstraintKind kind, string name, int[] storageOrdinals, int[] fullOrdinals, int objectId, bool isClustered, IndexOptions options, DateTime createDate, bool[]? descending = null)
{
    public readonly KeyConstraintKind Kind = kind;

    /// <summary>
    /// The <c>index_id</c> the backing index keeps for life, or 0 while none is
    /// assigned; see <see cref="HeapTable.SettleIndexIds"/>.
    /// </summary>
    public int IndexId;

    /// <summary>
    /// UTC creation timestamp — the declaring statement's frozen
    /// <c>UtcNow</c>, so a constraint declared inside <c>CREATE TABLE</c>
    /// shares the table's instant while an <c>ALTER TABLE … ADD CONSTRAINT</c>
    /// carries the later one (probe-confirmed). Surfaces in
    /// <c>sys.objects.create_date</c> and the per-family constraint catalog
    /// view's <c>create_date</c>.
    /// </summary>
    public readonly DateTime CreateDate = createDate;

    /// <summary>
    /// UTC modification timestamp — equal to <see cref="CreateDate"/> until an
    /// <c>ALTER TABLE … {NOCHECK|CHECK} CONSTRAINT</c> trust toggle or an
    /// <c>sp_rename</c> of the constraint advances it (both probe-confirmed).
    /// Surfaces in <c>sys.objects.modify_date</c> and the per-family
    /// constraint catalog view's <c>modify_date</c>.
    /// </summary>
    public DateTime ModifyDate = createDate;

    /// <summary>Mutable for sp_rename.</summary>
    public string Name = name;

    public readonly int[] StorageOrdinals = storageOrdinals;

    /// <summary>
    /// The same key columns as positions in <c>HeapTable.Columns</c>, parallel
    /// to <see cref="StorageOrdinals"/>. A <em>non-persisted computed</em> key
    /// column has no storage slot — its <see cref="StorageOrdinals"/> entry is
    /// <c>-1</c> — so this is what names it, and the enforcement paths read its
    /// value off an evaluated full row rather than out of row bytes.
    /// </summary>
    public readonly int[] FullOrdinals = fullOrdinals;

    /// <summary>
    /// True when every key column has a storage slot, which is what the seek
    /// path reads keys through. False only for a key naming a non-persisted
    /// computed column, whose enforcement scans and evaluates instead.
    /// </summary>
    public bool KeysAreStored
    {
        get
        {
            foreach (var ordinal in this.StorageOrdinals)
            {
                if (ordinal < 0)
                    return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Per-key-column <c>DESC</c> flags, parallel to
    /// <see cref="StorageOrdinals"/>; an all-ascending key may pass
    /// <c>null</c> and reads as ascending throughout.
    /// Captured from the <c>PRIMARY KEY (a DESC, b)</c> / <c>UNIQUE (…)</c>
    /// column list at CREATE TABLE and ALTER TABLE ADD CONSTRAINT, and
    /// surfaced as <c>sys.index_columns.is_descending_key</c> — the same
    /// flag <see cref="Index"/> carries on <see cref="IndexKeyColumn"/> for a
    /// CREATE INDEX key.
    /// No runtime effect: the simulator stores rows unordered, so direction
    /// is metadata a schema-diff or index-scripting tool reads.
    /// Real rejects the direction on the *inline* column-level form
    /// (<c>a int PRIMARY KEY DESC</c> → Msg 156), so only the table-level and
    /// ALTER forms ever populate this.
    /// </summary>
    private readonly bool[]? descendingFlags = descending;

    /// <summary>
    /// Whether key column <paramref name="index"/> (a position in
    /// <see cref="StorageOrdinals"/>) was declared <c>DESC</c>.
    /// </summary>
    public bool IsDescending(int index) =>
        this.descendingFlags is { } flags && (uint)index < (uint)flags.Length && flags[index];

    /// <summary>
    /// Whether this constraint's backing index is the table's clustered index.
    /// A PRIMARY KEY defaults clustered (unless declared <c>NONCLUSTERED</c>);
    /// a UNIQUE constraint defaults nonclustered (unless declared
    /// <c>CLUSTERED</c>). Drives index-id allocation in
    /// <see cref="HeapTable.IndexIdentities"/> — a clustered constraint takes
    /// <c>index_id = 1</c> and suppresses the HEAP row. At most one clustered
    /// index exists per table: the DDL that would declare a second raises
    /// Msg 1902 or Msg 8112.
    /// </summary>
    public readonly bool IsClustered = isClustered;

    /// <summary>
    /// Per-database object identifier for this constraint — allocated at
    /// CREATE TABLE alongside the table itself. Surfaces in
    /// <c>sys.objects</c> as a <c>PK</c> / <c>UQ</c> row with
    /// <c>parent_object_id</c> linking back to the owning table.
    /// </summary>
    public readonly int ObjectId = objectId;

    /// <summary>
    /// <c>IGNORE_DUP_KEY</c> as declared in the constraint's <c>WITH (…)</c>
    /// clause: an INSERT whose row would duplicate this key skips that row and
    /// continues, instead of raising Msg 2627. <c>ALTER INDEX</c> refuses to
    /// change it on a constraint's index (Msg 1979), but <c>ALTER TABLE …
    /// REBUILD</c> changes it. See <c>docs/constraints.md</c>.
    /// </summary>
    public bool IgnoreDupKey = options.IgnoreDupKey;

    /// <summary>
    /// <c>sys.indexes.fill_factor</c> / <c>is_padded</c> for the constraint's
    /// index: the declaration's <c>FILLFACTOR</c> / <c>PAD_INDEX</c>, which an
    /// <c>ALTER INDEX … REBUILD WITH</c> may change.
    /// </summary>
    public byte FillFactor = options.FillFactor ?? 0;

    /// <summary>
    /// A memory-optimized hash index's bucket count — <c>BUCKET_COUNT</c>
    /// rounded up to a power of two, as <c>sys.hash_indexes</c> reports it —
    /// or 0 for a range index. Mutable for <c>ALTER TABLE … ALTER INDEX …
    /// REBUILD WITH (BUCKET_COUNT = n)</c>.
    /// </summary>
    public int BucketCount = IndexOptions.BucketCountFor(options);

    /// <summary>Whether this is a hash index (<see cref="BucketCount"/> above 0).</summary>
    public bool IsHash => this.BucketCount > 0;

    /// <inheritdoc cref="FillFactor"/>
    public bool IsPadded = options.PadIndex ?? false;

    /// <summary>
    /// <c>sys.indexes.allow_row_locks</c> / <c>allow_page_locks</c> /
    /// <c>optimize_for_sequential_key</c>: the declaration's locking options,
    /// which an <c>ALTER INDEX … REBUILD WITH</c> or <c>SET</c> may change. The
    /// simulator's lock manager doesn't consult them; the catalog and
    /// <c>INDEXPROPERTY</c> report them.
    /// </summary>
    public bool AllowRowLocks = options.AllowRowLocks ?? true;

    /// <inheritdoc cref="AllowRowLocks"/>
    public bool AllowPageLocks = options.AllowPageLocks ?? true;

    /// <inheritdoc cref="AllowRowLocks"/>
    public bool OptimizeForSequentialKey = options.OptimizeForSequentialKey ?? false;

    /// <summary>
    /// <c>sys.partitions.data_compression</c> / <c>xml_compression</c>: the
    /// declaration's rowstore <c>DATA_COMPRESSION</c> (0 <c>NONE</c>, 1
    /// <c>ROW</c>, 2 <c>PAGE</c>) and <c>XML_COMPRESSION</c>, which a rebuild
    /// may change. Rows are stored the same either way.
    /// </summary>
    public byte DataCompression = options.DataCompression ?? 0;

    /// <summary>Each partition's <c>DATA_COMPRESSION</c> once a partitioned rowset's partitions differ (<see cref="PartitionCompression"/>), else null.</summary>
    public List<byte>? PartitionDataCompression;

    /// <inheritdoc cref="DataCompression"/>
    public bool XmlCompression = options.XmlCompression ?? false;

    /// <summary>Each partition's <c>XML_COMPRESSION</c> (0 or 1) once a partitioned rowset's partitions differ, as <see cref="PartitionDataCompression"/>.</summary>
    public List<byte>? PartitionXmlCompression;

    /// <summary>
    /// Whether the key's declared width passes what the index can hold, so
    /// each written row's key is measured against it (Msg 1946).
    /// </summary>
    public bool KeyMayExceedLimit;

    /// <summary>The index's statistic: its last build and the options it was built under.</summary>
    public readonly StatisticsState Statistics = new();

    /// <summary>
    /// <c>sys.stats.no_recompute</c> of the index's statistic: <c>STATISTICS_NORECOMPUTE</c>
    /// declared, or set since by <c>ALTER INDEX</c>, <c>UPDATE STATISTICS</c> or <c>sp_autostats</c>.
    /// </summary>
    public bool StatisticsNoRecompute = options.StatisticsNoRecompute ?? false;

    /// <summary>
    /// Whether <c>ALTER INDEX … DISABLE</c> has taken the constraint's backing
    /// index out of service — real allows that on a constraint even though it
    /// refuses to change the constraint's IGNORE_DUP_KEY (Msg 1979). While
    /// disabled the constraint isn't enforced at all; REBUILD restores it and
    /// re-validates (Msg 1505 on a duplicate). A disabled clustered constraint
    /// index locks the table (Msg 8655), which is the common case since a
    /// PRIMARY KEY defaults clustered.
    /// See <c>docs/indexes.md</c>.
    /// </summary>
    public bool IsDisabled;

    /// <summary>
    /// The partition scheme and column a nonclustered one is placed on, or
    /// null when it sits on a filegroup; a clustered one follows its table's
    /// <see cref="HeapTable.Partitioning"/> instead.
    /// </summary>
    public Schemas.PartitionPlacement? Partitioning;

    /// <summary>
    /// A nonclustered key's filegroup when <see cref="Partitioning"/> is null,
    /// as an index's (<see cref="Index.FilegroupId"/>).
    /// </summary>
    public int FilegroupId = Database.PrimaryFilegroupId;

    /// <summary>
    /// The <c>ON</c> clause the declaration wrote, kept until the owning
    /// statement resolves it into <see cref="Partitioning"/>.
    /// </summary>
    public readonly Schemas.DataSpaceClause? WrittenDataSpace = options.DataSpace;

    /// <summary>
    /// The constraint as <c>CREATE INDEX … WITH (DROP_EXISTING = ON)</c> leaves
    /// it: the same one, its index built again with
    /// <paramref name="options"/>, in service whether or not it was disabled,
    /// and clustered where that says so.
    /// </summary>
    public KeyConstraint Recreated(bool isClustered, IndexOptions options) =>
        new(this.Kind, this.Name, this.StorageOrdinals, this.FullOrdinals, this.ObjectId, isClustered, options, this.CreateDate, this.descendingFlags)
        {
            IndexId = this.IndexId,
            ModifyDate = this.ModifyDate,
            IgnoreDupKey = this.IgnoreDupKey,
            AllowRowLocks = options.AllowRowLocks ?? this.AllowRowLocks,
            AllowPageLocks = options.AllowPageLocks ?? this.AllowPageLocks,
            OptimizeForSequentialKey = options.OptimizeForSequentialKey ?? this.OptimizeForSequentialKey,
            StatisticsNoRecompute = options.StatisticsNoRecompute ?? this.StatisticsNoRecompute,
            KeyMayExceedLimit = this.KeyMayExceedLimit,
        };

    /// <summary>
    /// The phrase SQL Server emits in Msg 2627 for this constraint kind:
    /// <c>"PRIMARY KEY"</c> or <c>"UNIQUE KEY"</c>. SQL Server uses the
    /// <c>UNIQUE KEY</c> wording — not <c>UNIQUE</c> — for unique-constraint
    /// violations; the constraint type itself is still spelled <c>UNIQUE</c>
    /// in DDL.
    /// </summary>
    public string ViolationKindWord => this.Kind == KeyConstraintKind.PrimaryKey ? "PRIMARY KEY" : "UNIQUE KEY";
}
