using System.Diagnostics;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;

namespace SqlServerSimulator.Storage;

/// <summary>
/// A column in a <see cref="HeapTable"/>: name, <see cref="SqlType"/>,
/// declared maximum length (for variable-length string columns), and
/// nullability.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="MaxLength"/> is non-null only for variable-length string types
/// (<c>varchar</c>, <c>nvarchar</c>). Its unit follows SQL Server: bytes for
/// <c>varchar</c>, UCS-2 code units for <c>nvarchar</c>.
/// </para>
/// </remarks>
[DebuggerDisplay("{DebugDisplay(),nq}")]
internal sealed class HeapColumn(string name, SqlType type, int? maxLength, bool nullable, IdentityState? identity = null, Expression? defaultExpression = null, Expression? computedExpression = null, bool isPersisted = false, GeneratedAlwaysAsRow generatedAs = GeneratedAlwaysAsRow.None, bool isHidden = false, string? collation = null, string? computedDefinition = null, bool isRowGuidCol = false, bool spelledNumeric = false)
{
    // Mutable: EXEC sp_rename (COLUMN rename) reassigns the name in place. Storage
    // is by ordinal, so no row re-encode is needed — but the rename path bumps the
    // schema version so cached plans referencing the old name re-resolve.
    public string Name = name;

    /// <summary>
    /// Stable 1-based identity of this column within its owning table —
    /// <c>sys.columns.column_id</c>. Distinct from the column's position in
    /// <see cref="HeapTable.Columns"/>: <c>ALTER TABLE DROP COLUMN</c> shifts
    /// positions but leaves ids alone, so a table that lost its second column
    /// keeps ids <c>1, 3, 4</c> and the next added column takes
    /// <see cref="HeapTable.MaxColumnIdUsed"/><c> + 1</c> rather than filling
    /// the hole (probe-confirmed against SQL Server 2025, along with ids
    /// surviving <c>ALTER COLUMN</c> and <c>sp_rename</c>).
    /// <c>0</c> until the column joins a table; the
    /// <see cref="HeapTable"/> constructor assigns it, preserving any id
    /// already present so the trigger pseudo-tables — which share the parent's
    /// <see cref="HeapColumn"/> instances by reference — don't renumber the
    /// parent's columns.
    /// </summary>
    public int ColumnId;

    public readonly SqlType Type = type;

    public readonly int? MaxLength = maxLength;

    public readonly bool Nullable = nullable;

    /// <summary>
    /// Declared per-column <c>COLLATE name</c> override. <c>null</c> when
    /// the column inherits the database default (<see cref="Database.CollationName"/>).
    /// Surfaces through <c>sys.columns.collation_name</c> /
    /// <c>INFORMATION_SCHEMA.COLUMNS.COLLATION_NAME</c> for BACPAC
    /// round-trip. The actual comparison semantics live on
    /// <see cref="Type"/>: when CREATE TABLE wires the column, the declared
    /// collation (or the database default) is pinned onto the column's
    /// <see cref="SqlType.Collation"/> at <see cref="Coercibility.Implicit"/>
    /// rank, so values decoded from this column sort / compare under the
    /// declared rules and cross-collation joins raise Msg 468 / Msg 457.
    /// </summary>
    public string? Collation = collation;

    /// <summary>
    /// Non-<see cref="GeneratedAlwaysAsRow.None"/> when the column was declared
    /// <c>GENERATED ALWAYS AS ROW START</c> or <c>GENERATED ALWAYS AS ROW END</c>.
    /// Such columns participate in a <c>PERIOD FOR SYSTEM_TIME</c> declaration
    /// and are populated by the engine on INSERT / UPDATE — explicit values
    /// raise Msg 13536 (INSERT) / 13537 (UPDATE).
    /// </summary>
    public readonly GeneratedAlwaysAsRow GeneratedAs = generatedAs;

    /// <summary>
    /// True when the column was declared <c>HIDDEN</c> on a system-versioned
    /// temporal table. Hidden columns participate in row storage and are
    /// referenceable by explicit name (in SELECT lists, INSERT column lists,
    /// OUTPUT clauses), but are omitted from <c>SELECT *</c> expansions —
    /// matching SQL Server's <c>is_hidden</c> column metadata.
    /// </summary>
    public readonly bool IsHidden = isHidden;

    /// <summary>
    /// True when the column was declared <c>ROWGUIDCOL</c> — the
    /// metadata marker that flags which <c>uniqueidentifier</c> column the
    /// <c>$ROWGUID</c> pseudo-column resolves to, reported by
    /// <c>sys.columns.is_rowguidcol</c> /
    /// <c>COLUMNPROPERTY(…, 'IsRowGuidCol')</c> and the BACPAC model. Only one
    /// column per table may carry it (Msg 8196), and only a
    /// <c>uniqueidentifier</c> column (Msg 2761).
    /// </summary>
    /// <remarks>
    /// Mutable because <c>ALTER TABLE … ALTER COLUMN &lt;c&gt; ADD | DROP
    /// ROWGUIDCOL</c> moves the marker without touching storage.
    /// </remarks>
    public bool IsRowGuidCol = isRowGuidCol;

    /// <summary>
    /// The column was declared <c>numeric</c> rather than <c>decimal</c> — or
    /// took a numeric-named value through <c>SELECT … INTO</c> or a view's
    /// projection. The two names share one <see cref="SqlType"/>, so this is
    /// catalog truth only: <c>sys.columns</c> reports type 108 and the name
    /// <c>numeric</c> for it where a decimal column reports 106 (probed
    /// 2026-09-24 against SQL Server 2025).
    /// </summary>
    public readonly bool SpelledNumeric = spelledNumeric;

    /// <summary>
    /// Whether this is a computed column declared NOT NULL whose expression can
    /// be NULL.
    /// </summary>
    public bool ComputesNullable;

    /// <summary>
    /// Whether a query reads the column as nullable: a computed one is what its
    /// expression is, so <c>c AS a + 1 PERSISTED NOT NULL</c> describes as
    /// nullable and is NOT NULL in <c>sys.columns</c> (probed 2026-12-30 against
    /// SQL Server 2025).
    /// </summary>
    public bool ReadsNullable => this.Nullable || this.ComputesNullable;

    /// <summary>
    /// A derived table's or CTE's column its body fills with nothing but the
    /// bare <c>NULL</c> keyword, which carries no type: an aggregate or an
    /// offset window function over it is refused as over a bare <c>NULL</c>
    /// (probed 2026-09-25 against SQL Server 2025). The column's
    /// <see cref="Type"/> is the placeholder <c>int</c>.
    /// </summary>
    public bool IsUntypedNull;

    /// <summary><c>sys.columns.system_type_id</c>: the type's, or 108 for a numeric-spelled column.</summary>
    public byte SystemTypeId => this.SpelledNumeric && this.PlainType is DecimalSqlType ? NumericTypeId : this.Type.SystemTypeId;

    /// <summary><c>sys.columns.user_type_id</c>: the alias type's, else the type's, or 108 for a numeric-spelled column.</summary>
    public int UserTypeId => this.AliasType?.UserTypeId ?? (this.SpelledNumeric && this.PlainType is DecimalSqlType ? NumericTypeId : this.Type.UserTypeId);

    /// <summary>The column's type name as the catalog spells it.</summary>
    public string TypeName => this.SpelledNumeric && this.PlainType is DecimalSqlType ? "numeric" : this.Type.SqlServerName;

    internal const byte NumericTypeId = 108;

    /// <summary>
    /// True when the column was declared or altered <c>SPARSE</c>. Real trades
    /// a per-non-NULL-value overhead for storing nothing at all where the value
    /// is NULL; the simulator's row encoder already omits a NULL from the row,
    /// so the flag is metadata — it round-trips through
    /// <c>sys.columns.is_sparse</c> and <c>COLUMNPROPERTY(…, 'IsSparse')</c>.
    /// A sparse column has to be nullable and may carry neither IDENTITY,
    /// ROWGUIDCOL nor a bound DEFAULT (Msg 1731 / Msg 11410).
    /// </summary>
    public bool IsSparse;

    /// <summary>
    /// True when the column was created under <c>SET ANSI_PADDING OFF</c>
    /// (<c>sys.columns.is_ansi_padded</c> = 0): a bounded <c>varchar</c> or
    /// <c>varbinary</c> drops trailing spaces or zero bytes, down to one, as a
    /// write stores a value, and a nullable <c>char</c> or <c>binary</c> takes
    /// its type's trimming form (<see cref="CharSqlType.PaddingOffForm"/>). Real
    /// leaves a <c>max</c> type, a <c>NOT NULL</c> <c>char</c> or <c>binary</c>
    /// and the Unicode types alone (probed 2026-10-06 against SQL Server
    /// 2025).
    /// </summary>
    public bool IsAnsiPaddingOff;

    /// <summary>
    /// True for the table's sparse column set, <c>xml COLUMN_SET FOR
    /// ALL_SPARSE_COLUMNS</c>: computed from the sparse columns
    /// (<see cref="Parser.Expressions.ColumnSetValue"/>) yet writable, writing
    /// them, and standing in for them in <c>SELECT *</c> and an INSERT's
    /// implicit column list.
    /// </summary>
    public bool IsColumnSet;

    /// <summary>
    /// True for columns whose values may flow through LOB-chain storage
    /// rather than the row's variable section: <c>text</c>, <c>ntext</c>,
    /// <c>image</c> (always off-row) plus the other LOB types and
    /// <c>varchar(MAX)</c>, <c>nvarchar(MAX)</c>, <c>varbinary(MAX)</c> (when
    /// <see cref="MaxLength"/> is the <see cref="SqlType.MaxLengthSentinel"/>),
    /// whose values real keeps in the row while they fit (see
    /// <c>RowEncoder.StoresOffRow</c>), the encoder parking a long one off it
    /// (<c>RowEncoder.ParkedValueBytes</c>).
    /// </summary>
    public bool IsLob => this.Type.IsLob || this.MaxLength == SqlType.MaxLengthSentinel || this.Type is EncryptedSqlType { CipherLength: SqlType.MaxLengthSentinel };

    /// <summary>The column as the catalog describes it: declared as it is where it is encrypted, not as the ciphertext it holds.</summary>
    public HeapColumn Described => this.Type is EncryptedSqlType encrypted ? this.WithType(encrypted.Plain) : this;

    /// <summary>The type the column is declared as, whether or not it is encrypted, which is what the catalog describes.</summary>
    public SqlType PlainType => this.Type is EncryptedSqlType encrypted ? encrypted.Plain : this.Type;

    /// <summary>
    /// Non-null when the column was declared <c>IDENTITY(seed, increment)</c>;
    /// owns the per-table counter and answers <c>IDENT_CURRENT</c>.
    /// </summary>
    public readonly IdentityState? Identity = identity;

    /// <summary>
    /// Parsed <c>DEFAULT</c> expression — non-null when the column declared
    /// one. Evaluated per-row in the INSERT path whenever the column is
    /// omitted from the destination list, replacing the implicit-NULL fill.
    /// Mutable: <c>ALTER TABLE … ADD CONSTRAINT … DEFAULT (expr) FOR col</c>
    /// sets this in lockstep with <see cref="DefaultConstraint"/>;
    /// <c>DROP CONSTRAINT</c> clears both.
    /// </summary>
    public Expression? Default = defaultExpression;

    /// <summary>
    /// Named <c>DEFAULT</c> constraint metadata wrapper — paired with
    /// <see cref="Default"/>. Surfaces the constraint identity through
    /// <c>sys.default_constraints</c> and serves as the lookup target for
    /// <c>ALTER TABLE DROP CONSTRAINT</c>. Inline <c>DEFAULT</c> at
    /// <c>CREATE TABLE</c> auto-allocates a system-named entry; explicit
    /// <c>CONSTRAINT name</c> records the user-supplied name.
    /// </summary>
    public DefaultConstraint? DefaultConstraint;

    /// <summary>
    /// Parsed computed-column expression (<c>col AS expr</c>); non-null only
    /// for computed columns. Evaluated per-row at insert time when
    /// <see cref="IsPersisted"/> is true (the result is stored), or per-read
    /// otherwise (the slot has no row storage). Reference resolution against
    /// other computed columns is rejected by the engine (Msg 1759), so an
    /// expression here is guaranteed to bind only to stored columns.
    /// </summary>
    public readonly Expression? Computed = computedExpression;

    /// <summary>
    /// The computed-column expression in SQL Server's canonical form, one
    /// paren pair around it, as captured at <c>CREATE TABLE</c> /
    /// <c>ALTER TABLE ADD</c> — or, where the canonical renderer doesn't reach,
    /// the source text between <c>AS</c> and the end of the expression, wrapped
    /// in a single paren pair when not already fully parenthesized. Non-null
    /// only for computed columns; surfaces through
    /// <c>sys.computed_columns.definition</c> so DacFx / SMO can re-emit the
    /// <c>AS (…)</c> body.
    /// </summary>
    public readonly string? ComputedDefinition = computedDefinition;

    /// <summary>
    /// True when a computed column was declared <c>PERSISTED</c>. Persisted
    /// computed columns occupy a row-storage slot like a regular column;
    /// non-persisted ones are absent from the row layout entirely and are
    /// re-evaluated every time they're read.
    /// </summary>
    public readonly bool IsPersisted = isPersisted;

    /// <summary>
    /// True when this column has row storage. Regular columns always do;
    /// computed columns are stored only when <see cref="IsPersisted"/>. The
    /// row encoder/decoder operate over the stored subset; non-stored
    /// computed columns occupy ordinals in <see cref="HeapTable.Columns"/>
    /// for name binding but consume no row bytes.
    /// </summary>
    public bool IsStored => this.Computed is null || this.IsPersisted;

    /// <summary>
    /// Non-null when the column was declared with an
    /// <c>xml(schema_collection)</c> type spec. Stores the schema-collection
    /// reference for catalog-view round-trip via
    /// <c>sys.columns.xml_collection_id</c>, and every write validates against it.
    /// </summary>
    public XmlSchemaCollection? XmlSchemaCollection;

    /// <summary>
    /// For the node column a <c>.nodes()</c> source produces over attributes,
    /// the static type real gives each row's node
    /// (<c>attribute(*,xdt:untypedAtomic)</c>), which a method over the column
    /// compiles against; null for any other column.
    /// </summary>
    public string? XmlNodeStaticType;

    /// <summary>Set on the node column a <c>.nodes()</c> source produces, whose values are nodes inside an instance.</summary>
    public bool XmlNodesRow;

    /// <summary>
    /// For the node column a <c>.nodes()</c> source produces over a typed
    /// instance, what the schema types each row's node as — the path's type,
    /// one node at a time — or null where the collection doesn't type it.
    /// </summary>
    public XmlSchemaPathType? XmlNodesSchemaType;

    /// <summary>
    /// The column was declared <c>xml(DOCUMENT …)</c>: a write holding anything
    /// but one top-level element is Msg 6901 (<c>sys.columns.is_xml_document</c>).
    /// </summary>
    public bool XmlDocument;

    /// <summary>
    /// The user alias type the column was declared with (<c>CREATE TYPE …
    /// FROM</c>), which the catalog reports as its <c>user_type_id</c> and
    /// domain and <c>DROP TYPE</c> refuses to strand; null for a built-in type.
    /// <see cref="Type"/> holds what the alias stands for.
    /// </summary>
    public Schemas.AliasType? AliasType;

    /// <summary>
    /// The <c>CREATE DEFAULT</c> object bound to this column by
    /// <c>sp_bindefault</c> — directly, or through its <see cref="AliasType"/>.
    /// Binding also sets <see cref="Default"/> to the object's expression,
    /// which every insert path already reads, while
    /// <see cref="DefaultConstraint"/> stays null; the two kinds of default
    /// exclude each other on a column.
    /// </summary>
    public Schemas.DefaultObject? BoundDefault;

    /// <summary>
    /// The <c>CREATE RULE</c> object bound to this column by <c>sp_bindrule</c>
    /// — directly, or through its <see cref="AliasType"/>.
    /// </summary>
    public Schemas.RuleObject? BoundRule;

    /// <summary>
    /// The identity a view's (or a derived source's) column passes straight
    /// through from the base column it reads; see
    /// <c>Selection.ColumnIdentitySources</c>. Real reports the column as
    /// <c>is_identity</c> and answers <c>IDENT_SEED</c> / <c>IDENT_INCR</c> /
    /// <c>IDENT_CURRENT</c> over the view from it, but the column generates
    /// nothing — <see cref="Identity"/> stays null.
    /// </summary>
    public IdentityState? IdentitySource;

    /// <summary>
    /// Whether a view's (or a derived source's) column passes a
    /// <c>ROWGUIDCOL</c> straight through, which <c>$rowguid</c> reads while no
    /// catalog view says so (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    public bool PassesRowGuid;

    /// <summary>
    /// Whether <paramref name="name"/> is a bare <c>$identity</c> or
    /// <c>$rowguid</c>, or their older spellings, the keywords
    /// <c>IDENTITYCOL</c> and <c>ROWGUIDCOL</c>.
    /// </summary>
    public static bool IsKeyPseudoName(MultiPartName name) => NamesIdentityColumn(name) || NamesRowGuidColumn(name);

    private static bool NamesIdentityColumn(MultiPartName name) => IsBare(name, "$identity") || (name.FromText && IsBare(name, "IDENTITYCOL"));

    private static bool NamesRowGuidColumn(MultiPartName name) => IsBare(name, "$rowguid") || (name.FromText && IsBare(name, "ROWGUIDCOL"));

    private static bool IsBare(MultiPartName name, string word) => !name.LeafDelimited && name.Leaf.Equals(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The ordinal among <paramref name="columns"/> of the column a bare
    /// <c>$identity</c> or <c>$rowguid</c> names — the identity column, or
    /// the <c>ROWGUIDCOL</c> — or -1; a delimited <c>[$identity]</c> is an
    /// ordinary name. With <paramref name="passedThrough"/> a column passing
    /// either straight through counts too, as a view's or a CTE's does
    /// (probed 2026-10-06 against SQL Server 2025), and two doing so are Msg 209.
    /// </summary>
    public static int FindKeyPseudoColumn(HeapColumn[] columns, MultiPartName name, bool passedThrough = false)
    {
        if (!IsKeyPseudoName(name))
            return -1;
        var identity = NamesIdentityColumn(name);
        var found = -1;
        for (var i = 0; i < columns.Length; i++)
        {
            if (identity ? columns[i].Identity is null && !(passedThrough && columns[i].IdentitySource is not null)
                : !columns[i].IsRowGuidCol && !(passedThrough && columns[i].PassesRowGuid))
            {
                continue;
            }
            if (found >= 0)
                throw SimulatedSqlException.AmbiguousColumnName(name.Leaf);
            found = i;
        }
        return found;
    }

    /// <summary>
    /// The Dynamic Data Masking function the column was declared or altered
    /// <c>MASKED WITH</c>; null when unmasked. Catalog truth
    /// (<c>sys.masked_columns</c>, <c>sys.columns.is_masked</c>) and, for a
    /// table's column, what a principal without <c>UNMASK</c> reads through.
    /// </summary>
    /// <remarks>
    /// Mutable because <c>ALTER TABLE … ALTER COLUMN &lt;c&gt; ADD | DROP
    /// MASKED</c> sets and clears it without touching storage.
    /// </remarks>
    public MaskingFunction? MaskingFunction;

    /// <summary>What <c>ADD SENSITIVITY CLASSIFICATION</c> said of the column, null for nothing.</summary>
    public SensitivityClassification? Sensitivity;

    /// <summary>
    /// The mask a derived source's, CTE's or view's column passes through from
    /// the query that fills it (see <c>Selection.ColumnMasks</c>); null for a
    /// table's own column, whose mask comes from <see cref="MaskingFunction"/>.
    /// </summary>
    public DataMask? DerivedMask;

    /// <summary>
    /// The internal column of a node or edge table this is
    /// (<c>sys.columns.graph_type</c>), or <see cref="GraphColumnKind.None"/>
    /// for any other column. The pseudo-column kinds carry a
    /// <see cref="Parser.Expressions.GraphIdentifier"/> as their
    /// <see cref="Computed"/> expression, though the catalog reports them as
    /// ordinary columns.
    /// </summary>
    public GraphColumnKind GraphKind;

    /// <summary>
    /// This computed column with its <see cref="IsPersisted"/> flipped to
    /// <paramref name="persisted"/>, every other attribute carried over — what
    /// <c>ALTER TABLE … ALTER COLUMN c { ADD | DROP } PERSISTED</c> swaps in, a
    /// fresh instance so a rolled-back transaction's snapshot keeps the old one.
    /// </summary>
    internal HeapColumn WithPersisted(bool persisted) => this.With(persisted, this.Nullable, this.IsHidden);

    /// <summary>
    /// This column with <see cref="Nullable"/> replaced by
    /// <paramref name="nullable"/>, every other attribute carried over.
    /// </summary>
    internal HeapColumn WithNullable(bool nullable) => this.With(this.IsPersisted, nullable, this.IsHidden);

    /// <summary>
    /// This column with <see cref="IsHidden"/> replaced by
    /// <paramref name="hidden"/>, every other attribute carried over — what
    /// <c>ALTER TABLE … ALTER COLUMN c { ADD | DROP } HIDDEN</c> swaps in.
    /// </summary>
    internal HeapColumn WithHidden(bool hidden) => this.With(this.IsPersisted, this.Nullable, hidden);

    /// <summary>
    /// This identity column with an identity counter of its own, starting from
    /// the seed — what each call of a multi-statement function hands its
    /// return table, whose numbering restarts per call (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    internal HeapColumn WithFreshIdentity() =>
        this.Identity is { } identity ? this.With(this.IsPersisted, this.Nullable, this.IsHidden, new IdentityState(identity.Seed, identity.Increment, identity.NotForReplication)) : this;

    /// <summary>
    /// This column with <see cref="Type"/> replaced by <paramref name="type"/>,
    /// every other attribute carried over — a padded type's trimming form
    /// under <c>SET ANSI_PADDING OFF</c>, or back.
    /// </summary>
    internal HeapColumn WithType(SqlType type) => this.With(this.IsPersisted, this.Nullable, this.IsHidden, type: type);

    /// <summary>This column under another name, every other attribute carried over.</summary>
    internal HeapColumn WithName(string name) => this.With(this.IsPersisted, this.Nullable, this.IsHidden, name: name);

    private HeapColumn With(bool persisted, bool nullable, bool hidden, IdentityState? identity = null, SqlType? type = null, string? name = null) =>
        new(name ?? this.Name, type ?? this.Type, this.MaxLength, nullable, identity ?? this.Identity, this.Default, this.Computed, persisted,
            this.GeneratedAs, hidden, this.Collation, this.ComputedDefinition, this.IsRowGuidCol, this.SpelledNumeric)
        {
            ColumnId = this.ColumnId,
            ComputesNullable = this.ComputesNullable,
            IsUntypedNull = this.IsUntypedNull,
            IsSparse = this.IsSparse,
            IsAnsiPaddingOff = this.IsAnsiPaddingOff,
            IsColumnSet = this.IsColumnSet,
            DefaultConstraint = this.DefaultConstraint,
            XmlSchemaCollection = this.XmlSchemaCollection,
            XmlDocument = this.XmlDocument,
            AliasType = this.AliasType,
            BoundDefault = this.BoundDefault,
            BoundRule = this.BoundRule,
            IdentitySource = this.IdentitySource,
            PassesRowGuid = this.PassesRowGuid,
            MaskingFunction = this.MaskingFunction,
            Sensitivity = this.Sensitivity,
            DerivedMask = this.DerivedMask,
            GraphKind = this.GraphKind,
        };

    /// <summary>This column with <see cref="DerivedMask"/> replaced by <paramref name="mask"/>, every other attribute carried over.</summary>
    internal HeapColumn WithDerivedMask(DataMask? mask)
    {
        var copy = this.WithPersisted(this.IsPersisted);
        copy.DerivedMask = mask;
        return copy;
    }

    internal string DebugDisplay() => $"{this.Name} {this.Type}{(this.MaxLength is int n ? $"({n})" : "")}";
}
