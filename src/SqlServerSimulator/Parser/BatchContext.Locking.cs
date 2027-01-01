using SqlServerSimulator.Storage;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace SqlServerSimulator.Parser;

// The batch's side of the lock manager: the schema and statement locks it
// takes and releases, row and key locks with their waits on writers and
// deleters, escalation, SERIALIZABLE fences, and the snapshot a read is judged
// against.
internal sealed partial class BatchContext
{
    /// <summary>
    /// Schema-stability and schema-modification locks acquired during the
    /// current statement's dispatch. Each successful TryResolve*-side
    /// acquisition (Sch-S on the resolved schema object) and each DDL-side
    /// acquisition (Sch-M on the target before mutation) appends here; the
    /// dispatch loop releases every entry in a <c>finally</c> at statement
    /// end so locks are returned regardless of success / error / TRY-catch
    /// outcome. Re-entrance (same object resolved twice in one statement —
    /// e.g. <c>FROM t a JOIN t b</c>) is handled inside
    /// <see cref="LockResource"/> via per-owner counting; this list just
    /// tracks every acquisition by reference so Release runs the matching
    /// number of times, under the owner it was taken by — a session bound to a
    /// transaction other sessions share takes its locks under their shared
    /// owner, which the statement can stop being before it ends.
    /// </summary>
    public readonly List<(LockResource Resource, LockMode Mode, SessionToken Owner)> StatementSchemaLocks = [];

    /// <summary>
    /// Tables the current statement resolved with a <c>NOWAIT</c> table hint.
    /// Real scopes the hint to the table it sits on, but the per-row lock
    /// acquisitions happen far from the hint list — every DML path reaches
    /// <see cref="AcquireRowLockTxScoped"/> with a table and a RID and nothing
    /// else — so the hinted tables are recorded here at
    /// <see cref="AcquireDataLockIfApplicable"/> and looked up there. Cleared
    /// with the statement's locks, so a hint doesn't leak into the batch's
    /// next statement. Null until a statement of the batch names one.
    /// </summary>
    private HashSet<HeapTable>? noWaitTables;

    /// <summary>
    /// Tables the current statement writes with a <c>PAGLOCK</c> hint, whose
    /// row locks take the X of their page too (<see cref="LockRowPage"/>);
    /// cleared with the statement's locks, as <see cref="noWaitTables"/> is.
    /// </summary>
    private HashSet<HeapTable>? pageLockedWrites;

    /// <summary>
    /// Tables the current statement writes with a <c>READPAST</c> hint, on the
    /// target or in the body it is written through, whose rows another
    /// session's lock refuses are passed over (<see cref="TryTakeTargetRow"/>),
    /// each with whether an <c>UPDLOCK</c> beside it keeps the ones a body
    /// reads; cleared with the statement's locks, as <see cref="noWaitTables"/> is.
    /// </summary>
    private Dictionary<HeapTable, bool>? readPastWrites;

    /// <summary>
    /// The view, CTE or derived table a write is reading for the rows it
    /// yields, whose read of its base table is then the write's target read
    /// (<see cref="PlanForRead"/>).
    /// </summary>
    private Schemas.View? writtenBody;

    /// <summary>The source of the join view's body this batch runs that a write goes through (<see cref="WritesThrough"/>); null for any other.</summary>
    internal FromSource? WrittenSource;

    /// <summary>
    /// Whether the write reading its target's rows goes through
    /// <paramref name="source"/>, one of a join's, to the table it writes
    /// (<see cref="Schemas.View.WrittenSources"/>).
    /// </summary>
    internal bool WritesThrough(FromSource source) => ReferenceEquals(source, this.WrittenSource) || this.writtenBody?.WrittenSources?.Contains(source) == true;

    /// <summary>Which source of the join view <paramref name="view"/> the write being read for goes through; null where it goes through none.</summary>
    internal int? WrittenSourceOf(Schemas.View view) => this.writtenBody?.WrittenViews?.TryGetValue(view, out var place) == true ? place : null;

    /// <summary>The locks of the statement of another batch this one reads a view's body for (<see cref="ReadForWriteOf"/>); null for a batch's own.</summary>
    private List<(LockResource Resource, LockMode Mode, SessionToken Owner)>? writerLocks;

    // The writing statement's locks, where the U of its target read goes.
    private List<(LockResource Resource, LockMode Mode, SessionToken Owner)> TargetReadLocks() => this.writerLocks ?? this.StatementSchemaLocks;

    /// <summary>Has this batch, running a view's body for a statement of <paramref name="outer"/>, read a write's target as that statement does.</summary>
    internal void ReadForWriteOf(BatchContext outer)
    {
        if (outer.writtenBody is null)
            return;
        this.writtenBody = outer.writtenBody;
        this.readPastWrites = outer.readPastWrites is { } past ? new(past, ReferenceEqualityComparer.Instance) : null;
        this.writerLocks = outer.TargetReadLocks();
    }

    /// <summary>
    /// Runs <paramref name="read"/>, the read of the rows <paramref name="view"/>
    /// yields for a write of its base table, as the write's target read: it
    /// locks each row as it reads it, so that no other session takes or changes
    /// one between the read and the write.
    /// </summary>
    internal T ReadForWrite<T>(Schemas.View view, Func<T> read)
    {
        this.writtenBody = view;
        try
        {
            return read();
        }
        finally
        {
            this.writtenBody = null;
        }
    }

    /// <summary>
    /// The plan a base table is read under: <paramref name="plan"/>, or, for the
    /// body of a write's target, one that takes each row in U, whatever versions
    /// the session reads — two sessions updating the first rows of one table
    /// through a <c>TOP</c> each otherwise read the values the other was about
    /// to change, and lost one increment in a hundred (measured 2026-12-25) — or,
    /// for a table of a cursor being opened or fetched from, the one that read
    /// takes (<see cref="Selection.CursorReads"/>). Under <c>READPAST</c> only
    /// the body's own source is meant, which its hint tells from a subquery's
    /// over the same table; where the hint is on the view rather than in it,
    /// and without it, both are.
    /// </summary>
    /// <exception cref="SimulatedSqlException">Msg 650: that source's own hint asks for SERIALIZABLE.</exception>
    internal DataLockPlan PlanForRead(HeapTable table, in DataLockPlan plan)
    {
        plan.Fence?.RenewFor(this.ConditionRuns);
        if (plan.Site is { } site && this.CursorReads is { } reads)
            return reads.PlanOf(site);
        if (ReferenceEquals(this.CurrentStatement.KeyEndRead, table) && plan is { NoLockReader: false, WriteTargetAddresses: null, Pages: null }
            && Simulation.IsLockableTable(table) && !table.IsMemoryOptimized && Storage.VersionStore.WriterSnapshotXid(this, table) is null)
        {
            return plan.ForKeyEnd();
        }
        if (this.writtenBody is not { } body || !ReferenceEquals(body.BaseTable, table) || plan.NoLockReader || !Simulation.IsLockableTable(table) || table.IsMemoryOptimized)
            return plan;
        // A SNAPSHOT transaction's body picks its rows as the snapshot sees them,
        // the conflict one brings met as it is written (TargetRead.Snapshot).
        if (!this.WritesPastLocks(table) && Storage.VersionStore.WriterSnapshotXid(this, table) is not null)
            return plan;
        if (!this.WritesPastLocks(table))
            return plan.Pages is not null ? plan : plan.SerializableRangeMode is null ? plan.ForWrittenBody(plan.SkipBlockedRows, kept: false) : plan.ForKeyEnd();
        if (!plan.SkipBlockedRows && body.BodyReadsPast)
            return plan;
        return plan.SerializableRangeMode is null
            ? plan.ForWrittenBody(readsPast: true, this.readPastWrites![table])
            : throw SimulatedSqlException.ReadPastOutsideReadCommitted();
    }

    /// <summary>
    /// Whether a lock this batch's parse takes is only logged, for the run to
    /// take as it replays the parse (<see cref="ParsesForRun"/>); a lock no log
    /// would carry declines the parse instead of going untaken.
    /// </summary>
    private bool DefersLock()
    {
        if (!this.ParsesForRun)
            return false;
        _ = this.ReplayLockLog ?? throw new RunParseDeclinedException();
        return true;
    }

    /// <summary>
    /// Acquires <paramref name="mode"/> on <paramref name="resource"/> for
    /// the current connection, honoring the connection's
    /// <see cref="SimulatedDbConnection.LockTimeoutMillis"/>, and records the
    /// acquisition in <see cref="StatementSchemaLocks"/> so the dispatch
    /// loop releases it at statement end. The two-phase split (acquire then
    /// record) is fine because <see cref="LockManager.Acquire"/> can only
    /// fail by throwing — on success the lock IS held, and we always reach
    /// the append. On throw the lock isn't held, no cleanup needed.
    /// </summary>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    public void AcquireStatementLock(LockResource resource, LockMode mode, bool noWait = false)
    {
        this.ReplayLockLog?.Add(new ReplayedLock(resource, mode, noWait, transactionScoped: false));
        if (this.DefersLock())
            return;
        var connection = this.Connection;
        if (mode == LockMode.SchemaModification)
            this.AskAnewForChange(resource);
        var owner = connection.LockOwner;
        connection.Simulation.LockManager.Acquire(resource, mode, owner, noWait ? 0 : connection.LockTimeoutMillis);
        this.StatementSchemaLocks.Add((resource, mode, owner));
        connection.CurrentTransaction?.NoteDatabase(resource);
    }

    /// <summary>
    /// Lets go of the statement's own <paramref name="mode"/> on
    /// <paramref name="resource"/> before the statement ends — a lock real
    /// holds only while the statement compiles. False when the statement holds
    /// none.
    /// </summary>
    public bool ReleaseStatementLock(LockResource resource, LockMode mode)
    {
        var held = this.StatementSchemaLocks;
        for (var i = held.Count - 1; i >= 0; i--)
        {
            var (locked, lockedMode, owner) = held[i];
            if (!ReferenceEquals(locked, resource) || lockedMode != mode)
                continue;
            held.RemoveAt(i);
            this.Connection.Simulation.LockManager.Release(locked, lockedMode, owner);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Lets go of the Sch-S the statement's own lookups took on
    /// <paramref name="resource"/> before it asks for the Sch-M to change it.
    /// Kept meanwhile, two statements changing one table each waited for the
    /// other's, a deadlock real, which asks for Sch-M alone, never has (probed
    /// 2026-12-27 against SQL Server 2025).
    /// </summary>
    private void AskAnewForChange(LockResource resource)
    {
        this.Connection.RefuseDefinitionBesideSuspendedRead(resource);
        while (this.ReleaseStatementLock(resource, LockMode.SchemaStability))
        {
        }
    }

    /// <summary>
    /// Lets go of every Sch-S the statement took since it held
    /// <paramref name="mark"/> statement-scoped locks — a name lookup's, which
    /// waits out another transaction's change to the object and keeps
    /// nothing, as real's metadata functions keep no object lock.
    /// </summary>
    public void ReleaseStatementSchemaStabilitySince(int mark)
    {
        var held = this.StatementSchemaLocks;
        for (var i = held.Count - 1; i >= mark; i--)
        {
            var (locked, lockedMode, owner) = held[i];
            if (lockedMode != LockMode.SchemaStability)
                continue;
            held.RemoveAt(i);
            this.Connection.Simulation.LockManager.Release(locked, lockedMode, owner);
        }
    }

    /// <summary>
    /// The Sch-M a statement that redefines <paramref name="table"/> or
    /// rewrites its rows wholesale — <c>ALTER TABLE</c>, <c>TRUNCATE</c>,
    /// <c>SWITCH</c> — takes on the table's one object lock, for the statement
    /// and, on a table that takes data locks, to the transaction's end, which
    /// waits out every transaction still holding the table's intent lock and
    /// holds new readers and writers off until this one settles, as real's
    /// object Sch-M does (probed 2026-10-01 against SQL Server 2025: a
    /// <c>TRUNCATE</c> behind an open insert waits <c>LCK_M_SCH_M</c> on the
    /// object until it commits). Without the transaction's hold, the statement
    /// swapped the rows out from under an open writer, whose rollback then
    /// wrote into pages that were gone.
    /// <para>
    /// The table's name may answer to another table by the time the lock is
    /// granted (<see cref="AskAnewForChange"/>), so a statement resolves and
    /// locks its table in one step, <c>Simulation.TryResolveTableToChange</c>.
    /// </para>
    /// </summary>
    public void AcquireTableRedefinitionLock(HeapTable table)
    {
        this.AcquireStatementLock(table.SchemaLock, LockMode.SchemaModification);
        if (Simulation.IsLockableTable(table) || IsLocalTempName(table.Name))
            this.AcquireTransactionLock(table.TableDataLock, LockMode.SchemaModification);
    }

    /// <summary>
    /// Holds <paramref name="schema"/> to the transaction's end for a
    /// statement that changes a table or type of it, or what is in it at all:
    /// it is neither dropped nor given another owner meanwhile, without which
    /// a rolled-back <c>DROP TABLE</c> put the table back into a schema that
    /// was gone. Ahead of the object's own lock, as the statements changing the
    /// schema take the two. Nothing changes <c>dbo</c>.
    /// </summary>
    public void HoldSchema(Schema schema)
    {
        if (schema.SchemaId != Database.DboSchemaId)
            this.LockSecurity(schema.Database.SecurityLocks, new(SecurityThing.Schema, schema.SchemaId), LockMode.Shared);
    }

    /// <summary>
    /// Takes the Sch-M of <paramref name="leaf"/>'s name in
    /// <paramref name="schema"/> — its object namespace, or with
    /// <paramref name="types"/> its type namespace — to the transaction's end,
    /// before a statement creating, altering, dropping or renaming the object
    /// under it looks the name up: it waits out another transaction's
    /// uncommitted change to the name, then finds the name as that change
    /// left it, and a session resolving the name meanwhile waits for this one
    /// (see <see cref="DefinitionLock"/>). <paramref name="use"/> says how the
    /// statement meets the name, which decides the state its lock timeout or
    /// deadlock reports and whether a plain create waits at all, and
    /// <paramref name="timeoutEnds"/> what the timeout ends: what an object's
    /// <c>CREATE</c>, <c>ALTER</c> or, for <paramref name="use"/>'s
    /// <see cref="DefinitionNameUse.Changes"/>, <c>DROP</c> does by default.
    /// </summary>
    public void LockDefinitionName(Schema schema, string leaf, DefinitionNameUse use = DefinitionNameUse.Changes, bool types = false, DefinitionTimeout? timeoutEnds = null)
    {
        if (this.IsSkipping)
            return;
        if (use == DefinitionNameUse.Alters && schema.HoldsObjectNamed(leaf))
            _ = this.AwaitSecurity(schema.Database.SecurityLocks, new(SecurityThing.Schema, schema.SchemaId));
        else
            this.HoldSchema(schema);
        var registry = types ? schema.TypeDefinitionLocks : schema.DefinitionLocks;
        // A table, synonym, sequence or type's CREATE meets a name an object
        // held before the change holding it as taken at once, Msg 2714 rather
        // than a wait (probed 2026-10-10 against SQL Server 2025: CREATE TABLE
        // over a function another transaction altered), so the caller's own
        // check raises it.
        if (use == DefinitionNameUse.Creates && !types && registry.TryGetValue(leaf, out var held)
            && schema.TryFindInSharedNamespace(leaf, out var present) && held.HeldBefore(present.ObjectId))
        {
            return;
        }
        var connection = this.Connection;
        var owner = connection.LockOwner;
        var locks = connection.Simulation.LockManager;
        while (true)
        {
            var nameLock = registry.GetOrAdd(leaf, static (name, names) => new DefinitionLock(names, name), registry);
            try
            {
                locks.Acquire(nameLock.Resource, LockMode.SchemaModification, owner, connection.LockTimeoutMillis);
            }
            catch (SimulatedSqlException waited) when (waited.Number is 1222 or 1205)
            {
                var state = use == DefinitionNameUse.Creates ? (byte)47
                    : (types ? schema.HoldsTypeNamed(leaf) : schema.HoldsObjectNamed(leaf)) ? (byte)56
                    : (byte)51;
                if (waited.Number == 1205)
                    throw SimulatedSqlException.TransactionDeadlocked(owner.Acting.Spid, state, waited.WaitsOnOwnThread);
                var error = SimulatedSqlException.LockRequestTimeOutExceeded(state);
                _ = NoteDefinitionTimeout(error, timeoutEnds ?? (use == DefinitionNameUse.Changes ? DefinitionTimeout.Transaction : DefinitionTimeout.AsUnderXactAbort));
                throw error;
            }
            // The lock left the registry while this statement waited for it:
            // its holder ended, and a later change registers another.
            if (!registry.TryGetValue(leaf, out var registered) || !ReferenceEquals(registered, nameLock))
            {
                locks.Release(nameLock.Resource, LockMode.SchemaModification, owner);
                continue;
            }
            if (connection.CurrentTransaction is { } transaction)
                transaction.HeldLocks.Add((nameLock.Resource, LockMode.SchemaModification, owner));
            else
                this.StatementSchemaLocks.Add((nameLock.Resource, LockMode.SchemaModification, owner));
            return;
        }
    }

    /// <summary>
    /// Takes X to the transaction's end on each of <paramref name="keys"/> of
    /// <paramref name="view"/>'s unique <paramref name="index"/>, waiting for
    /// whoever holds one (<see cref="IndexedViewKeyLock"/>), or, <paramref name="together"/>,
    /// on them all at once where nobody holds any.
    /// </summary>
    public void LockIndexedViewKeys(Schemas.View view, Storage.Index index, HashSet<SqlValueKey> keys, bool together)
    {
        var connection = this.Connection;
        var owner = connection.LockOwner;
        var locks = connection.Simulation.LockManager;
        if (locks.IsHeldBy(view.KeysLock, LockMode.Exclusive, owner))
            return;
        if (together && locks.TryAcquire(view.KeysLock, LockMode.Exclusive, owner, timeoutMillis: 0) is LockAcquireOutcome.Granted or LockAcquireOutcome.GrantedAfterWait)
        {
            this.KeepToTransactionEnd(view.KeysLock, LockMode.Exclusive, owner);
            return;
        }
        if (!locks.IsHeldBy(view.KeysLock, LockMode.IntentExclusive, owner))
            this.AcquireTransactionLock(view.KeysLock, LockMode.IntentExclusive);
        foreach (var key in keys)
        {
            while (true)
            {
                var keyLock = view.KeyLocks.GetOrAdd((index, key), static (name, registry) => new IndexedViewKeyLock(registry, name), view.KeyLocks);
                if (locks.IsHeldBy(keyLock.Resource, LockMode.Exclusive, owner))
                    break;
                locks.Acquire(keyLock.Resource, LockMode.Exclusive, owner, connection.LockTimeoutMillis);
                // Its last holder may have ended, and taken it out, meanwhile.
                if (view.KeyLocks.TryGetValue((index, key), out var registered) && ReferenceEquals(registered, keyLock))
                {
                    this.KeepToTransactionEnd(keyLock.Resource, LockMode.Exclusive, owner);
                    break;
                }
                locks.Release(keyLock.Resource, LockMode.Exclusive, owner);
            }
        }
    }

    /// <summary>
    /// Takes <paramref name="mode"/> to the transaction's end on what
    /// <paramref name="key"/> names among <paramref name="locks"/>, a
    /// database's or the server's (<see cref="SecurityLock"/>).
    /// </summary>
    public void LockSecurity(ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, SecurityLockKey key, LockMode mode)
    {
        if (this.IsSkipping)
            return;
        var connection = this.Connection;
        var owner = connection.LockOwner;
        var manager = connection.Simulation.LockManager;
        while (true)
        {
            var entry = locks.GetOrAdd(key, static (key, registry) => new SecurityLock(registry, key), locks);
            manager.Acquire(entry.Resource, mode, owner, connection.LockTimeoutMillis);
            // Its last holder may have ended, and taken it out, meanwhile.
            if (locks.TryGetValue(key, out var registered) && ReferenceEquals(registered, entry))
            {
                this.KeepToTransactionEnd(entry.Resource, mode, owner);
                return;
            }
            manager.Release(entry.Resource, mode, owner);
        }
    }

    /// <summary>Lets go of the last <see cref="LockSecurity"/> of <paramref name="key"/> in <paramref name="mode"/>.</summary>
    public void ReleaseSecurity(ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, SecurityLockKey key, LockMode mode)
    {
        if (!locks.TryGetValue(key, out var entry))
            return;
        var held = this.Connection.CurrentTransaction is { } transaction ? transaction.HeldLocks : this.StatementSchemaLocks;
        var last = held.FindLastIndex(hold => ReferenceEquals(hold.Resource, entry.Resource) && hold.Mode == mode);
        if (last < 0)
            return;
        var owner = held[last].Owner;
        held.RemoveAt(last);
        this.Connection.Simulation.LockManager.Release(entry.Resource, mode, owner);
    }

    /// <summary>Whether this session holds what <paramref name="key"/> names among <paramref name="locks"/>.</summary>
    public bool HoldsSecurity(ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, SecurityLockKey key) =>
        locks.TryGetValue(key, out var entry) && this.Connection.Simulation.LockManager.IsHeldBy(entry.Resource, this.Connection.LockOwner);

    /// <summary>Waits while another transaction's change holds what <paramref name="key"/> names among <paramref name="locks"/>, answering whether anything held it.</summary>
    public bool AwaitSecurity(ConcurrentDictionary<SecurityLockKey, SecurityLock> locks, SecurityLockKey key)
    {
        if (this.IsSkipping || !locks.TryGetValue(key, out var entry))
            return false;
        // The compile walk doesn't wait on another session's change for the run.
        if (this.ParsesForRun)
            throw new RunParseDeclinedException();
        var connection = this.Connection;
        connection.Simulation.LockManager.AwaitHolders(entry.Resource, connection.LockOwner, connection.LockTimeoutMillis);
        return true;
    }

    private void KeepToTransactionEnd(LockResource resource, LockMode mode, SessionToken owner)
    {
        if (this.Connection.CurrentTransaction is { } transaction)
            transaction.HeldLocks.Add((resource, mode, owner));
        else
            this.StatementSchemaLocks.Add((resource, mode, owner));
    }

    /// <summary>
    /// Lets go of one hold <see cref="LockDefinitionName"/> took on
    /// <paramref name="leaf"/>'s name for a statement that found nothing to
    /// change under it — a <c>DROP</c> of a missing object — so the name isn't
    /// held to the transaction's end for a change that never happened.
    /// </summary>
    public void ReleaseDefinitionName(Schema schema, string leaf, bool types = false)
    {
        if (this.IsSkipping || !(types ? schema.TypeDefinitionLocks : schema.DefinitionLocks).TryGetValue(leaf, out var nameLock))
            return;
        var connection = this.Connection;
        var held = connection.CurrentTransaction is { } transaction ? transaction.HeldLocks : this.StatementSchemaLocks;
        for (var i = held.Count - 1; i >= 0; i--)
        {
            var (resource, mode, owner) = held[i];
            if (ReferenceEquals(resource, nameLock.Resource) && mode == LockMode.SchemaModification)
            {
                held.RemoveAt(i);
                connection.Simulation.LockManager.Release(resource, mode, owner);
                return;
            }
        }
    }

    /// <summary>
    /// Takes Sch-M on <paramref name="target"/> to the transaction's end — an
    /// object a statement replaces or drops, or the one it is about to publish
    /// — so a session that found the object waits for the change to settle,
    /// as real's object Sch-M holds it (probed 2026-10-10 against SQL Server
    /// 2025), and notes the object against the name's
    /// <see cref="LockDefinitionName"/> lock for the catalog reads seeking its
    /// id. <paramref name="schema"/> holds the name in its object namespace,
    /// or with <paramref name="types"/> in its type namespace;
    /// <paramref name="created"/> says the statement creates the object rather
    /// than finding it under the name.
    /// </summary>
    public void LockDefinition(Schema schema, Schemas.SchemaObject target, bool created = false, bool types = false, DefinitionTimeout? timeoutEnds = null)
    {
        if (this.IsSkipping)
            return;
        try
        {
            this.AcquireTransactionLock(target.SchemaLock, LockMode.SchemaModification);
        }
        catch (SimulatedSqlException timedOut) when (timedOut.Number == 1222
            && NoteDefinitionTimeout(timedOut, timeoutEnds ?? (created ? DefinitionTimeout.AsUnderXactAbort : DefinitionTimeout.Transaction)))
        {
            throw;
        }
        if (!created)
            Simulation.KeepOwner(this, schema.Database, target.OwnerPrincipalId);
        this.NoteDefinedObject(schema, target.Name, target.ObjectId, prior: !created, types);
    }

    /// <summary>Marks a definition statement's lock timeout with what it ends; always false, so a filter can call it.</summary>
    public static bool NoteDefinitionTimeout(SimulatedSqlException timedOut, DefinitionTimeout ends)
    {
        timedOut.EndsDefinitionTransaction = ends == DefinitionTimeout.Transaction;
        timedOut.AbortsAsUnderXactAbort = ends == DefinitionTimeout.AsUnderXactAbort;
        return false;
    }

    /// <summary>
    /// Notes <paramref name="objectId"/> against the lock this session's
    /// statement holds on <paramref name="leaf"/>'s name, if any — what a
    /// catalog read seeking that id meets once the object is gone — and with
    /// <paramref name="prior"/> as an object that held the name before the
    /// change (see <see cref="DefinitionNameUse.Creates"/>).
    /// </summary>
    public void NoteDefinedObject(Schema schema, string leaf, int objectId, bool prior, bool types = false)
    {
        if (!this.IsSkipping && (types ? schema.TypeDefinitionLocks : schema.DefinitionLocks).TryGetValue(leaf, out var nameLock))
            nameLock.NoteObject(objectId, prior);
    }

    /// <summary>
    /// Waits while another transaction's uncommitted change holds
    /// <paramref name="leaf"/>'s name in <paramref name="registry"/> — a name a
    /// resolution found no object under, which real's lookup meets as the
    /// change's lock on the name's catalog row (probed 2026-10-10 against SQL
    /// Server 2025: <c>LCK_M_S</c> on a key, however the session reads). A
    /// name an object answers to waits on that object's Sch-S instead.
    /// </summary>
    public void AwaitDefinitionName(ConcurrentDictionary<string, DefinitionLock> registry, string leaf)
    {
        if (registry.IsEmptyLockFree() || !registry.TryGetValue(leaf, out var nameLock))
            return;
        // The compile walk waits as it binds the name, not for the run.
        if (this.ParsesForRun)
            throw new RunParseDeclinedException();
        var connection = this.Connection;
        var owner = connection.LockOwner;
        var locks = connection.Simulation.LockManager;
        locks.Acquire(nameLock.Resource, LockMode.Shared, owner, connection.LockTimeoutMillis);
        locks.Release(nameLock.Resource, LockMode.Shared, owner);
    }

    /// <summary>
    /// Waits on every uncommitted definition change another transaction holds
    /// in <paramref name="database"/> that a read of <paramref name="view"/>
    /// meets, before the read generates its rows. Real reads the catalog
    /// rows such a change locks under every isolation level but
    /// <c>READ UNCOMMITTED</c> — <c>SNAPSHOT</c> and <c>READ_COMMITTED_SNAPSHOT</c>
    /// included — and seeks them where the query's predicate offers an
    /// equality on a name or an object id, so a seek waits only on the change
    /// to that name or object while a scan waits on every change (probed
    /// 2026-10-10 against SQL Server 2025: <c>WHERE name = 'other'</c> and
    /// <c>sys.schemas</c> read on, <c>WHERE type = 'U'</c> and an unfiltered
    /// <c>sys.columns</c> wait). <paramref name="seekColumn"/> and
    /// <paramref name="seekValues"/> carry the pushed-down equality, null for
    /// a scan.
    /// </summary>
    public void AwaitCatalogDefinitions(Schemas.CatalogView view, Database database, string? seekColumn, SqlValue[]? seekValues)
    {
        if (this.IsSkipping || this.Connection.SessionIsolationLevel == System.Data.IsolationLevel.ReadUncommitted)
            return;
        foreach (var list in view.ListsSecurity)
        {
            if (!view.ListsServerSecurity && list.Thing is SecurityThing.Principals or SecurityThing.Schemas && BuiltInToken.Equals(seekColumn, "name") && seekValues is not null)
                this.AwaitSecurityNamed(database, list.Thing, seekValues);
            else
                _ = this.AwaitSecurity(view.ListsServerSecurity ? this.Connection.Simulation.SecurityLocks : database.SecurityLocks, list);
        }
        if (!view.ListsObjects)
            return;
        foreach (var (_, schema) in database.Schemas)
        {
            if (schema.DefinitionLocks.IsEmptyLockFree())
                continue;
            foreach (var (_, nameLock) in schema.DefinitionLocks)
            {
                if (SeekMeets(nameLock, database.Collation, seekColumn, seekValues))
                    this.AwaitDefinitionName(schema.DefinitionLocks, nameLock.Name);
            }
        }
    }

    // For a read of the principals or schemas of these names alone.
    private void AwaitSecurityNamed(Database database, SecurityThing list, SqlValue[] names)
    {
        var locks = database.SecurityLocks;
        if (locks.IsEmptyLockFree())
            return;
        foreach (var value in names)
        {
            if (value.IsNull)
                continue;
            var name = value.CoerceTo(SqlType.NVarchar).AsString;
            _ = this.AwaitSecurity(locks, list == SecurityThing.Schemas ? new(SecurityThing.SchemaName, name: name) : new(name));
            if (list == SecurityThing.Schemas && database.Schemas.TryGetValue(name, out var schema))
                _ = this.AwaitSecurity(locks, new(SecurityThing.Schema, schema.SchemaId));
            else if (list == SecurityThing.Principals && database.Principals.TryGetValue(name, out var principal))
                _ = this.AwaitSecurity(locks, new(SecurityThing.Principal, principal.PrincipalId));
        }
    }

    // Whether a catalog read seeking seekColumn for seekValues reads the row
    // of nameLock's name: a name column seeks the name, an object-id column
    // the objects the change touched, and any other column is read as a scan.
    private static bool SeekMeets(DefinitionLock nameLock, Collation collation, string? seekColumn, SqlValue[]? seekValues)
    {
        if (seekColumn is null || seekValues is null)
            return true;
        var byName = BuiltInToken.Equals(seekColumn, "name") || seekColumn.EndsWith("_NAME", StringComparison.OrdinalIgnoreCase);
        // sys.sysobjects and its like call the object's id "id".
        var byId = BuiltInToken.Equals(seekColumn, "object_id") || BuiltInToken.Equals(seekColumn, "major_id") || BuiltInToken.Equals(seekColumn, "id");
        if (!byName && !byId)
            return true;
        foreach (var value in seekValues)
        {
            if (value.IsNull)
                continue;
            if (byName
                ? value.Type.Category != SqlTypeCategory.String || collation.Equals(value.CoerceTo(SqlType.NVarchar).AsString, nameLock.Name)
                : value.Type.Category != SqlTypeCategory.Integer || Array.IndexOf(nameLock.ObjectIds, (int)value.CoerceTo(SqlType.BigInt).AsInt64) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Acquires <paramref name="mode"/> on <paramref name="resource"/> for
    /// the current connection and records the acquisition against the
    /// active <see cref="SimulatedDbTransaction"/>, so the lock releases at
    /// COMMIT / ROLLBACK instead of statement end. Used for X data locks
    /// (which must span the transaction under READ COMMITTED) and HOLDLOCK-
    /// upgraded S locks (held until tx end matching SERIALIZABLE).
    /// </summary>
    /// <remarks>
    /// When no transaction is active, the lock falls back to statement-end
    /// release (recorded in <see cref="StatementSchemaLocks"/>) — auto-
    /// commit semantics, matching real SQL Server's implicit-commit-after-
    /// statement behavior for DML outside <c>BEGIN TRAN</c>.
    /// </remarks>
    public void AcquireTransactionLock(LockResource resource, LockMode mode, bool noWait = false)
    {
        this.ReplayLockLog?.Add(new ReplayedLock(resource, mode, noWait, transactionScoped: true));
        if (this.DefersLock())
            return;
        var connection = this.Connection;
        if (mode == LockMode.SchemaModification)
            this.AskAnewForChange(resource);
        var owner = connection.LockOwner;
        connection.Simulation.LockManager.Acquire(resource, mode, owner, noWait ? 0 : connection.LockTimeoutMillis);
        resource.KeyGroup?.Table.Heap.AwaitWriteInProgress();
        if (connection.CurrentTransaction is { } tx)
        {
            tx.HeldLocks.Add((resource, mode, owner));
            tx.NoteDatabase(resource);
        }
        else
        {
            this.StatementSchemaLocks.Add((resource, mode, owner));
        }
    }

    /// <summary>
    /// Phase-1b entry point: acquire the appropriate table-level data lock
    /// (IS / IX / SIX / S / U / X) on <paramref name="table"/> and return a
    /// <see cref="DataLockPlan"/> describing what per-row lock the caller
    /// should acquire / probe as it enumerates or mutates rows. Routing
    /// depends on direction (<paramref name="isWrite"/>), hints
    /// (<paramref name="hints"/>), and the session's
    /// <see cref="SimulatedDbConnection.SessionIsolationLevel"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Table-level mode selection:
    /// <list type="bullet">
    /// <item><c>TABLOCKX</c> on read or write → table-X (skips row-level).</item>
    /// <item><c>TABLOCK</c> on read → table-S; on write → table-X.</item>
    /// <item>Write (no TABLOCK*) → table-IX.</item>
    /// <item>Read <c>XLOCK</c> / <c>UPDLOCK</c> → table-IX (intent to write).</item>
    /// <item>Read session <c>SERIALIZABLE</c> (no TABLOCK*) → table-IS
    /// tx-scoped, with phantom protection deferred to whoever consumes the
    /// source: key-range locks on the keys the predicate reaches when it is
    /// sargable on an indexed leading column, on every key otherwise, and a
    /// table-S over a heap. See <see cref="EnsureSerializableTableLock"/>.</item>
    /// <item>Read session <c>READ UNCOMMITTED</c> / hint <c>NOLOCK</c> → no
    /// table-level lock acquired (dirty read).</item>
    /// <item>Read default (RC / RR / HOLDLOCK hint) → table-IS, tx-scoped
    /// under RR, whose row locks outlive the statement.</item>
    /// </list>
    /// </para>
    /// <para>
    /// Per-row plan:
    /// <list type="bullet">
    /// <item>NOLOCK / RU isolation → no per-row lock; reader doesn't probe.</item>
    /// <item>RC reader → no row-S acquisition; reader probes each row for
    /// an incompatible row-X holder and waits (or skips with READPAST).</item>
    /// <item>RR reader → row-S tx-scoped per row it returns.</item>
    /// <item>SERIALIZABLE reader → no per-row acquire; the key locks (or a
    /// heap's table-S) cover both the rows read and the gaps between them,
    /// since a writer tests its row's keys against every held key lock
    /// whatever its own isolation level.</item>
    /// <item>UPDLOCK reader → row-U tx-scoped per touched row.</item>
    /// <item>XLOCK reader → row-X tx-scoped per touched row.</item>
    /// <item>Writer (table-IX) → row-X tx-scoped per mutated row.</item>
    /// <item>TABLOCK* → no per-row lock (the table-level lock covers).</item>
    /// </list>
    /// </para>
    /// <para>
    /// Skips data-lock acquisition entirely for tables that aren't shared
    /// across connections (table variables, local temp tables, system
    /// tables) — same set that <see cref="TryResolveTable"/> bypasses for
    /// Sch-S acquisition. Returns <see cref="DataLockPlan.Bypass"/> in
    /// that case so the caller's per-row logic naturally short-circuits.
    /// </para>
    /// </remarks>
    public DataLockPlan AcquireDataLockIfApplicable(HeapTable table, Selection.TableHintInfo hints, bool isWrite, bool readsRows = true)
    {
        // READCOMMITTED in a SNAPSHOT transaction reads as a READ COMMITTED
        // session does: under locks, unless the database versions those reads
        // (probed 2026-12-28 against SQL Server 2025).
        var leavesSnapshot = !isWrite && hints.NamedLevel is not null && !table.IsMemoryOptimized && this.Connection.SessionIsolationLevel == System.Data.IsolationLevel.Snapshot;
        if (leavesSnapshot && hints.ReadCommitted && !this.DatabaseFor(table).ReadCommittedSnapshot)
            hints.ReadCommittedLock = true;
        var plan = this.AcquireDataLockCore(table, hints, isWrite, readsRows);
        if (!isWrite && !plan.NoLockReader && hints.LocksRead)
            plan = plan.WithVersioningRule(lockingRead: true, snapshotConflictCheck: hints.UpdLock || hints.XLock || hints.TabLockX);
        if (leavesSnapshot)
            plan = plan.LeavingSnapshot();
        if (this.CursorTables is not { } declared || isWrite || this.IsSkipping || table.IsTableVariable)
            return plan;
        declared.Add(new(table, hints.NoWait));
        return plan.At(new CursorReadSite(table, hints));
    }

    /// <summary>
    /// Takes the table lock a bulk load holds on <paramref name="table"/> to its
    /// transaction's end: IX, or with <paramref name="whole"/>, its
    /// <c>TABLOCK</c>, what lets the load alone at the table — BU in a heap
    /// without an index, which other loads share; Sch-M where a nonclustered
    /// index is kept up beside a heap or the clustered one is empty; X in a
    /// clustered table with rows, a heap whose indexes are all disabled, and one
    /// the transaction has locked already (probed 2026-12-26 against SQL
    /// Server 2025).
    /// </summary>
    public void AcquireBulkLoadLock(HeapTable table, bool whole)
    {
        this.CurrentStatement.KeepsRowLocks = true;
        LockMode? mode = null;
        if (whole)
        {
            var clustered = table.HasClusteredIndex();
            var indexed = table.KeyConstraints.Exists(static key => !key.IsDisabled) || table.Indexes.Exists(static index => !index.IsDisabled);
            var locks = this.Connection.Simulation.LockManager;
            mode = clustered ? table.Heap.RowCount == 0 ? LockMode.SchemaModification : LockMode.Exclusive
                : indexed ? LockMode.SchemaModification
                : !table.KeyConstraints.IsEmpty || !table.Indexes.IsEmpty || locks.IsHeldBy(table.TableDataLock, LockMode.IntentExclusive, this.Connection.LockOwner) ? LockMode.Exclusive
                : LockMode.BulkUpdate;
        }
        _ = this.AcquireDataLockCore(table, default, isWrite: true, readsRows: false, mode);
    }

    /// <summary>
    /// Takes the table lock a view's or inline function's body wants on
    /// <paramref name="table"/> for the statement reading it, or logs it with
    /// the statement's own for a run of its plan: real locks every table a
    /// query names as it starts, whether or not it comes to read the body's
    /// rows (probed 2026-12-25 against SQL Server 2025: a view hinted
    /// <c>TABLOCKX</c> inside holds its table under <c>WHERE 1 = 0</c>).
    /// </summary>
    private void LockBodyRead(HeapTable table, in Selection.TableHintInfo hints, bool readsRows)
    {
        if (this.BindsOnly)
            this.BoundFor?.LockBodyRead(table, hints, readsRows);
        else if (!this.IsSkipping)
            _ = this.AcquireDataLockIfApplicable(table, hints, isWrite: false, readsRows);
    }

    // `bulkLoad` is the mode of a bulk load's lock on the whole table.
    private DataLockPlan AcquireDataLockCore(HeapTable table, Selection.TableHintInfo hints, bool isWrite, bool readsRows, LockMode? bulkLoad = null)
    {
        // A vector index makes its table read-only, which real settles
        // optimizing the writing statement — an un-taken branch included
        // when the batch compiles before it runs — and which ends the batch.
        if (isWrite && !table.VectorIndexes.IsEmpty)
            this.RejectOptimizedWrite(SimulatedSqlException.VectorIndexedTableIsReadOnly(table.Name));

        // The table hints a memory-optimized table refuses, and the SNAPSHOT
        // hint only one takes, are refused compiling the batch (probed
        // 2026-10-02 against SQL Server 2025).
        if (table.IsMemoryOptimized)
        {
            if (hints.RefusedByMemoryOptimized is { } refusedHints)
                throw SimulatedSqlException.TableOptionsNotSupportedWithMemoryOptimized(refusedHints);
            if (table.IsTableVariable)
                return DataLockPlan.Bypass;
            if (this.IsSkipping || this.BindsOnly)
                return DataLockPlan.Bypass;
            // The check reads the transaction the statement runs in.
            if (this.ParsesForRun)
                throw new RunParseDeclinedException();
            this.CheckMemoryOptimizedIsolation(table, hints, readsRows);
            // No table lock and no reader lock: every read is a snapshot read
            // (ResolveSnapshotXidForRead), and a write's row lock only detects
            // a conflict, which AcquireOnTable turns into Msg 41302. The read's
            // plan isn't NOLOCK's, whose scan reads the heap's live rows — the
            // in-flight writes of other transactions among them.
            return isWrite
                ? new DataLockPlan(rowMode: LockMode.Exclusive, rowTxScoped: true, skipBlockedRows: false, noLockReader: false)
                : new DataLockPlan(rowMode: null, rowTxScoped: false, skipBlockedRows: false, noLockReader: false);
        }
        if (hints.Snapshot && !table.IsTableVariable)
            throw SimulatedSqlException.SnapshotHintOnDiskTable();

        // A skipped statement — an un-taken branch, or a batch compiling before
        // it runs — touches no rows, and a transaction-scoped lock taken for it
        // would outlive it. Nor does a body parsed to be bound alone, whose
        // wait would come as the batch compiles, ahead of its LOCK_TIMEOUT:
        // the statement it is bound for takes its table locks as it runs. One
        // that only describes its result reads none either.
        if (this.IsSkipping || this.Connection.FmtOnly)
            return DataLockPlan.Bypass;
        if (this.BindsOnly)
        {
            this.BoundFor?.LockBodyRead(table, hints, readsRows);
            return DataLockPlan.Bypass;
        }
        if (table.IsTableVariable)
            return DataLockPlan.Bypass;
        if (IsLocalTempName(table.Name))
            return this.AcquireLocalTempLock(table, hints, isWrite);

        if (hints.NoWait)
        {
            _ = (this.noWaitTables ??= []).Add(table);
            this.ReplayLockLog?.Add(new ReplayedLock(table));
        }

        var connection = this.Connection;
        var isolation = connection.SessionIsolationLevel;

        // SNAPSHOT isolation reaching a user table in a database where
        // ALLOW_SNAPSHOT_ISOLATION is OFF raises Msg 3952. Probe-confirmed
        // the rejection point is the first user-table access, not the SET
        // statement and not BeginTransaction. The bypass paths above
        // (table-variable / local-temp / system table) are the same ones
        // real SQL Server doesn't apply Msg 3952 to — system catalogs work
        // fine inside an SI session regardless of the database flag. The flag
        // that governs is the *table's* database, not the session's: an SI
        // session in a snapshot-enabled database reading a three-part name in
        // one that isn't raises 3952 naming the target (probe-confirmed). A read
        // whose hint names another level reads no snapshot (probed 2026-12-30).
        if (isolation == System.Data.IsolationLevel.Snapshot && (isWrite || (hints.NamedLevel is null && !hints.NoLock)) && this.DatabaseFor(table) is { AllowSnapshotIsolation: false } snapshotDisabled)
            throw SimulatedSqlException.SnapshotIsolationNotAllowed(snapshotDisabled.Name);

        // Read uncommitted / NOLOCK: skip everything. Dirty-read semantics —
        // save for a READ UNCOMMITTED session's read carrying a hint that
        // names a locking level of its own, which real takes as written
        // (probed 2026-10-03 against SQL Server 2025).
        if (!isWrite && (hints.NoLock || (isolation == System.Data.IsolationLevel.ReadUncommitted && !hints.LocksRead && !hints.ReadCommitted)))
            return DataLockPlan.NoLock;

        // READCOMMITTED and READCOMMITTEDLOCK read their table at READ
        // COMMITTED under a REPEATABLE READ or SERIALIZABLE session too,
        // keeping no row lock past the row (probed 2026-10-08 against SQL
        // Server 2025: a reader suspended mid-result holding OBJECT IS and
        // the current page's S alone), and REPEATABLEREAD at REPEATABLE READ
        // under a SERIALIZABLE one, locking no range (probed 2026-12-28).
        var lockingLevel = isWrite || isolation is not (System.Data.IsolationLevel.RepeatableRead or System.Data.IsolationLevel.Serializable) ? isolation
            : hints.NamedLevel ?? isolation;

        // A row-versioned read — READ_COMMITTED_SNAPSHOT's or a SNAPSHOT
        // transaction's — carrying TABLOCK and no locking hint reads its
        // versions as any other does, without the table S (probed 2026-10-03
        // against SQL Server 2025: it reads past an open writer's IX).
        if (!isWrite && hints.TabLock && !hints.LocksRead
            && (isolation == System.Data.IsolationLevel.Snapshot
                || (isolation == System.Data.IsolationLevel.ReadCommitted && this.DatabaseFor(table).ReadCommittedSnapshot)))
        {
            hints.TabLock = false;
        }

        // A snapshot older than the table's definition can't reach it, since
        // metadata isn't versioned (see VersionStore.NoteDefinitionChange); a
        // NOLOCK read reads no snapshot and goes ahead (probed 2026-10-01), as
        // does one whose hint names a level (probed 2026-12-28).
        if (isolation == System.Data.IsolationLevel.Snapshot && (isWrite || hints.NamedLevel is null)
            && connection.CurrentTransaction is { SnapshotXid: { } snapshotXid }
            && Volatile.Read(ref table.DefinitionXid) > snapshotXid)
        {
            throw SimulatedSqlException.SnapshotTableDefinitionChanged(this.DatabaseFor(table).Name);
        }

        if (bulkLoad is { } whole)
        {
            this.AcquireTransactionLock(table.TableDataLock, whole);
            return new DataLockPlan(rowMode: LockMode.Exclusive, rowTxScoped: true, skipBlockedRows: false, noLockReader: false);
        }

        // TABLOCKX: table-X tx-scoped; no per-row work.
        if (hints.TabLockX)
        {
            this.AcquireTransactionLock(table.TableDataLock, LockMode.Exclusive, hints.NoWait);
            return new DataLockPlan(rowMode: null, rowTxScoped: false, skipBlockedRows: false, noLockReader: false);
        }

        if (hints.TabLock)
        {
            // A read taking UPDLOCK or XLOCK at the table takes its X, held to
            // the transaction's end at any level (probed 2026-10-09 against
            // SQL Server 2025: OBJECT X under READ COMMITTED and REPEATABLE
            // READ alike).
            if (isWrite || hints.UpdLock || hints.XLock)
            {
                this.AcquireTransactionLock(table.TableDataLock, LockMode.Exclusive, hints.NoWait);
                return new DataLockPlan(rowMode: null, rowTxScoped: false, skipBlockedRows: false, noLockReader: false);
            }
            // Reader TABLOCK: table-S. Tx-scoped iff HOLDLOCK/SER/REPEATABLE or session RR/SER.
            var tabLockTxScoped = hints.Serializable
                || hints.Repeatable
                || lockingLevel is System.Data.IsolationLevel.RepeatableRead or System.Data.IsolationLevel.Serializable;
            if (tabLockTxScoped)
                this.AcquireTransactionLock(table.TableDataLock, LockMode.Shared, hints.NoWait);
            else
                this.AcquireStatementLock(table.TableDataLock, LockMode.Shared, hints.NoWait);
            return new DataLockPlan(rowMode: null, rowTxScoped: false, skipBlockedRows: false, noLockReader: false);
        }

        if (isWrite)
        {
            this.AcquireTransactionLock(table.TableDataLock, LockMode.IntentExclusive, hints.NoWait);
            // A write under PAGLOCK takes the X of each page its rows are on
            // (AcquireRowLockTxScoped), its row X kept for the reads that
            // probe rows (probed 2026-10-09 against SQL Server 2025: an
            // UPDATE of six rows held the X of their two pages).
            if (hints.PagLock)
            {
                _ = (this.pageLockedWrites ??= []).Add(table);
                this.HasSessionScopedReference = true;
            }
            if (hints.ReadPast)
            {
                var kept = hints.UpdLock || hints.XLock || hints.Repeatable;
                this.NoteReadPastWrite(table, kept);
                this.ReplayLockLog?.Add(ReplayedLock.ForReadPastWrite(table, kept));
            }
            return new DataLockPlan(rowMode: LockMode.Exclusive, rowTxScoped: true, skipBlockedRows: false, noLockReader: false);
        }

        // A PAGLOCK read locks each page its rows are on in place of the rows
        // — U or X under UPDLOCK / XLOCK, S otherwise — holding them to the
        // transaction's end under REPEATABLE READ and SERIALIZABLE, which take
        // no range lock beside them, and under READ COMMITTED only the page it
        // stands on (probed 2026-10-09 against SQL Server 2025); a versioned
        // read stays versioned.
        if (hints.PagLock
            && (hints.LocksRead || !(isolation == System.Data.IsolationLevel.Snapshot
                || (isolation == System.Data.IsolationLevel.ReadCommitted && this.DatabaseFor(table).ReadCommittedSnapshot))))
        {
            this.HasSessionScopedReference = true;
            if (hints.XLock || hints.UpdLock)
            {
                this.AcquireTransactionLock(table.TableDataLock, LockMode.IntentExclusive, hints.NoWait);
                return new DataLockPlan(rowMode: null, rowTxScoped: false, skipBlockedRows: hints.ReadPast, noLockReader: false,
                    pages: new PagePosition(hints.XLock ? LockMode.Exclusive : LockMode.Update, held: true));
            }
            var holdsPages = hints.Serializable || hints.Repeatable
                || lockingLevel is System.Data.IsolationLevel.RepeatableRead or System.Data.IsolationLevel.Serializable;
            if (holdsPages)
                this.AcquireTransactionLock(table.TableDataLock, LockMode.IntentShared, hints.NoWait);
            else
                this.AcquireStatementLock(table.TableDataLock, LockMode.IntentShared, hints.NoWait);
            return new DataLockPlan(rowMode: null, rowTxScoped: false, skipBlockedRows: hints.ReadPast, noLockReader: false,
                pages: new PagePosition(LockMode.Shared, holdsPages));
        }

        // Reader path (no TABLOCK*).
        var serializable = hints.Serializable || lockingLevel == System.Data.IsolationLevel.Serializable;
        if (hints.XLock || hints.UpdLock)
        {
            // Table-IX either way — probed, real reports IX at the object for
            // an UPDLOCK / XLOCK read whatever the isolation level.
            this.AcquireTransactionLock(table.TableDataLock, LockMode.IntentExclusive, hints.NoWait);
            var hintedRowMode = hints.XLock ? LockMode.Exclusive : LockMode.Update;
            if (!serializable)
                return new DataLockPlan(rowMode: hintedRowMode, rowTxScoped: true, skipBlockedRows: hints.ReadPast, noLockReader: false);
            // SERIALIZABLE on top of the hint: real fences the same interval a
            // plain SERIALIZABLE read would, in the mode the hint names —
            // RangeS-U for UPDLOCK, RangeX-X for XLOCK (probe-confirmed, and
            // neither takes a plain key lock beside it). The per-row hold stays
            // on top: range modes live on resources of their own here, so
            // dropping the row-U / row-X would stop blocking the readers and
            // writers that take one without ever probing a range.
            this.HasSessionScopedReference = true;
            return new DataLockPlan(
                rowMode: hintedRowMode, rowTxScoped: true, skipBlockedRows: hints.ReadPast, noLockReader: false,
                serializableRangeMode: hints.XLock ? LockMode.RangeExclusiveExclusive : LockMode.RangeSharedUpdate,
                fence: new PhantomFenceState());
        }
        if (serializable)
        {
            // SERIALIZABLE / HOLDLOCK hint. Only table-IS is settled here —
            // the predicate that decides between key-range locks and the
            // whole-table fallback isn't known at FROM-source resolution, so
            // the plan carries the obligation forward (see
            // DataLockPlan.SerializableRangeMode). The IS is tx-scoped, not
            // statement-scoped, so a concurrent TABLOCKX still conflicts for
            // as long as the ranges are held — that writer takes no per-row
            // lock, so the range probe would never see it.
            this.AcquireTransactionLock(table.TableDataLock, LockMode.IntentShared, hints.NoWait);
            // Not plan-cacheable: the plan's PhantomFenceState records
            // whether the fence is settled, and a replay sharing it would find
            // the first execution's fence already taken and take none.
            this.HasSessionScopedReference = true;
            return new DataLockPlan(
                rowMode: null, rowTxScoped: false, skipBlockedRows: hints.ReadPast, noLockReader: false,
                serializableRangeMode: LockMode.RangeSharedShared,
                fence: new PhantomFenceState());
        }
        // RC / RR reader. A REPEATABLE READ keeps its IS as long as the row S
        // locks under it, as real reports — it is what a TABLOCKX writer, which
        // takes no row lock, meets.
        var rowTxScoped = hints.Repeatable || lockingLevel == System.Data.IsolationLevel.RepeatableRead;
        // A read of row versions — READ_COMMITTED_SNAPSHOT's, SNAPSHOT's —
        // holds only the Sch-S its name took (probed 2026-10-08 against SQL
        // Server 2025, a reader suspended mid-result holding OBJECT Sch-S
        // alone), so a TABLOCKX writer goes ahead of it.
        if (rowTxScoped)
        {
            this.AcquireTransactionLock(table.TableDataLock, LockMode.IntentShared, hints.NoWait);
        }
        else if (hints.LocksRead || !(isolation == System.Data.IsolationLevel.Snapshot
            || (isolation == System.Data.IsolationLevel.ReadCommitted && this.DatabaseFor(table).ReadCommittedSnapshot)))
        {
            this.AcquireStatementLock(table.TableDataLock, LockMode.IntentShared, hints.NoWait);
        }
        // RR: acquire row-S tx-scoped per row.
        // RC default: probe-only (no acquire). Encoded as rowMode = null + noLockReader = false;
        // the row-touch helper distinguishes "null + noLockReader=false" (probe) from
        // "null + noLockReader=true" (skip even probe — that's the NoLock path).
        var rowMode = rowTxScoped ? (LockMode?)LockMode.Shared : null;
        return new DataLockPlan(rowMode: rowMode, rowTxScoped: rowTxScoped, skipBlockedRows: hints.ReadPast, noLockReader: false);
    }

    /// <summary>
    /// A local temp table is its session's alone, so real locks it whole, never
    /// a row or a key (probed 2026-10-09 against SQL Server 2025): a read takes
    /// S, held to the statement's end under <c>READ COMMITTED</c> and
    /// <c>TABLOCK</c> and to the transaction's under <c>REPEATABLE READ</c>,
    /// <c>SERIALIZABLE</c> and their hints; <c>UPDLOCK</c>, <c>XLOCK</c>,
    /// <c>TABLOCKX</c> and every write take X to the transaction's end; and a
    /// read of no committed state — <c>NOLOCK</c>, <c>READ UNCOMMITTED</c>,
    /// <c>SNAPSHOT</c> — holds Sch-S alone. Outside MARS a session in a
    /// transaction takes X for any access, a read of no committed state too.
    /// Only the session's other MARS requests can meet these locks: a write
    /// waits on a reader suspended mid-result over the table, as on real.
    /// </summary>
    private DataLockPlan AcquireLocalTempLock(HeapTable table, Selection.TableHintInfo hints, bool isWrite)
    {
        var connection = this.Connection;
        var isolation = connection.SessionIsolationLevel;
        if (isWrite || hints.UpdLock || hints.XLock || hints.TabLockX || (connection.CurrentTransaction is not null && !connection.RunsMars))
        {
            this.AcquireTransactionLock(table.TableDataLock, LockMode.Exclusive, hints.NoWait);
            return DataLockPlan.Bypass;
        }
        if (hints.NoLock || (!hints.LocksRead && !hints.ReadCommitted && isolation is System.Data.IsolationLevel.ReadUncommitted or System.Data.IsolationLevel.Snapshot))
        {
            this.AcquireStatementLock(table.SchemaLock, LockMode.SchemaStability, hints.NoWait);
            return DataLockPlan.Bypass;
        }
        if (hints.Repeatable || hints.Serializable
            || (!hints.ReadCommitted && !hints.ReadCommittedLock && isolation is System.Data.IsolationLevel.RepeatableRead or System.Data.IsolationLevel.Serializable))
        {
            this.AcquireTransactionLock(table.TableDataLock, LockMode.Shared, hints.NoWait);
        }
        else
        {
            this.AcquireStatementLock(table.TableDataLock, LockMode.Shared, hints.NoWait);
        }
        return DataLockPlan.Bypass;
    }

    /// <summary>
    /// Acquires <paramref name="mode"/> on the row at
    /// <c>(pageIndex, slotIndex)</c> in <paramref name="table"/>, recording
    /// it against the active transaction (the statement, outside one), and
    /// counts it toward the statement's lock escalation on the table. A row
    /// the transaction or statement has already escalated past takes no lock
    /// of its own. Before the row lock, a held key lock on the row's keys is
    /// tested as <paramref name="purpose"/> says it must be.
    /// <paramref name="byStatement"/> records it against the statement, whatever
    /// the transaction (<see cref="DataLockPlan.HeldByStatement"/>).
    /// </summary>
    public void AcquireRowLockTxScoped(HeapTable table, int pageIndex, int slotIndex, LockMode mode, RowLockPurpose purpose = RowLockPurpose.Read, bool byStatement = false)
    {
        // The page the row is on, while some read or write locks pages of the
        // table whole.
        if (Volatile.Read(ref table.ActivePageLocks) != 0 || (purpose != RowLockPurpose.Read && this.WritesPagesOf(table)))
            this.LockRowPage(table, pageIndex, slotIndex, mode, purpose != RowLockPurpose.Read);
        // Every UPDATE / DELETE path passes through here with a RID in hand,
        // so it is where their key-lock tests hang: the lock comes before the
        // write, so the slot holds the row it is about to supersede. An
        // UPDATE's new image is tested separately at the rewrite site — a row
        // moving into a fenced gap is a phantom the old image can't reveal —
        // and an INSERT tests its image before the heap write and takes its
        // X through AcquireInsertedRowLock.
        for (var attempt = 1; ; attempt++)
        {
            if (Volatile.Read(ref table.ActiveKeyRangeLocks) != 0
                && table.Heap.ReadSlotBytes(pageIndex, slotIndex) is { } liveImage)
            {
                this.TestRowKeyLocks(table, liveImage, mode, purpose);
            }
            this.AcquireRowLock(table, pageIndex, slotIndex, mode, conflictIsDelete: purpose == RowLockPurpose.Delete, byStatement: byStatement);
            // The key test and the row lock are two acquisitions where real's
            // key lock is one: a SERIALIZABLE reader can lock the key between
            // them, find the row unlocked and read it, and a write then
            // changes the row under the reader's lock, or an UPDLOCK read that
            // goes on to write deadlocks with it. A key lock taken in
            // that gap gives the row back — unless the session held it
            // already, when the reader waited on it — and waits for the key.
            if ((purpose == RowLockPurpose.Read && byStatement && !ReferenceEquals(this.CurrentStatement.KeyEndRead, table)) || attempt == Simulation.MaxTargetWalks
                || Volatile.Read(ref table.ActiveKeyRangeLocks) == 0
                || this.EscalatedModeOf(table) is not null
                || table.Heap.ReadSlotBytes(pageIndex, slotIndex) is not { } lockedImage
                || !this.IsRowKeyHeldAgainst(table, lockedImage, mode, purpose)
                || (byStatement ? this.TargetReadLocks() : this.TransactionLocks) is not { } taken
                || LastHoldOf(taken, table, (pageIndex, slotIndex), mode, this.Connection.LockOwner) is not (>= 0 and var held)
                || this.Connection.Simulation.LockManager.HoldCount(taken[held].Resource, mode, this.Connection.LockOwner) > 1)
            {
                return;
            }
            this.ReleaseRowLockAcquisition(table, pageIndex, slotIndex, mode);
        }
    }

    /// <summary>
    /// Whether a write of the row would wait for a key lock another session
    /// holds: one the walk has waited for and kept is given back first, since
    /// that session, as real's does with the one lock it has for the two, may
    /// be about to lock the row under its key.
    /// </summary>
    private bool IsKeyHeldAgainstWrite(HeapTable table, int pageIndex, int slotIndex, RowLockPurpose purpose) =>
        Volatile.Read(ref table.ActiveKeyRangeLocks) != 0
        && table.Heap.ReadSlotBytes(pageIndex, slotIndex) is { } image
        && this.IsRowKeyHeldAgainst(table, image, LockMode.Exclusive, purpose);

    // Whether another session holds a key lock that a lock of the row `image`
    // in `mode` for `purpose` would have to wait out (TestRowKeyLocks), without
    // waiting.
    private bool IsRowKeyHeldAgainst(HeapTable table, byte[] image, LockMode mode, RowLockPurpose purpose)
    {
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        foreach (var (_, group) in table.KeyLockGroups)
        {
            if (this.KeyTestOf(table, group, mode, purpose) is { } test
                && group.Find(group.ReadKey(image)) is { } resource
                && manager.HasIncompatibleHolderOtherThan(resource, test, connection.LockOwner))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The X on a row an insert has just placed, taken under the heap's latch
    /// before the row is visible (see <c>Simulation.InsertRow</c>), so it
    /// skips the key-range tests, which can wait and which the insert ran
    /// before taking the latch. No session can hold a lock on an address
    /// that didn't exist, so the acquisition never waits.
    /// </summary>
    /// <remarks>
    /// The inserter is recorded before the acquisition, whose escalation count
    /// can release this very lock with the rest of the statement's — the
    /// release clears it with the X — and not at all under a table X already
    /// covering the row, when no row lock is taken for it to describe.
    /// </remarks>
    public void AcquireInsertedRowLock(HeapTable table, int pageIndex, int slotIndex)
    {
        if (this.EscalatedModeOf(table) == LockMode.Exclusive)
            return;
        table.GetOrCreateRowLock(pageIndex, slotIndex).InsertedBy = this.Connection.LockOwner;
        this.AcquireRowLock(table, pageIndex, slotIndex, LockMode.Exclusive, underLatch: true);
    }

    private void AcquireRowLock(HeapTable table, int pageIndex, int slotIndex, LockMode mode, bool underLatch = false, bool countForEscalation = true, bool conflictIsDelete = false, bool byStatement = false)
    {
        if (this.EscalatedModeOf(table) is { } escalated && (escalated == LockMode.Exclusive || mode == LockMode.Shared))
            return;
        var connection = this.Connection;
        var resource = table.GetOrCreateRowLock(pageIndex, slotIndex);
        var owner = connection.LockOwner;
        this.AcquireOnTable(table, resource, mode, owner, sweepAbandoned: !underLatch, conflictIsDelete);
        if (byStatement)
            this.TargetReadLocks().Add((resource, mode, owner));
        else if (connection.CurrentTransaction is { } activeTx)
            activeTx.HeldLocks.Add((resource, mode, owner));
        else
            this.StatementSchemaLocks.Add((resource, mode, owner));
        // A memory-optimized table's row locks only detect write conflicts,
        // so they never escalate.
        if (countForEscalation && !table.IsMemoryOptimized)
            this.CountLocksForEscalation(table, 1, exclusive: mode != LockMode.Shared, rowLock: true);
    }

    /// <summary>
    /// Set when a target row a writer's walk waited on came back deleted while
    /// a row carrying its key (<see cref="RowIdentityKey"/>) stands again — a DELETE and INSERT of
    /// the key in the transaction the walk waited out. Real's read of the key
    /// reads the row the key holds once its writer settles, so the walk reads
    /// its rows again (<c>Simulation.MaxTargetWalks</c>): the reinserted row is
    /// at an address it never read. Cleared by each walk as it starts.
    /// </summary>
    public bool TargetKeyReinserted;

    /// <summary>
    /// Whether the statement running would run again on
    /// <see cref="TargetKeyReinserted"/> — false on its last attempt and in a
    /// trigger's statement — so a walk can stop short of work the run again
    /// replaces, such as a MERGE inserting a source row whose target it missed.
    /// </summary>
    public bool TargetWalkMayRunAgain;

    /// <summary>Notes, for <see cref="TargetKeyReinserted"/>, whether a target row the walk read as <paramref name="priorImage"/> and found deleted has its key (<see cref="RowIdentityKey"/>) back.</summary>
    private void NoteVanishedTargetRow(HeapTable table, byte[] priorImage)
    {
        if (this.TargetKeyReinserted || RowIdentityKey(table) is not var (ordinals, commons))
            return;
        var schema = table.StoredColumns;
        if (!HeapSeekCache.TryComputeKey(priorImage, ordinals, commons, schema, table.Heap, out var key))
            return;
        // Another session may hold the key deleted again by now; its write
        // is waited out, as for a reader (see RowsOfDeletedKey).
        if (this.RowsCarryingKey(table, ordinals, commons, key).Count != 0)
            this.TargetKeyReinserted = true;
    }

    /// <summary>
    /// The addresses of the rows carrying <paramref name="key"/> in
    /// <see cref="RowIdentityKey"/>'s columns, waiting out another session's
    /// delete of the key in flight, as real waits on the key's lock whoever
    /// holds it. Empty only when the rows and the deletes in flight, read one
    /// after the other, both saw the key gone with nothing put back between
    /// the reads (<see cref="HeapTable.KeysPutBack"/>): a delete settling
    /// between them otherwise reads as the key never having come back.
    /// </summary>
    private List<(int Page, int Slot)> RowsCarryingKey(HeapTable table, int[] ordinals, SqlType[] commons, SqlValueKey key)
    {
        var rows = new List<(int Page, int Slot)>();
        var schema = table.StoredColumns;
        for (var attempt = 1; ; attempt++)
        {
            var putBack = Volatile.Read(ref table.KeysPutBack);
            foreach (var (page, slot, _) in HeapSeekCache.For(table.Heap).MatchingRows(table.Heap, schema, ordinals, commons, key))
                rows.Add((page, slot));
            if (rows.Count != 0 || attempt == Simulation.MaxTargetWalks
                || (!this.AwaitKeyDeleters(table, ordinals, commons, key) && Volatile.Read(ref table.KeysPutBack) == putBack))
            {
                return rows;
            }
        }
    }

    /// <summary>
    /// Readies a row a writer's target read is about to judge — an UPDATE's,
    /// a DELETE's or a MERGE's. Real reads its target under U, so a row
    /// another session is writing is waited out in U and judged as that write
    /// left it (probed 2026-10-01 against SQL Server 2025: a MERGE, seeking or
    /// scanning, waits <c>LCK_M_U</c> on the writer's key, and an UPDATE whose
    /// row was being rewritten by a transaction that then rolled back writes
    /// from the restored row). Here the wait happens only when the row holds
    /// a lock U conflicts with; otherwise nothing is taken yet, and the lock
    /// a qualifying row needs comes from <see cref="HoldQualifyingTargetRow"/>.
    /// <paramref name="rowBytes"/> becomes the row as it stands after a wait.
    /// A memory-optimized table's target read waits for nothing: a row
    /// another session writes is a conflict the write itself meets.
    /// </summary>
    public TargetRowHold AwaitTargetRow(HeapTable table, int pageIndex, int slotIndex, ref byte[] rowBytes) =>
        this.AwaitTargetRowIn(table, pageIndex, slotIndex, ref rowBytes, LockMode.Update);

    // AwaitTargetRow waiting in mode: U for a read ahead of the write, X for a
    // write through its own seek (Selection.WhereIsClusteredKeySeek). A read
    // through a nonclustered index holds U on the row's key there while it
    // waits on the row, as real's does (Selection.MutationSeekIndex).
    private TargetRowHold AwaitTargetRowIn(HeapTable table, int pageIndex, int slotIndex, ref byte[] rowBytes, LockMode mode, KeyLockGroup? throughIndex = null)
    {
        if (this.WritesPastLocks(table))
            return this.TryTakeTargetRow(table, pageIndex, slotIndex, ref rowBytes) ? TargetRowHold.Update : TargetRowHold.Gone;
        if (!this.IsTargetRowContested(table, pageIndex, slotIndex, mode))
            return TargetRowHold.None;
        this.AcquireContestedTargetRow(table, pageIndex, slotIndex, mode, throughIndex, rowBytes);
        if (table.Heap.ReadLiveRow(pageIndex, slotIndex) is not { } current)
        {
            this.ReleaseRowLockAcquisition(table, pageIndex, slotIndex, mode, countedForEscalation: false);
            this.NoteVanishedTargetRow(table, rowBytes);
            return TargetRowHold.Gone;
        }
        rowBytes = current;
        return mode == LockMode.Exclusive ? TargetRowHold.Exclusive : TargetRowHold.Update;
    }

    // Whether another session holds a lock on the row that mode waits for.
    private bool IsTargetRowContested(HeapTable table, int pageIndex, int slotIndex, LockMode mode) =>
        !table.IsMemoryOptimized
        && (Volatile.Read(ref table.ActiveDataWriters) != 0 || Volatile.Read(ref table.ActiveUpdateLocks) != 0)
        && table.RowLocks.TryGetValue((pageIndex, slotIndex), out var resource)
        && Simulation.IsLockableTable(table)
        && this.Connection.Simulation.LockManager.HasIncompatibleHolderOtherThan(resource, mode, this.Connection.LockOwner);

    /// <summary>
    /// Whether the session that holds <paramref name="row"/>, of
    /// <paramref name="table"/>, in U or X came to it through
    /// <paramref name="index"/>, in the write it is making or a read under
    /// <c>UPDLOCK</c> or <c>XLOCK</c>. Real's took the row's key there first and
    /// has it still, so whoever comes by the same index waits for the key
    /// and holds nothing. Here the writer hasn't locked the key: it is the row
    /// that is waited for, and holding the key meanwhile would keep the writer
    /// from it, a deadlock real never meets (probed 2026-12-29 against SQL
    /// Server 2025).
    /// </summary>
    private bool IsWrittenThrough(HeapTable table, LockResource row, KeyLockGroup index) =>
        this.Connection.Simulation.LockManager.WriterOf(row, this.Connection.LockOwner) is { } writer
        && (ReferenceEquals(row.CameBy, index) || writer.TargetWalk?.ComesThrough(table, index) == true);

    /// <summary>
    /// Takes the U a write's walk holds on <paramref name="key"/> of the index
    /// it comes by while it waits for the row at <paramref name="address"/>,
    /// unless the row's writer came by it too (<see cref="IsWrittenThrough"/>),
    /// one that got the row while the key was waited for included; null when it
    /// holds nothing.
    /// </summary>
    private LockResource? HoldKeyWhileWaiting(HeapTable table, (int Page, int Slot) address, KeyLockGroup index, SqlValueKey key)
    {
        if (MeetsAtKey())
            return null;
        var indexKey = index.GetOrCreate(key);
        this.AcquireOnTable(table, indexKey, LockMode.Update, this.Connection.LockOwner);
        if (!MeetsAtKey())
            return indexKey;
        this.Connection.Simulation.LockManager.Release(indexKey, LockMode.Update, this.Connection.LockOwner);
        return null;

        bool MeetsAtKey() => table.RowLocks.TryGetValue(address, out var row) && this.IsWrittenThrough(table, row, index);
    }

    // Waits for the row in mode and keeps it, U held meanwhile on the key
    // rowBytes carries in throughIndex (HoldKeyWhileWaiting).
    private void AcquireContestedTargetRow(HeapTable table, int pageIndex, int slotIndex, LockMode mode, KeyLockGroup? throughIndex, byte[]? rowBytes)
    {
        var indexKey = throughIndex is not null && rowBytes is not null
            ? this.HoldKeyWhileWaiting(table, (pageIndex, slotIndex), throughIndex, throughIndex.ReadKey(rowBytes))
            : null;
        try
        {
            this.AcquireRowLock(table, pageIndex, slotIndex, mode, countForEscalation: false);
        }
        finally
        {
            if (indexKey is not null)
                this.Connection.Simulation.LockManager.Release(indexKey, LockMode.Update, this.Connection.LockOwner);
        }
    }

    /// <summary>
    /// <see cref="TouchRowForRead"/> of the target of an <c>UPDATE</c> or
    /// <c>DELETE</c> (<see cref="DataLockPlan.Target"/>): a row another
    /// session's lock keeps from it is waited for and then held, for the
    /// statement to keep or let go. Under <c>READPAST</c> every row is held so,
    /// and false says one was refused.
    /// </summary>
    private bool TouchTargetRow(HeapTable table, int pageIndex, int slotIndex, TargetRead target)
    {
        this.LetGoOfTargetRow(table, target);
        target.Met = (pageIndex, slotIndex);
        if (this.readPastWrites is null && Volatile.Read(ref table.ActiveDataWriters) == 0 && Volatile.Read(ref table.ActiveUpdateLocks) == 0)
            return true;
        if (this.WritesPastLocks(table))
        {
            if (!this.TryTakeRow(table, pageIndex, slotIndex, LockMode.Update, this.TargetReadLocks()))
                return false;
            target.Hold = TargetRowHold.Update;
            return true;
        }
        // Asked of X first, which U and S holders keep out as well, so that how
        // the statement waits is worked out only where there may be a wait.
        if (!this.IsTargetRowContested(table, pageIndex, slotIndex, LockMode.Exclusive))
            return true;
        var (mode, throughIndex) = target.Waits;
        if (!this.IsTargetRowContested(table, pageIndex, slotIndex, mode))
            return true;
        // A write that moved the row in the index it is read through, or out of
        // it, is met on the key it had there.
        if (throughIndex is null || !this.AwaitRowRewriter(table, (pageIndex, slotIndex), mode, target))
        {
            this.AcquireContestedTargetRow(table, pageIndex, slotIndex, mode, throughIndex, table.Heap.ReadLiveRow(pageIndex, slotIndex));
            target.Hold = mode == LockMode.Exclusive ? TargetRowHold.Exclusive : TargetRowHold.Update;
        }
        return true;
    }

    /// <summary>
    /// <see cref="AwaitTargetRow"/> of a row <paramref name="target"/>'s
    /// statement found by other means than its walk, what the wait took left in
    /// <see cref="TargetRead.Hold"/>; false when the row is gone, or passed.
    /// </summary>
    public bool AwaitListedTargetRow(HeapTable table, int pageIndex, int slotIndex, ref byte[] rowBytes, TargetRead target)
    {
        this.LetGoOfTargetRow(table, target);
        if (target.Snapshot is not null)
        {
            target.Met = (pageIndex, slotIndex);
            return true;
        }
        var hold = this.AwaitTargetRowIn(table, pageIndex, slotIndex, ref rowBytes, LockMode.Update);
        if (hold == TargetRowHold.Gone)
            return false;
        (target.Met, target.Hold) = ((pageIndex, slotIndex), hold);
        return true;
    }

    /// <summary>Lets go of the row the read of <paramref name="target"/> met last, unless the statement has kept it.</summary>
    public void LetGoOfTargetRow(HeapTable table, TargetRead target)
    {
        var hold = target.Hold;
        if (hold == TargetRowHold.None)
            return;
        target.Hold = TargetRowHold.None;
        // The wait's own, X or U, which never counted toward escalation.
        this.ReleaseRowLockAcquisition(table, target.Met.Page, target.Met.Slot, hold == TargetRowHold.Exclusive ? LockMode.Exclusive : LockMode.Update, countedForEscalation: false);
    }

    /// <summary>Gives back what <see cref="KeepTargetRow"/> took in <paramref name="mode"/> on a row that no longer qualifies.</summary>
    public void LetGoOfKeptRow(HeapTable table, (int Page, int Slot) address, LockMode mode) =>
        this.ReleaseRowLockAcquisition(table, address.Page, address.Slot, mode, countedForEscalation: mode == LockMode.Exclusive);

    /// <summary>
    /// Takes the lock a target row that qualifies is kept in, to the
    /// transaction's end: X, or U for a statement that reads every row before
    /// it writes any. True when the row stands as <paramref name="rowBytes"/>,
    /// read once the heap was at <paramref name="readAt"/> or later. Otherwise
    /// another session wrote it first, and it is to be judged again as
    /// <paramref name="rowBytes"/>, held already, or, deleted, is
    /// <see cref="TargetRead.Lost"/>.
    /// </summary>
    public bool KeepTargetRow(HeapTable table, TargetRead target, LockMode mode, ref byte[] rowBytes, long readAt, RowLockPurpose purpose)
    {
        target.Lost = target.KeptChanged = false;
        if (!Simulation.IsLockableTable(table))
            return true;
        var (pageIndex, slotIndex) = target.Met;
        if (mode == LockMode.Exclusive)
        {
            if (target.Hold != TargetRowHold.None && this.IsKeyHeldAgainstWrite(table, pageIndex, slotIndex, purpose))
                this.LetGoOfTargetRow(table, target);
            this.AcquireRowLockTxScoped(table, pageIndex, slotIndex, LockMode.Exclusive, purpose);
            this.LetGoOfTargetRow(table, target);
        }
        else
        {
            this.HoldTargetRowInUpdate(table, target);
        }
        target.Hold = TargetRowHold.None;
        if (target.Snapshot is not null)
        {
            Storage.VersionStore.CheckSnapshotUpdateConflict(this, table, (pageIndex, slotIndex), delete: purpose == RowLockPurpose.Delete);
            return true;
        }
        if (Volatile.Read(ref table.Heap.MutationGeneration) == readAt)
            return true;
        if (table.Heap.ReadLiveRow(pageIndex, slotIndex) is not { } current)
        {
            this.LetGoOfKeptRow(table, (pageIndex, slotIndex), mode);
            target.Lost = true;
            return false;
        }
        if (current.AsSpan().SequenceEqual(rowBytes))
            return true;
        rowBytes = current;
        target.KeptChanged = true;
        return false;
    }

    // Takes the U a statement that reads every row before it writes any keeps
    // the row it met in, or keeps what its wait left it, not while another
    // session holds the row's key in the index the walk comes by: that one may
    // be about to lock the row.
    private void HoldTargetRowInUpdate(HeapTable table, TargetRead target)
    {
        var (pageIndex, slotIndex) = target.Met;
        for (var attempt = 1; ; attempt++)
        {
            LockResource? key = null;
            if (Volatile.Read(ref table.ActiveKeyRangeLocks) != 0 && target.IndexOf(table) is { } index && Volatile.Read(ref index.Holds) != 0
                && table.Heap.ReadSlotBytes(pageIndex, slotIndex) is { } image)
            {
                key = index.Find(index.ReadKey(image));
            }
            if (key is not null && attempt < Simulation.MaxTargetWalks
                && this.Connection.Simulation.LockManager.HasIncompatibleHolderOtherThan(key, LockMode.Update, this.Connection.LockOwner))
            {
                this.LetGoOfTargetRow(table, target);
                _ = this.TestKeyLock(table, key, LockMode.Update, skipIfBlocked: false);
            }
            else if (target.Hold != TargetRowHold.None)
            {
                return;
            }
            this.AcquireRowLock(table, pageIndex, slotIndex, LockMode.Update, countForEscalation: false);
            target.Hold = TargetRowHold.Update;
        }
    }

    /// <summary>
    /// <see cref="AwaitTargetRow"/> for a statement that takes its rows' X
    /// only once its walk is done, in walk order
    /// (<see cref="HoldQualifyingTargetRow"/>): the U a wait took goes as soon
    /// as the row is read, so the walk holds nothing. Holding it, the walk
    /// could keep a later row while its X waits on an earlier one another
    /// session holds, that session's X waiting on the later — a deadlock real
    /// never meets, since its walk takes U on every row in order (probed
    /// 2026-10-01 against SQL Server 2025: eight sessions each updating the
    /// same two rows forty times, single-table or joined, meet none). False
    /// when the row was deleted while the walk waited.
    /// <para>
    /// Under <c>READPAST</c> nothing is waited for: false when another session's
    /// lock refuses the row's U, which the statement otherwise keeps to its end,
    /// giving it back with <see cref="LetGoTargetRow"/> when it turns the row
    /// away — so of two sessions taking rows off one queue, neither picks the
    /// other's.
    /// </para>
    /// </summary>
    /// <param name="table">The target.</param>
    /// <param name="pageIndex">The row's page.</param>
    /// <param name="slotIndex">The row's slot.</param>
    /// <param name="rowBytes">The row as read, and as it stands after a wait.</param>
    /// <param name="mode">
    /// U, or X for a write through its own seek of the clustered key
    /// (<see cref="Selection.WhereIsClusteredKeySeek"/>).
    /// </param>
    /// <param name="throughIndex">
    /// The nonclustered index the walk's seek reaches the row through
    /// (<see cref="Selection.MutationSeekIndex"/>), whose key is held in U
    /// while the row is waited on; null for any other read.
    /// </param>
    public bool AwaitTargetRowWriters(HeapTable table, int pageIndex, int slotIndex, ref byte[] rowBytes, LockMode mode = LockMode.Update, KeyLockGroup? throughIndex = null)
    {
        var hold = this.AwaitTargetRowIn(table, pageIndex, slotIndex, ref rowBytes, mode, throughIndex);
        if (hold is TargetRowHold.Update or TargetRowHold.Exclusive && !this.WritesPastLocks(table))
            this.ReleaseRowLockAcquisition(table, pageIndex, slotIndex, mode, countedForEscalation: false);
        return hold != TargetRowHold.Gone;
    }

    /// <summary>
    /// Readies a row of a joined write's target, <paramref name="row"/> as its
    /// read found it, for the join: a row another session is writing is waited
    /// for, at the turn the read comes to it, where it would qualify as it
    /// stands or as it stood before that write, and read again as the write
    /// leaves it, as real's read under U does; false when it is gone, or when
    /// neither would, which real's plan passes by. Read without this, a row
    /// whose uncommitted value joined nothing was let go, and the statement
    /// wrote nothing though the write that hid it was then rolled back.
    /// </summary>
    public bool SettleTargetRow((int Page, int Slot) address, TargetSettling settling, ref byte[] row)
    {
        var table = settling.Table;
        var heap = table.Heap;
        var (page, slot) = address;
        // Nobody writing this row, and none written since the read began.
        if (!this.IsTargetRowContested(table, page, slot, LockMode.Shared) && Volatile.Read(ref heap.MutationGeneration) == settling.Generation)
            return true;
        if (table.IsMemoryOptimized || !Simulation.IsLockableTable(table) || this.WritesPastLocks(table))
            return true;
        for (var attempt = 1; ; attempt++)
        {
            RaceSchedule.Point();
            var sequence = heap.WriteSequence;
            var rowLock = table.RowLocks.TryGetValue(address, out var known) ? known : null;
            var grants = rowLock is null ? 0 : Volatile.Read(ref rowLock.WriterGrants);
            var current = heap.ReadLiveRow(page, slot);
            // As SettleReadCommitted judges that nobody wrote the row meanwhile.
            var untouched = !this.IsTargetRowContested(table, page, slot, LockMode.Shared)
                && (heap.WriteSequence == sequence
                    || (rowLock is null
                        ? !table.RowLocks.ContainsKey(address) && !heap.IsSlotTombstoned(page, slot)
                        : Volatile.Read(ref rowLock.WriterHolds) == 0 && Volatile.Read(ref rowLock.WriterGrants) == grants));
            if (untouched || attempt == Simulation.MaxTargetWalks)
            {
                row = current ?? row;
                return current is not null;
            }
            if (!this.IsTargetRowContested(table, page, slot, LockMode.Shared))
                continue;
            if ((current is null || !settling.Qualifies(address, current)) && !StoodQualifying())
            {
                // Unless its write has ended meanwhile.
                if (rowLock is not null && Volatile.Read(ref rowLock.WriterGrants) == grants && this.IsTargetRowContested(table, page, slot, LockMode.Shared))
                    return false;
                continue;
            }
            var waited = current ?? row;
            if (!this.AwaitTargetRowWriters(table, page, slot, ref waited, settling.Mode))
                return false;
        }

        // Whether an image the row had before another session's write qualifies.
        bool StoodQualifying()
        {
            foreach (var (owner, images) in table.SupersededKeyImages)
            {
                if (ReferenceEquals(owner, this.Connection.LockOwner) || !images.TryGetValue(address, out var superseded))
                    continue;
                foreach (var image in superseded)
                {
                    if (settling.Qualifies(address, image))
                        return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Takes U on a row a <c>READPAST</c> write's target read reaches, or
    /// answers false at once where another session's lock on it, its key or its
    /// page refuses it, or the row is gone (probed 2026-12-25 against SQL Server
    /// 2025). <paramref name="rowBytes"/> becomes the row as it stands.
    /// </summary>
    private bool TryTakeTargetRow(HeapTable table, int pageIndex, int slotIndex, ref byte[] rowBytes)
    {
        if (!this.TryTakeRow(table, pageIndex, slotIndex, LockMode.Update, this.TargetReadLocks()))
            return false;
        if (table.Heap.ReadLiveRow(pageIndex, slotIndex) is not { } current)
        {
            this.LetGoTargetRow(table, pageIndex, slotIndex);
            return false;
        }
        rowBytes = current;
        return true;
    }

    // Takes a row lock without waiting for it, noted in `held`: the statement's
    // locks or the transaction's.
    private bool TryTakeRow(HeapTable table, int pageIndex, int slotIndex, LockMode mode, List<(LockResource Resource, LockMode Mode, SessionToken Owner)> held, bool countForEscalation = false)
    {
        if (this.EscalatedModeOf(table) == LockMode.Exclusive)
            return true;
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        var owner = connection.LockOwner;
        var resource = table.GetOrCreateRowLock(pageIndex, slotIndex);
        if (manager.HasIncompatibleHolderOtherThan(resource, mode, owner)
            || (Volatile.Read(ref table.ActivePageLocks) != 0
                && manager.HasIncompatibleHolderOtherThan(table.GetOrCreatePageLock(RealPageLayout.For(table).PageOf((pageIndex, slotIndex))), LockMode.IntentUpdate, owner))
            || manager.TryAcquire(resource, mode, owner, 0, sweepAbandoned: false) is not (LockAcquireOutcome.Granted or LockAcquireOutcome.GrantedAfterWait))
        {
            return false;
        }
        held.Add((resource, mode, owner));
        // Looked at once the row is held, so that a key locked since is met.
        if (Volatile.Read(ref table.ActiveKeyRangeLocks) != 0
            && table.Heap.ReadSlotBytes(pageIndex, slotIndex) is { } image
            && !this.TestRowKeyLock(table, image, mode, skipIfBlocked: true))
        {
            this.ReleaseRowLockAcquisition(table, pageIndex, slotIndex, mode, countedForEscalation: false);
            return false;
        }
        if (Volatile.Read(ref table.ActivePageLocks) != 0)
            this.LockRowPage(table, pageIndex, slotIndex, mode, writes: false);
        if (countForEscalation && !table.IsMemoryOptimized)
            this.CountLocksForEscalation(table, 1, exclusive: mode != LockMode.Shared, rowLock: true);
        return true;
    }

    /// <summary>Gives back the U <see cref="AwaitTargetRowWriters"/> took under <c>READPAST</c> on a row the statement then turned away.</summary>
    internal void LetGoTargetRow(HeapTable table, int pageIndex, int slotIndex)
    {
        if (this.WritesPastLocks(table))
            this.ReleaseRowLockAcquisition(table, pageIndex, slotIndex, LockMode.Update, countedForEscalation: false);
    }

    /// <summary>
    /// Takes and keeps U on a row a <c>MERGE</c> into a join view reads its
    /// written table through, as real's target read does (probed 2026-10-01
    /// against SQL Server 2025: it waits <c>LCK_M_U</c> on the writer's key),
    /// so the row stays as read until the statement's write converts the U to
    /// X; the caller gives it back with <see cref="ReleaseTargetRow"/> once
    /// the statement has written. Answers the row as it stands once taken —
    /// null when another session's write deleted it.
    /// </summary>
    public byte[]? HoldTargetRowForUpdate(HeapTable table, int pageIndex, int slotIndex)
    {
        if (Simulation.IsLockableTable(table))
            this.AcquireRowLock(table, pageIndex, slotIndex, LockMode.Update, countForEscalation: false);
        return table.Heap.ReadLiveRow(pageIndex, slotIndex);
    }

    /// <summary>
    /// The key lock an INSERT's check of a nonclustered PRIMARY KEY / UNIQUE
    /// constraint or unique index with <c>IGNORE_DUP_KEY</c> takes: real reads
    /// that index for the key under a SERIALIZABLE U — U on the key when a row
    /// carries it, <c>RangeS-U</c> on the next key past it when none does —
    /// and keeps it to the transaction's end, the insert then splitting the
    /// range so its own key takes <c>RangeX-X</c> (probed 2026-10-01 against
    /// SQL Server 2025; a clustered key with the option takes none). So a
    /// second writer of the key waits in U, and one writing another key into
    /// the same gap waits in <c>RangeS-U</c>, until the first settles.
    /// </summary>
    public void LockIgnoreDupKeyProbe(HeapTable table, object keyOwner, SqlValueKey probe)
    {
        if (this.IsSkipping
            || !Simulation.IsLockableTable(table)
            || this.EscalatedModeOf(table) == LockMode.Exclusive
            || KeyLockGroup.For(table, keyOwner) is not { } group)
        {
            return;
        }
        var heap = table.Heap;
        var cache = HeapSeekCache.For(heap);
        var (resource, mode) = cache.AnyRowMatches(heap, table.StoredColumns, group.Ordinals, group.Commons, probe)
            ? (group.GetOrCreate(probe), LockMode.Update)
            : (group.GetOrCreate(cache.NextKeyAbove(heap, table.StoredColumns, heap, group.Ordinals, group.Commons, probe)), LockMode.RangeSharedUpdate);
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        var owner = connection.LockOwner;
        if (manager.IsHeldBy(resource, mode, owner))
            return;
        this.AcquireOnTable(table, resource, mode, owner);
        if (connection.CurrentTransaction is { } tx)
            tx.HeldLocks.Add((resource, mode, owner));
        else
            this.StatementSchemaLocks.Add((resource, mode, owner));
    }

    /// <summary>
    /// The rows of <paramref name="table"/> other sessions have rewritten or
    /// deleted and still hold X on, each with an image it carried before
    /// those writes (<see cref="SupersededRow"/>) and the lock; null when
    /// there are none, which costs one lock-free read.
    /// </summary>
    public List<((int Page, int Slot) Address, byte[] PriorImage, LockResource Lock)>? SupersededTargetRows(HeapTable table)
    {
        if (!table.HoldsSupersededRows || !Simulation.IsLockableTable(table) || table.IsMemoryOptimized)
            return null;
        var session = this.Connection.LockOwner;
        List<((int Page, int Slot) Address, byte[] PriorImage, LockResource Lock)>? rows = null;
        foreach (var (owner, images) in table.SupersededKeyImages)
        {
            if (ReferenceEquals(owner, session))
                continue;
            foreach (var (address, superseded) in images)
            {
                foreach (var image in superseded)
                    (rows ??= []).Add((address, image, superseded.Lock));
            }
        }
        return rows;
    }

    /// <summary>
    /// Waits in <paramref name="mode"/> — U, or X for a write through its own
    /// seek — for the session holding <paramref name="resource"/>, the X on a
    /// row it rewrote or deleted, as real's target read meets that row; true
    /// when there was someone to wait for.
    /// </summary>
    /// <param name="table">The target.</param>
    /// <param name="resource">The row lock the other session holds.</param>
    /// <param name="mode">The walk's wait, U or X.</param>
    /// <param name="throughIndex">
    /// The nonclustered index the walk's seek reaches the row through, or null.
    /// Real meets a write that took the row out of that index, or moved its
    /// key there, on the index key's own lock, which is where the wait is
    /// reported; past any other write it holds U on the key while it waits on
    /// the row.
    /// </param>
    /// <param name="priorImage">The row as it stood before the other session's write.</param>
    public bool AwaitSupersededTargetRow(HeapTable table, LockResource resource, LockMode mode = LockMode.Update, KeyLockGroup? throughIndex = null, byte[]? priorImage = null)
    {
        if (throughIndex is null || priorImage is null
            || !this.Connection.Simulation.LockManager.HasIncompatibleHolderOtherThan(resource, mode, this.Connection.LockOwner))
        {
            return this.AwaitRowWriters(table, resource, mode);
        }
        var key = throughIndex.ReadKey(priorImage);
        if (resource.RowAddress is not { } address
            || table.Heap.ReadLiveRow(address.PageIndex, address.SlotIndex) is not { } live
            || throughIndex.RowChanges(priorImage, live))
        {
            return this.AwaitRowWriters(table, resource, mode, (throughIndex.Describe(key), throughIndex.IndexId));
        }
        var indexKey = this.HoldKeyWhileWaiting(table, address, throughIndex, key);
        try
        {
            return this.AwaitRowWriters(table, resource, mode);
        }
        finally
        {
            if (indexKey is not null)
                this.Connection.Simulation.LockManager.Release(indexKey, LockMode.Update, this.Connection.LockOwner);
        }
    }

    /// <summary>Gives back what <paramref name="hold"/> took on a row the statement then turned away.</summary>
    public void ReleaseTargetRow(HeapTable table, int pageIndex, int slotIndex, TargetRowHold hold)
    {
        if ((hold & TargetRowHold.Exclusive) != 0)
            this.ReleaseRowLockAcquisition(table, pageIndex, slotIndex, LockMode.Exclusive);
        if ((hold & TargetRowHold.Update) != 0)
            this.ReleaseRowLockAcquisition(table, pageIndex, slotIndex, LockMode.Update, countedForEscalation: false);
    }

    /// <summary>
    /// Takes the X a target row the statement judged qualifying is written
    /// under, as real converts its U to X writing the row (probed 2026-10-01
    /// against SQL Server 2025: an UPDATE scanning past another session's row
    /// already holds X on the rows before it), so no other writer changes the
    /// row between the judgement and the write — two sessions updating one
    /// row from its own value each see the other's write — and the write
    /// itself takes nothing more. <paramref name="purpose"/> is the write's,
    /// for the key-range tests. False when the row changed since
    /// <paramref name="rowBytes"/> was read, the X having waited out the
    /// session that changed it: <paramref name="rowBytes"/> is then the row as
    /// it stands, to judge again, and <paramref name="hold"/> is
    /// <see cref="TargetRowHold.Gone"/> when that write deleted it. A heap
    /// whose <see cref="Heap.MutationGeneration"/> still reads
    /// <paramref name="walkGeneration"/>, noted before the walk read any row,
    /// has had no row written since — a rollback only restores an image some
    /// write moved the generation past — so the row isn't read again.
    /// </summary>
    public bool HoldQualifyingTargetRow(
        HeapTable table, int pageIndex, int slotIndex, ref TargetRowHold hold, ref byte[] rowBytes, long walkGeneration, RowLockPurpose purpose = RowLockPurpose.UpdatePreImage)
    {
        if ((hold & TargetRowHold.Exclusive) != 0 || !Simulation.IsLockableTable(table))
            return true;
        if (hold != TargetRowHold.None && !this.WritesPastLocks(table) && this.IsKeyHeldAgainstWrite(table, pageIndex, slotIndex, purpose))
        {
            this.ReleaseTargetRow(table, pageIndex, slotIndex, hold);
            hold = TargetRowHold.None;
        }
        this.AcquireRowLockTxScoped(table, pageIndex, slotIndex, LockMode.Exclusive, purpose);
        hold |= TargetRowHold.Exclusive;
        if (Volatile.Read(ref table.Heap.MutationGeneration) == walkGeneration)
            return true;
        var current = table.Heap.ReadLiveRow(pageIndex, slotIndex);
        if (current is not null && current.AsSpan().SequenceEqual(rowBytes))
            return true;
        if (current is null)
        {
            this.ReleaseTargetRow(table, pageIndex, slotIndex, hold);
            this.NoteVanishedTargetRow(table, rowBytes);
            hold = TargetRowHold.Gone;
            return false;
        }
        rowBytes = current;
        return false;
    }

    /// <summary>
    /// Gives back the most recent acquisition of <paramref name="mode"/> on the
    /// row at <paramref name="pageIndex"/> / <paramref name="slotIndex"/> — the
    /// lock a tx-scoped read took on a row that turned out not to qualify,
    /// which real releases rather than keeping to the transaction's end. A
    /// row the read took no lock on (the table escalated) gives back nothing.
    /// <paramref name="countedForEscalation"/> false for an acquisition that
    /// didn't count toward escalation, as a target read's U doesn't.
    /// </summary>
    public void ReleaseRowLockAcquisition(HeapTable table, int pageIndex, int slotIndex, LockMode mode, bool countedForEscalation = true) =>
        _ = this.TryReleaseRowLockAcquisition(table, pageIndex, slotIndex, mode, countedForEscalation);

    // Where in `held` the session's latest lock of the row at `address` in `mode`
    // is, or -1. A deleted row's lock is no longer found by its address
    // (HeapTable.RetireRowLock), and one waited for is held all the same.
    private static int LastHoldOf(List<(LockResource Resource, LockMode Mode, SessionToken Owner)> held, HeapTable table, (int Page, int Slot) address, LockMode mode, SessionToken owner)
    {
        for (var i = held.Count - 1; i >= 0; i--)
        {
            if (held[i].Mode == mode && held[i].Resource.RowAddress == address && ReferenceEquals(held[i].Resource.OwningTable, table) && ReferenceEquals(held[i].Owner, owner))
                return i;
        }
        return -1;
    }

    // ReleaseRowLockAcquisition, reporting whether there was one to give back.
    private bool TryReleaseRowLockAcquisition(HeapTable table, int pageIndex, int slotIndex, LockMode mode, bool countedForEscalation = true)
    {
        var connection = this.Connection;
        var held = connection.CurrentTransaction?.HeldLocks ?? this.StatementSchemaLocks;
        // The U a write reads its target in may be the statement's, whatever the
        // transaction.
        var index = -1;
        if (mode == LockMode.Update && (this.WritesPastLocks(table) || ReferenceEquals(this.writtenBody?.BaseTable, table) || ReferenceEquals(this.CurrentStatement.KeyEndRead, table)) && (index = LastHoldOf(this.TargetReadLocks(), table, (pageIndex, slotIndex), mode, connection.LockOwner)) >= 0)
            held = this.TargetReadLocks();
        if (index < 0 && (index = LastHoldOf(held, table, (pageIndex, slotIndex), mode, connection.LockOwner)) < 0)
            return false;
        var resource = held[index].Resource;
        held.RemoveAt(index);
        connection.Simulation.LockManager.Release(resource, mode, connection.LockOwner);
        if (countedForEscalation && this.CurrentStatement.LockTallies is { } tallies && tallies.TryGetValue(table, out var tally) && !tally.RowsKeyLocked)
            tally.Count--;
        return true;
    }

    /// <summary>
    /// <see cref="ReleaseRowLockAcquisition"/> for a row-locking read whose
    /// predicate rejected the row: the row's lock goes, and the intent real's
    /// read took on the row's page before it stays, as long as the row's lock
    /// would have (see <see cref="Storage.PageVisit"/>). One scan's rejected
    /// rows share one <paramref name="run"/>, which it passes back each time,
    /// so a page visit costs a lock-manager acquisition once per scan, not per
    /// row.
    /// </summary>
    public void ReleaseRejectedRow(HeapTable table, int pageIndex, int slotIndex, LockMode mode, ref LockResource? run)
    {
        if (!this.TryReleaseRowLockAcquisition(table, pageIndex, slotIndex, mode))
            return;
        if (run?.Visit is { } extended)
        {
            extended.Extend((pageIndex, slotIndex));
            return;
        }
        run = new LockResource { Visit = Storage.PageVisit.RowRun(table, (pageIndex, slotIndex)) };
        _ = table.RowVisits.TryAdd(run, 0);
        this.HoldPageVisit(run, mode);
    }

    /// <summary>
    /// Holds the page an ascending seek of <paramref name="group"/>'s keys in a
    /// row-locking read lands on for its lower bound <paramref name="lower"/> —
    /// the page of the last entry at or below it, as real's navigation finds
    /// it, which the rows the read keeps needn't be on — as long as the read's
    /// <paramref name="mode"/> row locks are kept (see <see cref="Storage.PageVisit"/>).
    /// </summary>
    public void NoteSeekLanding(HeapTable table, KeyLockGroup group, SqlValueKey lower, bool lowerInclusive, LockMode mode)
    {
        if (this.EscalatedModeOf(table) is null)
            this.HoldPageVisit(group.GetOrCreateVisit(lower, lowerInclusive && lower.ComponentCount < group.Ordinals.Length ? Storage.PageVisitBound.Below : Storage.PageVisitBound.AtOrBelow), mode);
    }

    /// <summary>
    /// Holds the page of the entry past an ascending seek's upper bound
    /// <paramref name="upper"/>, which the seek reads to find its end once it
    /// has read its rows, as <see cref="NoteSeekLanding"/> holds its first.
    /// </summary>
    public void NoteSeekEnd(HeapTable table, KeyLockGroup group, SqlValueKey upper, bool upperInclusive, LockMode mode)
    {
        if (this.EscalatedModeOf(table) is null)
            this.HoldPageVisit(group.GetOrCreateVisit(upper, upperInclusive ? Storage.PageVisitBound.Above : Storage.PageVisitBound.AtOrAbove), mode);
    }

    /// <summary>
    /// <see cref="NoteSeekLanding"/> and <see cref="NoteSeekEnd"/> for a
    /// <c>PAGLOCK</c> read holding its pages, which locks the page itself (probed
    /// 2026-10-16 against SQL Server 2025: a <c>REPEATABLE READ</c>
    /// <c>PAGLOCK</c> read of <c>id BETWEEN 1 AND 4</c> held <c>PAGE S</c> on the
    /// page of key 5 as well as on the one of keys 1 to 4): the page of the row
    /// whose key <paramref name="bound"/> names beside the seek's bound.
    /// </summary>
    internal void LockSeekPage(HeapTable table, in DataLockPlan plan, KeyLockGroup group, SqlValueKey bound, bool inclusive, bool upper)
    {
        if (plan.Pages is not { Held: true } pages || this.EscalatedModeOf(table) is not null)
            return;
        var heap = table.Heap;
        var schema = table.StoredColumns;
        var cache = HeapSeekCache.For(heap);
        SqlValueKey? key;
        if (!upper)
            key = cache.PreviousKeyBelow(heap, schema, heap, group.Ordinals, group.Commons, bound, inclusive);
        else if (!inclusive && cache.AnyRowMatches(heap, schema, group.Ordinals, group.Commons, bound))
            key = bound;
        else
            key = cache.NextKeyAbove(heap, schema, heap, group.Ordinals, group.Commons, bound);
        if (key is not { } found)
            return;
        foreach (var (pageIndex, slotIndex, _) in cache.MatchingRows(heap, schema, group.Ordinals, group.Commons, found))
        {
            this.TouchPage(table, pageIndex, slotIndex, pages);
            return;
        }
    }

    // Holds a page visit in the intent a row lock in `mode` takes on its page,
    // as long as that row lock would be held.
    private void HoldPageVisit(LockResource visit, LockMode mode)
    {
        if (Storage.LockDmvs.IntentOf(mode) is not { } intent)
            return;
        var connection = this.Connection;
        var owner = connection.LockOwner;
        var manager = connection.Simulation.LockManager;
        if (manager.IsHeldBy(visit, intent, owner))
            return;
        manager.Acquire(visit, intent, owner, 0);
        (connection.CurrentTransaction?.HeldLocks ?? this.StatementSchemaLocks).Add((visit, intent, owner));
    }

    /// <summary>
    /// Records the image of the row at <paramref name="pageIndex"/> /
    /// <paramref name="slotIndex"/> — which this session has just taken X on
    /// and is about to delete or rewrite — in
    /// <see cref="HeapTable.SupersededKeyImages"/>, so another session's
    /// uniqueness check can wait on the key the write takes away, and its
    /// scan on the row a delete hides, until this session's transaction
    /// settles. An escalated table's X covers every row already.
    /// </summary>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    public void NoteSupersededRow(HeapTable table, int pageIndex, int slotIndex)
    {
        var connection = this.Connection;
        if (this.EscalatedModeOf(table) == LockMode.Exclusive)
            return;
        // Every caller has just taken the row X through AcquireRowLockTxScoped,
        // whose only way out without it is the escalation checked above; the
        // entry retires with that hold's release.
        if (!table.RowLocks.TryGetValue((pageIndex, slotIndex), out var resource)
            || table.Heap.ReadSlotBytes(pageIndex, slotIndex) is not { } image)
        {
            return;
        }
        if (Volatile.Read(ref table.ActiveKeyRangeLocks) != 0)
        {
            foreach (var (_, group) in table.KeyLockGroups)
            {
                if (Volatile.Read(ref group.Holds) != 0)
                    group.NoteLeaving(group.ReadKey(image), connection.Simulation.LockManager, connection.LockOwner);
            }
        }
        var images = table.SupersededImagesOf(connection.LockOwner);
        var savepoints = connection.CurrentTransaction?.SavepointsSet ?? 0;
        if (!images.TryAdd((pageIndex, slotIndex), new SupersededRow(image, table.Heap.UniquifierOf((pageIndex, slotIndex)), resource, savepoints)))
        {
            // The transaction wrote the row before: a rollback brings back the
            // image from before that write, so this one joins it.
            this.rewritesOwnRows = true;
            var noted = images[(pageIndex, slotIndex)];
            images[(pageIndex, slotIndex)] = ReferenceEquals(noted.Lock, resource) ? noted.Then(table, image, savepoints) : new SupersededRow(image, table.Heap.UniquifierOf((pageIndex, slotIndex)), resource, savepoints);
        }
        table.SupersededKeys.Note(table, connection.LockOwner, (pageIndex, slotIndex), image);
        RaceSchedule.Point();
        _ = Interlocked.Increment(ref table.RowsSuperseded);
        RaceSchedule.Point();
        if (ReferenceEquals(this.CurrentStatement.CountsRowsSupersededOf, table))
            this.CurrentStatement.RowsSuperseded++;
    }

    /// <summary>
    /// Waits out every other session's uncommitted delete on
    /// <paramref name="table"/> before a locking scan reads it. The scan's
    /// heap walk never reaches a tombstoned slot, where real's scan meets the
    /// deleted row's X-locked key and waits on it (probed 2026-09-26 against
    /// SQL Server 2025) — a read that skipped it would report the delete
    /// before it committed. Waiting up front rather than at the row's turn
    /// only moves the wait earlier within the same statement.
    /// </summary>
    public void AwaitUncommittedDeletes(HeapTable table)
    {
        if (!table.HoldsSupersededRows)
            return;
        var connection = this.Connection;
        List<LockResource>? holders = null;
        foreach (var (owner, images) in table.SupersededKeyImages)
        {
            if (ReferenceEquals(owner, connection.LockOwner))
                continue;
            foreach (var (address, superseded) in images)
            {
                if (table.Heap.IsSlotTombstoned(address.PageIndex, address.SlotIndex))
                    (holders ??= []).Add(superseded.Lock);
            }
        }

        if (holders is not null)
        {
            foreach (var resource in holders)
                _ = this.AwaitRowWriters(table, resource);
        }
    }

    /// <summary>
    /// The page a heap walk that waits on other sessions' writes starts from:
    /// <see cref="Heap.FirstLivePage"/>, or an earlier one whose rows a write
    /// in flight has deleted. Read ahead of <see cref="AwaitUncommittedDeletes"/>.
    /// </summary>
    public static int FirstPageToRead(HeapTable table)
    {
        for (var reads = 1; ; reads++)
        {
            var putBack = Volatile.Read(ref table.KeysPutBack);
            var first = Volatile.Read(ref table.Heap.FirstLivePage);
            if (first == 0)
                return 0;
            if (table.HoldsSupersededRows)
            {
                foreach (var (_, images) in table.SupersededKeyImages)
                {
                    foreach (var (address, _) in images)
                        first = Math.Min(first, address.PageIndex);
                }
            }
            if (Volatile.Read(ref table.KeysPutBack) == putBack || reads == Simulation.MaxTargetWalks)
                return first;
        }
    }

    /// <summary>Whether another session may have a write of <paramref name="table"/>'s rows in flight.</summary>
    public static bool HasWriters(HeapTable table) =>
        Volatile.Read(ref table.ActiveDataWriters) != 0 || table.HoldsSupersededRows;

    /// <summary>
    /// Whether another session's transaction has written the row at the
    /// address, or is about to: it holds the row's X, and the table has changed
    /// since it began, as <see cref="TouchRowForRead"/> judges a row to wait for.
    /// </summary>
    public bool IsBeingWritten(HeapTable table, int pageIndex, int slotIndex)
    {
        RaceSchedule.Point(table.Heap);
        if (Volatile.Read(ref table.ActiveDataWriters) == 0 || !table.RowLocks.TryGetValue((pageIndex, slotIndex), out var resource))
            return false;
        var manager = this.Connection.Simulation.LockManager;
        var owner = this.Connection.LockOwner;
        return manager.HasIncompatibleHolderOtherThan(resource, LockMode.Shared, owner)
            && manager.HasIncompatibleHolderOtherThan(resource, LockMode.Shared, owner, holder => ChangedWhileOpen(table, holder));
    }

    /// <summary>
    /// The states the row at <paramref name="address"/> was in before each
    /// write another session's transaction has made of it
    /// (<see cref="HeapTable.SupersededKeyImages"/>): what it may be again.
    /// </summary>
    public byte[][] ImagesInFlight(HeapTable table, (int Page, int Slot) address)
    {
        RaceSchedule.Point(table.Heap);
        if (!table.HoldsSupersededRows)
            return [];
        List<byte[]>? found = null;
        foreach (var (owner, images) in table.SupersededKeyImages)
        {
            if (ReferenceEquals(owner, this.Connection.LockOwner) || !images.TryGetValue(address, out var superseded))
                continue;
            foreach (var image in superseded)
                (found ??= []).Add(image);
        }
        return found is null ? [] : [.. found];
    }

    /// <summary>
    /// The uniquifier a cursor lists the row at <paramref name="address"/> by:
    /// for one another session's transaction is writing, that from before its
    /// writes, whose place the cursor comes to first and waits for the
    /// transaction at. By the one a write has given it, uncommitted, the cursor
    /// passed that place, and missed the row once the write was rolled back.
    /// </summary>
    public long UniquifierToListBy(HeapTable table, (int Page, int Slot) address, bool inFlight)
    {
        if (inFlight)
        {
            foreach (var (owner, images) in table.SupersededKeyImages)
            {
                if (!ReferenceEquals(owner, this.Connection.LockOwner) && images.TryGetValue(address, out var superseded))
                    return superseded.Uniquifier;
            }
        }
        return table.Heap.UniquifierOf(address);
    }

    /// <summary>
    /// Whether the row a read found deleted at <paramref name="address"/> may
    /// be there yet: another session's delete of it is in flight, or has been
    /// rolled back since the read looked.
    /// </summary>
    /// <remarks>
    /// The two are looked at while nothing writes the heap: a delete rolled
    /// back after the first look and made again by another session ahead of the
    /// second read as one that had committed.
    /// </remarks>
    public bool MayComeBack(HeapTable table, (int PageIndex, int SlotIndex) address)
    {
        var heap = table.Heap;
        RaceSchedule.Point(heap);
        while (true)
        {
            var sequence = heap.WriteSequence;
            if (table.HoldsSupersededRows)
            {
                foreach (var (owner, images) in table.SupersededKeyImages)
                {
                    if (!ReferenceEquals(owner, this.Connection.LockOwner) && images.ContainsKey(address))
                        return true;
                }
            }
            if (!heap.IsSlotTombstoned(address.PageIndex, address.SlotIndex))
                return true;
            if (heap.WriteSequence == sequence)
                return false;
        }
    }

    /// <summary>
    /// The key that names a row whatever its address — the clustered key, else
    /// a stored PRIMARY KEY or UNIQUE constraint — which a read that finds its
    /// row deleted reads again by, as real's read meets the key under its
    /// writer's lock rather than the address; null when the table has none.
    /// </summary>
    internal static (int[] Ordinals, SqlType[] Commons)? RowIdentityKey(HeapTable table)
    {
        var ordinals = ClusteredScan.KeyOrdinals(table);
        if (ordinals is null)
        {
            foreach (var key in table.KeyConstraints)
            {
                if (!key.IsDisabled && key.KeysAreStored)
                {
                    ordinals = key.StorageOrdinals;
                    break;
                }
            }
        }
        if (ordinals is null)
            return null;
        var schema = table.StoredColumns;
        var commons = new SqlType[ordinals.Length];
        for (var i = 0; i < ordinals.Length; i++)
            commons[i] = schema[ordinals[i]].Type;
        return (ordinals, commons);
    }

    /// <summary>
    /// The order a locking scan reads <paramref name="table"/> in
    /// (<see cref="ClusteredScan.Order"/>), with <paramref name="keys"/>
    /// receiving each address's key, or null where the order comes without
    /// them; both lists may be shared with other scans, so a caller copies
    /// what it changes. With <paramref name="follow"/>, keys
    /// another session's delete or key change has taken out of the order but
    /// not yet settled stand in it as their rows, as real's index keeps such a
    /// key as a ghost under its writer's X until the write commits
    /// (<paramref name="placed"/> when there may be some):
    /// the scan meets them in key order and waits. The order and the deletes
    /// are two reads, and a delete that settled between them with its key put
    /// back elsewhere left the key in neither, so a key put back meanwhile
    /// (<see cref="HeapTable.KeysPutBack"/>) reads both again.
    /// </summary>
    public List<(int Page, int Slot)>? LockingScanOrder(HeapTable table, out List<SqlValueKey>? keys, out bool placed, bool follow)
    {
        placed = false;
        for (var reads = 1; ; reads++)
        {
            var putBack = Volatile.Read(ref table.KeysPutBack);
            var order = ClusteredScan.Order(table, out keys, follow);
            if (order is null || !follow || keys is null || keys.Count != order.Count)
                return order;
            // The order and its keys are the seek cache's own lists, shared
            // with every scan of this generation: placing into them would
            // change what they enumerate.
            if (table.HoldsSupersededRows)
            {
                order = [.. order];
                keys = [.. keys];
                placed = true;
            }
            this.PlaceInFlightDeletes(table, order, keys);
            if (Volatile.Read(ref table.KeysPutBack) == putBack || reads == Simulation.MaxTargetWalks)
                return order;
        }
    }

    /// <summary>
    /// Places in <paramref name="order"/>, a key-order scan's addresses with
    /// their <paramref name="keys"/> at the same indexes, each row another
    /// session has deleted or moved to another key and not yet settled, at
    /// each key it took the row off — the
    /// ghost real's index keeps for it — so the scan meets it and waits
    /// (<see cref="RowsOfDeletedKey"/>) rather than passing a key that comes
    /// back elsewhere, or behind it.
    /// </summary>
    public void PlaceInFlightDeletes(HeapTable table, List<(int Page, int Slot)> order, List<SqlValueKey> keys)
    {
        if (!table.HoldsSupersededRows || ClusteredScan.KeyOrdinals(table) is not { } ordinals)
            return;
        var schema = table.StoredColumns;
        var commons = new SqlType[ordinals.Length];
        for (var i = 0; i < ordinals.Length; i++)
            commons[i] = schema[ordinals[i]].Type;
        var session = this.Connection.LockOwner;
        foreach (var (owner, images) in table.SupersededKeyImages)
        {
            if (ReferenceEquals(owner, session))
                continue;
            foreach (var (address, superseded) in images)
            {
                foreach (var image in superseded)
                    Place(address, image);
            }
        }

        void Place((int PageIndex, int SlotIndex) address, byte[] image)
        {
            if (HeapSeekCache.TryComputeKey(image, ordinals, commons, schema, table.Heap, out var key))
                PlaceKey(order, keys, address, key);
        }
    }

    /// <summary>
    /// Adds the row at <paramref name="address"/> to a scan's <paramref name="order"/>
    /// under <paramref name="key"/>, past the rows of an equal one, unless the
    /// order lists it there already — as it does a row another session
    /// rewrote under one key, or whose delete rolled back before the order was
    /// read.
    /// </summary>
    private static void PlaceKey(List<(int Page, int Slot)> order, List<SqlValueKey> keys, (int Page, int Slot) address, SqlValueKey key)
    {
        var (at, end) = (0, keys.Count);
        while (at < end)
        {
            var middle = at + ((end - at) / 2);
            if (HeapSeekCache.CompareKeys(keys[middle], key) <= 0)
                at = middle + 1;
            else
                end = middle;
        }
        for (var equal = at - 1; equal >= 0 && HeapSeekCache.CompareKeys(keys[equal], key) == 0; equal--)
        {
            if (order[equal] == address)
                return;
        }
        order.Insert(at, address);
        keys.Insert(at, key);
    }

    /// <summary>
    /// For a read reaching an address it was about to read that has since been
    /// deleted, or whose row a wait on it saw deleted: waits out the delete
    /// when another session still has it in flight, as real's read waits on
    /// the deleted key's X, and returns the addresses of the rows carrying the
    /// row's key (<see cref="RowIdentityKey"/>) now — the row a DELETE and
    /// INSERT of the key in one transaction left, or none. The key is
    /// <paramref name="knownKey"/> when the caller's order carried it, else
    /// the in-flight delete's pre-image's or <paramref name="priorImage"/>'s.
    /// Where none carries it, it is the row itself, when its delete rolled
    /// back. Null when nothing names a key and that is gone too, or the read doesn't wait (<c>NOLOCK</c>,
    /// <c>READPAST</c>). <paramref name="resolvedKey"/> is the key, which names
    /// the rows returned should they be deleted in turn before they are read.
    /// </summary>
    public List<(int Page, int Slot)>? RowsOfDeletedKey(
        HeapTable table, int pageIndex, int slotIndex, in DataLockPlan plan, SqlValueKey? knownKey, byte[]? priorImage, out SqlValueKey? resolvedKey)
    {
        resolvedKey = null;
        if (plan.NoLockReader || plan.SkipBlockedRows)
            return null;
        var schema = table.StoredColumns;
        var (ordinals, commons) = RowIdentityKey(table) ?? ([], []);
        SqlValueKey? KeyOf(byte[] image) => ordinals.Length != 0 && HeapSeekCache.TryComputeKey(image, ordinals, commons, schema, table.Heap, out var read) ? read : null;
        SqlValueKey? committed = null;
        // Its delete may settle and another take the row again before it is
        // looked at, so the row is looked for until it is there or its delete
        // has committed.
        for (var reads = 1; ; reads++)
        {
            if (table.HoldsSupersededRows)
            {
                var session = this.Connection.LockOwner;
                foreach (var (owner, images) in table.SupersededKeyImages)
                {
                    if (ReferenceEquals(owner, session) || !images.TryGetValue((pageIndex, slotIndex), out var superseded))
                        continue;
                    _ = this.AwaitRowRewriter(table, (pageIndex, slotIndex), plan);
                    committed = KeyOf(superseded.Image);
                    break;
                }
            }
            // The image the read had may have been another session's own to take
            // back, key and all, so it names the row only for want of better.
            resolvedKey = knownKey ?? committed ?? (priorImage is null ? null : KeyOf(priorImage));
            // The key may be gone again by now, deleted by a session that met it
            // after this one's wait began: that delete is waited out too.
            if (resolvedKey is { } key && this.RowsCarryingKey(table, ordinals, commons, key) is { Count: > 0 } carrying)
                return carrying;
            if (table.Heap.ReadLiveRow(pageIndex, slotIndex) is not null)
                return [(pageIndex, slotIndex)];
            if (reads == Simulation.MaxTargetWalks || !this.MayComeBack(table, (pageIndex, slotIndex)))
                return resolvedKey is null ? null : [];
        }
    }

    /// <summary>
    /// Counts in <see cref="HeapTable.KeysPutBack"/> an insert of
    /// <paramref name="image"/> carrying the key (<see cref="RowIdentityKey"/>)
    /// of a row this session deleted and still holds — a DELETE and INSERT of
    /// one key in a transaction. Costs one lock-free read while the session
    /// has no delete in flight on the table.
    /// </summary>
    public void NoteKeyPutBack(HeapTable table, ReadOnlySpan<byte> image)
    {
        if (!table.HoldsSupersededRows
            || !table.SupersededKeyImages.ContainsKey(this.Connection.LockOwner)
            || RowIdentityKey(table) is not var (ordinals, commons))
        {
            return;
        }
        var schema = table.StoredColumns;
        if (!HeapSeekCache.TryComputeKey(image, ordinals, commons, schema, table.Heap, out var key))
            return;
        foreach (var (address, superseded) in table.SupersededRows(this.Connection.LockOwner, new(ordinals, commons, key), own: true))
        {
            if (!table.Heap.IsSlotTombstoned(address.Page, address.Slot))
                continue;
            foreach (var prior in superseded)
            {
                if (HeapSeekCache.TryComputeKey(prior, ordinals, commons, schema, table.Heap, out var deleted) && deleted.Equals(key))
                {
                    _ = Interlocked.Increment(ref table.KeysPutBack);
                    _ = Interlocked.Increment(ref table.KeysReinserted);
                    return;
                }
            }
        }
    }

    // Whether the batch has written a row its transaction had written before.
    private bool rewritesOwnRows;

    /// <summary>
    /// Counts in <see cref="HeapTable.KeysPutBack"/> a rewrite of the row at
    /// <paramref name="address"/> as <paramref name="image"/> that gives it a
    /// key back which an earlier write of the transaction took from it: a read
    /// that looked for the key in between finds neither it nor, once the
    /// transaction has committed, anyone to wait for.
    /// </summary>
    public void NoteRowPutBack(HeapTable table, (int Page, int Slot) address, byte[] image)
    {
        if (this.rewritesOwnRows
            && table.SupersededKeyImages.TryGetValue(this.Connection.LockOwner, out var images)
            && images.TryGetValue(address, out var superseded)
            && table.PutsKeyBack(superseded, image))
        {
            _ = Interlocked.Increment(ref table.KeysPutBack);
        }
    }

    // Whether any image of a superseded row carried key.
    private static bool CarriedKey(HeapTable table, in SupersededRow superseded, int[] ordinals, SqlType[] commons, SqlValueKey key)
    {
        foreach (var image in superseded)
        {
            if (HeapSeekCache.TryComputeKey(image, ordinals, commons, table.StoredColumns, table.Heap, out var imageKey) && imageKey.Equals(key))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Waits out, in S, every other session's uncommitted delete or rewrite of
    /// a row whose <paramref name="ordinals"/> tuple was <paramref name="key"/>;
    /// true when there was one.
    /// </summary>
    private bool AwaitKeyDeleters(HeapTable table, int[] ordinals, SqlType[] commons, SqlValueKey key)
    {
        if (!table.HoldsSupersededRows)
            return false;
        List<LockResource>? holders = null;
        foreach (var (_, superseded) in table.SupersededRows(this.Connection.LockOwner, new(ordinals, commons, key)))
        {
            if (CarriedKey(table, superseded, ordinals, commons, key))
                (holders ??= []).Add(superseded.Lock);
        }
        var waited = false;
        foreach (var resource in holders ?? [])
            waited |= this.AwaitRowWriters(table, resource);
        return waited;
    }

    /// <summary>
    /// The IS a check that reads another table than the statement writes, a
    /// foreign key's or an edge constraint's, takes on it to the statement's
    /// end, or the IX one takes that <paramref name="writes"/> the rows it
    /// finds: a session writing the table under a lock on all of it notes no
    /// row it takes away, and is waited for here (probed 2026-12-26 against SQL
    /// Server 2025).
    /// </summary>
    public void AcquireCheckedTableIntent(HeapTable table, bool writes = false)
    {
        if (this.IsSkipping || !Simulation.IsLockableTable(table))
            return;
        var manager = this.Connection.Simulation.LockManager;
        // Once a statement: the same lock may be held in Sch-S alone, by a read
        // of the table that takes no other, and that waits for no writer.
        var mode = writes ? LockMode.IntentExclusive : LockMode.IntentShared;
        if (!manager.IsHeldBy(table.TableDataLock, mode, this.Connection.LockOwner))
            this.AcquireStatementLock(table.TableDataLock, mode);
    }

    /// <summary>
    /// Waits out every other session's uncommitted delete or rewrite of a row
    /// whose <paramref name="storageOrdinals"/> tuple was
    /// <paramref name="probe"/> (see <see cref="HeapTable.SupersededKeyImages"/>),
    /// the way real's insert of a key waits on that key's lock — in
    /// <paramref name="mode"/>, X for a uniqueness check and S for a foreign
    /// key's. Cheap when no other session has one pending on the table.
    /// <paramref name="reportedKey"/>, when the tuple is a unique key, is
    /// where the lock DMVs report the wait (<see cref="SessionToken.WaitingOnKey"/>).
    /// True when it met one, so a caller that has read the key reads it again.
    /// </summary>
    public bool AwaitSupersededKeyHolders(HeapTable table, int[] storageOrdinals, SqlType[] commons, SqlValueKey probe, LockMode mode, bool reportedKey = false) =>
        table.HoldsSupersededRows
        && this.AwaitSupersededRows(
            table,
            image => HeapSeekCache.TryComputeKey(image, storageOrdinals, commons, table.StoredColumns, table.Heap, out var key) && key.Equals(probe),
            mode,
            () => reportedKey ? DescribeUniqueKey(table, storageOrdinals, probe) : null,
            new(storageOrdinals, commons, probe));

    /// <summary>
    /// <see cref="AwaitSupersededKeyHolders"/> for a key no seek reaches, one
    /// holding a NULL or a computed column that isn't stored, which
    /// <paramref name="carried"/> says of an image whether it had. A caller
    /// tests <see cref="HeapTable.SupersededKeyImages"/> for emptiness first.
    /// <paramref name="sought"/> has every key that can say so, where they are known.
    /// </summary>
    public bool AwaitSupersededRows(HeapTable table, Func<byte[], bool> carried, LockMode mode, Func<(string Description, int IndexId)?>? reportedKey = null, SoughtKeys? sought = null)
    {
        List<LockResource>? holders = null;
        foreach (var (_, superseded) in table.SupersededRows(this.Connection.LockOwner, sought))
        {
            foreach (var image in superseded)
            {
                if (!carried(image))
                    continue;
                (holders ??= []).Add(superseded.Lock);
                break;
            }
        }

        if (holders is null)
            return false;
        foreach (var resource in holders)
            _ = this.AwaitRowWriters(table, resource, mode, reportedKey?.Invoke());
        return true;
    }

    /// <summary>
    /// Waits out another session's uncommitted write to a live row carrying
    /// <paramref name="probe"/> — the duplicate a uniqueness check just
    /// found, which is only a duplicate once that write commits (real's
    /// second insert of a key waits on the first's lock rather than failing
    /// at once, requesting X on it; probed 2026-10-01 against SQL Server
    /// 2025). <paramref name="mode"/> is
    /// <see cref="AwaitSupersededKeyHolders"/>'s, as is <paramref name="reportedKey"/>.
    /// A SERIALIZABLE session's lock on the key itself is waited for alike,
    /// ahead of reporting the duplicate (probed 2026-12-25 against SQL Server
    /// 2025). True when it waited, so the caller checks again.
    /// </summary>
    public bool AwaitLiveKeyHolders(HeapTable table, int[] storageOrdinals, SqlType[] commons, SqlValueKey probe, LockMode mode, bool reportedKey = false)
    {
        var keysLocked = Volatile.Read(ref table.ActiveKeyRangeLocks) != 0;
        if (Volatile.Read(ref table.ActiveDataWriters) == 0 && !keysLocked)
            return false;
        var waited = false;
        var found = false;
        foreach (var (page, slot, _) in HeapSeekCache.For(table.Heap).MatchingRows(table.Heap, table.StoredColumns, storageOrdinals, commons, probe))
        {
            found = true;
            waited |= this.AwaitLiveKeyHolder(table, (page, slot), storageOrdinals, probe, mode, reportedKey);
        }
        if (!found || !keysLocked)
            return waited;
        foreach (var (_, group) in table.KeyLockGroups)
        {
            if (Volatile.Read(ref group.Holds) != 0 && group.Ordinals.AsSpan().SequenceEqual(storageOrdinals) && group.Find(Normalize(group, probe)) is { } anchor)
                waited |= this.AwaitRowWriters(table, anchor, mode);
        }
        return waited;
    }

    /// <summary>
    /// <see cref="AwaitLiveKeyHolders"/> for the row at <paramref name="address"/>
    /// alone, a found one that is to be sure of.
    /// </summary>
    public bool AwaitLiveKeyHolder(HeapTable table, (int Page, int Slot) address, int[] storageOrdinals, SqlValueKey probe, LockMode mode, bool reportedKey) =>
        // An IGNORE_DUP_KEY check reads its index under U, where another
        // session's U on the row, its clustered key's, is no obstacle.
        Volatile.Read(ref table.ActiveDataWriters) != 0
        && table.RowLocks.TryGetValue(address, out var resource)
        && (mode != LockMode.Update || this.Connection.Simulation.LockManager.HasIncompatibleHolderOtherThan(resource, LockMode.Shared, this.Connection.LockOwner))
        && this.AwaitRowWriters(table, resource, mode, reportedKey ? DescribeUniqueKey(table, storageOrdinals, probe) : null);

    /// <summary>
    /// <see cref="AwaitLiveKeyHolders"/> for one row a uniqueness check's
    /// scan found carrying the key — the scan a NULL key component sends it
    /// to. True when it waited, so the caller scans again.
    /// </summary>
    public bool AwaitKeyHolderAt(HeapTable table, int pageIndex, int slotIndex) =>
        Volatile.Read(ref table.ActiveDataWriters) != 0
        && table.RowLocks.TryGetValue((pageIndex, slotIndex), out var resource)
        && this.AwaitRowWriters(table, resource, LockMode.Exclusive);

    // A unique key's lock description, as its own index's key lock reads, and
    // the id of the index whose key it is.
    private static (string Description, int IndexId) DescribeUniqueKey(HeapTable table, int[] storageOrdinals, SqlValueKey probe)
    {
        var types = new SqlType[storageOrdinals.Length];
        for (var i = 0; i < types.Length; i++)
            types[i] = table.StoredColumns[storageOrdinals[i]].Type;
        var indexId = 0;
        foreach (var key in table.KeyConstraints)
        {
            if (key.StorageOrdinals.AsSpan().SequenceEqual(storageOrdinals))
                indexId = key.IndexId;
        }
        foreach (var index in table.Indexes)
        {
            if (indexId == 0 && index.IsUnique && index.KeyStorageOrdinals.AsSpan().SequenceEqual(storageOrdinals))
                indexId = index.IndexId;
        }
        return (KeyLockHash.Describe(probe, types, KeyLockUniquifier.None), indexId);
    }

    /// <summary>
    /// Blocks until no other session holds the row lock
    /// <paramref name="resource"/> incompatibly with <paramref name="mode"/> — the transient
    /// acquire-and-release real's "wait for the committed row" amounts to.
    /// </summary>
    public bool AwaitRowWritersOf(HeapTable table, LockResource resource, LockMode mode = LockMode.Shared) => this.AwaitRowWriters(table, resource, mode);

    /// <summary>
    /// Waits in <paramref name="mode"/> for the session whose uncommitted
    /// delete or rewrite took the row at <paramref name="address"/>; true when
    /// there was one to wait for.
    /// </summary>
    public bool AwaitRowRewriter(HeapTable table, (int PageIndex, int SlotIndex) address, LockMode mode) => this.AwaitRowRewriter(table, address, mode, target: null);

    /// <summary><see cref="AwaitRowRewriter(HeapTable, ValueTuple{int, int}, LockMode)"/>, in the mode a read by <paramref name="plan"/> waits in.</summary>
    public bool AwaitRowRewriter(HeapTable table, (int PageIndex, int SlotIndex) address, in DataLockPlan plan)
    {
        if (plan.Target is { } target)
            this.LetGoOfTargetRow(table, target);
        return this.AwaitRowRewriter(table, address, plan.RowMode ?? LockMode.Shared, plan.Target);
    }

    private bool AwaitRowRewriter(HeapTable table, (int PageIndex, int SlotIndex) address, LockMode mode, TargetRead? target)
    {
        if (!table.HoldsSupersededRows)
            return false;
        var session = this.Connection.LockOwner;
        foreach (var (owner, images) in table.SupersededKeyImages)
        {
            if (!ReferenceEquals(owner, session) && images.TryGetValue(address, out var superseded))
            {
                return target is null
                    ? this.AwaitRowWriters(table, superseded.Lock, mode)
                    : this.AwaitSupersededTargetRow(table, superseded.Lock, target.Waits.Mode, target.Waits.ThroughIndex, superseded.Image);
            }
        }
        return false;
    }

    // True when there was someone to wait for. A wait for a key some row
    // carries names the key, for the lock DMVs.
    private bool AwaitRowWriters(HeapTable table, LockResource resource, LockMode mode = LockMode.Shared, (string Description, int IndexId)? waitingOnKey = null)
    {
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        if (!manager.HasIncompatibleHolderOtherThan(resource, mode, connection.LockOwner))
            return false;
        var session = connection.LockOwner;
        session.WaitingOnKey = waitingOnKey?.Description;
        session.WaitingOnKeyIndexId = waitingOnKey?.IndexId ?? 0;
        try
        {
            this.AcquireOnTable(table, resource, mode, session);
        }
        finally
        {
            session.WaitingOnKey = null;
        }
        manager.Release(resource, mode, session);
        return true;
    }

    /// <summary>
    /// The table lock this transaction — or, outside one, this statement —
    /// escalated <paramref name="table"/>'s row and key locks to, or null.
    /// </summary>
    private LockMode? EscalatedModeOf(HeapTable table)
    {
        if (this.Connection.CurrentTransaction is { } tx)
        {
            if (tx.EscalatedTables.Count != 0 && tx.EscalatedTables.Contains(table))
                return LockMode.Exclusive;
            return tx.SharedEscalatedTables.Count != 0 && tx.SharedEscalatedTables.Contains(table) ? LockMode.Shared : null;
        }
        return this.CurrentStatement.EscalatedTables is { } escalated && escalated.TryGetValue(table, out var mode) ? mode : null;
    }

    /// <summary>
    /// Counts <paramref name="added"/> more row or key locks this statement
    /// took on <paramref name="table"/>, and escalates them to one table lock
    /// once the estimated total reaches the next attempt point — S when every
    /// lock counted is S-family, X otherwise, as real's escalation of a
    /// REPEATABLE READ scan, a SERIALIZABLE scan, an <c>UPDLOCK</c> scan and
    /// an UPDATE shows (probed 2026-09-28 against SQL Server 2025). A table
    /// set <c>LOCK_ESCALATION = DISABLE</c> keeps its locks however many.
    /// </summary>
    private void CountLocksForEscalation(HeapTable table, int added, bool exclusive, bool rowLock = false, bool rowsKeyLocked = false, KeyLockGroup? index = null)
    {
        if (table.LockEscalation == 1 || this.CurrentStatement.KeepsRowLocks)
            return;
        var tallies = this.CurrentStatement.LockTallies ??= new(ReferenceEqualityComparer.Instance);
        // Real counts toward escalation per index: a nonclustered index's key
        // locks don't add to the rows' (probed 2026-10-09 against SQL Server
        // 2025: a SERIALIZABLE read through a nonclustered index holding 3,603
        // range locks on its keys and 3,602 on its rows kept them all).
        object counted = index is { IsRowGroup: false } ? index : table;
        if (!tallies.TryGetValue(counted, out var tally))
            tallies[counted] = tally = new LockEscalationTally();
        tally.Exclusive |= exclusive;
        tally.RowsKeyLocked |= rowsKeyLocked;
        if (added == 0 || (rowLock && tally.RowsKeyLocked))
            return;
        tally.Count += added;
        var estimated = EstimatedLockTotal(table, tally.Count);
        if (estimated >= tally.NextAttempt && !this.TryEscalate(table, tally.Exclusive, estimated))
            tally.NextAttempt = estimated + LockEscalationTally.RetryInterval;
    }

    /// <summary>
    /// Real's escalation counts every lock the statement holds on the table:
    /// its row or key locks, the table's own intent lock, and the intent lock
    /// on each page those rows sit on. Pages aren't locked here, so their
    /// share is estimated from the heap's rows per page — which is what puts
    /// a SERIALIZABLE scan of a narrow table over real's threshold at about
    /// 6 235 keys rather than 6 250 (probed 2026-09-28 against SQL Server
    /// 2025).
    /// </summary>
    private static int EstimatedLockTotal(HeapTable table, int locks)
    {
        var heap = table.Heap;
        var rows = heap.RowCount;
        var pages = heap.Pages.Count;
        var pageLocks = rows <= 0 ? 0 : Math.Min(pages, (((long)locks * pages) + rows - 1) / rows);
        return (int)Math.Min(int.MaxValue, locks + 1 + pageLocks);
    }

    /// <summary>
    /// Replaces the row and key locks this transaction (or statement) holds on
    /// <paramref name="table"/> with one table S or X. Real escalates only when
    /// the table lock is grantable at once, and otherwise keeps the fine-grained
    /// locks and tries again later, so this never waits: false means refused.
    /// The table's intent lock folds into the escalated mode, as real reports
    /// a single OBJECT S / X afterwards.
    /// </summary>
    private bool TryEscalate(HeapTable table, bool exclusive, int heldLocks)
    {
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        var mode = exclusive ? LockMode.Exclusive : LockMode.Shared;
        if (manager.TryAcquire(table.TableDataLock, mode, connection.LockOwner, 0) is not (LockAcquireOutcome.Granted or LockAcquireOutcome.GrantedAfterWait))
            return false;

        var tx = connection.CurrentTransaction;
        var held = tx?.HeldLocks ?? this.StatementSchemaLocks;
        held.Add((table.TableDataLock, mode, connection.LockOwner));
        ReleaseEscalated(held, table, mode, manager, connection.LockOwner);
        if (tx is not null)
            ReleaseEscalated(this.StatementSchemaLocks, table, mode, manager, connection.LockOwner);

        if (tx is null)
            (this.CurrentStatement.EscalatedTables ??= new(ReferenceEqualityComparer.Instance))[table] = mode;
        else if (exclusive)
            _ = tx.EscalatedTables.Add(table);
        else
            _ = tx.SharedEscalatedTables.Add(table);
        ExtendedEvents.XeLockEvents.Escalation(this, table, mode, heldLocks);
        return true;
    }

    // Drops the holds a table lock in `mode` covers from `held`: every row and
    // key lock on the table an X covers, only the S-family ones an S does, and
    // the table's intent lock the escalated mode subsumes.
    private static void ReleaseEscalated(List<(LockResource Resource, LockMode Mode, SessionToken Owner)> held, HeapTable table, LockMode mode, LockManager manager, SessionToken session)
    {
        var exclusive = mode == LockMode.Exclusive;
        for (var i = held.Count - 1; i >= 0; i--)
        {
            var (resource, heldMode, owner) = held[i];
            if (!ReferenceEquals(owner, session))
                continue;
            var covered = ReferenceEquals(resource, table.TableDataLock)
                ? heldMode == LockMode.IntentShared || (exclusive && heldMode == LockMode.IntentExclusive)
                : ReferenceEquals(resource.Visit?.Table, table)
                    || (ReferenceEquals(resource.OwningTable, table)
                        && (exclusive || heldMode is LockMode.Shared or LockMode.RangeSharedShared));
            if (!covered)
                continue;
            manager.Release(resource, heldMode, session);
            held.RemoveAt(i);
        }
    }

    /// <summary>
    /// Discharges a SERIALIZABLE / <c>HOLDLOCK</c> reader's outstanding
    /// phantom protection for a read whose shape offers no narrower interval
    /// (a whole-table scan, a non-sargable predicate, a predicate on an
    /// unindexed or non-leading column, a cross-column <c>OR</c>): the whole
    /// key space. Over a clustered table that is every key of the clustered
    /// index plus the infinity anchor in the plan's range mode, as real's scan
    /// takes; over a heap it is a table S, real's OBJECT S for a heap scan
    /// (probed 2026-09-28 against SQL Server 2025).
    /// <para>
    /// A no-op for every other plan, for a source whose fence is already
    /// settled (the keys the seek path locked cover the same obligation more
    /// narrowly), and for a table the statement already fenced whole in the
    /// same mode (<see cref="StatementContext.WholeFences"/>).
    /// </para>
    /// </summary>
    public void EnsureSerializableTableLock(HeapTable table, in DataLockPlan plan, bool asScanned = false)
    {
        if (plan.SerializableRangeMode is not { } mode || plan.Fence is not { Settled: false } fence)
            return;
        fence.Settled = true;
        var group = KeyLockGroup.RowGroupOf(table);
        var locksAsScanned = asScanned && group is not null && ClusteredScan.ServesKeyedOrder(table);
        if (!locksAsScanned && !(this.CurrentStatement.WholeFences ??= []).Add((table, mode)))
            return;
        if (group is not null)
        {
            // A plain scan of the clustered key locks each key as it reaches
            // it and the infinity anchor at its end (probed 2026-10-08 against
            // SQL Server 2025: a reader suspended twenty rows in holds twenty
            // RangeS-S, and an insert past the table's last key goes ahead
            // meanwhile); see WrapWithRowConflictChecks. One of a nullable
            // or descending key may read the heap's order instead, where it
            // couldn't tell what it has passed, and locks them all first.
            if (locksAsScanned)
            {
                fence.FencedGroup = group;
                fence.FencedGeneration = long.MinValue;
                fence.LocksRows = false;
                fence.LocksAsScanned = true;
                return;
            }
            List<KeyFenceInterval> everything = [KeyFenceInterval.Everything];
            fence.NoteKeysFenced(table, group, everything, lookupRows: false);
            this.AcquireKeyFence(table, group, group.Commons, everything, mode, KeyFenceKind.Read, lookupRows: false);
        }
        else
        {
            this.AcquireSerializableTableS(table);
        }
    }

    /// <summary>
    /// The keys between <paramref name="after"/> and <paramref name="before"/> —
    /// exclusive, an open side null — that rows carry now, with their rows, for
    /// a scan reading on from where it stood after a wait on its client,
    /// <paramref name="after"/>'s own with <paramref name="fromAfter"/>. One
    /// that locks what it reads asks <see cref="SettledKeysBetween"/> instead.
    /// </summary>
    private static List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> KeysArrivedBetween(HeapTable table, KeyLockGroup group, SqlValueKey? after, SqlValueKey? before, bool fromAfter = false)
    {
        var heap = table.Heap;
        var anchors = HeapSeekCache.For(heap).KeyLockAnchors(heap, table.StoredColumns, heap, group.Ordinals, group.Commons,
            after, fromAfter, before, false, int.MaxValue)!;
        // The last entry is the key past the interval, which isn't in it.
        anchors.RemoveAt(anchors.Count - 1);
        return anchors;
    }

    /// <summary>
    /// Ends a SERIALIZABLE scan locking keys as it reaches them: the keys past
    /// <paramref name="lastKey"/>, the last it read, and the infinity anchor,
    /// in the plan's range mode — after which no key can arrive past the scan
    /// — answering the keys that arrived there since the scan read its order,
    /// which it reads before it ends.
    /// </summary>
    internal List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> FenceScanEnd(HeapTable table, KeyLockGroup group, in DataLockPlan plan, SqlValueKey? lastKey)
    {
        List<KeyFenceInterval> rest = [new KeyFenceInterval(lastKey, false, null, false, false)];
        this.AcquireKeyFence(table, group, group.Commons, rest, plan.SerializableRangeMode!.Value, KeyFenceKind.Read, lookupRows: false);
        return this.SettledKeysBetween(table, group, group.Commons, lastKey, false, null, false, plan.SerializableRangeMode!.Value);
    }

    /// <summary>
    /// A heap's SERIALIZABLE fence: table S, folding in the IS the read took
    /// when its source resolved, which real reports converted to the one
    /// OBJECT S.
    /// </summary>
    private void AcquireSerializableTableS(HeapTable table)
    {
        this.AcquireTransactionLock(table.TableDataLock, LockMode.Shared, this.NamedNoWait(table));
        var connection = this.Connection;
        var held = connection.CurrentTransaction?.HeldLocks ?? this.StatementSchemaLocks;
        var index = held.IndexOf((table.TableDataLock, LockMode.IntentShared, connection.LockOwner));
        if (index >= 0)
        {
            connection.Simulation.LockManager.Release(table.TableDataLock, LockMode.IntentShared, connection.LockOwner);
            held.RemoveAt(index);
        }
    }

    /// <summary>
    /// Takes the key locks a SERIALIZABLE access of <paramref name="group"/>'s
    /// index over <paramref name="intervals"/> takes, in <paramref name="mode"/>:
    /// every key inside each interval and the first key past it, the infinity
    /// anchor when none follows — real's next-key locking, which is what fences
    /// the gap below each key and past the read's end (probed 2026-09-28
    /// against SQL Server 2025). An interval naming one full key of a unique
    /// index is the exception real makes when it finds that key: it locks the
    /// key alone, in the range mode's own part, a writer in U until its row X;
    /// a miss locks the next key like any range. The key stays locked when its
    /// row goes while the lock is waited for, so no other row takes the key
    /// (probed 2026-12-25 against SQL Server 2025).
    /// <para>
    /// Bounds are compared in <paramref name="commons"/>, the types the
    /// predicate promoted the key columns to. A clustered key's anchors are
    /// also tested against another session's lock on the anchored row, which
    /// real meets as the key lock itself; <paramref name="lookupRows"/> takes
    /// the row lock real's lookup from a nonclustered index takes on each row it
    /// reads, in the range mode's own part or a writer's U, which keeps a row the statement then rejects
    /// from being changed so that it wouldn't. Past the escalation threshold the whole read escalates instead.
    /// </para>
    /// <para>
    /// The keys are listed and then locked one by one, so one written between
    /// the two would go unlocked, and its row, or another landing just below
    /// it, could still move: when the table changed meanwhile they are listed
    /// again, until all of them are held. What the passes before took stays
    /// held, as on real, unless the session has to wait for another key
    /// (<see cref="LetGoOfEarlierKeys"/>).
    /// </para>
    /// </summary>
    public void AcquireKeyFence(
        HeapTable table, KeyLockGroup group, SqlType[] commons, List<KeyFenceInterval> intervals, LockMode mode, KeyFenceKind kind, bool lookupRows)
    {
        var before = this.TransactionLocks.Count;
        for (var pass = 1; pass <= Simulation.MaxTargetWalks; pass++)
        {
            var generation = Volatile.Read(ref table.Heap.MutationGeneration);
            if (!this.LockFenceKeys(table, group, commons, intervals, mode, kind, lookupRows, pass > 1 ? this.KeysLockedSince(before, group) : null, generation, out var missed))
                return;
            if (Volatile.Read(ref table.Heap.MutationGeneration) != generation)
                continue;
            // One that found a key missed here as its row went, and locked it
            // since, is looked for once the gap is fenced, as it looks for the
            // fence once it has the key: whichever came first, one sees the other.
            var met = false;
            foreach (var interval in intervals)
                met |= missed && interval.UniquePoint && this.AwaitHolderOfGoneKey(table, group, interval.Lower!.Value, PointMode(mode, kind), earlier: null, before);
            if (!met)
                return;
        }
    }

    /// <summary>
    /// The keys a lock of the interval between the bounds reaches
    /// (<see cref="HeapSeekCache.KeyLockAnchors"/>), none of them, nor the one
    /// past the end whose range covers the last gap, standing for one another
    /// session's open transaction has taken away: real keeps such a key locked
    /// in its place and a range lock waits there, where the key past it would
    /// guard the wrong gap once a rollback puts it back (probed 2026-12-25
    /// against SQL Server 2025). Waits in <paramref name="mode"/>. The one key of
    /// a <paramref name="uniquePoint"/>, when it is there, is all that is
    /// locked, and nothing past it is waited for. Before it waits it lets go of
    /// <paramref name="earlier"/> (<see cref="LetGoOfEarlierKeys"/>).
    /// </summary>
    private List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)>? SettledFenceKeys(
        HeapTable table, KeyLockGroup group, SqlType[] commons, SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, LockMode mode, int cap, bool uniquePoint = false, List<(LockResource Resource, LockMode Mode)>? earlier = null)
    {
        var heap = table.Heap;
        var cache = HeapSeekCache.For(heap);
        for (var reads = 1; ; reads++)
        {
            var putBack = Volatile.Read(ref table.KeysPutBack);
            var generation = Volatile.Read(ref heap.MutationGeneration);
            var keys = cache.KeyLockAnchors(heap, table.StoredColumns, heap, group.Ordinals, commons, lower, lowerInclusive, upper, upperInclusive, cap);
            if (keys is null || reads == Simulation.MaxTargetWalks
                || (!this.AwaitKeysTakenAway(table, group, commons, lower, lowerInclusive, uniquePoint && keys.Count == 2 ? upper : keys[^1].Key, lastInclusive: true, mode, generation, letsGoSince: null, earlier) && Volatile.Read(ref table.KeysPutBack) == putBack))
            {
                return keys;
            }
        }
    }

    /// <summary>
    /// The keys inside the bounds, without the one past them, none of them
    /// missing for an open transaction of another session that deleted it or
    /// moved its row off (<see cref="SettledFenceKeys"/>). Before it waits for
    /// one it lets go of the keys locked since <paramref name="letsGoSince"/>.
    /// </summary>
    internal List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> SettledKeysBetween(
        HeapTable table, KeyLockGroup group, SqlType[] commons, SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, LockMode mode, int? letsGoSince = null)
    {
        var heap = table.Heap;
        for (var reads = 1; ; reads++)
        {
            var putBack = Volatile.Read(ref table.KeysPutBack);
            var generation = Volatile.Read(ref heap.MutationGeneration);
            var keys = HeapSeekCache.For(heap).KeyLockAnchors(heap, table.StoredColumns, heap, group.Ordinals, commons, lower, lowerInclusive, upper, upperInclusive, int.MaxValue)!;
            if (reads == Simulation.MaxTargetWalks
                || (!this.AwaitKeysTakenAway(table, group, commons, lower, lowerInclusive, upper, upperInclusive, mode, generation, letsGoSince) && Volatile.Read(ref table.KeysPutBack) == putBack))
            {
                keys.RemoveAt(keys.Count - 1);
                return keys;
            }
        }
    }

    /// <summary>
    /// The rows under <paramref name="key"/>, which the session has locked, for
    /// a walk that listed its keys ahead of locking them: one may have come in
    /// under a key the walk had listed, which is in no gap between two, and the
    /// key's lock keeps out only those that come later.
    /// </summary>
    internal List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> RowsSharingLockedKey(HeapTable table, KeyLockGroup group, SqlType[] commons, SqlValueKey key, LockMode mode) =>
        this.WithoutOwnWrites(table, this.SettledKeysBetween(table, group, commons, key, true, key, true, mode));

    /// <summary>
    /// Whether a row of <paramref name="sharing"/> (<see cref="RowsSharingLockedKey"/>)
    /// a walk hasn't <paramref name="seen"/> stands ahead of the one at
    /// <paramref name="address"/>. A key's rows are read by address, so it is
    /// read first, or a <c>TOP</c> that stops among them answers otherwise the
    /// next time the transaction reads.
    /// </summary>
    internal static bool AnyAhead(List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> sharing, (int Page, int Slot) address, HashSet<(int, int)> seen)
    {
        foreach (var (_, rids) in sharing)
        {
            foreach (var rid in rids)
            {
                if (rid.CompareTo(address) < 0 && !seen.Contains(rid))
                    return true;
            }
        }
        return false;
    }

    // Waits on a key from `lower` up to `last`, the end of the index when null,
    // that another session's open transaction deleted or moved its row off;
    // whether there was one, so that the keys, listed as of `generation`, are
    // to be listed again. One whose row stands under it is among them, unless
    // the transaction moved it back there since.
    private bool AwaitKeysTakenAway(HeapTable table, KeyLockGroup group, SqlType[] commons, SqlValueKey? lower, bool lowerInclusive, SqlValueKey? last, bool lastInclusive, LockMode mode, long generation, int? letsGoSince = null, List<(LockResource Resource, LockMode Mode)>? earlier = null)
    {
        if (!table.HoldsSupersededRows)
            return false;
        var heap = table.Heap;
        var schema = table.StoredColumns;
        foreach (var (address, superseded) in table.SupersededRows(this.Connection.LockOwner, new(group.Ordinals, commons, lower, lowerInclusive, last, lastInclusive)))
        {
            var stands = heap.ReadLiveRow(address.Page, address.Slot) is { } live && HeapSeekCache.TryComputeEntryKey(live, group.Ordinals, commons, schema, heap, out var liveKey) ? liveKey : (SqlValueKey?)null;
            foreach (var image in superseded)
            {
                if (HeapSeekCache.TryComputeEntryKey(image, group.Ordinals, commons, schema, heap, out var key)
                    && (lower is not { } from || (HeapSeekCache.CompareKeys(key, from) is var low && (low > 0 || (low == 0 && lowerInclusive))))
                    && (last is not { } to || (HeapSeekCache.CompareKeys(key, to) is var high && (high < 0 || (high == 0 && lastInclusive))))
                    && (stands is { } standing && HeapSeekCache.CompareKeys(standing, key) == 0
                        ? Volatile.Read(ref heap.MutationGeneration) != generation
                        : Await(superseded.Lock)))
                {
                    return true;
                }
            }
        }
        return false;

        bool Await(LockResource resource)
        {
            if ((letsGoSince is not null || earlier is { Count: > 0 }) && this.Connection.Simulation.LockManager.HasIncompatibleHolderOtherThan(resource, mode, this.Connection.LockOwner))
            {
                if (earlier is not null)
                    this.LetGoOfEarlierKeys(earlier);
                else
                    this.LetGoOfKeysSince(letsGoSince!.Value, group);
            }
            return this.AwaitRowWritersOf(table, resource, mode);
        }
    }

    // Whether another session's open transaction put the row at `rid`, whose
    // lock it holds, under `key` of a nonclustered index, or changed another
    // column its entry there carries, whose own key lock real then holds: a write
    // of the row's other columns leaves that free.
    private bool IsKeyInFlight(HeapTable table, KeyLockGroup group, SqlValueKey key, (int Page, int Slot) rid, LockResource rowLock)
    {
        var session = this.Connection.LockOwner;
        if (rowLock.InsertedBy is { } inserter && !ReferenceEquals(inserter, session))
            return true;
        foreach (var (owner, images) in table.SupersededKeyImages)
        {
            if (ReferenceEquals(owner, session) || !images.TryGetValue(rid, out var superseded))
                continue;
            var live = table.Heap.ReadLiveRow(rid.Page, rid.Slot);
            foreach (var image in superseded)
            {
                if (live is null ? !group.ReadKey(image).Equals(key) : group.RowChanges(image, live))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Locks the key that closes the interval past its last — the first above
    /// <paramref name="upper"/>, the infinity anchor when none is — for a walk
    /// that has read as far as <paramref name="lower"/>, and again whatever
    /// key closes it once the wait is over.
    /// </summary>
    internal void LockFenceEnd(
        HeapTable table, KeyLockGroup group, SqlType[] commons, SqlValueKey? lower, bool lowerInclusive, SqlValueKey? upper, bool upperInclusive, LockMode mode)
    {
        var before = this.TransactionLocks.Count;
        for (var pass = 1; pass <= Simulation.MaxTargetWalks; pass++)
        {
            var generation = Volatile.Read(ref table.Heap.MutationGeneration);
            var earlier = pass > 1 ? this.KeysLockedSince(before, group) : null;
            this.LockFenceAnchor(
                table, group, this.SettledFenceKeys(table, group, commons, lower, lowerInclusive, upper, upperInclusive, mode, int.MaxValue, earlier: earlier)![^1].Key, mode, earlier);
            if (Volatile.Read(ref table.Heap.MutationGeneration) == generation)
                return;
        }
    }

    // Where the session's locks go that outlive the statement in a transaction.
    private List<(LockResource Resource, LockMode Mode, SessionToken Owner)> TransactionLocks =>
        this.Connection.CurrentTransaction?.HeldLocks ?? this.StatementSchemaLocks;

    // The key locks of `group` the session has taken since it held `before`
    // locks, and those on the rows of its table: all a fence's own, a key's rows
    // locked with it.
    private List<(LockResource Resource, LockMode Mode)> KeysLockedSince(int before, KeyLockGroup group)
    {
        var held = this.TransactionLocks;
        var keys = new List<(LockResource Resource, LockMode Mode)>();
        for (var i = before; i < held.Count; i++)
        {
            if (ReferenceEquals(held[i].Resource.KeyGroup, group) || (held[i].Resource.RowAddress is not null && ReferenceEquals(held[i].Resource.OwningTable, group.Table)))
                keys.Add((held[i].Resource, held[i].Mode));
        }
        return keys;
    }

    /// <summary>How many locks the session has where a walk's go, for <see cref="LetGoOfKeysSince"/>.</summary>
    internal int WalkLockMark => this.TransactionLocks.Count;

    /// <summary>
    /// Gives back the keys of <paramref name="group"/>, and their rows, locked
    /// since <paramref name="mark"/>: a walk's, about to turn back for a key
    /// that arrived ahead of the one it just locked.
    /// </summary>
    internal void LetGoOfKeysSince(int mark, KeyLockGroup group) => this.LetGoOfEarlierKeys(this.KeysLockedSince(mark, group));

    /// <summary>
    /// Gives back the keys a fence's earlier passes locked, and their rows, as a
    /// later one is about to wait. A key that came or went meanwhile sends a pass down the
    /// index or up it, so that two sessions each holding their first key while
    /// they waited for the other's deadlocked, where on real, which keeps its
    /// lock on a deleted key, they only ever move down (Orleans' grain
    /// directory, 2026-12-28: one registration in a thousand).
    /// </summary>
    private void LetGoOfEarlierKeys(List<(LockResource Resource, LockMode Mode)> earlier)
    {
        foreach (var (resource, mode) in earlier)
            this.ReleaseTransactionLock(resource, mode);
        earlier.Clear();
    }

    // One pass of the above over the keys the table holds; whether it took a
    // lock on any. With `earlier`, what the passes before took, it looks up
    // only the rows of keys it takes itself.
    private bool LockFenceKeys(
        HeapTable table, KeyLockGroup group, SqlType[] commons, List<KeyFenceInterval> intervals, LockMode mode, KeyFenceKind kind, bool lookupRows, List<(LockResource Resource, LockMode Mode)>? earlier, long listedAt, out bool missed)
    {
        missed = false;
        var again = earlier is not null;
        var keyPart = LockManager.KeyPartOf(mode);
        if (this.EscalatedModeOf(table) is { } escalated && (escalated == LockMode.Exclusive || keyPart == LockMode.Shared))
            return false;

        var requests = new List<(SqlValueKey? Key, LockMode Mode, (int Page, int Slot)[] Rids, bool Lookup)>();
        var cap = LockEscalationTally.FirstAttempt;
        var capped = false;
        foreach (var interval in intervals)
        {
            var anchors = this.SettledFenceKeys(table, group, commons,
                interval.Lower, interval.LowerInclusive, interval.Upper, interval.UpperInclusive, mode, capped ? int.MaxValue : cap, interval.UniquePoint, earlier);
            for (var reads = 1; interval.UniquePoint && anchors is { Count: 1 } && reads < Simulation.MaxTargetWalks && this.AwaitHolderOfGoneKey(table, group, interval.Lower!.Value, PointMode(mode, kind), earlier); reads++)
            {
                anchors = this.SettledFenceKeys(table, group, commons,
                    interval.Lower, interval.LowerInclusive, interval.Upper, interval.UpperInclusive, mode, capped ? int.MaxValue : cap, uniquePoint: true, earlier);
            }
            if (anchors is null)
            {
                // Too many keys to lock one by one: escalate if that can be
                // granted, else lock them all after all.
                if (table.LockEscalation != 1 && this.TryEscalate(table, keyPart != LockMode.Shared, cap))
                    return false;
                capped = true;
                anchors = this.SettledFenceKeys(table, group, commons,
                    interval.Lower, interval.LowerInclusive, interval.Upper, interval.UpperInclusive, mode, int.MaxValue, earlier: earlier)!;
            }

            if (interval.UniquePoint && anchors.Count == 2)
            {
                // The one key a unique equality can find.
                requests.Add((anchors[0].Key, PointMode(mode, kind), anchors[0].Rids, lookupRows && !group.IsRowGroup));
                continue;
            }
            // Found by an earlier pass and held since, its row gone meanwhile;
            // unless another session, finding none, has fenced the gap.
            if (interval.UniquePoint && again && group.Find(Normalize(group, interval.Lower!.Value)) is { } found
                && this.Connection.Simulation.LockManager.HoldsAny(found, this.Connection.LockOwner)
                && !this.Connection.Simulation.LockManager.HasIncompatibleHolderOtherThan(
                    group.GetOrCreate(anchors[0].Key is { } next ? Normalize(group, next) : null), mode, this.Connection.LockOwner))
            {
                _ = earlier!.RemoveAll(key => ReferenceEquals(key.Resource, found));
                continue;
            }

            missed |= interval.UniquePoint;
            for (var i = 0; i < anchors.Count; i++)
                requests.Add((anchors[i].Key, mode, anchors[i].Rids, lookupRows && (kind == KeyFenceKind.Write || !group.IsRowGroup) && i < anchors.Count - 1));
        }

        var acquired = 0;
        foreach (var (key, requestMode, listed, lookup) in requests)
        {
            var rids = listed;
            var taken = this.TakeKeyAnchor(table, group, key, ref rids, listedAt, requestMode, earlier);
            if (taken)
                acquired++;
            if (lookup && (taken || !again))
            {
                foreach (var (page, slot) in rids)
                {
                    // A writer's stand for the keys it has locked already, or
                    // for those it will hold in X as it writes them.
                    if (kind == KeyFenceKind.Write)
                        this.AcquireRowLock(table, page, slot, LockMode.Update, countForEscalation: false);
                    else
                        this.AcquireRowLockTxScoped(table, page, slot, keyPart);
                }
            }
        }

        this.CountLocksForEscalation(table, acquired, exclusive: keyPart != LockMode.Shared, rowsKeyLocked: group.IsRowGroup, index: group);
        return acquired != 0;
    }

    /// <summary>
    /// Waits for a session that locked <paramref name="key"/> while its row
    /// was there, which no row has any more, as real meets that lock on the key
    /// a delete leaves behind; whether there was one. Fencing the gap past it
    /// instead, each would keep the other from inserting the key. Before the
    /// wait it lets go of <paramref name="earlier"/>, or of the keys locked
    /// since the session held <paramref name="before"/> locks.
    /// </summary>
    private bool AwaitHolderOfGoneKey(HeapTable table, KeyLockGroup group, SqlValueKey key, LockMode mode, List<(LockResource Resource, LockMode Mode)>? earlier, int before = int.MaxValue)
    {
        if (group.Find(Normalize(group, key)) is not { } resource
            || !this.Connection.Simulation.LockManager.HasIncompatibleHolderOtherThan(resource, mode, this.Connection.LockOwner))
        {
            return false;
        }
        this.LetGoOfEarlierKeys(earlier ?? this.KeysLockedSince(before, group));
        return this.TestKeyLock(table, resource, mode, skipIfBlocked: false);
    }

    /// <summary>What a fence in <paramref name="mode"/> locks the one key of a unique equality in, a writer's in U until its row X.</summary>
    private static LockMode PointMode(LockMode mode, KeyFenceKind kind) => kind == KeyFenceKind.Write ? LockMode.Update : LockManager.KeyPartOf(mode);

    /// <summary>
    /// Locks one anchor of <paramref name="group"/> — <paramref name="key"/>,
    /// the infinity anchor when null — in <paramref name="mode"/>, unless the
    /// session holds it already, and, on the clustered key, waits out another
    /// session's lock on the rows it anchors (<paramref name="rids"/>), which
    /// real meets as the key lock itself, as on a nonclustered one it does a
    /// key that session's transaction brought or came to the row by
    /// (<see cref="IsWrittenThrough"/>). So that lock is waited for holding
    /// nothing of the key: its owner may write the row again, or delete it,
    /// which a lock on the key would keep it from. Whether it took the lock.
    /// Before it waits for anything it lets go of <paramref name="earlier"/>
    /// (<see cref="LetGoOfEarlierKeys"/>). Once it has the key it looks again for
    /// a writer of its rows, those that carry it by then when the heap changed
    /// since <paramref name="listedAt"/>, where they were found, which
    /// <paramref name="rids"/> then names.
    /// </summary>
    private bool TakeKeyAnchor(HeapTable table, KeyLockGroup group, SqlValueKey? key, ref (int Page, int Slot)[] rids, long listedAt, LockMode mode, List<(LockResource Resource, LockMode Mode)>? earlier = null)
    {
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        var session = connection.LockOwner;
        var anchored = key is { } k ? Normalize(group, k) : (SqlValueKey?)null;
        var resource = group.GetOrCreate(anchored);
        var taken = false;
        // One an earlier pass took is this pass's from here on, its rows with
        // it. Whoever has locked a row under a key the session holds is waiting
        // for the key.
        if (earlier is { Count: > 0 } && earlier.Remove((resource, mode)))
        {
            var own = rids;
            _ = earlier.RemoveAll(held => held.Resource.RowAddress is { } address && Array.IndexOf(own, address) >= 0);
        }
        if (manager.IsHeldBy(resource, mode, session))
            return false;
        for (var attempt = 1; ; attempt++)
        {
            var waited = false;
            foreach (var rid in rids)
            {
                if (table.RowLocks.TryGetValue(rid, out var rowLock) && manager.HasIncompatibleHolderOtherThan(rowLock, mode, session)
                    && (group.IsRowGroup || this.IsWrittenThrough(table, rowLock, group) || this.IsKeyInFlight(table, group, anchored!.Value, rid, rowLock)))
                {
                    if (taken && attempt < Simulation.MaxTargetWalks)
                    {
                        this.ReleaseTransactionLock(resource, mode);
                        taken = false;
                    }
                    if (earlier is not null)
                        this.LetGoOfEarlierKeys(earlier);
                    this.AcquireOnTable(table, rowLock, mode, session);
                    manager.Release(rowLock, mode, session);
                    waited = true;
                }
            }
            if (taken && (!waited || attempt >= Simulation.MaxTargetWalks))
                return true;
            var free = earlier is { Count: > 0 } && manager.TryAcquireAtOnce(resource, mode, session);
            if (!free && earlier is not null)
                this.LetGoOfEarlierKeys(earlier);
            this.AcquireTransactionLock(resource, mode, this.NamedNoWait(table));
            // The key may stand on another row by now.
            if (anchored is { } stands && Volatile.Read(ref table.Heap.MutationGeneration) != listedAt)
                rids = RowsUnder(table, group, stands);
            if (free)
                manager.Release(resource, mode, session);
            taken = true;
        }
    }

    // Gives back one acquisition AcquireTransactionLock made.
    private void ReleaseTransactionLock(LockResource resource, LockMode mode)
    {
        var connection = this.Connection;
        var held = connection.CurrentTransaction?.HeldLocks ?? this.StatementSchemaLocks;
        held.RemoveAt(held.LastIndexOf((resource, mode, connection.LockOwner)));
        connection.Simulation.LockManager.Release(resource, mode, connection.LockOwner);
    }

    /// <summary>
    /// Locks the anchor a SERIALIZABLE read walking its keys
    /// (<c>Selection.WalkKeyFence</c>) stops at or begins from, outside the
    /// rows it reads — the key past the interval, the infinity anchor when
    /// <paramref name="key"/> is null — counted toward escalation as real
    /// counts it, and nothing once the read's table lock escalated.
    /// </summary>
    internal void LockFenceAnchor(HeapTable table, KeyLockGroup group, SqlValueKey? key, LockMode mode, List<(LockResource Resource, LockMode Mode)>? earlier = null)
    {
        var keyPart = LockManager.KeyPartOf(mode);
        if (this.EscalatedModeOf(table) is { } escalated && (escalated == LockMode.Exclusive || keyPart == LockMode.Shared))
            return;
        var generation = Volatile.Read(ref table.Heap.MutationGeneration);
        var rids = key is { } anchored ? RowsUnder(table, group, Normalize(group, anchored)) : [];
        if (this.TakeKeyAnchor(table, group, key, ref rids, generation, mode, earlier))
            this.CountLocksForEscalation(table, 1, exclusive: keyPart != LockMode.Shared, rowsKeyLocked: group.IsRowGroup, index: group);
    }

    // The rows that carry `key`, as Normalize states it, in `group`'s index.
    private static (int Page, int Slot)[] RowsUnder(HeapTable table, KeyLockGroup group, SqlValueKey key)
    {
        var heap = table.Heap;
        List<(int Page, int Slot)> found = [];
        _ = HeapSeekCache.For(heap).Seek(heap, table.StoredColumns, heap, group.Ordinals, group.Commons, key, found);
        return [.. found];
    }

    // An anchor found through a seek-cache entry keyed in the predicate's
    // promoted types, restated in the column types every writer's test reads
    // its row in — a widening, so narrowing back is exact.
    internal static SqlValueKey Normalize(KeyLockGroup group, SqlValueKey key)
    {
        var restated = false;
        for (var i = 0; i < key.ComponentCount && !restated; i++)
            restated = !key.ComponentAt(i).Type.Equals(group.Commons[i]);
        if (!restated)
            return key;
        var components = new SqlValue[key.ComponentCount];
        for (var i = 0; i < components.Length; i++)
            components[i] = key.ComponentAt(i).CoerceTo(group.Commons[i]);
        return new SqlValueKey(components);
    }

    /// <summary>
    /// Tests the key lock another session may hold on the clustered key of
    /// the row <paramref name="image"/> is, against a row lock in
    /// <paramref name="mode"/> — a reader's S meeting a writer's
    /// <c>RangeX-X</c>, an <c>UPDLOCK</c> reader's U meeting another's
    /// <c>RangeS-U</c> — waiting it out, or reporting false for a
    /// <c>READPAST</c> reader to skip the row.
    /// </summary>
    private bool TestRowKeyLock(HeapTable table, byte[] image, LockMode mode, bool skipIfBlocked, bool unlockedWhenClean = false)
    {
        if (KeyLockGroup.ClusteredOwner(table) is not { } owner
            || !table.KeyLockGroups.TryGetValue(owner, out var group)
            || Volatile.Read(ref group.Holds) == 0
            || group.Find(group.ReadKey(image)) is not { } resource)
        {
            return true;
        }
        if (unlockedWhenClean
            && !this.Connection.Simulation.LockManager.HasIncompatibleHolderOtherThan(
                resource, mode, this.Connection.LockOwner, holder => ChangedWhileOpen(table, holder)))
        {
            return true;
        }
        return this.TestKeyLock(table, resource, mode, skipIfBlocked);
    }

    // Whether the table changed since the holder's transaction began — or the
    // holder is a statement running outside one — which is when real's READ
    // COMMITTED read takes the S that meets its lock.
    private static bool ChangedWhileOpen(HeapTable table, SessionToken holder) =>
        holder.TryResolveActing()?.CurrentTransaction is not { } transaction
        || Volatile.Read(ref table.Heap.LastModifiedEpoch) >= transaction.BeginEpoch;

    // Waits until no other session holds `resource` incompatibly with `mode`
    // — an instant-duration acquire, never held — or, for a READPAST reader,
    // reports that it would have to.
    private bool TestKeyLock(HeapTable table, LockResource resource, LockMode mode, bool skipIfBlocked)
    {
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        if (!manager.HasIncompatibleHolderOtherThan(resource, mode, connection.LockOwner))
            return true;
        if (skipIfBlocked)
            return false;
        this.AcquireOnTable(table, resource, mode, connection.LockOwner);
        manager.Release(resource, mode, connection.LockOwner);
        return true;
    }

    // The mode a lock of a row in `mode` for `purpose` tests the row's key in
    // `group` in, or null for not at all. A delete tests X in every index
    // somebody holds a key lock in; an update's pre-image X in the clustered key
    // alone (the rewrite site tests a nonclustered index once it knows the update
    // touches it) and U in the index it comes to the row by, as real's read of
    // its target does; a read its own mode in the clustered key and, under
    // UPDLOCK or XLOCK, in the index it comes by.
    private LockMode? KeyTestOf(HeapTable table, KeyLockGroup group, LockMode mode, RowLockPurpose purpose) =>
        Volatile.Read(ref group.Holds) == 0 ? null
        : purpose == RowLockPurpose.Read ? (group.IsRowGroup || ReferenceEquals(this.Connection.LockOwner.SeekThrough, group) ? mode : null)
        : purpose != RowLockPurpose.UpdatePreImage || group.IsRowGroup ? LockMode.Exclusive
        : ReferenceEquals(this.Connection.LockOwner.TargetWalk?.IndexOf(table), group) ? LockMode.Update
        : null;

    // Waits out the key locks a lock of the row `image` meets (KeyTestOf).
    private void TestRowKeyLocks(HeapTable table, byte[] image, LockMode mode, RowLockPurpose purpose)
    {
        foreach (var (_, group) in table.KeyLockGroups)
        {
            if (this.KeyTestOf(table, group, mode, purpose) is { } test && group.Find(group.ReadKey(image)) is { } resource)
                _ = this.TestKeyLock(table, resource, test, skipIfBlocked: false);
        }
    }

    // Real's insert-range test: RangeI-N, instant, on the first key above the
    // one being written — the anchor whose range the new key lands in — or on
    // the infinity anchor past the last key; then the X on the new key itself,
    // which waits for a session that looked for this one key and found its row
    // going (probed 2026-12-25 against SQL Server 2025). A key written into a gap this
    // session itself range-locks splits that gap, so the new key takes
    // RangeX-X to keep the lower half fenced, as real's does (probed
    // 2026-09-28 against SQL Server 2025: a HOLDLOCK MERGE's insert). A key a
    // transaction still open took away stands there yet, as real's ghost does,
    // with the range its reader locked: without it a SERIALIZABLE transaction
    // that read the least key and deleted it let a lesser one in behind it
    // (probed 2026-12-29 against SQL Server 2025).
    private void TestGapLock(HeapTable table, KeyLockGroup group, SqlValueKey key, KeyGapTest test)
    {
        var next = HeapSeekCache.For(table.Heap).NextKeyAbove(table.Heap, table.StoredColumns, table.Heap, group.Ordinals, group.Commons, key);
        test.NoteLanding(group, key, next);
        if (group.Find(key) is { } own)
            _ = this.TestKeyLock(table, own, LockMode.Exclusive, skipIfBlocked: false);
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        var splits = false;
        while (group.NearestGhost(key, next, manager) is { } ghost)
        {
            var waits = manager.HasIncompatibleHolderOtherThan(ghost, LockMode.RangeInsertNull, connection.LockOwner);
            TestRange(ghost);
            // Another may stand past one whose transaction was waited out.
            if (!waits)
                break;
        }
        if (group.Find(next) is { } resource)
        {
            if (this.IsAheadOfAGhost(table, group, key, next, resource))
                splits |= manager.HoldsRangeMode(resource, connection.LockOwner);
            else
                TestRange(resource);
        }
        if (!splits)
            return;
        var split = group.GetOrCreate(key);
        if (!manager.IsHeldBy(split, LockMode.RangeExclusiveExclusive, connection.LockOwner))
            this.AcquireTransactionLock(split, LockMode.RangeExclusiveExclusive);

        void TestRange(LockResource above)
        {
            _ = this.TestKeyLock(table, above, LockMode.RangeInsertNull, skipIfBlocked: false);
            splits |= manager.HoldsRangeMode(above, connection.LockOwner);
        }
    }

    // Whether a key a transaction still open took its row off stands between
    // `key` and `next`, on which another session holds the range `above`: the
    // gap that covers then begins at that key, as at real's ghost, so a table
    // deleted and loaded again goes on beside a range at its end (probed
    // 2026-12-29 against SQL Server 2025). Not where the range's holder took
    // the key: its read since then passed the place, and locked `next` for it.
    private bool IsAheadOfAGhost(HeapTable table, KeyLockGroup group, SqlValueKey key, SqlValueKey? next, LockResource above)
    {
        var manager = this.Connection.Simulation.LockManager;
        if (!table.HoldsSupersededRows || !manager.HasIncompatibleHolderOtherThan(above, LockMode.RangeInsertNull, this.Connection.LockOwner))
            return false;
        var ahead = false;
        foreach (var (owner, images) in table.SupersededKeyImages)
        {
            var own = ReferenceEquals(owner, this.Connection.LockOwner);
            if (!TookOneBetween(images, own))
                continue;
            if (!own && manager.HoldsRangeMode(above, owner))
                return false;
            ahead = true;
        }
        return ahead;

        // One of the key itself is filled by the session that took it.
        bool TookOneBetween(ConcurrentDictionary<(int PageIndex, int SlotIndex), SupersededRow> images, bool own)
        {
            foreach (var (_, superseded) in images)
            {
                foreach (var image in superseded)
                {
                    if (group.ReadKey(image) is var gone && HeapSeekCache.CompareKeys(gone, key) is var past && (past > 0 || (past == 0 && own))
                        && (next is not { } end || HeapSeekCache.CompareKeys(gone, end) < 0))
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Blocks the caller until no other session's key lock fences the gap a
    /// new row <paramref name="image"/> lands in, on any index. Runs on every
    /// writer whatever its own isolation level — a range lock's whole purpose
    /// is to fence writers that know nothing about it — and mirrors real's
    /// RangeI-N: an instant-duration mode on the next key, taken only to test
    /// the gap and released the moment it is granted, so it never shows up in
    /// a lock snapshot taken after the write.
    /// <para>
    /// Costs nothing when no key lock is held anywhere on the table (the
    /// <see cref="HeapTable.ActiveKeyRangeLocks"/> read).
    /// </para>
    /// <para>
    /// The answer, null when no key lock was held, is for
    /// <see cref="KeyGapTest.StillOpen"/> to ask of again as the row is written.
    /// </para>
    /// </summary>
    /// <exception cref="SimulatedSqlException">
    /// Msg 1222 on lock timeout, Msg 1205 when waiting would close a cycle.
    /// </exception>
    public KeyGapTest? ProbeKeyLocksForInsert(HeapTable table, ReadOnlySpan<byte> image)
    {
        if (Volatile.Read(ref table.ActiveKeyRangeLocks) == 0)
            return null;
        var test = new KeyGapTest(table);
        var row = image.ToArray();
        foreach (var (_, group) in table.KeyLockGroups)
        {
            if (Volatile.Read(ref group.Holds) == 0)
                continue;
            test.Note(group);
            this.TestGapLock(table, group, group.ReadKey(row), test);
        }
        return test;
    }

    /// <summary>
    /// The rewrite site's half of an UPDATE's key-lock tests, called with the
    /// row at <paramref name="pageIndex"/> / <paramref name="slotIndex"/> still
    /// holding its old image, once the new one is known: a nonclustered index whose row the update touches — its key
    /// moves, or a column it carries changes — has its old key's lock tested,
    /// and any index whose key moves has the gap the new key lands in tested,
    /// since a row moving into a fenced gap is a phantom its old image can't
    /// reveal. An update touching no column of an index takes nothing there,
    /// as on real (probed 2026-09-28 against SQL Server 2025). Its answer is
    /// <see cref="ProbeKeyLocksForInsert"/>'s.
    /// </summary>
    public KeyGapTest? ProbeKeyLocksForUpdate(HeapTable table, int pageIndex, int slotIndex, byte[] newImage)
    {
        if (Volatile.Read(ref table.ActiveKeyRangeLocks) == 0)
            return null;
        var test = new KeyGapTest(table);
        if (table.Heap.ReadSlotBytes(pageIndex, slotIndex) is not { } oldImage)
            return test;
        foreach (var (_, group) in table.KeyLockGroups)
        {
            if (Volatile.Read(ref group.Holds) == 0)
                continue;
            test.Note(group);
            var (oldKey, newKey) = (group.ReadKey(oldImage), group.ReadKey(newImage));
            var moved = !oldKey.Equals(newKey);
            if (!group.IsRowGroup && (moved || group.RowChanges(oldImage, newImage)))
            {
                test.NoteLeaving(group, oldKey);
                if (group.Find(oldKey) is { } held)
                    _ = this.TestKeyLock(table, held, LockMode.Exclusive, skipIfBlocked: false);
            }
            if (moved)
                this.TestGapLock(table, group, newKey, test);
        }
        return test;
    }

    /// <summary>
    /// A DELETE's test of the nonclustered keys it takes away, once more after
    /// the one its row lock made (<see cref="AcquireRowLockTxScoped"/>), for
    /// the row at <paramref name="pageIndex"/> / <paramref name="slotIndex"/>.
    /// Its answer is <see cref="ProbeKeyLocksForInsert"/>'s.
    /// </summary>
    public KeyGapTest? ProbeKeyLocksForDelete(HeapTable table, int pageIndex, int slotIndex)
    {
        if (Volatile.Read(ref table.ActiveKeyRangeLocks) == 0)
            return null;
        var test = new KeyGapTest(table);
        var image = table.Heap.ReadSlotBytes(pageIndex, slotIndex);
        foreach (var (_, group) in table.KeyLockGroups)
        {
            if (Volatile.Read(ref group.Holds) == 0)
                continue;
            test.Note(group);
            if (group.IsRowGroup || image is null)
                continue;
            var key = group.ReadKey(image);
            test.NoteLeaving(group, key);
            if (group.Find(key) is { } held)
                _ = this.TestKeyLock(table, held, LockMode.Exclusive, skipIfBlocked: false);
        }
        return test;
    }

    /// <summary>
    /// Whether a write may go ahead on <paramref name="test"/>, asked under the
    /// heap's latch (<see cref="KeyGapTest.StillOpen"/>).
    /// </summary>
    public bool GapsStillOpen(HeapTable table, KeyGapTest? test) =>
        KeyGapTest.StillOpen(test, table, this.Connection.Simulation.LockManager, this.Connection.LockOwner);

    /// <summary>
    /// Wraps <paramref name="table"/>'s row enumeration with per-row
    /// conflict checks driven by <paramref name="plan"/>. Each yielded
    /// row's RID flows through <see cref="TouchRowForRead"/>; READPAST-
    /// blocked rows are silently skipped. <paramref name="batch"/> is the
    /// executing one: a SELECT's FROM source holds a
    /// <see cref="LockCheckedScanRows"/> that calls here per execution, since
    /// a cached plan is replayed by other sessions.
    /// </summary>
    public static IEnumerable<byte[]> WrapWithRowConflictChecks(HeapTable table, BatchContext batch, DataLockPlan plan)
    {
        // Reaching here means nothing narrowed the source to an index seek, so
        // a SERIALIZABLE reader is about to scan the whole table and its
        // phantom fence has to be the whole key space. Deliberately inside the
        // iterator body: the seek decision is made after the FROM source is
        // built, and a seeked source is a different enumerable that never runs
        // this one.
        // A key another session's uncommitted delete took away is waited out
        // first, as a seek waits before fencing: fencing first held the next
        // key's range through the wait, which that session's reinsert of the
        // key then waited on — a deadlock real never meets.
        var snapshotXid = batch.ResolveSnapshotXidForRead(table, plan);
        // A clustered table read in its key's order meets such keys as it
        // reaches them, unless it locks each key as it goes.
        var inPlace = snapshotXid is null && !plan.NoLockReader && !plan.SkipBlockedRows && plan.SerializableRangeMode is null && ClusteredScan.KeyOrdinals(table) is not null;
        var firstPage = FirstPageToRead(table);
        // A write's walk keeps rows as it goes, so it meets a delete in flight
        // where the row was, the rows before it kept by then.
        if (snapshotXid is null && !plan.NoLockReader && !plan.SkipBlockedRows && !inPlace && plan.Target is null)
            batch.AwaitUncommittedDeletes(table);
        batch.EnsureSerializableTableLock(table, plan, asScanned: true);
        var io = batch.Connection.StatementIo?.Touch(table);
        _ = io?.ScanCount += 1;
        var lastPage = -1;
        // Null unless the statement reads a row locator (see RowLocator) or
        // writes the rows.
        var addresses = plan.WriteTargetAddresses ?? batch.CurrentStatement.RowAddresses;
        // A write in flight may delete and reinsert a key the scan has yet to
        // reach, the row landing at an address the heap's walk already passed:
        // the scan follows the key order then, keys in hand, even over a heap
        // whose own order is the key's.
        // A SERIALIZABLE scan locking its keys as it goes reads them in hand
        // too, to find the ones inserted ahead of it.
        // Read ahead of the count of writers: a delete is then one still open,
        // or one the heap has changed by since, or over with its key put back.
        var changed = Volatile.Read(ref table.Heap.RowsChanged);
        var orderGeneration = inPlace ? table.Heap.JournaledGeneration() : Volatile.Read(ref table.Heap.MutationGeneration);
        var followKeys = !plan.NoLockReader && !plan.SkipBlockedRows
            && (Volatile.Read(ref table.ActiveDataWriters) != 0 || Volatile.Read(ref table.ActiveUpdateLocks) != 0 || table.HoldsSupersededRows
                || plan.Fence is { LocksAsScanned: true });
        // A heap in its key's order is walked until a row is deleted or leaves
        // its place (StillWalksInKeyOrder); a key taken away before the walk
        // began is one it wouldn't meet.
        if (inPlace && (table.HoldsSupersededRows || ClusteredScan.Order(table, out _) is not null))
        {
            foreach (var row in Selection.ReadScan(table, batch, plan))
                yield return row;
            yield break;
        }
        // A clustered table scans in its key's order (see ClusteredScan).
        if (snapshotXid is null && !inPlace && batch.LockingScanOrder(table, out var orderKeys, out var placed, followKeys) is { } clusteredOrder)
        {
            foreach (var row in ScanInKeyOrder(table, batch, plan, clusteredOrder, orderKeys ?? [], orderGeneration, io, addresses, placed))
                yield return row;
            yield break;
        }
        var heap = table.Heap;
        if (snapshotXid is { } sx)
        {
            foreach (var resolved in SnapshotRowsInKeyOrder(table, batch, sx, io, addresses))
                yield return resolved;
        }
        else
        {
            // A read that waits meets the slots deleted since it began, whose
            // deletes may yet roll back.
            var waits = !plan.NoLockReader && !plan.SkipBlockedRows;
            var reach = new Heap.WalkReach();
            using var rows = heap.EnumerateRowsAndDeletes(firstPage, reach).GetEnumerator();
            // Rows read early by key after the row the scan waited on was
            // deleted under it, which the walk then passes over.
            HashSet<(int, int)>? followed = null;
            // A heap already in its clustered key's order walks the heap; once
            // the statement has waited on its client while the table changed,
            // it reads on in key order instead (see ScanInKeyOrder).
            var statement = batch.CurrentStatement;
            var suspensions = statement.Suspensions;
            byte[]? lastRead = null;
            List<(int Page, int Slot)>? keptChanged = null;
            // Where the heap ended as the walk began: a row past there came in
            // since, as any may have that took the room of rows deleted before.
            var end = (Page: heap.Pages.Count - 1, Slot: heap.Pages.Count == 0 ? 0 : heap.Pages[^1].SlotCount);
            var refills = heap.HasReclaimablePages;
            var walked = 0;
            // The rows another request of the statement's transaction deleted
            // since it began, read where the walk passes their addresses, and
            // the address the walk read last.
            List<((int Page, int Slot) Address, byte[] Image)>? ownDeletes = null;
            var nextOwnDelete = 0;
            var lastAddress = (-1, -1);
            var ownWrites = new OwnWriteView(batch, table);
            while (true)
            {
                if (!inPlace && statement.Suspensions != suspensions)
                {
                    suspensions = statement.Suspensions;
                    if (Volatile.Read(ref heap.MutationGeneration) is var now && now != orderGeneration
                        && ClusteredScan.ServesKeyedOrder(table) && KeyLockGroup.RowGroupOf(table) is { } rowGroup)
                    {
                        SqlValueKey? lastKey = lastRead is null ? null : rowGroup.ReadKey(lastRead);
                        var (order, keys) = KeysAhead(table, rowGroup, lastKey, batch.OwnWritesOf(table), address => address.CompareTo(lastAddress) <= 0 && reach.Covers(address));
                        foreach (var row in ScanInKeyOrder(table, batch, plan, order, keys, now, io, addresses))
                            yield return row;
                        yield break;
                    }
                    ownDeletes = batch.OwnDeletesPast(table, lastAddress);
                    nextOwnDelete = 0;
                }
                // Read just ahead of the row, so a write since — one a wait in
                // the probe below outlasted — shows as a moved sequence.
                var sequence = heap.WriteSequence;
                var more = rows.MoveNext();
                var (pageIndex, slotIndex, bytes) = more ? rows.Current : (int.MaxValue, int.MaxValue, null);
                if (ownDeletes is not null)
                {
                    for (; nextOwnDelete < ownDeletes.Count && ownDeletes[nextOwnDelete].Address.CompareTo((pageIndex, slotIndex)) < 0; nextOwnDelete++)
                    {
                        var ((deletedPage, deletedSlot), image) = ownDeletes[nextOwnDelete];
                        if (!batch.TouchRowForRead(table, deletedPage, deletedSlot, plan))
                            continue;
                        io?.Enter(deletedPage, ref lastPage);
                        addresses?.Record(image, deletedPage, deletedSlot);
                        lastRead = image;
                        yield return image;
                    }
                }
                // Past the last row, or over one gone; a row there is asked for
                // once it is read.
                if (inPlace && bytes is null && (!StillWalksInKeyOrder(table, ref orderGeneration, ref changed) || (more && batch.MayComeBack(table, (pageIndex, slotIndex)))))
                {
                    foreach (var row in Selection.ReadScan(table, batch, plan, lastRead is null ? null : (lastRead, lastAddress), reach, keptChanged))
                        yield return row;
                    yield break;
                }
                if (!more)
                    break;
                if (!inPlace)
                    lastAddress = (pageIndex, slotIndex);
                if (followed is not null && followed.Contains((pageIndex, slotIndex)))
                    continue;
                // Deleted since the scan waited the deletes in flight out, or
                // long before: read by its key below should its delete be one
                // still to settle.
                if (bytes is null && !(waits && batch.MayComeBack(table, (pageIndex, slotIndex))))
                    continue;
                if (bytes is not null && ownWrites.TryRead(batch, table, (pageIndex, slotIndex), out var found))
                {
                    if (found is null || !batch.TouchRowForRead(table, pageIndex, slotIndex, plan))
                        continue;
                    io?.Enter(pageIndex, ref lastPage);
                    addresses?.Record(found, pageIndex, slotIndex);
                    (lastRead, lastAddress) = (found, (pageIndex, slotIndex));
                    yield return found;
                    continue;
                }
                io?.Enter(pageIndex, ref lastPage);
                if (bytes is not null && !batch.TouchRowForRead(table, pageIndex, slotIndex, plan))
                    continue;
                // A wait on the row's writer can outlast the image read before
                // it: when anything wrote the heap since, read the row as it
                // stands — gone if the write deleted it, when the rows now
                // carrying its key are read in its place — as real's read
                // after the wait does.
                if (bytes is null || heap.WriteSequence != sequence)
                {
                    if (bytes is null || heap.ReadLiveRow(pageIndex, slotIndex) is not { } read
                        || batch.SettleReadCommitted(table, pageIndex, slotIndex, plan, read, sequence) is not { } current)
                    {
                        if (inPlace)
                        {
                            foreach (var row in Selection.ReadScan(table, batch, plan, lastRead is null ? null : (lastRead, lastAddress), reach, keptChanged))
                                yield return row;
                            yield break;
                        }
                        if (batch.RowsOfDeletedKey(table, pageIndex, slotIndex, plan, null, bytes, out var movedKey) is { } moved)
                        {
                            // A row read in the key's place can be deleted in
                            // turn before its lock is had: the key is followed
                            // on from it.
                            var pending = new Stack<(int Page, int Slot)>(moved.AsEnumerable().Reverse());
                            for (var hops = 0; pending.TryPop(out var at);)
                            {
                                // One the walk covers itself is its own to read, or
                                // was already: a key deleted and put back that then
                                // came back where it was.
                                if (at.CompareTo((pageIndex, slotIndex)) < 0 && reach.Covers(at))
                                    continue;
                                if (!(followed ??= []).Add(at) || !batch.TouchRowForRead(table, at.Page, at.Slot, plan))
                                    continue;
                                if (heap.ReadLiveRow(at.Page, at.Slot) is { } followedRow)
                                {
                                    addresses?.Record(followedRow, at.Page, at.Slot);
                                    lastRead = followedRow;
                                    yield return followedRow;
                                }
                                else if (++hops < Simulation.MaxTargetWalks
                                    && batch.RowsOfDeletedKey(table, at.Page, at.Slot, plan, movedKey, null, out _) is { } next)
                                {
                                    _ = followed.Remove(at);
                                    for (var m = next.Count - 1; m >= 0; m--)
                                        pending.Push(next[m]);
                                }
                            }
                        }
                        continue;
                    }
                    bytes = current;
                }
                if (inPlace)
                {
                    // Every row returned is one in order, so the last says how
                    // far the walk has come: a row that may have come in since
                    // is asked for, and the others now and then and after a
                    // wait on the client, for the rows to come in their places.
                    var cameIn = Volatile.Read(ref heap.MutationGeneration) != orderGeneration && (refills || (pageIndex, slotIndex).CompareTo(end) >= 0);
                    if ((cameIn || ++walked % 64 == 0 || statement.Suspensions != suspensions || Volatile.Read(ref heap.RowsChanged) != changed)
                        && !StillWalksInKeyOrder(table, ref orderGeneration, ref changed))
                    {
                        foreach (var row in Selection.ReadScan(table, batch, plan, lastRead is null ? null : (lastRead, lastAddress), reach, keptChanged))
                            yield return row;
                        yield break;
                    }
                    suspensions = statement.Suspensions;
                }
                addresses?.Record(bytes, pageIndex, slotIndex);
                yield return bytes;
                if (plan.Target is { Lost: true } target)
                {
                    target.Lost = false;
                    if (!inPlace)
                        continue;
                    foreach (var row in Selection.ReadScan(table, batch, plan, lastRead is null ? null : (lastRead, lastAddress), reach, keptChanged))
                        yield return row;
                    yield break;
                }
                if (inPlace)
                {
                    lastAddress = (pageIndex, slotIndex);
                    if (plan.Target is { KeptChanged: true } keeper)
                    {
                        keeper.KeptChanged = false;
                        (keptChanged ??= []).Add(lastAddress);
                    }
                }
                lastRead = bytes;
            }
        }
    }

    /// <summary>
    /// Whether a walk of <paramref name="table"/>'s heap, in its clustered key's
    /// order as of <paramref name="generation"/>, meets every row still after
    /// what has been written since, which the generation then takes in: not once
    /// a row is gone, whose key may be inserted again past the walk or behind
    /// it, or stands under another key; nor in their places once one came in
    /// out of order. <paramref name="changed"/> is
    /// <see cref="Heap.RowsChanged"/> as of all the rewrites and deletes
    /// looked at.
    /// </summary>
    private static bool StillWalksInKeyOrder(HeapTable table, ref long generation, ref long changed)
    {
        var now = Volatile.Read(ref table.Heap.MutationGeneration);
        if (now == generation)
            return true;
        // Read after the generation, and ahead of the journal, so that a change
        // landing in between is one the next look finds.
        var counted = Volatile.Read(ref table.Heap.RowsChanged);
        if (counted == changed)
        {
            generation = now;
            return ClusteredScan.Order(table, out _) is null;
        }
        if (table.Heap.SnapshotSeekJournalSince(generation, out var current) is not { } writes)
            return false;
        ClusteredScan.SeekPlaces? places = null;
        foreach (var write in writes)
        {
            if (write.Kind == Heap.SeekJournalKind.Delete
                || (write.Kind == Heap.SeekJournalKind.Update && (places ??= new(table, [], thenClustered: true)).Compare(places.Of(write.OldImage!), places.Of(write.NewImage!)) != 0))
            {
                return false;
            }
        }
        (generation, changed) = (current, counted);
        return ClusteredScan.Order(table, out _) is null;
    }

    /// <summary>
    /// The rows of <paramref name="table"/> a snapshot at
    /// <paramref name="snapshotXid"/> sees, with their addresses, each noted in
    /// <paramref name="addresses"/> and each page in <paramref name="io"/>.
    /// </summary>
    internal static IEnumerable<(int Page, int Slot, byte[] Bytes)> SnapshotRows(HeapTable table, BatchContext batch, long snapshotXid, IoTableCounts? io = null, RowAddressMap? addresses = null)
    {
        // A deleted slot comes through too: the snapshot may predate the
        // delete. Each slot resolves once, against the chain as it stood
        // with the slot, so a write landing mid-scan neither hides a row
        // nor shows it twice. A row another request of the transaction
        // wrote while the statement waited on its client reads as the
        // statement found it, as a locking read's does.
        var heap = table.Heap;
        var lastPage = -1;
        var ownWrites = new OwnWriteView(batch, table);
        foreach (var (pageIndex, slotIndex, read, sequence) in heap.EnumerateSlots())
        {
            io?.Enter(pageIndex, ref lastPage);
            var resolved = ownWrites.TryRead(batch, table, (pageIndex, slotIndex), out var found)
                ? found
                : Storage.VersionStore.ReadSnapshotSlot(table, (pageIndex, slotIndex), read, sequence, snapshotXid, batch.Connection.LockOwner);
            if (resolved is null)
                continue;
            addresses?.Record(resolved, pageIndex, slotIndex);
            yield return (pageIndex, slotIndex, resolved);
        }
        // A chain whose address the heap no longer has — its page trimmed
        // or truncated away — may still hold a version the snapshot
        // predates.
        foreach (var (address, chain) in heap.RowVersions)
        {
            if (heap.TryReadSlot(address.PageIndex, address.SlotIndex, out _, out _))
                continue;
            var resolved = ownWrites.TryRead(batch, table, (address.PageIndex, address.SlotIndex), out var found)
                ? found
                : Storage.VersionStore.ResolveTombstonedSlotForSnapshot(table, chain, snapshotXid, batch.Connection.LockOwner);
            if (resolved is null)
                continue;
            addresses?.Record(resolved, address.PageIndex, address.SlotIndex);
            yield return (address.PageIndex, address.SlotIndex, resolved);
        }
    }

    /// <summary>
    /// <see cref="SnapshotRows"/> as a scan returns them: in the clustered
    /// key's order, as real's scan of the index does under row versioning too
    /// (probed 2026-12-28 against SQL Server 2025). A row the snapshot sees
    /// under another key than it stands at, or that is gone since, comes where
    /// its version's key goes.
    /// </summary>
    private static IEnumerable<byte[]> SnapshotRowsInKeyOrder(HeapTable table, BatchContext batch, long snapshotXid, IoTableCounts? io, RowAddressMap? addresses)
    {
        if (ClusteredScan.KeyOrdinals(table) is null)
        {
            foreach (var (_, _, resolved) in SnapshotRows(table, batch, snapshotXid, io, addresses))
                yield return resolved;
            yield break;
        }

        var places = new ClusteredScan.SeekPlaces(table, [], thenClustered: true);
        if (!TryListSnapshot(table, batch, snapshotXid, places, out var order, out var elsewhere))
        {
            // Another session wrote the table meanwhile: the sweep finds every
            // row the snapshot sees, and they are sorted.
            List<(SqlValue[] Place, (int Page, int Slot) Address, byte[] Row)> swept = [];
            foreach (var (page, slot, resolved) in SnapshotRows(table, batch, snapshotXid, io))
                swept.Add((places.Of(resolved), (page, slot), resolved));
            swept.Sort(ByPlace);
            foreach (var (_, address, row) in swept)
                yield return Recorded(row, address);
            yield break;
        }
        if (order is null)
        {
            foreach (var (_, _, resolved) in SnapshotRows(table, batch, snapshotXid, io, addresses))
                yield return resolved;
            yield break;
        }

        elsewhere.Sort(ByPlace);
        var ownWrites = new OwnWriteView(batch, table);
        var reader = batch.Connection.LockOwner;
        // Grown as the rows are read, or a TOP (1) of a large table pays for all of it.
        var read = new HashSet<(int Page, int Slot)>(elsewhere.Count);
        foreach (var (_, address, _) in elsewhere)
            _ = read.Add(address);
        var next = 0;
        var lastPage = -1;
        foreach (var address in order)
        {
            if (!read.Add(address))
                continue;
            io?.Enter(address.Page, ref lastPage);
            var row = ownWrites.TryRead(batch, table, address, out var found) ? found : Storage.VersionStore.RowAt(table, address, snapshotXid, reader);
            if (row is null)
                continue;
            if (next < elsewhere.Count)
            {
                var place = places.Of(row);
                for (; next < elsewhere.Count && places.Compare(elsewhere[next].Place, place) <= 0; next++)
                    yield return Recorded(elsewhere[next].Row, elsewhere[next].Address);
            }
            yield return Recorded(row, address);
        }
        for (; next < elsewhere.Count; next++)
            yield return Recorded(elsewhere[next].Row, elsewhere[next].Address);

        int ByPlace((SqlValue[] Place, (int Page, int Slot) Address, byte[] Row) x, (SqlValue[] Place, (int Page, int Slot) Address, byte[] Row) y) =>
            places.Compare(x.Place, y.Place) is not 0 and var byPlace ? byPlace : x.Address.CompareTo(y.Address);

        byte[] Recorded(byte[] row, (int Page, int Slot) address)
        {
            addresses?.Record(row, address.Page, address.Slot);
            return row;
        }
    }

    /// <summary>
    /// The rows a snapshot sees, listed at one moment: those standing, by
    /// address in key order — <paramref name="order"/>, null where the heap is
    /// in that order and nothing is <paramref name="elsewhere"/> — and those
    /// that stood under another key, or are gone. False when the table was
    /// written meanwhile: a delete seen in flight by the one and rolled back
    /// before the other would be in neither.
    /// </summary>
    private static bool TryListSnapshot(
        HeapTable table, BatchContext batch, long snapshotXid, ClusteredScan.SeekPlaces places,
        out List<(int Page, int Slot)>? order, out List<(SqlValue[] Place, (int Page, int Slot) Address, byte[] Row)> elsewhere)
    {
        var heap = table.Heap;
        var generation = Volatile.Read(ref heap.MutationGeneration);
        elsewhere = [];
        var keyed = 0UL;
        foreach (var ordinal in places.Ordinals)
            keyed |= RowDecoder.ColumnBit(ordinal);
        if ((Volatile.Read(ref heap.VersionsChangedColumns) & keyed) != 0)
        {
            var reader = batch.Connection.LockOwner;
            var ownWrites = new OwnWriteView(batch, table);
            foreach (var (address, chain) in heap.RowVersions)
            {
                if ((Volatile.Read(ref chain.ChangedColumns) & keyed) == 0)
                    continue;
                var rid = (address.PageIndex, address.SlotIndex);
                var noted = ownWrites.TryRead(batch, table, rid, out var found);
                if (!noted && chain.Read(heap).StandsFor(snapshotXid))
                    continue;
                _ = heap.TryReadSlot(rid.PageIndex, rid.SlotIndex, out var standing, out var sequence);
                var seen = noted ? found : Storage.VersionStore.ReadSnapshotSlot(table, rid, standing, sequence, snapshotXid, reader);
                if (seen is null || ReferenceEquals(seen, standing))
                    continue;
                var place = places.Of(seen);
                if (standing is null || places.Compare(place, places.Of(standing)) != 0)
                    elsewhere.Add((place, rid, seen));
            }
        }
        order = ClusteredScan.Order(table, out _, keyed: elsewhere.Count != 0);
        return (order is not null || elsewhere.Count == 0) && Volatile.Read(ref heap.MutationGeneration) == generation;
    }

    /// <summary>
    /// <see cref="WrapWithRowConflictChecks"/>'s scan of a clustered table in
    /// its key's <paramref name="clusteredOrder"/>, <paramref name="orderKeys"/> naming each
    /// address's key at the same index when they come with it. A statement
    /// sending its rows as its client reads them may wait on the client
    /// between two of them while other requests write the table: once it has,
    /// and the table changed meanwhile, the scan reads on from the key it
    /// stopped at as the keys stand now, as real's scan of the index does, so
    /// a key inserted ahead of it is read and one deleted ahead isn't (probed
    /// 2026-10-08 against SQL Server 2025, another session's writes and
    /// another MARS request's alike, at every locking level). A row found under
    /// another key than the order's — its writer moved it, or
    /// rolled the move back — is read where that key stands when that is
    /// further along, and <paramref name="placed"/> says the order holds rows
    /// at keys a move in flight took them off (<see cref="PlaceInFlightDeletes"/>).
    /// </summary>
    private static IEnumerable<byte[]> ScanInKeyOrder(
        HeapTable table, BatchContext batch, DataLockPlan plan, List<(int Page, int Slot)> clusteredOrder, List<SqlValueKey> orderKeys,
        long orderGeneration, IoTableCounts? io, RowAddressMap? addresses, bool placed = false)
    {
        var lastPage = -1;
        var seen = new HashSet<(int, int)>();
        // Rows read in the key's place when the key's row was deleted
        // under the scan, read before the scan moves on.
        var followed = new Stack<((int Page, int Slot) Address, SqlValueKey? Key)>();
        // A SERIALIZABLE scan locking its keys as it reaches them (see
        // EnsureSerializableTableLock) reads the keys inserted ahead of it
        // since it read its order, as real's scan meets them in the index.
        var scanned = batch.ScanFencedGroup(table, plan, orderKeys.Count == clusteredOrder.Count);
        SqlValueKey? lastKey = null;
        // The key a locking scan last asked for the rows of once it held it.
        SqlValueKey? gathered = null;
        // The keys ahead are read again after a wait on the client, which
        // the statement's suspensions count.
        var statement = batch.CurrentStatement;
        var suspensions = statement.Suspensions;
        var rowGroup = scanned is null && orderKeys.Count == clusteredOrder.Count ? KeyLockGroup.RowGroupOf(table) : null;
        var keyedBy = scanned ?? rowGroup;
        // Whether the order's lists are this scan's own to add to.
        var ownsOrder = false;
        var ownWrites = new OwnWriteView(batch, table);
        for (var position = 0; ; position++)
        {
            if (rowGroup is not null && statement.Suspensions != suspensions && followed.Count == 0)
            {
                suspensions = statement.Suspensions;
                if (Volatile.Read(ref table.Heap.MutationGeneration) is var now && now != orderGeneration)
                {
                    orderGeneration = now;
                    (clusteredOrder, orderKeys) = KeysAhead(table, rowGroup, lastKey, batch.OwnWritesOf(table), seen.Contains);
                    ownsOrder = true;
                    position = 0;
                }
            }
            if (position < clusteredOrder.Count)
                followed.Push((clusteredOrder[position], orderKeys.Count == clusteredOrder.Count ? orderKeys[position] : null));
            else if (scanned is null || !PushArrivals(followed, batch.WithoutOwnWrites(table, batch.FenceScanEnd(table, scanned, plan, lastKey)), seen))
                break;
            while (followed.TryPop(out var next))
            {
                var ((pageIndex, slotIndex), key) = next;
                if (!seen.Add((pageIndex, slotIndex)))
                    continue;
                // Deleted since the order was taken, or by the writer the
                // row's lock waited out — a write that may put the key back
                // at another address, as a DELETE and INSERT of one key in a
                // transaction does, or here again, as its rollback does.
                // Real's scan meets the key under its writer's X, waits,
                // and reads what the key holds then.
                // A row another request of the statement's transaction wrote
                // since the statement began reads as the statement found it.
                var noted = ownWrites.TryRead(batch, table, (pageIndex, slotIndex), out var bytes);
                // Listed at a key a move in flight took the row off: the move is
                // waited out before anything is locked, since the row's lock
                // and its key's are the new key's, which the mover may yet
                // move it off again.
                while (placed && !noted && table.Heap.ReadLiveRow(pageIndex, slotIndex) is { } inFlight && MovedOff(inFlight, out _)
                    && batch.AwaitRowRewriter(table, (pageIndex, slotIndex), plan.RowMode ?? LockMode.Shared))
                {
                }
                if (noted ? bytes is not null : !table.Heap.IsSlotTombstoned(pageIndex, slotIndex))
                {
                    var sequence = table.Heap.WriteSequence;
                    if (!batch.TouchRowForRead(table, pageIndex, slotIndex, plan))
                        continue;
                    // Its key locked, the row's range below it is the
                    // scan's: a key inserted there since the order was read
                    // is read first.
                    if (scanned is not null && key is { } reached && Volatile.Read(ref table.Heap.MutationGeneration) != orderGeneration)
                    {
                        followed.Push(next);
                        if (PushArrivals(followed, batch.WithoutOwnWrites(table, batch.SettledKeysBetween(table, scanned, scanned.Commons, lastKey, false, reached, false, plan.SerializableRangeMode!.Value)), seen))
                        {
                            _ = seen.Remove((pageIndex, slotIndex));
                            continue;
                        }
                        _ = followed.Pop();
                    }
                    if (!noted && table.Heap.ReadLiveRow(pageIndex, slotIndex) is { } read)
                        bytes = batch.SettleReadCommitted(table, pageIndex, slotIndex, plan, read, sequence);
                }
                if (bytes is null)
                {
                    if (noted)
                        continue;
                    if (batch.RowsOfDeletedKey(table, pageIndex, slotIndex, plan, key, null, out var movedKey) is { } moved)
                    {
                        _ = seen.Remove((pageIndex, slotIndex));
                        for (var m = moved.Count - 1; m >= 0; m--)
                            followed.Push((moved[m], movedKey));
                    }
                    continue;
                }
                // The row as read stands under another key than the one the
                // order lists it at. Judged by the image read, since the row may
                // be another session's to move again by now.
                if (!noted && (placed || Volatile.Read(ref table.Heap.MutationGeneration) != orderGeneration) && MovedOff(bytes, out var carried))
                {
                    // A SERIALIZABLE scan, whose rows an ORDER BY may rely on,
                    // finds it among the keys arrived ahead of it.
                    if (scanned is not null)
                    {
                        _ = seen.Remove((pageIndex, slotIndex));
                        continue;
                    }
                    // Any other lists it at its own key, when that is further
                    // along, and else reads it here: the scan promises no order,
                    // and may have passed that key before the row came to it.
                    if (HeapSeekCache.CompareKeys(carried, key!.Value) > 0)
                    {
                        _ = seen.Remove((pageIndex, slotIndex));
                        if (!ownsOrder)
                            (clusteredOrder, orderKeys, ownsOrder) = ([.. clusteredOrder], [.. orderKeys], true);
                        PlaceKey(clusteredOrder, orderKeys, (pageIndex, slotIndex), carried);
                        continue;
                    }
                }
                // The row stands under the key, so that is the key locked.
                if (scanned is not null && key is { } locked && Volatile.Read(ref table.Heap.MutationGeneration) != orderGeneration && gathered?.Equals(locked) != true)
                {
                    gathered = locked;
                    var sharing = batch.RowsSharingLockedKey(table, scanned, scanned.Commons, locked, plan.SerializableRangeMode!.Value);
                    var ahead = AnyAhead(sharing, (pageIndex, slotIndex), seen);
                    if (ahead)
                        _ = seen.Remove((pageIndex, slotIndex));
                    _ = PushArrivals(followed, sharing, seen);
                    if (ahead)
                        continue;
                }
                io?.Enter(pageIndex, ref lastPage);
                addresses?.Record(bytes, pageIndex, slotIndex);
                if (key is not null)
                    lastKey = key;
                yield return bytes;

                // Whether an image of the row carries another key than the one
                // the order lists the row at.
                bool MovedOff(byte[] image, out SqlValueKey carried)
                {
                    carried = default;
                    if (key is not { } listed || keyedBy is null)
                        return false;
                    carried = keyedBy.ReadKey(image);
                    return !carried.Equals(listed);
                }
            }
        }
    }

    /// <summary>
    /// The addresses of <paramref name="group"/>'s keys above
    /// <paramref name="after"/> — every key when null — in key order, each
    /// with its key at the same index: where a scan in key order reads on from
    /// as the table stands now. Of a key that rows may share,
    /// <paramref name="after"/>'s own rows come first, save those
    /// <paramref name="read"/> says the scan has read.
    /// </summary>
    /// <remarks>
    /// With <paramref name="own"/>, the rows another request of the running
    /// statement's transaction wrote since it began stand where the statement
    /// found them (<see cref="WithOwnWrites(HeapTable, OwnWriteImages, int[], SqlType[], List{ValueTuple{SqlValueKey?, ValueTuple{int, int}[]}}, SqlValueKey?, bool, SqlValueKey?, bool, bool[])"/>).
    /// </remarks>
    internal static (List<(int Page, int Slot)> Order, List<SqlValueKey> Keys) KeysAhead(
        HeapTable table, KeyLockGroup group, SqlValueKey? after, OwnWriteImages? own, Func<(int Page, int Slot), bool> read)
    {
        List<(int Page, int Slot)> order = [];
        List<SqlValueKey> keys = [];
        var shared = after is not null && ClusteredScan.Key(table) is (_, _, false);
        var ahead = KeysArrivedBetween(table, group, after, null, fromAfter: shared);
        if (own is not null)
            ahead = WithOwnWrites(table, own, group.Ordinals, group.Commons, ahead, after, shared, null, false);
        foreach (var (key, rids) in ahead)
        {
            if (key is not { } named)
                continue;
            foreach (var rid in rids)
            {
                if (shared && named.Equals(after!.Value) && read(rid))
                    continue;
                order.Add(rid);
                keys.Add(named);
            }
        }
        return (order, keys);
    }

    /// <summary>
    /// The group a SERIALIZABLE scan locks the keys of as it reaches them
    /// (<see cref="PhantomFenceState.LocksAsScanned"/>), or null for any other
    /// read. A scan whose order doesn't come with its keys can't find the keys
    /// inserted ahead of it, so it locks the whole key space as it begins.
    /// </summary>
    private KeyLockGroup? ScanFencedGroup(HeapTable table, in DataLockPlan plan, bool keyed)
    {
        if (plan.Fence is not { LocksAsScanned: true, FencedGroup: { } group })
            return null;
        if (keyed)
            return group;
        List<KeyFenceInterval> everything = [KeyFenceInterval.Everything];
        this.AcquireKeyFence(table, group, group.Commons, everything, plan.SerializableRangeMode!.Value, KeyFenceKind.Read, lookupRows: false);
        return null;
    }

    /// <summary>
    /// Pushes the rows of the <paramref name="arrivals"/> a SERIALIZABLE scan
    /// found (<see cref="KeysArrivedBetween"/>) onto its stack of rows to read
    /// next, the lowest key on top; whether there were any it hadn't
    /// <paramref name="seen"/>, one it had being no reason to look again.
    /// </summary>
    private static bool PushArrivals(
        Stack<((int Page, int Slot) Address, SqlValueKey? Key)> followed, List<(SqlValueKey? Key, (int Page, int Slot)[] Rids)> arrivals, HashSet<(int, int)> seen)
    {
        var any = false;
        for (var a = arrivals.Count - 1; a >= 0; a--)
        {
            var (key, rids) = arrivals[a];
            for (var r = rids.Length - 1; r >= 0; r--)
            {
                if (seen.Contains(rids[r]))
                    continue;
                followed.Push((rids[r], key));
                any = true;
            }
        }
        return any;
    }

    /// <summary>
    /// A READ COMMITTED read's image of a row it probed (<see cref="TouchRowForRead"/>),
    /// <paramref name="bytes"/> as read after the probe, with the heap's
    /// <see cref="Heap.WriteSequence"/> at <paramref name="sequence"/> before it. The probe holds nothing once it
    /// returns, so a write that took the row between the probe and the read
    /// may be what was read: when the heap moved meanwhile, the row is probed
    /// and read again until nothing wrote between the two, or nobody was given
    /// the row to write, and beside writers that never leave it that long, read
    /// under its S. Two reads that agree
    /// say nothing: two transactions may write the row alike one after the
    /// other, neither committed. A locking read holds its row lock across the
    /// read and is returned as read; null when the row is gone, or a READPAST
    /// read skips it.
    /// </summary>
    internal byte[]? SettleReadCommitted(HeapTable table, int pageIndex, int slotIndex, in DataLockPlan plan, byte[] bytes, int sequence)
    {
        var heap = table.Heap;
        if (plan.RowMode is not null || plan.NoLockReader || heap.WriteSequence == sequence || plan.Target is { Hold: not TargetRowHold.None })
            return bytes;
        for (var attempt = 1; attempt < Simulation.MaxTargetWalks; attempt++)
        {
            var probed = heap.WriteSequence;
            var rowLock = table.RowLocks.TryGetValue((pageIndex, slotIndex), out var known) ? known : null;
            var grants = rowLock is null ? 0 : Volatile.Read(ref rowLock.WriterGrants);
            if (!this.TouchRowForRead(table, pageIndex, slotIndex, plan) || heap.ReadLiveRow(pageIndex, slotIndex) is not { } again)
                return null;
            // A row's lock is there before its first write and goes only once
            // the row is deleted for good.
            if (heap.WriteSequence == probed
                || (rowLock is null
                    ? !table.RowLocks.ContainsKey((pageIndex, slotIndex)) && !heap.IsSlotTombstoned(pageIndex, slotIndex)
                    : Volatile.Read(ref rowLock.WriterHolds) == 0 && Volatile.Read(ref rowLock.WriterGrants) == grants))
            {
                return again;
            }
            // Held by the wait, a write's target stays as it is.
            if (plan.Target is { Hold: not TargetRowHold.None })
                return heap.ReadLiveRow(pageIndex, slotIndex);
        }
        var resource = table.GetOrCreateRowLock(pageIndex, slotIndex);
        var manager = this.Connection.Simulation.LockManager;
        var owner = this.Connection.LockOwner;
        if (!plan.SkipBlockedRows)
            this.AcquireOnTable(table, resource, LockMode.Shared, owner);
        else if (manager.TryAcquire(resource, LockMode.Shared, owner, timeoutMillis: 0) != LockAcquireOutcome.Granted)
            return null;
        try
        {
            return heap.ReadLiveRow(pageIndex, slotIndex);
        }
        finally
        {
            manager.Release(resource, LockMode.Shared, owner);
        }
    }

    /// <summary>
    /// Returns the snapshot Xid governing this read, or <c>null</c> when
    /// the read should use the standard lock-based path (default RC without
    /// RCSI, RR, SERIALIZABLE, etc). Allocates the per-transaction SI Xid
    /// lazily on first call; allocates the per-statement RCSI Xid lazily
    /// on first user-table read inside the statement.
    /// </summary>
    internal long? ResolveSnapshotXidForRead(HeapTable table, in DataLockPlan plan)
    {
        // A write's target reads the live rows, whatever the isolation level,
        // and so does a NOLOCK read, fixing no snapshot (probed 2026-12-25
        // against SQL Server 2025, by a key and by a scan alike), save where the
        // write has said otherwise.
        if (plan.WriteTargetSnapshot is { } written)
            return written;
        if (plan.WriteTargetAddresses is not null || plan.NoLockReader)
            return null;
        // Nor does one whose hint names a level, which reads by that level's
        // rules, save that a versioned one, reading the rows committed as the
        // statement began, fixes the transaction's all the same (probed
        // 2026-12-28 against SQL Server 2025).
        if (plan.LeavesSnapshot)
        {
            if (plan.LockingRead || !this.DatabaseFor(table).ReadCommittedSnapshot)
                return null;
            _ = this.ResolveTableSnapshotXid(table);
            return this.StatementSnapshotXid(this.Connection.Simulation);
        }
        var snapshotXid = this.ResolveTableSnapshotXid(table);
        // A locking read reads the latest committed row under its locks. A
        // SNAPSHOT transaction's snapshot is still fixed by it, as its first
        // data access, which is what a later Msg 3960 judges by.
        if ((plan.LockingRead && !table.IsMemoryOptimized) || snapshotXid is null)
            return null;
        return snapshotXid;
    }

    /// <summary>
    /// Whether a write of <paramref name="table"/> is a <c>SNAPSHOT</c>
    /// transaction's, whose snapshot is then taken if nothing it read has.
    /// </summary>
    internal bool TakesWriteSnapshot(HeapTable table) =>
        this.Connection is { SessionIsolationLevel: System.Data.IsolationLevel.Snapshot, CurrentTransaction: not null } && this.ResolveTableSnapshotXid(table) is not null;

    /// <summary>The snapshot an unhinted read of <paramref name="table"/> reads at, by the session's level and the table's database.</summary>
    private long? ResolveTableSnapshotXid(HeapTable table)
    {
        if (table.IsTableVariable || IsLocalTempName(table.Name))
            return null;

        var connection = this.Connection;
        var isolation = connection.SessionIsolationLevel;
        var simulation = connection.Simulation;

        // A memory-optimized table is always read at a snapshot: the
        // transaction's, taken at its first such read, or the statement's
        // outside one.
        if (table.IsMemoryOptimized && connection.CurrentTransaction is null)
            return this.StatementSnapshotXid(simulation);
        if (isolation == System.Data.IsolationLevel.Snapshot || table.IsMemoryOptimized)
        {
            if (connection.CurrentTransaction is { } tx)
            {
                if (tx.SnapshotXid is null)
                {
                    // Registered before the stamp is read, under one no later
                    // than it: a version sweep running meanwhile either sees
                    // the registration or read its cutoff before this stamp
                    // existed, so it can't drop a version the snapshot reads.
                    var transactionId = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(tx);
                    simulation.ActiveSnapshotTxs[tx.LockOwner] = new ActiveSnapshotRegistration(transactionId, simulation.CurrentTransactionCommitId, connection.Spid);
                    var snapshotXid = simulation.CurrentTransactionCommitId;
                    tx.SnapshotXid = snapshotXid;
                    simulation.ActiveSnapshotTxs[tx.LockOwner] = new ActiveSnapshotRegistration(transactionId, snapshotXid, connection.Spid);
                }
                return tx.SnapshotXid;
            }
            // An autocommit statement under SNAPSHOT is a transaction of its
            // own, its snapshot the statement's.
            return this.StatementSnapshotXid(simulation);
        }

        // RCSI is the *table's* database's flag, not the session's — a session
        // in a non-RCSI database reading a three-part name into an RCSI one
        // reads versioned, and the reverse blocks (probe-confirmed).
        if (isolation == System.Data.IsolationLevel.ReadCommitted && this.DatabaseFor(table).ReadCommittedSnapshot)
            return this.StatementSnapshotXid(simulation);

        return null;
    }

    /// <summary>
    /// The statement's snapshot (<see cref="RcsiStatementSnapshotXid"/>),
    /// taken at its first read that needs one. The session registers it
    /// first (<see cref="SessionToken.StatementSnapshotXid"/>), under a stamp
    /// no later than the one it reads, as a SNAPSHOT transaction registers
    /// its own: the version sweep a concurrent commit runs either sees the
    /// registration or read its cutoff before this stamp existed, so it can't
    /// drop a version the statement reads. Without it a commit landing
    /// mid-read collected the versions of the rows it wrote, and the read saw
    /// their new images beside the old images of rows it had already passed.
    /// </summary>
    private long StatementSnapshotXid(Simulation simulation)
    {
        if (this.RcsiStatementSnapshotXid is { } taken)
            return taken;
        // The session's own token, which the sweep reads and the statement's
        // end clears — a MARS request's statement parks its registration
        // there when another request runs (SimulatedDbConnection.ResumeRequest).
        var session = this.Connection.Session;
        if (Volatile.Read(ref session.StatementSnapshotXid) == long.MaxValue)
            _ = Interlocked.Exchange(ref session.StatementSnapshotXid, simulation.CurrentTransactionCommitId);
        var stamp = simulation.CurrentTransactionCommitId;
        this.RcsiStatementSnapshotXid = stamp;
        return stamp;
    }

    /// <summary>
    /// Reader-side row-touch helper called per row during enumeration.
    /// Based on <paramref name="plan"/>:
    /// <list type="bullet">
    /// <item><see cref="DataLockPlan.NoLockReader"/> — no probe, no acquire (dirty read).</item>
    /// <item><see cref="DataLockPlan.RowMode"/> non-null — acquire that mode
    /// tx-scoped, unless <see cref="DataLockPlan.SkipBlockedRows"/> is set and
    /// another connection already holds the row incompatibly, which is the
    /// <c>UPDLOCK, READPAST</c> / <c>XLOCK, READPAST</c> pair real answers by
    /// leaving the row out of the result (probe-confirmed).</item>
    /// <item>Else (RC probe path) — check for a row-X holder by another
    /// connection. If found and <see cref="DataLockPlan.SkipBlockedRows"/>
    /// is true, return false so the caller skips this row (READPAST).
    /// Otherwise wait for the row by transiently acquiring + releasing
    /// row-S (matches real SQL Server's "wait for committed row" semantic).
    /// A SERIALIZABLE read whose fence may have missed the row's key locks
    /// it first (<see cref="PhantomFenceState.FencedGroup"/>).</item>
    /// </list>
    /// Returns true when the row should be yielded; false on READPAST skip.
    /// </summary>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    public bool TouchRowForRead(HeapTable table, int pageIndex, int slotIndex, in DataLockPlan plan)
    {
        if (plan.NoLockReader)
            return true;
        if (plan.Target is { } target)
            return this.TouchTargetRow(table, pageIndex, slotIndex, target);
        if (plan.Pages is { } pages)
            this.TouchPage(table, pageIndex, slotIndex, pages);
        if (plan.RowMode is { } mode)
        {
            // A SERIALIZABLE UPDLOCK / XLOCK scan locks each key, in its range
            // mode, as it reaches the row (EnsureSerializableTableLock).
            if (plan.Fence is { LocksAsScanned: true, FencedGroup: { } scanned } && !plan.SkipBlockedRows)
            {
                _ = this.AwaitRowRewriter(table, (pageIndex, slotIndex), mode);
                this.HoldFencedRowKey(table, scanned, pageIndex, slotIndex, plan.SerializableRangeMode!.Value);
            }
            // READPAST beside UPDLOCK / XLOCK takes the lock or passes the row,
            // never waiting. The RC path's ActiveDataWriters gate
            // doesn't serve here — it counts row-X grants only, and the holder
            // this pair most often meets is another UPDLOCK reader's row-U.
            if (!plan.SkipBlockedRows)
                this.AcquireRowLockTxScoped(table, pageIndex, slotIndex, mode, byStatement: plan.HeldByStatement);
            else if (!this.TryTakeRow(table, pageIndex, slotIndex, mode, plan.HeldByStatement ? this.TargetReadLocks() : this.Connection.CurrentTransaction?.HeldLocks ?? this.StatementSchemaLocks, countForEscalation: true))
                return false;
            if (plan.SnapshotConflictCheck)
                Storage.VersionStore.CheckSnapshotUpdateConflict(this, table, (pageIndex, slotIndex));
            return true;
        }
        // The key lock comes ahead of the probe: it fences the writers yet to
        // reach the row, and the probe then waits out one that reached it
        // since. One there already is waited out before it, as real's reader
        // waits for the key itself, holding nothing of it: that writer may yet
        // delete the row or move it to another key, which a range held on
        // this one would keep it from (probed 2026-12-24 against SQL Server
        // 2025).
        if (plan.Fence is { FencedGroup: { } fenced } fence && Volatile.Read(ref table.Heap.MutationGeneration) != fence.FencedGeneration)
        {
            if (fence.LocksRows)
            {
                this.AcquireRowLockTxScoped(table, pageIndex, slotIndex, LockMode.Shared);
                return true;
            }
            _ = this.AwaitRowRewriter(table, (pageIndex, slotIndex), LockMode.Shared);
            this.HoldFencedRowKey(table, fenced, pageIndex, slotIndex, plan.SerializableRangeMode!.Value);
        }
        return this.ProbeRowForRead(table, pageIndex, slotIndex, plan);
    }

    /// <summary>
    /// Takes <paramref name="mode"/> on the clustered key the row at
    /// <paramref name="pageIndex"/> / <paramref name="slotIndex"/> carries,
    /// unless the session holds it already — the key of a row a SERIALIZABLE
    /// scan reads that its fence, taken over the keys the table held before,
    /// may have missed (<see cref="PhantomFenceState.FencedGroup"/>).
    /// </summary>
    internal void HoldFencedRowKey(HeapTable table, KeyLockGroup group, int pageIndex, int slotIndex, LockMode mode)
    {
        if (this.EscalatedModeOf(table) is not null)
            return;
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        var session = connection.LockOwner;
        var heap = table.Heap;
        // A key the row is rewritten off while the lock is waited for leaves
        // the lock on a key it no longer carries: lock the one it carries then.
        for (var attempt = 0; attempt < Simulation.MaxTargetWalks; attempt++)
        {
            // A row another request of the statement's transaction wrote since
            // the statement began is read, and keyed, as the statement found it.
            if (this.TryReadOwnWrite(table, (pageIndex, slotIndex), out var found))
            {
                if (found is not null && group.ReadKey(found) is var foundKey && !manager.IsHeldBy(group.GetOrCreate(foundKey), mode, session))
                {
                    this.AcquireTransactionLock(group.GetOrCreate(foundKey), mode, this.NamedNoWait(table));
                    this.CountLocksForEscalation(table, 1, exclusive: LockManager.KeyPartOf(mode) != LockMode.Shared, rowsKeyLocked: group.IsRowGroup, index: group);
                }
                return;
            }
            var generation = Volatile.Read(ref heap.MutationGeneration);
            if (heap.ReadSlotBytes(pageIndex, slotIndex) is not { } image)
                return;
            var key = group.ReadKey(image);
            if (manager.IsHeldBy(group.GetOrCreate(key), mode, session))
                return;
            (int Page, int Slot)[] rids = [(pageIndex, slotIndex)];
            if (this.TakeKeyAnchor(table, group, key, ref rids, generation, mode))
                this.CountLocksForEscalation(table, 1, exclusive: LockManager.KeyPartOf(mode) != LockMode.Shared, rowsKeyLocked: group.IsRowGroup, index: group);
            if (heap.ReadSlotBytes(pageIndex, slotIndex) is not { } locked || group.ReadKey(locked).Equals(key))
                return;
        }
    }

    /// <summary>
    /// Takes <paramref name="mode"/> on <paramref name="key"/>, the key a
    /// walk of <paramref name="group"/> found the row at
    /// <paramref name="pageIndex"/> / <paramref name="slotIndex"/> by, unless the
    /// session holds it already; once the heap has changed since the walk read
    /// its keys (<paramref name="generation"/>), the key the row carries now
    /// instead (<see cref="HoldFencedRowKey"/>).
    /// </summary>
    internal void LockWalkedKey(HeapTable table, KeyLockGroup group, SqlValueKey? key, int pageIndex, int slotIndex, LockMode mode, long generation)
    {
        if (key is not { } walked || Volatile.Read(ref table.Heap.MutationGeneration) != generation)
        {
            this.HoldFencedRowKey(table, group, pageIndex, slotIndex, mode);
            return;
        }
        if (this.EscalatedModeOf(table) is not null)
            return;
        var connection = this.Connection;
        if (connection.Simulation.LockManager.IsHeldBy(group.GetOrCreate(Normalize(group, walked)), mode, connection.LockOwner))
            return;
        (int Page, int Slot)[] rids = [(pageIndex, slotIndex)];
        if (this.TakeKeyAnchor(table, group, walked, ref rids, generation, mode))
            this.CountLocksForEscalation(table, 1, exclusive: LockManager.KeyPartOf(mode) != LockMode.Shared, rowsKeyLocked: group.IsRowGroup, index: group);
        // A write landing during the wait may have moved the row off the key.
        if (Volatile.Read(ref table.Heap.MutationGeneration) != generation)
            this.HoldFencedRowKey(table, group, pageIndex, slotIndex, mode);
    }

    /// <summary>
    /// Waits out the transaction that put the row at <paramref name="pageIndex"/>
    /// / <paramref name="slotIndex"/> under <paramref name="key"/>, for a walk
    /// that reads the row by that alone and had the key's lock already, with
    /// another row of the same key: two in a clustered key that isn't unique
    /// share one here, where real's differ by their uniquifiers.
    /// </summary>
    internal void AwaitKeyInFlight(HeapTable table, KeyLockGroup group, SqlValueKey? key, int pageIndex, int slotIndex, LockMode mode)
    {
        var (manager, session) = (this.Connection.Simulation.LockManager, this.Connection.LockOwner);
        if (key is { } walked && Volatile.Read(ref table.ActiveDataWriters) != 0
            && table.RowLocks.TryGetValue((pageIndex, slotIndex), out var rowLock) && manager.HasIncompatibleHolderOtherThan(rowLock, mode, session)
            && this.IsKeyInFlight(table, group, Normalize(group, walked), (pageIndex, slotIndex), rowLock))
        {
            this.AcquireOnTable(table, rowLock, mode, session);
            manager.Release(rowLock, mode, session);
        }
    }

    /// <summary>
    /// A <c>PAGLOCK</c> read's lock on the page the row at
    /// <paramref name="pageIndex"/> / <paramref name="slotIndex"/> is on, taken
    /// as the read reaches each next page (see <see cref="PagePosition"/>):
    /// held to the transaction's end, or let go as a <c>READ COMMITTED</c> read
    /// moves on, which keeps the page it stands on while it waits on its client.
    /// </summary>
    private void TouchPage(HeapTable table, int pageIndex, int slotIndex, PagePosition pages)
    {
        if (this.EscalatedModeOf(table) is not null)
            return;
        var layout = RealPageLayout.For(table);
        var page = layout.PageOf((pageIndex, slotIndex));
        if (page == pages.Page)
            return;
        pages.Page = page;
        var resource = table.GetOrCreatePageLock(page);
        if (pages.Held)
        {
            if (this.Connection.Simulation.LockManager.IsHeldBy(resource, pages.Mode, this.Connection.LockOwner))
                return;
            this.AwaitRowsOnPage(table, layout, page, pages.Mode);
            this.AcquireTransactionLock(resource, pages.Mode, this.NamedNoWait(table));
            this.CountLocksForEscalation(table, 1, exclusive: pages.Mode != LockMode.Shared);
            return;
        }
        this.AwaitRowsOnPage(table, layout, page, LockMode.Shared);
        this.AcquireStatementLock(resource, LockMode.Shared, this.NamedNoWait(table));
        if (pages.Standing is { } left)
            _ = this.ReleaseStatementLock(left, LockMode.Shared);
        pages.Standing = resource;
    }

    /// <summary>Whether the current statement writes <paramref name="table"/> under <c>READPAST</c>.</summary>
    internal bool WritesPastLocks(HeapTable table) => this.readPastWrites is { Count: > 0 } past && past.ContainsKey(table);

    /// <summary>Notes that the current statement writes <paramref name="table"/> under <c>READPAST</c>, an <c>UPDLOCK</c> beside it saying the rows a body reads are <paramref name="kept"/>.</summary>
    internal void NoteReadPastWrite(HeapTable table, bool kept) => (this.readPastWrites ??= new(ReferenceEqualityComparer.Instance))[table] = kept;

    /// <summary>
    /// Has the current statement wait for <paramref name="table"/>'s rows after
    /// all, its <c>READPAST</c> notwithstanding: one whose plan writes through
    /// the seek of the clustered key has no read of its own to pass them in
    /// (probed 2026-12-25 against SQL Server 2025).
    /// </summary>
    internal void WaitForWrittenRows(HeapTable table) => _ = this.readPastWrites?.Remove(table);

    /// <summary>Whether the current statement writes <paramref name="table"/> under <c>PAGLOCK</c>.</summary>
    internal bool WritesPagesOf(HeapTable table) => this.pageLockedWrites is { Count: > 0 } paged && paged.Contains(table);

    /// <summary>
    /// Takes the lock of the page the row at <paramref name="pageIndex"/> /
    /// <paramref name="slotIndex"/> is on, as real's row lock takes its page's
    /// intent — IS for an S, IU for a U, IX for an X — or, for a write under
    /// <c>PAGLOCK</c>, the page's X; asked only while some session locks the
    /// table's pages whole, whose page lock the intent then waits on (probed
    /// 2026-10-09 against SQL Server 2025: an update of any row of a page a
    /// <c>PAGLOCK</c> reader held waited, a <c>UPDLOCK</c> read of one under an
    /// S page lock went ahead and under a U one waited).
    /// </summary>
    internal void LockRowPage(HeapTable table, int pageIndex, int slotIndex, LockMode rowMode, bool writes, bool inserted = false)
    {
        if (this.EscalatedModeOf(table) is not null)
            return;
        var layout = RealPageLayout.For(table);
        var page = inserted ? layout.InsertPageOf((pageIndex, slotIndex)) : layout.PageOf((pageIndex, slotIndex));
        var resource = table.GetOrCreatePageLock(page);
        var mode = writes && this.WritesPagesOf(table) ? LockMode.Exclusive
            : rowMode switch
            {
                LockMode.Shared => LockMode.IntentShared,
                LockMode.Update => LockMode.IntentUpdate,
                _ => LockMode.IntentExclusive,
            };
        var connection = this.Connection;
        if (connection.Simulation.LockManager.IsHeldBy(resource, mode, connection.LockOwner))
            return;
        if (mode == LockMode.Exclusive)
            this.AwaitRowsOnPage(table, layout, page, mode);
        this.AcquireTransactionLock(resource, mode, this.NamedNoWait(table));
        if (mode == LockMode.Exclusive)
            this.CountLocksForEscalation(table, 1, exclusive: true);
    }

    /// <summary>
    /// Waits out the row and key locks other sessions hold on the rows of
    /// <paramref name="page"/> that a page lock in <paramref name="pageMode"/>
    /// can't pass. Real's row lock holds an intent on its page, which a page
    /// lock meets (probed 2026-10-16 against SQL Server 2025: a
    /// <c>PAGLOCK</c> read of a row waited <c>LCK_M_S</c> on the page another
    /// session's update of a second row of it held in IX, and timed out with
    /// Msg 1222 state 52); the simulator's row locks take no intent while no
    /// session locks the table's pages whole, so the page lock waits on the
    /// row locks themselves, in its own mode — which meets exactly the holders
    /// whose intent it would meet: an S passes a row's S and U and an IS or
    /// IU, a U passes an S, an X nothing. The wait is reported on the page
    /// (<see cref="SessionToken.WaitingOnPage"/>).
    /// </summary>
    private void AwaitRowsOnPage(HeapTable table, RealPageLayout layout, int page, LockMode pageMode)
    {
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        var owner = connection.LockOwner;
        var rowGroup = Volatile.Read(ref table.ActiveKeyRangeLocks) != 0 ? KeyLockGroup.RowGroupOf(table) : null;
        // A row-locking read's intent on a page it read past (PageVisit) is
        // met the same way, on the hold that stands for it.
        if (!table.RowVisits.IsEmptyLockFree())
        {
            foreach (var (visit, _) in table.RowVisits)
            {
                var (first, last) = visit.Visit!.Rows;
                var (from, to) = (layout.PageOf(first), layout.PageOf(last));
                if (page >= Math.Min(from, to) && page <= Math.Max(from, to) && manager.HasIncompatibleHolderOtherThan(visit, pageMode, owner))
                    this.AwaitOnBehalfOfPage(table, visit, page, pageMode);
            }
        }
        if (table.RowLocks.IsEmptyLockFree() && rowGroup is null)
            return;
        foreach (var (rowPage, slot) in layout.RowsOn(page))
        {
            if (table.RowLocks.TryGetValue((rowPage, slot), out var rowLock) && manager.HasIncompatibleHolderOtherThan(rowLock, pageMode, owner))
                this.AwaitOnBehalfOfPage(table, rowLock, page, pageMode);
            if (rowGroup is not null && table.Heap.ReadSlotBytes(rowPage, slot) is { } image
                && rowGroup.Find(rowGroup.ReadKey(image)) is { } anchor && manager.HasIncompatibleHolderOtherThan(anchor, pageMode, owner))
            {
                this.AwaitOnBehalfOfPage(table, anchor, page, pageMode);
            }
        }
    }

    // One wait of AwaitRowsOnPage: an instant lock on the row's, timing out
    // as a page lock does.
    private void AwaitOnBehalfOfPage(HeapTable table, LockResource resource, int page, LockMode mode)
    {
        var session = this.Connection.LockOwner;
        session.WaitingOnPage = page;
        try
        {
            this.AcquireOnTable(table, resource, mode, session);
        }
        catch (SimulatedSqlException timeout) when (timeout.Number == 1222 && !table.IsMemoryOptimized)
        {
            throw SimulatedSqlException.LockRequestTimeOutExceeded(table.HasClusteredIndex() ? (byte)52 : (byte)45);
        }
        finally
        {
            session.WaitingOnPage = -1;
        }
        this.Connection.Simulation.LockManager.Release(resource, mode, session);
    }

    /// <summary>
    /// Waits out a lock another session holds on the page the row at
    /// <paramref name="pageIndex"/> / <paramref name="slotIndex"/> is on that a
    /// read's intent can't pass — a <c>PAGLOCK</c> write's X — as a
    /// <c>READ COMMITTED</c> read's instant intent lock does.
    /// </summary>
    private void AwaitRowPage(HeapTable table, int pageIndex, int slotIndex)
    {
        var resource = table.GetOrCreatePageLock(RealPageLayout.For(table).PageOf((pageIndex, slotIndex)));
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        manager.Acquire(resource, LockMode.IntentShared, connection.LockOwner, this.NamedNoWait(table) ? 0 : connection.LockTimeoutMillis);
        manager.Release(resource, LockMode.IntentShared, connection.LockOwner);
    }

    /// <summary>
    /// Takes S on the row a <c>READ COMMITTED</c> scan stands on as its
    /// statement suspends on its client, which real's scan holds while it
    /// waits (probed 2026-10-08 against SQL Server 2025: a reader 2, 50, 100
    /// and 300 rows into a result held <c>KEY S</c> on the last row it had
    /// produced, and an update of that row waited); null when the row is gone
    /// or another session's lock refuses it.
    /// </summary>
    internal LockResource? HoldScanPosition(HeapTable table, int pageIndex, int slotIndex)
    {
        var manager = this.Connection.Simulation.LockManager;
        var owner = this.Connection.LockOwner;
        // A table lock — TABLOCK's S, an escalation — covers the row already.
        if (table.Heap.IsSlotTombstoned(pageIndex, slotIndex) || this.EscalatedModeOf(table) is not null
            || manager.IsHeldBy(table.TableDataLock, LockMode.Shared, owner) || manager.IsHeldBy(table.TableDataLock, LockMode.Exclusive, owner))
        {
            return null;
        }
        var resource = table.GetOrCreateRowLock(pageIndex, slotIndex);
        var outcome = manager.TryAcquire(resource, LockMode.Shared, owner, 0, sweepAbandoned: false);
        return outcome is LockAcquireOutcome.Granted or LockAcquireOutcome.GrantedAfterWait ? resource : null;
    }

    // The READ COMMITTED probe: waits out a writer holding the row, or reports
    // false for a READPAST reader to skip it.
    [MethodImpl(Tiering.OptimizeFirstCall)]
    private bool ProbeRowForRead(HeapTable table, int pageIndex, int slotIndex, in DataLockPlan plan)
    {
        var connection = this.Connection;
        // A page another session locks whole is waited out as real's intent
        // lock on it would be.
        if (plan.Pages is null && Volatile.Read(ref table.ActivePageLocks) != 0)
            this.AwaitRowPage(table, pageIndex, slotIndex);
        // Where a plain READ COMMITTED scan stands, should its statement
        // suspend on its client here; a PAGLOCK read stands on its page.
        if (plan.Fence is null && !plan.SkipBlockedRows && plan.Pages is null)
        {
            var statement = this.CurrentStatement;
            // Compared first: the store's write barrier would cost every row.
            if (!ReferenceEquals(statement.ProbedTable, table))
                statement.SwitchProbedTable(table);
            statement.ProbedPage = pageIndex;
            statement.ProbedSlot = slotIndex;
            statement.RowsProbed++;
        }
        // TABLOCKX's table X has waited every writer out already.
        if (plan.SnapshotConflictCheck)
            Storage.VersionStore.CheckSnapshotUpdateConflict(this, table, (pageIndex, slotIndex));
        if (connection.CurrentTransaction is { } tx && tx.EscalatedTables.Contains(table))
            return true;
        // Lock-free table-level gate: with no data-X held anywhere on the
        // table, every row is committed-readable, so skip the per-row lock-
        // resource intern and the manager gate entirely. This is the
        // read-mostly common path — under concurrency it keeps readers off
        // the single LockManager gate, which a per-row probe would otherwise
        // serialize on. A row-X grant increments ActiveDataWriters under the
        // gate before the writer mutates the heap, so a zero read here means
        // no conflicting writer had started.
        if (Volatile.Read(ref table.ActiveDataWriters) == 0)
            return true;
        // A RangeX-X counts as a writer too: a SERIALIZABLE UPDATE's lock on
        // the key past its range refuses this read though no row X is there —
        // when the table changed while the holder's transaction was open,
        // which is when real's READ COMMITTED takes its S at all (probed
        // 2026-09-28 against SQL Server 2025: the same lock behind an XLOCK
        // read, or a DELETE that removed nothing, lets the read through until
        // a write lands). A SERIALIZABLE read always takes its locks, and let
        // through would read ahead of a writer that has the row and is about to
        // write it.
        var passesClean = plan.SerializableRangeMode is null;
        if (Volatile.Read(ref table.ActiveKeyRangeLocks) != 0
            && table.Heap.ReadSlotBytes(pageIndex, slotIndex) is { } keyedImage
            && !this.TestRowKeyLock(table, keyedImage, LockMode.Shared, plan.SkipBlockedRows, unlockedWhenClean: passesClean))
        {
            return false;
        }
        // A writer is somewhere on the table; check this specific row. Use a
        // non-interning lookup — a row with no holder interned can't be in
        // conflict, so reading it through costs no allocation and no gate.
        if (!table.RowLocks.TryGetValue((pageIndex, slotIndex), out var resource))
            return true;
        var manager = connection.Simulation.LockManager;
        if (!manager.HasIncompatibleHolderOtherThan(resource, LockMode.Shared, connection.LockOwner))
            return true;
        // Real takes no S at all while no write has landed since the holder's
        // transaction began, as for the key-range lock above, so the read
        // passes a row locked WITH (XLOCK) and left as it was (probed
        // 2026-10-25 against SQL Server 2025).
        if (passesClean && !manager.HasIncompatibleHolderOtherThan(resource, LockMode.Shared, connection.LockOwner, holder => ChangedWhileOpen(table, holder)))
            return true;
        if (plan.IndexAlone is { } index && table.Heap.ReadLiveRow(pageIndex, slotIndex) is { } entry
            && !this.IsKeyInFlight(table, index, index.ReadKey(entry), (pageIndex, slotIndex), resource))
        {
            return true;
        }
        if (plan.SkipBlockedRows)
            return false;
        // Wait for the row's writers to drain. Transient acquire-release
        // matches real SQL Server's RC pattern: "block until committed,
        // then release immediately."
        this.AcquireOnTable(table, resource, LockMode.Shared, connection.LockOwner);
        manager.Release(resource, LockMode.Shared, connection.LockOwner);
        return true;
    }

    /// <summary>
    /// Takes over the statement-scoped locks <paramref name="child"/> holds, so
    /// they release with this batch's statement: a child batch that binds a
    /// body for this statement to run is never dispatched, and the locks would
    /// otherwise outlive the session (held by a SPID nobody can find, blocking
    /// every later Sch-M on the objects the body names).
    /// </summary>
    public void AdoptStatementLocks(BatchContext child)
    {
        this.StatementSchemaLocks.AddRange(child.StatementSchemaLocks);
        child.StatementSchemaLocks.Clear();
    }

    /// <summary>
    /// Releases every lock acquired during the current statement. Called by
    /// the dispatch loop in a <c>finally</c> at statement end. Safe to call
    /// even when the list is empty; safe to call multiple times (the list
    /// clears between calls so the second is a no-op).
    /// </summary>
    [MethodImpl(Tiering.OptimizeFirstCall)]
    public void ReleaseStatementSchemaLocks()
    {
        var connection = this.Connection;
        var manager = connection.Simulation.LockManager;
        // A statement under an auto-commit statement's trigger leaves its
        // data locks to that statement, whose transaction they belong to: its
        // writes' and what its level keeps read, not a READ COMMITTED read's
        // object intent.
        if (connection.TriggerStatementLocks is { } unit && !ReferenceEquals(unit, this.StatementSchemaLocks) && connection.CurrentTransaction is null)
        {
            foreach (var held in this.StatementSchemaLocks)
            {
                if (held.Mode is LockMode.SchemaStability or LockMode.IntentShared)
                    manager.Release(held.Resource, held.Mode, held.Owner);
                else
                    unit.Add(held);
            }
            this.StatementSchemaLocks.Clear();
            this.noWaitTables?.Clear();
            this.pageLockedWrites?.Clear();
            this.readPastWrites?.Clear();
            return;
        }
        manager.ReleaseAll(this.StatementSchemaLocks);
        this.noWaitTables?.Clear();
        this.pageLockedWrites?.Clear();
        this.readPastWrites?.Clear();
    }

    /// <summary>Whether the current statement named <paramref name="table"/> with a <c>NOWAIT</c> table hint.</summary>
    private bool NamedNoWait(HeapTable table) => this.noWaitTables is { Count: > 0 } named && named.Contains(table);

    /// <summary>
    /// The lock timeout to use for <paramref name="table"/>: zero when the
    /// current statement named it with a <c>NOWAIT</c> table hint, else the
    /// session's own <see cref="SimulatedDbConnection.LockTimeoutMillis"/>.
    /// </summary>
    private int LockTimeoutFor(HeapTable table)
        => table.IsMemoryOptimized || this.NamedNoWait(table) ? 0 : this.Connection.LockTimeoutMillis;

    /// <summary>
    /// The isolation rules a memory-optimized table is reached under (probed
    /// 2026-10-02 against SQL Server 2025), each ending the batch and rolling
    /// back as under <c>XACT_ABORT</c>: a SNAPSHOT session is refused outright
    /// (Msg 41332) and a READ UNCOMMITTED one too (Msg 10794); a REPEATABLE
    /// READ or SERIALIZABLE session needs the <c>SNAPSHOT</c> hint (Msg
    /// 41333); and a READ COMMITTED read inside an explicit or implicit
    /// transaction needs an isolation hint or the database's
    /// <c>MEMORY_OPTIMIZED_ELEVATE_TO_SNAPSHOT</c> (Msg 41368) — a write that
    /// reads nothing, an <c>INSERT</c>'s target, needs neither. A natively
    /// compiled module's atomic block sets its own level and is exempt.
    /// </summary>
    private void CheckMemoryOptimizedIsolation(HeapTable table, Selection.TableHintInfo hints, bool readsRows)
    {
        var connection = this.Connection;
        if (connection.AtomicBlockDepth > 0)
            return;
        switch (connection.SessionIsolationLevel)
        {
            case System.Data.IsolationLevel.Snapshot:
                throw SimulatedSqlException.MemoryOptimizedUnderSnapshotSession();
            case System.Data.IsolationLevel.ReadUncommitted:
                throw SimulatedSqlException.IsolationLevelNotSupportedWithMemoryOptimized("READ UNCOMMITTED");
            case System.Data.IsolationLevel.RepeatableRead or System.Data.IsolationLevel.Serializable:
                if (!hints.Snapshot)
                    throw SimulatedSqlException.MemoryOptimizedNeedsSnapshot();
                return;
        }
        if (!readsRows || hints.Snapshot || hints.Repeatable || hints.Serializable || connection.CurrentTransaction is null)
            return;
        if ((this.DatabaseFor(table).Switches & DatabaseSwitches.MemoryOptimizedElevateToSnapshot) == 0)
            throw SimulatedSqlException.MemoryOptimizedReadCommittedInTransaction();
    }

    /// <summary>
    /// Acquires <paramref name="mode"/> on <paramref name="resource"/>, one of
    /// <paramref name="table"/>'s locks, under the table's timeout. A
    /// memory-optimized table never waits: a lock another session holds is the
    /// write conflict real refuses at once (Msg 41302) rather than the
    /// timeout (Msg 1222) a zero wait would otherwise raise.
    /// </summary>
    private void AcquireOnTable(HeapTable table, LockResource resource, LockMode mode, SessionToken session, bool sweepAbandoned = true, bool conflictIsDelete = false)
    {
        try
        {
            this.Connection.Simulation.LockManager.Acquire(resource, mode, session, this.LockTimeoutFor(table), sweepAbandoned);
        }
        catch (SimulatedSqlException timeout) when (timeout.Number == 1222 && table.IsMemoryOptimized)
        {
            throw SimulatedSqlException.MemoryOptimizedWriteConflict(conflictIsDelete);
        }
    }
}

/// <summary>
/// What a lock timeout ends for the statement that waited to change a
/// definition (probed 2026-12-30 against SQL Server 2025).
/// </summary>
internal enum DefinitionTimeout
{
    /// <summary>The statement alone: a <c>DROP TABLE</c>, a <c>CREATE SYNONYM</c>, a rename.</summary>
    Statement,

    /// <summary>An open transaction with the batch, uncaught, and otherwise the statement (<see cref="SimulatedSqlException.EndsDefinitionTransaction"/>): another object's <c>DROP</c>.</summary>
    Transaction,

    /// <summary>The batch, rolled back, or the transaction doomed where a <c>TRY</c> catches it: a <c>CREATE</c>, an <c>ALTER</c>, a <c>DROP TYPE</c>.</summary>
    AsUnderXactAbort,
}

/// <summary>
/// How a definition statement meets the name it locks
/// (<see cref="BatchContext.LockDefinitionName"/>), which decides the state
/// its lock timeout reports — real's lock on the object (56), on the name's
/// catalog row (51), or on the row a create inserts (47) — probed 2026-10-10
/// against SQL Server 2025.
/// </summary>
internal enum DefinitionNameUse
{
    /// <summary>
    /// A <c>DROP</c> or a rename's old name: 56 where an object holds the name,
    /// else 51.
    /// </summary>
    Changes,

    /// <summary>
    /// A module's <c>CREATE</c>, <c>ALTER</c> or <c>CREATE OR ALTER</c>, as
    /// <see cref="Changes"/>, but that one there already is altered without
    /// holding its schema (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    Alters,

    /// <summary>
    /// A table, synonym, sequence or type's <c>CREATE</c>, a <c>SELECT … INTO</c>
    /// or a rename's new name: 47, and no wait at all on a name an object held
    /// before the change holding it.
    /// </summary>
    Creates,
}
