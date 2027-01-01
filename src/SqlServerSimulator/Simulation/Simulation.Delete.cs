using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// A parenthesized list directly after a <c>DELETE</c> target is a legacy
    /// hint list real refuses, so a query there is the syntax error at its
    /// <c>SELECT</c> rather than the next statement (probed 2026-10-01 against
    /// SQL Server 2025: <c>DELETE t (SELECT 2)</c> is Msg 156). Leaves the
    /// cursor on the target's name.
    /// </summary>
    private static void RejectQueryAfterDeleteTarget(ParserContext context)
    {
        var onTarget = context.SaveCheckpoint();
        if (context.GetNextOptional() is Operator { Character: '(' })
        {
            if (context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Select })
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        context.RestoreCheckpoint(onTarget);
    }

    /// <summary>
    /// Parses and executes <c>DELETE [FROM] &lt;table&gt; [WHERE pred]</c>
    /// (single-table form), <c>DELETE [FROM] &lt;alias&gt; FROM &lt;table&gt; AS &lt;alias&gt; [WHERE]</c>
    /// (single-source EF7+ <c>ExecuteDelete</c> form), and the joined-source
    /// form (<c>DELETE [FROM] &lt;alias&gt; FROM t AS &lt;alias&gt; JOIN u AS b ON ... [WHERE]</c>)
    /// that EF Core emits for <c>ExecuteDelete</c> over collection navigations.
    /// Rows matching the predicate are tombstoned at the page level.
    /// </summary>
    /// <remarks>
    /// In the joined-source form, the same target row may surface in
    /// multiple join tuples; SQL Server deletes each unique target exactly
    /// once (probe-confirmed). The simulator dedupes by (page, slot)
    /// during enumeration to match.
    /// </remarks>
    private static SimulatedStatementOutcome ParseDelete(ParserContext context)
    {
        // Real binds FROM, then WHERE, then OUTPUT (probed 2026-09-27).
        context.Batch.BindErrors?.OpenScope(context.Token);
        context.MoveNextRequired();
        var top = Selection.ParseDmlTopClause(context);
        if (context.Token is ReservedKeyword { Keyword: Keyword.From })
            context.MoveNextRequired();

        var target = ParseDmlTarget(context, RemoteWriteKind.Delete);
        var (leadingIdent, remoteWrite, leadingView, leadingTable) = (target.Name, target.Remote, target.View, target.Table);
        RejectQueryAfterDeleteTarget(context);
        if (leadingView is not null && RouteViewWrite(context.Batch, leadingView, TriggerActions.Delete) == DmlViewRoute.Refused)
        {
            if (LoneTableTarget(context.Batch, leadingView, leadingIdent) is { } lone)
                (leadingView, leadingTable) = (lone, lone.BaseTable);
        }
        if (leadingView is { BaseTable: null } && RouteViewWrite(context.Batch, leadingView, TriggerActions.Delete) == DmlViewRoute.Refused)
        {
            var refusal = NonUpdatableViewError(leadingView, leadingIdent.ToString(), delete: true);
            context.MoveNextOptional();
            return ReadPastRefusedViewWrite(context, leadingIdent, leadingView, refusal, isUpdate: false) ? new SimulatedNonQuery(0) : throw refusal;
        }
        context.MoveNextOptional();
        var targetHints = Selection.ParseOptionalTableHints(context, allowLegacyParenForm: false);
        Selection.ValidateDmlTargetHints(targetHints, leadingIdent.ToString(), "DELETE");
        // A write's target takes no NOEXPAND, an indexed view's included
        // (probed 2026-10-04 against SQL Server 2025).
        if (targetHints.NoExpand)
            throw SimulatedSqlException.NoExpandHintInvalid(leadingIdent.ToString(), state: 1);
        // A target the FROM clause names — an alias, or a view written through
        // in a join — is read from that clause ahead of the OUTPUT clause,
        // which binds against the table it reaches.
        var preParsedFrom = remoteWrite is null && (leadingTable is null || leadingView is not null || context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output })
            ? Selection.PreParseMutationFrom(context, fromCursor: true)
            : null;
        if (leadingView is not null && preParsedFrom is not null && AliasesPastView(context, preParsedFrom, leadingIdent))
            (leadingView, leadingTable) = (null, null);
        if (preParsedFrom is not null && (leadingView is not null || AliasesAView(context, preParsedFrom, leadingIdent, leadingTable)))
            return ExecuteJoinedViewTargetDelete(context, leadingIdent, leadingView, top, preParsedFrom);
        // An INSTEAD OF DELETE trigger on a view takes the write whatever the
        // view's shape, reading the view's own rows.
        if (leadingView is not null && RouteViewWrite(context.Batch, leadingView, TriggerActions.Delete) == DmlViewRoute.InsteadOf)
            return ExecuteInsteadOfViewDelete(context, leadingIdent, leadingView, top, SerializesWrite(targetHints, leadingView));
        if (leadingView is { PartitionedBase: not null })
            return ExecutePartitionedViewDelete(context, leadingIdent, leadingView, top, from: null, targetIndex: 0);
        // Lock the resolved DELETE target. The multi-source alias form, whose
        // leadingTable is null, locks it once the FROM clause has named it.
        if (leadingTable is not null)
        {
            LockWriteTable(context.Batch, leadingTable, "DELETE", hints: targetHints, through: leadingView);
            context.Batch.RejectReferentialDeleteIntoVectorIndex(leadingTable);
        }

        if (remoteWrite is not null)
            SettleRemoteMutation(context, remoteWrite, remoteWrite);
        // INSERTED isn't a valid qualifier in DELETE OUTPUT (probe-confirmed
        // Msg 4104).
        var output = ParseMutationOutput(context, leadingIdent, JoinedTargetTable(context, preParsedFrom, leadingIdent, leadingTable), leadingView, TriggerActions.Delete, preParsedFrom);

        if (context.Token is ReservedKeyword { Keyword: Keyword.From })
            return ExecuteJoinedDelete(context, leadingIdent, leadingTable, output, top, preParsedFrom);

        var table = RequireMutationTable(context, leadingIdent, leadingTable, "DELETE");
        return ExecuteDeleteAgainstTable(context, leadingIdent, table, output, top, SerializesWrite(targetHints, leadingView), leadingView);
    }

    /// <summary>
    /// Single-table no-FROM execution path: iterates the target heap directly,
    /// tombstones matching rows, and projects OUTPUT.DELETED if requested.
    /// </summary>
    private static SimulatedStatementOutcome ExecuteDeleteAgainstTable(
        ParserContext context,
        MultiPartName targetName,
        HeapTable table,
        OutputProjection? output,
        Selection.DmlTopLimit? top,
        bool? serializableHint,
        View? sourceView = null)
    {
        BooleanExpression? where = null;
        List<string>? targetReads = null;
        PositionedCursorTarget? positionedCursor = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Where })
        {
            context.Batch.BindErrors?.EnterClause(context.Token, BindClause.Where);
            context.MoveNextRequired();
            if (context.Token is ReservedKeyword { Keyword: Keyword.Current })
            {
                positionedCursor = ParseWhereCurrentOf(context, table, assignedColumns: null, sourceView);
            }
            else
            {
                using var scope = EnterTargetScope(context, targetName, table, sourceView);
                using var notingReads = ParserScope.Enter(ref context.TargetReads, targetReads = []);
                where = Selection.OrderedForSeeks(Selection.ParseAndBindPredicate(context, Selection.TargetColumnTypeResolver(context.CurrentDatabase, targetName, table, sourceView)), table);
            }
        }
        Selection.ParseOptionalDmlOptionClause(context);
        if (sourceView is null)
            LoadPredicateStatistics(context.Batch, table, where);

        var plan = new DeletePlan(targetName, table, where, positionedCursor, output, top, serializableHint, sourceView, targetReads);
        return NoteDmlPlan(
            context,
            plan,
            admitted: positionedCursor is null && AdmitsDmlPlan(context.Batch, table, sourceView, output))
            ? RunDelete(context, plan)
            : UnranNestedWrite;
    }

    /// <summary>
    /// A single-table <c>DELETE</c>'s parse, which <see cref="RunDelete"/>
    /// executes — once as the statement parses, and again for each replay of
    /// a cached plan.
    /// </summary>
    private sealed class DeletePlan(
        MultiPartName targetName,
        HeapTable table,
        BooleanExpression? where,
        PositionedCursorTarget? positionedCursor,
        OutputProjection? output,
        Selection.DmlTopLimit? top,
        bool? serializableHint,
        View? sourceView,
        List<string>? targetReads) : DmlStatementPlan
    {
        /// <summary>The target's columns the <c>WHERE</c> reads, a subquery's correlated references included (<see cref="ParserContext.TargetReads"/>).</summary>
        public readonly List<string>? TargetReads = targetReads;
        public readonly MultiPartName TargetName = targetName;
        public readonly HeapTable Table = table;
        public readonly BooleanExpression? Where = where;
        public readonly PositionedCursorTarget? PositionedCursor = positionedCursor;
        public readonly OutputProjection? Output = output;
        public readonly Selection.DmlTopLimit? Top = top;
        public readonly bool? SerializableHint = serializableHint;
        public readonly View? SourceView = sourceView;

        /// <summary>Whether the <c>WHERE</c> holds a subquery, once a run writing as it sends has asked (<see cref="Simulation.ReadsSubquery"/>).</summary>
        public bool? ReadsSubquery;

        /// <summary>Whether a subquery in it may read the target, once a run has asked (<see cref="Simulation.MayReadTarget"/>).</summary>
        public bool? MayReadTarget;

        public override SimulatedStatementOutcome Run(ParserContext context) => RunDelete(context, this);
    }

    /// <summary>
    /// The execution half of a single-table <c>DELETE</c>: the permission
    /// checks, the row walk evaluating WHERE, and the commit. Reads no tokens.
    /// </summary>
    private static SimulatedStatementOutcome RunDelete(ParserContext context, DeletePlan plan)
    {
        var (targetName, table, where, positionedCursor) = (plan.TargetName, plan.Table, plan.Where, plan.PositionedCursor);
        var (output, top, serializableHint, sourceView) = (plan.Output, plan.Top, plan.SerializableHint, plan.SourceView);

        // DELETE reads the target when it has a WHERE clause, or an OUTPUT
        // clause reading DELETED — real then also requires SELECT, checked
        // first so the SELECT denial surfaces when both SELECT and DELETE are
        // missing. A bare DELETE reads nothing and needs only
        // DELETE. DELETE itself is not column-grantable, so it stays
        // object-grain; only the read-implies-SELECT is column-grain — on a
        // base table or a view, but not through a synonym, which takes no
        // column grants at all.
        var deleteSecurable = context.Batch.IsSkipping
            ? null
            : PermissionEnforcement.SecurableFor(context.Batch, targetName, (SchemaObject?)sourceView ?? table);
        if (deleteSecurable is { } audited && context.Simulation.RunningAudits is not null && !PermissionEnforcement.Applies(context.Batch, context.Batch.DatabaseFor(audited)))
            Audit.AuditSites.TargetWrite(context.Batch, audited, "DELETE", reads: where is not null, succeeded: true);
        if (deleteSecurable is View { UnstoredBody: not null } unstored)
        {
            CheckUnstoredViewWrite(context.Batch, unstored, "DELETE", assignedColumns: null);
        }
        else if (deleteSecurable is { } securable && PermissionEnforcement.MayRefuse(context.Batch, context.Batch.DatabaseFor(securable)))
        {
            var read = sourceView is not null ? new ColumnReadTarget(sourceView) : new ColumnReadTarget(table);
            where?.VisitOperandExpressions(op => op.VisitColumnReferences(read.Add));
            foreach (var name in plan.TargetReads ?? [])
                read.Add(name);
            output?.NoteTargetReads(read);
            var readDenied = securable is not Synonym
                ? PermissionEnforcement.ColumnsDenial(context.Batch, Permission.Select, read)
                : where is not null || read.Ordinals.Count > 0
                ? PermissionEnforcement.SchemaObjectDenial(context.Batch, "SELECT", securable)
                : null;
            if (PermissionEnforcement.Combine(readDenied, PermissionEnforcement.SchemaObjectDenial(context.Batch, "DELETE", securable)) is { } refusal)
                throw refusal;
        }
        // Checked even from a module body whose reference to the view is
        // chained.
        if (deleteSecurable is not null)
        {
            CheckBrokenChainMutation(context.Batch, sourceView, TriggerActions.Delete, where, rawAssignments: null, output);
            output?.CheckIntoTarget(context.Batch);
        }

        var onBase = OnBaseColumns(table, where, sourceView, out var wholeOnBase);
        if (positionedCursor is null && !FencesAsBodyReads(context.Batch, sourceView, serializableHint))
            Selection.SettleSerializableWriteFence(table, onBase, serializableHint, context.Batch);

        var storedColumns = table.StoredColumns;
        var lobStore = table.Heap;

        RowSecurity.NoteWrite(context.Batch, table);
        var deleted = new List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)>();
        var needsFull = DeleteNeedsOldRows(context.Batch, table, sourceView, output);
        var filtered = context.Batch.IsSkipping ? null : RowSecurity.For(context.Batch, table)?.Filter;
        var test = TargetRowTest.For(table, sourceView, where, context.Batch);

        if (sourceView is null && where is not null && context.Batch.WritesPastLocks(table) && Selection.WhereIsClusteredKeySeek(table, where, top))
            context.Batch.WaitForWrittenRows(table);

        // Seek the target when WHERE carries an indexable equality / range. The
        // loop re-runs WHERE below, so the seek only narrows the rows
        // considered. A cursor's row, and those of a view or CTE that numbers or
        // limits them, are found otherwise.
        // The compile walk holds no schema lock, so it doesn't read the
        // target's rows or seek cache at all: another session redefining the
        // table meanwhile left them in a layout the walk decoded wrongly.
        var target = new TargetRead(table, sourceView is null ? where : null, positionedCursor is null ? TargetSnapshot(context.Batch, table, wholeOnBase && !IsLimited(context.Batch, top) ? onBase : null) : null, top);
        if (!context.Batch.IsSkipping)
            context.Connection.LockOwner.TargetWalk = target;
        var rows = context.Batch.IsSkipping ? []
            : positionedCursor is { } positioned ? ListedTargetRows(context.Batch, table, PositionedRow(table, positioned, context.Batch), target)
            : IsRowSelective(sourceView) ? []
            : Selection.ReadTarget(table, WithSeekExcluders(onBase, sourceView), context.Batch, target);
        // Skip mode commits nothing (CommitDelete returns early) — same reason
        // the UPDATE path drops its row source, including the runtime errors a
        // never-run statement's WHERE would otherwise raise while a module body
        // binds at CREATE time.
        var readsNoRow = context.Batch.IsSkipping || DmlTopIsZero(top, context.Batch);
        if (readsNoRow)
        {
            // TOP (0) reads no row at all, so nothing per row can raise either.
            rows = [];
        }
        else if (where is not null)
        {
            // Real evaluates the WHERE's runtime constants as its plan starts,
            // so `DELETE t WHERE id = 1/0` raises over an empty table.
            RunUpdateStartupConstants(context, table, Selection.WriteStartPredicates(table, where, out _), []);
        }
        var viewRows = MaterializeRowSelectiveViewRows(context, sourceView, positionedCursor is not null, plan.TargetName, where);
        // A statement whose client reads its OUTPUT rows as they come deletes
        // each as it sends it, in the order real's plan for its shape does.
        var writeOrder = positionedCursor is null && sourceView is null && viewRows is null && !readsNoRow && WritesAsItSends(context.Batch, output, table)
            ? DeleteWriteOrder(context.Batch, table, plan.ReadsSubquery ??= ReadsSubquery([where]), top)
            : WriteOrder.WholeFirst;
        var keep = writeOrder == WriteOrder.ReadsFirst ? LockMode.Update : WalkHold(table, [], plan.MayReadTarget ??= MayReadTarget(table, [where]), top);
        // Held in U since the body read them.
        if (viewRows is not null && !readsNoRow)
            rows = ListedTargetRows(context.Batch, table, viewRows.Keys, target);
        var walkGeneration = Volatile.Read(ref table.Heap.MutationGeneration);
        var judgedRows = keep == LockMode.Update ? new List<(int PageIndex, int SlotIndex, byte[] Bytes)>() : null;
        // Real's plan for a table with no nonclustered index sends each row
        // before it deletes it, so the row a reader's window ends on is held,
        // not yet deleted.
        var sendsBeforeDeleting = writeOrder != WriteOrder.WholeFirst && SendsBeforeDeleting(context.Batch, table);
        var rowCap = readsNoRow ? int.MaxValue : DmlWalkCap(top, context.Batch);
        if (writeOrder == WriteOrder.AsRead)
            return SentAsWritten(output!, DeleteAsRead());
        var walked = false;
        try
        {
            using var walk = rows.GetEnumerator();
            while (deleted.Count < rowCap)
            {
                context.Batch.PollCancellation();
                var readAt = Volatile.Read(ref table.Heap.MutationGeneration);
                if (!walk.MoveNext())
                    break;
                var rowBytes = walk.Current;
                if (TakeRow(ref rowBytes, readAt) is not { } taken)
                    continue;
                deleted.Add(taken);
                judgedRows?.Add((taken.PageIndex, taken.SlotIndex, rowBytes));
            }
            walked = true;
        }
        finally
        {
            context.Batch.LetGoOfTargetRow(table, target);
            if (!walked)
                LetGoOfReadRows(context.Batch, table, judgedRows, from: 0);
        }

        ApplyDmlTopCap(top, deleted, context.Batch);
        LetGoOfReadRows(context.Batch, table, judgedRows, from: deleted.Count);
        if (writeOrder == WriteOrder.ReadsFirst)
        {
            CheckSnapshotConflictOnTombstonedRows(context, table, where, sourceView, target);
            return SentAsWritten(output!, DeleteReadRows());
        }
        if (judgedRows is not null)
            HoldQualifyingRows(context.Batch, table, deleted, judgedRows, walkGeneration, RowLockPurpose.Delete, (i, rowBytes) => Rejudge(deleted, i, rowBytes), TargetRowHold.Update);

        // SI writer pre-flight: scan the version chain for snapshot-visible
        // tombstoned rows. A pre-delete payload matching WHERE means
        // another tx already removed a row our snapshot still sees —
        // Msg 3960 with auto-rollback (probe-confirmed against SQL Server
        // 2025; mirrors the SI UPDATE-on-RC-deleted case). Helper lives
        // in Simulation.Update.cs and the partial-class scope shares it.
        // Skipped for positioned deletes — the cursor fixed a single live row.
        if (positionedCursor is null)
            CheckSnapshotConflictOnTombstonedRows(context, table, where, sourceView, target);

        NumberWrittenRows(context.Batch, sourceView, table, output, deleted);
        return CommitDelete(context, table, deleted, output, sourceView, rowsLocked: true);

        // Judges the row the walk met last and keeps it, judged again should
        // another session have written it first; null for a row the statement
        // doesn't delete, which it lets go.
        (int PageIndex, int SlotIndex, SqlValue[]? FullOld)? TakeRow(ref byte[] rowBytes, long readAt)
        {
            var (page, slot) = target.Rows.Newest;
            if (!JudgeRow(page, slot, rowBytes, out var fullOld))
            {
                context.Batch.LetGoOfTargetRow(table, target);
                return null;
            }
            if (!context.Batch.KeepTargetRow(table, target, keep, ref rowBytes, readAt, RowLockPurpose.Delete))
            {
                if (target.Lost)
                    return null;
                if (!JudgeRow(page, slot, rowBytes, out fullOld))
                {
                    context.Batch.LetGoOfKeptRow(table, (page, slot), keep);
                    target.KeptChanged = false;
                    return null;
                }
            }
            return (page, slot, fullOld);
        }

        // Judges the row at rows[i] again as rowBytes, replacing its entry;
        // false when it no longer qualifies.
        bool Rejudge(List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)> rows, int i, byte[] rowBytes)
        {
            var (pageIndex, slotIndex, _) = rows[i];
            if (!JudgeRow(pageIndex, slotIndex, rowBytes, out var fullOld))
                return false;
            rows[i] = (pageIndex, slotIndex, fullOld);
            return true;
        }

        // The OUTPUT rows of a statement deleting each row as the walk reaches
        // it (WriteOrder.AsRead): read, locked, deleted and sent one at a time.
        IEnumerable<byte[]> DeleteAsRead()
        {
            List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)> row = [];
            try
            {
                using var walk = rows.GetEnumerator();
                for (var written = 0; written < rowCap;)
                {
                    context.Batch.PollCancellation();
                    var readAt = Volatile.Read(ref table.Heap.MutationGeneration);
                    if (!walk.MoveNext())
                    {
                        // Asked once the walk has waited for the changes still
                        // open, each of which may be rolled back.
                        CheckSnapshotConflictOnTombstonedRows(context, table, where, sourceView, target);
                        yield break;
                    }
                    var rowBytes = walk.Current;
                    if (TakeRow(ref rowBytes, readAt) is not { } taken)
                        continue;
                    row.Clear();
                    row.Add(taken);
                    written++;
                    if (!sendsBeforeDeleting)
                    {
                        yield return OutputRowOf(CommitDelete(context, table, row, output, sourceView: null, rowsLocked: true));
                        continue;
                    }
                    CheckBeforeSending(context, table, row[0].FullOld);
                    yield return ProjectDeleteOutput(row, output!, context.Batch)[0];
                    _ = CommitDelete(context, table, row, output: null, sourceView: null, rowsLocked: true);
                }
            }
            finally
            {
                context.Batch.LetGoOfTargetRow(table, target);
            }
        }

        // The OUTPUT rows of a statement that read every row first, holding
        // each in U (WriteOrder.ReadsFirst): each deleted as it is sent.
        IEnumerable<byte[]> DeleteReadRows()
        {
            List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)> row = [];
            List<(int PageIndex, int SlotIndex, byte[] Bytes)> read = [];
            bool RejudgeRow(int at, byte[] current) => Rejudge(row, at, current);
            Func<int, byte[], bool> rejudge = RejudgeRow;
            for (var i = 0; i < deleted.Count; i++)
            {
                context.Batch.PollCancellation();
                row.Clear();
                row.Add(deleted[i]);
                read.Clear();
                read.Add(judgedRows![i]);
                HoldQualifyingRows(context.Batch, table, row, read, walkGeneration, RowLockPurpose.Delete, rejudge, TargetRowHold.Update);
                if (row.Count == 0)
                    continue;
                if (!sendsBeforeDeleting)
                {
                    yield return OutputRowOf(CommitDelete(context, table, row, output, sourceView: null, rowsLocked: true));
                    continue;
                }
                CheckBeforeSending(context, table, row[0].FullOld);
                yield return ProjectDeleteOutput(row, output!, context.Batch)[0];
                _ = CommitDelete(context, table, row, output: null, sourceView: null, rowsLocked: true);
            }
        }

        // Whether the statement deletes the row, with the full image the
        // statement keeps of it when something reads that.
        bool JudgeRow(int pageIndex, int slotIndex, byte[] rowBytes, out SqlValue[]? fullOld)
        {
            fullOld = null;
            if (test is { ComesFirst: true })
            {
                if (!test.Passes(rowBytes, (pageIndex, slotIndex)))
                    return false;
                if (!needsFull)
                    return true;
            }
            SqlValue[]? fullValues = null;
            if (where is not null || sourceView is not null || needsFull || filtered is not null)
            {
                fullValues = DecodeFullRow(table, rowBytes);
                EvaluateComputedColumns(table, fullValues, context.Batch);
            }

            // A row the table's filter predicate hides is no candidate, and is
            // judged before anything the statement itself evaluates.
            if (filtered is not null && !RowSecurity.Admits(context.Batch, table, fullValues!))
                return false;

            // View visibility filter: rows not visible in the view aren't
            // candidates for DELETE through it. AND-of-WHEREs up the chain.
            if (sourceView?.VisibilityCheck is { } vis && !vis(fullValues!, context.Batch))
                return false;

            // A windowed or row-limited target writes only to the rows its body yields.
            SqlValue[]? viewRow = null;
            if (viewRows is not null && !viewRows.TryGetValue((pageIndex, slotIndex), out viewRow))
                return false;

            if (test is { ComesFirst: false } && !test.Passes(rowBytes, (pageIndex, slotIndex)))
                return false;
            if (test is null && where is not null)
            {
                var localValues = fullValues!;
                SqlValue Resolve(MultiPartName name) => ReadTargetRowColumn(context.Batch, table, sourceView, localValues, viewRow, (pageIndex, slotIndex), name);

                if (where.Run(new RuntimeContext(Resolve, context.Batch)) != true)
                    return false;
            }

            fullOld = needsFull ? fullValues : null;
            NoteYieldedRow(context.Batch, sourceView, fullOld, viewRow);
            return true;
        }
    }

    /// <summary>
    /// Joined-source DELETE execution. Mirrors
    /// <see cref="ExecuteJoinedUpdate"/>'s shape: parses multi-source FROM,
    /// identifies target via <see cref="FindMutationTargetIndex"/>, builds
    /// the byte[]-to-(page,slot) address map, then iterates join tuples
    /// applying WHERE per tuple and deduping target deletes by address.
    /// </summary>
    private static SimulatedStatementOutcome ExecuteJoinedDelete(
        ParserContext context,
        MultiPartName leadingIdent,
        HeapTable? leadingTable,
        OutputProjection? output,
        Selection.DmlTopLimit? top,
        Selection.PreParsedFrom? preParsedFrom)
    {
        var sourcesList = preParsedFrom?.Sources ?? [];
        var joinsList = preParsedFrom?.Joins ?? [];
        var binding = preParsedFrom?.Binding;
        if (preParsedFrom is not null)
        {
            // The OUTPUT clause's binding already read the sources; resume past them.
            context.RestoreCheckpoint(preParsedFrom.After);
        }
        else
        {
            // Real leaves NEXT VALUE FOR legal in a joined UPDATE / DELETE's own
            // FROM-clause derived table, where every other derived table refuses it
            // (probe-confirmed 2026-08-05, both spellings, against the Msg 11719
            // the SELECT / INSERT … SELECT / MERGE … USING forms take).
            using (ParserScope.Enter(ref context.AllowNextValueForInFromClause, true))
            {
                context.Batch.BindErrors?.EnterClause(context.Token, BindClause.From);
                binding = Selection.ParseSourcesAndJoins(context, QueryScope.Statement, sourcesList, joinsList);
            }
        }
        if (ReadJoinedTailPastMissingTarget(context, sourcesList, joinsList, leadingIdent, leadingTable))
            return new SimulatedNonQuery(0);
        var targetIndex = FindOrAppendMutationTarget(context, sourcesList, joinsList, leadingIdent, leadingTable, binding);
        // A leading name that is a table's but aliases a view, CTE or derived
        // table in the FROM clause writes through that source.
        if (output is null && sourcesList[targetIndex] is { BackingTable: null } aliased && aliased.WriteTargetView() is not null)
            return ExecuteJoinedViewTargetDelete(context, leadingIdent, leadingView: null, top, new Selection.PreParsedFrom(sourcesList, joinsList, context.SaveCheckpoint()));
        var sources = sourcesList.ToArray();
        var joins = joinsList.ToArray();

        var table = BindJoinedMutationTable(context, sources, targetIndex, "DELETE");
        context.Batch.RejectReferentialDeleteIntoVectorIndex(table);

        BooleanExpression? where = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Where })
        {
            context.Batch.BindErrors?.EnterClause(context.Token, BindClause.Where);
            context.MoveNextRequired();
            where = Selection.ParseAndBindPredicate(context, Selection.ColumnTypeResolverFor(sources), sources, joins);
        }
        Selection.ParseOptionalDmlOptionClause(context);
        BindJoinPredicates(context.Batch, sources, joins);
        Selection.ValidateForcedSeeks(context, sources, joins, where);
        LoadJoinedPredicateStatistics(context.Batch, sources, joins, where);

        // The joined sources' columns the statement never reads go uncomputed.
        List<ExpressionNode> reads = where is null ? [] : [where];
        output?.VisitExpressions(reads.Add);
        Selection.NoteMutationDemand(context.Batch, sources, joins, targetIndex, reads, dropsJoins: true);
        SettleJoinedMutation(context.Batch, sources, joins, targetIndex, reads, table, rawAssignments: null, output);

        var plan = new JoinedDeletePlan(table, sources, joins, targetIndex, where, output, top);
        return NoteDmlPlan(context, plan, admitted: AdmitsDmlPlan(context.Batch, table, view: null, output))
            ? RunJoinedDelete(context, plan)
            : UnranNestedWrite;
    }

    /// <summary>
    /// A joined <c>DELETE</c>'s parse, which <see cref="RunJoinedDelete"/>
    /// executes — once as the statement parses, and again for each replay of
    /// a cached plan.
    /// </summary>
    private sealed class JoinedDeletePlan(
        HeapTable table,
        FromSource[] sources,
        JoinSpec[] joins,
        int targetIndex,
        BooleanExpression? where,
        OutputProjection? output,
        Selection.DmlTopLimit? top) : DmlStatementPlan
    {
        public readonly HeapTable Table = table;

        /// <summary>The sources as parsed; each execution narrows and reorders a copy.</summary>
        public readonly FromSource[] Sources = sources;
        public readonly JoinSpec[] Joins = joins;
        public readonly int TargetIndex = targetIndex;
        public readonly BooleanExpression? Where = where;
        public readonly OutputProjection? Output = output;
        public readonly Selection.DmlTopLimit? Top = top;

        /// <summary>Whether the <c>WHERE</c> holds a subquery, once a run writing as it sends has asked (<see cref="Simulation.ReadsSubquery"/>).</summary>
        public bool? ReadsSubquery;

        public override SimulatedStatementOutcome Run(ParserContext context) => RunJoinedDelete(context, this);
    }

    /// <summary>
    /// The execution half of a joined <c>DELETE</c>: the join walk applying
    /// WHERE per tuple and deduping its target rows by address, and the
    /// commit. Reads no tokens.
    /// </summary>
    private static SimulatedStatementOutcome RunJoinedDelete(ParserContext context, JoinedDeletePlan plan)
    {
        // Skip mode has bound everything it needs; enumerating the join would
        // run its sources, a NEXT VALUE FOR among them.
        if (context.Batch.IsSkipping)
            return SkippedWrite(context.Batch, plan.Output);
        var (table, where, output, top) = (plan.Table, plan.Where, plan.Output, plan.Top);
        output?.CheckIntoTarget(context.Batch);
        var sources = (FromSource[])plan.Sources.Clone();
        var joins = plan.Joins;
        var targetIndex = plan.TargetIndex;
        if (where?.IsNeverTrue != true && !DmlTopIsZero(top, context.Batch))
            RunUpdateStartupConstants(context, table, JoinedPredicates(sources, joins, where), [], sources);

        Selection.SettleSerializableWriteFence(table, where, SerializesJoinedWrite(sources, targetIndex), context.Batch, sources[targetIndex].Qualifier);
        if (Selection.JoinFindsByOwnKeyEnd(table, sources, targetIndex, joins, where))
            context.Batch.CurrentStatement.KeyEndRead = table;
        // Noted before the target is read, as the plain walk notes it.
        var keysPutBack = Volatile.Read(ref table.KeysPutBack);
        // Settled ahead of the target's read, over the FROM clause as written,
        // and taken whether or not it is read by: it is the transaction's.
        var snapshot = TargetSnapshot(context.Batch, table, where: null);
        if (Selection.JoinedWriteIsClusteredKeySeek(table, sources, targetIndex, joins, where, top))
            snapshot = null;
        var targetAddresses = new RowAddressMap();
        sources[targetIndex] = sources[targetIndex].AsWriteTarget(targetAddresses, snapshot);
        // Settled over the FROM clause as written, ahead of the reordering.
        if (context.Batch.WritesPastLocks(table) && Selection.JoinedWriteIsClusteredKeySeek(table, sources, targetIndex, joins, where, top))
            context.Batch.WaitForWrittenRows(table);
        var targetWait = JoinedTargetWait(table, sources, targetIndex, joins, where, top);
        sources = Selection.PrepareMutationJoinSources(sources, ref joins, where is null ? [] : [where], ref targetIndex, MutationMayReorder(top, context.Batch), context.Batch);

        var seen = new HashSet<(int Page, int Slot)>();
        var deleted = new List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)>();
        var walkGeneration = Volatile.Read(ref table.Heap.MutationGeneration);
        var judgedRows = new List<(int PageIndex, int SlotIndex, byte[] Bytes)>();
        var needsFull = DeleteNeedsOldRows(context.Batch, table, sourceView: null, output);
        var partners = output is { ReadsPartners: true } ? new OutputPartnerRows(sources) : null;

        // Hoisted per-row scaffolding — see ExecuteJoinedUpdate.
        byte[]?[] currentTuple = [];
        var memo = new SourceColumnMemo();
        SqlValue resolveAcrossTuple(MultiPartName name) => ResolveAcrossMutationTuple(sources, currentTuple, name, context.Batch, memo);
        var runtime = new RuntimeContext(resolveAcrossTuple, context.Batch);

        if (snapshot is null)
        {
            targetAddresses.Settling = new(table, (_, image) => Rejudge(image, out var _), targetWait, keysPutBack);
            AwaitHiddenTargetRows(context.Batch, targetAddresses.Settling);
        }
        // Locking each row it reaches, a READPAST walk stops where TOP does, so
        // that the rows past it stay free.
        var lockedCap = context.Batch.WritesPastLocks(table) ? DmlWalkCap(top, context.Batch) : int.MaxValue;
        foreach (var tuple in Selection.EnumerateJoinedRows(sources, joins, context.Batch, outerResolver: null))
        {
            if (deleted.Count >= lockedCap)
                break;
            currentTuple = tuple;

            if (where is not null && where.Run(runtime) != true)
                continue;

            var targetBytes = tuple[targetIndex];
            if (targetBytes is null)
                continue;
            if (!targetAddresses.TryGet(targetBytes, out var addr))
                continue;
            if (!seen.Add(addr))
                continue;

            // Judged as another session's write leaves it, as the joined
            // UPDATE's are.
            var rowBytes = targetBytes;
            if (snapshot is null && !context.Batch.AwaitTargetRowWriters(table, addr.Page, addr.Slot, ref rowBytes, targetWait))
                continue;
            SqlValue[]? fullOld;
            if (ReferenceEquals(rowBytes, targetBytes) || rowBytes.AsSpan().SequenceEqual(targetBytes))
            {
                fullOld = FullImage(targetBytes);
            }
            else if (!Rejudge(rowBytes, out fullOld))
            {
                context.Batch.LetGoTargetRow(table, addr.Page, addr.Slot);
                continue;
            }
            deleted.Add((addr.Page, addr.Slot, fullOld));
            judgedRows.Add((addr.Page, addr.Slot, rowBytes));
            partners?.Note(addr, currentTuple);
        }

        EndTargetWalk(context.Batch, targetAddresses.Settling);

        ApplyDmlTopCap(top, deleted, context.Batch);
        // A statement whose client reads its OUTPUT rows as they come deletes
        // each as it sends it, the join read whole first.
        var writeOrder = WritesAsItSends(context.Batch, output, table)
            ? JoinedWriteOrder(DeleteWriteOrder(context.Batch, table, plan.ReadsSubquery ??= ReadsSubquery([where]), top), sources, targetIndex, table)
            : WriteOrder.WholeFirst;
        if (writeOrder != WriteOrder.WholeFirst)
        {
            judgedRows.RemoveRange(deleted.Count, judgedRows.Count - deleted.Count);
            if (writeOrder == WriteOrder.ReadsFirst)
                HoldReadRows(context.Batch, table, judgedRows);
            return SentAsWritten(output!, DeleteReadRows(SendsBeforeDeleting(context.Batch, table)));
        }
        HoldQualifyingRows(context.Batch, table, deleted, judgedRows, walkGeneration, RowLockPurpose.Delete, (i, rowBytes) => RejudgeAt(deleted, i, rowBytes), snapshot: snapshot);
        RefuseUnmet();

        return CommitDelete(context, table, deleted, output, sourceView: null, rowsLocked: true, partners);

        // Judges the row at rows[i] again as rowBytes against its partners,
        // replacing its entry; false when it no longer qualifies.
        bool RejudgeAt(List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)> rows, int i, byte[] rowBytes)
        {
            if (!Rejudge(rowBytes, out var fullOld))
                return false;
            rows[i] = (rows[i].PageIndex, rows[i].SlotIndex, fullOld);
            partners?.Note((rows[i].PageIndex, rows[i].SlotIndex), currentTuple);
            return true;
        }

        // A write that read what stands in a SNAPSHOT transaction, for the rows
        // it never met.
        void RefuseUnmet()
        {
            if (snapshot is null)
                RefuseChangedSinceSnapshot(context.Batch, table, (_, image) => Rejudge(image, out var _));
        }

        // The OUTPUT rows of a statement that read its join whole: each row
        // deleted as it is sent.
        IEnumerable<byte[]> DeleteReadRows(bool sendsBeforeDeleting)
        {
            List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)> row = [];
            List<(int PageIndex, int SlotIndex, byte[] Bytes)> read = [];
            bool RejudgeRow(int at, byte[] rowBytes) => RejudgeAt(row, at, rowBytes);
            Func<int, byte[], bool> rejudge = RejudgeRow;
            for (var i = 0; i < deleted.Count; i++)
            {
                context.Batch.PollCancellation();
                row.Clear();
                row.Add(deleted[i]);
                read.Clear();
                read.Add(judgedRows[i]);
                HoldQualifyingRows(context.Batch, table, row, read, walkGeneration, RowLockPurpose.Delete, rejudge, snapshot: snapshot);
                if (row.Count == 0)
                    continue;
                if (!sendsBeforeDeleting)
                {
                    yield return OutputRowOf(CommitDelete(context, table, row, output, sourceView: null, rowsLocked: true, partners));
                    continue;
                }
                CheckBeforeSending(context, table, row[0].FullOld);
                yield return ProjectDeleteOutput(row, output!, context.Batch, partners)[0];
                _ = CommitDelete(context, table, row, output: null, sourceView: null, rowsLocked: true);
            }
            RefuseUnmet();
        }

        // The target row's full image, when something reads it.
        SqlValue[]? FullImage(byte[] targetBytes)
        {
            if (!needsFull)
                return null;
            var fullValues = DecodeFullRow(table, targetBytes);
            EvaluateComputedColumns(table, fullValues, context.Batch);
            return fullValues;
        }

        // Whether the target row as rowBytes still qualifies, judged again
        // against its partners, with its full image.
        bool Rejudge(byte[] rowBytes, out SqlValue[]? fullOld)
        {
            foreach (var tuple in Selection.EnumerateJoinedRows(WithTargetNarrowedTo(sources, targetIndex, rowBytes), joins, context.Batch, outerResolver: null))
            {
                currentTuple = tuple;
                if (tuple[targetIndex] is { } targetBytes && (where is null || where.Run(runtime) == true))
                {
                    fullOld = FullImage(targetBytes);
                    return true;
                }
            }
            fullOld = null;
            return false;
        }
    }

    /// <summary>
    /// Whether a DELETE walk keeps each row's decoded old image for
    /// <see cref="CommitDelete"/>, which reads it for OUTPUT's and the
    /// triggers' DELETED, the history row, and the parent-side checks of
    /// incoming foreign keys and edge constraints. Those skip a row whose
    /// image is null, so every DELETE walk asks here, since one answering
    /// without the foreign-key term would tombstone a referenced row and
    /// leave its child orphaned.
    /// </summary>
    private static bool DeleteNeedsOldRows(BatchContext batch, HeapTable table, View? sourceView, OutputProjection? output) =>
        output is not null
        || HasAfterTrigger(batch, table, TriggerActions.Delete)
        || HasInsteadOfTrigger(batch, table, TriggerActions.Delete)
        || ViewWithInsteadOf(batch, sourceView, TriggerActions.Delete) is not null
        || table.SystemVersioning is not null
        || !table.IncomingForeignKeys.IsEmpty
        || table.GraphKind == GraphTableKind.Node;

    /// <summary>The logical column values of the live row at an address, computed columns included.</summary>
    private static SqlValue[] FullImageAt(HeapTable table, int pageIndex, int slotIndex, BatchContext batch)
    {
        var fullValues = DecodeFullRow(table, table.Heap.ReadSlotBytes(pageIndex, slotIndex)!);
        EvaluateComputedColumns(table, fullValues, batch);
        return fullValues;
    }

    /// <summary>
    /// Tombstones the deleted rows and emits OUTPUT.DELETED projection rows
    /// when requested. Shared between the no-FROM and joined-source paths.
    /// When an INSTEAD OF DELETE trigger is attached to the target (heap
    /// table directly, or the view passed in <paramref name="sourceView"/>),
    /// the heap-delete / AFTER-trigger path is skipped and the INSTEAD OF
    /// body fires with DELETED carrying the would-be deleted rows.
    /// </summary>
    private static SimulatedStatementOutcome CommitDelete(
        ParserContext context,
        HeapTable table,
        List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)> deleted,
        OutputProjection? output,
        View? sourceView = null,
        bool rowsLocked = false,
        OutputPartnerRows? partners = null)
    {
        if (context.Batch.IsSkipping)
            return SkippedWrite(context.Batch, output);

        var insteadOfView = ViewWithInsteadOf(context.Batch, sourceView, TriggerActions.Delete);
        var insteadOfActive = insteadOfView is not null || HasInsteadOfTrigger(context.Batch, table, TriggerActions.Delete);
        if (!insteadOfActive)
            RejectWriteToUnwritableFilegroup(table, context.Batch, "DELETE");

        // SNAPSHOT isolation write-conflict: a DELETE on a row modified
        // since this SI tx's snapshot raises Msg 3960 and auto-rolls-back.
        foreach (var (pageIndex, slotIndex, _) in deleted)
            Storage.VersionStore.CheckSnapshotUpdateConflict(context.Batch, table, (pageIndex, slotIndex), delete: true);

        if (insteadOfActive)
        {
            // OUTPUT INTO's rows land before the body runs (probed 2026-09-27
            // against SQL Server 2025); to the client it is Msg 334.
            var outputRows = output is null ? null : ProjectDeleteOutput(deleted, output, context.Batch, partners);
            FireInsteadOfDeleteTrigger(context, table, insteadOfView, deleted);
            return output is null || output.HasTarget
                ? new SimulatedNonQuery(deleted.Count)
                : new SimulatedSqlResultSet(output.Schema, output.ColumnNames, outputRows!, deleted.Count) { ColumnNullability = output.Nullability, ColumnMasks = output.Masks, ColumnWireFlags = output.WireFlags };
        }

        // A BEFORE DELETE block predicate judges each row as it stands, ahead
        // of any change.
        if (RowSecurity.For(context.Batch, table)?.BlockFor(BlockOperation.BeforeDelete) is not null)
        {
            foreach (var (pageIndex, slotIndex, fullOld) in deleted)
                RowSecurity.EnforceBlock(context.Batch, table, BlockOperation.BeforeDelete, fullOld ?? FullImageAt(table, pageIndex, slotIndex, context.Batch));
        }

        IndexUsageAccounting.NoteWrite(context.Batch, table, WriteKind.Delete, 0);
        var undoLog = table.IsTableVariable ? context.Batch.CurrentTableVarUndoLog : context.Batch.CurrentUndoLog;
        // System-versioned DELETE: copy each row's pre-delete state to
        // history with ROW END = UtcNow before tombstoning the current row.
        if (table.SystemVersioning is { } historyTable && table.PeriodColumns is { } pc)
        {
            foreach (var (_, _, oldFull) in deleted)
            {
                if (oldFull is not null)
                    WriteHistoryRow(table, historyTable, pc, oldFull, context, undoLog);
            }
        }
        foreach (var (pageIndex, slotIndex, fullOld) in deleted)
            DeleteRowAt(context, table, pageIndex, slotIndex, fullOld, undoLog, rowsLocked);

        // Incoming-FK cascade: parent-side DELETE fires the matching FK's
        // DELETE action on every child table whose FK columns reference one
        // of the deleted rows. NO ACTION raises Msg 547; CASCADE recurses;
        // SET NULL / SET DEFAULT rewrite the child's FK columns.
        if (!table.IncomingForeignKeys.IsEmpty || table.GraphKind == GraphTableKind.Node)
        {
            var oldRows = new List<SqlValue[]>(deleted.Count);
            foreach (var (_, _, oldFull) in deleted)
            {
                if (oldFull is not null)
                    oldRows.Add(oldFull);
            }
            if (oldRows.Count > 0)
                EnforceIncomingForeignKeysOnDelete(table, oldRows, context, "DELETE", depth: 0);
            if (table.GraphKind == GraphTableKind.Node)
                EnforceEdgeConstraintsOnNodeDelete(table, oldRows, context);
        }

        if (output is not null)
        {
            var rows = ProjectDeleteOutput(deleted, output, context.Batch, partners);
            // OUTPUT INTO @t suppresses the result set (probe-confirmed).
            if (!output.HasTarget)
            {
                DropCascadeTriggers(context);
                FireAfterDeleteTriggers(context, table, deleted);
                return new SimulatedSqlResultSet(output.Schema, output.ColumnNames, rows, deleted.Count) { ColumnNullability = output.Nullability, ColumnMasks = output.Masks, ColumnWireFlags = output.WireFlags };
            }
        }
        FireAfterDeleteTriggers(context, table, deleted);
        return new SimulatedNonQuery(deleted.Count);
    }

    /// <summary>
    /// Deletes one row a statement removes — a DELETE's own, or one a foreign
    /// key's or an edge constraint's cascade takes with it — as every other
    /// session must see it: change-tracked, under the row's X with its
    /// pre-image noted for the uniqueness checks and scans that wait on an
    /// uncommitted delete, and with its pre-delete version captured ahead of
    /// the tombstone, so a snapshot never misses the row before the chain
    /// carries it. <paramref name="fullOld"/> is the row's full image when the
    /// caller decoded one; <paramref name="rowLocked"/> says the caller holds
    /// the row's X already.
    /// </summary>
    internal static void DeleteRowAt(ParserContext context, HeapTable table, int pageIndex, int slotIndex, SqlValue[]? fullOld, UndoLog? undoLog, bool rowLocked = false)
    {
        table.OwningDatabase?.RejectWriteWhenReadOnly();
        if (!table.DependentIndexedViews.IsEmpty)
            NoteIndexedViewWrite(context.Batch, table, (pageIndex, slotIndex), fullOld ?? DecodeFullRow(table, table.Heap.ReadSlotBytes(pageIndex, slotIndex)!), after: null);
        table.ChangeTracking?.RecordRow(context.Batch, table, fullOld ?? DecodeFullRow(table, table.Heap.ReadSlotBytes(pageIndex, slotIndex)!), ChangeTrackingOperation.Delete);
        if (table.CaptureInstances.Length != 0)
            ChangeDataCapture.Delete(context.Batch, table, fullOld ?? DecodeFullRow(table, table.Heap.ReadSlotBytes(pageIndex, slotIndex)!));
        var lockable = IsLockableTable(table);
        var versionKept = false;
        if (lockable)
        {
            if (!rowLocked)
                context.Batch.AcquireRowLockTxScoped(table, pageIndex, slotIndex, LockMode.Exclusive, RowLockPurpose.Delete);
            context.Batch.NoteSupersededRow(table, pageIndex, slotIndex);
            if (VersionStore.WillCaptureVersions(context.Batch.DatabaseFor(table), table) && table.Heap.ReadSlotBytes(pageIndex, slotIndex) is { } oldBytes)
                versionKept = VersionStore.CaptureWrite(context.Batch, table, (pageIndex, slotIndex), (pageIndex, slotIndex), oldBytes, VersionWriteKind.Delete);
        }
        // The row's lock entry stays until its X goes (HeapTable.RetireRowLock):
        // a rollback restores the row at this address, and a session already
        // waiting on the lock then holds the row it waited for.
        var tests = 0;
        KeyGapTest? keys;
        do
        {
            keys = context.Batch.ProbeKeyLocksForDelete(table, pageIndex, slotIndex);
        }
        while (!table.Heap.TryDeleteAt(pageIndex, slotIndex, undoLog, reclaimSuperseded: !versionKept, (context.Batch, table, keys, lastTest: ++tests == MaxKeyGapTests),
            static state => state.lastTest || state.Batch.GapsStillOpen(state.table, state.keys)));
        IndexUsageAccounting.NoteWrite(context.Batch, table, WriteKind.Delete, 1);
    }

    /// <summary>
    /// Rewrites one row a foreign key's referential action changes, as an
    /// UPDATE rewrites its own: under the row's X with its pre-image noted,
    /// the new image tested against the key ranges a SERIALIZABLE reader
    /// holds, and the pre-update version captured ahead of the write.
    /// <paramref name="rowLocked"/> says the caller holds the row's X already.
    /// </summary>
    internal static void RewriteRowAt(ParserContext context, HeapTable table, int pageIndex, int slotIndex, byte[] rewritten, UndoLog? undoLog, bool rowLocked = false)
    {
        RejectLobOnEmptyFilegroup(context.Batch, table, rewritten);
        KeyGapTest? gaps = null;
        var versionKept = false;
        if (IsLockableTable(table))
        {
            if (!rowLocked)
                LockRowForImage(context.Batch, table, pageIndex, slotIndex, rewritten);
            context.Batch.NoteSupersededRow(table, pageIndex, slotIndex);
            gaps = ProbeForRewrite(context.Batch, table, pageIndex, slotIndex, rewritten);
            if (VersionStore.WillCaptureVersions(context.Batch.DatabaseFor(table), table) && table.Heap.ReadSlotBytes(pageIndex, slotIndex) is { } oldBytes)
                versionKept = VersionStore.CaptureWrite(context.Batch, table, (pageIndex, slotIndex), (pageIndex, slotIndex), oldBytes, VersionWriteKind.Update, rewritten);
        }
        _ = WriteTestedRow(context.Batch, table, pageIndex, slotIndex, rewritten, undoLog, reclaimSuperseded: !versionKept, guard: null, storedValues: null, ref gaps);
    }

    private static List<byte[]> ProjectDeleteOutput(
        List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)> deleted,
        OutputProjection output,
        BatchContext batch,
        OutputPartnerRows? partners = null)
    {
        var rows = new List<byte[]>(deleted.Count);
        foreach (var (page, slot, fullOld) in deleted)
        {
            var projectedBytes = output.ProjectRow(batch, insertedValues: null, deletedValues: fullOld, partners: partners?.For(page, slot));
            if (projectedBytes is not null)
                rows.Add(projectedBytes);
        }
        return rows;
    }

    private static void FireAfterDeleteTriggers(
        ParserContext context,
        HeapTable table,
        List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)> deleted)
    {
        FireCascadeTriggers(context);
        if (!HasAfterTrigger(context.Batch, table, TriggerActions.Delete))
            return;
        var deletedRows = new List<SqlValue[]>(deleted.Count);
        foreach (var (_, _, fullOld) in deleted)
            deletedRows.Add(fullOld ?? new SqlValue[table.Columns.Length]);
        context.Connection.LastStatementRowCount = deleted.Count;
        context.Batch.Connection.Simulation.FireTriggers(
            context.Batch, table, TriggerActions.Delete,
            insertedRows: null, deletedRows: deletedRows,
            affectedRowCount: deleted.Count);
    }

    /// <summary>
    /// Fires the INSTEAD OF DELETE trigger attached to
    /// <paramref name="sourceView"/> (when non-null) or
    /// <paramref name="table"/>. DELETED is projected through the view's
    /// <see cref="View.BaseColumnOrdinals"/> for a view target; INSERTED
    /// is empty for DELETE.
    /// </summary>
    private static void FireInsteadOfDeleteTrigger(
        ParserContext context,
        HeapTable table,
        View? sourceView,
        List<(int PageIndex, int SlotIndex, SqlValue[]? FullOld)> deleted)
    {
        var deletedRows = new List<SqlValue[]>(deleted.Count);
        foreach (var (_, _, fullOld) in deleted)
        {
            deletedRows.Add(sourceView is null
                ? (fullOld ?? new SqlValue[table.Columns.Length])
                : (fullOld is null
                    ? new SqlValue[sourceView.OutputColumns.Length]
                    : ProjectThroughView(context.Batch, table, sourceView, fullOld)));
        }
        context.Connection.LastStatementRowCount = deleted.Count;
        var pseudoColumns = sourceView?.OutputColumns ?? table.Columns;
        var parent = (SchemaObject?)sourceView ?? table;
        _ = context.Batch.Connection.Simulation.TryFireInsteadOfTrigger(
            context.Batch, parent, TriggerActions.Delete,
            pseudoColumns, insertedRows: null, deletedRows: deletedRows,
            affectedRowCount: deleted.Count);
    }
}
