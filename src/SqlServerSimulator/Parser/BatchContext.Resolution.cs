using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;
using System.Collections.Concurrent;

namespace SqlServerSimulator.Parser;

// The resolver contract the parser depends on: temp-table, table-variable and
// schema-qualified name resolution for every kind of schema object, synonyms,
// catalog views, linked-server and remote tables, and ParseObjectName.
internal sealed partial class BatchContext
{
    /// <summary>
    /// Recognizes a local temp-table name (<c>#foo</c>, including bare
    /// <c>#</c>). Global temps (<c>##foo</c>) are recognized by
    /// <see cref="IsGlobalTempName(string)"/> instead. The rule: leading
    /// <c>#</c>, second char is not <c>#</c>.
    /// </summary>
    public static bool IsLocalTempName(string name) =>
        name.Length >= 1 && name[0] == '#' && (name.Length == 1 || name[1] != '#');

    /// <summary>
    /// Recognizes a global temp-table name (<c>##foo</c>, including bare
    /// <c>##</c> — probe-confirmed against SQL Server 2025 that two-char
    /// <c>##</c> is a valid table name). Rule: at least two characters,
    /// both <c>#</c>.
    /// </summary>
    public static bool IsGlobalTempName(string name) =>
        name.Length >= 2 && name[0] == '#' && name[1] == '#';

    /// <summary>
    /// Recognizes a table-variable name (<c>@foo</c>). Used by DML / FROM
    /// resolution to route 1-part references with a leading <c>@</c> to
    /// <see cref="TableVariables"/> instead of the regular schema/temp lookup.
    /// </summary>
    /// <remarks>
    /// A delimited <c>[@foo]</c> is an ordinary name, a table's or a
    /// procedure's (probed 2026-12-27 against SQL Server 2025; tSQLt names its
    /// annotations so).
    /// </remarks>
    public static bool IsTableVariableName(MultiPartName name) =>
        name is { Count: 1, LeafDelimited: false, Leaf: ['@', _, ..] };

    /// <summary>
    /// When non-null, every base <see cref="HeapTable"/> and every
    /// <see cref="View"/> resolved during parsing is recorded here. Set only
    /// while collecting an indexed view's base-table dependencies at CREATE
    /// INDEX-on-view time (<c>Simulation.IndexedViews.cs</c>); null on the hot
    /// path, so normal parsing pays a single null check.
    /// </summary>
    public (HashSet<HeapTable> Tables, HashSet<View> Views)? DependencySink;

    /// <summary>
    /// Resolves <paramref name="name"/> against the right table dictionary —
    /// the connection's <see cref="SimulatedDbConnection.TempTables"/> for
    /// <c>#foo</c> names, otherwise the named schema (or the unqualified search,
    /// <see cref="TryResolveUnqualified"/>) plus the simulation's flat
    /// system-table dict. Centralizes the routing
    /// rule so callsites (SELECT/INSERT/UPDATE/DELETE/MERGE name lookups,
    /// <c>IDENT_CURRENT</c>, <c>SET IDENTITY_INSERT</c>) stay uniform.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Resolution by <see cref="MultiPartName.Count"/>:
    /// </para>
    /// <list type="bullet">
    /// <item>1-part <c>t</c> — temp dict (if <c>#</c>-prefixed); else default
    /// schema then system tables.</item>
    /// <item>2-part <c>schema.t</c> — named schema; falls through to false
    /// when the schema doesn't exist or doesn't hold a table by that name.
    /// System tables are <em>not</em> reachable through a schema qualifier.</item>
    /// <item>3-part <c>db.schema.t</c> — same as 2-part, in the database the
    /// name gives.</item>
    /// <item>4-part <c>server.db.schema.t</c> — false: a linked server's table
    /// is no local one, and the callsites that take one resolve it first.</item>
    /// </list>
    /// <para>
    /// For <c>#</c>-prefixed leaves a qualifier is cosmetic and ignored —
    /// matches probe-confirmed behavior for <c>tempdb..#foo</c> /
    /// <c>tempdb.dbo.#foo</c> in DROP TABLE; the connection's temp-table dict
    /// is the routing key regardless of preceding segments.
    /// </para>
    /// </remarks>
    public bool TryResolveTable(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HeapTable? table)
    {
        if (!this.TryResolveTableCore(name, out table))
            return false;
        // A natively compiled module reaches memory-optimized tables only
        // (Msg 10775 as it binds at CREATE, naming the table as written —
        // probed 2026-10-02 against SQL Server 2025).
        if (this.NativelyCompiledBody && this.CreateTimeBinding && !table.IsMemoryOptimized && !table.IsTableVariable)
            throw SimulatedSqlException.NativeModuleDiskTable(name.ToString());
        return true;
    }

    /// <summary>
    /// <see cref="TryResolveTable"/> without the lookup's Sch-S, for a
    /// statement that locks the table it finds for a change, as real asks for
    /// the change's lock alone: it waits for the table, not for the name, and
    /// looks again at what the name means once it has the lock.
    /// </summary>
    public bool TryFindTableToLock(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HeapTable? table)
    {
        this.locksWhatItFinds = true;
        try
        {
            return this.TryResolveTable(name, out table);
        }
        finally
        {
            this.locksWhatItFinds = false;
        }
    }

    private bool locksWhatItFinds;

    /// <summary>
    /// Notes that the statement parsing binds <paramref name="frame"/>'s
    /// <c>inserted</c> or <c>deleted</c>: a kept pair the firing holds, whose
    /// statement plans the next firing holding it replays
    /// (<see cref="StatementPseudoTables"/>), or tables of the firing's own,
    /// which no plan can serve again (<see cref="StatementBindsFiringPseudoTables"/>).
    /// A SQLCLR routine's context-connection command takes the second way:
    /// its text is a batch of its own, whose plans aren't the trigger's.
    /// </summary>
    private void NotePseudoTableRead(TriggerFrame frame)
    {
        if (frame.PseudoTables is { } kept && !this.IsContextConnectionCommand)
        {
            this.StatementPseudoTables = kept;
            return;
        }
        this.HasSessionScopedReference = true;
        this.StatementBindsFiringPseudoTables = true;
    }

    private bool TryResolveTableCore(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HeapTable? table)
    {
        // Trigger pseudo-tables INSERTED / DELETED resolve first when a
        // trigger body is in flight. 1-part names only (probe-confirmed:
        // qualified `dbo.inserted` raises Msg 208 in real SQL Server).
        // Pseudo-tables are batch-local materializations — no Sch-S needed
        // (no DDL can target them).
        if (this.TriggerFrame is { } triggerFrame && name.Count == 1)
        {
            if (BuiltInToken.Equals(name.Leaf, "inserted") && triggerFrame.Inserted is { } ins)
            {
                this.NotePseudoTableRead(triggerFrame);
                table = ins;
                return true;
            }
            if (BuiltInToken.Equals(name.Leaf, "deleted") && triggerFrame.Deleted is { } del)
            {
                this.NotePseudoTableRead(triggerFrame);
                table = del;
                return true;
            }
        }

        // A view's or function's body can't read a temp table (probed
        // 2026-10-01 against SQL Server 2025).
        if (IsLocalTempName(name.Leaf) || IsGlobalTempName(name.Leaf))
        {
            if (this.Parser.BindingViewDefinition)
                throw SimulatedSqlException.ViewOnTemporaryTable();
            if (this.UdfFrame is not null)
                throw SimulatedSqlException.TemporaryTableInFunction();
        }

        if (IsLocalTempName(name.Leaf))
        {
            // Temp tables are session-local; no other connection can DROP
            // them, so Sch-S acquisition is unnecessary (and would be a
            // self-conflict-free no-op anyway). Session-scoped: the parsed
            // Selection binds the specific HeapTable instance from THIS
            // connection's TempTables dict, so a cross-session plan-cache
            // replay would project the wrong table.
            this.ResolvedTempTable = true;
            this.CurrentStatement.ReadsTemporaryObject = true;
            // sp_describe_undeclared_parameters sees none of the session's
            // (probed 2026-12-30 against SQL Server 2025), which is why pyodbc
            // sends a None for a temporary table's column as a varchar.
            if (this.DescribedParameters is { HidesTemporaryTables: true })
            {
                this.HasSessionScopedReference = true;
                table = null;
                return false;
            }
            if (this.Connection.TempTables.TryGetValue(name.Leaf, out table) && this.StatementTempTables is { } bound)
                bound.Add((name.Leaf, table));
            else
                this.HasSessionScopedReference = true;
            return table is not null;
        }

        if (IsGlobalTempName(name.Leaf))
        {
            // Global temp tables live on the simulation; the qualifier is
            // cosmetic and ignored (probe-confirmed `tempdb..##q` works the
            // same as `##q`). Sch-S acquisition is skipped — the connection-
            // dispose cleanup is the only DDL that races with reads, and it
            // walks the dict under TryRemove which is atomic against
            // resolution lookups. The binding still captures a specific
            // HeapTable instance whose drop/recreate cycle isn't
            // SchemaVersion-tracked, so the plan-cache treats it as
            // session-scoped and declines.
            this.HasSessionScopedReference = true;
            this.ResolvedTempTable = true;
            this.CurrentStatement.ReadsTemporaryObject = true;
            return this.Connection.Simulation.GlobalTempTables.TryGetValue(name.Leaf, out table);
        }

        // Table-variable routing: @-prefixed leaves are per-batch, 1-part-only
        // (probe-confirmed: dbo.@t raises Msg 102 at parse). Dict key is the
        // @-stripped name (matches Variables dict convention). Table variables
        // are per-batch — no concurrency, no Sch-S. Strictly batch-scoped, so
        // any cached plan referencing one is invalid the moment it leaves the
        // owning batch.
        if (IsTableVariableName(name))
        {
            this.CurrentStatement.ReadsTemporaryObject = true;
            this.CurrentStatement.ReadsTableVariable = true;
            // Bound as a #temp table is; a parameter's rows belong to the call.
            if (this.TryGetTableVariable(name.Leaf[1..], out table) && !table.IsTableValuedParameter && this.StatementTempTables is { } bound)
                bound.Add((name.Leaf, table));
            else
                this.HasSessionScopedReference = true;
            return table is not null;
        }

        if (!this.TryResolveSchema(name, out var schema))
        {
            table = null;
            return false;
        }

        if (schema.HeapTables.TryGetValue(name.Leaf, out table))
        {
            this.CurrentStatement.ReadsPermanentObject = true;
            if (!this.LockResolved(schema.HeapTables, name.Leaf, table))
                return this.TryResolveTable(name, out table);
            _ = this.DependencySink?.Tables.Add(table);
            return true;
        }

        // Synonym redirect: `FROM syn` where `syn FOR t` resolves through to
        // the base table (recursing so a schema-qualified base routes too).
        // A synonym whose base is a view returns false here and is picked up
        // by the caller's TryResolveView, which applies the same redirect.
        if (this.TryRedirectThroughSynonym(schema, name, out var tableBase))
            return this.TryResolveTable(tableBase, out table);

        table = null;
        return false;
    }

    /// <summary>
    /// The database a written object name targets — the one a three-part
    /// name's leading segment resolves to, else <see cref="CurrentDatabase"/>.
    /// The pre-resolution counterpart to <see cref="DatabaseFor(SchemaObject)"/>:
    /// the DDL permission gates need the target database before the schema
    /// lookup that would produce an object to read it off. An unrecognized
    /// database segment falls back to the session's, leaving the miss for the
    /// caller's own resolution step to report.
    /// </summary>
    public Database DatabaseForName(MultiPartName name) =>
        name.Count == 3 && this.Connection.Simulation.Databases.TryGetValue(name[0], out var database)
            ? database
            : this.CurrentDatabase;

    /// <summary>
    /// Schema an unqualified name resolves to while a <c>CREATE SCHEMA
    /// &lt;name&gt; &lt;element&gt; …</c> element list is being bound — the
    /// schema being created rather than the principal's default. Real scopes the elements that
    /// way (probe-confirmed: an element's <c>CREATE TABLE t</c> lands in the new
    /// schema and a sibling <c>GRANT SELECT ON t</c> grants on it), and routing
    /// it through the one place unqualified names bind is what makes creation
    /// sites and reference sites agree. Null everywhere else.
    /// </summary>
    internal string? CreateSchemaElementScope;

    /// <summary>
    /// The schema a <c>CREATE SCHEMA</c> statement creates, while the compile
    /// pass walks its element list without creating it, so an element naming
    /// it as a qualifier defers to the run. Null everywhere else.
    /// </summary>
    internal string? SchemaCompiledUncreated;

    /// <summary>
    /// The schema a module body's unqualified references search before
    /// <c>dbo</c>: the module's own, whoever calls it — set on the batch a
    /// procedure, function, trigger or view body binds and runs in. Real binds
    /// a body's queries and DML (tables, views, functions, sequences, synonyms,
    /// types) this way, while its DDL, its <c>EXEC</c> of a procedure, the
    /// catalog functions it calls and the dynamic SQL it runs resolve through
    /// the caller's default schema, and an unqualified <c>CREATE</c> lands in
    /// the caller's (probed 2026-10-04 against SQL Server 2025). Null outside
    /// a module body.
    /// </summary>
    public Schema? ModuleSchema;

    /// <summary>
    /// The schema of the module a <c>CREATE</c> / <c>ALTER</c> statement is
    /// defining, which the body binds through as <see cref="ModuleSchema"/> when
    /// the statement checks it, and the types of its parameters and of what it
    /// returns resolve through as well (probed 2026-12-27 against SQL Server
    /// 2025). Set as the statement resolves the module's name.
    /// </summary>
    public Schema? DefiningModuleSchema;

    /// <summary>
    /// Refuses the three-part name a <c>CREATE TABLE</c>, <c>SELECT …
    /// INTO</c>, <c>ALTER TABLE</c> or <c>TRUNCATE TABLE</c> gives its table
    /// when the database isn't there, which real does as the batch compiles,
    /// in a branch not taken too, and for a module as it is called (probed
    /// 2027-01-01 against SQL Server 2025).
    /// </summary>
    public void RequireNamedDatabase(MultiPartName table)
    {
        if (table.Count == 3 && table[0] is { Length: > 0 } database && !table.Leaf.StartsWith('#') && !(this.CreateTimeBinding && !this.CompilingForRun)
            && !this.Connection.Simulation.Databases.ContainsKey(database))
        {
            throw SimulatedSqlException.NamedDatabaseMissing(database);
        }
    }

    /// <summary>
    /// Set by the dispatch loop for a statement that resolves its names as the
    /// caller does even inside a module body (see <see cref="ModuleSchema"/>):
    /// DDL, <c>EXEC</c> and the permission statements.
    /// </summary>
    public bool SuspendsModuleSchema;

    /// <summary>
    /// <see cref="DefaultSchemaName"/> as the batch began, which is what a
    /// <c>DECLARE</c>'s type binds through: real binds a batch's declarations
    /// when it compiles, so an <c>EXECUTE AS</c> earlier in the same batch
    /// doesn't reach them, where a query it recompiles per statement follows
    /// the switch (probed 2026-10-04 against SQL Server 2025). Taken as the
    /// batch dispatches its first statement; null before.
    /// </summary>
    public string? CompiledDefaultSchemaName;

    /// <summary>
    /// <see cref="DefaultSchemaName"/> and the identity and database it was
    /// derived for, null until first asked or seeded.
    /// </summary>
    private (string Name, SessionSecurityContext Security, int Generation, Database Database)? defaultSchema;

    /// <summary>
    /// The effective principal's default schema in <see cref="CurrentDatabase"/>
    /// (<see cref="SessionSecurityContext.EffectiveDefaultSchemaName"/>) — what an
    /// unqualified name searches before <c>dbo</c> outside a module body, and
    /// where an unqualified <c>CREATE</c> lands. Derived once per identity
    /// (<see cref="SessionSecurityContext.Generation"/>) and database, or seeded
    /// from the plan-cache key the batch took (<see cref="SeedDefaultSchemaName"/>).
    /// </summary>
    public string DefaultSchemaName
    {
        get
        {
            var security = this.Connection.Security;
            var database = this.CurrentDatabase;
            if (this.defaultSchema is { } cached
                && cached.Generation == security.Generation
                && ReferenceEquals(cached.Database, database)
                && ReferenceEquals(cached.Security, security))
            {
                return cached.Name;
            }
#if DEBUG
            // A key component (PlanCacheKey.DefaultSchemaName) that
            // MayCacheStatementPlan re-checks per statement, so a parse reading it
            // decides nothing a principal with another default schema could
            // replay.
            using var excused = PlanCacheCaptureAudit.SuspendPrincipalWatch();
#endif
            var name = this.Connection.ReplayDefaultSchema ?? security.EffectiveDefaultSchemaName(database);
            this.defaultSchema = (name, security, security.Generation, database);
            return name;
        }
    }

    /// <summary>Takes <paramref name="name"/> as <see cref="DefaultSchemaName"/> for the session's identity and database as they stand.</summary>
    public void SeedDefaultSchemaName(string name)
    {
        var security = this.Connection.Security;
        this.defaultSchema = (name, security, security.Generation, this.CurrentDatabase);
    }

    /// <summary>
    /// The schema of <see cref="CurrentDatabase"/> named <see cref="DefaultSchemaName"/>,
    /// or null when the principal's <c>DEFAULT_SCHEMA</c> names none —
    /// <c>SCHEMA_NAME()</c> / <c>SCHEMA_ID()</c> with no argument.
    /// </summary>
    public Schema? DefaultSchema =>
        this.CurrentDatabase.Schemas.TryGetValue(this.DefaultSchemaName, out var schema) ? schema : null;

    /// <summary>
    /// Resolves <paramref name="name"/> to the <see cref="Schema"/> an object
    /// reference lives in. Returns false when the schema doesn't exist, when a
    /// 3-part name's db segment doesn't match any database in
    /// <see cref="Simulation.Databases"/>, or when the name is 4-part, a linked
    /// server's object living in no local schema. 3-part names route to the
    /// named database, enabling cross-database SELECT / JOIN / catalog-view
    /// inspection and DML; the returned <see cref="Schema"/> carries its owning
    /// <see cref="Database"/> via <see cref="Schema.Database"/> so callers
    /// (catalog-view enumerators, constraint-violation error messages, etc.)
    /// can scope correctly. A 1-part name — and a <c>db..name</c> one —
    /// resolves through <see cref="TryResolveUnqualified"/>, to the first of
    /// the searched schemas holding an object of that name, else <c>dbo</c>.
    /// A <c>CREATE</c> asks <see cref="TryResolveCreateSchema"/> instead.
    /// </summary>
    public bool TryResolveSchema(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema) =>
        this.TryResolveSchemaCore(name, static (candidate, leaf) => candidate.HoldsObjectNamed(leaf), callerScope: false, types: false, NameSpace.Objects, out schema);

    /// <summary>
    /// Resolves <paramref name="name"/> to a Service Broker queue — one a
    /// statement created, or one real ships in <c>dbo</c> — without creating
    /// the database's broker state for a name that can't be one.
    /// </summary>
    public bool TryResolveQueue(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ServiceQueue? queue)
    {
        queue = null;
        if (name.Count > 3 || IsLocalTempName(name.Leaf) || IsGlobalTempName(name.Leaf) || name.Leaf.StartsWith('@'))
            return false;
        if (!this.TryResolveSchema(name, out var schema))
            return false;
        if (schema.Queues.TryGetValue(name.Leaf, out queue))
            return true;
        if (schema.SchemaId != Database.DboSchemaId || !DatabaseBroker.IsSystemQueueName(name.Leaf))
            return false;
        queue = schema.Database.ServiceBroker.FindQueue(schema, name.Leaf);
        return queue is not null;
    }

    /// <summary>
    /// The rowset of the queue <paramref name="name"/> resolves to (see
    /// <see cref="TryResolveQueue"/>), read under the <c>SELECT</c>
    /// permission a table's read takes.
    /// </summary>
    public bool TryResolveQueueRowset(
        MultiPartName name,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CatalogView? rowset,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Database? database)
    {
        rowset = null;
        database = null;
        if (!this.TryResolveQueue(name, out var queue))
            return false;
        PermissionEnforcement.CheckWhileParsing(this, "SELECT", name, queue);
        database = queue.Schema.Database;
        rowset = BuiltInResources.QueueRowset(queue);
        return true;
    }

    /// <summary>
    /// <see cref="TryResolveSchema"/> as the caller
    /// resolves, ignoring <see cref="ModuleSchema"/>: a procedure an
    /// <c>EXEC</c> names, and the name a catalog function (<c>OBJECT_ID</c>,
    /// <c>COL_LENGTH</c>, …) reads at run time.
    /// </summary>
    public bool TryResolveCallerSchema(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema) =>
        this.TryResolveSchemaCore(name, static (candidate, leaf) => candidate.HoldsObjectNamed(leaf), callerScope: true, types: false, NameSpace.Objects, out schema);

    /// <summary>
    /// <see cref="TryResolveSchema"/> for a type
    /// name, searching the type namespace (table and alias types) and binding
    /// a batch's unqualified type through <see cref="CompiledDefaultSchemaName"/>.
    /// </summary>
    public bool TryResolveTypeSchema(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema) =>
        this.TryResolveSchemaCore(name, static (candidate, leaf) => candidate.HoldsTypeNamed(leaf), callerScope: false, types: true, NameSpace.Types, out schema);

    /// <summary>
    /// <see cref="TryResolveSchema"/> — or with <paramref name="types"/>
    /// <see cref="TryResolveCallerTypeSchema"/> — for a statement about to
    /// change the object under the name, which then waits on the name in
    /// <see cref="LockDefinitionName"/> rather than here.
    /// </summary>
    public bool TryResolveSchemaToChange(MultiPartName name, bool types, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema) =>
        types
            ? this.TryResolveSchemaOf(name, static (candidate, leaf) => candidate.HoldsTypeNamed(leaf), callerScope: true, types: false, out schema)
            : this.TryResolveSchemaOf(name, static (candidate, leaf) => candidate.HoldsObjectNamed(leaf), callerScope: false, types: false, out schema);

    /// <summary>
    /// <see cref="TryResolveTypeSchema"/> as the caller resolves a type name
    /// when the statement runs — <c>DROP TYPE</c>, <c>TYPE_ID</c>,
    /// <c>TYPEPROPERTY</c> — through the principal's default schema as it
    /// stands rather than as the batch compiled.
    /// </summary>
    public bool TryResolveCallerTypeSchema(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema) =>
        this.TryResolveSchemaCore(name, static (candidate, leaf) => candidate.HoldsTypeNamed(leaf), callerScope: true, types: false, NameSpace.Types, out schema);

    /// <summary>
    /// <see cref="TryResolveTypeSchema"/> for an XML schema collection, whose
    /// names are a namespace of their own.
    /// </summary>
    public bool TryResolveXmlSchemaCollectionSchema(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema) =>
        this.TryResolveSchemaCore(name, static (candidate, leaf) => candidate.XmlSchemaCollections.ContainsKey(leaf), callerScope: false, types: true, NameSpace.Other, out schema);

    /// <summary>The namespace a schema resolution looks a name up in, which says whose uncommitted changes it waits on.</summary>
    private enum NameSpace
    {
        Objects,
        Types,
        Other,
    }

    /// <summary>
    /// Resolves <paramref name="name"/>'s schema and waits on another
    /// transaction's uncommitted change to the name where no object answers to
    /// it (<see cref="AwaitDefinitionName"/>) — a dropped object's, or a
    /// renamed one's old name — while the batch compiles too (probed
    /// 2026-12-30 against SQL Server 2025), but under
    /// <see cref="LeavesNameWait"/>. A type name waits whether or not a
    /// type answers to it, since its reference takes no lock of its own.
    /// </summary>
    private bool TryResolveSchemaCore(MultiPartName name, Func<Schema, string, bool> holds, bool callerScope, bool types, NameSpace nameSpace, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema)
    {
        if (!this.TryResolveSchemaOf(name, holds, callerScope, types, out schema))
            return false;
        switch (nameSpace)
        {
            case NameSpace.Objects when !this.LeavesNameWait && !schema.DefinitionLocks.IsEmptyLockFree() && !holds(schema, name.Leaf):
                this.AwaitDefinitionName(schema.DefinitionLocks, name.Leaf);
                break;
            case NameSpace.Types:
                this.AwaitDefinitionName(schema.TypeDefinitionLocks, name.Leaf);
                break;
        }
        return true;
    }

    /// <summary>
    /// Set while a name is looked up without waiting for another session's
    /// change to it: ahead of the lookup that does wait, or, as the batch
    /// compiles, for the two references real finds only as they run, an
    /// <c>EXEC</c>'s procedure and the target of an <c>INSERT … VALUES</c>
    /// without a column list (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    public bool LeavesNameWait;

    private bool TryResolveSchemaOf(MultiPartName name, Func<Schema, string, bool> holds, bool callerScope, bool types, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema)
    {
        if (name.Count >= 4)
        {
            schema = null;
            return false;
        }
        var database = this.CurrentDatabase;
        if (name.Count == 3)
        {
            // 3-part name: route to the named database (which may be the
            // current one or any other instance-hosted database). Missing
            // database returns false — the caller surfaces Msg 208 the same
            // way a missing table does, matching real SQL Server.
            if (!this.Connection.Simulation.Databases.TryGetValue(name[0], out database))
            {
                schema = null;
                return false;
            }
            // An offline database refuses the reference as the statement runs,
            // so an untaken branch naming it compiles (probed 2026-10-10
            // against SQL Server 2025).
            if (!this.IsSkipping)
                database.RejectWhenOffline(this.Connection);
        }
        database.EnsureSeeded();
        return name.Count == 1 || name.SchemaOmitted
            ? this.TryResolveUnqualified(database, name.Leaf, holds, callerScope, types, out schema)
            : this.TryFindSchema(database, name.ImmediateQualifier!, out schema);
    }

    /// <summary>
    /// Finds the schema <paramref name="name"/> names, or waits for the
    /// transaction whose uncommitted <c>DROP SCHEMA</c> or rolled-back
    /// <c>CREATE SCHEMA</c> holds the name, and looks again.
    /// </summary>
    public bool TryFindSchema(Database database, string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema) =>
        database.Schemas.TryGetValue(name, out schema)
        || (this.AwaitSecurity(database.SecurityLocks, new(SecurityThing.SchemaName, name: name)) && database.Schemas.TryGetValue(name, out schema));

    /// <summary>
    /// The schema of <paramref name="database"/> an unqualified
    /// <paramref name="leaf"/> resolves into: the first searched schema
    /// <paramref name="holds"/> it in, else <c>dbo</c>. Real searches one schema
    /// before <c>dbo</c> — the module's (<see cref="ModuleSchema"/>) for a
    /// module body's references, otherwise the principal's default
    /// (<see cref="DefaultSchemaName"/>) — and an object of any kind there
    /// shadows <c>dbo</c>'s; a principal's default searches only its own
    /// database. A <c>CREATE SCHEMA</c> element list searches the new schema
    /// alone (<see cref="CreateSchemaElementScope"/>).
    /// </summary>
    private bool TryResolveUnqualified(Database database, string leaf, Func<Schema, string, bool> holds, bool callerScope, bool types, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema)
    {
        if (this.CreateSchemaElementScope is { } elementScope)
            return database.Schemas.TryGetValue(elementScope, out schema);
        if (!callerScope && !this.SuspendsModuleSchema && (this.ModuleSchema ?? (types ? this.DefiningModuleSchema : null)) is { } module && ReferenceEquals(module.Database, database))
        {
            if (module.SchemaId != Database.DboSchemaId && holds(module, leaf))
            {
                schema = module;
                return true;
            }
        }
        else if (ReferenceEquals(database, this.CurrentDatabase))
        {
            // dbo and every principal declaring no default schema share the
            // interned constant, so they search dbo alone without a lookup.
            var first = types ? this.CompiledDefaultSchemaName ?? this.DefaultSchemaName : this.DefaultSchemaName;
            if (!ReferenceEquals(first, Database.DefaultSchemaName) && database.Schemas.TryGetValue(first, out var candidate) && holds(candidate, leaf))
            {
                schema = candidate;
                return true;
            }
        }
        return database.Schemas.TryGetValue(Database.DefaultSchemaName, out schema);
    }

    /// <summary>
    /// Takes the statement's Sch-S on <paramref name="held"/>, which no other
    /// transaction then changes or drops before the statement ends.
    /// </summary>
    public void HoldDefinition(SchemaObject held)
    {
        // The compile walk waits on a name's Sch-S as it binds the name, so its
        // parse for the run takes the lock too, besides logging it for the run.
        var defers = this.ParsesForRun;
        this.ParsesForRun = false;
        try
        {
            this.AcquireStatementLock(held.SchemaLock, LockMode.SchemaStability);
        }
        finally
        {
            this.ParsesForRun = defers;
        }
    }

    /// <summary>
    /// Takes the statement's Sch-S on <paramref name="found"/>, which
    /// <paramref name="slots"/> held under <paramref name="leaf"/>, and says
    /// whether it still does. The lock may have waited out another
    /// transaction's change to the object, which can end with it replaced — an
    /// <c>ALTER</c> committed or rolled back — or gone — a <c>CREATE</c> rolled
    /// back, a <c>DROP</c> committed; the lock is then let go for the caller to
    /// look the name up again, as real compiles the statement again (probed
    /// 2026-10-10 against SQL Server 2025: a call waiting on a function another
    /// transaction dropped and created runs the original once that rolls
    /// back).
    /// </summary>
    private bool LockResolved<T>(ConcurrentDictionary<string, T> slots, string leaf, T found)
        where T : SchemaObject
    {
        if (this.locksWhatItFinds)
            return true;
        this.HoldDefinition(found);
        if (slots.TryGetValue(leaf, out var current) && ReferenceEquals(current, found))
            return true;
        _ = this.ReleaseStatementLock(found.SchemaLock, LockMode.SchemaStability);
        return false;
    }

    /// <summary>Whether <paramref name="name"/> is a schema only the server's own objects live in.</summary>
    public static bool IsSystemSchemaName(string? name) =>
        name is not null && (Collation.Baseline.Equals(name, "sys") || Collation.Baseline.Equals(name, "INFORMATION_SCHEMA"));

    /// <summary>
    /// Resolves the schema a <c>CREATE</c> (or <c>SELECT … INTO</c>) of
    /// <paramref name="name"/> places its object in: a written schema as
    /// <see cref="TryResolveSchema"/> finds it, an
    /// unqualified name the principal's default schema — the caller's even
    /// inside a module body — or a <c>CREATE SCHEMA</c> element list's new
    /// schema. A default schema that doesn't exist is Msg 2797 at
    /// <paramref name="missingDefaultState"/>, ending the batch unless
    /// <paramref name="statementOnly"/> (probed 2026-10-04 against SQL Server
    /// 2025).
    /// </summary>
    public bool TryResolveCreateSchema(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schema? schema, byte missingDefaultState = 1, bool statementOnly = false)
    {
        // The CREATE locks the name itself (LockDefinitionName), so the schema
        // lookup doesn't wait on another transaction's change to it; the
        // schema stays, dbo aside, which nothing drops.
        if (name.Count != 1 && !name.SchemaOmitted)
        {
            // The system schemas hold what the server ships alone, and are
            // refused as a schema that doesn't exist (probed 2026-10-04 and
            // 2027-01-01 against SQL Server 2025).
            if (IsSystemSchemaName(name.ImmediateQualifier))
            {
                schema = null;
                return false;
            }
            while (this.TryResolveSchemaOf(name, static (candidate, leaf) => candidate.HoldsObjectNamed(leaf), callerScope: false, types: false, out schema))
            {
                if (schema.SchemaId == Database.DboSchemaId || this.IsSkipping)
                    return true;
                this.HoldSchema(schema);
                if (schema.Database.Schemas.TryGetValue(schema.Name, out var standing) && ReferenceEquals(standing, schema))
                    return true;
            }
            return false;
        }
        var database = name.Count == 3 && this.Connection.Simulation.Databases.TryGetValue(name[0], out var named) ? named : this.CurrentDatabase;
        if (!this.IsSkipping)
            database.RejectWhenOffline(this.Connection);
        database.EnsureSeeded();
        if (this.CreateSchemaElementScope is { } elementScope)
            return database.Schemas.TryGetValue(elementScope, out schema);
        var target = ReferenceEquals(database, this.CurrentDatabase) ? this.DefaultSchemaName : Database.DefaultSchemaName;
        return database.Schemas.TryGetValue(target, out schema) ? true : throw SimulatedSqlException.DefaultSchemaDoesNotExist(missingDefaultState, terminatesBatch: !statementOnly);
    }

    /// <summary>
    /// Resolves <paramref name="name"/> to a registered scalar
    /// <see cref="UserDefinedFunction"/>. Schema-qualified (2- or 3-part)
    /// references route through <see cref="TryResolveSchema"/>; 1-part names
    /// fall through to <see langword="false"/> (real SQL Server treats
    /// unqualified UDF calls as built-in function lookups, raising Msg 195
    /// when nothing matches — the call site enforces that 2-part minimum by
    /// only invoking this resolver when <see cref="MultiPartName.Count"/>
    /// is &gt;= 2).
    /// </summary>
    public bool TryResolveFunction(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out UserDefinedFunction? function)
    {
        function = null;
        return name.Count >= 2 && this.TryResolveFunctionCore(name, out function);
    }

    /// <summary>
    /// <see cref="TryResolveFunction"/> for a name looked up rather than
    /// called — <c>OBJECT_ID('f')</c> — which a one-part name reaches through
    /// the unqualified search.
    /// </summary>
    public bool TryResolveFunctionName(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out UserDefinedFunction? function) =>
        this.TryResolveFunctionCore(name, out function);

    private bool TryResolveFunctionCore(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out UserDefinedFunction? function)
    {
        function = null;
        if (!this.TryResolveSchema(name, out var schema))
            return false;
        if (!schema.Functions.TryGetValue(name.Leaf, out function))
        {
            // Synonym redirect: `SELECT dbo.syn(1)` where `syn FOR f` calls the
            // base scalar function, and `FROM dbo.syn(1)` the base TVF
            // (probe-confirmed both work on real). A base written unqualified
            // resolves as an unqualified name, since a 1-part name never
            // reaches function resolution at a call site (Msg 195).
            return this.TryRedirectThroughSynonym(schema, name, out var functionBase)
                && this.TryResolveFunctionCore(functionBase, out function);
        }
        if (!this.LockResolved(schema.Functions, name.Leaf, function))
            return this.TryResolveFunctionCore(name, out function);
        this.CurrentStatement.MarkOpensTransaction();
        this.CurrentStatement.CallsUserFunction = true;
        return true;
    }

    /// <summary>
    /// <see cref="TryResolveFunction"/> for a FROM or APPLY source, which
    /// answers only a table-valued function and which a one-part name reaches
    /// through the default schema, where a scalar call's never does (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    public bool TryResolveTableValuedFunction(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out UserDefinedFunction? function) =>
        this.TryResolveFunctionCore(name, out function)
        && function is InlineTableValuedFunction or MultiStatementTableValuedFunction or ClrTableValuedFunction;

    /// <summary>
    /// Resolves <paramref name="name"/> to a registered <see cref="View"/>.
    /// Unlike scalar UDFs, views accept 1-part names too (probe-confirmed:
    /// <c>FROM v1</c> works the same as <c>FROM dbo.v1</c>) through the
    /// unqualified search (<see cref="TryResolveUnqualified"/>). Schema-qualified misses return false; the caller
    /// is responsible for routing those to Msg 208.
    /// </summary>
    public bool TryResolveView(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out View? view)
    {
        view = null;
        if (!this.TryResolveSchema(name, out var schema))
            return false;
        if (!schema.Views.TryGetValue(name.Leaf, out view))
        {
            // Synonym redirect for a synonym whose base is a view (see
            // TryResolveTable for the table-base case).
            return this.TryRedirectThroughSynonym(schema, name, out var viewBase)
                && this.TryResolveView(viewBase, out view);
        }
        this.CurrentStatement.ReadsPermanentObject = true;
        if (!this.LockResolved(schema.Views, name.Leaf, view))
            return this.TryResolveView(name, out view);
        _ = this.DependencySink?.Views.Add(view);
        return true;
    }

    /// <summary>
    /// Resolves <paramref name="name"/> to a registered <see cref="Procedure"/>.
    /// Like views (and unlike scalar UDFs), procedures accept 1-part names —
    /// probe-confirmed: <c>EXEC p1</c> finds <c>dbo.p1</c>. The lookup falls
    /// back to the caller's default schema and then <c>dbo</c> for the
    /// unqualified case — inside a module body too, where real doesn't search
    /// the module's schema for a procedure (probed 2026-10-04 against SQL
    /// Server 2025); schema-qualified misses return false (caller routes to
    /// Msg 2812).
    /// </summary>
    public bool TryResolveProcedure(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Procedure? procedure)
    {
        procedure = null;
        if (IsLocalTempName(name.Leaf) || IsGlobalTempName(name.Leaf))
            return this.TryResolveTemporaryProcedure(name.Leaf, out procedure);
        if (!this.TryResolveCallerSchema(name, out var schema)
            || !schema.Procedures.TryGetValue(name.Leaf, out procedure))
        {
            return false;
        }
        return this.LockResolved(schema.Procedures, name.Leaf, procedure) || this.TryResolveProcedure(name, out procedure);
    }

    /// <summary>
    /// The name a temporary procedure <paramref name="leaf"/> carries in
    /// <c>tempdb</c>'s <c>dbo</c>: a local one's padded and suffixed for this
    /// session, a global one's as written.
    /// </summary>
    public string TemporaryProcedureKey(string leaf) =>
        IsLocalTempName(leaf) ? this.Connection.TemporaryProcedureName(leaf) : leaf;

    /// <summary>Whether the session sees a temporary procedure named <paramref name="leaf"/>.</summary>
    public bool HasTemporaryProcedure(string leaf) =>
        this.Connection.Simulation.TempdbDbo.Procedures.ContainsKey(this.TemporaryProcedureKey(leaf));

    /// <summary>
    /// Resolves a temporary procedure's name, whatever database and schema
    /// qualify it (probed 2026-10-16 against SQL Server 2025): a local one
    /// among this session's alone, a global one among every session's. The
    /// procedure is the session's, so a plan binding it is too.
    /// </summary>
    private bool TryResolveTemporaryProcedure(string leaf, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Procedure? procedure)
    {
        var tempdb = this.Connection.Simulation.TempdbDbo;
        var key = this.TemporaryProcedureKey(leaf);
        if (!tempdb.Procedures.TryGetValue(key, out procedure))
            return false;
        this.HasSessionScopedReference = true;
        return this.LockResolved(tempdb.Procedures, key, procedure) || this.TryResolveTemporaryProcedure(leaf, out procedure);
    }

    /// <summary>
    /// Resolves <paramref name="name"/> to a registered DML <see cref="Trigger"/>.
    /// Triggers share the schema's object-name namespace; an unqualified name
    /// searches as the caller does (<see cref="TryResolveCallerSchema"/>).
    /// Used by <c>OBJECT_ID</c> so the canonical
    /// <c>OBJECT_DEFINITION(OBJECT_ID('trg'))</c> idiom resolves. DDL triggers
    /// (database-scoped, not schema-resident) aren't covered here.
    /// </summary>
    public bool TryResolveTrigger(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Trigger? trigger)
    {
        trigger = null;
        if (!this.TryResolveCallerSchema(name, out var schema)
            || !schema.Triggers.TryGetValue(name.Leaf, out trigger))
        {
            return false;
        }
        return this.LockResolved(schema.Triggers, name.Leaf, trigger) || this.TryResolveTrigger(name, out trigger);
    }

    /// <summary>
    /// Resolves <paramref name="name"/> to a registered user-defined
    /// <see cref="TableType"/>. Like views / procedures (and unlike scalar
    /// UDFs), table types accept 1-part names: probe-confirmed against SQL
    /// Server 2025 that <c>DECLARE @t MyType</c> finds <c>dbo.MyType</c>.
    /// An unqualified name searches the type namespace
    /// (<see cref="TryResolveTypeSchema"/>).
    /// </summary>
    public bool TryResolveTableType(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TableType? tableType)
    {
        tableType = null;
        if (!this.TryResolveTypeSchema(name, out var schema)
            || !schema.TableTypes.TryGetValue(name.Leaf, out tableType))
        {
            return this.Connection.ReplaysUnbound && this.CurrentDatabase.TryFindFormerlyNamed(name, static schema => schema.TableTypes.EnumerateValues(), static type => type.UserTypeId, out tableType);
        }
        return this.LockResolved(schema.TableTypes, name.Leaf, tableType) || this.TryResolveTableType(name, out tableType);
    }

    /// <summary>
    /// Resolves <paramref name="name"/> to a registered scalar
    /// <see cref="AliasType"/> (UDDT) in the per-database schema dictionary.
    /// Like table types, alias types accept 1-part names, searching the type
    /// namespace (<see cref="TryResolveTypeSchema"/>). Used by every type-
    /// reference parser site (CREATE TABLE column, DECLARE @v, procedure /
    /// function / sequence param, ALTER TABLE ALTER COLUMN, OPENJSON, EXEC
    /// dynamic-SQL parameter) to determine whether a parsed type reference
    /// expands to a built-in or to an alias's underlying type.
    /// </summary>
    public bool TryResolveAliasType(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out AliasType? aliasType)
    {
        aliasType = null;
        return (this.TryResolveTypeSchema(name, out var schema) && schema.AliasTypes.TryGetValue(name.Leaf, out aliasType))
            || (this.Connection.ReplaysUnbound && this.CurrentDatabase.TryFindFormerlyNamed(name, static schema => schema.AliasTypes.EnumerateValues(), static type => type.UserTypeId, out aliasType));
    }

    /// <summary>
    /// Resolves <paramref name="name"/> to a registered <see cref="Sequence"/>.
    /// Accepts 1-part names (probe-confirmed: <c>NEXT VALUE FOR seq1</c> finds
    /// <c>dbo.seq1</c>) through the unqualified search
    /// (<see cref="TryResolveUnqualified"/>); 2-part / 3-part qualified routes
    /// through the named schema. Returns false
    /// on miss (caller routes to Msg 208 for unknown name or Msg 11726 if the
    /// name resolves to a non-sequence object).
    /// </summary>
    public bool TryResolveSequence(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Sequence? sequence)
    {
        sequence = null;
        if (!this.TryResolveSchema(name, out var schema)
            || !schema.Sequences.TryGetValue(name.Leaf, out sequence))
        {
            return false;
        }
        return this.LockResolved(schema.Sequences, name.Leaf, sequence) || this.TryResolveSequence(name, out sequence);
    }

    /// <summary>
    /// Resolves <paramref name="name"/> to a <see cref="Synonym"/> — the
    /// synonym object itself, without following it to its base. Accepts 1-part
    /// names through the unqualified search (<see cref="TryResolveUnqualified"/>).
    /// Used by <c>OBJECT_ID</c> (which reports a synonym's own id and never
    /// follows it — probe-confirmed <c>OBJECT_ID('syn', 'U')</c> is NULL) and
    /// by the DROP / error paths that need to know a name is a synonym.
    /// </summary>
    public bool TryResolveSynonym(MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Synonym? synonym)
    {
        synonym = null;
        if (!this.TryResolveSchema(name, out var schema) || !schema.Synonyms.TryGetValue(name.Leaf, out synonym))
            return false;
        return this.LockResolved(schema.Synonyms, name.Leaf, synonym) || this.TryResolveSynonym(name, out synonym);
    }

    /// <summary>
    /// Resolves the object a <paramref name="synonym"/> points at, by direct
    /// dictionary lookup rather than through the kind-specific resolvers (so
    /// no second redirect is applied). Returns false when the base name has no
    /// object behind it — the deferred-resolution case real reports as
    /// Msg 5313 at first use.
    /// </summary>
    public bool TryResolveSynonymBase(Synonym synonym, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SchemaObject? baseObject)
    {
        baseObject = null;
        if (!this.TryResolveSchema(synonym.BaseObject, out var schema))
            return false;
        var collation = schema.Database.Collation;
        foreach (var candidate in schema.SchemaObjects())
        {
            if (collation.Equals(candidate.Name, synonym.BaseObject.Leaf))
            {
                baseObject = candidate;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Rewrites <paramref name="name"/> to the base object it names when it is
    /// a synonym, leaving any other name untouched. The EXEC path expands
    /// before resolving so a synonym over a missing procedure reports Msg 2812
    /// naming the base, matching real.
    /// </summary>
    public MultiPartName ExpandSynonym(MultiPartName name)
    {
        using var leavesWait = ParserScope.Enter(ref this.LeavesNameWait, this.LeavesNameWait || this.IsSkipping);
        return this.TryResolveCallerSchema(name, out var schema) && this.TryRedirectThroughSynonym(schema, name, out var baseName)
            ? baseName
            : name;
    }

    /// <summary>
    /// The error a reference to <paramref name="name"/> raises when nothing
    /// resolved: Msg 208 for an unknown name (state 224 when it names an
    /// object of a kind the reference can't use), or Msg 5313 when the name is a
    /// synonym (whose base binds lazily, so the failure belongs to the base,
    /// not the synonym). Real distinguishes the two 5313 states — 1 when the
    /// base names nothing, 224 when it names an object the reference can't use
    /// (a procedure or sequence in a FROM clause).
    /// </summary>
    /// <remarks>
    /// Binding a module definition, real reports a missing schema-qualified
    /// object at line 12 whatever the definition's layout, and an unqualified
    /// one at the line of its name (probed 2026-09-26 against SQL Server 2025).
    /// </remarks>
    public SimulatedSqlException UnresolvableObjectName(MultiPartName name)
    {
        if (this.TryResolveSynonym(name, out var synonym))
            return SimulatedSqlException.SynonymRefersToInvalidObject(name.ToString(), this.TryResolveSynonymBase(synonym, out _) ? (byte)224 : (byte)1);
        // A name the search finds an object of another kind under — a
        // procedure, a sequence, a scalar function, a constraint — is one the
        // reference can't use, state 224 (probed 2026-10-06 against SQL Server
        // 2025); a default schema's object shadows dbo's here too.
        var error = this.TryResolveSchema(name, out var holder) && (holder.HoldsObjectNamed(name.Leaf) || holder.HasConstraintNamed(name.Leaf))
            ? SimulatedSqlException.InvalidObjectName(name, state: 224)
            : SimulatedSqlException.InvalidObjectName(name);
        if (!this.CreateTimeBinding && !this.Parser.BindingViewDefinition && !this.BindsModuleDefinition)
            return error;
        if (name.Count >= 2)
            return error.PinLine(12);
        return this.Parser.Token is { } leaf ? error.PinLine(leaf.LineNumber + this.LineOffset) : error;
    }

    /// <summary>
    /// The shared synonym-redirect step behind <see cref="TryResolveTable"/> /
    /// <see cref="TryResolveView"/> / <see cref="TryResolveFunction"/>: hands
    /// back the base name when <paramref name="name"/>'s leaf is a synonym in
    /// <paramref name="schema"/>. A base that is itself a synonym raises
    /// Msg 470 — real accepts the <c>CREATE SYNONYM</c> that builds the chain
    /// and rejects it at first use, so the check belongs here rather than at
    /// creation.
    /// </summary>
    private bool TryRedirectThroughSynonym(Schema schema, MultiPartName name, out MultiPartName baseName)
    {
        if (!schema.Synonyms.TryGetValue(name.Leaf, out var synonym))
        {
            baseName = default;
            return false;
        }
        if (!this.LockResolved(schema.Synonyms, name.Leaf, synonym))
            return this.TryRedirectThroughSynonym(schema, name, out baseName);
        baseName = this.WithoutLocalServer(synonym.BaseObject);
        return this.TryResolveSchema(baseName, out var baseSchema) && baseSchema.Synonyms.ContainsKey(baseName.Leaf)
            ? throw SimulatedSqlException.SynonymChainingNotAllowed(name.ToString(), baseName.ToString())
            : true;
    }

    /// <summary>
    /// <paramref name="name"/> as a query, a write or a call reads it: one
    /// whose server part names this server is the three-part name behind it,
    /// not a linked server's. Its database and schema have to be written, but
    /// for a procedure <paramref name="called"/> (probed 2026-12-27 against
    /// SQL Server 2025).
    /// </summary>
    public MultiPartName WithoutLocalServer(MultiPartName name, bool called = false)
    {
        if (name.Count != 4 || !BuiltInToken.Equals(name[0], Network.TdsSession.ServerName) || this.Connection.Simulation.ActiveLinkedServers.ContainsKey(name[0]))
            return name;
        if (!called && (name.SchemaOmitted || name[1].Length == 0 || name[2].Length == 0))
            throw SimulatedSqlException.LocalSchemaOrCatalogInvalid();
        return name[1].Length == 0
            ? name[2].Length == 0 ? new MultiPartName(name.Leaf) : new MultiPartName(name[2]).WithAddedPart(name.Leaf)
            : new MultiPartName(name[1]).WithAddedPart(name[2]).WithAddedPart(name.Leaf).WithOmissions(0, name.SchemaOmitted);
    }

    /// <summary>
    /// Resolves <paramref name="name"/> to a <see cref="CatalogView"/> in
    /// either the <c>sys</c> or <c>INFORMATION_SCHEMA</c> schema. Returns
    /// true for 2-part names <c>{sys|INFORMATION_SCHEMA}.&lt;view&gt;</c>
    /// (case-insensitive) whose leaf matches a registered view, or for
    /// 3-part names whose db segment names a database in
    /// <see cref="Simulation.Databases"/>. <paramref name="targetDatabase"/>
    /// receives the database the view is scoped to — the connection's
    /// <see cref="CurrentDatabase"/> for 2-part references, the resolved
    /// instance-hosted database for 3-part references. The catalog-view row
    /// generator reads from this rather than <c>batch.CurrentDatabase</c>
    /// so <c>WideWorldImporters.sys.tables</c> projects WWI's tables even
    /// when the connection is pointed at a different DB.
    /// Used by the FROM parser to route catalog-view references to virtual
    /// projections before falling through to the regular
    /// <see cref="TryResolveTable"/> path. The registry is keyed by the
    /// fully-qualified name (e.g. <c>"sys.tables"</c>,
    /// <c>"INFORMATION_SCHEMA.COLUMNS"</c>) so one resolver can serve both
    /// schemas without per-namespace dispatch.
    /// </summary>
    public bool TryResolveCatalogView(
        MultiPartName name,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CatalogView? view,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Database? targetDatabase)
    {
        view = null;
        targetDatabase = null;
        if (name.Count is not (1 or 2 or 3))
            return false;
        targetDatabase = this.CurrentDatabase;
        if (name.Count == 3 && !this.Connection.Simulation.Databases.TryGetValue(name[0], out targetDatabase))
            return false;
        if (!this.IsSkipping)
            targetDatabase.RejectWhenOffline(this.Connection);
        // A catalog view projecting this database's objects reads its shipped
        // content, so msdb's seeds before the projection (see GenerateCatalogRows).
        targetDatabase.EnsureSeeded();
        // A 1-part name resolves only the legacy compatibility views registered
        // under a bare (dot-less) key — sysobjects / sysusers, which live in the
        // sys schema but resolve unqualified (probe-confirmed: bare `sysobjects`
        // works, bare `objects` / `tables` raise Msg 208). Every modern catalog
        // view is keyed `sys.<name>` / `INFORMATION_SCHEMA.<name>`, so a bare
        // user-table name never collides.
        var key = name.Count == 1 ? name.Leaf : $"{name.ImmediateQualifier}.{name.Leaf}";
        if (!Simulation.CatalogViews.TryGetValue(key, out view)
            && !TryResolveCompatibilityViewThroughDbo(name, targetDatabase, out view)
            && !TryResolveSystemFunctionOffSys(name, targetDatabase, out view))
        {
            return false;
        }
        // master.dbo.spt_values (and its 1-/2-part forms) resolve only when the
        // reference lands in master — the compatibility table exists nowhere else.
        if ((view.MasterScoped && !Collation.Baseline.Equals(targetDatabase.Name, Simulation.MasterDatabaseName))
            || !IsSystemSpelling(targetDatabase, name, view.Name))
        {
            view = null;
            targetDatabase = null;
            return false;
        }
        return true;
    }

    /// <summary>
    /// Whether <paramref name="name"/>, a system object's in
    /// <paramref name="database"/>, is spelled as real spells it, its leaf as
    /// <paramref name="leaf"/> or, for a function, in lower case, which a case-sensitive database asks (probed
    /// 2026-12-28 against SQL Server 2025: <c>sys.Objects</c>,
    /// <c>SYS.objects</c> and <c>information_schema.tables</c> are Msg 208 in one,
    /// while <c>::FN_HELPCOLLATIONS()</c> is the function).
    /// </summary>
    public static bool IsSystemSpelling(Database database, MultiPartName name, string? leaf = null) =>
        !database.Collation.CaseSensitive
        || (name.Count == 1 && name.Leaf.StartsWith("fn_", StringComparison.OrdinalIgnoreCase))
        || ((leaf is null ? !name.Leaf.AsSpan().ContainsAnyInRange('A', 'Z') : string.Equals(name.Leaf, leaf, StringComparison.Ordinal))
            && name.ImmediateQualifier is null or "" or "sys" or "INFORMATION_SCHEMA" or Database.DefaultSchemaName);

    /// <summary><see cref="TryResolveCatalogView"/> for the system view a synonym names.</summary>
    public bool TryResolveCatalogViewThroughSynonym(
        MultiPartName name,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CatalogView? view,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Database? targetDatabase)
    {
        (view, targetDatabase) = (null, null);
        return this.TryResolveSynonym(name, out _) && this.TryResolveCatalogView(this.ExpandSynonym(name), out view, out targetDatabase);
    }

    /// <summary>
    /// A compatibility view (<c>sysobjects</c>, <c>sysprocesses</c>, …) also
    /// resolves under <c>dbo</c> — <c>dbo.sysobjects</c>,
    /// <c>master.dbo.sysprocesses</c>, <c>master..sysobjects</c> — where a
    /// modern catalog view doesn't (<c>dbo.tables</c> is Msg 208), unless a
    /// <c>dbo</c> object of that name is there to take it (probed 2026-09-30
    /// against SQL Server 2025).
    /// </summary>
    private static bool TryResolveCompatibilityViewThroughDbo(MultiPartName name, Database targetDatabase, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CatalogView? view)
    {
        view = null;
        return name.Count > 1
            && Collation.Baseline.Equals(name.ImmediateQualifier, Database.DefaultSchemaName)
            && Simulation.CatalogViews.TryGetValue(name.Leaf, out view)
            && !(targetDatabase.Schemas.TryGetValue(Database.DefaultSchemaName, out var dbo)
                && (dbo.HeapTables.ContainsKey(name.Leaf) || dbo.Views.ContainsKey(name.Leaf) || dbo.Synonyms.ContainsKey(name.Leaf)));
    }

    /// <summary>
    /// Whether <paramref name="name"/> reaches one of the system
    /// table-valued functions by any spelling real accepts.
    /// </summary>
    public static bool IsSystemTableValuedFunction(MultiPartName name)
    {
        if (name.Count > 3 || !BuiltInToken.EqualsAny(name.Leaf, "fn_builtin_permissions", "fn_helpcollations", "fn_listextendedproperty", "fn_my_permissions", "fn_validate_plan_guide", "fn_virtualfilestats"))
            return false;
        return name.Count == 1
            || (name.Count == 2 && BuiltInToken.Equals(name.ImmediateQualifier, "sys"))
            || (name.Count == 3 && (name.SchemaOmitted
                || BuiltInToken.Equals(name.ImmediateQualifier, "sys")
                || (BuiltInToken.Equals(name.ImmediateQualifier, Database.DefaultSchemaName) && Collation.Baseline.Equals(name[0], Simulation.MasterDatabaseName))));
    }

    /// <summary>
    /// A system function (<c>fn_helpcollations</c>) resolves without its
    /// <c>sys</c> qualifier — bare, and after an omitted schema
    /// (<c>db..fn_helpcollations</c>), where it wins over a <c>dbo</c> function
    /// of the same name — and as <c>master.dbo.fn_helpcollations</c>, which
    /// is <c>master</c>'s alone: <c>dbo.fn_helpcollations</c> and the
    /// <c>dbo</c> form in any other database are Msg 208 (probed 2026-10-11
    /// against SQL Server 2025).
    /// </summary>
    private static bool TryResolveSystemFunctionOffSys(MultiPartName name, Database targetDatabase, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CatalogView? view)
    {
        view = null;
        var searchesSystemFirst = name.Count == 1
            || (name.Count == 3 && name.SchemaOmitted)
            || (name.Count == 3
                && Collation.Baseline.Equals(name.ImmediateQualifier, Database.DefaultSchemaName)
                && Collation.Baseline.Equals(targetDatabase.Name, Simulation.MasterDatabaseName));
        return searchesSystemFirst
            && name.Leaf.StartsWith("fn_", StringComparison.OrdinalIgnoreCase)
            && Simulation.CatalogViews.TryGetValue("sys." + name.Leaf, out view);
    }

    /// <summary>
    /// Routes a four-part name (<c>server.db.schema.t</c>) through the
    /// connection's <see cref="Simulation.ActiveLinkedServers"/> dict to
    /// the matching <see cref="LinkedServer"/> + remote <see cref="HeapTable"/>.
    /// Returns false for non-4-part names (so callers can fall through to
    /// regular table resolution); returns false for 4-part names whose
    /// leading segment isn't an active linked server (caller surfaces
    /// Msg 208 via the standard <c>InvalidObjectName</c> path). On a
    /// successful match, <paramref name="remoteDatabaseName"/> /
    /// <paramref name="remoteSchemaName"/> are the resolved literal
    /// segments (with empty-middle <c>srv..t</c> substitution applied via
    /// <see cref="Database.DefaultSchemaName"/>) so the caller can plumb
    /// them into the remote-query SQL string.
    /// </summary>
    /// <remarks>
    /// Looks up the remote table or view via direct access to
    /// <see cref="LinkedServer.Target"/>'s <see cref="Database.Schemas"/>
    /// dict — parse-time metadata stays in-process even though execution
    /// round-trips through the remote's public ADO.NET surface. Matches
    /// real SQL Server's "metadata at compile, data at execute" linked-
    /// server contract; the in-process shortcut avoids a no-row query on
    /// every parse without changing observable behavior.
    /// </remarks>
    public bool TryResolveLinkedServerTable(
        MultiPartName name,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out LinkedServer? linkedServer,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? remoteName,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HeapColumn[]? remoteColumns,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? remoteDatabaseName,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? remoteSchemaName)
    {
        linkedServer = null;
        remoteName = null;
        remoteColumns = null;
        remoteDatabaseName = null;
        remoteSchemaName = null;
        return name.Count == 4
            && this.Connection.Simulation.ActiveLinkedServers.TryGetValue(name[0], out linkedServer)
            && TryResolveRemoteTable(linkedServer, name, out remoteName, out remoteColumns, out remoteDatabaseName, out remoteSchemaName);
    }

    /// <summary>
    /// The table or view the last three segments of the four-part
    /// <paramref name="name"/> name on <paramref name="linkedServer"/> — a
    /// linked server, or the one an ad hoc <c>OPENROWSET</c> connects to —
    /// as <see cref="TryResolveLinkedServerTable"/> describes.
    /// </summary>
    public static bool TryResolveRemoteTable(
        LinkedServer linkedServer,
        MultiPartName name,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? remoteName,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HeapColumn[]? remoteColumns,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? remoteDatabaseName,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? remoteSchemaName)
    {
        remoteName = null;
        remoteColumns = null;
        remoteDatabaseName = null;
        remoteSchemaName = null;

        // Empty middle segments fall back to defaults: missing db → the
        // database a fresh session of the server starts in; missing schema →
        // the remote's per-database DefaultSchemaName.
        var dbSegment = string.IsNullOrEmpty(name[1]) ? linkedServer.SessionDatabaseName : name[1];
        if (!linkedServer.Target.Databases.TryGetValue(dbSegment, out var remoteDatabase))
            return false;
        var schemaSegment = string.IsNullOrEmpty(name[2]) ? Database.DefaultSchemaName : name[2];
        if (!remoteDatabase.Schemas.TryGetValue(schemaSegment, out var remoteSchema))
            return false;
        // A view reads as its projection does.
        if (remoteSchema.HeapTables.TryGetValue(name.Leaf, out var remoteTable))
        {
            remoteName = remoteTable.Name;
            remoteColumns = Array.FindAll(remoteTable.Columns, column => !column.IsHidden);
        }
        else if (remoteSchema.Views.TryGetValue(name.Leaf, out var remoteView))
        {
            remoteName = remoteView.Name;
            remoteColumns = remoteView.OutputColumns;
        }
        else
        {
            return false;
        }
        remoteColumns = RemoteWrite.ProviderColumns(linkedServer, name, remoteColumns);
        remoteDatabaseName = dbSegment;
        remoteSchemaName = schemaSegment;
        return true;
    }

    /// <summary>
    /// <paramref name="name"/>, just parsed with the cursor on its last token,
    /// as a temporary object's name reads: the leaf alone, the session's own
    /// object being the one meant whatever server, database or schema it names,
    /// so a message names it bare (<c>Invalid object name '#t'</c> for
    /// <c>master.dbo.#t</c> and <c>dbo.#t</c> alike), and a database it names
    /// is ignored with the class-0 Msg 2701 as the batch compiles, at the line
    /// of the token after the name (probed 2026-10-06 and 2026-10-16 against
    /// SQL Server 2025). A query or write <paramref name="readsOrWrites"/>
    /// naming a temporary table the batch itself creates is compiled again as
    /// it runs, and sends its Msg 2701 again there (probed 2026-10-17 against
    /// SQL Server 2025). Any other name passes through.
    /// </summary>
    public static MultiPartName TemporaryTableName(ParserContext context, MultiPartName name, bool readsOrWrites = false)
    {
        if (name.Count < 2 || !(IsLocalTempName(name.Leaf) || IsGlobalTempName(name.Leaf)))
            return name;
        var batch = context.Batch;
        if (name.Count >= 3 && name[name.Count - 3] is { Length: > 0 } ignoredDatabase && context.Token is { } last)
        {
            var recompiled = readsOrWrites && !batch.CompilingForRun && !batch.IsSkipping && batch.TemporaryNamesRecompiled?.Remove(last.StartIndex) == true;
            if (batch.CompilingForRun || recompiled)
            {
                var note = SimulatedSqlException.TempdbDatabaseNameIgnoredMessage(batch, ignoredDatabase);
                var atName = context.SaveCheckpoint();
                var nextLine = context.GetNextOptional()?.LineNumber;
                context.RestoreCheckpoint(atName);
                note.LineNumber = (nextLine ?? last.LineNumber) + batch.LineOffset;
                if (recompiled)
                    batch.Connection.PendingMessages.Enqueue(note);
                else
                    (batch.CompileMessages ??= []).Add(note);
            }
            // A table the compile can't find is one the batch creates.
            if (readsOrWrites && batch.CompilingForRun && batch.CompiledFor is { } running
                && !(IsLocalTempName(name.Leaf) ? batch.Connection.TempTables.ContainsKey(name.Leaf) : batch.Connection.Simulation.GlobalTempTables.ContainsKey(name.Leaf)))
            {
                _ = (running.TemporaryNamesRecompiled ??= []).Add(last.StartIndex);
            }
        }
        return new MultiPartName(name.Leaf);
    }

    /// <summary>
    /// <paramref name="name"/>, just parsed with the cursor on its last token,
    /// as a statement creating, dropping or indexing a table reads it: a server
    /// part is Msg 117, temporary table or not, as the batch compiles (probed
    /// 2026-10-16 against SQL Server 2025), and a temporary table's name then
    /// reads as <see cref="TemporaryTableName"/> reads it.
    /// </summary>
    public static MultiPartName TableDefinitionName(ParserContext context, MultiPartName name) =>
        name.Count == 4 ? throw SimulatedSqlException.TooManyNamePrefixes(name.Written, 2) : TemporaryTableName(context, name);

    /// <summary>
    /// Whether the cursor, on the second dot of <c>a...b</c>, opens a third
    /// dot and a name, leaving it on that name when so and where it was
    /// otherwise.
    /// </summary>
    private static bool LeavesTwoSegmentsEmpty(ParserContext context, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? leaf)
    {
        var checkpoint = context.SaveCheckpoint();
        if (context.MoveNext() && context.Token is Operator { Character: '.' } && context.MoveNext() && context.Token is Name name)
        {
            leaf = name.Value;
            return true;
        }
        context.RestoreCheckpoint(checkpoint);
        leaf = null;
        return false;
    }

    /// <summary>
    /// Parses an object name (1–4 dotted segments) at the current token,
    /// leaving the cursor on the <em>last</em> consumed name segment (matching
    /// the standard parser-context contract that every parser leaves Token on
    /// its last consumed token). An empty middle segment (<c>db..table</c>,
    /// <c>tempdb..#foo</c>) substitutes <c>dbo</c> as a placeholder and marks the
    /// name <see cref="MultiPartName.SchemaOmitted"/>, which the resolvers read
    /// as an unqualified name in that database — real searches the principal's
    /// default schema there first (probed 2026-10-04 against SQL Server 2025).
    /// Used everywhere a table-shaped name appears (CREATE / DROP / TRUNCATE
    /// / SELECT-FROM / INSERT / UPDATE / DELETE / MERGE / SET IDENTITY_INSERT)
    /// so the multi-part-name grammar lives in one place. The 5th segment
    /// raises Msg 4104 via <see cref="MultiPartName.WithAddedPart"/>.
    /// </summary>
    public static MultiPartName ParseObjectName(ParserContext context, bool acceptTableVariable = false)
    {
        // Table-variable references (@t in DML target / FROM-source position
        // when <paramref name="acceptTableVariable"/> is true): accept as a
        // 1-part name with the @ kept in the leaf so downstream routing
        // (TryResolveTable's IsTableVariableName check) can identify it. A
        // trailing `.` raises a syntax error matching the probe-confirmed
        // Msg 102 for `dbo.@t` (real SQL Server rejects any dotted form
        // involving an @-prefixed segment at parse time). Contexts where @t
        // isn't legal (CREATE TABLE / ALTER TABLE / DROP TABLE / TRUNCATE
        // TABLE / SELECT INTO) leave <paramref name="acceptTableVariable"/>
        // false so the @ token falls through to a syntax error — matches
        // probe-confirmed Msg 102 for those statement shapes.
        if (acceptTableVariable && context.Token is AtPrefixedString atVar)
        {
            var leaf = "@" + atVar.Value;
            var atCheckpoint = context.SaveCheckpoint();
            if (context.MoveNext() && context.Token is Operator { Character: '.' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.RestoreCheckpoint(atCheckpoint);
            return new MultiPartName(leaf);
        }
        // Leading empty segment(s): `..name` (db + schema omitted) or
        // `.name` (schema omitted) resolve to the current database / default
        // schema, matching real SQL Server (`SELECT * FROM ..t` reads dbo.t
        // in the current db; `EXEC ..sp_foo` runs the system/dbo proc; the
        // form SqlClient's SqlBulkCopy metadata batch sends is
        // `exec ..sp_tablecollations_100`). Drop the omitted leading
        // positions — an empty db means the current database anyway, and the
        // trailing segments carry the schema/object identity — so the name
        // parses as if the empties weren't written.
        var omittedLeading = 0;
        while (context.Token is Operator { Character: '.' })
        {
            omittedLeading++;
            if (!context.MoveNext())
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        var schemaOmitted = false;

        if (context.Token is not Name first)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        // Only a delimited name starts with an @ here.
        var name = first.Value is ['@', ..] ? new MultiPartName(first.Value, delimited: true) : new MultiPartName(first.Value);
        while (true)
        {
            // Peek for a `.` continuation without permanently advancing — if
            // the next token isn't a dot, restore so the cursor sits on the
            // last consumed name segment.
            var checkpoint = context.SaveCheckpoint();
            if (!context.MoveNext() || context.Token is not Operator { Character: '.' })
            {
                context.RestoreCheckpoint(checkpoint);
                return name.WithOmissions(omittedLeading, schemaOmitted);
            }

            // Advanced past the dot. Read the next segment — a Name extends
            // the dotted name; a second `.` is an empty segment that we skip
            // and read one more time.
            if (!context.MoveNext())
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (context.Token is Name next)
            {
                // A fifth part is Msg 117, naming the whole name (probed
                // 2026-10-06 against SQL Server 2025).
                if (name.Count == 4)
                    throw SimulatedSqlException.TooManyNamePrefixes($"{name}.{next.Value}", 3);
                // `server..schema.object` omits the server's database, not a
                // schema (probed 2026-12-30 against SQL Server 2025).
                if (schemaOmitted && name.Count == 3)
                {
                    name = new MultiPartName(name[0]).WithAddedPart(string.Empty).WithAddedPart(name.Leaf);
                    schemaOmitted = false;
                }
                name = name.WithAddedPart(next.Value);
                continue;
            }
            // Two empty segments after the first, `server...object`, leave a
            // linked server's database and schema to its defaults (probed
            // 2026-10-06 against SQL Server 2025).
            if (name.Count == 1 && context.Token is Operator { Character: '.' } && LeavesTwoSegmentsEmpty(context, out var afterTwoEmpty))
            {
                name = name.WithAddedPart(string.Empty).WithAddedPart(string.Empty).WithAddedPart(afterTwoEmpty);
                continue;
            }
            if (context.Token is Operator { Character: '.' } && context.MoveNext() && context.Token is Name afterEmpty)
            {
                // Empty middle segment (`db..table`). Substitute dbo and mark
                // the schema omitted, which the resolvers read as an
                // unqualified name in that database. The pattern is required
                // for cross-database short-form queries to land in the
                // correct database (the leading segment routes to that DB
                // rather than being interpreted as a schema in the current
                // DB).
                name = name.WithAddedPart(Database.DefaultSchemaName).WithAddedPart(afterEmpty.Value);
                schemaOmitted = true;
                continue;
            }
            throw SimulatedSqlException.SyntaxErrorNear(context);
        }
    }
}
