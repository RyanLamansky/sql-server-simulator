using System.Collections.Concurrent;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

/// <summary>
/// One simulated SQL Server database. A <see cref="Simulation"/> hosts a
/// dictionary of these, keyed by name; each <see cref="SimulatedDbConnection"/>
/// tracks which one is active via <see cref="SimulatedDbConnection.CurrentDatabase"/>.
/// <see cref="Simulation.Databases"/> starts empty; the first connection lazily
/// seeds <see cref="Simulation.DefaultDatabaseName"/> if no import has landed
/// a database first. <c>USE &lt;db&gt;</c> / temp-table / cross-database
/// features can graft on cleanly later.
/// </summary>
internal sealed partial class Database
{
    /// <summary>The schema name an unqualified table reference resolves through.</summary>
    public const string DefaultSchemaName = "dbo";

    /// <summary>
    /// Principal id of the database-owning <c>dbo</c> user (1, matching real
    /// SQL Server). The identity the permission layer treats as the
    /// bypass-everything owner: a session whose effective principal is this id
    /// short-circuits every check. Seeded in the constructor's fixed-principal
    /// block and read by <see cref="SessionSecurityContext"/> and the
    /// principal scalars in place of a scattered literal <c>1</c>.
    /// </summary>
    public const int DboPrincipalId = 1;

    /// <summary>Principal id of the <c>public</c> role (0), which every user belongs to.</summary>
    public const int PublicPrincipalId = 0;

    /// <summary>Principal id of the <c>guest</c> user (2) — the fallback identity for a mapped login connecting to <c>master</c>.</summary>
    public const int GuestPrincipalId = 2;

    /// <summary>Principal id of the <c>INFORMATION_SCHEMA</c> catalog principal (3).</summary>
    public const int InformationSchemaPrincipalId = 3;

    /// <summary>Principal id of the <c>sys</c> catalog principal (4).</summary>
    public const int SysPrincipalId = 4;

    /// <summary>Principal id of the <c>db_owner</c> fixed role (16384).</summary>
    public const int DbOwnerRoleId = 16384;

    /// <summary>
    /// Database name (the key in <see cref="Simulation.Databases"/>), mutable
    /// for <c>ALTER DATABASE … MODIFY NAME</c>, which re-keys the registry under
    /// its lock.
    /// </summary>
    public string Name;

    /// <summary>
    /// <c>sys.databases.create_date</c>: when the database was created, renamed
    /// or restored under a name nothing held, a restore over a database keeping
    /// the date it had (probed 2026-12-24 against SQL Server 2025). The
    /// databases every simulation seeds carry a fixed one.
    /// </summary>
    public DateTime CreateDate = BuiltInResources.SysDatabasesCreateDate;

    /// <summary>
    /// Stored <c>database_id</c>. System databases carry their fixed reserved
    /// ids (master = 1, tempdb = 2, model = 3, msdb = 4); user databases take
    /// the smallest free id ≥ 5 at registration time
    /// (<see cref="Simulation.RegisterUserDatabase"/>) and keep it for their
    /// lifetime — a <c>DROP DATABASE</c> frees the id for the next create to
    /// reuse (matching real SQL Server's smallest-free allocation). Not set in
    /// the constructor: the value depends on the ids already in use in the
    /// hosting simulation, so <see cref="Simulation"/> assigns it after
    /// construction. Single source of truth for
    /// <see cref="Parser.Expressions.DbId.DatabasesWithIds"/> — read by
    /// <c>DB_ID</c> / <c>DB_NAME</c>, <c>sys.databases.database_id</c>,
    /// <c>OBJECT_NAME</c> routing, and <c>DBCC SHRINKDATABASE</c>.
    /// </summary>
    internal short Id;

    /// <summary>
    /// Namespaces inside this database, keyed by name. Pre-populated with the
    /// default <c>dbo</c> schema; <c>CREATE SCHEMA &lt;name&gt;</c> adds more.
    /// Schema-qualified table references (<c>SELECT * FROM audit.t</c>) route
    /// through here; unqualified references fall back to
    /// <see cref="DefaultSchemaName"/>. Comparer is <see cref="Collation"/>
    /// at the database's construction time; doesn't rebuild if a later
    /// <c>ALTER DATABASE COLLATE</c> shifts <see cref="Collation"/>.
    /// Reading it runs the deferred seed first (<see cref="EnsureSeeded"/>),
    /// so no walk of a database's objects meets msdb without its shipped
    /// content, whichever path reached it — a backup's capture among them.
    /// </summary>
    public ConcurrentDictionary<string, Schema> Schemas
    {
        get
        {
            this.EnsureSeeded();
            return field;
        }
    }

    /// <summary>
    /// The work seeding this database's shipped content — only msdb's, and
    /// only until <see cref="EnsureSeeded"/> runs it; null for every other
    /// database and once msdb's content is in place. Deferring msdb's policy
    /// views, history and Agent / Mail tables and objects off the constructor
    /// is what keeps <c>new Simulation()</c> cheap for the consumers that
    /// never touch msdb — the fast parallel-test path.
    /// </summary>
    private Action? pendingSeed;

    /// <summary>True for every database but msdb before its first use (see <see cref="EnsureSeeded"/>).</summary>
    internal volatile bool SeedComplete = true;

    /// <summary>The thread running the seed, so its own re-entry (the seed reads msdb) passes straight through.</summary>
    private volatile int seedingThreadId;

    private readonly Lock seedGate = new();

    /// <summary>Hands <paramref name="seed"/> to <see cref="EnsureSeeded"/> to run on first access.</summary>
    public void SeedLazily(Action seed)
    {
        this.pendingSeed = seed;
        this.SeedComplete = false;
    }

    /// <summary>
    /// Runs the deferred <see cref="SeedLazily"/> work once, before this
    /// database's shipped content is read; a single volatile read for an
    /// already seeded database, which is every one but msdb and msdb after its
    /// first use. <see cref="Schemas"/> calls it on every read, and so does
    /// every gateway reaching the seed's other content — the grants it makes
    /// on its objects — before it reads: catalog-view projection and the
    /// Agent / Mail / backup-history helpers.
    /// </summary>
    /// <remarks>
    /// The seed itself reads msdb (its SQL resolves msdb objects), so the
    /// seeding thread passes its own re-entry through; another thread meeting
    /// an in-flight seed blocks on the gate until it completes, never seeing
    /// a half-seeded database.
    /// </remarks>
    public void EnsureSeeded()
    {
        if (!this.SeedComplete && this.seedingThreadId != Environment.CurrentManagedThreadId)
            this.Seed();
    }

    // Kept out of line so EnsureSeeded's check inlines into every Schemas read.
    private void Seed()
    {
        lock (this.seedGate)
        {
            if (this.SeedComplete)
                return;
            this.seedingThreadId = Environment.CurrentManagedThreadId;
            RaceSchedule.KeepTurn();
            try
            {
                this.pendingSeed!();
            }
            finally
            {
                RaceSchedule.LetTurnGo();
                this.seedingThreadId = 0;
            }
            this.pendingSeed = null;
            this.SeedComplete = true;
        }
    }

    /// <summary>
    /// Schema-id of the default <c>dbo</c> schema. Matches real SQL Server's
    /// conventional value; surfaces in <c>sys.schemas</c>, <c>sys.tables.schema_id</c>,
    /// etc. Apps that hard-code <c>schema_id = 1</c> for dbo work as expected.
    /// </summary>
    public const int DboSchemaId = 1;

    /// <summary>Conventional schema-id for <c>guest</c> (matches real SQL Server).</summary>
    public const int GuestSchemaId = 2;

    /// <summary>Conventional schema-id for <c>INFORMATION_SCHEMA</c> (matches real SQL Server).</summary>
    public const int InformationSchemaId = 3;

    /// <summary>Conventional schema-id for <c>sys</c> (matches real SQL Server).</summary>
    public const int SysSchemaId = 4;

    public Database(string name, Collation collation)
    {
        this.Name = name;
        this.Collation = collation;
        this.CollationName = collation.Name;
        // Read without a lock and written by DDL alone, so one lock stripe
        // serves them (see the Schema constructor), sized for what every
        // database seeds.
        this.Schemas = new(concurrencyLevel: 1, capacity: 16, collation.NameKeys);
        this.DdlTriggers = new(concurrencyLevel: 1, capacity: 0, collation.NameKeys);
        this.Principals = new(concurrencyLevel: 1, capacity: 16, collation.NameKeys);
        this.FullTextCatalogs = new(concurrencyLevel: 1, capacity: 0, collation);
        this.FullTextStoplists = new(concurrencyLevel: 1, capacity: 0, collation);
        this.Filegroups = new(concurrencyLevel: 1, capacity: 0, collation) { ["PRIMARY"] = PrimaryFilegroupId };
        this.Files = [.. BuiltInResources.InitialFiles(name)];
        // tempdb's PRIMARY grows its files together (probed 2026-10-16 against
        // SQL Server 2025).
        if (name.Equals(Simulation.TempdbDatabaseName, StringComparison.OrdinalIgnoreCase))
        {
            _ = this.AutogrowAllFilesFilegroups.Add(PrimaryFilegroupId);
            // Apart from every other database's, as real's scattered ids are: a
            // temp table's looked up in the session's database finds nothing.
            this.nextObjectId = 1_000_000_000;
        }
        this.PartitionFunctions = new(concurrencyLevel: 1, capacity: 0, collation);
        this.PartitionSchemes = new(concurrencyLevel: 1, capacity: 0, collation);
        this.PlanGuides = new(concurrencyLevel: 1, capacity: 0, collation);
        this.AuditSpecifications = new(concurrencyLevel: 1, capacity: 0, collation);
        this.EncryptionKeys = new(collation);
        this.Schemas[DefaultSchemaName] = new Schema(this, DefaultSchemaName, DboSchemaId);
        // guest's schema hosts objects like any other: a user defaulting to it
        // reads SCHEMA_NAME() 'guest' and creates there, and dbo can create in
        // it (probed 2026-10-06 against SQL Server 2025).
        this.Schemas["guest"] = new Schema(this, "guest", GuestSchemaId) { PrincipalId = GuestPrincipalId };
        this.Schemas["INFORMATION_SCHEMA"] = new Schema(this, "INFORMATION_SCHEMA", InformationSchemaId) { PrincipalId = InformationSchemaPrincipalId };
        this.Schemas["sys"] = new Schema(this, "sys", SysSchemaId) { PrincipalId = SysPrincipalId };
        // Pre-seed the fixed database principals so AW's GRANT … TO public
        // resolves at parse time without a CREATE USER / CREATE ROLE
        // prologue. Principal ids match real SQL Server's convention
        // (probe-confirmed against sys.database_principals on 2026-05-14):
        // public=0, dbo=1, guest=2, INFORMATION_SCHEMA=3, sys=4.
        var seedDate = DateTime.UtcNow;
        this.Principals["public"] = new DatabasePrincipal(PublicPrincipalId, "public", "R", "DATABASE_ROLE", isFixedRole: true, seedDate);
        this.Principals["dbo"] = new DatabasePrincipal(DboPrincipalId, "dbo", "S", "SQL_USER", isFixedRole: false, seedDate);
        this.Principals["guest"] = new DatabasePrincipal(GuestPrincipalId, "guest", "S", "SQL_USER", isFixedRole: false, seedDate);
        this.Principals["INFORMATION_SCHEMA"] = new DatabasePrincipal(InformationSchemaPrincipalId, "INFORMATION_SCHEMA", "S", "SQL_USER", isFixedRole: false, seedDate);
        this.Principals["sys"] = new DatabasePrincipal(SysPrincipalId, "sys", "S", "SQL_USER", isFixedRole: false, seedDate);
        // The nine fixed database roles, with real SQL Server's principal ids
        // (probe-confirmed 2026-07-21). 16388 is deliberately absent — real
        // skips it. All type R, is_fixed_role, owned by dbo. Membership is
        // tracked in RoleMembers like any role; the permission checker reads
        // the closure and gives db_owner / db_datareader / db_datawriter /
        // db_ddladmin / db_denydatareader / db_denydatawriter their virtual
        // capabilities.
        foreach (var (id, roleName) in FixedDatabaseRoles)
            this.Principals[roleName] = new DatabasePrincipal(id, roleName, "R", "DATABASE_ROLE", isFixedRole: true, seedDate);
        this.SeedPermissions(name);
    }

    /// <summary>
    /// The nine fixed database roles and their real-SQL-Server principal ids.
    /// Seeded into <see cref="Principals"/> at construction; consulted by the
    /// permission checker's fixed-role capability rules.
    /// </summary>
    public static readonly (int Id, string Name)[] FixedDatabaseRoles =
    [
        (16384, "db_owner"),
        (16385, "db_accessadmin"),
        (16386, "db_securityadmin"),
        (16387, "db_ddladmin"),
        (16389, "db_backupoperator"),
        (16390, "db_datareader"),
        (16391, "db_datawriter"),
        (16392, "db_denydatareader"),
        (16393, "db_denydatawriter"),
    ];

    /// <summary>
    /// The login that owns this database — <c>sys.databases.owner_sid</c>,
    /// <c>sp_helpdb</c>'s <c>owner</c> and the login <c>dbo</c> maps to. <c>sa</c>
    /// unless <c>CREATE DATABASE</c> ran under another registered login or
    /// <c>ALTER AUTHORIZATION ON DATABASE::</c> / <c>sp_changedbowner</c> moved
    /// it. A login that owns a database connects to it as <c>dbo</c>, can't also
    /// hold a user there (Msg 15110 / 15063), and can't be dropped (Msg 15174).
    /// </summary>
    public string OwnerLoginName = "sa";

    /// <summary>
    /// Owners <c>ALTER AUTHORIZATION ON SCHEMA::</c> gave the nine fixed-role
    /// schemas (<c>db_owner</c> … <c>db_denydatawriter</c>), keyed by schema id.
    /// Those schemas exist only as catalog rows, so a moved owner is kept here;
    /// an absent entry is the like-id role, real's default. Concurrent, as
    /// every session's ownership checks read it while one may move an owner.
    /// </summary>
    public readonly ConcurrentDictionary<int, int> FixedRoleSchemaOwners = new(concurrencyLevel: 1, capacity: 0);

    private int nextSchemaId = 4;

    /// <summary>
    /// Allocates the next user schema id. Counter is seeded so the first
    /// allocation returns 5 (matching real SQL Server's "user schemas start
    /// at 5" convention; ids 1-4 are pre-assigned to dbo / guest /
    /// INFORMATION_SCHEMA / sys).
    /// </summary>
    public int AllocateSchemaId() => Interlocked.Increment(ref this.nextSchemaId);

    /// <summary>
    /// Database compatibility level. Freshly-constructed databases default
    /// to the most recent supported level; user code switches via
    /// <c>ALTER DATABASE … SET COMPATIBILITY_LEVEL = N</c>.
    /// </summary>
    public CompatibilityLevel CompatibilityLevel = CompatibilityLevel.Sql170;

    /// <summary>
    /// Database identifier-resolution collation. Drives every catalog dict
    /// comparer in this database (<see cref="Schemas"/>,
    /// <see cref="Schema.HeapTables"/>, <see cref="Schema.Functions"/>, …)
    /// and every <c>BatchContext</c> / <c>Schema</c> identifier-equality
    /// site. Set once at construction; <c>ALTER DATABASE COLLATE</c>
    /// updates this so subsequent identifier compares route through the
    /// new collation, but the construction-time dict comparers don't
    /// rebuild (matches real SQL Server's behavior: existing objects keep
    /// their identifier registration, new ones bind under the new
    /// collation). Seeded at construction from
    /// <see cref="Simulation.ServerCollation"/>.
    /// </summary>
    public Collation Collation;

    /// <summary>
    /// The collation its columns' names compare under where that isn't as
    /// <see cref="BuiltInToken"/> compares them, null for every other database
    /// (<see cref="Parser.MultiPartName.Same"/>).
    /// </summary>
    public Collation? Naming => this.Collation.NamesPlainly ? null : this.Collation;

    /// <summary>
    /// Database-scope <c>COLLATE</c> declaration as a string. Surfaces in
    /// <c>sys.databases.collation_name</c>,
    /// <c>DATABASEPROPERTYEX(name, 'Collation')</c>, and
    /// <c>INFORMATION_SCHEMA.COLUMNS.COLLATION_NAME</c>. Kept in sync with
    /// <see cref="Collation"/>.Name on every <c>ALTER DATABASE COLLATE</c>;
    /// also seeds the per-column default collation for new columns that
    /// don't carry an explicit <c>COLLATE</c> clause. Whitelist of accepted
    /// names lives in <see cref="Collation.IsRecognized"/>; an unrecognized
    /// name raises <see cref="NotSupportedException"/> from
    /// <c>ALTER DATABASE COLLATE</c>.
    /// </summary>
    public string CollationName;

    /// <summary>
    /// The database's scoped configuration, which <c>ALTER DATABASE SCOPED
    /// CONFIGURATION</c> sets and <c>sys.database_scoped_configurations</c>
    /// reports.
    /// </summary>
    public readonly DatabaseScopedConfiguration ScopedConfiguration = new();

    /// <summary>
    /// The database's files in <c>file_id</c> order — the primary data file
    /// (1) and the primary log file (2) first, which every database has —
    /// read under a lock on the list. Seeded with the two files a
    /// <c>CREATE DATABASE</c> without a file list makes; see
    /// <see cref="DatabaseFile"/>.
    /// </summary>
    public readonly CopyOnWriteList<DatabaseFile> Files;

    // A new database's counter stands at 2000, so its first rowversion is 2001
    // (probed 2026-09-24 against SQL Server 2025).
    private long rowVersionCounter = 2000;

    /// <summary>
    /// Allocates the next <c>rowversion</c> counter value (also surfaced as
    /// <c>@@DBTS</c> in real SQL Server). Database-scoped, monotonic, shared
    /// across every <c>rowversion</c> column in every table — INSERT and
    /// UPDATE on a rowversion-bearing table both advance it. The counter is
    /// the in-memory representation; the 8-byte big-endian wire form
    /// materializes on demand via <see cref="SqlValue.AsBytes"/> /
    /// <see cref="RowVersionSqlType.Encode"/>, never per-row in the hot
    /// path.
    /// </summary>
    public long AllocateRowVersion() => Interlocked.Increment(ref this.rowVersionCounter);

    /// <summary>The last rowversion allocated, which <c>@@DBTS</c> reports without advancing it.</summary>
    public long LastRowVersion => Interlocked.Read(ref this.rowVersionCounter);

    /// <summary>
    /// The database's change tracking settings, set by <c>ALTER DATABASE … SET
    /// CHANGE_TRACKING = ON</c>; null while tracking is off.
    /// </summary>
    public DatabaseChangeTracking? ChangeTracking;

    /// <summary>The database's change data capture, null unless <c>sys.sp_cdc_enable_db</c> turned it on.</summary>
    public ChangeDataCapture? ChangeDataCapture;

    // The change tracking version counter outlives an OFF / ON cycle (probed
    // 2026-09-27 against SQL Server 2025), so it lives here rather than on
    // ChangeTracking.
    private long changeTrackingVersion;

    private readonly Lock changeTrackingCommitGate = new();

    /// <summary>Held while an object or type goes from one name or schema to another (<see cref="Ownership.MoveName"/>), and never across a wait.</summary>
    public readonly Lock NameMoves = new();

    /// <summary>
    /// The names the database's types had before a rename or transfer, which
    /// the text of a module made before it still uses: real keeps the type's id
    /// with the module, and a backup of one brings it back by these.
    /// </summary>
    public readonly CopyOnWriteList<(string Schema, string Name, int UserTypeId)> FormerTypeNames = new([]);

    /// <summary>Remembers the name a type is losing.</summary>
    public void NoteFormerTypeName(string schema, string name, int userTypeId) =>
        this.FormerTypeNames.Refill([.. this.FormerTypeNames.Items.Where(former => former.UserTypeId != userTypeId || former.Schema != schema || former.Name != name), (schema, name, userTypeId)]);

    /// <summary>The type among each schema's <paramref name="types"/> last renamed from <paramref name="name"/>.</summary>
    public bool TryFindFormerlyNamed<T>(Parser.MultiPartName name, Func<Schema, IEnumerable<T>> types, Func<T, int> id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? found)
        where T : class
    {
        found = null;
        foreach (var (schema, leaf, userTypeId) in this.FormerTypeNames.Items)
        {
            if (this.Collation.Equals(leaf, name.Leaf) && (name.ImmediateQualifier is not { } qualifier || this.Collation.Equals(schema, qualifier)))
                found = this.Schemas.EnumerateValues().SelectMany(types).FirstOrDefault(type => id(type) == userTypeId) ?? found;
        }
        return found is not null;
    }

    /// <summary>
    /// Runs <paramref name="publish"/> with the version a committing
    /// transaction's tracked changes carry — one per transaction that changed
    /// a tracked table of this database — and makes it current only once
    /// <paramref name="publish"/> returns true, having applied them; one
    /// committer at a time. A reader of <see cref="ChangeTrackingVersion"/>
    /// therefore never holds a version whose changes aren't all visible yet,
    /// which a client syncing from it would skip for good.
    /// </summary>
    public void CommitChangeTracking(Func<long, bool> publish)
    {
        lock (this.changeTrackingCommitGate)
        {
            var version = this.changeTrackingVersion + 1;
            if (publish(version))
                _ = Interlocked.Exchange(ref this.changeTrackingVersion, version);
        }
    }

    /// <summary>The last change tracking version committed, which <c>CHANGE_TRACKING_CURRENT_VERSION()</c> reports.</summary>
    public long ChangeTrackingVersion => Interlocked.Read(ref this.changeTrackingVersion);

    /// <summary>
    /// <c>ALLOW_SNAPSHOT_ISOLATION</c> per-database setting. Default <c>false</c>;
    /// flipped by <c>ALTER DATABASE … SET ALLOW_SNAPSHOT_ISOLATION { ON | OFF }</c>.
    /// When <c>false</c>, any user-table access by a session whose
    /// <see cref="SimulatedDbConnection.SessionIsolationLevel"/> is
    /// <see cref="System.Data.IsolationLevel.Snapshot"/> raises Msg 3952.
    /// Independent of <see cref="ReadCommittedSnapshot"/> — both can be on or
    /// off in any combination.
    /// </summary>
    public bool AllowSnapshotIsolation;

    /// <summary>
    /// <c>READ_COMMITTED_SNAPSHOT</c> per-database setting. Default
    /// <c>false</c>; flipped by <c>ALTER DATABASE … SET
    /// READ_COMMITTED_SNAPSHOT { ON | OFF }</c>. When <c>true</c>, sessions
    /// at the default <see cref="System.Data.IsolationLevel.ReadCommitted"/>
    /// take a per-statement snapshot instead of acquiring row-S locks for
    /// reads. Writers under RCSI behave identically to vanilla RC (row-X
    /// tx-scoped). The probed real-server requirement that all other
    /// connections close before the flip is relaxed in the simulator — the
    /// flip takes effect immediately.
    /// </summary>
    public bool ReadCommittedSnapshot;

    /// <summary>
    /// The tables of the database holding a version chain, which a commit's
    /// version sweep (<see cref="Storage.VersionStore.RunGarbageCollection"/>)
    /// walks rather than every table of every schema: a table enters with its
    /// first chain and leaves when a sweep empties it, both under its
    /// <see cref="Storage.HeapTable.RowVersionsGate"/>.
    /// </summary>
    public readonly ConcurrentDictionary<Storage.HeapTable, byte> VersionedTables = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Whether a schema of the database held a DML trigger as of
    /// <c>Simulation.SchemaVersion</c> <see cref="DmlTriggerProbeVersion"/>,
    /// which every trigger's creation and removal bumps — so the dispatch
    /// loop's question, asked of every DML statement a streaming command runs,
    /// costs a field compare (<c>Simulation.RunsOnItsOwnThread</c>).
    /// </summary>
    internal bool HasDmlTriggerProbe;

    /// <inheritdoc cref="HasDmlTriggerProbe"/>
    internal long DmlTriggerProbeVersion = -1;

    /// <summary>
    /// <c>RECURSIVE_TRIGGERS</c> per-database setting. Default <c>false</c>;
    /// flipped by <c>ALTER DATABASE … SET RECURSIVE_TRIGGERS { ON | OFF }</c>
    /// and surfaced as <c>sys.databases.is_recursive_triggers_on</c>. When
    /// <c>false</c>, an AFTER trigger whose body's DML would re-fire that same
    /// trigger is skipped (direct recursion); when <c>true</c> the re-fire
    /// happens, bounded only by the 32-level nesting cap. Indirect recursion —
    /// the trigger firing again underneath another table's trigger — happens
    /// either way, and INSTEAD OF triggers never self-recurse regardless.
    /// </summary>
    public bool RecursiveTriggers;

    /// <summary>
    /// <c>TRUSTWORTHY</c> per-database setting. Default <c>false</c> for every
    /// database except <c>msdb</c> (which real ships trustworthy); flipped by
    /// <c>ALTER DATABASE … SET TRUSTWORTHY { ON | OFF }</c> and surfaced as
    /// <c>sys.databases.is_trustworthy_on</c>. When <c>true</c>, a
    /// database-scoped identity established here — an <c>EXECUTE AS USER</c>
    /// frame, a module's <c>WITH EXECUTE AS &lt;user&gt;</c> frame, an activated
    /// application role — may reach another database, resolving the frame's own
    /// login there like any ordinary session; when <c>false</c> every such
    /// reference is Msg 916.
    /// </summary>
    /// <remarks>
    /// Real gates the crossing on an <em>authenticator</em> as well: this
    /// database's owner must hold <c>AUTHENTICATE</c> in the target, which a
    /// sysadmin-owned database satisfies through <c>dbo</c>. Every simulated
    /// database is dbo-owned, so the authenticator always qualifies and the flag
    /// alone decides.
    /// </remarks>
    public bool Trustworthy;

    /// <summary>
    /// <c>DB_CHAINING</c> per-database setting. Default <c>false</c> for a user
    /// database (real ships <c>master</c> / <c>tempdb</c> / <c>msdb</c> on);
    /// flipped by <c>ALTER DATABASE … SET DB_CHAINING { ON | OFF }</c> and
    /// surfaced as <c>sys.databases.is_db_chaining_on</c>. An ownership chain
    /// crosses the database boundary only when <em>both</em> databases have it
    /// on — the module's and the referenced object's — and the two objects share
    /// an owner; otherwise the chain breaks and the caller needs its own grant on
    /// what the module reached.
    /// </summary>
    /// <remarks>
    /// Every simulated object is dbo-owned (there is no schema / database
    /// <c>AUTHORIZATION</c> surface), so the owner-match half of real's rule is
    /// always satisfied and the pair of flags decides. The caller still needs a
    /// user in the target database — chaining lends rights, not access, so a
    /// login with no user there is Msg 916 either way.
    /// </remarks>
    public bool CrossDatabaseChaining;

    /// <summary>
    /// <c>READ_ONLY</c> per-database access mode, flipped by
    /// <c>ALTER DATABASE … SET { READ_ONLY | READ_WRITE }</c> and surfaced as
    /// <c>sys.databases.is_read_only</c> and
    /// <c>DATABASEPROPERTYEX(name, 'Updateability')</c>. While set, every write
    /// to this database raises <strong>Msg 3906</strong> through
    /// <see cref="RejectWriteWhenReadOnly"/>.
    /// </summary>
    /// <remarks>
    /// The flag is checked at the point a write actually happens, which is what
    /// reproduces real's laziness (probe-confirmed against SQL Server 2025,
    /// 2026-08-04): an <c>UPDATE</c> / <c>DELETE</c> matching no row, and an
    /// <c>INSERT … SELECT</c> producing none, complete quietly, while an
    /// <c>INSERT … VALUES</c> and every DDL statement raise. Writes to a table
    /// belonging to no database — a <c>#temp</c> table, a table variable, a
    /// table-valued parameter — are unaffected however the session's own
    /// database is set, matching real's separate <c>tempdb</c>.
    /// </remarks>
    public bool IsReadOnly;

    /// <summary>
    /// The database's recovery model, reported through
    /// <c>sys.databases.recovery_model</c> / <c>recovery_model_desc</c>. Set by
    /// <c>ALTER DATABASE … SET RECOVERY</c> and by a bacpac import carrying the
    /// source's value; drives nothing else, since the simulator has no
    /// transaction log. Seeded per database in the constructor — real ships
    /// <c>master</c> / <c>tempdb</c> / <c>msdb</c> SIMPLE and <c>model</c>
    /// FULL, which every new user database inherits.
    /// </summary>
    public RecoveryModel RecoveryModel = RecoveryModel.Full;

    /// <summary>
    /// The <c>ALTER DATABASE … SET</c> switches recorded for the catalog; see
    /// <see cref="DatabaseSwitches"/>.
    /// </summary>
    public DatabaseSwitches Switches = DatabaseSwitches.Defaults;

    /// <summary>
    /// <c>sys.databases.page_verify_option</c>: 0 NONE, 1 TORN_PAGE_DETECTION,
    /// 2 CHECKSUM — recorded, with nothing to verify.
    /// </summary>
    public byte PageVerify = 2;

    /// <summary>
    /// <c>sys.databases.is_broker_enabled</c>, set by the <c>ALTER DATABASE …
    /// SET</c> Service Broker switches. While it is off a message sent to a
    /// service in this database waits on the sender's
    /// <c>sys.transmission_queue</c>. A new database starts enabled whatever
    /// <c>model</c> says (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    public bool BrokerEnabled = true;

    /// <summary>
    /// <c>sys.databases.service_broker_guid</c>: the broker instance a
    /// dialog's far side names this database by. A new database draws its
    /// own and master and model carry none; a restore keeps the backup's, so
    /// two databases may share one with at most one of them enabled, and
    /// <c>NEW_BROKER</c> draws another (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    public Guid ServiceBrokerGuid = DrawGuid();

    private DatabaseBroker? serviceBroker;

    /// <summary>
    /// This database's Service Broker objects, created with the ones real
    /// ships on first use; <see cref="ServiceBrokerIfUsed"/> reads it without
    /// creating it.
    /// </summary>
    public DatabaseBroker ServiceBroker
    {
        get
        {
            if (Volatile.Read(ref this.serviceBroker) is { } broker)
                return broker;
            var created = new DatabaseBroker(this);
            return Interlocked.CompareExchange(ref this.serviceBroker, created, null) ?? created;
        }
    }

    /// <summary>The Service Broker objects when a statement has asked for them, else null.</summary>
    public DatabaseBroker? ServiceBrokerIfUsed => Volatile.Read(ref this.serviceBroker);

    /// <summary>
    /// The event notifications on the database and its queues, replaced whole
    /// under the simulation's notification gate so a DDL statement reads them
    /// without a lock — and an empty array costs nothing.
    /// </summary>
    public Schemas.EventNotification[] EventNotifications = [];

    /// <summary>Puts <paramref name="broker"/> in place of the database's Service Broker objects, as a restore does.</summary>
    public void ReplaceServiceBroker(DatabaseBroker? broker) => Volatile.Write(ref this.serviceBroker, broker);

    /// <summary>
    /// <c>sys.databases.delayed_durability</c>: 0 DISABLED, 1 ALLOWED, 2
    /// FORCED, set by <c>ALTER DATABASE … SET DELAYED_DURABILITY</c> —
    /// recorded, every commit being durable at once in memory anyway.
    /// </summary>
    public byte DelayedDurability;

    /// <summary>
    /// <c>sys.databases.state</c>, moved by <c>ALTER DATABASE … SET { ONLINE |
    /// OFFLINE | EMERGENCY }</c>. Every reference to an offline database
    /// raises Msg 942 through <see cref="RejectWhenOffline"/>, and an
    /// emergency one refuses writes through
    /// <see cref="RejectWriteWhenReadOnly"/>.
    /// </summary>
    public DatabaseState State;

    /// <summary>
    /// When the last <c>DBCC CHECKDB</c> over this database began, which
    /// <c>DATABASEPROPERTYEX(…, 'LastGoodCheckDbTime')</c> reports and each
    /// startup line of the error log recalls, as does <c>DBCC DBINFO</c>'s
    /// <c>dbi_dbccLastKnownGood</c>; null until one has run. Every
    /// form that checks sets it — <c>PHYSICAL_ONLY</c>, <c>NOINDEX</c> and
    /// <c>TABLOCK</c> too — while <c>ESTIMATEONLY</c> and the narrower checks
    /// (<c>CHECKALLOC</c>, <c>CHECKTABLE</c>) leave it (probed 2026-10-16
    /// against SQL Server 2025).
    /// </summary>
    public DateTime? LastGoodCheckDbUtc;

    /// <summary>The session <c>RESTORE DATABASE</c> rebuilds this database on while it is <see cref="DatabaseState.Restoring"/>, or null.</summary>
    internal SimulatedDbConnection? RestoringConnection;

    /// <summary>
    /// Raises Msg 942 when this database is <see cref="DatabaseState.Offline"/>,
    /// Msg 927 while it is <see cref="DatabaseState.Restoring"/> unless
    /// <paramref name="connection"/> is the one rebuilding it, Msg 952 while
    /// another session's <c>ALTER DATABASE</c> holds it
    /// <see cref="TransitionConnection">in transition</see>, and Msg 924 when
    /// it is single-user and another session keeps holding it past the wait.
    /// </summary>
    public void RejectWhenOffline(SimulatedDbConnection connection)
    {
        if (this.State == DatabaseState.Offline)
            throw SimulatedSqlException.DatabaseIsOffline(this.Name);
        // A snapshot reads its source's files.
        if (this.SnapshotOf is { State: DatabaseState.Offline } source)
            throw SimulatedSqlException.DatabaseIsOffline(source.Name);
        if (this.IsInTransitionFor(connection))
            throw SimulatedSqlException.DatabaseInTransition(this.Name);
        if (this.State == DatabaseState.Restoring && !ReferenceEquals(connection, this.RestoringConnection))
            throw SimulatedSqlException.DatabaseIsRestoring(this.Name);
        if (!this.WaitForSingleUserSlot(connection))
            throw SimulatedSqlException.DatabaseInSingleUserUse(this.Name);
    }

    /// <summary>
    /// The session whose <c>ALTER DATABASE … WITH ROLLBACK</c> ended other
    /// sessions and is settling them before its change lands, or null. Real
    /// spends about three seconds there whenever the termination ended at least
    /// one session, the database still reporting its old mode and state, while
    /// a login naming it fails at once with a lone Msg 18456 and a <c>USE</c>
    /// or three-part reference with Msg 952 (probed 2026-10-11 against SQL
    /// Server 2022).
    /// </summary>
    internal volatile SimulatedDbConnection? TransitionConnection;

    /// <summary>Whether a session other than <paramref name="asking"/> holds this database <see cref="TransitionConnection">in transition</see>.</summary>
    internal bool IsInTransitionFor(SimulatedDbConnection asking) =>
        this.TransitionConnection is { } altering && !ReferenceEquals(altering, asking);

    /// <summary>
    /// <c>sys.database_filestream_options.non_transacted_access</c>: 0 OFF, 1
    /// READ_ONLY, 2 FULL, set by <c>ALTER DATABASE … SET FILESTREAM</c> —
    /// recorded, with no FILESTREAM storage behind it.
    /// </summary>
    public byte FileStreamNonTransactedAccess;

    /// <summary><c>sys.database_filestream_options.directory_name</c>, set beside <see cref="FileStreamNonTransactedAccess"/>.</summary>
    public string? FileStreamDirectoryName;

    /// <summary>
    /// <c>sys.databases.target_recovery_time_in_seconds</c>, set by
    /// <c>ALTER DATABASE … SET TARGET_RECOVERY_TIME</c> — recorded, with no
    /// checkpoint to drive.
    /// </summary>
    public int TargetRecoveryTimeSeconds = 60;

    /// <summary>
    /// <c>sys.database_recovery_status.database_guid</c>: this database's
    /// identity, drawn when it's created.
    /// </summary>
    public Guid DatabaseGuid = DrawGuid();

    /// <summary>
    /// <c>sys.database_recovery_status</c>'s <c>family_guid</c> and
    /// <c>recovery_fork_guid</c>, one value for a database that has never been
    /// restored.
    /// </summary>
    public Guid RecoveryForkGuid = DrawGuid();

    /// <summary>
    /// A random version-4 GUID from the process's shared generator, for a
    /// database's identities as it is created: <see cref="Guid.NewGuid"/>
    /// reads the operating system's secure source for each, which was the
    /// bulk of a new database's construction, and none of them is a secret.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A database's GUIDs identify it; none is a secret.")]
    private static Guid DrawGuid()
    {
        Span<byte> bytes = stackalloc byte[16];
        Random.Shared.NextBytes(bytes);
        // The version and RFC 4122 variant bits Guid.NewGuid sets.
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    /// <summary>
    /// The differential base and log chain this database's backups have left
    /// it with, which <c>sys.database_recovery_status</c>,
    /// <c>sys.master_files</c> and <c>sys.dm_db_log_stats</c> report.
    /// </summary>
    public readonly Storage.Backup.DatabaseBackupChain BackupChain = new();

    /// <summary>
    /// The committed transactions since the last log backup, which the next
    /// one carries so a restore can stop between them; recorded only while
    /// <see cref="KeepsLog"/>.
    /// </summary>
    public readonly Storage.Backup.DatabaseLog Log = new();

    /// <summary>
    /// Whether this database's committed writes go to <see cref="Log"/>: a
    /// log backup chain runs, which takes a full or differential backup
    /// outside <c>SIMPLE</c> recovery to start — until the log fills its
    /// capacity, when recording stops until the next log backup. A database
    /// that never takes one pays only this test per write.
    /// </summary>
    public bool KeepsLog => this.RecoveryModel != RecoveryModel.Simple && this.BackupChain.LastLogBackupBlock is not null && this.Log.UnrecordedSinceUtc is null;

    /// <summary>
    /// Starts <see cref="Log"/>'s next span at <paramref name="sequence"/>,
    /// noting the definitions it starts from (<see cref="DefinitionFingerprint"/>):
    /// as a log chain starts, and as a restore leaves the database.
    /// </summary>
    internal void ResetLog(long sequence) => this.Log.Reset(sequence, this.DefinitionFingerprint());

    /// <summary>Appends a committed transaction to <see cref="Log"/>, whose records move the log's end the next backup's LSNs reach.</summary>
    internal void AppendToLog(Storage.Backup.LoggedCommit commit)
    {
        this.Log.Append(commit);
        this.BackupChain.AdvanceForCommit();
    }

    /// <summary>
    /// Records a definition change in <see cref="Log"/> when this database's
    /// definitions differ from those its last commit stood on: a change made
    /// in any database, by any statement, reaches the log of the one it
    /// changed. A change a transaction rolls back records one too, which only
    /// refuses a stop point a row replay would have reached.
    /// </summary>
    internal void LogDefinitionChange()
    {
        var fingerprint = this.DefinitionFingerprint();
        if (this.Log.NoteDefinitions(fingerprint))
            this.AppendToLog(new() { CommitUtc = DateTime.UtcNow, ChangedDefinitions = true });
    }

    /// <summary>
    /// A hash of every schema object's identity and last modification, and of
    /// each table's shape: what a definition change moves.
    /// </summary>
    private long DefinitionFingerprint()
    {
        var hash = new HashCode();
        foreach (var (name, schema) in this.Schemas)
        {
            hash.Add(name);
            foreach (var item in schema.SchemaObjects())
            {
                hash.Add(item.ObjectId);
                hash.Add(item.ModifyDate.Ticks);
                if (item is HeapTable table)
                {
                    hash.Add(table.Columns.Length);
                    hash.Add(table.MaxColumnIdUsed);
                    hash.Add(table.Indexes.Items.Length);
                    hash.Add(table.KeyConstraints.Items.Length);
                    hash.Add(table.CheckConstraints.Items.Length);
                }
            }
        }
        return hash.ToHashCode();
    }

    /// <summary>
    /// The restore sequence this database stands in while it can take a
    /// differential or log backup set — <c>RESTORING</c> after a restore
    /// <c>WITH NORECOVERY</c> or a tail-log backup, or online read-only
    /// <c>WITH STANDBY</c> — and null once recovered.
    /// </summary>
    internal Storage.Backup.RestoreSequence? PendingRestore;

    /// <summary><c>sys.databases.is_in_standby</c>: restored <c>WITH STANDBY</c>, read-only until the next restore.</summary>
    public bool IsInStandby;

    /// <summary>
    /// Where this database's recovery forked from its family, set by a
    /// point-in-time recovery: the fork it left and the LSN block it left it
    /// at, which <c>sys.database_recovery_status</c> reports; null for a
    /// database recovered at the end of its log.
    /// </summary>
    internal (Guid FirstFork, long Block)? ForkPoint;

    /// <summary>
    /// <c>sys.databases.user_access</c>: 0 MULTI_USER, 1 SINGLE_USER,
    /// 2 RESTRICTED_USER. A single-user database admits only
    /// <see cref="SingleUserHolder"/>, a restricted one the logins
    /// <see cref="Simulation.TryMapLoginToDatabaseUser"/> lets in.
    /// </summary>
    public byte UserAccess;

    /// <summary>The <see cref="UserAccess"/> of a <c>RESTRICTED_USER</c> database.</summary>
    internal const byte RestrictedUserAccess = 2;

    /// <summary>
    /// The one session a <c>SINGLE_USER</c> database admits: the session that
    /// set the mode — from <c>master</c> too, which is how a restore harness
    /// keeps the database to itself between its <c>ALTER DATABASE</c> and its
    /// <c>RESTORE</c> — or, once that session ends, the first to enter it
    /// (probed 2026-10-11 against SQL Server 2022 and 2025). Null while nobody holds it;
    /// named by its token, so a session closed or dropped without disposal
    /// lets go of it.
    /// </summary>
    internal SessionToken? SingleUserHolder;

    /// <summary>How long a session waits for the single-user slot before it is refused: about two seconds (probed 2026-10-11 against SQL Server 2022 and 2025).</summary>
    private const int SingleUserWaitMillis = 2000;

    /// <summary>The live session other than <paramref name="asking"/> holding this single-user database, or null when it admits <paramref name="asking"/>.</summary>
    internal SimulatedDbConnection? SingleUserOccupant(SimulatedDbConnection asking)
    {
        if (this.UserAccess != 1 || Volatile.Read(ref this.SingleUserHolder) is not { } holder || ReferenceEquals(holder, asking.Session))
            return null;
        foreach (var candidate in asking.Simulation.SnapshotConnections())
        {
            if (ReferenceEquals(candidate.Session, holder) && candidate.State == System.Data.ConnectionState.Open && !candidate.Killed)
                return candidate;
        }
        return null;
    }

    /// <summary>
    /// Whether <paramref name="asking"/> may enter this database, waiting as
    /// real does for another session's single-user slot to come free.
    /// </summary>
    internal bool WaitForSingleUserSlot(SimulatedDbConnection asking)
    {
        if (this.SingleUserOccupant(asking) is null)
            return true;
        var deadline = Environment.TickCount64 + SingleUserWaitMillis;
        while (Environment.TickCount64 < deadline)
        {
            Thread.Sleep(5);
            if (this.SingleUserOccupant(asking) is null)
                return true;
        }
        return false;
    }

    /// <summary>Makes <paramref name="entering"/> the single user when this single-user database has none.</summary>
    internal void ClaimSingleUserSlot(SimulatedDbConnection entering)
    {
        if (this.UserAccess == 1 && this.SingleUserOccupant(entering) is null)
            Volatile.Write(ref this.SingleUserHolder, entering.Session);
    }

    /// <summary>
    /// This database's Query Store configuration, set by
    /// <c>ALTER DATABASE … SET QUERY_STORE</c> and reported through
    /// <c>sys.database_query_store_options</c> and
    /// <c>sys.databases.is_query_store_on</c>, and read by capture for its
    /// state, capture mode and interval length. Replaced wholesale rather than
    /// mutated in place, so a partly-parsed options block leaves the old
    /// values standing.
    /// </summary>
    public QueryStoreOptions QueryStore = new();

    /// <summary>What this database's Query Store has captured; survives <c>SET QUERY_STORE = OFF</c> and goes with <c>CLEAR</c>.</summary>
    public readonly QueryStoreData QueryStoreData = new();

    /// <summary>
    /// Raises <strong>Msg 3906</strong> (<c>Failed to update database "&lt;n&gt;"
    /// because the database is read-only.</c>) when this database is
    /// <see cref="IsReadOnly"/>. Called from the write seams — the per-row DML
    /// writes and the DDL statements' target resolution — so the error names
    /// the database being written rather than the session's, which is what a
    /// three-part write into a read-only database reports on real.
    /// </summary>
    /// <param name="state">
    /// The error state real reports at the calling site — 1 everywhere but
    /// <c>ALTER TABLE</c>, which reports 12.
    /// </param>
    public void RejectWriteWhenReadOnly(byte state = 1)
    {
        if (this.State == DatabaseState.Emergency)
            throw SimulatedSqlException.CannotBeginTransactionInEmergencyDatabase(this.Name);
        if (this.IsReadOnly)
            throw SimulatedSqlException.DatabaseIsReadOnly(this.Name, state);
    }

    /// <summary>
    /// The full-text subsystem's own read-only refusal — <strong>Msg 7690</strong>
    /// rather than the Msg 3906 every other statement reports, at the state
    /// belonging to the calling statement.
    /// </summary>
    public void RejectFullTextWriteWhenReadOnly(byte state)
    {
        if (this.IsReadOnly)
            throw SimulatedSqlException.FullTextOperationOnReadOnlyDatabase(state);
    }

    private int nextObjectId = 100;

    /// <summary>
    /// Allocates the next per-object identifier. Each user table gets one at
    /// CREATE; the value is stable through INSERT / UPDATE / DELETE / TRUNCATE
    /// (DROP-then-recreate yields a fresh ID, matching real SQL Server —
    /// probe-confirmed 2026-05-11). The counter never reuses a value and
    /// bypasses transaction rollback (matches the identity-counter rule for
    /// INSERT — rolling back doesn't return IDs to the pool). Backs
    /// <c>OBJECT_ID()</c> and the upcoming <c>sys.objects</c> catalog view.
    /// </summary>
    public int AllocateObjectId()
    {
        if (this.RestoredObjectIds is not { } restored)
            return Interlocked.Increment(ref this.nextObjectId);
        this.RestoredAllocations++;
        return restored.Count > 0 ? restored.Dequeue() : Interlocked.Increment(ref this.nextObjectId);
    }

    private int rowsetsRenewed;

    /// <summary>
    /// What stands for an object id in the <c>partition_id</c> of an index
    /// built again (<see cref="HeapTable.RowsetIds"/>), counting down from the
    /// top while object ids count up.
    /// </summary>
    public int AllocateRowsetIdPart() => int.MaxValue - Interlocked.Increment(ref this.rowsetsRenewed);

    /// <summary>How many object ids the definition <see cref="RestoredObjectIds"/> serves has drawn.</summary>
    internal int RestoredAllocations;

    /// <summary>
    /// While <c>RESTORE DATABASE</c> replays one definition into this
    /// database, the source's object ids, in the order the definition
    /// allocates them, so every object comes back under the id it was backed
    /// up with; null otherwise. Only the restoring session reaches the
    /// database then, so the queue takes no lock.
    /// </summary>
    internal Queue<int>? RestoredObjectIds;

    /// <summary>The <see cref="RestoredObjectIds"/> companion for <see cref="AllocateUserTypeId"/>.</summary>
    internal Queue<int>? RestoredUserTypeIds;

    /// <summary>The <see cref="RestoredObjectIds"/> companion for <see cref="AllocateXmlCollectionId"/>.</summary>
    internal Queue<int>? RestoredXmlCollectionIds;

    private int nextUserTypeId = 256;

    /// <summary>
    /// Allocates the next per-database <c>user_type_id</c> for a user-defined
    /// type. Surfaces in <c>sys.types.user_type_id</c> and
    /// <c>sys.table_types.user_type_id</c>; system types occupy ids 0–255
    /// (matching real SQL Server's convention), so user-defined types start
    /// at 256. The counter is monotonic and never reuses a value — same
    /// invariant as <see cref="AllocateObjectId"/>.
    /// </summary>
    public int AllocateUserTypeId() =>
        this.RestoredUserTypeIds is { Count: > 0 } restored ? restored.Dequeue() : Interlocked.Increment(ref this.nextUserTypeId);

    /// <summary>
    /// Per-database extended-properties dictionary. Keyed by
    /// <see cref="ExtendedPropertyKey"/> (<c>class</c> + <c>major_id</c> +
    /// <c>minor_id</c> + <c>name</c>); the value is the user-supplied
    /// <see cref="SqlValue"/> attached to that target. Populated by
    /// <c>sp_addextendedproperty</c>, mutated by
    /// <c>sp_updateextendedproperty</c>, drained by
    /// <c>sp_dropextendedproperty</c>; surfaced by
    /// <c>sys.extended_properties</c> and <c>fn_listextendedproperty</c>.
    /// Probe-confirmed against SQL Server 2025: the catalog view is per-
    /// database (not per-schema), and names are case-insensitive.
    /// </summary>
    public readonly ConcurrentDictionary<ExtendedPropertyKey, SqlValue> ExtendedProperties = new(concurrencyLevel: 1, capacity: 0);

    /// <summary>
    /// Per-database DDL triggers. Database-scope DDL triggers are stored
    /// here rather than in any per-schema dict because their parent is
    /// the database itself (<c>sys.triggers.parent_class = 0</c>).
    /// Populated by <c>CREATE TRIGGER … ON DATABASE</c>; drained by
    /// <c>DROP TRIGGER … ON DATABASE</c>; surfaced by <c>sys.triggers</c>
    /// and <c>sys.sql_modules</c>. <strong>Not fired</strong> — see
    /// <see cref="DdlTrigger"/> for the no-enforcement rationale.
    /// </summary>
    public readonly ConcurrentDictionary<string, DdlTrigger> DdlTriggers;

    /// <summary>
    /// Per-database principals (users + roles). Pre-seeded with the fixed
    /// principals (<c>public</c>, <c>dbo</c>, <c>guest</c>, <c>INFORMATION_SCHEMA</c>,
    /// <c>sys</c>); populated by <c>CREATE USER</c> / <c>CREATE ROLE</c>;
    /// drained by <c>DROP USER</c> / <c>DROP ROLE</c>; surfaced by
    /// <c>sys.database_principals</c>. The simulator has no permission
    /// model; this dict exists for catalog-view round-trip and for
    /// resolving <c>GRANT … TO &lt;name&gt;</c> at parse time.
    /// </summary>
    public readonly ConcurrentDictionary<string, DatabasePrincipal> Principals;

    /// <summary>
    /// Per-database permission grants/denies: the seed every database starts
    /// with (<see cref="SeedPermissions"/>), then what <c>GRANT</c> / <c>DENY</c>
    /// add and <c>REVOKE</c> drains; surfaced by <c>sys.database_permissions</c>
    /// and read by the permission checker.
    /// </summary>
    public readonly PermissionRows Permissions = new();

    /// <summary>The locks changes to the database's principals, memberships and permissions hold.</summary>
    public readonly ConcurrentDictionary<SecurityLockKey, SecurityLock> SecurityLocks = [];

    /// <summary>
    /// Role-membership records: each entry is a (role_principal_id,
    /// member_principal_id) pair. Populated by
    /// <c>ALTER ROLE name ADD MEMBER name</c>; drained by
    /// <c>ALTER ROLE name DROP MEMBER name</c>; surfaced by
    /// <c>sys.database_role_members</c>.
    /// </summary>
    public readonly CopyOnWriteList<(int RoleId, int MemberId)> RoleMembers = [];

    /// <summary>
    /// Application-lock resources (the <c>sp_getapplock</c> family), keyed by
    /// (database-principal id, resource name). Names compare ordinally —
    /// case- and trailing-space-sensitive, probe-confirmed — after the caller
    /// truncates to 255 characters (<c>AppLock.NormalizeResource</c>).
    /// Interned lazily under the dictionary's own lock via
    /// <see cref="GetOrCreateApplicationLock"/>; entries are never removed —
    /// an idle <see cref="LockResource"/> is a few words and the name set is
    /// small in practice.
    /// </summary>
    public readonly Dictionary<(int PrincipalId, string Resource), LockResource> ApplicationLocks = [];

    /// <summary>
    /// Interns the <see cref="LockResource"/> for one application-lock
    /// identity, creating it on first use. Distinct principals produce
    /// distinct resources — a lock held under one principal neither
    /// conflicts with nor is visible to another principal's same-named lock
    /// (probe-confirmed).
    /// </summary>
    public LockResource GetOrCreateApplicationLock(int principalId, string resource)
    {
        lock (this.ApplicationLocks)
        {
            if (!this.ApplicationLocks.TryGetValue((principalId, resource), out var existing))
                this.ApplicationLocks[(principalId, resource)] = existing = new LockResource { IsApplicationLock = true };
            return existing;
        }
    }

    private int nextPrincipalId = 4;

    /// <summary>
    /// Allocates the next user principal id. Counter is seeded at 4 so the
    /// first allocation returns 5 — real SQL Server reserves ids 0..4 for
    /// the fixed principals seeded in this database's constructor.
    /// </summary>
    public int AllocatePrincipalId() => Interlocked.Increment(ref this.nextPrincipalId);

    /// <summary>
    /// Per-database full-text catalogs. Populated by
    /// <c>CREATE FULLTEXT CATALOG</c>; drained by
    /// <c>DROP FULLTEXT CATALOG</c>; surfaced by
    /// <c>sys.fulltext_catalogs</c>.
    /// </summary>
    public readonly ConcurrentDictionary<string, FullTextCatalog> FullTextCatalogs;

    /// <summary>
    /// Set by <c>sp_fulltext_database 'disable'</c>, cleared by <c>'enable'</c>: the database then reports
    /// <c>is_fulltext_enabled</c> 0 and the <c>sp_help_fulltext_*</c> procedures refuse it (Msg 15601), while its
    /// catalogs, indexes and searches carry on (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    public bool FullTextDisabled;

    private int nextFullTextCatalogId;

    /// <summary>The full-text stoplists <c>CREATE FULLTEXT STOPLIST</c> made here, by name.</summary>
    public readonly ConcurrentDictionary<string, FullTextStoplist> FullTextStoplists;

    private int nextFullTextStoplistId = 4;

    /// <summary>
    /// The next full-text stoplist's id, from 5; one refused for its name
    /// spends an id too (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    public int AllocateFullTextStoplistId() => Interlocked.Increment(ref this.nextFullTextStoplistId);

    /// <summary>
    /// Registered CLR assemblies, keyed by name. Populated by
    /// <c>CREATE ASSEMBLY</c>, drained by <c>DROP ASSEMBLY</c>, surfaced by
    /// <c>sys.assemblies</c> / <c>sys.assembly_files</c>. Assemblies are
    /// database-scoped rather than schema-scoped, which is why they live here
    /// rather than on <see cref="Schema"/>.
    /// </summary>
    public readonly ConcurrentDictionary<string, SqlAssembly> Assemblies = new(concurrencyLevel: 1, capacity: 0, StringComparer.OrdinalIgnoreCase);

    // Real SQL Server hands a fresh database's first user assembly id 65536
    // (the shipped Microsoft.SqlServer.Types is 1; probed 2026-09-28), so the
    // counter sits one below it.
    private int nextAssemblyId = 65535;

    /// <summary>
    /// The database's master key, certificates and symmetric keys, surfaced by
    /// <c>sys.symmetric_keys</c>, <c>sys.certificates</c> and <c>sys.key_encryptions</c>.
    /// </summary>
    public readonly Schemas.EncryptionKeyStore EncryptionKeys;

    /// <summary>Allocates the next <c>sys.assemblies.assembly_id</c>.</summary>
    public int AllocateAssemblyId() => Interlocked.Increment(ref this.nextAssemblyId);

    /// <summary>
    /// Allocates the next full-text catalog id. Real SQL Server's
    /// <c>sys.fulltext_catalogs.fulltext_catalog_id</c> uses a separate
    /// numbering space starting at 5 (the first user catalog probe-confirmed
    /// at id 5); the simulator matches by seeding the counter so the first
    /// allocation returns 5.
    /// </summary>
    public int AllocateFullTextCatalogId() => Interlocked.Increment(ref this.nextFullTextCatalogId) + 4;

    /// <summary>The built-in <c>PRIMARY</c> filegroup's <c>data_space_id</c> (1).</summary>
    public const int PrimaryFilegroupId = 1;

    /// <summary>
    /// Per-database filegroups keyed by name (case-insensitive), value =
    /// <c>data_space_id</c>. Seeded with <c>PRIMARY = 1</c> (the built-in
    /// default filegroup every database carries). Additional filegroups
    /// register through <c>CREATE DATABASE</c>'s file list, <c>ALTER DATABASE
    /// … ADD FILEGROUP</c> and the bacpac loader's <c>SqlFilegroup</c> dispatch
    /// (<see cref="RegisterFilegroup"/>). Surfaced by
    /// <c>sys.filegroups</c> / <c>sys.data_spaces</c> and consumed by
    /// FILEGROUP-scoped extended properties (class 20 = DATASPACE, whose
    /// <c>major_id</c> is the <c>data_space_id</c>). There is no physical file
    /// model — the registry exists for catalog-view visibility + bacpac
    /// round-trip (DacFx re-emits a <c>SqlFilegroup</c> element per non-PRIMARY
    /// row) and partition schemes, which map partitions to filegroups; a
    /// table's or index's own <c>ON [filegroup]</c> isn't recorded.
    /// </summary>
    public readonly ConcurrentDictionary<string, int> Filegroups;

    /// <summary>
    /// Registers a filegroup by name (idempotent), returning its
    /// <c>data_space_id</c>. A name already present keeps its id; a new name
    /// gets one past the highest id held, so a removed filegroup's id comes
    /// back when it was the highest (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    public int RegisterFilegroup(string name)
    {
        lock (this.Filegroups)
            return this.Filegroups.GetOrAdd(name, _ => this.Filegroups.EnumerateValues().Max() + 1);
    }

    /// <summary>
    /// The <c>data_space_id</c> of the default filegroup, the one
    /// <c>ALTER DATABASE … MODIFY FILEGROUP … DEFAULT</c> names: <c>PRIMARY</c>
    /// until then. A table created without <c>ON</c> doesn't record it (see
    /// <see cref="Filegroups"/>).
    /// </summary>
    public int DefaultFilegroupId = PrimaryFilegroupId;

    /// <summary>
    /// The <c>data_space_id</c> of the database's <c>MEMORY_OPTIMIZED_DATA</c>
    /// filegroup, 0 while it has none. A database holds at most one (Msg
    /// 10797), and its files are the containers memory-optimized tables need
    /// (Msg 41337 without one). It can't be removed short of dropping the
    /// database.
    /// </summary>
    public int MemoryOptimizedFilegroupId;

    /// <summary>
    /// The <c>data_space_id</c>s of the filegroups marked <c>READ_ONLY</c>,
    /// whose files refuse change; read and written under a lock on
    /// <see cref="Filegroups"/>.
    /// </summary>
    public readonly HashSet<int> ReadOnlyFilegroups = [];

    /// <summary>The <c>data_space_id</c>s of the filegroups marked <c>AUTOGROW_ALL_FILES</c>, under the same lock.</summary>
    public readonly HashSet<int> AutogrowAllFilesFilegroups = [];

    /// <summary>The name of filegroup <paramref name="dataSpaceId"/>, null for none.</summary>
    public string? FilegroupName(int dataSpaceId)
    {
        foreach (var (name, id) in this.Filegroups)
        {
            if (id == dataSpaceId)
                return name;
        }
        return null;
    }

    /// <summary>Whether the filegroup <paramref name="dataSpaceId"/> is marked <c>READ_ONLY</c>.</summary>
    public bool IsFilegroupReadOnly(int dataSpaceId)
    {
        lock (this.Filegroups)
            return this.ReadOnlyFilegroups.Contains(dataSpaceId);
    }

    /// <summary>Whether the filegroup <paramref name="dataSpaceId"/> is marked <c>AUTOGROW_ALL_FILES</c>.</summary>
    public bool IsFilegroupAutogrowAllFiles(int dataSpaceId)
    {
        lock (this.Filegroups)
            return this.AutogrowAllFilesFilegroups.Contains(dataSpaceId);
    }

    /// <summary>The file named <paramref name="name"/> under the database's collation, trailing spaces ignored; null when none is.</summary>
    public DatabaseFile? FindFile(string name)
    {
        lock (this.Files)
        {
            foreach (var file in this.Files)
            {
                if (this.Collation.Equals(file.Name, name))
                    return file;
            }
        }
        return null;
    }

    /// <summary>The file whose <c>file_id</c> is <paramref name="fileId"/>, or null.</summary>
    public DatabaseFile? FindFile(int fileId)
    {
        lock (this.Files)
            return this.Files.Find(file => file.FileId == fileId);
    }

    /// <summary>The database this one is a database snapshot of, null for any other.</summary>
    public Database? SnapshotOf;

    /// <summary>A database snapshot's own files, where <see cref="Files"/> are its source's as its catalog has them.</summary>
    public DatabaseFile[] SnapshotFiles = [];

    /// <summary>What a database snapshot was built from, which the way back to it restores.</summary>
    internal Storage.Backup.DatabaseImage? SnapshotImage;

    /// <summary>The block of the source's log a database snapshot split from it at.</summary>
    public long SnapshotLogBlock;

    /// <summary>The files the database has on the server's disk: a snapshot's own.</summary>
    public DatabaseFile[] FilesOnDisk() => this.SnapshotOf is null ? this.FilesInOrder() : this.SnapshotFiles;

    /// <summary>A snapshot of <see cref="Files"/> in <c>file_id</c> order, for the surfaces that enumerate them.</summary>
    public DatabaseFile[] FilesInOrder()
    {
        lock (this.Files)
            return [.. this.Files.OrderBy(file => file.FileId)];
    }

    private int nextXmlCollectionId = 65535;

    /// <summary>
    /// Allocates the next XML schema collection id. Real SQL Server's
    /// <c>sys.xml_schema_collections.xml_collection_id</c> uses a high-range
    /// numbering with the first user collection at id 65536 (probe-confirmed
    /// against SQL Server 2025). The counter is seeded at 65535 so the first
    /// allocation returns 65536, matching that convention.
    /// </summary>
    public int AllocateXmlCollectionId() =>
        this.RestoredXmlCollectionIds is { Count: > 0 } restored ? restored.Dequeue() : Interlocked.Increment(ref this.nextXmlCollectionId);

    private int nextXmlComponentId = 65535;

    /// <summary>
    /// Draws <paramref name="count"/> consecutive XML schema component ids,
    /// answering the first: one database-wide counter from 65536 that every
    /// collection's <c>CREATE</c> and <c>ALTER … ADD</c> draw from in turn,
    /// never reused after a drop (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    public int AllocateXmlComponentIds(int count) => Interlocked.Add(ref this.nextXmlComponentId, count) - count + 1;

    /// <summary>
    /// The database's partition functions by name, compared under its
    /// collation. A partition function isn't a schema object: its name is
    /// one-part and database-wide.
    /// </summary>
    public readonly ConcurrentDictionary<string, Schemas.PartitionFunction> PartitionFunctions;

    /// <summary>
    /// The database's partition schemes by name, compared under its collation;
    /// a scheme's name may not repeat a filegroup's (<see cref="Filegroups"/>).
    /// </summary>
    public readonly ConcurrentDictionary<string, Schemas.PartitionScheme> PartitionSchemes;

    /// <summary>
    /// The database's plan guides by name, compared under its collation;
    /// <c>sys.plan_guides</c> lists them in id order.
    /// </summary>
    public readonly ConcurrentDictionary<string, Schemas.PlanGuide> PlanGuides;

    /// <summary>
    /// The last id a plan guide took. A <c>SQL</c> or <c>TEMPLATE</c> guide
    /// steps it by two and an <c>OBJECT</c> guide by one, so a database's
    /// first guide is 65537 or 65536 (probed 2026-10-15 against SQL Server
    /// 2025).
    /// </summary>
    public int LastPlanGuideId = 65535;

    /// <summary>
    /// The database's audit specifications by name, compared under its
    /// collation; <c>sys.database_audit_specifications</c> lists them in id
    /// order. A backup carries them, so a restore brings each back with its
    /// id, dates, state and the audit GUID it names.
    /// </summary>
    public readonly ConcurrentDictionary<string, Audit.AuditSpecification> AuditSpecifications;

    /// <summary>
    /// The last id an audit specification in the database took, from 65536
    /// and never reused, a refused <c>CREATE</c> spending one; <c>master</c>'s
    /// numbers the server audit specifications too (probed 2026-10-17
    /// against SQL Server 2025).
    /// </summary>
    public int LastAuditSpecificationId = 65535;

    private int nextPartitionFunctionId = 65535;

    private int nextPartitionSchemeId = 65600;

    /// <summary>
    /// Allocates the next partition function id: 65536 first, one up per
    /// <c>CREATE PARTITION FUNCTION</c> that got past its parse, failed or not,
    /// and never reused after a drop (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    public int AllocatePartitionFunctionId() => Interlocked.Increment(ref this.nextPartitionFunctionId);

    /// <summary>
    /// Allocates the next partition scheme <c>data_space_id</c>: 65601 first,
    /// one up per allocation and never reused (probed 2026-09-27 against SQL
    /// Server 2025); which failures consume one is the caller's ordering.
    /// </summary>
    public int AllocatePartitionSchemeId() => Interlocked.Increment(ref this.nextPartitionSchemeId);

    /// <summary>
    /// The database's id allocators and counters, which a backup carries so a
    /// restored database hands out the ids and values the source would have
    /// handed out next.
    /// </summary>
    internal long[] CaptureCounters() =>
    [
        Volatile.Read(ref this.nextSchemaId), Volatile.Read(ref this.nextObjectId), Volatile.Read(ref this.nextUserTypeId),
        Volatile.Read(ref this.nextPrincipalId), Volatile.Read(ref this.nextFullTextCatalogId), Volatile.Read(ref this.nextAssemblyId),
        Volatile.Read(ref this.nextXmlCollectionId), Volatile.Read(ref this.nextPartitionFunctionId), Volatile.Read(ref this.nextPartitionSchemeId),
        Interlocked.Read(ref this.rowVersionCounter), Interlocked.Read(ref this.changeTrackingVersion),
        Volatile.Read(ref this.EncryptionKeys.LastCertificateId), Volatile.Read(ref this.EncryptionKeys.LastSymmetricKeyId),
        Volatile.Read(ref this.EncryptionKeys.LastAsymmetricKeyId), Volatile.Read(ref this.nextXmlComponentId),
        Volatile.Read(ref this.rowsetsRenewed),
    ];

    /// <summary>
    /// Restores what <see cref="CaptureCounters"/> captured; with
    /// <paramref name="raiseOnly"/>, only the id allocators an id handed out
    /// since passed are left where they stand.
    /// </summary>
    internal void RestoreCounters(long[] counters, bool raiseOnly = false)
    {
        static void Set(ref int field, long value, bool raiseOnly) => field = raiseOnly ? Math.Max(field, (int)value) : (int)value;

        Set(ref this.nextSchemaId, counters[0], raiseOnly);
        Set(ref this.nextObjectId, counters[1], raiseOnly);
        Set(ref this.nextUserTypeId, counters[2], raiseOnly);
        Set(ref this.nextPrincipalId, counters[3], raiseOnly);
        Set(ref this.nextFullTextCatalogId, counters[4], raiseOnly);
        Set(ref this.nextAssemblyId, counters[5], raiseOnly);
        Set(ref this.nextXmlCollectionId, counters[6], raiseOnly);
        Set(ref this.nextPartitionFunctionId, counters[7], raiseOnly);
        Set(ref this.nextPartitionSchemeId, counters[8], raiseOnly);
        _ = Interlocked.Exchange(ref this.rowVersionCounter, counters[9]);
        _ = Interlocked.Exchange(ref this.changeTrackingVersion, counters[10]);
        Set(ref this.EncryptionKeys.LastCertificateId, counters[11], raiseOnly);
        Set(ref this.EncryptionKeys.LastSymmetricKeyId, counters[12], raiseOnly);
        Set(ref this.EncryptionKeys.LastAsymmetricKeyId, counters[13], raiseOnly);
        Set(ref this.nextXmlComponentId, counters[14], raiseOnly);
        Set(ref this.rowsetsRenewed, counters[15], raiseOnly);
    }
}

/// <summary>
/// Identifies one entry in <see cref="Database.ExtendedProperties"/>.
/// <see cref="Class"/> follows real SQL Server's <c>sys.extended_properties.class</c>:
/// 0 = DATABASE, 1 = OBJECT_OR_COLUMN, 2 = PARAMETER, 3 = SCHEMA, 6 = TYPE,
/// 7 = INDEX, 8 = TYPE_COLUMN, 10 = XML_SCHEMA_COLLECTION, 20 = DATASPACE.
/// <see cref="MajorId"/> identifies the target — the object_id for classes
/// 1 / 2 / 7, schema_id for 3, user_type_id for 6 / 8, the collection id for
/// 10, data_space_id for 20, and 0 for class 0. <see cref="MinorId"/> is the
/// 1-based column, parameter or index id beneath it, else 0. <see cref="Name"/> is the user-supplied property name
/// (e.g. <c>MS_Description</c>) — compared case-insensitively per real
/// SQL Server semantics.
/// </summary>
internal readonly struct ExtendedPropertyKey(byte @class, int majorId, int minorId, string name) : IEquatable<ExtendedPropertyKey>
{
    public readonly byte Class = @class;
    public readonly int MajorId = majorId;
    public readonly int MinorId = minorId;
    public readonly string Name = name;

    public bool Equals(ExtendedPropertyKey other) =>
        this.Class == other.Class
        && this.MajorId == other.MajorId
        && this.MinorId == other.MinorId
        && BuiltInToken.Equals(this.Name, other.Name);

    public override bool Equals(object? obj) => obj is ExtendedPropertyKey other && this.Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(this.Class, this.MajorId, this.MinorId, BuiltInToken.GetHashCode(this.Name));
}
