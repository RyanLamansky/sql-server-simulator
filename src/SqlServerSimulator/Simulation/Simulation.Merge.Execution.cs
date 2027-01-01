using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// MERGE execution: the permission checks, the match against the target, the actions and their commit.
partial class Simulation
{

    /// <summary>
    /// The execution half of <c>MERGE</c>: the permission checks real makes as
    /// the statement starts, a view target's rows, then the match and the
    /// actions. Reads no tokens.
    /// </summary>
    private static SimulatedStatementOutcome RunMerge(ParserContext context, MergePlan plan)
    {
        var (destinationTable, viewRowsTarget, joinWrite) = (plan.DestinationTable, plan.ViewRowsTarget, plan.JoinWrite);
        RowSecurity.NoteWrite(context.Batch, destinationTable);
        if (!context.Batch.IsSkipping)
        {
            // The target's permissions, then what the USING source reads, then
            // an OUTPUT INTO target's INSERT: real reports the first of the
            // three that fails and none after it (probed 2026-10-25 against
            // SQL Server 2025).
            CheckMergePermissions(context.Batch, plan);
            PermissionEnforcement.CheckReadSources(context.Batch, plan.SourceReads, plan.SourceReadColumns);
            plan.Output?.CheckIntoTarget(context.Batch);
        }
        if (joinWrite is not null && !context.Batch.IsSkipping)
        {
            // The written table's rows the load holds in U go once the
            // statement has written, its writes holding X.
            try
            {
                LoadJoinViewMergeRows(context.Batch, joinWrite, destinationTable);
                return Execute();
            }
            finally
            {
                foreach (var (page, slot) in joinWrite.HeldRows)
                    context.Batch.ReleaseTargetRow(joinWrite.Table, page, slot, TargetRowHold.Update);
                joinWrite.HeldRows.Clear();
            }
        }
        if (viewRowsTarget is not null && !context.Batch.IsSkipping)
        {
            foreach (var row in ReadViewRows(context.Batch, viewRowsTarget, destinationTable.Columns))
                _ = destinationTable.Heap.Insert(RowEncoder.EncodeRow(destinationTable.StoredColumns, ProjectStoredValues(destinationTable, row), destinationTable.Heap), undoLog: null);
        }
        return Execute();

        SimulatedStatementOutcome Execute()
        {
            if (plan.ReadsKeyEnd)
                context.Batch.CurrentStatement.KeyEndRead = destinationTable;
            return ExecuteMerge(
                context, plan.Names, destinationTable, plan.SourceView, plan.TargetAlias, plan.MaterializeSource, plan.SourceAlias, plan.SourceColumnNames, plan.SourceSchema, plan.SourceDeferred, plan.SourceKeys,
                plan.OnPredicate, plan.WhenClauses, DataMasking.Applying(context.Batch, plan.WriteMasks), plan.Output, plan.SerializableHint, viewRowsTarget, joinWrite, plan.Top);
        }
    }

    /// <summary>
    /// Checks a MERGE's permissions on its target, reported together as real
    /// reports them: SELECT on the target columns its <c>ON</c>, <c>WHEN</c>
    /// conditions, <c>SET</c> values and <c>OUTPUT</c> read — none when it
    /// reads none — then for each action it takes <c>INSERT</c>,
    /// <c>DELETE</c> and <c>UPDATE</c> on the columns it sets, in that order
    /// whatever order its <c>WHEN</c> clauses take (probed 2026-10-25 against
    /// SQL Server 2025). A single-table view target whose owner differs from
    /// its base table's breaks the ownership chain, so the same permissions
    /// are then checked on the base table, after the view's (probed
    /// 2026-09-27 against SQL Server 2025).
    /// </summary>
    private static void CheckMergePermissions(BatchContext batch, MergePlan plan)
    {
        var whenClauses = plan.WhenClauses;
        var insert = HasMergeAction(whenClauses, MergeActionKind.Insert);
        var update = HasMergeAction(whenClauses, MergeActionKind.Update);
        var delete = HasMergeAction(whenClauses, MergeActionKind.Delete);
        var destination = plan.TriggerTarget;

        var target = PermissionEnforcement.SecurableFor(batch, plan.DestinationName, destination);
        if (target is View { UnstoredBody: not null } unstored)
        {
            if (!PermissionEnforcement.BypassesEverywhere(batch.Connection))
            {
                var assigned = (plan.TargetColumns ??= MergeTargetColumns(plan)).Assigned;
                if (insert)
                    CheckUnstoredViewWrite(batch, unstored, "INSERT", assignedColumns: null);
                if (delete)
                    CheckUnstoredViewWrite(batch, unstored, "DELETE", assignedColumns: null);
                if (update)
                    CheckUnstoredViewWrite(batch, unstored, "UPDATE", assigned.Ordinals.Select(ordinal => unstored.OutputColumns[ordinal - 1].Name));
            }
            return;
        }
        if (PermissionEnforcement.MayRefuse(batch, target))
        {
            var (read, assigned) = plan.TargetColumns ??= MergeTargetColumns(plan);
            // A synonym takes no column grants, so a reference through one is
            // checked object-grain against the synonym.
            var denied = target is Synonym
                ? read.Ordinals.Count > 0 ? PermissionEnforcement.SchemaObjectDenial(batch, "SELECT", target) : null
                : PermissionEnforcement.ColumnsDenial(batch, Permission.Select, read);
            if (insert)
                denied = PermissionEnforcement.Combine(denied, PermissionEnforcement.SchemaObjectDenial(batch, "INSERT", target));
            if (delete)
                denied = PermissionEnforcement.Combine(denied, PermissionEnforcement.SchemaObjectDenial(batch, "DELETE", target));
            if (update)
            {
                denied = PermissionEnforcement.Combine(
                    denied,
                    target is Synonym || assigned.Ordinals.Count == 0
                        ? PermissionEnforcement.SchemaObjectDenial(batch, "UPDATE", target)
                        : PermissionEnforcement.ColumnsDenial(batch, Permission.Update, assigned));
            }
            if (denied is not null)
                throw denied;
        }

        if (destination is View && plan.JoinWrite is { } joinWrite)
        {
            CheckJoinViewMergeChain(batch, joinWrite, whenClauses, plan.OnPredicate, plan.TargetAlias, insert, update, delete);
            return;
        }
        if (destination is not View view || view.BaseTable is not { } baseTable)
            return;
        void CheckBase(string permission) => PermissionEnforcement.CheckBrokenChainWrite(batch, permission, view, baseTable);
        CheckBase("SELECT");
        if (insert)
            CheckBase("INSERT");
        if (update)
            CheckBase("UPDATE");
        if (delete)
            CheckBase("DELETE");
    }

    /// <summary>
    /// The target's columns a <c>MERGE</c> reads — through its <c>ON</c>,
    /// <c>WHEN</c> conditions, <c>SET</c> values and <c>OUTPUT</c> — and those
    /// its <c>UPDATE</c> actions set, as columns of the target the statement
    /// names: a view's own for a view.
    /// </summary>
    private static (ColumnReadTarget Read, ColumnReadTarget Assigned) MergeTargetColumns(MergePlan plan)
    {
        var table = plan.DestinationTable;
        var view = plan.SourceView ?? plan.ViewRowsTarget;
        var read = view is not null ? new ColumnReadTarget(view) : new ColumnReadTarget(table);
        var assigned = view is not null ? new ColumnReadTarget(view) : new ColumnReadTarget(table);
        // Through a single-base view the clauses name the view's columns, and
        // its assignments land on the base table's.
        var names = Array.ConvertAll(plan.SourceView?.OutputColumns ?? table.Columns, static column => column.Name);
        var reads = MergeSourceReads(plan.Names.OfTarget, plan.TargetAlias, names, plan.OnPredicate, plan.WhenClauses, output: null, MergeNameScope.Target);
        for (var i = 0; i < names.Length; i++)
        {
            if (reads?[i] != false)
                read.Add(names[i]);
        }
        plan.Output?.NoteTargetReads(read);
        foreach (var clause in plan.WhenClauses)
        {
            foreach (var (ordinal, _) in clause.Assignments ?? [])
            {
                if (plan.SourceView is not { } baseView)
                    assigned.Add(table.Columns[ordinal].Name);
                else if (Array.IndexOf(baseView.BaseColumnOrdinals, ordinal) is var viewOrdinal and >= 0)
                    assigned.Add(baseView.OutputColumns[viewOrdinal].Name);
            }
        }
        return (read, assigned);
    }

    /// <summary>
    /// The broken ownership chain a <c>MERGE</c> through a join view crosses:
    /// SELECT on the columns the statement reads of every other-owner table
    /// and view below it, then each action's write permission on the table it
    /// lands in — the UPDATE path's rules with INSERT and DELETE at object
    /// grain (probed 2026-09-30 against SQL Server 2025: the join view's tables
    /// for all three actions, and a view over another owner's join view
    /// refused at the join view for SELECT then the action's permission).
    /// A statement with several action kinds checks each in INSERT, UPDATE,
    /// DELETE order, which is unprobed.
    /// </summary>
    private static void CheckJoinViewMergeChain(BatchContext batch, JoinViewMergePlan joinWrite, List<WhenClause> whenClauses, BooleanExpression onPredicate, string targetAlias, bool insert, bool update, bool delete)
    {
        var collation = batch.CurrentDatabase.Collation;
        var reads = new List<string>();
        void Read(MultiPartName name)
        {
            if (name.ImmediateQualifier is null || collation.Equals(name.ImmediateQualifier, targetAlias))
                reads.Add(name.Leaf);
        }
        onPredicate.VisitOperandExpressions(operand => operand.VisitColumnReferences(Read));
        var assignments = new List<(int Ordinal, Expression Expr)>();
        foreach (var clause in whenClauses)
        {
            clause.SearchCondition?.VisitOperandExpressions(operand => operand.VisitColumnReferences(Read));
            if (clause.Assignments is not { } assigned)
                continue;
            foreach (var (ordinal, expr) in assigned)
            {
                expr.VisitColumnReferences(Read);
                assignments.Add((ordinal < 0 ? -1 : joinWrite.ViewToBase[ordinal], expr));
            }
        }
        var writes = new List<string>(3);
        if (insert)
            writes.Add("INSERT");
        if (update)
            writes.Add("UPDATE");
        if (delete)
            writes.Add("DELETE");
        CheckJoinViewBrokenChains(batch, joinWrite.Chain, joinWrite.Table, reads, assignments, [.. writes]);
    }

    /// <summary>
    /// A <c>MERGE</c> source row's column: the value the source computed, or
    /// for a column it left to the clause reading it
    /// (<paramref name="sourceDeferred"/>) the column's expression evaluated
    /// over the row there.
    /// </summary>
    private static SqlValue ReadMergeSourceValue(SqlValue[] sourceValues, int ordinal, DeferredColumn?[]? sourceDeferred, BatchContext batch) =>
        sourceDeferred is { } deferred && deferred[ordinal] is { } column ? column.EvaluateOver(sourceValues, batch) : sourceValues[ordinal];

    /// <summary>
    /// Draws the identity values a <c>MERGE</c> whose <c>USING</c> source
    /// failed uses up. With an <c>ON</c> settled non-TRUE while compiling —
    /// EF Core's multi-row insert — real's plan joins nothing, so each source
    /// row streams to the <c>WHEN NOT MATCHED</c> insert, which draws the
    /// row's value ahead of computing its values: the rows the source produced
    /// before the failure use one each where the clause's condition takes
    /// them, and so does the failing row when its error came from the source's
    /// select list and no condition reads it (probed 2026-10-06, 2026-10-17
    /// and 2026-10-19 against SQL Server 2025).
    /// Over a join to the target real reads the source whole first, so a
    /// failing source uses none up (probed over an empty and a two-row heap).
    /// </summary>
    private static void UseUpMergeIdentityValues(
        ParserContext context,
        MergeNames names,
        HeapTable destinationTable,
        BooleanExpression onPredicate,
        List<WhenClause> whenClauses,
        List<SqlValue[]> sourceRows,
        bool failingRowReached,
        string sourceAlias,
        string[] sourceColumnNames,
        DeferredColumn?[]? sourceDeferred)
    {
        var batch = context.Batch;
        if (destinationTable.IdentityOrdinal < 0
            || whenClauses.Find(static c => c.Kind == WhenClauseKind.NotMatchedByTarget) is not { InsertColumns: { } insertColumns } clause
            || Array.IndexOf(insertColumns, destinationTable.Columns[destinationTable.IdentityOrdinal]) >= 0
            || whenClauses.Exists(static c => c.Kind == WhenClauseKind.NotMatchedBySource)
            || !(onPredicate.IsNeverTrue || (ConstantFolding.TryFoldPredicate(onPredicate, context, out var onConstant) && onConstant != true))
            || HasInsteadOfTrigger(batch, destinationTable, TriggerActions.Insert))
        {
            return;
        }

        // A condition reads the failing row's values, which its error left
        // uncomputed, so that row reaches no insert (probed 2026-10-19
        // against SQL Server 2025: `AND s.x > 4` over a failing `10 / v AS x`).
        var count = failingRowReached && clause.SearchCondition is null ? 1 : 0;
        foreach (var sourceValues in sourceRows)
        {
            try
            {
                if (clause.SearchCondition is not { } condition
                    || condition.Run(new RuntimeContext(ResolveSource, batch)) == true)
                {
                    count++;
                }
            }
            catch (SimulatedSqlException)
            {
                // The condition fails for the row before it reaches the insert.
            }

            // A NOT MATCHED condition reads the source alone.
            SqlValue ResolveSource(MultiPartName name)
            {
                var ordinal = MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames) is var qualified and >= 0
                    ? qualified
                    : MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames, unqualified: true);
                return ordinal >= 0 ? ReadMergeSourceValue(sourceValues, ordinal, sourceDeferred, batch) : throw SimulatedSqlException.InvalidColumnName(name);
            }
        }
        UseUpIdentityValues(batch, destinationTable, [], count);
    }

    /// <summary>
    /// Runs the prepared MERGE plan against the live target heap. The
    /// source <see cref="Selection"/> materializes into a list once;
    /// each target row is scanned, its action chosen via the first
    /// applicable WHEN clause, and queued. Unmatched source rows fall
    /// into the <c>WHEN NOT MATCHED [BY TARGET]</c> clause if present.
    /// All queued mutations apply atomically before triggers fire.
    /// </summary>
    private static SimulatedStatementOutcome ExecuteMerge(
        ParserContext context,
        MergeNames names,
        HeapTable destinationTable,
        View? sourceView,
        string targetAlias,
        Func<BatchContext, List<SqlValue[]>, List<SqlValue[]>> materializeSource,
        string sourceAlias,
        string[] sourceColumnNames,
        SqlType[] sourceSchema,
        DeferredColumn?[]? sourceDeferred,
        int[][]? sourceKeys,
        BooleanExpression onPredicate,
        List<WhenClause> whenClauses,
        MaskingFunction?[]? writeMasks,
        OutputProjection? output,
        bool? serializableHint,
        View? viewRowsTarget,
        JoinViewMergePlan? joinWrite,
        Selection.DmlTopLimit? top)
    {
        // Skip mode commits nothing (CommitMerge returns early), so the match
        // walk is pure cost — and running the ON predicate / WHEN actions
        // against live rows can raise a runtime error on behalf of a statement
        // that never ran, which at CREATE-time module binding would refuse a
        // body real accepts. The target, source, ON predicate and WHEN clauses
        // are all parsed by the caller, so binding is already complete here.
        if (context.Batch.IsSkipping)
            return SkippedWrite(context.Batch, output);

        // A statement whose client reads its OUTPUT rows as they come writes
        // each action as it sends it, its matched rows held in U meanwhile.
        var writesAsSent = sourceView is null && viewRowsTarget is null && joinWrite is null
            && WritesAsItSends(context.Batch, output, destinationTable) && MergeWritesAsSent(context.Batch, destinationTable, whenClauses);
        var hasNotMatchedBySource = whenClauses.Any(c => c.Kind == WhenClauseKind.NotMatchedBySource);
        var readsTarget = hasNotMatchedBySource
            || !(onPredicate.IsNeverTrue || (ConstantFolding.TryFoldPredicate(onPredicate, context, out var onConstant) && onConstant != true));
        // A MERGE in a SNAPSHOT transaction matches the rows its snapshot sees,
        // and is refused only for one it acts on that another transaction has
        // changed since (probed 2026-12-26 against SQL Server 2025).
        var snapshot = readsTarget && viewRowsTarget is null && joinWrite is null ? TargetSnapshot(context.Batch, destinationTable, where: null) : null;
        var targetSeek = readsTarget && sourceView is null
            ? Selection.TryPrepareMergeTargetSeek(destinationTable, targetAlias, onPredicate, context.Batch, snapshot)
            : null;
        var capped = top is not null || context.Connection.RowCountLimit > 0;
        var streamsBySource = targetSeek is not null && StreamsBySourceRow();
        // A table source arriving in the order of the target key it is joined
        // to is read as the actions go, as real's merge join reads it without
        // a sort (probed 2026-10-17 against SQL Server 2025: a NOLOCK reader
        // counted 1,499 written with the 1,500th source row held, and an
        // OUTPUT reader read 1,199 rows before the 1,200th source row's error);
        // any other source real sorts or hashes first, as it is read here.
        var streamedSource = streamsBySource
            && materializeSource.Target is BareTableMergeSource bare
            && !ReferenceEquals(bare.Table, destinationTable)
            && !(serializableHint ?? (context.Connection.SessionIsolationLevel == System.Data.IsolationLevel.Serializable))
            && bare.ArrivesInKeyOrderOf(destinationTable, onPredicate, new MergeSides(names, destinationTable, sourceView, targetAlias, sourceAlias, sourceColumnNames, sourceSchema))
            ? bare.Rows(context.Batch).GetEnumerator()
            : null;
        var sourceRows = new List<SqlValue[]>();
        if (streamedSource is null)
        {
            try
            {
                _ = materializeSource(context.Batch, sourceRows);
            }
            catch (SimulatedSqlException sourceError) when (viewRowsTarget is null && joinWrite is null && sourceView is null)
            {
                UseUpMergeIdentityValues(context, names, destinationTable, onPredicate, whenClauses, sourceRows, sourceError.RaisedInRowProjection, sourceAlias, sourceColumnNames, sourceDeferred);
                throw;
            }
        }
        var sourceMatched = new bool[sourceRows.Count];
        int[]? listedAs = null;
        var insertsFirst = streamedSource is null && readsTarget && !capped && sourceRows.Count > 1
            && sourceView is null && viewRowsTarget is null && joinWrite is null
            && SortMergeSource(
                destinationTable, sourceRows, sourceSchema, materializeSource.Target as BareTableMergeSource, sourceKeys, whenClauses, hasNotMatchedBySource,
                TryPlanMergeMatch(onPredicate, new MergeSides(names, destinationTable, sourceView, targetAlias, sourceAlias, sourceColumnNames, sourceSchema)),
                out listedAs);
        streamsBySource &= !insertsFirst && listedAs is null;

        // A non-persisted computed column of the target is evaluated only where
        // the statement reads it for a row — the ON, a WHEN condition, an action
        // — so an expression failing for some row raises when one of them reads
        // it there, and not when nothing does (probed 2026-10-01 against SQL
        // Server 2025). The row decode leaves a failing one NULL, so a read of
        // a NULL evaluates it again, raising if it failed.
        var lazilyComputed = LazilyComputedColumns(destinationTable);
        SqlValue ReadTargetColumn(SqlValue[] targetValues, int ordinal) =>
            lazilyComputed?[ordinal] == true && targetValues[ordinal].IsNull
                ? EvaluateComputedColumn(destinationTable, targetValues, ordinal, context.Batch)
                : targetValues[ordinal];

        // A MERGE through a row-limited or windowed view matches against the
        // rows the view yields, so its row limit or window applies to every
        // action, and the body's derived columns (a ROW_NUMBER()'s rn) read off
        // the view row each base row showed as (probed 2026-09-30 against SQL
        // Server 2025).
        var viewRows = MaterializeRowSelectiveViewRows(context, sourceView, positioned: false);
        var viewRowOf = viewRows is null ? null : context.Batch.CurrentStatement.YieldedRows = new(ReferenceEqualityComparer.Instance);
        bool TryReadDerivedTargetColumn(SqlValue[]? targetValues, string leaf, out SqlValue value)
        {
            value = default;
            if (viewRowOf is null)
                return false;
            for (var i = 0; i < sourceView!.OutputColumns.Length; i++)
            {
                if (!sourceView.Names.Equals(sourceView.OutputColumns[i].Name, leaf))
                    continue;
                value = targetValues is not null && viewRowOf.TryGetValue(targetValues, out var viewRow)
                    ? viewRow[i]
                    : SqlValue.Null(sourceView.OutputColumns[i].Type);
                return true;
            }
            return false;
        }

        // Target-side column lookup: user-facing names match view OutputColumns
        // when a view target is in scope, otherwise base table columns. View
        // path translates the matched user-name to a base ordinal via
        // BaseColumnOrdinals so the heap-decoded targetValues array indexes
        // correctly. Derived view columns (BaseColumnOrdinals[i] == -1)
        // can be read at runtime by re-evaluating the projection's
        // expression — but writes to them were rejected at parse time.
        // Resolve target columns by qualifier; null-source means BY-SOURCE branch (everything in source resolver returns NULL).
        SqlValue ResolveCombined(SqlValue[]? targetValues, SqlValue[]? sourceValues, MultiPartName name)
        {
            if (names.Written.Equals(name.ImmediateQualifier, targetAlias))
            {
                if (TryLookupTargetColumn(name.Leaf, destinationTable, sourceView, out var targetOrdinal, out var targetType))
                    return targetValues is null ? SqlValue.Null(targetType) : ReadTargetColumn(targetValues, targetOrdinal);
                if (TryReadDerivedTargetColumn(targetValues, name.Leaf, out var derived))
                    return derived;
            }
            if (MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames) is var sourceOrdinal and >= 0)
                return sourceValues is null ? SqlValue.Null(sourceSchema[sourceOrdinal]) : ReadMergeSourceValue(sourceValues, sourceOrdinal, sourceDeferred, context.Batch);
            if (name.Count == 1)
            {
                // Where no target row is, in a NOT MATCHED clause, a bare name
                // both sides have is the source's; where both are read it was
                // Msg 209 while compiling.
                if (targetValues is null && sourceValues is not null && MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames, unqualified: true) is var bareOrdinal and >= 0)
                    return ReadMergeSourceValue(sourceValues, bareOrdinal, sourceDeferred, context.Batch);
                if (TryLookupTargetColumn(name.Leaf, destinationTable, sourceView, out var targetOrdinal, out var targetType))
                    return targetValues is null ? SqlValue.Null(targetType) : ReadTargetColumn(targetValues, targetOrdinal);
                if (TryReadDerivedTargetColumn(targetValues, name.Leaf, out var derived))
                    return derived;
                if (MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames, unqualified: true) is var unqualifiedOrdinal and >= 0)
                    return sourceValues is null ? SqlValue.Null(sourceSchema[unqualifiedOrdinal]) : ReadMergeSourceValue(sourceValues, unqualifiedOrdinal, sourceDeferred, context.Batch);
            }
            throw RowLocator.IsLocatorName(name)
                ? new NotSupportedException("TEXTPTR in a MERGE isn't modeled: its target and source rows don't carry the address a text pointer names.")
                : SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString());
        }

        Selection.SettleSerializableMergeFence(
            destinationTable, targetAlias, onPredicate, whenClauses.Any(c => c.Kind == WhenClauseKind.NotMatchedBySource),
            sourceRows, sourceValues => name => ResolveCombined(null, sourceValues, name), serializableHint, context.Batch);

        var pendingInserts = new List<(SqlValue[] NewValues, SqlValue[]? SourceValues)>();
        var pendingUpdates = new List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[] NewValues, SqlValue[]? SourceValues)>();
        var pendingDeletes = new List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[]? SourceValues)>();

        var nmbtClause = whenClauses.FirstOrDefault(c => c.Kind == WhenClauseKind.NotMatchedByTarget);
        // INSTEAD OF INSERT fires against the view when applicable; otherwise
        // the action targets the base table directly.
        var insertIsReplaced = HasInsteadOfTrigger(context.Batch, (SchemaObject?)viewRowsTarget ?? destinationTable, TriggerActions.Insert)
            || ViewWithInsteadOf(context.Batch, sourceView, TriggerActions.Insert) is not null;

        // OUTPUT lists the actions in source-row order, a NOT MATCHED BY
        // SOURCE delete after them all — the order real's usual plan, driven
        // from the source side, produces for an upsert (probed 2026-09-26
        // against SQL Server 2025) — but for a source that may match a target
        // row twice, which SortMergeSource has put in the target's key order,
        // or listed in it, or which has the inserts come ahead of the rest.
        // Each action queued since the last tag takes the key given.
        var outputOrder = output is null ? null : new List<(int Key, MergeActionKind Kind, int Index)>();
        int taggedInserts = 0, taggedUpdates = 0, taggedDeletes = 0;
        void Tag(int key)
        {
            if (outputOrder is null)
                return;
            while (taggedInserts < pendingInserts.Count)
                outputOrder.Add((key, MergeActionKind.Insert, taggedInserts++));
            while (taggedUpdates < pendingUpdates.Count)
                outputOrder.Add((key, MergeActionKind.Update, taggedUpdates++));
            while (taggedDeletes < pendingDeletes.Count)
                outputOrder.Add((key, MergeActionKind.Delete, taggedDeletes++));
        }

        // SET ROWCOUNT and TOP cap the actions a MERGE takes, composing as a
        // minimum: a row every WHEN clause declines consumes nothing, a NOT
        // MATCHED BY SOURCE delete counts like any other action, and nothing
        // past the cap is evaluated, so its multi-match Msg 8672 or conversion
        // error never raises (probed 2026-09-25 and 2026-09-28 against SQL
        // Server 2025). Which actions come first is the plan's to say — a TOP
        // (1) and a TOP (2) over the same rows can pick disjoint ones — so a
        // capped statement takes them in the order OUTPUT lists them, the order
        // real's usual source-driven plan takes them in. TOP (n) PERCENT is a
        // share, rounded up, of every action the statement would take (34.5
        // PERCENT of three takes two).
        var deferredSteps = capped ? new List<MergeStep>() : null;
        void Step(MergeStep step)
        {
            if (deferredSteps is null)
                RunStep(step);
            else if (step.MatchedSources is not { } sources)
                deferredSteps.Add(step);
            else
                deferredSteps.AddRange(sources.Select(si => new MergeStep(si, step.Page, step.Slot, step.TargetValues, [si])));
        }
        // What a capped statement, whose steps are one a joined row, has done to each target row.
        Dictionary<(int Page, int Slot), MergeActionKind>? actedOn = null;
        void RunStep(MergeStep step)
        {
            if (step.MatchedSources is { } matchedSources)
            {
                if (PickMatched(whenClauses, step.TargetValues!, sourceRows, matchedSources, context.Batch, ResolveCombined) is not var (clause, by))
                    return;
                if (deferredSteps is not null && !(actedOn ??= []).TryAdd((step.Page, step.Slot), clause.Action))
                {
                    if (clause.Action == MergeActionKind.Update || actedOn[(step.Page, step.Slot)] == MergeActionKind.Update)
                        throw SimulatedSqlException.MergeMultiMatch();
                    return;
                }
                ApplyChosenMatchedAction(context, destinationTable, sourceView, clause, writeMasks, step.Page, step.Slot, step.TargetValues!, sourceRows[by], ResolveCombined, pendingUpdates, pendingDeletes);
                Tag(insertsFirst ? sourceRows.Count : ListedAs(by));
                return;
            }
            if (step.TargetValues is { } targetValues)
            {
                if (PickClause(whenClauses, WhenClauseKind.NotMatchedBySource, targetValues, sourceValues: null, context.Batch, ResolveCombined) is { } chosen)
                    ApplyChosenMatchedAction(context, destinationTable, sourceView, chosen, writeMasks, step.Page, step.Slot, targetValues, sourceValues: null, ResolveCombined, pendingUpdates, pendingDeletes);
            }
            else if (NotMatchedByTargetApplies(step.Key))
            {
                // A join view's row is formed only to be carried to its base
                // table, whose own INSERT path validates it.
                ApplyInsert(context, destinationTable, sourceView, nmbtClause!, writeMasks, sourceRows[step.Key], ResolveCombined, pendingInserts, insteadOfInsert: joinWrite is not null || insertIsReplaced, triggerView: insertIsReplaced ? viewRowsTarget : null);
            }
            Tag(step.TargetValues is null ? ListedAs(step.Key) : insertsFirst ? sourceRows.Count + 1 : step.Key);
        }
        int ListedAs(int sourceIndex) => listedAs is null ? sourceIndex : listedAs[sourceIndex];
        bool NotMatchedByTargetApplies(int sourceIndex) =>
            nmbtClause!.SearchCondition is not { } cond
            || cond.Run(new RuntimeContext(name => ResolveCombined(null, sourceRows[sourceIndex], name), context.Batch)) == true;
        bool StepQualifies(MergeStep step) => step.MatchedSources is { } matchedSources
            ? PickClause(whenClauses, WhenClauseKind.Matched, step.TargetValues, sourceRows[matchedSources[0]], context.Batch, ResolveCombined) is not null
            : step.TargetValues is not null
            ? PickClause(whenClauses, WhenClauseKind.NotMatchedBySource, step.TargetValues, sourceValues: null, context.Batch, ResolveCombined) is not null
            : NotMatchedByTargetApplies(step.Key);

        // Phase A finds, per matched target row, the source rows it matches, then
        // applies the WHEN MATCHED / WHEN NOT MATCHED BY SOURCE action. When the
        // ON carries a seekable target equality and the target isn't a view
        // (whose column names don't map to the base heap), the inverted path
        // seeks matching targets per source row — turning the match phase into
        // O(source × log target). With no NOT MATCHED BY SOURCE clause it then
        // touches only the matched targets; with one (which must visit every
        // target to find the unmatched ones) it walks the heap once applying the
        // precomputed matches, dropping the inner source loop either way. An
        // unindexed target keeps the heap walk, hashing the source by the ON's
        // equality keys instead (below) so neither shape is O(target × source).
        //
        // An ON settled non-TRUE while compiling — EF Core's multi-row insert
        // writes ON 1=0 — matches no target row, so with no NOT MATCHED BY
        // SOURCE clause to visit the unmatched ones the target isn't read at
        // all and every source row falls to Phase B: real's plan for it reports
        // the target at scan count 0 and lists no work table (probed 2026-10-01
        // against SQL Server 2025), where walking it here cost a decode per
        // target row and an ON per target × source pair.
        // The heap's generation before the match reads any target row: a row
        // held with the heap unwritten since is the row as it was read.
        var walkGeneration = Volatile.Read(ref destinationTable.Heap.MutationGeneration);
        // Noted before the target is read, as an UPDATE's walk notes it.
        var keysPutBack = Volatile.Read(ref destinationTable.KeysPutBack);
        // Real's MERGE lists a work table between its source and its target.
        if (readsTarget)
            context.Connection.StatementIo?.UseWorktable();

        // Real filters by every other ON conjunct before it computes a
        // computed column for one (probed 2026-10-01: `ON p.c = 1 AND s.x = 0`
        // and `ON p.c = 1 AND p.price = 5` raise nothing for a row the other
        // conjunct turns away, while `ON p.c = 1 OR p.id = s.x` does), so a
        // conjunct reading one is tried last.
        var sides = readsTarget
            ? new MergeSides(names, destinationTable, sourceView, targetAlias, sourceAlias, sourceColumnNames, sourceSchema)
            : null;
        BooleanExpression[]? onConjuncts = null;
        if (sides is not null && lazilyComputed is not null)
        {
            var conjuncts = new List<BooleanExpression>();
            onPredicate.CollectConjuncts(conjuncts);
            onConjuncts = ComputedReadsLast([.. conjuncts], sides, lazilyComputed);
        }
        bool OnMatches(RuntimeContext runtime) => onConjuncts is null ? onPredicate.Run(runtime) == true : MergeResidualMatches(onConjuncts, runtime);

        // A target row another session's write in flight hid from the match —
        // deleted, or rewritten off the seek or the ON — is waited out first
        // when its prior image matches a source row, or whatever it held when
        // NOT MATCHED BY SOURCE visits every target row.
        // A statement judging each source row in turn waits at its turn on a
        // row its seek still finds, as real does, and here only on one the
        // write took out of the seek's reach. A write says which row it is
        // taking before it takes it, so one passed over here may be gone by
        // the turn that looks for it, which then waits for it.
        var passedOver = false;
        var statement = context.Batch.CurrentStatement;
        (statement.CountsRowsSupersededOf, statement.RowsSuperseded) = (destinationTable, 0);
        var superseded = Volatile.Read(ref destinationTable.RowsSuperseded);
        var settling = new TargetSettling(destinationTable, static (_, _) => true);
        if (readsTarget && snapshot is null && destinationTable.HoldsSupersededRows)
        {
            _ = AwaitSupersededTargetRows(
                context.Batch,
                destinationTable,
                (address, prior) =>
                {
                    if (!hasNotMatchedBySource && !PriorImageMatches(prior))
                        return false;
                    if (!streamsBySource || destinationTable.Heap.ReadLiveRow(address.Page, address.Slot) is not { } live || !PriorImageMatches(live))
                        return true;
                    passedOver = true;
                    return false;
                });
        }
        bool PriorImageMatches(byte[] prior) => ImageMatches(prior, sourceRows);
        bool ImageMatches(byte[] image, List<SqlValue[]> sources)
        {
            var priorValues = DecodeFullRow(destinationTable, image);
            EvaluateComputedColumns(destinationTable, priorValues, context.Batch);
            foreach (var sourceValues in sources)
            {
                if (OnMatches(new RuntimeContext(name => ResolveCombined(priorValues, sourceValues, name), context.Batch)))
                    return true;
            }
            return false;
        }

        if (!readsTarget)
        {
            JoinDiagnostics.Sink?.Add("Merge:NoTargetRead");
        }
        else if (streamsBySource)
        {
            // Each source row matched, judged and written in turn, as real's
            // join pipelines them, with nothing held ahead.
            JoinDiagnostics.Sink?.Add("Merge:TargetSeekBySourceRow");
            var writer = new MergeActionWriter(context, destinationTable, pendingInserts, pendingUpdates, pendingDeletes, output, whenClauses);
            if (writesAsSent)
                return SentAsWritten(output!, WriteBySourceRow(writer));
            foreach (var _ in WriteBySourceRow(writer))
            {
            }
            var total = pendingInserts.Count + pendingUpdates.Count + pendingDeletes.Count;
            context.Connection.LastStatementRowCount = total;
            return new SimulatedNonQuery(total);
        }
        else if (targetSeek is not null)
        {
            JoinDiagnostics.Sink?.Add("Merge:TargetSeek");

            // Match phase: per source row, seek the matching target rows and group
            // them by target address — first-source-wins via source-index order
            // (sources iterate ascending). The seek matched the equality prefix
            // only, so the full ON is re-run per candidate (residual filter — a
            // term like … AND t.active = 1, or a stale cache entry, is dropped).
            var matchedByTarget = new Dictionary<(int Page, int Slot), List<int>>();
            var seen = snapshot is null ? null : new Dictionary<(int Page, int Slot), byte[]>();
            for (var si = 0; si < sourceRows.Count; si++)
            {
                var sourceValues = sourceRows[si];
                foreach (var (page, slot, candidateBytes) in targetSeek(name => ResolveCombined(null, sourceValues, name)))
                {
                    // Matched under the U a writer reads its target with (see
                    // BatchContext.AwaitTargetRow), so a row another session
                    // is writing matches as that write leaves it.
                    var rowBytes = candidateBytes;
                    var hold = AwaitTargetRow(page, slot, ref rowBytes);
                    while (hold != TargetRowHold.Gone)
                    {
                        var candidateValues = DecodeFullRow(destinationTable, rowBytes);
                        EvaluateComputedColumns(destinationTable, candidateValues, context.Batch);
                        if (!RowSecurity.Admits(context.Batch, destinationTable, candidateValues)
                            || !OnMatches(new RuntimeContext(name => ResolveCombined(candidateValues, sourceValues, name), context.Batch)))
                        {
                            context.Batch.ReleaseTargetRow(destinationTable, page, slot, hold);
                            break;
                        }
                        if (!HoldMatchedRow(page, slot, ref hold, ref rowBytes))
                            continue;

                        sourceMatched[si] = true;
                        if (!matchedByTarget.TryGetValue((page, slot), out var sources))
                            matchedByTarget[(page, slot)] = sources = [];
                        _ = seen?.TryAdd((page, slot), rowBytes);
                        sources.Add(si);
                        break;
                    }
                }
            }

            if (hasNotMatchedBySource)
            {
                // Complement pass: every target row in heap order — matched rows take
                // their precomputed source list, unmatched rows fall to WHEN NOT
                // MATCHED BY SOURCE. Heap-order interleaving matches the scan path's
                // discovery order, but with no per-target source loop.
                foreach (var (pageIndex, slotIndex, scannedBytes) in TargetRows())
                {
                    context.Batch.PollCancellation();
                    // A matched row holds its X already; an unmatched one takes
                    // it for its NOT MATCHED BY SOURCE action, read again when
                    // another session changed it first.
                    var rowBytes = scannedBytes;
                    var matched = matchedByTarget.TryGetValue((pageIndex, slotIndex), out var matchedSources);
                    // A row the filter predicate hides is no target row at all.
                    if (!matched && !RowSecurity.Admits(context.Batch, destinationTable, FullImage(destinationTable, rowBytes, context.Batch)))
                        continue;
                    if (!matched)
                    {
                        var hold = AwaitTargetRow(pageIndex, slotIndex, ref rowBytes);
                        if (hold != TargetRowHold.Gone)
                            _ = HoldMatchedRow(pageIndex, slotIndex, ref hold, ref rowBytes);
                        if (hold == TargetRowHold.Gone)
                            continue;
                    }
                    var targetValues = DecodeFullRow(destinationTable, rowBytes);
                    EvaluateComputedColumns(destinationTable, targetValues, context.Batch);
                    Step(matched
                        ? new MergeStep(matchedSources![0], pageIndex, slotIndex, targetValues, matchedSources)
                        : new MergeStep(sourceRows.Count, pageIndex, slotIndex, targetValues, null));
                }
            }
            else
            {
                // No NOT MATCHED BY SOURCE: visit only matched targets, restoring
                // heap order via the (page, slot) sort so the apply order matches
                // the scan path's.
                var addresses = matchedByTarget.Keys.OrderBy(a => a.Page).ThenBy(a => a.Slot).ToList();
                foreach (var address in insertsFirst ? InClusteredOrder(addresses) : addresses)
                {
                    var targetValues = DecodeFullRow(destinationTable, seen is null ? destinationTable.Heap.ReadSlotBytes(address.Page, address.Slot)! : seen[address]);
                    EvaluateComputedColumns(destinationTable, targetValues, context.Batch);
                    var matchedSources = matchedByTarget[address];
                    Step(new MergeStep(matchedSources[0], address.Page, address.Slot, targetValues, matchedSources));
                }
            }
        }
        else
        {
            // Phase A: per target row, the source rows it matches. The ON's
            // `target.col = source.col` conjuncts hash the source once and probe
            // per target row — O(target + source) — leaving the conjuncts that
            // aren't such an equality as a residual re-checked per probed pair.
            // With no such conjunct the match stays the target × source scan,
            // running the whole ON per pair.
            var matchPlan = TryPlanMergeMatch(onPredicate, sides!);
            var residual = matchPlan is null ? [] : lazilyComputed is null ? matchPlan.Residual : ComputedReadsLast(matchPlan.Residual, sides!, lazilyComputed);
            JoinDiagnostics.Sink?.Add(matchPlan is null
                ? "Merge:Scan"
                : $"Merge:HashMatch(keys={matchPlan.Keys.Length},residual={matchPlan.Residual.Length})");
            // Built at the first target row that probes it, never ahead of one:
            // an empty target (or one the view hides entirely) evaluates no ON
            // at all on the scan path, so nothing the build could raise on a
            // source row may fire before a target row asks.
            MergeSourceHash? sourceHash = null;

            foreach (var (pageIndex, slotIndex, scannedBytes) in TargetRows())
            {
                context.Batch.PollCancellation();
                // Matched under the U a writer reads its target with (see
                // BatchContext.AwaitTargetRow); a row an action may write takes
                // its X, and is matched again when it changed first.
                var rowBytes = scannedBytes;
                var hold = AwaitTargetRow(pageIndex, slotIndex, ref rowBytes);
                while (hold != TargetRowHold.Gone && !MatchTargetRow(pageIndex, slotIndex, ref hold, ref rowBytes))
                    context.Batch.PollCancellation();
            }

            // Matches one target row against the source and queues its step;
            // false when the row changed before it could be held, to match again.
            bool MatchTargetRow(int pageIndex, int slotIndex, ref TargetRowHold hold, ref byte[] rowBytes)
            {
                var targetValues = DecodeFullRow(destinationTable, rowBytes);
                EvaluateComputedColumns(destinationTable, targetValues, context.Batch);

                // A row the filter predicate hides is no target row at all.
                if (!RowSecurity.Admits(context.Batch, destinationTable, targetValues))
                {
                    context.Batch.ReleaseTargetRow(destinationTable, pageIndex, slotIndex, hold);
                    return true;
                }

                // View visibility filter: a base row not visible through the
                // view participates in neither the ON-predicate match nor the
                // BY-SOURCE enumeration. Mirrors UPDATE / DELETE through view
                // semantics.
                if (sourceView?.VisibilityCheck is { } vis && !vis(targetValues, context.Batch))
                {
                    context.Batch.ReleaseTargetRow(destinationTable, pageIndex, slotIndex, hold);
                    return true;
                }
                if (viewRows is not null)
                {
                    if (!viewRows.TryGetValue((pageIndex, slotIndex), out var viewRow))
                    {
                        context.Batch.ReleaseTargetRow(destinationTable, pageIndex, slotIndex, hold);
                        return true;
                    }
                    viewRowOf![targetValues] = viewRow;
                }

                // Find all matching source rows, ascending source index either
                // way — the bucket chain links in build order.
                var matchedSources = new List<int>();
                if (matchPlan is not null && sourceRows.Count > 0)
                {
                    sourceHash ??= new MergeSourceHash(matchPlan.Keys, sourceRows);
                    // A key the target computes is read for every row probed.
                    if (lazilyComputed is not null)
                    {
                        foreach (var key in matchPlan.Keys)
                            targetValues[key.TargetOrdinal] = ReadTargetColumn(targetValues, key.TargetOrdinal);
                    }
                    for (var si = sourceHash.FirstCandidate(targetValues); si >= 0; si = sourceHash.NextCandidate(si))
                    {
                        if (residual.Length > 0
                            && !MergeResidualMatches(residual, new RuntimeContext(name => ResolveCombined(targetValues, sourceRows[si], name), context.Batch)))
                        {
                            continue;
                        }
                        matchedSources.Add(si);
                    }
                }
                else
                {
                    for (var si = 0; si < sourceRows.Count; si++)
                    {
                        if (OnMatches(new RuntimeContext(name => ResolveCombined(targetValues, sourceRows[si], name), context.Batch)))
                            matchedSources.Add(si);
                    }
                }

                // A row no action can reach is let go; any other takes its X
                // before it counts as matched.
                if (matchedSources.Count == 0 && !hasNotMatchedBySource)
                {
                    context.Batch.ReleaseTargetRow(destinationTable, pageIndex, slotIndex, hold);
                    return true;
                }
                if (!HoldMatchedRow(pageIndex, slotIndex, ref hold, ref rowBytes))
                    return false;
                foreach (var si in matchedSources)
                    sourceMatched[si] = true;
                Step(matchedSources.Count > 0
                    ? new MergeStep(matchedSources[0], pageIndex, slotIndex, targetValues, matchedSources)
                    : new MergeStep(sourceRows.Count, pageIndex, slotIndex, targetValues, null));
                return true;
            }
        }

        // A target row whose key another session deleted and put back
        // elsewhere during the match was never matched: the statement runs
        // again (BatchContext.TargetKeyReinserted) before a source row it
        // missed falls to NOT MATCHED and inserts a key that stands.
        if (readsTarget)
        {
            if (snapshot is null && destinationTable.HoldsSupersededRows)
                _ = AwaitSupersededTargetRows(context.Batch, destinationTable, (_, prior) => hasNotMatchedBySource || PriorImageMatches(prior));
            if (snapshot is null && Volatile.Read(ref destinationTable.KeysPutBack) != keysPutBack && !context.Batch.WritesPastLocks(destinationTable))
            {
                context.Batch.TargetKeyReinserted = true;
                if (context.Batch.TargetWalkMayRunAgain)
                    return new SimulatedNonQuery(0);
            }
        }

        // Phase B: unmatched source rows → WHEN NOT MATCHED BY TARGET.
        if (nmbtClause is not null)
        {
            for (var si = 0; si < sourceRows.Count; si++)
            {
                if (!sourceMatched[si])
                    Step(new MergeStep(si, 0, 0, null, null));
            }
        }

        if (deferredSteps is not null)
        {
            // Stable by key: a NOT MATCHED BY SOURCE delete, keyed past every
            // source row, keeps its heap order.
            var ordered = deferredSteps.OrderBy(step => step.Key).ToList();
            // A written TOP replaces SET ROWCOUNT, as for the other verbs (see
            // ApplyDmlTopCap).
            var cap = top is { } limit
                ? Selection.ResolveDmlTopCap(limit, limit.Percent ? ordered.Count(StepQualifies) : int.MaxValue, context.Batch)
                : context.Connection.RowCountLimit;
            foreach (var step in ordered)
            {
                if (pendingInserts.Count + pendingUpdates.Count + pendingDeletes.Count >= cap)
                    break;
                RunStep(step);
            }
        }

        // Phase C: commit mutations — each as its OUTPUT row goes out, for a
        // client reading them as they come, unless a key that a foreign key
        // names goes and comes back, which only the whole of them tells.
        if (writesAsSent && !(!destinationTable.IncomingForeignKeys.IsEmpty && InsertsTakeDeletedKeys(destinationTable, pendingInserts, pendingDeletes)))
            return SentAsWritten(output!, CommitMergeAsSent(context, destinationTable, pendingInserts, pendingUpdates, pendingDeletes, output!, outputOrder!, whenClauses));
        NumberWrittenRows(context.Batch, sourceView, destinationTable, output,
            [.. pendingUpdates.Select(static row => (row.Page, row.Slot, (SqlValue[]?)row.OldValues)), .. pendingDeletes.Select(static row => (row.Page, row.Slot, (SqlValue[]?)row.OldValues))]);
        return CommitMerge(context, destinationTable, sourceView, pendingInserts, pendingUpdates, pendingDeletes, output, outputOrder, whenClauses, viewRowsTarget, joinWrite);

        // The matched rows in the order of the target's clustered key, the
        // heap's where it has none.
        List<(int Page, int Slot)> InClusteredOrder(List<(int Page, int Slot)> addresses)
        {
            if (ClusteredScan.Order(destinationTable, out _) is not { } order)
                return addresses;
            var matched = new HashSet<(int Page, int Slot)>(addresses);
            var ordered = order.FindAll(matched.Remove);
            ordered.AddRange(addresses.Where(matched.Contains));
            return ordered;
        }

        // Whether the seek path judges and writes each source row's action in
        // turn, as real's join pipelines them (probed 2026-10-17 against SQL
        // Server 2025: with another session holding the 700th of 1,000 target
        // rows, a NOLOCK reader counted 699 written, the statement holding
        // their X and waiting in U, nothing ahead): a statement whose actions
        // are judged one row at a time (MergeWritesAsSent), with no NOT
        // MATCHED BY SOURCE pass, no cap and no DELETE, whose OUTPUT, if any,
        // goes to a client reading it as it comes or to no consumer at all —
        // and whose clauses read nothing of the target but the matched row, a
        // subquery or function reading it as the statement found it (probed
        // 2026-12-30 against SQL Server 2025).
        bool StreamsBySourceRow() =>
            !hasNotMatchedBySource
            && !capped
            && snapshot is null
            && sourceView is null && viewRowsTarget is null && joinWrite is null
            && (writesAsSent || output is null)
            && !whenClauses.Exists(static clause => clause.Action == MergeActionKind.Delete)
            && !whenClauses.Exists(clause => clause.MayReadTarget ??= MayReadTarget(destinationTable, clause.Expressions(destinationTable)))
            && MergeWritesAsSent(context.Batch, destinationTable, whenClauses)
            && !SetsWhatItMatchesBy();

        // Whether an update sets a column the ON reads of the target, or one a
        // computed column it reads may come of, or changes a rowversion it
        // reads, or whatever a subquery or a function in it does: a row written
        // by one source row's turn would then be out of reach of the seek of
        // the next that matches it, which is Msg 8672, or in that of one that
        // doesn't.
        bool SetsWhatItMatchesBy()
        {
            if (!whenClauses.Exists(static clause => clause.Action == MergeActionKind.Update))
                return false;
            if (MayReadTarget(destinationTable, [onPredicate]))
                return true;
            var collation = destinationTable.Names;
            var columns = destinationTable.Columns;
            var sets = false;
            onPredicate.VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
                sets |= whenClauses.Exists(clause => clause.Action == MergeActionKind.Update && clause.Assignments is not null
                    && (clause.Assignments.Exists(assignment => assignment.Ordinal >= 0 && collation.Equals(columns[assignment.Ordinal].Name, name.Leaf))
                        || Array.Exists(columns, column => (column.Computed is not null || column.Type is RowVersionSqlType) && collation.Equals(column.Name, name.Leaf))))));
            return sets;
        }

        // The streamed seek path: each source row's matches sought, its action
        // queued and written, its OUTPUT row handed on. A target row the
        // statement itself inserted is no match, and one an earlier source
        // row matched is judged against the row as that one matched it — a
        // second match of a row it updated being Msg 8672.
        IEnumerable<byte[]> WriteBySourceRow(MergeActionWriter writer)
        {
            var acted = new Dictionary<(int Page, int Slot), (SqlValue[] Values, bool Updated, int By)>();
            HashSet<(int Page, int Slot)>? inserted = null;
            int writtenInserts = 0, writtenUpdates = 0;
            using var reading = streamedSource;
            for (var si = 0; si < sourceRows.Count || PullSource(); si++)
            {
                context.Batch.PollCancellation();
                var sourceValues = sourceRows[si];
                var matched = false;
                for (var reads = 1; ; reads++)
                {
                    var putBack = Volatile.Read(ref destinationTable.KeysPutBack);
                    foreach (var (page, slot, candidateBytes) in targetSeek!(name => ResolveCombined(null, sourceValues, name)))
                    {
                        if (inserted?.Contains((page, slot)) == true)
                            continue;
                        if (acted.TryGetValue((page, slot), out var prior))
                        {
                            // Met again as the seek is read again.
                            if (prior.By == si)
                                continue;
                            if (!OnMatches(new RuntimeContext(name => ResolveCombined(prior.Values, sourceValues, name), context.Batch)))
                                continue;
                            matched = true;
                            if (PickClause(whenClauses, WhenClauseKind.Matched, prior.Values, sourceValues, context.Batch, ResolveCombined) is null)
                                continue;
                            if (prior.Updated)
                                throw SimulatedSqlException.MergeMultiMatch();
                            // Held since an earlier source row matched it and declined.
                            RunStep(new MergeStep(si, page, slot, prior.Values, [si]));
                            acted[(page, slot)] = (prior.Values, true, si);
                            continue;
                        }
                        var rowBytes = candidateBytes;
                        var hold = AwaitTargetRow(page, slot, ref rowBytes);
                        while (hold != TargetRowHold.Gone)
                        {
                            var candidateValues = DecodeFullRow(destinationTable, rowBytes);
                            EvaluateComputedColumns(destinationTable, candidateValues, context.Batch);
                            if (!RowSecurity.Admits(context.Batch, destinationTable, candidateValues)
                                || !OnMatches(new RuntimeContext(name => ResolveCombined(candidateValues, sourceValues, name), context.Batch)))
                            {
                                context.Batch.ReleaseTargetRow(destinationTable, page, slot, hold);
                                break;
                            }
                            if (!HoldMatchedRow(page, slot, ref hold, ref rowBytes))
                                continue;
                            matched = true;
                            var updatesBefore = pendingUpdates.Count;
                            RunStep(new MergeStep(si, page, slot, candidateValues, [si]));
                            acted[(page, slot)] = (candidateValues, pendingUpdates.Count > updatesBefore, si);
                            break;
                        }
                    }
                    // A row another session's write took out of the seek's reach
                    // since the wait ahead of the match is waited out at this
                    // source row's turn, as real's seek waits on the key it
                    // left, and sought again. The wait ahead judged every source
                    // row there was against the writes in flight then, so only a
                    // write it passed over, one since, or a row read from the
                    // source since, is new.
                    // One row matched says nothing of the others the key may have.
                    if (reads == MaxTargetWalks
                        || !(((streamedSource is not null || passedOver || Volatile.Read(ref destinationTable.RowsSuperseded) - statement.RowsSuperseded != superseded)
                                && destinationTable.HoldsSupersededRows
                                && AwaitSupersededTargetRows(context.Batch, destinationTable, (_, image) => ImageMatches(image, [sourceValues])))
                            || Volatile.Read(ref destinationTable.KeysPutBack) != putBack))
                    {
                        break;
                    }
                }
                if (!matched && nmbtClause is not null && NotMatchedByTargetApplies(si))
                {
                    ApplyInsert(context, destinationTable, sourceView, nmbtClause, writeMasks, sourceValues, ResolveCombined, pendingInserts, insteadOfInsert: false);
                    Tag(si);
                }
                while (writtenUpdates < pendingUpdates.Count)
                {
                    if (writer.Write(MergeActionKind.Update, writtenUpdates++) is { } row)
                        yield return row;
                }
                while (writtenInserts < pendingInserts.Count)
                {
                    var row = writer.Write(MergeActionKind.Insert, writtenInserts++);
                    _ = (inserted ??= []).Add(writer.LastInserted);
                    if (row is not null)
                        yield return row;
                }
            }
            writer.Finish();
        }

        // The target's rows as the match reads them, and each waited for where
        // another session is writing it.
        IEnumerable<(int PageIndex, int SlotIndex, byte[] Bytes)> TargetRows() =>
            snapshot is { } at
                ? Selection.SnapshotRowsInKeyOrder(destinationTable, context.Batch, at, context.Connection.StatementIo?.Touch(destinationTable))
                : ClusteredScan.RowsWithAddress(destinationTable, context.Connection.StatementIo);
        TargetRowHold AwaitTargetRow(int page, int slot, ref byte[] rowBytes) =>
            snapshot is not null ? TargetRowHold.None
            : context.Batch.SettleTargetRow((page, slot), settling, ref rowBytes) ? context.Batch.AwaitTargetRow(destinationTable, page, slot, ref rowBytes)
            : TargetRowHold.Gone;

        // Reads a streamed source's next row into sourceRows.
        bool PullSource()
        {
            if (streamedSource is null || !streamedSource.MoveNext())
                return false;
            sourceRows.Add(streamedSource.Current);
            return true;
        }

        // Takes the lock a matched target row is acted on under: its X, or,
        // for a statement writing each action as it sends it, a U its write
        // converts. False when the row changed since rowBytes was read —
        // rowBytes then the row as it stands, hold Gone when it was deleted.
        bool HoldMatchedRow(int page, int slot, ref TargetRowHold hold, ref byte[] rowBytes)
        {
            // Of the rows a snapshot sees, those acted on are held as they are written.
            if (snapshot is not null)
                return true;
            if (!writesAsSent)
                return context.Batch.HoldQualifyingTargetRow(destinationTable, page, slot, ref hold, ref rowBytes, walkGeneration);
            if ((hold & TargetRowHold.Update) != 0 || !IsLockableTable(destinationTable))
                return true;
            var current = context.Batch.HoldTargetRowForUpdate(destinationTable, page, slot);
            hold |= TargetRowHold.Update;
            if (current is null)
            {
                context.Batch.ReleaseTargetRow(destinationTable, page, slot, hold);
                hold = TargetRowHold.Gone;
                return false;
            }
            if (Volatile.Read(ref destinationTable.Heap.MutationGeneration) == walkGeneration || current.AsSpan().SequenceEqual(rowBytes))
                return true;
            rowBytes = current;
            return false;
        }
    }

    /// <summary>
    /// Puts a <c>MERGE</c>'s source rows in the order real takes them in where
    /// two may match one target row, which it has to find out (Msg 8672):
    /// by the key, <c>NULL</c>s first, where the <c>ON</c> equates a source
    /// column of its own kind of type with each column of the target's unique
    /// clustered key. True where
    /// it has no such key, or a <c>NOT MATCHED BY SOURCE</c> clause, and real
    /// takes the rows that match nothing first, as they come, and the matched
    /// ones in the target's order. A source whose key columns are known to be
    /// unique keeps its order, as does a <c>MERGE</c> that only inserts
    /// (probed 2027-01-01 against SQL Server 2025). One that draws its
    /// identity values in the source's order (<see cref="DrawsIdentityAheadOfTheSort"/>)
    /// lists its <c>OUTPUT</c> by key all the same, the place of each source
    /// row in it then in <paramref name="listedAs"/>.
    /// </summary>
    /// <remarks>
    /// GORM's upsert reads the order: it gives the ids <c>OUTPUT</c> returns to
    /// its new objects first, which are the rows whose key is <c>NULL</c>.
    /// A <c>VALUES</c> list counts as unique on the first of its columns whose
    /// constants all differ and on no other; a parameter is no constant.
    /// </remarks>
    private static bool SortMergeSource(
        HeapTable target,
        List<SqlValue[]> sourceRows,
        SqlType[] sourceSchema,
        BareTableMergeSource? tableSource,
        int[][]? sourceKeys,
        List<WhenClause> whenClauses,
        bool hasNotMatchedBySource,
        MergeMatchPlan? match,
        out int[]? listedAs)
    {
        listedAs = null;
        if (!whenClauses.Exists(static clause => clause.Kind == WhenClauseKind.Matched))
            return false;
        var sourceOrdinals = Array.ConvertAll(match?.Keys ?? [], static key => key.SourceOrdinal);
        if (tableSource?.IsUniqueOn(sourceOrdinals) == true || (sourceKeys is [var known, ..] && Array.TrueForAll(known, ordinal => sourceOrdinals.Contains(ordinal))))
            return false;
        if (hasNotMatchedBySource || match is null || UniqueKeyAmong(target, Array.ConvertAll(match.Keys, static key => key.TargetOrdinal)) is not { } targetKey)
            return true;
        var keyOrdinals = Array.ConvertAll(targetKey, ordinal => Array.Find(match.Keys, key => key.TargetOrdinal == ordinal)!.SourceOrdinal);
        if (!targetKey.Zip(keyOrdinals).All(pair => KeepsItsKind(target.Columns[pair.First].Type, sourceSchema[pair.Second])))
            return false;
        var order = new MergeSourceOrder(keyOrdinals);
        if (DrawsIdentityAheadOfTheSort(target, whenClauses))
        {
            int[] places = [.. Enumerable.Range(0, sourceRows.Count)];
            var byRow = Comparer<int>.Create((x, y) => order.Compare(sourceRows[x], sourceRows[y]));
            if (places.Length <= RunSort.MaxRows)
                RunSort.Sort(places.AsSpan(), byRow);
            else
                places = [.. places.Order(byRow)];
            listedAs = new int[places.Length];
            for (var i = 0; i < places.Length; i++)
                listedAs[places[i]] = i;
            return false;
        }
        if (sourceRows.Count <= RunSort.MaxRows)
        {
            RunSort.Sort(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sourceRows), order);
        }
        else
        {
            SqlValue[][] sorted = [.. sourceRows.Order(order)];
            sourceRows.Clear();
            sourceRows.AddRange(sorted);
        }
        return false;
    }

    /// <summary>
    /// Whether real's plan for a sorted upsert draws the identity values
    /// beneath its sort: with a <c>DELETE</c> clause, into a heap, and into a
    /// table holding rows with an index beside the clustered one whose key no
    /// clause updates (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    private static bool DrawsIdentityAheadOfTheSort(HeapTable target, List<WhenClause> whenClauses)
    {
        if (whenClauses.Exists(static clause => clause.Action == MergeActionKind.Delete))
            return true;
        var clustered = false;
        var beside = false;
        foreach (var identity in target.IndexIdentities())
        {
            clustered |= identity.IndexId == 1;
            var key = identity switch { { Constraint: { } constraint } => constraint.FullOrdinals, { Index: { } index } => index.KeyFullOrdinals, _ => [] };
            beside |= identity.IndexId != 1 && !whenClauses.Exists(clause => clause.Assignments?.Exists(assignment => key.Contains(assignment.Ordinal)) == true);
        }
        return !clustered || (beside && target.Heap.HoldsRows);
    }

    /// <summary>Whether real compares a key of type <paramref name="target"/> with a source column without turning the one's kind of value into the other's.</summary>
    private static bool KeepsItsKind(SqlType target, SqlType source) => (target.Category, source.Category) switch
    {
        (SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money, SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money) => true,
        (SqlTypeCategory.Approximate, SqlTypeCategory.Approximate) => target == source,
        _ => target.Category == source.Category && SqlType.IsNationalStringCategory(target) == SqlType.IsNationalStringCategory(source),
    };

    /// <summary>Source rows by the values at <paramref name="ordinals"/>, a <c>NULL</c> first.</summary>
    private sealed class MergeSourceOrder(int[] ordinals) : IComparer<SqlValue[]>
    {
        public int Compare(SqlValue[]? x, SqlValue[]? y)
        {
            foreach (var ordinal in ordinals)
            {
                var (left, right) = (x![ordinal], y![ordinal]);
                var order = left.IsNull || right.IsNull ? right.IsNull.CompareTo(left.IsNull) : left.CompareTo(right);
                if (order != 0)
                    return order;
            }
            return 0;
        }
    }

    /// <summary>The columns of an enabled unique key or unfiltered unique index of <paramref name="table"/> all found among <paramref name="ordinals"/>, a clustered one's first; null for none.</summary>
    private static int[]? UniqueKeyAmong(HeapTable table, int[] ordinals)
    {
        int[]? found = null;
        foreach (var identity in table.IndexIdentities())
        {
            var key = identity switch
            {
                { Constraint: { IsDisabled: false } constraint } => constraint.FullOrdinals,
                { Index: { IsUnique: true, Filter: null, IsDisabled: false } index } => index.KeyFullOrdinals,
                _ => null,
            };
            if (key is null || !Array.TrueForAll(key, ordinal => ordinals.Contains(ordinal)))
                continue;
            if (identity.IndexId == 1)
                return key;
            found ??= key;
        }
        return found;
    }

    /// <summary>
    /// Whether a <c>MERGE</c> into <paramref name="table"/> writing as it
    /// sends (<see cref="WritesAsItSends"/>) writes each action as its
    /// <c>OUTPUT</c> row goes out, as real's pipeline does (probed 2026-10-09
    /// against SQL Server 2025: a reader two rows into 2,000 actions held the X
    /// of 20, a <c>NOLOCK</c> reader counting 20 written, and a duplicate key
    /// part way sent the rows before it): one whose actions are judged one row
    /// at a time — no update clause setting a key real sorts the whole set
    /// for, no trigger, history, indexed view, cascade or key referencing the
    /// table itself settling once every row is in.
    /// </summary>
    private static bool MergeWritesAsSent(BatchContext batch, HeapTable table, List<WhenClause> whenClauses)
    {
        if (table.GraphKind == GraphTableKind.Node
            || ReferencesItself(table)
            || HasAfterTrigger(batch, table, TriggerActions.Insert)
            || HasInsteadOfTrigger(batch, table, TriggerActions.Insert)
            || DeleteWriteOrder(batch, table, readsSubquery: false, top: null) == WriteOrder.WholeFirst)
        {
            return false;
        }
        var updated = new List<int>();
        foreach (var clause in whenClauses)
        {
            if (clause.Action == MergeActionKind.Update && clause.Assignments is not null)
            {
                foreach (var (ordinal, _) in clause.Assignments)
                    updated.Add(ordinal);
            }
        }
        return UpdateWriteOrder(batch, table, updated, readsSubquery: false, top: null) != WriteOrder.WholeFirst;
    }

    /// <summary>Whether a row the <c>MERGE</c> inserts carries the unique key of one it deletes.</summary>
    private static bool InsertsTakeDeletedKeys(
        HeapTable table, List<(SqlValue[] NewValues, SqlValue[]? SourceValues)> inserts, List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[]? SourceValues)> deletes)
    {
        if (inserts.Count == 0 || deletes.Count == 0)
            return false;
        return table.KeyConstraints.Exists(key => Taken(key.FullOrdinals)) || table.Indexes.Exists(index => index.IsUnique && Taken(index.KeyFullOrdinals));

        bool Taken(int[] ordinals)
        {
            var freed = new HashSet<SqlValueKey>(deletes.Count);
            foreach (var (_, _, oldValues, _) in deletes)
                _ = freed.Add(new(ReadKeyByFullOrdinals(ordinals, oldValues)));
            return inserts.Exists(insert => freed.Contains(new(ReadKeyByFullOrdinals(ordinals, insert.NewValues))));
        }
    }

    /// <summary>
    /// <see cref="CommitMerge"/> for a <c>MERGE</c> writing as it sends
    /// (<see cref="MergeWritesAsSent"/>): each action written, judged and
    /// checked as its <c>OUTPUT</c> row goes out, in the order the rows go.
    /// </summary>
    private static IEnumerable<byte[]> CommitMergeAsSent(
        ParserContext context,
        HeapTable table,
        List<(SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingInserts,
        List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingUpdates,
        List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[]? SourceValues)> pendingDeletes,
        OutputProjection output,
        List<(int Key, MergeActionKind Kind, int Index)> outputOrder,
        List<WhenClause> whenClauses)
    {
        var writer = new MergeActionWriter(context, table, pendingInserts, pendingUpdates, pendingDeletes, output, whenClauses);
        writer.BeginAll();
        // Where an insert takes a key a delete frees, the inserts go last.
        var frees = InsertsTakeDeletedKeys(table, pendingInserts, pendingDeletes);
        foreach (var (_, kind, index) in outputOrder.OrderBy(action => (frees && action.Kind == MergeActionKind.Insert, action.Key)))
        {
            context.Batch.PollCancellation();
            if (writer.Write(kind, index) is { } row)
                yield return row;
        }
        writer.Finish();
    }

    /// <summary>
    /// Writes a <c>MERGE</c>'s actions one at a time as <see cref="CommitMerge"/>
    /// writes them all — each judged, checked and written as it goes, its
    /// <c>OUTPUT</c> row projected — for a statement whose actions are judged
    /// one row at a time (<see cref="MergeWritesAsSent"/>).
    /// </summary>
    private sealed class MergeActionWriter
    {
        private readonly ParserContext context;
        private readonly HeapTable table;
        private readonly List<(SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingInserts;
        private readonly List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingUpdates;
        private readonly List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[]? SourceValues)> pendingDeletes;
        private readonly OutputProjection? output;
        private readonly List<int> updatedColumnOrdinals = [];
        private readonly UndoLog? undoLog;
        private readonly bool lockableTable;
        private readonly TableChangeTracking? tracking;
        private readonly int[] keyOrdinals;
        private readonly int[]? trackedColumns;
        private readonly int[]? lobColumns;
        private readonly SqlValue[] nullTarget;
        private readonly bool inserts;
        private UniqueKeyWriteGuard? keyGuard;
        private bool begun;

        /// <summary>The one action being written, as the key checks take it.</summary>
        private readonly List<(int PageIndex, int SlotIndex, SqlValue[] FullNew, SqlValue[]? FullOld)> affected = [default];

        /// <summary>Where the last insert landed.</summary>
        public (int Page, int Slot) LastInserted;

        public MergeActionWriter(
            ParserContext context,
            HeapTable table,
            List<(SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingInserts,
            List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingUpdates,
            List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[]? SourceValues)> pendingDeletes,
            OutputProjection? output,
            List<WhenClause> whenClauses)
        {
            this.context = context;
            this.table = table;
            this.pendingInserts = pendingInserts;
            this.pendingUpdates = pendingUpdates;
            this.pendingDeletes = pendingDeletes;
            this.output = output;
            this.inserts = HasMergeAction(whenClauses, MergeActionKind.Insert);
            foreach (var clause in whenClauses)
            {
                if (clause.Action != MergeActionKind.Update || clause.Assignments is null)
                    continue;
                foreach (var (ordinal, _) in clause.Assignments)
                {
                    if (!this.updatedColumnOrdinals.Contains(ordinal))
                        this.updatedColumnOrdinals.Add(ordinal);
                }
            }
            var batch = context.Batch;
            this.undoLog = table.IsTableVariable ? batch.CurrentTableVarUndoLog : batch.CurrentUndoLog;
            this.lockableTable = IsLockableTable(table);
            this.tracking = table.ChangeTracking;
            this.keyOrdinals = this.tracking is null ? [] : TableChangeTracking.KeyOrdinals(table);
            this.trackedColumns = this.tracking?.UpdatedColumns(table, this.keyOrdinals, this.updatedColumnOrdinals);
            this.lobColumns = LegacyLobColumnsAmong(table, this.updatedColumnOrdinals);
            this.nullTarget = new SqlValue[table.Columns.Length];
            for (var i = 0; i < this.nullTarget.Length; i++)
                this.nullTarget[i] = SqlValue.Null(table.Columns[i].Type);
        }

        /// <summary>
        /// Judges every queued action ahead of the first write, as a statement
        /// whose actions were all computed first does: a read-only database. In a
        /// <c>SNAPSHOT</c> transaction each is judged as it is due, the rows
        /// before one in conflict sent (probed 2026-12-26 against SQL Server
        /// 2025).
        /// </summary>
        public void BeginAll()
        {
            var batch = this.context.Batch;
            if (VersionStore.WriterSnapshotXid(batch, this.table) is not null)
                return;
            if (this.pendingInserts.Count + this.pendingUpdates.Count + this.pendingDeletes.Count > 0)
                this.table.OwningDatabase?.RejectWriteWhenReadOnly();
            if (this.pendingInserts.Count + this.pendingUpdates.Count > 0)
                this.keyGuard = BeginUniqueKeyGuard(batch, this.table);
            this.begun = true;
        }

        /// <summary>Writes one queued action, its <c>OUTPUT</c> row back when the statement has one.</summary>
        public byte[]? Write(MergeActionKind kind, int index)
        {
            if (!this.begun)
            {
                // Judged as it is due, the first write meeting the database.
                var batch = this.context.Batch;
                switch (kind)
                {
                    case MergeActionKind.Update:
                        HoldAgainstSnapshot(batch, this.table, (this.pendingUpdates[index].Page, this.pendingUpdates[index].Slot), delete: false);
                        break;
                    case MergeActionKind.Delete:
                        HoldAgainstSnapshot(batch, this.table, (this.pendingDeletes[index].Page, this.pendingDeletes[index].Slot), delete: true);
                        break;
                }
                this.table.OwningDatabase?.RejectWriteWhenReadOnly();
                if (kind != MergeActionKind.Delete)
                    this.keyGuard ??= BeginUniqueKeyGuard(batch, this.table);
            }
            return kind switch
            {
                MergeActionKind.Delete => this.WriteDelete(index),
                MergeActionKind.Update => this.WriteUpdate(index),
                _ => this.WriteInsert(index),
            };
        }

        /// <summary>Records the statement's last identity value, once its last action is written.</summary>
        public void Finish()
        {
            if (this.inserts)
                SettleMergeIdentity(this.context, this.table, this.pendingInserts, draws: true);
        }

        // Each action's write and checks, as CommitMerge's are, and its OUTPUT row.
        private byte[]? WriteDelete(int index)
        {
            var (page, slot, oldValues, sourceValues) = this.pendingDeletes[index];
            DeleteRowAt(this.context, this.table, page, slot, oldValues, this.undoLog);
            EnforceIncomingForeignKeysOnDelete(this.table, [oldValues], this.context, "MERGE", depth: 0);
            return this.output?.ProjectRow(this.context.Batch, insertedValues: this.nullTarget, deletedValues: oldValues, sourceValues: sourceValues, action: "DELETE");
        }

        private byte[]? WriteUpdate(int index)
        {
            var batch = this.context.Batch;
            var table = this.table;
            var (page, slot, oldValues, newValues, sourceValues) = this.pendingUpdates[index];
            this.affected[0] = (page, slot, newValues, oldValues);
            EnforceKeysForUpdate(table, this.affected, batch, onlyRow: 0);
            if (this.lobColumns is not null)
                NoteRootedLobNulls(table, this.lobColumns, page, slot, oldValues, newValues);
            List<(SqlValue[] OldKey, SqlValue[] NewKey)>? keyMoves = null;
            this.tracking?.RecordUpdate(batch, table, this.keyOrdinals, oldValues, newValues, this.trackedColumns, setsKey: false, ref keyMoves);
            List<(SqlValue[] Before, SqlValue[] After)>? capturedMoves = null;
            ChangeDataCapture.Update(batch, table, oldValues, newValues, this.pendingUpdates.Count > 1, ref capturedMoves);
            ChangeDataCapture.Updated(batch, table, capturedMoves);
            var storedNew = ProjectStoredValues(table, newValues);
            if (this.lockableTable)
            {
                batch.AcquireRowLockTxScoped(table, page, slot, LockMode.Exclusive, RowLockPurpose.UpdatePreImage);
                batch.NoteSupersededRow(table, page, slot);
            }
            var rewritten = RowEncoder.EncodeRow(table.StoredColumns, storedNew, table.Heap);
            var gaps = this.lockableTable ? ProbeForRewrite(batch, table, page, slot, rewritten) : null;
            var versionKept = this.lockableTable && CaptureMergeVersion(batch, table, page, slot, VersionWriteKind.Update, rewritten);
            NoteRewrites(batch, this.undoLog, table, this.updatedColumnOrdinals, this.pendingUpdates.Count);
            UpdateCheckedRow(batch, table, this.affected, 0, rewritten, storedNew, this.undoLog, reclaimSuperseded: !versionKept, this.keyGuard, gaps);
            this.undoLog?.EndRewrites();
            ClusteredScan.NoteKeyAssignment(table, this.updatedColumnOrdinals, (page, slot), this.undoLog);
            EnforceOutgoingForeignKeys(table, [newValues], this.context, "MERGE", updatedOrdinals: this.updatedColumnOrdinals);
            EnforceLandedRowChecks(table, newValues, batch, "MERGE", new(this.updatedColumnOrdinals));
            NoteColumnsAssigned(batch, table, this.updatedColumnOrdinals, 1);
            IndexUsageAccounting.NoteWrite(batch, table, WriteKind.Update, 1, this.updatedColumnOrdinals);
            return this.output?.ProjectRow(batch, insertedValues: newValues, deletedValues: oldValues, sourceValues: sourceValues, action: "UPDATE");
        }

        private byte[]? WriteInsert(int index)
        {
            var batch = this.context.Batch;
            var table = this.table;
            var (newValues, sourceValues) = this.pendingInserts[index];
            this.affected[0] = (-1, 0, newValues, null);
            EnforceKeysForUpdate(table, this.affected, batch, onlyRow: 0);
            this.tracking?.RecordRow(batch, table, newValues, ChangeTrackingOperation.Insert);
            ChangeDataCapture.Insert(batch, table, newValues);
            var storedNew = ProjectStoredValues(table, newValues);
            var image = RowEncoder.EncodeRow(table.StoredColumns, storedNew, table.Heap);
            var guard = this.keyGuard;
            (int PageIndex, int SlotIndex) landed;
            while ((landed = InsertRow(batch, table, image, this.undoLog, guard: guard, storedValues: storedNew)).PageIndex < 0)
                guard = RecheckAffectedRow(batch, table, this.affected, 0, image);
            this.LastInserted = landed;
            EnforceOutgoingForeignKeys(table, [newValues], this.context, "MERGE");
            EnforceEdgeConstraints(table, newValues, this.context, "MERGE");
            EnforceLandedRowChecks(table, newValues, batch, "MERGE");
            this.context.Connection.StatementIo?.CountWrite(table);
            return this.output?.ProjectRow(batch, insertedValues: newValues, deletedValues: this.nullTarget, sourceValues: sourceValues, action: "INSERT");
        }
    }

    /// <summary>
    /// Per column of <paramref name="table"/>, whether it is a non-persisted
    /// computed column no key or index holds — the kind a row decode evaluates
    /// without raising (see <see cref="EvaluateComputedColumns"/>); null when
    /// the table has none.
    /// </summary>
    private static bool[]? LazilyComputedColumns(HeapTable table)
    {
        bool[]? lazy = null;
        for (var i = 0; i < table.Columns.Length; i++)
        {
            if (table.Columns[i] is { Computed: not null, IsPersisted: false } && !IsKeyedColumn(table, i))
                (lazy ??= new bool[table.Columns.Length])[i] = true;
        }
        return lazy;
    }

    /// <summary>
    /// <paramref name="conjuncts"/> with those reading one of the target's
    /// <paramref name="lazilyComputed"/> columns moved after the rest, each
    /// group in written order.
    /// </summary>
    private static BooleanExpression[] ComputedReadsLast(BooleanExpression[] conjuncts, MergeSides sides, bool[] lazilyComputed)
    {
        var readsComputed = new bool[conjuncts.Length];
        var any = false;
        for (var i = 0; i < conjuncts.Length; i++)
        {
            var reads = false;
            conjuncts[i].VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
                reads |= sides.TryClassify(name, out var isTarget, out var ordinal, out _) && isTarget && lazilyComputed[ordinal]));
            any |= readsComputed[i] = reads;
        }
        if (!any)
            return conjuncts;
        var ordered = new List<BooleanExpression>(conjuncts.Length);
        for (var i = 0; i < conjuncts.Length; i++)
        {
            if (!readsComputed[i])
                ordered.Add(conjuncts[i]);
        }
        for (var i = 0; i < conjuncts.Length; i++)
        {
            if (readsComputed[i])
                ordered.Add(conjuncts[i]);
        }
        return [.. ordered];
    }

    /// <summary>
    /// Walks the WHEN clauses of a given kind in declaration order and
    /// returns the first one whose <c>AND</c> search condition is
    /// satisfied (or absent). Returns null when no clause of that kind
    /// applies.
    /// </summary>
    private static WhenClause? PickClause(
        List<WhenClause> clauses,
        WhenClauseKind kind,
        SqlValue[]? targetValues,
        SqlValue[]? sourceValues,
        BatchContext batch,
        Func<SqlValue[]?, SqlValue[]?, MultiPartName, SqlValue> resolveCombined)
    {
        foreach (var clause in clauses)
        {
            if (clause.Kind != kind)
                continue;
            if (clause.SearchCondition is { } cond)
            {
                var result = cond.Run(new RuntimeContext(name => resolveCombined(targetValues, sourceValues, name), batch));
                if (result != true)
                    continue;
            }
            return clause;
        }
        return null;
    }

    /// <summary>
    /// Msg 3960 for a row a <c>SNAPSHOT</c> transaction's MERGE acts on that
    /// another has changed since the snapshot, one still changing it waited out
    /// first. Nothing at any other level.
    /// </summary>
    private static void HoldAgainstSnapshot(BatchContext batch, HeapTable table, (int Page, int Slot) address, bool delete)
    {
        if (VersionStore.WriterSnapshotXid(batch, table) is null)
            return;
        batch.AcquireRowLockTxScoped(table, address.Page, address.Slot, LockMode.Exclusive, delete ? RowLockPurpose.Delete : RowLockPurpose.UpdatePreImage);
        VersionStore.CheckSnapshotUpdateConflict(batch, table, address, delete);
    }

    /// <summary>
    /// The WHEN MATCHED clause that acts on a target row, and which of the
    /// source rows matching it, in source order, it acts for: each joined row
    /// picks a clause of its own or none, so a row the first of them declines
    /// is another's to act on. Two that act are Msg 8672 unless both delete the
    /// row, which goes once, by the first (probed 2026-12-26 against SQL Server
    /// 2025). Null when none acts.
    /// </summary>
    private static (WhenClause Clause, int By)? PickMatched(
        List<WhenClause> whenClauses, SqlValue[] targetValues, List<SqlValue[]> sourceRows, List<int> matchedSources, BatchContext batch,
        Func<SqlValue[]?, SqlValue[]?, MultiPartName, SqlValue> resolveCombined)
    {
        (WhenClause Clause, int By)? chosen = null;
        foreach (var si in matchedSources)
        {
            if (PickClause(whenClauses, WhenClauseKind.Matched, targetValues, sourceRows[si], batch, resolveCombined) is not { } clause)
                continue;
            if (chosen is not var (first, _))
                chosen = (clause, si);
            else if (first.Action == MergeActionKind.Update || clause.Action == MergeActionKind.Update)
                throw SimulatedSqlException.MergeMultiMatch();
        }
        return chosen;
    }

    /// <summary>The logical column values of a stored row of <paramref name="table"/>, computed columns included.</summary>
    private static SqlValue[] FullImage(HeapTable table, byte[] rowBytes, BatchContext batch)
    {
        var fullValues = DecodeFullRow(table, rowBytes);
        EvaluateComputedColumns(table, fullValues, batch);
        return fullValues;
    }

    private static void ApplyChosenMatchedAction(
        ParserContext context,
        HeapTable destinationTable,
        View? sourceView,
        WhenClause clause,
        MaskingFunction?[]? writeMasks,
        int pageIndex,
        int slotIndex,
        SqlValue[] targetValues,
        SqlValue[]? sourceValues,
        Func<SqlValue[]?, SqlValue[]?, MultiPartName, SqlValue> resolveCombined,
        List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingUpdates,
        List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[]? SourceValues)> pendingDeletes)
    {
        if (clause.Action == MergeActionKind.Delete)
        {
            RowSecurity.EnforceBlock(context.Batch, destinationTable, BlockOperation.BeforeDelete, targetValues);
            pendingDeletes.Add((pageIndex, slotIndex, targetValues, sourceValues));
            return;
        }
        RowSecurity.EnforceBlock(context.Batch, destinationTable, BlockOperation.BeforeUpdate, targetValues);
        // UPDATE: compute new row using assignments evaluated against the same pre-update snapshot.
        context.Batch.BumpRowStamp();
        var newValues = new SqlValue[destinationTable.Columns.Length];
        Array.Copy(targetValues, newValues, targetValues.Length);

        // The variables first, which the columns read as just assigned, as
        // ComputeUpdatedRow has them (probed 2026-12-30 against SQL Server 2025).
        var runtime = new RuntimeContext(name => resolveCombined(targetValues, sourceValues, name), context.Batch, runningVariables: true);
        foreach (var variableAssignment in clause.VariableAssignments ?? [])
            _ = variableAssignment.Run(runtime);
        foreach (var (ord, expr) in clause.Assignments!)
        {
            var raw = expr.Run(runtime);
            if (writeMasks?[ord] is { } mask)
                raw = DataMasking.ForStorage(mask.Apply(raw, destinationTable.Columns[ord].Type));
            raw = EnforceMaxLength(raw, destinationTable.Columns[ord], destinationTable, context.Batch);
            newValues[ord] = SqlValue.NameVariantBase(raw, CoerceForWrite(raw, destinationTable.Columns[ord], context.Batch), expr.ResultReportsNumeric);
            EnforceRule(destinationTable, newValues, ord, context.Batch);
        }
        WriteAssignedColumnSet(destinationTable, clause.Assignments!, newValues);

        StampUpdatedRow(destinationTable, newValues, context.Batch);
        // A trigger that takes the update writes what it will itself.
        if (!ReplacedByInsteadOfTrigger(context.Batch, destinationTable, sourceView))
        {
            EnforceNotNull(destinationTable, newValues, "UPDATE");
            EnforceCheckConstraints(destinationTable, newValues, context.Batch, "UPDATE", reportedVerb: "MERGE", deferFunctionChecks: true, assigned: new(clause.Assignments!));
            RowSecurity.EnforceBlock(context.Batch, destinationTable, BlockOperation.AfterUpdate, newValues);

            // WITH CHECK OPTION: post-update row must still satisfy the view's
            // visibility chain. Raised before commit so a violating row leaves
            // the heap unchanged.
            if (sourceView?.CheckOptionCheck is { } co && !co(newValues, context.Batch))
                throw SimulatedSqlException.ViewCheckOptionViolation();
        }

        pendingUpdates.Add((pageIndex, slotIndex, targetValues, newValues, sourceValues));
    }

    private static void ApplyInsert(
        ParserContext context,
        HeapTable destinationTable,
        View? sourceView,
        WhenClause clause,
        MaskingFunction?[]? writeMasks,
        SqlValue[] sourceValues,
        Func<SqlValue[]?, SqlValue[]?, MultiPartName, SqlValue> resolveCombined,
        List<(SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingInserts,
        bool insteadOfInsert,
        View? triggerView = null)
    {
        context.Batch.BumpRowStamp();
        var rowValues = triggerView is not null ? UnsuppliedViewRow(triggerView) : new SqlValue[destinationTable.Columns.Length];
        for (var i = 0; i < rowValues.Length && triggerView is null; i++)
            rowValues[i] = SqlValue.Null(destinationTable.Columns[i].Type);

        var identityOrdinal = destinationTable.IdentityOrdinal;
        var identityColumn = identityOrdinal >= 0 ? destinationTable.Columns[identityOrdinal] : null;
        var identityInsertOn = identityColumn is not null
            && ReferenceEquals(context.Connection.IdentityInsertTable, destinationTable);

        var identityListed = false;
        for (var i = 0; i < clause.InsertColumns!.Length; i++)
        {
            if (ReferenceEquals(clause.InsertColumns[i], identityColumn))
            {
                identityListed = true;
                break;
            }
        }
        if (identityColumn is not null)
        {
            if (identityListed && !identityInsertOn)
                throw SimulatedSqlException.CannotInsertExplicitIdentity(destinationTable.Name);
            if (!identityListed && identityInsertOn)
                throw SimulatedSqlException.ExplicitIdentityRequired(destinationTable.Name);
        }

        // The row draws its identity value as it reaches the insert, ahead of
        // its defaults and conversions, and never gives it back: a row failing
        // in them uses one up, as an INSERT's does (probed 2026-10-04 against
        // SQL Server 2025). INSTEAD OF INSERT draws none.
        Int128? drawnIdentity = identityColumn is not null && !identityListed && !insteadOfInsert ? GenerateIdentity(identityColumn) : null;

        // Defaults for columns absent from the INSERT branch's list.
        for (var i = 0; i < destinationTable.Columns.Length; i++)
        {
            var column = destinationTable.Columns[i];
            if (column.Default is null) continue;
            var listed = false;
            for (var j = 0; j < clause.InsertColumns.Length; j++)
            {
                if (ReferenceEquals(clause.InsertColumns[j], column))
                {
                    listed = true;
                    break;
                }
            }
            if (listed) continue;
            var defaultValue = column.Default.Run(new RuntimeContext(name => throw SimulatedSqlException.InvalidColumnName(name), context.Batch));
            rowValues[i] = CoerceForInsert(EnforceMaxLength(defaultValue, column, destinationTable, context.Batch), column);
        }

        var sourceRuntime = new RuntimeContext(name => resolveCombined(null, sourceValues, name), context.Batch);
        for (var i = 0; i < clause.InsertColumns.Length; i++)
        {
            var targetColumn = clause.InsertColumns[i];
            var ordinal = -1;
            for (var j = 0; j < destinationTable.Columns.Length; j++)
            {
                if (ReferenceEquals(destinationTable.Columns[j], targetColumn))
                {
                    ordinal = j;
                    break;
                }
            }
            if (clause.InsertValues![i] is Parser.Expressions.DefaultValueExpression)
            {
                // DEFAULT takes the column's default, NULL without one; a
                // rowversion column draws its value below.
                if (targetColumn.Type != SqlType.RowVersion)
                {
                    rowValues[ordinal] = targetColumn.Default is { } columnDefault
                        ? CoerceForInsert(EnforceMaxLength(columnDefault.Run(new RuntimeContext(name => throw SimulatedSqlException.InvalidColumnName(name), context.Batch)), targetColumn, destinationTable, context.Batch), targetColumn)
                        : SqlValue.Null(targetColumn.Type);
                }
                continue;
            }
            var source = clause.InsertValues[i].Run(sourceRuntime);
            if (writeMasks?[ordinal] is { } mask)
                source = DataMasking.ForStorage(mask.Apply(source, targetColumn.Type));
            source = EnforceMaxLength(source, targetColumn, destinationTable, context.Batch);
            var coerced = SqlValue.NameVariantBase(source, CoerceForWrite(source, targetColumn, context.Batch), clause.InsertValues[i].ResultReportsNumeric);
            rowValues[ordinal] = coerced;
            if (targetColumn.IsColumnSet)
            {
                if (Array.Exists(clause.InsertColumns, static column => column.IsSparse))
                    throw SimulatedSqlException.ColumnSetAndSparseColumnWritten();
                Parser.Expressions.ColumnSetValue.Write(destinationTable, targetColumn, rowValues, coerced);
            }

            if (ReferenceEquals(targetColumn, identityColumn))
            {
                if (coerced.IsNull)
                {
                    throw IsConstantNull(clause.InsertValues[i], context.Batch)
                        ? SimulatedSqlException.DefaultOrNullNotAllowedForIdentity()
                        : SimulatedSqlException.CannotInsertNull(targetColumn.Name, QualifyForNullMessage(destinationTable), "UPDATE");
                }
                identityColumn.Identity!.ObserveExplicit(IdentityState.FromSqlValue(coerced));
            }
        }

        if (identityColumn is not null && !identityListed)
        {
            if (insteadOfInsert)
            {
                // INSTEAD OF INSERT: typed default for identity, matching
                // the table-target INSERT path (probe-confirmed).
                rowValues[identityOrdinal] = CoerceForIdentity(0L, identityColumn);
            }
            else
            {
                rowValues[identityOrdinal] = CoerceForIdentity(drawnIdentity!.Value, identityColumn);
            }
        }

        for (var i = 0; i < destinationTable.Columns.Length; i++)
        {
            if (destinationTable.Columns[i].Type == SqlType.RowVersion)
                rowValues[i] = SqlValue.FromRowVersion(context.Batch.DatabaseFor(destinationTable).AllocateRowVersion());
        }

        if (destinationTable.GraphKind != GraphTableKind.None)
            SettleGraphColumns(destinationTable, rowValues, clause.InsertColumns, context.Batch);
        StampInsertedPeriod(destinationTable, rowValues, context.Batch);
        EvaluateComputedColumns(destinationTable, rowValues, context.Batch);
        if (!insteadOfInsert)
        {
            // A MERGE's insert reports Msg 515 as "UPDATE fails." and Msg 547
            // as the MERGE statement's (probed 2026-10-01 against SQL Server 2025).
            EnforceMergeInsertNotNull(destinationTable, rowValues, clause);
            EnforceCheckConstraints(destinationTable, rowValues, context.Batch, reportedVerb: "MERGE", deferFunctionChecks: true);
            RowSecurity.EnforceBlock(context.Batch, destinationTable, BlockOperation.AfterInsert, rowValues);
        }

        // WITH CHECK OPTION on the post-insert row, matching INSERT-through-view.
        // Skipped for INSTEAD OF INSERT because the trigger body's own DML is
        // what actually lands a row; the view's CheckOption only gates direct
        // heap writes through it.
        if (!insteadOfInsert && sourceView?.CheckOptionCheck is { } co && !co(rowValues, context.Batch))
            throw SimulatedSqlException.ViewCheckOptionViolation();

        pendingInserts.Add((rowValues, sourceValues));
    }

    /// <summary>Settles the identity functions after a MERGE with an insert action (<see cref="SimulatedDbConnection.SettleInsertIdentity"/>).</summary>
    private static void SettleMergeIdentity(ParserContext context, HeapTable table, List<(SqlValue[] NewValues, SqlValue[]? SourceValues)> inserts, bool draws)
    {
        draws &= table.IdentityOrdinal >= 0;
        var last = draws && inserts.Count > 0 ? inserts[^1].NewValues[table.IdentityOrdinal] : default(SqlValue?);
        context.Connection.SettleInsertIdentity(draws, last is { IsNull: false } value ? IdentityState.FromSqlValue(value) : null);
    }

    private static SimulatedStatementOutcome CommitMerge(
        ParserContext context,
        HeapTable destinationTable,
        View? sourceView,
        List<(SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingInserts,
        List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[] NewValues, SqlValue[]? SourceValues)> pendingUpdates,
        List<(int Page, int Slot, SqlValue[] OldValues, SqlValue[]? SourceValues)> pendingDeletes,
        OutputProjection? output,
        List<(int Key, MergeActionKind Kind, int Index)>? outputOrder,
        List<WhenClause> whenClauses,
        View? viewRowsTarget,
        JoinViewMergePlan? joinWrite = null,
        List<int>? updatedColumnOrdinals = null)
    {
        if (context.Batch.IsSkipping)
            return SkippedWrite(context.Batch, output);
        if (joinWrite is not null)
            return CommitJoinViewMerge(context, destinationTable, joinWrite, pendingInserts, pendingUpdates, pendingDeletes, output, outputOrder, whenClauses);

        // UPDATE(col) / COLUMNS_UPDATED() report the statement's SET-clause
        // membership rather than what any row actually changed, so the mask
        // is the union of every WHEN MATCHED THEN UPDATE clause's targets
        // whether or not that clause fired. A join view's write hands in the
        // base-table ordinals its SET lists reach.
        if (updatedColumnOrdinals is null)
        {
            updatedColumnOrdinals = [];
            foreach (var clause in whenClauses)
            {
                if (clause.Action != MergeActionKind.Update || clause.Assignments is null)
                    continue;
                foreach (var (ordinal, _) in clause.Assignments)
                {
                    if (!updatedColumnOrdinals.Contains(ordinal))
                        updatedColumnOrdinals.Add(ordinal);
                }
            }
        }

        // Per-action INSTEAD OF detection. INSTEAD OF triggers live on the
        // view when the target is a view, otherwise on the base table.
        // When set, the corresponding pending list bypasses the heap-write +
        // AFTER-trigger path and fires its INSTEAD OF trigger with would-be
        // values. Real SQL Server allows a mixed MERGE where, say, INSERT
        // routes through INSTEAD OF while UPDATE writes to the heap normally
        // — each action is decided independently.
        // A view that has none leaves its base table's to fire, whose
        // pseudo-tables have the table's columns.
        var insteadOfInsertView = ViewWithInsteadOf(context.Batch, sourceView, TriggerActions.Insert);
        var insteadOfUpdateView = ViewWithInsteadOf(context.Batch, sourceView, TriggerActions.Update);
        var insteadOfDeleteView = ViewWithInsteadOf(context.Batch, sourceView, TriggerActions.Delete);
        var insteadOfBase = (SchemaObject?)viewRowsTarget ?? destinationTable;
        var insertReplaced = insteadOfInsertView is not null || HasInsteadOfTrigger(context.Batch, insteadOfBase, TriggerActions.Insert);
        var insteadOfInsert = pendingInserts.Count > 0 && insertReplaced;
        var updateReplaced = insteadOfUpdateView is not null || HasInsteadOfTrigger(context.Batch, insteadOfBase, TriggerActions.Update);
        var insteadOfUpdate = pendingUpdates.Count > 0 && updateReplaced;
        var deleteReplaced = insteadOfDeleteView is not null || HasInsteadOfTrigger(context.Batch, insteadOfBase, TriggerActions.Delete);
        var insteadOfDelete = pendingDeletes.Count > 0 && deleteReplaced;

        // SNAPSHOT isolation write-conflict, as CommitUpdate and CommitDelete
        // judge it: a row another transaction changed since the snapshot is
        // Msg 3960.
        foreach (var (page, slot, _, _, _) in pendingUpdates)
            HoldAgainstSnapshot(context.Batch, destinationTable, (page, slot), delete: false);
        foreach (var (page, slot, _, _) in pendingDeletes)
            HoldAgainstSnapshot(context.Batch, destinationTable, (page, slot), delete: true);

        // The guard's second check, for a write another session raced, reads
        // the same list the check below does: the updates first, then the inserts.
        List<(int PageIndex, int SlotIndex, SqlValue[] FullNew, SqlValue[]? FullOld)>? pseudoAffected = null;
        UniqueKeyWriteGuard? keyGuard = null;
        // Validate key constraints across only the actions that actually
        // hit the heap. INSTEAD OF action lists bypass key checks since
        // they never reach the heap — the trigger body's own DML lands
        // with its own validation.
        if ((!insteadOfInsert && pendingInserts.Count > 0) || (!insteadOfUpdate && pendingUpdates.Count > 0))
        {
            pseudoAffected = [];
            if (!insteadOfUpdate)
            {
                foreach (var (page, slot, oldValues, newValues, _) in pendingUpdates)
                    pseudoAffected.Add((page, slot, newValues, oldValues));
            }
            if (!insteadOfInsert)
            {
                // For inserts, the "address" of the new row doesn't exist yet;
                // (-1, i) is sentinel — never collides with a real heap address.
                for (var i = 0; i < pendingInserts.Count; i++)
                    pseudoAffected.Add((-1, i, pendingInserts[i].NewValues, FullOld: null));
            }
            if (pseudoAffected.Count > 0)
            {
                keyGuard = BeginUniqueKeyGuard(context.Batch, destinationTable);
                EnforceKeysForUpdate(destinationTable, pseudoAffected, context.Batch, leaving: insteadOfDelete ? null : pendingDeletes.ConvertAll(static row => (row.Page, row.Slot)));
            }
        }

        var undoLog = destinationTable.IsTableVariable ? context.Batch.CurrentTableVarUndoLog : context.Batch.CurrentUndoLog;

        // Apply heap operations only for non-INSTEAD-OF actions.
        var lockableTable = IsLockableTable(destinationTable);

        // A read-only database refuses the write, but only once one is actually
        // due: a MERGE whose actions all decline completes quietly on real.
        if ((!insteadOfDelete && pendingDeletes.Count > 0)
            || (!insteadOfUpdate && pendingUpdates.Count > 0)
            || (!insteadOfInsert && pendingInserts.Count > 0))
        {
            destinationTable.OwningDatabase?.RejectWriteWhenReadOnly();
        }

        // System-versioned: each row the MERGE deletes or rewrites moves to
        // history first, its ROW END the statement's UtcNow, as a lone
        // DELETE or UPDATE would.
        if (destinationTable.SystemVersioning is { } historyTable && destinationTable.PeriodColumns is { } period)
        {
            if (!insteadOfDelete)
            {
                foreach (var (_, _, oldValues, _) in pendingDeletes)
                    WriteHistoryRow(destinationTable, historyTable, period, oldValues, context, undoLog);
            }
            if (!insteadOfUpdate)
            {
                foreach (var (_, _, oldValues, newValues, _) in pendingUpdates)
                    WriteHistoryRow(destinationTable, historyTable, period, oldValues, context, undoLog, newValues);
            }
        }

        if (!insteadOfDelete)
        {
            foreach (var (page, slot, oldValues, _) in pendingDeletes)
                DeleteRowAt(context, destinationTable, page, slot, oldValues, undoLog);
        }
        var tracking = destinationTable.ChangeTracking;
        if (!insteadOfUpdate)
        {
            var keyOrdinals = tracking is null ? [] : TableChangeTracking.KeyOrdinals(destinationTable);
            var trackedColumns = tracking?.UpdatedColumns(destinationTable, keyOrdinals, updatedColumnOrdinals);
            var setsKey = tracking is not null && TableChangeTracking.SetsKey(keyOrdinals, updatedColumnOrdinals);
            List<(SqlValue[] OldKey, SqlValue[] NewKey)>? keyMoves = null;
            List<(SqlValue[] Before, SqlValue[] After)>? capturedMoves = null;
            var lobColumns = LegacyLobColumnsAmong(destinationTable, updatedColumnOrdinals);
            NoteRewrites(context.Batch, undoLog, destinationTable, updatedColumnOrdinals, pendingUpdates.Count);
            for (var u = 0; u < pendingUpdates.Count; u++)
            {
                var (page, slot, oldValues, newValues, _) = pendingUpdates[u];
                if (lobColumns is not null)
                    NoteRootedLobNulls(destinationTable, lobColumns, page, slot, oldValues, newValues);
                tracking?.RecordUpdate(context.Batch, destinationTable, keyOrdinals, oldValues, newValues, trackedColumns, setsKey, ref keyMoves);
                ChangeDataCapture.Update(context.Batch, destinationTable, oldValues, newValues, pendingUpdates.Count > 1, ref capturedMoves);
                var storedNew = ProjectStoredValues(destinationTable, newValues);
                if (lockableTable)
                {
                    context.Batch.AcquireRowLockTxScoped(destinationTable, page, slot, LockMode.Exclusive, RowLockPurpose.UpdatePreImage);
                    context.Batch.NoteSupersededRow(destinationTable, page, slot);
                }
                var rewritten = RowEncoder.EncodeRow(destinationTable.StoredColumns, storedNew, destinationTable.Heap);
                var gaps = lockableTable ? ProbeForRewrite(context.Batch, destinationTable, page, slot, rewritten) : null;
                var versionKept = lockableTable && CaptureMergeVersion(context.Batch, destinationTable, page, slot, VersionWriteKind.Update, rewritten);
                UpdateCheckedRow(context.Batch, destinationTable, pseudoAffected!, u, rewritten, storedNew, undoLog, reclaimSuperseded: !versionKept, keyGuard, gaps);
                ClusteredScan.NoteKeyAssignment(destinationTable, updatedColumnOrdinals, (page, slot), undoLog);
                EnforceLandedRowChecks(destinationTable, newValues, context.Batch, "MERGE", new(updatedColumnOrdinals));
            }
            undoLog?.EndRewrites();
            tracking?.RecordKeyMoves(context.Batch, destinationTable, keyMoves);
            ChangeDataCapture.Updated(context.Batch, destinationTable, capturedMoves);
            NoteColumnsAssigned(context.Batch, destinationTable, updatedColumnOrdinals, pendingUpdates.Count);
            IndexUsageAccounting.NoteWrite(context.Batch, destinationTable, WriteKind.Update, pendingUpdates.Count, updatedColumnOrdinals);
        }
        if (!insteadOfInsert)
        {
            var firstInsert = insteadOfUpdate ? 0 : pendingUpdates.Count;
            for (var n = 0; n < pendingInserts.Count; n++)
            {
                var newValues = pendingInserts[n].NewValues;
                tracking?.RecordRow(context.Batch, destinationTable, newValues, ChangeTrackingOperation.Insert);
                ChangeDataCapture.Insert(context.Batch, destinationTable, newValues);
                var storedNew = ProjectStoredValues(destinationTable, newValues);
                var image = RowEncoder.EncodeRow(destinationTable.StoredColumns, storedNew, destinationTable.Heap);
                var guard = keyGuard;
                while (InsertRow(context.Batch, destinationTable, image, undoLog, guard: guard, storedValues: storedNew).PageIndex < 0)
                    guard = RecheckAffectedRow(context.Batch, destinationTable, pseudoAffected!, firstInsert + n, image);
                EnforceLandedRowChecks(destinationTable, newValues, context.Batch, "MERGE");
                context.Connection.StatementIo?.CountWrite(destinationTable);
            }
        }

        // The rows' parents and nodes are looked for once every row is written,
        // so a row may reference itself or another row of the same MERGE, as
        // an INSERT's may (probed 2026-10-02 against SQL Server 2025).
        if (!insteadOfInsert && pendingInserts.Count > 0)
        {
            var inserted = pendingInserts.ConvertAll(static row => row.NewValues);
            EnforceOutgoingForeignKeys(destinationTable, inserted, context, "MERGE");
            foreach (var row in inserted)
                EnforceEdgeConstraints(destinationTable, row, context, "MERGE");
        }
        if (!insteadOfUpdate && pendingUpdates.Count > 0)
            EnforceOutgoingForeignKeys(destinationTable, pendingUpdates.ConvertAll(static row => row.NewValues), context, "MERGE", updatedOrdinals: updatedColumnOrdinals);

        // Incoming-FK cascade for MERGE's DELETE/UPDATE actions on the
        // destination. INSTEAD OF paths bypass (the trigger handles its own
        // DML). A deleted graph node's edge constraints are judged as a
        // DELETE's: real's Msg 547 names the DELETE statement even under a
        // MERGE (probed 2026-10-04 against SQL Server 2025).
        if (!insteadOfDelete && pendingDeletes.Count > 0 && (!destinationTable.IncomingForeignKeys.IsEmpty || destinationTable.GraphKind == GraphTableKind.Node))
        {
            var oldRows = new List<SqlValue[]>(pendingDeletes.Count);
            foreach (var (_, _, oldValues, _) in pendingDeletes)
                oldRows.Add(oldValues);
            EnforceIncomingForeignKeysOnDelete(destinationTable, oldRows, context, "MERGE", depth: 0);
            if (destinationTable.GraphKind == GraphTableKind.Node)
                EnforceEdgeConstraintsOnNodeDelete(destinationTable, oldRows, context);
        }
        if (!insteadOfUpdate && pendingUpdates.Count > 0 && !destinationTable.IncomingForeignKeys.IsEmpty)
        {
            var pairs = new List<(SqlValue[] OldFull, SqlValue[] NewFull)>(pendingUpdates.Count);
            foreach (var (_, _, oldValues, newValues, _) in pendingUpdates)
                pairs.Add((oldValues, newValues));
            EnforceIncomingFkOnUpdate(destinationTable, pairs, context, depth: 0, verb: "MERGE");
        }

        if (HasMergeAction(whenClauses, MergeActionKind.Insert))
            SettleMergeIdentity(context, destinationTable, pendingInserts, draws: !insertReplaced);

        // Build OUTPUT result, in the order the match phase keyed the actions.
        var outputRows = output is null ? null : ProjectMergeOutput(context.Batch, output, outputOrder!, destinationTable.Columns, pendingInserts, pendingUpdates, pendingDeletes);

        if (output is { HasTarget: false })
            DropCascadeTriggers(context);
        FireCascadeTriggers(context);

        // Fire triggers in INSERT → UPDATE → DELETE order (probe-confirmed).
        // For each action, route to INSTEAD OF if attached, else AFTER (if
        // attached). The branch-presence checks short-circuit when there's
        // no trigger of either timing for the action.
        // INSTEAD OF triggers see view-shaped INSERTED / DELETED columns
        // when the target is a view; AFTER triggers continue to fire against
        // the base table with base-shaped values (AFTER triggers on views
        // aren't a thing in SQL Server).
        // Each action's triggers read the whole statement's count in
        // @@ROWCOUNT, AFTER and INSTEAD OF alike (probed 2026-10-19 against SQL
        // Server 2025). An action the WHEN clauses name fires them though it
        // reached no row, over empty pseudo-tables (probed 2026-12-29).
        var totalAffected = pendingInserts.Count + pendingUpdates.Count + pendingDeletes.Count;
        var firesInsert = HasMergeAction(whenClauses, MergeActionKind.Insert) && (insertReplaced || HasAfterTrigger(context.Batch, destinationTable, TriggerActions.Insert));
        var firesUpdate = HasMergeAction(whenClauses, MergeActionKind.Update) && (updateReplaced || HasAfterTrigger(context.Batch, destinationTable, TriggerActions.Update));
        var firesDelete = HasMergeAction(whenClauses, MergeActionKind.Delete) && (deleteReplaced || HasAfterTrigger(context.Batch, destinationTable, TriggerActions.Delete));
        if (firesInsert)
        {
            var insertedRows = new List<SqlValue[]>(pendingInserts.Count);
            foreach (var (newValues, _) in pendingInserts)
                insertedRows.Add(newValues);
            if (insertReplaced)
            {
                var insertedViewRows = insteadOfInsertView is null
                    ? insertedRows
                    : insertedRows.ConvertAll(r => ProjectThroughView(null, null, insteadOfInsertView, r));
                context.Connection.LastStatementRowCount = totalAffected;
                _ = context.Batch.Connection.Simulation.TryFireInsteadOfTrigger(
                    context.Batch, (SchemaObject?)insteadOfInsertView ?? insteadOfBase, TriggerActions.Insert,
                    insteadOfInsertView?.OutputColumns ?? destinationTable.Columns, insertedViewRows, deletedRows: null,
                    affectedRowCount: totalAffected);
            }
            else
            {
                context.Connection.LastStatementRowCount = totalAffected;
                context.Batch.Connection.Simulation.FireTriggers(
                    context.Batch, destinationTable, TriggerActions.Insert,
                    insertedRows: insertedRows, deletedRows: null,
                    affectedRowCount: totalAffected);
            }
        }
        if (firesUpdate)
        {
            var insertedRows = new List<SqlValue[]>(pendingUpdates.Count);
            var deletedRows = new List<SqlValue[]>(pendingUpdates.Count);
            foreach (var (_, _, oldValues, newValues, _) in pendingUpdates)
            {
                insertedRows.Add(newValues);
                deletedRows.Add(oldValues);
            }
            if (updateReplaced)
            {
                var insertedViewRows = insteadOfUpdateView is null
                    ? insertedRows
                    : insertedRows.ConvertAll(r => ProjectThroughView(null, null, insteadOfUpdateView, r));
                var deletedViewRows = insteadOfUpdateView is null
                    ? deletedRows
                    : deletedRows.ConvertAll(r => ProjectThroughView(null, null, insteadOfUpdateView, r));
                context.Connection.LastStatementRowCount = totalAffected;
                _ = context.Batch.Connection.Simulation.TryFireInsteadOfTrigger(
                    context.Batch, (SchemaObject?)insteadOfUpdateView ?? insteadOfBase, TriggerActions.Update,
                    insteadOfUpdateView?.OutputColumns ?? destinationTable.Columns, insertedViewRows, deletedViewRows,
                    affectedRowCount: totalAffected, updatedColumnOrdinals);
            }
            else
            {
                context.Connection.LastStatementRowCount = totalAffected;
                context.Batch.Connection.Simulation.FireTriggers(
                    context.Batch, destinationTable, TriggerActions.Update,
                    insertedRows: insertedRows, deletedRows: deletedRows,
                    affectedRowCount: totalAffected, updatedColumnOrdinals);
            }
        }
        if (firesDelete)
        {
            var deletedRows = new List<SqlValue[]>(pendingDeletes.Count);
            foreach (var (_, _, oldValues, _) in pendingDeletes)
                deletedRows.Add(oldValues);
            if (deleteReplaced)
            {
                var deletedViewRows = insteadOfDeleteView is null
                    ? deletedRows
                    : deletedRows.ConvertAll(r => ProjectThroughView(null, null, insteadOfDeleteView, r));
                context.Connection.LastStatementRowCount = totalAffected;
                _ = context.Batch.Connection.Simulation.TryFireInsteadOfTrigger(
                    context.Batch, (SchemaObject?)insteadOfDeleteView ?? insteadOfBase, TriggerActions.Delete,
                    insteadOfDeleteView?.OutputColumns ?? destinationTable.Columns, insertedRows: null, deletedRows: deletedViewRows,
                    affectedRowCount: totalAffected);
            }
            else
            {
                context.Connection.LastStatementRowCount = totalAffected;
                context.Batch.Connection.Simulation.FireTriggers(
                    context.Batch, destinationTable, TriggerActions.Delete,
                    insertedRows: null, deletedRows: deletedRows,
                    affectedRowCount: totalAffected);
            }
        }

        context.Connection.LastStatementRowCount = totalAffected;
        // An INTO target consumed the rows, so the statement is a non-query —
        // the same suppression INSERT / UPDATE / DELETE apply.
        return output is { HasTarget: false }
            ? new SimulatedSqlResultSet(output.Schema, output.ColumnNames, outputRows!, totalAffected) { ColumnNullability = output.Nullability, ColumnMasks = output.Masks, ColumnWireFlags = output.WireFlags }
            : new SimulatedNonQuery(totalAffected);
    }

    /// <summary>
    /// One row a MERGE may act on, keyed by the source row that drives it (a
    /// NOT MATCHED BY SOURCE target is keyed past every source row): a matched
    /// target carries its matching source rows, an unmatched target only its
    /// values, and an unmatched source row neither.
    /// </summary>
    private readonly struct MergeStep(int key, int page, int slot, SqlValue[]? targetValues, List<int>? matchedSources)
    {
        public readonly int Key = key;
        public readonly int Page = page;
        public readonly int Slot = slot;
        public readonly SqlValue[]? TargetValues = targetValues;
        public readonly List<int>? MatchedSources = matchedSources;
    }

    /// <summary>
    /// One <c>ON</c> conjunct of the shape <c>&lt;target column&gt; =
    /// &lt;source column&gt;</c>, reduced to the two row ordinals the match
    /// phase reads plus the type both sides coerce to before hashing — the
    /// promote-then-compare target the <c>=</c> operator itself reaches, so a
    /// bucket hit means exactly what evaluating the conjunct would have said.
    /// </summary>
    private sealed class MergeEquiKey(int targetOrdinal, int sourceOrdinal, SqlType common)
    {
        public readonly int TargetOrdinal = targetOrdinal;
        public readonly int SourceOrdinal = sourceOrdinal;
        public readonly SqlType Common = common;
    }

    /// <summary>
    /// The hashable shape of a MERGE's <c>ON</c>: one or more
    /// <see cref="MergeEquiKey"/>s plus the conjuncts that aren't one, which are
    /// re-checked per probed candidate pair.
    /// </summary>
    private sealed class MergeMatchPlan(MergeEquiKey[] keys, BooleanExpression[] residual)
    {
        public readonly MergeEquiKey[] Keys = keys;
        public readonly BooleanExpression[] Residual = residual;
    }

    /// <summary>
    /// The two name spaces a MERGE's <c>ON</c> binds against, and where each
    /// side's columns are read from: an ordinal into the target's decoded heap
    /// row or into the source's materialized value array. Consulted only while
    /// planning the match phase — the runtime resolver keeps its own copy of
    /// these rules, and <see cref="TryClassify"/> is written to agree with it.
    /// </summary>
    private sealed class MergeSides(
        MergeNames names,
        HeapTable destinationTable,
        View? sourceView,
        string targetAlias,
        string sourceAlias,
        string[] sourceColumnNames,
        SqlType[] sourceSchema)
    {
        /// <summary>
        /// Decides which side of the MERGE a column reference reads and where in
        /// that side's value array it sits, following exactly the rules the
        /// runtime resolver applies: the target alias as qualifier — its own name,
        /// without one — reads the target, the source alias reads the source, and an
        /// unqualified name tries the target first. False for a name neither side
        /// answers to (which the runtime resolver would reject) and for a view
        /// target's derived projection (no base ordinal to read).
        /// </summary>
        public bool TryClassify(MultiPartName name, out bool isTarget, out int ordinal, out SqlType type)
        {
            if (names.Written.Equals(name.ImmediateQualifier, targetAlias))
            {
                if (TryLookupTargetColumn(name.Leaf, destinationTable, sourceView, out ordinal, out type))
                {
                    isTarget = true;
                    return true;
                }
            }
            if (name.Count > 1 && this.TrySourceOrdinal(name, out ordinal, out type))
            {
                isTarget = false;
                return true;
            }
            if (name.Count == 1)
            {
                if (TryLookupTargetColumn(name.Leaf, destinationTable, sourceView, out ordinal, out type))
                {
                    isTarget = true;
                    return true;
                }
                if (this.TrySourceOrdinal(name, out ordinal, out type))
                {
                    isTarget = false;
                    return true;
                }
            }

            isTarget = false;
            ordinal = 0;
            type = SqlType.Int32;
            return false;
        }

        private bool TrySourceOrdinal(MultiPartName name, out int ordinal, out SqlType type)
        {
            ordinal = MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames, unqualified: true);
            if (ordinal >= 0)
            {
                type = sourceSchema[ordinal];
                return true;
            }
            ordinal = 0;
            type = SqlType.Int32;
            return false;
        }
    }

    /// <summary>
    /// Splits a MERGE's <c>ON</c> predicate into <c>target = source</c> equality
    /// conjuncts (hashable keys) and a residual of everything else. Returns null
    /// — signalling the caller's target × source scan — when no conjunct splits
    /// cleanly across the two sides.
    /// </summary>
    private static MergeMatchPlan? TryPlanMergeMatch(BooleanExpression on, MergeSides sides)
    {
        var conjuncts = new List<BooleanExpression>();
        on.CollectConjuncts(conjuncts);

        var keys = new List<MergeEquiKey>();
        var residual = new List<BooleanExpression>();
        foreach (var conjunct in conjuncts)
        {
            if (TryExtractMergeEquiKey(conjunct, sides, out var key))
                keys.Add(key);
            else
                residual.Add(conjunct);
        }

        return keys.Count == 0 ? null : new MergeMatchPlan([.. keys], [.. residual]);
    }

    /// <summary>
    /// Recognizes one <c>ON</c> conjunct as an equality between a bare target
    /// column and a bare source column. Declines — leaving the conjunct in the
    /// residual, where it evaluates exactly as it always did — when either
    /// operand is anything but a column reference (which keeps side
    /// classification one exact name lookup, so a more complex operand can never
    /// be misattributed), when both land on the same side, or when the pair's
    /// types don't promote the way the runtime <c>=</c> would.
    /// </summary>
    private static bool TryExtractMergeEquiKey(BooleanExpression conjunct, MergeSides sides, out MergeEquiKey key)
    {
        key = null!;
        if (!conjunct.TryGetEqualityOperands(out var a, out var b)
            || a is not Parser.Expressions.Reference refA
            || b is not Parser.Expressions.Reference refB)
        {
            return false;
        }

        if (!sides.TryClassify(refA.ReferencedName, out var aIsTarget, out var aOrdinal, out var aType)
            || !sides.TryClassify(refB.ReferencedName, out var bIsTarget, out var bOrdinal, out var bType)
            || aIsTarget == bIsTarget)
        {
            return false;
        }

        var (targetOrdinal, targetType, sourceOrdinal, sourceType) = aIsTarget
            ? (aOrdinal, aType, bOrdinal, bType)
            : (bOrdinal, bType, aOrdinal, aType);
        // A source column of nothing but NULL takes the target's type.
        if (!Selection.TryPromoteComparableKeyTypes(targetType, refA.ReadsUntypedNull || refB.ReadsUntypedNull ? targetType : sourceType, out var common))
            return false;

        key = new MergeEquiKey(targetOrdinal, sourceOrdinal, common);
        return true;
    }

    /// <summary>
    /// True when every residual (non-equality) <c>ON</c> conjunct evaluates to
    /// <c>true</c> for a probed pair — UNKNOWN and false both fail, matching the
    /// <c>== true</c> gate the whole-predicate scan applies.
    /// </summary>
    private static bool MergeResidualMatches(BooleanExpression[] residual, RuntimeContext runtime)
    {
        foreach (var conjunct in residual)
        {
            if (conjunct.Run(runtime) != true)
                return false;
        }
        return true;
    }

    /// <summary>
    /// The MERGE source hashed by the <c>ON</c>'s equality keys: a bucket per
    /// distinct key value holding the head and tail of a forward-linked chain of
    /// source indexes, so a probe walks its candidates in ascending source order
    /// — the order the target × source scan discovers them in, which is what
    /// first-source-wins and the Msg 8672 multi-match guard read. A source row
    /// with a NULL in any key component joins no bucket (<c>NULL = NULL</c> is
    /// UNKNOWN) but keeps its index, so it still reaches
    /// <c>WHEN NOT MATCHED BY TARGET</c>.
    /// </summary>
    private sealed class MergeSourceHash
    {
        private readonly MergeEquiKey[] keys;
        private readonly Dictionary<SqlValueKey, (int Head, int Tail)> buckets = [];
        private readonly int[] next;
        private readonly SqlValue[] scratch;

        public MergeSourceHash(MergeEquiKey[] keys, List<SqlValue[]> sourceRows)
        {
            this.keys = keys;
            this.next = new int[sourceRows.Count];
            this.scratch = new SqlValue[keys.Length];
            for (var si = 0; si < sourceRows.Count; si++)
            {
                this.next[si] = -1;
                if (!this.TryComputeKey(sourceRows[si], targetSide: false))
                    continue;

                var probe = new SqlValueKey(this.scratch);
                if (this.buckets.TryGetValue(probe, out var chain))
                {
                    this.next[chain.Tail] = si;
                    this.buckets[probe] = (chain.Head, si);
                }
                else
                {
                    // Only a first occurrence stores the key, so only that path
                    // pays for a stable copy of the scratch buffer.
                    this.buckets[new SqlValueKey((SqlValue[])this.scratch.Clone())] = (si, si);
                }
            }
        }

        /// <summary>
        /// The lowest-numbered source row whose key equals this target row's, or
        /// -1 when a key component is NULL or no source row carries that key.
        /// </summary>
        public int FirstCandidate(SqlValue[] targetValues) =>
            this.TryComputeKey(targetValues, targetSide: true) && this.buckets.TryGetValue(new SqlValueKey(this.scratch), out var chain)
                ? chain.Head
                : -1;

        /// <summary>The next source row sharing <paramref name="sourceIndex"/>'s key, or -1.</summary>
        public int NextCandidate(int sourceIndex) => this.next[sourceIndex];

        // Fills the scratch buffer with one side's key values, each coerced to
        // the key's promotion target so bucket equality is the `=` operator's.
        // False the moment a component is NULL — that row equi-matches nothing.
        private bool TryComputeKey(SqlValue[] row, bool targetSide)
        {
            for (var i = 0; i < this.keys.Length; i++)
            {
                var raw = row[targetSide ? this.keys[i].TargetOrdinal : this.keys[i].SourceOrdinal];
                if (raw.IsNull)
                    return false;
                this.scratch[i] = raw.Type == this.keys[i].Common ? raw : raw.CoerceTo(this.keys[i].Common);
            }
            return true;
        }
    }
    /// <summary>
    /// A MERGE insert's Msg 515, "UPDATE fails.": real checks the columns the
    /// action lists last to first — every column, for <c>DEFAULT VALUES</c> —
    /// and then the unlisted ones first to last (probed 2026-10-19 against SQL
    /// Server 2025: <c>INSERT (c, a) VALUES (NULL, NULL)</c> names <c>c</c>,
    /// <c>INSERT (c) VALUES (1)</c> names <c>a</c> ahead of <c>d</c>).
    /// </summary>
    private static void EnforceMergeInsertNotNull(HeapTable destinationTable, SqlValue[] rowValues, WhenClause clause)
    {
        var columns = destinationTable.Columns;
        var everyColumnListed = clause.InsertColumns!.Length == 0 && clause.InsertColumnsImplied;
        for (var pass = 0; pass < 2; pass++)
        {
            for (var k = 0; k < columns.Length; k++)
            {
                var i = pass == 0 ? columns.Length - 1 - k : k;
                var column = columns[i];
                if (!column.Nullable && rowValues[i].IsNull
                    && (everyColumnListed || Array.IndexOf(clause.InsertColumns, column) >= 0) == (pass == 0))
                {
                    throw SimulatedSqlException.CannotInsertNull(column.Name, QualifyForNullMessage(destinationTable), "UPDATE");
                }
            }
        }
    }
}
