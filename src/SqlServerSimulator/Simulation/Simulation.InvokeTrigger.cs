using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Fires every enabled AFTER trigger matching <paramref name="action"/>
    /// on <paramref name="targetTable"/> (AFTER is heap-table-only),
    /// populating the inserted / deleted pseudo-tables from
    /// <paramref name="insertedRows"/> / <paramref name="deletedRows"/>.
    /// Called by INSERT / UPDATE / DELETE / MERGE post-write. A trigger
    /// body throwing propagates up — the calling DML's undo log walks
    /// back, rolling the write itself. Which of the matching triggers actually
    /// fire depends on what's already running — see <see cref="CanFireTrigger"/>
    /// for the <c>RECURSIVE_TRIGGERS</c> / <c>nested triggers</c> rules.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The DML's affected-row count is set into
    /// <see cref="SimulatedDbConnection.LastStatementRowCount"/> before
    /// each trigger fires so <c>@@ROWCOUNT</c> inside the body reflects
    /// the firing statement (probe-confirmed). The body's own statements
    /// then update <c>@@ROWCOUNT</c> normally; on body exit the outer
    /// statement's recorded row count is restored by the calling DML
    /// site (the DML's row count was the value before trigger fire).
    /// </para>
    /// <para>
    /// Pseudo-tables are <see cref="HeapTable"/> instances carrying the
    /// parent table's column array (with no constraints / no Identity
    /// counter advances), the parent's kept pair given a heap of the
    /// affected rows (<see cref="PseudoTableSlot"/>), or, when another
    /// firing holds that pair, a pair materialized for this firing. Re-using the parent's HeapColumn
    /// instances is safe because the pseudo-tables are read-only inside
    /// the trigger body: DML against <c>inserted</c> / <c>deleted</c> is
    /// Msg 286.
    /// </para>
    /// </remarks>
    internal void FireTriggers(
        BatchContext outerBatch,
        HeapTable targetTable,
        TriggerActions action,
        List<SqlValue[]>? insertedRows,
        List<SqlValue[]>? deletedRows,
        int affectedRowCount,
        IReadOnlyList<int>? updatedColumnOrdinals = null,
        bool cascaded = false)
    {
        if (outerBatch.CurrentStatement.RunsNestedWrite)
        {
            this.DeferTriggers(outerBatch, targetTable, action, insertedRows, deletedRows, updatedColumnOrdinals, cascaded);
            return;
        }
        // Real keeps indexed views up in the plan, ahead of any trigger, which
        // may commit (probed 2026-12-26 against SQL Server 2025). A cascade's
        // may run before another branch of it has.
        if (!cascaded)
            EnforceNotedIndexedViews(outerBatch);
        // Find matching AFTER triggers across all schemas of the target's own
        // database, which is the session's only until a three-part name names
        // another; the order they fire in is settled below.
        var targetDatabase = outerBatch.DatabaseFor(targetTable);
        var matching = new List<Trigger>();
        foreach (var trigger in TriggersAttachedTo(outerBatch, targetTable))
        {
            if (trigger.Timing != TriggerTiming.After)
                continue;
            if ((trigger.Actions & action) == 0)
                continue;
            if (trigger.IsDisabled)
                continue;
            if (!CanFireTrigger(outerBatch, trigger))
                continue;
            matching.Add(trigger);
        }
        if (matching.Count == 0)
            return;

        // sp_settriggerorder pins at most one trigger to each end for this
        // action; everything else fires in creation (object id) order, which
        // real documents as unspecified but was observed to follow (probed
        // 2026-09-28 against SQL Server 2025).
        if (matching.Count > 1)
        {
            matching.Sort((x, y) =>
            {
                var byRank = TriggerOrderRank(x, action).CompareTo(TriggerOrderRank(y, action));
                return byRank != 0 ? byRank : x.ObjectId.CompareTo(y.ObjectId);
            });
        }

        // An AFTER trigger reads its rows in the reverse of the order the
        // statement wrote them, where an INSTEAD OF trigger reads them forward
        // (probed 2026-09-28 against SQL Server 2025, across heap and keyed
        // targets, INSERT VALUES / SELECT, UPDATE, DELETE and MERGE, a
        // thousand rows included) — unordered on both, but visible to a body
        // that reads row by row without an ORDER BY.
        var slot = this.TakePseudoTables(ref targetTable.AfterPseudoTables, targetTable.Columns, outerBatch, static (columns, name, batch) => AfterPseudoTable(columns, name, [], batch));
        var (insertedPseudo, deletedPseudo) = FillPseudoTables(slot, targetTable.Columns, insertedRows, deletedRows, outerBatch, reversed: true, AfterPseudoTable);
        var mask = BuildColumnsUpdatedMask(targetTable, targetTable.Columns.Length, action, updatedColumnOrdinals);
        try
        {
            RunTriggerBodies(outerBatch, targetDatabase, matching, action, insertedPseudo, deletedPseudo, affectedRowCount, mask, slot);
        }
        finally
        {
            slot?.Release(outerBatch.Connection);
        }
    }

    /// <summary>An <c>AFTER</c> trigger's pseudo-table, which refuses a legacy LOB read.</summary>
    private static HeapTable AfterPseudoTable(HeapColumn[] columns, string name, List<SqlValue[]> rows, BatchContext outerBatch)
    {
        var pseudo = MaterializePseudoTable(columns, name, rows, outerBatch, reversed: true);
        pseudo.RefusesLegacyLobReads = true;
        return pseudo;
    }

    /// <summary>
    /// Takes the kept <c>inserted</c> / <c>deleted</c> pair at
    /// <paramref name="home"/> for one firing over <paramref name="sourceColumns"/>
    /// (see <see cref="PseudoTableSlot"/>), or null when another firing holds it.
    /// </summary>
    private PseudoTableSlot? TakePseudoTables(ref PseudoTableSlot? home, HeapColumn[] sourceColumns, BatchContext outerBatch, Func<HeapColumn[], string, BatchContext, HeapTable> build) =>
        PseudoTableSlot.TryTake(ref home, sourceColumns, Volatile.Read(ref this.SchemaVersion), name => build(sourceColumns, name, outerBatch));

    /// <summary>
    /// This firing's <c>inserted</c> and <c>deleted</c>: the kept pair
    /// <paramref name="slot"/> refilled with its rows, or, when it holds none,
    /// tables of its own built by <paramref name="build"/>. Either way the
    /// tables' object ids are drawn, so the ids later objects take don't
    /// depend on whether a firing found the pair free.
    /// </summary>
    private static (HeapTable Inserted, HeapTable Deleted) FillPseudoTables(
        PseudoTableSlot? slot,
        HeapColumn[] columns,
        List<SqlValue[]>? insertedRows,
        List<SqlValue[]>? deletedRows,
        BatchContext outerBatch,
        bool reversed,
        Func<HeapColumn[], string, List<SqlValue[]>, BatchContext, HeapTable> build)
    {
        if (slot is null)
            return (build(columns, "inserted", insertedRows ?? [], outerBatch), build(columns, "deleted", deletedRows ?? [], outerBatch));

        if (slot.Fill((table, heap) => EncodePseudoRows(table, heap, ReferenceEquals(table, slot.Inserted) ? insertedRows : deletedRows, reversed)))
        {
            _ = outerBatch.CurrentDatabase.AllocateObjectId();
            _ = outerBatch.CurrentDatabase.AllocateObjectId();
        }
        return (slot.Inserted, slot.Deleted);
    }

    /// <summary>
    /// Sort rank for a firing action: <c>-1</c> for the trigger pinned first,
    /// <c>1</c> for the one pinned last, <c>0</c> otherwise. <c>List.Sort</c>
    /// is unstable, but only the two pinned ends carry a meaningful position —
    /// the middle is unordered on real too.
    /// </summary>
    private static int TriggerOrderRank(Trigger trigger, TriggerActions action) =>
        (trigger.FirstForActions & action) != 0 ? -1
        : (trigger.LastForActions & action) != 0 ? 1
        : 0;

    /// <summary>
    /// Builds the <c>COLUMNS_UPDATED()</c> bitmask for one trigger fire.
    /// DELETE yields an empty array (probe-confirmed: <c>DATALENGTH</c> 0,
    /// not a run of zero bytes); INSERT sets every bit through the table's
    /// column-id watermark regardless of which columns the statement named,
    /// including the bits of columns since dropped; UPDATE sets exactly the
    /// columns <paramref name="updatedColumnOrdinals"/> names.
    /// </summary>
    /// <param name="table">
    /// The trigger's parent table, or <c>null</c> when the parent is a view —
    /// a view's columns carry no stable ids and can't be dropped individually,
    /// so its ordinals stand in for column ids.
    /// </param>
    /// <param name="columnCount">Pseudo-table column count, the view-parent watermark.</param>
    /// <param name="action">The DML action firing the trigger.</param>
    /// <param name="updatedColumnOrdinals">
    /// Full-column ordinals (positions in <see cref="HeapTable.Columns"/>)
    /// assigned by the statement's SET clause. Only read for UPDATE.
    /// </param>
    private static byte[] BuildColumnsUpdatedMask(HeapTable? table, int columnCount, TriggerActions action, IReadOnlyList<int>? updatedColumnOrdinals)
    {
        if (action == TriggerActions.Delete)
            return [];

        var watermark = table?.MaxColumnIdUsed ?? columnCount;
        var mask = new byte[(watermark + 7) / 8];
        void Set(int columnId)
        {
            if (columnId >= 1 && (columnId - 1) / 8 < mask.Length)
                mask[(columnId - 1) / 8] |= (byte)(1 << ((columnId - 1) % 8));
        }

        if (action == TriggerActions.Insert)
        {
            for (var id = 1; id <= watermark; id++)
                Set(id);
            return mask;
        }

        if (updatedColumnOrdinals is not null)
        {
            foreach (var ordinal in updatedColumnOrdinals)
            {
                if ((uint)ordinal >= (uint)(table?.Columns.Length ?? columnCount))
                    continue;
                Set(table is null ? ordinal + 1 : table.Columns[ordinal].ColumnId);
            }
        }
        return mask;
    }

    /// <summary>
    /// Fires the single matching INSTEAD OF trigger for <paramref name="action"/>
    /// on <paramref name="parent"/> (a <see cref="HeapTable"/> or a
    /// <see cref="View"/>). Returns <c>true</c> when a trigger fired,
    /// <c>false</c> when none was attached (so the caller proceeds with
    /// the normal heap-write path). Max-one enforcement at CREATE TRIGGER
    /// time (Msg 2111) means we either find zero or exactly one match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <paramref name="pseudoColumns"/> is the column shape of INSERTED /
    /// DELETED — the parent table's columns for a table target, or the
    /// view's <see cref="View.OutputColumns"/> for a view target. Rows
    /// supplied in <paramref name="insertedRows"/> /
    /// <paramref name="deletedRows"/> must match this shape.
    /// </para>
    /// <para>
    /// Direct-recursion suppression still applies — an INSTEAD OF body
    /// that issues DML against its own target won't re-fire itself (the
    /// nested DML reaches the heap directly).
    /// </para>
    /// </remarks>
    internal bool TryFireInsteadOfTrigger(
        BatchContext outerBatch,
        SchemaObject parent,
        TriggerActions action,
        HeapColumn[] pseudoColumns,
        List<SqlValue[]>? insertedRows,
        List<SqlValue[]>? deletedRows,
        int affectedRowCount,
        List<int>? updatedColumnOrdinals = null)
    {
        // The view's definition names them, whatever sp_rename calls them since
        // (probed 2027-01-01 against SQL Server 2025).
        pseudoColumns = (parent as View)?.DefinedColumns ?? pseudoColumns;
        EnforceNotedIndexedViews(outerBatch);
        Trigger? matched = null;
        var targetDatabase = outerBatch.DatabaseFor(parent);
        foreach (var trigger in TriggersAttachedTo(outerBatch, parent))
        {
            if (trigger.Timing != TriggerTiming.InsteadOf) continue;
            if ((trigger.Actions & action) == 0) continue;
            if (trigger.IsDisabled) continue;
            if (!CanFireTrigger(outerBatch, trigger)) continue;
            matched = trigger;
            break;
        }
        if (matched is null)
            return false;
        if (outerBatch.CurrentStatement.RunsNestedWrite)
        {
            this.DeferInsteadOfTrigger(outerBatch, parent, action, pseudoColumns, insertedRows, deletedRows, updatedColumnOrdinals);
            return true;
        }

        // A view's row takes its columns' widths before the trigger sees it, as
        // a table's does (probed 2026-12-30 against SQL Server 2025).
        if (parent is View && insertedRows is { Count: > 0 })
        {
            var widths = Array.ConvertAll(pseudoColumns, ViewColumnWidth);
            for (var r = 0; r < insertedRows.Count; r++)
            {
                var row = insertedRows[r] = (SqlValue[])insertedRows[r].Clone();
                for (var i = 0; i < pseudoColumns.Length; i++)
                    row[i] = EnforceMaxLength(row[i], pseudoColumns[i], widths[i], parent, outerBatch, reportsValue: true);
            }
        }

        // An INSERT's rowversion reads as NULL, where an UPDATE's keeps the
        // row's (probed 2026-10-04 against SQL Server 2025).
        if (action == TriggerActions.Insert && insertedRows is { Count: > 0 })
        {
            for (var i = 0; i < pseudoColumns.Length; i++)
            {
                if (pseudoColumns[i].Type is not RowVersionSqlType)
                    continue;
                for (var r = 0; r < insertedRows.Count; r++)
                {
                    insertedRows[r] = (SqlValue[])insertedRows[r].Clone();
                    insertedRows[r][i] = SqlValue.Null(pseudoColumns[i].Type);
                }
            }
        }
        var slot = this.TakePseudoTables(ref parent.InsteadOfPseudoTables, pseudoColumns, outerBatch, static (columns, name, batch) => InsteadOfPseudoTable(columns, name, [], batch));
        var (insertedPseudo, deletedPseudo) = FillPseudoTables(slot, pseudoColumns, insertedRows, deletedRows, outerBatch, reversed: false, InsteadOfPseudoTable);
        outerBatch.Connection.StatementIo?.UseWorktable();
        var mask = BuildColumnsUpdatedMask(parent as HeapTable, pseudoColumns.Length, action, updatedColumnOrdinals);
        try
        {
            RunTriggerBodies(outerBatch, targetDatabase, [matched], action, insertedPseudo, deletedPseudo, affectedRowCount, mask, slot);
        }
        finally
        {
            slot?.Release(outerBatch.Connection);
        }
        return true;
    }

    /// <summary>
    /// An <c>INSTEAD OF</c> trigger's pseudo-table over the parent's
    /// <paramref name="pseudoColumns"/>. Its rows were never written, so every
    /// column but a computed or identity one reads as nullable (probed
    /// 2026-10-01 against SQL Server 2025), and they wait in a work table,
    /// which the firing statement lists and the body's reads scan (probed
    /// 2026-09-28 against SQL Server 2025).
    /// </summary>
    private static HeapTable InsteadOfPseudoTable(HeapColumn[] pseudoColumns, string name, List<SqlValue[]> rows, BatchContext outerBatch)
    {
        var columns = new HeapColumn[pseudoColumns.Length];
        for (var i = 0; i < columns.Length; i++)
        {
            var column = pseudoColumns[i];
            columns[i] = column.Nullable || column.Computed is not null || column.Identity is not null ? column : column.WithNullable(true);
        }
        var pseudo = MaterializePseudoTable(columns, name, rows, outerBatch);
        pseudo.ReadsAsWorktable = true;
        return pseudo;
    }

    /// <summary>
    /// Shared per-trigger dispatch loop: runs each trigger's body inside
    /// a child <see cref="BatchContext"/>, enforces nesting / recursion
    /// limits, and restores the outer caller's SCOPE_IDENTITY anchor on
    /// exit. Used by both AFTER and INSTEAD OF dispatch paths.
    /// </summary>
    private void RunTriggerBodies(
        BatchContext outerBatch,
        Database targetDatabase,
        List<Trigger> triggers,
        TriggerActions action,
        HeapTable insertedPseudo,
        HeapTable deletedPseudo,
        int affectedRowCount,
        byte[] columnsUpdatedMask,
        PseudoTableSlot? pseudoTables)
    {
        var connection = outerBatch.Connection;

        // Save the outer caller's SCOPE_IDENTITY / @@IDENTITY anchor.
        // The bodies are a scope of their own for SCOPE_IDENTITY.
        var identityScope = IdentityScope.Enter(connection);

        // Publish the firing statement's atomic scope for the duration of the
        // bodies, so every mutation underneath — the body's own statements and
        // any module it calls — joins it rather than committing independently.
        // A nested fire re-publishes the same log it already joined, so the
        // save/restore nests harmlessly.
        var outerTriggerLog = connection.TriggerStatementUndoLog;
        var outerTriggerVersionEntries = connection.TriggerStatementVersionEntries;
        var outerTriggerLocks = connection.TriggerStatementLocks;
        // Savepoints belong to the unit they were set on: a nested fire over
        // the same unit keeps them, a fire over a new one starts without.
        var outerSavepoints = connection.TriggerUnitSavepoints;
        var outerDoomed = connection.TriggerUnitDoomed;
        var sameUnit = ReferenceEquals(outerTriggerLog, outerBatch.CurrentUndoLog);
        if (!sameUnit)
        {
            connection.TriggerUnitSavepoints = null;
            connection.TriggerUnitDoomed = false;
        }
        connection.TriggerStatementUndoLog = outerBatch.CurrentUndoLog;
        connection.TriggerStatementVersionEntries = outerBatch.CurrentStatementVersionEntries;
        connection.TriggerStatementLocks = connection.CurrentTransaction is null ? outerTriggerLocks ?? outerBatch.StatementSchemaLocks : null;
        // A statement firing in auto-commit whose trigger ended the statement's
        // unit and began a transaction of its own ends that transaction's
        // outermost level when it completes, as the unit it replaced would
        // have: one BEGIN is committed, two leave one open (probed 2026-09-28
        // against SQL Server 2025).
        var autoCommit = connection.CurrentTransaction is null;
        var outerReplaced = connection.TriggerReplacedTransaction;
        connection.TriggerReplacedTransaction = false;

        try
        {
            foreach (var trigger in triggers)
            {
                // Whether this trigger fires at all was settled by the caller's
                // CanFireTrigger filter; nothing between there and here changes
                // the stack, since each body pops its own frame on exit.
                RunOneTriggerBody(
                    outerBatch,
                    targetDatabase,
                    new TriggerFrame(trigger, insertedPseudo, deletedPseudo, columnsUpdatedMask, action, pseudoTables),
                    trigger.BodyText,
                    trigger.BodyLineOffset,
                    trigger.Name,
                    trigger.ObjectId,
                    trigger.Timing == TriggerTiming.After,
                    affectedRowCount,
                    trigger.UsesQuotedIdentifier,
                    trigger.UsesAnsiNulls);
            }
            if (autoCommit && connection.TriggerReplacedTransaction && connection.CurrentTransaction is { } begunInTrigger)
            {
                if (--begunInTrigger.TranCount == 0)
                    begunInTrigger.EndCommit();
            }
        }
        finally
        {
            connection.TriggerReplacedTransaction = outerReplaced;
            connection.TriggerStatementUndoLog = outerTriggerLog;
            connection.TriggerStatementVersionEntries = outerTriggerVersionEntries;
            connection.TriggerStatementLocks = outerTriggerLocks;
            connection.TriggerUnitSavepoints = outerSavepoints;
            // An error out of these bodies that dooms the unit dooms it for
            // the body around them too.
            connection.TriggerUnitDoomed = outerDoomed || (sameUnit && connection.TriggerUnitDoomed);
            identityScope.Exit(IdentityScopeKind.Trigger);
        }
    }

    /// <summary>
    /// Runs one trigger body in a child <see cref="BatchContext"/>: nesting-cap
    /// check, frame push, <c>WITH EXECUTE AS</c> impersonation, body dispatch,
    /// the Msg 3616 swallowed-error check, and the unwinding. Shared by the DML
    /// fire loop (<see cref="RunTriggerBodies"/>) and the DDL one
    /// (<c>FireDdlTriggers</c>), which differ only in the frame they hand it and
    /// the atomic scope they publish around the whole set.
    /// </summary>
    /// <param name="outerBatch">The firing statement's batch, which buffers any result sets the body yields.</param>
    /// <param name="bodyDatabase">
    /// The database the body resolves names in — the trigger's own, which is
    /// the firing statement's only until a three-part name mutates another
    /// database. Probe-confirmed against SQL Server 2025: a trigger fired by
    /// <c>INSERT other.dbo.t</c> reads <c>DB_NAME()</c> as <c>other</c> (and
    /// <c>ORIGINAL_DB_NAME()</c> as the session's), so its unqualified writes
    /// land in the table's database, not the caller's.
    /// </param>
    /// <param name="frame">The pseudo-table / event-data frame the body resolves against.</param>
    /// <param name="bodyText">Raw body source, re-tokenized in the child batch.</param>
    /// <param name="bodyLineOffset">Newlines from the CREATE verb to the body, for error-line attribution.</param>
    /// <param name="triggerName">The trigger's unqualified name, reported as <c>ERROR_PROCEDURE</c>.</param>
    /// <param name="objectId">The trigger's object id, pushed on the in-flight stack.</param>
    /// <param name="countsAsAfterFrame">
    /// Whether the frame this body pushes counts as an AFTER-trigger frame for
    /// the <c>nested triggers</c> rule — true only for AFTER DML triggers.
    /// </param>
    /// <param name="affectedRowCount">The firing statement's row count, which <c>@@ROWCOUNT</c> reads on body entry.</param>
    /// <param name="usesQuotedIdentifier">
    /// The trigger's creation-time <c>QUOTED_IDENTIFIER</c> capture, which the
    /// body parses under instead of the firing session's setting.
    /// </param>
    /// <param name="usesAnsiNulls">The trigger's creation-time <c>ANSI_NULLS</c> capture, applied the same way.</param>
    private void RunOneTriggerBody(
        BatchContext outerBatch,
        Database bodyDatabase,
        TriggerFrame frame,
        string bodyText,
        int bodyLineOffset,
        string triggerName,
        int objectId,
        bool countsAsAfterFrame,
        int affectedRowCount,
        bool usesQuotedIdentifier,
        bool usesAnsiNulls)
    {
        var connection = outerBatch.Connection;
        if (connection.NestingLevel >= SimulatedDbConnection.MaxNestingLevel)
            throw SimulatedSqlException.MaximumNestingLevelExceeded();

        connection.LastStatementRowCount = affectedRowCount;
        connection.LastErrorNumber = 0;

        var savedImpersonationDepth = connection.Security.ImpersonationDepth;
        // A DML trigger is owned through its table, which is whose rights its
        // body's ownership chain carries; a DDL trigger keeps the legacy chain.
        int? chainOwner = frame.Trigger is { } dmlTrigger ? Ownership.EffectiveOwnerId(bodyDatabase, dmlTrigger) : null;
        var savedBodyErrorRaised = connection.TriggerBodyErrorRaised;
        var savedTransactionEnded = connection.TriggerTransactionEnded;
        // The body resolves names in the trigger's own database — the session's
        // unless the firing statement wrote through a three-part name.
        var moduleScope = default(ModuleDatabaseScope);
        // A trigger body parses under the QUOTED_IDENTIFIER captured at its
        // CREATE, not the firing session's (probe-confirmed). Swapping the
        // session flag rather than seeding the child parser directly is what
        // carries the setting to everything downstream of the body — dynamic
        // SQL it EXECs, the plan-cache key, and the Msg 1934 gates — all of
        // which read the connection.
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        var savedAnsiNulls = connection.AnsiNulls;
        // SET NOCOUNT inside a trigger body reverts at trigger exit
        // (probe-confirmed): the near-universal `set nocount on` opening a
        // trigger leaves the firing statement's own count intact and doesn't
        // follow the session out.
        var savedNoCount = connection.NoCount;
        var enteredCursorCount = connection.DeclaredCursorCount;
        // XACT_ABORT / ROWCOUNT / DATEFIRST are body-scoped the same way
        // (probe-confirmed against SQL Server 2025 for a procedure body, whose
        // scoping a trigger body shares).
        var savedOptions = new SimulatedDbConnection.SessionOptionScope(connection);
        // A body starts under XACT_ABORT ON whatever the session says, so an
        // error it leaves unhandled — or one from a procedure or dynamic SQL it
        // calls — ends the firing batch and rolls the transaction back, while
        // RAISERROR stays exempt and a body's own SET XACT_ABORT OFF takes
        // effect (@@OPTIONS reads 16384 in the body; probed 2026-09-24
        // against SQL Server 2025).
        var savedCaller = connection.DdlTriggerCaller;
        if (frame.DdlTrigger is not null)
            connection.DdlTriggerCaller = (connection.OpenTryFrames, connection.XactAbort);
        connection.XactAbort = true;
        BatchContext? innerBatch = null;
        SimulatedDbCommand? bodyCommand = null;
        CachedModuleCall? planCall = null;
        try
        {
            moduleScope = ModuleDatabaseScope.Enter(connection, bodyDatabase);
            connection.QuotedIdentifiers = usesQuotedIdentifier;
            connection.AnsiNulls = usesAnsiNulls;
            connection.NestingLevel++;
            connection.TriggerNestLevel++;
            connection.FiringTriggers.Add((objectId, countsAsAfterFrame, frame.DdlTrigger is not null));
            connection.TriggerBodyErrorRaised = false;
            connection.TriggerTransactionEnded = false;
            // A DML trigger's WITH EXECUTE AS: run the body as the impersonated
            // principal (OWNER → the table's owner, SELF → the creator, CALLER →
            // no-op, named user → that principal); unwound in the finally below.
            // A server-scope trigger's names a login instead.
            if (frame.Trigger is { } executeAsTrigger)
                PushModuleExecuteAsFrame(connection, executeAsTrigger.ExecuteAsClause, executeAsTrigger.ExecuteAsPrincipalId, connection.CurrentDatabase, chainOwner ?? Database.DboPrincipalId);
            else if (frame.DdlTrigger is { IsServerScoped: true, ExecuteAsLoginName: { } executeAsLogin })
                PushServerTriggerExecuteAsFrame(connection, executeAsLogin, bodyDatabase);
            if (!string.IsNullOrEmpty(bodyText))
            {
                // Handed back to the session with ReturnBodyCommand, never disposed.
                bodyCommand = connection.RentBodyCommand(bodyText);
                innerBatch = new BatchContext(bodyCommand, frame)
                {
                    // Trigger-body errors report a CREATE-relative line and
                    // carry the trigger's UNQUALIFIED name (probe-confirmed:
                    // ERROR_PROCEDURE / SqlError.Procedure = "tr", not
                    // "dbo.tr" — the one asymmetry from stored procedures).
                    LineOffset = bodyLineOffset,
                    ErrorProcedureName = triggerName,
                    ContinueOnError = ContinuesCalledBatch(outerBatch),
                    OwnershipChainOwnerId = chainOwner,
                    ModuleObjectId = objectId,
                    ModuleDefinitionText = frame.Trigger?.DefinitionText,
                    // A DDL trigger has no schema of its own.
                    ModuleSchema = frame.Trigger?.Schema,
                    // The body writes inside the firing statement's
                    // transaction, so a system-versioned table it changes
                    // takes that statement's time (probed 2026-10-04 against
                    // SQL Server 2025).
                    FiringStatementSystemTimeUtc = outerBatch.SystemTimeUtc,
                    VariableEncryption = ((SchemaObject?)frame.Trigger ?? frame.DdlTrigger) is { } fired ? this.EncryptionOf(outerBatch, fired) : null,
                };
                // The firing statement's reads report ahead of the body, whose
                // compile STATISTICS TIME reports first (probed 2026-09-28
                // against SQL Server 2025).
                var compileAt = -1;
                if (ReportsStatistics(outerBatch) && (connection.StatisticsIo || connection.StatisticsTime))
                {
                    foreach (var queued in DrainPendingMessages(connection))
                        (outerBatch.PendingTriggerOutcomes ??= []).Add(queued);
                    QueueIoReport(outerBatch);
                    foreach (var queued in DrainPendingMessages(connection))
                        (outerBatch.PendingTriggerOutcomes ??= []).Add(queued);
                    if (connection.StatisticsTime)
                        compileAt = outerBatch.PendingTriggerOutcomes?.Count ?? 0;
                }
                // A DML trigger's body compiles as it first fires, unless its
                // plan stands; what it couldn't inline goes out first. An error
                // compiling it ends the firing statement as one its body raised
                // under the body's XACT_ABORT ON would, so a TRY around the
                // statement catches it (probed 2026-10-01 against SQL Server
                // 2025).
                if (frame.Trigger is { } compiled)
                {
                    innerBatch.StatementPlanModule = compiled;
                    if (this.CompileModuleBody(innerBatch, bodyDatabase, ref compiled.CompiledPlan, compiled.Parent, recompile: false, keepsPlan: true, out var compileError) is { } failures)
                        (outerBatch.PendingTriggerOutcomes ??= []).AddRange(CompileFailuresSent(innerBatch, failures));
                    if (compileError is not null)
                    {
                        ApplyXactAbortPromotion(connection, compileError);
                        compileError.EndedCalledBatch = true;
                        compileError.EndedCalledBatchIn = innerBatch;
                        throw compileError;
                    }
                    planCall = BeginCachedModuleCall(outerBatch, innerBatch, compiled, CachedPlanKind.Trigger, compiled.CompiledPlan);
                }
                var parser = innerBatch.Parser;
                parser.MoveNextOptional();
                // A firing statement running on a thread of its own sends what
                // the body produces as it produces it, the body's rows going
                // out as its client reads them (probed 2026-10-09 against SQL
                // Server 2025).
                var sending = compileAt < 0 ? SendingCoroutine(outerBatch) : null;
                if (sending is not null)
                    innerBatch.CallerStreams = innerBatch.StreamsResultRows = true;
                foreach (var bodyOutcome in DispatchStatementsUntil(innerBatch, endKeyword: null))
                {
                    // A body's result sets, messages, continued-past errors and
                    // row counts all reach the client ahead of the firing
                    // statement's own on real — so an INSERT whose trigger
                    // writes two rows reports four to ExecuteNonQuery unless the
                    // body sets NOCOUNT (probed 2026-09-26) — so buffer them in
                    // order for the dispatcher to yield when the statement
                    // completes, unless they go out as they come.
                    if (sending is null)
                    {
                        (outerBatch.PendingTriggerOutcomes ??= []).Add(bodyOutcome);
                        continue;
                    }
                    // What the firing statement queued goes first, as it would
                    // ahead of the buffered outcomes.
                    foreach (var queued in DrainPendingMessages(connection))
                        sending.Send(queued);
                    if (outerBatch.PendingTriggerOutcomes is { Count: > 0 } pending)
                    {
                        outerBatch.PendingTriggerOutcomes = null;
                        foreach (var queued in pending)
                            sending.Send(queued);
                    }
                    sending.Send(bodyOutcome);
                }
                if (compileAt >= 0)
                    (outerBatch.PendingTriggerOutcomes ??= []).Insert(compileAt, new SimulatedInfoOutcome(CompileTime(innerBatch, clock: null, innerBatch.LastTopLevelStatementLine + innerBatch.LineOffset, triggerName)));
                // Real aborts the batch when any error of severity >= 11
                // was raised while the body ran, even one the body's own
                // TRY / CATCH swallowed — the swallow doesn't save it.
                if (connection.TriggerBodyErrorRaised)
                    throw SimulatedSqlException.ErrorRaisedDuringTriggerExecution();
                // A body that ended the transaction and began another leaves
                // the statement standing (probed 2026-09-28 against SQL Server
                // 2025); only one that returns with none open aborts the batch.
                if (connection.TriggerTransactionEnded)
                {
                    if (connection.CurrentTransaction is null)
                        throw SimulatedSqlException.TransactionEndedInTrigger(frame.Trigger is null ? (byte)2 : (byte)1);
                    connection.TriggerReplacedTransaction = true;
                }
                // The firing statement leaves @@ERROR as the body's last
                // statement did, so a RAISERROR closing it is what the caller's
                // `IF @@ERROR <> 0` sees (probed 2026-12-29 against SQL Server
                // 2025).
                outerBatch.CurrentStatement.SuppressErrorReset = true;
            }
            else if ((frame.Trigger?.ClrEntry ?? frame.DdlTrigger?.ClrEntry) is { } clrEntry)
            {
                RunClrTrigger(outerBatch, frame, clrEntry, triggerName);
            }
        }
        catch (SimulatedSqlException ex)
        {
            ex.EndedTriggerBody = true;
            DropCursorsCutShort(connection, ex, enteredCursorCount);
            throw;
        }
        finally
        {
            if (innerBatch is not null)
            {
                EndCachedModuleCall(innerBatch, planCall);
                TeardownFrameCursors(innerBatch);
            }
            moduleScope.Exit();
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
            connection.NoCount = savedNoCount;
            savedOptions.Restore(connection);
            connection.DdlTriggerCaller = savedCaller;
            connection.NestingLevel--;
            connection.TriggerNestLevel--;
            connection.FiringTriggers.RemoveAt(connection.FiringTriggers.Count - 1);
            // Local temp tables the trigger body created are dropped at
            // trigger exit (probe-confirmed Msg 208 afterward — module-
            // scoped lifetime, same as procs / dynamic SQL).
            innerBatch?.DropScopedTempTables();
            if (bodyCommand is not null)
                connection.ReturnBodyCommand(bodyCommand);
            connection.Security.RevertTo(savedImpersonationDepth);
            connection.TriggerBodyErrorRaised = savedBodyErrorRaised;
            connection.TriggerTransactionEnded = savedTransactionEnded;
        }
    }

    /// <summary>
    /// The thread of its own a trigger's firing statement runs on, which the
    /// body's outcomes go out of as it produces them; null when the statement
    /// runs on its caller's. A statement of a trigger body — or of a procedure
    /// or dynamic batch one calls — whose outcomes go straight out sends what
    /// the trigger it fires produces through the same thread, so a nested
    /// trigger's rows go out as its client reads them too, as real's do
    /// (probed 2026-10-09 against SQL Server 2025: a reader two rows into the
    /// rows of a trigger fired by another trigger's INSERT held the twenty
    /// keys of its window under REPEATABLE READ, the inner body's statements
    /// after its SELECT and the outer body's after its INSERT not yet run).
    /// </summary>
    private static StatementCoroutine? SendingCoroutine(BatchContext firing) =>
        firing.StatementCoroutine is { OnStatementThread: true } coroutine ? coroutine
        : firing is { StreamsResultRows: true, IsSkipping: false, ResultSetsSink: null, Connection.InsertExecTarget: null }
            && firing.StreamingFrames == firing.FramedStatementDepth - 1
            && StatementCoroutine.Running is { OnStatementThread: true } running
            ? running
            : null;

    /// <summary>
    /// Fast-path predicate: returns true when at least one enabled
    /// AFTER trigger of the requested action exists for the given
    /// table. DML sites consult this before bothering to capture full
    /// per-row snapshots for the inserted / deleted pseudo-tables.
    /// </summary>
    internal static bool HasAfterTrigger(BatchContext batch, HeapTable table, TriggerActions action) =>
        HasTrigger(batch, table, action, TriggerTiming.After);

    /// <summary>
    /// Fast-path predicate: returns true when an enabled INSTEAD OF
    /// trigger of the requested action exists for <paramref name="parent"/>
    /// (a <see cref="HeapTable"/> or a <see cref="View"/>). The caller
    /// uses this to short-circuit the heap-write path and route to
    /// <see cref="TryFireInsteadOfTrigger"/>.
    /// </summary>
    internal static bool HasInsteadOfTrigger(BatchContext batch, SchemaObject parent, TriggerActions action) =>
        HasTrigger(batch, parent, action, TriggerTiming.InsteadOf);

    /// <summary>
    /// The view whose <c>INSTEAD OF</c> trigger takes a write through
    /// <paramref name="view"/>, when it has one for <paramref name="action"/>;
    /// null when the write is the base table's to take, and so its trigger's: a
    /// table's fires for a write through a view or CTE as for one that names it
    /// (probed 2026-12-26 against SQL Server 2025).
    /// </summary>
    private static View? ViewWithInsteadOf(BatchContext batch, View? view, TriggerActions action) =>
        view is not null && HasInsteadOfTrigger(batch, view, action) ? view : null;

    /// <summary>
    /// Raises Msg 334 when a DML statement's <c>OUTPUT</c> clause returns rows
    /// to the client and <paramref name="parent"/> carries an enabled trigger
    /// for <paramref name="action"/>. A no-op when the statement has no OUTPUT
    /// or sends it <c>INTO</c> a destination.
    /// </summary>
    /// <param name="batch">The executing batch, for the trigger lookup.</param>
    /// <param name="parent">The DML target, or <c>null</c> when unresolved.</param>
    /// <param name="action">The statement's own DML action.</param>
    /// <param name="targetAsWritten">
    /// The target exactly as the statement names it — real echoes the written
    /// reference, and MERGE echoes its alias.
    /// </param>
    /// <param name="outputReturnsToClient">
    /// True when an OUTPUT clause was given without <c>INTO</c>.
    /// </param>
    internal static void RejectClientOutputOnTriggeredTarget(
        BatchContext batch, SchemaObject? parent, TriggerActions action, string targetAsWritten, bool outputReturnsToClient)
    {
        // A nested write's OUTPUT goes to the INSERT reading it.
        if (!outputReturnsToClient || parent is null || batch.Parser.NestedWrite is not null)
            return;
        if (HasTrigger(batch, parent, action, TriggerTiming.After) || HasTrigger(batch, parent, action, TriggerTiming.InsteadOf))
            throw SimulatedSqlException.OutputWithoutIntoOnTriggeredTarget(targetAsWritten);
    }

    private static bool HasTrigger(BatchContext batch, SchemaObject parent, TriggerActions action, TriggerTiming timing)
    {
        // Triggers the nesting rules suppress are excluded — for AFTER, so the
        // DML site skips the per-row snapshot capture it would only feed to a
        // trigger that isn't going to run. For INSTEAD OF the exclusion is
        // load-bearing: a body that issues DML against its own target must
        // reach the heap, because the trigger can't run a second time.
        // Probe-confirmed: real SQL Server's INSTEAD OF body's nested INSERT
        // writes the heap directly.
        foreach (var trigger in TriggersAttachedTo(batch, parent))
        {
            if (trigger.Timing != timing) continue;
            if ((trigger.Actions & action) == 0) continue;
            if (trigger.IsDisabled) continue;
            if (!CanFireTrigger(batch, trigger)) continue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Every DML trigger attached to <paramref name="parent"/>, enabled or not,
    /// in no particular order. DML asks this several times per statement, so
    /// the walk over every schema's <see cref="Schema.Triggers"/> it stands for
    /// is kept on the parent (<see cref="SchemaObject.AttachedTriggers"/>)
    /// until the next <see cref="SchemaVersion"/> bump.
    /// </summary>
    /// <remarks>
    /// That stamp is sound because everything that changes which triggers a
    /// parent carries bumps it: the CREATE / ALTER / DROP dispatch arm once the
    /// statement has run (<c>ALTER VIEW</c> reseating triggers onto the
    /// replacement view, a <c>DROP TABLE</c> cascade and <c>ALTER SCHEMA …
    /// TRANSFER</c> included) and the undo of a rolled-back DDL statement.
    /// The version is read before the walk, so a change racing it is stamped
    /// older and rebuilt on the next read. What a trigger's own state decides —
    /// enabled or not, its firing order — is read off the trigger at each use
    /// and never memoized.
    /// </remarks>
    internal static Trigger[] TriggersAttachedTo(BatchContext batch, SchemaObject parent)
    {
        // A table variable (inserted / deleted included) never carries one.
        if (parent is HeapTable { IsTableVariable: true })
            return [];
        var simulation = batch.Connection.Simulation;
        var version = Volatile.Read(ref simulation.SchemaVersion);
        if (parent.AttachedTriggers is { } memo && memo.SchemaVersion == version)
            return memo.Triggers;

        var attached = new List<Trigger>();
        foreach (var (_, schema) in batch.DatabaseFor(parent).Schemas)
        {
            foreach (var (_, trigger) in schema.Triggers)
            {
                if (ReferenceEquals(trigger.Parent, parent))
                    attached.Add(trigger);
            }
        }
        Trigger[] triggers = [.. attached];
        parent.AttachedTriggers = new(version, triggers);
        return triggers;
    }

    /// <summary>
    /// Whether <paramref name="trigger"/> fires given what's already running on
    /// the connection — the two rules below, both probed against SQL Server 2025.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>Direct recursion.</strong> With the database's
    /// <c>RECURSIVE_TRIGGERS</c> off (the default), a trigger whose body's DML
    /// would re-fire that same trigger is skipped and the DML reaches the heap.
    /// The test is the <em>innermost</em> firing trigger, not the whole stack:
    /// real re-fires a trigger sitting further up (T1's trigger writes T2, whose
    /// trigger writes T1, whose trigger runs again), and a stored procedure
    /// between the body and the DML doesn't launder the recursion either.
    /// Turning <c>RECURSIVE_TRIGGERS</c> on lifts the rule for AFTER triggers
    /// only — an INSTEAD OF trigger never re-fires itself whatever the setting,
    /// since real processes its body's DML against its own target as if the
    /// table had no INSTEAD OF trigger.
    /// </para>
    /// <para>
    /// <strong>Nested triggers.</strong> With the <c>nested triggers</c> server
    /// option off, an AFTER trigger doesn't fire while any AFTER trigger is
    /// running up the stack — only the first AFTER level runs. INSTEAD OF
    /// triggers are exempt and nest normally, and an AFTER trigger underneath
    /// nothing but INSTEAD OF frames still fires.
    /// </para>
    /// </remarks>
    private static bool CanFireTrigger(BatchContext batch, Trigger trigger)
    {
        var stack = batch.Connection.FiringTriggers;
        if (stack.Count == 0)
            return true;

        if (trigger.Timing == TriggerTiming.After)
        {
            if (!batch.Connection.NestedTriggersThisRequest)
            {
                foreach (var (_, isAfter, _) in stack)
                {
                    if (isAfter)
                        return false;
                }
                return true;
            }

            if (batch.CurrentDatabase.RecursiveTriggers)
                return true;
        }

        return stack[^1].ObjectId != trigger.ObjectId;
    }

    /// <summary>
    /// Builds the inserted / deleted pseudo-table for a single trigger
    /// fire. The pseudo HeapTable carries the supplied column array
    /// (parent table columns for a table target, view OutputColumns for
    /// a view target) and gets a fresh empty heap that this method
    /// populates by encoding each supplied row, last first when
    /// <paramref name="reversed"/>.
    /// <see cref="HeapTable.IsTableVariable"/> is set so inserts bypass
    /// identity/default re-running and aren't tracked in the regular
    /// transaction undo log.
    /// </summary>
    private static HeapTable MaterializePseudoTable(HeapColumn[] columns, string name, List<SqlValue[]> rows, BatchContext outerBatch, bool reversed = false)
    {
        var pseudo = new HeapTable(
            name,
            columns,
            objectId: outerBatch.CurrentDatabase.AllocateObjectId(),
            schemaId: Database.DboSchemaId,
            createDate: outerBatch.CurrentStatement.UtcNow,
            isTableVariable: true)
        {
            StandInNames = outerBatch.CurrentDatabase.Collation,
        };
        EncodePseudoRows(pseudo, pseudo.Heap, rows, reversed);
        return pseudo;
    }

    /// <summary>
    /// Writes <paramref name="rows"/> into <paramref name="heap"/> in
    /// <paramref name="pseudo"/>'s stored layout, last first when
    /// <paramref name="reversed"/>.
    /// </summary>
    private static void EncodePseudoRows(HeapTable pseudo, Heap heap, List<SqlValue[]>? rows, bool reversed)
    {
        if (rows is null)
            return;
        for (var i = 0; i < rows.Count; i++)
        {
            var stored = ProjectStoredValuesForColumns(pseudo.Columns, pseudo.StorageOrdinals, rows[reversed ? rows.Count - 1 - i : i]);
            _ = heap.Insert(RowEncoder.EncodeRow(pseudo.StoredColumns, stored, heap), undoLog: null);
        }
    }

    /// <summary>
    /// Projects a per-column-array row to the stored-column subset.
    /// Mirrors <c>ProjectStoredValues</c> but takes the column array and
    /// storage ordinals directly so it works for view-shaped pseudo-tables
    /// (whose OutputColumns are all <see cref="HeapColumn.IsStored"/> = true,
    /// making this a straight copy in practice but defensive against future
    /// non-stored projection columns).
    /// </summary>
    private static SqlValue[] ProjectStoredValuesForColumns(HeapColumn[] columns, int[] storageOrdinals, SqlValue[] fullRow)
    {
        var stored = new SqlValue[columns.Length == storageOrdinals.Length
            ? CountStored(storageOrdinals)
            : storageOrdinals.Length];
        for (var i = 0; i < storageOrdinals.Length; i++)
        {
            var s = storageOrdinals[i];
            if (s >= 0)
                stored[s] = fullRow[i];
        }
        return stored;
    }

    private static int CountStored(int[] storageOrdinals)
    {
        var n = 0;
        for (var i = 0; i < storageOrdinals.Length; i++)
        {
            if (storageOrdinals[i] >= 0) n++;
        }
        return n;
    }
}
